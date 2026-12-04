using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    internal static class FastMenuSelfTest
    {
        public static bool IsRunning { get; private set; }

        private static string CreateOutDir(string prefix)
        {
            string root = Path.GetFullPath(Path.Combine(BepInEx.Paths.PluginPath, "..", "..", "FastMenuMod", "selftest"));
            string dir = Path.Combine(root, $"{prefix}_{DateTime.Now:yyyyMMdd_HHmmss}");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void TriggerMenuTest(FastMenuUI ui)
        {
            if (IsRunning || ui == null) return;
            ui.StartCoroutine(RunMenuCoroutine(ui));
        }

        public static void TriggerRaidTest(MonoBehaviour host, Player mp)
        {
            if (IsRunning || host == null || mp == null) return;
            host.StartCoroutine(RunRaidCoroutine(mp));
        }

        private static IEnumerator CaptureShot(string dir, string fileName)
        {
            yield return new WaitForEndOfFrame();
            try
            {
                var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                tex.Apply();
                byte[] bytes = tex.EncodeToPNG();
                UnityEngine.Object.Destroy(tex);
                File.WriteAllBytes(Path.Combine(dir, fileName), bytes);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[SelfTest] CaptureShot failed ({fileName}): {ex.Message}");
            }
            yield return null;
        }

        private static void AuditRootUi(string tag, GameObject? root, StringBuilder sb, bool checkMixedLang = false, bool expectRu = true)
        {
            if (root == null || !root.activeInHierarchy) return;
            int outOfBounds = 0;
            int truncated = 0;
            int rawKeys = 0;
            int wrongScript = 0;
            var corners = new Vector3[4];

            foreach (var rt in root.GetComponentsInChildren<RectTransform>(false))
            {
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                if (rt.rect.width < 4f || rt.rect.height < 4f) continue;
                // Skip items inside a ScrollRect viewport (offscreen scroll items are normal)
                if (rt.GetComponentInParent<Mask>() != null || rt.GetComponentInParent<RectMask2D>() != null) continue;

                rt.GetWorldCorners(corners);
                bool oob = false;
                for (int i = 0; i < 4; i++)
                {
                    if (corners[i].x < -6f || corners[i].x > Screen.width + 6f ||
                        corners[i].y < -6f || corners[i].y > Screen.height + 6f)
                    {
                        oob = true;
                        break;
                    }
                }
                if (oob)
                {
                    outOfBounds++;
                    if (outOfBounds <= 5)
                        sb.AppendLine($"  [OOB:{tag}] {rt.name} ({corners[0].x:0},{corners[0].y:0}..{corners[2].x:0},{corners[2].y:0})");
                }
            }

            foreach (var tmp in root.GetComponentsInChildren<TextMeshProUGUI>(false))
            {
                if (tmp == null || !tmp.gameObject.activeInHierarchy || string.IsNullOrWhiteSpace(tmp.text)) continue;
                if (tmp.isTextTruncated)
                {
                    truncated++;
                    if (truncated <= 5)
                        sb.AppendLine($"  [TRUNC:{tag}] '{tmp.text.Replace("\n", " ")}'");
                }
                if (Regex.IsMatch(tmp.text, @"^(Key/|Settings/|UI/|Axis/)"))
                {
                    rawKeys++;
                    if (rawKeys <= 5)
                        sb.AppendLine($"  [RAW_KEY:{tag}] '{tmp.text}'");
                }
                if (checkMixedLang)
                {
                    bool hasCyr = Regex.IsMatch(tmp.text, @"[А-Яа-яЁё]");
                    if (!expectRu && hasCyr && tmp.GetComponentInParent<TMP_InputField>() == null)
                    {
                        wrongScript++;
                        if (wrongScript <= 5)
                            sb.AppendLine($"  [CYR_IN_EN:{tag}] '{tmp.text.Replace("\n", " ")}'");
                    }
                }
            }

            sb.AppendLine($"  Audit[{tag}]: OOB={outOfBounds}, Truncated={truncated}, RawKeys={rawKeys}, WrongLang={wrongScript}");
        }

        private static IEnumerator RunMenuCoroutine(FastMenuUI ui)
        {
            IsRunning = true;
            string dir = CreateOutDir("menu");
            var sb = new StringBuilder();
            var capturedErrors = new List<string>();
            void OnLog(string cond, string stack, LogType type)
            {
                if (type == LogType.Exception || type == LogType.Error)
                {
                    string firstLine = string.IsNullOrEmpty(stack) ? "" : stack.Split('\n')[0].Trim();
                    capturedErrors.Add($"[{type}] {cond} @ {firstLine}");
                }
            }
            Application.logMessageReceived += OnLog;

            sb.AppendLine($"=== M&IT Deep Menu Self-Test ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
            sb.AppendLine($"Screen: {Screen.width}x{Screen.height}, FullScreenMode={Screen.fullScreenMode}");

            var toastM = AccessTools.Method(typeof(FastMenuUI), "ShowBottomRightToast");
            var toggleM = AccessTools.Method(typeof(FastMenuUI), "ToggleWorkspaceSection");
            var sections = AccessTools.Field(typeof(FastMenuUI), "_workspaceSections")?.GetValue(ui) as Dictionary<string, GameObject>;

            toastM?.Invoke(ui, new object[] { Loc.T("Глубокий автотест меню (F10)...", "Deep menu self-test (F10)...") });
            yield return new WaitForSecondsRealtime(0.25f);

            var tabs = new (string Key, string File)[]
            {
                ("ПЕРСОНАЖ", "01_character.png"),
                ("КВЕСТЫ", "02_quests.png"),
                ("ТОРГОВЦЫ", "03_traders.png"),
                ("БАРАХОЛКА", "04_ragfair.png"),
                ("СБОРКИ", "05_builds.png"),
                ("УБЕЖИЩЕ", "06_hideout.png"),
                ("СООБЩЕНИЯ", "07_messages.png"),
                ("СОРТ. СТОЛ", "08_sorting_table.png"),
                ("НАСТРОЙКИ", "09a_settings_all.png"),
            };

            foreach (var (key, file) in tabs)
            {
                try { toggleM?.Invoke(ui, new object[] { key }); }
                catch (Exception ex) { sb.AppendLine($"ERROR opening {key}: {ex.Message}"); }

                yield return new WaitForSecondsRealtime(0.25f);
                if (sections != null && sections.TryGetValue(key, out var go) && go != null)
                {
                    sb.AppendLine($"Tab '{key}': active={go.activeSelf}, children={go.transform.childCount}");
                    AuditRootUi(key, go, sb, checkMixedLang: true, expectRu: Loc.IsRu);
                }
                else
                {
                    sb.AppendLine($"Tab '{key}': MISSING");
                }
                yield return CaptureShot(dir, file);
            }

            // Deep check inside Settings: Controls tab + Search filter
            var settingsView = sections != null && sections.TryGetValue("НАСТРОЙКИ", out var setGo) && setGo != null
                ? setGo.GetComponent<CustomSettingsView>() : null;
            if (settingsView != null)
            {
                try
                {
                    var tabField = AccessTools.Field(typeof(CustomSettingsView), "_settingsTab");
                    var rebuildM = AccessTools.Method(typeof(CustomSettingsView), "RebuildList");
                    tabField?.SetValue(settingsView, 1); // Controls
                    rebuildM?.Invoke(settingsView, null);
                }
                catch (Exception ex) { sb.AppendLine($"ERROR opening Settings Controls: {ex.Message}"); }
                yield return new WaitForSecondsRealtime(0.25f);
                AuditRootUi("Settings_Controls", settingsView.gameObject, sb, checkMixedLang: true, expectRu: Loc.IsRu);
                yield return CaptureShot(dir, "09b_settings_controls.png");

                try
                {
                    var tabField = AccessTools.Field(typeof(CustomSettingsView), "_settingsTab");
                    var rebuildM = AccessTools.Method(typeof(CustomSettingsView), "RebuildList");
                    var searchInput = AccessTools.Field(typeof(CustomSettingsView), "_searchInput")?.GetValue(settingsView) as TMP_InputField;
                    tabField?.SetValue(settingsView, 0);
                    rebuildM?.Invoke(settingsView, null);
                    if (searchInput != null) searchInput.text = "FPS";
                }
                catch (Exception ex) { sb.AppendLine($"ERROR testing Settings search: {ex.Message}"); }
                yield return new WaitForSecondsRealtime(0.20f);
                var listCt = AccessTools.Field(typeof(CustomSettingsView), "_listContent")?.GetValue(settingsView) as RectTransform;
                if (listCt != null)
                {
                    int activeRows = 0;
                    for (int i = 0; i < listCt.childCount; i++)
                        if (listCt.GetChild(i).gameObject.activeSelf) activeRows++;
                    sb.AppendLine($"Settings Search 'FPS': visibleRows={activeRows}/{listCt.childCount}");
                }
                yield return CaptureShot(dir, "09c_settings_search_fps.png");

                try
                {
                    var searchInput = AccessTools.Field(typeof(CustomSettingsView), "_searchInput")?.GetValue(settingsView) as TMP_InputField;
                    if (searchInput != null) searchInput.text = "";
                }
                catch { }
            }

            // Test language switch & check Quests + Character
            var origMode = Loc.Mode;
            try
            {
                Loc.Mode = origMode == ModLanguageMode.En ? ModLanguageMode.Ru : ModLanguageMode.En;
            }
            catch (Exception ex) { sb.AppendLine($"ERROR switching language: {ex.Message}"); }
            yield return new WaitForSecondsRealtime(0.30f);

            try { toggleM?.Invoke(ui, new object[] { "КВЕСТЫ" }); }
            catch (Exception ex) { sb.AppendLine($"ERROR opening КВЕСТЫ after lang switch: {ex.Message}"); }
            yield return new WaitForSecondsRealtime(0.25f);
            if (sections != null && sections.TryGetValue("КВЕСТЫ", out var qGo))
                AuditRootUi("КВЕСТЫ_switched", qGo, sb, checkMixedLang: true, expectRu: Loc.IsRu);
            yield return CaptureShot(dir, "10_quests_switched_lang.png");

            // Restore language and verify no stale event exceptions on CharacterView
            try { Loc.Mode = origMode; } catch { }
            yield return new WaitForSecondsRealtime(0.25f);
            try
            {
                toggleM?.Invoke(ui, new object[] { "ПЕРСОНАЖ" });
                CustomDragState.OnRefreshRequested?.Invoke();
            }
            catch (Exception ex) { sb.AppendLine($"ERROR refreshing Character after lang switch: {ex.Message}"); }
            yield return new WaitForSecondsRealtime(0.25f);
            yield return CaptureShot(dir, "11_character_restored.png");

            // Log quick-slot labels (4..0)
            sb.AppendLine($"QuickSlotLabels: 4='{CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item4, "4")}', " +
                          $"5='{CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item5, "5")}', " +
                          $"6='{CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item6, "6")}', " +
                          $"7='{CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item7, "7")}'");

            // Test sortable container window & armor plate inspect window
            try
            {
                var invCtrlDlg = CustomDragState.InvController;
                var stashItemsDlg = invCtrlDlg?.Inventory?.Stash?.Grid?.Items?.Where(x => x != null).ToList();
                if (invCtrlDlg != null && stashItemsDlg != null)
                {
                    var sortCont = stashItemsDlg.OfType<CompoundItem>().FirstOrDefault(c => c.Grids != null && c.Grids.Length > 0 && invCtrlDlg.IsAllowedToSort(c));
                    if (sortCont != null)
                    {
                        CustomInspectWindow.Open(sortCont, ui.transform, null, invCtrlDlg);
                        sb.AppendLine($"Opened Sortable Container: '{Loc.ItemShortName(sortCont)}'");
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine($"ERROR opening Sortable Container: {ex.Message}"); }
            yield return new WaitForSecondsRealtime(0.25f);
            yield return CaptureShot(dir, "12_menu_container_sort.png");
            foreach (var cw in CustomInspectWindow.GetOpenWindows().ToList())
                if (cw != null) UnityEngine.Object.Destroy(cw.gameObject);

            try
            {
                var invCtrlArm = CustomDragState.InvController;
                var eqArm = invCtrlArm?.Inventory?.Equipment;
                Item? armorItem = eqArm?.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem
                                  ?? eqArm?.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem;
                if (invCtrlArm != null && armorItem != null)
                {
                    CustomInspectWindow.Open(armorItem, ui.transform, null, invCtrlArm);
                    sb.AppendLine($"Opened Armor Inspect: '{Loc.ItemShortName(armorItem)}'");
                }
            }
            catch (Exception ex) { sb.AppendLine($"ERROR opening Armor Inspect: {ex.Message}"); }
            yield return new WaitForSecondsRealtime(0.25f);
            yield return CaptureShot(dir, "13_menu_armor_plates.png");
            foreach (var cw in CustomInspectWindow.GetOpenWindows().ToList())
                if (cw != null) UnityEngine.Object.Destroy(cw.gameObject);

            var qc = CustomDragState.QuestController;
            if (qc?.Quests != null)
            {
                int avail = qc.Quests.Count(q => q != null && q.QuestStatus == EQuestStatus.AvailableForStart);
                int started = qc.Quests.Count(q => q != null && q.QuestStatus == EQuestStatus.Started);
                int finish = qc.Quests.Count(q => q != null && q.QuestStatus == EQuestStatus.AvailableForFinish);
                sb.AppendLine($"Quests: Available={avail}, Started={started}, ReadyToFinish={finish}");
            }
            else
            {
                sb.AppendLine("Quests: QuestController is NULL");
            }

            // Safe, non-destructive inventory / trader / hideout / builds simulations
            try
            {
                var invCtrl = CustomDragState.InvController;
                var stash = invCtrl?.Inventory?.Stash;
                if (invCtrl != null && stash?.Grid != null)
                {
                    var items = stash.Grid.Items.Where(x => x != null).ToList();
                    sb.AppendLine($"Stash Items={items.Count}");
                    var sample = items.FirstOrDefault(x => x.CalculateCellSize().X == 1 && x.CalculateCellSize().Y == 1);
                    if (sample != null)
                    {
                        var freeLoc = stash.Grid.FindFreeSpace(sample);
                        if (freeLoc != null)
                        {
                            var moveSim = ItemManipulator.Move(sample, stash.Grid.CreateItemAddress(freeLoc), invCtrl, true);
                            sb.AppendLine($"Sim Move (1x1 '{Loc.ItemShortName(sample)}'): Succeeded={moveSim.Succeeded}");
                        }
                    }
                    var stackable = items.FirstOrDefault(x => x.StackObjectsCount > 1);
                    if (stackable != null)
                    {
                        var freeLoc = stash.Grid.FindFreeSpace(stackable);
                        if (freeLoc != null)
                        {
                            var splitSim = ItemManipulator.SplitMax(stackable, 1, stash.Grid.CreateItemAddress(freeLoc), invCtrl, invCtrl, true);
                            sb.AppendLine($"Sim Split ('{Loc.ItemShortName(stackable)}'): Succeeded={splitSim.Succeeded}");
                        }
                    }
                    var foldableItem = items.FirstOrDefault(x => x is Weapon && ItemManipulator.CanFold(x, out _));
                    if (foldableItem != null && ItemManipulator.CanFold(foldableItem, out var foldComp))
                    {
                        var foldSim = ItemManipulator.Fold(foldComp, !foldComp.Folded, true);
                        sb.AppendLine($"Sim Fold ('{Loc.ItemShortName(foldableItem)}'): Succeeded={foldSim.Succeeded}");
                    }
                    var tradersView = AccessTools.Field(typeof(FastMenuUI), "_customTradersView")?.GetValue(ui) as CustomTradersView;
                    if (tradersView != null && sample != null)
                    {
                        var best = tradersView.GetBestSellOffer(sample);
                        sb.AppendLine($"Sim BestSell ('{Loc.ItemShortName(sample)}'): Trader={(best.Trader != null ? best.Trader.Id : "null")}, Price={best.Amount} {best.Currency}");
                    }
                }
                var sess = CustomDragState.EftSession;
                int areasCnt = sess?.GetHideoutAreasInfo()?.Count() ?? 0;
                int buildsCnt = sess?.WeaponBuildsStorage?.WeaponBuilds?.Count ?? 0;
                sb.AppendLine($"Hideout Areas={areasCnt}, WeaponBuilds={buildsCnt}");
            }
            catch (Exception ex) { sb.AppendLine($"ERROR in safe simulations: {ex.Message}"); }

            Application.logMessageReceived -= OnLog;
            sb.AppendLine($"Runtime Errors/Exceptions during test: {capturedErrors.Count}");
            foreach (var err in capturedErrors.Take(15))
                sb.AppendLine($"  {err}");

            File.WriteAllText(Path.Combine(dir, "report.txt"), sb.ToString(), Encoding.UTF8);
            FastMenuPlugin.Log.LogInfo($"[SelfTest] Deep Menu test finished -> {dir} (errors={capturedErrors.Count})");
            toastM?.Invoke(ui, new object[] { Loc.T("Глубокий автотест меню завершён!", "Deep menu self-test finished!") });
            IsRunning = false;
        }

        private static IEnumerator RunRaidCoroutine(Player mp)
        {
            IsRunning = true;
            string dir = CreateOutDir("raid");
            var sb = new StringBuilder();
            var capturedErrors = new List<string>();
            void OnLog(string cond, string stack, LogType type)
            {
                if (type == LogType.Exception || type == LogType.Error)
                {
                    string firstLine = string.IsNullOrEmpty(stack) ? "" : stack.Split('\n')[0].Trim();
                    capturedErrors.Add($"[{type}] {cond} @ {firstLine}");
                }
            }
            Application.logMessageReceived += OnLog;

            sb.AppendLine($"=== M&IT Deep Raid Self-Test ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
            sb.AppendLine($"Screen: {Screen.width}x{Screen.height}");

            string locId = Singleton<GameWorld>.Instantiated ? (Singleton<GameWorld>.Instance?.LocationId ?? "") : "";
            sb.AppendLine($"LocationId={locId}, PlayerLevel={mp.Profile?.Info?.Level ?? 0}");

            bool origLimbHud = InRaidMinimalHud.ShowAlwaysLimbHud;
            bool origTasksVis = InRaidTasksOverlay.IsUserVisible;
            sb.AppendLine($"Original ShowAlwaysLimbHud={origLimbHud}, TasksVisible={origTasksVis}");

            // Temporarily force both ON for full verification
            InRaidMinimalHud.ShowAlwaysLimbHud = true;
            InRaidTasksOverlay.SetUserVisible(true);

            // Check EFT effect sprites resolution
            string[] effectNames =
            {
                "HeavyBleeding", "LightBleeding", "Fracture", "Pain", "PainKiller", "Tremor",
                "Contusion", "Wound", "Dehydration", "Exhaustion", "TunnelVision", "Intoxication",
                "LethalIntoxication", "StimulatorBuff", "StimulatorDebuff", "ChronicStaminaFatigue",
                "Encumbered", "OverEncumbered", "MildMusclePain", "SevereMusclePain", "Frostbite", "ZombieInfection"
            };
            var missingSprites = effectNames.Where(n => FastMenuWidgets.GetEftEffectSprite(n) == null).ToList();
            sb.AppendLine($"EffectSprites: {effectNames.Length - missingSprites.Count}/{effectNames.Length} OK" +
                          (missingSprites.Count > 0 ? $" | Missing=[{string.Join(", ", missingSprites)}]" : ""));

            // Check quickslot weapon bindings & slots
            var eq = mp.InventoryController?.Inventory?.Equipment;
            if (eq != null)
            {
                foreach (var sl in new[] { EquipmentSlot.Holster, EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Scabbard })
                {
                    var it = eq.GetSlot(sl)?.ContainedItem;
                    sb.AppendLine($"  Slot {sl}: {(it != null ? Loc.ItemShortName(it) : "<empty>")}");
                }
            }
            sb.AppendLine($"  KeyLabels: 1='{CustomQuickSlotsBar.GetGameKeyShortLabel(EFT.InputSystem.EGameKey.SecondaryWeapon, "1")}', " +
                          $"2='{CustomQuickSlotsBar.GetGameKeyShortLabel(EFT.InputSystem.EGameKey.PrimaryWeaponFirst, "2")}', " +
                          $"3='{CustomQuickSlotsBar.GetGameKeyShortLabel(EFT.InputSystem.EGameKey.PrimaryWeaponSecond, "3")}', " +
                          $"Knife='{CustomQuickSlotsBar.GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Knife, "V")}', " +
                          $"4='{CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item4, "4")}', " +
                          $"5='{CustomQuickSlotsBar.ResolveSlotLabel(EBoundItem.Item5, "5")}'");

            var qc = mp.QuestController;
            if (qc?.Quests != null)
            {
                var started = qc.Quests.Where(q => q != null && q.QuestStatus == EQuestStatus.Started).ToList();
                sb.AppendLine($"Active(Started) Quests={started.Count}");
                foreach (var q in started)
                    sb.AppendLine($"  - {q.Id} | {Loc.QuestName(q)} | Template.LocationId='{q.Template?.LocationId}'");
            }

            var hc = mp.HealthController;
            if (hc != null)
            {
                foreach (EBodyPart part in new[] { EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg })
                {
                    var vh = hc.GetBodyPartHealth(part, false);
                    var effs = FastMenuWidgets.GetBodyPartEffectsSummary(hc, part);
                    sb.AppendLine($"  {part}: {vh.Current:0}/{vh.Maximum:0} | Effects=[{string.Join(", ", effs.Select(e => e.RawTypeName))}]");
                }
            }

            // 1. Minimal HUD (inventory closed, forced ON)
            yield return new WaitForSecondsRealtime(0.25f);
            var minHud = UnityEngine.Object.FindObjectOfType<InRaidMinimalHud>();
            if (minHud != null) AuditRootUi("MinimalHud", minHud.gameObject, sb);
            yield return CaptureShot(dir, "01_raid_minimal_hud.png");

            // 2. Open inventory HUD + Tasks overlay
            bool openedHere = false;
            if (!InRaidInventoryHUD.IsOpen)
            {
                openedHere = true;
                try { InRaidInventoryHUD.Show(hc, mp.InventoryController, null, qc); }
                catch (Exception ex) { sb.AppendLine($"ERROR opening InRaidInventoryHUD: {ex.Message}"); }
            }
            yield return new WaitForSecondsRealtime(0.40f);
            var invHud = UnityEngine.Object.FindObjectOfType<InRaidInventoryHUD>();
            if (invHud != null) AuditRootUi("RaidInventory", invHud.gameObject, sb);
            var tasksOv = UnityEngine.Object.FindObjectOfType<InRaidTasksOverlay>();
            if (tasksOv != null)
            {
                AuditRootUi("TasksOverlay", tasksOv.gameObject, sb);
                var ctRt = AccessTools.Field(typeof(InRaidTasksOverlay), "_contentRt")?.GetValue(tasksOv) as RectTransform;
                sb.AppendLine($"TasksOverlay rendered lines={ctRt?.childCount ?? -1}");
            }
            var exfils = UnityEngine.Object.FindObjectsOfType<EFT.Interactive.ExfiltrationPoint>();
            sb.AppendLine($"ExfiltrationPoints on map={exfils?.Length ?? 0}");
            yield return CaptureShot(dir, "02_raid_inventory_tasks.png");

            // 3. Open 3D character preview (transparent)
            GameObject? char3d = null;
            try
            {
                if (invHud != null && mp.Profile != null && mp.InventoryController != null)
                    char3d = FastMenuWidgetsHelper.OpenFullscreenCharacter3D(mp.Profile, mp.InventoryController, invHud.transform, null, transparentBg: true);
            }
            catch (Exception ex) { sb.AppendLine($"ERROR opening 3D char: {ex.Message}"); }
            yield return new WaitForSecondsRealtime(1.2f);
            var cam3d = UnityEngine.Object.FindObjectsOfType<Camera>().LastOrDefault(c => c != null && c.name == "FastMenu_Char3DCam");
            if (cam3d != null)
                sb.AppendLine($"3D Cam: clearFlags={cam3d.clearFlags}, targetTex={(cam3d.targetTexture == null ? "null(direct)" : cam3d.targetTexture.name)}, depth={cam3d.depth}, cullingMask={cam3d.cullingMask}");
            yield return CaptureShot(dir, "03_raid_3d_char.png");
            if (char3d != null) UnityEngine.Object.Destroy(char3d);

            // 4. Test container/armor inspect window in raid
            try
            {
                var eqRaid = mp.InventoryController?.Inventory?.Equipment;
                Item? raidCont = eqRaid?.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem
                                 ?? eqRaid?.GetSlot(EquipmentSlot.Backpack)?.ContainedItem
                                 ?? eqRaid?.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem;
                if (invHud != null && raidCont != null && mp.InventoryController != null)
                {
                    CustomInspectWindow.Open(raidCont, invHud.transform, null, mp.InventoryController);
                    sb.AppendLine($"Raid Inspect Opened: '{Loc.ItemShortName(raidCont)}'");
                }
            }
            catch (Exception ex) { sb.AppendLine($"ERROR opening Raid Inspect: {ex.Message}"); }
            yield return new WaitForSecondsRealtime(0.25f);
            yield return CaptureShot(dir, "04_raid_inspect.png");
            foreach (var cw in CustomInspectWindow.GetOpenWindows().ToList())
                if (cw != null) UnityEngine.Object.Destroy(cw.gameObject);

            if (openedHere && InRaidInventoryHUD.IsOpen)
                InRaidInventoryHUD.CloseHUD();

            // Restore user toggles
            InRaidMinimalHud.ShowAlwaysLimbHud = origLimbHud;
            InRaidTasksOverlay.SetUserVisible(origTasksVis);

            Application.logMessageReceived -= OnLog;
            sb.AppendLine($"Runtime Errors/Exceptions during test: {capturedErrors.Count}");
            foreach (var err in capturedErrors.Take(15))
                sb.AppendLine($"  {err}");

            File.WriteAllText(Path.Combine(dir, "report.txt"), sb.ToString(), Encoding.UTF8);
            FastMenuPlugin.Log.LogInfo($"[SelfTest] Deep Raid test finished -> {dir} (errors={capturedErrors.Count})");
            IsRunning = false;
        }
    }
}
