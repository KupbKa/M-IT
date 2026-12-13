using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EFT;
using EFT.Counters;
using EFT.InventoryLogic;
using EFT.Quests;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomCharacterSubViews : MonoBehaviour
    {
        private InventoryController? _invController;
        private Profile? _profile;
        private TMP_FontAsset? _font;
        private Action? _onReturnToGear;

        private string _activeSubTab = "ОБЩЕЕ"; // "ОБЩЕЕ", "ОДЕЖДА", "УМЕНИЯ", "ПРЕСТИЖ"
        private readonly Dictionary<string, Image> _subTabBtnImgs = new();
        private RectTransform _contentHost = null!;

        // Overall tab state
        private int _overallSideMode; // 0 = Overall, 1 = PMC, 2 = Scav
        private bool _overallShowAchievements;

        // Skills tab state
        private bool _showMastering;
        private int _skillCategoryFilter = -1; // -1 = All

        // Prestige tab state
        private int _selectedPrestigeLevel = 1;
        private int _selectedPrestigeRewardIdx;
        private GameObject? _prestigeConfirmPopup;

        // Clothing tab state
        private GameObject? _clothingDropdownPopup;
        private readonly HashSet<string> _sessionBoughtSuiteIds = new(StringComparer.OrdinalIgnoreCase);
        private bool _syncedCustomizationsOnce;
        private Transform? _clothingModelHost;
        private Profile? _clothingProf;
        private MongoID? _clothingPreviewBody;
        private MongoID? _clothingPreviewFeet;
        private GameObject? _clothingPreviewHint;
        private Button? _clothingPreviewResetBtn;
        private bool _clothingPreviewLoading;
        private bool _clothingPreviewPending;

        private void Update()
        {
            if (_clothingDropdownPopup != null && _clothingDropdownPopup.activeSelf &&
                (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            {
                var rt = _clothingDropdownPopup.GetComponent<RectTransform>();
                if (rt != null && !RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition, null))
                {
                    Destroy(_clothingDropdownPopup);
                    _clothingDropdownPopup = null;
                }
            }
        }

        public void Init(InventoryController? invController, Profile? profile, TMP_FontAsset? font, Action onReturnToGear)
        {
            _invController = invController;
            _profile = profile;
            _font = font;
            _onReturnToGear = onReturnToGear;
            BuildShell();
        }

        public void Rebind(InventoryController? invController, Profile? profile)
        {
            _invController = invController;
            _profile = profile;
            if (gameObject.activeInHierarchy)
                RebuildActiveTab();
        }

        public void ShowTab(string tabName)
        {
            _activeSubTab = tabName;
            gameObject.SetActive(true);
            UpdateTabHighlights();
            RebuildActiveTab();
        }

        private void BuildShell()
        {
            var topBar = FastMenuWidgets.CreatePanel("SubViewsTopBar", transform,
                new Vector2(0.005f, 0.942f), new Vector2(0.995f, 0.993f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            var backBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("← СНАРЯЖЕНИЕ", "← GEAR"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    gameObject.SetActive(false);
                    _onReturnToGear?.Invoke();
                });
            var brt = backBtn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.008f, 0.12f);
            brt.anchorMax = new Vector2(0.148f, 0.88f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;

            string[] tabs = { "ОБЩЕЕ", "ОДЕЖДА", "УМЕНИЯ", "ПРЕСТИЖ" };
            float x = 0.156f;
            foreach (var t in tabs)
            {
                string captured = t;
                string btnLabel = captured switch
                {
                    "ОБЩЕЕ" => Loc.Eft("OVERALL"),
                    "ОДЕЖДА" => Loc.Eft("SERVICES"),
                    "УМЕНИЯ" => Loc.Eft("SKILLS"),
                    "ПРЕСТИЖ" => Loc.Eft("PRESTIGE", "ПРЕСТИЖ", "PRESTIGE"),
                    _ => captured
                };
                var btn = FastMenuWidgets.CreateButton(topBar.transform, _font, btnLabel, 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                    {
                        if (_activeSubTab == captured)
                        {
                            gameObject.SetActive(false);
                            _onReturnToGear?.Invoke();
                            return;
                        }
                        ShowTab(captured);
                    });
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(x, 0.12f);
                rt.anchorMax = new Vector2(x + 0.115f, 0.88f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                _subTabBtnImgs[t] = btn.GetComponent<Image>();
                x += 0.122f;
            }

            var hostGo = FastMenuWidgets.CreateRect("SubViewsContentHost", transform,
                new Vector2(0.005f, 0.008f), new Vector2(0.995f, 0.936f), Color.clear);
            _contentHost = hostGo.GetComponent<RectTransform>();
        }

        private void UpdateTabHighlights()
        {
            foreach (var kv in _subTabBtnImgs)
            {
                kv.Value.color = kv.Key == _activeSubTab ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
            }
        }

        public void RebuildActiveTab()
        {
            if (_contentHost == null) return;
            if (_clothingModelHost != null)
            {
                for (int i = _clothingModelHost.childCount - 1; i >= 0; i--)
                {
                    var ch = _clothingModelHost.GetChild(i).gameObject;
                    if (ch == null) continue;
                    ch.GetComponent<CharPreview3DRotator>()?.DisposeImmediate();
                    DestroyImmediate(ch);
                }
                _clothingModelHost = null;
            }
            for (int i = _contentHost.childCount - 1; i >= 0; i--)
                Destroy(_contentHost.GetChild(i).gameObject);

            switch (_activeSubTab)
            {
                case "ОБЩЕЕ":
                    BuildOverallAndAchievementsTab();
                    break;
                case "ОДЕЖДА":
                    BuildClothingTab();
                    break;
                case "УМЕНИЯ":
                    BuildSkillsTab();
                    break;
                case "ПРЕСТИЖ":
                    BuildPrestigeTab();
                    break;
            }
        }

        // =====================================================================
        // 1. ОБЩЕЕ + ДОСТИЖЕНИЯ (Images 2 & 4)
        // =====================================================================
        private void BuildOverallAndAchievementsTab()
        {
            var prof = GetDisplayProfile();
            if (prof == null) return;

            var counters = prof.EftStats?.OverallCounters;
            long raids = GetSessionCounter(counters, "Sessions");
            long survived = GetSessionCounter(counters, "ExitStatus", "Survived");
            long kills = GetSessionCounter(counters, "Kills");
            long deaths = GetSessionCounter(counters, "ExitStatus", "Killed");
            long mia = GetSessionCounter(counters, "ExitStatus", "MissingInAction");
            long left = GetSessionCounter(counters, "ExitStatus", "Left");
            long runThrough = GetSessionCounter(counters, "ExitStatus", "Runner");
            int srPct = raids > 0 ? (int)Math.Round(100.0 * survived / raids) : 0;
            int lrPct = raids > 0 ? (int)Math.Round(100.0 * left / raids) : 0;
            string kdStr = deaths > 0 ? ((double)kills / deaths).ToString("0.00", CultureInfo.InvariantCulture) : (kills > 0 ? kills.ToString() : "-");

            var rightCol = FastMenuWidgets.CreatePanel("OverallRightPanel", _contentHost,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Color(0.035f, 0.04f, 0.045f, 0.96f), FastMenuWidgets.BorderOlive);

            var topSwitchBar = FastMenuWidgets.CreateRect("OverallTopSwitch", rightCol.transform,
                new Vector2(0.015f, 0.925f), new Vector2(0.985f, 0.985f), Color.clear);

            (int mode, string lbl)[] sideModes =
            {
                (0, Loc.Eft("OVERALL")),
                (1, Loc.Eft("PMC", "ЧВК", "PMC").ToUpperInvariant()),
                (2, Loc.Eft("Savage", "ДИКИЙ", "SCAV").ToUpperInvariant())
            };
            float sx = 0f;
            foreach (var (m, lbl) in sideModes)
            {
                int capturedM = m;
                bool active = !_overallShowAchievements && _overallSideMode == capturedM;
                var b = FastMenuWidgets.CreateButton(topSwitchBar.transform, _font, lbl, 12f,
                    active ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        _overallSideMode = capturedM;
                        _overallShowAchievements = false;
                        RebuildActiveTab();
                    });
                var brt = b.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(sx, 0.08f);
                brt.anchorMax = new Vector2(sx + 0.18f, 0.92f);
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
                sx += 0.19f;
            }

            _overallShowAchievements = false;

            // Summary KPI grid (2 rows x 7 columns, 0.68 .. 0.91 Y)
            var kpiPanel = FastMenuWidgets.CreatePanel("KpiGrid", rightCol.transform,
                new Vector2(0.015f, 0.68f), new Vector2(0.985f, 0.915f),
                new Color(0.05f, 0.055f, 0.065f, 0.9f), FastMenuWidgets.BorderOlive);

            long totalInGameSec = prof.EftStats?.TotalInGameTime ?? 0;
            var onlSpan = TimeSpan.FromSeconds(Math.Max(0, totalInGameSec));
            string onlText = Loc.T($"{(int)onlSpan.TotalHours}ч{onlSpan.Minutes:D2}мин", $"{(int)onlSpan.TotalHours}h{onlSpan.Minutes:D2}m");

            long regDateUnix = prof.Info?.RegistrationDate ?? 0;
            var accAgeSpan = regDateUnix > 0
                ? TimeSpan.FromSeconds(Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - regDateUnix))
                : TimeSpan.Zero;
            string accAgeText = accAgeSpan.TotalDays >= 1
                ? Loc.T($"{(int)accAgeSpan.TotalDays}д {accAgeSpan.Hours}ч", $"{(int)accAgeSpan.TotalDays}d {accAgeSpan.Hours}h")
                : Loc.T($"{(int)accAgeSpan.TotalHours}ч{onlSpan.Minutes:D2}мин", $"{(int)accAgeSpan.TotalHours}h{onlSpan.Minutes:D2}m");

            long avgLifeSec = raids > 0 ? (totalInGameSec / Math.Max(1, raids)) : 0;
            var avgLifeSpan = TimeSpan.FromSeconds(Math.Min(3599, Math.Max(0, avgLifeSec)));
            string avgLifeStr = $"{avgLifeSpan.Minutes:D2}:{avgLifeSpan.Seconds:D2}";
            long longestStreak = GetSessionCounter(counters, "LongestWinStreak");

            (string Val, string Label, Color Col)[] kpis =
            {
                (raids.ToString(), Loc.Eft("(R) Raids"), FastMenuWidgets.TextBeige),
                (survived.ToString(), Loc.Eft("(S) Survived"), FastMenuWidgets.TextGreen),
                (deaths.ToString(), Loc.Eft("KIA"), new Color(0.90f, 0.35f, 0.32f, 1f)),
                (mia.ToString(), Loc.Eft("MIA"), new Color(0.85f, 0.45f, 0.35f, 1f)),
                (left.ToString(), Loc.Eft("(L) AWOL"), new Color(0.90f, 0.60f, 0.25f, 1f)),
                (kills.ToString(), Loc.Eft("(K) Kills"), FastMenuWidgets.TextBeige),
                (onlText, Loc.Eft("Online"), FastMenuWidgets.TextGold),
                (runThrough.ToString(), Loc.Eft("(RT) Runs"), FastMenuWidgets.TextBeige),
                ($"{srPct} %", Loc.Eft("(S/R) Survival rate"), FastMenuWidgets.TextGreen),
                (avgLifeStr, Loc.Eft("Average lifetime"), FastMenuWidgets.TextBeige),
                (longestStreak.ToString(), Loc.T("Макс. выжив. подряд", "Longest win streak"), FastMenuWidgets.TextGold),
                ($"{lrPct} %", Loc.Eft("(LR) Leave rate"), FastMenuWidgets.TextBeige),
                (kdStr, "(K/D)", FastMenuWidgets.TextGold),
                (accAgeText, Loc.Eft("Overall lifetime"), FastMenuWidgets.TextBeige)
            };

            for (int idx = 0; idx < kpis.Length; idx++)
            {
                int row = idx / 7;
                int col = idx % 7;
                float cx0 = col / 7f;
                float cx1 = (col + 1) / 7f;
                float cy0 = row == 0 ? 0.50f : 0.02f;
                float cy1 = row == 0 ? 0.98f : 0.48f;
                var cell = FastMenuWidgets.CreateRect($"KPI_{idx}", kpiPanel.transform,
                    new Vector2(cx0, cy0), new Vector2(cx1, cy1), Color.clear);
                FastMenuWidgets.CreateText(cell.transform, _font, kpis[idx].Val, 15f,
                    new Vector2(0.03f, 0.42f), new Vector2(0.97f, 0.96f),
                    TextAlignmentOptions.Center, kpis[idx].Col);
                FastMenuWidgets.CreateText(cell.transform, _font, kpis[idx].Label, 12f,
                    new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.42f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
            }

            // Bottom scrollable statistics tables + compact achievements summary (0.015 .. 0.985 X, 0.015 .. 0.665 Y)
            var statsPanel = FastMenuWidgets.CreatePanel("DetailedStatsScrollPanel", rightCol.transform,
                new Vector2(0.015f, 0.015f), new Vector2(0.985f, 0.665f),
                new Color(0.045f, 0.05f, 0.058f, 0.92f), FastMenuWidgets.BorderOlive);
            var (_, sContent) = FastMenuWidgets.CreateVerticalScroll(statsPanel.transform, "StatsScroll");
            var vlg = sContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 14, 6, 8);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            sContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            string regDateStr = regDateUnix > 0
                ? DateTimeOffset.FromUnixTimeSeconds(regDateUnix).ToLocalTime().ToString("dd.MM.yyyy")
                : DateTime.Now.ToString("dd.MM.yyyy");
            long lastSessUnix = prof.EftStats?.LastSessionDate ?? 0;
            string lastSessStr = lastSessUnix > 0
                ? DateTimeOffset.FromUnixTimeSeconds(lastSessUnix).ToLocalTime().ToString("dd.MM.yyyy")
                : DateTime.Now.ToString("dd.MM.yyyy");

            long stashValue = EstimateTotalStashValue(prof);
            long expKill = GetSessionCounter(counters, "ExpKill");
            long expLoot = GetSessionCounter(counters, "ExpLooting");
            long expHeal = GetSessionCounter(counters, "ExpHeal");
            long expExit = GetSessionCounter(counters, "ExpExitStatus");
            long curStreak = GetSessionCounter(counters, "CurrentWinStreak");

            AddStatSectionHeader(sContent, Loc.T("ПОСЛЕДНИЕ РЕЙДЫ (СТАТИСТИКА)", "RECENT RAIDS (STATS)"));
            if (FastMenuUI.PostRaidStats.Count == 0)
            {
                AddStatRow(sContent, Loc.T("Нет завершённых рейдов", "No completed raids"), "—");
            }
            else
            {
                for (int rIdx = 0; rIdx < FastMenuUI.PostRaidStats.Count; rIdx++)
                {
                    var rs = FastMenuUI.PostRaidStats[rIdx];
                    string leftLbl = $"{rIdx + 1}. [{rs.DateStr}] {rs.MapName} — <color={rs.StatusColorHex}>{rs.StatusText}</color> ({rs.DurationStr})";
                    string rightVal = Loc.T($"Уб.: {rs.Kills} (гол.: {rs.Headshots}) | Урон: {rs.Damage:N0} | Доб.: {rs.Looted} | Опыт: {rs.Exp:N0}  ▸", $"K: {rs.Kills} (HS: {rs.Headshots}) | Dmg: {rs.Damage:N0} | Loot: {rs.Looted} | XP: {rs.Exp:N0}  ▸");
                    var rowBtn = FastMenuWidgets.CreateButton(sContent, _font, "", 12f,
                        new Color(0.08f, 0.088f, 0.10f, 0.96f), FastMenuWidgets.TextBeige, () => ShowPostRaidDetailPopup(rs));
                    var rle = rowBtn.gameObject.AddComponent<LayoutElement>();
                    rle.preferredHeight = 26f;
                    rle.minHeight = 26f;
                    FastMenuWidgets.CreateText(rowBtn.transform, _font, leftLbl, 12f,
                        new Vector2(0.015f, 0f), new Vector2(0.55f, 1f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                    FastMenuWidgets.CreateText(rowBtn.transform, _font, rightVal, 12f,
                        new Vector2(0.55f, 0f), new Vector2(0.985f, 1f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
                }
            }

            AddStatSectionHeader(sContent, $"⚓ {Loc.Eft("Tutorial_TabOverall_Title")}");
            AddStatRow(sContent, Loc.Eft("registrationDate"), regDateStr);
            AddStatRow(sContent, Loc.Eft("lastSession"), lastSessStr);
            AddStatRow(sContent, Loc.Eft("survClass"), (prof.EftStats?.SurvivorClass.ToString() ?? "Unknown").Localized());
            AddStatRow(sContent, Loc.Eft("expKill"), expKill.ToString("N0"));
            AddStatRow(sContent, Loc.Eft("expLoot"), expLoot.ToString("N0"));
            AddStatRow(sContent, Loc.Eft("expHeal"), expHeal.ToString("N0"));
            AddStatRow(sContent, Loc.Eft("expSurvive"), expExit.ToString("N0"));
            AddStatRow(sContent, Loc.Eft("maxWinStreak"), longestStreak.ToString());
            AddStatRow(sContent, Loc.Eft("arena/career/commonStats/currentWinStreak"), curStreak.ToString());
            AddStatRow(sContent, Loc.Eft("CommonValue"), $"{stashValue:N0} ₽");

            AddStatSectionHeader(sContent, $"✱ {Loc.Eft("Health and physical condition")}");
            long bloodLoss = GetSessionCounter(counters, "BloodLoss");
            long bodyPartsLost = GetSessionCounter(counters, "BodyPartsDestroyed");
            long healHp = GetSessionCounter(counters, "HealthGain");
            long fractures = GetSessionCounter(counters, "Fractures");
            long contusions = GetSessionCounter(counters, "Contusions");
            long dehydrations = GetSessionCounter(counters, "Dehydrations");
            long exhaustions = GetSessionCounter(counters, "Exhaustions");
            long drinks = GetSessionCounter(counters, "Drinks");
            long food = GetSessionCounter(counters, "Food");
            long meds = GetSessionCounter(counters, "Medkits");
            AddStatRow(sContent, Loc.Eft("bloodLost"), $"{(bloodLoss / 100.0):0.00} {Loc.Eft("UI/ProfileStats/Liters")}");
            AddStatRow(sContent, Loc.Eft("bodypartsLost"), bodyPartsLost.ToString());
            AddStatRow(sContent, Loc.Eft("hpHealed"), healHp.ToString("N0"));
            AddStatRow(sContent, Loc.Eft("fractures"), fractures.ToString());
            AddStatRow(sContent, Loc.Eft("contusions"), contusions.ToString());
            AddStatRow(sContent, Loc.Eft("dehydrations"), dehydrations.ToString());
            AddStatRow(sContent, Loc.Eft("exhaustions"), exhaustions.ToString());
            AddStatRow(sContent, Loc.Eft("drinksUsed"), drinks.ToString());
            AddStatRow(sContent, Loc.Eft("foodUsed"), food.ToString());
            AddStatRow(sContent, Loc.Eft("medicineUsed"), meds.ToString());

            AddStatSectionHeader(sContent, $"✋ {Loc.Eft("LootingCategory")}");
            long pedometer = GetSessionCounter(counters, "Pedometer");
            long roublesFound = GetSessionCounter(counters, "Money", "RUB");
            long itemsLooted = GetSessionCounter(counters, "LootItem");
            long bodiesSearched = GetSessionCounter(counters, "BodiesLooted");
            long safesSearched = GetSessionCounter(counters, "SafeLooted");
            AddStatRow(sContent, Loc.Eft("kmTraveled"), $"{(pedometer / 1000.0):0.000}");
            AddStatRow(sContent, Loc.T("Найдено рублей", "Roubles found"), roublesFound.ToString("N0"));
            AddStatRow(sContent, Loc.T("Предметов найдено", "Items looted"), itemsLooted.ToString("N0"));
            AddStatRow(sContent, Loc.Eft("bodiesLooted"), bodiesSearched.ToString("N0"));
            AddStatRow(sContent, Loc.T("Сейфов обыскано", "Safes searched"), safesSearched.ToString("N0"));

            AddStatSectionHeader(sContent, $"⚔ {Loc.Eft("BattleCategory")}");
            long bodyDmg = GetSessionCounter(counters, "CauseBodyDamage");
            long armorDmg = GetSessionCounter(counters, "CauseArmorDamage");
            long headshots = GetSessionCounter(counters, "HeadShots");
            long ammoUsed = GetSessionCounter(counters, "AmmoUsed");
            long ammoReached = GetSessionCounter(counters, "AmmoReached");
            AddStatRow(sContent, Loc.Eft("damAppliedBody"), (bodyDmg / 100).ToString("N0"));
            AddStatRow(sContent, Loc.T("Урон поглощённый бронёй", "Damage absorbed by armor"), (armorDmg / 100).ToString("N0"));
            AddStatRow(sContent, Loc.Eft("headshots"), headshots.ToString("N0"));
            AddStatRow(sContent, Loc.T("Выстрелов произведено", "Shots fired"), ammoUsed.ToString("N0"));
            AddStatRow(sContent, Loc.T("Попаданий", "Hits"), ammoReached.ToString("N0"));

            // Compact Achievements section right inside Overall scroll + button to open full view
            AddStatSectionHeader(sContent, $"🏆 {Loc.Eft("Achievements/Tab/YourAchievements")}");
            AppendAchievementsItems(sContent, prof);
        }

        private void AppendAchievementsItems(RectTransform container, Profile prof)
        {
            var unlockedDict = prof.AchievementsData;
            int unlockedCount = unlockedDict?.Count ?? 0;

            var achBook = CustomDragState.AchievementsController?.AchievementsBook
                          ?? CustomDragState.AchievementsController?.ConditionalBook;
            var allAch = achBook != null ? achBook.Cast<EFT.Achievements.Achievement>().Where(a => a != null).ToList() : new List<EFT.Achievements.Achievement>();

            int totalCount = Math.Max(allAch.Count, Math.Max(unlockedCount, 71));
            int pct = totalCount > 0 ? (int)Math.Round(100.0 * unlockedCount / totalCount) : 0;

            int commonUnlocked = 0, rareUnlocked = 0, legendaryUnlocked = 0;
            foreach (var a in allAch)
            {
                bool isUnl = (unlockedDict != null && unlockedDict.ContainsKey(a.Id)) || a.QuestStatus == EQuestStatus.Success;
                if (!isUnl) continue;
                var rar = a.Template?.Rarity ?? EAchievementRarity.Common;
                if (rar == EAchievementRarity.Legendary) legendaryUnlocked++;
                else if (rar == EAchievementRarity.Rare) rareUnlocked++;
                else commonUnlocked++;
            }
            if (allAch.Count == 0 && unlockedCount > 0) commonUnlocked = unlockedCount;

            var summaryCard = FastMenuWidgets.CreatePanel("AchSummaryHeader", container, Vector2.zero, Vector2.one,
                new Color(0.07f, 0.08f, 0.09f, 0.96f), FastMenuWidgets.BorderOlive);
            var sle = summaryCard.AddComponent<LayoutElement>();
            sle.preferredHeight = 56f;
            sle.minHeight = 56f;

            FastMenuWidgets.CreateText(summaryCard.transform, _font,
                Loc.T($"<size=14><color=#E8E2D0>Ваши достижения</color></size>\n<color=#9E9888>Получено {unlockedCount} из {totalCount} достижений ({pct}%)</color>", $"<size=14><color=#E8E2D0>Your achievements</color></size>\n<color=#9E9888>Unlocked {unlockedCount} of {totalCount} achievements ({pct}%)</color>"), 11f,
                new Vector2(0.02f, 0.30f), new Vector2(0.62f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            FastMenuWidgets.CreateText(summaryCard.transform, _font, $"{unlockedCount}<size=15><color=#9E9888>/{totalCount}</color></size>", 22f,
                new Vector2(0.63f, 0.25f), new Vector2(0.78f, 0.95f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            FastMenuWidgets.CreateText(summaryCard.transform, _font,
                $"{Loc.Eft("Achievements/Tab/CommonRarity")} - {commonUnlocked}\n{Loc.Eft("Achievements/Tab/RareRarity")} - {rareUnlocked}\n{Loc.Eft("Achievements/Tab/LegendaryRarity")} - {legendaryUnlocked}", 9.5f,
                new Vector2(0.79f, 0.12f), new Vector2(0.98f, 0.94f),
                TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextDim);

            var barBg = FastMenuWidgets.CreateRect("ProgBg", summaryCard.transform,
                new Vector2(0.02f, 0.10f), new Vector2(0.76f, 0.22f), new Color(0.14f, 0.15f, 0.17f, 1f));
            FastMenuWidgets.CreateRect("ProgFill", barBg.transform,
                Vector2.zero, new Vector2(Mathf.Clamp01((float)unlockedCount / Math.Max(1, totalCount)), 1f), FastMenuWidgets.TextGold);

            if (allAch.Count > 0)
            {
                var ordered = allAch
                    .OrderByDescending(a => (unlockedDict != null && unlockedDict.ContainsKey(a.Id)) || a.QuestStatus == EQuestStatus.Success)
                    .ThenBy(a => a.Template?.Index ?? 0)
                    .ToList();

                foreach (var ach in ordered)
                {
                    int unlockUnix = 0;
                    bool isDone = (unlockedDict != null && unlockedDict.TryGetValue(ach.Id, out unlockUnix)) || ach.QuestStatus == EQuestStatus.Success;
                    string title = Loc.TryEftRaw($"{ach.Id} name", out var achT)
                        ? achT
                        : (!string.IsNullOrEmpty(ach.Template?.Title) ? Loc.Key(ach.Template.Title) : Loc.Key($"{ach.Id} name"));
                    string desc = Loc.TryEftRaw($"{ach.Id} description", out var achD)
                        ? achD
                        : (!string.IsNullOrEmpty(ach.Template?.Description) ? Loc.Key(ach.Template.Description) : Loc.Key($"{ach.Id} description"));
                    var rar = ach.Template?.Rarity ?? EAchievementRarity.Common;
                    Color rarCol = rar == EAchievementRarity.Legendary ? new Color(0.95f, 0.65f, 0.20f, 1f)
                                 : rar == EAchievementRarity.Rare ? new Color(0.45f, 0.68f, 0.95f, 1f)
                                 : FastMenuWidgets.BorderOlive;

                    var row = FastMenuWidgets.CreatePanel($"Ach_{ach.Id}", container, Vector2.zero, Vector2.one,
                        isDone ? new Color(0.09f, 0.11f, 0.10f, 0.95f) : new Color(0.06f, 0.065f, 0.075f, 0.90f),
                        isDone ? FastMenuWidgets.TextGold : rarCol);
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = 56f;
                    rle.minHeight = 56f;

                    var badge = FastMenuWidgets.CreatePanel("HexBadge", row.transform,
                        new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                        new Color(0.12f, 0.13f, 0.15f, 1f), rarCol);
                    var brt = badge.GetComponent<RectTransform>();
                    brt.pivot = new Vector2(0f, 0.5f);
                    brt.anchoredPosition = new Vector2(8f, 0f);
                    brt.sizeDelta = new Vector2(46f, 46f);
                    var ic = FastMenuWidgets.CreateRect("Icon", badge.transform, new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.94f), Color.white);
                    var img = ic.GetComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    var fallbackSym = FastMenuWidgets.CreateText(badge.transform, _font, isDone ? "★" : "◆", 16f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, isDone ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim);
                    BindAchievementIconAsync(ach, img, fallbackSym);

                    var achTxt = FastMenuWidgets.CreateText(row.transform, _font,
                        $"<size=12.5><color={(isDone ? "#E8E2D0" : "#B0ACA0")}>{title}</color></size>\n<size=12><color=#88847A>{desc}</color></size>", 12f,
                        new Vector2(0f, 0.28f), new Vector2(0.75f, 0.94f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                    achTxt.rectTransform.offsetMin = new Vector2(62f, 0f);

                    // Condition progress bar if available
                    double curProg = 0, maxProg = 0;
                    if (ach.Conditions != null && ach.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var cList) && cList != null && cList.Count > 0)
                    {
                        var firstCond = cList[0];
                        if (firstCond != null)
                        {
                            maxProg = firstCond.value;
                            curProg = isDone ? maxProg : (ach.ProgressCheckers != null && ach.ProgressCheckers.TryGetValue(firstCond, out var chk) ? chk.CurrentValue : 0);
                        }
                    }
                    if (maxProg > 1)
                    {
                        var pBg = FastMenuWidgets.CreateRect("CondBarBg", row.transform,
                            new Vector2(0f, 0.08f), new Vector2(0.58f, 0.24f), new Color(0.12f, 0.13f, 0.14f, 1f));
                        pBg.GetComponent<RectTransform>().offsetMin = new Vector2(62f, 0f);
                        float fillRatio = Mathf.Clamp01((float)(curProg / maxProg));
                        FastMenuWidgets.CreateRect("CondBarFill", pBg.transform,
                            Vector2.zero, new Vector2(fillRatio, 1f), isDone ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold);
                        FastMenuWidgets.CreateText(pBg.transform, _font, $"{curProg:0}/{maxProg:0}", 12f,
                            Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
                    }

                    string dateText = isDone
                        ? (unlockUnix > 0 ? DateTimeOffset.FromUnixTimeSeconds(unlockUnix).ToLocalTime().ToString("dd.MM.yyyy HH:mm") : Loc.T("Получено", "Unlocked"))
                        : Loc.T("Ещё не получено", "Not unlocked yet");
                    FastMenuWidgets.CreateText(row.transform, _font, dateText, 12f,
                        new Vector2(0.76f, 0.10f), new Vector2(0.98f, 0.90f),
                        TextAlignmentOptions.MidlineRight, isDone ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim);
                }
            }
            else if (unlockedDict != null && unlockedDict.Count > 0)
            {
                foreach (var kv in unlockedDict)
                {
                    var row = FastMenuWidgets.CreatePanel($"Ach_{kv.Key}", container, Vector2.zero, Vector2.one,
                        new Color(0.09f, 0.11f, 0.10f, 0.95f), FastMenuWidgets.TextGold);
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = 46f;
                    rle.minHeight = 46f;

                    string title = Loc.Key($"{kv.Key} name");
                    string desc = Loc.Key($"{kv.Key} description");
                    FastMenuWidgets.CreateText(row.transform, _font, $"★ {title}\n<size=12><color=#88847A>{desc}</color></size>", 12f,
                        new Vector2(0.02f, 0.08f), new Vector2(0.74f, 0.92f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                    string dt = kv.Value > 0 ? DateTimeOffset.FromUnixTimeSeconds(kv.Value).ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "Получено";
                    FastMenuWidgets.CreateText(row.transform, _font, dt, 12f,
                        new Vector2(0.75f, 0.08f), new Vector2(0.98f, 0.92f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
                }
            }
        }

        private static async void BindAchievementIconAsync(EFT.Achievements.Achievement ach, Image targetImg, TextMeshProUGUI? fallbackTxt)
        {
            if (ach == null || targetImg == null) return;
            var sp = ach.Sprite ?? ach.Template?.Sprite;
            if (sp != null)
            {
                targetImg.sprite = sp;
                targetImg.gameObject.SetActive(true);
                if (fallbackTxt != null) fallbackTxt.gameObject.SetActive(false);
                return;
            }
            targetImg.gameObject.SetActive(false);
            if (CustomDragState.EftSession is not EFT.IImageLoader imgLoader) return;
            try
            {
                await ach.LoadSprite(imgLoader);
                sp = ach.Sprite ?? ach.Template?.Sprite;
                if (sp == null && ach.Template != null)
                {
                    await ach.Template.LoadIconSprite(imgLoader);
                    sp = ach.Template.Sprite ?? ach.Sprite;
                }
                if (sp != null && targetImg != null)
                {
                    targetImg.sprite = sp;
                    targetImg.gameObject.SetActive(true);
                    if (fallbackTxt != null) fallbackTxt.gameObject.SetActive(false);
                }
            }
            catch { }
        }

        private void AddStatSectionHeader(RectTransform parent, string title) =>
            AddStatSectionHeader(parent, _font, title);

        private static void AddStatSectionHeader(RectTransform parent, TMP_FontAsset? font, string title)
        {
            var row = FastMenuWidgets.CreatePanel($"Hdr_{title}", parent, Vector2.zero, Vector2.one,
                new Color(0.10f, 0.11f, 0.13f, 0.95f), FastMenuWidgets.BorderOlive);
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 26f;
            le.minHeight = 26f;
            FastMenuWidgets.CreateText(row.transform, font, title, 12f,
                new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
        }

        private void AddStatRow(RectTransform parent, string label, string value) =>
            AddStatRow(parent, _font, label, value);

        private static void AddStatRow(RectTransform parent, TMP_FontAsset? font, string label, string value)
        {
            var row = FastMenuWidgets.CreateRect($"Row_{label}", parent, Vector2.zero, Vector2.one,
                new Color(0.06f, 0.065f, 0.075f, 0.65f));
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 22f;
            le.minHeight = 22f;
            FastMenuWidgets.CreateText(row.transform, font, label, 12f,
                new Vector2(0.02f, 0f), new Vector2(0.68f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            FastMenuWidgets.CreateText(row.transform, font, value, 12f,
                new Vector2(0.69f, 0f), new Vector2(0.98f, 1f),
                TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
        }

        private Profile? GetDisplayProfile()
        {
            if (_overallSideMode == 2)
                return CustomDragState.ActiveScavProfile ?? CustomDragState.EftSession?.ProfileOfPet ?? _profile;
            return _profile ?? CustomDragState.EftSession?.Profile;
        }

        private GameObject? _raidDetailPopup;

        private void ShowPostRaidDetailPopup(FastMenuUI.PostRaidStatEntry rs)
        {
            if (FastMenuUI.OpenPostRaidInWorkspace(rs)) return;
            var rootParent = transform.root != null ? transform.root : transform;
            _raidDetailPopup = OpenPostRaidDetailPopup(rs, rootParent, _font, _raidDetailPopup);
        }

        public static void BuildPostRaidWorkspaceContent(
            Transform host, FastMenuUI.PostRaidStatEntry rs, TMP_FontAsset? font, Action onClose)
        {
            if (host == null || rs == null) return;
            for (int i = host.childCount - 1; i >= 0; i--)
                Destroy(host.GetChild(i).gameObject);

            var rootPanel = FastMenuWidgets.CreatePanel("PostRaidWorkspacePanel", host,
                Vector2.zero, Vector2.one,
                new Color(0.045f, 0.05f, 0.058f, 0.98f), FastMenuWidgets.BorderOlive);

            // 1. Top Header (0.935 .. 1.00 Y)
            var header = FastMenuWidgets.CreatePanel("Header", rootPanel.transform,
                new Vector2(0f, 0.935f), new Vector2(1f, 1f),
                new Color(0.08f, 0.085f, 0.095f, 1f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(header.transform, font,
                Loc.T($"СТАТИСТИКА РЕЙДА:  <color=#E8E2D0>{rs.MapName}</color>  —  <color={rs.StatusColorHex}>{rs.StatusText}</color>   |   {rs.DateStr}   |   Время в рейде: {rs.DurationStr}", $"RAID STATS:  <color=#E8E2D0>{rs.MapName}</color>  —  <color={rs.StatusColorHex}>{rs.StatusText}</color>   |   {rs.DateStr}   |   Time in raid: {rs.DurationStr}"),
                13f, new Vector2(0.015f, 0f), new Vector2(0.84f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, font, Loc.Eft("Close", "ЗАКРЫТЬ", "CLOSE").ToUpperInvariant(), 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => onClose?.Invoke());
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.86f, 0.14f);
            crt.anchorMax = new Vector2(0.985f, 0.86f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            // 2. XP & Level Progression Bar (0.805 .. 0.925 Y)
            var xpPanel = FastMenuWidgets.CreatePanel("XpProgressPanel", rootPanel.transform,
                new Vector2(0.01f, 0.805f), new Vector2(0.99f, 0.925f),
                new Color(0.055f, 0.06f, 0.07f, 0.96f), FastMenuWidgets.BorderOlive);

            int lv = Math.Max(1, rs.ProfileLevel);
            FastMenuWidgets.CreateText(xpPanel.transform, font, $"{lv:D2}", 28f,
                new Vector2(0.01f, 0.10f), new Vector2(0.07f, 0.90f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
            FastMenuWidgets.CreateText(xpPanel.transform, font, $"{(lv + 1):D2}", 28f,
                new Vector2(0.93f, 0.10f), new Vector2(0.99f, 0.90f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            long baseExp = rs.ExpKill + rs.ExpLoot + rs.ExpHeal + rs.ExpExplore + rs.ExpExit;
            FastMenuWidgets.CreateText(xpPanel.transform, font,
                Loc.T($"Опыт за рейд: <color=#7CC850>+{rs.Exp:N0}</color>  ({baseExp:N0} × {rs.SessionMult:0.##})   |   Всего опыта профиля: <color=#E8E2D0>{rs.ProfileExpTotal:N0}</color>", $"Raid XP: <color=#7CC850>+{rs.Exp:N0}</color>  ({baseExp:N0} × {rs.SessionMult:0.##})   |   Total profile XP: <color=#E8E2D0>{rs.ProfileExpTotal:N0}</color>"),
                11.5f, new Vector2(0.08f, 0.56f), new Vector2(0.92f, 0.92f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            var xpTrack = FastMenuWidgets.CreateRect("XpTrack", xpPanel.transform,
                new Vector2(0.08f, 0.34f), new Vector2(0.92f, 0.52f), new Color(0.14f, 0.15f, 0.17f, 1f));
            float xpFrac = rs.ProfileExpTotal > 0 ? Mathf.Clamp01((rs.ProfileExpTotal % 50000L) / 50000f) : 0.05f;
            FastMenuWidgets.CreateRect("XpFill", xpTrack.transform,
                Vector2.zero, new Vector2(Mathf.Max(0.03f, xpFrac), 1f), new Color(0.48f, 0.68f, 0.34f, 1f));

            FastMenuWidgets.CreateText(xpPanel.transform, font,
                Loc.T($"Боевой опыт: <color=#E0C060>{rs.ExpKill:N0}</color>   |   Добыча: <color=#E0C060>{rs.ExpLoot:N0}</color>   |   Исследование: <color=#E0C060>{rs.ExpExplore:N0}</color>   |   Лечение: <color=#E0C060>{rs.ExpHeal:N0}</color>   |   Выход: <color=#E0C060>{rs.ExpExit:N0}</color>   |   Множитель: <color=#E0C060>×{rs.SessionMult:0.##}</color>", $"Combat XP: <color=#E0C060>{rs.ExpKill:N0}</color>   |   Looting: <color=#E0C060>{rs.ExpLoot:N0}</color>   |   Exploration: <color=#E0C060>{rs.ExpExplore:N0}</color>   |   Healing: <color=#E0C060>{rs.ExpHeal:N0}</color>   |   Exit: <color=#E0C060>{rs.ExpExit:N0}</color>   |   Mult: <color=#E0C060>×{rs.SessionMult:0.##}</color>"),
                10.5f, new Vector2(0.08f, 0.04f), new Vector2(0.92f, 0.32f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);

            // 3. Left Column: Full Stats (0.01 .. 0.495 X, 0.015 .. 0.795 Y)
            var leftHost = FastMenuWidgets.CreatePanel("LeftStatsHost", rootPanel.transform,
                new Vector2(0.01f, 0.015f), new Vector2(0.495f, 0.795f),
                new Color(0.04f, 0.045f, 0.052f, 0.92f), FastMenuWidgets.BorderOlive);
            var (_, sc) = FastMenuWidgets.CreateVerticalScroll(leftHost.transform, "PostRaidWorkspaceLeftScroll");
            var vlg = sc.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 12, 6, 8);
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            sc.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddStatSectionHeader(sc, font, Loc.Eft("OVERALL"));
            AddStatRow(sc, font, Loc.T("Локация / Статус", "Location / Status"), $"{rs.MapName} — <color={rs.StatusColorHex}>{rs.StatusText}</color>");
            AddStatRow(sc, font, Loc.T("Проведено времени на локации", "Time on location"), rs.DurationStr);
            AddStatRow(sc, font, Loc.T("Количество пройденных километров", "Distance traveled"), $"{(rs.Pedometer / 1000.0):0.000} {Loc.T("км", "km")}");
            if (!string.IsNullOrEmpty(rs.KilledByText))
                AddStatRow(sc, font, Loc.T("Смертельное попадание", "Fatal hit"), $"<color=#E05050>{rs.KilledByText}</color>");

            AddStatSectionHeader(sc, font, Loc.Eft("BattleCategory"));
            AddStatRow(sc, font, Loc.T("Убито всего / Поражено голов", "Total kills / Headshots"), $"{rs.Kills} / {rs.Headshots}");
            AddStatRow(sc, font, Loc.T("ЧВК / Дикие / Боссы", "PMC / Scavs / Bosses"), $"{rs.PmcKills} / {rs.ScavKills} / {rs.BossKills}");
            AddStatRow(sc, font, Loc.T("Серия убийств", "Kill streak"), rs.KillStreak.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Самое дальнее попадание", "Longest shot"), rs.LongestShot > 0 ? $"{rs.LongestShot:N0} {Loc.Eft("arena/Leaderboard/m")}" : "—");
            AddStatRow(sc, font, Loc.T("Среднее расстояние убийства", "Avg kill distance"), rs.AvgKillDistance > 0f ? $"{rs.AvgKillDistance:0.0} {Loc.Eft("arena/Leaderboard/m")}" : "—");
            AddStatRow(sc, font, Loc.T("Урон нанесённый по телу", "Body damage dealt"), rs.Damage.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Урон поглощённый бронёй", "Armor damage absorbed"), rs.DamageArmor.ToString("N0"));
            string accStr = rs.ShotsFired > 0 ? $"{(100.0 * rs.Hits / rs.ShotsFired):0.#}%" : "0%";
            AddStatRow(sc, font, Loc.T("Выстрелов / Попаданий", "Shots / Hits"), $"{rs.ShotsFired:N0} / {rs.Hits:N0}");
            AddStatRow(sc, font, Loc.Eft("overallAccr"), accStr);

            AddStatSectionHeader(sc, font, Loc.Eft("Health and physical condition"));
            AddStatRow(sc, font, Loc.Eft("bloodLost"), $"{(rs.BloodLoss / 100.0):0.00} {Loc.Eft("UI/ProfileStats/Liters")}");
            AddStatRow(sc, font, Loc.Eft("bodypartsLost"), rs.BodyPartsLost.ToString());
            AddStatRow(sc, font, Loc.Eft("hpHealed"), rs.HealthGained.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Переломов / Контузий", "Fractures / Contusions"), $"{rs.Fractures} / {rs.Contusions}");
            AddStatRow(sc, font, Loc.T("Обезвоживаний / Истощений", "Dehydrations / Exhaustions"), $"{rs.Dehydrations} / {rs.Exhaustions}");
            AddStatRow(sc, font, Loc.T("Напитков / Пищи / Медикаментов", "Drinks / Food / Meds"), $"{rs.Drinks} / {rs.Food} / {rs.Meds}");

            AddStatSectionHeader(sc, font, Loc.T("ДОБЫЧА И ИССЛЕДОВАНИЕ", "LOOTING & EXPLORATION"));
            AddStatRow(sc, font, Loc.T("Предметов найдено", "Items looted"), rs.Looted.ToString("N0"));
            AddStatRow(sc, font, Loc.Eft("bodiesLooted"), rs.BodiesSearched.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Сейфов обыскано", "Safes searched"), rs.SafesSearched.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Найдено рублей", "Roubles found"), $"{rs.RoublesFound:N0} ₽");

            // 4. Right Column: Victims Table (0.505 .. 0.99 X, 0.015 .. 0.795 Y)
            var rightHost = FastMenuWidgets.CreatePanel("RightVictimsHost", rootPanel.transform,
                new Vector2(0.505f, 0.015f), new Vector2(0.99f, 0.795f),
                new Color(0.04f, 0.045f, 0.052f, 0.92f), FastMenuWidgets.BorderOlive);

            var vHdr = FastMenuWidgets.CreatePanel("VictimsHdr", rightHost.transform,
                new Vector2(0f, 0.93f), new Vector2(1f, 1f),
                new Color(0.08f, 0.085f, 0.095f, 1f), FastMenuWidgets.BorderOlive);
            FastMenuWidgets.CreateText(vHdr.transform, font, Loc.T($"СПИСОК УБИТЫХ ({rs.Kills})", $"KILLS LIST ({rs.Kills})"), 12f,
                new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var vScrollHost = FastMenuWidgets.CreateRect("VictimsScrollHost", rightHost.transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.92f), Color.clear);
            var (_, vsc) = FastMenuWidgets.CreateVerticalScroll(vScrollHost.transform, "PostRaidVictimsScroll");
            var vvlg = vsc.gameObject.AddComponent<VerticalLayoutGroup>();
            vvlg.padding = new RectOffset(6, 10, 6, 6);
            vvlg.spacing = 4f;
            vvlg.childControlWidth = true;
            vvlg.childControlHeight = true;
            vvlg.childForceExpandWidth = true;
            vvlg.childForceExpandHeight = false;
            vsc.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (rs.VictimLines != null && rs.VictimLines.Count > 0)
            {
                for (int i = 0; i < rs.VictimLines.Count; i++)
                {
                    var vRow = FastMenuWidgets.CreatePanel($"VictimWsRow_{i}", vsc, Vector2.zero, Vector2.one,
                        new Color(0.065f, 0.07f, 0.08f, 0.85f), new Color(0.22f, 0.21f, 0.17f, 0.5f));
                    var vle = vRow.AddComponent<LayoutElement>();
                    vle.preferredHeight = 28f;
                    vle.minHeight = 28f;
                    string vLine = Loc.IsRu ? rs.VictimLines[i] : Loc.TransliterateToLatin(rs.VictimLines[i]);
                    FastMenuWidgets.CreateText(vRow.transform, font, $"#{i + 1}   {vLine}", 12f,
                        new Vector2(0.015f, 0f), new Vector2(0.985f, 1f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                }
            }
            else
            {
                var emptyRow = FastMenuWidgets.CreateRect("NoVictimsRow", vsc, Vector2.zero, Vector2.one, Color.clear);
                var ele = emptyRow.AddComponent<LayoutElement>();
                ele.preferredHeight = 36f;
                FastMenuWidgets.CreateText(emptyRow.transform, font, Loc.T("В этом рейде убийств не зафиксировано", "No kills recorded in this raid"), 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
            }
        }

        public static GameObject OpenPostRaidDetailPopup(
            FastMenuUI.PostRaidStatEntry rs, Transform rootParent, TMP_FontAsset? font, GameObject? existingPopup = null)
        {
            if (existingPopup != null) Destroy(existingPopup);
            var oldByName = rootParent.Find("PostRaidDetailPopup");
            if (oldByName != null) Destroy(oldByName.gameObject);

            Vector2 cs = FastMenuWidgets.GetCanvasScreenSize(rootParent as RectTransform);
            float winW = Mathf.Min(680f, cs.x * 0.78f);
            float winH = Mathf.Min(560f, cs.y * 0.82f);

            var pop = FastMenuWidgets.CreatePanel("PostRaidDetailPopup", rootParent,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.045f, 0.05f, 0.058f, 0.99f), FastMenuWidgets.BorderOlive);
            var prt = pop.GetComponent<RectTransform>();
            prt.sizeDelta = new Vector2(winW, winH);
            prt.anchoredPosition = Vector2.zero;
            pop.AddComponent<BringWindowToFrontOnDown>().TargetWindow = prt;

            var header = FastMenuWidgets.CreatePanel("Header", pop.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.08f, 0.085f, 0.095f, 1f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -30f);
            hrt.offsetMax = Vector2.zero;
            header.AddComponent<CustomWindowDragHeader>().TargetWindow = prt;

            FastMenuWidgets.CreateText(header.transform, font,
                Loc.T($"СТАТИСТИКА РЕЙДА: {rs.MapName} — {rs.StatusText} ({rs.DateStr})", $"RAID STATS: {rs.MapName} — {rs.StatusText} ({rs.DateStr})"), 11.5f,
                new Vector2(0.02f, 0f), new Vector2(0.90f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, font, "X", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => { Destroy(pop); });
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.92f, 0.12f);
            crt.anchorMax = new Vector2(0.985f, 0.88f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            var scrollHost = FastMenuWidgets.CreateRect("Body", pop.transform,
                new Vector2(0.015f, 0.015f), new Vector2(0.985f, 0.935f), Color.clear);
            var (_, sc) = FastMenuWidgets.CreateVerticalScroll(scrollHost.transform, "PostRaidDetailScroll");
            var vlg = sc.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 12, 6, 8);
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            sc.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddStatSectionHeader(sc, font, Loc.T("ИТОГ РЕЙДА И ОПЫТ", "RAID SUMMARY & EXPERIENCE"));
            AddStatRow(sc, font, Loc.T("Локация / Статус", "Location / Status"), $"{rs.MapName} — <color={rs.StatusColorHex}>{rs.StatusText}</color>");
            AddStatRow(sc, font, Loc.T("Дата / Время в рейде", "Date / Time in raid"), $"{rs.DateStr}  |  {rs.DurationStr}");
            if (!string.IsNullOrEmpty(rs.KilledByText))
                AddStatRow(sc, font, Loc.T("Смертельное попадание", "Fatal hit"), $"<color=#E05050>{rs.KilledByText}</color>");
            long baseExp = rs.ExpKill + rs.ExpLoot + rs.ExpHeal + rs.ExpExplore + rs.ExpExit;
            AddStatRow(sc, font, Loc.T("Итого опыта за рейд", "Total raid XP"), $"<color=#7CC850>+{rs.Exp:N0}</color>  ({baseExp:N0} × {rs.SessionMult:0.##})");
            AddStatRow(sc, font, Loc.T("• Опыт за убийства", "• Kill XP"), rs.ExpKill.ToString("N0"));
            AddStatRow(sc, font, Loc.T("• Опыт за добычу", "• Looting XP"), rs.ExpLoot.ToString("N0"));
            AddStatRow(sc, font, Loc.T("• Опыт за лечение", "• Healing XP"), rs.ExpHeal.ToString("N0"));
            AddStatRow(sc, font, Loc.T("• Опыт за исследование / двери", "• Exploration / doors XP"), rs.ExpExplore.ToString("N0"));
            AddStatRow(sc, font, Loc.T("• Опыт за выживание / статус выхода", "• Survival / exit status XP"), rs.ExpExit.ToString("N0"));
            AddStatRow(sc, font, Loc.T("• Множитель статуса рейда", "• Raid status multiplier"), $"×{rs.SessionMult:0.##} ({rs.StatusText})");

            AddStatSectionHeader(sc, font, Loc.T($"УБИЙСТВА ({rs.Kills})", $"KILLS ({rs.Kills})"));
            AddStatRow(sc, font, Loc.T("Всего / В голову", "Total / Headshots"), $"{rs.Kills} / {rs.Headshots}");
            AddStatRow(sc, font, Loc.T("ЧВК / Дикие / Боссы", "PMC / Scavs / Bosses"), $"{rs.PmcKills} / {rs.ScavKills} / {rs.BossKills}");
            AddStatRow(sc, font, Loc.T("Серия убийств", "Kill streak"), rs.KillStreak.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Самое дальнее попадание", "Longest shot"), rs.LongestShot > 0 ? $"{rs.LongestShot:N0} {Loc.Eft("arena/Leaderboard/m")}" : "—");
            AddStatRow(sc, font, Loc.T("Среднее расстояние убийства", "Avg kill distance"), rs.AvgKillDistance > 0f ? $"{rs.AvgKillDistance:0.0} {Loc.Eft("arena/Leaderboard/m")}" : "—");
            if (rs.VictimLines != null && rs.VictimLines.Count > 0)
            {
                for (int i = 0; i < rs.VictimLines.Count; i++)
                {
                    var vRow = FastMenuWidgets.CreateRect($"VictimRow_{i}", sc, Vector2.zero, Vector2.one,
                        new Color(0.06f, 0.065f, 0.075f, 0.7f));
                    var vle = vRow.AddComponent<LayoutElement>();
                    vle.preferredHeight = 20f;
                    vle.minHeight = 20f;
                    string vLine = Loc.IsRu ? rs.VictimLines[i] : Loc.TransliterateToLatin(rs.VictimLines[i]);
                    FastMenuWidgets.CreateText(vRow.transform, font, $"#{i + 1}  {vLine}", 12f,
                        new Vector2(0.015f, 0f), new Vector2(0.985f, 1f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                }
            }

            AddStatSectionHeader(sc, font, Loc.Eft("BattleCategory"));
            AddStatRow(sc, font, Loc.T("Урон нанесённый по телу", "Body damage dealt"), rs.Damage.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Урон поглощённый бронёй", "Armor damage absorbed"), rs.DamageArmor.ToString("N0"));
            string accStr = rs.ShotsFired > 0 ? $"{(100.0 * rs.Hits / rs.ShotsFired):0.#}%" : "0%";
            AddStatRow(sc, font, Loc.T("Выстрелов произведено", "Shots fired"), rs.ShotsFired.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Попаданий", "Hits"), rs.Hits.ToString("N0"));
            AddStatRow(sc, font, Loc.Eft("overallAccr"), accStr);

            AddStatSectionHeader(sc, font, Loc.Eft("Health and physical condition"));
            AddStatRow(sc, font, Loc.Eft("bloodLost"), $"{(rs.BloodLoss / 100.0):0.00} {Loc.Eft("UI/ProfileStats/Liters")}");
            AddStatRow(sc, font, Loc.Eft("bodypartsLost"), rs.BodyPartsLost.ToString());
            AddStatRow(sc, font, Loc.Eft("hpHealed"), rs.HealthGained.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Переломов / Контузий", "Fractures / Contusions"), $"{rs.Fractures} / {rs.Contusions}");
            AddStatRow(sc, font, Loc.T("Обезвоживаний / Истощений", "Dehydrations / Exhaustions"), $"{rs.Dehydrations} / {rs.Exhaustions}");
            AddStatRow(sc, font, Loc.T("Напитков / Пищи / Медикаментов", "Drinks / Food / Meds"), $"{rs.Drinks} / {rs.Food} / {rs.Meds}");

            AddStatSectionHeader(sc, font, Loc.T("ДОБЫЧА И ИССЛЕДОВАНИЕ", "LOOTING & EXPLORATION"));
            AddStatRow(sc, font, Loc.Eft("kmTraveled"), $"{(rs.Pedometer / 1000.0):0.000}");
            AddStatRow(sc, font, Loc.T("Предметов найдено", "Items looted"), rs.Looted.ToString("N0"));
            AddStatRow(sc, font, Loc.Eft("bodiesLooted"), rs.BodiesSearched.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Сейфов обыскано", "Safes searched"), rs.SafesSearched.ToString("N0"));
            AddStatRow(sc, font, Loc.T("Найдено рублей", "Roubles found"), $"{rs.RoublesFound:N0} ₽");

            pop.transform.SetAsLastSibling();
            return pop;
        }

        internal static long GetSessionCounter(CountersCollection? col, params string[] keys)
        {
            if (col?.Counters == null || keys == null || keys.Length == 0) return 0;
            try
            {
                long sum = 0;
                foreach (var kv in col.Counters)
                {
                    if (kv.Key?.Set == null) continue;
                    bool allMatch = true;
                    foreach (var k in keys)
                    {
                        if (!kv.Key.Set.Contains(k)) { allMatch = false; break; }
                    }
                    if (allMatch) sum += kv.Value;
                }
                return sum;
            }
            catch { return 0; }
        }

        private static long EstimateTotalStashValue(Profile? prof)
        {
            var stash = prof?.Inventory?.Stash;
            if (stash == null) return 0;
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            long total = 0;
            foreach (var it in stash.GetAllItems())
            {
                if (it == null || it == stash) continue;
                if (it.StringTemplateId == "5449016a4bdc2d6f028b456f")
                    total += it.StackObjectsCount;
                else if (hb != null)
                    total += (long)Math.Round(hb.GetBasePrice(it.TemplateId)) * Math.Max(1, it.StackObjectsCount);
            }
            return total;
        }

        // =====================================================================
        // 2. ОДЕЖДА (Clothing / Customization)
        // =====================================================================
        private static string GetSuiteDisplayName(EFT.Customization.CustomizationSuite? suite, string? fallbackId = null)
        {
            if (suite != null)
            {
                if (!string.IsNullOrEmpty(suite.NameLocalizationKey) && Loc.TryEftRaw(suite.NameLocalizationKey, out var loc1))
                    return loc1;
                if (Loc.TryEftRaw($"{suite.Id} Name", out var byId))
                    return byId;
                if (!string.IsNullOrEmpty(suite.Name)) return suite.Name;
            }
            if (!string.IsNullOrEmpty(fallbackId) && Loc.TryEftRaw($"{fallbackId} Name", out var fb))
                return fb;
            return fallbackId ?? Loc.T("Одежда", "Clothing");
        }

        private List<EFT.Customization.CustomizationSuite> GetOwnedSuitesForPart(Profile prof, EBodyModelPart part)
        {
            var result = new List<EFT.Customization.CustomizationSuite>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var solver = Comfort.Common.Singleton<EFT.CustomizationSolver>.Instantiated
                ? Comfort.Common.Singleton<EFT.CustomizationSolver>.Instance
                : null;
            if (solver == null) return result;

            try
            {
                var avail = solver.GetAvailableSuites(prof.Side);
                if (avail != null)
                {
                    foreach (var s in avail)
                    {
                        if (s == null || s.MainBodyPart != part) continue;
                        if (seenIds.Add(s.Id.ToString()))
                            result.Add(s);
                    }
                }
            }
            catch { }

            foreach (var boughtId in _sessionBoughtSuiteIds)
            {
                try
                {
                    var s = solver.GetSuite(new MongoID(boughtId));
                    if (s != null && s.MainBodyPart == part && seenIds.Add(s.Id.ToString()))
                        result.Add(s);
                }
                catch { }
            }

            // Ensure currently worn item on profile is always selectable in the dropdown
            if (prof.Customization != null && prof.Customization.TryGetValue(part, out var wornItemId))
            {
                bool hasWorn = result.Any(s => s.MainBodyPartItem == wornItemId);
                if (!hasWorn)
                {
                    try
                    {
                        var dictField = HarmonyLib.AccessTools.Field(typeof(EFT.CustomizationSolver), "_customizationSuiteTemplates");
                        if (dictField?.GetValue(solver) is System.Collections.IDictionary rawDict)
                        {
                            foreach (System.Collections.DictionaryEntry de in rawDict)
                            {
                                if (de.Value is EFT.Customization.CustomizationSuite s &&
                                    s.MainBodyPart == part && s.MainBodyPartItem == wornItemId &&
                                    seenIds.Add(s.Id.ToString()))
                                {
                                    result.Insert(0, s);
                                    break;
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            return result;
        }

        private async System.Threading.Tasks.Task ApplyClothingSuiteAsync(Profile prof, EFT.Customization.CustomizationSuite chosenSuite)
        {
            if (prof.Customization == null || chosenSuite == null) return;
            var part = chosenSuite.MainBodyPart;
            prof.Customization[part] = chosenSuite.MainBodyPartItem;

            var solver = Comfort.Common.Singleton<EFT.CustomizationSolver>.Instantiated
                ? Comfort.Common.Singleton<EFT.CustomizationSolver>.Instance
                : null;
            if (part == EBodyModelPart.Body && solver != null && chosenSuite.Clothings != null)
            {
                foreach (var cid in chosenSuite.Clothings)
                {
                    if (cid == chosenSuite.MainBodyPartItem) continue;
                    var itemObj = solver.GetAnyCustomizationItem(cid);
                    if (itemObj != null && itemObj.GetType().Name.IndexOf("Hands", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        prof.Customization[EBodyModelPart.Hands] = cid;
                        break;
                    }
                }
            }

            // Find both currently equipped Upper and Lower suites to send complete ApplyWear / ApplyCustomization
            var upperSuites = GetOwnedSuitesForPart(prof, EBodyModelPart.Body);
            var lowerSuites = GetOwnedSuitesForPart(prof, EBodyModelPart.Feet);
            var curBodyId = prof.Customization.TryGetValue(EBodyModelPart.Body, out var bId) ? bId : default;
            var curFeetId = prof.Customization.TryGetValue(EBodyModelPart.Feet, out var fId) ? fId : default;
            var activeUpper = part == EBodyModelPart.Body ? chosenSuite : upperSuites.FirstOrDefault(s => s.MainBodyPartItem == curBodyId);
            var activeLower = part == EBodyModelPart.Feet ? chosenSuite : lowerSuites.FirstOrDefault(s => s.MainBodyPartItem == curFeetId);

            var suitesToApply = new List<EFT.Customization.CustomizationSuite>();
            if (activeUpper != null) suitesToApply.Add(activeUpper);
            if (activeLower != null) suitesToApply.Add(activeLower);

            try
            {
                var traders = CustomDragState.TradingSession?.DisplayableTraders ?? CustomDragState.EftSession?.Traders;
                var ragman = traders?.FirstOrDefault(t => t != null && ((t.Settings != null && t.Settings.CustomizationSeller) || t.Id == "5ac3b934156ae10c4430e83c"));
                if (ragman != null && suitesToApply.Count > 0)
                {
                    await ragman.ApplyWear(suitesToApply.ToArray());
                }
                else if (CustomDragState.EftSession != null && suitesToApply.Count > 0)
                {
                    var custList = suitesToApply.Select(s => new EFT.AvailableCustomization(s.Id, EFT.ECustomizationType.Suite, EFT.ECustomizationSource.UnlockedInGame)).ToList();
                    await CustomDragState.EftSession.ApplyCustomization(custList);
                }
                if (CustomDragState.EftSession != null)
                    await CustomDragState.EftSession.FlushOperationQueue();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] ApplyClothingSuiteAsync warning: {ex.Message}");
            }

            RebuildActiveTab();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private void OpenClothingSuiteDropdown(RectTransform anchorBtnRt, Profile prof, EBodyModelPart part, List<EFT.Customization.CustomizationSuite> suites)
        {
            if (_clothingDropdownPopup != null)
            {
                Destroy(_clothingDropdownPopup);
                _clothingDropdownPopup = null;
            }
            if (suites.Count == 0) return;

            var canvasRoot = transform.root;
            float itemH = 30f;
            float popupH = Mathf.Min(260f, suites.Count * (itemH + 3f) + 12f);
            float popupW = Mathf.Max(240f, anchorBtnRt.rect.width);

            var popup = FastMenuWidgets.CreatePanel("ClothingSuiteDropdown", canvasRoot,
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.TextGold);
            _clothingDropdownPopup = popup;
            var prt = popup.GetComponent<RectTransform>();
            prt.pivot = new Vector2(0f, 0f);
            prt.sizeDelta = new Vector2(popupW, popupH);
            Vector3[] corners = new Vector3[4];
            anchorBtnRt.GetWorldCorners(corners);
            prt.position = new Vector3(corners[1].x, corners[1].y + 4f, 0f);
            popup.transform.SetAsLastSibling();

            var (_, dContent) = FastMenuWidgets.CreateVerticalScroll(popup.transform, "SuiteDropdownScroll");
            var dvlg = dContent.gameObject.AddComponent<VerticalLayoutGroup>();
            dvlg.padding = new RectOffset(4, 4, 4, 4);
            dvlg.spacing = 3f;
            dvlg.childControlWidth = true;
            dvlg.childControlHeight = true;
            dvlg.childForceExpandWidth = true;
            dvlg.childForceExpandHeight = false;
            dContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var wornId = prof.Customization != null && prof.Customization.TryGetValue(part, out var wId) ? wId : default;
            foreach (var s in suites)
            {
                var captured = s;
                bool active = s.MainBodyPartItem == wornId;
                string label = (active ? "✓ " : "   ") + GetSuiteDisplayName(s);
                var b = FastMenuWidgets.CreateButton(dContent, _font, label, 12f,
                    active ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        if (_clothingDropdownPopup != null)
                        {
                            Destroy(_clothingDropdownPopup);
                            _clothingDropdownPopup = null;
                        }
                        _ = ApplyClothingSuiteAsync(prof, captured);
                    });
                var bt = b.GetComponentInChildren<TextMeshProUGUI>();
                if (bt != null) bt.alignment = TextAlignmentOptions.MidlineLeft;
                var le = b.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = itemH;
                le.minHeight = itemH;
            }
        }

        private void BuildClothingTab()
        {
            var prof = _profile ?? CustomDragState.EftSession?.Profile;
            if (prof == null) return;

            if (!_syncedCustomizationsOnce && CustomDragState.EftSession != null)
            {
                _syncedCustomizationsOnce = true;
                _ = SyncAvailableCustomizationsFromServerAsync();
            }

            var leftCol = FastMenuWidgets.CreatePanel("ClothingLeftModelPanel", _contentHost,
                new Vector2(0f, 0f), new Vector2(0.32f, 1f),
                new Color(0.03f, 0.035f, 0.04f, 0.96f), FastMenuWidgets.BorderOlive);

            var modelBox = FastMenuWidgets.CreateRect("Clothing3DModelHost", leftCol.transform,
                new Vector2(0f, 0.155f), new Vector2(1f, 1f), Color.clear);
            modelBox.AddComponent<RectMask2D>();
            _clothingModelHost = modelBox.transform;
            _clothingProf = prof;
            _clothingPreviewLoading = false;
            _clothingPreviewPending = false;
            RenderClothing3DPreview();

            // Vanilla-style Upper & Lower selector dropdowns right underneath the 3D character model
            var selectorBox = FastMenuWidgets.CreatePanel("ClothingSelectorBar", leftCol.transform,
                new Vector2(0.02f, 0.01f), new Vector2(0.98f, 0.148f),
                new Color(0.05f, 0.055f, 0.065f, 0.98f), FastMenuWidgets.BorderOlive);

            var upperSuites = GetOwnedSuitesForPart(prof, EBodyModelPart.Body);
            var lowerSuites = GetOwnedSuitesForPart(prof, EBodyModelPart.Feet);
            var curBody = prof.Customization != null && prof.Customization.TryGetValue(EBodyModelPart.Body, out var bId) ? bId : default;
            var curFeet = prof.Customization != null && prof.Customization.TryGetValue(EBodyModelPart.Feet, out var fId) ? fId : default;

            var wornUpperSuite = upperSuites.FirstOrDefault(s => s.MainBodyPartItem == curBody);
            var wornLowerSuite = lowerSuites.FirstOrDefault(s => s.MainBodyPartItem == curFeet);
            string curBodyName = wornUpperSuite != null ? GetSuiteDisplayName(wornUpperSuite) : $"{curBody} Name".Localized();
            if (string.IsNullOrEmpty(curBodyName) || curBodyName.Contains("Name")) curBodyName = Loc.T($"Базовый верх {prof.Side}", $"Default upper {prof.Side}");
            string curFeetName = wornLowerSuite != null ? GetSuiteDisplayName(wornLowerSuite) : $"{curFeet} Name".Localized();
            if (string.IsNullOrEmpty(curFeetName) || curFeetName.Contains("Name")) curFeetName = Loc.T($"Базовый низ {prof.Side}", $"Default lower {prof.Side}");

            FastMenuWidgets.CreateText(selectorBox.transform, _font, Loc.T("ВЕРХ:", "UPPER:"), 12f,
                new Vector2(0.03f, 0.54f), new Vector2(0.22f, 0.94f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            Button upperBtn = null!;
            upperBtn = FastMenuWidgets.CreateButton(selectorBox.transform, _font, $"{curBodyName}  ▼", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    OpenClothingSuiteDropdown(upperBtn.GetComponent<RectTransform>(), prof, EBodyModelPart.Body, upperSuites));
            var ubrt = upperBtn.GetComponent<RectTransform>();
            ubrt.anchorMin = new Vector2(0.22f, 0.53f);
            ubrt.anchorMax = new Vector2(0.97f, 0.93f);
            ubrt.offsetMin = Vector2.zero;
            ubrt.offsetMax = Vector2.zero;

            FastMenuWidgets.CreateText(selectorBox.transform, _font, Loc.T("НИЗ:", "LOWER:"), 12f,
                new Vector2(0.03f, 0.06f), new Vector2(0.22f, 0.46f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            Button lowerBtn = null!;
            lowerBtn = FastMenuWidgets.CreateButton(selectorBox.transform, _font, $"{curFeetName}  ▼", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    OpenClothingSuiteDropdown(lowerBtn.GetComponent<RectTransform>(), prof, EBodyModelPart.Feet, lowerSuites));
            var lbrt = lowerBtn.GetComponent<RectTransform>();
            lbrt.anchorMin = new Vector2(0.22f, 0.07f);
            lbrt.anchorMax = new Vector2(0.97f, 0.47f);
            lbrt.offsetMin = Vector2.zero;
            lbrt.offsetMax = Vector2.zero;

            var rightCol = FastMenuWidgets.CreatePanel("ClothingRightList", _contentHost,
                new Vector2(0.325f, 0f), new Vector2(1f, 1f),
                new Color(0.035f, 0.04f, 0.045f, 0.96f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(rightCol.transform, _font,
                Loc.T("УСЛУГИ БАРАХОЛЬЩИКА — ПОКУПКА И ПРИМЕРКА ТАКТИЧЕСКОЙ ОДЕЖДЫ", "RAGMAN SERVICES — BUY & PREVIEW TACTICAL CLOTHING"), 12f,
                new Vector2(0.02f, 0.93f), new Vector2(0.62f, 0.99f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            _clothingPreviewHint = FastMenuWidgets.CreateText(rightCol.transform, _font,
                Loc.T("Нажмите ПКМ по одежде для примерки", "Right-click clothing to preview"), 12f,
                new Vector2(0.62f, 0.93f), new Vector2(0.985f, 0.99f),
                TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextDim).gameObject;

            _clothingPreviewResetBtn = FastMenuWidgets.CreateButton(rightCol.transform, _font,
                $"{Loc.Eft("RESET", "СБРОСИТЬ", "RESET")} ✕", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () =>
                {
                    _clothingPreviewBody = null;
                    _clothingPreviewFeet = null;
                    RenderClothing3DPreview();
                });
            var rbrt = _clothingPreviewResetBtn.GetComponent<RectTransform>();
            rbrt.anchorMin = new Vector2(0.81f, 0.936f);
            rbrt.anchorMax = new Vector2(0.985f, 0.984f);
            rbrt.offsetMin = Vector2.zero;
            rbrt.offsetMax = Vector2.zero;
            UpdateClothingPreviewHeaderControls();

            var listHost = FastMenuWidgets.CreatePanel("ClothingScrollHost", rightCol.transform,
                new Vector2(0.015f, 0.015f), new Vector2(0.985f, 0.92f),
                new Color(0.045f, 0.05f, 0.058f, 0.92f), FastMenuWidgets.BorderOlive);
            var (_, content) = FastMenuWidgets.CreateVerticalScroll(listHost.transform, "ClothingScroll");
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 14, 8, 8);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _ = LoadAndRenderTraderClothingOffersAsync(content, prof);
        }

        private void PreviewClothingSuite(EFT.Customization.CustomizationSuite suite)
        {
            if (suite == null) return;
            if (suite.MainBodyPart == EFT.EBodyModelPart.Body)
                _clothingPreviewBody = suite.MainBodyPartItem;
            else if (suite.MainBodyPart == EFT.EBodyModelPart.Feet)
                _clothingPreviewFeet = suite.MainBodyPartItem;
            RenderClothing3DPreview();
        }

        private void UpdateClothingPreviewHeaderControls()
        {
            bool isPreviewing = _clothingPreviewBody.HasValue || _clothingPreviewFeet.HasValue;
            if (_clothingPreviewHint != null) _clothingPreviewHint.SetActive(!isPreviewing);
            if (_clothingPreviewResetBtn != null) _clothingPreviewResetBtn.gameObject.SetActive(isPreviewing);
        }

        private void OnClothingPreviewLoaded()
        {
            _clothingPreviewLoading = false;
            if (this == null || !gameObject.activeInHierarchy || _clothingModelHost == null)
            {
                _clothingPreviewPending = false;
                return;
            }
            if (_clothingPreviewPending)
            {
                _clothingPreviewPending = false;
                RenderClothing3DPreview();
            }
        }

        private void RenderClothing3DPreview()
        {
            if (_clothingModelHost == null || _clothingProf == null) return;
            UpdateClothingPreviewHeaderControls();

            if (_clothingPreviewLoading)
            {
                _clothingPreviewPending = true;
                return;
            }

            _clothingPreviewLoading = true;
            _clothingPreviewPending = false;

            var cust = _clothingProf.Customization;
            bool hasBody = false, hasFeet = false;
            MongoID oldBody = default, oldFeet = default;
            GameObject? created = null;
            try
            {
                if (cust != null)
                {
                    hasBody = cust.TryGetValue(EFT.EBodyModelPart.Body, out oldBody);
                    hasFeet = cust.TryGetValue(EFT.EBodyModelPart.Feet, out oldFeet);
                    if (_clothingPreviewBody.HasValue) cust[EFT.EBodyModelPart.Body] = _clothingPreviewBody.Value;
                    if (_clothingPreviewFeet.HasValue) cust[EFT.EBodyModelPart.Feet] = _clothingPreviewFeet.Value;
                }
                created = FastMenuWidgetsHelper.CreateCharacter3DPreview(_clothingModelHost, _clothingProf, _invController, _font, onLoaded: OnClothingPreviewLoaded);
            }
            finally
            {
                if (cust != null)
                {
                    if (_clothingPreviewBody.HasValue && hasBody) cust[EFT.EBodyModelPart.Body] = oldBody;
                    if (_clothingPreviewFeet.HasValue && hasFeet) cust[EFT.EBodyModelPart.Feet] = oldFeet;
                }
            }

            if (created == null)
            {
                _clothingPreviewLoading = false;
                _clothingPreviewPending = false;
            }
        }

        private async System.Threading.Tasks.Task SyncAvailableCustomizationsFromServerAsync()
        {
            try
            {
                var session = CustomDragState.EftSession;
                var solver = Comfort.Common.Singleton<EFT.CustomizationSolver>.Instantiated
                    ? Comfort.Common.Singleton<EFT.CustomizationSolver>.Instance
                    : null;
                if (session == null || solver == null) return;
                var storage = await session.GetAvailableCustomizationsStorage();
                if (storage != null)
                {
                    solver.SetAvailableCustomizations(storage, false);
                    if (this != null && gameObject.activeInHierarchy && _activeSubTab == "ОДЕЖДА")
                        RebuildActiveTab();
                }
            }
            catch { }
        }

        private async System.Threading.Tasks.Task LoadAndRenderTraderClothingOffersAsync(RectTransform content, Profile prof)
        {
            var traders = CustomDragState.TradingSession?.DisplayableTraders ?? CustomDragState.EftSession?.Traders;
            if (traders == null) return;

            var allOffers = new List<(EFT.Trading.Trader Trader, EFT.Customization.CustomizationOffer Offer)>();
            foreach (var tr in traders)
            {
                if (tr == null || (tr.Info != null && !tr.Info.Unlocked)) continue;
                bool isClothSeller = (tr.Settings != null && tr.Settings.CustomizationSeller) || tr.Id == "5ac3b934156ae10c4430e83c";
                if (!isClothSeller) continue;
                try
                {
                    var offers = await tr.GetOffers(prof.Side);
                    if (offers != null)
                    {
                        foreach (var o in offers)
                        {
                            if (o != null) allOffers.Add((tr, o));
                        }
                    }
                }
                catch { }
            }

            if (this == null || content == null || allOffers.Count == 0) return;

            var solver = Comfort.Common.Singleton<EFT.CustomizationSolver>.Instantiated
                ? Comfort.Common.Singleton<EFT.CustomizationSolver>.Instance
                : null;
            var ownedUpper = GetOwnedSuitesForPart(prof, EBodyModelPart.Body);
            var ownedLower = GetOwnedSuitesForPart(prof, EBodyModelPart.Feet);
            var ownedSuiteIds = new HashSet<string>(
                ownedUpper.Concat(ownedLower).Select(s => s.Id.ToString()).Concat(_sessionBoughtSuiteIds),
                StringComparer.OrdinalIgnoreCase);

            var curBody = prof.Customization != null && prof.Customization.TryGetValue(EBodyModelPart.Body, out var bId) ? bId : default;
            var curFeet = prof.Customization != null && prof.Customization.TryGetValue(EBodyModelPart.Feet, out var fId) ? fId : default;

            var stashItemsNow = _invController?.Inventory?.Stash?.GetAllItems()?.Where(it => it != null).ToList()
                                ?? prof.Inventory?.Stash?.GetAllItems()?.Where(it => it != null).ToList();
            var questsNow = CustomDragState.QuestController?.Quests;

            string FormatCostReqs(EFT.Customization.ItemRequirements[]? reqs)
            {
                if (reqs == null || reqs.Length == 0) return "";
                var parts = new List<string>();
                foreach (var r in reqs)
                {
                    if (r == null) continue;
                    long cnt = Math.Max(1, (long)Math.Ceiling(r.count));
                    if (r._tpl == "5449016a4bdc2d6f028b456f") parts.Add($"{cnt:N0} ₽");
                    else if (r._tpl == "5696686a4bdc2da3298b456a") parts.Add($"{cnt:N0} $");
                    else if (r._tpl == "569668774bdc2da2298b4568") parts.Add($"{cnt:N0} €");
                    else parts.Add($"{Loc.Eft($"{r._tpl} ShortName")} ×{cnt}");
                }
                return string.Join(" + ", parts);
            }

            var prepared = new List<(
                EFT.Trading.Trader Trader,
                EFT.Customization.CustomizationOffer Offer,
                string SuiteId,
                EFT.Customization.CustomizationSuite? SuiteObj,
                bool IsOwned,
                bool IsEquipped,
                string PartBadge,
                string Name,
                int ReqLv,
                int ReqLl,
                string CostText,
                bool HasItems,
                bool UnlockReqsMet,
                bool ReqMet,
                int Tier)>();

            foreach (var (trader, offer) in allOffers)
            {
                string suiteId = offer.SuiteId ?? offer.Id;
                EFT.Customization.CustomizationSuite? suiteObj = null;
                try { if (solver != null) suiteObj = solver.GetSuite(new MongoID(suiteId)); } catch { }

                bool isOwned = ownedSuiteIds.Contains(suiteId) ||
                               (solver != null && TryCreateMongoId(suiteId, out var parsedMid) && solver.IsCustomizationAvailable(parsedMid));
                bool isEquipped = suiteObj != null &&
                    ((suiteObj.MainBodyPart == EBodyModelPart.Body && suiteObj.MainBodyPartItem == curBody) ||
                     (suiteObj.MainBodyPart == EBodyModelPart.Feet && suiteObj.MainBodyPartItem == curFeet));

                string partBadge = suiteObj?.MainBodyPart == EBodyModelPart.Feet ? Loc.T("[НИЗ]", "[LOWER]") : Loc.T("[ВЕРХ]", "[UPPER]");
                string sName = GetSuiteDisplayName(suiteObj, suiteId);

                var req = offer.Requirements;
                int reqLv = req?.profileLevel ?? 1;
                int reqLl = req?.loyaltyLevel ?? 1;
                double reqStand = req?.standing ?? 0;
                int reqPrestige = req?.prestigeLevel ?? 0;
                var itemReqs = req?.itemRequirements;
                string costText = FormatCostReqs(itemReqs);

                bool hasItems = true;
                if (!isOwned && itemReqs != null && stashItemsNow != null)
                {
                    foreach (var r in itemReqs)
                    {
                        if (r == null) continue;
                        int need = Math.Max(1, (int)Math.Ceiling(r.count));
                        int have = stashItemsNow.Where(it => it.StringTemplateId == r._tpl).Sum(it => it.StackObjectsCount);
                        if (have < need) { hasItems = false; break; }
                    }
                }

                bool questMet = true;
                if (!isOwned && req?.questRequirements != null && req.questRequirements.Length > 0 && questsNow != null)
                {
                    foreach (var qid in req.questRequirements)
                    {
                        if (string.IsNullOrEmpty(qid)) continue;
                        var q = questsNow.FirstOrDefault(x => x != null && x.Id == qid);
                        if (q == null || q.QuestStatus != EFT.Quests.EQuestStatus.Success) { questMet = false; break; }
                    }
                }

                bool skillMet = true;
                if (!isOwned && req?.skillRequirements != null && req.skillRequirements.Length > 0 && prof.Skills != null)
                {
                    foreach (var sr in req.skillRequirements)
                    {
                        if (sr == null || string.IsNullOrEmpty(sr.skillName)) continue;
                        if (Enum.TryParse<ESkillId>(sr.skillName, true, out var skId))
                        {
                            var sk = prof.Skills.GetSkill(skId);
                            if (sk == null || sk.Level < sr.skillLevel) { skillMet = false; break; }
                        }
                    }
                }

                bool achMet = true;
                if (!isOwned && req?.achievementRequirements != null && req.achievementRequirements.Length > 0 && prof.AchievementsData != null)
                {
                    foreach (var aid in req.achievementRequirements)
                    {
                        if (!string.IsNullOrEmpty(aid) && !prof.AchievementsData.ContainsKey(aid)) { achMet = false; break; }
                    }
                }

                bool prestigeMet = reqPrestige <= (prof.Info?.PrestigeLevel ?? 0);
                bool unlockReqsMet = (prof.Info?.Level ?? 1) >= reqLv && trader.LoyaltyLevel >= reqLl &&
                                     trader.Standing >= reqStand && prestigeMet && questMet && skillMet && achMet;
                bool reqMet = unlockReqsMet && hasItems;

                // Tier: 0 = Owned (equipped first), 1 = Available to buy now, 2 = Locked (no funds first, then level/LL/quest)
                int tier = isOwned ? 0 : (reqMet ? 1 : 2);
                prepared.Add((trader, offer, suiteId, suiteObj, isOwned, isEquipped, partBadge, sName, reqLv, reqLl, costText, hasItems, unlockReqsMet, reqMet, tier));
            }

            prepared.Sort((a, b) =>
            {
                int c = a.Tier.CompareTo(b.Tier);
                if (c != 0) return c;
                if (a.Tier == 0)
                {
                    c = b.IsEquipped.CompareTo(a.IsEquipped);
                    if (c != 0) return c;
                }
                else if (a.Tier == 2)
                {
                    c = b.UnlockReqsMet.CompareTo(a.UnlockReqsMet);
                    if (c != 0) return c;
                }
                c = a.ReqLv.CompareTo(b.ReqLv);
                if (c != 0) return c;
                c = a.ReqLl.CompareTo(b.ReqLl);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });

            AddStatSectionHeader(content, Loc.T($"КАТАЛОГ ОДЕЖДЫ БАРАХОЛЬЩИКА ({prepared.Count})", $"RAGMAN CLOTHING CATALOG ({prepared.Count})"));

            foreach (var entry in prepared)
            {
                var trader = entry.Trader;
                var offer = entry.Offer;
                string suiteId = entry.SuiteId;
                var suiteObj = entry.SuiteObj;
                bool isOwned = entry.IsOwned;
                bool isEquipped = entry.IsEquipped;
                string partBadge = entry.PartBadge;
                string sName = entry.Name;
                int reqLv = entry.ReqLv;
                int reqLl = entry.ReqLl;
                string costText = entry.CostText;
                bool hasItems = entry.HasItems;
                bool unlockReqsMet = entry.UnlockReqsMet;
                bool reqMet = entry.ReqMet;
                var itemReqs = offer.Requirements?.itemRequirements;

                Color borderCol = isEquipped ? FastMenuWidgets.TextGold
                                : isOwned ? FastMenuWidgets.TextGreen
                                : reqMet ? FastMenuWidgets.BorderOlive
                                : new Color(0.45f, 0.22f, 0.20f, 0.8f);
                var row = FastMenuWidgets.CreatePanel($"Offer_{offer.Id}", content, Vector2.zero, Vector2.one,
                    isOwned ? new Color(0.07f, 0.10f, 0.08f, 0.96f) : new Color(0.08f, 0.09f, 0.10f, 0.95f), borderCol);
                var rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 40f;
                rle.minHeight = 40f;

                string subInfo = isOwned
                    ? (isEquipped ? Loc.T("<color=#E0C060>КУПЛЕНО • НАДЕТО</color>", "<color=#E0C060>PURCHASED • EQUIPPED</color>") : Loc.T("<color=#7CC850>КУПЛЕНО</color>", "<color=#7CC850>PURCHASED</color>"))
                    : Loc.T($"<color=#9E9888>(Ур.ЧВК {reqLv} | {Loc.TraderName(trader)} Ур.{reqLl}{(!string.IsNullOrEmpty(costText) ? $" | {costText}" : "")})</color>", $"<color=#9E9888>(PMC Lv.{reqLv} | {Loc.TraderName(trader)} LL{reqLl}{(!string.IsNullOrEmpty(costText) ? $" | {costText}" : "")})</color>");

                FastMenuWidgets.CreateText(row.transform, _font,
                    $"<color=#E0C060>{partBadge}</color>  {sName}   <size=12>{subInfo}</size>", 11f,
                    new Vector2(0.02f, 0f), new Vector2(0.73f, 1f),
                    TextAlignmentOptions.MidlineLeft, (isOwned || reqMet) ? FastMenuWidgets.TextBeige : FastMenuWidgets.TextDim);

                var capturedOffer = offer;
                var capturedTrader = trader;
                var capturedSuite = suiteObj;
                string capturedSuiteId = suiteId;

                if (capturedSuite != null)
                {
                    var rmbHandler = row.AddComponent<ClothingOfferRightClickPreview>();
                    rmbHandler.OnRightClick = () => PreviewClothingSuite(capturedSuite);
                }

                if (isOwned)
                {
                    var eqBtn = FastMenuWidgets.CreateButton(row.transform, _font,
                        isEquipped ? Loc.T("НАДЕТО ✓", "EQUIPPED ✓") : Loc.Eft("EQUIP"), 10f,
                        isEquipped ? FastMenuWidgets.BtnNormal : FastMenuWidgets.BtnActive,
                        isEquipped ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold, () =>
                        {
                            if (!isEquipped && capturedSuite != null)
                                _ = ApplyClothingSuiteAsync(prof, capturedSuite);
                        });
                    eqBtn.interactable = !isEquipped && capturedSuite != null;
                    if (capturedSuite != null)
                        eqBtn.gameObject.AddComponent<ClothingOfferRightClickPreview>().OnRightClick = () => PreviewClothingSuite(capturedSuite);
                    var ebrt = eqBtn.GetComponent<RectTransform>();
                    ebrt.anchorMin = new Vector2(0.75f, 0.12f);
                    ebrt.anchorMax = new Vector2(0.98f, 0.88f);
                    ebrt.offsetMin = Vector2.zero;
                    ebrt.offsetMax = Vector2.zero;
                }
                else
                {
                    string buyLbl = reqMet
                        ? (!string.IsNullOrEmpty(costText) ? $"{Loc.Eft("BUY")} ({costText})" : Loc.Eft("Prestige/Levels/Claim"))
                        : (!unlockReqsMet ? Loc.T($"УР. {reqLv} / ЛЛ {reqLl}", $"LV. {reqLv} / LL {reqLl}") : Loc.T("НЕТ СРЕДСТВ", "NO FUNDS"));
                    var wearBtn = FastMenuWidgets.CreateButton(row.transform, _font, buyLbl, 12f,
                        reqMet ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                        reqMet ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim, () =>
                        {
                            if (!reqMet) return;
                            try
                            {
                                var handovers = new List<JsonType.ItemToHandover>();
                                var invCtrl = _invController ?? CustomDragState.InvController;
                                var stashItems = invCtrl?.Inventory?.Stash?.GetAllItems()?.Where(it => it != null).ToList()
                                                 ?? prof.Inventory?.Stash?.GetAllItems()?.Where(it => it != null).ToList();
                                var takenPairs = new List<(Item Item, int Count)>();
                                if (itemReqs != null && stashItems != null)
                                {
                                    foreach (var r in itemReqs)
                                    {
                                        if (r == null) continue;
                                        int rem = Math.Max(1, (int)Math.Ceiling(r.count));
                                        foreach (var stIt in stashItems.Where(it => it.StringTemplateId == r._tpl && it.StackObjectsCount > 0))
                                        {
                                            int take = Math.Min(rem, stIt.StackObjectsCount);
                                            if (take <= 0) continue;
                                            handovers.Add(new JsonType.ItemToHandover(stIt, take));
                                            takenPairs.Add((stIt, take));
                                            rem -= take;
                                            if (rem <= 0) break;
                                        }
                                        if (rem > 0) return;
                                    }
                                }
                                capturedTrader.BuyWear(capturedOffer.Id, handovers, async res =>
                                {
                                    if (res.Failed) return;
                                    _sessionBoughtSuiteIds.Add(capturedSuiteId);
                                    if (solver != null && TryCreateMongoId(capturedSuiteId, out var sMid))
                                    {
                                        solver.SetAvailableCustomizations(new[]
                                        {
                                            new EFT.AvailableCustomization(sMid, EFT.ECustomizationType.Suite, EFT.ECustomizationSource.UnlockedInGame)
                                        }, false);
                                    }
                                    if (invCtrl != null)
                                    {
                                        foreach (var (it, cnt) in takenPairs)
                                        {
                                            if (it.CurrentAddress == null) continue;
                                            if (cnt >= it.StackObjectsCount)
                                            {
                                                var rm = ItemManipulator.Remove(it, invCtrl, true);
                                                if (rm.Succeeded) { rm.Value.Execute(); rm.Value.RaiseEvents(invCtrl, CommandStatus.Succeed); }
                                            }
                                            else
                                            {
                                                var sp = ItemManipulator.SplitToNowhere(it, cnt, invCtrl, invCtrl, true);
                                                if (sp.Succeeded) { sp.Value.Execute(); sp.Value.RaiseEvents(invCtrl, CommandStatus.Succeed); }
                                            }
                                        }
                                    }
                                    if (CustomDragState.EftSession != null)
                                        await CustomDragState.EftSession.FlushOperationQueue();
                                    if (this != null && gameObject != null)
                                    {
                                        RebuildActiveTab();
                                        CustomDragState.OnRefreshRequested?.Invoke();
                                    }
                                });
                            }
                            catch { }
                        });
                    wearBtn.interactable = reqMet;
                    if (capturedSuite != null)
                        wearBtn.gameObject.AddComponent<ClothingOfferRightClickPreview>().OnRightClick = () => PreviewClothingSuite(capturedSuite);
                    var wbrt = wearBtn.GetComponent<RectTransform>();
                    wbrt.anchorMin = new Vector2(0.75f, 0.12f);
                    wbrt.anchorMax = new Vector2(0.98f, 0.88f);
                    wbrt.offsetMin = Vector2.zero;
                    wbrt.offsetMax = Vector2.zero;
                }
            }
        }

        // =====================================================================
        // 3. УМЕНИЯ И ВЛАДЕНИЕ (Image 3)
        // =====================================================================
        private void BuildSkillsTab()
        {
            var prof = _profile ?? CustomDragState.EftSession?.Profile;
            if (prof == null) return;

            int level = prof.Info?.Level ?? 1;
            long exp = prof.Info?.Experience ?? 0;

            // Top XP progression header (0.00 .. 1.00 X, 0.84 .. 0.99 Y)
            var xpHeader = FastMenuWidgets.CreatePanel("SkillsXpHeader", _contentHost,
                new Vector2(0f, 0.84f), new Vector2(1f, 0.99f),
                new Color(0.04f, 0.045f, 0.055f, 0.96f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(xpHeader.transform, _font, $"{level:D2}", 32f,
                new Vector2(0.03f, 0.10f), new Vector2(0.13f, 0.90f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            FastMenuWidgets.CreateText(xpHeader.transform, _font, $"{(level + 1):D2}", 32f,
                new Vector2(0.87f, 0.10f), new Vector2(0.97f, 0.90f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            FastMenuWidgets.CreateText(xpHeader.transform, _font, $"{Loc.Eft("experience", "опыт", "XP").ToLowerInvariant()}: <color=#E8E2D0>{exp:N0}</color>", 12f,
                new Vector2(0.14f, 0.10f), new Vector2(0.50f, 0.42f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);

            var xpBarBg = FastMenuWidgets.CreateRect("XpBarTrack", xpHeader.transform,
                new Vector2(0.14f, 0.48f), new Vector2(0.86f, 0.72f), new Color(0.15f, 0.16f, 0.18f, 1f));
            float levelFrac = Mathf.Clamp01((exp % 50000L) / 50000f);
            FastMenuWidgets.CreateRect("XpBarFill", xpBarBg.transform,
                Vector2.zero, new Vector2(Mathf.Max(0.04f, levelFrac), 1f), new Color(0.42f, 0.45f, 0.48f, 1f));

            // Sub-toolbar: [УМЕНИЯ] [ВЛАДЕНИЕ] + Category Filters (0.76 .. 0.83 Y)
            var filterBar = FastMenuWidgets.CreateRect("SkillsFilterBar", _contentHost,
                new Vector2(0f, 0.76f), new Vector2(1f, 0.83f), Color.clear);

            var skBtn = FastMenuWidgets.CreateButton(filterBar.transform, _font, Loc.Eft("SKILLS"), 12f,
                !_showMastering ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                !_showMastering ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                {
                    _showMastering = false;
                    RebuildActiveTab();
                });
            var skrt = skBtn.GetComponent<RectTransform>();
            skrt.anchorMin = new Vector2(0.01f, 0.08f);
            skrt.anchorMax = new Vector2(0.14f, 0.92f);
            skrt.offsetMin = Vector2.zero;
            skrt.offsetMax = Vector2.zero;

            var msBtn = FastMenuWidgets.CreateButton(filterBar.transform, _font, Loc.Eft("MASTERING"), 12f,
                _showMastering ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                _showMastering ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                {
                    _showMastering = true;
                    RebuildActiveTab();
                });
            var msrt = msBtn.GetComponent<RectTransform>();
            msrt.anchorMin = new Vector2(0.15f, 0.08f);
            msrt.anchorMax = new Vector2(0.28f, 0.92f);
            msrt.offsetMin = Vector2.zero;
            msrt.offsetMax = Vector2.zero;

            if (!_showMastering)
            {
                (int cat, string label)[] cats =
                {
                    (-1, Loc.Eft("All types")),
                    ((int)ESkillClass.Physical, Loc.Eft("Physical")),
                    ((int)ESkillClass.Mental, Loc.Eft("Mental")),
                    ((int)ESkillClass.Combat, Loc.Eft("Combat")),
                    ((int)ESkillClass.Practical, Loc.Eft("Practical")),
                    ((int)ESkillClass.Special, Loc.Eft("Special"))
                };
                float fx = 0.34f;
                foreach (var (c, lbl) in cats)
                {
                    int capturedC = c;
                    bool sel = _skillCategoryFilter == capturedC;
                    var cb = FastMenuWidgets.CreateButton(filterBar.transform, _font, lbl, 12f,
                        sel ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                        sel ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                        {
                            _skillCategoryFilter = capturedC;
                            RebuildActiveTab();
                        });
                    var cbrt = cb.GetComponent<RectTransform>();
                    cbrt.anchorMin = new Vector2(fx, 0.12f);
                    cbrt.anchorMax = new Vector2(fx + 0.105f, 0.88f);
                    cbrt.offsetMin = Vector2.zero;
                    cbrt.offsetMax = Vector2.zero;
                    fx += 0.11f;
                }
            }

            // 2-column scrollable grid of skills (0.00 .. 1.00 X, 0.00 .. 0.75 Y)
            var listPanel = FastMenuWidgets.CreatePanel("SkillsListPanel", _contentHost,
                new Vector2(0f, 0f), new Vector2(1f, 0.75f),
                new Color(0.035f, 0.04f, 0.045f, 0.96f), FastMenuWidgets.BorderOlive);
            var (_, content) = FastMenuWidgets.CreateVerticalScroll(listPanel.transform, "SkillsScroll");
            var glg = content.gameObject.AddComponent<GridLayoutGroup>();
            glg.padding = new RectOffset(10, 16, 10, 10);
            glg.spacing = new Vector2(12f, 8f);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.cellSize = new Vector2(560f, 56f);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (!_showMastering)
            {
                var skills = prof.Skills?.Skills;
                if (skills == null) return;
                foreach (var sk in skills)
                {
                    if (sk == null || sk.Locked) continue;
                    if (sk.Id == ESkillId.BotReload || sk.Id == ESkillId.BotSound ||
                        sk.Id.ToString().StartsWith("Bot", StringComparison.OrdinalIgnoreCase)) continue;
                    if (_skillCategoryFilter >= 0 && (int)sk.Class != _skillCategoryFilter) continue;

                    var card = FastMenuWidgets.CreatePanel($"Skill_{sk.Id}", content, Vector2.zero, Vector2.one,
                        new Color(0.07f, 0.075f, 0.085f, 0.95f), FastMenuWidgets.BorderOlive);

                    string classTag = sk.Class switch
                    {
                        ESkillClass.Physical => "Ph",
                        ESkillClass.Mental => "M",
                        ESkillClass.Combat => "C",
                        ESkillClass.Practical => "P",
                        _ => "S"
                    };
                    Color tagCol = sk.Class switch
                    {
                        ESkillClass.Physical => new Color(0.32f, 0.56f, 0.62f, 1f),
                        ESkillClass.Mental => new Color(0.45f, 0.62f, 0.42f, 1f),
                        ESkillClass.Combat => new Color(0.75f, 0.35f, 0.28f, 1f),
                        ESkillClass.Practical => new Color(0.68f, 0.58f, 0.32f, 1f),
                        _ => FastMenuWidgets.BorderOlive
                    };

                    var badge = FastMenuWidgets.CreatePanel("ClassBadge", card.transform,
                        new Vector2(0.015f, 0.12f), new Vector2(0.11f, 0.88f),
                        new Color(0.11f, 0.12f, 0.14f, 1f), tagCol);
                    Sprite? skillSprite = null;
                    try
                    {
                        var dict = EFTHardSettings.Instance?.StaticIcons?.SkillIdSprites;
                        if (dict != null) dict.TryGetValue(sk.Id, out skillSprite);
                    }
                    catch { }
                    if (skillSprite != null)
                    {
                        var iconGo = FastMenuWidgets.CreateRect("SkillIcon", badge.transform,
                            new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.94f), Color.white);
                        var iconImg = iconGo.GetComponent<Image>();
                        iconImg.sprite = skillSprite;
                        iconImg.preserveAspect = true;
                        iconImg.raycastTarget = false;
                    }
                    else
                    {
                        FastMenuWidgets.CreateText(badge.transform, _font, classTag, 13f,
                            new Vector2(0f, 0.30f), new Vector2(1f, 1f), TextAlignmentOptions.Center, tagCol);
                    }
                    var lvlTxt = FastMenuWidgets.CreateText(badge.transform, _font, sk.SummaryLevel.ToString(), 12f,
                        new Vector2(0f, 0f), new Vector2(0.94f, 0.38f), TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                    lvlTxt.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.95f);

                    string skName = Loc.Key(sk.Id.ToString());
                    FastMenuWidgets.CreateText(card.transform, _font, skName, 12f,
                        new Vector2(0.13f, 0.54f), new Vector2(0.75f, 0.94f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

                    var progBg = FastMenuWidgets.CreateRect("SkillProgBg", card.transform,
                        new Vector2(0.13f, 0.34f), new Vector2(0.97f, 0.50f), new Color(0.14f, 0.15f, 0.17f, 1f));
                    FastMenuWidgets.CreateRect("SkillProgFill", progBg.transform,
                        Vector2.zero, new Vector2(Mathf.Clamp01(sk.LevelProgress), 1f),
                        sk.IsEliteLevel ? FastMenuWidgets.TextGold : new Color(0.48f, 0.72f, 0.24f, 1f));

                    FastMenuWidgets.CreateText(card.transform, _font,
                        sk.IsEliteLevel ? Loc.T("Уровень: ЭЛИТА (51)", "Level: ELITE (51)") : Loc.T($"Уровень: {sk.SummaryLevel}", $"Level: {sk.SummaryLevel}"), 12f,
                        new Vector2(0.13f, 0.04f), new Vector2(0.55f, 0.32f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);

                    int reqExp = Math.Max(10, sk.LevelExp);
                    float curPts = sk.LevelProgress * reqExp;
                    FastMenuWidgets.CreateText(card.transform, _font,
                        sk.IsEliteLevel ? Loc.Eft("ragfair/MAX.") : $"{curPts:0.##}/{reqExp}", 12f,
                        new Vector2(0.65f, 0.04f), new Vector2(0.97f, 0.32f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextBeige);

                    var skHover = card.AddComponent<HideoutReqHover>();
                    skHover.CanvasRoot = transform.root;
                    skHover.Font = _font;
                    skHover.Text = BuildSkillTooltipText(sk, skName, curPts, reqExp);
                }
            }
            else
            {
                var mastering = prof.Skills?.Mastering;
                if (mastering == null) return;
                foreach (var kv in mastering)
                {
                    var ms = kv.Value;
                    if (ms == null) continue;
                    var card = FastMenuWidgets.CreatePanel($"Master_{kv.Key}", content, Vector2.zero, Vector2.one,
                        new Color(0.07f, 0.075f, 0.085f, 0.95f), FastMenuWidgets.BorderOlive);

                    string wName = Loc.Key(kv.Key);
                    FastMenuWidgets.CreateText(card.transform, _font, $"{wName}  ({Loc.Eft("LVLKILLLIST")} {ms.Level + 1})", 12f,
                        new Vector2(0.03f, 0.52f), new Vector2(0.75f, 0.94f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

                    var progBg = FastMenuWidgets.CreateRect("MsProgBg", card.transform,
                        new Vector2(0.03f, 0.28f), new Vector2(0.97f, 0.46f), new Color(0.14f, 0.15f, 0.17f, 1f));
                    FastMenuWidgets.CreateRect("MsProgFill", progBg.transform,
                        Vector2.zero, new Vector2(Mathf.Clamp01(ms.LevelProgress), 1f), FastMenuWidgets.TextGold);

                    FastMenuWidgets.CreateText(card.transform, _font,
                        $"{ms.Current:0}/{ms.LevelingThreshold}", 10f,
                        new Vector2(0.60f, 0.04f), new Vector2(0.97f, 0.28f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextBeige);

                    var msHover = card.AddComponent<HideoutReqHover>();
                    msHover.CanvasRoot = transform.root;
                    msHover.Font = _font;
                    msHover.Text = Loc.T(
                        $"<color=#E0C060>Владение оружием: {wName}</color>\nУровень владения: {ms.Level + 1}\nПрогресс: {ms.Current:0} / {ms.LevelingThreshold}\n<color=#7CC850>• Повышает удобство анимаций перезарядки и позволяет перезаряжаться во время прицеливания</color>",
                        $"<color=#E0C060>Weapon mastering: {wName}</color>\nMastering level: {ms.Level + 1}\nProgress: {ms.Current:0} / {ms.LevelingThreshold}\n<color=#7CC850>• Improves reload animations and allows reloading while aiming</color>");
                }
            }
        }

        private static string BuildSkillTooltipText(EFT.Skill sk, string skName, float curPts, int reqExp)
        {
            var sb = new System.Text.StringBuilder();
            string classRu = sk.Class switch
            {
                ESkillClass.Physical => Loc.Eft("Physical"),
                ESkillClass.Mental => Loc.Eft("Mental"),
                ESkillClass.Combat => Loc.Eft("Combat"),
                ESkillClass.Practical => Loc.Eft("Practical"),
                _ => Loc.Eft("Special")
            };
            string lvLabel = sk.IsEliteLevel ? Loc.T("ЭЛИТНЫЙ УРОВЕНЬ (51)", "ELITE LEVEL (51)") : Loc.T($"Уровень {sk.SummaryLevel}", $"Level {sk.SummaryLevel}");
            sb.AppendLine($"<size=13><color=#E0C060>{skName}</color></size>  <color=#9E9888>({classRu} • {lvLabel})</color>");
            if (!sk.IsEliteLevel)
                sb.AppendLine($"<color=#9E9888>{Loc.T("Прогресс уровня", "Level progress")}:</color> <color=#E8E2D0>{curPts:0.##} / {reqExp}</color>");

            string descKey1 = $"{sk.Id}Description";
            string desc = Loc.TryEftRaw(descKey1, out var d1) ? d1 : "";
            if (string.IsNullOrEmpty(desc))
            {
                string descKey2 = $"{sk.Id} Description";
                desc = Loc.TryEftRaw(descKey2, out var d2) ? d2 : "";
            }
            if (!string.IsNullOrEmpty(desc))
                sb.AppendLine($"\n<color=#C8C2B4>{desc}</color>");

            if (sk.Buffs != null && sk.Buffs.Length > 0)
            {
                var regularLines = new List<string>();
                var eliteLines = new List<string>();
                foreach (var bf in sk.Buffs)
                {
                    if (bf == null || bf.HidenForPlayers) continue;
                    string rawId = bf.Id.ToString();
                    string loc = Loc.Key(rawId);
                    if (string.IsNullOrEmpty(loc)) loc = rawId;
                    bool isElite = bf.BuffType != EFT.SkillManager.EBuffType.Simple;

                    string valText = "";
                    object? vObj = bf.ValueObj;
                    if (vObj is float fv)
                    {
                        if (Math.Abs(fv) > 0.0001f)
                        {
                            bool showAsPct = Math.Abs(fv) <= 1.5f && Math.Abs(fv - Mathf.Round(fv)) > 0.0001f;
                            valText = showAsPct ? $"{fv * 100f:0.#}%" : $"{fv:0.#}";
                        }
                    }
                    else if (vObj is double dv)
                    {
                        if (Math.Abs(dv) > 0.0001)
                        {
                            bool showAsPct = Math.Abs(dv) <= 1.5 && Math.Abs(dv - Math.Round(dv)) > 0.0001;
                            valText = showAsPct ? $"{dv * 100.0:0.#}%" : $"{dv:0.#}";
                        }
                    }
                    else if (vObj is int iv && iv != 0)
                    {
                        valText = iv.ToString();
                    }

                    string line;
                    if (loc.Contains("{0}"))
                        line = string.Format(loc, string.IsNullOrEmpty(valText) ? "0" : valText);
                    else if (!string.IsNullOrEmpty(valText))
                        line = $"{loc}: <color=#7CC850>{valText}</color>";
                    else
                        line = loc;

                    if (isElite)
                    {
                        string eCol = sk.IsEliteLevel ? "#E0C060" : "#8C8678";
                        eliteLines.Add($"<color={eCol}>★ {Loc.Eft("rank_09")}: {line}</color>");
                    }
                    else
                    {
                        regularLines.Add($"• {line}");
                    }
                }

                if (regularLines.Count > 0)
                {
                    sb.AppendLine($"\n<color=#E0C060>{Loc.T("Эффекты навыка", "Skill effects")}:</color>");
                    foreach (var l in regularLines) sb.AppendLine(l);
                }
                if (eliteLines.Count > 0)
                {
                    sb.AppendLine($"\n<color=#E0C060>{Loc.T("Элитные бонусы", "Elite bonuses")} {(sk.IsEliteLevel ? Loc.T("(активны)", "(active)") : Loc.T("(на 51 ур.)", "(at lv 51)"))}:</color>");
                    foreach (var l in eliteLines) sb.AppendLine(l);
                }
            }

            return sb.ToString().TrimEnd();
        }

        // =====================================================================
        // 4. ПРЕСТИЖ (Image 5)
        // =====================================================================
        private void BuildPrestigeTab()
        {
            var prof = _profile ?? CustomDragState.EftSession?.Profile;
            if (prof == null) return;

            int currentPrestige = prof.PrestigeLevel;
            var pCtrl = CustomDragState.PrestigeController;
            var pLevels = pCtrl?.ConditionalBook?.Cast<EFT.Prestige.PrestigeLevel>().Where(p => p != null).ToList()
                          ?? new List<EFT.Prestige.PrestigeLevel>();

            var globalCfg = Comfort.Common.Singleton<EFT.GlobalConfiguration>.Instantiated
                ? Comfort.Common.Singleton<EFT.GlobalConfiguration>.Instance
                : null;
            var pTemplates = globalCfg?.PrestigeSettings?.Templates;
            int maxPrestigeLevels = Math.Max(4, Math.Max(pLevels.Count, pTemplates?.Count ?? 0));
            _selectedPrestigeLevel = Math.Clamp(_selectedPrestigeLevel, 1, maxPrestigeLevels);

            var activePrestigeObj = pLevels.ElementAtOrDefault(_selectedPrestigeLevel - 1);
            var activePrestigeTpl = activePrestigeObj?.Template ?? pTemplates?.ElementAtOrDefault(_selectedPrestigeLevel - 1);

            if (globalCfg?.PrestigeSettings != null && CustomDragState.EftSession != null)
            {
                try
                {
                    HarmonyLib.AccessTools.Method(CustomDragState.EftSession.GetType(), "GetPrestigeRewardIcons")
                        ?.Invoke(CustomDragState.EftSession, new object[] { globalCfg.PrestigeSettings });
                }
                catch { }
            }

            // 1. Left Column (0.00 .. 0.24 X, 0.12 .. 1.00 Y): УСЛОВИЯ РАЗБЛОКИРОВКИ
            var leftPanel = FastMenuWidgets.CreatePanel("PrestigeConditionsPanel", _contentHost,
                new Vector2(0f, 0.12f), new Vector2(0.24f, 1f),
                new Color(0.04f, 0.045f, 0.055f, 0.96f), FastMenuWidgets.BorderOlive);

            // Prestige Crest Header in Left Column
            Sprite? crestSprite = TryGetPrestigeCrestSprite(_selectedPrestigeLevel);
            if (crestSprite != null)
            {
                var crestGo = FastMenuWidgets.CreateRect("PrestigeCrest", leftPanel.transform,
                    new Vector2(0.04f, 0.915f), new Vector2(0.18f, 0.99f), Color.white);
                var cImg = crestGo.GetComponent<Image>();
                cImg.sprite = crestSprite;
                cImg.preserveAspect = true;
                cImg.raycastTarget = false;
            }
            else if (activePrestigeTpl != null && CustomDragState.EftSession is EFT.IImageLoader hdrLoader)
            {
                var crestGo = FastMenuWidgets.CreateRect("PrestigeCrest", leftPanel.transform,
                    new Vector2(0.04f, 0.915f), new Vector2(0.18f, 0.99f), Color.white);
                var cImg = crestGo.GetComponent<Image>();
                cImg.preserveAspect = true;
                cImg.raycastTarget = false;
                _ = activePrestigeTpl.GetAndAssignIcon(hdrLoader, cImg, true, System.Threading.CancellationToken.None);
            }

            leftPanel.AddComponent<RectMask2D>();

            FastMenuWidgets.CreateText(leftPanel.transform, _font, Loc.T($"УСЛОВИЯ (ПРЕСТИЖ {_selectedPrestigeLevel})", $"CONDITIONS (PRESTIGE {_selectedPrestigeLevel})"), 12f,
                new Vector2(0.20f, 0.92f), new Vector2(0.97f, 0.99f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var (condScroll, condContent) = FastMenuWidgets.CreateVerticalScroll(leftPanel.transform, "PrestigeCondScroll");
            var crt = condScroll.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.02f, 0.02f);
            crt.anchorMax = new Vector2(0.95f, 0.905f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            condScroll.horizontal = false;
            condContent.anchorMin = new Vector2(0f, 1f);
            condContent.anchorMax = new Vector2(1f, 1f);
            condContent.pivot = new Vector2(0.5f, 1f);
            condContent.offsetMin = Vector2.zero;
            condContent.offsetMax = Vector2.zero;
            condContent.sizeDelta = new Vector2(0f, 0f);
            var cvlg = condContent.gameObject.AddComponent<VerticalLayoutGroup>();
            cvlg.padding = new RectOffset(6, 10, 6, 6);
            cvlg.spacing = 6f;
            cvlg.childControlWidth = true;
            cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            condContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            bool allConditionsMet = PopulatePrestigeConditions(condContent, prof, activePrestigeObj, activePrestigeTpl, _selectedPrestigeLevel);

            // 2. Center Column (0.25 .. 0.68 X, 0.12 .. 1.00 Y): НАГРАДЫ ЗА ОТКРЫТИЕ ПРЕСТИЖА (scrollable grid)
            var centerPanel = FastMenuWidgets.CreatePanel("PrestigeRewardsPanel", _contentHost,
                new Vector2(0.25f, 0.12f), new Vector2(0.68f, 1f),
                new Color(0.04f, 0.045f, 0.055f, 0.96f), FastMenuWidgets.BorderOlive);
            centerPanel.AddComponent<RectMask2D>();

            FastMenuWidgets.CreateText(centerPanel.transform, _font,
                Loc.T($"НАГРАДЫ ЗА ОТКРЫТИЕ ПРЕСТИЖА (УРОВЕНЬ {_selectedPrestigeLevel})", $"PRESTIGE REWARDS (LEVEL {_selectedPrestigeLevel})"), 12f,
                new Vector2(0.03f, 0.92f), new Vector2(0.97f, 0.99f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var (rewScrollGo, rewardsGridContent) = FastMenuWidgets.CreateVerticalScroll(centerPanel.transform, "PrestigeRewardsScroll");
            var rsrt = rewScrollGo.GetComponent<RectTransform>();
            rsrt.anchorMin = new Vector2(0.015f, 0.02f);
            rsrt.anchorMax = new Vector2(0.985f, 0.91f);
            rsrt.offsetMin = Vector2.zero;
            rsrt.offsetMax = Vector2.zero;
            var rglg = rewardsGridContent.gameObject.AddComponent<GridLayoutGroup>();
            rglg.padding = new RectOffset(8, 12, 8, 8);
            rglg.spacing = new Vector2(10f, 10f);
            rglg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            rglg.constraintCount = 3;
            rglg.cellSize = new Vector2(158f, 128f);
            rewardsGridContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var rewardEntries = BuildPrestigeRewardEntries(activePrestigeObj, activePrestigeTpl, _selectedPrestigeLevel);
            if (_selectedPrestigeRewardIdx >= rewardEntries.Count) _selectedPrestigeRewardIdx = 0;

            for (int i = 0; i < rewardEntries.Count; i++)
            {
                int capturedIdx = i;
                var entry = rewardEntries[i];
                bool sel = i == _selectedPrestigeRewardIdx;
                var card = FastMenuWidgets.CreatePanel($"PReward_{i}", rewardsGridContent, Vector2.zero, Vector2.one,
                    sel ? new Color(0.15f, 0.17f, 0.14f, 0.98f) : new Color(0.08f, 0.09f, 0.10f, 0.94f),
                    sel ? FastMenuWidgets.TextGold : FastMenuWidgets.BorderOlive);

                if (entry.RewardObj != null && CustomDragState.EftSession is EFT.IImageLoader imgLoader)
                {
                    var ic = FastMenuWidgets.CreateRect("Icon", card.transform, new Vector2(0.10f, 0.08f), new Vector2(0.90f, 0.66f), Color.white);
                    var img = ic.GetComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    entry.RewardObj.GetAndAssignIcon(imgLoader, img, true, System.Threading.CancellationToken.None);
                }
                else if (entry.PreviewItem != null)
                {
                    var ic = FastMenuWidgets.CreateRect("Icon", card.transform, new Vector2(0.12f, 0.10f), new Vector2(0.88f, 0.66f), Color.white);
                    var img = ic.GetComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    CustomDragState.BindItemIcon(img, entry.PreviewItem);
                }
                else if (crestSprite != null)
                {
                    var ic = FastMenuWidgets.CreateRect("Icon", card.transform, new Vector2(0.20f, 0.10f), new Vector2(0.80f, 0.66f), Color.white);
                    var img = ic.GetComponent<Image>();
                    img.sprite = crestSprite;
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                }
                else
                {
                    FastMenuWidgets.CreateText(card.transform, _font, $"★ {_selectedPrestigeLevel}", 26f,
                        new Vector2(0.1f, 0.15f), new Vector2(0.9f, 0.68f),
                        TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                }

                var titleTmp = FastMenuWidgets.CreateText(card.transform, _font,
                    $"<size=12><color=#9E9888>{entry.Category}</color></size>\n<size=12><color=#E8E2D0>{entry.Title}</color></size>", 10f,
                    new Vector2(0.05f, 0.67f), new Vector2(0.95f, 0.97f),
                    TextAlignmentOptions.TopRight, FastMenuWidgets.TextBeige);
                titleTmp.overflowMode = TextOverflowModes.Ellipsis;

                var hover = card.AddComponent<HideoutReqHover>();
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
                hover.Text = $"<color=#E0C060>{entry.Title}</color>\n<color=#9E9888>{entry.Category}</color>\n{entry.Description}";

                card.AddComponent<Button>().onClick.AddListener(() =>
                {
                    _selectedPrestigeRewardIdx = capturedIdx;
                    RebuildActiveTab();
                });
            }

            // 3. Right Column (0.69 .. 1.00 X, 0.12 .. 1.00 Y): ПРОСМОТР НАГРАДЫ
            var rightPanel = FastMenuWidgets.CreatePanel("PrestigePreviewPanel", _contentHost,
                new Vector2(0.69f, 0.12f), new Vector2(1f, 1f),
                new Color(0.04f, 0.045f, 0.055f, 0.96f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(rightPanel.transform, _font, Loc.T("ПРОСМОТР НАГРАДЫ", "REWARD PREVIEW"), 12f,
                new Vector2(0.04f, 0.92f), new Vector2(0.96f, 0.99f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            if (rewardEntries.Count > 0)
            {
                var selReward = rewardEntries[_selectedPrestigeRewardIdx];
                FastMenuWidgets.CreateText(rightPanel.transform, _font,
                    $"<size=12><color=#9E9888>{selReward.Category}</color></size>\n<size=14.5><color=#E8E2D0>{selReward.Title}</color></size>", 12f,
                    new Vector2(0.04f, 0.79f), new Vector2(0.96f, 0.91f),
                    TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);

                var bigBox = FastMenuWidgets.CreatePanel("RewardBigPreview", rightPanel.transform,
                    new Vector2(0.04f, 0.30f), new Vector2(0.96f, 0.77f),
                    new Color(0.07f, 0.08f, 0.09f, 0.95f), FastMenuWidgets.BorderOlive);
                if (selReward.RewardObj != null && CustomDragState.EftSession is EFT.IImageLoader bigLoader)
                {
                    var ic = FastMenuWidgets.CreateRect("BigIcon", bigBox.transform, new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.94f), Color.white);
                    var img = ic.GetComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    selReward.RewardObj.GetAndAssignImage(bigLoader, img, true, System.Threading.CancellationToken.None);
                }
                else if (selReward.PreviewItem != null)
                {
                    var ic = FastMenuWidgets.CreateRect("BigIcon", bigBox.transform, new Vector2(0.10f, 0.10f), new Vector2(0.90f, 0.90f), Color.white);
                    var img = ic.GetComponent<Image>();
                    img.preserveAspect = true;
                    CustomDragState.BindItemIcon(img, selReward.PreviewItem);
                }
                else if (crestSprite != null)
                {
                    var ic = FastMenuWidgets.CreateRect("BigIcon", bigBox.transform, new Vector2(0.16f, 0.10f), new Vector2(0.84f, 0.90f), Color.white);
                    var img = ic.GetComponent<Image>();
                    img.sprite = crestSprite;
                    img.preserveAspect = true;
                }
                else
                {
                    FastMenuWidgets.CreateText(bigBox.transform, _font, $"{Loc.Eft("PRESTIGE", "ПРЕСТИЖ", "PRESTIGE")} {_selectedPrestigeLevel}\n★", 28f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                }

                FastMenuWidgets.CreateText(rightPanel.transform, _font,
                    $"<color=#9E9888>{Loc.T("ДОСТУПНО В РЕЖИМАХ", "AVAILABLE IN")}:</color>  <color=#E0C060>PvP  |  PvE</color>\n\n<color=#9E9888>{Loc.Eft("Description")}:</color>\n{selReward.Description}", 10.5f,
                    new Vector2(0.04f, 0.03f), new Vector2(0.96f, 0.28f),
                    TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            }

            // 4. Bottom Bar (0.00 .. 1.00 X, 0.00 .. 0.11 Y): Prestige level crests + Status + ПОЛУЧИТЬ ПРЕСТИЖ button
            var botPanel = FastMenuWidgets.CreatePanel("PrestigeBottomBar", _contentHost,
                new Vector2(0f, 0f), new Vector2(1f, 0.11f),
                new Color(0.035f, 0.04f, 0.045f, 0.98f), FastMenuWidgets.BorderOlive);

            bool alreadyObtained = currentPrestige >= _selectedPrestigeLevel;
            bool isNextTargetLevel = _selectedPrestigeLevel == currentPrestige + 1;
            bool canClaimNow = !alreadyObtained && isNextTargetLevel && (allConditionsMet || (pCtrl != null && pCtrl.CanUpgrade));

            string statusMsg = alreadyObtained
                ? Loc.T($"✓ ПРЕСТИЖ {_selectedPrestigeLevel} УЖЕ ПОЛУЧЕН (текущий уровень Престижа: {currentPrestige})", $"✓ PRESTIGE {_selectedPrestigeLevel} ALREADY OBTAINED (current Prestige level: {currentPrestige})")
                : canClaimNow
                    ? Loc.T($"ВСЕ УСЛОВИЯ ВЫПОЛНЕНЫ — ДОСТУПНО ПОЛУЧЕНИЕ {currentPrestige + 1}-ГО УРОВНЯ ПРЕСТИЖА!", $"ALL CONDITIONS MET — PRESTIGE LEVEL {currentPrestige + 1} AVAILABLE!")
                    : !isNextTargetLevel
                        ? Loc.T($"Сначала откройте Престиж {currentPrestige + 1} (текущий: {currentPrestige})", $"Unlock Prestige {currentPrestige + 1} first (current: {currentPrestige})")
                        : Loc.T("ВЫПОЛНИТЕ ВСЕ УСЛОВИЯ СЛЕВА ДЛЯ ПОЛУЧЕНИЯ ПРЕСТИЖА", "COMPLETE ALL CONDITIONS ON THE LEFT TO CLAIM PRESTIGE");
            Color statusCol = (alreadyObtained || canClaimNow) ? FastMenuWidgets.TextGreen : new Color(0.92f, 0.36f, 0.32f, 1f);

            FastMenuWidgets.CreateText(botPanel.transform, _font, statusMsg, 12f,
                new Vector2(0.02f, 0.62f), new Vector2(0.73f, 0.98f),
                TextAlignmentOptions.MidlineLeft, statusCol);

            for (int lv = 1; lv <= maxPrestigeLevels; lv++)
            {
                int capturedLv = lv;
                bool isSel = _selectedPrestigeLevel == lv;
                bool isUnlockedLv = currentPrestige >= lv;
                float bx = 0.02f + (lv - 1) * 0.105f;
                var lvBtn = FastMenuWidgets.CreateButton(botPanel.transform, _font, "", 12f,
                    isSel ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    isSel ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        _selectedPrestigeLevel = capturedLv;
                        _selectedPrestigeRewardIdx = 0;
                        RebuildActiveTab();
                    });
                var lrt = lvBtn.GetComponent<RectTransform>();
                lrt.anchorMin = new Vector2(bx, 0.08f);
                lrt.anchorMax = new Vector2(bx + 0.098f, 0.58f);
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = Vector2.zero;

                var lvSp = TryGetPrestigeCrestSprite(lv);
                if (lvSp != null)
                {
                    var spGo = FastMenuWidgets.CreateRect("LvIcon", lvBtn.transform, new Vector2(0.06f, 0.08f), new Vector2(0.38f, 0.92f), Color.white);
                    var spImg = spGo.GetComponent<Image>();
                    spImg.sprite = lvSp;
                    spImg.preserveAspect = true;
                    spImg.raycastTarget = false;
                }
                else
                {
                    var tplLv = pLevels.ElementAtOrDefault(lv - 1)?.Template ?? pTemplates?.ElementAtOrDefault(lv - 1);
                    if (tplLv != null && CustomDragState.EftSession is EFT.IImageLoader lvLoader)
                    {
                        var spGo = FastMenuWidgets.CreateRect("LvIcon", lvBtn.transform, new Vector2(0.06f, 0.08f), new Vector2(0.38f, 0.92f), Color.white);
                        var spImg = spGo.GetComponent<Image>();
                        spImg.preserveAspect = true;
                        spImg.raycastTarget = false;
                        _ = tplLv.GetAndAssignIcon(lvLoader, spImg, true, System.Threading.CancellationToken.None);
                    }
                }
                FastMenuWidgets.CreateText(lvBtn.transform, _font,
                    isUnlockedLv ? $"{Loc.Eft("LVLKILLLIST")} {lv} ✓" : $"{Loc.Eft("LVLKILLLIST")} {lv}", 11.5f,
                    new Vector2(0.38f, 0f), new Vector2(0.96f, 1f),
                    TextAlignmentOptions.Center, isSel ? FastMenuWidgets.TextGold : (isUnlockedLv ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextBeige));
            }

            var obtainBtn = FastMenuWidgets.CreateButton(botPanel.transform, _font,
                alreadyObtained ? Loc.T("ПОЛУЧЕНО ✓", "OBTAINED ✓") : Loc.T("ПОЛУЧИТЬ ПРЕСТИЖ", "OBTAIN PRESTIGE"), 12f,
                canClaimNow ? FastMenuWidgets.BtnActive : new Color(0.14f, 0.15f, 0.16f, 0.80f),
                canClaimNow ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim, () =>
                {
                    if (!canClaimNow) return;
                    ShowPrestigeConfirmPopup(prof, _selectedPrestigeLevel);
                });
            obtainBtn.interactable = canClaimNow;
            var ort = obtainBtn.GetComponent<RectTransform>();
            ort.anchorMin = new Vector2(0.75f, 0.14f);
            ort.anchorMax = new Vector2(0.985f, 0.86f);
            ort.offsetMin = Vector2.zero;
            ort.offsetMax = Vector2.zero;
        }

        private static Sprite? TryGetPrestigeCrestSprite(int prestigeLevel)
        {
            try
            {
                var dict = EFTHardSettings.Instance?.ChatSpecialIconSettings?.PrestigeIcons;
                if (dict != null && dict.TryGetValue(prestigeLevel, out var data) && data != null)
                    return data.BigIcon ?? data.ConformationIcon ?? data.SmallIcon;
            }
            catch { }
            return null;
        }

        private void ShowPrestigeConfirmPopup(Profile prof, int nextPrestigeLv)
        {
            if (_prestigeConfirmPopup != null) Destroy(_prestigeConfirmPopup);
            _prestigeConfirmPopup = FastMenuWidgets.CreatePanel("PrestigeConfirmPopup", transform.root,
                new Vector2(0.28f, 0.30f), new Vector2(0.72f, 0.70f),
                new Color(0.045f, 0.05f, 0.06f, 0.99f), FastMenuWidgets.TextGold);
            _prestigeConfirmPopup.transform.SetAsLastSibling();

            FastMenuWidgets.CreateText(_prestigeConfirmPopup.transform, _font,
                Loc.T(
                    $"<size=16><color=#E0C060>ПОЛУЧЕНИЕ ПРЕСТИЖА — УРОВЕНЬ {nextPrestigeLv}</color></size>\n\n" +
                    "При получении нового уровня Престижа на ваш аккаунт навсегда начисляются все награды, значок Престижа, жесты, жетон, повязка, оформление Убежища и бонусы характеристик.\n\n" +
                    "<color=#E89850>Внимание: как и в оригинальном Escape from Tarkov, переход на новый Престиж сбрасывает текущий прогресс ЧВК (с сохранением всех вечных наград Престижа и достижений).</color>\n\nПодтвердить получение Престижа?",
                    $"<size=16><color=#E0C060>OBTAIN PRESTIGE — LEVEL {nextPrestigeLv}</color></size>\n\n" +
                    "Obtaining a new Prestige level permanently grants your account all rewards, Prestige badge, gestures, dogtag, armband, Hideout customization, and stat bonuses.\n\n" +
                    "<color=#E89850>Warning: just like in Escape from Tarkov, advancing Prestige resets your current PMC progress (while keeping all permanent Prestige rewards and achievements).</color>\n\nConfirm Prestige?"),
                12f, new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.94f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            TextMeshProUGUI? errTxt = FastMenuWidgets.CreateText(_prestigeConfirmPopup.transform, _font, "", 12f,
                new Vector2(0.05f, 0.17f), new Vector2(0.95f, 0.25f),
                TextAlignmentOptions.Center, new Color(0.92f, 0.35f, 0.32f, 1f));

            Button confirmBtn = null!;
            confirmBtn = FastMenuWidgets.CreateButton(_prestigeConfirmPopup.transform, _font, Loc.T("ПОДТВЕРДИТЬ ПРЕСТИЖ", "CONFIRM PRESTIGE"), 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                {
                    var session = CustomDragState.EftSession;
                    if (session == null) return;
                    confirmBtn.interactable = false;
                    if (errTxt != null) { errTxt.color = FastMenuWidgets.TextGold; errTxt.text = Loc.T("Получение Престижа...", "Obtaining Prestige..."); }
                    try
                    {
                        await session.FlushOperationQueue();
                        var obtainTask = session.ObtainPrestige(Array.Empty<PrestigeObtainData>());
                        var doneTask = await System.Threading.Tasks.Task.WhenAny(obtainTask, System.Threading.Tasks.Task.Delay(15000));
                        if (doneTask != obtainTask)
                        {
                            if (errTxt != null) { errTxt.color = new Color(0.92f, 0.35f, 0.32f, 1f); errTxt.text = Loc.T("Таймаут ответа сервера при получении Престижа.", "Server response timeout while obtaining Prestige."); }
                            confirmBtn.interactable = true;
                            return;
                        }
                        var res = await obtainTask;
                        if (res.Failed)
                        {
                            if (errTxt != null) { errTxt.color = new Color(0.92f, 0.35f, 0.32f, 1f); errTxt.text = $"{Loc.T("Ошибка сервера", "Server error")}: {res.Error}"; }
                            confirmBtn.interactable = true;
                            return;
                        }
                        await session.FlushOperationQueue();
                        if (_prestigeConfirmPopup != null) { Destroy(_prestigeConfirmPopup); _prestigeConfirmPopup = null; }
                        var app = Comfort.Common.Singleton<EFT.TarkovApplication>.Instance;
                        if (app != null)
                        {
                            FastMenuUI.HideForBackendRecreate(Loc.T("ПРЕСТИЖ ПОЛУЧЕН — ПЕРЕХОД К СОЗДАНИЮ ПЕРСОНАЖА...", "PRESTIGE OBTAINED — GOING TO CHARACTER CREATION..."));
                            await app.RecreateCurrentBackend();
                            return;
                        }
                        try { await session.GetProfiles(); } catch { }
                        _profile = session.Profile ?? prof;
                        _selectedPrestigeLevel = Math.Max(nextPrestigeLv, _profile?.PrestigeLevel ?? nextPrestigeLv);
                        RebuildActiveTab();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                    catch (Exception ex)
                    {
                        if (errTxt != null) { errTxt.color = new Color(0.92f, 0.35f, 0.32f, 1f); errTxt.text = $"{Loc.Eft("Error")}: {ex.Message}"; }
                        confirmBtn.interactable = true;
                    }
                });
            var yrt = confirmBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.08f, 0.04f);
            yrt.anchorMax = new Vector2(0.48f, 0.16f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var cancelBtn = FastMenuWidgets.CreateButton(_prestigeConfirmPopup.transform, _font, Loc.Eft("Cancel").ToUpperInvariant(), 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    if (_prestigeConfirmPopup != null) { Destroy(_prestigeConfirmPopup); _prestigeConfirmPopup = null; }
                });
            var nrt = cancelBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.52f, 0.04f);
            nrt.anchorMax = new Vector2(0.92f, 0.16f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private bool PopulatePrestigeConditions(RectTransform container, Profile prof, EFT.Prestige.PrestigeLevel? pLevel, EFT.Prestige.PrestigeTemplate? pTpl, int targetLv)
        {
            bool allMet = true;
            IEnumerable<EFT.Quests.Condition>? rawConds = null;
            if (pLevel?.Conditions != null && pLevel.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var condList) && condList != null && condList.Count > 0)
                rawConds = condList;
            else if (pTpl?.Conditions != null && pTpl.Conditions.Count > 0)
                rawConds = pTpl.Conditions;

            if (rawConds != null)
            {
                foreach (var cond in rawConds)
                {
                    if (cond == null) continue;
                    bool done = pLevel?.CompletedConditions != null && pLevel.CompletedConditions.Contains(cond.id);
                    double cur = pLevel?.ProgressCheckers != null && pLevel.ProgressCheckers.TryGetValue(cond, out var chk)
                        ? chk.CurrentValue
                        : EvaluateConditionFallback(prof, cond);
                    double req = cond.value;
                    bool met = done || cur >= req;
                    if (!met) allMet = false;

                    string desc = ResolvePrestigeConditionName(cond);
                    string progTxt = req > 1 ? $"{cur:0}/{req:0}" : (met ? Loc.T("✓ Выполнено", "✓ Completed") : "0/1");
                    AddPrestigeConditionCard(container, desc, progTxt, met);
                }
                return allMet;
            }

            // Default authentic Tarkov Prestige conditions display when server template conditions are not populated
            int pLv = prof.Info?.Level ?? 1;
            int reqLv = 55;
            if (pLv < reqLv) allMet = false;
            AddPrestigeConditionCard(container, Loc.Eft("Conditional/ConditionLevel/Type"), $"{pLv}/{reqLv}", pLv >= reqLv);

            bool collectorDone = prof.QuestsData != null && prof.QuestsData.Any(q => q != null && q.Id == "5c51aac186f77432ea65c552" && q.Status == EQuestStatus.Success);
            if (!collectorDone) allMet = false;
            AddPrestigeConditionCard(container, Loc.T("Задание: Коллекционер", "Quest: Collector"), collectorDone ? Loc.Eft("QuestStatusSuccess") : Loc.T("Не выполнено", "Incomplete"), collectorDone);

            int strLv = prof.Skills?.Strength?.SummaryLevel ?? 0;
            int endLv = prof.Skills?.Endurance?.SummaryLevel ?? 0;
            int chaLv = prof.Skills?.Charisma?.SummaryLevel ?? 0;
            if (strLv < 20 || endLv < 20 || chaLv < 15) allMet = false;
            AddPrestigeConditionCard(container, Loc.T("Умение: Сила", "Skill: Strength"), $"{strLv}/20", strLv >= 20);
            AddPrestigeConditionCard(container, Loc.T("Умение: Выносливость", "Skill: Endurance"), $"{endLv}/20", endLv >= 20);
            AddPrestigeConditionCard(container, Loc.T("Умение: Харизма", "Skill: Charisma"), $"{chaLv}/15", chaLv >= 15);

            var areas = CustomDragState.EftSession?.GetHideoutAreasInfo();
            int intelLv = areas?.FirstOrDefault(a => a.AreaType == EAreaType.IntelligenceCenter)?.Level ?? 0;
            int secLv = areas?.FirstOrDefault(a => a.AreaType == EAreaType.Security)?.Level ?? 0;
            int restLv = areas?.FirstOrDefault(a => a.AreaType == EAreaType.RestSpace)?.Level ?? 0;
            if (intelLv < 2 || secLv < 3 || restLv < 3) allMet = false;
            AddPrestigeConditionCard(container, Loc.T("Убежище: Разведцентр", "Hideout: Intelligence Center"), $"{intelLv}/2", intelLv >= 2);
            AddPrestigeConditionCard(container, Loc.T("Убежище: Безопасность", "Hideout: Security"), $"{secLv}/3", secLv >= 3);
            AddPrestigeConditionCard(container, Loc.T("Убежище: Зона отдыха", "Hideout: Rest Space"), $"{restLv}/3", restLv >= 3);

            long roubles = prof.Inventory?.Stash?.GetAllItems()
                .Where(i => i != null && i.StringTemplateId == "5449016a4bdc2d6f028b456f")
                .Sum(i => (long)i.StackObjectsCount) ?? 0;
            long reqRub = 20000000L;
            if (roubles < reqRub) allMet = false;
            AddPrestigeConditionCard(container, Loc.T("Наличие: Рубли", "Stash: Roubles"), $"{roubles:N0} / {reqRub:N0}", roubles >= reqRub);

            return allMet;
        }

        private static bool TryCreateMongoId(string? s, out MongoID id)
        {
            if (LooksLikeRawMongoId(s))
            {
                id = new MongoID(s!);
                return true;
            }
            id = default;
            return false;
        }

        private static bool LooksLikeRawMongoId(string? s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 24) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        private static string ResolvePrestigeConditionName(EFT.Quests.Condition cond)
        {
            string idStr = cond.id.ToString();
            if (Loc.TryEftRaw($"{idStr} description", out var locDesc) && !LooksLikeRawMongoId(locDesc))
                return locDesc;

            if (Loc.MatchesGameCulture)
            {
                string fDesc = cond.FormattedDescription;
                if (!string.IsNullOrEmpty(fDesc) && !LooksLikeRawMongoId(fDesc))
                    return fDesc;
            }

            switch (cond)
            {
                case ConditionLevel:
                    return Loc.Eft("Conditional/ConditionLevel/Type");
                case ConditionSkill cs:
                    string sk = Loc.Key(cs.target);
                    return $"{Loc.Eft("QuestTypeSkill")}: {(string.IsNullOrEmpty(sk) ? cs.target : sk)}";
                case ConditionQuest cq:
                    string qn = Loc.TryEftRaw($"{cq.target} name", out var qnVal) ? qnVal : cq.target;
                    return $"{Loc.Eft("Task")}: {qn}";
                case ConditionHideoutArea cha:
                    return $"{Loc.Eft("HIDEOUT")}: {CustomHideoutView.GetAreaNameRu(cha.Area)}";
                case ConditionHandoverItem chi when chi.target != null && chi.target.Length > 0:
                    string hName = Loc.TplShortName(chi.target[0]);
                    return $"{Loc.Eft("Hand over", "Сдать", "Hand over")}: {hName}";
                case ConditionFindItem cfi when cfi.target != null && cfi.target.Length > 0:
                    string fName = Loc.TplShortName(cfi.target[0]);
                    return $"{Loc.T("Найти", "Find")}: {fName}";
                case ConditionTraderStanding cts:
                    string trN = Loc.TryEftRaw($"{cts.target} Nickname", out var trNVal) ? trNVal : cts.target;
                    return $"{Loc.Eft("Standing")}: {trN}";
                case ConditionTraderLoyalty ctl:
                    string trL = Loc.TryEftRaw($"{ctl.target} Nickname", out var trLVal) ? trLVal : ctl.target;
                    return $"{Loc.Eft("QuestTypeLoyalty")}: {trL}";
                case ConditionAchievementUnlocked cau:
                    string an = Loc.TryEftRaw($"{cau.target} name", out var anVal) ? anVal : cau.target;
                    return $"{Loc.T("Достижение", "Achievement")}: {an}";
            }

            if (Loc.TryEftRaw(idStr, out var locId) && !LooksLikeRawMongoId(locId))
                return locId;

            return cond.GetType().Name.Replace("Condition", "");
        }

        private void AddPrestigeConditionCard(RectTransform parent, string label, string progress, bool ok)
        {
            var row = FastMenuWidgets.CreatePanel($"PCond_{label}", parent, Vector2.zero, Vector2.one,
                new Color(0.07f, 0.08f, 0.09f, 0.92f), ok ? FastMenuWidgets.TextGreen : FastMenuWidgets.BorderOlive);
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 36f;
            le.minHeight = 36f;

            var lblTmp = FastMenuWidgets.CreateText(row.transform, _font, label, 12f,
                new Vector2(0.03f, 0f), new Vector2(0.64f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            lblTmp.enableWordWrapping = false;
            lblTmp.overflowMode = TextOverflowModes.Ellipsis;

            FastMenuWidgets.CreateText(row.transform, _font, progress, 12f,
                new Vector2(0.65f, 0f), new Vector2(0.97f, 1f),
                TextAlignmentOptions.MidlineRight, ok ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold);

            var hover = row.AddComponent<HideoutReqHover>();
            hover.CanvasRoot = transform.root;
            hover.Font = _font;
            string statusTxt = ok ? $"<color=#7CC850>{Loc.Eft("QuestStatusSuccess")}</color>" : $"<color=#E05050>{Loc.T("Не выполнено", "Incomplete")}</color>";
            hover.Text = $"<color=#E0C060>{label}</color>\n{Loc.Eft("Progress")}: {progress}\n{Loc.Eft("Status")}: {statusTxt}";
        }

        private static double EvaluateConditionFallback(Profile prof, EFT.Quests.Condition cond)
        {
            switch (cond)
            {
                case ConditionLevel:
                    return prof.Info?.Level ?? 1;
                case ConditionSkill cs:
                    return prof.Skills?.Skills?.FirstOrDefault(s => s != null && string.Equals(s.Id.ToString(), cs.target, StringComparison.OrdinalIgnoreCase))?.SummaryLevel ?? 0;
                case ConditionQuest cq:
                    return prof.QuestsData != null && prof.QuestsData.Any(q => q != null && q.Id == cq.target && q.Status == EQuestStatus.Success) ? 1 : 0;
                case ConditionHideoutArea cha:
                    return CustomDragState.EftSession?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == cha.Area)?.Level ?? 0;
                case ConditionHandoverItem chi when chi.target != null && chi.target.Length > 0:
                    return prof.Inventory?.Stash?.GetAllItems()?.Where(i => i != null && chi.target.Contains(i.StringTemplateId)).Sum(i => (double)i.StackObjectsCount) ?? 0;
                case ConditionPrestigeLevel:
                    return prof.PrestigeLevel;
            }
            return 0;
        }

        private List<(string Category, string Title, string Description, Item? PreviewItem, EFT.Prestige.PrestigeReward? RewardObj)> BuildPrestigeRewardEntries(
            EFT.Prestige.PrestigeLevel? pLevel, EFT.Prestige.PrestigeTemplate? pTpl, int lv)
        {
            var list = new List<(string Category, string Title, string Description, Item? PreviewItem, EFT.Prestige.PrestigeReward? RewardObj)>();
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var solver = Comfort.Common.Singleton<EFT.CustomizationSolver>.Instantiated
                ? Comfort.Common.Singleton<EFT.CustomizationSolver>.Instance
                : null;

            var tmplRewards = pLevel?.Template?.Rewards ?? pTpl?.Rewards;
            if (tmplRewards != null && tmplRewards.Count > 0)
            {
                foreach (var r in tmplRewards)
                {
                    if (r == null) continue;
                    var (cat, title, desc, item) = FormatPrestigeRewardDisplay(r, lv, factory, solver);
                    list.Add((cat, title, desc, item, r));
                }
            }
            else if (pLevel?.Rewards != null && pLevel.Rewards.TryGetValue(EQuestStatus.Success, out var rewards) && rewards != null && rewards.Count > 0)
            {
                foreach (var r in rewards)
                {
                    if (r == null) continue;
                    var pr = r as EFT.Prestige.PrestigeReward;
                    if (pr != null)
                    {
                        var (cat, title, desc, item) = FormatPrestigeRewardDisplay(pr, lv, factory, solver);
                        list.Add((cat, title, desc, item, pr));
                    }
                    else
                    {
                        Item? item = !string.IsNullOrEmpty(r.target) && factory != null ? factory.CreateItem(MongoID.Generate(), r.target, null) : null;
                        string title = item != null ? Loc.ItemName(item) : Loc.TplName(r.target);
                        string cat = Loc.Key(r.type.ToString());
                        string desc = item != null ? Loc.ItemDesc(item) : "";
                        if (string.IsNullOrEmpty(desc))
                            desc = Loc.T($"Уникальная награда за открытие {lv}-го уровня Престижа.", $"Unique reward for unlocking Prestige level {lv}.");
                        list.Add((cat, title, desc, item, null));
                    }
                }
            }

            if (list.Count == 0)
            {
                list.Add((Loc.Eft("ECustomizationItemCategory/Hideout"), Loc.T("Роскошный пол", "Luxury Floor"), Loc.T("Сделана ли эта плитка из мрамора или только прикидывается? Уникальное оформление пола Убежища за Престиж.", "Is this tile made of marble or just pretending? Unique Hideout floor customization for Prestige."), null, null));
                list.Add((Loc.Eft("ECustomizationItemCategory/Gesture"), Loc.Eft("RockGesture"), Loc.T("Особый жест «Камень» для общения и игры в камень-ножницы-бумага в рейде.", "Special \"Rock\" gesture for communication and rock-paper-scissors in raid."), null, null));
                list.Add((Loc.Eft("ECustomizationItemCategory/Gesture"), Loc.Eft("PaperGesture"), Loc.T("Особый жест «Бумага» для общения и игры в камень-ножницы-бумага в рейде.", "Special \"Paper\" gesture for communication and rock-paper-scissors in raid."), null, null));
                list.Add((Loc.Eft("ECustomizationItemCategory/Gesture"), Loc.Eft("ScissorGesture"), Loc.T("Особый жест «Ножницы» для общения и игры в камень-ножницы-бумага в рейде.", "Special \"Scissors\" gesture for communication and rock-paper-scissors in raid."), null, null));
                list.Add((Loc.Eft("Rewards/Type/Stats"), Loc.T("Харизма +1", "Charisma +1"), Loc.T("Постоянный бонус к базовому уровню умения «Харизма».", "Permanent bonus to base Charisma skill level."), null, null));
                list.Add((Loc.Eft("Dogtag"), Loc.T($"Армейский жетон (Престиж {lv})", $"Dogtag (Prestige {lv})"), Loc.T($"Уникальный стиль армейского жетона ЧВК за достижение {lv}-го уровня Престижа.", $"Unique PMC dogtag style for reaching Prestige level {lv}."), null, null));
                list.Add((Loc.Eft("UI/Quest/Reward/ItemCaption"), Loc.T($"Повязка на плечо (Престиж {lv})", $"Armband (Prestige {lv})"), Loc.T($"Эксклюзивная повязка на плечо за достижение {lv}-го уровня Престижа.", $"Exclusive armband for reaching Prestige level {lv}."), null, null));
                list.Add((Loc.Eft("ECustomizationItemCategory/MannequinPose"), Loc.Eft("Hideout/Mannequin/Pose/muscles_flex"), Loc.T("Новая поза для манекенов на стенде снаряжения в Убежище.", "New pose for mannequins on the Hideout Gear Rack."), null, null));
                list.Add((Loc.T("Уникальный идентификатор", "Unique Badge"), Loc.T($"Иконка Престижа {lv}", $"Prestige {lv} Icon"), Loc.T($"Специальный значок {lv}-го уровня Престижа рядом с вашим именем.", $"Special Prestige level {lv} icon next to your name."), null, null));
            }
            return list;
        }

        private static (string Category, string Title, string Description, Item? PreviewItem) FormatPrestigeRewardDisplay(
            EFT.Prestige.PrestigeReward r, int lv, EFT.ItemFactory? factory, EFT.CustomizationSolver? solver)
        {
            Item? item = null;
            string targetId = r.target ?? "";
            if (r.items != null && r.items.Length > 0 && factory != null)
            {
                var rootFi = r.items.FirstOrDefault(f => f != null && !f.parentId.HasValue) ?? r.items[0];
                if (rootFi != null)
                {
                    item = factory.CreateItem(MongoID.Generate(), rootFi._tpl, null);
                    if (string.IsNullOrEmpty(targetId)) targetId = rootFi._tpl;
                }
            }
            else if (!string.IsNullOrEmpty(targetId) && factory != null && factory.ItemTemplates != null &&
                     TryCreateMongoId(targetId, out var tMid) && factory.ItemTemplates.ContainsKey(tMid))
            {
                item = factory.CreateItem(MongoID.Generate(), tMid, null);
            }

            string catKey = $"ERewardType/{r.type}";
            string cat = Loc.TryEftRaw(catKey, out var catVal) ? catVal : Loc.Key(r.type.ToString());

            string title = item != null ? Loc.ItemName(item) : "";
            if (string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(targetId))
            {
                string[] tryKeys = { $"{targetId} Name", $"{targetId} name", targetId };
                foreach (var k in tryKeys)
                {
                    if (Loc.TryEftRaw(k, out var loc) && !LooksLikeRawMongoId(loc))
                    {
                        title = loc;
                        break;
                    }
                }
                if (string.IsNullOrEmpty(title) && solver != null && TryCreateMongoId(targetId, out var cMid))
                {
                    var suite = solver.GetSuite(cMid);
                    if (suite != null) title = GetSuiteDisplayName(suite, targetId);
                }
            }
            if (string.IsNullOrEmpty(title))
            {
                if (r.value > 0) title = $"+{r.value:0.#}";
                else title = Loc.T($"Награда Престижа {lv}", $"Prestige {lv} Reward");
            }

            string desc = item != null ? Loc.ItemDesc(item) : "";
            if (string.IsNullOrEmpty(desc) && !string.IsNullOrEmpty(targetId))
            {
                string dk = $"{targetId} Description";
                if (Loc.TryEftRaw(dk, out var dl) && !LooksLikeRawMongoId(dl))
                    desc = dl;
            }
            if (string.IsNullOrEmpty(desc))
                desc = Loc.T($"Постоянная награда аккаунта за открытие {lv}-го уровня Престижа.", $"Permanent account reward for unlocking Prestige level {lv}.");

            return (cat, title, desc, item);
        }
    }

    internal sealed class ClothingOfferRightClickPreview : MonoBehaviour, IPointerClickHandler
    {
        public Action? OnRightClick;
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right)
                OnRightClick?.Invoke();
        }
    }
}
