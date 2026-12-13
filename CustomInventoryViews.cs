using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal static class RaidMagAmmoKnowledge
    {
        private static object? _raidWorldRef;
        private static readonly Dictionary<string, int> _knownTopCountByMagId = new();
        private static readonly Dictionary<string, int> _lastObservedMagCount = new();
        private static readonly HashSet<string> _knownChamberWepIds = new();

        public static void EnsureRaidSnapshot(InventoryController? invCtrl)
        {
            if (!CustomDragState.IsActuallyInRaid)
            {
                if (_raidWorldRef != null) Reset();
                return;
            }
            var gw = Comfort.Common.Singleton<EFT.GameWorld>.Instantiated
                ? Comfort.Common.Singleton<EFT.GameWorld>.Instance
                : null;
            if (gw == null) return;
            if (ReferenceEquals(_raidWorldRef, gw)) return;

            Reset();
            _raidWorldRef = gw;

            var equip = invCtrl?.Inventory?.Equipment;
            if (equip == null) return;
            foreach (var it in equip.GetAllItems())
            {
                if (it is Magazine m)
                {
                    _knownTopCountByMagId[m.Id] = m.Count;
                    _lastObservedMagCount[m.Id] = m.Count;
                }
                else if (it is Weapon w && w.Chambers != null && w.Chambers.Any(c => c?.ContainedItem != null))
                {
                    _knownChamberWepIds.Add(w.Id);
                }
            }
        }

        public static void Reset()
        {
            _raidWorldRef = null;
            _knownTopCountByMagId.Clear();
            _lastObservedMagCount.Clear();
            _knownChamberWepIds.Clear();
        }

        private static int SyncAndGetKnown(Magazine mag)
        {
            int curCount = mag.Count;
            _knownTopCountByMagId.TryGetValue(mag.Id, out int known);
            if (_lastObservedMagCount.TryGetValue(mag.Id, out int prevCount) && curCount < prevCount)
                known = Math.Max(0, known - (prevCount - curCount));
            known = Math.Clamp(known, 0, curCount);
            _knownTopCountByMagId[mag.Id] = known;
            _lastObservedMagCount[mag.Id] = curCount;
            return known;
        }

        public static int GetKnownTopCount(Magazine? mag, InventoryController? invCtrl)
        {
            if (mag == null) return 0;
            if (!CustomDragState.IsActuallyInRaid) return mag.Count;
            EnsureRaidSnapshot(invCtrl);
            return SyncAndGetKnown(mag);
        }

        public static void RecordLoadedRound(Magazine? mag, int count = 1)
        {
            if (mag == null || count <= 0 || !CustomDragState.IsActuallyInRaid) return;
            EnsureRaidSnapshot(CustomDragState.InvController);
            int curCount = mag.Count;
            _knownTopCountByMagId.TryGetValue(mag.Id, out int known);
            int prevExpected = curCount - count;
            if (_lastObservedMagCount.TryGetValue(mag.Id, out int prevObs) && prevExpected < prevObs)
                known = Math.Max(0, known - (prevObs - prevExpected));
            known = Math.Clamp(known + count, 0, curCount);
            _knownTopCountByMagId[mag.Id] = known;
            _lastObservedMagCount[mag.Id] = curCount;
        }

        public static void RecordUnloadedRound(Magazine? mag, int count = 1)
        {
            if (mag == null || count <= 0 || !CustomDragState.IsActuallyInRaid) return;
            EnsureRaidSnapshot(CustomDragState.InvController);
            _knownTopCountByMagId.TryGetValue(mag.Id, out int known);
            _knownTopCountByMagId[mag.Id] = Math.Clamp(known - count, 0, mag.Count);
            _lastObservedMagCount[mag.Id] = mag.Count;
        }

        public static void RecordKnownChamber(Weapon? wep)
        {
            if (wep != null && CustomDragState.IsActuallyInRaid)
                _knownChamberWepIds.Add(wep.Id);
        }

        public static bool IsChamberKnown(Weapon? wep, InventoryController? invCtrl)
        {
            if (wep == null) return false;
            if (!CustomDragState.IsActuallyInRaid) return true;
            EnsureRaidSnapshot(invCtrl);
            return _knownChamberWepIds.Contains(wep.Id);
        }
    }

    internal static class CustomDragState
    {
        public static Item? DraggedItem;
        public static Item? DraggedTraderItem;
        public static Weapon? DraggedBuildWeapon;
        public static EFT.UI.Ragfair.Offer? DraggedRagfairOffer;
        public static string? DraggedCraftSchemeId;
        public static Item? DraggedCraftItem;
        public static Item? DraggedClaimItem;
        public static List<Item>? DraggedClaimItems;
        public static Action? OnClaimItemCompleted;
        public static bool IsSplitDrag;
        public static Vector2 DragPressPosition;
        public static bool SuppressCharRefresh;
        public static bool IsRaidLoadingLocked;
        public static bool IsScavSelected;
        public static bool IsRagfairMode;
        public static bool ScavPendingRegen;
        public static EFT.Profile? ActiveScavProfile;
        public static Item? HoveredItem;
        public static float CurrentStashCellSize = 58f;
        public static ItemRotation DragRotation;
        private static int _lastRotateFrame = -1;
        public static GameObject? GhostObj;
        public static Image? GhostImg;
        public static Action? OnRefreshRequested;
        public static Action? OnEquipRefreshRequested;
        public static event Action<string>? OnItemExamined;

        public static void NotifyItemExamined(string? templateId)
        {
            if (string.IsNullOrEmpty(templateId)) return;
            OnItemExamined?.Invoke(templateId!);
        }
        public static Action<Item>? OnItemMoved;
        public static Action? OnStashRefreshRequested;
        public static event Action? OnSelectionChanged;
        public static readonly HashSet<Item> SelectedItems = new();
        public static readonly List<Item> SelectedOrder = new();
        public static readonly List<Item> DraggedGroup = new();
        public static readonly Dictionary<string, (int dx, int dy, ItemRotation rot)> DraggedGroupOffsets = new();

        public static bool IsSelected(Item? item) =>
            FastMenuPlugin.EnableMultiSelectAndSwap.Value && item != null && SelectedItems.Contains(item);

        public static void SelectItem(Item? item)
        {
            if (!FastMenuPlugin.EnableMultiSelectAndSwap.Value || item == null) return;
            if (SelectedItems.Add(item))
            {
                SelectedOrder.Add(item);
                OnSelectionChanged?.Invoke();
            }
        }

        public static void DeselectItem(Item? item)
        {
            if (item == null) return;
            if (SelectedItems.Remove(item))
            {
                SelectedOrder.Remove(item);
                OnSelectionChanged?.Invoke();
            }
        }

        public static void ToggleSelection(Item? item)
        {
            if (!FastMenuPlugin.EnableMultiSelectAndSwap.Value || item == null) return;
            if (SelectedItems.Contains(item)) DeselectItem(item);
            else SelectItem(item);
        }

        public static void ClearSelection()
        {
            if (SelectedItems.Count == 0 && SelectedOrder.Count == 0) return;
            SelectedItems.Clear();
            SelectedOrder.Clear();
            OnSelectionChanged?.Invoke();
        }

        public static List<Item> GetValidSelectedItems(InventoryController? invController = null)
        {
            var res = new List<Item>();
            if (!FastMenuPlugin.EnableMultiSelectAndSwap.Value || SelectedOrder.Count == 0) return res;
            for (int i = SelectedOrder.Count - 1; i >= 0; i--)
            {
                var it = SelectedOrder[i];
                if (it == null || it.CurrentAddress == null || (invController != null && IsLockedOwnDogtag(invController, it)))
                {
                    if (it != null) SelectedItems.Remove(it);
                    SelectedOrder.RemoveAt(i);
                }
            }
            res.AddRange(SelectedOrder);
            return res;
        }

        public static void InsureItemsAsync(List<Item> items, bool includeChildren = true, string? insurerId = null, Action? onCompleted = null)
        {
            var tSession = TradingSession;
            var ic = tSession?.InsuranceCompany;
            if (tSession == null || ic == null || items == null || items.Count == 0) return;

            string targetInsurer = !string.IsNullOrEmpty(insurerId) ? insurerId! : (string.IsNullOrEmpty(ic.SelectedInsurerId) ? "54cb50c76803fa8b248b4571" : ic.SelectedInsurerId);
            ic.SelectedInsurerId = targetInsurer;
            ic.ClearInsuranceQueue();
            foreach (var it in items)
            {
                if (it != null) ic.AddItemToInsuranceQueue(it, includeChildren, true);
            }

            void DirectFallbackInsure(List<Item> targetItems)
            {
                var ids = targetItems.Where(x => x != null).Select(x => x.Id).Distinct().ToArray();
                if (ids.Length == 0)
                {
                    onCompleted?.Invoke();
                    return;
                }
                tSession.InsureItems(ids, targetInsurer, res =>
                {
                    if (res.Succeed)
                    {
                        ic.RegisterInsuredItems(ids.Select(id => new JsonType.InsuredProfileItems { TraderId = targetInsurer, ItemId = id }), targetItems);
                    }
                    else
                    {
                        FastMenuPlugin.Log.LogWarning($"[FastMenu] Direct InsureItems failed (insurer={targetInsurer}, count={ids.Length}): {res.Error}");
                    }
                    onCompleted?.Invoke();
                    OnRefreshRequested?.Invoke();
                });
            }

            var queue = ic.AllItemsToInsure.ToList();
            if (queue.Count == 0)
            {
                DirectFallbackInsure(items);
                return;
            }

            ic.GetInsurePriceAsync(queue, _ =>
            {
                ic.InsureItems(queue, res =>
                {
                    ic.ClearInsuranceQueue();
                    if (!res.Succeed)
                    {
                        FastMenuPlugin.Log.LogWarning($"[FastMenu] InsuranceCompany.InsureItems failed ({res.Error}), trying direct InsureItems...");
                        DirectFallbackInsure(items);
                        return;
                    }
                    onCompleted?.Invoke();
                    OnRefreshRequested?.Invoke();
                });
            });
        }
        public static (EFT.AreaInfo Area, int SlotIdx, Item Item)? DraggedHideoutSlot;
        public static Action<EFT.AreaInfo, int, int, int, ItemRotation>? OnHideoutSlotDroppedAtCell;
        public static Action<Item>? OnTraderItemDroppedToStash;
        public static Action<Item, int, int, ItemRotation>? OnTraderItemDroppedAtCell;
        public static Action<Weapon, int, int, ItemRotation>? OnBuildWeaponDroppedAtCell;
        public static Action<string, Item, int, int, ItemRotation>? OnCraftDroppedAtCell;
        public static Action<EFT.UI.Ragfair.Offer>? OnRagfairOfferDroppedToStash;
        public static Action<EFT.UI.Ragfair.Offer, int, int, ItemRotation>? OnRagfairOfferDroppedAtCell;
        public static Action<Item, string>? OnRagfairSearchRequested; // mode: "search", "linked", "required"
        public static Action<Item>? OnRagfairInstantSellRequested;
        public static EFT.Trading.ITradingSession? TradingSession;
        public static EFT.Quests.QuestController? QuestController;
        public static EFT.Achievements.AchievementsController? AchievementsController;
        public static EFT.Prestige.PrestigeController? PrestigeController;
        public static CustomSortingTableView? ActiveSortingTable;
        public static EFT.Trading.Trader? ActiveSellTrader;
        public static Func<Item, (EFT.Trading.Trader? Trader, long Amount, string Currency)>? BestSellPriceProvider;
        public static Action<Item>? OnQuickSellToTrader;
        public static Action<Item>? OnQuickInsureItem;
        public static Action<Item>? OnQuickRepairItem;
        public static string? SelectedRepairerId;
        public static bool UseRepairKits;
        public static Func<List<Item>, System.Threading.Tasks.Task>? OnRepairItemsRequested;
        public static Action<string>? OnShowCharacterNotice;
        public static Action? OnFullscreen3DClosed;
        public static IEftSession? EftSession;
        public static IHealthController? HealthController;
        public static InventoryController? InvController;
        private static Sprite? _gridCellSprite;
        private static readonly Dictionary<string, Sprite> IconCache = new();

        public static Sprite GetGridCellSprite()
        {
            if (_gridCellSprite != null) return _gridCellSprite;
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Point
            };
            var bg = new Color32(11, 12, 14, 255);
            var border = new Color32(36, 38, 42, 255);
            var pixels = new Color32[sz * sz];
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    bool isEdge = x == 0 || y == 0 || x == sz - 1 || y == sz - 1;
                    pixels[y * sz + x] = isEdge ? border : bg;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            _gridCellSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _gridCellSprite;
        }

        public static void BeginDrag(Item item, ItemRotation initialRot, Sprite? sprite, Transform canvasRoot, bool isTraderItem = false, bool isSplit = false)
        {
            EndDrag();
            CustomTradersView.CloseSharedQuantityPopup();
            CustomInspectWindow.CloseForItem(item);
            if (item == null) return;
            if (!isTraderItem && IsActuallyInRaid && (InRaidMagLoader.IsLoadingMag(item.Id) || item is Ammo))
                InRaidMagLoader.NotifyInventoryAction();
            if (isTraderItem) DraggedTraderItem = item;
            else DraggedItem = item;
            IsSplitDrag = isSplit && item.StackObjectsCount > 1;
            DragRotation = initialRot;

            if (!isTraderItem && !IsSplitDrag && FastMenuPlugin.EnableMultiSelectAndSwap.Value && IsSelected(item))
            {
                var valid = GetValidSelectedItems(InvController);
                if (valid.Count > 1)
                {
                    DraggedGroup.Add(item);
                    foreach (var sel in valid)
                    {
                        if (sel != item && sel.CurrentAddress != null)
                            DraggedGroup.Add(sel);
                    }

                    DraggedGroupOffsets.Clear();
                    var gMain = item.CurrentAddress as GridItemAddress;
                    int fallbackDx = item.CalculateCellSize().X;
                    DraggedGroupOffsets[item.Id] = (0, 0, initialRot);
                    foreach (var sel in DraggedGroup)
                    {
                        if (sel == item) continue;
                        if (gMain != null && sel.CurrentAddress is GridItemAddress gSel && gSel.Grid == gMain.Grid)
                        {
                            DraggedGroupOffsets[sel.Id] = (
                                gSel.LocationInGrid.x - gMain.LocationInGrid.x,
                                gSel.LocationInGrid.y - gMain.LocationInGrid.y,
                                gSel.LocationInGrid.r);
                        }
                        else
                        {
                            var sRot = (sel.CurrentAddress as GridItemAddress)?.LocationInGrid.r ?? ItemRotation.Horizontal;
                            var sSz = sel.CalculateCellSize();
                            int sw = sRot == ItemRotation.Horizontal ? sSz.X : sSz.Y;
                            DraggedGroupOffsets[sel.Id] = (fallbackDx, 0, sRot);
                            fallbackDx += sw;
                        }
                    }
                }
            }

            GhostObj = new GameObject("FastMenu_DragGhost", typeof(RectTransform), typeof(Image));
            GhostObj.transform.SetParent(canvasRoot, false);
            GhostObj.transform.SetAsLastSibling();

            GhostImg = GhostObj.GetComponent<Image>();
            GhostImg.raycastTarget = false;
            GhostImg.sprite = sprite;
            GhostImg.preserveAspect = true;
            GhostImg.color = new Color(1f, 1f, 1f, 0.85f);

            UpdateGhostSize();

            if (DraggedGroup.Count > 1)
            {
                float cs = CurrentStashCellSize > 10f ? CurrentStashCellSize : 52f;
                var mainSz = item.CalculateCellSize();
                float mw = initialRot == ItemRotation.Horizontal ? mainSz.X : mainSz.Y;
                float mh = initialRot == ItemRotation.Horizontal ? mainSz.Y : mainSz.X;

                foreach (var sel in DraggedGroup)
                {
                    if (sel == item) continue;
                    if (!DraggedGroupOffsets.TryGetValue(sel.Id, out var off)) continue;

                    var sSz = sel.CalculateCellSize();
                    float sw = off.rot == ItemRotation.Horizontal ? sSz.X : sSz.Y;
                    float sh = off.rot == ItemRotation.Horizontal ? sSz.Y : sSz.X;

                    var subGo = new GameObject($"GhostMember_{sel.Id}", typeof(RectTransform), typeof(Image), typeof(Outline));
                    subGo.transform.SetParent(GhostObj.transform, false);
                    var srt = subGo.GetComponent<RectTransform>();
                    srt.anchorMin = new Vector2(0.5f, 0.5f);
                    srt.anchorMax = new Vector2(0.5f, 0.5f);
                    srt.pivot = new Vector2(0.5f, 0.5f);
                    srt.sizeDelta = new Vector2(sSz.X * cs, sSz.Y * cs);
                    srt.localEulerAngles = off.rot == ItemRotation.Vertical ? new Vector3(0, 0, -90f) : Vector3.zero;
                    float centerDx = (off.dx + sw * 0.5f) - mw * 0.5f;
                    float centerDy = (off.dy + sh * 0.5f) - mh * 0.5f;
                    srt.anchoredPosition = new Vector2(centerDx * cs, -centerDy * cs);

                    var simg = subGo.GetComponent<Image>();
                    simg.raycastTarget = false;
                    simg.preserveAspect = true;
                    BindItemIcon(simg, sel, new Color(1f, 1f, 1f, 0.78f));

                    var soutl = subGo.GetComponent<Outline>();
                    soutl.effectColor = new Color(0.28f, 0.85f, 1f, 0.75f);
                    soutl.effectDistance = new Vector2(1f, -1f);
                }

                var badgeGo = new GameObject("GroupCountBadge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(GhostObj.transform, false);
                var brt = badgeGo.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(1f, 0f);
                brt.anchorMax = new Vector2(1f, 0f);
                brt.pivot = new Vector2(1f, 0f);
                brt.anchoredPosition = new Vector2(-2f, 2f);
                brt.sizeDelta = new Vector2(32f, 18f);
                var bimg = badgeGo.GetComponent<Image>();
                bimg.color = new Color(0.08f, 0.35f, 0.52f, 0.95f);
                bimg.raycastTarget = false;

                var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                txtGo.transform.SetParent(badgeGo.transform, false);
                var trt = txtGo.GetComponent<RectTransform>();
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = Vector2.zero;
                trt.offsetMax = Vector2.zero;
                var tmp = txtGo.GetComponent<TextMeshProUGUI>();
                tmp.text = $"x{DraggedGroup.Count}";
                tmp.fontSize = 12f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.raycastTarget = false;
            }
        }

        public static void BeginDragBuildWeapon(Weapon weapon, Sprite? sprite, Transform canvasRoot)
        {
            BeginDrag(weapon, ItemRotation.Horizontal, sprite, canvasRoot, isTraderItem: true);
            DraggedTraderItem = null;
            DraggedBuildWeapon = weapon;
            UpdateGhostSize();
        }

        public static void BeginDragRagfairOffer(EFT.UI.Ragfair.Offer offer, Sprite? sprite, Transform canvasRoot)
        {
            if (offer?.Item == null) return;
            BeginDrag(offer.Item, ItemRotation.Horizontal, sprite, canvasRoot, isTraderItem: true);
            DraggedTraderItem = null;
            DraggedRagfairOffer = offer;
            UpdateGhostSize();
        }

        public static void BeginDragCraftItem(string schemeId, Item item, Sprite? sprite, Transform canvasRoot)
        {
            if (string.IsNullOrEmpty(schemeId) || item == null) return;
            BeginDrag(item, ItemRotation.Horizontal, sprite, canvasRoot, isTraderItem: true);
            DraggedTraderItem = null;
            DraggedCraftSchemeId = schemeId;
            DraggedCraftItem = item;
            UpdateGhostSize();
        }

        public static void BeginDragClaimItem(Item item, Sprite? sprite, Transform canvasRoot, Action? onCompleted = null)
        {
            if (item == null) return;
            BeginDrag(item, ItemRotation.Horizontal, sprite, canvasRoot, isTraderItem: true);
            DraggedTraderItem = null;
            DraggedClaimItem = item;
            DraggedClaimItems = null;
            OnClaimItemCompleted = onCompleted;
            UpdateGhostSize();
        }

        public static void BeginDragClaimItems(List<Item> items, Sprite? sprite, Transform canvasRoot, Action? onCompleted = null)
        {
            if (items == null || items.Count == 0) return;
            if (items.Count == 1)
            {
                BeginDragClaimItem(items[0], sprite, canvasRoot, onCompleted);
                return;
            }
            BeginDrag(items[0], ItemRotation.Horizontal, sprite, canvasRoot, isTraderItem: true);
            DraggedTraderItem = null;
            DraggedClaimItem = items[0];
            DraggedClaimItems = new List<Item>(items);
            OnClaimItemCompleted = onCompleted;
            UpdateGhostSize();
        }

        public static void UpdateGhost()
        {
            var activeItem = DraggedItem ?? DraggedTraderItem ?? (Item?)DraggedBuildWeapon ?? DraggedRagfairOffer?.Item ?? DraggedCraftItem ?? DraggedClaimItem;
            if (GhostObj == null || activeItem == null) return;

            if (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))
            {
                EndDrag();
                return;
            }

            GhostObj.transform.position = Input.mousePosition;

            if ((DraggedItem != null || DraggedCraftItem != null || DraggedClaimItem != null) &&
                Input.GetKeyDown(KeyCode.R) && _lastRotateFrame != Time.frameCount)
            {
                _lastRotateFrame = Time.frameCount;
                DragRotation = DragRotation == ItemRotation.Horizontal ? ItemRotation.Vertical : ItemRotation.Horizontal;
                UpdateGhostSize();
            }
        }

        private static void UpdateGhostSize()
        {
            var activeItem = DraggedItem ?? DraggedTraderItem ?? (Item?)DraggedBuildWeapon ?? DraggedRagfairOffer?.Item ?? DraggedCraftItem ?? DraggedClaimItem;
            if (GhostObj == null || activeItem == null) return;
            var rt = GhostObj.GetComponent<RectTransform>();
            var sz = activeItem.CalculateCellSize();
            rt.sizeDelta = new Vector2(sz.X * 52f, sz.Y * 52f);
            rt.localEulerAngles = DragRotation == ItemRotation.Vertical ? new Vector3(0, 0, -90f) : Vector3.zero;
        }

        public static void EndDrag()
        {
            DraggedItem = null;
            IsSplitDrag = false;
            DraggedGroup.Clear();
            DraggedGroupOffsets.Clear();
            DraggedTraderItem = null;
            DraggedBuildWeapon = null;
            DraggedRagfairOffer = null;
            DraggedCraftSchemeId = null;
            DraggedCraftItem = null;
            DraggedClaimItem = null;
            DraggedClaimItems = null;
            DraggedHideoutSlot = null;
            OnClaimItemCompleted = null;
            if (GhostObj != null)
            {
                UnityEngine.Object.Destroy(GhostObj);
                GhostObj = null;
                GhostImg = null;
            }
        }

        private static readonly HashSet<string> _forcedIconPendingIds = new();

        private static ulong HashCompoundSlots(CompoundItem comp)
        {
            ulong hash = 14695981039346656037UL;
            HashSlotsRecursive(comp, ref hash);
            return hash;
        }

        private static void HashSlotsRecursive(CompoundItem comp, ref ulong hash)
        {
            if (comp.Slots == null) return;
            for (int i = 0; i < comp.Slots.Length; i++)
            {
                var slot = comp.Slots[i];
                if (FastMenuWidgets.IsBackpackWeaponSlot(slot)) continue;
                var child = slot?.ContainedItem;
                if (child == null) continue;
                string tpl = child.StringTemplateId;
                for (int c = 0; c < tpl.Length; c++)
                {
                    hash ^= tpl[c];
                    hash *= 1099511628211UL;
                }
                hash ^= 0xFF;
                hash *= 1099511628211UL;
                var togChild = child.GetItemComponent<TogglableComponent>();
                if (togChild != null)
                {
                    hash ^= (ulong)(togChild.On ? 0xA1 : 0x52);
                    hash *= 1099511628211UL;
                }
                if (child is CompoundItem nested && nested.Slots != null && nested.Slots.Length > 0)
                    HashSlotsRecursive(nested, ref hash);
            }
        }

        public static string GetIconCacheKey(Item item)
        {
            var foldComp = item.GetItemComponent<FoldableComponent>();
            // Do not split IconCache by collapsible container fold state — reuse full-size sprite for both states
            bool isFolded = foldComp != null && foldComp.Folded && !FoldableContainersSupport.IsCollapsibleContainer(item);
            string foldTag = isFolded ? ":F" : "";
            bool hasTogOn = (item.GetItemComponent<TogglableComponent>()?.On == true) ||
                (item is CompoundItem tci && tci.GetAllItems().Any(c => c != null && c.GetItemComponent<TogglableComponent>()?.On == true));
            string togTag = hasTogOn ? ":T" : "";
            if (item is CompoundItem comp && comp.Slots != null && comp.Slots.Length > 0)
                return $"{item.StringTemplateId}{foldTag}{togTag}:{HashCompoundSlots(comp):X16}";
            return $"{item.StringTemplateId}{foldTag}{togTag}";
        }

        public static void ClearIconCache()
        {
            IconCache.Clear();
            _forcedIconPendingIds.Clear();
        }

        public static bool TryGetCachedIcon(string key, out Sprite? sprite)
        {
            sprite = null;
            return !string.IsNullOrEmpty(key) && IconCache.TryGetValue(key, out sprite) && sprite != null;
        }

        public static void SetCachedIcon(string key, Sprite sprite)
        {
            if (!string.IsNullOrEmpty(key) && sprite != null)
                IconCache[key] = sprite;
        }

        internal static async System.Threading.Tasks.Task RunToggleOrFoldAndRefreshAsync(
            Item item, System.Threading.Tasks.Task tx, Action? onAfterTx)
        {
            try
            {
                await tx;
                onAfterTx?.Invoke();
                InvalidateItemIcon(item);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"RunToggleOrFoldAndRefreshAsync error: {ex.Message}");
            }
        }

        public static void InvalidateItemIcon(Item? item)
        {
            if (item == null) return;
            // Collapsible rigs/backpacks reuse their normal full-size icon stretched into Width x 1 when folded;
            // never ask EFT to overwrite the icon cache with a tiny 1-row baked sprite.
            if (FoldableContainersSupport.IsCollapsibleContainer(item))
            {
                if (FoldableContainersSupport.IsFolded(item))
                    return;
            }
            string prefix = item.StringTemplateId;
            if (!string.IsNullOrEmpty(prefix))
            {
                foreach (var k in IconCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                    IconCache.Remove(k);
            }
            _forcedIconPendingIds.Add(item.Id);
            try
            {
                int startFrame = Time.frameCount;
                var forcedIcon = ItemViewFactory.LoadItemIcon(item, 1, true);
                if (forcedIcon != null)
                {
                    var initialSprite = forcedIcon.Sprite;
                    bool done = false;
                    forcedIcon.Changed.Bind(() =>
                    {
                        if (done || forcedIcon.Sprite == null) return;
                        if (Time.frameCount == startFrame && forcedIcon.Sprite == initialSprite) return;
                        done = true;
                        _forcedIconPendingIds.Remove(item.Id);
                        IconCache[GetIconCacheKey(item)] = forcedIcon.Sprite;
                        OnRefreshRequested?.Invoke();
                    });
                }
            }
            catch { _forcedIconPendingIds.Remove(item.Id); }
        }

        public static void BindItemIcon(Image img, Item item, Color? loadedColor = null)
        {
            if (img == null || item == null) return;
            bool unexamined = loadedColor == null && InvController != null && !InvController.Examined(item);
            bool inoperable = loadedColor == null && !unexamined && FastMenuWidgets.IsWeaponInoperable(item, out _);
            Color targetColor = loadedColor ?? (unexamined
                ? new Color(0.05f, 0.05f, 0.05f, 0.92f)
                : (inoperable ? new Color(0.85f, 0.20f, 0.20f, 1f) : Color.white));
            string key = GetIconCacheKey(item);
            bool pendingForced = _forcedIconPendingIds.Contains(item.Id);
            if (!pendingForced && !string.IsNullOrEmpty(key) && IconCache.TryGetValue(key, out var cached) && cached != null)
            {
                img.color = targetColor;
                img.sprite = cached;
                return;
            }
            var itemIcon = ItemViewFactory.LoadItemIcon(item, 1, false);
            if (itemIcon.Sprite != null)
            {
                if (!pendingForced && !string.IsNullOrEmpty(key)) IconCache[key] = itemIcon.Sprite;
                img.color = targetColor;
                img.sprite = itemIcon.Sprite;
            }
            else
            {
                img.color = Color.clear;
                var barGo = new GameObject("IconLoadBar", typeof(RectTransform), typeof(Image));
                barGo.transform.SetParent(img.transform, false);
                var brt = barGo.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(0.15f, 0.08f);
                brt.anchorMax = new Vector2(0.85f, 0.16f);
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
                var bimg = barGo.GetComponent<Image>();
                bimg.color = new Color(0.85f, 0.72f, 0.35f, 0.75f);
                bimg.raycastTarget = false;

                itemIcon.Changed.Bind(() =>
                {
                    if (itemIcon.Sprite != null)
                    {
                        if (!string.IsNullOrEmpty(key)) IconCache[key] = itemIcon.Sprite;
                        if (img != null)
                        {
                            img.sprite = itemIcon.Sprite;
                            img.color = targetColor;
                        }
                        if (barGo != null) UnityEngine.Object.Destroy(barGo);
                    }
                });
            }
        }

        public static bool IsInEquipment(InventoryController? invController, Item? item)
        {
            var eq = invController?.Inventory?.Equipment;
            var stash = invController?.Inventory?.Stash;
            if (eq == null || item == null) return false;
            var cur = item;
            int guard = 0;
            while (cur != null && guard++ < 32)
            {
                if (ReferenceEquals(cur, stash)) return false;
                if (ReferenceEquals(cur, eq)) return true;
                cur = cur.CurrentAddress?.Container?.ParentItem;
            }
            return false;
        }

        private static bool IsAddrInEquipment(InventoryController? invController, ItemAddress? addr)
        {
            var eq = invController?.Inventory?.Equipment;
            var stash = invController?.Inventory?.Stash;
            if (eq == null || addr == null) return false;
            var cur = addr.Container?.ParentItem;
            int guard = 0;
            while (cur != null && guard++ < 32)
            {
                if (ReferenceEquals(cur, stash)) return false;
                if (ReferenceEquals(cur, eq)) return true;
                cur = cur.CurrentAddress?.Container?.ParentItem;
            }
            return false;
        }

        private static readonly List<System.Threading.Tasks.Task> _pendingNetTx = new();

        public static void TrackPendingTransaction(System.Threading.Tasks.Task? tx)
        {
            if (tx == null || tx.IsCompleted) return;
            lock (_pendingNetTx)
            {
                _pendingNetTx.RemoveAll(t => t == null || t.IsCompleted);
                _pendingNetTx.Add(tx);
            }
        }

        public static async System.Threading.Tasks.Task WaitPendingTransactionsAsync()
        {
            System.Threading.Tasks.Task[] snapshot;
            lock (_pendingNetTx)
            {
                _pendingNetTx.RemoveAll(t => t == null || t.IsCompleted);
                snapshot = _pendingNetTx.ToArray();
            }
            if (snapshot.Length > 0)
            {
                try { await System.Threading.Tasks.Task.WhenAny(System.Threading.Tasks.Task.WhenAll(snapshot), System.Threading.Tasks.Task.Delay(3000)); } catch { }
            }
        }

        private static async void FlushBackendAfterMoveAsync(System.Threading.Tasks.Task? txTask)
        {
            try
            {
                if (txTask != null) await txTask;
                if (!IsActuallyInRaid && EftSession != null)
                    await EftSession.FlushOperationQueue();
            }
            catch { }
        }

        private static bool ContainsMultitoolRecursive(Item? item)
        {
            if (item == null) return false;
            if (item.StringTemplateId == "544fb5454bdc2df8738b456a" ||
                item.GetType().Name.IndexOf("Multitool", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (item is CompoundItem ci)
            {
                if (ci.Grids != null)
                {
                    for (int gi = 0; gi < ci.Grids.Length; gi++)
                    {
                        var g = ci.Grids[gi];
                        if (g == null) continue;
                        foreach (var sub in g.Items)
                            if (ContainsMultitoolRecursive(sub)) return true;
                    }
                }
                if (ci.Slots != null)
                {
                    for (int si = 0; si < ci.Slots.Length; si++)
                    {
                        var sub = ci.Slots[si]?.ContainedItem;
                        if (ContainsMultitoolRecursive(sub)) return true;
                    }
                }
            }
            return false;
        }

        public static bool HasMultitoolInRaidSlots(InventoryController? invCtrl)
        {
            var equip = invCtrl?.Inventory?.Equipment;
            if (equip == null) return false;

            if (ContainsMultitoolRecursive(equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem))
                return true;
            if (ContainsMultitoolRecursive(equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem))
                return true;

            if (equip.Slots != null)
            {
                for (int i = 0; i < equip.Slots.Length; i++)
                {
                    var s = equip.Slots[i];
                    if (s != null && s.ID != null && s.ID.StartsWith("SpecialSlot", StringComparison.OrdinalIgnoreCase))
                    {
                        if (ContainsMultitoolRecursive(s.ContainedItem)) return true;
                    }
                }
            }
            return false;
        }

        public static bool CanBypassInRaidModdingLock(InventoryController? invCtrl)
        {
            int mode = FastMenuPlugin.GetInRaidModdingMode();
            if (mode == 2) return true;
            if (mode == 1) return HasMultitoolInRaidSlots(invCtrl);
            return false;
        }

        [HarmonyLib.HarmonyPatch(typeof(Mod), nameof(Mod.RaidModdable), HarmonyLib.MethodType.Getter)]
        private static class ModRaidModdableBypassPatch
        {
            private static void Postfix(ref bool __result)
            {
                if (!__result && IsActuallyInRaid && CanBypassInRaidModdingLock(InvController))
                    __result = true;
            }
        }

        public static bool IsArmorPlateBlockedInRaid(InventoryController? invCtrl, Slot? slot, Item? item)
        {
            if (!IsActuallyInRaid || slot == null) return false;
            bool isPlate = item is EFT.InventoryLogic.ArmorPlate || slot.ContainedItem is EFT.InventoryLogic.ArmorPlate ||
                (!string.IsNullOrEmpty(slot.ID) && slot.ID.IndexOf("plate", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!isPlate) return false;
            var equip = invCtrl?.Inventory?.Equipment;
            var parentItem = slot.ParentItem;
            if (equip == null || parentItem == null) return false;
            return parentItem.Parent?.Container is Slot eqSlot && eqSlot.ParentItem == equip;
        }

        public static bool IsWeaponModBlockedInRaid(InventoryController? invCtrl, Slot? slot, Item? modItem)
        {
            if (!IsActuallyInRaid || slot == null) return false;
            if (slot.Locked) return true;
            if (IsArmorPlateBlockedInRaid(invCtrl, slot, modItem)) return true;
            if (slot.ParentItem is not Weapon && slot.ParentItem is not Mod) return false;
            if (CanBypassInRaidModdingLock(invCtrl)) return false;
            return slot.Required || (modItem is Mod m && !m.RaidModdable);
        }

        public static bool IsWeaponModItemBlockedToRemoveInRaid(InventoryController? invCtrl, Item? item)
        {
            if (!IsActuallyInRaid || item == null) return false;
            return item.Parent?.Container is Slot pSlot && IsWeaponModBlockedInRaid(invCtrl, pSlot, item);
        }

        public static bool IsSplitDragFor(Item? dragged)
        {
            if (dragged == null || dragged.StackObjectsCount <= 1) return false;
            bool isActiveDrag = ReferenceEquals(DraggedItem, dragged) && Vector2.Distance(DragPressPosition, Input.mousePosition) >= 18f;
            return isActiveDrag && (IsSplitDrag || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
        }

        public static bool TryMove(InventoryController invController, Item dragged, ItemAddress targetAddr, bool simulate = false, bool skipRefresh = false)
        {
            if (dragged == null)
                return false;
            if (dragged.Owner != invController &&
                !(IsActuallyInRaid && InRaidInventoryHUD.ActiveLootContainer != null &&
                  dragged.Owner == InRaidInventoryHUD.ActiveLootContainer.Owner) &&
                !(IsActuallyInRaid && InRaidInventoryHUD.IsReachableFloorVicinityItem(dragged)) &&
                !(!IsActuallyInRaid && (IsInEquipment(invController, dragged) ||
                    (invController.Inventory?.Stash != null && dragged.IsChildOf(invController.Inventory.Stash)))))
            {
                if (!simulate) DevMenuAutotest.LogLiveEvent($"TryMove blocked by Owner: {dragged.LocalizedShortName()}, owner={dragged.Owner?.GetType().Name}, invCtrl={invController?.GetType().Name}");
                return false;
            }
            if (dragged.QuestItem && !IsActuallyInRaid)
            {
                var qRaid = invController?.Inventory?.QuestRaidItems;
                var qStash = invController?.Inventory?.QuestStashItems;
                var targetParent = targetAddr?.Container?.ParentItem;
                bool targetIsQuestInv = targetParent != null &&
                    (ReferenceEquals(targetParent, qRaid) || ReferenceEquals(targetParent, qStash) ||
                     (qRaid != null && targetParent.IsChildOf(qRaid)) ||
                     (qStash != null && targetParent.IsChildOf(qStash)));
                if (!targetIsQuestInv)
                    return false;
            }
            if (IsRaidLoadingLocked && (IsInEquipment(invController, dragged) || IsAddrInEquipment(invController, targetAddr)))
            {
                if (!simulate) DevMenuAutotest.LogLiveEvent($"TryMove blocked by IsRaidLoadingLocked: {dragged.LocalizedShortName()}");
                return false;
            }
            if (dragged is Magazine && dragged.Parent?.Container is Slot pSlot &&
                pSlot.ParentItem is Weapon pw &&
                (dragged is CylinderMagazine || (IsActuallyInRaid && (pw.ReloadMode == Weapon.EReloadMode.InternalMagazine || pSlot.Locked))))
                return false;
            if (IsWeaponModItemBlockedToRemoveInRaid(invController, dragged))
                return false;
            if (targetAddr?.Container is Slot dstWeaponSlot && IsWeaponModBlockedInRaid(invController, dstWeaponSlot, dragged))
                return false;

            if (IsSplitDragFor(dragged))
            {
                if (targetAddr.Equals(dragged.CurrentAddress))
                    return false;
                var testRes = ItemManipulator.SplitMax(dragged, 1, targetAddr, invController, invController, true);
                if (simulate) return testRes.Succeeded;
                if (testRes.Succeeded)
                {
                    var canvasRoot = GhostObj != null ? GhostObj.transform.parent : null;
                    EndDrag();
                    CustomTradersView.OpenQuantityPopup(canvasRoot, null, dragged, Math.Max(1, dragged.StackObjectsCount - 1), 0, "", count =>
                    {
                        var splitRes = ItemManipulator.SplitMax(dragged, count, targetAddr, invController, invController, true);
                        if (!splitRes.Succeeded) return;
                        InRaidMagLoader.NotifyInventoryAction();
                        var tx = invController.TryRunNetworkTransaction(splitRes, null);
                        TrackPendingTransaction(tx);
                        FlushBackendAfterMoveAsync(tx);
                        OnItemMoved?.Invoke(dragged);
                        OnRefreshRequested?.Invoke();
                    }, isSplit: true);
                    return true;
                }
                return false;
            }

            bool srcInEquip = !IsActuallyInRaid && IsInEquipment(invController, dragged);
            bool dstInEquip = !IsActuallyInRaid && IsAddrInEquipment(invController, targetAddr);
            bool traceEquip = !simulate && (srcInEquip || dstInEquip);
            if (traceEquip)
                DevMenuAutotest.LogFreezeTrace($"TryMove start: {dragged.LocalizedShortName()} srcEq={srcInEquip} dstEq={dstInEquip} dst={targetAddr?.Container?.ID}");
            bool bpWeaponSlotTouched = FastMenuWidgets.IsBackpackGunSlotModInstalled &&
                (FastMenuWidgets.IsItemOrSlotInBackpackWeapon(dragged, dragged.Parent?.Container as Slot) ||
                 FastMenuWidgets.IsItemOrSlotInBackpackWeapon(targetAddr?.Container?.ParentItem, targetAddr?.Container as Slot));
            var res = ItemManipulator.Move(dragged, targetAddr, invController, true);
            if (simulate) return res.Succeeded;
            if (res.Succeeded && FoldableContainersSupport.IsFolded(dragged) &&
                targetAddr?.Container is Slot eqSlot && eqSlot.ParentItem is InventoryEquipment)
            {
                // Auto-unfold folded backpack/vest when equipping onto player or enemy
                FoldableContainersSupport.TryForceUnfoldForEquip(dragged);
            }
            if (traceEquip)
                DevMenuAutotest.LogFreezeTrace($"TryMove Move result: ok={res.Succeeded} err={res.Error}");
            if (!res.Succeeded)
            {
                DevMenuAutotest.LogLiveEvent($"TryMove Move FAILED: {dragged.LocalizedShortName()} -> {targetAddr?.Container?.ID}: {res.Error}");
            }
            if (res.Succeeded)
            {
                bool wasFloorItem = IsActuallyInRaid && InRaidInventoryHUD.IsKnownFloorVicinityItem(dragged);
                Item? floorSrcRoot = IsActuallyInRaid ? InRaidInventoryHUD.FindRootFloorItem(dragged) : null;
                Item? floorDstRoot = IsActuallyInRaid ? InRaidInventoryHUD.FindRootFloorItem(targetAddr?.Container?.ParentItem) : null;
                if (wasFloorItem) InRaidInventoryHUD.NotifyFloorItemPickedUp(dragged, force: true);
                EndDrag();
                InRaidMagLoader.NotifyInventoryAction();
                if (traceEquip) DevMenuAutotest.LogFreezeTrace("TryMove before TryRunNetworkTransaction");
                var tx = invController.TryRunNetworkTransaction(res, wasFloorItem ? _ => InRaidInventoryHUD.MarkDirtyIfOpen() : null);
                if (traceEquip) DevMenuAutotest.LogFreezeTrace("TryMove after TryRunNetworkTransaction");
                TrackPendingTransaction(tx);
                FlushBackendAfterMoveAsync(tx);
                OnItemMoved?.Invoke(dragged);
                if (floorSrcRoot != null && floorSrcRoot != dragged)
                    InRaidInventoryHUD.RefreshFloorItemVisuals(floorSrcRoot);
                if (floorDstRoot != null && floorDstRoot != dragged && floorDstRoot != floorSrcRoot)
                    InRaidInventoryHUD.RefreshFloorItemVisuals(floorDstRoot);
                if (bpWeaponSlotTouched)
                    FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                if (!skipRefresh || wasFloorItem)
                {
                    if (!IsActuallyInRaid && (OnEquipRefreshRequested != null || OnStashRefreshRequested != null))
                    {
                        if (srcInEquip && dstInEquip)
                        {
                            if (traceEquip) DevMenuAutotest.LogFreezeTrace("TryMove before OnEquipRefreshRequested");
                            OnEquipRefreshRequested?.Invoke();
                            CustomInspectWindow.RefreshAllOpen();
                            if (traceEquip) DevMenuAutotest.LogFreezeTrace("TryMove after OnEquipRefreshRequested");
                        }
                        else if (!srcInEquip && !dstInEquip)
                        {
                            OnStashRefreshRequested?.Invoke();
                            CustomInspectWindow.RefreshAllOpen();
                        }
                        else
                        {
                            if (traceEquip) DevMenuAutotest.LogFreezeTrace("TryMove before OnStash+OnEquipRefreshRequested");
                            OnStashRefreshRequested?.Invoke();
                            OnEquipRefreshRequested?.Invoke();
                            CustomInspectWindow.RefreshAllOpen();
                            if (traceEquip) DevMenuAutotest.LogFreezeTrace("TryMove after OnStash+OnEquipRefreshRequested");
                        }
                    }
                    else
                    {
                        OnRefreshRequested?.Invoke();
                    }
                }
                return true;
            }
            string errStr = res.Error?.ToString() ?? "";
            if (errStr.IndexOf("missing vital parts", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string partInfo = errStr;
                int idx = errStr.IndexOf("missing vital parts:", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) partInfo = errStr.Substring(idx + "missing vital parts:".Length).Trim();
                try
                {
                    EFT.Communications.NotificationManager.DisplayWarningNotification(
                        Loc.T($"Нельзя экипировать {dragged.LocalizedShortName()}: отсутствует важная деталь ({partInfo})", $"Cannot equip {dragged.LocalizedShortName()}: missing vital part ({partInfo})"));
                }
                catch { }
            }
            FastMenuPlugin.Log.LogWarning($"[FastMenu] Move failed ({dragged.LocalizedShortName()} -> {targetAddr}): {res.Error}");
            return false;
        }

        public static bool IsItemLockedOrInLockedContainer(Item? item) =>
            item != null && (item.PinLockState == EItemPinLockState.Locked || item.GetAllParentItems().Any(p => p != null && p.PinLockState == EItemPinLockState.Locked));

        public static bool PrepareTraderRequisites(EFT.Trading.Assortment assort, IEnumerable<Item>? stashItems)
        {
            if (assort?.CurrentRequisites == null) return true;
            var items = stashItems?.Where(i => i != null).ToList();
            if (items == null) return !assort.CurrentRequisites.Any(r => r != null && !r.Enough);
            foreach (var req in assort.CurrentRequisites)
            {
                if (req == null || req.Enough) continue;
                foreach (var stIt in items)
                {
                    if (stIt.StackObjectsCount <= 0 || stIt.Parent?.Container == null) continue;
                    if (IsItemLockedOrInLockedContainer(stIt)) continue;
                    if (req.IsRequired(stIt))
                    {
                        req.PrepareItem(stIt);
                        if (req.Enough) break;
                    }
                }
            }
            return !assort.CurrentRequisites.Any(r => r != null && !r.Enough);
        }

        public static bool IsActuallyInRaid =>
            !FastMenuUI.IsInFirstPersonHideout &&
            Comfort.Common.Singleton<EFT.GameWorld>.Instantiated &&
            Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer != null &&
            !(Comfort.Common.Singleton<EFT.GameWorld>.Instance.MainPlayer is EFT.HideoutPlayer);

        public static void UnloadItemSmart(InventoryController invController, Item itemToMove, Item sourceOwner)
        {
            if (invController == null || itemToMove == null || sourceOwner == null) return;
            bool inRaid = IsActuallyInRaid;
            if (itemToMove is Magazine && sourceOwner is Weapon sw &&
                (itemToMove is CylinderMagazine || (inRaid && (sw.ReloadMode == Weapon.EReloadMode.InternalMagazine || (sw.GetMagazineSlot()?.Locked ?? false)))))
                return;
            var equip = invController.Inventory?.Equipment;
            var stash = invController.Inventory?.Stash;

            bool TryPlaceInContainer(CompoundItem? c)
            {
                if (c == null) return false;
                var res = ItemManipulator.QuickFindAppropriatePlace(itemToMove, invController, new[] { c }, ItemManipulator.EMoveItemOrder.PickUp, true);
                if (!res.Succeeded) return false;
                _ = invController.TryRunNetworkTransaction(res, null);
                OnRefreshRequested?.Invoke();
                return true;
            }

            var parentContainer = sourceOwner.Parent?.Container?.ParentItem as CompoundItem;
            bool inEquipment = IsInEquipment(invController, sourceOwner);

            // 1. If weapon/item is inside a bag/rig/container (not directly in equipment or stash), try that bag first
            if (!inEquipment && parentContainer != null && parentContainer != equip && parentContainer != stash)
            {
                if (TryPlaceInContainer(parentContainer)) return;
            }

            // 2. If in equipment (or bag had no space): Rig -> Pockets -> Backpack
            if (inEquipment || (parentContainer != null && parentContainer != stash))
            {
                if (equip != null)
                {
                    if (TryPlaceInContainer(equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem)) return;
                    if (TryPlaceInContainer(equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem)) return;
                    if (TryPlaceInContainer(equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem)) return;
                }
            }

            // 3. Stash (only out of raid)
            if (!inRaid && stash != null && TryPlaceInContainer(stash))
                return;

            // 4. In raid: drop to ground if no space in rig/pockets/backpack
            if (inRaid && invController.CanThrow(itemToMove))
            {
                invController.ThrowItem(itemToMove, false, null);
                OnRefreshRequested?.Invoke();
            }
        }

        private static async System.Threading.Tasks.Task LoadAllEmptyCamorasAsync(
            InventoryController invController, CylinderMagazine cyl, Ammo ammo)
        {
            if (cyl.Camoras != null)
            {
                foreach (var camora in cyl.Camoras)
                {
                    if (ammo == null || ammo.StackObjectsCount <= 0 || ammo.Parent?.Container == null) break;
                    if (camora == null || camora.ContainedItem != null || !camora.CanAccept(ammo)) continue;
                    var addr = camora.CreateItemAddress();
                    var res = ammo.StackObjectsCount <= 1
                        ? (Diz.LanguageExtensions.OperationResult)ItemManipulator.Move(ammo, addr, invController, true)
                        : ItemManipulator.SplitExact(ammo, 1, addr, invController, invController, true);
                    if (res.Succeeded)
                        await invController.TryRunNetworkTransaction(res, null);
                }
            }
            if (!IsInEquipment(invController, cyl) && !IsInEquipment(invController, ammo) && OnStashRefreshRequested != null)
                OnStashRefreshRequested.Invoke();
            else
                OnRefreshRequested?.Invoke();
        }

        public static bool TryDropOnOccupiedSlotContent(InventoryController? invController, Item? existing, Item? dragged)
        {
            if (invController == null || existing == null || dragged == null) return false;
            if (TryDropOnItem(invController, dragged, existing))
            {
                InvalidateItemIcon(existing);
                return true;
            }
            if (existing is CompoundItem slotSub)
            {
                var nestedTarget = CustomInspectWindow.TryFindAcceptingSlotRecursive(slotSub, dragged, invController);
                if (nestedTarget != null && TryMove(invController, dragged, nestedTarget.CreateItemAddress()))
                {
                    InvalidateItemIcon(existing);
                    return true;
                }
            }
            return false;
        }

        public static bool TryDropOnItem(InventoryController invController, Item dragged, Item targetItem)
        {
            if (dragged == null || targetItem == null || dragged == targetItem) return false;

            if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !IsSplitDrag && DraggedGroup.Count > 1)
            {
                if (targetItem is CompoundItem grpContainer &&
                    ((grpContainer.Grids != null && grpContainer.Grids.Length > 0) ||
                     (grpContainer.Slots != null && grpContainer.Slots.Length > 0)))
                    return TryDropGroupOnContainer(invController, DraggedGroup.ToList(), grpContainer);
                return false;
            }
            if (IsRaidLoadingLocked && (IsInEquipment(invController, dragged) || IsInEquipment(invController, targetItem)))
                return false;

            if (FastMenuWidgets.IsRepairMaxDurabilityModInstalled &&
                FastMenuWidgets.TryRepairMaxDurability(invController, dragged, targetItem))
            {
                EndDrag();
                InvalidateItemIcon(targetItem);
                if (!IsInEquipment(invController, targetItem) && !IsInEquipment(invController, dragged) && OnStashRefreshRequested != null)
                    OnStashRefreshRequested.Invoke();
                else
                    OnRefreshRequested?.Invoke();
                CustomInspectWindow.RefreshAllOpen();
                return true;
            }

            // 0. Load ammo into magazine (including cylinder camoras and inserted internal mags)
            if (dragged is Ammo ammo && targetItem is Magazine mag)
            {
                bool inRaid = IsActuallyInRaid;
                if (inRaid)
                {
                    if (FastMenuWidgets.CanLoadAmmoIntoMag(mag, ammo))
                    {
                        EndDrag();
                        InRaidMagLoader.StartLoading(invController, ammo, mag);
                        return true;
                    }
                }
                else if (mag is CylinderMagazine cyl)
                {
                    if (FastMenuWidgets.CanLoadAmmoIntoMag(cyl, ammo))
                    {
                        EndDrag();
                        _ = LoadAllEmptyCamorasAsync(invController, cyl, ammo);
                        return true;
                    }
                }
                else
                {
                    var loadRes = FastMenuWidgets.ApplyAmmoToMag(invController, mag, ammo, ammo.StackObjectsCount, true);
                    if (loadRes.Succeeded)
                    {
                        EndDrag();
                        _ = invController.TryRunNetworkTransaction(loadRes, null);
                        if (!IsInEquipment(invController, mag) && !IsInEquipment(invController, ammo) && OnStashRefreshRequested != null)
                            OnStashRefreshRequested.Invoke();
                        else
                            OnRefreshRequested?.Invoke();
                        return true;
                    }
                }
            }

            // 0b. Load compatible magazine into weapon (old magazine -> rig, or throw on ground in raid)
            if (dragged is Magazine newMag && targetItem is Weapon wep)
            {
                var magSlot = wep.GetMagazineSlot();
                if (magSlot != null && ItemManipulator.CheckMoveIgnoringTargetItem(newMag, magSlot, invController).Succeeded)
                {
                    var oldMag = magSlot.ContainedItem;
                    if (oldMag == null)
                    {
                        if (TryMove(invController, newMag, magSlot.CreateItemAddress()))
                            return true;
                    }
                    else if (oldMag != null && oldMag != newMag)
                    {
                        var srcAddr = newMag.CurrentAddress;
                        if (srcAddr != null)
                        {
                            var swapRes = ItemManipulator.Swap(newMag, magSlot.CreateItemAddress(), oldMag, srcAddr, invController, true);
                            if (swapRes.Succeeded)
                            {
                                EndDrag();
                                _ = invController.TryRunNetworkTransaction(swapRes, null);
                                if (!IsActuallyInRaid && !IsInEquipment(invController, newMag) && !IsInEquipment(invController, wep) && OnStashRefreshRequested != null)
                                    OnStashRefreshRequested.Invoke();
                                else
                                    OnRefreshRequested?.Invoke();
                                return true;
                            }
                        }

                        var rig = invController.Inventory?.Equipment?.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem;
                        bool movedOld = false;
                        if (rig != null)
                        {
                            var rigRes = ItemManipulator.QuickFindAppropriatePlace(oldMag, invController, new[] { rig }, ItemManipulator.EMoveItemOrder.PickUp, false);
                            if (rigRes.Succeeded)
                            {
                                _ = invController.TryRunNetworkTransaction(rigRes, null);
                                movedOld = true;
                            }
                        }
                        if (!movedOld && IsActuallyInRaid && invController.CanThrow(oldMag))
                        {
                            invController.ThrowItem(oldMag, false, null);
                            movedOld = true;
                        }
                        if (movedOld && TryMove(invController, newMag, magSlot.CreateItemAddress()))
                            return true;
                    }
                }
            }

            // 0c. Load round into weapon chamber or directly into non-extractable internal mag / cylinder
            if (dragged is Ammo chAmmo && targetItem is Weapon chWep)
            {
                bool nonExtractable = FastMenuWidgets.HasNonExtractableMagazine(chWep);
                var wepInternalMag = nonExtractable ? chWep.GetCurrentMagazine() : null;

                if (chWep.Chambers != null)
                {
                    foreach (var ch in chWep.Chambers)
                    {
                        if (ch == null || ch.ContainedItem != null || !ch.CanAccept(chAmmo)) continue;
                        if (chAmmo.StackObjectsCount <= 1)
                        {
                            if (TryMove(invController, chAmmo, ch.CreateItemAddress()))
                            {
                                RaidMagAmmoKnowledge.RecordKnownChamber(chWep);
                                return true;
                            }
                        }
                        else
                        {
                            var spRes = ItemManipulator.SplitExact(chAmmo, 1, ch.CreateItemAddress(), invController, invController, true);
                            if (spRes.Succeeded)
                            {
                                RaidMagAmmoKnowledge.RecordKnownChamber(chWep);
                                EndDrag();
                                _ = invController.TryRunNetworkTransaction(spRes, null);
                                if (!IsInEquipment(invController, chWep) && !IsInEquipment(invController, chAmmo) && OnStashRefreshRequested != null)
                                    OnStashRefreshRequested.Invoke();
                                else
                                    OnRefreshRequested?.Invoke();
                                return true;
                            }
                        }
                    }
                }

                if (wepInternalMag != null && FastMenuWidgets.CanLoadAmmoIntoMag(wepInternalMag, chAmmo))
                {
                    if (IsActuallyInRaid)
                    {
                        EndDrag();
                        InRaidMagLoader.StartLoading(invController, chAmmo, wepInternalMag, queueWeapon: chWep);
                        return true;
                    }
                    else if (wepInternalMag is CylinderMagazine cylMag)
                    {
                        EndDrag();
                        _ = LoadAllEmptyCamorasAsync(invController, cylMag, chAmmo);
                        return true;
                    }
                    else
                    {
                        int loadCount = Math.Min(chAmmo.StackObjectsCount, wepInternalMag.MaxCount - wepInternalMag.Count);
                        var loadRes = FastMenuWidgets.ApplyAmmoToMag(invController, wepInternalMag, chAmmo, loadCount, true);
                        if (loadRes.Succeeded)
                        {
                            EndDrag();
                            _ = invController.TryRunNetworkTransaction(loadRes, null);
                            if (!IsInEquipment(invController, chWep) && !IsInEquipment(invController, chAmmo) && OnStashRefreshRequested != null)
                                OnStashRefreshRequested.Invoke();
                            else
                                OnRefreshRequested?.Invoke();
                            return true;
                        }
                    }
                }
            }

            // 1. Try Merge / Split-Transfer (stackable money, ammo, etc.)
            bool isActiveDrag = ReferenceEquals(DraggedItem, dragged) && Vector2.Distance(DragPressPosition, Input.mousePosition) >= 18f;
            bool splitActive = isActiveDrag && (IsSplitDrag || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
            if (splitActive && dragged.StackObjectsCount > 1 && dragged.TemplateId == targetItem.TemplateId)
            {
                int maxTransfer = Math.Min(dragged.StackObjectsCount, Math.Max(0, targetItem.StackMaxSize - targetItem.StackObjectsCount));
                if (maxTransfer > 0)
                {
                    var testTx = ItemManipulator.TransferMax(dragged, targetItem, 1, invController, true);
                    if (testTx.Succeeded)
                    {
                        var canvasRoot = GhostObj != null ? GhostObj.transform.parent : null;
                        EndDrag();
                        CustomTradersView.OpenQuantityPopup(canvasRoot, null, dragged, maxTransfer, 0, "", count =>
                        {
                            var txResSplit = ItemManipulator.TransferMax(dragged, targetItem, count, invController, true);
                            if (!txResSplit.Succeeded) return;
                            InRaidMagLoader.NotifyInventoryAction();
                            var tx = invController.TryRunNetworkTransaction(txResSplit, _ => OnRefreshRequested?.Invoke());
                            TrackPendingTransaction(tx);
                            FlushBackendAfterMoveAsync(tx);
                            OnRefreshRequested?.Invoke();
                        }, isSplit: true);
                        return true;
                    }
                }
            }

            if (ConsumableMergeSupport.CanMerge(dragged, targetItem))
            {
                bool merged = ConsumableMergeSupport.TryMergeConsumables(invController, dragged, targetItem, () =>
                {
                    if (!IsActuallyInRaid && !IsInEquipment(invController, dragged) && !IsInEquipment(invController, targetItem) && OnStashRefreshRequested != null)
                        OnStashRefreshRequested.Invoke();
                    else
                        OnRefreshRequested?.Invoke();
                });
                if (merged)
                {
                    EndDrag();
                    return true;
                }
            }

            var mergeRes = ItemManipulator.Merge(dragged, targetItem, invController, true);
            if (mergeRes.Succeeded)
            {
                EndDrag();
                _ = invController.TryRunNetworkTransaction(mergeRes, null);
                if (!IsActuallyInRaid && !IsInEquipment(invController, dragged) && !IsInEquipment(invController, targetItem) && OnStashRefreshRequested != null)
                    OnStashRefreshRequested.Invoke();
                else
                    OnRefreshRequested?.Invoke();
                return true;
            }

            // 2. Try TransferMax (partial stack)
            var txRes = ItemManipulator.TransferMax(dragged, targetItem, int.MaxValue, invController, true);
            if (txRes.Succeeded)
            {
                EndDrag();
                _ = invController.TryRunNetworkTransaction(txRes, null);
                if (!IsActuallyInRaid && !IsInEquipment(invController, dragged) && !IsInEquipment(invController, targetItem) && OnStashRefreshRequested != null)
                    OnStashRefreshRequested.Invoke();
                else
                    OnRefreshRequested?.Invoke();
                return true;
            }

            // 3. Try placing into attachment / armor plate / magazine slot on targetItem (recursively, e.g. scope -> upper receiver)
            if (targetItem is CompoundItem slotHost && TryInstallIntoSlotsRecursive(slotHost, dragged, invController))
                return true;

            // 4. Fallback: try placing inside CompoundItem grids (Backpack, Case, Rig)
            if (targetItem is CompoundItem container && container.Grids != null && container.Grids.Length > 0)
            {
                if (!splitActive && dragged.StackMaxSize > 1 && dragged.StackObjectsCount > 1)
                {
                    // Move whole stack via QuickFindAppropriatePlace (respects filters, pin-lock, count limits)
                    var qRes = ItemManipulator.QuickFindAppropriatePlace(dragged, invController, new[] { container }, ItemManipulator.EMoveItemOrder.PickUp, true);
                    if (qRes.Succeeded)
                    {
                        EndDrag();
                        InRaidMagLoader.NotifyInventoryAction();
                        var tx = invController.TryRunNetworkTransaction(qRes, null);
                        TrackPendingTransaction(tx);
                        FlushBackendAfterMoveAsync(tx);
                        OnItemMoved?.Invoke(dragged);
                        OnRefreshRequested?.Invoke();
                        return true;
                    }

                    // Otherwise top up matching partial stacks inside container, then move any remainder into a free cell
                    bool anyMoved = false;
                    foreach (var grid in container.Grids)
                    {
                        if (grid == null) continue;
                        foreach (var existing in grid.Items.ToList())
                        {
                            if (existing == null || existing == dragged || existing.TemplateId != dragged.TemplateId) continue;
                            if (existing.StackObjectsCount >= existing.StackMaxSize) continue;
                            if (dragged.CurrentAddress == null || dragged.StackObjectsCount <= 0) break;

                            int canAdd = existing.StackMaxSize - existing.StackObjectsCount;
                            if (dragged.StackObjectsCount <= canAdd)
                            {
                                var mr = ItemManipulator.Merge(dragged, existing, invController, true);
                                if (mr.Succeeded)
                                {
                                    EndDrag();
                                    InRaidMagLoader.NotifyInventoryAction();
                                    var tx = invController.TryRunNetworkTransaction(mr, null);
                                    TrackPendingTransaction(tx);
                                    FlushBackendAfterMoveAsync(tx);
                                    OnItemMoved?.Invoke(dragged);
                                    OnRefreshRequested?.Invoke();
                                    return true;
                                }
                            }
                            else
                            {
                                var tr = ItemManipulator.TransferMax(dragged, existing, canAdd, invController, true);
                                if (tr.Succeeded)
                                {
                                    InRaidMagLoader.NotifyInventoryAction();
                                    var tx = invController.TryRunNetworkTransaction(tr, null);
                                    TrackPendingTransaction(tx);
                                    FlushBackendAfterMoveAsync(tx);
                                    anyMoved = true;
                                }
                            }
                        }
                        if (dragged.CurrentAddress == null || dragged.StackObjectsCount <= 0) break;
                    }
                    if (dragged.CurrentAddress != null && dragged.StackObjectsCount > 0)
                    {
                        foreach (var grid in container.Grids)
                        {
                            if (grid != null && grid.TryFindLocationForItem(dragged, out var freeAddr))
                            {
                                if (TryMove(invController, dragged, freeAddr)) return true;
                            }
                        }
                    }
                    if (anyMoved)
                    {
                        EndDrag();
                        OnItemMoved?.Invoke(dragged);
                        OnRefreshRequested?.Invoke();
                        return true;
                    }
                }

                foreach (var grid in container.Grids)
                {
                    if (grid != null && grid.TryFindLocationForItem(dragged, out var freeAddr))
                    {
                        if (TryMove(invController, dragged, freeAddr)) return true;
                    }
                }
            }

            // 5. Swap items in place (UI Fixes style) if enabled and no other drop action matched
            if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !IsSplitDrag && DraggedGroup.Count <= 1)
            {
                if (TrySwapItems(invController, dragged, targetItem))
                    return true;
            }

            return false;
        }

        private static bool TrySwapItems(InventoryController invController, Item dragged, Item targetItem)
        {
            if (invController == null || dragged == null || targetItem == null || dragged == targetItem) return false;
            if (IsRaidLoadingLocked) return false;
            if (IsActuallyInRaid && (InRaidInventoryHUD.IsKnownFloorVicinityItem(dragged) || InRaidInventoryHUD.IsKnownFloorVicinityItem(targetItem)))
                return false;
            if (dragged.PinLockState == EItemPinLockState.Locked || targetItem.PinLockState == EItemPinLockState.Locked) return false;
            if (IsLockedOwnDogtag(invController, dragged) || IsLockedOwnDogtag(invController, targetItem)) return false;

            var draggedAddr = dragged.CurrentAddress;
            var targetAddr = targetItem.CurrentAddress;
            if (draggedAddr == null || targetAddr == null) return false;
            if (dragged.IsChildOf(targetItem) || targetItem.IsChildOf(dragged)) return false;

            static IEnumerable<ItemAddress> CandidateAddresses(ItemAddress addr, ItemRotation? preferredRot = null)
            {
                if (addr is GridItemAddress gAddr)
                {
                    var seen = new HashSet<ItemRotation>();
                    if (preferredRot.HasValue && seen.Add(preferredRot.Value))
                        yield return gAddr.Grid.CreateItemAddress(new LocationInGrid(gAddr.LocationInGrid.x, gAddr.LocationInGrid.y, preferredRot.Value));
                    if (seen.Add(gAddr.LocationInGrid.r))
                        yield return addr;
                    var alt = gAddr.LocationInGrid.r == ItemRotation.Horizontal ? ItemRotation.Vertical : ItemRotation.Horizontal;
                    if (seen.Add(alt))
                        yield return gAddr.Grid.CreateItemAddress(new LocationInGrid(gAddr.LocationInGrid.x, gAddr.LocationInGrid.y, alt));
                }
                else
                {
                    yield return addr;
                }
            }

            foreach (var toTarget in CandidateAddresses(targetAddr, DragRotation))
            {
                foreach (var toDragged in CandidateAddresses(draggedAddr, null))
                {
                    var swapRes = ItemManipulator.Swap(dragged, toTarget, targetItem, toDragged, invController, true);
                    if (swapRes.Succeeded)
                    {
                        EndDrag();
                        InRaidMagLoader.NotifyInventoryAction();
                        var tx = invController.TryRunNetworkTransaction(swapRes, null);
                        TrackPendingTransaction(tx);
                        FlushBackendAfterMoveAsync(tx);
                        RefreshAfterFastAccessChange(invController);
                        OnItemMoved?.Invoke(dragged);
                        OnItemMoved?.Invoke(targetItem);
                        OnRefreshRequested?.Invoke();
                        return true;
                    }
                }
            }
            return false;
        }

        private static void RefreshAfterFastAccessChange(InventoryController invController)
        {
            var bound = invController?.Inventory?.FastAccess?.BoundItems;
            if (bound != null && invController != null)
            {
                foreach (var kv in bound.ToList())
                {
                    if (kv.Value != null && !invController.IsAtBindablePlace(kv.Value))
                    {
                        try { invController.UnbindItem(kv.Key, null); } catch { }
                        CustomQuickSlotsBar.ForgetBind(kv.Key);
                    }
                }
            }
            foreach (var bar in UnityEngine.Object.FindObjectsOfType<CustomQuickSlotsBar>(false))
                bar?.Refresh();
        }

        public static bool TryDropGroupOnContainer(InventoryController invController, List<Item> group, CompoundItem container)
        {
            if (invController == null || group == null || group.Count == 0 || container == null) return false;
            if (IsRaidLoadingLocked) return false;
            if (!CanAcceptGroupDrop(group, container)) return false;

            EndDrag();
            _ = TryDropGroupOnContainerAsync(invController, group, container);
            return true;
        }

        public static bool CanQuickOrGroupMoveItem(InventoryController? invController, Item? item)
        {
            if (invController?.Inventory == null || item == null || item.CurrentAddress == null) return false;
            if (IsLockedOwnDogtag(invController, item)) return false;
            if (IsRaidLoadingLocked && IsInEquipment(invController, item)) return false;
            if (IsActuallyInRaid)
            {
                if (InRaidInventoryHUD.IsItemUnknownInRaid(item)) return false;
                if (IsWeaponModItemBlockedToRemoveInRaid(invController, item)) return false;
                if (InRaidInventoryHUD.IsKnownFloorVicinityItem(item) && !InRaidInventoryHUD.IsReachableFloorVicinityItem(item)) return false;
            }
            return true;
        }

        private static void CollectUnlockedEmptySlotsRecursive(CompoundItem? root, List<Slot> result, int depth = 0)
        {
            if (root?.Slots == null || depth > 8) return;
            foreach (var s in root.Slots)
            {
                if (s == null || s.Locked) continue;
                if (s.ContainedItem == null)
                    result.Add(s);
                else if (s.ContainedItem is CompoundItem sub)
                    CollectUnlockedEmptySlotsRecursive(sub, result, depth + 1);
            }
        }

        private static HashSet<Item> CollectFloorRootsForGroup(IEnumerable<Item> items, Item? extraTarget = null)
        {
            var roots = new HashSet<Item>();
            if (!IsActuallyInRaid) return roots;
            foreach (var it in items)
            {
                var r = InRaidInventoryHUD.FindRootFloorItem(it);
                if (r is Weapon || r is Headwear) roots.Add(r);
            }
            if (extraTarget != null)
            {
                var r = InRaidInventoryHUD.FindRootFloorItem(extraTarget);
                if (r is Weapon || r is Headwear) roots.Add(r);
            }
            return roots;
        }

        private static async System.Threading.Tasks.Task TryDropGroupOnContainerAsync(InventoryController invController, List<Item> group, CompoundItem container)
        {
            var floorRoots = CollectFloorRootsForGroup(group, container);
            SuppressCharRefresh = true;
            try
            {
                await WaitPendingTransactionsAsync();
                var ordered = group
                    .Where(it => CanQuickOrGroupMoveItem(invController, it) && it != container && !container.IsChildOf(it))
                    .OrderByDescending(it => { var sz = it.CalculateCellSize(); return sz.X * sz.Y; })
                    .ToList();

                var movedParents = new HashSet<Item>();
                foreach (var it in ordered)
                {
                    if (!CanQuickOrGroupMoveItem(invController, it)) continue;
                    if (movedParents.Any(p => it.IsChildOf(p))) continue;

                    // First try topping up existing partial stacks if stackable
                    bool placed = false;
                    if (it.StackMaxSize > 1 && it.StackObjectsCount > 0 && container.Grids != null)
                    {
                        foreach (var grid in container.Grids)
                        {
                            if (grid == null) continue;
                            foreach (var existing in grid.Items.ToList())
                            {
                                if (existing == null || existing == it || existing.TemplateId != it.TemplateId) continue;
                                if (existing.StackObjectsCount >= existing.StackMaxSize) continue;
                                if (it.CurrentAddress == null || it.StackObjectsCount <= 0) break;

                                int canAdd = existing.StackMaxSize - existing.StackObjectsCount;
                                if (it.StackObjectsCount <= canAdd)
                                {
                                    var mr = ItemManipulator.Merge(it, existing, invController, true);
                                    if (mr.Succeeded)
                                    {
                                        InRaidMagLoader.NotifyInventoryAction();
                                        await AwaitTxWithTimeoutAsync(invController.TryRunNetworkTransaction(mr, null), it);
                                        OnItemMoved?.Invoke(it);
                                        placed = true;
                                        break;
                                    }
                                }
                                else
                                {
                                    var tr = ItemManipulator.TransferMax(it, existing, canAdd, invController, true);
                                    if (tr.Succeeded)
                                    {
                                        InRaidMagLoader.NotifyInventoryAction();
                                        await AwaitTxWithTimeoutAsync(invController.TryRunNetworkTransaction(tr, null), it);
                                        OnItemMoved?.Invoke(it);
                                    }
                                }
                            }
                            if (placed || it.CurrentAddress == null || it.StackObjectsCount <= 0) break;
                        }
                    }

                    if (!placed && it.CurrentAddress != null && it.StackObjectsCount > 0 &&
                        container.Grids != null && container.Grids.Length > 0)
                    {
                        var qRes = ItemManipulator.QuickFindAppropriatePlace(it, invController, new[] { container }, ItemManipulator.EMoveItemOrder.PickUp, true);
                        if (qRes.Succeeded)
                        {
                            InRaidMagLoader.NotifyInventoryAction();
                            await AwaitTxWithTimeoutAsync(invController.TryRunNetworkTransaction(qRes, null), it);
                            OnItemMoved?.Invoke(it);
                            movedParents.Add(it);
                            placed = true;
                        }
                        else
                        {
                            foreach (var g in container.Grids)
                            {
                                if (g != null && g.TryFindLocationForItem(it, out var gAddr) &&
                                    await TryMoveItemAwaitedAsync(invController, it, gAddr))
                                {
                                    movedParents.Add(it);
                                    placed = true;
                                    break;
                                }
                            }
                        }
                    }

                    // Also try compatible unlocked Slots on weapons/helmets/rigs (recursively)
                    if (!placed && it.CurrentAddress != null && it.StackObjectsCount > 0 &&
                        container.Slots != null && container.Slots.Length > 0)
                    {
                        var slots = new List<Slot>();
                        CollectUnlockedEmptySlotsRecursive(container, slots);
                        foreach (var slot in slots)
                        {
                            if (IsWeaponModBlockedInRaid(invController, slot, it)) continue;
                            if (!slot.CanAccept(it)) continue;
                            if (await TryMoveItemAwaitedAsync(invController, it, slot.CreateItemAddress()))
                            {
                                movedParents.Add(it);
                                placed = true;
                                break;
                            }
                        }
                    }
                    else if (placed)
                    {
                        movedParents.Add(it);
                    }
                }
            }
            finally
            {
                SuppressCharRefresh = false;
                foreach (var fr in floorRoots)
                    InRaidInventoryHUD.RefreshFloorItemVisuals(fr);
                if (container != null && !(container is Backpack)) InvalidateItemIcon(container);
                ClearSelection();
                OnRefreshRequested?.Invoke();
                CustomInspectWindow.RefreshAllOpen();
            }
        }

        public static bool TryDropGroupOnGrid(InventoryController invController, List<Item> group, EFT.InventoryLogic.Grid grid, int targetX, int targetY, ItemRotation rot)
        {
            if (invController == null || group == null || group.Count == 0 || grid == null) return false;
            if (IsRaidLoadingLocked) return false;

            var offsetsSnapshot = new Dictionary<string, (int dx, int dy, ItemRotation rot)>(DraggedGroupOffsets);
            EndDrag();
            _ = TryDropGroupOnGridAsync(invController, group, grid, targetX, targetY, rot, offsetsSnapshot);
            return true;
        }

        private static async System.Threading.Tasks.Task AwaitTxWithTimeoutAsync(System.Threading.Tasks.Task? tx, Item? item = null)
        {
            if (item != null && IsActuallyInRaid && InRaidInventoryHUD.IsKnownFloorVicinityItem(item))
                InRaidInventoryHUD.NotifyFloorItemPickedUp(item);
            if (tx == null) return;
            try { await System.Threading.Tasks.Task.WhenAny(tx, System.Threading.Tasks.Task.Delay(1500)); } catch { }
        }

        private static async System.Threading.Tasks.Task<bool> TryMoveItemAwaitedAsync(InventoryController invController, Item item, ItemAddress addr)
        {
            var res = ItemManipulator.Move(item, addr, invController, true);
            if (!res.Succeeded) return false;
            InRaidMagLoader.NotifyInventoryAction();
            await AwaitTxWithTimeoutAsync(invController.TryRunNetworkTransaction(res, null), item);
            await System.Threading.Tasks.Task.Yield();
            OnItemMoved?.Invoke(item);
            return true;
        }

        private static async System.Threading.Tasks.Task TryDropGroupOnGridAsync(
            InventoryController invController,
            List<Item> group,
            EFT.InventoryLogic.Grid grid,
            int targetX,
            int targetY,
            ItemRotation rot,
            Dictionary<string, (int dx, int dy, ItemRotation rot)> offsetsSnapshot)
        {
            var floorRoots = CollectFloorRootsForGroup(group, grid.ParentItem);
            var targetContainer = grid.ParentItem as CompoundItem;
            var mainOldAddr = group[0]?.CurrentAddress as GridItemAddress;
            int shiftSignX = mainOldAddr != null && mainOldAddr.Grid == grid ? Math.Sign(targetX - mainOldAddr.LocationInGrid.x) : 0;
            int shiftSignY = mainOldAddr != null && mainOldAddr.Grid == grid ? Math.Sign(targetY - mainOldAddr.LocationInGrid.y) : 0;

            var entries = new List<(Item Item, int PrefX, int PrefY, ItemRotation PrefRot, bool IsPrimary)>();
            for (int i = 0; i < group.Count; i++)
            {
                var it = group[i];
                if (!CanQuickOrGroupMoveItem(invController, it)) continue;
                if (targetContainer != null && (it == targetContainer || targetContainer.IsChildOf(it))) continue;

                if (i == 0)
                {
                    entries.Add((it, targetX, targetY, rot, true));
                }
                else if (offsetsSnapshot.TryGetValue(it.Id, out var off))
                {
                    entries.Add((it, targetX + off.dx, targetY + off.dy, off.rot, false));
                }
                else
                {
                    var curRot = (it.CurrentAddress as GridItemAddress)?.LocationInGrid.r ?? ItemRotation.Horizontal;
                    entries.Add((it, targetX, targetY, curRot, false));
                }
            }

            if (shiftSignX != 0 || shiftSignY != 0)
            {
                entries = entries
                    .OrderByDescending(e => e.PrefX * shiftSignX + e.PrefY * shiftSignY)
                    .ToList();
            }

            var movedItems = new HashSet<Item>();
            SuppressCharRefresh = true;
            try
            {
                await WaitPendingTransactionsAsync();

                // Pass 1: try placing each item at its exact relative target cell
                foreach (var e in entries)
                {
                    if (!CanQuickOrGroupMoveItem(invController, e.Item)) continue;
                    if (movedItems.Any(p => e.Item.IsChildOf(p))) continue;
                    if (e.PrefX < 0 || e.PrefY < 0 || e.PrefX >= grid.GridWidth || e.PrefY >= grid.GridHeight) continue;
                    var exactAddr = grid.CreateItemAddress(new LocationInGrid(e.PrefX, e.PrefY, e.PrefRot));
                    if (await TryMoveItemAwaitedAsync(invController, e.Item, exactAddr))
                    {
                        movedItems.Add(e.Item);
                    }
                }

                // Pass 2: retry unmoved items at exact cell (if freed by Pass 1) or nearest free cell around (PrefX, PrefY)
                foreach (var e in entries)
                {
                    if (!CanQuickOrGroupMoveItem(invController, e.Item)) continue;
                    if (movedItems.Contains(e.Item)) continue;
                    if (movedItems.Any(p => e.Item.IsChildOf(p))) continue;

                    bool movedThis = false;
                    if (e.PrefX >= 0 && e.PrefY >= 0 && e.PrefX < grid.GridWidth && e.PrefY < grid.GridHeight)
                    {
                        var exactAddr = grid.CreateItemAddress(new LocationInGrid(e.PrefX, e.PrefY, e.PrefRot));
                        if (await TryMoveItemAwaitedAsync(invController, e.Item, exactAddr))
                            movedThis = true;
                    }

                    if (!movedThis && TryFindNearestFreeLocation(grid, e.Item, e.PrefX, e.PrefY, e.PrefRot, invController, out var nearAddr))
                    {
                        if (await TryMoveItemAwaitedAsync(invController, e.Item, nearAddr))
                            movedThis = true;
                    }

                    if (!movedThis && targetContainer != null && targetContainer.Grids != null && targetContainer.Grids.Length > 1)
                    {
                        var qRes = ItemManipulator.QuickFindAppropriatePlace(e.Item, invController, new[] { targetContainer }, ItemManipulator.EMoveItemOrder.PickUp, true);
                        if (qRes.Succeeded)
                        {
                            InRaidMagLoader.NotifyInventoryAction();
                            await AwaitTxWithTimeoutAsync(invController.TryRunNetworkTransaction(qRes, null), e.Item);
                            OnItemMoved?.Invoke(e.Item);
                            movedThis = true;
                        }
                    }

                    if (movedThis)
                    {
                        movedItems.Add(e.Item);
                    }
                }
            }
            finally
            {
                SuppressCharRefresh = false;
                foreach (var fr in floorRoots)
                    InRaidInventoryHUD.RefreshFloorItemVisuals(fr);
                if (grid?.ParentItem != null && !(grid.ParentItem is Backpack)) InvalidateItemIcon(grid.ParentItem);
                ClearSelection();
                OnRefreshRequested?.Invoke();
                CustomInspectWindow.RefreshAllOpen();
            }
        }

        public static bool CanPlaceGroupMemberPreview(EFT.InventoryLogic.Grid grid, Item item, int px, int py, ItemRotation rot, InventoryController? invController, HashSet<Item> groupSet)
        {
            if (grid == null || item == null) return false;
            var sz = item.CalculateCellSize();
            int pw = rot == ItemRotation.Horizontal ? sz.X : sz.Y;
            int ph = rot == ItemRotation.Horizontal ? sz.Y : sz.X;
            if (px < 0 || py < 0 || px + pw > grid.GridWidth || py + ph > grid.GridHeight) return false;

            if (invController != null)
            {
                var addr = grid.CreateItemAddress(new LocationInGrid(px, py, rot));
                if (ItemManipulator.Move(item, addr, invController, true).Succeeded)
                    return true;
            }

            if (!grid.CanAccept(item)) return false;

            foreach (var kv in grid.ItemCollection)
            {
                var other = kv.Key;
                var loc = kv.Value;
                if (other == null || other == item || groupSet.Contains(other)) continue;
                var osz = other.CalculateCellSize();
                int ow = loc.r == ItemRotation.Horizontal ? osz.X : osz.Y;
                int oh = loc.r == ItemRotation.Horizontal ? osz.Y : osz.X;
                bool overlaps = px < loc.x + ow && px + pw > loc.x && py < loc.y + oh && py + ph > loc.y;
                if (overlaps) return false;
            }
            return true;
        }

        public static bool TryFindNearestFreeLocation(EFT.InventoryLogic.Grid grid, Item item, int prefX, int prefY, ItemRotation prefRot, InventoryController invController, out ItemAddress resultAddr)
        {
            resultAddr = null!;
            int gw = grid.GridWidth;
            int gh = grid.GridHeight;
            if (gw <= 0 || gh <= 0) return false;

            int cx = Mathf.Clamp(prefX, 0, gw - 1);
            int cy = Mathf.Clamp(prefY, 0, gh - 1);
            var altRot = prefRot == ItemRotation.Horizontal ? ItemRotation.Vertical : ItemRotation.Horizontal;

            var szPref = item.CalculateCellSize();
            int wPref = prefRot == ItemRotation.Horizontal ? szPref.X : szPref.Y;
            int hPref = prefRot == ItemRotation.Horizontal ? szPref.Y : szPref.X;
            int wAlt = altRot == ItemRotation.Horizontal ? szPref.X : szPref.Y;
            int hAlt = altRot == ItemRotation.Horizontal ? szPref.Y : szPref.X;

            int maxDist = Math.Max(cx, gw - 1 - cx) + Math.Max(cy, gh - 1 - cy);
            for (int dist = 0; dist <= maxDist; dist++)
            {
                for (int dx = -dist; dx <= dist; dx++)
                {
                    int x = cx + dx;
                    if (x < 0 || x >= gw) continue;
                    int rem = dist - Math.Abs(dx);
                    int y1 = cy - rem;
                    int y2 = cy + rem;

                    for (int pass = 0; pass < (rem == 0 ? 1 : 2); pass++)
                    {
                        int y = pass == 0 ? y1 : y2;
                        if (y < 0 || y >= gh) continue;

                        if (x + wPref <= gw && y + hPref <= gh)
                        {
                            var addr1 = grid.CreateItemAddress(new LocationInGrid(x, y, prefRot));
                            if (ItemManipulator.Move(item, addr1, invController, true).Succeeded)
                            {
                                resultAddr = addr1;
                                return true;
                            }
                        }
                        if ((wAlt != wPref || hAlt != hPref) && x + wAlt <= gw && y + hAlt <= gh)
                        {
                            var addr2 = grid.CreateItemAddress(new LocationInGrid(x, y, altRot));
                            if (ItemManipulator.Move(item, addr2, invController, true).Succeeded)
                            {
                                resultAddr = addr2;
                                return true;
                            }
                        }
                    }
                }
            }
            return false;
        }

        private static bool TryInstallIntoSlotsRecursive(CompoundItem host, Item dragged, InventoryController invController)
        {
            if (host.Slots == null) return false;
            foreach (var slot in host.Slots)
            {
                if (slot == null) continue;
                if (!slot.Locked && slot.ContainedItem == null && slot.CanAccept(dragged))
                {
                    var addr = slot.CreateItemAddress();
                    if (ItemManipulator.Move(dragged, addr, invController, true).Succeeded &&
                        TryMove(invController, dragged, addr))
                        return true;
                }
                if (slot.ContainedItem is CompoundItem sub && TryInstallIntoSlotsRecursive(sub, dragged, invController))
                    return true;
            }
            return false;
        }

        public static bool CanAcceptGroupDrop(List<Item> group, Item? target)
        {
            if (group == null || group.Count == 0 || target == null) return false;
            if (target is CompoundItem ci)
            {
                if (ci.Grids != null && ci.Grids.Length > 0)
                {
                    foreach (var it in group)
                    {
                        if (it == null || it == ci || ci.IsChildOf(it)) continue;
                        if (InvController != null)
                        {
                            if (ItemManipulator.QuickFindAppropriatePlace(it, InvController, new[] { ci }, ItemManipulator.EMoveItemOrder.PickUp, true).Succeeded)
                                return true;
                        }
                        else if (ci.Grids.Any(g => g != null && g.CanAccept(it)))
                        {
                            return true;
                        }
                        if (!IsSplitDrag && it.StackMaxSize > 1 && it.StackObjectsCount > 0)
                        {
                            if (ci.Grids.Any(g => g != null && g.Items.Any(ex => ex != null && ex.TemplateId == it.TemplateId && ex.StackObjectsCount < ex.StackMaxSize)))
                                return true;
                        }
                    }
                }
                if (ci.Slots != null && ci.Slots.Length > 0)
                {
                    var slots = new List<Slot>();
                    CollectUnlockedEmptySlotsRecursive(ci, slots);
                    foreach (var it in group)
                    {
                        if (it == null || it == ci || ci.IsChildOf(it)) continue;
                        foreach (var s in slots)
                        {
                            if (!IsWeaponModBlockedInRaid(InvController, s, it) && s.CanAccept(it))
                                return true;
                        }
                    }
                }
            }
            return false;
        }

        public static void ApplySelectionVisual(Transform host, bool selected)
        {
            if (host == null) return;
            var ov = host.Find("MultiSelectOverlay")?.gameObject;
            if (selected)
            {
                if (ov == null)
                {
                    ov = new GameObject("MultiSelectOverlay", typeof(RectTransform), typeof(Image), typeof(Outline));
                    ov.transform.SetParent(host, false);
                    var srt = ov.GetComponent<RectTransform>();
                    srt.anchorMin = Vector2.zero;
                    srt.anchorMax = Vector2.one;
                    srt.offsetMin = Vector2.zero;
                    srt.offsetMax = Vector2.zero;
                    var img = ov.GetComponent<Image>();
                    img.color = new Color(0.18f, 0.65f, 0.92f, 0.11f);
                    img.raycastTarget = false;
                    var outl = ov.GetComponent<Outline>();
                    outl.effectColor = new Color(0.28f, 0.85f, 1f, 0.65f);
                    outl.effectDistance = new Vector2(1.5f, -1.5f);
                }
                ov.SetActive(true);
                ov.transform.SetAsLastSibling();
            }
            else if (ov != null)
            {
                ov.SetActive(false);
            }
        }

        public static bool CanAcceptDrop(Item? dragged, Item? target)
        {
            if (dragged == null || target == null || dragged == target) return false;
            if (dragged is Ammo ammo && target is Magazine mag)
                return FastMenuWidgets.CanLoadAmmoIntoMag(mag, ammo);
            if (dragged is Ammo wepAmmo && target is Weapon targetWep)
            {
                if (targetWep.Chambers != null && targetWep.Chambers.Any(c => c != null && c.ContainedItem == null && c.CanAccept(wepAmmo)))
                    return true;
                if (FastMenuWidgets.HasNonExtractableMagazine(targetWep))
                {
                    var wm = targetWep.GetCurrentMagazine();
                    if (wm != null && FastMenuWidgets.CanLoadAmmoIntoMag(wm, wepAmmo))
                        return true;
                }
            }
            if (dragged.StringTemplateId == target.StringTemplateId && target.StackMaxSize > 1 && target.StackObjectsCount < target.StackMaxSize)
                return true;
            if (ConsumableMergeSupport.CanMerge(dragged, target))
                return true;
            if (target is CompoundItem ci)
            {
                if (FoldableContainersSupport.IsFolded(ci))
                    return false;
                if (ci.Slots != null)
                {
                    foreach (var s in ci.Slots)
                    {
                        if (s != null && !s.Locked && s.ContainedItem == null && s.CanAccept(dragged))
                        {
                            if (InvController == null || ItemManipulator.Move(dragged, s.CreateItemAddress(), InvController, true).Succeeded)
                                return true;
                        }
                        if (s?.ContainedItem is CompoundItem sub && CanAcceptDrop(dragged, sub))
                            return true;
                    }
                }
            }
            return false;
        }

        public static bool CanAcceptIntoContainerGrid(Item? dragged, Item? target)
        {
            if (dragged == null || target is not CompoundItem ci || ci.Grids == null || ci.Grids.Length == 0)
                return false;
            if (FoldableContainersSupport.IsFolded(ci))
                return false;
            if (dragged == ci || ci.IsChildOf(dragged) || dragged.IsChildOf(ci))
                return false;

            if (dragged.StackMaxSize > 1 && dragged.StackObjectsCount > 0)
            {
                foreach (var g in ci.Grids)
                {
                    if (g == null) continue;
                    foreach (var it in g.Items)
                    {
                        if (it != null && it != dragged && it.StringTemplateId == dragged.StringTemplateId &&
                            it.StackObjectsCount < it.StackMaxSize)
                            return true;
                    }
                }
            }

            foreach (var g in ci.Grids)
            {
                if (g != null && g.TryFindLocationForItem(dragged, out _))
                    return true;
            }
            return false;
        }

        public static bool HasNestedItems(Item? item)
        {
            if (item == null) return false;
            if (item is Magazine mag && mag.Count > 0) return true;
            if (item is CompoundItem ci)
            {
                if (ci.Grids != null && ci.Grids.Any(g => g != null && g.Items.Any()))
                    return true;
                if (ci.Slots != null)
                {
                    foreach (var s in ci.Slots)
                    {
                        if (s?.ContainedItem != null && !s.Required)
                            return true;
                        if (s?.ContainedItem != null && HasNestedItems(s.ContainedItem))
                            return true;
                    }
                }
            }
            return false;
        }

        public static List<Item> ExpandNestedItemsBottomUp(IEnumerable<Item> roots)
        {
            var result = new List<Item>();
            var visited = new HashSet<string>();
            if (roots == null) return result;

            void Walk(Item? item, bool isRoot)
            {
                if (item == null || string.IsNullOrEmpty(item.Id)) return;
                if (!visited.Add(item.Id)) return;

                if (item is Magazine mag && mag.Cartridges?.Items != null)
                {
                    foreach (var cart in mag.Cartridges.Items.ToList())
                        Walk(cart, isRoot: false);
                }
                if (item is CompoundItem ci)
                {
                    if (ci.Grids != null)
                    {
                        foreach (var g in ci.Grids)
                        {
                            if (g == null) continue;
                            foreach (var child in g.Items.ToList())
                                Walk(child, isRoot: false);
                        }
                    }
                    if (ci.Slots != null)
                    {
                        foreach (var s in ci.Slots)
                        {
                            if (s?.ContainedItem == null) continue;
                            // Skip vital/required structural parts (e.g. receiver/core), still walk inside them for non-vital attachments
                            Walk(s.ContainedItem, isRoot: false);
                        }
                    }
                }

                // Add leaf/detachable item, or the root itself at the end
                if (isRoot || !(item.Parent?.Container is EFT.InventoryLogic.Slot sl && sl.Required))
                    result.Add(item);
            }

            foreach (var r in roots)
                Walk(r, isRoot: true);

            return result;
        }

        public static List<Item> ExpandItemsForSale(IEnumerable<Item> roots)
        {
            if (roots == null) return new List<Item>();
            if (FastMenuUI.SellJunkWeaponParts)
                return ExpandNestedItemsBottomUp(roots);

            var result = new List<Item>();
            var seen = new HashSet<string>();
            foreach (var r in roots)
            {
                if (r == null || string.IsNullOrEmpty(r.Id)) continue;
                if (r is EFT.InventoryLogic.Weapon)
                {
                    if (seen.Add(r.Id)) result.Add(r);
                }
                else
                {
                    foreach (var ch in ExpandNestedItemsBottomUp(new[] { r }))
                        if (ch != null && !string.IsNullOrEmpty(ch.Id) && seen.Add(ch.Id))
                            result.Add(ch);
                }
            }
            return result;
        }

        private static readonly Dictionary<string, float> _lastQuickMoveTime = new();

        public static bool IsCorpseUnlootableItem(InventoryController? invCtrl, Item? item)
        {
            if (item == null) return false;
            if (IsLockedOwnDogtag(invCtrl, item)) return true;
            if (!IsActuallyInRaid || invCtrl == null || item.Owner == invCtrl) return false;
            if (item.GetItemComponent<UnlootableComponent>() != null) return true;
            if (item.Parent?.Container is Slot pSlot)
            {
                if (pSlot.Locked) return true;
                if (pSlot.ID == EquipmentSlot.ArmBand.ToString() ||
                    pSlot.ID == EquipmentSlot.SecuredContainer.ToString())
                    return true;
            }
            return false;
        }

        public static bool IsLockedOwnDogtag(InventoryController? invController, Item? item)
        {
            if (item == null || invController?.Inventory?.Equipment == null) return false;
            var dogtagSlot = invController.Inventory.Equipment.GetSlot(EquipmentSlot.Dogtag);
            return dogtagSlot != null && ReferenceEquals(dogtagSlot.ContainedItem, item);
        }

        private static CompoundItem[] GetVanillaLootContainersPriority(InventoryEquipment equip, Item item)
        {
            var rig = equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem;
            var pockets = equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem;
            var bp = equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem;
            var sec = equip.GetSlot(EquipmentSlot.SecuredContainer)?.ContainedItem as CompoundItem;

            CompoundItem?[] ordered;
            if (item is Ammo || item is Magazine)
                ordered = new[] { rig, pockets, bp, sec };
            else if (item is Money ||
                     item.StringTemplateId == "5449016a4bdc2d6f028b456f" ||
                     item.StringTemplateId == "5696686a4bdc2da3298b456a" ||
                     item.StringTemplateId == "569668774bdc2da2298b4568")
                ordered = new[] { sec, bp, rig, pockets };
            else if (item is ThrowWeap)
                ordered = new[] { pockets, rig, bp, sec };
            else
                ordered = new[] { bp, rig, pockets, sec };

            return ordered.Where(c => c != null).Cast<CompoundItem>().ToArray();
        }

        public static bool TryMoveIntoContainerDirect(InventoryController invController, Item item, CompoundItem container, bool skipRefresh = false)
        {
            if (invController == null || item == null || container?.Grids == null) return false;
            if (item == container || container.IsChildOf(item) || item.IsChildOf(container)) return false;

            if (item.StackMaxSize > 1 && item.StackObjectsCount > 0)
            {
                bool anyMerged = false;
                foreach (var g in container.Grids)
                {
                    if (g == null) continue;
                    foreach (var existing in g.Items.ToList())
                    {
                        if (existing == null || existing == item || existing.TemplateId != item.TemplateId) continue;
                        if (existing.StackObjectsCount >= existing.StackMaxSize) continue;
                        if (item.CurrentAddress == null || item.StackObjectsCount <= 0) break;

                        int space = existing.StackMaxSize - existing.StackObjectsCount;
                        if (item.StackObjectsCount <= space)
                        {
                            var mr = ItemManipulator.Merge(item, existing, invController, true);
                            if (mr.Succeeded)
                            {
                                InRaidMagLoader.NotifyInventoryAction();
                                var tx = invController.TryRunNetworkTransaction(mr, null);
                                TrackPendingTransaction(tx);
                                FlushBackendAfterMoveAsync(tx);
                                OnItemMoved?.Invoke(item);
                                if (!skipRefresh) OnRefreshRequested?.Invoke();
                                return true;
                            }
                        }
                        else
                        {
                            var tr = ItemManipulator.TransferMax(item, existing, space, invController, true);
                            if (tr.Succeeded)
                            {
                                InRaidMagLoader.NotifyInventoryAction();
                                var tx = invController.TryRunNetworkTransaction(tr, null);
                                TrackPendingTransaction(tx);
                                FlushBackendAfterMoveAsync(tx);
                                anyMerged = true;
                            }
                        }
                    }
                    if (item.CurrentAddress == null || item.StackObjectsCount <= 0) break;
                }
                if (anyMerged && item.CurrentAddress != null && item.StackObjectsCount > 0)
                {
                    foreach (var g in container.Grids)
                    {
                        if (g != null && g.TryFindLocationForItem(item, out var remAddr) && TryMove(invController, item, remAddr, skipRefresh: skipRefresh))
                            return true;
                    }
                    OnItemMoved?.Invoke(item);
                    if (!skipRefresh) OnRefreshRequested?.Invoke();
                    return true;
                }
                if (anyMerged)
                {
                    OnItemMoved?.Invoke(item);
                    if (!skipRefresh) OnRefreshRequested?.Invoke();
                    return true;
                }
            }

            foreach (var g in container.Grids)
            {
                if (g != null && g.TryFindLocationForItem(item, out var addr) && TryMove(invController, item, addr, skipRefresh: skipRefresh))
                    return true;
            }
            return false;
        }

        public static void QuickMove(InventoryController invController, Item item, bool allowGroup = true)
        {
            if (!CanQuickOrGroupMoveItem(invController, item))
            {
                DevMenuAutotest.LogLiveEvent($"QuickMove blocked by CanQuickOrGroupMoveItem: {item?.LocalizedShortName()}, addr={item?.CurrentAddress != null}, IsRaidLock={IsRaidLoadingLocked}, InRaid={IsActuallyInRaid}");
                return;
            }
            EndDrag();
            IsSplitDrag = false;

            if (allowGroup && FastMenuPlugin.EnableMultiSelectAndSwap.Value && IsSelected(item))
            {
                var valid = GetValidSelectedItems(invController);
                if (valid.Count > 1)
                {
                    var ordered = new List<Item> { item };
                    foreach (var sel in valid)
                    {
                        if (sel != item && CanQuickOrGroupMoveItem(invController, sel))
                            ordered.Add(sel);
                    }
                    if (ordered.Count > 1)
                    {
                        _ = QuickMoveGroupAsync(invController, ordered);
                        return;
                    }
                }
            }

            if (!IsActuallyInRaid && item.QuestItem)
            {
                var qRaid = invController.Inventory.QuestRaidItems;
                var qStash = invController.Inventory.QuestStashItems;
                if (qRaid != null && qStash != null)
                {
                    var dest = item.IsChildOf(qRaid) ? qStash : qRaid;
                    if (TryMoveIntoContainerDirect(invController, item, dest, skipRefresh: false))
                        return;
                    EFT.Communications.NotificationManager.DisplayWarningNotification(Loc.T("Нет свободного места", "No free space"));
                }
                return;
            }
            if (_lastQuickMoveTime.TryGetValue(item.Id, out float lastT) && Time.unscaledTime - lastT < 0.40f)
                return;
            _lastQuickMoveTime[item.Id] = Time.unscaledTime;
            var equip = invController.Inventory.Equipment;
            if (equip == null) return;

            // In raid: vanilla-style priority quick move (top open container -> quest/loot <-> player containers)
            if (IsActuallyInRaid)
            {
                if (InRaidInventoryHUD.IsItemUnknownInRaid(item))
                    return;

                FastMenuWidgets.HideTooltip();
                if (item.QuestItem)
                {
                    var qAddr = invController.FindQuestGridToPickUp(item);
                    if (qAddr != null && TryMove(invController, item, qAddr, skipRefresh: false))
                        return;
                }

                bool isLootItem = item.Owner != invController ||
                    (InRaidInventoryHUD.ActiveLootContainer != null && item.IsChildOf(InRaidInventoryHUD.ActiveLootContainer));
                var raidTopOpen = CustomInspectWindow.GetTopOpenContainer();
                if (raidTopOpen != null && item != raidTopOpen && !raidTopOpen.IsChildOf(item) && !item.IsChildOf(raidTopOpen) &&
                    (!isLootItem || raidTopOpen.IsChildOf(equip)))
                {
                    if (TryMoveIntoContainerDirect(invController, item, raidTopOpen, skipRefresh: false))
                        return;
                    if (!isLootItem)
                    {
                        EFT.Communications.NotificationManager.DisplayWarningNotification(Loc.T("Нет свободного места в контейнере", "No free space in container"));
                        return;
                    }
                }

                bool TryMoveToTargets(CompoundItem[] targets)
                {
                    foreach (var comp in targets)
                    {
                        if (comp != null && TryMoveIntoContainerDirect(invController, item, comp, skipRefresh: true))
                            return true;
                    }
                    return false;
                }

                var vanillaPrio = GetVanillaLootContainersPriority(equip, item);

                bool moved = false;
                if (item.Owner != invController)
                {
                    moved = TryMoveToTargets(vanillaPrio.Where(c => item.Parent?.Container?.ParentItem != c).ToArray());
                    if (!moved && InRaidInventoryHUD.IsReachableFloorVicinityItem(item))
                        moved = TryQuickEquip(invController, item);
                }
                else
                {
                    var activeLoot = InRaidInventoryHUD.ActiveLootContainer;
                    if (activeLoot != null && activeLoot.Grids != null && activeLoot.Grids.Length > 0 &&
                        !(activeLoot is InventoryEquipment))
                    {
                        moved = TryMoveToTargets(new[] { activeLoot });
                    }
                    if (!moved)
                    {
                        var curRoot = vanillaPrio.FirstOrDefault(c => item.IsChildOf(c));
                        var targets = curRoot != null
                            ? vanillaPrio.Where(c => c != curRoot).ToArray()
                            : vanillaPrio;
                        moved = TryMoveToTargets(targets);
                    }
                }

                if (moved)
                    OnRefreshRequested?.Invoke();
                else
                {
                    EFT.Communications.NotificationManager.DisplayWarningNotification(Loc.T("Нет свободного места в инвентаре", "No free space in inventory"));
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] QuickMove: no valid place for {item.LocalizedShortName()}");
                }
                return;
            }

            var stash = invController.Inventory.Stash;
            if (stash?.Grid == null) return;

            if (CustomHideoutView.ActiveInstance != null &&
                CustomHideoutView.ActiveInstance.IsHideoutTabActive &&
                CustomHideoutView.ActiveInstance.TryQuickTransferWithActiveHideoutZone(invController, item))
            {
                return;
            }

            bool inStash = item.IsChildOf(stash);
            var topOpenContainer = CustomInspectWindow.GetTopOpenContainer();
            if (topOpenContainer != null && item != topOpenContainer && !topOpenContainer.IsChildOf(item) && !item.IsChildOf(topOpenContainer))
            {
                TryMoveIntoContainerDirect(invController, item, topOpenContainer, skipRefresh: false);
                return;
            }

            if (inStash)
            {
                if (!IsRaidLoadingLocked && ActiveSortingTable != null && ActiveSortingTable.gameObject.activeInHierarchy)
                {
                    var sortGrid = invController.Inventory?.SortingTable?.Grid;
                    if (sortGrid != null && sortGrid.TryFindLocationForItem(item, out var sortAddr) && TryMove(invController, item, sortAddr))
                        return;
                }
                // Vanilla EFT priority by item type: Ammo/Mag -> Vest/Pockets/BP/Sec; Money -> Sec/BP/Vest/Pockets; Grenades -> Pockets/Vest/BP/Sec; Else -> BP/Vest/Pockets/Sec
                foreach (var container in GetVanillaLootContainersPriority(equip, item))
                {
                    if (TryMoveIntoContainerDirect(invController, item, container, skipRefresh: false))
                        return;
                }
            }
            else
            {
                // Move from Character -> Stash
                if (stash.Grid.TryFindLocationForItem(item, out var stashAddr))
                {
                    bool ok = TryMove(invController, item, stashAddr);
                    DevMenuAutotest.LogLiveEvent($"QuickMove Char->Stash {item.LocalizedShortName()}: ok={ok}");
                }
                else
                {
                    DevMenuAutotest.LogLiveEvent($"QuickMove Char->Stash {item.LocalizedShortName()}: NO SPACE in stash!");
                }
            }
        }

        internal static async System.Threading.Tasks.Task QuickMoveGroupAsync(InventoryController invController, List<Item> group)
        {
            var movedParents = new HashSet<Item>();
            SuppressCharRefresh = true;
            try
            {
                await WaitPendingTransactionsAsync();
                foreach (var it in group)
                {
                    if (!CanQuickOrGroupMoveItem(invController, it)) continue;
                    if (movedParents.Any(p => it.IsChildOf(p))) continue;

                    var equip = invController.Inventory?.Equipment;
                    if (equip == null) break;

                    bool moved = false;
                    if (!IsActuallyInRaid && it.QuestItem)
                    {
                        var qRaid = invController.Inventory?.QuestRaidItems;
                        var qStash = invController.Inventory?.QuestStashItems;
                        if (qRaid != null && qStash != null)
                        {
                            var dest = it.IsChildOf(qRaid) ? qStash : qRaid;
                            var qRes = ItemManipulator.QuickFindAppropriatePlace(it, invController, new[] { dest }, ItemManipulator.EMoveItemOrder.PickUp, true);
                            if (qRes.Succeeded)
                            {
                                await invController.TryRunNetworkTransaction(qRes, null);
                                await System.Threading.Tasks.Task.Yield();
                                OnItemMoved?.Invoke(it);
                                moved = true;
                            }
                        }
                    }
                    else if (IsActuallyInRaid)
                    {
                        if (it.QuestItem)
                        {
                            var qAddr = invController.FindQuestGridToPickUp(it);
                            if (qAddr != null)
                                moved = await TryMoveItemAwaitedAsync(invController, it, qAddr);
                        }

                        if (!moved)
                        {
                            bool isLootItem = it.Owner != invController ||
                                (InRaidInventoryHUD.ActiveLootContainer != null && it.IsChildOf(InRaidInventoryHUD.ActiveLootContainer));
                            var raidTopOpen = CustomInspectWindow.GetTopOpenContainer();
                            if (raidTopOpen != null && it != raidTopOpen && !raidTopOpen.IsChildOf(it) && !it.IsChildOf(raidTopOpen) &&
                                (!isLootItem || raidTopOpen.IsChildOf(equip)))
                            {
                                var topRes = ItemManipulator.QuickFindAppropriatePlace(it, invController, new[] { raidTopOpen }, ItemManipulator.EMoveItemOrder.PickUp, true);
                                if (topRes.Succeeded)
                                {
                                    InRaidMagLoader.NotifyInventoryAction();
                                    await invController.TryRunNetworkTransaction(topRes, null);
                                    await System.Threading.Tasks.Task.Yield();
                                    OnItemMoved?.Invoke(it);
                                    moved = true;
                                }
                            }
                            if (!moved)
                            {
                                var vanillaPrio = GetVanillaLootContainersPriority(equip, it);
                                CompoundItem[] targets;
                                if (it.Owner != invController)
                                {
                                    targets = vanillaPrio.Where(c => it.Parent?.Container?.ParentItem != c).ToArray();
                                }
                                else
                                {
                                    var activeLoot = InRaidInventoryHUD.ActiveLootContainer;
                                    if (activeLoot != null && activeLoot.Grids != null && activeLoot.Grids.Length > 0 && !(activeLoot is InventoryEquipment))
                                        targets = new[] { activeLoot }.Concat(vanillaPrio.Where(c => !it.IsChildOf(c))).ToArray();
                                    else
                                        targets = vanillaPrio.Where(c => !it.IsChildOf(c)).ToArray();
                                }
                                foreach (var comp in targets)
                                {
                                    if (comp == null) continue;
                                    var pRes = ItemManipulator.QuickFindAppropriatePlace(it, invController, new[] { comp }, ItemManipulator.EMoveItemOrder.PickUp, true);
                                    if (pRes.Succeeded)
                                    {
                                        InRaidMagLoader.NotifyInventoryAction();
                                        await invController.TryRunNetworkTransaction(pRes, null);
                                        await System.Threading.Tasks.Task.Yield();
                                        OnItemMoved?.Invoke(it);
                                        moved = true;
                                        break;
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        var stash = invController.Inventory?.Stash;
                        if (stash?.Grid != null)
                        {
                            bool inStash = it.IsChildOf(stash);
                            var topOpen = CustomInspectWindow.GetTopOpenContainer();
                            if (topOpen != null && it != topOpen && !topOpen.IsChildOf(it) && !it.IsChildOf(topOpen))
                            {
                                var topRes = ItemManipulator.QuickFindAppropriatePlace(it, invController, new[] { topOpen }, ItemManipulator.EMoveItemOrder.PickUp, true);
                                if (topRes.Succeeded)
                                {
                                    await invController.TryRunNetworkTransaction(topRes, null);
                                    await System.Threading.Tasks.Task.Yield();
                                    OnItemMoved?.Invoke(it);
                                    moved = true;
                                }
                            }
                            else if (inStash)
                            {
                                if (!IsRaidLoadingLocked && ActiveSortingTable != null && ActiveSortingTable.gameObject.activeInHierarchy)
                                {
                                    var sortGrid = invController.Inventory?.SortingTable?.Grid;
                                    if (sortGrid != null && sortGrid.TryFindLocationForItem(it, out var sortAddr))
                                        moved = await TryMoveItemAwaitedAsync(invController, it, sortAddr);
                                }
                                if (!moved)
                                {
                                    foreach (var container in GetVanillaLootContainersPriority(equip, it))
                                    {
                                        if (container == null) continue;
                                        var pRes = ItemManipulator.QuickFindAppropriatePlace(it, invController, new[] { container }, ItemManipulator.EMoveItemOrder.PickUp, true);
                                        if (pRes.Succeeded)
                                        {
                                            await invController.TryRunNetworkTransaction(pRes, null);
                                            await System.Threading.Tasks.Task.Yield();
                                            OnItemMoved?.Invoke(it);
                                            moved = true;
                                            break;
                                        }
                                    }
                                }
                            }
                            else
                            {
                                var qStashRes = ItemManipulator.QuickFindAppropriatePlace(it, invController, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                                if (qStashRes.Succeeded)
                                {
                                    await invController.TryRunNetworkTransaction(qStashRes, null);
                                    await System.Threading.Tasks.Task.Yield();
                                    OnItemMoved?.Invoke(it);
                                    moved = true;
                                }
                                else if (stash.Grid.TryFindLocationForItem(it, out var stashAddr))
                                {
                                    moved = await TryMoveItemAwaitedAsync(invController, it, stashAddr);
                                }
                            }
                        }
                    }

                    if (moved)
                        movedParents.Add(it);
                }
            }
            finally
            {
                SuppressCharRefresh = false;
                RefreshAfterFastAccessChange(invController);
                ClearSelection();
                OnRefreshRequested?.Invoke();
            }
        }

        public static List<(Item Item, int X, int Y, int W, int H)> PackItemsCompactly(IReadOnlyList<Item> items, int cols, out int totalRows, out int maxUsedCol)
        {
            var packed = new List<(Item Item, int X, int Y, int W, int H)>(items.Count);
            var occ = new List<bool[]>();
            totalRows = 0;
            maxUsedCol = 0;

            bool IsFree(int x, int y, int w, int h)
            {
                if (x + w > cols) return false;
                while (occ.Count < y + h) occ.Add(new bool[cols]);
                for (int dy = 0; dy < h; dy++)
                    for (int dx = 0; dx < w; dx++)
                        if (occ[y + dy][x + dx]) return false;
                return true;
            }
            void MarkUsed(int x, int y, int w, int h)
            {
                while (occ.Count < y + h) occ.Add(new bool[cols]);
                for (int dy = 0; dy < h; dy++)
                    for (int dx = 0; dx < w; dx++)
                        occ[y + dy][x + dx] = true;
            }

            foreach (var it in items)
            {
                if (it == null) continue;
                var sz = it.CalculateCellSize();
                int w = Math.Max(1, Math.Min(cols, sz.X));
                int h = Math.Max(1, sz.Y);
                bool placed = false;
                for (int y = 0; !placed && y < 512; y++)
                {
                    for (int x = 0; x <= cols - w; x++)
                    {
                        if (IsFree(x, y, w, h))
                        {
                            MarkUsed(x, y, w, h);
                            packed.Add((it, x, y, w, h));
                            if (y + h > totalRows) totalRows = y + h;
                            if (x + w > maxUsedCol) maxUsedCol = x + w;
                            placed = true;
                            break;
                        }
                    }
                }
            }
            if (totalRows < 1) totalRows = 1;
            if (maxUsedCol < 1) maxUsedCol = 1;
            return packed;
        }

        public static LocationInGrid? FindBottomFreeSpace(EFT.InventoryLogic.Grid? grid, Item? item)
        {
            if (grid == null || item == null) return null;
            for (int y = grid.GridHeight - 1; y >= 0; y--)
            {
                for (int x = grid.GridWidth - 1; x >= 0; x--)
                {
                    var loc = new LocationInGrid(x, y, ItemRotation.Horizontal);
                    if (grid.HasFreeSpace(item, loc)) return loc;
                    var locV = new LocationInGrid(x, y, ItemRotation.Vertical);
                    if (grid.HasFreeSpace(item, locV)) return locV;
                }
            }
            return grid.FindFreeSpace(item);
        }

        private static readonly HashSet<string> _invalidPaymentStackIds = new(StringComparer.OrdinalIgnoreCase);

        public static bool PurgeDeadPaymentStackFromError(string? error, InventoryController? invController)
        {
            if (string.IsNullOrEmpty(error)) return false;
            string? deadId = null;
            string[] markers = { "Unable to pay with stack:", "source item:" };
            foreach (var marker in markers)
            {
                int idx = error.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) continue;
                int start = idx + marker.Length;
                while (start < error.Length && char.IsWhiteSpace(error[start])) start++;
                int end = start;
                while (end < error.Length && Uri.IsHexDigit(error[end])) end++;
                if (end - start >= 12)
                {
                    deadId = error.Substring(start, end - start);
                    break;
                }
            }
            if (string.IsNullOrEmpty(deadId)) return false;

            bool newlyAdded = _invalidPaymentStackIds.Add(deadId!);
            bool removedFromClient = false;
            try
            {
                var stash = invController?.Inventory?.Stash;
                if (invController != null && stash != null)
                {
                    var deadItem = stash.GetAllItems().FirstOrDefault(i => i != null && string.Equals(i.Id, deadId, StringComparison.OrdinalIgnoreCase))
                        ?? invController.Inventory?.SortingTable?.GetAllItems().FirstOrDefault(i => i != null && string.Equals(i.Id, deadId, StringComparison.OrdinalIgnoreCase));
                    if (deadItem != null && deadItem.Parent != null)
                    {
                        var rem = ItemManipulator.Remove(deadItem, invController, false);
                        if (rem.Succeeded)
                        {
                            rem.Value.Execute();
                            rem.Value.RaiseEvents(invController, CommandStatus.Succeed);
                            removedFromClient = true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] PurgeDeadPaymentStack remove warning ({deadId}): {ex.Message}");
            }

            FastMenuPlugin.Log.LogWarning($"[FastMenu] Purged dead payment stack '{deadId}' (new={newlyAdded}, removedLocal={removedFromClient})");
            return newlyAdded || removedFromClient;
        }

        public static async System.Threading.Tasks.Task<List<EFT.ItemReference>?> BuildExactRagfairRefsAsync(
            InventoryController? invController, EFT.UI.Ragfair.Offer? offer, int quantity = 1)
        {
            var stash = invController?.Inventory?.Stash;
            if (invController == null || stash?.Grid == null || offer?.Requirements == null) return null;

            await System.Threading.Tasks.Task.WhenAny(WaitPendingTransactionsAsync(), System.Threading.Tasks.Task.Delay(1200));
            if (EftSession != null)
            {
                try { await System.Threading.Tasks.Task.WhenAny(EftSession.FlushOperationQueue(), System.Threading.Tasks.Task.Delay(800)); } catch { }
            }

            int qty = Math.Max(1, quantity);
            var itemRefs = new List<EFT.ItemReference>();
            var usedStackIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var req in offer.Requirements)
            {
                int need = req.IntCount * qty;
                var candidates = stash.GetAllItems()
                    .Where(it => it != null &&
                                 !ReferenceEquals(it, stash) &&
                                 it.Parent?.Container != null &&
                                 it.CurrentAddress != null &&
                                 !usedStackIds.Contains(it.Id) &&
                                 !_invalidPaymentStackIds.Contains(it.Id) &&
                                 !IsItemLockedOrInLockedContainer(it) &&
                                 it.StringTemplateId == req.TemplateId &&
                                 it.StackObjectsCount > 0)
                    .OrderByDescending(it => it.StackObjectsCount == need ? 1 : 0)
                    .ThenByDescending(it => it.StackObjectsCount)
                    .ToList();

                foreach (var it in candidates)
                {
                    if (need <= 0) break;
                    if (_invalidPaymentStackIds.Contains(it.Id) || it.Parent?.Container == null || it.StackObjectsCount <= 0)
                        continue;

                    if (it.StackObjectsCount <= need)
                    {
                        usedStackIds.Add(it.Id);
                        itemRefs.Add(new EFT.ItemReference
                        {
                            Id = it.Id,
                            TemplateId = it.StringTemplateId,
                            ExistingCount = it.StackObjectsCount,
                            RequiredCount = it.StackObjectsCount
                        });
                        need -= it.StackObjectsCount;
                    }
                    else
                    {
                        // SPT server deletes the entire stack if RequiredCount < ExistingCount,
                        // so we MUST split the exact needed amount into a separate stack and flush it to the server first.
                        var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                        var probe = factory?.CreateItem(MongoID.Generate(), it.StringTemplateId, null);
                        var freeLoc = probe != null ? stash.Grid.FindFreeSpace(probe) : null;
                        if (freeLoc != null)
                        {
                            var beforeIds = new HashSet<string>(stash.Grid.Items.Select(x => x.Id));
                            var splitAddr = stash.Grid.CreateItemAddress(freeLoc);
                            var splitRes = ItemManipulator.SplitExact(it, need, splitAddr, invController, invController, true);
                            if (splitRes.Failed)
                                FastMenuPlugin.Log.LogWarning($"[FastMenu] BuildExactRagfairRefs SplitExact failed (need={need}, stack={it.StackObjectsCount}): {splitRes.Error}");
                            if (splitRes.Succeeded)
                            {
                                var tx = await invController.TryRunNetworkTransaction(splitRes, null);
                                if (EftSession != null)
                                {
                                    try { await EftSession.FlushOperationQueue(); } catch { }
                                }
                                if (tx.Failed)
                                {
                                    FastMenuPlugin.Log.LogWarning($"[FastMenu] BuildExactRagfairRefs SplitExact tx failed: {tx.Error}");
                                    if (PurgeDeadPaymentStackFromError(tx.Error, invController))
                                        continue;
                                }
                                if (tx.Succeed)
                                {
                                    var splitItem = stash.Grid.Items.FirstOrDefault(x => x != null && !beforeIds.Contains(x.Id) && x.StringTemplateId == req.TemplateId);
                                    if (splitItem != null)
                                    {
                                        usedStackIds.Add(splitItem.Id);
                                        itemRefs.Add(new EFT.ItemReference
                                        {
                                            Id = splitItem.Id,
                                            TemplateId = splitItem.StringTemplateId,
                                            ExistingCount = splitItem.StackObjectsCount,
                                            RequiredCount = splitItem.StackObjectsCount
                                        });
                                        need -= splitItem.StackObjectsCount;
                                        continue;
                                    }
                                }
                            }
                        }

                        // Cannot split cleanly (e.g. stash full) — abort instead of risking deleting the whole money stack
                        FastMenuPlugin.Log.LogWarning($"[FastMenu] BuildExactRagfairRefs aborted: no free slot in stash to split exact stack ({need}/{it.StackObjectsCount}).");
                        return null;
                    }
                }

                if (need > 0) return null;
            }
            return itemRefs;
        }

        public static bool TryEquipOrSwapSlot(InventoryController invController, Item item, Slot slot)
        {
            if (IsRaidLoadingLocked) return false;
            if (invController?.Inventory?.Equipment == null || item == null || slot == null || slot.Locked) return false;
            if (slot.ID == EquipmentSlot.Dogtag.ToString()) return false;
            if (IsActuallyInRaid && InRaidInventoryHUD.IsItemUnknownInRaid(item)) return false;
            if (!slot.CanAccept(item)) return false;

            if (slot.ContainedItem == null)
                return TryMove(invController, item, slot.CreateItemAddress());

            var oldItem = slot.ContainedItem;
            if (oldItem == item || item.IsChildOf(oldItem) || oldItem.IsChildOf(item)) return false;

            if (TrySwapItems(invController, item, oldItem))
                return true;

            // If oldItem doesn't fit at item's exact cell, try swapping into any valid cell in item's grid
            if (item.CurrentAddress is GridItemAddress gAddr && gAddr.Grid != null)
            {
                var slotAddr = slot.CreateItemAddress();
                var sz = oldItem.CalculateCellSize();
                for (int rIdx = 0; rIdx < 2; rIdx++)
                {
                    var rot = rIdx == 0 ? ItemRotation.Horizontal : ItemRotation.Vertical;
                    int w = rot == ItemRotation.Horizontal ? sz.X : sz.Y;
                    int h = rot == ItemRotation.Horizontal ? sz.Y : sz.X;
                    if (w > gAddr.Grid.GridWidth || h > gAddr.Grid.GridHeight) continue;
                    for (int y = 0; y <= gAddr.Grid.GridHeight - h; y++)
                    {
                        for (int x = 0; x <= gAddr.Grid.GridWidth - w; x++)
                        {
                            var candAddr = gAddr.Grid.CreateItemAddress(new LocationInGrid(x, y, rot));
                            var swapRes = ItemManipulator.Swap(item, slotAddr, oldItem, candAddr, invController, true);
                            if (swapRes.Succeeded)
                            {
                                EndDrag();
                                InRaidMagLoader.NotifyInventoryAction();
                                var tx = invController.TryRunNetworkTransaction(swapRes, null);
                                TrackPendingTransaction(tx);
                                FlushBackendAfterMoveAsync(tx);
                                RefreshAfterFastAccessChange(invController);
                                OnItemMoved?.Invoke(item);
                                OnItemMoved?.Invoke(oldItem);
                                OnRefreshRequested?.Invoke();
                                return true;
                            }
                        }
                    }
                }
            }

            // Fallback: move oldItem into another free container first (awaited), then equip item in one click
            var targets = IsActuallyInRaid
                ? GetVanillaLootContainersPriority(invController.Inventory.Equipment, oldItem)
                : (invController.Inventory.Stash != null ? new CompoundItem[] { invController.Inventory.Stash } : Array.Empty<CompoundItem>());
            foreach (var comp in targets)
            {
                if (comp == null || comp == oldItem || oldItem.IsChildOf(comp)) continue;
                var moveOldRes = ItemManipulator.QuickFindAppropriatePlace(oldItem, invController, new[] { comp }, ItemManipulator.EMoveItemOrder.PickUp, true);
                if (moveOldRes.Succeeded)
                {
                    _ = EquipAfterMovingOldAsync(invController, item, slot, oldItem, moveOldRes);
                    return true;
                }
            }
            return false;
        }

        private static async System.Threading.Tasks.Task EquipAfterMovingOldAsync(
            InventoryController invController, Item item, Slot slot, Item oldItem,
            Diz.LanguageExtensions.OperationResult<EFT.InventoryLogic.IItemOperationResult> moveOldOp)
        {
            try
            {
                EndDrag();
                InRaidMagLoader.NotifyInventoryAction();
                var tx = invController.TryRunNetworkTransaction(moveOldOp, null);
                TrackPendingTransaction(tx);
                await tx;
                await System.Threading.Tasks.Task.Yield();
                OnItemMoved?.Invoke(oldItem);
                if (slot.ContainedItem == null && slot.CanAccept(item))
                {
                    TryMove(invController, item, slot.CreateItemAddress(), skipRefresh: true);
                }
                OnRefreshRequested?.Invoke();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"EquipAfterMovingOldAsync error: {ex.Message}");
            }
        }

        public static bool TryQuickEquip(InventoryController invController, Item item)
        {
            if (IsRaidLoadingLocked) return false;
            if (invController?.Inventory?.Equipment == null || item == null) return false;
            if (IsActuallyInRaid && InRaidInventoryHUD.IsItemUnknownInRaid(item)) return false;

            foreach (var slot in invController.Inventory.Equipment.AllSlots)
            {
                if (slot != null && !slot.Locked && slot.ID != EquipmentSlot.Dogtag.ToString() && slot.ContainedItem == null && slot.CanAccept(item))
                {
                    if (TryMove(invController, item, slot.CreateItemAddress())) return true;
                }
            }

            // If target slot already has an item equipped, try swapping them (EFT Alt+LMB rule)
            foreach (var slot in invController.Inventory.Equipment.AllSlots)
            {
                if (slot == null || slot.Locked || slot.ID == EquipmentSlot.Dogtag.ToString()) continue;
                if (slot.ContainedItem == null) continue;
                if (TryEquipOrSwapSlot(invController, item, slot))
                    return true;
            }
            return false;
        }

        public static void QuickEquip(InventoryController invController, Item item) => TryQuickEquip(invController, item);

        public static (int x, int y) ComputeTopLeftCell(Vector2 localPt, float cellSize, int cols, int rows, Item item, ItemRotation rot)
        {
            var sz = item.CalculateCellSize();
            int w = rot == ItemRotation.Horizontal ? sz.X : sz.Y;
            int h = rot == ItemRotation.Horizontal ? sz.Y : sz.X;
            float topLeftX = localPt.x - (w * cellSize * 0.5f);
            float topLeftY = -localPt.y - (h * cellSize * 0.5f);
            int tx = Mathf.Clamp(Mathf.RoundToInt(topLeftX / cellSize), 0, Math.Max(0, cols - w));
            int ty = Mathf.Clamp(Mathf.RoundToInt(topLeftY / cellSize), 0, Math.Max(0, rows - h));
            return (tx, ty);
        }

        public static async System.Threading.Tasks.Task PlaceItemsAroundCellAsync(
            InventoryController invController, EFT.InventoryLogic.Grid stashGrid,
            List<Item> boughtList, int targetX, int targetY, ItemRotation rot)
        {
            if (invController == null || stashGrid == null || boughtList == null || boughtList.Count == 0) return;
            bool first = true;
            foreach (var bought in boughtList)
            {
                LocationInGrid? destLoc = null;
                if (first && stashGrid.HasFreeSpace(bought, new LocationInGrid(targetX, targetY, rot)))
                {
                    destLoc = new LocationInGrid(targetX, targetY, rot);
                }
                else
                {
                    var candidates = new List<(int X, int Y, int DistSq)>();
                    int minY = Math.Max(0, targetY - 6);
                    int maxY = Math.Min(stashGrid.GridHeight - 1, targetY + 6);
                    int minX = Math.Max(0, targetX - 6);
                    int maxX = Math.Min(stashGrid.GridWidth - 1, targetX + 6);
                    for (int cy = minY; cy <= maxY; cy++)
                    {
                        for (int cx = minX; cx <= maxX; cx++)
                        {
                            int d2 = (cx - targetX) * (cx - targetX) + (cy - targetY) * (cy - targetY);
                            candidates.Add((cx, cy, d2));
                        }
                    }
                    foreach (var c in candidates.OrderBy(c => c.DistSq))
                    {
                        var cand = new LocationInGrid(c.X, c.Y, rot);
                        if (stashGrid.HasFreeSpace(bought, cand))
                        {
                            destLoc = cand;
                            break;
                        }
                    }
                }
                first = false;
                if (destLoc != null)
                {
                    var addr = stashGrid.CreateItemAddress(destLoc);
                    var moveRes = ItemManipulator.Move(bought, addr, invController, true);
                    if (moveRes.Succeeded)
                        await invController.TryRunNetworkTransaction(moveRes, null);
                }
            }
        }
    }

    internal class CustomDraggableItem : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Item Item = null!;
        public ItemRotation Rotation;
        public Image IconImage = null!;
        public Transform CanvasRoot = null!;
        public InventoryController? InvController;
        public TMP_FontAsset? Font;
        public bool IsCharacterView;
        internal static readonly HashSet<CustomDraggableItem> ActiveTiles = new();
        private Item? _lastCompatDrag;
        private GameObject? _compatOverlayGo;
        private bool _wasSelected;
        private static string? _lastLeftClickItemId;
        private static float _lastLeftClickTime;

        private void OnEnable() => ActiveTiles.Add(this);

        private void Update()
        {
            var cur = CustomDragState.DraggedItem;
            if (cur != _lastCompatDrag)
            {
                _lastCompatDrag = cur;
                bool compat = cur != null && cur != Item &&
                    (CustomDragState.DraggedGroup.Count > 1 && FastMenuPlugin.EnableMultiSelectAndSwap.Value
                        ? !CustomDragState.DraggedGroup.Contains(Item) && CustomDragState.CanAcceptGroupDrop(CustomDragState.DraggedGroup, Item)
                        : CustomDragState.CanAcceptDrop(cur, Item));
                if (compat)
                {
                    if (_compatOverlayGo == null)
                    {
                        _compatOverlayGo = new GameObject("CompatHighlight", typeof(RectTransform), typeof(Image));
                        _compatOverlayGo.transform.SetParent(transform, false);
                        var crt = _compatOverlayGo.GetComponent<RectTransform>();
                        crt.anchorMin = Vector2.zero;
                        crt.anchorMax = Vector2.one;
                        crt.offsetMin = Vector2.zero;
                        crt.offsetMax = Vector2.zero;
                        var img = _compatOverlayGo.GetComponent<Image>();
                        img.raycastTarget = false;
                    }
                    bool isMergeCompat = cur != null && ConsumableMergeSupport.CanMerge(cur, Item);
                    var ovImg = _compatOverlayGo.GetComponent<Image>();
                    if (ovImg != null)
                        ovImg.color = isMergeCompat
                            ? ConsumableMergeSupport.MergeHighlightColor
                            : new Color(0.92f, 0.78f, 0.14f, 0.34f);
                    _compatOverlayGo.SetActive(true);
                }
                else if (_compatOverlayGo != null)
                {
                    _compatOverlayGo.SetActive(false);
                }
            }

            bool sel = CustomDragState.IsSelected(Item);
            bool inGroupDrag = CustomDragState.DraggedGroup.Count > 1 && CustomDragState.DraggedItem != Item && CustomDragState.DraggedGroup.Contains(Item);
            if (inGroupDrag)
            {
                _cg ??= GetComponent<CanvasGroup>();
                if (_cg != null) _cg.alpha = 0.45f;
            }
            else if (CustomDragState.DraggedItem != Item)
            {
                var cg = _cg ?? GetComponent<CanvasGroup>();
                if (cg != null)
                {
                    if (cg.alpha < 0.99f) cg.alpha = 1f;
                    if (!cg.blocksRaycasts) cg.blocksRaycasts = true;
                }
            }
            if (sel != _wasSelected)
            {
                _wasSelected = sel;
                CustomDragState.ApplySelectionVisual(transform, sel);
            }
        }
        private CanvasGroup? _cg;
        private bool _isHovered;
        private CustomBoxSelectArea? _boxSelectForward;
        private int _suppressClickFrame = -1;

        private void Start()
        {
            bool inRaid = CustomDragState.IsActuallyInRaid;
            if (Item != null && !inRaid)
                FastMenuWidgets.AttachJunkSaleMarker(transform, Item.Id, Font);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            CustomDragState.HoveredItem = Item;
            if (Item != null && CustomDragState.DraggedItem == null && CustomDragState.DraggedTraderItem == null)
                FastMenuWidgets.ShowTooltip(CanvasRoot, Font, Item!, eventData.position);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            if (CustomDragState.HoveredItem == Item) CustomDragState.HoveredItem = null;
            FastMenuWidgets.HideTooltip();
        }

        private void OnDisable()
        {
            ActiveTiles.Remove(this);
            if (_isHovered)
            {
                _isHovered = false;
                if (CustomDragState.HoveredItem == Item) CustomDragState.HoveredItem = null;
                FastMenuWidgets.HideTooltip();
            }
        }

        private void OnDestroy()
        {
            ActiveTiles.Remove(this);
            if (Item != null && ReferenceEquals(CustomDragState.DraggedItem, Item) && !Input.GetMouseButton(0))
                CustomDragState.EndDrag();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (IsCharacterView && !CustomDragState.IsActuallyInRaid && Item != null)
                DevMenuAutotest.LogFreezeTrace($"Char OnBeginDrag: {Item.LocalizedShortName()} owner={Item.Owner?.GetType().Name} invCtrl={InvController?.GetType().Name}");
            if (DevMenuAutotest.CaptureLiveLogs && Item != null)
                DevMenuAutotest.LogLiveEvent($"OnBeginDrag: {Item.LocalizedShortName()}, btn={eventData.button}, IsChar={IsCharacterView}, Locked={InvController?.Locked}");
            if (eventData.button != PointerEventData.InputButton.Left || Item == null) return;
            if (FastMenuPlugin.EnableMultiSelectAndSwap.Value &&
                (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
            {
                var boxArea = GetComponentInParent<CustomBoxSelectArea>();
                if (boxArea != null)
                {
                    FastMenuWidgets.HideTooltip();
                    _boxSelectForward = boxArea;
                    boxArea.StartExternalBox(eventData);
                    return;
                }
            }
            if (CustomDragState.IsCorpseUnlootableItem(InvController, Item)) return;
            if (CustomDragState.IsRaidLoadingLocked && CustomDragState.IsInEquipment(InvController, Item)) return;
            if (CustomDragState.IsWeaponModItemBlockedToRemoveInRaid(InvController, Item))
                return;
            FastMenuWidgets.HideTooltip();
            _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            _cg.blocksRaycasts = false;
            _cg.alpha = 0.45f;
            bool split = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            CustomDragState.DragPressPosition = eventData.pressPosition;
            CustomDragState.BeginDrag(Item, Rotation, IconImage != null ? IconImage.sprite : null, CanvasRoot, isTraderItem: false, isSplit: split);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_boxSelectForward != null)
            {
                _boxSelectForward.OnDrag(eventData);
                return;
            }
            // Implemented so ScrollRect does not steal drag events from this item
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_boxSelectForward != null)
            {
                _suppressClickFrame = Time.frameCount;
                _boxSelectForward.OnEndDrag(eventData);
                _boxSelectForward = null;
                return;
            }
            if (_cg != null)
            {
                _cg.blocksRaycasts = true;
                _cg.alpha = 1f;
            }
            bool wasTinyCtrlClick = eventData.button == PointerEventData.InputButton.Left &&
                CustomDragState.DraggedItem == Item &&
                (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) &&
                Vector2.Distance(eventData.pressPosition, eventData.position) < 18f;
            bool wasTinyPlainClick = !wasTinyCtrlClick &&
                eventData.button == PointerEventData.InputButton.Left &&
                CustomDragState.DraggedItem == Item &&
                !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift) &&
                !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt) &&
                Vector2.Distance(eventData.pressPosition, eventData.position) < 12f;
            if (IsCharacterView && !CustomDragState.IsActuallyInRaid && Item != null)
                DevMenuAutotest.LogFreezeTrace($"Char OnEndDrag: {Item.LocalizedShortName()} tinyCtrl={wasTinyCtrlClick} tinyPlain={wasTinyPlainClick}");
            if (DevMenuAutotest.CaptureLiveLogs && Item != null)
                DevMenuAutotest.LogLiveEvent($"OnEndDrag: {Item.LocalizedShortName()}, dist={Vector2.Distance(eventData.pressPosition, eventData.position):F1}, enter={eventData.pointerEnter?.name ?? "null"}, tinyCtrl={wasTinyCtrlClick}, tinyPlain={wasTinyPlainClick}");
            CustomDragState.EndDrag();
            if (wasTinyCtrlClick && Item != null && InvController != null)
            {
                if (CustomDragState.IsRagfairMode && !IsCharacterView)
                    CustomDragState.OnRagfairInstantSellRequested?.Invoke(Item);
                else if (!IsCharacterView && CustomDragState.OnQuickSellToTrader != null)
                    CustomDragState.OnQuickSellToTrader(Item);
                else
                    CustomDragState.QuickMove(InvController, Item);
            }
            else if (wasTinyPlainClick && Item != null && InvController != null)
            {
                HandlePlainLeftClick(clickCount: 1);
            }
        }

        private static bool TryFindTogglable(Item item, out TogglableComponent? togglable)
        {
            togglable = item.GetItemComponent<TogglableComponent>();
            if (togglable != null) return true;
            if (item is CompoundItem ci)
            {
                foreach (var child in ci.GetAllItems())
                {
                    if (child == null || child == item) continue;
                    togglable = child.GetItemComponent<TogglableComponent>();
                    if (togglable != null) return true;
                }
            }
            return false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (DevMenuAutotest.CaptureLiveLogs && Item != null)
                DevMenuAutotest.LogLiveEvent($"OnPointerClick: {Item.LocalizedShortName()}, btn={eventData.button}, dragging={eventData.dragging}, IsChar={IsCharacterView}, DraggedItem={CustomDragState.DraggedItem?.LocalizedShortName() ?? "none"}, Suppress={CustomDragState.SuppressCharRefresh}");
            if (Item == null || InvController == null || eventData.dragging || Time.frameCount == _suppressClickFrame) return;

            if (eventData.button == PointerEventData.InputButton.Middle)
            {
                if (!InvController.Examined(Item))
                {
                    if (GetComponent<ExamineProgressOverlay>() == null)
                    {
                        var overlay = gameObject.AddComponent<ExamineProgressOverlay>();
                        overlay.Duration = Mathf.Clamp(Item.ExamineTime, 0.45f, 1.5f);
                        string tplId = Item.StringTemplateId;
                        InvController.Examine(Item, _ =>
                        {
                            if (overlay != null) overlay.Finish();
                            CustomDragState.NotifyItemExamined(tplId);
                            CustomDragState.OnRefreshRequested?.Invoke();
                        });
                    }
                }
                else if (Item is Weapon && ItemManipulator.CanFold(Item, out var foldable))
                {
                    var res = ItemManipulator.Fold(foldable, !foldable.Folded, true);
                    if (res.Succeeded)
                    {
                        bool newFolded = !foldable.Folded;
                        _ = CustomDragState.RunToggleOrFoldAndRefreshAsync(Item, InvController.TryRunNetworkTransaction(res, null), () =>
                        {
                            var mp = CustomDragState.IsActuallyInRaid ? Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer : null;
                            if (mp?.HandsController is EFT.Player.FirearmController fc && fc.Item == Item)
                            {
                                try { fc.EventsTableOnFold(newFolded); } catch { }
                            }
                        });
                    }
                }
                else if (FoldableContainersSupport.IsCollapsibleContainer(Item) && FoldableContainersSupport.IsEnabled)
                {
                    FoldableContainersSupport.TryToggleFold(InvController, Item);
                }
                else if (TryFindTogglable(Item, out var togglable))
                {
                    var res = togglable!.Set(!togglable.On, true, false);
                    if (res.Succeeded)
                    {
                        _ = CustomDragState.RunToggleOrFoldAndRefreshAsync(Item, InvController.TryRunNetworkTransaction(res, null), null);
                    }
                }
                else if (Item is AmmoBox || FastMenuWidgets.CanUnpackLootContainer(Item))
                {
                    if (FastMenuPlugin.EnableMultiSelectAndSwap.Value &&
                        CustomDragState.IsSelected(Item) &&
                        CustomDragState.SelectedItems.Count > 1)
                    {
                        var groupUnpack = CustomDragState.GetValidSelectedItems(InvController)
                            .Where(it => it is AmmoBox || FastMenuWidgets.CanUnpackLootContainer(it))
                            .ToList();
                        if (groupUnpack.Count > 1)
                        {
                            CustomDragState.ClearSelection();
                            _ = FastMenuWidgets.UnpackMultipleItemsAsync(InvController, groupUnpack);
                            return;
                        }
                    }
                    if (Item is AmmoBox ammoBox)
                        _ = FastMenuWidgets.UnpackAmmoBoxAsync(InvController, ammoBox);
                    else
                        _ = FastMenuWidgets.UnpackRandomLootItemAsync(InvController, Item);
                }
                return;
            }

            if (eventData.button == PointerEventData.InputButton.Right)
            {
                if (FastMenuPlugin.EnableMultiSelectAndSwap.Value &&
                    CustomDragState.IsSelected(Item) &&
                    CustomDragState.SelectedItems.Count > 1)
                {
                    var group = CustomDragState.GetValidSelectedItems(InvController);
                    if (group.Count > 1)
                    {
                        FastMenuWidgets.ShowMultiItemContextMenu(CanvasRoot, Font, InvController, group, eventData.position, IsCharacterView);
                        return;
                    }
                }
                FastMenuWidgets.ShowItemContextMenu(CanvasRoot, Font, InvController, Item, eventData.position, IsCharacterView);
                return;
            }

            if (!eventData.dragging &&
                eventData.button == PointerEventData.InputButton.Left &&
                FastMenuPlugin.EnableMultiSelectAndSwap.Value &&
                (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) &&
                !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl) &&
                !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt))
            {
                if (!CustomDragState.IsLockedOwnDogtag(InvController, Item))
                    CustomDragState.ToggleSelection(Item);
                return;
            }

            if (eventData.button == PointerEventData.InputButton.Left &&
                CustomDragState.IsRagfairMode && !IsCharacterView &&
                (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
            {
                if (FastMenuPlugin.EnableMultiSelectAndSwap.Value &&
                    CustomDragState.IsSelected(Item) &&
                    CustomDragState.SelectedItems.Count > 1)
                {
                    var group = CustomDragState.GetValidSelectedItems(InvController);
                    CustomDragState.ClearSelection();
                    foreach (var it in group)
                        CustomDragState.OnRagfairInstantSellRequested?.Invoke(it);
                    return;
                }
                CustomDragState.OnRagfairInstantSellRequested?.Invoke(Item);
                return;
            }

            if (eventData.button != PointerEventData.InputButton.Left) return;

            if (CustomDragState.OnQuickInsureItem != null &&
                !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl) &&
                !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt))
            {
                CustomDragState.OnQuickInsureItem(Item);
                return;
            }

            if (CustomDragState.OnQuickRepairItem != null &&
                !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl) &&
                !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt))
            {
                CustomDragState.OnQuickRepairItem(Item);
                return;
            }

            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            {
                if (FastMenuPlugin.EnableMultiSelectAndSwap.Value &&
                    CustomDragState.IsSelected(Item) &&
                    CustomDragState.SelectedItems.Count > 1)
                {
                    var group = CustomDragState.GetValidSelectedItems(InvController);
                    if (!IsCharacterView && CustomDragState.OnQuickSellToTrader != null)
                    {
                        CustomDragState.ClearSelection();
                        CustomDragState.SuppressCharRefresh = true;
                        try
                        {
                            foreach (var it in group)
                                CustomDragState.OnQuickSellToTrader(it);
                        }
                        finally
                        {
                            CustomDragState.SuppressCharRefresh = false;
                            CustomDragState.OnRefreshRequested?.Invoke();
                        }
                    }
                    else
                    {
                        _ = CustomDragState.QuickMoveGroupAsync(InvController, group);
                    }
                    return;
                }
                if (!IsCharacterView && CustomDragState.OnQuickSellToTrader != null)
                    CustomDragState.OnQuickSellToTrader(Item);
                else
                    CustomDragState.QuickMove(InvController, Item);
            }
            else if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
            {
                if (FastMenuPlugin.EnableMultiSelectAndSwap.Value &&
                    CustomDragState.IsSelected(Item) &&
                    CustomDragState.SelectedItems.Count > 1)
                {
                    var group = CustomDragState.GetValidSelectedItems(InvController);
                    CustomDragState.ClearSelection();
                    CustomDragState.SuppressCharRefresh = true;
                    try
                    {
                        foreach (var it in group)
                            CustomDragState.QuickEquip(InvController, it);
                    }
                    finally
                    {
                        CustomDragState.SuppressCharRefresh = false;
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                    return;
                }
                CustomDragState.QuickEquip(InvController, Item);
            }
            else
            {
                HandlePlainLeftClick(eventData.clickCount);
            }
        }

        private void HandlePlainLeftClick(int clickCount)
        {
            if (Item == null || InvController == null) return;
            if (CustomDragState.SelectedItems.Count > 0)
                CustomDragState.ClearSelection();
            bool isDoubleClick = clickCount == 2 ||
                (_lastLeftClickItemId == Item.Id && Time.unscaledTime - _lastLeftClickTime <= 0.40f);
            _lastLeftClickItemId = isDoubleClick ? null : Item.Id;
            _lastLeftClickTime = isDoubleClick ? 0f : Time.unscaledTime;
            if (!isDoubleClick) return;

            bool inRaid = CustomDragState.IsActuallyInRaid;
            if (inRaid && (Item is Meds || Item is FoodDrink ||
                           Item.GetItemComponent<MedKitComponent>() != null ||
                           Item.GetItemComponent<FoodDrinkComponent>() != null ||
                           Item.GetItemComponent<HealthEffectsComponent>() != null))
            {
                if (Item is Meds || Item.GetItemComponent<MedKitComponent>() != null)
                {
                    var hc = Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer?.HealthController;
                    if (hc != null && !hc.HasPartsToApply(Item).Succeed)
                    {
                        bool allFull = true;
                        foreach (EBodyPart bp in new[] { EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg })
                        {
                            var hp = hc!.GetBodyPartHealth(bp, false);
                            if (hp.Current < hp.Maximum - 0.01f) { allFull = false; break; }
                        }
                        if (allFull) return;
                    }
                }
                FastMenuWidgets.HideTooltip();
                FastMenuWidgets.UseRaidItem(Item, CanvasRoot, Font);
                return;
            }
            CustomInspectWindow.Open(Item, CanvasRoot, Font,
                CustomDragState.IsCorpseUnlootableItem(InvController, Item) ? null : InvController);
        }
    }

    internal class CustomDropZone : MonoBehaviour, IDropHandler
    {
        public Action<PointerEventData>? OnDropAction;

        public void OnDrop(PointerEventData eventData)
        {
            if (DevMenuAutotest.CaptureLiveLogs)
                DevMenuAutotest.LogLiveEvent($"OnDrop: zone={gameObject.name}, enter={eventData.pointerEnter?.name ?? "null"}, dragged={CustomDragState.DraggedItem?.LocalizedShortName() ?? "none"}");
            OnDropAction?.Invoke(eventData);
        }
    }

    internal class CustomBoxSelectArea : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        public RectTransform? GridRect;
        public InventoryController? InvController;

        private Vector2 _startScreen;

        private static Vector2 _activeStartScreen;
        private static RectTransform? _activeOverlayRoot;
        private static Camera? _activePressCam;
        private static InventoryController? _activeInvCtrl;
        private static bool _activeIsBoxSelecting;
        private static bool _activeIsAdditiveBox;
        private static GameObject? _activeBoxGo;
        private static RectTransform? _activeBoxRt;
        private static readonly HashSet<Item> _activeInitialSelected = new();

        private void OnDisable()
        {
            if (_activeIsBoxSelecting && Input.GetMouseButton(0)) return;
            CleanupBox();
        }

        public static void CleanupBox()
        {
            _activeIsBoxSelecting = false;
            _activeOverlayRoot = null;
            _activePressCam = null;
            _activeInvCtrl = null;
            if (_activeBoxGo != null)
            {
                Destroy(_activeBoxGo);
                _activeBoxGo = null;
                _activeBoxRt = null;
            }
        }

        public static void TickActiveBoxSelection()
        {
            if (!_activeIsBoxSelecting) return;
            if (!Input.GetMouseButton(0) || _activeOverlayRoot == null || !_activeOverlayRoot.gameObject.activeInHierarchy)
            {
                CleanupBox();
                return;
            }
            UpdateBoxStatic(_activeOverlayRoot, _activeStartScreen, Input.mousePosition, _activePressCam, _activeInvCtrl);
        }

        private RectTransform? ResolveOverlayRoot(RectTransform rt)
        {
            var canvas = rt.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.rootCanvas != null)
                return canvas.rootCanvas.transform as RectTransform;
            return rt.root as RectTransform ?? rt;
        }

        public void StartExternalBox(PointerEventData eventData)
        {
            if (!FastMenuPlugin.EnableMultiSelectAndSwap.Value) return;
            if (InRaidInventoryHUD.IsOpen && !InRaidInventoryHUD.HideAllLockButtons) return;
            _startScreen = eventData.pressPosition;
            OnBeginDrag(eventData);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!FastMenuPlugin.EnableMultiSelectAndSwap.Value) return;
            if (InRaidInventoryHUD.IsOpen && !InRaidInventoryHUD.HideAllLockButtons) return;
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (CustomDragState.DraggedItem != null || CustomDragState.DraggedTraderItem != null ||
                CustomDragState.DraggedBuildWeapon != null || CustomDragState.DraggedRagfairOffer != null ||
                CustomDragState.DraggedCraftSchemeId != null) return;
            _startScreen = eventData.position;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!FastMenuPlugin.EnableMultiSelectAndSwap.Value) return;
            if (InRaidInventoryHUD.IsOpen && !InRaidInventoryHUD.HideAllLockButtons) return;
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (CustomDragState.DraggedItem != null || CustomDragState.DraggedTraderItem != null ||
                CustomDragState.DraggedBuildWeapon != null || CustomDragState.DraggedRagfairOffer != null ||
                CustomDragState.DraggedCraftSchemeId != null) return;

            var rt = GridRect ?? transform as RectTransform;
            if (rt == null) return;
            var overlayRoot = ResolveOverlayRoot(rt);
            if (overlayRoot == null) return;

            if (_startScreen == Vector2.zero)
                _startScreen = eventData.pressPosition;

            _activeStartScreen = _startScreen;
            _activeOverlayRoot = overlayRoot;
            _activePressCam = eventData.pressEventCamera;
            _activeInvCtrl = InvController;
            _activeIsBoxSelecting = true;
            _activeIsAdditiveBox = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            _activeInitialSelected.Clear();
            if (_activeIsAdditiveBox)
            {
                foreach (var it in CustomDragState.SelectedItems)
                {
                    if (it != null) _activeInitialSelected.Add(it);
                }
            }
            else
            {
                CustomDragState.ClearSelection();
            }

            if (_activeBoxGo == null)
            {
                _activeBoxGo = new GameObject("BoxSelectRect", typeof(RectTransform), typeof(Image), typeof(Outline));
                _activeBoxGo.transform.SetParent(overlayRoot, false);
                _activeBoxRt = _activeBoxGo.GetComponent<RectTransform>();
                _activeBoxRt.anchorMin = overlayRoot.pivot;
                _activeBoxRt.anchorMax = overlayRoot.pivot;
                _activeBoxRt.pivot = new Vector2(0f, 0f);
                var img = _activeBoxGo.GetComponent<Image>();
                img.color = new Color(0.18f, 0.65f, 0.92f, 0.09f);
                img.raycastTarget = false;
                var outl = _activeBoxGo.GetComponent<Outline>();
                outl.effectColor = new Color(0.28f, 0.85f, 1f, 0.65f);
                outl.effectDistance = new Vector2(1.5f, -1.5f);
            }
            else if (_activeBoxGo.transform.parent != overlayRoot)
            {
                _activeBoxGo.transform.SetParent(overlayRoot, false);
            }
            _activeBoxGo.SetActive(true);
            _activeBoxGo.transform.SetAsLastSibling();
            UpdateBoxStatic(overlayRoot, _activeStartScreen, eventData.position, _activePressCam, _activeInvCtrl);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_activeIsBoxSelecting) return;
            var root = _activeOverlayRoot ?? ResolveOverlayRoot(GridRect ?? (transform as RectTransform)!);
            if (root == null) return;
            UpdateBoxStatic(root, _activeStartScreen, eventData.position, eventData.pressEventCamera, _activeInvCtrl ?? InvController);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_activeIsBoxSelecting && !Input.GetMouseButton(0))
                CleanupBox();
            _startScreen = Vector2.zero;
        }

        private static bool TryFindTogglable(Item item, out TogglableComponent? togglable)
        {
            togglable = item.GetItemComponent<TogglableComponent>();
            if (togglable != null) return true;
            if (item is CompoundItem ci)
            {
                foreach (var child in ci.GetAllItems())
                {
                    if (child == null || child == item) continue;
                    togglable = child.GetItemComponent<TogglableComponent>();
                    if (togglable != null) return true;
                }
            }
            return false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!FastMenuPlugin.EnableMultiSelectAndSwap.Value) return;
            if (eventData.button == PointerEventData.InputButton.Left && !eventData.dragging &&
                !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift))
            {
                if (ModularInventoryLayout.IsAnyEditMode)
                    ModularInventoryLayout.ClearAllSelections();
                else
                    CustomDragState.ClearSelection();
            }
        }

        private static void UpdateBoxStatic(RectTransform overlayRt, Vector2 startScreen, Vector2 curScreen, Camera? pressCam, InventoryController? invCtrl)
        {
            if (_activeBoxRt == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRt, startScreen, pressCam, out var startLocal))
                return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRt, curScreen, pressCam, out var curLocal))
                return;

            float minX = Mathf.Min(startLocal.x, curLocal.x);
            float maxX = Mathf.Max(startLocal.x, curLocal.x);
            float minY = Mathf.Min(startLocal.y, curLocal.y);
            float maxY = Mathf.Max(startLocal.y, curLocal.y);

            _activeBoxRt.anchoredPosition = new Vector2(minX, minY);
            _activeBoxRt.sizeDelta = new Vector2(maxX - minX, maxY - minY);
            _activeBoxRt.SetAsLastSibling();

            var selRect = new Rect(minX, minY, maxX - minX, maxY - minY);
            if (ModularInventoryLayout.IsAnyEditMode)
            {
                ModularInventoryLayout.SelectBlocksInOverlayRect(overlayRt, selRect, _activeIsAdditiveBox);
                return;
            }
            var targetSet = new HashSet<Item>(_activeInitialSelected);

            var corners = new Vector3[4];
            var openOrder = CustomInspectWindow.GetOpenOrder();
            var windowRects = new List<(CustomInspectWindow Win, Rect Rect)>(openOrder.Count);
            foreach (var win in openOrder)
            {
                if (win == null || !win.gameObject.activeInHierarchy) continue;
                if (win.transform is not RectTransform wrt) continue;
                wrt.GetWorldCorners(corners);
                float wMinX = float.MaxValue, wMaxX = float.MinValue, wMinY = float.MaxValue, wMaxY = float.MinValue;
                for (int c = 0; c < 4; c++)
                {
                    Vector2 lp = overlayRt.InverseTransformPoint(corners[c]);
                    if (lp.x < wMinX) wMinX = lp.x;
                    if (lp.x > wMaxX) wMaxX = lp.x;
                    if (lp.y < wMinY) wMinY = lp.y;
                    if (lp.y > wMaxY) wMaxY = lp.y;
                }
                windowRects.Add((win, new Rect(wMinX, wMinY, wMaxX - wMinX, wMaxY - wMinY)));
            }

            bool IsIntersectionVisibleAbove(RectTransform tileRt, Rect overlap)
            {
                if (windowRects.Count == 0) return true;
                var tileWin = tileRt.GetComponentInParent<CustomInspectWindow>();
                int startIdx = 0;
                if (tileWin != null)
                {
                    int found = -1;
                    for (int i = 0; i < windowRects.Count; i++)
                    {
                        if (windowRects[i].Win == tileWin) { found = i; break; }
                    }
                    if (found < 0) return true;
                    startIdx = found + 1;
                }
                if (startIdx >= windowRects.Count) return true;

                float padX = Math.Min(2f, overlap.width * 0.15f);
                float padY = Math.Min(2f, overlap.height * 0.15f);
                float x0 = overlap.xMin + padX, x1 = overlap.xMax - padX;
                float y0 = overlap.yMin + padY, y1 = overlap.yMax - padY;
                if (x1 < x0) { x0 = overlap.center.x; x1 = x0; }
                if (y1 < y0) { y0 = overlap.center.y; y1 = y0; }

                for (int iy = 0; iy < 3; iy++)
                {
                    float py = iy == 0 ? y0 : (iy == 1 ? (y0 + y1) * 0.5f : y1);
                    for (int ix = 0; ix < 3; ix++)
                    {
                        float px = ix == 0 ? x0 : (ix == 1 ? (x0 + x1) * 0.5f : x1);
                        var pt = new Vector2(px, py);
                        bool occluded = false;
                        for (int wi = startIdx; wi < windowRects.Count; wi++)
                        {
                            if (windowRects[wi].Rect.Contains(pt))
                            {
                                occluded = true;
                                break;
                            }
                        }
                        if (!occluded) return true;
                    }
                }
                return false;
            }

            void CheckTileRect(RectTransform drt, Item it)
            {
                drt.GetWorldCorners(corners);
                float iMinX = float.MaxValue, iMaxX = float.MinValue, iMinY = float.MaxValue, iMaxY = float.MinValue;
                for (int c = 0; c < 4; c++)
                {
                    Vector2 lp = overlayRt.InverseTransformPoint(corners[c]);
                    if (lp.x < iMinX) iMinX = lp.x;
                    if (lp.x > iMaxX) iMaxX = lp.x;
                    if (lp.y < iMinY) iMinY = lp.y;
                    if (lp.y > iMaxY) iMaxY = lp.y;
                }
                var itemRect = new Rect(iMinX, iMinY, iMaxX - iMinX, iMaxY - iMinY);
                if (selRect.Overlaps(itemRect, true))
                {
                    float ox0 = Mathf.Max(selRect.xMin, itemRect.xMin);
                    float ox1 = Mathf.Min(selRect.xMax, itemRect.xMax);
                    float oy0 = Mathf.Max(selRect.yMin, itemRect.yMin);
                    float oy1 = Mathf.Min(selRect.yMax, itemRect.yMax);
                    var overlap = new Rect(ox0, oy0, Mathf.Max(0f, ox1 - ox0), Mathf.Max(0f, oy1 - oy0));
                    if (!IsIntersectionVisibleAbove(drt, overlap)) return;

                    if (_activeIsAdditiveBox && _activeInitialSelected.Contains(it))
                        targetSet.Remove(it);
                    else
                        targetSet.Add(it);
                }
            }

            foreach (var d in CustomDraggableItem.ActiveTiles)
            {
                if (d == null || d.Item == null || !d.gameObject.activeInHierarchy) continue;
                if (d.InvController == null) continue;
                if (CustomDragState.IsCorpseUnlootableItem(invCtrl ?? d.InvController, d.Item)) continue;
                if (d.transform is not RectTransform drt) continue;
                if (d.GetComponentInParent<CustomQuestsView>() != null) continue;
                CheckTileRect(drt, d.Item);
            }

            foreach (var c in ClaimAttachmentDraggable.ActiveClaimTiles)
            {
                if (c == null || c.Item == null || !c.gameObject.activeInHierarchy) continue;
                if (c.transform is not RectTransform crt) continue;
                CheckTileRect(crt, c.Item);
            }

            if (!targetSet.SetEquals(CustomDragState.SelectedItems))
            {
                CustomDragState.SelectedItems.Clear();
                CustomDragState.SelectedOrder.Clear();
                foreach (var it in _activeInitialSelected)
                {
                    if (targetSet.Contains(it) && CustomDragState.SelectedItems.Add(it))
                        CustomDragState.SelectedOrder.Add(it);
                }
                foreach (var it in targetSet)
                {
                    if (CustomDragState.SelectedItems.Add(it))
                        CustomDragState.SelectedOrder.Add(it);
                }
            }
        }
    }

    internal class BoxSelectScrollRect : ScrollRect
    {
        public CustomBoxSelectArea? BoxSelector;
        private bool _forwardingBox;

        public override void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left &&
                FastMenuPlugin.EnableMultiSelectAndSwap.Value &&
                CustomDragState.DraggedItem == null &&
                CustomDragState.DraggedTraderItem == null &&
                CustomDragState.DraggedBuildWeapon == null &&
                CustomDragState.DraggedRagfairOffer == null &&
                CustomDragState.DraggedCraftSchemeId == null)
            {
                var box = BoxSelector ?? GetComponentInParent<CustomBoxSelectArea>();
                if (box != null)
                {
                    _forwardingBox = true;
                    box.StartExternalBox(eventData);
                    return;
                }
            }
            _forwardingBox = false;
            base.OnBeginDrag(eventData);
        }

        public override void OnDrag(PointerEventData eventData)
        {
            if (_forwardingBox)
            {
                (BoxSelector ?? GetComponentInParent<CustomBoxSelectArea>())?.OnDrag(eventData);
                return;
            }
            base.OnDrag(eventData);
        }

        public override void OnEndDrag(PointerEventData eventData)
        {
            if (_forwardingBox)
            {
                _forwardingBox = false;
                (BoxSelector ?? GetComponentInParent<CustomBoxSelectArea>())?.OnEndDrag(eventData);
                return;
            }
            base.OnEndDrag(eventData);
        }
    }

    internal class CustomStashView : MonoBehaviour
    {
        private const int Cols = 10;
        private float CellSize => (_gridContent != null && _gridContent.parent is RectTransform vp && vp.rect.width > 100f)
            ? Mathf.Floor(vp.rect.width / Cols)
            : 58f;

        private InventoryController _invController = null!;
        private Stash _stash = null!;
        private Transform _canvasRoot = null!;
        private TMP_FontAsset? _font;

        private RectTransform _gridContent = null!;
        private ScrollRect _scrollRect = null!;
        private RectTransform? _dropPreviewRt;
        private Image? _dropPreviewImg;
        private readonly List<(RectTransform Rt, Image Img)> _groupPreviewPool = new();
        private int _currentMaxRows = 14;
        private string _searchQuery = string.Empty;
        private CustomTradersView.TraderCategoryFilter _categoryFilter = CustomTradersView.TraderCategoryFilter.All;
        private readonly Dictionary<CustomTradersView.TraderCategoryFilter, (Image Bg, TextMeshProUGUI Txt)> _categoryBtnVisuals = new();
        private int _lastPrevTx = -999;
        private int _lastPrevTy = -999;
        private ItemRotation _lastPrevRot;
        private Item? _lastPrevItem;
        private Item? _lastHighlightDrag;
        private sealed class StashTileMeta
        {
            public int X, Y, W, H, Stack, MagCount;
            public ItemRotation Rot;
            public bool Examined, HasChildren, SellMode, RagfairMode, QuestNeed, Folded, Insured;
            public string SellTraderId = "";
            public string DurKey = "";
            public string IconKey = "";
            public string TagKey = "";
            public EItemPinLockState PinLock;
        }
        private readonly Dictionary<string, RectTransform> _tileById = new();
        private readonly Dictionary<string, StashTileMeta> _tileMetaById = new();
        private bool _wasSearchRefresh;
        private float _lastCellSize;
        private readonly List<(Item Item, Outline? Outl)> _tileOutlines = new();
        private bool _refreshPending;

        public void Init(Stash stash, InventoryController invController, Transform canvasRoot, TMP_FontAsset? font)
        {
            _stash = stash;
            _invController = invController;
            _canvasRoot = canvasRoot;
            _font = font;

            BuildScrollGrid();
            Refresh();
            BindInvEvents(_invController);
        }

        public void Rebind(Stash stash, InventoryController invController)
        {
            bool sameCtrl = ReferenceEquals(_invController, invController);
            bool sameStash = ReferenceEquals(_stash, stash);
            _stash = stash;
            _invController = invController;
            if (!sameCtrl || !sameStash)
            {
                _tileById.Clear();
                _tileMetaById.Clear();
                _tileOutlines.Clear();
                _lastHighlightDrag = null;
                _dropPreviewRt = null;
                _dropPreviewImg = null;
                if (_gridContent != null)
                {
                    for (int i = _gridContent.childCount - 1; i >= 0; i--)
                    {
                        var ch = _gridContent.GetChild(i).gameObject;
                        ch.SetActive(false);
                        Destroy(ch);
                    }
                }
            }
            if (!sameCtrl)
                BindInvEvents(_invController);
            Refresh();
        }

        private void BindInvEvents(InventoryController? ctrl)
        {
            if (ctrl == null) return;
            ctrl.AddItemEvent += _ => { if (!CustomDragState.SuppressCharRefresh) _refreshPending = true; };
            ctrl.RemoveItemEvent += _ => { if (!CustomDragState.SuppressCharRefresh) _refreshPending = true; };
            ctrl.RefreshItemEvent += _ => { if (!CustomDragState.SuppressCharRefresh) _refreshPending = true; };
        }

        private void LateUpdate()
        {
            if (_refreshPending)
            {
                _refreshPending = false;
                Refresh();
            }
        }

        public void SetSearchQuery(string query)
        {
            _searchQuery = query?.Trim() ?? string.Empty;
            Refresh();
        }

        public async void SortStash()
        {
            if (_stash == null || _invController == null) return;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                // Auto-merge partial stacks (ammo, money, etc.) at top level of stash before sorting.
                // Respects PinLockState, Found-In-Raid (SpawnedInSession) separation, pending trades, and junk marks.
                if (_stash.Grids != null)
                {
                    var partialStacks = new List<Item>();
                    foreach (var g in _stash.Grids)
                    {
                        if (g == null) continue;
                        foreach (var it in g.Items)
                        {
                            if (it == null || it.StackMaxSize <= 1) continue;
                            if (it.StackObjectsCount <= 0 || it.StackObjectsCount >= it.StackMaxSize) continue;
                            if (it.PinLockState != EItemPinLockState.Free) continue;
                            if (CustomTradersView.IsItemSoldOrPending(it.Id) || FastMenuWidgets.IsMarkedForSale(it.Id)) continue;
                            partialStacks.Add(it);
                        }
                    }

                    foreach (var grp in partialStacks.GroupBy(i => (i.TemplateId, i.SpawnedInSession)))
                    {
                        var list = grp.ToList();
                        if (list.Count < 2) continue;
                        int dstIdx = 0;
                        for (int srcIdx = 1; srcIdx < list.Count; srcIdx++)
                        {
                            var src = list[srcIdx];
                            if (src.CurrentAddress == null || src.StackObjectsCount <= 0) continue;
                            while (dstIdx < srcIdx)
                            {
                                var dst = list[dstIdx];
                                if (dst.CurrentAddress == null || dst.StackObjectsCount >= dst.StackMaxSize)
                                {
                                    dstIdx++;
                                    continue;
                                }
                                int canAdd = dst.StackMaxSize - dst.StackObjectsCount;
                                if (src.StackObjectsCount <= canAdd)
                                {
                                    var mr = ItemManipulator.Merge(src, dst, _invController, true);
                                    if (mr.Succeeded)
                                    {
                                        await _invController.TryRunNetworkTransaction(mr, null);
                                        break;
                                    }
                                    dstIdx++;
                                }
                                else
                                {
                                    var tr = ItemManipulator.TransferMax(src, dst, canAdd, _invController, true);
                                    if (tr.Succeeded)
                                    {
                                        await _invController.TryRunNetworkTransaction(tr, null);
                                    }
                                    dstIdx++;
                                }
                            }
                        }
                    }
                }

                var res = ItemManipulator.Sort(_stash, _invController, true);
                if (res.Succeeded)
                {
                    await _invController.TryRunNetworkTransaction(res, null);
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private void BuildScrollGrid()
        {
            // Category filter bar at the top of Stash (below Search / Sort / Money)
            var catRow = new GameObject("StashCategoryTabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            catRow.transform.SetParent(transform, false);
            var crt = catRow.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.offsetMin = new Vector2(6f, -30f);
            crt.offsetMax = new Vector2(-4f, -4f);
            var chlg = catRow.GetComponent<HorizontalLayoutGroup>();
            chlg.spacing = 2f;
            chlg.childControlWidth = true;
            chlg.childControlHeight = true;
            chlg.childForceExpandWidth = true;
            chlg.childForceExpandHeight = true;

            CustomTradersView.TraderCategoryFilter[] allCats =
            {
                CustomTradersView.TraderCategoryFilter.All,
                CustomTradersView.TraderCategoryFilter.Weapons,
                CustomTradersView.TraderCategoryFilter.WeaponMods,
                CustomTradersView.TraderCategoryFilter.Ammo,
                CustomTradersView.TraderCategoryFilter.Magazines,
                CustomTradersView.TraderCategoryFilter.Gear,
                CustomTradersView.TraderCategoryFilter.Meds,
                CustomTradersView.TraderCategoryFilter.Provisions,
                CustomTradersView.TraderCategoryFilter.Keys,
                CustomTradersView.TraderCategoryFilter.Containers,
                CustomTradersView.TraderCategoryFilter.Barter
            };
            _categoryBtnVisuals.Clear();
            foreach (var cat in allCats)
            {
                var captured = cat;
                var cbtn = FastMenuWidgets.CreateButton(catRow.transform, _font, CustomTradersView.GetCategoryDisplayName(cat), 12f,
                    new Color(0.10f, 0.11f, 0.12f, 1f), FastMenuWidgets.TextBeige, () =>
                    {
                        _categoryFilter = captured;
                        UpdateStashCategoryHighlights();
                        Refresh();
                    });
                var cTxt = cbtn.GetComponentInChildren<TextMeshProUGUI>();
                if (cTxt != null)
                {
                    cTxt.enableWordWrapping = false;
                    cTxt.overflowMode = TextOverflowModes.Ellipsis;
                }
                var cImg = cbtn.GetComponent<Image>();
                if (cImg != null && cTxt != null)
                    _categoryBtnVisuals[cat] = (cImg, cTxt);
            }
            UpdateStashCategoryHighlights();

            // Scroll viewport on the left, visible scrollbar on the right
            var scrollGo = new GameObject("CustomStashScroll", typeof(RectTransform), typeof(BoxSelectScrollRect), typeof(RectMask2D), typeof(Image));
            scrollGo.transform.SetParent(transform, false);
            var srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(6f, 6f);
            srt.offsetMax = new Vector2(-20f, -34f);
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
            gridBg.color = Color.white;
            gridBg.raycastTarget = true;

            contentGo.GetComponent<CustomDropZone>().OnDropAction = TryDropAtPointer;
            var boxSel = gameObject.GetComponent<CustomBoxSelectArea>() ?? gameObject.AddComponent<CustomBoxSelectArea>();
            boxSel.GridRect = transform as RectTransform;
            boxSel.InvController = _invController;

            // Visible Tarkov-style vertical scrollbar
            var sbGo = new GameObject("StashScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(transform, false);
            var sbrt = sbGo.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(1f, 0f);
            sbrt.anchorMax = new Vector2(1f, 1f);
            sbrt.offsetMin = new Vector2(-16f, 6f);
            sbrt.offsetMax = new Vector2(-4f, -34f);
            sbGo.GetComponent<Image>().color = new Color(0.06f, 0.065f, 0.07f, 1f);

            var slidingArea = new GameObject("SlidingArea", typeof(RectTransform));
            slidingArea.transform.SetParent(sbGo.transform, false);
            var sart = slidingArea.GetComponent<RectTransform>();
            sart.anchorMin = Vector2.zero;
            sart.anchorMax = Vector2.one;
            sart.offsetMin = new Vector2(1f, 2f);
            sart.offsetMax = new Vector2(-1f, -2f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(slidingArea.transform, false);
            var hrt = handleGo.GetComponent<RectTransform>();
            hrt.anchorMin = Vector2.zero;
            hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero;
            hrt.offsetMax = Vector2.zero;
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.color = new Color(0.42f, 0.40f, 0.32f, 0.95f);

            var scrollbar = sbGo.GetComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handleImg;
            scrollbar.handleRect = hrt;

            _scrollRect = scrollGo.GetComponent<ScrollRect>();
            _scrollRect.viewport = srt;
            _scrollRect.content = _gridContent;
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.verticalScrollbar = scrollbar;
            _scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            _scrollRect.scrollSensitivity = 40f;
        }

        private StashTileMeta BuildTileMeta(Item item, LocationInGrid loc)
        {
            bool examined = _invController == null || _invController.Examined(item);
            bool sellMode = examined && (CustomDragState.ActiveSellTrader != null || CustomDragState.BestSellPriceProvider != null);
            bool hasChildren = examined && item is CompoundItem ci && ci.Grids != null && ci.Grids.Any(g => g != null && g.Items.Any());
            int magCount = (examined && item is Weapon w) ? (w.GetCurrentMagazine()?.Count ?? -1) : -1;
            var sz = item.CalculateCellSize();
            bool folded = ItemManipulator.CanFold(item, out var foldComp) && foldComp.Folded;
            string durKey = "";
            if (examined)
            {
                if (FastMenuWidgets.TryGetEffectiveDurability(item, out float dc, out float dm))
                    durKey = $"{dc:0}/{dm:0}";
                else
                    durKey = FastMenuWidgets.GetItemBottomRightBadge(_invController, item)?.Text ?? "";
            }
            return new StashTileMeta
            {
                X = loc.x,
                Y = loc.y,
                W = sz.X,
                H = sz.Y,
                Rot = loc.r,
                Stack = item.StackObjectsCount,
                Examined = examined,
                HasChildren = hasChildren,
                SellMode = sellMode,
                RagfairMode = CustomDragState.IsRagfairMode,
                MagCount = magCount,
                QuestNeed = FastMenuWidgets.IsItemNeededForQuest(item),
                SellTraderId = CustomDragState.ActiveSellTrader?.Id ?? (CustomDragState.BestSellPriceProvider != null ? "__ALL__" : ""),
                DurKey = durKey,
                IconKey = CustomDragState.GetIconCacheKey(item),
                TagKey = ItemTagSupport.GetItemTagKey(item),
                PinLock = item.PinLockState,
                Folded = folded,
                Insured = CustomDragState.TradingSession?.InsuranceCompany?.Insured(item.Id) == true
            };
        }

        public void Refresh()
        {
            _refreshPending = false;
            if (_gridContent == null || _stash?.Grid == null) return;

            var items = _stash.Grid.ItemCollection.ToList();
            bool hasSearch = !string.IsNullOrEmpty(_searchQuery) || _categoryFilter != CustomTradersView.TraderCategoryFilter.All;

            var gridBg = _gridContent.GetComponent<Image>();
            float cs = CellSize;
            CustomDragState.CurrentStashCellSize = cs;
            bool cellChanged = Mathf.Abs(cs - _lastCellSize) > 0.25f;
            _lastCellSize = cs;
            if (gridBg != null) gridBg.pixelsPerUnitMultiplier = 64f / cs;
            int maxRow = Math.Max(1, _stash.Grid.GridHeight);

            if (!hasSearch && !_wasSearchRefresh && !cellChanged && _tileById.Count > 0)
            {
                _currentMaxRows = maxRow;
                _gridContent.sizeDelta = new Vector2(Cols * cs, maxRow * cs);

                var currentMap = new Dictionary<string, (Item Item, LocationInGrid Loc)>(items.Count);
                foreach (var kv in items)
                {
                    if (kv.Key != null) currentMap[kv.Key.Id] = (kv.Key, kv.Value);
                }

                var toRemove = new List<string>();
                foreach (var kv in _tileById)
                {
                    if (kv.Value == null || !currentMap.ContainsKey(kv.Key))
                        toRemove.Add(kv.Key);
                }
                if (toRemove.Count > 0)
                {
                    var remSet = new HashSet<string>(toRemove);
                    _tileOutlines.RemoveAll(t => t.Item == null || remSet.Contains(t.Item.Id));
                    foreach (var rid in toRemove)
                    {
                        if (_tileById.TryGetValue(rid, out var rRt) && rRt != null)
                        {
                            rRt.gameObject.SetActive(false);
                            Destroy(rRt.gameObject);
                        }
                        _tileById.Remove(rid);
                        _tileMetaById.Remove(rid);
                    }
                }

                foreach (var entry in currentMap.Values)
                {
                    var item = entry.Item;
                    var loc = entry.Loc;
                    var meta = BuildTileMeta(item, loc);

                    if (_tileById.TryGetValue(item.Id, out var rt) && rt != null &&
                        _tileMetaById.TryGetValue(item.Id, out var prev))
                    {
                        var existingDrag = rt.GetComponent<CustomDraggableItem>();
                        bool needsRebuild = existingDrag == null ||
                                            !ReferenceEquals(existingDrag.Item, item) ||
                                            !ReferenceEquals(existingDrag.InvController, _invController) ||
                                            prev.Stack != meta.Stack ||
                                            prev.Examined != meta.Examined ||
                                            prev.HasChildren != meta.HasChildren ||
                                            prev.SellMode != meta.SellMode ||
                                            prev.RagfairMode != meta.RagfairMode ||
                                            prev.MagCount != meta.MagCount ||
                                            prev.QuestNeed != meta.QuestNeed ||
                                            prev.TagKey != meta.TagKey ||
                                            prev.SellTraderId != meta.SellTraderId ||
                                            prev.DurKey != meta.DurKey ||
                                            prev.IconKey != meta.IconKey ||
                                            prev.PinLock != meta.PinLock ||
                                            prev.W != meta.W ||
                                            prev.H != meta.H ||
                                            prev.Folded != meta.Folded;
                        if (needsRebuild)
                        {
                            if (prev.IconKey != meta.IconKey)
                                CustomDragState.InvalidateItemIcon(item);
                            _tileOutlines.RemoveAll(t => t.Item != null && t.Item.Id == item.Id);
                            rt.gameObject.SetActive(false);
                            Destroy(rt.gameObject);
                            _tileById.Remove(item.Id);
                            SpawnItemTile(item, loc.x, loc.y, loc.r);
                            _tileMetaById[item.Id] = meta;
                        }
                        else if (prev.X != meta.X || prev.Y != meta.Y || prev.Rot != meta.Rot)
                        {
                            var sz = item.CalculateCellSize();
                            int w = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
                            int h = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;
                            rt.sizeDelta = new Vector2(w * cs - 2f, h * cs - 2f);
                            rt.anchoredPosition = new Vector2(loc.x * cs + 1f, -loc.y * cs - 1f);
                            var iconChild = rt.Find("Icon")?.GetComponent<RectTransform>();
                            if (iconChild != null) FastMenuWidgets.ApplyIconRotation(iconChild, loc.r, w, h, cs);
                            var dragComp = rt.GetComponent<CustomDraggableItem>();
                            if (dragComp != null) dragComp.Rotation = loc.r;
                            _tileMetaById[item.Id] = meta;
                        }
                        if (!needsRebuild && prev.Insured != meta.Insured)
                        {
                            var bgImg = rt.GetComponent<Image>();
                            if (bgImg != null) bgImg.color = FastMenuWidgets.GetItemBorderColor(item);
                            _tileMetaById[item.Id] = meta;
                        }
                        if (!needsRebuild && CustomDragState.DraggedItem == null)
                        {
                            var cg = rt.GetComponent<CanvasGroup>();
                            if (cg != null) { cg.alpha = 1f; cg.blocksRaycasts = true; }
                        }
                    }
                    else
                    {
                        SpawnItemTile(item, loc.x, loc.y, loc.r);
                        _tileMetaById[item.Id] = meta;
                    }
                }
                return;
            }

            _wasSearchRefresh = hasSearch;
            _dropPreviewRt = null;
            _dropPreviewImg = null;
            _groupPreviewPool.Clear();
            _tileById.Clear();
            _tileMetaById.Clear();
            _tileOutlines.Clear();
            _lastHighlightDrag = null;
            for (int i = _gridContent.childCount - 1; i >= 0; i--)
            {
                var ch = _gridContent.GetChild(i).gameObject;
                ch.SetActive(false);
                Destroy(ch);
            }

            if (!hasSearch)
            {
                _currentMaxRows = maxRow;
                _gridContent.sizeDelta = new Vector2(Cols * cs, maxRow * cs);

                foreach (var kv in items)
                {
                    SpawnItemTile(kv.Key, kv.Value.x, kv.Value.y, kv.Value.r);
                    _tileMetaById[kv.Key.Id] = BuildTileMeta(kv.Key, kv.Value);
                }
            }
            else
            {
                var allGridItems = new List<Item>(items.Count);
                CollectAllGridItemsRecursive(_stash, allGridItems);
                var filtered = allGridItems.Where(it =>
                    (_categoryFilter == CustomTradersView.TraderCategoryFilter.All || CustomTradersView.GetItemCategory(it) == _categoryFilter) &&
                    (string.IsNullOrEmpty(_searchQuery) || MatchesSearch(it, _searchQuery))).ToList();

                var packed = CustomDragState.PackItemsCompactly(filtered, Cols, out int totalRows, out _);
                foreach (var (it, px, py, _, _) in packed)
                {
                    SpawnItemTile(it, px, py, ItemRotation.Horizontal);
                }

                _gridContent.sizeDelta = new Vector2(Cols * CellSize, Math.Max(14, totalRows + 2) * CellSize);
            }
        }

        private void UpdateStashCategoryHighlights()
        {
            foreach (var kv in _categoryBtnVisuals)
            {
                bool active = kv.Key == _categoryFilter;
                kv.Value.Bg.color = active ? new Color(0.24f, 0.21f, 0.12f, 1f) : new Color(0.10f, 0.11f, 0.12f, 1f);
                kv.Value.Txt.color = active ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige;
            }
        }

        private static void CollectAllGridItemsRecursive(CompoundItem? container, List<Item> result)
        {
            if (container?.Grids == null) return;
            foreach (var grid in container.Grids)
            {
                if (grid?.ItemCollection == null) continue;
                foreach (var item in grid.ItemCollection.Keys)
                {
                    if (item == null) continue;
                    result.Add(item);
                    if (item is CompoundItem ci)
                        CollectAllGridItemsRecursive(ci, result);
                }
            }
        }

        private static bool MatchesSearch(Item item, string q)
        {
            string locFull = Loc.ItemName(item);
            if (!string.IsNullOrEmpty(locFull) && locFull.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string locShort = Loc.ItemShortName(item);
            if (!string.IsNullOrEmpty(locShort) && locShort.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var full = item.LocalizedName();
            if (!string.IsNullOrEmpty(full) && full.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var sh = item.LocalizedShortName();
            if (!string.IsNullOrEmpty(sh) && sh.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static string BuildRagfairRestrictionReason(Item item)
        {
            var baseMsg = Loc.T("Нельзя выставить: ограничение Барахолки", "Cannot list: Flea Market restriction");
            var blockers = new List<string>();
            var seen = new HashSet<string>();

            void CollectNested(Item? cur, bool isRoot)
            {
                if (cur == null || string.IsNullOrEmpty(cur.Id) || !seen.Add(cur.Id)) return;
                if (!isRoot)
                {
                    bool blocked = cur.QuestItem || (cur.Template != null && !cur.Template.CanSellOnRagfair);
                    if (blocked)
                    {
                        string name = Loc.ItemShortName(cur);
                        if (string.IsNullOrWhiteSpace(name)) name = Loc.ItemName(cur);
                        if (cur.StackObjectsCount > 1) name = $"{name} x{cur.StackObjectsCount}";
                        blockers.Add(name);
                        return;
                    }
                }
                if (cur is Magazine mag && mag.Cartridges?.Items != null)
                {
                    foreach (var cart in mag.Cartridges.Items)
                        CollectNested(cart, false);
                }
                if (cur is CompoundItem ci)
                {
                    if (ci.Slots != null)
                    {
                        foreach (var s in ci.Slots)
                            if (s?.ContainedItem != null)
                                CollectNested(s.ContainedItem, false);
                    }
                    if (ci.Grids != null)
                    {
                        foreach (var g in ci.Grids)
                            if (g != null)
                                foreach (var ch in g.Items)
                                    CollectNested(ch, false);
                    }
                }
            }

            CollectNested(item, true);
            if (blockers.Count > 0)
            {
                var unique = blockers.Distinct().Take(4).ToList();
                string suffix = blockers.Distinct().Count() > 4 ? "..." : "";
                return $"{baseMsg}\n{Loc.T("Причина: запрещено внутри", "Reason: blocked inside")}: {string.Join(", ", unique)}{suffix}";
            }
            if (!item.SpawnedInSession)
                return $"{baseMsg}\n{Loc.T("Причина: нет отметки «Найдено в рейде»", "Reason: not Found in Raid")}";
            return baseMsg;
        }

        private void SpawnItemTile(Item item, int gridX, int gridY, ItemRotation rot)
        {
            var sz = item.CalculateCellSize();
            int w = rot == ItemRotation.Horizontal ? sz.X : sz.Y;
            int h = rot == ItemRotation.Horizontal ? sz.Y : sz.X;

            var tile = new GameObject($"Item_{item.Id}", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            tile.transform.SetParent(_gridContent, false);

            var rt = tile.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w * CellSize - 2f, h * CellSize - 2f);
            rt.anchoredPosition = new Vector2(gridX * CellSize + 1f, -gridY * CellSize - 1f);
            _tileById[item.Id] = rt;
            _tileOutlines.Add((item, tile.GetComponent<Outline>()));

            // Lightweight 1px border via outer Image + inner fill (5x faster than Unity Outline)
            tile.GetComponent<Image>().color = FastMenuWidgets.GetItemBorderColor(item);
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
            FastMenuWidgets.ApplyIconRotation(irt, rot, w, h, CellSize);

            var iconImg = iconGo.GetComponent<Image>();
            bool isFoldedTile = FoldableContainersSupport.IsFolded(item);
            // Compress icon into the collapsed Width x 1 tile when folded
            iconImg.preserveAspect = !isFoldedTile;
            iconImg.raycastTarget = false;
            CustomDragState.BindItemIcon(iconImg, item);
            if (isFoldedTile)
                iconImg.color = new Color(0.82f, 0.88f, 0.92f, 0.95f);
            FastMenuWidgets.AttachArmorClassBadge(tile.transform, item, _font);
            FastMenuWidgets.AttachShortNameBadge(tile.transform, item, _font);
            FastMenuWidgets.AttachFirBadge(tile.transform, item, _font);

            bool ragfairBlocked = false;
            string? ragfairBlockReason = null;
            if (CustomDragState.IsRagfairMode)
            {
                int playerLv = CustomDragState.EftSession?.Profile?.Info?.Level ?? 1;
                int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
                if (playerLv < minLv)
                {
                    ragfairBlocked = true;
                    ragfairBlockReason = Loc.T($"Нельзя выставить: Барахолка доступна с {minLv} ур. (сейчас {playerLv})", $"Cannot list: Flea Market unlocks at level {minLv} (current {playerLv})");
                }
                else if (item.QuestItem)
                {
                    ragfairBlocked = true;
                    ragfairBlockReason = Loc.T("Нельзя выставить: квестовый предмет", "Cannot list: quest item");
                }
                else if (item.Template != null && !item.Template.CanSellOnRagfair)
                {
                    ragfairBlocked = true;
                    ragfairBlockReason = Loc.T("Нельзя выставить: предмет запрещён правилами Барахолки", "Cannot list: item banned on Flea Market");
                }
                else if (item is CompoundItem ciCheck && ciCheck.Grids != null && ciCheck.Grids.Any(g => g != null && g.Items.Any()))
                {
                    ragfairBlocked = true;
                    ragfairBlockReason = Loc.T("Нельзя выставить: внутри контейнера есть предметы", "Cannot list: container is not empty");
                }
                else if (!item.CanSellOnRagfair)
                {
                    ragfairBlocked = true;
                    ragfairBlockReason = BuildRagfairRestrictionReason(item);
                }
                else if (item.PinLockState == EItemPinLockState.Locked)
                {
                    ragfairBlocked = true;
                    ragfairBlockReason = Loc.T("Предмет заблокирован", "Item is locked");
                }
            }

            FastMenuWidgets.AttachPinLockBadge(tile.transform, item);

            bool examined = _invController == null || _invController.Examined(item);
            if (!examined)
            {
                iconImg.color = new Color(0.05f, 0.05f, 0.05f, 0.92f);
                FastMenuWidgets.CreateText(tile.transform, _font, "?", 18f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
            }
            else
            {
                FastMenuWidgets.AttachHasItemsInsideBadge(tile.transform, item, _font);
            }

            long sellAmt = 0;
            string sellCur = "₽";
            if (examined && (CustomDragState.ActiveSellTrader != null || CustomDragState.BestSellPriceProvider != null) && item.PinLockState != EItemPinLockState.Locked)
            {
                if (CustomDragState.ActiveSellTrader != null)
                {
                    var tr = CustomDragState.ActiveSellTrader;
                    if (tr.CurrentAssortment != null && tr.CurrentAssortment.CanPrepareItemToSell(item))
                    {
                        var sp = tr.GetUserItemPrice(item);
                        if (sp.HasValue && sp.Value.Amount > 0)
                        {
                            sellAmt = sp.Value.Amount;
                            sellCur = sp.Value.CurrencyId == "5696686a4bdc2da3298b456a" ? "$"
                                    : sp.Value.CurrencyId == "569668774bdc2da2298b4568" ? "€"
                                    : "₽";
                        }
                    }
                }
                else if (CustomDragState.BestSellPriceProvider != null)
                {
                    var best = CustomDragState.BestSellPriceProvider(item);
                    sellAmt = best.Amount;
                    sellCur = best.Currency;
                }
            }
            bool showingSellPrice = sellAmt > 0;
            if (examined && item is Weapon wepTile)
            {
                FastMenuWidgets.AttachWeaponDurabilityAndAmmo(tile.transform, _font, _invController, wepTile, 12f, showingSellPrice);
            }
            else
            {
                var badge = examined ? FastMenuWidgets.GetItemBottomRightBadge(_invController, item) : null;
                if (badge.HasValue)
                {
                    var cntGo = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI));
                    cntGo.transform.SetParent(tile.transform, false);
                    var crt = cntGo.GetComponent<RectTransform>();
                    bool shiftUpForSell = showingSellPrice;
                    crt.anchorMin = shiftUpForSell ? new Vector2(0.05f, 0.24f) : new Vector2(0.05f, 0.03f);
                    crt.anchorMax = shiftUpForSell ? new Vector2(0.95f, 0.44f) : new Vector2(0.95f, 0.30f);
                    crt.offsetMin = Vector2.zero;
                    crt.offsetMax = Vector2.zero;
                    var ctmp = cntGo.GetComponent<TextMeshProUGUI>();
                    if (_font != null) ctmp.font = _font;
                    ctmp.text = badge.Value.Text;
                    ctmp.fontSize = 12f;
                    ctmp.alignment = TextAlignmentOptions.BottomRight;
                    ctmp.color = badge.Value.Color;
                    ctmp.raycastTarget = false;
                    FastMenuWidgets.ApplyItemTextShadow(ctmp, _font);
                }
            }

            if (showingSellPrice)
            {
                    var spGo = new GameObject("SellPrice", typeof(RectTransform), typeof(TextMeshProUGUI));
                    spGo.transform.SetParent(tile.transform, false);
                    var sprt = spGo.GetComponent<RectTransform>();
                    sprt.anchorMin = new Vector2(0.05f, 0.03f);
                    sprt.anchorMax = new Vector2(0.95f, 0.30f);
                    sprt.offsetMin = new Vector2(item.SpawnedInSession ? 17f : 0f, 0f);
                    sprt.offsetMax = Vector2.zero;
                    var sptmp = spGo.GetComponent<TextMeshProUGUI>();
                    if (_font != null) sptmp.font = _font;
                    sptmp.text = $"{sellAmt:N0} {sellCur}";
                    sptmp.fontSize = 12f;
                    sptmp.alignment = TextAlignmentOptions.BottomLeft;
                    sptmp.color = FastMenuWidgets.TextGold;
                    sptmp.raycastTarget = false;
                    FastMenuWidgets.ApplyItemTextShadow(sptmp, _font);
            }

            if (ragfairBlocked)
            {
                var cg = tile.GetComponent<CanvasGroup>() ?? tile.AddComponent<CanvasGroup>();
                cg.alpha = 0.28f;
                if (!string.IsNullOrEmpty(ragfairBlockReason))
                {
                    var rfHover = tile.AddComponent<RagfairOfferHover>();
                    rfHover.Item = item;
                    rfHover.CanvasRoot = _canvasRoot;
                    rfHover.Font = _font;
                    rfHover.ExtraText = $"<color=#E05050>{ragfairBlockReason}</color>";
                }
            }
            else
            {
                var drag = tile.AddComponent<CustomDraggableItem>();
                drag.Item = item;
                drag.Rotation = rot;
                drag.IconImage = iconImg;
                drag.CanvasRoot = _canvasRoot;
                drag.InvController = _invController;
                drag.Font = _font;
            }

            var tileDrop = tile.AddComponent<CustomDropZone>();
            var capturedTarget = item;
            tileDrop.OnDropAction = ped =>
            {
                if (CustomDragState.DraggedRagfairOffer != null)
                {
                    TryDropAtPointer(ped);
                    return;
                }
                if (CustomDragState.DraggedCraftSchemeId != null)
                {
                    TryDropAtPointer(ped);
                    return;
                }
                if (CustomDragState.DraggedBuildWeapon != null)
                {
                    TryDropAtPointer(ped);
                    return;
                }
                if (CustomDragState.DraggedTraderItem != null)
                {
                    CustomDragState.OnTraderItemDroppedToStash?.Invoke(CustomDragState.DraggedTraderItem);
                    return;
                }
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null) return;
                if (_invController == null || !CustomDragState.TryDropOnItem(_invController, dragged, capturedTarget))
                {
                    TryDropAtPointer(ped);
                }
            };
        }

        private void Update()
        {
            if (_gridContent == null || _stash?.Grid == null) return;
            if (CustomDragState.DraggedItem != _lastHighlightDrag)
            {
                _lastHighlightDrag = CustomDragState.DraggedItem;
                foreach (var (it, outl) in _tileOutlines)
                {
                    if (outl == null) continue;
                    bool compat = _lastHighlightDrag != null && CustomDragState.CanAcceptDrop(_lastHighlightDrag, it);
                    outl.effectColor = compat ? new Color(0.25f, 0.88f, 0.42f, 1f) : FastMenuWidgets.GetItemBorderColor(it);
                }
            }
            var dragged = CustomDragState.DraggedItem ?? CustomDragState.DraggedTraderItem ?? (Item?)CustomDragState.DraggedBuildWeapon ?? CustomDragState.DraggedRagfairOffer?.Item ?? CustomDragState.DraggedCraftItem;
            if (dragged == null)
            {
                _lastPrevItem = null;
                if (_dropPreviewRt != null && _dropPreviewRt.gameObject.activeSelf)
                    _dropPreviewRt.gameObject.SetActive(false);
                HideGroupPreviews();
                return;
            }

            if (!FastMenuWidgets.IsPointerOverGridOrDescendant(_gridContent) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, Input.mousePosition, null, out var localPt) ||
                localPt.x < 0 || localPt.x > Cols * CellSize || localPt.y > 0 || -localPt.y > _gridContent.sizeDelta.y)
            {
                _lastPrevItem = null;
                if (_dropPreviewRt != null && _dropPreviewRt.gameObject.activeSelf)
                    _dropPreviewRt.gameObject.SetActive(false);
                HideGroupPreviews();
                return;
            }

            var (tx, ty) = CustomDragState.ComputeTopLeftCell(localPt, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), dragged, CustomDragState.DragRotation);
            if (_lastPrevItem == dragged && _lastPrevTx == tx && _lastPrevTy == ty && _lastPrevRot == CustomDragState.DragRotation)
                return;

            _lastPrevItem = dragged;
            _lastPrevTx = tx;
            _lastPrevTy = ty;
            _lastPrevRot = CustomDragState.DragRotation;

            if (CustomDragState.DraggedItem != null && CustomDragState.DraggedGroup.Count > 1 && FastMenuPlugin.EnableMultiSelectAndSwap.Value)
            {
                if (_dropPreviewRt != null && _dropPreviewRt.gameObject.activeSelf)
                    _dropPreviewRt.gameObject.SetActive(false);

                bool hoverContainer = CustomDragState.HoveredItem is CompoundItem hci && hci.Grids != null && hci.Grids.Length > 0 && !CustomDragState.DraggedGroup.Contains(hci);
                if (hoverContainer)
                {
                    HideGroupPreviews();
                    return;
                }

                var groupSet = new HashSet<Item>(CustomDragState.DraggedGroup);
                int idx = 0;
                for (int i = 0; i < CustomDragState.DraggedGroup.Count; i++)
                {
                    var gItem = CustomDragState.DraggedGroup[i];
                    if (gItem == null) continue;
                    int px = tx;
                    int py = ty;
                    var pRot = CustomDragState.DragRotation;
                    if (i > 0 && CustomDragState.DraggedGroupOffsets.TryGetValue(gItem.Id, out var off))
                    {
                        px = tx + off.dx;
                        py = ty + off.dy;
                        pRot = off.rot;
                    }
                    else if (i > 0)
                    {
                        pRot = (gItem.CurrentAddress as GridItemAddress)?.LocationInGrid.r ?? ItemRotation.Horizontal;
                    }

                    var gSz = gItem.CalculateCellSize();
                    int gw = pRot == ItemRotation.Horizontal ? gSz.X : gSz.Y;
                    int gh = pRot == ItemRotation.Horizontal ? gSz.Y : gSz.X;
                    bool memberValid = CustomDragState.CanPlaceGroupMemberPreview(_stash.Grid, gItem, px, py, pRot, _invController, groupSet);

                    EnsureGroupPreviewCount(idx + 1);
                    var (pRt, pImg) = _groupPreviewPool[idx];
                    pRt.gameObject.SetActive(true);
                    pRt.SetAsLastSibling();
                    pRt.anchoredPosition = new Vector2(px * CellSize, -py * CellSize);
                    pRt.sizeDelta = new Vector2(gw * CellSize, gh * CellSize);
                    pImg.color = memberValid ? new Color(0.18f, 0.72f, 0.25f, 0.38f) : new Color(0.82f, 0.18f, 0.18f, 0.38f);
                    idx++;
                }
                for (int j = idx; j < _groupPreviewPool.Count; j++)
                {
                    if (_groupPreviewPool[j].Rt != null && _groupPreviewPool[j].Rt.gameObject.activeSelf)
                        _groupPreviewPool[j].Rt.gameObject.SetActive(false);
                }
                return;
            }

            HideGroupPreviews();
            EnsureDropPreview();
            var sz = dragged.CalculateCellSize();
            int w = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
            int h = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;

            bool valid;
            var dropCtrl = (!CustomDragState.IsActuallyInRaid && CustomDragState.InvController != null)
                ? CustomDragState.InvController
                : _invController;
            if (CustomDragState.DraggedItem != null)
            {
                var addr = _stash.Grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                valid = CustomDragState.TryMove(dropCtrl, dragged, addr, simulate: true);
                if (!valid)
                {
                    bool free = _stash.Grid.HasFreeSpace(dragged, new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                    var sim = ItemManipulator.Move(dragged, addr, dropCtrl, true);
                    string blocker = "";
                    if (!free)
                    {
                        foreach (var kv in _stash.Grid.ItemCollection)
                        {
                            if (kv.Key == null || kv.Value == null) continue;
                            var szB = kv.Key.CalculateCellSize();
                            int bw = kv.Value.r == ItemRotation.Horizontal ? szB.X : szB.Y;
                            int bh = kv.Value.r == ItemRotation.Horizontal ? szB.Y : szB.X;
                            if (tx >= kv.Value.x && tx < kv.Value.x + bw && ty >= kv.Value.y && ty < kv.Value.y + bh)
                            {
                                blocker = $", blocker={kv.Key.LocalizedShortName()}({kv.Value.x},{kv.Value.y},{bw}x{bh})";
                                break;
                            }
                        }
                    }
                    string msg = $"[DropPreview RED] item={dragged.LocalizedShortName()} cell=({tx},{ty}) free={free}, ownerMatch={dragged.Owner == _invController}, raidLock={CustomDragState.IsRaidLoadingLocked}, simOk={sim.Succeeded}, simErr={sim.Error}{blocker}";
                    FastMenuPlugin.Log.LogWarning(msg);
                    DevMenuAutotest.LogLiveEvent(msg);
                }
            }
            else
            {
                valid = _stash.Grid.HasFreeSpace(dragged, new LocationInGrid(tx, ty, CustomDragState.DragRotation));
            }

            bool compatHover = !valid && CustomDragState.DraggedItem != null &&
                               CustomDragState.HoveredItem != null &&
                               CustomDragState.HoveredItem != dragged &&
                               (CustomDragState.CanAcceptDrop(dragged, CustomDragState.HoveredItem) ||
                                CustomDragState.CanAcceptIntoContainerGrid(dragged, CustomDragState.HoveredItem));
            if (compatHover)
            {
                _dropPreviewRt!.gameObject.SetActive(false);
                return;
            }
            _dropPreviewRt!.gameObject.SetActive(true);
            _dropPreviewRt.SetAsLastSibling();
            _dropPreviewRt.anchoredPosition = new Vector2(tx * CellSize, -ty * CellSize);
            _dropPreviewRt.sizeDelta = new Vector2(w * CellSize, h * CellSize);
            _dropPreviewImg!.color = valid ? new Color(0.18f, 0.72f, 0.25f, 0.35f) : new Color(0.82f, 0.18f, 0.18f, 0.35f);
        }

        private void HideGroupPreviews()
        {
            for (int i = 0; i < _groupPreviewPool.Count; i++)
            {
                if (_groupPreviewPool[i].Rt != null && _groupPreviewPool[i].Rt.gameObject.activeSelf)
                    _groupPreviewPool[i].Rt.gameObject.SetActive(false);
            }
        }

        private void EnsureGroupPreviewCount(int count)
        {
            while (_groupPreviewPool.Count < count)
            {
                var go = new GameObject($"GroupDropPreview_{_groupPreviewPool.Count}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_gridContent, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                var img = go.GetComponent<Image>();
                img.raycastTarget = false;
                go.SetActive(false);
                _groupPreviewPool.Add((rt, img));
            }
        }

        private void EnsureDropPreview()
        {
            if (_dropPreviewRt != null) return;
            var go = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_gridContent, false);
            _dropPreviewRt = go.GetComponent<RectTransform>();
            _dropPreviewRt.anchorMin = new Vector2(0f, 1f);
            _dropPreviewRt.anchorMax = new Vector2(0f, 1f);
            _dropPreviewRt.pivot = new Vector2(0f, 1f);
            _dropPreviewImg = go.GetComponent<Image>();
            _dropPreviewImg.raycastTarget = false;
            go.SetActive(false);
        }

        private async System.Threading.Tasks.Task ClaimItemAtCellAsync(Item item, int tx, int ty, ItemRotation rot, Action? onDone)
        {
            if (await CustomMessagesView.ClaimAttachmentItemAsync(_invController, item, tx, ty, rot))
            {
                onDone?.Invoke();
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private async System.Threading.Tasks.Task ClaimMultipleItemsAsync(List<Item> items, int tx, int ty, ItemRotation rot, Action? onDone)
        {
            int moved = 0;
            CustomDragState.SuppressCharRefresh = true;
            try
            {
                foreach (var it in items)
                {
                    if (await CustomMessagesView.ClaimAttachmentItemAsync(_invController, it, tx, ty, rot))
                        moved++;
                }
            }
            finally
            {
                CustomDragState.SuppressCharRefresh = false;
            }
            if (moved > 0)
            {
                onDone?.Invoke();
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private void TryDropAtPointer(PointerEventData eventData)
        {
            if (CustomDragState.DraggedRagfairOffer != null)
            {
                var rf = CustomDragState.DraggedRagfairOffer;
                var rot = CustomDragState.DragRotation;
                int rx = -1, ry = -1;
                if (rf.Item != null &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, eventData.position, eventData.pressEventCamera, out var rLocal) &&
                    rLocal.x >= 0 && rLocal.x <= Cols * CellSize && rLocal.y <= 0 && _stash?.Grid != null)
                {
                    (rx, ry) = CustomDragState.ComputeTopLeftCell(rLocal, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), rf.Item, rot);
                }
                CustomDragState.EndDrag();
                if (rx >= 0 && ry >= 0 && CustomDragState.OnRagfairOfferDroppedAtCell != null)
                    CustomDragState.OnRagfairOfferDroppedAtCell.Invoke(rf, rx, ry, rot);
                else
                    CustomDragState.OnRagfairOfferDroppedToStash?.Invoke(rf);
                return;
            }
            if (CustomDragState.DraggedHideoutSlot.HasValue)
            {
                var hs = CustomDragState.DraggedHideoutSlot.Value;
                var rot = CustomDragState.DragRotation;
                int hx = -1, hy = -1;
                if (hs.Item != null &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, eventData.position, eventData.pressEventCamera, out var hLocal) &&
                    hLocal.x >= 0 && hLocal.x <= Cols * CellSize && hLocal.y <= 0 && _stash?.Grid != null)
                {
                    (hx, hy) = CustomDragState.ComputeTopLeftCell(hLocal, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), hs.Item, rot);
                }
                CustomDragState.EndDrag();
                CustomDragState.OnHideoutSlotDroppedAtCell?.Invoke(hs.Area, hs.SlotIdx, hx, hy, rot);
                return;
            }
            if (CustomDragState.DraggedClaimItems != null && CustomDragState.DraggedClaimItems.Count > 1)
            {
                var claimItems = CustomDragState.DraggedClaimItems;
                var onDone = CustomDragState.OnClaimItemCompleted;
                var rot = CustomDragState.DragRotation;
                int cx = -1, cy = -1;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, eventData.position, eventData.pressEventCamera, out var cLocal) &&
                    cLocal.x >= 0 && cLocal.x <= Cols * CellSize && cLocal.y <= 0 && _stash?.Grid != null)
                {
                    (cx, cy) = CustomDragState.ComputeTopLeftCell(cLocal, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), claimItems[0], rot);
                }
                CustomDragState.EndDrag();
                _ = ClaimMultipleItemsAsync(claimItems, cx, cy, rot, onDone);
                return;
            }
            if (CustomDragState.DraggedClaimItem != null)
            {
                var claimItem = CustomDragState.DraggedClaimItem;
                var onDone = CustomDragState.OnClaimItemCompleted;
                var rot = CustomDragState.DragRotation;
                int cx = -1, cy = -1;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, eventData.position, eventData.pressEventCamera, out var cLocal) &&
                    cLocal.x >= 0 && cLocal.x <= Cols * CellSize && cLocal.y <= 0 && _stash?.Grid != null)
                {
                    (cx, cy) = CustomDragState.ComputeTopLeftCell(cLocal, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), claimItem, rot);
                }
                CustomDragState.EndDrag();
                _ = ClaimItemAtCellAsync(claimItem, cx, cy, rot, onDone);
                return;
            }
            if (CustomDragState.DraggedCraftSchemeId != null && CustomDragState.DraggedCraftItem != null)
            {
                var cSchemeId = CustomDragState.DraggedCraftSchemeId;
                var cItem = CustomDragState.DraggedCraftItem;
                int cx = -1, cy = -1;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, eventData.position, eventData.pressEventCamera, out var cLocal) &&
                    cLocal.x >= 0 && cLocal.x <= Cols * CellSize && cLocal.y <= 0 && _stash?.Grid != null)
                {
                    (cx, cy) = CustomDragState.ComputeTopLeftCell(cLocal, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), cItem, CustomDragState.DragRotation);
                }
                CustomDragState.OnCraftDroppedAtCell?.Invoke(cSchemeId, cItem, cx, cy, CustomDragState.DragRotation);
                return;
            }
            if (CustomDragState.DraggedBuildWeapon != null)
            {
                var bw = CustomDragState.DraggedBuildWeapon;
                int bx = -1, by = -1;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, eventData.position, eventData.pressEventCamera, out var bLocal) &&
                    bLocal.x >= 0 && bLocal.x <= Cols * CellSize && bLocal.y <= 0 && _stash?.Grid != null)
                {
                    (bx, by) = CustomDragState.ComputeTopLeftCell(bLocal, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), bw, CustomDragState.DragRotation);
                }
                CustomDragState.OnBuildWeaponDroppedAtCell?.Invoke(bw, bx, by, CustomDragState.DragRotation);
                return;
            }
            if (CustomDragState.DraggedTraderItem != null)
            {
                var tItem = CustomDragState.DraggedTraderItem;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, eventData.position, eventData.pressEventCamera, out var tLocal) &&
                    tLocal.x >= 0 && tLocal.x <= Cols * CellSize && tLocal.y <= 0 && _stash?.Grid != null)
                {
                    var (tx, ty) = CustomDragState.ComputeTopLeftCell(tLocal, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), tItem, CustomDragState.DragRotation);
                    if (CustomDragState.OnTraderItemDroppedAtCell != null)
                    {
                        CustomDragState.OnTraderItemDroppedAtCell.Invoke(tItem, tx, ty, CustomDragState.DragRotation);
                        return;
                    }
                }
                CustomDragState.OnTraderItemDroppedToStash?.Invoke(tItem);
                return;
            }

            var dragged = CustomDragState.DraggedItem;
            if (dragged == null || _stash?.Grid == null || _invController == null) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridContent, eventData.position, eventData.pressEventCamera, out var localPt))
                return;

            if (localPt.x < 0 || localPt.x > Cols * CellSize || localPt.y > 0) return;

            var (targetX, targetY) = CustomDragState.ComputeTopLeftCell(localPt, CellSize, Cols, Math.Max(_currentMaxRows, _stash.Grid.GridHeight), dragged, CustomDragState.DragRotation);
            if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1)
            {
                CustomDragState.TryDropGroupOnGrid(_invController, CustomDragState.DraggedGroup.ToList(), _stash.Grid, targetX, targetY, CustomDragState.DragRotation);
                return;
            }
            var addr = _stash.Grid.CreateItemAddress(new LocationInGrid(targetX, targetY, CustomDragState.DragRotation));

            var dropCtrl = (!CustomDragState.IsActuallyInRaid && CustomDragState.InvController != null)
                ? CustomDragState.InvController
                : _invController;
            if (!CustomDragState.IsActuallyInRaid && CustomDragState.IsInEquipment(dropCtrl, dragged))
                DevMenuAutotest.LogFreezeTrace($"TryDropAtPointer (from equip): {dragged.LocalizedShortName()} -> ({targetX},{targetY})");
            bool canInstantMove = string.IsNullOrEmpty(_searchQuery) && !CustomDragState.IsSplitDragFor(dragged) && _tileById.TryGetValue(dragged.Id, out var existingRt) && existingRt != null;
            if (canInstantMove) CustomDragState.SuppressCharRefresh = true;
            bool moved = CustomDragState.TryMove(dropCtrl, dragged, addr, simulate: false, skipRefresh: canInstantMove);
            CustomDragState.SuppressCharRefresh = false;
            if (moved && canInstantMove)
            {
                var sz = dragged.CalculateCellSize();
                int w = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
                int h = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;
                var tileRt = _tileById[dragged.Id];
                tileRt.sizeDelta = new Vector2(w * CellSize - 2f, h * CellSize - 2f);
                tileRt.anchoredPosition = new Vector2(targetX * CellSize + 1f, -targetY * CellSize - 1f);
                var iconChild = tileRt.Find("Icon")?.GetComponent<RectTransform>();
                if (iconChild != null) FastMenuWidgets.ApplyIconRotation(iconChild, CustomDragState.DragRotation, w, h, CellSize);
                var dragComp = tileRt.GetComponent<CustomDraggableItem>();
                if (dragComp != null) dragComp.Rotation = CustomDragState.DragRotation;
                if (_tileMetaById.TryGetValue(dragged.Id, out var m))
                {
                    m.X = targetX;
                    m.Y = targetY;
                    m.Rot = CustomDragState.DragRotation;
                }
                var cg = tileRt.GetComponent<CanvasGroup>();
                if (cg != null) { cg.alpha = 1f; cg.blocksRaycasts = true; }
            }
        }
    }

    internal class ExamineProgressOverlay : MonoBehaviour
    {
        public float Duration = 0.8f;
        private float _elapsed;
        private GameObject? _barBg;
        private RectTransform? _fillRt;

        private void Start()
        {
            _barBg = FastMenuWidgets.CreateRect("ExamineBarBg", transform,
                new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.20f),
                new Color(0.04f, 0.04f, 0.05f, 0.92f));
            _barBg.GetComponent<Image>().raycastTarget = false;
            var fill = FastMenuWidgets.CreateRect("ExamineFill", _barBg.transform,
                Vector2.zero, new Vector2(0f, 1f), FastMenuWidgets.TextGold);
            fill.GetComponent<Image>().raycastTarget = false;
            _fillRt = fill.GetComponent<RectTransform>();
        }

        private void Update()
        {
            if (_fillRt == null) return;
            _elapsed += Time.unscaledDeltaTime;
            float p = Duration > 0.01f ? Mathf.Clamp01(_elapsed / Duration) : 1f;
            _fillRt.anchorMax = new Vector2(p, 1f);
        }

        public void Finish()
        {
            if (_barBg != null) Destroy(_barBg);
            Destroy(this);
        }

        private void OnDestroy()
        {
            if (_barBg != null) Destroy(_barBg);
        }
    }

    internal class SubGridHoverPreview : MonoBehaviour
    {
        public EFT.InventoryLogic.Grid Grid = null!;
        public RectTransform GridRt = null!;
        public InventoryController InvController = null!;
        public Func<float> GetCellSize = null!;

        private RectTransform? _prevRt;
        private Image? _prevImg;
        private Item? _lastItem;
        private int _lastTx = -999;
        private int _lastTy = -999;
        private ItemRotation _lastRot;

        private void Update()
        {
            if (Grid == null || GridRt == null || InvController == null) return;
            var dragged = CustomDragState.DraggedItem;
            if (dragged == null)
            {
                Hide();
                return;
            }
            float cs = GetCellSize != null ? GetCellSize() : 58f;
            if (!FastMenuWidgets.IsPointerOverGridOrDescendant(GridRt) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(GridRt, Input.mousePosition, null, out var lp) ||
                lp.x < 0 || lp.x > Grid.GridWidth * cs || lp.y > 0 || -lp.y > Grid.GridHeight * cs)
            {
                Hide();
                return;
            }

            var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, cs, Grid.GridWidth, Grid.GridHeight, dragged, CustomDragState.DragRotation);
            if (_lastItem == dragged && _lastTx == tx && _lastTy == ty && _lastRot == CustomDragState.DragRotation)
                return;

            _lastItem = dragged;
            _lastTx = tx;
            _lastTy = ty;
            _lastRot = CustomDragState.DragRotation;

            if (_prevRt == null)
            {
                var go = new GameObject("SubDropPreview", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(GridRt, false);
                _prevRt = go.GetComponent<RectTransform>();
                _prevRt.anchorMin = new Vector2(0f, 1f);
                _prevRt.anchorMax = new Vector2(0f, 1f);
                _prevRt.pivot = new Vector2(0f, 1f);
                _prevImg = go.GetComponent<Image>();
                _prevImg.raycastTarget = false;
            }

            var invCtrl = (!CustomDragState.IsActuallyInRaid && CustomDragState.InvController != null)
                ? CustomDragState.InvController
                : InvController;
            var sz = dragged.CalculateCellSize();
            int w = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
            int h = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;
            var addr = Grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
            bool valid = CustomDragState.TryMove(invCtrl, dragged, addr, simulate: true);
            if (!valid)
            {
                bool free = Grid.HasFreeSpace(dragged, new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                var sim = ItemManipulator.Move(dragged, addr, invCtrl, true);
                string msg = $"[SubDropPreview RED] grid={Grid.ID} item={dragged.LocalizedShortName()} cell=({tx},{ty}) free={free}, ownerMatch={dragged.Owner == invCtrl}, raidLock={CustomDragState.IsRaidLoadingLocked}, simOk={sim.Succeeded}, simErr={sim.Error}";
                FastMenuPlugin.Log.LogWarning(msg);
                DevMenuAutotest.LogLiveEvent(msg);
            }

            _prevRt.gameObject.SetActive(true);
            _prevRt.SetAsLastSibling();
            _prevRt.anchoredPosition = new Vector2(tx * cs, -ty * cs);
            _prevRt.sizeDelta = new Vector2(w * cs, h * cs);
            _prevImg!.color = valid ? new Color(0.18f, 0.72f, 0.25f, 0.35f) : new Color(0.82f, 0.18f, 0.18f, 0.35f);
        }

        private void Hide()
        {
            _lastItem = null;
            if (_prevRt != null && _prevRt.gameObject.activeSelf)
                _prevRt.gameObject.SetActive(false);
        }
    }
}