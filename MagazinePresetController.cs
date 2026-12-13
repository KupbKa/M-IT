using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Builds;
using EFT.InventoryLogic;

namespace FastMenu
{
    /// <summary>
    /// Controller wrapping EFT's native MagBuildsStorage / MagPreset system (saved in player profile),
    /// global ammo lookup, smart partial magazine filling (Bottom -> Loop -> Top), and safe
    /// TryRunNetworkTransaction batch loading. Reuses CustomDragState and InRaidMagLoader.
    /// </summary>
    internal static class MagazinePresetController
    {
        private static readonly Dictionary<string, MongoID> ActivePresetByCaliber =
            new(StringComparer.OrdinalIgnoreCase);

        public static MagBuildsStorage? Storage => CustomDragState.EftSession?.MagBuildsStorage;

        public static string? GetMagCaliber(Magazine? mag)
        {
            if (mag == null) return null;

            if (mag.FirstRealAmmo() is Ammo loadedAmmo && !string.IsNullOrEmpty(loadedAmmo.Caliber))
                return loadedAmmo.Caliber;

            var filters = mag.Cartridges?.Filters;
            if (filters != null && Singleton<ItemFactory>.Instantiated)
            {
                var templates = Singleton<ItemFactory>.Instance?.ItemTemplates;
                if (templates != null)
                {
                    foreach (var filter in filters)
                    {
                        if (filter?.Filter == null) continue;
                        foreach (var tplId in filter.Filter)
                        {
                            if (templates.TryGetValue(tplId, out var tpl) &&
                                tpl is AmmoTemplate ammoTpl &&
                                !string.IsNullOrEmpty(ammoTpl.Caliber))
                            {
                                return ammoTpl.Caliber;
                            }
                        }
                    }
                }
            }

            return null;
        }

        public static string GetCaliberDisplayName(string? caliber)
        {
            if (string.IsNullOrEmpty(caliber)) return "";
            try
            {
                string localized = MagBuildsStorage.GetCaliberName(caliber);
                if (!string.IsNullOrEmpty(localized)) return localized;
            }
            catch { }

            return caliber.Replace("Caliber", "", StringComparison.OrdinalIgnoreCase);
        }

        public static List<MagPreset> GetAllPresets()
        {
            var storage = Storage;
            if (storage?.Presets == null) return new List<MagPreset>();
            return storage.Presets.Where(p => p != null).ToList();
        }

