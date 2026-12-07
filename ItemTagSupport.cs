using System;
using System.Collections.Generic;
using System.IO;
using EFT.InventoryLogic;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal static class ItemTagSupport
    {
        [Serializable]
        private struct SavedTag
        {
            public string Name;
            public int Color;
            public string? HexColor;
            public string? ShadowHexColor;
        }

        private static readonly string SavePath = Path.Combine(BepInEx.Paths.ConfigPath, "M&IT_ItemTags.json");
        private static Dictionary<string, SavedTag>? _customTags;

        // Fallback palette for native TagComponent integer index mapping
        public static readonly Color[] TagPalette =
        {
            Hex("#7AB8FF"), Hex("#F28C00"), Hex("#F2E200"), Hex("#26E600"), Hex("#00E6B8"), Hex("#0099FF"), Hex("#1A1AFF"), Hex("#8C00E6"), Hex("#E60099"),
            Hex("#5C1A1A"), Hex("#4A2C0A"), Hex("#6B5320"), Hex("#234F1E"), Hex("#1D4A44"), Hex("#163B5C"), Hex("#14144F"), Hex("#33144A"), Hex("#4D0F2E"),
            Hex("#141414"), Hex("#333333"), Hex("#525252"), Hex("#707070"), Hex("#8F8F8F"), Hex("#ADADAD"), Hex("#CCCCCC"), Hex("#E0E0E0"), Hex("#FFFFFF")
        };

        private static Color Hex(string h) => ColorUtility.TryParseHtmlString(h, out var c) ? c : Color.white;

        private static Dictionary<string, SavedTag> EnsureLoaded()
        {
            if (_customTags != null) return _customTags;
            _customTags = new Dictionary<string, SavedTag>(StringComparer.Ordinal);
            try
            {
                if (File.Exists(SavePath))
                {
                    var loaded = JsonConvert.DeserializeObject<Dictionary<string, SavedTag>>(File.ReadAllText(SavePath));
                    if (loaded != null)
                    {
                        foreach (var kv in loaded)
                            _customTags[kv.Key] = kv.Value;
                    }
                }
            }
            catch { }
            return _customTags;
        }

        private static void SaveCustomTags()
        {
            try
            {
                var dict = EnsureLoaded();
                var dir = Path.GetDirectoryName(SavePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir!);
                File.WriteAllText(SavePath, JsonConvert.SerializeObject(dict, Formatting.Indented));
            }
            catch { }
        }

        private static int FindNearestPaletteIndex(Color c)
        {
            int bestIdx = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < TagPalette.Length; i++)
            {
                float dr = c.r - TagPalette[i].r;
                float dg = c.g - TagPalette[i].g;
                float db = c.b - TagPalette[i].b;
                float d = dr * dr + dg * dg + db * db;
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        public static bool CanTagItem(Item? item)
        {
            if (item == null) return false;
            if (item.GetItemComponent<TagComponent>() != null) return true;
            if (item is Magazine) return true;
            string tn = item.GetType().Name;
            return tn.IndexOf("Vest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   tn.IndexOf("Backpack", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool TryGetItemTag(Item? item, out string name, out Color textColor, out Color shadowColor)
        {
            name = "";
            textColor = TagPalette[0];
            shadowColor = Color.black;
            if (item == null) return false;

            var dict = EnsureLoaded();
            var tc = item.GetItemComponent<TagComponent>();
            if (tc != null)
            {
                if (string.IsNullOrEmpty(tc.Name)) return false;
                name = tc.Name;
                int colorIdx = Mathf.Clamp(tc.Color, 0, TagPalette.Length - 1);
                if (dict.TryGetValue(item.Id, out var customEntry))
                {
                    if (!string.IsNullOrEmpty(customEntry.HexColor) &&
                        ColorUtility.TryParseHtmlString(customEntry.HexColor, out var customCol))
                        textColor = customCol;
                    else
                        textColor = TagPalette[colorIdx];

                    if (!string.IsNullOrEmpty(customEntry.ShadowHexColor) &&
                        ColorUtility.TryParseHtmlString(customEntry.ShadowHexColor, out var customSh))
                        shadowColor = customSh;
                    else
                        shadowColor = GetAdaptiveShadowColor(textColor);
                }
                else
                {
                    textColor = TagPalette[colorIdx];
                    shadowColor = GetAdaptiveShadowColor(textColor);
                }
                return true;
            }

            if (dict.TryGetValue(item.Id, out var saved) && !string.IsNullOrEmpty(saved.Name))
            {
                name = saved.Name;
                int colorIdx = Mathf.Clamp(saved.Color, 0, TagPalette.Length - 1);
                if (!string.IsNullOrEmpty(saved.HexColor) && ColorUtility.TryParseHtmlString(saved.HexColor, out var c))
                    textColor = c;
                else
                    textColor = TagPalette[colorIdx];

                if (!string.IsNullOrEmpty(saved.ShadowHexColor) && ColorUtility.TryParseHtmlString(saved.ShadowHexColor, out var sc))
                    shadowColor = sc;
                else
                    shadowColor = GetAdaptiveShadowColor(textColor);
                return true;
            }
            return false;
        }

        public static string GetItemTagKey(Item? item)
        {
            return TryGetItemTag(item, out var n, out var c, out var sc)
                ? $"{ColorUtility.ToHtmlStringRGB(c)}:{ColorUtility.ToHtmlStringRGB(sc)}:{n}"
                : "";
        }

        public static async void SetItemTagAsync(InventoryController? invCtrl, Item item, string name, Color chosenTextColor, Color chosenShadowColor)
        {
            if (item == null) return;
            string cleanName = (name ?? "").Trim();
            if (cleanName.Length > 16) cleanName = cleanName.Substring(0, 16);
            int nearestIdx = FindNearestPaletteIndex(chosenTextColor);
            string hexStr = "#" + ColorUtility.ToHtmlStringRGB(chosenTextColor);
            string shHexStr = "#" + ColorUtility.ToHtmlStringRGB(chosenShadowColor);

            var dict = EnsureLoaded();
            if (string.IsNullOrEmpty(cleanName))
                dict.Remove(item.Id);
            else
                dict[item.Id] = new SavedTag { Name = cleanName, Color = nearestIdx, HexColor = hexStr, ShadowHexColor = shHexStr };
            SaveCustomTags();

            var tc = item.GetItemComponent<TagComponent>();
            if (tc != null && invCtrl != null)
            {
                var res = tc.Set(cleanName, nearestIdx, true);
                if (res.Succeeded)
                {
                    try { await invCtrl.TryRunNetworkTransaction(res, null); } catch { }
                }
            }

            CustomDragState.OnRefreshRequested?.Invoke();
        }

        public static Color GetAdaptiveShadowColor(Color textColor)
        {
            float lum = 0.299f * textColor.r + 0.587f * textColor.g + 0.114f * textColor.b;
            return lum > 0.5f ? new Color(0f, 0f, 0f, 1f) : new Color(1f, 1f, 1f, 1f);
        }

        private sealed class PointerDrag2DHandler : MonoBehaviour, IPointerDownHandler, IDragHandler
        {
            public Action<Vector2>? OnNormalizedPos;

            public void OnPointerDown(PointerEventData eventData) => Emit(eventData);
            public void OnDrag(PointerEventData eventData) => Emit(eventData);

            private void Emit(PointerEventData eventData)
            {
                if (transform is not RectTransform rt) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out var lp))
                    return;
                var r = rt.rect;
                if (r.width <= 0.01f || r.height <= 0.01f) return;
                float nx = Mathf.Clamp01((lp.x - r.xMin) / r.width);
                float ny = Mathf.Clamp01((lp.y - r.yMin) / r.height);
                OnNormalizedPos?.Invoke(new Vector2(nx, ny));
            }
        }

        private sealed class HsvPickerWidget
        {
            public float H, S, V;
            public Texture2D SvTex = null!;
            public Texture2D HueTex = null!;
            public RectTransform SvDotRt = null!;
            public RectTransform HueKnobRt = null!;
            public Action? OnChanged;

            public Color CurrentColor => Color.HSVToRGB(H, S, V);

            public void RebuildSV()
            {
                for (int y = 0; y < 64; y++)
                {
                    float v = y / 63f;
                    for (int x = 0; x < 64; x++)
                        SvTex.SetPixel(x, y, Color.HSVToRGB(H, x / 63f, v));
                }
                SvTex.Apply();
            }

            public void UpdateMarkers()
            {
                SvDotRt.anchorMin = new Vector2(S, V);
                SvDotRt.anchorMax = new Vector2(S, V);
                SvDotRt.anchoredPosition = Vector2.zero;

                HueKnobRt.anchorMin = new Vector2(0f, H);
                HueKnobRt.anchorMax = new Vector2(1f, H);
                HueKnobRt.anchoredPosition = Vector2.zero;
            }
        }

        private static HsvPickerWidget CreateHsvPicker(Transform parent, string prefix, string title, TMP_FontAsset? font,
            Vector2 minA, Vector2 maxA, Color initColor, Action onChanged)
        {
            Color.RGBToHSV(initColor, out float h, out float s, out float v);
            if (s < 0.01f && v < 0.01f && initColor.r < 0.05f && initColor.g < 0.05f && initColor.b < 0.05f)
            {
                h = 0f; s = 0f; v = 0f;
            }
            else if (s < 0.01f && v < 0.01f)
            {
                v = 1f;
            }

            var host = FastMenuWidgets.CreateRect($"{prefix}_Host", parent, minA, maxA, Color.clear);
            host.GetComponent<Image>().raycastTarget = false;

            var lbl = FastMenuWidgets.CreateText(host.transform, font, title, 12f,
                new Vector2(0f, 0.86f), new Vector2(1f, 1f), TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            lbl.raycastTarget = false;

            var svGo = new GameObject($"{prefix}_SV", typeof(RectTransform), typeof(RawImage), typeof(Outline));
            svGo.transform.SetParent(host.transform, false);
            var svRt = svGo.GetComponent<RectTransform>();
            svRt.anchorMin = new Vector2(0f, 0f);
            svRt.anchorMax = new Vector2(0.83f, 0.84f);
            svRt.offsetMin = Vector2.zero;
            svRt.offsetMax = Vector2.zero;
            svGo.GetComponent<Outline>().effectColor = FastMenuWidgets.BorderOlive;
            var svTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            svGo.GetComponent<RawImage>().texture = svTex;

            // Visible dot marker (black outer ring + white inner fill)
            var dotOuter = FastMenuWidgets.CreateRect($"{prefix}_Dot", svGo.transform, new Vector2(s, v), new Vector2(s, v), Color.black);
            var dotRt = dotOuter.GetComponent<RectTransform>();
            dotRt.sizeDelta = new Vector2(10f, 10f);
            dotOuter.GetComponent<Image>().raycastTarget = false;
            var dotInner = FastMenuWidgets.CreateRect("Inner", dotOuter.transform, new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.8f), Color.white);
            dotInner.GetComponent<Image>().raycastTarget = false;

            var hueGo = new GameObject($"{prefix}_Hue", typeof(RectTransform), typeof(RawImage), typeof(Outline));
            hueGo.transform.SetParent(host.transform, false);
            var hueRt = hueGo.GetComponent<RectTransform>();
            hueRt.anchorMin = new Vector2(0.87f, 0f);
            hueRt.anchorMax = new Vector2(1f, 0.84f);
            hueRt.offsetMin = Vector2.zero;
            hueRt.offsetMax = Vector2.zero;
            hueGo.GetComponent<Outline>().effectColor = FastMenuWidgets.BorderOlive;
            var hueTex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
                hueTex.SetPixel(0, y, Color.HSVToRGB(y / 63f, 1f, 1f));
            hueTex.Apply();
            hueGo.GetComponent<RawImage>().texture = hueTex;

            var hueKnob = FastMenuWidgets.CreateRect($"{prefix}_HueKnob", hueGo.transform, new Vector2(0f, h), new Vector2(1f, h), Color.white);
            var hueKnobRt = hueKnob.GetComponent<RectTransform>();
            hueKnobRt.sizeDelta = new Vector2(4f, 3f);
            hueKnob.GetComponent<Image>().raycastTarget = false;

            var w = new HsvPickerWidget
            {
                H = h, S = s, V = v,
                SvTex = svTex, HueTex = hueTex,
                SvDotRt = dotRt, HueKnobRt = hueKnobRt,
                OnChanged = onChanged
            };
            w.RebuildSV();
            w.UpdateMarkers();

            svGo.AddComponent<PointerDrag2DHandler>().OnNormalizedPos = norm =>
            {
                w.S = norm.x;
                w.V = norm.y;
                w.UpdateMarkers();
                w.OnChanged?.Invoke();
            };
            hueGo.AddComponent<PointerDrag2DHandler>().OnNormalizedPos = norm =>
            {
                w.H = norm.y;
                w.RebuildSV();
                w.UpdateMarkers();
                w.OnChanged?.Invoke();
            };
            return w;
        }

        public static void OpenSingleColorPickerWindow(Transform canvasRoot, TMP_FontAsset? font, string title, Color initialColor, Color defaultColor, Action<Color> onColorChanged)
        {
            if (canvasRoot == null) return;
            var old = canvasRoot.Find("SingleColorPickerWindow");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);

            var win = FastMenuWidgets.CreatePanel("SingleColorPickerWindow", canvasRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.06f, 0.99f), FastMenuWidgets.BorderOlive);
            var wrt = win.GetComponent<RectTransform>();
            wrt.sizeDelta = new Vector2(260f, 235f);
            wrt.anchoredPosition = Vector2.zero;
            win.AddComponent<BringWindowToFrontOnDown>().TargetWindow = wrt;

            var header = FastMenuWidgets.CreatePanel("Header", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.09f, 0.095f, 0.105f, 1f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -26f);
            hrt.offsetMax = Vector2.zero;
            header.AddComponent<CustomWindowDragHeader>().TargetWindow = wrt;

            var hdrTxt = FastMenuWidgets.CreateText(header.transform, font, title, 12f,
                new Vector2(0.04f, 0.05f), new Vector2(0.84f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            hdrTxt.raycastTarget = false;

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, font, "X", 12f,
                FastMenuWidgets.BtnDanger, Color.white, () => UnityEngine.Object.Destroy(win));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.86f, 0.12f);
            crt.anchorMax = new Vector2(0.98f, 0.88f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            HsvPickerWidget? picker = null;
            picker = CreateHsvPicker(win.transform, "BuildColor", title, font,
                new Vector2(0.06f, 0.22f), new Vector2(0.94f, 0.84f),
                initialColor, () =>
                {
                    if (picker != null) onColorChanged?.Invoke(picker.CurrentColor);
                });

            var resetBtn = FastMenuWidgets.CreateButton(win.transform, font, Loc.Eft("RESET"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    onColorChanged?.Invoke(defaultColor);
                    UnityEngine.Object.Destroy(win);
                });
            var rrt = resetBtn.GetComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0.06f, 0.05f);
            rrt.anchorMax = new Vector2(0.47f, 0.17f);
            rrt.offsetMin = Vector2.zero;
            rrt.offsetMax = Vector2.zero;

            var okBtn = FastMenuWidgets.CreateButton(win.transform, font, Loc.T("ОК", "OK"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    if (picker != null) onColorChanged?.Invoke(picker.CurrentColor);
                    UnityEngine.Object.Destroy(win);
                });
            var ort = okBtn.GetComponent<RectTransform>();
            ort.anchorMin = new Vector2(0.53f, 0.05f);
            ort.anchorMax = new Vector2(0.94f, 0.17f);
            ort.offsetMin = Vector2.zero;
            ort.offsetMax = Vector2.zero;
        }

        public static void OpenTagEditorWindow(Transform canvasRoot, TMP_FontAsset? font, InventoryController? invCtrl, Item item)
        {
            if (canvasRoot == null || item == null) return;
            var old = canvasRoot.Find("ContainerTagEditorWindow");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);

            var win = FastMenuWidgets.CreatePanel("ContainerTagEditorWindow", canvasRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.06f, 0.99f), FastMenuWidgets.BorderOlive);
            var wrt = win.GetComponent<RectTransform>();
            wrt.sizeDelta = new Vector2(470f, 305f);
            wrt.anchoredPosition = Vector2.zero;
            win.AddComponent<BringWindowToFrontOnDown>().TargetWindow = wrt;

            // Header
            var header = FastMenuWidgets.CreatePanel("Header", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.09f, 0.095f, 0.105f, 1f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -28f);
            hrt.offsetMax = Vector2.zero;
            header.AddComponent<CustomWindowDragHeader>().TargetWindow = wrt;

            var hdrTxt = FastMenuWidgets.CreateText(header.transform, font, Loc.T("ТЕГ КОНТЕЙНЕРА", "ADD/EDIT CONTAINER TAG"), 12f,
                new Vector2(0.03f, 0.05f), new Vector2(0.88f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
            hdrTxt.raycastTarget = false;

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, font, "X", 12f,
                FastMenuWidgets.BtnDanger, Color.white, () => UnityEngine.Object.Destroy(win));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.91f, 0.12f);
            crt.anchorMax = new Vector2(0.985f, 0.88f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            TryGetItemTag(item, out string initName, out Color initTextCol, out Color initShadowCol);

            // 1. Name input FIRST (with live text color + real shadow + Light/Dark BG toggle on right)
            var input = FastMenuWidgets.CreateInputField(win.transform, font, Loc.T("Введите название...", "Enter tag name..."), 14f,
                new Vector2(0.04f, 0.76f), new Vector2(0.81f, 0.885f));
            input.characterLimit = 16;
            input.text = initName;
            var inputBgImg = input.GetComponent<Image>();
            bool darkInputBg = true;

            TextMeshProUGUI? inputShadowTmp = null;
            if (input.textComponent != null)
            {
                var shGo = new GameObject("InputTextShadow", typeof(RectTransform), typeof(TextMeshProUGUI));
                shGo.transform.SetParent(input.textComponent.transform.parent, false);
                shGo.transform.SetSiblingIndex(input.textComponent.transform.GetSiblingIndex());
                var shRt = shGo.GetComponent<RectTransform>();
                var origRt = input.textComponent.rectTransform;
                shRt.anchorMin = origRt.anchorMin;
                shRt.anchorMax = origRt.anchorMax;
                shRt.offsetMin = origRt.offsetMin + new Vector2(1.4f, -1.4f);
                shRt.offsetMax = origRt.offsetMax + new Vector2(1.4f, -1.4f);
                inputShadowTmp = shGo.GetComponent<TextMeshProUGUI>();
                inputShadowTmp.font = input.textComponent.font;
                inputShadowTmp.fontSize = input.textComponent.fontSize;
                inputShadowTmp.alignment = input.textComponent.alignment;
                inputShadowTmp.enableWordWrapping = input.textComponent.enableWordWrapping;
                inputShadowTmp.raycastTarget = false;
            }

            var bgToggleBtn = FastMenuWidgets.CreateButton(win.transform, font, Loc.T("ФОН", "BG"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, null!);
            var bgToggleRt = bgToggleBtn.GetComponent<RectTransform>();
            bgToggleRt.anchorMin = new Vector2(0.83f, 0.76f);
            bgToggleRt.anchorMax = new Vector2(0.96f, 0.885f);
            bgToggleRt.offsetMin = Vector2.zero;
            bgToggleRt.offsetMax = Vector2.zero;
            bgToggleBtn.onClick.AddListener(() =>
            {
                darkInputBg = !darkInputBg;
                if (inputBgImg != null)
                    inputBgImg.color = darkInputBg ? new Color(0.06f, 0.065f, 0.075f, 1f) : new Color(0.86f, 0.86f, 0.86f, 1f);
            });

            // 2. Dual HSV Palettes: Left = Text Color, Right = Shadow Color (no right preview box/text)
            HsvPickerWidget? textPicker = null;
            HsvPickerWidget? shadowPicker = null;

            void SyncLiveInputColors()
            {
                Color tc = textPicker != null ? textPicker.CurrentColor : initTextCol;
                Color sc = shadowPicker != null ? shadowPicker.CurrentColor : initShadowCol;
                if (input.textComponent != null)
                    input.textComponent.color = tc;
                if (inputShadowTmp != null)
                {
                    inputShadowTmp.text = input.text;
                    inputShadowTmp.color = sc;
                }
            }

            textPicker = CreateHsvPicker(win.transform, "TextCol", Loc.T("Цвет текста", "Text Color"), font,
                new Vector2(0.04f, 0.21f), new Vector2(0.48f, 0.73f), initTextCol, SyncLiveInputColors);
            shadowPicker = CreateHsvPicker(win.transform, "ShadowCol", Loc.T("Цвет тени", "Shadow Color"), font,
                new Vector2(0.52f, 0.21f), new Vector2(0.96f, 0.73f), initShadowCol, SyncLiveInputColors);

            input.onValueChanged.AddListener(_ => SyncLiveInputColors());
            SyncLiveInputColors();

            // 3. SAVE button at bottom
            var saveBtn = FastMenuWidgets.CreateButton(win.transform, font, Loc.Eft("SAVE", "СОХРАНИТЬ", "SAVE"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    SetItemTagAsync(invCtrl, item, input.text, textPicker.CurrentColor, shadowPicker.CurrentColor);
                    UnityEngine.Object.Destroy(textPicker.SvTex);
                    UnityEngine.Object.Destroy(textPicker.HueTex);
                    UnityEngine.Object.Destroy(shadowPicker.SvTex);
                    UnityEngine.Object.Destroy(shadowPicker.HueTex);
                    UnityEngine.Object.Destroy(win);
                });
            var sbrt = saveBtn.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(0.30f, 0.04f);
            sbrt.anchorMax = new Vector2(0.70f, 0.17f);
            sbrt.offsetMin = Vector2.zero;
            sbrt.offsetMax = Vector2.zero;

            win.transform.SetAsLastSibling();
            input.ActivateInputField();
        }
    }
}
