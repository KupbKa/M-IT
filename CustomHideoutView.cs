using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI.Builds;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomHideoutView : MonoBehaviour
    {
        private IEftSession? _session;
        private TMP_FontAsset? _font;
        private RectTransform _listContent = null!;
        private RectTransform _craftsContent = null!;
        private RectTransform _gridHostRt = null!;
        private GameObject _zoneControlsPanel = null!;
        private TextMeshProUGUI _craftsHeader = null!;
        private GameObject? _repeatPopup;
        private bool _gymQteActive;
        private float _gymCursor;
        private float _gymDelayTimer;
        private int _gymRound;
        private string _gymQteId = "";
        private EFT.Hideout.QuickTimeEvent[]? _gymEvents;
        private readonly List<bool> _gymResults = new();
        private RectTransform? _gymCursorRt;
        private RectTransform? _gymTargetZoneRt;
        private TextMeshProUGUI? _gymStatusTxt;
        private double _burnedFuelUnits;
        private TextMeshProUGUI? _genFuelText;
        private TextMeshProUGUI? _genActiveSlotFuelText;
        private double _genActiveSlotBaseFuel;
        private double _genActiveSlotMaxFuel;
        private TextMeshProUGUI? _airFilterHeaderText;
        private float _airFilterBurnedUnits;
        private int _selectedMannequinIdx;
        private ScrollRect? _craftsScrollRect;
        private Scrollbar? _craftsHScrollbar;

        private sealed class CraftHistoryEntry
        {
            public int AreaType;
            public string SchemeId = "";
            public string EndProductTpl = "";
            public string ItemName = "";
            public string AreaName = "";
        }

        private readonly List<(EFT.InventoryLogic.Grid Grid, RectTransform Rt, RectTransform PrevRt, Image PrevImg)> _areaGridPreviews = new();
        private readonly List<(EFT.InventoryLogic.Slot Slot, Image BorderImg)> _areaSlotBorders = new();
        private string? _activeScavCaseProdKey;
        private string? _activeCultistProdKey;
        private EFT.Hideout.ProductionSchemesCollection? _recipes;
        private int _selectedAreaType = -1;
        private readonly Dictionary<int, (TextMeshProUGUI TimerText, int CompleteUnix)> _areaTimers = new();
        private readonly Dictionary<int, int> _localCompleteUnix = new();
        private readonly Dictionary<string, int> _activeCrafts = new(); // schemeId -> completeUnix
        private readonly Dictionary<string, (TextMeshProUGUI Label, int CompleteUnix, Image Border)> _craftTileTimers = new();
        private readonly Dictionary<int, int> _areaMaxLevel = new();
        private readonly Dictionary<(int AreaType, int StageLevel), List<(EAreaType ReqArea, int ReqLevel)>> _stageAreaReqs = new();
        private readonly Dictionary<(int AreaType, int StageLevel), List<(string TplId, int Count, bool IsFir)>> _stageItemReqs = new();
        private readonly Dictionary<(int AreaType, int StageLevel), List<(string TraderId, int ReqLevel, bool UnlockOnly)>> _stageTraderReqs = new();
        private readonly Dictionary<(int AreaType, int StageLevel), List<(string SkillName, int ReqLevel)>> _stageSkillReqs = new();
        private readonly Dictionary<(int AreaType, int StageLevel), List<string>> _stageQuestReqs = new();
        private readonly Dictionary<(int AreaType, int StageLevel), int> _stageBuildTime = new();
        private readonly HashSet<int> _completingAreas = new();
        private float _nextTimerTick;

        internal static CustomHideoutView? ActiveInstance { get; private set; }
        internal bool IsHideoutTabActive => gameObject.activeInHierarchy;
        internal int SelectedAreaType => _selectedAreaType;

        public void SelectAreaByType(EAreaType areaType)
        {
            _selectedAreaType = (int)areaType;
            Refresh();
            RefreshCraftsGrid();
        }

        private EAreaType GetPreferred3DEntryArea()
        {
            var areas = _session?.GetHideoutAreasInfo();
            if (_selectedAreaType >= 0 && areas != null)
            {
                var sel = areas.FirstOrDefault(a => a != null && a.Type == _selectedAreaType);
                if (sel != null && sel.Level > 0)
                    return (EAreaType)_selectedAreaType;
            }
            if (areas != null)
            {
                var sr = areas.FirstOrDefault(a => a != null && a.AreaType == EAreaType.ShootingRange && a.Level > 0);
                if (sr != null) return EAreaType.ShootingRange;
                var anyBuilt = areas.FirstOrDefault(a => a != null && a.Level > 0);
                if (anyBuilt != null) return anyBuilt.AreaType;
            }
            return EAreaType.Security;
        }

        private static string GetLightPrefKey(string? profileId) =>
            $"FastMenu_HideoutLightLevel_{profileId ?? "default"}";

        internal static bool TryGetSavedLightingLevel(string? profileId, out EFT.Hideout.ELightingLevel level)
        {
            string key = GetLightPrefKey(profileId);
            if (PlayerPrefs.HasKey(key))
            {
                int raw = PlayerPrefs.GetInt(key, -1);
                if (Enum.IsDefined(typeof(EFT.Hideout.ELightingLevel), raw))
                {
                    level = (EFT.Hideout.ELightingLevel)raw;
                    return true;
                }
            }
            level = EFT.Hideout.ELightingLevel.Off;
            return false;
        }

        internal static void ApplySavedLightingToHideoutController(string? profileId)
        {
            if (!TryGetSavedLightingLevel(profileId, out var saved)) return;
            try
            {
                var hc = UnityEngine.Object.FindObjectOfType<EFT.Hideout.HideoutController>(true);
                if (hc == null) return;
                if (hc.AvailableLightingLevels != null && hc.AvailableLightingLevels.Contains(saved))
                    hc.SetLightLevel(saved);
            }
            catch { }
        }

        private void BuildIlluminationLightButtons(EFT.AreaInfo area)
        {
            var options = new List<(EFT.Hideout.ELightingLevel Level, string Label)>
            {
                (EFT.Hideout.ELightingLevel.Off, Loc.T("ВЫКЛ", "OFF"))
            };
            if (area.Level >= 1)
                options.Add((EFT.Hideout.ELightingLevel.Candles, Loc.T("СВЕЧИ", "CANDLES")));
            if (area.Level >= 2)
                options.Add((EFT.Hideout.ELightingLevel.LightBulbs, Loc.T("ЛАМПЫ", "BULBS")));
            if (area.Level >= 3)
                options.Add((EFT.Hideout.ELightingLevel.FluorescentLamps, Loc.T("ЛЮМИН.", "FLUOR.")));

            var xmas = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.ChristmasIllumination);
            if (xmas != null && xmas.Level >= 1)
                options.Add((EFT.Hideout.ELightingLevel.ChristmasLights, Loc.T("ГИРЛЯНДА", "XMAS")));

            string profId = _session?.Profile?.Id ?? "default";
            EFT.Hideout.ELightingLevel current;
            if (!TryGetSavedLightingLevel(profId, out current) || !options.Any(o => o.Level == current))
            {
                try
                {
                    var hc = UnityEngine.Object.FindObjectOfType<EFT.Hideout.HideoutController>(true);
                    if (hc != null && HarmonyLib.AccessTools.Field(typeof(EFT.Hideout.HideoutController), "_currentLightingLevel")?.GetValue(hc) is EFT.Hideout.ELightingLevel curHc &&
                        options.Any(o => o.Level == curHc))
                    {
                        current = curHc;
                    }
                    else
                    {
                        current = options[options.Count - 1].Level;
                    }
                }
                catch
                {
                    current = options[options.Count - 1].Level;
                }
            }

            var bar = FastMenuWidgets.CreateRect("IllumLightButtons", _zoneControlsPanel.transform,
                new Vector2(0.45f, 0.70f), new Vector2(0.985f, 0.96f), Color.clear);
            var hlg = bar.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            foreach (var opt in options)
            {
                var capturedLevel = opt.Level;
                bool active = capturedLevel == current;
                FastMenuWidgets.CreateButton(bar.transform, _font, opt.Label, 10.5f,
                    active ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige,
                    () =>
                    {
                        PlayerPrefs.SetInt(GetLightPrefKey(profId), (int)capturedLevel);
                        PlayerPrefs.Save();
                        ApplySavedLightingToHideoutController(profId);
                        RefreshZoneControlsPanel(area);
                    });
            }
        }

        internal string GetSelectedAreaTitle()
        {
            if (_selectedAreaType < 0) return "";
            string key = ((EAreaType)_selectedAreaType).ToString();
            string loc = key.Localized();
            return string.IsNullOrEmpty(loc) ? key : loc;
        }

        internal string DevInstantBuildCurrentArea()
        {
            if (_session == null) return Loc.T("Нет активной сессии профиля.", "No active profile session.");
            if (_selectedAreaType < 0 || !IsHideoutTabActive) return Loc.T("Откройте Убежище и выберите комнату.", "Open Hideout and select a zone.");
            var area = _session.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.Type == _selectedAreaType);
            if (area == null) return Loc.T("Комната не найдена в профиле.", "Zone not found in profile.");
            if (!area.Constructing) return Loc.T("В этой комнате сейчас нет активного строительства.", "No active construction in this zone.");

            int pastUnix = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 2;
            area.CompleteTime = pastUnix;
            _localCompleteUnix[_selectedAreaType] = pastUnix;
            _completeRetryAt.Remove(_selectedAreaType);
            SaveHideoutTimers();
            CompleteAreaUpgradeAsync(_selectedAreaType);
            return Loc.T($"Строительство «{GetSelectedAreaTitle()}» завершается!", $"Completing construction of \"{GetSelectedAreaTitle()}\"!");
        }

        internal string DevInstantCraftCurrentArea()
        {
            if (_session == null) return Loc.T("Нет активной сессии профиля.", "No active profile session.");
            if (_selectedAreaType < 0 || !IsHideoutTabActive) return Loc.T("Откройте Убежище и выберите комнату.", "Open Hideout and select a zone.");

            var prodDict = _session.Profile?.Hideout?.Production;
            int nowSec = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            int finishedCount = 0;

            if (_selectedAreaType == (int)EAreaType.ScavCase)
            {
                var (scState, _, scKey) = GetScavCaseProductionState();
                if (scState == 1 && !string.IsNullOrEmpty(scKey))
                {
                    if (prodDict != null && prodDict.TryGetValue(scKey, out var pd) && pd != null)
                    {
                        pd.StartTimestamp = nowSec - Math.Max(10, pd.ProductionTime + 5);
                        if (pd.ProductionTime > 0) pd.Progress = pd.ProductionTime;
                        pd.InProgress = true;
                    }
                    _activeCrafts[scKey] = nowSec - 1;
                    SaveScavCaseState(scKey, nowSec - 1);
                    SaveActiveCrafts();
                    var scArea = _session.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.ScavCase);
                    if (scArea != null) RefreshZoneControlsPanel(scArea);
                    Refresh();
                    RefreshCraftsGrid();
                    return Loc.T("Ящик диких: поход завершён!", "Scav Case: run completed!");
                }
                return Loc.T("Дикие сейчас не в походе.", "Scavs are not on a run right now.");
            }

            if (_selectedAreaType == (int)EAreaType.BitcoinFarm)
            {
                var btcArea = _session.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.BitcoinFarm);
                if (btcArea == null || btcArea.Level <= 0) return Loc.T("Биткоин-ферма не построена.", "Bitcoin Farm is not built.");
                SyncBitcoinFarmState(btcArea, out int ready, out int nextUnix, out int gpuCount, out bool genOn);
                if (ready >= 3) return Loc.T("Биткоин-ферма уже заполнена (3/3 BTC).", "Bitcoin Farm is already full (3/3 BTC).");
                int newReady = Math.Min(3, ready + 1);
                int perCoin = (int)Math.Ceiling(GetBtcSecondsPerCoin(Math.Max(1, gpuCount)));
                int newNext = newReady < 3 ? nowSec + perCoin : 0;
                SaveBtcPausedSec(0);
                SaveBtcState(newReady, newNext);

                var btcScheme = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                    s != null && s.areaType == (int)EAreaType.BitcoinFarm && s.endProduct == BitcoinTpl);
                if (btcScheme != null && prodDict != null)
                {
                    if (!prodDict.TryGetValue(btcScheme._id, out var btcPd) || btcPd == null)
                    {
                        btcPd = new EFT.Hideout.ProductionData
                        {
                            RecipeId = btcScheme._id,
                            ProductionTime = perCoin,
                            InProgress = true
                        };
                        prodDict[btcScheme._id] = btcPd;
                    }
                    var existingProds = btcPd.Products?.Where(fi => fi != null).ToList() ?? new List<JsonType.FlatItem>();
                    while (existingProds.Count(fi => fi._tpl == BitcoinTpl) < newReady)
                    {
                        existingProds.Add(new JsonType.FlatItem { _id = MongoID.Generate(), _tpl = BitcoinTpl });
                    }
                    btcPd.Products = existingProds.ToArray();
                    btcPd.ProductionTime = perCoin;
                    btcPd.StartTimestamp = nowSec;
                    btcPd.Progress = 0f;
                    btcPd.InProgress = newReady < 3;
                }

                RefreshZoneControlsPanel(btcArea);
                Refresh();
                RefreshCraftsGrid();
                return Loc.T($"Биткоин-ферма: биткоин готов! ({newReady}/3 BTC)", $"Bitcoin Farm: bitcoin ready! ({newReady}/3 BTC)");
            }

            if (_selectedAreaType == (int)EAreaType.CircleOfCultists)
            {
                var (cState, _, cKey) = GetCultistsProductionState();
                if (cState == 1 && !string.IsNullOrEmpty(cKey))
                {
                    if (prodDict != null && prodDict.TryGetValue(cKey, out var pd) && pd != null)
                    {
                        pd.StartTimestamp = nowSec - Math.Max(10, pd.ProductionTime + 5);
                        if (pd.ProductionTime > 0) pd.Progress = pd.ProductionTime;
                        pd.InProgress = true;
                    }
                    _activeCrafts[cKey] = nowSec - 1;
                    SaveCultistState(cKey, nowSec - 1);
                    SaveActiveCrafts();
                    var cArea = _session.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.CircleOfCultists);
                    if (cArea != null) RefreshZoneControlsPanel(cArea);
                    SyncCultistCircleRewardsIfEmptyAsync(cKey);
                    Refresh();
                    RefreshCraftsGrid();
                    return Loc.T("Сектантский круг: ритуал завершён!", "Cultist Circle: ritual completed!");
                }
                return Loc.T("Сектантский круг сейчас не активен.", "Cultist Circle is not active right now.");
            }

            var areaSchemeIds = new HashSet<string>(
                (_recipes?.ProductionSchemes ?? Array.Empty<EFT.Hideout.ProductionScheme>())
                    .Where(s => s != null && s.areaType == _selectedAreaType && !string.IsNullOrEmpty(s._id))
                    .Select(s => s._id),
                StringComparer.OrdinalIgnoreCase);

            if (prodDict != null)
            {
                foreach (var kv in prodDict)
                {
                    var pd = kv.Value;
                    if (pd == null) continue;
                    bool belongs = areaSchemeIds.Contains(kv.Key) ||
                                   (!string.IsNullOrEmpty(pd.RecipeId) && areaSchemeIds.Contains(pd.RecipeId));
                    if (!belongs) continue;

                    pd.StartTimestamp = nowSec - Math.Max(10, pd.ProductionTime + 5);
                    if (pd.ProductionTime > 0) pd.Progress = pd.ProductionTime;
                    pd.InProgress = true;
                    _activeCrafts[kv.Key] = nowSec - 1;
                    finishedCount++;
                }
            }

            foreach (var sid in areaSchemeIds)
            {
                if (_activeCrafts.ContainsKey(sid))
                {
                    _activeCrafts[sid] = nowSec - 1;
                    if (finishedCount == 0) finishedCount++;
                }
            }

            if (finishedCount == 0)
                return Loc.T($"В комнате «{GetSelectedAreaTitle()}» нет активного крафта.", $"No active craft in \"{GetSelectedAreaTitle()}\".");

            SaveActiveCrafts();
            Refresh();
            RefreshCraftsGrid();
            return Loc.T($"Готово! Крафт в «{GetSelectedAreaTitle()}» завершён ({finishedCount}) — можно забирать.", $"Done! Craft in \"{GetSelectedAreaTitle()}\" finished ({finishedCount}) — ready to collect.");
        }

        internal static int GetReadyProductionCount(IEftSession? session)
        {
            var prodDict = session?.Profile?.Hideout?.Production;
            if (prodDict == null) return 0;
            int cnt = 0;
            foreach (var kv in prodDict)
            {
                var pd = kv.Value;
                if (pd != null && IsProductionProgressDone(pd, kv.Key))
                    cnt++;
            }
            return cnt;
        }

        internal static bool HasReadyProduction(IEftSession? session) => GetReadyProductionCount(session) > 0;

        internal static string GetReadyProductionTooltip(IEftSession? session)
        {
            var prodDict = session?.Profile?.Hideout?.Production;
            if (prodDict == null) return "";
            var names = new List<string>();
            foreach (var kv in prodDict)
            {
                var pd = kv.Value;
                if (pd == null || !IsProductionProgressDone(pd, kv.Key)) continue;
                string? name = null;
                if (pd.Products != null && pd.Products.Length > 0 && pd.Products[0] != null)
                    name = Loc.TplShortName(pd.Products[0]._tpl);
                if (string.IsNullOrEmpty(name))
                {
                    string rid = !string.IsNullOrEmpty(pd.RecipeId) ? pd.RecipeId : kv.Key;
                    var schemes = ActiveInstance?._recipes?.ProductionSchemes;
                    var sch = schemes?.FirstOrDefault(s => s != null && s._id == rid);
                    if (sch != null && !string.IsNullOrEmpty(sch.endProduct))
                        name = Loc.TplShortName(sch.endProduct);
                    else
                        name = rid == "5d5c205bd582a50d042a3c0e" ? Loc.T("Биткоин-ферма", "Bitcoin Farm") : rid;
                }
                if (!string.IsNullOrEmpty(name) && !names.Contains(name))
                    names.Add(name);
            }
            if (names.Count == 0) return "";
            return $"<color=#E0C060>{Loc.T("Готово производство в Убежище:", "Hideout production ready:")}</color>\n• " + string.Join("\n• ", names.Take(5));
        }

        private float _lastProfileSyncRealtime = -999f;

        private async void RefreshServerHideoutStateAsync()
        {
            if (_session == null || Time.realtimeSinceStartup - _lastProfileSyncRealtime < 4f) return;
            _lastProfileSyncRealtime = Time.realtimeSinceStartup;
            try
            {
                await CustomDragState.WaitPendingTransactionsAsync();
                await _session.FlushOperationQueue();
                if (this == null || !gameObject.activeInHierarchy) return;
                _burnedFuelUnits = 0;
                _airFilterBurnedUnits = 0;
                SyncProductionsFromProfile();
                CheckAndCompleteFinishedUpgrades();
                Refresh();
                if (_selectedAreaType >= 0) RefreshCraftsGrid();
            }
            catch { }
        }

        public void Rebind(IEftSession? session)
        {
            if (session != null) _session = session;
            _burnedFuelUnits = 0;
            _airFilterBurnedUnits = 0;
            LoadActiveCrafts();
            SyncProductionsFromProfile();
            CheckAndCompleteFinishedUpgrades();
        }

        internal void CheckAndCompleteFinishedUpgrades()
        {
            var areas = _session?.GetHideoutAreasInfo();
            if (areas == null) return;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            bool timersChanged = false;
            foreach (var area in areas)
            {
                if (area == null) continue;
                if (!area.Constructing)
                {
                    if (_localCompleteUnix.Remove(area.Type)) timersChanged = true;
                    continue;
                }
                int endUnix = area.CompleteTime ?? 0;
                if (endUnix > 0)
                {
                    _localCompleteUnix[area.Type] = endUnix;
                }
                else if (_localCompleteUnix.TryGetValue(area.Type, out int locEnd))
                {
                    endUnix = locEnd;
                }
                if (endUnix <= now && !_completingAreas.Contains(area.Type))
                    CompleteAreaUpgradeAsync(area.Type);
            }
            if (timersChanged) SaveHideoutTimers();
        }

        private string GetHideoutTimersPath() =>
            System.IO.Path.Combine(BepInEx.Paths.ConfigPath, $"FastMenu_HideoutTimers_{_session?.Profile?.Id ?? "default"}.json");

        private void LoadHideoutTimers()
        {
            try
            {
                string path = GetHideoutTimersPath();
                if (!System.IO.File.Exists(path)) return;
                var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<int, int>>(System.IO.File.ReadAllText(path));
                if (loaded == null) return;
                foreach (var kv in loaded)
                {
                    if (kv.Value > 0) _localCompleteUnix[kv.Key] = kv.Value;
                }
            }
            catch { }
        }

        private void SaveHideoutTimers()
        {
            try
            {
                System.IO.File.WriteAllText(GetHideoutTimersPath(), Newtonsoft.Json.JsonConvert.SerializeObject(_localCompleteUnix));
            }
            catch { }
        }

        private string GetActiveCraftsPath() =>
            System.IO.Path.Combine(BepInEx.Paths.ConfigPath, $"FastMenu_HideoutCrafts_{_session?.Profile?.Id ?? "default"}.json");

        private void LoadActiveCrafts()
        {
            try
            {
                string path = GetActiveCraftsPath();
                if (!System.IO.File.Exists(path)) return;
                var dict = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, int>>(System.IO.File.ReadAllText(path));
                if (dict == null) return;
                foreach (var kv in dict)
                {
                    if (!string.IsNullOrEmpty(kv.Key) && kv.Value > 0 && !_activeCrafts.ContainsKey(kv.Key))
                        _activeCrafts[kv.Key] = kv.Value;
                }
            }
            catch { }
        }

        private void SaveActiveCrafts()
        {
            try
            {
                System.IO.File.WriteAllText(GetActiveCraftsPath(), Newtonsoft.Json.JsonConvert.SerializeObject(_activeCrafts));
            }
            catch { }
        }

        public void Init(IEftSession? session, TMP_FontAsset? font)
        {
            _session = session;
            _font = font;
            LoadHideoutTimers();
            LoadActiveCrafts();
            CustomDragState.OnCraftDroppedAtCell = (schemeId, item, tx, ty, rot) => _ = CollectCraftAsync(schemeId, item, tx, ty, rot);
            CustomDragState.OnHideoutSlotDroppedAtCell = (area, slotIdx, tx, ty, rot) => _ = TakeItemFromSlotInternalAsync(area, slotIdx, tx, ty, rot);

            // Left panel (0.01 .. 0.45 X): Top action bar + Vertical list of Hideout Areas
            var leftPanel = FastMenuWidgets.CreatePanel("HideoutAreasPanel", transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.45f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            var topBar = FastMenuWidgets.CreateRect("HideoutTopActions", leftPanel.transform,
                new Vector2(0.015f, 0.925f), new Vector2(0.985f, 0.988f), Color.clear);
            var collectAllBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("ЗАБРАТЬ ГОТОВОЕ", "COLLECT READY"), 11.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => _ = CollectAllFinishedCraftsAsync());
            var cabrt = collectAllBtn.GetComponent<RectTransform>();
            cabrt.anchorMin = new Vector2(0f, 0.05f);
            cabrt.anchorMax = new Vector2(0.33f, 0.95f);
            cabrt.offsetMin = Vector2.zero;
            cabrt.offsetMax = Vector2.zero;

            var repeatBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("ПОВТОРИТЬ КРАФТ", "REPEAT CRAFT"), 11.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, OpenRepeatCraftPopup);
            var rbrt = repeatBtn.GetComponent<RectTransform>();
            rbrt.anchorMin = new Vector2(0.34f, 0.05f);
            rbrt.anchorMax = new Vector2(0.67f, 0.95f);
            rbrt.offsetMin = Vector2.zero;
            rbrt.offsetMax = Vector2.zero;

            var walk3dBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("ВОЙТИ (3D)", "WALK (3D)"), 11.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => FastMenuUI.EnterFirstPersonHideout(GetPreferred3DEntryArea()));
            var w3rt = walk3dBtn.GetComponent<RectTransform>();
            w3rt.anchorMin = new Vector2(0.68f, 0.05f);
            w3rt.anchorMax = new Vector2(1f, 0.95f);
            w3rt.offsetMin = Vector2.zero;
            w3rt.offsetMax = Vector2.zero;

            var (scrollGo, content) = FastMenuWidgets.CreateVerticalScroll(leftPanel.transform, "HideoutScroll");
            var scrt = scrollGo.GetComponent<RectTransform>();
            scrt.anchorMin = new Vector2(0f, 0f);
            scrt.anchorMax = new Vector2(1f, 0.92f);
            scrt.offsetMin = Vector2.zero;
            scrt.offsetMax = Vector2.zero;
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            _listContent = content;
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Right panel (0.46 .. 0.99 X): Stash-style Craft Grid (empty until a room is selected)
            var rightPanel = FastMenuWidgets.CreatePanel("HideoutCraftsPanel", transform,
                new Vector2(0.46f, 0.01f), new Vector2(0.99f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            _craftsHeader = FastMenuWidgets.CreateText(rightPanel.transform, _font, Loc.T("Выберите комнату убежища слева", "Select a hideout zone on the left"), 12.5f,
                new Vector2(0.02f, 0.92f), new Vector2(0.98f, 0.99f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var gridHost = FastMenuWidgets.CreateRect("CraftsGridHost", rightPanel.transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.91f), Color.clear);
            _gridHostRt = gridHost.GetComponent<RectTransform>();
            var craftsScrollGo = FastMenuWidgets.CreateStashStyleGrid(gridHost.transform, "HideoutCraftsGrid", CustomDragState.CurrentStashCellSize, out _craftsContent, showGridLines: false);
            _craftsScrollRect = craftsScrollGo.GetComponent<ScrollRect>();
            if (_craftsScrollRect != null)
            {
                var hsbGo = new GameObject("HScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
                hsbGo.transform.SetParent(gridHost.transform, false);
                var hsbrt = hsbGo.GetComponent<RectTransform>();
                hsbrt.anchorMin = new Vector2(0f, 0f);
                hsbrt.anchorMax = new Vector2(1f, 0f);
                hsbrt.offsetMin = new Vector2(4f, 1f);
                hsbrt.offsetMax = new Vector2(-16f, 12f);
                hsbGo.GetComponent<Image>().color = new Color(0.06f, 0.065f, 0.07f, 1f);
                var hSlide = new GameObject("SlidingArea", typeof(RectTransform));
                hSlide.transform.SetParent(hsbGo.transform, false);
                var hslrt = hSlide.GetComponent<RectTransform>();
                hslrt.anchorMin = Vector2.zero; hslrt.anchorMax = Vector2.one;
                hslrt.offsetMin = new Vector2(2f, 1f); hslrt.offsetMax = new Vector2(-2f, -1f);
                var hHandle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
                hHandle.transform.SetParent(hSlide.transform, false);
                var hhrt = hHandle.GetComponent<RectTransform>();
                hhrt.anchorMin = Vector2.zero; hhrt.anchorMax = Vector2.one;
                hhrt.offsetMin = Vector2.zero; hhrt.offsetMax = Vector2.zero;
                var hhimg = hHandle.GetComponent<Image>();
                hhimg.color = new Color(0.45f, 0.42f, 0.32f, 0.95f);
                _craftsHScrollbar = hsbGo.GetComponent<Scrollbar>();
                _craftsHScrollbar.direction = Scrollbar.Direction.LeftToRight;
                _craftsHScrollbar.targetGraphic = hhimg;
                _craftsHScrollbar.handleRect = hhrt;
                _craftsScrollRect.horizontal = true;
                _craftsScrollRect.horizontalScrollbar = _craftsHScrollbar;
                _craftsScrollRect.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
                hsbGo.SetActive(false);
            }
            gridHost.SetActive(false);

            _zoneControlsPanel = FastMenuWidgets.CreatePanel("ZoneControlsPanel", rightPanel.transform,
                new Vector2(0.01f, 0.67f), new Vector2(0.99f, 0.915f),
                new Color(0.06f, 0.065f, 0.075f, 0.96f), FastMenuWidgets.BorderOlive);
            _zoneControlsPanel.SetActive(false);

            LoadRecipesAsync();
            LoadAreaTemplatesAsync();
            SyncProductionsFromProfile();
            Refresh();
        }

        private async void LoadAreaTemplatesAsync()
        {
            if (_session == null) return;
            try
            {
                var raw = await _session.GetAreaTemplatesUnparsed();
                if (raw?.JToken is Newtonsoft.Json.Linq.JArray arr)
                {
                    _areaMaxLevel.Clear();
                    _stageAreaReqs.Clear();
                    foreach (var item in arr)
                    {
                        if (item is not Newtonsoft.Json.Linq.JObject obj) continue;
                        int aType = obj.Value<int>("type");
                        if (obj["stages"] is not Newtonsoft.Json.Linq.JObject stages) continue;

                        int maxLv = 0;
                        foreach (var kv in stages)
                        {
                            if (!int.TryParse(kv.Key, out int stLv)) continue;
                            if (stLv > maxLv) maxLv = stLv;
                            var reqList = new List<(EAreaType, int)>();
                            var itemReqList = new List<(string, int, bool)>();
                            var traderReqList = new List<(string, int, bool)>();
                            var skillReqList = new List<(string, int)>();
                            var questReqList = new List<string>();
                            if (kv.Value?["requirements"] is Newtonsoft.Json.Linq.JArray reqs)
                            {
                                foreach (var r in reqs)
                                {
                                    string? rType = r?.Value<string>("type");
                                    if (string.Equals(rType, "Area", StringComparison.OrdinalIgnoreCase))
                                    {
                                        var reqArea = (EAreaType)r!.Value<int>("areaType");
                                        int reqLv = r.Value<int>("requiredLevel");
                                        reqList.Add((reqArea, reqLv));
                                    }
                                    else if (string.Equals(rType, "Item", StringComparison.OrdinalIgnoreCase))
                                    {
                                        string? tplId = r?.Value<string>("templateId");
                                        int cnt = r?.Value<int>("count") ?? 1;
                                        bool isFir = r?.Value<bool?>("isSpawnedInSession") ?? false;
                                        if (!string.IsNullOrEmpty(tplId))
                                            itemReqList.Add((tplId!, Math.Max(1, cnt), isFir));
                                    }
                                    else if (string.Equals(rType, "TraderLoyalty", StringComparison.OrdinalIgnoreCase))
                                    {
                                        string tid = r?.Value<string>("traderId") ?? "";
                                        int lv = r?.Value<int>("loyaltyLevel") ?? 1;
                                        traderReqList.Add((tid, lv, false));
                                    }
                                    else if (string.Equals(rType, "TraderUnlock", StringComparison.OrdinalIgnoreCase))
                                    {
                                        string tid = r?.Value<string>("traderId") ?? "";
                                        traderReqList.Add((tid, 1, true));
                                    }
                                    else if (string.Equals(rType, "Skill", StringComparison.OrdinalIgnoreCase))
                                    {
                                        string sk = r?.Value<string>("skillName") ?? "";
                                        int lv = r?.Value<int>("skillLevel") ?? 1;
                                        if (!string.IsNullOrEmpty(sk)) skillReqList.Add((sk, lv));
                                    }
                                    else if (string.Equals(rType, "QuestComplete", StringComparison.OrdinalIgnoreCase))
                                    {
                                        string qid = r?.Value<string>("questId") ?? "";
                                        if (!string.IsNullOrEmpty(qid)) questReqList.Add(qid);
                                    }
                                }
                            }
                            _stageAreaReqs[(aType, stLv)] = reqList;
                            _stageItemReqs[(aType, stLv)] = itemReqList;
                            _stageTraderReqs[(aType, stLv)] = traderReqList;
                            _stageSkillReqs[(aType, stLv)] = skillReqList;
                            _stageQuestReqs[(aType, stLv)] = questReqList;
                            int cTime = kv.Value?.Value<int>("constructionTime") ?? 0;
                            _stageBuildTime[(aType, stLv)] = Math.Max(0, cTime);
                        }
                        _areaMaxLevel[aType] = maxLv;
                    }
                    CheckAndCompleteFinishedUpgrades();
                    Refresh();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FastMenu] LoadAreaTemplatesAsync error: {ex.Message}");
            }
        }

        private static bool IsProductionProgressDone(EFT.Hideout.ProductionData pd, string? dictKey = null)
        {
            if (pd.Products != null && pd.Products.Length > 0) return true;
            string rid = !string.IsNullOrEmpty(pd.RecipeId) ? pd.RecipeId : (dictKey ?? "");
            // Continuous Bitcoin Farm production is only collectable when Products actually contains bitcoins
            if (string.Equals(rid, "5d5c205bd582a50d042a3c0e", StringComparison.OrdinalIgnoreCase))
                return false;
            if (pd.ProductionTime <= 0) return pd.AvailableForFinish;
            // SPT stores Progress in elapsed seconds (0..ProductionTime); handle normalized (0..1) only if ProductionTime == 1
            if (pd.ProductionTime > 1)
                return pd.Progress >= pd.ProductionTime - 0.25f;
            return pd.Progress >= 0.9999f;
        }

        private static int GetProductionRemainingSeconds(EFT.Hideout.ProductionData pd, double fallbackTotalSec)
        {
            double total = pd.ProductionTime > 0 ? pd.ProductionTime : Math.Max(1.0, fallbackTotalSec);
            if (pd.Progress <= 0.0001f)
                return Math.Max(1, (int)Math.Ceiling(total));
            // If Progress is in elapsed seconds (SPT format)
            if (pd.Progress > 1.0001f || total <= 1.5)
                return Math.Max(1, (int)Math.Ceiling(Math.Max(0.0, total - pd.Progress)));
            // If Progress is a small number <= 1 while total > 1.5, check StartTimestamp to distinguish 1 elapsed second from normalized fraction
            if (pd.StartTimestamp > 0)
            {
                long elapsedWall = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - pd.StartTimestamp;
                if (Math.Abs(elapsedWall - pd.Progress) < 15)
                    return Math.Max(1, (int)Math.Ceiling(Math.Max(0.0, total - pd.Progress)));
            }
            return Math.Max(1, (int)Math.Ceiling(total * (1.0 - pd.Progress)));
        }

        private void SyncProductionsFromProfile()
        {
            var prodDict = _session?.Profile?.Hideout?.Production;
            if (prodDict != null)
            {
                bool changed = false;
                var serverIds = new HashSet<string>();
                long nowSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var waterArea = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.WaterCollector);
                var swSchemeId = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                    s != null && s.areaType == (int)EAreaType.WaterCollector && s.endProduct == SuperwaterTpl)?._id;
                bool hasWaterFilter = waterArea != null && HasActiveWaterFilter(waterArea);
                foreach (var kv in prodDict)
                {
                    var pd = kv.Value;
                    if (pd == null) continue;
                    bool isReady = IsProductionProgressDone(pd);
                    if (!pd.InProgress && !isReady) continue;
                    string recipeId = !string.IsNullOrEmpty(pd.RecipeId) ? pd.RecipeId : kv.Key;
                    if (string.IsNullOrEmpty(recipeId)) continue;
                    if (!isReady && pd.Interrupted) continue;
                    if (!isReady && !hasWaterFilter && string.Equals(recipeId, swSchemeId, StringComparison.Ordinal)) continue;
                    if (!isReady && pd.StartTimestamp <= 0 && pd.Progress <= 0f) continue;

                    int completeUnix;
                    if (isReady)
                    {
                        completeUnix = 0;
                    }
                    else if (pd.StartTimestamp > 0 && pd.ProductionTime > 0)
                    {
                        completeUnix = pd.StartTimestamp + pd.ProductionTime;
                    }
                    else if (pd.Progress > 0.0001f && pd.ProductionTime > 0)
                    {
                        completeUnix = (int)(nowSec + GetProductionRemainingSeconds(pd, pd.ProductionTime));
                    }
                    else
                    {
                        completeUnix = (int)(nowSec + Math.Max(1, pd.ProductionTime));
                    }

                    serverIds.Add(recipeId);
                    if (!_activeCrafts.TryGetValue(recipeId, out int curVal) || curVal != completeUnix)
                    {
                        _activeCrafts[recipeId] = completeUnix;
                        changed = true;
                    }
                }

                var (savedScavId, savedScavEnd) = LoadScavCaseState();
                if (!string.IsNullOrEmpty(savedScavId) && savedScavEnd > 0)
                    serverIds.Add(savedScavId);

                // Remove stale local craft entries that were already collected or cancelled in vanilla EFT / server
                foreach (var localKey in _activeCrafts.Keys.ToList())
                {
                    if (!serverIds.Contains(localKey))
                    {
                        _activeCrafts.Remove(localKey);
                        changed = true;
                    }
                }

                if (changed) SaveActiveCrafts();
            }
            SyncWaterCollectorCraftState();
        }

        private readonly Dictionary<string, (TextMeshProUGUI Label, int CompleteUnix, string ItemShortName, int AreaType)> _areaRowCraftLabels = new();
        private TextMeshProUGUI? _btcRowLabel;
        private TextMeshProUGUI? _airFilterRowLabel;
        private TextMeshProUGUI? _gymRowLabel;
        private TextMeshProUGUI? _scavCaseRowLabel;
        private TextMeshProUGUI? _cultistRowLabel;
        private bool _cultistRewardsSyncing;
        private string _cultistSyncedKey = "";
        private TextMeshProUGUI? _scavCaseOverlayLabel;
        private TextMeshProUGUI? _cultistBtnLabel;

        private void HandleItemMovedFromScavReward(Item movedItem)
        {
            if (movedItem == null) return;
            if (_pendingScavCaseRewards.Count > 0 &&
                _pendingScavCaseRewards.Any(x => x != null && (ReferenceEquals(x, movedItem) || x.Id == movedItem.Id)))
            {
                _pendingScavCaseRewards.RemoveAll(x => x == null || ReferenceEquals(x, movedItem) || x.Id == movedItem.Id);
                if (_pendingScavCaseRewards.Count == 0)
                {
                    SaveScavCaseState("", 0);
                    FastMenuUI.ShowBottomRightToast(Loc.T("Вся награда Ящика диких перенесена в схрон!", "All Scav Case rewards moved to stash!"));
                }
                if (this != null && gameObject.activeInHierarchy)
                {
                    Refresh();
                    if (_selectedAreaType == (int)EAreaType.ScavCase)
                        RefreshCraftsGrid();
                }
                return;
            }

            if (this != null && gameObject.activeInHierarchy && IsHideoutTabActive)
            {
                var sel = (EAreaType)_selectedAreaType;
                if (sel == EAreaType.CircleOfCultists)
                    FinishCultistRitualIfEmpty();
                if (sel == EAreaType.CircleOfCultists ||
                    sel == EAreaType.EquipmentPresetsStand ||
                    sel == EAreaType.WeaponStand ||
                    sel == EAreaType.WeaponStandSecondary ||
                    sel == EAreaType.PlaceOfFame)
                {
                    var curArea = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == sel);
                    if (curArea != null) RefreshZoneControlsPanel(curArea);
                    RefreshCraftsGrid();
                }
            }
        }

        private double GetFuelBurnPerSecond()
        {
            double basePerHour = 4.6875; // ~100 units per 21h 20m in EFT
            var solar = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.SolarPower);
            if (solar != null && solar.Level > 0) basePerHour *= 0.5;
            return basePerHour / 3600.0;
        }

        private void GetGeneratorPowerStatus(out bool hasFuel, out bool powerOn)
        {
            hasFuel = false;
            powerOn = false;
            var gen = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.Generator);
            if (gen == null || gen.Level <= 0) return;
            powerOn = gen.Active;
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            double totalFuel = 0;
            if (gen.Slots != null)
            {
                foreach (var hs in gen.Slots)
                {
                    var fi = hs?.Items?.FirstOrDefault();
                    if (fi == null) continue;
                    if (factory != null)
                    {
                        var it = factory.CreateItem(fi._id, fi._tpl, fi.upd);
                        var res = it?.GetItemComponent<EFT.InventoryLogic.ResourceComponent>();
                        if (res != null) totalFuel += res.Value;
                    }
                }
            }
            totalFuel = Math.Max(0, totalFuel - _burnedFuelUnits);
            hasFuel = totalFuel > 0.01;
            if (!hasFuel && gen.Active)
            {
                gen.Active = false;
                powerOn = false;
                _session?.ToggleArea(EAreaType.Generator, false);
            }
        }

        private async void LoadRecipesAsync()
        {
            if (_session == null) return;
            try
            {
                _recipes = await _session.GetProductionRecipes();
                SyncWaterCollectorCraftState();
                if (_selectedAreaType >= 0) RefreshCraftsGrid();
            }
            catch { /* ignore */ }
        }

        private void Update()
        {
            if (_gymQteActive && _gymCursorRt != null && _gymEvents != null && _gymRound < _gymEvents.Length)
            {
                var ev = _gymEvents[_gymRound];
                if (_gymDelayTimer > 0f)
                {
                    _gymDelayTimer -= Time.unscaledDeltaTime;
                }
                else
                {
                    float speed = ev.Speed > 0.05f ? ev.Speed : 1f;
                    _gymCursor += (speed / 3f) * Time.unscaledDeltaTime;
                    if (_gymCursor >= 1f)
                    {
                        RecordGymRoundResult(false);
                        return;
                    }
                    _gymCursorRt.anchorMin = new Vector2(Mathf.Clamp01(_gymCursor - 0.012f), 0f);
                    _gymCursorRt.anchorMax = new Vector2(Mathf.Clamp01(_gymCursor + 0.012f), 1f);
                    if (Input.GetKeyDown(KeyCode.Space))
                        HitGymQte();
                }
            }

            var dragged = CustomDragState.DraggedItem;
            foreach (var (slot, borderImg) in _areaSlotBorders)
            {
                if (borderImg == null) continue;
                bool canDrop = dragged != null && slot.ContainedItem == null && slot.CanAccept(dragged);
                borderImg.color = canDrop ? FastMenuWidgets.TextGold : FastMenuWidgets.BorderOlive;
            }
            foreach (var (grid, rt, prevRt, prevImg) in _areaGridPreviews)
            {
                if (rt == null || prevRt == null || CustomDragState.InvController == null) continue;
                float cs = CustomDragState.CurrentStashCellSize;
                if (dragged == null ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, Input.mousePosition, null, out var lp) ||
                    lp.x < 0 || lp.x > grid.GridWidth * cs || lp.y > 0 || -lp.y > grid.GridHeight * cs)
                {
                    if (prevRt.gameObject.activeSelf) prevRt.gameObject.SetActive(false);
                    continue;
                }
                var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, cs, grid.GridWidth, grid.GridHeight, dragged, CustomDragState.DragRotation);
                var sz = dragged.CalculateCellSize();
                int w = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
                int h = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;
                var addr = grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                bool valid = CustomDragState.TryMove(CustomDragState.InvController, dragged, addr, simulate: true);
                prevRt.gameObject.SetActive(true);
                prevRt.SetAsLastSibling();
                prevRt.anchoredPosition = new Vector2(tx * cs, -ty * cs);
                prevRt.sizeDelta = new Vector2(w * cs, h * cs);
                prevImg.color = valid ? new Color(0.18f, 0.72f, 0.25f, 0.35f) : new Color(0.82f, 0.18f, 0.18f, 0.35f);
            }

            if (Time.unscaledTime < _nextTimerTick) return;
            _nextTimerTick = Time.unscaledTime + 1f;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            GetGeneratorPowerStatus(out bool hasFuel, out bool powerOn);
            if (powerOn && hasFuel)
            {
                _burnedFuelUnits += GetFuelBurnPerSecond();
                GetGeneratorPowerStatus(out hasFuel, out powerOn);
                var gen = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.Generator);
                if (!hasFuel && gen != null && gen.Active)
                {
                    gen.Active = false;
                    _session!.ToggleArea(EAreaType.Generator, false);
                    if (_selectedAreaType == (int)EAreaType.Generator) RefreshZoneControlsPanel(gen);
                }
                else if (_selectedAreaType == (int)EAreaType.Generator && gen != null)
                {
                    UpdateGeneratorFuelLabels(gen);
                }
            }
            bool craftPowerReady = hasFuel && powerOn;

            foreach (var kv in _areaTimers.ToList())
            {
                if (kv.Value.TimerText == null) continue;
                long left = Math.Max(0, kv.Value.CompleteUnix - now);
                if (left > 0)
                {
                    kv.Value.TimerText.text = TimeSpan.FromSeconds(left).ToString(left >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss");
                }
                else
                {
                    kv.Value.TimerText.text = Loc.Eft("Arena/Armory/LevelReward/unlockedState");
                    if (!_completingAreas.Contains(kv.Key))
                        CompleteAreaUpgradeAsync(kv.Key);
                }
            }

            SyncWaterCollectorCraftState();
            if (!craftPowerReady)
            {
                foreach (var key in _activeCrafts.Keys.ToList())
                {
                    var sch = _recipes?.ProductionSchemes?.FirstOrDefault(s => s != null && s._id == key);
                    if (sch != null && !DoesRecipeRequirePower(sch.areaType, sch)) continue;
                    if (_activeCrafts[key] > now)
                        _activeCrafts[key] = _activeCrafts[key] + 1;
                }
            }

            foreach (var kv in _craftTileTimers)
            {
                if (kv.Value.Label == null) continue;
                int cu = _activeCrafts.TryGetValue(kv.Key, out int liveCu) ? liveCu : kv.Value.CompleteUnix;
                long left = Math.Max(0, cu - now);
                if (left > 0)
                {
                    var tileSch = _recipes?.ProductionSchemes?.FirstOrDefault(s => s != null && s._id == kv.Key);
                    bool needsPow = tileSch == null || DoesRecipeRequirePower(tileSch.areaType, tileSch);
                    if (!craftPowerReady && needsPow)
                        kv.Value.Label.text = !powerOn ? Loc.T("НЕТ СВЕТА", "NO POWER") : Loc.Eft("RestSpace/NoFuel");
                    else
                        kv.Value.Label.text = TimeSpan.FromSeconds(left).ToString(left >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss");
                }
                else
                {
                    kv.Value.Label.text = Loc.Eft("GET");
                    kv.Value.Label.color = FastMenuWidgets.TextGreen;
                    if (kv.Value.Border != null) kv.Value.Border.color = FastMenuWidgets.TextGreen;
                }
            }

            foreach (var kv in _areaRowCraftLabels)
            {
                if (kv.Value.Label == null) continue;
                int cu = _activeCrafts.TryGetValue(kv.Key, out int liveCu) ? liveCu : kv.Value.CompleteUnix;
                long left = Math.Max(0, cu - now);
                if (left > 0)
                {
                    var rowSch = _recipes?.ProductionSchemes?.FirstOrDefault(s => s != null && s._id == kv.Key);
                    bool needsPow = DoesRecipeRequirePower(kv.Value.AreaType, rowSch);
                    string tStr = (!craftPowerReady && needsPow)
                        ? (!powerOn ? Loc.T("НЕТ СВЕТА", "NO POWER") : Loc.Eft("RestSpace/NoFuel"))
                        : TimeSpan.FromSeconds(left).ToString(left >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss");
                    kv.Value.Label.text = $"{kv.Value.ItemShortName} • {tStr}";
                    kv.Value.Label.color = (!craftPowerReady && needsPow)
                        ? new Color(0.90f, 0.35f, 0.32f, 1f)
                        : FastMenuWidgets.TextGold;
                }
                else
                {
                    kv.Value.Label.text = $"{kv.Value.ItemShortName} • {Loc.Eft("Arena/Armory/LevelReward/unlockedState")}";
                    kv.Value.Label.color = FastMenuWidgets.TextGreen;
                }
            }

            var btcAreaLive = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.BitcoinFarm);
            if (btcAreaLive != null && btcAreaLive.Level > 0 && (_btcRowLabel != null || (_selectedAreaType == (int)EAreaType.BitcoinFarm && _craftsHeader != null)))
            {
                SyncBitcoinFarmState(btcAreaLive, out int readyCount, out int nextUnix, out int gpuCount, out bool genOn);
                if (_selectedAreaType == (int)EAreaType.BitcoinFarm && _craftsHeader != null)
                    _craftsHeader.text = FormatBitcoinHeaderText(btcAreaLive.Level, readyCount, nextUnix, gpuCount, genOn, now);
                if (_btcRowLabel != null)
                {
                    _btcRowLabel.text = readyCount > 0
                        ? $"0.2BTC • {Loc.Eft("Arena/Armory/LevelReward/unlockedState")} (x{readyCount})"
                        : (!genOn ? Loc.T("Нет электричества", "No power") : (gpuCount == 0 ? Loc.T("Нет карт", "No GPUs") : $"0.2BTC • {TimeSpan.FromSeconds(Math.Max(0, nextUnix - now)):hh\\:mm\\:ss}"));
                    _btcRowLabel.color = readyCount > 0
                        ? FastMenuWidgets.TextGreen
                        : (genOn && gpuCount > 0 ? FastMenuWidgets.TextGold : new Color(0.88f, 0.35f, 0.30f, 1f));
                }
            }

            var afArea = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.AirFilteringUnit);
            if (afArea != null && afArea.Level > 0)
            {
                if (HasActiveAirFilter(afArea))
                    _airFilterBurnedUnits += 0.0041667f;
                if (_selectedAreaType == (int)EAreaType.AirFilteringUnit && _airFilterHeaderText != null)
                    _airFilterHeaderText.text = FormatAirFilterHeaderText(afArea);
                if (_airFilterRowLabel != null)
                    UpdateAirFilterRowLabel(afArea);
            }

            if (_gymRowLabel != null)
                UpdateGymRowLabel();

            if (_scavCaseRowLabel != null)
                UpdateScavCaseRowLabel();

            if (_cultistRowLabel != null)
                UpdateCultistRowLabel();

            if (_scavCaseOverlayLabel != null)
            {
                var (scSt, scSecLive, _) = GetScavCaseProductionState();
                if (scSt == 1)
                {
                    _scavCaseOverlayLabel.text = $"{Loc.Eft("ScavCase")}: {TimeSpan.FromSeconds(scSecLive):hh\\:mm\\:ss}";
                }
                else
                {
                    var scArea = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.ScavCase);
                    if (scArea != null) RefreshZoneControlsPanel(scArea);
                    RefreshCraftsGrid();
                }
            }

            if (_cultistBtnLabel != null && _selectedAreaType == (int)EAreaType.CircleOfCultists)
            {
                var (cSt, cSecLive, _) = GetCultistsProductionState();
                if (cSt == 1)
                {
                    _cultistBtnLabel.text = Loc.T($"РИТУАЛ: {TimeSpan.FromSeconds(cSecLive):hh\\:mm\\:ss}", $"RITUAL: {TimeSpan.FromSeconds(cSecLive):hh\\:mm\\:ss}");
                }
                else
                {
                    _cultistBtnLabel = null;
                    var cArea = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.CircleOfCultists);
                    if (cArea != null) RefreshZoneControlsPanel(cArea);
                    RefreshCraftsGrid();
                }
            }
        }

        internal static string GetAreaNameRu(EAreaType t)
        {
            if (Loc.TryEftRaw($"hideout_area_{(int)t}_name", out var eftName) && !string.IsNullOrEmpty(eftName))
                return eftName.Trim();
            return t switch
            {
                EAreaType.Vents => Loc.Eft("hideout_area_0_name"),
                EAreaType.Security => Loc.Eft("hideout_area_1_name"),
                EAreaType.WaterCloset => Loc.Eft("hideout_area_2_name"),
                EAreaType.Stash => Loc.Eft("Tutorial_TabGearStash_Title"),
                EAreaType.Generator => Loc.Eft("hideout_area_4_name"),
                EAreaType.Heating => Loc.T("Отопление", "Heating"),
                EAreaType.WaterCollector => Loc.Eft("hideout_area_6_name"),
                EAreaType.MedStation => Loc.Eft("hideout_area_7_name"),
                EAreaType.Kitchen => Loc.Eft("hideout_area_8_name"),
                EAreaType.RestSpace => Loc.Eft("RestSpace"),
                EAreaType.Workbench => Loc.Eft("hideout_area_10_name"),
                EAreaType.IntelligenceCenter => Loc.Eft("hideout_area_11_name"),
                EAreaType.ShootingRange => Loc.Eft("hideout_area_12_name"),
                EAreaType.Library => Loc.Eft("hideout_area_13_name"),
                EAreaType.ScavCase => Loc.Eft("ScavCase"),
                EAreaType.Illumination => Loc.Eft("hideout_area_15_name"),
                EAreaType.PlaceOfFame => Loc.T("Стенд славы", "Hall of Fame"),
                EAreaType.AirFilteringUnit => Loc.Eft("AirFilteringUnit"),
                EAreaType.SolarPower => Loc.Eft("SolarPower"),
                EAreaType.BoozeGenerator => Loc.Eft("BoozeGenerator"),
                EAreaType.BitcoinFarm => Loc.T("Биткоин-ферма", "Bitcoin Farm"),
                EAreaType.Gym => Loc.T("Спортзал", "Gym"),
                EAreaType.WeaponStand => Loc.Eft("WEAPONSTAND"),
                EAreaType.WeaponStandSecondary => Loc.T("Оружейный стенд (задняя)", "Weapon Rack (Secondary)"),
                EAreaType.EquipmentPresetsStand => Loc.T("Стенд снаряжения", "Gear Rack"),
                EAreaType.CircleOfCultists => Loc.Eft("CIRCLEOFCULTISTS"),
                EAreaType.EmergencyWall => Loc.Eft("EmergencyWall"),
                EAreaType.ChristmasIllumination => Loc.Eft("hideout_area_21_name"),
                _ => t.ToString()
            };
        }

        internal static string GetSkillNameRu(string skillId)
        {
            if (string.IsNullOrEmpty(skillId)) return skillId;
            return Loc.Key(skillId);
        }

        public void Refresh()
        {
            if (_listContent == null || _session == null) return;
            SyncProductionsFromProfile();
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                Destroy(_listContent.GetChild(i).gameObject);
            _areaTimers.Clear();
            _areaRowCraftLabels.Clear();

            var areas = _session.GetHideoutAreasInfo();
            if (areas == null) return;
            var levelByType = areas.ToDictionary(a => a.Type, a => a.Level);
            var stashCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var stashFirCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var stashItems = CollectAvailableCraftItems(CustomDragState.InvController, _session, null);
            foreach (var it in stashItems)
            {
                int cnt = it.StackMaxSize > 1 ? it.StackObjectsCount : Math.Max(1, it.StackObjectsCount);
                if (cnt <= 0) continue;
                stashCounts[it.StringTemplateId] = stashCounts.TryGetValue(it.StringTemplateId, out int c) ? c + cnt : cnt;
                if (it.SpawnedInSession)
                    stashFirCounts[it.StringTemplateId] = stashFirCounts.TryGetValue(it.StringTemplateId, out int fc) ? fc + cnt : cnt;
            }

            bool HasAllItems(int areaType, int lv)
            {
                if (_stageItemReqs.TryGetValue((areaType, lv), out var reqList))
                {
                    foreach (var (tplId, need, isFir) in reqList)
                    {
                        var dict = isFir ? stashFirCounts : stashCounts;
                        if (!dict.TryGetValue(tplId, out int have) || have < need) return false;
                    }
                }
                if (_stageTraderReqs.TryGetValue((areaType, lv), out var tReqs))
                {
                    foreach (var (tid, reqLl, unlockOnly) in tReqs)
                    {
                        var tr = _session.Traders?.FirstOrDefault(t => t != null && t.Id == tid);
                        if (tr == null) return false;
                        if (unlockOnly && tr.Info != null && !tr.Info.Unlocked) return false;
                        if (!unlockOnly && tr.LoyaltyLevel < reqLl) return false;
                    }
                }
                if (_stageSkillReqs.TryGetValue((areaType, lv), out var sReqs))
                {
                    var skills = _session.Profile?.Skills?.Skills;
                    foreach (var (skName, reqLv) in sReqs)
                    {
                        var sk = skills?.FirstOrDefault(s => s != null && string.Equals(s.Id.ToString(), skName, StringComparison.OrdinalIgnoreCase));
                        if (sk == null || sk.Level < reqLv) return false;
                    }
                }
                if (_stageQuestReqs.TryGetValue((areaType, lv), out var qReqs))
                {
                    var qData = _session.Profile?.QuestsData;
                    foreach (var qid in qReqs)
                    {
                        if (qData == null || !qData.Any(q => q != null && q.Id == qid && q.Status == EQuestStatus.Success))
                            return false;
                    }
                }
                return true;
            }

            bool IsRoomLocked(EFT.AreaInfo a)
            {
                if (a.Level > 0) return false;
                if (_stageAreaReqs.TryGetValue((a.Type, 1), out var r1))
                    return r1.Any(r => !levelByType.TryGetValue((int)r.ReqArea, out int cl) || cl < r.ReqLevel);
                return false;
            }

            bool HasCraftRecipes(int areaType) =>
                _recipes?.ProductionSchemes != null && _recipes.ProductionSchemes.Any(s => s != null && s.areaType == areaType);

            int GetAreaSortPriority(EFT.AreaInfo a)
            {
                if (a.AreaType == EAreaType.Generator && a.Level > 0) return 0;
                if (IsRoomLocked(a)) return 3;
                if (HasCraftRecipes(a.Type)) return 1;
                return 2;
            }

            foreach (var area in areas.OrderBy(GetAreaSortPriority).ThenBy(a => a.Type))
            {
                if (area.AreaType == EAreaType.Stash || area.AreaType == EAreaType.WeaponStandSecondary) continue;
                bool selected = area.Type == _selectedAreaType;
                int nextLevel = area.Level + 1;
                bool isMaxLevel = _areaMaxLevel.TryGetValue(area.Type, out int maxLv) && area.Level >= maxLv;

                var missingReqs = new List<(EAreaType ReqArea, int ReqLevel)>();
                if (!isMaxLevel && _stageAreaReqs.TryGetValue((area.Type, nextLevel), out var reqs))
                {
                    foreach (var r in reqs)
                    {
                        if (!levelByType.TryGetValue((int)r.ReqArea, out int curLv) || curLv < r.ReqLevel)
                            missingReqs.Add(r);
                    }
                }

                bool roomLocked = area.Level <= 0 && missingReqs.Count > 0;
                bool upgradeLocked = !isMaxLevel && missingReqs.Count > 0;

                Color rowBg = roomLocked
                    ? new Color(0.11f, 0.11f, 0.12f, 0.65f)
                    : (selected ? FastMenuWidgets.BtnActive : FastMenuWidgets.SlotBg);
                Color rowBorder = roomLocked ? new Color(0.28f, 0.28f, 0.30f, 0.7f) : FastMenuWidgets.BorderOlive;

                var row = FastMenuWidgets.CreatePanel($"Area_{area.Type}", _listContent, Vector2.zero, Vector2.one, rowBg, rowBorder);
                var rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 36f;
                rle.minHeight = 36f;

                int completeUnix = (area.CompleteTime.HasValue && area.CompleteTime.Value > 0)
                    ? area.CompleteTime.Value
                    : (_localCompleteUnix.TryGetValue(area.Type, out var lu) ? lu : 0);
                long nowSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                bool constructing = area.Constructing || completeUnix > nowSec;
                if (constructing && completeUnix > 0 && completeUnix <= nowSec && !_completingAreas.Contains(area.Type))
                {
                    CompleteAreaUpgradeAsync(area.Type);
                }

                bool canBuildNow = !roomLocked && !isMaxLevel && !upgradeLocked && !constructing && HasAllItems(area.Type, nextLevel);
                Color nameColor = roomLocked
                    ? new Color(0.50f, 0.50f, 0.52f, 0.85f)
                    : (canBuildNow ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextBeige);

                var capturedArea = area;
                var nameBtn = FastMenuWidgets.CreateButton(row.transform, _font,
                    $"{GetAreaNameRu(area.AreaType)} ({Loc.Eft("LVLKILLLIST")} {area.Level})", 12f,
                    Color.clear, nameColor, () =>
                    {
                        if (roomLocked) return;
                        _selectedAreaType = capturedArea.Type;
                        Refresh();
                        RefreshCraftsGrid();
                    });
                nameBtn.interactable = !roomLocked;
                string? activeCraftId = null;
                int activeCraftCompleteUnix = 0;
                string activeCraftShortName = "";
                if (!constructing && _recipes?.ProductionSchemes != null && _activeCrafts.Count > 0)
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    foreach (var s in _recipes.ProductionSchemes)
                    {
                        if (s != null && s.areaType == area.Type && _activeCrafts.TryGetValue(s._id, out int acu))
                        {
                            activeCraftId = s._id;
                            activeCraftCompleteUnix = acu;
                            activeCraftShortName = !string.IsNullOrEmpty(s.endProduct) && factory != null
                                ? Loc.ItemShortName(CreateEndProductItem(factory, s.endProduct))
                                : Loc.T("Крафт", "Craft");
                            if (string.IsNullOrEmpty(activeCraftShortName)) activeCraftShortName = Loc.T("Крафт", "Craft");
                            break;
                        }
                    }
                }

                var nbrt = nameBtn.GetComponent<RectTransform>();
                nbrt.anchorMin = new Vector2(0.02f, 0.05f);
                nbrt.anchorMax = new Vector2(constructing ? 0.98f : 0.73f, 0.95f);
                nbrt.offsetMin = Vector2.zero;
                nbrt.offsetMax = Vector2.zero;
                var ntmp = nameBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (ntmp != null)
                {
                    ntmp.alignment = TextAlignmentOptions.MidlineLeft;
                    if (constructing)
                    {
                        var ntrt = ntmp.rectTransform;
                        ntrt.anchorMax = new Vector2(0.72f, 1f);
                        ntmp.enableWordWrapping = false;
                        ntmp.overflowMode = TextOverflowModes.Ellipsis;
                    }
                    else if (activeCraftId != null && area.AreaType != EAreaType.BitcoinFarm)
                    {
                        var ntrt = ntmp.rectTransform;
                        ntrt.anchorMax = new Vector2(0.58f, 1f);
                        ntmp.enableWordWrapping = false;
                        ntmp.overflowMode = TextOverflowModes.Ellipsis;
                    }
                }

                if (!constructing && area.AreaType == EAreaType.BitcoinFarm && area.Level > 0)
                {
                    SyncBitcoinFarmState(area, out int btcReady, out int btcNext, out int btcGpus, out bool btcGen);
                    long nowBtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    string btcText = btcReady > 0
                        ? $"0.2BTC • {Loc.Eft("Arena/Armory/LevelReward/unlockedState")} (x{btcReady})"
                        : (!btcGen ? Loc.T("Нет электричества", "No power") : (btcGpus == 0 ? Loc.T("Нет карт", "No GPUs") : $"0.2BTC • {TimeSpan.FromSeconds(Math.Max(0, btcNext - nowBtc)):hh\\:mm\\:ss}"));
                    Color btcCol = btcReady > 0 ? FastMenuWidgets.TextGreen : (btcGen && btcGpus > 0 ? FastMenuWidgets.TextGold : new Color(0.88f, 0.35f, 0.30f, 1f));
                    _btcRowLabel = FastMenuWidgets.CreateText(row.transform, _font, btcText, 12f,
                        new Vector2(0.45f, 0.08f), new Vector2(0.74f, 0.92f),
                        TextAlignmentOptions.MidlineRight, btcCol);
                    _btcRowLabel.raycastTarget = false;
                }
                else if (!constructing && activeCraftId != null)
                {
                    long cLeft = Math.Max(0, activeCraftCompleteUnix - DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    GetGeneratorPowerStatus(out bool hasF, out bool powOn);
                    var activeSch = _recipes?.ProductionSchemes?.FirstOrDefault(s => s != null && s._id == activeCraftId);
                    bool needsPow = DoesRecipeRequirePower(area.Type, activeSch);
                    string initText = cLeft <= 0
                        ? $"{activeCraftShortName} • {Loc.Eft("Arena/Armory/LevelReward/unlockedState")}"
                        : ((!hasF || !powOn) && needsPow
                            ? $"{activeCraftShortName} • {(!powOn ? Loc.T("НЕТ СВЕТА", "NO POWER") : Loc.Eft("RestSpace/NoFuel"))}"
                            : $"{activeCraftShortName} • {TimeSpan.FromSeconds(cLeft).ToString(cLeft >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss")}");
                    Color initCol = cLeft <= 0 ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold;
                    var craftRowLbl = FastMenuWidgets.CreateText(row.transform, _font, initText, 12f,
                        new Vector2(0.45f, 0.08f), new Vector2(0.74f, 0.92f),
                        TextAlignmentOptions.MidlineRight, initCol);
                    craftRowLbl.raycastTarget = false;
                    _areaRowCraftLabels[activeCraftId] = (craftRowLbl, activeCraftCompleteUnix, activeCraftShortName, area.Type);
                }
                else if (!constructing && area.AreaType == EAreaType.AirFilteringUnit && area.Level > 0)
                {
                    _airFilterRowLabel = FastMenuWidgets.CreateText(row.transform, _font, "", 12f,
                        new Vector2(0.45f, 0.08f), new Vector2(0.74f, 0.92f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
                    _airFilterRowLabel.raycastTarget = false;
                    UpdateAirFilterRowLabel(area);
                }
                else if (!constructing && area.AreaType == EAreaType.Gym && area.Level > 0)
                {
                    _gymRowLabel = FastMenuWidgets.CreateText(row.transform, _font, "", 12f,
                        new Vector2(0.45f, 0.08f), new Vector2(0.74f, 0.92f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
                    _gymRowLabel.raycastTarget = false;
                    UpdateGymRowLabel();
                }
                else if (!constructing && area.AreaType == EAreaType.ScavCase && area.Level > 0)
                {
                    _scavCaseRowLabel = FastMenuWidgets.CreateText(row.transform, _font, "", 12f,
                        new Vector2(0.45f, 0.08f), new Vector2(0.74f, 0.92f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
                    _scavCaseRowLabel.raycastTarget = false;
                    UpdateScavCaseRowLabel();
                }
                else if (!constructing && area.AreaType == EAreaType.CircleOfCultists && area.Level > 0)
                {
                    _cultistRowLabel = FastMenuWidgets.CreateText(row.transform, _font, "", 12f,
                        new Vector2(0.45f, 0.08f), new Vector2(0.74f, 0.92f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
                    _cultistRowLabel.raycastTarget = false;
                    UpdateCultistRowLabel();
                }

                if (constructing)
                {
                    long left = Math.Max(0, completeUnix - DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    var timerTxt = FastMenuWidgets.CreateText(row.transform, _font,
                        TimeSpan.FromSeconds(left).ToString(left >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss"), 11f,
                        new Vector2(0.75f, 0.08f), new Vector2(0.98f, 0.92f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
                    timerTxt.raycastTarget = false;
                    _areaTimers[area.Type] = (timerTxt, completeUnix);
                }
                else
                {
                    string upgLabel = isMaxLevel ? Loc.Eft("ragfair/MAX.") : Loc.T($"УР. {nextLevel}", $"LV. {nextLevel}");
                    Color upgBg = (isMaxLevel || upgradeLocked) ? new Color(0.14f, 0.14f, 0.15f, 0.7f) : FastMenuWidgets.BtnNormal;
                    Color upgTxt = (isMaxLevel || upgradeLocked) ? new Color(0.45f, 0.45f, 0.47f, 0.85f) : FastMenuWidgets.TextGold;
                    var upgBtn = FastMenuWidgets.CreateButton(row.transform, _font, upgLabel, 12f,
                        upgBg, upgTxt, () => { if (!isMaxLevel && !upgradeLocked) ShowUpgradeConfirm(capturedArea); });
                    upgBtn.interactable = !isMaxLevel && !upgradeLocked;
                    var ubrt = upgBtn.GetComponent<RectTransform>();
                    ubrt.anchorMin = new Vector2(0.75f, 0.14f);
                    ubrt.anchorMax = new Vector2(0.98f, 0.86f);
                    ubrt.offsetMin = Vector2.zero;
                    ubrt.offsetMax = Vector2.zero;
                }

                var reqLines = new List<string>();
                foreach (var r in missingReqs)
                    reqLines.Add($"• {GetAreaNameRu(r.ReqArea)} ({Loc.Eft("LVLKILLLIST")} {r.ReqLevel})");
                if (!isMaxLevel && _stageTraderReqs.TryGetValue((area.Type, nextLevel), out var rowTraderReqs))
                {
                    foreach (var (tid, reqLl, unlockOnly) in rowTraderReqs)
                    {
                        var tr = _session.Traders?.FirstOrDefault(t => t != null && t.Id == tid);
                        string tName = Loc.TraderName(tr, tid);
                        if (unlockOnly)
                        {
                            bool ok = tr != null && (tr.Info == null || tr.Info.Unlocked);
                            string col = ok ? "#7CC850" : "#E05050";
                            reqLines.Add(Loc.T($"<color={col}>• {tName} — требуется открыть торговца</color>", $"<color={col}>• {tName} — trader unlock required</color>"));
                        }
                        else
                        {
                            int curLl = tr?.LoyaltyLevel ?? 0;
                            bool ok = curLl >= reqLl;
                            string col = ok ? "#7CC850" : "#E05050";
                            reqLines.Add(Loc.T($"<color={col}>• {tName} — УЛ {reqLl} (сейчас {curLl})</color>", $"<color={col}>• {tName} — LL {reqLl} (now {curLl})</color>"));
                        }
                    }
                }
                if (!isMaxLevel && _stageSkillReqs.TryGetValue((area.Type, nextLevel), out var rowSkillReqs))
                {
                    var skills = _session.Profile?.Skills?.Skills;
                    foreach (var (skName, reqLv) in rowSkillReqs)
                    {
                        var sk = skills?.FirstOrDefault(s => s != null && string.Equals(s.Id.ToString(), skName, StringComparison.OrdinalIgnoreCase));
                        int curLv = sk?.Level ?? 0;
                        bool ok = curLv >= reqLv;
                        string col = ok ? "#7CC850" : "#E05050";
                        reqLines.Add(Loc.T($"<color={col}>• Навык «{GetSkillNameRu(skName)}» — Ур. {reqLv} (сейчас {curLv})</color>", $"<color={col}>• Skill \"{GetSkillNameRu(skName)}\" — Lv. {reqLv} (now {curLv})</color>"));
                    }
                }

                if (reqLines.Count > 0)
                {
                    string tip = $"<color=#E0C060>{Loc.T($"Для УР. {nextLevel} требуется:", $"Required for LV. {nextLevel}:")}</color>\n" +
                        string.Join("\n", reqLines);
                    var hover = row.AddComponent<HideoutReqHover>();
                    hover.Text = tip;
                    hover.CanvasRoot = transform.root;
                    hover.Font = _font;
                }
            }
        }

        internal void RefreshCraftsGrid()
        {
            if (_craftsContent == null) return;
            for (int i = _craftsContent.childCount - 1; i >= 0; i--)
                Destroy(_craftsContent.GetChild(i).gameObject);
            _craftTileTimers.Clear();
            _areaGridPreviews.Clear();
            _areaSlotBorders.Clear();

            if (_selectedAreaType < 0 || _recipes?.ProductionSchemes == null)
            {
                if (_zoneControlsPanel != null) _zoneControlsPanel.SetActive(false);
                if (_gridHostRt != null)
                {
                    _gridHostRt.anchorMax = new Vector2(0.99f, 0.91f);
                    _gridHostRt.gameObject.SetActive(false);
                }
                _craftsHeader.text = Loc.T("Выберите комнату убежища слева", "Select a hideout zone on the left");
                return;
            }

            var areas = _session?.GetHideoutAreasInfo();
            var curAreaObj = areas?.FirstOrDefault(a => a != null && a.Type == _selectedAreaType);
            var levelByType = areas?.ToDictionary(a => a.Type, a => a.Level) ?? new Dictionary<int, int>();
            int currentAreaLv = levelByType.TryGetValue(_selectedAreaType, out int lv) ? lv : 0;
            if (currentAreaLv <= 0)
            {
                if (_zoneControlsPanel != null) _zoneControlsPanel.SetActive(false);
                if (_gridHostRt != null)
                {
                    _gridHostRt.anchorMax = new Vector2(0.99f, 0.91f);
                    _gridHostRt.gameObject.SetActive(false);
                }
                _craftsHeader.text = Loc.T($"{GetAreaNameRu((EAreaType)_selectedAreaType)}: комната не построена (постройте Ур. 1)", $"{GetAreaNameRu((EAreaType)_selectedAreaType)}: not built (build Lv. 1)");
                return;
            }
            if (_gridHostRt != null && !_gridHostRt.gameObject.activeSelf)
                _gridHostRt.gameObject.SetActive(true);

            bool hasZonePanel = RefreshZoneControlsPanel(curAreaObj);
            var selType = (EAreaType)_selectedAreaType;
            bool isNativeStashZone = selType == EAreaType.PlaceOfFame || selType == EAreaType.WeaponStand ||
                                     selType == EAreaType.WeaponStandSecondary || selType == EAreaType.CircleOfCultists ||
                                     selType == EAreaType.EquipmentPresetsStand;
            bool scavCaseReady = selType == EAreaType.ScavCase && GetScavCaseProductionState().State == 2;
            bool isBonusOrNoGrid = selType == EAreaType.ShootingRange || selType == EAreaType.Library ||
                                   selType == EAreaType.RestSpace || selType == EAreaType.Heating ||
                                   selType == EAreaType.Security || selType == EAreaType.Vents ||
                                   selType == EAreaType.Illumination || selType == EAreaType.SolarPower ||
                                   selType == EAreaType.EmergencyWall || selType == EAreaType.ChristmasIllumination ||
                                   selType == EAreaType.AirFilteringUnit || selType == EAreaType.Gym ||
                                   (selType == EAreaType.WaterCollector && currentAreaLv < 2) ||
                                   (selType == EAreaType.ScavCase && !scavCaseReady);
            if (_zoneControlsPanel != null)
            {
                _zoneControlsPanel.SetActive(hasZonePanel);
                var zrt = _zoneControlsPanel.GetComponent<RectTransform>();
                if (zrt != null)
                {
                    bool compactBonus = selType == EAreaType.Library || selType == EAreaType.Heating ||
                                        selType == EAreaType.Security || selType == EAreaType.Vents ||
                                        selType == EAreaType.SolarPower ||
                                        (selType == EAreaType.RestSpace && currentAreaLv < 3) ||
                                        (selType == EAreaType.WaterCollector && currentAreaLv < 3);
                    float minY = selType == EAreaType.BitcoinFarm ? 0.38f
                               : selType == EAreaType.CircleOfCultists && (curAreaObj?.Slots?.Length ?? 0) > 0 ? 0.72f
                               : isNativeStashZone ? 0.80f
                               : compactBonus ? 0.78f
                               : 0.67f;
                    zrt.anchorMin = new Vector2(0.01f, minY);
                }
            }
            if (_gridHostRt != null)
            {
                _gridHostRt.gameObject.SetActive(!isBonusOrNoGrid);
                float topY = !hasZonePanel ? 0.91f
                           : selType == EAreaType.BitcoinFarm ? 0.37f
                           : selType == EAreaType.CircleOfCultists && (curAreaObj?.Slots?.Length ?? 0) > 0 ? 0.71f
                           : isNativeStashZone ? 0.79f
                           : (selType == EAreaType.WaterCollector && currentAreaLv < 3) ? 0.77f
                           : 0.655f;
                _gridHostRt.anchorMax = new Vector2(0.99f, topY);
                var gridBg = _craftsContent.GetComponent<Image>();
                if (gridBg != null)
                    gridBg.enabled = !isNativeStashZone && selType != EAreaType.BitcoinFarm && selType != EAreaType.ScavCase;
            }

            if (isBonusOrNoGrid)
            {
                _craftsHeader.text = $"{GetAreaNameRu(selType)} ({Loc.Eft("LVLKILLLIST")} {currentAreaLv})";
                return;
            }
            if (selType == EAreaType.BitcoinFarm && curAreaObj != null)
            {
                RenderBitcoinFarmBottomSlots(curAreaObj);
                return;
            }
            if (isNativeStashZone)
            {
                RenderNativeHideoutStash(selType, curAreaObj);
                return;
            }
            if (selType == EAreaType.ScavCase && RenderScavCaseRewardsIfReady())
            {
                return;
            }

            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (factory == null) return;

            var qData = _session?.Profile?.QuestsData;
            var areaSchemes = _recipes.ProductionSchemes.Where(s =>
            {
                if (s == null || s.areaType != _selectedAreaType) return false;
                if (_selectedAreaType == (int)EAreaType.WaterCollector && s.endProduct == SuperwaterTpl && currentAreaLv < 3)
                    return false;
                int reqLv = Math.Max(1, s.Level);
                if (reqLv > currentAreaLv) return false;
                if (s.requirements != null)
                {
                    foreach (var ar in s.requirements.OfType<EFT.Hideout.AreaRequirement>())
                    {
                        if (!levelByType.TryGetValue((int)ar.AreaType, out int curA) || curA < ar.RequiredLevel)
                            return false;
                    }
                    foreach (var qr in s.requirements.OfType<EFT.Hideout.QuestRequirement>())
                    {
                        if (qData == null || !qData.Any(q => q != null && q.Id == qr.QuestId &&
                            (q.Status == EQuestStatus.Started || q.Status == EQuestStatus.AvailableForFinish || q.Status == EQuestStatus.Success)))
                            return false;
                    }
                }
                return true;
            }).ToList();

            if (_selectedAreaType == (int)EAreaType.WaterCollector)
                SyncWaterCollectorCraftState();

            var activeInArea = _selectedAreaType == (int)EAreaType.WaterCollector
                ? areaSchemes.FirstOrDefault(s => s.endProduct != SuperwaterTpl && _activeCrafts.ContainsKey(s._id))
                : areaSchemes.FirstOrDefault(s => _activeCrafts.ContainsKey(s._id));
            if (activeInArea != null)
            {
                areaSchemes = new List<EFT.Hideout.ProductionScheme> { activeInArea };
                _craftsHeader.text = Loc.T(
                    $"{GetAreaNameRu((EAreaType)_selectedAreaType)}: идёт изготовление (заберите готовый предмет)",
                    $"{GetAreaNameRu((EAreaType)_selectedAreaType)}: crafting in progress (collect finished item)");
            }
            else
            {
                _craftsHeader.text = Loc.T(
                    $"{GetAreaNameRu((EAreaType)_selectedAreaType)} (Ур. {currentAreaLv}): доступных крафтов ({areaSchemes.Count})",
                    $"{GetAreaNameRu((EAreaType)_selectedAreaType)} (Lv. {currentAreaLv}): available crafts ({areaSchemes.Count})");
            }

            var entries = new List<(EFT.Hideout.ProductionScheme Scheme, Item EndItem)>();
            foreach (var sc in areaSchemes)
            {
                var item = CreateEndProductItem(factory, sc.endProduct);
                if (item != null) entries.Add((sc, item));
            }

            FastMenuWidgets.ComputeFullWidthGridMetrics(_craftsContent, CustomDragState.CurrentStashCellSize, 8, out int cols, out float cell, out float viewW);
            var packed = FastMenuWidgets.PackItemsTight(entries, e => e.EndItem, cols, out int totalRows);
            _craftsContent.sizeDelta = new Vector2(viewW, Math.Max(8, totalRows) * cell);

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var p in packed)
            {
                var capturedScheme = p.Entry.Scheme;
                var capturedItem = p.Entry.EndItem;
                bool isCrafting = _activeCrafts.TryGetValue(capturedScheme._id, out int completeUnix);
                bool isReady = isCrafting && now >= completeUnix;
                bool isWaterNoFilter = _selectedAreaType == (int)EAreaType.WaterCollector &&
                                       capturedScheme.endProduct == SuperwaterTpl &&
                                       !isCrafting && !HasActiveWaterFilter(curAreaObj);

                string bottomLabel;
                if (isReady)
                    bottomLabel = Loc.Eft("Get items").Trim().ToUpperInvariant();
                else if (isCrafting)
                    bottomLabel = TimeSpan.FromSeconds(Math.Max(0, completeUnix - now)).ToString(completeUnix - now >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss");
                else if (isWaterNoFilter)
                {
                    int pausedRem = LoadWaterPausedSec();
                    bottomLabel = pausedRem > 0
                        ? $"{Loc.T("НЕТ ФИЛЬТРА", "NO FILTER")}\n{Loc.T("Осталось", "Left")}: {TimeSpan.FromSeconds(pausedRem):hh\\:mm\\:ss}"
                        : Loc.T("НЕТ ФИЛЬТРА", "NO FILTER");
                }
                else if (capturedScheme.isEncoded)
                    bottomLabel = $"{Loc.Eft("EPanelType/Decryption").TrimEnd(':')} ({capturedScheme.count})";
                else
                    bottomLabel = $"{capturedScheme.count} шт.";

                Color border = isReady
                    ? FastMenuWidgets.TextGreen
                    : isCrafting
                        ? FastMenuWidgets.TextGold
                        : isWaterNoFilter
                            ? new Color(0.85f, 0.30f, 0.25f, 1f)
                            : capturedScheme.isEncoded
                                ? new Color(0.30f, 0.78f, 0.88f, 1f)
                                : FastMenuWidgets.BorderOlive;

                var tile = FastMenuWidgets.SpawnStashStyleTile(_craftsContent, capturedItem, p.X, p.Y, p.W, p.H, cell, _font,
                    bottomLabel, border, () =>
                    {
                        bool craftingNow = _activeCrafts.TryGetValue(capturedScheme._id, out int cu);
                        bool readyNow = craftingNow && DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= cu;
                        if (readyNow && _session != null)
                        {
                            _ = CollectCraftAsync(capturedScheme._id, capturedItem, -1, -1, ItemRotation.Horizontal);
                        }
                        else if (_selectedAreaType == (int)EAreaType.WaterCollector && capturedScheme.endProduct == SuperwaterTpl && !craftingNow)
                        {
                            _craftsHeader.text = "Вставьте фильтр для воды в слот выше";
                        }
                        else if (!craftingNow)
                        {
                            ShowCraftConfirm(capturedScheme, capturedItem);
                        }
                    });

                var tileImg = tile.GetComponentsInChildren<Image>(true).FirstOrDefault(im => im.gameObject.name == "Icon")
                           ?? tile.GetComponentsInChildren<Image>(true).FirstOrDefault(im => im.gameObject != tile);
                var craftDrag = tile.AddComponent<CustomCraftDragItem>();
                craftDrag.SchemeId = capturedScheme._id;
                craftDrag.Item = capturedItem;
                craftDrag.IconImage = tileImg;
                craftDrag.CanvasRoot = transform.root;
                craftDrag.IsReadyFunc = () => _activeCrafts.TryGetValue(capturedScheme._id, out int cu) && DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= cu;

                if (isCrafting)
                {
                    var tmps = tile.GetComponentsInChildren<TextMeshProUGUI>(true);
                    var bTmp = tmps.Length > 1 ? tmps[^1] : tmps.FirstOrDefault();
                    if (bTmp != null)
                    {
                        bTmp.color = isReady ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold;
                        _craftTileTimers[capturedScheme._id] = (bTmp, completeUnix, tile.GetComponent<Image>());
                    }
                }

                var hover = tile.AddComponent<RagfairOfferHover>();
                hover.Item = capturedItem;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
                hover.GetExtraLine = () => BuildCraftTooltipExtra(capturedScheme);
            }
        }

        private string? BuildCraftTooltipExtra(EFT.Hideout.ProductionScheme scheme)
        {
            if (scheme == null) return null;
            var sb = new System.Text.StringBuilder();
            var span = TimeSpan.FromSeconds(Math.Max(1, scheme.productionTime));
            string timeStr = span.TotalHours >= 1 ? span.ToString(@"hh\:mm\:ss") : span.ToString(@"mm\:ss");
            sb.AppendLine(Loc.T($"Время крафта: <color=#58B8F8>{timeStr}</color>", $"Craft time: <color=#58B8F8>{timeStr}</color>"));

            if (scheme.requirements != null)
            {
                var stashItems = _session?.Profile?.Inventory?.Stash?.GetAllItems().Where(i => i != null).ToList() ?? new List<Item>();
                var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                foreach (var req in scheme.requirements.OfType<EFT.Hideout.ItemRequirement>())
                {
                    int have = stashItems.Where(i => i.StringTemplateId == req.TemplateId).Sum(i => i.StackObjectsCount);
                    int need = req.IntCount;
                    string name = Loc.TplShortName(req.TemplateId);
                    string col = have >= need ? "#7CC850" : "#E05050";
                    string mark = have >= need ? "✓" : "✗";
                    sb.AppendLine($"<color={col}>{mark} {name}: {have}/{need}</color>");
                }
            }
            return sb.ToString().TrimEnd();
        }

        private string BuildAreaBonusSummary(EAreaType t, int level)
        {
            var sb = new System.Text.StringBuilder();
            switch (t)
            {
                case EAreaType.Library:
                    sb.AppendLine(Loc.T("• Дополнительный опыт за рейд: +15%", "• Additional raid experience: +15%"));
                    sb.AppendLine(Loc.T("• Ускорение прокачки группы умений «Практические»: +30%", "• Practical skills leveling speed: +30%"));
                    break;
                case EAreaType.WaterCollector:
                    int hyd = level <= 1 ? 10 : (level == 2 ? 20 : 30);
                    sb.AppendLine(Loc.T($"• Скорость восстановления гидратации: +{hyd} ед./ч", $"• Hydration recovery rate: +{hyd}/h"));
                    if (level < 3)
                        sb.AppendLine(Loc.T("• Слот фильтра для воды и производство Чистой воды открываются на Ур. 3", "• Water filter slot and Purified water production unlock at Lv. 3"));
                    break;
                case EAreaType.RestSpace:
                    if (level == 1)
                    {
                        sb.AppendLine(Loc.T("• Снижение времени действия негативных эффектов: -10%", "• Negative effects duration reduction: -10%"));
                        sb.AppendLine(Loc.T("• Слот игрового диска открывается на Ур. 3", "• Game disc slot unlocks at Lv. 3"));
                    }
                    else if (level == 2)
                    {
                        sb.AppendLine(Loc.T("• Снижение времени действия негативных эффектов: -10%", "• Negative effects duration reduction: -10%"));
                        sb.AppendLine(Loc.T("• Восстановление энергии: +5 ед./ч  |  Восстановление здоровья: +5 ед./ч", "• Energy recovery: +5/h  |  Health recovery: +5/h"));
                        sb.AppendLine(Loc.T("• Слот игрового диска открывается на Ур. 3", "• Game disc slot unlocks at Lv. 3"));
                    }
                    else
                    {
                        sb.AppendLine(Loc.T("• Снижение времени действия негативных эффектов: -10%", "• Negative effects duration reduction: -10%"));
                        sb.AppendLine(Loc.T("• Восстановление энергии: +5 ед./ч  |  Восстановление здоровья: +15 ед./ч", "• Energy recovery: +5/h  |  Health recovery: +15/h"));
                        sb.AppendLine(Loc.T("• Максимальный запас энергии: +10 ед.", "• Maximum energy: +10"));
                    }
                    break;
                case EAreaType.Heating:
                    int enHeat = level == 1 ? 4 : (level == 2 ? 12 : 24);
                    sb.AppendLine(Loc.T($"• Скорость восстановления энергии: +{enHeat} ед./ч", $"• Energy recovery rate: +{enHeat}/h"));
                    if (level >= 3)
                        sb.AppendLine(Loc.T("• Ускорение снятия негативных эффектов: -50% задержки", "• Negative effects removal delay: -50%"));
                    break;
                case EAreaType.Security:
                    sb.AppendLine(Loc.T($"• Безопасность убежища (Ур. {level}) — открывает доступ к строительству и улучшению комнат", $"• Hideout Security (Lv. {level}) — unlocks zone construction & upgrades"));
                    break;
                case EAreaType.Vents:
                    sb.AppendLine(Loc.T($"• Вентиляция убежища (Ур. {level}) — открывает доступ к строительству производственных комнат", $"• Hideout Vents (Lv. {level}) — unlocks production zones"));
                    break;
                case EAreaType.Illumination:
                    string lightDesc = level == 1
                        ? Loc.T("свечное освещение", "candlelight")
                        : (level == 2 ? Loc.T("ламповое освещение", "bulb lighting") : Loc.T("полное дневное освещение", "full daylight"));
                    sb.AppendLine(Loc.T($"• Освещение убежища ({lightDesc}) — открывает доступ к улучшению комнат", $"• Hideout Illumination ({lightDesc}) — unlocks zone upgrades"));
                    break;
                case EAreaType.SolarPower:
                    sb.AppendLine(Loc.T("• Снижение расхода топлива генератором: -50%", "• Generator fuel consumption reduction: -50%"));
                    break;
                case EAreaType.EmergencyWall:
                    if (level < 6)
                        sb.AppendLine(Loc.T("• Повреждённая стена даёт штрафы к расходу топлива и восстановлению — улучшите до Ур. 6", "• Damaged wall gives fuel & recovery penalties — upgrade to Lv. 6"));
                    else
                        sb.AppendLine(Loc.T("• Расход топлива: -20%  |  Энергия и здоровье: +20 ед./ч  |  Опыт и физ. навыки: +12%", "• Fuel consumption: -20%  |  Energy & Health: +20/h  |  XP & Physical skills: +12%"));
                    break;
            }
            return sb.ToString().TrimEnd();
        }

        private (string Key, int EndUnix) LoadCultistState()
        {
            string pid = _session?.Profile?.Id ?? "default";
            string key = PlayerPrefs.GetString($"FastMenu_CultistKey_{pid}", "");
            int end = PlayerPrefs.GetInt($"FastMenu_CultistEnd_{pid}", 0);
            return (key, end);
        }

        private void SaveCultistState(string key, int endUnix)
        {
            string pid = _session?.Profile?.Id ?? "default";
            PlayerPrefs.SetString($"FastMenu_CultistKey_{pid}", key ?? "");
            PlayerPrefs.SetInt($"FastMenu_CultistEnd_{pid}", Math.Max(0, endUnix));
            PlayerPrefs.Save();
        }

        public void RefreshAllAfterExamine()
        {
            if (!gameObject.activeInHierarchy) return;
            var selType = (EAreaType)_selectedAreaType;
            var curArea = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == selType);
            if (curArea != null) RefreshZoneControlsPanel(curArea);
            RefreshCraftsGrid();
        }

        private void FinishCultistRitualIfEmpty()
        {
            if (_session == null) return;
            var (st, _, key) = GetCultistsProductionStateRaw();
            if (st != 2 || string.IsNullOrEmpty(key)) return;
            CompoundItem? cultStash = null;
            CustomDragState.InvController?.Inventory?.HideoutAreaStashes?.TryGetValue(EAreaType.CircleOfCultists, out cultStash);
            bool empty = cultStash?.Grids == null || cultStash.Grids.All(g => g == null || !g.Items.Any());
            if (!empty) return;
            try { _session.FinishCultistsProduction(key); } catch { }
            _session.Profile?.Hideout?.Production?.Remove(key);
            _activeCrafts.Remove(key);
            SaveCultistState("", 0);
            _cultistSyncedKey = "";
            UpdateCultistRowLabel();
            _ = _session.FlushOperationQueue();
        }

        private void UpdateCultistRowLabel()
        {
            if (_cultistRowLabel == null) return;
            var (st, rem, _) = GetCultistsProductionState();
            if (st == 1 && rem > 0)
            {
                _cultistRowLabel.text = Loc.T($"Ритуал • {FormatDurationShort(rem)}", $"Ritual • {FormatDurationShort(rem)}");
                _cultistRowLabel.color = FastMenuWidgets.TextGold;
            }
            else if (st == 2)
            {
                _cultistRowLabel.text = Loc.T("Дары • ГОТОВО", "Offerings • READY");
                _cultistRowLabel.color = FastMenuWidgets.TextGreen;
            }
            else
            {
                _cultistRowLabel.text = "";
            }
        }

        private async void SyncCultistCircleRewardsIfEmptyAsync(string key)
        {
            if (_cultistRewardsSyncing || _session == null) return;
            var invCtrl = CustomDragState.InvController;
            if (invCtrl?.Inventory?.HideoutAreaStashes == null) return;
            if (!invCtrl.Inventory.HideoutAreaStashes.TryGetValue(EAreaType.CircleOfCultists, out var clientStash) || clientStash?.Grids == null)
                return;
            if (!string.IsNullOrEmpty(key) && _cultistSyncedKey == key && clientStash.Grids.Any(g => g != null && g.Items.Any()))
                return;

            _cultistRewardsSyncing = true;
            try
            {
                await _session.FlushOperationQueue();
                await _session.GetProfiles();

                CompoundItem? serverStash = null;
                _session.Profile?.Inventory?.HideoutAreaStashes?.TryGetValue(EAreaType.CircleOfCultists, out serverStash);
                if (serverStash?.Grids == null) return;

                var serverEntries = new List<(int GridIdx, Item It, LocationInGrid Loc)>();
                for (int gi = 0; gi < serverStash.Grids.Length; gi++)
                {
                    var sg = serverStash.Grids[gi];
                    if (sg == null) continue;
                    foreach (var kv in sg.ItemCollection)
                    {
                        if (kv.Key != null && kv.Value != null)
                            serverEntries.Add((gi, kv.Key, kv.Value));
                    }
                }
                if (serverEntries.Count == 0) return;

                var clientIds = new HashSet<string>(
                    clientStash.Grids.Where(g => g != null).SelectMany(g => g.Items).Where(it => it != null).Select(it => it.Id));
                bool differs = clientIds.Count != serverEntries.Count || serverEntries.Any(e => !clientIds.Contains(e.It.Id));
                if (!differs)
                {
                    _cultistSyncedKey = key;
                    return;
                }

                // Replace old local sacrificed items with exact server reward items (same MongoIDs & locations)
                foreach (var cg in clientStash.Grids)
                {
                    if (cg == null) continue;
                    foreach (var oldIt in cg.Items.ToList())
                    {
                        if (oldIt == null) continue;
                        try { ItemManipulator.Remove(oldIt, invCtrl, false); } catch { }
                    }
                }

                foreach (var (gi, srvIt, loc) in serverEntries)
                {
                    var targetGrid = gi < clientStash.Grids.Length ? clientStash.Grids[gi] : clientStash.Grids.FirstOrDefault(g => g != null);
                    if (targetGrid == null) continue;
                    try
                    {
                        var addRes = ItemManipulator.Add(srvIt, targetGrid.CreateItemAddress(loc), invCtrl, false);
                        if (addRes.Failed)
                        {
                            var free = targetGrid.FindFreeSpace(srvIt);
                            if (free != null) ItemManipulator.Add(srvIt, targetGrid.CreateItemAddress(free), invCtrl, false);
                        }
                    }
                    catch { }
                }

                _cultistSyncedKey = key;
                FastMenuUI.Sync3DHideoutAreaStashes();
                if (_selectedAreaType == (int)EAreaType.CircleOfCultists)
                {
                    var cArea = _session.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.CircleOfCultists);
                    if (cArea != null) RefreshZoneControlsPanel(cArea);
                    RefreshCraftsGrid();
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] SyncCultistCircleRewardsIfEmptyAsync error: {ex.Message}");
            }
            finally
            {
                _cultistRewardsSyncing = false;
            }
        }

        private (int State, int RemainingSec, string Key) GetCultistsProductionStateRaw()
        {
            var prods = _session?.Profile?.Hideout?.Production;
            var cultSchemeIds = new HashSet<string>(
                (_recipes?.CultistsSchemes?.Where(c => c != null && !string.IsNullOrEmpty(c._id)).Select(c => c._id))
                ?? Enumerable.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (prods != null)
            {
                foreach (var kv in prods)
                {
                    var p = kv.Value;
                    if (p == null) continue;
                    bool isCult = cultSchemeIds.Contains(kv.Key) ||
                                  (!string.IsNullOrEmpty(p.RecipeId) && cultSchemeIds.Contains(p.RecipeId)) ||
                                  kv.Key.IndexOf("cult", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  (_recipes?.ProductionSchemes?.All(s => s?._id != kv.Key) == true &&
                                   _recipes?.ScavCaseSchemes?.All(s => s?._id != kv.Key) == true);
                    if (!isCult) continue;
                    if (p.AvailableForFinish || (p.Products != null && p.Products.Length > 0))
                        return (2, 0, kv.Key);
                    if (p.StartTimestamp > 0 && p.ProductionTime > 0)
                    {
                        int endUnix = (int)(p.StartTimestamp + p.ProductionTime);
                        if (now < endUnix)
                            return (1, Math.Max(1, (int)(endUnix - now)), kv.Key);
                        return (2, 0, kv.Key);
                    }
                }
            }
            var (savedKey, savedEnd) = LoadCultistState();
            if (!string.IsNullOrEmpty(savedKey) && savedEnd > 0)
            {
                if (now < savedEnd)
                    return (1, Math.Max(1, (int)(savedEnd - now)), savedKey);
                return (2, 0, savedKey);
            }
            return (0, 0, "");
        }

        private (int State, int RemainingSec, string Key) GetCultistsProductionState()
        {
            return GetCultistsProductionStateRaw();
        }

        private (string SchemeId, int EndUnix) LoadScavCaseState()
        {
            string pid = _session?.Profile?.Id ?? "default";
            string sid = PlayerPrefs.GetString($"FastMenu_ScavCaseScheme_{pid}", "");
            int end = PlayerPrefs.GetInt($"FastMenu_ScavCaseEnd_{pid}", 0);
            return (sid, end);
        }

        private void SaveScavCaseState(string schemeId, int endUnix)
        {
            string pid = _session?.Profile?.Id ?? "default";
            PlayerPrefs.SetString($"FastMenu_ScavCaseScheme_{pid}", schemeId ?? "");
            PlayerPrefs.SetInt($"FastMenu_ScavCaseEnd_{pid}", Math.Max(0, endUnix));
            PlayerPrefs.Save();
        }

        private void UpdateScavCaseRowLabel()
        {
            if (_scavCaseRowLabel == null) return;
            var (st, rem, _) = GetScavCaseProductionState();
            if (st == 1)
            {
                _scavCaseRowLabel.text = $"{Loc.Eft("5807c3f124597746bf2db2ce Name")} • {FormatDurationShort(rem)}";
                _scavCaseRowLabel.color = FastMenuWidgets.TextGold;
            }
            else if (st == 2)
            {
                _scavCaseRowLabel.text = $"{Loc.Eft("5807c3f124597746bf2db2ce Name")} • {Loc.Eft("READY")}";
                _scavCaseRowLabel.color = FastMenuWidgets.TextGreen;
            }
            else
            {
                _scavCaseRowLabel.text = "";
            }
        }

        private void PrunePendingScavCaseRewards()
        {
            if (_pendingScavCaseRewards.Count == 0) return;
            _pendingScavCaseRewards.RemoveAll(it => it == null || string.IsNullOrEmpty(it.Id));
        }

        private (int State, int RemainingSec, string Key) GetScavCaseProductionState()
        {
            PrunePendingScavCaseRewards();
            if (_pendingScavCaseRewards.Count > 0)
                return (2, 0, "revealed");

            var prods = _session?.Profile?.Hideout?.Production;
            var scIds = new HashSet<string>(_recipes?.ScavCaseSchemes?.Where(s => s != null).Select(s => s._id) ?? Enumerable.Empty<string>());
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (prods != null)
            {
                foreach (var kv in prods)
                {
                    var p = kv.Value;
                    if (p == null) continue;
                    if (!scIds.Contains(kv.Key)) continue;
                    bool hasProds = p.Products != null && p.Products.Length > 0;
                    if (p.AvailableForFinish || hasProds)
                        return (2, 0, kv.Key);
                    if (p.StartTimestamp > 0)
                    {
                        int endUnix = (int)(p.StartTimestamp + p.ProductionTime);
                        if (now < endUnix)
                            return (1, Math.Max(1, (int)(endUnix - now)), kv.Key);
                        return (2, 0, kv.Key);
                    }
                }
            }
            foreach (var scId in scIds)
            {
                if (_activeCrafts.TryGetValue(scId, out int endUnix) && endUnix > 0)
                    return now < endUnix ? (1, Math.Max(1, (int)(endUnix - now)), scId) : (2, 0, scId);
            }
            var (savedId, savedEnd) = LoadScavCaseState();
            if (!string.IsNullOrEmpty(savedId) && savedEnd > 0)
            {
                _activeCrafts[savedId] = savedEnd;
                return now < savedEnd ? (1, Math.Max(1, (int)(savedEnd - now)), savedId) : (2, 0, savedId);
            }
            return (0, 0, "");
        }

        private double CalculatePlaceOfFameBonus(CompoundItem? fameStash, out int validDogtags)
        {
            validDogtags = 0;
            if (fameStash == null || _session?.Profile == null) return 0.0;
            string myAccId = _session.Profile.AccountId ?? "";
            var mySide = _session.Profile.Side;
            double total = 0.0;
            foreach (var it in fameStash.GetAllItems())
            {
                var dt = it?.GetItemComponent<EFT.InventoryLogic.DogtagComponent>();
                if (dt == null) continue;
                if (!string.IsNullOrEmpty(myAccId) && dt.KillerAccountId != myAccId) continue;
                if (dt.Side == mySide) continue;
                validDogtags++;
                total += 0.04 * dt.Level;
            }
            return Math.Round(total, 1);
        }

        private bool TryQuickMoveHideoutItemToStash(EFT.InventoryLogic.InventoryController invCtrl, Item it)
        {
            var stashGrid = invCtrl?.Inventory?.Stash?.Grid;
            if (invCtrl == null || stashGrid == null || it == null) return false;
            var loc = stashGrid.FindFreeSpace(it);
            if (loc == null)
            {
                if (_craftsHeader != null) _craftsHeader.text = Loc.Eft("No free room for that item");
                return false;
            }
            if (CustomDragState.TryMove(invCtrl, it, stashGrid.CreateItemAddress(loc)))
            {
                FinishCultistRitualIfEmpty();
                FastMenuUI.Sync3DHideoutAreaStashes();
                Refresh();
                RefreshCraftsGrid();
                return true;
            }
            return false;
        }

        internal bool TryQuickTransferWithActiveHideoutZone(EFT.InventoryLogic.InventoryController invCtrl, Item item)
        {
            if (invCtrl == null || item == null || _selectedAreaType < 0) return false;
            var selType = (EAreaType)_selectedAreaType;
            bool isNativeStashZone = selType == EAreaType.PlaceOfFame || selType == EAreaType.WeaponStand ||
                                     selType == EAreaType.WeaponStandSecondary || selType == EAreaType.CircleOfCultists ||
                                     selType == EAreaType.EquipmentPresetsStand;
            if (!isNativeStashZone) return false;

            var stash = invCtrl.Inventory?.Stash;
            var areaStashes = invCtrl.Inventory?.HideoutAreaStashes;
            if (stash?.Grid == null || areaStashes == null) return false;

            // If item is currently inside any HideoutAreaStash -> move it back to Stash
            bool inAreaStash = areaStashes.Values.Any(st => st != null && item.IsChildOf(st));
            if (inAreaStash)
            {
                if (selType == EAreaType.CircleOfCultists && GetCultistsProductionStateRaw().State == 1)
                    return false;
                return TryQuickMoveHideoutItemToStash(invCtrl, item);
            }

            // Otherwise if item is in Stash -> move it into the currently open Hideout zone
            if (!item.IsChildOf(stash)) return false;

            if (selType == EAreaType.CircleOfCultists)
            {
                if (GetCultistsProductionState().State != 0) return false;
                if (!areaStashes.TryGetValue(EAreaType.CircleOfCultists, out var cStash) || cStash?.Grids == null) return false;
                foreach (var g in cStash.Grids)
                {
                    if (g != null && g.TryFindLocationForItem(item, out var addr) && CustomDragState.TryMove(invCtrl, item, addr))
                    {
                        FastMenuUI.Sync3DHideoutAreaStashes();
                        RefreshZoneControlsPanel(_session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a.AreaType == selType));
                        RefreshCraftsGrid();
                        return true;
                    }
                }
                return false;
            }

            if (selType == EAreaType.WeaponStand || selType == EAreaType.WeaponStandSecondary)
            {
                var tryStashes = new List<CompoundItem>();
                if (areaStashes.TryGetValue(EAreaType.WeaponStand, out var ws1) && ws1 != null) tryStashes.Add(ws1);
                if (areaStashes.TryGetValue(EAreaType.WeaponStandSecondary, out var ws2) && ws2 != null) tryStashes.Add(ws2);
                foreach (var ws in tryStashes)
                {
                    if (ws.Grids == null) continue;
                    foreach (var g in ws.Grids)
                    {
                        if (g != null && g.TryFindLocationForItem(item, out var addr) && CustomDragState.TryMove(invCtrl, item, addr))
                        {
                            FastMenuUI.Sync3DHideoutAreaStashes();
                            RefreshCraftsGrid();
                            return true;
                        }
                    }
                }
                return false;
            }

            if (selType == EAreaType.PlaceOfFame)
            {
                if (!areaStashes.TryGetValue(EAreaType.PlaceOfFame, out var fStash) || fStash?.Slots == null) return false;
                foreach (var sl in fStash.Slots)
                {
                    if (sl != null && sl.ContainedItem == null && sl.CanAccept(item) &&
                        CustomDragState.TryMove(invCtrl, item, sl.CreateItemAddress()))
                    {
                        FastMenuUI.Sync3DHideoutAreaStashes();
                        RefreshZoneControlsPanel(_session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a.AreaType == selType));
                        RefreshCraftsGrid();
                        return true;
                    }
                }
                return false;
            }

            if (selType == EAreaType.EquipmentPresetsStand)
            {
                if (!areaStashes.TryGetValue(EAreaType.EquipmentPresetsStand, out var eStash) || eStash?.Slots == null) return false;
                var mSlots = eStash.Slots.Where(s => s != null).ToList();
                int areaLv = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a.AreaType == EAreaType.EquipmentPresetsStand)?.Level ?? 1;
                int maxM = Math.Max(1, Math.Min(mSlots.Count, Math.Max(1, areaLv)));
                int mIdx = Math.Clamp(_selectedMannequinIdx, 0, maxM - 1);
                var mannequin = mIdx < mSlots.Count ? mSlots[mIdx].ContainedItem as CompoundItem : null;
                if (mannequin == null) return false;

                if (mannequin.Slots != null)
                {
                    foreach (var sl in mannequin.Slots)
                    {
                        if (sl == null || sl.Locked || sl.ContainedItem != null) continue;
                        if (string.Equals(sl.ID, nameof(EquipmentSlot.Pockets), StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(sl.ID, nameof(EquipmentSlot.SecuredContainer), StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(sl.ID, nameof(EquipmentSlot.Dogtag), StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (sl.CanAccept(item) && CustomDragState.TryMove(invCtrl, item, sl.CreateItemAddress()))
                        {
                            FastMenuUI.Sync3DHideoutAreaStashes();
                            RefreshCraftsGrid();
                            return true;
                        }
                    }
                    foreach (var cSlotId in new[] { nameof(EquipmentSlot.TacticalVest), nameof(EquipmentSlot.Backpack), nameof(EquipmentSlot.Pockets) })
                    {
                        var cSl = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, cSlotId, StringComparison.OrdinalIgnoreCase));
                        if (cSl?.ContainedItem is CompoundItem ci && ci.Grids != null)
                        {
                            foreach (var g in ci.Grids)
                            {
                                if (g != null && g.TryFindLocationForItem(item, out var addr) && CustomDragState.TryMove(invCtrl, item, addr))
                                {
                                    FastMenuUI.Sync3DHideoutAreaStashes();
                                    RefreshCraftsGrid();
                                    return true;
                                }
                            }
                        }
                    }
                }
            }
            return false;
        }

        private async void SwapActiveMannequinWithCharacterAsync(EFT.AreaInfo area)
        {
            var invCtrl = CustomDragState.InvController;
            var equip = invCtrl?.Inventory?.Equipment;
            CompoundItem? eStash = null;
            invCtrl?.Inventory?.HideoutAreaStashes?.TryGetValue(EAreaType.EquipmentPresetsStand, out eStash);
            if (invCtrl == null || equip == null || eStash?.Slots == null || _session == null) return;

            var mSlots = eStash.Slots.Where(s => s != null).ToList();
            int maxM = Math.Max(1, Math.Min(mSlots.Count, Math.Max(1, area.Level)));
            int mIdx = Math.Clamp(_selectedMannequinIdx, 0, maxM - 1);
            var mannequin = mIdx < mSlots.Count ? mSlots[mIdx].ContainedItem as CompoundItem : null;
            if (mannequin?.Slots == null) return;

            var swapSlotIds = new[]
            {
                nameof(EquipmentSlot.Headwear),
                nameof(EquipmentSlot.Earpiece),
                nameof(EquipmentSlot.FaceCover),
                nameof(EquipmentSlot.Eyewear),
                nameof(EquipmentSlot.ArmBand),
                nameof(EquipmentSlot.ArmorVest),
                nameof(EquipmentSlot.TacticalVest),
                nameof(EquipmentSlot.Backpack),
                nameof(EquipmentSlot.SecuredContainer),
                nameof(EquipmentSlot.FirstPrimaryWeapon),
                nameof(EquipmentSlot.SecondPrimaryWeapon),
                nameof(EquipmentSlot.Holster),
                nameof(EquipmentSlot.Scabbard)
            };

            async System.Threading.Tasks.Task<int> SwapSlotPairAsync(Slot? pSlot, Slot? mSlot)
            {
                if (pSlot == null || mSlot == null || pSlot.Locked || mSlot.Locked) return 0;
                var pItem = pSlot.ContainedItem;
                var mItem = mSlot.ContainedItem;
                if (pItem == null && mItem == null) return 0;

                if (pItem != null && mItem != null)
                {
                    var sw = ItemManipulator.Swap(pItem, mSlot.CreateItemAddress(), mItem, pSlot.CreateItemAddress(), invCtrl, true);
                    if (sw.Succeeded)
                    {
                        await invCtrl.TryRunNetworkTransaction(sw, null);
                        return 1;
                    }
                }
                else if (pItem != null && mSlot.CanAccept(pItem))
                {
                    var mv = ItemManipulator.Move(pItem, mSlot.CreateItemAddress(), invCtrl, true);
                    if (mv.Succeeded)
                    {
                        await invCtrl.TryRunNetworkTransaction(mv, null);
                        return 1;
                    }
                }
                else if (mItem != null && pSlot.CanAccept(mItem))
                {
                    var mv = ItemManipulator.Move(mItem, pSlot.CreateItemAddress(), invCtrl, true);
                    if (mv.Succeeded)
                    {
                        await invCtrl.TryRunNetworkTransaction(mv, null);
                        return 1;
                    }
                }
                return 0;
            }

            var stashGrid = invCtrl.Inventory?.Stash?.Grid;
            int changed = 0;
            if (stashGrid != null)
            {
                var tempStashedSlots = new List<(Slot PSlot, Slot MSlot, Item PItem)>();
                foreach (var sid in swapSlotIds)
                {
                    var pSlot = equip.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                    var mSlot = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                    if (pSlot == null || mSlot == null || pSlot.Locked || mSlot.Locked) continue;
                    var pItem = pSlot.ContainedItem;
                    if (pItem == null) continue;
                    var freeSt = stashGrid.FindFreeSpace(pItem);
                    if (freeSt == null) continue;
                    var mv = ItemManipulator.Move(pItem, stashGrid.CreateItemAddress(freeSt), invCtrl, true);
                    if (mv.Succeeded)
                    {
                        await invCtrl.TryRunNetworkTransaction(mv, null);
                        tempStashedSlots.Add((pSlot, mSlot, pItem));
                    }
                }

                // Also stash player SpecialSlots first
                var pPokTmp = equip.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, nameof(EquipmentSlot.Pockets), StringComparison.OrdinalIgnoreCase))?.ContainedItem as CompoundItem;
                var mPokTmp = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, nameof(EquipmentSlot.Pockets), StringComparison.OrdinalIgnoreCase))?.ContainedItem as CompoundItem;
                if (pPokTmp?.Slots != null && mPokTmp?.Slots != null)
                {
                    int spCount = Math.Min(pPokTmp.Slots.Length, mPokTmp.Slots.Length);
                    for (int si = 0; si < spCount; si++)
                    {
                        var pSp = pPokTmp.Slots[si];
                        var mSp = mPokTmp.Slots[si];
                        if (pSp == null || mSp == null || pSp.Locked || mSp.Locked || pSp.ContainedItem == null) continue;
                        var pItem = pSp.ContainedItem;
                        var freeSt = stashGrid.FindFreeSpace(pItem);
                        if (freeSt == null) continue;
                        var mv = ItemManipulator.Move(pItem, stashGrid.CreateItemAddress(freeSt), invCtrl, true);
                        if (mv.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(mv, null);
                            tempStashedSlots.Add((pSp, mSp, pItem));
                        }
                    }
                }

                // Move all mannequin items onto cleared player slots
                foreach (var sid in swapSlotIds)
                {
                    var pSlot = equip.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                    var mSlot = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                    if (pSlot == null || mSlot == null || pSlot.Locked || mSlot.Locked) continue;
                    if (pSlot.ContainedItem != null)
                    {
                        changed += await SwapSlotPairAsync(pSlot, mSlot);
                        continue;
                    }
                    var mItem = mSlot.ContainedItem;
                    if (mItem != null && pSlot.CanAccept(mItem))
                    {
                        var mv = ItemManipulator.Move(mItem, pSlot.CreateItemAddress(), invCtrl, true);
                        if (mv.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(mv, null);
                            changed++;
                        }
                    }
                }
                if (pPokTmp?.Slots != null && mPokTmp?.Slots != null)
                {
                    int spCount = Math.Min(pPokTmp.Slots.Length, mPokTmp.Slots.Length);
                    for (int si = 0; si < spCount; si++)
                    {
                        var pSp = pPokTmp.Slots[si];
                        var mSp = mPokTmp.Slots[si];
                        if (pSp == null || mSp == null || pSp.Locked || mSp.Locked) continue;
                        if (pSp.ContainedItem != null)
                        {
                            changed += await SwapSlotPairAsync(pSp, mSp);
                            continue;
                        }
                        var mItem = mSp.ContainedItem;
                        if (mItem != null && pSp.CanAccept(mItem))
                        {
                            var mv = ItemManipulator.Move(mItem, pSp.CreateItemAddress(), invCtrl, true);
                            if (mv.Succeeded)
                            {
                                await invCtrl.TryRunNetworkTransaction(mv, null);
                                changed++;
                            }
                        }
                    }
                }

                // Move stashed player items onto mannequin slots
                foreach (var (pSlot, mSlot, pItem) in tempStashedSlots)
                {
                    if (mSlot.ContainedItem == null && mSlot.CanAccept(pItem))
                    {
                        var mv = ItemManipulator.Move(pItem, mSlot.CreateItemAddress(), invCtrl, true);
                        if (mv.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(mv, null);
                            changed++;
                            continue;
                        }
                    }
                    // If mannequin slot couldn't accept, keep in stash (at least player isn't blocked)
                    changed++;
                }
            }
            else
            {
                foreach (var sid in swapSlotIds)
                {
                    var pSlot = equip.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                    var mSlot = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                    changed += await SwapSlotPairAsync(pSlot, mSlot);
                }
            }

            // Swap Pockets grid contents
            var pPockets = equip.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, nameof(EquipmentSlot.Pockets), StringComparison.OrdinalIgnoreCase))?.ContainedItem as CompoundItem;
            var mPockets = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, nameof(EquipmentSlot.Pockets), StringComparison.OrdinalIgnoreCase))?.ContainedItem as CompoundItem;
            if (pPockets != null && mPockets != null)
            {
                if (stashGrid == null && pPockets.Slots != null && mPockets.Slots != null)
                {
                    int spCount = Math.Min(pPockets.Slots.Length, mPockets.Slots.Length);
                    for (int si = 0; si < spCount; si++)
                        changed += await SwapSlotPairAsync(pPockets.Slots[si], mPockets.Slots[si]);
                }

                if (pPockets.Grids != null && mPockets.Grids != null)
                {
                    var pItems = new List<(int GridIdx, Item It, LocationInGrid Loc)>();
                    var mItems = new List<(int GridIdx, Item It, LocationInGrid Loc)>();
                    for (int gi = 0; gi < pPockets.Grids.Length; gi++)
                        if (pPockets.Grids[gi] != null)
                            foreach (var kv in pPockets.Grids[gi].ItemCollection)
                                if (kv.Key != null && kv.Value != null) pItems.Add((gi, kv.Key, kv.Value));
                    for (int gi = 0; gi < mPockets.Grids.Length; gi++)
                        if (mPockets.Grids[gi] != null)
                            foreach (var kv in mPockets.Grids[gi].ItemCollection)
                                if (kv.Key != null && kv.Value != null) mItems.Add((gi, kv.Key, kv.Value));

                    if ((pItems.Count > 0 || mItems.Count > 0) && stashGrid != null)
                    {
                        var tempStashedP = new List<(int GridIdx, Item It, LocationInGrid Loc)>();
                        foreach (var pe in pItems)
                        {
                            var freeSt = stashGrid.FindFreeSpace(pe.It);
                            if (freeSt == null) continue;
                            var mv = ItemManipulator.Move(pe.It, stashGrid.CreateItemAddress(freeSt), invCtrl, true);
                            if (mv.Succeeded)
                            {
                                await invCtrl.TryRunNetworkTransaction(mv, null);
                                tempStashedP.Add(pe);
                            }
                        }
                        foreach (var me in mItems)
                        {
                            var targetG = me.GridIdx < pPockets.Grids.Length ? pPockets.Grids[me.GridIdx] : pPockets.Grids.FirstOrDefault(g => g != null);
                            if (targetG == null) continue;
                            var mv = ItemManipulator.Move(me.It, targetG.CreateItemAddress(me.Loc), invCtrl, true);
                            if (mv.Failed)
                            {
                                var freeP = targetG.FindFreeSpace(me.It);
                                if (freeP != null) mv = ItemManipulator.Move(me.It, targetG.CreateItemAddress(freeP), invCtrl, true);
                            }
                            if (mv.Succeeded)
                            {
                                await invCtrl.TryRunNetworkTransaction(mv, null);
                                changed++;
                            }
                        }
                        foreach (var pe in tempStashedP)
                        {
                            var targetG = pe.GridIdx < mPockets.Grids.Length ? mPockets.Grids[pe.GridIdx] : mPockets.Grids.FirstOrDefault(g => g != null);
                            if (targetG == null) continue;
                            var mv = ItemManipulator.Move(pe.It, targetG.CreateItemAddress(pe.Loc), invCtrl, true);
                            if (mv.Failed)
                            {
                                var freeM = targetG.FindFreeSpace(pe.It);
                                if (freeM != null) mv = ItemManipulator.Move(pe.It, targetG.CreateItemAddress(freeM), invCtrl, true);
                            }
                            if (mv.Succeeded)
                            {
                                await invCtrl.TryRunNetworkTransaction(mv, null);
                                changed++;
                            }
                        }
                    }
                }
            }

            if (changed > 0)
            {
                await _session.FlushOperationQueue();
                FastMenuUI.Sync3DHideoutAreaStashes();
                CustomDragState.OnRefreshRequested?.Invoke();
                RefreshZoneControlsPanel(area);
                RefreshCraftsGrid();
                FastMenuUI.ShowBottomRightToast(Loc.T($"Обмен снаряжением с манекеном #{mIdx + 1} выполнен!", $"Swapped gear with mannequin #{mIdx + 1}!"));
            }
            else
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Нет подходящих предметов для обмена с манекеном", "No suitable items to swap with mannequin"));
            }
        }

        private async void EquipActiveMannequinOntoCharacterAsync(EFT.AreaInfo area)
        {
            var invCtrl = CustomDragState.InvController;
            var equip = invCtrl?.Inventory?.Equipment;
            var stashGrid = invCtrl?.Inventory?.Stash?.Grid;
            CompoundItem? eStash = null;
            invCtrl?.Inventory?.HideoutAreaStashes?.TryGetValue(EAreaType.EquipmentPresetsStand, out eStash);
            if (invCtrl == null || equip == null || stashGrid == null || eStash?.Slots == null || _session == null) return;

            var mSlots = eStash.Slots.Where(s => s != null).ToList();
            int maxM = Math.Max(1, Math.Min(mSlots.Count, Math.Max(1, area.Level)));
            int mIdx = Math.Clamp(_selectedMannequinIdx, 0, maxM - 1);
            var mannequin = mIdx < mSlots.Count ? mSlots[mIdx].ContainedItem as CompoundItem : null;
            if (mannequin?.Slots == null) return;

            var slotIds = new[]
            {
                nameof(EquipmentSlot.Headwear),
                nameof(EquipmentSlot.Earpiece),
                nameof(EquipmentSlot.FaceCover),
                nameof(EquipmentSlot.Eyewear),
                nameof(EquipmentSlot.ArmBand),
                nameof(EquipmentSlot.ArmorVest),
                nameof(EquipmentSlot.TacticalVest),
                nameof(EquipmentSlot.Backpack),
                nameof(EquipmentSlot.SecuredContainer),
                nameof(EquipmentSlot.FirstPrimaryWeapon),
                nameof(EquipmentSlot.SecondPrimaryWeapon),
                nameof(EquipmentSlot.Holster),
                nameof(EquipmentSlot.Scabbard)
            };

            int equipped = 0;
            async System.Threading.Tasks.Task<bool> MoveToStashIfOccupiedAsync(Slot? pSlot)
            {
                if (pSlot?.ContainedItem == null) return true;
                var free = stashGrid.FindFreeSpace(pSlot.ContainedItem);
                if (free == null) return false;
                var mv = ItemManipulator.Move(pSlot.ContainedItem, stashGrid.CreateItemAddress(free), invCtrl, true);
                if (mv.Failed) return false;
                await invCtrl.TryRunNetworkTransaction(mv, null);
                return true;
            }

            // 1. Move ALL equipped items on character (all slots + Pockets + SpecialSlots) to Stash first
            foreach (var sid in slotIds)
            {
                var pSlot = equip.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                if (pSlot != null && !pSlot.Locked && await MoveToStashIfOccupiedAsync(pSlot))
                    equipped++; // count stashed slots only if something was moved? Wait: track if any moved
            }
            equipped = 0;
            var pPockets = equip.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, nameof(EquipmentSlot.Pockets), StringComparison.OrdinalIgnoreCase))?.ContainedItem as CompoundItem;
            var mPockets = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, nameof(EquipmentSlot.Pockets), StringComparison.OrdinalIgnoreCase))?.ContainedItem as CompoundItem;
            if (pPockets != null)
            {
                if (pPockets.Slots != null)
                {
                    foreach (var pSp in pPockets.Slots)
                        if (pSp != null && !pSp.Locked) await MoveToStashIfOccupiedAsync(pSp);
                }
                if (pPockets.Grids != null)
                {
                    foreach (var pg in pPockets.Grids)
                    {
                        if (pg == null) continue;
                        foreach (var pIt in pg.Items.ToList())
                        {
                            if (pIt == null) continue;
                            var free = stashGrid.FindFreeSpace(pIt);
                            if (free == null) continue;
                            var mv = ItemManipulator.Move(pIt, stashGrid.CreateItemAddress(free), invCtrl, true);
                            if (mv.Succeeded) await invCtrl.TryRunNetworkTransaction(mv, null);
                        }
                    }
                }
            }

            // 2. Equip ALL items from mannequin onto character
            foreach (var sid in slotIds)
            {
                var pSlot = equip.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                var mSlot = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, sid, StringComparison.OrdinalIgnoreCase));
                if (pSlot == null || mSlot == null || pSlot.Locked || mSlot.Locked) continue;
                var mItem = mSlot.ContainedItem;
                if (mItem == null) continue;
                if (pSlot.ContainedItem == null && pSlot.CanAccept(mItem))
                {
                    var mv = ItemManipulator.Move(mItem, pSlot.CreateItemAddress(), invCtrl, true);
                    if (mv.Succeeded)
                    {
                        await invCtrl.TryRunNetworkTransaction(mv, null);
                        equipped++;
                    }
                }
            }

            if (pPockets != null && mPockets != null)
            {
                if (pPockets.Slots != null && mPockets.Slots != null)
                {
                    int spCount = Math.Min(pPockets.Slots.Length, mPockets.Slots.Length);
                    for (int si = 0; si < spCount; si++)
                    {
                        var pSp = pPockets.Slots[si];
                        var mSp = mPockets.Slots[si];
                        if (pSp == null || mSp?.ContainedItem == null) continue;
                        if (pSp.ContainedItem == null && pSp.CanAccept(mSp.ContainedItem))
                        {
                            var mv = ItemManipulator.Move(mSp.ContainedItem, pSp.CreateItemAddress(), invCtrl, true);
                            if (mv.Succeeded)
                            {
                                await invCtrl.TryRunNetworkTransaction(mv, null);
                                equipped++;
                            }
                        }
                    }
                }

                if (pPockets.Grids != null && mPockets.Grids != null)
                {
                    var mEntries = new List<(int GridIdx, Item It, LocationInGrid Loc)>();
                    for (int gi = 0; gi < mPockets.Grids.Length; gi++)
                        if (mPockets.Grids[gi] != null)
                            foreach (var kv in mPockets.Grids[gi].ItemCollection)
                                if (kv.Key != null && kv.Value != null) mEntries.Add((gi, kv.Key, kv.Value));

                    foreach (var me in mEntries)
                    {
                        var targetG = me.GridIdx < pPockets.Grids.Length ? pPockets.Grids[me.GridIdx] : pPockets.Grids.FirstOrDefault(g => g != null);
                        if (targetG == null) continue;
                        var mv = ItemManipulator.Move(me.It, targetG.CreateItemAddress(me.Loc), invCtrl, true);
                        if (mv.Failed)
                        {
                            var freeP = targetG.FindFreeSpace(me.It);
                            if (freeP != null) mv = ItemManipulator.Move(me.It, targetG.CreateItemAddress(freeP), invCtrl, true);
                        }
                        if (mv.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(mv, null);
                            equipped++;
                        }
                    }
                }
            }

            if (equipped > 0)
            {
                await _session.FlushOperationQueue();
                FastMenuUI.Sync3DHideoutAreaStashes();
                CustomDragState.OnRefreshRequested?.Invoke();
                RefreshZoneControlsPanel(area);
                RefreshCraftsGrid();
                FastMenuUI.ShowBottomRightToast(Loc.T($"Снаряжение манекена #{mIdx + 1} надето на персонажа!", $"Mannequin #{mIdx + 1} gear equipped on character!"));
            }
            else
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Манекен пуст или в схроне нет места для снятия экипировки", "Mannequin is empty or no space in stash to unequip"));
            }
        }

        private sealed class HideoutClickTakeHandler : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
        {
            public Action? OnClick;
            public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Left && !eventData.dragging)
                    OnClick?.Invoke();
            }
        }

        private void RenderNativeHideoutStash(EAreaType areaType, EFT.AreaInfo? area)
        {
            var invCtrl = CustomDragState.InvController;
            CompoundItem? areaStash = null;
            invCtrl?.Inventory?.HideoutAreaStashes?.TryGetValue(areaType, out areaStash);

            if (areaStash == null || invCtrl == null)
            {
                _craftsHeader.text = Loc.T($"{GetAreaNameRu(areaType)}: хранилище комнаты ещё не инициализировано (постройте Ур. 1)", $"{GetAreaNameRu(areaType)}: zone storage not initialized yet (build Lv. 1)");
                return;
            }

            var (cultStateVal, cultRemainSec, _) = areaType == EAreaType.CircleOfCultists ? GetCultistsProductionState() : (0, 0, "");
            bool isLocked = areaType == EAreaType.CircleOfCultists && cultStateVal == 1;
            if (areaType == EAreaType.CircleOfCultists)
            {
                _craftsHeader.text = cultStateVal switch
                {
                    1 => Loc.T($"{GetAreaNameRu(areaType)}: ритуал идёт ({TimeSpan.FromSeconds(cultRemainSec).ToString(cultRemainSec >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss")})", $"{GetAreaNameRu(areaType)}: ritual in progress ({TimeSpan.FromSeconds(cultRemainSec).ToString(cultRemainSec >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss")})"),
                    2 => Loc.T($"{GetAreaNameRu(areaType)}: дары сектантов готовы — заберите предметы из круга", $"{GetAreaNameRu(areaType)}: cultist offerings ready — collect items from circle"),
                    _ => Loc.T($"{GetAreaNameRu(areaType)}: положите предметы для жертвоприношения", $"{GetAreaNameRu(areaType)}: place items for sacrifice")
                };
            }
            else
            {
                _craftsHeader.text = Loc.T($"{GetAreaNameRu(areaType)}: перетаскивайте предметы из схрона и обратно", $"{GetAreaNameRu(areaType)}: drag items to and from stash");
            }

            float curY = -8f;
            float viewW = Math.Max(500f, ((RectTransform)_craftsContent.parent).rect.width - 16f);
            float maxContentW = viewW;
            float cs = CustomDragState.CurrentStashCellSize;

            void RenderStashBlock(CompoundItem targetStash, bool locked, string? sectionTitle)
            {
                if (!string.IsNullOrEmpty(sectionTitle))
                {
                    var hdrGo = FastMenuWidgets.CreateRect($"Hdr_{sectionTitle}", _craftsContent,
                        new Vector2(0f, 1f), new Vector2(0f, 1f), new Color(0f, 0f, 0f, 0f));
                    var hrt = hdrGo.GetComponent<RectTransform>();
                    hrt.pivot = new Vector2(0f, 1f);
                    hrt.anchoredPosition = new Vector2(8f, curY);
                    hrt.sizeDelta = new Vector2(viewW - 16f, 22f);
                    FastMenuWidgets.CreateText(hdrGo.transform, _font, sectionTitle!, 12f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                    curY -= 26f;
                }

                if (targetStash.Slots != null && targetStash.Slots.Length > 0)
                {
                    var validSlots = targetStash.Slots.Where(s => s != null).ToList();
                    int cols = Math.Max(1, Math.Min(4, Mathf.FloorToInt(viewW / 140f)));
                    float slotW = Math.Min(150f, (viewW - (cols - 1) * 8f) / cols);
                    float slotH = 92f;
                    for (int i = 0; i < validSlots.Count; i++)
                    {
                        var slot = validSlots[i];
                        int col = i % cols;
                        int row = i / cols;
                        float sx = 8f + col * (slotW + 8f);
                        float sy = curY - row * (slotH + 8f);

                        var box = FastMenuWidgets.CreatePanel($"HSlot_{slot.ID}", _craftsContent,
                            new Vector2(0f, 1f), new Vector2(0f, 1f),
                            FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                        var boxBorder = box.GetComponent<Image>();
                        if (boxBorder != null && slot.ContainedItem == null && !locked)
                            _areaSlotBorders.Add((slot, boxBorder));
                        var brt = box.GetComponent<RectTransform>();
                        brt.pivot = new Vector2(0f, 1f);
                        brt.anchoredPosition = new Vector2(sx, sy);
                        brt.sizeDelta = new Vector2(slotW, slotH);

                        string sLabel = FastMenuWidgets.GetSlotDisplayLabel(slot);
                        FastMenuWidgets.CreateText(box.transform, _font, sLabel, 12f,
                            new Vector2(0.04f, 0.76f), new Vector2(0.96f, 0.98f),
                            TextAlignmentOptions.Center, FastMenuWidgets.TextDim);

                        if (slot.ContainedItem != null)
                        {
                            var it = slot.ContainedItem;
                            var iconGo = FastMenuWidgets.CreateRect("Icon", box.transform,
                                new Vector2(0.08f, 0.16f), new Vector2(0.92f, 0.76f), Color.white);
                            var iimg = iconGo.GetComponent<Image>();
                            iimg.preserveAspect = true;
                            iimg.raycastTarget = false;
                            CustomDragState.BindItemIcon(iimg, it);

                            FastMenuWidgets.CreateText(box.transform, _font, it.LocalizedShortName(), 12f,
                                new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.22f),
                                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

                            if (!locked)
                            {
                                var hover = box.AddComponent<RagfairOfferHover>();
                                hover.Item = it;
                                hover.CanvasRoot = transform.root;
                                hover.Font = _font;

                                var drag = box.AddComponent<CustomDraggableItem>();
                                drag.Item = it;
                                drag.Rotation = ItemRotation.Horizontal;
                                drag.IconImage = iimg;
                                drag.CanvasRoot = transform.root;
                                drag.InvController = invCtrl;
                                drag.Font = _font;
                                var capIt = it;
                                box.AddComponent<HideoutClickTakeHandler>().OnClick = () =>
                                    TryQuickMoveHideoutItemToStash(invCtrl, capIt);
                            }
                        }
                        else
                        {
                            FastMenuWidgets.CreateText(box.transform, _font, Loc.Eft("Empty"), 12f,
                                new Vector2(0.04f, 0.16f), new Vector2(0.96f, 0.76f),
                                TextAlignmentOptions.Center, new Color(0.42f, 0.42f, 0.44f, 0.85f));
                        }

                        if (!locked)
                        {
                            var capturedSlot = slot;
                            box.AddComponent<CustomDropZone>().OnDropAction = _ =>
                            {
                                var dragged = CustomDragState.DraggedItem;
                                if (dragged == null || capturedSlot.ContainedItem != null || !capturedSlot.CanAccept(dragged)) return;
                                if (CustomDragState.TryMove(invCtrl, dragged, capturedSlot.CreateItemAddress()))
                                {
                                    RefreshZoneControlsPanel(area);
                                    RefreshCraftsGrid();
                                }
                            };
                        }
                    }
                    int slotRows = (validSlots.Count + cols - 1) / cols;
                    curY -= slotRows * (slotH + 8f) + 8f;
                }

                if (targetStash.Grids != null && targetStash.Grids.Length > 0)
                {
                    var packed = FastMenuWidgets.PackContainerGrids(targetStash, cs, viewW, 8f, out float packW, out float packH);
                    if (packW + 16f > maxContentW) maxContentW = packW + 16f;
                    foreach (var (grid, gx, gy, gw, gh) in packed)
                    {
                        var gGo = FastMenuWidgets.CreatePanel($"HGrid_{grid.ID}", _craftsContent,
                            new Vector2(0f, 1f), new Vector2(0f, 1f), Color.white, FastMenuWidgets.BorderOlive);
                        var grt = gGo.GetComponent<RectTransform>();
                        grt.pivot = new Vector2(0f, 1f);
                        grt.anchoredPosition = new Vector2(8f + gx, curY - gy);
                        grt.sizeDelta = new Vector2(gw, gh);
                        var gimg = gGo.GetComponent<Image>();
                        gimg.sprite = CustomDragState.GetGridCellSprite();
                        gimg.type = Image.Type.Tiled;
                        gimg.pixelsPerUnitMultiplier = 64f / cs;

                        var prevGo = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
                        prevGo.transform.SetParent(grt, false);
                        var prt = prevGo.GetComponent<RectTransform>();
                        prt.anchorMin = new Vector2(0f, 1f);
                        prt.anchorMax = new Vector2(0f, 1f);
                        prt.pivot = new Vector2(0f, 1f);
                        var pimg = prevGo.GetComponent<Image>();
                        pimg.raycastTarget = false;
                        prevGo.SetActive(false);
                        if (!locked) _areaGridPreviews.Add((grid, grt, prt, pimg));

                        if (!locked)
                        {
                            var capturedGrid = grid;
                            gGo.AddComponent<CustomDropZone>().OnDropAction = ped =>
                            {
                                var dragged = CustomDragState.DraggedItem;
                                if (dragged == null) return;
                                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(grt, ped.position, ped.pressEventCamera, out var lp))
                                    return;
                                if (area.AreaType == EAreaType.CircleOfCultists)
                                    FinishCultistRitualIfEmpty();
                                var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, cs, capturedGrid.GridWidth, capturedGrid.GridHeight, dragged, CustomDragState.DragRotation);
                                var addr = capturedGrid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                                if (CustomDragState.TryMove(invCtrl, dragged, addr))
                                {
                                    RefreshZoneControlsPanel(area);
                                    RefreshCraftsGrid();
                                }
                                else if (area.AreaType == EAreaType.CircleOfCultists)
                                {
                                    var sim = ItemManipulator.Move(dragged, addr, invCtrl, true);
                                    string errTxt = sim.Error != null ? sim.Error.ToString().Localized() : Loc.T("предмет не подходит", "item not suitable");
                                    FastMenuPlugin.Log.LogWarning($"[FastMenu] CircleOfCultists TryMove failed for {dragged.LocalizedShortName()}: {errTxt}");
                                    if (_craftsHeader != null)
                                        _craftsHeader.text = $"<color=#E05050>{Loc.T("Нельзя положить в круг:", "Cannot place in circle:")} {errTxt}</color>";
                                }
                            };
                        }

                        if (!locked)
                        {
                            foreach (var kv in grid.ItemCollection)
                            {
                                var it = kv.Key;
                                var loc = kv.Value;
                                if (it == null || loc == null) continue;
                                var sz = it.CalculateCellSize();
                                int cw = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
                                int ch = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;

                                var tile = FastMenuWidgets.CreatePanel($"HItem_{it.Id}", grt,
                                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                                    FastMenuWidgets.GetItemTileBackgroundColor(it), FastMenuWidgets.GetItemBorderColor(it));
                                var trt = tile.GetComponent<RectTransform>();
                                trt.pivot = new Vector2(0f, 1f);
                                trt.anchoredPosition = new Vector2(loc.x * cs, -loc.y * cs);
                                trt.sizeDelta = new Vector2(cw * cs, ch * cs);

                                var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                                    new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), Color.white);
                                FastMenuWidgets.ApplyIconRotation(iconGo.GetComponent<RectTransform>(), loc.r, cw, ch, cs);
                                var iimg = iconGo.GetComponent<Image>();
                                iimg.preserveAspect = true;
                                iimg.raycastTarget = false;
                                CustomDragState.BindItemIcon(iimg, it);

                                var badge = FastMenuWidgets.GetItemBottomRightBadge(invCtrl, it);
                                if (badge.HasValue)
                                {
                                    FastMenuWidgets.CreateText(tile.transform, _font, badge.Value.Text, 12f,
                                        new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.30f),
                                        TextAlignmentOptions.BottomRight, badge.Value.Color);
                                }

                                var hover = tile.AddComponent<RagfairOfferHover>();
                                hover.Item = it;
                                hover.CanvasRoot = transform.root;
                                hover.Font = _font;

                                var drag = tile.AddComponent<CustomDraggableItem>();
                                drag.Item = it;
                                drag.Rotation = loc.r;
                                drag.IconImage = iimg;
                                drag.CanvasRoot = transform.root;
                                drag.InvController = invCtrl;
                                drag.Font = _font;
                                var capIt = it;
                                tile.AddComponent<HideoutClickTakeHandler>().OnClick = () =>
                                    TryQuickMoveHideoutItemToStash(invCtrl, capIt);
                            }
                        }
                    }
                    curY -= packH + 12f;
                }
            }

            if (areaType == EAreaType.EquipmentPresetsStand)
            {
                var mSlots = areaStash.Slots?.Where(s => s != null).ToList() ?? new List<EFT.InventoryLogic.Slot>();
                int maxM = Math.Max(1, Math.Min(mSlots.Count, Math.Max(1, area?.Level ?? 1)));
                if (mSlots.Count > 0)
                {
                    _selectedMannequinIdx = Math.Clamp(_selectedMannequinIdx, 0, maxM - 1);
                    var mannequin = mSlots[_selectedMannequinIdx].ContainedItem as CompoundItem;
                    if (mannequin != null)
                    {
                        float manH = RenderMannequinEquipmentView(mannequin, invCtrl, viewW, cs);
                        curY -= manH;
                    }
                    else
                        RenderStashBlock(areaStash, false, Loc.Eft("Hideout/EquipmentPresetsStand/MannequinTab", $"МАНЕКЕН {_selectedMannequinIdx + 1}", $"MANNEQUIN {_selectedMannequinIdx + 1}").Replace("{0}", (_selectedMannequinIdx + 1).ToString()).Trim());
                }
                else
                {
                    RenderStashBlock(areaStash, false, GetAreaNameRu(EAreaType.EquipmentPresetsStand).ToUpperInvariant());
                }
            }
            else if (areaType == EAreaType.WeaponStand)
            {
                CompoundItem? secondaryStash = null;
                invCtrl.Inventory?.HideoutAreaStashes?.TryGetValue(EAreaType.WeaponStandSecondary, out secondaryStash);
                RenderStashBlock(areaStash, false, secondaryStash != null ? Loc.T("ПЕРЕДНЯЯ СТОРОНА", "FRONT SIDE") : null);
                if (secondaryStash != null)
                    RenderStashBlock(secondaryStash, false, Loc.T("ЗАДНЯЯ СТОРОНА", "BACK SIDE"));
            }
            else if (areaType == EAreaType.PlaceOfFame)
            {
                RenderStashBlock(areaStash, isLocked, Loc.T("ЖЕТОНЫ И ТРОФЕИ", "DOGTAGS & TROPHIES"));
            }
            else
            {
                RenderStashBlock(areaStash, isLocked, null);
            }

            _craftsContent.sizeDelta = new Vector2(maxContentW, Math.Max(220f, -curY + 20f));
            if (_craftsHScrollbar != null)
                _craftsHScrollbar.gameObject.SetActive(maxContentW > viewW + 2f);
        }

        private float RenderMannequinEquipmentView(CompoundItem mannequin, EFT.InventoryLogic.InventoryController invCtrl, float viewW, float cs)
        {
            const float cellSz = 50f;
            float leftH = 550f;
            var leftBg = FastMenuWidgets.CreatePanel("MannequinGearPanel", _craftsContent,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Color(0.03f, 0.035f, 0.04f, 0.96f), FastMenuWidgets.BorderOlive);
            var lrt = leftBg.GetComponent<RectTransform>();
            lrt.pivot = new Vector2(0f, 1f);
            lrt.anchoredPosition = new Vector2(8f, -8f);
            lrt.sizeDelta = new Vector2(346f, leftH);
            leftBg.GetComponent<Image>().raycastTarget = false;

            void SpawnManSlot(string title, string slotId, float x, float y, int cw, int ch)
            {
                float w = cw * cellSz;
                float h = ch * cellSz;
                var slot = mannequin.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, slotId, StringComparison.OrdinalIgnoreCase));

                var box = FastMenuWidgets.CreatePanel($"MSlot_{slotId}", leftBg.transform,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                var brt = box.GetComponent<RectTransform>();
                brt.pivot = new Vector2(0f, 1f);
                brt.anchoredPosition = new Vector2(x, y);
                brt.sizeDelta = new Vector2(w, h);

                var boxBorder = box.GetComponent<Image>();
                if (boxBorder != null && slot != null && slot.ContainedItem == null)
                    _areaSlotBorders.Add((slot, boxBorder));

                FastMenuWidgets.CreateText(box.transform, _font, title, 12f,
                    new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.98f),
                    TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);

                if (slot != null)
                {
                    box.AddComponent<CustomDropZone>().OnDropAction = _ =>
                    {
                        var dragged = CustomDragState.DraggedItem;
                        if (dragged == null || slot.ContainedItem != null || !slot.CanAccept(dragged)) return;
                        if (CustomDragState.TryMove(invCtrl, dragged, slot.CreateItemAddress()))
                            RefreshCraftsGrid();
                    };

                    if (slot.ContainedItem == null)
                    {
                        if (Enum.TryParse<EquipmentSlot>(slotId, out var emptyEqSlot))
                        {
                            var emptyBtn = box.AddComponent<Button>();
                            emptyBtn.transition = Selectable.Transition.None;
                            emptyBtn.onClick.AddListener(() =>
                            {
                                if (CustomDragState.DraggedItem != null || CustomDragState.DraggedTraderItem != null) return;
                                CustomMedicineWindow.OpenSlot(emptyEqSlot, slot, invCtrl, transform.root, _font, _session?.Profile, () => RefreshCraftsGrid());
                            });
                        }
                    }
                    else
                    {
                        var it = slot.ContainedItem;
                        var iconGo = FastMenuWidgets.CreateRect("Icon", box.transform,
                            new Vector2(0.06f, 0.14f), new Vector2(0.94f, 0.78f), Color.white);
                        var iimg = iconGo.GetComponent<Image>();
                        iimg.preserveAspect = true;
                        iimg.raycastTarget = false;
                        CustomDragState.BindItemIcon(iimg, it);
                        FastMenuWidgets.AttachArmorClassBadge(box.transform, it, _font, 12f);
                        FastMenuWidgets.AttachFirBadge(box.transform, it, _font);

                        var badge = FastMenuWidgets.GetItemBottomRightBadge(invCtrl, it);
                        if (badge.HasValue)
                        {
                            FastMenuWidgets.CreateText(box.transform, _font, badge.Value.Text, 12f,
                                new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.28f),
                                TextAlignmentOptions.BottomRight, badge.Value.Color);
                        }

                        var hover = box.AddComponent<RagfairOfferHover>();
                        hover.Item = it;
                        hover.CanvasRoot = transform.root;
                        hover.Font = _font;

                        var drag = box.AddComponent<CustomDraggableItem>();
                        drag.Item = it;
                        drag.Rotation = ItemRotation.Horizontal;
                        drag.IconImage = iimg;
                        drag.CanvasRoot = transform.root;
                        drag.InvController = invCtrl;
                        drag.Font = _font;
                        drag.IsCharacterView = true;

                        if (Enum.TryParse<EquipmentSlot>(slotId, out var occEqSlot))
                        {
                            var swapBtn = FastMenuWidgets.CreateButton(box.transform, _font, "↻", 12f,
                                new Color(0.16f, 0.17f, 0.19f, 0.92f), FastMenuWidgets.TextGold, () =>
                                {
                                    CustomMedicineWindow.OpenSlot(occEqSlot, slot, invCtrl, transform.root, _font, _session?.Profile, () => RefreshCraftsGrid());
                                });
                            var swrt = swapBtn.GetComponent<RectTransform>();
                            swrt.anchorMin = new Vector2(1f, 1f);
                            swrt.anchorMax = new Vector2(1f, 1f);
                            swrt.pivot = new Vector2(1f, 1f);
                            swrt.anchoredPosition = new Vector2(-2f, -2f);
                            swrt.sizeDelta = new Vector2(20f, 18f);
                        }
                    }
                }
            }

            // Same layout as CustomCharacterView, without HP bars and without Dogtag
            SpawnManSlot(Loc.Eft("EARPIECE", "УШИ", "EARPIECE"), nameof(EquipmentSlot.Earpiece), 8f, -8f, 2, 2);
            SpawnManSlot(Loc.Eft("HEADWEAR", "ГОЛОВА", "HEADWEAR"), nameof(EquipmentSlot.Headwear), 120f, -8f, 2, 2);
            SpawnManSlot(Loc.Eft("FACE COVER", "ЛИЦО", "FACE COVER"), nameof(EquipmentSlot.FaceCover), 232f, -8f, 2, 2);

            SpawnManSlot(Loc.Eft("ARMBAND", "ПОВЯЗКА", "ARMBAND"), nameof(EquipmentSlot.ArmBand), 8f, -116f, 1, 1);
            SpawnManSlot(Loc.Eft("BODY ARMOR", "БРОНЯ", "BODY ARMOR"), nameof(EquipmentSlot.ArmorVest), 120f, -116f, 2, 2);
            SpawnManSlot(Loc.Eft("EYEWEAR", "ГЛАЗА", "EYEWEAR"), nameof(EquipmentSlot.Eyewear), 232f, -116f, 2, 1);

            SpawnManSlot(Loc.Eft("ON SLING", "НА РЕМНЕ", "ON SLING"), nameof(EquipmentSlot.FirstPrimaryWeapon), 8f, -224f, 4, 2);
            SpawnManSlot(Loc.Eft("HOLSTER", "КОБУРА", "HOLSTER"), nameof(EquipmentSlot.Holster), 232f, -224f, 2, 2);

            SpawnManSlot(Loc.Eft("ON BACK", "НА СПИНЕ", "ON BACK"), nameof(EquipmentSlot.SecondPrimaryWeapon), 8f, -332f, 4, 2);
            SpawnManSlot(Loc.Eft("SCABBARD", "НОЖНЫ", "SCABBARD"), nameof(EquipmentSlot.Scabbard), 232f, -332f, 2, 2);

            SpawnManSlot(Loc.Eft("TACTICAL RIG", "РАЗГРУЗКА", "TACTICAL RIG"), nameof(EquipmentSlot.TacticalVest), 8f, -440f, 2, 2);
            SpawnManSlot(Loc.Eft("BACKPACK", "РЮКЗАК", "BACKPACK"), nameof(EquipmentSlot.Backpack), 120f, -440f, 2, 2);
            SpawnManSlot(Loc.Eft("POUCH", "ПОДСУМОК", "POUCH"), nameof(EquipmentSlot.SecuredContainer), 232f, -440f, 2, 2);

            // Right side (top to bottom): 1) Pockets, 2) Special Slots below Pockets, 3) TacticalVest, 4) Backpack, 5) SecuredContainer
            float rightX = 362f;
            float rightW = Math.Max(260f, viewW - rightX - 12f);
            float rightY = -8f;
            var mPocketsCi = mannequin.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, nameof(EquipmentSlot.Pockets), StringComparison.OrdinalIgnoreCase))?.ContainedItem as CompoundItem;
            if (mPocketsCi != null)
            {
                float pCs = Math.Min(cs, 44f);
                if (mPocketsCi.Grids != null && mPocketsCi.Grids.Length > 0)
                {
                    var pHdrGo = FastMenuWidgets.CreateRect("Hdr_Pockets", _craftsContent,
                        new Vector2(0f, 1f), new Vector2(0f, 1f), Color.clear);
                    var phrt = pHdrGo.GetComponent<RectTransform>();
                    phrt.pivot = new Vector2(0f, 1f);
                    phrt.anchoredPosition = new Vector2(rightX, rightY);
                    phrt.sizeDelta = new Vector2(rightW, 20f);
                    FastMenuWidgets.CreateText(pHdrGo.transform, _font, Loc.Eft("POCKETS", "КАРМАНЫ", "POCKETS"), 12f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                    rightY -= 24f;

                    float px = 0f;
                    float maxPgH = pCs;
                    foreach (var pg in mPocketsCi.Grids)
                    {
                        if (pg == null) continue;
                        float gw = pg.GridWidth * pCs;
                        float gh = pg.GridHeight * pCs;
                        maxPgH = Math.Max(maxPgH, gh);
                        var gGo = FastMenuWidgets.CreatePanel($"MPocketGrid_{pg.ID}", _craftsContent,
                            new Vector2(0f, 1f), new Vector2(0f, 1f), Color.white, FastMenuWidgets.BorderOlive);
                        var grt = gGo.GetComponent<RectTransform>();
                        grt.pivot = new Vector2(0f, 1f);
                        grt.anchoredPosition = new Vector2(rightX + px, rightY);
                        grt.sizeDelta = new Vector2(gw, gh);
                        var gimg = gGo.GetComponent<Image>();
                        gimg.sprite = CustomDragState.GetGridCellSprite();
                        gimg.type = Image.Type.Tiled;
                        gimg.pixelsPerUnitMultiplier = 64f / pCs;

                        var prevGo = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
                        prevGo.transform.SetParent(grt, false);
                        var prt = prevGo.GetComponent<RectTransform>();
                        prt.anchorMin = new Vector2(0f, 1f); prt.anchorMax = new Vector2(0f, 1f); prt.pivot = new Vector2(0f, 1f);
                        var pimg = prevGo.GetComponent<Image>();
                        pimg.raycastTarget = false;
                        prevGo.SetActive(false);
                        _areaGridPreviews.Add((pg, grt, prt, pimg));

                        var capPg = pg;
                        gGo.AddComponent<CustomDropZone>().OnDropAction = ped =>
                        {
                            var dragged = CustomDragState.DraggedItem;
                            if (dragged == null) return;
                            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(grt, ped.position, ped.pressEventCamera, out var lp))
                                return;
                            var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, pCs, capPg.GridWidth, capPg.GridHeight, dragged, CustomDragState.DragRotation);
                            var addr = capPg.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                            if (CustomDragState.TryMove(invCtrl, dragged, addr))
                                RefreshCraftsGrid();
                        };

                        foreach (var kv in pg.ItemCollection)
                        {
                            var it = kv.Key;
                            var loc = kv.Value;
                            if (it == null || loc == null) continue;
                            var sz = it.CalculateCellSize();
                            int cw = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
                            int ch = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;
                            var tile = FastMenuWidgets.CreatePanel($"MPItem_{it.Id}", grt,
                                new Vector2(0f, 1f), new Vector2(0f, 1f),
                                FastMenuWidgets.GetItemTileBackgroundColor(it), FastMenuWidgets.GetItemBorderColor(it));
                            var trt = tile.GetComponent<RectTransform>();
                            trt.pivot = new Vector2(0f, 1f);
                            trt.anchoredPosition = new Vector2(loc.x * pCs, -loc.y * pCs);
                            trt.sizeDelta = new Vector2(cw * pCs, ch * pCs);

                            var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                                new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), Color.white);
                            FastMenuWidgets.ApplyIconRotation(iconGo.GetComponent<RectTransform>(), loc.r, cw, ch, pCs);
                            var iimg = iconGo.GetComponent<Image>();
                            iimg.preserveAspect = true;
                            iimg.raycastTarget = false;
                            CustomDragState.BindItemIcon(iimg, it);

                            var hover = tile.AddComponent<RagfairOfferHover>();
                            hover.Item = it;
                            hover.CanvasRoot = transform.root;
                            hover.Font = _font;

                            var drag = tile.AddComponent<CustomDraggableItem>();
                            drag.Item = it;
                            drag.Rotation = loc.r;
                            drag.IconImage = iimg;
                            drag.CanvasRoot = transform.root;
                            drag.InvController = invCtrl;
                            drag.Font = _font;
                            drag.IsCharacterView = true;
                            var capIt = it;
                            tile.AddComponent<HideoutClickTakeHandler>().OnClick = () =>
                                TryQuickMoveHideoutItemToStash(invCtrl, capIt);
                        }
                        px += gw + 6f;
                    }
                    rightY -= maxPgH + 10f;
                }

                if (mPocketsCi.Slots != null && mPocketsCi.Slots.Length > 0)
                {
                    var sHdrGo = FastMenuWidgets.CreateRect("Hdr_SpecialSlots", _craftsContent,
                        new Vector2(0f, 1f), new Vector2(0f, 1f), Color.clear);
                    var shrt = sHdrGo.GetComponent<RectTransform>();
                    shrt.pivot = new Vector2(0f, 1f);
                    shrt.anchoredPosition = new Vector2(rightX, rightY);
                    shrt.sizeDelta = new Vector2(rightW, 20f);
                    FastMenuWidgets.CreateText(sHdrGo.transform, _font, Loc.Eft("SPECIAL SLOTS", "СПЕЦСЛОТЫ", "SPECIAL SLOTS"), 12f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                    rightY -= 24f;

                    float sx = 0f;
                    foreach (var spSlot in mPocketsCi.Slots.Take(3))
                    {
                        if (spSlot == null) continue;
                        var sGo = FastMenuWidgets.CreatePanel($"MSpec_{spSlot.ID}", _craftsContent,
                            new Vector2(0f, 1f), new Vector2(0f, 1f), FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                        var srt = sGo.GetComponent<RectTransform>();
                        srt.pivot = new Vector2(0f, 1f);
                        srt.anchoredPosition = new Vector2(rightX + sx, rightY);
                        srt.sizeDelta = new Vector2(pCs, pCs);

                        var sBorder = sGo.GetComponent<Image>();
                        if (sBorder != null && spSlot.ContainedItem == null)
                            _areaSlotBorders.Add((spSlot, sBorder));

                        var capSp = spSlot;
                        sGo.AddComponent<CustomDropZone>().OnDropAction = _ =>
                        {
                            var dragged = CustomDragState.DraggedItem;
                            if (dragged == null || capSp.ContainedItem != null || !capSp.CanAccept(dragged)) return;
                            if (CustomDragState.TryMove(invCtrl, dragged, capSp.CreateItemAddress()))
                                RefreshCraftsGrid();
                        };

                        if (spSlot.ContainedItem != null)
                        {
                            var sit = spSlot.ContainedItem;
                            var iconGo = FastMenuWidgets.CreateRect("Icon", sGo.transform,
                                new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.94f), Color.white);
                            var iimg = iconGo.GetComponent<Image>();
                            iimg.preserveAspect = true;
                            iimg.raycastTarget = false;
                            CustomDragState.BindItemIcon(iimg, sit);

                            var hover = sGo.AddComponent<RagfairOfferHover>();
                            hover.Item = sit;
                            hover.CanvasRoot = transform.root;
                            hover.Font = _font;

                            var drag = sGo.AddComponent<CustomDraggableItem>();
                            drag.Item = sit;
                            drag.Rotation = ItemRotation.Horizontal;
                            drag.IconImage = iimg;
                            drag.CanvasRoot = transform.root;
                            drag.InvController = invCtrl;
                            drag.Font = _font;
                            drag.IsCharacterView = true;
                            var capSit = sit;
                            sGo.AddComponent<HideoutClickTakeHandler>().OnClick = () =>
                                TryQuickMoveHideoutItemToStash(invCtrl, capSit);
                        }
                        sx += pCs + 6f;
                    }
                    rightY -= pCs + 12f;
                }
            }

            foreach (var cSlotId in new[] { nameof(EquipmentSlot.TacticalVest), nameof(EquipmentSlot.Backpack), nameof(EquipmentSlot.SecuredContainer) })
            {
                var cSlot = mannequin.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, cSlotId, StringComparison.OrdinalIgnoreCase));
                if (cSlot?.ContainedItem is CompoundItem ci && ci.Grids != null && ci.Grids.Length > 0)
                {
                    var hdrGo = FastMenuWidgets.CreateRect($"Hdr_{cSlotId}", _craftsContent,
                        new Vector2(0f, 1f), new Vector2(0f, 1f), Color.clear);
                    var hrt = hdrGo.GetComponent<RectTransform>();
                    hrt.pivot = new Vector2(0f, 1f);
                    hrt.anchoredPosition = new Vector2(rightX, rightY);
                    hrt.sizeDelta = new Vector2(rightW, 20f);
                    FastMenuWidgets.CreateText(hdrGo.transform, _font, ci.LocalizedName(), 12f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                    rightY -= 24f;

                    var packed = FastMenuWidgets.PackContainerGrids(ci, cs, rightW, 6f, out _, out float packH);
                    foreach (var (grid, gx, gy, gw, gh) in packed)
                    {
                        var gGo = FastMenuWidgets.CreatePanel($"MGrid_{grid.ID}", _craftsContent,
                            new Vector2(0f, 1f), new Vector2(0f, 1f), Color.white, FastMenuWidgets.BorderOlive);
                        var grt = gGo.GetComponent<RectTransform>();
                        grt.pivot = new Vector2(0f, 1f);
                        grt.anchoredPosition = new Vector2(rightX + gx, rightY - gy);
                        grt.sizeDelta = new Vector2(gw, gh);
                        var gimg = gGo.GetComponent<Image>();
                        gimg.sprite = CustomDragState.GetGridCellSprite();
                        gimg.type = Image.Type.Tiled;
                        gimg.pixelsPerUnitMultiplier = 64f / cs;

                        var prevGo = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
                        prevGo.transform.SetParent(grt, false);
                        var prt = prevGo.GetComponent<RectTransform>();
                        prt.anchorMin = new Vector2(0f, 1f); prt.anchorMax = new Vector2(0f, 1f); prt.pivot = new Vector2(0f, 1f);
                        var pimg = prevGo.GetComponent<Image>();
                        pimg.raycastTarget = false;
                        prevGo.SetActive(false);
                        _areaGridPreviews.Add((grid, grt, prt, pimg));

                        var capturedGrid = grid;
                        gGo.AddComponent<CustomDropZone>().OnDropAction = ped =>
                        {
                            var dragged = CustomDragState.DraggedItem;
                            if (dragged == null) return;
                            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(grt, ped.position, ped.pressEventCamera, out var lp))
                                return;
                            var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, cs, capturedGrid.GridWidth, capturedGrid.GridHeight, dragged, CustomDragState.DragRotation);
                            var addr = capturedGrid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                            if (CustomDragState.TryMove(invCtrl, dragged, addr))
                                RefreshCraftsGrid();
                        };

                        foreach (var kv in grid.ItemCollection)
                        {
                            var it = kv.Key;
                            var loc = kv.Value;
                            if (it == null || loc == null) continue;
                            var sz = it.CalculateCellSize();
                            int cw = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
                            int ch = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;

                            var tile = FastMenuWidgets.CreatePanel($"MItem_{it.Id}", grt,
                                new Vector2(0f, 1f), new Vector2(0f, 1f),
                                FastMenuWidgets.GetItemTileBackgroundColor(it), FastMenuWidgets.GetItemBorderColor(it));
                            var trt = tile.GetComponent<RectTransform>();
                            trt.pivot = new Vector2(0f, 1f);
                            trt.anchoredPosition = new Vector2(loc.x * cs, -loc.y * cs);
                            trt.sizeDelta = new Vector2(cw * cs, ch * cs);

                            var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                                new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), Color.white);
                            FastMenuWidgets.ApplyIconRotation(iconGo.GetComponent<RectTransform>(), loc.r, cw, ch, cs);
                            var iimg = iconGo.GetComponent<Image>();
                            iimg.preserveAspect = true;
                            iimg.raycastTarget = false;
                            CustomDragState.BindItemIcon(iimg, it);

                            var hover = tile.AddComponent<RagfairOfferHover>();
                            hover.Item = it;
                            hover.CanvasRoot = transform.root;
                            hover.Font = _font;

                            var drag = tile.AddComponent<CustomDraggableItem>();
                            drag.Item = it;
                            drag.Rotation = loc.r;
                            drag.IconImage = iimg;
                            drag.CanvasRoot = transform.root;
                            drag.InvController = invCtrl;
                            drag.Font = _font;
                            drag.IsCharacterView = true;
                            var capMIt = it;
                            tile.AddComponent<HideoutClickTakeHandler>().OnClick = () =>
                                TryQuickMoveHideoutItemToStash(invCtrl, capMIt);
                        }
                    }
                    rightY -= packH + 12f;
                }
            }

            return Math.Max(leftH + 16f, -rightY + 16f);
        }

        private readonly List<Item> _pendingScavCaseRewards = new();
        private bool _fetchingScavRewards;
        private string _scavRevealFailedKey = "";

        private async System.Threading.Tasks.Task RevealScavCaseRewardsAsync(string scKey)
        {
            if (_session == null || string.IsNullOrEmpty(scKey) || scKey == "revealed" || _fetchingScavRewards) return;
            var invCtrl = CustomDragState.InvController;
            var stashGrid = invCtrl?.Inventory?.Stash?.Grid ?? _session.Profile?.Inventory?.Stash?.Grid;
            if (stashGrid == null) return;

            _fetchingScavRewards = true;
            try
            {
                await CustomDragState.WaitPendingTransactionsAsync();
                await _session.FlushOperationQueue();
                var beforeIds = new HashSet<string>(stashGrid.Items.Where(x => x != null).Select(x => x.Id));

                var res = await _session.TakeHideoutProduction(scKey);
                if (res.Failed)
                {
                    _scavRevealFailedKey = scKey;
                    if (_craftsHeader != null)
                        _craftsHeader.text = Loc.T($"Ящик диких: освободите место в схроне ({res.Error})", $"Scav Case: free up space in stash ({res.Error})");
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] RevealScavCaseRewardsAsync({scKey}) failed: {res.Error}");
                    return;
                }

                await System.Threading.Tasks.Task.Delay(120);
                await _session.FlushOperationQueue();

                var added = stashGrid.Items.Where(x => x != null && !beforeIds.Contains(x.Id)).ToList();
                foreach (var addedItem in added)
                {
                    addedItem.SpawnedInSession = true;
                    foreach (var sub in addedItem.GetAllItems())
                    {
                        if (sub != null) sub.SpawnedInSession = true;
                    }
                }

                _pendingScavCaseRewards.Clear();
                _pendingScavCaseRewards.AddRange(added);
                _scavRevealFailedKey = "";
                _activeCrafts.Remove(scKey);
                SaveActiveCrafts();
                _session.Profile?.Hideout?.Production?.Remove(scKey);
                SaveScavCaseState("", 0);
                CustomDragState.OnRefreshRequested?.Invoke();
            }
            catch (Exception ex)
            {
                _scavRevealFailedKey = scKey;
                FastMenuPlugin.Log.LogError($"[FastMenu] RevealScavCaseRewardsAsync error: {ex}");
            }
            finally
            {
                _fetchingScavRewards = false;
                if (this != null && gameObject != null)
                {
                    Refresh();
                    if (_selectedAreaType == (int)EAreaType.ScavCase)
                        RefreshCraftsGrid();
                }
            }
        }

        private void AcknowledgeScavCaseRewards(Item? singleItem = null)
        {
            if (singleItem != null)
                _pendingScavCaseRewards.Remove(singleItem);
            else
                _pendingScavCaseRewards.Clear();

            CustomDragState.OnRefreshRequested?.Invoke();
            if (_pendingScavCaseRewards.Count == 0)
            {
                SaveScavCaseState("", 0);
                FastMenuUI.ShowBottomRightToast(Loc.T("Награда Ящика диких перенесена в схрон!", "Scav Case reward moved to stash!"));
            }
            Refresh();
            RefreshCraftsGrid();
        }

        private bool RenderScavCaseRewardsIfReady()
        {
            var (scState, _, scKey) = GetScavCaseProductionState();
            if (scState != 2 || string.IsNullOrEmpty(scKey)) return false;

            PrunePendingScavCaseRewards();
            if (_pendingScavCaseRewards.Count == 0 && scKey != "revealed")
            {
                EFT.Hideout.ProductionData? prod = null;
                _session?.Profile?.Hideout?.Production?.TryGetValue(scKey, out prod);
                var products = prod?.Products;
                if (products != null && products.Length > 0)
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    if (factory != null)
                    {
                        var prodIds = new HashSet<string>(products.Where(f => f != null).Select(f => f._id.ToString()));
                        foreach (var fi in products)
                        {
                            if (fi == null) continue;
                            if (fi.parentId.HasValue && prodIds.Contains(fi.parentId.Value.ToString())) continue;
                            var created = factory.CreateItem(fi._id, fi._tpl, fi.upd);
                            if (created != null) _pendingScavCaseRewards.Add(created);
                        }
                    }
                }

                if (_pendingScavCaseRewards.Count == 0)
                {
                    if (!_fetchingScavRewards && _scavRevealFailedKey != scKey)
                    {
                        _ = RevealScavCaseRewardsAsync(scKey);
                    }
                    string scTitle = Loc.Eft("ScavCase");
                    _craftsHeader.text = scTitle;
                    _craftsContent.sizeDelta = new Vector2(500f, 180f);
                    var retryBtn = FastMenuWidgets.CreateButton(_craftsContent, _font,
                        Loc.Eft("Get items").Trim().ToUpperInvariant(), 14f,
                        FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, () =>
                        {
                            if (_fetchingScavRewards) return;
                            _scavRevealFailedKey = "";
                            _ = RevealScavCaseRewardsAsync(scKey);
                        });
                    retryBtn.interactable = !_fetchingScavRewards;
                    var cbrt = retryBtn.GetComponent<RectTransform>();
                    cbrt.anchorMin = new Vector2(0f, 1f);
                    cbrt.anchorMax = new Vector2(0f, 1f);
                    cbrt.pivot = new Vector2(0f, 1f);
                    cbrt.anchoredPosition = new Vector2(12f, -12f);
                    cbrt.sizeDelta = new Vector2(360f, 48f);
                    return true;
                }
            }

            var rewardItems = _pendingScavCaseRewards.ToList();
            if (rewardItems.Count == 0) return false;

            _craftsHeader.text = $"{Loc.Eft("ScavCase")} ({rewardItems.Count})";
            FastMenuWidgets.ComputeFullWidthGridMetrics(_craftsContent, CustomDragState.CurrentStashCellSize, 8, out int cols, out float cell, out float viewW);
            var packed = FastMenuWidgets.PackItemsTight(rewardItems, x => x, cols, out int totalRows);
            float itemsH = Math.Max(1, totalRows) * cell;
            _craftsContent.sizeDelta = new Vector2(viewW, itemsH + 20f);

            foreach (var p in packed)
            {
                var capItem = p.Entry;
                var tile = FastMenuWidgets.SpawnStashStyleTile(_craftsContent, capItem, p.X, p.Y, p.W, p.H, cell, _font,
                    Loc.Eft("Get items").Trim().ToUpperInvariant(), FastMenuWidgets.TextGreen, () =>
                    {
                        if (scKey != "revealed")
                        {
                            _pendingScavCaseRewards.Clear();
                            _ = CollectCraftAsync(scKey, capItem, -1, -1, ItemRotation.Horizontal);
                        }
                        else
                        {
                            AcknowledgeScavCaseRewards(capItem);
                        }
                    });
                var trt = tile.GetComponent<RectTransform>();
                trt.anchoredPosition += new Vector2(8f, -8f);

                if (scKey == "revealed" && CustomDragState.InvController != null)
                {
                    var tileImg = tile.GetComponentsInChildren<Image>(true).FirstOrDefault(im => im.gameObject.name == "Icon")
                               ?? tile.GetComponentsInChildren<Image>(true).FirstOrDefault(im => im.gameObject != tile);
                    var drag = tile.AddComponent<CustomDraggableItem>();
                    drag.Item = capItem;
                    drag.Rotation = ItemRotation.Horizontal;
                    drag.IconImage = tileImg;
                    drag.CanvasRoot = transform.root;
                    drag.InvController = CustomDragState.InvController;
                    drag.Font = _font;
                    drag.IsCharacterView = true;
                }

                var hover = tile.AddComponent<RagfairOfferHover>();
                hover.Item = capItem;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
            }

            return true;
        }

        private bool RefreshZoneControlsPanel(EFT.AreaInfo? area)
        {
            if (_zoneControlsPanel == null || area == null || _session == null) return false;
            for (int i = _zoneControlsPanel.transform.childCount - 1; i >= 0; i--)
                Destroy(_zoneControlsPanel.transform.GetChild(i).gameObject);

            var t = area.AreaType;
            bool isBonusOnlyZone = t == EAreaType.Library || t == EAreaType.RestSpace || t == EAreaType.Heating ||
                                   t == EAreaType.Security || t == EAreaType.Vents || t == EAreaType.Illumination ||
                                   t == EAreaType.SolarPower || t == EAreaType.EmergencyWall || t == EAreaType.ChristmasIllumination ||
                                   (t == EAreaType.WaterCollector && area.Level < 3);
            bool isSlotZone = t == EAreaType.Generator || t == EAreaType.BitcoinFarm || t == EAreaType.AirFilteringUnit ||
                              (t == EAreaType.WaterCollector && area.Level >= 3) || t == EAreaType.PlaceOfFame || t == EAreaType.WeaponStand ||
                              t == EAreaType.WeaponStandSecondary || t == EAreaType.CircleOfCultists ||
                              t == EAreaType.EquipmentPresetsStand;
            if (!isSlotZone && !isBonusOnlyZone && t != EAreaType.ScavCase && t != EAreaType.Gym && t != EAreaType.ShootingRange)
                return false;

            if (isBonusOnlyZone)
            {
                bool isRestWithSlot = t == EAreaType.RestSpace && area.Level >= 3;
                bool isIllum = t == EAreaType.Illumination;
                string bonusSummary = BuildAreaBonusSummary(t, area.Level);
                if (!isRestWithSlot && !isIllum && string.IsNullOrEmpty(bonusSummary))
                    return false;
                FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font,
                    Loc.T($"{GetAreaNameRu(t).ToUpper()} (УР. {area.Level}) — БОНУСЫ КОМНАТЫ", $"{GetAreaNameRu(t).ToUpper()} (LV. {area.Level}) — ZONE BONUSES"), 11.5f,
                    new Vector2(0.02f, (isRestWithSlot || isIllum) ? 0.72f : 0.68f),
                    new Vector2(isIllum ? 0.44f : 0.98f, 0.96f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                if (isIllum)
                {
                    BuildIlluminationLightButtons(area);
                }
                FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, bonusSummary, 12f,
                    new Vector2(0.02f, isRestWithSlot ? 0.48f : 0.08f), new Vector2(0.98f, (isRestWithSlot || isIllum) ? 0.66f : 0.64f),
                    TextAlignmentOptions.TopLeft, FastMenuWidgets.TextGreen);
                if (isRestWithSlot)
                {
                    FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, Loc.T("СЛОТ ИГРОВОГО ДИСКА", "GAME DISC SLOT"), 12f,
                        new Vector2(0.02f, 0.40f), new Vector2(0.45f, 0.50f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                    BuildAreaSlotsRow(area, 0.04f, 0.40f, 0.02f, 0.14f);
                }
                return true;
            }

            _genFuelText = null;
            _genActiveSlotFuelText = null;
            if (t == EAreaType.Generator)
            {
                bool active = area.Active;
                var toggleBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font,
                    active ? Loc.T("ВЫКЛЮЧИТЬ ГЕНЕРАТОР", "TURN OFF GENERATOR") : Loc.T("ВКЛЮЧИТЬ ГЕНЕРАТОР", "TURN ON GENERATOR"), 11.5f,
                    active ? FastMenuWidgets.BtnDanger : FastMenuWidgets.BtnActive,
                    active ? Color.white : FastMenuWidgets.TextGold, async () =>
                    {
                        bool next = !area.Active;
                        if (next)
                        {
                            GetGeneratorPowerStatus(out bool canPowerFuel, out _);
                            if (!canPowerFuel)
                            {
                                if (_craftsHeader != null) _craftsHeader.text = Loc.T("Нет топлива: вставьте канистру в Генератор!", "No fuel: place a fuel can in the Generator!");
                                return;
                            }
                        }
                        _session.ToggleArea(EAreaType.Generator, next);
                        area.Active = next;
                        await _session.FlushOperationQueue();
                        if (area.AreaType == EAreaType.WaterCollector)
                            SyncWaterCollectorCraftState();
                        RefreshZoneControlsPanel(area);
                        Refresh();
                    });
                var tbrt = toggleBtn.GetComponent<RectTransform>();
                tbrt.anchorMin = new Vector2(0.02f, 0.70f);
                tbrt.anchorMax = new Vector2(0.42f, 0.94f);
                tbrt.offsetMin = Vector2.zero;
                tbrt.offsetMax = Vector2.zero;

                _genFuelText = FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, "", 12f,
                    new Vector2(0.44f, 0.70f), new Vector2(0.98f, 0.94f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

                BuildAreaSlotsRow(area, 0.06f, 0.65f);
                UpdateGeneratorFuelLabels(area);
                return true;
            }

            if (isSlotZone)
            {
                if (t == EAreaType.BitcoinFarm)
                {
                    RenderBitcoinFarmSlotsPanel(area);
                    return true;
                }
                _airFilterHeaderText = null;
                string hdr = t switch
                {
                    EAreaType.AirFilteringUnit => FormatAirFilterHeaderText(area),
                    EAreaType.WaterCollector => Loc.T("СЛОТЫ ФИЛЬТРОВ ДЛЯ ВОДЫ", "WATER FILTER SLOTS"),
                    EAreaType.PlaceOfFame => Loc.T("УГОЛОК БОЕВОЙ СЛАВЫ (ЖЕТОНЫ / ТРОФЕИ)", "HALL OF FAME (DOGTAGS / TROPHIES)"),
                    EAreaType.WeaponStand => Loc.Eft("WEAPONSTAND"),
                    EAreaType.CircleOfCultists => Loc.T("СЕКТАНТСКИЙ КРУГ (ЖЕРТВОПРИНОШЕНИЕ)", "CULTIST CIRCLE (SACRIFICE)"),
                    EAreaType.EquipmentPresetsStand => Loc.T($"СТАНЦИЯ СНАРЯЖЕНИЯ (УР. {area.Level}) — МАНЕКЕНЫ", $"GEAR RACK (LV. {area.Level}) — MANNEQUINS"),
                    _ => Loc.T("СЛОТЫ ЗОНЫ", "ZONE SLOTS")
                };
                var hdrTmp = FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, hdr, 12f,
                    new Vector2(0.02f, 0.72f), new Vector2(t == EAreaType.CircleOfCultists ? 0.56f : 0.98f, 0.94f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                if (t == EAreaType.AirFilteringUnit) _airFilterHeaderText = hdrTmp;

                if (t == EAreaType.PlaceOfFame || t == EAreaType.WeaponStand ||
                    t == EAreaType.WeaponStandSecondary || t == EAreaType.CircleOfCultists ||
                    t == EAreaType.EquipmentPresetsStand)
                {
                    if (t == EAreaType.PlaceOfFame)
                    {
                        CompoundItem? fameStash = null;
                        CustomDragState.InvController?.Inventory?.HideoutAreaStashes?.TryGetValue(EAreaType.PlaceOfFame, out fameStash);
                        double expBonus = CalculatePlaceOfFameBonus(fameStash, out int validDogtags);
                        string fameText = validDogtags > 0 && expBonus > 0
                            ? Loc.T($"<color=#7CC850>Ускорение прокачки группы умений «Боевые»: +{expBonus:0.#}%</color>  (жетонов против. фракции: {validDogtags})", $"<color=#7CC850>Combat skills leveling bonus: +{expBonus:0.#}%</color>  (enemy dogtags: {validDogtags})")
                            : Loc.T("Перетаскивайте жетоны и трофеи из схрона (забрать можно ЛКМ или перетаскиванием)", "Drag dogtags and trophies from stash (LMB or drag to take back)");
                        FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, fameText, 12f,
                            new Vector2(0.02f, 0.10f), new Vector2(0.98f, 0.60f),
                            TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                        return true;
                    }
                    if (t == EAreaType.EquipmentPresetsStand)
                    {
                        int mannequinCount = Math.Clamp(area.Level, 1, 3);
                        _selectedMannequinIdx = Math.Clamp(_selectedMannequinIdx, 0, mannequinCount - 1);
                        for (int mi = 0; mi < mannequinCount; mi++)
                        {
                            int capMi = mi;
                            bool selM = mi == _selectedMannequinIdx;
                            string mLabel = Loc.Eft("Hideout/EquipmentPresetsStand/MannequinTab", $"МАНЕКЕН {mi + 1}", $"MANNEQUIN {mi + 1}")
                                .Replace("{0}", (mi + 1).ToString()).Trim().ToUpperInvariant();
                            var mBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, mLabel, 12f,
                                selM ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                                selM ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                                {
                                    _selectedMannequinIdx = capMi;
                                    RefreshZoneControlsPanel(area);
                                    RefreshCraftsGrid();
                                });
                            var mrt = mBtn.GetComponent<RectTransform>();
                            mrt.anchorMin = new Vector2(0.02f + mi * 0.16f, 0.14f);
                            mrt.anchorMax = new Vector2(0.17f + mi * 0.16f, 0.64f);
                            mrt.offsetMin = Vector2.zero;
                            mrt.offsetMax = Vector2.zero;
                        }
                        var swapKitBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, Loc.Eft("Exchange").Trim().ToUpperInvariant(), 12f,
                            FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => SwapActiveMannequinWithCharacterAsync(area));
                        var skrt = swapKitBtn.GetComponent<RectTransform>();
                        skrt.anchorMin = new Vector2(0.54f, 0.14f);
                        skrt.anchorMax = new Vector2(0.75f, 0.64f);
                        skrt.offsetMin = Vector2.zero;
                        skrt.offsetMax = Vector2.zero;

                        var equipKitBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, Loc.Eft("WEAR").Trim().ToUpperInvariant(), 12f,
                            FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGreen, () => EquipActiveMannequinOntoCharacterAsync(area));
                        var ekrt = equipKitBtn.GetComponent<RectTransform>();
                        ekrt.anchorMin = new Vector2(0.77f, 0.14f);
                        ekrt.anchorMax = new Vector2(0.98f, 0.64f);
                        ekrt.offsetMin = Vector2.zero;
                        ekrt.offsetMax = Vector2.zero;
                        return true;
                    }
                    if (t == EAreaType.CircleOfCultists)
                    {
                        var (cState, cSec, cKey) = GetCultistsProductionState();
                        _activeCultistProdKey = cKey;
                        _cultistBtnLabel = null;
                        CompoundItem? cultStashInfo = null;
                        CustomDragState.InvController?.Inventory?.HideoutAreaStashes?.TryGetValue(EAreaType.CircleOfCultists, out cultStashInfo);
                        int curCircleCount = cultStashInfo?.Grids?.Where(g => g != null).Sum(g => g.Items.Count()) ?? 0;
                        int maxCircleCount = cultStashInfo?.Grids?.FirstOrDefault(g => g != null)?.MaxItemsCount ?? 5;

                        if (cState == 2 && curCircleCount == 0 && _cultistSyncedKey != cKey)
                            SyncCultistCircleRewardsIfEmptyAsync(cKey);

                        {
                            string sacText = Loc.Eft("HideoutInteractions/Sacrifice").Trim().ToUpperInvariant();
                            string btnLbl = cState == 1
                                ? $"{Loc.Eft("Ritual")}: {TimeSpan.FromSeconds(cSec):hh\\:mm\\:ss}"
                                : sacText;
                            var sacBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, btnLbl, 12f,
                                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                                {
                                    if (cState == 1) return;
                                    await CustomDragState.WaitPendingTransactionsAsync();
                                    await _session.FlushOperationQueue();
                                    bool hasItems = CustomDragState.InvController?.Inventory?.HideoutAreaStashes != null
                                                     && CustomDragState.InvController.Inventory.HideoutAreaStashes.TryGetValue(EAreaType.CircleOfCultists, out var circleStash)
                                                     && circleStash?.Grids != null
                                                     && circleStash.Grids.Any(g => g != null && g.Items.Any());
                                    if (!hasItems)
                                    {
                                        _craftsHeader.text = Loc.T("Положите предметы (до 5 шт.) в круг сектантов!", "Place items (up to 5) in the Cultist Circle!");
                                        return;
                                    }
                                    var res = await _session.StartCultistsProduction();
                                    if (res.Failed && res.Error != null &&
                                        res.Error.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        await System.Threading.Tasks.Task.Delay(350);
                                        res = await _session.StartCultistsProduction();
                                    }
                                    if (res.Succeed)
                                    {
                                        await _session.FlushOperationQueue();
                                        var cultScheme = _recipes?.CultistsSchemes?.FirstOrDefault(cs => cs != null && !string.IsNullOrEmpty(cs._id));
                                        string cSchemeId = cultScheme?._id ?? "66828b267d39754d7c129e3a";
                                        int nowS = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                                        int cultDur = cultScheme != null && cultScheme.productionTime > 0
                                            ? (int)cultScheme.productionTime
                                            : 6 * 3600;
                                        var prods = _session.Profile?.Hideout?.Production;
                                        if (prods != null)
                                        {
                                            if (prods.TryGetValue(cSchemeId, out var existingCultPd) && existingCultPd != null && existingCultPd.ProductionTime > 0)
                                                cultDur = existingCultPd.ProductionTime;
                                            prods[cSchemeId] = new EFT.Hideout.ProductionData
                                            {
                                                RecipeId = cSchemeId,
                                                StartTimestamp = nowS,
                                                ProductionTime = cultDur,
                                                Progress = 0f,
                                                InProgress = true
                                            };
                                        }
                                        _cultistSyncedKey = "";
                                        SaveCultistState(cSchemeId, nowS + cultDur);
                                        FastMenuUI.Sync3DHideoutAreaStashes();
                                        _craftsHeader.text = Loc.T("Жертвоприношение начато!", "Sacrifice started!");
                                        FastMenuUI.ShowBottomRightToast(Loc.T("Жертвоприношение начато!", "Sacrifice started!"));
                                        SyncCultistCircleRewardsIfEmptyAsync(cSchemeId);
                                    }
                                    else
                                    {
                                        _craftsHeader.text = $"{Loc.T("Ошибка:", "Error:")} {res.Error}";
                                    }
                                    Refresh();
                                    RefreshCraftsGrid();
                                });
                            sacBtn.interactable = cState != 1 && curCircleCount > 0;
                            if (cState == 1)
                                _cultistBtnLabel = sacBtn.GetComponentInChildren<TextMeshProUGUI>();
                            var srt = sacBtn.GetComponent<RectTransform>();
                            srt.anchorMin = new Vector2(0.75f, 0.16f);
                            srt.anchorMax = new Vector2(0.98f, 0.84f);
                            srt.offsetMin = Vector2.zero;
                            srt.offsetMax = Vector2.zero;
                        }

                        if ((area.Slots?.Length ?? 0) > 0)
                            BuildAreaSlotsRow(area, 0.12f, 0.64f, 0.02f, 0.11f);

                        string sacBtnHint = Loc.Eft("HideoutInteractions/Sacrifice").Trim().ToUpperInvariant();
                        string cultHint = cState == 1
                            ? Loc.T("Идёт ритуал жертвоприношения — ожидайте завершения таймера", "Sacrifice ritual in progress — wait for timer")
                            : cState == 2
                                ? Loc.T($"Дары сектантов в круге ({curCircleCount} шт.) — заберите их в схрон", $"Cultist gifts in circle ({curCircleCount}) — collect to stash")
                                : Loc.T($"Положите до {maxCircleCount} предметов в круг ({curCircleCount}/{maxCircleCount}) и нажмите «{sacBtnHint}»", $"Place up to {maxCircleCount} items in the circle ({curCircleCount}/{maxCircleCount}) and press \"{sacBtnHint}\"");
                        FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, cultHint, 12f,
                            new Vector2((area.Slots?.Length ?? 0) > 0 ? 0.13f : 0.02f, 0.10f), new Vector2(0.73f, 0.64f),
                            TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                        return true;
                    }
                    FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font,
                        Loc.T("Перетаскивайте предметы из схрона и обратно в ячейки ниже", "Drag items to and from stash into the slots below"), 12f,
                        new Vector2(0.02f, 0.10f), new Vector2(t == EAreaType.CircleOfCultists ? 0.74f : 0.98f, 0.60f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                    return true;
                }

                BuildAreaSlotsRow(area, 0.06f, 0.68f);
                return true;
            }

            if (t == EAreaType.ScavCase)
            {
                var (scState, scSec, scKey) = GetScavCaseProductionState();
                _activeScavCaseProdKey = scKey;
                FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, Loc.Eft("ScavCase"), 12f,
                    new Vector2(0.02f, 0.72f), new Vector2(0.98f, 0.95f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

                var row = FastMenuWidgets.CreateRect("ScavCaseRow", _zoneControlsPanel.transform,
                    new Vector2(0.02f, 0.08f), new Vector2(0.98f, 0.68f), Color.clear);
                var hlg = row.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 6f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;

                var scSchemes = _recipes?.ScavCaseSchemes;
                if (scSchemes != null && scSchemes.Length > 0)
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    foreach (var sc in scSchemes.Take(5))
                    {
                        var capturedSc = sc;
                        var itemReqs = sc.requirements?.OfType<EFT.Hideout.ItemRequirement>().ToList() ?? new List<EFT.Hideout.ItemRequirement>();
                        var firstReq = itemReqs.FirstOrDefault();
                        string reqName = firstReq != null
                            ? Loc.TplShortName(firstReq.TemplateId)
                            : Loc.Eft("Start");
                        int need = firstReq?.IntCount ?? 0;
                        string lbl = firstReq != null
                            ? $"{reqName}\nx{need:N0}"
                            : sc._id;
                        var btn = FastMenuWidgets.CreateButton(row.transform, _font, lbl, 12f,
                            scState == 0 ? FastMenuWidgets.BtnNormal : new Color(0.14f, 0.14f, 0.15f, 0.80f),
                            scState == 0 ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim,
                            () =>
                            {
                                if (scState != 0) return;
                                var invCtrl = CustomDragState.InvController;
                                if (invCtrl == null) return;
                                var entries = itemReqs
                                    .Select(r => (r.TemplateId, Math.Max(1, r.IntCount)))
                                    .ToList();
                                CustomMissingBuyWindow.Open(
                                    $"{Loc.Eft("ScavCase")}: {reqName}",
                                    entries,
                                    invCtrl,
                                    transform.root,
                                    _font,
                                    async selectedDict =>
                                    {
                                        await StartScavCaseAsync(capturedSc, selectedDict);
                                    },
                                    Loc.Eft("Start").ToUpperInvariant());
                            });
                        btn.interactable = scState == 0;
                        if (scState == 0 && firstReq != null)
                        {
                            var reqTpl = firstReq.TemplateId;
                            btn.gameObject.AddComponent<CustomDropZone>().OnDropAction = ped =>
                            {
                                var dragged = CustomDragState.DraggedItem;
                                if (dragged != null && dragged.StringTemplateId == reqTpl)
                                {
                                    CustomDragState.EndDrag();
                                    var prefDict = new Dictionary<string, List<Item>>
                                    {
                                        [reqTpl] = new List<Item> { dragged }
                                    };
                                    _ = StartScavCaseAsync(capturedSc, prefDict);
                                }
                            };
                        }
                    }
                }
                else
                {
                    FastMenuWidgets.CreateText(row.transform, _font, Loc.T("Схемы Ящика диких загружаются...", "Loading Scav Case schemes..."), 12f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                }

                _scavCaseOverlayLabel = null;
                if (scState == 1)
                {
                    var waitOverlay = FastMenuWidgets.CreatePanel("ScavWaitOverlay", _zoneControlsPanel.transform,
                        new Vector2(0.02f, 0.08f), new Vector2(0.98f, 0.68f),
                        new Color(0.04f, 0.045f, 0.055f, 0.90f), FastMenuWidgets.TextGold);
                    _scavCaseOverlayLabel = FastMenuWidgets.CreateText(waitOverlay.transform, _font,
                        $"{Loc.Eft("ScavCase")}: {TimeSpan.FromSeconds(scSec):hh\\:mm\\:ss}", 13f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                }
                else if (scState == 2)
                {
                    int rwCount = _pendingScavCaseRewards.Count;
                    string getLbl = Loc.Eft("Get items").Trim().ToUpperInvariant();
                    string claimText = rwCount > 0 ? $"{getLbl} ({rwCount})" : getLbl;
                    var claimOverlayBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, claimText, 12.5f,
                        new Color(0.08f, 0.22f, 0.08f, 0.96f), FastMenuWidgets.TextGreen, () =>
                        {
                            if (scKey != "revealed")
                            {
                                _scavRevealFailedKey = "";
                                _ = RevealScavCaseRewardsAsync(scKey);
                            }
                            else
                            {
                                AcknowledgeScavCaseRewards(null);
                            }
                        });
                    var cort = claimOverlayBtn.GetComponent<RectTransform>();
                    cort.anchorMin = new Vector2(0.02f, 0.08f);
                    cort.anchorMax = new Vector2(0.98f, 0.68f);
                    cort.offsetMin = Vector2.zero;
                    cort.offsetMax = Vector2.zero;
                }
                return true;
            }

            if (t == EAreaType.Gym)
            {
                var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
                bool severePain = hc != null && hc.HasSevereMusclePainEffect();
                bool mildPain = hc != null && hc.HasMildMusclePainEffect();

                string gymName = Loc.Eft("hideout_area_23_name").ToUpperInvariant();
                string strName = Loc.Key("Strength").ToUpperInvariant();
                string endName = Loc.Key("Endurance").ToUpperInvariant();
                FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font,
                    $"{gymName} — {Loc.T("ТРЕНИРОВКА", "TRAINING")} ({strName} / {endName})", 12f,
                    new Vector2(0.02f, 0.72f), new Vector2(0.45f, 0.95f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

                string enterGymLabel = Loc.T($"ВОЙТИ В {gymName}", $"ENTER {gymName}");
                var enterGym3dBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, enterGymLabel, 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => FastMenuUI.EnterFirstPersonHideout(EAreaType.Gym));
                var eg3rt = enterGym3dBtn.GetComponent<RectTransform>();
                eg3rt.anchorMin = new Vector2(0.46f, 0.70f);
                eg3rt.anchorMax = new Vector2(0.71f, 0.95f);
                eg3rt.offsetMin = Vector2.zero;
                eg3rt.offsetMax = Vector2.zero;

                string btnText = severePain
                    ? Loc.Eft("SevereMusclePain").ToUpperInvariant()
                    : (_gymQteActive ? Loc.T("ЖАТЬ! (ПРОБЕЛ)", "PRESS! (SPACE)") : Loc.T("НАЧАТЬ ТРЕНИРОВКУ", "START WORKOUT"));
                var startBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, btnText, 12f,
                    severePain ? new Color(0.28f, 0.12f, 0.12f, 0.9f) : FastMenuWidgets.BtnActive,
                    severePain ? new Color(0.92f, 0.42f, 0.40f, 1f) : FastMenuWidgets.TextGold, () =>
                    {
                        if (severePain) return;
                        if (_gymQteActive) HitGymQte();
                        else StartGymQte();
                    });
                startBtn.interactable = !severePain;
                var sbrt = startBtn.GetComponent<RectTransform>();
                sbrt.anchorMin = new Vector2(0.72f, 0.70f);
                sbrt.anchorMax = new Vector2(0.98f, 0.95f);
                sbrt.offsetMin = Vector2.zero;
                sbrt.offsetMax = Vector2.zero;

                var barBg = FastMenuWidgets.CreatePanel("GymBar", _zoneControlsPanel.transform,
                    new Vector2(0.04f, 0.30f), new Vector2(0.96f, 0.56f),
                    new Color(0.04f, 0.045f, 0.055f, 1f), FastMenuWidgets.BorderOlive);
                var tzGo = FastMenuWidgets.CreateRect("TargetZone", barBg.transform,
                    new Vector2(0.38f, 0f), new Vector2(0.62f, 1f), new Color(0.22f, 0.68f, 0.25f, 0.65f));
                _gymTargetZoneRt = tzGo.GetComponent<RectTransform>();
                var cursor = FastMenuWidgets.CreateRect("Cursor", barBg.transform,
                    new Vector2(0f, 0f), new Vector2(0.024f, 1f), FastMenuWidgets.TextGold);
                _gymCursorRt = cursor.GetComponent<RectTransform>();

                string statusMsg = severePain
                    ? Loc.T($"{Loc.Eft("SevereMusclePain")} — тренировка недоступна, пока не пройдёт дебафф", $"{Loc.Eft("SevereMusclePain")} — workout unavailable until debuff expires")
                    : mildPain
                        ? Loc.T($"{Loc.Eft("MildMusclePain")} (можно ещё тренироваться) — жмите ПРОБЕЛ в зелёной зоне", $"{Loc.Eft("MildMusclePain")} (can still train) — press SPACE in the green zone")
                        : Loc.T("Нажмите ПРОБЕЛ в зелёной зоне (или «ВОЙТИ В СПОРТЗАЛ» для 3D-скамьи)", "Press SPACE in the green zone (or ENTER GYM for 3D bench)");
                _gymStatusTxt = FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font,
                    statusMsg, 12f,
                    new Vector2(0.02f, 0.04f), new Vector2(0.98f, 0.26f),
                    TextAlignmentOptions.Center, severePain ? new Color(0.92f, 0.42f, 0.40f, 1f) : FastMenuWidgets.TextBeige);
                return true;
            }

            if (t == EAreaType.ShootingRange)
            {
                FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font,
                    Loc.T($"ТИР (УР. {area.Level}) — СТРЕЛЬБИЩЕ В УБЕЖИЩЕ", $"SHOOTING RANGE (LV. {area.Level}) — HIDEOUT RANGE"), 11.5f,
                    new Vector2(0.02f, 0.72f), new Vector2(0.64f, 0.96f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

                string srDesc = area.Level >= 3
                    ? Loc.T("• Испытание экипированного оружия по мишеням без расхода патронов\n• Ускорение прокачки группы умений «Боевые»: +10%", "• Test equipped weapons on targets without spending ammo\n• Combat skills leveling bonus: +10%")
                    : Loc.T("• Испытание экипированного оружия по мишеням без расхода патронов", "• Test equipped weapons on targets without spending ammo");
                FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, srDesc, 12f,
                    new Vector2(0.02f, 0.10f), new Vector2(0.64f, 0.68f),
                    TextAlignmentOptions.TopLeft, FastMenuWidgets.TextGreen);

                var enterSrBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, Loc.T("ЗАЙТИ В ТИР", "ENTER RANGE"), 12.5f,
                    FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => FastMenuUI.EnterFirstPersonHideout(EAreaType.ShootingRange));
                var esrt = enterSrBtn.GetComponent<RectTransform>();
                esrt.anchorMin = new Vector2(0.66f, 0.22f);
                esrt.anchorMax = new Vector2(0.98f, 0.78f);
                esrt.offsetMin = Vector2.zero;
                esrt.offsetMax = Vector2.zero;
                return true;
            }

            return false;
        }

        private static bool IsSlotItemMatch(EAreaType areaType, Item it, Item? stash) => areaType switch
        {
            EAreaType.Generator => it.StringTemplateId == "5d1b36a186f7742523398433" || it.StringTemplateId == "5d1b371186f774253763a656" ||
                                     (it.GetItemComponent<EFT.InventoryLogic.ResourceComponent>() != null &&
                                      (it.Name?.IndexOf("fuel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       it.LocalizedShortName()?.IndexOf("топлив", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       it.LocalizedShortName()?.IndexOf("канистр", StringComparison.OrdinalIgnoreCase) >= 0)),
            EAreaType.BitcoinFarm => it.StringTemplateId == "57347ca924597744596b4e71",
            EAreaType.AirFilteringUnit => it.StringTemplateId == "5d1b2f3f86f774252167a52c",
            EAreaType.WaterCollector => it.StringTemplateId == "5d1b385e86f774252167b98a",
            EAreaType.RestSpace => it is EFT.InventoryLogic.GameDisk ||
                                   it.StringTemplateId == "68406efe068a2d99940c1ce3" ||
                                   it.StringTemplateId == "68750378555049ec270cdab7" ||
                                   it.StringTemplateId == "689f6f33b3b8c90a1c0545b8" ||
                                   it.GetType().Name.IndexOf("GameDisk", StringComparison.OrdinalIgnoreCase) >= 0,
            EAreaType.CircleOfCultists => it.StringTemplateId == "64d0b40fbe2eed70e254e2d4",
            EAreaType.WeaponStand or EAreaType.WeaponStandSecondary => it is Weapon,
            _ => it != stash
        };

        private const string SuperwaterTpl = "5d1b33a686f7742523398398";
        private const string WaterFilterTpl = "5d1b385e86f774252167b98a";
        private const string GpuTpl = "57347ca924597744596b4e71";
        private const string BitcoinTpl = "59faff1d86f7746c51718c9c";

        private int LoadWaterCompleteUnix()
        {
            string pid = _session?.Profile?.Id ?? "default";
            return Math.Max(0, PlayerPrefs.GetInt($"FastMenu_WaterComplete_{pid}", 0));
        }

        private void SaveWaterCompleteUnix(int unix)
        {
            string pid = _session?.Profile?.Id ?? "default";
            PlayerPrefs.SetInt($"FastMenu_WaterComplete_{pid}", Math.Max(0, unix));
            PlayerPrefs.Save();
        }

        private int LoadWaterPausedSec()
        {
            string pid = _session?.Profile?.Id ?? "default";
            return Math.Max(0, PlayerPrefs.GetInt($"FastMenu_WaterPaused_{pid}", 0));
        }

        private void SaveWaterPausedSec(int sec)
        {
            string pid = _session?.Profile?.Id ?? "default";
            PlayerPrefs.SetInt($"FastMenu_WaterPaused_{pid}", Math.Max(0, sec));
            PlayerPrefs.Save();
        }

        private int LoadWaterElapsedSec()
        {
            string pid = _session?.Profile?.Id ?? "default";
            return Math.Max(0, PlayerPrefs.GetInt($"FastMenu_WaterElapsed_{pid}", 0));
        }

        private void SaveWaterElapsedSec(int sec)
        {
            string pid = _session?.Profile?.Id ?? "default";
            PlayerPrefs.SetInt($"FastMenu_WaterElapsed_{pid}", Math.Max(0, sec));
            PlayerPrefs.Save();
        }

        private bool HasActiveSlotItem(EFT.AreaInfo? area, string tplId)
        {
            if (area?.Slots == null) return false;
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            foreach (var hs in area.Slots)
            {
                var fi = hs?.Items?.FirstOrDefault();
                if (fi == null || fi._tpl != tplId) continue;
                if (factory == null) return true;
                var it = factory.CreateItem(fi._id, fi._tpl, fi.upd);
                var res = it?.GetItemComponent<EFT.InventoryLogic.ResourceComponent>();
                if (res == null || res.Value > 0.01f) return true;
            }
            return false;
        }

        private bool HasActiveWaterFilter(EFT.AreaInfo? area) => HasActiveSlotItem(area, WaterFilterTpl);

        private bool HasActiveAirFilter(EFT.AreaInfo? area) => HasActiveSlotItem(area, "5d1b2f3f86f774252167a52c");

        private int GetAirFilterRemainingSeconds(EFT.AreaInfo? area)
        {
            if (area?.Slots == null) return 0;
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            double totalRes = 0.0;
            foreach (var hs in area.Slots)
            {
                var fi = hs?.Items?.FirstOrDefault();
                if (fi == null || fi._tpl != "5d1b2f3f86f774252167a52c") continue;
                if (factory == null) { totalRes += 300.0; continue; }
                var it = factory.CreateItem(fi._id, fi._tpl, fi.upd);
                var res = it?.GetItemComponent<EFT.InventoryLogic.ResourceComponent>();
                totalRes += res != null ? res.Value : 300.0;
            }
            double remUnits = Math.Max(0.0, totalRes - _airFilterBurnedUnits);
            if (remUnits <= 0.01) return 0;
            return Math.Max(1, (int)Math.Round(remUnits / 0.0041667));
        }

        private static string FormatDurationShort(int remSec)
        {
            var span = TimeSpan.FromSeconds(Math.Max(0, remSec));
            return span.TotalHours >= 1.0
                ? $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}"
                : $"{span.Minutes:D2}:{span.Seconds:D2}";
        }

        private void UpdateAirFilterRowLabel(EFT.AreaInfo? area)
        {
            if (_airFilterRowLabel == null) return;
            int remSec = GetAirFilterRemainingSeconds(area);
            if (remSec > 0)
            {
                _airFilterRowLabel.text = $"{Loc.T("Фильтр", "Filter")} • {FormatDurationShort(remSec)}";
                _airFilterRowLabel.color = FastMenuWidgets.TextGold;
            }
            else
            {
                _airFilterRowLabel.text = Loc.T("Нет фильтра", "No filter");
                _airFilterRowLabel.color = new Color(0.88f, 0.35f, 0.30f, 1f);
            }
        }

        private void UpdateGymRowLabel()
        {
            if (_gymRowLabel == null) return;
            var hc = CustomDragState.HealthController;
            if (hc == null)
            {
                _gymRowLabel.text = "";
                return;
            }
            bool hasPain = false;
            bool severe = false;
            float timeLeft = 0f;
            try
            {
                foreach (EBodyPart part in new[] { EBodyPart.Common, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg })
                {
                    foreach (var eff in hc.GetAllActiveEffects(part))
                    {
                        if (eff == null || (!eff.Active && !eff.Residual)) continue;
                        string tName = eff.Type?.Name ?? eff.GetType().Name;
                        if (tName.IndexOf("MusclePain", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hasPain = true;
                            if (tName.IndexOf("Severe", StringComparison.OrdinalIgnoreCase) >= 0) severe = true;
                            if (eff.TimeLeft > timeLeft) timeLeft = eff.TimeLeft;
                        }
                    }
                }
            }
            catch { }

            if (!hasPain)
            {
                _gymRowLabel.text = "";
                return;
            }

            string tStr = timeLeft > 0.5f && timeLeft < 604800f ? $" • {FormatDurationShort((int)Math.Ceiling(timeLeft))}" : "";
            _gymRowLabel.text = $"{Loc.T("Усталость мышц", "Muscle pain")}{tStr}";
            _gymRowLabel.color = severe ? new Color(0.90f, 0.35f, 0.32f, 1f) : FastMenuWidgets.TextGold;
        }

        private string FormatAirFilterHeaderText(EFT.AreaInfo? area)
        {
            int remSec = GetAirFilterRemainingSeconds(area);
            if (remSec <= 0) return Loc.T("СЛОТЫ ВОЗДУШНЫХ ФИЛЬТРОВ", "AIR FILTER SLOTS");
            return Loc.T($"СЛОТЫ ВОЗДУШНЫХ ФИЛЬТРОВ  <color=#7CC850>(+40% физ. навыки • осталось {FormatDurationShort(remSec)})</color>", $"AIR FILTER SLOTS  <color=#7CC850>(+40% physical skills • {FormatDurationShort(remSec)} left)</color>");
        }

        private void SyncWaterCollectorCraftState()
        {
            var areas = _session?.GetHideoutAreasInfo();
            var waterArea = areas?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.WaterCollector);
            if (waterArea == null || _recipes?.ProductionSchemes == null) return;

            var swScheme = _recipes.ProductionSchemes.FirstOrDefault(s =>
                s != null && s.areaType == (int)EAreaType.WaterCollector && s.endProduct == SuperwaterTpl);
            if (swScheme == null) return;

            if (waterArea.Level < 3)
            {
                bool removed = _activeCrafts.Remove(swScheme._id);
                if (removed) SaveActiveCrafts();
                return;
            }

            bool hasFilter = HasActiveWaterFilter(waterArea);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var prodDict = _session?.Profile?.Hideout?.Production;
            if (prodDict != null && prodDict.TryGetValue(swScheme._id, out var swProd) && swProd != null)
            {
                bool serverReady = IsProductionProgressDone(swProd);
                if (serverReady)
                {
                    _activeCrafts[swScheme._id] = 0;
                    SaveWaterCompleteUnix(0);
                    SaveActiveCrafts();
                    return;
                }
                if (hasFilter && swProd.InProgress && !swProd.Interrupted && swProd.StartTimestamp > 0)
                {
                    int srvEnd = swProd.ProductionTime > 0
                        ? swProd.StartTimestamp + swProd.ProductionTime
                        : (int)(now + GetProductionRemainingSeconds(swProd, swScheme.productionTime));
                    _activeCrafts[swScheme._id] = srvEnd;
                    SaveWaterCompleteUnix(srvEnd);
                    SaveActiveCrafts();
                    return;
                }
                if (swProd.Progress > 0.0001f && (hasFilter || LoadWaterPausedSec() <= 0))
                {
                    int total = Math.Max(1, swProd.ProductionTime > 0 ? swProd.ProductionTime : (int)swScheme.productionTime);
                    int rem = GetProductionRemainingSeconds(swProd, total);
                    SaveWaterPausedSec(rem);
                    SaveWaterElapsedSec(Math.Max(0, total - rem));
                }
                if (!hasFilter && swProd.InProgress)
                    swProd.Interrupted = true;
            }

            bool isCrafting = _activeCrafts.TryGetValue(swScheme._id, out int completeUnix);
            bool isReady = isCrafting && now >= completeUnix;

            if (isReady) return;

            if (!hasFilter)
            {
                int savedComp = LoadWaterCompleteUnix();
                if (savedComp > 0 && now < savedComp && LoadWaterPausedSec() <= 0)
                {
                    int rem = Math.Max(1, (int)(savedComp - now));
                    int total = Math.Max(1, (int)swScheme.productionTime);
                    SaveWaterPausedSec(rem);
                    SaveWaterElapsedSec(Math.Max(0, total - rem));
                }
                SaveWaterCompleteUnix(0);
                if (_activeCrafts.Remove(swScheme._id))
                    SaveActiveCrafts();
                return;
            }

            if (hasFilter)
            {
                int savedComplete = isCrafting ? completeUnix : LoadWaterCompleteUnix();
                if (savedComplete > 0)
                {
                    if (!isCrafting)
                    {
                        _activeCrafts[swScheme._id] = savedComplete;
                        SaveActiveCrafts();
                    }
                    else if (LoadWaterCompleteUnix() != completeUnix)
                    {
                        SaveWaterCompleteUnix(completeUnix);
                    }
                }
                else
                {
                    int paused = LoadWaterPausedSec();
                    int dur = paused > 0 ? paused : Math.Max(1, (int)swScheme.productionTime);
                    int targetUnix = (int)now + dur;
                    _activeCrafts[swScheme._id] = targetUnix;
                    SaveWaterCompleteUnix(targetUnix);
                    SaveWaterPausedSec(0);
                    SaveWaterElapsedSec(0);
                    SaveActiveCrafts();
                }
            }
        }

        private int GetBtcMaxSlots(int level) => level <= 1 ? 10 : (level == 2 ? 25 : 50);

        private int CountInstalledGpus(EFT.AreaInfo? area)
        {
            if (area?.Slots == null) return 0;
            int cnt = 0;
            foreach (var hs in area.Slots)
            {
                var fi = hs?.Items?.FirstOrDefault();
                if (fi != null && fi._tpl == GpuTpl) cnt++;
            }
            return cnt;
        }

        private double GetBtcSecondsPerCoin(int gpuCount)
        {
            var btcScheme = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                s != null && s.areaType == (int)EAreaType.BitcoinFarm && s.endProduct == BitcoinTpl);
            double baseSec = btcScheme != null && btcScheme.productionTime > 0 ? btcScheme.productionTime : 145000.0;
            if (gpuCount <= 0) return baseSec;
            return Math.Max(40.0, baseSec / (1.0 + Math.Max(0, gpuCount - 1) * 0.041225));
        }

        private void RecalculateBtcTimerOnGpuChange(EFT.AreaInfo area)
        {
            if (area == null || area.AreaType != EAreaType.BitcoinFarm) return;
            int gpuCount = CountInstalledGpus(area);
            int newPerCoin = (int)Math.Ceiling(GetBtcSecondsPerCoin(Math.Max(1, gpuCount)));
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var (curReady, curNext) = LoadBtcState();
            if (gpuCount <= 0)
            {
                if (curNext > now) SaveBtcPausedSec((int)(curNext - now));
                SaveBtcState(curReady, 0);
                return;
            }
            if (curReady < 3)
            {
                int newNext = (int)now + newPerCoin;
                SaveBtcPausedSec(0);
                SaveBtcState(curReady, newNext);
                var btcScheme = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                    s != null && s.areaType == (int)EAreaType.BitcoinFarm && s.endProduct == BitcoinTpl);
                var prodDict = _session?.Profile?.Hideout?.Production;
                if (btcScheme != null && prodDict != null && prodDict.TryGetValue(btcScheme._id, out var btcPd) && btcPd != null)
                {
                    btcPd.ProductionTime = newPerCoin;
                    btcPd.StartTimestamp = (int)now;
                    btcPd.Progress = 0f;
                }
            }
        }

        private int LoadBtcPausedSec()
        {
            string pid = _session?.Profile?.Id ?? "default";
            return Math.Max(0, PlayerPrefs.GetInt($"FastMenu_BtcPaused_{pid}", 0));
        }

        private void SaveBtcPausedSec(int sec)
        {
            string pid = _session?.Profile?.Id ?? "default";
            PlayerPrefs.SetInt($"FastMenu_BtcPaused_{pid}", Math.Max(0, sec));
            PlayerPrefs.Save();
        }

        private (int ReadyCount, int NextCompleteUnix) LoadBtcState()
        {
            string pid = _session?.Profile?.Id ?? "default";
            int ready = Math.Clamp(PlayerPrefs.GetInt($"FastMenu_BtcReady_{pid}", 0), 0, 3);
            int next = PlayerPrefs.GetInt($"FastMenu_BtcNext_{pid}", 0);
            return (ready, next);
        }

        private void SaveBtcState(int ready, int nextUnix)
        {
            string pid = _session?.Profile?.Id ?? "default";
            PlayerPrefs.SetInt($"FastMenu_BtcReady_{pid}", Math.Clamp(ready, 0, 3));
            PlayerPrefs.SetInt($"FastMenu_BtcNext_{pid}", Math.Max(0, nextUnix));
            PlayerPrefs.Save();
        }

        private void SyncBitcoinFarmState(EFT.AreaInfo area, out int readyCount, out int nextCompleteUnix, out int gpuCount, out bool genOn)
        {
            gpuCount = CountInstalledGpus(area);
            GetGeneratorPowerStatus(out bool hasFuel, out bool powerOn);
            genOn = hasFuel && powerOn;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            int perCoin = (int)Math.Ceiling(GetBtcSecondsPerCoin(Math.Max(1, gpuCount)));

            var prodDict = _session?.Profile?.Hideout?.Production;
            var btcScheme = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                s != null && s.areaType == (int)EAreaType.BitcoinFarm && s.endProduct == BitcoinTpl);
            if (prodDict != null)
            {
                EFT.Hideout.ProductionData? btcProd = null;
                if (btcScheme != null) prodDict.TryGetValue(btcScheme._id, out btcProd);
                if (btcProd == null)
                    btcProd = prodDict.Values.FirstOrDefault(p => p?.Products != null && p.Products.Any(fi => fi != null && fi._tpl == BitcoinTpl));
                if (btcProd != null)
                {
                    int serverReady = btcProd.Products != null
                        ? Math.Clamp(btcProd.Products.Count(fi => fi != null && fi._tpl == BitcoinTpl), 0, 3)
                        : 0;
                    int serverNext = 0;
                    if (serverReady < 3 && gpuCount > 0 && genOn)
                    {
                        btcProd.ProductionTime = perCoin;
                        if (btcProd.StartTimestamp > 0)
                            serverNext = btcProd.StartTimestamp + perCoin;
                        else if (btcProd.Progress > 0.0001f)
                            serverNext = (int)now + GetProductionRemainingSeconds(btcProd, perCoin);
                        else
                            serverNext = (int)now + perCoin;

                        while (serverNext > 0 && now >= serverNext && serverReady < 3)
                        {
                            serverReady++;
                            serverNext = serverReady < 3 ? serverNext + perCoin : 0;
                        }
                    }
                    if (serverReady >= 3)
                    {
                        serverReady = 3;
                        serverNext = 0;
                        btcProd.StartTimestamp = (int)now;
                        btcProd.Progress = 0f;
                        btcProd.InProgress = false;
                        SaveBtcPausedSec(0);
                    }
                    SaveBtcState(serverReady, serverNext);
                    readyCount = serverReady;
                    nextCompleteUnix = serverNext;
                    return;
                }
            }

            var (r, n) = LoadBtcState();

            if (gpuCount <= 0 || !genOn)
            {
                if (n > now && r < 3)
                    SaveBtcPausedSec((int)(n - now));
                if (n > 0) SaveBtcState(r, 0);
                readyCount = r;
                nextCompleteUnix = 0;
                return;
            }

            if (r < 3)
            {
                if (n <= 0)
                {
                    int paused = LoadBtcPausedSec();
                    n = (int)now + (paused > 0 ? paused : perCoin);
                    if (paused > 0) SaveBtcPausedSec(0);
                    SaveBtcState(r, n);
                }
                while (n > 0 && now >= n && r < 3)
                {
                    r++;
                    n = r < 3 ? n + perCoin : 0;
                }
                if (r >= 3)
                {
                    r = 3;
                    n = 0;
                    SaveBtcPausedSec(0);
                }
                SaveBtcState(r, n);
            }
            else
            {
                r = 3;
                n = 0;
                SaveBtcPausedSec(0);
                SaveBtcState(3, 0);
            }
            readyCount = r;
            nextCompleteUnix = n;
        }

        private void RenderBitcoinFarmSlotsPanel(EFT.AreaInfo area)
        {
            int maxSlots = GetBtcMaxSlots(area.Level);
            SyncBitcoinFarmState(area, out _, out _, out int gpuCount, out bool genOn);

            string hdrText = !genOn
                ? $"<color=#E05050>{Loc.T("Нет электричества", "No power")}</color>"
                : gpuCount == 0
                    ? $"<color=#E05050>{Loc.T("Вставьте карту, чтобы фармить биткоин", "Insert a GPU to farm Bitcoin")}</color>"
                    : Loc.T($"СЛОТЫ ВИДЕОКАРТ: {gpuCount}/{maxSlots}  |  1 BTC за {FormatDurationShort((int)Math.Round(GetBtcSecondsPerCoin(gpuCount)))}", $"GPU SLOTS: {gpuCount}/{maxSlots}  |  1 BTC in {FormatDurationShort((int)Math.Round(GetBtcSecondsPerCoin(gpuCount)))}");
            FastMenuWidgets.CreateText(_zoneControlsPanel.transform, _font, hdrText, 12f,
                new Vector2(0.02f, 0.84f), new Vector2(0.76f, 0.98f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var insertAllBtn = FastMenuWidgets.CreateButton(_zoneControlsPanel.transform, _font, Loc.T("ВСТАВИТЬ ВСЕ", "INSERT ALL"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => InsertAllAvailableGpus(area, maxSlots));
            var iabrt = insertAllBtn.GetComponent<RectTransform>();
            iabrt.anchorMin = new Vector2(0.80f, 0.84f);
            iabrt.anchorMax = new Vector2(0.98f, 0.96f);
            iabrt.offsetMin = Vector2.zero;
            iabrt.offsetMax = Vector2.zero;

            var scrollHost = FastMenuWidgets.CreateRect("GpuSlotsScrollHost", _zoneControlsPanel.transform,
                new Vector2(0.015f, 0.03f), new Vector2(0.985f, 0.82f), Color.clear);
            var (_, gpuContent) = FastMenuWidgets.CreateVerticalScroll(scrollHost.transform, "GpuSlotsScroll");
            var glg = gpuContent.gameObject.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(108f, 56f);
            glg.spacing = new Vector2(6f, 6f);
            glg.padding = new RectOffset(4, 4, 4, 4);
            glg.constraint = GridLayoutGroup.Constraint.Flexible;
            gpuContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var activeStash = CustomDragState.InvController?.Inventory?.Stash ?? _session?.Profile?.Inventory?.Stash;
            for (int i = 0; i < maxSlots; i++)
            {
                int slotIdx = i;
                var fi = (area.Slots != null && i < area.Slots.Length) ? area.Slots[i]?.Items?.FirstOrDefault() : null;
                if (fi != null && factory != null)
                {
                    var it = factory.CreateItem(fi._id, fi._tpl, fi.upd);
                    var card = FastMenuWidgets.CreatePanel($"GpuSlot_{slotIdx}", gpuContent,
                        Vector2.zero, Vector2.one, FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold);
                    if (it != null)
                    {
                        var iconGo = FastMenuWidgets.CreateRect("Icon", card.transform,
                            new Vector2(0.08f, 0.16f), new Vector2(0.92f, 0.84f), Color.white);
                        var img = iconGo.GetComponent<Image>();
                        img.preserveAspect = true;
                        img.raycastTarget = false;
                        CustomDragState.BindItemIcon(img, it);

                        var drag = card.AddComponent<HideoutSlotDraggable>();
                        drag.Area = area;
                        drag.SlotIdx = slotIdx;
                        drag.Item = it;
                        drag.CanvasRoot = transform.root;
                        drag.OnTakeRequested = () => _ = TakeItemFromSlotInternalAsync(area, slotIdx);
                    }
                    FastMenuWidgets.CreateText(card.transform, _font, $"#{i + 1}", 12f,
                        new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.18f),
                        TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                }
                else
                {
                    var emptyCard = FastMenuWidgets.CreatePanel($"EmptyGpu_{slotIdx}", gpuContent,
                        Vector2.zero, Vector2.one, FastMenuWidgets.BtnNormal, FastMenuWidgets.BorderOlive);
                    var et = FastMenuWidgets.CreateText(emptyCard.transform, _font, $"#{i + 1}\n2x1", 12f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                    et.raycastTarget = false;
                    var emptyGpuBtn = emptyCard.AddComponent<Button>();
                    emptyGpuBtn.transition = Selectable.Transition.None;
                    emptyGpuBtn.onClick.AddListener(() =>
                    {
                        if (CustomDragState.DraggedItem != null) return;
                        var gpu = CollectAvailableCraftItems(CustomDragState.InvController, _session, null)
                            .FirstOrDefault(it => it.StringTemplateId == GpuTpl && it.Parent?.Container != null);
                        if (gpu != null)
                        {
                            PutItemInAreaSlot(area, slotIdx, gpu);
                        }
                        else if (CustomDragState.InvController != null)
                        {
                            CustomMissingBuyWindow.Open(Loc.T("ВИДЕОКАРТА", "GRAPHICS CARD"), new[] { (GpuTpl, 1) },
                                CustomDragState.InvController, transform.root, _font,
                                bought =>
                                {
                                    if (bought.TryGetValue(GpuTpl, out var list) && list.Count > 0)
                                        PutItemInAreaSlot(area, slotIdx, list[0]);
                                    else
                                    {
                                        _craftsHeader.text = Loc.T("Не хватает предмета: Видеокарта (1 шт.)", "Missing item: Graphics card (x1)");
                                        FastMenuUI.ShowBottomRightToast(Loc.T("Не хватает предмета: Видеокарта (1 шт.)", "Missing item: Graphics card (x1)"));
                                    }
                                    return System.Threading.Tasks.Task.CompletedTask;
                                });
                        }
                    });
                    emptyCard.AddComponent<CustomDropZone>().OnDropAction = _ =>
                    {
                        var dragged = CustomDragState.DraggedItem;
                        if (dragged == null || !IsSlotItemMatch(area.AreaType, dragged, activeStash)) return;
                        CustomDragState.EndDrag();
                        PutItemInAreaSlot(area, slotIdx, dragged);
                    };
                }
            }
        }

        private void InsertAllAvailableGpus(EFT.AreaInfo area, int maxSlots)
        {
            var invCtrl = CustomDragState.InvController;
            if (_session == null || invCtrl == null) return;

            var gpus = CollectAvailableCraftItems(invCtrl, _session, null)
                .Where(it => it.StringTemplateId == GpuTpl && it.Parent?.Container != null && it.CurrentAddress != null)
                .ToList();
            if (gpus.Count == 0)
            {
                _craftsHeader.text = "В схроне нет видеокарт!";
                return;
            }

            var dict = new Dictionary<int, EFT.Hideout.HideoutItemReference>();
            var insertedItems = new List<Item>();
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            int gIdx = 0;

            for (int i = 0; i < maxSlots && gIdx < gpus.Count; i++)
            {
                bool occupied = area.Slots != null && i < area.Slots.Length && area.Slots[i]?.Items?.Length > 0;
                if (occupied) continue;

                var gpu = gpus[gIdx++];
                dict[i] = new EFT.Hideout.HideoutItemReference { Item = gpu, Count = 1, RemoveReferenceItem = true };
                insertedItems.Add(gpu);

                var flat = factory?.TreeToFlatItems(new[] { gpu });
                if (flat != null)
                {
                    if (area.Slots == null || i >= area.Slots.Length)
                    {
                        int newLen = Math.Max(i + 1, area.Slots?.Length ?? 0);
                        var resized = new EFT.Hideout.HideoutSlot[newLen];
                        if (area.Slots != null) Array.Copy(area.Slots, resized, area.Slots.Length);
                        area.Slots = resized;
                    }
                    area.Slots[i] ??= new EFT.Hideout.HideoutSlot();
                    area.Slots[i].Items = flat;
                }
            }

            if (dict.Count == 0)
            {
                _craftsHeader.text = "Все слоты видеокарт уже заняты!";
                return;
            }

            _session.PutItemsInAreaSlots(area.AreaType, dict, async () =>
            {
                foreach (var gpu in insertedItems)
                {
                    try
                    {
                        if (gpu.Parent != null && gpu.CurrentAddress?.Container != null)
                        {
                            var rm = ItemManipulator.Remove(gpu, invCtrl, false);
                            if (rm.Succeeded)
                            {
                                rm.Value.Execute();
                                rm.Value.RaiseEvents(invCtrl, EFT.InventoryLogic.CommandStatus.Succeed);
                            }
                        }
                    }
                    catch { }
                }

                var contScheme = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                    s != null && s.areaType == (int)EAreaType.BitcoinFarm && s.endProduct == BitcoinTpl);
                if (contScheme != null &&
                    (_session.Profile?.Hideout?.Production == null || !_session.Profile.Hideout.Production.ContainsKey(contScheme._id)))
                {
                    try { _session.StartContinuousProduction(contScheme._id); } catch { }
                }
                RecalculateBtcTimerOnGpuChange(area);
                await _session.FlushOperationQueue();
                if (this != null && gameObject != null)
                {
                    if (area.AreaType == EAreaType.BitcoinFarm)
                        RecalculateBtcTimerOnGpuChange(area);
                    SyncProductionsFromProfile();
                    RefreshZoneControlsPanel(area);
                    Refresh();
                    RefreshCraftsGrid();
                    CustomDragState.OnStashRefreshRequested?.Invoke();
                    CustomDragState.OnRefreshRequested?.Invoke();
                }
            });

            RefreshZoneControlsPanel(area);
            Refresh();
            RefreshCraftsGrid();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private static string FormatBitcoinHeaderText(int level, int readyCount, int nextUnix, int gpuCount, bool genOn, long now)
        {
            string btcName = Loc.Eft("hideout_area_20_name");
            string lvLabel = Loc.T($"Ур. {level}", $"Lv. {level}");
            return !genOn
                ? Loc.T($"{btcName} ({lvLabel}): Нет электричества ({readyCount}/3 BTC)", $"{btcName} ({lvLabel}): No power ({readyCount}/3 BTC)")
                : readyCount >= 3
                    ? Loc.T($"{btcName} ({lvLabel}): 3/3 BTC (максимум, заберите биткоины)", $"{btcName} ({lvLabel}): 3/3 BTC (max, collect bitcoins)")
                    : gpuCount == 0
                        ? Loc.T($"{btcName} ({lvLabel}): Вставьте карту, чтобы фармить биткоин ({readyCount}/3 BTC)", $"{btcName} ({lvLabel}): Insert a GPU to farm bitcoins ({readyCount}/3 BTC)")
                        : Loc.T($"{btcName} ({lvLabel}): готово {readyCount}/3 BTC  |  след. через {(nextUnix > now ? FormatDurationShort((int)(nextUnix - now)) : "00:00")}", $"{btcName} ({lvLabel}): ready {readyCount}/3 BTC  |  next in {(nextUnix > now ? FormatDurationShort((int)(nextUnix - now)) : "00:00")}");
        }

        private void RenderBitcoinFarmBottomSlots(EFT.AreaInfo area)
        {
            SyncBitcoinFarmState(area, out int readyCount, out int nextUnix, out int gpuCount, out bool genOn);
            var btcScheme = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                s != null && s.areaType == (int)EAreaType.BitcoinFarm && s.endProduct == BitcoinTpl);
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            Item? btcItem = factory?.CreateItem(MongoID.Generate(), BitcoinTpl, null);
            string schemeId = btcScheme?._id ?? "bitcoin_farm";

            _craftsHeader.text = FormatBitcoinHeaderText(area.Level, readyCount, nextUnix, gpuCount, genOn, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

            float cell = CustomDragState.CurrentStashCellSize;
            _craftsContent.sizeDelta = new Vector2(3f * cell + 24f, cell + 24f);

            var gGo = FastMenuWidgets.CreatePanel("Btc3SlotGrid", _craftsContent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Color.white, FastMenuWidgets.BorderOlive);
            var grt = gGo.GetComponent<RectTransform>();
            grt.pivot = new Vector2(0f, 1f);
            grt.anchoredPosition = new Vector2(8f, -8f);
            grt.sizeDelta = new Vector2(3f * cell, cell);
            var gimg = gGo.GetComponent<Image>();
            gimg.sprite = CustomDragState.GetGridCellSprite();
            gimg.type = Image.Type.Tiled;
            gimg.pixelsPerUnitMultiplier = 64f / cell;

            for (int i = 0; i < readyCount; i++)
            {
                var capItem = factory?.CreateItem(MongoID.Generate(), BitcoinTpl, null) ?? btcItem;
                if (capItem == null) continue;
                var tile = FastMenuWidgets.SpawnStashStyleTile(grt, capItem, i, 0, 1, 1, cell, _font,
                    Loc.Eft("Get items").Trim().ToUpperInvariant(), FastMenuWidgets.TextGreen, () => _ = CollectBitcoinFromSlotAsync());
                var tileImg = tile.GetComponentsInChildren<Image>(true).FirstOrDefault(im => im.gameObject.name == "Icon")
                           ?? tile.GetComponentsInChildren<Image>(true).FirstOrDefault(im => im.gameObject != tile);
                var craftDrag = tile.AddComponent<CustomCraftDragItem>();
                craftDrag.SchemeId = schemeId;
                craftDrag.Item = capItem;
                craftDrag.IconImage = tileImg;
                craftDrag.CanvasRoot = transform.root;
                craftDrag.IsReadyFunc = () => LoadBtcState().ReadyCount > 0;
                CustomDragState.OnCraftDroppedAtCell = (sId, it, tx, ty, rot) =>
                {
                    if (sId == schemeId && it.StringTemplateId == BitcoinTpl)
                        _ = CollectBitcoinFromSlotAsync(tx, ty, rot);
                    else
                        _ = CollectCraftAsync(sId, it, tx, ty, rot);
                };
            }
        }

        private async System.Threading.Tasks.Task CollectBitcoinFromSlotAsync(int targetX = -1, int targetY = -1, ItemRotation rot = ItemRotation.Horizontal)
        {
            var (ready, next) = LoadBtcState();
            if (ready <= 0) return;
            var invCtrl = CustomDragState.InvController;
            var stashGrid = invCtrl?.Inventory?.Stash?.Grid;
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (invCtrl == null || stashGrid == null || factory == null) return;

            var prodDict = _session?.Profile?.Hideout?.Production;
            var btcScheme = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                s != null && s.areaType == (int)EAreaType.BitcoinFarm && s.endProduct == BitcoinTpl);
            var btcProdKv = prodDict != null
                ? prodDict.FirstOrDefault(p => (btcScheme != null && p.Key == btcScheme._id) ||
                    (p.Value?.Products != null && p.Value.Products.Any(fi => fi != null && fi._tpl == BitcoinTpl)))
                : default;

            if (string.IsNullOrEmpty(btcProdKv.Key) && _session != null)
            {
                try { await _session.FlushOperationQueue(); } catch { }
                prodDict = _session.Profile?.Hideout?.Production;
                btcProdKv = prodDict != null
                    ? prodDict.FirstOrDefault(p => (btcScheme != null && p.Key == btcScheme._id) ||
                        (p.Value?.Products != null && p.Value.Products.Any(fi => fi != null && fi._tpl == BitcoinTpl)))
                    : default;
            }

            string claimKey = !string.IsNullOrEmpty(btcProdKv.Key) ? btcProdKv.Key : (btcScheme?._id ?? "");
            if (!string.IsNullOrEmpty(claimKey) && _session != null)
            {
                var beforeIds = new HashSet<string>(stashGrid.Items.Select(x => x.Id));
                var res = await _session.TakeHideoutProduction(claimKey);
                await System.Threading.Tasks.Task.Delay(100);
                var added = stashGrid.Items.Where(x => !beforeIds.Contains(x.Id)).ToList();

                if (added.Count == 0)
                {
                    // Если биткоины были ускорены в режиме разработчика, выдаём реальные монеты через серверную команду Commando!
                    await DevToolsOverlay.GiveRealItemsViaCommandoAsync(BitcoinTpl, ready);
                    await System.Threading.Tasks.Task.Delay(150);
                    added = stashGrid.Items.Where(x => !beforeIds.Contains(x.Id)).ToList();
                }

                if (added.Count > 0 && targetX >= 0 && targetY >= 0)
                {
                    // Первую монету кладём точно в (targetX, targetY), остальные — в ближайшие свободные клетки рядом!
                    for (int ai = 0; ai < added.Count; ai++)
                    {
                        var coin = added[ai];
                        LocationInGrid? destLoc = null;
                        if (ai == 0)
                        {
                            var exact = new LocationInGrid(targetX, targetY, rot);
                            if (stashGrid.HasFreeSpace(coin, exact)) destLoc = exact;
                        }
                        if (destLoc == null)
                        {
                            int bestDist = int.MaxValue;
                            for (int dy = -6; dy <= 6; dy++)
                            {
                                for (int dx = -6; dx <= 6; dx++)
                                {
                                    int cx = targetX + dx;
                                    int cy = targetY + dy;
                                    if (cx < 0 || cy < 0 || cx >= stashGrid.GridWidth || cy >= stashGrid.GridHeight) continue;
                                    var cand = new LocationInGrid(cx, cy, rot);
                                    if (!stashGrid.HasFreeSpace(coin, cand)) continue;
                                    int dist = dx * dx + dy * dy;
                                    if (dist < bestDist)
                                    {
                                        bestDist = dist;
                                        destLoc = cand;
                                    }
                                }
                            }
                        }
                        if (destLoc != null)
                        {
                            var mv = ItemManipulator.Move(coin, stashGrid.CreateItemAddress(destLoc), invCtrl, true);
                            if (mv.Succeeded) await invCtrl.TryRunNetworkTransaction(mv, null);
                        }
                    }
                }

                if (added.Count > 0 || res.Succeed)
                {
                    int claimedCnt = added.Count > 0 ? added.Count : ready;
                    int nowClaim = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    var btcAreaCur = _session.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.BitcoinFarm);
                    int gpusCur = CountInstalledGpus(btcAreaCur);
                    GetGeneratorPowerStatus(out bool hasF, out bool pOn);
                    int perCoinCur = (int)Math.Ceiling(GetBtcSecondsPerCoin(Math.Max(1, gpusCur)));

                    if (prodDict != null && prodDict.TryGetValue(claimKey, out var pd) && pd != null)
                    {
                        pd.Products = Array.Empty<JsonType.FlatItem>();
                        pd.StartTimestamp = nowClaim;
                        pd.Progress = 0f;
                        pd.ProductionTime = perCoinCur;
                        pd.InProgress = gpusCur > 0 && hasF && pOn;
                    }
                    await _session.FlushOperationQueue();
                    int remReady = 0;
                    int newNext = remReady >= 3
                        ? 0
                        : (gpusCur > 0 && hasF && pOn
                            ? (next > nowClaim ? next : nowClaim + perCoinCur)
                            : 0);
                    SaveBtcPausedSec(0);
                    SaveBtcState(remReady, newNext);
                    CustomDragState.OnRefreshRequested?.Invoke();
                    Refresh();
                    RefreshCraftsGrid();
                    return;
                }
            }
            _craftsHeader.text = Loc.T("Биткоин ещё синхронизируется с сервером — подождите пару секунд", "Bitcoin is still syncing with server — wait a few seconds");
        }

        private void UpdateGeneratorFuelLabels(EFT.AreaInfo area)
        {
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            double totalFuel = 0;
            if (area.Slots != null && factory != null)
            {
                foreach (var hs in area.Slots)
                {
                    var fi = hs?.Items?.FirstOrDefault();
                    if (fi == null) continue;
                    var it = factory.CreateItem(fi._id, fi._tpl, fi.upd);
                    var res = it?.GetItemComponent<EFT.InventoryLogic.ResourceComponent>();
                    if (res != null) totalFuel += res.Value;
                }
            }
            totalFuel = Math.Max(0, totalFuel - _burnedFuelUnits);
            double burnPerHour = GetFuelBurnPerSecond() * 3600.0;
            var remTime = burnPerHour > 0 ? TimeSpan.FromHours(totalFuel / burnPerHour) : TimeSpan.Zero;
            if (_genFuelText != null)
            {
                string fuelStr = totalFuel > 0.01
                    ? Loc.T($"Топливо: <color=#7CC850>{totalFuel:0.#} ед.</color> (~{(int)remTime.TotalHours:D2}:{remTime.Minutes:D2})", $"Fuel: <color=#7CC850>{totalFuel:0.#} u.</color> (~{(int)remTime.TotalHours:D2}:{remTime.Minutes:D2})")
                    : $"<color=#E05050>{Loc.T("Топлива нет", "No fuel")}</color>";
                _genFuelText.text = $"{Loc.T("Статус:", "Status:")} {(area.Active ? $"<color=#7CC850>{Loc.Eft("on")}</color>" : $"<color=#E05050>{Loc.Eft("off")}</color>")}  |  {fuelStr}";
            }
            if (_genActiveSlotFuelText != null)
            {
                double cur = Math.Max(0, _genActiveSlotBaseFuel - _burnedFuelUnits);
                _genActiveSlotFuelText.text = $"{cur:0.#}/{_genActiveSlotMaxFuel:0}";
            }
        }

        private async System.Threading.Tasks.Task TakeItemFromSlotInternalAsync(
            EFT.AreaInfo area, int slotIdx, int targetX = -1, int targetY = -1, ItemRotation rot = ItemRotation.Horizontal)
        {
            if (_session == null) return;
            string? slotItemId = (area.Slots != null && slotIdx >= 0 && slotIdx < area.Slots.Length)
                ? area.Slots[slotIdx]?.Items?.FirstOrDefault()?._id
                : null;
            var invCtrl = CustomDragState.InvController;
            var stashGrid = invCtrl?.Inventory?.Stash?.Grid;
            var beforeIds = stashGrid != null ? new HashSet<string>(stashGrid.Items.Select(x => x.Id)) : null;

            var tr = await _session.TakeItemsFromAreaSlotsAsync(area.AreaType, new[] { slotIdx });
            if (tr.Succeed)
            {
                if (area.Slots != null && slotIdx >= 0 && slotIdx < area.Slots.Length && area.Slots[slotIdx] != null)
                    area.Slots[slotIdx].Items = Array.Empty<JsonType.FlatItem>();
                if (area.AreaType == EAreaType.Generator)
                {
                    _burnedFuelUnits = 0;
                    GetGeneratorPowerStatus(out bool stillHasFuel, out bool stillOn);
                    if (!stillHasFuel && stillOn)
                    {
                        area.Active = false;
                        _session.ToggleArea(EAreaType.Generator, false);
                    }
                }
                await _session.FlushOperationQueue();

                if (targetX >= 0 && targetY >= 0 && invCtrl != null && stashGrid != null)
                {
                    var taken = (!string.IsNullOrEmpty(slotItemId)
                        ? stashGrid.Items.FirstOrDefault(x => x != null && x.Id == slotItemId)
                        : null) ?? (beforeIds != null ? stashGrid.Items.FirstOrDefault(x => x != null && !beforeIds.Contains(x.Id)) : null);
                    if (taken != null)
                    {
                        var loc = new LocationInGrid(targetX, targetY, rot);
                        if (stashGrid.HasFreeSpace(taken, loc))
                        {
                            var mv = ItemManipulator.Move(taken, stashGrid.CreateItemAddress(loc), invCtrl, true);
                            if (mv.Succeeded) _ = invCtrl.TryRunNetworkTransaction(mv, null);
                        }
                    }
                }

                if (area.AreaType == EAreaType.WaterCollector)
                    SyncWaterCollectorCraftState();
                else if (area.AreaType == EAreaType.BitcoinFarm)
                    RecalculateBtcTimerOnGpuChange(area);
                RefreshZoneControlsPanel(area);
                Refresh();
                RefreshCraftsGrid();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
            else if (_craftsHeader != null)
            {
                _craftsHeader.text = $"{Loc.Eft("Error")}: {tr.Error}";
            }
        }

        private void PutItemInAreaSlot(EFT.AreaInfo area, int slotIdx, Item cap)
        {
            var invCtrl = CustomDragState.InvController;
            if (_session == null || invCtrl == null || cap == null) return;
            var dict = new Dictionary<int, EFT.Hideout.HideoutItemReference>
            {
                [slotIdx] = new EFT.Hideout.HideoutItemReference { Item = cap, Count = 1, RemoveReferenceItem = true }
            };
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var flat = factory?.TreeToFlatItems(new[] { cap });

            // Optimistic immediate UI update for slot icon & generator state
            if (flat != null)
            {
                if (area.Slots == null || slotIdx >= area.Slots.Length)
                {
                    int newLen = Math.Max(slotIdx + 1, area.Slots?.Length ?? 0);
                    var resized = new EFT.Hideout.HideoutSlot[newLen];
                    if (area.Slots != null) Array.Copy(area.Slots, resized, area.Slots.Length);
                    area.Slots = resized;
                }
                area.Slots[slotIdx] ??= new EFT.Hideout.HideoutSlot();
                area.Slots[slotIdx].Items = flat;
            }
            if (area.AreaType == EAreaType.Generator)
            {
                _burnedFuelUnits = 0;
                if (!area.Active)
                {
                    area.Active = true;
                    _session.ToggleArea(EAreaType.Generator, true);
                }
            }
            // Send server request BEFORE removing item from inventory so ItemAddress remains valid during serialization
            _session.PutItemsInAreaSlots(area.AreaType, dict, async () =>
            {
                try
                {
                    if (cap.Parent != null && cap.CurrentAddress?.Container != null)
                    {
                        var rm = ItemManipulator.Remove(cap, invCtrl, false);
                        if (rm.Succeeded) { rm.Value.Execute(); rm.Value.RaiseEvents(invCtrl, EFT.InventoryLogic.CommandStatus.Succeed); }
                    }
                }
                catch { }
                if (area.AreaType == EAreaType.BitcoinFarm || area.AreaType == EAreaType.WaterCollector)
                {
                    string targetTpl = area.AreaType == EAreaType.BitcoinFarm ? BitcoinTpl : SuperwaterTpl;
                    var contScheme = _recipes?.ProductionSchemes?.FirstOrDefault(s =>
                        s != null && s.areaType == (int)area.AreaType && s.endProduct == targetTpl);
                    if (contScheme != null &&
                        (_session.Profile?.Hideout?.Production == null || !_session.Profile.Hideout.Production.ContainsKey(contScheme._id)))
                    {
                        try { _session.StartContinuousProduction(contScheme._id); } catch { }
                    }
                }
                await _session.FlushOperationQueue();
                if (this != null && gameObject != null)
                {
                    if (area.AreaType == EAreaType.BitcoinFarm)
                        RecalculateBtcTimerOnGpuChange(area);
                    SyncProductionsFromProfile();
                    RefreshZoneControlsPanel(area);
                    Refresh();
                    RefreshCraftsGrid();
                    CustomDragState.OnStashRefreshRequested?.Invoke();
                    CustomDragState.OnRefreshRequested?.Invoke();
                }
            });

            if (area.AreaType == EAreaType.WaterCollector)
                SyncWaterCollectorCraftState();
            else if (area.AreaType == EAreaType.BitcoinFarm)
                RecalculateBtcTimerOnGpuChange(area);
            RefreshZoneControlsPanel(area);
            Refresh();
            RefreshCraftsGrid();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private void BuildAreaSlotsRow(EFT.AreaInfo area, float yMin, float yMax, float xMin = 0.02f, float xMax = 0.98f)
        {
            var row = FastMenuWidgets.CreateRect("AreaSlotsRow", _zoneControlsPanel.transform,
                new Vector2(xMin, yMin), new Vector2(xMax, yMax), Color.clear);
            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            int slotCount = area.AreaType switch
            {
                EAreaType.Generator => area.Level <= 1 ? 2 : (area.Level == 2 ? 4 : 6),
                EAreaType.AirFilteringUnit => 3,
                EAreaType.WaterCollector => 1,
                EAreaType.RestSpace => 1,
                EAreaType.CircleOfCultists => 1,
                _ => Math.Max(area.Slots?.Length ?? 0, 1)
            };
            slotCount = Math.Min(slotCount, 8);
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var stash = _session?.Profile?.Inventory?.Stash;
            bool assignedActiveFuelSlot = false;

            for (int i = 0; i < slotCount; i++)
            {
                int slotIdx = i;
                var fi = (area.Slots != null && i < area.Slots.Length) ? area.Slots[i]?.Items?.FirstOrDefault() : null;
                if (fi != null && factory != null)
                {
                    var it = factory.CreateItem(fi._id, fi._tpl, fi.upd);
                    var res = it?.GetItemComponent<EFT.InventoryLogic.ResourceComponent>();
                    var card = FastMenuWidgets.CreatePanel($"Slot_{slotIdx}", row.transform,
                        Vector2.zero, Vector2.one, FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold);

                    if (it != null)
                    {
                        var iconGo = FastMenuWidgets.CreateRect("Icon", card.transform,
                            new Vector2(0.15f, 0.22f), new Vector2(0.85f, 0.80f), Color.white);
                        var img = iconGo.GetComponent<Image>();
                        img.preserveAspect = true;
                        img.raycastTarget = false;
                        CustomDragState.BindItemIcon(img, it);

                        var nameTmp = FastMenuWidgets.CreateText(card.transform, _font, Loc.ItemShortName(it), 12f,
                            new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.98f),
                            TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                        nameTmp.raycastTarget = false;

                        if (res != null)
                        {
                            double shownVal = res.Value;
                            bool isFirstActiveFuel = area.AreaType == EAreaType.Generator && !assignedActiveFuelSlot && res.Value > 0.01;
                            if (isFirstActiveFuel)
                            {
                                assignedActiveFuelSlot = true;
                                _genActiveSlotBaseFuel = res.Value;
                                _genActiveSlotMaxFuel = res.MaxResource;
                                shownVal = Math.Max(0, res.Value - _burnedFuelUnits);
                            }
                            var resTxt = FastMenuWidgets.CreateText(card.transform, _font, $"{shownVal:0.#}/{res.MaxResource:0}", 12f,
                                new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.22f),
                                TextAlignmentOptions.Center, FastMenuWidgets.TextGreen);
                            resTxt.raycastTarget = false;
                            if (isFirstActiveFuel) _genActiveSlotFuelText = resTxt;
                        }
                        else
                        {
                            var subTmp = FastMenuWidgets.CreateText(card.transform, _font, "ЛКМ / перетащите", 12f,
                                new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.22f),
                                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
                            subTmp.raycastTarget = false;
                        }

                        var hover = card.AddComponent<RagfairOfferHover>();
                        hover.Item = it;
                        hover.CanvasRoot = transform.root;
                        hover.Font = _font;

                        var drag = card.AddComponent<HideoutSlotDraggable>();
                        drag.Area = area;
                        drag.SlotIdx = slotIdx;
                        drag.Item = it;
                        drag.CanvasRoot = transform.root;
                        drag.OnTakeRequested = () => _ = TakeItemFromSlotInternalAsync(area, slotIdx);
                    }
                    else
                    {
                        var btn = card.AddComponent<Button>();
                        btn.onClick.AddListener(() => _ = TakeItemFromSlotInternalAsync(area, slotIdx));
                        var occTmp = FastMenuWidgets.CreateText(card.transform, _font, Loc.Eft("EBtrInteractionStatus/BusySlot"), 12f,
                            Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                        occTmp.raycastTarget = false;
                    }
                }
                else
                {
                    var emptyCard = FastMenuWidgets.CreatePanel($"EmptySlot_{slotIdx}", row.transform,
                        Vector2.zero, Vector2.one, FastMenuWidgets.BtnNormal, FastMenuWidgets.BorderOlive);
                    bool hasSlotQuickBuy = area.AreaType == EAreaType.WaterCollector ||
                                           area.AreaType == EAreaType.Generator ||
                                           area.AreaType == EAreaType.AirFilteringUnit ||
                                           area.AreaType == EAreaType.RestSpace ||
                                           area.AreaType == EAreaType.CircleOfCultists;
                    string emptyLabel = area.AreaType == EAreaType.CircleOfCultists
                        ? $"{Loc.Eft("64d0b40fbe2eed70e254e2d4 ShortName")}\n({Loc.T("ЛКМ / перетащите", "LMB / drag")})"
                        : area.AreaType == EAreaType.RestSpace
                            ? Loc.T("Игровой диск\n(ЛКМ / перетащите)", "Game disc\n(LMB / drag)")
                            : hasSlotQuickBuy
                                ? Loc.T($"Слот {i + 1}\n(ЛКМ / перетащите)", $"Slot {i + 1}\n(LMB / drag)")
                                : Loc.T($"Слот {i + 1}\n(перетащите)", $"Slot {i + 1}\n(drag)");
                    var emptyTxt = FastMenuWidgets.CreateText(emptyCard.transform, _font, emptyLabel, 12f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                    emptyTxt.raycastTarget = false;
                    if (hasSlotQuickBuy)
                    {
                        var emptyBtn = emptyCard.AddComponent<Button>();
                        emptyBtn.transition = Selectable.Transition.None;
                        emptyBtn.onClick.AddListener(() =>
                        {
                            if (CustomDragState.DraggedItem != null) return;
                            if (area.AreaType == EAreaType.WaterCollector)
                            {
                                var filter = stash?.GetAllItems()
                                    .FirstOrDefault(it => it != null && it.StringTemplateId == WaterFilterTpl &&
                                        (it.GetItemComponent<EFT.InventoryLogic.ResourceComponent>()?.Value ?? 1f) > 0.01f);
                                if (filter != null)
                                    PutItemInAreaSlot(area, slotIdx, filter);
                                else if (CustomDragState.InvController != null)
                                    CustomMissingBuyWindow.Open(Loc.T("ФИЛЬТР ДЛЯ ВОДЫ", "WATER FILTER"), new[] { (WaterFilterTpl, 1) },
                                        CustomDragState.InvController, transform.root, _font,
                                        bought =>
                                        {
                                            if (bought.TryGetValue(WaterFilterTpl, out var list) && list.Count > 0)
                                                PutItemInAreaSlot(area, slotIdx, list[0]);
                                            else
                                            {
                                                _craftsHeader.text = Loc.T("Не хватает предмета: Фильтр для воды (1 шт.)", "Missing item: Water filter (x1)");
                                                FastMenuUI.ShowBottomRightToast(Loc.T("Не хватает предмета: Фильтр для воды (1 шт.)", "Missing item: Water filter (x1)"));
                                            }
                                            return System.Threading.Tasks.Task.CompletedTask;
                                        });
                            }
                            else if (area.AreaType == EAreaType.AirFilteringUnit)
                            {
                                const string airFilterTpl = "5d1b2f3f86f774252167a52c";
                                var filter = stash?.GetAllItems()
                                    .FirstOrDefault(it => it != null && it.StringTemplateId == airFilterTpl &&
                                        (it.GetItemComponent<EFT.InventoryLogic.ResourceComponent>()?.Value ?? 1f) > 0.01f);
                                if (filter != null)
                                    PutItemInAreaSlot(area, slotIdx, filter);
                                else if (CustomDragState.InvController != null)
                                    CustomMissingBuyWindow.Open(Loc.T("ВОЗДУШНЫЙ ФИЛЬТР", "AIR FILTER"), new[] { (airFilterTpl, 1) },
                                        CustomDragState.InvController, transform.root, _font,
                                        bought =>
                                        {
                                            if (bought.TryGetValue(airFilterTpl, out var list) && list.Count > 0)
                                                PutItemInAreaSlot(area, slotIdx, list[0]);
                                            else
                                            {
                                                _craftsHeader.text = Loc.T("Не хватает предмета: Воздушный фильтр (1 шт.)", "Missing item: Air filter (x1)");
                                                FastMenuUI.ShowBottomRightToast(Loc.T("Не хватает предмета: Воздушный фильтр (1 шт.)", "Missing item: Air filter (x1)"));
                                            }
                                            return System.Threading.Tasks.Task.CompletedTask;
                                        });
                            }
                            else if (area.AreaType == EAreaType.RestSpace)
                            {
                                const string diskTpl1 = "68406efe068a2d99940c1ce3";
                                var disk = CollectAvailableCraftItems(CustomDragState.InvController, _session, null)
                                    .FirstOrDefault(it => IsSlotItemMatch(EAreaType.RestSpace, it, stash) && it.Parent?.Container != null);
                                if (disk != null)
                                    PutItemInAreaSlot(area, slotIdx, disk);
                                else if (CustomDragState.InvController != null)
                                    CustomMissingBuyWindow.Open(Loc.T("ИГРОВОЙ ДИСК (ЗОНА ОТДЫХА)", "GAME DISC (REST SPACE)"), new[] { (diskTpl1, 1) },
                                        CustomDragState.InvController, transform.root, _font,
                                        bought =>
                                        {
                                            var firstDisk = bought.Values.SelectMany(v => v).FirstOrDefault();
                                            if (firstDisk != null)
                                                PutItemInAreaSlot(area, slotIdx, firstDisk);
                                            return System.Threading.Tasks.Task.CompletedTask;
                                        });
                            }
                            else if (area.AreaType == EAreaType.CircleOfCultists)
                            {
                                const string amuletTpl = "64d0b40fbe2eed70e254e2d4";
                                var amulet = CollectAvailableCraftItems(CustomDragState.InvController, _session, null)
                                    .FirstOrDefault(it => it.StringTemplateId == amuletTpl && it.Parent?.Container != null);
                                if (amulet != null)
                                    PutItemInAreaSlot(area, slotIdx, amulet);
                                else
                                    FastMenuUI.ShowBottomRightToast(Loc.T("В схроне нет Священного амулета сектантов", "No Sacred Amulet of Cultists in stash"));
                            }
                            else
                            {
                                const string fuelTpl = "5d1b36a186f7742523398433";
                                const string blueFuelTpl = "5d1b371186f774253763a656";
                                var fuel = CollectAvailableCraftItems(CustomDragState.InvController, _session, null)
                                    .FirstOrDefault(it => it.Parent?.Container != null &&
                                        (it.StringTemplateId == fuelTpl || it.StringTemplateId == blueFuelTpl) &&
                                        (it.GetItemComponent<EFT.InventoryLogic.ResourceComponent>()?.Value ?? 1f) > 0.01f);
                                if (fuel != null)
                                    PutItemInAreaSlot(area, slotIdx, fuel);
                                else if (CustomDragState.InvController != null)
                                    CustomMissingBuyWindow.Open(Loc.T("ТОПЛИВО ДЛЯ ГЕНЕРАТОРА", "GENERATOR FUEL"), new[] { (fuelTpl, 1) },
                                        CustomDragState.InvController, transform.root, _font,
                                        bought =>
                                        {
                                            if (bought.TryGetValue(fuelTpl, out var list) && list.Count > 0)
                                                PutItemInAreaSlot(area, slotIdx, list[0]);
                                            else
                                            {
                                                _craftsHeader.text = Loc.T("Не хватает предмета: Топливо (1 шт.)", "Missing item: Fuel (x1)");
                                                FastMenuUI.ShowBottomRightToast(Loc.T("Не хватает предмета: Топливо (1 шт.)", "Missing item: Fuel (x1)"));
                                            }
                                            return System.Threading.Tasks.Task.CompletedTask;
                                        });
                            }
                        });
                    }
                    emptyCard.AddComponent<CustomDropZone>().OnDropAction = _ =>
                    {
                        var dragged = CustomDragState.DraggedItem;
                        if (dragged == null || !IsSlotItemMatch(area.AreaType, dragged, stash)) return;
                        CustomDragState.EndDrag();
                        PutItemInAreaSlot(area, slotIdx, dragged);
                    };
                }
            }
        }

        private async System.Threading.Tasks.Task StartScavCaseAsync(
            EFT.Hideout.ScavCaseScheme scheme,
            Dictionary<string, List<Item>>? preferredByTpl = null)
        {
            if (_session == null || scheme == null) return;
            try
            {
                await CustomDragState.WaitPendingTransactionsAsync();
                await _session.FlushOperationQueue();

                var invCtrl = CustomDragState.InvController;
                var mainStashGrid = invCtrl?.Inventory?.Stash?.Grid;
                var sortTable = invCtrl?.Inventory?.SortingTable;
                if (invCtrl != null && mainStashGrid != null && sortTable != null)
                {
                    bool movedSort = false;
                    foreach (var stIt in sortTable.GetAllItems().Where(x => x != null && !ReferenceEquals(x, sortTable)).ToList())
                    {
                        var loc = mainStashGrid.FindFreeSpace(stIt);
                        if (loc == null) continue;
                        var mv = ItemManipulator.Move(stIt, mainStashGrid.CreateItemAddress(loc), invCtrl, true);
                        if (mv.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(mv, null);
                            movedSort = true;
                        }
                    }
                    if (movedSort)
                        await _session.FlushOperationQueue();
                }

                var stashItems = CollectAvailableCraftItems(invCtrl, _session, preferredByTpl);
                var handover = new List<JsonType.ItemToHandover>();
                var usedCountsById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                if (scheme.requirements != null)
                {
                    foreach (var req in scheme.requirements.OfType<EFT.Hideout.ItemRequirement>())
                    {
                        int rem = Math.Max(1, req.IntCount);
                        foreach (var it in stashItems.Where(i => string.Equals(i.StringTemplateId, req.TemplateId, StringComparison.OrdinalIgnoreCase)))
                        {
                            int totalStack = it.StackMaxSize > 1 ? it.StackObjectsCount : Math.Max(1, it.StackObjectsCount);
                            int alreadyUsed = usedCountsById.TryGetValue(it.Id, out int u) ? u : 0;
                            int avail = totalStack - alreadyUsed;
                            int take = Math.Min(rem, avail);
                            if (take <= 0) continue;
                            usedCountsById[it.Id] = alreadyUsed + take;
                            handover.Add(new JsonType.ItemToHandover(it, take));
                            rem -= take;
                            if (rem <= 0) break;
                        }
                        if (rem > 0)
                        {
                            FastMenuUI.ShowBottomRightToast("Недостаточно ресурсов для запуска Ящика диких");
                            if (_craftsHeader != null) _craftsHeader.text = "Недостаточно ресурсов для запуска Ящика диких";
                            return;
                        }
                    }
                }

                var res = await _session.StartScavCaseProduction(scheme._id, handover, Array.Empty<JsonType.ItemToHandover>());
                if (res.Succeed)
                {
                    await _session.FlushOperationQueue();
                    SafeConsumeLocalHandoverItems(invCtrl, handover, stashItems);

                    int nowSec = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    int prodSec = (int)Math.Max(1f, scheme.productionTime);
                    var prods = _session.Profile?.Hideout?.Production;
                    if (prods != null && prods.TryGetValue(scheme._id, out var existingPd) && existingPd != null && existingPd.ProductionTime > 0)
                    {
                        prodSec = existingPd.ProductionTime;
                    }

                    int endUnix = nowSec + prodSec;
                    _pendingScavCaseRewards.Clear();
                    _scavRevealFailedKey = "";
                    _fetchingScavRewards = false;

                    _activeCrafts[scheme._id] = endUnix;
                    SaveActiveCrafts();
                    SaveScavCaseState(scheme._id, endUnix);

                    if (prods != null)
                    {
                        prods[scheme._id] = new EFT.Hideout.ProductionData
                        {
                            RecipeId = scheme._id,
                            StartTimestamp = nowSec,
                            ProductionTime = prodSec,
                            Progress = 0f,
                            InProgress = true
                        };
                    }

                    if (_craftsHeader != null) _craftsHeader.text = Loc.Eft("ScavCase");
                    FastMenuUI.ShowBottomRightToast(Loc.Eft("hideout_area_14_name"));
                    CustomDragState.OnRefreshRequested?.Invoke();
                    Refresh();
                    RefreshCraftsGrid();
                }
                else
                {
                    string scavErr = $"{Loc.Eft("Error")} ({Loc.Eft("hideout_area_14_name")}): {res.Error}";
                    FastMenuUI.ShowBottomRightToast(scavErr);
                    if (_craftsHeader != null) _craftsHeader.text = scavErr;
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] StartScavCaseProduction({scheme._id}) failed: {res.Error}");
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] StartScavCaseAsync exception: {ex}");
                FastMenuUI.ShowBottomRightToast($"{Loc.Eft("Error")} ({Loc.Eft("hideout_area_14_name")}): {ex.Message}");
            }
        }

        private async void StartGymQte()
        {
            var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
            if (hc != null && hc.HasSevereMusclePainEffect())
            {
                if (_gymStatusTxt != null)
                    _gymStatusTxt.text = Loc.T($"{Loc.Eft("SevereMusclePain")} — тренировка недоступна!", $"{Loc.Eft("SevereMusclePain")} — workout unavailable!");
                return;
            }
            _gymResults.Clear();
            _gymRound = 0;
            _gymQteId = "";
            _gymEvents = null;
            if (_gymStatusTxt != null) _gymStatusTxt.text = Loc.T("Загрузка тренировки...", "Loading workout...");

            if (_session != null)
            {
                try
                {
                    var qtes = await _session.GetAreasQte();
                    var first = qtes?.FirstOrDefault();
                    if (first != null)
                    {
                        _gymQteId = first.Id ?? "";
                        if (first.QuickTimeEvents != null && first.QuickTimeEvents.Length > 0)
                            _gymEvents = first.QuickTimeEvents;
                    }
                }
                catch { }
            }

            if (_gymEvents == null || _gymEvents.Length == 0)
            {
                var fallback = new EFT.Hideout.QuickTimeEvent[15];
                for (int i = 0; i < fallback.Length; i++)
                {
                    float half = Mathf.Max(0.04f, 0.14f - i * 0.0065f);
                    float center = 0.65f;
                    fallback[i] = new EFT.Hideout.QuickTimeEvent(
                        EFT.Hideout.EQteType.ShrinkingCircle,
                        Vector2.zero,
                        0.35f,
                        0.2f,
                        1.0f + i * 0.08f,
                        new Vector2(center - half, center + half),
                        KeyCode.Space);
                }
                _gymEvents = fallback;
            }

            _gymQteActive = true;
            SetupGymRound();
        }

        private void SetupGymRound()
        {
            if (_gymEvents == null || _gymRound >= _gymEvents.Length) return;
            var ev = _gymEvents[_gymRound];
            _gymCursor = 0f;
            _gymDelayTimer = Math.Max(0.1f, ev.StartDelay);
            float rawMin = Mathf.Clamp01(Math.Min(ev.SuccessRange.x, ev.SuccessRange.y));
            float rawMax = Mathf.Clamp01(Math.Max(ev.SuccessRange.x, ev.SuccessRange.y));
            if (rawMax - rawMin < 0.02f) { rawMin = 0.25f; rawMax = 0.35f; }
            float minR = 1f - rawMax;
            float maxR = 1f - rawMin;
            if (_gymTargetZoneRt != null)
            {
                _gymTargetZoneRt.anchorMin = new Vector2(minR, 0f);
                _gymTargetZoneRt.anchorMax = new Vector2(maxR, 1f);
            }
            if (_gymCursorRt != null)
            {
                _gymCursorRt.anchorMin = new Vector2(0f, 0f);
                _gymCursorRt.anchorMax = new Vector2(0.024f, 1f);
            }
            if (_gymStatusTxt != null)
                _gymStatusTxt.text = Loc.T($"Подход {_gymRound + 1}/{_gymEvents.Length} — Жмите ПРОБЕЛ в зелёной зоне!", $"Set {_gymRound + 1}/{_gymEvents.Length} — Press SPACE in the green zone!");
        }

        private void HitGymQte()
        {
            if (!_gymQteActive || _gymEvents == null || _gymRound >= _gymEvents.Length) return;
            var ev = _gymEvents[_gymRound];
            float rawMin = Mathf.Clamp01(Math.Min(ev.SuccessRange.x, ev.SuccessRange.y));
            float rawMax = Mathf.Clamp01(Math.Max(ev.SuccessRange.x, ev.SuccessRange.y));
            if (rawMax - rawMin < 0.02f) { rawMin = 0.25f; rawMax = 0.35f; }
            float minR = 1f - rawMax;
            float maxR = 1f - rawMin;
            bool hit = _gymCursor >= minR && _gymCursor <= maxR;
            RecordGymRoundResult(hit);
        }

        private async void RecordGymRoundResult(bool hit)
        {
            if (!_gymQteActive || _gymEvents == null) return;
            _gymResults.Add(hit);
            _gymRound++;
            if (_gymRound >= _gymEvents.Length)
            {
                _gymQteActive = false;
                int hits = _gymResults.Count(x => x);
                if (_gymStatusTxt != null) _gymStatusTxt.text = Loc.T($"Тренировка завершена! Попаданий: {hits}/{_gymEvents.Length}", $"Workout finished! Hits: {hits}/{_gymEvents.Length}");
                if (_session != null)
                {
                    try
                    {
                        string accId = _session.Profile?.AccountId ?? "";
                        _session.WorkoutEnded(_gymResults, _gymQteId, accId, null);
                        await _session.FlushOperationQueue();
                    }
                    catch { }
                }
                var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
                if (hc != null && !hc.HasSevereMusclePainEffect())
                {
                    try { hc.CreateMusclePainEffect(86400f); } catch { }
                }
                var gymArea = _session?.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.Gym);
                if (gymArea != null) RefreshZoneControlsPanel(gymArea);
            }
            else
            {
                SetupGymRound();
                if (_gymStatusTxt != null)
                    _gymStatusTxt.text = $"Подход {_gymRound + 1}/{_gymEvents.Length} (посл.: {(hit ? "ПОПАЛ!" : "МИМО")})";
            }
        }

        private string GetCraftHistoryPath()
        {
            string pid = _session?.Profile?.Id ?? "default";
            return System.IO.Path.Combine(BepInEx.Paths.ConfigPath, $"FastMenu_hideout_history_{pid}.json");
        }

        private List<CraftHistoryEntry> LoadCraftHistory()
        {
            try
            {
                string path = GetCraftHistoryPath();
                if (!System.IO.File.Exists(path)) return new List<CraftHistoryEntry>();
                return Newtonsoft.Json.JsonConvert.DeserializeObject<List<CraftHistoryEntry>>(System.IO.File.ReadAllText(path))
                    ?? new List<CraftHistoryEntry>();
            }
            catch
            {
                return new List<CraftHistoryEntry>();
            }
        }

        private void SaveCraftHistory(List<CraftHistoryEntry> list)
        {
            try
            {
                System.IO.File.WriteAllText(GetCraftHistoryPath(), Newtonsoft.Json.JsonConvert.SerializeObject(list));
            }
            catch { }
        }

        private void RecordCraftHistory(EFT.Hideout.ProductionScheme? scheme, string? itemName)
        {
            if (scheme == null || string.IsNullOrEmpty(scheme._id)) return;
            if (scheme.areaType == (int)EAreaType.WaterCollector) return;
            if (scheme.requirements == null || !scheme.requirements.OfType<EFT.Hideout.ItemRequirement>().Any()) return;
            try
            {
                var list = LoadCraftHistory();
                list.RemoveAll(e => e.AreaType == scheme.areaType);
                list.Add(new CraftHistoryEntry
                {
                    AreaType = scheme.areaType,
                    SchemeId = scheme._id,
                    EndProductTpl = scheme.endProduct,
                    ItemName = !string.IsNullOrEmpty(itemName) ? itemName : scheme.endProduct,
                    AreaName = GetAreaNameRu((EAreaType)scheme.areaType)
                });
                SaveCraftHistory(list);
            }
            catch { }
        }

        private static Item? CreateEndProductItem(EFT.ItemFactory? factory, string? tpl)
        {
            if (factory == null || string.IsNullOrEmpty(tpl)) return null;
            return factory.GetPresetItem(tpl) ?? factory.CreateItem(MongoID.Generate(), tpl, null);
        }

        private async System.Threading.Tasks.Task CollectAllFinishedCraftsAsync()
        {
            if (_session == null) return;
            int collected = 0;
            var (scState, _, scKey) = GetScavCaseProductionState();
            if (scState == 2 && !string.IsNullOrEmpty(scKey))
            {
                if (scKey != "revealed")
                    await RevealScavCaseRewardsAsync(scKey);
                if (_pendingScavCaseRewards.Count > 0)
                {
                    _pendingScavCaseRewards.Clear();
                    SaveScavCaseState("", 0);
                    collected++;
                }
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var readyIds = _activeCrafts.Where(kv => now >= kv.Value).Select(kv => kv.Key).ToList();
            if (readyIds.Count == 0 && collected == 0)
            {
                _craftsHeader.text = Loc.T("Нет готовых предметов для сбора", "No finished items to collect");
                return;
            }

            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            foreach (var schemeId in readyIds)
            {
                var scheme = _recipes?.ProductionSchemes?.FirstOrDefault(s => s != null && s._id == schemeId);
                Item? endItem = CreateEndProductItem(factory, scheme?.endProduct);
                if (endItem == null) continue;
                bool ok = await CollectCraftAsync(schemeId, endItem, -1, -1, ItemRotation.Horizontal);
                if (ok) collected++;
            }
            _craftsHeader.text = collected > 0
                ? Loc.T($"Забрано готовых крафтов: {collected}", $"Collected finished crafts: {collected}")
                : Loc.T("Не удалось забрать готовые крафты", "Failed to collect finished crafts");
            Refresh();
        }

        private void OpenRepeatCraftPopup()
        {
            var rawHistory = LoadCraftHistory();
            var history = rawHistory.Where(e =>
            {
                if (e.AreaType == (int)EAreaType.WaterCollector) return false;
                var sch = _recipes?.ProductionSchemes?.FirstOrDefault(s => s != null && s._id == e.SchemeId);
                return sch?.requirements != null && sch.requirements.OfType<EFT.Hideout.ItemRequirement>().Any();
            }).ToList();

            if (history.Count == 0)
            {
                _craftsHeader.text = Loc.T("История крафта за обмен пуста — сначала скрафтите предметы", "Craft history is empty — craft items first");
                return;
            }

            if (_repeatPopup != null) Destroy(_repeatPopup);
            _repeatPopup = FastMenuWidgets.CreatePanel("RepeatCraftPopup", transform,
                new Vector2(0.20f, 0.16f), new Vector2(0.80f, 0.84f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(_repeatPopup.transform, _font, Loc.T("ПОВТОРИТЬ КРАФТ ПО КОМНАТАМ", "REPEAT CRAFT BY ZONE"), 14f,
                new Vector2(0.03f, 0.90f), new Vector2(0.88f, 0.98f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(_repeatPopup.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, Color.white, () => { Destroy(_repeatPopup); _repeatPopup = null; });
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.92f, 0.91f);
            crt.anchorMax = new Vector2(0.98f, 0.98f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            var (scrollGo, listContent) = FastMenuWidgets.CreateVerticalScroll(_repeatPopup.transform, "RepeatCraftScroll");
            var scrt = scrollGo.GetComponent<RectTransform>();
            scrt.anchorMin = new Vector2(0.02f, 0.14f);
            scrt.anchorMax = new Vector2(0.98f, 0.88f);
            scrt.offsetMin = Vector2.zero;
            scrt.offsetMax = Vector2.zero;
            listContent.offsetMin = Vector2.zero;
            listContent.offsetMax = Vector2.zero;

            var vlg = listContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            listContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var selections = new Dictionary<string, bool>();
            foreach (var entry in history)
            {
                bool isBusy = _recipes?.ProductionSchemes?.Any(s => s != null && s.areaType == entry.AreaType && _activeCrafts.ContainsKey(s._id)) == true;
                selections[entry.SchemeId] = !isBusy;

                var row = FastMenuWidgets.CreatePanel($"RepeatRow_{entry.AreaType}", listContent,
                    Vector2.zero, Vector2.one, new Color(0.08f, 0.085f, 0.095f, 1f), FastMenuWidgets.BorderOlive);
                var rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 40f;
                rle.minHeight = 40f;

                var chkBtn = FastMenuWidgets.CreateButton(row.transform, _font, selections[entry.SchemeId] ? "✓" : "", 14f,
                    selections[entry.SchemeId] ? new Color(0.18f, 0.38f, 0.18f, 1f) : FastMenuWidgets.BtnNormal,
                    FastMenuWidgets.TextGreen, null);
                var chrt = chkBtn.GetComponent<RectTransform>();
                chrt.anchorMin = new Vector2(0.015f, 0.15f);
                chrt.anchorMax = new Vector2(0.075f, 0.85f);
                chrt.offsetMin = Vector2.zero;
                chrt.offsetMax = Vector2.zero;
                var chkTxt = chkBtn.GetComponentInChildren<TextMeshProUGUI>();
                var chkImg = chkBtn.GetComponent<Image>();
                string capId = entry.SchemeId;
                chkBtn.onClick.AddListener(() =>
                {
                    selections[capId] = !selections[capId];
                    bool on = selections[capId];
                    if (chkTxt != null) chkTxt.text = on ? "✓" : "";
                    if (chkImg != null) chkImg.color = on ? new Color(0.18f, 0.38f, 0.18f, 1f) : FastMenuWidgets.BtnNormal;
                });

                string statusSuffix = isBusy ? $"  <color=#E0C060>({Loc.T("уже крафтится", "already crafting")})</color>" : "";
                FastMenuWidgets.CreateText(row.transform, _font,
                    $"<color=#E0C060>[{entry.AreaName}]</color>  {entry.ItemName}{statusSuffix}", 12.5f,
                    new Vector2(0.095f, 0.05f), new Vector2(0.98f, 0.95f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            }

            var craftAllBtn = FastMenuWidgets.CreateButton(_repeatPopup.transform, _font, Loc.T("СКРАФТИТЬ", "CRAFT"), 14f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                {
                    if (_repeatPopup != null) { Destroy(_repeatPopup); _repeatPopup = null; }
                    int started = 0;
                    var startedSchemeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in history)
                    {
                        if (!selections.TryGetValue(entry.SchemeId, out bool want) || !want) continue;
                        var scheme = _recipes?.ProductionSchemes?.FirstOrDefault(s => s != null && s._id == entry.SchemeId);
                        if (scheme == null) continue;
                        bool busy = _recipes?.ProductionSchemes?.Any(s => s != null && s.areaType == scheme.areaType && _activeCrafts.ContainsKey(s._id)) == true;
                        if (busy) continue;
                        bool ok = await StartCraftWithAutoBuyAsync(scheme, entry.ItemName, waitForPopup: true);
                        if (ok)
                        {
                            started++;
                            startedSchemeIds.Add(entry.SchemeId);
                        }
                    }
                    if (startedSchemeIds.Count > 0)
                    {
                        var updatedHistory = LoadCraftHistory()
                            .Where(e => !startedSchemeIds.Contains(e.SchemeId) && e.AreaType != (int)EAreaType.WaterCollector)
                            .ToList();
                        SaveCraftHistory(updatedHistory);
                    }
                    _craftsHeader.text = started > 0
                        ? Loc.T($"Запущено крафтов: {started}", $"Started crafts: {started}")
                        : Loc.T("Не удалось запустить выбранные крафты", "Failed to start selected crafts");
                    Refresh();
                    if (LoadCraftHistory().Any(e => e.AreaType != (int)EAreaType.WaterCollector &&
                        _recipes?.ProductionSchemes?.Any(s => s != null && s._id == e.SchemeId && s.requirements != null && s.requirements.OfType<EFT.Hideout.ItemRequirement>().Any()) == true))
                    {
                        OpenRepeatCraftPopup();
                    }
                });
            var cbrt = craftAllBtn.GetComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0.30f, 0.025f);
            cbrt.anchorMax = new Vector2(0.70f, 0.115f);
            cbrt.offsetMin = Vector2.zero;
            cbrt.offsetMax = Vector2.zero;
        }

        private static readonly HashSet<string> _claimingCrafts = new();

        private async System.Threading.Tasks.Task<bool> CollectCraftAsync(string schemeId, Item endItem, int targetX, int targetY, ItemRotation rot)
        {
            if (_session == null || string.IsNullOrEmpty(schemeId)) return false;
            var invController = CustomDragState.InvController;
            var stashGrid = invController?.Inventory?.Stash?.Grid;
            if (invController == null || stashGrid == null) return false;
            if (!_claimingCrafts.Add(schemeId)) return false;

            EFT.Hideout.ProductionData? prodData = null;
            _session.Profile?.Hideout?.Production?.TryGetValue(schemeId, out prodData);
            var realProducts = prodData?.Products;
            bool hasReadyProducts = realProducts != null && realProducts.Length > 0;

            if (!hasReadyProducts && (!_activeCrafts.TryGetValue(schemeId, out int cu) || DateTimeOffset.UtcNow.ToUnixTimeSeconds() < cu))
            {
                _claimingCrafts.Remove(schemeId);
                return false;
            }

            if (targetX >= 0 && targetY >= 0 && !stashGrid.HasFreeSpace(endItem, new LocationInGrid(targetX, targetY, rot)))
            {
                _craftsHeader.text = Loc.T("Нет места в выбранной ячейке схрона", "No space in selected stash cell");
                _claimingCrafts.Remove(schemeId);
                return false;
            }

            try
            {
                var beforeIds = new HashSet<string>(stashGrid.Items.Select(x => x.Id));

                var res = await _session.TakeHideoutProduction(schemeId);
                if (res.Failed)
                {
                    _craftsHeader.text = Loc.T($"Ошибка получения крафта: {res.Error}", $"Failed to collect craft: {res.Error}");
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] TakeHideoutProduction({schemeId}) failed: {res.Error}");
                    return false;
                }

                await System.Threading.Tasks.Task.Delay(120);

                var added = stashGrid.Items.Where(x => !beforeIds.Contains(x.Id)).ToList();
                if (added.Count == 0)
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    if (factory != null)
                    {
                        bool firstPlaced = false;
                        if (realProducts != null && realProducts.Length > 0)
                        {
                            foreach (var fi in realProducts)
                            {
                                if (fi == null || fi.parentId.HasValue) continue;
                                var created = factory.CreateItem(fi._id, fi._tpl, null);
                                if (created == null) continue;
                                ItemAddress? addr = null;
                                if (targetX >= 0 && targetY >= 0)
                                {
                                    if (!firstPlaced && stashGrid.HasFreeSpace(created, new LocationInGrid(targetX, targetY, rot)))
                                    {
                                        addr = stashGrid.CreateItemAddress(new LocationInGrid(targetX, targetY, rot));
                                    }
                                    else
                                    {
                                        LocationInGrid? nearLoc = null;
                                        int bestDist = int.MaxValue;
                                        int minY = Math.Max(0, targetY - 6);
                                        int maxY = Math.Min(stashGrid.GridHeight - 1, targetY + 6);
                                        int minX = Math.Max(0, targetX - 6);
                                        int maxX = Math.Min(stashGrid.GridWidth - 1, targetX + 6);
                                        for (int cy = minY; cy <= maxY; cy++)
                                        {
                                            for (int cx = minX; cx <= maxX; cx++)
                                            {
                                                var l = new LocationInGrid(cx, cy, rot);
                                                if (!stashGrid.HasFreeSpace(created, l)) continue;
                                                int d = (cx - targetX) * (cx - targetX) + (cy - targetY) * (cy - targetY);
                                                if (d < bestDist) { bestDist = d; nearLoc = l; }
                                            }
                                        }
                                        if (nearLoc != null)
                                            addr = stashGrid.CreateItemAddress(nearLoc);
                                    }
                                }
                                if (addr == null && stashGrid.TryFindLocationForItem(created, out var autoAddr))
                                    addr = autoAddr;
                                if (addr != null)
                                {
                                    var addRes = ItemManipulator.Add(created, addr, invController, true);
                                    if (addRes.Succeeded)
                                    {
                                        addRes.Value.Execute();
                                        addRes.Value.RaiseEvents(invController, EFT.InventoryLogic.CommandStatus.Succeed);
                                        added.Add(created);
                                        firstPlaced = true;
                                    }
                                }
                            }
                        }
                        else if (endItem != null)
                        {
                            ItemAddress? addr = (targetX >= 0 && targetY >= 0 && stashGrid.HasFreeSpace(endItem, new LocationInGrid(targetX, targetY, rot)))
                                ? stashGrid.CreateItemAddress(new LocationInGrid(targetX, targetY, rot))
                                : (stashGrid.TryFindLocationForItem(endItem, out var autoAddr) ? autoAddr : null);
                            if (addr != null)
                            {
                                var addRes = ItemManipulator.Add(endItem, addr, invController, true);
                                if (addRes.Succeeded)
                                {
                                    addRes.Value.Execute();
                                    addRes.Value.RaiseEvents(invController, EFT.InventoryLogic.CommandStatus.Succeed);
                                    added.Add(endItem);
                                }
                            }
                        }
                    }
                }
                else if (added.Count > 0 && targetX >= 0 && targetY >= 0)
                {
                    await CustomDragState.PlaceItemsAroundCellAsync(invController, stashGrid, added, targetX, targetY, rot);
                }

                await _session.FlushOperationQueue();

                foreach (var addedItem in added)
                {
                    if (addedItem == null) continue;
                    addedItem.SpawnedInSession = true;
                    foreach (var sub in addedItem.GetAllItems())
                    {
                        if (sub != null) sub.SpawnedInSession = true;
                    }
                }

                _activeCrafts.Remove(schemeId);
                SaveActiveCrafts();
                _craftTileTimers.Remove(schemeId);
                if (_areaRowCraftLabels.TryGetValue(schemeId, out var rowCraftInfo))
                {
                    if (rowCraftInfo.Label != null) rowCraftInfo.Label.text = "";
                    _areaRowCraftLabels.Remove(schemeId);
                }
                _session.Profile?.Hideout?.Production?.Remove(schemeId);
                var schemeObj = _recipes?.ProductionSchemes?.FirstOrDefault(s => s != null && s._id == schemeId);
                if (_recipes?.ScavCaseSchemes?.Any(s => s != null && s._id == schemeId) == true)
                    SaveScavCaseState("", 0);
                if (schemeObj?.endProduct == SuperwaterTpl)
                {
                    SaveWaterCompleteUnix(0);
                    SaveWaterPausedSec(0);
                    SaveWaterElapsedSec(0);
                }
                RecordCraftHistory(schemeObj, Loc.ItemShortName(endItem));
                _craftsHeader.text = Loc.T($"Получено: {Loc.ItemShortName(endItem)}", $"Received: {Loc.ItemShortName(endItem)}");
                CustomDragState.OnRefreshRequested?.Invoke();
                Refresh();
                RefreshCraftsGrid();
                return true;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] CollectCraftAsync error: {ex}");
                return false;
            }
            finally
            {
                _claimingCrafts.Remove(schemeId);
            }
        }

        private async void ShowUpgradeConfirm(EFT.AreaInfo area)
        {
            if (_session == null) return;
            int nextLv = area.Level + 1;

            var stash = _session.Profile?.Inventory?.Stash;
            var stashItems = stash?.GetAllItems().Where(i => i != null).ToList() ?? new List<Item>();

            // Check non-item requirements (areas, traders, skills, quests)
            if (_stageAreaReqs.TryGetValue((area.Type, nextLv), out var areaReqs))
            {
                var curAreas = _session.GetHideoutAreasInfo();
                foreach (var (reqArea, reqLv) in areaReqs)
                {
                    int curLv = curAreas?.FirstOrDefault(a => a != null && a.AreaType == reqArea)?.Level ?? 0;
                    if (curLv < reqLv)
                    {
                        _craftsHeader.text = Loc.T($"Требуется: {GetAreaNameRu(reqArea)} Ур. {reqLv} (сейчас {curLv})", $"Required: {GetAreaNameRu(reqArea)} Lv. {reqLv} (now {curLv})");
                        return;
                    }
                }
            }
            if (_stageTraderReqs.TryGetValue((area.Type, nextLv), out var traderReqs))
            {
                foreach (var (tid, reqLl, unlockOnly) in traderReqs)
                {
                    var tr = _session.Traders?.FirstOrDefault(t => t != null && t.Id == tid);
                    string tName = Loc.TraderName(tr, tid);
                    if (unlockOnly && (tr == null || (tr.Info != null && !tr.Info.Unlocked)))
                    {
                        _craftsHeader.text = Loc.T($"Требуется открыть торговца: {tName}", $"Trader unlock required: {tName}");
                        return;
                    }
                    if (!unlockOnly && (tr == null || tr.LoyaltyLevel < reqLl))
                    {
                        _craftsHeader.text = Loc.T($"Требуется {tName} Лояльность Ур. {reqLl}", $"Required: {tName} Loyalty Lv. {reqLl}");
                        return;
                    }
                }
            }
            if (_stageSkillReqs.TryGetValue((area.Type, nextLv), out var skillReqs))
            {
                var skills = _session.Profile?.Skills?.Skills;
                foreach (var (skName, reqLv) in skillReqs)
                {
                    var sk = skills?.FirstOrDefault(s => s != null && string.Equals(s.Id.ToString(), skName, StringComparison.OrdinalIgnoreCase));
                    if ((sk?.Level ?? 0) < reqLv)
                    {
                        _craftsHeader.text = Loc.T($"Требуется навык {GetSkillNameRu(skName)} Ур. {reqLv}", $"Required skill: {GetSkillNameRu(skName)} Lv. {reqLv}");
                        return;
                    }
                }
            }
            if (_stageQuestReqs.TryGetValue((area.Type, nextLv), out var questReqs))
            {
                var qData = _session.Profile?.QuestsData;
                foreach (var qid in questReqs)
                {
                    if (qData == null || !qData.Any(q => q != null && q.Id == qid && q.Status == EQuestStatus.Success))
                    {
                        _craftsHeader.text = Loc.T($"Требуется завершить квест: {qid}", $"Required quest: {qid}");
                        return;
                    }
                }
            }

            int dur = _stageBuildTime.TryGetValue((area.Type, nextLv), out int st) ? st : 0;
            var allItems = new List<(string TemplateId, int NeedCount)>();
            if (_stageItemReqs.TryGetValue((area.Type, nextLv), out var itemReqs) && itemReqs.Count > 0)
            {
                foreach (var (tplId, need, _) in itemReqs)
                {
                    if (need > 0) allItems.Add((tplId, need));
                }
            }

            if (allItems.Count > 0)
            {
                var invController = CustomDragState.InvController;
                if (invController == null) return;
                var canvasRoot = GetComponentInParent<Canvas>()?.transform ?? transform;
                CustomMissingBuyWindow.Open(
                    Loc.T($"ПОСТРОИТЬ: {GetAreaNameRu(area.AreaType)} УР. {nextLv}", $"BUILD: {GetAreaNameRu(area.AreaType)} LV. {nextLv}"),
                    allItems,
                    invController,
                    canvasRoot,
                    _font,
                    async purchasedByTpl =>
                    {
                        await ExecuteAreaUpgradeAsync(area, nextLv, dur, purchasedByTpl);
                        Refresh();
                    },
                    actionLabel: Loc.Eft("Construct"));
                return;
            }

            await ExecuteAreaUpgradeAsync(area, nextLv, dur, null);
        }

        private async System.Threading.Tasks.Task ExecuteAreaUpgradeAsync(
            EFT.AreaInfo area,
            int nextLv,
            int dur,
            Dictionary<string, List<Item>>? preferredByTpl = null)
        {
            if (_session == null) return;
            await CustomDragState.WaitPendingTransactionsAsync();
            await _session.FlushOperationQueue();
            await System.Threading.Tasks.Task.Delay(120);
            await _session.FlushOperationQueue();

            var invCtrl = CustomDragState.InvController;
            var mainStashGrid = invCtrl?.Inventory?.Stash?.Grid;
            var sortTable = invCtrl?.Inventory?.SortingTable;
            if (invCtrl != null && mainStashGrid != null && sortTable != null)
            {
                bool movedFromSort = false;
                foreach (var stIt in sortTable.GetAllItems().Where(x => x != null && !ReferenceEquals(x, sortTable)).ToList())
                {
                    var loc = mainStashGrid.FindFreeSpace(stIt);
                    if (loc == null) continue;
                    var mv = ItemManipulator.Move(stIt, mainStashGrid.CreateItemAddress(loc), invCtrl, true);
                    if (mv.Succeeded)
                    {
                        await invCtrl.TryRunNetworkTransaction(mv, null);
                        movedFromSort = true;
                    }
                }
                if (movedFromSort)
                    await _session.FlushOperationQueue();
            }

            var stashItems = CollectAvailableCraftItems(invCtrl, _session, preferredByTpl);
            var upgradeRefs = new List<EFT.Hideout.HideoutItemReference>();
            var usedCountsById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            if (_stageItemReqs.TryGetValue((area.Type, nextLv), out var itemReqs) && itemReqs.Count > 0)
            {
                foreach (var (tplId, need, _) in itemReqs)
                {
                    if (need <= 0 || string.IsNullOrEmpty(tplId)) continue;
                    // Prefer empty fuel/resource containers first, then FIR items, then chosen items
                    var matching = stashItems
                        .Where(i => string.Equals(i.StringTemplateId, tplId, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(i => i.GetItemComponent<EFT.InventoryLogic.ResourceComponent>()?.Value ?? float.MaxValue)
                        .ThenByDescending(i => i.SpawnedInSession)
                        .ThenByDescending(i => i.StackObjectsCount)
                        .ToList();

                    int rem = need;
                    foreach (var it in matching)
                    {
                        if (rem <= 0) break;
                        int totalStack = it.StackMaxSize > 1 ? it.StackObjectsCount : Math.Max(1, it.StackObjectsCount);
                        int alreadyUsed = usedCountsById.TryGetValue(it.Id, out int u) ? u : 0;
                        int avail = totalStack - alreadyUsed;
                        int take = Math.Min(rem, avail);
                        if (take <= 0) continue;

                        usedCountsById[it.Id] = alreadyUsed + take;
                        upgradeRefs.Add(new EFT.Hideout.HideoutItemReference
                        {
                            Item = it,
                            Count = take,
                            RemoveReferenceItem = true
                        });
                        rem -= take;
                    }

                    if (rem > 0)
                    {
                        string missName = Loc.TplShortName(tplId);
                        FastMenuPlugin.Log.LogWarning($"[FastMenu] ExecuteAreaUpgradeAsync({area.Type} -> {nextLv}) missing {missName} x{rem} (tpl={tplId})");
                        _craftsHeader.text = Loc.T($"Не хватает предмета: {missName} ({rem} шт.)", $"Missing item: {missName} (x{rem})");
                        FastMenuUI.ShowBottomRightToast(Loc.T($"Постройка невозможна: не хватает {missName} ({rem} шт.)", $"Cannot construct: missing {missName} (x{rem})"));
                        return;
                    }
                }
            }

            var genRef = _session.GetHideoutAreasInfo()?.FirstOrDefault(a => a != null && a.AreaType == EAreaType.Generator);
            var savedGenSlotsBeforeUpgrade = genRef?.Slots?.Select(s => s?.Items).ToArray();
            bool savedGenActiveBeforeUpgrade = genRef?.Active ?? false;

            var res = await _session.UpgradeZone(area.Type, upgradeRefs.ToArray());
            if (res.Failed)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] UpgradeZone({area.Type} -> {nextLv}) failed: {res.Error}");
                CustomDragState.PurgeDeadPaymentStackFromError(res.Error, invCtrl);
                _craftsHeader.text = $"{Loc.Eft("Error")}: {res.Error}";
                FastMenuUI.ShowBottomRightToast($"{Loc.Eft("Error")}: {res.Error}");
                return;
            }

            int endUnix = (int)DateTimeOffset.UtcNow.AddSeconds(dur).ToUnixTimeSeconds();
            area.Constructing = true;
            area.CompleteTime = endUnix;
            _localCompleteUnix[area.Type] = endUnix;
            SaveHideoutTimers();
            await _session.FlushOperationQueue();
            RestoreGeneratorSlotsIfCleared(genRef, savedGenSlotsBeforeUpgrade, savedGenActiveBeforeUpgrade);
            SaveHideoutTimers();

            if (dur <= 0)
                CompleteAreaUpgradeAsync(area.Type);

            try
            {
                if (invCtrl != null)
                {
                    foreach (var uref in upgradeRefs)
                    {
                        var hi = uref.Item;
                        if (hi == null) continue;
                        try
                        {
                            if (hi.Parent == null || hi.CurrentAddress?.Container == null) continue;
                            int curStack = hi.StackMaxSize > 1 ? hi.StackObjectsCount : Math.Max(1, hi.StackObjectsCount);
                            if (uref.Count >= curStack)
                            {
                                var remRes = ItemManipulator.Remove(hi, invCtrl, false);
                                if (remRes.Succeeded)
                                {
                                    remRes.Value.Execute();
                                    remRes.Value.RaiseEvents(invCtrl, EFT.InventoryLogic.CommandStatus.Succeed);
                                }
                            }
                            else if (uref.Count > 0)
                            {
                                var splitRes = ItemManipulator.SplitToNowhere(hi, uref.Count, invCtrl, invCtrl, false);
                                if (splitRes.Succeeded)
                                {
                                    splitRes.Value.Execute();
                                    splitRes.Value.RaiseEvents(invCtrl, EFT.InventoryLogic.CommandStatus.Succeed);
                                }
                            }
                        }
                        catch { }
                    }
                }
                await _session.FlushOperationQueue();
            }
            catch (Exception exDeduct)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] UpgradeZone local deduct warning: {exDeduct.Message}");
            }

            CustomDragState.OnStashRefreshRequested?.Invoke();
            CustomDragState.OnRefreshRequested?.Invoke();
            Refresh();
        }

        private readonly Dictionary<int, float> _completeRetryAt = new();

        private static void RestoreGeneratorSlotsIfCleared(EFT.AreaInfo? genArea, JsonType.FlatItem[]?[]? savedItems, bool wasActive)
        {
            if (genArea == null || savedItems == null || !savedItems.Any(arr => arr != null && arr.Length > 0)) return;
            int minSlots = genArea.Level <= 1 ? 2 : (genArea.Level == 2 ? 4 : 6);
            int targetLen = Math.Max(minSlots, Math.Max(genArea.Slots?.Length ?? 0, savedItems.Length));
            if (genArea.Slots == null || genArea.Slots.Length < targetLen)
            {
                var resized = new EFT.Hideout.HideoutSlot[targetLen];
                if (genArea.Slots != null) Array.Copy(genArea.Slots, resized, genArea.Slots.Length);
                genArea.Slots = resized;
            }
            for (int i = 0; i < savedItems.Length; i++)
            {
                var prev = savedItems[i];
                if (prev == null || prev.Length == 0) continue;
                genArea.Slots[i] ??= new EFT.Hideout.HideoutSlot();
                if (genArea.Slots[i].Items == null || genArea.Slots[i].Items.Length == 0)
                    genArea.Slots[i].Items = prev;
            }
            if (wasActive) genArea.Active = true;
        }

        private async void CompleteAreaUpgradeAsync(int areaType)
        {
            if (_session == null) return;
            if (_completeRetryAt.TryGetValue(areaType, out float retryAt) && Time.unscaledTime < retryAt) return;
            if (!_completingAreas.Add(areaType)) return;
            try
            {
                var areas = _session.GetHideoutAreasInfo();
                var info = areas?.FirstOrDefault(a => a.Type == areaType);
                var genInfo = areas?.FirstOrDefault(a => a.AreaType == EAreaType.Generator);
                var savedGenSlots = genInfo?.Slots?.Select(s => s?.Items).ToArray();
                bool savedGenActive = genInfo?.Active ?? false;
                int prevLv = info?.Level ?? 0;

                await _session.FlushOperationQueue();
                var res = await _session.CompleteUpgradeZone(areaType);
                if (res.Failed)
                {
                    _completeRetryAt[areaType] = Time.unscaledTime + 15f;
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] CompleteUpgradeZone({areaType}) failed: {res.Error}");
                    return;
                }
                await _session.FlushOperationQueue();

                _completeRetryAt.Remove(areaType);
                _localCompleteUnix.Remove(areaType);
                SaveHideoutTimers();
                if (info != null)
                {
                    if (info.Level <= prevLv) info.Level = prevLv + 1;
                    info.Constructing = false;
                    info.CompleteTime = null;
                    if (areaType == (int)EAreaType.WeaponStand)
                    {
                        var secInfo = areas?.FirstOrDefault(a => a.AreaType == EAreaType.WeaponStandSecondary);
                        if (secInfo != null)
                        {
                            secInfo.Level = info.Level;
                            secInfo.Constructing = false;
                            secInfo.CompleteTime = null;
                        }
                    }
                }
                RestoreGeneratorSlotsIfCleared(genInfo, savedGenSlots, savedGenActive);
                FastMenuUI.Sync3DHideoutAreaStashes();
                Refresh();
                if (_selectedAreaType == areaType || _selectedAreaType == (int)EAreaType.Generator)
                    RefreshCraftsGrid();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] CompleteAreaUpgradeAsync error: {ex.Message}");
            }
            finally
            {
                _completingAreas.Remove(areaType);
            }
        }

        private async void ShowCraftConfirm(EFT.Hideout.ProductionScheme scheme, Item endItem)
        {
            if (_session == null || scheme == null) return;
            if (DoesRecipeRequirePower(scheme.areaType, scheme))
            {
                GetGeneratorPowerStatus(out bool hasFuel, out bool powerOn);
                if (!powerOn)
                {
                    _craftsHeader.text = Loc.T("Крафт невозможен: включите свет (Генератор)!", "Cannot craft: turn on power (Generator)!");
                    return;
                }
                if (!hasFuel)
                {
                    _craftsHeader.text = Loc.Eft("hideout/cannot start production without the fuel in generator");
                    return;
                }
            }

            var allReqs = new List<(string TplId, int NeedCount)>();
            if (scheme.requirements != null)
            {
                foreach (var req in scheme.requirements.OfType<EFT.Hideout.ItemRequirement>())
                {
                    int needCnt = req.IntCount > 0 ? req.IntCount : (req.Type == EFT.Hideout.ERequirementType.Tool ? 1 : 0);
                    if (!string.IsNullOrEmpty(req.TemplateId) && needCnt > 0)
                        allReqs.Add((req.TemplateId, needCnt));
                }
            }

            if (allReqs.Count > 0)
            {
                var invController = CustomDragState.InvController;
                if (invController == null) return;
                var canvasRoot = GetComponentInParent<Canvas>()?.transform ?? transform;
                CustomMissingBuyWindow.Open(
                    Loc.T($"КРАФТ: {Loc.ItemShortName(endItem)}", $"CRAFT: {Loc.ItemShortName(endItem)}"),
                    allReqs,
                    invController,
                    canvasRoot,
                    _font,
                    async purchasedByTpl =>
                    {
                        bool ok = await ExecuteCraftAfterConfirmAsync(scheme, Loc.ItemShortName(endItem), purchasedByTpl);
                        if (ok)
                        {
                            Refresh();
                            RefreshCraftsGrid();
                            CustomDragState.OnStashRefreshRequested?.Invoke();
                        }
                    },
                    actionLabel: Loc.T("КРАФТИТЬ", "CRAFT"));
                return;
            }

            await ExecuteCraftAfterConfirmAsync(scheme, endItem.LocalizedShortName(), null);
            RefreshCraftsGrid();
            Refresh();
        }

        private static List<Item> CollectAvailableCraftItems(
            InventoryController? invController,
            IEftSession? session,
            Dictionary<string, List<Item>>? preferredByTpl = null)
        {
            var list = new List<Item>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddFrom(IEnumerable<Item>? src, Item? rootToSkip = null)
            {
                if (src == null) return;
                foreach (var it in src)
                {
                    if (it == null || ReferenceEquals(it, rootToSkip) || string.IsNullOrEmpty(it.Id)) continue;
                    if (it is Stash || it is SortingTable) continue;
                    if (seenIds.Add(it.Id))
                        list.Add(it);
                }
            }

            if (preferredByTpl != null)
            {
                foreach (var kv in preferredByTpl)
                    AddFrom(kv.Value);
            }

            var stash1 = invController?.Inventory?.Stash;
            AddFrom(stash1?.GetAllItems(), stash1);

            var sortTable = invController?.Inventory?.SortingTable;
            AddFrom(sortTable?.GetAllItems(), sortTable);

            var stash2 = session?.Profile?.Inventory?.Stash;
            if (!ReferenceEquals(stash2, stash1))
                AddFrom(stash2?.GetAllItems(), stash2);

            return list;
        }

        private static void SafeConsumeLocalHandoverItems(InventoryController? invController, List<JsonType.ItemToHandover> handoverItems, List<Item> pool)
        {
            if (invController == null || handoverItems.Count == 0) return;
            var byId = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in pool)
            {
                if (it != null && !string.IsNullOrEmpty(it.Id) && !byId.ContainsKey(it.Id))
                    byId[it.Id] = it;
            }

            foreach (var h in handoverItems)
            {
                if (h == null || string.IsNullOrEmpty(h.id) || !byId.TryGetValue(h.id, out var hi) || hi == null) continue;
                try
                {
                    if (hi.Parent == null || hi.CurrentAddress?.Container == null) continue;
                    int curStack = hi.StackMaxSize > 1 ? hi.StackObjectsCount : Math.Max(1, hi.StackObjectsCount);
                    if (h.count >= curStack)
                    {
                        var rm = ItemManipulator.Remove(hi, invController, false);
                        if (rm.Succeeded)
                            rm.Value.Execute();
                    }
                    else if (h.count > 0)
                    {
                        var sp = ItemManipulator.SplitToNowhere(hi, h.count, invController, invController, false);
                        if (sp.Succeeded)
                            sp.Value.Execute();
                    }
                }
                catch (Exception exRm)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] Local craft item consume skipped for {hi.Id}: {exRm.Message}");
                }
            }
        }

        private async System.Threading.Tasks.Task<bool> ExecuteCraftAfterConfirmAsync(
            EFT.Hideout.ProductionScheme scheme,
            string itemName,
            Dictionary<string, List<Item>>? preferredByTpl = null)
        {
            try
            {
                if (_session == null || scheme == null) return false;
                await CustomDragState.WaitPendingTransactionsAsync();
                await _session.FlushOperationQueue();
                await System.Threading.Tasks.Task.Delay(120);
                await _session.FlushOperationQueue();
                if (DoesRecipeRequirePower(scheme.areaType, scheme))
                {
                    GetGeneratorPowerStatus(out bool hasFuel, out bool powerOn);
                    if (!powerOn)
                    {
                        _craftsHeader.text = Loc.T("Крафт невозможен: включите свет (Генератор)!", "Cannot craft: turn on power (Generator)!");
                        return false;
                    }
                    if (!hasFuel)
                    {
                        _craftsHeader.text = Loc.T("Крафт невозможен: нет бензина в Генераторе!", "Cannot craft: no fuel in Generator!");
                        return false;
                    }
                }

                var invController = CustomDragState.InvController;
                var stashItems = CollectAvailableCraftItems(invController, _session, preferredByTpl);

                // If any chosen item ended up in SortingTable, move it into Stash first so SPT server finds it in main stash
                var mainStashGrid = invController?.Inventory?.Stash?.Grid;
                var sortTable = invController?.Inventory?.SortingTable;
                if (invController != null && mainStashGrid != null && sortTable != null)
                {
                    bool movedFromSort = false;
                    foreach (var stIt in sortTable.GetAllItems().Where(x => x != null && !ReferenceEquals(x, sortTable)).ToList())
                    {
                        var loc = mainStashGrid.FindFreeSpace(stIt);
                        if (loc == null) continue;
                        var mv = ItemManipulator.Move(stIt, mainStashGrid.CreateItemAddress(loc), invController, true);
                        if (mv.Succeeded)
                        {
                            await invController.TryRunNetworkTransaction(mv, null);
                            movedFromSort = true;
                        }
                    }
                    if (movedFromSort)
                    {
                        await _session.FlushOperationQueue();
                        stashItems = CollectAvailableCraftItems(invController, _session, preferredByTpl);
                    }
                }

                var handoverItems = new List<JsonType.ItemToHandover>();
                var handoverTools = new List<JsonType.ItemToHandover>();
                var usedCountsById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                if (scheme.requirements != null)
                {
                    foreach (var req in scheme.requirements.OfType<EFT.Hideout.ItemRequirement>())
                    {
                        int needCnt = req.IntCount > 0 ? req.IntCount : (req.Type == EFT.Hideout.ERequirementType.Tool ? 1 : 0);
                        if (needCnt <= 0 || string.IsNullOrEmpty(req.TemplateId)) continue;
                        int rem = needCnt;
                        foreach (var it in stashItems.Where(i => string.Equals(i.StringTemplateId, req.TemplateId, StringComparison.OrdinalIgnoreCase)))
                        {
                            int totalStack = it.StackMaxSize > 1 ? it.StackObjectsCount : Math.Max(1, it.StackObjectsCount);
                            int alreadyUsed = usedCountsById.TryGetValue(it.Id, out int u) ? u : 0;
                            int avail = totalStack - alreadyUsed;
                            int take = Math.Min(rem, avail);
                            if (take <= 0) continue;

                            usedCountsById[it.Id] = alreadyUsed + take;
                            var h = new JsonType.ItemToHandover(it, take);
                            if (req.Type == EFT.Hideout.ERequirementType.Tool) handoverTools.Add(h);
                            else handoverItems.Add(h);
                            rem -= take;
                            if (rem <= 0) break;
                        }
                        if (rem > 0)
                        {
                            string missName = Loc.TplShortName(req.TemplateId);
                            _craftsHeader.text = Loc.T($"Недостаточно предметов: {missName} ({rem} шт.)", $"Missing items: {missName} (x{rem})");
                            FastMenuUI.ShowBottomRightToast(Loc.T($"Крафт не запущен: не хватает {missName} ({rem} шт.)", $"Craft not started: missing {missName} (x{rem})"));
                            FastMenuPlugin.Log.LogWarning($"[FastMenu] Craft '{itemName}' ({scheme._id}) aborted: missing {req.TemplateId} x{rem}");
                            return false;
                        }
                    }
                }

                FastMenuPlugin.Log.LogInfo($"[FastMenu] Starting craft '{itemName}' ({scheme._id}): handover={handoverItems.Count}, tools={handoverTools.Count}");
                _session.StartSingleProduction(scheme._id, handoverItems, handoverTools);
                RecordCraftHistory(scheme, itemName);

                int nowSec = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                int prodSec = Math.Max(1, (int)scheme.productionTime);
                int endUnix = nowSec + prodSec;
                _activeCrafts[scheme._id] = endUnix;
                if (_session.Profile?.Hideout?.Production != null)
                {
                    _session.Profile.Hideout.Production[scheme._id] = new EFT.Hideout.ProductionData
                    {
                        RecipeId = scheme._id,
                        StartTimestamp = nowSec,
                        ProductionTime = prodSec,
                        InProgress = true
                    };
                }
                SaveActiveCrafts();

                SafeConsumeLocalHandoverItems(invController, handoverItems, stashItems);
                await _session.FlushOperationQueue();
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                RefreshCraftsGrid();
                CustomDragState.OnStashRefreshRequested?.Invoke();
                CustomDragState.OnRefreshRequested?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                CustomDragState.SuppressCharRefresh = false;
                FastMenuPlugin.Log.LogWarning($"[FastMenu] ExecuteCraftAfterConfirmAsync error: {ex.Message}");
                return false;
            }
        }

        private static bool DoesRecipeRequirePower(int areaType, EFT.Hideout.ProductionScheme? scheme)
        {
            if (areaType == (int)EAreaType.Generator || areaType == (int)EAreaType.WaterCloset)
                return false;
            if (areaType == (int)EAreaType.WaterCollector && scheme != null && scheme.endProduct == SuperwaterTpl)
                return false;
            return true;
        }

        private async System.Threading.Tasks.Task<bool> StartCraftWithAutoBuyAsync(EFT.Hideout.ProductionScheme scheme, string itemName, bool waitForPopup = false)
        {
            try
            {
                if (_session == null || scheme == null) return false;
                await CustomDragState.WaitPendingTransactionsAsync();
                await _session.FlushOperationQueue();
                if (DoesRecipeRequirePower(scheme.areaType, scheme))
                {
                    GetGeneratorPowerStatus(out bool hasFuel, out bool powerOn);
                    if (!powerOn)
                    {
                        _craftsHeader.text = Loc.T("Крафт невозможен: включите свет (Генератор)!", "Cannot craft: turn on power (Generator)!");
                        return false;
                    }
                    if (!hasFuel)
                    {
                        _craftsHeader.text = Loc.T("Крафт невозможен: нет бензина в Генераторе!", "Cannot craft: no fuel in Generator!");
                        return false;
                    }
                }

                var invController = CustomDragState.InvController;
                var stashItems = CollectAvailableCraftItems(invController, _session, null);
                var missingReqs = new List<(string TplId, int Missing)>();

                if (scheme.requirements != null)
                {
                    var groupedNeed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    foreach (var req in scheme.requirements.OfType<EFT.Hideout.ItemRequirement>())
                    {
                        int need = req.IntCount > 0 ? req.IntCount : (req.Type == EFT.Hideout.ERequirementType.Tool ? 1 : 0);
                        if (need > 0 && !string.IsNullOrEmpty(req.TemplateId))
                            groupedNeed[req.TemplateId] = groupedNeed.TryGetValue(req.TemplateId, out int c) ? c + need : need;
                    }

                    foreach (var kv in groupedNeed)
                    {
                        int have = stashItems
                            .Where(i => string.Equals(i.StringTemplateId, kv.Key, StringComparison.OrdinalIgnoreCase))
                            .Sum(i => i.StackMaxSize > 1 ? i.StackObjectsCount : Math.Max(1, i.StackObjectsCount));
                        if (have < kv.Value)
                            missingReqs.Add((kv.Key, kv.Value - have));
                    }
                }

                if (missingReqs.Count > 0)
                {
                    if (invController == null)
                    {
                        _craftsHeader.text = Loc.T("Инвентарь недоступен для докупки", "Inventory unavailable for purchasing");
                        return false;
                    }
                    var canvasRoot = GetComponentInParent<Canvas>()?.transform ?? transform;
                    var tcs = waitForPopup ? new System.Threading.Tasks.TaskCompletionSource<bool>() : null;
                    CustomMissingBuyWindow.Open(
                        $"{Loc.T("КРАФТ", "CRAFT")}: {itemName}",
                        missingReqs,
                        invController,
                        canvasRoot,
                        _font,
                        async purchasedByTpl =>
                        {
                            bool ok = await ExecuteCraftAfterConfirmAsync(scheme, itemName, purchasedByTpl);
                            tcs?.TrySetResult(ok);
                        },
                        actionLabel: Loc.T("КРАФТИТЬ", "CRAFT"),
                        onClosed: () => tcs?.TrySetResult(false));
                    return tcs != null ? await tcs.Task : false;
                }

                return await ExecuteCraftAfterConfirmAsync(scheme, itemName, null);
            }
            catch (Exception ex)
            {
                CustomDragState.SuppressCharRefresh = false;
                FastMenuPlugin.Log.LogError($"[FastMenu] Hideout StartSingleProduction error: {ex}");
                return false;
            }
        }

        private async System.Threading.Tasks.Task<Dictionary<string, float>?> GetRagfairPricesAsync()
        {
            if (_session == null) return null;
            var tcs = new System.Threading.Tasks.TaskCompletionSource<Dictionary<string, float>?>();
            _session.RagfairGetPrices(r => tcs.TrySetResult(r.Succeed ? r.Value : null));
            return await tcs.Task;
        }

        private bool _subscribedRefresh;

        private void OnEnable()
        {
            ActiveInstance = this;
            if (!_subscribedRefresh)
            {
                _subscribedRefresh = true;
                CustomDragState.OnRefreshRequested += HandleExternalRefresh;
                CustomDragState.OnItemMoved += HandleItemMovedFromScavReward;
            }
            RefreshServerHideoutStateAsync();
        }

        private void HandleExternalRefresh()
        {
            if (this == null || !gameObject.activeInHierarchy) return;
            var sel = (EAreaType)_selectedAreaType;
            if (sel == EAreaType.EquipmentPresetsStand ||
                sel == EAreaType.WeaponStand ||
                sel == EAreaType.WeaponStandSecondary ||
                sel == EAreaType.PlaceOfFame ||
                sel == EAreaType.CircleOfCultists)
            {
                RefreshCraftsGrid();
            }
        }

        private void OnDisable()
        {
            SaveActiveCrafts();
            HideoutReqHover.Hide();
        }

        private void OnDestroy()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            SaveActiveCrafts();
            if (_subscribedRefresh)
            {
                _subscribedRefresh = false;
                CustomDragState.OnRefreshRequested -= HandleExternalRefresh;
                CustomDragState.OnItemMoved -= HandleItemMovedFromScavReward;
            }
        }
    }

    internal class HideoutReqHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public string Text = "";
        public Transform CanvasRoot = null!;
        public TMP_FontAsset? Font;
        public RagfairOfferHover? RestoreCardHover;
        private static GameObject? _tip;

        public static void Hide()
        {
            if (_tip != null) { UnityEngine.Object.Destroy(_tip); _tip = null; }
        }

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
        {
            Hide();
            FastMenuWidgets.HideTooltip();
            if (CanvasRoot == null || string.IsNullOrEmpty(Text)) return;
            _tip = FastMenuWidgets.CreatePanel("HideoutReqTip", CanvasRoot, Vector2.zero, Vector2.zero,
                new Color(0.04f, 0.045f, 0.055f, 0.97f), FastMenuWidgets.BorderOlive);
            _tip.GetComponent<Image>().raycastTarget = false;
            var rt = _tip.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 1f);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            var tmp = FastMenuWidgets.CreateText(_tip.transform, Font, Text, 12f,
                Vector2.zero, Vector2.one,
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            tmp.enableWordWrapping = true;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            var trt = tmp.rectTransform;
            trt.offsetMin = new Vector2(10f, 8f);
            trt.offsetMax = new Vector2(-10f, -8f);
            Vector2 tsc = FastMenuWidgets.GetCanvasScale(rt);
            float maxW = Mathf.Min(460f, Screen.width / tsc.x - 32f);
            Vector2 pref = tmp.GetPreferredValues(Text, maxW - 20f, Mathf.Infinity);
            float boxW = Mathf.Clamp(Mathf.Ceil(pref.x) + 22f, 180f, maxW);
            Vector2 finalPref = tmp.GetPreferredValues(Text, boxW - 20f, Mathf.Infinity);
            float boxH = Mathf.Max(36f, Mathf.Ceil(finalPref.y) + 18f);
            rt.sizeDelta = new Vector2(boxW, boxH);
            UpdatePosition(eventData.position);
            tmp.ForceMeshUpdate();
        }

        private void Update()
        {
            if (_tip != null)
                UpdatePosition(Input.mousePosition);
        }

        private static void UpdatePosition(Vector2 screenPos)
        {
            if (_tip == null) return;
            var rt = _tip.GetComponent<RectTransform>();
            Vector2 tsc = FastMenuWidgets.GetCanvasScale(rt);
            float boxW = rt.sizeDelta.x;
            float boxH = rt.sizeDelta.y;
            Vector3 p = new Vector3(screenPos.x + 16f, screenPos.y - 12f, 0f);
            p.x = Mathf.Clamp(p.x, 8f, Math.Max(8f, Screen.width - boxW * tsc.x - 8f));
            p.y = Mathf.Clamp(p.y, boxH * tsc.y + 8f, Math.Max(boxH * tsc.y + 8f, Screen.height - 8f));
            rt.position = p;
        }

        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
        {
            Hide();
            if (RestoreCardHover != null && eventData?.pointerEnter != null &&
                eventData.pointerEnter.transform.IsChildOf(RestoreCardHover.transform))
            {
                RestoreCardHover.OnPointerEnter(eventData);
            }
        }

        private void OnDisable()
        {
            Hide();
        }

        private void OnDestroy()
        {
            Hide();
        }
    }

    internal class CustomCraftDragItem : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
    {
        public string SchemeId = "";
        public Item? Item;
        public Image? IconImage;
        public Transform? CanvasRoot;
        public Func<bool>? IsReadyFunc;

        public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Left) return;
            if (Item == null || string.IsNullOrEmpty(SchemeId) || CanvasRoot == null) return;
            if (IsReadyFunc != null && !IsReadyFunc()) return;
            CustomDragState.BeginDragCraftItem(SchemeId, Item, IconImage?.sprite, CanvasRoot);
        }

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            CustomDragState.UpdateGhost();
        }

        public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            CustomDragState.EndDrag();
        }
    }

    internal class HideoutSlotDraggable : MonoBehaviour,
        UnityEngine.EventSystems.IPointerClickHandler,
        UnityEngine.EventSystems.IBeginDragHandler,
        UnityEngine.EventSystems.IDragHandler,
        UnityEngine.EventSystems.IEndDragHandler
    {
        public EFT.AreaInfo? Area;
        public int SlotIdx;
        public Item? Item;
        public Transform? CanvasRoot;
        public Action? OnTakeRequested;
        private bool _dragging;
        private Vector2 _pressPos;
        private GameObject? _ghost;

        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (_dragging || eventData.dragging) return;
            if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Left)
                OnTakeRequested?.Invoke();
        }

        public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Left || Item == null || CanvasRoot == null) return;
            _dragging = true;
            _pressPos = eventData.position;
            if (Area != null)
            {
                CustomDragState.DragRotation = ItemRotation.Horizontal;
                CustomDragState.DraggedHideoutSlot = (Area, SlotIdx, Item);
            }
            _ghost = new GameObject("HideoutSlotGhost", typeof(RectTransform), typeof(Image));
            _ghost.transform.SetParent(CanvasRoot, false);
            _ghost.transform.SetAsLastSibling();
            var rt = _ghost.GetComponent<RectTransform>();
            var sz = Item.CalculateCellSize();
            rt.sizeDelta = new Vector2(sz.X * 52f, sz.Y * 52f);
            var img = _ghost.GetComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = true;
            CustomDragState.BindItemIcon(img, Item);
            _ghost.transform.position = Input.mousePosition;
        }

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (_ghost != null)
            {
                if (Input.GetKeyDown(KeyCode.R))
                {
                    CustomDragState.DragRotation = CustomDragState.DragRotation == ItemRotation.Horizontal ? ItemRotation.Vertical : ItemRotation.Horizontal;
                    _ghost.GetComponent<RectTransform>().localEulerAngles =
                        CustomDragState.DragRotation == ItemRotation.Vertical ? new Vector3(0, 0, -90f) : Vector3.zero;
                }
                _ghost.transform.position = Input.mousePosition;
            }
        }

        public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            _dragging = false;
            if (_ghost != null) { Destroy(_ghost); _ghost = null; }
            bool handledByStashDrop = !CustomDragState.DraggedHideoutSlot.HasValue;
            CustomDragState.DraggedHideoutSlot = null;
            if (handledByStashDrop) return;

            var selfRt = transform as RectTransform;
            bool shortClick = Vector2.Distance(_pressPos, eventData.position) < 14f;
            if (shortClick || selfRt == null || !RectTransformUtility.RectangleContainsScreenPoint(selfRt, eventData.position, eventData.pressEventCamera))
                OnTakeRequested?.Invoke();
        }

        private void OnDisable()
        {
            _dragging = false;
            CustomDragState.DraggedHideoutSlot = null;
            if (_ghost != null) { Destroy(_ghost); _ghost = null; }
        }
    }
}
