using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT.Communications;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace FastMenu
{
    internal enum ConsumableMergeKind
    {
        None,
        MedKit,
        FoodDrink,
        Key,
        RepairKit
    }

    internal static class ConsumableMergeSupport
    {
        private const double Epsilon = 0.0001;
        internal static readonly Color MergeHighlightColor = new Color(0.20f, 0.85f, 0.30f, 0.38f);

        private static MethodInfo? _sptPostJsonMethod;
        private static bool _sptPostJsonLookedUp;

        public static bool IsEnabled => FastMenuPlugin.EnableConsumableMerge?.Value ?? true;

        public static bool TryGetMergeInfo(Item? item, out ConsumableMergeKind kind, out double current, out double max)
        {
            kind = ConsumableMergeKind.None;
            current = 0;
            max = 0;
            if (item == null) return false;

            var medKit = item.GetItemComponent<MedKitComponent>();
            if (medKit != null && medKit.MaxHpResource > Epsilon)
            {
                kind = ConsumableMergeKind.MedKit;
                current = medKit.HpResource;
                max = medKit.MaxHpResource;
                return true;
            }

            var food = item.GetItemComponent<FoodDrinkComponent>();
            if (food != null && food.MaxResource > Epsilon)
            {
                kind = ConsumableMergeKind.FoodDrink;
                current = food.HpPercent;
                max = food.MaxResource;
                return true;
            }

            var key = item.GetItemComponent<KeyComponent>();
            if (key?.Template != null && key.Template.MaximumNumberOfUsage > 0)
            {
                kind = ConsumableMergeKind.Key;
                max = key.Template.MaximumNumberOfUsage;
                current = Math.Max(0, max - key.NumberOfUsages);
                return true;
            }

            if (item is RepairKit rkItem && rkItem.MaxRepairResource > 0)
            {
                var repairKit = item.GetItemComponent<RepairKitComponent>();
                if (repairKit != null)
                {
                    kind = ConsumableMergeKind.RepairKit;
                    current = repairKit.Resource;
                    max = rkItem.MaxRepairResource;
                    return true;
                }
            }

            return false;
        }

        public static bool CanMerge(Item? source, Item? target)
        {
            if (!IsEnabled) return false;
            if (source == null || target == null || ReferenceEquals(source, target)) return false;
            if (string.IsNullOrEmpty(source.StringTemplateId) || source.StringTemplateId != target.StringTemplateId)
                return false;

            if (!TryGetMergeInfo(source, out var srcKind, out double srcCur, out double srcMax))
                return false;
            if (!TryGetMergeInfo(target, out var dstKind, out double dstCur, out double dstMax))
                return false;
            if (srcKind != dstKind || srcMax <= Epsilon || dstMax <= Epsilon)
                return false;

            if (srcCur <= Epsilon) return false;
            if (dstCur >= dstMax - Epsilon) return false;
            return true;
        }

        public static bool TryMergeConsumables(ItemController? itemController, Item? source, Item? target, Action? onSuccess = null)
        {
            if (!CanMerge(source, target) || source == null || target == null)
                return false;

            if (!TryGetMergeInfo(source, out var kind, out double srcCur, out double max))
                return false;
            if (!TryGetMergeInfo(target, out _, out double dstCur, out _))
                return false;

            double space = max - dstCur;
            double transfer = Math.Min(srcCur, space);
            double newTarget = Math.Min(max, dstCur + transfer);
            double newSource = Math.Max(0.0, srcCur - transfer);
            bool resultFir = source.SpawnedInSession && target.SpawnedInSession;
            bool deleteSource = newSource <= Epsilon;

            bool isRaid = CustomDragState.IsActuallyInRaid ||
                          target.Owner == null ||
                          target.Owner.OwnerType != EOwnerType.Profile;

            var invController = itemController as InventoryController ?? CustomDragState.InvController;

            try
            {
                if (!isRaid)
                {
                    if (!TrySyncWithServer(source, target, kind, max, out newTarget, out newSource, out resultFir, out deleteSource, out string? error))
                    {
                        FastMenuPlugin.Log.LogWarning($"[FastMenu] Consumable merge rejected by server: {error}");
                        ShowNotification(
                            Loc.T($"Не удалось объединить: {error}", $"Merge failed: {error}"),
                            ENotificationIconType.Alert);
                        PlaySound(EUISoundType.ErrorMessage);
                        return false;
                    }
                }

                // Apply updated resource and FIR anti-abuse status to target
                SetRemainingResource(target, kind, max, newTarget);
                target.SpawnedInSession = resultFir;
                target.UpdateAttributes();
                target.RaiseRefreshEvent(true);
                CustomDragState.InvalidateItemIcon(target);

                if (deleteSource)
                {
                    RemoveItemLocally(source, invController);
                }
                else
                {
                    SetRemainingResource(source, kind, max, newSource);
                    source.SpawnedInSession = resultFir;
                    source.UpdateAttributes();
                    source.RaiseRefreshEvent(true);
                    CustomDragState.InvalidateItemIcon(source);
                }

                PlaySound(EUISoundType.ButtonClick);
                onSuccess?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] TryMergeConsumables error: {ex}");
                PlaySound(EUISoundType.ErrorMessage);
                return false;
            }
        }

        private static bool TrySyncWithServer(
            Item source,
            Item target,
            ConsumableMergeKind kind,
            double max,
            out double newTarget,
            out double newSource,
            out bool resultFir,
            out bool deleteSource,
            out string? error)
        {
            newTarget = 0;
            newSource = 0;
            resultFir = false;
            deleteSource = false;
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
                data = new[] { new { Action = "MergeConsumable", sourceItem = source.Id, targetItem = target.Id } },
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

            var profChanges = root["data"]?["profileChanges"] as JObject;
            var firstProf = profChanges?.Properties().FirstOrDefault()?.Value;
            var changed = firstProf?["items"]?["change"] as JArray;
            var deleted = firstProf?["items"]?["del"] as JArray;

            var targetTok = changed?.FirstOrDefault(t => string.Equals(t?["_id"]?.ToString(), target.Id, StringComparison.OrdinalIgnoreCase));
            if (targetTok == null)
            {
                error = "MITMergeServer.dll missing or target item not returned";
                return false;
            }

            newTarget = ReadRemainingResource(targetTok["upd"], kind, max, 0);
            resultFir = targetTok["upd"]?.Value<bool?>("SpawnedInSession") ?? false;

            deleteSource = deleted?.Any(d => string.Equals(d?["_id"]?.ToString(), source.Id, StringComparison.OrdinalIgnoreCase)) ?? false;
            if (!deleteSource)
            {
                var sourceTok = changed?.FirstOrDefault(t => string.Equals(t?["_id"]?.ToString(), source.Id, StringComparison.OrdinalIgnoreCase));
                if (sourceTok != null)
                    newSource = ReadRemainingResource(sourceTok["upd"], kind, max, 0);
                else
                    deleteSource = true;
            }

            return true;
        }

        private static double ReadRemainingResource(JToken? upd, ConsumableMergeKind kind, double max, double fallback)
        {
            if (upd == null) return fallback;
            return kind switch
            {
                ConsumableMergeKind.MedKit => upd["MedKit"]?.Value<double?>("HpResource") ?? fallback,
                ConsumableMergeKind.FoodDrink => upd["FoodDrink"]?.Value<double?>("HpPercent") ?? fallback,
                ConsumableMergeKind.Key => Math.Max(0, max - (upd["Key"]?.Value<int?>("NumberOfUsages") ?? 0)),
                ConsumableMergeKind.RepairKit => upd["RepairKit"]?.Value<double?>("Resource") ?? fallback,
                _ => fallback
            };
        }

        private static void SetRemainingResource(Item item, ConsumableMergeKind kind, double max, double remaining)
        {
            switch (kind)
            {
                case ConsumableMergeKind.MedKit:
                    var med = item.GetItemComponent<MedKitComponent>();
                    if (med != null) med.HpResource = (float)remaining;
                    break;
                case ConsumableMergeKind.FoodDrink:
                    var food = item.GetItemComponent<FoodDrinkComponent>();
                    if (food != null) food.HpPercent = (float)remaining;
                    break;
                case ConsumableMergeKind.Key:
                    var key = item.GetItemComponent<KeyComponent>();
                    if (key != null) key.NumberOfUsages = (int)Math.Round(Math.Max(0, max - remaining));
                    break;
                case ConsumableMergeKind.RepairKit:
                    var rk = item.GetItemComponent<RepairKitComponent>();
                    if (rk != null) rk.Resource = (float)remaining;
                    break;
            }
        }

        private static void RemoveItemLocally(Item source, InventoryController? invController)
        {
            var ownerCtrl = (source.Parent?.GetOwner() as ItemController) ?? invController;
            if (ownerCtrl != null)
            {
                // Execute local removal only (server already deleted source in stash; local raid saves on exit)
                ItemManipulator.Remove(source, ownerCtrl, simulate: false);
            }
            source.RaiseRefreshEvent(true);
            CustomDragState.InvalidateItemIcon(source);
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

    [HarmonyPatch(typeof(GridView), nameof(GridView.CanAccept))]
    internal static class GridViewCanAcceptMergePatch
    {
        private static bool Prefix(DragItemContext itemContext, ItemContext targetItemContext, ref OperationResult operation, ref bool __result)
        {
            try
            {
                if (ConsumableMergeSupport.CanMerge(itemContext?.Item, targetItemContext?.Item))
                {
                    operation = default;
                    __result = true;
                    return false;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] GridView.CanAccept merge patch error: {ex}");
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(GridView), nameof(GridView.GetHighlightColor))]
    internal static class GridViewHighlightMergePatch
    {
        private static bool Prefix(DragItemContext itemContext, ItemContext targetItemContext, ref Color __result)
        {
            try
            {
                if (ConsumableMergeSupport.CanMerge(itemContext?.Item, targetItemContext?.Item))
                {
                    __result = ConsumableMergeSupport.MergeHighlightColor;
                    return false;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] GridView.GetHighlightColor merge patch error: {ex}");
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(GridView), nameof(GridView.AcceptItem))]
    internal static class GridViewAcceptItemMergePatch
    {
        private static bool Prefix(GridView __instance, DragItemContext itemContext, ItemContext targetItemContext, ref Task __result)
        {
            try
            {
                var src = itemContext?.Item;
                var dst = targetItemContext?.Item;
                if (ConsumableMergeSupport.CanMerge(src, dst))
                {
                    var ownerCtrl = (dst?.Owner as ItemController) ?? (src?.Owner as ItemController);
                    ConsumableMergeSupport.TryMergeConsumables(ownerCtrl, src, dst);
                    __result = Task.CompletedTask;
                    return false;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] GridView.AcceptItem merge patch error: {ex}");
            }
            return true;
        }
    }
}
