using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using EFT;
using EFT.InventoryLogic;
using EFT.Trading;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomTraderDraggable : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Item Item = null!;
        public Image IconImage = null!;
        public Transform CanvasRoot = null!;
        public TMP_FontAsset? Font;
        public bool Locked;
        public bool IsBarter;
        public Action<Item>? OnQuickBuy;
        public Func<string?>? GetTooltipExtra;
        private CanvasGroup? _cg;
        private bool _isHovered;

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            if (Item != null && CustomDragState.DraggedItem == null && CustomDragState.DraggedTraderItem == null)
                FastMenuWidgets.ShowTooltip(CanvasRoot, Font, Item!, eventData.position, GetTooltipExtra?.Invoke(), singleUnitOffer: false, isBarter: IsBarter, hideRagfairPrice: true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            FastMenuWidgets.HideTooltip();
        }

        private void OnDisable()
        {
            if (_isHovered)
            {
                _isHovered = false;
                FastMenuWidgets.HideTooltip();
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Locked || eventData.button != PointerEventData.InputButton.Left || Item == null) return;
            FastMenuWidgets.HideTooltip();
            _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            _cg.blocksRaycasts = false;
            _cg.alpha = 0.45f;
            CustomDragState.BeginDrag(Item, ItemRotation.Horizontal, IconImage != null ? IconImage.sprite : null, CanvasRoot, isTraderItem: true);
        }

        public void OnDrag(PointerEventData eventData) { }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_cg != null)
            {
                _cg.blocksRaycasts = true;
                _cg.alpha = 1f;
            }
            CustomDragState.EndDrag();
        }

        internal bool NeedsExamineVisualUpdate;

        internal void ApplyExaminedVisual()
        {
            if (Item == null || IconImage == null || !NeedsExamineVisualUpdate) return;
            NeedsExamineVisualUpdate = false;

            bool inoperableWep = FastMenuWidgets.IsWeaponInoperable(Item, out _);
            Color targetColor = inoperableWep
                ? (Locked ? new Color(0.85f, 0.20f, 0.20f, 0.55f) : new Color(0.85f, 0.20f, 0.20f, 1f))
                : (Locked ? new Color(1f, 1f, 1f, 0.45f) : Color.white);
            IconImage.color = targetColor;
            CustomDragState.BindItemIcon(IconImage, Item, targetColor);

            if (!IsBarter && inoperableWep && TryGetComponent<Outline>(out var outl))
                outl.effectColor = new Color(0.88f, 0.20f, 0.20f, 1f);

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var ch = transform.GetChild(i);
                if (ch == null || !ch.TryGetComponent<TextMeshProUGUI>(out var tmp)) continue;
                string txt = tmp.text;
                if (txt == "?")
                    ch.gameObject.SetActive(false);
                else if (txt == "Не изучено" || txt == "Not examined")
                    tmp.text = Loc.ItemShortName(Item);
            }

            FastMenuWidgets.AttachArmorClassBadge(transform, Item, Font);
            FastMenuWidgets.AttachFirBadge(transform, Item, Font);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.dragging || Item == null) return;
            if (eventData.button == PointerEventData.InputButton.Right && CustomDragState.InvController != null)
            {
                FastMenuWidgets.HideTooltip();
                FastMenuWidgets.ShowItemContextMenu(CanvasRoot, Font, CustomDragState.InvController, Item, eventData.position, false, hideManageOptions: true, readOnlyShopItem: true);
                return;
            }
            if (eventData.button == PointerEventData.InputButton.Middle && CustomDragState.InvController != null)
            {
                var inv = CustomDragState.InvController;
                if (!inv.Examined(Item) && GetComponent<ExamineProgressOverlay>() == null)
                {
                    var overlay = gameObject.AddComponent<ExamineProgressOverlay>();
                    overlay.Duration = Mathf.Clamp(Item.ExamineTime, 0.45f, 1.5f);
                    string tplId = Item.StringTemplateId;
                    inv.Examine(Item, _ =>
                    {
                        if (overlay != null) overlay.Finish();
                        CustomDragState.NotifyItemExamined(tplId);
                        CustomDragState.OnRefreshRequested?.Invoke();
                    });
                }
                return;
            }
            if (Locked || eventData.button != PointerEventData.InputButton.Left) return;
            OnQuickBuy?.Invoke(Item);
        }
    }

    internal class CustomTradersView : MonoBehaviour
    {
        private float CellSize => CustomDragState.CurrentStashCellSize;

        private ITradingSession _session = null!;
        private InventoryController _invController = null!;
        private Transform _canvasRoot = null!;
        private TMP_FontAsset? _font;

        private Transform _traderListHost = null!;
        private RectTransform _assortContent = null!;
        private ScrollRect _assortScroll = null!;
        private Image _assortBgImg = null!;

        private const string RefTraderId = "6617beeaa9cfa777ca915b7c";
        private const string GpCoinTplId = "5d235b4d86f7742e017bc88a";

        private Trader? _selectedTrader;
        private static bool IsHiddenTradeTrader(Trader? t) =>
            t == null ||
            string.Equals(t.Id, "638f541a29ffd6050d31c8c7", StringComparison.OrdinalIgnoreCase) ||
            (t.Settings?.AvailableInRaid ?? false) ||
            string.Equals(t.LocalizedName, "Смотритель", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t.LocalizedName, "Lightkeeper", StringComparison.OrdinalIgnoreCase);

        private List<Trader> GetTradeTraders(bool onlyUnlocked = false)
        {
            var list = new List<Trader>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddFrom(IEnumerable<Trader>? src)
            {
                if (src == null) return;
                foreach (var t in src)
                {
                    if (t == null || string.IsNullOrEmpty(t.Id) || !seen.Add(t.Id)) continue;
                    if (IsHiddenTradeTrader(t)) continue;
                    if (onlyUnlocked && t.Info != null && !t.Info.Unlocked)
                        continue;
                    list.Add(t);
                }
            }
            AddFrom(_session?.DisplayableTraders);
            AddFrom(_session?.Traders);
            return list;
        }

        public Trader? ActiveTrader => _showAllTraders ? null : _selectedTrader;
        private bool _showAllTraders;
        private int _loyaltyFilter; // 0 = ALL, 1..4 = specific LL
        private string _searchQuery = string.Empty;
        internal enum TraderCategoryFilter
        {
            All = 0,
            Weapons,
            WeaponMods,
            Ammo,
            Magazines,
            Gear,
            Meds,
            Provisions,
            Keys,
            Containers,
            Barter
        }
        private TraderCategoryFilter _categoryFilter = TraderCategoryFilter.All;
        private readonly Dictionary<TraderCategoryFilter, (Image Bg, TextMeshProUGUI Txt)> _categoryBtnVisuals = new();
        private FastMenuWidgets.TraderColumnHandle? _traderColumn;
        private readonly Dictionary<int, Image> _loyaltyBtnImages = new();
        private readonly Dictionary<string, Trader> _itemOwnerTrader = new();
        private readonly HashSet<string> _soldItemIds = new();
        private float _lastSellTime;
        private Dictionary<string, float>? _ragfairPrices;
        private Dictionary<string, int> _stashCounts = new();

        public async void Rebind(ITradingSession? session, InventoryController invController)
        {
            if (session != null) _session = session;
            _invController = invController;
            _invController.Locked = false;
            CustomDragState.IsRaidLoadingLocked = false;
            _soldItemIds.Clear();
            _itemOwnerTrader.Clear();

            CustomDragState.OnTraderItemDroppedToStash = item => BuyTraderItemAtCell(item, -1, -1, ItemRotation.Horizontal);
            CustomDragState.OnTraderItemDroppedAtCell = (item, x, y, rot) => BuyTraderItemAtCell(item, x, y, rot);
            CustomDragState.OnItemExamined -= RefreshExaminedItem;
            CustomDragState.OnItemExamined += RefreshExaminedItem;

            string? prevSelectedId = _selectedTrader?.Id;
            var allTradeTraders = GetTradeTraders(onlyUnlocked: false);
            if (allTradeTraders.Count > 0)
            {
                if (!string.IsNullOrEmpty(prevSelectedId))
                    _selectedTrader = allTradeTraders.FirstOrDefault(t => t.Id == prevSelectedId);
                if (_selectedTrader == null)
                    _selectedTrader = allTradeTraders.FirstOrDefault(t => t.Info == null || t.Info.Unlocked);
            }
            if (gameObject.activeInHierarchy)
            {
                CustomDragState.ActiveSellTrader = !_showAllTraders ? _selectedTrader : null;
                CustomDragState.BestSellPriceProvider = GetBestSellOffer;
                CustomDragState.OnQuickSellToTrader = QuickSellItem;
            }

            PopulateTraders();

            try
            {
                foreach (var tr in GetTradeTraders(onlyUnlocked: true))
                {
                    if (tr == null || tr.AssortmentLoading) continue;
                    if (tr.CurrentAssortment == null)
                    {
                        try { await tr.RefreshAssortment(true, false); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] Trader Rebind RefreshAssortment: {ex.Message}");
            }

            RefreshAssortmentGrid();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        public static CustomTradersView? ActiveInstance { get; private set; }

        public void Init(ITradingSession session, InventoryController invController, Transform canvasRoot, TMP_FontAsset? font)
        {
            ActiveInstance = this;
            _session = session;
            _invController = invController;
            _canvasRoot = canvasRoot;
            _font = font;

            CustomDragState.OnTraderItemDroppedToStash = item => BuyTraderItemAtCell(item, -1, -1, ItemRotation.Horizontal);
            CustomDragState.OnTraderItemDroppedAtCell = (item, x, y, rot) => BuyTraderItemAtCell(item, x, y, rot);
            CustomDragState.OnItemExamined -= RefreshExaminedItem;
            CustomDragState.OnItemExamined += RefreshExaminedItem;

            BuildLayout();
            PopulateTraders();
            CustomDragState.EftSession?.RagfairGetPrices(res => { if (res.Succeed) _ragfairPrices = res.Value; });
        }

        public void RefreshTraders()
        {
            if (_selectedTrader == null)
            {
                PopulateTraders();
            }
            else
            {
                RefreshTraderStatusUI();
                RefreshAssortmentGrid();
            }
        }

        private async void OnEnable()
        {
            if (_selectedTrader != null && _selectedTrader.Id == FenceTraderId &&
                Time.realtimeSinceStartup - _lastFenceRefreshRealtime >= 5.0f)
            {
                _lastFenceRefreshRealtime = Time.realtimeSinceStartup;
                try { await _selectedTrader.RefreshAssortment(true, true); } catch { }
                if (this != null && gameObject.activeInHierarchy)
                    RefreshAssortmentGrid();
            }
        }

        private void OnDestroy()
        {
            CustomDragState.OnItemExamined -= RefreshExaminedItem;
            _traderColumn?.Dispose();
        }

        private void BuildLayout()
        {
            // 1. Left Vertical Trader List (0.01 .. 0.13 X, 0.01 .. 0.99 Y)
            _traderListHost = FastMenuWidgets.CreateTraderColumnPanel(transform, "TraderCardsColumn");

            // 2. Compact Top Right Bar above Trader Stash: 5 LL buttons + Search (0.14 .. 0.99 X, 0.945 .. 0.99 Y)
            var bar = CreatePanel("TraderActionBar", transform, new Vector2(0.14f, 0.945f), new Vector2(0.99f, 0.99f),
                new Color(0.06f, 0.065f, 0.07f, 0.98f), new Color(0.32f, 0.30f, 0.24f, 0.85f));

            // 5 small loyalty level buttons: ВСЕ, I, II, III, IV
            var llRow = new GameObject("LoyaltyTabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            llRow.transform.SetParent(bar.transform, false);
            var llrt = llRow.GetComponent<RectTransform>();
            llrt.anchorMin = new Vector2(0.005f, 0.12f);
            llrt.anchorMax = new Vector2(0.45f, 0.88f);
            llrt.offsetMin = Vector2.zero;
            llrt.offsetMax = Vector2.zero;
            var llhlg = llRow.GetComponent<HorizontalLayoutGroup>();
            llhlg.spacing = 4f;
            llhlg.childForceExpandWidth = true;
            llhlg.childForceExpandHeight = true;

            (int level, string label)[] llDefs = { (0, Loc.Eft("All").ToUpperInvariant()), (1, "I"), (2, "II"), (3, "III"), (4, "IV") };
            foreach (var (lvl, lbl) in llDefs)
            {
                int captured = lvl;
                var btn = CreateSmallButton(llRow.transform, lbl, new Color(0.11f, 0.12f, 0.13f, 1f), () =>
                {
                    _loyaltyFilter = captured;
                    UpdateTabHighlights();
                    RefreshAssortmentGrid();
                });
                _loyaltyBtnImages[lvl] = btn.GetComponent<Image>();
            }

            // Search input box right next to the 5 LL buttons
            var searchBox = CreatePanel("TraderSearchInput", bar.transform,
                new Vector2(0.46f, 0.12f), new Vector2(0.995f, 0.88f),
                new Color(0.07f, 0.075f, 0.085f, 1f), new Color(0.32f, 0.30f, 0.24f, 0.85f));
            var sInput = searchBox.AddComponent<TMP_InputField>();
            var sArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            sArea.transform.SetParent(searchBox.transform, false);
            var sart = sArea.GetComponent<RectTransform>();
            sart.anchorMin = Vector2.zero;
            sart.anchorMax = Vector2.one;
            sart.offsetMin = new Vector2(6f, 2f);
            sart.offsetMax = new Vector2(-6f, -2f);
            var sPh = CreateText(sArea.transform, Loc.T("Поиск товара...", "Search item..."), 12f, Vector2.zero, Vector2.one,
                TextAlignmentOptions.MidlineLeft, new Color(0.56f, 0.54f, 0.48f, 1f));
            var sTxt = CreateText(sArea.transform, "", 12f, Vector2.zero, Vector2.one,
                TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.81f, 0.72f, 1f));
            sInput.textViewport = sart;
            sInput.placeholder = sPh;
            sInput.textComponent = sTxt;
            sInput.lineType = TMP_InputField.LineType.SingleLine;
            sInput.customCaretColor = true;
            sInput.caretColor = Color.white;
            sInput.onValueChanged.AddListener(val =>
            {
                _searchQuery = val?.Trim() ?? string.Empty;
                RefreshAssortmentGrid();
            });

            // 2b. Second row: Category filter buttons in order (0.14 .. 0.99 X, 0.907 .. 0.942 Y)
            var catBar = CreatePanel("TraderCategoryBar", transform, new Vector2(0.14f, 0.907f), new Vector2(0.99f, 0.942f),
                new Color(0.05f, 0.055f, 0.06f, 0.98f), new Color(0.28f, 0.26f, 0.20f, 0.80f));
            var catRow = new GameObject("CategoryTabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            catRow.transform.SetParent(catBar.transform, false);
            var crt = catRow.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.004f, 0.10f);
            crt.anchorMax = new Vector2(0.996f, 0.90f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            var chlg = catRow.GetComponent<HorizontalLayoutGroup>();
            chlg.spacing = 3f;
            chlg.childForceExpandWidth = true;
            chlg.childForceExpandHeight = true;

            TraderCategoryFilter[] allCats =
            {
                TraderCategoryFilter.All,
                TraderCategoryFilter.Weapons,
                TraderCategoryFilter.WeaponMods,
                TraderCategoryFilter.Ammo,
                TraderCategoryFilter.Magazines,
                TraderCategoryFilter.Gear,
                TraderCategoryFilter.Meds,
                TraderCategoryFilter.Provisions,
                TraderCategoryFilter.Keys,
                TraderCategoryFilter.Containers,
                TraderCategoryFilter.Barter
            };
            _categoryBtnVisuals.Clear();
            foreach (var cat in allCats)
            {
                var capturedCat = cat;
                var cbtn = CreateSmallButton(catRow.transform, GetCategoryDisplayName(cat), new Color(0.10f, 0.11f, 0.12f, 1f), () =>
                {
                    _categoryFilter = capturedCat;
                    UpdateCategoryButtonHighlights();
                    RefreshAssortmentGrid();
                });
                var cImg = cbtn.GetComponent<Image>();
                var cTxt = cbtn.GetComponentInChildren<TextMeshProUGUI>();
                if (cTxt != null) cTxt.fontSize = 12f;
                _categoryBtnVisuals[cat] = (cImg, cTxt!);
            }
            UpdateCategoryButtonHighlights();

            // 3. Right Trader Assortment Grid (0.14 .. 0.99 X, 0.01 .. 0.903 Y)
            // Dropping a player item anywhere onto this panel immediately sells it!
            var gridPanel = CreatePanel("TraderAssortmentPanel", transform, new Vector2(0.14f, 0.01f), new Vector2(0.99f, 0.903f),
                new Color(0.03f, 0.035f, 0.04f, 1f), new Color(0.32f, 0.30f, 0.24f, 0.85f));
            gridPanel.AddComponent<CustomDropZone>().OnDropAction = _ => SellDraggedPlayerItem();

            var scrollGo = new GameObject("AssortmentScroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D));
            scrollGo.transform.SetParent(gridPanel.transform, false);
            var srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(2f, 2f);
            srt.offsetMax = new Vector2(-15f, -2f);

            var contentGo = new GameObject("AssortContent", typeof(RectTransform), typeof(Image), typeof(CustomDropZone));
            contentGo.transform.SetParent(scrollGo.transform, false);
            _assortContent = contentGo.GetComponent<RectTransform>();
            _assortContent.anchorMin = new Vector2(0f, 1f);
            _assortContent.anchorMax = new Vector2(0f, 1f);
            _assortContent.pivot = new Vector2(0f, 1f);
            _assortContent.anchoredPosition = Vector2.zero;

            _assortBgImg = contentGo.GetComponent<Image>();
            _assortBgImg.sprite = null;
            _assortBgImg.type = Image.Type.Simple;
            _assortBgImg.color = Color.clear;
            contentGo.GetComponent<CustomDropZone>().OnDropAction = _ => SellDraggedPlayerItem();

            // Visible Scrollbar
            var sbGo = new GameObject("AssortScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(gridPanel.transform, false);
            var sbrt = sbGo.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(1f, 0f);
            sbrt.anchorMax = new Vector2(1f, 1f);
            sbrt.offsetMin = new Vector2(-15f, 6f);
            sbrt.offsetMax = new Vector2(-4f, -6f);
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

            _assortScroll = scrollGo.GetComponent<ScrollRect>();
            _assortScroll.viewport = srt;
            _assortScroll.content = _assortContent;
            _assortScroll.horizontal = false;
            _assortScroll.vertical = true;
            _assortScroll.verticalScrollbar = sb;
            _assortScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            _assortScroll.scrollSensitivity = 38f;
            _assortScroll.onValueChanged.AddListener(_ => UpdateVisibleAssortTiles());

            UpdateTabHighlights();
        }

        private void PopulateTraders()
        {
            if (_session == null || _traderListHost == null) return;

            _traderColumn?.Dispose();

            var traders = GetTradeTraders(onlyUnlocked: true);
            if (traders.Count == 0) return;

            _traderColumn = FastMenuWidgets.PopulateTraderCardColumn(
                _traderListHost,
                _font,
                traders,
                Loc.T("ВСЕ ТОРГОВЦЫ", "ALL TRADERS"),
                SelectAllTraders,
                SelectTrader,
                tr => Loc.TraderName(tr),
                () => { if (gameObject.activeInHierarchy) RefreshAssortmentGrid(); });

            if (_selectedTrader == null)
            {
                var first = traders.FirstOrDefault(t => t.Info != null && t.Info.Unlocked) ?? traders.First();
                SelectTrader(first);
            }
            else
            {
                _traderColumn.SetSelected(_showAllTraders ? "__ALL__" : _selectedTrader.Id);
            }
        }

        internal void RefreshTraderStatusUI()
        {
            _traderColumn?.RefreshStatus();
        }

        internal void RefreshExaminedItem(string? templateId)
        {
            if (!gameObject.activeInHierarchy || string.IsNullOrEmpty(templateId)) return;
            foreach (var tile in _spawnedAssortTiles.Values)
            {
                if (tile == null) continue;
                if (!tile.TryGetComponent<CustomTraderDraggable>(out var drag) || drag.Item == null) continue;
                if (string.Equals(drag.Item.StringTemplateId, templateId, StringComparison.Ordinal))
                    drag.ApplyExaminedVisual();
            }
        }

        private async void SelectAllTraders()
        {
            _showAllTraders = true;
            CustomDragState.ActiveSellTrader = null;
            CustomDragState.OnRefreshRequested?.Invoke();
            _traderColumn?.SetSelected("__ALL__");

            var traders = GetTradeTraders(onlyUnlocked: true);
            if (traders.Count > 0)
            {
                var tasks = new List<System.Threading.Tasks.Task>();
                bool fenceCooldownElapsed = Time.realtimeSinceStartup - _lastFenceRefreshRealtime >= 2.0f;
                foreach (var tr in traders)
                {
                    bool isFence = tr.Id == FenceTraderId;
                    if (tr.CurrentAssortment == null || (isFence && fenceCooldownElapsed))
                    {
                        if (isFence) _lastFenceRefreshRealtime = Time.realtimeSinceStartup;
                        tasks.Add(tr.RefreshAssortment(true, true));
                    }
                }
                if (tasks.Count > 0)
                {
                    try { await System.Threading.Tasks.Task.WhenAll(tasks); } catch { }
                }
            }
            if (!_showAllTraders) return;
            RefreshAssortmentGrid();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private const string FenceTraderId = "579dc571d53a0658a154fbec";
        private float _lastFenceRefreshRealtime = -10f;

        private async void SelectTrader(Trader trader)
        {
            if (IsHiddenTradeTrader(trader)) return;
            _showAllTraders = false;
            _selectedTrader = trader;
            CustomDragState.ActiveSellTrader = trader;
            CustomDragState.OnRefreshRequested?.Invoke();
            _traderColumn?.SetSelected(trader.Id);

            bool isFence = trader.Id == FenceTraderId;
            bool fenceCooldownElapsed = Time.realtimeSinceStartup - _lastFenceRefreshRealtime >= 2.0f;
            if (trader.CurrentAssortment == null || (isFence && fenceCooldownElapsed))
            {
                if (isFence) _lastFenceRefreshRealtime = Time.realtimeSinceStartup;
                await trader.RefreshAssortment(true, true);
                if (_selectedTrader != trader) return;
                CustomDragState.OnRefreshRequested?.Invoke();
            }

            RefreshAssortmentGrid();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private void UpdateTabHighlights()
        {
            foreach (var kv in _loyaltyBtnImages)
            {
                kv.Value.color = kv.Key == _loyaltyFilter
                    ? new Color(0.24f, 0.21f, 0.12f, 1f)
                    : new Color(0.11f, 0.12f, 0.13f, 1f);
            }
        }

        private static void CountStashItemsRecursive(CompoundItem? container, Dictionary<string, int> counts)
        {
            if (container == null) return;
            if (container.Grids != null)
            {
                for (int gi = 0; gi < container.Grids.Length; gi++)
                {
                    var grid = container.Grids[gi];
                    if (grid == null) continue;
                    foreach (var it in grid.Items)
                    {
                        if (it == null) continue;
                        if (!CustomDragState.IsItemLockedOrInLockedContainer(it))
                            counts[it.StringTemplateId] = counts.TryGetValue(it.StringTemplateId, out var c) ? c + it.StackObjectsCount : it.StackObjectsCount;
                        if (it is CompoundItem nested)
                            CountStashItemsRecursive(nested, counts);
                    }
                }
            }
            if (container.Slots != null)
            {
                for (int si = 0; si < container.Slots.Length; si++)
                {
                    var child = container.Slots[si]?.ContainedItem;
                    if (child == null) continue;
                    if (!CustomDragState.IsItemLockedOrInLockedContainer(child))
                        counts[child.StringTemplateId] = counts.TryGetValue(child.StringTemplateId, out var c) ? c + child.StackObjectsCount : child.StackObjectsCount;
                    if (child is CompoundItem nested)
                        CountStashItemsRecursive(nested, counts);
                }
            }
        }

        private void RefreshAssortmentGrid()
        {
            if (_assortContent == null || (!_showAllTraders && _selectedTrader == null)) return;

            _assortRenderSeq++;
            _spawnedAssortTiles.Clear();
            _packedAssortEntries.Clear();
            for (int i = _assortContent.childCount - 1; i >= 0; i--)
                Destroy(_assortContent.GetChild(i).gameObject);
            _itemOwnerTrader.Clear();

            _stashCounts.Clear();
            var stash = _invController?.Inventory?.Stash;
            if (stash != null)
                CountStashItemsRecursive(stash, _stashCounts);

            float viewW = _assortScroll != null && _assortScroll.viewport != null && _assortScroll.viewport.rect.width > 120f
                ? _assortScroll.viewport.rect.width
                : 920f;
            int cols = Math.Max(11, Mathf.RoundToInt(viewW / CellSize));
            float cell = viewW / cols;
            if (_assortBgImg != null) _assortBgImg.pixelsPerUnitMultiplier = 64f / cell;

            var seenOfferIds = new HashSet<string>();
            var entries = new List<(Item Item, Trader Owner, Assortment Assort)>();
            if (_showAllTraders)
            {
                var traders = GetTradeTraders(onlyUnlocked: true);
                if (traders.Count > 0)
                {
                    foreach (var tr in traders)
                    {
                        var assort = tr.CurrentAssortment;
                        var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                        if (assort == null || grid == null) continue;
                        foreach (var kv in grid.ItemCollection)
                        {
                            var it = kv.Key;
                            if (it == null || !seenOfferIds.Add(it.Id)) continue;
                            if (!it.UnlimitedCount && it.StackObjectsCount <= 0) continue;
                            if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent >= it.BuyRestrictionMax) continue;
                            int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                            if (reqLl > tr.LoyaltyLevel) continue;
                            if (_loyaltyFilter > 0 && reqLl != _loyaltyFilter) continue;
                            entries.Add((it, tr, assort));
                        }
                    }
                }
            }
            else
            {
                var assortment = _selectedTrader!.CurrentAssortment;
                var grid = (_selectedTrader.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                if (assortment == null || grid == null) return;
                foreach (var kv in grid.ItemCollection)
                {
                    var it = kv.Key;
                    if (it == null || !seenOfferIds.Add(it.Id)) continue;
                    if (!it.UnlimitedCount && it.StackObjectsCount <= 0) continue;
                    if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent >= it.BuyRestrictionMax) continue;
                    if (_loyaltyFilter > 0 && assortment.LoyalLevelItems != null)
                    {
                        int req = assortment.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                        if (req != _loyaltyFilter) continue;
                    }
                    entries.Add((it, _selectedTrader, assortment));
                }
            }

            if (_categoryFilter == TraderCategoryFilter.Barter)
            {
                entries = entries.Where(e =>
                    IsBarterScheme(e.Assort.GetSchemeForItem(e.Item)) ||
                    GetItemCategory(e.Item) == TraderCategoryFilter.Barter).ToList();
            }
            else if (_categoryFilter != TraderCategoryFilter.All)
            {
                entries = entries.Where(e => GetItemCategory(e.Item) == _categoryFilter).ToList();
            }

            if (!string.IsNullOrEmpty(_searchQuery))
            {
                entries = entries.Where(e =>
                    e.Item.LocalizedName().IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    e.Item.LocalizedShortName().IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            }

            foreach (var e in entries) _itemOwnerTrader[e.Item.Id] = e.Owner;

            entries = entries
                .OrderBy(e => GetTraderCategoryOrder(e.Item))
                .ThenBy(e => GetAssortPriceOrder(e.Assort, e.Item))
                .ThenBy(e => e.Item.LocalizedShortName())
                .ToList();

            var packed = FastMenuWidgets.PackItemsTight(entries, e => e.Item, cols, out int totalRows);
            _assortContent.sizeDelta = new Vector2(viewW, Math.Max(10, totalRows) * cell);
            _packedAssortEntries = packed;
            _packedCols = cols;
            _packedCell = cell;
            UpdateVisibleAssortTiles();
        }

        private int _assortRenderSeq;
        private List<( (Item Item, Trader Owner, Assortment Assort) Entry, int X, int Y, int W, int H )> _packedAssortEntries = new();
        private readonly Dictionary<int, GameObject> _spawnedAssortTiles = new();
        private readonly List<int> _despawnKeysCache = new();
        private int _packedCols = 11;
        private float _packedCell = 58f;

        private void UpdateVisibleAssortTiles()
        {
            if (this == null || _assortContent == null || _assortScroll == null || _packedAssortEntries.Count == 0)
                return;

            float cell = Math.Max(20f, _packedCell);
            float scrollY = Mathf.Max(0f, _assortContent.anchoredPosition.y);
            float viewH = _assortScroll.viewport != null && _assortScroll.viewport.rect.height > 50f
                ? _assortScroll.viewport.rect.height
                : 820f;

            float spawnMinY = scrollY - cell * 3f;
            float spawnMaxY = scrollY + viewH + cell * 3f;
            float keepMinY = scrollY - cell * 6f;
            float keepMaxY = scrollY + viewH + cell * 6f;

            _despawnKeysCache.Clear();
            foreach (var kv in _spawnedAssortTiles)
            {
                int idx = kv.Key;
                if (idx < 0 || idx >= _packedAssortEntries.Count)
                {
                    _despawnKeysCache.Add(idx);
                    continue;
                }
                var p = _packedAssortEntries[idx];
                float top = p.Y * cell;
                float bot = (p.Y + p.H) * cell;
                if (bot < keepMinY || top > keepMaxY)
                    _despawnKeysCache.Add(idx);
            }
            for (int i = 0; i < _despawnKeysCache.Count; i++)
            {
                int idx = _despawnKeysCache[i];
                if (_spawnedAssortTiles.TryGetValue(idx, out var go) && go != null)
                    Destroy(go);
                _spawnedAssortTiles.Remove(idx);
            }

            for (int i = 0; i < _packedAssortEntries.Count; i++)
            {
                if (_spawnedAssortTiles.ContainsKey(i)) continue;
                var p = _packedAssortEntries[i];
                float top = p.Y * cell;
                float bot = (p.Y + p.H) * cell;
                if (bot < spawnMinY || top > spawnMaxY) continue;
                var tileGo = SpawnAssortTile(p.Entry.Item, p.X, p.Y, _packedCols, cell, p.Entry.Owner, p.Entry.Assort);
                _spawnedAssortTiles[i] = tileGo;
            }
        }

        internal static string GetCategoryDisplayName(TraderCategoryFilter cat) => cat switch
        {
            TraderCategoryFilter.All => Loc.Eft("APC/PurchasedStatesAll"),
            TraderCategoryFilter.Weapons => Loc.Eft("APCFilter/Weapons"),
            TraderCategoryFilter.WeaponMods => Loc.T("Модули", "Weapon Mods"),
            TraderCategoryFilter.Ammo => Loc.Eft("APCFilter/Ammo"),
            TraderCategoryFilter.Magazines => Loc.Eft("APCFilter/Magazine"),
            TraderCategoryFilter.Gear => Loc.T("Снаряжение", "Gear & Armor"),
            TraderCategoryFilter.Meds => Loc.T("Медикаменты", "Medical"),
            TraderCategoryFilter.Provisions => Loc.T("Провизия", "Provisions"),
            TraderCategoryFilter.Keys => Loc.Eft("Keys"),
            TraderCategoryFilter.Containers => Loc.T("Контейнеры", "Containers"),
            TraderCategoryFilter.Barter => Loc.T("Бартер и прочее", "Barter & Other"),
            _ => Loc.Eft("APC/PurchasedStatesAll")
        };

        internal static TraderCategoryFilter GetItemCategory(Item item)
        {
            if (item is Weapon) return TraderCategoryFilter.Weapons;
            if (item is Ammo || item is AmmoBox) return TraderCategoryFilter.Ammo;
            if (item is Magazine) return TraderCategoryFilter.Magazines;
            if (item is Mod) return TraderCategoryFilter.WeaponMods;
            if (item is Meds) return TraderCategoryFilter.Meds;
            if (item is FoodDrink) return TraderCategoryFilter.Provisions;
            if (item.GetItemComponent<KeyComponent>() != null) return TraderCategoryFilter.Keys;

            string typeName = item.GetType().Name;
            if (typeName.IndexOf("Container", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("Case", StringComparison.OrdinalIgnoreCase) >= 0)
                return TraderCategoryFilter.Containers;

            if (item.GetItemComponent<ArmorComponent>() != null ||
                typeName.IndexOf("Armor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("Vest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("Backpack", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("Headwear", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("Headphones", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("FaceCover", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("Eyewear", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("ArmBand", StringComparison.OrdinalIgnoreCase) >= 0)
                return TraderCategoryFilter.Gear;

            return TraderCategoryFilter.Barter;
        }

        private void UpdateCategoryButtonHighlights()
        {
            foreach (var kv in _categoryBtnVisuals)
            {
                bool active = kv.Key == _categoryFilter;
                if (kv.Value.Bg != null)
                {
                    kv.Value.Bg.color = active
                        ? new Color(0.24f, 0.21f, 0.10f, 1f)
                        : new Color(0.10f, 0.11f, 0.12f, 1f);
                }
                if (kv.Value.Txt != null)
                {
                    kv.Value.Txt.color = active
                        ? FastMenuWidgets.TextGold
                        : new Color(0.78f, 0.76f, 0.68f, 1f);
                }
            }
        }

        private static int GetTraderCategoryOrder(Item item)
        {
            if (item is Ammo || item is AmmoBox) return 0;
            if (item is Magazine) return 1;
            if (item is Mod) return 2;
            return 3;
        }

        private static double GetAssortPriceOrder(Assortment assort, Item item)
        {
            var scheme = assort.GetSchemeForItem(item);
            if (scheme == null || scheme.Count == 0 || scheme[0].Count == 0) return double.MaxValue;
            return scheme[0].Sum(r => r.count);
        }

        private GameObject SpawnAssortTile(Item item, int gx, int gy, int cols, float cell, Trader owner, Assortment assortment)
        {
            var sz = item.CalculateCellSize();
            int w = Math.Max(1, Math.Min(cols, sz.X));
            int h = Math.Max(1, sz.Y);

            int reqLl = assortment.LoyalLevelItems != null && assortment.LoyalLevelItems.TryGetValue(item.Id, out var lvl) ? lvl : 1;
            bool locked = reqLl > owner.LoyaltyLevel;
            var scheme = assortment.GetSchemeForItem(item);
            bool isBarter = IsBarterScheme(scheme);
            bool canBarter = !isBarter || CanAffordScheme(scheme);

            var tile = new GameObject($"TraderItem_{item.Id}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(CanvasGroup));
            tile.transform.SetParent(_assortContent, false);
            var rt = tile.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w * cell - 2f, h * cell - 2f);
            rt.anchoredPosition = new Vector2(gx * cell + 1f, -gy * cell - 1f);

            bool examined = _invController == null || _invController.Examined(item);
            bool inoperableWep = examined && FastMenuWidgets.IsWeaponInoperable(item, out _);

            Color tileBg = locked
                ? new Color(0.16f, 0.06f, 0.06f, 0.92f)
                : FastMenuWidgets.GetItemTileBackgroundColor(item);
            tile.GetComponent<Image>().color = tileBg;
            var outl = tile.GetComponent<Outline>();
            outl.effectColor = isBarter
                ? new Color(0.32f, 0.76f, 0.92f, 0.95f)
                : (inoperableWep
                    ? new Color(0.88f, 0.20f, 0.20f, 1f)
                    : new Color(0.30f, 0.28f, 0.23f, 0.85f));
            outl.effectDistance = new Vector2(1f, -1f);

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
            bool iconRedTint = inoperableWep;
            iconImg.color = !examined
                ? new Color(0.05f, 0.05f, 0.05f, 0.92f)
                : iconRedTint
                    ? (locked ? new Color(0.85f, 0.20f, 0.20f, 0.55f) : new Color(0.85f, 0.20f, 0.20f, 1f))
                    : (locked ? new Color(1f, 1f, 1f, 0.45f) : Color.white);
            CustomDragState.BindItemIcon(iconImg, item, iconImg.color);
            if (examined)
            {
                FastMenuWidgets.AttachArmorClassBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachFirBadge(tile.transform, item, _font);
            }
            else
            {
                CreateText(tile.transform, "?", 18f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
            }

            var trNameTmp = CreateText(tile.transform, examined ? Loc.ItemShortName(item) : Loc.T("Не изучено", "Not examined"), 12f,
                new Vector2(0.05f, 0.72f), new Vector2(0.95f, 0.97f),
                TextAlignmentOptions.TopRight, new Color(0.85f, 0.83f, 0.76f, 1f));
            FastMenuWidgets.ApplyItemTextShadow(trNameTmp, _font);
            trNameTmp.enableWordWrapping = false;
            trNameTmp.overflowMode = TextOverflowModes.Ellipsis;

            if (examined)
            {
                string stockStr = (item.UnlimitedCount && item.BuyRestrictionMax <= 0)
                    ? "∞"
                    : (item.BuyRestrictionMax > 0
                        ? Math.Max(0, item.BuyRestrictionMax - item.BuyRestrictionCurrent).ToString()
                        : Math.Max(0, item.StackObjectsCount).ToString());
                var stockTmp = CreateText(tile.transform, stockStr, 12f,
                    new Vector2(0.05f, 0.52f), new Vector2(0.95f, 0.72f),
                    TextAlignmentOptions.TopRight, FastMenuWidgets.TextBeige);
                FastMenuWidgets.ApplyItemTextShadow(stockTmp, _font);
                stockTmp.raycastTarget = false;
            }

            string priceStr = FormatSchemePrice(scheme, isBarter, w);
            if (examined && item is Weapon wepTrader)
            {
                FastMenuWidgets.AttachWeaponDurabilityAndAmmo(tile.transform, _font, _invController, wepTrader, 12f, !string.IsNullOrEmpty(priceStr));
            }
            else if (examined && FastMenuWidgets.TryGetEffectiveDurability(item, out float durCur, out float durMax))
            {
                var durTmp = CreateText(tile.transform, $"{durCur:0}/{durMax:0}", 12f,
                    new Vector2(0.05f, 0.24f), new Vector2(0.95f, 0.44f),
                    TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                FastMenuWidgets.ApplyItemTextShadow(durTmp, _font);
            }

            if (!string.IsNullOrEmpty(priceStr))
            {
                Color priceCol = (isBarter && !canBarter)
                    ? new Color(0.95f, 0.28f, 0.28f, 1f)
                    : new Color(0.88f, 0.76f, 0.38f, 1f);
                var priceTmp = CreateText(tile.transform, priceStr, 12f,
                    new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.26f),
                    TextAlignmentOptions.BottomRight, priceCol);
                FastMenuWidgets.ApplyItemTextShadow(priceTmp, _font);
            }

            var drag = tile.AddComponent<CustomTraderDraggable>();
            drag.Item = item;
            drag.IconImage = iconImg;
            drag.CanvasRoot = _canvasRoot;
            drag.Font = _font;
            drag.Locked = locked;
            drag.IsBarter = isBarter;
            drag.NeedsExamineVisualUpdate = !examined;
            drag.OnQuickBuy = it => BuyTraderItemAtCell(it, -1, -1, ItemRotation.Horizontal);
            var capturedScheme = scheme;
            var capturedIsBarter = isBarter;
            var capturedReqLl = reqLl;
            var capturedOwner = owner;
            var capturedItem = item;
            drag.GetTooltipExtra = () => BuildTraderTooltipExtra(capturedScheme, capturedIsBarter, capturedReqLl, capturedOwner, capturedItem);

            tile.AddComponent<CustomDropZone>().OnDropAction = _ => SellDraggedPlayerItem();
            return tile;
        }

        private string? BuildTraderTooltipExtra(BarterScheme? scheme, bool isBarter, int reqLl, Trader? owner, Item item)
        {
            var sb = new System.Text.StringBuilder();
            if (!isBarter && scheme != null && scheme.Count > 0 && scheme[0].Count > 0)
            {
                long unitP = (long)Math.Round(scheme[0][0].count);
                string cur = scheme[0][0]._tpl == "5696686a4bdc2da3298b456a" ? "$"
                    : scheme[0][0]._tpl == "569668774bdc2da2298b4568" ? "€"
                    : scheme[0][0]._tpl == "5d235b4d86f7742e017bc88a" ? "GP" : "₽";
                sb.Append($"<color=#E0C060>{Loc.T("Цена:", "Price:")} {unitP:N0} {cur}</color>\n");
            }

            string seller = owner != null ? Loc.TraderName(owner) : Loc.Eft("Merchant");
            if (reqLl > 0)
                seller += $" ({Loc.T($"Ур. {reqLl}", $"LL{reqLl}")})";

            long stock = item.UnlimitedCount ? long.MaxValue : Math.Max(0, (long)item.StackObjectsCount);
            string qty = item.UnlimitedCount ? "∞" : $"{stock:N0} {Loc.T("шт.", "pcs")}";
            sb.Append(Loc.T($"Продавец: {seller}  |  Выложено: {qty}", $"Seller: {seller}  |  Listed: {qty}"));

            if (owner != null && reqLl > owner.LoyaltyLevel)
                sb.Append('\n').Append(Loc.T($"<color=#E05050>Требуется УР. {reqLl} лояльности (сейчас {owner.LoyaltyLevel})</color>", $"<color=#E05050>Requires Loyalty Level {reqLl} (current {owner.LoyaltyLevel})</color>"));

            if (scheme == null || scheme.Count == 0 || scheme[0].Count == 0)
                return sb.ToString();

            if (!isBarter)
                return sb.ToString();

            var stash = _invController?.Inventory?.Stash;
            var stashItems = stash?.GetAllItems().Where(i => i != null && !CustomDragState.IsItemLockedOrInLockedContainer(i)).ToList() ?? new List<Item>();
            foreach (var req in scheme[0])
            {
                int need = Math.Max(1, (int)Math.Ceiling(req.count));
                int have = stashItems.Where(i => i.StringTemplateId == req._tpl).Sum(i => i.StackObjectsCount);
                string name = Loc.TplShortName(req._tpl);
                if (have >= need)
                    sb.Append($"\n<color=#FFFFFF>• {name}: {have}/{need}</color>");
                else if (have <= 0)
                    sb.Append($"\n<color=#FF5050>• {name}: 0/{need}</color>");
                else
                    sb.Append($"\n<color=#FFFFFF>• {name}: {have}</color> / <color=#FF5050>{need - have}</color> <color=#9E9888>[{need}]</color>");
            }

            return sb.ToString();
        }

        private GameObject? _qtyPopup;

        internal void DevSelectTrader(Trader trader) => SelectTrader(trader);
        internal System.Threading.Tasks.Task DevBuyItemAsync(Item item, int targetX, int targetY, int quantity = -1) =>
            BuyTraderItemAtCellAsync(item, targetX, targetY, ItemRotation.Horizontal, confirmedBarter: true, quantity: quantity);
        internal void DevQuickSellItem(Item item) => QuickSellItem(item);
        internal void DevSellDraggedItem(Item item)
        {
            CustomDragState.DraggedItem = item;
            CustomDragState.DraggedGroup.Clear();
            SellDraggedPlayerItem();
        }

        private void BuyTraderItemAtCell(Item item, int targetX, int targetY, ItemRotation rot, bool confirmedBarter = false, int quantity = -1) =>
            _ = BuyTraderItemAtCellAsync(item, targetX, targetY, rot, confirmedBarter, quantity);

        private async System.Threading.Tasks.Task BuyTraderItemAtCellAsync(Item item, int targetX, int targetY, ItemRotation rot, bool confirmedBarter = false, int quantity = -1)
        {
            var owner = _itemOwnerTrader.TryGetValue(item.Id, out var t) ? t : _selectedTrader;
            var assortment = owner?.CurrentAssortment;
            if (assortment == null || item == null) return;

            CustomDragState.EndDrag();
            var stashGrid = _invController?.Inventory?.Stash?.Grid;
            if (targetX >= 0 && targetY >= 0 && stashGrid != null && !stashGrid.HasFreeSpace(item, new LocationInGrid(targetX, targetY, rot)))
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Нет места в выбранной ячейке", "No space in selected cell"));
                return;
            }

            var scheme = assortment.GetSchemeForItem(item);
            bool isBarter = IsBarterScheme(scheme);
            if (isBarter && !confirmedBarter)
            {
                ShowBarterConfirmPopup(item, scheme!, owner!, targetX, targetY, rot);
                return;
            }

            if (!isBarter && quantity < 0)
            {
                int maxAvail = item.BuyRestrictionMax > 0
                    ? Math.Max(0, item.BuyRestrictionMax - item.BuyRestrictionCurrent)
                    : (!item.UnlimitedCount ? item.StackObjectsCount : (item is Ammo ? 10000 : 20));
                if (!(item is Ammo)) maxAvail = Math.Min(maxAvail, 20);

                long unitP = scheme != null && scheme.Count > 0 && scheme[0].Count > 0 ? (long)Math.Round(scheme[0][0].count) : 0;
                string cur = scheme != null && scheme.Count > 0 && scheme[0].Count > 0
                    ? (scheme[0][0]._tpl == "5696686a4bdc2da3298b456a" ? "$"
                     : scheme[0][0]._tpl == "569668774bdc2da2298b4568" ? "€"
                     : scheme[0][0]._tpl == "5d235b4d86f7742e017bc88a" ? "GP" : "₽")
                    : "₽";

                bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (targetX < 0 && !confirmedBarter && !ctrlHeld)
                {
                    ShowQuantityPopup(item, Math.Max(1, maxAvail), unitP, cur, qty => BuyTraderItemAtCell(item, targetX, targetY, rot, true, qty));
                    return;
                }
                if (targetX >= 0 && (item is Ammo || ctrlHeld) && maxAvail > 1)
                {
                    ShowQuantityPopup(item, maxAvail, unitP, cur, qty => BuyTraderItemAtCell(item, targetX, targetY, rot, true, qty));
                    return;
                }
            }

            int buyQty = Math.Max(1, quantity);
            if (!item.UnlimitedCount && item.StackObjectsCount > 0)
                buyQty = Math.Min(buyQty, item.StackObjectsCount);
            if (item.BuyRestrictionMax > 0)
                buyQty = Math.Min(buyQty, Math.Max(1, item.BuyRestrictionMax - item.BuyRestrictionCurrent));

            if (owner != null && owner.Id == FenceTraderId && Time.realtimeSinceStartup - _lastFenceRefreshRealtime > 1.0f)
            {
                _lastFenceRefreshRealtime = Time.realtimeSinceStartup;
                try { await owner.RefreshAssortment(true, true); } catch { }
                var fGrid = (owner.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                if (fGrid == null || !fGrid.ItemCollection.ContainsKey(item))
                {
                    FastMenuUI.ShowBottomRightToast(Loc.T("Товар у Скупщика уже обновился", "Fence offer has expired"));
                    RefreshAssortmentGrid();
                    return;
                }
            }

            if (confirmedBarter)
            {
                await CustomDragState.WaitPendingTransactionsAsync();
                if (CustomDragState.EftSession != null)
                {
                    try { await CustomDragState.EftSession.FlushOperationQueue(); } catch { }
                }
            }

            var beforeIds = stashGrid != null
                ? new HashSet<string>(stashGrid.Items.Select(i => i.Id))
                : null;

            assortment.SelectItem(item);
            assortment.CurrentQuantity = buyQty;
            ModTrace.Log("TRADER_BUY", $"Start trader={owner?.Id} item={item.LocalizedShortName()} ({item.Id}) qty={buyQty} isBarter={isBarter}");

            // Prepare money / barter requisites from player's stash so Purchase() deducts exact cost
            var stashItems = _invController?.Inventory?.Stash?.GetAllItems().Where(i => i != null && !CustomDragState.IsItemLockedOrInLockedContainer(i)).ToList();
            if (!CustomDragState.PrepareTraderRequisites(assortment, stashItems))
            {
                ModTrace.Log("TRADER_BUY", $"PrepareTraderRequisites FAILED trader={owner?.Id} item={item.Id}");
                if (isBarter && scheme != null && scheme.Count > 0 && stashItems != null)
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    foreach (var req in scheme[0])
                    {
                        int needCnt = Math.Max(1, (int)Math.Ceiling(req.count)) * buyQty;
                        int haveCnt = stashItems.Where(i => i.StringTemplateId == req._tpl && i.Parent?.Container != null).Sum(i => i.StackObjectsCount);
                        if (haveCnt < needCnt)
                        {
                            string missName = factory?.CreateItem(MongoID.Generate(), req._tpl, null)?.LocalizedShortName() ?? req._tpl;
                            FastMenuUI.ShowBottomRightToast(Loc.T($"Обмен невозможен: не хватает {missName} ({needCnt - haveCnt} шт.)", $"Barter impossible: missing {missName} ({needCnt - haveCnt} pcs)"));
                            return;
                        }
                    }
                }
                FastMenuUI.ShowBottomRightToast(Loc.T("Недостаточно средств или предметов в схроне", "Not enough money or items in stash"));
                return;
            }

            CustomDragState.SuppressCharRefresh = true;
            try
            {
                var res = await assortment.Purchase();
                ModTrace.Log("TRADER_BUY", $"Purchase result trader={owner?.Id} item={item.Id} succeed={res.Succeed} err={res.Error}");
                if (res.Succeed)
                {
                    if (CustomDragState.EftSession != null)
                        await CustomDragState.EftSession.FlushOperationQueue();
                    if (targetX >= 0 && targetY >= 0 && stashGrid != null && beforeIds != null && _invController != null)
                    {
                        var boughtList = stashGrid.Items
                            .Where(i => !beforeIds.Contains(i.Id) && i.StringTemplateId == item.StringTemplateId)
                            .OrderByDescending(i => i.StackObjectsCount)
                            .ToList();
                        if (boughtList.Count == 0)
                        {
                            var anyNew = stashGrid.Items.FirstOrDefault(i => !beforeIds.Contains(i.Id));
                            if (anyNew != null) boughtList.Add(anyNew);
                        }

                        await CustomDragState.PlaceItemsAroundCellAsync(_invController, stashGrid, boughtList, targetX, targetY, rot);
                    }
                    if (owner != null && owner.Id == FenceTraderId)
                    {
                        _lastFenceRefreshRealtime = Time.realtimeSinceStartup;
                        try { await owner.RefreshAssortment(true, true); } catch { }
                    }
                    RefreshAssortmentGrid();
                    CustomDragState.OnRefreshRequested?.Invoke();
                }
                else
                {
                    FastMenuUI.ShowBottomRightToast(Loc.T($"Ошибка покупки: {res.Error}", $"Purchase error: {res.Error}"));
                    if (CustomDragState.EftSession != null)
                    {
                        try { await CustomDragState.EftSession.FlushOperationQueue(); } catch { }
                    }
                    if (owner != null)
                    {
                        try { await owner.RefreshAssortment(true, true); } catch { }
                        RefreshAssortmentGrid();
                    }
                }
            }
            catch (Exception ex)
            {
                ModTrace.Log("TRADER_BUY", $"Purchase EXCEPTION trader={owner?.Id} item={item.Id}: {ex.Message}");
                if (owner != null)
                {
                    try { await owner.RefreshAssortment(true, true); } catch { }
                    RefreshAssortmentGrid();
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
            }
        }

        public void ClosePopups()
        {
            if (_qtyPopup != null) { Destroy(_qtyPopup); _qtyPopup = null; }
        }

        private void ShowQuantityPopup(Item item, int maxCount, long unitPrice, string currency, Action<int> onConfirm)
        {
            if (_qtyPopup != null) Destroy(_qtyPopup);
            _qtyPopup = OpenQuantityPopup(_canvasRoot, _font, item, maxCount, unitPrice, currency, onConfirm, isSplit: false);
        }

        private static GameObject? _sharedQtyPopup;

        public static void CloseSharedQuantityPopup()
        {
            if (_sharedQtyPopup != null)
            {
                UnityEngine.Object.Destroy(_sharedQtyPopup);
                _sharedQtyPopup = null;
            }
        }

        public static bool IsQuantityPopupOpen => _sharedQtyPopup != null;

        public static void CloseQuantityPopup()
        {
            if (_sharedQtyPopup != null)
            {
                UnityEngine.Object.Destroy(_sharedQtyPopup);
                _sharedQtyPopup = null;
            }
        }

        private sealed class QtyAutoFocusHelper : MonoBehaviour
        {
            public TMP_InputField? TargetInput;
            public RectTransform? PopupRt;
            public Action? OnConfirm;
            public Action? OnCancel;
            private bool _done;
            private int _openedFrame;

            private void Awake()
            {
                _openedFrame = Time.frameCount;
            }

            private void LateUpdate()
            {
                if (_done || TargetInput == null) return;
                _done = true;
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null) es.SetSelectedGameObject(TargetInput.gameObject);
                TargetInput.Select();
                TargetInput.ActivateInputField();
                TargetInput.selectionAnchorPosition = 0;
                TargetInput.selectionFocusPosition = TargetInput.text?.Length ?? 0;
            }

            private void Update()
            {
                if (Time.frameCount <= _openedFrame) return;

                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
                {
                    OnConfirm?.Invoke();
                    return;
                }

                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    OnCancel?.Invoke();
                    return;
                }

                if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))
                {
                    if (PopupRt != null)
                    {
                        var canvas = PopupRt.GetComponentInParent<Canvas>();
                        Camera? cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
                        if (!RectTransformUtility.RectangleContainsScreenPoint(PopupRt, Input.mousePosition, cam))
                        {
                            OnCancel?.Invoke();
                        }
                    }
                }
            }
        }

        public static GameObject? OpenQuantityPopup(Transform? canvasRoot, TMP_FontAsset? font, Item item, int maxCount, long unitPrice, string currency, Action<int> onConfirm, bool isSplit = false, bool isConsume = false)
        {
            if (_sharedQtyPopup != null) UnityEngine.Object.Destroy(_sharedQtyPopup);
            if (item == null || maxCount <= 0 || onConfirm == null) return null;
            var host = canvasRoot ?? UnityEngine.Object.FindObjectOfType<Canvas>()?.transform;
            if (host == null) return null;

            var popup = FastMenuWidgets.CreatePanel("QtyBuyPopup", host,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), new Color(0.36f, 0.34f, 0.27f, 1f));
            var prt = popup.GetComponent<RectTransform>();
            prt.sizeDelta = new Vector2(280f, 155f);
            if (host is RectTransform hostRt && hostRt.rect.width > 50f && hostRt.rect.height > 50f)
            {
                var canvas = hostRt.GetComponentInParent<Canvas>();
                Camera? cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(hostRt, Input.mousePosition, cam, out var localPt))
                {
                    var hRect = hostRt.rect;
                    float halfW = prt.sizeDelta.x * 0.5f;
                    float halfH = prt.sizeDelta.y * 0.5f;
                    float pad = 12f;
                    float x = localPt.x + halfW + 14f;
                    if (x + halfW + pad > hRect.xMax)
                        x = localPt.x - halfW - 14f;
                    float y = localPt.y - halfH * 0.25f;
                    float minX = hRect.xMin + halfW + pad;
                    float maxX = hRect.xMax - halfW - pad;
                    float minY = hRect.yMin + halfH + pad;
                    float maxY = hRect.yMax - halfH - pad;
                    x = minX <= maxX ? Mathf.Clamp(x, minX, maxX) : hRect.center.x;
                    y = minY <= maxY ? Mathf.Clamp(y, minY, maxY) : hRect.center.y;
                    prt.position = hostRt.TransformPoint(new Vector3(x, y, 0f));
                }
            }
            popup.transform.SetAsLastSibling();
            _sharedQtyPopup = popup;

            var dragHdr = FastMenuWidgets.CreateRect("DragHeader", popup.transform,
                new Vector2(0f, 0.76f), new Vector2(1f, 1f), new Color(0.09f, 0.095f, 0.105f, 0.95f));
            dragHdr.AddComponent<CustomWindowDragHeader>().TargetWindow = prt;

            FastMenuWidgets.CreateText(dragHdr.transform, font, Loc.T($"КОЛИЧЕСТВО: {item.LocalizedShortName()}", $"QUANTITY: {item.LocalizedShortName()}"), 13.5f,
                new Vector2(0.04f, 0f), new Vector2(0.86f, 1f), TextAlignmentOptions.MidlineLeft,
                new Color(0.88f, 0.76f, 0.38f, 1f));

            var closeBtn = FastMenuWidgets.CreateButton(dragHdr.transform, font, "X", 12f, new Color(0.35f, 0.12f, 0.12f, 1f), FastMenuWidgets.TextBeige, () =>
            {
                if (_sharedQtyPopup == popup) _sharedQtyPopup = null;
                UnityEngine.Object.Destroy(popup);
            });
            var clrt = closeBtn.GetComponent<RectTransform>();
            clrt.anchorMin = new Vector2(0.87f, 0.12f);
            clrt.anchorMax = new Vector2(0.98f, 0.88f);
            clrt.offsetMin = Vector2.zero;
            clrt.offsetMax = Vector2.zero;

            int initQty = isConsume ? maxCount : (isSplit ? Math.Max(1, maxCount / 2) : (item is Ammo ? Math.Min(30, maxCount) : 1));
            string FormatTotal(int q) => isConsume
                ? Loc.T($"Применить: {q:N0} / {maxCount:N0}", $"Use: {q:N0} / {maxCount:N0}")
                : (isSplit
                    ? Loc.T($"Перенести: {q:N0} / {item.StackObjectsCount:N0}", $"Transfer: {q:N0} / {item.StackObjectsCount:N0}")
                    : Loc.T($"Итого: {q * unitPrice:N0} {currency}", $"Total: {q * unitPrice:N0} {currency}"));

            var totalTxt = FastMenuWidgets.CreateText(popup.transform, font, FormatTotal(initQty), 13f,
                new Vector2(0.04f, 0.25f), new Vector2(0.96f, 0.43f), TextAlignmentOptions.Center,
                new Color(0.86f, 0.83f, 0.74f, 1f));

            var inp = FastMenuWidgets.CreateInputField(popup.transform, font, "", 14f,
                new Vector2(0.68f, 0.47f), new Vector2(0.95f, 0.72f));
            inp.contentType = TMP_InputField.ContentType.IntegerNumber;
            if (inp.textComponent != null)
                inp.textComponent.alignment = TextAlignmentOptions.Center;
            inp.text = initQty.ToString();
            var qtyHelper = popup.AddComponent<QtyAutoFocusHelper>();
            qtyHelper.TargetInput = inp;
            qtyHelper.PopupRt = prt;

            var sliderGo = new GameObject("QtySlider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(popup.transform, false);
            var srt = sliderGo.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.05f, 0.53f);
            srt.anchorMax = new Vector2(0.64f, 0.66f);
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = Vector2.zero;

            FastMenuWidgets.CreateRect("Background", sliderGo.transform, new Vector2(0f, 0.25f), new Vector2(1f, 0.75f), new Color(0.14f, 0.15f, 0.17f, 1f));
            var fillArea = FastMenuWidgets.CreateRect("FillArea", sliderGo.transform, new Vector2(0f, 0.25f), new Vector2(1f, 0.75f), Color.clear);
            var fillGo = FastMenuWidgets.CreateRect("Fill", fillArea.transform, Vector2.zero, Vector2.one, new Color(0.58f, 0.50f, 0.24f, 1f));
            var handleArea = FastMenuWidgets.CreateRect("HandleArea", sliderGo.transform, Vector2.zero, Vector2.one, Color.clear);
            var handleGo = FastMenuWidgets.CreateRect("Handle", handleArea.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Color(0.88f, 0.76f, 0.38f, 1f));
            handleGo.GetComponent<RectTransform>().sizeDelta = new Vector2(14f, 0f);

            var slider = sliderGo.GetComponent<Slider>();
            slider.minValue = 1;
            slider.maxValue = maxCount;
            slider.wholeNumbers = true;
            slider.fillRect = fillGo.GetComponent<RectTransform>();
            slider.handleRect = handleGo.GetComponent<RectTransform>();
            slider.targetGraphic = handleGo.GetComponent<Image>();
            slider.value = initQty;

            bool syncing = false;
            slider.onValueChanged.AddListener(v =>
            {
                if (syncing) return;
                syncing = true;
                int q = Mathf.Clamp(Mathf.RoundToInt(v), 1, maxCount);
                inp.text = q.ToString();
                totalTxt.text = FormatTotal(q);
                syncing = false;
            });
            inp.onValueChanged.AddListener(s =>
            {
                if (syncing) return;
                if (int.TryParse(s, out int q))
                {
                    syncing = true;
                    if (q > maxCount)
                    {
                        q = maxCount;
                        inp.SetTextWithoutNotify(q.ToString());
                        inp.caretPosition = inp.text.Length;
                    }
                    else if (q < 1)
                    {
                        q = 1;
                    }
                    slider.value = q;
                    totalTxt.text = FormatTotal(q);
                    syncing = false;
                }
            });

            void ConfirmAndClose()
            {
                int q = Mathf.Clamp(Mathf.RoundToInt(slider.value), 1, maxCount);
                if (_sharedQtyPopup == popup) _sharedQtyPopup = null;
                UnityEngine.Object.Destroy(popup);
                onConfirm(q);
            }
            void CancelAndClose()
            {
                if (_sharedQtyPopup == popup) _sharedQtyPopup = null;
                UnityEngine.Object.Destroy(popup);
            }
            qtyHelper.OnConfirm = ConfirmAndClose;
            qtyHelper.OnCancel = CancelAndClose;

            var yesBtn = FastMenuWidgets.CreateButton(popup.transform, font, Loc.Eft("Yes"), 12f, new Color(0.24f, 0.30f, 0.18f, 1f), FastMenuWidgets.TextBeige, ConfirmAndClose);
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.10f, 0.06f);
            yrt.anchorMax = new Vector2(0.46f, 0.22f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(popup.transform, font, Loc.Eft("No"), 12f, new Color(0.16f, 0.17f, 0.19f, 1f), FastMenuWidgets.TextBeige, CancelAndClose);
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.54f, 0.06f);
            nrt.anchorMax = new Vector2(0.90f, 0.22f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;

            return popup;
        }

        private void ShowBarterConfirmPopup(Item item, BarterScheme scheme, Trader owner, int targetX, int targetY, ItemRotation rot)
        {
            if (_invController == null || scheme == null || scheme.Count == 0 || scheme[0].Count == 0) return;

            var allReqs = new List<(string TplId, int NeedCount)>();
            foreach (var req in scheme[0])
            {
                int need = Math.Max(1, (int)Math.Ceiling(req.count));
                allReqs.Add((req._tpl, need));
            }
            if (allReqs.Count == 0)
            {
                BuyTraderItemAtCell(item, targetX, targetY, rot, confirmedBarter: true, quantity: 1);
                return;
            }

            CustomMissingBuyWindow.Open(
                Loc.T($"ОБМЕН: {Loc.ItemShortName(item)}", $"BARTER: {Loc.ItemShortName(item)}"),
                allReqs,
                _invController,
                _canvasRoot,
                _font,
                _ =>
                {
                    BuyTraderItemAtCell(item, targetX, targetY, rot, confirmedBarter: true, quantity: 1);
                    return System.Threading.Tasks.Task.CompletedTask;
                });
        }

        public (Trader? Trader, long Amount, string Currency) GetBestSellOffer(Item item)
        {
            if (item == null || _session == null || item.PinLockState == EItemPinLockState.Locked) return (null, 0, "₽");
            Trader? bestTrader = null;
            long bestRubEq = 0;
            long bestRaw = 0;
            string bestCur = "₽";
            foreach (var tr in GetTradeTraders(onlyUnlocked: false))
            {
                if (tr == null || (tr.Info != null && !tr.Info.Unlocked) || tr.CurrentAssortment == null) continue;
                if (!tr.CurrentAssortment.CanPrepareItemToSell(item)) continue;
                var pr = tr.GetUserItemPrice(item);
                if (!pr.HasValue || pr.Value.Amount <= 0) continue;
                long raw = pr.Value.Amount;
                string cur = pr.Value.CurrencyId == "5696686a4bdc2da3298b456a" ? "$"
                           : pr.Value.CurrencyId == "569668774bdc2da2298b4568" ? "€" : "₽";
                long mult = cur == "$" ? 140 : cur == "€" ? 153 : 1;
                long rubEq = raw * mult;
                if (rubEq > bestRubEq)
                {
                    bestRubEq = rubEq;
                    bestTrader = tr;
                    bestRaw = raw;
                    bestCur = cur;
                }
            }
            return (bestTrader, bestRaw, bestCur);
        }

        public async void QuickSellItem(Item item)
        {
            await QuickSellItemAsync(item, silent: false);
        }

        private async System.Threading.Tasks.Task<bool> QuickSellItemAsync(Item item, bool silent)
        {
            if (item == null || _soldItemIds.Contains(item.Id) || item.PinLockState == EItemPinLockState.Locked) return false;
            if (!silent && Time.unscaledTime - _lastSellTime < 0.18f) return false;
            var stash = _invController?.Inventory?.Stash;
            if (stash == null || !stash.GetAllItems().Any(i => i != null && i.Id == item.Id))
            {
                if (!silent) CustomDragState.OnRefreshRequested?.Invoke();
                return false;
            }
            Trader? targetTrader = _showAllTraders ? GetBestSellOffer(item).Trader : _selectedTrader;
            if (targetTrader == null)
            {
                if (!silent) FastMenuUI.ShowBottomRightToast(Loc.T("Ни один торговец не покупает этот предмет", "No trader buys this item"));
                return false;
            }
            var assortment = targetTrader.CurrentAssortment;
            if (assortment == null)
            {
                if (!silent) FastMenuUI.ShowBottomRightToast(Loc.T("Подождите завершения предыдущей продажи", "Wait for previous sale to finish"));
                return false;
            }
            if (assortment.TransactionInProgress)
            {
                for (int w = 0; w < 60 && assortment.TransactionInProgress; w++)
                    await System.Threading.Tasks.Task.Delay(50);
                if (assortment.TransactionInProgress)
                {
                    if (!silent) FastMenuUI.ShowBottomRightToast(Loc.T("Подождите завершения предыдущей продажи", "Wait for previous sale to finish"));
                    return false;
                }
            }
            if (assortment.SellingTableGrid != null && assortment.SellingTableGrid.ContainedItems.Count > 0)
                assortment.ClearSellItems();
            if (!assortment.CanPrepareItemToSell(item))
            {
                if (!silent) FastMenuUI.ShowBottomRightToast(Loc.T($"{Loc.TraderName(targetTrader)} не покупает этот предмет", $"{Loc.TraderName(targetTrader)} does not buy this item"));
                return false;
            }
            var price = targetTrader.GetUserItemPrice(item);
            if (!price.HasValue || price.Value.Amount <= 0)
            {
                if (!silent) FastMenuUI.ShowBottomRightToast(Loc.T($"{Loc.TraderName(targetTrader)} не покупает этот предмет", $"{Loc.TraderName(targetTrader)} does not buy this item"));
                return false;
            }
            var loc = assortment.SellingTableGrid?.FindFreeSpace(item);
            if (loc == null)
            {
                if (!silent) FastMenuUI.ShowBottomRightToast(Loc.T("Нет места на столе продажи", "No space on selling table"));
                return false;
            }
            _lastSellTime = Time.unscaledTime;
            _soldItemIds.Add(item.Id);
            _globalSoldItemIds.Add(item.Id);
            long prevSalesSum = targetTrader.Info?.SalesSum ?? 0;
            long rubAmount = price.Value.CurrencyId == "5696686a4bdc2da3298b456a" ? price.Value.Amount * 140L
                           : price.Value.CurrencyId == "569668774bdc2da2298b4568" ? price.Value.Amount * 153L
                           : price.Value.Amount;
            assortment.PrepareToSell(item, loc);
            assortment.Sell();
            for (int w = 0; w < 60 && assortment.TransactionInProgress; w++)
                await System.Threading.Tasks.Task.Delay(50);

            bool sellFailed = assortment.SellingTableGrid != null && assortment.SellingTableGrid.ContainedItems.Count > 0;
            if (sellFailed)
            {
                assortment.ClearSellItems();
                _soldItemIds.Remove(item.Id);
                _globalSoldItemIds.Remove(item.Id);
            }
            else if (targetTrader.Info != null && targetTrader.Info.SalesSum == prevSalesSum && rubAmount > 0)
            {
                targetTrader.Info.SetSalesSum(prevSalesSum + rubAmount);
            }

            if (!silent)
            {
                RefreshTraderStatusUI();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
            return !sellFailed;
        }

        private async System.Threading.Tasks.Task QuickSellGroupAsync(List<Item> group)
        {
            int sold = 0;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                foreach (var it in group)
                {
                    if (it == null) continue;
                    if (await QuickSellItemAsync(it, silent: true))
                        sold++;
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                RefreshTraderStatusUI();
                CustomDragState.OnRefreshRequested?.Invoke();
                if (sold > 0)
                    FastMenuUI.ShowBottomRightToast(Loc.T($"Продано торговцу: {sold} предм.", $"Sold to trader: {sold} items"));
                else
                    FastMenuUI.ShowBottomRightToast(Loc.T("Выбранный торговец не принимает эти предметы", "Selected trader does not accept these items"));
            }
        }

        private void SellDraggedPlayerItem()
        {
            var item = CustomDragState.DraggedItem;
            if (item == null) return;
            if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1)
            {
                var group = CustomDragState.DraggedGroup.ToList();
                CustomDragState.EndDrag();
                CustomDragState.ClearSelection();
                EnqueueSellBestPrice(group, _invController, expandNested: true, targetTrader: _selectedTrader);
                return;
            }
            if (CustomDragState.HasNestedItems(item))
            {
                CustomDragState.EndDrag();
                EnqueueSellBestPrice(new[] { item }, _invController, expandNested: true, targetTrader: _selectedTrader);
                return;
            }
            CustomDragState.EndDrag();
            QuickSellItem(item);
        }

        private static readonly List<(Item Item, Trader? TargetTrader)> _bestSellQueue = new();
        private static bool _bestSellQueueRunning;

        public static void EnqueueSellBestPrice(IEnumerable<Item> items, InventoryController? invCtrl, bool expandNested = true, Trader? targetTrader = null)
        {
            if (items == null || invCtrl == null) return;
            var sourceList = expandNested ? CustomDragState.ExpandItemsForSale(items) : items.ToList();
            var existingIds = new HashSet<string>(_bestSellQueue.Where(x => x.Item != null).Select(x => x.Item.Id));
            int added = 0;
            foreach (var it in sourceList)
            {
                if (it == null || it.CurrentAddress == null || it.PinLockState == EItemPinLockState.Locked) continue;
                if (_globalSoldItemIds.Contains(it.Id) || !existingIds.Add(it.Id)) continue;
                _bestSellQueue.Add((it, targetTrader));
                added++;
            }
            if (added > 0 && _bestSellQueueRunning)
                FastMenuUI.ShowBottomRightToast(Loc.T($"Добавлено в очередь продажи: {added} предм.", $"Added to sell queue: {added} items"));
            if (!_bestSellQueueRunning && _bestSellQueue.Count > 0)
                _ = ProcessBestSellQueueAsync(invCtrl);
        }

        private static async System.Threading.Tasks.Task ProcessBestSellQueueAsync(InventoryController invCtrl)
        {
            if (_bestSellQueueRunning) return;
            _bestSellQueueRunning = true;
            int sold = 0;
            bool anyTargeted = false;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                var tSession = CustomDragState.TradingSession;
                var stash = invCtrl.Inventory?.Stash;
                if (tSession?.Traders == null || stash == null)
                {
                    _bestSellQueue.Clear();
                    return;
                }

                var traders = tSession.Traders
                    .Where(t => t != null && !IsHiddenTradeTrader(t) && (t.Info == null || t.Info.Unlocked))
                    .ToList();

                foreach (var tr in traders)
                {
                    if (tr.CurrentAssortment == null)
                    {
                        try { await tr.RefreshAssortment(true, false); } catch { }
                    }
                }

                while (_bestSellQueue.Count > 0)
                {
                    var (item, targetTrader) = _bestSellQueue[0];
                    _bestSellQueue.RemoveAt(0);
                    if (targetTrader != null) anyTargeted = true;
                    if (item == null || item.CurrentAddress == null || item.PinLockState == EItemPinLockState.Locked) continue;
                    if (_globalSoldItemIds.Contains(item.Id)) continue;
                    if (!item.GetAllParentItems().Any(p => p == stash)) continue;

                    if (targetTrader != null)
                    {
                        if (targetTrader.Info != null && !targetTrader.Info.Unlocked) continue;
                        if (targetTrader.CurrentAssortment == null)
                        {
                            try { await targetTrader.RefreshAssortment(true, false); } catch { }
                        }
                        var tAssort = targetTrader.CurrentAssortment;
                        var tPrice = tAssort != null && tAssort.CanPrepareItemToSell(item) ? targetTrader.GetUserItemPrice(item) : null;
                        if (tAssort == null || !tPrice.HasValue || tPrice.Value.Amount <= 0)
                        {
                            if (FastMenuWidgets.IsBackpackGunSlotModInstalled &&
                                item.Parent?.Container is EFT.InventoryLogic.Slot parSlot &&
                                FastMenuWidgets.IsBackpackWeaponSlot(parSlot))
                            {
                                var mvOut = ItemManipulator.QuickFindAppropriatePlace(item, invCtrl, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                                if (mvOut.Succeeded)
                                {
                                    await invCtrl.TryRunNetworkTransaction(mvOut, null);
                                    if (CustomDragState.EftSession != null)
                                        await CustomDragState.EftSession.FlushOperationQueue();
                                }
                            }
                            continue;
                        }
                    }

                    if (FastMenuWidgets.IsBackpackGunSlotModInstalled && item is Backpack sellBp && sellBp.Slots != null)
                    {
                        bool bpSlotBlocked = false;
                        foreach (var s in sellBp.Slots)
                        {
                            if (s == null || s.Required || s.ContainedItem == null) continue;
                            var mvOut = ItemManipulator.QuickFindAppropriatePlace(s.ContainedItem, invCtrl, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                            if (mvOut.Succeeded)
                            {
                                await invCtrl.TryRunNetworkTransaction(mvOut, null);
                                if (CustomDragState.EftSession != null)
                                    await CustomDragState.EftSession.FlushOperationQueue();
                            }
                            if (s.ContainedItem != null)
                            {
                                bpSlotBlocked = true;
                                break;
                            }
                        }
                        if (bpSlotBlocked) continue;
                    }

                    // If item is inside a Slot (weapon mod/mag) or StackSlot (ammo inside mag), detach to stash first
                    if (item.Parent?.Container is EFT.InventoryLogic.Slot || item.Parent?.Container is EFT.InventoryLogic.StackSlot)
                    {
                        var mvToStash = ItemManipulator.QuickFindAppropriatePlace(item, invCtrl, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                        if (mvToStash.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(mvToStash, null);
                            if (CustomDragState.EftSession != null)
                                await CustomDragState.EftSession.FlushOperationQueue();
                        }
                        else
                        {
                            // Vital/unremovable part — skip; it will be sold together with its parent weapon
                            continue;
                        }
                    }

                    Trader? bestTrader = null;
                    long bestRubEq = 0;
                    long bestRaw = 0;
                    string bestCurId = "5449016a4bdc2d6f028b456f";

                    var candidates = targetTrader != null ? (IEnumerable<Trader>)new[] { targetTrader } : traders;
                    foreach (var tr in candidates)
                    {
                        var assort = tr.CurrentAssortment;
                        if (assort == null || !assort.CanPrepareItemToSell(item)) continue;
                        var pr = tr.GetUserItemPrice(item);
                        if (!pr.HasValue || pr.Value.Amount <= 0) continue;
                        long mult = pr.Value.CurrencyId == "5696686a4bdc2da3298b456a" ? 140L
                                  : pr.Value.CurrencyId == "569668774bdc2da2298b4568" ? 153L
                                  : 1L;
                        long rubEq = pr.Value.Amount * mult;
                        if (rubEq > bestRubEq)
                        {
                            bestRubEq = rubEq;
                            bestTrader = tr;
                            bestRaw = pr.Value.Amount;
                            bestCurId = pr.Value.CurrencyId;
                        }
                    }

                    if (bestTrader?.CurrentAssortment == null) continue;
                    var assortment = bestTrader.CurrentAssortment;
                    for (int w = 0; w < 60 && assortment.TransactionInProgress; w++)
                        await System.Threading.Tasks.Task.Delay(50);
                    if (assortment.TransactionInProgress) continue;

                    if (assortment.SellingTableGrid != null && assortment.SellingTableGrid.ContainedItems.Count > 0)
                        assortment.ClearSellItems();
                    var loc = assortment.SellingTableGrid?.FindFreeSpace(item);
                    if (loc == null) continue;

                    _globalSoldItemIds.Add(item.Id);
                    long prevSalesSum = bestTrader.Info?.SalesSum ?? 0;
                    long rubAmount = bestCurId == "5696686a4bdc2da3298b456a" ? bestRaw * 140L
                                   : bestCurId == "569668774bdc2da2298b4568" ? bestRaw * 153L
                                   : bestRaw;

                    assortment.PrepareToSell(item, loc);
                    assortment.Sell();
                    for (int w = 0; w < 60 && assortment.TransactionInProgress; w++)
                        await System.Threading.Tasks.Task.Delay(50);

                    bool sellFailed = assortment.SellingTableGrid != null && assortment.SellingTableGrid.ContainedItems.Count > 0;
                    if (sellFailed)
                    {
                        assortment.ClearSellItems();
                        _globalSoldItemIds.Remove(item.Id);
                    }
                    else
                    {
                        sold++;
                        if (bestTrader.Info != null && bestTrader.Info.SalesSum == prevSalesSum && rubAmount > 0)
                            bestTrader.Info.SetSalesSum(prevSalesSum + rubAmount);
                    }
                }
            }
            finally
            {
                _bestSellQueueRunning = false;
                CustomDragState.SuppressCharRefresh = false;
                CustomDragState.OnRefreshRequested?.Invoke();
                if (sold > 0)
                {
                    FastMenuUI.ShowBottomRightToast(anyTargeted
                        ? Loc.T($"Продано торговцу: {sold} предм.", $"Sold to trader: {sold} items")
                        : Loc.T($"Продано по лучшей цене: {sold} предм.", $"Sold at best price: {sold} items"));
                }
                else if (anyTargeted)
                {
                    FastMenuUI.ShowBottomRightToast(Loc.T("Выбранный торговец не принимает эти предметы", "Selected trader does not accept these items"));
                }
            }
        }

        private static bool IsBarterScheme(BarterScheme? scheme)
        {
            if (scheme == null || scheme.Count == 0 || scheme[0].Count == 0) return false;
            return scheme[0].Any(r => r._tpl != "5449016a4bdc2d6f028b456f" &&
                                      r._tpl != "569668774bdc2da2298b4568" &&
                                      r._tpl != "5696686a4bdc2da3298b456a");
        }

        private bool CanAffordScheme(BarterScheme? scheme)
        {
            if (scheme == null || scheme.Count == 0) return true;
            foreach (var variant in scheme)
            {
                if (variant == null || variant.Count == 0) continue;
                bool ok = true;
                foreach (var req in variant)
                {
                    if (!_stashCounts.TryGetValue(req._tpl, out int have) || have < req.IntCount)
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok) return true;
            }
            return false;
        }

        private string FormatSchemePrice(BarterScheme? scheme, bool isBarter, int itemCellWidth = 2)
        {
            if (scheme == null || scheme.Count == 0 || scheme[0].Count == 0) return "";
            if (isBarter)
            {
                return itemCellWidth >= 2
                    ? $"\u21c4 {Loc.Eft("Barter").ToUpperInvariant()}"
                    : "\u21c4";
            }
            if (scheme[0].Count == 1)
            {
                var req = scheme[0][0];
                string sym = req._tpl switch
                {
                    "5449016a4bdc2d6f028b456f" => "₽",
                    "569668774bdc2da2298b4568" => "€",
                    "5696686a4bdc2da3298b456a" => "$",
                    _ => "₽"
                };
                return $"{req.IntCount:N0} {sym}";
            }

            return itemCellWidth >= 2
                ? $"\u21c4 {Loc.Eft("Barter").ToUpperInvariant()}"
                : "\u21c4";
        }

        private static GameObject CreatePanel(string name, Transform parent, Vector2 aMin, Vector2 aMax, Color bg, Color border) =>
            FastMenuWidgets.CreatePanel(name, parent, aMin, aMax, bg, border);

        private Button CreateSmallButton(Transform parent, string label, Color bg, Action onClick)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bg;
            var outl = go.GetComponent<Outline>();
            outl.effectColor = new Color(0.32f, 0.30f, 0.24f, 0.85f);
            outl.effectDistance = new Vector2(1f, -1f);
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => onClick());
            CreateText(go.transform, label, 12f, Vector2.zero, Vector2.one, TextAlignmentOptions.Center,
                new Color(0.86f, 0.83f, 0.74f, 1f));
            return btn;
        }

        private static readonly HashSet<string> _globalSoldItemIds = new();
        public static bool IsItemSoldOrPending(string itemId) => !string.IsNullOrEmpty(itemId) && _globalSoldItemIds.Contains(itemId);
        private bool _isSellingJunk;
        public bool IsSellingJunk => _isSellingJunk;

        public async System.Threading.Tasks.Task<(int Count, long TotalRub)> SellMarkedJunkFromStashAsync()
        {
            if (_isSellingJunk) return (0, 0);
            var stash = _invController?.Inventory?.Stash;
            if (stash == null || _session == null) return (0, 0);

            _isSellingJunk = true;
            try
            {
                foreach (var tr in GetTradeTraders(onlyUnlocked: false))
                {
                    if (tr == null || (tr.Info != null && !tr.Info.Unlocked) || tr.CurrentAssortment != null) continue;
                    try { await tr.RefreshAssortment(true, false); } catch { }
                }

                var ragfairQueued = new HashSet<string>(CustomRagfairView.AutoSellQueueItemIds);
                var rawMarked = stash.GetAllItems()
                    .Where(i => i != null && i != stash
                        && FastMenuWidgets.IsMarkedForSale(i.Id)
                        && !_soldItemIds.Contains(i.Id)
                        && !ragfairQueued.Contains(i.Id))
                    .ToList();
                if (rawMarked.Count == 0) return (0, 0);

                // Respect global "Parts" toggle: expand nested parts or keep weapons whole
                var expanded = CustomDragState.ExpandItemsForSale(rawMarked);
                foreach (var rm in rawMarked)
                    FastMenuWidgets.UnmarkForSale(rm.Id);
                EnqueueSellBestPrice(expanded, _invController, expandNested: false);
                CustomDragState.OnRefreshRequested?.Invoke();
                return (expanded.Count, 0);
            }
            finally
            {
                _isSellingJunk = false;
            }
        }

        private TextMeshProUGUI CreateText(Transform parent, string text, float size, Vector2 aMin, Vector2 aMax, TextAlignmentOptions align, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
