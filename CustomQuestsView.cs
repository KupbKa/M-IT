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
    internal class CustomQuestsView : MonoBehaviour
    {
        private QuestController? _questController;
        private EFT.Trading.ITradingSession? _tradingSession;
        private TMP_FontAsset? _font;
        private RectTransform _tradersContent = null!;
        private RectTransform _listContent = null!;
        private TextMeshProUGUI _detailTitle = null!;
        private RectTransform _bodyContent = null!;
        private TextMeshProUGUI _detailBody = null!;
        private RectTransform _conditionsContainer = null!;
        private TextMeshProUGUI _detailDesc = null!;
        private RectTransform _rewardsContainer = null!;
        private bool _tasksOnlyMode;
        private Image? _tasksOnlyBtnImg;
        private Button _actionBtn = null!;
        private TextMeshProUGUI _actionBtnText = null!;
        private Quest? _selectedQuest;
        private readonly Dictionary<int, bool> _sectionOpen = new() { [1] = true, [0] = true, [2] = false };
        private readonly Dictionary<int, Image> _sectionHeaderImages = new();
        private string _selectedTraderId = ""; // "" = ALL
        private string _searchQuery = "";
        private FastMenuWidgets.TraderColumnHandle? _traderColumn;
        private readonly Dictionary<Quest, (Image? Bg, TextMeshProUGUI? Label, Outline? Border)> _completedQuestRows = new();
        private int _completedHighlightVersion;
        private readonly List<Quest> _lastAllTasksQuests = new();
        private GameObject? _questItemsOverlay;
        private Button? _questItemsBtn;
        private RectTransform? _listPanelRt;
        private RectTransform? _detailPanelRt;

        internal static CustomQuestsView? ActiveInstance { get; private set; }
        internal Quest? SelectedQuest => _selectedQuest;
        internal bool IsQuestTabActive => gameObject.activeInHierarchy;
        internal bool IsTasksOnlyMode => _tasksOnlyMode;
        internal void DevCompleteCondition(Quest q, EFT.Quests.Condition cond) => CompleteSingleCondition(q, cond);

        internal List<Quest> GetDevTargetQuests()
        {
            if (_tasksOnlyMode)
                return _lastAllTasksQuests.Where(q => q != null).ToList();
            if (_selectedQuest != null)
                return new List<Quest> { _selectedQuest };
            return new List<Quest>();
        }

        private void OnEnable()
        {
            ActiveInstance = this;
        }

        private void OnDestroy()
        {
            _traderColumn?.Dispose();
            if (ActiveInstance == this) ActiveInstance = null;
        }

        internal void RefreshTraderReputationBadges()
        {
            _traderColumn?.RefreshStatus();
        }

        public void Init(QuestController? questController, EFT.Trading.ITradingSession? tradingSession, TMP_FontAsset? font)
        {
            ActiveInstance = this;
            _questController = questController;
            _tradingSession = tradingSession;
            _font = font;
            BuildUI();
            PopulateTraders();
            Refresh();
        }

        public void Rebind(QuestController? questController, EFT.Trading.ITradingSession? tradingSession = null)
        {
            _questController = questController;
            if (tradingSession != null) _tradingSession = tradingSession;
            Refresh();
        }

        private void BuildUI()
        {
            // 1. Left Vertical Traders Column (0.01 .. 0.13 X, 0.01 .. 0.99 Y)
            _tradersContent = FastMenuWidgets.CreateTraderColumnPanel(transform, "QuestTradersColumn");

            // 2. Right Top Bar: Complete-All + 4 Filter Buttons + Search Input (0.14 .. 0.99 X, 0.945 .. 0.99 Y)
            var topBar = FastMenuWidgets.CreatePanel("QuestTopBar", transform,
                new Vector2(0.14f, 0.945f), new Vector2(0.99f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            var acceptAllBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("ВЗЯТЬ ВСЕ", "ACCEPT ALL"), 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, AcceptAllAvailableQuestsAsync);
            var aabrt = acceptAllBtn.GetComponent<RectTransform>();
            aabrt.anchorMin = new Vector2(0.008f, 0.12f);
            aabrt.anchorMax = new Vector2(0.135f, 0.88f);
            aabrt.offsetMin = Vector2.zero;
            aabrt.offsetMax = Vector2.zero;

            var tasksBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.Eft("TASKS"), 13f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    _tasksOnlyMode = !_tasksOnlyMode;
                    if (_tasksOnlyBtnImg != null)
                        _tasksOnlyBtnImg.color = _tasksOnlyMode ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                    Refresh();
                });
            _tasksOnlyBtnImg = tasksBtn.GetComponent<Image>();
            var tkrt = tasksBtn.GetComponent<RectTransform>();
            tkrt.anchorMin = new Vector2(0.141f, 0.12f);
            tkrt.anchorMax = new Vector2(0.258f, 0.88f);
            tkrt.offsetMin = Vector2.zero;
            tkrt.offsetMax = Vector2.zero;

            var sInput = FastMenuWidgets.CreateInputField(topBar.transform, _font, Loc.T("Поиск (название, карта, условие)...", "Search (quest, map, condition)..."), 13f,
                new Vector2(0.264f, 0.12f), new Vector2(0.65f, 0.88f));
            sInput.onValueChanged.AddListener(val =>
            {
                _searchQuery = val?.Trim() ?? "";
                Refresh();
            });

            var completeAllBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("СДАТЬ ВСЕ", "COMPLETE ALL"), 13f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, CompleteAllReadyQuestsAsync);
            var cabrt = completeAllBtn.GetComponent<RectTransform>();
            cabrt.anchorMin = new Vector2(0.66f, 0.12f);
            cabrt.anchorMax = new Vector2(0.815f, 0.88f);
            cabrt.offsetMin = Vector2.zero;
            cabrt.offsetMax = Vector2.zero;

            _questItemsBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("КВЕСТОВЫЕ ПРЕДМЕТЫ", "QUEST ITEMS"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, ToggleQuestItemsWindow);
            var qibrt = _questItemsBtn.GetComponent<RectTransform>();
            qibrt.anchorMin = new Vector2(0.822f, 0.12f);
            qibrt.anchorMax = new Vector2(0.992f, 0.88f);
            qibrt.offsetMin = Vector2.zero;
            qibrt.offsetMax = Vector2.zero;

            // 3. Right Bottom Left: Quest List (0.14 .. 0.48 X, 0.01 .. 0.938 Y)
            var listPanel = FastMenuWidgets.CreatePanel("QuestListPanel", transform,
                new Vector2(0.14f, 0.01f), new Vector2(0.48f, 0.938f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);
            _listPanelRt = listPanel.GetComponent<RectTransform>();
            var (_, content) = FastMenuWidgets.CreateVerticalScroll(listPanel.transform, "QuestListScroll");
            _listContent = content;
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 4. Right Bottom Right: Quest Detail (0.49 .. 0.99 X, 0.01 .. 0.938 Y)
            var detailPanel = FastMenuWidgets.CreatePanel("QuestDetailPanel", transform,
                new Vector2(0.49f, 0.01f), new Vector2(0.99f, 0.938f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);
            _detailPanelRt = detailPanel.GetComponent<RectTransform>();

            _detailTitle = FastMenuWidgets.CreateText(detailPanel.transform, _font, Loc.T("Выберите квест", "Select a quest"), 15.5f,
                new Vector2(0.03f, 0.935f), new Vector2(0.97f, 0.985f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextGold);

            var bodyPanel = FastMenuWidgets.CreateRect("BodyHost", detailPanel.transform,
                new Vector2(0.02f, 0.11f), new Vector2(0.98f, 0.93f), Color.clear);
            var (_, bodyContent) = FastMenuWidgets.CreateVerticalScroll(bodyPanel.transform, "BodyScroll");
            _bodyContent = bodyContent;
            bodyContent.offsetMin = Vector2.zero;
            bodyContent.offsetMax = Vector2.zero;
            var bvlg = bodyContent.gameObject.AddComponent<VerticalLayoutGroup>();
            bvlg.padding = new RectOffset(6, 6, 4, 4);
            bvlg.spacing = 4f;
            bvlg.childControlWidth = true;
            bvlg.childControlHeight = true;
            bvlg.childForceExpandWidth = true;
            bvlg.childForceExpandHeight = false;
            bodyContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _detailBody = FastMenuWidgets.CreateText(bodyContent, _font, "", 13f, Vector2.zero, Vector2.one,
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            _detailBody.enableWordWrapping = true;
            _detailBody.overflowMode = TextOverflowModes.Overflow;

            var condsGo = FastMenuWidgets.CreateRect("ConditionsContainer", bodyContent, Vector2.zero, Vector2.one, Color.clear);
            var cvlg = condsGo.AddComponent<VerticalLayoutGroup>();
            cvlg.spacing = 2f;
            cvlg.childControlWidth = true;
            cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            _conditionsContainer = condsGo.GetComponent<RectTransform>();

            _detailDesc = FastMenuWidgets.CreateText(bodyContent, _font, "", 13f, Vector2.zero, Vector2.one,
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            _detailDesc.enableWordWrapping = true;
            _detailDesc.overflowMode = TextOverflowModes.Overflow;

            var rewGo = FastMenuWidgets.CreateRect("RewardsContainer", bodyContent, Vector2.zero, Vector2.one, Color.clear);
            var rwVlg = rewGo.AddComponent<VerticalLayoutGroup>();
            rwVlg.spacing = 3f;
            rwVlg.childControlWidth = true;
            rwVlg.childControlHeight = true;
            rwVlg.childForceExpandWidth = true;
            rwVlg.childForceExpandHeight = false;
            _rewardsContainer = rewGo.GetComponent<RectTransform>();

            detailPanel.AddComponent<CustomDropZone>().OnDropAction = ped => { _ = TryHandoverDraggedItemAsync(); };

            _actionBtn = FastMenuWidgets.CreateButton(detailPanel.transform, _font, Loc.Eft("ACCEPT"), 13f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, OnActionClicked);
            var abrt = _actionBtn.GetComponent<RectTransform>();
            abrt.anchorMin = new Vector2(0.60f, 0.02f);
            abrt.anchorMax = new Vector2(0.97f, 0.10f);
            abrt.offsetMin = Vector2.zero;
            abrt.offsetMax = Vector2.zero;
            _actionBtnText = _actionBtn.GetComponentInChildren<TextMeshProUGUI>();
            _actionBtn.gameObject.SetActive(false);
        }

        private void PopulateTraders()
        {
            RebuildTraderColumnOnly();
            SelectTraderFilter(_selectedTraderId);
        }

        private void RebuildTraderColumnOnly()
        {
            if (_tradersContent == null) return;
            _traderColumn?.Dispose();

            var traders = (_tradingSession?.DisplayableTraders ?? Enumerable.Empty<EFT.Trading.Trader>())
                .Where(t => t != null && (t.Info == null || t.Info.Unlocked) && IsTraderUnlockedInProfile(t.Id))
                .ToList();
            var btrDriver = CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && string.Equals(t.Id, "656f0f98d80a697f855d34b1", StringComparison.OrdinalIgnoreCase));
            if (btrDriver != null && (btrDriver.Info == null || btrDriver.Info.Unlocked) && !traders.Any(t => t.Id == btrDriver.Id))
                traders.Add(btrDriver);

            bool HasAvailableUnstarted(EFT.Trading.Trader tr) =>
                _questController?.Quests != null &&
                _questController.Quests.Any(q => q != null &&
                    q.QuestStatus == EQuestStatus.AvailableForStart &&
                    string.Equals(q.Template?.TraderId, tr.Id, StringComparison.OrdinalIgnoreCase));

            _traderColumn = FastMenuWidgets.PopulateTraderCardColumn(
                _tradersContent,
                _font,
                traders,
                Loc.T("ВСЕ КВЕСТЫ", "ALL QUESTS"),
                () => SelectTraderFilter(""),
                tr => SelectTraderFilter(tr.Id),
                tr => GetTraderDisplayName(tr),
                compactCardInfo: true,
                hasStarBadge: HasAvailableUnstarted);
            _traderColumn.SetSelected(string.IsNullOrEmpty(_selectedTraderId) ? "__ALL__" : _selectedTraderId);
        }

        private const string LightkeeperTraderId = "638f541a29ffd1183d187f57";
        private const string KnockKnockQuestId = "625d7005a4eb80027c4f2e09";

        private static bool IsLightkeeperIslandUnlocked(QuestController? qc, Profile? prof)
        {
            if (qc?.Quests != null)
            {
                foreach (var q in qc.Quests)
                {
                    if (q != null && string.Equals(q.Id, KnockKnockQuestId, StringComparison.OrdinalIgnoreCase) &&
                        q.QuestStatus == EQuestStatus.Success)
                        return true;
                }
            }
            if (prof?.QuestsData != null)
            {
                foreach (var qd in prof.QuestsData)
                {
                    if (qd != null && string.Equals(qd.Id, KnockKnockQuestId, StringComparison.OrdinalIgnoreCase) &&
                        qd.Status == EQuestStatus.Success)
                        return true;
                }
            }
            return false;
        }

        private static bool IsInRaidOnlyTrader(string? traderId) =>
            string.Equals(traderId, LightkeeperTraderId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(traderId, "638f541a29ffd6050d31c8c7", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(traderId, "656f0f98d80a697f855d34b1", StringComparison.OrdinalIgnoreCase);

        private bool IsTraderUnlockedInProfile(string? traderId)
        {
            if (string.IsNullOrEmpty(traderId)) return true;
            if (string.Equals(traderId, LightkeeperTraderId, StringComparison.OrdinalIgnoreCase) &&
                !IsLightkeeperIslandUnlocked(_questController, CustomDragState.EftSession?.Profile))
                return false;
            var tr = _tradingSession?.Traders?.FirstOrDefault(t => string.Equals(t?.Id, traderId, StringComparison.OrdinalIgnoreCase));
            if (tr?.Info != null && !tr.Info.Unlocked) return false;
            return true;
        }

        private bool IsTraderUnlockedForQuest(string? traderId) =>
            IsTraderUnlockedInProfile(traderId) && !IsInRaidOnlyTrader(traderId);

        private static readonly Dictionary<string, (string Ru, string En)> TraderFallbackNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["54cb50c76803fa8b248b4571"] = ("Прапор", "Prapor"),
            ["54cb57776803fa99248b456e"] = ("Терапевт", "Therapist"),
            ["579dc571d53a0658a154fbec"] = ("Скупщик", "Fence"),
            ["58330581ace78e27b8b10cee"] = ("Лыжник", "Skier"),
            ["5935c25fb3acc3127c3d8cd9"] = ("Миротворец", "Peacekeeper"),
            ["5a7c2eca46aef81a7ca2145d"] = ("Механик", "Mechanic"),
            ["5ac3b934156ae10c4430e83c"] = ("Барахольщик", "Ragman"),
            ["5c0647fdd443bc2504c2d371"] = ("Егерь", "Jaeger"),
            ["638f541a29ffd1183d187f57"] = ("Смотритель", "Lightkeeper"),
            ["6617beeaa9cfa777ca915b7c"] = ("Реф", "Ref")
        };

        private static string GetTraderDisplayName(EFT.Trading.Trader? trader, string fallbackId = "")
        {
            if (trader != null)
                return Loc.TraderName(trader, fallbackId);
            if (!string.IsNullOrEmpty(fallbackId) && Loc.TryEftRaw($"{fallbackId} Nickname", out var eftNick))
                return eftNick;
            return TraderFallbackNames.TryGetValue(fallbackId, out var fb) ? Loc.T(fb.Ru, fb.En) : fallbackId;
        }

        private void SelectTraderFilter(string traderId)
        {
            _selectedTraderId = traderId;
            _traderColumn?.SetSelected(string.IsNullOrEmpty(traderId) ? "__ALL__" : traderId);
            Refresh();
        }

        private string _lastQuestsListSig = "";
        internal static int StashMutationVersion;

        public void Refresh(bool force = false)
        {
            if (_traderColumn == null && _tradingSession?.DisplayableTraders != null)
                PopulateTraders();
            else
                RefreshTraderReputationBadges();

            if (_listContent == null || _questController?.Quests == null) return;

            if (_questItemsOverlay != null && _questItemsOverlay.activeSelf)
                RebuildQuestItemsWindow();

            var sigSb = new System.Text.StringBuilder(128);
            sigSb.Append(_selectedTraderId).Append('|').Append(_searchQuery).Append('|')
                 .Append(_tasksOnlyMode ? '1' : '0').Append('|').Append(StashMutationVersion).Append('|');
            foreach (var kv in _sectionOpen) sigSb.Append(kv.Key).Append(':').Append(kv.Value ? '1' : '0').Append(',');
            sigSb.Append('|');
            foreach (var q in _questController.Quests)
                if (q != null) sigSb.Append(q.Id).Append(':').Append((int)q.QuestStatus).Append(',');
            string listSig = sigSb.ToString();
            if (!force && !_tasksOnlyMode && listSig == _lastQuestsListSig && _listContent.childCount > 0)
                return;
            _lastQuestsListSig = listSig;
            RebuildTraderColumnOnly();

            for (int i = _listContent.childCount - 1; i >= 0; i--)
                Destroy(_listContent.GetChild(i).gameObject);
            _sectionHeaderImages.Clear();

            IEnumerable<Quest> baseQuests = _questController.Quests
                .Where(q => q != null && IsTraderUnlockedInProfile(q.Template?.TraderId));
            if (!string.IsNullOrEmpty(_selectedTraderId))
                baseQuests = baseQuests.Where(q => string.Equals(q.Template?.TraderId, _selectedTraderId, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(_searchQuery) && _searchQuery.Length >= 2)
                baseQuests = baseQuests.Where(q => MatchesQuestSearch(q, _searchQuery));

            var baseList = baseQuests.ToList();
            var availList = baseList.Where(q => q.QuestStatus == EQuestStatus.AvailableForStart).ToList();
            var activeList = baseList.Where(q => q.QuestStatus == EQuestStatus.Started || q.QuestStatus == EQuestStatus.AvailableForFinish).ToList();
            var doneList = baseList.Where(q => q.QuestStatus == EQuestStatus.Success).ToList();

            if (_tasksOnlyMode)
                RenderAllTasksInRightPanel(activeList);

            var stashItems = GetAllHandoverSourceItems(CustomDragState.EftSession?.Profile?.Inventory);

            _completedQuestRows.Clear();
            int highlightVersion = ++_completedHighlightVersion;
            Quest? lastClicked = null;
            float lastClickTime = -1f;

            void BuildSection(int mode, string title, List<Quest> items, int maxRows)
            {
                bool open = _sectionOpen.TryGetValue(mode, out var isOpen) && isOpen;
                string arrow = open ? "▼" : "▶";
                var hdrBtn = FastMenuWidgets.CreateButton(_listContent, _font, $"{arrow}  {title} ({items.Count})", 12.5f,
                    new Color(0.11f, 0.12f, 0.13f, 1f), FastMenuWidgets.TextGold, () =>
                    {
                        _sectionOpen[mode] = !open;
                        Refresh(true);
                    });
                var hle = hdrBtn.gameObject.AddComponent<LayoutElement>();
                hle.preferredHeight = 30f;
                hle.minHeight = 30f;
                var hdrImg = hdrBtn.GetComponent<Image>();
                if (hdrImg != null) _sectionHeaderImages[mode] = hdrImg;

                if (!open) return;
                foreach (var q in items.Take(maxRows))
                {
                    var captured = q;
                    string qTitle = Loc.QuestName(q);
                    string qLocName = GetQuestZonesDisplay(q);
                    bool multiOrAny = string.Equals(q.Template?.LocationId, "any", StringComparison.OrdinalIgnoreCase)
                                      || qLocName.Contains(',');
                    string qBtnLoc = multiOrAny ? Loc.T("Любая", "Any") : qLocName;
                    if (!string.IsNullOrEmpty(qBtnLoc))
                        qTitle = $"{qTitle}  <color=#8E9299>[{qBtnLoc}]</color>";
                    if (string.IsNullOrEmpty(_selectedTraderId) && !string.IsNullOrEmpty(q.Template?.TraderId))
                    {
                        var trObj = _tradingSession?.DisplayableTraders?.FirstOrDefault(t => t != null && t.Id == q.Template.TraderId)
                                    ?? CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == q.Template.TraderId);
                        string trName = GetTraderDisplayName(trObj, q.Template.TraderId);
                        qTitle = $"{qTitle}  <color=#8E9299>({trName})</color>";
                    }
                    if (TryGetQuestRemainingSeconds(q, out long remSec, out _))
                        qTitle = $"{qTitle}  <color=#9E9888>{FormatQuestRemainingShort(remSec)}</color>";
                    Color textColor = FastMenuWidgets.TextBeige;
                    if (mode == 0)
                    {
                        if (q.QuestStatus == EQuestStatus.AvailableForFinish)
                            textColor = FastMenuWidgets.TextGreen;
                        else if (q.QuestStatus == EQuestStatus.Started && HasHandoverItemsInStash(q, stashItems))
                            textColor = new Color(0.22f, 0.82f, 0.94f, 1f);
                    }

                    var btn = FastMenuWidgets.CreateButton(_listContent, _font, qTitle, 12f,
                        FastMenuWidgets.BtnNormal, textColor, async () =>
                        {
                            float now = Time.unscaledTime;
                            bool isDouble = lastClicked == captured && (now - lastClickTime) < 0.4f;
                            lastClicked = captured;
                            lastClickTime = now;
                            if (isDouble && captured.QuestStatus == EQuestStatus.AvailableForStart && _questController != null &&
                                IsTraderUnlockedForQuest(captured.Template?.TraderId))
                            {
                                await _questController.AcceptQuest(captured, true);
                                FastMenuUI.MarkNavScanDirty();
                                Refresh();
                                SelectQuest(captured);
                                return;
                            }
                            SelectQuest(captured);
                        });
                    var qTxt = btn.GetComponentInChildren<TextMeshProUGUI>();
                    if (qTxt != null)
                    {
                        qTxt.alignment = TextAlignmentOptions.MidlineLeft;
                        qTxt.enableWordWrapping = false;
                        qTxt.overflowMode = TextOverflowModes.Ellipsis;
                        qTxt.rectTransform.offsetMin = new Vector2(8f, 0f);
                        qTxt.rectTransform.offsetMax = new Vector2(-6f, 0f);
                    }
                    var qle = btn.gameObject.AddComponent<LayoutElement>();
                    qle.preferredHeight = 28f;
                    qle.minHeight = 28f;
                    if (mode == 2)
                    {
                        _completedQuestRows[captured] = (
                            btn.GetComponent<Image>(),
                            btn.GetComponentInChildren<TextMeshProUGUI>(),
                            btn.GetComponent<Outline>());
                    }
                }
            }

            BuildSection(1, Loc.Eft("AVAILABLE", "ДОСТУПНЫЕ", "AVAILABLE"), availList, 120);
            BuildSection(0, Loc.Eft("ACTIVE", "АКТИВНЫЕ", "ACTIVE"), activeList, 120);
            BuildSection(2, Loc.Eft("COMPLETED", "ЗАВЕРШЕННЫЕ", "COMPLETED"), doneList, 400);

            if ((_sectionOpen.TryGetValue(2, out var doneOpen) && doneOpen) && doneList.Count > 0)
                _ = HighlightCompletedQuestsWithRewardsAsync(doneList, highlightVersion);
            if (!_tasksOnlyMode)
            {
                if (_justFinishedQuest != null)
                {
                    _selectedQuest = _justFinishedQuest;
                }
                else
                {
                    var visibleQuests = availList.Concat(activeList).Concat(doneList).ToList();
                    if (_selectedQuest == null || !visibleQuests.Contains(_selectedQuest))
                    {
                        _selectedQuest = activeList.FirstOrDefault(q =>
                            q.QuestStatus == EQuestStatus.AvailableForFinish || q.QuestStatus == EQuestStatus.Started)
                            ?? availList.FirstOrDefault()
                            ?? visibleQuests.FirstOrDefault();
                    }

                    if (_selectedQuest != null)
                    {
                        SelectQuest(_selectedQuest);
                    }
                    else
                    {
                        if (_detailTitle != null) _detailTitle.text = "";
                        if (_detailBody != null) _detailBody.text = "";
                        if (_detailDesc != null) _detailDesc.text = "";
                        if (_actionBtn != null) _actionBtn.gameObject.SetActive(false);
                        if (_conditionsContainer != null)
                        {
                            for (int i = _conditionsContainer.childCount - 1; i >= 0; i--)
                                Destroy(_conditionsContainer.GetChild(i).gameObject);
                        }
                        if (_rewardsContainer != null)
                        {
                            for (int i = _rewardsContainer.childCount - 1; i >= 0; i--)
                                Destroy(_rewardsContainer.GetChild(i).gameObject);
                        }
                    }
                }
            }
        }

        private static readonly Dictionary<string, string> _tplNameCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _questSearchCache = new(StringComparer.OrdinalIgnoreCase);

        private static string GetCachedTemplateName(EFT.ItemFactory? factory, string? tpl)
        {
            if (string.IsNullOrEmpty(tpl)) return "";
            if (_tplNameCache.TryGetValue(tpl, out var cached)) return cached;
            string loc = tpl.Localized();
            if (!string.IsNullOrEmpty(loc) && !string.Equals(loc, tpl, StringComparison.OrdinalIgnoreCase))
            {
                _tplNameCache[tpl] = loc;
                return loc;
            }
            string? created = factory?.CreateItem(MongoID.Generate(), tpl, null)?.LocalizedName();
            string res = created ?? "";
            _tplNameCache[tpl] = res;
            return res;
        }

        private static readonly Dictionary<string, string> LocationRuNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["56f40101d2720b2a4d8b45d6"] = "Таможня",
            ["55f2aa3a4bdc2d171f8b4567"] = "Завод",
            ["59fc81d786f774390775787e"] = "Завод (ночь)",
            ["5704e3c2d2720bac5b8b4567"] = "Лес",
            ["5704e554d2720bac5b8b456e"] = "Берег",
            ["5714dbc024597771384a510d"] = "Развязка",
            ["5b0fc42d86f7744a585f9105"] = "Лаборатория",
            ["5704e4dad2720bb55b8b4567"] = "Резерв",
            ["5704e5fad2720bc05a8b4567"] = "Маяк",
            ["653e6760052c01c1c805532f"] = "Эпицентр",
            ["65b8d6f5cdde2479cb2a3125"] = "Эпицентр",
            ["5714dc692459777137362e21"] = "Улицы Таркова",
            ["any"] = "Любая"
        };

        private static void AppendLocationName(System.Text.StringBuilder sb, string? locId)
        {
            if (string.IsNullOrEmpty(locId)) return;
            sb.Append(locId).Append(' ');
            sb.Append(locId.Localized()).Append(' ');
            sb.Append($"{locId} Name".Localized()).Append(' ');
            if (LocationRuNames.TryGetValue(locId, out var ru)) sb.Append(ru).Append(' ');
        }

        private static void TryAddLocationToken(string? raw, List<string> zones, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(raw)) return;
            string low = raw.ToLowerInvariant();
            string? mapped = null;
            if (low.Contains("bigmap") || low.Contains("customs") || low.Contains("тамож")) mapped = "bigmap";
            else if (low.Contains("woods") || low.Contains("лес")) mapped = "woods";
            else if (low.Contains("shoreline") || low.Contains("берег")) mapped = "shoreline";
            else if (low.Contains("interchange") || low.Contains("развяз")) mapped = "interchange";
            else if (low.Contains("rezerv") || low.Contains("reserve") || low.Contains("резерв")) mapped = "RezervBase";
            else if (low.Contains("lighthouse") || low.Contains("маяк")) mapped = "lighthouse";
            else if (low.Contains("tarkovstreets") || low.Contains("streets") || low.Contains("улиц")) mapped = "TarkovStreets";
            else if (low.Contains("factory") || low.Contains("завод")) mapped = "factory4_day";
            else if (low.Contains("sandbox") || low.Contains("эпицентр") || low.Contains("ground zero")) mapped = "Sandbox";
            else if (low.Contains("laboratory") || low.Contains("the lab") || low.Contains("лаборатор")) mapped = "laboratory";
            if (mapped == null) return;
            string disp = Loc.QuestLocationName(mapped);
            if (!string.IsNullOrEmpty(disp) && seen.Add(disp))
                zones.Add(disp);
        }

        private static readonly string[] AllPlayableLocationIds =
        {
            "bigmap", "woods", "shoreline", "interchange", "RezervBase",
            "lighthouse", "TarkovStreets", "factory4_day", "Sandbox", "laboratory"
        };

        private static string GetAllPlayableMapsDisplay()
        {
            var names = new List<string>(AllPlayableLocationIds.Length);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var lid in AllPlayableLocationIds)
            {
                string n = Loc.QuestLocationName(lid);
                if (!string.IsNullOrEmpty(n) && seen.Add(n))
                    names.Add(n);
            }
            return string.Join(", ", names);
        }

        internal static string GetQuestZonesDisplay(Quest q)
        {
            string? locId = q?.Template?.LocationId;
            if (!string.IsNullOrEmpty(locId) && !string.Equals(locId, "any", StringComparison.OrdinalIgnoreCase))
                return Loc.QuestLocationName(locId);

            var zones = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (q?.Conditions != null)
            {
                foreach (var condList in q.Conditions.Values)
                {
                    if (condList == null) continue;
                    foreach (var cond in condList)
                    {
                        if (cond == null) continue;
                        if (cond is EFT.Quests.ConditionLocation clDirect && clDirect.target != null)
                        {
                            foreach (var lid in clDirect.target)
                            {
                                string name = Loc.QuestLocationName(lid);
                                if (!string.IsNullOrEmpty(name) && seen.Add(name)) zones.Add(name);
                            }
                        }
                        else if (cond is EFT.Quests.ConditionTransitionLocation ctl && ctl.MapNames != null)
                        {
                            foreach (var lid in ctl.MapNames)
                            {
                                string name = Loc.QuestLocationName(lid);
                                if (!string.IsNullOrEmpty(name) && seen.Add(name)) zones.Add(name);
                            }
                        }
                        else if (cond is EFT.Quests.ConditionCounterCreator cc && cc.Conditions != null)
                        {
                            foreach (var sub in cc.Conditions)
                            {
                                if (sub is EFT.Quests.ConditionLocation cl && cl.target != null)
                                {
                                    foreach (var lid in cl.target)
                                    {
                                        string name = Loc.QuestLocationName(lid);
                                        if (!string.IsNullOrEmpty(name) && seen.Add(name)) zones.Add(name);
                                    }
                                }
                                else if (sub is EFT.Quests.ConditionInZone ciz && ciz.zoneIds != null)
                                {
                                    foreach (var zid in ciz.zoneIds) TryAddLocationToken(zid, zones, seen);
                                }
                            }
                        }
                        else if (cond is EFT.Quests.ConditionZone cz)
                        {
                            TryAddLocationToken(cz.zoneId, zones, seen);
                        }
                        else if (cond is EFT.Quests.ConditionPlaceBeacon cpb)
                        {
                            TryAddLocationToken(cpb.zoneId, zones, seen);
                        }
                        else if (cond is EFT.Quests.ConditionLeaveItemAtLocation clil)
                        {
                            TryAddLocationToken(clil.zoneId, zones, seen);
                        }
                        else if (cond is EFT.Quests.ConditionLaunchFlare clf)
                        {
                            TryAddLocationToken(clf.zoneID, zones, seen);
                        }
                        else if (cond is EFT.Quests.ConditionVisitPlace cvp)
                        {
                            TryAddLocationToken(cvp.target, zones, seen);
                        }

                        TryAddLocationToken(Loc.ConditionText(cond), zones, seen);
                    }
                }
            }
            if (q != null)
                TryAddLocationToken(Loc.QuestDesc(q), zones, seen);
            if (zones.Count > 0) return string.Join(", ", zones);
            return GetAllPlayableMapsDisplay();
        }

        private string BuildQuestSearchHaystack(Quest q)
        {
            string cacheKey = q.Id;
            if (!string.IsNullOrEmpty(cacheKey) && _questSearchCache.TryGetValue(cacheKey, out var cached))
                return cached;

            var sb = new System.Text.StringBuilder(256);
            sb.Append(q.Template?.Name).Append(' ');
            sb.Append(q.Template?.Name?.Localized()).Append(' ');
            sb.Append(Loc.QuestName(q)).Append(' ');
            if (!string.IsNullOrEmpty(q.Template?.NameLocaleKey))
                sb.Append(q.Template.NameLocaleKey.Localized()).Append(' ');
            if (!string.IsNullOrEmpty(q.Template?.LocationId))
                AppendLocationName(sb, q.Template.LocationId);
            sb.Append(GetQuestZonesDisplay(q)).Append(' ');
            if (!string.IsNullOrEmpty(q.Template?.TraderId))
            {
                var trObj = _tradingSession?.DisplayableTraders?.FirstOrDefault(t => t != null && t.Id == q.Template.TraderId)
                            ?? CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == q.Template.TraderId);
                sb.Append(GetTraderDisplayName(trObj, q.Template.TraderId)).Append(' ');
            }

            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (q.Conditions != null && q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var conds) && conds != null)
            {
                foreach (var cond in conds)
                {
                    if (cond == null) continue;
                    if (!string.IsNullOrEmpty(cond.FormattedDescription))
                        sb.Append(cond.FormattedDescription).Append(' ');
                    sb.Append(cond.id.ToString().Localized()).Append(' ');
                    sb.Append(Loc.ConditionText(cond)).Append(' ');

                    if (cond is EFT.Quests.ConditionHandoverItem ho && ho.target != null)
                    {
                        foreach (var tpl in ho.target)
                            sb.Append(GetCachedTemplateName(factory, tpl)).Append(' ');
                    }
                    else if (cond is EFT.Quests.ConditionFindItem fi && fi.target != null)
                    {
                        foreach (var tpl in fi.target)
                            sb.Append(GetCachedTemplateName(factory, tpl)).Append(' ');
                    }
                    else if (cond is EFT.Quests.ConditionCounterCreator cc && cc.Conditions != null)
                    {
                        foreach (var sub in cc.Conditions)
                        {
                            if (sub is EFT.Quests.ConditionLocation cl && cl.target != null)
                            {
                                foreach (var lid in cl.target)
                                    AppendLocationName(sb, lid);
                            }
                        }
                    }
                }
            }

            string res = sb.ToString().Replace('ё', 'е').Replace('Ё', 'Е');
            if (!string.IsNullOrEmpty(cacheKey))
                _questSearchCache[cacheKey] = res;
            return res;
        }

        private bool MatchesQuestSearch(Quest q, string query)
        {
            if (q == null || string.IsNullOrWhiteSpace(query)) return true;
            string normQuery = query.Replace('ё', 'е').Replace('Ё', 'Е');
            var tokens = normQuery.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) return true;

            string haystack = BuildQuestSearchHaystack(q);
            foreach (var tok in tokens)
            {
                if (haystack.IndexOf(tok, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            }
            return true;
        }

        internal static (bool Available, bool Active, bool Done) GetSubtabBlinkFlags(QuestController? qc, InventoryController? inv)
        {
            bool avail = false, active = false, done = false;
            if (qc?.Quests == null) return (false, false, false);
            var invObj = inv?.Inventory;
            List<Item>? stashItems = null;
            foreach (var q in qc.Quests)
            {
                if (q == null) continue;
                if (IsInRaidOnlyTrader(q.Template?.TraderId)) continue;
                if (q.QuestStatus == EQuestStatus.AvailableForStart) avail = true;
                else if (q.QuestStatus == EQuestStatus.AvailableForFinish) active = true;
                else if (q.QuestStatus == EQuestStatus.Started && !active)
                {
                    stashItems ??= GetAllHandoverSourceItems(invObj);
                    if (HasHandoverItemsInStash(q, stashItems))
                        active = true;
                }
                if (avail && active) break;
            }
            return (avail, active, done);
        }

        private static readonly int[] SectionModes = { 1, 0, 2 };

        private void Update()
        {
            var hdrBase = new Color(0.11f, 0.12f, 0.13f, 1f);
            for (int i = 0; i < SectionModes.Length; i++)
            {
                if (_sectionHeaderImages.TryGetValue(SectionModes[i], out var img) && img != null && img.color != hdrBase)
                    img.color = hdrBase;
            }
        }

        internal static (int Available, int Handover, int Finish) GetNavCounts(QuestController? qc, InventoryController? inv)
        {
            if (qc?.Quests == null) return (0, 0, 0);
            int avail = 0, handover = 0, finish = 0;
            var invObj = inv?.Inventory;
            Dictionary<string, int>? tplFlags = null;
            foreach (var q in qc.Quests)
            {
                if (q == null) continue;
                if (IsInRaidOnlyTrader(q.Template?.TraderId)) continue;
                if (q.QuestStatus == EQuestStatus.AvailableForStart) avail++;
                else if (q.QuestStatus == EQuestStatus.AvailableForFinish) finish++;
                else if (q.QuestStatus == EQuestStatus.Started)
                {
                    tplFlags ??= BuildHandoverTplFlags(invObj);
                    if (HasHandoverItemsInStash(q, tplFlags))
                        handover++;
                }
            }
            return (avail, handover, finish);
        }

        // Bit 1 = any item present, Bit 2 = Found-in-Raid item present
        private static Dictionary<string, int> BuildHandoverTplFlags(EFT.InventoryLogic.Inventory? inv)
        {
            var flags = new Dictionary<string, int>(256, StringComparer.OrdinalIgnoreCase);
            if (inv == null) return flags;
            void AddFrom(CompoundItem? root)
            {
                if (root == null) return;
                foreach (var it in root.GetAllItems())
                {
                    if (it == null || ReferenceEquals(it, root)) continue;
                    string tpl = it.StringTemplateId;
                    if (string.IsNullOrEmpty(tpl)) continue;
                    int bit = it.SpawnedInSession ? 3 : 1;
                    if (flags.TryGetValue(tpl, out int prev))
                    {
                        if ((prev & bit) != bit)
                            flags[tpl] = prev | bit;
                    }
                    else
                    {
                        flags[tpl] = bit;
                    }
                }
            }
            AddFrom(inv.Stash);
            AddFrom(inv.QuestRaidItems);
            AddFrom(inv.QuestStashItems);
            return flags;
        }

        private static bool HasHandoverItemsInStash(Quest q, Dictionary<string, int> tplFlags)
        {
            if (tplFlags.Count == 0 || q.Conditions == null) return false;
            if (!q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var condList) || condList == null) return false;
            for (int c = 0; c < condList.Count; c++)
            {
                if (condList[c] is not EFT.Quests.ConditionHandoverItem cond) continue;
                double cur = q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) ? chk.CurrentValue : 0;
                if (cond.value - cur <= 0 || cond.target == null || cond.target.Length == 0) continue;

                int reqMask = cond.onlyFoundInRaid ? 2 : 1;
                HashSet<string>? targets = null;
                if (cond.target.Length > 1 && !_condTargetsCache.TryGetValue(cond, out targets))
                {
                    targets = new HashSet<string>(cond.target, StringComparer.OrdinalIgnoreCase);
                    _condTargetsCache[cond] = targets;
                }

                foreach (var kv in tplFlags)
                {
                    if ((kv.Value & reqMask) == 0) continue;
                    var ancestors = GetTemplateAncestors(kv.Key);
                    if (cond.target.Length == 1)
                    {
                        if (ancestors.Contains(cond.target[0])) return true;
                    }
                    else
                    {
                        for (int t = 0; t < cond.target.Length; t++)
                        {
                            if (ancestors.Contains(cond.target[t])) return true;
                        }
                    }
                }
            }
            return false;
        }

        internal static List<Item> GetAllHandoverSourceItems(EFT.InventoryLogic.Inventory? inv)
        {
            var list = new List<Item>();
            if (inv == null) return list;
            void AddFrom(CompoundItem? root)
            {
                if (root == null) return;
                foreach (var it in root.GetAllItems())
                    if (it != null && !ReferenceEquals(it, root)) list.Add(it);
            }
            AddFrom(inv.Stash);
            AddFrom(inv.QuestRaidItems);
            AddFrom(inv.QuestStashItems);
            return list;
        }

        internal static bool HasBlinkCondition(QuestController? qc, InventoryController? inv)
        {
            var (avail, active, done) = GetSubtabBlinkFlags(qc, inv);
            return avail || active || done;
        }

        private static readonly Dictionary<EFT.Quests.ConditionHandoverItem, HashSet<string>> _condTargetsCache = new();
        private static readonly Dictionary<string, HashSet<string>> _tplAncestorsCache = new(StringComparer.OrdinalIgnoreCase);

        private static HashSet<string> GetTemplateAncestors(string tplId)
        {
            if (_tplAncestorsCache.TryGetValue(tplId, out var cached))
                return cached;

            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { tplId };
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instantiated
                ? Comfort.Common.Singleton<EFT.ItemFactory>.Instance
                : null;
            if (factory != null)
            {
                string? curId = tplId;
                int guard = 0;
                while (!string.IsNullOrEmpty(curId) && guard++ < 16)
                {
                    set.Add(curId!);
                    if (!factory.ItemTemplates.TryGetValue(curId, out var tpl) || tpl == null) break;
                    curId = tpl.ParentId;
                }
            }

            if (Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instantiated)
            {
                var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
                var node = hb?.StructuredItems?[tplId];
                int guard = 0;
                while (node != null && guard++ < 16)
                {
                    if (!string.IsNullOrEmpty(node.Data?.Id)) set.Add(node.Data.Id);
                    string? pId = node.Data?.ParentId;
                    if (string.IsNullOrEmpty(pId)) break;
                    set.Add(pId!);
                    node = hb?.StructuredItems?[pId];
                }
            }

            _tplAncestorsCache[tplId] = set;
            return set;
        }

        internal static bool DoesItemMatchHandoverCondition(EFT.Quests.ConditionHandoverItem? cond, Item? item)
        {
            if (cond == null || item == null || cond.target == null || cond.target.Length == 0)
                return false;
            if (cond.onlyFoundInRaid && !item.SpawnedInSession)
                return false;

            string tplId = item.StringTemplateId;
            if (string.IsNullOrEmpty(tplId)) return false;

            var ancestors = GetTemplateAncestors(tplId);
            if (cond.target.Length == 1)
                return ancestors.Contains(cond.target[0]);

            if (!_condTargetsCache.TryGetValue(cond, out var targets))
            {
                targets = new HashSet<string>(cond.target, StringComparer.OrdinalIgnoreCase);
                _condTargetsCache[cond] = targets;
            }

            for (int i = 0; i < cond.target.Length; i++)
            {
                if (ancestors.Contains(cond.target[i]))
                    return true;
            }
            return false;
        }

        internal static bool HasHandoverItemsInStash(Quest q, List<Item>? stashItems)
        {
            if (stashItems == null || stashItems.Count == 0 || q.Conditions == null) return false;
            if (!q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var condList) || condList == null) return false;
            foreach (var cond in condList.OfType<EFT.Quests.ConditionHandoverItem>())
            {
                double cur = q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) ? chk.CurrentValue : 0;
                if (cond.value - cur <= 0 || cond.target == null || cond.target.Length == 0) continue;
                if (stashItems.Any(it => DoesItemMatchHandoverCondition(cond, it)))
                    return true;
            }
            return false;
        }

        private void RenderAllTasksInRightPanel(IEnumerable<Quest> filteredQuests)
        {
            if (_conditionsContainer == null) return;
            _detailTitle.text = Loc.T("ВСЕ ЗАДАЧИ", "ALL TASKS");
            _detailBody.text = "";
            _detailDesc.text = "";
            _actionBtn.gameObject.SetActive(false);

            for (int i = _conditionsContainer.childCount - 1; i >= 0; i--)
                Destroy(_conditionsContainer.GetChild(i).gameObject);
            if (_rewardsContainer != null)
            {
                for (int i = _rewardsContainer.childCount - 1; i >= 0; i--)
                    Destroy(_rewardsContainer.GetChild(i).gameObject);
            }

            _lastAllTasksQuests.Clear();
            foreach (var q in filteredQuests)
            {
                if (q.Conditions == null || !q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var conds) || conds == null)
                    continue;
                string qName = Loc.QuestName(q);
                bool addedQuestHeader = false;
                foreach (var cond in conds)
                {
                    if (cond == null || q.IsConditionDone(cond)) continue;
                    if (!addedQuestHeader)
                    {
                        _lastAllTasksQuests.Add(q);
                        addedQuestHeader = true;
                    }
                    double cur = q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) ? chk.CurrentValue : 0;
                    string cTitle = Loc.ConditionText(cond);

                    var row = FastMenuWidgets.CreateRect("AllTaskRow", _conditionsContainer, Vector2.zero, Vector2.one, Color.clear);
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = 30f;
                    rle.minHeight = 26f;

                    var txt = FastMenuWidgets.CreateText(row.transform, _font,
                        $"<color=#E0C060>[{qName}]</color> [{cur:0.#}/{cond.value:0.#}] {cTitle}", 12f,
                        new Vector2(0f, 0f), new Vector2(1f, 1f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                    txt.enableWordWrapping = true;
                }
            }
        }

        private static bool TryGetQuestRemainingSeconds(Quest? q, out long remSec, out long expUnix)
        {
            remSec = 0;
            expUnix = 0;
            if (q == null || q.QuestStatus == EQuestStatus.Success || q.QuestStatus == EQuestStatus.Fail)
                return false;
            long rawExp = q is EFT.Quests.DailyQuest dq && dq.ExpirationDate > 0 ? dq.ExpirationDate : q.FailTime;
            if (rawExp <= 1_000_000_000L) return false;
            expUnix = rawExp;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            remSec = Math.Max(0L, expUnix - now);
            return true;
        }

        private static string FormatQuestRemainingShort(long remSec)
        {
            if (remSec <= 0) return Loc.T("0м", "0m");
            long days = remSec / 86400;
            long hours = (remSec % 86400) / 3600;
            long mins = (remSec % 3600) / 60;
            if (days > 0) return Loc.T($"{days}д {hours}ч", $"{days}d {hours}h");
            if (hours > 0) return Loc.T($"{hours}ч {mins}м", $"{hours}h {mins}m");
            if (mins > 0) return Loc.T($"{mins}м", $"{mins}m");
            return Loc.T("<1м", "<1m");
        }

        private void SelectQuest(Quest q)
        {
            _selectedQuest = q;
            _detailTitle.text = Loc.QuestName(q);

            string statusRu = q.QuestStatus switch
            {
                EQuestStatus.AvailableForStart => Loc.T("Доступен", "Available"),
                EQuestStatus.Started => Loc.T("Активен", "Active"),
                EQuestStatus.AvailableForFinish => Loc.T("Можно завершить", "Ready to complete"),
                EQuestStatus.Success => Loc.T("Завершён", "Completed"),
                EQuestStatus.Fail => Loc.Eft("EEventState/SummonFailed"),
                _ => q.QuestStatus.ToString()
            };
            string expLine = "";
            if (TryGetQuestRemainingSeconds(q, out long remSec, out long expUnix))
            {
                var expLocal = DateTimeOffset.FromUnixTimeSeconds(expUnix).LocalDateTime;
                string remShort = FormatQuestRemainingShort(remSec);
                expLine = remSec > 0
                    ? $"\n<color=#E0A850>{Loc.T("Оперативное задание — закончится через:", "Operational task — expires in:")} {remShort} ({expLocal:dd.MM HH:mm})</color>"
                    : $"\n<color=#E05050>{Loc.T("Оперативное задание — время на выполнение истекло", "Operational task — expired")}</color>";
            }
            string trName = "";
            if (!string.IsNullOrEmpty(q.Template?.TraderId))
            {
                var trObj = _tradingSession?.DisplayableTraders?.FirstOrDefault(t => t != null && t.Id == q.Template.TraderId)
                            ?? CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == q.Template.TraderId);
                trName = GetTraderDisplayName(trObj, q.Template.TraderId);
            }
            string zonesDisp = GetQuestZonesDisplay(q);
            string infoMeta = (!string.IsNullOrEmpty(trName)
                ? $"<color=#9E9888>{Loc.T("Торговец:", "Trader:")}</color> {trName}   |   "
                : "") +
                $"<color=#9E9888>{Loc.T("Локация:", "Location:")}</color> {zonesDisp}\n";
            _detailBody.text = $"<color=#9E9888>{Loc.T("Статус:", "Status:")}</color> {statusRu}\n{infoMeta}{expLine.TrimStart('\n')}{(string.IsNullOrEmpty(expLine) ? "" : "\n")}<color=#E0C060>{Loc.T("ЗАДАЧИ:", "TASKS:")}</color>";

            for (int i = _conditionsContainer.childCount - 1; i >= 0; i--)
                Destroy(_conditionsContainer.GetChild(i).gameObject);

            if (q.Conditions != null && q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var conds) && conds.Count > 0)
            {
                foreach (var cond in conds)
                {
                    if (cond == null) continue;
                    bool done = q.IsConditionDone(cond);
                    double cur = q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) ? chk.CurrentValue : 0;
                    string title = Loc.ConditionText(cond);
                    string col = done ? "#7CC850" : "#D6CFC0";
                    string mark = done ? "✓" : $"{cur:0.#}/{cond.value:0.#}";

                    var row = FastMenuWidgets.CreateRect("CondRow", _conditionsContainer, Vector2.zero, Vector2.one, Color.clear);
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = 24f;
                    rle.minHeight = 22f;

                    var txt = FastMenuWidgets.CreateText(row.transform, _font, $"<color={col}>• [{mark}] {title}</color>", 12.5f,
                        new Vector2(0f, 0f), new Vector2(1f, 1f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                    txt.enableWordWrapping = true;
                }
            }

            string qDesc = Loc.QuestDesc(q);
            bool hasDesc = !string.IsNullOrEmpty(qDesc);
            _detailDesc.gameObject.SetActive(hasDesc);
            _detailDesc.text = hasDesc ? qDesc : "";
            RenderQuestRewardsAndNext(q);

            bool allCondsDone = q.Conditions != null &&
                q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var finConds) &&
                finConds != null && finConds.Count > 0 &&
                finConds.All(c => c == null || q.IsConditionDone(c));

            var stashItems = GetAllHandoverSourceItems(CustomDragState.EftSession?.Profile?.Inventory);

            bool inRaidOnly = IsInRaidOnlyTrader(q.Template?.TraderId);
            if (inRaidOnly)
            {
                _actionBtn.gameObject.SetActive(true);
                _actionBtn.interactable = false;
                _actionBtnText.text = Loc.T("ТОЛЬКО В РЕЙДЕ", "IN-RAID ONLY");
            }
            else if (q.QuestStatus == EQuestStatus.AvailableForStart)
            {
                _actionBtn.gameObject.SetActive(true);
                _actionBtn.interactable = true;
                _actionBtnText.text = Loc.Eft("ACCEPT");
            }
            else if (q.QuestStatus == EQuestStatus.AvailableForFinish || (q.QuestStatus == EQuestStatus.Started && allCondsDone))
            {
                _actionBtn.gameObject.SetActive(true);
                _actionBtn.interactable = true;
                _actionBtnText.text = Loc.Eft("COMPLETE", "ЗАВЕРШИТЬ КВЕСТ", "COMPLETE");
            }
            else if (q.QuestStatus == EQuestStatus.Started && HasHandoverItemsInStash(q, stashItems))
            {
                _actionBtn.gameObject.SetActive(true);
                _actionBtn.interactable = true;
                _actionBtnText.text = Loc.Eft("HAND OVER", "СДАТЬ ПРЕДМЕТЫ", "HAND OVER");
            }
            else
            {
                _actionBtn.gameObject.SetActive(false);
            }

            if (_bodyContent != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_bodyContent);
        }

        private void RenderQuestRewardsAndNext(Quest q)
        {
            if (_rewardsContainer == null) return;
            for (int i = _rewardsContainer.childCount - 1; i >= 0; i--)
                Destroy(_rewardsContainer.GetChild(i).gameObject);

            if (q.QuestStatus == EQuestStatus.AvailableForStart &&
                q.Template?.Rewards != null &&
                q.Template.Rewards.TryGetValue(EQuestStatus.Started, out var startRew) &&
                startRew != null && startRew.Count > 0)
            {
                RenderRewardBlock(Loc.T("ВЫДАЁТСЯ ДЛЯ КВЕСТА (ПРИ СТАРТЕ):", "QUEST STARTER GEAR (GIVEN ON ACCEPT):"), q, EQuestStatus.Started);
            }

            RenderRewardBlock(Loc.T("НАГРАДА ЗА КВЕСТ:", "QUEST REWARDS:"), q, EQuestStatus.Success);

            bool hasStarterRewards = q.Template?.Rewards != null &&
                                     q.Template.Rewards.TryGetValue(EQuestStatus.Started, out var srCheck) &&
                                     srCheck != null && srCheck.Count > 0;
            if (q.QuestStatus == EQuestStatus.Success ||
                ((q.QuestStatus == EQuestStatus.Started || q.QuestStatus == EQuestStatus.AvailableForFinish) && hasStarterRewards))
            {
                string traderId = q.Template?.TraderId ?? "";
                var trObj = _tradingSession?.DisplayableTraders?.FirstOrDefault(t => t != null && t.Id == traderId)
                            ?? CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == traderId);
                string traderName = GetTraderDisplayName(trObj, traderId);
                _ = LoadAndRenderClaimableQuestRewardsAsync(q, traderId, traderName, appendAtTop: true);
            }

            if (_questController?.Quests != null)
            {
                var nextQuests = _questController.Quests.Where(nq =>
                    nq?.Conditions != null &&
                    nq.Conditions.TryGetValue(EQuestStatus.AvailableForStart, out var startConds) &&
                    startConds != null &&
                    startConds.OfType<EFT.Quests.ConditionQuest>().Any(cq => string.Equals(cq.target, q.Id, StringComparison.OrdinalIgnoreCase))
                ).ToList();

                if (nextQuests.Count > 0)
                {
                    foreach (var nq in nextQuests)
                    {
                        string nqName = Loc.QuestName(nq);
                        RenderRewardBlock(Loc.T($"СЛЕДУЮЩИЙ КВЕСТ: {nqName} — НАГРАДЫ:", $"NEXT QUEST: {nqName} — REWARDS:"), nq);
                    }
                }
            }
        }

        private static Item? CreateAssembledRewardItem(JsonType.FlatItem[] flatItems, EFT.ItemFactory factory)
        {
            if (flatItems == null || flatItems.Length == 0 || factory == null) return null;
            var byId = new Dictionary<string, Item>(flatItems.Length);
            Item? rootItem = null;
            foreach (var fi in flatItems)
            {
                if (fi == null) continue;
                var created = factory.CreateItem(MongoID.Generate(), fi._tpl, null);
                if (created == null) continue;
                byId[fi._id.ToString()] = created;
                if (!fi.parentId.HasValue && rootItem == null)
                    rootItem = created;
            }
            if (rootItem == null)
                rootItem = byId.Values.FirstOrDefault();

            foreach (var fi in flatItems)
            {
                if (fi == null || !fi.parentId.HasValue || string.IsNullOrEmpty(fi.slotId)) continue;
                if (!byId.TryGetValue(fi._id.ToString(), out var child)) continue;
                if (!byId.TryGetValue(fi.parentId.Value.ToString(), out var parent)) continue;
                if (parent is CompoundItem pc && pc.Slots != null)
                {
                    var slot = pc.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, fi.slotId, StringComparison.OrdinalIgnoreCase));
                    if (slot != null && slot.ContainedItem == null)
                    {
                        try { slot.AddWithoutRestrictions(child); } catch { }
                    }
                }
            }
            return rootItem;
        }

        private void RenderRewardBlock(string header, Quest q, EQuestStatus rewardStatus = EQuestStatus.Success)
        {
            var rewards = q.Template?.Rewards != null && q.Template.Rewards.TryGetValue(rewardStatus, out var list) ? list : null;
            var hdr = FastMenuWidgets.CreateText(_rewardsContainer, _font, $"<color=#E0C060>{header}</color>", 12.5f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextGold);

            if (rewards == null || rewards.Count == 0)
            {
                FastMenuWidgets.CreateText(_rewardsContainer, _font, Loc.T("  Нет данных о наградах", "  No reward data"), 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);
                return;
            }

            var textLines = new List<string>();
            var rewardItems = new List<Item>();
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;

            foreach (var r in rewards)
            {
                if (r == null) continue;
                if (r.unknown)
                {
                    textLines.Add(Loc.T("<color=#E0C060>• ??? (скрытая награда)</color>", "<color=#E0C060>• ??? (hidden reward)</color>"));
                    continue;
                }

                switch (r.type)
                {
                    case EFT.Quests.ERewardType.Experience:
                        textLines.Add(Loc.T($"• Опыт: +{r.value:N0} XP", $"• Experience: +{r.value:N0} XP"));
                        break;
                    case EFT.Quests.ERewardType.TraderStanding:
                    case EFT.Quests.ERewardType.TraderStandingRestore:
                        {
                            var trObj = !string.IsNullOrEmpty(r.target)
                                ? (_tradingSession?.DisplayableTraders?.FirstOrDefault(t => t != null && t.Id == r.target)
                                   ?? CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == r.target))
                                : null;
                            string trName = !string.IsNullOrEmpty(r.target)
                                ? GetTraderDisplayName(trObj, r.target)
                                : Loc.T("торговца", "trader");
                            textLines.Add(Loc.T($"• Репутация ({trName}): {r.value:+0.##;-0.##}", $"• Standing ({trName}): {r.value:+0.##;-0.##}"));
                            break;
                        }
                    case EFT.Quests.ERewardType.TraderUnlock:
                        {
                            var trObj = !string.IsNullOrEmpty(r.target)
                                ? (_tradingSession?.DisplayableTraders?.FirstOrDefault(t => t != null && t.Id == r.target)
                                   ?? CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == r.target))
                                : null;
                            string trName = !string.IsNullOrEmpty(r.target)
                                ? GetTraderDisplayName(trObj, r.target)
                                : Loc.T("нового торговца", "new trader");
                            textLines.Add(Loc.T($"• Открытие торговца: {trName}", $"• Unlock trader: {trName}"));
                            break;
                        }
                    case EFT.Quests.ERewardType.Skill:
                        textLines.Add(Loc.T($"• Навык {r.target}: +{r.value:0.#}", $"• Skill {r.target}: +{r.value:0.#}"));
                        break;
                    case EFT.Quests.ERewardType.StashRows:
                        textLines.Add(Loc.T($"• Расширение схрона: +{r.value:0} строк", $"• Stash expansion: +{r.value:0} rows"));
                        break;
                    case EFT.Quests.ERewardType.Pockets:
                        textLines.Add(Loc.T("• Расширение карманов", "• Pockets expansion"));
                        break;
                    case EFT.Quests.ERewardType.Achievement:
                        textLines.Add(Loc.T("• Достижение", "• Achievement"));
                        break;
                    case EFT.Quests.ERewardType.ExtraDailyQuest:
                        textLines.Add(Loc.T($"• Доп. ежедневный квест: +{r.value:0}", $"• Extra daily quest: +{r.value:0}"));
                        break;
                    case EFT.Quests.ERewardType.CustomizationDirect:
                    case EFT.Quests.ERewardType.CustomizationOffer:
                    case EFT.Quests.ERewardType.Customization:
                        textLines.Add(Loc.T("• Кастомизация / одежда", "• Customization / clothing"));
                        break;
                    case EFT.Quests.ERewardType.Item:
                    case EFT.Quests.ERewardType.Preset:
                        {
                            Item? created = null;
                            if (r.items != null && r.items.Length > 0 && factory != null)
                                created = CreateAssembledRewardItem(r.items, factory);
                            else if (!string.IsNullOrEmpty(r.target) && factory != null)
                                created = factory.CreateItem(MongoID.Generate(), r.target, null);

                            if (created != null)
                            {
                                if (r.value > 1) created.StackObjectsCount = (int)r.value;
                                rewardItems.Add(created);
                            }
                            else
                            {
                                textLines.Add(Loc.T($"• Предмет x{Math.Max(1, (int)r.value)}", $"• Item x{Math.Max(1, (int)r.value)}"));
                            }
                            break;
                        }
                    case EFT.Quests.ERewardType.AssortmentUnlock:
                        {
                            var trObj = !string.IsNullOrEmpty(r.traderId)
                                ? (_tradingSession?.DisplayableTraders?.FirstOrDefault(t => t != null && t.Id == r.traderId)
                                   ?? CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == r.traderId))
                                : null;
                            string trName = !string.IsNullOrEmpty(r.traderId)
                                ? GetTraderDisplayName(trObj, r.traderId)
                                : Loc.T("торговца", "trader");
                            string lv = r.loyaltyLevel > 0 ? Loc.T($" (Ур. {r.loyaltyLevel})", $" (LL{r.loyaltyLevel})") : "";
                            string? itemName = null;
                            if (r.items != null && r.items.Length > 0)
                                itemName = Loc.TplShortName(r.items[0]._tpl);
                            else if (!string.IsNullOrEmpty(r.target))
                                itemName = Loc.TplShortName(r.target);
                            textLines.Add(Loc.T($"• Открытие покупки у {trName}{lv}: {itemName ?? "товар"}", $"• Assortment unlock ({trName}{lv}): {itemName ?? "item"}"));
                            break;
                        }
                    case EFT.Quests.ERewardType.ProductionScheme:
                        {
                            string? itemName = null;
                            if (r.items != null && r.items.Length > 0)
                                itemName = Loc.TplShortName(r.items[0]._tpl);
                            else if (!string.IsNullOrEmpty(r.target))
                                itemName = Loc.TplShortName(r.target);
                            textLines.Add(Loc.T($"• Новый крафт в Убежище: {itemName ?? "рецепт"}", $"• Hideout craft unlock: {itemName ?? "recipe"}"));
                            break;
                        }
                    default:
                        if (!string.IsNullOrEmpty(r.target) && factory != null)
                        {
                            var it = factory.CreateItem(MongoID.Generate(), r.target, null);
                            if (it != null) textLines.Add(Loc.T($"• Разблокировка: {Loc.ItemShortName(it)}", $"• Unlock: {Loc.ItemShortName(it)}"));
                            else textLines.Add($"• {r.type}: {r.value:0.#}");
                        }
                        else
                        {
                            textLines.Add($"• {r.type}: {r.value:0.#}");
                        }
                        break;
                }
            }

            if (textLines.Count > 0)
            {
                var txt = FastMenuWidgets.CreateText(_rewardsContainer, _font, string.Join("\n", textLines), 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
                txt.enableWordWrapping = true;
            }

            if (rewardItems.Count > 0)
            {
                float cell = CustomDragState.CurrentStashCellSize;
                int cols = 6;
                var packed = FastMenuWidgets.PackItemsTight(rewardItems, x => x, cols, out _);
                int actualRows = packed.Count == 0 ? 1 : packed.Max(p => p.Y + p.H);
                var gridBox = FastMenuWidgets.CreateRect("RewardItemsGrid", _rewardsContainer, Vector2.zero, Vector2.one, Color.clear);
                var gle = gridBox.AddComponent<LayoutElement>();
                gle.preferredHeight = Math.Max(1, actualRows) * cell + 4f;
                gle.minHeight = gle.preferredHeight;
                var gridRt = gridBox.GetComponent<RectTransform>();

                foreach (var p in packed)
                {
                    var capturedIt = p.Entry;
                    string? lbl = capturedIt.StackObjectsCount > 1 ? $"{capturedIt.StackObjectsCount}" : null;
                    var tile = FastMenuWidgets.SpawnStashStyleTile(gridRt, capturedIt, p.X, p.Y, p.W, p.H, cell, _font,
                        lbl, FastMenuWidgets.BorderOlive, null);
                    var hover = tile.AddComponent<RagfairOfferHover>();
                    hover.Item = capturedIt;
                    hover.CanvasRoot = transform.root;
                    hover.Font = _font;
                }
            }
        }

        private void CompleteSingleCondition(Quest q, EFT.Quests.Condition cond)
        {
            if (q == null || cond == null) return;
            try
            {
                if (q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) && chk != null)
                {
                    chk.SetCurrentValueGetter(_ => cond.value);
                    chk.CallConditionChanged();
                }
                q.CompletedConditions?.Add(cond.id);
                q.CheckForStatusChange(true, true);
                if (q.QuestStatus == EQuestStatus.Started &&
                    q.Conditions != null &&
                    q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var finConds) &&
                    finConds != null && finConds.Count > 0 &&
                    finConds.All(c => c == null || q.IsConditionDone(c)))
                {
                    q.SetStatus(EQuestStatus.AvailableForFinish, true, true);
                }
                q.CallOnConditionChangedEvent(q);
                Refresh();
                if (!_tasksOnlyMode) SelectQuest(q);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FastMenu] CompleteSingleCondition error: {ex.Message}");
            }
        }


        private Quest? _justFinishedQuest;

        private async void OnActionClicked()
        {
            if (_selectedQuest == null || _questController == null) return;
            var q = _selectedQuest;
            if (!IsTraderUnlockedForQuest(q.Template?.TraderId)) return;
            bool finishedNow = false;
            if (q.QuestStatus == EQuestStatus.AvailableForStart)
            {
                await _questController.AcceptQuest(q, true);
                FastMenuUI.MarkNavScanDirty();
            }
            else if (q.QuestStatus == EQuestStatus.AvailableForFinish ||
                     (q.QuestStatus == EQuestStatus.Started &&
                      q.Conditions != null &&
                      q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var fc) &&
                      fc != null && fc.Count > 0 && fc.All(c => c == null || q.IsConditionDone(c))))
            {
                if (q.QuestStatus != EQuestStatus.AvailableForFinish)
                    q.SetStatus(EQuestStatus.AvailableForFinish, true, true);
                var finishRes = await _questController.FinishQuest(q, true);
                if (finishRes.Succeeded)
                {
                    finishedNow = true;
                    FastMenuUI.MarkNavScanDirty();
                    RefreshTraderReputationBadges();
                    CustomDragState.OnRefreshRequested?.Invoke();
                }
                else
                {
                    Debug.LogWarning($"[FastMenu] FinishQuest failed for {q.Id}: {finishRes.Error}");
                    if (_detailDesc != null)
                        _detailDesc.text = Loc.T($"Ошибка сдачи квеста: {finishRes.Error}", $"Failed to complete quest: {finishRes.Error}");
                }
            }
            else if (q.QuestStatus == EQuestStatus.Started && q.Conditions != null &&
                     q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var condList) && condList != null)
            {
                var stashItems = GetAllHandoverSourceItems(CustomDragState.EftSession?.Profile?.Inventory);
                foreach (var cond in condList.OfType<ConditionHandoverItem>())
                {
                    double cur = q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) ? chk.CurrentValue : 0;
                    int need = (int)Math.Ceiling(cond.value - cur);
                    if (need <= 0 || cond.target == null || cond.target.Length == 0) continue;

                    var matched = new List<Item>();
                    int collected = 0;
                    foreach (var it in stashItems)
                    {
                        if (!DoesItemMatchHandoverCondition(cond, it)) continue;
                        matched.Add(it);
                        collected += Math.Max(1, it.StackObjectsCount);
                        if (collected >= need) break;
                    }
                    if (matched.Count == 0) continue;
                    var res = await _questController.HandoverItem(q, cond, matched.ToArray(), true);
                    if (res.Succeed)
                    {
                        foreach (var m in matched) stashItems.Remove(m);
                        FastMenuUI.MarkNavScanDirty();
                    }
                }
                CustomDragState.OnRefreshRequested?.Invoke();
            }

            if (finishedNow)
            {
                _justFinishedQuest = q;
                Refresh();
                _justFinishedQuest = null;
                ShowQuestCompletionMessages(q);
            }
            else
            {
                Refresh();
                if (q.QuestStatus != EQuestStatus.Success)
                    SelectQuest(q);
            }
        }

        private void ShowQuestCompletionMessages(Quest q)
        {
            string qName = Loc.QuestName(q);
            string traderId = q.Template?.TraderId ?? "";
            var trObj = _tradingSession?.DisplayableTraders?.FirstOrDefault(t => t != null && t.Id == traderId)
                        ?? CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == traderId);
            string traderName = GetTraderDisplayName(trObj, traderId);

            if (_detailTitle != null)
                _detailTitle.text = $"{qName}  —  {Loc.T("ЗАВЕРШЁН", "COMPLETED")}";

            string successMsg = Loc.QuestSuccessMsg(q);
            if (string.IsNullOrWhiteSpace(successMsg) || successMsg == q.Template?.SuccessMessageText)
                successMsg = Loc.T("Задание успешно выполнено!", "Quest completed successfully!");

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"<b>{traderName}:</b>");
            sb.AppendLine(successMsg);

            if (_detailBody != null)
                _detailBody.text = sb.ToString();
            if (_detailDesc != null)
                _detailDesc.text = Loc.T("Награды отправлены в сообщения от торговца.", "Rewards have been sent to trader messages.");
            if (_actionBtn != null)
                _actionBtn.gameObject.SetActive(false);

            if (_conditionsContainer != null)
            {
                for (int i = _conditionsContainer.childCount - 1; i >= 0; i--)
                    Destroy(_conditionsContainer.GetChild(i).gameObject);
            }

            _ = LoadAndRenderClaimableQuestRewardsAsync(q, traderId, traderName);
        }

        private async System.Threading.Tasks.Task TryHandoverDraggedItemAsync()
        {
            var dragged = CustomDragState.DraggedItem;
            if (dragged == null || _selectedQuest == null || _questController == null) return;
            if (_selectedQuest.QuestStatus != EQuestStatus.Started || _selectedQuest.Conditions == null) return;
            if (!_selectedQuest.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var condList) || condList == null) return;

            var items = (CustomDragState.DraggedGroup.Count > 1)
                ? CustomDragState.DraggedGroup.Where(x => x != null).ToList()
                : new List<Item> { dragged };
            if (items.Count == 0) return;

            CustomDragState.EndDrag();
            int handedOver = 0;
            string? lastErr = null;
            foreach (var item in items)
            {
                if (_selectedQuest.QuestStatus != EQuestStatus.Started) break;
                foreach (var cond in condList.OfType<ConditionHandoverItem>())
                {
                    if (_selectedQuest.IsConditionDone(cond)) continue;
                    if (!DoesItemMatchHandoverCondition(cond, item)) continue;

                    var res = await _questController.HandoverItem(_selectedQuest, cond, new[] { item }, true);
                    if (res.Succeed)
                        handedOver++;
                    else
                        lastErr = res.Error;
                    break;
                }
            }

            if (handedOver > 0)
            {
                FastMenuUI.MarkNavScanDirty();
                CustomDragState.OnRefreshRequested?.Invoke();
                Refresh();
                SelectQuest(_selectedQuest);
            }
            else if (!string.IsNullOrEmpty(lastErr))
            {
                FastMenuUI.ShowBottomRightToast(lastErr);
            }
        }

        private void ApplyCompletedQuestRowHighlight(Quest q, bool hasUnclaimed)
        {
            if (!_completedQuestRows.TryGetValue(q, out var row)) return;
            if (row.Label != null)
                row.Label.color = hasUnclaimed ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextBeige;
            if (row.Bg != null)
                row.Bg.color = hasUnclaimed ? new Color(0.08f, 0.22f, 0.10f, 0.95f) : FastMenuWidgets.BtnNormal;
            if (row.Border != null)
                row.Border.effectColor = hasUnclaimed ? FastMenuWidgets.TextGreen : FastMenuWidgets.BorderOlive;
        }

        private async System.Threading.Tasks.Task HighlightCompletedQuestsWithRewardsAsync(List<Quest> quests, int version)
        {
            var session = CustomDragState.EftSession;
            var social = session != null
                ? HarmonyLib.AccessTools.Property(session.GetType(), "SocialNetwork")?.GetValue(session) as SocialNetwork
                : null;
            if (social == null) return;

            var traderNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (_tradingSession?.DisplayableTraders != null)
            {
                foreach (var t in _tradingSession.DisplayableTraders)
                {
                    if (t != null && !string.IsNullOrEmpty(t.Id))
                        traderNames[t.Id] = GetTraderDisplayName(t, t.Id);
                }
            }

            var unclaimed = await CustomMessagesView.GetQuestsWithUnclaimedRewardsAsync(
                social, quests, tid => traderNames.TryGetValue(tid, out var nm) ? nm : tid);

            if (this == null || version != _completedHighlightVersion || !(_sectionOpen.TryGetValue(2, out var doneStillOpen) && doneStillOpen)) return;

            foreach (var q in quests)
            {
                bool has = unclaimed.Contains(q);
                ApplyCompletedQuestRowHighlight(q, has);
            }
        }

        private async System.Threading.Tasks.Task LoadAndRenderClaimableQuestRewardsAsync(Quest q, string traderId, string traderName, bool appendAtTop = false)
        {
            if (_rewardsContainer == null) return;
            var session = CustomDragState.EftSession;
            var social = session != null ? HarmonyLib.AccessTools.Property(session.GetType(), "SocialNetwork")?.GetValue(session) as SocialNetwork : null;
            var invCtrl = CustomDragState.InvController;
            if (social == null || invCtrl == null) return;

            if (!appendAtTop)
                await System.Threading.Tasks.Task.Delay(250);

            var items = await CustomMessagesView.GetQuestUnclaimedItemsAsync(social, traderId, traderName, q);
            if (this == null || _rewardsContainer == null || _selectedQuest != q) return;
            ApplyCompletedQuestRowHighlight(q, items.Count > 0);

            var oldBlock = _rewardsContainer.Find("ClaimableRewardsBlock");
            if (oldBlock != null) Destroy(oldBlock.gameObject);

            if (!appendAtTop)
            {
                for (int i = _rewardsContainer.childCount - 1; i >= 0; i--)
                    Destroy(_rewardsContainer.GetChild(i).gameObject);
            }

            if (items.Count == 0) return;

            var block = FastMenuWidgets.CreateRect("ClaimableRewardsBlock", _rewardsContainer, Vector2.zero, Vector2.one, Color.clear);
            block.GetComponent<Image>().raycastTarget = false;
            var bvlg = block.AddComponent<VerticalLayoutGroup>();
            bvlg.spacing = 4f;
            bvlg.childControlWidth = true;
            bvlg.childControlHeight = true;
            bvlg.childForceExpandWidth = true;
            bvlg.childForceExpandHeight = false;
            block.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            if (appendAtTop) block.transform.SetSiblingIndex(0);

            var hdrRow = FastMenuWidgets.CreateRect("HdrRow", block.transform, Vector2.zero, Vector2.one, Color.clear);
            hdrRow.GetComponent<Image>().raycastTarget = false;
            hdrRow.AddComponent<LayoutElement>().preferredHeight = 24f;

            string claimHdrText = (q.QuestStatus == EQuestStatus.Started || q.QuestStatus == EQuestStatus.AvailableForFinish)
                ? Loc.T("ВЫДАЁТСЯ ДЛЯ КВЕСТА (ПРИ СТАРТЕ):", "QUEST STARTER GEAR (GIVEN ON ACCEPT):")
                : Loc.T("НАГРАДА ЗА КВЕСТ:", "QUEST REWARDS:");
            FastMenuWidgets.CreateText(hdrRow.transform, _font, claimHdrText, 12f,
                new Vector2(0f, 0f), new Vector2(0.76f, 1f), TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var claimAllBtn = FastMenuWidgets.CreateButton(hdrRow.transform, _font, Loc.Eft("RECEIVE ALL"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                {
                    foreach (var it in items.ToList())
                    {
                        await CustomMessagesView.ClaimAttachmentItemAsync(invCtrl, it);
                    }
                    CustomDragState.OnRefreshRequested?.Invoke();
                    _ = LoadAndRenderClaimableQuestRewardsAsync(q, traderId, traderName, appendAtTop);
                });
            var cabrt = claimAllBtn.GetComponent<RectTransform>();
            cabrt.anchorMin = new Vector2(0.78f, 0.05f);
            cabrt.anchorMax = new Vector2(1f, 0.95f);
            cabrt.offsetMin = Vector2.zero;
            cabrt.offsetMax = Vector2.zero;

            var rowHost = FastMenuWidgets.CreateRect("QuestRewardItemsRow", block.transform, Vector2.zero, Vector2.one, Color.clear);
            var rowBox = rowHost.AddComponent<CustomBoxSelectArea>();
            rowBox.GridRect = rowHost.GetComponent<RectTransform>();
            rowBox.InvController = invCtrl;
            float cell = 56f;
            float availW = _rewardsContainer.rect.width > 60f ? _rewardsContainer.rect.width : 460f;
            int cols = Math.Max(7, Mathf.FloorToInt(availW / cell));
            var packed = FastMenuWidgets.PackItemsTight(items, it => it, cols, out _);
            int actualRows = packed.Count == 0 ? 1 : packed.Max(p => p.Y + p.H);
            var rle = rowHost.AddComponent<LayoutElement>();
            rle.preferredHeight = Math.Max(1, actualRows) * cell + 4f;
            rle.minHeight = rle.preferredHeight;
            rle.flexibleHeight = 0f;

            foreach (var p in packed)
            {
                var captured = p.Entry;
                string btm = captured.StackObjectsCount > 1 ? captured.StackObjectsCount.ToString() : "";
                var tile = FastMenuWidgets.SpawnStashStyleTile(rowHost.transform, captured, p.X, p.Y, p.W, p.H, cell, _font,
                    btm, FastMenuWidgets.TextGold, async () =>
                    {
                        if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                        {
                            CustomDragState.ToggleSelection(captured);
                            return;
                        }
                        if (await CustomMessagesView.ClaimAttachmentItemAsync(invCtrl, captured))
                        {
                            CustomDragState.OnRefreshRequested?.Invoke();
                            _ = LoadAndRenderClaimableQuestRewardsAsync(q, traderId, traderName, appendAtTop);
                        }
                    });
                var hover = tile.AddComponent<RagfairOfferHover>();
                hover.Item = captured;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
                tile.AddComponent<CanvasGroup>();
                var cDrag = tile.AddComponent<ClaimAttachmentDraggable>();
                cDrag.Item = captured;
                cDrag.CanvasRoot = transform.root;
                cDrag.OnClaimed = () =>
                {
                    if (_selectedQuest != null) SelectQuest(_selectedQuest);
                };
            }

            if (_bodyContent != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(_bodyContent);
            }
        }

        private void ApplyQuestPanelsBottomOffset(bool questItemsOpen)
        {
            float minY = questItemsOpen ? 0.35f : 0.01f;
            if (_listPanelRt != null) _listPanelRt.anchorMin = new Vector2(0.14f, minY);
            if (_detailPanelRt != null) _detailPanelRt.anchorMin = new Vector2(0.49f, minY);
        }

        private void ToggleQuestItemsWindow()
        {
            if (_questItemsOverlay != null && _questItemsOverlay.activeSelf)
            {
                _questItemsOverlay.SetActive(false);
                ApplyQuestPanelsBottomOffset(false);
                if (_questItemsBtn != null) _questItemsBtn.GetComponent<Image>().color = FastMenuWidgets.BtnNormal;
                return;
            }
            if (_questItemsOverlay == null)
            {
                _questItemsOverlay = FastMenuWidgets.CreatePanel("QuestItemsTransferWindow", transform,
                    new Vector2(0.14f, 0.01f), new Vector2(0.99f, 0.34f),
                    FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);
            }
            ApplyQuestPanelsBottomOffset(true);
            _questItemsOverlay.SetActive(true);
            _questItemsOverlay.transform.SetAsLastSibling();
            if (_questItemsBtn != null) _questItemsBtn.GetComponent<Image>().color = FastMenuWidgets.BtnActive;
            RebuildQuestItemsWindow();
        }

        private void RebuildQuestItemsWindow()
        {
            if (_questItemsOverlay == null) return;
            for (int i = _questItemsOverlay.transform.childCount - 1; i >= 0; i--)
                Destroy(_questItemsOverlay.transform.GetChild(i).gameObject);

            var invCtrl = CustomDragState.InvController;
            var inv = CustomDragState.EftSession?.Profile?.Inventory ?? invCtrl?.Inventory;
            if (invCtrl == null || inv == null) return;

            var raidCont = inv.QuestRaidItems ?? invCtrl.Inventory?.QuestRaidItems;
            var stashCont = inv.QuestStashItems ?? invCtrl.Inventory?.QuestStashItems;

            if (raidCont != null && stashCont != null)
            {
                var trBtn = FastMenuWidgets.CreateButton(_questItemsOverlay.transform, _font, Loc.Eft("Transfer"), 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        var raidItems = raidCont.GetAllItems().Where(x => x != null && !ReferenceEquals(x, raidCont)).ToList();
                        var stashItems = stashCont.GetAllItems().Where(x => x != null && !ReferenceEquals(x, stashCont)).ToList();
                        var srcItems = raidItems.Count > 0 ? raidItems : stashItems;
                        var dest = raidItems.Count > 0 ? stashCont : raidCont;
                        foreach (var qit in srcItems)
                            CustomDragState.TryMoveIntoContainerDirect(invCtrl, qit, dest, skipRefresh: true);
                        CustomDragState.OnRefreshRequested?.Invoke();
                        RebuildQuestItemsWindow();
                    });
                var tbrt = trBtn.GetComponent<RectTransform>();
                tbrt.anchorMin = new Vector2(0.435f, 0.83f);
                tbrt.anchorMax = new Vector2(0.565f, 0.96f);
                tbrt.offsetMin = Vector2.zero;
                tbrt.offsetMax = Vector2.zero;
            }

            var closeBtn = FastMenuWidgets.CreateButton(_questItemsOverlay.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, Color.white, ToggleQuestItemsWindow);
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.965f, 0.85f);
            crt.anchorMax = new Vector2(0.992f, 0.965f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            void BuildQuestGridSide(string title, CompoundItem? container, Vector2 titleMinA, Vector2 titleMaxA, Vector2 gridMinA, Vector2 gridMaxA, bool scrollbarOnLeft)
            {
                var lbl = FastMenuWidgets.CreateText(_questItemsOverlay.transform, _font, title, 12f,
                    titleMinA, titleMaxA, TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                lbl.raycastTarget = false;

                var grid = container?.Grids?.FirstOrDefault();
                if (grid == null) return;

                var scrollHost = FastMenuWidgets.CreateRect($"QScrollHost_{title}", _questItemsOverlay.transform,
                    gridMinA, gridMaxA, Color.clear);
                scrollHost.GetComponent<Image>().raycastTarget = false;
                var (scroll, scrollContent) = FastMenuWidgets.CreateVerticalScroll(scrollHost.transform, $"QScroll_{title}");
                if (scrollbarOnLeft)
                {
                    var srt = scroll.GetComponent<RectTransform>();
                    srt.offsetMin = new Vector2(18f, 4f);
                    srt.offsetMax = new Vector2(-4f, -4f);
                    if (scroll.verticalScrollbar != null)
                    {
                        var sbrt = scroll.verticalScrollbar.GetComponent<RectTransform>();
                        sbrt.anchorMin = new Vector2(0f, 0f);
                        sbrt.anchorMax = new Vector2(0f, 1f);
                        sbrt.offsetMin = new Vector2(4f, 4f);
                        sbrt.offsetMax = new Vector2(15f, -4f);
                    }
                }
                float qCell = CustomDragState.CurrentStashCellSize > 10f ? CustomDragState.CurrentStashCellSize : 58f;

                var gridRoot = FastMenuWidgets.CreateRect("QuestGridRoot", scrollContent,
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Color(0.03f, 0.033f, 0.04f, 0.95f));
                var grt = gridRoot.GetComponent<RectTransform>();
                grt.pivot = new Vector2(0f, 1f);
                grt.anchoredPosition = new Vector2(-0.5f * grid.GridWidth * qCell, 0f);
                grt.sizeDelta = new Vector2(grid.GridWidth * qCell, grid.GridHeight * qCell);
                scrollContent.sizeDelta = new Vector2(0f, grid.GridHeight * qCell);

                for (int y = 0; y < grid.GridHeight; y++)
                {
                    for (int x = 0; x < grid.GridWidth; x++)
                    {
                        var cell = FastMenuWidgets.CreatePanel($"QC_{x}_{y}", gridRoot.transform,
                            new Vector2(0f, 1f), new Vector2(0f, 1f), FastMenuWidgets.SlotBg, new Color(0.18f, 0.20f, 0.22f, 0.55f));
                        var clRt = cell.GetComponent<RectTransform>();
                        clRt.pivot = new Vector2(0f, 1f);
                        clRt.anchoredPosition = new Vector2(x * qCell, -y * qCell);
                        clRt.sizeDelta = new Vector2(qCell, qCell);
                        cell.GetComponent<Image>().raycastTarget = false;
                    }
                }

                gridRoot.AddComponent<CustomDropZone>().OnDropAction = ped =>
                {
                    var dragged = CustomDragState.DraggedItem;
                    if (dragged == null) return;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(grt, ped.position, ped.pressEventCamera, out var lp))
                        return;
                    var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, qCell, grid.GridWidth, grid.GridHeight, dragged, CustomDragState.DragRotation);
                    var addr = grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                    if (CustomDragState.TryMove(invCtrl, dragged, addr))
                    {
                        CustomDragState.EndDrag();
                        RebuildQuestItemsWindow();
                    }
                };

                var renderedIds = new HashSet<string>();
                foreach (var kv in grid.ItemCollection)
                {
                    var it = kv.Key;
                    var loc = kv.Value;
                    if (it == null || loc == null || !renderedIds.Add(it.Id)) continue;
                    var sz = it.CalculateCellSize();
                    int w = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
                    int h = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;

                    var tile = FastMenuWidgets.CreatePanel($"QItem_{it.Id}", gridRoot.transform,
                        new Vector2(0f, 1f), new Vector2(0f, 1f),
                        FastMenuWidgets.GetItemTileBackgroundColor(it), FastMenuWidgets.TextGold);
                    var trt = tile.GetComponent<RectTransform>();
                    trt.pivot = new Vector2(0f, 1f);
                    trt.anchoredPosition = new Vector2(loc.x * qCell + 1f, -loc.y * qCell - 1f);
                    trt.sizeDelta = new Vector2(w * qCell - 2f, h * qCell - 2f);

                    var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                        new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), Color.white);
                    var img = iconGo.GetComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    CustomDragState.BindItemIcon(img, it);
                    FastMenuWidgets.AttachShortNameBadge(tile.transform, it, _font);

                    var hover = tile.AddComponent<RagfairOfferHover>();
                    hover.Item = it;
                    hover.CanvasRoot = transform.root;
                    hover.Font = _font;

                    var drag = tile.AddComponent<CustomDraggableItem>();
                    drag.Item = it;
                    drag.Rotation = loc.r;
                    drag.IconImage = img;
                    drag.CanvasRoot = transform.root;
                    drag.InvController = invCtrl;
                    drag.Font = _font;
                }
            }

            BuildQuestGridSide(Loc.T("ПРЕДМЕТЫ ДЛЯ ЗАДАНИЙ НА ПЕРСОНАЖЕ", "IN-RAID QUEST ITEMS"), raidCont,
                new Vector2(0.07f, 0.83f), new Vector2(0.43f, 0.96f),
                new Vector2(0.01f, 0.02f), new Vector2(0.485f, 0.81f), scrollbarOnLeft: true);
            BuildQuestGridSide(Loc.T("ПРЕДМЕТЫ ДЛЯ ЗАДАНИЙ В СХРОНЕ", "OFF-RAID QUEST STASH"), stashCont,
                new Vector2(0.57f, 0.83f), new Vector2(0.93f, 0.96f),
                new Vector2(0.515f, 0.02f), new Vector2(0.99f, 0.81f), scrollbarOnLeft: false);
        }

        private bool _isAcceptingAll;
        private async void AcceptAllAvailableQuestsAsync()
        {
            if (_isAcceptingAll || _questController == null) return;
            _isAcceptingAll = true;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                IEnumerable<Quest> qEnum = _questController.Quests
                    .Where(q => q != null && q.QuestStatus == EQuestStatus.AvailableForStart && IsTraderUnlockedInProfile(q.Template?.TraderId));
                if (!string.IsNullOrEmpty(_selectedTraderId))
                    qEnum = qEnum.Where(q => string.Equals(q.Template?.TraderId, _selectedTraderId, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(_searchQuery) && _searchQuery.Length >= 2)
                    qEnum = qEnum.Where(q => MatchesQuestSearch(q, _searchQuery));

                var availList = qEnum.ToList();
                int accepted = 0;
                foreach (var q in availList)
                {
                    var res = await _questController.AcceptQuest(q, true);
                    if (res.Succeed)
                        accepted++;
                    else
                        Debug.LogWarning($"[FastMenu] AcceptAll AcceptQuest failed for {q.Id}: {res.Error}");
                }

                if (accepted > 0)
                {
                    StashMutationVersion++;
                    FastMenuUI.MarkNavScanDirty();
                    RefreshTraderReputationBadges();
                    CustomDragState.OnRefreshRequested?.Invoke();
                    Refresh(true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[FastMenu] AcceptAllAvailableQuestsAsync error: {ex}");
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                _isAcceptingAll = false;
            }
        }

        private bool _isCompletingAll;
        private async void CompleteAllReadyQuestsAsync()
        {
            if (_isCompletingAll || _questController == null) return;
            _isCompletingAll = true;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                var stashItems = GetAllHandoverSourceItems(CustomDragState.EftSession?.Profile?.Inventory);
                var byTpl = new Dictionary<string, List<Item>>(256, StringComparer.OrdinalIgnoreCase);
                foreach (var it in stashItems)
                {
                    if (it == null || string.IsNullOrEmpty(it.StringTemplateId)) continue;
                    if (!byTpl.TryGetValue(it.StringTemplateId, out var list))
                    {
                        list = new List<Item>(4);
                        byTpl[it.StringTemplateId] = list;
                    }
                    list.Add(it);
                }

                // 1. Hand over matching stash items for active quests so they can become AvailableForFinish
                foreach (var q in _questController.Quests.Where(q => q.QuestStatus == EQuestStatus.Started && IsTraderUnlockedForQuest(q.Template?.TraderId)).ToList())
                {
                    if (q.Conditions == null || !q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var condList) || condList == null)
                        continue;

                    foreach (var cond in condList.OfType<ConditionHandoverItem>())
                    {
                        double cur = q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) ? chk.CurrentValue : 0;
                        int need = (int)Math.Ceiling(cond.value - cur);
                        if (need <= 0 || cond.target == null || cond.target.Length == 0) continue;

                        var matched = new List<Item>();
                        int collected = 0;

                        // Fast O(1) lookup by template ID first; fall back to full scan only if target is a category
                        bool anyDirectHit = false;
                        foreach (var tgt in cond.target)
                        {
                            if (string.IsNullOrEmpty(tgt) || !byTpl.TryGetValue(tgt, out var candidates)) continue;
                            anyDirectHit = true;
                            for (int i = 0; i < candidates.Count && collected < need; i++)
                            {
                                var it = candidates[i];
                                if (!DoesItemMatchHandoverCondition(cond, it)) continue;
                                matched.Add(it);
                                collected += Math.Max(1, it.StackObjectsCount);
                            }
                            if (collected >= need) break;
                        }

                        if (!anyDirectHit && collected < need)
                        {
                            foreach (var it in stashItems)
                            {
                                if (!DoesItemMatchHandoverCondition(cond, it)) continue;
                                matched.Add(it);
                                collected += Math.Max(1, it.StackObjectsCount);
                                if (collected >= need) break;
                            }
                        }

                        if (matched.Count == 0) continue;
                        var res = await _questController.HandoverItem(q, cond, matched.ToArray(), true);
                        if (res.Succeed)
                        {
                            foreach (var m in matched)
                            {
                                stashItems.Remove(m);
                                if (!string.IsNullOrEmpty(m.StringTemplateId) && byTpl.TryGetValue(m.StringTemplateId, out var cList))
                                    cList.Remove(m);
                            }
                        }
                    }
                }

                // 2. Finish all quests that are ready (rewards go to trader Messages as in vanilla)
                foreach (var q in _questController.Quests.Where(q => q.QuestStatus == EQuestStatus.AvailableForFinish && IsTraderUnlockedForQuest(q.Template?.TraderId)).ToList())
                {
                    var finishRes = await _questController.FinishQuest(q, true);
                    if (finishRes.Failed)
                        Debug.LogWarning($"[FastMenu] CompleteAll FinishQuest failed for {q.Id}: {finishRes.Error}");
                }

                StashMutationVersion++;
                FastMenuUI.MarkNavScanDirty();
                RefreshTraderReputationBadges();
                CustomDragState.OnRefreshRequested?.Invoke();
                Refresh(true);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[FastMenu] CompleteAllReadyQuestsAsync error: {ex}");
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                _isCompletingAll = false;
            }
        }

        internal QuestController? DevGetQuestController() => _questController;
        internal void DevSelectQuest(Quest q) => SelectQuest(q);
        internal System.Threading.Tasks.Task DevHandoverDraggedAsync() => TryHandoverDraggedItemAsync();
        internal async System.Threading.Tasks.Task<bool> DevFinishQuestAsync(Quest q)
        {
            if (_questController == null || q == null) return false;
            var res = await _questController.FinishQuest(q, true);
            Refresh(true);
            return res.Succeeded;
        }

        internal async System.Threading.Tasks.Task<int> DevAcceptAllAvailableQuestsAsync()
        {
            if (_questController?.Quests == null) return 0;
            int accepted = 0;
            var toAccept = _questController.Quests
                .Where(q => q != null && q.QuestStatus == EQuestStatus.AvailableForStart)
                .ToList();
            foreach (var q in toAccept)
            {
                try
                {
                    var res = await _questController.AcceptQuest(q, true);
                    if (res.Succeed) accepted++;
                }
                catch { }
            }
            Refresh();
            return accepted;
        }
    }

}