        public static List<MagPreset> GetPresetsForCaliber(string? caliber)
        {
            if (string.IsNullOrEmpty(caliber)) return GetAllPresets();
            return GetAllPresets()
                .Where(p => string.Equals(p.Caliber, caliber, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public static MagPreset? GetActivePresetForCaliber(string? caliber)
        {
            if (string.IsNullOrEmpty(caliber)) return null;
            var presets = GetPresetsForCaliber(caliber);
            if (presets.Count == 0) return null;

            if (ActivePresetByCaliber.TryGetValue(caliber, out var savedId))
            {
                var match = presets.FirstOrDefault(p => p.Id == savedId);
                if (match != null) return match;
            }

            return presets[0];
        }

        public static void SetActivePreset(MagPreset? preset)
        {
            if (preset == null || string.IsNullOrEmpty(preset.Caliber)) return;
            ActivePresetByCaliber[preset.Caliber] = preset.Id;
        }

        public static AmmoTemplate? GetAmmoTemplate(MongoID templateId)
        {
            try
            {
                var fromStorage = Storage?.GetAmmoTemplate(templateId);
                if (fromStorage != null) return fromStorage;
            }
            catch { }

            if (Singleton<ItemFactory>.Instantiated &&
                Singleton<ItemFactory>.Instance?.ItemTemplates != null &&
                Singleton<ItemFactory>.Instance.ItemTemplates.TryGetValue(templateId, out var tpl) &&
                tpl is AmmoTemplate ammoTpl)
            {
                return ammoTpl;
            }

            return null;
        }

        public static bool CalibersMatch(string? a, string? b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            string na = a.Replace("Caliber", "", StringComparison.OrdinalIgnoreCase).Trim();
            string nb = b.Replace("Caliber", "", StringComparison.OrdinalIgnoreCase).Trim();
            return string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
        }

        public static List<AmmoTemplate> GetAvailableAmmoTemplates(string? caliber)
        {
            var result = new List<AmmoTemplate>();
            var seen = new HashSet<MongoID>();

            try
            {
                if (!string.IsNullOrEmpty(caliber) && Storage != null)
                {
                    foreach (var ammo in Storage.GetAvailableAmmo(caliber))
                    {
                        if (ammo?.Template is AmmoTemplate at && seen.Add(at._id))
                            result.Add(at);
                    }
                }
            }
            catch { }

            if (result.Count == 0 && !string.IsNullOrEmpty(caliber) && Singleton<ItemFactory>.Instantiated)
            {
                var templates = Singleton<ItemFactory>.Instance?.ItemTemplates;
                if (templates != null)
                {
                    foreach (var tpl in templates.Values)
                    {
                        if (tpl is AmmoTemplate at &&
                            CalibersMatch(at.Caliber, caliber) &&
                            seen.Add(at._id))
                        {
                            result.Add(at);
                        }
                    }
                }
            }

            return result
                .OrderByDescending(a => a.PenetrationPower)
                .ThenByDescending(a => a.Damage)
                .ToList();
        }

        public static string GetAmmoShortName(MongoID templateId)
        {
            string idStr = templateId.ToString();
            if (Loc.TryEftRaw($"{idStr} ShortName", out var locShort) && !string.IsNullOrEmpty(locShort))
                return locShort;
            var tpl = GetAmmoTemplate(templateId);
            if (tpl == null) return idStr;
            if (!string.IsNullOrEmpty(tpl.ShortName) && Loc.TryEftRaw(tpl.ShortName, out var loc))
                return loc;
            return !string.IsNullOrEmpty(tpl.ShortName) ? tpl.ShortName : tpl.Name;
        }

        public static string GetAmmoFullName(MongoID templateId)
        {
            string idStr = templateId.ToString();
            if (Loc.TryEftRaw($"{idStr} Name", out var locName) && !string.IsNullOrEmpty(locName))
                return locName;
            if (Loc.TryEftRaw($"{idStr} ShortName", out var locShort) && !string.IsNullOrEmpty(locShort))
                return locShort;
            var tpl = GetAmmoTemplate(templateId);
            if (tpl == null) return idStr;
            if (!string.IsNullOrEmpty(tpl.Name) && Loc.TryEftRaw(tpl.Name, out var loc))
                return loc;
            return !string.IsNullOrEmpty(tpl.Name) ? tpl.Name : tpl.ShortName;
        }

        public static List<string> GetAllAvailableCalibers()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (Storage?.GetAvailableCalibers() != null)
                {
                    foreach (var c in Storage.GetAvailableCalibers())
                        if (!string.IsNullOrEmpty(c)) set.Add(c);
                }
            }
            catch { }

            if (set.Count == 0 && Singleton<ItemFactory>.Instantiated)
            {
                var templates = Singleton<ItemFactory>.Instance?.ItemTemplates;
                if (templates != null)
                {
                    foreach (var tpl in templates.Values)
                    {
                        if (tpl is AmmoTemplate at && !string.IsNullOrEmpty(at.Caliber))
                            set.Add(at.Caliber);
                    }
                }
            }

            return set.OrderBy(c => GetCaliberDisplayName(c), StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Collects compatible loose ammo stacks from the entire inventory (stash, rigs, backpacks,
        /// secure container, ammo cases) while excluding rounds inside other magazines or locked containers.
        /// </summary>
        public static List<Ammo> FindAmmoStacksGlobally(
            InventoryController invController,
            Magazine mag,
            string ammoTplId,
            bool inRaid)
        {
            var result = new List<Ammo>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (invController?.Inventory == null || mag == null || string.IsNullOrEmpty(ammoTplId))
                return result;

            void ScanContainer(Item? root)
            {
                if (root == null) return;
                foreach (var it in root.GetAllItems())
                {
                    if (it is not Ammo am || am.StackObjectsCount <= 0) continue;
                    if (am.Parent?.Container == null) continue;
                    if (am.Parent.Container.ParentItem is Magazine) continue;
                    if (am.Parent.Container.ParentItem is AmmoBox) continue;
                    if (am.StringTemplateId != ammoTplId) continue;
                    if (CustomDragState.IsItemLockedOrInLockedContainer(am)) continue;
                    if (!mag.CheckCompatibility(am)) continue;
                    if (seen.Add(am.Id))
                        result.Add(am);
                }
            }

            if (inRaid)
            {
                ScanContainer(invController.Inventory.Equipment);
            }
            else
            {
                // Prefer stash/cases first, then player's equipped containers (rig, backpack, secure)
                ScanContainer(invController.Inventory.Stash);
                ScanContainer(invController.Inventory.Equipment);
            }

            return result
                .OrderByDescending(a => a.StackObjectsCount)
                .ToList();
        }

        public static int CountAvailableAmmoGlobally(
            InventoryController invController,
            string ammoTplId,
            bool inRaid)
        {
            if (invController?.Inventory == null || string.IsNullOrEmpty(ammoTplId)) return 0;
            int total = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);

            void Scan(Item? root)
            {
                if (root == null) return;
                foreach (var it in root.GetAllItems())
                {
                    if (it is not Ammo am || am.StackObjectsCount <= 0) continue;
                    if (am.Parent?.Container == null) continue;
                    if (am.Parent.Container.ParentItem is Magazine) continue;
                    if (am.Parent.Container.ParentItem is AmmoBox) continue;
                    if (am.StringTemplateId != ammoTplId) continue;
                    if (CustomDragState.IsItemLockedOrInLockedContainer(am)) continue;
                    if (seen.Add(am.Id))
                        total += am.StackObjectsCount;
                }
            }

            if (!inRaid) Scan(invController.Inventory.Stash);
            Scan(invController.Inventory.Equipment);
            return total;
        }

        /// <summary>
        /// Pure, O(maxCount), freeze-proof Bottom -> repeat(Loop) -> Top sequence expander.
        /// Works identically for both saved MagPreset objects and unsaved window drafts.
        /// </summary>
        public static List<string> ExpandSlotsToPlan(
            int maxCount,
            int topCount,
            int bottomCount,
            IReadOnlyList<(string TplId, int Count)> slots)
        {
            var plan = new List<string>(Math.Max(0, maxCount));
            if (maxCount <= 0 || slots == null || slots.Count == 0) return plan;

            int n = slots.Count;
            int clampedTop = Math.Max(0, Math.Min(topCount, n - 1));
            int clampedBottom = Math.Max(0, Math.Min(bottomCount, n - 1 - clampedTop));
            int loopStart = clampedBottom;
            int loopEnd = n - clampedTop - 1;

            var topExpanded = new List<string>();
            for (int i = n - clampedTop; i < n; i++)
            {
                var s = slots[i];
                if (string.IsNullOrEmpty(s.TplId) || s.Count <= 0) continue;
                for (int c = 0; c < s.Count && topExpanded.Count < maxCount; c++)
                    topExpanded.Add(s.TplId);
            }

            int maxBeforeTop = Math.Max(0, maxCount - topExpanded.Count);

            for (int i = 0; i < clampedBottom && plan.Count < maxBeforeTop; i++)
            {
                var s = slots[i];
                if (string.IsNullOrEmpty(s.TplId) || s.Count <= 0) continue;
                for (int c = 0; c < s.Count && plan.Count < maxBeforeTop; c++)
                    plan.Add(s.TplId);
            }

            var loopSlots = new List<(string TplId, int Count)>();
            for (int i = loopStart; i <= loopEnd; i++)
            {
                var s = slots[i];
                if (!string.IsNullOrEmpty(s.TplId) && s.Count > 0)
                    loopSlots.Add(s);
            }

            if (loopSlots.Count > 0)
            {
                while (plan.Count < maxBeforeTop)
                {
                    int before = plan.Count;
                    for (int i = 0; i < loopSlots.Count && plan.Count < maxBeforeTop; i++)
                    {
                        var ls = loopSlots[i];
                        for (int c = 0; c < ls.Count && plan.Count < maxBeforeTop; c++)
                            plan.Add(ls.TplId);
                    }
                    if (plan.Count == before) break; // safety guard
                }
            }

            int topStart = Math.Max(0, topExpanded.Count - (maxCount - plan.Count));
            for (int i = topStart; i < topExpanded.Count && plan.Count < maxCount; i++)
                plan.Add(topExpanded[i]);

            return plan;
        }

        /// <summary>
        /// Expands a MagPreset into a Bottom -> repeat(Loop) -> Top sequence of exact ammo template IDs
        /// matching the magazine capacity. Guaranteed termination in O(maxCount).
        /// </summary>
        public static List<string> ExpandPresetToMagPlan(Magazine mag, MagPreset preset)
        {
            if (mag == null || preset == null || mag.MaxCount <= 0 || preset.Items == null)
                return new List<string>();

            var rawSlots = new List<(string TplId, int Count)>(preset.Items.Count);
            for (int i = 0; i < preset.Items.Count; i++)
            {
                var it = preset.Items[i];
                if (it != null && it.Count > 0)
                    rawSlots.Add((it.TemplateId.ToString(), it.Count));
                else
                    rawSlots.Add(("", 0));
            }

            return ExpandSlotsToPlan(mag.MaxCount, preset.TopCount, preset.BottomCount, rawSlots);
        }

        /// <summary>
        /// Computes missing rounds in Bottom -> Loop -> Top order for a partially filled magazine
        /// without unloading rounds already inside.
        /// </summary>
        public static List<string> ComputeMissingRoundsForMag(Magazine mag, MagPreset preset)
        {
            var missing = new List<string>();
            if (mag == null || preset == null || mag.Count >= mag.MaxCount) return missing;

            var plan = ExpandPresetToMagPlan(mag, preset);
            if (plan.Count == 0) return missing;

            int alreadyLoaded = mag.Count;
            if (mag.Cartridges?.Items != null)
            {
                int counted = 0;
                foreach (var it in mag.Cartridges.Items)
                {
                    if (it != null) counted += it.StackObjectsCount;
                }
                alreadyLoaded = Math.Max(alreadyLoaded, counted);
            }

            if (alreadyLoaded >= plan.Count) return missing;

            for (int i = alreadyLoaded; i < plan.Count && i < mag.MaxCount; i++)
                missing.Add(plan[i]);

            return missing;
        }

        /// <summary>
        /// Applies a preset to one or more magazines.
        /// In raid: hands the ordered round queue to InRaidMagLoader (continuous loading while walking).
        /// In stash/menu: loads runs safely via InventoryController.TryRunNetworkTransaction.
        /// </summary>
        public static void ApplyPresetToMagazines(
            InventoryController invController,
            IReadOnlyCollection<Magazine> magazines,
            MagPreset preset,
            bool inRaid)
        {
            if (invController == null || magazines == null || magazines.Count == 0 || preset == null)
                return;

            SetActivePreset(preset);

            var validMags = magazines
                .Where(m => m != null && m.Count < m.MaxCount && m.Parent?.Container != null &&
                            ReferenceEquals(m.Owner, invController) &&
                            !CustomDragState.IsItemLockedOrInLockedContainer(m))
                .ToList();

            if (validMags.Count == 0)
            {
                ShowToast(Loc.T("Нет доступных неполных магазинов", "No incomplete magazines available"));
                return;
            }

            if (inRaid)
            {
                var steps = new Queue<(Magazine Mag, string AmmoTplId)>();
                foreach (var mag in validMags)
                {
                    var missing = ComputeMissingRoundsForMag(mag, preset);
                    foreach (var tplId in missing)
                        steps.Enqueue((mag, tplId));
                }

                if (steps.Count == 0)
                {
                    ShowToast(Loc.T("Магазины уже заполнены по пресету", "Magazines are already full"));
                    return;
                }

                InRaidMagLoader.StartPresetLoadingQueue(invController, steps, preset.Name);
                return;
            }

            _ = ApplyPresetBatchInStashAsync(invController, validMags, preset);
        }

        private static async Task ApplyPresetBatchInStashAsync(
            InventoryController invController,
            List<Magazine> magazines,
            MagPreset preset)
        {
            int loadedRounds = 0;
            int missingRounds = 0;

            try
            {
                foreach (var mag in magazines)
                {
                    var missing = ComputeMissingRoundsForMag(mag, preset);
                    if (missing.Count == 0) continue;

                    // Group consecutive rounds of the same template ID to minimize network transactions
                    int idx = 0;
                    while (idx < missing.Count && mag.Count < mag.MaxCount)
                    {
                        string tplId = missing[idx];
                        int runCount = 1;
                        while (idx + runCount < missing.Count && missing[idx + runCount] == tplId)
                            runCount++;
                        idx += runCount;

                        int remaining = Math.Min(runCount, mag.MaxCount - mag.Count);
                        while (remaining > 0 && mag.Count < mag.MaxCount)
                        {
                            var stacks = FindAmmoStacksGlobally(invController, mag, tplId, inRaid: false);
                            var stack = stacks.FirstOrDefault(s => s != null && s.StackObjectsCount > 0 && s.Parent?.Container != null);
                            if (stack == null)
                            {
                                missingRounds += remaining;
                                break;
                            }

                            int take = Math.Min(remaining, Math.Min(stack.StackObjectsCount, mag.MaxCount - mag.Count));
                            if (take <= 0) break;

                            var res = mag.Apply(invController, stack, take, true);
                            if (!res.Succeeded)
                            {
                                FastMenuPlugin.Log.LogWarning($"[MagPreset] mag.Apply failed ({tplId} x{take}): {res.Error}");
                                missingRounds += remaining;
                                break;
                            }

                            var txResult = await invController.TryRunNetworkTransaction(res, null);
                            if (txResult.Failed)
                            {
                                FastMenuPlugin.Log.LogWarning($"[MagPreset] TryRunNetworkTransaction failed ({tplId} x{take}): {txResult.Error}");
                                missingRounds += remaining;
                                break;
                            }

                            loadedRounds += take;
                            remaining -= take;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[MagPreset] ApplyPresetBatchInStashAsync error: {ex}");
            }
            finally
            {
                CustomDragState.OnStashRefreshRequested?.Invoke();
                CustomDragState.OnRefreshRequested?.Invoke();
            }

            if (loadedRounds > 0 && missingRounds == 0)
            {
                ShowToast(Loc.T(
                    $"Заряжено {loadedRounds} патр. по пресету «{preset.Name}»",
                    $"Loaded {loadedRounds} rounds using «{preset.Name}»"));
            }
            else if (loadedRounds > 0)
            {
                ShowToast(Loc.T(
                    $"Заряжено {loadedRounds} патр. (не хватило {missingRounds})",
                    $"Loaded {loadedRounds} rounds ({missingRounds} missing)"));
            }
            else
            {
                ShowToast(Loc.T(
                    $"Нет подходящих патронов для пресета «{preset.Name}»",
                    $"No compatible ammo found for «{preset.Name}»"));
            }
        }

        /// <summary>
        /// In-raid hotkey (K) handler: loads currently selected magazines (if any),
        /// otherwise the first incomplete magazine compatible with the held weapon (or in rig/pockets).
        /// </summary>
        public static void TryQuickLoadByActivePreset(Player? mainPlayer)
        {
            if (mainPlayer?.InventoryController == null ||
                mainPlayer.HealthController == null ||
                !mainPlayer.HealthController.IsAlive)
            {
                return;
            }

            if (InRaidMagLoader.IsLoading || InRaidMagLoader.IsHandsBusyForMagAction())
                return;

            var invCtrl = mainPlayer.InventoryController;
            var targetMags = new List<Magazine>();

            // 1. Prefer multi-selected magazines when selection exists
            var selected = CustomDragState.GetValidSelectedItems(invCtrl);
            foreach (var it in selected)
            {
                if (it is Magazine sm && sm.Count < sm.MaxCount && sm.Parent?.Container != null &&
                    ReferenceEquals(sm.Owner, invCtrl) &&
                    !CustomDragState.IsItemLockedOrInLockedContainer(sm))
                {
                    targetMags.Add(sm);
                }
            }

            // 2. Otherwise pick the first incomplete magazine from rig/pockets compatible with held weapon
            if (targetMags.Count == 0 && invCtrl.Inventory?.Equipment != null)
            {
                var equip = invCtrl.Inventory.Equipment;
                Weapon? heldWep = mainPlayer.HandsController?.Item as Weapon;
                var magSlot = heldWep?.GetMagazineSlot();
                Magazine? fallbackAny = null;

                foreach (var slotType in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets })
                {
                    if (equip.GetSlot(slotType)?.ContainedItem is not CompoundItem container) continue;
                    foreach (var it in container.GetAllItems())
                    {
                        if (it is not Magazine mag || mag.Count >= mag.MaxCount) continue;
                        if (CustomDragState.IsItemLockedOrInLockedContainer(mag)) continue;
                        if (magSlot != null && magSlot.CanAccept(mag))
                        {
                            targetMags.Add(mag);
                            break;
                        }
                        if (fallbackAny == null)
                            fallbackAny = mag;
                    }
                    if (targetMags.Count > 0) break;
                }

                if (targetMags.Count == 0 && fallbackAny != null)
                    targetMags.Add(fallbackAny);
            }

            if (targetMags.Count == 0) return;

            string? caliber = GetMagCaliber(targetMags[0]);
            var preset = GetActivePresetForCaliber(caliber);
            if (preset == null)
            {
                ShowToast(Loc.T(
                    $"Нет пресета для калибра {GetCaliberDisplayName(caliber)}",
                    $"No preset for caliber {GetCaliberDisplayName(caliber)}"));
                return;
            }

            // Keep only magazines matching the preset caliber
            var matchingMags = targetMags
                .Where(m => string.Equals(GetMagCaliber(m), preset.Caliber, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matchingMags.Count == 0) return;

            ApplyPresetToMagazines(invCtrl, matchingMags, preset, inRaid: true);
        }

        private static void ShowToast(string msg)
        {
            try
            {
                if (!CustomDragState.IsActuallyInRaid)
                    FastMenuUI.ShowBottomRightToast(msg);
                else
                    FastMenuPlugin.Log.LogInfo($"[MagPreset] {msg}");
            }
            catch { }
        }
    }
}
