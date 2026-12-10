using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    /// <summary>
    /// Isolated compatibility helpers for optional third-party client/server mods
    /// (BackpackGunSlot, RepairMaxDurability). Each feature stays dormant unless
    /// the corresponding BepInEx plugin is loaded.
    /// </summary>
    internal static partial class FastMenuWidgets
    {
        private static bool? _isBackpackGunSlotModInstalled;
        public static bool IsBackpackGunSlotModInstalled => _isBackpackGunSlotModInstalled ??=
            BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.20fpsguy.backpackgunslot");

        private static bool? _isRepairMaxDurabilityModInstalled;
        public static bool IsRepairMaxDurabilityModInstalled => _isRepairMaxDurabilityModInstalled ??=
            BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.egbog.repairmaxdurability");

        private static string? _repairMaxDurabilityKitId;
        private static System.Reflection.MethodInfo? _sptPostJsonMethod;
        private static bool _sptPostJsonLookedUp;

        private static string GetRepairMaxDurabilityKitId()
        {
            if (_repairMaxDurabilityKitId != null) return _repairMaxDurabilityKitId;
            string id = "86afd148ac929e6eddc5e370";
            try
            {
                if (BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("com.egbog.repairmaxdurability", out var pi) && pi?.Instance != null)
                {
                    var f = pi.Instance.GetType().GetField("KitId", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    if (f?.GetValue(null) is EFT.MongoID mid)
                        id = mid.ToString();
                }
            }
            catch { }
            _repairMaxDurabilityKitId = id;
            return id;
        }

        public static bool IsRepairMaxDurabilityKit(Item? item) =>
            IsRepairMaxDurabilityModInstalled &&
            item != null &&
            string.Equals(item.StringTemplateId, GetRepairMaxDurabilityKitId(), StringComparison.OrdinalIgnoreCase);

        public static bool TryRepairMaxDurability(InventoryController? invController, Item? dragged, Item? targetItem)
        {
            if (!IsRepairMaxDurabilityModInstalled || dragged == null || targetItem == null) return false;
            if (targetItem.Owner == null || targetItem.Owner.OwnerType != EOwnerType.Profile) return false;
            if (dragged.StringTemplateId != GetRepairMaxDurabilityKitId() || targetItem is not Weapon) return false;
            if (!targetItem.TryGetItemComponent(out RepairableComponent repairable)) return false;

            if (Mathf.Approximately(repairable.MaxDurability, 100f))
            {
                try
                {
                    Comfort.Common.Singleton<EFT.UI.GUISounds>.Instance.PlayUISound(EFT.UI.EUISoundType.ErrorMessage);
                    EFT.Communications.NotificationManager.DisplayMessageNotification(
                        "Weapon already at maximum durability",
                        EFT.Communications.ENotificationDurationType.Default,
                        EFT.Communications.ENotificationIconType.Alert);
                }
                catch { }
                return true;
            }

            if (Mathf.Abs(1.0f - repairable.RelativeValue) >= 0.01f)
            {
                try
                {
                    Comfort.Common.Singleton<EFT.UI.GUISounds>.Instance.PlayUISound(EFT.UI.EUISoundType.ErrorMessage);
                    EFT.Communications.NotificationManager.DisplayMessageNotification(
                        "Weapon not clean enough to install new parts",
                        EFT.Communications.ENotificationDurationType.Default,
                        EFT.Communications.ENotificationIconType.Alert);
                }
                catch { }
                return true;
            }

            try
            {
                if (!_sptPostJsonLookedUp)
                {
                    _sptPostJsonLookedUp = true;
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var rhType = asm.GetType("SPT.Common.Http.RequestHandler");
                        if (rhType != null)
                        {
                            _sptPostJsonMethod = rhType.GetMethod("PostJson",
                                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public,
                                null, new[] { typeof(string), typeof(string), typeof(bool), typeof(int) }, null)
                                ?? rhType.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
                                         .FirstOrDefault(m => m.Name == "PostJson" && m.GetParameters().Length >= 2);
                            break;
                        }
                    }
                }
                if (_sptPostJsonMethod == null)
                    throw new Exception("SPT.Common.Http.RequestHandler.PostJson not found");

                var reqObj = new
                {
                    data = new[] { new { Action = "MaxDuraRepair", item = targetItem.Id, kit = dragged.Id } },
                    tm = 0L,
                    reload = 0
                };
                string json = Newtonsoft.Json.JsonConvert.SerializeObject(reqObj);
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
                    throw new Exception("Null response from server");

                var root = Newtonsoft.Json.Linq.JObject.Parse(respStr);
                var warnings = root["data"]?["warnings"] as Newtonsoft.Json.Linq.JArray;
                if (warnings != null && warnings.Count > 0)
                    throw new Exception(string.Join(Environment.NewLine, warnings.Select(w => w?["errmsg"]?.ToString() ?? w?.ToString() ?? "Warning")));

                var profChanges = root["data"]?["profileChanges"] as Newtonsoft.Json.Linq.JObject;
                var firstProf = profChanges?.Properties().FirstOrDefault()?.Value;
                var changed = firstProf?["items"]?["change"] as Newtonsoft.Json.Linq.JArray;
                if (changed == null)
                    throw new Exception("Missing items.change in server response");

                var itemTok = changed.FirstOrDefault(t => string.Equals(t?["_id"]?.ToString(), targetItem.Id, StringComparison.OrdinalIgnoreCase));
                if (itemTok == null)
                    throw new Exception($"Target item {targetItem.Id} not found in server.");

                var repTok = itemTok["upd"]?["Repairable"];
                if (repTok != null)
                {
                    if (repTok["Durability"] != null) repairable.Durability = repTok.Value<float>("Durability");
                    if (repTok["MaxDurability"] != null) repairable.MaxDurability = repTok.Value<float>("MaxDurability");
                    targetItem.UpdateAttributes();
                    targetItem.RaiseRefreshEvent(true);
                }

                var kitTok = changed.FirstOrDefault(t => string.Equals(t?["_id"]?.ToString(), dragged.Id, StringComparison.OrdinalIgnoreCase));
                if (kitTok == null)
                    throw new Exception($"Target item {dragged.Id} not found in server.");

                if (dragged.TryGetItemComponent(out RepairKitComponent rkc))
                {
                    var kitRepTok = kitTok["upd"]?["RepairKit"];
                    if (kitRepTok != null && kitRepTok["Resource"] != null) rkc.Resource = kitRepTok.Value<float>("Resource");
                    dragged.UpdateAttributes();
                    dragged.RaiseRefreshEvent(true);
                    if (rkc.Resource <= 0f)
                    {
                        var ownerCtrl = (dragged.Parent?.GetOwner() as ItemController) ?? invController;
                        ownerCtrl?.ThrowItem(dragged);
                    }
                }

                Comfort.Common.Singleton<EFT.UI.GUISounds>.Instance.PlayUISound(EFT.UI.EUISoundType.RepairComplete);
                EFT.Communications.NotificationManager.DisplayMessageNotification(
                    $"{"Weapon successfully repaired to".Localized()} {repairable.MaxDurability:F1}");
            }
            catch (Exception ex)
            {
                try
                {
                    Comfort.Common.Singleton<EFT.UI.GUISounds>.Instance.PlayUISound(EFT.UI.EUISoundType.ErrorMessage);
                    EFT.Communications.NotificationManager.DisplayMessageNotification(
                        "Repair failed: Server error",
                        EFT.Communications.ENotificationDurationType.Default,
                        EFT.Communications.ENotificationIconType.Alert);
                }
                catch { }
                FastMenuPlugin.Log.LogError($"[RepairMaxDurability] {ex}");
            }
            return true;
        }

        private static readonly (string Id, string RuName, string EnName)[] BackpackSlotWeaponClasses =
        {
            ("5447b5cf4bdc2d65278b4567", "пистолеты", "pistols"),
            ("5447b5e04bdc2d62278b4567", "ПП", "SMGs"),
            ("5447b6094bdc2dc3278b4567", "дробовики", "shotguns"),
            ("5447b5fc4bdc2d87278b4567", "карабины", "carbines"),
            ("5447b5f14bdc2d61278b4567", "штурмовые винтовки", "assault rifles"),
            ("5447b6194bdc2d67278b4567", "марксманские винтовки", "marksman rifles"),
            ("5447b6254bdc2dc3278b4568", "снайперские винтовки", "sniper rifles"),
            ("5447bed64bdc2d97278b4568", "пулемёты", "machine guns"),
            ("5447bedf4bdc2d87278b4568", "гранатомёты", "grenade launchers"),
            ("5447bee84bdc2dc3278b4569", "спец. оружие", "special weapons"),
            ("617f1ef5e8b54b0998387733", "револьверы", "revolvers"),
            ("67446d4f04141c10630604e7", "РПГ", "rocket launchers"),
            ("59fb023c86f7746d0d4b423c", "оружейные кейсы", "weapon cases"),
        };

        private static Sprite? _bpGhostSmg;
        private static Sprite? _bpGhostShotgun;
        private static Sprite? _bpGhostRifle;
        private static Sprite? _bpGhostPistol;
        private static bool _loadedResourcesSlots;
        private static Sprite[]? _resourcesSlotSprites;
        private static bool _searchedRifleGhostOnce;
        private static bool _searchedPistolGhostOnce;

        public static bool IsBackpackWeaponSlot(Slot? slot) =>
            slot != null &&
            (string.Equals(slot.ID, "mod_backpack_weapon", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(slot.Name, "mod_backpack_weapon", StringComparison.OrdinalIgnoreCase));

        public static bool IsItemOrSlotInBackpackWeapon(Item? item, Slot? slot = null)
        {
            if (!IsBackpackGunSlotModInstalled) return false;
            var s = slot;
            for (int depth = 0; s != null && depth < 16; depth++)
            {
                if (IsBackpackWeaponSlot(s)) return true;
                var nextSlot = s.ParentItem?.Parent?.Container as Slot;
                if (nextSlot == null || ReferenceEquals(nextSlot, s)) break;
                s = nextSlot;
            }
            var it = item;
            for (int depth = 0; it != null && depth < 16; depth++)
            {
                var container = it.Parent?.Container;
                if (container is Slot ps && IsBackpackWeaponSlot(ps)) return true;
                var next = container?.ParentItem;
                if (next == null || ReferenceEquals(next, it)) break;
                it = next;
            }
            return false;
        }

        public static void NotifyBackpackGunSlot3DChanged()
        {
            if (!IsBackpackGunSlotModInstalled) return;
            try
            {
                if (BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("com.20fpsguy.backpackgunslot", out var pi) && pi?.Instance != null)
                {
                    var featType = pi.Instance.GetType().Assembly.GetType("BackpackGunSlot.GunOnPack.Feature");
                    var mgrField = featType?.GetField("Manager", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    var mgr = mgrField?.GetValue(null);
                    if (mgr == null) return;
                    var mountsField = mgr.GetType().GetField("_mounts", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (mountsField?.GetValue(mgr) is System.Collections.IList mounts)
                    {
                        for (int i = 0; i < mounts.Count; i++)
                        {
                            var m = mounts[i];
                            if (m == null) continue;
                            var mt = m.GetType();
                            mt.GetField("PlacementDirty", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(m, true);
                            mt.GetField("NextPoll", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(m, 0f);
                        }
                    }
                }
            }
            catch { }
        }

        private static Sprite? FindSlotSpriteFallback(params string[] nameHints)
        {
            foreach (var hint in nameHints)
            {
                var sp = EFT.Utilities.ResourcesCache.Pop<Sprite>($"Slots/Equipment/{hint}");
                if (sp != null) return sp;
            }
            if (!_loadedResourcesSlots)
            {
                _loadedResourcesSlots = true;
                try { _resourcesSlotSprites = Resources.LoadAll<Sprite>("Slots"); } catch { }
            }
            if (_resourcesSlotSprites != null)
            {
                foreach (var sp in _resourcesSlotSprites)
                {
                    if (sp == null || string.IsNullOrEmpty(sp.name)) continue;
                    foreach (var hint in nameHints)
                    {
                        if (sp.name.IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0)
                            return sp;
                    }
                }
            }
            foreach (var cp in Resources.FindObjectsOfTypeAll<EFT.UI.ContainersPanel>())
            {
                if (cp == null) continue;
                foreach (var sv in cp.GetComponentsInChildren<EFT.UI.DragAndDrop.SlotView>(true))
                {
                    if (sv == null || string.IsNullOrEmpty(sv.name)) continue;
                    foreach (var hint in nameHints)
                    {
                        if (sv.name.IndexOf(hint, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var backField = sv.GetType().GetField("_slotBackImage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                                     ?? sv.GetType().GetField("SlotBackImage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                        var img = backField?.GetValue(sv) as Image;
                        if (img?.sprite != null) return img.sprite;
                    }
                }
            }
            return null;
        }

        private static Sprite? LoadBackpackGunSlotEmbeddedSprite(string resourceName)
        {
            try
            {
                if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("com.20fpsguy.backpackgunslot", out var pi) || pi?.Instance == null)
                    return null;
                using var stream = pi.Instance.GetType().Assembly.GetManifestResourceStream(resourceName);
                if (stream == null) return null;
                using var ms = new System.IO.MemoryStream();
                stream.CopyTo(ms);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                tex.LoadImage(ms.ToArray(), true);
                return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            catch { return null; }
        }

        public static string GetBackpackSlotCompatibilityText(Slot? slot)
        {
            if (slot?.Filters == null) return "";
            var excluded = new HashSet<string>(
                slot.Filters.Where(f => f?.ExcludedFilter != null).SelectMany(f => f.ExcludedFilter).Select(id => id.ToString()));
            var allowed = new HashSet<string>(
                slot.Filters.Where(f => f?.Filter != null).SelectMany(f => f.Filter).Select(id => id.ToString()).Where(id => !excluded.Contains(id)));
            var names = BackpackSlotWeaponClasses
                .Where(c => allowed.Contains(c.Id))
                .Select(c => Loc.T(c.RuName, c.EnName))
                .ToList();
            if (names.Count == 0) return "";
            return Loc.T("Подходит: ", "Fits: ") + string.Join(", ", names);
        }

        public static Sprite? GetBackpackSlotGhostSprite(Slot? slot, out bool rotateButtUp)
        {
            rotateButtUp = false;
            if (slot?.Filters == null) return null;
            const string pistols = "5447b5cf4bdc2d65278b4567";
            const string smgs = "5447b5e04bdc2d62278b4567";
            const string shotguns = "5447b6094bdc2dc3278b4567";
            const string mts255 = "60db29ce99594040e04c4a27";
            var pistolTpls = new HashSet<string>
            {
                "61a4c8884f95bc3b2c5dc96f",
                "624c2e8614da335f1e034d8c",
                "633ec7c2a6918cb895019c6c",
            };

            var excluded = new HashSet<string>(
                slot.Filters.Where(f => f?.ExcludedFilter != null).SelectMany(f => f.ExcludedFilter).Select(id => id.ToString()));
            var allowed = slot.Filters.Where(f => f?.Filter != null).SelectMany(f => f.Filter).Select(id => id.ToString())
                .Where(id => !excluded.Contains(id))
                .Select(id => pistolTpls.Contains(id) ? pistols : id == mts255 ? shotguns : id)
                .ToList();

            if (allowed.Count == 0 || allowed.Any(id => id != pistols && id != smgs && id != shotguns))
            {
                rotateButtUp = true;
                if (!_searchedRifleGhostOnce)
                {
                    _searchedRifleGhostOnce = true;
                    _bpGhostRifle = FindSlotSpriteFallback("FirstPrimaryWeapon", "PrimaryWeapon", "OnSling", "icon_slot_weapon", "weapon_slot", "Primary");
                }
                return _bpGhostRifle;
            }
            if (allowed.Contains(shotguns))
            {
                rotateButtUp = true;
                _bpGhostShotgun ??= LoadBackpackGunSlotEmbeddedSprite("BackpackGunSlot.shotgun.png");
                return _bpGhostShotgun;
            }
            if (allowed.Contains(smgs))
            {
                rotateButtUp = true;
                _bpGhostSmg ??= LoadBackpackGunSlotEmbeddedSprite("BackpackGunSlot.smg.png");
                return _bpGhostSmg;
            }
            if (!_searchedPistolGhostOnce)
            {
                _searchedPistolGhostOnce = true;
                _bpGhostPistol = FindSlotSpriteFallback("Holster");
            }
            return _bpGhostPistol;
        }

        public static void AttachBackpackSlotGhost(Transform host, Slot? slot, float hostW, float hostH)
        {
            var sprite = GetBackpackSlotGhostSprite(slot, out bool rotateButtUp);
            if (sprite == null) return;
            var ghostGo = CreateRect("SlotGhost", host, Vector2.zero, Vector2.one, new Color(1f, 1f, 1f, 0.22f));
            var img = ghostGo.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            var rt = ghostGo.GetComponent<RectTransform>();
            if (rotateButtUp)
            {
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(Math.Max(16f, hostH - 10f), Math.Max(16f, hostW - 10f));
                rt.localEulerAngles = new Vector3(0f, 0f, 90f);
            }
        }

        public static void ApplyVerticalButtUpIcon(Transform itemGo, Item? item, float hostW, float hostH)
        {
            if (itemGo == null || item == null) return;
            var sz = item.CalculateCellSize();
            if (sz.X <= sz.Y) return;
            var spriteTf = itemGo.Find("IconSprite");
            if (spriteTf == null) return;
            var rt = spriteTf.GetComponent<RectTransform>();
            if (rt == null) return;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(Math.Max(16f, hostH), Math.Max(16f, hostW));
            rt.localEulerAngles = new Vector3(0f, 0f, 90f);
        }
    }

    internal sealed class BackpackSlotCompatHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public Transform? CanvasRoot;
        public TMP_FontAsset? Font;
        public Slot? Slot;
        public string? CompatText;
        private bool _hovered;

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (CanvasRoot == null || Slot == null || Slot.ContainedItem != null || string.IsNullOrEmpty(CompatText)) return;
            _hovered = true;
            FastMenuWidgets.ShowSimpleTooltip(CanvasRoot, Font, FastMenuWidgets.GetSlotDisplayLabel(Slot), CompatText!, eventData.position);
        }

        private void Update()
        {
            if (!_hovered) return;
            if (Slot == null || Slot.ContainedItem != null)
            {
                _hovered = false;
                FastMenuWidgets.HideTooltip();
                return;
            }
            FastMenuWidgets.UpdateActiveTooltipPosition(Input.mousePosition);
        }

        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
        {
            _hovered = false;
            FastMenuWidgets.HideTooltip();
        }

        private void OnDisable()
        {
            _hovered = false;
            FastMenuWidgets.HideTooltip();
        }
    }
}
