using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Builds;
using EFT.InventoryLogic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    /// <summary>
    /// 1:1 EFT-style "Magazine Loadout" (Снаряжение магазинов) window.
    /// Uses EFT's native MagBuildsStorage / MagPreset profile storage (zero external JSON files).
    /// Layout matches original EFT: Title bar -> Toolbar (Presets toggle | Name | Save) ->
    /// Caliber selector -> 5 bullet-shaped slots (Top 1 / Loop 3 with ▲▼ / Bottom 1) ->
    /// Footer (Mag icon + "Зарядить магазины x N").
    /// </summary>
    internal static class MagazineLoadoutWindow
    {
        private const int SlotCount = 5; // EFT order: 0 = Bottom, 1..3 = Loop, 4 = Top
        private static readonly int[] VisualOrder = { 4, 3, 2, 1, 0 };

        private sealed class WindowDragHandler : MonoBehaviour, IDragHandler
        {
            public RectTransform? Target;
            public Canvas? RootCanvas;

            public void OnDrag(PointerEventData eventData)
            {
                if (Target == null) return;
                float scale = RootCanvas != null && RootCanvas.scaleFactor > 0.01f
                    ? RootCanvas.scaleFactor
                    : 1f;
                Target.anchoredPosition += eventData.delta / scale;
            }
        }

        private static GameObject? _rootGo;
        private static InventoryController? _invController;
        private static bool _inRaid;
        private static string? _caliber;
        private static List<Magazine> _targetMags = new();
        private static List<AmmoTemplate> _availableAmmo = new();
        private static readonly Dictionary<string, Item> _iconItemCache = new(StringComparer.Ordinal);

        private static MagPreset? _selectedPreset;
        private static bool _isExistingPreset;
        private static string _draftName = "MAGAZINE LOADOUT";
        private static string _presetSearch = "";
        private static bool _presetsPanelOpen;
        private static int _pickerOpenSlot = -1;
        private static int _topCount = 1;    // 0..4, loop = 5 - _topCount - _bottomCount >= 1
        private static int _bottomCount = 1; // 0..4

        private struct SlotDraft
        {
            public AmmoTemplate? Template;
            public int Count;
        }

        private sealed class SavedDraft
        {
            public string Caliber = "";
            public string Name = "MAGAZINE LOADOUT";
            public MagPreset? Preset;
            public bool IsExisting;
            public int TopCount = 1;
            public int BottomCount = 1;
            public SlotDraft[] Slots = new SlotDraft[SlotCount];
        }

        private static readonly SlotDraft[] _slots = new SlotDraft[SlotCount];
        private static readonly Dictionary<string, SavedDraft> _draftByCaliber =
            new(StringComparer.OrdinalIgnoreCase);

        // UI refs
        private static TMP_FontAsset? _font;
        private static TMP_InputField? _nameInput;
        private static TMP_InputField? _presetSearchInput;
        private static TextMeshProUGUI? _caliberBtnText;
        private static TextMeshProUGUI? _applyBtnText;
        private static Button? _applyBtn;
        private static Button? _saveBtn;
        private static Button? _buyMissingBtn;
        private static TextMeshProUGUI? _validationText;
        private static TextMeshProUGUI? _presetCountText;
        private static Image? _footerMagIcon;
        private static GameObject? _presetsDrawer;
        private static RectTransform? _presetsListContent;
        private static GameObject? _ammoPickerPanel;
        private static RectTransform? _ammoPickerContent;
        private static GameObject? _caliberPickerPanel;
        private static RectTransform? _caliberPickerContent;
        private static GameObject? _dividerTopLoop;
        private static GameObject? _dividerLoopBottom;
        private static readonly SlotRowUI[] _slotRows = new SlotRowUI[SlotCount];

        private static Sprite? _bulletCardSprite;
        private static Sprite? _bulletCardOutlineSprite;

        private sealed class SlotRowUI
        {
            public GameObject Root = null!;
            public Image RowBg = null!;
            public TextMeshProUGUI RoleGlyph = null!;
            public Image AmmoIcon = null!;
            public TextMeshProUGUI AmmoName = null!;
            public TMP_InputField CountInput = null!;
            public Button UpBtn = null!;
            public Button DownBtn = null!;
        }

        public static bool IsOpen => _rootGo != null && _rootGo.activeSelf;

        public static void Open(
            InventoryController invController,
            IReadOnlyCollection<Magazine> magazines,
            bool inRaid)
        {
            if (invController == null || magazines == null || magazines.Count == 0) return;

            var validMags = magazines.Where(m => m != null).ToList();
            if (validMags.Count == 0) return;

            string? caliber = MagazinePresetController.GetMagCaliber(validMags[0]);
            if (string.IsNullOrEmpty(caliber))
            {
                FastMenuPlugin.Log.LogWarning("[MagLoadoutWindow] Could not determine caliber for magazine.");
                return;
            }

            _invController = invController;
            _inRaid = inRaid;
            _caliber = caliber;
            _targetMags = validMags
                .Where(m => string.Equals(MagazinePresetController.GetMagCaliber(m), caliber, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (_targetMags.Count == 0) _targetMags = validMags;

            _availableAmmo = MagazinePresetController.GetAvailableAmmoTemplates(caliber);
            _pickerOpenSlot = -1;
            _presetsPanelOpen = false;

            EnsureWindowCreated();
            _rootGo!.SetActive(true);
            _rootGo.transform.SetAsLastSibling();

            // Remember last draft for this caliber so reopening never resets user's edits
            if (_draftByCaliber.TryGetValue(caliber, out var saved))
            {
                _selectedPreset = saved.Preset;
                _isExistingPreset = saved.IsExisting;
                _draftName = saved.Name;
                _topCount = saved.TopCount;
                _bottomCount = saved.BottomCount;
                for (int i = 0; i < SlotCount; i++)
                    _slots[i] = saved.Slots[i];
            }
            else
            {
                var active = MagazinePresetController.GetActivePresetForCaliber(caliber);
                if (active != null)
                    LoadPresetIntoDraft(active, isExisting: true);
                else
                    StartNewDraft();
            }

            RefreshAll();
        }

        private static void SaveCurrentDraftToMemory()
        {
            if (string.IsNullOrEmpty(_caliber)) return;
            var copy = new SavedDraft
            {
                Caliber = _caliber,
                Name = _draftName,
                Preset = _selectedPreset,
                IsExisting = _isExistingPreset,
                TopCount = _topCount,
                BottomCount = _bottomCount
            };
            for (int i = 0; i < SlotCount; i++)
                copy.Slots[i] = _slots[i];
            _draftByCaliber[_caliber] = copy;
        }

        public static void Close()
        {
            SaveCurrentDraftToMemory();
            _pickerOpenSlot = -1;
            _presetsPanelOpen = false;
            if (_ammoPickerPanel != null) _ammoPickerPanel.SetActive(false);
            if (_caliberPickerPanel != null) _caliberPickerPanel.SetActive(false);
            if (_presetsDrawer != null) _presetsDrawer.SetActive(false);
            if (_rootGo != null) _rootGo.SetActive(false);
        }

        private static Sprite GetBulletCardSprite(bool outline)
        {
            if (outline && _bulletCardOutlineSprite != null) return _bulletCardOutlineSprite;
            if (!outline && _bulletCardSprite != null) return _bulletCardSprite;

            const int w = 256;
            const int h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[w * h];

            // EFT bullet silhouette: rectangular left body, curved pointed tip on right
            float shoulderX = 186f;
            float halfH = 26f;
            float centerY = h * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y + 0.5f - centerY);
                for (int x = 0; x < w; x++)
                {
                    float maxHalfY = halfH;
                    if (x > shoulderX)
                    {
                        float t = Mathf.Clamp01((x - shoulderX) / (w - 4f - shoulderX));
                        maxHalfY = halfH * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
                    }

                    bool inside = x >= 2 && x <= w - 4 && dy <= maxHalfY;
                    if (!inside)
                    {
                        px[y * w + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    if (outline)
                    {
                        float distEdge = Mathf.Min(
                            Mathf.Min(x - 2f, (w - 4f) - x),
                            maxHalfY - dy);
                        bool onEdge = distEdge <= 1.6f;
                        px[y * w + x] = onEdge
                            ? new Color32(72, 74, 78, 220)
                            : new Color32(18, 20, 22, 248);
                    }
                    else
                    {
                        px[y * w + x] = new Color32(255, 255, 255, 255);
                    }
                }
            }

            tex.SetPixels32(px);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            if (outline) _bulletCardOutlineSprite = sp;
            else _bulletCardSprite = sp;
            return sp;
        }

        private static RectTransform SetRect(GameObject go, float x, float y, float w, float h, Vector2 anchor, Vector2 pivot)
        {
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        private static void EnsureWindowCreated()
        {
            if (_rootGo != null) return;
            _font = FastMenuWidgets.GetTarkovFont();

            var canvasGo = new GameObject("FastMenu_MagLoadoutWindow", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            UnityEngine.Object.DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 325;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _rootGo = canvasGo;

            // Transparent click-outside backdrop (no background dimming)
            var backdrop = FastMenuWidgets.CreateRect("Backdrop", canvasGo.transform,
                Vector2.zero, Vector2.one, Color.clear);
            var backBtn = backdrop.AddComponent<Button>();
            backBtn.transition = Selectable.Transition.None;
            backBtn.onClick.AddListener(() =>
            {
                if (_ammoPickerPanel != null && _ammoPickerPanel.activeSelf)
                {
                    _ammoPickerPanel.SetActive(false);
                    _pickerOpenSlot = -1;
                    return;
                }
                if (_caliberPickerPanel != null && _caliberPickerPanel.activeSelf)
                {
                    _caliberPickerPanel.SetActive(false);
                    return;
                }
                Close();
            });

            // Main EFT vertical window (520 x 636)
            const float winW = 520f;
            const float winH = 636f;
            var win = FastMenuWidgets.CreatePanel("WindowPanel", canvasGo.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.055f, 0.058f, 0.062f, 0.99f), new Color(0.24f, 0.25f, 0.26f, 0.95f));
            var winRt = win.GetComponent<RectTransform>();
            winRt.sizeDelta = new Vector2(winW, winH);
            winRt.anchoredPosition = Vector2.zero;

            // 1. Title bar (32px) — draggable handle
            var titleBar = FastMenuWidgets.CreateRect("TitleBar", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Color(0.09f, 0.095f, 0.10f, 1f));
            SetRect(titleBar, 0f, 0f, winW, 32f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            var drag = titleBar.AddComponent<WindowDragHandler>();
            drag.Target = winRt;
            drag.RootCanvas = canvas;

            var titleTxt = FastMenuWidgets.CreateText(titleBar.transform, _font,
                Loc.Eft("MagPreset/WindowCaption", "Снаряжение магазинов", "Magazine Loadout"), 13f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Left, new Color(0.84f, 0.84f, 0.82f, 1f));
            titleTxt.GetComponent<RectTransform>().offsetMin = new Vector2(12f, 0f);

            var closeBtn = FastMenuWidgets.CreateButton(titleBar.transform, _font, "✕", 14f,
                new Color(0.45f, 0.10f, 0.09f, 1f), Color.white, Close);
            SetRect(closeBtn.gameObject, -4f, -4f, 24f, 24f, new Vector2(1f, 1f), new Vector2(1f, 1f));

            // 2. Toolbar row: [ < ≡ ] [  NAME INPUT  ] [ 💾 ]
            float y = -38f;
            var toolbarBg = FastMenuWidgets.CreateRect("Toolbar", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Color(0.045f, 0.048f, 0.052f, 1f));
            SetRect(toolbarBg, 0f, y, winW, 44f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));

            var presetsToggle = FastMenuWidgets.CreateButton(toolbarBg.transform, _font, "‹ ≡", 15f,
                new Color(0.11f, 0.12f, 0.13f, 1f), FastMenuWidgets.TextBeige, () =>
                {
                    _presetsPanelOpen = !_presetsPanelOpen;
                    if (_presetsDrawer != null)
                    {
                        _presetsDrawer.SetActive(_presetsPanelOpen);
                        if (_presetsPanelOpen)
                        {
                            RebuildPresetsList();
                            _presetsDrawer.transform.SetAsLastSibling();
                        }
                    }
                });
            SetRect(presetsToggle.gameObject, 10f, -6f, 64f, 32f, new Vector2(0f, 1f), new Vector2(0f, 1f));

            var inputBg = FastMenuWidgets.CreatePanel("NameInputBg", toolbarBg.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Color(0.03f, 0.032f, 0.036f, 1f), new Color(0.26f, 0.27f, 0.28f, 0.9f));
            SetRect(inputBg, 84f, -6f, 352f, 32f, new Vector2(0f, 1f), new Vector2(0f, 1f));

            var txtArea = FastMenuWidgets.CreateRect("TextArea", inputBg.transform,
                Vector2.zero, Vector2.one, Color.clear);
            txtArea.GetComponent<RectTransform>().offsetMin = new Vector2(8f, 2f);
            txtArea.GetComponent<RectTransform>().offsetMax = new Vector2(-8f, -2f);
            txtArea.AddComponent<RectMask2D>();

            var inputTxt = FastMenuWidgets.CreateText(txtArea.transform, _font, "", 14f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, new Color(0.86f, 0.85f, 0.82f, 1f));

            _nameInput = inputBg.AddComponent<TMP_InputField>();
            _nameInput.textViewport = txtArea.GetComponent<RectTransform>();
            _nameInput.textComponent = inputTxt;
            _nameInput.characterLimit = 32;
            _nameInput.onValueChanged.AddListener(v => _draftName = v);

            _saveBtn = FastMenuWidgets.CreateButton(toolbarBg.transform, _font, "💾", 15f,
                new Color(0.11f, 0.12f, 0.13f, 1f), FastMenuWidgets.TextGold, OnSaveClicked);
            SetRect(_saveBtn.gameObject, -10f, -6f, 64f, 32f, new Vector2(1f, 1f), new Vector2(1f, 1f));

            // 3. Caliber selector bar
            y -= 44f;
            var calBar = FastMenuWidgets.CreateButton(win.transform, _font, "", 14f,
                new Color(0.085f, 0.09f, 0.095f, 1f), FastMenuWidgets.TextBeige, ToggleCaliberPicker);
            SetRect(calBar.gameObject, 0f, y, winW - 2f, 34f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            _caliberBtnText = calBar.GetComponentInChildren<TextMeshProUGUI>();
            var calArrow = FastMenuWidgets.CreateText(calBar.transform, _font, "▾", 14f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Right, FastMenuWidgets.TextDim);
            calArrow.GetComponent<RectTransform>().offsetMax = new Vector2(-14f, 0f);

            // Thin divider below caliber bar
            y -= 35f;
            MakeDivider(win.transform, y, winW);

            // 4. Five belt slots with dynamic TOP / LOOP / BOTTOM dividers
            _dividerTopLoop = MakeDivider(win.transform, y - 90f, winW);
            _dividerLoopBottom = MakeDivider(win.transform, y - 350f, winW);
            float rowH = 74f;
            float baseRowY = y - 16f;
            for (int vi = 0; vi < VisualOrder.Length; vi++)
            {
                int slotIdx = VisualOrder[vi];
                _slotRows[slotIdx] = BuildBulletSlotRow(win.transform, slotIdx, baseRowY - vi * (rowH + 14f), winW, rowH);
            }

            // 5. Footer bar (54px)
            var footer = FastMenuWidgets.CreateRect("Footer", win.transform,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Color(0.06f, 0.065f, 0.07f, 1f));
            SetRect(footer, 0f, 0f, winW, 54f, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            MakeDivider(footer.transform, 54f, winW, anchorY: 0f);

            var magIconBg = FastMenuWidgets.CreatePanel("FooterMagBg", footer.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Color(0.04f, 0.042f, 0.046f, 1f), new Color(0.28f, 0.29f, 0.30f, 0.9f));
            SetRect(magIconBg, 48f, 0f, 44f, 44f, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            var magIconGo = new GameObject("MagIcon", typeof(RectTransform), typeof(Image));
            magIconGo.transform.SetParent(magIconBg.transform, false);
            var miRt = magIconGo.GetComponent<RectTransform>();
            miRt.anchorMin = Vector2.zero;
            miRt.anchorMax = Vector2.one;
            miRt.offsetMin = new Vector2(3f, 3f);
            miRt.offsetMax = new Vector2(-3f, -3f);
            _footerMagIcon = magIconGo.GetComponent<Image>();
            _footerMagIcon.preserveAspect = true;
            _footerMagIcon.raycastTarget = false;

            var badgeTxt = FastMenuWidgets.CreateText(footer.transform, _font, "≡", 22f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Left, FastMenuWidgets.TextBeige);
            SetRect(badgeTxt.gameObject, 14f, 0f, 28f, 44f, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            _validationText = FastMenuWidgets.CreateText(win.transform, _font, "", 11f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, new Color(0.95f, 0.42f, 0.38f, 1f));
            SetRect(_validationText.gameObject, 0f, 56f, winW - 24f, 20f, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            _validationText.raycastTarget = false;

            _applyBtn = FastMenuWidgets.CreateButton(footer.transform, _font,
                Loc.Eft("UI/MagPreset/Load", "Зарядить магазины", "Load magazines"), 14f,
                new Color(0.16f, 0.17f, 0.175f, 1f), new Color(0.92f, 0.91f, 0.88f, 1f), OnApplyClicked);
            SetRect(_applyBtn.gameObject, 108f, 0f, winW - 124f, 38f, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            _applyBtnText = _applyBtn.GetComponentInChildren<TextMeshProUGUI>();

            _buyMissingBtn = FastMenuWidgets.CreateButton(footer.transform, _font,
                Loc.T("Докупить", "Buy"), 12f,
                new Color(0.24f, 0.20f, 0.10f, 1f), FastMenuWidgets.TextBeige, OnBuyMissingClicked);
            SetRect(_buyMissingBtn.gameObject, -12f, 0f, 104f, 38f, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            _buyMissingBtn.gameObject.SetActive(false);

            // 6. Presets drawer (Image 2 exact: "Выбор пресета" + search + clean list + N/30 counter)
            _presetsDrawer = FastMenuWidgets.CreatePanel("PresetsDrawer", win.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Color(0.05f, 0.053f, 0.058f, 0.99f), new Color(0.26f, 0.27f, 0.28f, 0.95f));
            SetRect(_presetsDrawer, -310f, 0f, 306f, winH, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            var pdHeader = FastMenuWidgets.CreateRect("Header", _presetsDrawer.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Color(0.085f, 0.09f, 0.095f, 1f));
            SetRect(pdHeader, 0f, 0f, 306f, 32f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            var pdTitle = FastMenuWidgets.CreateText(pdHeader.transform, _font,
                Loc.Eft("MagPreset/SelectPreset", "Выбор пресета", "Select Preset"), 13f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Left, new Color(0.84f, 0.84f, 0.82f, 1f));
            pdTitle.GetComponent<RectTransform>().offsetMin = new Vector2(10f, 0f);

            // Search box
            var searchBg = FastMenuWidgets.CreatePanel("SearchBg", _presetsDrawer.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Color(0.03f, 0.032f, 0.036f, 1f), new Color(0.24f, 0.25f, 0.26f, 0.9f));
            SetRect(searchBg, 0f, -40f, 286f, 28f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            var sArea = FastMenuWidgets.CreateRect("TextArea", searchBg.transform,
                Vector2.zero, Vector2.one, Color.clear);
            sArea.GetComponent<RectTransform>().offsetMin = new Vector2(8f, 2f);
            sArea.GetComponent<RectTransform>().offsetMax = new Vector2(-24f, -2f);
            sArea.AddComponent<RectMask2D>();
            var sPlaceholder = FastMenuWidgets.CreateText(sArea.transform, _font,
                Loc.Eft("UI/MagPreset/SearchPlaceholder", "Поиск по пресетам", "Search presets"), 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Left, new Color(0.5f, 0.5f, 0.48f, 0.85f));
            sPlaceholder.fontStyle = FontStyles.Italic;
            var sText = FastMenuWidgets.CreateText(sArea.transform, _font, "", 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Left, FastMenuWidgets.TextBeige);
            _presetSearchInput = searchBg.AddComponent<TMP_InputField>();
            _presetSearchInput.textViewport = sArea.GetComponent<RectTransform>();
            _presetSearchInput.textComponent = sText;
            _presetSearchInput.placeholder = sPlaceholder;
            _presetSearchInput.onValueChanged.AddListener(v =>
            {
                _presetSearch = v ?? "";
                RebuildPresetsList();
            });

            // Scroll viewport for presets (manual Y positioning, zero layout conflicts!)
            _presetsListContent = CreateCleanScrollView(_presetsDrawer.transform, "PresetsScroll",
                x: 8f, y: -76f, w: 290f, h: winH - 126f, anchor: new Vector2(0f, 1f), pivot: new Vector2(0f, 1f));

            // Footer: counter + "+ Новый"
            var pdFooter = FastMenuWidgets.CreateRect("Footer", _presetsDrawer.transform,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Color(0.06f, 0.065f, 0.07f, 1f));
            SetRect(pdFooter, 0f, 0f, 306f, 44f, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            MakeDivider(pdFooter.transform, 44f, 306f, anchorY: 0f);

            _presetCountText = FastMenuWidgets.CreateText(pdFooter.transform, _font, "0 / 30", 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Left, FastMenuWidgets.TextBeige);
            SetRect(_presetCountText.gameObject, 12f, 0f, 80f, 32f, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            var newBtn = FastMenuWidgets.CreateButton(pdFooter.transform, _font,
                Loc.T("+ Новый", "+ New"), 12f,
                new Color(0.14f, 0.15f, 0.16f, 1f), FastMenuWidgets.TextGold, () =>
                {
                    StartNewDraft();
                    RefreshAll();
                });
            SetRect(newBtn.gameObject, -10f, 0f, 120f, 30f, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            _presetsDrawer.SetActive(false);

            // 7. Ammo picker popup (Image 3 exact: compact 4-column icon grid!)
            _ammoPickerPanel = FastMenuWidgets.CreatePanel("AmmoPickerPanel", win.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Color(0.045f, 0.048f, 0.052f, 0.99f), new Color(0.28f, 0.29f, 0.30f, 0.98f));
            SetRect(_ammoPickerPanel, 0f, 0f, 312f, 240f, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f));
            _ammoPickerContent = CreateCleanScrollView(_ammoPickerPanel.transform, "AmmoGridScroll",
                x: 6f, y: -6f, w: 300f, h: 228f, anchor: new Vector2(0f, 1f), pivot: new Vector2(0f, 1f));
            _ammoPickerPanel.SetActive(false);

            // 8. Caliber dropdown popup (directly beneath the caliber bar, always on top!)
            _caliberPickerPanel = FastMenuWidgets.CreatePanel("CaliberPickerPanel", win.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Color(0.05f, 0.053f, 0.058f, 0.99f), new Color(0.32f, 0.33f, 0.35f, 0.98f));
            SetRect(_caliberPickerPanel, 0f, -118f, winW - 4f, 260f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            _caliberPickerContent = CreateCleanScrollView(_caliberPickerPanel.transform, "CaliberScroll",
                x: 4f, y: -4f, w: winW - 12f, h: 252f, anchor: new Vector2(0f, 1f), pivot: new Vector2(0f, 1f));
            _caliberPickerPanel.SetActive(false);
        }

        private static RectTransform CreateCleanScrollView(
            Transform parent, string name, float x, float y, float w, float h, Vector2 anchor, Vector2 pivot)
        {
            var srGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(RectMask2D));
            srGo.transform.SetParent(parent, false);
            var srRt = SetRect(srGo, x, y, w, h, anchor, pivot);
            srGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(srGo.transform, false);
            var cRt = contentGo.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.anchoredPosition = Vector2.zero;
            cRt.sizeDelta = new Vector2(0f, h);

            var sr = srGo.GetComponent<ScrollRect>();
            sr.viewport = srRt;
            sr.content = cRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 32f;

            return cRt;
        }

        private static GameObject MakeDivider(Transform parent, float y, float width, float anchorY = 1f)
        {
            var line = FastMenuWidgets.CreateRect("Divider", parent,
                new Vector2(0.5f, anchorY), new Vector2(0.5f, anchorY),
                new Color(0.24f, 0.25f, 0.26f, 0.98f));
            SetRect(line, 0f, y, width - 2f, 1f, new Vector2(0.5f, anchorY), new Vector2(0.5f, 0.5f));
            return line;
        }

        private static bool IsSlotTop(int slotIdx) => slotIdx >= SlotCount - _topCount;
        private static bool IsSlotBottom(int slotIdx) => slotIdx < _bottomCount;

        private static void MoveSlotUp(int slotIdx)
        {
            int loopStart = _bottomCount;
            int loopEnd = SlotCount - _topCount - 1;
            int loopCount = SlotCount - _topCount - _bottomCount;

            if (slotIdx == _bottomCount - 1 && _bottomCount > 0)
            {
                // Top-most BOTTOM slot -> promote to LOOP
                _bottomCount--;
            }
            else if (slotIdx == loopEnd && loopCount > 1 && _topCount < SlotCount - 1)
            {
                // Top-most LOOP slot -> promote to TOP
                _topCount++;
            }
            else if (slotIdx < SlotCount - 1)
            {
                // Swap with slot above inside same section
                (_slots[slotIdx], _slots[slotIdx + 1]) = (_slots[slotIdx + 1], _slots[slotIdx]);
            }

            SaveCurrentDraftToMemory();
            RefreshSlots();
        }

        private static void MoveSlotDown(int slotIdx)
        {
            int loopStart = _bottomCount;
            int loopCount = SlotCount - _topCount - _bottomCount;

            if (slotIdx == SlotCount - _topCount && _topCount > 0)
            {
                // Bottom-most TOP slot -> demote to LOOP
                _topCount--;
            }
            else if (slotIdx == loopStart && loopCount > 1 && _bottomCount < SlotCount - 1)
            {
                // Bottom-most LOOP slot -> demote to BOTTOM
                _bottomCount++;
            }
            else if (slotIdx > 0)
            {
                // Swap with slot below inside same section
                (_slots[slotIdx], _slots[slotIdx - 1]) = (_slots[slotIdx - 1], _slots[slotIdx]);
            }

            SaveCurrentDraftToMemory();
            RefreshSlots();
        }

        private static SlotRowUI BuildBulletSlotRow(Transform parent, int slotIdx, float topY, float winW, float rowH)
        {
            var ui = new SlotRowUI();
            var row = FastMenuWidgets.CreateRect($"BeltRow_{slotIdx}", parent,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Color.clear);
            SetRect(row, 0f, topY, winW - 20f, rowH, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            ui.Root = row;
            ui.RowBg = row.GetComponent<Image>();
            ui.RowBg.raycastTarget = false;

            // Role icon (updated dynamically in RefreshSlots)
            ui.RoleGlyph = FastMenuWidgets.CreateText(row.transform, _font, "≡", 22f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, new Color(0.76f, 0.75f, 0.70f, 0.9f));
            SetRect(ui.RoleGlyph.gameObject, 6f, 0f, 34f, rowH, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            // ▲ / ▼ arrow buttons on every slot for full EFT zone shifting + reordering
            float arrowW = 18f;
            float arrowH = 26f;
            ui.UpBtn = FastMenuWidgets.CreateButton(row.transform, _font, "▲", 8f,
                new Color(0.09f, 0.095f, 0.10f, 0.95f), FastMenuWidgets.TextDim, () => MoveSlotUp(slotIdx));
            SetRect(ui.UpBtn.gameObject, 44f, 14f, arrowW, arrowH, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            ui.DownBtn = FastMenuWidgets.CreateButton(row.transform, _font, "▼", 8f,
                new Color(0.09f, 0.095f, 0.10f, 0.95f), FastMenuWidgets.TextDim, () => MoveSlotDown(slotIdx));
            SetRect(ui.DownBtn.gameObject, 44f, -14f, arrowW, arrowH, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            // Bullet-shaped card
            var cardGo = new GameObject($"BulletCard_{slotIdx}", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(row.transform, false);
            SetRect(cardGo, 66f, 0f, winW - 96f, 64f, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            var cardImg = cardGo.GetComponent<Image>();
            cardImg.sprite = GetBulletCardSprite(outline: true);
            cardImg.type = Image.Type.Simple;
            cardImg.preserveAspect = false;

            // Ammo icon square + dropdown chevron (opens picker)
            var iconBtnGo = FastMenuWidgets.CreateRect("AmmoIconBtn", cardGo.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Color(0.045f, 0.048f, 0.052f, 1f));
            SetRect(iconBtnGo, 10f, 0f, 54f, 50f, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            var iconBtn = iconBtnGo.AddComponent<Button>();
            iconBtn.onClick.AddListener(() => OpenAmmoPicker(slotIdx));

            var iconOutline = iconBtnGo.AddComponent<Outline>();
            iconOutline.effectColor = new Color(0.28f, 0.29f, 0.30f, 0.9f);
            iconOutline.effectDistance = new Vector2(1f, -1f);

            var ammoImgGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            ammoImgGo.transform.SetParent(iconBtnGo.transform, false);
            var aiRt = ammoImgGo.GetComponent<RectTransform>();
            aiRt.anchorMin = Vector2.zero;
            aiRt.anchorMax = Vector2.one;
            aiRt.offsetMin = new Vector2(2f, 2f);
            aiRt.offsetMax = new Vector2(-2f, -2f);
            ui.AmmoIcon = ammoImgGo.GetComponent<Image>();
            ui.AmmoIcon.preserveAspect = true;
            ui.AmmoIcon.raycastTarget = false;

            var dropTab = FastMenuWidgets.CreateButton(cardGo.transform, _font, "▾", 10f,
                new Color(0.22f, 0.23f, 0.25f, 0.95f), Color.white, () => OpenAmmoPicker(slotIdx));
            SetRect(dropTab.gameObject, 64f, 0f, 14f, 50f, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));

            // Ammo name label (clicking also opens picker)
            var nameBtnGo = FastMenuWidgets.CreateRect("AmmoNameBtn", cardGo.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Color.clear);
            SetRect(nameBtnGo, 88f, 0f, 176f, 44f, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            var nameBtn = nameBtnGo.AddComponent<Button>();
            nameBtn.transition = Selectable.Transition.None;
            nameBtn.onClick.AddListener(() => OpenAmmoPicker(slotIdx));

            ui.AmmoName = FastMenuWidgets.CreateText(nameBtnGo.transform, _font, "", 13f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Left, new Color(0.88f, 0.87f, 0.84f, 1f));
            ui.AmmoName.raycastTarget = false;

            // Count controls: −  [Editable TMP_InputField]  +
            var minusBtn = FastMenuWidgets.CreateButton(cardGo.transform, _font, "−", 16f,
                Color.clear, FastMenuWidgets.TextDim, () =>
                {
                    int step = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? 5 : 1;
                    if (_slots[slotIdx].Template != null && _slots[slotIdx].Count > 0)
                    {
                        _slots[slotIdx].Count = Math.Max(0, _slots[slotIdx].Count - step);
                        if (_slots[slotIdx].Count == 0) _slots[slotIdx].Template = null;
                        SaveCurrentDraftToMemory();
                        RefreshSlots();
                    }
                });
            SetRect(minusBtn.gameObject, -112f, 0f, 24f, 32f, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));

            var cntBg = FastMenuWidgets.CreateRect("CountInputBg", cardGo.transform,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Color(0f, 0f, 0f, 0.01f));
            SetRect(cntBg, -68f, 0f, 46f, 32f, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            var cntArea = FastMenuWidgets.CreateRect("TextArea", cntBg.transform,
                Vector2.zero, Vector2.one, Color.clear);
            cntArea.AddComponent<RectMask2D>();
            var cntTxt = FastMenuWidgets.CreateText(cntArea.transform, _font, "0", 18f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, new Color(0.92f, 0.91f, 0.88f, 1f));
            ui.CountInput = cntBg.AddComponent<TMP_InputField>();
            ui.CountInput.textViewport = cntArea.GetComponent<RectTransform>();
            ui.CountInput.textComponent = cntTxt;
            ui.CountInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            ui.CountInput.characterLimit = 3;
            ui.CountInput.onEndEdit.AddListener(val =>
            {
                if (int.TryParse(val, out int parsed))
                {
                    parsed = Mathf.Clamp(parsed, 0, 999);
                    if (parsed == 0)
                    {
                        _slots[slotIdx].Count = 0;
                        _slots[slotIdx].Template = null;
                    }
                    else
                    {
                        if (_slots[slotIdx].Template == null && _availableAmmo.Count > 0)
                            _slots[slotIdx].Template = _availableAmmo[0];
                        _slots[slotIdx].Count = parsed;
                    }
                    SaveCurrentDraftToMemory();
                }
                RefreshSlots();
            });

            var plusBtn = FastMenuWidgets.CreateButton(cardGo.transform, _font, "+", 16f,
                Color.clear, FastMenuWidgets.TextBeige, () =>
                {
                    int step = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? 5 : 1;
                    if (_slots[slotIdx].Template == null && _availableAmmo.Count > 0)
                        _slots[slotIdx].Template = _availableAmmo[0];
                    if (_slots[slotIdx].Template != null)
                    {
                        _slots[slotIdx].Count = Math.Min(999, _slots[slotIdx].Count + step);
                        SaveCurrentDraftToMemory();
                        RefreshSlots();
                    }
                });
            SetRect(plusBtn.gameObject, -42f, 0f, 24f, 32f, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));

            return ui;
        }

        private static Item? GetOrCreatePreviewAmmoItem(AmmoTemplate? tpl)
        {
            if (tpl == null) return null;
            string key = tpl._id.ToString();
            if (_iconItemCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            try
            {
                var fromStorage = MagazinePresetController.Storage?.GetAmmoByTemplate(tpl._id);
                if (fromStorage != null)
                {
                    _iconItemCache[key] = fromStorage;
                    return fromStorage;
                }
            }
            catch { }

            try
            {
                if (Singleton<ItemFactory>.Instantiated)
                {
                    var created = Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true), key, null);
                    if (created != null)
                    {
                        _iconItemCache[key] = created;
                        return created;
                    }
                }
            }
            catch { }

            return null;
        }

        private static void StartNewDraft()
        {
            _selectedPreset = null;
            _isExistingPreset = false;
            _topCount = 1;
            _bottomCount = 1;
            for (int i = 0; i < SlotCount; i++)
                _slots[i] = new SlotDraft { Template = null, Count = 0 };

            if (_availableAmmo.Count > 0)
                _slots[2] = new SlotDraft { Template = _availableAmmo[0], Count = 1 };

            _draftName = "MAGAZINE LOADOUT";
            SaveCurrentDraftToMemory();
        }

        private static void LoadPresetIntoDraft(MagPreset preset, bool isExisting)
        {
            _selectedPreset = preset;
            _isExistingPreset = isExisting;
            _draftName = preset.Name ?? "MAGAZINE LOADOUT";
            _topCount = Mathf.Clamp(preset.TopCount, 0, SlotCount - 1);
            _bottomCount = Mathf.Clamp(preset.BottomCount, 0, SlotCount - 1 - _topCount);

            for (int i = 0; i < SlotCount; i++)
            {
                _slots[i] = new SlotDraft { Template = null, Count = 0 };
                if (preset.Items != null && i < preset.Items.Count && preset.Items[i] != null)
                {
                    var item = preset.Items[i];
                    var tpl = MagazinePresetController.GetAmmoTemplate(item.TemplateId);
                    if (tpl != null && item.Count > 0)
                        _slots[i] = new SlotDraft { Template = tpl, Count = item.Count };
                }
            }
            SaveCurrentDraftToMemory();
        }

        private static void RefreshAll()
        {
            if (_rootGo == null) return;

            if (_nameInput != null && _nameInput.text != _draftName)
                _nameInput.SetTextWithoutNotify(_draftName);

            if (_caliberBtnText != null)
                _caliberBtnText.text = MagazinePresetController.GetCaliberDisplayName(_caliber);

            if (_footerMagIcon != null && _targetMags.Count > 0)
            {
                CustomDragState.BindItemIcon(_footerMagIcon, _targetMags[0], Color.white);
            }

            if (_applyBtnText != null)
            {
                int n = _targetMags.Count;
                string baseLbl = Loc.Eft("UI/MagPreset/Load", "Зарядить магазины", "Load magazines");
                _applyBtnText.text = $"{baseLbl} x {n}";
            }

            RefreshSlots();
            if (_presetsPanelOpen) RebuildPresetsList();
        }

        private static void RefreshSlots()
        {
            // Reposition divider lines dynamically based on _topCount / _bottomCount
            float topDividerY = -133f - _topCount * 88f + 7f;
            float botDividerY = -133f - (SlotCount - _bottomCount) * 88f + 7f;
            if (_dividerTopLoop != null)
            {
                _dividerTopLoop.SetActive(_topCount > 0);
                _dividerTopLoop.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, topDividerY);
            }
            if (_dividerLoopBottom != null)
            {
                _dividerLoopBottom.SetActive(_bottomCount > 0);
                _dividerLoopBottom.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, botDividerY);
            }

            bool loopValid = ValidateLoop();
            for (int i = 0; i < SlotCount; i++)
            {
                var ui = _slotRows[i];
                if (ui == null) continue;

                bool isTop = IsSlotTop(i);
                bool isBottom = IsSlotBottom(i);
                bool isLoop = !isTop && !isBottom;
                ui.RoleGlyph.text = isTop ? "╤" : (isBottom ? "╧" : "≡");
                ui.UpBtn.gameObject.SetActive(i < SlotCount - 1);
                ui.DownBtn.gameObject.SetActive(i > 0);
                // Highlight empty LOOP section in dark red like vanilla EFT
                if (ui.RowBg != null)
                    ui.RowBg.color = (isLoop && !loopValid)
                        ? new Color(0.36f, 0.06f, 0.06f, 0.35f)
                        : Color.clear;

                var draft = _slots[i];
                if (draft.Template != null && draft.Count > 0)
                {
                    ui.AmmoName.text = MagazinePresetController.GetAmmoFullName(draft.Template._id);
                    ui.AmmoName.color = new Color(0.90f, 0.89f, 0.86f, 1f);
                    ui.CountInput.SetTextWithoutNotify(draft.Count.ToString());

                    var preview = GetOrCreatePreviewAmmoItem(draft.Template);
                    if (preview != null)
                    {
                        ui.AmmoIcon.enabled = true;
                        CustomDragState.BindItemIcon(ui.AmmoIcon, preview, Color.white);
                    }
                    else
                    {
                        ui.AmmoIcon.enabled = false;
                    }
                }
                else
                {
                    ui.AmmoName.text = Loc.T("— Пусто —", "— Empty —");
                    ui.AmmoName.color = FastMenuWidgets.TextDim;
                    ui.CountInput.SetTextWithoutNotify("0");
                    ui.AmmoIcon.enabled = false;
                    ui.AmmoIcon.sprite = null;
                }
            }

            UpdateButtonsState();
        }

        private static bool ValidateLoop()
        {
            int loopStart = _bottomCount;
            int loopEnd = SlotCount - _topCount - 1;
            for (int i = loopStart; i <= loopEnd; i++)
            {
                if (i >= 0 && i < SlotCount && _slots[i].Template != null && _slots[i].Count > 0)
                    return true;
            }
            return false;
        }

        private static List<(string TemplateId, int NeedCount)> ComputeMissingAmmoForPurchase()
        {
            var result = new List<(string TemplateId, int NeedCount)>();
            if (_invController == null || _targetMags.Count == 0 || !ValidateLoop()) return result;

            var draftSlots = new List<(string TplId, int Count)>(SlotCount);
            for (int i = 0; i < SlotCount; i++)
            {
                var s = _slots[i];
                if (s.Template != null && s.Count > 0)
                    draftSlots.Add((s.Template._id.ToString(), s.Count));
                else
                    draftSlots.Add(("", 0));
            }

            var totalNeeded = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var mag in _targetMags)
            {
                if (mag == null || mag.Count >= mag.MaxCount) continue;
                var plan = MagazinePresetController.ExpandSlotsToPlan(mag.MaxCount, _topCount, _bottomCount, draftSlots);
                int alreadyLoaded = mag.Count;
                for (int i = alreadyLoaded; i < plan.Count && i < mag.MaxCount; i++)
                {
                    string tplId = plan[i];
                    totalNeeded.TryGetValue(tplId, out int cur);
                    totalNeeded[tplId] = cur + 1;
                }
            }

            foreach (var kv in totalNeeded)
            {
                int avail = MagazinePresetController.CountAvailableAmmoGlobally(_invController, kv.Key, _inRaid);
                int shortage = kv.Value - avail;
                if (shortage > 0)
                    result.Add((kv.Key, shortage));
            }

            return result;
        }

        private static void UpdateButtonsState()
        {
            bool loopValid = ValidateLoop();
            var allPresets = MagazinePresetController.GetAllPresets();
            var calPresets = MagazinePresetController.GetPresetsForCaliber(_caliber);
            bool totalLimitReached = !_isExistingPreset && allPresets.Count >= MagBuildsStorage.MAX_PRESETS_COUNT;
            bool caliberLimitReached = !_isExistingPreset && calPresets.Count >= MagBuildsStorage.MAX_PRESETS_PER_CALIBER_COUNT;

            bool canSave = loopValid && !totalLimitReached && !caliberLimitReached;
            if (_saveBtn != null)
            {
                _saveBtn.interactable = canSave;
                var img = _saveBtn.GetComponent<Image>();
                if (img != null)
                    img.color = canSave ? new Color(0.11f, 0.12f, 0.13f, 1f) : new Color(0.08f, 0.08f, 0.085f, 0.55f);
            }

            bool hasIncompleteMag = _targetMags.Any(m => m != null && m.Count < m.MaxCount);
            bool canLoad = loopValid && hasIncompleteMag;
            if (_applyBtn != null)
            {
                _applyBtn.interactable = canLoad;
                var img = _applyBtn.GetComponent<Image>();
                if (img != null)
                    img.color = canLoad ? new Color(0.16f, 0.17f, 0.175f, 1f) : new Color(0.09f, 0.09f, 0.095f, 0.55f);
            }

            if (_validationText != null)
            {
                if (!loopValid)
                    _validationText.text = Loc.Eft("UI/MagPreset/EmptyLoop", "В цикле должен быть хотя бы один патрон", "At least one round is required in loop");
                else if (totalLimitReached)
                    _validationText.text = Loc.Eft("MagPreset/Tooltip/TotalLimitReached", "Достигнут лимит пресетов (30)", "Preset limit reached (30)");
                else if (caliberLimitReached)
                    _validationText.text = Loc.Eft("MagPreset/Tooltip/CaliberLimitReached", "Достигнут лимит пресетов для калибра", "Caliber preset limit reached");
                else
                    _validationText.text = "";
            }

            // Show "Buy missing" button in stash when ammo shortage exists
            var missing = (!_inRaid && loopValid) ? ComputeMissingAmmoForPurchase() : new List<(string, int)>();
            bool showBuy = !_inRaid && missing.Count > 0;
            if (_buyMissingBtn != null)
            {
                _buyMissingBtn.gameObject.SetActive(showBuy);
                if (showBuy)
                {
                    int totalShort = missing.Sum(x => x.Item2);
                    var txt = _buyMissingBtn.GetComponentInChildren<TextMeshProUGUI>();
                    if (txt != null) txt.text = Loc.T($"Докупить ({totalShort})", $"Buy ({totalShort})");
                }
            }
            if (_applyBtn != null)
            {
                var rt = _applyBtn.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(showBuy ? (520f - 236f) : (520f - 124f), 38f);
            }
        }

        private static void OnBuyMissingClicked()
        {
            if (_invController == null || _rootGo == null) return;
            var missing = ComputeMissingAmmoForPurchase();
            if (missing.Count == 0)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Все патроны уже в наличии", "All ammo is already in stash"));
                return;
            }

            CustomMissingBuyWindow.Open(
                Loc.Eft("MagPreset/HasMissingItems", "Докупка патронов для пресета", "Buy missing ammo"),
                missing,
                _invController,
                _rootGo.transform,
                _font,
                onCompleted: async _ =>
                {
                    await System.Threading.Tasks.Task.CompletedTask;
                    RefreshSlots();
                },
                actionLabel: Loc.T("КУПИТЬ", "BUY"),
                onClosed: () => RefreshSlots());
        }

        private static void RebuildPresetsList()
        {
            if (_presetsListContent == null) return;
            foreach (Transform ch in _presetsListContent)
                UnityEngine.Object.Destroy(ch.gameObject);

            var allPresets = MagazinePresetController.GetAllPresets();
            if (_presetCountText != null)
                _presetCountText.text = $"{allPresets.Count} / 30";

            string filter = (_presetSearch ?? "").Trim();
            var list = allPresets
                .Where(p => string.IsNullOrEmpty(filter) ||
                            (p.Name?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                            MagazinePresetController.GetCaliberDisplayName(p.Caliber).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(p => p.Name)
                .ToList();

            const float rowH = 34f;
            const float gap = 4f;
            float totalH = list.Count == 0 ? 50f : list.Count * (rowH + gap);
            _presetsListContent.sizeDelta = new Vector2(0f, totalH);
            _presetsListContent.anchoredPosition = Vector2.zero;

            if (list.Count == 0)
            {
                var empty = FastMenuWidgets.CreateText(_presetsListContent, _font,
                    Loc.T("Нет сохранённых пресетов", "No saved presets"), 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                SetRect(empty.gameObject, 0f, -6f, 276f, 36f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
                return;
            }

            float curY = 0f;
            foreach (var p in list)
            {
                var cap = p;
                bool active = _selectedPreset != null && _selectedPreset.Id == p.Id;
                string calName = MagazinePresetController.GetCaliberDisplayName(p.Caliber);

                var rowGo = FastMenuWidgets.CreatePanel($"PresetRow_{p.Id}", _presetsListContent,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    active ? new Color(0.18f, 0.16f, 0.10f, 1f) : new Color(0.085f, 0.09f, 0.095f, 1f),
                    active ? FastMenuWidgets.TextGold : new Color(0.22f, 0.23f, 0.24f, 0.85f));
                SetRect(rowGo, 2f, curY, 284f, rowH, new Vector2(0f, 1f), new Vector2(0f, 1f));

                var selBtn = rowGo.AddComponent<Button>();
                selBtn.onClick.AddListener(() =>
                {
                    _caliber = cap.Caliber;
                    _availableAmmo = MagazinePresetController.GetAvailableAmmoTemplates(cap.Caliber);
                    MagazinePresetController.SetActivePreset(cap);
                    LoadPresetIntoDraft(cap, isExisting: true);
                    RefreshAll();
                });

                var lbl = FastMenuWidgets.CreateText(rowGo.transform, _font,
                    $"✎  {p.Name} <color=#8C8A7A>({calName})</color>", 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Left,
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige);
                var lrt = lbl.GetComponent<RectTransform>();
                lrt.offsetMin = new Vector2(8f, 0f);
                lrt.offsetMax = new Vector2(-34f, 0f);
                lbl.raycastTarget = false;

                var delBtn = FastMenuWidgets.CreateButton(rowGo.transform, _font,
                    "✕", 11f,
                    new Color(0.32f, 0.10f, 0.09f, 1f), Color.white,
                    () => DeletePresetAsync(cap));
                SetRect(delBtn.gameObject, -3f, 0f, 26f, 26f, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));

                curY -= (rowH + gap);
            }
        }

        private static void OpenAmmoPicker(int slotIdx)
        {
            if (_ammoPickerPanel == null || _ammoPickerContent == null) return;
            if (_pickerOpenSlot == slotIdx && _ammoPickerPanel.activeSelf)
            {
                _ammoPickerPanel.SetActive(false);
                _pickerOpenSlot = -1;
                return;
            }

            _pickerOpenSlot = slotIdx;
            if (_caliberPickerPanel != null) _caliberPickerPanel.SetActive(false);

            // Always ensure ammo list is populated for current caliber (handles first-open edge cases)
            if (_availableAmmo.Count == 0 && !string.IsNullOrEmpty(_caliber))
                _availableAmmo = MagazinePresetController.GetAvailableAmmoTemplates(_caliber);
            if (_availableAmmo.Count == 0 && _targetMags.Count > 0 && Singleton<ItemFactory>.Instantiated)
            {
                var templates = Singleton<ItemFactory>.Instance?.ItemTemplates;
                var filters = _targetMags[0].Cartridges?.Filters;
                if (templates != null && filters != null)
                {
                    var seen = new HashSet<MongoID>();
                    foreach (var f in filters)
                    {
                        if (f?.Filter == null) continue;
                        foreach (var tid in f.Filter)
                        {
                            if (templates.TryGetValue(tid, out var t) && t is AmmoTemplate at && seen.Add(at._id))
                                _availableAmmo.Add(at);
                        }
                    }
                    _availableAmmo = _availableAmmo
                        .OrderByDescending(a => a.PenetrationPower)
                        .ThenByDescending(a => a.Damage)
                        .ToList();
                }
            }

            foreach (Transform ch in _ammoPickerContent)
                UnityEngine.Object.Destroy(ch.gameObject);

            // Build 4-column icon grid matching EFT Image 3:
            // [shortName top-left] [centered ammo icon] [×avail bottom-right]
            const int cols = 4;
            const float cell = 72f;
            const float gap = 4f;
            int totalCells = _availableAmmo.Count + 1; // +1 for ПУСТО
            int rows = (totalCells + cols - 1) / cols;
            float panelW = cols * cell + (cols - 1) * gap + 12f;
            float panelH = Mathf.Clamp(rows * cell + Math.Max(0, rows - 1) * gap + 12f, 84f, 380f);

            var winRt = _rootGo!.transform.Find("WindowPanel")?.GetComponent<RectTransform>();
            var rowUi = _slotRows[slotIdx];
            float posY = 0f;
            if (rowUi != null && winRt != null)
            {
                posY = rowUi.Root.GetComponent<RectTransform>().anchoredPosition.y - 36f;
                float minY = -winRt.sizeDelta.y + panelH * 0.5f + 20f;
                float maxY = -panelH * 0.5f - 20f;
                posY = Mathf.Clamp(posY, minY, maxY);
            }

            SetRect(_ammoPickerPanel, 2f, posY, panelW, panelH, new Vector2(0f, 1f), new Vector2(1f, 0.5f));
            var scrollGo = _ammoPickerPanel.transform.Find("AmmoGridScroll")?.gameObject;
            if (scrollGo != null)
                SetRect(scrollGo, 6f, -6f, panelW - 12f, panelH - 12f, new Vector2(0f, 1f), new Vector2(0f, 1f));

            float contentH = rows * cell + Math.Max(0, rows - 1) * gap;
            _ammoPickerContent.sizeDelta = new Vector2(0f, contentH);
            _ammoPickerContent.anchoredPosition = Vector2.zero;

            void PlaceCell(int idx, string topLabel, AmmoTemplate? tpl, int avail)
            {
                int col = idx % cols;
                int row = idx / cols;
                float cx = col * (cell + gap);
                float cy = -row * (cell + gap);

                var cellGo = FastMenuWidgets.CreatePanel($"Cell_{idx}", _ammoPickerContent,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    tpl == null ? new Color(0.05f, 0.052f, 0.056f, 1f) : new Color(0.08f, 0.085f, 0.09f, 1f),
                    new Color(0.28f, 0.29f, 0.30f, 0.9f));
                SetRect(cellGo, cx, cy, cell, cell, new Vector2(0f, 1f), new Vector2(0f, 1f));

                var btn = cellGo.AddComponent<Button>();
                btn.onClick.AddListener(() =>
                {
                    if (_pickerOpenSlot >= 0 && _pickerOpenSlot < SlotCount)
                    {
                        if (tpl == null)
                        {
                            _slots[_pickerOpenSlot] = new SlotDraft { Template = null, Count = 0 };
                        }
                        else
                        {
                            int cur = _slots[_pickerOpenSlot].Count;
                            _slots[_pickerOpenSlot] = new SlotDraft
                            {
                                Template = tpl,
                                Count = cur > 0 ? cur : 1
                            };
                        }
                    }
                    _ammoPickerPanel.SetActive(false);
                    _pickerOpenSlot = -1;
                    RefreshSlots();
                });

                if (tpl != null)
                {
                    var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                    icoGo.transform.SetParent(cellGo.transform, false);
                    var icoRt = icoGo.GetComponent<RectTransform>();
                    icoRt.anchorMin = Vector2.zero;
                    icoRt.anchorMax = Vector2.one;
                    icoRt.offsetMin = new Vector2(6f, 6f);
                    icoRt.offsetMax = new Vector2(-6f, -14f);
                    var icoImg = icoGo.GetComponent<Image>();
                    icoImg.preserveAspect = true;
                    icoImg.raycastTarget = false;
                    var prev = GetOrCreatePreviewAmmoItem(tpl);
                    if (prev != null)
                        CustomDragState.BindItemIcon(icoImg, prev, avail > 0 ? Color.white : new Color(0.65f, 0.65f, 0.65f, 0.85f));
                }

                var lbl = FastMenuWidgets.CreateText(cellGo.transform, _font, topLabel, 10.5f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft,
                    tpl == null ? FastMenuWidgets.TextDim : new Color(0.92f, 0.91f, 0.88f, 1f));
                var lrt = lbl.GetComponent<RectTransform>();
                lrt.offsetMin = new Vector2(4f, 4f);
                lrt.offsetMax = new Vector2(-3f, -3f);
                lbl.raycastTarget = false;

                if (tpl != null)
                {
                    var cnt = FastMenuWidgets.CreateText(cellGo.transform, _font,
                        avail > 0 ? $"×{avail}" : "", 9.5f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                    var crt = cnt.GetComponent<RectTransform>();
                    crt.offsetMin = new Vector2(2f, 2f);
                    crt.offsetMax = new Vector2(-4f, -2f);
                    cnt.raycastTarget = false;
                }
            }

            PlaceCell(0, Loc.Eft("EMPTY", "ПУСТО", "EMPTY"), null, 0);
            for (int i = 0; i < _availableAmmo.Count; i++)
            {
                var at = _availableAmmo[i];
                int avail = _invController != null
                    ? MagazinePresetController.CountAvailableAmmoGlobally(_invController, at._id.ToString(), _inRaid)
                    : 0;
                PlaceCell(i + 1, MagazinePresetController.GetAmmoShortName(at._id), at, avail);
            }

            _ammoPickerPanel.SetActive(true);
            _ammoPickerPanel.transform.SetAsLastSibling();
        }

        private static void ToggleCaliberPicker()
        {
            if (_caliberPickerPanel == null || _caliberPickerContent == null) return;
            if (_caliberPickerPanel.activeSelf)
            {
                _caliberPickerPanel.SetActive(false);
                return;
            }

            if (_ammoPickerPanel != null) _ammoPickerPanel.SetActive(false);
            _pickerOpenSlot = -1;

            foreach (Transform ch in _caliberPickerContent)
                UnityEngine.Object.Destroy(ch.gameObject);

            var calibers = MagazinePresetController.GetAllAvailableCalibers();
            if (calibers.Count == 0 && !string.IsNullOrEmpty(_caliber))
                calibers.Add(_caliber);

            const float rowH = 30f;
            const float gap = 2f;
            float totalH = calibers.Count * (rowH + gap);
            _caliberPickerContent.sizeDelta = new Vector2(0f, totalH);
            _caliberPickerContent.anchoredPosition = Vector2.zero;

            float curY = 0f;
            foreach (var cal in calibers)
            {
                string capCal = cal;
                bool active = string.Equals(capCal, _caliber, StringComparison.OrdinalIgnoreCase);
                var btn = FastMenuWidgets.CreateButton(_caliberPickerContent, _font,
                    MagazinePresetController.GetCaliberDisplayName(capCal), 13f,
                    active ? FastMenuWidgets.BtnActive : new Color(0.085f, 0.09f, 0.095f, 1f),
                    active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige,
                    () =>
                    {
                        _caliber = capCal;
                        _availableAmmo = MagazinePresetController.GetAvailableAmmoTemplates(capCal);
                        _caliberPickerPanel.SetActive(false);
                        var p = MagazinePresetController.GetActivePresetForCaliber(capCal);
                        if (p != null) LoadPresetIntoDraft(p, isExisting: true);
                        else StartNewDraft();
                        RefreshAll();
                    });
                SetRect(btn.gameObject, 2f, curY, 500f, rowH, new Vector2(0f, 1f), new Vector2(0f, 1f));
                curY -= (rowH + gap);
            }

            _caliberPickerPanel.SetActive(true);
            _caliberPickerPanel.transform.SetAsLastSibling();
        }

        private static MagPreset? BuildPresetFromDraft()
        {
            var storage = MagazinePresetController.Storage;
            if (storage == null || string.IsNullOrEmpty(_caliber)) return null;

            bool hasAny = false;
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i].Template != null && _slots[i].Count > 0)
                {
                    hasAny = true;
                    break;
                }
            }
            if (!hasAny) return null;

            MagPreset preset;
            if (_isExistingPreset && _selectedPreset != null)
            {
                preset = _selectedPreset;
            }
            else
            {
                preset = storage.CreateNewPreset();
                preset.SetCaliber(_caliber);
            }

            string cleanName = (_draftName ?? "").Trim();
            if (string.IsNullOrEmpty(cleanName))
                cleanName = $"{MagazinePresetController.GetCaliberDisplayName(_caliber)} Preset";
            preset.SetName(cleanName, forced: true);

            for (int i = 0; i < SlotCount; i++)
            {
                var s = _slots[i];
                if (s.Template != null && s.Count > 0)
                    preset.SetItem(s.Template, (ushort)Math.Min(s.Count, ushort.MaxValue), i);
                else
                    preset.RemoveItem(i);
            }
            preset._topCount = _topCount;
            preset._bottomCount = _bottomCount;

            SaveCurrentDraftToMemory();
            return preset;
        }

        private static async void OnSaveClicked()
        {
            var storage = MagazinePresetController.Storage;
            if (storage == null) return;

            if (!ValidateLoop())
            {
                FastMenuUI.ShowBottomRightToast(Loc.Eft("UI/MagPreset/EmptyLoop", "В цикле должен быть хотя бы один патрон", "At least one round is required in loop"));
                return;
            }

            var preset = BuildPresetFromDraft();
            if (preset == null)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Добавьте хотя бы один тип патронов", "Add at least one ammo type"));
                return;
            }

            try
            {
                var result = await storage.SavePreset(preset, _isExistingPreset);
                if (result.Succeed)
                {
                    _selectedPreset = preset;
                    _isExistingPreset = true;
                    MagazinePresetController.SetActivePreset(preset);
                    FastMenuUI.ShowBottomRightToast(Loc.T($"Пресет «{preset.Name}» сохранён", $"Preset «{preset.Name}» saved"));
                }
                else
                {
                    FastMenuPlugin.Log.LogWarning($"[MagLoadoutWindow] SavePreset failed: {result.Error}");
                    FastMenuUI.ShowBottomRightToast(Loc.T("Не удалось сохранить пресет", "Failed to save preset"));
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[MagLoadoutWindow] SavePreset error: {ex}");
            }

            RefreshAll();
        }

        private static async void DeletePresetAsync(MagPreset target)
        {
            var storage = MagazinePresetController.Storage;
            if (storage == null || target == null) return;

            try
            {
                string delName = target.Name;
                var res = await storage.DeletePreset(target.Id);
                if (res.Succeed)
                {
                    FastMenuUI.ShowBottomRightToast(Loc.T($"Пресет «{delName}» удалён", $"Preset «{delName}» deleted"));
                    if (_selectedPreset != null && _selectedPreset.Id == target.Id)
                    {
                        var next = MagazinePresetController.GetPresetsForCaliber(_caliber).FirstOrDefault();
                        if (next != null) LoadPresetIntoDraft(next, isExisting: true);
                        else StartNewDraft();
                    }
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[MagLoadoutWindow] DeletePreset error: {ex}");
            }

            RefreshAll();
        }

        private static void OnApplyClicked()
        {
            if (_invController == null || _targetMags.Count == 0) return;

            if (!ValidateLoop())
            {
                FastMenuUI.ShowBottomRightToast(Loc.Eft("UI/MagPreset/EmptyLoop", "В цикле должен быть хотя бы один патрон", "At least one round is required in loop"));
                return;
            }

            // In stash/menu: strict EFT behavior — if any ammo is missing, open buy window instead of skipping rounds
            if (!_inRaid)
            {
                var missing = ComputeMissingAmmoForPurchase();
                if (missing.Count > 0)
                {
                    OnBuyMissingClicked();
                    return;
                }
            }

            var preset = BuildPresetFromDraft();
            if (preset == null)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Настройте хотя бы один слот ленты", "Configure at least one belt slot"));
                return;
            }

            MagazinePresetController.ApplyPresetToMagazines(_invController, _targetMags, preset, _inRaid);
            if (_inRaid) Close();
        }
    }
}
