using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.Trading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomCharacterView : MonoBehaviour
    {
        private const float CellSize = 50f;
        private float SubCell => CustomDragState.CurrentStashCellSize;

        private InventoryController _invController = null!;
        private OfflineHealthController? _healthController;
        private Profile? _profile;
        private Transform _canvasRoot = null!;
        private TMP_FontAsset? _font;

        private TextMeshProUGUI _statsText = null!;
        private Button? _healAllBtn;
        private TextMeshProUGUI? _healAllBtnTxt;
        private HideoutReqHover? _healAllHover;
        private HideoutReqHover? _repairAllHover;
        private HideoutReqHover? _insureAllHover;
        private GameObject? _loadoutPopup;
        private GameObject? _gearPresetsPopup;
        private GameObject? _insurerPopup;
        private GameObject? _sidePopup;
        private RectTransform? _sideBtnRt;
        private TextMeshProUGUI? _sideBtnTxt;
        private TextMeshProUGUI? _popupScavBtnTxt;
        private bool _isRegeneratingScav;
        private float _nextScavTimerTick;
        private Button? _equipBtn;
        private Button? _insureModeBtn;
        private TextMeshProUGUI? _insurerBtnTxt;
        private RectTransform? _insurerBtnRt;
        private string _selectedInsurerId = "54cb50c76803fa8b248b4571"; // Prapor default
        private bool _insureMode;
        private TextMeshProUGUI? _repairerBtnTxt;
        private RectTransform? _repairerBtnRt;
        private GameObject? _repairerPopup;
        private Button? _repairModeBtn;
        private bool _repairMode;
        private readonly List<(Item Item, Outline? Outl)> _equipOutlines = new();
        private string _equipNoticeText = "";
        private float _equipNoticeUntil;
        private GameObject? _cursorModeBadge;
        private TextMeshProUGUI? _cursorModeTxt;
        private readonly List<GameObject> _pmcActionButtons = new();
        private static EFT.Repairing.RepairController? _subscribedRepairCtrl;
        private Button? _scavDumpBtn;
        private Button? _scavSellFenceBtn;
        private RectTransform? _warningsRow;

        public void ClosePopups()
        {
            if (_loadoutPopup != null) { Destroy(_loadoutPopup); _loadoutPopup = null; }
            if (_gearPresetsPopup != null) { Destroy(_gearPresetsPopup); _gearPresetsPopup = null; }
            if (_insurerPopup != null) { Destroy(_insurerPopup); _insurerPopup = null; }
            if (_repairerPopup != null) { Destroy(_repairerPopup); _repairerPopup = null; }
            if (_sidePopup != null) { Destroy(_sidePopup); _sidePopup = null; }
            if (_insureMode)
            {
                _insureMode = false;
                CustomDragState.OnQuickInsureItem = null;
                if (_insureModeBtn != null) _insureModeBtn.GetComponent<Image>().color = FastMenuWidgets.BtnNormal;
            }
            if (_repairMode)
            {
                _repairMode = false;
                CustomDragState.OnQuickRepairItem = null;
                if (_repairModeBtn != null) _repairModeBtn.GetComponent<Image>().color = FastMenuWidgets.BtnNormal;
            }
            if (_cursorModeBadge != null) _cursorModeBadge.SetActive(false);
            CustomMedicineWindow.CloseActive();
        }

        private void Update()
        {
            bool showCursorBadge = (_insureMode || _repairMode) && gameObject.activeInHierarchy;
            if (showCursorBadge && (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)))
            {
                if (_insureMode) ToggleInsureMode();
                if (_repairMode) ToggleRepairMode();
                showCursorBadge = false;
            }
            if (!showCursorBadge)
            {
                if (_cursorModeBadge != null && _cursorModeBadge.activeSelf)
                    _cursorModeBadge.SetActive(false);
                return;
            }
            if (_cursorModeBadge == null && _canvasRoot != null)
            {
                _cursorModeBadge = FastMenuWidgets.CreatePanel("CharCursorModeBadge", _canvasRoot,
                    new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Color(0.05f, 0.055f, 0.065f, 0.96f), FastMenuWidgets.TextGold);
                _cursorModeBadge.GetComponent<Image>().raycastTarget = false;
                var rt = _cursorModeBadge.GetComponent<RectTransform>();
                rt.pivot = new Vector2(0f, 1f);
                rt.sizeDelta = new Vector2(180f, 24f);
                _cursorModeTxt = FastMenuWidgets.CreateText(_cursorModeBadge.transform, _font, "", 12f,
                    new Vector2(0.05f, 0f), new Vector2(0.95f, 1f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                _cursorModeTxt.raycastTarget = false;
            }
            if (_cursorModeBadge != null)
            {
                if (!_cursorModeBadge.activeSelf) _cursorModeBadge.SetActive(true);
                _cursorModeBadge.transform.SetAsLastSibling();
                var rt = _cursorModeBadge.GetComponent<RectTransform>();
                rt.position = Input.mousePosition + new Vector3(16f, -16f, 0f);
                if (_cursorModeTxt != null)
                {
                    string lbl = _insureMode
                        ? Loc.T($"СТРАХОВАТЬ ({_insurerBtnTxt?.text?.Replace(" ▼", "") ?? "Прапор"})", $"INSURE ({_insurerBtnTxt?.text?.Replace(" ▼", "") ?? "Prapor"})")
                        : Loc.T($"ПОЧИНИТЬ ({_repairerBtnTxt?.text?.Replace(" ▼", "") ?? "Прапор"})", $"REPAIR ({_repairerBtnTxt?.text?.Replace(" ▼", "") ?? "Prapor"})");
                    if (_cursorModeTxt.text != lbl)
                    {
                        _cursorModeTxt.text = lbl;
                        float w = Mathf.Clamp(_cursorModeTxt.preferredWidth + 18f, 110f, 280f);
                        rt.sizeDelta = new Vector2(w, 24f);
                    }
                }
            }
        }

        private readonly Dictionary<EquipmentSlot, Transform> _slotHosts = new();
        private readonly Dictionary<EquipmentSlot, Image> _slotBackIcons = new();
        private readonly Dictionary<EquipmentSlot, (string? ItemId, Item? ItemRef, InventoryController? InvCtrl, bool ReadOnly, bool Insured, string IconKey, string DurKey)> _renderedLeftSlotState = new();
        private readonly Dictionary<EquipmentSlot, Button> _swapBtns = new();
        private readonly Dictionary<EBodyPart, (Image Fill, TextMeshProUGUI Label)> _hpBars = new();
        private Transform? _effectsStripHost;
        private RectTransform _rightContainersContent = null!;
        private GameObject? _gearPage;
        private CustomCharacterSubViews? _subViews;
        private bool _dirty;
        private bool _refreshPending;

        public static CustomCharacterView? ActiveInstance { get; private set; }

        public void Init(InventoryController invController, OfflineHealthController? healthController, Profile? profile, Transform canvasRoot, TMP_FontAsset? font)
        {
            ActiveInstance = this;
            _invController = invController;
            _healthController = healthController;
            _profile = profile;
            _canvasRoot = canvasRoot;
            _font = font;

            CustomDragState.OnRepairItemsRequested = roots => RepairItemsListAsync(GetSelectedRepairer(), roots, prioritizeStashKits: CustomDragState.UseRepairKits);
            CustomDragState.OnSelectionChanged -= UpdateEquipSelectionVisuals;
            CustomDragState.OnSelectionChanged += UpdateEquipSelectionVisuals;

            BuildUI();
            Refresh();
            SubscribeController(invController);
        }

        public void Rebind(InventoryController invController, OfflineHealthController? healthController, Profile? profile)
        {
            _invController = invController;
            _healthController = healthController;
            _profile = profile;
            CustomDragState.OnRepairItemsRequested = roots => RepairItemsListAsync(GetSelectedRepairer(), roots, prioritizeStashKits: CustomDragState.UseRepairKits);
            _subViews?.Rebind(invController, profile);
            if (_gearBoxSelect != null) _gearBoxSelect.InvController = invController;
            _renderedLeftSlotState.Clear();
            SubscribeController(invController);
            Refresh();
        }

        private void UpdateEquipSelectionVisuals()
        {
            var selColor = new Color(0.28f, 0.85f, 1f, 1f);
            for (int i = 0; i < _equipOutlines.Count; i++)
            {
                var (it, outl) = _equipOutlines[i];
                if (it == null || outl == null) continue;
                bool sel = CustomDragState.IsSelected(it);
                outl.effectColor = sel ? selColor : FastMenuWidgets.GetItemBorderColor(it);
                CustomDragState.ApplySelectionVisual(outl.transform, sel);
            }
        }

        private InventoryController? _subscribedController;
        private CustomBoxSelectArea? _gearBoxSelect;

        private void SubscribeController(InventoryController invController)
        {
            if (invController == null || ReferenceEquals(_subscribedController, invController)) return;
            UnsubscribeController();
            _subscribedController = invController;
            invController.AddItemEvent += OnInvAddItem;
            invController.RemoveItemEvent += OnInvRemoveItem;
            invController.RefreshItemEvent += OnInvRefreshItem;
        }

        private void UnsubscribeController()
        {
            if (_subscribedController == null) return;
            _subscribedController.AddItemEvent -= OnInvAddItem;
            _subscribedController.RemoveItemEvent -= OnInvRemoveItem;
            _subscribedController.RefreshItemEvent -= OnInvRefreshItem;
            _subscribedController = null;
        }

        private void OnInvAddItem(AddItemEventArgs _) => MarkDirtyOrRefresh();
        private void OnInvRemoveItem(RemoveItemEventArgs _) => MarkDirtyOrRefresh();
        private void OnInvRefreshItem(RefreshItemEventArgs _) => MarkDirtyOrRefresh();

        private void OnDestroy()
        {
            UnsubscribeController();
        }

        private void OnEnable()
        {
            if (_dirty) Refresh();
        }

        private void LateUpdate()
        {
            if (_refreshPending)
            {
                _refreshPending = false;
                if (gameObject.activeInHierarchy) Refresh();
                else _dirty = true;
            }

            if (Time.unscaledTime >= _nextScavTimerTick)
            {
                _nextScavTimerTick = Time.unscaledTime + 0.5f;
                bool onCd = IsScavOnCooldown(out double left);
                if (onCd)
                {
                    string timerStr = TimeSpan.FromSeconds(left).ToString(@"mm\:ss");
                    if (_sideBtnTxt != null && CustomDragState.IsScavSelected)
                        _sideBtnTxt.text = $"{Loc.Eft("Savage", "ДИКИЙ", "SCAV").ToUpperInvariant()} ({timerStr}) ▼";
                    if (_popupScavBtnTxt != null && _sidePopup != null)
                        _popupScavBtnTxt.text = $"{Loc.Eft("Savage", "ДИКИЙ", "SCAV").ToUpperInvariant()} ({timerStr})";
                }
                else
                {
                    if (_sideBtnTxt != null && CustomDragState.IsScavSelected)
                        _sideBtnTxt.text = $"{Loc.Eft("Savage", "ДИКИЙ", "SCAV").ToUpperInvariant()} ▼";
                    if (_popupScavBtnTxt != null && _sidePopup != null)
                        _popupScavBtnTxt.text = Loc.Eft("Savage", "ДИКИЙ", "SCAV").ToUpperInvariant();
                    if (CustomDragState.ScavPendingRegen && !_isRegeneratingScav)
                        _ = RegenerateScavAsync();
                }
            }
        }

        private void MarkDirtyOrRefresh()
        {
            if (this == null || gameObject == null) return;
            if (CustomDragState.SuppressCharRefresh) return;
            if (gameObject.activeInHierarchy) _refreshPending = true;
            else _dirty = true;
        }

        private void BuildUI()
        {
            _gearPage = FastMenuWidgets.CreateRect("Page_ВЕЩИ", transform, Vector2.zero, Vector2.one, Color.clear);
            BuildGearPage(_gearPage.transform);

            var subHost = FastMenuWidgets.CreateRect("Page_SubViews", transform, Vector2.zero, Vector2.one, Color.clear);
            _subViews = subHost.AddComponent<CustomCharacterSubViews>();
            _subViews.Init(_invController, _profile, _font, () =>
            {
                if (_gearPage != null) _gearPage.SetActive(true);
                Refresh();
            });
            subHost.SetActive(false);
        }

        private void OpenCharacterSubTab(string tabName)
        {
            ClosePopups();
            if (_gearPage != null) _gearPage.SetActive(false);
            _subViews?.ShowTab(tabName);
        }

        private void BuildGearPage(Transform parent)
        {
            // Top bar with action buttons above character slots & rig
            var topActions = FastMenuWidgets.CreateRect("CharTopActions", parent,
                new Vector2(0.005f, 0.958f), new Vector2(0.995f, 0.993f), Color.clear);
            _pmcActionButtons.Clear();

            var topLeftRow = FastMenuWidgets.CreateRect("CharTopLeftRow", topActions.transform,
                new Vector2(0f, 0.05f), new Vector2(0.60f, 0.95f), Color.clear);
            topLeftRow.GetComponent<Image>().raycastTarget = false;
            var tlHlg = topLeftRow.AddComponent<HorizontalLayoutGroup>();
            tlHlg.spacing = 4f;
            tlHlg.childControlWidth = true;
            tlHlg.childControlHeight = true;
            tlHlg.childForceExpandWidth = false;
            tlHlg.childForceExpandHeight = true;
            tlHlg.childAlignment = TextAnchor.MiddleLeft;

            void FitNavWidth(Button btn, float pad = 18f)
            {
                var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
                float w = tmp != null ? Mathf.Ceil(tmp.GetPreferredValues(tmp.text).x) + pad : 80f;
                var le = btn.gameObject.GetComponent<LayoutElement>() ?? btn.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = w;
                le.minWidth = w;
                le.flexibleWidth = 0f;
            }

            // Row 1 (left): PMC, OVERALL, GEAR PRESETS, QUEST GEAR, QUICK EQUIP, LAST RAID GEAR
            var sideBtn = FastMenuWidgets.CreateButton(topLeftRow.transform, _font, $"{Loc.Eft("PMC", "ЧВК", "PMC").ToUpperInvariant()} ▼", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextBeige, ShowSidePopup);
            _sideBtnTxt = sideBtn.GetComponentInChildren<TextMeshProUGUI>();
            var sbrt = sideBtn.GetComponent<RectTransform>();
            _sideBtnRt = sbrt;
            FitNavWidth(sideBtn, 20f);

            var overviewBtn = FastMenuWidgets.CreateButton(topLeftRow.transform, _font, Loc.Eft("OVERALL"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => OpenCharacterSubTab("ОБЩЕЕ"));
            _pmcActionButtons.Add(overviewBtn.gameObject);
            FitNavWidth(overviewBtn, 18f);

            var presetsBtn = FastMenuWidgets.CreateButton(topLeftRow.transform, _font, Loc.T("ПРЕСЕТЫ СНАРЯЖЕНИЯ ▼", "GEAR PRESETS ▼"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, ShowGearPresetsPopup);
            _pmcActionButtons.Add(presetsBtn.gameObject);
            FitNavWidth(presetsBtn, 20f);

            var questEquipBtn = FastMenuWidgets.CreateButton(topLeftRow.transform, _font, Loc.T("ОДЕТЬ ПО КВЕСТАМ", "QUEST GEAR"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, EquipForActiveQuestsAsync);
            _pmcActionButtons.Add(questEquipBtn.gameObject);
            FitNavWidth(questEquipBtn, 18f);

            var quickGearBtn = FastMenuWidgets.CreateButton(topLeftRow.transform, _font, Loc.T("БЫСТРЫЙ СБОР", "QUICK EQUIP"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => _ = QuickAssembleBestLoadoutAsync());
            _pmcActionButtons.Add(quickGearBtn.gameObject);
            FitNavWidth(quickGearBtn, 18f);

            var lastLoadoutBtn = FastMenuWidgets.CreateButton(topLeftRow.transform, _font, Loc.T("КАК В ПРОШЛЫЙ РЕЙД", "LAST RAID GEAR"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, RestoreLastRaidLoadoutAsync);
            _pmcActionButtons.Add(lastLoadoutBtn.gameObject);
            FitNavWidth(lastLoadoutBtn, 18f);

            _healAllBtn = FastMenuWidgets.CreateButton(topActions.transform, _font, Loc.Eft("healall"), 12f,
                new Color(0.18f, 0.30f, 0.16f, 1f), FastMenuWidgets.TextGreen, HealAllWithTherapistAsync);
            _healAllBtnTxt = _healAllBtn.GetComponentInChildren<TextMeshProUGUI>();
            _healAllHover = _healAllBtn.gameObject.AddComponent<HideoutReqHover>();
            _healAllHover.CanvasRoot = _canvasRoot;
            _healAllHover.Font = _font;
            var hbrt = _healAllBtn.GetComponent<RectTransform>();
            hbrt.anchorMin = new Vector2(0.588f, 0.05f);
            hbrt.anchorMax = new Vector2(0.706f, 0.95f);
            hbrt.offsetMin = Vector2.zero;
            hbrt.offsetMax = Vector2.zero;
            _healAllBtn.gameObject.SetActive(false);

            var insurerBtn = FastMenuWidgets.CreateButton(topActions.transform, _font, $"{Loc.Eft("54cb50c76803fa8b248b4571 Nickname")} ▼", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, ShowInsurerPopup);
            _insurerBtnTxt = insurerBtn.GetComponentInChildren<TextMeshProUGUI>();
            _pmcActionButtons.Add(insurerBtn.gameObject);
            var ibrt = insurerBtn.GetComponent<RectTransform>();
            _insurerBtnRt = ibrt;
            ibrt.anchorMin = new Vector2(0.710f, 0.05f);
            ibrt.anchorMax = new Vector2(0.806f, 0.95f);
            ibrt.offsetMin = Vector2.zero;
            ibrt.offsetMax = Vector2.zero;

            _insureModeBtn = FastMenuWidgets.CreateButton(topActions.transform, _font, Loc.Eft("INSURE", "СТРАХОВАТЬ", "INSURE"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, ToggleInsureMode);
            _pmcActionButtons.Add(_insureModeBtn.gameObject);
            var imrt = _insureModeBtn.GetComponent<RectTransform>();
            imrt.anchorMin = new Vector2(0.810f, 0.05f);
            imrt.anchorMax = new Vector2(0.896f, 0.95f);
            imrt.offsetMin = Vector2.zero;
            imrt.offsetMax = Vector2.zero;

            var insureAllBtn = FastMenuWidgets.CreateButton(topActions.transform, _font, Loc.Eft("INSURE ALL"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, InsureAllEquippedAsync);
            _insureAllHover = insureAllBtn.gameObject.AddComponent<HideoutReqHover>();
            _insureAllHover.CanvasRoot = _canvasRoot;
            _insureAllHover.Font = _font;
            _pmcActionButtons.Add(insureAllBtn.gameObject);
            var iart = insureAllBtn.GetComponent<RectTransform>();
            iart.anchorMin = new Vector2(0.900f, 0.05f);
            iart.anchorMax = new Vector2(1f, 0.95f);
            iart.offsetMin = Vector2.zero;
            iart.offsetMax = Vector2.zero;

            _scavDumpBtn = FastMenuWidgets.CreateButton(topActions.transform, _font, Loc.T("СБРОСИТЬ В СХРОН", "DUMP TO STASH"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, DumpScavToStashAsync);
            var sdrt = _scavDumpBtn.GetComponent<RectTransform>();
            sdrt.anchorMin = new Vector2(0.56f, 0.05f);
            sdrt.anchorMax = new Vector2(0.77f, 0.95f);
            sdrt.offsetMin = Vector2.zero;
            sdrt.offsetMax = Vector2.zero;
            _scavDumpBtn.gameObject.SetActive(false);

            _scavSellFenceBtn = FastMenuWidgets.CreateButton(topActions.transform, _font, Loc.Eft("ScavInventoryScreen/SellAll"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, SellAllScavToFenceAsync);
            var ssrt = _scavSellFenceBtn.GetComponent<RectTransform>();
            ssrt.anchorMin = new Vector2(0.78f, 0.05f);
            ssrt.anchorMax = new Vector2(1f, 0.95f);
            ssrt.offsetMin = Vector2.zero;
            ssrt.offsetMax = Vector2.zero;
            _scavSellFenceBtn.gameObject.SetActive(false);

            // Second action row (left): MAGAZINES/AMMO GRENADES, MEDICINE, DUMP TO STASH (hidden when Scav)
            var topActions2 = FastMenuWidgets.CreateRect("CharTopActions2", parent,
                new Vector2(0.005f, 0.920f), new Vector2(0.995f, 0.955f), Color.clear);
            _pmcActionButtons.Add(topActions2);

            var topLeftRow2 = FastMenuWidgets.CreateRect("CharTopLeftRow2", topActions2.transform,
                new Vector2(0f, 0.05f), new Vector2(0.60f, 0.95f), Color.clear);
            topLeftRow2.GetComponent<Image>().raycastTarget = false;
            var tlHlg2 = topLeftRow2.AddComponent<HorizontalLayoutGroup>();
            tlHlg2.spacing = 4f;
            tlHlg2.childControlWidth = true;
            tlHlg2.childControlHeight = true;
            tlHlg2.childForceExpandWidth = false;
            tlHlg2.childForceExpandHeight = true;
            tlHlg2.childAlignment = TextAnchor.MiddleLeft;

            var equipBtn = FastMenuWidgets.CreateButton(topLeftRow2.transform, _font, Loc.T("МАГАЗИНЫ/ПАТРОНЫ\nГРАНАТЫ", "MAGAZINES/AMMO\nGRENADES"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => OpenAmmoMagsMedWindow(false));
            _equipBtn = equipBtn;
            _pmcActionButtons.Add(equipBtn.gameObject);
            FitNavWidth(equipBtn, 18f);

            var medBtn = FastMenuWidgets.CreateButton(topLeftRow2.transform, _font, Loc.Eft("Arena/Presets/Tooltips/Medicine").ToUpperInvariant(), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => OpenAmmoMagsMedWindow(true));
            _pmcActionButtons.Add(medBtn.gameObject);
            FitNavWidth(medBtn, 18f);

            var unloadBtn = FastMenuWidgets.CreateButton(topLeftRow2.transform, _font, Loc.T("СБРОСИТЬ В СХРОН", "DUMP TO STASH"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => _ = UnloadContainersToStashAsync());
            _pmcActionButtons.Add(unloadBtn.gameObject);
            FitNavWidth(unloadBtn, 18f);

            LoadSavedRepairerSelection(_profile?.Id);
            var firstRepairer = CustomDragState.EftSession?.Repairers?.FirstOrDefault(t => t != null);
            if (firstRepairer != null && string.IsNullOrEmpty(CustomDragState.SelectedRepairerId) && !CustomDragState.UseRepairKits)
                CustomDragState.SelectedRepairerId = firstRepairer.Id;

            var repairerBtn = FastMenuWidgets.CreateButton(topActions2.transform, _font, "", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, ShowRepairerPopup);
            _repairerBtnTxt = repairerBtn.GetComponentInChildren<TextMeshProUGUI>();
            var repBtnRt = repairerBtn.GetComponent<RectTransform>();
            _repairerBtnRt = repBtnRt;
            repBtnRt.anchorMin = new Vector2(0.710f, 0.05f);
            repBtnRt.anchorMax = new Vector2(0.806f, 0.95f);
            repBtnRt.offsetMin = Vector2.zero;
            repBtnRt.offsetMax = Vector2.zero;
            UpdateRepairerButtonText();

            _repairModeBtn = FastMenuWidgets.CreateButton(topActions2.transform, _font, Loc.Eft("REPAIR"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, ToggleRepairMode);
            var rmrt = _repairModeBtn.GetComponent<RectTransform>();
            rmrt.anchorMin = new Vector2(0.810f, 0.05f);
            rmrt.anchorMax = new Vector2(0.896f, 0.95f);
            rmrt.offsetMin = Vector2.zero;
            rmrt.offsetMax = Vector2.zero;

            var repairAllBtn = FastMenuWidgets.CreateButton(topActions2.transform, _font, Loc.T("ПОЧИНИТЬ ВСЁ", "REPAIR ALL"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, RepairAllEquippedAsync);
            _repairAllHover = repairAllBtn.gameObject.AddComponent<HideoutReqHover>();
            _repairAllHover.CanvasRoot = _canvasRoot;
            _repairAllHover.Font = _font;
            var rart = repairAllBtn.GetComponent<RectTransform>();
            rart.anchorMin = new Vector2(0.900f, 0.05f);
            rart.anchorMax = new Vector2(1f, 0.95f);
            rart.offsetMin = Vector2.zero;
            rart.offsetMax = Vector2.zero;

            CustomDragState.OnShowCharacterNotice = msg =>
            {
                if (this == null) return;
                _equipNoticeText = msg ?? "";
                _equipNoticeUntil = Time.unscaledTime + 7f;
                UpdateGearWarnings();
            };

            // Missing gear warning badges row below action buttons (always visible so the 3D toggle stays in front)
            var warnGo = FastMenuWidgets.CreateRect("CharWarningsRow", parent,
                new Vector2(0.005f, 0.882f), new Vector2(0.995f, 0.917f), Color.clear);
            _warningsRow = warnGo.GetComponent<RectTransform>();
            var whlg = warnGo.AddComponent<HorizontalLayoutGroup>();
            whlg.spacing = 4f;
            whlg.padding = new RectOffset(2, 2, 1, 1);
            whlg.childControlWidth = true;
            whlg.childControlHeight = true;
            whlg.childForceExpandWidth = false;
            whlg.childForceExpandHeight = true;

            LoadChar3DPreference(_profile?.Id);
            EnsureToggle3DButton();

            // Left 3D Character Preview (toggleable via 3D button, persisted per account)
            _char3dPanel = FastMenuWidgets.CreatePanel("Char3DLeftPanel", parent,
                new Vector2(0.005f, 0.062f), new Vector2(0.255f, 0.878f),
                new Color(0.03f, 0.035f, 0.04f, 0.96f), FastMenuWidgets.BorderOlive);
            _char3dPanel.AddComponent<RectMask2D>();

            // Right equipment + containers panel (expands left when 3D model is hidden)
            var pageBg = FastMenuWidgets.CreatePanel("GearPageBg", parent,
                new Vector2(0.260f, 0.062f), new Vector2(0.995f, 0.878f),
                new Color(0.04f, 0.045f, 0.05f, 0.96f), FastMenuWidgets.BorderOlive);
            _gearPageRt = pageBg.GetComponent<RectTransform>();
            _gearBoxSelect = pageBg.AddComponent<CustomBoxSelectArea>();
            _gearBoxSelect.GridRect = _gearPageRt;
            _gearBoxSelect.InvController = _invController;

            ApplyChar3DVisibility(refreshModelIfShown: true);

            // Left equipment slots fixed 345px wide (no scrollbar, no divider line)
            var leftBg = FastMenuWidgets.CreateRect("LeftGearPanel", pageBg.transform,
                new Vector2(0f, 0f), new Vector2(0f, 1f), Color.clear);
            var lrt = leftBg.GetComponent<RectTransform>();
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.sizeDelta = new Vector2(346f, 0f);
            leftBg.GetComponent<Image>().raycastTarget = false;
            var gearContent = leftBg.transform;

            // Row 1 (y = -8): УШИ (2x2), ГОЛОВА (2x2) + HP Голова, ЛИЦО (2x2)
            CreateFixedSlot(Loc.Eft("helmet_ears"), EquipmentSlot.Earpiece, 8f, -8f, 2, 2, gearContent);
            CreateFixedSlot(Loc.Eft("Head").ToUpperInvariant(), EquipmentSlot.Headwear, 120f, -8f, 2, 2, gearContent);
            CreateHpBar(EBodyPart.Head, Loc.Eft("Head").ToUpperInvariant(), 120f, -111f, 100f, gearContent);
            CreateFixedSlot(Loc.Eft("Armor Zone HeadCommon"), EquipmentSlot.FaceCover, 232f, -8f, 2, 2, gearContent);

            // Row 2 (y = -134): ПОВЯЗКА (1x1) + ЖЕТОН (1x1), БРОНЯ (2x2), ГЛАЗА (2x1)
            CreateFixedSlot(Loc.Eft("ArmBand", "ПОВЯЗКА", "ARMBAND").ToUpperInvariant(), EquipmentSlot.ArmBand, 8f, -134f, 1, 1, gearContent);
            CreateFixedSlot(Loc.Eft("Dogtag").ToUpperInvariant(), EquipmentSlot.Dogtag, 62f, -134f, 1, 1, gearContent);
            CreateFixedSlot(Loc.Eft("Armor"), EquipmentSlot.ArmorVest, 120f, -134f, 2, 2, gearContent);
            CreateFixedSlot(Loc.Eft("Eyewear").ToUpperInvariant(), EquipmentSlot.Eyewear, 232f, -134f, 2, 1, gearContent);

            // Symmetric equal-size HP bars (100x16):
            // П.РУКА left of ГРУДЬ, ГРУДЬ center, Л.РУКА right of ГРУДЬ
            // П.НОГА left of ЖИВОТ, ЖИВОТ below ГРУДЬ, Л.НОГА right of ЖИВОТ
            CreateHpBar(EBodyPart.RightArm, Loc.T("П.РУКА", "R.ARM"), 8f, -238f, 100f, gearContent);
            CreateHpBar(EBodyPart.Chest, Loc.Eft("Thorax", "ГРУДЬ", "THORAX").ToUpperInvariant(), 120f, -238f, 100f, gearContent);
            CreateHpBar(EBodyPart.LeftArm, Loc.T("Л.РУКА", "L.ARM"), 232f, -238f, 100f, gearContent);

            CreateHpBar(EBodyPart.RightLeg, Loc.Eft("rightleg"), 8f, -266f, 100f, gearContent);
            CreateHpBar(EBodyPart.Stomach, Loc.Eft("Stomach").ToUpperInvariant(), 120f, -266f, 100f, gearContent);
            CreateHpBar(EBodyPart.LeftLeg, Loc.Eft("leftleg"), 232f, -266f, 100f, gearContent);

            // Row 3 (y = -296): НА РЕМНЕ (4x2), КОБУРА (2x2)
            CreateFixedSlot(Loc.Eft("On sling", "НА РЕМНЕ", "ON SLING").ToUpperInvariant(), EquipmentSlot.FirstPrimaryWeapon, 8f, -296f, 4, 2, gearContent);
            CreateFixedSlot(Loc.Eft("Holster").ToUpperInvariant(), EquipmentSlot.Holster, 232f, -296f, 2, 2, gearContent);

            // Row 4 (y = -402): НА СПИНЕ (4x2), НОЖНЫ (2x2)
            CreateFixedSlot(Loc.Eft("On back", "НА СПИНЕ", "ON BACK").ToUpperInvariant(), EquipmentSlot.SecondPrimaryWeapon, 8f, -402f, 4, 2, gearContent);
            CreateFixedSlot(Loc.Eft("Scabbard").ToUpperInvariant(), EquipmentSlot.Scabbard, 232f, -402f, 2, 2, gearContent);

            // Active Health Buffs & Debuffs Strip below weapons
            var effStrip = FastMenuWidgets.CreateRect("HealthEffectsStrip", gearContent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Color.clear);
            var esrt = effStrip.GetComponent<RectTransform>();
            esrt.pivot = new Vector2(0f, 1f);
            esrt.anchoredPosition = new Vector2(8f, -510f);
            esrt.sizeDelta = new Vector2(326f, 44f);
            effStrip.GetComponent<Image>().raycastTarget = false;
            var eshlg = effStrip.AddComponent<HorizontalLayoutGroup>();
            eshlg.spacing = 4f;
            eshlg.childControlWidth = false;
            eshlg.childControlHeight = false;
            eshlg.childForceExpandWidth = false;
            eshlg.childForceExpandHeight = false;
            eshlg.childAlignment = TextAnchor.UpperLeft;
            _effectsStripHost = effStrip.transform;

            // Bottom Stats Bar (Weight / Health / Hydration / Energy) across full width
            var statsPanel = FastMenuWidgets.CreatePanel("BottomStats", parent,
                new Vector2(0.005f, 0.01f), new Vector2(0.995f, 0.055f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);
            _statsText = FastMenuWidgets.CreateText(statsPanel.transform, _font, "", 12.5f,
                new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            // Right containers start cleanly after 346px left area (no overlap, no divider!)
            var rightPanel = FastMenuWidgets.CreateRect("RightContainers", pageBg.transform,
                Vector2.zero, Vector2.one, Color.clear);
            var rprt = rightPanel.GetComponent<RectTransform>();
            rprt.offsetMin = new Vector2(348f, 2f);
            rprt.offsetMax = new Vector2(-2f, -2f);
            var (csSr, content) = FastMenuWidgets.CreateVerticalScroll(rightPanel.transform, "ContainersScroll", allowBoxSelectDrag: true);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            _rightContainersContent = content;

            var hsbGo = new GameObject("ContainersHScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            hsbGo.transform.SetParent(csSr.transform, false);
            var hsbrt = hsbGo.GetComponent<RectTransform>();
            hsbrt.anchorMin = new Vector2(0f, 0f);
            hsbrt.anchorMax = new Vector2(1f, 0f);
            hsbrt.pivot = new Vector2(0.5f, 0f);
            hsbrt.offsetMin = new Vector2(0f, 0f);
            hsbrt.offsetMax = new Vector2(-12f, 10f);
            hsbGo.GetComponent<Image>().color = new Color(0.06f, 0.065f, 0.07f, 1f);

            var hSlide = new GameObject("SlidingArea", typeof(RectTransform));
            hSlide.transform.SetParent(hsbGo.transform, false);
            var hslrt = hSlide.GetComponent<RectTransform>();
            hslrt.anchorMin = Vector2.zero;
            hslrt.anchorMax = Vector2.one;
            hslrt.offsetMin = new Vector2(2f, 1f);
            hslrt.offsetMax = new Vector2(-2f, -1f);

            var hHandle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            hHandle.transform.SetParent(hSlide.transform, false);
            var hhrt = hHandle.GetComponent<RectTransform>();
            hhrt.anchorMin = Vector2.zero;
            hhrt.anchorMax = Vector2.one;
            hhrt.offsetMin = Vector2.zero;
            hhrt.offsetMax = Vector2.zero;
            var hhimg = hHandle.GetComponent<Image>();
            hhimg.color = new Color(0.42f, 0.40f, 0.32f, 0.95f);

            var hsb = hsbGo.GetComponent<Scrollbar>();
            hsb.direction = Scrollbar.Direction.LeftToRight;
            hsb.targetGraphic = hhimg;
            hsb.handleRect = hhrt;

            csSr.horizontal = true;
            csSr.horizontalScrollbar = hsb;
            csSr.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 6f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            var csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private void CreateHpBar(EBodyPart part, string label, float x, float y, float w, Transform parent)
        {
            var hpBg = FastMenuWidgets.CreatePanel($"HpBar_{part}", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Color(0.07f, 0.08f, 0.09f, 1f), FastMenuWidgets.BorderOlive);
            var hrt = hpBg.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0f, 1f);
            hrt.anchoredPosition = new Vector2(x, y);
            hrt.sizeDelta = new Vector2(w, 16f);

            var fillGo = FastMenuWidgets.CreateRect("Fill", hpBg.transform,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Color(0.28f, 0.62f, 0.25f, 0.75f));
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.raycastTarget = false;

            var lbl = FastMenuWidgets.CreateText(hpBg.transform, _font, label, 12f,
                new Vector2(0.04f, 0f), new Vector2(0.96f, 1f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            _hpBars[part] = (fillImg, lbl);
            FastMenuWidgets.AttachBodyPartEffectBadges(hpBg.transform, _font, _healthController, part);

            var capturedPart = part;
            hpBg.AddComponent<CustomDropZone>().OnDropAction = _ =>
            {
                if (CustomDragState.IsScavSelected) return;
                if (CustomDragState.DraggedItem is EFT.InventoryLogic.Meds med && _healthController != null &&
                    _healthController.CanApplyItem(med, capturedPart))
                {
                    CustomDragState.EndDrag();
                    if (_healthController.ApplyItem(med, capturedPart, null))
                    {
                        Refresh();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                }
            };
        }

        private void CreateFixedSlot(string title, EquipmentSlot slotType, float x, float y, int cellsW, int cellsH, Transform parent)
        {
            float w = cellsW * CellSize;
            float h = cellsH * CellSize;

            var box = FastMenuWidgets.CreatePanel($"Slot_{slotType}", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var brt = box.GetComponent<RectTransform>();
            brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(x, y);
            brt.sizeDelta = new Vector2(w, h);

            var backGo = FastMenuWidgets.CreateRect("SlotBackIcon", box.transform,
                new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.84f), new Color(1f, 1f, 1f, 0.36f));
            var bImg = backGo.GetComponent<Image>();
            bImg.preserveAspect = true;
            bImg.raycastTarget = false;
            var backSprite = FastMenuWidgets.GetEquipmentSlotBackSprite(slotType, _invController?.Inventory?.Equipment?.GetSlot(slotType)?.Name);
            if (backSprite != null)
            {
                bImg.sprite = backSprite;
                backGo.SetActive(true);
            }
            else
            {
                backGo.SetActive(false);
            }
            _slotBackIcons[slotType] = bImg;

            FastMenuWidgets.CreateText(box.transform, _font, title, 12f,
                new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.98f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);

            var itemHost = FastMenuWidgets.CreateRect("ItemHost", box.transform,
                new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.80f), Color.clear);
            _slotHosts[slotType] = itemHost.transform;

            if (slotType != EquipmentSlot.Dogtag)
            {
                box.AddComponent<CustomDropZone>().OnDropAction = _ => TryEquipDragged(slotType);
                var sh = box.AddComponent<CustomSlotDragHighlight>();
                sh.SlotGetter = () => _invController?.Inventory?.Equipment?.GetSlot(slotType);
                sh.InvControllerGetter = () => _invController;
                sh.CanHighlight = () => !CustomDragState.IsScavSelected;
                sh.TargetBg = box.GetComponent<Image>();
                sh.TargetOutline = box.GetComponent<Outline>();
                sh.NormalColor = FastMenuWidgets.SlotBg;
                sh.NormalBorderColor = FastMenuWidgets.BorderOlive;
            }

            // Empty slot click -> open quick buy / builds popup
            if (slotType != EquipmentSlot.Dogtag)
            {
                var slotBtn = box.AddComponent<Button>();
                slotBtn.transition = Selectable.Transition.None;
                slotBtn.onClick.AddListener(() =>
                {
                    if (CustomDragState.IsScavSelected) return;
                    if (CustomDragState.DraggedItem != null || CustomDragState.DraggedTraderItem != null) return;
                    var slot = _invController?.Inventory?.Equipment?.GetSlot(slotType);
                    if (slot != null && slot.ContainedItem == null)
                    {
                        CustomMedicineWindow.OpenSlot(slotType, slot, _invController!, _canvasRoot, _font, _profile, Refresh);
                    }
                });

                // Swap / Re-equip button in top-right corner when slot is occupied
                var swapBtn = FastMenuWidgets.CreateButton(box.transform, _font, "↻", 12f,
                    new Color(0.16f, 0.17f, 0.19f, 0.92f), FastMenuWidgets.TextGold, () =>
                    {
                        if (CustomDragState.IsScavSelected) return;
                        var slot = _invController?.Inventory?.Equipment?.GetSlot(slotType);
                        if (slot != null)
                            CustomMedicineWindow.OpenSlot(slotType, slot, _invController!, _canvasRoot, _font, _profile, Refresh);
                    });
                var swrt = swapBtn.GetComponent<RectTransform>();
                swrt.anchorMin = new Vector2(1f, 1f);
                swrt.anchorMax = new Vector2(1f, 1f);
                swrt.pivot = new Vector2(1f, 1f);
                swrt.anchoredPosition = new Vector2(-2f, -2f);
                swrt.sizeDelta = new Vector2(20f, 18f);
                swapBtn.gameObject.SetActive(false);
                _swapBtns[slotType] = swapBtn;
            }
        }

        internal System.Threading.Tasks.Task DevDumpContainersToStashAsync() => UnloadContainersToStashAsync();
        internal System.Threading.Tasks.Task DevQuickEquipAsync() => QuickAssembleBestLoadoutAsync();

        private async System.Threading.Tasks.Task UnloadContainersToStashAsync()
        {
            var stash = _invController?.Inventory?.Stash;
            var equip = _invController?.Inventory?.Equipment;
            if (_invController == null || stash == null || equip == null) return;

            var slots = new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack };
            var toMove = new List<Item>();
            foreach (var st in slots)
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci && ci.Grids != null)
                {
                    foreach (var g in ci.Grids)
                        toMove.AddRange(g.Items);
                }
            }
            if (toMove.Count == 0) return;

            CustomDragState.SuppressCharRefresh = true;
            try
            {
                var sortGrid = _invController.Inventory?.SortingTable?.Grid;
                var stashGrid = stash.Grid;
                var movedToSort = new List<Item>();

                // 1. Сначала всё сбрасываем в сортировочный стол без лишних проверок
                if (sortGrid != null)
                {
                    foreach (var it in toMove)
                    {
                        if (it == null) continue;
                        if (!sortGrid.TryFindLocationForItem(it, out var sortAddr)) continue;
                        var mvSort = ItemManipulator.Move(it, sortAddr, _invController, true);
                        if (mvSort.Succeeded)
                        {
                            var tx = await _invController.TryRunNetworkTransaction(mvSort, null);
                            if (tx.Succeed) movedToSort.Add(it);
                        }
                    }

                    // 2. Из сортировочного стола переносим в схрон; что не влезло — остаётся в сортировочном столе
                    if (stashGrid != null)
                    {
                        foreach (var it in movedToSort)
                        {
                            if (it == null || it.Parent?.Container != sortGrid) continue;
                            if (!stashGrid.TryFindLocationForItem(it, out var stashAddr)) continue;
                            var mvStash = ItemManipulator.Move(it, stashAddr, _invController, true);
                            if (mvStash.Succeeded)
                                await _invController.TryRunNetworkTransaction(mvStash, null);
                        }
                    }
                }
                else if (stashGrid != null)
                {
                    foreach (var it in toMove)
                    {
                        if (it == null) continue;
                        if (!stashGrid.TryFindLocationForItem(it, out var stashAddr)) continue;
                        var mvStash = ItemManipulator.Move(it, stashAddr, _invController, true);
                        if (mvStash.Succeeded)
                            await _invController.TryRunNetworkTransaction(mvStash, null);
                    }
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private sealed class WeaponBuildNode
        {
            public string TplId = "";
            public Dictionary<string, WeaponBuildNode> Slots = new();
        }

        private sealed class SavedGridItem
        {
            public string ContainerSlot = "";
            public string GridId = "";
            public int X;
            public int Y;
            public bool Vertical;
            public string TplId = "";
            public int Count = 1;
        }

        private sealed class RaidLoadoutSnapshot
        {
            public Dictionary<string, string> Slots = new();
            public Dictionary<string, int> ContainerItems = new();
            public Dictionary<string, WeaponBuildNode> WeaponTrees = new();
            public Dictionary<string, string> SpecialSlots = new();
            public List<SavedGridItem> ExactContainerItems = new();
        }

        private static readonly EquipmentSlot[] SavedSlots =
        {
            EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear,
            EquipmentSlot.ArmorVest, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer,
            EquipmentSlot.ArmBand, EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon,
            EquipmentSlot.Holster, EquipmentSlot.Scabbard
        };

        private static bool IsLooseStashAmmo(Ammo? a)
        {
            if (a == null || a.StackObjectsCount <= 0 || a.Parent?.Container == null) return false;
            var p = a.Parent.Container.ParentItem;
            return p is not AmmoBox && p is not Magazine && p is not Weapon;
        }

        private async System.Threading.Tasks.Task<Ammo?> FindOrUnpackBestAmmoAsync(
            Func<IEnumerable<Item>> getPool,
            string normCaliber,
            Magazine? compatMag,
            Slot? chamberSlot,
            HashSet<string> failedIds,
            HashSet<string> failedBoxIds)
        {
            if (_invController == null) return null;
            bool Matches(Ammo a) =>
                string.Equals(NormalizeCaliber(a.Caliber), normCaliber, StringComparison.OrdinalIgnoreCase) &&
                (compatMag == null || compatMag.CheckCompatibility(a)) &&
                (chamberSlot == null || chamberSlot.CanAccept(a));

            Ammo? FindBestLoose() => getPool()
                .OfType<Ammo>()
                .Where(a => !failedIds.Contains(a.Id) && IsLooseStashAmmo(a) && Matches(a))
                .OrderByDescending(a => a.PenetrationPower)
                .ThenByDescending(a => a.StackObjectsCount)
                .FirstOrDefault();

            var bestLoose = FindBestLoose();
            var bestBox = getPool()
                .OfType<AmmoBox>()
                .Where(ab => !failedBoxIds.Contains(ab.Id) && ab.Count > 0 &&
                             ab.Cartridges?.Items?.FirstOrDefault() is Ammo ba && Matches(ba))
                .OrderByDescending(ab => ((Ammo)ab.Cartridges!.Items!.First()).PenetrationPower)
                .FirstOrDefault();

            if (bestBox != null)
            {
                int boxPen = ((Ammo)bestBox.Cartridges!.Items!.First()).PenetrationPower;
                if (bestLoose == null || boxPen > bestLoose.PenetrationPower)
                {
                    failedBoxIds.Add(bestBox.Id);
                    await FastMenuWidgets.UnpackAmmoBoxAsync(_invController, bestBox);
                    bestLoose = FindBestLoose();
                }
            }
            if (bestLoose != null) return bestLoose;

            // 2. Патроны внутри магазинов в схроне (не заблокированных)
            var bestInStashMag = getPool()
                .OfType<Ammo>()
                .Where(a => !failedIds.Contains(a.Id) && a.StackObjectsCount > 0 &&
                            a.Parent?.Container?.ParentItem is Magazine srcMag &&
                            srcMag != compatMag &&
                            !CustomDragState.IsItemLockedOrInLockedContainer(a) &&
                            Matches(a))
                .OrderByDescending(a => a.PenetrationPower)
                .ThenByDescending(a => a.StackObjectsCount)
                .FirstOrDefault();
            if (bestInStashMag != null) return bestInStashMag;

            // 3. Свободные патроны в инвентаре игрока (НИКОГДА не из магазинов в инвентаре игрока)
            var equip = _invController.Inventory?.Equipment;
            if (equip != null)
            {
                var bestInEquip = equip.GetAllItems()
                    .OfType<Ammo>()
                    .Where(a => !failedIds.Contains(a.Id) && a.StackObjectsCount > 0 &&
                                a.Parent?.Container != null &&
                                a.Parent.Container.ParentItem is not Magazine &&
                                !CustomDragState.IsItemLockedOrInLockedContainer(a) &&
                                Matches(a))
                    .OrderByDescending(a => a.PenetrationPower)
                    .ThenByDescending(a => a.StackObjectsCount)
                    .FirstOrDefault();
                if (bestInEquip != null) return bestInEquip;
            }
            return null;
        }

        private static string GetLoadoutPath(Profile? profile) =>
            System.IO.Path.Combine(BepInEx.Paths.ConfigPath, $"FastMenu_LastLoadout_{profile?.Id ?? "default"}.json");

        private sealed class GearPresetEntry
        {
            public string Name = "";
            public RaidLoadoutSnapshot Snapshot = new();
        }

        private static string GetGearPresetsPath(Profile? profile) =>
            System.IO.Path.Combine(BepInEx.Paths.ConfigPath, $"FastMenu_GearPresets_{profile?.Id ?? "default"}.json");

        private static List<GearPresetEntry> LoadGearPresets(Profile? profile)
        {
            try
            {
                string path = GetGearPresetsPath(profile);
                if (!System.IO.File.Exists(path)) return new List<GearPresetEntry>();
                return Newtonsoft.Json.JsonConvert.DeserializeObject<List<GearPresetEntry>>(System.IO.File.ReadAllText(path))
                    ?? new List<GearPresetEntry>();
            }
            catch { return new List<GearPresetEntry>(); }
        }

        private static void SaveGearPresets(Profile? profile, List<GearPresetEntry> presets)
        {
            try
            {
                System.IO.File.WriteAllText(GetGearPresetsPath(profile), Newtonsoft.Json.JsonConvert.SerializeObject(presets));
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] SaveGearPresets error: {ex.Message}");
            }
        }

        private static WeaponBuildNode CaptureWeaponTree(Item item)
        {
            var node = new WeaponBuildNode { TplId = item.StringTemplateId };
            if (item is CompoundItem ci && ci.Slots != null)
            {
                foreach (var sl in ci.Slots)
                {
                    if (sl == null || sl.Locked || sl.ContainedItem == null || sl.ContainedItem is Ammo) continue;
                    node.Slots[sl.ID] = CaptureWeaponTree(sl.ContainedItem);
                }
            }
            return node;
        }

        private static bool MatchesWeaponTree(Item? candidate, WeaponBuildNode? tree)
        {
            if (candidate == null || tree == null) return false;
            if (candidate.StringTemplateId != tree.TplId) return false;
            if (tree.Slots.Count == 0) return candidate is not CompoundItem c0 || c0.Slots == null || c0.Slots.All(s => s == null || s.Locked || s.ContainedItem == null || s.ContainedItem is Ammo);
            if (candidate is not CompoundItem ci || ci.Slots == null) return false;
            foreach (var sl in ci.Slots)
            {
                if (sl == null || sl.Locked) continue;
                var sub = sl.ContainedItem;
                if (sub is Ammo) continue;
                bool want = tree.Slots.TryGetValue(sl.ID, out var subTree);
                if (!want && sub != null) return false;
                if (want && !MatchesWeaponTree(sub, subTree)) return false;
            }
            foreach (var kv in tree.Slots)
            {
                var sl = ci.Slots.FirstOrDefault(s => s != null && s.ID == kv.Key);
                if (sl == null || !MatchesWeaponTree(sl.ContainedItem, kv.Value)) return false;
            }
            return true;
        }

        private static void CollectMissingWeaponParts(WeaponBuildNode node, List<Item> availableItems, HashSet<string> usedIds, Dictionary<string, int> missingCounts, bool skipRoot = false)
        {
            if (!skipRoot)
            {
                var found = availableItems.FirstOrDefault(i => i.StringTemplateId == node.TplId && !usedIds.Contains(i.Id));
                if (found != null) usedIds.Add(found.Id);
                else missingCounts[node.TplId] = missingCounts.TryGetValue(node.TplId, out int c) ? c + 1 : 1;
            }

            foreach (var sub in node.Slots.Values)
                CollectMissingWeaponParts(sub, availableItems, usedIds, missingCounts, skipRoot: false);
        }

        private async System.Threading.Tasks.Task<Weapon?> AssembleWeaponFromTreeAsync(WeaponBuildNode tree, EFT.InventoryLogic.Grid stashGrid, Weapon? existingWeapon = null)
        {
            var stash = _invController?.Inventory?.Stash;
            if (_invController == null || stash == null) return null;
            var used = new HashSet<string>();

            async System.Threading.Tasks.Task DetachSubAsync(Item item)
            {
                if (item is not CompoundItem ci || ci.Slots == null) return;
                foreach (var sl in ci.Slots)
                {
                    if (sl == null || sl.Locked || sl.ContainedItem == null) continue;
                    var sub = sl.ContainedItem;
                    await DetachSubAsync(sub);
                    var free = stashGrid.FindFreeSpace(sub);
                    if (free == null) continue;
                    var mv = ItemManipulator.Move(sub, stashGrid.CreateItemAddress(free), _invController, true);
                    if (mv.Succeeded) await _invController.TryRunNetworkTransaction(mv, null);
                }
            }

            async System.Threading.Tasks.Task<Item?> TakePartAsync(string tplId)
            {
                var it = stash.GetAllItems().FirstOrDefault(x => x != null && x != stash && x.StringTemplateId == tplId && !used.Contains(x.Id));
                if (it != null)
                {
                    used.Add(it.Id);
                    await DetachSubAsync(it);
                }
                return it;
            }

            Weapon? root = (existingWeapon != null && existingWeapon.StringTemplateId == tree.TplId)
                ? existingWeapon
                : await TakePartAsync(tree.TplId) as Weapon;
            if (root == null) return null;

            // Переносим основу оружия на сортировочный стол (если она не в слоте персонажа), чтобы при сборке хватало места вправо и вниз
            var sortGrid = _invController.Inventory?.SortingTable?.Grid;
            if (existingWeapon == null && sortGrid != null && root.Parent?.Container != sortGrid)
            {
                var sortLoc = sortGrid.FindFreeSpace(root);
                if (sortLoc != null)
                {
                    var mvSort = ItemManipulator.Move(root, sortGrid.CreateItemAddress(sortLoc), _invController, true);
                    if (mvSort.Succeeded) await _invController.TryRunNetworkTransaction(mvSort, null);
                }
                await DetachSubAsync(root);
            }

            async System.Threading.Tasks.Task AttachChildrenAsync(CompoundItem parent, WeaponBuildNode parentNode)
            {
                if (parent.Slots == null) return;
                foreach (var kv in parentNode.Slots)
                {
                    var sl = parent.Slots.FirstOrDefault(s => s != null && s.ID == kv.Key);
                    if (sl == null || sl.Locked) continue;
                    if (sl.ContainedItem != null)
                    {
                        if (sl.ContainedItem.StringTemplateId == kv.Value.TplId && sl.ContainedItem is CompoundItem exSub)
                            await AttachChildrenAsync(exSub, kv.Value);
                        continue;
                    }
                    var mod = await TakePartAsync(kv.Value.TplId);
                    if (mod == null || !sl.CanAccept(mod)) continue;
                    var mv = ItemManipulator.Move(mod, sl.CreateItemAddress(), _invController, true);
                    if (mv.Succeeded)
                    {
                        await _invController.TryRunNetworkTransaction(mv, null);
                        if (mod is CompoundItem subCi)
                            await AttachChildrenAsync(subCi, kv.Value);
                    }
                }
            }

            for (int pass = 0; pass < 3; pass++)
                await AttachChildrenAsync(root, tree);
            return root;
        }

        private static RaidLoadoutSnapshot CaptureCurrentSnapshot(InventoryEquipment equip)
        {
            var snap = new RaidLoadoutSnapshot();
            foreach (var st in SavedSlots)
            {
                var it = equip.GetSlot(st)?.ContainedItem;
                if (it != null)
                {
                    snap.Slots[st.ToString()] = it.StringTemplateId;
                    if (st == EquipmentSlot.FirstPrimaryWeapon || st == EquipmentSlot.SecondPrimaryWeapon || st == EquipmentSlot.Holster)
                        snap.WeaponTrees[st.ToString()] = CaptureWeaponTree(it);
                }
            }
            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci)
                {
                    if (st == EquipmentSlot.Pockets && ci.Slots != null)
                    {
                        foreach (var sp in ci.Slots)
                        {
                            if (sp?.ContainedItem != null)
                                snap.SpecialSlots[sp.ID] = sp.ContainedItem.StringTemplateId;
                        }
                    }
                    if (ci.Grids != null)
                    {
                        foreach (var g in ci.Grids)
                        {
                            if (g == null) continue;
                            foreach (var kv in g.ItemCollection)
                            {
                                var it = kv.Key;
                                var loc = kv.Value;
                                if (it == null) continue;
                                string tpl = it.StringTemplateId;
                                snap.ContainerItems[tpl] = snap.ContainerItems.TryGetValue(tpl, out int c) ? c + 1 : 1;
                                snap.ExactContainerItems.Add(new SavedGridItem
                                {
                                    ContainerSlot = st.ToString(),
                                    GridId = g.ID,
                                    X = loc.x,
                                    Y = loc.y,
                                    Vertical = loc.r == ItemRotation.Vertical,
                                    TplId = tpl,
                                    Count = Math.Max(1, it.StackObjectsCount)
                                });
                            }
                        }
                    }
                }
            }
            return snap;
        }

        public static void SaveRaidLoadout(InventoryController? invController, Profile? profile)
        {
            var equip = invController?.Inventory?.Equipment;
            if (equip == null) return;
            var snap = CaptureCurrentSnapshot(equip);
            try
            {
                System.IO.File.WriteAllText(GetLoadoutPath(profile), Newtonsoft.Json.JsonConvert.SerializeObject(snap));
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] SaveRaidLoadout error: {ex.Message}");
            }
        }

        private void ShowInsurerPopup()
        {
            if (_insurerPopup != null) { Destroy(_insurerPopup); _insurerPopup = null; return; }
            var insurers = CustomDragState.TradingSession?.Insurers?.Where(t => t != null).ToList();
            if (insurers == null || insurers.Count == 0) return;

            var backdrop = FastMenuWidgets.CreateRect("InsurerDropdownBackdrop", _canvasRoot,
                Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.01f));
            var bBtn = backdrop.AddComponent<Button>();
            bBtn.transition = Selectable.Transition.None;
            bBtn.onClick.AddListener(() => { if (_insurerPopup != null) { Destroy(_insurerPopup); _insurerPopup = null; } });
            _insurerPopup = backdrop;

            var panel = FastMenuWidgets.CreatePanel("InsurerDropdown", backdrop.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.06f, 0.065f, 0.075f, 0.99f), FastMenuWidgets.BorderOlive);
            var prt = panel.GetComponent<RectTransform>();
            float rowH = 28f;
            float dropW = _insurerBtnRt != null ? Math.Max(110f, _insurerBtnRt.rect.width) : 130f;
            float dropH = insurers.Count * (rowH + 4f) + 4f;
            prt.pivot = new Vector2(0f, 1f);
            prt.sizeDelta = new Vector2(dropW, dropH);
            if (_insurerBtnRt != null)
            {
                var corners = new Vector3[4];
                _insurerBtnRt.GetWorldCorners(corners);
                prt.position = corners[0] + new Vector3(0f, -2f, 0f);
            }
            var vlg = panel.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 4f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            foreach (var tr in insurers)
            {
                var captured = tr;
                bool active = captured.Id == _selectedInsurerId;
                string trName = Loc.TraderName(captured);
                FastMenuWidgets.CreateButton(panel.transform, _font, trName, 12f,
                    active ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        _selectedInsurerId = captured.Id;
                        if (_insurerBtnTxt != null) _insurerBtnTxt.text = $"{trName} ▼";
                        if (_insurerPopup != null) { Destroy(_insurerPopup); _insurerPopup = null; }
                        UpdateGearWarnings();
                    });
            }
        }

        private List<EFT.Trading.Trader> GetRepairers()
        {
            var list = CustomDragState.EftSession?.Repairers?.Where(t => t != null).ToList()
                       ?? CustomDragState.EftSession?.RepairController?.TraderRepairers?.Where(t => t != null).ToList()
                       ?? new List<EFT.Trading.Trader>();
            return list;
        }

        private EFT.Trading.Trader? GetSelectedRepairer()
        {
            var reps = GetRepairers();
            if (reps.Count == 0) return null;
            return reps.FirstOrDefault(t => string.Equals(t.Id, CustomDragState.SelectedRepairerId, StringComparison.OrdinalIgnoreCase))
                   ?? reps[0];
        }

        private static void LoadSavedRepairerSelection(string? profileId)
        {
            if (string.IsNullOrEmpty(profileId)) return;
            if (PlayerPrefs.HasKey($"MIT_RepUseKits_{profileId}"))
                CustomDragState.UseRepairKits = PlayerPrefs.GetInt($"MIT_RepUseKits_{profileId}", 0) == 1;
            string savedId = PlayerPrefs.GetString($"MIT_RepId_{profileId}", "");
            if (!string.IsNullOrEmpty(savedId))
                CustomDragState.SelectedRepairerId = savedId;
        }

        private static void SaveRepairerSelection(string? profileId)
        {
            if (string.IsNullOrEmpty(profileId)) return;
            PlayerPrefs.SetInt($"MIT_RepUseKits_{profileId}", CustomDragState.UseRepairKits ? 1 : 0);
            PlayerPrefs.SetString($"MIT_RepId_{profileId}", CustomDragState.SelectedRepairerId ?? "");
            PlayerPrefs.Save();
        }

        private void UpdateRepairerButtonText()
        {
            if (_repairerBtnTxt == null) return;
            if (CustomDragState.UseRepairKits)
            {
                var kits = _invController?.Inventory?.Stash?.GetAllItems()
                    .OfType<EFT.InventoryLogic.RepairKit>()
                    .Where(k => k != null && !FastMenuWidgets.IsRepairMaxDurabilityKit(k) &&
                                (k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f) > 0.05f)
                    .ToList() ?? new List<EFT.InventoryLogic.RepairKit>();
                float weaponKitRes = kits
                    .Where(k => k.RepairStrategyTypes != null &&
                                (k.RepairStrategyTypes.Contains(EFT.ERepairStrategyType.Firearms) ||
                                 k.RepairStrategyTypes.Contains(EFT.ERepairStrategyType.MeleeWeapon)))
                    .Sum(k => k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f);
                float armorKitRes = kits
                    .Where(k => k.RepairStrategyTypes != null && k.RepairStrategyTypes.Contains(EFT.ERepairStrategyType.Armor))
                    .Sum(k => k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f);
                _repairerBtnTxt.fontSize = 12f;
                _repairerBtnTxt.lineSpacing = 0f;
                _repairerBtnTxt.enableWordWrapping = false;
                _repairerBtnTxt.text = $"W:{weaponKitRes:0} A:{armorKitRes:0} ▼";
            }
            else
            {
                _repairerBtnTxt.fontSize = 12f;
                _repairerBtnTxt.lineSpacing = 0f;
                var selRep = GetSelectedRepairer();
                string repName = selRep != null ? Loc.TraderName(selRep) : Loc.Eft("54cb50c76803fa8b248b4571 Nickname");
                _repairerBtnTxt.text = $"{repName} ▼";
            }
        }

        private void ShowRepairerPopup()
        {
            if (_repairerPopup != null) { Destroy(_repairerPopup); _repairerPopup = null; return; }
            var reps = GetRepairers();
            var kits = _invController?.Inventory?.Stash?.GetAllItems()
                .OfType<EFT.InventoryLogic.RepairKit>()
                .Where(k => k != null && !FastMenuWidgets.IsRepairMaxDurabilityKit(k) &&
                            (k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f) > 0.05f)
                .ToList() ?? new List<EFT.InventoryLogic.RepairKit>();
            if (reps.Count == 0 && kits.Count == 0) return;

            var backdrop = FastMenuWidgets.CreateRect("RepairerDropdownBackdrop", _canvasRoot,
                Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.01f));
            var bBtn = backdrop.AddComponent<Button>();
            bBtn.transition = Selectable.Transition.None;
            bBtn.onClick.AddListener(() => { if (_repairerPopup != null) { Destroy(_repairerPopup); _repairerPopup = null; } });
            _repairerPopup = backdrop;

            bool hasKitsRow = kits.Count > 0;
            var panel = FastMenuWidgets.CreatePanel("RepairerDropdown", backdrop.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.06f, 0.065f, 0.075f, 0.99f), FastMenuWidgets.BorderOlive);
            var prt = panel.GetComponent<RectTransform>();
            float rowH = 28f;
            float kitsRowH = 40f;
            float baseW = _repairerBtnRt != null ? Math.Max(110f, _repairerBtnRt.rect.width) : 130f;
            float dropW = hasKitsRow ? Math.Max(baseW, 185f) : baseW;
            float dropH = Math.Min(340f, reps.Count * (rowH + 4f) + (hasKitsRow ? kitsRowH + 4f : 0f) + 4f);
            prt.pivot = new Vector2(0f, 1f);
            prt.sizeDelta = new Vector2(dropW, dropH);
            if (_repairerBtnRt != null)
            {
                var corners = new Vector3[4];
                _repairerBtnRt.GetWorldCorners(corners);
                prt.position = corners[0] + new Vector3(0f, -2f, 0f);
            }
            var vlg = panel.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 4f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            foreach (var tr in reps)
            {
                var captured = tr;
                bool active = !CustomDragState.UseRepairKits &&
                              (string.Equals(captured.Id, CustomDragState.SelectedRepairerId, StringComparison.OrdinalIgnoreCase)
                               || (string.IsNullOrEmpty(CustomDragState.SelectedRepairerId) && captured == reps[0]));
                string trName = Loc.TraderName(captured);
                var btn = FastMenuWidgets.CreateButton(panel.transform, _font, trName, 12f,
                    active ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        CustomDragState.UseRepairKits = false;
                        CustomDragState.SelectedRepairerId = captured.Id;
                        SaveRepairerSelection(_profile?.Id);
                        UpdateRepairerButtonText();
                        if (_repairerPopup != null) { Destroy(_repairerPopup); _repairerPopup = null; }
                        UpdateGearWarnings();
                    });
                var ble = btn.gameObject.AddComponent<LayoutElement>();
                ble.preferredHeight = rowH;
                ble.minHeight = rowH;
            }

            if (hasKitsRow)
            {
                float weaponKitRes = kits
                    .Where(k => k.RepairStrategyTypes != null &&
                                (k.RepairStrategyTypes.Contains(EFT.ERepairStrategyType.Firearms) ||
                                 k.RepairStrategyTypes.Contains(EFT.ERepairStrategyType.MeleeWeapon)))
                    .Sum(k => k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f);
                float armorKitRes = kits
                    .Where(k => k.RepairStrategyTypes != null && k.RepairStrategyTypes.Contains(EFT.ERepairStrategyType.Armor))
                    .Sum(k => k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f);
                bool active = CustomDragState.UseRepairKits;
                string wKitName = Loc.TplShortName("5910968f86f77425cf569c32");
                string aKitName = Loc.TplShortName("591094e086f7747caa7bb2ef");
                string label = $"{wKitName}: {weaponKitRes:0}\n{aKitName}: {armorKitRes:0}";
                var kitsBtn = FastMenuWidgets.CreateButton(panel.transform, _font, label, 12f,
                    active ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        CustomDragState.UseRepairKits = true;
                        SaveRepairerSelection(_profile?.Id);
                        UpdateRepairerButtonText();
                        if (_repairerPopup != null) { Destroy(_repairerPopup); _repairerPopup = null; }
                        UpdateGearWarnings();
                    });
                var kle = kitsBtn.gameObject.AddComponent<LayoutElement>();
                kle.preferredHeight = kitsRowH;
                kle.minHeight = kitsRowH;
                var ktmp = kitsBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (ktmp != null)
                {
                    ktmp.enableWordWrapping = false;
                    ktmp.lineSpacing = -2f;
                }
            }
        }

        private void ShowSidePopup()
        {
            if (_sidePopup != null) { Destroy(_sidePopup); _sidePopup = null; return; }
            var backdrop = FastMenuWidgets.CreateRect("SideDropdownBackdrop", _canvasRoot,
                Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.01f));
            var bBtn = backdrop.AddComponent<Button>();
            bBtn.transition = Selectable.Transition.None;
            bBtn.onClick.AddListener(() =>
            {
                if (_sidePopup != null) { Destroy(_sidePopup); _sidePopup = null; }
                _popupScavBtnTxt = null;
            });
            _sidePopup = backdrop;

            var panel = FastMenuWidgets.CreatePanel("SideDropdown", backdrop.transform,
                Vector2.zero, Vector2.zero,
                new Color(0.06f, 0.065f, 0.075f, 0.99f), FastMenuWidgets.BorderOlive);
            var prt = panel.GetComponent<RectTransform>();
            prt.pivot = new Vector2(0f, 1f);
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.zero;
            if (_sideBtnRt != null)
            {
                var corners = new Vector3[4];
                _sideBtnRt.GetWorldCorners(corners);
                prt.position = corners[0];
            }
            else
            {
                prt.anchorMin = new Vector2(0.005f, 0.955f);
                prt.anchorMax = new Vector2(0.005f, 0.955f);
                prt.anchoredPosition = Vector2.zero;
            }
            var vlg = panel.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            panel.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var pmcBtn = FastMenuWidgets.CreateButton(panel.transform, _font, Loc.Eft("PMC", "ЧВК", "PMC").ToUpperInvariant(), 12f,
                !CustomDragState.IsScavSelected ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                !CustomDragState.IsScavSelected ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                {
                    CustomDragState.IsScavSelected = false;
                    if (_sideBtnTxt != null) _sideBtnTxt.text = $"{Loc.Eft("PMC", "ЧВК", "PMC").ToUpperInvariant()} ▼";
                    Destroy(_sidePopup); _sidePopup = null;
                    _popupScavBtnTxt = null;
                    Refresh();
                });
            pmcBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 25f;

            var scavProf = CustomDragState.ActiveScavProfile ?? CustomDragState.EftSession?.ProfileOfPet;
            bool scavLocked = IsScavOnCooldown(out double left);
            string scavNameUpper = Loc.Eft("Savage", "ДИКИЙ", "SCAV").ToUpperInvariant();
            string scavLbl = scavLocked
                ? $"{scavNameUpper} ({TimeSpan.FromSeconds(left):mm\\:ss})"
                : scavNameUpper;

            var scavBtn = FastMenuWidgets.CreateButton(panel.transform, _font, scavLbl, 12f,
                CustomDragState.IsScavSelected ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                scavLocked ? FastMenuWidgets.TextGold : (CustomDragState.IsScavSelected ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige), () =>
                {
                    CustomDragState.IsScavSelected = true;
                    if (_insureMode) ToggleInsureMode();
                    if (_sideBtnTxt != null)
                        _sideBtnTxt.text = IsScavOnCooldown(out double l) ? $"{scavNameUpper} ({TimeSpan.FromSeconds(l):mm\\:ss}) ▼" : $"{scavNameUpper} ▼";
                    Destroy(_sidePopup); _sidePopup = null;
                    _popupScavBtnTxt = null;
                    Refresh();
                });
            scavBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 25f;
            _popupScavBtnTxt = scavBtn.GetComponentInChildren<TextMeshProUGUI>();

            var pmcTxt = pmcBtn.GetComponentInChildren<TextMeshProUGUI>();
            float maxTextW = Math.Max(pmcTxt != null ? pmcTxt.preferredWidth : 50f, _popupScavBtnTxt != null ? _popupScavBtnTxt.preferredWidth : 80f);
            float minBtnW = _sideBtnRt != null ? _sideBtnRt.rect.width : 90f;
            prt.sizeDelta = new Vector2(Mathf.Max(minBtnW, maxTextW + 22f), 10f);
        }

        public static double GetScavCooldownSeconds(IEftSession? session)
        {
            double baseSec = 1200.0; // Vanilla EFT base Scav cooldown (20 min)
            double fenceMod = session?.Profile?.FenceInfo?.FenceLoyalty?.SavageCooldownModifier ?? 1.0;
            if (fenceMod <= 0.05) fenceMod = 1.0;
            double bonusPct = session?.Profile?.BonusController?.Calculate(EBonusType.ScavCooldownTimer, 0.0) ?? 0.0;
            double hideoutMod = Math.Max(0.1, 1.0 + bonusPct / 100.0);
            return Math.Max(60.0, baseSec * fenceMod * hideoutMod);
        }

        private static string ScavLockKey => $"FastMenu_ScavLock_{CustomDragState.EftSession?.Profile?.Id ?? "default"}";
        private static string ScavPostRaidKey => $"FastMenu_ScavPostRaid_{CustomDragState.EftSession?.Profile?.Id ?? "default"}";

        public static void SetScavPostRaidLoot(bool active)
        {
            CustomDragState.ScavPendingRegen = active;
            PlayerPrefs.SetInt(ScavPostRaidKey, active ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static bool HasScavPostRaidLoot()
        {
            if (CustomDragState.ScavPendingRegen) return true;
            if (PlayerPrefs.GetInt(ScavPostRaidKey, 0) == 1)
            {
                CustomDragState.ScavPendingRegen = true;
                return true;
            }
            return false;
        }

        public static void SaveScavLockTime(double lockTime)
        {
            if (lockTime <= 0) return;
            PlayerPrefs.SetString(ScavLockKey, lockTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }

        public static bool IsScavOnCooldown(out double remainingSeconds)
        {
            var scavProf = CustomDragState.ActiveScavProfile ?? CustomDragState.EftSession?.ProfileOfPet;
            double lockTime = scavProf?.Info?.SavageLockTime ?? 0.0;
            double nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (lockTime <= nowUnix && PlayerPrefs.HasKey(ScavLockKey))
            {
                if (double.TryParse(PlayerPrefs.GetString(ScavLockKey, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double saved) && saved > nowUnix)
                {
                    lockTime = saved;
                    if (scavProf?.Info != null) scavProf.Info.SavageLockTime = saved;
                }
            }
            remainingSeconds = Math.Max(0.0, lockTime - nowUnix);
            return remainingSeconds > 0.5;
        }

        private async System.Threading.Tasks.Task RegenerateScavAsync()
        {
            var session = CustomDragState.EftSession;
            if (session == null || _isRegeneratingScav) return;
            _isRegeneratingScav = true;
            try
            {
                SetScavPostRaidLoot(false);
                CustomDragState.ActiveScavProfile = null;
                PlayerPrefs.DeleteKey(ScavLockKey);
                PlayerPrefs.Save();
                await session.FinishScavSession();
                await session.GetProfiles();
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"RegenerateScavAsync error: {ex.Message}");
            }
            finally
            {
                _isRegeneratingScav = false;
            }
        }

        private async void DumpScavToStashAsync()
        {
            var stash = _invController?.Inventory?.Stash;
            var scavProf = CustomDragState.ActiveScavProfile ?? CustomDragState.EftSession?.ProfileOfPet;
            var scavEquip = scavProf?.Inventory?.Equipment;
            if (_invController == null || stash == null || scavEquip == null || _isRegeneratingScav) return;

            var transferSlots = new[]
            {
                EquipmentSlot.FirstPrimaryWeapon,
                EquipmentSlot.SecondPrimaryWeapon,
                EquipmentSlot.Holster,
                EquipmentSlot.Scabbard,
                EquipmentSlot.Headwear,
                EquipmentSlot.Earpiece,
                EquipmentSlot.FaceCover,
                EquipmentSlot.Eyewear,
                EquipmentSlot.ArmorVest,
                EquipmentSlot.TacticalVest,
                EquipmentSlot.Backpack,
                EquipmentSlot.ArmBand
            };

            var toMove = new List<Item>();
            foreach (var st in transferSlots)
            {
                var it = scavEquip.GetSlot(st)?.ContainedItem;
                if (it != null) toMove.Add(it);
            }
            if (scavEquip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem is CompoundItem pockets && pockets.Grids != null)
            {
                foreach (var g in pockets.Grids)
                    toMove.AddRange(g.Items);
            }

            CustomDragState.SuppressCharRefresh = true;
            bool allMoved = true;
            try
            {
                foreach (var it in toMove)
                {
                    if (it == null || it.Parent?.Container?.ParentItem == stash) continue;
                    bool moved = false;
                    var res = ItemManipulator.QuickFindAppropriatePlace(it, _invController, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, false);
                    if (res.Succeeded)
                    {
                        await _invController.TryRunNetworkTransaction(res, null);
                        moved = true;
                    }
                    else if (stash.Grid != null)
                    {
                        var free = stash.Grid.FindFreeSpace(it);
                        if (free != null)
                        {
                            var mv = ItemManipulator.Move(it, stash.Grid.CreateItemAddress(free), _invController, false);
                            if (mv.Succeeded)
                            {
                                await _invController.TryRunNetworkTransaction(mv, null);
                                moved = true;
                            }
                        }
                    }
                    if (!moved) allMoved = false;
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
            }

            if (!allMoved)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Недостаточно места в схроне для всех предметов Дикого!", "Not enough space in stash for all Scav items!"));
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
                return;
            }

            await RegenerateScavAsync();
        }

        private async void SellAllScavToFenceAsync()
        {
            var session = CustomDragState.EftSession;
            var scavProf = CustomDragState.ActiveScavProfile ?? session?.ProfileOfPet;
            var scavEquip = scavProf?.Inventory?.Equipment;
            var stash = _invController?.Inventory?.Stash;
            if (session == null || scavEquip == null || _isRegeneratingScav) return;

            var traders = session.Traders?.Where(t => t != null && (t.Info == null || t.Info.Unlocked)).ToList()
                          ?? new List<EFT.Trading.Trader>();
            foreach (var tr in traders)
            {
                if (tr.CurrentAssortment == null)
                {
                    try { await tr.RefreshAssortment(true, false); } catch { }
                }
            }

            // Collect nested items first (so containers are empty before selling/moving them)
            var toProcess = new List<Item>();
            void CollectRecursive(Item item)
            {
                if (item == null) return;
                if (item is CompoundItem ci && ci.Grids != null)
                {
                    foreach (var g in ci.Grids)
                    {
                        if (g == null) continue;
                        foreach (var sub in g.Items.ToList())
                            CollectRecursive(sub);
                    }
                }
                toProcess.Add(item);
            }

            foreach (var sl in scavEquip.AllSlots)
            {
                if (sl == null) continue;
                if (sl.ID == EquipmentSlot.Pockets.ToString())
                {
                    if (sl.ContainedItem is CompoundItem pockets && pockets.Grids != null)
                    {
                        foreach (var g in pockets.Grids)
                        {
                            if (g == null) continue;
                            foreach (var sub in g.Items.ToList())
                                CollectRecursive(sub);
                        }
                    }
                    continue;
                }
                if (sl.ContainedItem != null) CollectRecursive(sl.ContainedItem);
            }

            static double CurrencyMultiplier(string? tpl) => tpl switch
            {
                "5696686a4bdc2da3298b456a" => 145.0, // USD
                "569668774bdc2da2298b4568" => 160.0, // EUR
                _ => 1.0
            };

            var byTrader = new Dictionary<EFT.Trading.Trader, List<Item>>();
            var unsellable = new List<Item>();

            foreach (var it in toProcess)
            {
                if (it == null) continue;
                EFT.Trading.Trader? bestTrader = null;
                double bestValue = -1;
                foreach (var tr in traders)
                {
                    var assort = tr.CurrentAssortment;
                    if (assort == null || !assort.CanPrepareItemToSell(it)) continue;
                    var price = tr.GetUserItemPrice(it);
                    if (price == null || price.Value.Amount <= 0) continue;
                    double roubles = price.Value.Amount * CurrencyMultiplier(price.Value.CurrencyId);
                    if (roubles > bestValue)
                    {
                        bestValue = roubles;
                        bestTrader = tr;
                    }
                }
                if (bestTrader != null)
                {
                    if (!byTrader.TryGetValue(bestTrader, out var list))
                    {
                        list = new List<Item>();
                        byTrader[bestTrader] = list;
                    }
                    list.Add(it);
                }
                else
                {
                    unsellable.Add(it);
                }
            }

            // 1. Move each sellable item to player stash first (server requires items to be in player inventory),
            //    then sell to its highest-paying trader; stop with warning if stash is full.
            if (stash?.Grid == null || _invController == null)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Схрон недоступен для продажи предметов!", "Stash is unavailable for selling items!"));
                Refresh();
                return;
            }

            foreach (var kv in byTrader)
            {
                var assort = kv.Key.CurrentAssortment;
                if (assort == null) continue;
                var movedToStash = new List<Item>();
                foreach (var it in kv.Value)
                {
                    if (it.Parent == null) continue;
                    if (!stash.Grid.TryFindLocationForItem(it, out var stashAddr))
                    {
                        FastMenuUI.ShowBottomRightToast(Loc.T($"Нет места в схроне для {it.LocalizedShortName()}! Продажа остановлена.", $"No space in stash for {it.LocalizedShortName()}! Sale stopped."));
                        Refresh();
                        CustomDragState.OnRefreshRequested?.Invoke();
                        return;
                    }
                    var mv = ItemManipulator.Move(it, stashAddr, _invController, true);
                    if (!mv.Succeeded)
                    {
                        FastMenuUI.ShowBottomRightToast(Loc.T($"Нет места в схроне для {it.LocalizedShortName()}! Продажа остановлена.", $"No space in stash for {it.LocalizedShortName()}! Sale stopped."));
                        Refresh();
                        CustomDragState.OnRefreshRequested?.Invoke();
                        return;
                    }
                    await _invController.TryRunNetworkTransaction(mv, null);
                    movedToStash.Add(it);
                }

                bool anyPrepared = false;
                foreach (var it in movedToStash)
                {
                    if (it.Parent == null || !assort.CanPrepareItemToSell(it)) continue;
                    var loc = assort.SellingTableGrid?.FindFreeSpace(it);
                    if (loc == null && anyPrepared)
                    {
                        assort.Sell();
                        anyPrepared = false;
                        await System.Threading.Tasks.Task.Delay(350);
                        loc = assort.SellingTableGrid?.FindFreeSpace(it);
                    }
                    if (loc != null)
                    {
                        assort.PrepareToSell(it, loc);
                        anyPrepared = true;
                    }
                }
                if (anyPrepared)
                {
                    assort.Sell();
                    await System.Threading.Tasks.Task.Delay(350);
                }
            }

            // 2. Move unsellable items to player stash; stop with warning if stash is full
            if (unsellable.Count > 0)
            {
                if (stash?.Grid == null || _invController == null)
                {
                    FastMenuUI.ShowBottomRightToast(Loc.T("Схрон недоступен для переноса непродаваемых предметов!", "Stash is unavailable for moving unsellable items!"));
                    Refresh();
                    return;
                }
                foreach (var it in unsellable)
                {
                    if (it.Parent == null) continue;
                    if (!stash.Grid.TryFindLocationForItem(it, out var stashAddr))
                    {
                        FastMenuUI.ShowBottomRightToast(Loc.T($"Нет места в схроне для {it.LocalizedShortName()}! Продажа остановлена.", $"No space in stash for {it.LocalizedShortName()}! Sale stopped."));
                        Refresh();
                        CustomDragState.OnRefreshRequested?.Invoke();
                        return;
                    }
                    var mv = ItemManipulator.Move(it, stashAddr, _invController, true);
                    if (!mv.Succeeded)
                    {
                        FastMenuUI.ShowBottomRightToast(Loc.T($"Нет места в схроне для {it.LocalizedShortName()}! Продажа остановлена.", $"No space in stash for {it.LocalizedShortName()}! Sale stopped."));
                        Refresh();
                        CustomDragState.OnRefreshRequested?.Invoke();
                        return;
                    }
                    await _invController.TryRunNetworkTransaction(mv, null);
                }
            }

            await RegenerateScavAsync();
        }

        private void ToggleInsureMode()
        {
            _insureMode = !_insureMode;
            if (_insureMode && _repairMode) ToggleRepairMode();
            if (_insureModeBtn != null)
                _insureModeBtn.GetComponent<Image>().color = _insureMode ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
            CustomDragState.OnQuickInsureItem = _insureMode ? InsureSingleItem : null;
        }

        private void ToggleRepairMode()
        {
            _repairMode = !_repairMode;
            if (_repairMode && _insureMode) ToggleInsureMode();
            if (_repairModeBtn != null)
                _repairModeBtn.GetComponent<Image>().color = _repairMode ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
            CustomDragState.OnQuickRepairItem = _repairMode ? RepairSingleItem : null;
        }

        private async void RepairSingleItem(Item item)
        {
            if (item == null) return;
            var repTrader = GetSelectedRepairer();
            await RepairItemsListAsync(repTrader, new List<Item> { item });
        }

        private async void RepairAllEquippedAsync()
        {
            var repTrader = GetSelectedRepairer();
            var equip = _invController?.Inventory?.Equipment;
            if (equip == null) return;

            var items = new List<Item>();
            foreach (var st in new[]
            {
                EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
                EquipmentSlot.Scabbard, EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover,
                EquipmentSlot.Eyewear, EquipmentSlot.ArmBand, EquipmentSlot.ArmorVest,
                EquipmentSlot.TacticalVest, EquipmentSlot.Backpack
            })
            {
                var eqItem = equip.GetSlot(st)?.ContainedItem;
                if (eqItem != null) items.Add(eqItem);
            }
            await RepairItemsListAsync(repTrader, items, prioritizeStashKits: false);
        }

        private async System.Threading.Tasks.Task RepairItemsListAsync(EFT.Trading.Trader? repairer, List<Item> roots, bool prioritizeStashKits = false)
        {
            var rc = CustomDragState.EftSession?.RepairController;
            if (rc != null && !ReferenceEquals(_subscribedRepairCtrl, rc))
            {
                _subscribedRepairCtrl = rc;
                rc.OnSuccessfulRepairChangedEvent += () => { };
            }
            var toRepair = new List<(Item Item, RepairableComponent Rep)>();
            var seen = new HashSet<string>();
            foreach (var root in roots)
            {
                if (root == null) continue;
                var all = (root is CompoundItem ci) ? ci.GetAllItems().Where(x => x != null) : new[] { root };
                foreach (var it in all)
                {
                    if (!seen.Add(it.Id)) continue;
                    var rep = it.GetItemComponent<RepairableComponent>();
                    if (rep == null || rep.MaxDurability <= 0f) continue;
                    float diff = rep.MaxDurability - rep.Durability;
                    if (diff > 0.05f)
                        toRepair.Add((it, rep));
                }
            }
            if (toRepair.Count == 0)
            {
                FastMenuUI.ShowBottomRightToast(Loc.Eft("NothingToRepair"));
                return;
            }

            try
            {
                if (CustomDragState.EftSession != null)
                    await CustomDragState.EftSession.FlushOperationQueue();
            }
            catch { }

            bool useKits = prioritizeStashKits || CustomDragState.UseRepairKits;
            ModTrace.Log("REPAIR", $"Start roots={roots.Count}, toRepair={toRepair.Count}, useKits={useKits}, UseRepairKits={CustomDragState.UseRepairKits}, trader={repairer?.Id ?? "null"}");
            var fallbackForTrader = new List<(Item Item, RepairableComponent Rep)>();
            bool missingKitResource = false;

            if (useKits && rc != null && CustomDragState.EftSession != null)
            {
                foreach (var (it, rep) in toRepair)
                {
                    var prevBuff = it.GetItemComponent<BuffComponent>();
                    double prevBuffVal = prevBuff?.Value ?? -1;
                    var prevBuffType = prevBuff?.BuffType;

                    for (int pass = 0; pass < 4; pass++)
                    {
                        var matchingKits = _invController?.Inventory?.Stash?.GetAllItems()
                            .OfType<EFT.InventoryLogic.RepairKit>()
                            .Where(k => k != null && k.Parent?.Container != null &&
                                        !FastMenuWidgets.IsRepairMaxDurabilityKit(k) &&
                                        k.CanRepair(it) &&
                                        (k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f) > 0.05f)
                            .OrderBy(k => k.GetItemComponent<RepairKitComponent>()?.Resource ?? float.MaxValue)
                            .ToList() ?? new List<EFT.InventoryLogic.RepairKit>();
                        if (matchingKits.Count == 0)
                        {
                            missingKitResource = true;
                            if (pass == 0 && prioritizeStashKits && !CustomDragState.UseRepairKits) fallbackForTrader.Add((it, rep));
                            break;
                        }

                        RepairKitsCollection? kitCol = null;
                        try
                        {
                            kitCol = rc.CreateRepairKitsCollection(matchingKits[0]);
                            for (int ki = 1; ki < matchingKits.Count; ki++)
                                kitCol?.AddRepairKit(matchingKits[ki]);
                        }
                        catch { }
                        if (kitCol == null)
                        {
                            missingKitResource = true;
                            if (pass == 0 && prioritizeStashKits && !CustomDragState.UseRepairKits) fallbackForTrader.Add((it, rep));
                            break;
                        }

                        Vector2 deg = kitCol.GetDegradationValues(rep, it);
                        float maxTarget = Math.Max(rep.Durability, rep.MaxDurability - deg.x);
                        float durToRestore = maxTarget - rep.Durability;
                        if (pass == 0 && durToRestore <= 0.05f) durToRestore = rep.MaxDurability - rep.Durability;
                        if (durToRestore <= 0.1f) break;

                        double kitCost = kitCol.GetRepairPrice(durToRestore, it);
                        double totalAvail = matchingKits.Sum(k => k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f);
                        float spend = (float)Math.Min(totalAvail, kitCost);
                        if (spend <= 0.05f)
                        {
                            missingKitResource = true;
                            break;
                        }

                        bool stopLoop = false;
                        try
                        {
                            float beforeDur = rep.Durability;
                            var res = await kitCol.RepairItems(new EFT.RepairItem(it.Id, spend), null);
                            ModTrace.Log("REPAIR", $"KitRepair pass={pass} item={Loc.ItemShortName(it)} ({it.Id}) dur={durToRestore:0.00} spend={spend:0.00} avail={totalAvail:0.00} nowDur={rep.Durability:0.00}/{rep.MaxDurability:0.00} succeed={res.Succeed} err={res.Error}");
                            if (res.Failed)
                            {
                                FastMenuPlugin.Log.LogWarning($"RepairKit repair failed for {it.Id}: {res.Error}");
                                if (pass == 0 && prioritizeStashKits && !CustomDragState.UseRepairKits) fallbackForTrader.Add((it, rep));
                                stopLoop = true;
                            }
                            else if (rep.Durability - beforeDur < 0.05f)
                            {
                                stopLoop = true;
                            }
                        }
                        catch (Exception ex)
                        {
                            string topStack = ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "";
                            ModTrace.Log("REPAIR", $"KitRepair EXCEPTION item={it.Id}: {ex.Message} @ {topStack}");
                            FastMenuPlugin.Log.LogWarning($"RepairKit repair exception for {it.Id}: {ex.Message}");
                            if (pass == 0 && prioritizeStashKits && !CustomDragState.UseRepairKits) fallbackForTrader.Add((it, rep));
                            stopLoop = true;
                        }
                        if (stopLoop) break;
                    }

                    var newBuff = it.GetItemComponent<BuffComponent>();
                    if (newBuff != null && newBuff.IsActive &&
                        (prevBuff == null || prevBuffType != newBuff.BuffType || Math.Abs(prevBuffVal - newBuff.Value) > 0.0001))
                    {
                        FastMenuUI.ShowBottomRightToast($"{Loc.ItemShortName(it)}: {FastMenuWidgets.FormatRepairBuffLine(newBuff)}");
                    }
                }
                if (missingKitResource)
                    FastMenuUI.ShowBottomRightToast(Loc.T("Недостаточно ресурса ремкомплекта", "Not enough repair kit resource"));
            }
            else
            {
                fallbackForTrader.AddRange(toRepair);
            }

            if (fallbackForTrader.Count > 0)
            {
                var allRepairers = GetRepairers();
                foreach (var (it, rep) in fallbackForTrader)
                {
                    var candidates = new List<EFT.Trading.Trader>();
                    if (repairer != null) candidates.Add(repairer);
                    foreach (var r in allRepairers)
                        if (r != null && !candidates.Contains(r)) candidates.Add(r);

                    bool repaired = false;
                    string lastErr = Loc.T("Нет подходящего торговца для ремонта", "No suitable trader for repair");
                    foreach (var repCand in candidates)
                    {
                        try
                        {
                            Vector2 deg = repCand.GetDegradationValues(rep, it);
                            float maxTarget = Math.Max(rep.Durability, rep.MaxDurability - deg.x);
                            float amt = maxTarget - rep.Durability;
                            if (amt <= 0.05f) amt = rep.MaxDurability - rep.Durability;
                            if (amt <= 0.05f) { repaired = true; break; }
                            var res = await repCand.RepairItems(new EFT.RepairItem(it.Id, amt), null);
                            if (res.Succeed)
                            {
                                repaired = true;
                                break;
                            }
                            lastErr = res.Error ?? Loc.T("отказ сервера", "server error");
                            FastMenuPlugin.Log.LogWarning($"Trader repair ({repCand.LocalizedName}) failed for {it.Id}: {res.Error}");
                        }
                        catch (Exception ex)
                        {
                            lastErr = ex.Message;
                            FastMenuPlugin.Log.LogWarning($"Trader repair ({repCand.LocalizedName}) exception for {it.Id}: {ex.Message}");
                        }
                    }
                    if (!repaired)
                        FastMenuUI.ShowBottomRightToast($"{Loc.ItemShortName(it)}: {lastErr}");
                }
            }

            try
            {
                if (CustomDragState.EftSession != null)
                    await CustomDragState.EftSession.FlushOperationQueue();
            }
            catch { }

            Refresh();
            CustomInspectWindow.RefreshAllOpen();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private void InsureListWithCompany(List<Item> items, bool includeChildren = false)
        {
            if (items == null || items.Count == 0) return;
            CustomDragState.InsureItemsAsync(items, includeChildren, _selectedInsurerId, () =>
            {
                if (this != null && gameObject != null) Refresh();
            });
        }

        private void InsureSingleItem(Item item)
        {
            var ic = CustomDragState.TradingSession?.InsuranceCompany;
            if (ic == null || item == null) return;
            if (!ic.ItemTypeAvailableForInsurance(item) || ic.Insured(item.Id)) return;
            InsureListWithCompany(new List<Item> { item }, includeChildren: false);
        }

        private void InsureAllEquippedAsync()
        {
            var ic = CustomDragState.TradingSession?.InsuranceCompany;
            var equip = _invController?.Inventory?.Equipment;
            if (ic == null || equip == null) return;

            var itemsToInsure = new List<Item>();
            foreach (var st in new[]
            {
                EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
                EquipmentSlot.Scabbard, EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover,
                EquipmentSlot.Eyewear, EquipmentSlot.ArmBand, EquipmentSlot.ArmorVest,
                EquipmentSlot.TacticalVest, EquipmentSlot.Backpack
            })
            {
                var eqItem = equip.GetSlot(st)?.ContainedItem;
                if (eqItem != null && ic.ItemTypeAvailableForInsurance(eqItem) && !ic.Insured(eqItem.Id))
                    itemsToInsure.Add(eqItem);
            }

            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack })
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci && ci.Grids != null)
                {
                    foreach (var g in ci.Grids)
                    {
                        foreach (var sub in g.Items)
                        {
                            if (sub != null && ic.ItemTypeAvailableForInsurance(sub) && !ic.Insured(sub.Id))
                                itemsToInsure.Add(sub);
                        }
                    }
                }
            }

            InsureListWithCompany(itemsToInsure, includeChildren: true);
        }

        private static (int Mags, int AmmoRounds) CountMagsAndAmmo(Weapon activeWep, List<Item> containerItems)
        {
            var magSlot = activeWep.GetMagazineSlot();
            var matchingMags = containerItems.OfType<Magazine>().Where(m => magSlot == null || magSlot.CanAccept(m)).ToList();
            int mags = matchingMags.Count;
            int ammoRounds = containerItems.Sum(it =>
                (it is Ammo a && a.Caliber == activeWep.AmmoCaliber) ? a.StackObjectsCount :
                (it is AmmoBox ab && ab.Cartridges?.Items?.FirstOrDefault() is Ammo ba && ba.Caliber == activeWep.AmmoCaliber) ? ab.Count : 0);
            ammoRounds += matchingMags.Sum(m => m.Count);

            var wepMag = activeWep.GetCurrentMagazine();
            if (wepMag != null)
            {
                mags += 1;
                ammoRounds += wepMag.Count;
            }
            if (activeWep.Chambers != null)
                ammoRounds += activeWep.Chambers.Count(c => c?.ContainedItem is Ammo);

            return (mags, ammoRounds);
        }

        private static bool HasHeadsetOrBlockedEarpiece(EFT.InventoryLogic.InventoryEquipment? equip)
        {
            if (equip == null) return false;
            if (equip.GetSlot(EquipmentSlot.Earpiece)?.ContainedItem != null) return true;
            foreach (var slotType in new[] { EquipmentSlot.Headwear, EquipmentSlot.FaceCover })
            {
                var item = equip.GetSlot(slotType)?.ContainedItem;
                if (item == null) continue;
                foreach (var sub in item.GetAllItems())
                {
                    if (sub == null) continue;
                    if (sub is EFT.InventoryLogic.Headphones || sub.Template is EFT.InventoryLogic.HeadphonesTemplate)
                        return true;
                    if (sub.Template is EFT.InventoryLogic.EquipmentTemplate eqTpl && eqTpl.BlocksEarpiece)
                        return true;
                }
            }
            return false;
        }

        private void UpdateGearWarnings()
        {
            if (_warningsRow == null || _invController?.Inventory?.Equipment == null) return;
            EnsureToggle3DButton();
            for (int i = _warningsRow.childCount - 1; i >= 0; i--)
            {
                var childGo = _warningsRow.GetChild(i).gameObject;
                if (childGo == _toggle3dBtn) continue;
                Destroy(childGo);
            }
            _warningsRow.gameObject.SetActive(true);

            if (CustomDragState.IsScavSelected)
                return;

            var equip = _invController.Inventory.Equipment;
            var warnings = new List<string>();

            string wNoWep = Loc.T("НЕТ ОРУЖИЯ", "NO WEAPON");
            string wNoEars = Loc.T("НЕТ НАУШНИКОВ", "NO EARS");
            string wNoHelm = Loc.T("НЕТ КАСКИ", "NO HELMET");
            string wNoArmor = Loc.T("НЕТ БРОНИ", "NO ARMOR");
            string wNoRig = Loc.T("НЕТ РАЗГРУЗКИ", "NO RIG");
            string wNoPlates = Loc.T("НЕТ ПЛИТ", "NO PLATES");
            string wNoBag = Loc.T("НЕТ РЮКЗАКА", "NO BACKPACK");
            string wLowAmmo = Loc.T("МАЛО: ПАТРОНЫ", "LOW: AMMO");
            string wLowMags = Loc.T("МАЛО: МАГАЗИНЫ", "LOW: MAGS");
            string wLowNades = Loc.T("МАЛО: ГРАНАТЫ", "LOW: GRENADES");
            string wNoMeds = Loc.T("НЕТ МЕДИЦИНЫ", "NO MEDS");
            string wUninsured = Loc.T("НЕ ЗАСТРАХОВАНО", "UNINSURED");
            string wBroken = Loc.T("СЛОМАНО (<90%)", "DAMAGED (<90%)");

            var w1 = equip.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem as Weapon;
            var w2 = equip.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem as Weapon;
            var activeWep = w1 ?? w2;
            if (activeWep == null) warnings.Add(wNoWep);

            if (!HasHeadsetOrBlockedEarpiece(equip)) warnings.Add(wNoEars);
            if (equip.GetSlot(EquipmentSlot.Headwear)?.ContainedItem == null) warnings.Add(wNoHelm);
            var armorItem = equip.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem;
            var rigItem = equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem;
            if (armorItem == null && FastMenuWidgets.GetEffectiveArmorClass(rigItem) <= 0)
                warnings.Add(wNoArmor);
            if (rigItem == null) warnings.Add(wNoRig);

            var missingPlateLines = new List<string>();
            Item? missingPlateCarrier = null;
            void CheckMainPlates(Item? carrier)
            {
                if (carrier is not CompoundItem ci || ci.Slots == null) return;
                var mainPlateSlots = ci.Slots.Where(s => s != null && !string.IsNullOrEmpty(s.ID) &&
                    (s.ID.Equals("Front_plate", StringComparison.OrdinalIgnoreCase) ||
                     s.ID.Equals("Back_plate", StringComparison.OrdinalIgnoreCase))).ToList();
                if (mainPlateSlots.Count == 0)
                {
                    mainPlateSlots = ci.Slots.Where(s => s != null && !string.IsNullOrEmpty(s.ID) &&
                        s.ID.IndexOf("plate", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        s.ID.IndexOf("side", StringComparison.OrdinalIgnoreCase) < 0 &&
                        s.ID.IndexOf("soft", StringComparison.OrdinalIgnoreCase) < 0).Take(2).ToList();
                }
                var emptySlots = mainPlateSlots.Where(s => s.ContainedItem == null).ToList();
                if (emptySlots.Count > 0)
                {
                    if (missingPlateCarrier == null) missingPlateCarrier = carrier;
                    string posNames = string.Join(", ", emptySlots.Select(s =>
                        s.ID.IndexOf("front", StringComparison.OrdinalIgnoreCase) >= 0 ? Loc.Eft("Front", "Грудь", "Front") :
                        s.ID.IndexOf("back", StringComparison.OrdinalIgnoreCase) >= 0 ? Loc.Eft("Back") : s.ID));
                    missingPlateLines.Add($"• {carrier.LocalizedShortName()}: {posNames}");
                }
            }
            CheckMainPlates(armorItem);
            CheckMainPlates(rigItem);
            if (missingPlateLines.Count > 0) warnings.Add(wNoPlates);
            if (equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem == null) warnings.Add(wNoBag);

            UpdateRepairerButtonText();

            var containerItems = new List<Item>();
            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci)
                {
                    if (ci.Grids != null)
                    {
                        foreach (var g in ci.Grids)
                            containerItems.AddRange(g.Items.Where(x => x != null));
                    }
                    if (st == EquipmentSlot.Pockets && ci.Slots != null)
                    {
                        foreach (var sp in ci.Slots)
                            if (sp?.ContainedItem != null) containerItems.Add(sp.ContainedItem);
                    }
                }
            }

            if (activeWep != null)
            {
                var (mags, ammoRounds) = CountMagsAndAmmo(activeWep, containerItems);
                int reqMags = CustomMedicineWindow.GetRequiredMagsCount(_profile);
                int reqAmmo = CustomMedicineWindow.GetRequiredAmmoCount(_profile);
                if (ammoRounds < reqAmmo)
                    warnings.Add(wLowAmmo);
                if (!FastMenuWidgets.HasNonExtractableMagazine(activeWep) && mags < reqMags)
                    warnings.Add(wLowMags);
            }

            var reqGrenades = CustomMedicineWindow.GetRequiredGrenadeCounts(_profile);
            bool hasAllReqGrenades = reqGrenades.All(kv => containerItems.Count(it => it.StringTemplateId == kv.Key) >= kv.Value);
            if (reqGrenades.Count > 0 && !hasAllReqGrenades)
                warnings.Add(wLowNades);

            var reqMeds = CustomMedicineWindow.GetRequiredMedCounts(_profile);
            bool hasAllReqMeds = reqMeds.All(kv => containerItems.Count(it => it.StringTemplateId == kv.Key) >= kv.Value);
            if (!hasAllReqMeds)
                warnings.Add(wNoMeds);

            var icWarn = CustomDragState.TradingSession?.InsuranceCompany;
            var repTrader = GetSelectedRepairer();
            var rcWarn = CustomDragState.EftSession?.RepairController;
            var allKitsWarn = CustomDragState.UseRepairKits
                ? (_invController?.Inventory?.Stash?.GetAllItems().OfType<EFT.InventoryLogic.RepairKit>()
                    .Where(k => k != null && !FastMenuWidgets.IsRepairMaxDurabilityKit(k) &&
                                (k.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f) > 0.05f).ToList()
                   ?? new List<EFT.InventoryLogic.RepairKit>())
                : null;

            long EstimateRepairCost(Item item, float diff)
            {
                if (item == null || diff <= 0.05f) return 0;
                try
                {
                    if (allKitsWarn != null && rcWarn != null)
                    {
                        var selKit = allKitsWarn.FirstOrDefault(k => k.CanRepair(item));
                        if (selKit != null)
                            return Math.Max(1L, (long)Math.Ceiling(rcWarn.GetRepairPrice((RepairKitTemplate)selKit.Template, diff, item)));
                    }
                    double baseCost = item.Template?.RepairCost ?? 0;
                    double coeff = repTrader != null ? repTrader.GetRepairPriceCoefficient(item) : 0.0;
                    return Math.Max(1L, (long)Math.Ceiling(baseCost * diff * (1.0 + coeff / 100.0)));
                }
                catch { return 0; }
            }

            var uninsuredNames = new List<string>();
            var insureLines = new List<string>();
            long totalInsureCost = 0;
            if (icWarn != null) icWarn.SelectedInsurerId = _selectedInsurerId;
            var damagedLines = new List<string>();
            var allRepairLines = new List<string>();
            long totalBrokenRepairCost = 0;
            long totalAllRepairCost = 0;
            var seenRepIds = new HashSet<string>();

            foreach (var st in new[]
            {
                EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
                EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover,
                EquipmentSlot.Eyewear, EquipmentSlot.ArmorVest, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack
            })
            {
                var eqIt = equip.GetSlot(st)?.ContainedItem;
                if (eqIt == null) continue;
                if (icWarn != null && icWarn.ItemTypeAvailableForInsurance(eqIt) && !icWarn.Insured(eqIt.Id))
                {
                    string eqName = eqIt.LocalizedShortName();
                    uninsuredNames.Add(eqName);
                    double baseP = 0;
                    foreach (var sub in eqIt.GetAllItems())
                    {
                        if (sub == null) continue;
                        double p = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instantiated
                            ? Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance.GetBasePrice(sub.TemplateId)
                            : 0;
                        if (p <= 0 && sub.Template != null) p = sub.Template.CreditsPrice;
                        baseP += Math.Max(0, p);
                    }
                    var insurerTr = CustomDragState.TradingSession?.Insurers?.FirstOrDefault(t => t != null && t.Id == _selectedInsurerId);
                    double insCoef = insurerTr?.Info != null ? insurerTr.Info.CurrentLoyalty.InsurancePriceCoef : 0.0;
                    double insRate = insCoef > 0.0
                        ? insCoef / 100.0
                        : (_selectedInsurerId == "54cb57776803fa99248b456e" ? 0.25 : 0.15);
                    int insPrice = Math.Max(100, (int)Math.Ceiling(baseP * insRate));
                    totalInsureCost += insPrice;
                    insureLines.Add($"• {eqName} — <color=#E0C060>{insPrice:N0} ₽</color>");
                }

                foreach (var subIt in eqIt.GetAllItems())
                {
                    if (subIt == null || !seenRepIds.Add(subIt.Id)) continue;
                    var rep = subIt.GetItemComponent<RepairableComponent>();
                    if (rep == null || rep.MaxDurability <= 0f) continue;
                    float diff = rep.MaxDurability - rep.Durability;
                    if (diff <= 0.05f) continue;

                    int pct = Mathf.FloorToInt((rep.Durability / rep.MaxDurability) * 100f);
                    string sName = subIt.LocalizedShortName();
                    if (string.IsNullOrWhiteSpace(sName)) sName = subIt.LocalizedName();
                    if (string.IsNullOrWhiteSpace(sName)) sName = $"{eqIt.LocalizedShortName()} ({Loc.Eft("Armor")})";

                    long itemCost = EstimateRepairCost(subIt, diff);
                    string unit = CustomDragState.UseRepairKits ? Loc.T("ресурса", "points") : "₽";
                    string line = $"• {sName} ({pct}%) — <color=#E0C060>{itemCost:N0} {unit}</color>";
                    totalAllRepairCost += itemCost;
                    allRepairLines.Add(line);

                    if ((rep.Durability / rep.MaxDurability) < 0.90f)
                    {
                        totalBrokenRepairCost += itemCost;
                        damagedLines.Add(line);
                    }
                }
            }
            if (uninsuredNames.Count > 0) warnings.Add(wUninsured);
            if (damagedLines.Count > 0) warnings.Add(wBroken);

            if (_insureAllHover != null)
            {
                _insureAllHover.Text = insureLines.Count > 0
                    ? $"<color=#E0C060>{Loc.Eft("INSURE ALL")} ({totalInsureCost:N0} ₽):</color>\n" + string.Join("\n", insureLines.Take(12))
                    : Loc.T("Всё снаряжение застраховано", "All gear is insured");
            }

            if (_repairAllHover != null)
            {
                string unit = CustomDragState.UseRepairKits ? Loc.T("ресурса", "points") : "₽";
                _repairAllHover.Text = allRepairLines.Count > 0
                    ? $"<color=#E0C060>{Loc.T("ПОЧИНИТЬ ВСЁ", "REPAIR ALL")} ({totalAllRepairCost:N0} {unit}):</color>\n" + string.Join("\n", allRepairLines.Take(12))
                    : Loc.T("Всё снаряжение в идеальном состоянии (100%)", "All gear is in perfect condition (100%)");
            }

            bool hasNotice = !string.IsNullOrEmpty(_equipNoticeText) && Time.unscaledTime < _equipNoticeUntil;
            _warningsRow.gameObject.SetActive(true);
            if (hasNotice)
            {
                var nBadge = FastMenuWidgets.CreatePanel("Warn_EquipNotice", _warningsRow, Vector2.zero, Vector2.one,
                    new Color(0.28f, 0.22f, 0.08f, 0.96f), FastMenuWidgets.TextGold);
                var nTxt = FastMenuWidgets.CreateText(nBadge.transform, _font, _equipNoticeText, 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                float npw = nTxt.preferredWidth + 16f;
                var nle = nBadge.AddComponent<LayoutElement>();
                nle.preferredWidth = npw;
                nle.minWidth = npw;
            }
            foreach (var w in warnings)
            {
                var badge = FastMenuWidgets.CreatePanel($"Warn_{w}", _warningsRow, Vector2.zero, Vector2.one,
                    new Color(0.42f, 0.12f, 0.10f, 0.95f), new Color(0.85f, 0.30f, 0.25f, 1f));
                var txt = FastMenuWidgets.CreateText(badge.transform, _font, w, 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, Color.white);
                float pw = txt.preferredWidth + 14f;
                var le = badge.AddComponent<LayoutElement>();
                le.preferredWidth = pw;
                le.minWidth = pw;
                if (w == wNoMeds)
                {
                    AttachRequiredWarningBadge(badge, Loc.T("ОБЯЗАТЕЛЬНАЯ МЕДИЦИНА:", "REQUIRED MEDICINE:"), reqMeds, containerItems,
                        () => AutoEquipOrBuyMissingRequiredAsync(isAmmoMags: false));
                }
                else if (w == wLowNades)
                {
                    AttachRequiredWarningBadge(badge, Loc.T("ОБЯЗАТЕЛЬНЫЕ ГРАНАТЫ:", "REQUIRED GRENADES:"), reqGrenades, containerItems,
                        () => AutoEquipOrBuyMissingRequiredAsync(isAmmoMags: true));
                }
                else if (w == wUninsured)
                {
                    var h = badge.AddComponent<HideoutReqHover>();
                    h.CanvasRoot = _canvasRoot;
                    h.Font = _font;
                    h.Text = $"<color=#E05050>{Loc.T("НЕ ЗАСТРАХОВАНО", "UNINSURED")} ({uninsuredNames.Count}):</color>\n• " +
                             string.Join("\n• ", uninsuredNames.Take(10)) +
                             $"\n<color=#E0C060>{Loc.T("Нажмите для страховки всего снаряжения", "Click to insure all gear")}</color>";
                    var b = badge.AddComponent<Button>();
                    b.transition = Selectable.Transition.None;
                    b.onClick.AddListener(InsureAllEquippedAsync);
                }
                else if (w == wNoPlates)
                {
                    var h = badge.AddComponent<HideoutReqHover>();
                    h.CanvasRoot = _canvasRoot;
                    h.Font = _font;
                    h.Text = $"<color=#E05050>{Loc.T("НЕТ ОСНОВНЫХ ПЛИТ:", "MISSING MAIN PLATES:")}</color>\n" +
                             string.Join("\n", missingPlateLines) +
                             $"\n<color=#E0C060>{Loc.T("Нажмите ЛКМ для открытия брони/разгрузки", "LMB to inspect armor/rig")}</color>";
                    if (missingPlateCarrier != null)
                    {
                        var capCarrier = missingPlateCarrier;
                        var b = badge.AddComponent<Button>();
                        b.transition = Selectable.Transition.ColorTint;
                        b.onClick.AddListener(() =>
                        {
                            FastMenuWidgets.HideTooltip();
                            CustomInspectWindow.Open(capCarrier, _canvasRoot, _font, _invController);
                        });
                    }
                }
                else if (w == wBroken)
                {
                    string unit = CustomDragState.UseRepairKits ? Loc.T("ресурса", "points") : "₽";
                    var h = badge.AddComponent<HideoutReqHover>();
                    h.CanvasRoot = _canvasRoot;
                    h.Font = _font;
                    h.Text = $"<color=#E05050>{Loc.T("ПРОЧНОСТЬ НИЖЕ 90%", "DURABILITY BELOW 90%")} ({totalBrokenRepairCost:N0} {unit}):</color>\n" +
                             string.Join("\n", damagedLines.Take(12)) +
                             $"\n<color=#E0C060>{Loc.T("Нажмите ЛКМ для починки всего", "LMB to repair all")}</color>";
                    var b = badge.AddComponent<Button>();
                    b.transition = Selectable.Transition.None;
                    b.onClick.AddListener(RepairAllEquippedAsync);
                }
                else if (w == wLowAmmo || w == wLowMags || w == wLowNades)
                {
                    var sbAmmo = new System.Text.StringBuilder($"<color=#E0C060>{w}:</color>\n");
                    if (w == wLowNades)
                    {
                        foreach (var kv in reqGrenades)
                        {
                            int haveG = containerItems.Count(it => it.StringTemplateId == kv.Key);
                            string gCol = haveG >= kv.Value ? "#7CC850" : "#E05050";
                            string gMark = haveG >= kv.Value ? "✓" : "✗";
                            sbAmmo.AppendLine($"<color={gCol}>{gMark} {kv.Key}: {haveG}/{kv.Value}</color>");
                        }
                    }
                    else if (activeWep != null)
                    {
                        var (mags, ammoRounds) = CountMagsAndAmmo(activeWep, containerItems);
                        int reqMags = CustomMedicineWindow.GetRequiredMagsCount(_profile);
                        int minRounds = CustomMedicineWindow.GetRequiredAmmoCount(_profile);
                        sbAmmo.AppendLine($"{Loc.Eft("Weapon")}: <color=#E8E2D0>{activeWep.LocalizedShortName()}</color> ({activeWep.AmmoCaliber})");
                        if (w == wLowMags)
                            sbAmmo.AppendLine($"<color=#E05050>✗ {Loc.Eft("APCFilter/Magazine")}: {mags}/{reqMags}</color>");
                        else
                            sbAmmo.AppendLine($"<color=#E05050>✗ {Loc.Eft("APCFilter/Ammo")}: {ammoRounds}/{minRounds} {Loc.T("шт.", "pcs")}</color>");
                    }
                    sbAmmo.Append($"<color=#9E9888>{Loc.T("ЛКМ — открыть магазины, патроны и гранаты", "LMB — open magazines, ammo & grenades")}</color>");

                    var hover = badge.AddComponent<HideoutReqHover>();
                    hover.Text = sbAmmo.ToString();
                    hover.CanvasRoot = _canvasRoot;
                    hover.Font = _font;
                    var btn = badge.AddComponent<Button>();
                    btn.transition = Selectable.Transition.ColorTint;
                    btn.onClick.AddListener(() => { FastMenuWidgets.HideTooltip(); OpenAmmoMagsMedWindow(medsOnly: false); });
                }
                else
                {
                    EquipmentSlot? warnSlot = w == wNoWep ? EquipmentSlot.FirstPrimaryWeapon
                        : w == wNoEars ? EquipmentSlot.Earpiece
                        : w == wNoHelm ? EquipmentSlot.Headwear
                        : w == wNoArmor ? EquipmentSlot.ArmorVest
                        : w == wNoRig ? EquipmentSlot.TacticalVest
                        : w == wNoBag ? EquipmentSlot.Backpack
                        : (EquipmentSlot?)null;
                    if (warnSlot.HasValue)
                    {
                        var capturedWarnSlot = warnSlot.Value;
                        var btn = badge.AddComponent<Button>();
                        btn.transition = Selectable.Transition.ColorTint;
                        btn.onClick.AddListener(() =>
                        {
                            FastMenuWidgets.HideTooltip();
                            var sl = _invController?.Inventory?.Equipment?.GetSlot(capturedWarnSlot);
                            if (sl != null)
                                CustomMedicineWindow.OpenSlot(capturedWarnSlot, sl, _invController!, _canvasRoot, _font, _profile, Refresh);
                        });
                    }
                }
            }
        }

        private void AttachRequiredWarningBadge(
            GameObject badge, string title, Dictionary<string, int> reqMap, List<Item> containerItems, Action onClick)
        {
            var hbTip = new System.Text.StringBuilder($"<color=#E0C060>{title}</color>\n");
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            long estMissingCost = 0;
            foreach (var kv in reqMap)
            {
                int have = containerItems.Count(it => it.StringTemplateId == kv.Key);
                string mName = Loc.TplShortName(kv.Key);
                bool ok = have >= kv.Value;
                string col = ok ? "#7CC850" : "#E05050";
                int miss = Math.Max(0, kv.Value - have);
                long estP = miss > 0 && hb != null ? (long)Math.Round(hb.GetBasePrice(kv.Key)) * miss : 0;
                estMissingCost += estP;
                hbTip.AppendLine(ok
                    ? $"<color={col}>✓ {mName}: {have}/{kv.Value}</color>"
                    : $"<color={col}>✗ {mName}: {have}/{kv.Value} ({Loc.T("не хватает", "missing")} {miss})</color>");
            }
            if (estMissingCost > 0)
                hbTip.AppendLine($"\n<color=#E0C060>{Loc.T("Ориентировочно к докупке", "Estimated buy cost")}: ~{estMissingCost:N0} ₽</color>");
            hbTip.Append($"<color=#9E9888>{Loc.T("ЛКМ — взять из схрона / докупить", "LMB — take from stash / buy")}</color>");

            var hover = badge.AddComponent<HideoutReqHover>();
            hover.Text = hbTip.ToString();
            hover.CanvasRoot = _canvasRoot;
            hover.Font = _font;

            var btn = badge.AddComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            btn.onClick.AddListener(() => onClick());
        }

        private bool _isLoadoutBusy;

        private static string NormalizeCaliber(string? cal)
        {
            if (string.IsNullOrEmpty(cal)) return "";
            return cal.StartsWith("Caliber", StringComparison.OrdinalIgnoreCase)
                ? cal.Substring("Caliber".Length)
                : cal;
        }

        private async void AutoEquipOrBuyMissingRequiredAsync(bool isAmmoMags)
        {
            FastMenuWidgets.HideTooltip();
            if (_isLoadoutBusy || _invController == null || CustomDragState.IsScavSelected || CustomDragState.IsRaidLoadingLocked) return;
            var equip = _invController.Inventory?.Equipment;
            var stash = _invController.Inventory?.Stash;
            if (equip == null || stash == null) return;
            _isLoadoutBusy = true;

            UpdateRepairerButtonText();

            var containerItems = new List<Item>();
            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci)
                {
                    if (ci.Grids != null)
                        foreach (var g in ci.Grids) containerItems.AddRange(g.Items.Where(x => x != null));
                    if (st == EquipmentSlot.Pockets && ci.Slots != null)
                        foreach (var sp in ci.Slots) if (sp?.ContainedItem != null) containerItems.Add(sp.ContainedItem);
                }
            }

            var targets = new[]
            {
                equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.SecuredContainer)?.ContainedItem as CompoundItem
            }.Where(c => c != null).Cast<CompoundItem>().ToArray();
            if (targets.Length == 0)
            {
                _isLoadoutBusy = false;
                return;
            }

            var reqMeds = CustomMedicineWindow.GetRequiredMedCounts(_profile, isAmmoMags);
            var stillMissing = new Dictionary<string, int>();

            CustomDragState.SuppressCharRefresh = true;
            try
            {
                foreach (var kv in reqMeds)
                {
                    int have = containerItems.Count(it => it.StringTemplateId == kv.Key);
                    int need = kv.Value - have;
                    if (need <= 0) continue;

                    var inStash = stash.GetAllItems().Where(i => i != null && i != stash && i.StringTemplateId == kv.Key).ToList();
                    foreach (var stItem in inStash)
                    {
                        if (need <= 0) break;
                        var mv = ItemManipulator.QuickFindAppropriatePlace(stItem, _invController, targets, ItemManipulator.EMoveItemOrder.PickUp, true);
                        if (mv.Succeeded)
                        {
                            await _invController.TryRunNetworkTransaction(mv, null);
                            need--;
                        }
                    }
                    if (need > 0) stillMissing[kv.Key] = need;
                }

                if (stillMissing.Count > 0 && CustomDragState.EftSession?.RagFair != null)
                {
                    int playerLv = CustomDragState.EftSession.Profile?.Info?.Level ?? 1;
                    int minRagfairLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
                    var traders = CustomDragState.EftSession.Traders;
                    foreach (var kv in stillMissing)
                    {
                        var offersRes = await CustomDragState.EftSession.GetOffers(0, 15, 5, false, 1, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                            kv.Key, "", "", new Dictionary<string, int>(), 0, false);
                        var valid = offersRes.Succeed && offersRes.Value?.offers != null
                            ? offersRes.Value.offers.Where(o => CanPurchaseRagfairOffer(o, playerLv, minRagfairLv, traders, out _)).OrderBy(o => o.RequirementsCost).ToList()
                            : null;
                        if (valid == null || valid.Count == 0) continue;
                        int rem = kv.Value;
                        foreach (var off in valid)
                        {
                            if (rem <= 0) break;
                            if (!CanPurchaseRagfairOffer(off, playerLv, minRagfairLv, traders, out int maxTake)) continue;
                            int take = Math.Min(rem, maxTake);
                            var refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, off, take);
                            if (refs == null) continue;
                            var before = new HashSet<string>(stash.Grid.Items.Select(i => i.Id));
                            var buyRes0 = await CustomDragState.EftSession.RagFair.Purchase(new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(off, take, refs) });
                            if (buyRes0.Failed && CustomDragState.PurgeDeadPaymentStackFromError(buyRes0.Error, _invController))
                            {
                                refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, off, take);
                                if (refs != null)
                                    buyRes0 = await CustomDragState.EftSession.RagFair.Purchase(new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(off, take, refs) });
                            }
                            if (buyRes0.Failed) continue;
                            await CustomDragState.EftSession.FlushOperationQueue();
                            await System.Threading.Tasks.Task.Delay(120);
                            foreach (var bought in stash.Grid.Items.Where(i => !before.Contains(i.Id)).ToList())
                            {
                                var mv = ItemManipulator.QuickFindAppropriatePlace(bought, _invController, targets, ItemManipulator.EMoveItemOrder.PickUp, true);
                                if (mv.Succeeded) await _invController.TryRunNetworkTransaction(mv, null);
                            }
                            rem -= take;
                        }
                    }
                }
            }
            finally
            {
                _isLoadoutBusy = false;
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private async System.Threading.Tasks.Task QuickAssembleBestLoadoutAsync()
        {
            if (_isLoadoutBusy || CustomDragState.IsRaidLoadingLocked) return;
            var equip = _invController?.Inventory?.Equipment;
            var stash = _invController?.Inventory?.Stash;
            if (_invController == null || equip == null || stash?.Grid == null) return;

            _isLoadoutBusy = true;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                await CustomDragState.WaitPendingTransactionsAsync();
                if (CustomDragState.EftSession != null)
                {
                    try { await CustomDragState.EftSession.FlushOperationQueue(); } catch { }
                }

                var sortTable = _invController.Inventory?.SortingTable;
                IEnumerable<Item> GetStashAndSortItems()
                {
                    foreach (var it in stash.GetAllItems())
                    {
                        if (it != null && !ReferenceEquals(it, stash))
                            yield return it;
                    }
                    if (sortTable != null)
                    {
                        foreach (var stIt in sortTable.GetAllItems())
                        {
                            if (stIt != null && !ReferenceEquals(stIt, sortTable))
                                yield return stIt;
                        }
                    }
                }
                async System.Threading.Tasks.Task<bool> EquipToSlotAsync(EquipmentSlot st, Item? candidate)
                {
                    if (candidate == null) return false;
                    var slot = equip.GetSlot(st);
                    if (slot == null) return false;
                    if (slot.ContainedItem == candidate) return true;
                    if (slot.ContainedItem != null)
                    {
                        var freeLoc = stash.Grid.FindFreeSpace(slot.ContainedItem);
                        if (freeLoc == null) return false;
                        var mvOld = ItemManipulator.Move(slot.ContainedItem, stash.Grid.CreateItemAddress(freeLoc), _invController, true);
                        if (mvOld.Succeeded) await _invController.TryRunNetworkTransaction(mvOld, null);
                        else return false;
                    }
                    var mv = ItemManipulator.Move(candidate, slot.CreateItemAddress(), _invController, true);
                    if (mv.Succeeded)
                    {
                        await _invController.TryRunNetworkTransaction(mv, null);
                        return true;
                    }
                    return false;
                }

                var stashTopItems = GetStashAndSortItems().ToList();

                // 1. Compare Helmet (Headwear) vs Armored Mask (FaceCover) FIRST (earpieces can block helmets/masks!)
                var headSlot = equip.GetSlot(EquipmentSlot.Headwear);
                var faceSlot = equip.GetSlot(EquipmentSlot.FaceCover);
                var helmets = (headSlot?.ContainedItem == null)
                    ? stashTopItems.Where(it => headSlot != null && headSlot.CanAccept(it))
                        .OrderByDescending(FastMenuWidgets.GetEffectiveArmorClass)
                        .ToList()
                    : new List<Item>();
                var armoredMasks = (faceSlot?.ContainedItem == null)
                    ? stashTopItems.Where(it => faceSlot != null && faceSlot.CanAccept(it) && FastMenuWidgets.GetEffectiveArmorClass(it) > 0)
                        .OrderByDescending(FastMenuWidgets.GetEffectiveArmorClass)
                        .ToList()
                    : new List<Item>();

                int helmetCls = headSlot?.ContainedItem != null
                    ? FastMenuWidgets.GetEffectiveArmorClass(headSlot.ContainedItem)
                    : FastMenuWidgets.GetEffectiveArmorClass(helmets.FirstOrDefault());
                int maskCls = faceSlot?.ContainedItem != null
                    ? FastMenuWidgets.GetEffectiveArmorClass(faceSlot.ContainedItem)
                    : FastMenuWidgets.GetEffectiveArmorClass(armoredMasks.FirstOrDefault());

                if (armoredMasks.Count > 0 && maskCls > helmetCls)
                {
                    foreach (var m in armoredMasks)
                    {
                        if (ItemManipulator.Move(m, faceSlot!.CreateItemAddress(), _invController, true).Succeeded &&
                            await EquipToSlotAsync(EquipmentSlot.FaceCover, m))
                            break;
                    }
                    if (headSlot?.ContainedItem == null)
                    {
                        foreach (var h in helmets)
                        {
                            if (ItemManipulator.Move(h, headSlot!.CreateItemAddress(), _invController, true).Succeeded &&
                                await EquipToSlotAsync(EquipmentSlot.Headwear, h))
                                break;
                        }
                    }
                }
                else
                {
                    if (headSlot?.ContainedItem == null)
                    {
                        foreach (var h in helmets)
                        {
                            if (ItemManipulator.Move(h, headSlot!.CreateItemAddress(), _invController, true).Succeeded &&
                                await EquipToSlotAsync(EquipmentSlot.Headwear, h))
                                break;
                        }
                    }
                    if (faceSlot?.ContainedItem == null)
                    {
                        foreach (var m in armoredMasks)
                        {
                            if (ItemManipulator.Move(m, faceSlot!.CreateItemAddress(), _invController, true).Succeeded &&
                                await EquipToSlotAsync(EquipmentSlot.FaceCover, m))
                                break;
                        }
                    }
                }

                // 2. Earpiece AFTER Helmet/Mask (only equips if compatible with equipped headgear)
                if (!HasHeadsetOrBlockedEarpiece(equip))
                {
                    var earSlot = equip.GetSlot(EquipmentSlot.Earpiece);
                    foreach (var ear in stashTopItems.Where(it => earSlot != null && earSlot.CanAccept(it)))
                    {
                        if (ItemManipulator.Move(ear, earSlot!.CreateItemAddress(), _invController, true).Succeeded &&
                            await EquipToSlotAsync(EquipmentSlot.Earpiece, ear))
                            break;
                    }
                }

                // 3. Compare Armored Rig vs ArmorVest: equip whichever has higher armor class first!
                var armorSlot = equip.GetSlot(EquipmentSlot.ArmorVest);
                var rigSlot = equip.GetSlot(EquipmentSlot.TacticalVest);
                var bestArmor = (armorSlot?.ContainedItem == null)
                    ? stashTopItems.Where(it => armorSlot != null && armorSlot.CanAccept(it))
                        .OrderByDescending(FastMenuWidgets.GetEffectiveArmorClass).FirstOrDefault()
                    : null;
                var bestArmoredRig = (rigSlot?.ContainedItem == null && armorSlot?.ContainedItem == null)
                    ? stashTopItems.Where(it => rigSlot != null && rigSlot.CanAccept(it) && FastMenuWidgets.GetEffectiveArmorClass(it) > 0)
                        .OrderByDescending(FastMenuWidgets.GetEffectiveArmorClass)
                        .ThenByDescending(it => (it as CompoundItem)?.Grids?.Sum(g => g.GridWidth * g.GridHeight) ?? 0)
                        .FirstOrDefault()
                    : null;

                int armorCls = armorSlot?.ContainedItem != null
                    ? FastMenuWidgets.GetEffectiveArmorClass(armorSlot.ContainedItem)
                    : FastMenuWidgets.GetEffectiveArmorClass(bestArmor);
                int armRigCls = FastMenuWidgets.GetEffectiveArmorClass(bestArmoredRig);

                if (bestArmoredRig != null && armRigCls > armorCls)
                    await EquipToSlotAsync(EquipmentSlot.TacticalVest, bestArmoredRig);
                else if (bestArmor != null && armorSlot?.ContainedItem == null)
                    await EquipToSlotAsync(EquipmentSlot.ArmorVest, bestArmor);

                if (rigSlot?.ContainedItem == null)
                {
                    var allCandidateRigs = stashTopItems
                        .Concat(stash.GetAllItemsFromCollection())
                        .Distinct()
                        .Where(it => rigSlot != null && rigSlot.CanAccept(it))
                        .OrderByDescending(FastMenuWidgets.GetEffectiveArmorClass)
                        .ThenByDescending(it => (it as CompoundItem)?.Grids?.Sum(g => g.GridWidth * g.GridHeight) ?? 0)
                        .ToList();
                    foreach (var r in allCandidateRigs)
                    {
                        if (ItemManipulator.Move(r, rigSlot!.CreateItemAddress(), _invController, true).Succeeded &&
                            await EquipToSlotAsync(EquipmentSlot.TacticalVest, r))
                            break;
                    }
                }

                // 4. Backpack (largest capacity)
                var bpSlot = equip.GetSlot(EquipmentSlot.Backpack);
                if (bpSlot?.ContainedItem == null)
                {
                    var bestBp = stashTopItems
                        .Where(it => bpSlot != null && bpSlot.CanAccept(it))
                        .OrderByDescending(it => (it as CompoundItem)?.Grids?.Sum(g => g.GridWidth * g.GridHeight) ?? 0)
                        .FirstOrDefault();
                    if (bestBp != null) await EquipToSlotAsync(EquipmentSlot.Backpack, bestBp);
                }

                // 5. Weapon: highest penetration ammo in stash -> matching weapon (tie-break lowest recoil); fallback lowest recoil weapon
                var wSlot = equip.GetSlot(EquipmentSlot.FirstPrimaryWeapon);
                Weapon? chosenWeapon = wSlot?.ContainedItem as Weapon;
                var allAmmoInStash = GetStashAndSortItems()
                    .OfType<Ammo>()
                    .Where(a => a.StackObjectsCount > 0 && a.Parent?.Container != null)
                    .OrderByDescending(a => a.PenetrationPower)
                    .ToList();

                if (chosenWeapon == null)
                {
                    var weaponsInStash = stashTopItems
                        .OfType<Weapon>()
                        .Where(w => wSlot != null && wSlot.CanAccept(w) &&
                                    w.StringTemplateId != "6275303a9f372d6ea97f9ec7" &&
                                    w.LocalizedShortName().IndexOf("РШГ-2", StringComparison.OrdinalIgnoreCase) < 0 &&
                                    w.LocalizedShortName().IndexOf("RShG-2", StringComparison.OrdinalIgnoreCase) < 0)
                        .OrderBy(w => (w.MissingVitalParts != null && w.MissingVitalParts.Any()) ? 1 : 0)
                        .ThenBy(w => w.RecoilTotal)
                        .ToList();

                    var orderedCandidates = new List<Weapon>();
                    foreach (var ammo in allAmmoInStash)
                    {
                        foreach (var w in weaponsInStash)
                        {
                            if (string.Equals(NormalizeCaliber(w.AmmoCaliber), NormalizeCaliber(ammo.Caliber), StringComparison.OrdinalIgnoreCase) &&
                                !orderedCandidates.Contains(w))
                            {
                                orderedCandidates.Add(w);
                            }
                        }
                    }
                    foreach (var w in weaponsInStash)
                        if (!orderedCandidates.Contains(w))
                            orderedCandidates.Add(w);

                    foreach (var candW in orderedCandidates)
                    {
                        if (await EquipToSlotAsync(EquipmentSlot.FirstPrimaryWeapon, candW))
                        {
                            chosenWeapon = candW;
                            break;
                        }
                    }

                    if (chosenWeapon == null)
                    {
                        var holsterSlot = equip.GetSlot(EquipmentSlot.Holster);
                        if (holsterSlot?.ContainedItem == null)
                        {
                            var pistols = stashTopItems
                                .OfType<Weapon>()
                                .Where(w => holsterSlot != null && holsterSlot.CanAccept(w))
                                .OrderBy(w => (w.MissingVitalParts != null && w.MissingVitalParts.Any()) ? 1 : 0)
                                .ThenBy(w => w.RecoilTotal)
                                .ToList();
                            foreach (var p in pistols)
                            {
                                if (await EquipToSlotAsync(EquipmentSlot.Holster, p))
                                {
                                    chosenWeapon = p;
                                    break;
                                }
                            }
                        }
                        else
                        {
                            chosenWeapon = holsterSlot.ContainedItem as Weapon;
                        }
                    }
                }

                var targets = new[]
                {
                    equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem,
                    equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem,
                    equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem,
                    equip.GetSlot(EquipmentSlot.SecuredContainer)?.ContainedItem as CompoundItem
                }.Where(c => c != null).Cast<CompoundItem>().ToArray();

                async System.Threading.Tasks.Task<bool> MoveToTargetsAsync(Item? item)
                {
                    if (item == null || targets.Length == 0) return false;
                    var res = ItemManipulator.QuickFindAppropriatePlace(item, _invController, targets, ItemManipulator.EMoveItemOrder.PickUp, true);
                    if (res.Succeeded)
                    {
                        var tx = await _invController.TryRunNetworkTransaction(res, null);
                        return tx.Succeed;
                    }
                    return false;
                }

                // 6. Weapon chamber (1 round) + weapon magazine (full) + spare magazines + loose rounds (best penetration first, then next tier)
                var failedBoxIds = new HashSet<string>();
                async System.Threading.Tasks.Task FillMagazineWithBestAmmoAsync(Magazine mag)
                {
                    if (chosenWeapon == null) return;
                    var failedAmmoIds = new HashSet<string>();
                    string normCal = NormalizeCaliber(chosenWeapon.AmmoCaliber);
                    int guard = 0;
                    while (mag.Count < mag.MaxCount && guard++ < 64)
                    {
                        var loadAm = await FindOrUnpackBestAmmoAsync(GetStashAndSortItems, normCal, mag, null, failedAmmoIds, failedBoxIds);
                        if (loadAm == null) break;
                        int take = mag is CylinderMagazine ? 1 : Math.Min(loadAm.StackObjectsCount, mag.MaxCount - mag.Count);
                        if (take <= 0) break;
                        var loadRes = FastMenuWidgets.ApplyAmmoToMag(_invController, mag, loadAm, take, true);
                        if (!loadRes.Succeeded)
                        {
                            failedAmmoIds.Add(loadAm.Id);
                            continue;
                        }
                        var tx = await _invController.TryRunNetworkTransaction(loadRes, null);
                        if (tx.Failed)
                        {
                            failedAmmoIds.Add(loadAm.Id);
                            continue;
                        }
                    }
                }

                ItemAddress? FindFreeAddressInTargets(Item item)
                {
                    foreach (var c in targets)
                    {
                        if (c == null) continue;
                        if (c.Grids != null)
                        {
                            foreach (var g in c.Grids)
                            {
                                var loc = g.FindFreeSpace(item);
                                if (loc != null) return g.CreateItemAddress(loc);
                            }
                        }
                        if (c.Slots != null)
                        {
                            foreach (var sl in c.Slots)
                            {
                                if (sl != null && sl.ContainedItem == null && sl.CanAccept(item))
                                    return sl.CreateItemAddress();
                            }
                        }
                    }
                    return null;
                }

                if (chosenWeapon != null)
                {
                    // 6a. Ensure magazine in weapon and fill it
                    var magSlot = chosenWeapon.GetMagazineSlot();
                    var weaponMag = chosenWeapon.GetCurrentMagazine();
                    if (weaponMag == null && magSlot != null)
                    {
                        var bestWeaponMag = GetStashAndSortItems()
                            .OfType<Magazine>()
                            .Where(m => magSlot.CanAccept(m))
                            .OrderByDescending(m => m.MaxCount)
                            .FirstOrDefault();
                        if (bestWeaponMag != null)
                        {
                            await FillMagazineWithBestAmmoAsync(bestWeaponMag);
                            var mvMag = ItemManipulator.Move(bestWeaponMag, magSlot.CreateItemAddress(), _invController, true);
                            if (mvMag.Succeeded) await _invController.TryRunNetworkTransaction(mvMag, null);
                            weaponMag = chosenWeapon.GetCurrentMagazine();
                        }
                    }
                    else if (weaponMag != null && weaponMag.Count < weaponMag.MaxCount && magSlot != null)
                    {
                        if (FastMenuWidgets.HasNonExtractableMagazine(chosenWeapon))
                        {
                            // Встроенные/трубчатые магазины и барабаны заряжаются напрямую без извлечения из оружия
                            await FillMagazineWithBestAmmoAsync(weaponMag);
                        }
                        else
                        {
                            // Magazine inside an equipped weapon cannot be loaded in-place — detach temporarily, fill, and re-insert
                            var tempGrid = stash.Grid.FindFreeSpace(weaponMag) != null ? stash.Grid : (_invController.Inventory?.SortingTable?.Grid ?? stash.Grid);
                            var tempLoc = tempGrid.FindFreeSpace(weaponMag);
                            if (tempLoc != null)
                            {
                                var mvOut = ItemManipulator.Move(weaponMag, tempGrid.CreateItemAddress(tempLoc), _invController, true);
                                if (mvOut.Succeeded)
                                {
                                    await _invController.TryRunNetworkTransaction(mvOut, null);
                                    await FillMagazineWithBestAmmoAsync(weaponMag);
                                    var mvBack = ItemManipulator.Move(weaponMag, magSlot.CreateItemAddress(), _invController, true);
                                    if (mvBack.Succeeded) await _invController.TryRunNetworkTransaction(mvBack, null);
                                }
                            }
                        }
                    }

                    // 6b. Chamber 1 best round if empty
                    var chamberSlot = chosenWeapon.Chambers?.FirstOrDefault();
                    if (chamberSlot != null && chamberSlot.ContainedItem == null)
                    {
                        var chamberAmmo = await FindOrUnpackBestAmmoAsync(
                            GetStashAndSortItems, NormalizeCaliber(chosenWeapon.AmmoCaliber), null, chamberSlot, new HashSet<string>(), failedBoxIds);
                        if (chamberAmmo != null && chamberSlot.CanAccept(chamberAmmo))
                        {
                            if (chamberAmmo.StackObjectsCount == 1)
                            {
                                var mvCh = ItemManipulator.Move(chamberAmmo, chamberSlot.CreateItemAddress(), _invController, true);
                                if (mvCh.Succeeded) await _invController.TryRunNetworkTransaction(mvCh, null);
                            }
                            else
                            {
                                var spCh = ItemManipulator.SplitExact(chamberAmmo, 1, chamberSlot.CreateItemAddress(), _invController, _invController, true);
                                if (spCh.Succeeded) await _invController.TryRunNetworkTransaction(spCh, null);
                            }
                        }
                    }

                    // 6c. Required spare magazines in targets (rig/pockets/backpack/pouch)
                    if (!FastMenuWidgets.HasNonExtractableMagazine(chosenWeapon))
                    {
                        int reqMagsCount = CustomMedicineWindow.GetRequiredMagsCount(_profile);
                        var existingMagsList = targets
                            .SelectMany(c => c.GetAllItems())
                            .OfType<Magazine>()
                            .Where(m => magSlot == null || magSlot.CanAccept(m))
                            .ToList();
                        foreach (var em in existingMagsList)
                        {
                            if (em.Count < em.MaxCount)
                                await FillMagazineWithBestAmmoAsync(em);
                        }
                        int existingSpareMags = existingMagsList.Count;
                        int needMags = Math.Max(0, reqMagsCount - existingSpareMags);
                        if (needMags > 0)
                        {
                            var curMags = GetStashAndSortItems()
                                .OfType<Magazine>()
                                .Where(m => magSlot == null || magSlot.CanAccept(m))
                                .OrderByDescending(m => m.MaxCount)
                                .Take(needMags)
                                .ToList();
                            foreach (var m in curMags)
                            {
                                await FillMagazineWithBestAmmoAsync(m);
                                await MoveToTargetsAsync(m);
                            }
                        }
                    }

                    // 6d. Required loose ammo in targets (by total count)
                    int targetLooseTotal = CustomMedicineWindow.GetRequiredAmmoCount(_profile);
                    int existingLoose = 0;
                    foreach (var c in targets)
                    {
                        if (c.Grids != null)
                        {
                            foreach (var g in c.Grids)
                                existingLoose += g.Items.OfType<Ammo>()
                                    .Where(a => string.Equals(NormalizeCaliber(a.Caliber), NormalizeCaliber(chosenWeapon.AmmoCaliber), StringComparison.OrdinalIgnoreCase))
                                    .Sum(a => a.StackObjectsCount);
                        }
                        if (c.Slots != null)
                        {
                            foreach (var sl in c.Slots)
                                if (sl?.ContainedItem is Ammo sa && string.Equals(NormalizeCaliber(sa.Caliber), NormalizeCaliber(chosenWeapon.AmmoCaliber), StringComparison.OrdinalIgnoreCase))
                                    existingLoose += sa.StackObjectsCount;
                        }
                    }

                    int needLoose = Math.Max(0, targetLooseTotal - existingLoose);
                    int looseGuard = 0;
                    var failedLooseIds = new HashSet<string>();
                    while (needLoose > 0 && looseGuard++ < 64)
                    {
                        var nextAmmo = await FindOrUnpackBestAmmoAsync(
                            GetStashAndSortItems, NormalizeCaliber(chosenWeapon.AmmoCaliber), null, null, failedLooseIds, failedBoxIds);
                        if (nextAmmo == null) break;

                        int toTake = Math.Min(needLoose, Math.Min(nextAmmo.StackObjectsCount, nextAmmo.StackMaxSize));
                        if (toTake <= 0) break;

                        if (nextAmmo.StackObjectsCount <= toTake)
                        {
                            int cnt = nextAmmo.StackObjectsCount;
                            if (!await MoveToTargetsAsync(nextAmmo)) { failedLooseIds.Add(nextAmmo.Id); continue; }
                            needLoose -= cnt;
                        }
                        else
                        {
                            if (CustomDragState.EftSession != null)
                            {
                                try { await CustomDragState.EftSession.FlushOperationQueue(); } catch { }
                            }
                            if (nextAmmo.Parent?.Container == null || nextAmmo.StackObjectsCount <= 0)
                            {
                                failedLooseIds.Add(nextAmmo.Id);
                                continue;
                            }
                            if (nextAmmo.StackObjectsCount <= toTake)
                            {
                                int cnt = nextAmmo.StackObjectsCount;
                                if (!await MoveToTargetsAsync(nextAmmo)) { failedLooseIds.Add(nextAmmo.Id); continue; }
                                needLoose -= cnt;
                                continue;
                            }
                            var destAddr = FindFreeAddressInTargets(nextAmmo);
                            if (destAddr == null) break;
                            var splitRes = ItemManipulator.SplitExact(nextAmmo, toTake, destAddr, _invController, _invController, true);
                            if (!splitRes.Succeeded) { failedLooseIds.Add(nextAmmo.Id); break; }
                            var tx = await _invController.TryRunNetworkTransaction(splitRes, null);
                            if (CustomDragState.EftSession != null)
                            {
                                try { await CustomDragState.EftSession.FlushOperationQueue(); } catch { }
                            }
                            if (tx.Failed) { failedLooseIds.Add(nextAmmo.Id); break; }
                            needLoose -= toTake;
                        }
                    }
                }

                // 7. Required Medicine from Medicine window selection (and quantities)
                var reqMedCounts = CustomMedicineWindow.GetRequiredMedCounts(_profile);
                foreach (var kv in reqMedCounts)
                {
                    int have = targets.SelectMany(c => c.GetAllItems()).Count(it => it != null && it.StringTemplateId == kv.Key);
                    int need = kv.Value - have;
                    if (need <= 0) continue;

                    foreach (var stItem in stash.GetAllItems().Where(it => it != null && it != stash && it.StringTemplateId == kv.Key).ToList())
                    {
                        if (need <= 0) break;
                        if (await MoveToTargetsAsync(stItem)) need--;
                    }

                    if (need > 0 && CustomDragState.EftSession?.RagFair != null)
                    {
                        int playerLv = CustomDragState.EftSession.Profile?.Info?.Level ?? 1;
                        int minRagfairLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
                        var traders = CustomDragState.EftSession.Traders;
                        var offersRes = await CustomDragState.EftSession.GetOffers(0, 15, 5, false, 1, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                            kv.Key, "", "", new Dictionary<string, int>(), 0, false);
                        var valid = offersRes.Succeed && offersRes.Value?.offers != null
                            ? offersRes.Value.offers.Where(o => CanPurchaseRagfairOffer(o, playerLv, minRagfairLv, traders, out _)).OrderBy(o => o.RequirementsCost).ToList()
                            : null;
                        if (valid != null)
                        {
                            foreach (var off in valid)
                            {
                                if (need <= 0) break;
                                if (!CanPurchaseRagfairOffer(off, playerLv, minRagfairLv, traders, out int maxTake)) continue;
                                int take = Math.Min(need, maxTake);
                                var refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, off, take);
                                if (refs == null) continue;
                                var before = new HashSet<string>(stash.Grid.Items.Select(i => i.Id));
                                var buyRes = await CustomDragState.EftSession.RagFair.Purchase(new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(off, take, refs) });
                                if (buyRes.Failed && CustomDragState.PurgeDeadPaymentStackFromError(buyRes.Error, _invController))
                                {
                                    refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, off, take);
                                    if (refs != null)
                                        buyRes = await CustomDragState.EftSession.RagFair.Purchase(new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(off, take, refs) });
                                }
                                if (buyRes.Failed) continue;
                                await CustomDragState.EftSession.FlushOperationQueue();
                                await System.Threading.Tasks.Task.Delay(120);
                                foreach (var bought in stash.Grid.Items.Where(i => !before.Contains(i.Id)).ToList())
                                    await MoveToTargetsAsync(bought);
                                need -= take;
                            }
                        }
                    }
                }

                // Try to take 2 grenades (prioritizing explosive/frag grenades over smoke/flash)
                int curGrenades = targets.SelectMany(c => c.GetAllItems()).Count(it => it is ThrowWeap);
                int needGrenades = Math.Max(0, 2 - curGrenades);
                if (needGrenades > 0)
                {
                    static bool IsExplosiveGrenade(ThrowWeap g)
                    {
                        string n = (g.Template?.Name ?? "") + " " + g.LocalizedShortName();
                        return n.IndexOf("smoke", StringComparison.OrdinalIgnoreCase) < 0 &&
                               n.IndexOf("дым", StringComparison.OrdinalIgnoreCase) < 0 &&
                               n.IndexOf("m18", StringComparison.OrdinalIgnoreCase) < 0 &&
                               n.IndexOf("rdg", StringComparison.OrdinalIgnoreCase) < 0 &&
                               n.IndexOf("flash", StringComparison.OrdinalIgnoreCase) < 0 &&
                               n.IndexOf("stun", StringComparison.OrdinalIgnoreCase) < 0 &&
                               n.IndexOf("zarya", StringComparison.OrdinalIgnoreCase) < 0 &&
                               n.IndexOf("заря", StringComparison.OrdinalIgnoreCase) < 0 &&
                               n.IndexOf("m7290", StringComparison.OrdinalIgnoreCase) < 0;
                    }
                    var stashGrenades = stash.GetAllItems().OfType<ThrowWeap>()
                        .Where(g => g != null)
                        .OrderByDescending(IsExplosiveGrenade)
                        .ToList();
                    foreach (var gr in stashGrenades)
                    {
                        if (needGrenades <= 0) break;
                        if (await MoveToTargetsAsync(gr)) needGrenades--;
                    }
                }
                if (CustomDragState.EftSession != null)
                    await CustomDragState.EftSession.FlushOperationQueue();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] QuickAssembleBestLoadoutAsync error: {ex}");
            }
            finally
            {
                _isLoadoutBusy = false;
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private async void RestoreLastRaidLoadoutAsync()
        {
            if (_isLoadoutBusy || CustomDragState.IsRaidLoadingLocked) return;
            var equip = _invController?.Inventory?.Equipment;
            var stash = _invController?.Inventory?.Stash;
            if (_invController == null || equip == null || stash == null) return;

            string path = GetLoadoutPath(_profile);
            if (!System.IO.File.Exists(path))
            {
                ShowLoadoutPopup(Loc.T("КАК В ПРОШЛЫЙ РЕЙД", "LAST RAID GEAR"), Loc.T("Нет сохранённого снаряжения с прошлого рейда.\nЗапустите хотя бы один рейд, чтобы сохранить комплект.", "No saved loadout from last raid.\nStart at least one raid to save a loadout."), null);
                return;
            }

            RaidLoadoutSnapshot? snap;
            try { snap = Newtonsoft.Json.JsonConvert.DeserializeObject<RaidLoadoutSnapshot>(System.IO.File.ReadAllText(path)); }
            catch { snap = null; }
            if (snap == null) return;

            await ApplyLoadoutSnapshotWithCheckAsync(Loc.T("КАК В ПРОШЛЫЙ РЕЙД", "LAST RAID GEAR"), snap);
        }

        private async System.Threading.Tasks.Task ApplyLoadoutSnapshotWithCheckAsync(string title, RaidLoadoutSnapshot snap)
        {
            if (_isLoadoutBusy) return;
            var equip = _invController?.Inventory?.Equipment;
            var stash = _invController?.Inventory?.Stash;
            if (_invController == null || equip == null || stash == null) return;

            _isLoadoutBusy = true;
            try
            {
            var availableItems = stash.GetAllItems().Where(i => i != null && i != stash).ToList();
            var sortTable = _invController.Inventory?.SortingTable;
            if (sortTable != null)
            {
                foreach (var stIt in sortTable.GetAllItems())
                {
                    if (stIt != null && !ReferenceEquals(stIt, sortTable) && !availableItems.Any(x => x.Id == stIt.Id))
                        availableItems.Add(stIt);
                }
            }
            // Also include equipped items that are NOT already in their target slot/container (they will be unequipped to stash first)
            var matchedEquippedIds = new HashSet<string>();
            foreach (var kv in snap.Slots)
            {
                if (!Enum.TryParse<EquipmentSlot>(kv.Key, out var st)) continue;
                var cur = equip.GetSlot(st)?.ContainedItem;
                if (cur != null && cur.StringTemplateId == kv.Value)
                    matchedEquippedIds.Add(cur.Id);
            }
            var keptContainerCounts = new Dictionary<string, int>();
            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack })
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci && ci.Grids != null)
                {
                    foreach (var it in ci.Grids.SelectMany(g => g.Items).Where(x => x != null).ToList())
                    {
                        int want = snap.ContainerItems.TryGetValue(it.StringTemplateId, out int w) ? w : 0;
                        int kept = keptContainerCounts.TryGetValue(it.StringTemplateId, out int k) ? k : 0;
                        if (kept < want)
                        {
                            keptContainerCounts[it.StringTemplateId] = kept + 1;
                            matchedEquippedIds.Add(it.Id);
                        }
                        else
                        {
                            availableItems.Add(it);
                        }
                    }
                }
            }
            foreach (var st in new[]
            {
                EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
                EquipmentSlot.Scabbard, EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover,
                EquipmentSlot.Eyewear, EquipmentSlot.ArmBand, EquipmentSlot.ArmorVest,
                EquipmentSlot.TacticalVest, EquipmentSlot.Backpack
            })
            {
                var cur = equip.GetSlot(st)?.ContainedItem;
                if (cur != null && !matchedEquippedIds.Contains(cur.Id))
                    availableItems.Add(cur);
            }

            var usedIds = new HashSet<string>();
            var missingCounts = new Dictionary<string, int>();

            foreach (var kv in snap.Slots)
            {
                if (!Enum.TryParse<EquipmentSlot>(kv.Key, out var st)) continue;
                var cur = equip.GetSlot(st)?.ContainedItem;
                if (snap.WeaponTrees != null && snap.WeaponTrees.TryGetValue(kv.Key, out var wTree))
                {
                    if (MatchesWeaponTree(cur, wTree)) continue;
                    var exact = availableItems.FirstOrDefault(i => !usedIds.Contains(i.Id) && MatchesWeaponTree(i, wTree));
                    if (exact != null)
                    {
                        usedIds.Add(exact.Id);
                        continue;
                    }
                    // Если в руках или в схроне уже есть такое же оружие (основа), добираем только недостающие детали!
                    var baseMatch = (cur is Weapon cw && cw.StringTemplateId == wTree.TplId)
                        ? cw
                        : availableItems.OfType<Weapon>().FirstOrDefault(w => !usedIds.Contains(w.Id) && w.StringTemplateId == wTree.TplId);
                    if (baseMatch != null)
                    {
                        usedIds.Add(baseMatch.Id);
                        CollectMissingModsForExistingWeapon(baseMatch, wTree, availableItems, usedIds, missingCounts);
                        continue;
                    }
                    CollectMissingWeaponParts(wTree, availableItems, usedIds, missingCounts);
                    continue;
                }
                if (cur != null && cur.StringTemplateId == kv.Value) continue;
                var found = availableItems.FirstOrDefault(i => i.StringTemplateId == kv.Value && !usedIds.Contains(i.Id));
                if (found != null) usedIds.Add(found.Id);
                else missingCounts[kv.Value] = missingCounts.TryGetValue(kv.Value, out int c) ? c + 1 : 1;
            }

            static bool IsCurrencyTpl(string? tpl) =>
                tpl == "5449016a4bdc2d6f028b456f" ||
                tpl == "5696686a4bdc2da3298b456a" ||
                tpl == "569668774bdc2da2298b4568" ||
                tpl == "6656560053eaaa7a23349c86" ||
                tpl == "5d235b4d86f7742e017bc88a";

            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            bool hasExactList = snap.ExactContainerItems != null && snap.ExactContainerItems.Count > 0;

            foreach (var kv in snap.ContainerItems)
            {
                if (IsCurrencyTpl(kv.Key))
                    continue;
                // Stackable items (e.g. loose ammo stacks) are counted by exact stack count below when ExactContainerItems is present
                if (hasExactList && factory?.ItemTemplates != null &&
                    factory.ItemTemplates.TryGetValue(kv.Key, out var ciTpl) && ciTpl.StackMaxSize > 1)
                    continue;

                int haveEquipped = keptContainerCounts.TryGetValue(kv.Key, out int k) ? k : 0;
                int need = Math.Max(0, kv.Value - haveEquipped);
                for (int i = 0; i < need; i++)
                {
                    var found = availableItems.FirstOrDefault(x => x.StringTemplateId == kv.Key && !usedIds.Contains(x.Id));
                    if (found != null) usedIds.Add(found.Id);
                    else missingCounts[kv.Key] = missingCounts.TryGetValue(kv.Key, out int c) ? c + 1 : 1;
                }
            }

            // Sum exact loose stackable counts needed in Rig/Pockets/Backpack/SecuredContainer (e.g. full 50-round ammo stacks)
            var exactStackNeedByTpl = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (hasExactList)
            {
                foreach (var exEntry in snap.ExactContainerItems!)
                {
                    if (exEntry == null || exEntry.Count <= 0 || string.IsNullOrEmpty(exEntry.TplId) || IsCurrencyTpl(exEntry.TplId))
                        continue;
                    if (factory?.ItemTemplates != null &&
                        factory.ItemTemplates.TryGetValue(exEntry.TplId, out var exTpl) &&
                        exTpl.StackMaxSize > 1)
                    {
                        exactStackNeedByTpl[exEntry.TplId] = exactStackNeedByTpl.TryGetValue(exEntry.TplId, out int cur)
                            ? cur + exEntry.Count
                            : exEntry.Count;
                    }
                }
            }

            // Check missing ammo for weapon + chambers + spare magazines + loose ammo stacks TOGETHER
            var handledAmmoTpls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (factory?.ItemTemplates != null && snap.WeaponTrees != null)
            {
                var neededMagAmmoByCaliber = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                void CountMagsInNode(WeaponBuildNode? node, string caliber)
                {
                    if (node == null) return;
                    if (factory.ItemTemplates.TryGetValue(node.TplId, out var mt) && mt is MagazineTemplate magTpl && magTpl.Cartridges != null)
                    {
                        int cap = magTpl.Cartridges.Sum(c => c.MaxCount);
                        if (cap > 0)
                            neededMagAmmoByCaliber[caliber] = neededMagAmmoByCaliber.TryGetValue(caliber, out int curC) ? curC + cap : cap;
                    }
                    if (node.Slots != null)
                        foreach (var sub in node.Slots.Values) CountMagsInNode(sub, caliber);
                }

                string? primaryCaliber = null;
                foreach (var kv in snap.WeaponTrees)
                {
                    if (factory.ItemTemplates.TryGetValue(kv.Value.TplId, out var wt) && wt is WeaponTemplate wepTpl && !string.IsNullOrEmpty(wepTpl.ammoCaliber))
                    {
                        string normCal = NormalizeCaliber(wepTpl.ammoCaliber);
                        primaryCaliber ??= normCal;
                        int chCap = wepTpl.Chambers != null ? wepTpl.Chambers.Length : 0;
                        if (chCap > 0)
                            neededMagAmmoByCaliber[normCal] = neededMagAmmoByCaliber.TryGetValue(normCal, out int chC) ? chC + chCap : chCap;
                        CountMagsInNode(kv.Value, normCal);
                    }
                }
                if (!string.IsNullOrEmpty(primaryCaliber))
                {
                    foreach (var kv in snap.ContainerItems)
                    {
                        if (factory.ItemTemplates.TryGetValue(kv.Key, out var ct) && ct is MagazineTemplate magTpl && magTpl.Cartridges != null)
                        {
                            int cap = magTpl.Cartridges.Sum(c => c.MaxCount);
                            if (cap > 0)
                                neededMagAmmoByCaliber[primaryCaliber!] = neededMagAmmoByCaliber.TryGetValue(primaryCaliber!, out int curC) ? curC + cap * kv.Value : cap * kv.Value;
                        }
                    }
                }

                foreach (var kv in neededMagAmmoByCaliber)
                {
                    string cal = NormalizeCaliber(kv.Key);
                    int wantMagRounds = kv.Value;

                    // Add any loose ammo stacks of the same caliber from ExactContainerItems so loose stacks + mags never steal from each other!
                    int wantLooseRounds = 0;
                    string? preferredLooseTpl = null;
                    foreach (var exKv in exactStackNeedByTpl)
                    {
                        if (factory.ItemTemplates.TryGetValue(exKv.Key, out var t) && t is AmmoTemplate at &&
                            string.Equals(NormalizeCaliber(at.Caliber), cal, StringComparison.OrdinalIgnoreCase))
                        {
                            wantLooseRounds += exKv.Value;
                            preferredLooseTpl ??= exKv.Key;
                            handledAmmoTpls.Add(exKv.Key);
                        }
                    }

                    int totalWantRounds = wantMagRounds + wantLooseRounds;

                    // Count all existing rounds of this caliber: loose in stash/sorting table + sealed AmmoBoxes + loose in equipped containers + already inside matched magazines/chambers
                    int haveStashOrExcess = availableItems.OfType<Ammo>()
                        .Where(a => IsLooseStashAmmo(a) && string.Equals(NormalizeCaliber(a.Caliber), cal, StringComparison.OrdinalIgnoreCase))
                        .Sum(a => a.StackObjectsCount)
                        + availableItems.OfType<AmmoBox>()
                        .Where(ab => ab.Count > 0 && ab.Cartridges?.Items?.FirstOrDefault() is Ammo ba &&
                                     string.Equals(NormalizeCaliber(ba.Caliber), cal, StringComparison.OrdinalIgnoreCase))
                        .Sum(ab => ab.Count);

                    int haveEquippedLoose = 0;
                    foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
                    {
                        if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci && ci.Grids != null)
                        {
                            foreach (var topIt in ci.Grids.SelectMany(g => g.Items))
                            {
                                if (topIt is Ammo ea && matchedEquippedIds.Contains(ea.Id) &&
                                    string.Equals(NormalizeCaliber(ea.Caliber), cal, StringComparison.OrdinalIgnoreCase))
                                {
                                    haveEquippedLoose += ea.StackObjectsCount;
                                }
                            }
                        }
                    }

                    int haveLoadedInKeptMags = 0;
                    foreach (var eqIt in equip.GetAllItems())
                    {
                        if (eqIt is Magazine eqMag && eqMag.Count > 0)
                        {
                            var firstRound = eqMag.Cartridges?.Items?.OfType<Ammo>().FirstOrDefault();
                            if (firstRound != null && string.Equals(NormalizeCaliber(firstRound.Caliber), cal, StringComparison.OrdinalIgnoreCase))
                                haveLoadedInKeptMags += eqMag.Count;
                        }
                        else if (eqIt is Weapon eqWep && string.Equals(NormalizeCaliber(eqWep.AmmoCaliber), cal, StringComparison.OrdinalIgnoreCase) && eqWep.Chambers != null)
                        {
                            haveLoadedInKeptMags += eqWep.Chambers.Count(ch => ch?.ContainedItem is Ammo);
                        }
                    }
                    foreach (var stMag in availableItems.OfType<Magazine>())
                    {
                        if (usedIds.Contains(stMag.Id) && stMag.Count > 0)
                        {
                            var firstRound = stMag.Cartridges?.Items?.OfType<Ammo>().FirstOrDefault();
                            if (firstRound != null && string.Equals(NormalizeCaliber(firstRound.Caliber), cal, StringComparison.OrdinalIgnoreCase))
                                haveLoadedInKeptMags += stMag.Count;
                        }
                    }

                    int totalHaveRounds = haveStashOrExcess + haveEquippedLoose + haveLoadedInKeptMags;
                    if (totalHaveRounds < totalWantRounds)
                    {
                        int missingRounds = totalWantRounds - totalHaveRounds;
                        string? bestAmmoTpl = preferredLooseTpl;
                        bestAmmoTpl ??= snap.ContainerItems.Keys
                            .FirstOrDefault(k => factory.ItemTemplates.TryGetValue(k, out var t) && t is AmmoTemplate at && string.Equals(NormalizeCaliber(at.Caliber), cal, StringComparison.OrdinalIgnoreCase));
                        bestAmmoTpl ??= availableItems.OfType<Ammo>()
                            .Where(a => string.Equals(NormalizeCaliber(a.Caliber), cal, StringComparison.OrdinalIgnoreCase))
                            .OrderByDescending(a => a.PenetrationPower)
                            .Select(a => a.StringTemplateId)
                            .FirstOrDefault();
                        bestAmmoTpl ??= factory.ItemTemplates.Values.OfType<AmmoTemplate>()
                            .Where(at => string.Equals(NormalizeCaliber(at.Caliber), cal, StringComparison.OrdinalIgnoreCase))
                            .OrderByDescending(at => at.PenetrationPower)
                            .Select(at => at._id.ToString())
                            .FirstOrDefault();
                        if (!string.IsNullOrEmpty(bestAmmoTpl))
                            missingCounts[bestAmmoTpl!] = missingCounts.TryGetValue(bestAmmoTpl!, out int mc) ? mc + missingRounds : missingRounds;
                    }
                }
            }

            // Remaining exact stackable items (non-weapon-caliber ammo or stackable consumables)
            foreach (var kv in exactStackNeedByTpl)
            {
                if (handledAmmoTpls.Contains(kv.Key)) continue;
                int equippedStackCount = 0;
                foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
                {
                    if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci && ci.Grids != null)
                        equippedStackCount += ci.Grids.SelectMany(g => g.Items).Where(x => x != null && x.StringTemplateId == kv.Key).Sum(x => x.StackObjectsCount);
                }
                int stashStackCount = stash.GetAllItems().Where(x => x != null && !ReferenceEquals(x, stash) && x.StringTemplateId == kv.Key).Sum(x => x.StackObjectsCount);
                int alreadyBuying = missingCounts.TryGetValue(kv.Key, out int mc) ? mc : 0;
                int totalHaveOrQueued = equippedStackCount + stashStackCount + alreadyBuying;
                if (totalHaveOrQueued < kv.Value)
                    missingCounts[kv.Key] = alreadyBuying + (kv.Value - totalHaveOrQueued);
            }

            if (missingCounts.Count == 0)
            {
                await ApplyLoadoutSnapshotAsync(snap, buyMissing: false, missingCounts);
                return;
            }

            var childTplsByContainer = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (snap.ExactContainerItems != null && snap.Slots != null)
            {
                foreach (var exEntry in snap.ExactContainerItems)
                {
                    if (exEntry == null || string.IsNullOrEmpty(exEntry.ContainerSlot) || string.IsNullOrEmpty(exEntry.TplId)) continue;
                    if (snap.Slots.TryGetValue(exEntry.ContainerSlot, out var contTpl) && !string.IsNullOrEmpty(contTpl))
                    {
                        if (!childTplsByContainer.TryGetValue(contTpl, out var chList))
                        {
                            chList = new List<string>();
                            childTplsByContainer[contTpl] = chList;
                        }
                        chList.Add(exEntry.TplId);
                    }
                }
            }

            CustomMissingBuyWindow.Open(
                title,
                missingCounts.Select(kv => (kv.Key, kv.Value)),
                _invController,
                _canvasRoot,
                _font,
                async _ =>
                {
                    await ApplyLoadoutSnapshotAsync(snap, buyMissing: false, new Dictionary<string, int>());
                },
                childTplsByContainer: childTplsByContainer);
            }
            finally
            {
                _isLoadoutBusy = false;
            }
        }

        private static void CollectMissingModsForExistingWeapon(
            CompoundItem existing, WeaponBuildNode tree,
            List<Item> availableItems, HashSet<string> usedIds, Dictionary<string, int> missingCounts)
        {
            if (tree?.Slots == null) return;
            foreach (var kv in tree.Slots)
            {
                var sl = existing.Slots?.FirstOrDefault(s => s != null && s.ID == kv.Key);
                var curMod = sl?.ContainedItem;
                if (curMod != null && curMod.StringTemplateId == kv.Value.TplId)
                {
                    if (curMod is CompoundItem subCi)
                        CollectMissingModsForExistingWeapon(subCi, kv.Value, availableItems, usedIds, missingCounts);
                    continue;
                }

                var found = availableItems.FirstOrDefault(i => i.StringTemplateId == kv.Value.TplId && !usedIds.Contains(i.Id));
                if (found != null)
                    usedIds.Add(found.Id);
                else
                    missingCounts[kv.Value.TplId] = missingCounts.TryGetValue(kv.Value.TplId, out int c) ? c + 1 : 1;

                if (found is CompoundItem foundCi)
                    CollectMissingModsForExistingWeapon(foundCi, kv.Value, availableItems, usedIds, missingCounts);
                else
                    CollectMissingWeaponParts(kv.Value, availableItems, usedIds, missingCounts, skipRoot: true);
            }
        }

        private static Item? BuildPreviewItemFromTree(EFT.ItemFactory factory, WeaponBuildNode tree)
        {
            var item = factory.CreateItem(MongoID.Generate(), tree.TplId, null);
            if (item is CompoundItem ci && ci.Slots != null && tree.Slots != null)
            {
                foreach (var kv in tree.Slots)
                {
                    if (kv.Value == null) continue;
                    var sl = ci.Slots.FirstOrDefault(s => s != null && s.ID == kv.Key);
                    if (sl == null) continue;
                    var child = BuildPreviewItemFromTree(factory, kv.Value);
                    if (child != null)
                    {
                        try { sl.AddWithoutRestrictions(child); } catch { }
                    }
                }
            }
            return item;
        }

        private EFT.InventoryLogic.InventoryEquipment? BuildPreviewEquipmentForSnapshot(RaidLoadoutSnapshot? snap, CompoundItem? mannequin = null)
        {
            var realEq = _invController?.Inventory?.Equipment ?? _profile?.Inventory?.Equipment;
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (realEq == null || factory == null) return null;

            var prevEq = factory.CreateItem(MongoID.Generate(), realEq.StringTemplateId, null) as EFT.InventoryLogic.InventoryEquipment;
            if (prevEq == null) return null;

            if (mannequin?.Slots != null)
            {
                foreach (var st in SavedSlots)
                {
                    var mSlot = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, st.ToString(), StringComparison.OrdinalIgnoreCase));
                    if (mSlot?.ContainedItem == null) continue;
                    var pSlot = prevEq.GetSlot(st);
                    if (pSlot == null) continue;
                    try
                    {
                        if (pSlot.ContainedItem != null) pSlot.RemoveItemWithoutRestrictions();
                        pSlot.AddWithoutRestrictions(mSlot.ContainedItem.CloneItem());
                    }
                    catch { }
                }
                if (prevEq.GetSlot(EquipmentSlot.Pockets)?.ContainedItem == null)
                {
                    var realPockets = realEq.GetSlot(EquipmentSlot.Pockets)?.ContainedItem;
                    if (realPockets != null)
                    {
                        var pocketsTplItem = factory.CreateItem(MongoID.Generate(), realPockets.StringTemplateId, null);
                        if (pocketsTplItem != null)
                        {
                            try { prevEq.GetSlot(EquipmentSlot.Pockets)?.AddWithoutRestrictions(pocketsTplItem); } catch { }
                        }
                    }
                }
                return prevEq;
            }

            if (snap == null) return prevEq;
            foreach (var kv in snap.Slots)
            {
                if (!Enum.TryParse<EquipmentSlot>(kv.Key, out var st)) continue;
                var pSlot = prevEq.GetSlot(st);
                if (pSlot == null) continue;

                Item? created = null;
                if (snap.WeaponTrees != null && snap.WeaponTrees.TryGetValue(kv.Key, out var wTree) && wTree != null)
                    created = BuildPreviewItemFromTree(factory, wTree);
                created ??= factory.GetPresetItem(kv.Value) ?? factory.CreateItem(MongoID.Generate(), kv.Value, null);
                if (created == null) continue;
                try
                {
                    if (pSlot.ContainedItem != null) pSlot.RemoveItemWithoutRestrictions();
                    pSlot.AddWithoutRestrictions(created);
                }
                catch { }
            }
            if (prevEq.GetSlot(EquipmentSlot.Pockets)?.ContainedItem == null)
            {
                var realPockets = realEq.GetSlot(EquipmentSlot.Pockets)?.ContainedItem;
                if (realPockets != null)
                {
                    var pocketsTplItem = factory.CreateItem(MongoID.Generate(), realPockets.StringTemplateId, null);
                    if (pocketsTplItem != null)
                    {
                        try { prevEq.GetSlot(EquipmentSlot.Pockets)?.AddWithoutRestrictions(pocketsTplItem); } catch { }
                    }
                }
            }
            if (snap.SpecialSlots != null && snap.SpecialSlots.Count > 0 &&
                prevEq.GetSlot(EquipmentSlot.Pockets)?.ContainedItem is CompoundItem pkCi && pkCi.Slots != null)
            {
                foreach (var kv in snap.SpecialSlots)
                {
                    var spSlot = pkCi.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, kv.Key, StringComparison.OrdinalIgnoreCase));
                    if (spSlot == null) continue;
                    var spItem = factory.GetPresetItem(kv.Value) ?? factory.CreateItem(MongoID.Generate(), kv.Value, null);
                    if (spItem != null)
                    {
                        try { if (spSlot.ContainedItem != null) spSlot.RemoveItemWithoutRestrictions(); spSlot.AddWithoutRestrictions(spItem); } catch { }
                    }
                }
            }
            if (snap.ExactContainerItems != null && snap.ExactContainerItems.Count > 0)
            {
                foreach (var entry in snap.ExactContainerItems)
                {
                    if (!Enum.TryParse<EquipmentSlot>(entry.ContainerSlot, out var cSlot)) continue;
                    if (prevEq.GetSlot(cSlot)?.ContainedItem is not CompoundItem ci || ci.Grids == null) continue;
                    var ciItem = factory.GetPresetItem(entry.TplId) ?? factory.CreateItem(MongoID.Generate(), entry.TplId, null);
                    if (ciItem == null) continue;
                    ciItem.StackObjectsCount = Math.Clamp(entry.Count, 1, Math.Max(1, ciItem.StackMaxSize));
                    var targetGrid = ci.Grids.FirstOrDefault(g => g != null && string.Equals(g.ID, entry.GridId, StringComparison.OrdinalIgnoreCase))
                                     ?? ci.Grids.FirstOrDefault(g => g != null);
                    if (targetGrid == null) continue;
                    var exactLoc = new LocationInGrid(entry.X, entry.Y, entry.Vertical ? ItemRotation.Vertical : ItemRotation.Horizontal);
                    bool placed = false;
                    try
                    {
                        var ar = targetGrid.AddItemWithoutRestrictions(ciItem, exactLoc);
                        placed = ar.Succeeded;
                    }
                    catch { }
                    if (!placed)
                    {
                        foreach (var g in ci.Grids)
                        {
                            if (g == null) continue;
                            var freeLoc = g.FindFreeSpace(ciItem);
                            if (freeLoc != null)
                            {
                                try { var ar2 = g.AddItemWithoutRestrictions(ciItem, freeLoc); if (ar2.Succeeded) { placed = true; break; } } catch { }
                            }
                        }
                    }
                }
            }
            else if (snap.ContainerItems != null && snap.ContainerItems.Count > 0)
            {
                var targetContainers = new List<CompoundItem>();
                foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
                {
                    if (prevEq.GetSlot(st)?.ContainedItem is CompoundItem ci)
                        targetContainers.Add(ci);
                }
                foreach (var kv in snap.ContainerItems)
                {
                    int rem = kv.Value;
                    while (rem > 0)
                    {
                        var ciItem = factory.GetPresetItem(kv.Key) ?? factory.CreateItem(MongoID.Generate(), kv.Key, null);
                        if (ciItem == null) break;
                        int put = Math.Min(rem, Math.Max(1, ciItem.StackMaxSize));
                        ciItem.StackObjectsCount = put;
                        bool placed = false;
                        foreach (var tc in targetContainers)
                        {
                            if (tc.Grids == null) continue;
                            foreach (var g in tc.Grids)
                            {
                                var loc = g.FindFreeSpace(ciItem);
                                if (loc != null)
                                {
                                    try { var ar = g.AddItemWithoutRestrictions(ciItem, loc); if (ar.Succeeded) { placed = true; break; } } catch { }
                                }
                            }
                            if (placed) break;
                        }
                        rem -= put;
                        if (!placed) break;
                    }
                }
            }
            return prevEq;
        }

        private void ShowGearPresetsPopup()
        {
            if (_gearPresetsPopup != null) { Destroy(_gearPresetsPopup); _gearPresetsPopup = null; return; }
            if (CustomDragState.IsScavSelected) return;

            var presets = LoadGearPresets(_profile);
            var popup = FastMenuWidgets.CreatePanel("GearPresetsPopup", _canvasRoot,
                new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f),
                new Color(0.045f, 0.05f, 0.06f, 0.99f), FastMenuWidgets.BorderOlive);
            _gearPresetsPopup = popup;
            popup.transform.SetAsLastSibling();

            // Draggable header bar
            var headerBar = FastMenuWidgets.CreatePanel("PresetsHeaderBar", popup.transform,
                new Vector2(0f, 0.93f), new Vector2(1f, 1f),
                new Color(0.07f, 0.075f, 0.085f, 1f), FastMenuWidgets.BorderOlive);
            var dragger = headerBar.AddComponent<CustomWindowDragHeader>();
            dragger.TargetWindow = popup.GetComponent<RectTransform>();

            FastMenuWidgets.CreateText(headerBar.transform, _font, Loc.T("ПОЛНЫЕ ПРЕСЕТЫ СНАРЯЖЕНИЯ  <size=12><color=#8C8678>(перетаскивайте за заголовок)</color></size>", "FULL GEAR PRESETS  <size=12><color=#8C8678>(drag by header)</color></size>"), 13.5f,
                new Vector2(0.02f, 0f), new Vector2(0.90f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(headerBar.transform, _font, "✕", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => { Destroy(popup); _gearPresetsPopup = null; });
            var clrt = closeBtn.GetComponent<RectTransform>();
            clrt.anchorMin = new Vector2(0.955f, 0.12f);
            clrt.anchorMax = new Vector2(0.992f, 0.88f);
            clrt.offsetMin = Vector2.zero;
            clrt.offsetMax = Vector2.zero;

            // 1. Left Column (0.01 .. 0.27 X): 3D Character Model Preview
            var modelCol = FastMenuWidgets.CreatePanel("Preset3DModelCol", popup.transform,
                new Vector2(0.01f, 0.02f), new Vector2(0.27f, 0.915f),
                new Color(0.03f, 0.035f, 0.04f, 0.98f), FastMenuWidgets.BorderOlive);
            modelCol.AddComponent<RectMask2D>();
            var modelTitleTxt = FastMenuWidgets.CreateText(modelCol.transform, _font, Loc.T("ПРОСМОТР 3D", "3D PREVIEW"), 12f,
                new Vector2(0.04f, 0.94f), new Vector2(0.96f, 0.995f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
            var modelHost = FastMenuWidgets.CreateRect("Preset3DHost", modelCol.transform,
                new Vector2(0f, 0f), new Vector2(1f, 0.935f), Color.clear);

            // 2. Middle Column (0.28 .. 0.60 X): Visual Equipment Slots of Selected Preset
            var slotsCol = FastMenuWidgets.CreatePanel("PresetSlotsCol", popup.transform,
                new Vector2(0.28f, 0.02f), new Vector2(0.60f, 0.915f),
                new Color(0.035f, 0.04f, 0.045f, 0.98f), FastMenuWidgets.BorderOlive);
            slotsCol.AddComponent<RectMask2D>();
            var slotsHeaderTxt = FastMenuWidgets.CreateText(slotsCol.transform, _font, Loc.T("НАДЕТО В ПРЕСЕТЕ", "EQUIPPED IN PRESET"), 12f,
                new Vector2(0.03f, 0.94f), new Vector2(0.97f, 0.995f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            var (slotsScrollGo, slotsContent) = FastMenuWidgets.CreateVerticalScroll(slotsCol.transform, "PresetSlotsScroll");
            var ssrt = slotsScrollGo.GetComponent<RectTransform>();
            ssrt.anchorMin = new Vector2(0.015f, 0.09f);
            ssrt.anchorMax = new Vector2(0.985f, 0.935f);
            ssrt.offsetMin = Vector2.zero;
            ssrt.offsetMax = Vector2.zero;
            var containerSummaryTxt = FastMenuWidgets.CreateText(slotsCol.transform, _font, "", 12f,
                new Vector2(0.03f, 0.01f), new Vector2(0.97f, 0.085f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);

            // 3. Right Column (0.61 .. 0.99 X): Save Current + Presets & Mannequins List
            var rightCol = FastMenuWidgets.CreatePanel("PresetsListCol", popup.transform,
                new Vector2(0.61f, 0.02f), new Vector2(0.99f, 0.915f),
                new Color(0.04f, 0.045f, 0.052f, 0.98f), FastMenuWidgets.BorderOlive);

            var nameField = FastMenuWidgets.CreateInputField(rightCol.transform, _font, Loc.T($"Пресет {presets.Count + 1}", $"Preset {presets.Count + 1}"), 11.5f,
                new Vector2(0.025f, 0.91f), new Vector2(0.62f, 0.98f));
            nameField.text = Loc.T($"Пресет {presets.Count + 1}", $"Preset {presets.Count + 1}");

            var saveBtn = FastMenuWidgets.CreateButton(rightCol.transform, _font, Loc.T("СОХРАНИТЬ ТЕКУЩИЙ", "SAVE CURRENT"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    var equip = _invController?.Inventory?.Equipment;
                    if (equip == null) return;
                    string pName = string.IsNullOrWhiteSpace(nameField.text) ? Loc.T($"Пресет {presets.Count + 1}", $"Preset {presets.Count + 1}") : nameField.text.Trim();
                    var list = LoadGearPresets(_profile);
                    list.RemoveAll(p => string.Equals(p.Name, pName, StringComparison.OrdinalIgnoreCase));
                    list.Insert(0, new GearPresetEntry { Name = pName, Snapshot = CaptureCurrentSnapshot(equip) });
                    SaveGearPresets(_profile, list);
                    Destroy(popup);
                    _gearPresetsPopup = null;
                    ShowGearPresetsPopup();
                });
            var sbrt = saveBtn.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(0.64f, 0.91f);
            sbrt.anchorMax = new Vector2(0.975f, 0.98f);
            sbrt.offsetMin = Vector2.zero;
            sbrt.offsetMax = Vector2.zero;

            var (scroll, content) = FastMenuWidgets.CreateVerticalScroll(rightCol.transform, "PresetsList");
            var scrt = scroll.GetComponent<RectTransform>();
            scrt.anchorMin = new Vector2(0.02f, 0.02f);
            scrt.anchorMax = new Vector2(0.98f, 0.89f);
            scrt.offsetMin = Vector2.zero;
            scrt.offsetMax = Vector2.zero;
            var cvlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            cvlg.padding = new RectOffset(4, 8, 4, 4);
            cvlg.spacing = 6f;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var rowImages = new List<(GameObject Row, Image Bg, Color NormalBg)>();

            void RenderSelectedPresetPreview(string title, RaidLoadoutSnapshot? snap, CompoundItem? mannequin, GameObject? selectedRow)
            {
                foreach (var (rGo, rBg, normCol) in rowImages)
                {
                    if (rBg != null)
                        rBg.color = rGo == selectedRow ? new Color(0.18f, 0.20f, 0.14f, 0.98f) : normCol;
                }

                modelTitleTxt.text = title;
                slotsHeaderTxt.text = $"{Loc.T("СНАРЯЖЕНИЕ:", "GEAR:")} {title}";

                for (int i = modelHost.transform.childCount - 1; i >= 0; i--)
                    DestroyImmediate(modelHost.transform.GetChild(i).gameObject);
                for (int i = slotsContent.childCount - 1; i >= 0; i--)
                    DestroyImmediate(slotsContent.GetChild(i).gameObject);

                var prevEq = BuildPreviewEquipmentForSnapshot(snap, mannequin);
                if (prevEq != null && _profile != null)
                {
                    FastMenuWidgetsHelper.CreateCharacter3DPreview(modelHost.transform, _profile, _invController, _font, prevEq);
                    modelTitleTxt.transform.SetAsLastSibling();
                }

                const float cellSz = 42f;
                const float colStep = 94f;
                const float rowStep = 92f;
                slotsContent.anchorMin = new Vector2(0f, 1f);
                slotsContent.anchorMax = new Vector2(1f, 1f);
                slotsContent.pivot = new Vector2(0.5f, 1f);
                slotsContent.offsetMin = Vector2.zero;
                slotsContent.offsetMax = Vector2.zero;

                var slotsBoard = FastMenuWidgets.CreateRect("PresetSlotsBoard", slotsContent,
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Color.clear);
                var sbrt2 = slotsBoard.GetComponent<RectTransform>();
                sbrt2.pivot = new Vector2(0.5f, 1f);
                sbrt2.anchoredPosition = new Vector2(0f, -6f);
                sbrt2.sizeDelta = new Vector2(284f, 464f);

                void SpawnPreviewSlot(string slotTitle, EquipmentSlot st, float x, float y, int cw, int ch)
                {
                    float w = cw * cellSz;
                    float h = ch * cellSz;
                    var it = prevEq?.GetSlot(st)?.ContainedItem;

                    var box = FastMenuWidgets.CreatePanel($"PSlot_{st}", slotsBoard.transform,
                        new Vector2(0f, 1f), new Vector2(0f, 1f),
                        FastMenuWidgets.SlotBg, it != null ? FastMenuWidgets.GetItemBorderColor(it) : FastMenuWidgets.BorderOlive);
                    var brt = box.GetComponent<RectTransform>();
                    brt.pivot = new Vector2(0f, 1f);
                    brt.anchoredPosition = new Vector2(x, y);
                    brt.sizeDelta = new Vector2(w, h);

                    FastMenuWidgets.CreateText(box.transform, _font, slotTitle, 12f,
                        new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.98f),
                        TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);

                    if (it != null)
                    {
                        var iconGo = FastMenuWidgets.CreateRect("Icon", box.transform,
                            new Vector2(0.06f, 0.16f), new Vector2(0.94f, 0.80f), Color.white);
                        var iimg = iconGo.GetComponent<Image>();
                        iimg.preserveAspect = true;
                        iimg.raycastTarget = false;
                        CustomDragState.BindItemIcon(iimg, it);
                        FastMenuWidgets.AttachArmorClassBadge(box.transform, it, _font, 12f);

                        var nameLbl = FastMenuWidgets.CreateText(box.transform, _font, it.LocalizedShortName(), 12f,
                            new Vector2(0.04f, 0.01f), new Vector2(0.96f, 0.22f),
                            TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                        nameLbl.enableWordWrapping = false;
                        nameLbl.overflowMode = TextOverflowModes.Ellipsis;

                        var hover = box.AddComponent<RagfairOfferHover>();
                        hover.Item = it;
                        hover.CanvasRoot = _canvasRoot;
                        hover.Font = _font;
                    }
                    else
                    {
                        FastMenuWidgets.CreateText(box.transform, _font, "—", 12f,
                            new Vector2(0.1f, 0.15f), new Vector2(0.9f, 0.75f),
                            TextAlignmentOptions.Center, new Color(0.35f, 0.35f, 0.38f, 0.6f));
                    }
                }

                SpawnPreviewSlot(Loc.Eft("helmet_ears"), EquipmentSlot.Earpiece, 6f, 0f, 2, 2);
                SpawnPreviewSlot(Loc.Eft("Head").ToUpperInvariant(), EquipmentSlot.Headwear, 6f + colStep, 0f, 2, 2);
                SpawnPreviewSlot(Loc.Eft("Armor Zone HeadCommon"), EquipmentSlot.FaceCover, 6f + colStep * 2f, 0f, 2, 2);

                SpawnPreviewSlot(Loc.Eft("ArmBand", "ПОВЯЗКА", "ARMBAND").ToUpperInvariant(), EquipmentSlot.ArmBand, 6f, -rowStep, 1, 1);
                SpawnPreviewSlot(Loc.Eft("Armor"), EquipmentSlot.ArmorVest, 6f + colStep, -rowStep, 2, 2);
                SpawnPreviewSlot(Loc.Eft("Eyewear").ToUpperInvariant(), EquipmentSlot.Eyewear, 6f + colStep * 2f, -rowStep, 2, 1);

                SpawnPreviewSlot(Loc.Eft("On sling", "НА РЕМНЕ", "ON SLING").ToUpperInvariant(), EquipmentSlot.FirstPrimaryWeapon, 6f, -rowStep * 2f, 4, 2);
                SpawnPreviewSlot(Loc.Eft("Holster").ToUpperInvariant(), EquipmentSlot.Holster, 6f + colStep * 2f, -rowStep * 2f, 2, 2);

                SpawnPreviewSlot(Loc.Eft("On back", "НА СПИНЕ", "ON BACK").ToUpperInvariant(), EquipmentSlot.SecondPrimaryWeapon, 6f, -rowStep * 3f, 4, 2);
                SpawnPreviewSlot(Loc.Eft("Scabbard").ToUpperInvariant(), EquipmentSlot.Scabbard, 6f + colStep * 2f, -rowStep * 3f, 2, 2);

                SpawnPreviewSlot(Loc.Eft("Tactical rig", "РАЗГРУЗКА", "TACTICAL RIG").ToUpperInvariant(), EquipmentSlot.TacticalVest, 6f, -rowStep * 4f, 2, 2);
                SpawnPreviewSlot(Loc.Eft("Backpack").ToUpperInvariant(), EquipmentSlot.Backpack, 6f + colStep, -rowStep * 4f, 2, 2);
                SpawnPreviewSlot(Loc.Eft("Secured container", "ПОДСУМОК", "SECURED CONTAINER").ToUpperInvariant(), EquipmentSlot.SecuredContainer, 6f + colStep * 2f, -rowStep * 4f, 2, 2);

                // Collect container items (Rig / Pockets / Backpack) for visual display below slots
                var containerPreviewItems = new List<(string TplId, int Count, Item? LiveItem)>();
                if (snap != null && snap.ContainerItems.Count > 0)
                {
                    foreach (var kv in snap.ContainerItems)
                        containerPreviewItems.Add((kv.Key, kv.Value, null));
                    containerSummaryTxt.text = Loc.T($"В разгрузке/карманах/рюкзаке: <color=#E0C060>{snap.ContainerItems.Values.Sum()} предм.</color>", $"In rig/pockets/backpack: <color=#E0C060>{snap.ContainerItems.Values.Sum()} items</color>");
                }
                else if (mannequin != null)
                {
                    foreach (var st in new[] { "TacticalVest", "Backpack", "Pockets" })
                    {
                        var ms = mannequin.Slots?.FirstOrDefault(s => s != null && string.Equals(s.ID, st, StringComparison.OrdinalIgnoreCase));
                        if (ms?.ContainedItem is CompoundItem ci && ci.Grids != null)
                        {
                            foreach (var gi in ci.Grids.SelectMany(g => g.Items))
                                containerPreviewItems.Add((gi.TemplateId, gi.StackObjectsCount, gi));
                        }
                    }
                    containerSummaryTxt.text = containerPreviewItems.Count > 0
                        ? $"Внутри разгрузки/рюкзака: <color=#E0C060>{containerPreviewItems.Sum(x => x.Count)} предм.</color>"
                        : "";
                }
                else
                {
                    containerSummaryTxt.text = "";
                }

                float totalBoardH = 472f;
                if (prevEq != null)
                {
                    float curY = -472f;
                    const float pCell = 36f;

                    void AddSectionLabel(string text)
                    {
                        var hGo = FastMenuWidgets.CreateRect("PresetSecHdr", slotsContent,
                            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Color.clear);
                        var hrt = hGo.GetComponent<RectTransform>();
                        hrt.pivot = new Vector2(0.5f, 1f);
                        hrt.anchoredPosition = new Vector2(0f, curY);
                        hrt.sizeDelta = new Vector2(284f, 20f);
                        FastMenuWidgets.CreateText(hGo.transform, _font, text, 12f,
                            Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                        curY -= 22f;
                    }

                    // 1. Pockets & 3 Special Slots
                    if (prevEq.GetSlot(EquipmentSlot.Pockets)?.ContainedItem is CompoundItem pocketsCi)
                    {
                        AddSectionLabel(Loc.T("КАРМАНЫ  /  СПЕЦСЛОТЫ", "POCKETS  /  SPECIAL SLOTS"));
                        float pMaxH = pCell;
                        if (pocketsCi.Grids != null)
                            foreach (var g in pocketsCi.Grids) pMaxH = Math.Max(pMaxH, g.GridHeight * pCell);
                        var pRow = FastMenuWidgets.CreateRect("PresetPocketsRow", slotsContent,
                            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Color.clear);
                        var prt = pRow.GetComponent<RectTransform>();
                        prt.pivot = new Vector2(0.5f, 1f);
                        prt.anchoredPosition = new Vector2(0f, curY);
                        prt.sizeDelta = new Vector2(284f, pMaxH);

                        float px = 0f;
                        if (pocketsCi.Grids != null)
                        {
                            foreach (var g in pocketsCi.Grids)
                            {
                                float gw = g.GridWidth * pCell;
                                float gh = g.GridHeight * pCell;
                                RenderSubGrid(g, pRow.transform, new Vector2(px, 0f), gw, gh, readOnly: true, cellPx: pCell);
                                px += gw + 4f;
                            }
                        }
                        if (pocketsCi.Slots != null)
                        {
                            px += 6f;
                            foreach (var spSlot in pocketsCi.Slots.Take(3))
                            {
                                var sGo = FastMenuWidgets.CreatePanel($"PSpec_{spSlot.Name}", pRow.transform,
                                    new Vector2(0f, 1f), new Vector2(0f, 1f), FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                                var srt = sGo.GetComponent<RectTransform>();
                                srt.pivot = new Vector2(0f, 1f);
                                srt.anchoredPosition = new Vector2(px, 0f);
                                srt.sizeDelta = new Vector2(pCell, pCell);
                                if (spSlot.ContainedItem != null)
                                    SpawnSlotItem(sGo.transform, spSlot.ContainedItem, readOnly: true);
                                px += pCell + 4f;
                            }
                        }
                        curY -= pMaxH + 10f;
                    }

                    // 2. Tactical Vest, Backpack, Secured Container grids (точное расположение ячеек как на персонаже)
                    foreach (var (cSlot, cTitle) in new[]
                    {
                        (EquipmentSlot.TacticalVest, Loc.Eft("TACTICAL RIG", "РАЗГРУЗКА", "TACTICAL RIG")),
                        (EquipmentSlot.Backpack, Loc.Eft("BACKPACK", "РЮКЗАК", "BACKPACK")),
                        (EquipmentSlot.SecuredContainer, Loc.Eft("POUCH", "ПОДСУМОК", "POUCH"))
                    })
                    {
                        if (prevEq.GetSlot(cSlot)?.ContainedItem is not CompoundItem ci || ci.Grids == null || ci.Grids.Length == 0)
                            continue;
                        AddSectionLabel($"{cTitle}: {ci.LocalizedShortName()}");
                        var packed = FastMenuWidgets.PackContainerGrids(ci, pCell, 284f, 4f, out _, out float packH);
                        float totalCH = packed.Count > 0 ? packed.Max(p => p.Y + p.H) : Math.Max(pCell, packH);
                        var cRow = FastMenuWidgets.CreateRect($"PresetCont_{cSlot}", slotsContent,
                            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Color.clear);
                        var crt = cRow.GetComponent<RectTransform>();
                        crt.pivot = new Vector2(0.5f, 1f);
                        crt.anchoredPosition = new Vector2(0f, curY);
                        crt.sizeDelta = new Vector2(284f, totalCH);

                        foreach (var (g, gx, gy, gw, gh) in packed)
                            RenderSubGrid(g, cRow.transform, new Vector2(gx, -gy), gw, gh, readOnly: true, cellPx: pCell);

                        curY -= totalCH + 10f;
                    }
                    totalBoardH = Math.Abs(curY) + 12f;
                }

                slotsContent.sizeDelta = new Vector2(0f, totalBoardH);
            }

            var mannequins = new List<(int Index, CompoundItem Mannequin)>();
            var standArea = CustomDragState.EftSession?.GetHideoutAreasInfo()?
                .FirstOrDefault(a => a != null && a.AreaType == EAreaType.EquipmentPresetsStand);
            if (standArea != null && standArea.Level > 0 &&
                _invController?.Inventory?.HideoutAreaStashes != null &&
                _invController.Inventory.HideoutAreaStashes.TryGetValue(EAreaType.EquipmentPresetsStand, out var standStash) &&
                standStash?.Slots != null)
            {
                var mSlots = standStash.Slots.Where(s => s != null).ToList();
                int maxM = Math.Min(mSlots.Count, Math.Clamp(standArea.Level, 1, 3));
                for (int mi = 0; mi < maxM; mi++)
                {
                    if (mSlots[mi].ContainedItem is CompoundItem man)
                        mannequins.Add((mi + 1, man));
                }
            }

            Action? selectFirstAction = null;

            if (presets.Count == 0 && mannequins.Count == 0)
            {
                FastMenuWidgets.CreateText(content, _font, Loc.T("Нет сохранённых пресетов.\nНаденьте нужный комплект (броня, шлем, уши, разгрузка, рюкзак, медицина, оружие) и нажмите «СОХРАНИТЬ ТЕКУЩИЙ».", "No saved presets.\nEquip your desired gear (armor, helmet, ears, rig, backpack, meds, weapon) and click \"SAVE CURRENT\"."), 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim)
                    .gameObject.AddComponent<LayoutElement>().preferredHeight = 90f;

                var curEq = _invController?.Inventory?.Equipment;
                if (curEq != null)
                    RenderSelectedPresetPreview(Loc.T("ТЕКУЩЕЕ СНАРЯЖЕНИЕ", "CURRENT EQUIPMENT"), CaptureCurrentSnapshot(curEq), null, null);
                return;
            }

            foreach (var (mIdx, man) in mannequins)
            {
                var capturedMan = man;
                int capIdx = mIdx;
                Color normBg = new Color(0.09f, 0.10f, 0.08f, 0.96f);
                var row = FastMenuWidgets.CreatePanel($"Preset_Mannequin_{mIdx}", content, Vector2.zero, Vector2.one,
                    normBg, FastMenuWidgets.TextGold);
                var rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 46f;
                rle.minHeight = 46f;
                rowImages.Add((row, row.GetComponent<Image>(), normBg));

                int mItemsCount = capturedMan.Slots?.Count(s => s?.ContainedItem != null) ?? 0;
                var selectBtn = FastMenuWidgets.CreateButton(row.transform, _font,
                    Loc.T($"МАНЕКЕН {mIdx}  <color=#8C8678>({mItemsCount} слот.)</color>", $"MANNEQUIN {mIdx}  <color=#8C8678>({mItemsCount} slots)</color>"), 11f,
                    Color.clear, FastMenuWidgets.TextGold, () =>
                        RenderSelectedPresetPreview(Loc.T($"МАНЕКЕН {capIdx}", $"MANNEQUIN {capIdx}"), null, capturedMan, row));
                var sTxt = selectBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (sTxt != null) sTxt.alignment = TextAlignmentOptions.MidlineLeft;
                var slrt = selectBtn.GetComponent<RectTransform>();
                slrt.anchorMin = new Vector2(0.02f, 0.08f);
                slrt.anchorMax = new Vector2(0.56f, 0.92f);
                slrt.offsetMin = Vector2.zero;
                slrt.offsetMax = Vector2.zero;

                selectFirstAction ??= () => RenderSelectedPresetPreview(Loc.T($"МАНЕКЕН {capIdx}", $"MANNEQUIN {capIdx}"), null, capturedMan, row);

                var swapBtn = FastMenuWidgets.CreateButton(row.transform, _font, Loc.Eft("Exchange"), 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, async () =>
                    {
                        Destroy(popup);
                        _gearPresetsPopup = null;
                        await SwapWithMannequinAsync(capturedMan);
                    });
                var swrt = swapBtn.GetComponent<RectTransform>();
                swrt.anchorMin = new Vector2(0.58f, 0.14f);
                swrt.anchorMax = new Vector2(0.77f, 0.86f);
                swrt.offsetMin = Vector2.zero;
                swrt.offsetMax = Vector2.zero;

                var equipBtn = FastMenuWidgets.CreateButton(row.transform, _font, Loc.Eft("EQUIP"), 12f,
                    FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                    {
                        Destroy(popup);
                        _gearPresetsPopup = null;
                        await EquipFromMannequinAsync(capturedMan);
                    });
                var eqrt = equipBtn.GetComponent<RectTransform>();
                eqrt.anchorMin = new Vector2(0.79f, 0.14f);
                eqrt.anchorMax = new Vector2(0.98f, 0.86f);
                eqrt.offsetMin = Vector2.zero;
                eqrt.offsetMax = Vector2.zero;
            }

            foreach (var preset in presets)
            {
                var captured = preset;
                Color normBg = new Color(0.08f, 0.09f, 0.10f, 0.96f);
                var row = FastMenuWidgets.CreatePanel($"Preset_{captured.Name}", content, Vector2.zero, Vector2.one,
                    normBg, FastMenuWidgets.BorderOlive);
                var rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 46f;
                rle.minHeight = 46f;
                rowImages.Add((row, row.GetComponent<Image>(), normBg));

                int slotCount = captured.Snapshot.Slots.Count;
                int itemCount = captured.Snapshot.ContainerItems.Values.Sum();
                var selectBtn = FastMenuWidgets.CreateButton(row.transform, _font,
                    $"{captured.Name}  <size=12><color=#8C8678>({slotCount} {Loc.T("сл.", "sl.")}, +{itemCount})</color></size>", 11f,
                    Color.clear, FastMenuWidgets.TextBeige, () =>
                        RenderSelectedPresetPreview(captured.Name, captured.Snapshot, null, row));
                var sTxt = selectBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (sTxt != null) sTxt.alignment = TextAlignmentOptions.MidlineLeft;
                var slrt = selectBtn.GetComponent<RectTransform>();
                slrt.anchorMin = new Vector2(0.02f, 0.08f);
                slrt.anchorMax = new Vector2(0.58f, 0.92f);
                slrt.offsetMin = Vector2.zero;
                slrt.offsetMax = Vector2.zero;

                selectFirstAction ??= () => RenderSelectedPresetPreview(captured.Name, captured.Snapshot, null, row);

                var applyBtn = FastMenuWidgets.CreateButton(row.transform, _font, Loc.T("ОДЕТЬ / ДОКУПИТЬ", "EQUIP / BUY"), 12f,
                    FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                    {
                        Destroy(popup);
                        _gearPresetsPopup = null;
                        await ApplyLoadoutSnapshotWithCheckAsync(Loc.T($"ПРЕСЕТ: {captured.Name}", $"PRESET: {captured.Name}"), captured.Snapshot);
                    });
                var abrt = applyBtn.GetComponent<RectTransform>();
                abrt.anchorMin = new Vector2(0.60f, 0.14f);
                abrt.anchorMax = new Vector2(0.89f, 0.86f);
                abrt.offsetMin = Vector2.zero;
                abrt.offsetMax = Vector2.zero;

                var delBtn = FastMenuWidgets.CreateButton(row.transform, _font, "✕", 12f,
                    FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () =>
                    {
                        var list = LoadGearPresets(_profile);
                        list.RemoveAll(p => string.Equals(p.Name, captured.Name, StringComparison.OrdinalIgnoreCase));
                        SaveGearPresets(_profile, list);
                        Destroy(popup);
                        _gearPresetsPopup = null;
                        ShowGearPresetsPopup();
                    });
                var dbrt = delBtn.GetComponent<RectTransform>();
                dbrt.anchorMin = new Vector2(0.91f, 0.14f);
                dbrt.anchorMax = new Vector2(0.98f, 0.86f);
                dbrt.offsetMin = Vector2.zero;
                dbrt.offsetMax = Vector2.zero;
            }

            selectFirstAction?.Invoke();
        }

        private static readonly EquipmentSlot[] MannequinTransferSlots =
        {
            EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
            EquipmentSlot.Scabbard, EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover,
            EquipmentSlot.Eyewear, EquipmentSlot.ArmBand, EquipmentSlot.ArmorVest,
            EquipmentSlot.TacticalVest, EquipmentSlot.Backpack
        };

        private async System.Threading.Tasks.Task<bool> MoveItemToStashOrSortingAsync(Item item)
        {
            if (_invController == null || item == null) return false;
            var stashGrid = _invController.Inventory?.Stash?.Grid;
            if (stashGrid != null)
            {
                var loc = stashGrid.FindFreeSpace(item);
                if (loc != null)
                {
                    var mv = ItemManipulator.Move(item, stashGrid.CreateItemAddress(loc), _invController, true);
                    if (mv.Succeeded)
                        return (await _invController.TryRunNetworkTransaction(mv, null)).Succeed;
                }
            }
            var sortGrid = _invController.Inventory?.SortingTable?.Grid;
            if (sortGrid != null)
            {
                var sloc = sortGrid.FindFreeSpace(item);
                if (sloc != null)
                {
                    var mv = ItemManipulator.Move(item, sortGrid.CreateItemAddress(sloc), _invController, true);
                    if (mv.Succeeded)
                        return (await _invController.TryRunNetworkTransaction(mv, null)).Succeed;
                }
            }
            return false;
        }

        private async System.Threading.Tasks.Task EquipFromMannequinAsync(CompoundItem mannequin)
        {
            var equip = _invController?.Inventory?.Equipment;
            if (_invController == null || equip == null || mannequin?.Slots == null) return;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                foreach (var st in MannequinTransferSlots)
                {
                    var pSlot = equip.GetSlot(st);
                    var mSlot = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, st.ToString(), StringComparison.OrdinalIgnoreCase));
                    if (pSlot == null || mSlot == null) continue;
                    if (pSlot.ContainedItem != null)
                        await MoveItemToStashOrSortingAsync(pSlot.ContainedItem);
                    var mItem = mSlot.ContainedItem;
                    if (mItem != null && pSlot.ContainedItem == null && pSlot.CanAccept(mItem))
                    {
                        var mv = ItemManipulator.Move(mItem, pSlot.CreateItemAddress(), _invController, true);
                        if (mv.Succeeded)
                            await _invController.TryRunNetworkTransaction(mv, null);
                    }
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
            }
            Refresh();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private async System.Threading.Tasks.Task SwapWithMannequinAsync(CompoundItem mannequin)
        {
            var equip = _invController?.Inventory?.Equipment;
            if (_invController == null || equip == null || mannequin?.Slots == null) return;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                foreach (var st in MannequinTransferSlots)
                {
                    var pSlot = equip.GetSlot(st);
                    var mSlot = mannequin.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, st.ToString(), StringComparison.OrdinalIgnoreCase));
                    if (pSlot == null || mSlot == null) continue;
                    var pItem = pSlot.ContainedItem;
                    var mItem = mSlot.ContainedItem;
                    if (pItem == null && mItem == null) continue;

                    if (pItem != null && mItem == null)
                    {
                        if (mSlot.CanAccept(pItem))
                        {
                            var mv = ItemManipulator.Move(pItem, mSlot.CreateItemAddress(), _invController, true);
                            if (mv.Succeeded) await _invController.TryRunNetworkTransaction(mv, null);
                        }
                    }
                    else if (pItem == null && mItem != null)
                    {
                        if (pSlot.CanAccept(mItem))
                        {
                            var mv = ItemManipulator.Move(mItem, pSlot.CreateItemAddress(), _invController, true);
                            if (mv.Succeeded) await _invController.TryRunNetworkTransaction(mv, null);
                        }
                    }
                    else if (pItem != null && mItem != null)
                    {
                        if (!await MoveItemToStashOrSortingAsync(pItem)) continue;
                        if (pSlot.ContainedItem == null && pSlot.CanAccept(mItem))
                        {
                            var mvM = ItemManipulator.Move(mItem, pSlot.CreateItemAddress(), _invController, true);
                            if (mvM.Succeeded) await _invController.TryRunNetworkTransaction(mvM, null);
                        }
                        if (mSlot.ContainedItem == null && mSlot.CanAccept(pItem))
                        {
                            var mvP = ItemManipulator.Move(pItem, mSlot.CreateItemAddress(), _invController, true);
                            if (mvP.Succeeded) await _invController.TryRunNetworkTransaction(mvP, null);
                        }
                    }
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
            }
            Refresh();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private void EquipForActiveQuestsAsync()
        {
            if (CustomDragState.IsScavSelected) return;
            var qc = CustomDragState.QuestController;
            var equip = _invController?.Inventory?.Equipment;
            var stash = _invController?.Inventory?.Stash;
            if (qc?.Quests == null || _invController == null || equip == null || stash == null) return;

            var activeQuests = qc.Quests
                .Where(q => q != null && q.QuestStatus == EFT.Quests.EQuestStatus.Started)
                .Where(q =>
                {
                    string qName = q.Template?.Name?.Localized() ?? "";
                    if (qName.Contains("Оружейник", StringComparison.OrdinalIgnoreCase) || qName.Contains("Gunsmith", StringComparison.OrdinalIgnoreCase))
                        return false;
                    return true;
                })
                .ToList();

            var reqTemplateGroups = new List<(string QuestName, string? QuestMap, string[] Candidates)>();
            var reqWeaponCats = new List<(string QuestName, string[] Categories)>();
            var matchedQuestNames = new List<string>();

            var hbQuest = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            var factoryQuest = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var tradersQuest = CustomDragState.TradingSession?.Traders?.Where(t => t != null).ToList() ?? new List<Trader>();
            var stashEquipTpls = new HashSet<string>(
                stash.GetAllItems().Where(i => i != null && i != stash).Select(i => i.StringTemplateId)
                    .Concat(SavedSlots.Select(st => equip.GetSlot(st)?.ContainedItem?.StringTemplateId).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!)),
                StringComparer.OrdinalIgnoreCase);
            var traderTpls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var tr in tradersQuest)
            {
                var tGrid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                if (tGrid == null) continue;
                foreach (var kv in tGrid.ItemCollection)
                    if (kv.Key != null && !string.IsNullOrEmpty(kv.Key.StringTemplateId))
                        traderTpls.Add(kv.Key.StringTemplateId);
            }
            int qPlayerLv = CustomDragState.EftSession?.Profile?.Info?.Level ?? 1;
            int qMinLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            bool qRagfairOpen = CustomDragState.EftSession?.RagFair != null && qPlayerLv >= qMinLv;

            string[] ExpandCategoryTpls(string[] catIds)
            {
                if (catIds == null || catIds.Length == 0 || hbQuest?.StructuredItems == null) return Array.Empty<string>();
                var catSet = new HashSet<string>(catIds.Where(x => !string.IsNullOrEmpty(x)), StringComparer.OrdinalIgnoreCase);
                var result = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Walk(EFT.HandBook.HandbookNode? node)
                {
                    if (node?.Data == null) return;
                    if (node.Data.Type == EFT.HandBook.ENodeType.Item && !string.IsNullOrEmpty(node.Data.Id))
                    {
                        string tpl = node.Data.Id;
                        bool inCat = false;
                        var p = node.Parent;
                        while (p != null)
                        {
                            if (p.Data != null && catSet.Contains(p.Data.Id)) { inCat = true; break; }
                            p = p.Parent;
                        }
                        if (inCat && seen.Add(tpl))
                        {
                            bool available = stashEquipTpls.Contains(tpl) || traderTpls.Contains(tpl);
                            if (!available && qRagfairOpen && factoryQuest?.ItemTemplates != null &&
                                factoryQuest.ItemTemplates.TryGetValue(tpl, out var tmpl) &&
                                !tmpl.QuestItem && tmpl.CanSellOnRagfair)
                            {
                                available = true;
                            }
                            if (available) result.Add(tpl);
                        }
                    }
                    if (node.Children != null)
                        foreach (var ch in node.Children) Walk(ch);
                }
                foreach (var rootNode in hbQuest.StructuredItems.Values) Walk(rootNode);
                return result.ToArray();
            }

            void ScanConditions(EFT.Quests.Quest quest, string qName, string? qMap, IEnumerable<EFT.Quests.Condition> conds)
            {
                foreach (var c in conds)
                {
                    if (c == null || quest.IsConditionDone(c)) continue;
                    if (c is EFT.Quests.ConditionCounterCreator ccc && ccc.Conditions != null)
                    {
                        ScanConditions(quest, qName, qMap, ccc.Conditions);
                    }
                    else if (c is EFT.Quests.ConditionEquipment ce && ce.equipmentInclusive != null)
                    {
                        foreach (var grp in ce.equipmentInclusive)
                        {
                            if (grp == null || grp.Length == 0) continue;
                            var expanded = ce.TargetIsCategory ? ExpandCategoryTpls(grp) : grp;
                            if (expanded.Length > 0)
                            {
                                reqTemplateGroups.Add((qName, qMap, expanded));
                                if (!matchedQuestNames.Contains(qName)) matchedQuestNames.Add(qName);
                            }
                        }
                    }
                    else if (c is EFT.Quests.ConditionKills ck)
                    {
                        if (ck.weapon != null && ck.weapon.Length > 0)
                        {
                            reqTemplateGroups.Add((qName, qMap, ck.weapon));
                            if (!matchedQuestNames.Contains(qName)) matchedQuestNames.Add(qName);
                        }
                        if (ck.weaponCategories != null && ck.weaponCategories.Length > 0)
                        {
                            reqWeaponCats.Add((qName, ck.weaponCategories));
                            var expanded = ExpandCategoryTpls(ck.weaponCategories);
                            if (expanded.Length > 0)
                                reqTemplateGroups.Add((qName, qMap, expanded));
                            if (!matchedQuestNames.Contains(qName)) matchedQuestNames.Add(qName);
                        }
                    }
                }
            }

            string? ExtractQuestMapName(EFT.Quests.Quest quest)
            {
                var mapIds = new List<string>();
                void CollectLocIds(IEnumerable<EFT.Quests.Condition>? conds)
                {
                    if (conds == null) return;
                    foreach (var c in conds)
                    {
                        if (c == null) continue;
                        if (c is EFT.Quests.ConditionLocation cl && cl.target != null)
                        {
                            foreach (var id in cl.target)
                                if (!string.IsNullOrEmpty(id) && !string.Equals(id, "any", StringComparison.OrdinalIgnoreCase))
                                    mapIds.Add(id);
                        }
                        else if (c is EFT.Quests.ConditionCounterCreator ccc && ccc.Conditions != null)
                        {
                            CollectLocIds(ccc.Conditions);
                        }
                    }
                }
                string? tplLoc = quest.Template?.LocationId;
                if (!string.IsNullOrEmpty(tplLoc) && !string.Equals(tplLoc, "any", StringComparison.OrdinalIgnoreCase))
                    mapIds.Add(tplLoc);
                if (quest.Conditions != null && quest.Conditions.TryGetValue(EFT.Quests.EQuestStatus.AvailableForFinish, out var lConds))
                    CollectLocIds(lConds);

                var names = mapIds
                    .Select(id => FastMenuUI.GetMapNameById(id))
                    .Where(n => !string.IsNullOrEmpty(n))
                    .Distinct()
                    .ToList();
                return names.Count > 0 ? string.Join(", ", names) : Loc.Eft("any");
            }

            foreach (var q in activeQuests)
            {
                string qName = Loc.QuestName(q);
                string? qMap = ExtractQuestMapName(q);
                if (q.Conditions != null && q.Conditions.TryGetValue(EFT.Quests.EQuestStatus.AvailableForFinish, out var conds) && conds != null)
                    ScanConditions(q, qName, qMap, conds);
            }

            var questGroups = reqTemplateGroups
                .GroupBy(x => x.QuestName)
                .Select(g => (
                    QuestName: g.Key,
                    QuestMap: g.Select(x => x.QuestMap).FirstOrDefault(m => !string.IsNullOrEmpty(m)),
                    Tpls: g.SelectMany(x => x.Candidates).Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList(),
                    Groups: g.Select(x => x.Candidates.Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList()).Where(l => l.Count > 0).ToList()))
                .Where(g => g.Tpls.Count > 0)
                .ToList();

            if (questGroups.Count == 0)
            {
                ShowLoadoutPopup(Loc.T("ОДЕТЬ ПО КВЕСТАМ", "QUEST GEAR"), Loc.T("Нет активных квестов с требованиями к экипировке.", "No active quests with equipment requirements."), null);
                return;
            }

            ShowQuestEquipSelectorPopup(questGroups);
        }

        private async void ShowQuestEquipSelectorPopup(List<(string QuestName, string? QuestMap, List<string> Tpls, List<List<string>> Groups)> questGroups)
        {
            if (_loadoutPopup != null) { Destroy(_loadoutPopup); _loadoutPopup = null; }

            int maxCols = Math.Max(1, questGroups.Max(g => g.Tpls.Count));
            Vector2 cs = FastMenuWidgets.GetCanvasScreenSize(_canvasRoot as RectTransform);
            float winW = Mathf.Clamp(maxCols * 124f + 46f, 440f, cs.x * 0.72f);
            float winH = Mathf.Clamp(questGroups.Count * 156f + 68f, 230f, cs.y * 0.78f);

            var popup = FastMenuWidgets.CreatePanel("QuestEquipSelector", _canvasRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.BorderOlive);
            var prt = popup.GetComponent<RectTransform>();
            prt.sizeDelta = new Vector2(winW, winH);
            prt.anchoredPosition = Vector2.zero;
            var dragger = popup.AddComponent<CustomWindowDragHeader>();
            dragger.TargetWindow = prt;
            _loadoutPopup = popup;

            FastMenuWidgets.CreateText(popup.transform, _font, Loc.T("ОДЕТЬ ПО КВЕСТАМ (выберите квест)", "QUEST GEAR (select quest)"), 12.5f,
                new Vector2(0.03f, 1f), new Vector2(0.88f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            var hTxt = popup.GetComponentInChildren<TextMeshProUGUI>();
            if (hTxt != null)
            {
                var hrt = hTxt.GetComponent<RectTransform>();
                hrt.anchorMin = new Vector2(0f, 1f);
                hrt.anchorMax = new Vector2(1f, 1f);
                hrt.pivot = new Vector2(0f, 1f);
                hrt.anchoredPosition = new Vector2(12f, -4f);
                hrt.sizeDelta = new Vector2(-46f, 28f);
            }

            var closeBtn = FastMenuWidgets.CreateButton(popup.transform, _font, "✕", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => { Destroy(popup); _loadoutPopup = null; });
            var clrt = closeBtn.GetComponent<RectTransform>();
            clrt.anchorMin = new Vector2(1f, 1f);
            clrt.anchorMax = new Vector2(1f, 1f);
            clrt.pivot = new Vector2(1f, 1f);
            clrt.anchoredPosition = new Vector2(-6f, -5f);
            clrt.sizeDelta = new Vector2(26f, 24f);

            var (scroll, content) = FastMenuWidgets.CreateVerticalScroll(popup.transform, "QuestSelectorScroll");
            var scrt = scroll.GetComponent<RectTransform>();
            scrt.anchorMin = new Vector2(0f, 0f);
            scrt.anchorMax = new Vector2(1f, 1f);
            scrt.offsetMin = new Vector2(8f, 8f);
            scrt.offsetMax = new Vector2(-8f, -36f);
            var cvlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            cvlg.spacing = 8f;
            cvlg.padding = new RectOffset(4, 4, 4, 4);
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var stash = _invController?.Inventory?.Stash;
            var stashItems = stash?.GetAllItems().Where(i => i != null && i != stash).ToList() ?? new List<Item>();
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var traders = CustomDragState.TradingSession?.Traders?.Where(t => t != null).ToList() ?? new List<Trader>();
            var priceLabels = new Dictionary<string, List<TextMeshProUGUI>>();

            foreach (var qg in questGroups)
            {
                var capturedQg = qg;
                var qBox = FastMenuWidgets.CreatePanel($"QuestBox_{qg.QuestName}", content, Vector2.zero, Vector2.one,
                    new Color(0.075f, 0.082f, 0.092f, 0.97f), FastMenuWidgets.BorderOlive);
                var qvlg = qBox.AddComponent<VerticalLayoutGroup>();
                qvlg.padding = new RectOffset(6, 6, 6, 6);
                qvlg.spacing = 5f;
                qvlg.childForceExpandWidth = true;
                qvlg.childForceExpandHeight = false;
                qBox.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                string btnTitle = !string.IsNullOrEmpty(qg.QuestMap)
                    ? Loc.T($"ОДЕТЬ ДЛЯ: {qg.QuestName} ({qg.QuestMap})", $"EQUIP FOR: {qg.QuestName} ({qg.QuestMap})")
                    : Loc.T($"ОДЕТЬ ДЛЯ: {qg.QuestName}", $"EQUIP FOR: {qg.QuestName}");
                var qBtn = FastMenuWidgets.CreateButton(qBox.transform, _font, btnTitle, 12f,
                    FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                    {
                        Destroy(popup);
                        _loadoutPopup = null;
                        if (_invController == null) return;
                        ShowQuestTypePickerPopup(capturedQg.QuestName, capturedQg.QuestMap, capturedQg.Tpls, questGroups);
                    });
                var qble = qBtn.gameObject.AddComponent<LayoutElement>();
                qble.preferredHeight = 28f;
                qble.minHeight = 28f;

                var itemsScrollGo = new GameObject("QuestItemsScroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D), typeof(Image));
                itemsScrollGo.transform.SetParent(qBox.transform, false);
                itemsScrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
                var irle = itemsScrollGo.AddComponent<LayoutElement>();
                irle.preferredHeight = 108f;
                irle.minHeight = 108f;

                var itemsRow = FastMenuWidgets.CreateRect("QuestItemsRow", itemsScrollGo.transform,
                    new Vector2(0f, 0f), new Vector2(0f, 1f), Color.clear);
                var irrt = itemsRow.GetComponent<RectTransform>();
                irrt.pivot = new Vector2(0f, 0.5f);
                var hlg = itemsRow.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 6f;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = true;
                itemsRow.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

                var hScroll = itemsScrollGo.GetComponent<ScrollRect>();
                hScroll.viewport = itemsScrollGo.GetComponent<RectTransform>();
                hScroll.content = irrt;
                hScroll.horizontal = true;
                hScroll.vertical = false;
                hScroll.movementType = ScrollRect.MovementType.Clamped;
                hScroll.scrollSensitivity = 36f;

                foreach (var tpl in qg.Tpls)
                {
                    var capturedTpl = tpl;
                    var card = FastMenuWidgets.CreatePanel($"QItem_{tpl}", itemsRow.transform, Vector2.zero, Vector2.one,
                        new Color(0.055f, 0.06f, 0.07f, 0.98f), FastMenuWidgets.BorderOlive);
                    var cle = card.AddComponent<LayoutElement>();
                    cle.preferredWidth = 114f;
                    cle.minWidth = 114f;
                    var cardBtn = card.AddComponent<Button>();
                    cardBtn.transition = Selectable.Transition.None;
                    cardBtn.onClick.AddListener(() =>
                    {
                        Destroy(popup);
                        _loadoutPopup = null;
                        if (_invController == null) return;
                        var singleList = new List<string> { capturedTpl };
                        CustomMissingBuyWindow.Open(
                            $"{Loc.T("КВЕСТ", "QUEST")}: {capturedQg.QuestName}",
                            singleList.Select(t => (t, 1)),
                            _invController,
                            _canvasRoot,
                            _font,
                            async boughtByTpl =>
                            {
                                var allowed = singleList.Where(t => boughtByTpl.ContainsKey(t)).ToList();
                                if (allowed.Count > 0)
                                    await EquipQuestItemsOnlyAsync(allowed, boughtByTpl);
                            });
                    });

                    var dummy = stashItems.FirstOrDefault(i => i.StringTemplateId == tpl)
                                ?? factory?.GetPresetItem(tpl)
                                ?? factory?.CreateItem(MongoID.Generate(), tpl, null);
                    if (dummy != null)
                    {
                        var iconGo = FastMenuWidgets.CreateRect("Icon", card.transform,
                            new Vector2(0.10f, 0.24f), new Vector2(0.90f, 0.78f), Color.white);
                        var iimg = iconGo.GetComponent<Image>();
                        iimg.preserveAspect = true;
                        iimg.raycastTarget = false;
                        CustomDragState.BindItemIcon(iimg, dummy);

                        FastMenuWidgets.CreateText(card.transform, _font, Loc.ItemShortName(dummy), 12f,
                            new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.98f),
                            TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
                    }

                    var curEquipCard = _invController?.Inventory?.Equipment;
                    bool isEquippedCard = curEquipCard != null && SavedSlots.Any(st => curEquipCard.GetSlot(st)?.ContainedItem?.StringTemplateId == tpl);
                    bool inStash = stashItems.Any(i => i.StringTemplateId == tpl);
                    var priceTxt = FastMenuWidgets.CreateText(card.transform, _font,
                        isEquippedCard ? Loc.Eft("ClothingItem/Equipped") : (inStash ? Loc.T("В схроне", "In stash") : Loc.T("Поиск цены...", "Searching price...")), 8.5f,
                        new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.24f),
                        TextAlignmentOptions.Center, (isEquippedCard || inStash) ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold);
                    if (!isEquippedCard && !inStash)
                    {
                        if (!priceLabels.TryGetValue(tpl, out var pList)) { pList = new List<TextMeshProUGUI>(); priceLabels[tpl] = pList; }
                        pList.Add(priceTxt);
                    }
                }
            }

            var session = CustomDragState.EftSession;
            int playerLv = session?.Profile?.Info?.Level ?? 1;
            int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            foreach (var kv in priceLabels)
            {
                if (popup == null) return;
                string tpl = kv.Key;
                long bestPrice = long.MaxValue;
                string bestSeller = "";
                foreach (var tr in traders)
                {
                    if (tr.CurrentAssortment == null)
                    {
                        try { await tr.RefreshAssortment(true, false); } catch { }
                    }
                    if (popup == null) return;
                    var assort = tr.CurrentAssortment;
                    var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    if (assort == null || grid == null) continue;
                    foreach (var itKv in grid.ItemCollection)
                    {
                        var it = itKv.Key;
                        if (it == null || it.StringTemplateId != tpl) continue;
                        var reqs = assort.GetSchemeForItem(it);
                        if (reqs == null || reqs.Count == 0 || reqs[0].Count != 1) continue;
                        long p = (long)Math.Ceiling(reqs[0][0].count);
                        if (p < bestPrice) { bestPrice = p; bestSeller = Loc.TraderName(tr); }
                    }
                }
                if (session?.RagFair != null)
                {
                    try
                    {
                        var res = await session.GetOffers(0, 15, 5, false, 0, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                            tpl, "", "", new Dictionary<string, int>(), 0, false);
                        if (popup == null) return;
                        if (res.Succeed && res.Value?.offers != null)
                        {
                            foreach (var off in res.Value.offers)
                            {
                                if (!CanPurchaseRagfairOffer(off, playerLv, minLv, traders, out _)) continue;
                                if (off.RequirementsCost < bestPrice)
                                {
                                    bestPrice = off.RequirementsCost;
                                    bestSeller = Loc.Eft("RAG FAIR");
                                }
                            }
                        }
                    }
                    catch { }
                }
                string finalTxt = bestPrice < long.MaxValue ? $"{bestPrice:N0} ₽ ({bestSeller})" : Loc.T("Нет в продаже", "Not for sale");
                foreach (var lbl in kv.Value)
                {
                    if (lbl != null) lbl.text = finalTxt;
                }
            }
        }

        private (string Key, string Label) ClassifyQuestItemType(string tpl, List<Item> stashItems, EFT.ItemFactory? factory, InventoryEquipment? equip)
        {
            Item? item = stashItems.FirstOrDefault(i => i.StringTemplateId == tpl)
                         ?? factory?.GetPresetItem(tpl)
                         ?? factory?.CreateItem(MongoID.Generate(), tpl, null);
            if (item == null) return ("Other", Loc.Eft("GEAR"));
            if (item is Weapon) return ("Weapon", Loc.Eft("Weapon"));

            if (equip != null)
            {
                bool Fits(EquipmentSlot sl) => equip.GetSlot(sl)?.CanAccept(item) == true;
                if (Fits(EquipmentSlot.FaceCover)) return ("FaceCover", Loc.Eft("FaceCover"));
                if (Fits(EquipmentSlot.Headwear)) return ("Headwear", Loc.Eft("Headwear"));
                if (Fits(EquipmentSlot.Eyewear)) return ("Eyewear", Loc.Eft("Eyewear"));
                if (Fits(EquipmentSlot.Earpiece)) return ("Earpiece", Loc.Eft("MOD_EQUIPMENT_001"));
                if (Fits(EquipmentSlot.TacticalVest)) return ("TacticalVest", Loc.Eft("TacticalVest"));
                if (Fits(EquipmentSlot.ArmorVest)) return ("ArmorVest", Loc.Eft("ArmorVest"));
                if (Fits(EquipmentSlot.Backpack)) return ("Backpack", Loc.Eft("Backpack"));
                if (Fits(EquipmentSlot.Holster) || Fits(EquipmentSlot.FirstPrimaryWeapon) || Fits(EquipmentSlot.SecondPrimaryWeapon))
                    return ("Weapon", Loc.Eft("Weapon"));
                if (Fits(EquipmentSlot.ArmBand)) return ("ArmBand", Loc.Eft("Armband"));
            }
            return ("Other", Loc.Eft("GEAR"));
        }

        private async void ShowQuestTypePickerPopup(
            string questName,
            string? questMap,
            List<string> allTpls,
            List<(string QuestName, string? QuestMap, List<string> Tpls, List<List<string>> Groups)> backQuestGroups)
        {
            if (_loadoutPopup != null) { Destroy(_loadoutPopup); _loadoutPopup = null; }

            var stash = _invController?.Inventory?.Stash;
            var equip = _invController?.Inventory?.Equipment;
            var stashItems = stash?.GetAllItems().Where(i => i != null && i != stash).ToList() ?? new List<Item>();
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            var traders = CustomDragState.TradingSession?.Traders?.Where(t => t != null).ToList() ?? new List<Trader>();
            var session = CustomDragState.EftSession;
            int playerLv = session?.Profile?.Info?.Level ?? 1;
            int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            bool ragfairOpen = session?.RagFair != null && playerLv >= minLv;

            // Ensure trader assortments are loaded for fast price sorting
            foreach (var tr in traders)
            {
                if (tr.CurrentAssortment == null)
                {
                    try { await tr.RefreshAssortment(true, false); } catch { }
                }
            }

            // Group templates by item type and rank by cheapest price
            var byType = new Dictionary<string, (string Label, List<(string Tpl, bool IsEquipped, bool InStash, long TraderPrice, string TraderSeller, long SortPrice, bool CanBuy)> Items)>();
            var typeOrder = new List<string>();

            foreach (var tpl in allTpls.Distinct())
            {
                var (tKey, tLabel) = ClassifyQuestItemType(tpl, stashItems, factory, equip);
                if (!byType.TryGetValue(tKey, out var bucket))
                {
                    bucket = (tLabel, new List<(string, bool, bool, long, string, long, bool)>());
                    byType[tKey] = bucket;
                    typeOrder.Add(tKey);
                }

                bool isEq = equip != null && SavedSlots.Any(st => equip.GetSlot(st)?.ContainedItem?.StringTemplateId == tpl);
                bool inSt = stashItems.Any(i => i.StringTemplateId == tpl);

                long bestTrPrice = long.MaxValue;
                string bestTrSeller = "";
                foreach (var tr in traders)
                {
                    var assort = tr.CurrentAssortment;
                    var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    if (assort == null || grid == null) continue;
                    foreach (var itKv in grid.ItemCollection)
                    {
                        var it = itKv.Key;
                        if (it == null || it.StringTemplateId != tpl) continue;
                        var reqs = assort.GetSchemeForItem(it);
                        if (reqs == null || reqs.Count == 0 || reqs[0].Count != 1) continue;
                        long p = (long)Math.Ceiling(reqs[0][0].count);
                        if (p < bestTrPrice) { bestTrPrice = p; bestTrSeller = Loc.TraderName(tr); }
                    }
                }

                bool onRagfair = ragfairOpen && factory?.ItemTemplates != null &&
                                 factory.ItemTemplates.TryGetValue(tpl, out var tmpl) && !tmpl.QuestItem && tmpl.CanSellOnRagfair;
                bool canBuy = isEq || inSt || bestTrPrice < long.MaxValue || onRagfair;

                long sortPrice;
                if (isEq || inSt) sortPrice = 0;
                else if (bestTrPrice < long.MaxValue) sortPrice = bestTrPrice;
                else if (onRagfair && hb != null)
                {
                    double bp = hb.GetBasePrice(tpl);
                    sortPrice = bp > 0 ? (long)Math.Ceiling(bp) : long.MaxValue - 1;
                }
                else sortPrice = long.MaxValue;

                bucket.Items.Add((tpl, isEq, inSt, bestTrPrice, bestTrSeller, sortPrice, canBuy));
            }

            // Pick top 3 cheapest available options per type
            var typeGroups = new List<(string Key, string Label, List<(string Tpl, bool IsEquipped, bool InStash, long TraderPrice, string TraderSeller)> Options)>();
            foreach (var k in typeOrder)
            {
                var b = byType[k];
                var avail = b.Items.Where(x => x.CanBuy).OrderBy(x => x.SortPrice).Take(3).ToList();
                if (avail.Count == 0)
                    avail = b.Items.OrderBy(x => x.SortPrice).Take(3).ToList();
                if (avail.Count > 0)
                {
                    typeGroups.Add((k, b.Label, avail.Select(x => (x.Tpl, x.IsEquipped, x.InStash, x.TraderPrice, x.TraderSeller)).ToList()));
                }
            }

            Vector2 cs = FastMenuWidgets.GetCanvasScreenSize(_canvasRoot as RectTransform);
            float winW = Mathf.Clamp(430f, 400f, cs.x * 0.65f);
            float winH = Mathf.Clamp(typeGroups.Count * 146f + 115f, 260f, cs.y * 0.82f);

            var popup = FastMenuWidgets.CreatePanel("QuestTypePickerPopup", _canvasRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.BorderOlive);
            var prt = popup.GetComponent<RectTransform>();
            prt.sizeDelta = new Vector2(winW, winH);
            prt.anchoredPosition = Vector2.zero;
            var dragger = popup.AddComponent<CustomWindowDragHeader>();
            dragger.TargetWindow = prt;
            _loadoutPopup = popup;

            string title = !string.IsNullOrEmpty(questMap)
                ? Loc.T($"КВЕСТ: {questName} ({questMap})", $"QUEST: {questName} ({questMap})")
                : Loc.T($"КВЕСТ: {questName}", $"QUEST: {questName}");
            FastMenuWidgets.CreateText(popup.transform, _font, title, 12f,
                new Vector2(0.03f, 1f), new Vector2(0.88f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            var hTxt = popup.GetComponentInChildren<TextMeshProUGUI>();
            if (hTxt != null)
            {
                var hrt = hTxt.GetComponent<RectTransform>();
                hrt.anchorMin = new Vector2(0f, 1f);
                hrt.anchorMax = new Vector2(1f, 1f);
                hrt.pivot = new Vector2(0f, 1f);
                hrt.anchoredPosition = new Vector2(12f, -4f);
                hrt.sizeDelta = new Vector2(-46f, 28f);
            }

            var closeBtn = FastMenuWidgets.CreateButton(popup.transform, _font, "✕", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => { Destroy(popup); _loadoutPopup = null; });
            var clrt = closeBtn.GetComponent<RectTransform>();
            clrt.anchorMin = new Vector2(1f, 1f);
            clrt.anchorMax = new Vector2(1f, 1f);
            clrt.pivot = new Vector2(1f, 1f);
            clrt.anchoredPosition = new Vector2(-6f, -5f);
            clrt.sizeDelta = new Vector2(26f, 24f);

            var hintTxt = FastMenuWidgets.CreateText(popup.transform, _font,
                Loc.T("Выберите по 1 предмету каждого нужного типа (3 самых дешёвых варианта):",
                      "Pick 1 item per required type (top 3 cheapest options):"),
                10f, new Vector2(0f, 1f), new Vector2(1f, 1f),
                TextAlignmentOptions.MidlineLeft, new Color(0.75f, 0.76f, 0.78f, 1f));
            var hirt = hintTxt.GetComponent<RectTransform>();
            hirt.pivot = new Vector2(0f, 1f);
            hirt.anchoredPosition = new Vector2(12f, -30f);
            hirt.sizeDelta = new Vector2(-24f, 18f);

            var (scroll, content) = FastMenuWidgets.CreateVerticalScroll(popup.transform, "QuestTypePickerScroll");
            var scrt = scroll.GetComponent<RectTransform>();
            scrt.anchorMin = new Vector2(0f, 0f);
            scrt.anchorMax = new Vector2(1f, 1f);
            scrt.offsetMin = new Vector2(8f, 44f);
            scrt.offsetMax = new Vector2(-8f, -52f);
            var cvlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            cvlg.spacing = 8f;
            cvlg.padding = new RectOffset(4, 4, 4, 4);
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var selectedByType = new Dictionary<string, string>();
            var cardImages = new Dictionary<(string TypeKey, string Tpl), (Image Bg, Image Border)>();
            var priceLabels = new Dictionary<string, List<TextMeshProUGUI>>();
            TextMeshProUGUI? confirmBtnTxt = null;

            Color bgGrey = new Color(0.11f, 0.115f, 0.125f, 0.96f);
            Color borderGrey = new Color(0.32f, 0.33f, 0.35f, 0.9f);
            Color bgSelected = new Color(0.14f, 0.25f, 0.14f, 0.98f);
            Color borderSelected = FastMenuWidgets.TextGreen;

            void RefreshConfirmLabel()
            {
                if (confirmBtnTxt != null)
                    confirmBtnTxt.text = Loc.T($"ОДЕТЬ / КУПИТЬ ({selectedByType.Count})", $"EQUIP / BUY ({selectedByType.Count})");
            }

            foreach (var tg in typeGroups)
            {
                string capturedTypeKey = tg.Key;
                var tBox = FastMenuWidgets.CreatePanel($"TypeBox_{tg.Key}", content, Vector2.zero, Vector2.one,
                    new Color(0.075f, 0.082f, 0.092f, 0.97f), FastMenuWidgets.BorderOlive);
                var tvlg = tBox.AddComponent<VerticalLayoutGroup>();
                tvlg.padding = new RectOffset(6, 6, 5, 6);
                tvlg.spacing = 4f;
                tvlg.childForceExpandWidth = true;
                tvlg.childForceExpandHeight = false;
                tBox.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var hdrTxt = FastMenuWidgets.CreateText(tBox.transform, _font,
                    $"{tg.Label.ToUpperInvariant()} ({Loc.T("выберите 1", "pick 1")})", 10.5f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
                var hdrLe = hdrTxt.gameObject.AddComponent<LayoutElement>();
                hdrLe.preferredHeight = 20f;
                hdrLe.minHeight = 20f;

                var rowGo = new GameObject("TypeOptionsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                rowGo.transform.SetParent(tBox.transform, false);
                var rle = rowGo.AddComponent<LayoutElement>();
                rle.preferredHeight = 104f;
                rle.minHeight = 104f;
                var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
                hlg.spacing = 6f;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = true;

                foreach (var opt in tg.Options)
                {
                    string capturedTpl = opt.Tpl;
                    var card = FastMenuWidgets.CreatePanel($"Opt_{opt.Tpl}", rowGo.transform, Vector2.zero, Vector2.one, bgGrey, borderGrey);
                    var cle = card.AddComponent<LayoutElement>();
                    cle.preferredWidth = 118f;
                    cle.minWidth = 118f;

                    var bgImg = card.GetComponent<Image>();
                    Image? borderImg = null;
                    foreach (var img in card.GetComponentsInChildren<Image>(true))
                    {
                        if (img != bgImg && img.gameObject.name.IndexOf("Border", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            borderImg = img;
                            break;
                        }
                    }
                    cardImages[(capturedTypeKey, capturedTpl)] = (bgImg, borderImg ?? bgImg);

                    var cardBtn = card.AddComponent<Button>();
                    cardBtn.transition = Selectable.Transition.None;
                    cardBtn.onClick.AddListener(() =>
                    {
                        if (selectedByType.TryGetValue(capturedTypeKey, out var cur) && cur == capturedTpl)
                        {
                            selectedByType.Remove(capturedTypeKey);
                            bgImg.color = bgGrey;
                            if (borderImg != null) borderImg.color = borderGrey;
                        }
                        else if (selectedByType.ContainsKey(capturedTypeKey))
                        {
                            FastMenuUI.ShowBottomRightToast(Loc.T(
                                "Предмет этого типа уже выбран. Нажмите на выбранный, чтобы снять выбор.",
                                "An item of this type is already selected. Click it first to deselect."));
                            return;
                        }
                        else
                        {
                            selectedByType[capturedTypeKey] = capturedTpl;
                            bgImg.color = bgSelected;
                            if (borderImg != null) borderImg.color = borderSelected;
                        }
                        RefreshConfirmLabel();
                    });

                    var dummy = stashItems.FirstOrDefault(i => i.StringTemplateId == capturedTpl)
                                ?? factory?.GetPresetItem(capturedTpl)
                                ?? factory?.CreateItem(MongoID.Generate(), capturedTpl, null);
                    if (dummy != null)
                    {
                        var iconGo = FastMenuWidgets.CreateRect("Icon", card.transform,
                            new Vector2(0.10f, 0.24f), new Vector2(0.90f, 0.78f), Color.white);
                        var iimg = iconGo.GetComponent<Image>();
                        iimg.preserveAspect = true;
                        iimg.raycastTarget = false;
                        CustomDragState.BindItemIcon(iimg, dummy);

                        FastMenuWidgets.CreateText(card.transform, _font, Loc.ItemShortName(dummy), 12f,
                            new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.98f),
                            TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
                    }

                    string initPriceStr = opt.IsEquipped
                        ? Loc.Eft("ClothingItem/Equipped")
                        : (opt.InStash
                            ? Loc.T("В схроне", "In stash")
                            : (opt.TraderPrice < long.MaxValue
                                ? $"{opt.TraderPrice:N0} ₽ ({opt.TraderSeller})"
                                : Loc.T("Поиск цены...", "Searching price...")));
                    Color initCol = (opt.IsEquipped || opt.InStash) ? FastMenuWidgets.TextGreen : new Color(0.75f, 0.76f, 0.78f, 1f);
                    var pTxt = FastMenuWidgets.CreateText(card.transform, _font, initPriceStr, 12f,
                        new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.24f),
                        TextAlignmentOptions.Center, initCol);
                    if (!opt.IsEquipped && !opt.InStash && opt.TraderPrice == long.MaxValue)
                    {
                        if (!priceLabels.TryGetValue(capturedTpl, out var pList)) { pList = new List<TextMeshProUGUI>(); priceLabels[capturedTpl] = pList; }
                        pList.Add(pTxt);
                    }
                }
            }

            var backBtn = FastMenuWidgets.CreateButton(popup.transform, _font, Loc.Eft("Back"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    Destroy(popup);
                    _loadoutPopup = null;
                    ShowQuestEquipSelectorPopup(backQuestGroups);
                });
            var brt = backBtn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(0.32f, 0f);
            brt.pivot = new Vector2(0f, 0f);
            brt.anchoredPosition = new Vector2(10f, 8f);
            brt.sizeDelta = new Vector2(-14f, 30f);

            var confirmBtn = FastMenuWidgets.CreateButton(popup.transform, _font,
                Loc.T("ОДЕТЬ / КУПИТЬ (0)", "EQUIP / BUY (0)"), 11f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                {
                    if (selectedByType.Count == 0)
                    {
                        FastMenuUI.ShowBottomRightToast(Loc.T("Выберите хотя бы один предмет.", "Select at least one item."));
                        return;
                    }
                    var chosenTpls = selectedByType.Values.Distinct().ToList();
                    Destroy(popup);
                    _loadoutPopup = null;
                    if (_invController == null) return;

                    var curEquip = _invController.Inventory?.Equipment;
                    bool AllHaveOrEquipped = chosenTpls.All(t =>
                        (curEquip != null && SavedSlots.Any(st => curEquip.GetSlot(st)?.ContainedItem?.StringTemplateId == t)) ||
                        stashItems.Any(i => i.StringTemplateId == t));
                    if (AllHaveOrEquipped)
                    {
                        await EquipQuestItemsOnlyAsync(chosenTpls, null);
                        return;
                    }

                    CustomMissingBuyWindow.Open(
                        $"{Loc.T("КВЕСТ", "QUEST")}: {questName}",
                        chosenTpls.Select(t => (t, 1)),
                        _invController,
                        _canvasRoot,
                        _font,
                        async boughtByTpl =>
                        {
                            var allowed = chosenTpls.Where(t => boughtByTpl.ContainsKey(t)).ToList();
                            if (allowed.Count > 0)
                                await EquipQuestItemsOnlyAsync(allowed, boughtByTpl);
                        });
                });
            var crt = confirmBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.34f, 0f);
            crt.anchorMax = new Vector2(1f, 0f);
            crt.pivot = new Vector2(0f, 0f);
            crt.anchoredPosition = new Vector2(4f, 8f);
            crt.sizeDelta = new Vector2(-14f, 30f);
            confirmBtnTxt = confirmBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Query Flea Market prices only for the few displayed options without a trader price
            if (session?.RagFair != null)
            {
                foreach (var kv in priceLabels)
                {
                    if (popup == null) return;
                    string tpl = kv.Key;
                    long bestPrice = long.MaxValue;
                    string bestSeller = "";
                    try
                    {
                        var res = await session.GetOffers(0, 15, 5, false, 0, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                            tpl, "", "", new Dictionary<string, int>(), 0, false);
                        if (popup == null) return;
                        if (res.Succeed && res.Value?.offers != null)
                        {
                            foreach (var off in res.Value.offers)
                            {
                                if (!CanPurchaseRagfairOffer(off, playerLv, minLv, traders, out _)) continue;
                                if (off.RequirementsCost < bestPrice)
                                {
                                    bestPrice = off.RequirementsCost;
                                    bestSeller = Loc.Eft("RAG FAIR");
                                }
                            }
                        }
                    }
                    catch { }
                    string finalTxt = bestPrice < long.MaxValue ? $"{bestPrice:N0} ₽ ({bestSeller})" : Loc.T("Нет в продаже", "Not for sale");
                    foreach (var lbl in kv.Value)
                    {
                        if (lbl != null) lbl.text = finalTxt;
                    }
                }
            }
        }

        private async System.Threading.Tasks.Task EquipQuestItemsOnlyAsync(List<string> tpls, Dictionary<string, List<Item>>? preferredByTpl = null)
        {
            var equip = _invController?.Inventory?.Equipment;
            var stash = _invController?.Inventory?.Stash;
            if (_invController == null || equip == null || stash?.Grid == null) return;

            CustomDragState.SuppressCharRefresh = true;
            try
            {
                foreach (var tpl in tpls)
                {
                    bool alreadyEquipped = SavedSlots.Any(st => equip.GetSlot(st)?.ContainedItem?.StringTemplateId == tpl);
                    if (alreadyEquipped) continue;

                    Item? candidate = null;
                    if (preferredByTpl != null && preferredByTpl.TryGetValue(tpl, out var prefList) && prefList != null)
                        candidate = prefList.FirstOrDefault(i => i != null && i.Parent != null);
                    candidate ??= stash.GetAllItems().FirstOrDefault(i => i != null && i != stash && i.StringTemplateId == tpl);
                    if (candidate == null) continue;

                    foreach (var st in SavedSlots)
                    {
                        var slot = equip.GetSlot(st);
                        if (slot == null || !slot.CanAccept(candidate)) continue;

                        if (slot.ContainedItem != null)
                        {
                            if (!await MoveItemToStashOrSortingAsync(slot.ContainedItem)) continue;
                        }

                        var mv = ItemManipulator.Move(candidate, slot.CreateItemAddress(), _invController, true);
                        if (!mv.Succeeded)
                        {
                            // Remove conflicting equipment (e.g. armored TacticalVest vs ArmorVest, or FaceCover vs Headwear)
                            foreach (var confSlotType in new[] { EquipmentSlot.ArmorVest, EquipmentSlot.TacticalVest, EquipmentSlot.Headwear, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear, EquipmentSlot.Earpiece })
                            {
                                if (confSlotType == st) continue;
                                var confSlot = equip.GetSlot(confSlotType);
                                if (confSlot?.ContainedItem != null)
                                {
                                    await MoveItemToStashOrSortingAsync(confSlot.ContainedItem);
                                    mv = ItemManipulator.Move(candidate, slot.CreateItemAddress(), _invController, true);
                                    if (mv.Succeeded) break;
                                }
                            }
                        }
                        if (mv.Succeeded)
                        {
                            await _invController.TryRunNetworkTransaction(mv, null);
                            break;
                        }
                    }
                }
                if (CustomDragState.EftSession != null)
                    await CustomDragState.EftSession.FlushOperationQueue();
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
            }
            Refresh();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private static bool CanPurchaseRagfairOffer(
            EFT.UI.Ragfair.Offer? off,
            int playerLv,
            int minRagfairLv,
            IEnumerable<Trader>? traders,
            out int maxAllowed)
        {
            maxAllowed = 0;
            if (off == null || off.Locked || off.NotAvailable || !off.CanBeBought || off.CurrentItemCount <= 0)
                return false;
            if (!off.OnlyMoney || off.Requirements == null || off.Requirements.Length == 0 ||
                off.Requirements[0]?.TemplateId != "5449016a4bdc2d6f028b456f")
                return false;

            bool isTraderOffer = off.User?.MemberType == EMemberCategory.Trader || off.LoyaltyLevel > 0;
            if (isTraderOffer)
            {
                var tr = traders?.FirstOrDefault(t => t != null && t.Id == off.User?.Id);
                if (tr != null)
                {
                    if ((tr.Info != null && !tr.Info.Unlocked) || tr.LoyaltyLevel < off.LoyaltyLevel)
                        return false;
                }
                else if (off.LoyaltyLevel > 1)
                {
                    return false;
                }
            }
            else if (playerLv < minRagfairLv)
            {
                return false;
            }

            int limitRem = off.BuyRestrictionMax > 0
                ? Math.Max(0, off.BuyRestrictionMax - off.BuyRestrictionCurrent)
                : off.CurrentItemCount;
            maxAllowed = Math.Min(limitRem, off.CurrentItemCount);
            return maxAllowed > 0;
        }

        private async System.Threading.Tasks.Task ApplyLoadoutSnapshotAsync(
            RaidLoadoutSnapshot snap, bool buyMissing, Dictionary<string, int> missingCounts)
        {
            var equip = _invController?.Inventory?.Equipment;
            var stash = _invController?.Inventory?.Stash;
            if (_invController == null || equip == null || stash?.Grid == null) return;

            var unbuyable = new List<(string TplId, int Count)>();
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                if (buyMissing && missingCounts.Count > 0 && CustomDragState.EftSession?.RagFair != null)
                {
                    int playerLv = CustomDragState.EftSession.Profile?.Info?.Level ?? 1;
                    int minRagfairLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
                    var traders = CustomDragState.EftSession.Traders;

                    var planned = new List<(EFT.UI.Ragfair.Offer Offer, int Qty)>();
                    long totalRub = 0;
                    foreach (var kv in missingCounts)
                    {
                        var offersRes = await CustomDragState.EftSession.GetOffers(0, 15, 5, false, 1, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                            kv.Key, "", "", new Dictionary<string, int>(), 0, false);
                        var valid = offersRes.Succeed && offersRes.Value?.offers != null
                            ? offersRes.Value.offers
                                .Where(o => CanPurchaseRagfairOffer(o, playerLv, minRagfairLv, traders, out _))
                                .OrderBy(o => o.RequirementsCost)
                                .ToList()
                            : null;
                        int rem = kv.Value;
                        if (valid != null)
                        {
                            foreach (var off in valid)
                            {
                                if (rem <= 0) break;
                                if (!CanPurchaseRagfairOffer(off, playerLv, minRagfairLv, traders, out int maxTake)) continue;
                                int take = Math.Min(rem, maxTake);
                                if (take <= 0) continue;
                                planned.Add((off, take));
                                totalRub += off.RequirementsCost * take;
                                rem -= take;
                            }
                        }
                        if (rem > 0)
                            unbuyable.Add((kv.Key, rem));
                    }

                    long haveRub = stash.GetAllItems()
                        .Where(it => it != null && it.StringTemplateId == "5449016a4bdc2d6f028b456f" && it.StackObjectsCount > 0)
                        .Sum(it => (long)it.StackObjectsCount);
                    if (planned.Count > 0 && haveRub < totalRub)
                    {
                        ShowLoadoutPopup(Loc.T("ПОКУПКА СНАРЯЖЕНИЯ", "BUY GEAR"), Loc.T($"Недостаточно рублей для покупки (нужно {totalRub:N0} ₽).", $"Not enough roubles to purchase (need {totalRub:N0} ₽)."), null);
                        return;
                    }

                    foreach (var (offer, qty) in planned)
                    {
                        var refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, offer, qty);
                        if (refs == null) continue;
                        var pr = await CustomDragState.EftSession.RagFair.Purchase(new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(offer, qty, refs) });
                        if (pr.Failed && CustomDragState.PurgeDeadPaymentStackFromError(pr.Error, _invController))
                        {
                            refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, offer, qty);
                            if (refs != null)
                                await CustomDragState.EftSession.RagFair.Purchase(new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(offer, qty, refs) });
                        }
                        await CustomDragState.EftSession.FlushOperationQueue();
                        await System.Threading.Tasks.Task.Delay(120);
                    }
                }

                // 1. Move all items from Rig / Pockets / Backpack / SecuredContainer that don't match exact preset slots to stash first
                bool hasExact = snap.ExactContainerItems != null && snap.ExactContainerItems.Count > 0;
                var matchedExactIndices = new HashSet<int>();
                var keptCounts = new Dictionary<string, int>();
                foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
                {
                    if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci)
                    {
                        if (st == EquipmentSlot.Pockets && ci.Slots != null)
                        {
                            foreach (var sp in ci.Slots)
                            {
                                if (sp?.ContainedItem == null) continue;
                                bool keepSp = snap.SpecialSlots != null &&
                                    snap.SpecialSlots.TryGetValue(sp.ID, out var wantSp) &&
                                    sp.ContainedItem.StringTemplateId == wantSp;
                                if (!keepSp)
                                {
                                    var freeLoc = stash.Grid.FindFreeSpace(sp.ContainedItem);
                                    if (freeLoc != null)
                                    {
                                        var mvSp = ItemManipulator.Move(sp.ContainedItem, stash.Grid.CreateItemAddress(freeLoc), _invController, true);
                                        if (mvSp.Succeeded) await _invController.TryRunNetworkTransaction(mvSp, null);
                                    }
                                }
                            }
                        }

                        if (ci.Grids != null)
                        {
                            string slotName = st.ToString();
                            foreach (var g in ci.Grids)
                            {
                                if (g == null) continue;
                                foreach (var kv in g.ItemCollection.ToList())
                                {
                                    var it = kv.Key;
                                    var loc = kv.Value;
                                    if (it == null || loc == null) continue;

                                    if (hasExact)
                                    {
                                        int matchIdx = -1;
                                        for (int ei = 0; ei < snap.ExactContainerItems!.Count; ei++)
                                        {
                                            if (matchedExactIndices.Contains(ei)) continue;
                                            var e = snap.ExactContainerItems[ei];
                                            if (string.Equals(e.ContainerSlot, slotName, StringComparison.OrdinalIgnoreCase) &&
                                                string.Equals(e.GridId, g.ID, StringComparison.OrdinalIgnoreCase) &&
                                                e.X == loc.x && e.Y == loc.y &&
                                                e.TplId == it.StringTemplateId)
                                            {
                                                matchIdx = ei;
                                                break;
                                            }
                                        }
                                        if (matchIdx >= 0)
                                        {
                                            matchedExactIndices.Add(matchIdx);
                                            continue;
                                        }
                                    }
                                    else
                                    {
                                        int want = snap.ContainerItems.TryGetValue(it.StringTemplateId, out int w) ? w : 0;
                                        int kept = keptCounts.TryGetValue(it.StringTemplateId, out int k) ? k : 0;
                                        if (kept < want)
                                        {
                                            keptCounts[it.StringTemplateId] = kept + 1;
                                            continue;
                                        }
                                    }

                                    var freeLoc = stash.Grid.FindFreeSpace(it);
                                    if (freeLoc == null) continue;
                                    var mvExtra = ItemManipulator.Move(it, stash.Grid.CreateItemAddress(freeLoc), _invController, true);
                                    if (mvExtra.Succeeded) await _invController.TryRunNetworkTransaction(mvExtra, null);
                                }
                            }
                        }
                    }
                }

                // 2. Unequip all extra equipment slots that don't match the snapshot
                var allEquipSlots = new[]
                {
                    EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
                    EquipmentSlot.Scabbard, EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover,
                    EquipmentSlot.Eyewear, EquipmentSlot.ArmBand, EquipmentSlot.ArmorVest,
                    EquipmentSlot.TacticalVest, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer
                };
                foreach (var st in allEquipSlots)
                {
                    var slot = equip.GetSlot(st);
                    if (slot?.ContainedItem == null) continue;
                    if (snap.Slots.TryGetValue(st.ToString(), out var wantedTpl) && slot.ContainedItem.StringTemplateId == wantedTpl)
                        continue;

                    var freeLoc = stash.Grid.FindFreeSpace(slot.ContainedItem);
                    if (freeLoc == null) continue;
                    var mvOld = ItemManipulator.Move(slot.ContainedItem, stash.Grid.CreateItemAddress(freeLoc), _invController, true);
                    if (mvOld.Succeeded) await _invController.TryRunNetworkTransaction(mvOld, null);
                }

                // 3. Equip snapshot slots
                foreach (var kv in snap.Slots)
                {
                    if (!Enum.TryParse<EquipmentSlot>(kv.Key, out var st)) continue;
                    var slot = equip.GetSlot(st);
                    if (slot == null) continue;
                    WeaponBuildNode? wTree = null;
                    snap.WeaponTrees?.TryGetValue(kv.Key, out wTree);
                    if (wTree != null)
                    {
                        if (MatchesWeaponTree(slot.ContainedItem, wTree)) continue;
                    }
                    else if (slot.ContainedItem != null && slot.ContainedItem.StringTemplateId == kv.Value)
                    {
                        continue;
                    }

                    Item? candidate = wTree != null
                        ? stash.GetAllItems().FirstOrDefault(i => i != null && i != stash && MatchesWeaponTree(i, wTree))
                        : stash.GetAllItems().FirstOrDefault(i => i != null && i != stash && i.StringTemplateId == kv.Value);
                    if (candidate == null && wTree != null)
                    {
                        var existingWep = (slot.ContainedItem is Weapon cw && cw.StringTemplateId == wTree.TplId) ? cw : null;
                        candidate = await AssembleWeaponFromTreeAsync(wTree, stash.Grid, existingWep);
                    }
                    if (candidate == null) continue;

                    if (candidate == slot.ContainedItem) continue;

                    if (slot.ContainedItem != null)
                    {
                        var freeLoc = stash.Grid.FindFreeSpace(slot.ContainedItem);
                        if (freeLoc == null) continue;
                        var mvOld = ItemManipulator.Move(slot.ContainedItem, stash.Grid.CreateItemAddress(freeLoc), _invController, true);
                        if (mvOld.Succeeded) await _invController.TryRunNetworkTransaction(mvOld, null);
                    }

                    var mvNew = ItemManipulator.Move(candidate, slot.CreateItemAddress(), _invController, true);
                    if (mvNew.Succeeded) await _invController.TryRunNetworkTransaction(mvNew, null);
                }

                // 3b. Equip Special Slots in Pockets
                if (snap.SpecialSlots != null && snap.SpecialSlots.Count > 0 &&
                    equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem is CompoundItem pocketsCi && pocketsCi.Slots != null)
                {
                    foreach (var kv in snap.SpecialSlots)
                    {
                        var spSlot = pocketsCi.Slots.FirstOrDefault(s => s != null && string.Equals(s.ID, kv.Key, StringComparison.OrdinalIgnoreCase));
                        if (spSlot == null) continue;
                        if (spSlot.ContainedItem != null && spSlot.ContainedItem.StringTemplateId == kv.Value) continue;

                        var candidate = stash.GetAllItems().FirstOrDefault(x => x != null && x != stash && x.StringTemplateId == kv.Value);
                        if (candidate == null) continue;

                        if (spSlot.ContainedItem != null)
                        {
                            var freeLoc = stash.Grid.FindFreeSpace(spSlot.ContainedItem);
                            if (freeLoc == null) continue;
                            var mvOld = ItemManipulator.Move(spSlot.ContainedItem, stash.Grid.CreateItemAddress(freeLoc), _invController, true);
                            if (mvOld.Succeeded) await _invController.TryRunNetworkTransaction(mvOld, null);
                        }

                        var mvSp = ItemManipulator.Move(candidate, spSlot.CreateItemAddress(), _invController, true);
                        if (mvSp.Succeeded) await _invController.TryRunNetworkTransaction(mvSp, null);
                    }
                }

                // 4. Fill Rig / Pockets / Backpack / SecuredContainer from snapshot (exact grid/slot placement)
                if (snap.ExactContainerItems != null && snap.ExactContainerItems.Count > 0)
                {
                    foreach (var entry in snap.ExactContainerItems)
                    {
                        if (!Enum.TryParse<EquipmentSlot>(entry.ContainerSlot, out var cSlot)) continue;
                        if (equip.GetSlot(cSlot)?.ContainedItem is not CompoundItem ci || ci.Grids == null) continue;
                        var targetGrid = ci.Grids.FirstOrDefault(g => g != null && string.Equals(g.ID, entry.GridId, StringComparison.OrdinalIgnoreCase))
                                         ?? ci.Grids.FirstOrDefault(g => g != null);
                        if (targetGrid == null) continue;

                        var exactLoc = new LocationInGrid(entry.X, entry.Y, entry.Vertical ? ItemRotation.Vertical : ItemRotation.Horizontal);
                        var atLoc = targetGrid.ItemCollection.FirstOrDefault(kv => kv.Value != null && kv.Value.x == entry.X && kv.Value.y == entry.Y).Key;
                        if (atLoc != null && atLoc.StringTemplateId == entry.TplId)
                        {
                            if (atLoc.StackMaxSize > 1 && entry.Count > 0 && atLoc.StackObjectsCount != entry.Count)
                            {
                                if (atLoc.StackObjectsCount > entry.Count)
                                {
                                    int excess = atLoc.StackObjectsCount - entry.Count;
                                    var freeLoc = stash.Grid.FindFreeSpace(atLoc);
                                    if (freeLoc != null)
                                    {
                                        var spRes = ItemManipulator.SplitExact(atLoc, excess, stash.Grid.CreateItemAddress(freeLoc), _invController, _invController, true);
                                        if (spRes.Succeeded) await _invController.TryRunNetworkTransaction(spRes, null);
                                    }
                                }
                                else
                                {
                                    int needAdd = entry.Count - atLoc.StackObjectsCount;
                                    foreach (var src in stash.GetAllItems().Where(x => x != null && x != stash && x.StringTemplateId == entry.TplId).ToList())
                                    {
                                        if (needAdd <= 0) break;
                                        int take = Math.Min(needAdd, src.StackObjectsCount);
                                        var trRes = ItemManipulator.TransferMax(src, atLoc, take, _invController, true);
                                        if (trRes.Succeeded)
                                        {
                                            await _invController.TryRunNetworkTransaction(trRes, null);
                                            needAdd = entry.Count - atLoc.StackObjectsCount;
                                        }
                                    }
                                }
                            }
                            continue;
                        }

                        var candidate = stash.GetAllItems()
                            .Where(x => x != null && x != stash && x.StringTemplateId == entry.TplId)
                            .OrderByDescending(x => x.StackObjectsCount)
                            .FirstOrDefault();
                        if (candidate == null) continue;

                        Item? placedItem = null;
                        bool moved = false;
                        if (targetGrid.HasFreeSpace(candidate, exactLoc))
                        {
                            if (candidate.StackMaxSize > 1 && entry.Count > 0 && candidate.StackObjectsCount > entry.Count)
                            {
                                var beforeGridIds = new HashSet<string>(targetGrid.Items.Select(x => x.Id));
                                var spExact = ItemManipulator.SplitExact(candidate, entry.Count, targetGrid.CreateItemAddress(exactLoc), _invController, _invController, true);
                                if (spExact.Succeeded)
                                {
                                    await _invController.TryRunNetworkTransaction(spExact, null);
                                    placedItem = targetGrid.Items.FirstOrDefault(x => !beforeGridIds.Contains(x.Id) && x.StringTemplateId == entry.TplId);
                                    moved = true;
                                }
                            }
                            else
                            {
                                var mvExact = ItemManipulator.Move(candidate, targetGrid.CreateItemAddress(exactLoc), _invController, true);
                                if (mvExact.Succeeded)
                                {
                                    await _invController.TryRunNetworkTransaction(mvExact, null);
                                    placedItem = candidate;
                                    moved = true;
                                }
                            }
                        }
                        if (!moved)
                        {
                            if (candidate.StackMaxSize > 1 && entry.Count > 0 && candidate.StackObjectsCount > entry.Count)
                            {
                                var freeInCi = ci.Grids.Select(g => g != null ? (Grid: g, Loc: g.FindFreeSpace(candidate)) : default)
                                    .FirstOrDefault(p => p.Grid != null && p.Loc != null);
                                if (freeInCi.Grid != null && freeInCi.Loc != null)
                                {
                                    var beforeIds = new HashSet<string>(freeInCi.Grid.Items.Select(x => x.Id));
                                    var spFallback = ItemManipulator.SplitExact(candidate, entry.Count, freeInCi.Grid.CreateItemAddress(freeInCi.Loc), _invController, _invController, true);
                                    if (spFallback.Succeeded)
                                    {
                                        await _invController.TryRunNetworkTransaction(spFallback, null);
                                        placedItem = freeInCi.Grid.Items.FirstOrDefault(x => !beforeIds.Contains(x.Id) && x.StringTemplateId == entry.TplId);
                                        moved = true;
                                    }
                                }
                            }
                            if (!moved)
                            {
                                var res = ItemManipulator.QuickFindAppropriatePlace(candidate, _invController, new[] { ci }, ItemManipulator.EMoveItemOrder.PickUp, true);
                                if (res.Succeeded)
                                {
                                    await _invController.TryRunNetworkTransaction(res, null);
                                    placedItem = candidate;
                                    moved = true;
                                }
                            }
                        }

                        if (placedItem != null && placedItem.StackMaxSize > 1 && entry.Count > placedItem.StackObjectsCount)
                        {
                            int needAdd = entry.Count - placedItem.StackObjectsCount;
                            foreach (var src in stash.GetAllItems()
                                .Where(x => x != null && x != stash && x != placedItem && x.StringTemplateId == entry.TplId && x.StackObjectsCount > 0)
                                .OrderByDescending(x => x.StackObjectsCount)
                                .ToList())
                            {
                                if (needAdd <= 0) break;
                                int take = Math.Min(needAdd, src.StackObjectsCount);
                                var trRes = ItemManipulator.TransferMax(src, placedItem, take, _invController, true);
                                if (trRes.Succeeded)
                                {
                                    await _invController.TryRunNetworkTransaction(trRes, null);
                                    needAdd = entry.Count - placedItem.StackObjectsCount;
                                }
                            }
                        }
                    }
                }
                else
                {
                    var targets = new[]
                    {
                        equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem,
                        equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem,
                        equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem,
                        equip.GetSlot(EquipmentSlot.SecuredContainer)?.ContainedItem as CompoundItem
                    }.Where(c => c != null).Cast<CompoundItem>().ToArray();

                    if (targets.Length > 0)
                    {
                        foreach (var kv in snap.ContainerItems)
                        {
                            int haveEquipped = targets.Sum(t => t.Grids?.SelectMany(g => g.Items).Count(i => i != null && i.StringTemplateId == kv.Key) ?? 0);
                            int need = Math.Max(0, kv.Value - haveEquipped);
                            for (int i = 0; i < need; i++)
                            {
                                var candidate = stash.GetAllItems().FirstOrDefault(x => x != null && x != stash && x.StringTemplateId == kv.Key);
                                if (candidate == null) break;
                                var res = ItemManipulator.QuickFindAppropriatePlace(candidate, _invController, targets, ItemManipulator.EMoveItemOrder.PickUp, true);
                                if (res.Succeeded) await _invController.TryRunNetworkTransaction(res, null);
                                else break;
                            }
                        }
                    }
                }

                // 5. Заряжаем магазины в экипированном оружии и в разгрузке/карманах/рюкзаке/подсумке патронами из схрона
                var failedSnapBoxIds = new HashSet<string>();
                IEnumerable<Item> GetSnapshotPool()
                {
                    var p = stash.GetAllItems().AsEnumerable();
                    var stTbl = _invController.Inventory?.SortingTable;
                    return stTbl != null ? p.Concat(stTbl.GetAllItems()) : p;
                }

                async System.Threading.Tasks.Task FillSnapshotMagAsync(Magazine mag, string caliber)
                {
                    string normCal = NormalizeCaliber(caliber);
                    var failedIds = new HashSet<string>();
                    int guard = 0;
                    while (mag.Count < mag.MaxCount && guard++ < 64)
                    {
                        var am = await FindOrUnpackBestAmmoAsync(GetSnapshotPool, normCal, mag, null, failedIds, failedSnapBoxIds);
                        if (am == null) break;
                        int take = Math.Min(am.StackObjectsCount, mag.MaxCount - mag.Count);
                        if (take <= 0) break;
                        var loadRes = mag.Apply(_invController, am, take, true);
                        if (!loadRes.Succeeded) { failedIds.Add(am.Id); continue; }
                        var tx = await _invController.TryRunNetworkTransaction(loadRes, null);
                        if (tx.Failed) { failedIds.Add(am.Id); continue; }
                    }
                }

                foreach (var wSlot in new[] { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster })
                {
                    if (equip.GetSlot(wSlot)?.ContainedItem is not Weapon wep) continue;
                    var wMagSlot = wep.GetMagazineSlot();
                    var wMag = wep.GetCurrentMagazine();
                    if (wMag != null && wMag.Count < wMag.MaxCount)
                    {
                        // Магазин внутри оружия нельзя зарядить напрямую — снимаем в сортировочный стол (или схрон), заряжаем и возвращаем
                        var tempGrid = _invController.Inventory?.SortingTable?.Grid ?? stash.Grid;
                        var tempLoc = tempGrid.FindFreeSpace(wMag);
                        if (tempLoc != null && wMagSlot != null)
                        {
                            var mvOut = ItemManipulator.Move(wMag, tempGrid.CreateItemAddress(tempLoc), _invController, true);
                            if (mvOut.Succeeded)
                            {
                                await _invController.TryRunNetworkTransaction(mvOut, null);
                                await FillSnapshotMagAsync(wMag, wep.AmmoCaliber);
                                var mvBack = ItemManipulator.Move(wMag, wMagSlot.CreateItemAddress(), _invController, true);
                                if (mvBack.Succeeded) await _invController.TryRunNetworkTransaction(mvBack, null);
                            }
                        }
                    }

                    var chSlot = wep.Chambers?.FirstOrDefault();
                    if (chSlot != null && chSlot.ContainedItem == null)
                    {
                        var chAm = await FindOrUnpackBestAmmoAsync(
                            GetSnapshotPool, NormalizeCaliber(wep.AmmoCaliber), null, chSlot, new HashSet<string>(), failedSnapBoxIds);
                        if (chAm != null)
                        {
                            if (chAm.StackObjectsCount == 1)
                            {
                                var op = ItemManipulator.Move(chAm, chSlot.CreateItemAddress(), _invController, true);
                                if (op.Succeeded) await _invController.TryRunNetworkTransaction(op, null);
                            }
                            else
                            {
                                var op = ItemManipulator.SplitExact(chAm, 1, chSlot.CreateItemAddress(), _invController, _invController, true);
                                if (op.Succeeded) await _invController.TryRunNetworkTransaction(op, null);
                            }
                        }
                    }

                    foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
                    {
                        if (equip.GetSlot(st)?.ContainedItem is not CompoundItem ci) continue;
                        foreach (var mag in ci.GetAllItems().OfType<Magazine>().Where(m => m.Count < m.MaxCount && (wep.GetMagazineSlot()?.CanAccept(m) ?? false)).ToList())
                            await FillSnapshotMagAsync(mag, wep.AmmoCaliber);
                    }
                }
                if (CustomDragState.EftSession != null)
                    await CustomDragState.EftSession.FlushOperationQueue();
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }

            if (unbuyable.Count > 0)
            {
                var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                var msg = new System.Text.StringBuilder(Loc.T("Остальное снаряжение куплено и надето.\nНе удалось купить (низкий уровень лояльности торговца, лимит или Барахолка с 15 ур.):\n\n", "Remaining gear purchased and equipped.\nFailed to buy (low trader LL, purchase limit, or Flea Market unlocks at lv 15):\n\n"));
                foreach (var (tplId, cnt) in unbuyable)
                {
                    string name = factory?.CreateItem(MongoID.Generate(), tplId, null)?.LocalizedShortName() ?? tplId;
                    msg.AppendLine($"<color=#E06050>• {name} x{cnt}</color>");
                }
                ShowLoadoutPopup(Loc.T("ЧАСТЬ ПРЕДМЕТОВ НЕ КУПЛЕНА", "SOME ITEMS NOT PURCHASED"), msg.ToString(), null);
            }
        }

        private void ShowLoadoutPopup(string title, string body, Action? onBuyAndEquip)
        {
            if (_loadoutPopup != null) Destroy(_loadoutPopup);
            var popup = FastMenuWidgets.CreatePanel("LastLoadoutPopup", _canvasRoot,
                new Vector2(0.32f, 0.28f), new Vector2(0.68f, 0.72f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.BorderOlive);
            _loadoutPopup = popup;

            FastMenuWidgets.CreateText(popup.transform, _font, title, 14f,
                new Vector2(0.04f, 0.85f), new Vector2(0.88f, 0.97f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(popup.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => Destroy(popup));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.89f, 0.87f);
            crt.anchorMax = new Vector2(0.97f, 0.96f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            FastMenuWidgets.CreateText(popup.transform, _font, body, 12f,
                new Vector2(0.05f, 0.20f), new Vector2(0.95f, 0.84f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);

            if (onBuyAndEquip != null)
            {
                var buyBtn = FastMenuWidgets.CreateButton(popup.transform, _font, Loc.T("КУПИТЬ И ОДЕТЬ", "BUY & EQUIP"), 12.5f,
                    FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                    {
                        Destroy(popup);
                        onBuyAndEquip();
                    });
                var brt = buyBtn.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(0.08f, 0.05f);
                brt.anchorMax = new Vector2(0.48f, 0.16f);
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
            }

            var cancelBtn = FastMenuWidgets.CreateButton(popup.transform, _font, onBuyAndEquip != null ? Loc.Eft("Cancel").ToUpperInvariant() : "OK", 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => Destroy(popup));
            var nrt = cancelBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(onBuyAndEquip != null ? 0.52f : 0.30f, 0.05f);
            nrt.anchorMax = new Vector2(onBuyAndEquip != null ? 0.92f : 0.70f, 0.16f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private void OpenAmmoMagsMedWindow(bool medsOnly)
        {
            if (_invController == null) return;
            if (medsOnly)
            {
                CustomMedicineWindow.Open(_invController, _canvasRoot, _font, _profile, Refresh);
                return;
            }
            var equip = _invController.Inventory?.Equipment;
            if (equip == null) return;
            var weapons = new[]
            {
                equip.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem as Weapon,
                equip.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem as Weapon,
                equip.GetSlot(EquipmentSlot.Holster)?.ContainedItem as Weapon
            }.Where(w => w != null).Cast<Weapon>().ToList();

            CustomMedicineWindow.OpenAmmoMags(weapons, _invController, _canvasRoot, _font, _profile, Refresh);
        }

        private void TryEquipDragged(EquipmentSlot slotType)
        {
            if (slotType == EquipmentSlot.Dogtag) return;
            var dragged = CustomDragState.DraggedItem;
            if (dragged == null || _invController?.Inventory?.Equipment == null) return;
            var slot = _invController.Inventory.Equipment.GetSlot(slotType);
            if (slot == null) return;

            if (slot.ContainedItem != null && CustomDragState.TryDropOnItem(_invController, dragged, slot.ContainedItem))
                return;

            CustomDragState.TryMove(_invController, dragged, slot.CreateItemAddress());
        }

        private static bool IsScavTransferEmpty(InventoryEquipment equip)
        {
            foreach (var sl in equip.AllSlots)
            {
                if (sl == null || sl.ID == EquipmentSlot.SecuredContainer.ToString()) continue;
                if (sl.ID == EquipmentSlot.Pockets.ToString())
                {
                    if (sl.ContainedItem is CompoundItem pk && pk.Grids != null && pk.Grids.Any(g => g.Items.Any()))
                        return false;
                    continue;
                }
                if (sl.ContainedItem != null) return false;
            }
            return true;
        }

        public void Refresh()
        {
            bool isScav = CustomDragState.IsScavSelected;
            double scavLeft = 0;
            bool scavOnCooldown = isScav && IsScavOnCooldown(out scavLeft);
            var scavProf = CustomDragState.ActiveScavProfile ?? CustomDragState.EftSession?.ProfileOfPet;
            var activeEquip = isScav
                ? scavProf?.Inventory?.Equipment
                : _invController?.Inventory?.Equipment;
            if (activeEquip == null) return;

            bool hasPostRaidFlag = isScav && HasScavPostRaidLoot();
            if (hasPostRaidFlag && IsScavTransferEmpty(activeEquip) && !_isRegeneratingScav)
            {
                _ = RegenerateScavAsync();
                return;
            }

            bool scavHasPostRaidLoot = hasPostRaidFlag;
            bool scavReadOnly = isScav && !scavHasPostRaidLoot;
            _dirty = false;
            _equipOutlines.Clear();

            foreach (var btnGo in _pmcActionButtons)
            {
                if (btnGo != null) btnGo.SetActive(!isScav);
            }
            if (_scavDumpBtn != null) _scavDumpBtn.gameObject.SetActive(scavHasPostRaidLoot);
            if (_scavSellFenceBtn != null) _scavSellFenceBtn.gameObject.SetActive(scavHasPostRaidLoot);
            if (!isScav && _equipBtn != null)
            {
                bool hasWeapon = activeEquip.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem != null ||
                                 activeEquip.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem != null ||
                                 activeEquip.GetSlot(EquipmentSlot.Holster)?.ContainedItem != null;
                _equipBtn.gameObject.SetActive(true);
                var eqTmp = _equipBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (eqTmp != null)
                {
                    string desiredText = hasWeapon
                        ? Loc.T("МАГАЗИНЫ/ПАТРОНЫ\nГРАНАТЫ", "MAGAZINES/AMMO\nGRENADES")
                        : Loc.T("ГРАНАТЫ", "GRENADES");
                    if (eqTmp.text != desiredText)
                    {
                        eqTmp.text = desiredText;
                        float nw = Mathf.Ceil(eqTmp.GetPreferredValues(desiredText).x) + 18f;
                        var eqLe = _equipBtn.gameObject.GetComponent<LayoutElement>() ?? _equipBtn.gameObject.AddComponent<LayoutElement>();
                        eqLe.preferredWidth = nw;
                        eqLe.minWidth = nw;
                    }
                }
            }
            if (_sideBtnTxt != null)
            {
                string pmcUpper = Loc.Eft("PMC", "ЧВК", "PMC").ToUpperInvariant();
                string scavUpper = Loc.Eft("Savage", "ДИКИЙ", "SCAV").ToUpperInvariant();
                _sideBtnTxt.text = !isScav
                    ? $"{pmcUpper} ▼"
                    : scavOnCooldown
                        ? $"{scavUpper} ({TimeSpan.FromSeconds(scavLeft):mm\\:ss}) ▼"
                        : $"{scavUpper} ▼";
            }

            foreach (var kv in _slotHosts)
            {
                var host = kv.Value;
                var slot = activeEquip.GetSlot(kv.Key);
                var item = slot?.ContainedItem;
                if (_slotBackIcons.TryGetValue(kv.Key, out var backImg) && backImg != null)
                {
                    if (backImg.sprite == null && slot != null)
                        backImg.sprite = FastMenuWidgets.GetEquipmentSlotBackSprite(kv.Key, slot.Name);
                    backImg.gameObject.SetActive(item == null && backImg.sprite != null);
                }
                bool ro = scavReadOnly || kv.Key == EquipmentSlot.Dogtag;
                bool insured = item != null && CustomDragState.TradingSession?.InsuranceCompany?.Insured(item.Id) == true;
                string iconKey = item != null ? CustomDragState.GetIconCacheKey(item) : "";
                string durKey = item != null
                    ? (FastMenuWidgets.TryGetEffectiveDurability(item, out float dc, out float dm) ? $"{dc:0}/{dm:0}" : "") +
                      (item is Weapon w ? $"|{w.GetCurrentMagazine()?.Count ?? -1}" : "")
                    : "";
                if (host.childCount > 0 &&
                    _renderedLeftSlotState.TryGetValue(kv.Key, out var prevSlotState) &&
                    prevSlotState.ItemId == item?.Id &&
                    ReferenceEquals(prevSlotState.ItemRef, item) &&
                    ReferenceEquals(prevSlotState.InvCtrl, _invController) &&
                    prevSlotState.ReadOnly == ro &&
                    prevSlotState.Insured == insured &&
                    prevSlotState.IconKey == iconKey &&
                    prevSlotState.DurKey == durKey)
                {
                    continue;
                }
                for (int i = host.childCount - 1; i >= 0; i--)
                    Destroy(host.GetChild(i).gameObject);

                _renderedLeftSlotState[kv.Key] = (item?.Id, item, _invController, ro, insured, iconKey, durKey);
                if (item != null)
                {
                    SpawnSlotItem(host, item, ro);
                }
                else
                {
                    var hostOutl = host.GetComponent<Outline>() ?? host.parent?.GetComponent<Outline>();
                    if (hostOutl != null) hostOutl.effectColor = FastMenuWidgets.BorderOlive;
                }
                if (_swapBtns.TryGetValue(kv.Key, out var swb) && swb != null)
                {
                    swb.gameObject.SetActive(!isScav && item != null);
                    if (!isScav && item != null) swb.transform.SetAsLastSibling();
                }
            }

            RebuildRightContainers(activeEquip, isScav, scavReadOnly);
            UpdateStats();
            UpdateGearWarnings();
        }

        private void RebuildRightContainers(InventoryEquipment activeEquip, bool isScav, bool readOnly)
        {
            if (_rightContainersContent == null) return;
            for (int i = _rightContainersContent.childCount - 1; i >= 0; i--)
                Destroy(_rightContainersContent.GetChild(i).gameObject);

            BuildContainerRow(Loc.Eft("Tactical rig", "РАЗГРУЗКА", "TACTICAL RIG").ToUpperInvariant(), EquipmentSlot.TacticalVest, activeEquip, isScav, readOnly);
            if (!isScav || !readOnly) BuildPocketsRow(activeEquip, isScav, readOnly);
            BuildContainerRow(Loc.Eft("Backpack").ToUpperInvariant(), EquipmentSlot.Backpack, activeEquip, isScav, readOnly);
            if (!isScav) BuildContainerRow(Loc.Eft("Secured container", "ПОДСУМОК", "SECURED CONTAINER").ToUpperInvariant(), EquipmentSlot.SecuredContainer, activeEquip, false, false);
        }

        private void BuildContainerRow(string title, EquipmentSlot slotType, InventoryEquipment activeEquip, bool isScav, bool readOnly)
        {
            var container = activeEquip.GetSlot(slotType)?.ContainedItem as CompoundItem;
            bool hideGrids = isScav && readOnly;
            var packed = (!hideGrids && container?.Grids != null && container.Grids.Length > 0)
                ? FastMenuWidgets.PackContainerGrids(container, SubCell, 520f, 5f, out float packW, out float packH)
                : new List<(EFT.InventoryLogic.Grid Grid, float X, float Y, float W, float H)>();
            float totalPackedH = packed.Count > 0 ? packed.Max(p => p.Y + p.H) : 0f;
            float totalPackedW = packed.Count > 0 ? packed.Max(p => p.X + p.W) : 0f;
            var bpSlots = (FastMenuWidgets.IsBackpackGunSlotModInstalled && slotType == EquipmentSlot.Backpack && !hideGrids && container?.Slots != null)
                ? container.Slots.Where(s => s != null && !s.Locked).ToList()
                : null;
            bool placeBpSlotUnderEquip = bpSlots != null && bpSlots.Count == 1 && totalPackedH >= 170f;
            float bpSlotW = placeBpSlotUnderEquip ? 100f : 76f;
            float bpSlotH = placeBpSlotUnderEquip ? Mathf.Clamp(totalPackedH - 108f, 136f, 200f) : 154f;
            float bpSlotsStartX = totalPackedW > 0f ? totalPackedW + 8f : 0f;
            float bpSlotsTotalW = (!placeBpSlotUnderEquip && bpSlots != null && bpSlots.Count > 0)
                ? (bpSlotsStartX + bpSlots.Count * (bpSlotW + 6f))
                : totalPackedW;
            float minBpH = (bpSlots != null && bpSlots.Count > 0)
                ? (placeBpSlotUnderEquip ? (108f + bpSlotH) : bpSlotH)
                : 0f;
            float rowH = Mathf.Max(116f, Math.Max(totalPackedH, minBpH) + 20f);
            float rowW = Math.Max(560f, 116f + Math.Max(totalPackedW, bpSlotsTotalW) + 18f);

            var row = FastMenuWidgets.CreatePanel($"Row_{slotType}", _rightContainersContent, Vector2.zero, Vector2.one,
                Color.clear, Color.clear);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = rowH;
            rle.minHeight = rowH;
            rle.preferredWidth = rowW;
            rle.minWidth = rowW;

            // Left equip slot strictly 2x2 (100x100 px = 2 * CellSize) just like Headwear/ArmorVest
            float boxSize = 2f * CellSize;
            var slotBox = FastMenuWidgets.CreatePanel($"Equip_{slotType}", row.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var sbrt = slotBox.GetComponent<RectTransform>();
            sbrt.pivot = new Vector2(0f, 1f);
            sbrt.anchoredPosition = new Vector2(8f, -8f);
            sbrt.sizeDelta = new Vector2(boxSize, boxSize);

            if (container == null)
            {
                var cSlot = activeEquip.GetSlot(slotType);
                var backSprite = FastMenuWidgets.GetEquipmentSlotBackSprite(slotType, cSlot?.Name);
                if (backSprite != null)
                {
                    var backGo = FastMenuWidgets.CreateRect("SlotBackIcon", slotBox.transform,
                        new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.80f), new Color(1f, 1f, 1f, 0.36f));
                    var bImg = backGo.GetComponent<Image>();
                    bImg.sprite = backSprite;
                    bImg.preserveAspect = true;
                    bImg.raycastTarget = false;
                }
            }
            FastMenuWidgets.CreateText(slotBox.transform, _font, title, 12f,
                new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.98f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);
            var itemHost = FastMenuWidgets.CreateRect("ItemHost", slotBox.transform,
                new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.78f), Color.clear);

            if (!isScav)
            {
                slotBox.AddComponent<CustomDropZone>().OnDropAction = _ => TryEquipDragged(slotType);
                var sh = slotBox.AddComponent<CustomSlotDragHighlight>();
                sh.Slot = activeEquip.GetSlot(slotType);
                sh.InvController = _invController;
                sh.CanHighlight = () => !CustomDragState.IsScavSelected;
                sh.TargetBg = slotBox.GetComponent<Image>();
                sh.TargetOutline = slotBox.GetComponent<Outline>();
                sh.NormalColor = FastMenuWidgets.SlotBg;
                sh.NormalBorderColor = FastMenuWidgets.BorderOlive;
                var emptyBtn = slotBox.AddComponent<Button>();
                emptyBtn.transition = Selectable.Transition.None;
                emptyBtn.onClick.AddListener(() =>
                {
                    if (CustomDragState.IsScavSelected) return;
                    if (CustomDragState.DraggedItem != null || CustomDragState.DraggedTraderItem != null) return;
                    var sl = _invController?.Inventory?.Equipment?.GetSlot(slotType);
                    if (sl != null && sl.ContainedItem == null)
                        CustomMedicineWindow.OpenSlot(slotType, sl, _invController!, _canvasRoot, _font, _profile, Refresh);
                });
            }
            if (container != null)
            {
                SpawnSlotItem(itemHost.transform, container, readOnly);
                if (!isScav)
                {
                    var swapBtn = FastMenuWidgets.CreateButton(slotBox.transform, _font, "↻", 12f,
                        new Color(0.16f, 0.17f, 0.19f, 0.92f), FastMenuWidgets.TextGold, () =>
                        {
                            if (CustomDragState.IsScavSelected) return;
                            var sl = _invController?.Inventory?.Equipment?.GetSlot(slotType);
                            if (sl != null)
                                CustomMedicineWindow.OpenSlot(slotType, sl, _invController!, _canvasRoot, _font, _profile, Refresh);
                        });
                    var swrt = swapBtn.GetComponent<RectTransform>();
                    swrt.anchorMin = new Vector2(1f, 1f);
                    swrt.anchorMax = new Vector2(1f, 1f);
                    swrt.pivot = new Vector2(1f, 1f);
                    swrt.anchoredPosition = new Vector2(-2f, -2f);
                    swrt.sizeDelta = new Vector2(20f, 18f);
                }
            }

            if (hideGrids) return;

            // Right internal grids starting cleanly after the 100x100 slot (square-packed)
            var gridsHost = FastMenuWidgets.CreateRect("GridsHost", row.transform,
                Vector2.zero, Vector2.one, Color.clear);
            var ghrt = gridsHost.GetComponent<RectTransform>();
            ghrt.offsetMin = new Vector2(116f, 6f);
            ghrt.offsetMax = new Vector2(-6f, -8f);
            gridsHost.GetComponent<Image>().raycastTarget = false;
            if (container != null && ModularInventoryLayout.IsModularContainer(container) && packed.Count > 0)
            {
                string scopeKey = !string.IsNullOrEmpty(container.StringTemplateId) ? container.StringTemplateId : container.Id;
                var modHost = gridsHost.AddComponent<ModularLayoutHost>();
                modHost.ScopeKey = scopeKey;
                modHost.FillColor = new Color(0.04f, 0.045f, 0.05f, 0.94f);
                modHost.BorderColor = FastMenuWidgets.BorderOlive;
                modHost.BorderThickness = 1.5f;

                // Edit/Done button directly under the Tactical Rig equipment slot
                var editBtn = FastMenuWidgets.CreateButton(row.transform, _font,
                    Loc.T("СЕТКА", "EDIT"), 10.5f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold,
                    () => ModularInventoryLayout.ToggleEditMode(scopeKey));
                editBtn.gameObject.name = "ModEditBtn";
                var ebrt = editBtn.GetComponent<RectTransform>();
                ebrt.anchorMin = new Vector2(0f, 1f);
                ebrt.anchorMax = new Vector2(0f, 1f);
                ebrt.pivot = new Vector2(0f, 1f);
                ebrt.anchoredPosition = new Vector2(8f, -8f - boxSize - 4f);
                ebrt.sizeDelta = new Vector2(boxSize, 20f);
                ModularInventoryLayout.ApplyEditButtonStyle(editBtn, ModularInventoryLayout.IsEditMode(scopeKey));
                ModularInventoryLayout.AttachRightClickReset(editBtn, scopeKey, _canvasRoot, _font);
                modHost.OnEditStateChanged = isEditing => ModularInventoryLayout.ApplyEditButtonStyle(editBtn, isEditing);

                // Dynamically expand Row_TacticalVest height & width so Pockets/Backpack/Secured shift down
                // and the horizontal scrollbar appears when compartments move right.
                modHost.OnBoundsChanged = bounds =>
                {
                    if (rle == null) return;
                    float neededH = Mathf.Max(136f, (-bounds.yMin) + 20f);
                    float neededW = Math.Max(560f, 116f + bounds.xMax + 18f);
                    bool changed = Mathf.Abs(rle.preferredHeight - neededH) > 0.5f || Mathf.Abs(rle.preferredWidth - neededW) > 0.5f;
                    if (changed)
                    {
                        rle.preferredHeight = neededH;
                        rle.minHeight = neededH;
                        rle.preferredWidth = neededW;
                        rle.minWidth = neededW;
                        if (_rightContainersContent != null)
                            LayoutRebuilder.MarkLayoutForRebuild(_rightContainersContent);
                    }
                };

                foreach (var (grid, gx, gy, gw, gh) in packed)
                {
                    var modGo = new GameObject($"ModBlock_{grid.ID}", typeof(RectTransform));
                    modGo.transform.SetParent(gridsHost.transform, false);
                    var modRt = modGo.GetComponent<RectTransform>();
                    modRt.anchorMin = new Vector2(0f, 1f);
                    modRt.anchorMax = new Vector2(0f, 1f);
                    modRt.pivot = new Vector2(0f, 1f);

                    RenderSubGrid(grid, modGo.transform, Vector2.zero, gw, gh, readOnly);

                    modHost.RegisterBlock(grid.ID, modRt, new Vector2(gx, -gy), new Vector2(gw, gh));
                }

                modHost.FinalizeAndResolveOverlaps();
            }
            else
            {
                foreach (var (grid, gx, gy, gw, gh) in packed)
                {
                    RenderSubGrid(grid, gridsHost.transform, new Vector2(gx, -gy), gw, gh, readOnly);
                }
            }
            if (bpSlots != null && bpSlots.Count > 0)
            {
                float sx = bpSlotsStartX;
                foreach (var bpSlot in bpSlots)
                {
                    var capturedBpSlot = bpSlot;
                    Transform slotParent = placeBpSlotUnderEquip ? row.transform : gridsHost.transform;
                    var bpSlotBox = FastMenuWidgets.CreatePanel($"BpSlot_{bpSlot.ID}", slotParent,
                        new Vector2(0f, 1f), new Vector2(0f, 1f),
                        FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                    var bsrt = bpSlotBox.GetComponent<RectTransform>();
                    bsrt.pivot = new Vector2(0f, 1f);
                    bsrt.anchoredPosition = placeBpSlotUnderEquip ? new Vector2(8f, -114f) : new Vector2(sx, 0f);
                    bsrt.sizeDelta = new Vector2(bpSlotW, bpSlotH);

                    FastMenuWidgets.CreateText(bpSlotBox.transform, _font, FastMenuWidgets.GetSlotDisplayLabel(bpSlot), 11f,
                        new Vector2(0.04f, 0.84f), new Vector2(0.96f, 0.99f),
                        TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);
                    var bpItemHost = FastMenuWidgets.CreateRect("ItemHost", bpSlotBox.transform,
                        new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.84f), Color.clear);
                    bpItemHost.GetComponent<Image>().raycastTarget = false;

                    float hostW = bpSlotW * 0.90f;
                    float hostH = bpSlotH * 0.80f;

                    string compat = FastMenuWidgets.GetBackpackSlotCompatibilityText(bpSlot);
                    if (!string.IsNullOrEmpty(compat))
                    {
                        var hover = bpSlotBox.AddComponent<BackpackSlotCompatHover>();
                        hover.CanvasRoot = _canvasRoot;
                        hover.Font = _font;
                        hover.Slot = capturedBpSlot;
                        hover.CompatText = compat;
                    }

                    if (!isScav && !readOnly)
                    {
                        var sh = bpSlotBox.AddComponent<CustomSlotDragHighlight>();
                        sh.Slot = capturedBpSlot;
                        sh.InvController = _invController;
                        sh.CanHighlight = () => !CustomDragState.IsScavSelected;
                        sh.TargetBg = bpSlotBox.GetComponent<Image>();
                        sh.TargetOutline = bpSlotBox.GetComponent<Outline>();
                        sh.NormalColor = FastMenuWidgets.SlotBg;
                        sh.NormalBorderColor = FastMenuWidgets.BorderOlive;
                        bpSlotBox.AddComponent<CustomDropZone>().OnDropAction = ped =>
                        {
                            var dragged = CustomDragState.DraggedItem;
                            if (dragged == null || CustomDragState.IsScavSelected) return;
                            if (capturedBpSlot.ContainedItem == null)
                            {
                                if (CustomDragState.TryMove(_invController, dragged, capturedBpSlot.CreateItemAddress()))
                                    FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                            }
                            else if (capturedBpSlot.ContainedItem != dragged && dragged.CurrentAddress != null)
                            {
                                var existing = capturedBpSlot.ContainedItem;
                                if (!capturedBpSlot.Filters.CheckItemFilter(dragged))
                                {
                                    if (CustomDragState.TryDropOnOccupiedSlotContent(_invController, existing, dragged))
                                    {
                                        FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                                        Refresh();
                                    }
                                    return;
                                }
                                var swapRes = ItemManipulator.Swap(dragged, capturedBpSlot.CreateItemAddress(), existing, dragged.CurrentAddress, _invController, true);
                                if (swapRes.Succeeded)
                                {
                                    CustomDragState.EndDrag();
                                    _ = _invController.TryRunNetworkTransaction(swapRes, null);
                                    FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                                    Refresh();
                                }
                            }
                        };
                    }
                    if (bpSlot.ContainedItem != null)
                    {
                        SpawnSlotItem(bpItemHost.transform, bpSlot.ContainedItem, readOnly);
                        if (bpItemHost.transform.childCount > 0)
                            FastMenuWidgets.ApplyVerticalButtUpIcon(bpItemHost.transform.GetChild(bpItemHost.transform.childCount - 1), bpSlot.ContainedItem, hostW, hostH);
                    }
                    else
                    {
                        FastMenuWidgets.AttachBackpackSlotGhost(bpItemHost.transform, bpSlot, hostW, hostH);
                    }

                    sx += bpSlotW + 6f;
                }
            }
        }

        private void BuildPocketsRow(InventoryEquipment activeEquip, bool isScav, bool readOnly)
        {
            var pockets = activeEquip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem;
            int maxPocketRows = pockets?.Grids != null && pockets.Grids.Length > 0 ? pockets.Grids.Max(g => g.GridHeight) : 1;
            float gridH = Math.Max(1, maxPocketRows) * SubCell;

            var row = FastMenuWidgets.CreatePanel("Row_Pockets", _rightContainersContent, Vector2.zero, Vector2.one,
                Color.clear, Color.clear);
            var ple = row.AddComponent<LayoutElement>();
            ple.preferredHeight = gridH + 28f;
            ple.minHeight = gridH + 28f;

            var pocketsHdr = FastMenuWidgets.CreateText(row.transform, _font, Loc.T("КАРМАНЫ", "POCKETS"), 12f,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);
            var phrt = pocketsHdr.GetComponent<RectTransform>();
            phrt.pivot = new Vector2(0f, 1f);
            phrt.anchoredPosition = new Vector2(8f, -2f);
            phrt.sizeDelta = new Vector2(180f, 18f);

            var host = FastMenuWidgets.CreateRect("Host", row.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Color.clear);
            var hostRt = host.GetComponent<RectTransform>();
            hostRt.pivot = new Vector2(0f, 1f);
            hostRt.anchoredPosition = new Vector2(8f, -22f);
            host.GetComponent<Image>().raycastTarget = false;

            if (pockets == null)
            {
                hostRt.sizeDelta = new Vector2(10f, gridH);
                return;
            }

            float x = 0f;
            if (pockets.Grids != null)
            {
                foreach (var grid in pockets.Grids)
                {
                    float gw = grid.GridWidth * SubCell;
                    float gh = grid.GridHeight * SubCell;
                    RenderSubGrid(grid, host.transform, new Vector2(x, 0f), gw, gh, readOnly);
                    x += gw + 4f;
                }
            }

            if (!isScav && pockets.Slots != null)
            {
                x += 8f;
                var specHdr = FastMenuWidgets.CreateText(row.transform, _font, Loc.T("СПЕЦ СЛОТЫ", "SPECIAL SLOTS"), 12f,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);
                var shrt = specHdr.GetComponent<RectTransform>();
                shrt.pivot = new Vector2(0f, 1f);
                shrt.anchoredPosition = new Vector2(8f + x, -2f);
                shrt.sizeDelta = new Vector2(200f, 18f);

                Sprite? specSprite = null;
                try { specSprite = EFT.Utilities.ResourcesCache.Pop<Sprite>("Slots/Equipment/SpecialSlot"); } catch { }

                foreach (var specSlot in pockets.Slots)
                {
                    var sGo = FastMenuWidgets.CreatePanel($"Spec_{specSlot.Name}", host.transform,
                        new Vector2(0f, 1f), new Vector2(0f, 1f), FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                    var srt = sGo.GetComponent<RectTransform>();
                    srt.pivot = new Vector2(0f, 1f);
                    srt.anchoredPosition = new Vector2(x, 0f);
                    srt.sizeDelta = new Vector2(SubCell, SubCell);

                    if (specSlot.ContainedItem == null && specSprite != null)
                    {
                        var spGo = FastMenuWidgets.CreateRect("SpecBackIcon", sGo.transform,
                            new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f), new Color(1f, 1f, 1f, 0.36f));
                        var spImg = spGo.GetComponent<Image>();
                        spImg.sprite = specSprite;
                        spImg.preserveAspect = true;
                        spImg.raycastTarget = false;
                    }

                    var captured = specSlot;
                    var sh = sGo.AddComponent<CustomSlotDragHighlight>();
                    sh.Slot = captured;
                    sh.InvController = _invController;
                    sh.CanHighlight = () => !CustomDragState.IsScavSelected;
                    sh.TargetBg = sGo.GetComponent<Image>();
                    sh.TargetOutline = sGo.GetComponent<Outline>();
                    sh.NormalColor = FastMenuWidgets.SlotBg;
                    sh.NormalBorderColor = FastMenuWidgets.BorderOlive;
                    sGo.AddComponent<CustomDropZone>().OnDropAction = _ =>
                    {
                        var dragged = CustomDragState.DraggedItem;
                        if (dragged == null) return;
                        if (CustomDragState.TryMove(_invController, dragged, captured.CreateItemAddress()))
                    { /* TryMove already triggers OnRefreshRequested */ }
                    };

                    if (specSlot.ContainedItem != null) SpawnSlotItem(sGo.transform, specSlot.ContainedItem);
                    x += SubCell + 4f;
                }
            }
            hostRt.sizeDelta = new Vector2(Math.Max(10f, x), gridH);
            float rowW = Math.Max(560f, x + 24f);
            ple.preferredWidth = rowW;
            ple.minWidth = rowW;
        }

        private void SpawnSlotItem(Transform host, Item item, bool readOnly = false)
        {
            var iconGo = new GameObject("EquippedIcon", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            iconGo.transform.SetParent(host, false);
            var rt = iconGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var hitImg = iconGo.GetComponent<Image>();
            hitImg.color = Color.clear;

            if (item.BackgroundColor != JsonType.TaxonomyColor.@default)
            {
                var bgGo = FastMenuWidgets.CreateRect("ItemColorBg", iconGo.transform,
                    Vector2.zero, Vector2.one, FastMenuWidgets.GetItemTileBackgroundColor(item));
                bgGo.GetComponent<Image>().raycastTarget = false;
            }

            var spriteGo = FastMenuWidgets.CreateRect("IconSprite", iconGo.transform,
                Vector2.zero, Vector2.one, Color.white);
            var img = spriteGo.GetComponent<Image>();
            bool isFoldedTile = FoldableContainersSupport.IsFolded(item);
            img.preserveAspect = !isFoldedTile;
            img.raycastTarget = false;
            if (isFoldedTile)
                img.color = new Color(0.82f, 0.88f, 0.92f, 0.95f);
            CustomDragState.BindItemIcon(img, item);
            FastMenuWidgets.AttachArmorClassBadge(iconGo.transform, item, _font, 12f);
            FastMenuWidgets.AttachShortNameBadge(iconGo.transform, item, _font);
            FastMenuWidgets.AttachFirBadge(iconGo.transform, item, _font);
            FastMenuWidgets.AttachQuickSlotBadge(iconGo.transform, _font, _invController, item);

            var hostOutl = host.GetComponent<Outline>() ?? host.parent?.GetComponent<Outline>();
            if (hostOutl != null)
            {
                bool sel = CustomDragState.IsSelected(item);
                hostOutl.effectColor = sel
                    ? new Color(0.28f, 0.85f, 1f, 1f)
                    : FastMenuWidgets.GetItemBorderColor(item);
                CustomDragState.ApplySelectionVisual(hostOutl.transform, sel);
                _equipOutlines.Add((item, hostOutl));
            }

            if (item is Weapon wepSlot)
            {
                FastMenuWidgets.AttachWeaponDurabilityAndAmmo(iconGo.transform, _font, _invController, wepSlot, 12f, false);
            }
            else if (item is Magazine magSlot)
            {
                var magTmp = FastMenuWidgets.CreateText(iconGo.transform, _font, FastMenuWidgets.FormatMagazineCountText(_invController, magSlot), 12f,
                    new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.30f),
                    TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                FastMenuWidgets.ApplyItemTextShadow(magTmp, _font);
            }
            else
            {
                var durText = FastMenuWidgets.FormatEquippedDurability(item);
                if (!string.IsNullOrEmpty(durText))
                {
                    var durTmp = FastMenuWidgets.CreateText(iconGo.transform, _font, durText, 12f,
                        new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.30f),
                        TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                    FastMenuWidgets.ApplyItemTextShadow(durTmp, _font);
                }
            }

            if (!readOnly)
            {
                var drag = iconGo.AddComponent<CustomDraggableItem>();
                drag.Item = item;
                drag.Rotation = ItemRotation.Horizontal;
                drag.IconImage = img;
                drag.CanvasRoot = _canvasRoot;
                drag.InvController = _invController;
                drag.Font = _font;
                drag.IsCharacterView = true;
            }
        }

        private void RenderSubGrid(EFT.InventoryLogic.Grid grid, Transform parent, Vector2 pos, float w, float h, bool readOnly = false, float cellPx = -1f)
        {
            float useCell = cellPx > 0f ? cellPx : SubCell;
            var gGo = FastMenuWidgets.CreatePanel($"Grid_{grid.ID}", parent, new Vector2(0f, 1f), new Vector2(0f, 1f),
                Color.white, FastMenuWidgets.SubGridBorder);
            var grt = gGo.GetComponent<RectTransform>();
            grt.pivot = new Vector2(0f, 1f);
            grt.anchoredPosition = pos;
            grt.sizeDelta = new Vector2(w, h);

            var img = gGo.GetComponent<Image>();
            img.sprite = CustomDragState.GetGridCellSprite();
            img.type = Image.Type.Tiled;
            img.pixelsPerUnitMultiplier = 64f / useCell;
            var gOutl = gGo.GetComponent<Outline>();
            if (gOutl != null) gOutl.enabled = false;
            FastMenuWidgets.AttachCrispRectBorder(gGo.transform, FastMenuWidgets.SubGridBorder, 1f);

            if (!readOnly)
            {
                var prevComp = gGo.AddComponent<SubGridHoverPreview>();
                prevComp.Grid = grid;
                prevComp.GridRt = grt;
                prevComp.InvController = _invController;
                prevComp.GetCellSize = () => useCell;

                var boxSel = gGo.AddComponent<CustomBoxSelectArea>();
                boxSel.GridRect = grt;
                boxSel.InvController = _invController;
            }

            var subTiles = new Dictionary<string, RectTransform>();

            void HandleSubDrop(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (CustomDragState.IsScavSelected) return;
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(grt, eventData.position, eventData.pressEventCamera, out var lp))
                    return;
                var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, SubCell, grid.GridWidth, grid.GridHeight, dragged, CustomDragState.DragRotation);
                if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1)
                {
                    CustomDragState.TryDropGroupOnGrid(_invController, CustomDragState.DraggedGroup.ToList(), grid, tx, ty, CustomDragState.DragRotation);
                    return;
                }
                var addr = grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                bool fromEquip = dragged.GetAllParentItems().Any(p => p == _invController.Inventory.Equipment);
                bool isSplit = CustomDragState.IsSplitDragFor(dragged);
                RectTransform? existingRt = null;
                bool sameGrid = !isSplit && subTiles.TryGetValue(dragged.Id, out existingRt) && existingRt != null;

                var subCtrl = (!CustomDragState.IsActuallyInRaid && CustomDragState.InvController != null)
                    ? CustomDragState.InvController
                    : _invController;
                if (fromEquip) CustomDragState.SuppressCharRefresh = true;
                bool ok = CustomDragState.TryMove(subCtrl, dragged, addr, simulate: false, skipRefresh: true);
                CustomDragState.SuppressCharRefresh = false;

                if (ok)
                {
                    if (isSplit)
                    {
                        if (subTiles.TryGetValue(dragged.Id, out var srcRt) && srcRt != null)
                        {
                            var cg = srcRt.GetComponent<CanvasGroup>();
                            if (cg != null) { cg.alpha = 1f; cg.blocksRaycasts = true; }
                        }
                        Refresh();
                        if (!fromEquip) CustomDragState.OnStashRefreshRequested?.Invoke();
                        CustomInspectWindow.RefreshAllOpen();
                    }
                    else if (sameGrid && existingRt != null)
                    {
                        var sz = dragged.CalculateCellSize();
                        int iw = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
                        int ih = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;
                        existingRt.sizeDelta = new Vector2(iw * SubCell - 2f, ih * SubCell - 2f);
                        existingRt.anchoredPosition = new Vector2(tx * SubCell + 1f, -ty * SubCell - 1f);
                        var ic = existingRt.Find("Icon")?.GetComponent<RectTransform>();
                        if (ic != null) FastMenuWidgets.ApplyIconRotation(ic, CustomDragState.DragRotation, iw, ih, SubCell);
                        var dc = existingRt.GetComponent<CustomDraggableItem>();
                        if (dc != null) dc.Rotation = CustomDragState.DragRotation;
                        var cg = existingRt.GetComponent<CanvasGroup>();
                        if (cg != null) { cg.alpha = 1f; cg.blocksRaycasts = true; }
                    }
                    else
                    {
                        Refresh();
                        if (!fromEquip) CustomDragState.OnStashRefreshRequested?.Invoke();
                        CustomInspectWindow.RefreshAllOpen();
                    }
                }
            }

            gGo.AddComponent<CustomDropZone>().OnDropAction = HandleSubDrop;

            foreach (var kv in grid.ItemCollection)
            {
                var item = kv.Key;
                var loc = kv.Value;
                var sz = item.CalculateCellSize();
                int iw = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
                int ih = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;

                var tile = FastMenuWidgets.CreatePanel($"SubItem_{item.Id}", gGo.transform,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    FastMenuWidgets.GetItemTileBackgroundColor(item), FastMenuWidgets.GetItemBorderColor(item));
                tile.AddComponent<CanvasGroup>();
                var trt = tile.GetComponent<RectTransform>();
                subTiles[item.Id] = trt;
                trt.pivot = new Vector2(0f, 1f);
                trt.sizeDelta = new Vector2(iw * useCell - 2f, ih * useCell - 2f);
                trt.anchoredPosition = new Vector2(loc.x * useCell + 1f, -loc.y * useCell - 1f);

                var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), Color.white);
                FastMenuWidgets.ApplyIconRotation(iconGo.GetComponent<RectTransform>(), loc.r, iw, ih, useCell);
                var iimg = iconGo.GetComponent<Image>();
                bool isFoldedSub = FoldableContainersSupport.IsFolded(item);
                iimg.preserveAspect = !isFoldedSub;
                iimg.raycastTarget = false;
                if (isFoldedSub)
                    iimg.color = new Color(0.82f, 0.88f, 0.92f, 0.95f);
                CustomDragState.BindItemIcon(iimg, item);
                FastMenuWidgets.AttachArmorClassBadge(tile.transform, item, _font, 12f);
                FastMenuWidgets.AttachShortNameBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachFirBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachQuickSlotBadge(tile.transform, _font, _invController, item);
                FastMenuWidgets.AttachHasItemsInsideBadge(tile.transform, item, _font);

                var badge = FastMenuWidgets.GetItemBottomRightBadge(_invController, item);
                if (badge.HasValue)
                {
                    var badgeTmp = FastMenuWidgets.CreateText(tile.transform, _font, badge.Value.Text, 12f,
                        new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.34f),
                        TextAlignmentOptions.BottomRight, badge.Value.Color);
                    FastMenuWidgets.ApplyItemTextShadow(badgeTmp, _font);
                }

                if (!readOnly)
                {
                    var drag = tile.AddComponent<CustomDraggableItem>();
                    drag.Item = item;
                    drag.Rotation = loc.r;
                    drag.IconImage = iimg;
                    drag.CanvasRoot = _canvasRoot;
                    drag.InvController = _invController;
                    drag.Font = _font;
                    drag.IsCharacterView = true;
                }

                var captured = item;
                tile.AddComponent<CustomDropZone>().OnDropAction = ped =>
                {
                    var dragged = CustomDragState.DraggedItem;
                    if (dragged == null) return;
                    if (CustomDragState.TryDropOnItem(_invController, dragged, captured))
                    { /* TryDropOnItem already triggers refresh */ }
                    else if (RectTransformUtility.ScreenPointToLocalPointInRectangle(grt, ped.position, ped.pressEventCamera, out var lp))
                    {
                        var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, SubCell, grid.GridWidth, grid.GridHeight, dragged, CustomDragState.DragRotation);
                        var addr = grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                        CustomDragState.TryMove(_invController, dragged, addr);
                    }
                };
            }
        }

        private static readonly EBodyPart[] HealParts =
        {
            EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach,
            EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg
        };

        private bool NeedsHealing(out long healCost)
        {
            healCost = 0;
            if (_healthController == null) return false;
            float missingHp = 0f;
            foreach (var p in HealParts)
            {
                var hp = _healthController.GetBodyPartHealth(p, false);
                if (hp.Maximum > hp.Current) missingHp += (hp.Maximum - hp.Current);
            }

            int debuffs = _healthController.Effects?.Count(e => e is EFT.HealthSystem.IQuickHealHealthEffect) ?? 0;

            var therapist = CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == "54cb57776803fa99248b456e");
            if (therapist != null && _profile != null)
            {
                try
                {
                    var observers = EFT.UI.HealthTreatmentServiceView.GetHealthObservers(_profile, _healthController, therapist.Info);
                    double sum = 0;
                    foreach (var obs in observers)
                    {
                        if (obs != null && obs.TreatmentCost > 0f)
                            sum += obs.TreatmentCost;
                    }
                    if (sum > 0)
                    {
                        healCost = (long)Math.Ceiling(sum);
                        return true;
                    }
                    if (missingHp <= 0.5f && debuffs == 0) return false;
                }
                catch { }
            }

            if (missingHp <= 0.5f && debuffs == 0) return false;

            healCost = Math.Max(500L, (long)Math.Round(missingHp * 18f + debuffs * 1500f));
            return true;
        }

        public static bool IsHealingInProgress { get; private set; }
        private bool _isHealing;

        public static async System.Threading.Tasks.Task WaitIfHealingAsync()
        {
            for (int i = 0; i < 30 && IsHealingInProgress; i++)
                await System.Threading.Tasks.Task.Delay(100);
        }

        private async void HealAllWithTherapistAsync()
        {
            if (_isHealing || IsHealingInProgress) return;
            _isHealing = true;
            IsHealingInProgress = true;
            try
            {
                if (_healthController == null || _invController?.Inventory?.Stash == null) return;
                try { _healthController.ApplyRegenerationImmediately(); } catch { }
                if (!NeedsHealing(out long cost)) return;

                var session = CustomDragState.EftSession;
                if (session != null)
                {
                    await CustomDragState.WaitPendingTransactionsAsync();
                    try { await session.FlushOperationQueue(); } catch { }
                }

                var stash = _invController.Inventory.Stash;
                var roubles = stash.GetAllItems()
                    .Where(it => it != null && !ReferenceEquals(it, stash) && it.Parent?.Container != null &&
                                 it.StringTemplateId == "5449016a4bdc2d6f028b456f" && it.StackObjectsCount > 0)
                    .OrderByDescending(it => it.StackObjectsCount)
                    .ToList();
                if (roubles.Sum(r => (long)r.StackObjectsCount) < cost)
                {
                    ShowLoadoutPopup(Loc.T("ТЕРАПЕВТ: ЛЕЧЕНИЕ", "THERAPIST: HEALING"), Loc.T($"Недостаточно рублей для лечения (нужно {cost:N0} ₽).", $"Not enough roubles for healing ({cost:N0} ₽ required)."), null);
                    return;
                }

                var therapist = session?.Traders?.FirstOrDefault(t => t != null && t.Id == "54cb57776803fa99248b456e");

                // Build handover list for Therapist RestoreHealth & deduct roubles
                var handover = new List<JsonType.ItemToHandover>();
                long rem = cost;
                foreach (var stack in roubles)
                {
                    if (rem <= 0) break;
                    int take = (int)Math.Min(rem, stack.StackObjectsCount);
                    if (take <= 0) continue;
                    rem -= take;
                    handover.Add(new JsonType.ItemToHandover(stack, take));

                    if (therapist != null && session != null)
                    {
                        // Local deduction only (server deducts via RestoreHealth)
                        if (take >= stack.StackObjectsCount)
                        {
                            var rOp = ItemManipulator.Remove(stack, _invController, false);
                            if (rOp.Succeeded) rOp.Value.Execute();
                        }
                        else
                        {
                            var sOp = ItemManipulator.SplitToNowhere(stack, take, _invController, _invController, false);
                            if (sOp.Succeeded) sOp.Value.Execute();
                        }
                    }
                    else
                    {
                        if (take >= stack.StackObjectsCount)
                        {
                            var rOp = ItemManipulator.Remove(stack, _invController, true);
                            if (rOp.Succeeded) await _invController.TryRunNetworkTransaction(rOp, null);
                        }
                        else
                        {
                            var sOp = ItemManipulator.SplitToNowhere(stack, take, _invController, _invController, true);
                            if (sOp.Succeeded) await _invController.TryRunNetworkTransaction(sOp, null);
                        }
                    }
                }

                // Build HealthTreatmentData with ALL RealBodyParts pre-populated (required by EFT observers & SPT HealthController!)
                if (therapist != null && session != null && _profile != null)
                {
                    var treatmentData = new EFT.HealthSystem.HealthTreatmentData();
                    foreach (var bp in EFT.HealthSystem.HealthHelper.RealBodyParts)
                    {
                        if (!treatmentData.BodyParts.ContainsKey(bp))
                            treatmentData.BodyParts.Add(bp, new EFT.HealthSystem.HealthTreatmentBodyPartData());
                    }

                    // Capture exact missing HP per part before local treatment mutates values
                    var missingByPart = new Dictionary<EBodyPart, float>();
                    foreach (var p in HealParts)
                    {
                        var hp = _healthController.GetBodyPartHealth(p, false);
                        float diff = hp.Maximum - hp.Current;
                        if (diff > 0.01f) missingByPart[p] = diff;
                    }

                    bool anyStored = false;
                    try
                    {
                        var observers = EFT.UI.HealthTreatmentServiceView.GetHealthObservers(_profile, _healthController, therapist.Info).ToList();
                        foreach (var obs in observers)
                        {
                            if (obs == null) continue;
                            try
                            {
                                obs.Store(treatmentData, out _);
                                anyStored = true;
                            }
                            catch { }
                            try { obs.ApplyTreatment(); } catch { }
                        }
                    }
                    catch (Exception exObs)
                    {
                        FastMenuPlugin.Log.LogWarning($"[FastMenu] HealthObservers warning: {exObs.Message}");
                    }

                    // Guarantee missing HP is recorded for every injured body part even if an observer skipped it
                    foreach (var kv in missingByPart)
                    {
                        if (treatmentData.BodyParts.TryGetValue(kv.Key, out var bpd) && bpd != null && bpd.Health < kv.Value)
                        {
                            bpd.Health = kv.Value;
                            anyStored = true;
                        }
                    }

                    if (anyStored || missingByPart.Count > 0 || treatmentData.Energy > 0.01f || treatmentData.Hydration > 0.01f)
                    {
                        try
                        {
                            session.RestoreHealth(treatmentData, handover, therapist.Id);
                        }
                        catch (Exception exRest)
                        {
                            FastMenuPlugin.Log.LogWarning($"[FastMenu] RestoreHealth warning: {exRest.Message}");
                        }
                    }
                }

                // Ensure all body parts & effects are cleared in OfflineHealthController
                foreach (var p in HealParts)
                {
                    var hp = _healthController.GetBodyPartHealth(p, false);
                    float diff = hp.Maximum - hp.Current;
                    if (diff > 0.01f)
                        _healthController.ChangeHealth(p, diff, default);
                }
                foreach (var eff in _healthController.GetAllEffects().ToList())
                {
                    if (eff is EFT.HealthSystem.IExistence) continue;
                    if (eff is EFT.HealthSystem.OfflineHealthController.Effect concreteEff)
                    {
                        try { _healthController.RemoveEffectFromBodyPart(concreteEff); } catch { }
                        try { _healthController.RemoveEffectFromList(concreteEff); } catch { }
                    }
                }
                if (_healthController.Effects != null)
                {
                    foreach (var eff in _healthController.Effects.ToList())
                    {
                        if (eff == null || eff is EFT.HealthSystem.IExistence) continue;
                        try { _healthController.RemoveEffectFromBodyPart(eff); } catch { }
                        try { _healthController.RemoveEffectFromList(eff); } catch { }
                    }
                }
                try { _healthController.PropagateAllEffects(); } catch { }
                if (session != null)
                {
                    try { await session.FlushOperationQueue(); } catch { }
                }

                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] HealAllWithTherapistAsync error: {ex}");
            }
            finally
            {
                _isHealing = false;
                IsHealingInProgress = false;
            }
        }

        private GameObject? _char3dPanel;
        private RectTransform? _gearPageRt;
        private GameObject? _toggle3dBtn;
        private Image? _toggle3dImg;
        private TextMeshProUGUI? _toggle3dTxt;
        private bool _showChar3D = true;
        private string _lastChar3DSignature = "";

        private void LoadChar3DPreference(string? profileId)
        {
            if (string.IsNullOrEmpty(profileId)) { _showChar3D = true; return; }
            _showChar3D = PlayerPrefs.GetInt($"MIT_ShowChar3D_{profileId}", 1) == 1;
        }

        private void SaveChar3DPreference(string? profileId)
        {
            if (string.IsNullOrEmpty(profileId)) return;
            PlayerPrefs.SetInt($"MIT_ShowChar3D_{profileId}", _showChar3D ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void EnsureToggle3DButton()
        {
            if (_warningsRow == null) return;
            if (_toggle3dBtn != null)
            {
                _toggle3dBtn.transform.SetAsFirstSibling();
                UpdateToggle3DButtonVisuals();
                return;
            }

            var btnGo = FastMenuWidgets.CreatePanel("Toggle3DBtn", _warningsRow, Vector2.zero, Vector2.one,
                new Color(0.55f, 0.44f, 0.08f, 0.98f), new Color(0.95f, 0.78f, 0.20f, 1f));
            var le = btnGo.AddComponent<LayoutElement>();
            le.preferredWidth = 28f;
            le.minWidth = 28f;
            le.flexibleWidth = 0f;

            _toggle3dImg = btnGo.GetComponent<Image>();
            _toggle3dTxt = FastMenuWidgets.CreateText(btnGo.transform, _font, "3D", 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, new Color(1f, 0.93f, 0.55f, 1f));
            _toggle3dTxt.fontStyle = FontStyles.Bold;

            var btn = btnGo.AddComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            btn.onClick.AddListener(() =>
            {
                _showChar3D = !_showChar3D;
                SaveChar3DPreference(_profile?.Id);
                ApplyChar3DVisibility(refreshModelIfShown: true);
            });

            var h = btnGo.AddComponent<HideoutReqHover>();
            h.CanvasRoot = _canvasRoot;
            h.Font = _font;
            h.Text = Loc.T("Показать / скрыть 3D-персонажа", "Show / hide 3D character");

            _toggle3dBtn = btnGo;
            _toggle3dBtn.transform.SetAsFirstSibling();
            UpdateToggle3DButtonVisuals();
        }

        private void UpdateToggle3DButtonVisuals()
        {
            if (_toggle3dImg != null)
            {
                _toggle3dImg.color = _showChar3D
                    ? new Color(0.58f, 0.46f, 0.08f, 0.98f)
                    : new Color(0.32f, 0.26f, 0.06f, 0.95f);
            }
            if (_toggle3dTxt != null)
            {
                _toggle3dTxt.color = _showChar3D
                    ? new Color(1f, 0.95f, 0.62f, 1f)
                    : new Color(0.88f, 0.75f, 0.35f, 1f);
            }
        }

        private void ApplyChar3DVisibility(bool refreshModelIfShown)
        {
            UpdateToggle3DButtonVisuals();
            if (_char3dPanel != null)
                _char3dPanel.SetActive(_showChar3D);

            if (_gearPageRt != null)
            {
                _gearPageRt.anchorMin = new Vector2(_showChar3D ? 0.260f : 0.005f, 0.062f);
                _gearPageRt.anchorMax = new Vector2(0.995f, 0.878f);
                _gearPageRt.offsetMin = Vector2.zero;
                _gearPageRt.offsetMax = Vector2.zero;
            }

            if (_showChar3D && refreshModelIfShown)
                RefreshCharacter3DModelIfNeeded(force: _char3dPanel == null || _char3dPanel.transform.childCount == 0);
        }

        private void RefreshCharacter3DModelIfNeeded(bool force = false)
        {
            if (!_showChar3D) return;
            if (_char3dPanel == null || _profile == null || _invController == null) return;
            bool isScav = CustomDragState.IsScavSelected && CustomDragState.EftSession?.ProfileOfPet != null;
            var activeProfile = isScav ? CustomDragState.EftSession!.ProfileOfPet! : _profile;
            var activeInvCtrl = isScav ? new InventoryController(activeProfile, true) : _invController;
            var sb = new System.Text.StringBuilder();
            sb.Append(activeProfile.Id).Append('|');
            if (activeProfile.Customization != null)
            {
                foreach (var ckv in activeProfile.Customization)
                    sb.Append(ckv.Key).Append('=').Append(ckv.Value).Append(';');
            }
            sb.Append('|');
            var eq = activeInvCtrl.Inventory?.Equipment ?? activeProfile.Inventory?.Equipment;
            if (eq != null)
            {
                void AppendVisualSlotsOnly(Item? it)
                {
                    if (it == null) return;
                    var fc = it.GetItemComponent<FoldableComponent>();
                    sb.Append(it.Id).Append(',').Append(it.StringTemplateId).Append(fc != null && fc.Folded ? ":F" : "").Append(';');
                    if (it is CompoundItem ci && ci.Slots != null)
                    {
                        bool isBp = it is Backpack;
                        foreach (var childSlot in ci.Slots)
                        {
                            if (childSlot?.ContainedItem == null) continue;
                            if (isBp && !(FastMenuWidgets.IsBackpackGunSlotModInstalled && FastMenuWidgets.IsBackpackWeaponSlot(childSlot)))
                                continue;
                            sb.Append(childSlot.ID).Append('=');
                            AppendVisualSlotsOnly(childSlot.ContainedItem);
                        }
                    }
                }
                foreach (var sl in eq.AllSlots)
                {
                    if (sl == null) continue;
                    if (sl.ID == "Pockets" || sl.ID == "SecuredContainer" || sl.ID == "Dogtag" || sl.ID == "Scabbard" ||
                        (sl.ID != null && sl.ID.StartsWith("SpecialSlot", StringComparison.OrdinalIgnoreCase))) continue;
                    sb.Append(sl.ID).Append(':');
                    if (sl.ContainedItem != null)
                        AppendVisualSlotsOnly(sl.ContainedItem);
                    sb.Append('|');
                }
            }
            string sig = sb.ToString();
            if (!force && sig == _lastChar3DSignature) return;
            _lastChar3DSignature = sig;

            DevMenuAutotest.LogFreezeTrace($"Char3D rebuild start: children={_char3dPanel.transform.childCount}");
            for (int i = _char3dPanel.transform.childCount - 1; i >= 0; i--)
            {
                var child = _char3dPanel.transform.GetChild(i).gameObject;
                child.GetComponent<CharPreview3DRotator>()?.DisposeImmediate();
                DestroyImmediate(child);
            }

            FastMenuWidgetsHelper.CreateCharacter3DPreview(_char3dPanel.transform, activeProfile, activeInvCtrl, _font);
            DevMenuAutotest.LogFreezeTrace("Char3D rebuild end");
        }

        private void UpdateStats()
        {
            RefreshCharacter3DModelIfNeeded();
            if (_statsText == null || _invController?.Inventory == null) return;
            float weight = _invController.Inventory.TotalWeight;
            float hpCur = 440f, hpMax = 440f, hydCur = 100f, hydMax = 100f, enCur = 110f, enMax = 110f;
            if (_healthController != null)
            {
                var common = _healthController.GetBodyPartHealth(EBodyPart.Common);
                hpCur = common.Current;
                hpMax = common.Maximum;
                hydCur = _healthController.Hydration.Current;
                hydMax = _healthController.Hydration.Maximum;
                enCur = _healthController.Energy.Current;
                enMax = _healthController.Energy.Maximum;

                foreach (var kv in _hpBars)
                {
                    if (kv.Value.Fill == null) continue;
                    if (kv.Value.Fill.transform.parent != null)
                        kv.Value.Fill.transform.parent.gameObject.SetActive(!CustomDragState.IsScavSelected);
                    var hp = _healthController.GetBodyPartHealth(kv.Key);
                    float ratio = hp.Maximum > 0f ? Mathf.Clamp01(hp.Current / hp.Maximum) : 1f;
                    var frt = kv.Value.Fill.GetComponent<RectTransform>();
                    frt.anchorMax = new Vector2(ratio, 1f);
                    kv.Value.Fill.color = ratio >= 0.75f ? new Color(0.26f, 0.62f, 0.24f, 0.80f)
                        : ratio >= 0.35f ? new Color(0.75f, 0.58f, 0.16f, 0.85f)
                        : new Color(0.78f, 0.18f, 0.18f, 0.85f);
                    string shortName = kv.Key switch
                    {
                        EBodyPart.Head => Loc.Eft("Head").ToUpperInvariant(),
                        EBodyPart.Chest => Loc.Eft("Thorax", "ГРУДЬ", "THORAX").ToUpperInvariant(),
                        EBodyPart.Stomach => Loc.Eft("Stomach").ToUpperInvariant(),
                        EBodyPart.LeftArm => Loc.T("Л.РУКА", "L.ARM"),
                        EBodyPart.RightArm => Loc.T("П.РУКА", "R.ARM"),
                        EBodyPart.LeftLeg => Loc.Eft("leftleg"),
                        EBodyPart.RightLeg => Loc.Eft("rightleg"),
                        _ => kv.Key.ToString()
                    };
                    kv.Value.Label.text = $"{shortName} {hp.Current:0}/{hp.Maximum:0}";
                    FastMenuWidgets.AttachBodyPartEffectBadges(kv.Value.Label.transform.parent, _font, _healthController, kv.Key);
                }
                FastMenuWidgets.BuildHealthEffectsStrip(_effectsStripHost, _font, _healthController);
            }
            _statsText.text = $"{Loc.Eft("Weight", "ВЕС", "WEIGHT").ToUpperInvariant()}: {weight:0.0} {Loc.T("кг", "kg")}    <color=#7CC850>{Loc.Eft("Health").ToUpperInvariant()}: {hpCur:0}/{hpMax:0}</color>    <color=#58A8D8>{Loc.Eft("Hydration", "ВОДА", "HYDRATION").ToUpperInvariant()}: {hydCur:0}/{hydMax:0}</color>    <color=#E0B848>{Loc.Eft("Energy", "ЭНЕРГИЯ", "ENERGY").ToUpperInvariant()}: {enCur:0}/{enMax:0}</color>";

            if (_healAllBtn != null)
            {
                long healCost = 0;
                bool hurt = !CustomDragState.IsScavSelected && NeedsHealing(out healCost);
                _healAllBtn.gameObject.SetActive(hurt);
                if (hurt && _healAllBtnTxt != null)
                    _healAllBtnTxt.text = $"{Loc.Eft("healall")} ({healCost:N0} ₽)";
                if (hurt && _healAllHover != null && _healthController != null)
                {
                    var sbHeal = new System.Text.StringBuilder($"<color=#7CC850>{Loc.T("ЛЕЧЕНИЕ У ТЕРАПЕВТА", "THERAPIST HEALING")} ({healCost:N0} ₽):</color>");
                    double nonHealthObsCost = 0;
                    double healthObsCost = 0;
                    var nonHealthLines = new List<string>();
                    var therapist = CustomDragState.EftSession?.Traders?.FirstOrDefault(t => t != null && t.Id == "54cb57776803fa99248b456e");
                    if (therapist != null && _profile != null)
                    {
                        try
                        {
                            var observers = EFT.UI.HealthTreatmentServiceView.GetHealthObservers(_profile, _healthController, therapist.Info);
                            foreach (var obs in observers)
                            {
                                if (obs != null && obs.TreatmentCost > 0f)
                                {
                                    if (obs.FactorType == EFT.HealthSystem.EHealthFactorType.Health)
                                    {
                                        healthObsCost += obs.TreatmentCost;
                                    }
                                    else
                                    {
                                        nonHealthObsCost += obs.TreatmentCost;
                                        string tName = !string.IsNullOrEmpty(obs.TreatmentName) ? obs.TreatmentName.Localized() : obs.FactorType.ToString();
                                        nonHealthLines.Add($"• {tName} — <color=#E0C060>{Math.Ceiling(obs.TreatmentCost):N0} ₽</color>");
                                    }
                                }
                            }
                        }
                        catch { }
                    }

                    var hurtList = new List<(string Name, float Cur, float Max, float Missing)>();
                    float totalMissingHp = 0f;
                    foreach (var p in HealParts)
                    {
                        var hp = _healthController.GetBodyPartHealth(p, false);
                        if (hp.Maximum > hp.Current + 0.5f)
                        {
                            float miss = hp.Maximum - hp.Current;
                            totalMissingHp += miss;
                            string pName = p switch
                            {
                                EBodyPart.Head => Loc.Eft("Head"),
                                EBodyPart.Chest => Loc.Eft("Thorax", "Грудь", "Thorax"),
                                EBodyPart.Stomach => Loc.Eft("Stomach"),
                                EBodyPart.LeftArm => Loc.T("Л.рука", "L.arm"),
                                EBodyPart.RightArm => Loc.T("П.рука", "R.arm"),
                                EBodyPart.LeftLeg => Loc.Eft("leftleg"),
                                EBodyPart.RightLeg => Loc.Eft("rightleg"),
                                _ => p.ToString()
                            };
                            hurtList.Add((pName, hp.Current, hp.Maximum, miss));
                        }
                    }

                    double totalHpBudget = healthObsCost > 0 ? healthObsCost : Math.Max(0.0, healCost - nonHealthObsCost);
                    for (int hi = 0; hi < hurtList.Count; hi++)
                    {
                        var h = hurtList[hi];
                        long partCost = totalMissingHp > 0f && totalHpBudget > 0
                            ? (long)Math.Round(totalHpBudget * (h.Missing / totalMissingHp))
                            : (long)Math.Round(h.Missing * 18f);
                        sbHeal.Append($"\n• {h.Name}: {h.Cur:0}/{h.Max:0} — <color=#E0C060>{partCost:N0} ₽</color>");
                    }
                    foreach (var nl in nonHealthLines)
                        sbHeal.Append($"\n{nl}");

                    var debuffNames = new HashSet<string>();
                    if (_healthController.Effects != null)
                    {
                        foreach (var ef in _healthController.Effects)
                        {
                            if (ef == null) continue;
                            string tn = ef.GetType().Name;
                            if (tn.IndexOf("HeavyBleeding", StringComparison.OrdinalIgnoreCase) >= 0) debuffNames.Add(Loc.Eft("HeavyBleeding"));
                            else if (tn.IndexOf("LightBleeding", StringComparison.OrdinalIgnoreCase) >= 0) debuffNames.Add(Loc.Eft("LightBleeding"));
                            else if (tn.IndexOf("Fracture", StringComparison.OrdinalIgnoreCase) >= 0) debuffNames.Add(Loc.Eft("BrokenBone"));
                            else if (tn.IndexOf("Pain", StringComparison.OrdinalIgnoreCase) >= 0) debuffNames.Add(Loc.Eft("Pain"));
                            else if (tn.IndexOf("Contusion", StringComparison.OrdinalIgnoreCase) >= 0) debuffNames.Add(Loc.Eft("Contusion"));
                            else if (tn.IndexOf("Intoxication", StringComparison.OrdinalIgnoreCase) >= 0 || tn.IndexOf("Toxin", StringComparison.OrdinalIgnoreCase) >= 0) debuffNames.Add(Loc.Eft("DamageType_Poison"));
                            else if (tn.IndexOf("Destroyed", StringComparison.OrdinalIgnoreCase) >= 0) debuffNames.Add(Loc.T("Выбита конечность", "Destroyed limb"));
                        }
                    }
                    if (debuffNames.Count > 0)
                        sbHeal.Append($"\n• {Loc.T("Дебаффы", "Debuffs")}: <color=#E05050>" + string.Join(", ", debuffNames) + "</color>");
                    _healAllHover.Text = sbHeal.ToString();
                }
            }
        }
    }

}