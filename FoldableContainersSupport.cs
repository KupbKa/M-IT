using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT.Communications;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace FastMenu
{
    internal static class FoldableContainersSupport
    {
        private static readonly HashSet<string> _foldedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static MethodInfo? _sptPostJsonMethod;
        private static bool _sptPostJsonLookedUp;

        public static bool IsEnabled => FastMenuPlugin.EnableFoldableContainers?.Value ?? true;

        public static bool IsCollapsibleContainer(Item? item)
        {
            if (item == null) return false;
            if (item is not Backpack && item is not Vest) return false;
            return item.Width > 0 && item.Height > 1;
        }

        public static bool IsFolded(Item? item)
        {
            if (item == null || !IsCollapsibleContainer(item)) return false;
            var fc = item.GetItemComponent<FoldableComponent>();
            if (fc != null && fc.Folded) return true;
            return _foldedIds.Contains(item.Id);
        }

        public static bool HasAnyItemsOrPlates(Item? item)
        {
            if (item is not CompoundItem ci) return false;

            if (ci.Grids != null)
            {
                foreach (var grid in ci.Grids)
                {
                    if (grid != null && grid.Items.Any())
                        return true;
                }
            }

            if (ci.Slots != null)
            {
                foreach (var slot in ci.Slots)
                {
                    // Blocks folding if any armor plate, soft/kevlar insert, or attachment is installed
                    if (slot != null && slot.ContainedItem != null)
                        return true;
                }
            }

            return false;
        }

        public static bool IsEquipped(Item? item)
        {
            if (item?.Parent == null) return false;
            return item.Parent is SlotItemAddress || item.Parent.Container is Slot;
        }

        public static bool CanFold(Item? item)
        {
            if (!IsEnabled || !IsCollapsibleContainer(item)) return false;
            if (IsEquipped(item)) return false;
            if (IsFolded(item)) return false;
            return !HasAnyItemsOrPlates(item);
        }

        public static bool CanUnfold(Item? item)
        {
            if (!IsEnabled || !IsCollapsibleContainer(item)) return false;
            if (IsEquipped(item)) return false;
            return IsFolded(item);
        }

        public static bool CanUnfoldInPlace(Item item)
        {
            if (item.Parent is not GridItemAddress ga || ga.Grid == null) return true;
            var grid = ga.Grid;
            var loc = ga.LocationInGrid;
            if (loc == null) return true;

            int targetW = loc.r == ItemRotation.Horizontal ? item.Width : item.Height;
            int targetH = loc.r == ItemRotation.Horizontal ? item.Height : item.Width;

            if (loc.x < 0 || loc.y < 0 || loc.x + targetW > grid.GridWidth || loc.y + targetH > grid.GridHeight)
                return false;

            foreach (var pair in grid.ItemCollection)
            {
                var other = pair.Key;
                var oLoc = pair.Value;
                if (other == null || other == item || oLoc == null) continue;

                var oSz = other.CalculateCellSize();
                int ow = oLoc.r == ItemRotation.Horizontal ? oSz.X : oSz.Y;
                int oh = oLoc.r == ItemRotation.Horizontal ? oSz.Y : oSz.X;

                bool overlaps = loc.x < oLoc.x + ow && loc.x + targetW > oLoc.x &&
                                loc.y < oLoc.y + oh && loc.y + targetH > oLoc.y;
                if (overlaps)
                    return false;
            }

            return true;
        }

        public static bool TryForceUnfoldForEquip(Item? item)
        {
            if (item == null || !IsFolded(item)) return true;
            bool isRaid = CustomDragState.IsActuallyInRaid ||
                          item.Owner == null ||
                          item.Owner.OwnerType != EOwnerType.Profile;
            try
            {
                if (!isRaid)
                {
                    if (!TrySyncFoldWithServer(item, false, out string? error))
                    {
                        FastMenuPlugin.Log.LogWarning($"[FastMenu] Auto-unfold on equip rejected by server: {error}");
                        return false;
                    }
                }
                var oldSize = item.CalculateCellSize();
                SetFoldedState(item, false);
                var newSize = item.CalculateCellSize();
                ResizeInParentGrid(item, oldSize, newSize);
                item.UpdateAttributes();
                item.RaiseRefreshEvent(true);
                FastMenuPlugin.Log.LogInfo($"[FastMenu] Auto-unfolded {Loc.ItemShortName(item)} for equip");
                return true;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] TryForceUnfoldForEquip error: {ex}");
                return false;
            }
        }

        public static bool TryToggleFold(InventoryController? invController, Item? item, Action? onSuccess = null)
        {
            if (!IsEnabled || item == null || !IsCollapsibleContainer(item))
                return false;

            if (IsEquipped(item))
            {
                ShowNotification(
                    Loc.T("Невозможно сложить или разложить надетый предмет",
                          "Cannot fold or unfold an equipped item"),
                    ENotificationIconType.Alert);
                PlaySound(EUISoundType.ErrorMessage);
                return false;
            }

            bool currentlyFolded = IsFolded(item);
            bool targetFolded = !currentlyFolded;

            if (targetFolded && HasAnyItemsOrPlates(item))
            {
                ShowNotification(
                    Loc.T("Невозможно сложить: внутри есть предметы или бронеплиты",
                          "Cannot fold: item contains loot or armor plates"),
                    ENotificationIconType.Alert);
                PlaySound(EUISoundType.ErrorMessage);
                return false;
            }

            if (!targetFolded && !CanUnfoldInPlace(item))
            {
                ShowNotification(
                    Loc.T("Недостаточно места для раскладывания",
                          "Not enough space to unfold"),
                    ENotificationIconType.Alert);
                PlaySound(EUISoundType.ErrorMessage);
                return false;
            }

            bool isRaid = CustomDragState.IsActuallyInRaid ||
                          item.Owner == null ||
                          item.Owner.OwnerType != EOwnerType.Profile;

            try
            {
                if (!isRaid)
                {
                    if (!TrySyncFoldWithServer(item, targetFolded, out string? error))
                    {
                        FastMenuPlugin.Log.LogWarning($"[FastMenu] FoldContainer rejected by server: {error}");
                        ShowNotification(
                            Loc.T($"Не удалось изменить состояние: {error}", $"Fold failed: {error}"),
                            ENotificationIconType.Alert);
                        PlaySound(EUISoundType.ErrorMessage);
                        return false;
                    }
                }

                var oldSize = item.CalculateCellSize();
                SetFoldedState(item, targetFolded);
                var newSize = item.CalculateCellSize();
                ResizeInParentGrid(item, oldSize, newSize);
                FastMenuPlugin.Log.LogInfo($"[FastMenu] FoldContainer {Loc.ItemShortName(item)} ({item.Id}) -> folded={targetFolded} ({oldSize.X}x{oldSize.Y} -> {newSize.X}x{newSize.Y}, raid={isRaid})");

                // Notify parent grid/stash to recalculate layout for the new cell size
                item.UpdateAttributes();
                item.RaiseRefreshEvent(true);

                if (targetFolded)
                    CustomContainerWindowsCleanup(item);

                if (isRaid)
                    InRaidInventoryHUD.MarkFloorDirty();

                PlaySound(EUISoundType.ButtonClick);
                if (onSuccess != null)
                {
                    onSuccess.Invoke();
                }
                else
                {
                    if (!isRaid && CustomDragState.OnStashRefreshRequested != null)
                        CustomDragState.OnStashRefreshRequested.Invoke();
                    CustomDragState.OnRefreshRequested?.Invoke();
                }

                return true;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] TryToggleFold error: {ex}");
                PlaySound(EUISoundType.ErrorMessage);
                return false;
            }
        }

        private static void CustomContainerWindowsCleanup(Item item)
        {
            try
            {
                CustomInspectWindow.CloseByItemId(item.Id);
            }
            catch { }
        }

        private static void ResizeInParentGrid(Item item, IntVec2 oldSize, IntVec2 newSize)
        {
            if (oldSize.X == newSize.X && oldSize.Y == newSize.Y) return;
            if (item.Parent is GridItemAddress ga && ga.Grid != null && ga.LocationInGrid != null)
            {
                // Update EFT's internal Grid.Layout occupancy matrix so freed cells become usable immediately
                var res = ga.Grid.Resize(item, oldSize, newSize, simulate: false);
                if (!res.Succeeded)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] Grid.Resize failed for {Loc.ItemShortName(item)} ({oldSize.X}x{oldSize.Y} -> {newSize.X}x{newSize.Y}): {res.Error}");
                }
            }
        }

        private static void SetFoldedState(Item item, bool folded)
        {
            var fc = item.GetItemComponent<FoldableComponent>();
            if (fc != null)
                fc.Folded = folded;

            if (folded)
                _foldedIds.Add(item.Id);
            else
                _foldedIds.Remove(item.Id);
        }

        private static bool TrySyncFoldWithServer(Item item, bool folded, out string? error)
        {
            error = null;
            if (!_sptPostJsonLookedUp)
            {
                _sptPostJsonLookedUp = true;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var rhType = asm.GetType("SPT.Common.Http.RequestHandler");
                    if (rhType == null) continue;
                    _sptPostJsonMethod = rhType.GetMethod("PostJson",
                        BindingFlags.Static | BindingFlags.Public,
                        null, new[] { typeof(string), typeof(string), typeof(bool), typeof(int) }, null)
                        ?? rhType.GetMethods(BindingFlags.Static | BindingFlags.Public)
                                 .FirstOrDefault(m => m.Name == "PostJson" && m.GetParameters().Length >= 2);
                    break;
                }
            }

            if (_sptPostJsonMethod == null)
            {
                error = "RequestHandler.PostJson not found";
                return false;
            }

            var reqObj = new
            {
                data = new[] { new { Action = "FoldContainer", item = item.Id, value = folded } },
                tm = 0L,
                reload = 0
            };
            string json = JsonConvert.SerializeObject(reqObj);
            var parms = _sptPostJsonMethod.GetParameters();
            object?[] args = parms.Length switch
            {
                2 => new object?[] { "/client/game/profile/items/moving", json },
                3 => new object?[] { "/client/game/profile/items/moving", json, parms[2].HasDefaultValue ? parms[2].DefaultValue : true },
                4 => new object?[] { "/client/game/profile/items/moving", json, parms[2].HasDefaultValue ? parms[2].DefaultValue : true, parms[3].HasDefaultValue ? parms[3].DefaultValue : 0 },
                _ => new object?[] { "/client/game/profile/items/moving", json }
            };

            string? respStr = _sptPostJsonMethod.Invoke(null, args) as string;
            if (string.IsNullOrEmpty(respStr))
            {
                error = "Empty server response";
                return false;
            }

            var root = JObject.Parse(respStr);
            int errCode = root.Value<int?>("err") ?? 0;
            if (errCode != 0)
            {
                error = root.Value<string>("errmsg") ?? $"Server error {errCode}";
                return false;
            }

            var warnings = root["data"]?["warnings"] as JArray;
            if (warnings != null && warnings.Count > 0)
            {
                error = string.Join("; ", warnings.Select(w => w?["errmsg"]?.ToString() ?? w?.ToString() ?? "Warning"));
                return false;
            }

            return true;
        }

        private static void PlaySound(EUISoundType type)
        {
            try
            {
                if (Singleton<GUISounds>.Instantiated)
                    Singleton<GUISounds>.Instance.PlayUISound(type);
            }
            catch { }
        }

        private static void ShowNotification(string msg, ENotificationIconType icon)
        {
            try
            {
                NotificationManager.DisplayMessageNotification(msg, ENotificationDurationType.Default, icon);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(CompoundItem), nameof(CompoundItem.CalculateCellSize))]
    internal static class CompoundItemCalculateCellSizeFoldPatch
    {
        private static void Postfix(CompoundItem __instance, ref IntVec2 __result)
        {
            try
            {
                if (FoldableContainersSupport.IsEnabled && FoldableContainersSupport.IsFolded(__instance))
                {
                    __result = new IntVec2(__instance.Width, 1);
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] CompoundItem.CalculateCellSize fold patch error: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(Grid), nameof(Grid.CheckCompatibility))]
    internal static class GridCheckCompatibilityFoldPatch
    {
        private static bool Prefix(Grid __instance, ref bool __result)
        {
            try
            {
                if (FoldableContainersSupport.IsEnabled && FoldableContainersSupport.IsFolded(__instance.ParentItem))
                {
                    __result = false;
                    return false;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] Grid.CheckCompatibility fold patch error: {ex}");
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(Slot), nameof(Slot.CheckCompatibility))]
    internal static class SlotCheckCompatibilityFoldPatch
    {
        private static bool Prefix(Slot __instance, ref bool __result)
        {
            try
            {
                if (FoldableContainersSupport.IsEnabled && FoldableContainersSupport.IsFolded(__instance.ParentItem))
                {
                    __result = false;
                    return false;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] Slot.CheckCompatibility fold patch error: {ex}");
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ItemUiContext), nameof(ItemUiContext.OpenItem))]
    internal static class ItemUiContextOpenFoldedPatch
    {
        private static bool Prefix(ItemUiContext __instance, CompoundItem item, ItemContext itemContext)
        {
            try
            {
                if (FoldableContainersSupport.IsEnabled && FoldableContainersSupport.IsFolded(item))
                {
                    var interactions = __instance.GetItemContextInteractions(itemContext, null);
                    __instance.Inspect(itemContext, interactions);
                    return false;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] ItemUiContext.OpenItem fold patch error: {ex}");
            }
            return true;
        }
    }
}
