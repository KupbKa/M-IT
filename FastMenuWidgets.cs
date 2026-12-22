using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    internal static partial class FastMenuWidgets
    {
        public static readonly Color BgBlack = new(0.0f, 0.0f, 0.0f, 1f);
        public static readonly Color PanelDark = new(0.055f, 0.060f, 0.065f, 0.98f);
        public static readonly Color SlotBg = new(0.075f, 0.082f, 0.092f, 0.96f);
        public static readonly Color BtnNormal = new(0.11f, 0.12f, 0.13f, 0.98f);
        public static readonly Color BtnActive = new(0.24f, 0.21f, 0.12f, 0.98f);
        public static readonly Color BtnDanger = new(0.28f, 0.11f, 0.10f, 0.98f);
        public static readonly Color BorderOlive = new(0.32f, 0.30f, 0.24f, 0.85f);
        public static readonly Color TextBeige = new(0.84f, 0.81f, 0.72f, 1f);
        public static readonly Color TextDim = new(0.56f, 0.54f, 0.48f, 1f);
        public static readonly Color TextGold = new(0.88f, 0.72f, 0.32f, 1f);
        public static readonly Color TextGreen = new(0.50f, 0.82f, 0.40f, 1f);
        public static readonly Color BorderInsured = new(0.96f, 0.84f, 0.14f, 1f);
        public static readonly Color SubGridBorder = new(0.29f, 0.30f, 0.32f, 0.92f);

        private static readonly Dictionary<string, Sprite?> _emptySlotSpriteCache = new(StringComparer.OrdinalIgnoreCase);

        private static bool _eqSlotAtlasLoaded;
        private static readonly Dictionary<string, Sprite> _eqSlotAtlas = new(StringComparer.OrdinalIgnoreCase);

        private static void EnsureEquipmentSlotAtlasLoaded()
        {
            if (_eqSlotAtlasLoaded) return;
            _eqSlotAtlasLoaded = true;
            try
            {
                var loaded = Resources.LoadAll<Sprite>("Slots/Equipment");
                if (loaded != null)
                {
                    foreach (var sp in loaded)
                    {
                        if (sp != null && !string.IsNullOrEmpty(sp.name) && !_eqSlotAtlas.ContainsKey(sp.name))
                            _eqSlotAtlas[sp.name] = sp;
                    }
                }
                var loadedRoot = Resources.LoadAll<Sprite>("Slots");
                if (loadedRoot != null)
                {
                    foreach (var sp in loadedRoot)
                    {
                        if (sp != null && !string.IsNullOrEmpty(sp.name) && !_eqSlotAtlas.ContainsKey("ROOT/" + sp.name))
                            _eqSlotAtlas["ROOT/" + sp.name] = sp;
                    }
                }
                FastMenuPlugin.Log?.LogInfo($"[SlotBackIcons] Loaded {_eqSlotAtlas.Count} sprites from Slots/Equipment & Slots. Names: {string.Join(", ", _eqSlotAtlas.Keys.Take(40))}");
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log?.LogWarning($"[SlotBackIcons] LoadAll failed: {ex.Message}");
            }
        }

        public static Sprite? GetEquipmentSlotBackSprite(EquipmentSlot slotType, string? realSlotName = null)
        {
            string name = !string.IsNullOrEmpty(realSlotName) ? realSlotName : slotType.ToString();
            string cacheKey = $"EQ|{slotType}|{name}";
            if (_emptySlotSpriteCache.TryGetValue(cacheKey, out var cached) && cached != null)
                return cached;

            EnsureEquipmentSlotAtlasLoaded();

            Sprite? found = null;
            try
            {
                var candidates = new List<string>();
                if (!string.IsNullOrEmpty(realSlotName)) candidates.Add(realSlotName);
                candidates.Add(slotType.ToString());
                candidates.Add(slotType.ToString().ToLowerInvariant());

                switch (slotType)
                {
                    case EquipmentSlot.FirstPrimaryWeapon:
                        candidates.AddRange(new[] { "On sling", "On belt", "FirstPrimaryWeapon", "PrimaryWeapon", "weapon_primary", "primary_weapon", "ak" });
                        break;
                    case EquipmentSlot.SecondPrimaryWeapon:
                        candidates.AddRange(new[] { "On back", "On belt", "SecondPrimaryWeapon", "PrimaryWeapon", "weapon_secondary", "secondary_weapon", "ak" });
                        break;
                    case EquipmentSlot.FaceCover:
                        candidates.AddRange(new[] { "Face cover", "face cover", "FaceCover", "Face_Cover", "face_cover", "facecover" });
                        break;
                    case EquipmentSlot.ArmorVest:
                        candidates.AddRange(new[] { "Bodyarmor", "bodyarmor", "ArmorVest", "Armor_Vest", "armor_vest" });
                        break;
                    case EquipmentSlot.TacticalVest:
                        candidates.AddRange(new[] { "TacticalVest", "Tactical_Vest", "tactical_vest" });
                        break;
                    case EquipmentSlot.SecuredContainer:
                        candidates.AddRange(new[] { "SecuredContainer", "Secured_Container", "secured_container" });
                        break;
                    case EquipmentSlot.Scabbard:
                        candidates.AddRange(new[] { "Scabbard", "scabbard", "Sheath", "sheath" });
                        break;
                    case EquipmentSlot.Backpack:
                        candidates.AddRange(new[] { "Backpack", "backpack" });
                        break;
                    case EquipmentSlot.Headwear:
                        candidates.AddRange(new[] { "Headwear", "headwear" });
                        break;
                    case EquipmentSlot.Earpiece:
                        candidates.AddRange(new[] { "Earpiece", "earpiece" });
                        break;
                    case EquipmentSlot.Eyewear:
                        candidates.AddRange(new[] { "Eyewear", "eyewear", "Goggles" });
                        break;
                    case EquipmentSlot.Holster:
                        candidates.AddRange(new[] { "Holster", "holster" });
                        break;
                    case EquipmentSlot.ArmBand:
                        candidates.AddRange(new[] { "ArmBand", "armband" });
                        break;
                }

                // 1. Exact match in preloaded atlas
                foreach (var c in candidates)
                {
                    if (string.IsNullOrEmpty(c)) continue;
                    if (_eqSlotAtlas.TryGetValue(c, out found) && found != null) break;
                    if (_eqSlotAtlas.TryGetValue("ROOT/" + c, out found) && found != null) break;
                }

                // 2. Direct ResourcesCache.Pop
                if (found == null)
                {
                    foreach (var c in candidates)
                    {
                        if (string.IsNullOrEmpty(c)) continue;
                        found = EFT.Utilities.ResourcesCache.Pop<Sprite>($"Slots/Equipment/{c}")
                             ?? EFT.Utilities.ResourcesCache.Pop<Sprite>($"Slots/Equipment/{c.ToLowerInvariant()}")
                             ?? EFT.Utilities.ResourcesCache.Pop<Sprite>($"Slots/{c}");
                        if (found != null) break;
                    }
                }

                // 3. Partial match in preloaded atlas (never match Backpack for weapons)
                if (found == null && _eqSlotAtlas.Count > 0 &&
                    slotType != EquipmentSlot.FirstPrimaryWeapon &&
                    slotType != EquipmentSlot.SecondPrimaryWeapon)
                {
                    foreach (var c in candidates)
                    {
                        if (string.IsNullOrEmpty(c) || c.Length < 4) continue;
                        var hit = _eqSlotAtlas.FirstOrDefault(kv =>
                            !kv.Key.StartsWith("ROOT/", StringComparison.Ordinal) &&
                            kv.Key.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (hit.Value != null) { found = hit.Value; break; }
                    }
                }
            }
            catch { }

            _emptySlotSpriteCache[cacheKey] = found;
            return found;
        }

        public static Sprite? GetEmptySlotIconSprite(Slot? slot)
        {
            if (slot == null) return null;
            string cacheKey = $"{slot.ID}|{slot.Name}|{slot.ParentItem?.TemplateId}";
            if (_emptySlotSpriteCache.TryGetValue(cacheKey, out var cached))
                return cached;

            Sprite? found = null;
            try
            {
                // 0. Exact vanilla EFT paths from ModSlotView.Show & SearchableSlotView.Show
                string slotName = slot.Name ?? slot.ID ?? "";
                if (!string.IsNullOrEmpty(slotName))
                {
                    if (slotName.IndexOf("plate", StringComparison.OrdinalIgnoreCase) >= 0)
                        found = EFT.Utilities.ResourcesCache.Pop<Sprite>("Slots/armor_plate");

                    found ??= EFT.Utilities.ResourcesCache.Pop<Sprite>($"Slots/{slotName}")
                          ?? EFT.Utilities.ResourcesCache.Pop<Sprite>($"Slots/{slotName.ToLowerInvariant()}")
                          ?? EFT.Utilities.ResourcesCache.Pop<Sprite>($"Slots/Equipment/{slotName}");
                }

                // 1. Check slot filters using EFT's ItemViewFactory mod / item type icon loaders
                if (found == null)
                {
                    var filters = slot.Filters;
                    if (filters != null)
                    {
                        var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instantiated
                            ? Comfort.Common.Singleton<EFT.ItemFactory>.Instance
                            : null;
                        if (factory != null)
                        {
                            foreach (var f in filters)
                            {
                                if (f?.Filter == null) continue;
                                foreach (var tplId in f.Filter)
                                {
                                    if (!factory.ItemTemplates.TryGetValue(tplId, out var tpl) || tpl == null) continue;
                                    var itemType = tpl.GetType();
                                    found = EFT.UI.DragAndDrop.ItemViewFactory.LoadModIconSprite(itemType)
                                         ?? EFT.UI.DragAndDrop.ItemViewFactory.LoadModClassIconSprite(itemType);
                                    if (found != null) break;
                                }
                                if (found != null) break;
                            }
                        }
                    }
                }

                // 2. Fallback by slot ID for weapon mods / helmet / armor slots
                if (found == null && !string.IsNullOrEmpty(slot.ID))
                {
                    string id = slot.ID.ToLowerInvariant();
                    string? modName = id.Contains("scope") || id.Contains("optic") ? "scope"
                        : id.Contains("tactical") || id.Contains("light") || id.Contains("laser") ? "tactical"
                        : id.Contains("mount") || id.Contains("rail") ? "mount"
                        : id.Contains("muzzle") || id.Contains("silencer") ? "muzzle"
                        : id.Contains("foregrip") ? "foregrip"
                        : id.Contains("pistol_grip") ? "pistol_grip"
                        : id.Contains("stock") ? "stock"
                        : id.Contains("magazine") || id.Contains("mag") ? "magazine"
                        : id.Contains("handguard") ? "handguard"
                        : id.Contains("barrel") ? "barrel"
                        : id.Contains("receiver") ? "receiver"
                        : id.Contains("sight_front") ? "sight_front"
                        : id.Contains("sight_rear") ? "sight_rear"
                        : id.Contains("charge") ? "charge"
                        : id.Contains("gas_block") ? "gas_block"
                        : id.Contains("nvg") || id.Contains("helmet") ? "nvg"
                        : id.Contains("plate") ? "gear"
                        : null;
                    if (modName != null)
                    {
                        found = EFT.Utilities.ResourcesCache.Pop<Sprite>($"Mod Tactical Types/icon_mod_{modName}")
                             ?? EFT.Utilities.ResourcesCache.Pop<Sprite>($"Mod Types/icon_type_mod_{modName}");
                    }
                }
            }
            catch { }

            _emptySlotSpriteCache[cacheKey] = found;
            return found;
        }

        private static TMP_FontAsset? _cachedTarkovFont;
        public static TMP_FontAsset? GetTarkovFont()
        {
            if (_cachedTarkovFont != null) return _cachedTarkovFont;
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            _cachedTarkovFont =
                fonts.FirstOrDefault(f => f != null && string.Equals(f.name, "Bender", StringComparison.OrdinalIgnoreCase)) ??
                fonts.FirstOrDefault(f => f != null && f.name.IndexOf("Bender", StringComparison.OrdinalIgnoreCase) >= 0 && f.name.IndexOf("Light", StringComparison.OrdinalIgnoreCase) < 0) ??
                fonts.FirstOrDefault(f => f != null && f.name.IndexOf("Bender", StringComparison.OrdinalIgnoreCase) >= 0) ??
                TMP_Settings.defaultFontAsset ??
                fonts.FirstOrDefault(f => f != null);
            return _cachedTarkovFont;
        }

        /// <summary>
        /// True for tube/internal magazines, OnlyBarrel weapons, locked mag slots, and revolver cylinders.
        /// These cannot be swapped as spare magazines and must be loaded with loose rounds directly.
        /// </summary>
        public static bool HasNonExtractableMagazine(Weapon? wep)
        {
            if (wep == null) return false;
            var magSlot = wep.GetMagazineSlot();
            var mag = wep.GetCurrentMagazine();
            return wep.ReloadMode == Weapon.EReloadMode.InternalMagazine
                || wep.ReloadMode == Weapon.EReloadMode.OnlyBarrel
                || (magSlot?.Locked ?? false)
                || mag is CylinderMagazine;
        }

        public static bool CanLoadAmmoIntoMag(Magazine? mag, Ammo? ammo)
        {
            if (mag == null || ammo == null) return false;
            if (mag is CylinderMagazine cyl)
            {
                if (cyl.Camoras == null) return false;
                return cyl.Camoras.Any(c => c != null && c.ContainedItem == null && c.CanAccept(ammo));
            }
            return mag.Count < mag.MaxCount && mag.CheckCompatibility(ammo);
        }

        public static bool CanAcceptAmmoTypeInMag(Magazine? mag, Ammo? ammo)
        {
            if (mag == null || ammo == null) return false;
            if (mag is CylinderMagazine cyl)
            {
                if (cyl.Camoras == null) return false;
                return cyl.Camoras.Any(c => c != null && c.CanAccept(ammo));
            }
            return mag.CheckCompatibility(ammo);
        }

        public static bool IsWeaponLoadableWithLooseAmmo(Weapon? wep, out Magazine? mag, out bool hasEmptyChamber)
        {
            mag = wep?.GetCurrentMagazine();
            hasEmptyChamber = wep?.Chambers != null && wep.Chambers.Any(c => c != null && c.ContainedItem == null);
            if (wep == null) return false;
            bool nonExtractable = HasNonExtractableMagazine(wep);
            if (nonExtractable && mag != null && mag.Count < mag.MaxCount)
                return true;
            if (nonExtractable && hasEmptyChamber)
                return true;
            if (wep.ReloadMode == Weapon.EReloadMode.OnlyBarrel && hasEmptyChamber)
                return true;
            return false;
        }

        /// <summary>
        /// Builds a load operation for a magazine (including inserted internal mags and revolver cylinders).
        /// For CylinderMagazine, loads 1 round into the first empty camora slot.
        /// For inserted internal magazines, uses ApplyWithoutRestrictions since Magazine.ApplyItem rejects Slot parents.
        /// </summary>
        public static Diz.LanguageExtensions.OperationResult ApplyAmmoToMag(InventoryController invController, Magazine mag, Ammo ammo, int count, bool simulate)
        {
            if (mag is CylinderMagazine cyl && cyl.Camoras != null)
            {
                foreach (var camora in cyl.Camoras)
                {
                    if (camora == null || camora.ContainedItem != null || !camora.CanAccept(ammo)) continue;
                    var addr = camora.CreateItemAddress();
                    if (ammo.StackObjectsCount <= 1)
                    {
                        var mv = ItemManipulator.Move(ammo, addr, invController, simulate);
                        if (mv.Succeeded) return mv;
                    }
                    else
                    {
                        var sp = ItemManipulator.SplitExact(ammo, 1, addr, invController, invController, simulate);
                        if (sp.Succeeded) return sp;
                    }
                }
                return new CannotApplyItemError(ammo, mag);
            }

            if (mag.Parent?.Container is Slot && mag.GetRootMergedItem() is Weapon parentWep && parentWep.SupportsInternalReload)
                return mag.ApplyWithoutRestrictions(invController, ammo, count, simulate);

            return mag.Apply(invController, ammo, count, simulate);
        }

        public static async System.Threading.Tasks.Task LoadAmmoStacksIntoWeaponAsync(
            InventoryController invController, Weapon wep, List<Ammo> stacks)
        {
            if (invController == null || wep == null || stacks == null || stacks.Count == 0) return;

            // 1. Charge empty chamber(s) first (1 round per empty chamber)
            if (wep.Chambers != null)
            {
                foreach (var ch in wep.Chambers)
                {
                    if (ch == null || ch.ContainedItem != null) continue;
                    var st = stacks.FirstOrDefault(s => s != null && s.StackObjectsCount > 0 && s.Parent?.Container != null && ch.CanAccept(s));
                    if (st == null) break;
                    if (st.StackObjectsCount <= 1)
                    {
                        var mv = ItemManipulator.Move(st, ch.CreateItemAddress(), invController, true);
                        if (mv.Succeeded) await invController.TryRunNetworkTransaction(mv, null);
                    }
                    else
                    {
                        var sp = ItemManipulator.SplitExact(st, 1, ch.CreateItemAddress(), invController, invController, true);
                        if (sp.Succeeded) await invController.TryRunNetworkTransaction(sp, null);
                    }
                }
            }

            // 2. Charge magazine / cylinder camoras directly without detaching
            var mag = wep.GetCurrentMagazine();
            if (mag != null)
            {
                if (mag is CylinderMagazine cyl && cyl.Camoras != null)
                {
                    foreach (var camora in cyl.Camoras)
                    {
                        if (camora == null || camora.ContainedItem != null) continue;
                        var st = stacks.FirstOrDefault(s => s != null && s.StackObjectsCount > 0 && s.Parent?.Container != null && camora.CanAccept(s));
                        if (st == null) break;
                        if (st.StackObjectsCount <= 1)
                        {
                            var mv = ItemManipulator.Move(st, camora.CreateItemAddress(), invController, true);
                            if (mv.Succeeded) await invController.TryRunNetworkTransaction(mv, null);
                        }
                        else
                        {
                            var sp = ItemManipulator.SplitExact(st, 1, camora.CreateItemAddress(), invController, invController, true);
                            if (sp.Succeeded) await invController.TryRunNetworkTransaction(sp, null);
                        }
                    }
                }
                else
                {
                    foreach (var st in stacks)
                    {
                        if (mag.Count >= mag.MaxCount) break;
                        if (st == null || st.StackObjectsCount <= 0 || st.Parent?.Container == null) continue;
                        int need = Math.Min(st.StackObjectsCount, mag.MaxCount - mag.Count);
                        if (need <= 0) break;
                        var loadRes = ApplyAmmoToMag(invController, mag, st, need, true);
                        if (loadRes.Succeeded)
                            await invController.TryRunNetworkTransaction(loadRes, null);
                    }
                }
            }

            CustomDragState.OnStashRefreshRequested?.Invoke();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        public static async System.Threading.Tasks.Task UnloadAmmoFromMagazineSmartAsync(InventoryController invController, Magazine mag, Item sourceOwner)
        {
            if (invController == null || mag == null) return;
            if (mag is CylinderMagazine cyl && cyl.Camoras != null)
            {
                foreach (var camora in cyl.Camoras)
                {
                    var round = camora?.ContainedItem;
                    if (round != null)
                        CustomDragState.UnloadItemSmart(invController, round, sourceOwner);
                }
                await System.Threading.Tasks.Task.CompletedTask;
                return;
            }
            await invController.UnloadMagazine(mag, false);
        }

        public static bool IsWeaponInoperable(Item? item, out List<string> missingNames)
        {
            missingNames = new List<string>();
            if (item is not Weapon w || w.MissingVitalParts == null) return false;
            foreach (var sl in w.MissingVitalParts)
            {
                if (sl == null) continue;
                string nm = !string.IsNullOrEmpty(sl.Name) ? Loc.Key(sl.Name) : sl.ID;
                if (!string.IsNullOrEmpty(nm) && !missingNames.Contains(nm))
                    missingNames.Add(nm);
            }
            return missingNames.Count > 0;
        }

        public static Color GetItemTileBackgroundColor(Item? item)
        {
            if (item != null && item.BackgroundColor != JsonType.TaxonomyColor.@default)
            {
                if (item.BackgroundColor == JsonType.TaxonomyColor.black)
                    return new Color(0.10f, 0.11f, 0.12f, 0.96f);
                Color c = JsonType.TaxonomyColorExtension.ToColor(item.BackgroundColor);
                Color clamped = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
                Color tinted = Color.Lerp(new Color(0.08f, 0.09f, 0.10f, 1f), clamped, 0.38f);
                return new Color(tinted.r, tinted.g, tinted.b, 0.92f);
            }
            return new Color(0.10f, 0.11f, 0.12f, 0.96f);
        }

        public static Color GetItemBorderColor(Item? item)
        {
            if (IsWeaponInoperable(item, out _))
                return new Color(0.88f, 0.20f, 0.20f, 1f);
            return item != null && CustomDragState.TradingSession?.InsuranceCompany?.Insured(item.Id) == true
                ? BorderInsured
                : BorderOlive;
        }

        public static void ApplyIconRotation(RectTransform irt, ItemRotation rot, int w, int h, float cellSize)
        {
            if (irt == null) return;
            if (rot == ItemRotation.Vertical)
            {
                irt.anchorMin = new Vector2(0.5f, 0.5f);
                irt.anchorMax = new Vector2(0.5f, 0.5f);
                irt.pivot = new Vector2(0.5f, 0.5f);
                irt.anchoredPosition = Vector2.zero;
                irt.sizeDelta = new Vector2(Mathf.Max(8f, h * cellSize - 4f) * 0.92f, Mathf.Max(8f, w * cellSize - 4f) * 0.92f);
                irt.localEulerAngles = new Vector3(0f, 0f, -90f);
            }
            else
            {
                irt.anchorMin = new Vector2(0.04f, 0.04f);
                irt.anchorMax = new Vector2(0.96f, 0.96f);
                irt.pivot = new Vector2(0.5f, 0.5f);
                irt.anchoredPosition = Vector2.zero;
                irt.offsetMin = Vector2.zero;
                irt.offsetMax = Vector2.zero;
                irt.localEulerAngles = Vector3.zero;
            }
        }


        public static GameObject CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = color;
            return go;
        }

        public static void ApplyAdaptiveCanvasScale(CanvasScaler? scaler)
        {
            if (scaler == null) return;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        public static Vector2 GetCanvasScale(RectTransform? rt)
        {
            if (rt != null)
            {
                var canvas = rt.GetComponentInParent<Canvas>();
                if (canvas != null && canvas.scaleFactor > 0.01f)
                    return new Vector2(canvas.scaleFactor, canvas.scaleFactor);
                float lx = rt.lossyScale.x > 0.01f ? rt.lossyScale.x : 1f;
                float ly = rt.lossyScale.y > 0.01f ? rt.lossyScale.y : 1f;
                return new Vector2(lx, ly);
            }
            return Vector2.one;
        }

        public static Vector2 GetCanvasScreenSize(RectTransform? rt)
        {
            var s = GetCanvasScale(rt);
            return new Vector2(Screen.width / s.x, Screen.height / s.y);
        }

        public static GameObject CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color bgColor, Color borderColor)
        {
            var go = CreateRect(name, parent, anchorMin, anchorMax, bgColor);
            var outl = go.AddComponent<Outline>();
            outl.effectColor = borderColor;
            outl.effectDistance = new Vector2(1f, -1f);
            return go;
        }

        private static readonly Dictionary<TMP_FontAsset, Material> _itemShadowMats = new();

        public static void ApplyItemTextShadow(TextMeshProUGUI? tmp, TMP_FontAsset? font = null)
        {
            if (tmp == null) return;
            var f = font ?? tmp.font;
            if (f == null || f.material == null) return;
            if (!_itemShadowMats.TryGetValue(f, out var mat) || mat == null)
            {
                mat = new Material(f.material);
                mat.EnableKeyword("OUTLINE_ON");
                mat.EnableKeyword("UNDERLAY_ON");
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.12f);
                mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(0, 0, 0, 235));
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.5f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.5f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.25f);
                mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.12f);
                mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.90f));
                _itemShadowMats[f] = mat;
            }
            tmp.fontSharedMaterial = mat;
        }

        public static TextMeshProUGUI CreateText(Transform parent, TMP_FontAsset? font, string text, float fontSize,
            Vector2 anchorMin, Vector2 anchorMax, TextAlignmentOptions align, Color color, bool raycast = false)
        {
            fontSize = Mathf.Max(12f, fontSize);
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            var resolvedFont = font ?? GetTarkovFont();
            if (resolvedFont != null) tmp.font = resolvedFont;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = raycast;
            tmp.enableWordWrapping = true;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            return tmp;
        }

        public static Button CreateButton(Transform parent, TMP_FontAsset? font, string label, float fontSize,
            Color bgColor, Color textColor, Action? onClick)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgColor;
            var outl = go.GetComponent<Outline>();
            outl.effectColor = BorderOlive;
            outl.effectDistance = new Vector2(1f, -1f);

            var btn = go.GetComponent<Button>();
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            CreateText(go.transform, font, label, fontSize, new Vector2(0.04f, 0f), new Vector2(0.96f, 1f),
                TextAlignmentOptions.Center, textColor);
            return btn;
        }

        public static TMP_InputField CreateInputField(Transform parent, TMP_FontAsset? font, string placeholder, float fontSize,
            Vector2 anchorMin, Vector2 anchorMax)
        {
            var box = CreatePanel("InputField", parent, anchorMin, anchorMax, new Color(0.07f, 0.075f, 0.085f, 1f), BorderOlive);
            box.SetActive(false);
            var input = box.AddComponent<TMP_InputField>();
            var area = CreateRect("TextArea", box.transform, Vector2.zero, Vector2.one, Color.clear);
            area.GetComponent<Image>().raycastTarget = false;
            area.AddComponent<RectMask2D>();
            var art = area.GetComponent<RectTransform>();
            art.offsetMin = new Vector2(6f, 2f);
            art.offsetMax = new Vector2(-6f, -2f);
            var ph = CreateText(area.transform, font, placeholder, fontSize, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, TextDim);
            ph.raycastTarget = false;
            var txt = CreateText(area.transform, font, "", fontSize, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, TextBeige);
            txt.raycastTarget = false;
            input.targetGraphic = box.GetComponent<Image>();
            input.textViewport = art;
            input.placeholder = ph;
            input.textComponent = txt;
            if (font != null) input.fontAsset = font;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.richText = false;
            input.customCaretColor = true;
            input.caretColor = Color.white;
            input.caretWidth = 2;
            input.caretBlinkRate = 0.85f;
            input.selectionColor = new Color(0.28f, 0.55f, 0.90f, 0.50f);
            box.SetActive(true);
            return input;
        }

        public static (ScrollRect scroll, RectTransform content) CreateVerticalScroll(Transform parent, string name, float sensitivity = 38f, bool allowBoxSelectDrag = false)
        {
            var scrollType = allowBoxSelectDrag ? typeof(BoxSelectScrollRect) : typeof(ScrollRect);
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), scrollType, typeof(RectMask2D));
            scrollGo.transform.SetParent(parent, false);
            var sImg = scrollGo.GetComponent<Image>();
            sImg.color = Color.clear;
            sImg.raycastTarget = true;
            var srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(4f, 4f);
            srt.offsetMax = new Vector2(-18f, -4f);

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var crt = contentGo.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = Vector2.zero;

            var sbGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(parent, false);
            var sbrt = sbGo.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(1f, 0f);
            sbrt.anchorMax = new Vector2(1f, 1f);
            sbrt.offsetMin = new Vector2(-15f, 4f);
            sbrt.offsetMax = new Vector2(-4f, -4f);
            sbGo.GetComponent<Image>().color = new Color(0.06f, 0.065f, 0.07f, 1f);

            var slide = new GameObject("SlidingArea", typeof(RectTransform));
            slide.transform.SetParent(sbGo.transform, false);
            var slrt = slide.GetComponent<RectTransform>();
            slrt.anchorMin = Vector2.zero;
            slrt.anchorMax = Vector2.one;
            slrt.offsetMin = new Vector2(1f, 2f);
            slrt.offsetMax = new Vector2(-1f, -2f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(slide.transform, false);
            var hrt = handle.GetComponent<RectTransform>();
            hrt.anchorMin = Vector2.zero;
            hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero;
            hrt.offsetMax = Vector2.zero;
            var himg = handle.GetComponent<Image>();
            himg.color = new Color(0.42f, 0.40f, 0.32f, 0.95f);

            var sb = sbGo.GetComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.targetGraphic = himg;
            sb.handleRect = hrt;

            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = srt;
            sr.content = crt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            sr.scrollSensitivity = sensitivity;

            return (sr, crt);
        }

        private static GameObject? _activeContextMenu;
        private static GameObject? _activeSubmenu;
        public static bool IsContextMenuOpen => _activeContextMenu != null;

        public static void CloseSubmenu()
        {
            if (_activeSubmenu != null)
            {
                UnityEngine.Object.Destroy(_activeSubmenu);
                _activeSubmenu = null;
            }
        }

        public static void CloseContextMenu()
        {
            CloseSubmenu();
            if (_activeContextMenu != null)
            {
                UnityEngine.Object.Destroy(_activeContextMenu);
                _activeContextMenu = null;
            }
        }

        private static readonly Dictionary<string, Sprite?> _ctxIconCache = new(StringComparer.OrdinalIgnoreCase);

        private static Sprite? LoadEftContextIcon(string iconName)
        {
            if (string.IsNullOrEmpty(iconName)) return null;
            if (_ctxIconCache.TryGetValue(iconName, out var cached)) return cached;
            Sprite? sp = null;
            try
            {
                sp = EFT.Utilities.ResourcesCache.Pop<Sprite>($"Characteristics/Icons/{iconName}")
                  ?? EFT.Utilities.ResourcesCache.Pop<Sprite>($"Characteristics/Icons/{iconName.ToLowerInvariant()}");
            }
            catch { }
            _ctxIconCache[iconName] = sp;
            return sp;
        }

        private static Sprite? TryGetContextActionIcon(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string s = label.ToUpperInvariant();
            string? key = s.Contains("INSPECT") || s.Contains("ОСМОТР") || s.Contains("EXAMINE") || s.Contains("ИЗУЧ") ? "Inspect"
                : s.Contains("UNLOAD AMMO") || s.Contains("ДОСТАТЬ ПАТРОНЫ") || s.Contains("РАЗРЯДИТЬ ПАТРОНЫ") ? "UnloadAmmo"
                : s.Contains("LOAD AMMO") || s.Contains("ЗАРЯДИТЬ") ? "LoadAmmo"
                : s.Contains("UNLOAD") || s.Contains("РАЗРЯДИТЬ") || s.Contains("СНЯТЬ МАГАЗИН") ? "Unload"
                : s.Contains("RELOAD") || s.Contains("ПЕРЕЗАРЯД") ? "Reload"
                : s.Contains("CHECK MAG") || s.Contains("ПРОВЕРИТЬ МАГ") ? "CheckMagazine"
                : s.Contains("UNINSTALL") || s.Contains("СНЯТЬ") ? "Uninstall"
                : s.Contains("INSTALL") || s.Contains("УСТАНОВ") ? "Install"
                : s.Contains("INSURE") || s.Contains("ЗАСТРАХ") || s.Contains("СТРАХ") ? "Insure"
                : s.Contains("REPAIR") || s.Contains("ПОЧИН") || s.Contains("РЕМОНТ") ? "Repair"
                : s.Contains("EQUIP") && !s.Contains("UNEQUIP") || s.Contains("НАДЕТЬ") ? "Equip"
                : s.Contains("UNEQUIP") || s.Contains("РАЗОРУЖ") ? "Unequip"
                : s.Contains("MODDING") || s.Contains("МОДИФ") ? "Modding"
                : s.Contains("EDIT BUILD") || s.Contains("СБОРК") ? "EditBuild"
                : s.Contains("DISASSEMBLE") || s.Contains("РАЗОБР") ? "Disassemble"
                : s.Contains("FILTER") || s.Contains("ФИЛЬТР") || s.Contains("БАРАХОЛК") ? "FilterSearch"
                : s.Contains("LINKED") || s.Contains("СВЯЗАН") ? "LinkedSearch"
                : s.Contains("REQUIRED") || s.Contains("NEEDED") || s.Contains("НЕОБХОДИМ") ? "NeededSearch"
                : s.Contains("RESET TAG") || s.Contains("СБРОС ТЕГ") ? "ResetTag"
                : s.Contains("TAG") || s.Contains("ТЕГ") || s.Contains("МЕТК") ? "Tag"
                : s.Contains("WISHLIST") || s.Contains("ЖЕЛАЕМ") ? "AddToWishlist"
                : s.Contains("DISCARD") || s.Contains("DELETE") || s.Contains("ВЫБРОС") || s.Contains("ВЫКИН") || s.Contains("УДАЛ") ? "Discard"
                : s.Contains("USE ALL") || s.Contains("ИСПОЛЬЗ. ВС") ? "UseAll"
                : s.Contains("USE") || s.Contains("ИСПОЛЬЗ") || s.Contains("ПРИМЕН") ? "Use"
                : s.Contains("HEAL") || s.Contains("ВЫЛЕЧ") ? "HealAll"
                : s.Contains("OPEN") || s.Contains("ОТКРЫТ") ? "Open"
                : s.Contains("UNPACK") || s.Contains("РАСПАК") ? "Unpack"
                : s.Contains("TOP UP") || s.Contains("ПОПОЛН") ? "TopUp"
                : s.Contains("UNFOLD") || s.Contains("РАЗЛОЖ") ? "Unfold"
                : s.Contains("FOLD") || s.Contains("СЛОЖ") ? "Fold"
                : s.Contains("UNPIN") || s.Contains("ОТКРЕП") ? "SetUnPin"
                : s.Contains("PIN") || s.Contains("ЗАКРЕП") ? "SetPin"
                : s.Contains("UNLOCK") || s.Contains("РАЗБЛОК") ? "SetUnLock"
                : s.Contains("LOCK") || s.Contains("ЗАБЛОК") ? "SetLock"
                : s.Contains("TURN ON") || s.Contains("ВКЛЮЧ") ? "TurnOn"
                : s.Contains("TURN OFF") || s.Contains("ВЫКЛЮЧ") ? "TurnOff"
                : s.Contains("PRESET") || s.Contains("СНАРЯЖЕНИЕ МАГАЗИН") ? "ApplyMagPreset"
                : null;
            return key != null ? LoadEftContextIcon(key) : null;
        }

        private static Button CreateContextMenuButton(Transform parent, TMP_FontAsset? font, string label, Color textColor, Action? onClick)
        {
            string upper = (label ?? "").ToUpperInvariant();
            bool isDiscard = upper.Contains("DISCARD") || upper.Contains("DELETE") || upper.Contains("ВЫБРОС") || upper.Contains("ВЫКИН") || upper.Contains("УДАЛИТЬ");
            bool isWishlist = upper.Contains("WISHLIST") || upper.Contains("ЖЕЛАЕМ") || upper.Contains("ИЗБРАН");
            bool hasSubmenu = label != null && (label.Contains("▸") || label.Contains(">"));

            Color bgNormal = isDiscard ? new Color(0.24f, 0.065f, 0.065f, 0.96f)
                           : isWishlist ? new Color(0.075f, 0.17f, 0.23f, 0.96f)
                           : new Color(0.105f, 0.115f, 0.125f, 0.96f);
            Color bgHover = isDiscard ? new Color(0.36f, 0.10f, 0.10f, 0.98f)
                          : isWishlist ? new Color(0.11f, 0.25f, 0.34f, 0.98f)
                          : new Color(0.175f, 0.195f, 0.215f, 0.98f);
            Color bgPressed = isDiscard ? new Color(0.45f, 0.12f, 0.12f, 1f)
                            : isWishlist ? new Color(0.14f, 0.30f, 0.40f, 1f)
                            : new Color(0.22f, 0.245f, 0.27f, 1f);

            var go = new GameObject("CtxBtn_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = bgNormal;
            img.canvasRenderer.SetColor(bgNormal);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.ColorTint;
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(bgHover.r / Mathf.Max(0.01f, bgNormal.r), bgHover.g / Mathf.Max(0.01f, bgNormal.g), bgHover.b / Mathf.Max(0.01f, bgNormal.b), 1f);
            cb.pressedColor = new Color(bgPressed.r / Mathf.Max(0.01f, bgNormal.r), bgPressed.g / Mathf.Max(0.01f, bgNormal.g), bgPressed.b / Mathf.Max(0.01f, bgNormal.b), 1f);
            cb.selectedColor = cb.highlightedColor;
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0f;
            btn.colors = cb;
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            go.GetComponent<LayoutElement>().preferredHeight = 25f;

            // Thin bottom separator line like vanilla EFT context menu
            CreateRect("Sep", go.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Color(0.03f, 0.035f, 0.04f, 0.95f))
                .GetComponent<RectTransform>().offsetMax = new Vector2(0f, 1f);

            // Left icon column (original EFT Characteristics/Icons/* sprite)
            var iconSprite = TryGetContextActionIcon(label ?? "");
            if (iconSprite != null)
            {
                var icGo = CreateRect("Icon", go.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Color(0.86f, 0.88f, 0.90f, 0.92f));
                var irt = icGo.GetComponent<RectTransform>();
                irt.pivot = new Vector2(0.5f, 0.5f);
                irt.anchoredPosition = new Vector2(14f, 0f);
                irt.sizeDelta = new Vector2(17f, 17f);
                var iImg = icGo.GetComponent<Image>();
                iImg.sprite = iconSprite;
                iImg.preserveAspect = true;
                iImg.raycastTarget = false;
            }

            string cleanText = (label ?? "").Replace("  ▸", "").Replace("▸", "").Trim();
            Color finalTextColor = isDiscard ? new Color(0.95f, 0.82f, 0.82f, 1f) : new Color(0.87f, 0.89f, 0.91f, 1f);
            var txt = CreateText(go.transform, font, cleanText, 12f, new Vector2(0f, 0f), new Vector2(1f, 1f),
                TextAlignmentOptions.MidlineLeft, finalTextColor);
            txt.rectTransform.offsetMin = new Vector2(30f, 0f);
            txt.rectTransform.offsetMax = new Vector2(hasSubmenu ? -20f : -6f, 0f);

            if (hasSubmenu)
            {
                var arrow = CreateText(go.transform, font, ">", 12f, new Vector2(1f, 0f), new Vector2(1f, 1f),
                    TextAlignmentOptions.MidlineRight, new Color(0.75f, 0.78f, 0.82f, 0.95f));
                arrow.rectTransform.offsetMin = new Vector2(-18f, 0f);
                arrow.rectTransform.offsetMax = new Vector2(-6f, 0f);
            }

            return btn;
        }

        private static void OpenContextSubmenu(
            Transform blockerTransform,
            RectTransform parentBtnRt,
            TMP_FontAsset? font,
            List<(string Label, Color Color, Action OnClick)> entries,
            float width = 228f)
        {
            CloseSubmenu();
            if (blockerTransform == null || parentBtnRt == null || entries == null || entries.Count == 0) return;

            var sub = CreatePanel("ItemContextSubmenu", blockerTransform, Vector2.zero, Vector2.zero,
                new Color(0.06f, 0.065f, 0.075f, 0.99f), BorderOlive);
            var srt = sub.GetComponent<RectTransform>();
            srt.pivot = new Vector2(0f, 1f);
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.zero;
            Vector2 sc = GetCanvasScale(srt);

            int count = entries.Count;
            float subH = 8f + count * 25f + Math.Max(0, count - 1) * 3f;
            srt.sizeDelta = new Vector2(width, subH);

            var corners = new Vector3[4];
            parentBtnRt.GetWorldCorners(corners);
            // corners[2] = top-right, corners[1] = top-left
            float posX = corners[2].x + 2f * sc.x;
            if (posX + width * sc.x > Screen.width - 8f)
                posX = Mathf.Max(8f, corners[1].x - width * sc.x - 2f * sc.x);
            float posY = Mathf.Clamp(corners[2].y, subH * sc.y + 8f, Math.Max(subH * sc.y + 8f, Screen.height - 8f));
            srt.position = new Vector2(posX, posY);

            var svlg = sub.AddComponent<VerticalLayoutGroup>();
            svlg.padding = new RectOffset(1, 1, 1, 1);
            svlg.spacing = 0f;
            svlg.childControlWidth = true;
            svlg.childControlHeight = true;
            svlg.childForceExpandWidth = true;
            svlg.childForceExpandHeight = false;

            foreach (var entry in entries)
            {
                var cap = entry.OnClick;
                CreateContextMenuButton(sub.transform, font, entry.Label, entry.Color, () =>
                {
                    CloseContextMenu();
                    cap();
                });
            }

            _activeSubmenu = sub;
        }


        public static bool CanRepairItemOrChildren(Item? item)
        {
            if (item == null) return false;
            if (item is CompoundItem ci)
            {
                foreach (var sub in ci.GetAllItems())
                {
                    var rep = sub?.GetItemComponent<RepairableComponent>();
                    if (rep != null && rep.MaxDurability - rep.Durability > 0.05f)
                        return true;
                }
                return false;
            }
            var direct = item.GetItemComponent<RepairableComponent>();
            return direct != null && direct.MaxDurability - direct.Durability > 0.05f;
        }

        private sealed class ContextMenuBlockerHandler : MonoBehaviour
        {
            private int _createdFrame;

            private void Awake()
            {
                _createdFrame = Time.frameCount;
            }

            private void Update()
            {
                if (Time.frameCount <= _createdFrame) return;
                if (!Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1) && !Input.GetMouseButtonDown(2)) return;

                Vector2 mousePos = Input.mousePosition;
                for (int i = 0; i < transform.childCount; i++)
                {
                    if (transform.GetChild(i) is RectTransform childRt &&
                        childRt.gameObject.activeInHierarchy &&
                        RectTransformUtility.RectangleContainsScreenPoint(childRt, mousePos, null))
                    {
                        return;
                    }
                }
                CloseContextMenu();
            }
        }

        public static GameObject CreateContextMenuBlocker(Transform canvasRoot)
        {
            CloseContextMenu();
            var blocker = CreateRect("ContextMenuBlocker", canvasRoot, Vector2.zero, Vector2.one, Color.clear);
            var img = blocker.GetComponent<Image>();
            if (img != null) img.raycastTarget = false;
            blocker.AddComponent<ContextMenuBlockerHandler>();
            _activeContextMenu = blocker;
            return blocker;
        }

        public static void ShowItemContextMenu(Transform canvasRoot, TMP_FontAsset? font, InventoryController invController, Item item, Vector2 screenPos, bool isCharacterView = false, bool hideManageOptions = false, bool readOnlyShopItem = false)
        {
            CloseContextMenu();
            if (canvasRoot == null || invController == null || item == null) return;
            if (readOnlyShopItem) hideManageOptions = true;
            try
            {
            var blocker = CreateContextMenuBlocker(canvasRoot);

            var menu = CreatePanel("ItemContextMenu", blocker.transform, Vector2.zero, Vector2.zero,
                new Color(0.06f, 0.065f, 0.075f, 0.99f), BorderOlive);
            var mrt = menu.GetComponent<RectTransform>();
            mrt.pivot = new Vector2(0f, 1f);
            mrt.anchorMin = new Vector2(0f, 0f);
            mrt.anchorMax = new Vector2(0f, 0f);
            Vector2 sc = GetCanvasScale(mrt);
            float clampedX = Mathf.Clamp(screenPos.x, 8f, Math.Max(8f, Screen.width - 210f * sc.x));
            float clampedY = Mathf.Clamp(screenPos.y, 260f * sc.y, Math.Max(260f * sc.y, Screen.height - 8f));
            mrt.position = new Vector2(clampedX, clampedY);
            mrt.sizeDelta = new Vector2(204f, 10f);

            var vlg = menu.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 3f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            int optionCount = 0;
            void AddOption(string label, Color textColor, Action action)
            {
                optionCount++;
                CreateContextMenuButton(menu.transform, font, label, textColor, () =>
                {
                    CloseContextMenu();
                    action();
                });
            }

            bool inRaid = CustomDragState.IsActuallyInRaid;

            if (!invController.Examined(item))
            {
                AddOption(Loc.Eft("EXAMINE").ToUpperInvariant(), TextBeige, () =>
                {
                    string tplId = item.StringTemplateId;
                    invController.Examine(item, _ =>
                    {
                        CustomDragState.NotifyItemExamined(tplId);
                        CustomDragState.OnRefreshRequested?.Invoke();
                    });
                });
            }

            if (readOnlyShopItem)
            {
                AddOption(Loc.T("ОСМОТР", "INSPECT"), TextBeige, () =>
                    CustomInspectWindow.Open(item, canvasRoot, font, invController: null));
            }

            bool isEquipped = item.CurrentAddress != null && item.Parent?.Container?.ParentItem == invController.Inventory?.Equipment;

            if (!hideManageOptions)
            {
                if (inRaid && (item is FoodDrink || item is Meds))
                    AddOption(Loc.T("ИНФО", "INSPECT"), TextBeige, () => CustomInspectWindow.Open(item, canvasRoot, font, invController));
                if (!inRaid && !isEquipped && item is Weapon w)
                    AddOption(Loc.T("СБОРКА", "EDIT PRESET"), TextBeige, () => FastMenuUI.OpenGuidedBuildForWeapon(w));
                if ((!inRaid && ItemTagSupport.CanTagItem(item)) || (inRaid && item is Magazine))
                    AddOption(Loc.T("ТЕГ", "TAG"), TextBeige, () => ItemTagSupport.OpenTagEditorWindow(canvasRoot, font, invController, item));
                if (!inRaid && CustomDragState.OnRepairItemsRequested != null &&
                    ReferenceEquals(item.Owner, invController) && CanRepairItemOrChildren(item))
                {
                    AddOption(Loc.Eft("REPAIR").ToUpperInvariant(), TextBeige, () =>
                    {
                        _ = CustomDragState.OnRepairItemsRequested(new List<Item> { item });
                    });
                }
            }

            bool isStackableRefill = !readOnlyShopItem && (item is Ammo
                || item.StringTemplateId == "5449016a4bdc2d6f028b456f"
                || item.StringTemplateId == "5696686a4bdc2da3298b456a"
                || item.StringTemplateId == "569668774bdc2da2298b4568"
                || item.StringTemplateId == "5d235b4d86f7742e017bc88a"
                || item.GetType().Name.IndexOf("Money", StringComparison.OrdinalIgnoreCase) >= 0)
                && item.StackObjectsCount < item.StackMaxSize
                && ReferenceEquals(item.Owner, invController);

            if (isStackableRefill)
            {
                AddOption(Loc.T("ПОПОЛНИТЬ", "TOP UP"), TextBeige, async () =>
                {
                    IEnumerable<Item> CollectSearchItems()
                    {
                        var roots = new List<CompoundItem>();
                        if (invController.Inventory?.Stash != null) roots.Add(invController.Inventory.Stash);
                        if (invController.Inventory?.SortingTable != null) roots.Add(invController.Inventory.SortingTable);
                        if (invController.Inventory?.Equipment != null) roots.Add(invController.Inventory.Equipment);
                        if (inRaid && InRaidInventoryHUD.ActiveLootContainer != null) roots.Add(InRaidInventoryHUD.ActiveLootContainer);
                        return roots.SelectMany(r => r.GetAllItems());
                    }

                    async System.Threading.Tasks.Task MergeLooseSourcesAsync()
                    {
                        var sources = CollectSearchItems()
                            .Where(a => a != null && a != item && a.StringTemplateId == item.StringTemplateId && a.StackObjectsCount > 0 &&
                                        a.Parent?.Container?.ParentItem is not AmmoBox &&
                                        a.Parent?.Container?.ParentItem is not Magazine &&
                                        a.Parent?.Container?.ParentItem is not Weapon)
                            .OrderBy(a => a.StackObjectsCount)
                            .ToList();
                        foreach (var src in sources)
                        {
                            if (item.StackObjectsCount >= item.StackMaxSize) break;
                            int space = item.StackMaxSize - item.StackObjectsCount;
                            if (src.StackObjectsCount <= space)
                            {
                                var op = ItemManipulator.Merge(src, item, invController, true);
                                if (op.Succeeded) await invController.TryRunNetworkTransaction(op, null);
                            }
                            else
                            {
                                var op = ItemManipulator.TransferMax(src, item, space, invController, true);
                                if (op.Succeeded) await invController.TryRunNetworkTransaction(op, null);
                            }
                        }
                    }

                    await MergeLooseSourcesAsync();

                    if (!inRaid && item is Ammo && item.StackObjectsCount < item.StackMaxSize)
                    {
                        var matchingBoxes = CollectSearchItems()
                            .OfType<AmmoBox>()
                            .Where(ab => ab.Count > 0 && ab.Cartridges?.Items?.FirstOrDefault() is Ammo ba && ba.StringTemplateId == item.StringTemplateId)
                            .ToList();
                        foreach (var box in matchingBoxes)
                        {
                            if (item.StackObjectsCount >= item.StackMaxSize) break;
                            await UnpackAmmoBoxAsync(invController, box);
                            await MergeLooseSourcesAsync();
                        }
                    }

                    CustomDragState.OnRefreshRequested?.Invoke();
                });
            }

            if (!hideManageOptions && item is Magazine mag)
            {
                if (inRaid && !invController.CheckedMagazine(mag))
                {
                    AddOption(Loc.T("ПРОВЕРИТЬ МАГАЗИН", "CHECK MAGAZINE"), TextGold, () =>
                    {
                        InRaidInventoryHUD.StartMagazineCheck(invController, mag);
                    });
                }
                if (mag.Count < mag.MaxCount && ReferenceEquals(item.Owner, invController))
                {
                    var compatList = new List<(Ammo Stack, int Tier)>();
                    var seenAmmoIds = new HashSet<string>();
                    void ScanAmmoSource(CompoundItem? root, int looseTier, int? magTier)
                    {
                        if (root == null) return;
                        foreach (var it in root.GetAllItems())
                        {
                            if (it is Ammo am && am.StackObjectsCount > 0 && am.Parent?.Container != null &&
                                !CustomDragState.IsItemLockedOrInLockedContainer(am) &&
                                CanAcceptAmmoTypeInMag(mag, am) &&
                                seenAmmoIds.Add(am.Id))
                            {
                                bool insideMag = am.Parent.Container.ParentItem is Magazine;
                                if (insideMag)
                                {
                                    if (magTier.HasValue) compatList.Add((am, magTier.Value));
                                }
                                else
                                {
                                    compatList.Add((am, looseTier));
                                }
                            }
                        }
                    }

                    if (inRaid)
                    {
                        // В рейде: только свободные патроны из инвентаря игрока (не из других магазинов)
                        ScanAmmoSource(invController.Inventory?.Equipment, 0, null);
                    }
                    else
                    {
                        // В меню: 1) свободные в схроне, 2) из магазинов в схроне, 3) свободные в инвентаре игрока (не из магазинов игрока)
                        ScanAmmoSource(invController.Inventory?.Stash, 0, 1);
                        ScanAmmoSource(invController.Inventory?.Equipment, 2, null);
                    }

                    var ammoGroups = compatList
                        .GroupBy(x => x.Stack.StringTemplateId)
                        .Select(g => (
                            Name: Loc.ItemShortName(g.First().Stack),
                            Total: g.Sum(x => x.Stack.StackObjectsCount),
                            BestTier: g.Min(x => x.Tier),
                            Stacks: g.OrderBy(x => x.Tier).ThenByDescending(x => x.Stack.StackObjectsCount).Select(x => x.Stack).ToList()
                        ))
                        .OrderBy(g => g.BestTier)
                        .ThenByDescending(g => g.Total)
                        .ToList();

                    if (ammoGroups.Count > 0)
                    {
                        var ammoSubEntries = new List<(string Label, Color Color, Action OnClick)>();
                        foreach (var ag in ammoGroups)
                        {
                            var capturedStacks = ag.Stacks;
                            ammoSubEntries.Add((
                                $"{ag.Name} ({ag.Total})",
                                TextBeige,
                                async () =>
                                {
                                    if (inRaid)
                                    {
                                        var st0 = capturedStacks.FirstOrDefault(s => s != null && s.StackObjectsCount > 0 && s.Parent?.Container != null);
                                        if (st0 != null) InRaidMagLoader.StartLoading(invController, st0, mag);
                                    }
                                    else
                                    {
                                        if (mag is CylinderMagazine cylMag && cylMag.Camoras != null)
                                        {
                                            foreach (var camora in cylMag.Camoras)
                                            {
                                                if (camora == null || camora.ContainedItem != null) continue;
                                                var st = capturedStacks.FirstOrDefault(s => s != null && s.StackObjectsCount > 0 && s.Parent?.Container != null && camora.CanAccept(s));
                                                if (st == null) break;
                                                var res = ApplyAmmoToMag(invController, cylMag, st, 1, true);
                                                if (res.Succeeded)
                                                    await invController.TryRunNetworkTransaction(res, null);
                                            }
                                        }
                                        else
                                        {
                                            foreach (var st in capturedStacks)
                                            {
                                                if (mag.Count >= mag.MaxCount) break;
                                                if (st == null || st.StackObjectsCount <= 0 || st.Parent?.Container == null) continue;
                                                int need = Math.Min(st.StackObjectsCount, mag.MaxCount - mag.Count);
                                                if (need <= 0) break;
                                                var loadRes = ApplyAmmoToMag(invController, mag, st, need, true);
                                                if (loadRes.Succeeded)
                                                    await invController.TryRunNetworkTransaction(loadRes, null);
                                            }
                                        }
                                        CustomDragState.OnStashRefreshRequested?.Invoke();
                                        CustomDragState.OnRefreshRequested?.Invoke();
                                    }
                                }));
                        }

                        optionCount++;
                        Button? loadAmmoBtn = null;
                        loadAmmoBtn = CreateContextMenuButton(menu.transform, font,
                            Loc.Eft("LOAD AMMO", "Зарядить патроны", "Load ammo").ToUpperInvariant() + "  ▸", TextBeige, () =>
                            {
                                if (loadAmmoBtn != null)
                                    OpenContextSubmenu(blocker.transform, loadAmmoBtn.GetComponent<RectTransform>(), font, ammoSubEntries);
                            });
                    }
                }
                if (mag.Count > 0)
                {
                    AddOption(Loc.T("ДОСТАТЬ ПАТРОНЫ", "UNLOAD AMMO"), TextBeige, async () =>
                    {
                        if (inRaid)
                        {
                            InRaidMagLoader.StartUnloading(invController, mag);
                        }
                        else
                        {
                            await UnloadAmmoFromMagazineSmartAsync(invController, mag, mag);
                            CustomDragState.OnRefreshRequested?.Invoke();
                        }
                    });
                }

                // Снаряжение магазинов — выпадающее подменю справа как в оригинале EFT
                {
                    var magCal = MagazinePresetController.GetMagCaliber(mag);
                    var presetSubEntries = new List<(string Label, Color Color, Action OnClick)>
                    {
                        (Loc.T("Открыть редактор...", "Open editor..."), TextBeige, () =>
                        {
                            var selectedMags = CustomDragState.IsSelected(mag)
                                ? CustomDragState.GetValidSelectedItems(invController).OfType<Magazine>().ToList()
                                : new List<Magazine>();
                            if (selectedMags.Count == 0 || !selectedMags.Contains(mag))
                                selectedMags = new List<Magazine> { mag };
                            MagazineLoadoutWindow.Open(invController, selectedMags, inRaid);
                        })
                    };

                    var calPresets = MagazinePresetController.GetPresetsForCaliber(magCal);
                    foreach (var p in calPresets)
                    {
                        var capP = p;
                        presetSubEntries.Add((capP.Name, mag.Count < mag.MaxCount ? TextGreen : TextDim, () =>
                        {
                            if (mag.Count < mag.MaxCount)
                                MagazinePresetController.ApplyPresetToMagazines(invController, new List<Magazine> { mag }, capP, inRaid);
                        }));
                    }

                    optionCount++;
                    Button? presetMenuBtn = null;
                    presetMenuBtn = CreateContextMenuButton(menu.transform, font,
                        Loc.Eft("MagPreset/WindowCaption", "Снаряжение магазинов", "Magazine Loadout").ToUpperInvariant() + "  ▸", TextBeige, () =>
                        {
                            if (presetMenuBtn != null)
                                OpenContextSubmenu(blocker.transform, presetMenuBtn.GetComponent<RectTransform>(), font, presetSubEntries, 236f);
                        });
                }
            }
            else if (!hideManageOptions && item is Weapon wep)
            {
                var wepMag = wep.GetCurrentMagazine();
                bool nonExtractableWep = HasNonExtractableMagazine(wep);
                bool canRemoveWepMag = wepMag != null && !nonExtractableWep;
                var chamberAmmo = wep.Chambers?.Select(c => c?.ContainedItem).FirstOrDefault(ci => ci != null);
                if (wepMag != null)
                {
                    if (canRemoveWepMag)
                        AddOption(Loc.Eft("UNLOAD").ToUpperInvariant(), TextBeige, () => CustomDragState.UnloadItemSmart(invController, wepMag, wep));
                    if (inRaid && !invController.CheckedMagazine(wepMag))
                    {
                        AddOption(Loc.T("ПРОВЕРИТЬ МАГАЗИН", "CHECK MAGAZINE"), TextBeige, () =>
                        {
                            var mp = CustomDragState.IsActuallyInRaid ? Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer : null;
                            if (mp?.HandsController is EFT.Player.FirearmController fc && fc.Item == wep)
                            {
                                InRaidInventoryHUD.CloseHUD();
                                fc.CheckAmmo();
                            }
                            else
                            {
                                InRaidInventoryHUD.StartMagazineCheck(invController, wepMag);
                            }
                        });
                    }
                }
                if (ReferenceEquals(item.Owner, invController) && IsWeaponLoadableWithLooseAmmo(wep, out var loadMag, out var hasEmptyChamber))
                {
                    var wepCompatList = new List<(Ammo Stack, int Tier)>();
                    var seenWepAmmoIds = new HashSet<string>();
                    bool MatchesWeapon(Ammo am)
                    {
                        if (loadMag != null && CanLoadAmmoIntoMag(loadMag, am)) return true;
                        if (hasEmptyChamber && wep.Chambers != null && wep.Chambers.Any(c => c != null && c.ContainedItem == null && c.CanAccept(am)))
                            return true;
                        return false;
                    }
                    void ScanWepAmmoSource(CompoundItem? root, int looseTier, int? magTier)
                    {
                        if (root == null) return;
                        foreach (var it in root.GetAllItems())
                        {
                            if (it is Ammo am && am.StackObjectsCount > 0 && am.Parent?.Container != null &&
                                !CustomDragState.IsItemLockedOrInLockedContainer(am) &&
                                MatchesWeapon(am) &&
                                seenWepAmmoIds.Add(am.Id))
                            {
                                bool insideMag = am.Parent.Container.ParentItem is Magazine;
                                if (insideMag)
                                {
                                    if (magTier.HasValue) wepCompatList.Add((am, magTier.Value));
                                }
                                else
                                {
                                    wepCompatList.Add((am, looseTier));
                                }
                            }
                        }
                    }

                    if (inRaid)
                    {
                        ScanWepAmmoSource(invController.Inventory?.Equipment, 0, null);
                    }
                    else
                    {
                        ScanWepAmmoSource(invController.Inventory?.Stash, 0, 1);
                        ScanWepAmmoSource(invController.Inventory?.Equipment, 2, null);
                    }

                    var wepAmmoGroups = wepCompatList
                        .GroupBy(x => x.Stack.StringTemplateId)
                        .Select(g => (
                            Name: Loc.ItemShortName(g.First().Stack),
                            Total: g.Sum(x => x.Stack.StackObjectsCount),
                            BestTier: g.Min(x => x.Tier),
                            Stacks: g.OrderBy(x => x.Tier).ThenByDescending(x => x.Stack.StackObjectsCount).Select(x => x.Stack).ToList()
                        ))
                        .OrderBy(g => g.BestTier)
                        .ThenByDescending(g => g.Total)
                        .ToList();

                    if (wepAmmoGroups.Count > 0)
                    {
                        var wepAmmoSubEntries = new List<(string Label, Color Color, Action OnClick)>();
                        foreach (var ag in wepAmmoGroups)
                        {
                            var capturedStacks = ag.Stacks;
                            wepAmmoSubEntries.Add((
                                $"{ag.Name} ({ag.Total})",
                                TextBeige,
                                async () =>
                                {
                                    if (inRaid)
                                    {
                                        if (loadMag != null)
                                        {
                                            var st0 = capturedStacks.FirstOrDefault(s => s != null && s.StackObjectsCount > 0 && s.Parent?.Container != null && CanLoadAmmoIntoMag(loadMag, s));
                                            if (st0 != null) InRaidMagLoader.StartLoading(invController, st0, loadMag, queueWeapon: wep);
                                        }
                                        else if (hasEmptyChamber && wep.Chambers != null)
                                        {
                                            await LoadAmmoStacksIntoWeaponAsync(invController, wep, capturedStacks);
                                        }
                                    }
                                    else
                                    {
                                        await LoadAmmoStacksIntoWeaponAsync(invController, wep, capturedStacks);
                                    }
                                }));
                        }

                        optionCount++;
                        Button? wepLoadAmmoBtn = null;
                        wepLoadAmmoBtn = CreateContextMenuButton(menu.transform, font,
                            Loc.Eft("LOAD AMMO", "Зарядить патроны", "Load ammo").ToUpperInvariant() + "  ▸", TextBeige, () =>
                            {
                                if (wepLoadAmmoBtn != null)
                                    OpenContextSubmenu(blocker.transform, wepLoadAmmoBtn.GetComponent<RectTransform>(), font, wepAmmoSubEntries);
                            });
                    }
                }
                if (!inRaid && ((wepMag != null && wepMag.Count > 0) || chamberAmmo != null))
                {
                    AddOption(Loc.T("ДОСТАТЬ ПАТРОНЫ", "UNLOAD AMMO"), TextBeige, async () =>
                    {
                        if (wepMag != null && wepMag.Count > 0)
                            await UnloadAmmoFromMagazineSmartAsync(invController, wepMag, wep);
                        if (wep.Chambers != null)
                        {
                            foreach (var ch in wep.Chambers)
                            {
                                if (ch?.ContainedItem != null)
                                    CustomDragState.UnloadItemSmart(invController, ch.ContainedItem, wep);
                            }
                        }
                        CustomDragState.OnRefreshRequested?.Invoke();
                    });
                }
                if ((!hideManageOptions || item.Owner == invController) && ItemManipulator.CanFold(wep, out var foldableCtx))
                {
                    bool nextFold = !foldableCtx.Folded;
                    string foldLabel = nextFold ? Loc.Eft("FOLD") : Loc.Eft("UNFOLD");
                    AddOption(foldLabel, TextBeige, () =>
                    {
                        var foldRes = ItemManipulator.Fold(foldableCtx, nextFold, true);
                        if (foldRes.Succeeded)
                        {
                            _ = invController.TryRunNetworkTransaction(foldRes, null);
                            var mp = CustomDragState.IsActuallyInRaid ? Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer : null;
                            if (mp?.HandsController is EFT.Player.FirearmController fc && fc.Item == wep)
                            {
                                try { fc.EventsTableOnFold(foldableCtx.Folded); } catch { }
                            }
                            CustomDragState.OnRefreshRequested?.Invoke();
                        }
                    });
                }
            }
            if ((!hideManageOptions || item.Owner == invController) && FoldableContainersSupport.IsCollapsibleContainer(item))
            {
                // Show Fold only when empty & unfolded; show Unfold only when folded (works in menu and in raid)
                if (FoldableContainersSupport.CanFold(item))
                {
                    AddOption(Loc.Eft("FOLD"), TextBeige, () =>
                        FoldableContainersSupport.TryToggleFold(invController, item));
                }
                else if (FoldableContainersSupport.CanUnfold(item))
                {
                    AddOption(Loc.Eft("UNFOLD"), TextBeige, () =>
                        FoldableContainersSupport.TryToggleFold(invController, item));
                }
            }
            if (item is AmmoBox box && (!hideManageOptions || item.Owner == invController))
            {
                AddOption(Loc.T("РАСПАКОВАТЬ", "UNPACK"), TextBeige, () => _ = UnpackAmmoBoxAsync(invController, box));
            }
            else if ((!hideManageOptions || item.Owner == invController) && CanUnpackLootContainer(item))
            {
                AddOption(Loc.T("РАСПАКОВАТЬ", "UNPACK"), TextBeige, () => _ = UnpackRandomLootItemAsync(invController, item));
            }

            if (CustomDragState.HealthController != null)
            {
                var hc = CustomDragState.HealthController;
                EBodyPart[] parts = { EBodyPart.Chest, EBodyPart.Head, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg };
                EBodyPart? validPart = null;
                foreach (var p in parts)
                {
                    if (hc.CanApplyItem(item, p))
                    {
                        validPart = p;
                        break;
                    }
                }
                if (validPart.HasValue)
                {
                    var targetPart = validPart.Value;
                    AddOption(Loc.Eft("USE", "ИСПОЛЬЗОВАТЬ", "USE").ToUpperInvariant(), TextGreen, () =>
                    {
                        if (item is FoodDrink)
                        {
                            UseRaidItem(item, canvasRoot, font);
                        }
                        else
                        {
                            hc.ApplyItem(item, targetPart, null);
                            CustomDragState.OnRefreshRequested?.Invoke();
                        }
                    });

                    if (!inRaid && item is Meds && !(item is FoodDrink))
                    {
                        AddOption(Loc.T("ВЫЛЕЧИТЬ ВСЁ", "HEAL ALL").ToUpperInvariant(), TextGreen, () =>
                        {
                            try
                            {
                                var medKit = item.GetItemComponent<MedKitComponent>();
                                const int maxIterations = 32;
                                for (int i = 0; i < maxIterations; i++)
                                {
                                    if (item.CurrentAddress == null) break;
                                    if (medKit != null && medKit.HpResource <= 0f) break;

                                    EBodyPart? nextPart = null;
                                    foreach (var p in parts)
                                    {
                                        if (hc.CanApplyItem(item, p))
                                        {
                                            nextPart = p;
                                            break;
                                        }
                                    }
                                    if (!nextPart.HasValue) break;
                                    if (!hc.ApplyItem(item, nextPart.Value, null)) break;
                                }
                            }
                            catch (Exception ex)
                            {
                                FastMenuPlugin.Log.LogWarning($"[FastMenu] HealAll with item error: {ex.Message}");
                            }
                            finally
                            {
                                CustomDragState.OnRefreshRequested?.Invoke();
                            }
                        });
                    }
                }
            }

            if (!inRaid)
            {
                AddOption(Loc.Eft("FILTER BY ITEM", "ПОИСК НА БАРАХОЛКЕ", "FILTER BY ITEM").ToUpperInvariant(), TextBeige, () => CustomDragState.OnRagfairSearchRequested?.Invoke(item, "search"));
                AddOption(Loc.Eft("LINKED SEARCH", "НАЙТИ ПО СВЯЗИ", "LINKED SEARCH").ToUpperInvariant(), TextBeige, () => CustomDragState.OnRagfairSearchRequested?.Invoke(item, "linked"));
                AddOption(Loc.Eft("REQUIRED SEARCH", "НАЙТИ ПО НЕОБХОДИМОМУ", "REQUIRED SEARCH").ToUpperInvariant(), TextBeige, () => CustomDragState.OnRagfairSearchRequested?.Invoke(item, "required"));

                var stashRoot = invController.Inventory?.Stash;
                bool inPlayerStash = !hideManageOptions && stashRoot != null && item.CurrentAddress != null &&
                                     item.GetAllParentItems().Any(p => p == stashRoot);
                if (inPlayerStash)
                {
                    async void ApplySinglePinLock(EItemPinLockState targetState)
                    {
                        var res = ItemManipulator.SetPinLockState(invController, item, targetState, true);
                        if (res.Succeeded) await invController.TryRunNetworkTransaction(res, null);
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }

                    if (item.PinLockState != EItemPinLockState.Pinned &&
                        ItemManipulator.IsPinLockStateAllowed(EItemPinLockState.Pinned, item.CurrentAddress, invController))
                        AddOption(Loc.T("ЗАКРЕПИТЬ", "PIN"), TextBeige, () => ApplySinglePinLock(EItemPinLockState.Pinned));
                    else if (item.PinLockState == EItemPinLockState.Pinned &&
                             ItemManipulator.IsPinLockStateAllowed(EItemPinLockState.Free, item.CurrentAddress, invController))
                        AddOption(Loc.T("ОТКРЕПИТЬ", "UNPIN"), TextBeige, () => ApplySinglePinLock(EItemPinLockState.Free));

                    if (item.PinLockState != EItemPinLockState.Locked &&
                        ItemManipulator.IsPinLockStateAllowed(EItemPinLockState.Locked, item.CurrentAddress, invController))
                        AddOption(Loc.T("ЗАБЛОКИРОВАТЬ", "LOCK"), TextBeige, () => ApplySinglePinLock(EItemPinLockState.Locked));
                    else if (item.PinLockState == EItemPinLockState.Locked &&
                             ItemManipulator.IsPinLockStateAllowed(EItemPinLockState.Free, item.CurrentAddress, invController))
                        AddOption(Loc.Eft("Preset_Unlock"), TextBeige, () => ApplySinglePinLock(EItemPinLockState.Free));
                }

                var stashRootSell = invController.Inventory?.Stash;
                if (!inRaid && !readOnlyShopItem && stashRootSell != null &&
                    item.CurrentAddress != null &&
                    item.PinLockState != EItemPinLockState.Locked &&
                    !CustomDragState.IsLockedOwnDogtag(invController, item) &&
                    !CustomTradersView.IsItemSoldOrPending(item.Id) &&
                    item.GetAllParentItems().Any(p => p == stashRootSell))
                {
                    AddOption(Loc.Eft("SELL"), TextBeige, () =>
                    {
                        CustomTradersView.EnqueueSellBestPrice(new List<Item> { item }, invController);
                    });
                }
            }

            if (inRaid)
            {
                if (invController.CanThrow(item) && !CustomDragState.IsWeaponModItemBlockedToRemoveInRaid(invController, item))
                {
                    AddOption(Loc.Eft("DISCARD").ToUpperInvariant(), new Color(0.95f, 0.55f, 0.55f, 1f), () =>
                    {
                        invController.ThrowItem(item, false, null);
                        CustomDragState.OnRefreshRequested?.Invoke();
                    });
                }
            }
            else if (!hideManageOptions)
            {
                AddOption(Loc.Eft("arena/contextInteractions/card/delete"), new Color(0.95f, 0.55f, 0.55f, 1f), () =>
                {
                    var oldConfirm = canvasRoot.Find("DeleteConfirmDialog");
                    if (oldConfirm != null) UnityEngine.Object.Destroy(oldConfirm.gameObject);

                    var dlg = CreatePanel("DeleteConfirmDialog", canvasRoot,
                        new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                        new Color(0.05f, 0.055f, 0.065f, 0.99f), TextGold);
                    var drt = dlg.GetComponent<RectTransform>();
                    drt.sizeDelta = new Vector2(300f, 120f);
                    drt.anchoredPosition = Vector2.zero;

                    CreateText(dlg.transform, font, Loc.T($"Удалить {item.LocalizedShortName()}?", $"Delete {item.LocalizedShortName()}?"), 13f,
                        new Vector2(0.06f, 0.48f), new Vector2(0.94f, 0.90f),
                        TextAlignmentOptions.Center, TextBeige);

                    var yesBtn = CreateButton(dlg.transform, font, Loc.Eft("Yes"), 12f, BtnDanger, Color.white, () =>
                    {
                        UnityEngine.Object.Destroy(dlg);
                        var res = ItemManipulator.Discard(item, invController, true);
                        if (res.Succeeded)
                        {
                            _ = invController.TryRunNetworkTransaction(res, null);
                            CustomDragState.OnRefreshRequested?.Invoke();
                        }
                    });
                    var yrt = yesBtn.GetComponent<RectTransform>();
                    yrt.anchorMin = new Vector2(0.10f, 0.12f);
                    yrt.anchorMax = new Vector2(0.46f, 0.40f);
                    yrt.offsetMin = Vector2.zero;
                    yrt.offsetMax = Vector2.zero;

                    var noBtn = CreateButton(dlg.transform, font, Loc.Eft("No"), 12f, BtnNormal, TextBeige, () => UnityEngine.Object.Destroy(dlg));
                    var nrt = noBtn.GetComponent<RectTransform>();
                    nrt.anchorMin = new Vector2(0.54f, 0.12f);
                    nrt.anchorMax = new Vector2(0.90f, 0.40f);
                    nrt.offsetMin = Vector2.zero;
                    nrt.offsetMax = Vector2.zero;
                });
            }

            if (optionCount == 0)
            {
                CloseContextMenu();
                return;
            }
            float menuH = 8f + optionCount * 25f + Math.Max(0, optionCount - 1) * 3f;
            mrt.sizeDelta = new Vector2(204f, menuH);
            float scaledH = menuH * sc.y;
            float finalY = Mathf.Clamp(screenPos.y, scaledH + 8f, Math.Max(scaledH + 8f, Screen.height - 8f));
            mrt.position = new Vector2(clampedX, finalY);
            LayoutRebuilder.ForceRebuildLayoutImmediate(mrt);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] ShowItemContextMenu error: {ex.Message}");
                CloseContextMenu();
            }
        }

        public static void ShowMultiItemContextMenu(Transform canvasRoot, TMP_FontAsset? font, InventoryController invController, List<Item> rawItems, Vector2 screenPos, bool isCharacterView = false)
        {
            CloseContextMenu();
            if (canvasRoot == null || invController == null || rawItems == null || rawItems.Count == 0) return;
            var items = rawItems.Where(i => i != null && i.CurrentAddress != null).Distinct().ToList();
            if (items.Count == 0) return;

            try
            {
            var blocker = CreateRect("ContextMenuBlocker", canvasRoot, Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.01f));
            blocker.AddComponent<ContextMenuBlockerHandler>();
            _activeContextMenu = blocker;

            var menu = CreatePanel("MultiItemContextMenu", blocker.transform, Vector2.zero, Vector2.zero,
                new Color(0.06f, 0.065f, 0.075f, 0.99f), BorderOlive);
            var mrt = menu.GetComponent<RectTransform>();
            mrt.pivot = new Vector2(0f, 1f);
            mrt.anchorMin = new Vector2(0f, 0f);
            mrt.anchorMax = new Vector2(0f, 0f);
            Vector2 sc = GetCanvasScale(mrt);
            float clampedX = Mathf.Clamp(screenPos.x, 8f, Math.Max(8f, Screen.width - 236f * sc.x));
            float clampedY = Mathf.Clamp(screenPos.y, 320f * sc.y, Math.Max(320f * sc.y, Screen.height - 8f));
            mrt.position = new Vector2(clampedX, clampedY);
            mrt.sizeDelta = new Vector2(230f, 10f);

            var vlg = menu.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 3f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var hdr = CreateText(menu.transform, font, Loc.T($"ВЫБРАНО: {items.Count} ПРЕДМ.", $"SELECTED: {items.Count} ITEMS"), 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, TextGold);
            hdr.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

            int optionCount = 0;
            void AddOption(string label, Color textColor, Action action)
            {
                optionCount++;
                CreateContextMenuButton(menu.transform, font, label, textColor, () =>
                {
                    CloseContextMenu();
                    action();
                });
            }

            bool inRaid = CustomDragState.IsActuallyInRaid;
            var equip = invController.Inventory?.Equipment;
            var stashRoot = invController.Inventory?.Stash;

            // 1. Осмотреть
            var unexamined = items.Where(it => !invController.Examined(it)).ToList();
            if (unexamined.Count > 0)
            {
                AddOption(Loc.T($"ОСМОТРЕТЬ ({unexamined.Count})", $"EXAMINE ({unexamined.Count})"), TextBeige, () =>
                {
                    foreach (var it in unexamined)
                    {
                        string tplId = it.StringTemplateId;
                        invController.Examine(it, _ =>
                        {
                            CustomDragState.NotifyItemExamined(tplId);
                            CustomDragState.OnRefreshRequested?.Invoke();
                        });
                    }
                });
            }

            // 1b. Распаковать выделенные пачки патронов и лутбоксы
            var unpackableGroup = items.Where(it => ReferenceEquals(it.Owner, invController) && (it is AmmoBox || CanUnpackLootContainer(it))).ToList();
            if (unpackableGroup.Count > 0)
            {
                AddOption(Loc.T($"РАСПАКОВАТЬ ({unpackableGroup.Count})", $"UNPACK ({unpackableGroup.Count})"), TextBeige, () =>
                {
                    CustomDragState.ClearSelection();
                    _ = UnpackMultipleItemsAsync(invController, unpackableGroup);
                });
            }

            // 2b. Починить выделенные предметы (только в инвентаре / схроне / на персонаже)
            if (!inRaid && CustomDragState.OnRepairItemsRequested != null)
            {
                var repairableGroup = items.Where(it => ReferenceEquals(it.Owner, invController) && CanRepairItemOrChildren(it)).ToList();
                if (repairableGroup.Count > 0)
                {
                    AddOption(Loc.T($"ПОЧИНИТЬ ({repairableGroup.Count})", $"REPAIR ({repairableGroup.Count})"), TextBeige, () =>
                    {
                        CustomDragState.ClearSelection();
                        _ = CustomDragState.OnRepairItemsRequested(repairableGroup);
                    });
                }
            }

            // 3. Надеть / Снять
            var equippable = equip == null ? new List<Item>() : items.Where(it =>
                it.PinLockState != EItemPinLockState.Locked &&
                !it.GetAllParentItems().Any(p => p == equip) &&
                equip.AllSlots.Any(s => s != null && !s.Locked && s.ContainedItem == null && s.ID != EquipmentSlot.Dogtag.ToString() &&
                                        s.CanAccept(it) && ItemManipulator.Move(it, s.CreateItemAddress(), invController, true).Succeeded)).ToList();
            if (equippable.Count > 0)
            {
                AddOption(Loc.T($"НАДЕТЬ ({equippable.Count})", $"EQUIP ({equippable.Count})"), TextGreen, () =>
                {
                    CustomDragState.SuppressCharRefresh = true;
                    try
                    {
                        foreach (var it in equippable)
                            CustomDragState.QuickEquip(invController, it);
                    }
                    finally
                    {
                        CustomDragState.SuppressCharRefresh = false;
                        CustomDragState.ClearSelection();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                });
            }

            var equippedItems = equip == null ? new List<Item>() : items.Where(it =>
                it.Parent?.Container?.ParentItem == equip &&
                !CustomDragState.IsLockedOwnDogtag(invController, it)).ToList();
            if (equippedItems.Count > 0)
            {
                AddOption(Loc.T($"СНЯТЬ ({equippedItems.Count})", $"UNEQUIP ({equippedItems.Count})"), TextBeige, () =>
                {
                    CustomDragState.SuppressCharRefresh = true;
                    try
                    {
                        foreach (var it in equippedItems)
                            CustomDragState.QuickMove(invController, it, allowGroup: false);
                    }
                    finally
                    {
                        CustomDragState.SuppressCharRefresh = false;
                        CustomDragState.ClearSelection();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                });
            }

            // 4. Разрядить
            var selectedPresetMags = items.OfType<Magazine>()
                .Where(m => m != null && m.Parent?.Container != null &&
                            ReferenceEquals(m.Owner, invController) &&
                            !CustomDragState.IsItemLockedOrInLockedContainer(m))
                .ToList();
            if (selectedPresetMags.Count > 0)
            {
                var grpCal = MagazinePresetController.GetMagCaliber(selectedPresetMags[0]);
                var grpLoadable = selectedPresetMags.Where(m => m.Count < m.MaxCount).ToList();
                var grpSubEntries = new List<(string Label, Color Color, Action OnClick)>
                {
                    (Loc.T("Открыть редактор...", "Open editor..."), TextGold, () =>
                    {
                        MagazineLoadoutWindow.Open(invController, selectedPresetMags, inRaid);
                    })
                };
                foreach (var gp in MagazinePresetController.GetPresetsForCaliber(grpCal))
                {
                    var capGp = gp;
                    grpSubEntries.Add((capGp.Name, grpLoadable.Count > 0 ? TextGreen : TextDim, () =>
                    {
                        if (grpLoadable.Count > 0)
                        {
                            MagazinePresetController.ApplyPresetToMagazines(invController, grpLoadable, capGp, inRaid);
                            CustomDragState.ClearSelection();
                        }
                    }));
                }

                optionCount++;
                Button? grpPresetBtn = null;
                grpPresetBtn = CreateContextMenuButton(menu.transform, font,
                    Loc.Eft("MagPreset/WindowCaption", "Снаряжение магазинов", "Magazine Loadout").ToUpperInvariant() + $" ({selectedPresetMags.Count})  ▸",
                    TextBeige, () =>
                    {
                        if (grpPresetBtn != null)
                            OpenContextSubmenu(blocker.transform, grpPresetBtn.GetComponent<RectTransform>(), font, grpSubEntries, 236f);
                    });
            }

            var unloadMags = items.OfType<Magazine>().Where(m => m.PinLockState != EItemPinLockState.Locked && m.Count > 0).ToList();
            var unloadWeps = items.OfType<Weapon>().Where(w =>
                w.PinLockState != EItemPinLockState.Locked &&
                ((w.GetCurrentMagazine()?.Count > 0) ||
                 (w.Chambers != null && w.Chambers.Any(c => c?.ContainedItem != null)))).ToList();
            if (unloadMags.Count > 0 || unloadWeps.Count > 0)
            {
                int totalUnload = unloadMags.Count + unloadWeps.Count;
                AddOption(Loc.T($"РАЗРЯДИТЬ ({totalUnload})", $"UNLOAD ({totalUnload})"), TextBeige, async () =>
                {
                    if (inRaid)
                    {
                        var raidMags = new List<Magazine>(unloadMags);
                        foreach (var wep in unloadWeps)
                        {
                            var wm = wep.GetCurrentMagazine();
                            if (wm != null && wm.Count > 0 && !raidMags.Contains(wm))
                                raidMags.Add(wm);
                        }
                        if (raidMags.Count > 0)
                            InRaidMagLoader.StartUnloadingQueue(invController, raidMags);
                    }
                    else
                    {
                        foreach (var mag in unloadMags)
                            await invController.UnloadMagazine(mag, false);
                        foreach (var wep in unloadWeps)
                        {
                            var wm = wep.GetCurrentMagazine();
                            if (wm != null && wm.Count > 0)
                                await invController.UnloadMagazine(wm, false);
                            if (wep.Chambers != null)
                            {
                                foreach (var ch in wep.Chambers)
                                {
                                    if (ch?.ContainedItem != null)
                                        CustomDragState.UnloadItemSmart(invController, ch.ContainedItem, wep);
                                }
                            }
                        }
                    }
                    CustomDragState.ClearSelection();
                    CustomDragState.OnRefreshRequested?.Invoke();
                });
            }

            // 5. Снять модули
            var stripHosts = items.OfType<CompoundItem>().Where(ci =>
                ci.PinLockState != EItemPinLockState.Locked &&
                ci.Slots != null && ci.Slots.Any(s => s != null && !s.Locked && s.ContainedItem != null && (!inRaid || !s.Required))).ToList();
            if (stripHosts.Count > 0)
            {
                AddOption(Loc.T($"СНЯТЬ МОДУЛИ ({stripHosts.Count})", $"DISASSEMBLE ({stripHosts.Count})"), TextBeige, () =>
                {
                    CustomDragState.SuppressCharRefresh = true;
                    try
                    {
                        foreach (var host in stripHosts)
                        {
                            if (host.Slots == null) continue;
                            foreach (var sl in host.Slots.ToList())
                            {
                                var mod = sl?.ContainedItem;
                                if (sl == null || mod == null || sl.Locked || (inRaid && sl.Required)) continue;
                                CustomDragState.QuickMove(invController, mod);
                            }
                        }
                    }
                    finally
                    {
                        CustomDragState.SuppressCharRefresh = false;
                        CustomDragState.ClearSelection();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                });
            }

            // 6. Закрепить / Открепить и Заблокировать / Разблокировать (только предметы в схроне игрока)
            if (!inRaid && stashRoot != null)
            {
                var stashOnly = items.Where(it => it.CurrentAddress != null && it.GetAllParentItems().Any(p => p == stashRoot)).ToList();
                var canPin = stashOnly.Where(it => it.PinLockState != EItemPinLockState.Pinned &&
                                                   ItemManipulator.IsPinLockStateAllowed(EItemPinLockState.Pinned, it.CurrentAddress, invController)).ToList();
                var canUnpin = stashOnly.Where(it => it.PinLockState == EItemPinLockState.Pinned &&
                                                     ItemManipulator.IsPinLockStateAllowed(EItemPinLockState.Free, it.CurrentAddress, invController)).ToList();
                var canLock = stashOnly.Where(it => it.PinLockState != EItemPinLockState.Locked &&
                                                    ItemManipulator.IsPinLockStateAllowed(EItemPinLockState.Locked, it.CurrentAddress, invController)).ToList();
                var canUnlock = stashOnly.Where(it => it.PinLockState == EItemPinLockState.Locked &&
                                                      ItemManipulator.IsPinLockStateAllowed(EItemPinLockState.Free, it.CurrentAddress, invController)).ToList();

                async void ApplyPinLock(List<Item> list, EItemPinLockState targetState)
                {
                    foreach (var it in list)
                    {
                        var res = ItemManipulator.SetPinLockState(invController, it, targetState, true);
                        if (res.Succeeded) await invController.TryRunNetworkTransaction(res, null);
                    }
                    CustomDragState.ClearSelection();
                    CustomDragState.OnRefreshRequested?.Invoke();
                }

                if (canPin.Count > 0) AddOption(Loc.T($"ЗАКРЕПИТЬ ({canPin.Count})", $"PIN ({canPin.Count})"), TextBeige, () => ApplyPinLock(canPin, EItemPinLockState.Pinned));
                if (canUnpin.Count > 0) AddOption(Loc.T($"ОТКРЕПИТЬ ({canUnpin.Count})", $"UNPIN ({canUnpin.Count})"), TextBeige, () => ApplyPinLock(canUnpin, EItemPinLockState.Free));
                if (canLock.Count > 0) AddOption(Loc.T($"ЗАБЛОКИРОВАТЬ ({canLock.Count})", $"LOCK ({canLock.Count})"), TextBeige, () => ApplyPinLock(canLock, EItemPinLockState.Locked));
                if (canUnlock.Count > 0) AddOption(Loc.T($"РАЗБЛОКИРОВАТЬ ({canUnlock.Count})", $"UNLOCK ({canUnlock.Count})"), TextBeige, () => ApplyPinLock(canUnlock, EItemPinLockState.Free));
            }

            // Продать по лучшей цене (после Заблокировать)
            if (!inRaid && stashRoot != null)
            {
                var sellable = items.Where(it =>
                    it.PinLockState != EItemPinLockState.Locked &&
                    !CustomDragState.IsLockedOwnDogtag(invController, it) &&
                    !CustomTradersView.IsItemSoldOrPending(it.Id) &&
                    it.GetAllParentItems().Any(p => p == stashRoot)).ToList();
                if (sellable.Count > 0)
                {
                    AddOption(Loc.T($"ПРОДАТЬ ({sellable.Count})", $"SELL ({sellable.Count})"), TextBeige, () =>
                    {
                        CustomTradersView.EnqueueSellBestPrice(sellable, invController);
                        CustomDragState.ClearSelection();
                    });
                }
            }

            // 7. Выбросить (только в рейде)
            if (inRaid)
            {
                var loadableMags = items.OfType<Magazine>()
                    .Where(m => m != null && m.Count < m.MaxCount && m.Parent?.Container != null &&
                                ReferenceEquals(m.Owner, invController) &&
                                !CustomDragState.IsItemLockedOrInLockedContainer(m))
                    .ToList();
                if (loadableMags.Count > 0 && invController.Inventory?.Equipment != null)
                {
                    var eqCompat = new Dictionary<string, Ammo>();
                    foreach (var it in invController.Inventory.Equipment.GetAllItems())
                    {
                        if (it is Ammo am && am.StackObjectsCount > 0 && am.Parent?.Container != null &&
                            am.Parent.Container.ParentItem is not Magazine &&
                            !CustomDragState.IsItemLockedOrInLockedContainer(am) &&
                            loadableMags.Any(m => m.CheckCompatibility(am)))
                        {
                            eqCompat[am.Id] = am;
                        }
                    }
                    var multiAmmoGroups = eqCompat.Values
                        .GroupBy(a => a.StringTemplateId)
                        .Select(g => (
                            TplId: g.Key,
                            Name: Loc.ItemShortName(g.First()),
                            Total: g.Sum(a => a.StackObjectsCount)
                        ))
                        .OrderByDescending(g => g.Total)
                        .Take(4)
                        .ToList();
                    foreach (var ag in multiAmmoGroups)
                    {
                        string capTpl = ag.TplId;
                        AddOption(Loc.T($"ЗАРЯДИТЬ ({loadableMags.Count}): {ag.Name} ({ag.Total})", $"LOAD ({loadableMags.Count}): {ag.Name} ({ag.Total})"), TextBeige, () =>
                        {
                            InRaidMagLoader.StartLoadingQueue(invController, loadableMags, capTpl);
                            CustomDragState.ClearSelection();
                        });
                    }
                }

                var unloadableMags = items.OfType<Magazine>()
                    .Where(m => m != null && m.Count > 0 && m.Parent?.Container != null)
                    .ToList();
                if (unloadableMags.Count > 0)
                {
                    AddOption(Loc.T($"ДОСТАТЬ ПАТРОНЫ ({unloadableMags.Count})", $"UNLOAD AMMO ({unloadableMags.Count})"), TextBeige, () =>
                    {
                        InRaidMagLoader.StartUnloadingQueue(invController, unloadableMags);
                        CustomDragState.ClearSelection();
                    });
                }

                var throwable = items.Where(it => invController.CanThrow(it) && !CustomDragState.IsWeaponModItemBlockedToRemoveInRaid(invController, it)).ToList();
                if (throwable.Count > 0)
                {
                    AddOption(Loc.T($"ВЫБРОСИТЬ ({throwable.Count})", $"DISCARD ({throwable.Count})"), new Color(0.95f, 0.55f, 0.55f, 1f), () =>
                    {
                        foreach (var it in throwable)
                            invController.ThrowItem(it, false, null);
                        CustomDragState.ClearSelection();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    });
                }
            }

            if (optionCount == 0)
            {
                CloseContextMenu();
                return;
            }
            float menuH = 8f + 20f + 3f + optionCount * 25f + Math.Max(0, optionCount - 1) * 3f;
            mrt.sizeDelta = new Vector2(230f, menuH);
            float scaledH = menuH * sc.y;
            float finalY = Mathf.Clamp(screenPos.y, scaledH + 8f, Math.Max(scaledH + 8f, Screen.height - 8f));
            mrt.position = new Vector2(clampedX, finalY);
            LayoutRebuilder.ForceRebuildLayoutImmediate(mrt);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] ShowMultiItemContextMenu error: {ex.Message}");
                CloseContextMenu();
            }
        }

        public static async System.Threading.Tasks.Task UnpackAmmoBoxAsync(InventoryController invController, AmmoBox box)
        {
            if (invController == null || box == null) return;
            try
            {
                var cartItems = box.Cartridges?.Items?.Where(c => c != null && c.StackObjectsCount > 0).ToList();
                if (cartItems == null || cartItems.Count == 0)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] UnpackAmmoBoxAsync: box {box.ShortName} ({box.TemplateId}) has 0 cartridges.");
                    EFT.Communications.NotificationManager.DisplayWarningNotification($"Коробка {box.LocalizedShortName()} пуста (0 патр.)");
                    return;
                }

                var res = await invController.UnloadAmmoInstantly(box, false);
                if (res == null || res.Failed)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] UnloadAmmoInstantly failed for {box.ShortName}: {res?.Error}. Trying fallback move.");
                    foreach (var ci in cartItems)
                    {
                        CustomDragState.UnloadItemSmart(invController, ci, box);
                    }
                    bool stillHasAmmo = box.Cartridges?.Items?.Any(c => c != null && c.StackObjectsCount > 0) ?? false;
                    if (!stillHasAmmo)
                    {
                        var delRes = ItemManipulator.Discard(box, invController, true);
                        if (delRes.Succeeded)
                            await invController.TryRunNetworkTransaction(delRes, null);
                    }
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] UnpackAmmoBoxAsync failed for {box.TemplateId}: {ex.Message}");
            }
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        public static bool CanUnpackLootContainer(Item? item) =>
            item != null && item is not AmmoBox &&
            item.ItemInteractionButtons != null &&
            item.ItemInteractionButtons.Contains(EItemInfoButton.Unpack);

        public static async System.Threading.Tasks.Task UnpackRandomLootItemAsync(InventoryController invController, Item item, bool skipRefresh = false)
        {
            if (invController == null || item == null) return;
            try
            {
                var uiCtx = EFT.UI.ItemUiContext.Instance;
                if (uiCtx != null)
                {
                    var res = await uiCtx.UnpackItem(item);
                    if (res != null && res.Failed)
                        EFT.Communications.NotificationManager.DisplayWarningNotification(res.Error ?? Loc.T("Не удалось распаковать предмет", "Failed to unpack item"));
                }
                else if (CustomDragState.EftSession?.Profile != null)
                {
                    var res = await CustomDragState.EftSession.Unpack(item.Id, CustomDragState.EftSession.Profile.Id);
                    if (res != null && res.Failed)
                        EFT.Communications.NotificationManager.DisplayWarningNotification(res.Error ?? Loc.T("Не удалось распаковать предмет", "Failed to unpack item"));
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] UnpackRandomLootItemAsync failed for {item.TemplateId}: {ex.Message}");
            }
            if (!skipRefresh)
                CustomDragState.OnRefreshRequested?.Invoke();
        }

        public static async System.Threading.Tasks.Task UnpackMultipleItemsAsync(InventoryController invController, List<Item> targets)
        {
            if (invController == null || targets == null || targets.Count == 0) return;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                foreach (var it in targets)
                {
                    if (it == null) continue;
                    if (it is AmmoBox ab)
                        await UnpackAmmoBoxAsync(invController, ab);
                    else if (CanUnpackLootContainer(it))
                        await UnpackRandomLootItemAsync(invController, it, skipRefresh: true);
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
            }
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private static GameObject? _activeTooltip;

        public static void HideTooltip()
        {
            if (_activeTooltip != null)
            {
                UnityEngine.Object.Destroy(_activeTooltip);
                _activeTooltip = null;
            }
        }


        public static (float Ergonomics, float Recoil, int Accuracy, float Velocity) GetRecursiveModStats(Item? item)
        {
            if (item == null) return (0f, 0f, 0, 0f);
            float ergo = 0f, rec = 0f, vel = 0f;
            int acc = 0;
            if (item is Mod m)
            {
                ergo += m.Ergonomics;
                rec += m.Recoil;
                acc += m.Accuracy;
                vel += m.Velocity;
            }
            if (item is CompoundItem ci && ci.Slots != null)
            {
                for (int i = 0; i < ci.Slots.Length; i++)
                {
                    var child = ci.Slots[i]?.ContainedItem;
                    if (child == null) continue;
                    var (ce, cr, ca, cv) = GetRecursiveModStats(child);
                    ergo += ce;
                    rec += cr;
                    acc += ca;
                    vel += cv;
                }
            }
            return (ergo, rec, acc, vel);
        }

        public static void UpdateActiveTooltipPosition(Vector2 screenPos)
        {
            if (_activeTooltip == null) return;
            var rt = _activeTooltip.GetComponent<RectTransform>();
            if (rt != null)
                rt.position = screenPos + new Vector2(18f, -18f);
        }

        public static void ShowSimpleTooltip(Transform canvasRoot, TMP_FontAsset? font, string title, string body, Vector2 screenPos)
        {
            HideTooltip();
            if (canvasRoot == null) return;

            var tip = CreatePanel("ItemTooltip", canvasRoot, Vector2.zero, Vector2.zero,
                new Color(0.04f, 0.045f, 0.055f, 0.96f), BorderOlive);
            tip.GetComponent<Image>().raycastTarget = false;
            var rt = tip.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 1f);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.position = screenPos + new Vector2(18f, -18f);
            rt.sizeDelta = new Vector2(280f, 70f);
            _activeTooltip = tip;

            string text = $"<color=#E0C060><b>{title}</b></color>";
            if (!string.IsNullOrEmpty(body))
                text += $"\n<color=#D8D4C8>{body}</color>";
            var tmp = CreateText(tip.transform, font, text, 12f,
                new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.94f),
                TextAlignmentOptions.TopLeft, TextBeige);
            tmp.enableWordWrapping = true;
            tmp.raycastTarget = false;
            Canvas.ForceUpdateCanvases();
            var pref = tmp.GetPreferredValues(text, 260f, 0f);
            rt.sizeDelta = new Vector2(Mathf.Clamp(pref.x + 24f, 200f, 340f), Mathf.Clamp(pref.y + 18f, 44f, 220f));
            tip.transform.SetAsLastSibling();
        }

        public static void ShowTooltip(Transform canvasRoot, TMP_FontAsset? font, Item item, Vector2 screenPos, string? extraLine = null, bool hideWeightAndRagfair = false, bool singleUnitOffer = false, bool isBarter = false, float fontSize = 14f, bool hideRagfairPrice = false)
        {
            HideTooltip();
            if (canvasRoot == null || item == null || CustomDragState.DraggedItem != null || CustomDragState.DraggedTraderItem != null || CustomDragState.DraggedBuildWeapon != null) return;

            var tip = CreatePanel("ItemTooltip", canvasRoot, Vector2.zero, Vector2.zero,
                new Color(0.04f, 0.045f, 0.055f, 0.96f), BorderOlive);
            tip.GetComponent<Image>().raycastTarget = false;
            var rt = tip.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 1f);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.position = screenPos + new Vector2(16f, -16f);
            rt.sizeDelta = new Vector2(240f, 52f);
            _activeTooltip = tip;

            string body = $"{Loc.ItemName(item)}";
            if (ItemTagSupport.TryGetItemTag(item, out var tagLbl, out var tagCol, out _))
                body += $"\n<color=#{ColorUtility.ToHtmlStringRGB(tagCol)}><b>[{tagLbl}]</b></color>";
            if (IsWeaponInoperable(item, out var missingParts))
                body += Loc.T($"\n<color=#FF4848>⚠ Оружие не может стрелять! Нет детали: {string.Join(", ", missingParts)}</color>", $"\n<color=#FF4848>⚠ Weapon cannot fire! Missing part: {string.Join(", ", missingParts)}</color>");
            if (CustomDragState.IsWeaponModItemBlockedToRemoveInRaid(CustomDragState.InvController, item))
            {
                body += Loc.T("\n<color=#FF6050>⚠ В рейде нельзя снять с оружия</color>", "\n<color=#FF6050>⚠ Cannot be removed from weapon in raid</color>");
            }
            if (!hideWeightAndRagfair)
            {
                bool effSingleUnit = singleUnitOffer || item.UnlimitedCount || item.StackObjectsCount > Math.Max(1, item.StackMaxSize);
                float displayWeight = effSingleUnit && item.StackObjectsCount > 1
                    ? item.TotalWeight / item.StackObjectsCount
                    : item.TotalWeight;
                string extra = $"{displayWeight:0.00} {Loc.T("кг", "kg")}";
                if (item is Magazine m)
                    extra += $"  |  {FormatMagazineCountText(CustomDragState.InvController, m)}";
                else if (!effSingleUnit && item.StackObjectsCount > 1) extra += $"  |  x{item.StackObjectsCount}";
                body += $"\n<color=#9E9888>{extra}</color>";
                if (isBarter)
                    body += Loc.T("\n<color=#38D0F0>⇄ Бартерный предмет (обмен)</color>", "\n<color=#38D0F0>⇄ Barter item</color>");
                else if (!hideRagfairPrice && RagfairPriceCache.TryGetPriceTagText(item, out string priceTag, singleUnitOffer: effSingleUnit))
                    body += $"\n{priceTag}";
            }

            if (item is Weapon tipWep)
            {
                var rep = tipWep.GetItemComponent<RepairableComponent>();
                if (rep != null)
                    body += $"\n{Loc.T("Прочность:", "Durability:")} <color=#7CC850>{rep.Durability:0.#} / {rep.MaxDurability:0.#}</color>";
                foreach (var bLine in GetRepairBuffLines(item))
                    body += $"\n{bLine}";
                if (!string.IsNullOrEmpty(tipWep.AmmoCaliber))
                    body += $"\n{Loc.T("Калибр:", "Caliber:")} <color=#E0C060>{tipWep.AmmoCaliber}</color>  |  {Loc.T("Скорострельность:", "Fire rate:")} {tipWep.Template?.bFirerate ?? 0} {Loc.T("выстр/мин", "rpm")}";
                float moa = tipWep.GetTotalCenterOfImpact(true) * 34.3775f;
                body += $"\n{Loc.T("Эргономика:", "Ergonomics:")} <color=#7CC850>{tipWep.ErgonomicsTotal:0.#}</color>  |  {Loc.T("Точность (MOA):", "Accuracy (MOA):")} <color=#E0C060>{moa:0.00}</color>  |  {Loc.T("Дальность:", "Sighting range:")} {tipWep.GetSightingRange():0} {Loc.Eft("arena/Leaderboard/m")}";
                float vertRecoil = (tipWep.Template?.RecoilForceUp ?? 0f) * (1f + tipWep.RecoilDelta);
                float horizRecoil = tipWep.RecoilForceBack * (1f + tipWep.RecoilDelta);
                body += Loc.T(
                    $"\nОтдача: верт. <color=#E0C060>{vertRecoil:0}</color>  |  гориз. <color=#E0C060>{horizRecoil:0}</color>  |  нач. скор.: {tipWep.TotalVelocity:0} м/с",
                    $"\nRecoil: vert. <color=#E0C060>{vertRecoil:0}</color>  |  horiz. <color=#E0C060>{horizRecoil:0}</color>  |  muzzle vel.: {tipWep.TotalVelocity:0} m/s");

                var invCtrlTip = CustomDragState.InvController;
                if (invCtrlTip != null && ReferenceEquals(item.Owner, invCtrlTip))
                {
                    if (tipWep.Chambers != null && RaidMagAmmoKnowledge.IsChamberKnown(tipWep, invCtrlTip))
                    {
                        var chRounds = tipWep.Chambers
                            .Select(c => c?.ContainedItem)
                            .Where(r => r != null)
                            .Select(r => r is Ammo ca
                                ? $"{Loc.ItemShortName(ca)} (<color=#E0C060>{ca.Damage}</color>/<color=#7CC850>{ca.PenetrationPower}</color>)"
                                : Loc.ItemShortName(r!))
                            .ToList();
                        if (chRounds.Count > 0)
                            body += $"\n<color=#E0C060>{Loc.T("Патронник:", "Chamber:")}</color> <color=#D8D4C8>{string.Join(", ", chRounds)}</color>";
                    }
                    var wepMag = tipWep.GetCurrentMagazine();
                    if (wepMag != null)
                    {
                        int knownWepMag = RaidMagAmmoKnowledge.GetKnownTopCount(wepMag, invCtrlTip);
                        AppendMagazineAmmoLines(ref body, wepMag, knownWepMag, Loc.T("Магазин:", "Magazine:"));
                    }
                }
            }
            else
            {
                foreach (var bLine in GetRepairBuffLines(item))
                    body += $"\n{bLine}";
                Ammo? tipAmmo = item as Ammo ?? (item is AmmoBox tipBox ? tipBox.Cartridges?.Items?.FirstOrDefault() as Ammo : null);
                if (tipAmmo != null)
                {
                    body += $"\n{Loc.T("Урон:", "Damage:")} <color=#E0C060>{tipAmmo.Damage}</color>  |  {Loc.T("Бронепробитие:", "Penetration:")} <color=#7CC850>{tipAmmo.PenetrationPower}</color>";
                    body += $"\n{Loc.T("Урон броне:", "Armor damage:")} {tipAmmo.ArmorDamage}%  |  {Loc.T("Скорость:", "Velocity:")} {tipAmmo.InitialSpeed:0} {Loc.Eft("m/s")}";
                    if (tipAmmo.FragmentationChance > 0f)
                        body += $"\n{Loc.T("Шанс фрагментации:", "Frag. chance:")} {tipAmmo.FragmentationChance * 100f:0}%";
                    if (tipAmmo.HeavyBleedingDelta > 0f || tipAmmo.LightBleedingDelta > 0f)
                        body += Loc.T(
                            $"\nКровотечение: тяж. +{tipAmmo.HeavyBleedingDelta * 100f:0}%, лёгк. +{tipAmmo.LightBleedingDelta * 100f:0}%",
                            $"\nBleeding: heavy +{tipAmmo.HeavyBleedingDelta * 100f:0}%, light +{tipAmmo.LightBleedingDelta * 100f:0}%");
                }
                else if (item is Magazine tipMag &&
                         CustomDragState.InvController != null &&
                         ReferenceEquals(item.Owner, CustomDragState.InvController))
                {
                    int knownCnt = RaidMagAmmoKnowledge.GetKnownTopCount(tipMag, CustomDragState.InvController);
                    AppendMagazineAmmoLines(ref body, tipMag, knownCnt, Loc.T("Патроны:", "Loaded:"));
                }
                if (item is Mod)
                {
                    var (ergo, rec, acc, vel) = GetRecursiveModStats(item);
                    var modStats = new List<string>();
                    if (Mathf.Abs(ergo) > 0.01f)
                    {
                        string col = ergo > 0 ? "#7CC850" : "#E05050";
                        string sign = ergo > 0 ? "+" : "";
                        modStats.Add($"{Loc.T("Эргономика:", "Ergonomics:")} <color={col}>{sign}{ergo:0.#}</color>");
                    }
                    if (Mathf.Abs(rec) > 0.01f)
                    {
                        string col = rec < 0 ? "#7CC850" : "#E05050";
                        string sign = rec > 0 ? "+" : "";
                        modStats.Add($"{Loc.T("Отдача:", "Recoil:")} <color={col}>{sign}{rec:0.#}%</color>");
                    }
                    if (acc != 0)
                    {
                        string col = acc > 0 ? "#7CC850" : "#E05050";
                        string sign = acc > 0 ? "+" : "";
                        modStats.Add($"{Loc.T("Точность:", "Accuracy:")} <color={col}>{sign}{acc}%</color>");
                    }
                    if (Mathf.Abs(vel) > 0.05f)
                    {
                        string col = vel > 0 ? "#7CC850" : "#E05050";
                        string sign = vel > 0 ? "+" : "";
                        modStats.Add($"{Loc.T("Скорость:", "Muzzle vel.:")} <color={col}>{sign}{vel:0.#}%</color>");
                    }
                    if (modStats.Count > 0)
                        body += "\n" + string.Join("  |  ", modStats);
                }
            }

            string desc = Loc.ItemDesc(item);
            if (desc.Length > 180) desc = desc[..180] + "...";
            if (!string.IsNullOrEmpty(extraLine))
                body += $"\n<color=#E0C060>{extraLine}</color>";
            if (!string.IsNullOrEmpty(desc))
                body += $"\n<color=#7E7A70>{desc}</color>";
            if (ModItemSourceLookup.TryGetModName(item, out var modSourceName))
                body += $"\n<color=#78B8D8>{Loc.T("Мод:", "Mod:")} {modSourceName}</color>";

            var tipTmp = CreateText(tip.transform, font, body, fontSize,
                Vector2.zero, Vector2.one,
                TextAlignmentOptions.TopLeft, TextBeige);
            tipTmp.enableWordWrapping = true;
            var tipTrt = tipTmp.rectTransform;
            tipTrt.offsetMin = new Vector2(10f, 8f);
            tipTrt.offsetMax = new Vector2(-10f, -8f);

            const float padX = 20f;
            const float padY = 16f;
            const float minBoxW = 120f;
            const float maxBoxW = 400f;
            Vector2 pref = tipTmp.GetPreferredValues(body, maxBoxW - padX, Mathf.Infinity);
            float boxW = Mathf.Clamp(Mathf.Ceil(pref.x) + padX, minBoxW, maxBoxW);
            Vector2 finalPref = tipTmp.GetPreferredValues(body, boxW - padX, Mathf.Infinity);
            float boxH = Mathf.Max(34f, Mathf.Ceil(finalPref.y) + padY);
            rt.sizeDelta = new Vector2(boxW, boxH);
            tipTmp.ForceMeshUpdate();
            var follow = tip.AddComponent<TooltipFollowMouse>();
            follow.UpdatePosition();
        }

        public static void ShowRichTextTooltip(Transform canvasRoot, TMP_FontAsset? font, string body, float fontSize = 14f, float maxBoxW = 460f)
        {
            HideTooltip();
            if (canvasRoot == null || string.IsNullOrEmpty(body) || CustomDragState.DraggedItem != null || CustomDragState.DraggedTraderItem != null || CustomDragState.DraggedBuildWeapon != null) return;

            var tip = CreatePanel("ItemTooltip", canvasRoot, Vector2.zero, Vector2.zero,
                new Color(0.04f, 0.045f, 0.055f, 0.97f), BorderOlive);
            tip.GetComponent<Image>().raycastTarget = false;
            var rt = tip.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 1f);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.position = Input.mousePosition + new Vector3(16f, -16f, 0f);
            _activeTooltip = tip;

            var tipTmp = CreateText(tip.transform, font, body, fontSize,
                Vector2.zero, Vector2.one,
                TextAlignmentOptions.TopLeft, TextBeige);
            tipTmp.enableWordWrapping = true;
            var tipTrt = tipTmp.rectTransform;
            tipTrt.offsetMin = new Vector2(10f, 8f);
            tipTrt.offsetMax = new Vector2(-10f, -8f);

            const float padX = 20f;
            const float padY = 16f;
            Vector2 pref = tipTmp.GetPreferredValues(body, maxBoxW - padX, Mathf.Infinity);
            float boxW = Mathf.Clamp(Mathf.Ceil(pref.x) + padX, 160f, maxBoxW);
            Vector2 finalPref = tipTmp.GetPreferredValues(body, boxW - padX, Mathf.Infinity);
            float boxH = Mathf.Max(34f, Mathf.Ceil(finalPref.y) + padY);
            rt.sizeDelta = new Vector2(boxW, boxH);
            tipTmp.ForceMeshUpdate();
            var follow = tip.AddComponent<TooltipFollowMouse>();
            follow.UpdatePosition();
        }

        private sealed class TooltipFollowMouse : MonoBehaviour
        {
            private void Update() => UpdatePosition();

            public void UpdatePosition()
            {
                var rt = GetComponent<RectTransform>();
                if (rt == null) return;
                Vector2 sc = GetCanvasScale(rt);
                float slotOff = Mathf.Max(14f, CustomDragState.CurrentStashCellSize * 0.5f);
                float offX = slotOff * sc.x;
                float offY = slotOff * sc.y;
                float w = rt.sizeDelta.x * sc.x;
                float h = rt.sizeDelta.y * sc.y;
                Vector3 mouse = Input.mousePosition;
                float x = (mouse.x + offX + w <= Screen.width - 8f)
                    ? mouse.x + offX
                    : Mathf.Max(8f, mouse.x - offX - w);
                float y = (mouse.y - offY - h >= 8f)
                    ? mouse.y - offY
                    : Mathf.Min(Screen.height - 8f, mouse.y + offY + h);
                rt.position = new Vector3(x, y, 0f);
            }
        }


        public static List<(T Entry, int X, int Y, int W, int H)> PackItemsTight<T>(
            IReadOnlyList<T> entries, Func<T, Item> getItem, int cols, out int totalRows)
        {
            cols = Math.Max(1, cols);
            var result = new List<(T, int, int, int, int)>(entries.Count);
            var rows = new List<bool[]>();

            bool CanPlace(int x, int y, int w, int h)
            {
                if (x + w > cols) return false;
                while (rows.Count < y + h) rows.Add(new bool[cols]);
                for (int dy = 0; dy < h; dy++)
                    for (int dx = 0; dx < w; dx++)
                        if (rows[y + dy][x + dx]) return false;
                return true;
            }

            void Mark(int x, int y, int w, int h)
            {
                while (rows.Count < y + h) rows.Add(new bool[cols]);
                for (int dy = 0; dy < h; dy++)
                    for (int dx = 0; dx < w; dx++)
                        rows[y + dy][x + dx] = true;
            }

            foreach (var entry in entries)
            {
                var item = getItem(entry);
                int w = 1, h = 1;
                if (item != null)
                {
                    var sz = item.CalculateCellSize();
                    w = Math.Max(1, Math.Min(cols, sz.X));
                    h = Math.Max(1, sz.Y);
                }

                int placedX = 0, placedY = 0;
                bool placed = false;
                for (int y = 0; !placed; y++)
                {
                    for (int x = 0; x <= cols - w; x++)
                    {
                        if (CanPlace(x, y, w, h))
                        {
                            placedX = x;
                            placedY = y;
                            Mark(x, y, w, h);
                            placed = true;
                            break;
                        }
                    }
                }
                result.Add((entry, placedX, placedY, w, h));
            }

            totalRows = Math.Max(6, rows.Count + 1);
            return result;
        }

        public static GameObject CreateStashStyleGrid(Transform parent, string name, float cellSize, out RectTransform contentRt, bool showGridLines = true)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D), typeof(Image));
            scrollGo.transform.SetParent(parent, false);
            var srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(4f, 4f);
            srt.offsetMax = new Vector2(-16f, -4f);
            scrollGo.GetComponent<Image>().color = new Color(0.03f, 0.035f, 0.04f, 1f);

            var contentGo = new GameObject("GridContent", typeof(RectTransform), typeof(Image));
            contentGo.transform.SetParent(scrollGo.transform, false);
            contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(0f, 1f);
            contentRt.pivot = new Vector2(0f, 1f);
            contentRt.anchoredPosition = Vector2.zero;

            var gridBg = contentGo.GetComponent<Image>();
            if (showGridLines)
            {
                gridBg.sprite = CustomDragState.GetGridCellSprite();
                gridBg.type = Image.Type.Tiled;
                gridBg.pixelsPerUnitMultiplier = 64f / cellSize;
                gridBg.color = Color.white;
            }
            else
            {
                gridBg.sprite = null;
                gridBg.type = Image.Type.Simple;
                gridBg.color = Color.clear;
            }

            var sbGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(parent, false);
            var sbrt = sbGo.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(1f, 0f);
            sbrt.anchorMax = new Vector2(1f, 1f);
            sbrt.offsetMin = new Vector2(-14f, 4f);
            sbrt.offsetMax = new Vector2(-3f, -4f);
            sbGo.GetComponent<Image>().color = new Color(0.06f, 0.065f, 0.07f, 1f);

            var slide = new GameObject("SlidingArea", typeof(RectTransform));
            slide.transform.SetParent(sbGo.transform, false);
            var slrt = slide.GetComponent<RectTransform>();
            slrt.anchorMin = Vector2.zero;
            slrt.anchorMax = Vector2.one;
            slrt.offsetMin = new Vector2(1f, 2f);
            slrt.offsetMax = new Vector2(-1f, -2f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(slide.transform, false);
            var hrt = handle.GetComponent<RectTransform>();
            hrt.anchorMin = Vector2.zero;
            hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero;
            hrt.offsetMax = Vector2.zero;
            var himg = handle.GetComponent<Image>();
            himg.color = new Color(0.42f, 0.40f, 0.32f, 0.95f);

            var sb = sbGo.GetComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.targetGraphic = himg;
            sb.handleRect = hrt;

            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = srt;
            sr.content = contentRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            sr.scrollSensitivity = 38f;
            return scrollGo;
        }

        public static void ComputeFullWidthGridMetrics(RectTransform contentRt, float targetCell, int minCols, out int cols, out float cell, out float viewW)
        {
            var vp = contentRt != null ? contentRt.parent as RectTransform : null;
            viewW = vp != null && vp.rect.width > 120f ? vp.rect.width : 640f;
            cols = Math.Max(minCols, Mathf.RoundToInt(viewW / targetCell));
            cell = viewW / cols;
            if (contentRt != null)
            {
                var bg = contentRt.GetComponent<Image>();
                if (bg != null) bg.pixelsPerUnitMultiplier = 64f / cell;
            }
        }


        public static GameObject SpawnStashStyleTile(Transform gridContent, Item item, int gx, int gy, int w, int h,
            float cellSize, TMP_FontAsset? font, string? bottomText, Color? borderColor = null, Action? onClick = null, Color? bottomColor = null)
        {
            var tile = new GameObject($"Tile_{item.Id}", typeof(RectTransform), typeof(Image));
            tile.transform.SetParent(gridContent, false);
            var rt = tile.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w * cellSize - 2f, h * cellSize - 2f);
            rt.anchoredPosition = new Vector2(gx * cellSize + 1f, -gy * cellSize - 1f);

            tile.GetComponent<Image>().color = borderColor ?? BorderOlive;
            var innerGo = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(tile.transform, false);
            var inrt = innerGo.GetComponent<RectTransform>();
            inrt.anchorMin = Vector2.zero;
            inrt.anchorMax = Vector2.one;
            inrt.offsetMin = new Vector2(1f, 1f);
            inrt.offsetMax = new Vector2(-1f, -1f);
            var inImg = innerGo.GetComponent<Image>();
            inImg.color = GetItemTileBackgroundColor(item);
            inImg.raycastTarget = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(tile.transform, false);
            var irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.04f, 0.04f);
            irt.anchorMax = new Vector2(0.96f, 0.96f);
            irt.offsetMin = Vector2.zero;
            irt.offsetMax = Vector2.zero;
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            bool examined = CustomDragState.InvController == null || CustomDragState.InvController.Examined(item);
            CustomDragState.BindItemIcon(iconImg, item);

            var tileNameTmp = CreateText(tile.transform, font, examined ? Loc.ItemShortName(item) : Loc.T("Не изучено", "Not examined"), 12f,
                new Vector2(0.05f, 0.70f), new Vector2(0.95f, 0.97f),
                TextAlignmentOptions.TopRight, TextBeige);
            tileNameTmp.enableWordWrapping = false;
            tileNameTmp.overflowMode = TextOverflowModes.Ellipsis;
            ApplyItemTextShadow(tileNameTmp, font);

            if (examined)
            {
                AttachArmorClassBadge(tile.transform, item, font);
                AttachFirBadge(tile.transform, item, font);
                AttachHasItemsInsideBadge(tile.transform, item, font);
            }
            else
            {
                iconImg.color = new Color(0.05f, 0.05f, 0.05f, 0.92f);
                CreateText(tile.transform, font, "?", 18f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, TextDim);
            }
            AttachJunkSaleMarker(tile.transform, item.Id, font);

            float curDur = 0f, maxDur = 0f;
            bool hasDurability = examined && TryGetEffectiveDurability(item, out curDur, out maxDur);
            if (examined && item is Weapon wepTile)
            {
                AttachWeaponDurabilityAndAmmo(tile.transform, font, CustomDragState.InvController, wepTile, 12f, !string.IsNullOrEmpty(bottomText));
                if (!string.IsNullOrEmpty(bottomText))
                {
                    var btTmp = CreateText(tile.transform, font, bottomText, 12f,
                        new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.34f),
                        TextAlignmentOptions.BottomRight, bottomColor ?? TextGold);
                    btTmp.enableWordWrapping = false;
                    btTmp.overflowMode = TextOverflowModes.Ellipsis;
                    ApplyItemTextShadow(btTmp, font);
                }
            }
            else
            {
                if (hasDurability && !string.IsNullOrEmpty(bottomText))
                {
                    var dTmp = CreateText(tile.transform, font, $"{curDur:0}/{maxDur:0}", 12f,
                        new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.46f),
                        TextAlignmentOptions.BottomRight, TextGold);
                    ApplyItemTextShadow(dTmp, font);
                }
                else if (examined && !string.IsNullOrEmpty(bottomText))
                {
                    var medTile = item.GetItemComponent<MedKitComponent>();
                    var rkTile = item.GetItemComponent<RepairKitComponent>();
                    var keyTile = item.GetItemComponent<KeyComponent>();
                    if (medTile != null && medTile.MaxHpResource > 1f)
                    {
                        var mTmp = CreateText(tile.transform, font, $"{medTile.HpResource:0}/{medTile.MaxHpResource:0}", 12f,
                            new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.46f),
                            TextAlignmentOptions.BottomRight, new Color(0.92f, 0.42f, 0.40f, 1f));
                        ApplyItemTextShadow(mTmp, font);
                    }
                    else if (rkTile != null)
                    {
                        float maxRk = (item.Template as RepairKitTemplate)?.MaxRepairResource ?? 0f;
                        string rkStr = maxRk > 0f ? $"{rkTile.Resource:0}/{maxRk:0}" : $"{rkTile.Resource:0}";
                        var rTmp = CreateText(tile.transform, font, rkStr, 12f,
                            new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.46f),
                            TextAlignmentOptions.BottomRight, TextGold);
                        ApplyItemTextShadow(rTmp, font);
                    }
                    else if (keyTile?.Template != null && keyTile.Template.MaximumNumberOfUsage > 0)
                    {
                        int remUses = Math.Max(0, keyTile.Template.MaximumNumberOfUsage - keyTile.NumberOfUsages);
                        var kTmp = CreateText(tile.transform, font, $"{remUses}/{keyTile.Template.MaximumNumberOfUsage}", 12f,
                            new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.46f),
                            TextAlignmentOptions.BottomRight, TextGold);
                        ApplyItemTextShadow(kTmp, font);
                    }
                }

                string? resolvedBottom = bottomText;
                if (string.IsNullOrEmpty(resolvedBottom) && hasDurability)
                    resolvedBottom = $"{curDur:0}/{maxDur:0}";

                if (!string.IsNullOrEmpty(resolvedBottom))
                {
                    var rbTmp = CreateText(tile.transform, font, resolvedBottom, 12f,
                        new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.34f),
                        TextAlignmentOptions.BottomRight, bottomColor ?? TextGold);
                    rbTmp.enableWordWrapping = false;
                    rbTmp.overflowMode = TextOverflowModes.Ellipsis;
                    ApplyItemTextShadow(rbTmp, font);
                }
            }

            if (onClick != null)
            {
                var btn = tile.AddComponent<Button>();
                btn.transition = Selectable.Transition.ColorTint;
                btn.onClick.AddListener(() => onClick());
            }

            return tile;
        }

        private const string SellJunkPrefKey = "FastMenu_SellJunkIds";
        private static HashSet<string>? _markedForSaleIds;
        public static event Action? OnJunkMarksChanged;

        private static HashSet<string> EnsureMarkedForSaleLoaded()
        {
            if (_markedForSaleIds != null) return _markedForSaleIds;
            _markedForSaleIds = new HashSet<string>();
            string raw = PlayerPrefs.GetString(SellJunkPrefKey, "");
            if (!string.IsNullOrWhiteSpace(raw))
            {
                foreach (var id in raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    _markedForSaleIds.Add(id);
            }
            return _markedForSaleIds;
        }

        private static void SaveMarkedForSale()
        {
            if (_markedForSaleIds == null) return;
            PlayerPrefs.SetString(SellJunkPrefKey, string.Join(",", _markedForSaleIds));
            PlayerPrefs.Save();
        }

        public static bool IsMarkedForSale(string? itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return false;
            return EnsureMarkedForSaleLoaded().Contains(itemId);
        }

        public static int CountMarkedForSaleInInventory(InventoryController? invController)
        {
            var set = EnsureMarkedForSaleLoaded();
            if (set.Count == 0 || invController?.Inventory == null) return 0;
            var seen = new HashSet<string>();
            void Scan(CompoundItem? root)
            {
                if (root == null) return;
                foreach (var it in root.GetAllItems())
                {
                    if (it != null && it != root && !(it is Money) && set.Contains(it.Id))
                        seen.Add(it.Id);
                }
            }
            Scan(invController.Inventory.Stash);
            Scan(invController.Inventory.Equipment);
            return seen.Count;
        }

        public static bool HasAnyMarkedForSaleInInventory(InventoryController? invController) =>
            CountMarkedForSaleInInventory(invController) > 0;

        public static void ToggleMarkForSale(string? itemId, Item? item = null)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            if (item is Money) return;
            var set = EnsureMarkedForSaleLoaded();
            if (!set.Remove(itemId))
                set.Add(itemId);
            SaveMarkedForSale();
            FastMenuUI.RefreshSellJunkBadgeNow();
            OnJunkMarksChanged?.Invoke();
        }

        public static void HandleSellHotkeyF()
        {
            var selected = CustomDragState.GetValidSelectedItems();
            if (selected.Count > 0)
            {
                var set = EnsureMarkedForSaleLoaded();
                var markable = selected.Where(it => it != null && it is not Money && !string.IsNullOrEmpty(it.Id)).ToList();
                if (markable.Count == 0) return;

                bool allMarked = markable.All(it => set.Contains(it.Id));
                if (allMarked)
                {
                    foreach (var it in markable) set.Remove(it.Id);
                }
                else
                {
                    foreach (var it in markable) set.Add(it.Id);
                }
                SaveMarkedForSale();
                FastMenuUI.RefreshSellJunkBadgeNow();
                OnJunkMarksChanged?.Invoke();
                return;
            }

            var hovered = CustomDragState.HoveredItem;
            if (hovered != null)
                ToggleMarkForSale(hovered.Id, hovered);
        }

        public static void UnmarkForSale(string? itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            if (EnsureMarkedForSaleLoaded().Remove(itemId))
            {
                SaveMarkedForSale();
                FastMenuUI.RefreshSellJunkBadgeNow();
                OnJunkMarksChanged?.Invoke();
            }
        }


        public static void AttachJunkSaleMarker(Transform parent, string? itemId, TMP_FontAsset? font)
        {
            if (parent == null || string.IsNullOrEmpty(itemId)) return;
            if (parent.Find("JunkSaleBadge") != null) return;

            var badgeGo = new GameObject("JunkSaleBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(parent, false);
            var brt = badgeGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(0f, 0f);
            brt.pivot = new Vector2(0f, 0f);
            brt.anchoredPosition = new Vector2(2f, 2f);
            brt.sizeDelta = new Vector2(15f, 15f);

            var bg = badgeGo.GetComponent<Image>();
            bg.color = new Color(0.86f, 0.45f, 0.08f, 0.96f);
            bg.raycastTarget = false;

            CreateText(badgeGo.transform, font, "₽", 12f, Vector2.zero, Vector2.one,
                TextAlignmentOptions.Center, new Color(1f, 0.97f, 0.85f, 1f));

            var marker = parent.gameObject.AddComponent<JunkSaleMarkerBadge>();
            marker.ItemId = itemId;
            marker.BadgeGo = badgeGo;
            badgeGo.SetActive(IsMarkedForSale(itemId));
        }

        private sealed class JunkSaleMarkerBadge : MonoBehaviour
        {
            public string? ItemId;
            public GameObject? BadgeGo;

            private void OnEnable()
            {
                OnJunkMarksChanged += RefreshState;
                RefreshState();
            }

            private void OnDisable()
            {
                OnJunkMarksChanged -= RefreshState;
            }

            private void RefreshState()
            {
                if (BadgeGo != null)
                    BadgeGo.SetActive(IsMarkedForSale(ItemId));
            }
        }


        public static int GetEffectiveArmorClass(Item? item)
        {
            if (item == null) return 0;
            if (item is EFT.InventoryLogic.CompoundItem ci && ci.Slots != null)
            {
                int plateMax = 0;
                int builtInMax = 0;
                foreach (var slot in ci.Slots)
                {
                    if (slot?.ContainedItem == null) continue;
                    var ac = slot.ContainedItem.GetItemComponent<EFT.InventoryLogic.ArmorComponent>();
                    if (ac == null || ac.ArmorClass <= 0) continue;
                    if (!slot.Locked)
                        plateMax = Math.Max(plateMax, ac.ArmorClass);
                    else
                        builtInMax = Math.Max(builtInMax, ac.ArmorClass);
                }
                if (plateMax > 0) return plateMax;
                if (builtInMax > 0) return builtInMax;
            }
            var directAc = item.GetItemComponent<EFT.InventoryLogic.ArmorComponent>();
            return directAc != null ? Math.Max(0, directAc.ArmorClass) : 0;
        }

        public static int GetEffectiveArmorOrAmmoClass(Item? item)
        {
            if (item == null) return 0;
            if (item is Ammo am)
                return Math.Clamp(am.PenetrationPower / 10, 0, 6);
            if (item is AmmoBox ab && ab.Cartridges?.Items?.FirstOrDefault() is Ammo boxAm)
                return Math.Clamp(boxAm.PenetrationPower / 10, 0, 6);
            return GetEffectiveArmorClass(item);
        }

        public static void AttachShortNameBadge(Transform parent, Item? item, TMP_FontAsset? font)
        {
            if (parent == null || item == null) return;
            bool hasTag = ItemTagSupport.TryGetItemTag(item, out string tagName, out Color tagColor, out Color tagShadowColor);
            string shortName = hasTag
                ? tagName
                : (item is AmmoBox ab && ab.Cartridges?.Items?.FirstOrDefault() is Ammo boxAm
                    ? Loc.ItemShortName(boxAm)
                    : Loc.ItemShortName(item));
            if (string.IsNullOrWhiteSpace(shortName)) return;

            if (hasTag)
            {
                var shGo = new GameObject("ShortNameBadgeShadow", typeof(RectTransform), typeof(TextMeshProUGUI));
                shGo.transform.SetParent(parent, false);
                var shRt = shGo.GetComponent<RectTransform>();
                shRt.anchorMin = new Vector2(0.04f, 0.72f);
                shRt.anchorMax = new Vector2(0.96f, 0.96f);
                shRt.offsetMin = new Vector2(1.3f, -1.3f);
                shRt.offsetMax = new Vector2(1.3f, -1.3f);
                var shTmp = shGo.GetComponent<TextMeshProUGUI>();
                if (font != null) shTmp.font = font;
                shTmp.text = $"<b>{shortName}</b>";
                shTmp.fontSize = 12f;
                shTmp.alignment = TextAlignmentOptions.TopLeft;
                shTmp.color = tagShadowColor;
                shTmp.enableWordWrapping = false;
                shTmp.overflowMode = TextOverflowModes.Ellipsis;
                shTmp.raycastTarget = false;
            }

            var go = new GameObject("ShortNameBadge", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.04f, 0.72f);
            rt.anchorMax = new Vector2(0.96f, 0.96f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            var resolvedFont = font ?? GetTarkovFont();
            if (resolvedFont != null) tmp.font = resolvedFont;
            tmp.text = hasTag ? $"<b>{shortName}</b>" : shortName;
            tmp.fontSize = 12f;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.color = hasTag ? tagColor : TextBeige;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            if (!hasTag) ApplyItemTextShadow(tmp, font);
        }

        public static string FormatMagazineCountText(InventoryController? invCtrl, Magazine mg)
        {
            bool inRaid = CustomDragState.IsActuallyInRaid;
            if (!inRaid || invCtrl == null || invCtrl.CheckedMagazine(mg))
                return $"{mg.Count}/{mg.MaxCount}";
            return $"?/{mg.MaxCount}";
        }

        public static List<(string Code, string NameRu, Color Color, bool IsBuff, string RawTypeName)> GetBodyPartEffectsSummary(
            EFT.HealthSystem.IHealthController? hc, EBodyPart part)
        {
            var list = new List<(string Code, string NameRu, Color Color, bool IsBuff, string RawTypeName)>();
            if (hc == null) return list;
            try
            {
                var seen = new HashSet<string>();
                IEnumerable<EFT.HealthSystem.IHealthEffect> iter = hc.GetAllEffects(part);
                foreach (var eff in iter)
                {
                    if (eff == null || eff is EFT.HealthSystem.IExistence) continue;
                    bool isOffline = hc is EFT.HealthSystem.OfflineHealthController;
                    if (!isOffline && !eff.Active && !eff.Residual) continue;
                    if (eff.State.ToString().Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                    string tName = eff.Type?.Name ?? eff.GetType().Name;
                    if (tName.IndexOf("Existence", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    (string Code, string NameRu, Color Color, bool IsBuff) mapped;
                    if (tName.IndexOf("HeavyBleeding", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ТК", "HB"), Loc.Eft("HeavyBleeding"), new Color(0.90f, 0.16f, 0.16f, 1f), false);
                    else if (tName.IndexOf("LightBleeding", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ЛК", "LB"), Loc.Eft("LightBleeding"), new Color(0.95f, 0.44f, 0.22f, 1f), false);
                    else if (tName.IndexOf("Fracture", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("П", "FR"), Loc.Eft("BrokenBone"), new Color(0.95f, 0.72f, 0.18f, 1f), false);
                    else if (tName.IndexOf("SevereMusclePain", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("СБ", "SP"), Loc.T("Сильная боль в мышцах", "Severe muscle pain"), new Color(0.88f, 0.42f, 0.24f, 1f), false);
                    else if (tName.IndexOf("MildMusclePain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("MusclePain", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("МБ", "MP"), Loc.T("Боль в мышцах", "Mild muscle pain"), new Color(0.88f, 0.60f, 0.25f, 1f), false);
                    else if (tName.IndexOf("PainKiller", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ОБ", "PK"), Loc.Eft("Painkiller"), new Color(0.96f, 0.82f, 0.18f, 1f), true);
                    else if (tName.IndexOf("Pain", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("Б", "PN"), Loc.T("Боль", "Pain"), new Color(0.88f, 0.52f, 0.20f, 1f), false);
                    else if (tName.IndexOf("Tremor", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("Т", "TR"), Loc.Eft("Tremor"), new Color(0.84f, 0.58f, 0.25f, 1f), false);
                    else if (tName.IndexOf("TunnelVision", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ТЗ", "TV"), Loc.Eft("tunnelvision"), new Color(0.84f, 0.36f, 0.36f, 1f), false);
                    else if (tName.IndexOf("Contusion", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("К", "CN"), Loc.Eft("Contusion"), new Color(0.70f, 0.50f, 0.90f, 1f), false);
                    else if (tName.IndexOf("Wound", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("Р", "FW"), Loc.T("Свежая рана", "Fresh wound"), new Color(0.80f, 0.42f, 0.32f, 1f), false);
                    else if (tName.IndexOf("StimulatorDebuff", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ДС", "SD"), Loc.T("Дебафф стимулятора", "Stimulator debuff"), new Color(0.90f, 0.42f, 0.28f, 1f), false);
                    else if (tName.IndexOf("Stimulator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("Buff", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("Regen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("HealthGain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("HealthBoost", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("Endurance", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("Antidote", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("Berserk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             tName.IndexOf("MedEffect", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("БФ", "BF"), Loc.T("Положительный эффект", "Positive effect"), new Color(0.96f, 0.82f, 0.18f, 1f), true);
                    else if (tName.IndexOf("LethalIntoxication", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("СО", "LI"), Loc.T("Смертельное отравление", "Lethal intoxication"), new Color(0.75f, 0.22f, 0.65f, 1f), false);
                    else if (tName.IndexOf("Intoxication", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ОТ", "TX"), Loc.Eft("Intoxication"), new Color(0.55f, 0.78f, 0.25f, 1f), false);
                    else if (tName.IndexOf("RadExposure", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("РД", "RD"), Loc.T("Радиация", "Radiation"), new Color(0.65f, 0.85f, 0.20f, 1f), false);
                    else if (tName.IndexOf("OverEncumbered", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ПГ", "OE"), Loc.T("Сильный перегруз", "Overweight"), new Color(0.88f, 0.32f, 0.24f, 1f), false);
                    else if (tName.IndexOf("Encumbered", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ПР", "EN"), Loc.T("Перегруз", "Encumbered"), new Color(0.88f, 0.58f, 0.24f, 1f), false);
                    else if (tName.IndexOf("Frostbite", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ОМ", "FB"), Loc.T("Обморожение", "Frostbite"), new Color(0.45f, 0.78f, 0.95f, 1f), false);
                    else if (tName.IndexOf("Flash", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ОС", "FL"), Loc.T("Ослепление", "Flashed"), new Color(0.92f, 0.88f, 0.50f, 1f), false);
                    else if (tName.IndexOf("Stun", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ОГ", "ST"), Loc.T("Оглушение", "Stunned"), new Color(0.76f, 0.58f, 0.88f, 1f), false);
                    else if (tName.IndexOf("Disorientation", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ДЗ", "DS"), Loc.T("Дезориентация", "Disorientation"), new Color(0.76f, 0.58f, 0.88f, 1f), false);
                    else if (tName.IndexOf("BodyTemperature", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ТМ", "BT"), Loc.T("Температура тела", "Body temperature"), new Color(0.86f, 0.55f, 0.30f, 1f), false);
                    else if (tName.IndexOf("ChronicStaminaFatigue", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("УС", "CF"), Loc.T("Хроническая усталость", "Chronic fatigue"), new Color(0.86f, 0.52f, 0.25f, 1f), false);
                    else if (tName.IndexOf("ZombieInfection", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ЗИ", "ZI"), Loc.T("Заражение", "Infection"), new Color(0.55f, 0.82f, 0.25f, 1f), false);
                    else if (tName.IndexOf("LowEdgeHealth", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("КЗ", "LH"), Loc.T("Критическое состояние", "Critical health"), new Color(0.90f, 0.16f, 0.16f, 1f), false);
                    else if (tName.IndexOf("MisfireEffect", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ОЧ", "MF"), Loc.T("Осечка", "Misfire"), new Color(0.88f, 0.52f, 0.20f, 1f), false);
                    else if (tName.IndexOf("PanicEffect", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ПН", "PN"), Loc.T("Паника", "Panic"), new Color(0.88f, 0.42f, 0.25f, 1f), false);
                    else if (tName.IndexOf("SandingScreen", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ПШ", "SS"), Loc.T("Запыление экрана", "Sand on screen"), new Color(0.82f, 0.68f, 0.36f, 1f), false);
                    else if (tName.IndexOf("StaminaZeroEffect", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ВС", "SZ"), Loc.T("Истощение стамины", "Stamina exhausted"), new Color(0.86f, 0.52f, 0.25f, 1f), false);
                    else if (tName.IndexOf("Dehydration", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ОЗ", "DH"), Loc.Eft("Dehydration"), new Color(0.90f, 0.52f, 0.18f, 1f), false);
                    else if (tName.IndexOf("Exhaustion", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapped = (Loc.T("ИС", "EX"), Loc.Eft("Exhaustion"), new Color(0.90f, 0.52f, 0.18f, 1f), false);
                    else
                        mapped = (tName.Length >= 2 ? tName.Substring(0, 2) : tName, tName, new Color(0.90f, 0.32f, 0.32f, 1f), false);

                    if (seen.Add(tName))
                        list.Add((mapped.Code, mapped.NameRu, mapped.Color, mapped.IsBuff, tName));
                }
            }
            catch { }
            return list;
        }

        private static EFT.UI.StaticIcons? _cachedStaticIcons;
        private static EFT.UI.DragAndDrop.ContainedGridsView? _cachedContainedGridsTemplate;

        public static Sprite? GetEftEffectSprite(string? effectTypeName)
        {
            if (string.IsNullOrEmpty(effectTypeName)) return null;
            if (_cachedStaticIcons == null)
                _cachedStaticIcons = EFTHardSettings.Instance?.StaticIcons
                                  ?? Resources.FindObjectsOfTypeAll<EFT.UI.StaticIcons>().FirstOrDefault();
            var icons = _cachedStaticIcons?.EffectIcons;
            if (icons == null) return null;
            string t = effectTypeName!;
            if (t.IndexOf("HeavyBleeding", StringComparison.OrdinalIgnoreCase) >= 0) return icons.HeavyBleeding;
            if (t.IndexOf("LightBleeding", StringComparison.OrdinalIgnoreCase) >= 0) return icons.LightBleeding;
            if (t.IndexOf("Fracture", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Fracture;
            if (t.IndexOf("PainKiller", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Painkiller;
            if (t.IndexOf("MildMusclePain", StringComparison.OrdinalIgnoreCase) >= 0) return icons.MildMusclePain;
            if (t.IndexOf("SevereMusclePain", StringComparison.OrdinalIgnoreCase) >= 0) return icons.SevereMusclePain;
            if (t.IndexOf("Pain", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Pain;
            if (t.IndexOf("Tremor", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Tremor;
            if (t.IndexOf("Contusion", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Contusion;
            if (t.IndexOf("Wound", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Wound;
            if (t.IndexOf("Dehydration", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Dehydration;
            if (t.IndexOf("Exhaustion", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Exhaustion;
            if (t.IndexOf("TunnelVision", StringComparison.OrdinalIgnoreCase) >= 0) return icons.TunnelVision;
            if (t.IndexOf("LethalIntoxication", StringComparison.OrdinalIgnoreCase) >= 0) return icons.LethalIntoxication;
            if (t.IndexOf("Intoxication", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Intoxication;
            if (t.IndexOf("Berserk", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Berserk;
            if (t.IndexOf("Stun", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Stun;
            if (t.IndexOf("ChronicStaminaFatigue", StringComparison.OrdinalIgnoreCase) >= 0) return icons.ChronicStaminaFatigue;
            if (t.IndexOf("OverEncumbered", StringComparison.OrdinalIgnoreCase) >= 0) return icons.OverEncumbered;
            if (t.IndexOf("Encumbered", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Encumbered;
            if (t.IndexOf("Frostbite", StringComparison.OrdinalIgnoreCase) >= 0) return icons.Frostbite;
            if (t.IndexOf("ZombieInfection", StringComparison.OrdinalIgnoreCase) >= 0) return icons.ZombieInfection;
            if (t.IndexOf("StimulatorDebuff", StringComparison.OrdinalIgnoreCase) >= 0) return icons.StimulatorDebuff;
            if (t.IndexOf("Stimulator", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("Buff", StringComparison.OrdinalIgnoreCase) >= 0)
                return icons.StimulatorBuff;
            return null;
        }

        private static void SpawnEffectBadgeIcon(Transform parent, string name,
            (string Code, string NameRu, Color Color, bool IsBuff, string RawTypeName) eff, float iconSize)
        {
            var sprite = GetEftEffectSprite(eff.RawTypeName);
            var go = CreateRect(name, parent, Vector2.zero, Vector2.one,
                sprite != null ? Color.white : eff.Color);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.preserveAspect = true;
            }
            float sz = sprite != null ? iconSize : Mathf.Max(9f, iconSize - 4f);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(sz, sz);
            if (sprite == null)
            {
                var outl = go.AddComponent<Outline>();
                outl.effectColor = new Color(0f, 0f, 0f, 0.92f);
                outl.effectDistance = new Vector2(1f, -1f);
            }
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = sz;
            le.preferredHeight = sz;
        }

        public static void AttachBodyPartEffectBadges(Transform hpBar, TMP_FontAsset? font,
            EFT.HealthSystem.IHealthController? hc, EBodyPart part)
        {
            if (hpBar == null) return;
            foreach (var oldName in new[] { "EffectBadges", "BuffSquares", "DebuffSquares" })
            {
                var old = hpBar.Find(oldName);
                if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            }

            var effects = GetBodyPartEffectsSummary(hc, part);
            var buffs = effects.Where(e => e.IsBuff).Take(5).ToList();
            var debuffs = effects.Where(e => !e.IsBuff).Take(5).ToList();
            const float iconSize = 13f;

            if (buffs.Count > 0)
            {
                var buffRow = CreateRect("BuffSquares", hpBar, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Color.clear);
                var brt = buffRow.GetComponent<RectTransform>();
                brt.pivot = new Vector2(0f, 0.5f);
                brt.anchoredPosition = new Vector2(2f, 0f);
                brt.sizeDelta = new Vector2(buffs.Count * (iconSize + 2f), iconSize + 1f);
                buffRow.GetComponent<Image>().raycastTarget = false;
                var bhlg = buffRow.AddComponent<HorizontalLayoutGroup>();
                bhlg.spacing = 2f;
                bhlg.childControlWidth = true;
                bhlg.childControlHeight = true;
                bhlg.childForceExpandWidth = false;
                bhlg.childForceExpandHeight = false;
                bhlg.childAlignment = TextAnchor.MiddleLeft;
                for (int i = 0; i < buffs.Count; i++)
                    SpawnEffectBadgeIcon(buffRow.transform, $"B_{i}", buffs[i], iconSize);
                buffRow.transform.SetAsLastSibling();
            }

            if (debuffs.Count > 0)
            {
                var debuffRow = CreateRect("DebuffSquares", hpBar, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Color.clear);
                var drt = debuffRow.GetComponent<RectTransform>();
                drt.pivot = new Vector2(1f, 0.5f);
                drt.anchoredPosition = new Vector2(-2f, 0f);
                drt.sizeDelta = new Vector2(debuffs.Count * (iconSize + 2f), iconSize + 1f);
                debuffRow.GetComponent<Image>().raycastTarget = false;
                var dhlg = debuffRow.AddComponent<HorizontalLayoutGroup>();
                dhlg.spacing = 2f;
                dhlg.childControlWidth = true;
                dhlg.childControlHeight = true;
                dhlg.childForceExpandWidth = false;
                dhlg.childForceExpandHeight = false;
                dhlg.childAlignment = TextAnchor.MiddleRight;
                for (int i = 0; i < debuffs.Count; i++)
                    SpawnEffectBadgeIcon(debuffRow.transform, $"D_{i}", debuffs[i], iconSize);
                debuffRow.transform.SetAsLastSibling();
            }

            var hoverTip = hpBar.GetComponent<BodyPartHealthHoverTooltip>() ?? hpBar.gameObject.AddComponent<BodyPartHealthHoverTooltip>();
            hoverTip.Hc = hc;
            hoverTip.Part = part;
            hoverTip.Font = font;
            hoverTip.FilterEffectType = null;
        }

        public static void SetBodyPartTooltipHovered(Transform? hpBar, bool hovered)
        {
            if (hpBar == null) return;
            var tip = hpBar.GetComponent<BodyPartHealthHoverTooltip>();
            if (tip != null) tip.SetHovered(hovered);
        }

        private sealed class BodyPartHealthHoverTooltip : MonoBehaviour,
            UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
        {
            public EFT.HealthSystem.IHealthController? Hc;
            public EBodyPart Part;
            public TMP_FontAsset? Font;
            public string? FilterEffectType;
            private bool _hovered;
            private GameObject? _tipGo;
            private TextMeshProUGUI? _tipTxt;
            private float _nextTick;

            public void SetHovered(bool hovered)
            {
                if (_hovered == hovered) return;
                _hovered = hovered;
                if (_hovered)
                {
                    _nextTick = 0f;
                    UpdateTooltip();
                }
                else if (_tipGo != null)
                {
                    UnityEngine.Object.Destroy(_tipGo);
                    _tipGo = null;
                    _tipTxt = null;
                }
            }

            public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
            {
                _hovered = true;
                _nextTick = 0f;
                UpdateTooltip();
            }

            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
            {
                _hovered = false;
                if (_tipGo != null) { UnityEngine.Object.Destroy(_tipGo); _tipGo = null; _tipTxt = null; }
            }

            private void OnDisable()
            {
                _hovered = false;
                if (_tipGo != null) { UnityEngine.Object.Destroy(_tipGo); _tipGo = null; _tipTxt = null; }
            }

            private void Update()
            {
                if (!_hovered) return;
                if (_tipGo != null)
                {
                    PositionTooltip(Input.mousePosition);
                }
                if (Time.unscaledTime >= _nextTick)
                {
                    _nextTick = Time.unscaledTime + 0.25f;
                    UpdateTooltip();
                }
            }

            private void PositionTooltip(Vector3 screenPos)
            {
                if (_tipGo == null) return;
                var rt = _tipGo.GetComponent<RectTransform>();
                Vector2 sc = GetCanvasScale(rt);
                float tipW = rt.sizeDelta.x * sc.x;
                float tipH = rt.sizeDelta.y * sc.y;
                float px = screenPos.x + 14f * sc.x + tipW > Screen.width - 8f
                    ? Mathf.Max(8f, screenPos.x - 14f * sc.x - tipW)
                    : Mathf.Clamp(screenPos.x + 14f * sc.x, 8f, Mathf.Max(8f, Screen.width - tipW - 8f));
                float py = Mathf.Clamp(screenPos.y - 14f * sc.y, tipH + 8f, Mathf.Max(tipH + 8f, Screen.height - 8f));
                rt.position = new Vector3(px, py, 0f);
            }

            private void UpdateTooltip()
            {
                if (Hc == null) return;
                var lines = new List<string>();
                try
                {
                    if (Part != EBodyPart.Common && Hc.IsBodyPartDestroyed(Part) &&
                        (string.IsNullOrEmpty(FilterEffectType) || FilterEffectType == "__DESTROYED__"))
                        lines.Add($"<color=#E04040>• {Loc.T("Часть тела уничтожена", "Body part destroyed")}</color>");
                    bool isOffline = Hc is EFT.HealthSystem.OfflineHealthController;
                    foreach (var eff in Hc.GetAllActiveEffects(Part))
                    {
                        if (eff == null || eff is EFT.HealthSystem.IExistence) continue;
                        if (!isOffline && !eff.Active && !eff.Residual) continue;
                        if (eff.State.ToString().Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                        string tName = eff.Type?.Name ?? eff.GetType().Name;
                        if (tName.IndexOf("Existence", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (!string.IsNullOrEmpty(FilterEffectType) && !string.Equals(tName, FilterEffectType, StringComparison.Ordinal))
                            continue;
                        string label = tName switch
                        {
                            _ when tName.IndexOf("HeavyBleeding", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("HeavyBleeding"),
                            _ when tName.IndexOf("LightBleeding", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("LightBleeding"),
                            _ when tName.IndexOf("Fracture", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("BrokenBone"),
                            _ when tName.IndexOf("SevereMusclePain", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("SevereMusclePain"),
                            _ when tName.IndexOf("MildMusclePain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   tName.IndexOf("MusclePain", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("MildMusclePain"),
                            _ when tName.IndexOf("PainKiller", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("Painkiller"),
                            _ when tName.IndexOf("Pain", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("Pain"),
                            _ when tName.IndexOf("Tremor", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("Tremor"),
                            _ when tName.IndexOf("TunnelVision", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("tunnelvision"),
                            _ when tName.IndexOf("Contusion", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("Contusion"),
                            _ when tName.IndexOf("Wound", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("Wound"),
                            _ when tName.IndexOf("Intoxication", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("Intoxication"),
                            _ when tName.IndexOf("Stimulator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   tName.IndexOf("Buff", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.T("Бафф стимулятора", "Stimulator buff"),
                            _ when tName.IndexOf("Regen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   tName.IndexOf("HealthGain", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("HealthRate"),
                            _ when tName.IndexOf("Dehydration", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("Dehydration"),
                            _ when tName.IndexOf("Exhaustion", StringComparison.OrdinalIgnoreCase) >= 0 => Loc.Eft("Exhaustion"),
                            _ => tName
                        };
                        bool isBuff = tName.IndexOf("PainKiller", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      tName.IndexOf("Stimulator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      tName.IndexOf("Buff", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      tName.IndexOf("Regen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      tName.IndexOf("HealthGain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      tName.IndexOf("Antidote", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      tName.IndexOf("Berserk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      tName.IndexOf("MedEffect", StringComparison.OrdinalIgnoreCase) >= 0;
                        float tl = eff.TimeLeft;
                        string timeStr = (tl > 0f && tl < 86400f)
                            ? $" ({TimeSpan.FromSeconds(tl):mm\\:ss})"
                            : "";
                        string colHex = isBuff ? "#F5D12E" : "#F05050";
                        lines.Add($"<color={colHex}>• {label}{timeStr}</color>");
                    }
                }
                catch { }

                if (lines.Count == 0)
                {
                    if (_tipGo != null) { UnityEngine.Object.Destroy(_tipGo); _tipGo = null; _tipTxt = null; }
                    return;
                }

                string text = string.Join("\n", lines);
                if (_tipGo == null)
                {
                    _tipGo = CreatePanel("HpHoverTip", transform.root, new Vector2(0f, 1f), new Vector2(0f, 1f),
                        new Color(0.045f, 0.05f, 0.06f, 0.98f), BorderOlive);
                    var tipCanvas = _tipGo.AddComponent<Canvas>();
                    tipCanvas.overrideSorting = true;
                    tipCanvas.sortingOrder = 32755;
                    var rt = _tipGo.GetComponent<RectTransform>();
                    rt.pivot = new Vector2(0f, 1f);
                    _tipGo.GetComponent<Image>().raycastTarget = false;
                    _tipTxt = CreateText(_tipGo.transform, Font, text, 12f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, TextBeige);
                    var trt = _tipTxt.GetComponent<RectTransform>();
                    trt.offsetMin = new Vector2(7f, 5f);
                    trt.offsetMax = new Vector2(-7f, -5f);
                    _tipTxt.enableWordWrapping = true;
                    _tipTxt.raycastTarget = false;
                    var pref = _tipTxt.GetPreferredValues(text, 260f, 0f);
                    rt.sizeDelta = new Vector2(Mathf.Clamp(Mathf.Ceil(pref.x) + 14f, 60f, 274f), Mathf.Ceil(pref.y) + 10f);
                    _tipGo.transform.SetAsLastSibling();
                    PositionTooltip(Input.mousePosition);
                }
                else if (_tipTxt != null)
                {
                    _tipTxt.text = text;
                    var pref = _tipTxt.GetPreferredValues(text, 260f, 0f);
                    _tipGo.GetComponent<RectTransform>().sizeDelta = new Vector2(
                        Mathf.Clamp(Mathf.Ceil(pref.x) + 14f, 60f, 274f), Mathf.Ceil(pref.y) + 10f);
                    _tipGo.transform.SetAsLastSibling();
                    PositionTooltip(Input.mousePosition);
                }
            }
        }


        public static void BuildHealthEffectsStrip(Transform? host, TMP_FontAsset? font, EFT.HealthSystem.IHealthController? hc)
        {
            if (host == null) return;
            for (int i = host.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(host.GetChild(i).gameObject);
            if (hc == null) return;

            var items = new List<(string Code, string NameRu, Color Color, bool IsBuff)>();
            var seen = new HashSet<string>();
            foreach (EBodyPart p in Enum.GetValues(typeof(EBodyPart)))
            {
                foreach (var eff in GetBodyPartEffectsSummary(hc, p))
                {
                    if (seen.Add(eff.NameRu)) items.Add((eff.Code, eff.NameRu, eff.Color, eff.IsBuff));
                }
            }
            try
            {
                var buffs = hc.ActiveBuffsNames();
                if (buffs != null)
                {
                    foreach (var b in buffs)
                    {
                        if (string.IsNullOrWhiteSpace(b)) continue;
                        string loc = b.Localized();
                        if (seen.Add(loc))
                            items.Add(("БФ", loc, new Color(0.32f, 0.80f, 0.95f, 1f), true));
                    }
                }
            }
            catch { }

            if (items.Count == 0)
            {
                CreateText(host, font, "Эффекты: нет активных баффов и дебаффов", 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, TextDim);
                return;
            }

            foreach (var (code, nameRu, col, _) in items.Take(6))
            {
                var pill = CreatePanel($"Strip_{code}", host, Vector2.zero, Vector2.one,
                    new Color(col.r * 0.22f, col.g * 0.22f, col.b * 0.22f, 0.95f), col);
                pill.GetComponent<Image>().raycastTarget = false;
                var ple = pill.AddComponent<LayoutElement>();
                ple.preferredHeight = 20f;
                ple.preferredWidth = Mathf.Clamp(nameRu.Length * 6.5f + 16f, 64f, 165f);
                CreateText(pill.transform, font, $"{code}: {nameRu}", 12f,
                    new Vector2(0.04f, 0f), new Vector2(0.96f, 1f),
                    TextAlignmentOptions.Center, col);
            }
        }


        public static string? GetBoundKeyLabel(InventoryController? invController, Item? item)
        {
            var bound = invController?.Inventory?.FastAccess?.BoundItems;
            if (bound == null || item == null) return null;
            foreach (var kv in bound)
            {
                if (kv.Value?.Id != item.Id) continue;
                return kv.Key switch
                {
                    EBoundItem.Item4 => CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item4, "4"),
                    EBoundItem.Item5 => CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item5, "5"),
                    EBoundItem.Item6 => CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item6, "6"),
                    EBoundItem.Item7 => CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item7, "7"),
                    EBoundItem.Item8 => CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item8, "8"),
                    EBoundItem.Item9 => CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item9, "9"),
                    EBoundItem.Item10 => CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item10, "0"),
                    _ => null
                };
            }
            return null;
        }

        public static void AttachQuickSlotBadge(Transform tile, TMP_FontAsset? font, InventoryController? invController, Item? item)
        {
            if (tile == null || item == null) return;
            var bindLbl = GetBoundKeyLabel(invController, item);
            if (string.IsNullOrEmpty(bindLbl)) return;

            var qBadge = CreatePanel("QuickBindBadge", tile,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Color(0.08f, 0.10f, 0.12f, 0.92f), TextGold);
            var rt = qBadge.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(2f, -2f);
            qBadge.GetComponent<Image>().raycastTarget = false;
            var qTxt = CreateText(qBadge.transform, font, bindLbl, 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, TextGold);
            ApplyItemTextShadow(qTxt, font);
            qTxt.raycastTarget = false;
            rt.sizeDelta = new Vector2(Mathf.Max(15f, qTxt.preferredWidth + 6f), 14f);
        }

        private static Sprite? _firCheckSprite;

        private static Sprite GetFirCheckSprite()
        {
            if (_firCheckSprite != null) return _firCheckSprite;
            const int sz = 16;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[sz * sz];
            void Plot(int x, int y)
            {
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx >= 1 && nx < sz - 1 && ny >= 1 && ny < sz - 1 && Math.Abs(dx) + Math.Abs(dy) <= 1)
                            px[ny * sz + nx] = new Color32(255, 255, 255, 255);
                    }
            }
            // Draw crisp checkmark: (3,8)->(6,4)->(13,12)
            for (int t = 0; t <= 12; t++)
            {
                float f = t / 12f;
                Plot(Mathf.RoundToInt(Mathf.Lerp(3f, 6f, f)), Mathf.RoundToInt(Mathf.Lerp(8f, 4f, f)));
            }
            for (int t = 0; t <= 20; t++)
            {
                float f = t / 20f;
                Plot(Mathf.RoundToInt(Mathf.Lerp(6f, 13f, f)), Mathf.RoundToInt(Mathf.Lerp(4f, 12f, f)));
            }
            tex.SetPixels32(px);
            tex.Apply();
            _firCheckSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _firCheckSprite;
        }

        private sealed class QuestItemReq
        {
            public string QuestName = "";
            public string TaskName = "";
            public int Remaining;
            public int Total;
            public bool IsCurrent;
        }

        private static float _questReqCacheTime = -10f;
        private static EFT.Quests.QuestController? _questReqCacheCtrl;
        private static bool _questReqCacheIsRu;
        private static readonly Dictionary<string, List<QuestItemReq>> _questReqCache = new(StringComparer.OrdinalIgnoreCase);

        public static bool IsItemNeededForQuest(Item? item) =>
            item != null && item.SpawnedInSession && GetQuestRequirementsForTemplate(item.StringTemplateId) != null;

        private static List<QuestItemReq>? GetQuestRequirementsForTemplate(string? templateId)
        {
            if (string.IsNullOrEmpty(templateId)) return null;
            var qc = CustomDragState.QuestController;
            if (qc?.Quests == null) return null;

            if (!ReferenceEquals(qc, _questReqCacheCtrl) || _questReqCacheIsRu != Loc.IsRu || Time.unscaledTime - _questReqCacheTime > 0.5f)
            {
                _questReqCacheCtrl = qc;
                _questReqCacheIsRu = Loc.IsRu;
                _questReqCacheTime = Time.unscaledTime;
                _questReqCache.Clear();

                // Build set of permanently failed quest IDs so locked quests depending on them are excluded
                var failedQuestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var fq in qc.Quests)
                {
                    if (fq != null && (fq.QuestStatus == EQuestStatus.Fail || fq.QuestStatus == EQuestStatus.MarkedAsFailed))
                        failedQuestIds.Add(fq.Id);
                }

                foreach (var q in qc.Quests)
                {
                    if (q == null) continue;
                    var st = q.QuestStatus;
                    if (st != EQuestStatus.Started &&
                        st != EQuestStatus.AvailableForFinish &&
                        st != EQuestStatus.AvailableForStart &&
                        st != EQuestStatus.Locked &&
                        st != EQuestStatus.AvailableAfter)
                        continue;

                    // Skip locked quests whose prerequisite quest is permanently failed (e.g. mutually exclusive quest branches)
                    if (st == EQuestStatus.Locked && q.Conditions != null &&
                        q.Conditions.TryGetValue(EQuestStatus.AvailableForStart, out var startConds) && startConds != null)
                    {
                        bool blockedByFailed = false;
                        foreach (var sc in startConds.OfType<EFT.Quests.ConditionQuest>())
                        {
                            if (!string.IsNullOrEmpty(sc.target) && failedQuestIds.Contains(sc.target) &&
                                sc.statuses != null && sc.statuses.Contains(EQuestStatus.Success))
                            {
                                blockedByFailed = true;
                                break;
                            }
                        }
                        if (blockedByFailed) continue;
                    }

                    if (q.Conditions == null || !q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var conds) || conds == null)
                        continue;

                    bool isCurrent = st == EQuestStatus.Started || st == EQuestStatus.AvailableForFinish;
                    string qName = Loc.QuestName(q);
                    if (string.IsNullOrEmpty(qName))
                        qName = q.Template?.Name ?? q.Id;

                    var addedTplForQuest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    void TryAddCondition(string[]? targets, float val, EFT.Quests.Condition cond)
                    {
                        if (targets == null || targets.Length == 0) return;
                        int total = Math.Max(1, Mathf.CeilToInt(val));
                        double cur = isCurrent && q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) && chk != null
                            ? chk.CurrentValue
                            : 0;
                        int remaining = Math.Max(0, total - (int)Math.Floor(cur));
                        if (remaining <= 0) return;

                        string taskDesc = Loc.ConditionText(cond);
                        if (string.IsNullOrEmpty(taskDesc) || taskDesc == cond.id.ToString())
                            taskDesc = cond is EFT.Quests.ConditionHandoverItem ? Loc.T("Передать", "Hand over") : Loc.T("Найти в рейде", "Find in raid");

                        foreach (var tpl in targets)
                        {
                            if (string.IsNullOrEmpty(tpl) || !addedTplForQuest.Add(tpl)) continue;
                            if (!_questReqCache.TryGetValue(tpl, out var list))
                            {
                                list = new List<QuestItemReq>();
                                _questReqCache[tpl] = list;
                            }
                            list.Add(new QuestItemReq
                            {
                                QuestName = qName,
                                TaskName = taskDesc,
                                Remaining = remaining,
                                Total = total,
                                IsCurrent = isCurrent
                            });
                        }
                    }

                    foreach (var ho in conds.OfType<EFT.Quests.ConditionHandoverItem>())
                        TryAddCondition(ho.target, ho.value, ho);

                    foreach (var fi in conds.OfType<EFT.Quests.ConditionFindItem>())
                        TryAddCondition(fi.target, fi.value, fi);
                }
            }

            return _questReqCache.TryGetValue(templateId!, out var res) && res.Count > 0 ? res : null;
        }

        private static string BuildFirQuestTooltip(string? templateId)
        {
            var reqs = GetQuestRequirementsForTemplate(templateId);
            if (reqs == null || reqs.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            sb.Append($"<color=#EB3A3A>{Loc.T("НУЖЕН ДЛЯ КВЕСТОВ:", "NEEDED FOR QUESTS:")}</color>");
            foreach (var r in reqs.OrderByDescending(x => x.IsCurrent).ThenBy(x => x.QuestName))
            {
                string statusTag = r.IsCurrent ? "" : $" <color=#9A9A9E>{Loc.T("(будет)", "(upcoming)")}</color>";
                string qtyStr = r.Remaining < r.Total
                    ? Loc.T($"осталось {r.Remaining} из {r.Total} шт.", $"{r.Remaining}/{r.Total} left")
                    : Loc.T($"{r.Total} шт.", $"{r.Total} pcs");
                sb.Append($"\n• <color=#ECE6D8>{r.QuestName}</color>{statusTag}");
                sb.Append($"\n   <color=#9FA4AD>↳ {r.TaskName}</color> — <color=#E8C560>{qtyStr}</color>");
            }
            return sb.ToString();
        }

        private sealed class FirQuestHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
        {
            public Item? Item;
            public TMP_FontAsset? Font;
            public string TooltipBody = "";

            public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
            {
                string body = Item != null ? BuildFirQuestTooltip(Item.StringTemplateId) : TooltipBody;
                if (string.IsNullOrEmpty(body)) return;
                if (CustomDragState.DraggedItem != null || CustomDragState.DraggedTraderItem != null || CustomDragState.DraggedBuildWeapon != null) return;
                var root = transform.root;
                ShowRichTextTooltip(root, Font, body, 12f, 440f);
            }

            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
            {
                HideTooltip();
                if (Item != null &&
                    CustomDragState.DraggedItem == null && CustomDragState.DraggedTraderItem == null &&
                    transform.parent is RectTransform parentRt &&
                    RectTransformUtility.RectangleContainsScreenPoint(parentRt, eventData.position, eventData.pressEventCamera))
                {
                    CustomDragState.HoveredItem = Item;
                    ShowTooltip(transform.root, Font, Item, eventData.position);
                }
            }
        }

        private static Sprite? _pinBadgeSprite;
        private static Sprite? _lockBadgeSprite;

        private static Sprite GetPinBadgeSprite()
        {
            if (_pinBadgeSprite != null) return _pinBadgeSprite;
            const int sz = 16;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[sz * sz];
            var col = new Color32(235, 238, 245, 255);
            void SetPx(int x, int y) { if (x >= 0 && x < sz && y >= 0 && y < sz) px[y * sz + x] = col; }
            // Pin head + stem (top-right tilted pin)
            for (int y = 9; y <= 13; y++) for (int x = 6; x <= 11; x++) SetPx(x, y);
            for (int x = 4; x <= 12; x++) { SetPx(x, 8); SetPx(x, 9); }
            for (int t = 0; t <= 6; t++) { SetPx(8 - t / 2, 7 - t); SetPx(8 - t / 2 + 1, 7 - t); }
            tex.SetPixels32(px);
            tex.Apply();
            _pinBadgeSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _pinBadgeSprite;
        }

        private static Sprite GetLockBadgeSprite()
        {
            if (_lockBadgeSprite != null) return _lockBadgeSprite;
            const int sz = 16;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[sz * sz];
            var col = new Color32(242, 130, 58, 255);
            void SetPx(int x, int y) { if (x >= 0 && x < sz && y >= 0 && y < sz) px[y * sz + x] = col; }
            // Padlock body + shackle
            for (int y = 2; y <= 8; y++) for (int x = 3; x <= 12; x++) SetPx(x, y);
            for (int y = 9; y <= 13; y++) { SetPx(5, y); SetPx(6, y); SetPx(9, y); SetPx(10, y); }
            for (int x = 5; x <= 10; x++) { SetPx(x, 13); SetPx(x, 14); }
            tex.SetPixels32(px);
            tex.Apply();
            _lockBadgeSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _lockBadgeSprite;
        }

        public static void AttachPinLockBadge(Transform tile, Item? item)
        {
            if (tile == null || item == null || item.PinLockState == EItemPinLockState.Free) return;
            bool isLocked = item.PinLockState == EItemPinLockState.Locked;

            var bgGo = new GameObject("PinLockBadge", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(tile, false);
            var rt = bgGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-2f, -2f);
            rt.sizeDelta = new Vector2(15f, 15f);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = isLocked ? new Color(0.22f, 0.08f, 0.06f, 0.88f) : new Color(0.08f, 0.14f, 0.22f, 0.85f);
            bgImg.raycastTarget = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(bgGo.transform, false);
            var irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.1f, 0.1f);
            irt.anchorMax = new Vector2(0.9f, 0.9f);
            irt.offsetMin = Vector2.zero;
            irt.offsetMax = Vector2.zero;
            var img = iconGo.GetComponent<Image>();
            img.sprite = isLocked ? GetLockBadgeSprite() : GetPinBadgeSprite();
            img.preserveAspect = true;
            img.raycastTarget = false;
        }

        public static void AttachFirBadge(Transform tile, Item? item, TMP_FontAsset? font)
        {
            if (tile == null || item == null || !item.SpawnedInSession) return;
            var reqs = GetQuestRequirementsForTemplate(item.StringTemplateId);
            bool isQuestNeed = reqs != null && reqs.Count > 0;

            var iconGo = new GameObject("FirBadge", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(tile, false);
            var rt = iconGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.03f, 0.03f);
            rt.anchorMax = new Vector2(0.03f, 0.03f);
            rt.pivot = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(14f, 14f);
            var img = iconGo.GetComponent<Image>();
            img.sprite = GetFirCheckSprite();
            img.preserveAspect = true;
            img.color = isQuestNeed ? new Color32(235, 58, 58, 255) : new Color32(245, 208, 72, 255);
            img.raycastTarget = isQuestNeed;

            if (isQuestNeed && reqs != null)
            {
                var hover = iconGo.AddComponent<FirQuestHover>();
                hover.Item = item;
                hover.Font = font;
            }
        }

        public static void AttachHasItemsInsideBadge(Transform tile, Item? item, TMP_FontAsset? font)
        {
            if (tile == null || !(item is CompoundItem ci) || ci.Grids == null || ci.Grids.Length == 0) return;
            bool hasInside = false;
            foreach (var g in ci.Grids)
            {
                if (g != null && g.Items.Any())
                {
                    hasInside = true;
                    break;
                }
            }
            if (!hasInside) return;

            var lbl = CreateText(tile, font, Loc.T("Внутри предметы", "Contains items"), 12f,
                new Vector2(0.05f, 0.50f), new Vector2(0.95f, 0.72f),
                TextAlignmentOptions.TopRight, new Color(0.90f, 0.74f, 0.28f, 1f));
            ApplyItemTextShadow(lbl, font);
            lbl.enableWordWrapping = false;
            lbl.overflowMode = TextOverflowModes.Ellipsis;
        }

        private static void AppendMagazineAmmoLines(ref string body, Magazine mag, int maxTakeCount, string header)
        {
            if (mag == null || maxTakeCount <= 0 || mag.Count <= 0 || mag.Cartridges?.Items == null) return;
            var runs = new List<(string Name, int Count, int Damage, int Pen)>();
            int remaining = maxTakeCount;
            foreach (var round in mag.Cartridges.Items.Reverse())
            {
                if (round == null || round.StackObjectsCount <= 0) continue;
                int take = Math.Min(remaining, round.StackObjectsCount);
                if (take <= 0) break;
                string rName = Loc.ItemShortName(round);
                int dmg = round is Ammo ra ? ra.Damage : 0;
                int pen = round is Ammo rp ? rp.PenetrationPower : 0;
                if (runs.Count > 0 && runs[runs.Count - 1].Name == rName)
                {
                    var prev = runs[runs.Count - 1];
                    runs[runs.Count - 1] = (rName, prev.Count + take, prev.Damage, prev.Pen);
                }
                else
                {
                    runs.Add((rName, take, dmg, pen));
                }
                remaining -= take;
                if (remaining <= 0) break;
            }
            if (runs.Count == 0) return;

            body += $"\n<color=#E0C060>{header}</color>";
            foreach (var (rName, rCnt, dmg, pen) in runs.Take(12))
            {
                string stats = (dmg > 0 || pen > 0)
                    ? $"  <color=#E0C060>{dmg}</color>/<color=#7CC850>{pen}</color>"
                    : "";
                body += $"\n  <color=#D8D4C8>{rName} x{rCnt}</color>{stats}";
            }
            if (runs.Count > 12)
                body += $"\n  <color=#909090>+{runs.Count - 12}...</color>";
        }

        private static bool IsValidRepairBuff(BuffComponent? b) =>
            b != null &&
            Enum.IsDefined(typeof(EFT.ERepairBuffType), b.BuffType) &&
            b.Value > 0.0001 &&
            b.ThresholdDurability >= 0;

        public static List<string> GetRepairBuffLines(Item? item)
        {
            var res = new List<string>();
            if (item == null) return res;

            var seen = new HashSet<BuffComponent>();
            var direct = item.GetItemComponent<BuffComponent>();
            if (IsValidRepairBuff(direct)) seen.Add(direct!);
            if (item is CompoundItem ci)
            {
                foreach (var b in ci.GetItemComponentsInChildren<BuffComponent>())
                    if (IsValidRepairBuff(b)) seen.Add(b);
            }

            foreach (var b in seen)
                res.Add(FormatRepairBuffLine(b));
            return res;
        }

        public static string FormatRepairBuffLine(BuffComponent b)
        {
            double rawVal = b.Value;
            double pct = Math.Abs(rawVal) <= 1.0 ? Math.Abs(rawVal) * 100.0 : Math.Abs(rawVal);
            bool isRare = b.Rarity == EFT.EBuffRarity.Rare;
            string col = isRare ? "#50D8FF" : "#50E8A0";
            string prefix = isRare ? Loc.T("★ Редкое улучшение", "★ Rare enhancement") : Loc.T("✦ Улучшение", "✦ Enhancement");

            string effect = b.BuffType switch
            {
                EFT.ERepairBuffType.WeaponSpread => Loc.T($"Разброс -{pct:0.#}%", $"Spread -{pct:0.#}%"),
                EFT.ERepairBuffType.DamageReduction => Loc.T($"Снижение урона +{pct:0.#}%", $"Damage reduction +{pct:0.#}%"),
                EFT.ERepairBuffType.MalfunctionProtections => Loc.T($"Защита от клинов +{pct:0.#}%", $"Malfunction protection +{pct:0.#}%"),
                EFT.ERepairBuffType.WeaponDamage => Loc.T($"Урон +{pct:0.#}%", $"Damage +{pct:0.#}%"),
                EFT.ERepairBuffType.ArmorEfficiency => Loc.T($"Эффективность брони +{pct:0.#}%", $"Armor efficiency +{pct:0.#}%"),
                EFT.ERepairBuffType.DurabilityImprovement => Loc.T($"Снижение износа +{pct:0.#}%", $"Wear reduction +{pct:0.#}%"),
                _ => $"{b.BuffType} +{pct:0.#}%"
            };

            string activeNote = b.IsActive
                ? ""
                : $" <color=#909090>({Loc.T($"неактивно < {b.ThresholdDurability:0.#}", $"inactive < {b.ThresholdDurability:0.#}")})</color>";

            return $"<color={col}>{prefix}: {effect}</color>{activeNote}";
        }

        public static bool TryGetEffectiveDurability(Item? item, out float cur, out float max)
        {
            cur = 0f;
            max = 0f;
            if (item == null) return false;
            var direct = item.GetItemComponent<EFT.InventoryLogic.RepairableComponent>();
            if (item is EFT.InventoryLogic.CompoundItem ci)
            {
                float sumCur = 0f;
                float sumMax = 0f;
                foreach (var r in ci.GetItemComponentsInChildren<EFT.InventoryLogic.RepairableComponent>())
                {
                    if (r == null || r.MaxDurability <= 0f) continue;
                    sumCur += r.Durability;
                    sumMax += r.MaxDurability;
                }
                if (sumMax > 0f)
                {
                    cur = sumCur;
                    max = sumMax;
                    return true;
                }
            }
            if (direct != null && direct.MaxDurability > 0f)
            {
                cur = direct.Durability;
                max = direct.MaxDurability;
                return true;
            }
            return false;
        }

        public static string? FormatEquippedDurability(Item? item)
        {
            if (item == null) return null;
            var rep = item.GetItemComponent<RepairableComponent>();
            if (rep != null && rep.MaxDurability > 0f)
                return $"{rep.Durability:0}/{rep.MaxDurability:0}";
            var med = item.GetItemComponent<MedKitComponent>();
            if (med != null && med.MaxHpResource > 0)
                return $"{med.HpResource:0}/{med.MaxHpResource:0}";
            if (item is CompoundItem ci && ci.Slots != null)
            {
                float cur = 0f;
                float max = 0f;
                foreach (var sl in ci.Slots)
                {
                    var sub = sl?.ContainedItem;
                    if (sub == null) continue;
                    var subRep = sub.GetItemComponent<RepairableComponent>();
                    if (subRep != null && subRep.MaxDurability > 0f)
                    {
                        cur += subRep.Durability;
                        max += subRep.MaxDurability;
                    }
                }
                if (max > 0f) return $"{cur:0}/{max:0}";
            }
            return null;
        }

        public static (string? DurabilityText, string AmmoText) GetWeaponCornerTexts(InventoryController? invCtrl, Weapon wep)
        {
            string? durText = TryGetEffectiveDurability(wep, out float dc, out float dm) ? $"{dc:0}/{dm:0}" : null;
            var mag = wep.GetCurrentMagazine();
            string ammoText = mag != null
                ? FormatMagazineCountText(invCtrl, mag)
                : (wep.ChamberAmmoCount > 0 ? $"+{wep.ChamberAmmoCount}" : "0");
            return (durText, ammoText);
        }

        public static void AttachWeaponDurabilityAndAmmo(Transform parent, TMP_FontAsset? font, InventoryController? invCtrl, Weapon wep,
            float fontSize = 12f, bool shiftUpForBottomLine = false)
        {
            if (parent == null || wep == null) return;
            var (durText, ammoText) = GetWeaponCornerTexts(invCtrl, wep);
            float yMin = shiftUpForBottomLine ? 0.24f : 0.03f;
            float yMax = shiftUpForBottomLine ? 0.44f : 0.30f;

            if (!string.IsNullOrEmpty(durText))
            {
                var dTmp = CreateText(parent, font, durText, fontSize,
                    new Vector2(0.05f, yMin), new Vector2(0.58f, yMax),
                    TextAlignmentOptions.BottomLeft, TextGold);
                dTmp.enableWordWrapping = false;
                ApplyItemTextShadow(dTmp, font);
                if (wep.SpawnedInSession)
                    dTmp.rectTransform.offsetMin = new Vector2(16f, 0f);
            }

            if (!string.IsNullOrEmpty(ammoText))
            {
                var aTmp = CreateText(parent, font, ammoText, fontSize,
                    new Vector2(0.45f, yMin), new Vector2(0.95f, yMax),
                    TextAlignmentOptions.BottomRight, TextGold);
                aTmp.enableWordWrapping = false;
                ApplyItemTextShadow(aTmp, font);
            }
        }


        public static (string Text, Color Color)? GetItemBottomRightBadge(InventoryController? invCtrl, Item? item)
        {
            if (item == null) return null;
            if (item is Magazine mg)
                return (FormatMagazineCountText(invCtrl, mg), TextGold);
            if (item is AmmoBox ab)
                return ($"{ab.Count}/{ab.MaxCount}", TextGold);
            var med = item.GetItemComponent<MedKitComponent>();
            if (med != null && med.MaxHpResource > 1f)
                return ($"{med.HpResource:0}/{med.MaxHpResource:0}", new Color(0.92f, 0.42f, 0.40f, 1f));
            var fd = item.GetItemComponent<FoodDrinkComponent>();
            if (fd != null && fd.MaxResource > 1f)
                return ($"{fd.HpPercent:0}/{fd.MaxResource:0}", new Color(0.55f, 0.85f, 0.92f, 1f));
            var res = item.GetItemComponent<ResourceComponent>();
            if (res != null && res.MaxResource > 1f)
                return ($"{res.Value:0}/{res.MaxResource:0}", new Color(0.88f, 0.78f, 0.42f, 1f));
            var rk = item.GetItemComponent<RepairKitComponent>();
            if (rk != null)
            {
                float maxRk = (item.Template as RepairKitTemplate)?.MaxRepairResource ?? 0f;
                string rkTxt = maxRk > 0f ? $"{rk.Resource:0}/{maxRk:0}" : $"{rk.Resource:0}";
                return (rkTxt, new Color(0.88f, 0.78f, 0.42f, 1f));
            }
            var keyComp = item.GetItemComponent<KeyComponent>();
            if (keyComp?.Template != null && keyComp.Template.MaximumNumberOfUsage > 0)
            {
                int remUses = Math.Max(0, keyComp.Template.MaximumNumberOfUsage - keyComp.NumberOfUsages);
                return ($"{remUses}/{keyComp.Template.MaximumNumberOfUsage}", TextGold);
            }
            if (item.StackObjectsCount > 1 && item.StackMaxSize > 1)
                return (item.StackObjectsCount.ToString(), new Color(0.72f, 0.85f, 0.55f, 1f));
            if (TryGetEffectiveDurability(item, out float dc, out float dm))
                return ($"{dc:0}/{dm:0}", TextGold);
            return null;
        }

        public static bool IsOpenableContainer(Item? item)
        {
            if (item is not CompoundItem comp) return false;
            if (comp.Grids != null && comp.Grids.Length > 0) return true;
            if (comp.GetItemComponent<ArmorHolderComponent>() != null && comp.Slots != null && comp.Slots.Length > 0) return true;
            return false;
        }

        public static void UseRaidItem(Item? item, Transform? canvasRoot, TMP_FontAsset? font)
        {
            if (item == null) return;
            InRaidMagLoader.NotifyInventoryAction();
            var mp = CustomDragState.IsActuallyInRaid
                ? Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer
                : null;
            var fd = item.GetItemComponent<FoodDrinkComponent>();
            if (item is FoodDrink foodItem && fd != null)
            {
                int maxAmt = Mathf.Max(1, Mathf.FloorToInt(fd.HpPercent));
                float maxRes = fd.MaxResource > 0f ? fd.MaxResource : maxAmt;
                if (maxAmt <= 1)
                {
                    float frac = Mathf.Clamp01(fd.HpPercent / maxRes);
                    if (mp != null)
                        try { mp.SetInHands(foodItem, frac, 0, null); } catch { }
                    else
                    {
                        try { CustomDragState.HealthController?.ApplyItem(item, EBodyPart.Common, frac); } catch { }
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                    return;
                }
                if (canvasRoot == null)
                {
                    float frac = Mathf.Clamp01(fd.HpPercent / maxRes);
                    if (mp != null)
                        try { mp.SetInHands(foodItem, frac, 0, null); } catch { }
                    return;
                }
                CustomTradersView.OpenQuantityPopup(canvasRoot, font, foodItem, maxAmt, 0, "", chosen =>
                {
                    float frac = Mathf.Clamp01((float)chosen / maxRes);
                    if (mp != null)
                        try { mp.SetInHands(foodItem, frac, 0, null); } catch { }
                    else
                    {
                        try { CustomDragState.HealthController?.ApplyItem(item, EBodyPart.Common, frac); } catch { }
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                }, isConsume: true);
                return;
            }
            try { EFT.UI.ItemUiContext.Instance?.UseItem(item); }
            catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"[FastMenu] UseItem error: {ex.Message}"); }
        }

        public static void AttachArmorClassBadge(Transform tile, Item? item, TMP_FontAsset? font, float fontSize = 12f)
        {
            int armorCls = GetEffectiveArmorClass(item);
            if (armorCls <= 0 || tile == null) return;
            var bg = CreatePanel("ArmorClassBadge", tile,
                new Vector2(0.04f, 0.96f), new Vector2(0.04f, 0.96f),
                new Color(0.05f, 0.06f, 0.08f, 0.85f), new Color(0.32f, 0.62f, 0.78f, 0.85f));
            var rt = bg.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(0f, -13f);
            rt.sizeDelta = new Vector2(16f, 15f);
            bg.GetComponent<Image>().raycastTarget = false;
            var txt = CreateText(bg.transform, font, armorCls.ToString(), fontSize,
                Vector2.zero, Vector2.one,
                TextAlignmentOptions.Center, new Color(0.45f, 0.85f, 1f, 1f));
            ApplyItemTextShadow(txt, font);
            txt.fontStyle = FontStyles.Bold;
            txt.raycastTarget = false;
        }

        public static float RigGridGapPx = 3f;
        public static int RigGridLayoutMode = 0; // 0 = Авто, 1 = Единый (Оригинал), 2 = Квадрат (Мод)

        public static string GetRigGridLayoutModeName() => RigGridLayoutMode switch
        {
            1 => "Оригинал (Единый)",
            2 => "Мод (Квадрат)",
            _ => "Авто (Оригинал=Единый / Мод=Квадрат)"
        };

        public static void CycleRigGridLayoutMode() => RigGridLayoutMode = (RigGridLayoutMode + 1) % 3;

        public static void AttachCrispRectBorder(Transform parent, Color color, float thickness = 1f)
        {
            void Edge(string name, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(parent, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = aMin;
                rt.anchorMax = aMax;
                rt.offsetMin = oMin;
                rt.offsetMax = oMax;
                var im = go.GetComponent<Image>();
                im.color = color;
                im.raycastTarget = false;
            }
            Edge("BTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero);
            Edge("BBottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness));
            Edge("BLeft", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f));
            Edge("BRight", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-thickness, 0f), Vector2.zero);
        }

        private static readonly Dictionary<string, List<(int Index, float CellX, float CellY)>> _origGridLayoutCache = new();

        public static List<(EFT.InventoryLogic.Grid Grid, float X, float Y, float W, float H)> PackContainerGrids(
            EFT.InventoryLogic.CompoundItem? container, float cellSize, float maxAllowedWidth, float gap, out float totalW, out float totalH)
        {
            totalW = 0f;
            totalH = 0f;
            if (container?.Grids == null || container.Grids.Length == 0)
                return new List<(EFT.InventoryLogic.Grid, float, float, float, float)>();

            float scaleComp = Screen.height > 0 && Screen.height < 1080 ? (1080f / Screen.height) : 1f;
            float effectiveGap = Mathf.Max(0f, RigGridGapPx) * scaleComp;

            if (RigGridLayoutMode == 2)
                return PackSubGridsSquare(container.Grids, cellSize, maxAllowedWidth, effectiveGap, out totalW, out totalH);

            if (RigGridLayoutMode == 0 && ModItemSourceLookup.TryGetModName(container, out _))
                return PackSubGridsSquare(container.Grids, cellSize, maxAllowedWidth, effectiveGap, out totalW, out totalH);

            string tplId = container.StringTemplateId;
            if (container.Grids.Length > 1 && !string.IsNullOrEmpty(tplId) && !_origGridLayoutCache.ContainsKey(tplId))
            {
                try
                {
                    EFT.UI.DragAndDrop.ContainedGridsView? template = null;
                    if (EFT.UI.ItemUiContext.Instance != null)
                    {
                        var gw = HarmonyLib.Traverse.Create(EFT.UI.ItemUiContext.Instance)
                            .Field("_gridWindowTemplate")
                            .GetValue<EFT.UI.GridWindow>();
                        if (gw != null)
                        {
                            template = HarmonyLib.Traverse.Create(gw)
                                .Field("_containedGridsTemplate")
                                .GetValue<EFT.UI.DragAndDrop.ContainedGridsView>();
                        }
                    }
                    if (template == null)
                        template = _cachedContainedGridsTemplate ??= Resources.FindObjectsOfTypeAll<EFT.UI.DragAndDrop.ContainedGridsView>().FirstOrDefault();

                    var cgv = template != null ? EFT.UI.DragAndDrop.ContainedGridsView.CreateGrids(container, template) : null;
                    if (cgv != null)
                    {
                        var canvasParent = EFT.UI.ItemUiContext.Instance != null ? EFT.UI.ItemUiContext.Instance.transform : null;
                        if (canvasParent != null)
                            cgv.transform.SetParent(canvasParent, false);
                        cgv.gameObject.SetActive(true);
                        Canvas.ForceUpdateCanvases();
                        var cgvRt = cgv.GetComponent<RectTransform>();
                        if (cgvRt != null) UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(cgvRt);

                        var gvs = cgv.GridViews != null && cgv.GridViews.Length > 0
                            ? cgv.GridViews
                            : cgv.GetComponentsInChildren<EFT.UI.DragAndDrop.GridView>(true);
                        if (gvs != null && gvs.Length == container.Grids.Length && gvs.Length > 0)
                        {
                            var rts = new RectTransform[gvs.Length];
                            float minX = float.MaxValue, maxY = float.MinValue;
                            float detectedCell = 0f;
                            for (int i = 0; i < gvs.Length; i++)
                            {
                                rts[i] = gvs[i].GetComponent<RectTransform>();
                                if (rts[i] != null)
                                {
                                    var b = RectTransformUtility.CalculateRelativeRectTransformBounds(cgv.transform, rts[i]);
                                    if (b.min.x < minX) minX = b.min.x;
                                    if (b.max.y > maxY) maxY = b.max.y;
                                    if (container.Grids[i].GridWidth > 0 && b.size.x > 10f)
                                    {
                                        float cW = b.size.x / container.Grids[i].GridWidth;
                                        if (detectedCell <= 0f || cW < detectedCell) detectedCell = cW;
                                    }
                                }
                            }
                            if (detectedCell < 10f) detectedCell = 63f;

                            var cached = new List<(int, float, float)>();
                            for (int i = 0; i < gvs.Length; i++)
                            {
                                if (rts[i] == null) continue;
                                var b = RectTransformUtility.CalculateRelativeRectTransformBounds(cgv.transform, rts[i]);
                                float cx = Mathf.Max(0f, (b.min.x - minX) / detectedCell);
                                float cy = Mathf.Max(0f, (maxY - b.max.y) / detectedCell);
                                cached.Add((i, cx, cy));
                            }
                            if (cached.Count == container.Grids.Length && cached.Any(c => c.Item2 > 0.05f || c.Item3 > 0.05f))
                                _origGridLayoutCache[tplId] = cached;
                            else
                                FastMenuPlugin.Log.LogInfo($"[FastMenu] PackContainerGrids({container.LocalizedShortName()}): cgv bounds zero (gvs={gvs.Length})");
                        }
                        UnityEngine.Object.Destroy(cgv.gameObject);
                    }
                }
                catch (Exception ex)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] PackContainerGrids({container.LocalizedShortName()}): {ex.Message}");
                }
            }

            if (!string.IsNullOrEmpty(tplId) && _origGridLayoutCache.TryGetValue(tplId, out var origLayout) && origLayout.Count == container.Grids.Length)
            {
                var res = new List<(EFT.InventoryLogic.Grid Grid, float X, float Y, float W, float H)>();
                foreach (var entry in origLayout.OrderBy(e => e.CellY).ThenBy(e => e.CellX))
                {
                    var g = container.Grids[entry.Index];
                    if (g == null) continue;
                    float col = Mathf.Abs(entry.CellX - Mathf.Round(entry.CellX)) < 0.25f
                        ? Mathf.Round(entry.CellX)
                        : Mathf.Round(entry.CellX * 2f) * 0.5f;
                    float row = Mathf.Abs(entry.CellY - Mathf.Round(entry.CellY)) < 0.25f
                        ? Mathf.Round(entry.CellY)
                        : Mathf.Round(entry.CellY * 2f) * 0.5f;
                    float x = Mathf.Round(col * (cellSize + effectiveGap));
                    float y = Mathf.Round(row * (cellSize + effectiveGap));
                    float w = Math.Max(1, g.GridWidth) * cellSize;
                    float h = Math.Max(1, g.GridHeight) * cellSize;

                    // Resolve any minor overlap directly in BSG's layout instead of falling back to square packing
                    for (int guard = 0; guard < 12; guard++)
                    {
                        bool hit = false;
                        for (int i = 0; i < res.Count; i++)
                        {
                            var prev = res[i];
                            bool ox = x < prev.X + prev.W - 1f && x + w - 1f > prev.X;
                            bool oy = y < prev.Y + prev.H - 1f && y + h - 1f > prev.Y;
                            if (ox && oy)
                            {
                                float pushRight = prev.X + prev.W + effectiveGap - x;
                                float pushDown = prev.Y + prev.H + effectiveGap - y;
                                if (pushDown <= pushRight)
                                    y = prev.Y + prev.H + effectiveGap;
                                else
                                    x = prev.X + prev.W + effectiveGap;
                                hit = true;
                                break;
                            }
                        }
                        if (!hit) break;
                    }

                    res.Add((g, x, y, w, h));
                    totalW = Math.Max(totalW, x + w);
                    totalH = Math.Max(totalH, y + h);
                }

                if (res.Count > 0) return res;
            }

            return PackSubGridsSquare(container.Grids, cellSize, maxAllowedWidth, effectiveGap, out totalW, out totalH);
        }

        public static List<(EFT.InventoryLogic.Grid Grid, float X, float Y, float W, float H)> PackSubGridsSequentialRows(
            EFT.InventoryLogic.Grid[]? grids, float cellSize, float maxAllowedWidth, float gap, out float totalW, out float totalH)
        {
            var result = new List<(EFT.InventoryLogic.Grid, float, float, float, float)>();
            totalW = 0f;
            totalH = 0f;
            if (grids == null || grids.Length == 0) return result;

            float curX = 0f;
            float curY = 0f;
            float rowH = 0f;
            float effMaxW = Math.Max(cellSize * 2f, maxAllowedWidth);
            var rowList = new List<(List<(EFT.InventoryLogic.Grid Grid, float X, float Y, float W, float H)> Items, float RowW)>();
            var curRow = new List<(EFT.InventoryLogic.Grid, float, float, float, float)>();

            foreach (var g in grids)
            {
                if (g == null) continue;
                float w = Math.Max(1, g.GridWidth) * cellSize;
                float h = Math.Max(1, g.GridHeight) * cellSize;

                if (curX > 0.1f && curX + w > effMaxW + 0.5f)
                {
                    float rw = curX - gap;
                    totalW = Math.Max(totalW, rw);
                    rowList.Add((curRow, rw));
                    curRow = new List<(EFT.InventoryLogic.Grid, float, float, float, float)>();
                    curX = 0f;
                    curY += rowH + gap;
                    rowH = 0f;
                }

                curRow.Add((g, curX, curY, w, h));
                totalH = Math.Max(totalH, curY + h);
                curX += w + gap;
                rowH = Math.Max(rowH, h);
            }
            if (curRow.Count > 0)
            {
                float rw = curX - gap;
                totalW = Math.Max(totalW, rw);
                rowList.Add((curRow, rw));
            }
            foreach (var (itemsInRow, rw) in rowList)
            {
                float offsetX = Mathf.Round((totalW - rw) * 0.5f);
                foreach (var it in itemsInRow)
                    result.Add((it.Grid, it.X + offsetX, it.Y, it.W, it.H));
            }
            return result;
        }

        public static List<(EFT.InventoryLogic.Grid Grid, float X, float Y, float W, float H)> PackSubGridsSquare(
            EFT.InventoryLogic.Grid[]? grids, float cellSize, float maxAllowedWidth, float gap, out float totalW, out float totalH)
        {
            totalW = 0f;
            totalH = 0f;
            if (grids == null || grids.Length == 0)
                return new List<(EFT.InventoryLogic.Grid, float, float, float, float)>();

            var valid = grids.Where(g => g != null).ToList();
            if (valid.Count == 0)
                return new List<(EFT.InventoryLogic.Grid, float, float, float, float)>();

            float step = cellSize + gap;
            int totalCells = valid.Sum(g => Math.Max(1, g.GridWidth) * Math.Max(1, g.GridHeight));
            int maxSingleCols = valid.Max(g => Math.Max(1, g.GridWidth));
            int maxAllowedCols = Math.Max(maxSingleCols, Mathf.FloorToInt((maxAllowedWidth + gap) / step));
            int targetCols = Math.Clamp(Math.Max(maxSingleCols, Mathf.CeilToInt(Mathf.Sqrt(totalCells))), maxSingleCols, maxAllowedCols);
            float targetWidth = Math.Min(maxAllowedWidth, targetCols * cellSize + Math.Max(0, targetCols - 1) * gap);

            // Group same-height grids together (tallest/largest first) so rows pack cleanly with uniform gap & symmetry
            var ordered = valid
                .OrderByDescending(g => Math.Max(1, g.GridHeight))
                .ThenByDescending(g => Math.Max(1, g.GridWidth))
                .ToArray();

            return PackSubGridsSequentialRows(ordered, cellSize, targetWidth, gap, out totalW, out totalH);
        }

        private static GameObject? _sharedItemPreviewGo;
        private static EFT.UI.WeaponModding.WeaponPreview? _sharedItemPreview;
        private static RenderTexture? _sharedItemPreviewRt;
        internal static GameObject? _activeFullscreen3D;

        public static GameObject? OpenFullscreenItem3D(Item item, Transform canvasRoot, TMP_FontAsset? font, string? statsText = null)
        {
            if (item == null || canvasRoot == null) return null;
            if (_activeFullscreen3D != null)
            {
                UnityEngine.Object.Destroy(_activeFullscreen3D);
                _activeFullscreen3D = null;
            }
            var root = canvasRoot.root != null ? canvasRoot.root : canvasRoot;

            var panel = CreateRect($"Fullscreen3D_{item.Id}", root, Vector2.zero, Vector2.one, Color.clear);
            _activeFullscreen3D = panel;
            panel.GetComponent<Image>().raycastTarget = true;

            var closeBtn = CreateButton(panel.transform, font, "ВЫЙТИ ИЗ ОСМОТРА", 13f,
                BtnDanger, Color.white, () => UnityEngine.Object.Destroy(panel));
            var cTxt = closeBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (cTxt != null) cTxt.raycastTarget = false;
            var clrt = closeBtn.GetComponent<RectTransform>();
            clrt.anchorMin = new Vector2(0.5f, 0f);
            clrt.anchorMax = new Vector2(0.5f, 0f);
            clrt.pivot = new Vector2(0.5f, 0f);
            clrt.anchoredPosition = new Vector2(0f, 18f);
            clrt.sizeDelta = new Vector2(220f, 34f);

            var suspendedPreviews = new List<EFT.UI.WeaponModding.WeaponPreview>();

            var rawGo = new GameObject("Fullscreen3DRaw", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(panel.transform, false);
            var rrt = rawGo.GetComponent<RectTransform>();
            rrt.anchorMin = Vector2.zero;
            rrt.anchorMax = Vector2.one;
            rrt.offsetMin = Vector2.zero;
            rrt.offsetMax = Vector2.zero;
            var raw = rawGo.GetComponent<RawImage>();
            raw.color = Color.clear;
            var farf = rawGo.AddComponent<AspectRatioFitter>();
            farf.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            farf.aspectRatio = 16f / 9f;

            int wpLayer = LayerMask.NameToLayer("WeaponPreview");
            try
            {
                var rotParentField = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_rotatorParent");
                if (_sharedItemPreview != null &&
                    (_sharedItemPreview.WeaponPreviewCamera == null ||
                     _sharedItemPreview.Rotator == null ||
                     rotParentField?.GetValue(_sharedItemPreview) is not Transform rpCheck || rpCheck == null))
                {
                    try { _sharedItemPreview.Hide(); } catch { }
                    if (_sharedItemPreviewGo != null) UnityEngine.Object.Destroy(_sharedItemPreviewGo);
                    _sharedItemPreview = null;
                    _sharedItemPreviewGo = null;
                }
                if (_sharedItemPreview == null || _sharedItemPreviewGo == null)
                {
                    _sharedItemPreviewGo = new GameObject("FastMenu_ItemPreview3D");
                    UnityEngine.Object.DontDestroyOnLoad(_sharedItemPreviewGo);
                    _sharedItemPreviewGo.transform.position = new Vector3(5000f, 5000f, 5000f);
                    _sharedItemPreview = _sharedItemPreviewGo.AddComponent<EFT.UI.WeaponModding.WeaponPreview>();

                    var camField = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_cameraTemplate");
                    var camGo = new GameObject("FastMenu_CamTemplate", typeof(Camera));
                    camGo.transform.SetParent(_sharedItemPreviewGo.transform, false);
                    var camTpl = camGo.GetComponent<Camera>();
                    camTpl.clearFlags = CameraClearFlags.SolidColor;
                    camTpl.backgroundColor = new Color(0f, 0f, 0f, 0f);
                    camTpl.allowHDR = true;
                    camTpl.nearClipPlane = 0.03f;
                    camTpl.farClipPlane = 20f;
                    camTpl.fieldOfView = 35f;
                    camGo.SetActive(false);
                    camField?.SetValue(_sharedItemPreview, camTpl);
                    _sharedItemPreview.Init();
                    if (rotParentField?.GetValue(_sharedItemPreview) is Transform rpInit && rpInit != null)
                        UnityEngine.Object.DontDestroyOnLoad(rpInit.gameObject);

                    int initMask = wpLayer >= 0 ? (1 << wpLayer) : (1 << 19);
                    if (_sharedItemPreview.WeaponPreviewCamera != null)
                    {
                        var lCam = _sharedItemPreview.WeaponPreviewCamera;
                        void AddStudioPointLight(string name, Vector3 localPos, float intensity, Color color)
                        {
                            var lGo = new GameObject(name, typeof(Light));
                            lGo.transform.SetParent(lCam.transform, false);
                            lGo.transform.localPosition = localPos;
                            var l = lGo.GetComponent<Light>();
                            l.type = LightType.Point;
                            l.range = 18f;
                            l.intensity = intensity;
                            l.color = color;
                            l.shadows = LightShadows.None;
                            l.cullingMask = initMask;
                        }
                        AddStudioPointLight("FastMenu_KeyLight", new Vector3(1.5f, 1.2f, 0.5f), 2.2f, Color.white);
                        AddStudioPointLight("FastMenu_FillLight", new Vector3(-1.8f, -0.4f, 0.5f), 1.2f, new Color(0.95f, 0.97f, 1f));
                        AddStudioPointLight("FastMenu_RimLight", new Vector3(0f, 1.5f, 3.5f), 1.0f, new Color(1f, 0.98f, 0.94f));
                    }
                }
                else
                {
                    _sharedItemPreviewGo.SetActive(true);
                }

                if (_sharedItemPreviewRt == null || !_sharedItemPreviewRt.IsCreated())
                {
                    if (_sharedItemPreviewRt != null)
                    {
                        _sharedItemPreviewRt.Release();
                        UnityEngine.Object.Destroy(_sharedItemPreviewRt);
                    }
                    int rtW = Math.Clamp(Screen.width * 2, 1920, 2560);
                    int rtH = Math.Clamp(Screen.height * 2, 1080, 1440);
                    _sharedItemPreviewRt = new RenderTexture(rtW, rtH, 24, RenderTextureFormat.ARGB32);
                    _sharedItemPreviewRt.antiAliasing = 4;
                    _sharedItemPreviewRt.filterMode = FilterMode.Bilinear;
                    _sharedItemPreviewRt.Create();
                }

                int startMask = wpLayer >= 0 ? (1 << wpLayer) : (1 << 19);
                if (_sharedItemPreview.WeaponPreviewCamera != null)
                {
                    var pcam = _sharedItemPreview.WeaponPreviewCamera;
                    pcam.gameObject.SetActive(true);
                    pcam.targetTexture = _sharedItemPreviewRt;
                    pcam.aspect = (float)_sharedItemPreviewRt.width / Math.Max(1, _sharedItemPreviewRt.height);
                    pcam.enabled = true;
                    pcam.allowHDR = true;
                    pcam.farClipPlane = 25f;
                    pcam.useOcclusionCulling = false;
                    pcam.clearFlags = CameraClearFlags.SolidColor;
                    pcam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                    pcam.cullingMask = startMask;
                }

                raw.texture = _sharedItemPreviewRt;
                var rotCompPre = rawGo.AddComponent<ItemPreview3DRotator>();
                rotCompPre.WaitForOnFinished = true;

                _sharedItemPreview.SetupItemPreview(item, null, null, res =>
                {
                    var rpDone = _sharedItemPreview != null ? rotParentField?.GetValue(_sharedItemPreview) as Transform : null;
                    var firstRend = rpDone != null ? rpDone.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r != null && r.enabled && r.gameObject.activeInHierarchy) : null;
                    int itemMask = wpLayer >= 0 ? (1 << wpLayer) : (firstRend != null ? (1 << firstRend.gameObject.layer) : (1 << 19));
                    if (_sharedItemPreview != null && _sharedItemPreview.WeaponPreviewCamera != null)
                    {
                        var c2 = _sharedItemPreview.WeaponPreviewCamera;
                        c2.gameObject.SetActive(true);
                        c2.enabled = true;
                        c2.allowHDR = true;
                        c2.targetTexture = _sharedItemPreviewRt;
                        c2.clearFlags = CameraClearFlags.SolidColor;
                        c2.backgroundColor = new Color(0f, 0f, 0f, 0f);
                        c2.cullingMask = itemMask;
                        foreach (var l in c2.GetComponentsInChildren<Light>(true))
                            if (l != null) l.cullingMask = itemMask;
                    }
                    if (rotCompPre != null) rotCompPre.ModelLoaded = true;
                }, true, null, true);

                if (_sharedItemPreview.WeaponPreviewCamera != null)
                {
                    var pcam = _sharedItemPreview.WeaponPreviewCamera;
                    pcam.gameObject.SetActive(true);
                    pcam.targetTexture = _sharedItemPreviewRt;
                    pcam.aspect = (float)_sharedItemPreviewRt.width / Math.Max(1, _sharedItemPreviewRt.height);
                    pcam.enabled = true;
                    pcam.allowHDR = true;
                    pcam.useOcclusionCulling = false;
                    pcam.clearFlags = CameraClearFlags.SolidColor;
                    pcam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                    pcam.farClipPlane = 25f;
                    pcam.cullingMask = startMask;
                    FastMenuColorGradeHelper.AttachToCamera(pcam);
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] OpenFullscreenItem3D preview error: {ex.Message}");
            }

            var loaderGo = CreatePanel("Loader3D", panel.transform,
                new Vector2(0.40f, 0.48f), new Vector2(0.60f, 0.52f),
                new Color(0.08f, 0.09f, 0.10f, 0.95f), BorderOlive);
            var loaderFill = CreateRect("Fill", loaderGo.transform, new Vector2(0f, 0f), new Vector2(0.2f, 0.22f), TextGold);
            CreateText(loaderGo.transform, font, Loc.T("Загрузка 3D-модели...", "Loading 3D model..."), 12f,
                new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.95f), TextAlignmentOptions.Center, TextBeige);
            loaderGo.SetActive(false);

            var rotComp = rawGo.GetComponent<ItemPreview3DRotator>() ?? rawGo.AddComponent<ItemPreview3DRotator>();
            rotComp.Preview = _sharedItemPreview;
            rotComp.Rt = _sharedItemPreviewRt;
            rotComp.Raw = raw;
            rotComp.LoaderGo = loaderGo;
            rotComp.LoaderFill = loaderFill.GetComponent<RectTransform>();
            rotComp.SuspendedPreviews = suspendedPreviews;
            rotComp.RootPanel = panel;
            rotComp.WpLayer = wpLayer;

            panel.transform.SetAsLastSibling();
            closeBtn.transform.SetAsLastSibling();
            return panel;
        }
    }

    internal class ItemPreview3DRotator : MonoBehaviour, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IScrollHandler
    {
        public EFT.UI.WeaponModding.WeaponPreview? Preview;
        public RenderTexture? Rt;
        public RawImage? Raw;
        public GameObject? LoaderGo;
        public RectTransform? LoaderFill;
        public List<EFT.UI.WeaponModding.WeaponPreview>? SuspendedPreviews;
        public GameObject? RootPanel;
        public GameObject? WpGo;
        public int WpLayer = -1;
        public bool WaitForOnFinished;
        public bool ModelLoaded;
        private float _elapsed;
        private bool _ready;

        private int _frames;

        private void Update()
        {
            if (Preview?.WeaponPreviewCamera != null)
            {
                Preview.WeaponPreviewCamera.farClipPlane = 25f;
            }
            if (Input.GetKeyDown(KeyCode.Escape) && RootPanel != null)
            {
                Destroy(RootPanel);
                return;
            }
            if (_ready) return;
            _elapsed += Time.unscaledDeltaTime;
            _frames++;
            bool previewReady = Preview != null && Preview.gameObject.activeInHierarchy && _frames >= 3 && (!WaitForOnFinished || ModelLoaded);
            if (previewReady)
            {
                _ready = true;
                if (Raw != null) Raw.color = Color.white;
                if (LoaderGo != null) Destroy(LoaderGo);
                return;
            }
            if (LoaderGo != null && !LoaderGo.activeSelf && _elapsed >= 0.20f)
                LoaderGo.SetActive(true);
            if (LoaderFill != null)
                LoaderFill.anchorMax = new Vector2(Mathf.Clamp01(_elapsed / 1.5f), 0.22f);
            if (_elapsed >= 1.5f)
            {
                _ready = true;
                if (Raw != null) Raw.color = Color.white;
                if (LoaderGo != null) Destroy(LoaderGo);
            }
        }


        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (Preview != null)
                Preview.Rotate(eventData.delta.x * 0.45f, eventData.delta.y * 0.45f);
        }

        public void OnScroll(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (Preview != null)
                Preview.Zoom(eventData.scrollDelta.y * 0.12f);
        }

        private void OnDestroy()
        {
            if (Preview != null)
            {
                if (Preview.WeaponPreviewCamera != null)
                    Preview.WeaponPreviewCamera.enabled = false;
                try { Preview.Hide(); } catch { }
            }
            if (WpGo != null)
            {
                Destroy(WpGo);
                WpGo = null;
            }
            if (SuspendedPreviews != null)
            {
                foreach (var sp in SuspendedPreviews)
                {
                    if (sp != null) sp.gameObject.SetActive(true);
                }
            }
            CustomDragState.OnFullscreen3DClosed?.Invoke();
            if (RootPanel != null && ReferenceEquals(FastMenuWidgets._activeFullscreen3D, RootPanel))
                FastMenuWidgets._activeFullscreen3D = null;
        }
    }

    internal class CharPreview3DRotator : MonoBehaviour, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IScrollHandler
    {
        public GameObject? RootPanel;
        public EFT.UI.PlayerModelLoader? ModelLoader;
        public System.Threading.CancellationTokenSource? Cts;
        public RenderTexture? Rt;
        public GameObject? LoaderGo;
        public GameObject? RigRoot;
        public Transform? CamTransform;
        public Vector3 LookTarget;
        private static float _savedYaw = -14f;
        private static float _savedCamDist = 2.71f;
        private static float _savedCamPitch = 1.75f;
        private float _camDist = _savedCamDist;
        private float _camPitch = _savedCamPitch;

        public void ApplySavedTransform()
        {
            var target = ModelLoader?.ModelPlayerPoser != null ? ModelLoader.ModelPlayerPoser.transform : null;
            if (target != null)
                target.localRotation = Quaternion.Euler(0f, _savedYaw, 0f);
            _camDist = _savedCamDist;
            _camPitch = _savedCamPitch;
            UpdateCameraPos();
        }

        public void MarkReady()
        {
            ApplySavedTransform();
            if (LoaderGo != null) Destroy(LoaderGo);
        }

        private void Update()
        {
            // Character 3D preview must stay visible when pressing Escape to close item inspect windows.
        }

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            var target = ModelLoader?.ModelPlayerPoser != null ? ModelLoader.ModelPlayerPoser.transform : null;
            if (target != null)
            {
                target.Rotate(Vector3.up, -eventData.delta.x * 0.45f, Space.World);
                _savedYaw = target.eulerAngles.y;
            }
            if (CamTransform != null)
            {
                _camPitch = Mathf.Clamp(_camPitch - eventData.delta.y * 0.003f, 0.25f, 1.75f);
                _savedCamPitch = _camPitch;
                UpdateCameraPos();
            }
        }


        public void OnScroll(UnityEngine.EventSystems.PointerEventData eventData)
        {
            _camDist = Mathf.Clamp(_camDist - eventData.scrollDelta.y * 0.18f, 0.95f, 4.6f);
            _savedCamDist = _camDist;
            UpdateCameraPos();
        }

        private void UpdateCameraPos()
        {
            if (CamTransform == null || RigRoot == null) return;
            float zoomT = Mathf.InverseLerp(2.71f, 0.95f, _camDist);
            float targetY = Mathf.Lerp(LookTarget.y, 1.58f, zoomT);
            float camY = Mathf.Lerp(_camPitch, 1.62f, zoomT);
            CamTransform.localPosition = new Vector3(0f, camY, _camDist);
            CamTransform.LookAt(RigRoot.transform.position + new Vector3(LookTarget.x, targetY, LookTarget.z));
        }

        private bool _disposed;

        public void DisposeImmediate()
        {
            if (_disposed) return;
            _disposed = true;
            try { Cts?.Cancel(); Cts?.Dispose(); } catch { }
            Cts = null;
            if (ModelLoader != null)
            {
                try
                {
                    if (ModelLoader.ModelPlayerPoser != null)
                        DestroyImmediate(ModelLoader.ModelPlayerPoser.gameObject);
                    ModelLoader.Clear();
                }
                catch { }
                ModelLoader = null;
            }
            if (LoaderGo != null)
            {
                DestroyImmediate(LoaderGo);
                LoaderGo = null;
            }
            if (RigRoot != null)
            {
                DestroyImmediate(RigRoot);
                RigRoot = null;
            }
            if (Rt != null)
            {
                Rt.Release();
                DestroyImmediate(Rt);
                Rt = null;
            }
            if (RootPanel != null && ReferenceEquals(FastMenuWidgets._activeFullscreen3D, RootPanel))
                FastMenuWidgets._activeFullscreen3D = null;
        }

        private void OnDestroy()
        {
            if (_disposed) return;
            _disposed = true;
            try { Cts?.Cancel(); Cts?.Dispose(); } catch { }
            if (ModelLoader != null)
            {
                try
                {
                    if (ModelLoader.ModelPlayerPoser != null)
                        Destroy(ModelLoader.ModelPlayerPoser.gameObject);
                    ModelLoader.Clear();
                }
                catch { }
            }
            if (LoaderGo != null) Destroy(LoaderGo);
            if (RigRoot != null) Destroy(RigRoot);
            if (Rt != null)
            {
                Rt.Release();
                Destroy(Rt);
                Rt = null;
            }
            if (RootPanel != null && ReferenceEquals(FastMenuWidgets._activeFullscreen3D, RootPanel))
                FastMenuWidgets._activeFullscreen3D = null;
        }
    }

    internal static partial class FastMenuWidgetsHelper
    {
        private static int _charPreviewSlotIndex;

        public static GameObject? CreateCharacter3DPreview(
            Transform parent, EFT.Profile? profile, EFT.InventoryLogic.InventoryController? invController, TMP_FontAsset? font,
            EFT.InventoryLogic.InventoryEquipment? customEquipment = null, bool transparentBg = false, Action? onLoaded = null)
        {
            if (parent == null || profile == null || (invController == null && customEquipment == null)) return null;

            var rigRoot = new GameObject("FastMenu_Char3DRig");
            UnityEngine.Object.DontDestroyOnLoad(rigRoot);
            int charSlot = _charPreviewSlotIndex++ % 20;
            rigRoot.transform.position = new Vector3(charSlot * 40f, -80f, 0f);

            var parentRt = parent as RectTransform;
            bool isPortrait = parentRt != null && parentRt.rect.width > 10f && parentRt.rect.height > parentRt.rect.width * 1.15f;
            int rtW = isPortrait ? 1080 : Math.Clamp(Screen.width * 2, 1920, 2560);
            int rtH = isPortrait ? 1920 : Math.Clamp(Screen.height * 2, 1080, 1440);
            RenderTexture rt = new RenderTexture(rtW, rtH, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
            rt.filterMode = FilterMode.Bilinear;
            rt.Create();

            int wpLayer = LayerMask.NameToLayer("WeaponPreview");
            if (wpLayer < 0) wpLayer = 30;
            var camGo = new GameObject("FastMenu_Char3DCam", typeof(Camera), typeof(Light));
            camGo.transform.SetParent(rigRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.93f, 2.71f);
            camGo.transform.LookAt(rigRoot.transform.position + new Vector3(0f, 0.93f, 0f));
            var cam = camGo.GetComponent<Camera>();
            cam.targetTexture = rt;
            cam.aspect = (float)rtW / rtH;
            cam.allowHDR = true;
            cam.useOcclusionCulling = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = transparentBg ? new Color(0f, 0f, 0f, 0f) : new Color(0.03f, 0.035f, 0.04f, 1f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 25f;
            cam.fieldOfView = 38f;
            cam.cullingMask = 1 << wpLayer;
            FastMenuColorGradeHelper.AttachToCamera(cam);
            var kl = camGo.GetComponent<Light>();
            kl.enabled = false;
            int lightMask = 1 << wpLayer;
            var keyGo = new GameObject("FastMenu_Char3DKey", typeof(Light));
            keyGo.transform.SetParent(camGo.transform, false);
            keyGo.transform.localPosition = new Vector3(1.5f, 1.2f, 0.5f);
            var keyL = keyGo.GetComponent<Light>();
            keyL.type = LightType.Point;
            keyL.range = 18f;
            keyL.intensity = 2.2f;
            keyL.color = Color.white;
            keyL.shadows = LightShadows.None;
            keyL.cullingMask = lightMask;
            var fillGo = new GameObject("FastMenu_Char3DFill", typeof(Light));
            fillGo.transform.SetParent(camGo.transform, false);
            fillGo.transform.localPosition = new Vector3(-1.8f, -0.4f, 0.5f);
            var fl = fillGo.GetComponent<Light>();
            fl.type = LightType.Point;
            fl.range = 18f;
            fl.intensity = 1.2f;
            fl.color = new Color(0.95f, 0.97f, 1f);
            fl.shadows = LightShadows.None;
            fl.cullingMask = lightMask;
            var ptGo = new GameObject("FastMenu_Char3DRim", typeof(Light));
            ptGo.transform.SetParent(camGo.transform, false);
            ptGo.transform.localPosition = new Vector3(0f, 1.5f, 3.5f);
            var pt = ptGo.GetComponent<Light>();
            pt.type = LightType.Point;
            pt.range = 18f;
            pt.intensity = 1.0f;
            pt.color = new Color(1f, 0.98f, 0.94f);
            pt.shadows = LightShadows.None;
            pt.cullingMask = lightMask;

            if (parent == null) return null!;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var ch = parent.GetChild(i).gameObject;
                if (ch == null) continue;
                if (ch.name == "Char3DRaw")
                {
                    ch.GetComponent<CharPreview3DRotator>()?.DisposeImmediate();
                    UnityEngine.Object.DestroyImmediate(ch);
                }
                else if (ch.name == "LoaderChar3D")
                {
                    UnityEngine.Object.DestroyImmediate(ch);
                }
            }

            GameObject rawGo = new GameObject("Char3DRaw", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(parent, false);
            var rrt = rawGo.GetComponent<RectTransform>();
            rrt.anchorMin = Vector2.zero;
            rrt.anchorMax = Vector2.one;
            rrt.offsetMin = Vector2.zero;
            rrt.offsetMax = Vector2.zero;
            var raw = rawGo.GetComponent<RawImage>();
            raw.texture = rt;
            raw.color = Color.white;
            var farf = rawGo.AddComponent<AspectRatioFitter>();
            farf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            farf.aspectRatio = isPortrait ? (1080f / 1920f) : (16f / 9f);

            var loaderGo = FastMenuWidgets.CreatePanel("LoaderChar3D", parent,
                new Vector2(0.25f, 0.46f), new Vector2(0.75f, 0.54f),
                new Color(0.08f, 0.09f, 0.10f, 0.95f), FastMenuWidgets.BorderOlive);
            FastMenuWidgets.CreateText(loaderGo.transform, font, Loc.T("Загрузка 3D-модели...", "Loading 3D model..."), 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var cts = new System.Threading.CancellationTokenSource();
            var modelLoader = new EFT.UI.PlayerModelLoader();
            var rot = rawGo.AddComponent<CharPreview3DRotator>();
            rot.RootPanel = parent.gameObject;
            rot.ModelLoader = modelLoader;
            rot.Cts = cts;
            rot.Rt = rt;
            rot.RigRoot = rigRoot;
            rot.LoaderGo = loaderGo;
            rot.CamTransform = camGo.transform;
            rot.LookTarget = new Vector3(0f, 0.93f, 0f);

            _ = LoadPlayerModelAsync(modelLoader, profile, invController, rigRoot, wpLayer, cts.Token, rot, customEquipment, onLoaded);
            return rawGo;
        }

        public static GameObject? OpenFullscreenCharacter3D(
            EFT.Profile? profile, EFT.InventoryLogic.InventoryController? invController, Transform? canvasRoot, TMP_FontAsset? font,
            bool transparentBg = false)
        {
            if (profile == null || invController == null || canvasRoot == null) return null;
            var root = canvasRoot.root != null ? canvasRoot.root : canvasRoot;

            var panel = FastMenuWidgets.CreateRect($"FullscreenChar3D_{profile.Id}", root, Vector2.zero, Vector2.one, Color.clear);
            panel.GetComponent<Image>().raycastTarget = false;
            var ovCanvas = panel.AddComponent<Canvas>();
            ovCanvas.overrideSorting = true;
            ovCanvas.sortingOrder = 500;
            panel.AddComponent<GraphicRaycaster>();

            var closeBtn = FastMenuWidgets.CreateButton(panel.transform, font, "ВЫЙТИ ИЗ ОСМОТРА", 13f,
                FastMenuWidgets.BtnDanger, Color.white, () => UnityEngine.Object.Destroy(panel));
            var cTxt = closeBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (cTxt != null) cTxt.raycastTarget = false;
            var clrt = closeBtn.GetComponent<RectTransform>();
            clrt.anchorMin = new Vector2(0.5f, 0f);
            clrt.anchorMax = new Vector2(0.5f, 0f);
            clrt.pivot = new Vector2(0.5f, 0f);
            clrt.anchoredPosition = new Vector2(0f, 18f);
            clrt.sizeDelta = new Vector2(220f, 34f);

            CreateCharacter3DPreview(panel.transform, profile, invController, font, null, transparentBg);

            panel.transform.SetAsLastSibling();
            closeBtn.transform.SetAsLastSibling();
            return panel;
        }

        private static async System.Threading.Tasks.Task LoadPlayerModelAsync(
            EFT.UI.PlayerModelLoader loader, EFT.Profile profile, EFT.InventoryLogic.InventoryController? invController,
            GameObject rigRoot, int wpLayer, System.Threading.CancellationToken ct, CharPreview3DRotator rot,
            EFT.InventoryLogic.InventoryEquipment? customEquipment = null, Action? onLoaded = null)
        {
            try
            {
                var eq = customEquipment ?? invController?.Inventory?.Equipment ?? profile.Inventory?.Equipment;
                var visual = profile.GetVisualEquipmentState(false);
                var clonedCust = visual.Customization != null
                    ? new EFT.BodyCustomization(new Dictionary<EFT.EBodyModelPart, EFT.MongoID>(visual.Customization))
                    : visual.Customization;
                if (eq != null)
                {
                    var clonedEq = eq.CloneItem() as EFT.InventoryLogic.InventoryEquipment ?? eq;
                    visual = new EFT.PlayerVisualRepresentation(visual.Info, clonedCust, clonedEq);
                }
                else if (clonedCust != null)
                {
                    visual = new EFT.PlayerVisualRepresentation(visual.Info, clonedCust, visual.Equipment);
                }
                bool hasWeaponEquipped =
                    eq?.GetSlot(EFT.InventoryLogic.EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem != null;

                await System.Threading.Tasks.Task.Yield();
                if (ct.IsCancellationRequested || rot == null || rigRoot == null) return;
                int layer = wpLayer >= 0 ? wpLayer : 0;
                var filter = EFT.ThirdPersonCustomizationFilter.Default;
                await loader.Load(visual, null, 0f, filter, null, ct,
                    Vector3.zero, rigRoot.transform, layer, true, null, false);
                if (ct.IsCancellationRequested || rot == null || rigRoot == null)
                {
                    try
                    {
                        if (loader.ModelPlayerPoser != null)
                            UnityEngine.Object.DestroyImmediate(loader.ModelPlayerPoser.gameObject);
                        loader.Clear();
                    }
                    catch { }
                    if (rigRoot != null)
                        UnityEngine.Object.DestroyImmediate(rigRoot);
                    return;
                }

                if (loader.ModelPlayerPoser != null)
                {
                    foreach (Transform child in rigRoot.transform)
                    {
                        if (child != null && child.gameObject != loader.ModelPlayerPoser.gameObject &&
                            child.GetComponent<Camera>() == null && child.GetComponent<Light>() == null)
                        {
                            UnityEngine.Object.DestroyImmediate(child.gameObject);
                        }
                    }
                    loader.ModelPlayerPoser.transform.SetParent(rigRoot.transform, false);
                    loader.ModelPlayerPoser.transform.localPosition = Vector3.zero;
                    loader.ModelPlayerPoser.transform.localRotation = Quaternion.Euler(0f, 12f, 0f);
                    if (loader.ModelPlayerPoser.BottomShadow != null)
                        loader.ModelPlayerPoser.BottomShadow.SetActive(false);
                    if (wpLayer >= 0)
                    {
                        foreach (var tr in loader.ModelPlayerPoser.GetComponentsInChildren<Transform>(true))
                        {
                            if (tr != null) tr.gameObject.layer = wpLayer;
                        }
                    }
                    foreach (var r in loader.ModelPlayerPoser.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r == null) continue;
                        string rn = r.gameObject.name;
                        if (rn.IndexOf("FirstPerson", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            rn.IndexOf("FP_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            rn.IndexOf("HandsOnly", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            rn.IndexOf("Shadow", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            r.enabled = false;
                        }
                    }
                }
                rot.MarkReady();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] OpenFullscreenCharacter3D error: {ex}");
                if (rot != null) rot.MarkReady();
            }
            finally
            {
                try { onLoaded?.Invoke(); } catch { }
            }
        }

    }

    internal static class RagfairPriceCache
    {
        private static readonly Dictionary<string, int> _minPrices = new();
        private static readonly HashSet<string> _pending = new();

        public static bool TryGetPriceTagText(Item item, out string tag, Action? onUpdated = null, bool singleUnitOffer = false)
        {
            tag = string.Empty;
            if (item == null) return false;
            string tplId = item.StringTemplateId;
            if (string.IsNullOrEmpty(tplId)) return false;

            int unitPrice = 0;

            if (_minPrices.TryGetValue(tplId, out int cached) && cached > 0)
            {
                unitPrice = cached;
            }
            else
            {
                var rf = CustomDragState.EftSession?.RagFair;
                if (rf != null && item.CanSellOnRagfair && _pending.Add(tplId))
                {
                    try
                    {
                        rf.GetMarketPrices(tplId, prices =>
                        {
                            _pending.Remove(tplId);
                            float p = prices.min > 0f ? prices.min : prices.avg;
                            if (p > 0f)
                            {
                                _minPrices[tplId] = Mathf.RoundToInt(p);
                                onUpdated?.Invoke();
                            }
                        });
                    }
                    catch
                    {
                        _pending.Remove(tplId);
                    }
                }

                if (Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instantiated)
                {
                    double baseP = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance.GetBasePrice(item.TemplateId);
                    if (baseP > 0) unitPrice = (int)Math.Round(baseP);
                }
            }

            string mode = FastMenuPlugin.PriceDisplayMode.Value ?? "";
            bool isOff = mode == "Выключить" || mode == "Off";
            if (!FastMenuPlugin.EnableItemPriceDisplay.Value || isOff) return false;
            if (unitPrice <= 0) return false;

            var sz = item.CalculateCellSize();
            int slots = Math.Max(1, sz.X * sz.Y);
            int stack = singleUnitOffer ? 1 : Math.Max(1, item.StackObjectsCount);
            long total = (long)unitPrice * stack;
            long perSlot = (long)Math.Round((double)total / slots);

            string colorHex = perSlot >= 30000 ? "#FF9E3D"
                : perSlot >= 15000 ? "#D580FF"
                : perSlot >= 8000 ? "#70C8FF"
                : "#B8C8A0";

            if (mode == "Полная" || mode == "Total")
                tag = $"<color={colorHex}>{total:N0} ₽</color>";
            else if ((mode == "Всё вместе" || mode == "Both") && (slots > 1 || stack > 1))
                tag = $"<color={colorHex}>{total:N0} ₽ ({perSlot:N0} {Loc.T("₽/сл.", "₽/slot")})</color>";
            else
                tag = slots > 1 ? $"<color={colorHex}>{perSlot:N0} {Loc.T("₽/сл.", "₽/slot")}</color>" : $"<color={colorHex}>{perSlot:N0} ₽</color>";
            return true;
        }
    }

    internal static partial class FastMenuWidgets
    {
        internal sealed class SquareCardSizer : MonoBehaviour
        {
            private RectTransform? _rt;
            private LayoutElement? _le;

            private void Awake()
            {
                _rt = GetComponent<RectTransform>();
                _le = GetComponent<LayoutElement>();
                Sync();
            }

            private void OnEnable() => Sync();

            private void OnRectTransformDimensionsChange() => Sync();

            private void Sync()
            {
                if (_rt == null || _le == null) return;
                float w = _rt.rect.width;
                if (w > 10f && (Mathf.Abs(_le.preferredHeight - w) > 0.5f || Mathf.Abs(_le.minHeight - w) > 0.5f))
                {
                    _le.preferredHeight = w;
                    _le.minHeight = w;
                    if (_rt.parent is RectTransform prt)
                        LayoutRebuilder.MarkLayoutForRebuild(prt);
                }
            }
        }


        internal sealed class ShadowedText
        {
            public readonly TextMeshProUGUI Main;
            private readonly TextMeshProUGUI _shadow1;
            private readonly TextMeshProUGUI _shadow2;

            public ShadowedText(TextMeshProUGUI main, TextMeshProUGUI shadow1, TextMeshProUGUI shadow2)
            {
                Main = main;
                _shadow1 = shadow1;
                _shadow2 = shadow2;
            }

            public void SetText(string value)
            {
                if (Main != null) Main.text = value;
                if (_shadow1 != null) _shadow1.text = value;
                if (_shadow2 != null) _shadow2.text = value;
            }
        }


        internal sealed class TraderColumnHandle
        {
            public readonly Dictionary<string, Outline> Outlines = new(StringComparer.OrdinalIgnoreCase);
            public readonly List<(EFT.Trading.Trader Trader, ShadowedText SalesLabel, ShadowedText LevelLabel, ShadowedText RepLabel)> Cards = new();
            public readonly List<(Profile.TraderInfo Info, Action OnChanged, Action OnLoyalty)> Subscriptions = new();

            public void SetSelected(string key)
            {
                foreach (var kv in Outlines)
                {
                    if (kv.Value == null) continue;
                    kv.Value.effectColor = string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)
                        ? new Color(0.82f, 0.68f, 0.32f, 1f)
                        : new Color(0.32f, 0.30f, 0.24f, 0.85f);
                }
            }

            public void RefreshStatus()
            {
                for (int i = 0; i < Cards.Count; i++)
                {
                    var (tr, salesLbl, lvlLbl, repLbl) = Cards[i];
                    if (tr == null) continue;
                    var (needSales, needLvl, needRep) = GetNextTraderLoyaltyRequirements(tr);
                    salesLbl.SetText(needSales > 0 ? FormatTraderSalesRemaining(needSales) : "");
                    lvlLbl.SetText(needLvl > 0 ? $"Ур.{needLvl}" : "");
                    repLbl.SetText(FormatTraderStandingRemaining(tr, needRep));
                }
            }

            public void Dispose()
            {
                for (int i = 0; i < Subscriptions.Count; i++)
                {
                    var (info, onChanged, onLoyalty) = Subscriptions[i];
                    if (info == null) continue;
                    info.OnSalesSumChanged -= onChanged;
                    info.OnStandingChanged -= onChanged;
                    info.OnLoyaltyChanged -= onLoyalty;
                }
                Subscriptions.Clear();
                Cards.Clear();
                Outlines.Clear();
            }
        }


        internal static (long NeedSales, int NeedLevel, double NeedStanding) GetNextTraderLoyaltyRequirements(EFT.Trading.Trader? trader)
        {
            if (trader?.Info == null || trader.Settings?.LoyaltyLevels == null) return (0, 0, 0);
            if (trader.LoyaltyLevel >= trader.MaxLoyaltyLevel) return (0, 0, 0);
            int idx = trader.LoyaltyLevel;
            if (idx < 0 || idx >= trader.Settings.LoyaltyLevels.Length) return (0, 0, 0);
            var next = trader.Settings.LoyaltyLevels[idx];
            long needSales = Math.Max(0L, next.MinSalesSum - trader.Info.SalesSum);
            int needLvl = Math.Max(0, next.MinProfileLevel - trader.Info.ProfileLevel);
            double needRep = Math.Max(0.0, next.MinStanding - trader.Info.Standing);
            return (needSales, needLvl, needRep);
        }

        internal static string FormatTraderSalesRemaining(long sum)
        {
            if (sum >= 1_000_000) return $"{sum / 1_000_000.0:0.##}M ₽";
            if (sum >= 1_000) return $"{sum / 1_000.0:0.#}K ₽";
            return $"{sum:N0} ₽";
        }

        internal static string FormatTraderStandingRemaining(EFT.Trading.Trader trader, double needRep)
        {
            if (trader.Info != null && !trader.Info.Unlocked) return Loc.T("ЗАКР.", "LOCKED");
            if (trader.MaxLoyaltyLevel > 1 && trader.LoyaltyLevel >= trader.MaxLoyaltyLevel) return "★";
            return needRep > 0.0001
                ? needRep.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                : "";
        }

        internal static RectTransform CreateTraderColumnPanel(Transform parent, string name)
        {
            var panel = CreatePanel(name, parent,
                new Vector2(0.01f, 0.01f), new Vector2(0.13f, 0.99f),
                new Color(0.05f, 0.055f, 0.06f, 0.98f), BorderOlive);

            var scrollGo = new GameObject($"{name}_Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D));
            scrollGo.transform.SetParent(panel.transform, false);
            var srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = Vector2.zero;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var crt = contentGo.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = Vector2.zero;

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 2f;
            vlg.padding = new RectOffset(0, 0, 0, 0);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = srt;
            sr.content = crt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 35f;

            return crt;
        }

        private static ShadowedText CreateShadowedText(
            Transform parent,
            TMP_FontAsset? font,
            string text,
            float size,
            Vector2 aMin,
            Vector2 aMax,
            TextAlignmentOptions align,
            Color color,
            TextOverflowModes overflow = TextOverflowModes.Overflow)
        {
            TextMeshProUGUI MakeLayer(string layerName, Color layerColor, Vector2 offset)
            {
                var tmp = CreateText(parent, font, text, size, aMin, aMax, align, layerColor);
                tmp.gameObject.name = layerName;
                tmp.fontStyle = FontStyles.Bold;
                tmp.enableWordWrapping = false;
                tmp.overflowMode = overflow;
                var rt = tmp.rectTransform;
                rt.offsetMin = offset;
                rt.offsetMax = offset;
                return tmp;
            }

            var s1 = MakeLayer("Shadow1", new Color(0f, 0f, 0f, 0.95f), new Vector2(1.1f, -1.1f));
            var s2 = MakeLayer("Shadow2", new Color(0f, 0f, 0f, 0.85f), new Vector2(-0.8f, 0.8f));
            var main = MakeLayer("Text", color, Vector2.zero);
            return new ShadowedText(main, s1, s2);
        }

        internal static TraderColumnHandle PopulateTraderCardColumn(
            Transform listHost,
            TMP_FontAsset? font,
            IReadOnlyList<EFT.Trading.Trader> traders,
            string allLabel,
            Action onAllClicked,
            Action<EFT.Trading.Trader> onTraderClicked,
            Func<EFT.Trading.Trader, string>? getDisplayName = null,
            Action? onLoyaltyChanged = null,
            bool compactCardInfo = false,
            Func<EFT.Trading.Trader, bool>? hasStarBadge = null)
        {
            var handle = new TraderColumnHandle();
            if (listHost == null) return handle;

            for (int i = listHost.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(listHost.GetChild(i).gameObject);

            // Top button: ВСЕ / ВСЕ ТОРГОВЦЫ
            var allCard = new GameObject("Trader_ALL", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button), typeof(LayoutElement));
            allCard.transform.SetParent(listHost, false);
            var ale = allCard.GetComponent<LayoutElement>();
            ale.preferredHeight = 44f;
            ale.minHeight = 44f;
            allCard.GetComponent<Image>().color = new Color(0.11f, 0.12f, 0.14f, 1f);
            var aOutl = allCard.GetComponent<Outline>();
            aOutl.effectColor = new Color(0.32f, 0.30f, 0.24f, 0.85f);
            aOutl.effectDistance = new Vector2(1f, -1f);
            handle.Outlines["__ALL__"] = aOutl;

            CreateText(allCard.transform, font, allLabel, 12f,
                new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                TextAlignmentOptions.Center, TextGold);
            allCard.GetComponent<Button>().onClick.AddListener(() => onAllClicked?.Invoke());

            foreach (var trader in traders)
            {
                if (trader == null) continue;
                var card = new GameObject($"Trader_{trader.Id}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button), typeof(LayoutElement));
                card.transform.SetParent(listHost, false);
                var le = card.GetComponent<LayoutElement>();
                le.preferredHeight = 110f;
                le.minHeight = 110f;
                card.AddComponent<SquareCardSizer>();
                card.GetComponent<Image>().color = new Color(0.08f, 0.09f, 0.10f, 1f);

                var outl = card.GetComponent<Outline>();
                outl.effectColor = new Color(0.32f, 0.30f, 0.24f, 0.85f);
                outl.effectDistance = new Vector2(1f, -1f);
                handle.Outlines[trader.Id] = outl;

                // Full-square portrait with zero gaps on any side
                var avatarWrap = CreateRect("AvatarWrap", card.transform,
                    Vector2.zero, Vector2.one, new Color(0.05f, 0.055f, 0.065f, 1f));
                avatarWrap.AddComponent<RectMask2D>();
                var imgGo = new GameObject("Avatar", typeof(RectTransform), typeof(Image));
                imgGo.transform.SetParent(avatarWrap.transform, false);
                var irt = imgGo.GetComponent<RectTransform>();
                irt.anchorMin = Vector2.zero;
                irt.anchorMax = Vector2.one;
                irt.offsetMin = Vector2.zero;
                irt.offsetMax = Vector2.zero;
                var avatarImg = imgGo.GetComponent<Image>();
                avatarImg.preserveAspect = false;
                avatarImg.raycastTarget = false;
                _ = trader.GetAndAssignAvatar(avatarImg, System.Threading.CancellationToken.None);

                // Top-left: money remaining; Top-right: reputation remaining; Bottom-right: level remaining; Bottom-center: name
                ShadowedText? salesLbl = null;
                ShadowedText? repLbl = null;
                ShadowedText? lvlLbl = null;
                if (!compactCardInfo)
                {
                    var (needSales, needLvl, needRep) = GetNextTraderLoyaltyRequirements(trader);
                    salesLbl = CreateShadowedText(card.transform, font, needSales > 0 ? FormatTraderSalesRemaining(needSales) : "", 13.5f,
                        new Vector2(0.03f, 0.74f), new Vector2(0.64f, 0.97f),
                        TextAlignmentOptions.TopLeft, new Color(0.98f, 0.80f, 0.28f, 1f));

                    repLbl = CreateShadowedText(card.transform, font, FormatTraderStandingRemaining(trader, needRep), 13.5f,
                        new Vector2(0.54f, 0.74f), new Vector2(0.97f, 0.97f),
                        TextAlignmentOptions.TopRight, new Color(0.98f, 0.80f, 0.28f, 1f));

                    lvlLbl = CreateShadowedText(card.transform, font, needLvl > 0 ? $"Ур.{needLvl}" : "", 13.5f,
                        new Vector2(0.58f, 0.02f), new Vector2(0.97f, 0.25f),
                        TextAlignmentOptions.BottomRight, new Color(0.75f, 0.88f, 0.98f, 1f));
                }

                if (hasStarBadge != null && hasStarBadge(trader))
                {
                    CreateShadowedText(card.transform, font, "★", 18f,
                        new Vector2(0.68f, 0.72f), new Vector2(0.96f, 0.98f),
                        TextAlignmentOptions.TopRight, new Color(1f, 0.84f, 0.22f, 1f));
                }

                // Bottom-center: white name with real black shadow, no background strip
                string dispName = getDisplayName != null ? getDisplayName(trader) : trader.LocalizedName;
                CreateShadowedText(card.transform, font, dispName, 16f,
                    new Vector2(0.03f, 0.02f), new Vector2(0.97f, 0.26f),
                    TextAlignmentOptions.Bottom, Color.white, TextOverflowModes.Ellipsis);

                if (salesLbl != null && lvlLbl != null && repLbl != null)
                    handle.Cards.Add((trader, salesLbl, lvlLbl, repLbl));

                if (!compactCardInfo && trader.Info != null)
                {
                    Action onChanged = () => handle.RefreshStatus();
                    Action onLoyalty = () =>
                    {
                        handle.RefreshStatus();
                        onLoyaltyChanged?.Invoke();
                    };
                    trader.Info.OnSalesSumChanged += onChanged;
                    trader.Info.OnStandingChanged += onChanged;
                    trader.Info.OnLoyaltyChanged += onLoyalty;
                    handle.Subscriptions.Add((trader.Info, onChanged, onLoyalty));
                }

                var captured = trader;
                card.GetComponent<Button>().onClick.AddListener(() => onTraderClicked?.Invoke(captured));

                if (!compactCardInfo)
                {
                    var hoverTip = card.AddComponent<TraderCardHoverTooltip>();
                    hoverTip.Trader = captured;
                    hoverTip.Font = font;
                }
            }

            return handle;
        }

        private sealed class TraderCardHoverTooltip : MonoBehaviour,
            UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
        {
            public EFT.Trading.Trader? Trader;
            public TMP_FontAsset? Font;

            public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (Trader == null) return;
                string text = BuildTraderLoyaltyTooltipText(Trader);
                if (!string.IsNullOrEmpty(text))
                    ShowRichTextTooltip(transform.root, Font, text, 12.5f, 480f);
            }

            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
            {
                HideTooltip();
            }

            private void OnDisable()
            {
                HideTooltip();
            }
        }


        private static string FormatLoyaltyRoman(int ll) => ll switch
        {
            1 => "I",
            2 => "II",
            3 => "III",
            4 => "★ IV",
            _ => ll.ToString()
        };

        private static string FormatSalesCompact(long sum)
        {
            if (sum >= 1_000_000) return $"{sum / 1_000_000.0:0.##}M";
            if (sum >= 1_000) return $"{sum / 1_000.0:0.#}K";
            return sum.ToString("N0");
        }

        private static string BuildTraderLoyaltyTooltipText(EFT.Trading.Trader trader)
        {
            var info = trader.Info;
            if (info == null) return Loc.TraderName(trader);

            string curSym = trader.Settings?.Currency switch
            {
                EFT.InventoryLogic.ECurrencyType.USD => "$",
                EFT.InventoryLogic.ECurrencyType.EUR => "€",
                _ => "₽"
            };

            string nameLine = $"<color=#E0C060><b>{Loc.TraderName(trader)}</b></color>";
            if (!info.Unlocked)
                return $"{nameLine}\n<color=#E05050>{Loc.T("Торговец закрыт", "Trader locked")}</color>";

            int curLl = trader.LoyaltyLevel;
            int curLvl = info.ProfileLevel;
            double curRep = info.Standing;
            long curSales = info.SalesSum;

            string curLine =
                $"<color=#9E9888>{Loc.T("Текущее отношение:", "Current standing:")}</color>  <b>[{FormatLoyaltyRoman(curLl)}]</b>   " +
                $"<color=#C8C2B0>LVL {curLvl}</color>   " +
                $"<color=#C8C2B0>{Loc.T("Реп.", "Rep.")} {curRep.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}</color>   " +
                $"<color=#C8C2B0>{curSym} {FormatSalesCompact(curSales)} ({Loc.Eft("Spent short")})</color>";

            var levels = trader.Settings?.LoyaltyLevels;
            if (levels == null || curLl >= trader.MaxLoyaltyLevel || curLl < 0 || curLl >= levels.Length)
                return $"{nameLine}\n{curLine}\n<color=#7CC850>{Loc.T("Максимальный уровень лояльности", "Maximum loyalty level")}</color>";

            var next = levels[curLl];
            string lvlCol = curLvl >= next.MinProfileLevel ? "#4BB8E8" : "#E03838";
            string repCol = curRep + 0.0001 >= next.MinStanding ? "#4BB8E8" : "#E03838";
            string salesCol = curSales >= next.MinSalesSum ? "#4BB8E8" : "#E03838";

            string nextLine =
                $"<color=#9E9888>{Loc.T("Следующий УЛ:", "Next LL:")}</color>        <b>[{FormatLoyaltyRoman(curLl + 1)}]</b>   " +
                $"<color={lvlCol}>LVL {next.MinProfileLevel}</color>   " +
                $"<color={repCol}>{Loc.T("Реп.", "Rep.")} {next.MinStanding.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}</color>   " +
                $"<color={salesCol}>{curSym} {FormatSalesCompact(next.MinSalesSum)} ({Loc.T("потр.", "req.")})</color>";

            return $"{nameLine}\n{curLine}\n{nextLine}";
        }

        public static bool IsPointerOverGridOrDescendant(Transform? gridRoot)
        {
            if (gridRoot == null) return false;
            var myWin = gridRoot.GetComponentInParent<CustomInspectWindow>();
            var openOrder = CustomInspectWindow.GetOpenOrder();
            int mySib = myWin != null ? myWin.transform.GetSiblingIndex() : -1;
            Vector2 mousePos = Input.mousePosition;
            for (int i = 0; i < openOrder.Count; i++)
            {
                var w = openOrder[i];
                if (w == null || w.gameObject == null || !w.gameObject.activeInHierarchy) continue;
                if (ReferenceEquals(w, myWin)) continue;
                if (myWin != null && w.transform.GetSiblingIndex() <= mySib) continue;
                var wrt = w.GetComponent<RectTransform>();
                if (wrt != null && RectTransformUtility.RectangleContainsScreenPoint(wrt, mousePos, null))
                    return false;
            }
            return true;
        }

        public static string GetSlotDisplayLabel(Slot? slot)
        {
            if (slot == null) return "";
            if (IsBackpackWeaponSlot(slot))
                return Loc.T("НА РЮКЗАКЕ", "ON PACK");
            if (!string.IsNullOrEmpty(slot.Name) && Loc.TryEftRaw(slot.Name, out var sn))
                return sn;
            if (!string.IsNullOrEmpty(slot.ID) && Loc.TryEftRaw(slot.ID, out var si))
                return si;
            if (!string.IsNullOrEmpty(slot.ID) && Loc.TryEftRaw(slot.ID.ToLowerInvariant(), out var sil))
                return sil;
            return !string.IsNullOrEmpty(slot.Name) ? Loc.Key(slot.Name) : (slot.ID ?? "");
        }
    }
}
