using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomSortingTableView : MonoBehaviour
    {
        private InventoryController _invController = null!;
        private InventoryController? _subscribedCtrl;
        private Transform _canvasRoot = null!;
        private TMP_FontAsset? _font;

        private RectTransform _gridContent = null!;
        private ScrollRect _scrollRect = null!;
        private TextMeshProUGUI _statusText = null!;
        private RectTransform? _dropPreviewRt;
        private Image? _dropPreviewImg;
        private int _lastPrevTx = -999;
        private int _lastPrevTy = -999;
        private ItemRotation _lastPrevRot;
        private Item? _lastPrevItem;

        private const int MinDisplayRows = 12;
        private float CellSize => CustomDragState.CurrentStashCellSize > 10f ? CustomDragState.CurrentStashCellSize : 54f;

        private SortingTable? Table => _invController?.Inventory?.SortingTable;
        private EFT.InventoryLogic.Grid? SortingTableGrid => Table?.Grid;

        public static bool HasItems(InventoryController? inv) =>
            inv?.Inventory?.SortingTable?.Grid?.ItemCollection != null &&
            inv.Inventory.SortingTable.Grid.ItemCollection.Count > 0;

        public void Init(InventoryController invController, Transform canvasRoot, TMP_FontAsset? font)
        {
            _invController = invController;
            _canvasRoot = canvasRoot;
            _font = font;
            BuildUI();
            Subscribe(invController);
            Refresh();
        }

        public void Rebind(InventoryController invController)
        {
            _invController = invController;
            Subscribe(invController);
            Refresh();
        }

        private void Subscribe(InventoryController invController)
        {
            if (invController == null || ReferenceEquals(_subscribedCtrl, invController)) return;
            _subscribedCtrl = invController;
            invController.AddItemEvent += _ => { if (this != null && gameObject != null && !CustomDragState.SuppressCharRefresh && gameObject.activeInHierarchy) Refresh(); };
            invController.RemoveItemEvent += _ => { if (this != null && gameObject != null && !CustomDragState.SuppressCharRefresh && gameObject.activeInHierarchy) Refresh(); };
            invController.RefreshItemEvent += _ => { if (this != null && gameObject != null && !CustomDragState.SuppressCharRefresh && gameObject.activeInHierarchy) Refresh(); };
        }

        private void OnEnable()
        {
            CustomDragState.ActiveSortingTable = this;
            if (_gridContent != null) Refresh();
        }

        private void OnDisable()
        {
            if (CustomDragState.ActiveSortingTable == this)
                CustomDragState.ActiveSortingTable = null;
            try
            {
                if (!HasItems(_invController))
                    Table?.Close();
                else
                    Table?.ClampSize(10, 7);
            }
            catch { }
        }

        private void BuildUI()
        {
            var topBar = FastMenuWidgets.CreatePanel("SortingTableTopBar", transform,
                new Vector2(0.01f, 0.92f), new Vector2(0.99f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            _statusText = FastMenuWidgets.CreateText(topBar.transform, _font,
                Loc.T("СОРТИРОВОЧНЫЙ СТОЛ  (перетащите предметы из схрона или персонажа)", "SORTING TABLE  (drag items from stash or character)"), 12.5f,
                new Vector2(0.015f, 0.05f), new Vector2(0.56f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var sortBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.Eft("Sort", "СОРТИРОВАТЬ", "SORT").ToUpperInvariant(), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, SortTableAsync);
            var sbrt = sortBtn.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(0.57f, 0.14f);
            sbrt.anchorMax = new Vector2(0.74f, 0.86f);
            sbrt.offsetMin = Vector2.zero;
            sbrt.offsetMax = Vector2.zero;

            var dumpBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("ПЕРЕНЕСТИ ВСЁ В СХРОН", "TRANSFER ALL TO STASH"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, DumpAllToStashAsync);
            var dbrt = dumpBtn.GetComponent<RectTransform>();
            dbrt.anchorMin = new Vector2(0.75f, 0.14f);
            dbrt.anchorMax = new Vector2(0.99f, 0.86f);
            dbrt.offsetMin = Vector2.zero;
            dbrt.offsetMax = Vector2.zero;

            var gridPanel = FastMenuWidgets.CreatePanel("SortingTableGridPanel", transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.91f),
                new Color(0.03f, 0.035f, 0.04f, 1f), FastMenuWidgets.BorderOlive);

            var scrollGo = new GameObject("SortingTableScroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D), typeof(Image));
            scrollGo.transform.SetParent(gridPanel.transform, false);
            var srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(6f, 6f);
            srt.offsetMax = new Vector2(-10f, -6f);
            scrollGo.GetComponent<Image>().color = new Color(0.03f, 0.035f, 0.04f, 1f);

            var contentGo = new GameObject("GridContent", typeof(RectTransform), typeof(Image), typeof(CustomDropZone));
            contentGo.transform.SetParent(scrollGo.transform, false);
            _gridContent = contentGo.GetComponent<RectTransform>();
            _gridContent.anchorMin = new Vector2(0f, 1f);
            _gridContent.anchorMax = new Vector2(0f, 1f);
            _gridContent.pivot = new Vector2(0f, 1f);
            _gridContent.anchoredPosition = Vector2.zero;

            var gridBg = contentGo.GetComponent<Image>();
            gridBg.sprite = CustomDragState.GetGridCellSprite();
            gridBg.type = Image.Type.Tiled;
            gridBg.pixelsPerUnitMultiplier = 64f / CellSize;
            gridBg.color = new Color(0.50f, 0.50f, 0.50f, 0.72f);

            var dz = contentGo.GetComponent<CustomDropZone>();
            dz.OnDropAction = ped => HandleDropToTable(ped);

            var sbGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(gridPanel.transform, false);
            var sbrt2 = sbGo.GetComponent<RectTransform>();
            sbrt2.anchorMin = new Vector2(1f, 0f);
            sbrt2.anchorMax = new Vector2(1f, 1f);
            sbrt2.pivot = new Vector2(1f, 0.5f);
            sbrt2.sizeDelta = new Vector2(5f, 0f);
            sbrt2.anchoredPosition = new Vector2(-2f, 0f);
            sbGo.GetComponent<Image>().color = new Color(0.08f, 0.09f, 0.10f, 0.75f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(sbGo.transform, false);
            var hrt = handleGo.GetComponent<RectTransform>();
            hrt.anchorMin = Vector2.zero;
            hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero;
            hrt.offsetMax = Vector2.zero;
            hrt.sizeDelta = Vector2.zero;
            handleGo.GetComponent<Image>().color = new Color(0.45f, 0.42f, 0.34f, 1f);
            var sb = sbGo.GetComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.handleRect = hrt;

            _scrollRect = scrollGo.GetComponent<ScrollRect>();
            _scrollRect.content = _gridContent;
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.scrollSensitivity = 36f;
            _scrollRect.verticalScrollbar = sb;
        }

        private void HandleDropToTable(UnityEngine.EventSystems.PointerEventData ped)
        {
            if (CustomDragState.IsRaidLoadingLocked) return;
            var grid = SortingTableGrid;
            if (grid == null || _invController == null) return;
            var dragged = CustomDragState.DraggedItem;
            if (dragged == null) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, ped.position, ped.pressEventCamera, out var lp))
                return;

            float cs = CellSize;
            int cols = Math.Max(1, grid.GridWidth);
            int rows = Math.Max(MinDisplayRows, grid.GridHeight);
            var rot = CustomDragState.DragRotation;
            var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, cs, cols, rows, dragged, rot);

            CustomDragState.SuppressCharRefresh = true;
            try
            {
                var targetAddr = grid.CreateItemAddress(new LocationInGrid(tx, ty, rot));
                var mv = ItemManipulator.Move(dragged, targetAddr, _invController, true);
                if (!mv.Succeeded)
                {
                    if (grid.TryFindLocationForItem(dragged, out var autoAddr))
                        mv = ItemManipulator.Move(dragged, autoAddr, _invController, true);
                }
                if (mv.Succeeded)
                {
                    _ = _invController.TryRunNetworkTransaction(mv, null);
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                CustomDragState.EndDrag();
                if (CustomDragState.OnRefreshRequested != null)
                    CustomDragState.OnRefreshRequested.Invoke();
                else
                    Refresh();
            }
        }

        private async void SortTableAsync()
        {
            if (CustomDragState.IsRaidLoadingLocked) return;
            var tbl = Table;
            if (tbl == null || _invController == null) return;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                var res = ItemManipulator.Sort(tbl, _invController, true);
                if (res.Succeeded)
                    await _invController.TryRunNetworkTransaction(res, null);
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private async void DumpAllToStashAsync()
        {
            if (CustomDragState.IsRaidLoadingLocked) return;
            var grid = SortingTableGrid;
            var stashGrid = _invController?.Inventory?.Stash?.Grid;
            if (grid == null || stashGrid == null || _invController == null) return;

            var items = grid.Items.Where(x => x != null).ToList();
            if (items.Count == 0) return;

            CustomDragState.SuppressCharRefresh = true;
            try
            {
                foreach (var it in items)
                {
                    if (stashGrid.TryFindLocationForItem(it, out var addr))
                    {
                        var mv = ItemManipulator.Move(it, addr, _invController, true);
                        if (mv.Succeeded)
                            await _invController.TryRunNetworkTransaction(mv, null);
                    }
                }
                Table?.ClampSize(10, 7);
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private void Update()
        {
            UpdateDropPreview();
        }

        private void UpdateDropPreview()
        {
            var grid = SortingTableGrid;
            var dragged = CustomDragState.DraggedItem;
            if (dragged == null || grid == null || _gridContent == null ||
                !FastMenuWidgets.IsPointerOverGridOrDescendant(_gridContent) ||
                !RectTransformUtility.RectangleContainsScreenPoint(_gridContent, Input.mousePosition, null))
            {
                if (_dropPreviewRt != null) _dropPreviewRt.gameObject.SetActive(false);
                _lastPrevItem = null;
                return;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, Input.mousePosition, null, out var lp))
                return;

            float cs = CellSize;
            int cols = Math.Max(1, grid.GridWidth);
            int rows = Math.Max(MinDisplayRows, grid.GridHeight);
            var rot = CustomDragState.DragRotation;
            var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, cs, cols, rows, dragged, rot);

            if (dragged == _lastPrevItem && tx == _lastPrevTx && ty == _lastPrevTy && rot == _lastPrevRot)
                return;
            _lastPrevItem = dragged;
            _lastPrevTx = tx;
            _lastPrevTy = ty;
            _lastPrevRot = rot;

            if (_dropPreviewRt == null)
            {
                var pGo = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
                pGo.transform.SetParent(_gridContent, false);
                _dropPreviewRt = pGo.GetComponent<RectTransform>();
                _dropPreviewRt.anchorMin = new Vector2(0f, 1f);
                _dropPreviewRt.anchorMax = new Vector2(0f, 1f);
                _dropPreviewRt.pivot = new Vector2(0f, 1f);
                _dropPreviewImg = pGo.GetComponent<Image>();
                _dropPreviewImg.raycastTarget = false;
            }

            _dropPreviewRt.gameObject.SetActive(true);
            _dropPreviewRt.SetAsLastSibling();
            var sz = dragged.CalculateCellSize();
            int w = rot == ItemRotation.Horizontal ? sz.X : sz.Y;
            int h = rot == ItemRotation.Horizontal ? sz.Y : sz.X;
            _dropPreviewRt.anchoredPosition = new Vector2(tx * cs + 1f, -ty * cs - 1f);
            _dropPreviewRt.sizeDelta = new Vector2(w * cs - 2f, h * cs - 2f);

            var addr = grid.CreateItemAddress(new LocationInGrid(tx, ty, rot));
            bool ok = ItemManipulator.Move(dragged, addr, _invController, true).Succeeded;
            _dropPreviewImg!.color = ok ? new Color(0.20f, 0.72f, 0.25f, 0.35f) : new Color(0.75f, 0.20f, 0.20f, 0.35f);
        }

        public void Refresh()
        {
            if (_gridContent == null) return;
            for (int i = _gridContent.childCount - 1; i >= 0; i--)
                Destroy(_gridContent.GetChild(i).gameObject);
            _dropPreviewRt = null;
            _dropPreviewImg = null;
            _lastPrevItem = null;

            var grid = SortingTableGrid;
            if (grid == null) return;

            float cs = CellSize;
            float vpW = (_gridContent.parent is RectTransform vp && vp.rect.width > 120f) ? vp.rect.width : 1200f;
            float vpH = (_gridContent.parent is RectTransform vp2 && vp2.rect.height > 120f) ? vp2.rect.height : 800f;
            int fitCols = Math.Max(10, Mathf.FloorToInt(vpW / cs));
            int fitRows = Math.Max(MinDisplayRows, Mathf.FloorToInt(vpH / cs));

            if (grid.GridWidth < fitCols || grid.GridHeight < fitRows)
            {
                try { Table?.ClampSize(Math.Max(grid.GridWidth, fitCols), Math.Max(grid.GridHeight, fitRows)); } catch { }
            }

            int cols = Math.Max(fitCols, grid.GridWidth);
            int rows = Math.Max(fitRows, grid.GridHeight + 2);
            var gridBg = _gridContent.GetComponent<Image>();
            if (gridBg != null) gridBg.pixelsPerUnitMultiplier = 64f / cs;
            _gridContent.sizeDelta = new Vector2(cols * cs, rows * cs);

            int itemCount = 0;
            foreach (var kv in grid.ItemCollection)
            {
                var item = kv.Key;
                var loc = kv.Value;
                if (item == null || loc == null) continue;
                itemCount++;
                SpawnItemTile(item, loc.x, loc.y, loc.r, cs);
            }

            if (_statusText != null)
            {
                _statusText.text = itemCount > 0
                    ? Loc.T($"СОРТИРОВОЧНЫЙ СТОЛ: предметов {itemCount} (уберите в схрон перед рейдом)", $"SORTING TABLE: {itemCount} items (move to stash before raid)")
                    : Loc.T("СОРТИРОВОЧНЫЙ СТОЛ  (пусто)", "SORTING TABLE  (empty)");
            }
        }

        private void SpawnItemTile(Item item, int gx, int gy, ItemRotation rot, float cs)
        {
            var sz = item.CalculateCellSize();
            int w = rot == ItemRotation.Horizontal ? sz.X : sz.Y;
            int h = rot == ItemRotation.Horizontal ? sz.Y : sz.X;

            var tile = new GameObject($"SortItem_{item.Id}", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            tile.transform.SetParent(_gridContent, false);
            var rt = tile.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(gx * cs + 1f, -gy * cs - 1f);
            rt.sizeDelta = new Vector2(w * cs - 2f, h * cs - 2f);

            var bg = tile.GetComponent<Image>();
            bg.color = FastMenuWidgets.GetItemBorderColor(item);

            var innerGo = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(tile.transform, false);
            var inrt = innerGo.GetComponent<RectTransform>();
            inrt.anchorMin = Vector2.zero;
            inrt.anchorMax = Vector2.one;
            inrt.offsetMin = new Vector2(1f, 1f);
            inrt.offsetMax = new Vector2(-1f, -1f);
            var inImg = innerGo.GetComponent<Image>();
            inImg.color = FastMenuWidgets.GetItemTileBackgroundColor(item);
            inImg.raycastTarget = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(tile.transform, false);
            var irt = iconGo.GetComponent<RectTransform>();
            FastMenuWidgets.ApplyIconRotation(irt, rot, w, h, cs);
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            bool examined = _invController == null || _invController.Examined(item);
            CustomDragState.BindItemIcon(iconImg, item);
            if (examined)
            {
                FastMenuWidgets.AttachArmorClassBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachShortNameBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachFirBadge(tile.transform, item, _font);
                FastMenuWidgets.AttachPinLockBadge(tile.transform, item);
                FastMenuWidgets.AttachHasItemsInsideBadge(tile.transform, item, _font);
            }
            else
            {
                iconImg.color = new Color(0.05f, 0.05f, 0.05f, 0.92f);
                FastMenuWidgets.CreateText(tile.transform, _font, "?", 18f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
            }
            FastMenuWidgets.AttachJunkSaleMarker(tile.transform, item.Id, _font);

            var stNameTmp = FastMenuWidgets.CreateText(tile.transform, _font, examined ? item.LocalizedShortName() : Loc.T("Не изучено", "Not examined"), 12f,
                new Vector2(0.05f, 0.72f), new Vector2(0.95f, 0.97f),
                TextAlignmentOptions.TopRight, FastMenuWidgets.TextBeige);
            stNameTmp.enableWordWrapping = false;
            stNameTmp.overflowMode = TextOverflowModes.Ellipsis;

            if (examined && item is Weapon wepSort)
            {
                FastMenuWidgets.AttachWeaponDurabilityAndAmmo(tile.transform, _font, _invController, wepSort, 12f, false);
            }
            else
            {
                float durCur = 0f, durMax = 0f;
                bool hasDurability = examined && FastMenuWidgets.TryGetEffectiveDurability(item, out durCur, out durMax);
                if (examined && (item is Magazine || item.StackObjectsCount > 1 || hasDurability))
                {
                    string cnt = item is Magazine mg ? $"{mg.Count}/{mg.MaxCount}"
                               : hasDurability ? $"{durCur:0}/{durMax:0}"
                               : item.StackObjectsCount.ToString();
                    FastMenuWidgets.CreateText(tile.transform, _font, cnt, 12f,
                        new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.30f),
                        TextAlignmentOptions.BottomRight, hasDurability ? FastMenuWidgets.TextGold : new Color(0.72f, 0.85f, 0.55f, 1f));
                }
            }

            var drag = tile.AddComponent<CustomDraggableItem>();
            drag.Item = item;
            drag.Rotation = rot;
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
                    CustomDragState.OnRefreshRequested?.Invoke();
                }
                else
                {
                    HandleDropToTable(ped);
                }
            };
        }
    }
}
