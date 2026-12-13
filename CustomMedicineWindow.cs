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
    internal class CustomMedicineWindow : MonoBehaviour
    {
        private enum WindowMode
        {
            Medicine,
            AmmoMags,
            Slot
        }

        private static CustomMedicineWindow? _active;
        public static bool IsActiveOpen => _active != null;
        public static bool SuppressOfferErrors;
        private const string RefTraderId = "6617beeaa9cfa777ca915b7c";
        private const string GpCoinTplId = "5d235b4d86f7742e017bc88a";

        private static readonly string[] DefaultRequiredMeds =
        {
            "544fb37f4bdc2dee738b4567", // Analgin
            "5755356824597772cb798962", // AI-2
            "544fb25a4bdc2dfb738b4567", // Bandage
            "544fb3364bdc2d34748b456a", // Splint
            "5e831507ea0a7c419c2f9bd9"  // Esmarch
        };

        private WindowMode _mode;
        private InventoryController _invController = null!;
        private TMP_FontAsset? _font;
        private Profile? _profile;
        private Action? _onChanged;
        private RectTransform _gridHost = null!;
        private List<Weapon> _weapons = new();
        private EquipmentSlot _slotType;
        private Slot? _targetSlot;
        private string? _customSlotTitle;
        private int _classFilter; // 0 = ALL, 1..6 = armor class or ammo penetration class
        private bool _showOwnBuilds;
        private readonly Dictionary<int, Button> _classBtns = new();
        private Button? _itemsTabBtn;
        private Button? _buildsTabBtn;
        private bool _requireFull100 = true;
        private bool _requireWorkingWeapon = true;
        private Button? _full100Btn;
        private Button? _workingWepBtn;

        private readonly Dictionary<string, int> _variantIndex = new();
        private readonly HashSet<string> _ragfairExhausted = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<MedVariant>> _variantsByTpl = new();
        private readonly List<string> _orderedTemplates = new();
        private Dictionary<string, List<MedVariant>>? _ragfairCache;
        private bool _ragfairLoaded;
        private string _medRootCategoryId = "5b47574386f77428ca22b338";
        private readonly List<string> _ragfairCategoryIds = new();

        private sealed class MedVariant
        {
            public Item Item = null!;
            public bool IsStash;
            public int StashCount;
            public long Price;
            public long SortRubPrice;
            public string PriceSuffix = "₽";
            public Trader? Trader;
            public EFT.UI.Ragfair.Offer? RagfairOffer;
            public string SellerLabel = "";
            public bool IsUnavailable;
        }

        private class MedCardClickHandler : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
        {
            public Action? OnLeftClick;
            public Action? OnRightClick;
            public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right)
                    OnRightClick?.Invoke();
                else if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Left)
                    OnLeftClick?.Invoke();
            }
        }

        private static string GetReqMedsKey(Profile? profile, bool ammoMags = false) =>
            ammoMags ? $"FastMenu_ReqAmmoMags_{profile?.Id ?? "default"}" : $"FastMenu_ReqMeds_{profile?.Id ?? "default"}";
        private static string GetReqMedsQtyKey(Profile? profile, bool ammoMags = false) =>
            ammoMags ? $"FastMenu_ReqAmmoMagsQty_{profile?.Id ?? "default"}" : $"FastMenu_ReqMedsQty_{profile?.Id ?? "default"}";
        private static string GetReqMagsCountKey(Profile? profile) => $"FastMenu_ReqMagsCount_{profile?.Id ?? "default"}";
        private static string GetReqAmmoCountKey(Profile? profile) => $"FastMenu_ReqAmmoCount_{profile?.Id ?? "default"}";

        public static int GetRequiredMagsCount(Profile? profile) =>
            Math.Max(1, PlayerPrefs.GetInt(GetReqMagsCountKey(profile), 2));

        public static void SetRequiredMagsCount(Profile? profile, int count)
        {
            PlayerPrefs.SetInt(GetReqMagsCountKey(profile), Math.Max(1, count));
            PlayerPrefs.Save();
        }

        public static int GetRequiredAmmoCount(Profile? profile) =>
            Math.Max(1, PlayerPrefs.GetInt(GetReqAmmoCountKey(profile), 60));

        public static void SetRequiredAmmoCount(Profile? profile, int count)
        {
            PlayerPrefs.SetInt(GetReqAmmoCountKey(profile), Math.Max(1, count));
            PlayerPrefs.Save();
        }

        public static int GetCaliberDefaultStackMax(string? caliber)
        {
            if (string.IsNullOrEmpty(caliber)) return 30;
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (hb == null || factory == null) return 30;
            var ammoSample = hb["56dff3afd2720bba668b4567"];
            var ammoRoot = ammoSample?.Parent?.Parent ?? ammoSample?.Parent;
            if (ammoRoot == null) return 30;

            int FindStack(EFT.HandBook.HandbookNode? n)
            {
                if (n == null) return 0;
                if (n.Data != null && n.Data.Type == EFT.HandBook.ENodeType.Item && !string.IsNullOrEmpty(n.Data.Id))
                {
                    var it = n.Data.Item ?? factory.GetPresetItem(n.Data.Id) ?? factory.CreateItem(MongoID.Generate(), n.Data.Id, null);
                    if (it is Ammo am && string.Equals(am.Caliber, caliber, StringComparison.OrdinalIgnoreCase))
                        return am.StackMaxSize;
                }
                if (n.Children != null)
                {
                    foreach (var ch in n.Children)
                    {
                        int r = FindStack(ch);
                        if (r > 0) return r;
                    }
                }
                return 0;
            }
            int res = FindStack(ammoRoot);
            return res > 0 ? res : 30;
        }

        public static List<string> GetRequiredMedTemplates(Profile? profile, bool ammoMags = false)
        {
            if (ammoMags) return new List<string>();
            string key = GetReqMedsKey(profile, false);
            if (!PlayerPrefs.HasKey(key))
                return DefaultRequiredMeds.ToList();
            string raw = PlayerPrefs.GetString(key, "");
            if (string.IsNullOrWhiteSpace(raw))
                return new List<string>();
            return raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
        }

        public static Dictionary<string, int> GetRequiredMedCounts(Profile? profile, bool isAmmoMags = false)
        {
            if (isAmmoMags) return GetRequiredGrenadeCounts(profile);
            var result = new Dictionary<string, int>();
            var qtyMap = LoadQtyMap(profile, false);
            foreach (var tpl in GetRequiredMedTemplates(profile, false))
                result[tpl] = qtyMap.TryGetValue(tpl, out int q) && q > 0 ? q : 1;
            return result;
        }

        private static Dictionary<string, int> LoadQtyMap(Profile? profile, bool ammoMags)
        {
            var map = new Dictionary<string, int>();
            string raw = PlayerPrefs.GetString(GetReqMedsQtyKey(profile, ammoMags), "");
            if (string.IsNullOrWhiteSpace(raw)) return map;
            foreach (var part in raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int sep = part.IndexOf(':');
                if (sep <= 0) continue;
                string tpl = part[..sep];
                if (int.TryParse(part[(sep + 1)..], out int val) && val > 0)
                    map[tpl] = val;
            }
            return map;
        }

        private static int GetItemRequiredQty(Profile? profile, string tplId, bool ammoMags)
        {
            var map = LoadQtyMap(profile, ammoMags);
            return map.TryGetValue(tplId, out int q) && q > 0 ? q : 1;
        }

        private static void SetItemRequiredQty(Profile? profile, string tplId, int qty, bool ammoMags)
        {
            var map = LoadQtyMap(profile, ammoMags);
            map[tplId] = Math.Max(1, qty);
            PlayerPrefs.SetString(GetReqMedsQtyKey(profile, ammoMags), string.Join(",", map.Select(kv => $"{kv.Key}:{kv.Value}")));
            PlayerPrefs.Save();
        }

        private static void ToggleRequiredMed(Profile? profile, string tplId, bool ammoMags)
        {
            if (ammoMags) return;
            var list = GetRequiredMedTemplates(profile, false);
            if (list.Contains(tplId)) list.Remove(tplId);
            else list.Add(tplId);
            PlayerPrefs.SetString(GetReqMedsKey(profile, false), string.Join(",", list));
            PlayerPrefs.Save();
        }

        private static string GetReqGrenadesKey(Profile? profile) => $"FastMenu_ReqGrenades_{profile?.Id ?? "default"}";
        private static string GetReqGrenadesQtyKey(Profile? profile) => $"FastMenu_ReqGrenadesQty_{profile?.Id ?? "default"}";

        public static List<string> GetRequiredGrenadeTemplates(Profile? profile)
        {
            string raw = PlayerPrefs.GetString(GetReqGrenadesKey(profile), "");
            if (string.IsNullOrWhiteSpace(raw)) return new List<string>();
            return raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
        }

        public static Dictionary<string, int> GetRequiredGrenadeCounts(Profile? profile)
        {
            var result = new Dictionary<string, int>();
            var raw = PlayerPrefs.GetString(GetReqGrenadesQtyKey(profile), "");
            var qtyMap = new Dictionary<string, int>();
            if (!string.IsNullOrWhiteSpace(raw))
            {
                foreach (var part in raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int sep = part.IndexOf(':');
                    if (sep > 0 && int.TryParse(part.Substring(sep + 1), out int q) && q > 0)
                        qtyMap[part.Substring(0, sep)] = q;
                }
            }
            foreach (var tpl in GetRequiredGrenadeTemplates(profile))
                result[tpl] = qtyMap.TryGetValue(tpl, out int q) && q > 0 ? q : 1;
            return result;
        }

        private static int GetGrenadeRequiredQty(Profile? profile, string tplId)
        {
            var map = GetRequiredGrenadeCounts(profile);
            return map.TryGetValue(tplId, out int q) && q > 0 ? q : 1;
        }

        private static void SetGrenadeRequiredQty(Profile? profile, string tplId, int qty)
        {
            var raw = PlayerPrefs.GetString(GetReqGrenadesQtyKey(profile), "");
            var map = new Dictionary<string, int>();
            if (!string.IsNullOrWhiteSpace(raw))
            {
                foreach (var part in raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int sep = part.IndexOf(':');
                    if (sep > 0 && int.TryParse(part.Substring(sep + 1), out int q) && q > 0)
                        map[part.Substring(0, sep)] = q;
                }
            }
            map[tplId] = Math.Max(1, qty);
            PlayerPrefs.SetString(GetReqGrenadesQtyKey(profile), string.Join(",", map.Select(kv => $"{kv.Key}:{kv.Value}")));
            PlayerPrefs.Save();
        }

        private static void ToggleRequiredGrenade(Profile? profile, string tplId)
        {
            var list = GetRequiredGrenadeTemplates(profile);
            if (list.Contains(tplId)) list.Remove(tplId);
            else list.Add(tplId);
            PlayerPrefs.SetString(GetReqGrenadesKey(profile), string.Join(",", list));
            PlayerPrefs.Save();
        }

        public static bool IsOpen => _active != null;

        public static void CloseActive()
        {
            if (_active != null) { Destroy(_active.gameObject); _active = null; }
        }

        public static void Open(InventoryController invController, Transform canvasRoot, TMP_FontAsset? font, Profile? profile, Action? onChanged)
        {
            OpenInternal(WindowMode.Medicine, null, default, null, invController, canvasRoot, font, profile, onChanged);
        }

        public static void OpenAmmoMags(List<Weapon> weapons, InventoryController invController, Transform canvasRoot, TMP_FontAsset? font, Profile? profile, Action? onChanged)
        {
            OpenInternal(WindowMode.AmmoMags, weapons, default, null, invController, canvasRoot, font, profile, onChanged);
        }

        public static void OpenSlot(EquipmentSlot slotType, Slot slot, InventoryController invController, Transform canvasRoot, TMP_FontAsset? font, Profile? profile, Action? onChanged)
        {
            OpenInternal(WindowMode.Slot, null, slotType, slot, invController, canvasRoot, font, profile, onChanged);
        }

        public static void OpenCustomSlot(Slot slot, string title, InventoryController invController, Transform canvasRoot, TMP_FontAsset? font, Profile? profile, Action? onChanged)
        {
            OpenInternal(WindowMode.Slot, null, EquipmentSlot.ArmBand, slot, invController, canvasRoot, font, profile, onChanged, title);
        }

        private static void OpenInternal(WindowMode mode, List<Weapon>? weapons, EquipmentSlot slotType, Slot? targetSlot,
            InventoryController invController, Transform canvasRoot, TMP_FontAsset? font, Profile? profile, Action? onChanged, string? customSlotTitle = null)
        {
            if (_active != null) Destroy(_active.gameObject);
            if (invController == null || canvasRoot == null) return;
            if (mode == WindowMode.Slot && targetSlot == null) return;

            string winName = mode switch
            {
                WindowMode.AmmoMags => "AmmoMagsUnifiedWin",
                WindowMode.Slot => $"SlotUnifiedWin_{slotType}",
                _ => "MedicineUnifiedWin"
            };
            var win = FastMenuWidgets.CreatePanel(winName, canvasRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.06f, 0.99f), FastMenuWidgets.BorderOlive);
            var rt = win.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            string oldPrefix = $"FastMenu_QuickBuyWin_{profile?.Id ?? "default"}";
            if (PlayerPrefs.HasKey($"{oldPrefix}_W"))
            {
                PlayerPrefs.DeleteKey($"{oldPrefix}_W");
                PlayerPrefs.DeleteKey($"{oldPrefix}_H");
                PlayerPrefs.DeleteKey($"{oldPrefix}_X");
                PlayerPrefs.DeleteKey($"{oldPrefix}_Y");
                PlayerPrefs.Save();
            }

            string prefsPrefix = $"FastMenu_QuickBuyWinV2_{profile?.Id ?? "default"}";
            bool hasSaved = PlayerPrefs.HasKey($"{prefsPrefix}_W") && PlayerPrefs.HasKey($"{prefsPrefix}_H");
            float defaultW = 5f * (136f + 6f) + 32f;
            Vector2 cs = FastMenuWidgets.GetCanvasScreenSize(rt);
            if (hasSaved)
            {
                float sw = Mathf.Clamp(PlayerPrefs.GetFloat($"{prefsPrefix}_W", defaultW), 340f, cs.x * 0.96f);
                float sh = Mathf.Clamp(PlayerPrefs.GetFloat($"{prefsPrefix}_H", 540f), 260f, cs.y * 0.94f);
                float maxHalfX = Math.Max(0f, (cs.x - sw) * 0.5f);
                float sx = Mathf.Clamp(PlayerPrefs.GetFloat($"{prefsPrefix}_X", 0f), -maxHalfX, maxHalfX);
                float sy = Mathf.Clamp(PlayerPrefs.GetFloat($"{prefsPrefix}_Y", -18f), -(cs.y - 80f), -2f);
                rt.sizeDelta = new Vector2(sw, sh);
                rt.anchoredPosition = new Vector2(sx, sy);
            }
            else
            {
                float defaultX = Math.Max(0f, (cs.x - defaultW) * 0.5f - 24f);
                rt.sizeDelta = new Vector2(defaultW, 420f);
                rt.anchoredPosition = new Vector2(defaultX, -18f);
            }

            _active = win.AddComponent<CustomMedicineWindow>();
            _active._prefsPrefix = prefsPrefix;
            _active._userResized = hasSaved;
            _active._mode = mode;
            _active._weapons = weapons ?? new List<Weapon>();
            _active._slotType = slotType;
            _active._targetSlot = targetSlot;
            _active._customSlotTitle = customSlotTitle;
            _active._invController = invController;
            _active._font = font;
            _active._profile = profile;
            _active._onChanged = onChanged;
            _active.BuildUI();

            if (mode == WindowMode.AmmoMags) _active.LoadOrderedAmmoMagTemplates();
            else if (mode == WindowMode.Slot) _active.LoadOrderedSlotTemplates();
            else _active.LoadOrderedMedTemplates();

            _active.RebuildVariants(includeRagfair: false);
            _active.Render();
            _active.LoadRagfairOffersAsync();
        }

        private bool SupportsClassFilter()
        {
            if (_mode == WindowMode.AmmoMags) return true;
            if (_mode == WindowMode.Slot)
            {
                return _slotType == EquipmentSlot.ArmorVest ||
                       _slotType == EquipmentSlot.TacticalVest ||
                       _slotType == EquipmentSlot.Headwear ||
                       _slotType == EquipmentSlot.FaceCover ||
                       (_targetSlot?.ID?.IndexOf("plate", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            return false;
        }

        private bool SupportsWeaponBuilds() =>
            _mode == WindowMode.Slot &&
            (_slotType == EquipmentSlot.FirstPrimaryWeapon ||
             _slotType == EquipmentSlot.SecondPrimaryWeapon ||
             _slotType == EquipmentSlot.Holster);

        private bool _userResized;
        private string _prefsPrefix = "FastMenu_QuickBuyWin_default";
        private readonly List<string> _slotStickyOrder = new();

        private Action? _prevRefreshHook;

        private void OnEnable()
        {
            _prevRefreshHook = CustomDragState.OnRefreshRequested;
            CustomDragState.OnRefreshRequested += OnExternalRefresh;
        }

        private static readonly Dictionary<string, (float LoadedAt, Dictionary<string, List<MedVariant>> Data)> _sharedRagfairCache = new();
        private int _loadSeq;

        private void OnDisable()
        {
            CustomDragState.OnRefreshRequested -= OnExternalRefresh;
        }

        private void OnDestroy()
        {
            _loadSeq++;
        }

        private void OnExternalRefresh()
        {
            if (this != null && gameObject != null && gameObject.activeInHierarchy)
                Render();
        }

        private void SaveWindowPrefs()
        {
            var rt = GetComponent<RectTransform>();
            if (rt == null || string.IsNullOrEmpty(_prefsPrefix)) return;
            PlayerPrefs.SetFloat($"{_prefsPrefix}_W", rt.sizeDelta.x);
            PlayerPrefs.SetFloat($"{_prefsPrefix}_H", rt.sizeDelta.y);
            PlayerPrefs.SetFloat($"{_prefsPrefix}_X", rt.anchoredPosition.x);
            PlayerPrefs.SetFloat($"{_prefsPrefix}_Y", rt.anchoredPosition.y);
            PlayerPrefs.Save();
        }

        private void AddResizeEdge(RectTransform target, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta, int dirX, int dirY, bool visibleCorner = false)
        {
            var go = FastMenuWidgets.CreateRect(name, transform, anchorMin, anchorMax,
                visibleCorner ? new Color(0.75f, 0.70f, 0.45f, 0.40f) : Color.clear);
            var rt = go.GetComponent<RectTransform>();
            rt.pivot = pivot;
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = Vector2.zero;
            var h = go.AddComponent<SettingsResizeHandle>();
            h.TargetWindow = target;
            h.DirX = dirX;
            h.DirY = dirY;
            h.MinWidth = 340f;
            h.MinHeight = 260f;
            h.OnResized = () =>
            {
                _userResized = true;
                SaveWindowPrefs();
                Render();
            };
        }

        private void BuildUI()
        {
            var winTargetRt = GetComponent<RectTransform>();
            AddResizeEdge(winTargetRt, "ResizeLeft", new Vector2(0f, 0.02f), new Vector2(0f, 0.98f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), -1, 0);
            AddResizeEdge(winTargetRt, "ResizeRight", new Vector2(1f, 0.02f), new Vector2(1f, 0.98f), new Vector2(1f, 0.5f), new Vector2(10f, 0f), 1, 0);
            AddResizeEdge(winTargetRt, "ResizeBottom", new Vector2(0.02f, 0f), new Vector2(0.98f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), 0, -1);
            AddResizeEdge(winTargetRt, "ResizeTop", new Vector2(0.02f, 1f), new Vector2(0.98f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 10f), 0, 1);
            AddResizeEdge(winTargetRt, "ResizeBR", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(18f, 18f), 1, -1, visibleCorner: true);

            var header = FastMenuWidgets.CreatePanel("Header", transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.09f, 0.095f, 0.105f, 1f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -30f);
            hrt.offsetMax = Vector2.zero;
            var dragHdr = header.AddComponent<CustomWindowDragHeader>();
            dragHdr.TargetWindow = winTargetRt;
            dragHdr.OnDragEnded = SaveWindowPrefs;

            string title = _mode switch
            {
                WindowMode.AmmoMags => Loc.T("МАГАЗИНЫ И ПАТРОНЫ  (ЛКМ — взять/купить,  ► — другой вариант)", "MAGAZINES & AMMO  (LMB — take/buy,  ► — next option)"),
                WindowMode.Slot => Loc.T($"{_customSlotTitle ?? GetSlotTitle(_slotType)}  (ЛКМ — надеть/купить,  ► — другой вариант)", $"{_customSlotTitle ?? GetSlotTitle(_slotType)}  (LMB — equip/buy,  ► — next option)"),
                _ => Loc.T("МЕДИЦИНА  (ЛКМ — взять/купить,  ПКМ — отметить обязательную перед рейдом)", "MEDICINE  (LMB — take/buy,  RMB — mark required before raid)")
            };
            FastMenuWidgets.CreateText(header.transform, _font, title, 12f,
                new Vector2(0.015f, 0f), new Vector2(0.92f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var refreshBtn = FastMenuWidgets.CreateButton(header.transform, _font, Loc.T("Обновить", "Refresh"), 11f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    _ragfairExhausted.Clear();
                    _ragfairLoaded = false;
                    _ragfairCache = null;
                    RebuildVariants(includeRagfair: false, null);
                    Render();
                    LoadRagfairOffersAsync(forceReload: true);
                });
            var rfrt = refreshBtn.GetComponent<RectTransform>();
            rfrt.anchorMin = new Vector2(1f, 0.1f);
            rfrt.anchorMax = new Vector2(1f, 0.9f);
            rfrt.pivot = new Vector2(1f, 0.5f);
            rfrt.offsetMin = new Vector2(-116f, 0f);
            rfrt.offsetMax = new Vector2(-36f, 0f);

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => Destroy(gameObject));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(1f, 0.1f);
            crt.anchorMax = new Vector2(1f, 0.9f);
            crt.pivot = new Vector2(1f, 0.5f);
            crt.offsetMin = new Vector2(-32f, 0f);
            crt.offsetMax = new Vector2(-4f, 0f);

            // Compact top bar inside the window right under header (fixed 28px height, buttons hug text)
            var topBar = FastMenuWidgets.CreateRect("TopFilterBar", transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), Color.clear);
            var tbrt = topBar.GetComponent<RectTransform>();
            tbrt.pivot = new Vector2(0.5f, 1f);
            tbrt.offsetMin = new Vector2(8f, -61f);
            tbrt.offsetMax = new Vector2(-8f, -33f);
            var tbhlg = topBar.AddComponent<HorizontalLayoutGroup>();
            tbhlg.spacing = 4f;
            tbhlg.padding = new RectOffset(0, 0, 2, 2);
            tbhlg.childAlignment = TextAnchor.MiddleLeft;
            tbhlg.childControlWidth = true;
            tbhlg.childControlHeight = true;
            tbhlg.childForceExpandWidth = false;
            tbhlg.childForceExpandHeight = false;

            static void FitBtn(Button btn, float w, float h = 24f)
            {
                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = w;
                le.minWidth = w;
                le.preferredHeight = h;
                le.minHeight = h;
            }

            if (SupportsClassFilter())
            {
                _classBtns.Clear();
                for (int cls = 0; cls <= 6; cls++)
                {
                    int capturedCls = cls;
                    string lbl = cls == 0 ? Loc.Eft("All").ToUpperInvariant() : Loc.T($"КЛ.{cls}", $"CL.{cls}");
                    var cbtn = FastMenuWidgets.CreateButton(topBar.transform, _font, lbl, 12f,
                        cls == 0 ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                        cls == 0 ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                        {
                            _classFilter = capturedCls;
                            foreach (var kv in _classBtns)
                            {
                                bool active = kv.Key == _classFilter;
                                kv.Value.GetComponent<Image>().color = active ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                                var t = kv.Value.GetComponentInChildren<TextMeshProUGUI>();
                                if (t != null) t.color = active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige;
                            }
                            Render();
                        });
                    FitBtn(cbtn, cls == 0 ? 40f : 42f);
                    _classBtns[cls] = cbtn;
                }
            }

            if (_mode == WindowMode.AmmoMags)
            {
                string ammoMagsTip = Loc.T(
                    "<color=#E0C060>Требования к магазинам и патронам</color>\n" +
                    "Эти значения используются для предупреждений <color=#E05050>«МАЛО: МАГАЗИНЫ»</color> и <color=#E05050>«МАЛО: ПАТРОНЫ»</color>.\n" +
                    "• <b>Магазинов</b> — минимальное число запасных магазинов к основному оружию.\n" +
                    "• <b>Патронов</b> — минимальная общая сумма патронов при себе.\n" +
                    "• Кнопка <color=#7CC850>«Быстрый сбор»</color> также учитывает эти правила.",
                    "<color=#E0C060>Magazine & Ammo Requirements</color>\n" +
                    "These values are used for the <color=#E05050>\"LOW: MAGS\"</color> and <color=#E05050>\"LOW: AMMO\"</color> warnings.\n" +
                    "• <b>Mags</b> — minimum number of spare magazines for your primary weapon.\n" +
                    "• <b>Ammo</b> — minimum total rounds to carry.\n" +
                    "• <color=#7CC850>\"Quick Gather\"</color> also follows these rules.");

                void AttachTopBarHover(GameObject target)
                {
                    var h = target.AddComponent<HideoutReqHover>();
                    h.CanvasRoot = transform.root;
                    h.Font = _font;
                    h.Text = ammoMagsTip;
                }

                var magLbl = FastMenuWidgets.CreateText(topBar.transform, _font, Loc.T("Магазинов:", "Mags:"), 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                magLbl.raycastTarget = true;
                AttachTopBarHover(magLbl.gameObject);
                var mlLe = magLbl.gameObject.AddComponent<LayoutElement>();
                mlLe.preferredWidth = 68f;
                mlLe.preferredHeight = 24f;

                int curMags = GetRequiredMagsCount(_profile);
                TextMeshProUGUI? magValTxt = null;

                var magMinus = FastMenuWidgets.CreateButton(topBar.transform, _font, "◄", 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        int next = Math.Max(1, GetRequiredMagsCount(_profile) - 1);
                        SetRequiredMagsCount(_profile, next);
                        if (magValTxt != null) magValTxt.text = next.ToString();
                        _onChanged?.Invoke();
                    });
                AttachTopBarHover(magMinus.gameObject);
                var mmLe = magMinus.gameObject.AddComponent<LayoutElement>();
                mmLe.preferredWidth = 22f;
                mmLe.preferredHeight = 24f;

                magValTxt = FastMenuWidgets.CreateText(topBar.transform, _font, curMags.ToString(), 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                magValTxt.raycastTarget = true;
                AttachTopBarHover(magValTxt.gameObject);
                var mvLe = magValTxt.gameObject.AddComponent<LayoutElement>();
                mvLe.preferredWidth = 24f;
                mvLe.preferredHeight = 24f;

                var magPlus = FastMenuWidgets.CreateButton(topBar.transform, _font, "►", 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        int next = Math.Min(20, GetRequiredMagsCount(_profile) + 1);
                        SetRequiredMagsCount(_profile, next);
                        if (magValTxt != null) magValTxt.text = next.ToString();
                        _onChanged?.Invoke();
                    });
                AttachTopBarHover(magPlus.gameObject);
                var mpLe = magPlus.gameObject.AddComponent<LayoutElement>();
                mpLe.preferredWidth = 22f;
                mpLe.preferredHeight = 24f;

                var ammoLbl = FastMenuWidgets.CreateText(topBar.transform, _font, Loc.T("Патронов:", "Ammo:"), 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                ammoLbl.raycastTarget = true;
                AttachTopBarHover(ammoLbl.gameObject);
                var alLe = ammoLbl.gameObject.AddComponent<LayoutElement>();
                alLe.preferredWidth = 62f;
                alLe.preferredHeight = 24f;

                var ammoInput = FastMenuWidgets.CreateInputField(topBar.transform, _font, "60", 10.5f, Vector2.zero, Vector2.one);
                ammoInput.contentType = TMP_InputField.ContentType.IntegerNumber;
                ammoInput.characterLimit = 4;
                ammoInput.text = GetRequiredAmmoCount(_profile).ToString();
                if (ammoInput.textComponent != null) ammoInput.textComponent.alignment = TextAlignmentOptions.Center;
                AttachTopBarHover(ammoInput.gameObject);
                var aiLe = ammoInput.gameObject.AddComponent<LayoutElement>();
                aiLe.preferredWidth = 46f;
                aiLe.preferredHeight = 24f;
                ammoInput.onEndEdit.AddListener(val =>
                {
                    int parsed = int.TryParse(val, out int q) && q > 0 ? q : 1;
                    ammoInput.text = parsed.ToString();
                    SetRequiredAmmoCount(_profile, parsed);
                    _onChanged?.Invoke();
                });
            }

            var spacer = FastMenuWidgets.CreateRect("Spacer", topBar.transform, Vector2.zero, Vector2.one, Color.clear);
            spacer.GetComponent<Image>().raycastTarget = false;
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;

            bool hasWeaponBuilds = SupportsWeaponBuilds();
            if (hasWeaponBuilds)
            {
                _itemsTabBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.Eft("StatsItems"), 12f,
                    FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                    {
                        _showOwnBuilds = false;
                        UpdateWeaponTabHighlights();
                        Render();
                    });
                FitBtn(_itemsTabBtn, 78f);

                _buildsTabBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("СВОИ СБОРКИ", "MY PRESETS"), 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                    {
                        _showOwnBuilds = true;
                        UpdateWeaponTabHighlights();
                        Render();
                    });
                FitBtn(_buildsTabBtn, 96f);
            }

            void UpdateQualityBtnsVisual()
            {
                if (_full100Btn != null)
                {
                    _full100Btn.GetComponent<Image>().color = _requireFull100 ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                    var t = _full100Btn.GetComponentInChildren<TextMeshProUGUI>();
                    if (t != null) t.color = _requireFull100 ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim;
                }
                if (_workingWepBtn != null)
                {
                    _workingWepBtn.GetComponent<Image>().color = _requireWorkingWeapon ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                    var t = _workingWepBtn.GetComponentInChildren<TextMeshProUGUI>();
                    if (t != null) t.color = _requireWorkingWeapon ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim;
                }
            }

            static bool HasItemQuality(Item? it)
            {
                if (it == null) return false;
                if (it.GetItemComponent<RepairableComponent>() != null ||
                    it.GetItemComponent<ArmorComponent>() != null ||
                    it.GetItemComponent<MedKitComponent>() != null ||
                    it.GetItemComponent<ResourceComponent>() != null ||
                    it.GetItemComponent<FoodDrinkComponent>() != null)
                    return true;
                if (it is CompoundItem ci)
                {
                    foreach (var sl in ci.AllSlots)
                    {
                        var sub = sl?.ContainedItem;
                        if (sub != null && (sub.GetItemComponent<RepairableComponent>() != null ||
                                            sub.GetItemComponent<ArmorComponent>() != null))
                            return true;
                    }
                }
                return false;
            }

            void UpdateQualityBtnsVisibility()
            {
                bool showWorking = SupportsWeaponBuilds();
                bool show100 = (_mode == WindowMode.Slot && (_slotType == EquipmentSlot.ArmorVest || _slotType == EquipmentSlot.TacticalVest));
                if (!show100)
                {
                    foreach (var kv in _variantsByTpl)
                    {
                        if (kv.Value != null && kv.Value.Any(v => HasItemQuality(v.Item)))
                        {
                            show100 = true;
                            break;
                        }
                    }
                }

                if (_workingWepBtn != null)
                    _workingWepBtn.gameObject.SetActive(showWorking);
                if (_full100Btn != null)
                    _full100Btn.gameObject.SetActive(show100);
            }

            _full100Btn = FastMenuWidgets.CreateButton(topBar.transform, _font, "100%", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    _requireFull100 = !_requireFull100;
                    UpdateQualityBtnsVisual();
                    _variantIndex.Clear();
                    if (_mode == WindowMode.Slot && _ragfairLoaded)
                        LoadRagfairOffersAsync(forceReload: true);
                    else
                    {
                        RebuildVariants(_ragfairLoaded, _ragfairCache);
                        Render();
                    }
                });
            FitBtn(_full100Btn, 46f);
            var f100Hover = _full100Btn.gameObject.AddComponent<HideoutReqHover>();
            f100Hover.CanvasRoot = transform.root;
            f100Hover.Font = _font;
            f100Hover.Text = Loc.T("100%: выбирать предметы со 100% прочностью, ресурсом и лечением (кроме патронов)", "100%: pick items with 100% durability, resource, and healing (except ammo)");

            _workingWepBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("РАБОЧЕЕ", "OPERABLE"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    _requireWorkingWeapon = !_requireWorkingWeapon;
                    UpdateQualityBtnsVisual();
                    _variantIndex.Clear();
                    RebuildVariants(_ragfairLoaded, _ragfairCache);
                    Render();
                });
            FitBtn(_workingWepBtn, 72f);
            var wwHover = _workingWepBtn.gameObject.AddComponent<HideoutReqHover>();
            wwHover.CanvasRoot = transform.root;
            wwHover.Font = _font;
            wwHover.Text = Loc.T("РАБОЧЕЕ: искать целое рабочее оружие (вкл) или любое (выкл)", "OPERABLE: search functional weapons only (on) or any (off)");
            UpdateQualityBtnsVisual();
            UpdateQualityBtnsVisibility();

            var scrollHost = FastMenuWidgets.CreateRect("ScrollHost", transform, Vector2.zero, Vector2.one, Color.clear);
            var shrt = scrollHost.GetComponent<RectTransform>();
            shrt.offsetMin = new Vector2(8f, 6f);
            shrt.offsetMax = new Vector2(-8f, -64f);
            var (_, content) = FastMenuWidgets.CreateVerticalScroll(scrollHost.transform, "MedScroll");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            _gridHost = content;
        }

        private void UpdateWeaponTabHighlights()
        {
            if (_itemsTabBtn != null)
            {
                _itemsTabBtn.GetComponent<Image>().color = !_showOwnBuilds ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                var t = _itemsTabBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) t.color = !_showOwnBuilds ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige;
            }
            if (_buildsTabBtn != null)
            {
                _buildsTabBtn.GetComponent<Image>().color = _showOwnBuilds ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                var t = _buildsTabBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) t.color = _showOwnBuilds ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige;
            }
        }

        private static string GetSlotTitle(EquipmentSlot slotType) => slotType switch
        {
            EquipmentSlot.Headwear => Loc.T("ШЛЕМ / ГОЛОВА", "HELMET / HEAD"),
            EquipmentSlot.Earpiece => Loc.Eft("Earpiece").ToUpperInvariant(),
            EquipmentSlot.FaceCover => Loc.T("МАСКА / ЛИЦО", "FACE COVER"),
            EquipmentSlot.Eyewear => Loc.Eft("Eyewear").ToUpperInvariant(),
            EquipmentSlot.ArmorVest => Loc.Eft("Body armor", "БРОНЕЖИЛЕТ", "BODY ARMOR").ToUpperInvariant(),
            EquipmentSlot.TacticalVest => Loc.Eft("Tactical rig", "РАЗГРУЗКА", "TACTICAL RIG").ToUpperInvariant(),
            EquipmentSlot.Backpack => Loc.Eft("Backpack").ToUpperInvariant(),
            EquipmentSlot.FirstPrimaryWeapon => Loc.T("ОСНОВНОЕ ОРУЖИЕ (НА РЕМНЕ)", "PRIMARY WEAPON (ON SLING)"),
            EquipmentSlot.SecondPrimaryWeapon => Loc.T("ВТОРОЕ ОРУЖИЕ (НА СПИНЕ)", "SECONDARY WEAPON (ON BACK)"),
            EquipmentSlot.Holster => Loc.T("ПИСТОЛЕТ (КОБУРА)", "HOLSTER"),
            EquipmentSlot.Scabbard => Loc.T("НОЖ (НОЖНЫ)", "SCABBARD"),
            EquipmentSlot.ArmBand => Loc.Eft("ArmBand", "ПОВЯЗКА", "ARMBAND").ToUpperInvariant(),
            _ => slotType.ToString()
        };

        private static string GetCategoryForSlot(EquipmentSlot slotType) => slotType switch
        {
            EquipmentSlot.Headwear => "5b47574386f77428ca22b330",
            EquipmentSlot.Earpiece => "5b5f6f3c86f774094242f125",
            EquipmentSlot.FaceCover => "5b47574386f77428ca22b32f",
            EquipmentSlot.Eyewear => "5b47574386f77428ca22b331",
            EquipmentSlot.ArmorVest => "5b5f701386f774093f2ed3c9",
            EquipmentSlot.TacticalVest => "5b5f6f8786f77447ed563642",
            EquipmentSlot.Backpack => "5b5f6f6c86f774093f2ecf0b",
            EquipmentSlot.FirstPrimaryWeapon or EquipmentSlot.SecondPrimaryWeapon or EquipmentSlot.Holster => "5b5f78dc86f77409407a7f8e",
            EquipmentSlot.Scabbard => "5b5f7a0886f77409407a7f96",
            EquipmentSlot.ArmBand => "5b5f6f3386f774093f2ecf09",
            _ => ""
        };

        private static List<Trader> GetAllTraders()
        {
            var list = new List<Trader>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tSess = CustomDragState.TradingSession;
            void AddFrom(IEnumerable<Trader>? src)
            {
                if (src == null) return;
                foreach (var tr in src)
                {
                    if (tr == null || string.IsNullOrEmpty(tr.Id) || !seen.Add(tr.Id)) continue;
                    if (string.Equals(tr.Id, "638f541a29ffd6050d31c8c7", StringComparison.OrdinalIgnoreCase)) continue;
                    if (tr.Settings?.AvailableInRaid ?? false) continue;
                    if (tr.Info != null && !tr.Info.Unlocked && !string.Equals(tr.Id, RefTraderId, StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(tr);
                }
            }
            AddFrom(tSess?.DisplayableTraders);
            AddFrom(tSess?.Traders);
            return list;
        }

        private void LoadOrderedMedTemplates()
        {
            _orderedTemplates.Clear();
            _ragfairCategoryIds.Clear();
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            if (hb == null) return;

            var seen = new HashSet<string>();
            void Traverse(EFT.HandBook.HandbookNode? node)
            {
                if (node == null) return;
                if (node.Data != null && node.Data.Type == EFT.HandBook.ENodeType.Item)
                {
                    if (!string.IsNullOrEmpty(node.Data.Id) && seen.Add(node.Data.Id))
                        _orderedTemplates.Add(node.Data.Id);
                }
                if (node.Children != null)
                {
                    foreach (var ch in node.Children)
                        Traverse(ch);
                }
            }

            var ai2 = hb["5755356824597772cb798962"];
            var medRoot = ai2?.Parent?.Parent;
            if (medRoot?.Data != null && !string.IsNullOrEmpty(medRoot.Data.Id))
            {
                _medRootCategoryId = medRoot.Data.Id;
                _ragfairCategoryIds.Add(medRoot.Data.Id);
                Traverse(medRoot);
            }
            Traverse(ai2?.Parent);
            Traverse(hb["544fb3f34bdc2d03748b456a"]?.Parent);
            Traverse(hb["544fb25a4bdc2dfb738b4567"]?.Parent);
            Traverse(hb["544fb37f4bdc2dee738b4567"]?.Parent);
            if (_orderedTemplates.Count == 0)
                Traverse(hb["5b47574386f77428ca22b338"]);
            if (_ragfairCategoryIds.Count == 0)
                _ragfairCategoryIds.Add(_medRootCategoryId);
        }

        private static readonly Dictionary<string, string?> _ammoBoxCaliberCache = new(StringComparer.OrdinalIgnoreCase);

        private static string NormalizeCaliber(string? cal)
        {
            if (string.IsNullOrEmpty(cal)) return "";
            return cal.StartsWith("Caliber", StringComparison.OrdinalIgnoreCase) ? cal.Substring(7) : cal;
        }

        private static string? GetAmmoBoxTemplateCaliber(EFT.ItemFactory factory, string tplId, ItemTemplate tpl)
        {
            if (tplId == "543be5cb4bdc2deb348b4568") return null;
            if (_ammoBoxCaliberCache.TryGetValue(tplId, out var cached))
                return cached;

            string? cal = null;
            if (tpl is AmmoBoxTemplate abt)
            {
                var innerTpl = abt.StackSlots?.FirstOrDefault()?.Filters?.FirstOrDefault()?.Filter?.FirstOrDefault();
                if (innerTpl.HasValue && factory.ItemTemplates != null &&
                    factory.ItemTemplates.TryGetValue(innerTpl.Value, out var itTpl) && itTpl is AmmoTemplate iat)
                {
                    cal = iat.Caliber;
                }
            }
            if (string.IsNullOrEmpty(cal))
            {
                try
                {
                    var boxObj = (factory.GetPresetItem(tplId) as AmmoBox) ?? (factory.CreateItem(MongoID.Generate(), tplId, null) as AmmoBox);
                    if (boxObj != null)
                    {
                        if (boxObj.Cartridges?.Items?.FirstOrDefault() is Ammo inner && !string.IsNullOrEmpty(inner.Caliber))
                            cal = inner.Caliber;
                        else
                        {
                            var ftpl = boxObj.Cartridges?.Filters?.FirstOrDefault()?.Filter?.FirstOrDefault();
                            if (ftpl.HasValue && factory.ItemTemplates != null &&
                                factory.ItemTemplates.TryGetValue(ftpl.Value, out var itTpl) && itTpl is AmmoTemplate at)
                            {
                                cal = at.Caliber;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] GetAmmoBoxTemplateCaliber({tplId}) exception: {ex.Message}");
                }
            }
            _ammoBoxCaliberCache[tplId] = cal;
            return cal;
        }

        private void LoadOrderedAmmoMagTemplates()
        {
            _orderedTemplates.Clear();
            _ragfairCategoryIds.Clear();
            var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
            if (hb == null) return;

            var seen = new HashSet<string>();

            if (_weapons.Count > 0)
            {
                var calibers = new HashSet<string>(_weapons.Select(w => NormalizeCaliber(w.AmmoCaliber)).Where(c => !string.IsNullOrEmpty(c)), StringComparer.OrdinalIgnoreCase);
                var magSlots = _weapons.Select(w => w.GetMagazineSlot()).Where(s => s != null).ToList();
                var magAllowedTpls = new HashSet<string>();
                var magExcludedTpls = new HashSet<string>();
                foreach (var ms in magSlots)
                {
                    if (ms.Filters == null) continue;
                    foreach (var f in ms.Filters)
                    {
                        if (f?.Filter != null)
                            foreach (var id in f.Filter) magAllowedTpls.Add(id);
                        if (f?.ExcludedFilter != null)
                            foreach (var id in f.ExcludedFilter) magExcludedTpls.Add(id);
                    }
                }

                void TraverseFiltered(EFT.HandBook.HandbookNode? node, bool mags)
                {
                    if (node == null) return;
                    if (node.Data != null && node.Data.Type == EFT.HandBook.ENodeType.Item)
                    {
                        string id = node.Data.Id;
                        if (!string.IsNullOrEmpty(id) && !seen.Contains(id))
                        {
                            bool match = false;
                            if (mags)
                            {
                                match = magAllowedTpls.Contains(id) && !magExcludedTpls.Contains(id);
                                if (match && node.Parent?.Data != null && !string.IsNullOrEmpty(node.Parent.Data.Id))
                                    _ragfairCategoryIds.Add(node.Parent.Data.Id);
                            }
                            else
                            {
                                if (node.Data.Item is Ammo am)
                                    match = calibers.Contains(NormalizeCaliber(am.Caliber));
                                else if (node.Data.Item == null)
                                {
                                    var dummy = Comfort.Common.Singleton<EFT.ItemFactory>.Instance?.GetPresetItem(id)
                                        ?? Comfort.Common.Singleton<EFT.ItemFactory>.Instance?.CreateItem(MongoID.Generate(), id, null);
                                    if (dummy is Ammo dam) match = calibers.Contains(NormalizeCaliber(dam.Caliber));
                                }
                                if (match && node.Parent?.Data != null && !string.IsNullOrEmpty(node.Parent.Data.Id))
                                    _ragfairCategoryIds.Add(node.Parent.Data.Id);
                            }
                            if (match && seen.Add(id))
                                _orderedTemplates.Add(id);
                        }
                    }
                    if (node.Children != null)
                    {
                        foreach (var ch in node.Children)
                            TraverseFiltered(ch, mags);
                    }
                }

                var magRoot = hb["55d4887d4bdc2d962f8b4570"]?.Parent;
                if (magRoot?.Data != null && !string.IsNullOrEmpty(magRoot.Data.Id))
                {
                    _ragfairCategoryIds.Add(magRoot.Data.Id);
                    TraverseFiltered(magRoot, mags: true);
                }
                foreach (var tplId in magAllowedTpls)
                {
                    if (!magExcludedTpls.Contains(tplId) && seen.Add(tplId))
                        _orderedTemplates.Add(tplId);
                }

                var ammoSample = hb["56dff3afd2720bba668b4567"];
                var ammoRoot = ammoSample?.Parent?.Parent ?? ammoSample?.Parent;
                if (ammoRoot?.Data != null && !string.IsNullOrEmpty(ammoRoot.Data.Id))
                {
                    _ragfairCategoryIds.Add(ammoRoot.Data.Id);
                    TraverseFiltered(ammoRoot, mags: false);
                }

                // Добавляем все совместимые патроны и пачки патронов из ItemTemplates (включая те, что не попали в ветку ammoRoot)
                var facAmmo = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                int boxTplSeen = 0;
                int boxCalResolved = 0;
                int boxCalMatched = 0;
                if (facAmmo?.ItemTemplates != null)
                {
                    foreach (var kvp in facAmmo.ItemTemplates)
                    {
                        string? matchCaliber = null;
                        if (kvp.Value is AmmoTemplate at && !at.QuestItem)
                            matchCaliber = NormalizeCaliber(at.Caliber);
                        else if (kvp.Key != "543be5cb4bdc2deb348b4568" &&
                                 (kvp.Value is AmmoBoxTemplate || (kvp.Value.Name != null &&
                                  kvp.Value.Name.IndexOf("ammo_box", StringComparison.OrdinalIgnoreCase) >= 0)) && !kvp.Value.QuestItem)
                        {
                            boxTplSeen++;
                            matchCaliber = NormalizeCaliber(GetAmmoBoxTemplateCaliber(facAmmo, kvp.Key, kvp.Value));
                            if (!string.IsNullOrEmpty(matchCaliber)) boxCalResolved++;
                        }
                        if (!string.IsNullOrEmpty(matchCaliber) && calibers.Contains(matchCaliber))
                        {
                            if (kvp.Value is AmmoBoxTemplate || (kvp.Value.Name != null && kvp.Value.Name.IndexOf("ammo_box", StringComparison.OrdinalIgnoreCase) >= 0))
                                boxCalMatched++;
                            var hn = hb[kvp.Key];
                            if (hn?.Parent?.Data != null && !string.IsNullOrEmpty(hn.Parent.Data.Id))
                                _ragfairCategoryIds.Add(hn.Parent.Data.Id);
                            if (seen.Add(kvp.Key))
                                _orderedTemplates.Add(kvp.Key);
                        }
                    }
                }
                FastMenuPlugin.Log.LogInfo($"[FastMenu] AmmoMags boxes: calibers=[{string.Join(",", calibers)}] seen={boxTplSeen} resolved={boxCalResolved} matched={boxCalMatched} orderedTotal={_orderedTemplates.Count}");
            }

            // Все гранаты (осколочные сначала, затем светошумовые/дымовые)
            var itemFactory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (itemFactory?.ItemTemplates != null)
            {
                var grenades = new List<(string id, int order, string name)>();
                foreach (var kvp in itemFactory.ItemTemplates)
                {
                    if (kvp.Value is ThrowWeapTemplate tw && !tw.QuestItem)
                    {
                        var hNode = hb[kvp.Key];
                        if (hNode == null) continue;
                        if (hNode.Parent?.Data != null && !string.IsNullOrEmpty(hNode.Parent.Data.Id))
                            _ragfairCategoryIds.Add(hNode.Parent.Data.Id);

                        string tStr = tw.ThrowType.ToString().ToLowerInvariant();
                        int order = tStr.Contains("frag") ? 0 : (tStr.Contains("smoke") ? 2 : 1);
                        grenades.Add((kvp.Key, order, tw.ShortNameLocalizationKey ?? kvp.Key));
                    }
                }
                foreach (var g in grenades.OrderBy(x => x.order).ThenBy(x => x.name, StringComparer.OrdinalIgnoreCase))
                {
                    if (seen.Add(g.id))
                        _orderedTemplates.Add(g.id);
                }
            }
        }

        private static int GetMedMarketTier(MedVariant v)
        {
            if (string.Equals(v.Trader?.Id, RefTraderId, StringComparison.OrdinalIgnoreCase) || v.PriceSuffix == "GP")
                return 2;
            if (v.RagfairOffer != null)
                return 1;
            return 0;
        }

        private bool MatchesQualityFilters(Item? it)
        {
            if (it == null) return false;
            if (_requireWorkingWeapon && it is Weapon w)
            {
                try
                {
                    if (w.MissingVitalParts != null && w.MissingVitalParts.Any())
                        return false;
                }
                catch { }
            }
            if (_requireFull100)
            {
                var rep = it.GetItemComponent<RepairableComponent>();
                if (rep != null && rep.MaxDurability > 0f && rep.Durability < rep.MaxDurability * 0.99f)
                    return false;
                var mk = it.GetItemComponent<MedKitComponent>();
                if (mk != null && mk.MaxHpResource > 0f && mk.HpResource < mk.MaxHpResource - 0.05f)
                    return false;
                var res = it.GetItemComponent<ResourceComponent>();
                if (res != null && res.MaxResource > 0f && res.Value < res.MaxResource - 0.05f)
                    return false;
                var fd = it.GetItemComponent<FoodDrinkComponent>();
                if (fd != null && fd.MaxResource > 0f && fd.HpPercent < fd.MaxResource - 0.05f)
                    return false;
                var key = it.GetItemComponent<KeyComponent>();
                if (key?.Template != null && key.Template.MaximumNumberOfUsage > 0 && key.NumberOfUsages > 0)
                    return false;
            }
            return true;
        }

        private void LoadOrderedSlotTemplates()
        {
            _orderedTemplates.Clear();
            _ragfairCategoryIds.Clear();
            if (!string.IsNullOrEmpty(_customSlotTitle) && _targetSlot?.Filters != null)
            {
                var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
                var fac = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                var addedCats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in _targetSlot.Filters)
                {
                    if (f?.Filter == null) continue;
                    foreach (var fid in f.Filter)
                    {
                        string idStr = fid.ToString();
                        if (hb?.StructuredItems != null && hb.StructuredItems.TryGetValue(idStr, out var node) && node != null)
                        {
                            string cat = !string.IsNullOrEmpty(node.Data?.ParentId) ? node.Data.ParentId : idStr;
                            if (addedCats.Add(cat)) _ragfairCategoryIds.Add(cat);
                        }
                        else if (fac?.ItemTemplates != null && fac.ItemTemplates.TryGetValue(idStr, out _))
                        {
                            if (addedCats.Add(idStr)) _ragfairCategoryIds.Add(idStr);
                        }
                    }
                    if (_ragfairCategoryIds.Count >= 12) break;
                }
                if (_ragfairCategoryIds.Count > 0) return;
            }
            string catId = GetCategoryForSlot(_slotType);
            if (!string.IsNullOrEmpty(catId))
                _ragfairCategoryIds.Add(catId);
        }

        private static int GetPenetrationClass(int pen)
        {
            if (pen >= 60) return 6;
            if (pen >= 50) return 5;
            if (pen >= 40) return 4;
            if (pen >= 30) return 3;
            if (pen >= 20) return 2;
            if (pen >= 10) return 1;
            return 0;
        }

        private static int GetAmmoPenetrationClass(Ammo am) => GetPenetrationClass(am.PenetrationPower);

        private static int GetAmmoBoxPenetrationClass(AmmoBox ab)
        {
            if (ab.Cartridges?.Items?.FirstOrDefault() is Ammo boxAm)
                return GetPenetrationClass(boxAm.PenetrationPower);
            var innerTpl = ab.Cartridges?.Filters?.FirstOrDefault()?.Filter?.FirstOrDefault();
            if (innerTpl.HasValue)
            {
                var fac = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                if (fac?.ItemTemplates != null && fac.ItemTemplates.TryGetValue(innerTpl.Value, out var itTpl) && itTpl is AmmoTemplate at)
                    return GetPenetrationClass(at.PenetrationPower);
            }
            return 0;
        }

        private static int GetItemArmorClass(Item item) => FastMenuWidgets.GetEffectiveArmorClass(item);

        private bool MatchesClassFilter(Item item)
        {
            if (_classFilter == 0) return true;
            if (_mode == WindowMode.AmmoMags)
            {
                if (item is Ammo am) return GetAmmoPenetrationClass(am) == _classFilter;
                if (item is AmmoBox ab) return GetAmmoBoxPenetrationClass(ab) == _classFilter;
                return false;
            }
            if (_mode == WindowMode.Slot && SupportsClassFilter())
                return GetItemArmorClass(item) == _classFilter;
            return true;
        }

        private static string FormatUses(Item it)
        {
            var mk = it.GetItemComponent<MedKitComponent>();
            if (mk != null) return $"{mk.HpResource:0}/{mk.MaxHpResource:0}";
            var res = it.GetItemComponent<ResourceComponent>();
            if (res != null && res.MaxResource > 0f) return $"{res.Value:0}/{res.MaxResource:0}";
            if (it is Magazine mg) return $"{mg.Count}/{mg.MaxCount}";
            if (it is Ammo am) return $"{am.StackObjectsCount}/{am.StackMaxSize}";
            if (it is AmmoBox ab) return $"{ab.Count}/{ab.MaxCount}";
            return "";
        }

        private void RebuildVariants(bool includeRagfair, Dictionary<string, List<MedVariant>>? ragfairCache = null)
        {
            _variantsByTpl.Clear();
            var stash = _invController?.Inventory?.Stash;
            var stashItems = stash?.GetAllItems().Where(i => i != null && i != stash).ToList() ?? new List<Item>();
            var traders = GetAllTraders();

            if (_mode == WindowMode.Slot && _targetSlot != null)
            {
                _orderedTemplates.Clear();
                var byTpl = new Dictionary<string, List<MedVariant>>();

                // 1. Stash items matching the slot
                foreach (var stItem in stashItems.Where(i => _targetSlot.CanAccept(i) && MatchesQualityFilters(i))
                    .OrderByDescending(i => i.GetItemComponent<RepairableComponent>()?.Durability ?? 1f))
                {
                    if (!byTpl.TryGetValue(stItem.StringTemplateId, out var list))
                    {
                        list = new List<MedVariant>();
                        byTpl[stItem.StringTemplateId] = list;
                    }
                    list.Add(new MedVariant
                    {
                        Item = stItem,
                        IsStash = true,
                        Price = 0,
                        SellerLabel = Loc.T("В схроне", "In stash")
                    });
                }
                foreach (var kv in byTpl)
                {
                    int cnt = kv.Value.Count;
                    foreach (var v in kv.Value)
                    {
                        v.StashCount = cnt;
                        v.SellerLabel = Loc.T($"В схроне: {cnt} шт.", $"In stash: {cnt} pcs");
                    }
                }

                // 2. All traders (including Fence / Скупщик & Ref / Реф)
                var marketByTpl = new Dictionary<string, List<MedVariant>>();
                foreach (var tr in traders)
                {
                    if (tr.CurrentAssortment == null) continue;
                    var assort = tr.CurrentAssortment;
                    var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    if (grid == null) continue;
                    bool isFence = string.Equals(tr.Id, "579dc571d53a0658a154fbec", StringComparison.OrdinalIgnoreCase);

                    foreach (var kv in grid.ItemCollection)
                    {
                        var it = kv.Key;
                        if (it == null || !_targetSlot.CanAccept(it) || !MatchesQualityFilters(it)) continue;
                        if (!it.UnlimitedCount && it.StackObjectsCount <= 0) continue;
                        if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent >= it.BuyRestrictionMax) continue;
                        if (!isFence)
                        {
                            int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                            if (reqLl > tr.LoyaltyLevel) continue;
                        }
                        var reqs = assort.GetSchemeForItem(it);
                        if (reqs == null || reqs.Count == 0 || reqs[0].Count != 1) continue;
                        string curTpl = reqs[0][0]._tpl;
                        if (curTpl != "5449016a4bdc2d6f028b456f" &&
                            curTpl != "5696686a4bdc2da3298b456a" &&
                            curTpl != "569668774bdc2da2298b4568" &&
                            curTpl != GpCoinTplId) continue;

                        double mult = curTpl == "5696686a4bdc2da3298b456a" ? 150.0
                                    : curTpl == "569668774bdc2da2298b4568" ? 165.0 : 1.0;
                        long price = (long)Math.Ceiling((double)reqs[0][0].count);
                        long sortRub = (long)Math.Ceiling(reqs[0][0].count * mult);
                        if (curTpl == GpCoinTplId)
                        {
                            int gpInStash = stashItems.Where(i => i != null && i.StringTemplateId == GpCoinTplId).Sum(i => Math.Max(1, i.StackObjectsCount));
                            if (gpInStash < price) continue;
                        }
                        string suffix = curTpl == "5696686a4bdc2da3298b456a" ? "$"
                                      : curTpl == "569668774bdc2da2298b4568" ? "€"
                                      : curTpl == GpCoinTplId ? "GP" : "₽";

                        if (!marketByTpl.TryGetValue(it.StringTemplateId, out var mList))
                        {
                            mList = new List<MedVariant>();
                            marketByTpl[it.StringTemplateId] = mList;
                        }
                        mList.Add(new MedVariant
                        {
                            Item = it,
                            IsStash = false,
                            Price = price,
                            SortRubPrice = sortRub,
                            PriceSuffix = suffix,
                            Trader = tr,
                            SellerLabel = Loc.TraderName(tr)
                        });
                    }
                }

                // 3. Ragfair offers matching the slot
                if (includeRagfair && ragfairCache != null)
                {
                    foreach (var kv in ragfairCache)
                    {
                        foreach (var rf in kv.Value)
                        {
                            if (rf.Item == null || !_targetSlot.CanAccept(rf.Item) || !MatchesQualityFilters(rf.Item)) continue;
                            if (!marketByTpl.TryGetValue(kv.Key, out var mList))
                            {
                                mList = new List<MedVariant>();
                                marketByTpl[kv.Key] = mList;
                            }
                            mList.Add(rf);
                        }
                    }
                }

                foreach (var kv in marketByTpl)
                {
                    if (!byTpl.TryGetValue(kv.Key, out var list))
                    {
                        list = new List<MedVariant>();
                        byTpl[kv.Key] = list;
                    }
                    foreach (var mo in kv.Value.OrderBy(GetMedMarketTier).ThenBy(m => m.SortRubPrice > 0 ? m.SortRubPrice : m.Price))
                        list.Add(mo);
                }

                // Keep existing items in place and append newly discovered offers strictly at the end
                var newlySorted = byTpl
                    .OrderByDescending(k => k.Value.Any(v => v.IsStash))
                    .ThenBy(k => k.Value.Where(v => !v.IsStash).Select(v => GetMedMarketTier(v) * 1000000000L + (v.SortRubPrice > 0 ? v.SortRubPrice : v.Price)).DefaultIfEmpty(0).First())
                    .Select(k => k.Key)
                    .ToList();

                _slotStickyOrder.RemoveAll(k => !byTpl.ContainsKey(k));
                var stickySet = new HashSet<string>(_slotStickyOrder);
                foreach (var k in newlySorted)
                {
                    if (stickySet.Add(k))
                        _slotStickyOrder.Add(k);
                }

                foreach (var k in _slotStickyOrder)
                {
                    _orderedTemplates.Add(k);
                    _variantsByTpl[k] = byTpl[k];
                }
                return;
            }

            foreach (var tplId in _orderedTemplates)
            {
                var list = new List<MedVariant>();
                var inStash = stashItems.Where(i => i.StringTemplateId == tplId && MatchesQualityFilters(i))
                    .OrderByDescending(i => i.GetItemComponent<MedKitComponent>()?.HpResource ?? i.GetItemComponent<ResourceComponent>()?.Value ?? 1f)
                    .ToList();
                int stCount = inStash.Count;
                foreach (var stItem in inStash)
                {
                    list.Add(new MedVariant
                    {
                        Item = stItem,
                        IsStash = true,
                        StashCount = stCount,
                        Price = 0,
                        SellerLabel = Loc.T($"В схроне: {stCount} шт.", $"In stash: {stCount} pcs")
                    });
                }

                var marketOffers = new List<MedVariant>();
                foreach (var tr in traders)
                {
                    if (tr.CurrentAssortment == null) continue;
                    var assort = tr.CurrentAssortment;
                    var grid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    if (grid == null) continue;
                    bool isFence = string.Equals(tr.Id, "579dc571d53a0658a154fbec", StringComparison.OrdinalIgnoreCase);

                    foreach (var kv in grid.ItemCollection)
                    {
                        var it = kv.Key;
                        if (it == null || it.StringTemplateId != tplId) continue;
                        if (!it.UnlimitedCount && it.StackObjectsCount <= 0) continue;
                        if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent >= it.BuyRestrictionMax) continue;
                        if (!isFence)
                        {
                            int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                            if (reqLl > tr.LoyaltyLevel) continue;
                        }
                        var reqs = assort.GetSchemeForItem(it);
                        if (reqs == null || reqs.Count == 0 || reqs[0].Count != 1) continue;
                        string curTpl = reqs[0][0]._tpl;
                        if (curTpl != "5449016a4bdc2d6f028b456f" &&
                            curTpl != "5696686a4bdc2da3298b456a" &&
                            curTpl != "569668774bdc2da2298b4568" &&
                            curTpl != GpCoinTplId) continue;
                        double mult = curTpl == "5696686a4bdc2da3298b456a" ? 150.0
                                    : curTpl == "569668774bdc2da2298b4568" ? 165.0 : 1.0;
                        long price = (long)Math.Ceiling((double)reqs[0][0].count);
                        long sortRub = (long)Math.Ceiling(reqs[0][0].count * mult);
                        if (curTpl == GpCoinTplId)
                        {
                            int gpInStash = stashItems.Where(i => i != null && i.StringTemplateId == GpCoinTplId).Sum(i => Math.Max(1, i.StackObjectsCount));
                            if (gpInStash < price) continue;
                        }
                        string suffix = curTpl == "5696686a4bdc2da3298b456a" ? "$"
                                      : curTpl == "569668774bdc2da2298b4568" ? "€"
                                      : curTpl == GpCoinTplId ? "GP" : "₽";
                        marketOffers.Add(new MedVariant
                        {
                            Item = it,
                            IsStash = false,
                            Price = price,
                            SortRubPrice = sortRub,
                            PriceSuffix = suffix,
                            Trader = tr,
                            SellerLabel = Loc.TraderName(tr)
                        });
                    }
                }

                if (includeRagfair && ragfairCache != null && ragfairCache.TryGetValue(tplId, out var rfList))
                    marketOffers.AddRange(rfList);

                int rfAdded = 0;
                foreach (var mo in marketOffers.OrderBy(m => m.PriceSuffix == "GP" ? 1 : 0).ThenBy(m => m.SortRubPrice > 0 ? m.SortRubPrice : m.Price))
                {
                    if (mo.RagfairOffer != null && mo.Trader == null && rfAdded >= 1) continue;
                    if (mo.RagfairOffer != null && mo.Trader == null) rfAdded++;
                    list.Add(mo);
                }

                if (list.Count > 0)
                    _variantsByTpl[tplId] = list;
            }
        }

        private async void LoadRagfairOffersAsync(bool forceReload = false)
        {
            if (_ragfairLoaded && !forceReload) return;
            _ragfairLoaded = true;
            int mySeq = ++_loadSeq;

            var traders = GetAllTraders();
            foreach (var tr in traders)
            {
                if (tr.CurrentAssortment != null) continue;
                try { await tr.RefreshAssortment(true, false); } catch { }
            }

            if (this == null || gameObject == null || mySeq != _loadSeq) return;
            RebuildVariants(includeRagfair: false);
            Render();

            var session = CustomDragState.EftSession;
            int playerLv = session?.Profile?.Info?.Level ?? 1;
            int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            int minCond = (_mode == WindowMode.Slot && _requireFull100) ? 100 : 0;
            string cacheKey = $"{_mode}_{_slotType}_{minCond}";

            if (!forceReload && _sharedRagfairCache.TryGetValue(cacheKey, out var cached) &&
                (Time.unscaledTime - cached.LoadedAt) < 90f && cached.Data.Count > 0)
            {
                _ragfairCache = cached.Data;
                RebuildVariants(includeRagfair: true, _ragfairCache);
                Render();
                return;
            }

            var rfCache = new Dictionary<string, List<MedVariant>>();

            if (session?.RagFair != null)
            {

                void AddOfferToCache(EFT.UI.Ragfair.Offer? off)
                {
                    if (off == null || off.Locked || off.NotAvailable || !off.CanBeBought || off.CurrentItemCount <= 0) return;
                    if (!off.OnlyMoney || off.Requirements == null || off.Requirements.Length == 0) return;
                    string reqTpl = off.Requirements[0]?.TemplateId ?? "";
                    if (reqTpl != "5449016a4bdc2d6f028b456f" &&
                        reqTpl != "5696686a4bdc2da3298b456a" &&
                        reqTpl != "569668774bdc2da2298b4568") return;
                    if (off.BuyRestrictionMax > 0 && off.BuyRestrictionCurrent >= off.BuyRestrictionMax) return;

                    bool isTraderOffer = off.MemberType == EMemberCategory.Trader
                        || off.User?.MemberType == EMemberCategory.Trader
                        || off.LoyaltyLevel > 0;
                    if (isTraderOffer)
                    {
                        var tr = traders.FirstOrDefault(t => t.Id == off.User?.Id);
                        if (tr != null && ((tr.Info != null && !tr.Info.Unlocked && !string.Equals(tr.Id, RefTraderId, StringComparison.OrdinalIgnoreCase)) || tr.LoyaltyLevel < off.LoyaltyLevel))
                            return;
                        if (tr == null && off.LoyaltyLevel > 1)
                            return;
                    }
                    else if (playerLv < minLv)
                    {
                        return;
                    }

                    string tpl = off.Item.StringTemplateId;
                    if (!rfCache.TryGetValue(tpl, out var list))
                    {
                        list = new List<MedVariant>();
                        rfCache[tpl] = list;
                    }
                    list.Add(new MedVariant
                    {
                        Item = off.Item,
                        IsStash = false,
                        Price = off.RequirementsCost,
                        RagfairOffer = off,
                        SellerLabel = off.User?.Nickname ?? Loc.Eft("RAG FAIR")
                    });
                }

                var queryTpls = new List<string>();
                if (_mode == WindowMode.Slot && _targetSlot != null)
                {
                    var fac = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                    var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance;
                    var seenTpls = new HashSet<string>();
                    var cats = _ragfairCategoryIds.Count > 0 ? _ragfairCategoryIds.Distinct().ToList() : new List<string>();
                    if (hb != null && cats.Count > 0)
                    {
                        var catIds = new HashSet<string>(cats);
                        var queue = new Queue<string>(cats);
                        while (queue.Count > 0)
                        {
                            string curId = queue.Dequeue();
                            EFT.HandBook.HandbookNode? curNode = null;
                            if (hb.AllNodes == null || !hb.AllNodes.TryGetValue(curId, out curNode))
                                curNode = hb[curId];
                            if (curNode?.Children != null)
                            {
                                foreach (var ch in curNode.Children)
                                {
                                    if (ch?.Data == null) continue;
                                    if (ch.Data.Type == EFT.HandBook.ENodeType.Category && !string.IsNullOrEmpty(ch.Data.Id) && catIds.Add(ch.Data.Id))
                                        queue.Enqueue(ch.Data.Id);
                                    else if (ch.Data.Type == EFT.HandBook.ENodeType.Item)
                                    {
                                        string tplId = ch.Data.Item?.StringTemplateId ?? ch.Data.Id;
                                        if (!string.IsNullOrEmpty(tplId) && seenTpls.Add(tplId))
                                            queryTpls.Add(tplId);
                                    }
                                }
                            }
                        }
                        void ScanHbDict(IDictionary<string, EFT.HandBook.HandbookNode>? dict)
                        {
                            if (dict == null) return;
                            foreach (var kv in dict)
                            {
                                var n = kv.Value;
                                if (n?.Data == null || n.Data.Type != EFT.HandBook.ENodeType.Item) continue;
                                string? pId = n.Data.ParentId ?? n.Parent?.Data?.Id;
                                if (string.IsNullOrEmpty(pId) || !catIds.Contains(pId!)) continue;
                                string tplId = n.Data.Item?.StringTemplateId ?? n.Data.Id;
                                if (!string.IsNullOrEmpty(tplId) && seenTpls.Add(tplId))
                                    queryTpls.Add(tplId);
                            }
                        }
                        ScanHbDict(hb.AllNodes);
                        ScanHbDict(hb.StructuredItems);
                    }
                    if (queryTpls.Count == 0 && fac?.ItemTemplates != null)
                    {
                        foreach (var kv in fac.ItemTemplates)
                        {
                            try
                            {
                                var tpl = kv.Value;
                                if (tpl == null || tpl.QuestItem) continue;
                                var sample = hb?[kv.Key]?.Data?.Item ?? fac.GetPresetItem(kv.Key) ?? fac.CreateItem(MongoID.Generate(), kv.Key, null);
                                if (sample != null && _targetSlot.CanAccept(sample) && seenTpls.Add(kv.Key))
                                    queryTpls.Add(kv.Key);
                            }
                            catch { }
                        }
                    }
                }
                else
                {
                    queryTpls = _orderedTemplates.Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList();
                }

                int pLv = session?.Profile?.Info?.Level ?? 1;
                int rfMinLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
                if (pLv < rfMinLv)
                {
                    FastMenuPlugin.Log.LogInfo($"[FastMenu] QuickBuy skipped RagFair queries (Lv {pLv} < {rfMinLv})");
                    queryTpls.Clear();
                }

                FastMenuPlugin.Log.LogInfo($"[FastMenu] QuickBuy start mode={_mode} slot={_slotType} minCond={minCond} queryTpls={queryTpls.Count}");

                _ragfairCache = rfCache;
                float uiInterval = queryTpls.Count > 60 ? 0.75f : 0.25f;
                float nextUiUpdateAt = Time.unscaledTime + uiInterval;
                int queriedCount = 0;
                int addedSinceRender = 0;
                int consecutiveFailures = 0;
                foreach (var tplId in queryTpls)
                {
                    if (this == null || gameObject == null || mySeq != _loadSeq) return;
                    queriedCount++;
                    try
                    {
                        var res = await session.GetOffers(0, 20, 5, false, 0, 0, 0, 0, 0, minCond, 100, false, true, 0, false,
                            tplId, "", "", new Dictionary<string, int>(), 0, false);
                        if (this == null || gameObject == null || mySeq != _loadSeq) return;
                        if (res.Failed)
                        {
                            consecutiveFailures++;
                            await System.Threading.Tasks.Task.Delay(250);
                            if (consecutiveFailures >= 3) break;
                            continue;
                        }
                        consecutiveFailures = 0;
                        if (res.Succeed && res.Value?.offers != null && res.Value.offers.Length > 0)
                        {
                            int prevCnt = rfCache.Count;
                            foreach (var off in res.Value.offers)
                                AddOfferToCache(off);
                            if (rfCache.Count > prevCnt)
                                addedSinceRender += (rfCache.Count - prevCnt);
                        }
                    }
                    catch
                    {
                        consecutiveFailures++;
                        if (consecutiveFailures >= 3) break;
                    }

                    if (addedSinceRender > 0 && (addedSinceRender >= 15 || Time.unscaledTime >= nextUiUpdateAt))
                    {
                        addedSinceRender = 0;
                        nextUiUpdateAt = Time.unscaledTime + uiInterval;
                        RebuildVariants(includeRagfair: true, _ragfairCache);
                        Render();
                    }
                }
                if (rfCache.Count > 0)
                    _sharedRagfairCache[cacheKey] = (Time.unscaledTime, rfCache);
                FastMenuPlugin.Log.LogInfo($"[FastMenu] QuickBuy mode={_mode} slot={_slotType} minCond={minCond} queried={queriedCount} foundTpls={rfCache.Count}");
            }

            if (this == null || gameObject == null || mySeq != _loadSeq) return;
            _ragfairCache = rfCache;
            RebuildVariants(includeRagfair: true, _ragfairCache);
            Render();
        }

        private async System.Threading.Tasks.Task RefreshCheapestRagfairVariantAsync(string tplId, int currentIdx)
        {
            var session = CustomDragState.EftSession;
            var traders = GetAllTraders();
            int playerLv = session?.Profile?.Info?.Level ?? 1;
            int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;

            if (_variantsByTpl.TryGetValue(tplId, out var existing) && existing.Count > 1 && currentIdx + 1 < existing.Count)
            {
                _variantIndex[tplId] = currentIdx + 1;
                Render();
                return;
            }

            int minCond = (_mode == WindowMode.Slot && _requireFull100) ? 100 : 0;
            if (session?.RagFair == null) return;
            try
            {
                var res = await session.GetOffers(0, 60, 5, false, 0, 0, 0, 0, 0, minCond, 100, false, true, 0, false,
                    tplId, "", "", new Dictionary<string, int>(), 0, false);
                if (this == null || gameObject == null) return;
                if (res.Succeed && res.Value?.offers != null)
                {
                    var valid = new List<MedVariant>();
                    foreach (var off in res.Value.offers)
                    {
                        if (off == null || off.Locked || off.NotAvailable || !off.CanBeBought || off.CurrentItemCount <= 0) continue;
                        if (off.Item?.StringTemplateId != tplId) continue;
                        if (!off.OnlyMoney || off.Requirements == null || off.Requirements.Length == 0) continue;
                        string reqTpl = off.Requirements[0]?.TemplateId ?? "";
                        if (reqTpl != "5449016a4bdc2d6f028b456f" &&
                            reqTpl != "5696686a4bdc2da3298b456a" &&
                            reqTpl != "569668774bdc2da2298b4568") continue;
                        if (off.BuyRestrictionMax > 0 && off.BuyRestrictionCurrent >= off.BuyRestrictionMax) continue;

                        bool isTraderOffer = off.MemberType == EMemberCategory.Trader
                        || off.User?.MemberType == EMemberCategory.Trader
                        || off.LoyaltyLevel > 0;
                        if (isTraderOffer)
                        {
                            var tr = traders.FirstOrDefault(t => t.Id == off.User?.Id);
                            if (tr != null && ((tr.Info != null && !tr.Info.Unlocked && !string.Equals(tr.Id, RefTraderId, StringComparison.OrdinalIgnoreCase)) || tr.LoyaltyLevel < off.LoyaltyLevel))
                                continue;
                            if (tr == null && off.LoyaltyLevel > 1)
                                continue;
                        }
                        else if (playerLv < minLv)
                        {
                            continue;
                        }

                        valid.Add(new MedVariant
                        {
                            Item = off.Item,
                            IsStash = false,
                            Price = off.RequirementsCost,
                            RagfairOffer = off,
                            SellerLabel = off.User?.Nickname ?? Loc.Eft("RAG FAIR")
                        });
                    }

                    if (!_variantsByTpl.TryGetValue(tplId, out var list))
                    {
                        list = new List<MedVariant>();
                        _variantsByTpl[tplId] = list;
                    }
                    long curPrice = (currentIdx >= 0 && currentIdx < list.Count)
                        ? (list[currentIdx].SortRubPrice > 0 ? list[currentIdx].SortRubPrice : list[currentIdx].Price)
                        : 0;

                    var unseen = valid
                        .Where(c => !list.Any(v => v.RagfairOffer?.Id == c.RagfairOffer?.Id))
                        .OrderBy(v => v.SortRubPrice > 0 ? v.SortRubPrice : v.Price)
                        .ToList();

                    var nextHigher = unseen.FirstOrDefault(v =>
                        (v.SortRubPrice > 0 ? v.SortRubPrice : v.Price) > curPrice)
                        ?? unseen.FirstOrDefault(v =>
                        (v.SortRubPrice > 0 ? v.SortRubPrice : v.Price) >= curPrice);

                    if (nextHigher != null)
                    {
                        list.Add(nextHigher);
                        _variantIndex[tplId] = list.Count - 1;
                        Render();
                        return;
                    }
                    _ragfairExhausted.Add(tplId);
                    Render();
                }
            }
            catch { }
        }

        private void Render()
        {
            for (int i = _gridHost.childCount - 1; i >= 0; i--)
                Destroy(_gridHost.GetChild(i).gameObject);

            if (_mode == WindowMode.Slot && _showOwnBuilds)
            {
                RenderWeaponBuilds();
                return;
            }

            if (_workingWepBtn != null)
                _workingWepBtn.gameObject.SetActive(SupportsWeaponBuilds());
            if (_full100Btn != null)
            {
                bool show100 = (_mode == WindowMode.Slot && (_slotType == EquipmentSlot.ArmorVest || _slotType == EquipmentSlot.TacticalVest)) ||
                    _variantsByTpl.Values.Any(list => list != null && list.Any(v => v.Item != null && (
                        v.Item.GetItemComponent<RepairableComponent>() != null ||
                        v.Item.GetItemComponent<ArmorComponent>() != null ||
                        v.Item.GetItemComponent<MedKitComponent>() != null ||
                        v.Item.GetItemComponent<ResourceComponent>() != null ||
                        v.Item.GetItemComponent<FoodDrinkComponent>() != null ||
                        (v.Item is CompoundItem ci && ci.AllSlots.Any(sl => sl?.ContainedItem != null &&
                            (sl.ContainedItem.GetItemComponent<RepairableComponent>() != null ||
                             sl.ContainedItem.GetItemComponent<ArmorComponent>() != null))))));
                _full100Btn.gameObject.SetActive(show100);
                var rt = _full100Btn.GetComponent<RectTransform>();
                if (rt != null)
                {
                    bool showW = SupportsWeaponBuilds();
                    rt.anchorMin = new Vector2(showW ? 0.66f : 0.82f, 0.14f);
                    rt.anchorMax = new Vector2(showW ? 0.75f : 0.92f, 0.86f);
                }
            }

            var reqMeds = _mode == WindowMode.Medicine ? GetRequiredMedTemplates(_profile, false) : new List<string>();
            var reqGrenades = _mode == WindowMode.AmmoMags ? GetRequiredGrenadeTemplates(_profile) : new List<string>();
            const float cellW = 136f;
            const float cellH = 128f;
            const float gap = 6f;

            // Обязательные предметы (с жёлтой рамочкой) никогда не исчезают из списка, даже если их нет в схроне/продаже
            var itemFactory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (itemFactory != null)
            {
                IEnumerable<string> reqList = _mode == WindowMode.Medicine ? reqMeds : (_mode == WindowMode.AmmoMags ? reqGrenades : Array.Empty<string>());
                foreach (var rTpl in reqList)
                {
                    if (string.IsNullOrEmpty(rTpl)) continue;
                    if (!_variantsByTpl.TryGetValue(rTpl, out var rVars) || rVars.Count == 0)
                    {
                        var dummy = itemFactory.CreateItem(MongoID.Generate(), rTpl, null);
                        if (dummy != null)
                        {
                            _variantsByTpl[rTpl] = new List<MedVariant>
                            {
                                new MedVariant
                                {
                                    Item = dummy,
                                    IsStash = false,
                                    Price = 0,
                                    SellerLabel = Loc.T("Нет такого предмета", "No such item"),
                                    IsUnavailable = true
                                }
                            };
                            if (!_orderedTemplates.Contains(rTpl))
                                _orderedTemplates.Add(rTpl);
                        }
                    }
                }
            }

            var visibleTpls = new List<string>();
            foreach (var tplId in _orderedTemplates)
            {
                if (!_variantsByTpl.TryGetValue(tplId, out var variants) || variants.Count == 0) continue;
                bool keepAsRequired = (_mode == WindowMode.Medicine && reqMeds.Contains(tplId))
                                   || (_mode == WindowMode.AmmoMags && variants[0].Item is ThrowWeap && reqGrenades.Contains(tplId));
                if (variants[0].IsUnavailable && !keepAsRequired) continue;
                if (!MatchesClassFilter(variants[0].Item)) continue;
                visibleTpls.Add(tplId);
            }

            int totalCards = visibleTpls.Count;
            var winRtCur = GetComponent<RectTransform>();
            Vector2 csCur = FastMenuWidgets.GetCanvasScreenSize(winRtCur);
            int maxScreenCols = Math.Max(2, Mathf.FloorToInt((csCur.x * 0.88f - 42f) / (cellW + gap)));
            int cols = _userResized && winRtCur != null
                ? Math.Max(2, Mathf.FloorToInt((winRtCur.sizeDelta.x - 32f) / (cellW + gap)))
                : Math.Min(5, maxScreenCols);

            int idx = 0;
            foreach (var tplId in visibleTpls)
            {
                var variants = _variantsByTpl[tplId];
                int vIdx = _variantIndex.TryGetValue(tplId, out int curIdx) ? Math.Clamp(curIdx, 0, variants.Count - 1) : 0;
                _variantIndex[tplId] = vIdx;
                var v = variants[vIdx];

                int col = idx % cols;
                int row = idx / cols;
                idx++;

                bool isGrenadeCard = _mode == WindowMode.AmmoMags && v.Item is ThrowWeap;
                bool isReq = (_mode == WindowMode.Medicine && reqMeds.Contains(tplId))
                          || (isGrenadeCard && reqGrenades.Contains(tplId));
                Color borderCol = isReq ? new Color(0.95f, 0.80f, 0.22f, 1f) : FastMenuWidgets.BorderOlive;
                var card = FastMenuWidgets.CreatePanel($"Med_{tplId}", _gridHost,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    isReq ? new Color(0.14f, 0.13f, 0.08f, 0.98f) : new Color(0.085f, 0.092f, 0.105f, 0.98f), borderCol);
                var cardOutline = card.GetComponent<Outline>();
                if (cardOutline != null && isReq) cardOutline.effectDistance = new Vector2(2f, -2f);
                var crt = card.GetComponent<RectTransform>();
                crt.pivot = new Vector2(0f, 1f);
                crt.anchoredPosition = new Vector2(col * (cellW + gap), -row * (cellH + gap));
                crt.sizeDelta = new Vector2(cellW, cellH);

                var iconGo = FastMenuWidgets.CreateRect("Icon", card.transform,
                    new Vector2(0.18f, 0.34f), new Vector2(0.82f, 0.82f), Color.white);
                var img = iconGo.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                CustomDragState.BindItemIcon(img, v.Item);
                if (_invController != null && !_invController.Examined(v.Item))
                    img.color = new Color(0.05f, 0.05f, 0.05f, 0.92f);

                var cardHover = card.AddComponent<RagfairOfferHover>();
                cardHover.Item = v.Item;
                cardHover.Offer = v.RagfairOffer;
                cardHover.CanvasRoot = transform.root;
                cardHover.Font = _font;
                cardHover.DisableContextMenu = true;
                if (v.RagfairOffer == null && !string.IsNullOrEmpty(v.SellerLabel))
                    cardHover.ExtraText = v.SellerLabel;

                bool showReqQtyBox = _mode == WindowMode.Medicine || isGrenadeCard;
                FastMenuWidgets.CreateText(card.transform, _font, Loc.ItemShortName(v.Item), 12f,
                    new Vector2(0.03f, 0.80f), new Vector2(showReqQtyBox ? 0.50f : 0.84f, 0.98f),
                    TextAlignmentOptions.MidlineLeft, isReq ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige);

                if (showReqQtyBox)
                {
                    int curQty = isGrenadeCard
                        ? GetGrenadeRequiredQty(_profile, tplId)
                        : GetItemRequiredQty(_profile, tplId, false);
                    string capQtyTpl = tplId;
                    bool capIsGren = isGrenadeCard;
                    TextMeshProUGUI? qtyValTxt = null;

                    var minusBtn = FastMenuWidgets.CreateButton(card.transform, _font, "◄", 12f,
                        FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                        {
                            int cur = capIsGren ? GetGrenadeRequiredQty(_profile, capQtyTpl) : GetItemRequiredQty(_profile, capQtyTpl, false);
                            int next = Math.Max(1, cur - 1);
                            if (capIsGren) SetGrenadeRequiredQty(_profile, capQtyTpl, next);
                            else SetItemRequiredQty(_profile, capQtyTpl, next, false);
                            if (qtyValTxt != null) qtyValTxt.text = next.ToString();
                            _onChanged?.Invoke();
                        });
                    var mbrt = minusBtn.GetComponent<RectTransform>();
                    mbrt.anchorMin = new Vector2(0.51f, 0.81f);
                    mbrt.anchorMax = new Vector2(0.63f, 0.97f);
                    mbrt.offsetMin = Vector2.zero;
                    mbrt.offsetMax = Vector2.zero;

                    qtyValTxt = FastMenuWidgets.CreateText(card.transform, _font, curQty.ToString(), 12f,
                        new Vector2(0.63f, 0.81f), new Vector2(0.73f, 0.97f),
                        TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

                    var plusBtn = FastMenuWidgets.CreateButton(card.transform, _font, "►", 12f,
                        FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                        {
                            int cur = capIsGren ? GetGrenadeRequiredQty(_profile, capQtyTpl) : GetItemRequiredQty(_profile, capQtyTpl, false);
                            int next = Math.Min(99, cur + 1);
                            if (capIsGren) SetGrenadeRequiredQty(_profile, capQtyTpl, next);
                            else SetItemRequiredQty(_profile, capQtyTpl, next, false);
                            if (qtyValTxt != null) qtyValTxt.text = next.ToString();
                            _onChanged?.Invoke();
                        });
                    var pbrt = plusBtn.GetComponent<RectTransform>();
                    pbrt.anchorMin = new Vector2(0.73f, 0.81f);
                    pbrt.anchorMax = new Vector2(0.85f, 0.97f);
                    pbrt.offsetMin = Vector2.zero;
                    pbrt.offsetMax = Vector2.zero;

                    string qtyTip = isGrenadeCard
                        ? Loc.T(
                            "<color=#E0C060>Требуемое количество гранат</color>\n" +
                            "Стрелки задают, сколько таких гранат должно быть при себе.\n" +
                            "• <color=#E0C060>ПКМ по карточке</color> — выделить или снять жёлтую рамку.\n" +
                            "• При нажатии на <color=#E05050>«МАЛО: ГРАНАТЫ»</color> или <color=#7CC850>«Быстрый сбор»</color> мод автоматически возьмёт из схрона или купит все гранаты в жёлтой рамке в указанном количестве.",
                            "<color=#E0C060>Required Grenades Quantity</color>\n" +
                            "Use these arrows to set how many of this grenade you want to carry.\n" +
                            "• <color=#E0C060>RMB on card</color> — toggle the yellow border.\n" +
                            "• Clicking <color=#E05050>\"LOW: GRENADES\"</color> or <color=#7CC850>\"Quick Gather\"</color> automatically takes from stash or buys all yellow-bordered grenades in the specified quantity.")
                        : Loc.T(
                            "<color=#E0C060>Требуемое количество медицины</color>\n" +
                            "Стрелки задают, сколько штук этого предмета должно быть при себе.\n" +
                            "• <color=#E0C060>ПКМ по карточке</color> — выделить или снять жёлтую рамку.\n" +
                            "• При нажатии на <color=#E05050>«НЕТ МЕДИЦИНЫ»</color> или <color=#7CC850>«Быстрый сбор»</color> мод автоматически возьмёт из схрона или купит все предметы в жёлтой рамке в указанном количестве.",
                            "<color=#E0C060>Required Medicine Quantity</color>\n" +
                            "Use these arrows to set how many units of this item you want to carry.\n" +
                            "• <color=#E0C060>RMB on card</color> — toggle the yellow border.\n" +
                            "• Clicking <color=#E05050>\"NO MEDS\"</color> or <color=#7CC850>\"Quick Gather\"</color> automatically takes from stash or buys all yellow-bordered items in the specified quantity.");

                    qtyValTxt.raycastTarget = true;
                    foreach (var targetGo in new[] { minusBtn.gameObject, qtyValTxt.gameObject, plusBtn.gameObject })
                    {
                        var qh = targetGo.AddComponent<HideoutReqHover>();
                        qh.CanvasRoot = transform.root;
                        qh.Font = _font;
                        qh.Text = qtyTip;
                        qh.RestoreCardHover = cardHover;
                    }
                }

                var capInspectItem = v.Item;
                var infoBtn = FastMenuWidgets.CreateButton(card.transform, _font, "i", 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        if (capInspectItem == null) return;
                        FastMenuWidgets.HideTooltip();
                        CustomInspectWindow.Open(capInspectItem, transform.root, _font, invController: null);
                    });
                var ibrt = infoBtn.GetComponent<RectTransform>();
                ibrt.anchorMin = new Vector2(0.86f, 0.81f);
                ibrt.anchorMax = new Vector2(0.98f, 0.97f);
                ibrt.offsetMin = Vector2.zero;
                ibrt.offsetMax = Vector2.zero;
                var infoHover = infoBtn.gameObject.AddComponent<HideoutReqHover>();
                infoHover.CanvasRoot = transform.root;
                infoHover.Font = _font;
                infoHover.Text = Loc.T("Информация о предмете", "Item information");
                infoHover.RestoreCardHover = cardHover;

                string usesStr = FormatUses(v.Item);
                if (!string.IsNullOrEmpty(usesStr))
                {
                    FastMenuWidgets.CreateText(card.transform, _font, usesStr, 12f,
                        new Vector2(0.06f, 0.20f), new Vector2(0.94f, 0.34f),
                        TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGreen);
                }

                string durStr = FastMenuWidgets.FormatEquippedDurability(v.Item);
                if (!string.IsNullOrEmpty(durStr))
                {
                    FastMenuWidgets.CreateText(card.transform, _font, durStr, 12f,
                        new Vector2(0.06f, 0.20f), new Vector2(0.94f, 0.34f),
                        TextAlignmentOptions.BottomLeft, FastMenuWidgets.TextGold);
                }

                FastMenuWidgets.AttachArmorClassBadge(card.transform, v.Item, _font);

                string bottomTxt = v.IsUnavailable
                    ? Loc.T("Нет такого предмета", "No such item")
                    : (v.IsStash
                        ? v.SellerLabel
                        : (v.Price > 0 ? $"{v.Price:N0} {v.PriceSuffix} ({v.SellerLabel})" : v.SellerLabel));
                Color bottomCol = v.IsUnavailable
                    ? new Color(0.92f, 0.35f, 0.35f, 1f)
                    : (v.IsStash ? FastMenuWidgets.TextGreen : (v.Price > 0 ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim));
                FastMenuWidgets.CreateText(card.transform, _font, bottomTxt, 12f,
                    new Vector2(0.03f, 0.02f), new Vector2(0.85f, 0.20f),
                    TextAlignmentOptions.Center, bottomCol);

                string capTpl = tplId;
                var rfBtn = FastMenuWidgets.CreateButton(card.transform, _font, "⚖", 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        CloseActive();
                        FastMenuUI.OpenRagfairSearchByTemplate(capTpl);
                    });
                var rfrt = rfBtn.GetComponent<RectTransform>();
                rfrt.anchorMin = new Vector2(0.86f, 0.02f);
                rfrt.anchorMax = new Vector2(0.98f, 0.19f);
                rfrt.offsetMin = Vector2.zero;
                rfrt.offsetMax = Vector2.zero;
                var rfHover = rfBtn.gameObject.AddComponent<HideoutReqHover>();
                rfHover.CanvasRoot = transform.root;
                rfHover.Font = _font;
                rfHover.Text = Loc.T("Найти на Барахолке", "Search on Flea Market");
                var click = card.AddComponent<MedCardClickHandler>();
                Action? rightClickAction = null;
                if (_mode == WindowMode.Medicine)
                {
                    rightClickAction = () =>
                    {
                        ToggleRequiredMed(_profile, capTpl, false);
                        _onChanged?.Invoke();
                        Render();
                    };
                }
                else if (isGrenadeCard)
                {
                    rightClickAction = () =>
                    {
                        ToggleRequiredGrenade(_profile, capTpl);
                        _onChanged?.Invoke();
                        Render();
                    };
                }
                click.OnRightClick = rightClickAction;

                // Покупка/надевание только по центру карточки (иконка), чтобы клик по месту пропавшей стрелки ◄/► не покупал предмет случайно
                var centerBuyGo = FastMenuWidgets.CreateRect("CenterBuyZone", card.transform,
                    new Vector2(0.18f, 0.22f), new Vector2(0.82f, 0.82f), Color.clear);
                var centerClick = centerBuyGo.AddComponent<MedCardClickHandler>();
                centerClick.OnLeftClick = () => { if (!v.IsUnavailable) OnVariantLeftClick(v); };
                centerClick.OnRightClick = rightClickAction;

                if (variants.Count > 1 || _mode == WindowMode.AmmoMags || _mode == WindowMode.Slot)
                {
                    if (vIdx > 0 && variants.Count > 1)
                    {
                        var prevBtn = FastMenuWidgets.CreateButton(card.transform, _font, "◄", 12f,
                            FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                            {
                                _variantIndex[capTpl] = Math.Max(0, vIdx - 1);
                                Render();
                            });
                        var pbrt = prevBtn.GetComponent<RectTransform>();
                        pbrt.anchorMin = new Vector2(0.02f, 0.42f);
                        pbrt.anchorMax = new Vector2(0.16f, 0.72f);
                        pbrt.offsetMin = Vector2.zero;
                        pbrt.offsetMax = Vector2.zero;
                    }

                    bool canGoNext = vIdx + 1 < variants.Count ||
                                     ((_mode == WindowMode.AmmoMags || _mode == WindowMode.Slot) && !_ragfairExhausted.Contains(capTpl));
                    if (canGoNext)
                    {
                        var nextBtn = FastMenuWidgets.CreateButton(card.transform, _font, "►", 12f,
                            FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                            {
                                if (vIdx + 1 < variants.Count)
                                {
                                    _variantIndex[capTpl] = vIdx + 1;
                                    Render();
                                }
                                else if (_mode == WindowMode.AmmoMags || _mode == WindowMode.Slot)
                                {
                                    _ = RefreshCheapestRagfairVariantAsync(capTpl, vIdx);
                                }
                            });
                        var nbrt = nextBtn.GetComponent<RectTransform>();
                        nbrt.anchorMin = new Vector2(0.84f, 0.42f);
                        nbrt.anchorMax = new Vector2(0.98f, 0.72f);
                        nbrt.offsetMin = Vector2.zero;
                        nbrt.offsetMax = Vector2.zero;
                    }
                }
            }

            int totalRows = Math.Max(1, (idx + cols - 1) / cols);
            float contentW = cols * (cellW + gap);
            float contentH = totalRows * (cellH + gap) + 12f;
            _gridHost.sizeDelta = new Vector2(contentW, Math.Max(160f, contentH));

            var winRt = GetComponent<RectTransform>();
            if (winRt != null && !_userResized)
            {
                Vector2 cs = FastMenuWidgets.GetCanvasScreenSize(winRt);
                float extraH = 74f;
                float winW = Mathf.Clamp(contentW + 32f, 440f, cs.x * 0.90f);
                float winH = Mathf.Clamp(contentH + extraH, 240f, cs.y - 32f);
                winRt.sizeDelta = new Vector2(winW, winH);
            }
        }

        private void RenderWeaponBuilds()
        {
            var builds = CustomDragState.EftSession?.WeaponBuildsStorage?.WeaponBuilds?.Values
                .Where(b => b != null && !b.FromPreset && b.Item != null && (_targetSlot == null || _targetSlot.CanAccept(b.Item)))
                .ToList() ?? new List<EFT.UI.Builds.WeaponBuild>();

            const float cellW = 156f;
            const float cellH = 112f;
            const float gap = 6f;
            int cols = 4;
            int idx = 0;
            foreach (var b in builds)
            {
                int col = idx % cols;
                int row = idx / cols;
                idx++;
                var captured = b;
                var card = FastMenuWidgets.CreatePanel($"Build_{captured.Id}", _gridHost,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Color(0.085f, 0.092f, 0.105f, 0.98f), FastMenuWidgets.BorderOlive);
                var crt = card.GetComponent<RectTransform>();
                crt.pivot = new Vector2(0f, 1f);
                crt.anchoredPosition = new Vector2(col * (cellW + gap), -row * (cellH + gap));
                crt.sizeDelta = new Vector2(cellW, cellH);

                var iconGo = FastMenuWidgets.CreateRect("Icon", card.transform,
                    new Vector2(0.08f, 0.28f), new Vector2(0.92f, 0.90f), Color.white);
                var img = iconGo.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                CustomDragState.BindItemIcon(img, captured.Item);

                FastMenuWidgets.CreateText(card.transform, _font, captured.HandbookName ?? captured.Item.LocalizedShortName(), 12f,
                    new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.26f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

                var btn = card.AddComponent<Button>();
                btn.transition = Selectable.Transition.ColorTint;
                btn.onClick.AddListener(() =>
                {
                    var stash = _invController?.Inventory?.Stash;
                    var matching = stash?.Grid?.Items
                        .FirstOrDefault(it => it != null && MatchesBuildRecursive(it, captured.Item));
                    if (matching != null && _targetSlot != null)
                    {
                        _ = EquipVariantFromStashAsync(matching);
                        return;
                    }
                    if (captured.Item is Weapon buildWep)
                    {
                        string bTitle = captured.HandbookName ?? buildWep.LocalizedShortName();
                        Destroy(gameObject);
                        FastMenuUI.OpenWeaponBuildInBuildsTab(buildWep, bTitle);
                    }
                    else
                    {
                        FastMenuUI.ShowBottomRightToast(Loc.T($"Сборка: {captured.HandbookName}", $"Preset: {captured.HandbookName}"));
                    }
                });
            }

            int totalRows = Math.Max(1, (idx + cols - 1) / cols);
            float contentW = cols * (cellW + gap);
            float contentH = totalRows * (cellH + gap) + 12f;
            _gridHost.sizeDelta = new Vector2(contentW, Math.Max(160f, contentH));
            if (builds.Count == 0)
                FastMenuUI.ShowBottomRightToast(Loc.T("Нет подходящих пользовательских сборок для этого слота", "No matching custom presets for this slot"));
        }

        private static bool MatchesBuildRecursive(Item candidate, Item buildTpl)
        {
            if (candidate == null || buildTpl == null) return false;
            if (candidate.StringTemplateId != buildTpl.StringTemplateId) return false;
            if (buildTpl is not CompoundItem btCi || btCi.Slots == null) return true;
            if (candidate is not CompoundItem cCi || cCi.Slots == null) return false;

            foreach (var bSlot in btCi.Slots)
            {
                if (bSlot == null || bSlot.Locked) continue;
                var bMod = bSlot.ContainedItem;
                if (bMod is Ammo) continue;
                var cSlot = cCi.Slots.FirstOrDefault(s => s != null && s.ID == bSlot.ID);
                if (cSlot == null) return false;
                var cMod = cSlot.ContainedItem;
                if (bMod == null && cMod == null) continue;
                if (bMod == null || cMod == null) return false;
                if (!MatchesBuildRecursive(cMod, bMod)) return false;
            }
            return true;
        }

        private async System.Threading.Tasks.Task EquipVariantFromStashAsync(Item item)
        {
            bool ok = await TryEquipToTargetSlotAsync(item);
            if (this == null || gameObject == null) return;
            if (ok)
            {
                CustomDragState.OnRefreshRequested?.Invoke();
                _onChanged?.Invoke();
                Destroy(gameObject);
            }
        }

        private async System.Threading.Tasks.Task<bool> TryEquipToTargetSlotAsync(Item item)
        {
            if (_targetSlot == null || _invController == null || item == null) return false;
            if (_targetSlot.ContainedItem != null && !(await EnsureSlotEmptyToStashAsync()))
                return false;

            var mv = ItemManipulator.Move(item, _targetSlot.CreateItemAddress(), _invController, true);
            if (mv.Succeeded)
            {
                var tx = await _invController.TryRunNetworkTransaction(mv, null);
                if (tx.Succeed) return true;
                if (CustomDragState.EftSession != null)
                    await CustomDragState.EftSession.FlushOperationQueue();
                var mvRetry = ItemManipulator.Move(item, _targetSlot.CreateItemAddress(), _invController, true);
                if (mvRetry.Succeeded)
                {
                    var txRetry = await _invController.TryRunNetworkTransaction(mvRetry, null);
                    return txRetry.Succeed;
                }
            }

            // Если предмет-родитель слота находится в схроне/контейнере и не может расшириться на месте —
            // переносим его на сортировочный стол, устанавливаем деталь и возвращаем в схрон (или оставляем на столе).
            var rootItem = _targetSlot.ParentItem?.GetRootItem() ?? _targetSlot.ParentItem;
            var sortGrid = _invController.Inventory?.SortingTable?.Grid;
            var stash = _invController.Inventory?.Stash;
            var equip = _invController.Inventory?.Equipment;
            if (rootItem != null && sortGrid != null && rootItem != stash && rootItem != equip &&
                rootItem.Parent?.Container is EFT.InventoryLogic.Grid origGrid && origGrid != sortGrid)
            {
                var sortLoc = sortGrid.FindFreeSpace(rootItem);
                if (sortLoc != null)
                {
                    var mvSort = ItemManipulator.Move(rootItem, sortGrid.CreateItemAddress(sortLoc), _invController, true);
                    if (mvSort.Succeeded)
                    {
                        var txSort = await _invController.TryRunNetworkTransaction(mvSort, null);
                        if (txSort.Succeed)
                        {
                            var mvInSort = ItemManipulator.Move(item, _targetSlot.CreateItemAddress(), _invController, true);
                            if (mvInSort.Succeeded)
                            {
                                await _invController.TryRunNetworkTransaction(mvInSort, null);
                                var backGrid = origGrid ?? stash?.Grid;
                                var backLoc = backGrid?.FindFreeSpace(rootItem) ?? stash?.Grid?.FindFreeSpace(rootItem);
                                if (backLoc != null)
                                {
                                    var targetBackGrid = (origGrid != null && origGrid.FindFreeSpace(rootItem) != null) ? origGrid : stash?.Grid;
                                    if (targetBackGrid != null)
                                    {
                                        var mvBack = ItemManipulator.Move(rootItem, targetBackGrid.CreateItemAddress(backLoc), _invController, true);
                                        if (mvBack.Succeeded)
                                            await _invController.TryRunNetworkTransaction(mvBack, null);
                                    }
                                }
                                return true;
                            }
                            else
                            {
                                var revertLoc = origGrid.FindFreeSpace(rootItem);
                                if (revertLoc != null)
                                {
                                    var mvRev = ItemManipulator.Move(rootItem, origGrid.CreateItemAddress(revertLoc), _invController, true);
                                    if (mvRev.Succeeded)
                                        await _invController.TryRunNetworkTransaction(mvRev, null);
                                }
                            }
                        }
                    }
                }
            }
            return false;
        }

        private async System.Threading.Tasks.Task<bool> EnsureSlotEmptyToStashAsync()
        {
            var oldItem = _targetSlot?.ContainedItem;
            if (oldItem == null) return true;
            var stashGrid = _invController?.Inventory?.Stash?.Grid;
            if (stashGrid == null) return false;
            var freeLoc = stashGrid.FindFreeSpace(oldItem);
            if (freeLoc == null)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Нет места в схроне для снятого предмета", "No space in stash for unequipped item"));
                return false;
            }
            var mv = ItemManipulator.Move(oldItem, stashGrid.CreateItemAddress(freeLoc), _invController!, true);
            if (!mv.Succeeded)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Не удалось убрать текущий предмет в схрон", "Failed to move current item to stash"));
                return false;
            }
            var tx = await _invController!.TryRunNetworkTransaction(mv, null);
            if (!tx.Succeed)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Не удалось убрать текущий предмет в схрон", "Failed to move current item to stash"));
                return false;
            }
            return true;
        }

        private bool MoveToGearContainers(Item item)
        {
            var equip = _invController.Inventory?.Equipment;
            if (equip == null) return false;
            var targets = new[]
            {
                equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.SecuredContainer)?.ContainedItem as CompoundItem
            }.Where(c => c != null).Cast<CompoundItem>().ToArray();
            if (targets.Length == 0) return false;

            foreach (var target in targets)
            {
                var res = ItemManipulator.QuickFindAppropriatePlace(item, _invController, new[] { target }, ItemManipulator.EMoveItemOrder.PickUp, true);
                if (res.Succeeded)
                {
                    _ = _invController.TryRunNetworkTransaction(res, null);
                    return true;
                }
            }
            return false;
        }

        private void OnVariantLeftClick(MedVariant v)
        {
            var stash = _invController?.Inventory?.Stash;
            if (stash == null || _invController == null) return;

            if (_mode == WindowMode.Slot && _targetSlot != null)
            {
                if (v.IsStash)
                {
                    _ = EquipVariantFromStashAsync(v.Item);
                    return;
                }

                if (stash.Grid == null) return;
                if (v.Trader == null && v.RagfairOffer == null) return;
                _ = PurchaseVariantAsync(v, 1);
                return;
            }

            // Medicine / AmmoMags: always try taking from stash first!
            var stashMatch = v.IsStash
                ? v.Item
                : stash.GetAllItems().FirstOrDefault(i => i != null && i != stash && i.StringTemplateId == v.Item.StringTemplateId);

            if (stashMatch != null)
            {
                if (v.Item is Ammo)
                {
                    OpenStashAmmoQuantityPopup(v.Item.StringTemplateId, v.Item.LocalizedShortName(), v.Item.StackMaxSize);
                    return;
                }
                if (!MoveToGearContainers(stashMatch))
                    FastMenuUI.ShowBottomRightToast(Loc.T("Нет места в подсумке, карманах, разгрузке или рюкзаке!", "No space in pouch, pockets, rig, or backpack!"));
                else
                {
                    CustomDragState.OnRefreshRequested?.Invoke();
                    _onChanged?.Invoke();
                    RebuildVariants(includeRagfair: _ragfairLoaded, _ragfairCache);
                    Render();
                }
                return;
            }

            if (stash.Grid == null) return;
            if (v.Trader == null && v.RagfairOffer == null) return;

            if (v.Item is Ammo && v.Item.StackMaxSize > 1)
            {
                OpenAmmoQuantityPopup(v);
                return;
            }

            _ = PurchaseVariantAsync(v, 1);
        }

        private int GetRecommendedAmmoNeed(string tplId, int stackMax)
        {
            int targetTotal = GetRequiredAmmoCount(_profile);
            var equip = _invController?.Inventory?.Equipment;
            int alreadyHave = 0;
            if (equip != null)
            {
                foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer })
                {
                    if (equip.GetSlot(st)?.ContainedItem is CompoundItem c)
                    {
                        alreadyHave += c.GetAllItems().Where(i => i != null && i.StringTemplateId == tplId)
                            .Sum(i => i.StackObjectsCount);
                    }
                }
            }
            int diff = targetTotal - alreadyHave;
            return diff > 0 ? diff : Math.Max(1, stackMax);
        }

        private void OpenAmmoQuantityPopup(MedVariant v)
        {
            var old = transform.Find("AmmoQtyPopup");
            if (old != null) Destroy(old.gameObject);

            int maxQty = 60;
            if (v.Trader != null)
            {
                int stock = v.Item.UnlimitedCount ? Math.Max(v.Item.StackMaxSize * 10, 600) : Math.Max(1, v.Item.StackObjectsCount);
                if (v.Item.BuyRestrictionMax > 0)
                    stock = Math.Min(stock, Math.Max(1, v.Item.BuyRestrictionMax - v.Item.BuyRestrictionCurrent));
                maxQty = Math.Max(1, stock);
            }
            else if (v.RagfairOffer != null)
            {
                int stock = Math.Max(1, v.RagfairOffer.CurrentItemCount);
                if (v.RagfairOffer.BuyRestrictionMax > 0)
                    stock = Math.Min(stock, Math.Max(1, v.RagfairOffer.BuyRestrictionMax - v.RagfairOffer.BuyRestrictionCurrent));
                maxQty = Math.Max(1, stock);
            }

            int recQty = _mode == WindowMode.AmmoMags
                ? GetRecommendedAmmoNeed(v.Item.StringTemplateId, v.Item.StackMaxSize)
                : Math.Max(1, v.Item.StackMaxSize);
            int initQty = Math.Min(maxQty, Math.Max(1, recQty));
            int selectedQty = initQty;

            var pop = FastMenuWidgets.CreatePanel("AmmoQtyPopup", transform,
                new Vector2(0.18f, 0.28f), new Vector2(0.82f, 0.72f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.TextGold);

            FastMenuWidgets.CreateText(pop.transform, _font,
                Loc.T($"ПОКУПКА ПАТРОНОВ: {v.Item.LocalizedShortName()}", $"BUY AMMO: {v.Item.LocalizedShortName()}"), 13f,
                new Vector2(0.04f, 0.78f), new Vector2(0.88f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(pop.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, Color.white, () => Destroy(pop));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.90f, 0.80f);
            crt.anchorMax = new Vector2(0.97f, 0.95f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            var totalLbl = FastMenuWidgets.CreateText(pop.transform, _font,
                Loc.T($"Количество: {selectedQty} шт.   |   Итого: {(long)selectedQty * v.Price:N0} {v.PriceSuffix}", $"Quantity: {selectedQty} pcs   |   Total: {(long)selectedQty * v.Price:N0} {v.PriceSuffix}"), 12f,
                new Vector2(0.04f, 0.56f), new Vector2(0.96f, 0.74f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var sliderGo = new GameObject("QtySlider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(pop.transform, false);
            var slrt = sliderGo.GetComponent<RectTransform>();
            slrt.anchorMin = new Vector2(0.06f, 0.40f);
            slrt.anchorMax = new Vector2(0.62f, 0.52f);
            slrt.offsetMin = Vector2.zero;
            slrt.offsetMax = Vector2.zero;

            FastMenuWidgets.CreateRect("Bg", sliderGo.transform, new Vector2(0f, 0.35f), new Vector2(1f, 0.65f), new Color(0.18f, 0.19f, 0.22f, 1f));
            var fillArea = FastMenuWidgets.CreateRect("FillArea", sliderGo.transform, new Vector2(0f, 0.35f), new Vector2(1f, 0.65f), Color.clear);
            var fill = FastMenuWidgets.CreateRect("Fill", fillArea.transform, Vector2.zero, Vector2.one, FastMenuWidgets.TextGold);
            var handleArea = FastMenuWidgets.CreateRect("HandleArea", sliderGo.transform, Vector2.zero, Vector2.one, Color.clear);
            var handle = FastMenuWidgets.CreateRect("Handle", handleArea.transform, Vector2.zero, Vector2.one, FastMenuWidgets.TextBeige);
            handle.GetComponent<RectTransform>().sizeDelta = new Vector2(14f, 0f);

            var slider = sliderGo.GetComponent<Slider>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.wholeNumbers = true;
            slider.minValue = 1;
            slider.maxValue = maxQty;
            slider.value = initQty;

            var qtyInput = FastMenuWidgets.CreateInputField(pop.transform, _font, initQty.ToString(), 12f,
                new Vector2(0.64f, 0.38f), new Vector2(0.78f, 0.54f));
            qtyInput.contentType = TMP_InputField.ContentType.IntegerNumber;

            void SyncQty(int q)
            {
                selectedQty = Math.Clamp(q, 1, maxQty);
                slider.SetValueWithoutNotify(selectedQty);
                qtyInput.SetTextWithoutNotify(selectedQty.ToString());
                totalLbl.text = Loc.T($"Количество: {selectedQty} шт.   |   Итого: {(long)selectedQty * v.Price:N0} {v.PriceSuffix}", $"Quantity: {selectedQty} pcs   |   Total: {(long)selectedQty * v.Price:N0} {v.PriceSuffix}");
            }

            var maxBtn = FastMenuWidgets.CreateButton(pop.transform, _font, Loc.T($"МАКС ({maxQty})", $"MAX ({maxQty})"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => SyncQty(maxQty));
            var mrt = maxBtn.GetComponent<RectTransform>();
            mrt.anchorMin = new Vector2(0.80f, 0.38f);
            mrt.anchorMax = new Vector2(0.96f, 0.54f);
            mrt.offsetMin = Vector2.zero;
            mrt.offsetMax = Vector2.zero;

            slider.onValueChanged.AddListener(val => SyncQty(Mathf.RoundToInt(val)));
            qtyInput.onEndEdit.AddListener(val =>
            {
                if (int.TryParse(val, out int parsed)) SyncQty(parsed);
                else SyncQty(selectedQty);
            });

            var buyBtn = FastMenuWidgets.CreateButton(pop.transform, _font, Loc.Eft("BUY"), 13f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    int finalQty = selectedQty;
                    Destroy(pop);
                    _ = PurchaseVariantAsync(v, finalQty);
                });
            var brt = buyBtn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.30f, 0.08f);
            brt.anchorMax = new Vector2(0.70f, 0.28f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
        }

        private void OpenStashAmmoQuantityPopup(string tplId, string shortName, int stackMax)
        {
            var stash = _invController?.Inventory?.Stash;
            if (stash == null || _invController == null) return;
            var stacks = stash.GetAllItems()
                .Where(i => i != null && i != stash && i.StringTemplateId == tplId && i.StackObjectsCount > 0)
                .OrderBy(i => i.StackObjectsCount)
                .ToList();
            int totalInStash = stacks.Sum(i => i.StackObjectsCount);
            if (totalInStash <= 0) return;

            var old = transform.Find("AmmoQtyPopup");
            if (old != null) Destroy(old.gameObject);

            int recQty = _mode == WindowMode.AmmoMags
                ? GetRecommendedAmmoNeed(tplId, stackMax)
                : Math.Max(1, stackMax);
            int initQty = Math.Min(totalInStash, Math.Max(1, recQty));
            int selectedQty = initQty;

            var pop = FastMenuWidgets.CreatePanel("AmmoQtyPopup", transform,
                new Vector2(0.18f, 0.28f), new Vector2(0.82f, 0.72f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.TextGold);

            FastMenuWidgets.CreateText(pop.transform, _font,
                Loc.T($"ВЗЯТЬ ИЗ СХРОНА: {shortName}", $"TAKE FROM STASH: {shortName}"), 13f,
                new Vector2(0.04f, 0.78f), new Vector2(0.88f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(pop.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, Color.white, () => Destroy(pop));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.90f, 0.80f);
            crt.anchorMax = new Vector2(0.97f, 0.95f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            var totalLbl = FastMenuWidgets.CreateText(pop.transform, _font,
                Loc.T($"Количество: {selectedQty} шт.   |   В схроне: {totalInStash} шт.", $"Quantity: {selectedQty} pcs   |   In stash: {totalInStash} pcs"), 12f,
                new Vector2(0.04f, 0.56f), new Vector2(0.96f, 0.74f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var sliderGo = new GameObject("QtySlider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(pop.transform, false);
            var slrt = sliderGo.GetComponent<RectTransform>();
            slrt.anchorMin = new Vector2(0.06f, 0.40f);
            slrt.anchorMax = new Vector2(0.62f, 0.52f);
            slrt.offsetMin = Vector2.zero;
            slrt.offsetMax = Vector2.zero;

            FastMenuWidgets.CreateRect("Bg", sliderGo.transform, new Vector2(0f, 0.35f), new Vector2(1f, 0.65f), new Color(0.18f, 0.19f, 0.22f, 1f));
            var fillArea = FastMenuWidgets.CreateRect("FillArea", sliderGo.transform, new Vector2(0f, 0.35f), new Vector2(1f, 0.65f), Color.clear);
            var fill = FastMenuWidgets.CreateRect("Fill", fillArea.transform, Vector2.zero, Vector2.one, FastMenuWidgets.TextGold);
            var handleArea = FastMenuWidgets.CreateRect("HandleArea", sliderGo.transform, Vector2.zero, Vector2.one, Color.clear);
            var handle = FastMenuWidgets.CreateRect("Handle", handleArea.transform, Vector2.zero, Vector2.one, FastMenuWidgets.TextBeige);
            handle.GetComponent<RectTransform>().sizeDelta = new Vector2(14f, 0f);

            var slider = sliderGo.GetComponent<Slider>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.wholeNumbers = true;
            slider.minValue = 1;
            slider.maxValue = totalInStash;
            slider.value = initQty;

            var qtyInput = FastMenuWidgets.CreateInputField(pop.transform, _font, initQty.ToString(), 12f,
                new Vector2(0.64f, 0.38f), new Vector2(0.78f, 0.54f));
            qtyInput.contentType = TMP_InputField.ContentType.IntegerNumber;

            void SyncQty(int q)
            {
                selectedQty = Math.Clamp(q, 1, totalInStash);
                slider.SetValueWithoutNotify(selectedQty);
                qtyInput.SetTextWithoutNotify(selectedQty.ToString());
                totalLbl.text = Loc.T($"Количество: {selectedQty} шт.   |   В схроне: {totalInStash} шт.", $"Quantity: {selectedQty} pcs   |   In stash: {totalInStash} pcs");
            }

            var maxBtn = FastMenuWidgets.CreateButton(pop.transform, _font, Loc.T($"МАКС ({totalInStash})", $"MAX ({totalInStash})"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => SyncQty(totalInStash));
            var mrt = maxBtn.GetComponent<RectTransform>();
            mrt.anchorMin = new Vector2(0.80f, 0.38f);
            mrt.anchorMax = new Vector2(0.96f, 0.54f);
            mrt.offsetMin = Vector2.zero;
            mrt.offsetMax = Vector2.zero;

            slider.onValueChanged.AddListener(val => SyncQty(Mathf.RoundToInt(val)));
            qtyInput.onEndEdit.AddListener(val =>
            {
                if (int.TryParse(val, out int parsed)) SyncQty(parsed);
                else SyncQty(selectedQty);
            });

            var takeBtn = FastMenuWidgets.CreateButton(pop.transform, _font, Loc.Eft("TAKE", "ВЗЯТЬ", "TAKE"), 13f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    int finalQty = selectedQty;
                    Destroy(pop);
                    TakeAmmoFromStash(stacks, finalQty);
                });
            var brt = takeBtn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.30f, 0.08f);
            brt.anchorMax = new Vector2(0.70f, 0.28f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
        }

        private void TakeAmmoFromStash(List<Item> stacks, int need)
        {
            var equip = _invController?.Inventory?.Equipment;
            if (equip == null || _invController == null) return;
            var targets = new[]
            {
                equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem,
                equip.GetSlot(EquipmentSlot.SecuredContainer)?.ContainedItem as CompoundItem
            }.Where(c => c != null).Cast<CompoundItem>().ToArray();
            if (targets.Length == 0)
            {
                FastMenuUI.ShowBottomRightToast(Loc.T("Нет свободного места в снаряжении!", "No free space in equipment!"));
                return;
            }

            int remaining = need;
            foreach (var st in stacks)
            {
                if (remaining <= 0) break;
                if (st == null || st.StackObjectsCount <= 0) continue;
                if (st.StackObjectsCount <= remaining)
                {
                    int cnt = st.StackObjectsCount;
                    if (MoveToGearContainers(st))
                        remaining -= cnt;
                }
                else
                {
                    bool movedSplit = false;
                    foreach (var target in targets)
                    {
                        if (target.Grids == null) continue;
                        foreach (var g in target.Grids)
                        {
                            if (g != null && g.TryFindLocationForItem(st, out var addr))
                            {
                                var splitRes = ItemManipulator.SplitMax(st, remaining, addr, _invController, _invController, true);
                                if (splitRes.Succeeded)
                                {
                                    _ = _invController.TryRunNetworkTransaction(splitRes, null);
                                    remaining = 0;
                                    movedSplit = true;
                                    break;
                                }
                            }
                        }
                        if (movedSplit) break;
                    }
                }
            }

            if (remaining > 0)
                FastMenuUI.ShowBottomRightToast(Loc.T($"Перенесено {need - remaining} из {need} шт. (не хватило места)", $"Transferred {need - remaining} of {need} pcs (not enough space)"));
            CustomDragState.OnRefreshRequested?.Invoke();
            _onChanged?.Invoke();
            RebuildVariants(includeRagfair: _ragfairLoaded, _ragfairCache);
            Render();
        }

        private async void AdvanceToNextAvailableVariant(MedVariant failedVariant, string reason)
        {
            string tplId = failedVariant.Item.StringTemplateId;
            if (failedVariant.RagfairOffer != null && _ragfairCache != null && _ragfairCache.TryGetValue(tplId, out var rfCached))
                rfCached.RemoveAll(x => x.RagfairOffer?.Id == failedVariant.RagfairOffer.Id);

            if (failedVariant.Trader != null)
            {
                try { await failedVariant.Trader.RefreshAssortment(true, false); } catch { }
            }

            // Refresh from Stash -> Traders -> Ragfair and show the first available offer
            var session = CustomDragState.EftSession;
            if (session?.RagFair != null)
            {
                try
                {
                    var traders = GetAllTraders();
                    int playerLv = session.Profile?.Info?.Level ?? 1;
                    int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
                    var res = await session.GetOffers(0, 40, 5, false, 0, 0, 0, 0, 0, 0, 100, false, true, 0, false,
                        tplId, "", "", new Dictionary<string, int>(), 0, false);
                    if (this == null || gameObject == null) return;
                    if (res.Succeed && res.Value?.offers != null)
                    {
                        var fresh = new List<MedVariant>();
                        foreach (var off in res.Value.offers)
                        {
                            if (off == null || off.Locked || off.NotAvailable || !off.CanBeBought || off.CurrentItemCount <= 0) continue;
                            if (off.Item?.StringTemplateId != tplId) continue;
                            if (failedVariant.RagfairOffer != null && off.Id == failedVariant.RagfairOffer.Id) continue;
                            if (!off.OnlyMoney || off.Requirements == null || off.Requirements.Length == 0) continue;
                            string reqTpl = off.Requirements[0]?.TemplateId ?? "";
                            if (reqTpl != "5449016a4bdc2d6f028b456f" &&
                                reqTpl != "5696686a4bdc2da3298b456a" &&
                                reqTpl != "569668774bdc2da2298b4568") continue;
                            if (off.BuyRestrictionMax > 0 && off.BuyRestrictionCurrent >= off.BuyRestrictionMax) continue;

                            bool isTraderOffer = off.MemberType == EMemberCategory.Trader
                        || off.User?.MemberType == EMemberCategory.Trader
                        || off.LoyaltyLevel > 0;
                            if (isTraderOffer)
                            {
                                var tr = traders.FirstOrDefault(t => t.Id == off.User?.Id);
                                if (tr != null && ((tr.Info != null && !tr.Info.Unlocked && !string.Equals(tr.Id, RefTraderId, StringComparison.OrdinalIgnoreCase)) || tr.LoyaltyLevel < off.LoyaltyLevel))
                                    continue;
                                if (tr == null && off.LoyaltyLevel > 1)
                                    continue;
                            }
                            else if (playerLv < minLv) continue;

                            fresh.Add(new MedVariant
                            {
                                Item = off.Item,
                                IsStash = false,
                                Price = off.RequirementsCost,
                                RagfairOffer = off,
                                SellerLabel = off.User?.Nickname ?? Loc.Eft("RAG FAIR")
                            });
                        }
                        _ragfairCache ??= new Dictionary<string, List<MedVariant>>();
                        _ragfairCache[tplId] = fresh;
                    }
                }
                catch { }
            }

            if (this == null || gameObject == null) return;
            RebuildVariants(includeRagfair: true, _ragfairCache);
            _variantIndex[tplId] = 0;
            FastMenuUI.ShowBottomRightToast(Loc.T($"Товар недоступен ({reason}) — список обновлён", $"Item unavailable ({reason}) — list updated"));
            Render();
        }

        private async System.Threading.Tasks.Task PurchaseVariantAsync(MedVariant v, int qty)
        {
            var stash = _invController?.Inventory?.Stash;
            if (stash?.Grid == null || _invController == null) return;
            qty = Math.Max(1, qty);

            if (v.Trader != null && v.Trader.CurrentAssortment != null)
            {
                var trGrid = (v.Trader.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                if (trGrid == null || !trGrid.ItemCollection.ContainsKey(v.Item) || (!v.Item.UnlimitedCount && v.Item.StackObjectsCount < qty))
                {
                    AdvanceToNextAvailableVariant(v, Loc.T("продано", "sold out"));
                    return;
                }
                var assort = v.Trader.CurrentAssortment;
                assort.SelectItem(v.Item);
                assort.CurrentQuantity = qty;
                var stashItems = stash.GetAllItems().Where(i => i != null).ToList();
                if (!CustomDragState.PrepareTraderRequisites(assort, stashItems))
                {
                    FastMenuUI.ShowBottomRightToast(Loc.T("Недостаточно средств в схроне", "Not enough money in stash"));
                    return;
                }
                var before = new HashSet<string>(stash.Grid.Items.Select(i => i.Id));
                SuppressOfferErrors = true;
                Comfort.Common.IResult res;
                try
                {
                    await CustomDragState.WaitPendingTransactionsAsync();
                    res = await assort.Purchase();
                    if (res.Failed && res.Error != null &&
                        (res.Error.IndexOf("transaction is in progress", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         res.Error.IndexOf("cooldown", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        await System.Threading.Tasks.Task.Delay(250);
                        await CustomDragState.WaitPendingTransactionsAsync();
                        res = await assort.Purchase();
                    }
                }
                finally { SuppressOfferErrors = false; }
                if (this == null || gameObject == null) return;
                if (res.Succeed)
                {
                    var boughtItems = stash.Grid.Items.Where(i => i != null && !before.Contains(i.Id)).ToList();
                    if (boughtItems.Count == 0 && CustomDragState.EftSession != null)
                    {
                        await CustomDragState.EftSession.FlushOperationQueue();
                        if (this == null || gameObject == null) return;
                        boughtItems = stash.Grid.Items.Where(i => i != null && !before.Contains(i.Id)).ToList();
                    }
                    if (v.RagfairOffer != null && _ragfairCache != null && _ragfairCache.TryGetValue(v.Item.StringTemplateId, out var cList))
                        cList.RemoveAll(x => x.RagfairOffer != null && x.RagfairOffer.Id == v.RagfairOffer.Id);
                    if (_mode == WindowMode.Slot && _targetSlot != null)
                    {
                        var bought = boughtItems.FirstOrDefault(i => i.StringTemplateId == v.Item.StringTemplateId) ?? boughtItems.FirstOrDefault();
                        if (bought != null)
                            await TryEquipToTargetSlotAsync(bought);
                        if (this == null || gameObject == null) return;
                        CustomDragState.OnRefreshRequested?.Invoke();
                        _onChanged?.Invoke();
                        Destroy(gameObject);
                        return;
                    }
                    foreach (var bought in boughtItems)
                        MoveToGearContainers(bought);
                    CustomDragState.OnRefreshRequested?.Invoke();
                    _onChanged?.Invoke();
                    RebuildVariants(includeRagfair: _ragfairLoaded, _ragfairCache);
                    Render();
                }
                else
                {
                    AdvanceToNextAvailableVariant(v, res.Error?.ToString() ?? Loc.T("продано", "sold out"));
                }
            }
            else if (v.RagfairOffer != null && CustomDragState.EftSession?.RagFair != null)
            {
                var refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, v.RagfairOffer, qty);
                if (refs == null) { FastMenuUI.ShowBottomRightToast(Loc.Eft("NotEnoughMoney")); return; }
                var before = new HashSet<string>(stash.Grid.Items.Select(i => i.Id));
                SuppressOfferErrors = true;
                Comfort.Common.IResult r;
                try
                {
                    await CustomDragState.WaitPendingTransactionsAsync();
                    r = await CustomDragState.EftSession.RagFair.Purchase(
                        new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(v.RagfairOffer, qty, refs) });
                    if (r.Failed && CustomDragState.PurgeDeadPaymentStackFromError(r.Error, _invController))
                    {
                        refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, v.RagfairOffer, qty);
                        if (refs != null)
                        {
                            before = new HashSet<string>(stash.Grid.Items.Select(i => i.Id));
                            r = await CustomDragState.EftSession.RagFair.Purchase(
                                new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(v.RagfairOffer, qty, refs) });
                        }
                    }
                    if (r.Failed && r.Error != null &&
                        (r.Error.IndexOf("transaction is in progress", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         r.Error.IndexOf("cooldown", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        await System.Threading.Tasks.Task.Delay(250);
                        await CustomDragState.WaitPendingTransactionsAsync();
                        r = await CustomDragState.EftSession.RagFair.Purchase(
                            new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(v.RagfairOffer, qty, refs) });
                    }
                }
                finally { SuppressOfferErrors = false; }
                if (this == null || gameObject == null) return;
                if (r.Succeed)
                {
                    var boughtItems = stash.Grid.Items.Where(i => i != null && !before.Contains(i.Id)).ToList();
                    if (boughtItems.Count == 0)
                    {
                        await CustomDragState.EftSession.FlushOperationQueue();
                        if (this == null || gameObject == null) return;
                        boughtItems = stash.Grid.Items.Where(i => i != null && !before.Contains(i.Id)).ToList();
                    }
                    if (v.RagfairOffer != null && _ragfairCache != null && _ragfairCache.TryGetValue(v.Item.StringTemplateId, out var cList))
                        cList.RemoveAll(x => x.RagfairOffer != null && x.RagfairOffer.Id == v.RagfairOffer.Id);
                    if (_mode == WindowMode.Slot && _targetSlot != null)
                    {
                        var bought = boughtItems.FirstOrDefault(i => i.StringTemplateId == v.Item.StringTemplateId) ?? boughtItems.FirstOrDefault();
                        if (bought != null)
                            await TryEquipToTargetSlotAsync(bought);
                        if (this == null || gameObject == null) return;
                        CustomDragState.OnRefreshRequested?.Invoke();
                        _onChanged?.Invoke();
                        Destroy(gameObject);
                        return;
                    }
                    foreach (var bought in boughtItems)
                        MoveToGearContainers(bought);
                    CustomDragState.OnRefreshRequested?.Invoke();
                    _onChanged?.Invoke();
                    RebuildVariants(includeRagfair: _ragfairLoaded, _ragfairCache);
                    Render();
                }
                else
                {
                    AdvanceToNextAvailableVariant(v, r.Error?.ToString() ?? Loc.T("устарело", "expired"));
                }
            }
        }
    }
}
