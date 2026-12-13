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
    internal class CustomBuildsView : MonoBehaviour
    {
        private WeaponBuildsStorage? _storage;
        private TMP_FontAsset? _font;
        private RectTransform _leftListContent = null!;
        private TMP_InputField _weaponSearchInput = null!;
        private TMP_InputField _buildNameInput = null!;
        private TextMeshProUGUI _weaponHeader = null!;
        private TextMeshProUGUI _weaponPriceText = null!;
        private RectTransform _slotsContent = null!;
        private RectTransform _modsContent = null!;

        private bool _showWeaponsCatalog;
        private string _searchQuery = "";
        private Button _tabBuildsBtn = null!;
        private Button _tabWeaponsBtn = null!;
        private Button _buyBuildBtn = null!;
        private Weapon? _editingWeapon;
        private RawImage? _previewRawImg;
        private RenderTexture? _previewRt;
        private EFT.UI.WeaponModding.WeaponPreview? _weaponPreview;
        private bool _previewCameraInitialized;
        private GameObject? _keyLightGo;
        private GameObject? _fillLightGo;
        private GameObject? _fullscreen3DPanel;
        private TextMeshProUGUI? _statsOverlayText;

        // Guided 3D build mode
        private GameObject _leftPanel = null!;
        private GameObject _legacyTopRight = null!;
        private GameObject _legacyBotRight = null!;
        private GameObject _guidedRoot = null!;
        private RectTransform _guidedModsContent = null!;
        private ScrollRect? _guidedModsScroll;
        private TextMeshProUGUI _guidedSlotTitle = null!;
        private Button _guidedBackBtn = null!;
        private Button _guidedFwdBtn = null!;
        private Button _toggleUnavailBtn = null!;
        private TextMeshProUGUI? _toggleUnavailTxt;
        private bool _showUnavailableMods;
        private readonly List<(Slot Slot, string Path)> _guidedSlots = new();
        private int _guidedIndex;
        private Slot? _activeGuidedSlot;
        private string? _activeGuidedSlotPath;
        private HideoutReqHover? _buyBuildHover;
        private GameObject? _historyBar;
        private readonly List<(Weapon Weapon, string Title)> _buildHistory = new();
        private int _activeHistoryIndex = -1;
        private bool _isSwitchingHistory;
        private readonly Dictionary<string, long> _ragfairPriceCache = new();
        private readonly HashSet<string> _ragfairQueriedTpls = new();
        private RectTransform? _listToggleBtnRt;
        private bool _showSlotLines;
        private Button? _modeToggleBtn;
        private TextMeshProUGUI? _modeToggleTxt;
        private bool _autoStepEnabled = true;
        private Button? _autoStepBtn;
        private TextMeshProUGUI? _autoStepTxt;
        private RectTransform? _previewHostRt;
        private RectTransform? _previewRawRt;
        private RectTransform? _classicOverlayRt;
        private string _lastPreviewedWeaponSig = "";
        private readonly List<(string SlotPath, RectTransform DotRt, RectTransform LineRt, RectTransform BoxRt, bool IsTop)> _classicLines = new();
        private GameObject? _hoverSlotRoot;
        private RectTransform? _hoverSquareRt;
        private RectTransform? _hoverLineRt;
        private RectTransform? _hoverCalloutRt;
        private TextMeshProUGUI? _hoverCalloutTitle;
        private TextMeshProUGUI? _hoverCalloutMod;
        private int _hoveredGuidedSlotIdx = -1;
        private readonly List<(RectTransform Rt, Image Img)> _hoverProximityDots = new();
        private readonly List<(RectTransform Rt, Image Img, WeaponModOffsetDotHandler Handler)> _customizerBlueDots = new();
        private bool _isUserRotatingPreview;

        private static string GetSlotLinesPrefKey()
        {
            string pid = CustomDragState.EftSession?.Profile?.Id ?? "default";
            return $"MIT_BuildsShowSlotLines_{pid}";
        }

        private static string GetAutoStepPrefKey()
        {
            string pid = CustomDragState.EftSession?.Profile?.Id ?? "default";
            return $"MIT_BuildsAutoStep_{pid}";
        }

        private void Update()
        {
            UpdateSmoothCameraFit();
            if (_showSlotLines)
                UpdateClassicLinePositions();
            UpdateHoverSlotMarker();
            if (_leftPanel != null && _leftPanel.activeSelf && Input.GetMouseButtonDown(0))
            {
                var lrt = _leftPanel.GetComponent<RectTransform>();
                bool inPanel = lrt != null && RectTransformUtility.RectangleContainsScreenPoint(lrt, Input.mousePosition, null);
                bool inBtn = _listToggleBtnRt != null && RectTransformUtility.RectangleContainsScreenPoint(_listToggleBtnRt, Input.mousePosition, null);
                if (!inPanel && !inBtn)
                    _leftPanel.SetActive(false);
            }
        }

        public void Rebind(WeaponBuildsStorage? storage)
        {
            if (storage != null) _storage = storage;
            Refresh();
        }

        public static CustomBuildsView? ActiveInstance { get; private set; }

        public void Init(WeaponBuildsStorage? storage, TMP_FontAsset? font)
        {
            ActiveInstance = this;
            _storage = storage;
            _font = font;
            CustomDragState.OnFullscreen3DClosed = () =>
            {
                if (this != null && gameObject.activeInHierarchy && _editingWeapon != null)
                {
                    EnsureWeaponPreview();
                    _weaponPreview?.SetupItemPreview(_editingWeapon, null, null, null, true, null, true);
                }
            };
            BuildUI();
            Refresh();
            LoadLastWeaponBuild();
        }

        private Coroutine? _delayedWorkbenchCoroutine;
        private Weapon? _pendingExternalWeapon;
        private string? _pendingExternalTitle;
        private bool _hasPendingExternal;

        public void PrepareExternalOpen(Weapon weapon, string? title)
        {
            if (weapon == null) return;
            _pendingExternalWeapon = weapon;
            _pendingExternalTitle = title;
            _hasPendingExternal = true;
            _showWeaponsCatalog = false;
            _previewCameraInitialized = false;
        }

        private void OnEnable()
        {
            if (_delayedWorkbenchCoroutine != null)
            {
                StopCoroutine(_delayedWorkbenchCoroutine);
                _delayedWorkbenchCoroutine = null;
            }
            if (_hasPendingExternal && _pendingExternalWeapon != null)
            {
                var pendingWep = _pendingExternalWeapon;
                var pendingTitle = _pendingExternalTitle;
                _hasPendingExternal = false;
                _pendingExternalWeapon = null;
                _pendingExternalTitle = null;
                _showWeaponsCatalog = false;
                _previewCameraInitialized = false;
                LoadWeaponToWorkbench(pendingWep, pendingTitle);
                return;
            }
            _showSlotLines = PlayerPrefs.GetInt(GetSlotLinesPrefKey(), 0) == 1;
            _autoStepEnabled = PlayerPrefs.GetInt(GetAutoStepPrefKey(), 1) == 1;
            ApplyBuildModeLayout();
            EnsureTraderAssortmentsLoadedAsync();
            if (_editingWeapon != null)
            {
                RefreshWorkbench();
            }
        }

        public void OpenBuildFromOutside(Weapon weapon, string? title)
        {
            if (weapon == null) return;
            if (_delayedWorkbenchCoroutine != null)
            {
                StopCoroutine(_delayedWorkbenchCoroutine);
                _delayedWorkbenchCoroutine = null;
            }
            _hasPendingExternal = false;
            _pendingExternalWeapon = null;
            _pendingExternalTitle = null;
            _showWeaponsCatalog = false;
            _previewCameraInitialized = false;
            LoadWeaponToWorkbench(weapon, title);
        }

        private void ScheduleDelayedWorkbenchInit(float delaySeconds)
        {
            if (_delayedWorkbenchCoroutine != null)
            {
                StopCoroutine(_delayedWorkbenchCoroutine);
                _delayedWorkbenchCoroutine = null;
            }
            _delayedWorkbenchCoroutine = StartCoroutine(DeferredRefreshWorkbench(delaySeconds));
        }

        private System.Collections.IEnumerator DeferredRefreshWorkbench(float delaySeconds)
        {
            yield return new WaitForSecondsRealtime(delaySeconds);
            _delayedWorkbenchCoroutine = null;
            if (this != null && gameObject.activeInHierarchy && _editingWeapon != null)
                RefreshWorkbench();
        }

        private void BuildUI()
        {
            // Left panel (toggleable overlay via "СПИСОК СБОРОК"): Save Input + Tabs (МОИ СБОРКИ / ВСЕ ОРУЖИЯ) + List
            _leftPanel = FastMenuWidgets.CreatePanel("BuildsLeftPanel", transform,
                new Vector2(0.01f, 0.26f), new Vector2(0.34f, 0.90f),
                new Color(0.04f, 0.045f, 0.055f, 0.98f), FastMenuWidgets.BorderOlive);
            var leftPanel = _leftPanel;

            // Search input above Build Name
            var searchBox = FastMenuWidgets.CreatePanel("WeaponSearchBox", leftPanel.transform,
                new Vector2(0.03f, 0.945f), new Vector2(0.97f, 0.988f),
                new Color(0.07f, 0.075f, 0.085f, 1f), FastMenuWidgets.BorderOlive);
            _weaponSearchInput = searchBox.AddComponent<TMP_InputField>();
            var sArea = FastMenuWidgets.CreateRect("TextArea", searchBox.transform, Vector2.zero, Vector2.one, Color.clear);
            sArea.AddComponent<RectMask2D>();
            var srt = sArea.GetComponent<RectTransform>();
            srt.offsetMin = new Vector2(6f, 2f);
            srt.offsetMax = new Vector2(-6f, -2f);
            _weaponSearchInput.textViewport = srt;
            _weaponSearchInput.placeholder = FastMenuWidgets.CreateText(sArea.transform, _font, Loc.T("Поиск оружия...", "Search weapon..."), 13.5f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _weaponSearchInput.textComponent = FastMenuWidgets.CreateText(sArea.transform, _font, "", 13.5f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            _weaponSearchInput.onValueChanged.AddListener(val => { _searchQuery = val ?? ""; RefreshLeftList(); });

            // Name input + Save button (compact)
            var nameBox = FastMenuWidgets.CreatePanel("BuildNameBox", leftPanel.transform,
                new Vector2(0.03f, 0.895f), new Vector2(0.97f, 0.938f),
                new Color(0.07f, 0.075f, 0.085f, 1f), FastMenuWidgets.BorderOlive);
            _buildNameInput = nameBox.AddComponent<TMP_InputField>();
            var nArea = FastMenuWidgets.CreateRect("TextArea", nameBox.transform, Vector2.zero, Vector2.one, Color.clear);
            nArea.AddComponent<RectMask2D>();
            var nrt = nArea.GetComponent<RectTransform>();
            nrt.offsetMin = new Vector2(6f, 2f);
            nrt.offsetMax = new Vector2(-6f, -2f);
            _buildNameInput.textViewport = nrt;
            _buildNameInput.placeholder = FastMenuWidgets.CreateText(nArea.transform, _font, Loc.T("Имя сборки...", "Preset name..."), 13.5f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _buildNameInput.textComponent = FastMenuWidgets.CreateText(nArea.transform, _font, "", 13.5f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            var saveBtn = FastMenuWidgets.CreateButton(leftPanel.transform, _font, Loc.Eft("ArenaPresetCustomizationScreen/Save"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, SaveCurrentBuild);
            var sbrt = saveBtn.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(0.03f, 0.848f);
            sbrt.anchorMax = new Vector2(0.97f, 0.888f);
            sbrt.offsetMin = Vector2.zero;
            sbrt.offsetMax = Vector2.zero;

            // Mode switch: МОИ СБОРКИ / ВСЕ ОРУЖИЯ
            _tabBuildsBtn = FastMenuWidgets.CreateButton(leftPanel.transform, _font, Loc.T("МОИ СБОРКИ", "MY PRESETS"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => { _showWeaponsCatalog = false; RefreshLeftList(); });
            var tbrt1 = _tabBuildsBtn.GetComponent<RectTransform>();
            tbrt1.anchorMin = new Vector2(0.03f, 0.802f);
            tbrt1.anchorMax = new Vector2(0.49f, 0.840f);
            tbrt1.offsetMin = Vector2.zero;
            tbrt1.offsetMax = Vector2.zero;

            _tabWeaponsBtn = FastMenuWidgets.CreateButton(leftPanel.transform, _font, Loc.Eft("All weapons"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => { _showWeaponsCatalog = true; RefreshLeftList(); });
            var tbrt2 = _tabWeaponsBtn.GetComponent<RectTransform>();
            tbrt2.anchorMin = new Vector2(0.51f, 0.802f);
            tbrt2.anchorMax = new Vector2(0.97f, 0.840f);
            tbrt2.offsetMin = Vector2.zero;
            tbrt2.offsetMax = Vector2.zero;

            var listHost = FastMenuWidgets.CreateRect("LeftScrollHost", leftPanel.transform,
                new Vector2(0.02f, 0.01f), new Vector2(0.98f, 0.794f), Color.clear);
            var (_, content) = FastMenuWidgets.CreateVerticalScroll(listHost.transform, "BuildsScroll");
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            _leftListContent = content;
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Legacy 3-panel workbench (kept hidden for now)
            _legacyTopRight = FastMenuWidgets.CreatePanel("BuildWeaponWorkbench", transform,
                new Vector2(0.35f, 0.48f), new Vector2(0.99f, 0.99f),
                new Color(0.03f, 0.035f, 0.04f, 1f), FastMenuWidgets.BorderOlive);
            var topRight = _legacyTopRight;
            topRight.SetActive(false);

            // Guided 3D fullscreen build UI
            _guidedRoot = FastMenuWidgets.CreatePanel("GuidedBuild3DRoot", transform,
                Vector2.zero, Vector2.one, new Color(0.025f, 0.028f, 0.035f, 1f), FastMenuWidgets.BorderOlive);

            _showSlotLines = PlayerPrefs.GetInt(GetSlotLinesPrefKey(), 0) == 1;
            _autoStepEnabled = PlayerPrefs.GetInt(GetAutoStepPrefKey(), 1) == 1;

            var previewHost = FastMenuWidgets.CreateRect("Preview3DHost", _guidedRoot.transform,
                new Vector2(0.01f, 0.245f), new Vector2(0.99f, 0.915f), Color.clear);
            previewHost.GetComponent<Image>().raycastTarget = true;
            _previewHostRt = previewHost.GetComponent<RectTransform>();
            var hostRot = previewHost.AddComponent<Preview3DRotator>();
            hostRot.GetPreview = () => _weaponPreview;
            previewHost.AddComponent<CustomDropZone>().OnDropAction = _ =>
            {
                if (CustomDragState.DraggedItem != null)
                    TryInstallDraggedStashItemIntoBuild(CustomDragState.DraggedItem);
            };

            var rawGo = new GameObject("Preview3DRaw", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(previewHost.transform, false);
            var rrt = rawGo.GetComponent<RectTransform>();
            _previewRawRt = rrt;
            rrt.anchorMin = Vector2.zero;
            rrt.anchorMax = Vector2.one;
            rrt.offsetMin = Vector2.zero;
            rrt.offsetMax = Vector2.zero;
            _previewRawImg = rawGo.GetComponent<RawImage>();
            _previewRawImg.color = Color.white;
            var pRot = rawGo.AddComponent<Preview3DRotator>();
            pRot.GetPreview = () => _weaponPreview;
            rawGo.AddComponent<CustomDropZone>().OnDropAction = _ =>
            {
                if (CustomDragState.DraggedItem != null)
                    TryInstallDraggedStashItemIntoBuild(CustomDragState.DraggedItem);
            };
            CustomDragState.OnBuildWeaponDroppedAtCell = BuyBuildWeaponToStash;

            // Hover square + up-left callout for Guided mode
            _hoverSlotRoot = FastMenuWidgets.CreateRect("HoverSlotMarker", rawGo.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Color.clear);
            _hoverSlotRoot.GetComponent<Image>().raycastTarget = false;
            _hoverSlotRoot.SetActive(false);

            var sqGo = FastMenuWidgets.CreatePanel("HoverSquare", _hoverSlotRoot.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.95f, 0.80f, 0.25f, 0.18f), FastMenuWidgets.TextGold);
            sqGo.GetComponent<Image>().raycastTarget = false;
            _hoverSquareRt = sqGo.GetComponent<RectTransform>();
            _hoverSquareRt.sizeDelta = new Vector2(18f, 18f);

            var lnGo = FastMenuWidgets.CreateRect("HoverLine", _hoverSlotRoot.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), FastMenuWidgets.TextGold);
            lnGo.GetComponent<Image>().raycastTarget = false;
            _hoverLineRt = lnGo.GetComponent<RectTransform>();

            var coGo = FastMenuWidgets.CreatePanel("HoverCallout", _hoverSlotRoot.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.065f, 0.96f), FastMenuWidgets.TextGold);
            coGo.GetComponent<Image>().raycastTarget = false;
            _hoverCalloutRt = coGo.GetComponent<RectTransform>();
            _hoverCalloutRt.pivot = new Vector2(1f, 0f);
            _hoverCalloutRt.sizeDelta = new Vector2(170f, 38f);

            _hoverCalloutTitle = FastMenuWidgets.CreateText(coGo.transform, _font, "", 12f,
                new Vector2(0.05f, 0.50f), new Vector2(0.95f, 0.96f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            _hoverCalloutTitle.raycastTarget = false;
            _hoverCalloutTitle.enableWordWrapping = false;
            _hoverCalloutTitle.overflowMode = TextOverflowModes.Ellipsis;

            _hoverCalloutMod = FastMenuWidgets.CreateText(coGo.transform, _font, "", 12f,
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.52f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            _hoverCalloutMod.raycastTarget = false;
            _hoverCalloutMod.enableWordWrapping = false;
            _hoverCalloutMod.overflowMode = TextOverflowModes.Ellipsis;

            var classicOverlayGo = FastMenuWidgets.CreateRect("GuidedSlotsOverlay", previewHost.transform,
                Vector2.zero, Vector2.one, Color.clear);
            classicOverlayGo.GetComponent<Image>().raycastTarget = false;
            _classicOverlayRt = classicOverlayGo.GetComponent<RectTransform>();

            var guidedTopBar = FastMenuWidgets.CreatePanel("GuidedTopBar", _guidedRoot.transform,
                new Vector2(0.01f, 0.915f), new Vector2(0.99f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            var listToggleBtn = FastMenuWidgets.CreateButton(guidedTopBar.transform, _font, Loc.T("СПИСОК СБОРОК", "PRESET LIST"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    if (_leftPanel != null)
                    {
                        _leftPanel.SetActive(!_leftPanel.activeSelf);
                        if (_leftPanel.activeSelf) _leftPanel.transform.SetAsLastSibling();
                    }
                });
            var ltrt = listToggleBtn.GetComponent<RectTransform>();
            _listToggleBtnRt = ltrt;
            ltrt.anchorMin = new Vector2(0.008f, 0.23f);
            ltrt.anchorMax = new Vector2(0.092f, 0.77f);
            ltrt.offsetMin = Vector2.zero;
            ltrt.offsetMax = Vector2.zero;

            _modeToggleBtn = FastMenuWidgets.CreateButton(guidedTopBar.transform, _font, "", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    _showSlotLines = !_showSlotLines;
                    PlayerPrefs.SetInt(GetSlotLinesPrefKey(), _showSlotLines ? 1 : 0);
                    PlayerPrefs.Save();
                    ApplyBuildModeLayout();
                    if (_showSlotLines) RenderGuidedSlotLinesOverlay();
                });
            var mtrt = _modeToggleBtn.GetComponent<RectTransform>();
            mtrt.anchorMin = new Vector2(0.097f, 0.23f);
            mtrt.anchorMax = new Vector2(0.175f, 0.77f);
            mtrt.offsetMin = Vector2.zero;
            mtrt.offsetMax = Vector2.zero;
            _modeToggleTxt = _modeToggleBtn.GetComponentInChildren<TextMeshProUGUI>();

            _autoStepBtn = FastMenuWidgets.CreateButton(guidedTopBar.transform, _font, "", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    _autoStepEnabled = !_autoStepEnabled;
                    PlayerPrefs.SetInt(GetAutoStepPrefKey(), _autoStepEnabled ? 1 : 0);
                    PlayerPrefs.Save();
                    ApplyBuildModeLayout();
                });
            var asrt = _autoStepBtn.GetComponent<RectTransform>();
            asrt.anchorMin = new Vector2(0.180f, 0.23f);
            asrt.anchorMax = new Vector2(0.252f, 0.77f);
            asrt.offsetMin = Vector2.zero;
            asrt.offsetMax = Vector2.zero;
            _autoStepTxt = _autoStepBtn.GetComponentInChildren<TextMeshProUGUI>();

            _weaponHeader = FastMenuWidgets.CreateText(guidedTopBar.transform, _font, Loc.T("Выберите оружие в «Список сборок»", "Select weapon in \"Preset List\""), 13f,
                new Vector2(0.260f, 0.05f), new Vector2(0.524f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var saveOffsetsBtn = FastMenuWidgets.CreateButton(guidedTopBar.transform, _font, Loc.T("СОХР. ПОЗИЦИИ", "SAVE PART POS"), 12f,
                FastMenuWidgets.BtnNormal, new Color(0.40f, 0.82f, 1f, 1f), () =>
                {
                    AttachmentOffsetStore.Save();
                    if (_editingWeapon != null)
                        CustomDragState.InvalidateItemIcon(_editingWeapon);
                    CustomDragState.OnRefreshRequested?.Invoke();
                    if (_weaponHeader != null)
                        _weaponHeader.text = $"<color=#5CB8FF>{Loc.T("Координаты деталей сохранены", "Part positions saved")}</color>";
                });
            var sort = saveOffsetsBtn.GetComponent<RectTransform>();
            sort.anchorMin = new Vector2(0.530f, 0.23f);
            sort.anchorMax = new Vector2(0.610f, 0.77f);
            sort.offsetMin = Vector2.zero;
            sort.offsetMax = Vector2.zero;
            saveOffsetsBtn.gameObject.SetActive(FastMenuPlugin.EnableWeaponCustomizer != null && FastMenuPlugin.EnableWeaponCustomizer.Value);

            var resetOffsetsBtn = FastMenuWidgets.CreateButton(guidedTopBar.transform, _font, Loc.T("СБРОС СДВИГА", "RESET POS"), 12f,
                FastMenuWidgets.BtnNormal, new Color(0.40f, 0.82f, 1f, 1f), () =>
                {
                    if (_editingWeapon == null) return;
                    AttachmentOffsetStore.ClearWeaponOffsets(_editingWeapon.StringTemplateId);
                    var po = _weaponPreview != null
                        ? HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_positionedObject")?.GetValue(_weaponPreview) as Transform
                        : null;
                    if (po != null) AttachmentOffsetStore.ApplyOffsets(po.gameObject, _editingWeapon);
                    CustomDragState.InvalidateItemIcon(_editingWeapon);
                    CustomDragState.OnRefreshRequested?.Invoke();
                    if (_weaponHeader != null)
                        _weaponHeader.text = $"<color=#5CB8FF>{Loc.T("Смещения обвесов сброшены", "Attachment offsets reset")}</color>";
                });
            var rort = resetOffsetsBtn.GetComponent<RectTransform>();
            rort.anchorMin = new Vector2(0.616f, 0.23f);
            rort.anchorMax = new Vector2(0.694f, 0.77f);
            rort.offsetMin = Vector2.zero;
            rort.offsetMax = Vector2.zero;
            resetOffsetsBtn.gameObject.SetActive(FastMenuPlugin.EnableWeaponCustomizer != null && FastMenuPlugin.EnableWeaponCustomizer.Value);

            _weaponPriceText = FastMenuWidgets.CreateText(guidedTopBar.transform, _font, "", 12.5f,
                new Vector2(0.698f, 0.05f), new Vector2(0.844f, 0.95f),
                TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
            _weaponPriceText.raycastTarget = false;

            _buyBuildBtn = FastMenuWidgets.CreateButton(guidedTopBar.transform, _font, Loc.T("КУПИТЬ ПРЕДМЕТ", "ASSEMBLE / BUY"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    if (_editingWeapon == null) return;
                    if (!ValidateWeaponBuildPurchase(_editingWeapon, out _, out _, out _, out string blockReason))
                    {
                        _weaponHeader.text = $"<color=#E05050>⚠ {blockReason}</color>";
                        return;
                    }
                    BuyBuildWeaponToStash(_editingWeapon, -1, -1, ItemRotation.Horizontal);
                });
            _buyBuildHover = _buyBuildBtn.gameObject.AddComponent<HideoutReqHover>();
            _buyBuildHover.CanvasRoot = transform.root;
            _buyBuildHover.Font = _font;
            _buyBuildHover.Text = "";
            var bbrt = _buyBuildBtn.GetComponent<RectTransform>();
            bbrt.anchorMin = new Vector2(0.850f, 0.23f);
            bbrt.anchorMax = new Vector2(0.990f, 0.77f);
            bbrt.offsetMin = Vector2.zero;
            bbrt.offsetMax = Vector2.zero;

            _historyBar = FastMenuWidgets.CreateRect("BuildHistoryBar", _guidedRoot.transform,
                new Vector2(0.35f, 0.882f), new Vector2(0.99f, 0.910f), Color.clear);
            _historyBar.SetActive(false);

            _statsOverlayText = FastMenuWidgets.CreateText(_guidedRoot.transform, _font, "", 12f,
                new Vector2(0.015f, 0.56f), new Vector2(0.20f, 0.90f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            _statsOverlayText.raycastTarget = false;

            LoadBuildMarkerPrefs();
            var markerPanel = FastMenuWidgets.CreatePanel("BuildMarkerControls", _guidedRoot.transform,
                new Vector2(0.01f, 0.252f), new Vector2(0.01f, 0.252f),
                new Color(0.04f, 0.045f, 0.055f, 0.88f), FastMenuWidgets.BorderOlive);
            var mprt = markerPanel.GetComponent<RectTransform>();
            mprt.pivot = new Vector2(0f, 0f);
            mprt.anchoredPosition = new Vector2(0f, 28f);
            mprt.sizeDelta = new Vector2(38f, 82f);

            Image? slotSwImg = null;
            var slotSwBtn = FastMenuWidgets.CreateButton(markerPanel.transform, _font, "", 12f,
                _slotMarkerColor, Color.clear, () =>
                {
                    ItemTagSupport.OpenSingleColorPickerWindow(
                        transform.root, _font,
                        Loc.T("ЦВЕТ СЛОТА", "SLOT COLOR"),
                        _slotMarkerColor, DefaultSlotMarkerColor,
                        col =>
                        {
                            _slotMarkerColor = col;
                            if (slotSwImg != null) slotSwImg.color = col;
                            SaveBuildMarkerPrefs();
                        });
                });
            slotSwImg = slotSwBtn.GetComponent<Image>();
            var ssrt = slotSwBtn.GetComponent<RectTransform>();
            ssrt.anchorMin = new Vector2(0.5f, 1f);
            ssrt.anchorMax = new Vector2(0.5f, 1f);
            ssrt.pivot = new Vector2(0.5f, 1f);
            ssrt.anchoredPosition = new Vector2(0f, -4f);
            ssrt.sizeDelta = new Vector2(22f, 22f);

            Image? dragSwImg = null;
            var dragSwBtn = FastMenuWidgets.CreateButton(markerPanel.transform, _font, "", 12f,
                _dragMarkerColor, Color.clear, () =>
                {
                    ItemTagSupport.OpenSingleColorPickerWindow(
                        transform.root, _font,
                        Loc.T("ЦВЕТ ПЕРЕНОСА", "DRAG COLOR"),
                        _dragMarkerColor, DefaultDragMarkerColor,
                        col =>
                        {
                            _dragMarkerColor = col;
                            if (dragSwImg != null) dragSwImg.color = col;
                            SaveBuildMarkerPrefs();
                        });
                });
            dragSwImg = dragSwBtn.GetComponent<Image>();
            var dsrt = dragSwBtn.GetComponent<RectTransform>();
            dsrt.anchorMin = new Vector2(0.5f, 1f);
            dsrt.anchorMax = new Vector2(0.5f, 1f);
            dsrt.pivot = new Vector2(0.5f, 1f);
            dsrt.anchoredPosition = new Vector2(0f, -30f);
            dsrt.sizeDelta = new Vector2(22f, 22f);

            var sizeInput = FastMenuWidgets.CreateInputField(markerPanel.transform, _font, "15", 11f,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            var s1rt = sizeInput.GetComponent<RectTransform>();
            s1rt.pivot = new Vector2(0.5f, 1f);
            s1rt.anchoredPosition = new Vector2(0f, -56f);
            s1rt.sizeDelta = new Vector2(30f, 22f);
            sizeInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            sizeInput.characterLimit = 2;
            sizeInput.text = Mathf.RoundToInt(_markerBaseSize).ToString();
            if (sizeInput.textComponent != null) sizeInput.textComponent.alignment = TextAlignmentOptions.Center;
            sizeInput.onValueChanged.AddListener(val =>
            {
                if (int.TryParse(val, out int parsed))
                {
                    if (parsed > 50)
                    {
                        parsed = 50;
                        sizeInput.SetTextWithoutNotify("50");
                    }
                    _markerBaseSize = Mathf.Clamp(parsed, 5, 50);
                    SaveBuildMarkerPrefs();
                }
            });
            sizeInput.onEndEdit.AddListener(val =>
            {
                if (!int.TryParse(val, out int parsed)) parsed = 15;
                _markerBaseSize = Mathf.Clamp(parsed, 5, 50);
                sizeInput.SetTextWithoutNotify(Mathf.RoundToInt(_markerBaseSize).ToString());
                SaveBuildMarkerPrefs();
            });

            _guidedBackBtn = FastMenuWidgets.CreateButton(_guidedRoot.transform, _font, Loc.T("◄ НАЗАД", "◄ BACK"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, StepBackGuided);
            var gbrt = _guidedBackBtn.GetComponent<RectTransform>();
            var gbTxt = _guidedBackBtn.GetComponentInChildren<TextMeshProUGUI>();
            float gbW = gbTxt != null ? Mathf.Ceil(gbTxt.preferredWidth) + 16f : 84f;
            gbrt.anchorMin = new Vector2(0.01f, 0.252f);
            gbrt.anchorMax = new Vector2(0.01f, 0.252f);
            gbrt.pivot = new Vector2(0f, 0f);
            gbrt.anchoredPosition = Vector2.zero;
            gbrt.sizeDelta = new Vector2(gbW, 24f);

            _guidedFwdBtn = FastMenuWidgets.CreateButton(_guidedRoot.transform, _font, Loc.T("ВПЕРЁД ►", "NEXT ►"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, StepForwardSkipGuided);
            var gfrt = _guidedFwdBtn.GetComponent<RectTransform>();
            var gfTxt = _guidedFwdBtn.GetComponentInChildren<TextMeshProUGUI>();
            float gfW = gfTxt != null ? Mathf.Ceil(gfTxt.preferredWidth) + 16f : 88f;
            gfrt.anchorMin = new Vector2(0.99f, 0.252f);
            gfrt.anchorMax = new Vector2(0.99f, 0.252f);
            gfrt.pivot = new Vector2(1f, 0f);
            gfrt.anchoredPosition = Vector2.zero;
            gfrt.sizeDelta = new Vector2(gfW, 24f);

            var botStrip = FastMenuWidgets.CreatePanel("GuidedBottomMods", _guidedRoot.transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.245f),
                new Color(0.035f, 0.04f, 0.045f, 0.96f), FastMenuWidgets.BorderOlive);
            _guidedSlotTitle = FastMenuWidgets.CreateText(botStrip.transform, _font, Loc.T("ДОСТУПНЫЕ ДЕТАЛИ", "AVAILABLE PARTS"), 12f,
                new Vector2(0.015f, 0.82f), new Vector2(0.61f, 0.98f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var removePartBtn = FastMenuWidgets.CreateButton(botStrip.transform, _font, Loc.T("УБРАТЬ ДЕТАЛЬ", "REMOVE PART"), 12f,
                FastMenuWidgets.BtnDanger, Color.white, () =>
                {
                    if (_activeGuidedSlot != null && _activeGuidedSlot.ContainedItem != null)
                    {
                        var rm = _activeGuidedSlot.RemoveItem();
                        if (rm.Succeeded)
                            RefreshWorkbench();
                    }
                });
            var rprt = removePartBtn.GetComponent<RectTransform>();
            rprt.anchorMin = new Vector2(0.62f, 0.82f);
            rprt.anchorMax = new Vector2(0.765f, 0.98f);
            rprt.offsetMin = Vector2.zero;
            rprt.offsetMax = Vector2.zero;

            _toggleUnavailBtn = FastMenuWidgets.CreateButton(botStrip.transform, _font, Loc.T("ПОКАЗАТЬ СКРЫТЫЕ", "SHOW HIDDEN"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    _showUnavailableMods = !_showUnavailableMods;
                    if (_toggleUnavailTxt != null)
                        _toggleUnavailTxt.text = _showUnavailableMods ? Loc.T("СКРЫТЬ НЕДОСТУПНЫЕ", "HIDE UNAVAILABLE") : Loc.T("ПОКАЗАТЬ СКРЫТЫЕ", "SHOW HIDDEN");
                    RenderGuidedSlotMods();
                });
            _toggleUnavailTxt = _toggleUnavailBtn.GetComponentInChildren<TextMeshProUGUI>();
            var tubrt = _toggleUnavailBtn.GetComponent<RectTransform>();
            tubrt.anchorMin = new Vector2(0.775f, 0.82f);
            tubrt.anchorMax = new Vector2(0.99f, 0.98f);
            tubrt.offsetMin = Vector2.zero;
            tubrt.offsetMax = Vector2.zero;

            var guidedModsHost = FastMenuWidgets.CreateRect("GuidedModsHost", botStrip.transform,
                new Vector2(0.01f, 0.03f), new Vector2(0.99f, 0.80f), Color.clear);
            FastMenuWidgets.CreateStashStyleGrid(guidedModsHost.transform, "GuidedModsGrid", CustomDragState.CurrentStashCellSize, out _guidedModsContent, showGridLines: false);
            _guidedModsScroll = guidedModsHost.GetComponentInChildren<ScrollRect>(true);

            var iconBox = FastMenuWidgets.CreatePanel("WeaponIconBox", topRight.transform,
                new Vector2(0.02f, 0.10f), new Vector2(0.45f, 0.86f),
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);

            var slotsHost = FastMenuWidgets.CreatePanel("WeaponSlotsBox", topRight.transform,
                new Vector2(0.47f, 0.03f), new Vector2(0.98f, 0.86f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);
            FastMenuWidgets.CreateStashStyleGrid(slotsHost.transform, "EquippedModsGrid", CustomDragState.CurrentStashCellSize, out _slotsContent, showGridLines: false);

            // Legacy bottom right (kept hidden for now)
            _legacyBotRight = FastMenuWidgets.CreatePanel("CompatibleModsStash", transform,
                new Vector2(0.35f, 0.01f), new Vector2(0.99f, 0.47f),
                new Color(0.035f, 0.04f, 0.045f, 1f), FastMenuWidgets.BorderOlive);
            var botRight = _legacyBotRight;
            botRight.SetActive(false);
            var modsHost = FastMenuWidgets.CreateRect("ModsScrollHost", botRight.transform,
                new Vector2(0.01f, 0.02f), new Vector2(0.99f, 0.87f), Color.clear);
            FastMenuWidgets.CreateStashStyleGrid(modsHost.transform, "ModsGrid", CustomDragState.CurrentStashCellSize, out _modsContent, showGridLines: false);

            _leftPanel.SetActive(false);
            _leftPanel.transform.SetAsLastSibling();
        }

        private Item? _draggedBuildMod;
        private Slot? _draggedEquippedSlot;

        private static bool CanInstallModOnWeapon(Weapon weapon, Slot slot, Item modItem)
        {
            if (weapon == null || slot == null || slot.Locked || modItem == null) return false;
            var prev = slot.ContainedItem;
            try
            {
                if (prev != null)
                    slot.ChangeContainedItemDirectly(null);

                if (!slot.CheckCompatibility(modItem)) return false;
                if (!slot.CheckConflictingItems(modItem).Succeeded) return false;
                var confSlots = slot.GetConflictingSlot(modItem);
                if (confSlots != null && confSlots.Any(cs => cs != null && cs != slot && cs.ContainedItem != null))
                    return false;

                var installedItems = weapon.GetAllItems().Where(x => x != null).ToList();
                var installedTpls = new HashSet<string>(installedItems.Select(x => x.StringTemplateId));
                var candidateItems = modItem.GetAllItems().Where(x => x != null).ToList();
                var candidateTpls = new HashSet<string>(candidateItems.Select(x => x.StringTemplateId));

                foreach (var cand in candidateItems)
                {
                    if (cand.ConflictingItems != null && cand.ConflictingItems.Any(c => installedTpls.Contains(c)))
                        return false;
                    if (cand.Template?.ConflictingItems != null && cand.Template.ConflictingItems.Any(c => installedTpls.Contains(c)))
                        return false;
                }
                foreach (var inst in installedItems)
                {
                    if (inst.ConflictingItems != null && inst.ConflictingItems.Any(c => candidateTpls.Contains(c)))
                        return false;
                    if (inst.Template?.ConflictingItems != null && inst.Template.ConflictingItems.Any(c => candidateTpls.Contains(c)))
                        return false;
                }

                var simAdd = slot.Add(modItem, true, true);
                if (simAdd.Failed) return false;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (slot.ContainedItem != prev)
                    slot.ChangeContainedItemDirectly(prev);
            }
        }

        private static bool IsModCompatibleWithWeapon(Weapon weapon, Slot slot, Item modItem, HashSet<string> installedTpls, List<Item> installedItems)
        {
            if (slot.ContainedItem != null) return false;
            return CanInstallModOnWeapon(weapon, slot, modItem);
        }

        private void HandleDropOnWeaponOrEquipped()
        {
            if (_editingWeapon == null || _draggedBuildMod == null || _draggedEquippedSlot != null) return;
            var allSlots = _editingWeapon.AllSlots?.Where(s => s != null).ToList();
            var installedItems = _editingWeapon.GetAllItems().Where(x => x != null).ToList();
            var installedTpls = new HashSet<string>(installedItems.Select(x => x.StringTemplateId));
            var targetSlot = allSlots?.FirstOrDefault(s => IsModCompatibleWithWeapon(_editingWeapon, s, _draggedBuildMod, installedTpls, installedItems));
            if (targetSlot != null)
            {
                if (targetSlot.ContainedItem != null) targetSlot.RemoveItem(false);
                targetSlot.AddWithoutRestrictions(_draggedBuildMod);
                _draggedBuildMod = null;
                RefreshWorkbench();
            }
        }

        private void HandleDropOnAvailableMods()
        {
            if (_editingWeapon == null || _draggedEquippedSlot == null) return;
            if (_draggedEquippedSlot.ContainedItem != null)
            {
                _draggedEquippedSlot.RemoveItem(false);
                _draggedBuildMod = null;
                _draggedEquippedSlot = null;
                RefreshWorkbench();
            }
        }

        public void Refresh()
        {
            EnsureTraderAssortmentsLoadedAsync();
            RefreshLeftList();
            if (_editingWeapon != null && gameObject.activeInHierarchy && _weaponPreview == null)
            {
                RefreshWorkbench();
            }
        }

        private void RefreshLeftList()
        {
            if (_leftListContent == null) return;
            for (int i = _leftListContent.childCount - 1; i >= 0; i--)
                Destroy(_leftListContent.GetChild(i).gameObject);

            if (_tabBuildsBtn != null) _tabBuildsBtn.GetComponent<Image>().color = !_showWeaponsCatalog ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
            if (_tabWeaponsBtn != null) _tabWeaponsBtn.GetComponent<Image>().color = _showWeaponsCatalog ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;

            string q = (_searchQuery ?? "").Trim();
            if (!_showWeaponsCatalog)
            {
                if (_storage?.WeaponBuilds == null) return;
                foreach (var kv in _storage.WeaponBuilds)
                {
                    var build = kv.Value;
                    if (build == null || build.FromPreset) continue;
                    string rawName = build.HandbookName ?? build.Id.ToString();
                    string title = Loc.Key(rawName);
                    if (string.IsNullOrEmpty(title)) title = rawName;
                    if (!string.IsNullOrEmpty(q) && title.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;

                    var row = FastMenuWidgets.CreatePanel($"BuildRow_{build.Id}", _leftListContent, Vector2.zero, Vector2.one,
                        FastMenuWidgets.BtnNormal, FastMenuWidgets.BorderOlive);
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = 26f;
                    rle.minHeight = 26f;

                    var selBtn = FastMenuWidgets.CreateButton(row.transform, _font, title, 12f,
                        FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => LoadWeaponToWorkbench(build.Item as Weapon, build.HandbookName));
                    var selRc = selBtn.gameObject.AddComponent<BuildModRightClickMenu>();
                    selRc.GetItem = () => build.Item;
                    selRc.CanvasRoot = transform.root;
                    selRc.Font = _font;
                    var srt = selBtn.GetComponent<RectTransform>();
                    srt.anchorMin = Vector2.zero;
                    srt.anchorMax = new Vector2(0.84f, 1f);
                    srt.offsetMin = Vector2.zero;
                    srt.offsetMax = Vector2.zero;

                    var capturedId = build.Id;
                    var delBtn = FastMenuWidgets.CreateButton(row.transform, _font, "✕", 12f,
                        FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, async () =>
                        {
                            if (_storage != null)
                            {
                                await _storage.RemoveBuild(capturedId);
                                RefreshLeftList();
                            }
                        });
                    var drt = delBtn.GetComponent<RectTransform>();
                    drt.anchorMin = new Vector2(0.85f, 0.08f);
                    drt.anchorMax = new Vector2(0.99f, 0.92f);
                    drt.offsetMin = Vector2.zero;
                    drt.offsetMax = Vector2.zero;
                }
            }
            else
            {
                // All base weapons / presets (no delete button)
                var addedIds = new HashSet<string>();
                var seenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (_storage?.WeaponBuilds != null)
                {
                    foreach (var build in _storage.WeaponBuilds.Values.Where(b => b != null && b.FromPreset))
                    {
                        if (build.Item is not Weapon w) continue;
                        string title = build.HandbookName ?? Loc.ItemShortName(w);
                        if (!seenTitles.Add(title)) continue;
                        addedIds.Add(w.StringTemplateId);
                        if (!string.IsNullOrEmpty(q) &&
                            title.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                            Loc.ItemName(w).IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        var capturedW = w;
                        var btn = FastMenuWidgets.CreateButton(_leftListContent, _font, title, 12f,
                            FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => LoadWeaponToWorkbench(capturedW, title));
                        var rc = btn.gameObject.AddComponent<BuildModRightClickMenu>();
                        rc.GetItem = () => capturedW;
                        rc.CanvasRoot = transform.root;
                        rc.Font = _font;
                        var ble = btn.gameObject.AddComponent<LayoutElement>();
                        ble.preferredHeight = 25f;
                        ble.minHeight = 25f;
                    }
                }

                var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
                var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                if (hb?.WeaponNodesWithParent != null && factory != null)
                {
                    foreach (var kv in hb.WeaponNodesWithParent)
                    {
                        var node = kv.Value;
                        if (node?.Data == null) continue;
                        string tplId = node.Data.Item?.StringTemplateId ?? node.Data.Id;
                        if (!addedIds.Add(tplId)) continue;
                        string name = !string.IsNullOrEmpty(node.Data.Name) ? Loc.Key(node.Data.Name) : tplId;
                        if (!string.IsNullOrEmpty(q) && name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var btn = FastMenuWidgets.CreateButton(_leftListContent, _font, name, 12f,
                            FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                            {
                                var created = factory.GetPresetItem(tplId) as Weapon ?? factory.CreateItem(MongoID.Generate(), tplId, null) as Weapon;
                                if (created != null) LoadWeaponToWorkbench(created, name);
                            });
                        var rc = btn.gameObject.AddComponent<BuildModRightClickMenu>();
                        rc.GetItem = () => node.Data.Item ?? factory.GetPresetItem(tplId) ?? factory.CreateItem(MongoID.Generate(), tplId, null);
                        rc.CanvasRoot = transform.root;
                        rc.Font = _font;
                        var ble = btn.gameObject.AddComponent<LayoutElement>();
                        ble.preferredHeight = 25f;
                        ble.minHeight = 25f;
                    }
                }
            }
        }

        public void OpenWeaponForGuidedBuild(Weapon sourceWeapon)
        {
            if (sourceWeapon == null) return;
            _hasPendingExternal = false;
            _pendingExternalWeapon = null;
            _pendingExternalTitle = null;
            _showWeaponsCatalog = false;
            LoadWeaponToWorkbench(sourceWeapon, Loc.ItemShortName(sourceWeapon));
        }

        private void LoadWeaponToWorkbench(Weapon? weapon, string? title = null)
        {
            if (weapon == null) return;
            if (!_isSwitchingHistory && !_isLoadingLastBuild)
            {
                if (_editingWeapon != null)
                {
                    var prevClone = _editingWeapon.CloneItem() as Weapon ?? _editingWeapon;
                    string prevTitle = _buildNameInput != null && !string.IsNullOrEmpty(_buildNameInput.text)
                        ? _buildNameInput.text
                        : Loc.ItemShortName(prevClone);
                    if (_activeHistoryIndex >= 0 && _activeHistoryIndex < _buildHistory.Count)
                        _buildHistory[_activeHistoryIndex] = (prevClone, prevTitle);
                    else
                        _buildHistory.Insert(0, (prevClone, prevTitle));
                }
            }
            _previewCameraInitialized = false;
            _savedGhostCamPos = null;
            _savedGhostCamRot = null;
            _savedGhostRotatorRot = null;
            _autoZoomPending = false;
            _freezeGhostCamUntil = 0f;
            _editingWeapon = weapon.CloneItem() as Weapon ?? weapon;
            if (_showWeaponsCatalog)
                StripToBaseReceiver(_editingWeapon);
            if (_buildNameInput != null && !string.IsNullOrEmpty(title))
                _buildNameInput.text = title;
            if (!_isSwitchingHistory)
            {
                string newTitle = !string.IsNullOrEmpty(title) ? title! : Loc.ItemShortName(_editingWeapon);
                var newClone = _editingWeapon.CloneItem() as Weapon ?? _editingWeapon;
                _buildHistory.Insert(0, (newClone, newTitle));
                while (_buildHistory.Count > 5)
                    _buildHistory.RemoveAt(_buildHistory.Count - 1);
                _activeHistoryIndex = 0;
            }
            RefreshHistoryBar();
            if (_leftPanel != null) _leftPanel.SetActive(false);
            InitGuidedStateFromExistingWeapon(_editingWeapon);
            RefreshWorkbench();
        }

        private void SwitchToHistorySlot(int index)
        {
            if (index < 0 || index >= _buildHistory.Count || index == _activeHistoryIndex) return;
            if (_editingWeapon != null && _activeHistoryIndex >= 0 && _activeHistoryIndex < _buildHistory.Count)
            {
                var curClone = _editingWeapon.CloneItem() as Weapon ?? _editingWeapon;
                string curTitle = _buildNameInput != null && !string.IsNullOrEmpty(_buildNameInput.text)
                    ? _buildNameInput.text
                    : Loc.ItemShortName(curClone);
                _buildHistory[_activeHistoryIndex] = (curClone, curTitle);
            }
            _activeHistoryIndex = index;
            var target = _buildHistory[index];
            _isSwitchingHistory = true;
            try
            {
                bool prevCatalog = _showWeaponsCatalog;
                _showWeaponsCatalog = false;
                LoadWeaponToWorkbench(target.Weapon, target.Title);
                _showWeaponsCatalog = prevCatalog;
            }
            finally
            {
                _isSwitchingHistory = false;
            }
        }

        private void RefreshHistoryBar()
        {
            if (_historyBar == null) return;
            for (int i = _historyBar.transform.childCount - 1; i >= 0; i--)
                Destroy(_historyBar.transform.GetChild(i).gameObject);

            if (_buildHistory.Count <= 1)
            {
                _historyBar.SetActive(false);
                return;
            }
            _historyBar.SetActive(true);
            int count = Math.Min(5, _buildHistory.Count);
            float rightX = 0f;
            const float gapPx = 4f;
            for (int i = count - 1; i >= 0; i--)
            {
                int capIdx = i;
                bool active = i == _activeHistoryIndex;
                string wLabel = Loc.ItemShortName(_buildHistory[i].Weapon);
                var btn = FastMenuWidgets.CreateButton(_historyBar.transform, _font, wLabel, 12f,
                    active ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige,
                    () => SwitchToHistorySlot(capIdx));
                var txt = btn.GetComponentInChildren<TextMeshProUGUI>();
                float btnW = txt != null ? Mathf.Clamp(Mathf.Ceil(txt.preferredWidth) + 14f, 42f, 150f) : 76f;
                var brt = btn.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(1f, 0.5f);
                brt.anchorMax = new Vector2(1f, 0.5f);
                brt.pivot = new Vector2(1f, 0.5f);
                brt.anchoredPosition = new Vector2(rightX, 0f);
                brt.sizeDelta = new Vector2(btnW, 22f);
                rightX -= (btnW + gapPx);
            }
        }

        private static void StripToBaseReceiver(Weapon weapon)
        {
            if (weapon.Slots == null) return;
            foreach (var sl in weapon.Slots)
            {
                if (sl == null || sl.Locked || sl.ContainedItem == null) continue;
                try { sl.RemoveItem(false); } catch { }
            }
        }

        private bool IsGuidedSlotActionable(Slot? slot)
        {
            if (slot == null || slot.Locked || _editingWeapon == null) return false;
            if (slot.ContainedItem != null) return true;
            if (slot.ID.IndexOf("gas_block", StringComparison.OrdinalIgnoreCase) >= 0 ||
                slot.ID.IndexOf("handguard", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (slot.Filters != null && slot.Filters.Any(f => f?.Filter != null && f.Filter.Length > 0))
                    return true;
            }
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (factory == null) return false;
            var filterIds = (slot.Filters ?? Array.Empty<ItemFilter>())
                .SelectMany(f => f.Filter ?? Array.Empty<MongoID>())
                .Distinct()
                .Take(80);
            foreach (var modTpl in filterIds)
            {
                var modItem = factory.CreateItem(MongoID.Generate(), modTpl, null);
                if (modItem == null) continue;
                if (CanInstallModOnWeapon(_editingWeapon, slot, modItem)) return true;
            }
            return false;
        }

        private void InitGuidedStateFromExistingWeapon(Weapon weapon)
        {
            _guidedSlots.Clear();
            _guidedSlots.AddRange(EnumerateSlotsInOrder(weapon).Where(x => IsGuidedSlotActionable(x.Slot)));
            int firstEmpty = _guidedSlots.FindIndex(x => x.Slot.ContainedItem == null);
            _guidedIndex = firstEmpty >= 0 ? firstEmpty : Math.Max(0, _guidedSlots.Count);
            SyncActiveGuidedSlot();
        }

        private void RebuildGuidedSlotsPreservingIndex(string? currentPath)
        {
            if (_editingWeapon == null) return;
            _guidedSlots.Clear();
            _guidedSlots.AddRange(EnumerateSlotsInOrder(_editingWeapon).Where(x => IsGuidedSlotActionable(x.Slot)));
            if (!string.IsNullOrEmpty(currentPath))
            {
                int idx = _guidedSlots.FindIndex(x => x.Path == currentPath);
                if (idx >= 0) _guidedIndex = idx;
            }
            _guidedIndex = Math.Clamp(_guidedIndex, 0, _guidedSlots.Count);
            SyncActiveGuidedSlot();
        }

        private void SyncActiveGuidedSlot()
        {
            if (_guidedIndex >= 0 && _guidedIndex < _guidedSlots.Count)
            {
                _activeGuidedSlot = _guidedSlots[_guidedIndex].Slot;
                _activeGuidedSlotPath = _guidedSlots[_guidedIndex].Path;
            }
            else
            {
                _activeGuidedSlot = null;
                _activeGuidedSlotPath = null;
            }
        }

        private static int GetSlotOrderPriority(string slotId)
        {
            string id = slotId.ToLowerInvariant();
            if (id.Contains("reciever") || id.Contains("receiver")) return 10;
            if (id.Contains("barrel")) return 20;
            if (id.Contains("gas_block")) return 30;
            if (id.Contains("handguard")) return 40;
            if (id.Contains("muzzle")) return 50;
            if (id.Contains("pistol_grip")) return 60;
            if (id.Contains("stock")) return 70;
            if (id.Contains("charge")) return 80;
            if (id.Contains("scope")) return 90;
            if (id.Contains("mount")) return 95;
            if (id.Contains("sight")) return 100;
            if (id.Contains("foregrip")) return 110;
            if (id.Contains("tactical")) return 120;
            if (id.Contains("magazine")) return 130;
            return 200;
        }

        private static List<(Slot Slot, string Path)> EnumerateSlotsInOrder(CompoundItem root, string prefix = "")
        {
            var result = new List<(Slot, string)>();
            if (root.Slots == null) return result;
            var ordered = root.Slots
                .Where(s => s != null && !s.Locked)
                .OrderBy(s => GetSlotOrderPriority(s.ID))
                .ThenBy(s => s.ID);
            foreach (var s in ordered)
            {
                string path = string.IsNullOrEmpty(prefix) ? s.ID : $"{prefix}/{s.ID}";
                result.Add((s, path));
                if (s.ContainedItem is CompoundItem sub)
                    result.AddRange(EnumerateSlotsInOrder(sub, path));
            }
            return result;
        }

        private static Slot? FindSlotByPath(CompoundItem root, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var parts = path.Split('/');
            CompoundItem? cur = root;
            for (int i = 0; i < parts.Length; i++)
            {
                if (cur?.Slots == null) return null;
                var sl = cur.Slots.FirstOrDefault(s => s != null && s.ID == parts[i]);
                if (sl == null) return null;
                if (i == parts.Length - 1) return sl;
                cur = sl.ContainedItem as CompoundItem;
            }
            return null;
        }

        private void AdvanceToNextGuidedSlot()
        {
            if (_editingWeapon == null) return;
            string? curPath = _activeGuidedSlotPath;
            _guidedSlots.Clear();
            _guidedSlots.AddRange(EnumerateSlotsInOrder(_editingWeapon).Where(x => IsGuidedSlotActionable(x.Slot)));
            int curIdx = !string.IsNullOrEmpty(curPath) ? _guidedSlots.FindIndex(x => x.Path == curPath) : _guidedIndex - 1;
            _guidedIndex = Math.Clamp(curIdx + 1, 0, _guidedSlots.Count);
            SyncActiveGuidedSlot();
        }

        internal static Transform? FindBoneTransformBySlotPath(Transform? root, string? slotPath)
        {
            if (root == null || string.IsNullOrEmpty(slotPath)) return null;
            var parts = slotPath!.Split('/');
            Transform cur = root;
            Transform? lastFound = null;

            static Transform? FindShallowestMatch(Transform start, string part, bool allowBaseFallback = false)
            {
                string? basePart = allowBaseFallback ? System.Text.RegularExpressions.Regex.Replace(part, @"_\d+$", "") : null;
                var queue = new Queue<Transform>();
                var bfsOrder = new List<Transform>();
                for (int i = 0; i < start.childCount; i++)
                    queue.Enqueue(start.GetChild(i));
                while (queue.Count > 0)
                {
                    var t = queue.Dequeue();
                    if (t == null) continue;
                    bfsOrder.Add(t);
                    for (int i = 0; i < t.childCount; i++)
                        queue.Enqueue(t.GetChild(i));
                }

                for (int i = 0; i < bfsOrder.Count; i++)
                    if (string.Equals(bfsOrder[i].name, part, StringComparison.OrdinalIgnoreCase))
                        return bfsOrder[i];
                for (int i = 0; i < bfsOrder.Count; i++)
                    if (bfsOrder[i].name.EndsWith("_" + part, StringComparison.OrdinalIgnoreCase))
                        return bfsOrder[i];
                for (int i = 0; i < bfsOrder.Count; i++)
                    if (bfsOrder[i].name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
                        return bfsOrder[i];
                if (!string.IsNullOrEmpty(basePart) && !string.Equals(basePart, part, StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = 0; i < bfsOrder.Count; i++)
                        if (bfsOrder[i].name.IndexOf(basePart, StringComparison.OrdinalIgnoreCase) >= 0)
                            return bfsOrder[i];
                }
                return null;
            }

            foreach (var part in parts)
            {
                if (string.IsNullOrEmpty(part)) continue;
                var match = FindShallowestMatch(cur, part);
                if (match != null)
                {
                    lastFound = match;
                    cur = match;
                }
            }
            if (lastFound == null)
            {
                string lastPart = parts[parts.Length - 1];
                return FindShallowestMatch(root, lastPart, allowBaseFallback: true);
            }
            return lastFound;
        }

        private void StepBackGuided()
        {
            if (_editingWeapon == null || _guidedIndex <= 0) return;
            _guidedIndex = Math.Max(0, _guidedIndex - 1);
            SyncActiveGuidedSlot();
            RefreshWorkbench();
        }

        private void StepForwardSkipGuided()
        {
            if (_editingWeapon == null || _guidedIndex >= _guidedSlots.Count) return;
            _guidedIndex = Math.Min(_guidedSlots.Count, _guidedIndex + 1);
            SyncActiveGuidedSlot();
            RefreshWorkbench();
        }

        private bool _isLoadingLastBuild;
        private bool _autoZoomPending;
        private float _autoZoomUntil;
        private float _freezeGhostCamUntil;
        private Vector3? _savedGhostCamPos;
        private Quaternion? _savedGhostCamRot;
        private Quaternion? _savedGhostRotatorRot;
        private float? _savedGhostYaw;
        private float? _savedGhostTilt;

        private void CaptureUserCameraPose()
        {
            if (_weaponPreview == null) return;
            var cam = _weaponPreview.WeaponPreviewCamera;
            var rotatorTr = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "Rotator")?.GetValue(_weaponPreview) as Transform;
            var yawField = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_currentYaw");
            var tiltField = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_currentTilt");
            _savedGhostCamPos = cam != null ? cam.transform.localPosition : null;
            _savedGhostCamRot = cam != null ? cam.transform.localRotation : null;
            _savedGhostRotatorRot = rotatorTr != null ? rotatorTr.localRotation : null;
            _savedGhostYaw = yawField?.GetValue(_weaponPreview) is float yv ? yv : null;
            _savedGhostTilt = tiltField?.GetValue(_weaponPreview) is float tv ? tv : null;
        }

        private void RestoreFrozenGhostCamera()
        {
            if (_weaponPreview == null) return;
            var cam = _weaponPreview.WeaponPreviewCamera;
            if (cam != null && _savedGhostCamPos.HasValue && _savedGhostCamRot.HasValue)
            {
                cam.transform.localPosition = _savedGhostCamPos.Value;
                cam.transform.localRotation = _savedGhostCamRot.Value;
            }
            var rotatorTr = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "Rotator")?.GetValue(_weaponPreview) as Transform;
            if (rotatorTr != null && _savedGhostRotatorRot.HasValue)
                rotatorTr.localRotation = _savedGhostRotatorRot.Value;
            if (_savedGhostYaw.HasValue)
                HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_currentYaw")?.SetValue(_weaponPreview, _savedGhostYaw.Value);
            if (_savedGhostTilt.HasValue)
                HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_currentTilt")?.SetValue(_weaponPreview, _savedGhostTilt.Value);
        }

        public void CancelAutoZoom() { _autoZoomPending = false; _freezeGhostCamUntil = 0f; }

        public void SetUserRotatingPreview(bool rotating)
        {
            _isUserRotatingPreview = rotating;
            if (rotating)
            {
                _autoZoomPending = false;
                _freezeGhostCamUntil = 0f;
            }
        }

        private void UpdateSmoothCameraFit()
        {
            if (_isUserRotatingPreview || Input.GetMouseButton(0))
            {
                _freezeGhostCamUntil = 0f;
                _autoZoomPending = false;
                return;
            }
            if (Time.unscaledTime < _freezeGhostCamUntil)
                RestoreFrozenGhostCamera();
            if (!_autoZoomPending) return;
            if (Time.unscaledTime >= _autoZoomUntil || _weaponPreview == null || _weaponPreview.WeaponPreviewCamera == null)
            {
                _autoZoomPending = false;
                return;
            }
            var cam = _weaponPreview.WeaponPreviewCamera;
            int wpLayer = LayerMask.NameToLayer("WeaponPreview");
            var renderers = _weaponPreview.GetComponentsInChildren<Renderer>(false);
            Bounds? totalBounds = null;
            foreach (var r in renderers)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (wpLayer >= 0 && r.gameObject.layer != wpLayer) continue;
                if (totalBounds == null) totalBounds = r.bounds;
                else
                {
                    var b = totalBounds.Value;
                    b.Encapsulate(r.bounds);
                    totalBounds = b;
                }
            }
            if (totalBounds == null) return;
            var tb = totalBounds.Value;
            Vector3 c = tb.center, e = tb.extents;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        var vp = cam.WorldToViewportPoint(c + new Vector3(e.x * ix, e.y * iy, e.z * iz));
                        if (vp.z <= 0.01f) { minX = -1f; break; }
                        if (vp.x < minX) minX = vp.x;
                        if (vp.x > maxX) maxX = vp.x;
                        if (vp.y < minY) minY = vp.y;
                        if (vp.y > maxY) maxY = vp.y;
                    }
            if (minX < 0.06f || maxX > 0.94f || minY < 0.08f || maxY > 0.92f)
            {
                _weaponPreview.Zoom(-Time.unscaledDeltaTime * 0.45f);
                CaptureUserCameraPose();
            }
            else
            {
                _autoZoomPending = false;
                CaptureUserCameraPose();
            }
        }

        private static string BuildWeaponModSignature(Weapon? w)
        {
            if (w == null) return "";
            var sb = new System.Text.StringBuilder(w.Id);
            foreach (var item in w.GetAllItems())
            {
                if (item != null && !ReferenceEquals(item, w))
                    sb.Append('|').Append(item.StringTemplateId);
            }
            return sb.ToString();
        }

        private void RefreshWorkbench()
        {
            if (_editingWeapon == null) return;
            RebuildGuidedSlotsPreservingIndex(_activeGuidedSlotPath);
            if (!_isLoadingLastBuild) SaveLastWeaponBuild();
            string slotLabel = _activeGuidedSlot != null
                ? (!string.IsNullOrEmpty(_activeGuidedSlot.Name) ? Loc.Key(_activeGuidedSlot.Name) : _activeGuidedSlot.ID)
                : Loc.T("Сборка завершена!", "Build complete!");
            _weaponHeader.text = _activeGuidedSlot != null
                ? $"{Loc.ItemName(_editingWeapon)}   |   {Loc.T("Шаг", "Step")}: {slotLabel}"
                : $"{Loc.ItemName(_editingWeapon)}   |   <color=#7CC850>{slotLabel}</color>";
            bool canBuyAll = ValidateWeaponBuildPurchase(_editingWeapon, out long needRubCost, out long needUsdCost, out long needEurCost, out string lockReason);
            if (_weaponPriceText != null)
            {
                _weaponPriceText.text = canBuyAll ? "" : $"<color=#E05050>⚠ {lockReason}</color>";
            }
            if (_buyBuildHover != null)
            {
                var costParts = new List<string>();
                if (needRubCost > 0) costParts.Add($"{needRubCost:N0} ₽");
                if (needUsdCost > 0) costParts.Add($"{needUsdCost:N0} $");
                if (needEurCost > 0) costParts.Add($"{needEurCost:N0} €");
                _buyBuildHover.Text = canBuyAll
                    ? (costParts.Count > 0 ? Loc.T($"Докупить недостающие детали ({string.Join(" + ", costParts)}) и собрать оружие в схрон", $"Buy missing parts ({string.Join(" + ", costParts)}) and assemble weapon in stash") : Loc.T("Собрать оружие из деталей в схроне", "Assemble weapon from parts in stash"))
                    : $"<color=#E05050>{Loc.T("Покупка невозможна", "Purchase unavailable")}:</color>\n{lockReason}";
            }
            if (_buyBuildBtn != null)
            {
                _buyBuildBtn.interactable = true;
                _buyBuildBtn.GetComponent<Image>().color = canBuyAll ? FastMenuWidgets.BtnActive : new Color(0.26f, 0.12f, 0.12f, 0.90f);
            }
            UpdateStatsOverlayText();
            if (!gameObject.activeInHierarchy) return;
            if (_previewRawImg != null) _previewRawImg.gameObject.SetActive(true);
            EnsureWeaponPreview();

            string curSig = BuildWeaponModSignature(_editingWeapon);
            bool modsChanged = curSig != _lastPreviewedWeaponSig;
            _lastPreviewedWeaponSig = curSig;

            if (_weaponPreview != null && (modsChanged || !_previewCameraInitialized))
            {
                bool resetCam = !_previewCameraInitialized || _savedGhostCamPos == null || _savedGhostRotatorRot == null;
                _previewCameraInitialized = true;
                if (resetCam)
                {
                    _savedGhostCamPos = null;
                    _savedGhostCamRot = null;
                    _savedGhostRotatorRot = null;
                    _freezeGhostCamUntil = 0f;
                    _weaponPreview.SetupItemPreview(_editingWeapon, null, null, _ =>
                    {
                        EnsurePreviewCameraAndRawActive();
                        var po = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_positionedObject")?.GetValue(_weaponPreview) as Transform;
                        if (po != null && _editingWeapon != null) AttachmentOffsetStore.ApplyOffsets(po.gameObject, _editingWeapon);
                        CaptureUserCameraPose();
                        _autoZoomPending = true;
                        _autoZoomUntil = Time.unscaledTime + 1.4f;
                    }, true, null, true);
                }
                else
                {
                    _autoZoomPending = false;
                    _freezeGhostCamUntil = Time.unscaledTime + 0.65f;
                    _weaponPreview.SetupItemPreview(_editingWeapon, null, null, _ =>
                    {
                        EnsurePreviewCameraAndRawActive();
                        var po = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_positionedObject")?.GetValue(_weaponPreview) as Transform;
                        if (po != null && _editingWeapon != null) AttachmentOffsetStore.ApplyOffsets(po.gameObject, _editingWeapon);
                        RestoreFrozenGhostCamera();
                    }, false, null, true);
                }
            }

            if (_guidedBackBtn != null) _guidedBackBtn.interactable = _guidedIndex > 0;
            if (_guidedFwdBtn != null) _guidedFwdBtn.interactable = _guidedIndex < _guidedSlots.Count;

            ApplyBuildModeLayout();
            RenderGuidedSlotMods();
            if (_showSlotLines)
                RenderGuidedSlotLinesOverlay();
        }

        private void ApplyBuildModeLayout()
        {
            if (_modeToggleTxt != null)
            {
                _modeToggleTxt.text = _showSlotLines
                    ? Loc.T("СЛОТЫ: ВКЛ", "SLOTS: ON")
                    : Loc.T("СЛОТЫ: ВЫКЛ", "SLOTS: OFF");
            }
            if (_modeToggleBtn != null)
            {
                _modeToggleBtn.GetComponent<Image>().color = _showSlotLines
                    ? FastMenuWidgets.BtnActive
                    : FastMenuWidgets.BtnNormal;
            }
            if (_autoStepTxt != null)
            {
                _autoStepTxt.text = _autoStepEnabled
                    ? Loc.T("ШАГ: ВКЛ", "STEP: ON")
                    : Loc.T("ШАГ: ВЫКЛ", "STEP: OFF");
            }
            if (_autoStepBtn != null)
            {
                _autoStepBtn.GetComponent<Image>().color = _autoStepEnabled
                    ? FastMenuWidgets.BtnActive
                    : FastMenuWidgets.BtnNormal;
            }
            if (_guidedBackBtn != null) _guidedBackBtn.gameObject.SetActive(_autoStepEnabled);
            if (_guidedFwdBtn != null) _guidedFwdBtn.gameObject.SetActive(_autoStepEnabled);
            if (_classicOverlayRt != null) _classicOverlayRt.gameObject.SetActive(_showSlotLines);
        }

        private void RenderGuidedSlotLinesOverlay()
        {
            if (_classicOverlayRt == null || _editingWeapon == null) return;
            for (int i = _classicOverlayRt.childCount - 1; i >= 0; i--)
                Destroy(_classicOverlayRt.GetChild(i).gameObject);
            _classicLines.Clear();

            var slots = EnumerateSlotsInOrder(_editingWeapon).Where(x => IsGuidedSlotActionable(x.Slot)).ToList();
            if (slots.Count == 0) return;

            var rect = _classicOverlayRt.rect;
            float w = rect.width > 100f ? rect.width : 1200f;
            float h = rect.height > 100f ? rect.height : 650f;

            var projected = new List<(Slot Slot, string Path, Vector2 LocalDot)>(slots.Count);
            for (int i = 0; i < slots.Count; i++)
                projected.Add((slots[i].Slot, slots[i].Path, GetProjectedSlotLocalInOverlay(slots[i].Path, i, slots.Count)));

            var byY = projected.OrderByDescending(p => p.LocalDot.y).ToList();
            int topCount = (byY.Count + 1) / 2;
            var topSlots = byY.Take(topCount).OrderBy(p => p.LocalDot.x).ToList();
            var botSlots = byY.Skip(topCount).OrderBy(p => p.LocalDot.x).ToList();

            void SpawnRow(List<(Slot Slot, string Path, Vector2 LocalDot)> rowSlots, bool isTop)
            {
                int n = rowSlots.Count;
                for (int i = 0; i < n; i++)
                {
                    var (slot, path, dotPos) = rowSlots[i];
                    Vector2 boxPos = GetSlotRowPosition(i, n, isTop, w, h);

                    var lineGo = FastMenuWidgets.CreateRect($"Line_{slot.ID}", _classicOverlayRt,
                        new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0.65f, 0.60f, 0.38f, 0.72f));
                    lineGo.GetComponent<Image>().raycastTarget = false;
                    var lineRt = lineGo.GetComponent<RectTransform>();

                    var dotGo = FastMenuWidgets.CreateRect($"Dot_{slot.ID}", _classicOverlayRt,
                        new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), FastMenuWidgets.TextGold);
                    dotGo.GetComponent<Image>().raycastTarget = false;
                    var dotRt = dotGo.GetComponent<RectTransform>();
                    dotRt.sizeDelta = new Vector2(6f, 6f);
                    dotRt.anchoredPosition = dotPos;

                    bool hasMod = slot.ContainedItem != null;
                    bool isActive = string.Equals(path, _activeGuidedSlotPath, StringComparison.Ordinal);
                    Color brd = isActive ? Color.white : (hasMod ? FastMenuWidgets.TextGold : FastMenuWidgets.BorderOlive);
                    Color bg = isActive
                        ? new Color(0.24f, 0.21f, 0.09f, 0.96f)
                        : (hasMod ? FastMenuWidgets.GetItemTileBackgroundColor(slot.ContainedItem) : new Color(0.06f, 0.065f, 0.075f, 0.92f));

                    var boxGo = FastMenuWidgets.CreatePanel($"GuidedSq_{slot.ID}", _classicOverlayRt,
                        new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), bg, brd);
                    var boxRt = boxGo.GetComponent<RectTransform>();
                    boxRt.sizeDelta = new Vector2(56f, 52f);
                    boxRt.anchoredPosition = boxPos;

                    if (hasMod)
                    {
                        var icGo = FastMenuWidgets.CreateRect("Icon", boxGo.transform,
                            new Vector2(0.10f, 0.26f), new Vector2(0.90f, 0.94f), Color.white);
                        var icImg = icGo.GetComponent<Image>();
                        icImg.preserveAspect = true;
                        icImg.raycastTarget = false;
                        CustomDragState.BindItemIcon(icImg, slot.ContainedItem!);
                    }
                    else
                    {
                        var plusLbl = FastMenuWidgets.CreateText(boxGo.transform, _font, "+", 16f,
                            new Vector2(0.10f, 0.28f), new Vector2(0.90f, 0.92f),
                            TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                        plusLbl.raycastTarget = false;
                    }

                    string slotTitle = !string.IsNullOrEmpty(slot.Name) ? Loc.Key(slot.Name) : slot.ID;
                    var sLbl = FastMenuWidgets.CreateText(boxGo.transform, _font, slotTitle, 12f,
                        new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.28f),
                        TextAlignmentOptions.Center, isActive ? Color.white : (hasMod ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim));
                    sLbl.raycastTarget = false;
                    sLbl.enableWordWrapping = false;
                    sLbl.overflowMode = TextOverflowModes.Ellipsis;

                    var capturedSlot = slot;
                    var capturedPath = path;
                    var btn = boxGo.AddComponent<Button>();
                    btn.transition = Selectable.Transition.ColorTint;
                    btn.onClick.AddListener(() =>
                    {
                        int idx = _guidedSlots.FindIndex(x => x.Path == capturedPath);
                        if (idx >= 0)
                        {
                            _guidedIndex = idx;
                            SyncActiveGuidedSlot();
                            RefreshWorkbench();
                        }
                    });
                    boxGo.AddComponent<CustomDropZone>().OnDropAction = _ =>
                    {
                        if (CustomDragState.DraggedItem != null)
                            TryInstallDraggedStashItemIntoBuild(CustomDragState.DraggedItem, capturedSlot);
                    };
                    var boxRc = boxGo.AddComponent<BuildModRightClickMenu>();
                    boxRc.GetItem = () => capturedSlot.ContainedItem;
                    boxRc.CanvasRoot = transform.root;
                    boxRc.Font = _font;

                    _classicLines.Add((path, dotRt, lineRt, boxRt, isTop));
                }
            }

            SpawnRow(topSlots, isTop: true);
            SpawnRow(botSlots, isTop: false);
            UpdateClassicLinePositions();
        }

        private Vector2 GetProjectedSlotLocalInOverlay(string slotPath, int fallbackIdx, int fallbackTotal)
        {
            var overlayRect = _classicOverlayRt != null ? _classicOverlayRt.rect : new Rect(0, 0, 1200, 650);
            if (_weaponPreview != null && _weaponPreview.WeaponPreviewCamera != null && _previewRawRt != null && _classicOverlayRt != null)
            {
                var posObj = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_positionedObject")?.GetValue(_weaponPreview) as Transform;
                var bone = FindBoneTransformBySlotPath(posObj, slotPath);
                if (bone != null)
                {
                    var rawRect = _previewRawRt.rect;
                    if (rawRect.height > 10f)
                        _weaponPreview.WeaponPreviewCamera.aspect = rawRect.width / rawRect.height;
                    var vp = _weaponPreview.WeaponPreviewCamera.WorldToViewportPoint(bone.position);
                    if (vp.z > 0.01f)
                    {
                        Vector3 localInRaw = new Vector3((vp.x - 0.5f) * rawRect.width, (vp.y - 0.5f) * rawRect.height, 0f);
                        Vector3 worldPt = _previewRawRt.TransformPoint(localInRaw);
                        Vector3 localInOverlay = _classicOverlayRt.InverseTransformPoint(worldPt);
                        return new Vector2(
                            Mathf.Clamp(localInOverlay.x, -overlayRect.width * 0.46f, overlayRect.width * 0.46f),
                            Mathf.Clamp(localInOverlay.y, -overlayRect.height * 0.34f, overlayRect.height * 0.34f));
                    }
                }
            }
            float fx = fallbackTotal <= 1 ? 0f : Mathf.Lerp(-overlayRect.width * 0.32f, overlayRect.width * 0.32f, (float)fallbackIdx / (fallbackTotal - 1));
            return new Vector2(fx, 0f);
        }

        private static Vector2 GetSlotRowPosition(int indexInRow, int rowCount, bool isTop, float w, float h)
        {
            float minX = isTop ? -w * 0.5f + Mathf.Max(215f, w * 0.18f) : -w * 0.5f + 102f;
            float maxX = isTop ? w * 0.5f - 34f : w * 0.5f - 106f;
            float x = rowCount <= 1 ? (minX + maxX) * 0.5f : Mathf.Lerp(minX, maxX, (float)indexInRow / (rowCount - 1));
            float y = isTop ? h * 0.5f - 62f : -h * 0.5f + 28f;
            return new Vector2(x, y);
        }

        private void UpdateClassicLinePositions()
        {
            if (_classicOverlayRt == null || _classicLines.Count == 0) return;
            var rect = _classicOverlayRt.rect;
            if (rect.width <= 10f || rect.height <= 10f) return;

            var dots = new Vector2[_classicLines.Count];
            var allIndices = new List<int>(_classicLines.Count);

            for (int i = 0; i < _classicLines.Count; i++)
            {
                var entry = _classicLines[i];
                dots[i] = GetProjectedSlotLocalInOverlay(entry.SlotPath, i, _classicLines.Count);
                if (entry.DotRt != null)
                {
                    entry.DotRt.anchoredPosition = dots[i];
                    entry.DotRt.sizeDelta = new Vector2(_markerBaseSize, _markerBaseSize);
                    var dotImg = entry.DotRt.GetComponent<Image>();
                    if (dotImg != null) dotImg.color = _slotMarkerColor;
                }
                allIndices.Add(i);
            }

            allIndices.Sort((a, b) => dots[b].y.CompareTo(dots[a].y));
            int topCount = (allIndices.Count + 1) / 2;
            var topIndices = allIndices.GetRange(0, topCount);
            var botIndices = allIndices.GetRange(topCount, allIndices.Count - topCount);

            topIndices.Sort((a, b) => dots[a].x.CompareTo(dots[b].x));
            botIndices.Sort((a, b) => dots[a].x.CompareTo(dots[b].x));

            for (int r = 0; r < topIndices.Count; r++)
            {
                var boxRt = _classicLines[topIndices[r]].BoxRt;
                if (boxRt != null)
                    boxRt.anchoredPosition = GetSlotRowPosition(r, topIndices.Count, true, rect.width, rect.height);
            }
            for (int r = 0; r < botIndices.Count; r++)
            {
                var boxRt = _classicLines[botIndices[r]].BoxRt;
                if (boxRt != null)
                    boxRt.anchoredPosition = GetSlotRowPosition(r, botIndices.Count, false, rect.width, rect.height);
            }

            for (int i = 0; i < _classicLines.Count; i++)
            {
                var entry = _classicLines[i];
                if (entry.DotRt == null || entry.LineRt == null || entry.BoxRt == null) continue;

                Vector2 dotLocal = dots[i];
                Vector2 boxCenter = entry.BoxRt.anchoredPosition;
                Vector2 diff = boxCenter - dotLocal;
                float dist = diff.magnitude;
                float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
                entry.LineRt.anchoredPosition = (dotLocal + boxCenter) * 0.5f;
                entry.LineRt.sizeDelta = new Vector2(Mathf.Max(2f, dist), 1.5f);
                entry.LineRt.localEulerAngles = new Vector3(0f, 0f, angle);
            }
        }

        internal void SelectHoveredGuidedSlot()
        {
            if (_showSlotLines || _editingWeapon == null) return;
            int idx = _hoveredGuidedSlotIdx;
            if ((idx < 0 || idx >= _guidedSlots.Count) && _previewRawRt != null && _weaponPreview != null && _weaponPreview.WeaponPreviewCamera != null)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_previewRawRt, Input.mousePosition, null, out var mouseLocal))
                {
                    var posObj = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_positionedObject")?.GetValue(_weaponPreview) as Transform;
                    if (posObj != null)
                    {
                        var rawRect = _previewRawRt.rect;
                        var cam = _weaponPreview.WeaponPreviewCamera;
                        if (rawRect.height > 10f) cam.aspect = rawRect.width / rawRect.height;
                        float bestDist = 56f;
                        for (int i = 0; i < _guidedSlots.Count; i++)
                        {
                            var bone = FindBoneTransformBySlotPath(posObj, _guidedSlots[i].Path);
                            if (bone == null) continue;
                            var vp = cam.WorldToViewportPoint(bone.position);
                            if (vp.z <= 0.01f) continue;
                            Vector2 pt = new Vector2((vp.x - 0.5f) * rawRect.width, (vp.y - 0.5f) * rawRect.height);
                            float d = Vector2.Distance(mouseLocal, pt);
                            if (d < bestDist) { bestDist = d; idx = i; }
                        }
                    }
                }
            }
            if (idx < 0 || idx >= _guidedSlots.Count) return;
            _guidedIndex = idx;
            SyncActiveGuidedSlot();
            RefreshWorkbench();
        }

        private void HideHoverProximityDots(bool hideBlue = true)
        {
            for (int i = 0; i < _hoverProximityDots.Count; i++)
            {
                if (_hoverProximityDots[i].Rt != null && _hoverProximityDots[i].Rt.gameObject.activeSelf)
                    _hoverProximityDots[i].Rt.gameObject.SetActive(false);
            }
            if (hideBlue)
                HideCustomizerBlueDots();
        }

        private void HideCustomizerBlueDots()
        {
            for (int i = 0; i < _customizerBlueDots.Count; i++)
            {
                if (_customizerBlueDots[i].Rt != null && _customizerBlueDots[i].Rt.gameObject.activeSelf)
                    _customizerBlueDots[i].Rt.gameObject.SetActive(false);
            }
        }

        private static readonly Color DefaultSlotMarkerColor = new Color(1f, 0.90f, 0.35f, 1f);
        private static readonly Color DefaultDragMarkerColor = new Color(0.28f, 0.68f, 1f, 1f);
        private static Color _slotMarkerColor = DefaultSlotMarkerColor;
        private static Color _dragMarkerColor = DefaultDragMarkerColor;
        private static float _markerBaseSize = 15f;
        private static bool _markerPrefsLoaded;
        private bool _loadingTraderAssortments;

        private async void EnsureTraderAssortmentsLoadedAsync()
        {
            if (_loadingTraderAssortments) return;
            var eSession = CustomDragState.EftSession;
            var tSession = CustomDragState.TradingSession;
            var traders = tSession?.DisplayableTraders ?? eSession?.Traders;
            if (traders == null) return;

            var tasks = new List<System.Threading.Tasks.Task>();
            foreach (var tr in traders)
            {
                if (tr == null || tr.Id == FenceTraderId) continue;
                if (tr.Info != null && !tr.Info.Unlocked) continue;
                if (tr.CurrentAssortment != null) continue;
                var captured = tr;
                tasks.Add(((Func<System.Threading.Tasks.Task>)(async () =>
                {
                    try { await captured.RefreshAssortment(true, false); } catch { }
                }))());
            }
            if (tasks.Count == 0) return;

            _loadingTraderAssortments = true;
            try
            {
                await System.Threading.Tasks.Task.WhenAll(tasks);
            }
            catch { }
            finally { _loadingTraderAssortments = false; }

            if (this != null && gameObject.activeInHierarchy)
            {
                if (_editingWeapon != null)
                    RefreshWorkbench();
                else
                    RenderGuidedSlotMods();
            }
        }

        private static string? _markerPrefsProfileId;

        private static float GetDefaultMarkerSizeForResolution() => 15f;

        private static void LoadBuildMarkerPrefs()
        {
            string pid = CustomDragState.EftSession?.Profile?.Id ?? "default";
            if (_markerPrefsLoaded && _markerPrefsProfileId == pid) return;
            _markerPrefsLoaded = true;
            _markerPrefsProfileId = pid;

            string sizeKey = $"FastMenu_BuildMarkerSizeV4_{pid}";
            _markerBaseSize = PlayerPrefs.HasKey(sizeKey)
                ? Mathf.Clamp(PlayerPrefs.GetFloat(sizeKey, GetDefaultMarkerSizeForResolution()), 5f, 99f)
                : GetDefaultMarkerSizeForResolution();

            if (ColorUtility.TryParseHtmlString("#" + PlayerPrefs.GetString($"FastMenu_BuildSlotColor_{pid}", ""), out var sc))
                _slotMarkerColor = sc;
            if (ColorUtility.TryParseHtmlString("#" + PlayerPrefs.GetString($"FastMenu_BuildDragColor_{pid}", ""), out var dc))
                _dragMarkerColor = dc;
        }

        private static void SaveBuildMarkerPrefs()
        {
            string pid = _markerPrefsProfileId ?? CustomDragState.EftSession?.Profile?.Id ?? "default";
            PlayerPrefs.SetFloat($"FastMenu_BuildMarkerSizeV4_{pid}", _markerBaseSize);
            PlayerPrefs.SetString($"FastMenu_BuildSlotColor_{pid}", ColorUtility.ToHtmlStringRGB(_slotMarkerColor));
            PlayerPrefs.SetString($"FastMenu_BuildDragColor_{pid}", ColorUtility.ToHtmlStringRGB(_dragMarkerColor));
            PlayerPrefs.Save();
        }

        private void UpdateCustomizerBlueDots(Transform posObj, Camera cam, Rect rawRect, Vector2 mouseLocal, bool mouseInPreview, bool rotating)
        {
            if (FastMenuPlugin.EnableWeaponCustomizer == null || !FastMenuPlugin.EnableWeaponCustomizer.Value ||
                _editingWeapon == null || _previewRawRt == null)
            {
                HideCustomizerBlueDots();
                return;
            }

            const float maxDotDist = 165f;
            WeaponModOffsetDotHandler? activeDragHandler = null;
            int activeDragIdx = -1;
            for (int k = 0; k < _customizerBlueDots.Count; k++)
            {
                if (_customizerBlueDots[k].Handler != null && _customizerBlueDots[k].Handler.IsDragging)
                {
                    activeDragHandler = _customizerBlueDots[k].Handler;
                    activeDragIdx = k;
                    break;
                }
            }

            if (activeDragHandler != null)
            {
                for (int k = 0; k < _customizerBlueDots.Count; k++)
                {
                    var (dotRt, dotImg, _) = _customizerBlueDots[k];
                    if (dotRt == null) continue;
                    if (k == activeDragIdx && activeDragHandler.Bone != null)
                    {
                        var vp = cam.WorldToViewportPoint(activeDragHandler.Bone.position);
                        if (vp.z > 0.01f)
                        {
                            dotRt.anchoredPosition = new Vector2((vp.x - 0.5f) * rawRect.width, (vp.y - 0.5f) * rawRect.height) + new Vector2(10f, -10f);
                            dotRt.sizeDelta = new Vector2(_markerBaseSize, _markerBaseSize);
                            dotImg.color = new Color(0.40f, 0.85f, 1f, 1f);
                            dotImg.raycastTarget = true;
                            if (!dotRt.gameObject.activeSelf) dotRt.gameObject.SetActive(true);
                        }
                    }
                    else if (dotRt.gameObject.activeSelf)
                    {
                        dotRt.gameObject.SetActive(false);
                    }
                }
                return;
            }

            int used = 0;
            for (int i = 0; i < _guidedSlots.Count; i++)
            {
                var slot = _guidedSlots[i].Slot;
                if (slot?.ContainedItem == null) continue;
                if (!AttachmentOffsetStore.IsSlotMovable(_guidedSlots[i].Path, slot)) continue;

                var bone = FindBoneTransformBySlotPath(posObj, _guidedSlots[i].Path);
                if (bone == null) continue;
                var vp = cam.WorldToViewportPoint(bone.position);
                if (vp.z <= 0.01f) continue;

                Vector2 pt = new Vector2((vp.x - 0.5f) * rawRect.width, (vp.y - 0.5f) * rawRect.height) + new Vector2(10f, -10f);
                float d = mouseInPreview ? Vector2.Distance(mouseLocal, pt) : float.MaxValue;

                bool isDraggingThis = false;
                for (int k = 0; k < _customizerBlueDots.Count; k++)
                {
                    if (_customizerBlueDots[k].Handler != null && _customizerBlueDots[k].Handler.IsDragging &&
                        ReferenceEquals(_customizerBlueDots[k].Handler.ModItem, slot.ContainedItem))
                    {
                        isDraggingThis = true;
                        break;
                    }
                }

                if (isDraggingThis || (!rotating && d < maxDotDist))
                {
                    if (used >= _customizerBlueDots.Count)
                    {
                        var dotGo = FastMenuWidgets.CreateRect($"CustomizerBlueDot_{used}", _previewRawRt,
                            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0.28f, 0.68f, 1f, 0.9f));
                        var dImg = dotGo.GetComponent<Image>();
                        dImg.raycastTarget = true;
                        var dRt = dotGo.GetComponent<RectTransform>();
                        var handler = dotGo.AddComponent<WeaponModOffsetDotHandler>();
                        _customizerBlueDots.Add((dRt, dImg, handler));
                    }

                    var (dotRt, dotImg, h) = _customizerBlueDots[used++];
                    if (!dotRt.gameObject.activeSelf) dotRt.gameObject.SetActive(true);
                    dotRt.anchoredPosition = pt;
                    dotImg.raycastTarget = !rotating;

                    h.Weapon = _editingWeapon;
                    h.SlotPath = _guidedSlots[i].Path;
                    h.ModItem = slot.ContainedItem;
                    h.Bone = bone;
                    h.WeaponRoot = posObj;
                    h.Cam = cam;
                    h.OnStatusText = msg =>
                    {
                        if (_weaponHeader != null)
                            _weaponHeader.text = $"<color=#5CB8FF>{msg}</color>";
                    };
                    h.OnCommitAndRefreshIcon = () =>
                    {
                        if (_editingWeapon != null)
                            CustomDragState.InvalidateItemIcon(_editingWeapon);
                        CustomDragState.OnRefreshRequested?.Invoke();
                    };

                    if (isDraggingThis || d < 14f)
                    {
                        dotRt.sizeDelta = new Vector2(_markerBaseSize, _markerBaseSize);
                        dotImg.color = new Color(_dragMarkerColor.r, _dragMarkerColor.g, _dragMarkerColor.b, 1f);
                    }
                    else
                    {
                        float t = 1f - (d / maxDotDist);
                        float alpha = Mathf.Clamp01(t * t * 1.25f);
                        dotRt.sizeDelta = new Vector2(_markerBaseSize, _markerBaseSize);
                        dotImg.color = new Color(_dragMarkerColor.r, _dragMarkerColor.g, _dragMarkerColor.b, alpha);
                    }
                }
            }

            for (int i = used; i < _customizerBlueDots.Count; i++)
            {
                if (_customizerBlueDots[i].Rt != null && _customizerBlueDots[i].Rt.gameObject.activeSelf)
                    _customizerBlueDots[i].Rt.gameObject.SetActive(false);
            }
        }

        private void UpdateHoverSlotMarker()
        {
            if (_previewRawRt == null || _weaponPreview == null ||
                _weaponPreview.WeaponPreviewCamera == null || _editingWeapon == null)
            {
                if (_hoverSlotRoot != null && _hoverSlotRoot.activeSelf) _hoverSlotRoot.SetActive(false);
                HideHoverProximityDots();
                _hoveredGuidedSlotIdx = -1;
                return;
            }

            bool rotating = _isUserRotatingPreview;
            Vector2 mouseLocal = Vector2.zero;
            bool mouseInPreview = !rotating &&
                RectTransformUtility.RectangleContainsScreenPoint(_previewRawRt, Input.mousePosition, null) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_previewRawRt, Input.mousePosition, null, out mouseLocal);

            var posObj = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_positionedObject")?.GetValue(_weaponPreview) as Transform;
            if (posObj == null)
            {
                if (_hoverSlotRoot != null && _hoverSlotRoot.activeSelf) _hoverSlotRoot.SetActive(false);
                HideHoverProximityDots();
                _hoveredGuidedSlotIdx = -1;
                return;
            }

            var rawRect = _previewRawRt.rect;
            var cam = _weaponPreview.WeaponPreviewCamera;
            if (rawRect.height > 10f) cam.aspect = rawRect.width / rawRect.height;
            UpdateCustomizerBlueDots(posObj, cam, rawRect, mouseLocal, mouseInPreview, rotating);

            if (_showSlotLines || _hoverSlotRoot == null || _guidedSlots.Count == 0)
            {
                if (_hoverSlotRoot != null && _hoverSlotRoot.activeSelf) _hoverSlotRoot.SetActive(false);
                HideHoverProximityDots(hideBlue: false);
                _hoveredGuidedSlotIdx = -1;
                return;
            }

            int bestIdx = -1;
            float bestDist = 48f;
            const float maxDotDist = 165f; // ~3 slot distances
            Vector2 bestPos = Vector2.zero;
            int usedDots = 0;

            for (int i = 0; i < _guidedSlots.Count; i++)
            {
                var bone = FindBoneTransformBySlotPath(posObj, _guidedSlots[i].Path);
                if (bone == null) continue;
                var vp = cam.WorldToViewportPoint(bone.position);
                if (vp.z <= 0.01f) continue;

                Vector2 pt = new Vector2((vp.x - 0.5f) * rawRect.width, (vp.y - 0.5f) * rawRect.height);
                bool isActiveSlot = string.Equals(_guidedSlots[i].Path, _activeGuidedSlotPath, StringComparison.Ordinal);
                float d = mouseInPreview ? Vector2.Distance(mouseLocal, pt) : float.MaxValue;

                if (isActiveSlot || (!rotating && d < maxDotDist))
                {
                    if (usedDots >= _hoverProximityDots.Count)
                    {
                        var dotGo = FastMenuWidgets.CreateRect($"HoverProxDot_{usedDots}", _previewRawRt,
                            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), FastMenuWidgets.TextGold);
                        var dImg = dotGo.GetComponent<Image>();
                        dImg.raycastTarget = false;
                        var dRt = dotGo.GetComponent<RectTransform>();
                        _hoverProximityDots.Add((dRt, dImg));
                    }
                    var (dotRt, dotImg) = _hoverProximityDots[usedDots++];
                    if (!dotRt.gameObject.activeSelf) dotRt.gameObject.SetActive(true);
                    dotRt.anchoredPosition = pt;
                    if (isActiveSlot)
                    {
                        float blink = 0.25f + 0.75f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7.5f));
                        dotRt.sizeDelta = new Vector2(_markerBaseSize, _markerBaseSize);
                        dotImg.color = new Color(_slotMarkerColor.r, _slotMarkerColor.g, _slotMarkerColor.b, blink);
                    }
                    else
                    {
                        float t = 1f - (d / maxDotDist);
                        float alpha = Mathf.Clamp01(t * t * 1.25f);
                        dotRt.sizeDelta = new Vector2(_markerBaseSize, _markerBaseSize);
                        dotImg.color = new Color(_slotMarkerColor.r, _slotMarkerColor.g, _slotMarkerColor.b, alpha);
                    }
                }

                if (!rotating && d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                    bestPos = pt;
                }
            }

            for (int i = usedDots; i < _hoverProximityDots.Count; i++)
            {
                if (_hoverProximityDots[i].Rt != null && _hoverProximityDots[i].Rt.gameObject.activeSelf)
                    _hoverProximityDots[i].Rt.gameObject.SetActive(false);
            }

            if (bestIdx < 0)
            {
                if (_hoverSlotRoot.activeSelf) _hoverSlotRoot.SetActive(false);
                _hoveredGuidedSlotIdx = -1;
                return;
            }

            _hoveredGuidedSlotIdx = bestIdx;
            if (!_hoverSlotRoot.activeSelf) _hoverSlotRoot.SetActive(true);
            _hoverSlotRoot.transform.SetAsLastSibling();

            if (_hoverSquareRt != null)
            {
                _hoverSquareRt.anchoredPosition = bestPos;
                float scale = _markerBaseSize / 17f;
                _hoverSquareRt.sizeDelta = new Vector2(18f * scale, 18f * scale);
            }

            // Up-and-left callout box (flipped right/down only if near edge)
            float dx = (bestPos.x - 205f < -rawRect.width * 0.48f) ? 32f : -28f;
            float dy = (bestPos.y + 70f > rawRect.height * 0.48f) ? -28f : 26f;
            Vector2 calloutAnchor = bestPos + new Vector2(dx, dy);

            if (_hoverCalloutRt != null)
            {
                _hoverCalloutRt.pivot = new Vector2(dx < 0 ? 1f : 0f, dy > 0 ? 0f : 1f);
                _hoverCalloutRt.anchoredPosition = calloutAnchor;
            }
            if (_hoverLineRt != null)
            {
                Vector2 diff = calloutAnchor - bestPos;
                _hoverLineRt.anchoredPosition = (bestPos + calloutAnchor) * 0.5f;
                _hoverLineRt.sizeDelta = new Vector2(Mathf.Max(2f, diff.magnitude), 1.5f);
                _hoverLineRt.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg);
            }

            var slot = _guidedSlots[bestIdx].Slot;
            if (_hoverCalloutTitle != null)
                _hoverCalloutTitle.text = !string.IsNullOrEmpty(slot.Name) ? Loc.Key(slot.Name) : slot.ID;
            if (_hoverCalloutMod != null)
                _hoverCalloutMod.text = slot.ContainedItem != null
                    ? Loc.ItemShortName(slot.ContainedItem)
                    : Loc.T("Пусто (нажмите)", "Empty (click)");
        }

        private void TryInstallDraggedStashItemIntoBuild(Item dragged, Slot? preferredSlot = null)
        {
            if (_editingWeapon == null || dragged == null) return;
            CustomDragState.EndDrag();

            Slot? targetSlot = null;
            if (preferredSlot != null && CanInstallModOnWeapon(_editingWeapon, preferredSlot, dragged))
            {
                targetSlot = preferredSlot;
            }
            else
            {
                var allSlots = EnumerateSlotsInOrder(_editingWeapon).Where(x => IsGuidedSlotActionable(x.Slot)).Select(x => x.Slot).ToList();
                targetSlot = allSlots.FirstOrDefault(s => s.ContainedItem == null && CanInstallModOnWeapon(_editingWeapon, s, dragged))
                          ?? (_activeGuidedSlot != null && CanInstallModOnWeapon(_editingWeapon, _activeGuidedSlot, dragged) ? _activeGuidedSlot : null)
                          ?? allSlots.FirstOrDefault(s => CanInstallModOnWeapon(_editingWeapon, s, dragged));
            }

            if (targetSlot == null)
            {
                _weaponHeader.text = $"<color=#E05050>{Loc.T("Не подходит для этого оружия", "Not compatible with this weapon")}: {Loc.ItemShortName(dragged)}</color>";
                return;
            }

            var modClone = dragged.CloneItem();
            if (modClone == null) return;

            var prevItem = targetSlot.ContainedItem;
            if (prevItem != null) targetSlot.RemoveItemWithoutRestrictions();
            var addRes = targetSlot.Add(modClone, false, true);
            if (addRes.Failed)
            {
                if (prevItem != null) targetSlot.AddWithoutRestrictions(prevItem);
                _weaponHeader.text = $"<color=#E05050>{Loc.T("Несовместимо", "Incompatible")}: {Loc.ItemShortName(dragged)}</color>";
                return;
            }

            RefreshWorkbench();
        }

        private const string FenceTraderId = "579dc571d53a0658a154fbec";

        private static string GetCurrencySymbol(string curTpl) =>
            curTpl == "5696686a4bdc2da3298b456a" ? "$"
            : curTpl == "569668774bdc2da2298b4568" ? "€"
            : "₽";

        private (HashSet<string> StashTpls, Dictionary<string, (string TraderName, long Price, string CurSym)> TraderPrices) BuildModSourceSnapshot()
        {
            var stashTpls = new HashSet<string>();
            var stash = CustomDragState.InvController?.Inventory?.Stash;
            if (stash != null)
            {
                foreach (var it in stash.GetAllItems())
                {
                    if (it != null && !string.IsNullOrEmpty(it.StringTemplateId))
                        stashTpls.Add(it.StringTemplateId);
                }
            }

            var traderPrices = new Dictionary<string, (string TraderName, long Price, string CurSym)>();
            var traders = CustomDragState.TradingSession?.DisplayableTraders;
            if (traders != null)
            {
                foreach (var tr in traders)
                {
                    if (tr == null || tr.Id == FenceTraderId || (tr.Info != null && !tr.Info.Unlocked) || tr.CurrentAssortment == null) continue;
                    var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    if (grid == null) continue;
                    foreach (var kv in grid.ItemCollection)
                    {
                        var it = kv.Key;
                        if (it == null || (!it.UnlimitedCount && it.StackObjectsCount <= 0)) continue;
                        int reqLl = tr.CurrentAssortment.LoyalLevelItems != null && tr.CurrentAssortment.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                        if (reqLl > tr.LoyaltyLevel) continue;
                        var reqs = tr.CurrentAssortment.GetSchemeForItem(it);
                        if (reqs == null || reqs.Count == 0 || reqs[0].Count != 1) continue;
                        string cTpl = reqs[0][0]._tpl;
                        if (cTpl != "5449016a4bdc2d6f028b456f" && cTpl != "5696686a4bdc2da3298b456a" && cTpl != "569668774bdc2da2298b4568") continue;
                        long p = (long)Math.Ceiling(reqs[0][0].count);
                        string sym = GetCurrencySymbol(cTpl);
                        long sortRub = cTpl == "5696686a4bdc2da3298b456a" ? p * 140 : cTpl == "569668774bdc2da2298b4568" ? p * 153 : p;
                        string tplId = it.StringTemplateId;
                        if (!traderPrices.TryGetValue(tplId, out var cur) || sortRub < (cur.CurSym == "$" ? cur.Price * 140 : cur.CurSym == "€" ? cur.Price * 153 : cur.Price))
                            traderPrices[tplId] = (Loc.TraderName(tr), p, sym);
                    }
                }
            }
            return (stashTpls, traderPrices);
        }

        private (string Label, Color Border, bool Available, string? LockReason) GetModSourceInfoDetailed(Item modItem,
            HashSet<string>? stashTpls = null, Dictionary<string, (string TraderName, long Price, string CurSym)>? traderPrices = null)
        {
            string tplId = modItem.StringTemplateId;
            var (lbl, col, avail) = GetModSourceInfo(tplId, stashTpls, traderPrices);
            if (avail) return (lbl, col, true, null);

            string reason = BuildUnavailableModReason(modItem);
            return (reason, new Color(0.85f, 0.32f, 0.28f, 0.90f), false, reason);
        }

        private static string BuildUnavailableModReason(Item modItem)
        {
            string tplId = modItem.StringTemplateId;
            var eSession = CustomDragState.EftSession;
            var tSession = CustomDragState.TradingSession;
            int minRfLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            bool rfUnlocked = eSession?.RagFair != null && eSession.RagFair.Available &&
                              (eSession.Profile?.Info?.Level ?? 1) >= minRfLv;
            bool canSellRf = (modItem.Template?.CanSellOnRagfair ?? true) && !modItem.CanBeRagfairForbidden;

            var traders = tSession?.DisplayableTraders ?? eSession?.Traders;
            string? bestTrLock = null;
            if (traders != null)
            {
                foreach (var tr in traders)
                {
                    if (tr == null || tr.Id == FenceTraderId) continue;
                    var assort = tr.CurrentAssortment;
                    var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    if (assort == null || grid == null) continue;
                    foreach (var kv in grid.ItemCollection)
                    {
                        var it = kv.Key;
                        if (it == null || it.StringTemplateId != tplId) continue;
                        if (tr.Info != null && !tr.Info.Unlocked)
                        {
                            bestTrLock ??= Loc.T($"{Loc.TraderName(tr)} закрыт", $"{Loc.TraderName(tr)} locked");
                            continue;
                        }
                        int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                        if (reqLl > tr.LoyaltyLevel)
                        {
                            bestTrLock ??= Loc.T($"{Loc.TraderName(tr)} УР.{reqLl}", $"{Loc.TraderName(tr)} LL{reqLl}");
                            continue;
                        }
                        if (!it.UnlimitedCount && it.StackObjectsCount <= 0)
                        {
                            bestTrLock ??= Loc.T($"Раскуплено ({Loc.TraderName(tr)})", $"Out of stock ({Loc.TraderName(tr)})");
                            continue;
                        }
                        if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent >= it.BuyRestrictionMax)
                        {
                            bestTrLock ??= Loc.T($"Лимит ({Loc.TraderName(tr)})", $"Limit ({Loc.TraderName(tr)})");
                            continue;
                        }
                        var sch = assort.GetSchemeForItem(it);
                        if (sch != null && sch.Count > 0 && sch[0].Count > 0)
                        {
                            bestTrLock ??= Loc.T($"Только бартер ({Loc.TraderName(tr)})", $"Barter only ({Loc.TraderName(tr)})");
                        }
                    }
                }
            }

            if (!canSellRf)
                return bestTrLock != null ? $"{bestTrLock} | {Loc.T("Запрет барахолки", "Flea banned")}" : Loc.T("Нет у торг. | Запрет барахолки", "Not at traders | Flea banned");
            if (!rfUnlocked)
                return bestTrLock != null ? $"{bestTrLock} | {Loc.T($"Барах. с {minRfLv} ур.", $"Flea at lv {minRfLv}")}" : Loc.T($"Нет у торг. | Барах. с {minRfLv} ур.", $"Not at traders | Flea at lv {minRfLv}");
            return bestTrLock != null ? $"{bestTrLock} | {Loc.T("Нет на барахолке", "Not on Flea")}" : Loc.T("Нет у торг. и на барахолке", "Not at traders or Flea");
        }

        private (string Label, Color Color, bool Available) GetModSourceInfo(
            string tplId,
            HashSet<string>? stashTpls = null, Dictionary<string, (string TraderName, long Price, string CurSym)>? traderPrices = null)
        {
            if (stashTpls != null)
            {
                if (stashTpls.Contains(tplId))
                    return (Loc.T("В схроне", "In stash"), FastMenuWidgets.TextGreen, true);
            }
            else
            {
                var stash = CustomDragState.InvController?.Inventory?.Stash;
                if (stash != null && stash.GetAllItems().Any(i => i != null && i.StringTemplateId == tplId))
                    return (Loc.T("В схроне", "In stash"), FastMenuWidgets.TextGreen, true);
            }

            if (traderPrices != null)
            {
                if (traderPrices.TryGetValue(tplId, out var best))
                    return ($"{best.TraderName} • {best.Price:N0} {best.CurSym}", FastMenuWidgets.TextGold, true);
            }
            else
            {
                var traders = CustomDragState.TradingSession?.DisplayableTraders;
                long bestSortRub = long.MaxValue;
                long bestTraderPrice = 0;
                string bestSym = "₽";
                string? bestTraderName = null;
                if (traders != null)
                {
                    foreach (var tr in traders)
                    {
                        if (tr == null || tr.Id == FenceTraderId || (tr.Info != null && !tr.Info.Unlocked) || tr.CurrentAssortment == null) continue;
                        var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                        if (grid == null) continue;
                        foreach (var kv in grid.ItemCollection)
                        {
                            var it = kv.Key;
                            if (it == null || it.StringTemplateId != tplId) continue;
                            if (!it.UnlimitedCount && it.StackObjectsCount <= 0) continue;
                            int reqLl = tr.CurrentAssortment.LoyalLevelItems != null && tr.CurrentAssortment.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                            if (reqLl > tr.LoyaltyLevel) continue;
                            var reqs = tr.CurrentAssortment.GetSchemeForItem(it);
                            if (reqs == null || reqs.Count == 0 || reqs[0].Count != 1) continue;
                            string cTpl = reqs[0][0]._tpl;
                            if (cTpl != "5449016a4bdc2d6f028b456f" && cTpl != "5696686a4bdc2da3298b456a" && cTpl != "569668774bdc2da2298b4568") continue;
                            long p = (long)Math.Ceiling(reqs[0][0].count);
                            long sortRub = cTpl == "5696686a4bdc2da3298b456a" ? p * 140 : cTpl == "569668774bdc2da2298b4568" ? p * 153 : p;
                            if (sortRub < bestSortRub)
                            {
                                bestSortRub = sortRub;
                                bestTraderPrice = p;
                                bestSym = GetCurrencySymbol(cTpl);
                                bestTraderName = Loc.TraderName(tr);
                            }
                        }
                    }
                }
                if (bestTraderName != null)
                    return ($"{bestTraderName} • {bestTraderPrice:N0} {bestSym}", FastMenuWidgets.TextGold, true);
            }

            var session = CustomDragState.EftSession;
            bool ragfairUnlocked = session?.RagFair != null &&
                (session.Profile?.Info?.Level ?? 1) >= EFT.UI.Ragfair.RagFair.Settings.minUserLevel;
            if (ragfairUnlocked && _ragfairPriceCache.TryGetValue(tplId, out long rfPrice) && rfPrice > 0)
                return ($"{Loc.Eft("Player")} • {rfPrice:N0} ₽", FastMenuWidgets.TextBeige, true);

            return (Loc.Eft("Taskbar/Unavailable"), new Color(0.35f, 0.35f, 0.37f, 0.8f), false);
        }

        private async void QueryMissingRagfairPricesAsync(List<string> tplIds)
        {
            var session = CustomDragState.EftSession;
            if (session?.RagFair == null || tplIds.Count == 0) return;
            bool ragfairUnlocked = (session.Profile?.Info?.Level ?? 1) >= EFT.UI.Ragfair.RagFair.Settings.minUserLevel;
            if (!ragfairUnlocked) return;

            bool anyNew = false;
            foreach (var tplId in tplIds)
            {
                if (!_ragfairQueriedTpls.Add(tplId)) continue;
                try
                {
                    var res = await session.GetOffers(0, 15, 5, false, 1, 0, 0, 0, 0, 0, 100, false, false, 0, false,
                        "", "", "", new Dictionary<string, int> { [tplId] = 1 }, 1, false);
                    if (!res.Succeed || res.Value?.offers == null || res.Value.offers.Length == 0)
                    {
                        res = await session.GetOffers(0, 15, 5, false, 1, 0, 0, 0, 0, 0, 100, false, false, 0, false,
                            tplId, "", "", new Dictionary<string, int>(), 0, false);
                    }
                    if (res.Succeed && res.Value?.offers != null)
                    {
                        var cheapest = res.Value.offers
                            .Where(o => o != null && !o.Locked && !o.NotAvailable && o.CanBeBought && o.CurrentItemCount > 0 && o.OnlyMoney)
                            .OrderBy(o => o.RequirementsCost)
                            .FirstOrDefault();
                        if (cheapest != null)
                        {
                            _ragfairPriceCache[tplId] = cheapest.RequirementsCost;
                            anyNew = true;
                        }
                    }
                }
                catch { }
            }
            if (anyNew && this != null && gameObject.activeInHierarchy)
                RenderGuidedSlotMods();
        }

        private void RenderGuidedSlotMods()
        {
            if (_guidedModsContent == null || _editingWeapon == null) return;
            for (int i = _guidedModsContent.childCount - 1; i >= 0; i--)
                Destroy(_guidedModsContent.GetChild(i).gameObject);

            if (_activeGuidedSlot == null)
            {
                if (_guidedSlotTitle != null)
                    _guidedSlotTitle.text = Loc.T("ВСЕ СЛОТЫ ПРОЙДЕНЫ — нажмите «◄ НАЗАД» для правки или «КУПИТЬ ПРЕДМЕТ»", "ALL SLOTS COMPLETE — click \"◄ BACK\" to edit or \"ASSEMBLE / BUY\"");
                return;
            }

            string slotName = !string.IsNullOrEmpty(_activeGuidedSlot.Name) ? Loc.Key(_activeGuidedSlot.Name) : _activeGuidedSlot.ID;
            string curModNote = _activeGuidedSlot.ContainedItem != null
                ? Loc.T($"  [Установлено: {Loc.ItemShortName(_activeGuidedSlot.ContainedItem)}]", $"  [Installed: {Loc.ItemShortName(_activeGuidedSlot.ContainedItem)}]")
                : "";
            if (_guidedSlotTitle != null)
                _guidedSlotTitle.text = Loc.T($"ДОСТУПНЫЕ ДЕТАЛИ ДЛЯ СЛОТА: {slotName}{curModNote}", $"AVAILABLE PARTS FOR SLOT: {slotName}{curModNote}");

            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (factory == null) return;

            var filterIds = (_activeGuidedSlot.Filters ?? Array.Empty<ItemFilter>())
                .SelectMany(f => f.Filter ?? Array.Empty<MongoID>())
                .Distinct().Take(80).ToList();

            var prevInstalled = _activeGuidedSlot.ContainedItem;

            var availableMods = new List<(Item Mod, string Label, Color Border)>();
            var unavailableMods = new List<(Item Mod, string Label, Color Border)>();
            var toQueryRagfair = new List<string>();

            var (stashTpls, traderPrices) = BuildModSourceSnapshot();
            foreach (var modTpl in filterIds)
            {
                var modItem = factory.CreateItem(MongoID.Generate(), modTpl, null);
                if (modItem == null) continue;
                if (!CanInstallModOnWeapon(_editingWeapon, _activeGuidedSlot, modItem)) continue;

                var (lbl, col, avail, unavailReason) = GetModSourceInfoDetailed(modItem, stashTpls, traderPrices);
                if (avail)
                    availableMods.Add((modItem, lbl, col));
                else
                {
                    if (!_ragfairQueriedTpls.Contains(modTpl))
                        toQueryRagfair.Add(modTpl);
                    unavailableMods.Add((modItem, unavailReason ?? lbl, col));
                }
            }

            if (toQueryRagfair.Count > 0)
                QueryMissingRagfairPricesAsync(toQueryRagfair.Take(8).ToList());

            var combined = new List<(Item Mod, string Label, Color Border, bool Avail)>();
            foreach (var a in availableMods) combined.Add((a.Mod, a.Label, a.Border, true));
            if (_showUnavailableMods)
                foreach (var u in unavailableMods) combined.Add((u.Mod, u.Label, u.Border, false));

            FastMenuWidgets.ComputeFullWidthGridMetrics(_guidedModsContent, CustomDragState.CurrentStashCellSize, 12, out int mCols, out float mCell, out float mViewW);
            var packedMods = FastMenuWidgets.PackItemsTight(combined, x => x.Mod, mCols, out _);
            int actualRows = packedMods.Count == 0 ? 0 : packedMods.Max(p => p.Y + p.H);
            float contentH = actualRows * mCell;
            _guidedModsContent.sizeDelta = new Vector2(mViewW, contentH);
            if (_guidedModsScroll != null)
            {
                _guidedModsScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
                float vpH = _guidedModsScroll.viewport != null
                    ? _guidedModsScroll.viewport.rect.height
                    : ((RectTransform)_guidedModsScroll.transform).rect.height;
                bool needsScroll = vpH > 1f && contentH > vpH + 1f;
                _guidedModsScroll.vertical = needsScroll;
                if (!needsScroll) _guidedModsScroll.verticalNormalizedPosition = 1f;
                if (_guidedModsScroll.verticalScrollbar != null)
                    _guidedModsScroll.verticalScrollbar.gameObject.SetActive(needsScroll);
            }

            foreach (var p in packedMods)
            {
                var capturedMod = p.Entry.Mod;
                bool isEquippedNow = prevInstalled != null && prevInstalled.StringTemplateId == capturedMod.StringTemplateId;
                string lbl = isEquippedNow ? Loc.T("УСТАНОВЛЕНО", "INSTALLED") : p.Entry.Label;
                Color brd = isEquippedNow ? FastMenuWidgets.TextGold : p.Entry.Border;
                var tile = FastMenuWidgets.SpawnStashStyleTile(_guidedModsContent, capturedMod, p.X, p.Y, p.W, p.H, mCell, _font,
                    lbl, brd, p.Entry.Avail ? () =>
                    {
                        if (_activeGuidedSlot == null || _editingWeapon == null) return;
                        if (!CanInstallModOnWeapon(_editingWeapon, _activeGuidedSlot, capturedMod))
                        {
                            _weaponHeader.text = $"<color=#E05050>{Loc.T("Конфликт модификаций", "Mod conflict")}: {capturedMod.LocalizedShortName()}</color>";
                            return;
                        }
                        var prevItem = _activeGuidedSlot.ContainedItem;
                        if (prevItem != null) _activeGuidedSlot.RemoveItemWithoutRestrictions();
                        var addRes = _activeGuidedSlot.Add(capturedMod, false, true);
                        if (addRes.Failed)
                        {
                            if (prevItem != null) _activeGuidedSlot.AddWithoutRestrictions(prevItem);
                            _weaponHeader.text = $"<color=#E05050>{Loc.T("Несовместимо", "Incompatible")}: {capturedMod.LocalizedShortName()}</color>";
                            return;
                        }
                        if (_autoStepEnabled) AdvanceToNextGuidedSlot();
                        RefreshWorkbench();
                    } : null);

                if (!p.Entry.Avail)
                {
                    var bgImg = tile.GetComponent<Image>();
                    if (bgImg != null) bgImg.color = new Color(0.10f, 0.10f, 0.11f, 0.72f);
                    var icTr = tile.transform.Find("Icon");
                    if (icTr != null && icTr.TryGetComponent<Image>(out var icImg))
                        icImg.color = new Color(0.45f, 0.45f, 0.45f, 0.50f);
                }

                var hover = tile.AddComponent<RagfairOfferHover>();
                hover.Item = capturedMod;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
                hover.DisableContextMenu = true;
                hover.ExtraText = BuildModStatsTooltip(capturedMod, prevInstalled);

                var rClick = tile.AddComponent<BuildModRightClickMenu>();
                rClick.GetItem = () => capturedMod;
                rClick.CanvasRoot = transform.root;
                rClick.Font = _font;
            }

            if (_guidedModsScroll != null)
                _guidedModsScroll.verticalNormalizedPosition = 1f;
        }

        private sealed class BuildModRightClickMenu : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler
        {
            public Func<Item?>? GetItem;
            public Transform? CanvasRoot;
            public TMP_FontAsset? Font;

            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData eventData)
            {
                var target = GetItem?.Invoke();
                if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right &&
                    target != null && CanvasRoot != null && CustomDragState.InvController != null)
                {
                    FastMenuWidgets.HideTooltip();
                    FastMenuWidgets.ShowItemContextMenu(CanvasRoot, Font, CustomDragState.InvController, target, eventData.position, false, hideManageOptions: true);
                }
            }
        }

        private bool ValidateWeaponBuildPurchase(Weapon weapon, out long needRub, out long needUsd, out long needEur, out string lockReason)
        {
            needRub = 0;
            needUsd = 0;
            needEur = 0;
            lockReason = "";
            var eSession = CustomDragState.EftSession;
            var tSession = CustomDragState.TradingSession;
            var invCtrl = CustomDragState.InvController;
            var stash = invCtrl?.Inventory?.Stash;
            if (eSession?.Profile?.Info == null || stash == null) return true;

            var sz = weapon.CalculateCellSize();
            bool hasStashSpace = stash.Grid != null && stash.Grid.FindFreeSpace(weapon) != null;
            if (!hasStashSpace)
            {
                bool hasReceiverInStash = stash.GetAllItems().Any(i => i != null && i != stash && i.StringTemplateId == weapon.StringTemplateId);
                if (!hasReceiverInStash)
                {
                    lockReason = Loc.T($"Нет места в схроне ({sz.X}x{sz.Y})", $"No space in stash ({sz.X}x{sz.Y})");
                    return false;
                }
            }

            int minRfLevel = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            bool ragfairUnlocked = eSession.RagFair != null && eSession.RagFair.Available &&
                eSession.Profile.Info.Level >= minRfLevel;

            var stashCounts = new Dictionary<string, int>();
            long stashRub = 0, stashUsd = 0, stashEur = 0;
            foreach (var it in stash.GetAllItems())
            {
                if (it == null || it == stash) continue;
                stashCounts[it.StringTemplateId] = stashCounts.TryGetValue(it.StringTemplateId, out int c) ? c + it.StackObjectsCount : it.StackObjectsCount;
                if (it is Money)
                {
                    if (it.StringTemplateId == "5449016a4bdc2d6f028b456f") stashRub += it.StackObjectsCount;
                    else if (it.StringTemplateId == "5696686a4bdc2da3298b456a") stashUsd += it.StackObjectsCount;
                    else if (it.StringTemplateId == "569668774bdc2da2298b4568") stashEur += it.StackObjectsCount;
                }
            }

            // Best trader offer per template: (RubEqPrice, MaxBuyable, CurrencyTpl, RawUnitPrice, LockedReasonIfAny)
            var traderOffers = new Dictionary<string, (long RubEq, int MaxQty, string CurTpl, long UnitPrice)>();
            var lockedTraderReasons = new Dictionary<string, string>();
            var traders = tSession?.DisplayableTraders ?? eSession.Traders;
            if (traders != null)
            {
                foreach (var tr in traders)
                {
                    if (tr == null || tr.Id == FenceTraderId) continue;
                    bool trUnlocked = tr.Info == null || tr.Info.Unlocked;
                    var assort = tr.CurrentAssortment;
                    var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    if (assort == null || grid == null) continue;
                    foreach (var kv in grid.ItemCollection)
                    {
                        var it = kv.Key;
                        if (it == null) continue;
                        string tpl = it.StringTemplateId;
                        if (!trUnlocked)
                        {
                            lockedTraderReasons[tpl] = Loc.T($"закрыт торговец {Loc.TraderName(tr)}", $"trader {Loc.TraderName(tr)} locked");
                            continue;
                        }
                        int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                        if (reqLl > tr.LoyaltyLevel)
                        {
                            lockedTraderReasons[tpl] = Loc.T($"{Loc.TraderName(tr)} УР.{reqLl} (сейчас {tr.LoyaltyLevel})", $"{Loc.TraderName(tr)} LL{reqLl} (current {tr.LoyaltyLevel})");
                            continue;
                        }
                        int stock = it.UnlimitedCount ? int.MaxValue : Math.Max(0, it.StackObjectsCount);
                        int remLimit = it.BuyRestrictionMax > 0 ? Math.Max(0, it.BuyRestrictionMax - it.BuyRestrictionCurrent) : int.MaxValue;
                        int availQty = Math.Min(stock, remLimit);
                        if (availQty <= 0)
                        {
                            lockedTraderReasons[tpl] = remLimit <= 0
                                ? Loc.T($"исчерпан лимит у {Loc.TraderName(tr)}", $"limit reached at {Loc.TraderName(tr)}")
                                : Loc.T($"раскуплено у {Loc.TraderName(tr)}", $"out of stock at {Loc.TraderName(tr)}");
                            continue;
                        }
                        var scheme = assort.GetSchemeForItem(it);
                        if (scheme == null || scheme.Count == 0 || scheme[0].Count == 0) continue;
                        string curTpl = scheme[0][0]._tpl;
                        bool isMoney = scheme[0].Count == 1 &&
                            (curTpl == "5449016a4bdc2d6f028b456f" || curTpl == "5696686a4bdc2da3298b456a" || curTpl == "569668774bdc2da2298b4568");
                        if (!isMoney)
                        {
                            bool canAffordBarter = scheme[0].All(r => stashCounts.TryGetValue(r._tpl, out int h) && h >= Math.Max(1, (int)Math.Ceiling(r.count)));
                            if (!canAffordBarter)
                            {
                                if (!lockedTraderReasons.ContainsKey(tpl))
                                    lockedTraderReasons[tpl] = Loc.T($"нужен бартер у {Loc.TraderName(tr)}", $"barter required at {Loc.TraderName(tr)}");
                                continue;
                            }
                            if (!traderOffers.ContainsKey(tpl))
                                traderOffers[tpl] = (0, availQty, "", 0);
                            continue;
                        }
                        long rawPrice = (long)Math.Ceiling(scheme[0][0].count);
                        long mult = curTpl == "5696686a4bdc2da3298b456a" ? 140 : curTpl == "569668774bdc2da2298b4568" ? 153 : 1;
                        long rubEq = rawPrice * mult;
                        if (!traderOffers.TryGetValue(tpl, out var best) || rubEq < best.RubEq)
                            traderOffers[tpl] = (rubEq, availQty, curTpl, rawPrice);
                    }
                }
            }

            var neededByTpl = new Dictionary<string, (Item Sample, int Count)>();
            foreach (var part in weapon.GetAllItems())
            {
                if (part == null || part is Ammo) continue;
                if (neededByTpl.TryGetValue(part.StringTemplateId, out var cur))
                    neededByTpl[part.StringTemplateId] = (cur.Sample, cur.Count + 1);
                else
                    neededByTpl[part.StringTemplateId] = (part, 1);
            }

            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            foreach (var kv in neededByTpl)
            {
                string tpl = kv.Key;
                var sample = kv.Value.Sample;
                int haveInStash = stashCounts.TryGetValue(tpl, out int sc) ? sc : 0;
                int missing = kv.Value.Count - haveInStash;
                if (missing <= 0) continue;

                string pName = Loc.ItemShortName(sample);
                if (traderOffers.TryGetValue(tpl, out var trOff) && trOff.MaxQty >= missing)
                {
                    if (trOff.CurTpl == "5449016a4bdc2d6f028b456f") needRub += trOff.UnitPrice * missing;
                    else if (trOff.CurTpl == "5696686a4bdc2da3298b456a") needUsd += trOff.UnitPrice * missing;
                    else if (trOff.CurTpl == "569668774bdc2da2298b4568") needEur += trOff.UnitPrice * missing;
                    continue;
                }

                if (!ragfairUnlocked)
                {
                    if (lockedTraderReasons.TryGetValue(tpl, out string whyTr))
                        lockReason = Loc.T($"«{pName}»: {whyTr} (Барахолка с {minRfLevel} ур.)", $"\"{pName}\": {whyTr} (Flea Market at lv {minRfLevel})");
                    else
                        lockReason = Loc.T($"«{pName}»: нет у торговцев (Барахолка с {minRfLevel} ур.)", $"\"{pName}\": not at traders (Flea Market at lv {minRfLevel})");
                    return false;
                }

                if (_ragfairQueriedTpls.Contains(tpl) && !_ragfairPriceCache.ContainsKey(tpl))
                {
                    if (lockedTraderReasons.TryGetValue(tpl, out string whyTr))
                        lockReason = Loc.T($"«{pName}»: {whyTr} и нет предложений на Барахолке", $"\"{pName}\": {whyTr} and no Flea offers");
                    else
                        lockReason = Loc.T($"«{pName}»: нет предложений на Барахолке", $"\"{pName}\": no Flea offers");
                    return false;
                }

                long rfEst = _ragfairPriceCache.TryGetValue(tpl, out long cachedRf) && cachedRf > 0
                    ? cachedRf
                    : (long)Math.Round(Math.Max(hb != null ? hb.GetBasePrice(sample.TemplateId) : 0, sample.Template?.CreditsPrice ?? 0));
                needRub += rfEst * missing;
            }

            var shortCurrencies = new List<string>();
            if (needRub > stashRub) shortCurrencies.Add(Loc.T($"{needRub:N0} ₽ (в схроне {stashRub:N0} ₽)", $"{needRub:N0} ₽ (in stash {stashRub:N0} ₽)"));
            if (needUsd > stashUsd) shortCurrencies.Add(Loc.T($"{needUsd:N0} $ (в схроне {stashUsd:N0} $)", $"{needUsd:N0} $ (in stash {stashUsd:N0} $)"));
            if (needEur > stashEur) shortCurrencies.Add(Loc.T($"{needEur:N0} € (в схроне {stashEur:N0} €)", $"{needEur:N0} € (in stash {stashEur:N0} €)"));
            if (shortCurrencies.Count > 0)
            {
                lockReason = Loc.T($"Не хватает средств: {string.Join("; ", shortCurrencies)}", $"Not enough funds: {string.Join("; ", shortCurrencies)}");
                return false;
            }

            return true;
        }

        private static long CalculateWeaponPrice(Weapon? weapon)
        {
            if (weapon == null) return 0;
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            long total = 0;
            foreach (var it in weapon.GetAllItems())
            {
                if (it == null) continue;
                double price = hb != null ? hb.GetBasePrice(it.TemplateId) : 0;
                if (price <= 0 && it.Template != null) price = it.Template.CreditsPrice;
                total += (long)Math.Round(Math.Max(0, price));
            }
            return total;
        }

        private void BuyBuildWeaponToStash(Weapon weapon, int targetX, int targetY, ItemRotation rot)
        {
            CustomDragState.EndDrag();
            var invController = CustomDragState.InvController;
            var session = CustomDragState.EftSession;
            var stash = invController?.Inventory?.Stash;
            var stashGrid = stash?.Grid;
            if (invController == null || session == null || stash == null || stashGrid == null || weapon == null) return;

            if (targetX >= 0 && targetY >= 0 && !stashGrid.HasFreeSpace(weapon, new LocationInGrid(targetX, targetY, rot)))
            {
                _weaponHeader.text = Loc.T("Нет места в выбранной ячейке схрона", "No space in selected stash cell");
                return;
            }

            var allParts = weapon.GetAllItems().Where(x => x != null && !(x is Ammo)).ToList();
            var neededTplCounts = new Dictionary<string, int>();
            foreach (var p in allParts)
                neededTplCounts[p.StringTemplateId] = neededTplCounts.TryGetValue(p.StringTemplateId, out int c) ? c + 1 : 1;

            var canvasRoot = GetComponentInParent<Canvas>()?.transform ?? transform;
            CustomMissingBuyWindow.Open(
                Loc.T($"СБОРКА: {Loc.ItemShortName(weapon)}", $"BUILD: {Loc.ItemShortName(weapon)}"),
                neededTplCounts.Select(kv => (kv.Key, kv.Value)),
                invController,
                canvasRoot,
                _font,
                boughtByTpl => AssembleBoughtBuildAsync(weapon, boughtByTpl, targetX, targetY, rot),
                actionLabel: Loc.T("СОБРАТЬ", "ASSEMBLE"));
        }

        private async System.Threading.Tasks.Task AssembleBoughtBuildAsync(
            Weapon weapon, Dictionary<string, List<Item>> boughtByTpl, int targetX, int targetY, ItemRotation rot)
        {
            var invController = CustomDragState.InvController;
            var session = CustomDragState.EftSession;
            var stash = invController?.Inventory?.Stash;
            var stashGrid = stash?.Grid;
            if (invController == null || session == null || stash == null || stashGrid == null || weapon == null) return;

            LocationInGrid? FindTopStashOrSortingLocation(Item item, out EFT.InventoryLogic.Grid? targetGrid)
            {
                var loc = stashGrid.FindFreeSpace(item);
                if (loc != null) { targetGrid = stashGrid; return loc; }
                var sortGrid = invController.Inventory?.SortingTable?.Grid;
                if (sortGrid != null)
                {
                    loc = sortGrid.FindFreeSpace(item);
                    if (loc != null) { targetGrid = sortGrid; return loc; }
                }
                targetGrid = null;
                return null;
            }

            var usedIds = new HashSet<string>();
            var detachedFromRootIds = new HashSet<string>();
            async System.Threading.Tasks.Task DetachSubModsToStashAsync(Item item, bool isRootDetach = false)
            {
                if (item is not CompoundItem ci || ci.Slots == null) return;
                foreach (var sl in ci.Slots)
                {
                    if (sl == null || sl.Locked || sl.ContainedItem == null) continue;
                    var sub = sl.ContainedItem;
                    if (isRootDetach) detachedFromRootIds.Add(sub.Id);
                    await DetachSubModsToStashAsync(sub, isRootDetach);
                    var freeLoc = FindTopStashOrSortingLocation(sub, out var targetGrid);
                    if (freeLoc != null && targetGrid != null)
                    {
                        var mvSub = ItemManipulator.Move(sub, targetGrid.CreateItemAddress(freeLoc!), invController, true);
                        if (mvSub.Succeeded) await invController.TryRunNetworkTransaction(mvSub, null);
                    }
                }
            }

            async System.Threading.Tasks.Task<Item?> TakePartAsync(string tplId)
            {
                if (boughtByTpl.TryGetValue(tplId, out var bList))
                {
                    var found = bList.FirstOrDefault(x => x != null && !usedIds.Contains(x.Id));
                    if (found != null)
                    {
                        usedIds.Add(found.Id);
                        return found;
                    }
                }
                var fromRoot = stash.GetAllItems().FirstOrDefault(x => x != null && detachedFromRootIds.Contains(x.Id) && x.StringTemplateId == tplId && !usedIds.Contains(x.Id));
                if (fromRoot != null)
                {
                    usedIds.Add(fromRoot.Id);
                    await DetachSubModsToStashAsync(fromRoot);
                }
                return fromRoot;
            }

            System.Threading.Tasks.Task<Item?> BuySinglePartAsync(string tplId) => TakePartAsync(tplId);

            CustomDragState.SuppressCharRefresh = true;
            _weaponHeader.text = Loc.T("Сборка оружия...", "Assembling weapon...");
            try
            {
                await session.FlushOperationQueue();
                var boughtRoot = await BuySinglePartAsync(weapon.StringTemplateId) as Weapon;
                if (boughtRoot == null)
                {
                    _weaponHeader.text = Loc.T($"Не хватает основы оружия: {weapon.LocalizedShortName()}", $"Missing weapon base: {weapon.LocalizedShortName()}");
                    FastMenuUI.ShowBottomRightToast(Loc.T($"Сборка невозможна: не хватает {weapon.LocalizedShortName()}", $"Cannot assemble: missing {weapon.LocalizedShortName()}"));
                    return;
                }

                // Запоминаем исходное место в схроне, если оружие лежало там
                EFT.InventoryLogic.Grid? origGrid = null;
                LocationInGrid? origLoc = null;
                if (boughtRoot.Parent?.Container is EFT.InventoryLogic.Grid g0 && g0 == stashGrid)
                {
                    origGrid = g0;
                    origLoc = stashGrid.GetItemLocation(boughtRoot);
                }

                // Собираем оружие в сортировочном столе, чтобы хватало места вправо и вниз
                var sortGrid = invController.Inventory?.SortingTable?.Grid;
                if (sortGrid != null && boughtRoot.Parent?.Container != sortGrid)
                {
                    var sortLoc = sortGrid.FindFreeSpace(boughtRoot);
                    if (sortLoc != null)
                    {
                        var mvSort = ItemManipulator.Move(boughtRoot, sortGrid.CreateItemAddress(sortLoc), invController, true);
                        if (mvSort.Succeeded) await invController.TryRunNetworkTransaction(mvSort, null);
                    }
                }

                // Полностью разбираем купленное/взятое оружие до основания, чтобы штатные детали (целик и т.п.) не мешали новым модам
                await DetachSubModsToStashAsync(boughtRoot, isRootDetach: true);

                // Recursively match/install all mods with retry passes for slot dependencies (barrel -> gas_block -> handguard)
                var boughtModCache = new Dictionary<string, List<Item>>();
                async System.Threading.Tasks.Task<bool> AssembleSlotsPassAsync(CompoundItem templateParent, CompoundItem boughtParent)
                {
                    bool anyChanged = false;
                    if (templateParent.Slots == null || boughtParent.Slots == null) return false;
                    foreach (var tplSlot in templateParent.Slots)
                    {
                        if (tplSlot?.ContainedItem == null || tplSlot.ContainedItem is Ammo) continue;
                        var boughtSlot = boughtParent.Slots.FirstOrDefault(s => s != null && s.ID == tplSlot.ID);
                        if (boughtSlot == null) continue;

                        if (boughtSlot.ContainedItem != null && boughtSlot.ContainedItem.StringTemplateId == tplSlot.ContainedItem.StringTemplateId)
                        {
                            if (tplSlot.ContainedItem is CompoundItem subTpl && boughtSlot.ContainedItem is CompoundItem subBought)
                                if (await AssembleSlotsPassAsync(subTpl, subBought)) anyChanged = true;
                            continue;
                        }

                        if (boughtSlot.ContainedItem != null)
                        {
                            var oldMod = boughtSlot.ContainedItem;
                            var oldLoc = FindTopStashOrSortingLocation(oldMod, out var oldTargetGrid);
                            if (oldLoc != null && oldTargetGrid != null)
                            {
                                var mvOld = ItemManipulator.Move(oldMod, oldTargetGrid.CreateItemAddress(oldLoc!), invController, true);
                                if (mvOld.Succeeded)
                                {
                                    var txOld = await invController.TryRunNetworkTransaction(mvOld, null);
                                    if (txOld.Succeed) anyChanged = true;
                                }
                            }
                        }

                        string modTpl = tplSlot.ContainedItem.StringTemplateId;
                        Item? boughtMod = null;
                        if (boughtModCache.TryGetValue(modTpl, out var pendingList) && pendingList.Count > 0)
                        {
                            boughtMod = pendingList[0];
                        }
                        else
                        {
                            boughtMod = await BuySinglePartAsync(modTpl);
                            if (boughtMod != null)
                            {
                                if (!boughtModCache.ContainsKey(modTpl)) boughtModCache[modTpl] = new List<Item>();
                                boughtModCache[modTpl].Add(boughtMod);
                            }
                        }

                        if (boughtMod != null)
                        {
                            var mvIn = ItemManipulator.Move(boughtMod, boughtSlot.CreateItemAddress(), invController, true);
                            if (mvIn.Succeeded)
                            {
                                var txIn = await invController.TryRunNetworkTransaction(mvIn, null);
                                if (txIn.Succeed)
                                {
                                    boughtModCache[modTpl].Remove(boughtMod);
                                    anyChanged = true;
                                    if (tplSlot.ContainedItem is CompoundItem subTpl && boughtMod is CompoundItem subBought)
                                        await AssembleSlotsPassAsync(subTpl, subBought);
                                }
                                else
                                {
                                    FastMenuPlugin.Log.LogWarning($"[FastMenu] BuyBuild attach {modTpl} failed: {txIn.Error}");
                                }
                            }
                        }
                    }
                    return anyChanged;
                }

                for (int pass = 0; pass < 4; pass++)
                {
                    if (!await AssembleSlotsPassAsync(weapon, boughtRoot)) break;
                }

                // Возвращаем собранное оружие: в целевую ячейку -> в исходную ячейку -> рядом в схрон -> иначе оставляем в сортировочном столе
                ItemAddress? finalAddr = null;
                if (targetX >= 0 && targetY >= 0 && stashGrid.HasFreeSpace(boughtRoot, new LocationInGrid(targetX, targetY, rot)))
                    finalAddr = stashGrid.CreateItemAddress(new LocationInGrid(targetX, targetY, rot));
                else if (origGrid != null && origLoc != null && origGrid.HasFreeSpace(boughtRoot, origLoc))
                    finalAddr = origGrid.CreateItemAddress(origLoc);
                else
                {
                    var freeLoc = stashGrid.FindFreeSpace(boughtRoot);
                    if (freeLoc != null) finalAddr = stashGrid.CreateItemAddress(freeLoc);
                }

                if (finalAddr != null && boughtRoot.CurrentAddress != finalAddr)
                {
                    var mvFinal = ItemManipulator.Move(boughtRoot, finalAddr, invController, true);
                    if (mvFinal.Succeeded)
                    {
                        var txFinal = await invController.TryRunNetworkTransaction(mvFinal, null);
                        if (txFinal.Failed)
                            FastMenuPlugin.Log.LogWarning($"[FastMenu] BuyBuild final move failed: {txFinal.Error}");
                    }
                }

                await session.FlushOperationQueue();
                CustomDragState.InvalidateItemIcon(boughtRoot);
                _weaponHeader.text = $"<color=#7CC850>{Loc.Eft("EArenaClothingSortingType/Purchased")}: {boughtRoot.LocalizedShortName()}</color>";
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] BuyBuildWeaponToStash error: {ex}");
                _weaponHeader.text = Loc.T($"Ошибка покупки: {ex.Message}", $"Purchase error: {ex.Message}");
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private void OpenFullscreen3D()
        {
            if (_editingWeapon == null) return;
            if (_fullscreen3DPanel != null) { Destroy(_fullscreen3DPanel); _fullscreen3DPanel = null; return; }

            EnsureWeaponPreview();
            _fullscreen3DPanel = FastMenuWidgets.CreatePanel("Fullscreen3DWeapon", transform.root,
                new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.97f),
                new Color(0.03f, 0.035f, 0.045f, 0.99f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(_fullscreen3DPanel.transform, _font, _editingWeapon.LocalizedName(), 16f,
                new Vector2(0.02f, 0.92f), new Vector2(0.90f, 0.98f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(_fullscreen3DPanel.transform, _font, "X", 14f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => { Destroy(_fullscreen3DPanel); _fullscreen3DPanel = null; });
            var clrt = closeBtn.GetComponent<RectTransform>();
            clrt.anchorMin = new Vector2(0.94f, 0.92f);
            clrt.anchorMax = new Vector2(0.985f, 0.98f);
            clrt.offsetMin = Vector2.zero;
            clrt.offsetMax = Vector2.zero;

            var rawGo = new GameObject("Fullscreen3DRaw", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(_fullscreen3DPanel.transform, false);
            var rrt = rawGo.GetComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0.02f, 0.02f);
            rrt.anchorMax = new Vector2(0.98f, 0.91f);
            rrt.offsetMin = Vector2.zero;
            rrt.offsetMax = Vector2.zero;
            var raw = rawGo.GetComponent<RawImage>();
            raw.color = Color.white;
            raw.texture = _previewRt;
            var farf = rawGo.AddComponent<AspectRatioFitter>();
            farf.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            farf.aspectRatio = 16f / 9f;
            var pRot = rawGo.AddComponent<Preview3DRotator>();
            pRot.GetPreview = () => _weaponPreview;
            UpdateStatsOverlayText();
            if (_statsOverlayText != null && !string.IsNullOrEmpty(_statsOverlayText.text))
            {
                var fsStats = FastMenuWidgets.CreateText(_fullscreen3DPanel.transform, _font, _statsOverlayText.text, 13f,
                    new Vector2(0.03f, 0.10f), new Vector2(0.35f, 0.89f),
                    TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
                fsStats.raycastTarget = false;
            }
            _fullscreen3DPanel.transform.SetAsLastSibling();
            closeBtn.transform.SetAsLastSibling();
        }

        private void EnsureWeaponPreview()
        {
            try
            {
                if (_weaponPreview != null && _weaponPreview.WeaponPreviewCamera == null)
                {
                    try { _weaponPreview.Hide(); } catch { }
                    Destroy(_weaponPreview.gameObject);
                    _weaponPreview = null;
                }
                if (_weaponPreview == null)
                {
                    _previewCameraInitialized = false;
                    var wpGo = new GameObject("FastMenu_WeaponPreview");
                    DontDestroyOnLoad(wpGo);
                    wpGo.transform.position = Vector3.zero;
                    _weaponPreview = wpGo.AddComponent<EFT.UI.WeaponModding.WeaponPreview>();

                    var camField = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_cameraTemplate");
                    var lightsField = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_weaponPreviewLights");
                    var existingWp = Resources.FindObjectsOfTypeAll<EFT.UI.WeaponModding.WeaponPreview>()
                        .FirstOrDefault(w => w != null && w.gameObject != null &&
                            w.gameObject.name != "FastMenu_WeaponPreview" &&
                            w.gameObject.name != "FastMenu_ItemPreview3D");
                    Camera? camTpl = existingWp != null ? camField?.GetValue(existingWp) as Camera : null;
                    if (existingWp != null)
                    {
                        var existingLights = lightsField?.GetValue(existingWp) as GameObject;
                        if (existingLights != null)
                        {
                            var clonedLights = Instantiate(existingLights, wpGo.transform);
                            clonedLights.SetActive(true);
                            int wpLayerInit = LayerMask.NameToLayer("WeaponPreview");
                            foreach (var l in clonedLights.GetComponentsInChildren<Light>(true))
                                if (l != null) l.cullingMask = (l.type == LightType.Directional && wpLayerInit >= 0) ? (1 << wpLayerInit) : -1;
                            lightsField?.SetValue(_weaponPreview, clonedLights);
                        }
                    }
                    if (camTpl == null)
                    {
                        var camGo = new GameObject("FastMenu_CamTemplate", typeof(Camera));
                        camGo.transform.SetParent(wpGo.transform, false);
                        camTpl = camGo.GetComponent<Camera>();
                        camTpl.clearFlags = CameraClearFlags.SolidColor;
                        camTpl.backgroundColor = new Color(0.05f, 0.055f, 0.065f, 1f);
                        camTpl.nearClipPlane = 0.03f;
                        camTpl.farClipPlane = 20f;
                        camTpl.fieldOfView = 35f;
                        camGo.SetActive(false);
                    }
                    camField?.SetValue(_weaponPreview, camTpl);

                    _weaponPreview.Init();
                }
                else if (!_weaponPreview.gameObject.activeSelf)
                {
                    _weaponPreview.gameObject.SetActive(true);
                }
                var activeLightsField = HarmonyLib.AccessTools.Field(typeof(EFT.UI.WeaponModding.WeaponPreview), "_weaponPreviewLights");
                if (activeLightsField?.GetValue(_weaponPreview) is GameObject activeLightsGo && !activeLightsGo.activeSelf)
                    activeLightsGo.SetActive(true);

                if (_previewRt == null || !_previewRt.IsCreated())
                {
                    if (_previewRt != null)
                    {
                        _previewRt.Release();
                        Destroy(_previewRt);
                    }
                    int rtW = Math.Clamp(Screen.width * 2, 1920, 2560);
                    int rtH = Math.Clamp(Screen.height * 2, 1080, 1440);
                    _previewRt = new RenderTexture(rtW, rtH, 24, RenderTextureFormat.ARGB32);
                    _previewRt.antiAliasing = 4;
                    _previewRt.filterMode = FilterMode.Bilinear;
                    _previewRt.Create();
                }
                if (_weaponPreview.WeaponPreviewCamera != null)
                {
                    var cam = _weaponPreview.WeaponPreviewCamera;
                    int wpLayer = LayerMask.NameToLayer("WeaponPreview");
                    int lightMask = wpLayer >= 0 ? (1 << wpLayer) : 0;
                    bool hasVanillaLights = _weaponPreview.transform.Find("WeaponPreviewLights(Clone)") != null ||
                                            _weaponPreview.GetComponentsInChildren<Light>(true).Any(l => l != null && l.gameObject != _keyLightGo && l.gameObject != _fillLightGo);
                    cam.targetTexture = _previewRt;
                    if (_previewHostRt != null && _previewHostRt.rect.height > 10f && _previewHostRt.rect.width > 10f)
                        cam.aspect = _previewHostRt.rect.width / _previewHostRt.rect.height;
                    else if (_previewRt != null && _previewRt.height > 0)
                        cam.aspect = (float)_previewRt.width / _previewRt.height;
                    else
                        cam.aspect = 16f / 9f;
                    cam.gameObject.SetActive(true);
                    cam.enabled = true;
                    cam.allowHDR = true;
                    if (wpLayer >= 0) cam.cullingMask = 1 << wpLayer;
                    cam.farClipPlane = 25f;
                    cam.useOcclusionCulling = false;
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0.03f, 0.035f, 0.045f, 1f);

                    if (!hasVanillaLights && _keyLightGo == null)
                    {
                        _keyLightGo = new GameObject("FastMenu_KeyLight", typeof(Light));
                        _keyLightGo.transform.SetParent(cam.transform, false);
                        _keyLightGo.transform.localPosition = new Vector3(1.5f, 1.2f, 0.5f);
                        var keyLight = _keyLightGo.GetComponent<Light>();
                        keyLight.type = LightType.Point;
                        keyLight.range = 18f;
                        keyLight.intensity = 2.2f;
                        keyLight.color = Color.white;
                        keyLight.shadows = LightShadows.None;
                        keyLight.cullingMask = -1;
                    }
                    if (_keyLightGo != null) _keyLightGo.SetActive(!hasVanillaLights);

                    if (!hasVanillaLights && _fillLightGo == null)
                    {
                        _fillLightGo = new GameObject("FastMenu_FillLight", typeof(Light));
                        _fillLightGo.transform.SetParent(cam.transform, false);
                        _fillLightGo.transform.localPosition = new Vector3(-1.8f, -0.4f, 0.5f);
                        var fillLight = _fillLightGo.GetComponent<Light>();
                        fillLight.type = LightType.Point;
                        fillLight.range = 18f;
                        fillLight.intensity = 1.2f;
                        fillLight.color = new Color(0.95f, 0.97f, 1f, 1f);
                        fillLight.shadows = LightShadows.None;
                        fillLight.cullingMask = -1;
                    }
                    if (_fillLightGo != null) _fillLightGo.SetActive(!hasVanillaLights);
                    FastMenuColorGradeHelper.AttachToCamera(cam);
                }
                if (_previewRawImg != null)
                    _previewRawImg.texture = _previewRt;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FastMenu] EnsureWeaponPreview error: {ex.Message}");
            }
        }

        private void EnsurePreviewCameraAndRawActive()
        {
            if (_weaponPreview != null)
            {
                if (!_weaponPreview.gameObject.activeSelf)
                    _weaponPreview.gameObject.SetActive(true);
                var cam = _weaponPreview.WeaponPreviewCamera;
                if (cam != null)
                {
                    if (!cam.gameObject.activeSelf) cam.gameObject.SetActive(true);
                    cam.enabled = true;
                    if (_previewRt != null) cam.targetTexture = _previewRt;
                    if (_previewHostRt != null && _previewHostRt.rect.height > 10f && _previewHostRt.rect.width > 10f)
                        cam.aspect = _previewHostRt.rect.width / _previewHostRt.rect.height;
                    int wpLayer = LayerMask.NameToLayer("WeaponPreview");
                    if (wpLayer >= 0) cam.cullingMask = 1 << wpLayer;
                }
            }
            if (_previewRawImg != null)
            {
                if (!_previewRawImg.gameObject.activeSelf)
                    _previewRawImg.gameObject.SetActive(true);
                _previewRawImg.color = Color.white;
                if (_previewRt != null) _previewRawImg.texture = _previewRt;
            }
            if (_weaponPreview != null)
            {
                int rCount = _weaponPreview.GetComponentsInChildren<Renderer>(true).Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy);
                var cPos = _weaponPreview.WeaponPreviewCamera != null ? _weaponPreview.WeaponPreviewCamera.transform.position : Vector3.zero;
                FastMenuPlugin.Log.LogInfo($"[FastMenu] Builds3D ready: renderers={rCount}, camPos={cPos}, wpPos={_weaponPreview.transform.position}");
            }
        }

        private void UpdateStatsOverlayText()
        {
            if (_statsOverlayText == null || _editingWeapon == null) return;
            var w = _editingWeapon;
            float ergo = w.ErgonomicsTotal;
            float recV = (w.Template?.RecoilForceUp ?? 0f) * (1f + w.RecoilDelta);
            float recH = w.RecoilForceBack * (1f + w.RecoilDelta);
            float moa = w.GetTotalCenterOfImpact(true) * 34.3775f;
            float sight = w.GetSightingRange();
            float vel = w.TotalVelocity;
            float weight = w.TotalWeight;
            var sz = w.CalculateCellSize();

            var sb = new System.Text.StringBuilder();
            if (w.MissingVitalParts != null && w.MissingVitalParts.Any())
                sb.AppendLine($"<color=#E04840>⚠ {Loc.T("Не сможет стрелять (не хватает деталей!)", "Cannot fire (missing vital parts!)")}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.Eft("Ergonomics", "Эргономика", "Ergonomics")}:</color> <color=#E8DFC8>{ergo:0.#}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.T("Верт. отдача", "Vert. recoil")}:</color> <color=#E8DFC8>{recV:0}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.T("Гориз. отдача", "Horiz. recoil")}:</color> <color=#E8DFC8>{recH:0}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.T("Точность (МОА)", "Accuracy (MOA)")}:</color> <color=#E8DFC8>{moa:0.00}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.Eft("SightingRange")}:</color> <color=#E8DFC8>{sight:0} {Loc.Eft("arena/Leaderboard/m")}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.Eft("VELOCITY")}:</color> <color=#E8DFC8>{vel:0} {Loc.Eft("m/s")}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.Eft("FIRE RATE")}:</color> <color=#E8DFC8>{w.FireRate} {Loc.Eft("rpm")}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.Eft("Caliber", "Калибр", "Caliber")}:</color> <color=#E8DFC8>{w.AmmoCaliber}</color>");
            sb.AppendLine($"<color=#9E9888>{Loc.Eft("Weight", "Вес", "Weight")}:</color> <color=#E8DFC8>{weight:0.00} {Loc.T("кг", "kg")}</color>");
            _statsOverlayText.text = sb.ToString();
        }

        private class Preview3DRotator : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler, UnityEngine.EventSystems.IScrollHandler, UnityEngine.EventSystems.IPointerClickHandler
        {
            public Func<EFT.UI.WeaponModding.WeaponPreview?>? GetPreview;

            public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Left || eventData.dragging) return;
                var bv = GetComponentInParent<CustomBuildsView>();
                bv?.SelectHoveredGuidedSlot();
            }

            public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
            {
                var bv = GetComponentInParent<CustomBuildsView>();
                bv?.SetUserRotatingPreview(true);
            }

            public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
            {
                var bv = GetComponentInParent<CustomBuildsView>();
                bv?.SetUserRotatingPreview(true);
                GetPreview?.Invoke()?.Rotate(eventData.delta.x * 0.5f, -eventData.delta.y * 0.5f);
                bv?.CaptureUserCameraPose();
            }

            public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
            {
                var bv = GetComponentInParent<CustomBuildsView>();
                bv?.CaptureUserCameraPose();
                bv?.SetUserRotatingPreview(false);
            }

            public void OnScroll(UnityEngine.EventSystems.PointerEventData eventData)
            {
                var bv = GetComponentInParent<CustomBuildsView>();
                bv?.CancelAutoZoom();
                GetPreview?.Invoke()?.Zoom(eventData.scrollDelta.y * 0.1f);
                bv?.CaptureUserCameraPose();
            }
        }

        private class BuildWeaponDraggable : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
        {
            public Func<Weapon?>? GetWeapon = null;
            public Func<Sprite?>? GetSprite = null;
            public Transform CanvasRoot = null!;
            private CanvasGroup? _cg;

            public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Left) return;
                var w = GetWeapon?.Invoke();
                if (w == null) return;
                _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
                _cg.blocksRaycasts = false;
                _cg.alpha = 0.65f;
                CustomDragState.BeginDragBuildWeapon(w, GetSprite?.Invoke(), CanvasRoot);
            }

            public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData) { }

            public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (_cg != null) { _cg.blocksRaycasts = true; _cg.alpha = 1f; }
                CustomDragState.EndDrag();
            }
        }

        private class BuildModDraggable : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
        {
            public Item Mod = null!;
            public Slot? FromSlot = null;
            public Transform CanvasRoot = null!;
            public Action<Item, Slot?>? OnBegin = null;
            public Action? OnEnd = null;
            private CanvasGroup? _cg;

            public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Left || Mod == null) return;
                _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
                _cg.blocksRaycasts = false;
                _cg.alpha = 0.45f;
                OnBegin?.Invoke(Mod, FromSlot);
                var iconImg = transform.Find("Icon")?.GetComponent<Image>();
                CustomDragState.BeginDrag(Mod, ItemRotation.Horizontal, iconImg != null ? iconImg.sprite : null, CanvasRoot, isTraderItem: true);
            }

            public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData) { }

            public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (_cg != null) { _cg.blocksRaycasts = true; _cg.alpha = 1f; }
                CustomDragState.EndDrag();
                OnEnd?.Invoke();
            }
        }

        private static string BuildModStatsTooltip(Item mod, Item? currentInSlot)
        {
            var sb = new System.Text.StringBuilder();
            var mt = mod.Template as EFT.InventoryLogic.ModTemplate;
            var curMt = currentInSlot?.Template as EFT.InventoryLogic.ModTemplate;

            static string FmtDelta(float diff, bool higherIsBetter, string suffix = "")
            {
                if (Math.Abs(diff) < 0.005f) return "";
                bool good = higherIsBetter ? diff > 0f : diff < 0f;
                string col = good ? "#7CC850" : "#E05050";
                string sign = diff > 0f ? "+" : "";
                return $" <color={col}>({sign}{diff:0.##}{suffix})</color>";
            }

            if (mt != null)
            {
                float ergo = mt.Ergonomics;
                float rec = mt.Recoil;
                float acc = mt.Accuracy;
                float vel = mt.Velocity;
                float loud = mt.Loudness;

                float curErgo = curMt?.Ergonomics ?? 0f;
                float curRec = curMt?.Recoil ?? 0f;
                float curAcc = curMt?.Accuracy ?? 0f;
                float curVel = curMt?.Velocity ?? 0f;
                float curLoud = curMt?.Loudness ?? 0f;

                if (Math.Abs(ergo) > 0.001f || Math.Abs(curErgo) > 0.001f)
                    sb.AppendLine($"{Loc.Eft("Ergonomics", "Эргономика", "Ergonomics")}: {(ergo > 0 ? "+" : "")}{ergo:0.#}{(currentInSlot != null || Math.Abs(ergo) > 0.001f ? FmtDelta(ergo - curErgo, true) : "")}");
                if (Math.Abs(rec) > 0.001f || Math.Abs(curRec) > 0.001f)
                    sb.AppendLine($"{Loc.Eft("RECOIL")}: {(rec > 0 ? "+" : "")}{rec:0.#}%{(currentInSlot != null || Math.Abs(rec) > 0.001f ? FmtDelta(rec - curRec, false, "%") : "")}");
                if (Math.Abs(acc) > 0.001f || Math.Abs(curAcc) > 0.001f)
                    sb.AppendLine($"{Loc.Eft("ACCURACY")}: {(acc > 0 ? "+" : "")}{acc:0.#}%{(currentInSlot != null || Math.Abs(acc) > 0.001f ? FmtDelta(acc - curAcc, true, "%") : "")}");
                if (Math.Abs(vel) > 0.001f || Math.Abs(curVel) > 0.001f)
                    sb.AppendLine($"{Loc.Eft("VELOCITY")}: {(vel > 0 ? "+" : "")}{vel:0.#}%{(currentInSlot != null || Math.Abs(vel) > 0.001f ? FmtDelta(vel - curVel, true, "%") : "")}");
                if (Math.Abs(loud) > 0.001f || Math.Abs(curLoud) > 0.001f)
                    sb.AppendLine($"{Loc.Eft("loudness")}: {(loud > 0 ? "+" : "")}{loud:0.#}{(currentInSlot != null || Math.Abs(loud) > 0.001f ? FmtDelta(loud - curLoud, false) : "")}");
            }

            if (mod is Magazine mag)
            {
                int curCap = (currentInSlot as Magazine)?.MaxCount ?? 0;
                sb.AppendLine($"{Loc.T("Ёмкость магазина", "Magazine capacity")}: {mag.MaxCount}{(currentInSlot != null ? FmtDelta(mag.MaxCount - curCap, true) : "")}");
                if (Math.Abs(mag.LoadUnloadModifier) > 0.001f)
                    sb.AppendLine($"{Loc.T("Скорость зарядки", "Load/unload speed")}: {(mag.LoadUnloadModifier > 0 ? "+" : "")}{mag.LoadUnloadModifier:0.#}%");
            }

            float curW = currentInSlot?.TotalWeight ?? 0f;
            sb.Append($"{Loc.Eft("Weight", "Вес", "Weight")}: {mod.TotalWeight:0.00} {Loc.T("кг", "kg")}{FmtDelta(mod.TotalWeight - curW, false, Loc.Eft(" kg"))}");
            return sb.ToString().TrimEnd();
        }

        private GameObject? _overwritePopup;

        private async void SaveCurrentBuild()
        {
            if (_storage == null || _editingWeapon == null) return;
            string name;
            if (string.IsNullOrWhiteSpace(_buildNameInput?.text))
            {
                string baseName = Loc.Eft("Weapon");
                name = baseName;
                int suffix = 1;
                while (_storage.WeaponBuilds != null && _storage.WeaponBuilds.Values.Any(b =>
                    b != null && !b.FromPreset &&
                    string.Equals((b.HandbookName ?? "").Localized(), name, StringComparison.OrdinalIgnoreCase)))
                    name = $"{baseName} {suffix++}";
                if (_buildNameInput != null) _buildNameInput.text = name;
            }
            else
            {
                name = _buildNameInput.text.Trim();
            }

            var existing = _storage.WeaponBuilds?.Values.FirstOrDefault(b =>
                b != null && !b.FromPreset &&
                string.Equals((b.HandbookName ?? "").Localized(), name, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                ShowOverwriteBuildPopup(name, existing.Id);
                return;
            }

            await PerformSaveBuildAsync(name, null);
        }

        private void ShowOverwriteBuildPopup(string name, MongoID existingId)
        {
            if (_overwritePopup != null) Destroy(_overwritePopup);
            _overwritePopup = FastMenuWidgets.CreatePanel("BuildOverwriteConfirm", transform,
                new Vector2(0.28f, 0.36f), new Vector2(0.72f, 0.64f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(_overwritePopup.transform, _font,
                Loc.T($"<size=14><color=#E0C060>ПЕРЕЗАПИСЬ СБОРКИ</color></size>\n\nСборка «{name}» уже существует.\nПерезаписать её?", $"<size=14><color=#E0C060>OVERWRITE PRESET</color></size>\n\nPreset \"{name}\" already exists.\nOverwrite it?"),
                12.5f, new Vector2(0.05f, 0.35f), new Vector2(0.95f, 0.92f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var yesBtn = FastMenuWidgets.CreateButton(_overwritePopup.transform, _font, Loc.T("ПЕРЕЗАПИСАТЬ", "OVERWRITE"), 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, async () =>
                {
                    Destroy(_overwritePopup);
                    await PerformSaveBuildAsync(name, existingId);
                });
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.08f, 0.08f);
            yrt.anchorMax = new Vector2(0.47f, 0.28f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(_overwritePopup.transform, _font, Loc.Eft("Cancel").ToUpperInvariant(), 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => Destroy(_overwritePopup));
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.53f, 0.08f);
            nrt.anchorMax = new Vector2(0.92f, 0.28f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private async System.Threading.Tasks.Task PerformSaveBuildAsync(string name, MongoID? replaceId)
        {
            if (_storage == null || _editingWeapon == null) return;
            if (replaceId.HasValue)
            {
                await _storage.RemoveBuild(replaceId.Value);
            }

            var build = new EFT.UI.Builds.WeaponBuild(
                MongoID.Generate(),
                _editingWeapon.ShortName,
                name,
                _editingWeapon.CloneItem(),
                false);

            var res = await _storage.SaveBuild(build);
            if (res.Failed)
            {
                _weaponHeader.text = Loc.T($"Ошибка сохранения: {res.Error}", $"Save error: {res.Error}");
                return;
            }
            _weaponHeader.text = Loc.T($"Сборка сохранена: {name}", $"Preset saved: {name}");
            _showWeaponsCatalog = false;
            RefreshLeftList();
        }

        private const string LastWeaponBuildKey = "FastMenu_LastWeaponBuild";
        private const string LastWeaponBuildTitleKey = "FastMenu_LastWeaponBuildTitle";

        private static string SerializeBuildNode(Item item)
        {
            if (item is not CompoundItem ci || ci.Slots == null || ci.Slots.Length == 0)
                return item.StringTemplateId;
            var parts = new List<string>();
            foreach (var slot in ci.Slots)
            {
                if (slot?.ContainedItem == null) continue;
                parts.Add($"{slot.ID}={SerializeBuildNode(slot.ContainedItem)}");
            }
            return parts.Count == 0
                ? item.StringTemplateId
                : $"{item.StringTemplateId}({string.Join(";", parts)})";
        }

        private static Item? DeserializeBuildNode(string raw, EFT.ItemFactory factory, ref int pos)
        {
            if (pos >= raw.Length) return null;
            int start = pos;
            while (pos < raw.Length && raw[pos] != '(' && raw[pos] != ';' && raw[pos] != ')')
                pos++;
            string tpl = raw[start..pos].Trim();
            if (string.IsNullOrEmpty(tpl)) return null;

            var item = factory.CreateItem(MongoID.Generate(), tpl, null);
            if (pos < raw.Length && raw[pos] == '(')
            {
                pos++; // skip '('
                var ci = item as CompoundItem;
                while (pos < raw.Length && raw[pos] != ')')
                {
                    int eq = raw.IndexOf('=', pos);
                    if (eq < 0) break;
                    string slotId = raw[pos..eq];
                    pos = eq + 1;
                    var child = DeserializeBuildNode(raw, factory, ref pos);
                    if (child != null && ci?.Slots != null)
                    {
                        var targetSlot = ci.Slots.FirstOrDefault(s => s != null && s.ID == slotId);
                        if (targetSlot != null)
                        {
                            try { targetSlot.AddWithoutRestrictions(child); }
                            catch { }
                        }
                    }
                    if (pos < raw.Length && raw[pos] == ';') pos++;
                }
                if (pos < raw.Length && raw[pos] == ')') pos++;
            }
            return item;
        }

        private string GetBuildHistoryPrefKey()
        {
            string pid = CustomDragState.EftSession?.Profile?.Id ?? "default";
            return $"FastMenu_BuildHistory_{pid}";
        }

        private void SaveLastWeaponBuild()
        {
            if (_editingWeapon == null) return;
            try
            {
                if (_activeHistoryIndex >= 0 && _activeHistoryIndex < _buildHistory.Count)
                {
                    var curClone = _editingWeapon.CloneItem() as Weapon ?? _editingWeapon;
                    string curTitle = _buildNameInput != null && !string.IsNullOrEmpty(_buildNameInput.text)
                        ? _buildNameInput.text
                        : Loc.ItemShortName(curClone);
                    _buildHistory[_activeHistoryIndex] = (curClone, curTitle);
                }
                PlayerPrefs.SetString(LastWeaponBuildKey, SerializeBuildNode(_editingWeapon));
                PlayerPrefs.SetString(LastWeaponBuildTitleKey, _buildNameInput?.text ?? "");

                var sb = new System.Text.StringBuilder();
                sb.Append(_activeHistoryIndex).Append('\n');
                for (int i = 0; i < Math.Min(5, _buildHistory.Count); i++)
                {
                    string t = (_buildHistory[i].Title ?? "").Replace("\n", " ").Replace("\r", " ").Replace("\t", " ");
                    string node = SerializeBuildNode(_buildHistory[i].Weapon);
                    sb.Append(t).Append('\t').Append(node).Append('\n');
                }
                PlayerPrefs.SetString(GetBuildHistoryPrefKey(), sb.ToString());
                PlayerPrefs.Save();
            }
            catch { }
        }

        private void LoadLastWeaponBuild()
        {
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (factory == null) return;
            try
            {
                string histRaw = PlayerPrefs.GetString(GetBuildHistoryPrefKey(), "");
                if (!string.IsNullOrWhiteSpace(histRaw))
                {
                    _buildHistory.Clear();
                    var lines = histRaw.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    int savedActive = 0;
                    if (lines.Length > 0 && int.TryParse(lines[0], out int parsedIdx))
                        savedActive = parsedIdx;
                    for (int li = 1; li < lines.Length && _buildHistory.Count < 5; li++)
                    {
                        int tab = lines[li].IndexOf('\t');
                        if (tab < 0) continue;
                        string hTitle = lines[li].Substring(0, tab);
                        string hNode = lines[li].Substring(tab + 1);
                        int pos = 0;
                        if (DeserializeBuildNode(hNode, factory, ref pos) is Weapon hw)
                            _buildHistory.Add((hw, string.IsNullOrEmpty(hTitle) ? hw.LocalizedShortName() : hTitle));
                    }
                    if (_buildHistory.Count > 0)
                    {
                        _activeHistoryIndex = Math.Clamp(savedActive, 0, _buildHistory.Count - 1);
                        var active = _buildHistory[_activeHistoryIndex];
                        _isLoadingLastBuild = true;
                        _editingWeapon = active.Weapon.CloneItem() as Weapon ?? active.Weapon;
                        if (_buildNameInput != null && !string.IsNullOrEmpty(active.Title))
                            _buildNameInput.text = active.Title;
                        RefreshHistoryBar();
                        InitGuidedStateFromExistingWeapon(_editingWeapon);
                        if (gameObject.activeInHierarchy)
                            RefreshWorkbench();
                        return;
                    }
                }

                string raw = PlayerPrefs.GetString(LastWeaponBuildKey, "");
                if (string.IsNullOrWhiteSpace(raw)) return;
                int posSingle = 0;
                if (DeserializeBuildNode(raw, factory, ref posSingle) is Weapon restored)
                {
                    _isLoadingLastBuild = true;
                    _editingWeapon = restored;
                    string title = PlayerPrefs.GetString(LastWeaponBuildTitleKey, "");
                    if (_buildNameInput != null && !string.IsNullOrEmpty(title))
                        _buildNameInput.text = title;
                    _buildHistory.Clear();
                    _buildHistory.Add((restored.CloneItem() as Weapon ?? restored, string.IsNullOrEmpty(title) ? restored.LocalizedShortName() : title));
                    _activeHistoryIndex = 0;
                    RefreshHistoryBar();
                    InitGuidedStateFromExistingWeapon(restored);
                    if (gameObject.activeInHierarchy)
                        RefreshWorkbench();
                }
            }
            catch { }
            finally { _isLoadingLastBuild = false; }
        }
        private void OnDisable()
        {
            _previewCameraInitialized = false;
            if (_weaponPreview != null)
            {
                try { _weaponPreview.Hide(); } catch { }
                Destroy(_weaponPreview.gameObject);
                _weaponPreview = null;
            }
        }

        internal bool DevSwapHandguardAndScopeAndBuy(out string summary)
        {
            summary = "";
            if (_editingWeapon == null)
            {
                summary = "editingWeapon is null";
                return false;
            }
            var factory = Comfort.Common.Singleton<ItemFactory>.Instantiated ? Comfort.Common.Singleton<ItemFactory>.Instance : null;
            if (factory == null)
            {
                summary = "ItemFactory not instantiated";
                return false;
            }

            string localSummary = "";
            try
            {
                // Собираем только те шаблоны деталей, которые реально можно купить у доступных торговцев или взять из схрона
                var buyableTpls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var tSess = CustomDragState.TradingSession;
                if (tSess?.Traders != null)
                {
                    foreach (var tr in tSess.Traders)
                    {
                        if (tr == null || tr.Info == null || !tr.Info.Available) continue;
                        var assort = tr.CurrentAssortment;
                        var trGrid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                        if (assort == null || trGrid == null) continue;
                        foreach (var it in trGrid.ItemCollection.Keys)
                        {
                            if (it == null) continue;
                            if (!it.UnlimitedCount && it.StackObjectsCount <= 0) continue;
                            int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                            if (reqLl > tr.LoyaltyLevel) continue;
                            var sc = assort.GetSchemeForItem(it);
                            if (sc == null || sc.Count != 1 || sc[0].Count != 1) continue;
                            if (sc[0][0]?._tpl == "5449016a4bdc2d6f028b456f")
                                buyableTpls.Add(it.StringTemplateId);
                        }
                    }
                }
                var stashGrid = CustomDragState.InvController?.Inventory?.Stash?.Grid;
                if (stashGrid != null)
                {
                    foreach (var stIt in stashGrid.Items)
                        if (stIt != null) buyableTpls.Add(stIt.StringTemplateId);
                }

                bool IsSightTemplate(ItemTemplate tpl)
                {
                    if (tpl == null) return false;
                    string tn = tpl.GetType().Name;
                    return tn.Contains("Sight", StringComparison.OrdinalIgnoreCase) ||
                           tn.Contains("Scope", StringComparison.OrdinalIgnoreCase) ||
                           tn.Contains("Collimator", StringComparison.OrdinalIgnoreCase) ||
                           tn.Contains("Optic", StringComparison.OrdinalIgnoreCase);
                }

                bool TryInstallScope()
                {
                    var scopeSlots = _editingWeapon.AllSlots.Where(s =>
                        s != null && s.ContainedItem == null &&
                        (s.ID.IndexOf("scope", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         s.ID.IndexOf("mount", StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                    foreach (var scopeSlot in scopeSlots)
                    {
                        foreach (var tplId in buyableTpls)
                        {
                            if (!factory.ItemTemplates.TryGetValue(tplId, out var tpl) || !IsSightTemplate(tpl)) continue;
                            Item? scopeItem = null;
                            try { scopeItem = factory.CreateItem(MongoID.Generate(), tpl._id, null); } catch { }
                            if (scopeItem == null) continue;
                            if (scopeSlot.CanAccept(scopeItem))
                            {
                                scopeSlot.AddWithoutRestrictions(scopeItem);
                                localSummary += $"Scope={scopeItem.LocalizedShortName()}; ";
                                return true;
                            }
                        }
                    }
                    return false;
                }

                // 1. Приоритетно пытаемся поставить любой доступный прицел в существующий слот прицела
                bool hasScope = TryInstallScope();

                // 2. Если слота прицела нет — меняем цевьё/крышку/крепление на доступное к покупке, куда встанет прицел
                if (!hasScope)
                {
                    var mountSlots = _editingWeapon.AllSlots.Where(s =>
                        s != null && (s.ID.IndexOf("handguard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      s.ID.IndexOf("mount", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      s.ID.IndexOf("reciever", StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                    foreach (var mSlot in mountSlots)
                    {
                        string prevTpl = mSlot.ContainedItem?.StringTemplateId ?? "";
                        foreach (var tplId in buyableTpls)
                        {
                            if (tplId == prevTpl) continue;
                            if (!factory.ItemTemplates.TryGetValue(tplId, out var tpl) || tpl == null) continue;
                            if (tpl is not CompoundItemTemplate cit || cit.Slots == null) continue;
                            if (!cit.Slots.Any(sl => sl != null && sl.ID != null && sl.ID.IndexOf("scope", StringComparison.OrdinalIgnoreCase) >= 0))
                                continue;
                            Item? cand = null;
                            try { cand = factory.CreateItem(MongoID.Generate(), tpl._id, null); } catch { }
                            if (cand == null || !mSlot.CanAccept(cand)) continue;
                            var prev = mSlot.ContainedItem;
                            if (prev != null) mSlot.RemoveItemWithoutRestrictions();
                            mSlot.AddWithoutRestrictions(cand);
                            if (TryInstallScope())
                            {
                                localSummary += $"Mount={cand.LocalizedShortName()}; ";
                                hasScope = true;
                                break;
                            }
                            mSlot.RemoveItemWithoutRestrictions();
                            if (prev != null) mSlot.AddWithoutRestrictions(prev);
                        }
                        if (hasScope) break;
                    }
                }

                // 3. Также пробуем поменять 1 совместимую доступную деталь (рукоятку/приклад/дульник)
                var swapSlot = _editingWeapon.AllSlots.FirstOrDefault(s =>
                    s != null && (s.ID == "mod_pistol_grip" || s.ID == "mod_stock" || s.ID == "mod_muzzle"));
                if (swapSlot != null)
                {
                    string prevTpl = swapSlot.ContainedItem?.StringTemplateId ?? "";
                    foreach (var tplId in buyableTpls)
                    {
                        if (tplId == prevTpl) continue;
                        if (!factory.ItemTemplates.TryGetValue(tplId, out var tpl) || tpl == null) continue;
                        Item? cand = null;
                        try { cand = factory.CreateItem(MongoID.Generate(), tpl._id, null); } catch { }
                        if (cand == null || !swapSlot.CanAccept(cand)) continue;
                        var prev = swapSlot.ContainedItem;
                        if (prev != null) swapSlot.RemoveItemWithoutRestrictions();
                        swapSlot.AddWithoutRestrictions(cand);
                        if (ValidateWeaponBuildPurchase(_editingWeapon, out _, out _, out _, out _))
                        {
                            localSummary += $"Mod={cand.LocalizedShortName()}; ";
                            break;
                        }
                        swapSlot.RemoveItemWithoutRestrictions();
                        if (prev != null) swapSlot.AddWithoutRestrictions(prev);
                    }
                }

                summary = localSummary;
                _weaponPreview?.SetupItemPreview(_editingWeapon, null, null, null, true, null, true);
                _buyBuildBtn?.onClick.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                summary = ex.Message;
                return false;
            }
        }

        private void OnDestroy()
        {
            if (_weaponPreview != null)
            {
                try { _weaponPreview.Hide(); } catch { }
                Destroy(_weaponPreview.gameObject);
                _weaponPreview = null;
            }
        }
    }
}
