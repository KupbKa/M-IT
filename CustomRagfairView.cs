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
    internal class CustomRagfairView : MonoBehaviour
    {
        private IEftSession? _session;
        private TMP_FontAsset? _font;
        private TMP_InputField _searchInput = null!;
        private RectTransform _catContent = null!;
        private RectTransform _offersContent = null!;
        private TextMeshProUGUI _statusText = null!;

        private GameObject? _sellPopup;
        private TMP_InputField _sellPriceInput = null!;
        private TMP_InputField? _sellQtyInput;
        private TextMeshProUGUI? _sellFeeText;
        private TextMeshProUGUI _sellCurrencyText = null!;
        private TextMeshProUGUI? _sellUndercutBtnText;
        private GameObject _currencyPopup = null!;
        private Item? _sellItem;
        private readonly List<Item> _sellMatchingItems = new();
        private string _sellCurrencyTpl = "5449016a4bdc2d6f028b456f"; // RUB
        private Button? _myOffersBtn;
        private TextMeshProUGUI? _myOffersBtnTxt;
        private Button? _collectAllBtn;
        private TextMeshProUGUI? _collectAllBtnTxt;
        private readonly List<Item> _lastReturnedItems = new();
        private TextMeshProUGUI? _repText;
        private Button? _prevBtn;
        private Button? _nextBtn;
        private TMP_InputField? _pageSizeInput;
        private int _pageSize = 100;
        private bool _hasNextPage;
        private int _armorClassFilter;
        private bool _fullConditionOnly;
        private Image? _fullCondBtnImg;
        private bool _hideLockedOffers;
        private Image? _hideLockedBtnImg;
        private readonly Dictionary<int, Image> _armorFilterImgs = new();
        private GameObject? _armorRowGo;
        private List<EFT.UI.Ragfair.Offer> _lastMatchedOffers = new();
        private bool _showingMyOffers;
        private readonly Dictionary<string, long> _cancellingUntilUnix = new();
        private readonly HashSet<string> _cancelledOfferIds = new();
        private readonly Dictionary<string, (TextMeshProUGUI Label, EFT.UI.Ragfair.Offer Offer)> _myOfferTimerLabels = new();
        private float _nextMyOfferTick;
        private int _searchSeq;
        private float _lastKnownRep = -1f;
        private int _repTrend; // -1 down, 0 none, +1 up

        private string _selectedCategoryId = "";
        private string _lastLinkedId = "";
        private string _lastNeededId = "";
        private string _lastHandbookId = "";
        private int _currentPage;
        private GameObject? _confirmPopup;
        private float _pendingSearchAt = -1f;
        private bool _suppressSearchChanged;
        private readonly HashSet<string> _expandedCats = new();

        public void Rebind(IEftSession? session)
        {
            if (session != null) _session = session;
            _showingMyOffers = false;
            UpdateMyOffersButton();
            if (gameObject.activeInHierarchy)
            {
                BuildCategoryTree();
                SearchOffers();
            }
        }

        public void Init(IEftSession? session, TMP_FontAsset? font)
        {
            _session = session;
            _font = font;
            LoadCancelTimers();
            BuildUI();
            BuildCategoryTree();
            if (_session?.RagFair != null)
            {
                _session.RagFair.OnYourOfferSold += OnMyOfferSold;
                _session.RagFair.OnRatingUpdated += OnRagfairRatingUpdated;
            }
            CustomDragState.OnItemExamined -= RagfairOfferHover.ApplyExaminedToVisible;
            CustomDragState.OnItemExamined += RagfairOfferHover.ApplyExaminedToVisible;
        }

        private void OnDestroy()
        {
            CustomDragState.OnItemExamined -= RagfairOfferHover.ApplyExaminedToVisible;
            if (_session?.RagFair != null)
            {
                _session.RagFair.OnYourOfferSold -= OnMyOfferSold;
                _session.RagFair.OnRatingUpdated -= OnRagfairRatingUpdated;
            }
        }

        private void OnMyOfferSold(EFT.UI.Ragfair.Offer off, int count, string handbookId)
        {
            if (_session?.RagFair != null)
            {
                float gain = Math.Max(0.01f, (off?.RequirementsCost ?? 10000L) * Math.Max(1, count) / 5000000f);
                _session.RagFair.SetMyRating(_session.RagFair.MyRating + gain, true);
            }
            UpdateMyOffersButton();
            if (_showingMyOffers) ShowMyOffers();
        }

        private void OnRagfairRatingUpdated(float rating, bool growing) => UpdateMyOffersButton();

        private void OnEnable()
        {
            CustomDragState.OnRagfairInstantSellRequested = InstantSellAtMinPriceMinusOneAsync;
            UpdateMyOffersButton();
            BuildCategoryTree();
            if (string.IsNullOrEmpty(_selectedCategoryId) && string.IsNullOrEmpty(_searchInput?.text) &&
                _lastMatchedOffers.Count == 0 && !_showingMyOffers)
            {
                _selectedCategoryId = "5b47574386f77428ca22b2f1"; // Предметы для бартера
                _currentPage = 0;
                SearchOffers();
            }
        }

        private void Update()
        {
            if (_myOffersBtn != null)
            {
                var bg = _myOffersBtn.GetComponent<Image>();
                if (bg != null)
                {
                    var rfSlot = _session?.RagFair;
                    int myCount = rfSlot?.MyOffersCount ?? 0;
                    int maxCount = rfSlot?.MaxOffersCount ?? 0;
                    bool isMax = maxCount > 0 && myCount >= maxCount;
                    bg.color = isMax ? new Color(0.55f, 0.14f, 0.12f, 1f) : FastMenuWidgets.BtnNormal;
                }
            }
            if (_collectAllBtn != null)
            {
                var cImg = _collectAllBtn.GetComponent<Image>();
                if (cImg != null) cImg.color = FastMenuWidgets.BtnActive;
            }
            if (_pendingSearchAt > 0f && Time.unscaledTime >= _pendingSearchAt)
            {
                _pendingSearchAt = -1f;
                SearchOffers();
            }

            if (_cancellingUntilUnix.Count == 0 || Time.unscaledTime < _nextMyOfferTick) return;
            _nextMyOfferTick = Time.unscaledTime + 0.5f;

            var rf = _session?.RagFair;
            if (rf == null) return;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            List<string>? expired = null;
            foreach (var kv in _cancellingUntilUnix)
            {
                long left = kv.Value - now;
                if (left <= 0)
                {
                    expired ??= new List<string>();
                    expired.Add(kv.Key);
                }
                else if (_showingMyOffers && _myOfferTimerLabels.TryGetValue(kv.Key, out var entry) && entry.Label != null)
                {
                    entry.Label.text = Loc.T($"Отмена: {TimeSpan.FromSeconds(left):mm\\:ss}", $"Cancel: {TimeSpan.FromSeconds(left):mm\\:ss}");
                    entry.Label.color = FastMenuWidgets.TextGold;
                }
            }

            if (expired != null)
            {
                foreach (var id in expired)
                {
                    _cancellingUntilUnix.Remove(id);
                    _cancelledOfferIds.Add(id);
                    var off = rf.MyOffers?.FirstOrDefault(o => o != null && o.Id == id);
                    if (off != null)
                    {
                        rf.RemoveOffer(off);
                        rf.RemoveOfferFromList(off.Id);
                        rf.SetMyRating(Math.Max(0f, rf.MyRating - 0.01f), false);
                    }
                }
                SaveCancelTimers();
                UpdateMyOffersButton();
                if (_showingMyOffers) ShowMyOffers();
            }
        }

        private string _activeLinkedId = "";
        private string _activeNeededId = "";
        private string _activeSearchItemId = "";
        private string _activeSearchDisplayText = "";
        private HashSet<string>? _filteredCategoryIds;

        public void SearchByItem(Item item, string mode)
        {
            if (item == null) return;
            string shortName = Loc.ItemShortName(item);
            if (mode == "linked")
            {
                string linkedTarget = item.StringTemplateId;
                if (item is AmmoBox box)
                {
                    string? innerId = box.Cartridges?.Items?.FirstOrDefault()?.StringTemplateId;
                    if (string.IsNullOrEmpty(innerId))
                    {
                        var fId = box.Cartridges?.Filters?.FirstOrDefault()?.Filter?.FirstOrDefault();
                        if (fId.HasValue && fId.Value != default)
                            innerId = fId.Value.ToString();
                    }
                    if (!string.IsNullOrEmpty(innerId))
                        linkedTarget = innerId;
                }
                _activeLinkedId = linkedTarget;
                _activeNeededId = "";
                _activeSearchItemId = "";
                _selectedCategoryId = "";
                _activeSearchDisplayText = Loc.T($"По связям: {shortName}", $"Linked: {shortName}");
            }
            else if (mode == "required")
            {
                _activeNeededId = item.StringTemplateId;
                _activeLinkedId = "";
                _activeSearchItemId = "";
                _selectedCategoryId = "";
                _activeSearchDisplayText = Loc.T($"Необходимо: {shortName}", $"Required: {shortName}");
            }
            else
            {
                _activeLinkedId = "";
                _activeNeededId = "";
                _activeSearchItemId = item.StringTemplateId;
                _selectedCategoryId = item.StringTemplateId;
                _activeSearchDisplayText = shortName;
            }

            if (_searchInput != null)
            {
                _suppressSearchChanged = true;
                _searchInput.text = _activeSearchDisplayText;
                _suppressSearchChanged = false;
            }
            _pendingSearchAt = -1f;
            _currentPage = 0;
            _showingMyOffers = false;
            SearchOffers(_activeLinkedId, _activeNeededId, _activeSearchItemId);
        }

        private void BuildUI()
        {
            // Compact Top bar (0.935 .. 0.99 Y)
            var topBar = FastMenuWidgets.CreatePanel("RagfairBar", transform,
                new Vector2(0.01f, 0.935f), new Vector2(0.99f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            _repText = FastMenuWidgets.CreateText(topBar.transform, _font, Loc.T("Реп: 0.00", "Rep: 0.00"), 14f,
                new Vector2(0.005f, 0.05f), new Vector2(0.068f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            _repText.enableAutoSizing = true;
            _repText.fontSizeMin = 12f;
            _repText.fontSizeMax = 14f;

            var searchBox = FastMenuWidgets.CreatePanel("SearchBox", topBar.transform,
                new Vector2(0.070f, 0.12f), new Vector2(0.325f, 0.88f),
                new Color(0.07f, 0.075f, 0.085f, 1f), FastMenuWidgets.BorderOlive);
            _searchInput = searchBox.AddComponent<TMP_InputField>();
            var area = FastMenuWidgets.CreateRect("TextArea", searchBox.transform, Vector2.zero, Vector2.one, Color.clear);
            area.AddComponent<RectMask2D>();
            var art = area.GetComponent<RectTransform>();
            art.offsetMin = new Vector2(8f, 2f);
            art.offsetMax = new Vector2(-8f, -2f);
            _searchInput.textViewport = art;
            _searchInput.placeholder = FastMenuWidgets.CreateText(area.transform, _font, Loc.T("Поиск на барахолке...", "Search Flea Market..."), 15f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _searchInput.textComponent = FastMenuWidgets.CreateText(area.transform, _font, "", 15f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            _searchInput.onValueChanged.AddListener(val =>
            {
                if (_suppressSearchChanged) return;
                _currentPage = 0;
                _showingMyOffers = false;
                string trimmed = val?.Trim() ?? "";
                if (!string.Equals(trimmed, _activeSearchDisplayText, StringComparison.Ordinal))
                {
                    _activeLinkedId = "";
                    _activeNeededId = "";
                    _activeSearchItemId = "";
                    _activeSearchDisplayText = "";
                }
                if (trimmed.Length == 0)
                {
                    _pendingSearchAt = -1f;
                    _selectedCategoryId = "";
                    _filteredCategoryIds = null;
                    BuildCategoryTree();
                    _lastMatchedOffers.Clear();
                    RenderOfferGrid(_lastMatchedOffers);
                    if (_statusText != null) _statusText.text = Loc.T("Выберите раздел или введите поиск", "Select a category or enter a search");
                    return;
                }
                if (trimmed.Length > 2)
                {
                    if (!string.IsNullOrEmpty(_selectedCategoryId))
                    {
                        _selectedCategoryId = "";
                        BuildCategoryTree();
                    }
                    if (_armorClassFilter != 0)
                    {
                        _armorClassFilter = 0;
                        foreach (var kv in _armorFilterImgs)
                            kv.Value.color = kv.Key == 0 ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                    }
                    _pendingSearchAt = Time.unscaledTime + 0.18f;
                }
                else
                {
                    _pendingSearchAt = -1f;
                }
            });

            _myOffersBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, "0/3", 14.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, ShowMyOffers);
            _myOffersBtnTxt = _myOffersBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (_myOffersBtnTxt != null) { _myOffersBtnTxt.enableAutoSizing = true; _myOffersBtnTxt.fontSizeMin = 12f; _myOffersBtnTxt.fontSizeMax = 14.5f; }
            var mbrt = _myOffersBtn.GetComponent<RectTransform>();
            mbrt.anchorMin = new Vector2(0.335f, 0.12f);
            mbrt.anchorMax = new Vector2(0.395f, 0.88f);
            mbrt.offsetMin = Vector2.zero;
            mbrt.offsetMax = Vector2.zero;

            _collectAllBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("СОБРАТЬ ВСЁ", "COLLECT ALL"), 13f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                {
                    var invCtrl = CustomDragState.InvController;
                    if (invCtrl == null || _lastReturnedItems.Count == 0) return;
                    if (_collectAllBtn != null) _collectAllBtn.interactable = false;
                    int claimed = 0;
                    foreach (var it in _lastReturnedItems.ToList())
                    {
                        if (it == null) continue;
                        if (await CustomMessagesView.ClaimAttachmentItemAsync(invCtrl, it))
                            claimed++;
                    }
                    CustomDragState.OnRefreshRequested?.Invoke();
                    _statusText.text = claimed > 0
                        ? Loc.T($"Собрано предметов/денег: {claimed}", $"Collected items/money: {claimed}")
                        : Loc.T("Не удалось собрать предметы (возможно, нет места в схроне)", "Failed to collect items (stash may be full)");
                    if (_showingMyOffers) ShowMyOffers();
                    else _ = RefreshReturnedItemsBadgeAsync();
                });
            _collectAllBtnTxt = _collectAllBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (_collectAllBtnTxt != null) { _collectAllBtnTxt.enableAutoSizing = true; _collectAllBtnTxt.fontSizeMin = 12f; _collectAllBtnTxt.fontSizeMax = 13f; }
            var cabrt = _collectAllBtn.GetComponent<RectTransform>();
            cabrt.anchorMin = new Vector2(0.398f, 0.12f);
            cabrt.anchorMax = new Vector2(0.478f, 0.88f);
            cabrt.offsetMin = Vector2.zero;
            cabrt.offsetMax = Vector2.zero;
            _collectAllBtn.gameObject.SetActive(false);

            // Armor / ammo penetration class filter buttons 1..6
            var armorRow = new GameObject("ArmorClassFilters", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            _armorRowGo = armorRow;
            armorRow.transform.SetParent(topBar.transform, false);
            var arrt = armorRow.GetComponent<RectTransform>();
            arrt.anchorMin = new Vector2(0.481f, 0.14f);
            arrt.anchorMax = new Vector2(0.614f, 0.86f);
            arrt.offsetMin = Vector2.zero;
            arrt.offsetMax = Vector2.zero;
            var ahlg = armorRow.GetComponent<HorizontalLayoutGroup>();
            ahlg.spacing = 2f;
            ahlg.childForceExpandWidth = true;
            ahlg.childForceExpandHeight = true;
            _armorFilterImgs.Clear();
            for (int cls = 1; cls <= 6; cls++)
            {
                int capturedCls = cls;
                var ab = FastMenuWidgets.CreateButton(armorRow.transform, _font, cls.ToString(), 12f,
                    cls == _armorClassFilter ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    FastMenuWidgets.TextBeige, () =>
                    {
                        _armorClassFilter = (_armorClassFilter == capturedCls) ? 0 : capturedCls;
                        foreach (var kv in _armorFilterImgs)
                            kv.Value.color = kv.Key == _armorClassFilter ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                        if (!_showingMyOffers && (!string.IsNullOrEmpty(_selectedCategoryId) || !string.IsNullOrEmpty(_searchInput?.text) || _lastMatchedOffers.Count > 0))
                        {
                            _currentPage = 0;
                            SearchOffers(_activeLinkedId, _activeNeededId, _activeSearchItemId);
                        }
                    });
                var chov = ab.gameObject.AddComponent<HideoutReqHover>();
                chov.CanvasRoot = transform.root;
                chov.Font = _font;
                chov.Text = Loc.T($"Фильтр по классу брони / пробития: {cls}", $"Armor / penetration class filter: {cls}");
                _armorFilterImgs[cls] = ab.GetComponent<Image>();
            }
            armorRow.SetActive(false);

            var fullCondBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, "100%", 13.5f,
                _fullConditionOnly ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                FastMenuWidgets.TextGold, () =>
                {
                    _fullConditionOnly = !_fullConditionOnly;
                    if (_fullCondBtnImg != null)
                        _fullCondBtnImg.color = _fullConditionOnly ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                    if (!_showingMyOffers && (_lastMatchedOffers.Count > 0 || !string.IsNullOrEmpty(_selectedCategoryId) || !string.IsNullOrEmpty(_searchInput?.text)))
                    {
                        _currentPage = 0;
                        SearchOffers(_activeLinkedId, _activeNeededId, _activeSearchItemId);
                    }
                });
            var fcTxt = fullCondBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (fcTxt != null) { fcTxt.enableAutoSizing = true; fcTxt.fontSizeMin = 12f; fcTxt.fontSizeMax = 13.5f; }
            _fullCondBtnImg = fullCondBtn.GetComponent<Image>();
            _fullConditionOnly = false;
            _hideLockedOffers = PlayerPrefs.GetInt("FastMenu_RagfairHideLockedV2", 1) == 1;
            var fcrt = fullCondBtn.GetComponent<RectTransform>();
            fcrt.anchorMin = new Vector2(0.618f, 0.14f);
            fcrt.anchorMax = new Vector2(0.654f, 0.86f);
            fcrt.offsetMin = Vector2.zero;
            fcrt.offsetMax = Vector2.zero;

            var hideLockedBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("СКРЫТЬ", "HIDE"), 12f,
                _hideLockedOffers ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                FastMenuWidgets.TextGold, () =>
                {
                    _hideLockedOffers = !_hideLockedOffers;
                    PlayerPrefs.SetInt("FastMenu_RagfairHideLockedV2", _hideLockedOffers ? 1 : 0);
                    PlayerPrefs.Save();
                    if (_hideLockedBtnImg != null)
                        _hideLockedBtnImg.color = _hideLockedOffers ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                    if (!_showingMyOffers && (_lastMatchedOffers.Count > 0 || !string.IsNullOrEmpty(_selectedCategoryId) || !string.IsNullOrEmpty(_searchInput?.text)))
                    {
                        _currentPage = 0;
                        SearchOffers(_activeLinkedId, _activeNeededId, _activeSearchItemId);
                    }
                    else
                    {
                        ApplyArmorFilterAndRender();
                    }
                });
            var hlTxt = hideLockedBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (hlTxt != null) { hlTxt.enableAutoSizing = true; hlTxt.fontSizeMin = 12f; hlTxt.fontSizeMax = 12f; }
            _hideLockedBtnImg = hideLockedBtn.GetComponent<Image>();
            var hlrt = hideLockedBtn.GetComponent<RectTransform>();
            hlrt.anchorMin = new Vector2(0.657f, 0.14f);
            hlrt.anchorMax = new Vector2(0.715f, 0.86f);
            hlrt.offsetMin = Vector2.zero;
            hlrt.offsetMax = Vector2.zero;
            var hlHov = hideLockedBtn.gameObject.AddComponent<HideoutReqHover>();
            hlHov.CanvasRoot = transform.root;
            hlHov.Font = _font;
            hlHov.Text = Loc.T("Скрыть / показать недоступные предметы (закрытые уровнем, лояльностью или квестом)", "Hide / show unavailable offers (locked by level, loyalty, or quest)");

            UpdateMyOffersButton();

            _statusText = FastMenuWidgets.CreateText(topBar.transform, _font, Loc.T("Выберите раздел или введите поиск", "Select a category or enter a search"), 13.5f,
                new Vector2(0.719f, 0f), new Vector2(0.852f, 1f),
                TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextDim);
            _statusText.enableAutoSizing = true;
            _statusText.fontSizeMin = 12f;
            _statusText.fontSizeMax = 13.5f;

            _pageSize = Math.Clamp(PlayerPrefs.GetInt("FastMenu_RagfairPageSize", 100), 10, 300);

            _prevBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, "←", 14f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    if (_currentPage <= 0) return;
                    _currentPage--;
                    SearchOffers(_activeLinkedId, _activeNeededId, _activeSearchItemId);
                });
            var pbrt = _prevBtn.GetComponent<RectTransform>();
            pbrt.anchorMin = new Vector2(0.855f, 0.12f);
            pbrt.anchorMax = new Vector2(0.892f, 0.88f);
            pbrt.offsetMin = Vector2.zero;
            pbrt.offsetMax = Vector2.zero;
            _prevBtn.gameObject.SetActive(false);

            _pageSizeInput = FastMenuWidgets.CreateInputField(topBar.transform, _font, "100", 12.5f,
                new Vector2(0.896f, 0.12f), new Vector2(0.950f, 0.88f));
            _pageSizeInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            _pageSizeInput.characterLimit = 3;
            _pageSizeInput.text = _pageSize.ToString();
            if (_pageSizeInput.textComponent != null)
            {
                _pageSizeInput.textComponent.alignment = TextAlignmentOptions.Center;
                _pageSizeInput.textComponent.color = FastMenuWidgets.TextGold;
            }
            _pageSizeInput.onEndEdit.AddListener(val =>
            {
                int parsed = int.TryParse(val, out int p) ? Math.Clamp(p, 10, 300) : _pageSize;
                _pageSize = parsed;
                _pageSizeInput.text = parsed.ToString();
                PlayerPrefs.SetInt("FastMenu_RagfairPageSize", parsed);
                PlayerPrefs.Save();
                _currentPage = 0;
                if (!_showingMyOffers && (!string.IsNullOrEmpty(_selectedCategoryId) || !string.IsNullOrEmpty(_searchInput?.text) || _lastMatchedOffers.Count > 0))
                    SearchOffers(_activeLinkedId, _activeNeededId, _activeSearchItemId);
            });
            _pageSizeInput.gameObject.SetActive(false);

            _nextBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, "→", 14f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    _currentPage++;
                    SearchOffers(_activeLinkedId, _activeNeededId, _activeSearchItemId);
                });
            var nbrt = _nextBtn.GetComponent<RectTransform>();
            nbrt.anchorMin = new Vector2(0.954f, 0.12f);
            nbrt.anchorMax = new Vector2(0.992f, 0.88f);
            nbrt.offsetMin = Vector2.zero;
            nbrt.offsetMax = Vector2.zero;
            _nextBtn.gameObject.SetActive(false);

            // 1. Left: Handbook Categories (0.01 .. 0.25 X, 0.01 .. 0.925 Y)
            var catPanel = FastMenuWidgets.CreatePanel("CategoriesPanel", transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.25f, 0.925f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);
            var (_, catContent) = FastMenuWidgets.CreateVerticalScroll(catPanel.transform, "CategoriesScroll");
            catContent.offsetMin = Vector2.zero;
            catContent.offsetMax = Vector2.zero;
            _catContent = catContent;
            var cvlg = catContent.gameObject.AddComponent<VerticalLayoutGroup>();
            cvlg.padding = new RectOffset(3, 3, 3, 3);
            cvlg.spacing = 2f;
            cvlg.childControlWidth = true;
            cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            catContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 2. Full Right: Offers Stash-like Grid (0.26 .. 0.99 X, 0.01 .. 0.925 Y)
            // Dropping an item anywhere here opens the Sell Offer popup!
            var listPanel = FastMenuWidgets.CreatePanel("OffersPanel", transform,
                new Vector2(0.26f, 0.01f), new Vector2(0.99f, 0.925f),
                new Color(0.03f, 0.035f, 0.04f, 1f), FastMenuWidgets.BorderOlive);
            listPanel.AddComponent<CustomDropZone>().OnDropAction = _ => OnItemDroppedToRagfair();
            FastMenuWidgets.CreateStashStyleGrid(listPanel.transform, "RagfairOffersGrid", CustomDragState.CurrentStashCellSize, out _offersContent, showGridLines: false);
            _offersContent.gameObject.AddComponent<CustomDropZone>().OnDropAction = _ => OnItemDroppedToRagfair();
            var offersBox = _offersContent.gameObject.AddComponent<CustomBoxSelectArea>();
            offersBox.GridRect = _offersContent;
            offersBox.InvController = CustomDragState.InvController;
            var oldSr = listPanel.GetComponentInChildren<ScrollRect>(true);
            if (oldSr != null)
            {
                var vp = oldSr.viewport;
                var cnt = oldSr.content;
                var vsb = oldSr.verticalScrollbar;
                var srGo = oldSr.gameObject;
                DestroyImmediate(oldSr);
                var bsr = srGo.AddComponent<BoxSelectScrollRect>();
                bsr.viewport = vp;
                bsr.content = cnt;
                bsr.horizontal = false;
                bsr.vertical = true;
                bsr.verticalScrollbar = vsb;
                bsr.scrollSensitivity = 36f;
                bsr.BoxSelector = offersBox;
            }
            CustomDragState.OnRagfairOfferDroppedToStash = offer => PurchaseOffer(offer);
            CustomDragState.OnRagfairOfferDroppedAtCell = (offer, tx, ty, rot) => PurchaseOffer(offer, tx, ty, rot);
        }

        private void OnItemDroppedToRagfair()
        {
            var dragged = CustomDragState.DraggedItem;
            if (dragged == null) return;
            if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1)
            {
                var group = CustomDragState.DraggedGroup.Where(i => i != null).ToList();
                CustomDragState.EndDrag();
                CustomDragState.ClearSelection();
                var expanded = CustomDragState.ExpandItemsForSale(group).Where(i => i.CanSellOnRagfair).ToList();
                int added = EnqueueJunkForRagfairAutoSell(expanded.Select(i => i.Id));
                if (added > 0)
                {
                    _nextAutoSellTick = 0f;
                    FastMenuUI.ShowBottomRightToast(Loc.T($"В очередь барахолки добавлено: {added} предм. (мин. цена -1 ₽)", $"Queued for Flea Market: {added} items (min price -1 ₽)"));
                    _ = ProcessAutoSellQueueTickAsync(CustomDragState.EftSession, CustomDragState.InvController, msg => FastMenuUI.ShowBottomRightToast(msg));
                }
                return;
            }
            if (CustomDragState.HasNestedItems(dragged))
            {
                if (dragged is EFT.InventoryLogic.Weapon && !FastMenuUI.SellJunkWeaponParts)
                {
                    CustomDragState.EndDrag();
                    OpenSellPopup(dragged);
                    return;
                }
                CustomDragState.EndDrag();
                var expanded = CustomDragState.ExpandItemsForSale(new[] { dragged }).Where(i => i.CanSellOnRagfair).ToList();
                int added = EnqueueJunkForRagfairAutoSell(expanded.Select(i => i.Id));
                if (added > 0)
                {
                    _nextAutoSellTick = 0f;
                    FastMenuUI.ShowBottomRightToast(Loc.T($"В очередь барахолки добавлено: {added} предм. (мин. цена -1 ₽)", $"Queued for Flea Market: {added} items (min price -1 ₽)"));
                    _ = ProcessAutoSellQueueTickAsync(CustomDragState.EftSession, CustomDragState.InvController, msg => FastMenuUI.ShowBottomRightToast(msg));
                }
                return;
            }
            CustomDragState.EndDrag();
            OpenSellPopup(dragged);
        }

        private static bool AreItemsIdenticalForRagfair(Item? a, Item? b)
        {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            if (a.StringTemplateId != b.StringTemplateId) return false;

            var repA = a.GetItemComponent<RepairableComponent>();
            var repB = b.GetItemComponent<RepairableComponent>();
            if (repA != null || repB != null)
            {
                if (repA == null || repB == null) return false;
                if (Math.Abs(repA.Durability - repB.Durability) > 0.01f) return false;
                if (Math.Abs(repA.MaxDurability - repB.MaxDurability) > 0.01f) return false;
            }

            var mkA = a.GetItemComponent<MedKitComponent>();
            var mkB = b.GetItemComponent<MedKitComponent>();
            if (mkA != null || mkB != null)
            {
                if (mkA == null || mkB == null || Math.Abs(mkA.HpResource - mkB.HpResource) > 0.01f) return false;
            }

            var resA = a.GetItemComponent<ResourceComponent>();
            var resB = b.GetItemComponent<ResourceComponent>();
            if (resA != null || resB != null)
            {
                if (resA == null || resB == null || Math.Abs(resA.Value - resB.Value) > 0.01f) return false;
            }

            if (a is Magazine magA && b is Magazine magB)
            {
                if (magA.Count != magB.Count) return false;
                var ammoA = (magA.Cartridges?.Items ?? Enumerable.Empty<Item>()).GroupBy(x => x.StringTemplateId)
                    .ToDictionary(g => g.Key, g => g.Sum(x => Math.Max(1, x.StackObjectsCount)));
                var ammoB = (magB.Cartridges?.Items ?? Enumerable.Empty<Item>()).GroupBy(x => x.StringTemplateId)
                    .ToDictionary(g => g.Key, g => g.Sum(x => Math.Max(1, x.StackObjectsCount)));
                if (ammoA.Count != ammoB.Count) return false;
                foreach (var kv in ammoA)
                {
                    if (!ammoB.TryGetValue(kv.Key, out int cntB) || cntB != kv.Value) return false;
                }
            }

            if (a is CompoundItem ca && b is CompoundItem cb)
            {
                if (ca.Grids != null && ca.Grids.Any(g => g != null && g.Items.Any())) return false;
                if (cb.Grids != null && cb.Grids.Any(g => g != null && g.Items.Any())) return false;

                var slotsA = ca.Slots?.Where(s => s != null).ToDictionary(s => s.ID, s => (Item?)s.ContainedItem) ?? new Dictionary<string, Item?>();
                var slotsB = cb.Slots?.Where(s => s != null).ToDictionary(s => s.ID, s => (Item?)s.ContainedItem) ?? new Dictionary<string, Item?>();
                if (slotsA.Count != slotsB.Count) return false;
                foreach (var kv in slotsA)
                {
                    if (!slotsB.TryGetValue(kv.Key, out var subB)) return false;
                    if (!AreItemsIdenticalForRagfair(kv.Value, subB)) return false;
                }
            }
            return true;
        }

        public static readonly List<string> AutoSellQueueItemIds = new();
        private static bool _autoSellInFlight;
        private static volatile bool _autoSellCancelRequested;
        public static bool IsAutoSellInFlight => _autoSellInFlight;
        public static int AutoSellTotalCount { get; private set; }
        public static int AutoSellSoldCount { get; private set; }
        private static float _nextAutoSellTick;

        public static void CancelAutoSellQueue()
        {
            _autoSellCancelRequested = true;
            AutoSellQueueItemIds.Clear();
            AutoSellTotalCount = 0;
            AutoSellSoldCount = 0;
        }

        public static int EnqueueJunkForRagfairAutoSell(IEnumerable<string> itemIds)
        {
            bool wasEmpty = AutoSellQueueItemIds.Count == 0 && !_autoSellInFlight;
            int added = 0;
            foreach (var id in itemIds)
            {
                if (!string.IsNullOrEmpty(id) && !AutoSellQueueItemIds.Contains(id))
                {
                    AutoSellQueueItemIds.Add(id);
                    added++;
                }
            }
            if (wasEmpty)
            {
                AutoSellSoldCount = 0;
                AutoSellTotalCount = AutoSellQueueItemIds.Count;
            }
            else if (added > 0)
            {
                AutoSellTotalCount += added;
            }
            return added;
        }

        public static async System.Threading.Tasks.Task ProcessAutoSellQueueTickAsync(
            IEftSession? session, InventoryController? invCtrl, Action<string>? onToast = null)
        {
            if (_autoSellInFlight || AutoSellQueueItemIds.Count == 0) return;
            if (Time.unscaledTime < _nextAutoSellTick) return;
            _nextAutoSellTick = Time.unscaledTime + 2.0f;

            var rf = session?.RagFair;
            var stash = invCtrl?.Inventory?.Stash ?? session?.Profile?.Inventory?.Stash;
            if (session == null || stash == null) return;
            int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            if ((session.Profile?.Info?.Level ?? 1) < minLv)
                return;

            _autoSellCancelRequested = false;
            _autoSellInFlight = true;
            try
            {
                while (AutoSellQueueItemIds.Count > 0 && !_autoSellCancelRequested)
                {
                    if (rf != null && rf.MaxOffersCount > 0 && rf.MyOffersCount >= rf.MaxOffersCount)
                        break;

                    var allStashItems = stash.GetAllItems().Where(i => i != null).ToList();
                    var byId = new Dictionary<string, Item>();
                    foreach (var stIt in allStashItems)
                        if (!string.IsNullOrEmpty(stIt.Id)) byId[stIt.Id] = stIt;

                    var queuedSet = new HashSet<string>(AutoSellQueueItemIds);
                    Item? item = null;
                    string nextId = "";
                    bool deferredForChild = false;

                    for (int qi = 0; qi < AutoSellQueueItemIds.Count; qi++)
                    {
                        string candId = AutoSellQueueItemIds[qi];
                        if (CustomTradersView.IsItemSoldOrPending(candId) || !byId.TryGetValue(candId, out var cand) || !cand.CanSellOnRagfair || CustomDragState.IsItemLockedOrInLockedContainer(cand))
                        {
                            AutoSellQueueItemIds.RemoveAt(qi);
                            FastMenuWidgets.UnmarkForSale(candId);
                            AutoSellTotalCount = Math.Max(AutoSellSoldCount + AutoSellQueueItemIds.Count, 0);
                            qi--;
                            continue;
                        }

                        if (cand is CompoundItem candCi)
                        {
                            var nested = candCi.GetAllItems()?.Where(ch => ch != null && ch != cand).ToList();
                            if (nested != null && nested.Count > 0)
                            {
                                bool hasQueuedChild = nested.Any(ch => queuedSet.Contains(ch.Id));
                                if (hasQueuedChild)
                                {
                                    deferredForChild = true;
                                    continue;
                                }
                                if (candCi.Grids != null && candCi.Grids.Any(g => g != null && g.Items.Any()))
                                {
                                    // Container has non-queued items inside — cannot sell on Ragfair
                                    AutoSellQueueItemIds.RemoveAt(qi);
                                    FastMenuWidgets.UnmarkForSale(candId);
                                    qi--;
                                    continue;
                                }
                                if (FastMenuWidgets.IsBackpackGunSlotModInstalled && candCi is Backpack && candCi.Slots != null &&
                                    candCi.Slots.Any(s => s != null && !s.Required && s.ContainedItem != null))
                                {
                                    bool stillBlocked = false;
                                    foreach (var s in candCi.Slots)
                                    {
                                        if (s == null || s.Required || s.ContainedItem == null) continue;
                                        if (invCtrl != null)
                                        {
                                            var mvOut = ItemManipulator.QuickFindAppropriatePlace(s.ContainedItem, invCtrl, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                                            if (mvOut.Succeeded)
                                            {
                                                await invCtrl.TryRunNetworkTransaction(mvOut, null);
                                                await session.FlushOperationQueue();
                                            }
                                        }
                                        if (s.ContainedItem != null)
                                        {
                                            stillBlocked = true;
                                            break;
                                        }
                                    }
                                    if (stillBlocked)
                                    {
                                        AutoSellQueueItemIds.RemoveAt(qi);
                                        FastMenuWidgets.UnmarkForSale(candId);
                                        qi--;
                                        continue;
                                    }
                                }
                            }
                        }

                        item = cand;
                        nextId = candId;
                        break;
                    }

                    if (item == null)
                    {
                        if (deferredForChild && AutoSellQueueItemIds.Count > 0)
                            continue;
                        break;
                    }

                    // If item is attached inside a weapon/mod Slot or Magazine StackSlot, detach it to stash first
                    if ((item.Parent?.Container is EFT.InventoryLogic.Slot || item.Parent?.Container is EFT.InventoryLogic.StackSlot) && invCtrl != null)
                    {
                        var mvToStash = ItemManipulator.QuickFindAppropriatePlace(item, invCtrl, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                        if (mvToStash.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(mvToStash, null);
                            await session.FlushOperationQueue();
                        }
                        else
                        {
                            AutoSellQueueItemIds.Remove(nextId);
                            FastMenuWidgets.UnmarkForSale(nextId);
                            continue;
                        }
                    }

                    // Group all identical queued items into a single Ragfair offer slot (excluding nested items)
                    var groupItems = new List<Item> { item };
                    for (int qi = 0; qi < AutoSellQueueItemIds.Count; qi++)
                    {
                        string oid = AutoSellQueueItemIds[qi];
                        if (oid == nextId || !byId.TryGetValue(oid, out var other)) continue;
                        if (other.Parent?.Container is EFT.InventoryLogic.Slot) continue;
                        if (other is CompoundItem oci)
                        {
                            var oNested = oci.GetAllItems()?.Where(ch => ch != null && ch != other).ToList();
                            if (oNested != null && oNested.Any(ch => queuedSet.Contains(ch.Id))) continue;
                            if (oci.Grids != null && oci.Grids.Any(g => g != null && g.Items.Any())) continue;
                        }
                        if (AreItemsIdenticalForRagfair(item, other))
                            groupItems.Add(other);
                    }
                    string[] itemIds = groupItems.Select(x => x.Id).ToArray();

                    long minRub = 0;
                    try
                    {
                        var res = await session.GetOffers(0, 15, 5, false, 0, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                            item.StringTemplateId, "", "", new Dictionary<string, int>(), 0, false);
                        if (res.Succeed && res.Value?.offers != null)
                        {
                            var myId = session.Profile?.AccountId;
                            foreach (var off in res.Value.offers)
                            {
                                if (off == null || off.Locked || off.NotAvailable || !off.OnlyMoney || off.RequirementsCost <= 0) continue;
                                if (!string.IsNullOrEmpty(myId) && off.User?.Id == myId) continue;
                                if (minRub == 0 || off.RequirementsCost < minRub) minRub = off.RequirementsCost;
                            }
                        }
                    }
                    catch { }

                    if (_autoSellCancelRequested) break;
                    if (minRub <= 0)
                    {
                        var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
                        double baseP = hb != null ? hb.GetBasePrice(item.TemplateId) : 0;
                        if (baseP <= 0 && item.Template != null) baseP = item.Template.CreditsPrice;
                        minRub = Math.Max(100L, (long)Math.Round(baseP));
                    }

                    long sellPrice = Math.Max(1L, minRub - 1L);
                    var reqs = new[] { new EFT.BarterTemplate { _tpl = "5449016a4bdc2d6f028b456f", count = sellPrice } };
                    var tcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
                    if (rf != null)
                        rf.AddOffer(false, itemIds, reqs, () => tcs.TrySetResult(true));
                    else
                        session.RagfairAddOffer(false, itemIds, reqs, r => tcs.TrySetResult(r.Succeed));
                    await System.Threading.Tasks.Task.WhenAny(tcs.Task, System.Threading.Tasks.Task.Delay(4000));
                    int removedNow = 0;
                    foreach (var gId in itemIds)
                    {
                        if (AutoSellQueueItemIds.Remove(gId))
                            removedNow++;
                        FastMenuWidgets.UnmarkForSale(gId);
                    }
                    AutoSellSoldCount += removedNow;
                    if (AutoSellTotalCount < AutoSellSoldCount + AutoSellQueueItemIds.Count)
                        AutoSellTotalCount = AutoSellSoldCount + AutoSellQueueItemIds.Count;
                    string qtyTxt = itemIds.Length > 1 ? $" x{itemIds.Length}" : "";
                    onToast?.Invoke(Loc.T($"Авто-барахолка: {item.LocalizedShortName()}{qtyTxt} выставлен за {sellPrice:N0} ₽ (осталось: {AutoSellQueueItemIds.Count})", $"Auto-Flea: {item.LocalizedShortName()}{qtyTxt} listed for {sellPrice:N0} ₽ (left: {AutoSellQueueItemIds.Count})"));
                    CustomDragState.OnRefreshRequested?.Invoke();
                    await System.Threading.Tasks.Task.Delay(1200);
                    break; // 1 lot per tick to avoid overloading local SPT server SSL
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] AutoSellQueue error: {ex.Message}");
            }
            finally
            {
                _autoSellInFlight = false;
                if (AutoSellQueueItemIds.Count == 0)
                {
                    AutoSellTotalCount = 0;
                    AutoSellSoldCount = 0;
                }
            }
        }

        private void OnDisable()
        {
            if (CustomDragState.OnRagfairInstantSellRequested == InstantSellAtMinPriceMinusOneAsync)
                CustomDragState.OnRagfairInstantSellRequested = null;
        }

        private readonly HashSet<string> _pendingInstantSellIds = new();

        private async void InstantSellAtMinPriceMinusOneAsync(Item item)
        {
            if (item == null || _session == null) return;
            if (_pendingInstantSellIds.Contains(item.Id)) return;
            int playerLv = _session.Profile?.Info?.Level ?? 1;
            int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            if (playerLv < minLv)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T($"Продажа на барахолке доступна с {minLv} уровня!", $"Flea market unlocks at level {minLv}!"));
                return;
            }
            var rfLimit = _session.RagFair;
            if (rfLimit != null && rfLimit.MaxOffersCount > 0 && (rfLimit.MyOffersCount + _pendingInstantSellIds.Count) >= rfLimit.MaxOffersCount)
            {
                string limitMsg = Loc.T($"Достигнут лимит лотов на барахолке ({rfLimit.MyOffersCount}/{rfLimit.MaxOffersCount})!", $"Flea Market offer limit reached ({rfLimit.MyOffersCount}/{rfLimit.MaxOffersCount})!");
                if (_statusText != null) _statusText.text = $"<color=#E04840>{limitMsg}</color>";
                FastMenuUI.ShowBottomRightToast(limitMsg);
                return;
            }
            if (item.QuestItem || (item.Template != null && !item.Template.CanSellOnRagfair) || !item.CanSellOnRagfair)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Этот предмет нельзя выставить на барахолку.", "This item cannot be listed on Flea Market."));
                return;
            }
            if (item is CompoundItem ciSell && ciSell.Grids != null && ciSell.Grids.Any(g => g != null && g.Items.Any()))
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Нельзя выставить: внутри контейнера есть предметы!", "Cannot list: container is not empty!"));
                return;
            }

            _pendingInstantSellIds.Add(item.Id);
            bool releasedInCallback = false;
            try
            {
                if (_statusText != null) _statusText.text = Loc.T($"Поиск мин. цены для {item.LocalizedShortName()}...", $"Finding min price for {item.LocalizedShortName()}...");
                long minRub = 0;
                try
                {
                    var res = await _session.GetOffers(0, 20, 5, false, 1, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                        item.StringTemplateId, "", "", new Dictionary<string, int>(), 0, false);
                    if (this == null || gameObject == null) return;
                    if (res.Succeed && res.Value?.offers != null)
                    {
                        foreach (var off in res.Value.offers)
                        {
                            if (off == null || off.Locked || off.NotAvailable || !off.CanBeBought || off.CurrentItemCount <= 0) continue;
                            if (off.Item?.StringTemplateId != item.StringTemplateId) continue;
                            if (!off.OnlyMoney || off.Requirements == null || off.Requirements.Length == 0) continue;
                            if (off.Requirements[0]?.TemplateId != "5449016a4bdc2d6f028b456f") continue;
                            long p = off.RequirementsCost;
                            if (p > 0 && (minRub == 0 || p < minRub))
                                minRub = p;
                        }
                    }
                }
                catch { }

                if (minRub <= 0)
                {
                    try
                    {
                        var rf0 = _session.RagFair;
                        if (rf0 != null)
                        {
                            var tcs = new System.Threading.Tasks.TaskCompletionSource<long>();
                            rf0.GetMarketPrices(item.StringTemplateId, prices =>
                            {
                                tcs.TrySetResult(prices != null && prices.min > 0 ? (long)Math.Round(prices.min) : 0L);
                            });
                            minRub = await tcs.Task;
                        }
                    }
                    catch { }
                }

                if (minRub <= 0)
                {
                    FastMenuUI.ShowBottomRightToast(Loc.T($"Не найдена цена на барахолке для {item.LocalizedShortName()}", $"No Flea Market price found for {item.LocalizedShortName()}"));
                    if (_statusText != null) _statusText.text = Loc.T($"Не найдена цена на барахолке для {item.LocalizedShortName()}", $"No Flea Market price found for {item.LocalizedShortName()}");
                    return;
                }

                var rf = _session.RagFair;
                if (rf != null && rf.MaxOffersCount > 0 && rf.MyOffersCount >= rf.MaxOffersCount)
                {
                    string limitMsg = Loc.T($"Достигнут лимит лотов на барахолке ({rf.MyOffersCount}/{rf.MaxOffersCount})!", $"Flea Market offer limit reached ({rf.MyOffersCount}/{rf.MaxOffersCount})!");
                    if (_statusText != null) _statusText.text = $"<color=#E04840>{limitMsg}</color>";
                    FastMenuUI.ShowBottomRightToast(limitMsg);
                    return;
                }

                long sellPrice = Math.Max(1L, minRub - 1L);
                var reqs = new[] { new EFT.BarterTemplate { _tpl = "5449016a4bdc2d6f028b456f", count = sellPrice } };
                var itemIds = new[] { item.Id };
                string soldName = item.LocalizedShortName();
                if (rf != null)
                {
                    releasedInCallback = true;
                    rf.AddOffer(false, itemIds, reqs, () =>
                    {
                        _pendingInstantSellIds.Remove(item.Id);
                        if (_statusText != null) _statusText.text = Loc.T($"Лот выставлен: {soldName} за {sellPrice:N0} ₽", $"Offer listed: {soldName} for {sellPrice:N0} ₽");
                        FastMenuUI.ShowBottomRightToast(Loc.T($"Выставлено: {soldName} за {sellPrice:N0} ₽", $"Listed: {soldName} for {sellPrice:N0} ₽"));
                        UpdateMyOffersButton();
                        if (_showingMyOffers) ShowMyOffers();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    });
                }
                else
                {
                    releasedInCallback = true;
                    _session.RagfairAddOffer(false, itemIds, reqs, r =>
                    {
                        _pendingInstantSellIds.Remove(item.Id);
                        if (r.Succeed)
                        {
                            if (_statusText != null) _statusText.text = Loc.T($"Лот выставлен: {soldName} за {sellPrice:N0} ₽", $"Offer listed: {soldName} for {sellPrice:N0} ₽");
                            FastMenuUI.ShowBottomRightToast(Loc.T($"Выставлено: {soldName} за {sellPrice:N0} ₽", $"Listed: {soldName} for {sellPrice:N0} ₽"));
                            UpdateMyOffersButton();
                            if (_showingMyOffers) ShowMyOffers();
                            CustomDragState.OnRefreshRequested?.Invoke();
                        }
                        else
                        {
                            FastMenuUI.ShowBottomRightToast(Loc.T($"Ошибка выставления: {r.Error}", $"Listing error: {r.Error}"));
                            if (_statusText != null) _statusText.text = Loc.T($"Ошибка: {r.Error}", $"Error: {r.Error}");
                        }
                    });
                }
            }
            finally
            {
                if (!releasedInCallback)
                    _pendingInstantSellIds.Remove(item.Id);
            }
        }

        private void OpenSellPopup(Item item)
        {
            int playerLv = _session?.Profile?.Info?.Level ?? 1;
            int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            if (playerLv < minLv)
            {
                if (_statusText != null) _statusText.text = Loc.T($"Продажа на барахолке доступна с {minLv} уровня!", $"Flea market unlocks at level {minLv}!");
                FastMenuUI.ShowBottomRightToast(Loc.T($"Продажа на барахолке доступна с {minLv} уровня!", $"Flea market unlocks at level {minLv}!"));
                return;
            }
            if (!item.CanSellOnRagfair)
            {
                if (_statusText != null) _statusText.text = Loc.T("Этот предмет нельзя продать на барахолке.", "This item cannot be sold on Flea Market.");
                FastMenuUI.ShowBottomRightToast(Loc.T("Этот предмет нельзя продать на барахолке.", "This item cannot be sold on Flea Market."));
                return;
            }
            if (item is CompoundItem ciSell && ciSell.Grids != null && ciSell.Grids.Any(g => g != null && g.Items.Any()))
            {
                if (_statusText != null) _statusText.text = Loc.T("Нельзя выставить: внутри предмета есть другие предметы!", "Cannot list: item contains other items!");
                FastMenuUI.ShowBottomRightToast(Loc.T("Нельзя выставить: внутри предмета есть другие предметы!", "Cannot list: item contains other items!"));
                return;
            }
            _sellItem = item;
            _sellCurrencyTpl = "5449016a4bdc2d6f028b456f";
            _sellMatchingItems.Clear();
            _sellMatchingItems.Add(item);
            var stash = CustomDragState.InvController?.Inventory?.Stash ?? _session?.Profile?.Inventory?.Stash;
            if (stash != null)
            {
                foreach (var it in stash.GetAllItems())
                {
                    if (it == null || it == stash || it == item) continue;
                    if (!AreItemsIdenticalForRagfair(item, it)) continue;
                    _sellMatchingItems.Add(it);
                }
            }

            if (_sellPopup != null) Destroy(_sellPopup);

            _sellPopup = FastMenuWidgets.CreatePanel("RagfairSellPopup", transform,
                new Vector2(0.30f, 0.20f), new Vector2(0.70f, 0.80f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(_sellPopup.transform, _font, Loc.T("ПРОДАТЬ НА БАРАХОЛКЕ", "SELL ON FLEA MARKET"), 13.5f,
                new Vector2(0.05f, 0.88f), new Vector2(0.86f, 0.97f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(_sellPopup.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => Destroy(_sellPopup));
            var clrt = closeBtn.GetComponent<RectTransform>();
            clrt.anchorMin = new Vector2(0.88f, 0.89f);
            clrt.anchorMax = new Vector2(0.97f, 0.96f);
            clrt.offsetMin = Vector2.zero;
            clrt.offsetMax = Vector2.zero;

            _sellQtyInput = null;
            bool multi = _sellMatchingItems.Count > 1 || item is Ammo;
            var iconBox = FastMenuWidgets.CreatePanel("SellIconBox", _sellPopup.transform,
                new Vector2(0.10f, 0.50f), new Vector2(0.90f, 0.86f),
                FastMenuWidgets.GetItemTileBackgroundColor(item), FastMenuWidgets.BorderOlive);
            var iconGo = FastMenuWidgets.CreateRect("SellIcon", iconBox.transform,
                new Vector2(0.08f, 0.16f), new Vector2(0.92f, 0.92f), Color.white);
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            CustomDragState.BindItemIcon(iconImg, item);

            FastMenuWidgets.CreateText(iconBox.transform, _font, Loc.ItemName(item), 12f,
                new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.18f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            FastMenuWidgets.CreateText(_sellPopup.transform, _font, Loc.T("Цена за шт.:", "Price per item:"), 12f,
                new Vector2(0.10f, 0.42f), new Vector2(0.45f, 0.49f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            _sellFeeText = FastMenuWidgets.CreateText(_sellPopup.transform, _font, Loc.T("Комиссия: 0 ₽", "Fee: 0 ₽"), 12f,
                new Vector2(0.46f, 0.42f), new Vector2(0.90f, 0.49f),
                TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);

            var priceBox = FastMenuWidgets.CreatePanel("PriceInput", _sellPopup.transform,
                new Vector2(0.10f, 0.32f), new Vector2(0.68f, 0.41f),
                new Color(0.07f, 0.075f, 0.085f, 1f), FastMenuWidgets.BorderOlive);
            _sellPriceInput = priceBox.AddComponent<TMP_InputField>();
            _sellPriceInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            var pArea = FastMenuWidgets.CreateRect("TextArea", priceBox.transform, Vector2.zero, Vector2.one, Color.clear);
            pArea.AddComponent<RectMask2D>();
            var prt = pArea.GetComponent<RectTransform>();
            prt.offsetMin = new Vector2(6f, 2f);
            prt.offsetMax = new Vector2(-6f, -2f);
            _sellPriceInput.textViewport = prt;
            _sellPriceInput.placeholder = FastMenuWidgets.CreateText(pArea.transform, _font, Loc.T("Введите сумму продажи...", "Enter sale price..."), 12f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _sellPriceInput.textComponent = FastMenuWidgets.CreateText(pArea.transform, _font, "", 12.5f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            _sellPriceInput.onValueChanged.AddListener(_ => UpdateSellFeeText());

            var curBtn = FastMenuWidgets.CreateButton(_sellPopup.transform, _font, "₽ ▼", 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    if (_currencyPopup != null) _currencyPopup.SetActive(!_currencyPopup.activeSelf);
                });
            _sellCurrencyText = curBtn.GetComponentInChildren<TextMeshProUGUI>();
            var cbrt = curBtn.GetComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0.70f, 0.32f);
            cbrt.anchorMax = new Vector2(0.90f, 0.41f);
            cbrt.offsetMin = Vector2.zero;
            cbrt.offsetMax = Vector2.zero;

            if (multi)
            {
                FastMenuWidgets.CreateText(_sellPopup.transform, _font, Loc.T($"Количество (в схроне {_sellMatchingItems.Count}):", $"Quantity (in stash {_sellMatchingItems.Count}):"), 12f,
                    new Vector2(0.10f, 0.21f), new Vector2(0.55f, 0.29f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

                var qtyBox = FastMenuWidgets.CreatePanel("QtyInput", _sellPopup.transform,
                    new Vector2(0.56f, 0.21f), new Vector2(0.75f, 0.29f),
                    new Color(0.07f, 0.075f, 0.085f, 1f), FastMenuWidgets.BorderOlive);
                _sellQtyInput = qtyBox.AddComponent<TMP_InputField>();
                _sellQtyInput.contentType = TMP_InputField.ContentType.IntegerNumber;
                var qArea = FastMenuWidgets.CreateRect("TextArea", qtyBox.transform, Vector2.zero, Vector2.one, Color.clear);
                qArea.AddComponent<RectMask2D>();
                var qrt = qArea.GetComponent<RectTransform>();
                qrt.offsetMin = new Vector2(6f, 2f);
                qrt.offsetMax = new Vector2(-6f, -2f);
                _sellQtyInput.textViewport = qrt;
                _sellQtyInput.placeholder = FastMenuWidgets.CreateText(qArea.transform, _font, "1", 12f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
                _sellQtyInput.textComponent = FastMenuWidgets.CreateText(qArea.transform, _font, "", 12f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                _sellQtyInput.text = "1";
                _sellQtyInput.onValueChanged.AddListener(_ => UpdateSellFeeText());

                var allBtn = FastMenuWidgets.CreateButton(_sellPopup.transform, _font, Loc.Eft("All").ToUpperInvariant(), 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        if (_sellQtyInput != null)
                        {
                            int maxVal = _sellItem is Ammo
                                ? _sellMatchingItems.Sum(x => Math.Max(1, x.StackObjectsCount))
                                : _sellMatchingItems.Count;
                            _sellQtyInput.text = maxVal.ToString();
                        }
                    });
                var abrt = allBtn.GetComponent<RectTransform>();
                abrt.anchorMin = new Vector2(0.77f, 0.21f);
                abrt.anchorMax = new Vector2(0.90f, 0.29f);
                abrt.offsetMin = Vector2.zero;
                abrt.offsetMax = Vector2.zero;
            }

            var listBtn = FastMenuWidgets.CreateButton(_sellPopup.transform, _font, Loc.T("ВЫСТАВИТЬ", "LIST"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, SubmitSellOffer);
            var lbrt = listBtn.GetComponent<RectTransform>();
            lbrt.anchorMin = new Vector2(0.10f, 0.05f);
            lbrt.anchorMax = new Vector2(0.45f, 0.17f);
            lbrt.offsetMin = Vector2.zero;
            lbrt.offsetMax = Vector2.zero;

            var undercutBtn = FastMenuWidgets.CreateButton(_sellPopup.transform, _font, Loc.T("КАК НА БАРАХОЛКЕ (-1 ₽)", "MATCH FLEA (-1 ₽)"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, SubmitUndercutSellOffer);
            _sellUndercutBtnText = undercutBtn.GetComponentInChildren<TextMeshProUGUI>();
            var ubrt = undercutBtn.GetComponent<RectTransform>();
            ubrt.anchorMin = new Vector2(0.47f, 0.05f);
            ubrt.anchorMax = new Vector2(0.90f, 0.17f);
            ubrt.offsetMin = Vector2.zero;
            ubrt.offsetMax = Vector2.zero;

            // Currency Popup (₽, $, €) on top
            _currencyPopup = FastMenuWidgets.CreatePanel("CurrencyPopup", _sellPopup.transform,
                new Vector2(0.62f, 0.12f), new Vector2(0.90f, 0.31f),
                new Color(0.06f, 0.065f, 0.075f, 0.99f), FastMenuWidgets.BorderOlive);
            var cvlg = _currencyPopup.AddComponent<VerticalLayoutGroup>();
            cvlg.padding = new RectOffset(3, 3, 3, 3);
            cvlg.spacing = 2f;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = true;
            (string sym, string tpl)[] currencies =
            {
                ("₽  RUB", "5449016a4bdc2d6f028b456f"),
                ("$  USD", "5696686a4bdc2da3298b456a"),
                ("€  EUR", "569668774bdc2da2298b4568")
            };
            foreach (var (sym, tpl) in currencies)
            {
                string cSym = sym[..1];
                string cTpl = tpl;
                FastMenuWidgets.CreateButton(_currencyPopup.transform, _font, sym, 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                    {
                        _sellCurrencyTpl = cTpl;
                        _sellCurrencyText.text = $"{cSym} ▼";
                        if (_sellUndercutBtnText != null)
                            _sellUndercutBtnText.text = Loc.T($"КАК НА БАРАХОЛКЕ (-1 {cSym})", $"MATCH FLEA (-1 {cSym})");
                        _currencyPopup.SetActive(false);
                        UpdateSellFeeText();
                    });
            }
            _currencyPopup.SetActive(false);
        }

        private async void SubmitUndercutSellOffer()
        {
            if (_session == null || _sellItem == null) return;
            if (_sellItem is CompoundItem ciCheck && ciCheck.Grids != null && ciCheck.Grids.Any(g => g != null && g.Items.Any()))
            {
                _statusText.text = Loc.T("Нельзя выставить: внутри предмета есть другие предметы!", "Cannot list: item contains other items!");
                return;
            }
            _statusText.text = Loc.T("Поиск минимальной цены на барахолке...", "Finding min price on Flea Market...");
            try
            {
                var res = await _session.GetOffers(0, 20, 5, false, 1, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                    _sellItem.StringTemplateId, "", "", new Dictionary<string, int>(), 0, false);

                long minCost = 0;
                if (res.Succeed && res.Value?.offers != null)
                {
                    foreach (var off in res.Value.offers)
                    {
                        if (off == null || off.RequirementsCost <= 0) continue;
                        if (minCost == 0 || off.RequirementsCost < minCost)
                            minCost = off.RequirementsCost;
                    }
                }
                if (minCost <= 0)
                {
                    var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
                    double basePrice = hb != null ? hb.GetBasePrice(_sellItem.TemplateId) : 0;
                    if (basePrice <= 0 && _sellItem.Template != null) basePrice = _sellItem.Template.CreditsPrice;
                    minCost = (long)Math.Round(Math.Max(2, basePrice));
                }

                double curMult = _sellCurrencyTpl == "5696686a4bdc2da3298b456a" ? 140.0
                               : _sellCurrencyTpl == "569668774bdc2da2298b4568" ? 153.0 : 1.0;
                long minInCur = curMult > 1.0 ? Math.Max(2L, (long)Math.Round(minCost / curMult)) : minCost;
                long targetPrice = Math.Max(1, minInCur - 1);
                if (_sellPriceInput != null) _sellPriceInput.text = targetPrice.ToString();
                SubmitSellOffer();
            }
            catch (Exception ex)
            {
                _statusText.text = Loc.T($"Ошибка: {ex.Message}", $"Error: {ex.Message}");
            }
        }

        private void SubmitSellOffer()
        {
            if (_session == null || _sellItem == null) return;
            var rf = _session.RagFair;
            if (rf != null && rf.MaxOffersCount > 0 && rf.MyOffersCount >= rf.MaxOffersCount)
            {
                _statusText.text = $"<color=#E04840>{Loc.T($"Достигнут лимит лотов на барахолке ({rf.MyOffersCount}/{rf.MaxOffersCount})!", $"Flea Market offer limit reached ({rf.MyOffersCount}/{rf.MaxOffersCount})!")}</color>";
                return;
            }
            if (!double.TryParse(_sellPriceInput.text, out double price) || price <= 0)
            {
                _statusText.text = Loc.T("Введите корректную цену", "Enter a valid price");
                return;
            }

            int qty = 1;
            string[] itemIds;
            if (_sellItem is Ammo)
            {
                int totalAmmo = _sellMatchingItems.Sum(x => Math.Max(1, x.StackObjectsCount));
                if (_sellQtyInput != null && int.TryParse(_sellQtyInput.text, out int parsedAmmo))
                {
                    int targetAmmo = Math.Clamp(parsedAmmo, 1, Math.Max(1, totalAmmo));
                    if (targetAmmo >= totalAmmo)
                    {
                        itemIds = _sellMatchingItems.Select(x => x.Id).ToArray();
                    }
                    else
                    {
                        var picked = new List<string>();
                        int acc = 0;
                        foreach (var st in _sellMatchingItems)
                        {
                            picked.Add(st.Id);
                            acc += Math.Max(1, st.StackObjectsCount);
                            if (acc >= targetAmmo) break;
                        }
                        itemIds = picked.ToArray();
                    }
                }
                else
                {
                    itemIds = _sellMatchingItems.Select(x => x.Id).ToArray();
                }
            }
            else
            {
                if (_sellQtyInput != null && int.TryParse(_sellQtyInput.text, out int parsedQty))
                    qty = Math.Clamp(parsedQty, 1, Math.Max(1, _sellMatchingItems.Count));
                itemIds = _sellMatchingItems.Take(qty).Select(x => x.Id).ToArray();
            }
            if (itemIds.Length == 0) itemIds = new[] { _sellItem.Id };
            if (_sellItem is CompoundItem ciSell && ciSell.Grids != null && ciSell.Grids.Any(g => g != null && g.Items.Any()))
            {
                _statusText.text = Loc.T("Нельзя выставить: внутри предмета есть другие предметы!", "Cannot list: item contains other items!");
                return;
            }

            var reqs = new[]
            {
                new EFT.BarterTemplate { _tpl = _sellCurrencyTpl, count = price }
            };
            _statusText.text = Loc.T("Выставление лота...", "Listing offer...");
            var soldName = _sellItem.LocalizedShortName();

            if (rf != null)
            {
                rf.AddOffer(false, itemIds, reqs, () =>
                {
                    _statusText.text = itemIds.Length > 1 ? Loc.T($"Лот выставлен: {soldName} x{itemIds.Length}", $"Offer listed: {soldName} x{itemIds.Length}") : Loc.T($"Лот выставлен: {soldName}", $"Offer listed: {soldName}");
                    _sellItem = null;
                    _sellMatchingItems.Clear();
                    if (_sellPopup != null) Destroy(_sellPopup);
                    UpdateMyOffersButton();
                    if (_showingMyOffers) ShowMyOffers();
                    CustomDragState.OnRefreshRequested?.Invoke();
                });
            }
            else
            {
                _session.RagfairAddOffer(false, itemIds, reqs, res =>
                {
                    if (res.Succeed)
                    {
                        _statusText.text = itemIds.Length > 1 ? Loc.T($"Лот выставлен: {soldName} x{itemIds.Length}", $"Offer listed: {soldName} x{itemIds.Length}") : Loc.T($"Лот выставлен: {soldName}", $"Offer listed: {soldName}");
                        _sellItem = null;
                        _sellMatchingItems.Clear();
                        if (_sellPopup != null) Destroy(_sellPopup);
                        UpdateMyOffersButton();
                        if (_showingMyOffers) ShowMyOffers();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                    else
                    {
                        _statusText.text = Loc.T($"Ошибка: {res.Error}", $"Error: {res.Error}");
                    }
                });
            }
        }

        private void UpdateSellFeeText()
        {
            if (_sellFeeText == null || _sellItem == null || _sellPriceInput == null) return;
            if (!double.TryParse(_sellPriceInput.text, out double price) || price <= 0)
            {
                _sellFeeText.text = Loc.T("Комиссия: 0 ₽", "Fee: 0 ₽");
                return;
            }
            int qty = 1;
            if (_sellQtyInput != null && int.TryParse(_sellQtyInput.text, out int pq))
                qty = Math.Clamp(pq, 1, Math.Max(1, _sellMatchingItems.Count));

            double mult = _sellCurrencyTpl == "5696686a4bdc2da3298b456a" ? 140.0
                        : _sellCurrencyTpl == "569668774bdc2da2298b4568" ? 153.0 : 1.0;
            double offerRub = price * mult * qty;
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            double baseUnit = hb != null ? hb.GetBasePrice(_sellItem.TemplateId) : 0;
            if (baseUnit <= 0 && _sellItem.Template != null) baseUnit = _sellItem.Template.CreditsPrice;
            double baseTotal = Math.Max(100.0, baseUnit * qty);

            double ratio = offerRub / baseTotal;
            double fee = ratio >= 1.0
                ? baseTotal * 0.05 * Math.Pow(4.0, Math.Min(3.5, Math.Log10(ratio))) + offerRub * 0.05
                : offerRub * 0.05 * Math.Pow(4.0, Math.Min(3.5, Math.Log10(1.0 / Math.Max(0.01, ratio)))) + baseTotal * 0.05;
            long feeRub = Math.Max(1L, (long)Math.Round(fee));
            _sellFeeText.text = Loc.T($"Комиссия: ~{feeRub:N0} ₽", $"Fee: ~{feeRub:N0} ₽");
        }

        private void UpdateMyOffersButton()
        {
            var rf = _session?.RagFair;
            if (_repText != null)
            {
                float rep = rf?.MyRating ?? 0f;
                if (_lastKnownRep < 0f)
                {
                    _lastKnownRep = PlayerPrefs.GetFloat("FastMenu_LastRagfairRep", rep);
                }
                if (rep > _lastKnownRep + 0.0001f)
                {
                    _repTrend = 1;
                    _lastKnownRep = rep;
                    PlayerPrefs.SetFloat("FastMenu_LastRagfairRep", rep);
                    PlayerPrefs.Save();
                }
                else if (rep < _lastKnownRep - 0.0001f)
                {
                    _repTrend = -1;
                    _lastKnownRep = rep;
                    PlayerPrefs.SetFloat("FastMenu_LastRagfairRep", rep);
                    PlayerPrefs.Save();
                }
                string arrow = _repTrend > 0 ? " <color=#7CC850>▲</color>" : (_repTrend < 0 ? " <color=#E05050>▼</color>" : "");
                _repText.text = $"{Loc.T("Реп", "Rep")}: {rep:0.##}{arrow}";
            }
            if (_myOffersBtn == null || _myOffersBtnTxt == null) return;
            int myCount = rf?.MyOffersCount ?? 0;
            int maxCount = rf?.MaxOffersCount ?? 0;
            _myOffersBtnTxt.text = $"{myCount}/{maxCount}";
            bool isMax = maxCount > 0 && myCount >= maxCount;
            var bg = _myOffersBtn.GetComponent<Image>();
            if (bg != null)
                bg.color = isMax ? new Color(0.55f, 0.14f, 0.12f, 1f) : FastMenuWidgets.BtnNormal;
            _myOffersBtnTxt.color = isMax ? Color.white : FastMenuWidgets.TextGold;
        }

        private void ShowMyOffers()
        {
            _showingMyOffers = true;
            UpdateMyOffersButton();
            var rf = _session?.RagFair;
            if (rf == null || _offersContent == null) return;

            if (_prevBtn != null) _prevBtn.gameObject.SetActive(false);
            if (_nextBtn != null) _nextBtn.gameObject.SetActive(false);
            _lastReturnedItems.Clear();
            if (_collectAllBtn != null)
            {
                _collectAllBtn.gameObject.SetActive(true);
                _collectAllBtn.interactable = false;
                if (_collectAllBtnTxt != null) _collectAllBtnTxt.text = Loc.T("СОБРАТЬ ВСЁ", "COLLECT ALL");
            }

            _myOfferTimerLabels.Clear();
            for (int i = _offersContent.childCount - 1; i >= 0; i--)
                Destroy(_offersContent.GetChild(i).gameObject);

            var rawOffers = rf.MyOffers?.Where(o => o?.Item != null).ToList() ?? new List<EFT.UI.Ragfair.Offer>();
            var offers = new List<EFT.UI.Ragfair.Offer>();
            foreach (var o in rawOffers)
            {
                if (_cancelledOfferIds.Contains(o.Id) && !_cancellingUntilUnix.ContainsKey(o.Id))
                {
                    rf.RemoveOffer(o);
                    rf.RemoveOfferFromList(o.Id);
                    continue;
                }
                offers.Add(o);
            }
            _statusText.text = Loc.T($"Мои лоты: {offers.Count}/{rf.MaxOffersCount}", $"My offers: {offers.Count}/{rf.MaxOffersCount}");
            if (offers.Count == 0)
            {
                _offersContent.sizeDelta = new Vector2(_offersContent.sizeDelta.x, 400f);
                _ = AppendRagfairMessageReturnsAsync(0);
                return;
            }

            float cell = CustomDragState.CurrentStashCellSize;
            float viewW = Math.Max(600f, ((RectTransform)_offersContent.parent).rect.width);
            int cols = Math.Max(4, Mathf.FloorToInt(viewW / cell));
            var packed = FastMenuWidgets.PackItemsTight(offers, o => o.Item, cols, out _);
            int actualRows = packed.Count == 0 ? 1 : packed.Max(p => p.Y + p.H);
            _offersContent.sizeDelta = new Vector2(cols * cell, Math.Max(6, actualRows) * cell);

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            bool expiredAny = false;
            foreach (var p in packed)
            {
                var off = p.Entry;
                bool isCancelling = _cancellingUntilUnix.TryGetValue(off.Id, out long until);
                long left = isCancelling ? (until - now) : 0;
                if (isCancelling && left <= 0)
                {
                    _cancellingUntilUnix.Remove(off.Id);
                    _cancelledOfferIds.Add(off.Id);
                    rf.RemoveOffer(off);
                    rf.RemoveOfferFromList(off.Id);
                    expiredAny = true;
                    continue;
                }

                string bottomLabel = isCancelling
                    ? Loc.T($"Отмена: {TimeSpan.FromSeconds(Math.Max(0, left)):mm\\:ss}", $"Cancel: {TimeSpan.FromSeconds(Math.Max(0, left)):mm\\:ss}")
                    : $"{FormatOfferPrice(off)} (x{off.CurrentItemCount})";
                Color border = isCancelling ? new Color(0.35f, 0.35f, 0.35f, 0.80f) : FastMenuWidgets.TextGold;

                var tile = FastMenuWidgets.SpawnStashStyleTile(_offersContent, off.Item, p.X, p.Y, p.W, p.H, cell, _font,
                    bottomLabel, border, isCancelling ? null : (Action)(() => OnMyOfferClicked(off)));

                if (isCancelling)
                {
                    var bgImg = tile.GetComponent<Image>();
                    if (bgImg != null) bgImg.color = new Color(0.12f, 0.12f, 0.12f, 0.75f);
                    var btn = tile.GetComponent<Button>();
                    if (btn != null) btn.interactable = false;
                    var iconTr = tile.transform.Find("Icon");
                    if (iconTr != null && iconTr.TryGetComponent<Image>(out var iconImg))
                        iconImg.color = new Color(0.45f, 0.45f, 0.45f, 0.55f);
                }

                var tmps = tile.GetComponentsInChildren<TextMeshProUGUI>(true);
                var bTmp = tmps.Length > 1 ? tmps[^1] : tmps.FirstOrDefault();
                if (bTmp != null && isCancelling)
                {
                    bTmp.color = FastMenuWidgets.TextDim;
                    _myOfferTimerLabels[off.Id] = (bTmp, off);
                }

                if (!isCancelling)
                {
                    var hover = tile.AddComponent<RagfairOfferHover>();
                    hover.Item = off.Item;
                    hover.Offer = off;
                    hover.CanvasRoot = transform.root;
                    hover.Font = _font;
                }
            }

            if (expiredAny)
            {
                SaveCancelTimers();
                UpdateMyOffersButton();
            }

            _ = AppendRagfairMessageReturnsAsync(packed.Count == 0 ? 0 : packed.Max(p => p.Y + p.H));
        }

        private async System.Threading.Tasks.Task AppendRagfairMessageReturnsAsync(int startRow)
        {
            if (!_showingMyOffers || _offersContent == null || _session == null) return;
            var social = HarmonyLib.AccessTools.Property(_session.GetType(), "SocialNetwork")?.GetValue(_session) as SocialNetwork;
            var invCtrl = CustomDragState.InvController;
            if (social == null || invCtrl == null) return;

            var returnedItems = await CustomMessagesView.GetRagfairUnclaimedItemsAsync(social);
            if (this == null || !_showingMyOffers || _offersContent == null || returnedItems.Count == 0) return;

            var rf = _session.RagFair;
            if (rf?.MyOffers != null)
            {
                var retIds = new HashSet<string>(returnedItems.Select(x => x.Id));
                var retTpls = new HashSet<string>(returnedItems.Select(x => x.StringTemplateId));
                bool removedAny = false;
                foreach (var off in rf.MyOffers.ToList())
                {
                    if (off?.Item == null) continue;
                    bool matchesReturned = retIds.Contains(off.Item.Id) ||
                                           (_cancellingUntilUnix.ContainsKey(off.Id) && retTpls.Contains(off.Item.StringTemplateId));
                    if (matchesReturned)
                    {
                        _cancellingUntilUnix.Remove(off.Id);
                        rf.RemoveOffer(off);
                        removedAny = true;
                    }
                }
                if (removedAny)
                {
                    SaveCancelTimers();
                    UpdateMyOffersButton();
                    ShowMyOffers();
                    return;
                }
            }

            _lastReturnedItems.Clear();
            _lastReturnedItems.AddRange(returnedItems);
            UpdateCollectAllButtonState();

            float cell = CustomDragState.CurrentStashCellSize;
            float viewW = Math.Max(600f, ((RectTransform)_offersContent.parent).rect.width);
            int cols = Math.Max(4, Mathf.FloorToInt(viewW / cell));
            var packed = FastMenuWidgets.PackItemsTight(returnedItems, it => it, cols, out int retRows);
            int totalRows = startRow + Math.Max(1, retRows);
            _offersContent.sizeDelta = new Vector2(cols * cell, Math.Max(6, totalRows) * cell);

            foreach (var p in packed)
            {
                var captured = p.Entry;
                string retLbl = IsMoneyTemplate(captured.StringTemplateId)
                    ? $"{captured.StackObjectsCount:N0} {(captured.StringTemplateId == "5696686a4bdc2da3298b456a" ? "$" : captured.StringTemplateId == "569668774bdc2da2298b4568" ? "€" : "₽")}"
                    : Loc.Eft("TAKE", "ЗАБРАТЬ", "TAKE");
                var tile = FastMenuWidgets.SpawnStashStyleTile(_offersContent, captured, p.X, p.Y + startRow, p.W, p.H, cell, _font,
                    retLbl, FastMenuWidgets.TextGreen, async () =>
                    {
                        if (await CustomMessagesView.ClaimAttachmentItemAsync(invCtrl, captured))
                        {
                            CustomDragState.OnRefreshRequested?.Invoke();
                            ShowMyOffers();
                        }
                    });
                var claimDrag = tile.AddComponent<ClaimAttachmentDraggable>();
                claimDrag.Item = captured;
                claimDrag.CanvasRoot = transform.root;
                claimDrag.OnClaimed = () =>
                {
                    CustomDragState.OnRefreshRequested?.Invoke();
                    if (_showingMyOffers) ShowMyOffers();
                };
                var hover = tile.AddComponent<RagfairOfferHover>();
                hover.Item = captured;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
            }
        }

        private string GetCancelTimersPath()
        {
            string pid = _session?.Profile?.Id ?? "default";
            return System.IO.Path.Combine(BepInEx.Paths.ConfigPath, $"FastMenu_ragfair_cancel_{pid}.json");
        }

        private string GetCancelledIdsPath()
        {
            string pid = _session?.Profile?.Id ?? "default";
            return System.IO.Path.Combine(BepInEx.Paths.ConfigPath, $"FastMenu_ragfair_cancelled_{pid}.json");
        }

        private void LoadCancelTimers()
        {
            try
            {
                string path = GetCancelTimersPath();
                if (System.IO.File.Exists(path))
                {
                    var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, long>>(System.IO.File.ReadAllText(path));
                    if (loaded != null)
                    {
                        _cancellingUntilUnix.Clear();
                        foreach (var kv in loaded)
                            _cancellingUntilUnix[kv.Key] = kv.Value;
                    }
                }
                string cPath = GetCancelledIdsPath();
                if (System.IO.File.Exists(cPath))
                {
                    var cLoaded = Newtonsoft.Json.JsonConvert.DeserializeObject<List<string>>(System.IO.File.ReadAllText(cPath));
                    _cancelledOfferIds.Clear();
                    if (cLoaded != null)
                        foreach (var id in cLoaded)
                            if (!string.IsNullOrEmpty(id)) _cancelledOfferIds.Add(id);
                }
            }
            catch { }
        }

        private void SaveCancelTimers()
        {
            try
            {
                var myIds = new HashSet<string>(_session?.RagFair?.MyOffers?.Where(o => o != null).Select(o => o.Id) ?? Enumerable.Empty<string>());
                var toSave = myIds.Count > 0
                    ? _cancellingUntilUnix.Where(kv => myIds.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value)
                    : new Dictionary<string, long>(_cancellingUntilUnix);
                System.IO.File.WriteAllText(GetCancelTimersPath(), Newtonsoft.Json.JsonConvert.SerializeObject(toSave));
                System.IO.File.WriteAllText(GetCancelledIdsPath(), Newtonsoft.Json.JsonConvert.SerializeObject(_cancelledOfferIds.ToList()));
            }
            catch { }
        }

        private void OnMyOfferClicked(EFT.UI.Ragfair.Offer off)
        {
            var rf = _session?.RagFair;
            if (rf == null || off == null) return;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (_cancellingUntilUnix.TryGetValue(off.Id, out long until))
            {
                if (now < until)
                    _statusText.text = Loc.T($"Товар снимается с продажи ({TimeSpan.FromSeconds(until - now):mm\\:ss}) — после таймера вернётся в Сообщения", $"Offer cancelling ({TimeSpan.FromSeconds(until - now):mm\\:ss}) — will return to Messages after timer");
                return;
            }

            if (_confirmPopup != null) Destroy(_confirmPopup);
            _confirmPopup = FastMenuWidgets.CreatePanel("CancelOfferConfirm", transform,
                new Vector2(0.30f, 0.36f), new Vector2(0.70f, 0.64f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(_confirmPopup.transform, _font,
                Loc.T($"<size=14><color=#E0C060>ОТМЕНИТЬ ТОВАР?</color></size>\n\n{off.Item?.LocalizedName()}\nПосле отмены пойдёт таймер 2 мин., затем товар вернётся в Сообщения (Барахолка).", $"<size=14><color=#E0C060>REMOVE OFFER?</color></size>\n\n{off.Item?.LocalizedName()}\nA 2 min timer will start, then the item will return to Messages (Flea Market)."),
                12f, new Vector2(0.05f, 0.32f), new Vector2(0.95f, 0.92f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var yesBtn = FastMenuWidgets.CreateButton(_confirmPopup.transform, _font, Loc.Eft("Yes"), 13f,
                FastMenuWidgets.BtnDanger, Color.white, () =>
                {
                    Destroy(_confirmPopup);
                    _cancellingUntilUnix[off.Id] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 120;
                    _cancelledOfferIds.Add(off.Id);
                    SaveCancelTimers();
                    ShowMyOffers();
                });
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.10f, 0.08f);
            yrt.anchorMax = new Vector2(0.47f, 0.27f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(_confirmPopup.transform, _font, Loc.Eft("No"), 13f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => Destroy(_confirmPopup));
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.53f, 0.08f);
            nrt.anchorMax = new Vector2(0.90f, 0.27f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private static bool IsOfferFullCondition(EFT.UI.Ragfair.Offer? off)
        {
            var item = off?.Item;
            if (item == null) return false;
            var rep = item.GetItemComponent<RepairableComponent>();
            if (rep != null && rep.MaxDurability > 0f && rep.Durability < rep.MaxDurability - 0.01f)
                return false;
            var res = item.GetItemComponent<ResourceComponent>();
            if (res != null && res.MaxResource > 0f && res.Value < res.MaxResource - 0.01f)
                return false;
            var med = item.GetItemComponent<MedKitComponent>();
            if (med != null && med.MaxHpResource > 0 && med.HpResource < med.MaxHpResource - 0.01f)
                return false;
            var fd = item.GetItemComponent<FoodDrinkComponent>();
            if (fd != null && fd.MaxResource > 0f && fd.HpPercent < fd.MaxResource - 0.01f)
                return false;
            if (item is CompoundItem ci)
            {
                foreach (var sub in ci.GetAllItems())
                {
                    if (sub == null || sub == item) continue;
                    var subRep = sub.GetItemComponent<RepairableComponent>();
                    if (subRep != null && subRep.MaxDurability > 0f && subRep.Durability < subRep.MaxDurability - 0.01f)
                        return false;
                }
            }
            return true;
        }

        private void ApplyArmorFilterAndRender()
        {
            var list = _armorClassFilter > 0
                ? _lastMatchedOffers.Where(o => FastMenuWidgets.GetEffectiveArmorOrAmmoClass(o?.Item) == _armorClassFilter).ToList()
                : _lastMatchedOffers;
            if (_fullConditionOnly)
                list = list.Where(IsOfferFullCondition).ToList();
            if (_hideLockedOffers)
                list = list.Where(o => o != null && !GetOfferLockReason(o, out _)).ToList();
            if (_offersContent != null) _offersContent.gameObject.SetActive(list.Count > 0);
            RenderOfferGrid(list);
            string clsTag = _armorClassFilter > 0 ? $" | {Loc.T("Кл.", "Cl.")}{_armorClassFilter}" : "";
            string fullTag = _fullConditionOnly ? " | 100%" : "";
            _statusText.text = Loc.T($"Стр. {_currentPage + 1} | Найдено: {list.Count}{clsTag}{fullTag}", $"Page {_currentPage + 1} | Found: {list.Count}{clsTag}{fullTag}");
            if (_prevBtn != null) _prevBtn.gameObject.SetActive(_currentPage > 0);
            if (_nextBtn != null) _nextBtn.gameObject.SetActive(_hasNextPage);
            if (_pageSizeInput != null) _pageSizeInput.gameObject.SetActive(!_showingMyOffers);
        }

        private static readonly string[] TopCategoryOrder =
        {
            "5b47574386f77428ca22b2f1", // Предметы для бартера
            "5b5f701386f774093f2ed3c4", // Снаряжение
            "5b5f71a686f77447ed5636ab", // Оружейные части и моды
            "5b5f78dc86f77409407a7f8e", // Оружие
            "5b47574386f77428ca22b33b", // Боеприпасы
            "5b47574386f77428ca22b339", // Провизия
            "5b47574386f77428ca22b338", // Медикаменты
            "5b47574386f77428ca22b342", // Ключи
            "5b47574386f77428ca22b341", // Инфо предметы
            "5b47574386f77428ca22b345", // Спецоборудование
            "5b47574386f77428ca22b343", // Карты
            "5b5f78b786f77447ed5636af"  // Деньги
        };

        private static bool IsHiddenCategory(EFT.HandBook.HandbookNode? c)
        {
            if (c?.Data == null) return true;
            string id = c.Data.Id ?? "";
            if (id == "5b47574386f77428ca22b346" || id == "65649eb40bf0ed77b8044453")
                return true;
            string loc = (c.Data.Name?.Localized() ?? id).ToLowerInvariant();
            if (loc.Contains("скрыто") || loc.Contains("встроенные пластины") || loc.Contains("предметы заданий") ||
                loc.Contains("built-in") || loc.Contains("quest items"))
                return true;
            return false;
        }

        private static int GetTopCategoryRank(EFT.HandBook.HandbookNode c)
        {
            string id = c.Data?.Id ?? "";
            int idx = Array.IndexOf(TopCategoryOrder, id);
            if (idx >= 0) return idx;
            string loc = (c.Data?.Name?.Localized() ?? "").ToLowerInvariant();
            if (loc.Contains("бартер") || loc.Contains("barter")) return 0;
            if (loc.Contains("снаряж") || loc.Contains("gear") || loc.Contains("equipment")) return 1;
            if (loc.Contains("моды") || loc.Contains("оружейные части") || loc.Contains("weapon mods") || loc.Contains("parts")) return 2;
            if (loc == "оружие" || loc.Contains("weapons")) return 3;
            if (loc.Contains("боеприпас") || loc.Contains("ammunition") || loc.Contains("ammo")) return 4;
            if (loc.Contains("провиз") || loc.Contains("provisions")) return 5;
            if (loc.Contains("медикамент") || loc.Contains("meds") || loc.Contains("medication")) return 6;
            if (loc.Contains("ключ") || loc.Contains("keys")) return 7;
            if (loc.Contains("инфо") || loc.Contains("info")) return 8;
            if (loc.Contains("спецоборуд") || loc.Contains("special")) return 9;
            if (loc.Contains("карт") || loc.Contains("maps")) return 10;
            if (loc.Contains("деньг") || loc.Contains("money")) return 11;
            return 100 + (c.Data?.Order ?? 0);
        }

        private static bool ItemBelongsToCategory(Item? item, string categoryId, EFT.HandBook.Handbook? hb)
        {
            if (item == null || string.IsNullOrEmpty(categoryId)) return true;
            if (categoryId == AmmoLooseCategoryId) return item is Ammo;
            if (categoryId == AmmoPacksCategoryId) return item is AmmoBox;
            if (categoryId == AmmoRootCategoryId) return item is Ammo || item is AmmoBox;
            if (item.StringTemplateId == categoryId) return true;
            if (hb == null) return false;
            EFT.HandBook.HandbookNode? cur = null;
            hb.StructuredItems?.TryGetValue(item.StringTemplateId, out cur);
            if (cur == null) hb.AllNodes?.TryGetValue(item.StringTemplateId, out cur);
            if (cur == null) cur = hb[item.StringTemplateId];
            int guard = 0;
            while (cur != null && guard++ < 24)
            {
                if (cur.Data?.Id == categoryId) return true;
                if (cur.Parent != null) cur = cur.Parent;
                else if (!string.IsNullOrEmpty(cur.Data?.ParentId) && hb.AllNodes != null && hb.AllNodes.TryGetValue(cur.Data.ParentId, out var pNode))
                    cur = pNode;
                else break;
            }
            return false;
        }

        private void UpdateFilteredCategoriesFromOffers(List<EFT.UI.Ragfair.Offer> offers, string extraTplId)
        {
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            if (hb == null)
            {
                _filteredCategoryIds = null;
                return;
            }
            var cats = new HashSet<string>();
            void AddItemPath(string tplId, Item? it)
            {
                if (string.IsNullOrEmpty(tplId)) return;
                if (it is Ammo) { cats.Add(AmmoRootCategoryId); cats.Add(AmmoLooseCategoryId); }
                else if (it is AmmoBox) { cats.Add(AmmoRootCategoryId); cats.Add(AmmoPacksCategoryId); }

                EFT.HandBook.HandbookNode? cur = null;
                hb.StructuredItems?.TryGetValue(tplId, out cur);
                if (cur == null) hb.AllNodes?.TryGetValue(tplId, out cur);
                if (cur == null) cur = hb[tplId];
                int guard = 0;
                while (cur != null && guard++ < 24)
                {
                    if (cur.Data != null && cur.Data.Type == EFT.HandBook.ENodeType.Category && !string.IsNullOrEmpty(cur.Data.Id))
                        cats.Add(cur.Data.Id);
                    if (cur.Parent != null) cur = cur.Parent;
                    else if (!string.IsNullOrEmpty(cur.Data?.ParentId) && hb.AllNodes != null && hb.AllNodes.TryGetValue(cur.Data.ParentId, out var pNode))
                        cur = pNode;
                    else break;
                }
            }
            foreach (var o in offers)
                if (o?.Item != null) AddItemPath(o.Item.StringTemplateId, o.Item);
            if (!string.IsNullOrEmpty(extraTplId))
                AddItemPath(extraTplId, null);

            _filteredCategoryIds = cats.Count > 0 ? cats : null;
            BuildCategoryTree();
        }

        private void BuildCategoryTree()
        {
            if (_catContent == null) return;
            for (int i = _catContent.childCount - 1; i >= 0; i--)
                Destroy(_catContent.GetChild(i).gameObject);

            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            var root = hb?.RootNode;
            if (hb != null)
            {
                var topCats = new List<EFT.HandBook.HandbookNode>();
                var seenTop = new HashSet<string>();
                if (root?.Children != null)
                {
                    foreach (var c in root.Children)
                    {
                        if (c?.Data != null && c.Data.Type == EFT.HandBook.ENodeType.Category && !IsHiddenCategory(c) && seenTop.Add(c.Data.Id))
                            topCats.Add(c);
                    }
                }
                if (hb.AllNodes != null)
                {
                    foreach (var kv in hb.AllNodes)
                    {
                        var c = kv.Value;
                        if (c?.Data != null && c.Data.Type == EFT.HandBook.ENodeType.Category &&
                            string.IsNullOrEmpty(c.Data.ParentId) && (c.Parent == null || c.Parent == root) &&
                            !IsHiddenCategory(c) && seenTop.Add(c.Data.Id))
                        {
                            topCats.Add(c);
                        }
                    }
                    foreach (var topId in TopCategoryOrder)
                    {
                        if (!seenTop.Contains(topId) && hb.AllNodes.TryGetValue(topId, out var topNode) &&
                            topNode?.Data != null && !IsHiddenCategory(topNode) && seenTop.Add(topId))
                        {
                            topCats.Add(topNode);
                        }
                    }
                }
                foreach (var node in topCats
                    .OrderBy(GetTopCategoryRank)
                    .ThenBy(c => GetCategoryDisplayName(c), StringComparer.CurrentCultureIgnoreCase))
                {
                    // Skip top-level "Аптечки" duplicate since it is already nested under "Медикаменты"
                    string topId = node.Data?.Id ?? "";
                    string topDisp = GetCategoryDisplayName(node).Trim();
                    if (topId == "5b47574386f77428ca22b33a" ||
                        topDisp.Equals("Аптечки", StringComparison.OrdinalIgnoreCase) ||
                        topDisp.Equals("Meds", StringComparison.OrdinalIgnoreCase) ||
                        topDisp.Equals("Medical", StringComparison.OrdinalIgnoreCase) ||
                        topDisp.Equals("Medkits", StringComparison.OrdinalIgnoreCase) ||
                        topDisp.Equals("Ценности", StringComparison.OrdinalIgnoreCase) ||
                        topDisp.Equals("Valuables", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (_filteredCategoryIds != null && !_filteredCategoryIds.Contains(node.Data.Id))
                        continue;
                    RenderCategoryNode(node, 0, hb);
                }
            }
        }

        private const string AmmoRootCategoryId = "5b47574386f77428ca22b33b";
        private const string AmmoLooseCategoryId = "5b47574386f77428ca22b33b::ammo";
        private const string AmmoCategoryId = "5b47574386f77428ca22b33c";
        private const string AmmoPacksCategoryId = "5b47574386f77428ca22b33d";
        private static readonly Dictionary<string, List<(string Key, string Label)>> _caliberCache = new();

        private static string? TryGetItemCaliber(Item? item)
        {
            if (item is Ammo a && !string.IsNullOrEmpty(a.Caliber)) return a.Caliber;
            if (item is AmmoBox box)
            {
                if (box.Cartridges?.Items?.FirstOrDefault() is Ammo inner && !string.IsNullOrEmpty(inner.Caliber))
                    return inner.Caliber;
                var tpl = box.Cartridges?.Filters?.FirstOrDefault()?.Filter?.FirstOrDefault();
                if (tpl.HasValue)
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    if (factory?.ItemTemplates != null && factory.ItemTemplates.TryGetValue(tpl.Value, out var itTpl) && itTpl is AmmoTemplate at && !string.IsNullOrEmpty(at.Caliber))
                        return at.Caliber;
                }
            }
            return null;
        }

        private static List<(string Key, string Label)> GetCalibersForAmmoKind(bool isAmmoBoxes)
        {
            string cacheKey = isAmmoBoxes ? "__boxes__" : "__loose__";
            if (_caliberCache.TryGetValue(cacheKey, out var cached) && cached.Count > 0)
                return cached;

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (factory?.ItemTemplates != null)
            {
                foreach (var kv in factory.ItemTemplates)
                {
                    var tpl = kv.Value;
                    if (tpl == null) continue;
                    string? cal = null;
                    if (!isAmmoBoxes && tpl is AmmoTemplate at)
                    {
                        if (!at.CanSellOnRagfair && at.QuestItem) continue;
                        cal = at.Caliber;
                    }
                    else if (isAmmoBoxes && tpl is AmmoBoxTemplate abt)
                    {
                        var innerTpl = abt.StackSlots?.FirstOrDefault()?.Filters?.FirstOrDefault()?.Filter?.FirstOrDefault();
                        if (innerTpl.HasValue && factory.ItemTemplates.TryGetValue(innerTpl.Value, out var itTpl) && itTpl is AmmoTemplate iat)
                            cal = iat.Caliber;
                        if (string.IsNullOrEmpty(cal))
                        {
                            try
                            {
                                var createdBox = factory.CreateItem(MongoID.Generate(), kv.Key, null);
                                cal = TryGetItemCaliber(createdBox);
                            }
                            catch { }
                        }
                    }
                    if (string.IsNullOrEmpty(cal) || map.ContainsKey(cal)) continue;
                    string loc = cal.Localized();
                    if (string.IsNullOrEmpty(loc) || string.Equals(loc, cal, StringComparison.OrdinalIgnoreCase))
                        loc = cal.StartsWith("Caliber", StringComparison.OrdinalIgnoreCase) ? cal.Substring(7) : cal;
                    map[cal] = loc;
                }
            }

            var res = map.Select(kv => (Key: kv.Key, Label: kv.Value))
                         .OrderBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase)
                         .ToList();
            if (res.Count > 0) _caliberCache[cacheKey] = res;
            return res;
        }

        private static List<EFT.HandBook.HandbookNode> GetOrderedChildCategories(EFT.HandBook.HandbookNode node, EFT.HandBook.Handbook? hb)
        {
            var list = new List<EFT.HandBook.HandbookNode>();
            var seen = new HashSet<string>();
            if (node.Children != null)
            {
                foreach (var c in node.Children)
                {
                    if (c?.Data != null && c.Data.Type == EFT.HandBook.ENodeType.Category && !IsHiddenCategory(c) && seen.Add(c.Data.Id))
                        list.Add(c);
                }
            }
            void CollectFromDict(IDictionary<string, EFT.HandBook.HandbookNode>? dict)
            {
                if (dict == null || node.Data == null) return;
                foreach (var kv in dict)
                {
                    var c = kv.Value;
                    if (c?.Data != null && c.Data.Type == EFT.HandBook.ENodeType.Category &&
                        !IsHiddenCategory(c) &&
                        (c.Data.ParentId == node.Data.Id || c.Parent == node) && seen.Add(c.Data.Id))
                    {
                        list.Add(c);
                    }
                }
            }
            CollectFromDict(hb?.AllNodes);
            CollectFromDict(hb?.StructuredItems);
            if (node.Data?.Id == "5b47574386f77428ca22b33b" && hb?.AllNodes != null)
            {
                foreach (var subId in new[] { AmmoCategoryId, AmmoPacksCategoryId })
                {
                    if (!seen.Contains(subId) && hb.AllNodes.TryGetValue(subId, out var subNode) &&
                        subNode?.Data != null && !IsHiddenCategory(subNode) && seen.Add(subId))
                    {
                        list.Add(subNode);
                    }
                }
            }
            return list
                .OrderBy(c => GetCategoryDisplayName(c), StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private static string GetCategoryDisplayName(EFT.HandBook.HandbookNode node)
        {
            if (node?.Data == null) return "";
            string id = node.Data.Id ?? "";
            string[] keys = { id, $"{id} Name", node.Data.Name ?? "" };
            foreach (var k in keys)
            {
                if (string.IsNullOrEmpty(k)) continue;
                if (Loc.TryEftRaw(k, out var loc))
                    return loc;
            }
            return !string.IsNullOrEmpty(node.Data.Name) ? node.Data.Name : id;
        }

        private void RenderAmmoSubgroup(string title, string groupId, bool isAmmoBoxes, int indent)
        {
            string indentPad = new string(' ', indent * 2) + "└ ";
            AddCategoryButton(indentPad + "  " + title, groupId, indent);
        }

        private void RenderCategoryNode(EFT.HandBook.HandbookNode node, int indent, EFT.HandBook.Handbook? hb)
        {
            if (node?.Data == null || node.Data.Type != EFT.HandBook.ENodeType.Category) return;
            try
            {
                string capturedId = node.Data.Id;
                if (_filteredCategoryIds != null && !_filteredCategoryIds.Contains(capturedId))
                    return;
                string name = GetCategoryDisplayName(node);

                if (capturedId == AmmoRootCategoryId)
                {
                    bool isRootExpanded = _expandedCats.Contains(capturedId) || _filteredCategoryIds != null;
                    string rootArrow = isRootExpanded ? "▼ " : "▶ ";
                    AddCategoryButton(rootArrow + name, capturedId, indent, () =>
                    {
                        if (_expandedCats.Contains(capturedId)) _expandedCats.Remove(capturedId);
                        else _expandedCats.Add(capturedId);
                    });
                    if (isRootExpanded)
                    {
                        if (_filteredCategoryIds == null || _filteredCategoryIds.Contains(AmmoLooseCategoryId))
                            RenderAmmoSubgroup(Loc.Eft("APCFilter/Ammo"), AmmoLooseCategoryId, false, indent + 1);
                        if (_filteredCategoryIds == null || _filteredCategoryIds.Contains(AmmoPacksCategoryId))
                            RenderAmmoSubgroup(Loc.T("Пачки патронов", "Ammo packs"), AmmoPacksCategoryId, true, indent + 1);
                    }
                    return;
                }

                var catChildren = GetOrderedChildCategories(node, hb);
                if (_filteredCategoryIds != null)
                    catChildren = catChildren.Where(c => c?.Data?.Id != null && _filteredCategoryIds.Contains(c.Data.Id)).ToList();
                bool hasChildren = catChildren.Count > 0;
                bool isExpanded = _expandedCats.Contains(capturedId) || (_filteredCategoryIds != null && hasChildren);

                string indentPad = indent > 0 ? new string(' ', indent * 2) + "└ " : "";
                string arrow = hasChildren ? (isExpanded ? "▼ " : "▶ ") : "  ";

                AddCategoryButton(indentPad + arrow + name, capturedId, indent, () =>
                {
                    if (hasChildren)
                    {
                        if (_expandedCats.Contains(capturedId)) _expandedCats.Remove(capturedId);
                        else _expandedCats.Add(capturedId);
                    }
                });

                if (isExpanded)
                {
                    foreach (var child in catChildren)
                    {
                        RenderCategoryNode(child, indent + 1, hb);
                    }
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] RenderCategoryNode({node.Data.Id}) error: {ex.Message}");
            }
        }

        private void AddCategoryButton(string label, string catId, int indent, Action? extra = null)
        {
            bool selected = _selectedCategoryId == catId && !string.IsNullOrEmpty(catId);
            float maxSz = indent == 0 ? 14f : 13f;
            var btn = FastMenuWidgets.CreateButton(_catContent, _font, label, maxSz,
                selected ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                selected ? FastMenuWidgets.TextGold : (indent == 0 ? FastMenuWidgets.TextBeige : FastMenuWidgets.TextDim), () =>
                {
                    _selectedCategoryId = catId;
                    _showingMyOffers = false;
                    _currentPage = 0;
                    extra?.Invoke();
                    BuildCategoryTree();
                    SearchOffers(_activeLinkedId, _activeNeededId, _activeSearchItemId);
                });
            var btnTxt = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (btnTxt != null)
            {
                btnTxt.enableAutoSizing = true;
                btnTxt.fontSizeMin = 12f;
                btnTxt.fontSizeMax = maxSz;
                btnTxt.enableWordWrapping = false;
                btnTxt.overflowMode = TextOverflowModes.Ellipsis;
                btnTxt.margin = new Vector4(6f, 0f, 6f, 0f);
            }
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 27f;
            le.minHeight = 27f;
        }

        private bool GetOfferLockReason(EFT.UI.Ragfair.Offer offer, out string reason)
        {
            reason = "";
            if (offer == null) return false;

            bool isTraderOffer = offer.MemberType == EMemberCategory.Trader ||
                                 (offer.User != null && offer.User.MemberType == EMemberCategory.Trader);

            if (!isTraderOffer && _session?.RagFair != null && !_session.RagFair.Available)
            {
                int minLvl = 15;
                try
                {
                    var prop = HarmonyLib.AccessTools.Property(_session.RagFair.GetType(), "MinUserLevel")
                            ?? HarmonyLib.AccessTools.Property(_session.RagFair.GetType(), "RagfairMinUserLevel");
                    if (prop != null && prop.GetValue(_session.RagFair) is int ml && ml > 0) minLvl = ml;
                }
                catch { }
                reason = Loc.T($"Нужен {minLvl} ур. ЧВК (Барахолка)", $"Requires PMC level {minLvl} (Flea Market)");
                return true;
            }

            if (isTraderOffer && !string.IsNullOrEmpty(offer.User?.Id))
            {
                var tr = (_session?.Traders ?? CustomDragState.TradingSession?.Traders)?.FirstOrDefault(t => t != null && t.Id == offer.User.Id);
                string trName = tr != null ? Loc.TraderName(tr) : Loc.Eft("Merchant");
                if (tr != null)
                {
                    if (tr.Info != null && !tr.Info.Unlocked)
                    {
                        reason = Loc.T($"Требуется открыть: {trName}", $"Unlock trader: {trName}");
                        return true;
                    }
                    if (offer.LoyaltyLevel > tr.LoyaltyLevel)
                    {
                        reason = Loc.T($"{trName}: ур. лояльности {offer.LoyaltyLevel}", $"{trName}: Loyalty LL{offer.LoyaltyLevel}");
                        return true;
                    }
                }
                else if (_session?.Profile?.TradersInfo != null &&
                         _session.Profile.TradersInfo.TryGetValue(offer.User.Id, out var tInfo) && tInfo != null)
                {
                    if (!tInfo.Unlocked)
                    {
                        reason = Loc.T($"Требуется открыть: {trName}", $"Unlock trader: {trName}");
                        return true;
                    }
                    if (offer.LoyaltyLevel > tInfo.LoyaltyLevel)
                    {
                        reason = Loc.T($"{trName}: ур. лояльности {offer.LoyaltyLevel}", $"{trName}: Loyalty LL{offer.LoyaltyLevel}");
                        return true;
                    }
                }
            }

            if (offer.LimitsReached)
            {
                reason = Loc.T("Достигнут лимит покупки", "Purchase limit reached");
                return true;
            }

            if (offer.Locked || offer.NotAvailable)
            {
                var qc = CustomDragState.QuestController;
                string itemTpl = offer.Item?.StringTemplateId ?? "";
                if (qc?.Quests != null && !string.IsNullOrEmpty(itemTpl))
                {
                    foreach (var q in qc.Quests)
                    {
                        if (q?.Rewards == null) continue;
                        if (!q.Rewards.TryGetValue(EQuestStatus.Success, out var rewards) || rewards == null) continue;
                        foreach (var r in rewards)
                        {
                            if (r == null || r.type != ERewardType.AssortmentUnlock) continue;
                            bool matchTpl = r.items != null && r.items.Any(fi => fi != null && string.Equals(fi._tpl.ToString(), itemTpl, StringComparison.OrdinalIgnoreCase));
                            if (matchTpl)
                            {
                                reason = Loc.T($"Квест: {Loc.QuestName(q)}", $"Quest: {Loc.QuestName(q)}");
                                return true;
                            }
                        }
                    }
                }
                reason = offer.LoyaltyLevel > 1
                    ? Loc.T($"Заблокировано (лояльность {offer.LoyaltyLevel} / квест)", $"Locked (LL{offer.LoyaltyLevel} / quest)")
                    : Loc.T("Заблокировано (требуется квест)", "Locked (quest required)");
                return true;
            }

            return false;
        }

        private void RenderOfferGrid(List<EFT.UI.Ragfair.Offer> offers)
        {
            for (int i = _offersContent.childCount - 1; i >= 0; i--)
                Destroy(_offersContent.GetChild(i).gameObject);
            FastMenuWidgets.ComputeFullWidthGridMetrics(_offersContent, CustomDragState.CurrentStashCellSize, 8, out int cols, out float cell, out float viewW);
            var packed = FastMenuWidgets.PackItemsTight(offers, o => o.Item, cols, out int totalRows);
            _offersContent.sizeDelta = new Vector2(viewW, Math.Max(8, totalRows) * cell);

            var stashCounts = BuildStashTemplateCounts();
            foreach (var p in packed)
            {
                var captured = p.Entry;
                bool isLocked = GetOfferLockReason(captured, out string lockReason);
                bool isBarterOffer = IsBarterOffer(captured);
                bool canAffordBarter = !isBarterOffer || CanAffordOffer(captured, stashCounts);
                string barterLabel = p.W >= 2
                    ? $"\u21c4 {Loc.Eft("Barter").ToUpperInvariant()}"
                    : "\u21c4";
                string cardLbl = isLocked
                    ? $"<color=#C8C8CC>{lockReason}</color>"
                    : (isBarterOffer ? barterLabel : FormatOfferPrice(captured));
                Color? cardBottomCol = (!isLocked && isBarterOffer && !canAffordBarter)
                    ? new Color(0.95f, 0.28f, 0.28f, 1f)
                    : (Color?)null;
                Color cardBorder = isLocked
                    ? new Color(0.45f, 0.45f, 0.48f, 0.85f)
                    : (isBarterOffer ? new Color(0.32f, 0.76f, 0.92f, 0.95f) : FastMenuWidgets.BorderOlive);
                var tile = FastMenuWidgets.SpawnStashStyleTile(
                    _offersContent, captured.Item, p.X, p.Y, p.W, p.H, cell, _font,
                    cardLbl, cardBorder, () =>
                    {
                        if (isLocked)
                        {
                            FastMenuUI.ShowBottomRightToast(lockReason);
                            return;
                        }
                        ShowBuyConfirm(captured);
                    }, cardBottomCol);
                if (isLocked)
                {
                    var icTr = tile.transform.Find("Icon");
                    if (icTr != null && icTr.TryGetComponent<Image>(out var icImg))
                        icImg.color = new Color(0.40f, 0.40f, 0.40f, 0.85f);
                }
                int availCnt = GetMaxOfferBuyCount(captured);
                string stockStr = captured.UnlimitedCount ? "∞" : availCnt.ToString();
                var stockTmp = FastMenuWidgets.CreateText(tile.transform, _font, stockStr, 12f,
                    new Vector2(0.05f, 0.52f), new Vector2(0.95f, 0.72f),
                    TextAlignmentOptions.TopRight, FastMenuWidgets.TextBeige);
                stockTmp.raycastTarget = false;
                var hover = tile.AddComponent<RagfairOfferHover>();
                hover.Item = captured.Item;
                hover.Offer = captured;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
                if (isLocked)
                {
                    hover.DisableContextMenu = true;
                    hover.DisableExamine = true;
                    hover.GetExtraLine = () => $"<color=#FF6050>{lockReason}</color>";
                }

                var cg = tile.AddComponent<CanvasGroup>();
                cg.interactable = true;
                cg.blocksRaycasts = true;
                if (isLocked)
                    cg.alpha = 0.26f;
                else
                {
                    var rDrag = tile.AddComponent<RagfairOfferDraggable>();
                    rDrag.Offer = captured;
                    rDrag.CanvasRoot = transform.root;
                }
            }
        }

        private void UpdateCollectAllButtonState()
        {
            if (_collectAllBtn == null) return;
            bool hasItems = _lastReturnedItems.Count > 0;
            _collectAllBtn.gameObject.SetActive(hasItems);
            _collectAllBtn.interactable = hasItems;
            if (_collectAllBtnTxt != null)
                _collectAllBtnTxt.text = hasItems ? $"{Loc.T("СОБРАТЬ ВСЁ", "COLLECT ALL")} ({_lastReturnedItems.Count})" : Loc.T("СОБРАТЬ ВСЁ", "COLLECT ALL");
        }

        private async System.Threading.Tasks.Task RefreshReturnedItemsBadgeAsync()
        {
            if (_session == null) return;
            var social = HarmonyLib.AccessTools.Property(_session.GetType(), "SocialNetwork")?.GetValue(_session) as SocialNetwork;
            if (social == null) return;
            var items = await CustomMessagesView.GetRagfairUnclaimedItemsAsync(social);
            if (this == null) return;
            _lastReturnedItems.Clear();
            _lastReturnedItems.AddRange(items);
            UpdateCollectAllButtonState();
        }

        public async void SearchOffers(string linkedId = "", string neededId = "", string handbookId = "")
        {
            if (_session == null || _offersContent == null) return;
            _lastLinkedId = linkedId;
            _lastNeededId = neededId;
            _lastHandbookId = handbookId;
            int seq = ++_searchSeq;
            UpdateMyOffersButton();
            _ = RefreshReturnedItemsBadgeAsync();
            _statusText.text = Loc.T("Поиск...", "Searching...");
            for (int i = _offersContent.childCount - 1; i >= 0; i--)
                Destroy(_offersContent.GetChild(i).gameObject);

            try
            {
                string rawSearchInput = _searchInput.text?.Trim() ?? "";
                bool isSpecialModeQuery = (!string.IsNullOrEmpty(linkedId) || !string.IsNullOrEmpty(neededId) || !string.IsNullOrEmpty(_activeSearchItemId))
                    && string.Equals(rawSearchInput, _activeSearchDisplayText, StringComparison.Ordinal);
                string q = isSpecialModeQuery ? "" : rawSearchInput;
                bool nameOnlySearch = !string.IsNullOrEmpty(q) && q.Length > 2 &&
                    string.IsNullOrEmpty(linkedId) && string.IsNullOrEmpty(neededId) && string.IsNullOrEmpty(handbookId);
                string rawHb = nameOnlySearch ? "" : (!string.IsNullOrEmpty(handbookId) ? handbookId : _selectedCategoryId);
                string caliberFilter = "";
                bool looseAmmoOnly = false;
                bool ammoBoxesOnly = false;
                string hb = rawHb;
                int calIdx = rawHb.IndexOf("::cal::", StringComparison.Ordinal);
                if (calIdx >= 0)
                {
                    hb = rawHb.Substring(0, calIdx);
                    caliberFilter = rawHb.Substring(calIdx + 7);
                }
                if (hb.EndsWith("::ammo", StringComparison.Ordinal))
                {
                    hb = AmmoCategoryId;
                    looseAmmoOnly = true;
                }
                else if (hb == AmmoPacksCategoryId)
                {
                    ammoBoxesOnly = true;
                }
                int effectiveArmorFilter = nameOnlySearch ? 0 : _armorClassFilter;
                if (string.IsNullOrEmpty(q) && string.IsNullOrEmpty(hb) && string.IsNullOrEmpty(linkedId) && string.IsNullOrEmpty(neededId))
                {
                    _statusText.text = Loc.T("Выберите раздел или введите поиск", "Select a category or enter a search");
                    return;
                }

                bool ragfairUnlocked = _session.RagFair != null &&
                    _session.Profile?.Info != null &&
                    _session.Profile.Info.Level >= EFT.UI.Ragfair.RagFair.Settings.minUserLevel;
                int ownerType = ragfairUnlocked ? 0 : 1;

                const int ServerPageCap = 100;
                bool hasClientFilter = effectiveArmorFilter > 0 || _fullConditionOnly || _hideLockedOffers ||
                    looseAmmoOnly || ammoBoxesOnly || !string.IsNullOrEmpty(caliberFilter) || !string.IsNullOrEmpty(q);
                bool isRelSearch = !string.IsNullOrEmpty(linkedId) || !string.IsNullOrEmpty(neededId);

                bool MatchesOfferFilters(EFT.UI.Ragfair.Offer? offer)
                {
                    if (offer?.Item == null) return false;
                    if (!offer.UnlimitedCount && offer.CurrentItemCount <= 0) return false;
                    if (looseAmmoOnly && offer.Item is not Ammo) return false;
                    if (ammoBoxesOnly && offer.Item is not AmmoBox) return false;
                    if (!string.IsNullOrEmpty(caliberFilter) &&
                        !string.Equals(TryGetItemCaliber(offer.Item), caliberFilter, StringComparison.OrdinalIgnoreCase))
                        return false;
                    var itemName = Loc.ItemName(offer.Item) ?? offer.Id;
                    var itemShort = Loc.ItemShortName(offer.Item) ?? "";
                    bool nameMatches = string.IsNullOrEmpty(q) ||
                        itemName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        itemShort.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!nameMatches) return false;
                    if (effectiveArmorFilter > 0 && FastMenuWidgets.GetEffectiveArmorOrAmmoClass(offer.Item) != effectiveArmorFilter)
                        return false;
                    if (_fullConditionOnly && !IsOfferFullCondition(offer)) return false;
                    if (_hideLockedOffers && GetOfferLockReason(offer, out _)) return false;
                    return true;
                }

                var offerList = new List<EFT.UI.Ragfair.Offer>();
                int totalServerOffers = 0;
                int sliceOffset = 0;
                bool serverHadMore = false;

                async System.Threading.Tasks.Task<bool> FetchPagedAsync(
                    Func<int, System.Threading.Tasks.Task<Comfort.Common.Result<EFT.UI.Ragfair.OffersList>>> queryPage,
                    bool reportFirstError = false)
                {
                    int needTotal = (_currentPage + 1) * _pageSize + 1;
                    bool scanFromZero = hasClientFilter || isRelSearch;
                    int firstSp = scanFromZero ? 0 : (_currentPage * _pageSize) / ServerPageCap;
                    int maxSp = scanFromZero ? 25 : Math.Max(firstSp + 1, (needTotal - 1) / ServerPageCap + 1);
                    sliceOffset = scanFromZero ? (_currentPage * _pageSize) : ((_currentPage * _pageSize) - firstSp * ServerPageCap);

                    int filteredCount = 0;
                    for (int sp = firstSp; sp < maxSp; sp++)
                    {
                        var res = await queryPage(sp);
                        if (seq != _searchSeq) return false;
                        if (res.Failed)
                        {
                            if (sp == firstSp && reportFirstError)
                            {
                                _statusText.text = Loc.T($"Ошибка барахолки: {res.Error}", $"Flea Market error: {res.Error}");
                                Debug.LogWarning($"[FastMenu] Ragfair GetOffers failed (hb={hb}): {res.Error}");
                                return false;
                            }
                            break;
                        }
                        if (res.Value != null)
                            totalServerOffers = Math.Max(totalServerOffers, res.Value.offersCount);
                        var pageOffers = res.Value?.offers;
                        if (pageOffers == null || pageOffers.Length == 0) break;

                        foreach (var po in pageOffers)
                        {
                            if (po == null) continue;
                            offerList.Add(po);
                            if (MatchesOfferFilters(po))
                                filteredCount++;
                        }

                        if (pageOffers.Length < ServerPageCap)
                        {
                            serverHadMore = false;
                            break;
                        }
                        serverHadMore = true;
                        if (scanFromZero && filteredCount >= needTotal)
                            break;
                    }
                    return true;
                }

                if (!string.IsNullOrEmpty(q) && string.IsNullOrEmpty(hb) && string.IsNullOrEmpty(linkedId) && string.IsNullOrEmpty(neededId))
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    var qTpls = new Dictionary<string, int>();
                    if (factory?.ItemTemplates != null)
                    {
                        foreach (var kv in factory.ItemTemplates)
                        {
                            var tpl = kv.Value;
                            if (tpl == null || tpl.QuestItem) continue;
                            string lName = $"{kv.Key} Name".Localized();
                            string sName = $"{kv.Key} ShortName".Localized();
                            if ((lName != null && lName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (sName != null && sName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                qTpls[kv.Key] = 1;
                            }
                        }
                    }
                    if (qTpls.Count > 0)
                    {
                        if (!await FetchPagedAsync(sp => _session.GetOffers(sp, ServerPageCap, 5, false, 0, 0, 0, 0, 0, _fullConditionOnly ? 100 : 0, 100, false, false, ownerType, false,
                            "", "", "", qTpls, qTpls.Count, false)))
                            return;
                    }
                }

                if (offerList.Count == 0 && !string.IsNullOrEmpty(caliberFilter))
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    if (factory?.ItemTemplates != null)
                    {
                        var calTpls = new Dictionary<string, int>();
                        foreach (var kv in factory.ItemTemplates)
                        {
                            if (kv.Value == null) continue;
                            if (!ammoBoxesOnly && kv.Value is AmmoTemplate at &&
                                string.Equals(at.Caliber, caliberFilter, StringComparison.OrdinalIgnoreCase))
                            {
                                calTpls[kv.Key] = 1;
                            }
                            else if (ammoBoxesOnly && (kv.Value is AmmoBoxTemplate || (kv.Value.Name != null &&
                                     kv.Value.Name.IndexOf("ammo_box", StringComparison.OrdinalIgnoreCase) >= 0)))
                            {
                                try
                                {
                                    var createdBox = factory.CreateItem(MongoID.Generate(), kv.Key, null);
                                    if (string.Equals(TryGetItemCaliber(createdBox), caliberFilter, StringComparison.OrdinalIgnoreCase))
                                        calTpls[kv.Key] = 1;
                                }
                                catch { }
                            }
                        }

                        if (calTpls.Count > 0)
                        {
                            if (!await FetchPagedAsync(sp => _session.GetOffers(sp, ServerPageCap, 5, false, 0, 0, 0, 0, 0, _fullConditionOnly ? 100 : 0, 100, false, false, ownerType, false,
                                "", "", "", calTpls, calTpls.Count, false)))
                                return;
                            if (offerList.Count == 0 && _currentPage == 0)
                            {
                                foreach (var tplKey in calTpls.Keys)
                                {
                                    var tRes = await _session.GetOffers(0, 50, 5, false, 0, 0, 0, 0, 0, _fullConditionOnly ? 100 : 0, 100, false, false, ownerType, false,
                                        tplKey, "", "", new Dictionary<string, int>(), 0, false);
                                    if (tRes.Succeed && tRes.Value?.offers != null)
                                        offerList.AddRange(tRes.Value.offers);
                                }
                            }
                        }
                    }
                }

                if (offerList.Count == 0 && string.IsNullOrEmpty(caliberFilter) &&
                    (hb == AmmoRootCategoryId || hb == AmmoCategoryId || hb == AmmoPacksCategoryId))
                {
                    if (!await FetchPagedAsync(sp => _session.GetOffers(sp, ServerPageCap, 5, false, 0, 0, 0, 0, 0, _fullConditionOnly ? 100 : 0, 100, false, false, ownerType, false,
                        hb, "", "", new Dictionary<string, int>(), 0, false)))
                        return;
                    if (looseAmmoOnly)
                        offerList.RemoveAll(o => o?.Item is not Ammo);
                    else if (ammoBoxesOnly)
                        offerList.RemoveAll(o => o?.Item is not AmmoBox);
                }
                if (offerList.Count == 0 && string.IsNullOrEmpty(caliberFilter) &&
                    (hb == AmmoRootCategoryId || hb == AmmoCategoryId || hb == AmmoPacksCategoryId))
                {
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    if (factory?.ItemTemplates != null)
                    {
                        bool wantLoose = hb == AmmoRootCategoryId || hb == AmmoCategoryId;
                        bool wantBoxes = !looseAmmoOnly && (hb == AmmoRootCategoryId || hb == AmmoPacksCategoryId);
                        var ammoTpls = new Dictionary<string, int>();
                        foreach (var kv in factory.ItemTemplates)
                        {
                            var tpl = kv.Value;
                            if (tpl == null || tpl.QuestItem) continue;
                            if (wantLoose && tpl is AmmoTemplate) ammoTpls[kv.Key] = 1;
                            else if (wantBoxes && (tpl is AmmoBoxTemplate || (tpl.Name != null && tpl.Name.IndexOf("ammo_box", StringComparison.OrdinalIgnoreCase) >= 0)))
                                ammoTpls[kv.Key] = 1;
                        }
                        if (ammoTpls.Count > 0)
                        {
                            if (!await FetchPagedAsync(sp => _session.GetOffers(sp, ServerPageCap, 5, false, 0, 0, 0, 0, 0, _fullConditionOnly ? 100 : 0, 100, false, false, ownerType, false,
                                "", "", "", ammoTpls, ammoTpls.Count, false)))
                                return;
                        }
                    }
                }

                if (offerList.Count == 0 && string.IsNullOrEmpty(caliberFilter))
                {
                    if (!await FetchPagedAsync(sp =>
                    {
                        string serverHb = isRelSearch ? "" : hb;
                        return _session.GetOffers(sp, ServerPageCap, 5, false, 0, 0, 0, 0, 0, _fullConditionOnly ? 100 : 0, 100, false, false, ownerType, false,
                            serverHb, linkedId, neededId, new Dictionary<string, int>(), 0, false);
                    }, reportFirstError: true))
                        return;

                    // Also include matching AmmoBox offers when doing a linked search for a weapon, magazine, or ammo
                    if (!string.IsNullOrEmpty(linkedId) && _currentPage == 0)
                    {
                        var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                        if (factory?.ItemTemplates != null)
                        {
                            var matchCalibers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            string NormCal(string? c) => string.IsNullOrEmpty(c) ? "" : (c.StartsWith("Caliber", StringComparison.OrdinalIgnoreCase) ? c.Substring(7) : c);
                            try
                            {
                                var linkedItem = factory.GetPresetItem(linkedId) ?? factory.CreateItem(MongoID.Generate(), linkedId, null);
                                if (linkedItem is Weapon lw && !string.IsNullOrEmpty(lw.AmmoCaliber))
                                    matchCalibers.Add(NormCal(lw.AmmoCaliber));
                                else if (linkedItem is Ammo la && !string.IsNullOrEmpty(la.Caliber))
                                    matchCalibers.Add(NormCal(la.Caliber));
                                else if (linkedItem is Magazine lmag)
                                {
                                    var f = lmag.Cartridges?.Filters?.FirstOrDefault()?.Filter;
                                    if (f != null)
                                    {
                                        foreach (var atpl in f)
                                        {
                                            if (factory.ItemTemplates.TryGetValue(atpl, out var itTpl) && itTpl is AmmoTemplate at && !string.IsNullOrEmpty(at.Caliber))
                                                matchCalibers.Add(NormCal(at.Caliber));
                                        }
                                    }
                                }
                            }
                            catch { }

                            if (matchCalibers.Count > 0)
                            {
                                var boxTpls = new Dictionary<string, int>();
                                foreach (var kv in factory.ItemTemplates)
                                {
                                    if (kv.Value == null || kv.Value.QuestItem || kv.Key == "543be5cb4bdc2deb348b4568") continue;
                                    if (kv.Value is AmmoBoxTemplate || (kv.Value.Name != null &&
                                        kv.Value.Name.IndexOf("ammo_box", StringComparison.OrdinalIgnoreCase) >= 0))
                                    {
                                        try
                                        {
                                            var createdBox = factory.CreateItem(MongoID.Generate(), kv.Key, null);
                                            var bCal = NormCal(TryGetItemCaliber(createdBox));
                                            if (!string.IsNullOrEmpty(bCal) && matchCalibers.Contains(bCal))
                                                boxTpls[kv.Key] = 1;
                                        }
                                        catch { }
                                    }
                                }
                                if (boxTpls.Count > 0)
                                {
                                    var boxRes = await _session.GetOffers(0, 100, 5, false, 0, 0, 0, 0, 0, _fullConditionOnly ? 100 : 0, 100, false, false, ownerType, false,
                                        "", "", "", boxTpls, boxTpls.Count, false);
                                    FastMenuPlugin.Log.LogInfo($"[FastMenu] Linked AmmoBox search: linkedId={linkedId} calibers=[{string.Join(",", matchCalibers)}] boxTpls={boxTpls.Count} succeed={boxRes.Succeed} offers={boxRes.Value?.offers?.Length ?? 0}");
                                    if (boxRes.Succeed && boxRes.Value?.offers != null && boxRes.Value.offers.Length > 0)
                                    {
                                        var seenIds = new HashSet<string>(offerList.Where(o => o != null).Select(o => o.Id));
                                        foreach (var bo in boxRes.Value.offers)
                                        {
                                            if (bo != null && seenIds.Add(bo.Id))
                                                offerList.Add(bo);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                // Fallback when Handbook category node has child categories/items not directly returned by GetOffers(hb)
                if (offerList.Count == 0 && !string.IsNullOrEmpty(hb) && string.IsNullOrEmpty(caliberFilter) &&
                    string.IsNullOrEmpty(linkedId) && string.IsNullOrEmpty(neededId))
                {
                    var hbInst = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
                    if (hbInst != null)
                    {
                        var catIds = new HashSet<string> { hb };
                        var queue = new Queue<string>();
                        queue.Enqueue(hb);
                        while (queue.Count > 0)
                        {
                            string curId = queue.Dequeue();
                            if (hbInst.AllNodes != null && hbInst.AllNodes.TryGetValue(curId, out var curNode) && curNode != null)
                            {
                                foreach (var ch in GetOrderedChildCategories(curNode, hbInst))
                                {
                                    if (ch?.Data?.Id != null && catIds.Add(ch.Data.Id))
                                        queue.Enqueue(ch.Data.Id);
                                }
                            }
                        }

                        var catTpls = new Dictionary<string, int>();
                        void CollectItemTpls(IDictionary<string, EFT.HandBook.HandbookNode>? dict)
                        {
                            if (dict == null) return;
                            foreach (var kv in dict)
                            {
                                var n = kv.Value;
                                if (n?.Data == null) continue;
                                if (n.Data.Type == EFT.HandBook.ENodeType.Item)
                                {
                                    string? pId = n.Data.ParentId ?? n.Parent?.Data?.Id;
                                    if (!string.IsNullOrEmpty(pId) && catIds.Contains(pId!))
                                    {
                                        string tplId = n.Data.Item?.StringTemplateId ?? n.Data.Id;
                                        if (!string.IsNullOrEmpty(tplId)) catTpls[tplId] = 1;
                                    }
                                }
                            }
                        }
                        CollectItemTpls(hbInst.AllNodes);
                        CollectItemTpls(hbInst.StructuredItems);

                        if (catTpls.Count > 0)
                        {
                            if (!await FetchPagedAsync(sp => _session.GetOffers(sp, ServerPageCap, 5, false, 0, 0, 0, 0, 0, _fullConditionOnly ? 100 : 0, 100, false, false, ownerType, false,
                                "", "", "", catTpls, catTpls.Count, false)))
                                return;
                        }
                    }
                }
                if (seq != _searchSeq) return;

                _showingMyOffers = false;

                if (offerList.Count == 0)
                {
                    if (_armorRowGo != null) _armorRowGo.SetActive(false);
                    _hasNextPage = false;
                    if (_currentPage > 0)
                    {
                        _currentPage--;
                        _statusText.text = Loc.T("Конец списка предложений", "End of offer list");
                    }
                    else
                    {
                        _lastMatchedOffers.Clear();
                        RenderOfferGrid(_lastMatchedOffers);
                        _statusText.text = Loc.T("Нет предложений", "No offers");
                    }
                    if (_prevBtn != null) _prevBtn.gameObject.SetActive(_currentPage > 0);
                    if (_nextBtn != null) _nextBtn.gameObject.SetActive(false);
                    return;
                }

                bool anyArmorOrAmmo = offerList.Any(o => o?.Item != null && FastMenuWidgets.GetEffectiveArmorOrAmmoClass(o.Item) > 0);
                if (_armorRowGo != null)
                    _armorRowGo.SetActive(anyArmorOrAmmo);
                if (!anyArmorOrAmmo)
                {
                    effectiveArmorFilter = 0;
                    if (_armorClassFilter != 0)
                    {
                        _armorClassFilter = 0;
                        foreach (var kv in _armorFilterImgs)
                            kv.Value.color = FastMenuWidgets.BtnNormal;
                    }
                }

                _hasNextPage = totalServerOffers > (_currentPage + 1) * _pageSize || offerList.Count >= _pageSize;

                var matched = new List<EFT.UI.Ragfair.Offer>();
                foreach (var offer in offerList)
                {
                    if (offer?.Item == null) continue;
                    if (!offer.UnlimitedCount && offer.CurrentItemCount <= 0) continue;
                    if (looseAmmoOnly && offer.Item is not Ammo)
                        continue;
                    if (ammoBoxesOnly && offer.Item is not AmmoBox)
                        continue;
                    if (!string.IsNullOrEmpty(caliberFilter) &&
                        !string.Equals(TryGetItemCaliber(offer.Item), caliberFilter, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var itemName = Loc.ItemName(offer.Item) ?? offer.Id;
                    var itemShort = Loc.ItemShortName(offer.Item) ?? "";
                    bool nameMatches = string.IsNullOrEmpty(q) ||
                        itemName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        itemShort.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!nameMatches && string.IsNullOrEmpty(hb)) continue;
                    if (!nameMatches && !string.IsNullOrEmpty(hb)) continue;
                    if (effectiveArmorFilter > 0 && FastMenuWidgets.GetEffectiveArmorOrAmmoClass(offer.Item) != effectiveArmorFilter) continue;
                    matched.Add(offer);
                }
                if (!string.IsNullOrEmpty(linkedId) || !string.IsNullOrEmpty(neededId) || !string.IsNullOrEmpty(_activeSearchItemId) || nameOnlySearch)
                {
                    if (string.IsNullOrEmpty(_selectedCategoryId) || _selectedCategoryId == _activeSearchItemId)
                    {
                        UpdateFilteredCategoriesFromOffers(matched, _activeSearchItemId);
                    }
                }
                else if (_filteredCategoryIds != null && string.IsNullOrEmpty(rawSearchInput))
                {
                    _filteredCategoryIds = null;
                    BuildCategoryTree();
                }

                if (!string.IsNullOrEmpty(hb) && (!string.IsNullOrEmpty(linkedId) || !string.IsNullOrEmpty(neededId)))
                {
                    // When filtering inside linked/needed results by a clicked left-side category, keep offers belonging to that category branch
                    var hbFilterInst = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
                    matched = matched.Where(o => ItemBelongsToCategory(o.Item, hb, hbFilterInst)).ToList();
                }

                if (_fullConditionOnly)
                    matched = matched.Where(IsOfferFullCondition).ToList();
                if (_hideLockedOffers)
                    matched = matched.Where(o => o != null && !GetOfferLockReason(o, out _)).ToList();

                int safeOffset = Math.Max(0, sliceOffset);
                _hasNextPage = matched.Count > safeOffset + _pageSize ||
                    (serverHadMore && !hasClientFilter && totalServerOffers > (_currentPage + 1) * _pageSize);
                if (safeOffset > 0 || matched.Count > _pageSize)
                    matched = matched.Skip(safeOffset).Take(_pageSize).ToList();

                _lastMatchedOffers = matched;
                ApplyArmorFilterAndRender();
            }
            catch (Exception ex)
            {
                _statusText.text = Loc.T($"Ошибка: {ex.Message}", $"Error: {ex.Message}");
            }
        }

        private static void GetOfferUnitPriceAndSymbol(EFT.UI.Ragfair.Offer? offer, out long unitAmt, out string sym)
        {
            unitAmt = offer?.RequirementsCost ?? 0;
            sym = "₽";
            if (offer?.Requirements == null || offer.Requirements.Length == 0) return;
            var req = offer.Requirements[0];
            if (req != null && IsMoneyTemplate(req.TemplateId))
            {
                sym = req.TemplateId switch
                {
                    "5696686a4bdc2da3298b456a" => "$",
                    "569668774bdc2da2298b4568" => "€",
                    _ => "₽"
                };
                if (req.IntCount > 0) unitAmt = req.IntCount;
            }
        }

        internal static string FormatOfferPrice(EFT.UI.Ragfair.Offer? offer)
        {
            GetOfferUnitPriceAndSymbol(offer, out long unitAmt, out string sym);
            return $"{unitAmt:N0} {sym}";
        }

        private static bool IsMoneyTemplate(string? tplId) =>
            tplId == "5449016a4bdc2d6f028b456f"
            || tplId == "5696686a4bdc2da3298b456a"
            || tplId == "569668774bdc2da2298b4568";

        private static Dictionary<string, int> BuildStashTemplateCounts()
        {
            var stashCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var stash = CustomDragState.InvController?.Inventory?.Stash;
            if (stash == null) return stashCounts;
            foreach (var st in stash.GetAllItems())
            {
                if (st == null || st == stash || st.Parent?.Container == null) continue;
                if (CustomDragState.IsItemLockedOrInLockedContainer(st)) continue;
                string tpl = st.StringTemplateId;
                if (string.IsNullOrEmpty(tpl)) continue;
                stashCounts[tpl] = (stashCounts.TryGetValue(tpl, out var cur) ? cur : 0) + Math.Max(1, st.StackObjectsCount);
            }
            return stashCounts;
        }

        private static bool CanAffordOffer(EFT.UI.Ragfair.Offer? offer, Dictionary<string, int> stashCounts)
        {
            if (offer?.Requirements == null || offer.Requirements.Length == 0) return true;
            foreach (var req in offer.Requirements)
            {
                if (req == null || string.IsNullOrEmpty(req.TemplateId)) continue;
                int needCnt = Math.Max(1, req.IntCount);
                int haveCnt = stashCounts.TryGetValue(req.TemplateId, out var h) ? h : 0;
                if (haveCnt < needCnt) return false;
            }
            return true;
        }

        internal static bool IsBarterOffer(EFT.UI.Ragfair.Offer? offer)
        {
            if (offer == null) return false;
            if (!offer.OnlyMoney) return true;
            if (offer.Requirements != null && offer.Requirements.Length > 0)
            {
                foreach (var req in offer.Requirements)
                {
                    if (req != null && !string.IsNullOrEmpty(req.TemplateId) && !IsMoneyTemplate(req.TemplateId))
                        return true;
                }
            }
            return false;
        }

        private static int GetMaxOfferBuyCount(EFT.UI.Ragfair.Offer offer)
        {
            int maxAvail = Math.Max(1, offer.CurrentItemCount);
            if (offer.BuyRestrictionMax > 0)
                maxAvail = Math.Min(maxAvail, Math.Max(0, offer.BuyRestrictionMax - offer.BuyRestrictionCurrent));
            return Math.Max(1, maxAvail);
        }

        private void ShowBuyConfirm(EFT.UI.Ragfair.Offer offer)
        {
            if (IsBarterOffer(offer) && offer.Requirements != null && offer.Requirements.Length > 0 && CustomDragState.InvController != null)
            {
                var reqs = offer.Requirements
                    .Where(r => r != null && !string.IsNullOrEmpty(r.TemplateId) && r.IntCount > 0)
                    .Select(r => (r.TemplateId, r.IntCount))
                    .ToList();
                if (reqs.Count > 0)
                {
                    CustomMissingBuyWindow.Open(
                        Loc.T($"ОБМЕН: {Loc.ItemShortName(offer.Item)}", $"BARTER: {Loc.ItemShortName(offer.Item)}"),
                        reqs,
                        CustomDragState.InvController,
                        transform.root,
                        _font,
                        _ =>
                        {
                            PurchaseOffer(offer, -1, -1, ItemRotation.Horizontal, 1, confirmedBarter: true);
                            return System.Threading.Tasks.Task.CompletedTask;
                        });
                    return;
                }
            }

            int maxAvail = GetMaxOfferBuyCount(offer);
            if (offer.Item != null)
            {
                GetOfferUnitPriceAndSymbol(offer, out long unitPrice, out string curSym);
                CustomTradersView.OpenQuantityPopup(transform.root, _font, offer.Item, Math.Max(1, maxAvail),
                    unitPrice, curSym, qty => PurchaseOffer(offer, -1, -1, ItemRotation.Horizontal, qty));
            }
        }

        private async void PurchaseOffer(EFT.UI.Ragfair.Offer offer, int targetX = -1, int targetY = -1, ItemRotation rot = ItemRotation.Horizontal, int quantity = -1, bool confirmedBarter = false)
        {
            if (_session?.RagFair == null || offer == null || offer.Requirements == null) return;

            var invController = CustomDragState.InvController;
            var stashGrid = invController?.Inventory?.Stash?.Grid;
            if (targetX >= 0 && targetY >= 0 && stashGrid != null && offer.Item != null &&
                !stashGrid.HasFreeSpace(offer.Item, new LocationInGrid(targetX, targetY, rot)))
            {
                _statusText.text = Loc.T("Нет места в выбранной ячейке", "No space in selected cell");
                return;
            }

            if (IsBarterOffer(offer) && !confirmedBarter && invController != null)
            {
                var reqs = new List<(string TemplateId, int NeedCount)>();
                foreach (var req in offer.Requirements)
                {
                    if (req == null || string.IsNullOrEmpty(req.TemplateId)) continue;
                    int cnt = Math.Max(1, (int)Math.Ceiling(req.IntCount > 0 ? req.IntCount : 1.0));
                    reqs.Add((req.TemplateId, cnt));
                }
                if (reqs.Count > 0)
                {
                    CustomMissingBuyWindow.Open(
                        Loc.T($"ОБМЕН: {Loc.ItemShortName(offer.Item)}", $"BARTER: {Loc.ItemShortName(offer.Item)}"),
                        reqs,
                        invController,
                        transform.root,
                        _font,
                        _ =>
                        {
                            PurchaseOffer(offer, targetX, targetY, rot, 1, confirmedBarter: true);
                            return System.Threading.Tasks.Task.CompletedTask;
                        });
                    return;
                }
            }

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (quantity < 0 && !IsBarterOffer(offer) && (offer.Item is Ammo || ctrlHeld))
            {
                int maxAvail = GetMaxOfferBuyCount(offer);
                if (maxAvail > 1 && offer.Item != null)
                {
                    CustomTradersView.OpenQuantityPopup(transform.root, _font, offer.Item, maxAvail, offer.RequirementsCost, "₽",
                        qty => PurchaseOffer(offer, targetX, targetY, rot, qty));
                    return;
                }
            }

            int buyQty = Math.Max(1, quantity);

            CustomDragState.SuppressCharRefresh = true;
            var itemRefs = await CustomDragState.BuildExactRagfairRefsAsync(invController, offer, buyQty);
            if (itemRefs == null)
            {
                CustomDragState.SuppressCharRefresh = false;
                if (IsBarterOffer(offer) && offer.Requirements != null && invController?.Inventory?.Stash != null)
                {
                    var stItems = invController.Inventory.Stash.GetAllItems().Where(i => i != null && !ReferenceEquals(i, invController.Inventory.Stash)).ToList();
                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    foreach (var req in offer.Requirements)
                    {
                        if (req == null || string.IsNullOrEmpty(req.TemplateId)) continue;
                        int needCnt = Math.Max(1, req.IntCount) * buyQty;
                        int haveCnt = stItems.Where(i => i.StringTemplateId == req.TemplateId && i.Parent?.Container != null).Sum(i => i.StackObjectsCount);
                        if (haveCnt < needCnt)
                        {
                            string missName = factory?.CreateItem(MongoID.Generate(), req.TemplateId, null)?.LocalizedShortName() ?? req.TemplateId;
                            string msg = Loc.T($"Не хватает предмета: {missName} ({needCnt - haveCnt} шт.)", $"Missing item: {missName} ({needCnt - haveCnt} pcs)");
                            _statusText.text = msg;
                            FastMenuUI.ShowBottomRightToast(Loc.T($"Обмен невозможен: не хватает {missName} ({needCnt - haveCnt} шт.)", $"Barter impossible: missing {missName} ({needCnt - haveCnt} pcs)"));
                            return;
                        }
                    }
                }
                _statusText.text = Loc.T("Недостаточно средств или предметов для обмена", "Not enough money or items to barter");
                return;
            }

            var beforeIds = stashGrid != null
                ? new HashSet<string>(stashGrid.Items.Select(i => i.Id))
                : null;

            var toPurchase = new EFT.CommoditiesToPurchase
            {
                new EFT.CommodityToPurchase(offer, buyQty, itemRefs)
            };

            FastMenuPlugin.Log.LogInfo($"[FastMenu] RagfairPurchase: item={offer.Item?.LocalizedShortName()} x{buyQty}, cost={offer.RequirementsCost * buyQty}");
            ModTrace.Log("RAGFAIR_BUY", $"Start offer={offer.Id} item={offer.Item?.LocalizedShortName()} x{buyQty} cost={offer.RequirementsCost * buyQty}");
            _statusText.text = Loc.T("Покупка...", "Purchasing...");
            var res = await _session.RagFair.Purchase(toPurchase);
            ModTrace.Log("RAGFAIR_BUY", $"Result offer={offer.Id} succeed={res.Succeed} err={res.Error}");
            if (res.Failed && CustomDragState.PurgeDeadPaymentStackFromError(res.Error, invController))
            {
                itemRefs = await CustomDragState.BuildExactRagfairRefsAsync(invController, offer, buyQty);
                if (itemRefs != null)
                {
                    beforeIds = stashGrid != null ? new HashSet<string>(stashGrid.Items.Select(i => i.Id)) : null;
                    res = await _session.RagFair.Purchase(new EFT.CommoditiesToPurchase
                    {
                        new EFT.CommodityToPurchase(offer, buyQty, itemRefs)
                    });
                }
            }
            if (res.Succeed)
            {
                try { await _session.FlushOperationQueue(); } catch { }
                if (targetX >= 0 && targetY >= 0 && stashGrid != null && beforeIds != null && invController != null)
                {
                    var boughtList = stashGrid.Items
                        .Where(i => !beforeIds.Contains(i.Id) && i.StringTemplateId == offer.Item?.StringTemplateId)
                        .OrderByDescending(i => i.StackObjectsCount)
                        .ToList();
                    if (boughtList.Count == 0)
                    {
                        var anyNew = stashGrid.Items.FirstOrDefault(i => !beforeIds.Contains(i.Id));
                        if (anyNew != null) boughtList.Add(anyNew);
                    }

                    await CustomDragState.PlaceItemsAroundCellAsync(invController, stashGrid, boughtList, targetX, targetY, rot);
                }
                CustomDragState.SuppressCharRefresh = false;
                _statusText.text = Loc.T($"Куплено: {offer.Item?.LocalizedShortName()} x{buyQty}", $"Purchased: {offer.Item?.LocalizedShortName()} x{buyQty}");
                CustomDragState.OnRefreshRequested?.Invoke();
                SearchOffers(_lastLinkedId, _lastNeededId, _lastHandbookId);
            }
            else
            {
                CustomDragState.SuppressCharRefresh = false;
                _statusText.text = Loc.T($"Ошибка покупки: {res.Error}", $"Purchase error: {res.Error}");
            }
        }
    }

    internal class RagfairOfferDraggable : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
    {
        public EFT.UI.Ragfair.Offer Offer = null!;
        public Transform CanvasRoot = null!;
        private CanvasGroup? _cg;

        public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Left || Offer?.Item == null) return;
            _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            _cg.blocksRaycasts = false;
            _cg.alpha = 0.6f;
            var iconImg = transform.Find("Icon")?.GetComponent<Image>();
            CustomDragState.BeginDragRagfairOffer(Offer, iconImg != null ? iconImg.sprite : null, CanvasRoot);
        }

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData) { }

        public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (_cg != null) { _cg.blocksRaycasts = true; _cg.alpha = 1f; }
            CustomDragState.EndDrag();
        }
    }

    internal class RagfairOfferHover : MonoBehaviour,
        UnityEngine.EventSystems.IPointerEnterHandler,
        UnityEngine.EventSystems.IPointerExitHandler,
        UnityEngine.EventSystems.IPointerClickHandler
    {
        public Item Item = null!;
        public EFT.UI.Ragfair.Offer? Offer;
        public Transform CanvasRoot = null!;
        public TMP_FontAsset? Font;
        public string? ExtraText;
        public Func<string?>? GetExtraLine;
        private static readonly HashSet<RagfairOfferHover> _activeHovers = new();

        internal static void ApplyExaminedToVisible(string? templateId)
        {
            if (string.IsNullOrEmpty(templateId) || _activeHovers.Count == 0) return;
            foreach (var h in _activeHovers)
            {
                if (h == null || !h.gameObject.activeInHierarchy || h.Item == null) continue;
                if (!string.Equals(h.Item.StringTemplateId, templateId, StringComparison.Ordinal)) continue;
                var icTr = h.transform.Find("Icon");
                if (icTr != null && icTr.TryGetComponent<Image>(out var icImg))
                {
                    var cg = h.GetComponent<CanvasGroup>();
                    bool lockedTile = cg != null && cg.alpha < 0.9f;
                    icImg.color = lockedTile ? new Color(0.40f, 0.40f, 0.40f, 0.85f) : Color.white;
                    CustomDragState.BindItemIcon(icImg, h.Item);
                }
                for (int i = h.transform.childCount - 1; i >= 0; i--)
                {
                    var ch = h.transform.GetChild(i);
                    if (ch == null) continue;
                    if (ch.name.IndexOf("Unexam", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ch.name.IndexOf("Question", StringComparison.OrdinalIgnoreCase) >= 0)
                        Destroy(ch.gameObject);
                    else if (ch.TryGetComponent<TextMeshProUGUI>(out var tmp) &&
                             (tmp.text.IndexOf("Не изуче", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              tmp.text.IndexOf("Not exam", StringComparison.OrdinalIgnoreCase) >= 0))
                        tmp.text = Loc.ItemShortName(h.Item);
                    else if (ch.TryGetComponent<TextMeshProUGUI>(out var qTmp) && qTmp.text.Trim() == "?")
                        qTmp.gameObject.SetActive(false);
                }
            }
        }

        private void OnEnable()
        {
            _activeHovers.Add(this);
        }

        public bool DisableContextMenu;
        public bool DisableExamine;

        private bool _isHovered;
        private static bool _isExamining;
        private static int _lastExamineFrame = -1;
        private GameObject? _examineBarGo;
        private RectTransform? _examineFillRt;
        private float _examineStartAt;
        private float _examineDuration;

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
        {
            _isHovered = true;
            if (Item == null) return;
            string? extraLine = null;
            bool isBarterOffer = false;
            bool singleUnitOffer = false;
            if (Offer != null)
            {
                isBarterOffer = CustomRagfairView.IsBarterOffer(Offer);
                singleUnitOffer = !Offer.SellInOnePiece || Item.StackObjectsCount > Item.StackMaxSize;
                bool isTraderOffer = Offer.MemberType == EMemberCategory.Trader ||
                                     (Offer.User != null && Offer.User.MemberType == EMemberCategory.Trader);
                string seller = Offer.User?.Nickname ?? Loc.Eft("Merchant");
                if (isTraderOffer && !string.IsNullOrEmpty(Offer.User?.Id))
                {
                    var tr = CustomDragState.TradingSession?.Traders?.FirstOrDefault(t => t != null && t.Id == Offer.User.Id);
                    if (tr != null)
                        seller = Loc.TraderName(tr);
                    if (Offer.LoyaltyLevel > 0)
                        seller += $" ({Loc.T($"Ур. {Offer.LoyaltyLevel}", $"LL{Offer.LoyaltyLevel}")})";
                }
                string qty = Offer.UnlimitedCount ? "∞" : $"{Offer.CurrentItemCount:N0} {Loc.T("шт.", "pcs")}";
                var sbTip = new System.Text.StringBuilder();
                if (!isBarterOffer)
                    sbTip.Append($"<color=#E0C060>{Loc.T("Цена:", "Price:")} {CustomRagfairView.FormatOfferPrice(Offer)}</color>\n");
                sbTip.Append(Loc.T($"Продавец: {seller}  |  Выложено: {qty}", $"Seller: {seller}  |  Listed: {qty}"));

                string? lockExtra = GetExtraLine?.Invoke();
                if (!string.IsNullOrEmpty(lockExtra))
                    sbTip.Append('\n').Append(lockExtra);

                if (isBarterOffer && Offer.Requirements != null && Offer.Requirements.Length > 0)
                {
                    var stashCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    var stash = CustomDragState.InvController?.Inventory?.Stash;
                    if (stash != null)
                    {
                        foreach (var st in stash.GetAllItems())
                        {
                            if (st == null || st == stash) continue;
                            string tpl = st.StringTemplateId;
                            if (string.IsNullOrEmpty(tpl)) continue;
                            stashCounts[tpl] = (stashCounts.TryGetValue(tpl, out var cur) ? cur : 0) + Math.Max(1, st.StackObjectsCount);
                        }
                    }

                    var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    foreach (var req in Offer.Requirements)
                    {
                        if (req == null || string.IsNullOrEmpty(req.TemplateId)) continue;
                        int need = Math.Max(1, req.IntCount);
                        int have = stashCounts.TryGetValue(req.TemplateId, out var c) ? c : 0;
                        string rName = Loc.TryEftRaw($"{req.TemplateId} ShortName", out var sn)
                            ? sn
                            : (factory?.CreateItem(MongoID.Generate(), req.TemplateId, null)?.LocalizedShortName() ?? req.TemplateId);

                        if (have >= need)
                            sbTip.Append($"\n<color=#FFFFFF>• {rName}: {have}/{need}</color>");
                        else if (have <= 0)
                            sbTip.Append($"\n<color=#FF5050>• {rName}: 0/{need}</color>");
                        else
                            sbTip.Append($"\n<color=#FFFFFF>• {rName}: {have}</color> / <color=#FF5050>{need - have}</color> <color=#9E9888>[{need}]</color>");
                    }
                }
                extraLine = sbTip.ToString();
            }
            else if (!string.IsNullOrEmpty(ExtraText))
            {
                extraLine = ExtraText;
            }
            else if (GetExtraLine != null)
            {
                extraLine = GetExtraLine();
            }
            FastMenuWidgets.ShowTooltip(CanvasRoot, Font, Item, eventData.position, extraLine, singleUnitOffer: singleUnitOffer, isBarter: isBarterOffer, hideRagfairPrice: true);
        }

        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
        {
            _isHovered = false;
            FastMenuWidgets.HideTooltip();
        }

        private void Update()
        {
            if (_examineFillRt != null && _examineDuration > 0f)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - _examineStartAt) / _examineDuration);
                _examineFillRt.anchorMax = new Vector2(t, 1f);
                if (_isExamining && Time.unscaledTime - _examineStartAt > _examineDuration + 2.5f)
                {
                    _isExamining = false;
                    if (_examineBarGo != null) { Destroy(_examineBarGo); _examineBarGo = null; _examineFillRt = null; }
                }
            }
            if (_isHovered && !DisableExamine && Input.GetMouseButtonDown(2))
                TryExamineHoveredItem();
        }

        private void TryExamineHoveredItem()
        {
            if (_isExamining || _lastExamineFrame == Time.frameCount) return;
            var invCtrl = CustomDragState.InvController;
            if (Item == null || invCtrl == null || invCtrl.Examined(Item)) return;

            _isExamining = true;
            _lastExamineFrame = Time.frameCount;

            float dur = Mathf.Clamp(Item.ExamineTime > 0f ? Item.ExamineTime : 0.85f, 0.35f, 2.0f);
            _examineStartAt = Time.unscaledTime;
            _examineDuration = dur;

            if (_examineBarGo != null) Destroy(_examineBarGo);
            _examineBarGo = new GameObject("ExamineProgressBar", typeof(RectTransform), typeof(Image));
            _examineBarGo.transform.SetParent(transform, false);
            var brt = _examineBarGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.05f, 0.04f);
            brt.anchorMax = new Vector2(0.95f, 0.14f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            _examineBarGo.GetComponent<Image>().color = new Color(0.05f, 0.05f, 0.05f, 0.90f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(_examineBarGo.transform, false);
            _examineFillRt = fillGo.GetComponent<RectTransform>();
            _examineFillRt.anchorMin = Vector2.zero;
            _examineFillRt.anchorMax = new Vector2(0f, 1f);
            _examineFillRt.offsetMin = new Vector2(1f, 1f);
            _examineFillRt.offsetMax = new Vector2(-1f, -1f);
            fillGo.GetComponent<Image>().color = FastMenuWidgets.TextGold;

            string examinedTpl = Item.StringTemplateId;
            if (Item.CurrentAddress == null)
            {
                _ = FinishPreviewExamineAsync(dur, examinedTpl);
                return;
            }
            invCtrl.Examine(Item, _ =>
            {
                _isExamining = false;
                if (!invCtrl.Examined(Item))
                {
                    var enc = CustomDragState.EftSession?.Profile?.Encyclopedia;
                    if (enc != null && !string.IsNullOrEmpty(examinedTpl) && !enc.ContainsKey(examinedTpl))
                        enc[examinedTpl] = false;
                }
                if (this != null && gameObject != null)
                {
                    if (_examineBarGo != null) { Destroy(_examineBarGo); _examineBarGo = null; _examineFillRt = null; }
                    if (_isHovered)
                        FastMenuWidgets.ShowTooltip(CanvasRoot, Font, Item, Input.mousePosition, ExtraText ?? GetExtraLine?.Invoke());
                }
                CustomDragState.NotifyItemExamined(examinedTpl);
                CustomHideoutView.ActiveInstance?.RefreshAllAfterExamine();
                CustomDragState.OnRefreshRequested?.Invoke();
            });
        }

        private async System.Threading.Tasks.Task FinishPreviewExamineAsync(float dur, string examinedTpl)
        {
            try
            {
                await System.Threading.Tasks.Task.Delay((int)(dur * 1000f));
                var enc = CustomDragState.EftSession?.Profile?.Encyclopedia;
                if (enc != null && !string.IsNullOrEmpty(examinedTpl) && !enc.ContainsKey(examinedTpl))
                    enc[examinedTpl] = false;
                if (Item != null && CustomDragState.InvController != null && !CustomDragState.InvController.Examined(Item))
                {
                    try { CustomDragState.InvController.Examine(Item, _ => { }); } catch { }
                }
            }
            catch { }
            finally
            {
                _isExamining = false;
                if (this != null && gameObject != null)
                {
                    if (_examineBarGo != null) { Destroy(_examineBarGo); _examineBarGo = null; _examineFillRt = null; }
                    if (_isHovered && Item != null)
                        FastMenuWidgets.ShowTooltip(CanvasRoot, Font, Item, Input.mousePosition, ExtraText ?? GetExtraLine?.Invoke());
                }
                CustomDragState.NotifyItemExamined(examinedTpl);
                CustomHideoutView.ActiveInstance?.RefreshAllAfterExamine();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (!DisableContextMenu &&
                eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right &&
                Offer != null && Item != null && CustomDragState.InvController != null)
            {
                FastMenuWidgets.HideTooltip();
                FastMenuWidgets.ShowItemContextMenu(CanvasRoot, Font, CustomDragState.InvController, Item, eventData.position, false, hideManageOptions: true, readOnlyShopItem: true);
            }
        }

        private void OnDisable()
        {
            _activeHovers.Remove(this);
            if (_isHovered)
            {
                _isHovered = false;
                FastMenuWidgets.HideTooltip();
            }
        }
    }

}
