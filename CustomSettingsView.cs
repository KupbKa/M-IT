using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI.Builds;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomSettingsView : MonoBehaviour
    {
        public Action? OnCloseRequested;
        public bool EnableDrag;
        private TMP_FontAsset? _font;
        private RectTransform _listContent = null!;
        private Button _allBtn = null!;
        private Button _ctrlBtn = null!;
        private Button _postFxBtn = null!;
        private Button _modsBtn = null!;
        private Button _infoBtn = null!;
        private Button? _fikaBtn;
        private Button? _defBtn;
        private TextMeshProUGUI _statusText = null!;
        private TMP_InputField? _searchInput;
        private string _searchQuery = "";
        private int _settingsTab; // 0 = All, 1 = Controls, 2 = PostFX, 3 = Mods, 4 = Info
        private readonly HashSet<string> _expandedModGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _expandedModSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static bool IsListeningForKey { get; private set; }
        private ScrollRect? _scrollRect;
        private EFT.InputSystem.InputSource? _listeningTempSource;
        private EFT.InputSystem.EGameKey _listeningGameKey;
        private Action<EFT.InputSystem.InputSource>? _listeningSourceCallback;
        private TextMeshProUGUI? _listeningLabel;
        private int _listenStartFrame;
        private bool _waitInitialMouseUp;
        private int _selectedMicIdx;
        private bool _micTesting;
        private AudioSource? _micAudio;
        private AudioClip? _micClip;
        private RectTransform? _micMeterFill;
        private TextMeshProUGUI? _micTestBtnTxt;

        private static GameObject AddResizeEdge(Transform parent, RectTransform target, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta, int dirX, int dirY)
        {
            var go = FastMenuWidgets.CreateRect(name, parent, anchorMin, anchorMax, Color.clear);
            var rt = go.GetComponent<RectTransform>();
            rt.pivot = pivot;
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = Vector2.zero;
            var h = go.AddComponent<SettingsResizeHandle>();
            h.TargetWindow = target;
            h.DirX = dirX;
            h.DirY = dirY;
            return go;
        }

        public void Init(TMP_FontAsset? font)
        {
            _font = font;
            var panel = FastMenuWidgets.CreatePanel("SettingsPanel", transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            if (EnableDrag)
            {
                var targetRt = (transform as RectTransform)!;
                var dragBar = FastMenuWidgets.CreateRect("SettingsDragBar", panel.transform,
                    new Vector2(0f, 0.92f), new Vector2(1f, 1f), Color.clear);
                dragBar.transform.SetAsFirstSibling();
                dragBar.AddComponent<CustomWindowDragHeader>().TargetWindow = targetRt;

                AddResizeEdge(panel.transform, targetRt, "ResizeLeft", new Vector2(0f, 0.02f), new Vector2(0f, 0.98f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), -1, 0);
                AddResizeEdge(panel.transform, targetRt, "ResizeRight", new Vector2(1f, 0.02f), new Vector2(1f, 0.98f), new Vector2(1f, 0.5f), new Vector2(10f, 0f), 1, 0);
                AddResizeEdge(panel.transform, targetRt, "ResizeBottom", new Vector2(0.02f, 0f), new Vector2(0.98f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), 0, -1);
                AddResizeEdge(panel.transform, targetRt, "ResizeTop", new Vector2(0.02f, 1f), new Vector2(0.98f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 10f), 0, 1);
                var corner = AddResizeEdge(panel.transform, targetRt, "ResizeBR", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(18f, 18f), 1, -1);
                corner.GetComponent<Image>().color = new Color(0.75f, 0.70f, 0.45f, 0.35f);
            }

            // Top bar: compact buttons hugging text [ВСЕ НАСТРОЙКИ] [УПРАВЛЕНИЕ] ... [СОХРАНИТЬ]
            var leftBar = new GameObject("SettingsLeftBtns", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            leftBar.transform.SetParent(panel.transform, false);
            var lbrt = leftBar.GetComponent<RectTransform>();
            lbrt.anchorMin = new Vector2(0.02f, 0.925f);
            lbrt.anchorMax = new Vector2(0.49f, 0.980f);
            lbrt.offsetMin = Vector2.zero;
            lbrt.offsetMax = Vector2.zero;
            var lhlg = leftBar.GetComponent<HorizontalLayoutGroup>();
            lhlg.spacing = 6f;
            lhlg.childControlWidth = true;
            lhlg.childControlHeight = true;
            lhlg.childForceExpandWidth = false;
            lhlg.childForceExpandHeight = true;

            _allBtn = FastMenuWidgets.CreateButton(leftBar.transform, _font, Loc.T("ВСЕ НАСТРОЙКИ", "ALL SETTINGS"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => { _settingsTab = 0; RebuildList(); });
            FitButtonToText(_allBtn);

            _ctrlBtn = FastMenuWidgets.CreateButton(leftBar.transform, _font, Loc.Eft("CONTROLS"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => { _settingsTab = 1; RebuildList(); });
            FitButtonToText(_ctrlBtn);

            _postFxBtn = FastMenuWidgets.CreateButton(leftBar.transform, _font, "POSTFX", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => { _settingsTab = 2; RebuildList(); });
            FitButtonToText(_postFxBtn);

            _modsBtn = FastMenuWidgets.CreateButton(leftBar.transform, _font, Loc.Eft("APCTab/Mods"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => { _settingsTab = 3; RebuildList(); });
            FitButtonToText(_modsBtn);

            _infoBtn = FastMenuWidgets.CreateButton(leftBar.transform, _font, Loc.T("ИНФОРМАЦИЯ", "INFO"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => { _settingsTab = 4; RebuildList(); });
            FitButtonToText(_infoBtn);

            _statusText = FastMenuWidgets.CreateText(panel.transform, _font, "", 12f,
                new Vector2(0.675f, 0.925f), new Vector2(0.765f, 0.980f),
                TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);

            float searchMaxX = OnCloseRequested != null ? 0.945f : 0.985f;
            _searchInput = FastMenuWidgets.CreateInputField(panel.transform, _font,
                Loc.T("Поиск в разделе...", "Search in tab..."), 11.5f,
                new Vector2(0.775f, 0.928f), new Vector2(searchMaxX, 0.977f));
            _searchInput.onValueChanged.AddListener(q =>
            {
                _searchQuery = q ?? "";
                ApplySearchFilter();
            });

            var centerBar = new GameObject("SettingsCenterBtn", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            centerBar.transform.SetParent(panel.transform, false);
            var cbrt = centerBar.GetComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0.49f, 0.925f);
            cbrt.anchorMax = new Vector2(0.67f, 0.980f);
            cbrt.offsetMin = Vector2.zero;
            cbrt.offsetMax = Vector2.zero;
            var chlg = centerBar.GetComponent<HorizontalLayoutGroup>();
            chlg.spacing = 6f;
            chlg.childAlignment = TextAnchor.MiddleCenter;
            chlg.childControlWidth = true;
            chlg.childControlHeight = true;
            chlg.childForceExpandWidth = false;
            chlg.childForceExpandHeight = true;

            if (!CustomDragState.IsActuallyInRaid)
            {
                _fikaBtn = FastMenuWidgets.CreateButton(centerBar.transform, _font, Loc.T("УСТАНОВИТЬ FIKA", "INSTALL FIKA"), 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, ShowFikaInstallerPopup);
                FitButtonToText(_fikaBtn);
            }

            _defBtn = FastMenuWidgets.CreateButton(centerBar.transform, _font, Loc.T("ПО УМОЛЧАНИЮ", "RESET DEFAULTS"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, ShowResetConfirmPopup);
            FitButtonToText(_defBtn);

            if (OnCloseRequested != null)
            {
                var closeBtn = FastMenuWidgets.CreateButton(panel.transform, _font, "X", 12.5f,
                    FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => OnCloseRequested?.Invoke());
                var xrt = closeBtn.GetComponent<RectTransform>();
                xrt.anchorMin = new Vector2(0.985f, 0.9525f);
                xrt.anchorMax = new Vector2(0.985f, 0.9525f);
                xrt.pivot = new Vector2(1f, 0.5f);
                xrt.anchoredPosition = Vector2.zero;
                var xTmp = closeBtn.GetComponentInChildren<TextMeshProUGUI>();
                float xw = xTmp != null ? xTmp.preferredWidth + 14f : 28f;
                xrt.sizeDelta = new Vector2(xw, 28f);
            }

            var scrollHost = FastMenuWidgets.CreateRect("SettingsScrollHost", panel.transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.905f), Color.clear);
            var (sr, content) = FastMenuWidgets.CreateVerticalScroll(scrollHost.transform, "SettingsScroll");
            _scrollRect = sr;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            if (sr.verticalScrollbar != null)
            {
                var sbrt = sr.verticalScrollbar.GetComponent<RectTransform>();
                if (sbrt != null)
                {
                    sbrt.offsetMin = new Vector2(-16f, 4f);
                    sbrt.offsetMax = new Vector2(-2f, -4f);
                }
            }
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            _listContent = content;
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 4, 4);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RebuildList();
        }

        private static void FitButtonToText(Button btn)
        {
            var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
            float w = tmp != null ? tmp.preferredWidth + 14f : 90f;
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = w;
            le.minWidth = w;
        }

        private void CancelKeyListening()
        {
            IsListeningForKey = false;
            _listeningSourceCallback = null;
            _listeningTempSource = null;
            _listeningLabel = null;
            _waitInitialMouseUp = false;
            if (_scrollRect != null) _scrollRect.enabled = true;
        }

        private void StartKeyListening(
            EFT.InputSystem.EGameKey gameKey,
            TextMeshProUGUI? btnLabel,
            Action<EFT.InputSystem.InputSource> onCaptured)
        {
            CancelKeyListening();
            IsListeningForKey = true;
            _listeningGameKey = gameKey;
            _listeningTempSource = new EFT.InputSystem.InputSource();
            _listeningLabel = btnLabel;
            _listeningSourceCallback = onCaptured;
            _listenStartFrame = Time.frameCount;
            _waitInitialMouseUp = Input.GetMouseButton(0);
            if (_scrollRect != null) _scrollRect.enabled = false;
            if (btnLabel != null) btnLabel.text = Loc.T("Нажмите...", "Press key...");
        }

        private void Update()
        {
            if (_micTesting && _micClip != null && _micMeterFill != null)
            {
                int pos = Microphone.GetPosition(GetSelectedMicName()) - 128;
                if (pos >= 0)
                {
                    float[] samples = new float[128];
                    _micClip.GetData(samples, pos);
                    float peak = 0f;
                    for (int i = 0; i < samples.Length; i++)
                    {
                        float a = Mathf.Abs(samples[i]);
                        if (a > peak) peak = a;
                    }
                    _micMeterFill.anchorMax = new Vector2(Mathf.Clamp01(peak * 3.5f), 1f);
                }
            }

            if (_listeningSourceCallback == null || _listeningTempSource == null || Time.frameCount <= _listenStartFrame)
                return;

            if (_waitInitialMouseUp)
            {
                if (Input.GetMouseButton(0)) return;
                _waitInitialMouseUp = false;
            }

            var tempSrc = _listeningTempSource;
            var kp = EFT.InputSystem.InputSource.Listen(ref tempSrc, _listeningGameKey);
            _listeningTempSource = tempSrc;

            if (tempSrc.keyCode != null && tempSrc.keyCode.Contains(KeyCode.Escape))
            {
                CancelKeyListening();
                RebuildList();
                return;
            }

            int keyCount = tempSrc.keyCode?.Count ?? 0;
            bool finished = tempSrc.isAxis
                || kp == EFT.InputSystem.EKeyPress.Up
                || (kp == EFT.InputSystem.EKeyPress.Down && keyCount >= 3)
                || (kp == EFT.InputSystem.EKeyPress.None && keyCount > 0);

            if (finished)
            {
                var cb = _listeningSourceCallback;
                CancelKeyListening();
                cb?.Invoke(tempSrc);
                return;
            }

            if (keyCount > 0 && _listeningLabel != null)
            {
                _listeningLabel.text = $"{FormatInputSourceStatic(tempSrc, "")} + ...";
            }
        }

        private void OnDisable()
        {
            CancelKeyListening();
            StopMicTest();
        }

        private void OnDestroy()
        {
            CancelKeyListening();
            StopMicTest();
        }

        private string? GetSelectedMicName()
        {
            var devs = Microphone.devices;
            if (devs == null || devs.Length == 0) return null;
            return devs[Math.Clamp(_selectedMicIdx, 0, devs.Length - 1)];
        }

        private void StopMicTest()
        {
            if (_micTesting)
            {
                try { Microphone.End(GetSelectedMicName()); } catch { }
                _micTesting = false;
            }
            if (_micAudio != null)
            {
                _micAudio.Stop();
                _micAudio.clip = null;
            }
            if (_micMeterFill != null) _micMeterFill.anchorMax = new Vector2(0f, 1f);
            if (_micTestBtnTxt != null) _micTestBtnTxt.text = Loc.T("ТЕСТ МИКРОФОНА", "MIC TEST");
        }

        private void ToggleMicTest()
        {
            if (_micTesting)
            {
                StopMicTest();
                return;
            }
            string? mic = GetSelectedMicName();
            if (string.IsNullOrEmpty(mic))
            {
                if (_statusText != null) _statusText.text = Loc.T("Микрофон не найден", "Microphone not found");
                return;
            }
            try
            {
                _micAudio ??= gameObject.AddComponent<AudioSource>();
                _micClip = Microphone.Start(mic, true, 1, 44100);
                _micAudio.clip = _micClip;
                _micAudio.loop = true;
                while (!(Microphone.GetPosition(mic) > 0)) { }
                _micAudio.Play();
                _micTesting = true;
                if (_micTestBtnTxt != null) _micTestBtnTxt.text = Loc.T("СТОП ТЕСТ", "STOP TEST");
            }
            catch (Exception ex)
            {
                if (_statusText != null) _statusText.text = Loc.T($"Ошибка микрофона: {ex.Message}", $"Microphone error: {ex.Message}");
                StopMicTest();
            }
        }

        private static EFT.Settings.SettingsManager? GetSettingsManager()
        {
            return Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance;
        }

        private void RebuildList()
        {
            if (_listContent == null) return;
            CancelKeyListening();
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                Destroy(_listContent.GetChild(i).gameObject);

            if (_allBtn != null)
            {
                _allBtn.GetComponent<Image>().color = _settingsTab == 0 ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                var t = _allBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) { t.text = Loc.T("ВСЕ НАСТРОЙКИ", "ALL SETTINGS"); FitButtonToText(_allBtn); }
            }
            if (_ctrlBtn != null)
            {
                _ctrlBtn.GetComponent<Image>().color = _settingsTab == 1 ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                var t = _ctrlBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) { t.text = Loc.Eft("CONTROLS"); FitButtonToText(_ctrlBtn); }
            }
            if (_postFxBtn != null) _postFxBtn.GetComponent<Image>().color = _settingsTab == 2 ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
            if (_modsBtn != null)
            {
                _modsBtn.GetComponent<Image>().color = _settingsTab == 3 ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                var t = _modsBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) { t.text = Loc.Eft("APCTab/Mods"); FitButtonToText(_modsBtn); }
            }
            if (_infoBtn != null)
            {
                _infoBtn.GetComponent<Image>().color = _settingsTab == 4 ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                var t = _infoBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) { t.text = Loc.T("ИНФОРМАЦИЯ", "INFO"); FitButtonToText(_infoBtn); }
            }
            if (_fikaBtn != null)
            {
                var t = _fikaBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) { t.text = Loc.T("УСТАНОВИТЬ FIKA", "INSTALL FIKA"); FitButtonToText(_fikaBtn); }
            }
            if (_defBtn != null)
            {
                var t = _defBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) { t.text = Loc.T("ПО УМОЛЧАНИЮ", "RESET DEFAULTS"); FitButtonToText(_defBtn); }
            }
            if (_searchInput?.placeholder is TextMeshProUGUI ph)
                ph.text = Loc.T("Поиск в разделе...", "Search in tab...");

            var sm = GetSettingsManager();
            if (_settingsTab == 0)
            {
                AddLanguageSection();
                Add3DColorGradeSection();
                if (sm != null)
                {
                    if (sm.Game?.Settings != null)
                    {
                        try
                        {
                            AddSectionHeader(Loc.Eft("GAME").ToUpperInvariant());
                            PopulateReflectedSettings(sm.Game.Settings);
                        }
                        catch (Exception ex) { FastMenuPlugin.Log?.LogWarning($"Settings Game error: {ex.Message}"); }
                    }
                    if (sm.Graphics?.Settings != null)
                    {
                        try
                        {
                            AddSectionHeader(Loc.Eft("GRAPHICS").ToUpperInvariant());
                            AddDisplayResolutionControls();
                            PopulateReflectedSettings(sm.Graphics.Settings);
                        }
                        catch (Exception ex) { FastMenuPlugin.Log?.LogWarning($"Settings Graphics error: {ex.Message}"); }
                    }
                    if (sm.Sound?.Settings != null)
                    {
                        try
                        {
                            AddSectionHeader(Loc.Eft("SOUND").ToUpperInvariant());
                            PopulateReflectedSettings(sm.Sound.Settings);
                            AddAudioAndMicControls();
                        }
                        catch (Exception ex) { FastMenuPlugin.Log?.LogWarning($"Settings Sound error: {ex.Message}"); }
                    }
                }
                else
                {
                    AddSectionHeader(Loc.T("ГРАФИКА И ЗВУК", "GRAPHICS & SOUND"));
                    AddFallbackUnitySettings();
                    AddAudioAndMicControls();
                }
            }
            else if (_settingsTab == 1)
            {
                // Controls tab: sensitivity/axis + key bindings + axis bindings
                var ctrlSettings = sm?.Control?.Settings;
                if (ctrlSettings != null)
                {
                    PopulateReflectedSettings(ctrlSettings);
                    PopulateKeyBindings(ctrlSettings);
                    PopulateAxisBindings(ctrlSettings);
                }
                else
                {
                    FastMenuWidgets.CreateText(_listContent, _font, Loc.T("Настройки управления пока недоступны.", "Control settings are not available yet."), 13f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                }
            }
            else if (_settingsTab == 2)
            {
                if (sm?.PostFx?.Settings != null)
                {
                    AddSectionHeader(Loc.T("POSTFX — ЦВЕТОКОРРЕКЦИЯ И ФИЛЬТРЫ", "POSTFX — COLOR GRADING & FILTERS"));
                    PopulateReflectedSettings(sm.PostFx.Settings);
                }
                else
                {
                    FastMenuWidgets.CreateText(_listContent, _font, Loc.T("Настройки PostFX пока недоступны.", "PostFX settings are not available yet."), 13f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                }
                Add3DColorGradeSection();
            }
            else if (_settingsTab == 3)
            {
                PopulateModsTab();
            }
            else
            {
                PopulateInfoTab();
            }
            ApplySearchFilter();
        }

        private void ApplySearchFilter()
        {
            if (_listContent == null) return;
            string q = (_searchQuery ?? "").Trim();
            bool hasFilter = !string.IsNullOrEmpty(q);

            Transform? pendingHeader = null;
            bool headerHasMatch = false;

            for (int i = 0; i < _listContent.childCount; i++)
            {
                var ch = _listContent.GetChild(i);
                if (ch.name.StartsWith("SecHdr_", StringComparison.Ordinal))
                {
                    if (pendingHeader != null)
                        pendingHeader.gameObject.SetActive(!hasFilter || headerHasMatch);
                    pendingHeader = ch;
                    headerHasMatch = false;
                    continue;
                }

                if (!hasFilter)
                {
                    ch.gameObject.SetActive(true);
                    continue;
                }

                bool match = false;
                var tmps = ch.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int t = 0; t < tmps.Length; t++)
                {
                    var tmp = tmps[t];
                    if (tmp == null || string.IsNullOrEmpty(tmp.text)) continue;
                    if (tmp.GetComponentInParent<Button>() != null) continue;
                    if (tmp.text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        match = true;
                        break;
                    }
                }
                ch.gameObject.SetActive(match);
                if (match) headerHasMatch = true;
            }

            if (pendingHeader != null)
                pendingHeader.gameObject.SetActive(!hasFilter || headerHasMatch);

            if (_scrollRect != null && hasFilter)
                _scrollRect.verticalNormalizedPosition = 1f;
        }

        private void PopulateInfoTab()
        {
            AddSectionHeader(Loc.T("О ПРОЕКТЕ M&IT (Menu & Inventory Trofimov)", "ABOUT M&IT (Menu & Inventory Trofimov)"));

            var devStart = new DateTime(2026, 11, 15, 20, 30, 0);
            int days = Math.Max(1, (int)Math.Ceiling((DateTime.Now - devStart).TotalDays));
            string daysLabel = Loc.IsRu
                ? ((days % 10 == 1 && days % 100 != 11) ? "день"
                    : (days % 10 >= 2 && days % 10 <= 4 && (days % 100 < 10 || days % 100 >= 20)) ? "дня"
                    : "дней")
                : (days == 1 ? "day" : "days");

            AddInfoBlock(Loc.T("Время разработки", "Development Time"),
                Loc.T(
                    $"Мод M&IT разрабатывается уже <color=#E0C060>{days} {daysLabel}</color> (с 15.11.2026).",
                    $"M&IT has been in development for <color=#E0C060>{days} {daysLabel}</color> (since 15.11.2026)."), 54f);

            AddInfoBlock(Loc.T("Модели разработки", "Development Models"),
                Loc.T(
                    "Разработка ведётся на моделях <color=#E0C060>Gemini 4 Hydrogen</color>, <color=#E0C060>Gemini 4 Argon</color> и <color=#E0C060>Gemini 4 Carbon</color>.",
                    "Developed using <color=#E0C060>Gemini 4 Hydrogen</color>, <color=#E0C060>Gemini 4 Argon</color>, and <color=#E0C060>Gemini 4 Carbon</color>."), 54f);

            AddSectionHeader(Loc.T("УЧАСТНИКИ И ТЕСТИРОВАНИЕ", "CREDITS & TESTING"));
            AddCreatorInfoBlock();
            AddInfoBlock(Loc.T("Идеи и тесты", "Ideas & Testing"),
                Loc.T(
                    "Идеи и тестирование мода: <color=#E0C060>Zarublyu</color> (Евгений), <color=#E0C060>ZIKE</color> (Алексей), <color=#E0C060>Vindan</color> (Фёдор), <color=#E0C060>AlfaMIM</color> (Станислав), <color=#E0C060>Fallen777</color> (Станислав), <color=#E0C060>HandGrade</color>.",
                    "Ideas and testing: <color=#E0C060>Zarublyu</color> (Evgeniy), <color=#E0C060>ZIKE</color> (Alexey), <color=#E0C060>Vindan</color> (Fedor), <color=#E0C060>AlfaMIM</color> (Stanislav), <color=#E0C060>Fallen777</color> (Stanislav), <color=#E0C060>HandGrade</color>."), 72f);
        }

        private static Sprite? _boostyIconSprite;

        private static Sprite? GetBoostyIconSprite()
        {
            if (_boostyIconSprite != null) return _boostyIconSprite;
            try
            {
                var asm = typeof(CustomSettingsView).Assembly;
                string? resName = asm.GetManifestResourceNames()
                    .FirstOrDefault(n => n.EndsWith("boosty.png", StringComparison.OrdinalIgnoreCase));
                if (resName == null) return null;
                using var stream = asm.GetManifestResourceStream(resName);
                if (stream == null) return null;
                using var ms = new System.IO.MemoryStream();
                stream.CopyTo(ms);
                byte[] bytes = ms.ToArray();
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                if (ImageConversion.LoadImage(tex, bytes, false))
                    _boostyIconSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                else
                    Destroy(tex);
            }
            catch { }
            return _boostyIconSprite;
        }

        private void AddCreatorInfoBlock()
        {
            const string boostyUrl = "https://boosty.to/kupbka/donate?forPost=12818293";
            string title = Loc.T("Создатель", "Creator");
            string body = Loc.T(
                "Создатель мода: <color=#E0C060>KupbKa</color> (Кирилл Трофимов).",
                "Mod creator: <color=#E0C060>KupbKa</color> (Kirill Trofimov).");

            var row = FastMenuWidgets.CreatePanel("InfoBlock", _listContent, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = 54f;
            rle.minHeight = 54f;

            FastMenuWidgets.CreateText(row.transform, _font, title, 12f,
                new Vector2(0.02f, 0.54f), new Vector2(0.98f, 0.94f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var bodyTxt = FastMenuWidgets.CreateText(row.transform, _font, body, 12f,
                new Vector2(0.02f, 0.06f), new Vector2(0.98f, 0.54f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            bodyTxt.ForceMeshUpdate();
            float textWidth = bodyTxt.preferredWidth;

            var btnGo = new GameObject("BoostyLinkBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(row.transform, false);
            var brt = btnGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.02f, 0.30f);
            brt.anchorMax = new Vector2(0.02f, 0.30f);
            brt.pivot = new Vector2(0f, 0.5f);
            brt.anchoredPosition = new Vector2(textWidth + 10f, 0f);
            brt.sizeDelta = new Vector2(190f, 24f);

            var btnBg = btnGo.GetComponent<Image>();
            btnBg.color = new Color(0.14f, 0.13f, 0.10f, 0.85f);

            var iconGo = new GameObject("BoostyIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(btnGo.transform, false);
            var irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0f, 0.5f);
            irt.anchorMax = new Vector2(0f, 0.5f);
            irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(4f, 0f);
            irt.sizeDelta = new Vector2(18f, 18f);
            var iimg = iconGo.GetComponent<Image>();
            iimg.sprite = GetBoostyIconSprite();
            iimg.preserveAspect = true;
            iimg.color = Color.white;
            iimg.raycastTarget = false;

            var lblTxt = FastMenuWidgets.CreateText(btnGo.transform, _font,
                Loc.T("Поддержать на Boosty", "Support on Boosty"), 11f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            var lrt = lblTxt.rectTransform;
            lrt.offsetMin = new Vector2(26f, 0f);
            lrt.offsetMax = new Vector2(-4f, 0f);
            lblTxt.raycastTarget = false;

            var btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = btnBg;
            var colors = btn.colors;
            colors.normalColor = new Color(0.14f, 0.13f, 0.10f, 0.85f);
            colors.highlightedColor = new Color(0.24f, 0.21f, 0.14f, 1f);
            colors.pressedColor = new Color(0.10f, 0.09f, 0.07f, 1f);
            btn.colors = colors;
            btn.onClick.AddListener(() => Application.OpenURL(boostyUrl));
        }

        private void AddInfoBlock(string title, string body, float height)
        {
            var row = FastMenuWidgets.CreatePanel("InfoBlock", _listContent, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = height;
            rle.minHeight = height;

            FastMenuWidgets.CreateText(row.transform, _font, title, 12f,
                new Vector2(0.02f, 0.54f), new Vector2(0.98f, 0.94f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            FastMenuWidgets.CreateText(row.transform, _font, body, 12f,
                new Vector2(0.02f, 0.06f), new Vector2(0.98f, 0.54f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
        }

        private void AddModCheckboxRow(string label, string hint, ConfigEntry<bool>? entry)
        {
            if (entry == null) return;
            var row = FastMenuWidgets.CreatePanel("ModCheckRow", _listContent, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = 42f;
            rle.minHeight = 42f;

            FastMenuWidgets.CreateText(row.transform, _font, label, 12.5f,
                new Vector2(0.015f, 0.42f), new Vector2(0.76f, 0.96f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var hTxt = FastMenuWidgets.CreateText(row.transform, _font, hint, 12f,
                new Vector2(0.015f, 0.04f), new Vector2(0.76f, 0.44f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            hTxt.enableWordWrapping = false;
            hTxt.overflowMode = TextOverflowModes.Ellipsis;

            TextMeshProUGUI? btnTxt = null;
            Button? btn = null;
            void SyncVisual(bool on)
            {
                if (btn != null && btn.GetComponent<Image>() is Image bImg)
                    bImg.color = on ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnDanger;
                if (btnTxt != null)
                {
                    btnTxt.text = on ? Loc.T("[✓] ВКЛ", "[✓] ON") : Loc.T("[  ] ВЫКЛ", "[  ] OFF");
                    btnTxt.color = on ? FastMenuWidgets.TextGold : Color.white;
                }
            }

            btn = FastMenuWidgets.CreateButton(row.transform, _font,
                entry.Value ? Loc.T("[✓] ВКЛ", "[✓] ON") : Loc.T("[  ] ВЫКЛ", "[  ] OFF"), 11.5f,
                entry.Value ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnDanger,
                entry.Value ? FastMenuWidgets.TextGold : Color.white, () =>
                {
                    bool next = !entry.Value;
                    entry.Value = next;
                    FastMenuPlugin.Instance?.Config.Save();
                    SyncVisual(next);
                });
            btnTxt = btn.GetComponentInChildren<TextMeshProUGUI>();
            var brt = btn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.79f, 0.14f);
            brt.anchorMax = new Vector2(0.985f, 0.86f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
        }

        private void AddModCycleRow(string title, string hint, BepInEx.Configuration.ConfigEntry<string>? entry, string[] options)
        {
            if (entry == null || options == null || options.Length == 0) return;
            var row = FastMenuWidgets.CreatePanel("ModCycleRow", _listContent, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = 46f;
            rle.minHeight = 46f;

            var tTxt = FastMenuWidgets.CreateText(row.transform, _font, title, 12.5f,
                new Vector2(0.015f, 0.44f), new Vector2(0.70f, 0.96f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            tTxt.raycastTarget = false;

            var hTxt = FastMenuWidgets.CreateText(row.transform, _font, hint, 12f,
                new Vector2(0.015f, 0.04f), new Vector2(0.70f, 0.46f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            hTxt.raycastTarget = false;
            hTxt.enableWordWrapping = false;
            hTxt.overflowMode = TextOverflowModes.Ellipsis;

            int idx = Array.FindIndex(options, o => string.Equals(o, entry.Value, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) idx = 0;

            TextMeshProUGUI? btnTxt = null;
            Button? btn = null;
            void SyncVisual()
            {
                if (btnTxt != null)
                {
                    btnTxt.text = options[idx];
                    btnTxt.color = idx == 0 ? Color.white : FastMenuWidgets.TextGold;
                }
                if (btn != null && btn.GetComponent<Image>() is Image bImg)
                    bImg.color = idx == 0 ? FastMenuWidgets.BtnDanger : FastMenuWidgets.BtnActive;
            }

            btn = FastMenuWidgets.CreateButton(row.transform, _font, options[idx], 12f,
                idx == 0 ? FastMenuWidgets.BtnDanger : FastMenuWidgets.BtnActive,
                idx == 0 ? Color.white : FastMenuWidgets.TextGold, () =>
                {
                    idx = (idx + 1) % options.Length;
                    entry.Value = options[idx];
                    FastMenuPlugin.Instance?.Config.Save();
                    SyncVisual();
                });
            btnTxt = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (btnTxt != null)
            {
                btnTxt.enableWordWrapping = false;
                btnTxt.overflowMode = TextOverflowModes.Ellipsis;
            }
            var brt = btn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.71f, 0.14f);
            brt.anchorMax = new Vector2(0.985f, 0.86f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
        }

        private void PopulateModsTab()
        {
            AddSectionHeader(Loc.T("УСТАНОВЛЕННЫЕ МОДЫ (BEPINEX)", "INSTALLED MODS (BEPINEX)"));

            var loaded = Chainloader.PluginInfos.Values
                .Where(p => p != null)
                .OrderByDescending(p => string.Equals(p.Metadata?.GUID, "com.spt.fastmenu", StringComparison.OrdinalIgnoreCase))
                .ThenBy(p => p.Metadata?.Name ?? p.Metadata?.GUID ?? "")
                .ToList();

            foreach (var info in loaded)
            {
                string guid = info.Metadata?.GUID ?? "";
                string name = info.Metadata?.Name ?? guid;
                string ver = info.Metadata?.Version?.ToString() ?? "";
                bool isSelf = string.Equals(guid, "com.spt.fastmenu", StringComparison.OrdinalIgnoreCase);
                BaseUnityPlugin? inst = info.Instance;
                bool isEnabled = inst == null || inst.enabled;
                int cfgCount = inst?.Config?.Count ?? 0;

                var row = FastMenuWidgets.CreatePanel("ModRow", _listContent, Vector2.zero, Vector2.one,
                    FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                var rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 36f;
                rle.minHeight = 36f;

                string title = string.IsNullOrEmpty(ver) ? name : $"{name} <color=#9E9888>v{ver}</color>";
                FastMenuWidgets.CreateText(row.transform, _font, title, 12f,
                    new Vector2(0.015f, 0.35f), new Vector2(0.56f, 0.96f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

                FastMenuWidgets.CreateText(row.transform, _font, guid, 12f,
                    new Vector2(0.015f, 0.04f), new Vector2(0.56f, 0.40f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);

                if (cfgCount > 0)
                {
                    bool expanded = _expandedModGuids.Contains(guid);
                    var cfgBtn = FastMenuWidgets.CreateButton(row.transform, _font,
                        expanded ? Loc.T($"СКРЫТЬ ({cfgCount})", $"HIDE ({cfgCount})") : Loc.T($"НАСТРОЙКИ ({cfgCount})", $"CONFIG ({cfgCount})"), 10.5f,
                        expanded ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                        FastMenuWidgets.TextBeige, () =>
                        {
                            if (!_expandedModGuids.Add(guid))
                                _expandedModGuids.Remove(guid);
                            RebuildList();
                        });
                    var cbrt = cfgBtn.GetComponent<RectTransform>();
                    cbrt.anchorMin = new Vector2(0.58f, 0.14f);
                    cbrt.anchorMax = new Vector2(0.78f, 0.86f);
                    cbrt.offsetMin = Vector2.zero;
                    cbrt.offsetMax = Vector2.zero;
                }

                if (isSelf || inst == null)
                {
                    var selfBtn = FastMenuWidgets.CreateButton(row.transform, _font, Loc.T("АКТИВЕН", "ACTIVE"), 12f,
                        FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, null);
                    selfBtn.interactable = false;
                    var sbrt = selfBtn.GetComponent<RectTransform>();
                    sbrt.anchorMin = new Vector2(0.80f, 0.14f);
                    sbrt.anchorMax = new Vector2(0.985f, 0.86f);
                    sbrt.offsetMin = Vector2.zero;
                    sbrt.offsetMax = Vector2.zero;
                }
                else
                {
                    var capturedInst = inst;
                    var capturedName = name;
                    var toggleBtn = FastMenuWidgets.CreateButton(row.transform, _font,
                        isEnabled ? Loc.Eft("on") : Loc.Eft("off"), 11f,
                        isEnabled ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnDanger,
                        isEnabled ? FastMenuWidgets.TextGold : Color.white, () =>
                        {
                            bool next = !capturedInst.enabled;
                            capturedInst.enabled = next;
                            if (_statusText != null)
                                _statusText.text = $"{capturedName}: {(next ? Loc.T("включён", "enabled") : Loc.T("выключен", "disabled"))}";
                            RebuildList();
                        });
                    var tbrt = toggleBtn.GetComponent<RectTransform>();
                    tbrt.anchorMin = new Vector2(0.80f, 0.14f);
                    tbrt.anchorMax = new Vector2(0.985f, 0.86f);
                    tbrt.offsetMin = Vector2.zero;
                    tbrt.offsetMax = Vector2.zero;
                }

                if (cfgCount > 0 && inst != null && _expandedModGuids.Contains(guid))
                {
                    RenderPluginConfigEntries(inst.Config);
                }
            }

            // Also list disabled *.dll.disabled files in BepInEx/plugins so user can re-enable them
            string pluginsDir = BepInEx.Paths.PluginPath;
            if (!string.IsNullOrEmpty(pluginsDir) && Directory.Exists(pluginsDir))
            {
                string[] disabledFiles;
                try
                {
                    disabledFiles = Directory.GetFiles(pluginsDir, "*.dll.disabled", SearchOption.AllDirectories);
                }
                catch
                {
                    disabledFiles = Array.Empty<string>();
                }

                if (disabledFiles.Length > 0)
                {
                    AddSectionHeader(Loc.T("ОТКЛЮЧЁННЫЕ ФАЙЛЫ (.DLL.DISABLED — ТРЕБУЕТСЯ ПЕРЕЗАПУСК)", "DISABLED FILES (.DLL.DISABLED — RESTART REQUIRED)"));
                    foreach (var filePath in disabledFiles.OrderBy(f => f))
                    {
                        string fileName = Path.GetFileName(filePath);
                        string capturedPath = filePath;
                        var dRow = FastMenuWidgets.CreatePanel("DisabledModRow", _listContent, Vector2.zero, Vector2.one,
                            FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                        var drle = dRow.AddComponent<LayoutElement>();
                        drle.preferredHeight = 32f;
                        drle.minHeight = 32f;

                        FastMenuWidgets.CreateText(dRow.transform, _font, fileName, 12f,
                            new Vector2(0.015f, 0f), new Vector2(0.78f, 1f),
                            TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);

                        var enBtn = FastMenuWidgets.CreateButton(dRow.transform, _font, Loc.T("ВКЛЮЧИТЬ", "ENABLE"), 12f,
                            FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGreen, () =>
                            {
                                try
                                {
                                    string target = capturedPath.Substring(0, capturedPath.Length - ".disabled".Length);
                                    if (!File.Exists(target))
                                        File.Move(capturedPath, target);
                                    if (_statusText != null)
                                        _statusText.text = Loc.T($"Включено ({Path.GetFileName(target)}). Перезапустите игру.", $"Enabled ({Path.GetFileName(target)}). Restart the game.");
                                    RebuildList();
                                }
                                catch (Exception ex)
                                {
                                    if (_statusText != null)
                                        _statusText.text = Loc.T($"Ошибка: {ex.Message}", $"Error: {ex.Message}");
                                }
                            });
                        var ebrt = enBtn.GetComponent<RectTransform>();
                        ebrt.anchorMin = new Vector2(0.80f, 0.12f);
                        ebrt.anchorMax = new Vector2(0.985f, 0.88f);
                        ebrt.offsetMin = Vector2.zero;
                        ebrt.offsetMax = Vector2.zero;
                    }
                }
            }
        }

        private void RenderPluginConfigEntries(ConfigFile cfg)
        {
            var grouped = new List<(string Section, List<KeyValuePair<ConfigDefinition, ConfigEntryBase>> Entries)>();
            var bySection = new Dictionary<string, List<KeyValuePair<ConfigDefinition, ConfigEntryBase>>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in cfg)
            {
                if (kv.Key == null || kv.Value == null) continue;
                // KeyCode bindings (like FloorVicinityKey) are configured in the Controls tab
                if (kv.Value.SettingType == typeof(KeyCode)) continue;
                string sec = kv.Key.Section ?? "General";
                if (!bySection.TryGetValue(sec, out var list))
                {
                    list = new List<KeyValuePair<ConfigDefinition, ConfigEntryBase>>();
                    bySection[sec] = list;
                    grouped.Add((sec, list));
                }
                list.Add(kv);
            }

            foreach (var (sec, entries) in grouped)
            {
                string secKey = $"{cfg.ConfigFilePath}::{sec}";
                bool secExpanded = grouped.Count <= 1 || _expandedModSections.Contains(secKey);

                if (grouped.Count > 1)
                {
                    var hdrRow = FastMenuWidgets.CreatePanel($"ModSec_{sec}", _listContent, Vector2.zero, Vector2.one,
                        new Color(0.08f, 0.085f, 0.095f, 0.95f), FastMenuWidgets.BorderOlive);
                    var hle = hdrRow.AddComponent<LayoutElement>();
                    hle.preferredHeight = 30f;
                    hle.minHeight = 30f;

                    string arrow = secExpanded ? "▼" : "▶";
                    var secBtn = FastMenuWidgets.CreateButton(hdrRow.transform, _font,
                        $"{arrow}  {sec}  ({entries.Count})", 11.5f,
                        Color.clear, FastMenuWidgets.TextGold, () =>
                        {
                            if (!_expandedModSections.Add(secKey))
                                _expandedModSections.Remove(secKey);
                            RebuildList();
                        });
                    var sbrt = secBtn.GetComponent<RectTransform>();
                    sbrt.anchorMin = Vector2.zero;
                    sbrt.anchorMax = Vector2.one;
                    sbrt.offsetMin = Vector2.zero;
                    sbrt.offsetMax = Vector2.zero;
                    var stxt = secBtn.GetComponentInChildren<TextMeshProUGUI>();
                    if (stxt != null)
                    {
                        stxt.alignment = TextAlignmentOptions.MidlineLeft;
                        stxt.margin = new Vector4(10f, 0f, 8f, 0f);
                    }
                    if (!secExpanded) continue;
                }

                foreach (var kv in entries)
                {
                    var def = kv.Key;
                    var entry = kv.Value;

                    string label = $"  • {def.Key}";
                    object? val = entry.BoxedValue;
                    Type valType = entry.SettingType;

                if (valType == typeof(bool))
                {
                    bool cur = val is bool b && b;
                    TextMeshProUGUI? valTxt = null;
                    valTxt = AddCycleRow(label, cur ? Loc.Eft("on") : Loc.Eft("off"), () =>
                    {
                        bool next = !(entry.BoxedValue is bool cb && cb);
                        entry.BoxedValue = next;
                        cfg.Save();
                        if (valTxt != null) valTxt.text = next ? Loc.Eft("on") : Loc.Eft("off");
                    }, Loc.T("ПЕРЕКЛ.", "TOGGLE"));
                    string desc = entry.Description?.Description ?? "";
                    if (!string.IsNullOrWhiteSpace(desc))
                    {
                        var hintRow = FastMenuWidgets.CreatePanel("ModCfgHint", _listContent, Vector2.zero, Vector2.one,
                            new Color(0.05f, 0.055f, 0.06f, 0.75f), Color.clear);
                        var hle = hintRow.AddComponent<LayoutElement>();
                        hle.preferredHeight = 24f;
                        hle.minHeight = 24f;
                        var hTmp = FastMenuWidgets.CreateText(hintRow.transform, _font, $"    {desc}", 12f,
                            new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                            TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
                        hTmp.enableWordWrapping = true;
                    }
                }
                else if (valType.IsEnum)
                {
                    var values = Enum.GetValues(valType);
                    TextMeshProUGUI? valTxt = null;
                    string FmtEnum(object? v) => (v?.ToString() ?? "").Replace('_', ' ');
                    valTxt = AddCycleRow(label, FmtEnum(val), () =>
                    {
                        int idx = Array.IndexOf(values, entry.BoxedValue);
                        object? next = values.GetValue((idx + 1) % values.Length);
                        entry.BoxedValue = next;
                        if (valTxt != null) valTxt.text = FmtEnum(next);
                    });
                    string desc = entry.Description?.Description ?? "";
                    if (!string.IsNullOrWhiteSpace(desc))
                    {
                        var hintRow = FastMenuWidgets.CreatePanel("ModCfgHint", _listContent, Vector2.zero, Vector2.one,
                            new Color(0.05f, 0.055f, 0.06f, 0.75f), Color.clear);
                        var hle = hintRow.AddComponent<LayoutElement>();
                        hle.preferredHeight = 24f;
                        hle.minHeight = 24f;
                        var hTmp = FastMenuWidgets.CreateText(hintRow.transform, _font, $"    {desc}", 12f,
                            new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                            TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
                        hTmp.enableWordWrapping = true;
                    }
                }
                else if (valType == typeof(string) &&
                         entry.Description?.AcceptableValues is BepInEx.Configuration.AcceptableValueList<string> strList &&
                         strList.AcceptableValues != null && strList.AcceptableValues.Length > 0)
                {
                    var opts = strList.AcceptableValues;
                    TextMeshProUGUI? valTxt = null;
                    valTxt = AddCycleRow(label, val?.ToString() ?? opts[0], () =>
                    {
                        string curStr = entry.BoxedValue?.ToString() ?? "";
                        int curIdx = Array.FindIndex(opts, o => string.Equals(o, curStr, StringComparison.OrdinalIgnoreCase));
                        int nextIdx = (curIdx + 1) % opts.Length;
                        entry.BoxedValue = opts[nextIdx];
                        cfg.Save();
                        if (valTxt != null) valTxt.text = opts[nextIdx];
                    }, Loc.T("СМЕНИТЬ", "CYCLE"));
                    string desc = entry.Description?.Description ?? "";
                    if (!string.IsNullOrWhiteSpace(desc))
                    {
                        var hintRow = FastMenuWidgets.CreatePanel("ModCfgHint", _listContent, Vector2.zero, Vector2.one,
                            new Color(0.05f, 0.055f, 0.06f, 0.75f), Color.clear);
                        var hle = hintRow.AddComponent<LayoutElement>();
                        hle.preferredHeight = 24f;
                        hle.minHeight = 24f;
                        var hTmp = FastMenuWidgets.CreateText(hintRow.transform, _font, $"    {desc}", 12f,
                            new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                            TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
                        hTmp.enableWordWrapping = true;
                    }
                }
                else if (valType == typeof(int) || valType == typeof(float) || valType == typeof(double))
                {
                    bool isInt = valType == typeof(int);
                    float curF = Convert.ToSingle(val ?? 0f);
                    float minV = curF < 0f ? Math.Min(-100f, curF * 2f) : 0f;
                    float maxV = Math.Max(isInt ? 100f : 10f, Math.Abs(curF) * 2f);
                    var rangeObj = entry.Description?.AcceptableValues;
                    if (rangeObj != null)
                    {
                        var minP = rangeObj.GetType().GetProperty("MinValue");
                        var maxP = rangeObj.GetType().GetProperty("MaxValue");
                        if (minP != null && maxP != null)
                        {
                            minV = Convert.ToSingle(minP.GetValue(rangeObj));
                            maxV = Convert.ToSingle(maxP.GetValue(rangeObj));
                        }
                    }
                    AddSliderRow(label, curF, minV, maxV, isInt, isInt ? "0" : "0.##", nv =>
                    {
                        entry.BoxedValue = isInt ? (object)Mathf.RoundToInt(nv)
                            : valType == typeof(double) ? (object)(double)nv : (object)nv;
                    });
                }
                else
                {
                    var row = FastMenuWidgets.CreatePanel("ModCfgInfo", _listContent, Vector2.zero, Vector2.one,
                        FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = 28f;
                    rle.minHeight = 28f;
                    FastMenuWidgets.CreateText(row.transform, _font, label, 12f,
                        new Vector2(0.02f, 0f), new Vector2(0.62f, 1f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
                    FastMenuWidgets.CreateText(row.transform, _font, val?.ToString() ?? "", 12f,
                        new Vector2(0.63f, 0f), new Vector2(0.98f, 1f),
                        TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
                }
                }
            }
        }

        private void AddAudioAndMicControls()
        {
            // Output speaker mode selector
            TextMeshProUGUI? spkTxt = null;
            var modes = new[] { AudioSpeakerMode.Stereo, AudioSpeakerMode.Quad, AudioSpeakerMode.Surround, AudioSpeakerMode.Mode5point1, AudioSpeakerMode.Mode7point1 };
            spkTxt = AddCycleRow(Loc.T("Устройство / режим вывода звука", "Audio output / speaker mode"), AudioSettings.speakerMode.ToString(), () =>
            {
                var cfg = AudioSettings.GetConfiguration();
                int idx = Array.IndexOf(modes, cfg.speakerMode);
                cfg.speakerMode = modes[(idx + 1) % modes.Length];
                AudioSettings.Reset(cfg);
                if (spkTxt != null) spkTxt.text = cfg.speakerMode.ToString();
            });

            // Microphone selector
            var mics = Microphone.devices;
            string curMic = (mics != null && mics.Length > 0) ? mics[Math.Clamp(_selectedMicIdx, 0, mics.Length - 1)] : Loc.T("Не найден", "Not found");
            TextMeshProUGUI? micTxt = null;
            micTxt = AddCycleRow(Loc.T("Микрофон (выбор устройства)", "Microphone (device)"), curMic, () =>
            {
                if (mics == null || mics.Length == 0) return;
                StopMicTest();
                _selectedMicIdx = (_selectedMicIdx + 1) % mics.Length;
                if (micTxt != null) micTxt.text = mics[_selectedMicIdx];
            });

            // Microphone live test & level meter
            var row = FastMenuWidgets.CreatePanel("MicTestRow", _listContent, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = 32f;
            rle.minHeight = 32f;

            FastMenuWidgets.CreateText(row.transform, _font, Loc.T("Предпрослушивание / уровень микрофона", "Microphone monitor / level"), 12f,
                new Vector2(0.02f, 0f), new Vector2(0.46f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            var meterBg = FastMenuWidgets.CreatePanel("MicMeterBg", row.transform,
                new Vector2(0.48f, 0.28f), new Vector2(0.79f, 0.72f),
                new Color(0.04f, 0.04f, 0.05f, 1f), FastMenuWidgets.BorderOlive);
            var meterFill = FastMenuWidgets.CreateRect("MicMeterFill", meterBg.transform,
                Vector2.zero, new Vector2(0f, 1f), FastMenuWidgets.TextGreen);
            _micMeterFill = meterFill.GetComponent<RectTransform>();

            var testBtn = FastMenuWidgets.CreateButton(row.transform, _font, _micTesting ? Loc.T("СТОП ТЕСТ", "STOP TEST") : Loc.T("ТЕСТ МИКРОФОНА", "MIC TEST"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, ToggleMicTest);
            _micTestBtnTxt = testBtn.GetComponentInChildren<TextMeshProUGUI>();
            var tbrt = testBtn.GetComponent<RectTransform>();
            tbrt.anchorMin = new Vector2(0.81f, 0.12f);
            tbrt.anchorMax = new Vector2(0.98f, 0.88f);
            tbrt.offsetMin = Vector2.zero;
            tbrt.offsetMax = Vector2.zero;
        }

        private void PopulateReflectedSettings(object settingsObj)
        {
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            foreach (var field in settingsObj.GetType().GetFields(flags))
            {
                TryAddSettingMember(field.Name, field.GetValue(settingsObj));
            }
            foreach (var prop in settingsObj.GetType().GetProperties(flags))
            {
                if (!prop.CanRead) continue;
                try { TryAddSettingMember(prop.Name, prop.GetValue(settingsObj)); } catch { }
            }
        }

        private static readonly Dictionary<string, string> _settingRuFallbacks = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Language"] = "Язык интерфейса",
            ["SelectedMemberCategory"] = "Иконка профиля",
            ["QuickSlotsVisibility"] = "Видимость панели быстрого доступа",
            ["StaminaVisibility"] = "Видимость индикатора выносливости",
            ["HealthVisibility"] = "Видимость индикатора здоровья",
            ["HealthColor"] = "Цветовая схема здоровья",
            ["HighlightScope"] = "Подсветка при наведении",
            ["ItemQuickUseMode"] = "Быстрое использование предметов",
            ["AutoVaultingMode"] = "Режим перелезания (паркур)",
            ["AutoEmptySpaceSearch"] = "Автопоиск места при переносе",
            ["WishlistNotificationsType"] = "Уведомления списка желаемого",
            ["AutoAddToWishlist"] = "Автодобавление в список желаемого",
            ["HideoutPreload"] = "Предзагрузка Убежища",
            ["EnableHideoutPreload"] = "Предзагрузка Убежища",
            ["FieldOfView"] = "Поле зрения (FOV)",
            ["HeadBobbing"] = "Покачивание головы",
            ["Blood"] = "Кровь",
            ["MalfunctionVisability"] = "Уведомление о неисправностях оружия",
            ["TraderIntermediateScreen"] = "Экран торговца",
            ["TradingIntermediateScreen"] = "Промежуточный экран торговли",
            ["ContinuousHealMode"] = "Непрерывное лечение аптечками",
            ["PriorityWindowMode"] = "Приоритетное окно",
            ["QuestItemNotificationMode"] = "Уведомления о квестовых предметах",
            ["RagfairLinesCount"] = "Строк на барахолке",
            ["EnvironmentUiType"] = "Фон главного меню",
            ["TacticalInputMode"] = "Режим тактических устройств",
            ["BlockGroupInvites"] = "Блокировать приглашения в группу",
            ["NotificationTransportType"] = "Тип уведомлений",
            ["Resolution"] = "Разрешение экрана",
            ["FullScreenMode"] = "Режим экрана",
            ["AspectRatio"] = "Соотношение сторон",
            ["VSync"] = "Вертикальная синхронизация (VSync)",
            ["GraphicsQuality"] = "Общее качество графики",
            ["ShadowsQuality"] = "Качество теней",
            ["TextureQuality"] = "Качество текстур",
            ["SDMode"] = "SD-режим (низкое разрешение)",
            ["SdTarkovStreets"] = "Текстуры низкого качества (Улицы Таркова)",
            ["LobbyFramerate"] = "Ограничение кадров в меню (FPS)",
            ["GameFramerate"] = "Ограничение кадров в игре (FPS)",
            ["DisableGameFramerateLimit"] = "Отключить лимит кадров в игре",
            ["LobbyFramerateLimit"] = "Лимит FPS в меню",
            ["GameFramerateLimit"] = "Лимит FPS в игре",
            ["LodBias"] = "Детализация объектов (LOD)",
            ["Ssao"] = "SSAO (затенение)",
            ["SSR"] = "Отражения в экранном пространстве (SSR)",
            ["NVidiaReflex"] = "NVIDIA Reflex",
            ["Sharpen"] = "Резкость (графика)",
            ["HighQualityFog"] = "Высокое качество тумана",
            ["DLSSPreset"] = "Пресет NVIDIA DLSS",
            ["MipStreamingBufferSize"] = "Буфер Mip-стриминга (МБ)",
            ["MipStreamingIOCount"] = "Потоки ввода/вывода Mip-стриминга",
            ["ColorFilterType"] = "Цветофильтр",
            ["Intensity"] = "Интенсивность фильтра",
            ["ColorBlindnessType"] = "Режим для дальтоников",
            ["ColorBlindnessIntensity"] = "Интенсивность коррекции дальтонизма",
            ["GameFramerateLimit"] = "Лимит FPS в игре",
            ["TextureQuality"] = "Качество текстур",
            ["ShadowsQuality"] = "Качество теней",
            ["ObjectLodQuality"] = "Детализация объектов (LOD)",
            ["OverallVisibility"] = "Общая дальность видимости",
            ["MipStreaming"] = "Mip-стриминг",
            ["Ssaa"] = "Суперсэмплинг (SSAA)",
            ["SuperSampling"] = "Суперсэмплинг (Resampling)",
            ["AntiAliasing"] = "Сглаживание",
            ["Ssr"] = "Отражения в экранном пространстве (SSR)",
            ["AnisotropicFiltering"] = "Анизотропная фильтрация",
            ["NvidiaReflex"] = "NVIDIA Reflex",
            ["Reflex"] = "NVIDIA Reflex",
            ["DLSSMode"] = "NVIDIA DLSS",
            ["FSR2Mode"] = "AMD FSR 2.2",
            ["FSR3Mode"] = "AMD FSR 3.0",
            ["Sharpness"] = "Резкость",
            ["GrassShadow"] = "Тени от травы",
            ["ZBlur"] = "Z-Blur",
            ["ChromaticAberrations"] = "Хроматические аберрации",
            ["Noise"] = "Шум",
            ["HighQualityColor"] = "Высокое качество цвета",
            ["CloudsQuality"] = "Качество облаков",
            ["VolumetricLight"] = "Объёмный свет",
            ["Bloom"] = "Свечение (Bloom)",
            ["ChromaticAberration"] = "Хроматические аберрации",
            ["OverallVolume"] = "Общая громкость",
            ["InterfaceVolume"] = "Громкость интерфейса",
            ["ChatVolume"] = "Громкость чата",
            ["MusicVolume"] = "Громкость музыки",
            ["HideoutVolume"] = "Громкость Убежища",
            ["MusicOnRaidEnd"] = "Музыка в конце рейда",
            ["BinauralSound"] = "Бинауральный звук",
            ["VoipEnabled"] = "Включить VOIP",
            ["VoipDevice"] = "Устройство VOIP",
            ["VoiceChatVolume"] = "Громкость VOIP",
            ["MicrophoneSensitivity"] = "Чувствительность микрофона",
            ["DenoiseAmount"] = "Шумоподавление",
            ["MouseSensitivity"] = "Чувствительность мыши",
            ["MouseAimingSensitivity"] = "Чувствительность прицеливания",
            ["OpticSensitivity"] = "Чувствительность в оптике",
            ["DoubleClickTimeout"] = "Задержка двойного нажатия",
            ["InvertedXAxis"] = "Инверсия по оси X",
            ["InvertedYAxis"] = "Инверсия по оси Y",
            ["EnablePostFx"] = "Включить PostFX",
            ["Brightness"] = "Яркость",
            ["Saturation"] = "Насыщенность",
            ["Clarity"] = "Чёткость",
            ["Colorfulness"] = "Красочность",
            ["LumaSharpen"] = "Резкость (LumaSharpen)",
            ["AdaptiveSharpen"] = "Адаптивная резкость",
            ["ColorGrading"] = "Цветокоррекция",
            ["GradingStrength"] = "Интенсивность цветокоррекции",
            ["ColorBlindMode"] = "Режим для дальтоников",
            ["ColorBlindModeStrength"] = "Интенсивность коррекции дальтонизма",
            ["TinnitusEffect"] = "Эффект контузии (звон в ушах)",
            ["Sprint"] = "Бег",
            ["BlockSprint"] = "Блокировка бега",
        };

        private static string LocalizeSettingName(string rawName)
        {
            if (Loc.IsRu == Loc.IsGameRu)
            {
                string[] candidates =
                {
                    rawName,
                    $"Settings/{rawName}",
                    $"Settings/Game/{rawName}",
                    $"Settings/Graphics/{rawName}",
                    $"Settings/Sound/{rawName}",
                    $"Settings/Control/{rawName}",
                    $"Settings/PostFx/{rawName}",
                    $"{rawName}Caption",
                    $"UI/Settings/{rawName}"
                };
                foreach (var key in candidates)
                {
                    string loc = LocalizationExtensions.Localized(key);
                    if (!string.IsNullOrEmpty(loc) && !string.Equals(loc, key, StringComparison.OrdinalIgnoreCase))
                        return loc;
                }
            }
            if (Loc.IsRu && _settingRuFallbacks.TryGetValue(rawName, out var ru))
                return ru;
            if (!Loc.IsRu)
            {
                if (rawName == "LobbyFramerate") return "Lobby Framerate (FPS)";
                if (rawName == "GameFramerate") return "Game Framerate (FPS)";
            }
            return System.Text.RegularExpressions.Regex.Replace(rawName.Replace("_", " "), "(?<=[a-z0-9])([A-Z])", " $1");
        }

        private static readonly HashSet<string> _hiddenSettingNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "SelectedMemberCategory",
            "QuickSlotsVisibility",
            "StaminaVisibility",
            "HealthVisibility",
            "HealthColor",
            "NotificationTransportType",
            "ConnectionType",
            "Иконка профиля",
            "Быстрый доступ",
            "Видимость индикатора выносливости",
            "Видимость индикатора здоровья",
            "Цветовая схема здоровья",
            "Тип канала нотификаций",
            "Тип подключения"
        };

        private void TryAddSettingMember(string rawName, object? settingObj)
        {
            if (settingObj == null || _hiddenSettingNames.Contains(rawName)) return;
            var valProp = settingObj.GetType().GetProperty("Value");
            if (valProp == null || !valProp.CanRead || !valProp.CanWrite) return;

            Type vType = valProp.PropertyType;
            object? curVal = valProp.GetValue(settingObj);
            if (curVal == null) return;

            string locName = LocalizeSettingName(rawName);
            if (_hiddenSettingNames.Contains(locName)) return;

            if (vType == typeof(bool))
            {
                bool b = (bool)curVal;
                TextMeshProUGUI? valTxt = null;
                valTxt = AddCycleRow(locName, b ? Loc.Eft("on") : Loc.Eft("off"), () =>
                {
                    bool next = !(bool)valProp.GetValue(settingObj)!;
                    valProp.SetValue(settingObj, next);
                    if (valTxt != null) valTxt.text = next ? Loc.Eft("on") : Loc.Eft("off");
                });
            }
            else if (vType.IsEnum)
            {
                var values = Enum.GetValues(vType);
                if (values.Length == 0) return;
                TextMeshProUGUI? valTxt = null;
                valTxt = AddDropdownRow(locName, curVal.ToString() ?? "", () =>
                {
                    var items = new List<(string Label, Action OnSelect)>();
                    foreach (var v in values)
                    {
                        var captured = v;
                        string lbl = captured?.ToString() ?? "";
                        items.Add((lbl, () =>
                        {
                            valProp.SetValue(settingObj, captured);
                            if (valTxt != null) valTxt.text = lbl;
                        }));
                    }
                    return items;
                });
            }
            else if (vType == typeof(int))
            {
                bool isSoundIdx = rawName is "OverallVolume" or "InterfaceVolume" or "ChatVolume" or "MusicVolume" or "HideoutVolume";
                int iv = (int)curVal;
                float minV = 0f;
                float maxV = Math.Max(100f, iv * 2f);
                if (isSoundIdx) { minV = 0f; maxV = 10f; }
                else if (rawName.IndexOf("Fov", StringComparison.OrdinalIgnoreCase) >= 0 || rawName.IndexOf("FieldOfView", StringComparison.OrdinalIgnoreCase) >= 0) { minV = 50f; maxV = 75f; }
                else if (rawName == "LobbyFramerate") { minV = 25f; maxV = 60f; }
                else if (rawName == "GameFramerate") { minV = 30f; maxV = 144f; }
                else if (rawName == "OverallVisibility") { minV = 400f; maxV = 3000f; }
                else if (rawName == "MipStreamingBufferSize") { minV = 16f; maxV = 1024f; }
                else if (rawName == "MipStreamingIOCount") { minV = 64f; maxV = 1024f; }
                else if (rawName == "RagfairLinesCount") { minV = 5f; maxV = 100f; }
                else if (rawName is "Brightness" or "Saturation" or "Clarity" or "Colorfulness") { minV = -100f; maxV = 100f; }
                else if (rawName is "LumaSharpen" or "AdaptiveSharpen" or "Intensity" or "ColorBlindnessIntensity" or "VoiceChatVolume" or "MicrophoneSensitivity") { minV = 0f; maxV = 100f; }

                AddSliderRow(locName, iv, minV, maxV, true, "0", nv =>
                {
                    int v = Mathf.RoundToInt(nv);
                    if (isSoundIdx) v = Math.Clamp(v, 0, 10);
                    valProp.SetValue(settingObj, v);
                    if (isSoundIdx) GetSettingsManager()?.Sound?.Settings?.ForceApplyVolumeSettings();
                });
            }
            else if (vType == typeof(float))
            {
                float fv = (float)curVal;
                float minV = fv < 0f ? Math.Min(-10f, fv * 2f) : 0f;
                float maxV = Math.Max(fv <= 5f ? 5f : 100f, fv * 2f);
                if (rawName == "HeadBobbing") { minV = 0.2f; maxV = 1f; }
                else if (rawName == "LodBias") { minV = 2f; maxV = 4f; }
                else if (rawName == "Sharpen") { minV = 0f; maxV = 3f; }
                AddSliderRow(locName, fv, minV, maxV, false, "0.##", nv =>
                {
                    valProp.SetValue(settingObj, (float)Math.Round(nv, 2));
                });
            }
        }

        private static string FormatKeyCodeShort(KeyCode kc) => kc switch
        {
            KeyCode.Mouse0 => Loc.Eft("Mouse0"),
            KeyCode.Mouse1 => Loc.Eft("Mouse1"),
            KeyCode.Mouse2 => Loc.T("СКМ", "MMB"),
            KeyCode.Mouse3 => Loc.T("Мышь 4", "Mouse 4"),
            KeyCode.Mouse4 => Loc.T("Мышь 5", "Mouse 5"),
            KeyCode.Mouse5 => Loc.T("Мышь 6", "Mouse 6"),
            KeyCode.Mouse6 => Loc.T("Мышь 7", "Mouse 7"),
            KeyCode.LeftShift => "LShift",
            KeyCode.RightShift => "RShift",
            KeyCode.LeftControl => "LCtrl",
            KeyCode.RightControl => "RCtrl",
            KeyCode.LeftAlt => "LAlt",
            KeyCode.RightAlt => "RAlt",
            >= KeyCode.Alpha0 and <= KeyCode.Alpha9 => ((int)(kc - KeyCode.Alpha0)).ToString(),
            >= KeyCode.Keypad0 and <= KeyCode.Keypad9 => $"Num{(int)(kc - KeyCode.Keypad0)}",
            _ => kc.ToString()
        };

        private static string FormatInputSourceStatic(EFT.InputSystem.InputSource? isrc, string emptyText)
        {
            if (isrc == null) return emptyText;
            var parts = new List<string>();
            if (isrc.keyCode != null)
            {
                foreach (var kc in isrc.keyCode)
                {
                    if (kc != KeyCode.None)
                        parts.Add(FormatKeyCodeShort(kc));
                }
            }
            if (isrc.isAxis)
            {
                string ax = isrc.axisName ?? "";
                if (ax.IndexOf("Scroll", StringComparison.OrdinalIgnoreCase) >= 0 || string.IsNullOrEmpty(ax))
                    parts.Add(isrc.positiveAxis ? Loc.T("Колесо↑", "Wheel↑") : Loc.T("Колесо↓", "Wheel↓"));
                else
                    parts.Add($"{ax}{(isrc.positiveAxis ? "+" : "-")}");
            }
            return parts.Count == 0 ? emptyText : string.Join("+", parts);
        }

        private static void SyncCompanionKeyGroups(System.Collections.IEnumerable keyControls, EFT.InputSystem.KeyGroup source)
        {
            if (keyControls == null || source?.variants == null) return;
            EFT.InputSystem.EGameKey? companion = source.keyName switch
            {
                EFT.InputSystem.EGameKey.Slot4 => EFT.InputSystem.EGameKey.PressSlot4,
                EFT.InputSystem.EGameKey.Slot5 => EFT.InputSystem.EGameKey.PressSlot5,
                EFT.InputSystem.EGameKey.Slot6 => EFT.InputSystem.EGameKey.PressSlot6,
                EFT.InputSystem.EGameKey.Slot7 => EFT.InputSystem.EGameKey.PressSlot7,
                EFT.InputSystem.EGameKey.Slot8 => EFT.InputSystem.EGameKey.PressSlot8,
                EFT.InputSystem.EGameKey.Slot9 => EFT.InputSystem.EGameKey.PressSlot9,
                EFT.InputSystem.EGameKey.Slot0 => EFT.InputSystem.EGameKey.PressSlot0,
                EFT.InputSystem.EGameKey.ThrowGrenade => EFT.InputSystem.EGameKey.PressThrowGrenade,
                EFT.InputSystem.EGameKey.Tactical => EFT.InputSystem.EGameKey.ReleaseTactical,
                _ => null
            };
            if (!companion.HasValue) return;
            foreach (var raw in keyControls)
            {
                if (raw is not EFT.InputSystem.KeyGroup kg || kg.keyName != companion.Value || kg.variants == null) continue;
                kg.pressType = source.pressType;
                while (kg.variants.Count < source.variants.Count)
                    kg.variants.Add(new EFT.InputSystem.InputSource());
                for (int i = 0; i < source.variants.Count; i++)
                    kg.variants[i] = source.variants[i]?.Clone() ?? new EFT.InputSystem.InputSource();
            }
        }

        private static void ClearInputSource(EFT.InputSystem.InputSource? isrc)
        {
            if (isrc == null) return;
            isrc.isAxis = false;
            isrc.axisName = null;
            isrc.positiveAxis = false;
            isrc.keyCode?.Clear();
        }

        private void PopulateKeyBindings(object ctrlSettings)
        {
            var ukbObj = HarmonyLib.AccessTools.Field(ctrlSettings.GetType(), "UserKeyBindings")?.GetValue(ctrlSettings)
                      ?? HarmonyLib.AccessTools.Property(ctrlSettings.GetType(), "UserKeyBindings")?.GetValue(ctrlSettings);
            var keyControls = ukbObj != null
                ? (HarmonyLib.AccessTools.Property(ukbObj.GetType(), "Value")?.GetValue(ukbObj) as System.Collections.IEnumerable
                   ?? ukbObj as System.Collections.IEnumerable)
                : HarmonyLib.AccessTools.Property(ctrlSettings.GetType(), "KeyControls")?.GetValue(ctrlSettings) as System.Collections.IEnumerable;
            if (keyControls == null) return;

            AddSectionHeader(Loc.T("НАЗНАЧЕНИЕ КЛАВИШ (ОСНОВНАЯ / АЛЬТ. / СБРОС / СРАБАТЫВАНИЕ)", "KEY BINDINGS (PRIMARY / ALT / CLEAR / PRESS TYPE)"));

            void AddKeyBindingRow(
                string labelText,
                bool hasConflict,
                bool isEditable,
                string primaryLabel,
                bool primaryConflict,
                Action<TextMeshProUGUI>? onPrimaryClick,
                string altLabel,
                bool altConflict,
                bool altEditable,
                Action<TextMeshProUGUI>? onAltClick,
                bool clearEditable,
                Action? onClearClick,
                string pressLabel,
                bool pressEditable,
                Action<TextMeshProUGUI>? onPressClick)
            {
                var row = FastMenuWidgets.CreatePanel("KeyRow", _listContent, Vector2.zero, Vector2.one,
                    FastMenuWidgets.SlotBg, hasConflict ? new Color(0.85f, 0.25f, 0.25f, 1f) : FastMenuWidgets.BorderOlive);
                var rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 32f;
                rle.minHeight = 32f;

                FastMenuWidgets.CreateText(row.transform, _font, hasConflict ? $"{labelText} <color=#E05050>(!)</color>" : labelText, 12f,
                    new Vector2(0.015f, 0f), new Vector2(0.38f, 1f),
                    TextAlignmentOptions.MidlineLeft, isEditable ? FastMenuWidgets.TextBeige : FastMenuWidgets.TextDim);

                TextMeshProUGUI? txt0 = null;
                var btn0 = FastMenuWidgets.CreateButton(row.transform, _font, primaryLabel, 12f,
                    FastMenuWidgets.BtnNormal, primaryConflict ? new Color(0.95f, 0.35f, 0.35f, 1f) : (isEditable ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim),
                    isEditable && onPrimaryClick != null ? () => { if (txt0 != null) onPrimaryClick(txt0); } : null);
                btn0.interactable = isEditable && onPrimaryClick != null;
                txt0 = btn0.GetComponentInChildren<TextMeshProUGUI>();
                var b0rt = btn0.GetComponent<RectTransform>();
                b0rt.anchorMin = new Vector2(0.39f, 0.12f);
                b0rt.anchorMax = new Vector2(0.56f, 0.88f);
                b0rt.offsetMin = Vector2.zero;
                b0rt.offsetMax = Vector2.zero;

                TextMeshProUGUI? txt1 = null;
                var btn1 = FastMenuWidgets.CreateButton(row.transform, _font, altLabel, 12f,
                    FastMenuWidgets.BtnNormal, altConflict ? new Color(0.95f, 0.35f, 0.35f, 1f) : (altEditable ? FastMenuWidgets.TextBeige : FastMenuWidgets.TextDim),
                    altEditable && onAltClick != null ? () => { if (txt1 != null) onAltClick(txt1); } : null);
                btn1.interactable = altEditable && onAltClick != null;
                txt1 = btn1.GetComponentInChildren<TextMeshProUGUI>();
                var b1rt = btn1.GetComponent<RectTransform>();
                b1rt.anchorMin = new Vector2(0.57f, 0.12f);
                b1rt.anchorMax = new Vector2(0.73f, 0.88f);
                b1rt.offsetMin = Vector2.zero;
                b1rt.offsetMax = Vector2.zero;

                var clrBtn = FastMenuWidgets.CreateButton(row.transform, _font, "✕", 12f,
                    FastMenuWidgets.BtnDanger, Color.white, clearEditable ? onClearClick : null);
                clrBtn.interactable = clearEditable && onClearClick != null;
                var cbrt = clrBtn.GetComponent<RectTransform>();
                cbrt.anchorMin = new Vector2(0.74f, 0.12f);
                cbrt.anchorMax = new Vector2(0.79f, 0.88f);
                cbrt.offsetMin = Vector2.zero;
                cbrt.offsetMax = Vector2.zero;

                TextMeshProUGUI? pressTxt = null;
                var pressBtn = FastMenuWidgets.CreateButton(row.transform, _font, pressLabel, 12f,
                    FastMenuWidgets.BtnNormal, pressEditable ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim,
                    pressEditable && onPressClick != null ? () => { if (pressTxt != null) onPressClick(pressTxt); } : null);
                pressBtn.interactable = pressEditable && onPressClick != null;
                pressTxt = pressBtn.GetComponentInChildren<TextMeshProUGUI>();
                var pbrt = pressBtn.GetComponent<RectTransform>();
                pbrt.anchorMin = new Vector2(0.80f, 0.12f);
                pbrt.anchorMax = new Vector2(0.985f, 0.88f);
                pbrt.offsetMin = Vector2.zero;
                pbrt.offsetMax = Vector2.zero;
            }

            if (FastMenuPlugin.FloorVicinityKey != null)
            {
                AddKeyBindingRow(
                    Loc.T("[M&IT] Лут рядом на полу (Vicinity)", "[M&IT] Nearby Floor Loot (Vicinity)"),
                    hasConflict: false,
                    isEditable: true,
                    primaryLabel: FormatKeyCodeShort(FastMenuPlugin.FloorVicinityKey.Value),
                    primaryConflict: false,
                    onPrimaryClick: txt0 => StartKeyListening(EFT.InputSystem.EGameKey.Interact, txt0, src =>
                    {
                        var kc = src?.keyCode != null && src.keyCode.Count > 0 ? src.keyCode[0] : KeyCode.None;
                        if (kc != KeyCode.None)
                        {
                            FastMenuPlugin.FloorVicinityKey.Value = kc;
                            FastMenuPlugin.Instance?.Config.Save();
                        }
                        txt0.text = FormatKeyCodeShort(FastMenuPlugin.FloorVicinityKey.Value);
                        if (_statusText != null)
                            _statusText.text = Loc.T($"Назначено: {txt0.text}", $"Bound: {txt0.text}");
                    }),
                    altLabel: "---",
                    altConflict: false,
                    altEditable: false,
                    onAltClick: null,
                    clearEditable: true,
                    onClearClick: () =>
                    {
                        FastMenuPlugin.FloorVicinityKey.Value = KeyCode.H;
                        FastMenuPlugin.Instance?.Config.Save();
                        RebuildList();
                    },
                    pressLabel: Loc.Eft("EPressType/Press"),
                    pressEditable: false,
                    onPressClick: null);
            }

            // Pre-scan all KeyGroups (including standalone axis binds like Колесо↑/↓) for accurate conflict detection
            static string BuildInputSig(EFT.InputSystem.InputSource? isrc, EFT.InputSystem.EPressType pt)
            {
                if (isrc == null) return "";
                var keys = new List<KeyCode>();
                if (isrc.keyCode != null)
                {
                    foreach (var kc in isrc.keyCode)
                    {
                        if (kc != KeyCode.None) keys.Add(kc);
                    }
                }
                if (keys.Count == 0 && !isrc.isAxis) return "";
                string axisStr = isrc.isAxis ? $"|ax:{isrc.axisName ?? "Mouse Scroll"}:{isrc.positiveAxis}" : "";
                string keyStr = string.Join("+", keys.OrderBy(k => (int)k));
                return $"{keyStr}{axisStr}|{pt}";
            }

            var forbiddenKeys = new HashSet<EFT.InputSystem.EGameKey>
            {
                EFT.InputSystem.EGameKey.F1, EFT.InputSystem.EGameKey.F2, EFT.InputSystem.EGameKey.F3,
                EFT.InputSystem.EGameKey.F4, EFT.InputSystem.EGameKey.F5, EFT.InputSystem.EGameKey.F6,
                EFT.InputSystem.EGameKey.F7, EFT.InputSystem.EGameKey.F8, EFT.InputSystem.EGameKey.F9,
                EFT.InputSystem.EGameKey.F10, EFT.InputSystem.EGameKey.F11, EFT.InputSystem.EGameKey.F12,
                EFT.InputSystem.EGameKey.DoubleF1, EFT.InputSystem.EGameKey.DoubleF2, EFT.InputSystem.EGameKey.DoubleF3,
                EFT.InputSystem.EGameKey.DoubleF4, EFT.InputSystem.EGameKey.DoubleF5, EFT.InputSystem.EGameKey.DoubleF6,
                EFT.InputSystem.EGameKey.DoubleF7, EFT.InputSystem.EGameKey.DoubleF8, EFT.InputSystem.EGameKey.DoubleF9,
                EFT.InputSystem.EGameKey.DoubleF10, EFT.InputSystem.EGameKey.DoubleF11, EFT.InputSystem.EGameKey.DoubleF12,
                EFT.InputSystem.EGameKey.Escape, EFT.InputSystem.EGameKey.Enter,
                EFT.InputSystem.EGameKey.HighThrow, EFT.InputSystem.EGameKey.LowThrow,
                EFT.InputSystem.EGameKey.PressSlot4, EFT.InputSystem.EGameKey.PressSlot5,
                EFT.InputSystem.EGameKey.PressSlot6, EFT.InputSystem.EGameKey.PressSlot7,
                EFT.InputSystem.EGameKey.PressSlot8, EFT.InputSystem.EGameKey.PressSlot9,
                EFT.InputSystem.EGameKey.PressSlot0, EFT.InputSystem.EGameKey.PressThrowGrenade,
                EFT.InputSystem.EGameKey.ReleaseTactical, EFT.InputSystem.EGameKey.ChangePointOfView
            };
            var nonInteractableKeys = new HashSet<EFT.InputSystem.EGameKey>
            {
                EFT.InputSystem.EGameKey.Escape,
                EFT.InputSystem.EGameKey.Enter
            };

            var conflictOwners = new Dictionary<string, HashSet<EFT.InputSystem.KeyGroup>>();
            var kgList = new List<EFT.InputSystem.KeyGroup>();
            foreach (var rawKg in keyControls)
            {
                if (rawKg is not EFT.InputSystem.KeyGroup kg) continue;
                if (forbiddenKeys.Contains(kg.keyName)) continue;

                bool isQuickSlot = kg.keyName >= EFT.InputSystem.EGameKey.Slot4 && kg.keyName <= EFT.InputSystem.EGameKey.Slot0;
                if (!isQuickSlot && EFT.InputSystem.ECommandExtension.IsPressTypeSpecific(kg.keyName))
                    kg.pressType = EFT.InputSystem.ECommandExtension.GetSpecificPressType(kg.keyName);
                else if (kg.variants != null && kg.variants.Any(v => v != null && v.isAxis))
                    kg.pressType = EFT.InputSystem.EPressType.Press;

                kgList.Add(kg);
                if (kg.IgnorePool || kg.variants == null) continue;
                for (int vi = 0; vi < Math.Min(2, kg.variants.Count); vi++)
                {
                    string sig = BuildInputSig(kg.variants[vi], kg.pressType);
                    if (!string.IsNullOrEmpty(sig))
                    {
                        if (!conflictOwners.TryGetValue(sig, out var owners))
                        {
                            owners = new HashSet<EFT.InputSystem.KeyGroup>();
                            conflictOwners[sig] = owners;
                        }
                        owners.Add(kg);
                    }
                }
            }

            foreach (var kg in kgList)
            {
                if (kg.variants == null) continue;
                while (kg.variants.Count < 2)
                    kg.variants.Add(new EFT.InputSystem.InputSource());

                string rawKey = kg.keyName.ToString();
                string actionLabel = Loc.TryEftRaw($"Key/{rawKey}", out var loc1)
                    ? loc1
                    : Loc.Key(rawKey);
                if (!Loc.IsRu && System.Text.RegularExpressions.Regex.IsMatch(actionLabel ?? "", @"[А-Яа-яЁё]"))
                    actionLabel = System.Text.RegularExpressions.Regex.Replace(rawKey.Replace("_", " "), "(?<=[a-z0-9])([A-Z])", " $1");
                if (string.IsNullOrEmpty(actionLabel)) actionLabel = rawKey;

                var src0 = kg.variants[0] ?? (kg.variants[0] = new EFT.InputSystem.InputSource());
                var src1 = kg.variants[1] ?? (kg.variants[1] = new EFT.InputSystem.InputSource());
                bool isEditable = !nonInteractableKeys.Contains(kg.keyName);

                string sig0 = kg.IgnorePool ? "" : BuildInputSig(src0, kg.pressType);
                string sig1 = kg.IgnorePool ? "" : BuildInputSig(src1, kg.pressType);
                bool conf0 = !string.IsNullOrEmpty(sig0) && conflictOwners.TryGetValue(sig0, out var o0) && o0.Count > 1;
                bool conf1 = !string.IsNullOrEmpty(sig1) && conflictOwners.TryGetValue(sig1, out var o1) && o1.Count > 1;

                static string FormatPressType(EFT.InputSystem.EPressType p) => p switch
                {
                    EFT.InputSystem.EPressType.Press => Loc.Eft("EPressType/Press"),
                    EFT.InputSystem.EPressType.Release => Loc.Eft("EPressType/Release"),
                    EFT.InputSystem.EPressType.Continuous => Loc.T("Удержание", "Continuous"),
                    EFT.InputSystem.EPressType.DoubleClick => Loc.T("2x нажатие", "Double click"),
                    _ => p.ToString()
                };

                var capturedKg = kg;
                void ApplyCapturedSlot(int slotIdx, EFT.InputSystem.InputSource captured)
                {
                    var cloned = captured.Clone();
                    if (cloned.keyCode != null)
                        cloned.keyCode.RemoveAll(k => k == KeyCode.None);
                    if (cloned.isAxis && string.IsNullOrEmpty(cloned.axisName))
                        cloned.axisName = "Mouse Scroll";

                    capturedKg.variants[slotIdx] = cloned;

                    // Deduplicate against the other slot of the same command (vanilla EFT behavior)
                    int otherIdx = 1 - slotIdx;
                    if (otherIdx >= 0 && otherIdx < capturedKg.variants.Count &&
                        capturedKg.variants[otherIdx] != null &&
                        !capturedKg.variants[otherIdx].IsEmpty &&
                        capturedKg.variants[otherIdx].Equals(cloned))
                    {
                        ClearInputSource(capturedKg.variants[otherIdx]);
                    }

                    // Axis binds (mouse wheel) only work with EPressType.Press in EFT's InputManager
                    bool isQs = capturedKg.keyName >= EFT.InputSystem.EGameKey.Slot4 && capturedKg.keyName <= EFT.InputSystem.EGameKey.Slot0;
                    if (!isQs && EFT.InputSystem.ECommandExtension.IsPressTypeSpecific(capturedKg.keyName))
                        capturedKg.pressType = EFT.InputSystem.ECommandExtension.GetSpecificPressType(capturedKg.keyName);
                    else if (capturedKg.variants.Any(v => v != null && v.isAxis))
                        capturedKg.pressType = EFT.InputSystem.EPressType.Press;

                    SyncCompanionKeyGroups(keyControls, capturedKg);
                    ApplyAndSaveControls(ukbObj, null);
                    RebuildList();
                }

                // PressType button (respects EFT's IsPressTypeSelectionAllowed, IsPressTypeSpecific, empty state, and axis binds)
                bool isRowEmpty = capturedKg.variants.All(v => v == null || v.IsEmpty);
                bool hasAxisBind = capturedKg.variants.Any(v => v != null && v.isAxis);
                bool isQuickSlotRow = capturedKg.keyName >= EFT.InputSystem.EGameKey.Slot4 && capturedKg.keyName <= EFT.InputSystem.EGameKey.Slot0;
                bool isSpecificPress = !isQuickSlotRow && EFT.InputSystem.ECommandExtension.IsPressTypeSpecific(capturedKg.keyName);
                bool canChangePress = isEditable &&
                                      !isRowEmpty &&
                                      !hasAxisBind &&
                                      (isQuickSlotRow || (!isSpecificPress &&
                                                          capturedKg.PressTypeAvailable &&
                                                          EFT.InputSystem.ECommandExtension.IsPressTypeSelectionAllowed(capturedKg.keyName)));

                string pressBtnLabel = isRowEmpty ? "—" : FormatPressType(capturedKg.pressType);
                AddKeyBindingRow(
                    actionLabel,
                    hasConflict: conf0 || conf1,
                    isEditable: isEditable,
                    primaryLabel: FormatInputSourceStatic(src0, Loc.Eft("colorgrading/None")),
                    primaryConflict: conf0,
                    onPrimaryClick: txt0 => StartKeyListening(capturedKg.keyName, txt0, src => ApplyCapturedSlot(0, src)),
                    altLabel: FormatInputSourceStatic(src1, "---"),
                    altConflict: conf1,
                    altEditable: isEditable,
                    onAltClick: txt1 => StartKeyListening(capturedKg.keyName, txt1, src => ApplyCapturedSlot(1, src)),
                    clearEditable: isEditable,
                    onClearClick: () =>
                    {
                        foreach (var v in capturedKg.variants)
                            ClearInputSource(v);
                        SyncCompanionKeyGroups(keyControls, capturedKg);
                        ApplyAndSaveControls(ukbObj, null);
                        RebuildList();
                    },
                    pressLabel: pressBtnLabel,
                    pressEditable: canChangePress,
                    onPressClick: pressTxt =>
                    {
                        EFT.InputSystem.EPressType[] allowedPress =
                        {
                            EFT.InputSystem.EPressType.Press,
                            EFT.InputSystem.EPressType.Release,
                            EFT.InputSystem.EPressType.Continuous,
                            EFT.InputSystem.EPressType.DoubleClick
                        };
                        int idx = Array.IndexOf(allowedPress, capturedKg.pressType);
                        var next = allowedPress[(idx + 1 + allowedPress.Length) % allowedPress.Length];
                        capturedKg.pressType = next;
                        SyncCompanionKeyGroups(keyControls, capturedKg);
                        ApplyAndSaveControls(ukbObj, null);
                        pressTxt.text = FormatPressType(next);
                        RebuildList();
                    });
            }
        }

        public static void ApplySavedSettingsOnStartup()
        {
            try
            {
                var sm = GetSettingsManager();
                if (sm == null) return;
                try { sm.Sound?.Settings?.ForceApplyVolumeSettings(); } catch { }
                if (sm.Control != null)
                {
                    var ctrl = sm.Control.Controller;
                    if (ctrl != null)
                    {
                        HarmonyLib.AccessTools.Method(ctrl.GetType(), "UpdateBindings")?.Invoke(ctrl, null);
                    }
                }
                try { FastMenuColorGradeHelper.ApplyToAll3DCameras(); } catch { }
                try { Loc.SyncGameLanguage(applyNow: true, saveSetting: true); } catch { }
            }
            catch { }
        }

        private static void ApplyAndSaveControls(object? ukbObj, object? uabObj)
        {
            try
            {
                if (ukbObj != null)
                {
                    var fa = HarmonyLib.AccessTools.Method(ukbObj.GetType(), "ForceApply", new[] { typeof(bool) });
                    if (fa != null) fa.Invoke(ukbObj, new object[] { true });
                    else HarmonyLib.AccessTools.Method(ukbObj.GetType(), "ForceApply", Type.EmptyTypes)?.Invoke(ukbObj, null);
                }
                if (uabObj != null)
                {
                    var fa = HarmonyLib.AccessTools.Method(uabObj.GetType(), "ForceApply", new[] { typeof(bool) });
                    if (fa != null) fa.Invoke(uabObj, new object[] { true });
                    else HarmonyLib.AccessTools.Method(uabObj.GetType(), "ForceApply", Type.EmptyTypes)?.Invoke(uabObj, null);
                }
            }
            catch { }
            SaveControlSettings();
        }

        private static void SaveControlSettings()
        {
            try
            {
                var sm = Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance;
                if (sm?.Control == null) return;
                var ctrl = sm.Control.Controller;
                if (ctrl != null)
                {
                    HarmonyLib.AccessTools.Method(ctrl.GetType(), "UpdateBindings")?.Invoke(ctrl, null);
                }
                _ = sm.Control.Save();
            }
            catch { }
        }

        private void PopulateAxisBindings(object ctrlSettings)
        {
            var uabObj = HarmonyLib.AccessTools.Field(ctrlSettings.GetType(), "UserAxisBindings")?.GetValue(ctrlSettings)
                      ?? HarmonyLib.AccessTools.Property(ctrlSettings.GetType(), "UserAxisBindings")?.GetValue(ctrlSettings);
            var axisControls = uabObj != null
                ? (HarmonyLib.AccessTools.Property(uabObj.GetType(), "Value")?.GetValue(uabObj) as System.Collections.IEnumerable
                   ?? uabObj as System.Collections.IEnumerable)
                : HarmonyLib.AccessTools.Property(ctrlSettings.GetType(), "AxisControls")?.GetValue(ctrlSettings) as System.Collections.IEnumerable;
            if (axisControls == null) return;

            AddSectionHeader(Loc.T("ОСИ УПРАВЛЕНИЯ (МЫШЬ / ГЕЙМПАД)", "CONTROL AXES (MOUSE / GAMEPAD)"));
            foreach (var ax in axisControls)
            {
                if (ax == null) continue;
                var axNameObj = HarmonyLib.AccessTools.Field(ax.GetType(), "axisName")?.GetValue(ax);
                if (axNameObj == null) continue;
                string raw = axNameObj.ToString() ?? "";
                string label = "";
                if (Loc.IsRu == Loc.IsGameRu)
                {
                    string loc = LocalizationExtensions.Localized($"Axis/{raw}");
                    if (!string.IsNullOrEmpty(loc) && loc != $"Axis/{raw}")
                        label = loc;
                    else
                    {
                        string loc2 = LocalizationExtensions.Localized(raw);
                        if (!string.IsNullOrEmpty(loc2) && loc2 != raw)
                            label = loc2;
                    }
                }
                if (string.IsNullOrEmpty(label))
                {
                    label = raw switch
                    {
                        "Mouse X" or "LookX" => Loc.T("Обзор по горизонтали (Мышь X)", "Look Horizontal (Mouse X)"),
                        "Mouse Y" or "LookY" => Loc.T("Обзор по вертикали (Мышь Y)", "Look Vertical (Mouse Y)"),
                        "Move X" or "MoveX" or "Horizontal" => Loc.T("Движение влево/вправо", "Move Left/Right"),
                        "Move Y" or "MoveY" or "Vertical" => Loc.T("Движение вперёд/назад", "Move Forward/Back"),
                        "Turn" => Loc.T("Поворот", "Turn"),
                        "Lean" => Loc.T("Наклон", "Lean"),
                        _ => Loc.Key(raw)
                    };
                }
                if (string.IsNullOrEmpty(label)) label = raw;

                var invField = HarmonyLib.AccessTools.Field(ax.GetType(), "isInverted");
                var gravField = HarmonyLib.AccessTools.Field(ax.GetType(), "gravity");
                bool isInv = invField?.GetValue(ax) is bool ib && ib;
                float grav = gravField?.GetValue(ax) is float gf ? gf : 1f;

                var row = FastMenuWidgets.CreatePanel($"AxisRow_{raw}", _listContent, Vector2.zero, Vector2.one,
                    FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                var rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 32f;
                rle.minHeight = 32f;

                FastMenuWidgets.CreateText(row.transform, _font, label, 12f,
                    new Vector2(0.02f, 0f), new Vector2(0.48f, 1f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

                var capturedAx = ax;
                TextMeshProUGUI? invTxt = null;
                var invBtn = FastMenuWidgets.CreateButton(row.transform, _font, isInv ? Loc.T("Инверсия: ВКЛ", "Invert: ON") : Loc.T("Инверсия: ВЫКЛ", "Invert: OFF"), 12f,
                    FastMenuWidgets.BtnNormal, isInv ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        if (invField == null) return;
                        bool next = !(invField.GetValue(capturedAx) is bool b && b);
                        invField.SetValue(capturedAx, next);
                        ApplyAndSaveControls(null, uabObj);
                        if (invTxt != null) invTxt.text = next ? Loc.T("Инверсия: ВКЛ", "Invert: ON") : Loc.T("Инверсия: ВЫКЛ", "Invert: OFF");
                    });
                invTxt = invBtn.GetComponentInChildren<TextMeshProUGUI>();
                var ibrt = invBtn.GetComponent<RectTransform>();
                ibrt.anchorMin = new Vector2(0.50f, 0.12f);
                ibrt.anchorMax = new Vector2(0.71f, 0.88f);
                ibrt.offsetMin = Vector2.zero;
                ibrt.offsetMax = Vector2.zero;

                BuildSliderWithInput(row.transform,
                    new Vector2(0.73f, 0.22f), new Vector2(0.930f, 0.78f),
                    new Vector2(0.940f, 0.12f), new Vector2(0.985f, 0.88f),
                    grav, 0.1f, 10f, false, "0.##", next =>
                    {
                        if (gravField == null) return;
                        gravField.SetValue(capturedAx, (float)Math.Round(next, 2));
                        ApplyAndSaveControls(null, uabObj);
                    });
            }
        }

        private void ShowResetConfirmPopup()
        {
            var old = transform.Find("ResetConfirmPopup");
            if (old != null) Destroy(old.gameObject);

            var dlg = FastMenuWidgets.CreatePanel("ResetConfirmPopup", transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.TextGold);
            var drt = dlg.GetComponent<RectTransform>();
            drt.sizeDelta = new Vector2(320f, 130f);
            drt.anchoredPosition = Vector2.zero;

            FastMenuWidgets.CreateText(dlg.transform, _font, Loc.T("Сбросить настройки текущей вкладки по умолчанию?", "Reset current tab settings to defaults?"), 12f,
                new Vector2(0.06f, 0.48f), new Vector2(0.94f, 0.90f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var yesBtn = FastMenuWidgets.CreateButton(dlg.transform, _font, Loc.Eft("Yes"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    Destroy(dlg);
                    ResetCurrentTabToDefault();
                    SaveAllSettings();
                });
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.10f, 0.12f);
            yrt.anchorMax = new Vector2(0.46f, 0.40f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(dlg.transform, _font, Loc.Eft("No"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => Destroy(dlg));
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.54f, 0.12f);
            nrt.anchorMax = new Vector2(0.90f, 0.40f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private GameObject? _fikaDialog;
        private bool _fikaInstalling;

        private void ShowFikaInstallerPopup()
        {
            if (_fikaDialog != null) Destroy(_fikaDialog);
            _fikaInstalling = false;

            var root = GetComponentInParent<Canvas>()?.transform ?? transform;
            var overlay = FastMenuWidgets.CreateRect("FikaInstallerOverlay", root,
                Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.58f));
            overlay.transform.SetAsLastSibling();
            _fikaDialog = overlay;

            var dlg = FastMenuWidgets.CreatePanel("FikaInstallerBox", overlay.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.BorderOlive);
            var drt = dlg.GetComponent<RectTransform>();
            drt.sizeDelta = new Vector2(460f, 275f);

            FastMenuWidgets.CreateText(dlg.transform, _font, Loc.T("УСТАНОВКА / ОБНОВЛЕНИЕ FIKA (КООП)", "INSTALL / UPDATE FIKA (CO-OP)"), 13f,
                new Vector2(0.05f, 0.86f), new Vector2(0.95f, 0.97f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            FastMenuWidgets.CreateText(dlg.transform, _font,
                Loc.T("Мод нужен для совместной игры по сети (через Radmin VPN и аналоги).", "Required for online co-op play (via Radmin VPN or similar)."), 10.5f,
                new Vector2(0.05f, 0.76f), new Vector2(0.95f, 0.86f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextDim);

            string sptRoot = Path.GetFullPath(Path.Combine(BepInEx.Paths.PluginPath, "..", ".."));
            string sptCorePath = Path.Combine(sptRoot, "BepInEx", "plugins", "spt", "spt-core.dll");
            string fikaClientPath = Path.Combine(sptRoot, "BepInEx", "plugins", "Fika", "Fika.Core.dll");
            string serverModsRoot = Directory.Exists(Path.Combine(sptRoot, "SPT_Runtime", "user"))
                ? Path.Combine(sptRoot, "SPT_Runtime", "user", "mods")
                : Path.Combine(sptRoot, "user", "mods");
            string fikaServerPath = Path.Combine(serverModsRoot, "fika-server", "FikaServer.dll");

            string sptVer = File.Exists(sptCorePath) ? (FileVersionInfo.GetVersionInfo(sptCorePath).FileVersion ?? "?") : "?";
            string clientVer = File.Exists(fikaClientPath) ? (FileVersionInfo.GetVersionInfo(fikaClientPath).FileVersion ?? "?") : Loc.T("не установлен", "not installed");
            string serverVer = File.Exists(fikaServerPath) ? (FileVersionInfo.GetVersionInfo(fikaServerPath).FileVersion ?? "?") : Loc.T("не установлен", "not installed");

            FastMenuWidgets.CreateText(dlg.transform, _font,
                Loc.T($"Версия SPT: <color=#E0C060>{sptVer}</color>\n", $"SPT Version: <color=#E0C060>{sptVer}</color>\n") +
                Loc.T($"Клиент Fika.Core: <color=#7CC850>{clientVer}</color>\n", $"Fika.Core Client: <color=#7CC850>{clientVer}</color>\n") +
                Loc.T($"Сервер FikaServer: <color=#7CC850>{serverVer}</color>", $"FikaServer: <color=#7CC850>{serverVer}</color>"),
                11.5f, new Vector2(0.06f, 0.50f), new Vector2(0.94f, 0.75f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var statusTxt = FastMenuWidgets.CreateText(dlg.transform, _font,
                Loc.T("Перед установкой закройте SPT.Server и SPT.Launcher.\nПосле установки игра закроется автоматически.", "Close SPT.Server and SPT.Launcher before installing.\nThe game will close automatically after installation."),
                11f, new Vector2(0.06f, 0.22f), new Vector2(0.94f, 0.48f),
                TextAlignmentOptions.Center, new Color(0.88f, 0.84f, 0.72f, 1f));

            Button? installBtn = null;
            installBtn = FastMenuWidgets.CreateButton(dlg.transform, _font, Loc.T("УСТАНОВИТЬ / ОБНОВИТЬ", "INSTALL / UPDATE"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    if (_fikaInstalling) return;
                    _fikaInstalling = true;
                    if (installBtn != null) installBtn.interactable = false;
                    _ = RunFikaInstallAsync(overlay, statusTxt, installBtn, sptRoot, serverModsRoot);
                });
            var ibrt = installBtn.GetComponent<RectTransform>();
            ibrt.anchorMin = new Vector2(0.06f, 0.06f);
            ibrt.anchorMax = new Vector2(0.58f, 0.20f);
            ibrt.offsetMin = Vector2.zero;
            ibrt.offsetMax = Vector2.zero;

            var cancelBtn = FastMenuWidgets.CreateButton(dlg.transform, _font, Loc.Eft("Cancel"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    _fikaInstalling = false;
                    Destroy(overlay);
                });
            var cbrt = cancelBtn.GetComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0.62f, 0.06f);
            cbrt.anchorMax = new Vector2(0.94f, 0.20f);
            cbrt.offsetMin = Vector2.zero;
            cbrt.offsetMax = Vector2.zero;
        }

        private static bool IsAnySptProcessRunning(out string runningNames)
        {
            var found = new List<string>();
            foreach (var name in new[] { "SPT.Server", "SPT.Launcher" })
            {
                try
                {
                    if (Process.GetProcessesByName(name).Length > 0)
                        found.Add(name);
                }
                catch { }
            }
            runningNames = string.Join(", ", found);
            return found.Count > 0;
        }

        private async Task RunFikaInstallAsync(GameObject overlay, TextMeshProUGUI statusTxt, Button? installBtn, string sptRoot, string serverModsRoot)
        {
            try
            {
                while (IsAnySptProcessRunning(out string running))
                {
                    if (overlay == null) { _fikaInstalling = false; return; }
                    statusTxt.text = Loc.T($"<color=#E06050>Закройте {running}!</color>\nОжидание закрытия...", $"<color=#E06050>Close {running}!</color>\nWaiting for exit...");
                    await Task.Delay(500);
                }
                if (overlay == null) { _fikaInstalling = false; return; }

                statusTxt.text = Loc.T("<color=#E0C060>Поиск последних релизов Fika на GitHub...</color>", "<color=#E0C060>Searching latest Fika releases on GitHub...</color>");

                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("FastMenuMod/1.0");

                async Task<(string Version, string Url, string FileName)> FetchLatestZipAsync(string repo)
                {
                    string json = await http.GetStringAsync($"https://api.github.com/repos/{repo}/releases?per_page=5");
                    var arr = JArray.Parse(json);
                    foreach (var rel in arr)
                    {
                        var assets = rel["assets"] as JArray;
                        if (assets == null) continue;
                        foreach (var a in assets)
                        {
                            string? aname = a["name"]?.ToString();
                            string? url = a["browser_download_url"]?.ToString();
                            if (!string.IsNullOrEmpty(aname) && !string.IsNullOrEmpty(url) &&
                                aname.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                                aname.IndexOf("headless", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                return (rel["tag_name"]?.ToString() ?? "?", url, aname);
                            }
                        }
                    }
                    throw new InvalidOperationException(Loc.T($"Не найден ZIP-релиз в {repo}", $"ZIP release not found in {repo}"));
                }

                var clientRel = await FetchLatestZipAsync("project-fika/Fika-Plugin");
                var serverRel = await FetchLatestZipAsync("project-fika/Fika-Server-CSharp");
                if (overlay == null) { _fikaInstalling = false; return; }

                string tempDir = Path.Combine(sptRoot, "temp", "fika_install");
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                Directory.CreateDirectory(tempDir);

                string clientZip = Path.Combine(tempDir, clientRel.FileName);
                string serverZip = Path.Combine(tempDir, serverRel.FileName);

                statusTxt.text = Loc.T($"<color=#E0C060>Скачивание клиента {clientRel.Version}...</color>", $"<color=#E0C060>Downloading client {clientRel.Version}...</color>");
                await File.WriteAllBytesAsync(clientZip, await http.GetByteArrayAsync(clientRel.Url));

                statusTxt.text = Loc.T($"<color=#E0C060>Скачивание сервера {serverRel.Version}...</color>", $"<color=#E0C060>Downloading server {serverRel.Version}...</color>");
                await File.WriteAllBytesAsync(serverZip, await http.GetByteArrayAsync(serverRel.Url));

                statusTxt.text = Loc.T("<color=#E0C060>Распаковка сервера Fika...</color>", "<color=#E0C060>Extracting Fika server...</color>");
                Directory.CreateDirectory(serverModsRoot);
                using (var sz = ZipFile.OpenRead(serverZip))
                {
                    foreach (var entry in sz.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string norm = entry.FullName.Replace('\\', '/').TrimStart('/');
                        int idx = norm.IndexOf("user/mods/", StringComparison.OrdinalIgnoreCase);
                        string relPath = idx >= 0
                            ? norm.Substring(idx + "user/mods/".Length)
                            : norm.StartsWith("fika-server/", StringComparison.OrdinalIgnoreCase)
                                ? norm
                                : Path.Combine("fika-server", norm);
                        string dest = Path.Combine(serverModsRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
                        string? dir = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        entry.ExtractToFile(dest, true);
                    }
                }

                statusTxt.text = Loc.T("<color=#E0C060>Распаковка клиента Fika...</color>", "<color=#E0C060>Extracting Fika client...</color>");
                bool needsPostExitMove = false;
                string pendingClientDir = Path.Combine(tempDir, "pending_client");
                try
                {
                    using var cz = ZipFile.OpenRead(clientZip);
                    foreach (var entry in cz.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string norm = entry.FullName.Replace('\\', '/').TrimStart('/');
                        string dest = Path.Combine(sptRoot, norm.Replace('/', Path.DirectorySeparatorChar));
                        string? dir = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        entry.ExtractToFile(dest, true);
                    }
                }
                catch (IOException)
                {
                    needsPostExitMove = true;
                    Directory.CreateDirectory(pendingClientDir);
                    using var cz = ZipFile.OpenRead(clientZip);
                    foreach (var entry in cz.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string norm = entry.FullName.Replace('\\', '/').TrimStart('/');
                        string dest = Path.Combine(pendingClientDir, norm.Replace('/', Path.DirectorySeparatorChar));
                        string? dir = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        entry.ExtractToFile(dest, true);
                    }
                }

                statusTxt.text = Loc.T("<color=#7CC850>Готово! Игра закроется через 2 сек.\nЗапустите SPT.Server и SPT.Launcher заново.</color>", "<color=#7CC850>Done! The game will close in 2 sec.\nRestart SPT.Server and SPT.Launcher.</color>");
                await Task.Delay(2000);

                if (needsPostExitMove && Directory.Exists(pendingClientDir))
                {
                    string cmd = $"/c timeout /t 2 /nobreak >nul & xcopy /E /Y /Q \"{pendingClientDir}\\*\" \"{sptRoot}\\\" >nul & rmdir /S /Q \"{tempDir}\"";
                    Process.Start(new ProcessStartInfo("cmd.exe", cmd)
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                else
                {
                    try { Directory.Delete(tempDir, true); } catch { }
                }

                Application.Quit();
            }
            catch (Exception ex)
            {
                _fikaInstalling = false;
                if (installBtn != null) installBtn.interactable = true;
                if (statusTxt != null)
                    statusTxt.text = Loc.T($"<color=#E05050>Ошибка: {ex.Message}</color>", $"<color=#E05050>Error: {ex.Message}</color>");
            }
        }

        private void ResetCurrentTabToDefault()
        {
            var sm = GetSettingsManager();
            if (sm == null) return;
            void TryReset(object? ctrl)
            {
                if (ctrl == null) return;
                var m = HarmonyLib.AccessTools.Method(ctrl.GetType(), "ResetToDefault")
                     ?? HarmonyLib.AccessTools.Method(ctrl.GetType(), "Default");
                m?.Invoke(ctrl, null);
            }
            if (_settingsTab == 0)
            {
                TryReset(sm.Game);
                TryReset(sm.Graphics);
                TryReset(sm.Sound);
                FastMenuColorGradeHelper.ResetDefaults();
            }
            else if (_settingsTab == 1)
            {
                TryReset(sm.Control);
                SaveControlSettings();
            }
            else
            {
                TryReset(sm.PostFx);
                if (_settingsTab == 2) FastMenuColorGradeHelper.ResetDefaults();
            }
            RebuildList();
            if (_statusText != null) _statusText.text = Loc.T("Сброшено по умолчанию", "Reset to defaults");
        }

        private static bool _languageRestartPending;

        private void AddLanguageSection()
        {
            AddSectionHeader(Loc.T("ЯЗЫК ИНТЕРФЕЙСА / LANGUAGE", "INTERFACE LANGUAGE"));
            string GetModeLabel(ModLanguageMode m) => m == ModLanguageMode.Ru ? "Русский" : "English";
            AddCycleRow(Loc.T("Язык мода", "Mod Language"), GetModeLabel(Loc.PendingMode), () =>
            {
                Loc.PendingMode = Loc.PendingMode == ModLanguageMode.Ru ? ModLanguageMode.En : ModLanguageMode.Ru;
                Loc.SyncGameLanguage(applyNow: false, saveSetting: true, overrideMode: Loc.PendingMode);
                _languageRestartPending = true;
                RebuildList();
            });

            if (_languageRestartPending)
            {
                var warnRow = FastMenuWidgets.CreatePanel("LangRestartNotice", _listContent, Vector2.zero, Vector2.one,
                    new Color(0.18f, 0.06f, 0.06f, 0.92f), new Color(0.65f, 0.20f, 0.20f, 0.9f));
                var le = warnRow.AddComponent<LayoutElement>();
                le.preferredHeight = 26f;
                le.minHeight = 26f;
                FastMenuWidgets.CreateText(warnRow.transform, _font,
                    Loc.T("Чтобы смена языка полностью вступила в силу, перезапустите игру.",
                          "Restart the game for the language change to take full effect."),
                    12f, new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                    TextAlignmentOptions.MidlineLeft, new Color(0.98f, 0.42f, 0.42f, 1f));
            }
        }

        private void Add3DColorGradeSection()
        {
            AddSectionHeader(Loc.T("3D-ГРАФИКА (МИР И 3D-МОДЕЛИ, БЕЗ ИНТЕРФЕЙСА)", "3D GRAPHICS (WORLD & 3D MODELS, NO UI)"));
            FastMenuColorGradeHelper.EnsureLoaded();

            AddSliderRow(Loc.T("Яркость (3D / Мир)", "Brightness (3D / World)"), FastMenuColorGradeHelper.Brightness3D, -100f, 100f, true, "0", v =>
            {
                FastMenuColorGradeHelper.Brightness3D = v;
                FastMenuColorGradeHelper.SaveAndApplyAll();
            });

            AddSliderRow(Loc.T("Контрастность (3D / Мир)", "Contrast (3D / World)"), FastMenuColorGradeHelper.Contrast3D, -100f, 100f, true, "0", v =>
            {
                FastMenuColorGradeHelper.Contrast3D = v;
                FastMenuColorGradeHelper.SaveAndApplyAll();
            });

            AddSliderRow(Loc.T("Гамма (3D / Мир)", "Gamma (3D / World)"), FastMenuColorGradeHelper.Gamma3D, 0.25f, 3.0f, false, "0.00", v =>
            {
                FastMenuColorGradeHelper.Gamma3D = (float)Math.Round(v, 2);
                FastMenuColorGradeHelper.SaveAndApplyAll();
            });
        }

        private void AddDisplayResolutionControls()
        {
            var uniqueRes = Screen.resolutions
                .Select(r => (w: r.width, h: r.height))
                .Distinct()
                .OrderBy(r => r.w * r.h)
                .ThenBy(r => r.w)
                .ToList();
            if (!uniqueRes.Any(r => r.w == Screen.width && r.h == Screen.height))
                uniqueRes.Add((Screen.width, Screen.height));
            uniqueRes = uniqueRes.OrderBy(r => r.w * r.h).ThenBy(r => r.w).ToList();

            if (uniqueRes.Count > 0)
            {
                TextMeshProUGUI? resVal = null;
                var resItems = uniqueRes
                    .Select(r => ($"{r.w} x {r.h}", (Action)(() =>
                    {
                        Screen.SetResolution(r.w, r.h, Screen.fullScreenMode);
                        if (resVal != null) resVal.text = $"{r.w} x {r.h}";
                        FastMenuUI.NotifyDisplayLayoutChanged();
                    })))
                    .ToList();
                resVal = AddDropdownRow(Loc.T("Разрешение экрана", "Screen Resolution"),
                    $"{Screen.width} x {Screen.height}", () => resItems);
            }

            var modes = new[]
            {
                (FullScreenMode.ExclusiveFullScreen, Loc.Eft("exclusivefullscreen")),
                (FullScreenMode.FullScreenWindow, Loc.T("Без рамки", "Borderless")),
                (FullScreenMode.Windowed, Loc.T("Оконный", "Windowed"))
            };
            string ModeLabel(FullScreenMode m) => modes.FirstOrDefault(x => x.Item1 == m).Item2 ?? m.ToString();
            TextMeshProUGUI? modeVal = null;
            modeVal = AddDropdownRow(Loc.T("Режим экрана", "Fullscreen mode"), ModeLabel(Screen.fullScreenMode), () =>
                modes.Select(m => (m.Item2, (Action)(() =>
                {
                    Screen.SetResolution(Screen.width, Screen.height, m.Item1);
                    if (modeVal != null) modeVal.text = m.Item2;
                    FastMenuUI.NotifyDisplayLayoutChanged();
                }))).ToList());

            try
            {
                var dsSetting = GetSettingsManager()?.Graphics?.Settings?.DisplaySettings;
                if (dsSetting != null)
                {
                    var dsVal = dsSetting.Value;
                    var presets = new (int X, int Y)[] { (16, 9), (16, 10), (21, 9), (4, 3), (5, 4), (32, 9) };
                    TextMeshProUGUI? arVal = null;
                    arVal = AddDropdownRow(Loc.T("Соотношение сторон", "Aspect Ratio"), $"{dsVal.AspectRatio.X}:{dsVal.AspectRatio.Y}", () =>
                        presets.Select(p => ($"{p.X}:{p.Y}", (Action)(() =>
                        {
                            var cur = dsSetting.Value;
                            var arObj = cur.AspectRatio;
                            var xProp = HarmonyLib.AccessTools.Property(arObj.GetType(), "X");
                            var yProp = HarmonyLib.AccessTools.Property(arObj.GetType(), "Y");
                            object boxed = arObj;
                            xProp?.SetValue(boxed, p.X);
                            yProp?.SetValue(boxed, p.Y);
                            cur.AspectRatio = (EFT.Settings.Graphics.AspectRatio)boxed;
                            dsSetting.Value = cur;
                            if (arVal != null) arVal.text = $"{p.X}:{p.Y}";
                            FastMenuUI.NotifyDisplayLayoutChanged();
                        }))).ToList());
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log?.LogWarning($"AspectRatio control skipped: {ex.Message}");
            }
        }

        private void AddFallbackUnitySettings()
        {
            AddDisplayResolutionControls();
            TextMeshProUGUI? v2 = null, v3 = null;
            v2 = AddCycleRow("VSync", QualitySettings.vSyncCount > 0 ? Loc.Eft("on") : Loc.Eft("off"), () =>
            {
                QualitySettings.vSyncCount = QualitySettings.vSyncCount > 0 ? 0 : 1;
                if (v2 != null) v2.text = QualitySettings.vSyncCount > 0 ? Loc.Eft("on") : Loc.Eft("off");
            });
            v3 = AddCycleRow(Loc.T("Работа в фоне (Alt+Tab)", "Run in background (Alt+Tab)"), Application.runInBackground ? Loc.Eft("on") : Loc.Eft("off"), () =>
            {
                Application.runInBackground = !Application.runInBackground;
                if (v3 != null) v3.text = Application.runInBackground ? Loc.Eft("on") : Loc.Eft("off");
            });
            var fpsCaps = new[] { 30, 60, 120, 144, -1 };
            string FpsLabel(int f) => f <= 0 ? Loc.T("Без лимита", "Unlimited") : f.ToString();
            TextMeshProUGUI? v4 = null;
            v4 = AddDropdownRow(Loc.T("Ограничение кадров (FPS)", "Framerate Limit (FPS)"), FpsLabel(Application.targetFrameRate), () =>
                fpsCaps.Select(f => (FpsLabel(f), (Action)(() =>
                {
                    Application.targetFrameRate = f;
                    if (v4 != null) v4.text = FpsLabel(f);
                }))).ToList());
        }

        private async void SaveAllSettings()
        {
            var sm = GetSettingsManager();
            if (sm == null) return;
            if (sm.Game != null) await sm.Game.Save();
            if (sm.Graphics != null) await sm.Graphics.Save();
            if (sm.Sound != null) await sm.Sound.Save();
            if (sm.Control != null) await sm.Control.Save();
            if (sm.PostFx != null) await sm.PostFx.Save();
        }

        private void AddSectionHeader(string title)
        {
            var row = FastMenuWidgets.CreatePanel($"SecHdr_{title}", _listContent, Vector2.zero, Vector2.one,
                new Color(0.11f, 0.12f, 0.09f, 1f), FastMenuWidgets.BorderOlive);
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 28f;
            le.minHeight = 28f;
            FastMenuWidgets.CreateText(row.transform, _font, title, 13f,
                new Vector2(0.02f, 0f), new Vector2(0.98f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
        }

        private GameObject? _activeDropdownBlocker;

        private void CloseOptionDropdown()
        {
            if (_activeDropdownBlocker != null)
            {
                Destroy(_activeDropdownBlocker);
                _activeDropdownBlocker = null;
            }
        }

        private void ShowOptionDropdown(RectTransform anchorRt, IReadOnlyList<(string Label, Action OnSelect)> options, string? currentLabel)
        {
            CloseOptionDropdown();
            if (options == null || options.Count == 0) return;

            var hostCanvas = GetComponentInParent<Canvas>();
            Transform root = hostCanvas != null ? hostCanvas.transform : transform;

            var blocker = FastMenuWidgets.CreateRect("SettingsDropdownBlocker", root, Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.25f));
            blocker.AddComponent<Button>().onClick.AddListener(CloseOptionDropdown);
            _activeDropdownBlocker = blocker;

            const float itemH = 28f;
            const float pad = 6f;
            const float width = 230f;
            float contentH = options.Count * itemH + (options.Count - 1) * 2f + pad * 2f;
            float maxH = 340f;
            float panelH = Mathf.Min(maxH, contentH);

            var menu = FastMenuWidgets.CreatePanel("SettingsDropdownMenu", blocker.transform, Vector2.zero, Vector2.zero,
                new Color(0.055f, 0.06f, 0.07f, 0.99f), FastMenuWidgets.BorderOlive);
            var mrt = menu.GetComponent<RectTransform>();
            mrt.pivot = new Vector2(1f, 1f);
            mrt.anchorMin = Vector2.zero;
            mrt.anchorMax = Vector2.zero;
            mrt.sizeDelta = new Vector2(width, panelH);

            Vector3[] corners = new Vector3[4];
            anchorRt.GetWorldCorners(corners);
            // corners[0] = bottom-left, corners[2] = top-right, corners[3] = bottom-right
            Vector2 sc = FastMenuWidgets.GetCanvasScale(mrt);
            float posX = Mathf.Clamp(corners[3].x, width * sc.x + 8f, Screen.width - 8f);
            float posY = corners[3].y - 2f * sc.y;
            if (posY - panelH * sc.y < 8f)
                posY = Mathf.Min(Screen.height - 8f, corners[2].y + panelH * sc.y + 2f * sc.y);
            posY = Mathf.Clamp(posY, panelH * sc.y + 8f, Mathf.Max(panelH * sc.y + 8f, Screen.height - 8f));
            mrt.position = new Vector3(posX, posY, 0f);

            var (_, content) = FastMenuWidgets.CreateVerticalScroll(menu.transform, "DropScroll", 32f);
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            foreach (var opt in options)
            {
                bool isCur = !string.IsNullOrEmpty(currentLabel) && string.Equals(opt.Label, currentLabel, StringComparison.OrdinalIgnoreCase);
                var captured = opt;
                var obtn = FastMenuWidgets.CreateButton(content, _font, captured.Label, 12f,
                    isCur ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    isCur ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        CloseOptionDropdown();
                        captured.OnSelect?.Invoke();
                        SaveAllSettings();
                    });
                var le = obtn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = itemH;
                le.minHeight = itemH;
            }
            blocker.transform.SetAsLastSibling();
        }

        private TextMeshProUGUI AddDropdownRow(string label, string initialVal, Func<IReadOnlyList<(string Label, Action OnSelect)>> getOptions, string? btnLabel = null)
        {
            btnLabel ??= Loc.Eft("ChangeButton");
            var row = FastMenuWidgets.CreatePanel("SetRow", _listContent, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = 32f;
            rle.minHeight = 32f;

            FastMenuWidgets.CreateText(row.transform, _font, label, 12f,
                new Vector2(0.02f, 0f), new Vector2(0.58f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            var valTxt = FastMenuWidgets.CreateText(row.transform, _font, initialVal, 12f,
                new Vector2(0.58f, 0f), new Vector2(0.80f, 1f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            Button? btn = null;
            btn = FastMenuWidgets.CreateButton(row.transform, _font, btnLabel, 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    var opts = getOptions?.Invoke();
                    if (opts != null && opts.Count > 0 && btn != null)
                        ShowOptionDropdown(btn.GetComponent<RectTransform>(), opts, valTxt?.text);
                });
            var brt = btn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.81f, 0.12f);
            brt.anchorMax = new Vector2(0.98f, 0.88f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            return valTxt;
        }

        private TextMeshProUGUI AddCycleRow(string label, string initialVal, Action onClick, string? btnLabel = null)
        {
            btnLabel ??= Loc.Eft("ChangeButton");
            var row = FastMenuWidgets.CreatePanel("SetRow", _listContent, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = 32f;
            rle.minHeight = 32f;

            FastMenuWidgets.CreateText(row.transform, _font, label, 12f,
                new Vector2(0.02f, 0f), new Vector2(0.58f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            var valTxt = FastMenuWidgets.CreateText(row.transform, _font, initialVal, 12f,
                new Vector2(0.58f, 0f), new Vector2(0.80f, 1f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            float lastClickAt = -1f;
            int lastClickFrame = -1;
            var btn = FastMenuWidgets.CreateButton(row.transform, _font, btnLabel, 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    if (lastClickFrame == Time.frameCount || Time.unscaledTime - lastClickAt < 0.28f) return;
                    lastClickFrame = Time.frameCount;
                    lastClickAt = Time.unscaledTime;
                    onClick?.Invoke();
                    SaveAllSettings();
                });
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            var brt = btn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.81f, 0.12f);
            brt.anchorMax = new Vector2(0.98f, 0.88f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            return valTxt;
        }

        private void AddSliderRow(string label, float initialVal, float minVal, float maxVal, bool wholeNumbers, string numFmt, Action<float> onChanged)
        {
            var row = FastMenuWidgets.CreatePanel("SetSliderRow", _listContent, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = 32f;
            rle.minHeight = 32f;

            FastMenuWidgets.CreateText(row.transform, _font, label, 12f,
                new Vector2(0.02f, 0f), new Vector2(0.58f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            BuildSliderWithInput(row.transform,
                new Vector2(0.60f, 0.22f), new Vector2(0.915f, 0.78f),
                new Vector2(0.930f, 0.12f), new Vector2(0.980f, 0.88f),
                initialVal, minVal, maxVal, wholeNumbers, numFmt, v =>
                {
                    onChanged?.Invoke(v);
                    SaveAllSettings();
                });
        }

        private void BuildSliderWithInput(Transform parent,
            Vector2 sliderMin, Vector2 sliderMax,
            Vector2 inputMin, Vector2 inputMax,
            float initialVal, float minVal, float maxVal, bool wholeNumbers, string numFmt,
            Action<float> onChanged)
        {
            if (maxVal <= minVal) maxVal = minVal + 1f;
            float clampedInit = Mathf.Clamp(initialVal, minVal, maxVal);
            if (wholeNumbers) clampedInit = Mathf.Round(clampedInit);

            var sliderGo = new GameObject("SettingSlider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(parent, false);
            var srt = sliderGo.GetComponent<RectTransform>();
            srt.anchorMin = sliderMin;
            srt.anchorMax = sliderMax;
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = Vector2.zero;

            FastMenuWidgets.CreateRect("Background", sliderGo.transform, new Vector2(0f, 0.28f), new Vector2(1f, 0.72f), new Color(0.14f, 0.15f, 0.17f, 1f));
            var fillArea = FastMenuWidgets.CreateRect("FillArea", sliderGo.transform, new Vector2(0f, 0.28f), new Vector2(1f, 0.72f), Color.clear);
            var fillGo = FastMenuWidgets.CreateRect("Fill", fillArea.transform, Vector2.zero, Vector2.one, new Color(0.58f, 0.50f, 0.24f, 1f));
            var handleArea = FastMenuWidgets.CreateRect("HandleArea", sliderGo.transform, Vector2.zero, Vector2.one, Color.clear);
            var handleGo = FastMenuWidgets.CreateRect("Handle", handleArea.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), FastMenuWidgets.TextGold);
            handleGo.GetComponent<RectTransform>().sizeDelta = new Vector2(12f, 0f);

            var slider = sliderGo.GetComponent<Slider>();
            slider.minValue = minVal;
            slider.maxValue = maxVal;
            slider.wholeNumbers = wholeNumbers;
            slider.fillRect = fillGo.GetComponent<RectTransform>();
            slider.handleRect = handleGo.GetComponent<RectTransform>();
            slider.targetGraphic = handleGo.GetComponent<Image>();
            slider.value = clampedInit;

            var inp = FastMenuWidgets.CreateInputField(parent, _font, clampedInit.ToString(numFmt), 12f, inputMin, inputMax);
            inp.contentType = wholeNumbers ? TMP_InputField.ContentType.IntegerNumber : TMP_InputField.ContentType.DecimalNumber;
            inp.text = clampedInit.ToString(numFmt, System.Globalization.CultureInfo.InvariantCulture);

            bool syncing = false;
            slider.onValueChanged.AddListener(v =>
            {
                if (syncing) return;
                syncing = true;
                float nv = wholeNumbers ? Mathf.Round(v) : (float)Math.Round(v, 2);
                inp.text = nv.ToString(numFmt, System.Globalization.CultureInfo.InvariantCulture);
                onChanged?.Invoke(nv);
                syncing = false;
            });

            inp.onEndEdit.AddListener(s =>
            {
                if (syncing) return;
                syncing = true;
                string norm = (s ?? "").Replace(',', '.');
                if (float.TryParse(norm, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed))
                {
                    float nv = Mathf.Clamp(parsed, minVal, maxVal);
                    if (wholeNumbers) nv = Mathf.Round(nv);
                    else nv = (float)Math.Round(nv, 2);
                    slider.value = nv;
                    inp.text = nv.ToString(numFmt, System.Globalization.CultureInfo.InvariantCulture);
                    onChanged?.Invoke(nv);
                }
                else
                {
                    float cur = wholeNumbers ? Mathf.Round(slider.value) : (float)Math.Round(slider.value, 2);
                    inp.text = cur.ToString(numFmt, System.Globalization.CultureInfo.InvariantCulture);
                }
                syncing = false;
            });
        }
    }

    internal static class FastMenuColorGradeHelper
    {
        private const string KeyBrightness = "FastMenu_3DBrightness";
        private const string KeyContrast = "FastMenu_3DContrast";
        private const string KeyGamma = "FastMenu_3DGamma";
        private static bool _loaded;
        private static Shader? _bcgShader;

        public static float Brightness3D;
        public static float Contrast3D;
        public static float Gamma3D = 1f;

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            Brightness3D = PlayerPrefs.GetFloat(KeyBrightness, 0f);
            Contrast3D = PlayerPrefs.GetFloat(KeyContrast, 0f);
            Gamma3D = PlayerPrefs.GetFloat(KeyGamma, 1f);
        }

        public static void ResetDefaults()
        {
            _loaded = true;
            Brightness3D = 0f;
            Contrast3D = 0f;
            Gamma3D = 1f;
            SaveAndApplyAll();
        }

        public static void SaveAndApplyAll()
        {
            EnsureLoaded();
            PlayerPrefs.SetFloat(KeyBrightness, Brightness3D);
            PlayerPrefs.SetFloat(KeyContrast, Contrast3D);
            PlayerPrefs.SetFloat(KeyGamma, Gamma3D);
            PlayerPrefs.Save();
            ApplyToAll3DCameras();
        }

        public static void AttachToCamera(Camera? cam)
        {
            if (cam == null) return;
            EnsureLoaded();
            bool isOpticCam = cam != Camera.main &&
                (cam.name.IndexOf("Optic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 cam.name.IndexOf("Scope", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 cam.name.IndexOf("Sight", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 cam.GetComponentInParent<EFT.CameraControl.OpticSight>() != null ||
                 cam.GetComponentInParent<EFT.CameraControl.OpticComponentUpdater>() != null);
            bool inRaid = CustomDragState.IsActuallyInRaid;
            if (!inRaid || isOpticCam)
            {
                var existingBcg = cam.GetComponent<CC_BrightnessContrastGamma>();
                if (existingBcg != null)
                {
                    existingBcg.brightness = 0f;
                    existingBcg.contrast = 0f;
                    existingBcg.gamma = 1f;
                    existingBcg.enabled = false;
                }
                return;
            }
            if (_bcgShader == null)
            {
                _bcgShader = Resources.FindObjectsOfTypeAll<Shader>()
                    .FirstOrDefault(s => s != null && s.name.IndexOf("BrightnessContrastGamma", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? Shader.Find("Hidden/CC_BrightnessContrastGamma");
            }
            if (_bcgShader == null) return;

            var bcg = cam.GetComponent<CC_BrightnessContrastGamma>() ?? cam.gameObject.AddComponent<CC_BrightnessContrastGamma>();
            bcg.shader = _bcgShader;
            bcg.brightness = Brightness3D;
            bcg.contrast = Contrast3D;
            bcg.gamma = Gamma3D;
            bcg.enabled = Mathf.Abs(Brightness3D) > 0.01f || Mathf.Abs(Contrast3D) > 0.01f || Mathf.Abs(Gamma3D - 1f) > 0.01f;
        }

        public static void ApplyToAll3DCameras()
        {
            if (Camera.main != null)
                AttachToCamera(Camera.main);
            foreach (var cam in UnityEngine.Object.FindObjectsOfType<Camera>(true))
            {
                if (cam == null) continue;
                if (cam.targetTexture != null || cam.CompareTag("MainCamera"))
                    AttachToCamera(cam);
            }
        }
    }

    internal sealed class SettingsResizeHandle : MonoBehaviour, UnityEngine.EventSystems.IDragHandler
    {
        public RectTransform TargetWindow = null!;
        public int DirX; // -1 left, 1 right
        public int DirY; // -1 bottom, 1 top
        public float MinWidth = 600f;
        public float MinHeight = 340f;
        public Action? OnResized;

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (TargetWindow == null) return;
            float sx = TargetWindow.lossyScale.x > 0.01f ? TargetWindow.lossyScale.x : 1f;
            float sy = TargetWindow.lossyScale.y > 0.01f ? TargetWindow.lossyScale.y : 1f;
            float dx = eventData.delta.x / sx;
            float dy = eventData.delta.y / sy;

            Vector2 size = TargetWindow.sizeDelta;
            Vector2 pos = TargetWindow.anchoredPosition;
            float minW = MinWidth;
            float minH = MinHeight;
            float maxW = Screen.width * 0.98f / sx;
            float maxH = Screen.height * 0.96f / sy;

            if (DirX != 0)
            {
                float newW = Mathf.Clamp(size.x + dx * DirX, minW, maxW);
                float actualDeltaW = newW - size.x;
                size.x = newW;
                pos.x += DirX > 0
                    ? actualDeltaW * TargetWindow.pivot.x
                    : -actualDeltaW * (1f - TargetWindow.pivot.x);
            }
            if (DirY != 0)
            {
                float newH = Mathf.Clamp(size.y + dy * DirY, minH, maxH);
                float actualDeltaH = newH - size.y;
                size.y = newH;
                pos.y += DirY > 0
                    ? actualDeltaH * TargetWindow.pivot.y
                    : -actualDeltaH * (1f - TargetWindow.pivot.y);
            }

            TargetWindow.sizeDelta = size;
            TargetWindow.anchoredPosition = pos;
            OnResized?.Invoke();
        }
    }
}
