using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal class BringWindowToFrontOnDown : MonoBehaviour, IPointerDownHandler
    {
        public RectTransform? TargetWindow;
        private static int _lastRaycastFrame = -1;
        private static readonly List<RaycastResult> _raycastCache = new();

        public void OnPointerDown(PointerEventData eventData)
        {
            var hit = eventData.pointerCurrentRaycast.gameObject;
            if (hit != null && hit.GetComponentInParent<CustomDraggableItem>() != null)
                return;
            (TargetWindow ?? (transform as RectTransform))?.SetAsLastSibling();
        }

        private void Update()
        {
            if (!Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1)) return;
            var winRt = TargetWindow ?? (transform as RectTransform);
            if (winRt == null || !winRt.gameObject.activeInHierarchy) return;

            var es = EventSystem.current;
            if (es == null) return;
            if (_lastRaycastFrame != Time.frameCount)
            {
                _lastRaycastFrame = Time.frameCount;
                _raycastCache.Clear();
                var ped = new PointerEventData(es) { position = Input.mousePosition };
                es.RaycastAll(ped, _raycastCache);
            }

            if (_raycastCache.Count > 0 && _raycastCache[0].gameObject != null)
            {
                var hitGo = _raycastCache[0].gameObject;
                if (hitGo.GetComponentInParent<CustomDraggableItem>() != null)
                    return;
                var hitTr = hitGo.transform;
                if (hitTr == winRt || hitTr.IsChildOf(winRt))
                    winRt.SetAsLastSibling();
            }
        }
    }

    internal class CustomWindowDragHeader : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerDownHandler
    {
        public static bool IsAnyWindowDragging;
        public RectTransform TargetWindow = null!;
        public Action? OnDragEnded;
        public bool IsLocked;
        private Vector2 _offset;

        private void Start()
        {
            ClampToScreen(TargetWindow);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (TargetWindow != null)
                TargetWindow.SetAsLastSibling();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (TargetWindow != null)
                TargetWindow.SetAsLastSibling();
            if (IsLocked) return;
            IsAnyWindowDragging = true;
            if (TargetWindow != null)
                _offset = (Vector2)TargetWindow.position - eventData.position;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (IsLocked) return;
            if (TargetWindow != null)
            {
                TargetWindow.position = eventData.position + _offset;
                ClampToScreen(TargetWindow);
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (IsLocked) return;
            ClampToScreen(TargetWindow);
            IsAnyWindowDragging = false;
            OnDragEnded?.Invoke();
        }

        public static void ClampToScreen(RectTransform? window)
        {
            if (window == null) return;
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4];
            window.GetWorldCorners(corners);
            float minX = corners[0].x;
            float maxX = corners[2].x;
            float minY = corners[0].y;
            float maxY = corners[2].y;

            float dx = 0f;
            float dy = 0f;

            if (maxX - minX <= Screen.width)
            {
                if (minX < 0f) dx = -minX;
                else if (maxX > Screen.width) dx = Screen.width - maxX;
            }
            else
            {
                if (minX > 0f) dx = -minX;
                else if (maxX < Screen.width) dx = Screen.width - maxX;
            }

            if (maxY - minY <= Screen.height)
            {
                if (minY < 0f) dy = -minY;
                else if (maxY > Screen.height) dy = Screen.height - maxY;
            }
            else
            {
                if (minY > 0f) dy = -minY;
                else if (maxY < Screen.height) dy = Screen.height - maxY;
            }

            if (Mathf.Abs(dx) > 0.01f || Mathf.Abs(dy) > 0.01f)
                window.position += new Vector3(dx, dy, 0f);
        }

        private void OnDisable()
        {
            IsAnyWindowDragging = false;
        }
    }

    internal class CustomInspectWindow : MonoBehaviour
    {
        private static readonly Dictionary<string, CustomInspectWindow> OpenWindows = new();
        private static readonly List<CustomInspectWindow> OpenOrder = new();

        public static IEnumerable<CustomInspectWindow> GetOpenWindows() => OpenWindows.Values;

        public static void CloseByItemId(string? id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (OpenWindows.TryGetValue(id!, out var win) && win != null)
            {
                OpenWindows.Remove(id!);
                OpenOrder.Remove(win);
                Destroy(win.gameObject);
            }
        }
        public static IReadOnlyList<CustomInspectWindow> GetOpenOrder() => OpenOrder;
        public static bool IsContainerOpen(string? id) => !string.IsNullOrEmpty(id) && OpenWindows.TryGetValue(id, out var w) && w != null;

        public static bool CloseTopOpen()
        {
            for (int i = OpenOrder.Count - 1; i >= 0; i--)
            {
                var w = OpenOrder[i];
                if (w != null && w.gameObject != null)
                {
                    OpenOrder.RemoveAt(i);
                    if (!string.IsNullOrEmpty(w._itemId))
                        OpenWindows.Remove(w._itemId);
                    Destroy(w.gameObject);
                    return true;
                }
            }
            return false;
        }

        public static CompoundItem? GetTopOpenContainer()
        {
            CustomInspectWindow? topWin = null;
            int bestSibling = -1;
            for (int i = 0; i < OpenOrder.Count; i++)
            {
                var w = OpenOrder[i];
                if (w == null || w.gameObject == null || !w.gameObject.activeInHierarchy) continue;
                if (w._item is not CompoundItem ci || ci.Grids == null || ci.Grids.Length == 0) continue;
                int sib = w.transform.GetSiblingIndex();
                if (sib >= bestSibling)
                {
                    bestSibling = sib;
                    topWin = w;
                }
            }
            return topWin?._item as CompoundItem;
        }

        public static void CloseAll()
        {
            foreach (var w in OpenWindows.Values.ToList())
                if (w != null && w.gameObject != null) Destroy(w.gameObject);
            OpenWindows.Clear();
            OpenOrder.Clear();
        }

        public static void CloseEquippedWindows(InventoryController? invController)
        {
            foreach (var kv in OpenWindows.ToList())
            {
                var w = kv.Value;
                if (w == null)
                {
                    OpenWindows.Remove(kv.Key);
                    continue;
                }
                if (w._item != null && CustomDragState.IsInEquipment(invController, w._item))
                {
                    OpenWindows.Remove(kv.Key);
                    OpenOrder.Remove(w);
                    if (w.gameObject != null) Destroy(w.gameObject);
                }
            }
        }

        public static void CloseForItem(Item? item)
        {
            if (item == null || string.IsNullOrEmpty(item.Id)) return;
            foreach (var kv in OpenWindows.ToList())
            {
                var w = kv.Value;
                if (w == null)
                {
                    OpenWindows.Remove(kv.Key);
                    continue;
                }
                if (kv.Key == item.Id)
                {
                    OpenWindows.Remove(kv.Key);
                    OpenOrder.Remove(w);
                    if (w.gameObject != null) Destroy(w.gameObject);
                }
            }
        }

        private float _cellSize;
        private float CellSize => _cellSize > 0f ? _cellSize : CustomDragState.CurrentStashCellSize;

        private string _itemId = string.Empty;
        private Item _item = null!;
        public CompoundItem? Container => _item as CompoundItem;
        private InventoryController? _invController;
        private Transform _canvasRoot = null!;
        private TMP_FontAsset? _font;
        private RectTransform? _slotsContent;
        private RectTransform? _bpSideHostRt;
        private TextMeshProUGUI? _descTxt;
        private RectTransform? _infoHostRt;
        private TextMeshProUGUI? _titleTxt;
        private Button? _infoBtn;
        private Button? _modEditBtn;
        private bool _showInfo;
        private RectTransform? _slotsHostRt;
        private GridLayoutGroup? _slotsGlg;
        private RectTransform? _gridsHostRt;
        private readonly List<(EFT.InventoryLogic.Grid Grid, RectTransform Rt, RectTransform PreviewRt, Image PreviewImg)> _gridViews = new();
        private string _statsOnlyText = "";
        private string _baseBodyText = "";
        private Item? _lastDeltaDragItem;
        private Slot? _lastDeltaHoveredSlot;

        public static void Open(Item item, Transform canvasRoot, TMP_FontAsset? font, InventoryController? invController = null, string? positionPrefsKey = null, string? titleSuffix = null)
        {
            if (item == null || canvasRoot == null) return;

            if (OpenWindows.TryGetValue(item.Id, out var existing) && existing != null)
            {
                existing.transform.SetAsLastSibling();
                return;
            }

            OpenOrder.RemoveAll(w => w == null);
            while (OpenOrder.Count >= 6)
            {
                var oldest = OpenOrder[0];
                OpenOrder.RemoveAt(0);
                if (oldest != null) Destroy(oldest.gameObject);
            }

            var win = FastMenuWidgets.CreatePanel($"InspectWin_{item.Id}", canvasRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.06f, 0.98f), FastMenuWidgets.BorderOlive);
            win.AddComponent<BringWindowToFrontOnDown>().TargetWindow = win.GetComponent<RectTransform>();

            var rt = win.GetComponent<RectTransform>();
            var comp = win.AddComponent<CustomInspectWindow>();
            comp._itemId = item.Id;
            comp._item = item;
            comp._invController = invController;
            comp._canvasRoot = canvasRoot;
            comp._font = font;
            comp._cellSize = CustomDragState.CurrentStashCellSize > 0f ? CustomDragState.CurrentStashCellSize : 52f;
            bool isFoldedContainer = FoldableContainersSupport.IsFolded(item);
            bool hasSlotsOrGrids = !isFoldedContainer && item is CompoundItem ci &&
                ((ci.Slots != null && ci.Slots.Length > 0) ||
                 (ci.Grids != null && ci.Grids.Length > 0) ||
                 (ci is Weapon wp && wp.Chambers != null && wp.Chambers.Length > 0));
            comp._showInfo = !hasSlotsOrGrids;
            OpenWindows[item.Id] = comp;
            OpenOrder.Add(comp);

            // Header
            var header = FastMenuWidgets.CreatePanel("Header", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.09f, 0.095f, 0.105f, 1f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -30f);
            hrt.offsetMax = Vector2.zero;
            var dragHdr = header.AddComponent<CustomWindowDragHeader>();
            dragHdr.TargetWindow = rt;
            if (!string.IsNullOrEmpty(positionPrefsKey))
            {
                string pk = positionPrefsKey!;
                dragHdr.OnDragEnded = () =>
                {
                    if (rt == null) return;
                    PlayerPrefs.SetFloat($"{pk}_X", rt.anchoredPosition.x);
                    PlayerPrefs.SetFloat($"{pk}_Y", rt.anchoredPosition.y);
                    PlayerPrefs.Save();
                };
            }

            bool canSort = !isFoldedContainer && invController != null && item is CompoundItem ciSort && ciSort.Grids != null && ciSort.Grids.Length > 0 && invController.IsAllowedToSort(ciSort);
            bool canEditMod = !isFoldedContainer && ModularInventoryLayout.IsModularContainer(item);
            string modScopeKey = !string.IsNullOrEmpty(item.StringTemplateId) ? item.StringTemplateId : item.Id;
            float titleMaxX = canEditMod ? (canSort ? 0.27f : 0.39f) : (canSort ? 0.43f : (hasSlotsOrGrids ? 0.55f : 0.73f));
            if (string.IsNullOrEmpty(titleSuffix) && CustomDragState.IsActuallyInRaid &&
                InRaidInventoryHUD.ActiveLootContainer is InventoryEquipment eqLoot &&
                (item == eqLoot || item.IsChildOf(eqLoot)))
            {
                titleSuffix = $" <color=#E05050>({Loc.T("ВРАГ", "ENEMY")})</color>";
            }
            comp._titleTxt = FastMenuWidgets.CreateText(header.transform, font, $"{Loc.ItemShortName(item)}{titleSuffix ?? ""}", 12.5f,
                new Vector2(0.02f, 0f), new Vector2(titleMaxX, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            if (canEditMod)
            {
                var editBtn = FastMenuWidgets.CreateButton(header.transform, font,
                    Loc.T("СЕТКА", "EDIT"), 11f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold,
                    () => ModularInventoryLayout.ToggleEditMode(modScopeKey));
                var ebrt = editBtn.GetComponent<RectTransform>();
                ebrt.anchorMin = new Vector2(canSort ? 0.28f : 0.40f, 0.12f);
                ebrt.anchorMax = new Vector2(canSort ? 0.43f : 0.55f, 0.88f);
                ebrt.offsetMin = Vector2.zero;
                ebrt.offsetMax = Vector2.zero;
                comp._modEditBtn = editBtn;
                ModularInventoryLayout.ApplyEditButtonStyle(editBtn, ModularInventoryLayout.IsEditMode(modScopeKey));
                ModularInventoryLayout.AttachRightClickReset(editBtn, modScopeKey, canvasRoot, font);
            }

            if (canSort && item is CompoundItem sortTarget)
            {
                var sortBtn = FastMenuWidgets.CreateButton(header.transform, font, Loc.Eft("SORT", "СОРТ.", "SORT"), 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => comp.SortContainerAsync(sortTarget));
                var sbrt = sortBtn.GetComponent<RectTransform>();
                sbrt.anchorMin = new Vector2(0.44f, 0.12f);
                sbrt.anchorMax = new Vector2(0.57f, 0.88f);
                sbrt.offsetMin = Vector2.zero;
                sbrt.offsetMax = Vector2.zero;
            }

            // ИНФО toggle button in header only when info is collapsed by default (items with slots/grids)
            if (hasSlotsOrGrids)
            {
                var infoBtn = FastMenuWidgets.CreateButton(header.transform, font, Loc.T("ИНФО", "INFO"), 12f,
                    comp._showInfo ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    comp._showInfo ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige, () =>
                    {
                        comp._showInfo = !comp._showInfo;
                        comp.UpdateInfoButtonStyle();
                        comp.Refresh();
                        CustomWindowDragHeader.ClampToScreen(rt);
                    });
                var ibrt = infoBtn.GetComponent<RectTransform>();
                ibrt.anchorMin = new Vector2(canSort ? 0.58f : 0.56f, 0.12f);
                ibrt.anchorMax = new Vector2(0.73f, 0.88f);
                ibrt.offsetMin = Vector2.zero;
                ibrt.offsetMax = Vector2.zero;
                comp._infoBtn = infoBtn;
            }

            // 3D button in header after ИНФО
            var btn3D = FastMenuWidgets.CreateButton(header.transform, font, "3D", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    string fn = BuildInspectHeaderName(comp._item);
                    FastMenuWidgets.OpenFullscreenItem3D(comp._item, canvasRoot, font, $"{fn}\n\n{comp._statsOnlyText}");
                });
            var b3rt = btn3D.GetComponent<RectTransform>();
            b3rt.anchorMin = new Vector2(0.74f, 0.12f);
            b3rt.anchorMax = new Vector2(0.88f, 0.88f);
            b3rt.offsetMin = Vector2.zero;
            b3rt.offsetMax = Vector2.zero;

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, font, "X", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => Destroy(win));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.895f, 0.12f);
            crt.anchorMax = new Vector2(0.985f, 0.88f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            // Description + Stats panel (own compact framed block so it never overlaps grids or leaves empty grey zones)
            var infoHost = FastMenuWidgets.CreatePanel("InfoHost", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.04f, 0.045f, 0.05f, 0.96f), FastMenuWidgets.BorderOlive);
            var ihrt = infoHost.GetComponent<RectTransform>();
            ihrt.pivot = new Vector2(0.5f, 1f);
            comp._infoHostRt = ihrt;

            var descTxt = FastMenuWidgets.CreateText(infoHost.transform, font, "", 12f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            descTxt.enableWordWrapping = true;
            descTxt.overflowMode = TextOverflowModes.Overflow;
            var dtrt = descTxt.GetComponent<RectTransform>();
            dtrt.offsetMin = new Vector2(8f, 6f);
            dtrt.offsetMax = new Vector2(-8f, -6f);
            comp._descTxt = descTxt;

            // Slots Host (plates, built-in armor, weapon mods, chambers)
            var slotsHost = FastMenuWidgets.CreatePanel("SlotsHost", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.03f, 0.035f, 0.04f, 0.95f), FastMenuWidgets.BorderOlive);
            var slrt = slotsHost.GetComponent<RectTransform>();
            slrt.pivot = new Vector2(0.5f, 1f);
            var glg = slotsHost.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(92f, 82f);
            glg.spacing = new Vector2(5f, 5f);
            glg.padding = new RectOffset(6, 6, 6, 6);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            comp._slotsHostRt = slrt;
            comp._slotsContent = slrt;
            comp._slotsGlg = glg;

            // Grids Host (for rigs, backpacks, pouches, cases)
            var gridsHost = FastMenuWidgets.CreateRect("GridsHost", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), Color.clear);
            var ghrt = gridsHost.GetComponent<RectTransform>();
            ghrt.pivot = new Vector2(0.5f, 1f);
            comp._gridsHostRt = ghrt;

            var bpSideHost = FastMenuWidgets.CreateRect("BpSideHost", win.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Color.clear);
            var bsrt = bpSideHost.GetComponent<RectTransform>();
            bsrt.pivot = new Vector2(1f, 1f);
            bpSideHost.GetComponent<Image>().raycastTarget = false;
            comp._bpSideHostRt = bsrt;

            int offsetIdx = (OpenWindows.Count - 1) % 6;
            rt.anchoredPosition = new Vector2(-80f + offsetIdx * 22f, 20f - offsetIdx * 22f);

            CustomDragState.OnRefreshRequested += comp.Refresh;
            comp.Refresh();

            if (!string.IsNullOrEmpty(positionPrefsKey) && PlayerPrefs.HasKey($"{positionPrefsKey}_X"))
            {
                rt.anchoredPosition = new Vector2(
                    PlayerPrefs.GetFloat($"{positionPrefsKey}_X"),
                    PlayerPrefs.GetFloat($"{positionPrefsKey}_Y"));
                CustomWindowDragHeader.ClampToScreen(rt);
            }
        }

        private async void SortContainerAsync(CompoundItem ci)
        {
            if (ci == null || _invController == null) return;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                var res = ItemManipulator.Sort(ci, _invController, true);
                if (res.Succeeded)
                    await _invController.TryRunNetworkTransaction(res, null);
            }
            catch { }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private void UpdateInfoButtonStyle()
        {
            if (_infoBtn == null) return;
            _infoBtn.GetComponent<Image>().color = _showInfo ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
            var t = _infoBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (t != null) t.color = _showInfo ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige;
        }

        private static string BuildInspectHeaderName(Item item)
        {
            string fullName = $"<color=#E0C060>{Loc.ItemName(item)}</color>";
            if (ModItemSourceLookup.TryGetModName(item, out var modSourceName))
                fullName += $"\n<color=#78B8D8>{Loc.T("Мод:", "Mod:")} {modSourceName}</color>";
            return fullName;
        }

        private void RebuildLayoutAndSize(int slotCount, float packW, float packH, bool hasBpSideSlot = false)
        {
            if (_descTxt == null) return;
            var rt = GetComponent<RectTransform>();
            bool isFolded = FoldableContainersSupport.IsFolded(_item);
            if (isFolded)
            {
                slotCount = 0;
                packW = 0f;
                packH = 0f;
                hasBpSideSlot = false;
                _showInfo = true;
            }
            bool hasSlots = !isFolded && slotCount > 0;
            bool hasGrids = !isFolded && packW > 0f && packH > 0f;
            float bpSideW = hasBpSideSlot ? 96f : 0f;
            float effPackH = hasBpSideSlot ? Math.Max(packH, 168f) : packH;

            string fullName = BuildInspectHeaderName(_item);
            string statsText = BuildDetailedStatsText(_item);
            _statsOnlyText = statsText;
            string desc = Loc.ItemDesc(_item);

            string body = string.IsNullOrEmpty(desc)
                ? (string.IsNullOrEmpty(statsText) ? fullName : $"{fullName}\n{statsText}")
                : $"{fullName}\n{statsText}\n\n<color=#B8B2A2>{desc}</color>";
            _baseBodyText = body;
            _lastDeltaDragItem = null;
            _lastDeltaHoveredSlot = null;
            _descTxt.text = body;
            _descTxt.gameObject.SetActive(_showInfo);
            if (_infoHostRt != null) _infoHostRt.gameObject.SetActive(_showInfo);

            const float padX = 24f;
            const float slotCellW = 92f;
            const float slotCellH = 82f;
            const float slotGap = 5f;

            float minRequiredW = hasGrids ? Math.Max(290f, packW + bpSideW + padX) : 320f;
            float bestW = minRequiredW, bestH = 340f, bestDescH = 0f;
            int bestCols = 4;
            float bestDiff = float.MaxValue;

            if (hasSlots)
            {
                if (_item is Vest)
                {
                    // Prefer compact horizontal rectangle fitting current grid width cleanly (no overflow right!)
                    float availW = Math.Max(slotCellW + 12f, minRequiredW - padX);
                    int fitCols = Math.Max(1, Mathf.FloorToInt((availW - 12f + slotGap) / (slotCellW + slotGap)));
                    bestCols = Math.Clamp(fitCols, 1, Math.Min(8, slotCount));
                    // Minimize empty trailing cells when possible by using a tight horizontal layout
                    if (slotCount <= bestCols)
                        bestCols = slotCount;
                    float sGridW = bestCols * slotCellW + Math.Max(0, bestCols - 1) * slotGap + 12f;
                    bestW = Math.Max(minRequiredW, sGridW + padX);
                    float textW = Math.Max(160f, bestW - padX - 16f);
                    bestDescH = _showInfo ? (Mathf.Ceil(_descTxt.GetPreferredValues(body, textW, 0f).y) + 14f) : 0f;
                    int rows = (slotCount + bestCols - 1) / bestCols;
                    float sGridH = rows * slotCellH + Math.Max(0, rows - 1) * slotGap + 12f;
                    bestH = 30f + (_showInfo ? bestDescH : 0f) + sGridH + (hasGrids ? effPackH : 0f) + 6f;
                }
                else
                {
                    int minCols = Math.Min(8, Math.Max(1, slotCount));
                    int maxCols = Math.Min(8, Math.Max(minCols, slotCount));
                    for (int cols = Math.Min(3, minCols); cols <= maxCols; cols++)
                    {
                        float gridW = cols * slotCellW + Math.Max(0, cols - 1) * slotGap + 12f;
                        float candW = Math.Clamp(Math.Max(gridW + padX, minRequiredW), 320f, 980f);
                        float textW = candW - padX - 16f;
                        float textH = _showInfo ? (Mathf.Ceil(_descTxt.GetPreferredValues(body, textW, 0f).y) + 14f) : 0f;
                        int rows = (slotCount + cols - 1) / cols;
                        float sGridH = rows * slotCellH + Math.Max(0, rows - 1) * slotGap + 12f;
                        float candH = 30f + (_showInfo ? textH : 0f) + sGridH + (hasGrids ? effPackH : 0f) + 6f;
                        if (candH > 880f && cols < maxCols) continue;

                        float diff = Math.Abs(candW - candH);
                        if (diff < bestDiff)
                        {
                            bestDiff = diff;
                            bestW = candW;
                            bestH = candH;
                            bestDescH = textH;
                            bestCols = cols;
                        }
                    }
                }
            }
            else if (hasGrids && !_showInfo)
            {
                bestW = Math.Max(290f, packW + bpSideW + padX);
                bestH = 30f + effPackH + 6f;
            }
            else
            {
                float startW = minRequiredW;
                for (float candW = startW; candW <= Math.Max(startW, 760f); candW += 30f)
                {
                    float textW = Math.Max(140f, candW - padX - 16f);
                    float textH = _showInfo ? (Mathf.Ceil(_descTxt.GetPreferredValues(body, textW, 0f).y) + 14f) : 24f;
                    float candH = 30f + textH + (hasGrids ? effPackH : 0f) + 6f;
                    if (candH > 860f && candW < 740f) continue;

                    float diff = Math.Abs(candW - candH);
                    if (diff < bestDiff)
                    {
                        bestDiff = diff;
                        bestW = candW;
                        bestH = candH;
                        bestDescH = textH;
                    }
                }
            }

            rt.sizeDelta = new Vector2(bestW, bestH);

            float curYV = -30f;
            if (_showInfo && _infoHostRt != null)
            {
                float infoW = bestW - padX;
                _infoHostRt.anchorMin = new Vector2(0.5f, 1f);
                _infoHostRt.anchorMax = new Vector2(0.5f, 1f);
                _infoHostRt.pivot = new Vector2(0.5f, 1f);
                _infoHostRt.anchoredPosition = new Vector2(0f, curYV);
                _infoHostRt.sizeDelta = new Vector2(infoW, Math.Max(28f, bestDescH));
                curYV -= Math.Max(28f, bestDescH);
            }

            if (_slotsHostRt != null && _slotsGlg != null)
            {
                _slotsHostRt.gameObject.SetActive(hasSlots);
                if (hasSlots)
                {
                    _slotsGlg.constraintCount = bestCols;
                    int rows = (slotCount + bestCols - 1) / bestCols;
                    float sGridW = bestCols * slotCellW + Math.Max(0, bestCols - 1) * slotGap + 12f;
                    float sGridH = rows * slotCellH + Math.Max(0, rows - 1) * slotGap + 12f;
                    _slotsHostRt.anchorMin = new Vector2(0.5f, 1f);
                    _slotsHostRt.anchorMax = new Vector2(0.5f, 1f);
                    _slotsHostRt.pivot = new Vector2(0.5f, 1f);
                    _slotsHostRt.anchoredPosition = new Vector2(0f, curYV);
                    _slotsHostRt.sizeDelta = new Vector2(sGridW, sGridH);
                    curYV -= sGridH;
                }
            }

            if (_gridsHostRt != null)
            {
                _gridsHostRt.gameObject.SetActive(hasGrids);
                if (hasGrids)
                {
                    _gridsHostRt.anchorMin = new Vector2(0.5f, 1f);
                    _gridsHostRt.anchorMax = new Vector2(0.5f, 1f);
                    _gridsHostRt.pivot = new Vector2(0.5f, 1f);
                    _gridsHostRt.anchoredPosition = new Vector2(bpSideW * 0.5f, curYV);
                    _gridsHostRt.sizeDelta = new Vector2(packW, packH);
                }
            }

            if (_bpSideHostRt != null)
            {
                _bpSideHostRt.gameObject.SetActive(hasBpSideSlot);
                if (hasBpSideSlot)
                {
                    float slotH = Mathf.Clamp(Math.Max(packH, 168f), 168f, 220f);
                    _bpSideHostRt.anchoredPosition = new Vector2(-packW * 0.5f + bpSideW * 0.5f - 8f, curYV);
                    _bpSideHostRt.sizeDelta = new Vector2(88f, slotH);
                }
            }
        }

        private void Update()
        {
            if (_item != null && CustomDragState.DraggedItem == _item)
            {
                Destroy(gameObject);
                return;
            }

            if (_titleTxt != null)
            {
                CustomInspectWindow? topWin = null;
                int bestSib = -1;
                for (int i = 0; i < OpenOrder.Count; i++)
                {
                    var w = OpenOrder[i];
                    if (w == null || w.gameObject == null || !w.gameObject.activeInHierarchy) continue;
                    int sib = w.transform.GetSiblingIndex();
                    if (sib >= bestSib) { bestSib = sib; topWin = w; }
                }
                _titleTxt.color = ReferenceEquals(this, topWin) ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim;
            }

            var dragged = CustomDragState.DraggedItem;
            var hoveredSlot = CustomSlotHoverHandler.HoveredSlot;
            if (_descTxt != null && (!ReferenceEquals(dragged, _lastDeltaDragItem) || !ReferenceEquals(hoveredSlot, _lastDeltaHoveredSlot)))
            {
                _lastDeltaDragItem = dragged;
                _lastDeltaHoveredSlot = hoveredSlot;
                UpdateInfoDragDeltaText(dragged, hoveredSlot);
            }
            foreach (var (grid, rt, prevRt, prevImg) in _gridViews)
            {
                if (dragged == null || _invController == null ||
                    !FastMenuWidgets.IsPointerOverGridOrDescendant(rt) ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, Input.mousePosition, null, out var localPt) ||
                    localPt.x < 0 || localPt.x > grid.GridWidth * CellSize || localPt.y > 0 || -localPt.y > grid.GridHeight * CellSize)
                {
                    if (prevRt.gameObject.activeSelf) prevRt.gameObject.SetActive(false);
                    continue;
                }

                var (tx, ty) = CustomDragState.ComputeTopLeftCell(localPt, CellSize, grid.GridWidth, grid.GridHeight, dragged, CustomDragState.DragRotation);
                var sz = dragged.CalculateCellSize();
                int w = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
                int h = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;
                var addr = grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                bool valid = CustomDragState.TryMove(_invController, dragged, addr, simulate: true);

                prevRt.gameObject.SetActive(true);
                prevRt.SetAsLastSibling();
                prevRt.anchoredPosition = new Vector2(tx * CellSize, -ty * CellSize);
                prevRt.sizeDelta = new Vector2(w * CellSize, h * CellSize);
                prevImg.color = valid ? new Color(0.18f, 0.72f, 0.25f, 0.35f) : new Color(0.82f, 0.18f, 0.18f, 0.35f);
            }
        }

        internal static string BuildDetailedStatsText(Item item, float dWeight = 0f, float dErgo = 0f, float dRecPct = 0f)
        {
            var lines = new List<string>();
            string wDeltaStr = "";
            if (Mathf.Abs(dWeight) > 0.001f)
            {
                string wCol = dWeight < 0f ? "#7CC850" : "#E05050";
                string wSign = dWeight > 0f ? "+" : "";
                wDeltaStr = $" (<color={wCol}>{wSign}{dWeight:0.##}</color>)";
            }
            lines.Add($"{Loc.Eft("WEIGHT")}: <color=#E0C060>{item.TotalWeight:0.##}{Loc.Eft(" kg")}</color>{wDeltaStr}");

            var rep = item.GetItemComponent<RepairableComponent>();
            if (rep != null)
                lines.Add($"{Loc.Eft("DURABILITY")}: <color=#7CC850>{rep.Durability:0.#} / {rep.MaxDurability:0.#}</color>");
            foreach (var bLine in FastMenuWidgets.GetRepairBuffLines(item))
                lines.Add(bLine);

            if (item is Weapon w)
            {
                if (!string.IsNullOrEmpty(w.AmmoCaliber))
                    lines.Add($"{Loc.Eft("CALIBER")}: <color=#E0C060>{w.AmmoCaliber}</color>  |  {Loc.Eft("FIRE RATE")}: {w.Template?.bFirerate ?? 0} {Loc.Eft("rpm")}");
                var fireModes = w.WeapFireType;
                if (fireModes != null && fireModes.Length > 0)
                {
                    var modeNames = fireModes.Select(FormatFireModeRu).Distinct();
                    lines.Add($"{Loc.T("Режимы огня", "Fire modes")}: <color=#E0C060>{string.Join(", ", modeNames)}</color>");
                }
                float moa = w.GetTotalCenterOfImpact(true) * 34.3775f;
                string eDeltaStr = "";
                if (Mathf.Abs(dErgo) > 0.01f)
                {
                    string eCol = dErgo > 0f ? "#7CC850" : "#E05050";
                    string eSign = dErgo > 0f ? "+" : "";
                    eDeltaStr = $" (<color={eCol}>{eSign}{dErgo:0.#}</color>)";
                }
                lines.Add($"{Loc.Eft("ERGONOMICS")}: <color=#7CC850>{w.ErgonomicsTotal:0.#}</color>{eDeltaStr}  |  {Loc.Eft("ACCURACY")} (MOA): <color=#E0C060>{moa:0.00}</color>  |  {Loc.Eft("SightingRange")}: {w.GetSightingRange():0} {Loc.Eft("arena/Leaderboard/m")}");
                float vertRecoil = (w.Template?.RecoilForceUp ?? 0f) * (1f + w.RecoilDelta);
                float horizRecoil = w.RecoilForceBack * (1f + w.RecoilDelta);
                string vDeltaStr = "";
                string hDeltaStr = "";
                if (Mathf.Abs(dRecPct) > 0.01f)
                {
                    float dVert = (w.Template?.RecoilForceUp ?? 0f) * (dRecPct / 100f);
                    float dHoriz = w.RecoilForceBack * (dRecPct / 100f);
                    string rCol = dRecPct < 0f ? "#7CC850" : "#E05050";
                    if (Mathf.Abs(dVert) > 0.01f)
                        vDeltaStr = $" (<color={rCol}>{(dVert > 0f ? "+" : "")}{dVert:0.#}</color>)";
                    if (Mathf.Abs(dHoriz) > 0.01f)
                        hDeltaStr = $" (<color={rCol}>{(dHoriz > 0f ? "+" : "")}{dHoriz:0.#}</color>)";
                }
                lines.Add($"{Loc.Eft("Recoil Up")}: <color=#E0C060>{vertRecoil:0}</color>{vDeltaStr}  |  {Loc.Eft("Recoil Back")}: <color=#E0C060>{horizRecoil:0}</color>{hDeltaStr}  |  {Loc.Eft("VELOCITY")}: {w.TotalVelocity:0} {Loc.Eft("m/s")}");
            }
            else if (item is Mod)
            {
                var (ergo, rec, acc, vel) = FastMenuWidgets.GetRecursiveModStats(item);
                var modStats = new List<string>();
                if (Mathf.Abs(ergo) > 0.01f || Mathf.Abs(dErgo) > 0.01f)
                {
                    string col = ergo > 0 ? "#7CC850" : (ergo < 0 ? "#E05050" : "#9E9888");
                    string sign = ergo > 0 ? "+" : "";
                    string de = Mathf.Abs(dErgo) > 0.01f ? $" (<color={(dErgo > 0 ? "#7CC850" : "#E05050")}>{(dErgo > 0 ? "+" : "")}{dErgo:0.#}</color>)" : "";
                    modStats.Add($"{Loc.Eft("ERGONOMICS")}: <color={col}>{sign}{ergo:0.#}</color>{de}");
                }
                if (Mathf.Abs(rec) > 0.01f || Mathf.Abs(dRecPct) > 0.01f)
                {
                    string col = rec < 0 ? "#7CC850" : (rec > 0 ? "#E05050" : "#9E9888");
                    string sign = rec > 0 ? "+" : "";
                    string dr = Mathf.Abs(dRecPct) > 0.01f ? $" (<color={(dRecPct < 0 ? "#7CC850" : "#E05050")}>{(dRecPct > 0 ? "+" : "")}{dRecPct:0.#}%</color>)" : "";
                    modStats.Add($"{Loc.Eft("RECOIL")}: <color={col}>{sign}{rec:0.#}%</color>{dr}");
                }
                if (acc != 0)
                {
                    string col = acc > 0 ? "#7CC850" : "#E05050";
                    string sign = acc > 0 ? "+" : "";
                    modStats.Add($"{Loc.Eft("ACCURACY")}: <color={col}>{sign}{acc}%</color>");
                }
                if (Mathf.Abs(vel) > 0.05f)
                {
                    string col = vel > 0 ? "#7CC850" : "#E05050";
                    string sign = vel > 0 ? "+" : "";
                    modStats.Add($"{Loc.Eft("VELOCITY")}: <color={col}>{sign}{vel:0.#}%</color>");
                }
                if (modStats.Count > 0)
                    lines.Add(string.Join("  |  ", modStats));
            }
            else if (item is Ammo ammo)
            {
                lines.Add($"{Loc.Eft("MAX AMMO DAMAGE")}: <color=#E0C060>{ammo.Damage}</color>  |  {Loc.Eft("AMMO PENETRATION POWER")}: <color=#7CC850>{ammo.PenetrationPower}</color>");
                lines.Add($"{Loc.T("Урон броне", "Armor damage")}: {ammo.ArmorDamage}%  |  {Loc.Eft("BULLET SPEED")}: {ammo.InitialSpeed:0} {Loc.Eft("m/s")}");
                if (ammo.FragmentationChance > 0f)
                    lines.Add($"{Loc.T("Шанс фрагментации", "Fragmentation chance")}: {ammo.FragmentationChance * 100f:0}%");
                if (ammo.HeavyBleedingDelta > 0f || ammo.LightBleedingDelta > 0f)
                    lines.Add($"{Loc.Eft("BLEEDING")}: {Loc.Eft("HeavyBleeding")} +{ammo.HeavyBleedingDelta * 100f:0}%, {Loc.Eft("LightBleeding")} +{ammo.LightBleedingDelta * 100f:0}%");
            }
            else if (item is Magazine mag)
            {
                string cnt = FastMenuWidgets.FormatMagazineCountText(CustomDragState.InvController, mag);
                lines.Add($"{Loc.Eft("Ammo")}: <color=#E0C060>{cnt}</color>");
            }

            var armor = item.GetItemComponent<ArmorComponent>();
            if (armor != null)
            {
                lines.Add($"{Loc.Eft("ARMOR CLASS")}: <color=#7CC850>{armor.ArmorClass}</color>  |  {Loc.Eft("MATERIAL")}: {armor.Template?.ArmorMaterial}");
                if (armor.SpeedPenalty != 0 || armor.MousePenalty != 0 || armor.WeaponErgonomicPenalty != 0)
                    lines.Add($"{Loc.Eft("CHANGE MOVEMENT SPEED")}: {armor.SpeedPenalty:+0.#;-0.#}%  |  {Loc.Eft("CHANGE TURNING SPEED")}: {armor.MousePenalty:+0.#;-0.#}%  |  {Loc.Eft("ERGONOMICS")}: {armor.WeaponErgonomicPenalty:+0.#;-0.#}");
            }

            var knife = item.GetItemComponent<KnifeComponent>();
            if (knife?.Template != null)
            {
                lines.Add($"{Loc.Eft("KNIFE HIT SLASH DAM")}: <color=#E0C060>{knife.Template.KnifeHitSlashDam}</color>  |  {Loc.Eft("KNIFE HIT STAB DAM")}: <color=#E0C060>{knife.Template.KnifeHitStabDam}</color>");
                if (knife.Template.KnifeHitRadius > 0f)
                    lines.Add($"{Loc.Eft("KNIFE HIT RADIUS")}: <color=#E0C060>{knife.Template.KnifeHitRadius:0.##} {Loc.Eft("arena/Leaderboard/m")}</color>");
            }

            var medKit = item.GetItemComponent<MedKitComponent>();
            if (medKit != null)
                lines.Add($"{Loc.Eft("HP RESOURCE")}: <color=#7CC850>{medKit.HpResource:0.#} / {medKit.MaxHpResource:0.#}</color>");

            string secUnit = Loc.Eft("sec", "сек", "sec");
            var healthEff = item.GetItemComponent<HealthEffectsComponent>();
            if (healthEff != null)
            {
                if (healthEff.UseTime > 0f)
                    lines.Add($"{Loc.Eft("USE TIME", "ВРЕМЯ ИСП.", "USE TIME")}: <color=#E0C060>{healthEff.UseTime:0.#} {secUnit}</color>");

                if (healthEff.DamageEffects != null && healthEff.DamageEffects.Count > 0)
                {
                    var treats = healthEff.DamageEffects.Keys.Select(FormatDamageEffectRu).ToList();
                    lines.Add($"{Loc.T("Лечит", "Removes")}: <color=#7CC850>{string.Join(", ", treats)}</color>");
                }

                if (healthEff.HealthEffects != null && healthEff.HealthEffects.Count > 0)
                {
                    foreach (var kv in healthEff.HealthEffects)
                    {
                        var spec = kv.Value;
                        if (spec == null || Mathf.Abs(spec.Value) < 0.0001f) continue;
                        string factorName = FormatHealthFactorName(kv.Key);
                        bool isGood = kv.Key == EHealthFactorType.Radiation || kv.Key == EHealthFactorType.Poisoning
                            ? spec.Value < 0f
                            : spec.Value > 0f;
                        string col = isGood ? "#7CC850" : "#E05050";
                        string sign = spec.Value > 0f ? "+" : "";
                        string durPart = spec.Duration > 0f ? $" ({spec.Duration:0.#} {secUnit})" : "";
                        lines.Add($"{factorName}: <color={col}>{sign}{spec.Value:0.##}</color>{durPart}");
                    }
                }
            }

            var stimComp = item.GetItemComponent<StimulatorBuffsComponent>();
            var buffSettings = stimComp?.BuffSettings;
            if (buffSettings != null && buffSettings.Length > 0)
            {
                lines.Add($"{Loc.T("Эффекты стимулятора", "Stimulator effects")}:");
                foreach (var buff in buffSettings)
                {
                    if (buff == null) continue;
                    string bLine = FormatStimulatorBuffLine(buff, secUnit);
                    if (!string.IsNullOrEmpty(bLine))
                        lines.Add(bLine);
                }
            }
            else if (healthEff != null && !string.IsNullOrEmpty(healthEff.StimulatorBuffs))
            {
                lines.Add($"{Loc.T("Эффекты стимулятора", "Stimulator effects")}: <color=#E0C060>{Loc.Eft(healthEff.StimulatorBuffs, healthEff.StimulatorBuffs, healthEff.StimulatorBuffs)}</color>");
            }

            var food = item.GetItemComponent<FoodDrinkComponent>();
            if (food != null && food.MaxResource > 0f)
                lines.Add($"{Loc.Eft("Resource")}: <color=#7CC850>{food.HpPercent:0.#} / {food.MaxResource:0.#}</color>");

            var key = item.GetItemComponent<KeyComponent>();
            if (key != null && key.Template != null && key.Template.MaximumNumberOfUsage > 0)
                lines.Add($"{Loc.Eft("key_uses")}: <color=#E0C060>{key.Template.MaximumNumberOfUsage - key.NumberOfUsages} / {key.Template.MaximumNumberOfUsage}</color>");

            var res = item.GetItemComponent<ResourceComponent>();
            if (res != null && res.MaxResource > 0f)
                lines.Add($"{Loc.Eft("Resource")}: <color=#E0C060>{res.Value:0.#} / {res.MaxResource:0.#}</color>");
            else if (item.GetItemComponent<RepairKitComponent>() is RepairKitComponent rk &&
                     item.Template is RepairKitTemplate rkTpl && rkTpl.MaxRepairResource > 0)
                lines.Add($"{Loc.Eft("Resource")}: <color=#E0C060>{rk.Resource:0.#} / {rkTpl.MaxRepairResource:0.#}</color>");

            var dogtag = item.GetItemComponent<DogtagComponent>();
            if (dogtag != null)
            {
                string nick = !string.IsNullOrEmpty(dogtag.Nickname) ? dogtag.Nickname : "—";
                string side = dogtag.Side.ToString().ToUpperInvariant();
                lines.Add($"{Loc.Eft("NICKNAME")}: <color=#E0C060>{nick}</color>  |  {Loc.Eft("LEVEL")}: <color=#7CC850>{dogtag.Level}</color>  |  {Loc.Eft("FACTION")}: {side}");
                if (!string.IsNullOrEmpty(dogtag.Status) || !string.IsNullOrEmpty(dogtag.KillerName))
                {
                    string statusLoc = !string.IsNullOrEmpty(dogtag.Status) ? dogtag.Status.Localized() : Loc.Eft("Killed");
                    string killInfo = $"{Loc.Eft("Status")}: <color=#E07060>{statusLoc}</color>";
                    if (!string.IsNullOrEmpty(dogtag.KillerName))
                        killInfo += $" — <color=#E0C060>{dogtag.KillerName}</color>";
                    if (!string.IsNullOrEmpty(dogtag.WeaponName))
                        killInfo += $" ({dogtag.WeaponName.Localized()})";
                    lines.Add(killInfo);
                }
                if (dogtag.Time != default)
                    lines.Add($"{Loc.Eft("TIMESTAMP")}: {dogtag.Time.ToLocalTime():dd.MM.yyyy HH:mm:ss}");
            }

            return string.Join("\n", lines);
        }

        private static string FormatFireModeRu(Weapon.EFireMode mode) => mode switch
        {
            Weapon.EFireMode.fullauto => Loc.Eft("fullauto"),
            Weapon.EFireMode.single => Loc.Eft("single"),
            Weapon.EFireMode.burst => Loc.Eft("burst"),
            Weapon.EFireMode.doublet => Loc.Eft("doublet"),
            Weapon.EFireMode.doubleaction => Loc.Eft("doubleaction"),
            Weapon.EFireMode.semiauto => Loc.Eft("semiauto"),
            _ => mode.ToString()
        };

        private static string FormatHealthFactorName(EHealthFactorType factor) => factor switch
        {
            EHealthFactorType.Health => Loc.Eft("Health"),
            EHealthFactorType.Hydration => Loc.Eft("HYDRATION"),
            EHealthFactorType.Energy => Loc.Eft("ENERGY"),
            EHealthFactorType.Radiation => Loc.Eft("DamageType_RadExposure"),
            EHealthFactorType.Temperature => Loc.Eft("BodyTemperature"),
            EHealthFactorType.Poisoning => Loc.Eft("DamageType_Poison"),
            _ => factor.ToString()
        };

        private static string FormatStimulatorBuffName(EffectsSettings.StimulatorSettings.StimulatorBuffSettings buff)
        {
            if (buff.BuffType == EStimulatorBuffType.SkillRate && !string.IsNullOrEmpty(buff.SkillName))
                return Loc.Eft(buff.SkillName);

            return buff.BuffType switch
            {
                EStimulatorBuffType.HealthRate => Loc.Eft("HealthRate"),
                EStimulatorBuffType.EnergyRate => Loc.Eft("EnergyRate"),
                EStimulatorBuffType.HydrationRate => Loc.Eft("HydrationRate"),
                EStimulatorBuffType.MaxStamina => Loc.Eft("MaxStamina"),
                EStimulatorBuffType.StaminaRate => Loc.Eft("StaminaRate"),
                EStimulatorBuffType.StomachBloodloss => Loc.Eft("StomachBloodloss"),
                EStimulatorBuffType.ContusionBlur => Loc.Eft("ContusionBlur"),
                EStimulatorBuffType.ContusionWiggle => Loc.Eft("ContusionWiggle"),
                EStimulatorBuffType.Pain => Loc.Eft("Pain"),
                EStimulatorBuffType.HandsTremor => Loc.Eft("HandsTremor"),
                EStimulatorBuffType.QuantumTunnelling => Loc.Eft("QuantumTunnelling"),
                EStimulatorBuffType.RemoveNegativeEffects => Loc.Eft("RemoveNegativeEffects"),
                EStimulatorBuffType.RemoveAllBuffs => Loc.Eft("RemoveAllBuffs"),
                EStimulatorBuffType.RemoveAllBloodLosses => Loc.Eft("Removeallbloodlosses"),
                EStimulatorBuffType.DamageModifier => Loc.Eft("DamageModifier"),
                EStimulatorBuffType.WeightLimit => Loc.Eft("WeightLimit"),
                EStimulatorBuffType.UnknownToxin => Loc.Eft("UnknownToxin"),
                EStimulatorBuffType.LethalToxin => Loc.T("Смертельный токсин", "Lethal toxin"),
                _ => !string.IsNullOrEmpty(buff.BuffName) ? Loc.Eft(buff.BuffName) : buff.BuffType.ToString()
            };
        }

        private static string FormatStimulatorBuffLine(EffectsSettings.StimulatorSettings.StimulatorBuffSettings buff, string secUnit)
        {
            bool zeroVal = Mathf.Abs(buff.Value) < 0.0001f;
            if (zeroVal && Mathf.Abs(buff.Delay) < 0.0001f && (buff.Duration <= 0f || buff.Duration >= 7200f))
                return "";

            string col = buff.IsBuff ? "#7CC850" : "#E05050";
            string name = FormatStimulatorBuffName(buff);
            if (zeroVal &&
                buff.BuffType != EStimulatorBuffType.RemoveAllBloodLosses &&
                buff.BuffType != EStimulatorBuffType.RemoveNegativeEffects &&
                buff.BuffType != EStimulatorBuffType.RemoveAllBuffs)
            {
                name = $"{Loc.Eft("Applies", "Вызывает", "Applies")} {name}";
            }

            string valStr = "";
            if (!zeroVal)
            {
                float v = buff.AbsoluteValue ? buff.Value : buff.Value * 100f;
                string sign = v > 0f ? "+" : "";
                string suffix = buff.AbsoluteValue ? "" : "%";
                valStr = $" <color={col}>{sign}{v:0.##}{suffix}</color>";
            }

            var meta = new List<string>(3);
            if (buff.Chance < 0.9999f)
                meta.Add($"{Loc.Eft("UI/ItemAttribute/Chance", "Шанс", "Chance")} {Mathf.RoundToInt(buff.Chance * 100f)}%");
            if (buff.Delay > 1f)
                meta.Add($"{Loc.Eft("Del.", "Зад.", "Del.")} {buff.Delay:0.#}{secUnit}");
            if (buff.Duration > 0f && buff.Duration < 7200f)
                meta.Add($"{Loc.Eft("Dur.", "Длит.", "Dur.")} {buff.Duration:0.#}{secUnit}");

            string metaStr = meta.Count > 0 ? $" <color=#9E9888>({string.Join(" / ", meta)})</color>" : "";
            return $"• <color={col}>{name}</color>{valStr}{metaStr}";
        }

        private static string FormatDamageEffectRu(EDamageEffectType eff) => eff switch
        {
            EDamageEffectType.LightBleeding => Loc.Eft("LightBleeding"),
            EDamageEffectType.HeavyBleeding => Loc.Eft("HeavyBleeding"),
            EDamageEffectType.Fracture => Loc.Eft("BrokenBone"),
            EDamageEffectType.Pain => Loc.Eft("Pain"),
            EDamageEffectType.DestroyedPart => Loc.T("Уничтоженная часть тела", "Destroyed body part"),
            EDamageEffectType.Contusion => Loc.Eft("Contusion"),
            EDamageEffectType.Intoxication => Loc.Eft("DamageType_Poison"),
            EDamageEffectType.LethalIntoxication => Loc.Eft("REMOVES TOXICATION"),
            EDamageEffectType.RadExposure => Loc.Eft("REMOVES RADIATION EXPOSURE"),
            _ => eff.ToString()
        };

        private void UpdateInfoDragDeltaText(Item? dragged, Slot? hoveredSlot)
        {
            if (_descTxt == null) return;
            if (dragged == null || _item is not CompoundItem ci || ReferenceEquals(dragged, _item))
            {
                _descTxt.text = _baseBodyText;
                return;
            }

            float dErgo = 0f, dRecPct = 0f, dWeight = 0f;
            bool hasDelta = false;

            // Case 1: Dragging an installed part OFF this inspected item -> show removal delta
            if (dragged.IsChildOf(ci))
            {
                var (remErgo, remRec, _, _) = FastMenuWidgets.GetRecursiveModStats(dragged);
                dErgo = -remErgo;
                dRecPct = -remRec;
                dWeight = -dragged.TotalWeight;
                hasDelta = true;
            }
            else
            {
                // Case 2: Dragging a compatible part onto this inspected item (hovered slot or first compatible unlocked slot)
                var allSlots = new List<Slot>();
                CollectSlotsRecursive(ci, allSlots);

                Slot? targetSlot = null;
                if (hoveredSlot != null && allSlots.Contains(hoveredSlot) && !hoveredSlot.Locked &&
                    hoveredSlot.Filters.CheckItemFilter(dragged) && !ReferenceEquals(hoveredSlot.ContainedItem, dragged))
                {
                    targetSlot = hoveredSlot;
                }
                else
                {
                    for (int i = 0; i < allSlots.Count; i++)
                    {
                        var s = allSlots[i];
                        if (s == null || s.Locked) continue;
                        if (ReferenceEquals(s.ContainedItem, dragged)) continue;
                        if (s.Filters.CheckItemFilter(dragged))
                        {
                            targetSlot = s;
                            break;
                        }
                    }
                }

                if (targetSlot != null)
                {
                    var existing = targetSlot.ContainedItem;
                    var (newErgo, newRec, _, _) = FastMenuWidgets.GetRecursiveModStats(dragged);
                    var (oldErgo, oldRec, _, _) = FastMenuWidgets.GetRecursiveModStats(existing);
                    dErgo = newErgo - oldErgo;
                    dRecPct = newRec - oldRec;
                    dWeight = dragged.TotalWeight - (existing != null ? existing.TotalWeight : 0f);
                    hasDelta = true;
                }
            }

            if (!hasDelta)
            {
                _descTxt.text = _baseBodyText;
                return;
            }

            string fullName = BuildInspectHeaderName(_item);
            string statsWithDelta = BuildDetailedStatsText(_item, dWeight, dErgo, dRecPct);
            string desc = Loc.ItemDesc(_item);
            _descTxt.text = string.IsNullOrEmpty(desc)
                ? (string.IsNullOrEmpty(statsWithDelta) ? fullName : $"{fullName}\n{statsWithDelta}")
                : $"{fullName}\n{statsWithDelta}\n\n<color=#B8B2A2>{desc}</color>";
        }

        private static List<string> GetCompatibleTemplateIdsForSlot(Slot slot)
        {
            var result = new List<string>();
            if (slot?.Filters == null) return result;
            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            if (factory == null) return result;

            var allowedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var excludedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < slot.Filters.Length; i++)
            {
                var f = slot.Filters[i];
                if (f?.Filter != null)
                {
                    for (int j = 0; j < f.Filter.Length; j++)
                        allowedRoots.Add(f.Filter[j].ToString());
                }
                if (f?.ExcludedFilter != null)
                {
                    for (int j = 0; j < f.ExcludedFilter.Length; j++)
                        excludedRoots.Add(f.ExcludedFilter[j].ToString());
                }
            }
            if (allowedRoots.Count == 0) return result;

            foreach (var kv in factory.ItemTemplates)
            {
                var tpl = kv.Value;
                if (tpl == null || tpl._type != NodeType.Item || tpl.QuestItem) continue;
                string id = kv.Key.ToString();
                if (excludedRoots.Contains(id)) continue;

                bool matched = false;
                bool excluded = false;
                string? cur = id;
                int guard = 0;
                while (!string.IsNullOrEmpty(cur) && guard++ < 16)
                {
                    if (excludedRoots.Contains(cur)) { excluded = true; break; }
                    if (allowedRoots.Contains(cur)) matched = true;
                    if (!factory.ItemTemplates.TryGetValue(cur, out var pt) || pt == null) break;
                    cur = pt.ParentId;
                }
                if (!matched || excluded) continue;
                result.Add(id);
            }
            return result;
        }

        private static void CollectSlotsRecursive(CompoundItem parent, List<Slot> result)
        {
            if (parent == null) return;
            if (parent is Weapon wp && wp.Chambers != null)
            {
                foreach (var ch in wp.Chambers)
                {
                    if (ch != null) result.Add(ch);
                }
            }
            if (parent.Slots == null) return;
            foreach (var slot in parent.Slots.Where(s => s != null).OrderBy(s => s.Locked ? 1 : 0))
            {
                result.Add(slot);
                if (!FastMenuWidgets.IsBackpackWeaponSlot(slot) && slot.ContainedItem is CompoundItem sub)
                    CollectSlotsRecursive(sub, result);
            }
        }

        public void Refresh()
        {
            var activeLoot = InRaidInventoryHUD.ActiveLootContainer;
            if (_invController?.Inventory != null && _item != null &&
                !(activeLoot != null && _item == activeLoot) &&
                !(CustomDragState.IsActuallyInRaid && InRaidInventoryHUD.IsReachableFloorVicinityItem(_item)) &&
                !_item.GetAllParentItems().Any(p => p == _invController.Inventory.Stash ||
                                                    p == _invController.Inventory.Equipment ||
                                                    (activeLoot != null && p == activeLoot)))
            {
                Destroy(gameObject);
                return;
            }

            var slots = new List<Slot>();
            if (_item is CompoundItem rootComp)
                CollectSlotsRecursive(rootComp, slots);

            Slot? bpSideSlot = null;
            if (_item is Backpack && FastMenuWidgets.IsBackpackGunSlotModInstalled)
            {
                bpSideSlot = slots.FirstOrDefault(s => FastMenuWidgets.IsBackpackWeaponSlot(s));
                if (bpSideSlot != null)
                    slots.Remove(bpSideSlot);
            }

            float packW = 0f, packH = 0f;
            List<(EFT.InventoryLogic.Grid Grid, float X, float Y, float W, float H)>? packed = null;
            if (_item is CompoundItem contItem && contItem.Grids != null && contItem.Grids.Length > 0)
            {
                packed = FastMenuWidgets.PackContainerGrids(contItem, CellSize, 920f, 6f, out packW, out packH);
            }

            RebuildLayoutAndSize(slots.Count, packW, packH, hasBpSideSlot: bpSideSlot != null);

            bool isOwnedInMenu = !CustomDragState.IsActuallyInRaid && _invController != null && _item != null &&
                ReferenceEquals(_item.Owner, _invController) &&
                _item.GetAllParentItems().Any(p => p == _invController.Inventory?.Stash || p == _invController.Inventory?.Equipment);

            if (_bpSideHostRt != null)
            {
                for (int i = _bpSideHostRt.childCount - 1; i >= 0; i--)
                    Destroy(_bpSideHostRt.GetChild(i).gameObject);
                if (bpSideSlot != null)
                    RenderBackpackSideSlot(bpSideSlot, isOwnedInMenu);
            }

            if (_slotsContent != null)
            {
                for (int i = _slotsContent.childCount - 1; i >= 0; i--)
                    Destroy(_slotsContent.GetChild(i).gameObject);

                foreach (var slot in slots)
                {
                    var capturedSlot = slot;
                    var tile = FastMenuWidgets.CreatePanel($"Slot_{slot.ID}", _slotsContent, Vector2.zero, Vector2.one,
                        FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);

                    string slotLabel = FastMenuWidgets.GetSlotDisplayLabel(slot);

                    var contained = slot.ContainedItem;
                    if (contained != null && slot.Locked)
                    {
                        FastMenuWidgets.CreateText(tile.transform, _font, slotLabel, 12f,
                            new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.98f),
                            TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                    }
                    if (contained != null)
                    {
                        bool slotUnknown = InRaidInventoryHUD.IsItemUnknownInRaid(contained);
                        var lockedAc = slot.Locked ? contained.GetItemComponent<ArmorComponent>() : null;
                        if (lockedAc != null)
                        {
                            // Semi-transparent real icon of built-in armor insert (helmet TOP/NAPE/EARS, soft armor)
                            var lIconGo = FastMenuWidgets.CreateRect("LockedIcon", tile.transform,
                                new Vector2(0.08f, 0.16f), new Vector2(0.92f, 0.80f), new Color(1f, 1f, 1f, 0.48f));
                            var lImg = lIconGo.GetComponent<Image>();
                            lImg.preserveAspect = true;
                            lImg.raycastTarget = false;
                            CustomDragState.BindItemIcon(lImg, contained);

                            var lRep = contained.GetItemComponent<RepairableComponent>();
                            string clsTxt = lRep != null
                                ? $"<size=12><color=#C8CDD2>{lRep.Durability:0}/{lRep.MaxDurability:0}</color></size>"
                                : $"<size=14><color=#D8DCE0>{lockedAc.ArmorClass}</color></size>";
                            var lTxt = FastMenuWidgets.CreateText(tile.transform, _font, clsTxt, 12f,
                                new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.30f),
                                TextAlignmentOptions.BottomRight, FastMenuWidgets.TextBeige);
                            FastMenuWidgets.ApplyItemTextShadow(lTxt, _font);
                            lTxt.raycastTarget = false;
                            FastMenuWidgets.AttachArmorClassBadge(tile.transform, contained, _font, 12f);
                        }
                        else if (slotUnknown && Container != null)
                        {
                            var unkGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                                new Vector2(0.08f, 0.22f), new Vector2(0.92f, 0.78f), new Color(0.05f, 0.05f, 0.05f, 0.92f));
                            unkGo.GetComponent<Image>().raycastTarget = false;
                            FastMenuWidgets.CreateText(tile.transform, _font, "?", 18f,
                                new Vector2(0.04f, 0.20f), new Vector2(0.96f, 0.78f),
                                TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                            FastMenuWidgets.CreateText(tile.transform, _font,
                                InRaidInventoryHUD.IsItemActivelySearching(contained.Id) ? Loc.T("Поиск...", "Searching...") : Loc.Eft("Unknown"), 8.5f,
                                new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.22f),
                                TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                            if (InRaidInventoryHUD.IsItemActivelySearching(contained.Id))
                                InRaidInventoryHUD.AttachSearchProgressBar(tile.transform, contained);
                            var capUnknown = contained;
                            var btn = tile.AddComponent<Button>();
                            btn.transition = Selectable.Transition.None;
                            btn.onClick.AddListener(() => InRaidInventoryHUD.PrioritizeSearchItem(capUnknown, Container));
                        }
                        else
                        {
                            var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                                new Vector2(0.08f, 0.22f), new Vector2(0.92f, 0.78f), Color.white);
                            var iimg = iconGo.GetComponent<Image>();
                            iimg.preserveAspect = true;
                            iimg.raycastTarget = false;
                            CustomDragState.BindItemIcon(iimg, contained);
                            FastMenuWidgets.AttachArmorClassBadge(tile.transform, contained, _font, 12f);
                            FastMenuWidgets.AttachShortNameBadge(tile.transform, contained, _font);

                            var plateRep = contained.GetItemComponent<RepairableComponent>();
                            bool isArmorPlate = contained is EFT.InventoryLogic.ArmorPlate;
                            if (plateRep != null)
                            {
                                var pRepTxt = FastMenuWidgets.CreateText(tile.transform, _font, $"{plateRep.Durability:0}/{plateRep.MaxDurability:0}", 12f,
                                    isArmorPlate ? new Vector2(0.06f, 0.02f) : new Vector2(0.45f, 0.21f),
                                    isArmorPlate ? new Vector2(0.94f, 0.24f) : new Vector2(0.95f, 0.37f),
                                    TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                                FastMenuWidgets.ApplyItemTextShadow(pRepTxt, _font);
                                pRepTxt.raycastTarget = false;
                            }

                            if (!isArmorPlate)
                            {
                                FastMenuWidgets.CreateText(tile.transform, _font, Loc.ItemShortName(contained), 12f,
                                    new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.22f),
                                    TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
                            }

                            if (_invController != null && !slot.Locked && !CustomDragState.IsWeaponModBlockedInRaid(_invController, slot, contained))
                            {
                                var drag = tile.AddComponent<CustomDraggableItem>();
                                drag.Item = contained;
                                drag.Rotation = ItemRotation.Horizontal;
                                drag.IconImage = iimg;
                                drag.CanvasRoot = _canvasRoot;
                                drag.InvController = _invController;
                                drag.Font = _font;
                                drag.IsCharacterView = true;
                            }
                            else
                            {
                                var ro = tile.AddComponent<CustomReadOnlyInspectTile>();
                                ro.Item = contained;
                                ro.CanvasRoot = _canvasRoot;
                                ro.Font = _font;
                            }
                        }
                    }
                    else
                    {
                        var emptySprite = FastMenuWidgets.GetEmptySlotIconSprite(slot);
                        if (emptySprite != null)
                        {
                            var eIconGo = FastMenuWidgets.CreateRect("EmptySlotIcon", tile.transform,
                                new Vector2(0.14f, 0.16f), new Vector2(0.86f, 0.76f), new Color(0.80f, 0.82f, 0.85f, 0.42f));
                            var eImg = eIconGo.GetComponent<Image>();
                            eImg.sprite = emptySprite;
                            eImg.preserveAspect = true;
                            eImg.raycastTarget = false;
                        }
                        var emptyLbl = FastMenuWidgets.CreateText(tile.transform, _font, slotLabel, 11f,
                            new Vector2(0.04f, emptySprite != null ? 0.70f : 0.15f),
                            new Vector2(0.96f, emptySprite != null ? 0.98f : 0.85f),
                            TextAlignmentOptions.Center, new Color(0.56f, 0.58f, 0.62f, 0.90f));
                        emptyLbl.enableWordWrapping = true;
                    }

                    if (_invController != null)
                    {
                        if (!slot.Locked && !CustomDragState.IsArmorPlateBlockedInRaid(_invController, capturedSlot, capturedSlot.ContainedItem))
                        {
                            var sh = tile.AddComponent<CustomSlotDragHighlight>();
                            sh.Slot = capturedSlot;
                            sh.InvController = _invController;
                            sh.TargetBg = tile.GetComponent<Image>();
                            sh.TargetOutline = tile.GetComponent<Outline>();
                            sh.NormalColor = FastMenuWidgets.SlotBg;
                            sh.NormalBorderColor = FastMenuWidgets.BorderOlive;
                        }
                        var dz = tile.AddComponent<CustomDropZone>();
                        dz.OnDropAction = ped =>
                        {
                            FastMenuWidgets.HideTooltip();
                            var dragged = CustomDragState.DraggedItem;
                            if (dragged == null || capturedSlot.Locked) return;
                            if (CustomDragState.IsWeaponModBlockedInRaid(_invController, capturedSlot, dragged)) return;
                            if (capturedSlot.ContainedItem != null)
                            {
                                var existing = capturedSlot.ContainedItem;
                                if (CustomDragState.IsWeaponModBlockedInRaid(_invController, capturedSlot, existing)) return;
                                if (ReferenceEquals(dragged, existing) || dragged.CurrentAddress == null) return;
                                if (!capturedSlot.Filters.CheckItemFilter(dragged))
                                {
                                    if (CustomDragState.TryDropOnOccupiedSlotContent(_invController, existing, dragged))
                                    {
                                        InvalidateItemAndParents(capturedSlot.ParentItem);
                                        Refresh();
                                    }
                                    return;
                                }
                                bool bpSlotSwap = FastMenuWidgets.IsItemOrSlotInBackpackWeapon(capturedSlot.ParentItem, capturedSlot) ||
                                                  FastMenuWidgets.IsItemOrSlotInBackpackWeapon(dragged, dragged.Parent?.Container as Slot);
                                var swapRes = ItemManipulator.Swap(dragged, capturedSlot.CreateItemAddress(), existing, dragged.CurrentAddress, _invController, true);
                                ModTrace.Log("SWAP_PLATE", $"slot={capturedSlot.ID} dragged={dragged.LocalizedShortName()} existing={existing.LocalizedShortName()} succeed={swapRes.Succeeded}");
                                if (swapRes.Succeeded)
                                {
                                    var floorSrcRoot = CustomDragState.IsActuallyInRaid ? InRaidInventoryHUD.FindRootFloorItem(dragged) : null;
                                    var floorDstRoot = CustomDragState.IsActuallyInRaid ? InRaidInventoryHUD.FindRootFloorItem(capturedSlot.ParentItem) : null;
                                    CustomDragState.EndDrag();
                                    _ = _invController.TryRunNetworkTransaction(swapRes, null);
                                    InvalidateItemAndParents(capturedSlot.ParentItem);
                                    if (bpSlotSwap) FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                                    if (floorSrcRoot != null) InRaidInventoryHUD.RefreshFloorItemVisuals(floorSrcRoot);
                                    if (floorDstRoot != null && floorDstRoot != floorSrcRoot) InRaidInventoryHUD.RefreshFloorItemVisuals(floorDstRoot);
                                    CustomDragState.OnRefreshRequested?.Invoke();
                                }
                                return;
                            }
                            if (!capturedSlot.CanAccept(dragged)) return;
                            if (dragged is Ammo stAmmo && stAmmo.StackObjectsCount > 1 && capturedSlot.ParentItem is Weapon)
                            {
                                var spRes = ItemManipulator.SplitExact(stAmmo, 1, capturedSlot.CreateItemAddress(), _invController, _invController, true);
                                if (spRes.Succeeded)
                                {
                                    if (capturedSlot.ParentItem is Weapon cw)
                                        RaidMagAmmoKnowledge.RecordKnownChamber(cw);
                                    CustomDragState.EndDrag();
                                    _ = _invController.TryRunNetworkTransaction(spRes, null);
                                    Refresh();
                                    CustomDragState.OnRefreshRequested?.Invoke();
                                }
                                return;
                            }
                            if (CustomDragState.TryMove(_invController, dragged, capturedSlot.CreateItemAddress()))
                            {
                                InvalidateItemAndParents(capturedSlot.ParentItem);
                                var floorDstRoot = CustomDragState.IsActuallyInRaid ? InRaidInventoryHUD.FindRootFloorItem(capturedSlot.ParentItem) : null;
                                if (floorDstRoot != null) InRaidInventoryHUD.RefreshFloorItemVisuals(floorDstRoot);
                                RefreshAllOpen();
                            }
                        };

                        var hoverSlot = tile.AddComponent<CustomSlotHoverHandler>();
                        hoverSlot.Slot = capturedSlot;
                        hoverSlot.CanvasRoot = _canvasRoot;
                        hoverSlot.Font = _font;
                        if (contained == null && !slot.Locked && isOwnedInMenu)
                        {
                            string capturedLabel = slotLabel;
                            hoverSlot.OnEmptySlotLeftClick = () =>
                            {
                                CustomMedicineWindow.OpenCustomSlot(
                                    capturedSlot,
                                    $"{Loc.ItemShortName(_item!)} — {capturedLabel}",
                                    _invController!,
                                    _canvasRoot,
                                    _font,
                                    CustomDragState.EftSession?.Profile,
                                    () => { if (this != null) Refresh(); });
                            };
                        }
                    }
                }
            }

            // Grids
            _gridViews.Clear();
            if (_gridsHostRt != null)
            {
                bool useModularVest = ModularInventoryLayout.IsModularContainer(_item) && packed != null && packed.Count > 0;
                for (int i = _gridsHostRt.childCount - 1; i >= 0; i--)
                {
                    var child = _gridsHostRt.GetChild(i);
                    // Preserve polygonal fill/border graphics across refreshes so Unity's deferred Destroy never wipes them out
                    if (useModularVest && (child.name == "ModularPolyFill" || child.name == "ModularPolyBorder"))
                        continue;
                    Destroy(child.gameObject);
                }

                var winBg = GetComponent<Image>();
                var winOutl = GetComponent<Outline>();
                var existingHost = _gridsHostRt.GetComponent<ModularLayoutHost>();

                // Always hide outer rectangular window backdrop for structured items (including folded items showing only InfoHost)
                // so each section (Info, Slots/Plates, Grids) is hugged cleanly by its own frame without extra background boxes.
                bool hideOuterBox = _item is CompoundItem && (slots.Count > 0 || (packed != null && packed.Count > 0) || _showInfo);
                if (hideOuterBox)
                {
                    if (winBg != null)
                    {
                        winBg.color = Color.clear;
                        winBg.raycastTarget = false;
                    }
                    if (winOutl != null) winOutl.enabled = false;
                }
                else
                {
                    if (winBg != null)
                    {
                        winBg.color = new Color(0.05f, 0.055f, 0.06f, 0.98f);
                        winBg.raycastTarget = true;
                    }
                    if (winOutl != null) winOutl.enabled = true;
                }

                if (useModularVest && packed != null && _item is CompoundItem vestContainer)
                {
                    var gHostBg = _gridsHostRt.GetComponent<Image>();
                    var gHostOutl = _gridsHostRt.GetComponent<Outline>();
                    if (gHostBg != null) gHostBg.color = Color.clear;
                    if (gHostOutl != null) gHostOutl.enabled = false;

                    var modHost = existingHost ?? _gridsHostRt.gameObject.AddComponent<ModularLayoutHost>();
                    modHost.ScopeKey = !string.IsNullOrEmpty(_item.StringTemplateId) ? _item.StringTemplateId : _item.Id;
                    modHost.FillColor = new Color(0.04f, 0.045f, 0.05f, 0.95f);
                    modHost.BorderColor = FastMenuWidgets.BorderOlive;
                    modHost.BorderThickness = 1.5f;
                    modHost.OnEditStateChanged = isEditing => ModularInventoryLayout.ApplyEditButtonStyle(_modEditBtn, isEditing);
                    var winRt = GetComponent<RectTransform>();
                    int vestSlotCount = slots.Count;
                    string vestBodyText = _baseBodyText;
                    bool showInfoNow = _showInfo;
                    modHost.OnBoundsChanged = bounds =>
                    {
                        if (winRt == null || _gridsHostRt == null) return;
                        float topPad = Mathf.Max(0f, bounds.yMax);
                        float gwTotal = Math.Max(1f, bounds.xMax);
                        float ghTotal = Math.Max(1f, -bounds.yMin);
                        float neededW = Math.Max(290f, gwTotal + 24f);

                        // Dynamically reflow Info box & Plates/Slots flush against Header (pixel-exact edge-to-edge)
                        float curY = -30f;
                        if (showInfoNow && _infoHostRt != null && _descTxt != null)
                        {
                            float infoW = neededW - 24f;
                            float textW = Math.Max(140f, infoW - 16f);
                            float textH = Mathf.Ceil(_descTxt.GetPreferredValues(vestBodyText, textW, 0f).y) + 14f;
                            _infoHostRt.anchoredPosition = new Vector2(0f, curY);
                            _infoHostRt.sizeDelta = new Vector2(infoW, Math.Max(28f, textH));
                            curY -= Math.Max(28f, textH);
                        }

                        if (vestSlotCount > 0 && _slotsHostRt != null && _slotsGlg != null)
                        {
                            const float scW = 92f;
                            const float scH = 82f;
                            const float sGap = 5f;
                            float availW = Math.Max(scW + 12f, neededW - 24f);
                            int fitCols = Math.Max(1, Mathf.FloorToInt((availW - 12f + sGap) / (scW + sGap)));
                            int cols = Math.Clamp(fitCols, 1, Math.Min(8, vestSlotCount));
                            if (vestSlotCount <= cols) cols = vestSlotCount;
                            _slotsGlg.constraintCount = cols;
                            int rows = (vestSlotCount + cols - 1) / cols;
                            float sGridW = cols * scW + Math.Max(0, cols - 1) * sGap + 12f;
                            float sGridH = rows * scH + Math.Max(0, rows - 1) * sGap + 12f;
                            neededW = Math.Max(neededW, sGridW + 24f);
                            _slotsHostRt.anchoredPosition = new Vector2(0f, curY);
                            _slotsHostRt.sizeDelta = new Vector2(sGridW, sGridH);
                            curY -= sGridH;
                        }

                        _gridsHostRt.anchoredPosition = new Vector2(0f, curY - topPad);
                        _gridsHostRt.sizeDelta = new Vector2(gwTotal, ghTotal);
                        float neededH = (-(curY - topPad)) + ghTotal + 6f;
                        if (Mathf.Abs(winRt.sizeDelta.x - neededW) > 0.5f || Mathf.Abs(winRt.sizeDelta.y - neededH) > 0.5f)
                        {
                            winRt.sizeDelta = new Vector2(neededW, neededH);
                            CustomWindowDragHeader.ClampToScreen(winRt);
                        }
                    };
                    modHost.ClearBlocks();

                    ModularInventoryLayout.ApplyEditButtonStyle(_modEditBtn, ModularInventoryLayout.IsEditMode(modHost.ScopeKey));

                    foreach (var (grid, gx, gy, gw, gh) in packed)
                    {
                        var modGo = new GameObject($"ModBlock_{grid.ID}", typeof(RectTransform));
                        modGo.transform.SetParent(_gridsHostRt, false);
                        var modRt = modGo.GetComponent<RectTransform>();
                        modRt.anchorMin = new Vector2(0f, 1f);
                        modRt.anchorMax = new Vector2(0f, 1f);
                        modRt.pivot = new Vector2(0f, 1f);

                        var gridGo = new GameObject($"Grid_{grid.ID}", typeof(RectTransform), typeof(Image), typeof(Outline));
                        gridGo.transform.SetParent(modGo.transform, false);
                        var grt = gridGo.GetComponent<RectTransform>();
                        grt.anchorMin = new Vector2(0f, 1f);
                        grt.anchorMax = new Vector2(0f, 1f);
                        grt.pivot = new Vector2(0f, 1f);
                        grt.anchoredPosition = Vector2.zero;
                        grt.sizeDelta = new Vector2(gw, gh);

                        var gimg = gridGo.GetComponent<Image>();
                        gimg.sprite = CustomDragState.GetGridCellSprite();
                        gimg.type = Image.Type.Tiled;
                        gimg.pixelsPerUnitMultiplier = 64f / CellSize;
                        gimg.color = Color.white;
                        var goutl = gridGo.GetComponent<Outline>();
                        if (goutl != null) goutl.enabled = false;
                        FastMenuWidgets.AttachCrispRectBorder(gridGo.transform, FastMenuWidgets.SubGridBorder, 1f);

                        if (_invController != null)
                        {
                            var capturedGrid = grid;
                            gridGo.AddComponent<CustomDropZone>().OnDropAction = ped => TryDropInGrid(capturedGrid, grt, ped);
                            var boxSel = gridGo.AddComponent<CustomBoxSelectArea>();
                            boxSel.GridRect = grt;
                            boxSel.InvController = _invController;
                        }

                        foreach (var kv in grid.ItemCollection)
                            SpawnGridItemTile(vestContainer, grid, grt, kv.Key, kv.Value);

                        var prevGo = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
                        prevGo.transform.SetParent(grt, false);
                        var prt = prevGo.GetComponent<RectTransform>();
                        prt.anchorMin = new Vector2(0f, 1f);
                        prt.anchorMax = new Vector2(0f, 1f);
                        prt.pivot = new Vector2(0f, 1f);
                        var pimg = prevGo.GetComponent<Image>();
                        pimg.raycastTarget = false;
                        prevGo.SetActive(false);

                        _gridViews.Add((grid, grt, prt, pimg));

                        modHost.RegisterBlock(grid.ID, modRt, new Vector2(gx, -gy), new Vector2(gw, gh));
                    }

                    modHost.FinalizeAndResolveOverlaps();
                }
                else
                {
                    if (existingHost != null) Destroy(existingHost);

                    if (packed != null && _item is CompoundItem container)
                    {
                        float framePad = hideOuterBox ? ModularInventoryLayout.EffectivePadding : 0f;
                        foreach (var (grid, gx, gy, gw, gh) in packed)
                        {
                            var gridGo = new GameObject($"Grid_{grid.ID}", typeof(RectTransform), typeof(Image), typeof(Outline));
                            gridGo.transform.SetParent(_gridsHostRt, false);
                            var grt = gridGo.GetComponent<RectTransform>();
                            grt.anchorMin = new Vector2(0f, 1f);
                            grt.anchorMax = new Vector2(0f, 1f);
                            grt.pivot = new Vector2(0f, 1f);
                            grt.anchoredPosition = new Vector2(gx + framePad, -(gy + framePad));
                            grt.sizeDelta = new Vector2(gw, gh);

                            var gimg = gridGo.GetComponent<Image>();
                            gimg.sprite = CustomDragState.GetGridCellSprite();
                            gimg.type = Image.Type.Tiled;
                            gimg.pixelsPerUnitMultiplier = 64f / CellSize;
                            gimg.color = Color.white;
                            var goutl = gridGo.GetComponent<Outline>();
                            if (goutl != null) goutl.enabled = false;
                            FastMenuWidgets.AttachCrispRectBorder(gridGo.transform, FastMenuWidgets.SubGridBorder, 1f);

                            if (_invController != null)
                            {
                                var capturedGrid = grid;
                                gridGo.AddComponent<CustomDropZone>().OnDropAction = ped => TryDropInGrid(capturedGrid, grt, ped);
                                var boxSel = gridGo.AddComponent<CustomBoxSelectArea>();
                                boxSel.GridRect = grt;
                                boxSel.InvController = _invController;
                            }

                            foreach (var kv in grid.ItemCollection)
                                SpawnGridItemTile(container, grid, grt, kv.Key, kv.Value);

                            var prevGo = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
                            prevGo.transform.SetParent(grt, false);
                            var prt = prevGo.GetComponent<RectTransform>();
                            prt.anchorMin = new Vector2(0f, 1f);
                            prt.anchorMax = new Vector2(0f, 1f);
                            prt.pivot = new Vector2(0f, 1f);
                            var pimg = prevGo.GetComponent<Image>();
                            pimg.raycastTarget = false;
                            prevGo.SetActive(false);

                            _gridViews.Add((grid, grt, prt, pimg));
                        }

                        // Attach crisp outer border AFTER grid children with matching resolution-scaled padding
                        if (hideOuterBox)
                        {
                            _gridsHostRt.sizeDelta = new Vector2(packW + framePad * 2f, packH + framePad * 2f);
                            var gHostBg = _gridsHostRt.GetComponent<Image>() ?? _gridsHostRt.gameObject.AddComponent<Image>();
                            gHostBg.color = new Color(0.04f, 0.045f, 0.05f, 0.95f);
                            gHostBg.raycastTarget = false;
                            var gHostOutl = _gridsHostRt.GetComponent<Outline>();
                            if (gHostOutl != null) gHostOutl.enabled = false;
                            FastMenuWidgets.AttachCrispRectBorder(_gridsHostRt, FastMenuWidgets.BorderOlive, 1.5f);
                        }
                    }
                }
            }
        }

        private void SpawnGridItemTile(CompoundItem container, EFT.InventoryLogic.Grid grid, RectTransform gridRt, Item item, LocationInGrid loc)
        {
            var sz = item.CalculateCellSize();
            int w = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
            int h = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;

            if (InRaidInventoryHUD.IsOpen && InRaidInventoryHUD.IsItemUnknownInRaid(item))
            {
                var unkTile = FastMenuWidgets.CreatePanel($"Unknown_{item.Id}", gridRt,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Color(0.03f, 0.035f, 0.04f, 0.98f), new Color(0.28f, 0.28f, 0.30f, 0.85f));
                var utrt = unkTile.GetComponent<RectTransform>();
                utrt.pivot = new Vector2(0f, 1f);
                utrt.sizeDelta = new Vector2(w * CellSize - 2f, h * CellSize - 2f);
                utrt.anchoredPosition = new Vector2(loc.x * CellSize + 1f, -loc.y * CellSize - 1f);
                var qTmp = FastMenuWidgets.CreateText(unkTile.transform, _font, "?", 16f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                qTmp.raycastTarget = false;

                if (InRaidInventoryHUD.IsItemActivelySearching(item.Id))
                    InRaidInventoryHUD.AttachSearchProgressBar(unkTile.transform, item);

                var unkBtn = unkTile.AddComponent<Button>();
                unkBtn.transition = Selectable.Transition.None;
                unkBtn.onClick.AddListener(() => InRaidInventoryHUD.PrioritizeSearchItem(item, container));
                return;
            }

            var tile = new GameObject($"Item_{item.Id}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(CanvasGroup));
            tile.transform.SetParent(gridRt, false);
            var rt = tile.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w * CellSize - 2f, h * CellSize - 2f);
            rt.anchoredPosition = new Vector2(loc.x * CellSize + 1f, -loc.y * CellSize - 1f);

            tile.GetComponent<Image>().color = FastMenuWidgets.GetItemTileBackgroundColor(item);
            var outl = tile.GetComponent<Outline>();
            outl.effectColor = FastMenuWidgets.GetItemBorderColor(item);
            outl.effectDistance = new Vector2(1f, -1f);

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(tile.transform, false);
            var irt = iconGo.GetComponent<RectTransform>();
            FastMenuWidgets.ApplyIconRotation(irt, loc.r, w, h, CellSize);
            var iconImg = iconGo.GetComponent<Image>();
            bool isFoldedSubTile = FoldableContainersSupport.IsFolded(item);
            // Compress icon into the collapsed Width x 1 tile when folded
            iconImg.preserveAspect = !isFoldedSubTile;
            iconImg.raycastTarget = false;
            bool examined = _invController == null || _invController.Examined(item);
            CustomDragState.BindItemIcon(iconImg, item);
            if (isFoldedSubTile)
                iconImg.color = new Color(0.82f, 0.88f, 0.92f, 0.95f);
            if (examined)
            {
                FastMenuWidgets.AttachArmorClassBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachShortNameBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachFirBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachPinLockBadge(tile.transform, item);
                FastMenuWidgets.AttachHasItemsInsideBadge(tile.transform, item, _font);

                if (item is Weapon wepCont)
                {
                    FastMenuWidgets.AttachWeaponDurabilityAndAmmo(tile.transform, _font, _invController, wepCont, 12f, false);
                }
                else
                {
                    var badge = FastMenuWidgets.GetItemBottomRightBadge(_invController, item);
                    if (badge.HasValue)
                    {
                        FastMenuWidgets.CreateText(tile.transform, _font, badge.Value.Text, 12f,
                            new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.30f),
                            TextAlignmentOptions.BottomRight, badge.Value.Color);
                    }
                    if (item is Magazine mgCont && InRaidInventoryHUD.GetMagCheckProgress(mgCont.Id) >= 0f &&
                        _invController != null && !_invController.CheckedMagazine(mgCont) &&
                        InRaidInventoryHUD.GetActiveMagCheckHudInfo().MagId == mgCont.Id)
                    {
                        var mbar = tile.AddComponent<InRaidMagCheckProgressBar>();
                        mbar.MagId = mgCont.Id;
                    }
                }
            }
            else
            {
                iconImg.color = new Color(0.05f, 0.05f, 0.05f, 0.92f);
                FastMenuWidgets.CreateText(tile.transform, _font, "?", 18f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
            }

            if (_invController != null)
            {
                var drag = tile.AddComponent<CustomDraggableItem>();
                drag.Item = item;
                drag.Rotation = loc.r;
                drag.IconImage = iconImg;
                drag.CanvasRoot = _canvasRoot;
                drag.InvController = _invController;
                drag.Font = _font;

                var capturedTarget = item;
                tile.AddComponent<CustomDropZone>().OnDropAction = ped =>
                {
                    var dragged = CustomDragState.DraggedItem;
                    if (dragged == null || _invController == null) return;
                    if (CustomDragState.TryDropOnItem(_invController, dragged, capturedTarget))
                    {
                        Refresh();
                    }
                    else
                    {
                        TryDropInGrid(grid, gridRt, ped);
                    }
                };
            }
            else
            {
                var ro = tile.AddComponent<CustomReadOnlyInspectTile>();
                ro.Item = item;
                ro.CanvasRoot = _canvasRoot;
                ro.Font = _font;
            }
        }

        private void TryDropInGrid(EFT.InventoryLogic.Grid grid, RectTransform gridRt, PointerEventData ped)
        {
            var dragged = CustomDragState.DraggedItem;
            if (dragged == null || _invController == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(gridRt, ped.position, ped.pressEventCamera, out var localPt))
                return;
            if (localPt.x < 0 || localPt.x > grid.GridWidth * CellSize || localPt.y > 0) return;

            var (tx, ty) = CustomDragState.ComputeTopLeftCell(localPt, CellSize, grid.GridWidth, grid.GridHeight, dragged, CustomDragState.DragRotation);
            if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1)
            {
                CustomDragState.TryDropGroupOnGrid(_invController, CustomDragState.DraggedGroup.ToList(), grid, tx, ty, CustomDragState.DragRotation);
                return;
            }
            var addr = grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
            var srcContainer = dragged.Parent?.Container?.ParentItem;
            bool sameContainer = srcContainer == _item;
            CustomInspectWindow? srcWin = null;
            bool bothOpen = srcContainer != null && OpenWindows.TryGetValue(srcContainer.Id, out srcWin) && srcWin != null;
            bool fastLocal = sameContainer || bothOpen;
            if (fastLocal) CustomDragState.SuppressCharRefresh = true;
            bool ok = CustomDragState.TryMove(_invController, dragged, addr, simulate: false, skipRefresh: fastLocal);
            CustomDragState.SuppressCharRefresh = false;
            if (ok)
            {
                Refresh();
                if (!sameContainer && bothOpen && srcWin != null)
                    srcWin.Refresh();
                else if (!fastLocal)
                    CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        public static void RefreshAllOpen()
        {
            for (int i = OpenOrder.Count - 1; i >= 0; i--)
            {
                if (i < OpenOrder.Count && OpenOrder[i] != null)
                    OpenOrder[i].Refresh();
            }
        }

        private void OnDestroy()
        {
            CustomDragState.OnRefreshRequested -= Refresh;
            OpenOrder.Remove(this);
            if (!string.IsNullOrEmpty(_itemId) && OpenWindows.TryGetValue(_itemId, out var w) && w == this)
                OpenWindows.Remove(_itemId);
        }

        internal static Slot? TryFindAcceptingSlotRecursive(CompoundItem root, Item item, InventoryController? invCtrl = null)
        {
            if (root?.Slots == null || item == null) return null;
            foreach (var s in root.Slots)
            {
                if (s == null || s.Locked) continue;
                if (s.ContainedItem == null && s.CanAccept(item) &&
                    (invCtrl == null || !CustomDragState.IsWeaponModBlockedInRaid(invCtrl, s, item)))
                    return s;
            }
            foreach (var s in root.Slots)
            {
                if (s?.ContainedItem is CompoundItem sub)
                {
                    var found = TryFindAcceptingSlotRecursive(sub, item, invCtrl);
                    if (found != null) return found;
                }
            }
            return null;
        }

        private static void InvalidateItemAndParents(Item? item)
        {
            if (item == null || item is Backpack) return;
            CustomDragState.InvalidateItemIcon(item);
            foreach (var p in item.GetAllParentItems())
            {
                if (p != null && !(p is Backpack)) CustomDragState.InvalidateItemIcon(p);
            }
        }

        private void RenderBackpackSideSlot(Slot slot, bool isOwnedInMenu)
        {
            if (_bpSideHostRt == null) return;
            var tile = FastMenuWidgets.CreatePanel($"BpSideSlot_{slot.ID}", _bpSideHostRt, Vector2.zero, Vector2.one,
                FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);

            string slotLabel = FastMenuWidgets.GetSlotDisplayLabel(slot);
            FastMenuWidgets.CreateText(tile.transform, _font, slotLabel, 11f,
                new Vector2(0.04f, 0.84f), new Vector2(0.96f, 0.99f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);

            var itemHost = FastMenuWidgets.CreateRect("ItemHost", tile.transform,
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.84f), Color.clear);
            itemHost.GetComponent<Image>().raycastTarget = false;

            float hostW = Math.Max(40f, _bpSideHostRt.sizeDelta.x * 0.90f);
            float hostH = Math.Max(80f, _bpSideHostRt.sizeDelta.y * 0.80f);

            string compat = FastMenuWidgets.GetBackpackSlotCompatibilityText(slot);
            if (!string.IsNullOrEmpty(compat))
            {
                var hover = tile.AddComponent<BackpackSlotCompatHover>();
                hover.CanvasRoot = _canvasRoot;
                hover.Font = _font;
                hover.Slot = slot;
                hover.CompatText = compat;
            }

            var contained = slot.ContainedItem;
            if (contained != null)
            {
                if (InRaidInventoryHUD.IsItemUnknownInRaid(contained) && Container != null)
                {
                    var unkGo = FastMenuWidgets.CreateRect("Icon", itemHost.transform,
                        Vector2.zero, Vector2.one, new Color(0.05f, 0.05f, 0.05f, 0.92f));
                    unkGo.GetComponent<Image>().raycastTarget = false;
                    FastMenuWidgets.CreateText(itemHost.transform, _font, "?", 18f,
                        new Vector2(0.04f, 0.20f), new Vector2(0.96f, 0.85f),
                        TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                    if (InRaidInventoryHUD.IsItemActivelySearching(contained.Id))
                        InRaidInventoryHUD.AttachSearchProgressBar(itemHost.transform, contained);
                    var btn = tile.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    btn.onClick.AddListener(() => InRaidInventoryHUD.PrioritizeSearchItem(contained, Container));
                }
                else
                {
                    var iconGo = new GameObject("Item", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
                    iconGo.transform.SetParent(itemHost.transform, false);
                    var irt = iconGo.GetComponent<RectTransform>();
                    irt.anchorMin = Vector2.zero;
                    irt.anchorMax = Vector2.one;
                    irt.offsetMin = Vector2.zero;
                    irt.offsetMax = Vector2.zero;
                    iconGo.GetComponent<Image>().color = Color.clear;

                    var spriteGo = FastMenuWidgets.CreateRect("IconSprite", iconGo.transform, Vector2.zero, Vector2.one, Color.white);
                    var iimg = spriteGo.GetComponent<Image>();
                    iimg.preserveAspect = true;
                    iimg.raycastTarget = false;
                    CustomDragState.BindItemIcon(iimg, contained);
                    FastMenuWidgets.AttachArmorClassBadge(iconGo.transform, contained, _font, 12f);
                    FastMenuWidgets.AttachShortNameBadge(iconGo.transform, contained, _font);
                    FastMenuWidgets.AttachFirBadge(iconGo.transform, contained, _font);
                    FastMenuWidgets.ApplyVerticalButtUpIcon(iconGo.transform, contained, hostW, hostH);

                    if (_invController != null && !slot.Locked)
                    {
                        var drag = iconGo.AddComponent<CustomDraggableItem>();
                        drag.Item = contained;
                        drag.Rotation = ItemRotation.Horizontal;
                        drag.InvController = _invController;
                        drag.CanvasRoot = _canvasRoot;
                        drag.Font = _font;
                        drag.IconImage = iimg;
                    }
                    else
                    {
                        var ro = iconGo.AddComponent<CustomReadOnlyInspectTile>();
                        ro.Item = contained;
                        ro.CanvasRoot = _canvasRoot;
                        ro.Font = _font;
                    }
                }
            }
            else
            {
                FastMenuWidgets.AttachBackpackSlotGhost(itemHost.transform, slot, hostW, hostH);
            }

            if (_invController != null && !slot.Locked)
            {
                var sh = tile.AddComponent<CustomSlotDragHighlight>();
                sh.Slot = slot;
                sh.InvController = _invController;
                sh.TargetBg = tile.GetComponent<Image>();
                sh.TargetOutline = tile.GetComponent<Outline>();
                sh.NormalColor = FastMenuWidgets.SlotBg;
                sh.NormalBorderColor = FastMenuWidgets.BorderOlive;

                tile.AddComponent<CustomDropZone>().OnDropAction = ped =>
                {
                    FastMenuWidgets.HideTooltip();
                    var dragged = CustomDragState.DraggedItem;
                    if (dragged == null || slot.Locked) return;
                    if (slot.ContainedItem != null)
                    {
                        var existing = slot.ContainedItem;
                        if (ReferenceEquals(dragged, existing) || dragged.CurrentAddress == null) return;
                        if (!slot.Filters.CheckItemFilter(dragged))
                        {
                            if (CustomDragState.TryDropOnOccupiedSlotContent(_invController, existing, dragged))
                            {
                                InvalidateItemAndParents(existing);
                                FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                                Refresh();
                            }
                            return;
                        }
                        var swapRes = ItemManipulator.Swap(dragged, slot.CreateItemAddress(), existing, dragged.CurrentAddress, _invController, true);
                        if (swapRes.Succeeded)
                        {
                            CustomDragState.EndDrag();
                            _ = _invController.TryRunNetworkTransaction(swapRes, null);
                            FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                            CustomDragState.OnRefreshRequested?.Invoke();
                        }
                        return;
                    }
                    if (!slot.CanAccept(dragged)) return;
                    if (CustomDragState.TryMove(_invController, dragged, slot.CreateItemAddress()))
                    {
                        FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                        Refresh();
                    }
                };
            }
        }
    }

    internal class CustomSlotDragHighlight : MonoBehaviour
    {
        public Slot? Slot;
        public Func<Slot?>? SlotGetter;
        public InventoryController? InvController;
        public Func<InventoryController?>? InvControllerGetter;
        public Func<bool>? CanHighlight;
        public Image? TargetBg;
        public Outline? TargetOutline;
        public Color NormalColor;
        public Color NormalBorderColor = FastMenuWidgets.BorderOlive;
        public Color HighlightBgColor = new Color(0.55f, 0.45f, 0.08f, 0.96f);
        public Color HighlightBorderColor = new Color(0.95f, 0.80f, 0.25f, 1f);

        private Item? _lastDrag;
        private Item? _lastContained;
        private bool _lastLocked;
        private bool _lastAllowed = true;
        private bool _hasEvaluated;
        private bool _isHighlighted;

        private void OnEnable()
        {
            _hasEvaluated = false;
        }

        private void Update()
        {
            var slot = SlotGetter != null ? SlotGetter() : Slot;
            var cur = CustomDragState.DraggedItem;
            bool allowed = CanHighlight == null || CanHighlight();
            Item? contained = slot?.ContainedItem;
            bool locked = slot?.Locked ?? true;

            if (_hasEvaluated &&
                ReferenceEquals(cur, _lastDrag) &&
                ReferenceEquals(contained, _lastContained) &&
                locked == _lastLocked &&
                allowed == _lastAllowed)
                return;

            _hasEvaluated = true;
            _lastDrag = cur;
            _lastContained = contained;
            _lastLocked = locked;
            _lastAllowed = allowed;

            bool compat = IsSlotCompatible(slot, cur, allowed);
            if (TargetBg != null)
                TargetBg.color = compat ? HighlightBgColor : NormalColor;

            if (TargetOutline != null)
            {
                if (compat)
                {
                    TargetOutline.effectColor = HighlightBorderColor;
                    _isHighlighted = true;
                }
                else if (_isHighlighted)
                {
                    // Restore normal border only when clearing our own highlight so occupied-slot item borders are preserved
                    if (contained == null)
                        TargetOutline.effectColor = NormalBorderColor;
                    _isHighlighted = false;
                }
            }
        }

        private bool IsSlotCompatible(Slot? slot, Item? cur, bool allowed)
        {
            if (!allowed || slot == null || cur == null) return false;
            if (slot.Locked) return false;
            if (ReferenceEquals(cur, slot.ParentItem)) return false;

            var invCtrl = InvControllerGetter != null ? InvControllerGetter() : InvController;
            if (CustomDragState.IsWeaponModBlockedInRaid(invCtrl, slot, cur)) return false;
            if (slot.ContainedItem != null)
            {
                if (CustomDragState.IsWeaponModBlockedInRaid(invCtrl, slot, slot.ContainedItem)) return false;
                if (ReferenceEquals(cur, slot.ContainedItem) || cur.CurrentAddress == null || invCtrl == null) return false;
                if (!slot.Filters.CheckItemFilter(cur))
                    return slot.ContainedItem is CompoundItem sub && CustomInspectWindow.TryFindAcceptingSlotRecursive(sub, cur, invCtrl) != null;
                return ItemManipulator.Swap(cur, slot.CreateItemAddress(), slot.ContainedItem, cur.CurrentAddress, invCtrl, true).Succeeded;
            }
            if (!slot.CanAccept(cur)) return false;
            if (invCtrl == null) return true;

            // Chamber/weapon slot accepts 1 round via SplitExact when dragging a stack of ammo
            if (cur is Ammo stAmmo && stAmmo.StackObjectsCount > 1 && slot.ParentItem is Weapon)
                return ItemManipulator.SplitExact(stAmmo, 1, slot.CreateItemAddress(), invCtrl, invCtrl, true).Succeeded;

            return ItemManipulator.Move(cur, slot.CreateItemAddress(), invCtrl, true).Succeeded;
        }
    }

    internal class CustomSlotHoverHandler : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public static Slot? HoveredSlot { get; private set; }
        public Slot? Slot;
        public Transform? CanvasRoot;
        public TMP_FontAsset? Font;
        public Action? OnEmptySlotLeftClick;

        private void OnDisable()
        {
            if (ReferenceEquals(HoveredSlot, Slot))
                HoveredSlot = null;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && !eventData.dragging &&
                CustomDragState.DraggedItem == null && OnEmptySlotLeftClick != null)
            {
                FastMenuWidgets.HideTooltip();
                OnEmptySlotLeftClick();
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            HoveredSlot = Slot;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (ReferenceEquals(HoveredSlot, Slot))
                HoveredSlot = null;
        }
    }

    internal class CustomReadOnlyInspectTile : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Item? Item;
        public Transform? CanvasRoot;
        public TMP_FontAsset? Font;
        private bool _isHovered;

        private void OnDisable()
        {
            if (_isHovered)
            {
                _isHovered = false;
                FastMenuWidgets.HideTooltip();
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            if (Item != null && CanvasRoot != null)
                FastMenuWidgets.ShowTooltip(CanvasRoot, Font, Item, eventData.position, hideWeightAndRagfair: true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            FastMenuWidgets.HideTooltip();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (Item == null || CanvasRoot == null || eventData.dragging) return;
            if (eventData.button == PointerEventData.InputButton.Right && CustomDragState.InvController != null)
            {
                FastMenuWidgets.HideTooltip();
                FastMenuWidgets.ShowItemContextMenu(CanvasRoot, Font, CustomDragState.InvController, Item, eventData.position, false, hideManageOptions: true, readOnlyShopItem: true);
                return;
            }
            if (eventData.button == PointerEventData.InputButton.Left && eventData.clickCount >= 2)
            {
                FastMenuWidgets.HideTooltip();
                CustomInspectWindow.Open(Item, CanvasRoot, Font, invController: null);
            }
        }
    }
}
