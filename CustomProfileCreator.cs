using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EFT;
using EFT.Customization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomProfileCreator : MonoBehaviour
    {
        private IEftSession _session = null!;
        private TMP_FontAsset? _font;
        private TaskCompletionSource<bool> _tcs = null!;

        private EPlayerSide _selectedSide = EPlayerSide.Bear;
        private string _selectedHeadId = "";
        private string _selectedVoiceId = "";
        private bool _isSubmitting;

        private readonly List<BaseCustomizationItem> _allHeads = new();
        private readonly List<BaseCustomizationItem> _allVoices = new();
        private readonly List<BaseCustomizationItem> _allClothing = new();

        private Image _bearBtnImg = null!;
        private Image _usecBtnImg = null!;
        private TMP_InputField _nickInput = null!;
        private RectTransform _headsContent = null!;
        private RectTransform _voicesContent = null!;
        private TextMeshProUGUI _statusText = null!;

        private GameObject? _previewStage;
        private Transform? _stageCam;
        private EFT.UI.PlayerModelLoader? _modelLoader;
        private CancellationTokenSource? _previewCts;
        private RenderTexture? _previewRt;
        private RawImage? _previewRawImg;
        private Transform? _modelPivot;
        private AudioSource? _voiceAudio;
        private int _voicePlaySeq;
        private PlayerVoiceLoader? _vanillaVoiceLoader;
        private readonly List<AssetBundle> _loadedVoiceBundles = new();

        public static Task ShowAsync(IEftSession session)
        {
            var tcs = new TaskCompletionSource<bool>();
            var go = new GameObject("FastMenu_ProfileCreatorCanvas");
            DontDestroyOnLoad(go);

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 25000;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            go.AddComponent<GraphicRaycaster>();

            var creator = go.AddComponent<CustomProfileCreator>();
            creator.Init(session, tcs);
            return tcs.Task;
        }

        private void Init(IEftSession session, TaskCompletionSource<bool> tcs)
        {
            _session = session;
            _tcs = tcs;
            _font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>()
                .FirstOrDefault(f => f != null && f.name.IndexOf("Bender", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f != null);

            BuildUI();
            LoadCustomizationsAsync();
        }

        private void BuildUI()
        {
            // Dark fullscreen backdrop
            FastMenuWidgets.CreateRect("Backdrop", transform, Vector2.zero, Vector2.one,
                new Color(0.02f, 0.022f, 0.028f, 0.98f));

            // Left half: 3D Character Preview (0.03 .. 0.44 X, 0.08 .. 0.92 Y) — transparent, no frame
            var previewPanel = FastMenuWidgets.CreateRect("Character3DPanel", transform,
                new Vector2(0.03f, 0.08f), new Vector2(0.44f, 0.92f), Color.clear);

            var rawGo = new GameObject("Char3DRaw", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(previewPanel.transform, false);
            var rrt = rawGo.GetComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0.02f, 0.02f);
            rrt.anchorMax = new Vector2(0.98f, 0.98f);
            rrt.offsetMin = Vector2.zero;
            rrt.offsetMax = Vector2.zero;
            _previewRawImg = rawGo.GetComponent<RawImage>();
            _previewRawImg.color = Color.white;
            var arf = rawGo.AddComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            arf.aspectRatio = 900f / 1080f;
            var rot = rawGo.AddComponent<CharPreviewRotator>();
            rot.GetContext = () => (_previewStage != null ? _previewStage.transform : null, _stageCam, _modelPivot);

            // Right half: Profile Creation Controls (0.46 .. 0.97 X, 0.08 .. 0.92 Y)
            var panel = FastMenuWidgets.CreatePanel("CreatorPanel", transform,
                new Vector2(0.46f, 0.08f), new Vector2(0.97f, 0.92f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            FastMenuWidgets.CreateText(panel.transform, _font, "СОЗДАНИЕ ПРОФИЛЯ ЧВК", 18f,
                new Vector2(0.04f, 0.90f), new Vector2(0.96f, 0.98f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            // Side selection: BEAR | USEC
            FastMenuWidgets.CreateText(panel.transform, _font, "СТОРОНА:", 13f,
                new Vector2(0.05f, 0.82f), new Vector2(0.22f, 0.88f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            var bearBtn = FastMenuWidgets.CreateButton(panel.transform, _font, "BEAR", 14f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => SelectSide(EPlayerSide.Bear));
            _bearBtnImg = bearBtn.GetComponent<Image>();
            var brt = bearBtn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.23f, 0.82f);
            brt.anchorMax = new Vector2(0.58f, 0.88f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;

            var usecBtn = FastMenuWidgets.CreateButton(panel.transform, _font, "USEC", 14f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => SelectSide(EPlayerSide.Usec));
            _usecBtnImg = usecBtn.GetComponent<Image>();
            var urt = usecBtn.GetComponent<RectTransform>();
            urt.anchorMin = new Vector2(0.60f, 0.82f);
            urt.anchorMax = new Vector2(0.95f, 0.88f);
            urt.offsetMin = Vector2.zero;
            urt.offsetMax = Vector2.zero;

            // Nickname input
            FastMenuWidgets.CreateText(panel.transform, _font, "ИМЯ ЧВК:", 13f,
                new Vector2(0.05f, 0.73f), new Vector2(0.22f, 0.79f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            var nickBox = FastMenuWidgets.CreatePanel("NickBox", panel.transform,
                new Vector2(0.23f, 0.73f), new Vector2(0.95f, 0.79f),
                new Color(0.07f, 0.075f, 0.085f, 1f), FastMenuWidgets.BorderOlive);
            _nickInput = nickBox.AddComponent<TMP_InputField>();
            var area = FastMenuWidgets.CreateRect("TextArea", nickBox.transform, Vector2.zero, Vector2.one, Color.clear);
            area.AddComponent<RectMask2D>();
            var art = area.GetComponent<RectTransform>();
            art.offsetMin = new Vector2(8f, 2f);
            art.offsetMax = new Vector2(-8f, -2f);
            _nickInput.textViewport = art;
            _nickInput.placeholder = FastMenuWidgets.CreateText(area.transform, _font, "Введите имя персонажа...", 13.5f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _nickInput.textComponent = FastMenuWidgets.CreateText(area.transform, _font, "", 13.5f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            // Heads (Left) & Voices (Right)
            FastMenuWidgets.CreateText(panel.transform, _font, "ВНЕШНОСТЬ (ГОЛОВА)", 12.5f,
                new Vector2(0.05f, 0.65f), new Vector2(0.48f, 0.71f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            var headsPanel = FastMenuWidgets.CreatePanel("HeadsPanel", panel.transform,
                new Vector2(0.05f, 0.16f), new Vector2(0.48f, 0.65f),
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var (_, hContent) = FastMenuWidgets.CreateVerticalScroll(headsPanel.transform, "HeadsScroll");
            hContent.offsetMin = Vector2.zero;
            hContent.offsetMax = Vector2.zero;
            _headsContent = hContent;
            var hvlg = hContent.gameObject.AddComponent<VerticalLayoutGroup>();
            hvlg.padding = new RectOffset(4, 4, 4, 4);
            hvlg.spacing = 4f;
            hvlg.childControlWidth = true;
            hvlg.childControlHeight = true;
            hvlg.childForceExpandWidth = true;
            hvlg.childForceExpandHeight = false;
            hContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            FastMenuWidgets.CreateText(panel.transform, _font, "ГОЛОС", 12.5f,
                new Vector2(0.52f, 0.65f), new Vector2(0.95f, 0.71f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            var voicesPanel = FastMenuWidgets.CreatePanel("VoicesPanel", panel.transform,
                new Vector2(0.52f, 0.16f), new Vector2(0.95f, 0.65f),
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var (_, vContent) = FastMenuWidgets.CreateVerticalScroll(voicesPanel.transform, "VoicesScroll");
            vContent.offsetMin = Vector2.zero;
            vContent.offsetMax = Vector2.zero;
            _voicesContent = vContent;
            var vvlg = vContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vvlg.padding = new RectOffset(4, 4, 4, 4);
            vvlg.spacing = 4f;
            vvlg.childControlWidth = true;
            vvlg.childControlHeight = true;
            vvlg.childForceExpandWidth = true;
            vvlg.childForceExpandHeight = false;
            vContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _statusText = FastMenuWidgets.CreateText(panel.transform, _font, "Загрузка доступных опций...", 12f,
                new Vector2(0.05f, 0.09f), new Vector2(0.95f, 0.15f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextDim);

            var createBtn = FastMenuWidgets.CreateButton(panel.transform, _font, "СОЗДАТЬ ПРОФИЛЬ", 14.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, SubmitProfileAsync);
            var cbrt = createBtn.GetComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0.28f, 0.02f);
            cbrt.anchorMax = new Vector2(0.72f, 0.09f);
            cbrt.offsetMin = Vector2.zero;
            cbrt.offsetMax = Vector2.zero;
        }

        private async void LoadCustomizationsAsync()
        {
            try
            {
                _session.GetReservedNickname(res =>
                {
                    if (res.Succeed && !string.IsNullOrEmpty(res.Value) && _nickInput != null && string.IsNullOrEmpty(_nickInput.text))
                        _nickInput.text = res.Value;
                });

                var dict = await _session.GetAllCustomizations();
                _allHeads.Clear();
                _allVoices.Clear();
                _allClothing.Clear();
                if (dict != null)
                {
                    foreach (var item in dict.Values)
                    {
                        if (item == null) continue;
                        if (item.Category == ECustomizationItemCategory.Head)
                        {
                            string hn = (item.Name ?? "") + " " + (item.NameLocalizationKey ?? "");
                            if (hn.IndexOf("mannequin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                hn.IndexOf("манекен", StringComparison.OrdinalIgnoreCase) >= 0)
                                continue;
                            _allHeads.Add(item);
                        }
                        else if (item.Category == ECustomizationItemCategory.Voice) _allVoices.Add(item);
                        else if (item.Category == ECustomizationItemCategory.Clothing) _allClothing.Add(item);
                    }
                }
                _statusText.text = "Выберите сторону, имя, внешность и голос";
                RefreshLists();
                UpdateCharacterPreviewAsync();
            }
            catch (Exception ex)
            {
                _statusText.text = $"Ошибка загрузки кастомизации: {ex.Message}";
            }
        }

        private void SelectSide(EPlayerSide side)
        {
            _selectedSide = side;
            _selectedHeadId = "";
            _selectedVoiceId = "";
            if (_bearBtnImg != null) _bearBtnImg.color = side == EPlayerSide.Bear ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
            if (_usecBtnImg != null) _usecBtnImg.color = side == EPlayerSide.Usec ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
            RefreshLists();
            UpdateCharacterPreviewAsync();
        }

        private void RefreshLists()
        {
            if (_headsContent == null || _voicesContent == null) return;
            for (int i = _headsContent.childCount - 1; i >= 0; i--) Destroy(_headsContent.GetChild(i).gameObject);
            for (int i = _voicesContent.childCount - 1; i >= 0; i--) Destroy(_voicesContent.GetChild(i).gameObject);

            var heads = _allHeads.Where(h => h.Side != null && h.Side.Contains(_selectedSide)).ToList();
            if (heads.Count == 0) heads = _allHeads;
            string defaultHeadId = _selectedSide == EPlayerSide.Bear ? "5cc084dd14c02e000b0550a3" : "5cde96047d6c8b20b577f016";
            if (string.IsNullOrEmpty(_selectedHeadId) && heads.Count > 0)
            {
                var defHead = heads.FirstOrDefault(h => h.Id == defaultHeadId)
                    ?? heads.FirstOrDefault(h => h.Name != null && h.Name.IndexOf("Default", StringComparison.OrdinalIgnoreCase) >= 0);
                _selectedHeadId = (defHead ?? heads[0]).Id;
            }

            foreach (var h in heads)
            {
                string id = h.Id;
                string label = FormatCustomizationLabel(h);
                bool sel = _selectedHeadId == id;
                var btn = FastMenuWidgets.CreateButton(_headsContent, _font, label, 12f,
                    sel ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    sel ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        _selectedHeadId = id;
                        RefreshLists();
                        UpdateCharacterPreviewAsync();
                    });
                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 28f;
                le.minHeight = 28f;
            }

            var voices = _allVoices.Where(v => v.Side != null && v.Side.Contains(_selectedSide)).ToList();
            if (voices.Count == 0) voices = _allVoices;
            if (string.IsNullOrEmpty(_selectedVoiceId) && voices.Count > 0) _selectedVoiceId = voices[0].Id;

            foreach (var v in voices)
            {
                var capturedVoice = v;
                string id = v.Id;
                string label = FormatCustomizationLabel(v);
                bool sel = _selectedVoiceId == id;

                var row = FastMenuWidgets.CreateRect($"VoiceRow_{id}", _voicesContent, Vector2.zero, Vector2.one, Color.clear);
                var le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 28f;
                le.minHeight = 28f;

                var btn = FastMenuWidgets.CreateButton(row.transform, _font, label, 12f,
                    sel ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    sel ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        _selectedVoiceId = id;
                        RefreshLists();
                        PlayVoicePreviewAsync(capturedVoice);
                    });
                var brt = btn.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(0f, 0f);
                brt.anchorMax = new Vector2(0.84f, 1f);
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;

                var playBtn = FastMenuWidgets.CreateButton(row.transform, _font, "▶", 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => PlayVoicePreviewAsync(capturedVoice));
                var prt = playBtn.GetComponent<RectTransform>();
                prt.anchorMin = new Vector2(0.86f, 0f);
                prt.anchorMax = new Vector2(1f, 1f);
                prt.offsetMin = Vector2.zero;
                prt.offsetMax = Vector2.zero;
            }
        }

        private static readonly Dictionary<string, string> ExactCustomizationRuByIdOrName = new(StringComparer.OrdinalIgnoreCase)
        {
            // Heads
            ["5cc084dd14c02e000b0550a3"] = "Васильев",
            ["DefaultBearHead"] = "Васильев",
            ["5fdb50bb2b730a787b3f78cf"] = "Куликов",
            ["bear_head_1"] = "Куликов",
            ["5fdb7571e4ed5b5ea251e529"] = "Волков",
            ["bear_head_3"] = "Волков",
            ["60a6aaad42fd2735e4589978"] = "Гаврилов",
            ["bear_head_4"] = "Гаврилов",
            ["619f94f5b90286142b59d45f"] = "Колесников",
            ["bear_head_5"] = "Колесников",
            ["62a9e7d15ea3b87d6f642a28"] = "Данилов",
            ["bear_head_6"] = "Данилов",
            ["6574aa9a1b144de18c0fba45"] = "Николаев",
            ["bear_head_eug"] = "Николаев",
            ["675ac3957908e416a20861e6"] = "Сариев",
            ["bear_head_amadu"] = "Сариев",
            ["5cde96047d6c8b20b577f016"] = "Тэйлор",
            ["DefaultUsecHead"] = "Тэйлор",
            ["5fdb5950f5264a66150d1c6e"] = "Форман",
            ["usec_head_3"] = "Форман",
            ["5fdb4139e4ed5b5ea251e4ed"] = "Хадсон",
            ["usec_head_4"] = "Хадсон",
            ["60a6aa8fd559ae040d0d951f"] = "Муллен",
            ["usec_head_5"] = "Муллен",
            ["619f9e338858a474c8685cc9"] = "Грант",
            ["usec_head_6"] = "Грант",
            ["62aca6a1310e67685a2fc2e7"] = "Хейвуд",
            ["usec_head_7"] = "Хейвуд",
            ["6574aabee0423b9ebe0c79cf"] = "Блэкберн",
            ["usec_head_eric"] = "Блэкберн",
            ["6764194e4dec6d46f106f9f6"] = "Такэда",
            ["usec_head_Hugh"] = "Такэда",
            // Voices
            ["5fc1221a95572123ae7384a2"] = "Александр",
            ["Bear_1"] = "Александр",
            ["5fc50bddb4965a7a2f48c5af"] = "Михаил",
            ["Bear_2"] = "Михаил",
            ["5fc614da00efd824885865c2"] = "Сергей",
            ["Bear_3"] = "Сергей",
            ["6846990ed5d969efe3078408"] = "Виталий",
            ["Bear_4"] = "Виталий",
            ["6284d67f8e4092597733b7a4"] = "Александр (англ)",
            ["Bear_1_Eng"] = "Александр (англ)",
            ["6284d6948e4092597733b7a5"] = "Сергей (англ)",
            ["Bear_2_Eng"] = "Сергей (англ)",
            ["5fc1223595572123ae7384a3"] = "Майкл",
            ["Usec_1"] = "Майкл",
            ["5fc614f40b735e7b024c76e9"] = "Крис",
            ["Usec_2"] = "Крис",
            ["5fc615110b735e7b024c76ea"] = "Джош",
            ["Usec_3"] = "Джош",
            ["6284d6a28e4092597733b7a6"] = "Брент",
            ["Usec_4"] = "Брент",
            ["6284d6ab8e4092597733b7a7"] = "Патрик",
            ["Usec_5"] = "Патрик",
            ["668677330ae95580780867c6"] = "Чарли",
            ["Usec_6"] = "Чарли",
            ["684696e8199c6a77dc0f9bc8"] = "Роб",
            ["Usec_7"] = "Роб"
        };

        private static string FormatCustomizationLabel(BaseCustomizationItem item)
        {
            if (ExactCustomizationRuByIdOrName.TryGetValue(item.Id, out var exactById))
                return exactById;
            if (!string.IsNullOrEmpty(item.Name) && ExactCustomizationRuByIdOrName.TryGetValue(item.Name.Trim(), out var exactByName))
                return exactByName;

            string[] keys =
            {
                item.NameLocalizationKey ?? "",
                $"{item.Id} Name",
                $"{item.Id} ShortName",
                item.Id.ToString(),
                item.Name ?? ""
            };
            foreach (var k in keys)
            {
                if (string.IsNullOrEmpty(k)) continue;
                string loc = k.Localized();
                if (!string.IsNullOrEmpty(loc) &&
                    !string.Equals(loc, k, StringComparison.OrdinalIgnoreCase) &&
                    !loc.EndsWith(" Name", StringComparison.OrdinalIgnoreCase))
                {
                    return loc;
                }
            }
            string raw = (item.Name ?? "").Trim();
            return !string.IsNullOrEmpty(raw) ? raw.Replace('_', ' ') : item.Id;
        }

        private async void SubmitProfileAsync()
        {
            if (_isSubmitting) return;
            string nick = _nickInput?.text?.Trim() ?? "";
            if (nick.Length < 3)
            {
                _statusText.text = "Имя должно содержать минимум 3 символа";
                return;
            }
            if (string.IsNullOrEmpty(_selectedHeadId) || string.IsNullOrEmpty(_selectedVoiceId))
            {
                _statusText.text = "Выберите внешность и голос";
                return;
            }

            _isSubmitting = true;
            _statusText.text = "Создание профиля...";
            try
            {
                var res = await _session.CreateProfile(_selectedSide, nick, _selectedHeadId, _selectedVoiceId);
                if (res.Failed)
                {
                    _statusText.text = $"Ошибка: {res.Error}";
                    _isSubmitting = false;
                    return;
                }

                await _session.GetProfiles();
                var pmc = _session.GetProfileBySide(ESideType.Pmc)
                    ?? _session.AllProfiles?.FirstOrDefault(p => p?.Info != null && p.Info.Side != EPlayerSide.Savage);
                if (pmc != null)
                    await _session.SetMainProfile(pmc);

                _tcs.TrySetResult(true);
                Destroy(gameObject);
            }
            catch (Exception ex)
            {
                _statusText.text = $"Ошибка: {ex.Message}";
                _isSubmitting = false;
            }
        }

        private void OnDestroy()
        {
            try { _previewCts?.Cancel(); _previewCts?.Dispose(); } catch { }
            try { _modelLoader?.Clear(); } catch { }
            try { _vanillaVoiceLoader?.UnloadVoices(); } catch { }
            _vanillaVoiceLoader = null;
            foreach (var b in _loadedVoiceBundles)
            {
                try { if (b != null) b.Unload(false); } catch { }
            }
            _loadedVoiceBundles.Clear();
            if (_previewStage != null) Destroy(_previewStage);
            if (_previewRt != null) { _previewRt.Release(); Destroy(_previewRt); }
        }

        private async void PlayVoicePreviewAsync(BaseCustomizationItem voiceItem)
        {
            if (voiceItem == null) return;
            int seq = ++_voicePlaySeq;
            try
            {
                string rawName = (voiceItem.Name ?? "").Trim();
                if (voiceItem is CustomizationPlayerVoice cpv && !string.IsNullOrEmpty(cpv.Prefab))
                    rawName = cpv.Prefab.Trim();
                if (string.IsNullOrEmpty(rawName)) return;

                var preferredTriggers = new[]
                {
                    EPhraseTrigger.Ready,
                    EPhraseTrigger.Greetings,
                    EPhraseTrigger.Going,
                    EPhraseTrigger.Roger,
                    EPhraseTrigger.MumblePhrase
                };

                TagBank? bank = null;
                try
                {
                    if (_vanillaVoiceLoader == null)
                    {
                        _vanillaVoiceLoader = new PlayerVoiceLoader();
                        if (Comfort.Common.Singleton<Diz.Resources.IEasyAssets>.Instantiated)
                        {
                            HarmonyLib.AccessTools.Field(typeof(PlayerVoiceLoader), "_easyAssets")
                                ?.SetValue(_vanillaVoiceLoader, Comfort.Common.Singleton<Diz.Resources.IEasyAssets>.Instance);
                        }
                    }
                    string[] voiceKeys = string.Equals(rawName, voiceItem.Name, StringComparison.OrdinalIgnoreCase)
                        ? new[] { rawName }
                        : new[] { rawName, (voiceItem.Name ?? "").Trim() };

                    foreach (var vk in voiceKeys)
                    {
                        if (string.IsNullOrEmpty(vk)) continue;
                        foreach (var trig in preferredTriggers)
                        {
                            bank = await _vanillaVoiceLoader.TakeVoice(vk, trig);
                            if (seq != _voicePlaySeq || this == null) return;
                            if (bank?.Clips != null && bank.Clips.Any(c => c?.Clip != null))
                                break;
                            bank = null;
                        }
                        if (bank != null) break;
                    }
                }
                catch (Exception ex)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] PlayerVoiceLoader.TakeVoice({rawName}): {ex.Message}");
                }

                List<AudioClip>? clips = bank?.Clips?
                    .Where(c => c?.Clip != null)
                    .Select(c => c.Clip!)
                    .ToList();

                // Fallback to direct bundle lookup if PlayerVoiceLoader returned empty
                if (clips == null || clips.Count == 0)
                {
                    string shortName = Path.GetFileNameWithoutExtension(rawName.Replace('\\', '/'));
                    string lower = shortName.ToLowerInvariant();
                    if (lower == "bear_4") lower = "bear_vitaly";
                    else if (lower == "usec_7") lower = "usec_rob";

                    string phrasesDir = Path.Combine(Application.streamingAssetsPath, "Windows", "assets", "content", "audio", "phrases");
                    string[] candidates =
                    {
                        $"{lower}_voice.bundle",
                        $"{lower}.bundle",
                        $"{(voiceItem.Name ?? "").Trim().ToLowerInvariant()}_voice.bundle",
                        $"{(voiceItem.Name ?? "").Trim().ToLowerInvariant()}.bundle"
                    };
                    string? fullPath = candidates.Select(c => Path.Combine(phrasesDir, c)).FirstOrDefault(File.Exists);
                    if (!string.IsNullOrEmpty(fullPath))
                    {
                        string bundleKey = Path.GetFileNameWithoutExtension(fullPath);
                        AssetBundle? bundle = AssetBundle.GetAllLoadedAssetBundles()
                            .FirstOrDefault(b => b != null && string.Equals(b.name, bundleKey, StringComparison.OrdinalIgnoreCase));
                        if (bundle == null)
                        {
                            var req = AssetBundle.LoadFromFileAsync(fullPath);
                            while (!req.isDone) await Task.Yield();
                            if (seq != _voicePlaySeq || this == null) return;
                            bundle = req.assetBundle;
                            if (bundle != null) _loadedVoiceBundles.Add(bundle);
                        }
                        if (bundle != null)
                        {
                            var voiceObj = bundle.LoadAllAssets<Voice>().FirstOrDefault(v => v != null);
                            if (voiceObj?.Banks != null)
                            {
                                foreach (var trig in preferredTriggers)
                                {
                                    var found = voiceObj.Banks
                                        .Where(b => b != null && b.Trigger == trig && b.Clips != null)
                                        .SelectMany(b => b.Clips)
                                        .Where(c => c?.Clip != null)
                                        .Select(c => c.Clip!)
                                        .ToList();
                                    if (found.Count > 0) { clips = found; break; }
                                }
                            }
                            if (clips == null || clips.Count == 0)
                                clips = bundle.LoadAllAssets<AudioClip>().Where(c => c != null).ToList();
                        }
                    }
                }

                if (clips == null || clips.Count == 0)
                {
                    _statusText.text = $"Аудиоклипы не найдены: {rawName}";
                    return;
                }
                var clip = clips[UnityEngine.Random.Range(0, clips.Count)];
                if (clip == null || seq != _voicePlaySeq) return;

                AudioListener.pause = false;
                if (AudioListener.volume <= 0.05f) AudioListener.volume = 0.8f;
                if (_voiceAudio == null)
                {
                    _voiceAudio = gameObject.AddComponent<AudioSource>();
                    _voiceAudio.spatialBlend = 0f;
                    _voiceAudio.volume = 0.9f;
                    _voiceAudio.ignoreListenerPause = true;
                }
                _voiceAudio.Stop();
                _voiceAudio.clip = clip;
                _voiceAudio.Play();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] PlayVoicePreviewAsync error: {ex.Message}");
            }
        }

        private async void UpdateCharacterPreviewAsync()
        {
            if (string.IsNullOrEmpty(_selectedHeadId)) return;
            try
            {
                EnsurePreviewStage();
                if (_modelPivot == null) return;

                _previewCts?.Cancel();
                _previewCts?.Dispose();
                _previewCts = new CancellationTokenSource();
                var ct = _previewCts.Token;

                try { _modelLoader?.Clear(); } catch { }
            try { _vanillaVoiceLoader?.UnloadVoices(); } catch { }
            _vanillaVoiceLoader = null;
                for (int i = _modelPivot.childCount - 1; i >= 0; i--)
                    Destroy(_modelPivot.GetChild(i).gameObject);

                string defBodyId = _selectedSide == EPlayerSide.Bear ? "5cc0858d14c02e000c6bea66" : "5cde95d97d6c8b647a3769b0";
                string defFeetId = _selectedSide == EPlayerSide.Bear ? "5cc085bb14c02e000e67a5c5" : "5cde95ef7d6c8b04713c4f2d";
                var sideClothing = _allClothing.Where(c => c.Side != null && c.Side.Contains(_selectedSide)).ToList();
                var bodyItem = sideClothing.FirstOrDefault(c => c.Id == defBodyId)
                               ?? sideClothing.FirstOrDefault(c => c.Name != null && c.Name.IndexOf("Default", StringComparison.OrdinalIgnoreCase) >= 0 && (c.Name.IndexOf("Body", StringComparison.OrdinalIgnoreCase) >= 0 || c.Name.IndexOf("Top", StringComparison.OrdinalIgnoreCase) >= 0))
                               ?? sideClothing.FirstOrDefault(c => c.Name != null && (c.Name.IndexOf("Top", StringComparison.OrdinalIgnoreCase) >= 0 || c.Name.IndexOf("Upper", StringComparison.OrdinalIgnoreCase) >= 0))
                               ?? sideClothing.FirstOrDefault();
                var feetItem = sideClothing.FirstOrDefault(c => c.Id == defFeetId)
                               ?? sideClothing.FirstOrDefault(c => c.Name != null && c.Name.IndexOf("Default", StringComparison.OrdinalIgnoreCase) >= 0 && (c.Name.IndexOf("Feet", StringComparison.OrdinalIgnoreCase) >= 0 || c.Name.IndexOf("Pants", StringComparison.OrdinalIgnoreCase) >= 0))
                               ?? sideClothing.FirstOrDefault(c => c.Name != null && (c.Name.IndexOf("Pants", StringComparison.OrdinalIgnoreCase) >= 0 || c.Name.IndexOf("Lower", StringComparison.OrdinalIgnoreCase) >= 0))
                               ?? sideClothing.Skip(1).FirstOrDefault();

                var customDict = new Dictionary<EBodyModelPart, MongoID>
                {
                    [EBodyModelPart.Head] = new MongoID(_selectedHeadId),
                    [EBodyModelPart.Body] = bodyItem != null ? bodyItem.Id : new MongoID(defBodyId),
                    [EBodyModelPart.Feet] = feetItem != null ? feetItem.Id : new MongoID(defFeetId)
                };

                var bodyCust = new BodyCustomization(customDict);
                var info = new JsonType.PlayerInfo
                {
                    Side = _selectedSide,
                    Nickname = _nickInput?.text ?? "PMC",
                    Level = 1
                };
                EFT.InventoryLogic.InventoryEquipment? equip = null;
                if (Comfort.Common.Singleton<EFT.ItemFactory>.Instantiated)
                {
                    equip = Comfort.Common.Singleton<EFT.ItemFactory>.Instance.CreateItem(
                        MongoID.Generate(), "55d7217a4bdc2d86028b456d", null) as EFT.InventoryLogic.InventoryEquipment;
                }
                if (equip == null)
                {
                    var tpl = new EFT.InventoryLogic.InventoryEquipmentTemplate
                    {
                        Slots = Array.Empty<EFT.InventoryLogic.Slot>(),
                        Grids = Array.Empty<EFT.InventoryLogic.Grid>()
                    };
                    equip = new EFT.InventoryLogic.InventoryEquipment(MongoID.Generate().ToString(), tpl);
                }
                var pvr = new PlayerVisualRepresentation(info, bodyCust, equip);

                _modelLoader = new EFT.UI.PlayerModelLoader();
                await _modelLoader.Load(pvr, null, 0f, new PassThroughCustomizationFilter(), null, ct, _modelPivot.position, _modelPivot, 0, false, null, false);
                if (ct.IsCancellationRequested || _modelPivot == null) return;

                if (_modelLoader.ModelPlayerPoser != null)
                {
                    _modelLoader.ModelPlayerPoser.transform.SetParent(_modelPivot, false);
                    _modelLoader.ModelPlayerPoser.transform.localPosition = Vector3.zero;
                    _modelLoader.ModelPlayerPoser.transform.localRotation = Quaternion.identity;
                }

                var renderers = _modelPivot.GetComponentsInChildren<Renderer>(true);
                foreach (var r in renderers)
                {
                    r.gameObject.layer = 0;
                    r.enabled = true;
                }
                FastMenuPlugin.Log.LogInfo($"[FastMenu] Profile preview loaded: head={_selectedHeadId}, poser={_modelLoader.ModelPlayerPoser != null}, renderers={renderers.Length}");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] UpdateCharacterPreviewAsync error: {ex}");
            }
        }

        private void EnsurePreviewStage()
        {
            if (_previewStage != null) return;

            _previewStage = new GameObject("FastMenu_ProfilePreviewStage");
            _previewStage.transform.position = new Vector3(0f, -500f, 0f);
            DontDestroyOnLoad(_previewStage);

            _previewRt = new RenderTexture(900, 1080, 24, RenderTextureFormat.ARGB32);
            _previewRt.Create();

            var camGo = new GameObject("StageCam", typeof(Camera));
            camGo.transform.SetParent(_previewStage.transform, false);
            _stageCam = camGo.transform;
            _stageCam.localPosition = new Vector3(0f, 1.75f, 2.71f);
            _stageCam.LookAt(_previewStage.transform.position + new Vector3(0f, 0.93f, 0f));
            var cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 30f;
            cam.targetTexture = _previewRt;
            cam.aspect = 900f / 1080f;
            FastMenuColorGradeHelper.AttachToCamera(cam);

            void AddStudioLight(string lName, Vector3 localPos, float intensity, Color color)
            {
                var lGo = new GameObject(lName, typeof(Light));
                lGo.transform.SetParent(camGo.transform, false);
                lGo.transform.localPosition = localPos;
                var l = lGo.GetComponent<Light>();
                l.type = LightType.Point;
                l.range = 18f;
                l.intensity = intensity;
                l.color = color;
                l.shadows = LightShadows.None;
                l.cullingMask = -1;
            }
            AddStudioLight("KeyLight", new Vector3(1.5f, 1.2f, 0.5f), 2.2f, Color.white);
            AddStudioLight("FillLight", new Vector3(-1.8f, -0.4f, 0.5f), 1.2f, new Color(0.95f, 0.97f, 1f));
            AddStudioLight("RimLight", new Vector3(0f, 1.5f, 3.5f), 1.0f, new Color(1f, 0.98f, 0.94f));

            var pivotGo = new GameObject("ModelPivot");
            pivotGo.transform.SetParent(_previewStage.transform, false);
            pivotGo.transform.localPosition = Vector3.zero;
            pivotGo.transform.localRotation = Quaternion.Euler(0f, -14f, 0f);
            _modelPivot = pivotGo.transform;

            if (_previewRawImg != null) _previewRawImg.texture = _previewRt;
        }

        private class PassThroughCustomizationFilter : EFT.ICustomizationFilter
        {
            public BodyCustomization FilterCustomization(BodyCustomization customization) => customization;
        }

        private class CharPreviewRotator : MonoBehaviour, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IScrollHandler
        {
            public Func<(Transform? Stage, Transform? Cam, Transform? Pivot)>? GetContext;
            private float _camDist = 2.71f;
            private float _camPitch = 1.75f;

            public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (GetContext == null) return;
                var (stage, cam, pivot) = GetContext();
                if (pivot != null)
                    pivot.Rotate(Vector3.up, -eventData.delta.x * 0.45f, Space.World);
                if (cam != null && stage != null)
                {
                    _camPitch = Mathf.Clamp(_camPitch - eventData.delta.y * 0.003f, 0.25f, 1.75f);
                    UpdateCam(stage, cam);
                }
            }

            public void OnScroll(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (GetContext == null) return;
                var (stage, cam, _) = GetContext();
                _camDist = Mathf.Clamp(_camDist - eventData.scrollDelta.y * 0.18f, 0.95f, 4.6f);
                if (cam != null && stage != null) UpdateCam(stage, cam);
            }

            private void UpdateCam(Transform stage, Transform cam)
            {
                float zoomT = Mathf.InverseLerp(2.71f, 0.95f, _camDist);
                float targetY = Mathf.Lerp(0.93f, 1.58f, zoomT);
                float camY = Mathf.Lerp(_camPitch, 1.62f, zoomT);
                cam.localPosition = new Vector3(0f, camY, _camDist);
                cam.LookAt(stage.position + new Vector3(0f, targetY, 0f));
            }
        }
    }
}
