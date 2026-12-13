using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal class InRaidInventoryHUD : MonoBehaviour
    {
        private const float CellSize = 50f;
        private static float SubCell => CustomDragState.CurrentStashCellSize > 30f ? CustomDragState.CurrentStashCellSize : 56f;

        private static InRaidInventoryHUD? _instance;
        private static InventoryScreen.InventoryScreenController? _screenController;
        public static bool IsOpen => _instance != null && _instance.gameObject.activeInHierarchy;
        public static CompoundItem? ActiveLootContainer => _instance != null ? _instance._lootItem : null;
        public static Transform? RootTransform => _instance != null ? _instance.transform : null;
        public static float LastClosedTime { get; private set; }
        public static int LastClosedFrame { get; private set; } = -1;
        private int _openedFrame = -1;
        public static void SetScreenController(InventoryScreen.InventoryScreenController? ctrl) => _screenController = ctrl;
        public static void MarkDirtyIfOpen() { if (_instance != null) _instance._dirty = true; }

        private IHealthController? _healthController;
        private InventoryController _invController = null!;
        private QuestController? _questController;
        private PlayerSearchController? _searchCtrl;
        private CompoundItem? _lootItem;
        private TMP_FontAsset? _font;
        private bool _dirty;
        private int _lastScreenW;
        private int _lastScreenH;
        private FullScreenMode _lastFullScreenMode;
        private int _pendingLayoutRefreshFrames;

        private RectTransform _playerBodyRt = null!;
        private GameObject? _lootPanelGo;
        private Image? _groundDropImg;
        private CustomBoxSelectArea? _rootBoxSelect;
        private static bool _floorVicinityMode = PlayerPrefs.GetInt("FastMenu_InRaid_ShowFloorVicinity", 0) == 1;
        private static void SetFloorVicinityMode(bool on)
        {
            _floorVicinityMode = on;
            PlayerPrefs.SetInt("FastMenu_InRaid_ShowFloorVicinity", on ? 1 : 0);
            PlayerPrefs.Save();
        }
        private static readonly HashSet<string> _revealedFloorItemIds = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, bool> _activeFloorReachable = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _pickedUpFloorItemIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (Vector3 Pos, int StableCount)> _floorItemMotion = new(StringComparer.OrdinalIgnoreCase);
        private GameObject? _floorVicinityGo;
        private readonly List<(Item Item, GameObject Host, GameObject Placeholder, RectTransform? FillRt, bool Reachable)> _floorSearchQueue = new();
        private readonly List<(RectTransform Rt, Vector3 WorldPos)> _floorWorldPins = new();
        private float _floorSearchElapsed;
        private float _floorRefreshAfterThrowAt;
        private float _nextFloorSigScanAt;
        private int _lastFloorSig;
        private bool _floorDirty;

        public static void NotifyFloorItemPickedUp(Item? item) => NotifyFloorItemPickedUp(item, force: false);

        public static void NotifyFloorItemPickedUp(Item? item, bool force)
        {
            if (item == null) return;
            bool ownedByPlayer = _instance?._invController != null &&
                (item.Owner == _instance._invController || item.IsChildOf(_instance._invController.Inventory.Equipment));
            bool stillOnGround = false;
            if (!force && !ownedByPlayer)
            {
                var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
                if (gw?.LootItems != null)
                {
                    for (int i = 0; i < gw.LootItems.Count; i++)
                    {
                        var li = gw.LootItems.GetByIndex(i);
                        if (li != null && li.Item == item) { stillOnGround = true; break; }
                    }
                }
            }
            if (force || ownedByPlayer || (!stillOnGround && (item.CurrentAddress == null || item.StackObjectsCount <= 0)))
            {
                _pickedUpFloorItemIds.Add(item.Id);
                if (_instance != null)
                {
                    _instance._dirty = true;
                    _instance._floorDirty = true;
                }
            }
        }

        public static void TriggerFloorVicinityDiagnostic()
        {
            if (_instance != null)
                _instance.StartCoroutine(_instance.RunFloorVicinityDiagnosticCoroutine());
            else
            {
                var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
                var mp = gw?.MainPlayer;
                if (mp?.InventoryController != null)
                {
                    Show(mp.HealthController, mp.InventoryController, null, null);
                    _instance?.StartCoroutine(_instance.RunFloorVicinityDiagnosticCoroutine());
                }
            }
        }

        private System.Collections.IEnumerator RunFloorVicinityDiagnosticCoroutine()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"=== FLOOR VICINITY DIAGNOSTIC {DateTime.Now:HH:mm:ss} ===");
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var mp = gw?.MainPlayer;
            if (gw?.LootItems == null || mp == null || _invController == null)
            {
                sb.AppendLine("ABORT: gw/mp/invController is null");
                System.IO.File.WriteAllText(@"D:\SPT\floor_diag.txt", sb.ToString());
                yield break;
            }

            SetFloorVicinityMode(true);
            RebuildAll();
            yield return null;

            void DumpNearby(string label)
            {
                sb.AppendLine($"--- {label} | mode={FastMenuPlugin.GetFloorVicinityMode()} | floorMode={_floorVicinityMode} | sig={_lastFloorSig} | go={_floorVicinityGo?.name ?? "null"} ---");
                if (_floorVicinityGo != null)
                {
                    var body = _floorVicinityGo.transform.Find("Body");
                    Transform container = body != null ? body : _floorVicinityGo.transform;
                    sb.AppendLine($"  UI children in {(body != null ? "Body" : "Root")}: {container.childCount}");
                    for (int c = 0; c < container.childCount; c++)
                    {
                        var ch = container.GetChild(c);
                        var rt = ch as RectTransform;
                        sb.AppendLine($"    [{c}] {ch.name} active={ch.gameObject.activeSelf} pos={rt?.anchoredPosition} size={rt?.sizeDelta}");
                    }
                }
                Vector3 pPos = mp.Position;
                for (int i = 0; i < gw.LootItems.Count; i++)
                {
                    var li = gw.LootItems.GetByIndex(i);
                    if (li == null || li.Item == null) continue;
                    float dist = Vector3.Distance(li.transform.position, pPos);
                    if (dist > 3.0f) continue;
                    bool ready = IsFloorLootItemReady(gw, mp, li, pPos, updateMotion: false, out float dSq);
                    bool los = HasLineOfSightToLootItem(gw, mp, li);
                    bool reach = IsFloorItemReachableFromCamera(mp, li);
                    _floorItemMotion.TryGetValue(li.Item.Id, out var mot);
                    sb.AppendLine($"  Loot[{i}] id={li.Item.Id} name='{li.Item.LocalizedShortName()}' dist={dist:0.00}m owner={li.Item.Owner?.GetType().Name} isPlayer={li.Item.Owner == _invController} pickedSet={_pickedUpFloorItemIds.Contains(li.Item.Id)} lastOwner={li.LastOwner?.GetType().Name} mot=({mot.Pos},{mot.StableCount}) los={los} reach={reach} ready={ready}");
                }
            }

            DumpNearby("INITIAL");

            // 1. Find a small item to throw
            Item? testItem = null;
            var equip = _invController.Inventory?.Equipment;
            if (equip != null)
            {
                foreach (var slotId in new[] { EquipmentSlot.Pockets, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack })
                {
                    if (equip.GetSlot(slotId)?.ContainedItem is CompoundItem ci)
                    {
                        foreach (var sub in ci.GetAllItems())
                        {
                            if (sub != null && sub != ci && _invController.CanThrow(sub) && !(sub is CompoundItem))
                            {
                                testItem = sub;
                                break;
                            }
                        }
                    }
                    if (testItem != null) break;
                }
            }

            if (testItem != null)
            {
                string tid = testItem.Id;
                sb.AppendLine($">>> THROWING '{testItem.LocalizedShortName()}' (id={tid})");
                _pickedUpFloorItemIds.Remove(tid);
                _floorItemMotion.Remove(tid);
                _invController.ThrowItem(testItem, false, null);
                RebuildAll();

                for (int step = 1; step <= 8; step++)
                {
                    yield return new WaitForSecondsRealtime(0.20f);
                    DumpNearby($"AFTER_THROW_{step * 0.20f:0.00}s");
                }

                // 2. Pick up a reachable floor item (<= 1.35m) via QuickMove
                EFT.Interactive.LootItem? reachableLi = null;
                for (int i = 0; i < gw.LootItems.Count; i++)
                {
                    var li = gw.LootItems.GetByIndex(i);
                    if (li?.Item == null || li is EFT.Interactive.Corpse || li.Item is InventoryEquipment) continue;
                    if (li.Item.Owner == _invController) continue;
                    if (IsFloorItemReachableFromCamera(mp, li) && !(li.Item is CompoundItem))
                    {
                        reachableLi = li;
                        break;
                    }
                }
                if (reachableLi != null)
                {
                    sb.AppendLine($">>> QUICK_MOVING REACHABLE '{reachableLi.Item.LocalizedShortName()}' (id={reachableLi.Item.Id})");
                    CustomDragState.QuickMove(_invController, reachableLi.Item);
                    yield return new WaitForSecondsRealtime(0.45f);
                    DumpNearby("AFTER_PICKUP");
                }
                else
                {
                    sb.AppendLine(">>> QUICK_MOVING BACK THROWN ITEM");
                    CustomDragState.QuickMove(_invController, testItem);
                    yield return new WaitForSecondsRealtime(0.45f);
                    DumpNearby("AFTER_PICKUP");
                }

                // 3. Test opening a floor CompoundItem (backpack/rig) via CustomInspectWindow
                for (int i = 0; i < gw.LootItems.Count; i++)
                {
                    var li = gw.LootItems.GetByIndex(i);
                    if (li?.Item is CompoundItem floorCont && !(li is EFT.Interactive.Corpse) && !(floorCont is InventoryEquipment) && IsFloorItemReachableFromCamera(mp, li))
                    {
                        CustomInspectWindow.Open(floorCont, transform, _font, _invController);
                        yield return null;
                        var openWin = CustomInspectWindow.GetOpenWindows().FirstOrDefault(w => w != null && w.gameObject.name == $"InspectWin_{floorCont.Id}");
                        sb.AppendLine($">>> INSPECT_FLOOR_CONTAINER '{floorCont.LocalizedShortName()}' opened={(openWin != null)} active={openWin?.gameObject.activeInHierarchy}");
                        if (openWin != null) Destroy(openWin.gameObject);
                        break;
                    }
                }
            }
            else
            {
                sb.AppendLine("NO_DISPOSABLE_ITEM_TO_THROW");
            }

            // 3. Test Mode 2
            string origMode = FastMenuPlugin.FloorVicinityMode.Value;
            FastMenuPlugin.FloorVicinityMode.Value = "Иконки прямо на полу";
            RebuildAll();
            yield return new WaitForSecondsRealtime(0.25f);
            DumpNearby("MODE_2_WORLD_PINS");
            FastMenuPlugin.FloorVicinityMode.Value = origMode;
            RebuildAll();

            string report = sb.ToString();
            System.IO.File.WriteAllText(@"D:\SPT\floor_diag.txt", report);
            FastMenuPlugin.Log.LogInfo(report);
        }

        public static void ClearRevealedFloorItems()
        {
            _revealedFloorItemIds.Clear();
            _pickedUpFloorItemIds.Clear();
        }
        public static Item? FindRootFloorItem(Item? item)
        {
            var cur = item;
            for (int depth = 0; cur != null && depth < 12; depth++)
            {
                if (_activeFloorReachable.ContainsKey(cur.Id))
                    return cur;
                var next = cur.Parent?.Container?.ParentItem;
                if (next == null || ReferenceEquals(next, cur))
                    break;
                cur = next;
            }
            return null;
        }

        private static readonly HashSet<string> _rebuildingFloorLootIds = new();

        public static void MarkFloorDirty()
        {
            if (_instance != null)
            {
                _instance._floorDirty = true;
                _instance._dirty = true;
            }
        }

        public static void RefreshFloorItemVisuals(Item? rootItem)
        {
            if (rootItem == null) return;
            if (!(rootItem is Weapon || rootItem is Headwear || rootItem is Mod)) return;
            CustomDragState.InvalidateItemIcon(rootItem);
            if (_instance != null)
            {
                _instance._floorDirty = true;
                _instance._dirty = true;
                if (_rebuildingFloorLootIds.Add(rootItem.Id))
                    _instance.StartCoroutine(_instance.RebuildFloorLoot3DModelCoroutine(rootItem));
            }
        }

        private System.Collections.IEnumerator RebuildFloorLoot3DModelCoroutine(Item rootItem)
        {
            try
            {
                yield return null;
                CustomDragState.InvalidateItemIcon(rootItem);
                var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
                var mp = gw?.MainPlayer;
                if (gw?.LootItems == null || mp == null) yield break;

                var setupMethod = HarmonyLib.AccessTools.Method(typeof(GameWorld), "SetupItem",
                    new[] { typeof(Item), typeof(IPlayer), typeof(Vector3), typeof(Quaternion) });
                if (setupMethod == null) yield break;

                EFT.Interactive.LootItem? targetLi = null;
                for (int i = 0; i < gw.LootItems.Count; i++)
                {
                    var li = gw.LootItems.GetByIndex(i);
                    if (li != null && li.Item == rootItem)
                    {
                        targetLi = li;
                        break;
                    }
                }
                if (targetLi == null) yield break;

                Vector3 pos = targetLi.transform.position;
                Quaternion rot = targetLi.transform.rotation;
                try
                {
                    gw.DestroyLoot(targetLi);
                    var rebuilt = setupMethod.Invoke(gw, new object[] { rootItem, mp, pos, rot }) as EFT.Interactive.LootItem;
                    if (rebuilt != null)
                    {
                        _pickedUpFloorItemIds.Remove(rootItem.Id);
                        rebuilt.transform.SetPositionAndRotation(pos, rot);
                        var rb = rebuilt.GetComponent<Rigidbody>();
                        if (rb != null)
                        {
                            rb.velocity = Vector3.zero;
                            rb.angularVelocity = Vector3.zero;
                            rb.isKinematic = true;
                            rb.Sleep();
                        }
                        _floorItemMotion[rootItem.Id] = (pos, 10);
                    }
                    _revealedFloorItemIds.Add(rootItem.Id);
                }
                catch (Exception ex)
                {
                    FastMenuPlugin.Log.LogWarning($"[FloorVicinity] RebuildFloorLoot3DModel failed for {rootItem.LocalizedShortName()}: {ex.Message}");
                }
                _floorDirty = true;
                _dirty = true;
            }
            finally
            {
                _rebuildingFloorLootIds.Remove(rootItem.Id);
            }
        }

        private static bool TryGetFloorVicinityReachable(Item? item, out bool reachable)
        {
            reachable = false;
            var cur = item;
            for (int depth = 0; cur != null && depth < 12; depth++)
            {
                if (_activeFloorReachable.TryGetValue(cur.Id, out reachable))
                    return true;
                var next = cur.Parent?.Container?.ParentItem;
                if (next == null || ReferenceEquals(next, cur))
                    break;
                cur = next;
            }
            return false;
        }

        public static bool IsKnownFloorVicinityItem(Item? item) => TryGetFloorVicinityReachable(item, out _);

        public static bool IsReachableFloorVicinityItem(Item? item) => TryGetFloorVicinityReachable(item, out bool ok) && ok;

        public static void ShowFloorVicinity(Player mp)
        {
            if (FastMenuPlugin.GetFloorVicinityMode() == 0 || mp?.InventoryController == null) return;
            SetFloorVicinityMode(true);
            var gpo = mp.GetComponent<GamePlayerOwner>() ?? UnityEngine.Object.FindObjectOfType<GamePlayerOwner>();
            if (gpo != null)
            {
                try { gpo.ShowInventoryScreenLoot(null!, () => { }, false); } catch { }
            }
            if (!IsOpen)
                Show(mp.HealthController, mp.InventoryController, null, mp.QuestController);
        }
        private Vector2? _savedLootPos;
        private Action? _prevRefreshCb;
        private struct InRaidTileMeta
        {
            public GameObject TileGo;
            public int X, Y, W, H, Stack, MagCount, BoundKey;
            public ItemRotation Rot;
            public bool Examined, Unknown, Searching, HasChildren, CheckingMag, CheckedMag;
            public string DurKey;
            public string IconKey;
            public string TagKey;
        }

        private bool _enemyRigOpen;
        private bool _enemyBpOpen;
        private float _nextSearchScanAt;
        private bool _searchScanPending = true;
        private readonly List<(EFT.InventoryLogic.Grid Grid, RectTransform Rt, RectTransform PrevRt, Image PrevImg)> _gridPreviews = new();
        private readonly Dictionary<string, (RectTransform Trt, RectTransform GridRt)> _gridTileById = new();
        private readonly List<(EFT.InventoryLogic.Grid Grid, RectTransform GridRt, Dictionary<string, InRaidTileMeta> Tiles)> _renderedGrids = new();
        private readonly List<(Slot? Slot, string? ItemId, string IconKey, Image? IconImg)> _trackedSlots = new();
        private readonly List<(EBodyPart Part, string Label, Image Fill, TextMeshProUGUI Text)> _liveHpBars = new();
        private readonly List<(Item Item, TextMeshProUGUI Label, string LastText)> _liveItemBadges = new();
        private TextMeshProUGUI? _liveSummaryHpTxt;
        private float _nextHpEffectRefreshAt;
        private float _nextHpLiveTick;

        public static void Show(IHealthController? healthController, InventoryController controller, CompoundItem? lootItem, QuestController? questController = null)
        {
            if (_instance == null)
            {
                CustomInspectWindow.CloseAll();
                CustomMedicineWindow.CloseActive();
                CustomMedicineWindow.CloseActive();
            }
            if (controller == null) return;
            CustomDragState.IsRaidLoadingLocked = false;
            CustomDragState.OnQuickSellToTrader = null;
            var mainPl = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (mainPl != null)
            {
                try { mainPl.SetInventoryOpened(true); } catch { }
            }

            if (_instance != null)
            {
                if (!ReferenceEquals(_instance._invController, controller))
                {
                    _raidFoundItemIds.Clear();
                    _searchElapsedByItemId.Clear();
                    _activeSearchItem = null;
                    _activeSearchContainer = null;
                }
                _instance._healthController = healthController;
                _instance._invController = controller;
                _instance._questController = questController;
                _instance._rootBoxSelect = _instance.gameObject.GetComponent<CustomBoxSelectArea>() ?? _instance.gameObject.AddComponent<CustomBoxSelectArea>();
                _instance._rootBoxSelect.GridRect = _instance.transform as RectTransform;
                _instance._rootBoxSelect.InvController = controller;
                bool lootChanged = !ReferenceEquals(_instance._lootItem, lootItem);
                _instance._lootItem = lootItem;
                _instance._openedFloorInspectId = null;
            _instance._enemyRigOpen = false;
            _instance._enemyBpOpen = false;
                if (lootChanged)
                {
                    _instance._enemyRigOpen = false;
                    _instance._enemyBpOpen = false;
                }
                _instance.AttachSearchController();
                _instance.AttachLootOwnerEvents();
                _instance.StartLootSearchIfNeeded();
                _instance.RebuildAll();
                _instance._openedFrame = Time.frameCount;
                _instance._openedFrame = Time.frameCount;
            _instance.SetPlayerInputBlocked(true);
                return;
            }

            var go = new GameObject("FastMenu_InRaidInventoryHUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;

            var scaler = go.GetComponent<CanvasScaler>();
            FastMenuWidgets.ApplyAdaptiveCanvasScale(scaler);

            _instance = go.AddComponent<InRaidInventoryHUD>();
            _instance._healthController = healthController;
            _instance._invController = controller;
            _instance._questController = questController;
            _instance._rootBoxSelect = go.AddComponent<CustomBoxSelectArea>();
            _instance._rootBoxSelect.GridRect = go.transform as RectTransform;
            _instance._rootBoxSelect.InvController = controller;
            _instance._lootItem = lootItem;
            _instance._enemyRigOpen = false;
            _instance._enemyBpOpen = false;
            _instance._font = FastMenuWidgets.GetTarkovFont();

            _instance._prevRefreshCb = CustomDragState.OnRefreshRequested;
            CustomDragState.OnRefreshRequested = () =>
            {
                if (_instance != null)
                    _instance._dirty = true;
                foreach (var cw in CustomInspectWindow.GetOpenWindows().ToList())
                    cw?.Refresh();
            };
            CustomDragState.OnItemMoved -= NotifyFloorItemPickedUp;
            CustomDragState.OnItemMoved += NotifyFloorItemPickedUp;
            CustomDragState.InvController = controller;

            controller.AddItemEvent += _ => { if (_instance != null) _instance._dirty = true; };
            controller.RemoveItemEvent += _ => { if (_instance != null) _instance._dirty = true; };

            _instance.AttachSearchController();
            _instance.AttachLootOwnerEvents();
            _instance.StartLootSearchIfNeeded();
            _instance.RebuildAll();
            _instance._openedFrame = Time.frameCount;
            _instance.SetPlayerInputBlocked(true);
            InRaidTasksOverlay.SetQuestController(questController);
            InRaidTasksOverlay.Show();
            InRaidQuickSlotsOverlay.Show();
            InRaidMagLoader.EnsureForInventoryEdit();
            InRaidExfilPrompt.EnsureInitializedForRaid();
        }

        private void AttachLootOwnerEvents()
        {
            if (_lootItem?.Owner is IItemOwner owner)
            {
                owner.AddItemEvent += _ => _dirty = true;
                owner.RemoveItemEvent += _ => _dirty = true;
                owner.RefreshItemEvent += _ => _dirty = true;
            }
        }

        private void AttachSearchController()
        {
            if (_searchCtrl != null)
            {
                _searchCtrl.OnItemFound -= OnSearchUpdated;
                _searchCtrl.OnItemSearched -= OnSearchContainerUpdated;
            }
            _searchCtrl = _invController?.SearchController as PlayerSearchController;
            if (_searchCtrl != null)
            {
                _searchCtrl.OnItemFound += OnSearchUpdated;
                _searchCtrl.OnItemSearched += OnSearchContainerUpdated;
            }
            if (_invController != null)
            {
                _invController.OnAmmoLoaded -= OnMagAmmoChanged;
                _invController.OnAmmoUnloaded -= OnMagAmmoChanged;
                _invController.OnMagazineCheck -= OnMagChecked;
                _invController.OnAmmoLoaded += OnMagAmmoChanged;
                _invController.OnAmmoUnloaded += OnMagAmmoChanged;
                _invController.OnMagazineCheck += OnMagChecked;
            }
        }

        private void OnSearchUpdated(Item _) => _dirty = true;
        private void OnSearchContainerUpdated(SearchableItem _)
        {
            if (_activeSearchItem == null || IsItemKnownOrFound(_searchCtrl, _activeSearchItem))
                StartLootSearchIfNeeded();
            _dirty = true;
        }

        private static readonly Dictionary<string, float> _searchElapsedByItemId = new();
        private static readonly HashSet<string> _raidFoundItemIds = new();
        private static Item? _activeSearchItem;
        private static CompoundItem? _activeSearchContainer;
        private static string? _checkingMagId;
        private static Magazine? _checkingMagObj;
        private static InventoryController? _checkingMagCtrl;
        private static float _checkingMagElapsed;
        private static float _checkingMagDuration = 1.8f;

        public static float GetItemElapsedProgress(string? itemId) =>
            !string.IsNullOrEmpty(itemId) && _searchElapsedByItemId.TryGetValue(itemId, out float el) ? el : 0f;

        public static float GetMagCheckProgress(string? magId) =>
            !string.IsNullOrEmpty(magId) && _checkingMagId == magId
                ? Mathf.Min(0.98f, Mathf.Clamp01(_checkingMagElapsed / Mathf.Max(0.2f, _checkingMagDuration)))
                : 0f;

        public static (string? MagId, string? MagName, float Ratio) GetActiveMagCheckHudInfo()
        {
            if (string.IsNullOrEmpty(_checkingMagId)) return (null, null, 0f);
            float ratio = Mathf.Min(0.98f, Mathf.Clamp01(_checkingMagElapsed / Mathf.Max(0.2f, _checkingMagDuration)));
            string name = _checkingMagObj != null ? Loc.ItemShortName(_checkingMagObj) : Loc.Eft("Magazine");
            return (_checkingMagId, name, ratio);
        }

        public static void TickExternalMagazineCheck(float dt)
        {
            if (string.IsNullOrEmpty(_checkingMagId) || IsOpen) return;
            _checkingMagElapsed += dt;
            bool eftDone = _checkingMagObj != null && _checkingMagCtrl != null && _checkingMagCtrl.CheckedMagazine(_checkingMagObj);
            if (eftDone || _checkingMagElapsed >= _checkingMagDuration + 3.0f)
            {
                var doneMag = _checkingMagObj;
                var doneCtrl = _checkingMagCtrl;
                _checkingMagId = null;
                _checkingMagObj = null;
                _checkingMagCtrl = null;
                _checkingMagElapsed = 0f;
                if (doneMag != null && doneCtrl != null && !doneCtrl.CheckedMagazine(doneMag))
                {
                    try { doneCtrl.InventoryCheckMagazine(doneMag, true); } catch { }
                }
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        public static void StartMagazineCheck(InventoryController? ctrl, Magazine? mag)
        {
            if (mag == null || ctrl == null) return;
            _checkingMagId = mag.Id;
            _checkingMagObj = mag;
            _checkingMagCtrl = ctrl;
            _checkingMagElapsed = 0f;
            _checkingMagDuration = Mathf.Max(0.5f, 2.2f * (1f + mag.CheckTimeModifier / 100f));
            if (!ctrl.CheckedMagazine(mag))
            {
                try { ctrl.InventoryCheckMagazine(mag, true); } catch { }
            }
            if (_instance != null) _instance._dirty = true;
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private static bool IsItemKnownOrFound(PlayerSearchController? sc, Item? item)
        {
            if (item == null) return true;
            if (_raidFoundItemIds.Contains(item.Id))
            {
                if (sc != null && item.CurrentAddress != null && !sc.IsItemKnown(item, item.CurrentAddress))
                {
                    try { sc.SetItemAsKnown(item, true); } catch { }
                }
                return true;
            }
            if (sc == null || item.CurrentAddress == null) return true;
            if (sc.IsItemKnown(item, item.CurrentAddress))
            {
                _raidFoundItemIds.Add(item.Id);
                return true;
            }
            return false;
        }

        public static void ResetRaidSearchState()
        {
            _raidFoundItemIds.Clear();
            _searchElapsedByItemId.Clear();
            _activeSearchItem = null;
            _activeSearchContainer = null;
        }

        public static bool IsItemUnknownInRaid(Item? item)
        {
            if (_instance?._searchCtrl == null || item == null || item.CurrentAddress == null) return false;
            return !IsItemKnownOrFound(_instance._searchCtrl, item);
        }

        public static bool IsItemActivelySearching(string? itemId) =>
            !string.IsNullOrEmpty(itemId) && _activeSearchItem != null && _activeSearchItem.Id == itemId;

        public static float GetItemSearchDuration(Item? item)
        {
            if (item == null) return 1.5f;
            float baseTime = item.ExamineTime > 0f ? item.ExamineTime * 1.4f : 1.6f;
            return Mathf.Clamp(baseTime, 1.0f, 3.5f);
        }

        public static void AttachSearchProgressBar(Transform tile, Item item)
        {
            var bar = tile.gameObject.AddComponent<InRaidSearchProgressBar>();
            bar.ItemId = item.Id;
            bar.Duration = GetItemSearchDuration(item);
        }

        public static void EnsureContainerUncovered(CompoundItem? container)
        {
            if (_instance?._searchCtrl == null || container == null) return;
            if (container is SearchableItem si && !_instance._searchCtrl.IsSearched(si))
            {
                try { _instance._searchCtrl.UncoverItem(si); } catch { }
            }
        }

        public static void FocusSearchContainer(CompoundItem? container)
        {
            if (_instance == null || container == null) return;
            EnsureContainerUncovered(container);
            _activeSearchContainer = container;
            var next = _instance.FindFirstUnknownInContainer(container);
            if (next != null && _activeSearchItem?.Id != next.Id)
            {
                _activeSearchItem = next;
                _instance._dirty = true;
            }
        }

        public static void PrioritizeSearchItem(Item? item, CompoundItem? container)
        {
            if (_instance == null || item == null) return;
            if (_activeSearchItem != null && _activeSearchItem.Id == item.Id) return; // Never reset if already searching this item
            if (container != null)
            {
                EnsureContainerUncovered(container);
                _activeSearchContainer = container;
            }
            _activeSearchItem = item;
            _instance._dirty = true;
        }

        private Item? FindFirstUnknownInContainer(CompoundItem? container)
        {
            if (container == null || _searchCtrl == null) return null;
            if (container.Slots != null)
            {
                foreach (var sl in container.Slots)
                {
                    if (sl != null && !sl.Locked && sl.ContainedItem != null &&
                        sl.ContainedItem.CurrentAddress != null &&
                        !IsItemKnownOrFound(_searchCtrl, sl.ContainedItem))
                        return sl.ContainedItem;
                }
            }
            if (container.Grids != null)
            {
                foreach (var g in container.Grids)
                {
                    if (g == null) continue;
                    foreach (var it in g.Items)
                    {
                        if (it != null && it.CurrentAddress != null && !IsItemKnownOrFound(_searchCtrl, it))
                            return it;
                    }
                }
            }
            return null;
        }

        public static void NotifyContainerWindowClosed(CompoundItem? container)
        {
            if (_instance == null || container == null) return;
            if (_instance._lootItem is InventoryEquipment eq)
            {
                if (ReferenceEquals(eq.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem, container))
                    _instance._enemyRigOpen = false;
                if (ReferenceEquals(eq.GetSlot(EquipmentSlot.Backpack)?.ContainedItem, container))
                    _instance._enemyBpOpen = false;
            }
            bool wasActive = ReferenceEquals(_activeSearchContainer, container) ||
                             (_activeSearchItem != null && container.GetAllItems().Any(x => x != null && x.Id == _activeSearchItem.Id));
            if (wasActive)
            {
                _activeSearchContainer = null;
                _activeSearchItem = null;
                _instance.StopAllActiveSearches();
            }
            _instance._searchScanPending = true;
            _instance._dirty = true;
        }

        private bool IsSearchableInCurrentState(CompoundItem? container)
        {
            if (container == null) return false;
            if (_lootItem is InventoryEquipment eq)
            {
                if (ReferenceEquals(eq.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem, container) &&
                    !_enemyRigOpen && !CustomInspectWindow.IsContainerOpen(container.Id))
                    return false;
                if (ReferenceEquals(eq.GetSlot(EquipmentSlot.Backpack)?.ContainedItem, container) &&
                    !_enemyBpOpen && !CustomInspectWindow.IsContainerOpen(container.Id))
                    return false;
            }
            return true;
        }

        private Item? FindNextUnknownItemAny()
        {
            if (_searchCtrl == null) return null;
            if (_activeSearchContainer != null && IsSearchableInCurrentState(_activeSearchContainer))
            {
                var inFocused = FindFirstUnknownInContainer(_activeSearchContainer);
                if (inFocused != null) return inFocused;
            }
            // Also check any open CustomInspectWindows (e.g. enemy Rig, Backpack, ArmorVest)
            foreach (var win in CustomInspectWindow.GetOpenWindows())
            {
                if (win == null) continue;
                var cProp = win.Container;
                if (cProp != null)
                {
                    var found = FindFirstUnknownInContainer(cProp);
                    if (found != null) { EnsureContainerUncovered(cProp); _activeSearchContainer = cProp; return found; }
                }
            }
            if (_lootItem is InventoryEquipment eq)
            {
                foreach (var st in new[] { EquipmentSlot.Pockets, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack })
                {
                    if (st == EquipmentSlot.TacticalVest && !_enemyRigOpen) continue;
                    if (st == EquipmentSlot.Backpack && !_enemyBpOpen) continue;
                    if (eq.GetSlot(st)?.ContainedItem is CompoundItem sub)
                    {
                        var found = FindFirstUnknownInContainer(sub);
                        if (found != null) { EnsureContainerUncovered(sub); _activeSearchContainer = sub; return found; }
                    }
                }
            }
            else if (_lootItem != null)
            {
                var found = FindFirstUnknownInContainer(_lootItem);
                if (found != null) { EnsureContainerUncovered(_lootItem); _activeSearchContainer = _lootItem; return found; }
            }
            if (_lootItem == null)
            {
                var playerEq = _invController?.Inventory?.Equipment;
                if (playerEq != null)
                {
                    foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Backpack, EquipmentSlot.Pockets })
                    {
                        if (playerEq.GetSlot(st)?.ContainedItem is CompoundItem sub)
                        {
                            var found = FindFirstUnknownInContainer(sub);
                            if (found != null) { EnsureContainerUncovered(sub); _activeSearchContainer = sub; return found; }
                        }
                    }
                }
            }
            return null;
        }

        private void StopAllActiveSearches()
        {
            if (_searchCtrl?.SearchOperations == null) return;
            foreach (var op in _searchCtrl.SearchOperations.ToList())
            {
                if (op != null)
                {
                    try { _searchCtrl.StopSearchOperation(op); } catch { }
                }
            }
        }

        private void OpenEnemyContainerAndSearch(EquipmentSlot slotType, SearchableItem? target)
        {
            if (slotType == EquipmentSlot.TacticalVest) _enemyRigOpen = true;
            else if (slotType == EquipmentSlot.Backpack) _enemyBpOpen = true;
            if (target != null)
            {
                FocusSearchContainer(target);
                string? posKey = slotType == EquipmentSlot.TacticalVest
                    ? "FastMenu_InRaid_EnemyRig"
                    : (slotType == EquipmentSlot.Backpack ? "FastMenu_InRaid_EnemyBackpack" : null);
                if (!string.IsNullOrEmpty(posKey) && !PlayerPrefs.HasKey($"{posKey}_X"))
                {
                    // Place enemy rig/backpack directly to the left of the right-hand enemy column (center-anchored 1920x1080)
                    float defX = 450f;
                    float defY = slotType == EquipmentSlot.TacticalVest ? 280f : -160f;
                    PlayerPrefs.SetFloat($"{posKey}_X", defX);
                    PlayerPrefs.SetFloat($"{posKey}_Y", defY);
                    PlayerPrefs.Save();
                }
                CustomInspectWindow.Open(target, transform, _font, _invController, posKey);
            }
        }

        private void StartLootSearchIfNeeded()
        {
            if (_searchCtrl == null) return;
            StopAllActiveSearches();
            if (_lootItem is SearchableItem si)
            {
                FocusSearchContainer(si);
            }
            else if (_lootItem is InventoryEquipment eq)
            {
                foreach (var st in new[] { EquipmentSlot.Pockets, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack })
                {
                    if (st == EquipmentSlot.TacticalVest && !_enemyRigOpen) continue;
                    if (st == EquipmentSlot.Backpack && !_enemyBpOpen) continue;
                    if (eq.GetSlot(st)?.ContainedItem is CompoundItem sub && FindFirstUnknownInContainer(sub) != null)
                    {
                        FocusSearchContainer(sub);
                        return;
                    }
                }
            }
            if (_activeSearchItem == null)
            {
                _activeSearchItem = FindNextUnknownItemAny();
            }
        }

        public static void CleanupAllRaidOverlays()
        {
            CloseHUD();
            InRaidTasksOverlay.Hide();
            InRaidQuickSlotsOverlay.Hide();
            InRaidExfilPrompt.ResetState();
            InRaidGrenadeSelectorHUD.ResetState();
            InRaidMagSelectorHUD.ResetState();
            InRaidMagLoader.StopLoading();
            InRaidMinimalHud.HideAllForPostRaid();
            InRaidPauseOverlay.HideIfOpen();
            FastMenuColorGradeHelper.ApplyToAll3DCameras();
        }

        private void ShowResetHudConfirmPopup()
        {
            var old = transform.Find("ResetRaidHudConfirmPopup");
            if (old != null) Destroy(old.gameObject);

            var modal = FastMenuWidgets.CreatePanel("ResetRaidHudConfirmPopup", transform,
                Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.62f), Color.clear);
            var box = FastMenuWidgets.CreatePanel("Box", modal.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.065f, 0.98f), FastMenuWidgets.TextGold);
            var brt = box.GetComponent<RectTransform>();
            brt.sizeDelta = new Vector2(400f, 136f);

            var msg = FastMenuWidgets.CreateText(box.transform, _font,
                Loc.T("Сбросить положение, размер и шрифт всех окон и панелей на стандартные?",
                      "Reset position, size, and font of all windows and panels to defaults?"),
                12f, new Vector2(0.06f, 0.42f), new Vector2(0.94f, 0.90f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
            msg.enableWordWrapping = true;

            var yesBtn = FastMenuWidgets.CreateButton(box.transform, _font,
                Loc.Eft("Yes"), 12f, FastMenuWidgets.BtnDanger, Color.white, () =>
                {
                    Destroy(modal);
                    ResetAllRaidLayoutToDefaults();
                });
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.12f, 0.12f);
            yrt.anchorMax = new Vector2(0.46f, 0.36f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(box.transform, _font,
                Loc.Eft("No"), 12f, FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => Destroy(modal));
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.54f, 0.12f);
            nrt.anchorMax = new Vector2(0.88f, 0.36f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private void ResetAllRaidLayoutToDefaults()
        {
            // Clear tracked windows first so SaveSubWindowPositions() inside RebuildAll() doesn't write old coords back
            _subWindowRts.Clear();
            _lootPanelGo = null;
            _savedSubPositions.Clear();
            _savedLootPos = null;

            foreach (var winId in new[] { "Gear", "Weapons", "Pockets", "SpecialSlots", "Secured", "Rig", "Backpack", "EnemyGear", "EnemyWeapons", "EnemyPockets", "Loot", "FloorVicinity" })
            {
                PlayerPrefs.DeleteKey($"FastMenu_InRaid_{winId}_X");
                PlayerPrefs.DeleteKey($"FastMenu_InRaid_{winId}_Y");
                PlayerPrefs.DeleteKey($"FastMenu_InRaidLock_{winId}");
            }
            foreach (var pk in new[] { "FastMenu_InRaid_EnemyRig", "FastMenu_InRaid_EnemyBackpack" })
            {
                PlayerPrefs.DeleteKey($"{pk}_X");
                PlayerPrefs.DeleteKey($"{pk}_Y");
            }

            foreach (var key in new[] { "Tasks", "HpHud", "Stamina", "QuickSlots", "MagLoad", "FireMode", "ActionPrompt" })
            {
                PlayerPrefs.DeleteKey($"FastMenu_{key}_X");
                PlayerPrefs.DeleteKey($"FastMenu_{key}_Y");
                PlayerPrefs.DeleteKey($"FastMenu_{key}_W");
                PlayerPrefs.DeleteKey($"FastMenu_{key}_H");
                PlayerPrefs.DeleteKey($"FastMenu_{key}_Font");
                PlayerPrefs.DeleteKey($"FastMenu_InRaidLock_{key}");
            }
            PlayerPrefs.DeleteKey("FastMenu_InRaidTasksRight");
            PlayerPrefs.DeleteKey("FastMenu_ShowInRaidTasks");
            PlayerPrefs.DeleteKey("FastMenu_ShowInRaidQuickBar");
            PlayerPrefs.DeleteKey("FastMenu_AlwaysLimbHud");
            PlayerPrefs.DeleteKey("FastMenu_InRaidHideLocks");
            PlayerPrefs.Save();

            if (_lootItem is InventoryEquipment curEnemy)
            {
                _autoOpenedEnemyId = null;
                foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Backpack })
                {
                    if (curEnemy.GetSlot(st)?.ContainedItem is SearchableItem si && CustomInspectWindow.IsContainerOpen(si.Id))
                    {
                        var existing = transform.Find($"InspectWin_{si.Id}") as RectTransform;
                        if (existing != null)
                        {
                            float defX = 450f;
                            float defY = st == EquipmentSlot.TacticalVest ? 280f : -160f;
                            string pk = st == EquipmentSlot.TacticalVest ? "FastMenu_InRaid_EnemyRig" : "FastMenu_InRaid_EnemyBackpack";
                            existing.anchoredPosition = new Vector2(defX, defY);
                            CustomWindowDragHeader.ClampToScreen(existing);
                            PlayerPrefs.SetFloat($"{pk}_X", existing.anchoredPosition.x);
                            PlayerPrefs.SetFloat($"{pk}_Y", existing.anchoredPosition.y);
                        }
                    }
                }
                PlayerPrefs.Save();
            }

            InRaidTasksOverlay.Hide();
            InRaidTasksOverlay.Show();
            InRaidQuickSlotsOverlay.Hide();
            InRaidQuickSlotsOverlay.Show();
            InRaidMinimalHud.ResetInstanceForLayout();
            InRaidMagLoader.ResetInstanceForLayout();
            RebuildAll();
        }

        public static void CloseHUD()
        {
            if (_instance == null) return;
            _instance._floorSearchQueue.Clear();
            _instance._floorSearchElapsed = 0f;
            LastClosedTime = Time.unscaledTime;
            LastClosedFrame = Time.frameCount;
            _instance.SaveSubWindowPositions();
            foreach (var kv in _instance._savedSubPositions)
            {
                PlayerPrefs.SetFloat($"FastMenu_InRaid_{kv.Key}_X", kv.Value.x);
                PlayerPrefs.SetFloat($"FastMenu_InRaid_{kv.Key}_Y", kv.Value.y);
            }
            PlayerPrefs.Save();
            _instance.gameObject.SetActive(false);
            CustomDragState.EndDrag();
            FastMenuWidgets.CloseContextMenu();
            FastMenuWidgets.HideTooltip();
            InRaidExfilPrompt.OnHudClosed();
            _instance.SetPlayerInputBlocked(false);

            var player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (player != null)
            {
                try { player.SetInventoryOpened(false); } catch { }
            }
            if (_screenController != null)
            {
                try { _screenController.CloseScreenForced(); } catch { }
                _screenController = null;
            }
            GamePlayerOwner.IgnoreInputWithKeepResetLook = false;
            try { GamePlayerOwner.SetIgnoreInput(false); } catch { }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            CustomDragState.OnRefreshRequested = _instance._prevRefreshCb;
            Destroy(_instance.gameObject);
            _instance = null;
        }

        private void SetPlayerInputBlocked(bool blocked)
        {
            GamePlayerOwner.IgnoreInputWithKeepResetLook = blocked;
            try { GamePlayerOwner.SetIgnoreInput(blocked); } catch { }
            Cursor.lockState = blocked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = blocked;
        }

        private void OnDestroy()
        {
            if (_searchCtrl != null)
            {
                _searchCtrl.OnItemFound -= OnSearchUpdated;
                _searchCtrl.OnItemSearched -= OnSearchContainerUpdated;
            }
            if (_invController != null)
            {
                _invController.OnAmmoLoaded -= OnMagAmmoChanged;
                _invController.OnAmmoUnloaded -= OnMagAmmoChanged;
                _invController.OnMagazineCheck -= OnMagChecked;
            }
            GamePlayerOwner.IgnoreInputWithKeepResetLook = false;
            if (_instance == this) _instance = null;
        }

        private void OnMagAmmoChanged(int _) => _dirty = true;
        private void OnMagChecked()
        {
            _checkingMagId = null;
            _checkingMagObj = null;
            _checkingMagCtrl = null;
            _checkingMagElapsed = 0f;
            _dirty = true;
        }

        private void Update()
        {
            if (_lastScreenW == 0)
            {
                _lastScreenW = Screen.width;
                _lastScreenH = Screen.height;
                _lastFullScreenMode = Screen.fullScreenMode;
            }
            else if (Screen.width != _lastScreenW || Screen.height != _lastScreenH || Screen.fullScreenMode != _lastFullScreenMode)
            {
                _lastScreenW = Screen.width;
                _lastScreenH = Screen.height;
                _lastFullScreenMode = Screen.fullScreenMode;
                _pendingLayoutRefreshFrames = 2;
            }
            if (_pendingLayoutRefreshFrames > 0)
            {
                _pendingLayoutRefreshFrames--;
                if (_pendingLayoutRefreshFrames == 0)
                {
                    Canvas.ForceUpdateCanvases();
                    _dirty = true;
                    CustomInspectWindow.RefreshAllOpen();
                }
            }

            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var mp = gw?.MainPlayer;
            if (mp == null || mp.HealthController == null || !mp.HealthController.IsAlive)
            {
                CloseHUD();
                InRaidTasksOverlay.Hide();
                InRaidQuickSlotsOverlay.Hide();
                InRaidExfilPrompt.ResetState();
                return;
            }

            if (Time.frameCount > _openedFrame && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab)))
            {
                if (Input.GetKeyDown(KeyCode.Escape) && CustomTradersView.IsQuantityPopupOpen)
                {
                    CustomTradersView.CloseQuantityPopup();
                    return;
                }
                CustomBoxSelectArea.CleanupBox();
                CloseHUD();
                return;
            }
            CustomBoxSelectArea.TickActiveBoxSelection();

            if (Time.frameCount > _openedFrame && Input.GetKeyDown(KeyCode.N) && _invController != null)
            {
                var sel = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
                if (sel == null || sel.GetComponent<TMP_InputField>() == null)
                {
                    var headItem = mp.Inventory?.Equipment?.GetSlot(EquipmentSlot.Headwear)?.ContainedItem;
                    if (headItem != null)
                    {
                        var tog = headItem.GetItemComponent<TogglableComponent>() ??
                            (headItem is CompoundItem hci
                                ? hci.GetAllItems().Select(c => c?.GetItemComponent<TogglableComponent>()).FirstOrDefault(t => t != null)
                                : null);
                        if (tog != null)
                        {
                            var togRes = tog.Set(!tog.On, true, false);
                            if (togRes.Succeeded)
                            {
                                _ = CustomDragState.RunToggleOrFoldAndRefreshAsync(headItem, _invController.TryRunNetworkTransaction(togRes, null), null);
                            }
                        }
                    }
                }
            }

            if (Time.frameCount > _openedFrame &&
                FastMenuPlugin.GetFloorVicinityMode() != 0 &&
                Input.GetKeyDown(FastMenuPlugin.FloorVicinityKey.Value))
            {
                var esKey = UnityEngine.EventSystems.EventSystem.current;
                var selObj = esKey != null ? esKey.currentSelectedGameObject : null;
                if (selObj == null || selObj.GetComponent<TMP_InputField>() == null)
                {
                    if (_floorVicinityMode)
                    {
                        SetFloorVicinityMode(false);
                        if (_floorVicinityGo != null) Destroy(_floorVicinityGo);
                        _floorVicinityGo = null;
                        _subWindowRts.Remove("FloorVicinity");
                        _floorSearchQueue.Clear();
                        _dirty = true;
                    }
                    else
                    {
                        SetFloorVicinityMode(true);
                        _dirty = true;
                    }
                }
            }

            TickFloorVicinitySearch();
            UpdateFloorWorldPins();
            if (_floorRefreshAfterThrowAt > 0f && Time.unscaledTime >= _floorRefreshAfterThrowAt)
            {
                _floorRefreshAfterThrowAt = 0f;
                if (_floorVicinityMode) _dirty = true;
            }
            if (_floorVicinityMode && FastMenuPlugin.GetFloorVicinityMode() != 0 && Time.unscaledTime >= _nextFloorSigScanAt)
            {
                _nextFloorSigScanAt = Time.unscaledTime + 0.12f;
                bool modeMismatch = (FastMenuPlugin.GetFloorVicinityMode() == 2 && (_floorVicinityGo == null || _floorVicinityGo.name != "InRaidFloorWorldOverlay")) ||
                                    (FastMenuPlugin.GetFloorVicinityMode() == 1 && (_floorVicinityGo == null || _floorVicinityGo.name != "InRaidWin_FloorVicinity"));
                if (modeMismatch)
                {
                    _floorDirty = true;
                    _dirty = true;
                }
                else
                {
                    int sig = ComputeNearbyFloorSignature(gw, mp);
                    if (sig != _lastFloorSig)
                    {
                        _floorDirty = true;
                        _dirty = true;
                    }
                }
            }

            if (Input.GetKeyDown(KeyCode.F))
            {
                var esF = UnityEngine.EventSystems.EventSystem.current;
                var selGoF = esF != null ? esF.currentSelectedGameObject : null;
                if (selGoF == null || selGoF.GetComponent<TMP_InputField>() == null)
                    FastMenuWidgets.HandleSellHotkeyF();
            }

            var targetBindItem = CustomDragState.HoveredItem ?? CustomDragState.DraggedItem;
            var es = UnityEngine.EventSystems.EventSystem.current;
            var selGo = es != null ? es.currentSelectedGameObject : null;
            if (targetBindItem != null && _invController != null &&
                (selGo == null || selGo.GetComponent<TMP_InputField>() == null))
            {
                EBoundItem? bindKey = null;
                if (CustomQuickSlotsBar.IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot4, KeyCode.Alpha4, KeyCode.Keypad4)) bindKey = EBoundItem.Item4;
                else if (CustomQuickSlotsBar.IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot5, KeyCode.Alpha5, KeyCode.Keypad5)) bindKey = EBoundItem.Item5;
                else if (CustomQuickSlotsBar.IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot6, KeyCode.Alpha6, KeyCode.Keypad6)) bindKey = EBoundItem.Item6;
                else if (CustomQuickSlotsBar.IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot7, KeyCode.Alpha7, KeyCode.Keypad7)) bindKey = EBoundItem.Item7;
                else if (CustomQuickSlotsBar.IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot8, KeyCode.Alpha8, KeyCode.Keypad8)) bindKey = EBoundItem.Item8;
                else if (CustomQuickSlotsBar.IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot9, KeyCode.Alpha9, KeyCode.Keypad9)) bindKey = EBoundItem.Item9;
                else if (CustomQuickSlotsBar.IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot0, KeyCode.Alpha0, KeyCode.Keypad0)) bindKey = EBoundItem.Item10;

                if (bindKey.HasValue && _invController.IsAtBindablePlace(targetBindItem))
                {
                    var bound = _invController.Inventory?.FastAccess?.BoundItems;
                    if (bound != null)
                    {
                        if (bound.ContainsKey(bindKey.Value))
                            try { _invController.UnbindItem(bindKey.Value, null); } catch { }
                        foreach (var kv in bound.ToList())
                        {
                            if (kv.Key != bindKey.Value && kv.Value?.Id == targetBindItem.Id)
                                try { _invController.UnbindItem(kv.Key, null); } catch { }
                        }
                    }
                    var bres = BindResult.Run(_invController, targetBindItem, bindKey.Value, true);
                    if (bres.Succeeded)
                    {
                        CustomQuickSlotsBar.RememberBind(bindKey.Value, targetBindItem);
                        _ = _invController.TryRunNetworkTransaction(bres, _ =>
                        {
                            if (this != null && gameObject != null)
                                _dirty = true;
                            CustomDragState.OnRefreshRequested?.Invoke();
                        });
                        RebuildAll();
                        CustomDragState.OnRefreshRequested?.Invoke();
                    }
                }
            }

            // Advance active per-item search
            if (_searchCtrl != null)
            {
                if (_activeSearchItem == null || _activeSearchItem.CurrentAddress == null ||
                    IsItemKnownOrFound(_searchCtrl, _activeSearchItem))
                {
                    if (_searchScanPending || Time.unscaledTime >= _nextSearchScanAt)
                    {
                        _searchScanPending = false;
                        _nextSearchScanAt = Time.unscaledTime + 0.4f;
                        _activeSearchItem = FindNextUnknownItemAny();
                        if (_activeSearchItem != null) _dirty = true;
                    }
                }
                else
                {
                    float prev = _searchElapsedByItemId.TryGetValue(_activeSearchItem.Id, out float pe) ? pe : 0f;
                    float next = prev + Time.unscaledDeltaTime;
                    _searchElapsedByItemId[_activeSearchItem.Id] = next;
                    float dur = GetItemSearchDuration(_activeSearchItem);
                    if (next >= dur)
                    {
                        var finished = _activeSearchItem;
                        _searchElapsedByItemId.Remove(finished.Id);
                        _raidFoundItemIds.Add(finished.Id);
                        var parentSearch = finished.Parent?.Container?.ParentItem as SearchableItem;
                        if (parentSearch != null)
                        {
                            try { _searchCtrl.UncoverItem(parentSearch); } catch { }
                        }
                        try { _searchCtrl.SetItemAsKnown(finished, true); } catch { }
                        if (parentSearch != null && !_searchCtrl.ContainsUnknownItems(parentSearch))
                        {
                            try { _searchCtrl.SetItemAsSearched(parentSearch); } catch { }
                        }
                        _activeSearchItem = FindNextUnknownItemAny();
                        _dirty = true;
                    }
                }
            }

            if (!string.IsNullOrEmpty(_checkingMagId))
            {
                _checkingMagElapsed += Time.unscaledDeltaTime;
                var chkCtrl = _checkingMagCtrl ?? _invController;
                bool eftDone = _checkingMagObj != null && chkCtrl != null && chkCtrl.CheckedMagazine(_checkingMagObj);
                if (eftDone || _checkingMagElapsed >= _checkingMagDuration + 3.0f)
                {
                    var doneMag = _checkingMagObj;
                    _checkingMagId = null;
                    _checkingMagObj = null;
                    _checkingMagCtrl = null;
                    _checkingMagElapsed = 0f;
                    if (doneMag != null && chkCtrl != null && !chkCtrl.CheckedMagazine(doneMag))
                    {
                        try { chkCtrl.InventoryCheckMagazine(doneMag, true); } catch { }
                    }
                    _dirty = true;
                    CustomDragState.OnRefreshRequested?.Invoke();
                }
            }

            if (_healthController != null && Time.unscaledTime >= _nextHpLiveTick)
            {
                _nextHpLiveTick = Time.unscaledTime + 0.08f;
                RefreshLiveHpBars();
            }

            if (_dirty && !CustomWindowDragHeader.IsAnyWindowDragging && CustomDragState.DraggedItem == null)
            {
                _dirty = false;
                bool needFloor = _floorDirty;
                _floorDirty = false;
                if (!TryDifferentialRefresh())
                    RebuildAll();
                else if (needFloor)
                    RefreshFloorVicinityPanelOnly();
            }
            else if (_floorDirty && !CustomWindowDragHeader.IsAnyWindowDragging && CustomDragState.DraggedItem == null)
            {
                _floorDirty = false;
                RefreshFloorVicinityPanelOnly();
            }

            bool isDraggingItem = CustomDragState.DraggedItem != null;
            bool backdropHit = (isDraggingItem || (FastMenuPlugin.EnableMultiSelectAndSwap.Value && HideAllLockButtons))
                && (isDraggingItem || !InRaidTasksOverlay.IsPointerOverInteractiveZone(Input.mousePosition));
            if (_groundDropImg != null && _groundDropImg.raycastTarget != backdropHit)
                _groundDropImg.raycastTarget = backdropHit;

            if (!HideAllLockButtons && CustomDragState.DraggedItem == null)
            {
                if (Input.GetMouseButtonDown(0))
                    _lmbDownPos = Input.mousePosition;
                else if (Input.GetMouseButtonUp(0) && Vector2.Distance(_lmbDownPos, Input.mousePosition) <= 6f)
                {
                    var evSys = UnityEngine.EventSystems.EventSystem.current;
                    var sel = evSys != null ? evSys.currentSelectedGameObject : null;
                    bool hitInteractiveControl = sel != null && (
                        sel.GetComponent<Button>() != null ||
                        sel.GetComponent<TMP_InputField>() != null ||
                        sel.GetComponent<TasksResizeHandle>() != null);
                    if (!hitInteractiveControl)
                        CycleWindowUnderCursor(Input.mousePosition);
                }
            }

            CustomDragState.UpdateGhost();

            var dragged = CustomDragState.DraggedItem;
            foreach (var (grid, rt, prevRt, prevImg) in _gridPreviews)
            {
                if (rt == null || prevRt == null) continue;
                if (dragged == null ||
                    !FastMenuWidgets.IsPointerOverGridOrDescendant(rt) ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, Input.mousePosition, null, out var lp) ||
                    lp.x < 0 || lp.x > grid.GridWidth * SubCell || lp.y > 0 || -lp.y > grid.GridHeight * SubCell)
                {
                    if (prevRt.gameObject.activeSelf) prevRt.gameObject.SetActive(false);
                    continue;
                }

                var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, SubCell, grid.GridWidth, grid.GridHeight, dragged, CustomDragState.DragRotation);
                var sz = dragged.CalculateCellSize();
                int w = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
                int h = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;
                var addr = grid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                bool valid = _invController != null && CustomDragState.TryMove(_invController, dragged, addr, simulate: true);
                if (!valid)
                {
                    int cellX = Mathf.Clamp(Mathf.FloorToInt(lp.x / SubCell), 0, Math.Max(0, grid.GridWidth - 1));
                    int cellY = Mathf.Clamp(Mathf.FloorToInt(-lp.y / SubCell), 0, Math.Max(0, grid.GridHeight - 1));
                    var hitItem = grid.GetItemAt(new LocationInGrid(cellX, cellY, ItemRotation.Horizontal));
                    if (hitItem != null && hitItem != dragged)
                    {
                        if (dragged is Ammo da && hitItem is Magazine hm && FastMenuWidgets.CanLoadAmmoIntoMag(hm, da))
                            valid = true;
                        else if (dragged is Ammo dwa && hitItem is Weapon hw && CustomDragState.CanAcceptDrop(dwa, hw))
                            valid = true;
                        else if (dragged is Magazine && hitItem is Weapon)
                            valid = true;
                        else if (dragged.StringTemplateId == hitItem.StringTemplateId && hitItem.StackObjectsCount < hitItem.StackMaxSize)
                            valid = true;
                    }
                }

                prevRt.gameObject.SetActive(true);
                prevRt.SetAsLastSibling();
                prevRt.anchoredPosition = new Vector2(tx * SubCell, -ty * SubCell);
                prevRt.sizeDelta = new Vector2(w * SubCell, h * SubCell);
                prevImg.color = valid ? new Color(0.18f, 0.72f, 0.25f, 0.35f) : new Color(0.82f, 0.18f, 0.18f, 0.35f);
            }
        }

        private readonly Dictionary<string, RectTransform> _subWindowRts = new();
        private readonly Dictionary<string, Vector2> _savedSubPositions = new();
        private string? _openedFloorInspectId;

        private static bool IsFloorGearContainer(CompoundItem item) =>
            item is EFT.InventoryLogic.Vest
            || item is EFT.InventoryLogic.Backpack
            || item is EFT.InventoryLogic.Armor
            || item is EFT.InventoryLogic.ArmoredEquipment
            || item is EFT.InventoryLogic.Headwear
            || item is EFT.InventoryLogic.Weapon
            || item is EFT.InventoryLogic.MobContainer
            || item is EFT.InventoryLogic.LockableContainer;

        private void SaveSubWindowPositions()
        {
            foreach (var kv in _subWindowRts)
            {
                if (kv.Value == null) continue;
                _savedSubPositions[kv.Key] = kv.Value.anchoredPosition;
                PlayerPrefs.SetFloat($"FastMenu_InRaid_{kv.Key}_X", kv.Value.anchoredPosition.x);
                PlayerPrefs.SetFloat($"FastMenu_InRaid_{kv.Key}_Y", kv.Value.anchoredPosition.y);
            }
            if (_lootPanelGo != null) _savedLootPos = _lootPanelGo.GetComponent<RectTransform>().anchoredPosition;
            PlayerPrefs.Save();
        }

        private bool ThrowSingleItemToFloor(InventoryController invCtrl, Item it, Action<IResult>? onDone = null, bool rebuildFloorVisuals = true)
        {
            if (invCtrl == null || it == null) return false;
            if (_activeFloorReachable.ContainsKey(it.Id)) return false;
            if (CustomDragState.IsWeaponModItemBlockedToRemoveInRaid(invCtrl, it)) return false;

            if (it.Owner == invCtrl && invCtrl.CanThrow(it))
            {
                _pickedUpFloorItemIds.Remove(it.Id);
                _floorItemMotion.Remove(it.Id);
                invCtrl.ThrowItem(it, false, onDone != null ? new Comfort.Common.Callback(r => onDone(r)) : null);
                return true;
            }

            if (it.Owner != invCtrl)
            {
                var floorParent = FindRootFloorItem(it);
                var ownerCtrl = (it.Owner as ItemController) ?? invCtrl;
                var rem = ItemManipulator.Remove(it, ownerCtrl, true);
                if (rem.Succeeded)
                {
                    _pickedUpFloorItemIds.Remove(it.Id);
                    _floorItemMotion.Remove(it.Id);
                    _ = ownerCtrl.TryRunNetworkTransaction(rem, res =>
                    {
                        if (res.Succeed)
                        {
                            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
                            var mp = gw?.MainPlayer;
                            if (gw != null && mp != null)
                            {
                                try
                                {
                                    var throwMethod = HarmonyLib.AccessTools.Method(typeof(GameWorld), "ThrowItem",
                                        new[] { typeof(Item), typeof(IPlayer), typeof(Vector3?) });
                                    throwMethod?.Invoke(gw, new object?[] { it, mp, null });
                                }
                                catch { }
                            }
                            if (rebuildFloorVisuals && floorParent != null && floorParent != it)
                                RefreshFloorItemVisuals(floorParent);
                            if (this != null)
                            {
                                _nextFloorSigScanAt = Time.unscaledTime + 0.12f;
                                _floorDirty = true;
                                _dirty = true;
                            }
                        }
                        onDone?.Invoke(res);
                    });
                    return true;
                }
            }
            return false;
        }

        private async void ThrowItemsSequentiallyAsync(InventoryController invCtrl, List<Item> items)
        {
            if (invCtrl == null || items == null || items.Count == 0) return;

            var itemSet = new HashSet<Item>(items);
            var filtered = new List<Item>(items.Count);
            foreach (var it in items)
            {
                if (it == null) continue;
                bool hasSelectedAncestor = false;
                foreach (var other in itemSet)
                {
                    if (other != null && other != it && it.IsChildOf(other))
                    {
                        hasSelectedAncestor = true;
                        break;
                    }
                }
                if (!hasSelectedAncestor) filtered.Add(it);
            }

            var affectedFloorParents = new HashSet<Item>();
            foreach (var it in filtered)
            {
                if (this == null || !gameObject.activeInHierarchy || invCtrl == null) break;
                if (_activeFloorReachable.ContainsKey(it.Id)) continue;
                if (CustomDragState.IsWeaponModItemBlockedToRemoveInRaid(invCtrl, it))
                    continue;

                var floorParent = FindRootFloorItem(it);
                var tcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
                try
                {
                    if (!ThrowSingleItemToFloor(invCtrl, it, r =>
                    {
                        if (r != null && r.Succeed && floorParent != null && floorParent != it)
                            affectedFloorParents.Add(floorParent);
                        tcs.TrySetResult(true);
                    }, rebuildFloorVisuals: false))
                        tcs.TrySetResult(false);
                }
                catch
                {
                    tcs.TrySetResult(false);
                }
                await System.Threading.Tasks.Task.WhenAny(tcs.Task, System.Threading.Tasks.Task.Delay(1200));
                await System.Threading.Tasks.Task.Yield();
            }

            foreach (var fp in affectedFloorParents)
                RefreshFloorItemVisuals(fp);

            CustomDragState.ClearSelection();
            if (this != null && gameObject.activeInHierarchy)
            {
                if (_floorVicinityMode) _floorRefreshAfterThrowAt = Time.unscaledTime + 0.22f;
                RebuildAll();
            }
        }

        private void RebuildAll()
        {
            _dirty = false;
            if (CustomDragState.DraggedItem != null && !Input.GetMouseButton(0))
                CustomDragState.EndDrag();
            SaveSubWindowPositions();

            var preservedOverlays = new List<Transform>();
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child.GetComponent<CustomInspectWindow>() != null ||
                    child.name == "ItemTooltip" ||
                    child.name == "TransitTransferWindow" ||
                    child.name == "ItemContextMenu" ||
                    child.name.StartsWith("Fullscreen3D_", StringComparison.Ordinal) ||
                    child.name.StartsWith("FullscreenChar3D_", StringComparison.Ordinal))
                {
                    preservedOverlays.Add(child);
                    continue;
                }
                Destroy(child.gameObject);
            }
            _gridPreviews.Clear();
            _gridTileById.Clear();
            _renderedGrids.Clear();
            _trackedSlots.Clear();
            _floorSearchQueue.Clear();
            _floorWorldPins.Clear();
            _activeFloorReachable.Clear();
            _floorSearchElapsed = 0f;
            _floorVicinityGo = null;
            _liveHpBars.Clear();
            _liveItemBadges.Clear();
            _liveSummaryHpTxt = null;
            _subWindowRts.Clear();
            _subWindowCanvasGroups.Clear();

            var groundDrop = FastMenuWidgets.CreateRect("GroundDropBackdrop", transform, Vector2.zero, Vector2.one, Color.clear);
            _groundDropImg = groundDrop.GetComponent<Image>();
            if (_groundDropImg != null) _groundDropImg.raycastTarget = CustomDragState.DraggedItem != null || (FastMenuPlugin.EnableMultiSelectAndSwap.Value && HideAllLockButtons);
            groundDrop.AddComponent<CustomDropZone>().OnDropAction = ped =>
            {
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null || _invController == null) return;
                if (dragged is EFT.InventoryLogic.Meds && InRaidMinimalHud.TryDropMedOnLimbAtScreenPos(ped.position))
                    return;

                bool isGroup = FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1;
                var groupSnapshot = isGroup ? CustomDragState.DraggedGroup.Where(i => i != null).ToList() : null;
                CustomDragState.EndDrag();

                if (groupSnapshot != null && groupSnapshot.Count > 1)
                {
                    var throwable = groupSnapshot
                        .Where(i => i != null && !_activeFloorReachable.ContainsKey(i.Id))
                        .ToList();
                    if (throwable.Count > 0)
                        ThrowItemsSequentiallyAsync(_invController, throwable);
                }
                else if (!_activeFloorReachable.ContainsKey(dragged.Id) &&
                         ThrowSingleItemToFloor(_invController, dragged))
                {
                    if (_floorVicinityMode) _nextFloorSigScanAt = Time.unscaledTime + 0.12f;
                    RebuildAll();
                }
            };

            BuildPlayerBottomPanel();

            var playerEquip = _invController?.Inventory?.Equipment;
            if (_lootItem == null && playerEquip != null && _searchCtrl != null && _activeSearchItem == null)
            {
                foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack })
                {
                    if (playerEquip.GetSlot(st)?.ContainedItem is SearchableItem eqSi && FindFirstUnknownInContainer(eqSi) != null)
                    {
                        FocusSearchContainer(eqSi);
                        break;
                    }
                }
            }

            if (_lootItem != null)
            {
                if (_lootItem is InventoryEquipment enemyEquip)
                    BuildEnemyLootPanel(enemyEquip);
                else if (IsFloorGearContainer(_lootItem))
                {
                    if (_openedFloorInspectId != _lootItem.Id)
                    {
                        _openedFloorInspectId = _lootItem.Id;
                        CustomInspectWindow.Open(_lootItem, transform, _font, _invController, "FloorLootInspect");
                    }
                }
                else
                    BuildContainerLootPanel(_lootItem);
            }

            if (_floorVicinityMode && FastMenuPlugin.GetFloorVicinityMode() != 0)
            {
                BuildFloorVicinityPanel();
                if (_floorVicinityGo != null) _floorVicinityGo.transform.SetAsLastSibling();
            }
            foreach (var ov in preservedOverlays)
            {
                if (ov != null)
                {
                    ov.SetAsLastSibling();
                    var cw = ov.GetComponent<CustomInspectWindow>();
                    if (cw != null) cw.Refresh();
                }
            }
            InRaidExfilPrompt.RefreshTransitWindowIfOpen();
            _dirty = false;
        }

        private static string GetItemIconSignature(Item? it)
        {
            if (it is not CompoundItem comp) return "";
            var foldComp = it.GetItemComponent<FoldableComponent>();
            string foldTag = foldComp != null && foldComp.Folded ? ":F" : "";
            bool hasTogOn = comp.GetAllItems().Any(c => c != null && c.GetItemComponent<TogglableComponent>()?.On == true);
            string togTag = hasTogOn ? ":T" : "";
            return $"{it.StringTemplateId}{foldTag}{togTag}:{string.Join(",", comp.GetAllItems().Where(c => c != null && c != it).Select(c => c.StringTemplateId).OrderBy(s => s))}";
        }

        private InRaidTileMeta BuildInRaidTileMeta(Item it, LocationInGrid loc, GameObject tileGo)
        {
            bool unknown = _searchCtrl != null && it.CurrentAddress != null && !IsItemKnownOrFound(_searchCtrl, it);
            bool examined = _invController == null || _invController.Examined(it);
            string durKey = "";
            if (!unknown && examined)
            {
                if (FastMenuWidgets.TryGetEffectiveDurability(it, out float dc, out float dm))
                    durKey = $"{dc:0}/{dm:0}";
                else
                    durKey = FastMenuWidgets.GetItemBottomRightBadge(_invController, it)?.Text ?? "";
            }
            var csz = it.CalculateCellSize();
            int cw = loc.r == ItemRotation.Horizontal ? csz.X : csz.Y;
            int ch = loc.r == ItemRotation.Horizontal ? csz.Y : csz.X;
            return new InRaidTileMeta
            {
                TileGo = tileGo,
                X = loc.x,
                Y = loc.y,
                W = cw,
                H = ch,
                Rot = loc.r,
                Stack = it.StackObjectsCount,
                Examined = examined,
                Unknown = unknown,
                Searching = unknown && IsItemActivelySearching(it.Id),
                HasChildren = it is CompoundItem ci && ci.Grids != null && ci.Grids.Any(g => g != null && g.Items.Any()),
                MagCount = it is Magazine mg ? mg.Count : -1,
                BoundKey = GetQuickSlotBoundNum(_invController, it),
                CheckingMag = _checkingMagId == it.Id,
                CheckedMag = it is Magazine mgc && _invController != null && _invController.CheckedMagazine(mgc),
                DurKey = durKey,
                IconKey = GetItemIconSignature(it),
                TagKey = ItemTagSupport.GetItemTagKey(it)
            };
        }

        private static int GetQuickSlotBoundNum(InventoryController? invCtrl, Item? it)
        {
            var bound = invCtrl?.Inventory?.FastAccess?.BoundItems;
            if (bound == null || it == null) return 0;
            foreach (var kv in bound)
            {
                if (kv.Value != null && kv.Value.Id == it.Id)
                    return (int)kv.Key;
            }
            return 0;
        }

        private bool TryDifferentialRefresh()
        {
            if (_renderedGrids.Count == 0) return false;

            for (int i = 0; i < _trackedSlots.Count; i++)
            {
                var (slot, prevId, prevIconKey, prevIconImg) = _trackedSlots[i];
                string curId = slot?.ContainedItem?.Id ?? "";
                if (curId != (prevId ?? ""))
                    return false;
                if (!string.IsNullOrEmpty(curId) && prevIconImg != null && slot?.ContainedItem != null)
                {
                    string curIconKey = GetItemIconSignature(slot.ContainedItem);
                    if (curIconKey != prevIconKey)
                    {
                        CustomDragState.BindItemIcon(prevIconImg, slot.ContainedItem);
                        _trackedSlots[i] = (slot, prevId, curIconKey, prevIconImg);
                    }
                }
            }

            foreach (var (grid, grt, tiles) in _renderedGrids)
            {
                if (grid == null || grt == null) return false;

                var currentIds = new HashSet<string>();
                foreach (var kv in grid.ItemCollection)
                {
                    if (kv.Key != null) currentIds.Add(kv.Key.Id);
                }

                var toRemove = new List<string>();
                foreach (var kv in tiles)
                {
                    if (!currentIds.Contains(kv.Key))
                        toRemove.Add(kv.Key);
                }
                foreach (var rid in toRemove)
                {
                    if (tiles.TryGetValue(rid, out var rm) && rm.TileGo != null)
                    {
                        rm.TileGo.SetActive(false);
                        Destroy(rm.TileGo);
                    }
                    tiles.Remove(rid);
                    _gridTileById.Remove(rid);
                }

                foreach (var kv in grid.ItemCollection)
                {
                    var it = kv.Key;
                    var loc = kv.Value;
                    if (it == null || loc == null) continue;

                    var meta = BuildInRaidTileMeta(it, loc, null!);
                    if (tiles.TryGetValue(it.Id, out var prev) && prev.TileGo != null)
                    {
                        bool contentSame = prev.Stack == meta.Stack &&
                                           prev.Examined == meta.Examined &&
                                           prev.Unknown == meta.Unknown &&
                                           prev.Searching == meta.Searching &&
                                           prev.HasChildren == meta.HasChildren &&
                                           prev.MagCount == meta.MagCount &&
                                           prev.BoundKey == meta.BoundKey &&
                                           prev.CheckingMag == meta.CheckingMag &&
                                           prev.CheckedMag == meta.CheckedMag &&
                                           prev.DurKey == meta.DurKey &&
                                           prev.TagKey == meta.TagKey;
                        if (contentSame && prev.X == meta.X && prev.Y == meta.Y && prev.Rot == meta.Rot && prev.W == meta.W && prev.H == meta.H)
                        {
                            if (prev.IconKey != meta.IconKey && !meta.Unknown)
                            {
                                var iconImgOnly = prev.TileGo.transform.Find("Icon")?.GetComponent<Image>();
                                if (iconImgOnly != null) CustomDragState.BindItemIcon(iconImgOnly, it);
                                meta.TileGo = prev.TileGo;
                                tiles[it.Id] = meta;
                            }
                            continue;
                        }

                        if (contentSame && !meta.Unknown)
                        {
                            var trt = prev.TileGo.GetComponent<RectTransform>();
                            if (trt != null)
                            {
                                var sz = it.CalculateCellSize();
                                int cw = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
                                int ch = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;
                                trt.anchoredPosition = new Vector2(loc.x * SubCell, -loc.y * SubCell);
                                trt.sizeDelta = new Vector2(cw * SubCell, ch * SubCell);
                                var iconChild = trt.Find("Icon")?.GetComponent<RectTransform>();
                                if (iconChild != null)
                                {
                                    FastMenuWidgets.ApplyIconRotation(iconChild, loc.r, cw, ch, SubCell);
                                    if (prev.IconKey != meta.IconKey)
                                    {
                                        var icImg = iconChild.GetComponent<Image>();
                                        if (icImg != null) CustomDragState.BindItemIcon(icImg, it);
                                    }
                                }
                                var dragComp = trt.GetComponent<CustomDraggableItem>();
                                if (dragComp != null) dragComp.Rotation = loc.r;
                                meta.TileGo = prev.TileGo;
                                tiles[it.Id] = meta;
                                continue;
                            }
                        }

                        prev.TileGo.SetActive(false);
                        Destroy(prev.TileGo);
                        tiles.Remove(it.Id);
                        _gridTileById.Remove(it.Id);
                    }

                    SpawnGridItemTile(grid, grt, it, loc, tiles);
                }
            }

            foreach (var cw in CustomInspectWindow.GetOpenWindows().ToList())
                cw?.Refresh();
            RefreshLiveHpBars();
            InRaidExfilPrompt.RefreshTransitWindowIfOpen();
            _dirty = false;
            return true;
        }

        public static bool HideAllLockButtons
        {
            get => PlayerPrefs.GetInt("FastMenu_InRaidHideLocks", 1) == 1;
            set
            {
                PlayerPrefs.SetInt("FastMenu_InRaidHideLocks", value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        private readonly List<GameObject> _subLockButtons = new();
        private readonly List<CanvasGroup> _subWindowCanvasGroups = new();
        private Vector2 _lmbDownPos;
        private Vector2 _lastCyclePos;
        private int _cycleIdx;

        private void RefreshAllLockButtonsVisibility()
        {
            bool hide = HideAllLockButtons;
            for (int i = _subLockButtons.Count - 1; i >= 0; i--)
            {
                if (_subLockButtons[i] == null) { _subLockButtons.RemoveAt(i); continue; }
                _subLockButtons[i].SetActive(!hide);
            }
            for (int i = _subWindowCanvasGroups.Count - 1; i >= 0; i--)
            {
                if (_subWindowCanvasGroups[i] == null) { _subWindowCanvasGroups.RemoveAt(i); continue; }
                _subWindowCanvasGroups[i].alpha = hide ? 1f : 0.38f;
            }
            if (hide)
                InRaidOverlayEditFrame.RestoreAllSortingOrders();
            InRaidOverlayEditFrame.RefreshAll();
        }

        private void CycleWindowUnderCursor(Vector2 screenPos)
        {
            var candidates = new List<(RectTransform Rt, InRaidOverlayEditFrame? Overlay)>();
            foreach (var kv in _subWindowRts)
            {
                if (kv.Value != null && kv.Value.gameObject.activeInHierarchy &&
                    RectTransformUtility.RectangleContainsScreenPoint(kv.Value, screenPos, null))
                {
                    candidates.Add((kv.Value, null));
                }
            }
            foreach (var ov in InRaidOverlayEditFrame.GetAllActiveUnderPoint(screenPos))
                candidates.Add((ov.RootRt, ov));

            if (candidates.Count == 0) return;

            // Stable ordering by instance ID so cycling is deterministic
            candidates.Sort((a, b) => a.Rt.GetInstanceID().CompareTo(b.Rt.GetInstanceID()));

            if (candidates.Count == 1)
                _cycleIdx = 0;
            else if (Vector2.Distance(screenPos, _lastCyclePos) <= 14f)
                _cycleIdx = (_cycleIdx + 1) % candidates.Count;
            else
                _cycleIdx = 0;
            _lastCyclePos = screenPos;

            var chosen = candidates[_cycleIdx];
            InRaidOverlayEditFrame.RestoreAllSortingOrders();
            if (chosen.Overlay != null)
            {
                chosen.Overlay.BringToFrontInEditMode();
            }
            else
            {
                chosen.Rt.SetAsLastSibling();
            }
        }

        private RectTransform CreateInRaidSubWindow(string winId, string title, Vector2 defaultPos, float w, float h, bool includeControls)
        {
            var panel = FastMenuWidgets.CreatePanel($"InRaidWin_{winId}", transform,
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Color(0.04f, 0.045f, 0.05f, 0.92f), FastMenuWidgets.BorderOlive);
            var prt = panel.GetComponent<RectTransform>();
            prt.pivot = new Vector2(0f, 0f);
            if (!_savedSubPositions.TryGetValue(winId, out var pos))
            {
                if (PlayerPrefs.HasKey($"FastMenu_InRaid_{winId}_X"))
                    pos = new Vector2(PlayerPrefs.GetFloat($"FastMenu_InRaid_{winId}_X"), PlayerPrefs.GetFloat($"FastMenu_InRaid_{winId}_Y"));
                else
                    pos = defaultPos;
            }
            prt.anchoredPosition = pos;
            prt.sizeDelta = new Vector2(w, h + 28f);
            CustomWindowDragHeader.ClampToScreen(prt);
            _subWindowRts[winId] = prt;
            var cg = panel.GetComponent<CanvasGroup>() ?? panel.AddComponent<CanvasGroup>();
            cg.alpha = HideAllLockButtons ? 1f : 0.38f;
            _subWindowCanvasGroups.Add(cg);
            panel.AddComponent<BringWindowToFrontOnDown>().TargetWindow = prt;

            var header = FastMenuWidgets.CreatePanel("Header", panel.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.08f, 0.085f, 0.095f, 0.96f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -24f);
            hrt.offsetMax = Vector2.zero;
            string lockKey = $"FastMenu_InRaidLock_{winId}";
            bool isLocked = PlayerPrefs.GetInt(lockKey, 0) == 1;
            var dh = header.AddComponent<CustomWindowDragHeader>();
            dh.TargetWindow = prt;
            dh.IsLocked = isLocked;
            dh.OnDragEnded = SaveSubWindowPositions;

            FastMenuWidgets.CreateText(header.transform, _font, title, 12f,
                new Vector2(0.02f, 0f), new Vector2(includeControls ? 0.28f : 0.86f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            float lockRightOffset = includeControls ? -27f : -3f;
            Color lockBtnLockedCol = new Color(0.05f, 0.055f, 0.06f, 0.98f);
            Color lockBtnUnlockedCol = FastMenuWidgets.BtnDanger;
            TextMeshProUGUI? lockTxt = null;
            Image? lockBg = null;
            var lockBtn = FastMenuWidgets.CreateButton(header.transform, _font, isLocked ? "🔒" : "🔓", 12f,
                isLocked ? lockBtnLockedCol : lockBtnUnlockedCol,
                isLocked ? FastMenuWidgets.TextGold : Color.white, () =>
                {
                    bool next = !dh.IsLocked;
                    dh.IsLocked = next;
                    PlayerPrefs.SetInt(lockKey, next ? 1 : 0);
                    PlayerPrefs.Save();
                    if (lockTxt != null)
                    {
                        lockTxt.text = next ? "🔒" : "🔓";
                        lockTxt.color = next ? FastMenuWidgets.TextGold : Color.white;
                    }
                    if (lockBg != null)
                        lockBg.color = next ? lockBtnLockedCol : lockBtnUnlockedCol;
                });
            lockTxt = lockBtn.GetComponentInChildren<TextMeshProUGUI>();
            lockBg = lockBtn.GetComponent<Image>();
            var lrt = lockBtn.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(1f, 0.1f);
            lrt.anchorMax = new Vector2(1f, 0.9f);
            lrt.pivot = new Vector2(1f, 0.5f);
            lrt.offsetMin = new Vector2(lockRightOffset - 22f, 0f);
            lrt.offsetMax = new Vector2(lockRightOffset, 0f);
            _subLockButtons.Add(lockBtn.gameObject);
            if (HideAllLockButtons) lockBtn.gameObject.SetActive(false);

            if (includeControls)
            {
                var char3dBtn = FastMenuWidgets.CreateButton(header.transform, _font,
                    "3D", 9.5f, FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
                        if (mp?.Profile == null || _invController == null) return;
                        var root = transform.root != null ? transform.root : transform;
                        var existing = root.Find($"FullscreenChar3D_{mp.Profile.Id}");
                        if (existing != null)
                        {
                            Destroy(existing.gameObject);
                            return;
                        }
                        FastMenuWidgetsHelper.OpenFullscreenCharacter3D(mp.Profile, _invController, transform, _font, transparentBg: true);
                    });
                var c3drt = char3dBtn.GetComponent<RectTransform>();
                c3drt.anchorMin = new Vector2(1f, 0.1f);
                c3drt.anchorMax = new Vector2(1f, 0.9f);
                c3drt.pivot = new Vector2(1f, 0.5f);
                c3drt.offsetMin = new Vector2(-237f, 0f);
                c3drt.offsetMax = new Vector2(-208f, 0f);

                var quickToggleBtn = FastMenuWidgets.CreateButton(header.transform, _font,
                    Loc.T("ОБД", "QSL"), 9.5f, FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        bool next = !InRaidQuickSlotsOverlay.IsUserVisible;
                        InRaidQuickSlotsOverlay.SetUserVisible(next);
                    });
                var qtrt = quickToggleBtn.GetComponent<RectTransform>();
                qtrt.anchorMin = new Vector2(1f, 0.1f);
                qtrt.anchorMax = new Vector2(1f, 0.9f);
                qtrt.pivot = new Vector2(1f, 0.5f);
                qtrt.offsetMin = new Vector2(-202f, 0f);
                qtrt.offsetMax = new Vector2(-170f, 0f);

                var staminaToggleBtn = FastMenuWidgets.CreateButton(header.transform, _font,
                    Loc.T("ВЫН", "STM"), 9.5f, FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        InRaidMinimalHud.ShowStaminaHud = !InRaidMinimalHud.ShowStaminaHud;
                    });
                var strt = staminaToggleBtn.GetComponent<RectTransform>();
                strt.anchorMin = new Vector2(1f, 0.1f);
                strt.anchorMax = new Vector2(1f, 0.9f);
                strt.pivot = new Vector2(1f, 0.5f);
                strt.offsetMin = new Vector2(-167f, 0f);
                strt.offsetMax = new Vector2(-135f, 0f);

                var tasksToggleBtn = FastMenuWidgets.CreateButton(header.transform, _font,
                    Loc.Eft("TASKS"), 9.5f, FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                    {
                        bool next = !InRaidTasksOverlay.IsUserVisible;
                        InRaidTasksOverlay.SetUserVisible(next);
                    });
                var ttrt = tasksToggleBtn.GetComponent<RectTransform>();
                ttrt.anchorMin = new Vector2(1f, 0.1f);
                ttrt.anchorMax = new Vector2(1f, 0.9f);
                ttrt.pivot = new Vector2(1f, 0.5f);
                ttrt.offsetMin = new Vector2(-132f, 0f);
                ttrt.offsetMax = new Vector2(-78f, 0f);

                TextMeshProUGUI? hideLockTxt = null;
                Image? hideLockBg = null;
                bool hlInit = HideAllLockButtons;
                var hideLocksBtn = FastMenuWidgets.CreateButton(header.transform, _font,
                    Loc.T("БЛК", "LCK"), 8f,
                    hlInit ? FastMenuWidgets.BtnDanger : FastMenuWidgets.BtnNormal,
                    hlInit ? FastMenuWidgets.TextBeige : FastMenuWidgets.TextGold, () =>
                    {
                        bool next = !HideAllLockButtons;
                        HideAllLockButtons = next;
                        if (hideLockTxt != null)
                            hideLockTxt.color = next ? FastMenuWidgets.TextBeige : FastMenuWidgets.TextGold;
                        if (hideLockBg != null)
                            hideLockBg.color = next ? FastMenuWidgets.BtnDanger : FastMenuWidgets.BtnNormal;
                        RefreshAllLockButtonsVisibility();
                    });
                hideLockTxt = hideLocksBtn.GetComponentInChildren<TextMeshProUGUI>();
                hideLockBg = hideLocksBtn.GetComponent<Image>();
                var hlrt = hideLocksBtn.GetComponent<RectTransform>();
                hlrt.anchorMin = new Vector2(1f, 0.1f);
                hlrt.anchorMax = new Vector2(1f, 0.9f);
                hlrt.pivot = new Vector2(1f, 0.5f);
                hlrt.offsetMin = new Vector2(-75f, 0f);
                hlrt.offsetMax = new Vector2(-52f, 0f);
                var rClick = hideLocksBtn.gameObject.AddComponent<InRaidRightClickTrigger>();
                rClick.OnRightClick = ShowResetHudConfirmPopup;

                var closeBtn = FastMenuWidgets.CreateButton(header.transform, _font, "X", 12f,
                    FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, CloseHUD);
                var crt = closeBtn.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(1f, 0.1f);
                crt.anchorMax = new Vector2(1f, 0.9f);
                crt.pivot = new Vector2(1f, 0.5f);
                crt.offsetMin = new Vector2(-24f, 0f);
                crt.offsetMax = new Vector2(-3f, 0f);
            }

            var body = FastMenuWidgets.CreateRect("Body", panel.transform, Vector2.zero, Vector2.one, Color.clear);
            var brt = body.GetComponent<RectTransform>();
            brt.offsetMin = new Vector2(6f, 6f);
            brt.offsetMax = new Vector2(-6f, -26f);
            return brt;
        }

        private void BuildPlayerBottomPanel()
        {
            var equip = _invController?.Inventory?.Equipment;
            if (equip == null) return;

            var rig = equip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem as CompoundItem;
            var bp = equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem;
            var sec = equip.GetSlot(EquipmentSlot.SecuredContainer)?.ContainedItem as CompoundItem;
            var pockets = equip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem;

            var rigPacked = FastMenuWidgets.PackContainerGrids(rig, SubCell, 380f, 4f, out float rigW, out float rigH);
            var bpPacked = FastMenuWidgets.PackContainerGrids(bp, SubCell, 380f, 4f, out float bpW, out float bpH);
            var secPacked = FastMenuWidgets.PackContainerGrids(sec, SubCell, 240f, 4f, out float secW, out float secH);
            var bpSlotsCount = FastMenuWidgets.IsBackpackGunSlotModInstalled ? (bp?.Slots?.Count(s => s != null && !s.Locked) ?? 0) : 0;
            bool bpSlotUnderEquip = bpSlotsCount == 1 && bpH >= 156f;
            float bpSlotW = bpSlotUnderEquip ? 100f : 72f;
            float bpSlotH = bpSlotUnderEquip ? Math.Min(186f, Math.Max(130f, bpH - 104f)) : 148f;
            float bpSlotsW = (!bpSlotUnderEquip && bpSlotsCount > 0) ? (bpSlotsCount * (bpSlotW + 4f) + 4f) : 0f;

            float pocketsW, pocketsH;
            ComputePocketsBounds(pockets, includeSpecialSlots: true, out pocketsW, out pocketsH);

            float gearW = 336f;
            float gearH = InRaidMinimalHud.ShowAlwaysLimbHud ? 218f : 292f;
            float weapY = -(pocketsH + 8f);
            float weapW = Math.Max(302f, pocketsW) + 12f;
            float weapH = (pocketsH + 8f + 200f) + 4f;
            float secWinW = Math.Max(104f, secW) + 12f;
            float secWinH = (secH > 0f ? 24f + secH : 24f) + 4f;
            float rigWinW = Math.Max(124f, (rigW > 0f ? 106f + rigW : 96f) + 12f);
            float rigWinH = Math.Max(100f, 4f + rigH) + 4f;
            float bpWinW = Math.Max(124f, (bpW > 0f ? 106f + bpW + bpSlotsW : 96f + bpSlotsW) + 12f);
            float bpMinH = bpSlotsCount > 0 ? (bpSlotUnderEquip ? (104f + bpSlotH) : bpSlotH) : 0f;
            float bpWinH = Math.Max(100f, 4f + Math.Max(bpH, bpMinH)) + 4f;

            float leftX = 12f;
            float gap = 8f;
            float curY = InRaidMinimalHud.ShowAlwaysLimbHud ? 980f : 1070f;

            // 1. Gear + HP (top-left, under HP HUD when enabled)
            float gearY = curY - (gearH + 28f);
            var gearBody = CreateInRaidSubWindow("Gear", Loc.Eft("INVENTORY", "ИНВЕНТАРЬ", "INVENTORY"), new Vector2(leftX, gearY), gearW, gearH, includeControls: true);
            _playerBodyRt = gearBody;
            BuildGearBlock(gearBody, equip, 0f, showHp: true);
            curY = gearY - gap;

            // 2. Separate Weapons, Pockets, and Special Slots windows (stacked vertically down the left edge)
            float onlyPocketsW = 0f, onlyPocketsH = SubCell;
            if (pockets?.Grids != null)
            {
                foreach (var g in pockets.Grids)
                {
                    if (onlyPocketsW > 0f) onlyPocketsW += 4f;
                    onlyPocketsW += g.GridWidth * SubCell;
                    onlyPocketsH = Math.Max(onlyPocketsH, g.GridHeight * SubCell);
                }
            }
            float pockWinW = Math.Max(120f, onlyPocketsW) + 12f;
            float pockWinH = onlyPocketsH + 8f;

            int specCount = pockets?.Slots?.Length ?? 0;
            float specWinW = Math.Max(100f, specCount > 0 ? specCount * (SubCell + 4f) - 4f : SubCell) + 12f;
            float specWinH = SubCell + 8f;

            float onlyWeapW = 314f;
            float onlyWeapH = 208f;

            float weapWinY = curY - (onlyWeapH + 28f);
            var weapBody = CreateInRaidSubWindow("Weapons", Loc.T("ОРУЖИЕ", "WEAPONS"), new Vector2(leftX, weapWinY), onlyWeapW, onlyWeapH, includeControls: false);
            CreateEquipSlot(weapBody, equip, Loc.Eft("ON SLING", "НА РЕМНЕ", "ON SLING"), EquipmentSlot.FirstPrimaryWeapon, 0f, -4f, 4, 2);
            CreateEquipSlot(weapBody, equip, Loc.Eft("HOLSTER", "КОБУРА", "HOLSTER"), EquipmentSlot.Holster, 206f, -4f, 2, 2);
            CreateEquipSlot(weapBody, equip, Loc.Eft("ON BACK", "НА СПИНЕ", "ON BACK"), EquipmentSlot.SecondPrimaryWeapon, 0f, -108f, 4, 2);
            CreateEquipSlot(weapBody, equip, Loc.Eft("SCABBARD", "НОЖНЫ", "SCABBARD"), EquipmentSlot.Scabbard, 206f, -108f, 2, 2);
            curY = weapWinY - gap;

            float pockY = curY - (pockWinH + 28f);
            var pockBody = CreateInRaidSubWindow("Pockets", Loc.Eft("POCKETS", "КАРМАНЫ", "POCKETS"), new Vector2(leftX, pockY), pockWinW, pockWinH, includeControls: false);
            HideSubWindowBackdrop(pockBody);
            BuildPocketsOnlyBlock(pockBody, pockets, 0f, -4f);
            curY = pockY - gap;

            if (specCount > 0)
            {
                float specY = curY - (specWinH + 28f);
                var specBody = CreateInRaidSubWindow("SpecialSlots", Loc.T("СПЕЦСЛОТЫ", "SPECIAL SLOTS"), new Vector2(leftX, specY), specWinW, specWinH, includeControls: false);
                BuildSpecialSlotsBlock(specBody, pockets, 0f, -4f);
                curY = specY - gap;
            }

            // 3. Secured Container (below Special Slots, hidden when playing as Scav)
            var mainPlayer = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            bool isScav = mainPlayer != null && mainPlayer.Side == EPlayerSide.Savage;
            if (!isScav)
            {
                string secTitle = Loc.Eft("POUCH", "ПОДСУМОК", "POUCH");
                float secY = Math.Max(10f, curY - (secWinH + 28f));
                var secBody = CreateInRaidSubWindow("Secured", secTitle, new Vector2(leftX, secY), secWinW, secWinH, includeControls: false);
                BuildContainerBlock(secBody, equip, secTitle, EquipmentSlot.SecuredContainer, secPacked, 0f);
            }

            // 4. Tactical Vest (second column from left, top-aligned)
            float rigColX = leftX + gearW + gap;
            float rigY = Math.Max(10f, 1070f - (rigWinH + 28f));
            string rigTitle = Loc.Eft("TACTICAL RIG", "РАЗГРУЗКА", "TACTICAL RIG");
            var rigBody = CreateInRaidSubWindow("Rig", rigTitle, new Vector2(rigColX, rigY), rigWinW, rigWinH, includeControls: false);
            if (rig != null && ModularInventoryLayout.IsModularContainer(rig))
                HideSubWindowBackdrop(rigBody);
            BuildContainerBlock(rigBody, equip, rigTitle, EquipmentSlot.TacticalVest, rigPacked, 0f);

            // 5. Backpack (directly below Tactical Vest)
            float bpY = Math.Max(10f, rigY - gap - (bpWinH + 28f));
            string bpTitle = Loc.Eft("BACKPACK", "РЮКЗАК", "BACKPACK");
            var bpBody = CreateInRaidSubWindow("Backpack", bpTitle, new Vector2(rigColX, bpY), bpWinW, bpWinH, includeControls: false);
            if (bp != null && ModularInventoryLayout.IsModularContainer(bp))
                HideSubWindowBackdrop(bpBody);
            BuildContainerBlock(bpBody, equip, bpTitle, EquipmentSlot.Backpack, bpPacked, 0f);
        }

        private void BuildContainerLootPanel(CompoundItem loot)
        {
            var packed = FastMenuWidgets.PackContainerGrids(loot, SubCell, 520f, 4f, out float pw, out float ph);
            var bpSlots = (FastMenuWidgets.IsBackpackGunSlotModInstalled && loot is Backpack && loot.Slots != null)
                ? loot.Slots.Where(s => s != null && !s.Locked).ToList()
                : null;
            float slotsW = (bpSlots != null && bpSlots.Count > 0) ? (bpSlots.Count * (72f + 4f) + 6f) : 0f;
            float winW = Math.Clamp(Math.Max(160f, pw + slotsW) + 20f, 180f, 700f);
            float winH = Math.Clamp(Math.Max(48f, Math.Max(ph, slotsW > 0f ? 148f : 0f)) + 40f, 88f, 520f);

            _lootPanelGo = FastMenuWidgets.CreatePanel("InRaidContainerLoot", transform,
                Vector2.zero, Vector2.zero,
                new Color(0.04f, 0.045f, 0.05f, 0.92f), FastMenuWidgets.BorderOlive);
            var lrt = _lootPanelGo.GetComponent<RectTransform>();
            lrt.pivot = Vector2.zero;
            lrt.sizeDelta = new Vector2(winW, winH);
            if (_savedLootPos.HasValue)
                lrt.anchoredPosition = _savedLootPos.Value;
            else if (PlayerPrefs.HasKey("FastMenu_InRaid_Loot_X"))
                lrt.anchoredPosition = new Vector2(PlayerPrefs.GetFloat("FastMenu_InRaid_Loot_X"), PlayerPrefs.GetFloat("FastMenu_InRaid_Loot_Y"));
            else
                lrt.anchoredPosition = new Vector2(1920f - winW - 12f, 1080f - winH - 10f);

            var header = FastMenuWidgets.CreatePanel("Header", _lootPanelGo.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.08f, 0.085f, 0.095f, 0.96f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -26f);
            hrt.offsetMax = Vector2.zero;
            var ldh = header.AddComponent<CustomWindowDragHeader>();
            ldh.TargetWindow = lrt;
            ldh.OnDragEnded = () =>
            {
                if (lrt == null) return;
                _savedLootPos = lrt.anchoredPosition;
                PlayerPrefs.SetFloat("FastMenu_InRaid_Loot_X", lrt.anchoredPosition.x);
                PlayerPrefs.SetFloat("FastMenu_InRaid_Loot_Y", lrt.anchoredPosition.y);
                PlayerPrefs.Save();
            };
            _lootPanelGo.AddComponent<BringWindowToFrontOnDown>().TargetWindow = lrt;

            FastMenuWidgets.CreateText(header.transform, _font, loot.LocalizedName(), 12f,
                new Vector2(0.03f, 0f), new Vector2(0.86f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () =>
                {
                    _lootItem = null;
                    if (_lootPanelGo != null) Destroy(_lootPanelGo);
                });
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(1f, 0.1f);
            crt.anchorMax = new Vector2(1f, 0.9f);
            crt.pivot = new Vector2(1f, 0.5f);
            crt.offsetMin = new Vector2(-28f, 0f);
            crt.offsetMax = new Vector2(-4f, 0f);

            var host = FastMenuWidgets.CreateRect("LootGridHost", _lootPanelGo.transform, Vector2.zero, Vector2.one, Color.clear);
            var hgrt = host.GetComponent<RectTransform>();
            hgrt.offsetMin = new Vector2(10f, 8f);
            hgrt.offsetMax = new Vector2(-10f, -32f);

            foreach (var (grid, gx, gy, gw, gh) in packed)
                RenderSubGrid(grid, hgrt, new Vector2(gx, -gy), gw, gh);
            if (bpSlots != null && bpSlots.Count > 0)
            {
                float sx = pw > 0f ? pw + 6f : 0f;
                foreach (var bpSlot in bpSlots)
                {
                    RenderContainerAttachmentSlot(hgrt, bpSlot, sx, 0f, 72f, 148f, loot);
                    sx += 76f;
                }
            }
        }

        private const string PrefAutoOpenEnemyContainers = "FastMenu_AutoOpenEnemyContainers";
        private static bool AutoOpenEnemyContainers
        {
            get => PlayerPrefs.GetInt(PrefAutoOpenEnemyContainers, 0) != 0;
            set
            {
                PlayerPrefs.SetInt(PrefAutoOpenEnemyContainers, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }
        private string? _autoOpenedEnemyId;

        private void BuildEnemyLootPanel(InventoryEquipment enemyEquip)
        {
            var pockets = enemyEquip.GetSlot(EquipmentSlot.Pockets)?.ContainedItem as CompoundItem;

            ComputePocketsBounds(pockets, includeSpecialSlots: false, out float pocketsW, out float pocketsH);
            float gearW = 336f;
            float gearH = 314f;
            float weapY = -(pocketsH + 8f);
            float weapW = Math.Max(302f, pocketsW) + 12f;
            float weapH = (pocketsH + 8f + 200f) + 4f;

            float gap = 8f;
            float enemyGearX = 1920f - gearW - 12f;
            float enemyGearY = 1080f - (gearH + 28f) - 10f;
            float enemyWeapX = 1920f - weapW - 12f;
            float enemyWeapY = enemyGearY - (weapH + 28f) - gap;

            // 1. Enemy Gear + clickable Rig & Backpack slots (top-right corner)
            var enemyGearBody = CreateInRaidSubWindow("EnemyGear", $"{Loc.Eft("GEAR", "СНАРЯЖЕНИЕ", "GEAR")} <color=#E05050>({Loc.T("ВРАГ", "ENEMY")})</color>", new Vector2(enemyGearX, enemyGearY), gearW, gearH, includeControls: false);
            var enemyGearHeader = enemyGearBody.parent?.Find("Header");
            if (enemyGearHeader != null)
            {
                bool autoOn = AutoOpenEnemyContainers;
                Image? autoBg = null;
                TextMeshProUGUI? autoTxt = null;
                var autoBtn = FastMenuWidgets.CreateButton(enemyGearHeader, _font,
                    Loc.T("АВТО", "AUTO"), 10f,
                    autoOn ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    autoOn ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim, () =>
                    {
                        bool next = !AutoOpenEnemyContainers;
                        AutoOpenEnemyContainers = next;
                        if (autoBg != null) autoBg.color = next ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                        if (autoTxt != null) autoTxt.color = next ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim;
                        if (next && _lootItem is InventoryEquipment curEnemy)
                        {
                            if (curEnemy.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem is SearchableItem rigSi)
                                OpenEnemyContainerAndSearch(EquipmentSlot.TacticalVest, rigSi);
                            if (curEnemy.GetSlot(EquipmentSlot.Backpack)?.ContainedItem is SearchableItem bpSi)
                                OpenEnemyContainerAndSearch(EquipmentSlot.Backpack, bpSi);
                        }
                    });
                autoBg = autoBtn.GetComponent<Image>();
                autoTxt = autoBtn.GetComponentInChildren<TextMeshProUGUI>();
                var abRt = autoBtn.GetComponent<RectTransform>();
                abRt.anchorMin = new Vector2(1f, 0.1f);
                abRt.anchorMax = new Vector2(1f, 0.9f);
                abRt.pivot = new Vector2(1f, 0.5f);
                float rightOff = HideAllLockButtons ? -4f : -28f;
                abRt.offsetMin = new Vector2(rightOff - 48f, 0f);
                abRt.offsetMax = new Vector2(rightOff, 0f);
            }
            BuildGearBlock(enemyGearBody, enemyEquip, 0f, showHp: false);
            CreateEquipSlot(enemyGearBody, enemyEquip, Loc.Eft("TACTICAL RIG", "РАЗГРУЗКА", "TACTICAL RIG"), EquipmentSlot.TacticalVest, 4f, -214f, 2, 2);
            CreateEquipSlot(enemyGearBody, enemyEquip, Loc.Eft("BACKPACK", "РЮКЗАК", "BACKPACK"), EquipmentSlot.Backpack, 114f, -214f, 2, 2);

            if (AutoOpenEnemyContainers && _autoOpenedEnemyId != enemyEquip.Id)
            {
                _autoOpenedEnemyId = enemyEquip.Id;
                if (enemyEquip.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem is SearchableItem rigSi && !CustomInspectWindow.IsContainerOpen(rigSi.Id))
                    OpenEnemyContainerAndSearch(EquipmentSlot.TacticalVest, rigSi);
                if (enemyEquip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem is SearchableItem bpSi && !CustomInspectWindow.IsContainerOpen(bpSi.Id))
                    OpenEnemyContainerAndSearch(EquipmentSlot.Backpack, bpSi);
            }

            // 2. Separate Enemy Weapons & Enemy Pockets windows (directly below Enemy Gear)
            float eWeapW = 314f;
            float eWeapH = 208f;
            float eWeapX = 1920f - eWeapW - 12f;
            float eWeapY = enemyGearY - (eWeapH + 28f) - gap;
            var enemyWeapBody = CreateInRaidSubWindow("EnemyWeapons", $"{Loc.Eft("WEAPONS", "ОРУЖИЕ", "WEAPONS")} <color=#E05050>({Loc.T("ВРАГ", "ENEMY")})</color>", new Vector2(eWeapX, eWeapY), eWeapW, eWeapH, includeControls: false);
            CreateEquipSlot(enemyWeapBody, enemyEquip, Loc.Eft("ON SLING", "НА РЕМНЕ", "ON SLING"), EquipmentSlot.FirstPrimaryWeapon, 0f, -4f, 4, 2);
            CreateEquipSlot(enemyWeapBody, enemyEquip, Loc.Eft("HOLSTER", "КОБУРА", "HOLSTER"), EquipmentSlot.Holster, 206f, -4f, 2, 2);
            CreateEquipSlot(enemyWeapBody, enemyEquip, Loc.Eft("ON BACK", "НА СПИНЕ", "ON BACK"), EquipmentSlot.SecondPrimaryWeapon, 0f, -108f, 4, 2);
            CreateEquipSlot(enemyWeapBody, enemyEquip, Loc.Eft("SCABBARD", "НОЖНЫ", "SCABBARD"), EquipmentSlot.Scabbard, 206f, -108f, 2, 2);

            float ePockW = Math.Max(120f, pocketsW) + 12f;
            float ePockH = Math.Max(SubCell, pocketsH) + 8f;
            float ePockX = 1920f - ePockW - 12f;
            float ePockY = eWeapY - (ePockH + 28f) - gap;
            var enemyPockBody = CreateInRaidSubWindow("EnemyPockets", $"{Loc.Eft("POCKETS", "КАРМАНЫ", "POCKETS")} <color=#E05050>({Loc.T("ВРАГ", "ENEMY")})</color>", new Vector2(ePockX, ePockY), ePockW, ePockH, includeControls: false);
            HideSubWindowBackdrop(enemyPockBody);
            BuildPocketsOnlyBlock(enemyPockBody, pockets, 0f, -4f, isEnemyGrid: true);
        }

        private static void ComputePocketsBounds(CompoundItem? pockets, bool includeSpecialSlots, out float width, out float height)
        {
            float w = 0f;
            float maxGridH = 0f;
            if (pockets?.Grids != null)
            {
                foreach (var g in pockets.Grids)
                {
                    if (g == null) continue;
                    if (w > 0f) w += 4f;
                    w += g.GridWidth * SubCell;
                    maxGridH = Math.Max(maxGridH, g.GridHeight * SubCell);
                }
            }
            if (includeSpecialSlots && pockets?.Slots != null && pockets.Slots.Length > 0)
            {
                if (w > 0f) w += 10f;
                w += pockets.Slots.Length * SubCell + (pockets.Slots.Length - 1) * 4f;
                maxGridH = Math.Max(maxGridH, SubCell);
            }
            width = w;
            height = maxGridH > 0f ? 20f + maxGridH : 18f;
        }

        private void BuildGearBlock(Transform parent, InventoryEquipment equip, float baseX, bool showHp)
        {
            CreateEquipSlot(parent, equip, Loc.Eft("EARPIECE", "УШИ", "EARPIECE"), EquipmentSlot.Earpiece, baseX + 4f, -4f, 2, 2);
            CreateEquipSlot(parent, equip, Loc.Eft("HEADWEAR", "ГОЛОВА", "HEADWEAR"), EquipmentSlot.Headwear, baseX + 114f, -4f, 2, 2);
            CreateEquipSlot(parent, equip, Loc.Eft("FACE COVER", "ЛИЦО", "FACE COVER"), EquipmentSlot.FaceCover, baseX + 224f, -4f, 2, 2);

            CreateEquipSlot(parent, equip, Loc.Eft("ARMBAND", "ПОВЯЗКА", "ARMBAND"), EquipmentSlot.ArmBand, baseX + 4f, -110f, 1, 1);
            CreateEquipSlot(parent, equip, Loc.Eft("DOGTAG", "ЖЕТОН", "DOGTAG"), EquipmentSlot.Dogtag, baseX + 58f, -110f, 1, 1);
            CreateEquipSlot(parent, equip, Loc.Eft("BODY ARMOR", "БРОНЯ", "BODY ARMOR"), EquipmentSlot.ArmorVest, baseX + 114f, -110f, 2, 2);
            CreateEquipSlot(parent, equip, Loc.Eft("EYEWEAR", "ГЛАЗА", "EYEWEAR"), EquipmentSlot.Eyewear, baseX + 224f, -110f, 2, 1);

            if (showHp && _healthController != null)
            {
                var commonHp = _healthController.GetBodyPartHealth(EBodyPart.Common);
                float hydCur = _healthController.Hydration.Current;
                float enCur = _healthController.Energy.Current;
                float wKg = _invController?.Inventory?.TotalWeight ?? 0f;
                var sumTxt = FastMenuWidgets.CreateText(parent, _font,
                    $"<color=#7CC850>{commonHp.Current:0}/{commonHp.Maximum:0}</color>   <color=#58A8D8>{hydCur:0}</color>   <color=#E0B848>{enCur:0}</color>\n<color=#9E9888>{wKg:0.0} {Loc.T("кг", "kg")}</color>",
                    10f, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
                var srt = sumTxt.GetComponent<RectTransform>();
                srt.pivot = new Vector2(0f, 1f);
                srt.anchoredPosition = new Vector2(baseX + 6f, -184f);
                srt.sizeDelta = new Vector2(104f, 28f);
                sumTxt.raycastTarget = false;
                _liveSummaryHpTxt = sumTxt;

                if (FastMenuPlugin.GetFloorVicinityMode() != 0)
                {
                    var floorBtn = FastMenuWidgets.CreateButton(parent, _font, Loc.Eft("Hideout/Customization/Floor/TabName"), 12f,
                        _floorVicinityMode ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                        FastMenuWidgets.TextGold, () =>
                        {
                            SetFloorVicinityMode(!_floorVicinityMode);
                            RebuildAll();
                        });
                    var fbrt = floorBtn.GetComponent<RectTransform>();
                    fbrt.anchorMin = new Vector2(0f, 1f);
                    fbrt.anchorMax = new Vector2(0f, 1f);
                    fbrt.pivot = new Vector2(0f, 1f);
                    fbrt.anchoredPosition = new Vector2(baseX + 224f, -173f);
                    fbrt.sizeDelta = new Vector2(102f, 18f);
                }

                TextMeshProUGUI? hpHudTxt = null;
                Image? hpHudImg = null;
                string GetHpHudLabel(bool on) => on ? Loc.T("ХП HUD: ВКЛ", "HP HUD: ON") : Loc.T("ХП HUD: ВЫКЛ", "HP HUD: OFF");
                var hpHudBtn = FastMenuWidgets.CreateButton(parent, _font, GetHpHudLabel(InRaidMinimalHud.ShowAlwaysLimbHud), 12f,
                    InRaidMinimalHud.ShowAlwaysLimbHud ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    InRaidMinimalHud.ShowAlwaysLimbHud ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim, () =>
                    {
                        bool next = !InRaidMinimalHud.ShowAlwaysLimbHud;
                        InRaidMinimalHud.ShowAlwaysLimbHud = next;
                        float deltaH = next ? 74f : -74f;
                        if (_subWindowRts.TryGetValue("Gear", out var gearWinRt) && gearWinRt != null)
                        {
                            var p = gearWinRt.anchoredPosition + new Vector2(0f, deltaH);
                            _savedSubPositions["Gear"] = p;
                            PlayerPrefs.SetFloat("FastMenu_InRaid_Gear_X", p.x);
                            PlayerPrefs.SetFloat("FastMenu_InRaid_Gear_Y", p.y);
                            PlayerPrefs.Save();
                        }
                        if (hpHudTxt != null)
                        {
                            hpHudTxt.text = GetHpHudLabel(next);
                            hpHudTxt.color = next ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim;
                        }
                        if (hpHudImg != null)
                            hpHudImg.color = next ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                        RebuildAll();
                    });
                hpHudTxt = hpHudBtn.GetComponentInChildren<TextMeshProUGUI>();
                hpHudImg = hpHudBtn.GetComponent<Image>();
                var hbrt = hpHudBtn.GetComponent<RectTransform>();
                hbrt.anchorMin = new Vector2(0f, 1f);
                hbrt.anchorMax = new Vector2(0f, 1f);
                hbrt.pivot = new Vector2(0f, 1f);
                hbrt.anchoredPosition = new Vector2(baseX + 224f, -194f);
                hbrt.sizeDelta = new Vector2(102f, 18f);

                if (!InRaidMinimalHud.ShowAlwaysLimbHud)
                {
                    CreateHpBar(parent, EBodyPart.Head, Loc.Eft("Head"), baseX + 114f, -216f);
                    CreateHpBar(parent, EBodyPart.RightArm, Loc.T("П.РУКА", "R.ARM"), baseX + 4f, -240f);
                    CreateHpBar(parent, EBodyPart.Chest, Loc.Eft("QuestCondition/Elimination/Kill/BodyPart/Chest"), baseX + 114f, -240f);
                    CreateHpBar(parent, EBodyPart.LeftArm, Loc.T("Л.РУКА", "L.ARM"), baseX + 224f, -240f);
                    CreateHpBar(parent, EBodyPart.RightLeg, Loc.Eft("rightleg"), baseX + 4f, -266f);
                    CreateHpBar(parent, EBodyPart.Stomach, Loc.Eft("Stomach"), baseX + 114f, -266f);
                    CreateHpBar(parent, EBodyPart.LeftLeg, Loc.Eft("leftleg"), baseX + 224f, -266f);
                }
            }
        }

        private static bool HasLineOfSightToLootItem(GameWorld gw, Player mp, EFT.Interactive.LootItem li)
        {
            Vector3 cam = Camera.main != null ? Camera.main.transform.position : (mp.Position + Vector3.up * 1.48f);
            Vector3 chest = mp.Position + Vector3.up * 0.88f;
            Vector3 targetLow = li.transform.position + Vector3.up * 0.06f;
            Vector3 targetHigh = li.transform.position + Vector3.up * 0.18f;
            int mask = (int)GameWorld.LootMaskObstruction;
            if (mask == 0) mask = ~0;

            bool RayBlocked(Vector3 from, Vector3 to)
            {
                if (!Physics.Linecast(from, to, out var hit, mask, QueryTriggerInteraction.Ignore))
                    return false;
                if (hit.collider == null) return false;
                var ht = hit.collider.transform;
                if (ht == li.transform || ht.IsChildOf(li.transform) || li.transform.IsChildOf(ht))
                    return false;
                var mpTr = mp.Transform?.Original;
                if (mpTr != null && (ht == mpTr || ht.IsChildOf(mpTr) || mpTr.IsChildOf(ht)))
                    return false;
                return true;
            }

            return !RayBlocked(cam, targetLow) || !RayBlocked(cam, targetHigh) || !RayBlocked(chest, targetHigh);
        }

        private static bool IsFloorItemReachableFromCamera(Player mp, EFT.Interactive.LootItem li)
        {
            Vector3 camPos = Camera.main != null
                ? Camera.main.transform.position
                : (mp.Position + Vector3.up * 1.48f);
            float vanillaReach = 1.35f;
            try
            {
                if (EFTHardSettings.Instance != null && EFTHardSettings.Instance.LOOT_RAYCAST_DISTANCE > 0.2f)
                    vanillaReach = EFTHardSettings.Instance.LOOT_RAYCAST_DISTANCE;
            }
            catch { }
            float dist = Vector3.Distance(camPos, li.transform.position + Vector3.up * 0.05f);
            return dist <= vanillaReach + 0.15f;
        }

        private bool IsFloorLootItemReady(GameWorld gw, Player mp, EFT.Interactive.LootItem? li, Vector3 pPos, bool updateMotion, out float distSq)
        {
            distSq = 0f;
            if (li == null || !li.gameObject.activeInHierarchy || li.Item == null) return false;
            if (li is EFT.Interactive.Corpse || li.Item is InventoryEquipment) return false;
            if (_invController != null && (li.Item.Owner == _invController || li.Item.IsChildOf(_invController.Inventory.Equipment)))
            {
                _pickedUpFloorItemIds.Add(li.Item.Id);
                try { gw.DestroyLoot(li); } catch { }
                return false;
            }
            if (_pickedUpFloorItemIds.Contains(li.Item.Id)) return false;

            Vector3 lp = li.transform.position;
            if (Mathf.Abs(lp.y - pPos.y) > 1.8f) return false;
            float dx = lp.x - pPos.x;
            float dz = lp.z - pPos.z;
            distSq = dx * dx + dz * dz;
            if (distSq > 2.25f * 2.25f) return false;

            if (_floorItemMotion.TryGetValue(li.Item.Id, out var prev))
            {
                if ((lp - prev.Pos).sqrMagnitude > 0.0004f)
                {
                    if (updateMotion) _floorItemMotion[li.Item.Id] = (lp, 0);
                    return false;
                }
                int stable = Math.Min(prev.StableCount + (updateMotion ? 1 : 0), 10);
                if (updateMotion) _floorItemMotion[li.Item.Id] = (lp, stable);
                if (stable < 1) return false;
            }
            else
            {
                bool isStaticWorldLoot = li.LastOwner == null;
                if (updateMotion) _floorItemMotion[li.Item.Id] = (lp, isStaticWorldLoot ? 1 : 0);
                if (!isStaticWorldLoot) return false;
            }

            return HasLineOfSightToLootItem(gw, mp, li);
        }

        private int ComputeNearbyFloorSignature(GameWorld? gw, Player? mp)
        {
            if (gw?.LootItems == null || mp == null) return 0;
            Vector3 pPos = mp.Position;
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < gw.LootItems.Count; i++)
                {
                    var li = gw.LootItems.GetByIndex(i);
                    if (!IsFloorLootItemReady(gw, mp, li, pPos, updateMotion: true, out _)) continue;
                    bool reach = IsFloorItemReachableFromCamera(mp, li!);
                    hash = hash * 31 + li!.Item.Id.GetHashCode() + (reach ? 1 : 0);
                }
                return hash;
            }
        }

        private void RefreshFloorVicinityPanelOnly()
        {
            if (_floorVicinityGo != null)
            {
                Destroy(_floorVicinityGo);
                _floorVicinityGo = null;
            }
            _subWindowRts.Remove("FloorVicinity");
            _floorSearchQueue.Clear();
            _floorWorldPins.Clear();
            _activeFloorReachable.Clear();
            _floorSearchElapsed = 0f;

            if (_floorVicinityMode && FastMenuPlugin.GetFloorVicinityMode() != 0)
            {
                BuildFloorVicinityPanel();
                if (_floorVicinityGo != null) _floorVicinityGo.transform.SetAsLastSibling();
                foreach (var cw in CustomInspectWindow.GetOpenWindows())
                {
                    if (cw != null) cw.transform.SetAsLastSibling();
                }
            }
        }

        private void BuildFloorVicinityPanel()
        {
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var mp = gw?.MainPlayer;
            if (gw?.LootItems == null || mp == null) return;

            _activeFloorReachable.Clear();
            _floorWorldPins.Clear();
            _lastFloorSig = ComputeNearbyFloorSignature(gw, mp);

            Vector3 pPos = mp.Position;
            var nearby = new List<(Item Item, bool Immediate, bool Reachable, float DistSq, Vector3 WorldPos)>();
            for (int i = 0; i < gw.LootItems.Count; i++)
            {
                var li = gw.LootItems.GetByIndex(i);
                if (!IsFloorLootItemReady(gw, mp, li, pPos, updateMotion: false, out float dSq)) continue;

                bool reachable = IsFloorItemReachableFromCamera(mp, li!);
                _activeFloorReachable[li!.Item.Id] = reachable;

                bool playerDropped = li.LastOwner != null;
                bool immediate = !FastMenuPlugin.FloorVicinityUseAttention.Value || playerDropped || _revealedFloorItemIds.Contains(li.Item.Id);
                if (immediate) _revealedFloorItemIds.Add(li.Item.Id);
                nearby.Add((li.Item, immediate, reachable, dSq, li.transform.position + Vector3.up * 0.08f));
            }

            // Reachable & revealed items first, then nearest
            nearby.Sort((a, b) =>
            {
                int r = b.Reachable.CompareTo(a.Reachable);
                if (r != 0) return r;
                int imm = b.Immediate.CompareTo(a.Immediate);
                return imm != 0 ? imm : a.DistSq.CompareTo(b.DistSq);
            });

            if (FastMenuPlugin.GetFloorVicinityMode() == 2)
            {
                BuildFloorWorldOverlayPins(nearby);
                return;
            }

            // Compact 2D bin-packing without gaps; children parented directly to vrt so coordinates never drift
            const float outerPad = 6f;
            const float headerH = 24f;
            var metaByItem = new Dictionary<Item, (bool Immediate, bool Reachable)>(nearby.Count);
            var rawItems = new List<Item>(nearby.Count);
            int maxW = 5;
            foreach (var n in nearby)
            {
                rawItems.Add(n.Item);
                metaByItem[n.Item] = (n.Immediate, n.Reachable);
                int w = Math.Max(1, n.Item.CalculateCellSize().X);
                if (w > maxW) maxW = w;
            }

            var packed = CustomDragState.PackItemsCompactly(rawItems, maxW, out int totalRows, out int maxUsedCol);
            float contentW = nearby.Count == 0 ? 190f : Mathf.Max(155f, maxUsedCol * SubCell + outerPad * 2f);
            float contentH = nearby.Count == 0 ? 44f : (totalRows * SubCell + outerPad * 2f);
            Vector2 centerPos = new Vector2((1920f - contentW) * 0.5f, (1080f - (contentH + headerH)) * 0.5f);

            string title = $"{Loc.T("РЯДОМ НА ПОЛУ", "NEARBY FLOOR")} ({nearby.Count})";
            var bodyRt = CreateInRaidSubWindow("FloorVicinity", title, centerPos, contentW, contentH, includeControls: false);
            var panelRt = bodyRt.parent as RectTransform;
            if (panelRt == null) return;
            panelRt.sizeDelta = new Vector2(contentW, contentH + headerH);
            bodyRt.offsetMin = new Vector2(outerPad, outerPad);
            bodyRt.offsetMax = new Vector2(-outerPad, -headerH);
            _floorVicinityGo = panelRt.gameObject;

            // Always allow dragging the Nearby Floor window freely anywhere (header or background)
            PlayerPrefs.SetInt("FastMenu_InRaidLock_FloorVicinity", 0);
            var bodyDrag = bodyRt.gameObject.AddComponent<CustomWindowDragHeader>();
            bodyDrag.TargetWindow = panelRt;
            bodyDrag.IsLocked = false;
            bodyDrag.OnDragEnded = SaveSubWindowPositions;

            var panelDrag = panelRt.gameObject.AddComponent<CustomWindowDragHeader>();
            panelDrag.TargetWindow = panelRt;
            panelDrag.IsLocked = false;
            panelDrag.OnDragEnded = SaveSubWindowPositions;

            var header = panelRt.Find("Header");
            if (header != null)
            {
                var hdrDrag = header.GetComponent<CustomWindowDragHeader>();
                if (hdrDrag != null) hdrDrag.IsLocked = false;

                var closeBtn = FastMenuWidgets.CreateButton(header, _font, "X", 12f,
                    FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () =>
                    {
                        SetFloorVicinityMode(false);
                        if (_floorVicinityGo != null) Destroy(_floorVicinityGo);
                        _floorVicinityGo = null;
                        _subWindowRts.Remove("FloorVicinity");
                        _floorSearchQueue.Clear();
                    });
                var crt = closeBtn.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(1f, 0.1f);
                crt.anchorMax = new Vector2(1f, 0.9f);
                crt.pivot = new Vector2(1f, 0.5f);
                float rightOff = HideAllLockButtons ? -3f : -27f;
                crt.offsetMin = new Vector2(rightOff - 20f, 0f);
                crt.offsetMax = new Vector2(rightOff, 0f);
            }

            if (nearby.Count == 0)
            {
                var emptyTxt = FastMenuWidgets.CreateText(bodyRt, _font,
                    Loc.T("Рядом на полу пусто", "Nothing nearby on the floor"), 11f,
                    Vector2.zero, Vector2.one,
                    TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                emptyTxt.raycastTarget = false;
                return;
            }

            foreach (var (it, gx, gy, gwCells, ghCells) in packed)
            {
                var (immediate, reachable) = metaByItem[it];
                float iw = gwCells * SubCell;
                float ih = ghCells * SubCell;
                float ix = gx * SubCell;
                float iy = gy * SubCell;

                var cellHost = new GameObject($"FloorItem_{it.Id}", typeof(RectTransform), typeof(Image), typeof(Outline));
                cellHost.transform.SetParent(bodyRt, false);
                var chrt = cellHost.GetComponent<RectTransform>();
                chrt.anchorMin = new Vector2(0f, 1f);
                chrt.anchorMax = new Vector2(0f, 1f);
                chrt.pivot = new Vector2(0f, 1f);
                chrt.sizeDelta = new Vector2(iw, ih);
                chrt.anchoredPosition = new Vector2(ix, -iy);
                var cImg = cellHost.GetComponent<Image>();
                cImg.color = FastMenuWidgets.SlotBg;
                cImg.raycastTarget = false;
                var cOutl = cellHost.GetComponent<Outline>();
                cOutl.effectColor = FastMenuWidgets.BorderOlive;
                cOutl.effectDistance = new Vector2(1f, -1f);

                var itemCg = cellHost.AddComponent<CanvasGroup>();
                itemCg.alpha = reachable ? 1f : 0.38f;
                itemCg.blocksRaycasts = reachable;

                if (immediate)
                {
                    var tileGo = SpawnTileItem(cellHost.transform, it);
                    if (reachable) AttachFloorContainerDropZone(tileGo, it);
                }
                else
                {
                    var ph = FastMenuWidgets.CreateRect("FloorSearching", cellHost.transform, Vector2.zero, Vector2.one, new Color(0.05f, 0.055f, 0.06f, 0.95f));
                    var qTxt = FastMenuWidgets.CreateText(ph.transform, _font, "?", 18f,
                        new Vector2(0f, 0.16f), new Vector2(1f, 1f),
                        TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                    qTxt.raycastTarget = false;

                    var barBg = FastMenuWidgets.CreateRect("SearchBarBg", ph.transform,
                        new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.18f), new Color(0.12f, 0.12f, 0.12f, 1f));
                    barBg.GetComponent<Image>().raycastTarget = false;

                    var fillGo = FastMenuWidgets.CreateRect("Fill", barBg.transform,
                        Vector2.zero, new Vector2(0f, 1f), FastMenuWidgets.TextGold);
                    fillGo.GetComponent<Image>().raycastTarget = false;

                    _floorSearchQueue.Add((it, cellHost, ph, fillGo.GetComponent<RectTransform>(), reachable));
                }
            }
        }

        private void AttachFloorContainerDropZone(GameObject tileGo, Item targetItem)
        {
            if (tileGo == null || targetItem == null) return;
            var dz = tileGo.AddComponent<CustomDropZone>();
            dz.OnDropAction = _ =>
            {
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null || _invController == null || dragged == targetItem) return;
                CustomDragState.TryDropOnItem(_invController, dragged, targetItem);
            };
        }

        private void BuildFloorWorldOverlayPins(List<(Item Item, bool Immediate, bool Reachable, float DistSq, Vector3 WorldPos)> nearby)
        {
            var cam = Camera.main;
            var root = FastMenuWidgets.CreateRect("InRaidFloorWorldOverlay", transform, Vector2.zero, Vector2.one, Color.clear);
            root.GetComponent<Image>().raycastTarget = false;
            _floorVicinityGo = root;

            var canvas = GetComponent<Canvas>();
            float scale = canvas != null && canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;

            // Render larger items first so smaller items always sit on top and stay clickable
            var orderedPins = nearby
                .OrderByDescending(n =>
                {
                    var sz = n.Item.CalculateCellSize();
                    return Math.Max(1, sz.X) * Math.Max(1, sz.Y);
                })
                .ThenBy(n => n.Reachable ? 1 : 0)
                .ToList();

            foreach (var (it, immediate, reachable, _, worldPos) in orderedPins)
            {
                Vector3 sp = cam != null ? cam.WorldToScreenPoint(worldPos) : new Vector3(0f, 0f, -1f);
                bool vis = cam != null && sp.z > 0.1f;

                var sz = it.CalculateCellSize();
                float iw = Math.Max(1, sz.X) * SubCell * 0.88f;
                float ih = Math.Max(1, sz.Y) * SubCell * 0.88f;

                var cellHost = FastMenuWidgets.CreatePanel($"FloorWorldPin_{it.Id}", root.transform,
                    Vector2.zero, Vector2.zero, FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                var chrt = cellHost.GetComponent<RectTransform>();
                chrt.pivot = new Vector2(0.5f, 0.5f);
                chrt.sizeDelta = new Vector2(iw, ih);
                if (vis) chrt.anchoredPosition = new Vector2(sp.x / scale, sp.y / scale);
                cellHost.SetActive(vis);
                cellHost.GetComponent<Image>().raycastTarget = false;
                _floorWorldPins.Add((chrt, worldPos));

                var itemCg = cellHost.AddComponent<CanvasGroup>();
                itemCg.alpha = reachable ? 0.96f : 0.36f;
                itemCg.blocksRaycasts = reachable;

                if (immediate)
                {
                    var tileGo = SpawnTileItem(cellHost.transform, it);
                    if (reachable) AttachFloorContainerDropZone(tileGo, it);
                }
                else
                {
                    var ph = FastMenuWidgets.CreateRect("FloorSearching", cellHost.transform, Vector2.zero, Vector2.one, new Color(0.05f, 0.055f, 0.06f, 0.95f));
                    var qTxt = FastMenuWidgets.CreateText(ph.transform, _font, "?", 16f,
                        new Vector2(0f, 0.16f), new Vector2(1f, 1f),
                        TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                    qTxt.raycastTarget = false;

                    var barBg = FastMenuWidgets.CreateRect("SearchBarBg", ph.transform,
                        new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.18f), new Color(0.12f, 0.12f, 0.12f, 1f));
                    barBg.GetComponent<Image>().raycastTarget = false;

                    var fillGo = FastMenuWidgets.CreateRect("Fill", barBg.transform,
                        Vector2.zero, new Vector2(0f, 1f), FastMenuWidgets.TextGold);
                    fillGo.GetComponent<Image>().raycastTarget = false;

                    _floorSearchQueue.Add((it, cellHost, ph, fillGo.GetComponent<RectTransform>(), reachable));
                }
            }
        }

        private void UpdateFloorWorldPins()
        {
            if (_floorWorldPins.Count == 0) return;
            var cam = Camera.main;
            if (cam == null) return;
            var canvas = GetComponent<Canvas>();
            float scale = canvas != null && canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
            for (int i = 0; i < _floorWorldPins.Count; i++)
            {
                var (rt, wp) = _floorWorldPins[i];
                if (rt == null) continue;
                Vector3 sp = cam.WorldToScreenPoint(wp);
                bool vis = sp.z > 0.1f;
                if (rt.gameObject.activeSelf != vis) rt.gameObject.SetActive(vis);
                if (vis) rt.anchoredPosition = new Vector2(sp.x / scale, sp.y / scale);
            }
        }

        private void TickFloorVicinitySearch()
        {
            if (_floorSearchQueue.Count == 0 || FastMenuPlugin.GetFloorVicinityMode() == 0) return;
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            int attLvl = mp?.Skills?.Attention?.Level ?? 0;
            float dur = FastMenuPlugin.FloorVicinityUseAttention.Value
                ? Mathf.Lerp(1.65f, 0.30f, Mathf.Clamp01(attLvl / 51f))
                : 0.01f;

            _floorSearchElapsed += Time.unscaledDeltaTime;
            var entry = _floorSearchQueue[0];
            if (entry.FillRt != null)
                entry.FillRt.anchorMax = new Vector2(Mathf.Clamp01(_floorSearchElapsed / dur), 1f);

            if (_floorSearchElapsed >= dur)
            {
                _floorSearchElapsed = 0f;
                _floorSearchQueue.RemoveAt(0);
                if (entry.Item != null)
                    _revealedFloorItemIds.Add(entry.Item.Id);
                if (entry.Placeholder != null)
                    Destroy(entry.Placeholder);
                if (entry.Host != null && entry.Item != null && entry.Item.CurrentAddress != null)
                {
                    var tileGo = SpawnTileItem(entry.Host.transform, entry.Item);
                    if (entry.Reachable) AttachFloorContainerDropZone(tileGo, entry.Item);
                }
            }
        }

        private void CreateHpBar(Transform parent, EBodyPart part, string label, float x, float y)
        {
            var bg = FastMenuWidgets.CreatePanel($"Hp_{part}", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Color(0.07f, 0.08f, 0.09f, 1f), FastMenuWidgets.BorderOlive);
            var hrt = bg.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0f, 1f);
            hrt.anchoredPosition = new Vector2(x, y);
            hrt.sizeDelta = new Vector2(100f, 16f);

            var hp = _healthController!.GetBodyPartHealth(part, false);
            float pct = hp.Maximum > 0f ? Mathf.Clamp01(hp.Current / hp.Maximum) : 1f;
            var fill = FastMenuWidgets.CreateRect("Fill", bg.transform, Vector2.zero, new Vector2(pct, 1f),
                pct > 0.6f ? new Color(0.28f, 0.62f, 0.25f, 0.78f) : new Color(0.75f, 0.30f, 0.20f, 0.85f));
            var fillImg = fill.GetComponent<Image>();
            fillImg.raycastTarget = false;

            var hpTxt = FastMenuWidgets.CreateText(bg.transform, _font, $"{label} {hp.Current:0}/{hp.Maximum:0}", 12f,
                new Vector2(0.03f, 0f), new Vector2(0.97f, 1f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
            hpTxt.raycastTarget = false;
            FastMenuWidgets.AttachBodyPartEffectBadges(bg.transform, _font, _healthController, part);
            _liveHpBars.Add((part, label, fillImg, hpTxt));

            var capturedPart = part;
            bg.AddComponent<CustomDropZone>().OnDropAction = _ =>
            {
                if (CustomDragState.DraggedItem is EFT.InventoryLogic.Meds med)
                    InRaidMinimalHud.TryApplyMedToLimb(med, capturedPart);
            };
        }

        private void RefreshLiveHpBars()
        {
            if (_healthController == null) return;
            if (_liveSummaryHpTxt != null)
            {
                var commonHp = _healthController.GetBodyPartHealth(EBodyPart.Common);
                float hydCur = _healthController.Hydration.Current;
                float enCur = _healthController.Energy.Current;
                float wKg = _invController?.Inventory?.TotalWeight ?? 0f;
                _liveSummaryHpTxt.text = $"<color=#7CC850>{commonHp.Current:0}/{commonHp.Maximum:0}</color>   <color=#58A8D8>{hydCur:0}</color>   <color=#E0B848>{enCur:0}</color>\n<color=#9E9888>{wKg:0.0} {Loc.T("кг", "kg")}</color>";
            }
            bool refreshEffects = Time.unscaledTime >= _nextHpEffectRefreshAt;
            if (refreshEffects)
                _nextHpEffectRefreshAt = Time.unscaledTime + 0.25f;
            foreach (var (part, label, fillImg, hpTxt) in _liveHpBars)
            {
                if (fillImg == null || hpTxt == null) continue;
                var hp = _healthController.GetBodyPartHealth(part, false);
                float pct = hp.Maximum > 0f ? Mathf.Clamp01(hp.Current / hp.Maximum) : 1f;
                fillImg.GetComponent<RectTransform>().anchorMax = new Vector2(pct, 1f);
                fillImg.color = pct > 0.6f ? new Color(0.28f, 0.62f, 0.25f, 0.78f) : new Color(0.75f, 0.30f, 0.20f, 0.85f);
                hpTxt.text = $"{label} {hp.Current:0}/{hp.Maximum:0}";
                if (refreshEffects && hpTxt.transform.parent != null)
                    FastMenuWidgets.AttachBodyPartEffectBadges(hpTxt.transform.parent, _font, _healthController, part);
            }
            for (int i = _liveItemBadges.Count - 1; i >= 0; i--)
            {
                var (bItem, bTxt, lastText) = _liveItemBadges[i];
                if (bTxt == null) { _liveItemBadges.RemoveAt(i); continue; }
                var cur = FastMenuWidgets.GetItemBottomRightBadge(_invController, bItem);
                if (cur.HasValue && cur.Value.Text != lastText)
                {
                    bTxt.text = cur.Value.Text;
                    bTxt.color = cur.Value.Color;
                    _liveItemBadges[i] = (bItem, bTxt, cur.Value.Text);
                }
            }
        }

        private static void HideSubWindowBackdrop(RectTransform? bodyRt)
        {
            var winGo = bodyRt?.parent?.gameObject;
            if (winGo == null) return;
            var bg = winGo.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = Color.clear;
                bg.raycastTarget = false;
            }
            var outl = winGo.GetComponent<Outline>();
            if (outl != null) outl.enabled = false;
            var bodyBg = bodyRt?.GetComponent<Image>();
            if (bodyBg != null) bodyBg.raycastTarget = false;
        }

        private void BuildPocketsOnlyBlock(Transform parent, CompoundItem? pockets, float baseX, float baseY, bool isEnemyGrid = false)
        {
            if (pockets?.Grids == null || pockets.Grids.Length == 0) return;

            var hostGo = new GameObject("ModularPocketsHost", typeof(RectTransform));
            hostGo.transform.SetParent(parent, false);
            var hostRt = hostGo.GetComponent<RectTransform>();
            hostRt.anchorMin = new Vector2(0f, 1f);
            hostRt.anchorMax = new Vector2(0f, 1f);
            hostRt.pivot = new Vector2(0f, 1f);
            hostRt.anchoredPosition = new Vector2(baseX, baseY);
            hostRt.sizeDelta = Vector2.zero;

            var modHost = hostGo.AddComponent<ModularLayoutHost>();
            modHost.ScopeKey = "";
            modHost.FillColor = new Color(0.04f, 0.045f, 0.05f, 0.94f);
            modHost.BorderColor = FastMenuWidgets.BorderOlive;
            modHost.BorderThickness = 1.5f;

            float x = 0f;
            foreach (var g in pockets.Grids)
            {
                float gw = g.GridWidth * SubCell;
                float gh = g.GridHeight * SubCell;

                var modGo = new GameObject($"ModBlock_{g.ID}", typeof(RectTransform));
                modGo.transform.SetParent(hostGo.transform, false);
                var modRt = modGo.GetComponent<RectTransform>();
                modRt.anchorMin = new Vector2(0f, 1f);
                modRt.anchorMax = new Vector2(0f, 1f);
                modRt.pivot = new Vector2(0f, 1f);

                RenderSubGrid(g, modGo.transform, Vector2.zero, gw, gh, EquipmentSlot.Pockets, isEnemyGrid);
                modHost.RegisterBlock(g.ID, modRt, new Vector2(x, 0f), new Vector2(gw, gh));
                x += gw + 4f;
            }
            modHost.FinalizeAndResolveOverlaps();
        }

        private void BuildSpecialSlotsBlock(Transform parent, CompoundItem? pockets, float baseX, float baseY)
        {
            if (pockets?.Slots == null) return;
            float x = baseX;
            foreach (var sp in pockets.Slots)
            {
                var sGo = FastMenuWidgets.CreatePanel($"Spec_{sp.Name}", parent,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                var srt = sGo.GetComponent<RectTransform>();
                srt.pivot = new Vector2(0f, 1f);
                srt.anchoredPosition = new Vector2(x, baseY);
                srt.sizeDelta = new Vector2(SubCell, SubCell);

                var captured = sp;
                var sh = sGo.AddComponent<CustomSlotDragHighlight>();
                sh.Slot = captured;
                sh.InvController = _invController;
                sh.TargetBg = sGo.GetComponent<Image>();
                sh.TargetOutline = sGo.GetComponent<Outline>();
                sh.NormalColor = FastMenuWidgets.SlotBg;
                sh.NormalBorderColor = FastMenuWidgets.BorderOlive;
                sGo.AddComponent<CustomDropZone>().OnDropAction = _ =>
                {
                    var dragged = CustomDragState.DraggedItem;
                    if (dragged != null && CustomDragState.TryMove(_invController, dragged, captured.CreateItemAddress()))
                    {
                        CustomDragState.EndDrag();
                        MarkDirtyIfOpen();
                        RebuildAll();
                    }
                };
                int spTrackedIdx = _trackedSlots.Count;
                _trackedSlots.Add((captured, captured.ContainedItem?.Id, GetItemIconSignature(captured.ContainedItem), null));
                if (sp.ContainedItem != null)
                {
                    var spTileGo = SpawnTileItem(sGo.transform, sp.ContainedItem);
                    var spIconImg = spTileGo.GetComponent<CustomDraggableItem>()?.IconImage;
                    _trackedSlots[spTrackedIdx] = (captured, sp.ContainedItem.Id, GetItemIconSignature(sp.ContainedItem), spIconImg);
                }
                x += SubCell + 4f;
            }
        }

        private void BuildPocketsBlock(Transform parent, CompoundItem? pockets, float baseX, float baseY, bool includeSpecialSlots)
        {
            FastMenuWidgets.CreateText(parent, _font, includeSpecialSlots ? Loc.T("КАРМАНЫ                СПЕЦ СЛОТЫ", "POCKETS                SPECIAL SLOTS") : Loc.Eft("POCKETS", "КАРМАНЫ", "POCKETS"), 12f,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            var lblRt = parent.GetChild(parent.childCount - 1).GetComponent<RectTransform>();
            lblRt.pivot = new Vector2(0f, 1f);
            lblRt.anchoredPosition = new Vector2(baseX, baseY - 2f);
            lblRt.sizeDelta = new Vector2(316f, 16f);

            if (pockets == null) return;
            float x = baseX;
            if (pockets.Grids != null)
            {
                foreach (var g in pockets.Grids)
                {
                    float gw = g.GridWidth * SubCell;
                    float gh = g.GridHeight * SubCell;
                    RenderSubGrid(g, parent, new Vector2(x, baseY - 20f), gw, gh, EquipmentSlot.Pockets, !includeSpecialSlots);
                    x += gw + 4f;
                }
            }

            if (includeSpecialSlots && pockets.Slots != null)
            {
                x += 6f;
                foreach (var sp in pockets.Slots)
                {
                    var sGo = FastMenuWidgets.CreatePanel($"Spec_{sp.Name}", parent,
                        new Vector2(0f, 1f), new Vector2(0f, 1f), FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                    var srt = sGo.GetComponent<RectTransform>();
                    srt.pivot = new Vector2(0f, 1f);
                    srt.anchoredPosition = new Vector2(x, baseY - 20f);
                    srt.sizeDelta = new Vector2(SubCell, SubCell);

                    var captured = sp;
                    var sh = sGo.AddComponent<CustomSlotDragHighlight>();
                    sh.Slot = captured;
                    sh.InvController = _invController;
                    sh.TargetBg = sGo.GetComponent<Image>();
                    sh.TargetOutline = sGo.GetComponent<Outline>();
                    sh.NormalColor = FastMenuWidgets.SlotBg;
                    sh.NormalBorderColor = FastMenuWidgets.BorderOlive;
                    sGo.AddComponent<CustomDropZone>().OnDropAction = _ =>
                    {
                        var dragged = CustomDragState.DraggedItem;
                        if (dragged != null && CustomDragState.TryMove(_invController, dragged, captured.CreateItemAddress()))
                        {
                            CustomDragState.EndDrag();
                            MarkDirtyIfOpen();
                            RebuildAll();
                        }
                    };
                    int spTrackedIdx = _trackedSlots.Count;
                    _trackedSlots.Add((captured, captured.ContainedItem?.Id, GetItemIconSignature(captured.ContainedItem), null));
                    if (sp.ContainedItem != null)
                    {
                        var spTileGo = SpawnTileItem(sGo.transform, sp.ContainedItem);
                        var spIconImg = spTileGo.GetComponent<CustomDraggableItem>()?.IconImage;
                        _trackedSlots[spTrackedIdx] = (captured, sp.ContainedItem.Id, GetItemIconSignature(sp.ContainedItem), spIconImg);
                    }
                    x += SubCell + 4f;
                }
            }
        }

        private void BuildContainerBlock(Transform parent, InventoryEquipment equip, string title, EquipmentSlot slotType,
            List<(EFT.InventoryLogic.Grid Grid, float X, float Y, float W, float H)> packed, float baseX)
        {
            if (slotType == EquipmentSlot.SecuredContainer)
            {
                FastMenuWidgets.CreateText(parent, _font, title, 12f,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
                var lblRt = parent.GetChild(parent.childCount - 1).GetComponent<RectTransform>();
                lblRt.pivot = new Vector2(0f, 1f);
                lblRt.anchoredPosition = new Vector2(baseX, -4f);
                lblRt.sizeDelta = new Vector2(200f, 16f);

                foreach (var (grid, gx, gy, gw, gh) in packed)
                {
                    RenderSubGrid(grid, parent, new Vector2(baseX + gx, -24f - gy), gw, gh);
                }
                return;
            }

            CreateEquipSlot(parent, equip, title, slotType, baseX, -4f, 2, 2);
            var slotContainerItem = equip.GetSlot(slotType)?.ContainedItem as CompoundItem;
            if (slotContainerItem != null && ModularInventoryLayout.IsModularContainer(slotContainerItem) && packed.Count > 0)
            {
                var rigItem = slotContainerItem;
                string scopeKey = !string.IsNullOrEmpty(rigItem.StringTemplateId) ? rigItem.StringTemplateId : rigItem.Id;
                bool isEnemy = equip == _lootItem;

                var hostGo = new GameObject("ModularRigHost", typeof(RectTransform));
                hostGo.transform.SetParent(parent, false);
                var hostRt = hostGo.GetComponent<RectTransform>();
                hostRt.anchorMin = new Vector2(0f, 1f);
                hostRt.anchorMax = new Vector2(0f, 1f);
                hostRt.pivot = new Vector2(0f, 1f);
                hostRt.anchoredPosition = new Vector2(baseX + 106f, -4f);
                hostRt.sizeDelta = Vector2.zero;

                var modHost = hostGo.AddComponent<ModularLayoutHost>();
                modHost.ScopeKey = scopeKey;
                modHost.FillColor = new Color(0.04f, 0.045f, 0.05f, 0.94f);
                modHost.BorderColor = FastMenuWidgets.BorderOlive;
                modHost.BorderThickness = 1.5f;

                // Add Edit/Done toggle button in the Rig sub-window header (next to lock button)
                Button? rigEditBtn = null;
                var rigWinHeader = parent.parent != null ? parent.parent.Find("Header") : null;
                if (rigWinHeader != null && rigWinHeader.Find("ModEditBtn") == null)
                {
                    rigEditBtn = FastMenuWidgets.CreateButton(rigWinHeader, _font,
                        Loc.T("СЕТКА", "EDIT"), 10f,
                        FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold,
                        () => ModularInventoryLayout.ToggleEditMode(scopeKey));
                    rigEditBtn.gameObject.name = "ModEditBtn";
                    var ebrt = rigEditBtn.GetComponent<RectTransform>();
                    ebrt.anchorMin = new Vector2(1f, 0.1f);
                    ebrt.anchorMax = new Vector2(1f, 0.9f);
                    ebrt.pivot = new Vector2(1f, 0.5f);
                    ebrt.offsetMin = new Vector2(-28f - 54f, 0f);
                    ebrt.offsetMax = new Vector2(-28f, 0f);
                    ModularInventoryLayout.ApplyEditButtonStyle(rigEditBtn, ModularInventoryLayout.IsEditMode(scopeKey));
                    ModularInventoryLayout.AttachRightClickReset(rigEditBtn, scopeKey, transform, _font);
                }
                else if (rigWinHeader != null)
                {
                    rigEditBtn = rigWinHeader.Find("ModEditBtn")?.GetComponent<Button>();
                    ModularInventoryLayout.ApplyEditButtonStyle(rigEditBtn, ModularInventoryLayout.IsEditMode(scopeKey));
                    ModularInventoryLayout.AttachRightClickReset(rigEditBtn, scopeKey, transform, _font);
                }
                modHost.OnEditStateChanged = isEditing => ModularInventoryLayout.ApplyEditButtonStyle(rigEditBtn, isEditing);

                // Dynamically resize InRaidWin_Rig frame to hug all expanded compartments (keeping top edge anchored and on-screen)
                var rigWinRt = parent.parent as RectTransform;
                modHost.OnBoundsChanged = bounds =>
                {
                    if (rigWinRt == null) return;
                    float neededW = Math.Max(124f, baseX + 106f + bounds.xMax + 18f);
                    float neededH = Math.Max(100f, 4f + (-bounds.yMin) + 12f) + 28f;
                    if (Mathf.Abs(rigWinRt.sizeDelta.x - neededW) > 0.5f || Mathf.Abs(rigWinRt.sizeDelta.y - neededH) > 0.5f)
                    {
                        float prevTopY = rigWinRt.anchoredPosition.y + rigWinRt.sizeDelta.y;
                        rigWinRt.sizeDelta = new Vector2(neededW, neededH);
                        rigWinRt.anchoredPosition = new Vector2(rigWinRt.anchoredPosition.x, prevTopY - neededH);
                        CustomWindowDragHeader.ClampToScreen(rigWinRt);
                    }
                };

                foreach (var (grid, gx, gy, gw, gh) in packed)
                {
                    var modGo = new GameObject($"ModBlock_{grid.ID}", typeof(RectTransform));
                    modGo.transform.SetParent(hostGo.transform, false);
                    var modRt = modGo.GetComponent<RectTransform>();
                    modRt.anchorMin = new Vector2(0f, 1f);
                    modRt.anchorMax = new Vector2(0f, 1f);
                    modRt.pivot = new Vector2(0f, 1f);

                    RenderSubGrid(grid, modGo.transform, Vector2.zero, gw, gh, slotType, isEnemy);

                    modHost.RegisterBlock(grid.ID, modRt, new Vector2(gx, -gy), new Vector2(gw, gh));
                }

                modHost.FinalizeAndResolveOverlaps();
            }
            else
            {
                foreach (var (grid, gx, gy, gw, gh) in packed)
                {
                    RenderSubGrid(grid, parent, new Vector2(baseX + 106f + gx, -4f - gy), gw, gh, slotType, equip == _lootItem);
                }
            }
            if (FastMenuWidgets.IsBackpackGunSlotModInstalled && slotType == EquipmentSlot.Backpack)
            {
                var bpContainer = equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem;
                var bpSlots = bpContainer?.Slots?.Where(s => s != null && !s.Locked).ToList();
                if (bpSlots != null && bpSlots.Count > 0)
                {
                    float packedMaxW = packed.Count > 0 ? packed.Max(p => p.X + p.W) : 0f;
                    float packedMaxH = packed.Count > 0 ? packed.Max(p => p.Y + p.H) : 0f;
                    bool bpSlotUnderEquip = bpSlots.Count == 1 && packedMaxH >= 156f;
                    float w = bpSlotUnderEquip ? 100f : 72f;
                    float h = bpSlotUnderEquip ? Math.Min(186f, Math.Max(130f, packedMaxH - 104f)) : 148f;
                    float sx = baseX + 106f + (packedMaxW > 0f ? packedMaxW + 6f : 0f);
                    foreach (var bpSlot in bpSlots)
                    {
                        float posX = bpSlotUnderEquip ? baseX : sx;
                        float posY = bpSlotUnderEquip ? -108f : -4f;
                        RenderContainerAttachmentSlot(parent, bpSlot, posX, posY, w, h, bpContainer);
                        sx += w + 4f;
                    }
                }
            }
        }

        private void RenderContainerAttachmentSlot(Transform parent, Slot slot, float x, float y, float w, float h, CompoundItem? ownerContainer)
        {
            var box = FastMenuWidgets.CreatePanel($"BpSlot_{slot.ID}", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var brt = box.GetComponent<RectTransform>();
            brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(x, y);
            brt.sizeDelta = new Vector2(w, h);

            FastMenuWidgets.CreateText(box.transform, _font, FastMenuWidgets.GetSlotDisplayLabel(slot), 11f,
                new Vector2(0.04f, 0.84f), new Vector2(0.96f, 0.99f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);

            var itemHost = FastMenuWidgets.CreateRect("ItemHost", box.transform,
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.84f), Color.clear);
            itemHost.GetComponent<Image>().raycastTarget = false;

            float hostW = w * 0.90f;
            float hostH = h * 0.80f;

            int trackedIdx = _trackedSlots.Count;
            _trackedSlots.Add((slot, slot.ContainedItem?.Id, GetItemIconSignature(slot.ContainedItem), null));

            string compat = FastMenuWidgets.GetBackpackSlotCompatibilityText(slot);
            if (!string.IsNullOrEmpty(compat))
            {
                var hover = box.AddComponent<BackpackSlotCompatHover>();
                hover.CanvasRoot = transform;
                hover.Font = _font;
                hover.Slot = slot;
                hover.CompatText = compat;
            }

            var sh = box.AddComponent<CustomSlotDragHighlight>();
            sh.Slot = slot;
            sh.InvController = _invController;
            sh.TargetBg = box.GetComponent<Image>();
            sh.TargetOutline = box.GetComponent<Outline>();
            sh.NormalColor = FastMenuWidgets.SlotBg;
            sh.NormalBorderColor = FastMenuWidgets.BorderOlive;

            box.AddComponent<CustomDropZone>().OnDropAction = ped =>
            {
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null) return;
                if (slot.ContainedItem == null)
                {
                    if (CustomDragState.TryMove(_invController, dragged, slot.CreateItemAddress(), skipRefresh: true))
                    {
                        FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                        RebuildAll();
                        _dirty = false;
                    }
                }
                else if (slot.ContainedItem != dragged && dragged.CurrentAddress != null)
                {
                    var existing = slot.ContainedItem;
                    if (!slot.Filters.CheckItemFilter(dragged))
                    {
                        if (CustomDragState.TryDropOnOccupiedSlotContent(_invController, existing, dragged))
                        {
                            RebuildAll();
                            _dirty = false;
                        }
                        return;
                    }
                    var swapRes = ItemManipulator.Swap(dragged, slot.CreateItemAddress(), existing, dragged.CurrentAddress, _invController, true);
                    if (swapRes.Succeeded)
                    {
                        CustomDragState.EndDrag();
                        _ = _invController.TryRunNetworkTransaction(swapRes, null);
                        FastMenuWidgets.NotifyBackpackGunSlot3DChanged();
                        RebuildAll();
                    }
                }
            };

            var contained = slot.ContainedItem;
            if (contained != null)
            {
                if (IsItemUnknownInRaid(contained) && ownerContainer != null)
                {
                    var unkGo = FastMenuWidgets.CreateRect("Icon", itemHost.transform,
                        Vector2.zero, Vector2.one, new Color(0.05f, 0.05f, 0.05f, 0.92f));
                    unkGo.GetComponent<Image>().raycastTarget = false;
                    FastMenuWidgets.CreateText(itemHost.transform, _font, "?", 16f,
                        new Vector2(0.04f, 0.20f), new Vector2(0.96f, 0.90f),
                        TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                    if (IsItemActivelySearching(contained.Id))
                        AttachSearchProgressBar(itemHost.transform, contained);
                    var btn = box.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    btn.onClick.AddListener(() => PrioritizeSearchItem(contained, ownerContainer));
                }
                else
                {
                    var tileGo = SpawnTileItem(itemHost.transform, contained);
                    FastMenuWidgets.ApplyVerticalButtUpIcon(tileGo.transform, contained, hostW, hostH);
                    var iconImg = tileGo.GetComponent<CustomDraggableItem>()?.IconImage;
                    _trackedSlots[trackedIdx] = (slot, contained.Id, GetItemIconSignature(contained), iconImg);
                }
            }
            else
            {
                FastMenuWidgets.AttachBackpackSlotGhost(itemHost.transform, slot, hostW, hostH);
            }
        }

        private void CreateEquipSlot(Transform parent, InventoryEquipment equip, string title, EquipmentSlot slotType,
            float x, float y, int cellsW, int cellsH)
        {
            var box = FastMenuWidgets.CreatePanel($"Slot_{slotType}", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
            var brt = box.GetComponent<RectTransform>();
            brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(x, y);
            brt.sizeDelta = new Vector2(cellsW * CellSize, cellsH * CellSize);

            FastMenuWidgets.CreateText(box.transform, _font, title, 12f,
                new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.98f),
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);

            var itemHost = FastMenuWidgets.CreateRect("ItemHost", box.transform,
                new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.78f), Color.clear);
            itemHost.GetComponent<Image>().raycastTarget = false;

            var slot = equip.GetSlot(slotType);
            int trackedIdx = _trackedSlots.Count;
            _trackedSlots.Add((slot, slot?.ContainedItem?.Id, GetItemIconSignature(slot?.ContainedItem), null));
            if (slotType != EquipmentSlot.Dogtag)
            {
                if (slot != null)
                {
                    var sh = box.AddComponent<CustomSlotDragHighlight>();
                    sh.Slot = slot;
                    sh.InvController = _invController;
                    sh.TargetBg = box.GetComponent<Image>();
                    sh.TargetOutline = box.GetComponent<Outline>();
                    sh.NormalColor = FastMenuWidgets.SlotBg;
                    sh.NormalBorderColor = FastMenuWidgets.BorderOlive;
                }
                box.AddComponent<CustomDropZone>().OnDropAction = ped =>
                {
                    var dragged = CustomDragState.DraggedItem;
                    if (dragged == null || slot == null) return;
                    if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1)
                    {
                        if (slot.ContainedItem is CompoundItem grpContainer && grpContainer.Grids != null && grpContainer.Grids.Length > 0)
                        {
                            if (CustomDragState.TryDropGroupOnContainer(_invController, CustomDragState.DraggedGroup.ToList(), grpContainer))
                                RebuildAll();
                        }
                        return;
                    }
                if (slot.ContainedItem == null)
                {
                    if (CustomDragState.TryMove(_invController, dragged, slot.CreateItemAddress(), skipRefresh: true))
                    {
                        RebuildAll();
                        _dirty = false;
                    }
                }
                else if ((dragged is Magazine || dragged is Ammo) && slot.ContainedItem is Weapon)
                {
                    if (CustomDragState.TryDropOnItem(_invController, dragged, slot.ContainedItem))
                    {
                        RebuildAll();
                        _dirty = false;
                    }
                }
                else if (!slot.CanAccept(dragged))
                {
                    // Different item type (e.g. magazine/loot dropped onto equipped TacticalVest/Backpack) -> put inside its grids, never swap/unequip the container
                    if (slot.ContainedItem is CompoundItem container && container.Grids != null && container.Grids.Length > 0)
                    {
                        var placeRes = ItemManipulator.QuickFindAppropriatePlace(dragged, _invController, new[] { container }, ItemManipulator.EMoveItemOrder.PickUp, true);
                        if (placeRes.Succeeded)
                        {
                            CustomDragState.EndDrag();
                            _ = _invController.TryRunNetworkTransaction(placeRes, null);
                            RebuildAll();
                        }
                    }
                }
                else if (slot.ContainedItem != dragged && dragged.CurrentAddress != null)
                {
                    var existing = slot.ContainedItem;
                    if (!slot.Filters.CheckItemFilter(dragged))
                    {
                        if (CustomDragState.TryDropOnOccupiedSlotContent(_invController, existing, dragged))
                        {
                            RebuildAll();
                            _dirty = false;
                        }
                        return;
                    }
                    if (CustomDragState.TryEquipOrSwapSlot(_invController, dragged, slot))
                    {
                        RebuildAll();
                        _dirty = false;
                    }
                }
            };
            }

            if (slot?.ContainedItem != null)
            {
                var tileGo = SpawnTileItem(itemHost.transform, slot.ContainedItem);
                var contained = slot.ContainedItem;
                var iconImg = tileGo.GetComponent<CustomDraggableItem>()?.IconImage;
                _trackedSlots[trackedIdx] = (slot, contained.Id, GetItemIconSignature(contained), iconImg);
                if (equip == _lootItem && (slotType == EquipmentSlot.TacticalVest || slotType == EquipmentSlot.Backpack))
                {
                    var btn = tileGo.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    btn.onClick.AddListener(() =>
                    {
                        if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                            Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ||
                            Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
                            return;
                        OpenEnemyContainerAndSearch(slotType, contained as SearchableItem);
                    });
                }
                else if (contained is SearchableItem si && _searchCtrl != null && !_searchCtrl.IsSearched(si))
                {
                    var btn = tileGo.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    btn.onClick.AddListener(() => { try { _searchCtrl.SearchContents(si); } catch { } });
                }
            }
        }

        private GameObject SpawnTileItem(Transform host, Item item)
        {
            var go = new GameObject("Item", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            go.transform.SetParent(host, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var hitImg = go.GetComponent<Image>();
            hitImg.color = Color.clear;

            if (item.BackgroundColor != JsonType.TaxonomyColor.@default)
            {
                var bgGo = FastMenuWidgets.CreateRect("ItemColorBg", go.transform,
                    Vector2.zero, Vector2.one, FastMenuWidgets.GetItemTileBackgroundColor(item));
                bgGo.GetComponent<Image>().raycastTarget = false;
            }

            var spriteGo = FastMenuWidgets.CreateRect("IconSprite", go.transform,
                Vector2.zero, Vector2.one, Color.white);
            var img = spriteGo.GetComponent<Image>();
            bool isFoldedTile = FoldableContainersSupport.IsFolded(item);
            img.preserveAspect = !isFoldedTile;
            img.raycastTarget = false;
            if (isFoldedTile)
                img.color = new Color(0.82f, 0.88f, 0.92f, 0.95f);
            bool examined = _invController == null || _invController.Examined(item);
            CustomDragState.BindItemIcon(img, item);
            if (examined)
            {
                FastMenuWidgets.AttachArmorClassBadge(go.transform, item, _font);
                FastMenuWidgets.AttachShortNameBadge(go.transform, item, _font);
                FastMenuWidgets.AttachFirBadge(go.transform, item, _font);
                FastMenuWidgets.AttachQuickSlotBadge(go.transform, _font, _invController, item);

                if (item is Weapon wepSlot)
                {
                    FastMenuWidgets.AttachWeaponDurabilityAndAmmo(go.transform, _font, _invController, wepSlot, 12f, false);
                }
                else if (item is Magazine slotMag)
                {
                    var magTmp = FastMenuWidgets.CreateText(go.transform, _font, FastMenuWidgets.FormatMagazineCountText(_invController, slotMag), 12f,
                        new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.30f),
                        TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                    FastMenuWidgets.ApplyItemTextShadow(magTmp, _font);
                }
                else
                {
                    var durText = FastMenuWidgets.FormatEquippedDurability(item);
                    if (!string.IsNullOrEmpty(durText))
                    {
                        var durTmp = FastMenuWidgets.CreateText(go.transform, _font, durText, 12f,
                            new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.30f),
                            TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                        FastMenuWidgets.ApplyItemTextShadow(durTmp, _font);
                    }
                }
            }
            else
            {
                img.color = new Color(0.05f, 0.05f, 0.05f, 0.92f);
                FastMenuWidgets.CreateText(go.transform, _font, "?", 18f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
            }

            var drag = go.AddComponent<CustomDraggableItem>();
            drag.Item = item;
            drag.Rotation = ItemRotation.Horizontal;
            drag.IconImage = img;
            drag.CanvasRoot = transform;
            drag.InvController = _invController;
            drag.Font = _font;
            drag.IsCharacterView = true;
            return go;
        }

        private bool TryInstantMoveGridTile(Item dragged, RectTransform targetGridRt, int tx, int ty)
        {
            if (CustomDragState.IsSplitDrag) return false;
            if (!_gridTileById.TryGetValue(dragged.Id, out var existing) || existing.Trt == null)
                return false;

            var trt = existing.Trt;
            if (trt.parent != targetGridRt)
                trt.SetParent(targetGridRt, false);

            var sz = dragged.CalculateCellSize();
            int cw = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
            int ch = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;
            trt.anchoredPosition = new Vector2(tx * SubCell, -ty * SubCell);
            trt.sizeDelta = new Vector2(cw * SubCell, ch * SubCell);

            var iconChild = trt.Find("Icon")?.GetComponent<RectTransform>();
            if (iconChild != null)
                FastMenuWidgets.ApplyIconRotation(iconChild, CustomDragState.DragRotation, cw, ch, SubCell);

            var dragComp = trt.GetComponent<CustomDraggableItem>();
            if (dragComp != null)
                dragComp.Rotation = CustomDragState.DragRotation;

            var cg = trt.GetComponent<CanvasGroup>();
            if (cg != null) { cg.alpha = 1f; cg.blocksRaycasts = true; }

            _gridTileById[dragged.Id] = (trt, targetGridRt);

            foreach (var (rg, rgrt, rtiles) in _renderedGrids)
            {
                if (rtiles.TryGetValue(dragged.Id, out var oldMeta))
                {
                    rtiles.Remove(dragged.Id);
                    if (rgrt == targetGridRt)
                    {
                        oldMeta.X = tx;
                        oldMeta.Y = ty;
                        oldMeta.Rot = CustomDragState.DragRotation;
                        rtiles[dragged.Id] = oldMeta;
                    }
                    break;
                }
            }
            if (!ReferenceEquals(existing.GridRt, targetGridRt))
            {
                foreach (var (rg, rgrt, rtiles) in _renderedGrids)
                {
                    if (rgrt == targetGridRt)
                    {
                        rtiles[dragged.Id] = BuildInRaidTileMeta(dragged, new LocationInGrid(tx, ty, CustomDragState.DragRotation), trt.gameObject);
                        break;
                    }
                }
            }

            _dirty = false;
            foreach (var cwWin in CustomInspectWindow.GetOpenWindows().ToList())
                cwWin?.Refresh();
            return true;
        }

        private void RenderSubGrid(EFT.InventoryLogic.Grid grid, Transform parent, Vector2 pos, float w, float h, EquipmentSlot? ownerSlot = null, bool isEnemyGrid = false)
        {
            var gGo = FastMenuWidgets.CreatePanel($"Grid_{grid.ID}", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Color.white, FastMenuWidgets.SubGridBorder);
            var grt = gGo.GetComponent<RectTransform>();
            grt.pivot = new Vector2(0f, 1f);
            grt.anchoredPosition = pos;
            grt.sizeDelta = new Vector2(w, h);

            var img = gGo.GetComponent<Image>();
            img.sprite = CustomDragState.GetGridCellSprite();
            img.type = Image.Type.Tiled;
            img.pixelsPerUnitMultiplier = 64f / SubCell;
            var gOutl = gGo.GetComponent<Outline>();
            if (gOutl != null) gOutl.enabled = false;
            FastMenuWidgets.AttachCrispRectBorder(gGo.transform, FastMenuWidgets.SubGridBorder, 1f);

            var prevGo = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
            prevGo.transform.SetParent(grt, false);
            var prt = prevGo.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0f, 1f);
            prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0f, 1f);
            var pimg = prevGo.GetComponent<Image>();
            pimg.raycastTarget = false;
            prevGo.SetActive(false);
            _gridPreviews.Add((grid, grt, prt, pimg));

            var capturedGrid = grid;
            var boxSel = gGo.AddComponent<CustomBoxSelectArea>();
            boxSel.GridRect = grt;
            boxSel.InvController = _invController;
            gGo.AddComponent<CustomDropZone>().OnDropAction = ped =>
            {
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(grt, ped.position, ped.pressEventCamera, out var lp))
                    return;
                var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, SubCell, capturedGrid.GridWidth, capturedGrid.GridHeight, dragged, CustomDragState.DragRotation);
                if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1)
                {
                    if (CustomDragState.TryDropGroupOnGrid(_invController, CustomDragState.DraggedGroup.ToList(), capturedGrid, tx, ty, CustomDragState.DragRotation))
                        RebuildAll();
                    return;
                }
                bool isSplit = CustomDragState.IsSplitDragFor(dragged);
                var addr = capturedGrid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                if (CustomDragState.TryMove(_invController, dragged, addr, skipRefresh: true))
                {
                    if (!isSplit && !TryInstantMoveGridTile(dragged, grt, tx, ty) && !TryDifferentialRefresh())
                        RebuildAll();
                }
            };

            var tileMap = new Dictionary<string, InRaidTileMeta>();
            _renderedGrids.Add((grid, grt, tileMap));

            foreach (var kv in grid.ItemCollection)
            {
                var it = kv.Key;
                var loc = kv.Value;
                if (it == null || loc == null) continue;
                SpawnGridItemTile(grid, grt, it, loc, tileMap);
            }
        }

        private void SpawnGridItemTile(EFT.InventoryLogic.Grid grid, RectTransform grt, Item it, LocationInGrid loc, Dictionary<string, InRaidTileMeta> tileMap)
        {
            var sz = it.CalculateCellSize();
            int cw = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
            int ch = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;

            bool isUnknown = _searchCtrl != null && it.CurrentAddress != null && !IsItemKnownOrFound(_searchCtrl, it);
            if (isUnknown)
            {
                var unkTile = FastMenuWidgets.CreatePanel($"Unknown_{it.Id}", grt,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Color(0.03f, 0.035f, 0.04f, 0.98f), new Color(0.28f, 0.28f, 0.30f, 0.85f));
                var utrt = unkTile.GetComponent<RectTransform>();
                utrt.pivot = new Vector2(0f, 1f);
                utrt.anchoredPosition = new Vector2(loc.x * SubCell, -loc.y * SubCell);
                utrt.sizeDelta = new Vector2(cw * SubCell, ch * SubCell);
                var qTmp = FastMenuWidgets.CreateText(unkTile.transform, _font, "?", 16f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                qTmp.raycastTarget = false;

                if (IsItemActivelySearching(it.Id))
                    AttachSearchProgressBar(unkTile.transform, it);

                var capturedItem = it;
                var capturedContainer = grid.ParentItem as CompoundItem;
                var unkBtn = unkTile.AddComponent<Button>();
                unkBtn.transition = Selectable.Transition.None;
                unkBtn.onClick.AddListener(() => PrioritizeSearchItem(capturedItem, capturedContainer));
                tileMap[it.Id] = BuildInRaidTileMeta(it, loc, unkTile);
                return;
            }

            var tile = new GameObject($"Item_{it.Id}", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            tile.transform.SetParent(grt, false);
            var trt = tile.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(0f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.anchoredPosition = new Vector2(loc.x * SubCell, -loc.y * SubCell);
            trt.sizeDelta = new Vector2(cw * SubCell, ch * SubCell);
            tile.GetComponent<Image>().color = FastMenuWidgets.GetItemBorderColor(it);
            var innerBg = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
            innerBg.transform.SetParent(tile.transform, false);
            var ibRt = innerBg.GetComponent<RectTransform>();
            ibRt.anchorMin = Vector2.zero;
            ibRt.anchorMax = Vector2.one;
            ibRt.offsetMin = new Vector2(1f, 1f);
            ibRt.offsetMax = new Vector2(-1f, -1f);
            var ibImg = innerBg.GetComponent<Image>();
            ibImg.color = FastMenuWidgets.GetItemTileBackgroundColor(it);
            ibImg.raycastTarget = false;
            _gridTileById[it.Id] = (trt, grt);
            tileMap[it.Id] = BuildInRaidTileMeta(it, loc, tile);

            var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), Color.white);
            var irt = iconGo.GetComponent<RectTransform>();
            FastMenuWidgets.ApplyIconRotation(irt, loc.r, cw, ch, SubCell);
            var iimg = iconGo.GetComponent<Image>();
            bool isFoldedSub = FoldableContainersSupport.IsFolded(it);
            iimg.preserveAspect = !isFoldedSub;
            iimg.raycastTarget = false;
            if (isFoldedSub)
                iimg.color = new Color(0.82f, 0.88f, 0.92f, 0.95f);
            bool subExamined = _invController == null || _invController.Examined(it);
            CustomDragState.BindItemIcon(iimg, it);
            if (subExamined)
            {
                FastMenuWidgets.AttachArmorClassBadge(tile.transform, it, _font);
                FastMenuWidgets.AttachShortNameBadge(tile.transform, it, _font);
                FastMenuWidgets.AttachFirBadge(tile.transform, it, _font);
                FastMenuWidgets.AttachHasItemsInsideBadge(tile.transform, it, _font);

                var badge = FastMenuWidgets.GetItemBottomRightBadge(_invController, it);
                if (badge.HasValue)
                {
                    var badgeTxt = FastMenuWidgets.CreateText(tile.transform, _font, badge.Value.Text, 12f,
                        new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.30f),
                        TextAlignmentOptions.BottomRight, badge.Value.Color);
                    FastMenuWidgets.ApplyItemTextShadow(badgeTxt, _font);
                    if (it is Meds || it is FoodDrink || it is Magazine)
                        _liveItemBadges.Add((it, badgeTxt, badge.Value.Text));
                }
                if (it is Magazine mg && _checkingMagId == mg.Id && _invController != null && !_invController.CheckedMagazine(mg))
                {
                    var mbar = tile.AddComponent<InRaidMagCheckProgressBar>();
                    mbar.MagId = mg.Id;
                }
                FastMenuWidgets.AttachQuickSlotBadge(tile.transform, _font, _invController, it);
            }
            else
            {
                iimg.color = new Color(0.05f, 0.05f, 0.05f, 0.92f);
                FastMenuWidgets.CreateText(tile.transform, _font, "?", 18f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
            }

            var drag = tile.AddComponent<CustomDraggableItem>();
            drag.Item = it;
            drag.Rotation = loc.r;
            drag.IconImage = iimg;
            drag.CanvasRoot = transform;
            drag.InvController = _invController;
            drag.Font = _font;

            var capturedTarget = it;
            var capturedGrid = grid;
            tile.AddComponent<CustomDropZone>().OnDropAction = ped =>
            {
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null || _invController == null) return;
                if (CustomDragState.TryDropOnItem(_invController, dragged, capturedTarget))
                {
                    if (!TryDifferentialRefresh())
                        RebuildAll();
                    return;
                }
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(grt, ped.position, ped.pressEventCamera, out var lp))
                    return;
                var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, SubCell, capturedGrid.GridWidth, capturedGrid.GridHeight, dragged, CustomDragState.DragRotation);
                if (FastMenuPlugin.EnableMultiSelectAndSwap.Value && !CustomDragState.IsSplitDrag && CustomDragState.DraggedGroup.Count > 1)
                {
                    if (CustomDragState.TryDropGroupOnGrid(_invController, CustomDragState.DraggedGroup.ToList(), capturedGrid, tx, ty, CustomDragState.DragRotation))
                        RebuildAll();
                    return;
                }
                bool isSplit = CustomDragState.IsSplitDragFor(dragged);
                var addr = capturedGrid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                if (CustomDragState.TryMove(_invController, dragged, addr, skipRefresh: true))
                {
                    if (!isSplit && !TryInstantMoveGridTile(dragged, grt, tx, ty) && !TryDifferentialRefresh())
                        RebuildAll();
                }
            };
        }
    }

    internal sealed class InRaidRightClickTrigger : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
    {
        public Action? OnRightClick;
        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right)
                OnRightClick?.Invoke();
        }
    }

    internal class TasksDragMoveHandle : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
    {
        public RectTransform? Target;
        public bool IsLocked;
        public Action? OnMoved;
        public Action? OnMoveEnd;
        private Vector2 _startPos;
        private Vector2 _startMouse;

        internal static Vector2 GetCanvasSize(Component? comp)
        {
            var c = comp != null ? comp.GetComponentInParent<Canvas>() : null;
            if (c != null && c.rootCanvas != null && c.rootCanvas.GetComponent<RectTransform>() is RectTransform crt && crt.rect.width > 10f && crt.rect.height > 10f)
                return crt.rect.size;
            return new Vector2(1920f, 1080f);
        }

        private float GetScale()
        {
            var c = GetComponentInParent<Canvas>();
            return c != null && c.scaleFactor > 0.01f ? c.scaleFactor : 1f;
        }

        public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (IsLocked || Target == null) return;
            _startPos = Target.anchoredPosition;
            _startMouse = eventData.position;
        }

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (IsLocked || Target == null) return;
            float s = GetScale();
            Vector2 canvasSz = GetCanvasSize(Target);
            Vector2 delta = (eventData.position - _startMouse) / s;
            float w = Target.sizeDelta.x;
            float h = Target.sizeDelta.y;
            float maxX = Math.Max(0f, canvasSz.x - w);
            float maxY = Math.Max(h, canvasSz.y);
            float nx = Mathf.Clamp(_startPos.x + delta.x, 0f, maxX);
            float ny = Mathf.Clamp(_startPos.y + delta.y, h, maxY);
            Target.anchoredPosition = new Vector2(nx, ny);
            OnMoved?.Invoke();
        }

        public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (!IsLocked) OnMoveEnd?.Invoke();
        }
    }

    internal class TasksResizeHandle : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
    {
        public RectTransform? Target;
        public RectTransform? ScaleContent;
        public Vector2 BaseContentSize;
        public Vector2 MinSize = new Vector2(180f, 34f);
        public Vector2 MaxSize = new Vector2(1200f, 900f);
        public bool IsLocked;
        public Action? OnResized;
        public Action? OnResizeEnd;
        private Vector2 _startSize;
        private Vector2 _startMouse;

        private float GetScale()
        {
            var c = GetComponentInParent<Canvas>();
            return c != null && c.scaleFactor > 0.01f ? c.scaleFactor : 1f;
        }

        public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (IsLocked || Target == null) return;
            _startSize = Target.sizeDelta;
            _startMouse = eventData.position;
        }

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (IsLocked || Target == null) return;
            float s = GetScale();
            Vector2 canvasSz = TasksDragMoveHandle.GetCanvasSize(Target);
            Vector2 delta = (eventData.position - _startMouse) / s;
            float maxW = Math.Max(MinSize.x, canvasSz.x - Target.anchoredPosition.x);
            float maxH = Math.Max(MinSize.y, Target.anchoredPosition.y);
            float nw = Mathf.Clamp(_startSize.x + delta.x, MinSize.x, Math.Min(MaxSize.x, maxW));
            float nh = Mathf.Clamp(_startSize.y - delta.y, MinSize.y, Math.Min(MaxSize.y, maxH));
            Target.sizeDelta = new Vector2(nw, nh);
            if (ScaleContent != null && BaseContentSize.x > 1f && BaseContentSize.y > 1f)
                ScaleContent.localScale = new Vector3(nw / BaseContentSize.x, nh / BaseContentSize.y, 1f);
            OnResized?.Invoke();
        }

        public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (!IsLocked) OnResizeEnd?.Invoke();
        }
    }

    internal sealed class InRaidOverlayEditFrame : MonoBehaviour
    {
        private static readonly List<InRaidOverlayEditFrame> _allFrames = new();
        private RectTransform _rootRt = null!;
        private Canvas? _ownerCanvas;
        private int _baseSortingOrder;
        private TasksDragMoveHandle? _dragMove;
        private TasksResizeHandle? _resizeComp;
        private GameObject _dragOverlayGo = null!;

        public RectTransform RootRt => _rootRt;
        private GameObject? _fontInputGo;
        private GameObject _resizeHandleGo = null!;
        private bool _lastEditOpen;
        private bool _lastEditable;

        public static int GetFontSize(string prefKey, int defaultFontSize, int minFont = 6, int maxFont = 36)
            => Mathf.Clamp(PlayerPrefs.GetInt($"FastMenu_{prefKey}_Font", defaultFontSize), minFont, maxFont);

        /// <summary>
        /// Auto-resizes an overlay while keeping its nearest screen corner fixed (mirroring expansion inward)
        /// and clamping strictly inside the screen bounds.
        /// </summary>
        public static void ResizePreservingCorner(RectTransform? rt, Vector2 newSize)
        {
            if (rt == null) return;
            Vector2 canvasSz = TasksDragMoveHandle.GetCanvasSize(rt);
            float oldW = rt.sizeDelta.x;
            float oldH = rt.sizeDelta.y;
            float oldX = rt.anchoredPosition.x;
            float oldY = rt.anchoredPosition.y;

            float newW = Mathf.Clamp(newSize.x, 40f, canvasSz.x);
            float newH = Mathf.Clamp(newSize.y, 20f, canvasSz.y);

            float centerX = oldX + oldW * 0.5f;
            float centerY = oldY - oldH * 0.5f;

            float newX = centerX >= canvasSz.x * 0.5f ? (oldX + oldW - newW) : oldX;
            float newY = centerY < canvasSz.y * 0.5f ? (oldY - oldH + newH) : oldY;

            newX = Mathf.Clamp(newX, 0f, Math.Max(0f, canvasSz.x - newW));
            newY = Mathf.Clamp(newY, newH, Math.Max(newH, canvasSz.y));

            rt.sizeDelta = new Vector2(newW, newH);
            rt.anchoredPosition = new Vector2(newX, newY);
        }

        public static InRaidOverlayEditFrame Attach(
            RectTransform rootRt,
            TMP_FontAsset? font,
            string prefKey,
            string title,
            Vector2 defaultPos,
            Vector2 defaultSize,
            Vector2 minSize,
            Vector2 maxSize,
            RectTransform? scaleContent = null,
            Vector2? baseContentSize = null,
            Action? onChanged = null,
            int defaultFontSize = 12,
            int minFont = 6,
            int maxFont = 36,
            Action<int>? onFontChanged = null,
            bool preserveOwnBg = false)
        {
            if (prefKey == "Tasks" && PlayerPrefs.GetInt("FastMenu_TasksResetV2", 0) == 0)
            {
                PlayerPrefs.DeleteKey("FastMenu_Tasks_X");
                PlayerPrefs.DeleteKey("FastMenu_Tasks_Y");
                PlayerPrefs.DeleteKey("FastMenu_Tasks_W");
                PlayerPrefs.DeleteKey("FastMenu_Tasks_H");
                PlayerPrefs.SetInt("FastMenu_TasksResetV2", 1);
                PlayerPrefs.Save();
            }

            Vector2 canvasSz = TasksDragMoveHandle.GetCanvasSize(rootRt);
            float initW = Mathf.Clamp(PlayerPrefs.GetFloat($"FastMenu_{prefKey}_W", defaultSize.x), minSize.x, Math.Min(maxSize.x, canvasSz.x));
            float initH = Mathf.Clamp(PlayerPrefs.GetFloat($"FastMenu_{prefKey}_H", defaultSize.y), minSize.y, Math.Min(maxSize.y, canvasSz.y));
            float initX = PlayerPrefs.HasKey($"FastMenu_{prefKey}_X") ? PlayerPrefs.GetFloat($"FastMenu_{prefKey}_X") : defaultPos.x;
            float initY = PlayerPrefs.HasKey($"FastMenu_{prefKey}_Y") ? PlayerPrefs.GetFloat($"FastMenu_{prefKey}_Y") : defaultPos.y;

            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.zero;
            rootRt.pivot = new Vector2(0f, 1f);
            rootRt.sizeDelta = new Vector2(initW, initH);
            rootRt.anchoredPosition = new Vector2(
                Mathf.Clamp(initX, 0f, Math.Max(0f, canvasSz.x - initW)),
                Mathf.Clamp(initY, initH, Math.Max(initH, canvasSz.y)));

            if (scaleContent != null && baseContentSize.HasValue && baseContentSize.Value.x > 1f && baseContentSize.Value.y > 1f)
                scaleContent.localScale = new Vector3(initW / baseContentSize.Value.x, initH / baseContentSize.Value.y, 1f);

            var frame = rootRt.gameObject.AddComponent<InRaidOverlayEditFrame>();
            frame._rootRt = rootRt;
            frame._ownerCanvas = rootRt.GetComponent<Canvas>() ?? rootRt.GetComponentInParent<Canvas>();
            if (frame._ownerCanvas != null)
                frame._baseSortingOrder = frame._ownerCanvas.sortingOrder;

            void SaveGeometry()
            {
                PlayerPrefs.SetFloat($"FastMenu_{prefKey}_X", rootRt.anchoredPosition.x);
                PlayerPrefs.SetFloat($"FastMenu_{prefKey}_Y", rootRt.anchoredPosition.y);
                PlayerPrefs.SetFloat($"FastMenu_{prefKey}_W", rootRt.sizeDelta.x);
                PlayerPrefs.SetFloat($"FastMenu_{prefKey}_H", rootRt.sizeDelta.y);
                PlayerPrefs.Save();
            }

            bool isLocked = InRaidInventoryHUD.HideAllLockButtons;

            // 30%-transparent red drag overlay rendered ON TOP of content when unlocked so even ScrollRects/text can be dragged anywhere
            var dragOverlay = FastMenuWidgets.CreatePanel($"{prefKey}DragOverlay", rootRt,
                Vector2.zero, Vector2.one,
                new Color(0.85f, 0.15f, 0.15f, 0.30f), new Color(0.95f, 0.30f, 0.30f, 0.70f));
            var dort = dragOverlay.GetComponent<RectTransform>();
            dort.offsetMin = Vector2.zero;
            dort.offsetMax = Vector2.zero;
            frame._dragOverlayGo = dragOverlay;

            var dragMove = dragOverlay.AddComponent<TasksDragMoveHandle>();
            dragMove.Target = rootRt;
            dragMove.IsLocked = isLocked;
            dragMove.OnMoved = onChanged;
            dragMove.OnMoveEnd = SaveGeometry;
            frame._dragMove = dragMove;

            var resizeGo = FastMenuWidgets.CreatePanel($"{prefKey}ResizeHandle", rootRt,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Color(0.75f, 0.62f, 0.18f, 0.95f), FastMenuWidgets.TextGold);
            var rhrt = resizeGo.GetComponent<RectTransform>();
            rhrt.pivot = new Vector2(1f, 0f);
            rhrt.anchoredPosition = Vector2.zero;
            rhrt.sizeDelta = new Vector2(14f, 14f);
            frame._resizeHandleGo = resizeGo;

            var resizeComp = resizeGo.AddComponent<TasksResizeHandle>();
            resizeComp.Target = rootRt;
            resizeComp.ScaleContent = scaleContent;
            if (baseContentSize.HasValue) resizeComp.BaseContentSize = baseContentSize.Value;
            resizeComp.MinSize = minSize;
            resizeComp.MaxSize = maxSize;
            resizeComp.IsLocked = isLocked;
            resizeComp.OnResized = onChanged;
            resizeComp.OnResizeEnd = SaveGeometry;
            frame._resizeComp = resizeComp;

            int curFont = GetFontSize(prefKey, defaultFontSize, minFont, maxFont);
            if (onFontChanged != null)
            {
                var fontInput = FastMenuWidgets.CreateInputField(rootRt, font, curFont.ToString(), 12f,
                    Vector2.zero, Vector2.one);
                fontInput.contentType = TMP_InputField.ContentType.IntegerNumber;
                fontInput.SetTextWithoutNotify(curFont.ToString());
                if (fontInput.textViewport != null)
                {
                    fontInput.textViewport.offsetMin = new Vector2(3f, 1f);
                    fontInput.textViewport.offsetMax = new Vector2(-3f, -1f);
                }
                if (fontInput.textComponent != null)
                {
                    fontInput.textComponent.alignment = TextAlignmentOptions.Center;
                    fontInput.textComponent.color = FastMenuWidgets.TextGold;
                }
                var firt = fontInput.GetComponent<RectTransform>();
                firt.anchorMin = new Vector2(1f, 0f);
                firt.anchorMax = new Vector2(1f, 0f);
                firt.pivot = new Vector2(1f, 0f);
                firt.anchoredPosition = new Vector2(-16f, 0f);
                firt.sizeDelta = new Vector2(46f, 22f);
                fontInput.onEndEdit.AddListener(val =>
                {
                    if (int.TryParse(val, out int sz))
                    {
                        sz = Mathf.Clamp(sz, minFont, maxFont);
                        PlayerPrefs.SetInt($"FastMenu_{prefKey}_Font", sz);
                        PlayerPrefs.Save();
                        fontInput.SetTextWithoutNotify(sz.ToString());
                        onFontChanged(sz);
                    }
                    else
                    {
                        fontInput.SetTextWithoutNotify(GetFontSize(prefKey, defaultFontSize, minFont, maxFont).ToString());
                    }
                });
                frame._fontInputGo = fontInput.gameObject;
            }

            frame.ApplyVisualState(false);
            _allFrames.Add(frame);
            return frame;
        }

        public static void RefreshAll()
        {
            for (int i = _allFrames.Count - 1; i >= 0; i--)
            {
                if (_allFrames[i] == null) { _allFrames.RemoveAt(i); continue; }
                _allFrames[i].ApplyVisualState(_allFrames[i]._lastEditOpen);
            }
        }

        public static List<InRaidOverlayEditFrame> GetAllActiveUnderPoint(Vector2 screenPos)
        {
            var res = new List<InRaidOverlayEditFrame>();
            for (int i = _allFrames.Count - 1; i >= 0; i--)
            {
                var f = _allFrames[i];
                if (f == null) { _allFrames.RemoveAt(i); continue; }
                if (f._rootRt != null && f.gameObject.activeInHierarchy &&
                    RectTransformUtility.RectangleContainsScreenPoint(f._rootRt, screenPos, null))
                {
                    res.Add(f);
                }
            }
            return res;
        }

        public static void RestoreAllSortingOrders()
        {
            for (int i = _allFrames.Count - 1; i >= 0; i--)
            {
                var f = _allFrames[i];
                if (f == null) { _allFrames.RemoveAt(i); continue; }
                if (f._ownerCanvas != null)
                    f._ownerCanvas.sortingOrder = f._baseSortingOrder;
            }
        }

        public void BringToFrontInEditMode()
        {
            if (_ownerCanvas != null)
                _ownerCanvas.sortingOrder = Math.Max(205, _baseSortingOrder);
            if (_rootRt != null)
                _rootRt.SetAsLastSibling();
        }

        private void OnDestroy() => _allFrames.Remove(this);

        private void ApplyVisualState(bool open)
        {
            bool editable = open && !InRaidInventoryHUD.HideAllLockButtons;
            _lastEditable = editable;

            if (_dragMove != null) _dragMove.IsLocked = !editable;
            if (_resizeComp != null) _resizeComp.IsLocked = !editable;

            if (_dragOverlayGo != null)
            {
                _dragOverlayGo.SetActive(editable);
                if (editable) _dragOverlayGo.transform.SetAsLastSibling();
            }
            if (_fontInputGo != null)
            {
                _fontInputGo.SetActive(editable);
                if (editable) _fontInputGo.transform.SetAsLastSibling();
            }
            if (_resizeHandleGo != null)
            {
                _resizeHandleGo.SetActive(editable);
                if (editable) _resizeHandleGo.transform.SetAsLastSibling();
            }
        }

        public void SetEditMode(bool open)
        {
            bool editable = open && !InRaidInventoryHUD.HideAllLockButtons;
            if (_lastEditOpen == open && _lastEditable == editable)
                return;
            _lastEditOpen = open;
            ApplyVisualState(open);
        }
    }

    internal class InRaidTasksOverlay : MonoBehaviour
    {
        private static InRaidTasksOverlay? _instance;
        private static QuestController? _questController;

        public static bool IsUserVisible => PlayerPrefs.GetInt("FastMenu_ShowInRaidTasks", 1) == 1;
        public static bool IsRightSide => PlayerPrefs.GetInt("FastMenu_InRaidTasksRight", 1) == 1;

        public static void SetUserVisible(bool visible)
        {
            PlayerPrefs.SetInt("FastMenu_ShowInRaidTasks", visible ? 1 : 0);
            PlayerPrefs.Save();
            if (_instance != null)
                _instance.gameObject.SetActive(visible);
        }

        public static void SetRightSide(bool right)
        {
            PlayerPrefs.SetInt("FastMenu_InRaidTasksRight", right ? 1 : 0);
            PlayerPrefs.Save();
            _instance?.ApplySideLayout();
        }

        private TMP_FontAsset? _font;
        private Material? _outlinedMat;
        private Material? _thickQuestCountMat;
        private RectTransform _rootRt = null!;
        private ScrollRect _scrollRect = null!;
        private RectTransform _viewportRt = null!;
        private Image _viewportImg = null!;
        private RectTransform _contentRt = null!;
        private GameObject _scrollbarGo = null!;
        private GameObject? _questCountBtnGo;
        private TextMeshProUGUI? _questCountTxt;
        private GameObject? _questPopupBlocker;
        private int _lastQuestRaidCount = -1;
        private InRaidOverlayEditFrame _editFrame = null!;
        private GameObject? _hoverPopup;
        private float _nextRefreshAt;
        private string _lastSignature = "";

        private static int TaskFontSize => InRaidOverlayEditFrame.GetFontSize("Tasks", 18, 8, 36);

        public static bool IsPointerOverInteractiveZone(Vector2 screenPos)
        {
            if (_instance == null || !_instance.gameObject.activeInHierarchy) return false;
            if (_instance._questPopupBlocker != null && _instance._questPopupBlocker.activeInHierarchy) return true;
            if (_instance._rootRt != null && _instance._rootRt.gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(_instance._rootRt, screenPos, null))
                return true;
            if (_instance._questCountBtnGo != null && _instance._questCountBtnGo.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(_instance._questCountBtnGo.GetComponent<RectTransform>(), screenPos, null))
                return true;
            return false;
        }

        public static void SetQuestController(QuestController? qc)
        {
            if (qc != null) _questController = qc;
        }

        public static void Show()
        {
            if (_instance == null)
            {
                var go = new GameObject("FastMenu_InRaidTasksOverlay", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                DontDestroyOnLoad(go);
                var canvas = go.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 190;

                var scaler = go.GetComponent<CanvasScaler>();
                FastMenuWidgets.ApplyAdaptiveCanvasScale(scaler);

                _instance = go.AddComponent<InRaidTasksOverlay>();
                _instance.BuildUI();
            }
            _instance.gameObject.SetActive(IsUserVisible);
            if (IsUserVisible) _instance.RefreshTasks(force: true);
        }

        public static void Hide()
        {
            if (_instance != null)
            {
                Destroy(_instance.gameObject);
                _instance = null;
            }
            _questController = null;
        }

        private void BuildUI()
        {
            _font = FastMenuWidgets.GetTarkovFont();
            if (_font != null && _font.material != null)
            {
                _outlinedMat = new Material(_font.material);
                _outlinedMat.EnableKeyword("OUTLINE_ON");
                _outlinedMat.EnableKeyword("UNDERLAY_ON");
                _outlinedMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.12f);
                _outlinedMat.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(0, 0, 0, 220));
                _outlinedMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.4f);
                _outlinedMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.4f);
                _outlinedMat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.20f);
                _outlinedMat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.15f);
                _outlinedMat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.80f));

                _thickQuestCountMat = new Material(_font.material);
                _thickQuestCountMat.EnableKeyword("OUTLINE_ON");
                _thickQuestCountMat.EnableKeyword("UNDERLAY_ON");
                _thickQuestCountMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.34f);
                _thickQuestCountMat.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(0, 0, 0, 255));
                _thickQuestCountMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.9f);
                _thickQuestCountMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.9f);
                _thickQuestCountMat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.75f);
                _thickQuestCountMat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.08f);
                _thickQuestCountMat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 1f));
            }

            // Draggable, resizable, lockable tasks overlay via shared helper
            bool defRight = IsRightSide;
            float defX = defRight ? (1920f - 530f - 15f) : 15f;
            float defY = (!defRight && InRaidMinimalHud.ShowAlwaysLimbHud) ? 980f : 1040f;

            var root = FastMenuWidgets.CreateRect("TasksOverlayRoot", transform,
                Vector2.zero, Vector2.zero, Color.clear);
            root.GetComponent<Image>().raycastTarget = false;
            _rootRt = root.GetComponent<RectTransform>();

            _editFrame = InRaidOverlayEditFrame.Attach(
                _rootRt,
                _font,
                "Tasks",
                Loc.Eft("arena/merchants/task"),
                new Vector2(defX, defY),
                new Vector2(530f, 390f),
                new Vector2(220f, 120f),
                new Vector2(1200f, 900f),
                scaleContent: null,
                baseContentSize: null,
                onChanged: UpdateSideFromPosition,
                defaultFontSize: 18,
                minFont: 8,
                maxFont: 36,
                onFontChanged: ApplyFontSizeToChildren);

            // Outer-edge scrollbar (closer to screen edge: right on right side, left on left side)
            _scrollbarGo = new GameObject("RightScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            _scrollbarGo.transform.SetParent(root.transform, false);
            var sbrt = _scrollbarGo.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(1f, 0f);
            sbrt.anchorMax = new Vector2(1f, 1f);
            sbrt.pivot = new Vector2(1f, 0.5f);
            sbrt.anchoredPosition = Vector2.zero;
            sbrt.sizeDelta = new Vector2(14f, 0f);
            _scrollbarGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);

            var slide = new GameObject("SlidingArea", typeof(RectTransform));
            slide.transform.SetParent(_scrollbarGo.transform, false);
            var slrt = slide.GetComponent<RectTransform>();
            slrt.anchorMin = Vector2.zero;
            slrt.anchorMax = Vector2.one;
            slrt.offsetMin = Vector2.zero;
            slrt.offsetMax = Vector2.zero;

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(slide.transform, false);
            var hrt = handle.GetComponent<RectTransform>();
            hrt.anchorMin = Vector2.zero;
            hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero;
            hrt.offsetMax = Vector2.zero;
            var himg = handle.GetComponent<Image>();
            himg.color = new Color(0.95f, 0.95f, 0.95f, 0.85f);

            var sb = _scrollbarGo.GetComponent<Scrollbar>();
            sb.targetGraphic = himg;
            sb.handleRect = hrt;
            sb.direction = Scrollbar.Direction.BottomToTop;

            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            vpGo.transform.SetParent(root.transform, false);
            _viewportRt = vpGo.GetComponent<RectTransform>();
            _viewportRt.anchorMin = Vector2.zero;
            _viewportRt.anchorMax = Vector2.one;
            _viewportRt.offsetMin = Vector2.zero;
            _viewportRt.offsetMax = new Vector2(-18f, 0f);
            _viewportImg = vpGo.GetComponent<Image>();
            _viewportImg.color = Color.clear;
            _viewportImg.raycastTarget = false;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            _contentRt = contentGo.GetComponent<RectTransform>();
            _contentRt.anchorMin = new Vector2(0f, 1f);
            _contentRt.anchorMax = new Vector2(1f, 1f);
            _contentRt.pivot = new Vector2(0f, 1f);
            _contentRt.anchoredPosition = Vector2.zero;
            _contentRt.sizeDelta = Vector2.zero;

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(0, 0, 2, 2);
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scrollRect = vpGo.GetComponent<ScrollRect>();
            _scrollRect.viewport = _viewportRt;
            _scrollRect.content = _contentRt;
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.movementType = ScrollRect.MovementType.Clamped;
            _scrollRect.scrollSensitivity = 28f;
            _scrollRect.verticalScrollbar = sb;
            _scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            _scrollbarGo.SetActive(false);

            // Yellow quest-raid-items count button in front of the scrollbar
            var qBtnGo = new GameObject("QuestRaidCountBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            qBtnGo.transform.SetParent(root.transform, false);
            var qImg = qBtnGo.GetComponent<Image>();
            qImg.color = new Color(0f, 0f, 0f, 0.01f);
            var qBtn = qBtnGo.GetComponent<Button>();
            qBtn.transition = Selectable.Transition.None;
            qBtn.onClick.AddListener(ToggleQuestRaidItemsPopup);
            _questCountBtnGo = qBtnGo;

            _questCountTxt = FastMenuWidgets.CreateText(qBtnGo.transform, _font, "", TaskFontSize,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, new Color(1f, 0.98f, 0.88f, 1f));
            _questCountTxt.fontStyle = FontStyles.Bold;
            _questCountTxt.enableWordWrapping = false;
            _questCountTxt.overflowMode = TextOverflowModes.Overflow;
            if (_outlinedMat != null) _questCountTxt.fontSharedMaterial = _outlinedMat;
            _questCountTxt.raycastTarget = false;
            qBtnGo.SetActive(false);

            ApplySideLayout();
        }

        private void UpdateSideFromPosition()
        {
            if (_rootRt == null) return;
            float centerX = _rootRt.anchoredPosition.x + _rootRt.sizeDelta.x * 0.5f;
            bool nowRight = centerX >= 960f;
            if (nowRight != IsRightSide)
            {
                PlayerPrefs.SetInt("FastMenu_InRaidTasksRight", nowRight ? 1 : 0);
                ApplySideLayout();
            }
        }

        private void SaveTasksGeometry()
        {
            if (_rootRt == null) return;
            PlayerPrefs.SetFloat("FastMenu_TasksX", _rootRt.anchoredPosition.x);
            PlayerPrefs.SetFloat("FastMenu_TasksY", _rootRt.anchoredPosition.y);
            PlayerPrefs.SetFloat("FastMenu_TasksW", _rootRt.sizeDelta.x);
            PlayerPrefs.SetFloat("FastMenu_TasksH", _rootRt.sizeDelta.y);
            PlayerPrefs.Save();
        }

        private void ApplyFontSizeToChildren(int sz)
        {
            if (_contentRt != null)
            {
                foreach (var tmp in _contentRt.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (tmp != null) tmp.fontSize = sz;
                }
            }
            if (_questCountTxt != null)
                _questCountTxt.fontSize = sz;
            _layoutDirty = true;
        }

        private void ApplySideLayout()
        {
            if (_rootRt == null || _viewportRt == null || _scrollbarGo == null) return;
            bool right = IsRightSide;
            bool invOpen = InRaidInventoryHUD.IsOpen;

            bool hasQ = _lastQuestRaidCount > 0;
            var sbrt = _scrollbarGo.GetComponent<RectTransform>();
            if (sbrt != null)
            {
                sbrt.anchorMin = right ? new Vector2(1f, 0f) : new Vector2(0f, 0f);
                sbrt.anchorMax = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                sbrt.pivot = right ? new Vector2(1f, 0.5f) : new Vector2(0f, 0.5f);
                sbrt.anchoredPosition = Vector2.zero;
                sbrt.sizeDelta = new Vector2(14f, 0f);
                sbrt.offsetMin = new Vector2(sbrt.offsetMin.x, 0f);
                float sbTop = (invOpen ? 26f : 0f) + (hasQ ? 28f : 0f);
                sbrt.offsetMax = new Vector2(sbrt.offsetMax.x, -sbTop);
            }

            float vpSidePad = hasQ ? 28f : 18f;
            _viewportRt.offsetMin = right ? Vector2.zero : new Vector2(vpSidePad, 0f);
            _viewportRt.offsetMax = new Vector2(right ? -vpSidePad : 0f, invOpen ? -26f : 0f);

            if (_questCountBtnGo != null)
            {
                var qImgRay = _questCountBtnGo.GetComponent<Image>();
                if (qImgRay != null) qImgRay.raycastTarget = invOpen;
                var qrt = _questCountBtnGo.GetComponent<RectTransform>();
                qrt.anchorMin = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                qrt.anchorMax = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                qrt.pivot = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                qrt.sizeDelta = new Vector2(28f, 26f);
                qrt.anchoredPosition = new Vector2(0f, invOpen ? -26f : 0f);
                _questCountBtnGo.transform.SetAsLastSibling();
            }
            _layoutDirty = true;
        }

        private bool _lastInvOpen;
        private bool _layoutDirty = true;
        private bool _draggingScrollbar;

        private void Update()
        {
            if (Time.unscaledTime >= _nextRefreshAt)
            {
                _nextRefreshAt = Time.unscaledTime + 1f;
                RefreshTasks(force: false);
            }

            bool invOpen = InRaidInventoryHUD.IsOpen;
            if (!invOpen && _hoverPopup != null)
            {
                Destroy(_hoverPopup);
                _hoverPopup = null;
            }
            if (!invOpen && _questPopupBlocker != null)
                CloseQuestRaidItemsPopup();
            if (!invOpen) _draggingScrollbar = false;

            if (invOpen && _scrollRect != null && _contentRt != null && _viewportRt != null)
            {
                float maxScroll = _contentRt.rect.height - _viewportRt.rect.height;
                if (maxScroll > 2f)
                {
                    if (RectTransformUtility.RectangleContainsScreenPoint(_viewportRt, Input.mousePosition, null))
                    {
                        float wheel = Input.mouseScrollDelta.y;
                        if (Mathf.Abs(wheel) > 0.01f)
                            _scrollRect.verticalNormalizedPosition = Mathf.Clamp01(_scrollRect.verticalNormalizedPosition + (wheel * 64f) / maxScroll);
                    }
                    if (_scrollbarGo != null && _scrollbarGo.activeSelf)
                    {
                        var sbrt = _scrollbarGo.GetComponent<RectTransform>();
                        if (Input.GetMouseButtonDown(0) && sbrt != null && RectTransformUtility.RectangleContainsScreenPoint(sbrt, Input.mousePosition, null))
                            _draggingScrollbar = true;
                        if (Input.GetMouseButtonUp(0))
                            _draggingScrollbar = false;
                        if (_draggingScrollbar && Input.GetMouseButton(0) && sbrt != null &&
                            RectTransformUtility.ScreenPointToLocalPointInRectangle(sbrt, Input.mousePosition, null, out var lp))
                        {
                            float h = Math.Max(1f, sbrt.rect.height);
                            float norm = Mathf.Clamp01((lp.y - sbrt.rect.yMin) / h);
                            _scrollRect.verticalNormalizedPosition = norm;
                        }
                    }
                }
            }
            if (invOpen != _lastInvOpen || _layoutDirty)
            {
                _lastInvOpen = invOpen;
                _layoutDirty = false;
                _editFrame?.SetEditMode(invOpen);
                bool right = IsRightSide;
                float vpSidePad = _lastQuestRaidCount > 0 ? 28f : 18f;
                if (_viewportRt != null)
                {
                    _viewportRt.offsetMin = right ? Vector2.zero : new Vector2(vpSidePad, 0f);
                    _viewportRt.offsetMax = new Vector2(right ? -vpSidePad : 0f, 0f);
                }
                if (_scrollbarGo != null)
                {
                    var sbrtU = _scrollbarGo.GetComponent<RectTransform>();
                    if (sbrtU != null)
                    {
                        float sbTop = (invOpen ? 26f : 0f) + (_lastQuestRaidCount > 0 ? 28f : 0f);
                        sbrtU.offsetMax = new Vector2(sbrtU.offsetMax.x, -sbTop);
                    }
                }
                if (_questCountBtnGo != null)
                {
                    var qImgRay = _questCountBtnGo.GetComponent<Image>();
                    if (qImgRay != null) qImgRay.raycastTarget = invOpen;
                    var qrt = _questCountBtnGo.GetComponent<RectTransform>();
                    qrt.anchorMin = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                    qrt.anchorMax = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                    qrt.pivot = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                    qrt.anchoredPosition = new Vector2(0f, invOpen ? -26f : 0f);
                    _questCountBtnGo.transform.SetAsLastSibling();
                }
                if (_scrollRect != null) _scrollRect.enabled = invOpen;
                if (_viewportImg != null) _viewportImg.raycastTarget = invOpen;
                if (_scrollbarGo != null && _contentRt != null && _viewportRt != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRt);
                    bool overflow = _contentRt.rect.height > _viewportRt.rect.height + 2f;
                    _scrollbarGo.SetActive(invOpen && overflow);
                    var sbComp = _scrollbarGo.GetComponent<Scrollbar>();
                    if (sbComp != null) sbComp.interactable = invOpen;
                }
                if (_contentRt != null)
                {
                    foreach (var h in _contentRt.GetComponentsInChildren<InRaidQuestHover>(true))
                    {
                        if (h.HitTarget != null) h.HitTarget.raycastTarget = invOpen;
                    }
                }
            }
        }

        private static bool IsHiddenInRaidQuest(Quest q)
        {
            string tid = q.Template?.TraderId ?? "";
            if (tid == "6617beeaa9cfa777ca915b7c") return true; // Ref (Arena)
            string name = q.Template?.Name ?? "";
            string desc = q.Description ?? "";
            if (name.IndexOf("Оружейник", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Gunsmith", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (name.IndexOf("Арена", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Arena", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("PVE ZONE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("на Арене", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("CheckPoint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("LastHero", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        private static bool IsSameRaidLocation(string qLoc, string locId)
        {
            if (string.IsNullOrEmpty(locId) || string.IsNullOrEmpty(qLoc)) return true;
            if (string.Equals(qLoc, "any", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(qLoc, locId, StringComparison.OrdinalIgnoreCase)) return true;

            static string NormalizeLocAlias(string s)
            {
                if (s.Equals("Sandbox", StringComparison.OrdinalIgnoreCase) ||
                    s.Equals("Sandbox_high", StringComparison.OrdinalIgnoreCase) ||
                    s.Equals("653e6760052c01c1c805532f", StringComparison.OrdinalIgnoreCase) ||
                    s.Equals("65b8d6f5cdde2479cb2a3125", StringComparison.OrdinalIgnoreCase))
                    return "sandbox";
                if (s.Equals("factory4_day", StringComparison.OrdinalIgnoreCase) ||
                    s.Equals("factory4_night", StringComparison.OrdinalIgnoreCase) ||
                    s.Equals("55f2d3fd4bdc2d5f408b4567", StringComparison.OrdinalIgnoreCase) ||
                    s.Equals("59fc81d786f774390775787e", StringComparison.OrdinalIgnoreCase))
                    return "factory4";
                return s;
            }
            if (string.Equals(NormalizeLocAlias(qLoc), NormalizeLocAlias(locId), StringComparison.OrdinalIgnoreCase))
                return true;

            try
            {
                var locs = CustomDragState.EftSession?.LocationSettings?.locations?.Values;
                if (locs != null)
                {
                    foreach (var l in locs)
                    {
                        if (l == null) continue;
                        bool matchCur = string.Equals(l.Id, locId, StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(l._Id, locId, StringComparison.OrdinalIgnoreCase);
                        if (matchCur && (string.Equals(l.Id, qLoc, StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(l._Id, qLoc, StringComparison.OrdinalIgnoreCase)))
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private List<Item> GetCurrentQuestRaidItems()
        {
            var inv = Singleton<GameWorld>.Instantiated
                ? Singleton<GameWorld>.Instance?.MainPlayer?.InventoryController?.Inventory
                : CustomDragState.InvController?.Inventory;
            var qRaid = inv?.QuestRaidItems;
            if (qRaid == null) return new List<Item>();
            return qRaid.GetAllItems().Where(i => i != null && i != qRaid).ToList();
        }

        private void RefreshQuestRaidCountBadge()
        {
            var items = GetCurrentQuestRaidItems();
            int count = items.Count;
            if (count != _lastQuestRaidCount)
            {
                _lastQuestRaidCount = count;
                if (_questCountBtnGo != null) _questCountBtnGo.SetActive(count > 0);
                if (_questCountTxt != null) _questCountTxt.text = count > 0 ? count.ToString() : "";
                if (count == 0) CloseQuestRaidItemsPopup();
                ApplySideLayout();
            }
        }

        private void CloseQuestRaidItemsPopup()
        {
            if (_questPopupBlocker != null)
            {
                Destroy(_questPopupBlocker);
                _questPopupBlocker = null;
            }
            FastMenuWidgets.HideTooltip();
        }

        private void ToggleQuestRaidItemsPopup()
        {
            if (_questPopupBlocker != null)
            {
                CloseQuestRaidItemsPopup();
                return;
            }

            var items = GetCurrentQuestRaidItems();
            if (items.Count == 0) return;

            var blocker = FastMenuWidgets.CreateRect("QuestRaidPopupBlocker", transform, Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.01f));
            var blockerCanvas = blocker.AddComponent<Canvas>();
            blockerCanvas.overrideSorting = true;
            blockerCanvas.sortingOrder = 32755;
            blocker.AddComponent<GraphicRaycaster>();
            var bBtn = blocker.AddComponent<Button>();
            bBtn.transition = Selectable.Transition.None;
            bBtn.onClick.AddListener(CloseQuestRaidItemsPopup);
            _questPopupBlocker = blocker;

            bool right = IsRightSide;
            const float cell = 56f;
            const float gap = 4f;
            const float pad = 6f;
            int cols = Math.Min(6, items.Count);
            int rows = Math.Max(1, (int)Math.Ceiling(items.Count / (float)cols));
            float panelW = pad * 2f + cols * cell + Math.Max(0, cols - 1) * gap;
            float panelH = pad * 2f + rows * cell + Math.Max(0, rows - 1) * gap;

            var panel = FastMenuWidgets.CreatePanel("QuestRaidItemsPanel", blocker.transform,
                Vector2.zero, Vector2.zero,
                new Color(0.045f, 0.05f, 0.06f, 0.97f), FastMenuWidgets.BorderOlive);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.zero;
            prt.pivot = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            prt.sizeDelta = new Vector2(panelW, panelH);

            if (_questCountBtnGo != null)
            {
                var qrt = _questCountBtnGo.GetComponent<RectTransform>();
                Vector3[] corners = new Vector3[4];
                qrt.GetWorldCorners(corners);
                // corners: 0=BL, 1=TL, 2=TR, 3=BR
                Vector3 anchorCorner = right ? corners[1] : corners[2];
                float offsetX = right ? -6f : 6f;
                prt.position = new Vector3(anchorCorner.x + offsetX, anchorCorner.y, anchorCorner.z);
            }

            var glg = panel.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(cell, cell);
            glg.spacing = new Vector2(gap, gap);
            glg.padding = new RectOffset((int)pad, (int)pad, (int)pad, (int)pad);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = cols;
            glg.startCorner = right ? GridLayoutGroup.Corner.UpperRight : GridLayoutGroup.Corner.UpperLeft;
            glg.childAlignment = right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;

            foreach (var it in items)
            {
                var tile = FastMenuWidgets.CreatePanel($"QRItem_{it.Id}", panel.transform, Vector2.zero, Vector2.one,
                    FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform, new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f), Color.white);
                var iimg = iconGo.GetComponent<Image>();
                iimg.preserveAspect = true;
                iimg.raycastTarget = false;
                CustomDragState.BindItemIcon(iimg, it);
                FastMenuWidgets.AttachShortNameBadge(tile.transform, it, _font);

                var hov = tile.AddComponent<QuestRaidItemTileHover>();
                hov.Item = it;
                hov.CanvasRoot = transform;
                hov.Font = _font;
            }
        }

        private sealed class QuestRaidItemTileHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public Item? Item;
            public Transform? CanvasRoot;
            public TMP_FontAsset? Font;
            private bool _hovered;

            private void OnDisable()
            {
                if (_hovered)
                {
                    _hovered = false;
                    FastMenuWidgets.HideTooltip();
                }
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                _hovered = true;
                if (Item != null && CanvasRoot != null)
                    FastMenuWidgets.ShowTooltip(CanvasRoot, Font, Item, eventData.position, hideWeightAndRagfair: true, fontSize: Mathf.Max(12f, TaskFontSize));
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                _hovered = false;
                FastMenuWidgets.HideTooltip();
            }
        }

        private void RefreshTasks(bool force)
        {
            RefreshQuestRaidCountBadge();
            if (_contentRt == null) return;
            var qc = _questController ?? (Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer?.QuestController : null);
            if (qc?.Quests == null) return;
            _questController = qc;

            string locId = Singleton<GameWorld>.Instantiated ? (Singleton<GameWorld>.Instance?.LocationId ?? "") : "";
            var entries = new List<(Quest Quest, string Line)>();
            foreach (var q in qc.Quests)
            {
                if (q == null || q.QuestStatus != EQuestStatus.Started) continue;
                if (IsHiddenInRaidQuest(q)) continue;
                string qLoc = q.Template?.LocationId ?? "";
                if (!IsSameRaidLocation(qLoc, locId))
                    continue;

                if (q.Conditions == null || !q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var conds) || conds == null)
                    continue;

                string qName = Loc.QuestName(q);
                string qLocName = string.Equals(qLoc, "any", StringComparison.OrdinalIgnoreCase)
                    ? Loc.QuestLocationName(qLoc)
                    : CustomQuestsView.GetQuestZonesDisplay(q);
                if (qLocName.Length > 48)
                    qLocName = Loc.QuestLocationName(qLoc);
                string qDisplay = !string.IsNullOrEmpty(qLocName) ? $"[{qLocName}] {qName}" : qName;
                foreach (var cond in conds)
                {
                    if (cond == null || q.IsConditionDone(cond)) continue;
                    double cur = q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(cond, out var chk) ? chk.CurrentValue : 0;
                    string cTitle = Loc.ConditionText(cond);
                    entries.Add((q, $"[{qDisplay}] [{cur:0.#}/{cond.value:0.#}] {cTitle}"));
                }
            }

            string sig = string.Join("\n", entries.Select(e => e.Line));
            if (!force && sig == _lastSignature) return;
            _lastSignature = sig;

            for (int i = _contentRt.childCount - 1; i >= 0; i--)
                Destroy(_contentRt.GetChild(i).gameObject);

            bool invOpen = InRaidInventoryHUD.IsOpen;
            if (entries.Count == 0 && invOpen)
            {
                var emptyTxt = FastMenuWidgets.CreateText(_contentRt, _font,
                    Loc.T("Нет активных задач на этой локации", "No active tasks for this location"), 15f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextDim);
                if (_outlinedMat != null) emptyTxt.fontSharedMaterial = _outlinedMat;
                emptyTxt.enableWordWrapping = true;
                emptyTxt.raycastTarget = false;
                emptyTxt.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            int fSize = TaskFontSize;
            foreach (var (quest, line) in entries)
            {
                var txt = FastMenuWidgets.CreateText(_contentRt, _font, line, fSize,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, new Color(1f, 0.98f, 0.88f, 1f));
                txt.fontStyle = FontStyles.Bold;
                if (_outlinedMat != null) txt.fontSharedMaterial = _outlinedMat;
                txt.enableWordWrapping = true;
                txt.raycastTarget = invOpen;
                txt.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var qh = txt.gameObject.AddComponent<InRaidQuestHover>();
                qh.Quest = quest;
                qh.HitTarget = txt;
                qh.OnEnter = (qObj, pos) => ShowQuestHoverPopup(qObj, pos);
                qh.OnExit = HideQuestHoverPopup;
            }
            _layoutDirty = true;
        }

        private void HideQuestHoverPopup()
        {
            if (_hoverPopup != null)
            {
                Destroy(_hoverPopup);
                _hoverPopup = null;
            }
        }

        private void ShowQuestHoverPopup(Quest q, Vector2 screenPos)
        {
            if (!InRaidInventoryHUD.IsOpen || q == null) return;
            HideQuestHoverPopup();

            _hoverPopup = FastMenuWidgets.CreatePanel("InRaidQuestTooltip", transform,
                Vector2.zero, Vector2.zero,
                new Color(0.045f, 0.05f, 0.06f, 0.98f), FastMenuWidgets.BorderOlive);
            var hpCanvas = _hoverPopup.AddComponent<Canvas>();
            hpCanvas.overrideSorting = true;
            hpCanvas.sortingOrder = 32755;
            var prt = _hoverPopup.GetComponent<RectTransform>();
            prt.pivot = new Vector2(0f, 1f);
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.zero;
            prt.sizeDelta = new Vector2(460f, 360f);
            Vector2 hsc = FastMenuWidgets.GetCanvasScale(prt);
            float px = screenPos.x > Screen.width * 0.55f
                ? Math.Max(10f, screenPos.x - 478f * hsc.x)
                : Mathf.Clamp(screenPos.x + 18f * hsc.x, 10f, Math.Max(10f, Screen.width - 470f * hsc.x));
            float py = Mathf.Clamp(screenPos.y, 370f * hsc.y, Math.Max(370f * hsc.y, Screen.height - 10f));
            prt.position = new Vector2(px, py);
            foreach (var g in _hoverPopup.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;

            var vlg = _hoverPopup.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            _hoverPopup.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            float popFont = Mathf.Max(12f, TaskFontSize);
            var title = FastMenuWidgets.CreateText(_hoverPopup.transform, _font, Loc.QuestName(q), popFont + 2f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextGold);
            title.raycastTarget = false;
            title.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            string qDesc = !string.IsNullOrEmpty(q.Id) && Loc.TryEftRaw($"{q.Id} description", out var dLoc)
                ? dLoc
                : (q.Description ?? "");
            if (!string.IsNullOrEmpty(qDesc))
            {
                string desc = qDesc.Length > 260 ? qDesc[..260] + "..." : qDesc;
                var descTxt = FastMenuWidgets.CreateText(_hoverPopup.transform, _font, desc, popFont,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
                descTxt.enableWordWrapping = true;
                descTxt.raycastTarget = false;
                descTxt.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }

            if (q.Conditions != null && q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var conds) && conds != null)
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"<color=#E0C060>{Loc.T("ЗАДАЧИ:", "TASKS:")}</color>");
                foreach (var c in conds)
                {
                    if (c == null) continue;
                    bool done = q.IsConditionDone(c);
                    double cur = q.ProgressCheckers != null && q.ProgressCheckers.TryGetValue(c, out var chk) ? chk.CurrentValue : 0;
                    string cTitle = Loc.ConditionText(c);
                    string col = done ? "#7CC850" : "#D6D0B8";
                    string mark = done ? "✓" : "•";
                    sb.AppendLine($"<color={col}>{mark} [{cur:0.#}/{c.value:0.#}] {cTitle}</color>");
                }
                var condTxt = FastMenuWidgets.CreateText(_hoverPopup.transform, _font, sb.ToString().TrimEnd(), popFont,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
                condTxt.enableWordWrapping = true;
                condTxt.raycastTarget = false;
                condTxt.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }

            if (q.Template?.Rewards != null && q.Template.Rewards.TryGetValue(EQuestStatus.Success, out var rewards) && rewards != null && rewards.Count > 0)
            {
                var rewHdr = FastMenuWidgets.CreateText(_hoverPopup.transform, _font, $"<color=#E0C060>{Loc.T("НАГРАДА:", "REWARD:")}</color>", popFont,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextGold);
                rewHdr.raycastTarget = false;
                rewHdr.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var rewText = new System.Text.StringBuilder();
                var rewItems = new List<(Item Item, int Count)>();
                var factory = Singleton<ItemFactory>.Instance;

                foreach (var r in rewards)
                {
                    if (r == null) continue;
                    if (r.type == EFT.Quests.ERewardType.Experience)
                        rewText.AppendLine(Loc.T($"• Опыт: +{r.value:N0} XP", $"• Experience: +{r.value:N0} XP"));
                    else if (r.type == EFT.Quests.ERewardType.TraderStanding)
                        rewText.AppendLine(Loc.T($"• Репутация: +{r.value:0.##}", $"• Standing: +{r.value:0.##}"));
                    else if ((r.type == EFT.Quests.ERewardType.Item || r.type == EFT.Quests.ERewardType.Preset) && factory != null)
                    {
                        Item? it = null;
                        if (r.items != null && r.items.Length > 0 && !string.IsNullOrEmpty(r.items[0]?._tpl))
                            it = factory.CreateItem(MongoID.Generate(), r.items[0]._tpl, null);
                        else if (!string.IsNullOrEmpty(r.target))
                            it = factory.CreateItem(MongoID.Generate(), r.target, null);
                        if (it != null) rewItems.Add((it, Math.Max(1, (int)r.value)));
                    }
                }

                if (rewText.Length > 0)
                {
                    var rtTxt = FastMenuWidgets.CreateText(_hoverPopup.transform, _font, rewText.ToString().TrimEnd(), popFont,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
                    rtTxt.raycastTarget = false;
                    rtTxt.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                }

                if (rewItems.Count > 0)
                {
                    var iconsRow = FastMenuWidgets.CreateRect("RewardIcons", _hoverPopup.transform, Vector2.zero, Vector2.one, Color.clear);
                    iconsRow.GetComponent<Image>().raycastTarget = false;
                    var ile = iconsRow.AddComponent<LayoutElement>();
                    ile.preferredHeight = 56f;
                    ile.minHeight = 56f;
                    var hlg = iconsRow.AddComponent<HorizontalLayoutGroup>();
                    hlg.spacing = 6f;
                    hlg.childControlWidth = false;
                    hlg.childControlHeight = false;
                    hlg.childForceExpandWidth = false;
                    hlg.childForceExpandHeight = false;

                    foreach (var (it, cnt) in rewItems.Take(6))
                    {
                        var card = FastMenuWidgets.CreatePanel($"Rew_{it.Id}", iconsRow.transform, Vector2.zero, Vector2.one,
                            FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                        card.GetComponent<Image>().raycastTarget = false;
                        card.GetComponent<RectTransform>().sizeDelta = new Vector2(54f, 54f);
                        var ig = FastMenuWidgets.CreateRect("Icon", card.transform, new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.94f), Color.white);
                        var img = ig.GetComponent<Image>();
                        img.preserveAspect = true;
                        img.raycastTarget = false;
                        CustomDragState.BindItemIcon(img, it);
                        if (cnt > 1)
                        {
                            var ct = FastMenuWidgets.CreateText(card.transform, _font, cnt.ToString(), 12f,
                                new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.30f),
                                TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGold);
                            ct.raycastTarget = false;
                        }
                    }
                }
            }
        }
    }

    internal class InRaidQuestHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public Quest Quest = null!;
        public TextMeshProUGUI? HitTarget;
        public Action<Quest, Vector2>? OnEnter;
        public Action? OnExit;

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData) => OnEnter?.Invoke(Quest, eventData.position);
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData) => OnExit?.Invoke();
    }

    internal class InRaidExfilPrompt : MonoBehaviour
    {
        private static InRaidExfilPrompt? _instance;
        private static EFT.Interactive.ExfiltrationPoint? _activePoint;
        private static EFT.Interactive.TransitPoint? _activeTransitPoint;
        private static Player? _activePlayer;
        private static bool _isExtracting;
        private static bool _isPaidCarExtract;
        private static EFT.Interactive.ExfiltrationPoint? _activeCarPoint;
        private static float _carEndTime;
        private static float _extractEndTime;
        private static bool _transitStashInited;
        private static bool _isTransiting;
        private static float _transitEndTime;
        public static bool AllowManualExfil => _isExtracting || _isTransiting;
        public static bool IsInExfilZone => _activePoint != null;

        private GameObject _panelGo = null!;
        private TextMeshProUGUI _mainText = null!;
        private TextMeshProUGUI _subText = null!;
        private GameObject? _transitWinGo;
        private Button? _transitCommitBtn;
        private TextMeshProUGUI? _transitCommitTxt;
        private EFT.InventoryLogic.Stash? _transitStash;
        private RectTransform? _transitGridRt;
        private RectTransform? _transitPrevRt;
        private Image? _transitPrevImg;
        private EFT.InventoryLogic.Grid? _transitGrid;
        private float _transitCell = 52f;
        private EFT.Interactive.ExfiltrationPoint[]? _cachedPoints;
        private EFT.Interactive.TransitPoint[]? _cachedTransits;
        private EFT.GameWorld? _cachedWorld;
        private float _nextScanAt;

        public static void EnsureInitializedForRaid() => EnsureInstance();

        private static void EnsureInstance()
        {
            if (_instance != null) return;
            var host = new GameObject("FastMenuInRaidExfilPrompt");
            DontDestroyOnLoad(host);
            var canvas = host.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 350;
            var scaler = host.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            host.AddComponent<GraphicRaycaster>();
            _instance = host.AddComponent<InRaidExfilPrompt>();
            _instance.BuildUI();
        }

        private void BuildUI()
        {
            var font = FastMenuWidgets.GetTarkovFont();
            _panelGo = FastMenuWidgets.CreateRect("ExfilPromptPanel", transform,
                new Vector2(0.5f, 0.08f), new Vector2(0.5f, 0.08f), Color.clear);
            _panelGo.GetComponent<Image>().raycastTarget = false;
            var rt = _panelGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(680f, 64f);
            rt.anchoredPosition = Vector2.zero;

            _mainText = FastMenuWidgets.CreateText(_panelGo.transform, font, "", 17f,
                new Vector2(0.02f, 0.45f), new Vector2(0.98f, 0.96f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
            FastMenuWidgets.ApplyItemTextShadow(_mainText, font);
            _subText = FastMenuWidgets.CreateText(_panelGo.transform, font, "", 13.5f,
                new Vector2(0.02f, 0.04f), new Vector2(0.98f, 0.45f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
            FastMenuWidgets.ApplyItemTextShadow(_subText, font);
            _panelGo.SetActive(false);
        }

        public static void ResetState()
        {
            _activePoint = null;
            _activeTransitPoint = null;
            _activePlayer = null;
            _isExtracting = false;
            _isTransiting = false;
            _transitStashInited = false;
            InRaidInventoryHUD.ResetRaidSearchState();
            InRaidMagLoader.StopLoading();
            if (_instance != null)
            {
                if (_instance._transitWinGo != null) Destroy(_instance._transitWinGo);
                _instance._transitWinGo = null;
                _instance._transitGrid = null;
                _instance._transitStash = null;
                _instance._transitCommitBtn = null;
                _instance._transitCommitTxt = null;
                if (_instance._panelGo != null) _instance._panelGo.SetActive(false);
            }
        }

        public static void OnHudClosed()
        {
            if (_instance == null || _instance._transitWinGo == null) return;
            _instance.ReturnTransitGridItemsToPlayer();
            Destroy(_instance._transitWinGo);
            _instance._transitWinGo = null;
            _instance._transitGrid = null;
        }

        public static void OnEnterZone(EFT.Interactive.ExfiltrationPoint point, Player player)
        {
            if (point == null || player == null) return;
            EnsureInstance();
            _activePoint = point;
            _activePlayer = player;
            if (_activeCarPoint == point && Time.time < _carEndTime)
            {
                _isExtracting = true;
                _isPaidCarExtract = true;
                _extractEndTime = _carEndTime;
            }
            else
            {
                _isExtracting = false;
                _isPaidCarExtract = false;
            }
            _instance?.RefreshPromptText();
        }

        public static void OnExitZone(EFT.Interactive.ExfiltrationPoint point, Player player)
        {
            if (_activePoint != point) return;
            _activePoint = null;
            _isExtracting = false;
            _isPaidCarExtract = false;
            if (_activeTransitPoint == null && (_activeCarPoint == null || Time.time >= _carEndTime)) ResetState();
            else _instance?.RefreshPromptText();
        }

        public static void OnEnterTransitZone(EFT.Interactive.TransitPoint point, Player player)
        {
            if (point == null || player == null) return;
            EnsureInstance();
            _activeTransitPoint = point;
            _activePlayer = player;
            _instance?.RefreshPromptText();
        }

        public static void OnExitTransitZone(EFT.Interactive.TransitPoint point, Player player)
        {
            if (_activeTransitPoint != point) return;
            if (_isTransiting)
            {
                _isTransiting = false;
                try { if (point.Controller is EFT.ClientTransitController ctc) ctc.Cancel(player); } catch { }
            }
            _activeTransitPoint = null;
            if (_instance?._transitWinGo != null)
            {
                _instance.ReturnTransitGridItemsToPlayer();
                Destroy(_instance._transitWinGo);
            }
            if (_instance != null) { _instance._transitWinGo = null; _instance._transitGrid = null; }
            if (_activePoint == null) ResetState();
            else _instance?.RefreshPromptText();
        }

        private void RefreshPromptText()
        {
            if (_panelGo == null) return;
            if (_activeCarPoint != null && Time.time < _carEndTime && _activePoint != _activeCarPoint)
            {
                _panelGo.SetActive(true);
                string carName = !string.IsNullOrEmpty(_activeCarPoint.Settings?.Name)
                    ? Loc.Eft(_activeCarPoint.Settings.Name)
                    : (!string.IsNullOrEmpty(_activeCarPoint.Description) ? Loc.Eft(_activeCarPoint.Description) : Loc.Eft("CAR"));
                float remCar = Math.Max(0f, _carEndTime - Time.time);
                _mainText.text = Loc.T($"ТАКСИ УЕДЕТ ЧЕРЕЗ ({carName}): {remCar:0.0} сек", $"CAR DEPARTING IN ({carName}): {remCar:0.0}s");
                _mainText.color = new Color(0.95f, 0.30f, 0.28f, 1f);
                _subText.text = Loc.T("ВЕРНИТЕСЬ В ЗОНУ ДЛЯ ВЫХОДА", "RETURN TO EXTRACTION ZONE");
                _subText.color = FastMenuWidgets.TextGold;
                return;
            }
            if ((_activePoint == null && _activeTransitPoint == null) || _activePlayer == null)
            {
                _panelGo.SetActive(false);
                return;
            }
            _panelGo.SetActive(true);
            if (_activeTransitPoint != null && _activePoint == null)
            {
                string tLoc = !string.IsNullOrEmpty(_activeTransitPoint.parameters?.location)
                    ? Loc.Eft($"{_activeTransitPoint.parameters.location} Name")
                    : Loc.T("ПЕРЕХОД", "TRANSIT");
                if (_isTransiting)
                {
                    float rem = Math.Max(0f, _transitEndTime - Time.time);
                    _mainText.text = Loc.T($"ПЕРЕХОД ({tLoc}): {rem:0.0} сек", $"TRANSIT ({tLoc}): {rem:0.0}s");
                    _mainText.color = FastMenuWidgets.TextGreen;
                    _subText.text = Loc.T("ДЛЯ ОТМЕНЫ НАЖМИТЕ SHIFT+ENTER", "PRESS SHIFT+ENTER TO CANCEL");
                    _subText.color = FastMenuWidgets.TextGold;
                }
                else
                {
                    _mainText.text = Loc.T($"ЗДЕСЬ ПЕРЕХОД ({tLoc}).", $"TRANSIT POINT ({tLoc}).");
                    _mainText.color = FastMenuWidgets.TextGold;
                    _subText.text = Loc.T("НАЖМИТЕ SHIFT+ENTER ДЛЯ ПЕРЕДАЧИ ПРЕДМЕТОВ И ПЕРЕХОДА", "PRESS SHIFT+ENTER TO TRANSFER ITEMS & TRANSIT");
                    _subText.color = FastMenuWidgets.TextBeige;
                }
                return;
            }

            string exitName = !string.IsNullOrEmpty(_activePoint!.Settings?.Name)
                ? Loc.Eft(_activePoint.Settings.Name)
                : (!string.IsNullOrEmpty(_activePoint.Description) ? Loc.Eft(_activePoint.Description) : Loc.Eft("Exit"));
            bool available = _activePoint.Status != EFT.Interactive.EExfiltrationStatus.NotPresent &&
                             !_activePoint.UnmetRequirements(_activePlayer).Any();

            if (_isExtracting)
            {
                float rem = Math.Max(0f, _extractEndTime - Time.time);
                _mainText.text = Loc.T($"ВЫХОД ({exitName}): {rem:0.0} сек", $"EXTRACTION ({exitName}): {rem:0.0}s");
                _mainText.color = FastMenuWidgets.TextGreen;
                bool noCancel = _isPaidCarExtract || _activePoint.TransferItemRequirement != null;
                _subText.text = noCancel ? Loc.T("ОПЛАЧЕНО — ОТМЕНА НЕВОЗМОЖНА", "PAID — CANNOT CANCEL") : Loc.T("ДЛЯ ОТМЕНЫ НАЖМИТЕ ENTER", "PRESS ENTER TO CANCEL");
                _subText.color = FastMenuWidgets.TextGold;
            }
            else
            {
                _mainText.text = Loc.T($"ЗДЕСЬ ЗОНА ВЫХОДА ({exitName}).", $"EXTRACTION ZONE ({exitName}).");
                _mainText.color = FastMenuWidgets.TextGold;
                if (available)
                {
                    _subText.text = _activeTransitPoint != null
                        ? Loc.T("ENTER — ВЫХОД  |  SHIFT+ENTER — ПЕРЕХОД", "ENTER — EXTRACT  |  SHIFT+ENTER — TRANSIT")
                        : Loc.T("ЕСЛИ ХОТИТЕ ВЫЙТИ, НАЖМИТЕ ENTER", "PRESS ENTER TO EXTRACT");
                    _subText.color = FastMenuWidgets.TextBeige;
                }
                else
                {
                    var unmet = _activePoint.UnmetRequirements(_activePlayer).ToList();
                    var tir = unmet.OfType<EFT.Interactive.TransferItemRequirement>().FirstOrDefault();
                    if (_activePoint.Status != EFT.Interactive.EExfiltrationStatus.NotPresent && unmet.Count == 1 && tir != null)
                    {
                        long have = _activePlayer!.InventoryController?.Inventory?.Equipment?
                            .GetAllItems()
                            .Where(i => i != null && i.StringTemplateId == tir.Id)
                            .Sum(i => (long)i.StackObjectsCount) ?? 0;
                        if (have >= tir.Count)
                        {
                            _subText.text = Loc.T($"НАЖМИТЕ ENTER ДЛЯ ОПЛАТЫ И ВЫХОДА ({tir.Count:N0} ₽)", $"PRESS ENTER TO PAY & EXTRACT ({tir.Count:N0} ₽)");
                            _subText.color = FastMenuWidgets.TextGold;
                        }
                        else
                        {
                            _subText.text = Loc.T($"НЕ ХВАТАЕТ ДЕНЕГ ({have:N0} / {tir.Count:N0} ₽)", $"NOT ENOUGH MONEY ({have:N0} / {tir.Count:N0} ₽)");
                            _subText.color = new Color(0.92f, 0.35f, 0.32f, 1f);
                        }
                    }
                    else
                    {
                        _subText.text = Loc.T("ВЫХОД НЕДОСТУПЕН (НЕ ВЫПОЛНЕНЫ ТРЕБОВАНИЯ)", "EXTRACTION UNAVAILABLE (REQUIREMENTS NOT MET)");
                        _subText.color = new Color(0.92f, 0.35f, 0.32f, 1f);
                    }
                }
            }
        }

        private void OpenTransitTransferWindow()
        {
            if (_activeTransitPoint == null || _activePlayer == null) return;
            var tc = _activeTransitPoint.Controller;
            var tic = tc?.TransferItemsController;
            if (!_transitStashInited)
            {
                try { tic?.InitPlayerStash(_activePlayer); } catch { }
                _transitStashInited = true;
            }
            var transferStash = tic?.GetOrAddTransferContainer(_activePlayer.ProfileId);
            if (transferStash?.Grid == null) return;
            _transitStash = transferStash;

            try
            {
                var origSz = tic!.GetGridSize(_activePlayer.Profile);
                int ox = Mathf.RoundToInt(origSz.x);
                int oy = Mathf.RoundToInt(origSz.y);
                if (ox > 0 && oy > 0)
                    transferStash.Grid.ClampSize(ox, oy);
            }
            catch { }

            var invCtrl = _activePlayer.InventoryController;
            if (invCtrl == null) return;

            if (!InRaidInventoryHUD.IsOpen)
            {
                var gpo = _activePlayer.GetComponent<GamePlayerOwner>() ?? UnityEngine.Object.FindObjectOfType<GamePlayerOwner>();
                if (gpo != null)
                {
                    try { gpo.ShowInventoryScreenLoot(null!, () => { }, false); } catch { }
                }
                if (!InRaidInventoryHUD.IsOpen)
                    InRaidInventoryHUD.Show(_activePlayer.HealthController, invCtrl, null, _activePlayer.QuestController);
            }

            _transitGrid = transferStash.Grid;
            _transitCell = CustomDragState.CurrentStashCellSize > 10f ? CustomDragState.CurrentStashCellSize : 52f;
            RebuildTransitWindow();
        }

        private readonly List<(Item Item, int X, int Y, ItemRotation Rot)> _reservedTransitItems = new();

        public static void RefreshTransitWindowIfOpen()
        {
            if (_instance != null && _instance._transitWinGo != null)
                _instance.RebuildTransitWindow();
        }

        private void RebuildTransitWindow()
        {
            if (_transitWinGo != null) Destroy(_transitWinGo);
            if (_transitGrid == null || _activeTransitPoint == null || _activePlayer == null) return;

            var invCtrl = _activePlayer.InventoryController;
            var font = FastMenuWidgets.GetTarkovFont();

            float cell = _transitCell;
            int cols = Math.Max(1, _transitGrid.GridWidth);
            int rows = Math.Max(1, _transitGrid.GridHeight);
            float gridW = cols * cell;
            float gridH = rows * cell;
            float winW = gridW + 16f;
            float winH = 28f + gridH + 42f + 14f;

            var parentRoot = InRaidInventoryHUD.RootTransform ?? transform;
            _transitWinGo = FastMenuWidgets.CreatePanel("TransitTransferWindow", parentRoot,
                new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.62f),
                new Color(0.04f, 0.045f, 0.05f, 0.96f), FastMenuWidgets.BorderOlive);
            var wrt = _transitWinGo.GetComponent<RectTransform>();
            wrt.sizeDelta = new Vector2(winW, winH);
            wrt.anchoredPosition = Vector2.zero;

            var header = FastMenuWidgets.CreatePanel("Header", _transitWinGo.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.08f, 0.085f, 0.095f, 0.98f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -26f);
            hrt.offsetMax = Vector2.zero;
            header.AddComponent<CustomWindowDragHeader>().TargetWindow = wrt;
            _transitWinGo.AddComponent<BringWindowToFrontOnDown>().TargetWindow = wrt;

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, font, "X", 12f,
                FastMenuWidgets.BtnDanger, Color.white, CancelTransitWindow);
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(1f, 0.10f);
            crt.anchorMax = new Vector2(1f, 0.90f);
            crt.pivot = new Vector2(1f, 0.5f);
            crt.offsetMin = new Vector2(-26f, 0f);
            crt.offsetMax = new Vector2(-3f, 0f);

            var gridGo = FastMenuWidgets.CreatePanel("TransitGrid", _transitWinGo.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Color.white, FastMenuWidgets.BorderOlive);
            _transitGridRt = gridGo.GetComponent<RectTransform>();
            _transitGridRt.pivot = new Vector2(0f, 1f);
            _transitGridRt.anchoredPosition = new Vector2(8f, -32f);
            _transitGridRt.sizeDelta = new Vector2(gridW, gridH);
            var gImg = gridGo.GetComponent<Image>();
            gImg.sprite = CustomDragState.GetGridCellSprite();
            gImg.type = Image.Type.Tiled;
            gImg.pixelsPerUnitMultiplier = 64f / cell;

            var prevGo = new GameObject("DropPreview", typeof(RectTransform), typeof(Image));
            prevGo.transform.SetParent(_transitGridRt, false);
            _transitPrevRt = prevGo.GetComponent<RectTransform>();
            _transitPrevRt.anchorMin = new Vector2(0f, 1f);
            _transitPrevRt.anchorMax = new Vector2(0f, 1f);
            _transitPrevRt.pivot = new Vector2(0f, 1f);
            _transitPrevImg = prevGo.GetComponent<Image>();
            _transitPrevImg.raycastTarget = false;
            prevGo.SetActive(false);

            gridGo.AddComponent<CustomDropZone>().OnDropAction = ped =>
            {
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null || invCtrl == null || _transitGrid == null) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_transitGridRt, ped.position, ped.pressEventCamera, out var lp))
                    return;
                var rot = CustomDragState.DragRotation;
                var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, cell, _transitGrid.GridWidth, _transitGrid.GridHeight, dragged, rot);
                var sz = dragged.CalculateCellSize();
                int rw = rot == ItemRotation.Horizontal ? sz.X : sz.Y;
                int rh = rot == ItemRotation.Horizontal ? sz.Y : sz.X;
                if (tx < 0 || ty < 0 || tx + rw > _transitGrid.GridWidth || ty + rh > _transitGrid.GridHeight) return;
                if (!_transitGrid.HasFreeSpace(dragged, new LocationInGrid(tx, ty, rot))) return;

                foreach (var res in _reservedTransitItems)
                {
                    if (res.Item == dragged) continue;
                    var rsz = res.Item.CalculateCellSize();
                    int ow = res.Rot == ItemRotation.Horizontal ? rsz.X : rsz.Y;
                    int oh = res.Rot == ItemRotation.Horizontal ? rsz.Y : rsz.X;
                    bool overlap = tx < res.X + ow && tx + rw > res.X && ty < res.Y + oh && ty + rh > res.Y;
                    if (overlap) return;
                }

                _reservedTransitItems.RemoveAll(r => r.Item == dragged);
                _reservedTransitItems.Add((dragged, tx, ty, rot));
                CustomDragState.EndDrag();
                RebuildTransitWindow();
                CustomDragState.OnRefreshRequested?.Invoke();
            };

            foreach (var res in _reservedTransitItems.ToList())
            {
                var it = res.Item;
                if (it == null || it.Parent == null) { _reservedTransitItems.Remove(res); continue; }
                var sz = it.CalculateCellSize();
                int cw = res.Rot == ItemRotation.Horizontal ? sz.X : sz.Y;
                int ch = res.Rot == ItemRotation.Horizontal ? sz.Y : sz.X;

                var tile = FastMenuWidgets.CreatePanel($"TRes_{it.Id}", _transitGridRt,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Color(0.08f, 0.14f, 0.09f, 0.94f), FastMenuWidgets.TextGreen);
                var trt = tile.GetComponent<RectTransform>();
                trt.pivot = new Vector2(0f, 1f);
                trt.anchoredPosition = new Vector2(res.X * cell, -res.Y * cell);
                trt.sizeDelta = new Vector2(cw * cell, ch * cell);

                var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                    new Vector2(0.05f, 0.14f), new Vector2(0.95f, 0.95f), Color.white);
                var irt = iconGo.GetComponent<RectTransform>();
                FastMenuWidgets.ApplyIconRotation(irt, res.Rot, cw, ch, cell);
                var iimg = iconGo.GetComponent<Image>();
                iimg.preserveAspect = true;
                iimg.raycastTarget = false;
                CustomDragState.BindItemIcon(iimg, it);

                FastMenuWidgets.CreateText(tile.transform, font, Loc.T("В СХРОН", "TO STASH"), 12f,
                    new Vector2(0.04f, 0.01f), new Vector2(0.96f, 0.22f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextGreen);

                var capItem = it;
                var btn = tile.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() =>
                {
                    _reservedTransitItems.RemoveAll(r => r.Item == capItem);
                    RebuildTransitWindow();
                    CustomDragState.OnRefreshRequested?.Invoke();
                });
            }

            foreach (var kv in _transitGrid.ItemCollection)
            {
                var it = kv.Key;
                var loc = kv.Value;
                if (it == null || loc == null) continue;
                var sz = it.CalculateCellSize();
                int cw = loc.r == ItemRotation.Horizontal ? sz.X : sz.Y;
                int ch = loc.r == ItemRotation.Horizontal ? sz.Y : sz.X;

                var tile = FastMenuWidgets.CreatePanel($"TItem_{it.Id}", _transitGridRt,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    FastMenuWidgets.GetItemTileBackgroundColor(it), FastMenuWidgets.GetItemBorderColor(it));
                var trt = tile.GetComponent<RectTransform>();
                trt.pivot = new Vector2(0f, 1f);
                trt.anchoredPosition = new Vector2(loc.x * cell, -loc.y * cell);
                trt.sizeDelta = new Vector2(cw * cell, ch * cell);

                var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                    new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), Color.white);
                var irt = iconGo.GetComponent<RectTransform>();
                FastMenuWidgets.ApplyIconRotation(irt, loc.r, cw, ch, cell);
                var iimg = iconGo.GetComponent<Image>();
                iimg.preserveAspect = true;
                iimg.raycastTarget = false;
                CustomDragState.BindItemIcon(iimg, it);

                var drag = tile.AddComponent<CustomDraggableItem>();
                drag.Item = it;
                drag.Rotation = loc.r;
                drag.IconImage = iimg;
                drag.CanvasRoot = InRaidInventoryHUD.RootTransform ?? transform;
                drag.InvController = invCtrl;
                drag.Font = font;
            }

            _transitCommitBtn = FastMenuWidgets.CreateButton(_transitWinGo.transform, font, Loc.T("СОВЕРШИТЬ ПЕРЕХОД", "TRANSIT"), 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, CommitTransit);
            _transitCommitTxt = _transitCommitBtn.GetComponentInChildren<TextMeshProUGUI>();
            var cbrt = _transitCommitBtn.GetComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0f, 0f);
            cbrt.anchorMax = new Vector2(1f, 0f);
            cbrt.pivot = new Vector2(0.5f, 0f);
            cbrt.offsetMin = new Vector2(8f, 6f);
            cbrt.offsetMax = new Vector2(-8f, 38f);
            UpdateTransitCommitButton();
        }

        private int GetTransitTransferFee()
        {
            var tic = _activeTransitPoint?.Controller?.TransferItemsController;
            if (tic == null || _activePlayer == null) return 0;
            try
            {
                int total = 0;
                if (_transitStash != null && _transitStash.Grid != null && _transitStash.Grid.ItemCollection.Count > 0)
                    total += Math.Max(0, tic.GetGridItemsPrice(_transitStash));

                if (_reservedTransitItems.Count > 0)
                {
                    var equip = _activePlayer.InventoryController?.Inventory?.Equipment;
                    var equipIds = equip != null
                        ? new HashSet<string>(equip.GetAllItems().Where(i => i != null).Select(i => i.Id))
                        : null;
                    var hb = Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instantiated
                        ? Comfort.Common.Singleton<EFT.HandBook.Handbook>.Instance
                        : null;
                    int basePrice = 0;
                    foreach (var res in _reservedTransitItems)
                    {
                        if (res.Item == null || (equipIds != null && !equipIds.Contains(res.Item.Id))) continue;
                        if (hb != null)
                        {
                            foreach (var sub in res.Item.GetAllItems())
                            {
                                if (sub == null) continue;
                                double p = hb.GetBasePrice(sub.TemplateId);
                                if (p <= 0 && sub.Template != null) p = sub.Template.CreditsPrice;
                                basePrice += (int)Math.Round(Math.Max(0, p) * Math.Max(1, sub.StackObjectsCount));
                            }
                        }
                    }
                    if (basePrice > 0)
                        total += Math.Max(0, tic.CalculateServicePrice(_activePlayer.ProfileId, tic.ServiceType, basePrice));
                }
                return total;
            }
            catch { return 0; }
        }

        private long GetPlayerRoublesInRaid()
        {
            var equip = _activePlayer?.InventoryController?.Inventory?.Equipment;
            if (equip == null) return 0;
            return equip.GetAllItems()
                .Where(i => i != null && i.StringTemplateId == "5449016a4bdc2d6f028b456f")
                .Sum(i => (long)i.StackObjectsCount);
        }

        private bool TryPayTransitFee(int fee)
        {
            if (fee <= 0) return true;
            var invCtrl = _activePlayer?.InventoryController;
            var equip = invCtrl?.Inventory?.Equipment;
            if (invCtrl == null || equip == null) return false;
            var stacks = equip.GetAllItems()
                .Where(i => i != null && i.StringTemplateId == "5449016a4bdc2d6f028b456f" && i.StackObjectsCount > 0)
                .OrderBy(i => i.StackObjectsCount)
                .ToList();
            if (stacks.Sum(s => (long)s.StackObjectsCount) < fee) return false;

            int rem = fee;
            foreach (var st in stacks)
            {
                if (rem <= 0) break;
                int take = Math.Min(rem, st.StackObjectsCount);
                if (take >= st.StackObjectsCount)
                {
                    var rm = ItemManipulator.Remove(st, invCtrl, true);
                    if (rm.Succeeded)
                    {
                        _ = invCtrl.TryRunNetworkTransaction(rm, null);
                        rem -= take;
                    }
                }
                else
                {
                    var sp = ItemManipulator.SplitToNowhere(st, take, invCtrl, invCtrl, true);
                    if (sp.Succeeded)
                    {
                        _ = invCtrl.TryRunNetworkTransaction(sp, null);
                        rem -= take;
                    }
                    else
                    {
                        st.StackObjectsCount -= take;
                        st.RaiseRefreshEvent(true, true);
                        rem -= take;
                    }
                }
            }
            return rem <= 0;
        }

        private void UpdateTransitCommitButton()
        {
            if (_transitCommitBtn == null || _transitCommitTxt == null) return;
            int fee = GetTransitTransferFee();
            long rub = GetPlayerRoublesInRaid();
            bool enough = rub >= fee;
            _transitCommitBtn.interactable = enough;
            var img = _transitCommitBtn.GetComponent<Image>();
            if (fee <= 0)
            {
                _transitCommitTxt.text = Loc.T("СОВЕРШИТЬ ПЕРЕХОД (бесплатно)", "TRANSIT (free)");
                _transitCommitTxt.color = FastMenuWidgets.TextGold;
                if (img != null) img.color = FastMenuWidgets.BtnActive;
            }
            else if (enough)
            {
                _transitCommitTxt.text = Loc.T($"СОВЕРШИТЬ ПЕРЕХОД ({fee:N0} ₽)", $"TRANSIT ({fee:N0} ₽)");
                _transitCommitTxt.color = FastMenuWidgets.TextGold;
                if (img != null) img.color = FastMenuWidgets.BtnActive;
            }
            else
            {
                _transitCommitTxt.text = Loc.T($"НЕ ХВАТАЕТ ДЕНЕГ ({rub:N0} / {fee:N0} ₽)", $"NOT ENOUGH MONEY ({rub:N0} / {fee:N0} ₽)");
                _transitCommitTxt.color = new Color(1f, 0.55f, 0.55f, 1f);
                if (img != null) img.color = FastMenuWidgets.BtnDanger;
            }
        }

        private void ReturnTransitGridItemsToPlayer()
        {
            if (_transitGrid == null || _activePlayer?.InventoryController == null) return;
            var invCtrl = _activePlayer.InventoryController;
            var equip = invCtrl.Inventory?.Equipment;
            if (equip == null) return;
            var items = _transitGrid.Items.Where(x => x != null).ToList();
            foreach (var it in items)
            {
                bool returned = false;
                foreach (var st in new[] { EquipmentSlot.Backpack, EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.SecuredContainer })
                {
                    if (equip.GetSlot(st)?.ContainedItem is CompoundItem container && container.Grids != null)
                    {
                        foreach (var g in container.Grids)
                        {
                            if (g != null && g.TryFindLocationForItem(it, out var addr) && CustomDragState.TryMove(invCtrl, it, addr, skipRefresh: true))
                            {
                                returned = true;
                                break;
                            }
                        }
                    }
                    if (returned) break;
                }
            }
        }

        private void CancelTransitWindow()
        {
            if (_transitWinGo != null) Destroy(_transitWinGo);
            _transitWinGo = null;
            _transitGrid = null;
            _isTransiting = false;
            try { if (_activeTransitPoint?.Controller is EFT.ClientTransitController ctc && _activePlayer != null) ctc.Cancel(_activePlayer); } catch { }
            if (InRaidInventoryHUD.IsOpen) InRaidInventoryHUD.CloseHUD();
            RefreshPromptText();
        }

        private void CommitTransit()
        {
            if (_activeTransitPoint == null || _activePlayer == null) return;
            int fee = GetTransitTransferFee();
            if (GetPlayerRoublesInRaid() < fee)
            {
                UpdateTransitCommitButton();
                return;
            }
            if (_transitWinGo != null) Destroy(_transitWinGo);
            _transitWinGo = null;
            _transitGrid = null;
            if (InRaidInventoryHUD.IsOpen) InRaidInventoryHUD.CloseHUD();
            StartTransitCountdown();
        }

        private bool _transitTransferCommitted;

        private void StartTransitCountdown()
        {
            if (_activeTransitPoint == null || _activePlayer == null) return;
            var pt = _activeTransitPoint;
            float dur = Math.Max(1.0f, pt.parameters?.time ?? 5f);
            _isTransiting = true;
            _transitTransferCommitted = false;
            _transitEndTime = Time.time + dur;
            RefreshPromptText();
        }

        private void Update()
        {
            if (!CustomDragState.IsActuallyInRaid)
            {
                _cachedPoints = null;
                _cachedTransits = null;
                _cachedWorld = null;
                if (_panelGo != null && _panelGo.activeSelf) _panelGo.SetActive(false);
                return;
            }

            var gw = Comfort.Common.Singleton<EFT.GameWorld>.Instantiated ? Comfort.Common.Singleton<EFT.GameWorld>.Instance : null;
            var mainPlayer = gw?.MainPlayer;
            if (mainPlayer == null)
            {
                InRaidInventoryHUD.CleanupAllRaidOverlays();
                return;
            }

            if (!InRaidPauseOverlay.IsOpen && Input.GetKeyDown(KeyCode.O))
                InRaidMinimalHud.ToggleExtractsPanel();

            var selGo = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            bool typingInField = selGo != null && selGo.GetComponent<TMP_InputField>() != null;
            if (!InRaidPauseOverlay.IsOpen && !typingInField && Input.GetKeyDown(KeyCode.R) &&
                !InRaidMagLoader.IsLoading &&
                (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) &&
                !Input.GetKey(KeyCode.W) && !Input.GetKey(KeyCode.A) && !Input.GetKey(KeyCode.S) && !Input.GetKey(KeyCode.D) &&
                !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl) &&
                !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt) &&
                !Input.GetKey(KeyCode.Space) && !Input.GetKey(KeyCode.C) &&
                !Input.GetKey(KeyCode.Q) && !Input.GetKey(KeyCode.E) &&
                !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
            {
                InRaidMagLoader.TryQuickLoadHeldWeapon(mainPlayer);
            }

            if (!InRaidPauseOverlay.IsOpen && !typingInField &&
                !CustomSettingsView.IsListeningForKey &&
                Input.GetKeyDown(FastMenuPlugin.MagazinePresetQuickLoadKey.Value) &&
                !InRaidMagLoader.IsLoading)
            {
                MagazinePresetController.TryQuickLoadByActivePreset(mainPlayer);
            }

            InRaidMinimalHud.EnsureAndTick(mainPlayer);

            if (!InRaidInventoryHUD.IsOpen &&
                FastMenuPlugin.GetFloorVicinityMode() != 0 &&
                !InRaidPauseOverlay.IsOpen &&
                !CustomSettingsView.IsListeningForKey &&
                Input.GetKeyDown(FastMenuPlugin.FloorVicinityKey.Value))
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                var sel = es != null ? es.currentSelectedGameObject : null;
                if (sel == null || sel.GetComponent<TMP_InputField>() == null)
                    InRaidInventoryHUD.ShowFloorVicinity(mainPlayer);
            }

            if (_transitWinGo != null && _transitGrid != null && _transitGridRt != null && _transitPrevRt != null && _transitPrevImg != null)
            {
                var dragged = CustomDragState.DraggedItem;
                if (dragged == null ||
                    !FastMenuWidgets.IsPointerOverGridOrDescendant(_transitGridRt) ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(_transitGridRt, Input.mousePosition, null, out var lp) ||
                    lp.x < 0 || lp.x > _transitGrid.GridWidth * _transitCell || lp.y > 0 || -lp.y > _transitGrid.GridHeight * _transitCell)
                {
                    if (_transitPrevRt.gameObject.activeSelf) _transitPrevRt.gameObject.SetActive(false);
                }
                else
                {
                    var (tx, ty) = CustomDragState.ComputeTopLeftCell(lp, _transitCell, _transitGrid.GridWidth, _transitGrid.GridHeight, dragged, CustomDragState.DragRotation);
                    var sz = dragged.CalculateCellSize();
                    int w = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.X : sz.Y;
                    int h = CustomDragState.DragRotation == ItemRotation.Horizontal ? sz.Y : sz.X;
                    var addr = _transitGrid.CreateItemAddress(new LocationInGrid(tx, ty, CustomDragState.DragRotation));
                    bool valid = CustomDragState.TryMove(mainPlayer.InventoryController, dragged, addr, simulate: true);
                    _transitPrevRt.gameObject.SetActive(true);
                    _transitPrevRt.SetAsLastSibling();
                    _transitPrevRt.anchoredPosition = new Vector2(tx * _transitCell, -ty * _transitCell);
                    _transitPrevRt.sizeDelta = new Vector2(w * _transitCell, h * _transitCell);
                    _transitPrevImg.color = valid ? new Color(0.18f, 0.72f, 0.25f, 0.35f) : new Color(0.82f, 0.18f, 0.18f, 0.35f);
                }
            }

            if (_activePoint == null && Time.unscaledTime >= _nextScanAt)
            {
                _nextScanAt = Time.unscaledTime + 0.35f;
                if (_cachedWorld != gw || _cachedPoints == null)
                {
                    _cachedWorld = gw;
                    _cachedPoints = UnityEngine.Object.FindObjectsOfType<EFT.Interactive.ExfiltrationPoint>();
                    _cachedTransits = UnityEngine.Object.FindObjectsOfType<EFT.Interactive.TransitPoint>();
                }
                if (_cachedPoints != null)
                {
                    foreach (var pt in _cachedPoints)
                    {
                        if (pt == null || pt.Status == EFT.Interactive.EExfiltrationStatus.NotPresent) continue;
                        if (!pt.InfiltrationMatch(mainPlayer)) continue;
                        if (pt.Entered != null && pt.Entered.Contains(mainPlayer))
                        {
                            OnEnterZone(pt, mainPlayer);
                            break;
                        }
                    }
                }
                if (_cachedTransits != null)
                {
                    if (_activeTransitPoint == null)
                    {
                        foreach (var tp in _cachedTransits)
                        {
                            if (tp == null || !tp.Enabled) continue;
                            if (Vector3.Distance(tp.transform.position, mainPlayer.Position) <= 5f)
                            {
                                OnEnterTransitZone(tp, mainPlayer);
                                break;
                            }
                        }
                    }
                    else if (Vector3.Distance(_activeTransitPoint.transform.position, mainPlayer.Position) > 6.5f)
                    {
                        OnExitTransitZone(_activeTransitPoint, mainPlayer);
                    }
                }
            }

            if (_activeCarPoint != null && Time.time >= _carEndTime && _activePoint != _activeCarPoint)
            {
                _activeCarPoint = null;
                _carEndTime = 0f;
                RefreshPromptText();
            }

            if ((_activePoint == null && _activeTransitPoint == null && (_activeCarPoint == null || Time.time >= _carEndTime)) || _activePlayer == null)
            {
                if (_panelGo != null && _panelGo.activeSelf) _panelGo.SetActive(false);
                return;
            }

            if (_activePoint != null && _activePoint.Entered != null && !_activePoint.Entered.Contains(_activePlayer))
            {
                OnExitZone(_activePoint, _activePlayer);
                return;
            }

            if (_isTransiting && !_transitTransferCommitted && _activeTransitPoint != null && _activePlayer != null &&
                Time.time >= _transitEndTime - 1.5f)
            {
                _transitTransferCommitted = true;
                int fee = GetTransitTransferFee();
                if (GetPlayerRoublesInRaid() < fee)
                {
                    _isTransiting = false;
                    try { if (_activeTransitPoint.Controller is EFT.ClientTransitController ctc) ctc.Cancel(_activePlayer); } catch { }
                    RefreshPromptText();
                    OpenTransitTransferWindow();
                    return;
                }

                var invCtrl = _activePlayer.InventoryController;
                var transitGrid = _transitStash?.Grid;
                if (invCtrl != null && transitGrid != null && _reservedTransitItems.Count > 0)
                {
                    var playerItems = new HashSet<string>(invCtrl.Inventory.Equipment.GetAllItems().Where(i => i != null).Select(i => i.Id));
                    foreach (var res in _reservedTransitItems.ToList())
                    {
                        if (res.Item == null || !playerItems.Contains(res.Item.Id)) continue;
                        var addr = transitGrid.CreateItemAddress(new LocationInGrid(res.X, res.Y, res.Rot));
                        if (!CustomDragState.TryMove(invCtrl, res.Item, addr, skipRefresh: true))
                        {
                            if (transitGrid.TryFindLocationForItem(res.Item, out var fallbackAddr))
                                CustomDragState.TryMove(invCtrl, res.Item, fallbackAddr, skipRefresh: true);
                        }
                    }
                    _reservedTransitItems.Clear();
                }

                if (fee > 0) TryPayTransitFee(fee);
                try { _activeTransitPoint.Controller?.TransferItemsController?.MoveItemsFromTempStashToTransferStash(_activePlayer); } catch { }
            }

            if (_isTransiting && _activeTransitPoint != null && _activePlayer != null && Time.time >= _transitEndTime)
            {
                _isTransiting = false;
                var pt = _activeTransitPoint;
                var player = _activePlayer;
                var tc = pt.Controller;
                if (tc != null)
                {
                    try
                    {
                        var pkt = tc.GetInteractPacket(pt.parameters?.id ?? 0, "", JsonType.EDateTime.CURR);
                        tc.InteractWithTransit(player, pkt);
                    }
                    catch { }
                    string targetLoc = pt.parameters?.location ?? "";
                    tc.Transit(pt, 1, targetLoc, new Dictionary<string, EFT.ProfileKey>(), player);
                }
                return;
            }

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool enterDown = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);

            if (_activeTransitPoint != null && shiftHeld && enterDown)
            {
                if (_isTransiting)
                {
                    _isTransiting = false;
                    try { if (_activeTransitPoint.Controller is EFT.ClientTransitController ctc && _activePlayer != null) ctc.Cancel(_activePlayer); } catch { }
                    RefreshPromptText();
                    OpenTransitTransferWindow();
                }
                else if (_transitWinGo != null)
                {
                    CancelTransitWindow();
                }
                else
                {
                    OpenTransitTransferWindow();
                }
                return;
            }

            if (_activePoint != null && !InRaidInventoryHUD.IsOpen && !shiftHeld && enterDown)
            {
                if (!_isExtracting)
                {
                    var unmet = _activePoint.UnmetRequirements(_activePlayer).ToList();
                    bool available = _activePoint.Status != EFT.Interactive.EExfiltrationStatus.NotPresent && unmet.Count == 0;
                    if (!available && _activePoint.Status != EFT.Interactive.EExfiltrationStatus.NotPresent && unmet.Count == 1 &&
                        unmet[0] is EFT.Interactive.TransferItemRequirement tir)
                    {
                        var equip = _activePlayer!.InventoryController?.Inventory?.Equipment;
                        var payStack = equip?.GetAllItems()
                            .Where(i => i != null && i.StringTemplateId == tir.Id && i.StackObjectsCount >= tir.Count)
                            .OrderBy(i => i.StackObjectsCount)
                            .FirstOrDefault();
                        if (payStack != null)
                        {
                            try
                            {
                                bool ok = _activePoint.TransferExitItem(_activePlayer, payStack);
                                if (ok || !_activePoint.UnmetRequirements(_activePlayer).Any())
                                {
                                    available = true;
                                    _isPaidCarExtract = true;
                                }
                            }
                            catch { }
                        }
                    }
                    if (available)
                    {
                        _isExtracting = true;
                        float dur = Math.Max(0.5f, _activePoint.Settings?.ExfiltrationTime ?? 5f);
                        _extractEndTime = Time.time + dur;
                        if (_isPaidCarExtract || _activePoint.TransferItemRequirement != null)
                        {
                            _isPaidCarExtract = true;
                            _activeCarPoint = _activePoint;
                            _carEndTime = _extractEndTime;
                        }
                        _activePoint.Proceed(_activePlayer, false);
                    }
                }
                else if (!_isPaidCarExtract && _activePoint.TransferItemRequirement == null)
                {
                    _isExtracting = false;
                    _activePoint.QueuedPlayers?.Remove(_activePlayer!.ProfileId);
                    _activePoint.OnCancelExtraction?.Invoke(_activePoint, _activePlayer);
                }
            }

            RefreshPromptText();
        }
    }

    internal class InRaidSearchProgressBar : MonoBehaviour
    {
        public string ItemId = "";
        public float Duration = 1.5f;
        private RectTransform? _fillRt;

        private void Start()
        {
            var bg = FastMenuWidgets.CreateRect("SearchBarBg", transform,
                new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.18f),
                new Color(0.03f, 0.035f, 0.04f, 0.92f));
            bg.GetComponent<Image>().raycastTarget = false;
            var fill = FastMenuWidgets.CreateRect("SearchBarFill", bg.transform,
                Vector2.zero, new Vector2(0f, 1f), FastMenuWidgets.TextGold);
            fill.GetComponent<Image>().raycastTarget = false;
            _fillRt = fill.GetComponent<RectTransform>();
        }

        private void Update()
        {
            if (_fillRt == null) return;
            float elapsed = InRaidInventoryHUD.GetItemElapsedProgress(ItemId);
            float ratio = Duration > 0.01f ? Mathf.Clamp01(elapsed / Duration) : 1f;
            _fillRt.anchorMax = new Vector2(ratio, 1f);
        }
    }

    internal class InRaidMagCheckProgressBar : MonoBehaviour
    {
        public string MagId = "";
        private RectTransform? _fillRt;

        private void Start()
        {
            var bg = FastMenuWidgets.CreateRect("MagCheckBarBg", transform,
                new Vector2(0.06f, 0.28f), new Vector2(0.94f, 0.39f),
                new Color(0.03f, 0.035f, 0.04f, 0.94f));
            bg.GetComponent<Image>().raycastTarget = false;
            bg.transform.SetAsLastSibling();
            var fill = FastMenuWidgets.CreateRect("MagCheckBarFill", bg.transform,
                Vector2.zero, new Vector2(0f, 1f), FastMenuWidgets.TextGold);
            fill.GetComponent<Image>().raycastTarget = false;
            _fillRt = fill.GetComponent<RectTransform>();
        }

        private void Update()
        {
            if (_fillRt == null) return;
            float ratio = InRaidInventoryHUD.GetMagCheckProgress(MagId);
            _fillRt.anchorMax = new Vector2(ratio, 1f);
        }
    }

    internal class InRaidMagLoader : MonoBehaviour
    {
        private static InRaidMagLoader? _instance;
        private InventoryController? _invController;
        private Ammo? _ammo;
        private Magazine? _mag;
        private Weapon? _autoQueueWeapon;
        private Item? _lastHeldItem;
        private bool _isUnloading;
        private readonly Queue<Magazine> _unloadQueue = new();
        private readonly Queue<Magazine> _loadQueue = new();
        private string? _loadQueueAmmoTpl;
        private readonly Queue<(Magazine Mag, string AmmoTplId)> _presetLoadQueue = new();
        private string? _activePresetLabel;
        private float _holsterWait;
        private float _holsterSafetyTimer;
        private float _timer;
        private const float LoadStepSeconds = 0.55f;
        private const float VanillaBaseUnloadSeconds = 0.30f;
        private bool _speedApplied;

        private GameObject? _hudBarGo;
        private RectTransform? _hudFillRt;
        private TextMeshProUGUI? _hudText;
        private Coroutine? _restoreWeaponCoroutine;
        private bool _isHolstering;
        private bool _isRestoring;
        private Item? _pendingRestoreItem;

        public static bool IsLoading => _instance != null && _instance._mag != null && (_instance._isUnloading || _instance._ammo != null);
        public static bool IsTransitioningHands => _instance != null && (_instance._isHolstering || _instance._isRestoring);
        public static bool IsLoadingMag(string? magId) => IsLoading && _instance!._mag!.Id == magId;

        public static bool IsHandsBusyForMagAction()
        {
            if (IsTransitioningHands) return true;
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            var hc = mp?.HandsController;
            if (hc == null) return false;
            if (hc.IsHandsProcessing() || hc.IsInInteraction() || hc.InCanNotBeInterruptedOperation())
                return true;
            if (hc is Player.FirearmController fc &&
                (fc.IsInReloadOperation() || fc.IsInSpawnOperation() || fc.IsInRemoveOperation()))
                return true;
            return false;
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;
            var go = new GameObject("FastMenu_InRaidMagLoader", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(go);
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 216;
            var cs = go.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920f, 1080f);
            cs.matchWidthOrHeight = 0.5f;
            _instance = go.AddComponent<InRaidMagLoader>();
            _instance.BuildHUD();
        }

        public static void EnsureForInventoryEdit()
        {
            if (!CustomDragState.IsActuallyInRaid) return;
            EnsureInstance();
        }

        public static void ResetInstanceForLayout()
        {
            if (_instance != null)
            {
                Destroy(_instance.gameObject);
                _instance = null;
            }
            if (CustomDragState.IsActuallyInRaid)
                EnsureInstance();
        }

        private InRaidOverlayEditFrame? _editFrame;

        private static Ammo? FindLooseEquipmentAmmoForMag(InventoryController invController, Magazine mag, string? tplId = null)
        {
            var equip = invController?.Inventory?.Equipment;
            if (equip == null || mag == null) return null;
            Ammo? best = null;
            foreach (var it in equip.GetAllItems())
            {
                if (it is not Ammo am || am.StackObjectsCount <= 0 || am.Parent?.Container == null) continue;
                if (am.Parent.Container.ParentItem is Magazine) continue;
                if (CustomDragState.IsItemLockedOrInLockedContainer(am)) continue;
                if (!string.IsNullOrEmpty(tplId) && am.StringTemplateId != tplId) continue;
                if (!mag.CheckCompatibility(am)) continue;
                if (best == null || am.StackObjectsCount > best.StackObjectsCount)
                    best = am;
            }
            return best;
        }

        public static void StartLoadingQueue(InventoryController invController, IEnumerable<Magazine> mags, string ammoTplId)
        {
            if (invController == null || mags == null || string.IsNullOrEmpty(ammoTplId)) return;
            if (IsLoading || IsHandsBusyForMagAction()) return;

            var list = mags.Where(m => m != null && m.Count < m.MaxCount && m.Parent?.Container != null && ReferenceEquals(m.Owner, invController)).ToList();
            if (list.Count == 0) return;

            int firstIdx = -1;
            Ammo? firstAmmo = null;
            for (int i = 0; i < list.Count; i++)
            {
                firstAmmo = FindLooseEquipmentAmmoForMag(invController, list[i], ammoTplId);
                if (firstAmmo != null) { firstIdx = i; break; }
            }
            if (firstIdx < 0 || firstAmmo == null) return;

            StartLoading(invController, firstAmmo, list[firstIdx]);
            if (_instance != null)
            {
                _instance._loadQueue.Clear();
                for (int i = firstIdx + 1; i < list.Count; i++)
                    _instance._loadQueue.Enqueue(list[i]);
                _instance._loadQueueAmmoTpl = ammoTplId;
            }
        }

        public static void StartPresetLoadingQueue(InventoryController invController, Queue<(Magazine Mag, string AmmoTplId)> steps, string? presetName = null)
        {
            if (invController == null || steps == null || steps.Count == 0) return;
            if (IsLoading || IsHandsBusyForMagAction()) return;

            while (steps.Count > 0)
            {
                var (firstMag, firstTpl) = steps.Dequeue();
                if (firstMag == null || firstMag.Count >= firstMag.MaxCount || firstMag.Parent?.Container == null)
                    continue;
                var firstAmmo = MagazinePresetController.FindAmmoStacksGlobally(invController, firstMag, firstTpl, inRaid: true)
                    .FirstOrDefault(a => a != null && a.StackObjectsCount > 0 && a.Parent?.Container != null);
                if (firstAmmo == null) continue;

                StartLoading(invController, firstAmmo, firstMag);
                if (_instance != null)
                {
                    _instance._presetLoadQueue.Clear();
                    while (steps.Count > 0)
                        _instance._presetLoadQueue.Enqueue(steps.Dequeue());
                    _instance._activePresetLabel = presetName;
                    if (_instance._hudText != null)
                        _instance._hudText.text = _instance.FormatMagProgressText();
                }
                return;
            }
        }

        public static void StartLoading(InventoryController invController, Ammo ammo, Magazine mag, Weapon? queueWeapon = null)
        {
            if (IsLoading || IsHandsBusyForMagAction()) return;
            if (invController == null || ammo == null || mag == null) return;
            if (mag.Count >= mag.MaxCount || ammo.StackObjectsCount <= 0 || !FastMenuWidgets.CanLoadAmmoIntoMag(mag, ammo)) return;
            CustomTradersView.CloseSharedQuantityPopup();

            EnsureInstance();
            _instance!._invController = invController;
            _instance._ammo = ammo;
            _instance._mag = mag;
            _instance._isUnloading = false;
            _instance._unloadQueue.Clear();
            _instance._loadQueue.Clear();
            _instance._loadQueueAmmoTpl = null;
            _instance._presetLoadQueue.Clear();
            _instance._activePresetLabel = null;
            _instance._holsterWait = 0f;
            _instance._autoQueueWeapon = queueWeapon;
            _instance._timer = 0f;
            _instance.BeginHandsAndSpeedLimit();
        }

        public static void StartUnloadingQueue(InventoryController invController, IEnumerable<Magazine> mags)
        {
            if (invController == null || mags == null) return;
            var list = mags.Where(m => m != null && m.Count > 0 && m.Parent?.Container != null).ToList();
            if (list.Count == 0) return;
            if (IsLoading || IsHandsBusyForMagAction()) return;

            if (!FastMenuPlugin.EnableRaidMagLoadWhileWalking.Value)
            {
                _ = UnloadQueueInstantAsync(invController, list);
                return;
            }

            EnsureInstance();
            _instance!._unloadQueue.Clear();
            for (int i = 1; i < list.Count; i++)
                _instance._unloadQueue.Enqueue(list[i]);
            StartUnloading(invController, list[0]);
        }

        private static async System.Threading.Tasks.Task UnloadQueueInstantAsync(InventoryController invController, List<Magazine> list)
        {
            foreach (var mag in list)
            {
                if (mag == null || mag.Count <= 0) continue;
                try { await invController.UnloadMagazine(mag, false); } catch { }
            }
            InRaidInventoryHUD.MarkDirtyIfOpen();
        }

        public static void StartUnloading(InventoryController invController, Magazine mag)
        {
            if (IsLoading || IsHandsBusyForMagAction()) return;
            if (invController == null || mag == null || mag.Count <= 0) return;
            if (!FastMenuPlugin.EnableRaidMagLoadWhileWalking.Value)
            {
                _ = invController.UnloadMagazine(mag, false);
                return;
            }

            EnsureInstance();
            _instance!._invController = invController;
            _instance._ammo = null;
            _instance._mag = mag;
            _instance._isUnloading = true;
            _instance._holsterWait = 0f;
            _instance._autoQueueWeapon = null;
            _instance._timer = 0f;
            _instance.BeginHandsAndSpeedLimit();
        }

        public static void NotifyInventoryAction()
        {
            if (IsLoading) StopLoading();
        }

        public static void TryQuickLoadHeldWeapon(Player mp)
        {
            if (!FastMenuPlugin.EnableRaidMagLoadWhileWalking.Value) return;
            if (IsLoading || IsHandsBusyForMagAction())
            {
                return;
            }
            if (mp?.InventoryController == null || mp.HealthController == null || !mp.HealthController.IsAlive) return;
            if (mp.HandsController is not Player.FirearmController fc || fc.IsInReloadOperation()) return;
            if (mp.HandsController?.Item is not Weapon wep) return;
            var invCtrl = mp.InventoryController;
            var equip = invCtrl.Inventory?.Equipment;
            if (equip == null) return;

            var (mag, ammo) = FindNextMagAndAmmoForWeapon(equip, wep);
            if (mag == null || ammo == null)
                (mag, ammo) = FindNextOtherWeaponMagAndAmmo(equip);
            if (mag == null || ammo == null) return;
            StartLoading(invCtrl, ammo, mag, queueWeapon: wep);
        }

        private static (Magazine? Mag, Ammo? Ammo) FindNextMagAndAmmoForWeapon(InventoryEquipment equip, Weapon wep)
        {
            var magSlot = wep.GetMagazineSlot();
            if (magSlot == null) return (null, null);

            var candidateMags = new List<Magazine>();
            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets })
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci)
                {
                    foreach (var it in ci.GetAllItems())
                    {
                        if (it is Magazine m && m.Count < m.MaxCount && magSlot.CanAccept(m))
                            candidateMags.Add(m);
                    }
                }
            }
            if (candidateMags.Count == 0) return (null, null);

            var allAmmo = new List<Ammo>();
            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets })
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci && ci.Grids != null)
                {
                    foreach (var g in ci.Grids)
                    {
                        if (g == null) continue;
                        foreach (var it in g.Items)
                        {
                            if (it is Ammo a && a.StackObjectsCount > 0)
                                allAmmo.Add(a);
                        }
                    }
                }
            }
            if (allAmmo.Count == 0) return (null, null);

            foreach (var m in candidateMags.OrderBy(x => x.Count))
            {
                var compatAmmo = allAmmo.FirstOrDefault(a => m.CheckCompatibility(a));
                if (compatAmmo != null) return (m, compatAmmo);
            }
            return (null, null);
        }

        private static (Magazine? Mag, Ammo? Ammo) FindNextOtherWeaponMagAndAmmo(InventoryEquipment equip)
        {
            if (equip == null) return (null, null);
            var allMags = new List<Magazine>();
            var allAmmo = new List<Ammo>();
            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack })
            {
                if (equip.GetSlot(st)?.ContainedItem is not CompoundItem ci) continue;
                foreach (var it in ci.GetAllItems())
                {
                    if (it is Magazine m && m.Count < m.MaxCount && m.Parent?.Container != null)
                        allMags.Add(m);
                    else if (it is Ammo a && a.StackObjectsCount > 0 && a.Parent?.Container != null && a.Parent.Container.ParentItem is not Magazine)
                        allAmmo.Add(a);
                }
            }
            if (allMags.Count == 0 || allAmmo.Count == 0) return (null, null);
            foreach (var m in allMags.OrderBy(x => x.Count))
            {
                var compat = allAmmo.FirstOrDefault(a => m.CheckCompatibility(a));
                if (compat != null) return (m, compat);
            }
            return (null, null);
        }

        private string FormatMagProgressText()
        {
            if (_mag == null) return "";
            string magName = Loc.ItemShortName(_mag);
            Item? ammoItem = _isUnloading
                ? (_mag.FirstRealAmmo() as Item)
                : (_ammo as Item);
            string ammoName = ammoItem != null ? Loc.ItemName(ammoItem) : "";
            return string.IsNullOrEmpty(ammoName)
                ? $"{magName} ({_mag.Count}/{_mag.MaxCount})"
                : $"{magName}  •  {ammoName} ({_mag.Count}/{_mag.MaxCount})";
        }

        private bool TryAdvanceUnloadQueue()
        {
            while (_unloadQueue.Count > 0)
            {
                var nextMag = _unloadQueue.Dequeue();
                if (nextMag != null && nextMag.Count > 0 && nextMag.Parent != null)
                {
                    _mag = nextMag;
                    _timer = 0f;
                    if (_hudText != null)
                        _hudText.text = FormatMagProgressText();
                    return true;
                }
            }
            return false;
        }

        private bool TryAdvanceLoadQueue(Player? mp)
        {
            if (_presetLoadQueue.Count > 0 && _invController != null)
            {
                while (_presetLoadQueue.Count > 0)
                {
                    var (nextMag, nextTpl) = _presetLoadQueue.Dequeue();
                    if (nextMag == null || nextMag.Count >= nextMag.MaxCount || nextMag.Parent?.Container == null)
                        continue;
                    var nextAmmo = MagazinePresetController.FindAmmoStacksGlobally(_invController, nextMag, nextTpl, inRaid: true)
                        .FirstOrDefault(a => a != null && a.StackObjectsCount > 0 && a.Parent?.Container != null);
                    if (nextAmmo != null)
                    {
                        _mag = nextMag;
                        _ammo = nextAmmo;
                        _timer = 0f;
                        if (_hudText != null)
                            _hudText.text = FormatMagProgressText();
                        return true;
                    }
                }
                return false;
            }
            if (_mag != null && _mag.Count < _mag.MaxCount && _loadQueueAmmoTpl != null && _invController != null)
            {
                var sameMagNextAmmo = FindLooseEquipmentAmmoForMag(_invController, _mag, _loadQueueAmmoTpl);
                if (sameMagNextAmmo != null)
                {
                    _ammo = sameMagNextAmmo;
                    _timer = 0f;
                    return true;
                }
            }
            if (_loadQueue.Count > 0 && _loadQueueAmmoTpl != null && _invController != null)
            {
                while (_loadQueue.Count > 0)
                {
                    var nextQMag = _loadQueue.Dequeue();
                    if (nextQMag == null || nextQMag.Count >= nextQMag.MaxCount || nextQMag.Parent?.Container == null)
                        continue;
                    var nextQAmmo = FindLooseEquipmentAmmoForMag(_invController, nextQMag, _loadQueueAmmoTpl);
                    if (nextQAmmo != null)
                    {
                        _mag = nextQMag;
                        _ammo = nextQAmmo;
                        _timer = 0f;
                        if (_hudText != null)
                            _hudText.text = FormatMagProgressText();
                        return true;
                    }
                }
            }
            if (_autoQueueWeapon != null && mp?.InventoryController?.Inventory?.Equipment != null)
            {
                var eq = mp.InventoryController.Inventory.Equipment;
                var (nextMag, nextAmmo) = FindNextMagAndAmmoForWeapon(eq, _autoQueueWeapon);
                if (nextMag != null && nextAmmo != null)
                {
                    _mag = nextMag;
                    _ammo = nextAmmo;
                    _timer = 0f;
                    return true;
                }
                var (otherMag, otherAmmo) = FindNextOtherWeaponMagAndAmmo(eq);
                if (otherMag != null && otherAmmo != null)
                {
                    _mag = otherMag;
                    _ammo = otherAmmo;
                    _timer = 0f;
                    return true;
                }
            }
            return false;
        }

        public static void StopLoading()
        {
            if (_instance == null) return;
            bool hadActive = _instance._mag != null || _instance._ammo != null || _instance._autoQueueWeapon != null;
            _instance._autoQueueWeapon = null;
            _instance._ammo = null;
            _instance._mag = null;
            _instance._isUnloading = false;
            _instance._unloadQueue.Clear();
            _instance._loadQueue.Clear();
            _instance._loadQueueAmmoTpl = null;
            _instance._presetLoadQueue.Clear();
            _instance._activePresetLabel = null;
            _instance.EndHandsAndSpeedLimit();
            if (_instance._hudBarGo != null) _instance._hudBarGo.SetActive(false);
            if (hadActive) CustomDragState.OnRefreshRequested?.Invoke();
        }

        private void BuildHUD()
        {
            var font = FastMenuWidgets.GetTarkovFont();
            _hudBarGo = FastMenuWidgets.CreatePanel("MagLoadProgressPanel", transform,
                Vector2.zero, Vector2.zero,
                new Color(0.04f, 0.045f, 0.055f, 0.92f), FastMenuWidgets.BorderOlive);
            var rt = _hudBarGo.GetComponent<RectTransform>();
            _hudBarGo.GetComponent<Image>().raycastTarget = false;

            var bg = FastMenuWidgets.CreateRect("BarBg", _hudBarGo.transform,
                new Vector2(0.04f, 0.14f), new Vector2(0.96f, 0.34f),
                new Color(0.08f, 0.09f, 0.10f, 1f));
            bg.GetComponent<Image>().raycastTarget = false;
            var fill = FastMenuWidgets.CreateRect("BarFill", bg.transform,
                Vector2.zero, new Vector2(0f, 1f), FastMenuWidgets.TextGold);
            fill.GetComponent<Image>().raycastTarget = false;
            _hudFillRt = fill.GetComponent<RectTransform>();

            int magFont = InRaidOverlayEditFrame.GetFontSize("MagLoad", 11, 6, 36);
            _hudText = FastMenuWidgets.CreateText(_hudBarGo.transform, font, "", magFont,
                new Vector2(0.04f, 0.38f), new Vector2(0.96f, 0.94f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
            _hudText.raycastTarget = false;

            _editFrame = InRaidOverlayEditFrame.Attach(
                rt,
                font,
                "MagLoad",
                Loc.T("ЗАРЯДКА", "MAG"),
                new Vector2(780f, 190f),
                new Vector2(360f, 38f),
                new Vector2(200f, 28f),
                new Vector2(900f, 140f),
                defaultFontSize: 11,
                minFont: 6,
                maxFont: 36,
                onFontChanged: sz => { if (_hudText != null) _hudText.fontSize = sz; },
                preserveOwnBg: true);

            _hudBarGo.SetActive(false);
        }

        private void BeginHandsAndSpeedLimit()
        {
            if (_restoreWeaponCoroutine != null)
            {
                StopCoroutine(_restoreWeaponCoroutine);
                _restoreWeaponCoroutine = null;
            }
            _pendingRestoreItem = null;
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (mp == null) return;
            if (!_speedApplied && mp.HandsController?.Item != null)
            {
                _lastHeldItem = mp.HandsController.Item;
            }
            if (mp.MovementContext != null && mp.MovementContext.IsSprintEnabled)
            {
                try { mp.MovementContext.EnableSprint(false); } catch { }
                _holsterWait = 0.45f;
            }
            else
            {
                _holsterWait = 0.35f;
            }
            _isHolstering = true;
            try
            {
                mp.SetEmptyHands(_ =>
                {
                    _isHolstering = false;
                    if (_pendingRestoreItem != null)
                    {
                        var toRestore = _pendingRestoreItem;
                        _pendingRestoreItem = null;
                        ExecuteSafeRestoreWeapon(mp, toRestore);
                    }
                });
            }
            catch
            {
                _isHolstering = false;
            }
            if (!_speedApplied && mp.MovementContext != null)
            {
                try
                {
                    int magLv = 1;
                    try
                    {
                        var skill = mp.Skills?.MagDrills;
                        if (skill != null) magLv = Math.Max(1, skill.Level);
                    }
                    catch { }
                    float speedLimit = Mathf.Clamp(0.30f + Math.Max(0, magLv - 1) * 0.01f, 0.30f, 0.70f);
                    mp.MovementContext.AddStateSpeedLimit(speedLimit, Player.ESpeedLimit.Aiming);
                    _speedApplied = true;
                }
                catch { }
            }
            if (_hudBarGo != null)
            {
                _hudBarGo.SetActive(true);
                if (_hudFillRt != null) _hudFillRt.anchorMax = new Vector2(0f, 1f);
                if (_hudText != null)
                    _hudText.text = FormatMagProgressText();
            }
        }

        public static void ForceResetIfStuck(Player? mp)
        {
            if (_instance != null)
            {
                StopLoading();
                _instance._autoQueueWeapon = null;
                _instance.EndHandsAndSpeedLimit();
                if (_instance._hudBarGo != null) _instance._hudBarGo.SetActive(false);
            }
            if (mp == null) return;
            if (mp.MovementContext != null)
            {
                try { mp.MovementContext.RemoveStateSpeedLimit(Player.ESpeedLimit.Aiming); } catch { }
                try { mp.MovementContext.EnableSprint(false); } catch { }
            }
            if (mp.HandsController == null || mp.HandsController.Item == null)
            {
                var eq = mp.InventoryController?.Inventory?.Equipment;
                var w = eq?.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem
                     ?? eq?.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem
                     ?? eq?.GetSlot(EquipmentSlot.Holster)?.ContainedItem;
                if (w != null)
                {
                    try { mp.SetInHands(w, null); } catch { }
                }
            }
        }

        private void EndHandsAndSpeedLimit()
        {
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (_speedApplied)
            {
                _speedApplied = false;
                if (mp?.MovementContext != null)
                {
                    try { mp.MovementContext.RemoveStateSpeedLimit(Player.ESpeedLimit.Aiming); } catch { }
                }
            }
            if (_lastHeldItem != null && mp != null && mp.HealthController?.IsAlive == true &&
                mp.InventoryController != null && _lastHeldItem.Owner == mp.InventoryController)
            {
                var restore = _lastHeldItem;
                _lastHeldItem = null;
                if (_isHolstering)
                {
                    _pendingRestoreItem = restore;
                    try { mp.HandsController?.FastForwardCurrentState(); } catch { }
                    if (_restoreWeaponCoroutine != null) StopCoroutine(_restoreWeaponCoroutine);
                    _restoreWeaponCoroutine = StartCoroutine(RestoreWeaponFallbackCoroutine(mp));
                }
                else
                {
                    ExecuteSafeRestoreWeapon(mp, restore);
                }
            }
            _lastHeldItem = null;
        }

        private void ExecuteSafeRestoreWeapon(Player mp, Item restore)
        {
            if (mp == null || mp.HealthController?.IsAlive != true ||
                mp.InventoryController == null || restore == null || restore.Owner != mp.InventoryController)
                return;
            _isRestoring = true;
            try
            {
                mp.SetInHands(restore, _ => { _isRestoring = false; });
            }
            catch
            {
                _isRestoring = false;
            }
        }

        private System.Collections.IEnumerator RestoreWeaponFallbackCoroutine(Player mp)
        {
            float waited = 0f;
            while (_isHolstering && waited < 1.2f)
            {
                if (mp == null || mp.HealthController?.IsAlive != true)
                {
                    _isHolstering = false;
                    _pendingRestoreItem = null;
                    _restoreWeaponCoroutine = null;
                    yield break;
                }
                if (mp.HandsIsEmpty)
                    break;
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            _isHolstering = false;
            _restoreWeaponCoroutine = null;
            if (_pendingRestoreItem != null && mp != null)
            {
                var toRestore = _pendingRestoreItem;
                _pendingRestoreItem = null;
                ExecuteSafeRestoreWeapon(mp, toRestore);
            }
        }

        private float GetStepDuration()
        {
            if (_mag == null) return LoadStepSeconds;
            float mod = 1f + (_mag.LoadUnloadModifier / 100f);
            return _isUnloading
                ? Mathf.Clamp(VanillaBaseUnloadSeconds * mod, 0.12f, 0.80f)
                : Mathf.Clamp(LoadStepSeconds * mod, 0.20f, 1.50f);
        }

        private bool TryUnloadOneRound()
        {
            if (_mag == null || _invController == null) return false;
            var topAmmo = _mag.FirstRealAmmo();
            if (topAmmo == null) return false;

            var equip = _invController.Inventory?.Equipment;
            if (equip == null) return false;

            var grids = new List<EFT.InventoryLogic.Grid>();
            if (_mag.CurrentAddress is GridItemAddress magGia && magGia.Grid != null)
                grids.Add(magGia.Grid);

            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack })
            {
                if (equip.GetSlot(st)?.ContainedItem is CompoundItem ci && ci.Grids != null)
                {
                    foreach (var g in ci.Grids)
                    {
                        if (g != null && !grids.Contains(g))
                            grids.Add(g);
                    }
                }
            }

            foreach (var g in grids)
            {
                foreach (var it in g.Items)
                {
                    if (it != null && it != topAmmo && it.StringTemplateId == topAmmo.StringTemplateId && it.StackObjectsCount < it.StackMaxSize)
                    {
                        if (topAmmo.StackObjectsCount > 1)
                        {
                            var tr = ItemManipulator.TransferExact(topAmmo, 1, it, _invController, true);
                            if (tr.Succeeded)
                            {
                                _ = _invController.TryRunNetworkTransaction(tr, null);
                                RaidMagAmmoKnowledge.RecordUnloadedRound(_mag, 1);
                                InRaidInventoryHUD.MarkDirtyIfOpen();
                                return true;
                            }
                        }
                        else
                        {
                            var mr = ItemManipulator.Merge(topAmmo, it, _invController, true);
                            if (mr.Succeeded)
                            {
                                _ = _invController.TryRunNetworkTransaction(mr, null);
                                RaidMagAmmoKnowledge.RecordUnloadedRound(_mag, 1);
                                InRaidInventoryHUD.MarkDirtyIfOpen();
                                return true;
                            }
                        }
                    }
                }
            }

            foreach (var g in grids)
            {
                if (!g.TryFindLocationForItem(topAmmo, out var freeAddr)) continue;
                if (topAmmo.StackObjectsCount > 1)
                {
                    var sp = ItemManipulator.SplitMax(topAmmo, 1, freeAddr, _invController, _invController, true);
                    if (sp.Succeeded)
                    {
                        _ = _invController.TryRunNetworkTransaction(sp, null);
                        RaidMagAmmoKnowledge.RecordUnloadedRound(_mag, 1);
                        InRaidInventoryHUD.MarkDirtyIfOpen();
                        return true;
                    }
                }
                else
                {
                    var mv = ItemManipulator.Move(topAmmo, freeAddr, _invController, true);
                    if (mv.Succeeded)
                    {
                        _ = _invController.TryRunNetworkTransaction(mv, null);
                        RaidMagAmmoKnowledge.RecordUnloadedRound(_mag, 1);
                        InRaidInventoryHUD.MarkDirtyIfOpen();
                        return true;
                    }
                }
            }
            return false;
        }

        private void Update()
        {
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            bool showPreview = InRaidInventoryHUD.IsOpen && !InRaidInventoryHUD.HideAllLockButtons;
            if (_mag == null || _invController == null || (!_isUnloading && _ammo == null))
            {
                if (_hudBarGo != null)
                {
                    if (_hudBarGo.activeSelf != showPreview) _hudBarGo.SetActive(showPreview);
                    if (showPreview)
                    {
                        if (_hudFillRt != null) _hudFillRt.anchorMax = new Vector2(0.65f, 1f);
                        if (_hudText != null)
                            _hudText.text = Loc.T("ЗАРЯДКА / РАЗРЯДКА МАГАЗИНА", "MAG LOAD / UNLOAD");
                    }
                    _editFrame?.SetEditMode(showPreview);
                }
                EndHandsAndSpeedLimit();
                return;
            }
            _editFrame?.SetEditMode(InRaidInventoryHUD.IsOpen);

            if (mp == null || mp.HealthController == null || !mp.HealthController.IsAlive || _mag.Parent == null)
            {
                StopLoading();
                return;
            }

            if (_isUnloading)
            {
                if (_mag.Count <= 0)
                {
                    if (TryAdvanceUnloadQueue()) return;
                    StopLoading();
                    return;
                }
            }
            else
            {
                if (_mag.Count >= _mag.MaxCount || _ammo == null || _ammo.StackObjectsCount <= 0 || _ammo.Parent == null || _ammo.CurrentAddress == null)
                {
                    if (TryAdvanceLoadQueue(mp)) return;
                    StopLoading();
                    return;
                }
            }

            if (!InRaidInventoryHUD.IsOpen &&
                (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)))
            {
                StopLoading();
                return;
            }

            if (_holsterWait > 0f || _isHolstering)
            {
                if (_holsterWait > 0f) _holsterWait -= Time.unscaledDeltaTime;
                if (_isHolstering)
                {
                    _holsterSafetyTimer += Time.unscaledDeltaTime;
                    if (_holsterSafetyTimer >= 1.5f)
                    {
                        _isHolstering = false;
                        _holsterSafetyTimer = 0f;
                    }
                }
                if (mp.MovementContext != null && mp.MovementContext.IsSprintEnabled)
                {
                    try { mp.MovementContext.EnableSprint(false); } catch { }
                }
            }
            else
            {
                if (mp.MovementContext != null && mp.MovementContext.IsSprintEnabled)
                {
                    StopLoading();
                    return;
                }
                _timer += Time.unscaledDeltaTime;
            }
            float stepDur = GetStepDuration();
            if (_timer >= stepDur)
            {
                _timer -= stepDur;
                if (_isUnloading)
                {
                    if (!TryUnloadOneRound())
                    {
                        if (TryAdvanceUnloadQueue()) return;
                        StopLoading();
                        return;
                    }
                    if (_mag.Count <= 0)
                    {
                        if (TryAdvanceUnloadQueue()) return;
                        StopLoading();
                        return;
                    }
                }
                else
                {
                    int beforeMagCount = _mag.Count;
                    int beforeAmmoCount = _ammo != null ? _ammo.StackObjectsCount : 0;
                    var res = FastMenuWidgets.ApplyAmmoToMag(_invController, _mag, _ammo!, 1, true);
                    if (res.Succeeded)
                    {
                        var capMag = _mag;
                        _ = _invController.TryRunNetworkTransaction(res, _ =>
                        {
                            RaidMagAmmoKnowledge.RecordLoadedRound(capMag, 1);
                            InRaidInventoryHUD.MarkDirtyIfOpen();
                        });
                        InRaidInventoryHUD.MarkDirtyIfOpen();
                        if (_presetLoadQueue.Count > 0)
                        {
                            if (TryAdvanceLoadQueue(mp)) return;
                            StopLoading();
                            return;
                        }
                        if (beforeMagCount + 1 >= _mag.MaxCount || beforeAmmoCount - 1 <= 0 ||
                            _ammo == null || _ammo.Parent == null || _ammo.CurrentAddress == null)
                        {
                            if (TryAdvanceLoadQueue(mp)) return;
                            StopLoading();
                            return;
                        }
                    }
                    else
                    {
                        if (TryAdvanceLoadQueue(mp)) return;
                        StopLoading();
                        return;
                    }
                }
            }

            if (_hudBarGo != null)
            {
                if (!_hudBarGo.activeSelf) _hudBarGo.SetActive(true);
                if (_hudFillRt != null && _mag.MaxCount > 0)
                {
                    float sub = stepDur > 0.01f ? Mathf.Clamp01(_timer / stepDur) : 0f;
                    float prog = (_mag.Count + (_isUnloading ? -sub : sub)) / _mag.MaxCount;
                    _hudFillRt.anchorMax = new Vector2(Mathf.Clamp01(prog), 1f);
                }
                if (_hudText != null)
                    _hudText.text = FormatMagProgressText();
            }
        }
    }

    internal class InRaidMinimalHud : MonoBehaviour
    {
        private const string PrefAlwaysLimbHud = "FastMenu_AlwaysLimbHud";
        private const string PrefShowStaminaHud = "FastMenu_ShowStaminaHud";
        public static bool ShowAlwaysLimbHud
        {
            get => PlayerPrefs.GetInt(PrefAlwaysLimbHud, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(PrefAlwaysLimbHud, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }
        public static bool ShowStaminaHud
        {
            get => PlayerPrefs.GetInt(PrefShowStaminaHud, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(PrefShowStaminaHud, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        private static InRaidMinimalHud? _instance;
        private GameObject? _staminaGo;
        private InRaidOverlayEditFrame? _staminaEditFrame;
        private RectTransform? _legsFill;
        private RectTransform? _handsFill;
        private RectTransform? _speedFill;
        private TextMeshProUGUI? _legsLabel;
        private TextMeshProUGUI? _handsLabel;
        private TextMeshProUGUI? _speedLabel;
        private bool? _lastIsRu;
        private GameObject? _extractsGo;
        private TextMeshProUGUI? _extractsTxt;
        private GameObject? _redTimerGo;
        private TextMeshProUGUI? _redTimerTxt;
        private bool _extractsVisible;
        private float _nextExtractsTick;
        private EFT.Interactive.ExfiltrationPoint[]? _cachedExfilPoints;
        private string _lastExtractsText = "";
        private Camera? _lastMainCam;
        private GameObject? _fireModeGo;
        private TextMeshProUGUI? _fireModeTxt;
        private CanvasGroup? _fireModeCg;
        private InRaidOverlayEditFrame? _fireModeEditFrame;
        private float _fireModeUntil;
        private GameObject? _actionGo;
        private TextMeshProUGUI? _actionTxt;
        private InRaidOverlayEditFrame? _actionEditFrame;
        private EFT.GamePlayerOwner? _cachedPlayerOwner;
        private GameObject? _healthGo;
        private InRaidOverlayEditFrame? _healthEditFrame;
        private TMP_FontAsset? _hudFont;
        private float _nextHealthTick;
        private EBodyPart? _hoveredLimbPart;
        private readonly Dictionary<EBodyPart, (RectTransform BarRoot, RectTransform Fill, Image FillImg, TextMeshProUGUI HpTxt, string Label, string LastEffKey)> _limbRows = new();
        private GameObject? _centerDotGo;
        private Image? _centerDotImg;
        private Sprite? _centerDotSprite;
        private float _dotAlpha;
        private float _dotTargetAlpha;
        private float _nextDotScan;
        private int _dotLayerMask;

        public static bool TryApplyMedToLimb(EFT.InventoryLogic.Meds med, EBodyPart part)
        {
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            var hc = mp?.HealthController;
            if (mp == null || hc == null || med == null) return false;
            if (!hc.CanApplyItem(med, part)) return false;
            CustomDragState.EndDrag();
            try { mp.SetInHands(med, part, 1, null); } catch { }
            return true;
        }

        public static bool TryDropMedOnLimbAtScreenPos(Vector2 screenPos)
        {
            if (_instance == null || _instance._healthGo == null || !_instance._healthGo.activeInHierarchy)
                return false;
            if (CustomDragState.DraggedItem is not EFT.InventoryLogic.Meds med)
                return false;
            foreach (var kv in _instance._limbRows)
            {
                var rt = kv.Value.BarRoot;
                if (rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, null))
                    return TryApplyMedToLimb(med, kv.Key);
            }
            return false;
        }

        public static void ResetInstanceForLayout()
        {
            if (_instance != null)
            {
                Destroy(_instance.gameObject);
                _instance = null;
            }
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (mp != null && CustomDragState.IsActuallyInRaid)
                EnsureAndTick(mp);
        }

        public static void ShowFireModeToast(Weapon.EFireMode fireMode)
        {
            string label = fireMode switch
            {
                Weapon.EFireMode.fullauto => Loc.Eft("AUTO"),
                Weapon.EFireMode.single => Loc.T("ОДИНОЧНЫЙ", "SINGLE"),
                Weapon.EFireMode.burst => Loc.T("ОТСЕЧКА", "BURST"),
                Weapon.EFireMode.doubleaction => Loc.T("ДВОЙНОЙ", "DOUBLE"),
                Weapon.EFireMode.doublet => Loc.T("ДУПЛЕТ", "DOUBLET"),
                _ => fireMode.ToString().ToUpperInvariant()
            };
            ShowBottomRightToast(label);
        }

        public static void ShowAmmoStatusToast(string? message, string? details)
        {
            string m = string.IsNullOrEmpty(message) ? "" : message!.Localized();
            string d = string.IsNullOrEmpty(details) ? "" : details!.Localized();
            string combined = string.IsNullOrEmpty(d) ? m : (string.IsNullOrEmpty(m) ? d : $"{m}  {d}");
            if (!string.IsNullOrEmpty(combined))
                ShowBottomRightToast(combined);
        }

        private static void ShowBottomRightToast(string text)
        {
            if (_instance == null || _instance._fireModeGo == null || _instance._fireModeTxt == null) return;
            _instance._fireModeTxt.text = text;
            _instance._fireModeTxt.ForceMeshUpdate(true);
            var pref = _instance._fireModeTxt.GetPreferredValues(text, 380f, 0f);
            if (_instance._fireModeGo.GetComponent<RectTransform>() is RectTransform rt)
                InRaidOverlayEditFrame.ResizePreservingCorner(rt, new Vector2(Mathf.Clamp(Mathf.Ceil(pref.x) + 18f, 48f, 400f), Mathf.Ceil(pref.y) + 12f));
            _instance._fireModeUntil = Time.unscaledTime + 2.2f;
            _instance._fireModeGo.SetActive(true);
            if (_instance._fireModeCg != null) _instance._fireModeCg.alpha = 1f;
        }

        public static void EnsureAndTick(Player mp)
        {
            if (!FastMenuPlugin.IsRaidUiActive)
            {
                HideAllForPostRaid();
                return;
            }
            InRaidMagSelectorHUD.EnsureInitializedForRaid();
            InRaidGrenadeSelectorHUD.EnsureInitializedForRaid();
            if (_instance == null)
            {
                var go = new GameObject("FastMenu_InRaidMinimalHud", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                DontDestroyOnLoad(go);
                var c = go.GetComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 191;
                var sc = go.GetComponent<CanvasScaler>();
                sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                sc.referenceResolution = new Vector2(1920f, 1080f);
                sc.matchWidthOrHeight = 0.5f;
                _instance = go.AddComponent<InRaidMinimalHud>();
                _instance.BuildUI();
            }
            _instance.Tick(mp);
        }

        public static void HideAllForPostRaid()
        {
            if (_instance == null) return;
            if (_instance._staminaGo != null) _instance._staminaGo.SetActive(false);
            if (_instance._extractsGo != null) _instance._extractsGo.SetActive(false);
            if (_instance._fireModeGo != null) _instance._fireModeGo.SetActive(false);
            if (_instance._actionGo != null) _instance._actionGo.SetActive(false);
            if (_instance._healthGo != null) _instance._healthGo.SetActive(false);
            if (_instance._centerDotGo != null) _instance._centerDotGo.SetActive(false);
            if (_instance._redTimerGo != null) _instance._redTimerGo.SetActive(false);
            _instance._dotAlpha = 0f;
            _instance._dotTargetAlpha = 0f;
            _instance._extractsVisible = false;
            _instance._cachedPlayerOwner = null;
        }

        public static void ToggleExtractsPanel()
        {
            if (_instance == null) return;
            _instance._extractsVisible = !_instance._extractsVisible;
            if (_instance._extractsGo != null)
                _instance._extractsGo.SetActive(_instance._extractsVisible);
            _instance._nextExtractsTick = 0f;
        }

        private void BuildUI()
        {
            var font = FastMenuWidgets.GetTarkovFont();
            _hudFont = font;

            BuildLimbHealthHud(font);

            _staminaGo = FastMenuWidgets.CreatePanel("StaminaSpeedHud", transform,
                Vector2.zero, Vector2.zero,
                new Color(0.03f, 0.035f, 0.04f, 0.72f), FastMenuWidgets.BorderOlive);
            var srt = _staminaGo.GetComponent<RectTransform>();
            _staminaGo.GetComponent<Image>().raycastTarget = false;

            var stContent = FastMenuWidgets.CreateRect("StaminaContent", _staminaGo.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Color.clear);
            var stContentRt = stContent.GetComponent<RectTransform>();
            stContentRt.pivot = new Vector2(0f, 1f);
            stContentRt.anchoredPosition = Vector2.zero;
            stContentRt.sizeDelta = new Vector2(175f, 44f);
            stContent.GetComponent<Image>().raycastTarget = false;

            (_legsFill, _legsLabel) = AddBarRow(stContent.transform, font, Loc.T("НОГИ", "LEGS"), 30f, new Color(0.32f, 0.78f, 0.36f, 0.95f));
            (_handsFill, _handsLabel) = AddBarRow(stContent.transform, font, Loc.T("РУКИ", "ARMS"), 17f, new Color(0.28f, 0.68f, 0.88f, 0.95f));
            (_speedFill, _speedLabel) = AddBarRow(stContent.transform, font, Loc.T("СКР.", "SPD"), 4f, FastMenuWidgets.TextGold);
            _lastIsRu = Loc.IsRu;

            int stFont = InRaidOverlayEditFrame.GetFontSize("Stamina", 9, 6, 24);
            foreach (var t in stContent.GetComponentsInChildren<TextMeshProUGUI>(true))
                if (t != null) t.fontSize = stFont;

            _staminaEditFrame = InRaidOverlayEditFrame.Attach(
                srt,
                font,
                "Stamina",
                Loc.T("СТАМИНА", "STAMINA"),
                new Vector2(19f, 60f),
                new Vector2(175f, 44f),
                new Vector2(110f, 30f),
                new Vector2(520f, 160f),
                scaleContent: stContentRt,
                baseContentSize: new Vector2(175f, 44f),
                defaultFontSize: 9,
                minFont: 6,
                maxFont: 24,
                onFontChanged: sz =>
                {
                    foreach (var t in stContent.GetComponentsInChildren<TextMeshProUGUI>(true))
                        if (t != null) t.fontSize = sz;
                },
                preserveOwnBg: true);

            _extractsGo = FastMenuWidgets.CreatePanel("CompactExtractsPanel", transform,
                new Vector2(0.99f, 0.985f), new Vector2(0.99f, 0.985f),
                new Color(0.03f, 0.035f, 0.04f, 0.82f), FastMenuWidgets.BorderOlive);
            var extCanvas = _extractsGo.AddComponent<Canvas>();
            extCanvas.overrideSorting = true;
            extCanvas.sortingOrder = 32765;
            var ert = _extractsGo.GetComponent<RectTransform>();
            ert.pivot = new Vector2(1f, 1f);
            ert.anchoredPosition = Vector2.zero;
            ert.sizeDelta = new Vector2(390f, 200f);
            _extractsGo.GetComponent<Image>().raycastTarget = false;
            _extractsTxt = FastMenuWidgets.CreateText(_extractsGo.transform, font, "", 21f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            var trt = _extractsTxt.GetComponent<RectTransform>();
            trt.offsetMin = new Vector2(7f, 5f);
            trt.offsetMax = new Vector2(-7f, -5f);
            _extractsTxt.enableWordWrapping = true;
            _extractsTxt.raycastTarget = false;
            _extractsGo.SetActive(false);

            _redTimerGo = FastMenuWidgets.CreateRect("RedRaidTimerHud", transform,
                new Vector2(0.99f, 0.985f), new Vector2(0.99f, 0.985f), Color.clear);
            var rtrt = _redTimerGo.GetComponent<RectTransform>();
            rtrt.pivot = new Vector2(1f, 1f);
            rtrt.anchoredPosition = Vector2.zero;
            rtrt.sizeDelta = new Vector2(130f, 34f);
            _redTimerGo.GetComponent<Image>().raycastTarget = false;
            _redTimerTxt = FastMenuWidgets.CreateText(_redTimerGo.transform, font, "", 22f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.TopRight, new Color(1f, 0.24f, 0.24f, 1f));
            _redTimerTxt.fontStyle = FontStyles.Bold;
            FastMenuWidgets.ApplyItemTextShadow(_redTimerTxt, font);
            _redTimerTxt.raycastTarget = false;
            _redTimerGo.SetActive(false);

            // Bottom-right fire mode indicator toast (always above all windows)
            _fireModeGo = FastMenuWidgets.CreatePanel("FireModeToast", transform,
                Vector2.zero, Vector2.zero,
                new Color(0.03f, 0.035f, 0.04f, 0.80f), FastMenuWidgets.BorderOlive);
            var fmC = _fireModeGo.AddComponent<Canvas>();
            fmC.overrideSorting = true;
            fmC.sortingOrder = 215;
            _fireModeGo.AddComponent<GraphicRaycaster>();
            var fmort = _fireModeGo.GetComponent<RectTransform>();
            _fireModeGo.GetComponent<Image>().raycastTarget = false;
            _fireModeCg = _fireModeGo.AddComponent<CanvasGroup>();
            int fmFont = InRaidOverlayEditFrame.GetFontSize("FireMode", 12, 6, 28);
            _fireModeTxt = FastMenuWidgets.CreateText(_fireModeGo.transform, font, "", fmFont,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
            var fmtrt = _fireModeTxt.GetComponent<RectTransform>();
            fmtrt.offsetMin = new Vector2(8f, 4f);
            fmtrt.offsetMax = new Vector2(-8f, -4f);
            _fireModeTxt.enableWordWrapping = true;
            _fireModeTxt.raycastTarget = false;
            _fireModeEditFrame = InRaidOverlayEditFrame.Attach(
                fmort,
                font,
                "FireMode",
                Loc.T("ИНФО", "INFO"),
                new Vector2(1760f, 56f),
                new Vector2(130f, 28f),
                new Vector2(90f, 24f),
                new Vector2(460f, 120f),
                defaultFontSize: 12,
                minFont: 6,
                maxFont: 28,
                onFontChanged: sz => { if (_fireModeTxt != null) _fireModeTxt.fontSize = sz; },
                preserveOwnBg: true);
            _fireModeGo.SetActive(false);

            // Center-screen custom interaction prompt (always above all windows; excludes transit)
            _actionGo = FastMenuWidgets.CreatePanel("CustomActionPrompt", transform,
                Vector2.zero, Vector2.zero,
                new Color(0.03f, 0.035f, 0.04f, 0.84f), FastMenuWidgets.BorderOlive);
            var apC = _actionGo.AddComponent<Canvas>();
            apC.overrideSorting = true;
            apC.sortingOrder = 215;
            _actionGo.AddComponent<GraphicRaycaster>();
            var aprt = _actionGo.GetComponent<RectTransform>();
            _actionGo.GetComponent<Image>().raycastTarget = false;
            int apFont = InRaidOverlayEditFrame.GetFontSize("ActionPrompt", 12, 6, 28);
            _actionTxt = FastMenuWidgets.CreateText(_actionGo.transform, font, "", apFont,
                Vector2.zero, Vector2.one,
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            var atrt = _actionTxt.GetComponent<RectTransform>();
            atrt.offsetMin = new Vector2(8f, 6f);
            atrt.offsetMax = new Vector2(-8f, -6f);
            _actionTxt.enableWordWrapping = true;
            _actionTxt.raycastTarget = false;
            _actionEditFrame = InRaidOverlayEditFrame.Attach(
                aprt,
                font,
                "ActionPrompt",
                Loc.T("ОСМОТР", "LOOT"),
                new Vector2(820f, 454f),
                new Vector2(280f, 64f),
                new Vector2(140f, 36f),
                new Vector2(640f, 280f),
                defaultFontSize: 12,
                minFont: 6,
                maxFont: 28,
                onFontChanged: sz => { if (_actionTxt != null) _actionTxt.fontSize = sz; },
                preserveOwnBg: true);
            _actionGo.SetActive(false);

            // Center-screen interaction dot (gradually appears based on proximity to nearby items/interactables)
            _centerDotSprite = CreateSoftDotSprite();
            _centerDotGo = new GameObject("CenterInteractionDot", typeof(RectTransform), typeof(Image));
            _centerDotGo.transform.SetParent(transform, false);
            var cdrt = _centerDotGo.GetComponent<RectTransform>();
            cdrt.anchorMin = new Vector2(0.5f, 0.5f);
            cdrt.anchorMax = new Vector2(0.5f, 0.5f);
            cdrt.pivot = new Vector2(0.5f, 0.5f);
            cdrt.anchoredPosition = Vector2.zero;
            cdrt.sizeDelta = new Vector2(6f, 6f);
            _centerDotImg = _centerDotGo.GetComponent<Image>();
            _centerDotImg.sprite = _centerDotSprite;
            _centerDotImg.color = new Color(1f, 1f, 1f, 0f);
            _centerDotImg.raycastTarget = false;
            _centerDotGo.SetActive(false);

            int mask = 0;
            try
            {
                var f = HarmonyLib.AccessTools.Field(typeof(GameWorld), "_interactiveLootMask");
                if (f != null && f.GetValue(null) is int gwMask && gwMask != 0)
                    mask = gwMask;
            }
            catch { }
            if (mask == 0) mask = LayerMask.GetMask("Interactive", "Loot", "Deadbody");
            _dotLayerMask = mask != 0 ? mask : ~0;
        }

        private void BuildLimbHealthHud(TMP_FontAsset? font)
        {
            var parts = new (EBodyPart Part, string Label, float X, float Y)[]
            {
                (EBodyPart.Head,     Loc.Eft("Head"),   106f,   0f),
                (EBodyPart.RightArm, Loc.T("П.РУКА", "R.ARM"),    0f, -20f),
                (EBodyPart.Chest,    Loc.Eft("QuestCondition/Elimination/Kill/BodyPart/Chest"), 106f, -20f),
                (EBodyPart.LeftArm,  Loc.T("Л.РУКА", "L.ARM"),  212f, -20f),
                (EBodyPart.RightLeg, Loc.Eft("rightleg"),    0f, -40f),
                (EBodyPart.Stomach,  Loc.Eft("Stomach"),106f, -40f),
                (EBodyPart.LeftLeg,  Loc.Eft("leftleg"),  212f, -40f),
            };

            _healthGo = FastMenuWidgets.CreateRect("AlwaysBodyHealthHud", transform,
                Vector2.zero, Vector2.zero, Color.clear);
            var hrt = _healthGo.GetComponent<RectTransform>();
            _healthGo.GetComponent<Image>().raycastTarget = false;

            var contentGo = FastMenuWidgets.CreateRect("HpContent", _healthGo.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Color.clear);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.pivot = new Vector2(0f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(312f, 58f);
            contentGo.GetComponent<Image>().raycastTarget = false;

            int hpFont = InRaidOverlayEditFrame.GetFontSize("HpHud", 9, 6, 24);
            _healthEditFrame = InRaidOverlayEditFrame.Attach(
                hrt,
                font,
                "HpHud",
                Loc.T("ХП HUD", "HP HUD"),
                new Vector2(19f, 1044f),
                new Vector2(312f, 58f),
                new Vector2(160f, 34f),
                new Vector2(720f, 180f),
                scaleContent: contentRt,
                baseContentSize: new Vector2(312f, 58f),
                defaultFontSize: 9,
                minFont: 6,
                maxFont: 24,
                onFontChanged: sz =>
                {
                    foreach (var row in _limbRows.Values)
                    {
                        if (row.HpTxt != null) row.HpTxt.fontSize = sz;
                    }
                });

            _limbRows.Clear();
            foreach (var (part, label, x, y) in parts)
            {
                var bg = FastMenuWidgets.CreatePanel($"Hp_{part}", contentGo.transform,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Color(0.07f, 0.08f, 0.09f, 0.88f), FastMenuWidgets.BorderOlive);
                var brt = bg.GetComponent<RectTransform>();
                brt.pivot = new Vector2(0f, 1f);
                brt.anchoredPosition = new Vector2(x, y);
                brt.sizeDelta = new Vector2(100f, 16f);
                bg.GetComponent<Image>().raycastTarget = false;

                var fill = FastMenuWidgets.CreateRect("Fill", bg.transform,
                    Vector2.zero, new Vector2(1f, 1f), new Color(0.28f, 0.62f, 0.25f, 0.78f));
                var fillImg = fill.GetComponent<Image>();
                fillImg.raycastTarget = false;

                var hpTxt = FastMenuWidgets.CreateText(bg.transform, font, $"{label}", hpFont,
                    new Vector2(0.03f, 0f), new Vector2(0.97f, 1f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
                hpTxt.raycastTarget = false;

                _limbRows[part] = (brt, fill.GetComponent<RectTransform>(), fillImg, hpTxt, label, "");
            }
        }

        private void RefreshLocalization()
        {
            if (_legsLabel != null) _legsLabel.text = Loc.T("НОГИ", "LEGS");
            if (_handsLabel != null) _handsLabel.text = Loc.T("РУКИ", "ARMS");
            if (_speedLabel != null) _speedLabel.text = Loc.T("СКР.", "SPD");

            var limbLabels = new Dictionary<EBodyPart, string>
            {
                { EBodyPart.Head,     Loc.Eft("Head") },
                { EBodyPart.RightArm, Loc.T("П.РУКА", "R.ARM") },
                { EBodyPart.Chest,    Loc.Eft("QuestCondition/Elimination/Kill/BodyPart/Chest") },
                { EBodyPart.LeftArm,  Loc.T("Л.РУКА", "L.ARM") },
                { EBodyPart.RightLeg, Loc.Eft("rightleg") },
                { EBodyPart.Stomach,  Loc.Eft("Stomach") },
                { EBodyPart.LeftLeg,  Loc.Eft("leftleg") },
            };

            foreach (var kv in limbLabels)
            {
                if (_limbRows.TryGetValue(kv.Key, out var row))
                    _limbRows[kv.Key] = (row.BarRoot, row.Fill, row.FillImg, row.HpTxt, kv.Value, row.LastEffKey);
            }
            _nextHealthTick = 0f;
        }

        private void TickLimbHealthHud(Player mp)
        {
            var hc = mp?.HealthController;
            if (hc == null || _healthGo == null) return;

            var keys = _limbRows.Keys.ToList();
            foreach (var part in keys)
            {
                var row = _limbRows[part];
                var vh = hc.GetBodyPartHealth(part, false);
                float cur = vh.Current;
                float max = Mathf.Max(1f, vh.Maximum);
                float pct = Mathf.Clamp01(cur / max);
                bool blacked = cur <= 0.01f;

                row.Fill.anchorMax = new Vector2(pct, 1f);
                row.FillImg.color = blacked
                    ? new Color(0.18f, 0.05f, 0.05f, 0.90f)
                    : pct > 0.6f
                        ? new Color(0.28f, 0.62f, 0.25f, 0.78f)
                        : new Color(0.75f, 0.30f, 0.20f, 0.85f);

                row.HpTxt.color = blacked ? new Color(0.95f, 0.28f, 0.28f, 1f) : FastMenuWidgets.TextBeige;
                row.HpTxt.text = $"{row.Label} {cur:0}/{max:0}";

                var effects = FastMenuWidgets.GetBodyPartEffectsSummary(hc, part);
                string effKey = effects.Count == 0 ? "" : string.Join("|", effects.Select(e => e.RawTypeName));
                if (effKey != row.LastEffKey)
                {
                    FastMenuWidgets.AttachBodyPartEffectBadges(row.BarRoot, _hudFont, hc, part);
                    _limbRows[part] = (row.BarRoot, row.Fill, row.FillImg, row.HpTxt, row.Label, effKey);
                }
            }
        }

        private static (RectTransform Fill, TextMeshProUGUI Label) AddBarRow(Transform parent, TMP_FontAsset? font, string lbl, float y, Color fillCol)
        {
            var txt = FastMenuWidgets.CreateText(parent, font, lbl, 12f,
                new Vector2(0f, 0f), new Vector2(0f, 0f), TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            var trt = txt.GetComponent<RectTransform>();
            trt.pivot = new Vector2(0f, 0f);
            trt.anchoredPosition = new Vector2(5f, y);
            trt.sizeDelta = new Vector2(38f, 11f);
            txt.raycastTarget = false;

            var bg = FastMenuWidgets.CreateRect($"Bg_{lbl}", parent, Vector2.zero, Vector2.zero, new Color(0.08f, 0.09f, 0.10f, 0.9f));
            var brt = bg.GetComponent<RectTransform>();
            brt.pivot = new Vector2(0f, 0f);
            brt.anchoredPosition = new Vector2(44f, y + 2f);
            brt.sizeDelta = new Vector2(124f, 7f);
            bg.GetComponent<Image>().raycastTarget = false;

            var fill = FastMenuWidgets.CreateRect($"Fill_{lbl}", bg.transform, Vector2.zero, new Vector2(1f, 1f), fillCol);
            fill.GetComponent<Image>().raycastTarget = false;
            return (fill.GetComponent<RectTransform>(), txt);
        }

        private int _medCancelClickCount;
        private float _lastMedCancelClickTime;
        private string? _lastMedCancelItemId;

        private void TickFireModeToast()
        {
            if (_fireModeGo == null || !_fireModeGo.activeSelf) return;
            float rem = _fireModeUntil - Time.unscaledTime;
            if (rem <= 0f)
            {
                _fireModeGo.SetActive(false);
                return;
            }
            if (_fireModeCg != null)
                _fireModeCg.alpha = rem < 0.5f ? Mathf.Clamp01(rem / 0.5f) : 1f;
        }

        private static string FormatInteractionActionLabel(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return "";
            if (Loc.IsRu) return rawName.Localized();
            return rawName switch
            {
                "Take" => "Take",
                "Search" => "Search",
                "Open" => "Open",
                "Close" => "Close",
                "Examine" => "Examine",
                "Breach" => "Breach",
                "Unlock" => "Unlock",
                "Kick" => "Kick",
                "Turn on" or "TurnOn" => "Turn on",
                "Turn off" or "TurnOff" => "Turn off",
                "Check" => "Check",
                "Plant" => "Plant",
                "Place" => "Place",
                "Repair" => "Repair",
                "Loot" => "Loot",
                "Exit" => "Exit",
                _ => rawName
            };
        }

        private void TickActionPrompt()
        {
            if (_actionGo == null || _actionTxt == null) return;
            if (_cachedPlayerOwner == null)
                _cachedPlayerOwner = UnityEngine.Object.FindObjectOfType<EFT.GamePlayerOwner>();

            var state = _cachedPlayerOwner?.AvailableInteractionState?.Value;
            if (state == null)
            {
                if (_actionGo.activeSelf) _actionGo.SetActive(false);
                return;
            }

            // Filter out transit actions (handled by InRaidExfilPrompt) and disabled (grey) actions
            var visible = new List<EFT.UI.InteractionAction>();
            bool hasTake = false;
            if (state.Actions != null)
            {
                foreach (var act in state.Actions)
                {
                    if (act == null || act.Disabled || string.IsNullOrEmpty(act.Name)) continue;
                    string locName = act.Name.Localized();
                    if (act.Name.IndexOf("Transit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        locName.IndexOf("Переход", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    if (act.Name.Equals("Take", StringComparison.OrdinalIgnoreCase))
                        hasTake = true;
                    visible.Add(act);
                }
            }

            if (visible.Count == 0 && string.IsNullOrEmpty(state.Error))
            {
                if (_actionGo.activeSelf) _actionGo.SetActive(false);
                return;
            }

            var sb = new System.Text.StringBuilder();
            if (!hasTake && string.IsNullOrEmpty(state.Error) &&
                _cachedPlayerOwner?.Player?.InteractableObject is EFT.Interactive.LootItem lootObj &&
                lootObj.Item != null &&
                !(lootObj.Item is EFT.InventoryLogic.InventoryEquipment) &&
                _cachedPlayerOwner.Player.HandsController != null &&
                _cachedPlayerOwner.Player.HandsController.SupportPickup())
            {
                sb.AppendLine($"<color=#E05050>{Loc.T("Нет места", "No space")}</color>");
            }

            for (int i = 0; i < visible.Count; i++)
            {
                var act = visible[i];
                bool isSel = ReferenceEquals(act, state.SelectedAction) || (state.SelectedAction == null && i == 0);
                string actLabel = FormatInteractionActionLabel(act.Name);
                if (isSel)
                    sb.AppendLine($"<color=#E0C060>[F] {actLabel}</color>");
                else
                    sb.AppendLine($"<color=#B8B2A0>    {actLabel}</color>");
            }

            if (!string.IsNullOrEmpty(state.Error))
            {
                string errText = state.Error.Localized();
                if (errText.StartsWith("No Space", StringComparison.OrdinalIgnoreCase) ||
                    errText.StartsWith("Нет места", StringComparison.OrdinalIgnoreCase))
                {
                    errText = Loc.T("Нет места", "No space");
                }
                sb.AppendLine($"<color=#E05050>{errText}</color>");
            }

            if (!_actionGo.activeSelf) _actionGo.SetActive(true);
            _actionTxt.text = sb.ToString().TrimEnd();
            _actionTxt.ForceMeshUpdate(true);
            var pref = _actionTxt.GetPreferredValues(_actionTxt.text, 320f, 0f);
            if (_actionGo.GetComponent<RectTransform>() is RectTransform aprt)
                InRaidOverlayEditFrame.ResizePreservingCorner(aprt, new Vector2(Mathf.Clamp(Mathf.Ceil(pref.x) + 18f, 48f, 380f), Mathf.Ceil(pref.y) + 14f));
        }

        private static Sprite CreateSoftDotSprite()
        {
            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            float center = (size - 1) * 0.5f;
            float radius = 5.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((radius - dist) / 1.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private void TickCenterDot(Player? mp, bool showBars)
        {
            if (_centerDotGo == null || _centerDotImg == null) return;

            bool isAiming = mp != null && mp.HandsController is Player.FirearmController fc && fc.IsAiming;
            if (!showBars || mp == null || isAiming)
            {
                _dotTargetAlpha = 0f;
            }
            else if (mp.InteractableObject is EFT.Interactive.LootItem directLoot && !(directLoot is EFT.Interactive.Corpse))
            {
                var cam = Camera.main;
                float dist = cam != null ? Vector3.Distance(cam.transform.position, directLoot.transform.position) : 1.0f;
                _dotTargetAlpha = Mathf.Clamp(Mathf.InverseLerp(2.2f, 0.65f, dist), 0.55f, 1.0f);
            }
            else if (mp.Sense)
            {
                if (Time.unscaledTime >= _nextDotScan)
                {
                    _nextDotScan = Time.unscaledTime + 0.08f;
                    var skills = mp.Skills;
                    bool elite = skills != null && (bool)skills.PerceptionEliteNoIdea;
                    float radius = elite ? 1.1f : 0.1f * (1f + (skills != null ? (float)skills.PerceptionLootDot : 0f));
                    float maxDist = elite ? 2.35f : 1.5f;

                    var cam = Camera.main;
                    Vector3 origin = elite
                        ? ((mp.Transform?.position ?? (cam != null ? cam.transform.position : Vector3.zero)) + Vector3.up * 3f)
                        : (cam != null ? cam.transform.position : Vector3.zero);
                    Vector3 dir = elite ? Vector3.down : (cam != null ? cam.transform.forward : Vector3.forward);

                    if (Physics.SphereCast(origin, radius, dir, out RaycastHit hit, maxDist, _dotLayerMask) &&
                        hit.collider != null)
                    {
                        var loot = hit.collider.GetComponentInParent<EFT.Interactive.LootItem>();
                        if (loot != null && !(loot is EFT.Interactive.Corpse) && loot.enabled)
                        {
                            float d = cam != null ? Vector3.Distance(cam.transform.position, loot.transform.position) : hit.distance;
                            _dotTargetAlpha = Mathf.Clamp(Mathf.InverseLerp(maxDist + 0.15f, 0.65f, d), 0.2f, 1.0f);
                        }
                        else
                        {
                            _dotTargetAlpha = 0f;
                        }
                    }
                    else
                    {
                        _dotTargetAlpha = 0.35f;
                    }
                }
            }
            else
            {
                _dotTargetAlpha = 0f;
            }

            _dotAlpha = Mathf.MoveTowards(_dotAlpha, _dotTargetAlpha, Time.unscaledDeltaTime * 5f);
            bool visible = _dotAlpha > 0.005f;
            if (_centerDotGo.activeSelf != visible)
                _centerDotGo.SetActive(visible);
            if (visible)
                _centerDotImg.color = new Color(1f, 1f, 1f, _dotAlpha * 0.85f);
        }

        private void Tick(Player mp)
        {
            if (Camera.main != null && Camera.main != _lastMainCam)
            {
                _lastMainCam = Camera.main;
                FastMenuColorGradeHelper.AttachToCamera(_lastMainCam);
            }
            if (CustomDragState.IsActuallyInRaid && mp != null)
            {
                RaidMagAmmoKnowledge.EnsureRaidSnapshot(mp.InventoryController);
                InRaidInventoryHUD.TickExternalMagazineCheck(Time.unscaledDeltaTime);
            }
            bool isRu = Loc.IsRu;
            if (_lastIsRu != isRu)
            {
                _lastIsRu = isRu;
                RefreshLocalization();
            }

            bool raidReady = CustomDragState.IsActuallyInRaid && !CustomDragState.IsRaidLoadingLocked;
            bool showBars = raidReady
                            && mp != null && mp.HealthController != null && mp.HealthController.IsAlive
                            && !InRaidInventoryHUD.IsOpen && !InRaidPauseOverlay.IsOpen;
            bool showPreview = raidReady
                               && mp != null && mp.HealthController != null && mp.HealthController.IsAlive
                               && !InRaidPauseOverlay.IsOpen
                               && InRaidInventoryHUD.IsOpen && !InRaidInventoryHUD.HideAllLockButtons;
            if (showBars)
            {
                TickRapidMedCancel(mp);
                TickFireModeToast();
                TickActionPrompt();
                _fireModeEditFrame?.SetEditMode(false);
                _actionEditFrame?.SetEditMode(false);
            }
            else if (showPreview)
            {
                if (_fireModeGo != null)
                {
                    if (!_fireModeGo.activeSelf) _fireModeGo.SetActive(true);
                    if (_fireModeCg != null) _fireModeCg.alpha = 1f;
                    if (_fireModeTxt != null && Time.unscaledTime > _fireModeUntil)
                        _fireModeTxt.text = Loc.T("АВТО / ИНФО", "AUTO / INFO");
                    _fireModeEditFrame?.SetEditMode(true);
                }
                if (_actionGo != null)
                {
                    if (!_actionGo.activeSelf) _actionGo.SetActive(true);
                    if (_actionTxt != null)
                        _actionTxt.text = Loc.T("[F] Обыскать: Контейнер / Труп\nВзять предмет", "[F] Search: Container / Body\nTake item");
                    _actionEditFrame?.SetEditMode(true);
                }
            }
            else
            {
                if (_fireModeGo != null && _fireModeGo.activeSelf) _fireModeGo.SetActive(false);
                if (_actionGo != null && _actionGo.activeSelf) _actionGo.SetActive(false);
                _fireModeEditFrame?.SetEditMode(false);
                _actionEditFrame?.SetEditMode(false);
            }
            TickCenterDot(mp, showBars);
            bool showStamina = raidReady
                               && mp != null && mp.HealthController != null && mp.HealthController.IsAlive
                               && !InRaidPauseOverlay.IsOpen
                               && ShowStaminaHud;
            if (_staminaGo != null && _staminaGo.activeSelf != showStamina)
                _staminaGo.SetActive(showStamina);
            if (showStamina)
                _staminaEditFrame?.SetEditMode(InRaidInventoryHUD.IsOpen);
            bool showHealth = raidReady
                              && mp != null && mp.HealthController != null && mp.HealthController.IsAlive
                              && !InRaidPauseOverlay.IsOpen
                              && ShowAlwaysLimbHud;
            if (_healthGo != null && _healthGo.activeSelf != showHealth)
                _healthGo.SetActive(showHealth);
            if (showHealth)
                _healthEditFrame?.SetEditMode(InRaidInventoryHUD.IsOpen);
            bool canHoverLimb = showHealth && (InRaidInventoryHUD.IsOpen || Cursor.visible);
            EBodyPart? newHovered = null;
            if (canHoverLimb)
            {
                Vector2 mpos = Input.mousePosition;
                foreach (var kv in _limbRows)
                {
                    if (kv.Value.BarRoot != null && RectTransformUtility.RectangleContainsScreenPoint(kv.Value.BarRoot, mpos, null))
                    {
                        newHovered = kv.Key;
                        break;
                    }
                }
            }
            if (newHovered != _hoveredLimbPart)
            {
                if (_hoveredLimbPart.HasValue && _limbRows.TryGetValue(_hoveredLimbPart.Value, out var prevRow))
                    FastMenuWidgets.SetBodyPartTooltipHovered(prevRow.BarRoot, false);
                if (newHovered.HasValue && _limbRows.TryGetValue(newHovered.Value, out var curRow))
                    FastMenuWidgets.SetBodyPartTooltipHovered(curRow.BarRoot, true);
                _hoveredLimbPart = newHovered;
            }
            if (showHealth && Time.unscaledTime >= _nextHealthTick)
            {
                _nextHealthTick = Time.unscaledTime + 0.12f;
                TickLimbHealthHud(mp);
            }

            if (showStamina && mp!.Physical != null)
            {
                float legs = Mathf.Clamp01(mp.Physical.Stamina?.NormalValue ?? 1f);
                float hands = Mathf.Clamp01(mp.Physical.HandsStamina?.NormalValue ?? 1f);
                float maxSpd = mp.MovementContext != null
                    ? Mathf.Max(0.01f, Mathf.Min(mp.MovementContext.MaxSpeed, mp.MovementContext.StateSpeedLimit))
                    : 1f;
                float spd = mp.MovementContext != null ? Mathf.Clamp01(mp.MovementContext.ClampedSpeed / maxSpd) : 1f;
                if (_legsFill != null) _legsFill.anchorMax = new Vector2(legs, 1f);
                if (_handsFill != null) _handsFill.anchorMax = new Vector2(hands, 1f);
                if (_speedFill != null) _speedFill.anchorMax = new Vector2(spd, 1f);
            }

            TimeSpan? raidRem = null;
            if (Singleton<AbstractGame>.Instantiated && Singleton<AbstractGame>.Instance?.GameTimer != null)
            {
                var gt = Singleton<AbstractGame>.Instance.GameTimer;
                TimeSpan rem = TimeSpan.Zero;
                if (gt.EscapeDateTime.HasValue)
                    rem = gt.EscapeDateTime.Value - DateTime.UtcNow;
                else if (gt.SessionTime.HasValue)
                    rem = gt.SessionTime.Value - gt.PastTime;
                if (rem < TimeSpan.Zero) rem = TimeSpan.Zero;
                raidRem = rem;
            }

            bool showRedTimer = raidReady && mp != null &&
                                raidRem.HasValue && raidRem.Value.TotalSeconds <= 600.0 &&
                                !_extractsVisible && !InRaidInventoryHUD.IsOpen && !InRaidPauseOverlay.IsOpen;
            if (_redTimerGo != null)
            {
                if (_redTimerGo.activeSelf != showRedTimer) _redTimerGo.SetActive(showRedTimer);
                if (showRedTimer && _redTimerTxt != null && raidRem.HasValue)
                {
                    string rtStr = $"{(int)raidRem.Value.TotalMinutes:D2}:{raidRem.Value.Seconds:D2}";
                    if (_redTimerTxt.text != rtStr) _redTimerTxt.text = rtStr;
                }
            }

            if (_extractsVisible && _extractsGo != null && _extractsTxt != null && Time.unscaledTime >= _nextExtractsTick)
            {
                _nextExtractsTick = Time.unscaledTime + 0.5f;
                var sb = new System.Text.StringBuilder();
                if (raidRem.HasValue)
                {
                    var rem = raidRem.Value;
                    string tCol = rem.TotalSeconds <= 600.0 ? "#FF3B3B" : "#E0C060";
                    sb.AppendLine($"<color={tCol}>{Loc.T("Время рейда:", "Raid time:")} {(int)rem.TotalMinutes:D2}:{rem.Seconds:D2}</color>");
                }

                _cachedExfilPoints ??= UnityEngine.Object.FindObjectsOfType<EFT.Interactive.ExfiltrationPoint>();
                var points = _cachedExfilPoints;
                var deduped = new Dictionary<string, EFT.Interactive.ExfiltrationPoint>(StringComparer.OrdinalIgnoreCase);
                static int StatusRank(EFT.Interactive.EExfiltrationStatus s) => s switch
                {
                    EFT.Interactive.EExfiltrationStatus.NotPresent => 0,
                    EFT.Interactive.EExfiltrationStatus.UncompleteRequirements => 1,
                    _ => 2
                };
                foreach (var pt in points)
                {
                    if (pt == null || pt.Settings == null) continue;
                    string name = !string.IsNullOrEmpty(pt.Settings.Name) ? Loc.Key(pt.Settings.Name) : pt.name;
                    if (!deduped.TryGetValue(name, out var existing) || StatusRank(pt.Status) > StatusRank(existing.Status))
                        deduped[name] = pt;
                }
                foreach (var kv in deduped)
                {
                    var pt = kv.Value;
                    string col = pt.Status == EFT.Interactive.EExfiltrationStatus.NotPresent ? "#E05050"
                               : pt.Status == EFT.Interactive.EExfiltrationStatus.UncompleteRequirements ? "#E0C060"
                               : "#7CC850";
                    sb.AppendLine($"<color={col}>• {kv.Key}</color>");
                }
                string text = sb.ToString().TrimEnd();
                if (text != _lastExtractsText)
                {
                    _lastExtractsText = text;
                    _extractsTxt.text = text;
                    var pref = _extractsTxt.GetPreferredValues(text, 370f, 0f);
                    _extractsGo.GetComponent<RectTransform>().sizeDelta = new Vector2(390f, Mathf.Clamp(Mathf.Ceil(pref.y) + 16f, 44f, 600f));
                }
            }
        }

        private void TickRapidMedCancel(Player mp)
        {
            if (!FastMenuPlugin.EnableQuickCancelMedTripleTap.Value) return;
            if (mp.HandsController is Player.MedsController medsCtrl)
            {
                var medItem = medsCtrl.Item;
                string? curId = medItem?.Id;
                if (curId != _lastMedCancelItemId)
                {
                    _lastMedCancelItemId = curId;
                    _medCancelClickCount = 0;
                    _lastMedCancelClickTime = 0f;
                }

                if (Input.GetMouseButtonDown(0))
                {
                    float now = Time.unscaledTime;
                    if (now - _lastMedCancelClickTime <= 0.75f)
                        _medCancelClickCount++;
                    else
                        _medCancelClickCount = 1;
                    _lastMedCancelClickTime = now;

                    if (_medCancelClickCount > 3)
                    {
                        _medCancelClickCount = 0;
                        _lastMedCancelItemId = null;
                        ForceAbortHealAndDropMed(mp, medsCtrl, medItem);
                    }
                }
            }
            else if (_medCancelClickCount > 0 || _lastMedCancelItemId != null)
            {
                _medCancelClickCount = 0;
                _lastMedCancelItemId = null;
            }
        }

        private void ForceAbortHealAndDropMed(Player mp, Player.MedsController medsCtrl, Item? medItem)
        {
            var eq = mp.InventoryController?.Inventory?.Equipment;
            var weapon = eq?.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem
                      ?? eq?.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem
                      ?? eq?.GetSlot(EquipmentSlot.Holster)?.ContainedItem;

            try { mp.FastForwardCurrentOperations(); } catch { }
            try
            {
                mp.DropCurrentController(() =>
                {
                    if (medItem != null && mp.InventoryController != null)
                        StartCoroutine(DropMedItemCoroutine(mp.InventoryController, medItem));
                }, true, weapon);
            }
            catch
            {
                try { medsCtrl.FastForwardCurrentState(); } catch { }
                try { medsCtrl.Remove(); } catch { }
                if (weapon != null) { try { mp.SetInHands(weapon, null); } catch { } }
                else { try { mp.SetEmptyHands(null); } catch { } }
                if (medItem != null && mp.InventoryController != null)
                    StartCoroutine(DropMedItemCoroutine(mp.InventoryController, medItem));
            }
        }

        private static System.Collections.IEnumerator DropMedItemCoroutine(InventoryController invCtrl, Item medItem)
        {
            float elapsed = 0f;
            while (elapsed < 3.0f)
            {
                if (invCtrl == null || medItem == null || medItem.CurrentAddress == null) yield break;
                if (invCtrl.CanThrow(medItem))
                {
                    try { invCtrl.ThrowItem(medItem, false, null); } catch { }
                    yield break;
                }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }
    }

    internal class InRaidPauseOverlay : MonoBehaviour
    {
        private static InRaidPauseOverlay? _instance;
        public static bool IsOpen => _instance != null && _instance._rootGo != null && _instance._rootGo.activeSelf;
        public static int LastClosedFrame { get; private set; }

        private GameObject? _rootGo;
        private GameObject? _buttonsBar;
        private GameObject? _settingsHost;
        private RectTransform? _settingsBtnRt;
        private RectTransform? _discBtnRt;
        private GameObject? _confirmDlg;
        private TMP_FontAsset? _font;
        private GraphicRaycaster? _raycaster;
        private GameObject? _dragTarget;
        private Vector2 _lastMousePos;
        private int _openedFrame;

        public static void HideIfOpen()
        {
            if (_instance != null && IsOpen)
                _instance.CloseOverlay();
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;
            var go = new GameObject("FastMenu_InRaidPauseOverlay", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(go);
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.overrideSorting = true;
            c.sortingOrder = 32760;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920f, 1080f);
            sc.matchWidthOrHeight = 0.5f;
            _instance = go.AddComponent<InRaidPauseOverlay>();
            _instance.BuildUI();
        }

        public static void OpenSettingsOnly()
        {
            EnsureInstance();
            if (_instance == null) return;
            _instance.OpenOverlay();
            _instance.OpenSettings();
        }

        public static void Toggle()
        {
            EnsureInstance();
            if (_instance == null) return;

            if (_instance._settingsHost != null && _instance._settingsHost.activeSelf)
            {
                _instance._settingsHost.SetActive(false);
                _instance.CloseOverlay();
                return;
            }

            if (_instance._rootGo != null && _instance._rootGo.activeSelf)
                _instance.CloseOverlay();
            else
                _instance.OpenOverlay();
        }

        private void BuildUI()
        {
            var font = FastMenuWidgets.GetTarkovFont();
            _font = font;

            _rootGo = FastMenuWidgets.CreateRect("PauseRoot", transform, Vector2.zero, Vector2.one, Color.clear);
            _rootGo.GetComponent<Image>().raycastTarget = false;
            _raycaster = GetComponent<GraphicRaycaster>();

            _buttonsBar = FastMenuWidgets.CreateRect("PauseButtonsBottom", _rootGo.transform,
                new Vector2(0.32f, 0.04f), new Vector2(0.68f, 0.11f), Color.clear);
            _buttonsBar.GetComponent<Image>().raycastTarget = false;

            var settingsBtn = FastMenuWidgets.CreateButton(_buttonsBar.transform, font, Loc.Eft("SETTINGS"), 14f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, OpenSettings);
            var sbrt = settingsBtn.GetComponent<RectTransform>();
            _settingsBtnRt = sbrt;
            sbrt.anchorMin = new Vector2(0.02f, 0.08f);
            sbrt.anchorMax = new Vector2(0.48f, 0.92f);
            sbrt.offsetMin = Vector2.zero;
            sbrt.offsetMax = Vector2.zero;

            var discBtn = FastMenuWidgets.CreateButton(_buttonsBar.transform, font, Loc.Eft("DISCONNECT"), 14f,
                FastMenuWidgets.BtnDanger, Color.white, () => ShowDisconnectConfirm(font));
            var dbrt = discBtn.GetComponent<RectTransform>();
            _discBtnRt = dbrt;
            dbrt.anchorMin = new Vector2(0.52f, 0.08f);
            dbrt.anchorMax = new Vector2(0.98f, 0.92f);
            dbrt.offsetMin = Vector2.zero;
            dbrt.offsetMax = Vector2.zero;

            _settingsHost = FastMenuWidgets.CreatePanel("InRaidSettingsHost", _rootGo.transform,
                new Vector2(0.06f, 0.08f), new Vector2(0.94f, 0.92f),
                new Color(0.04f, 0.045f, 0.055f, 0.98f), FastMenuWidgets.BorderOlive);
            var csv = _settingsHost.AddComponent<CustomSettingsView>();
            csv.EnableDrag = true;
            csv.OnCloseRequested = CloseOverlay;
            csv.Init(font);
            _settingsHost.SetActive(false);
            _rootGo.SetActive(false);
        }

        private void OpenOverlay()
        {
            if (_rootGo == null) return;
            _openedFrame = Time.frameCount;
            if (_confirmDlg != null) { Destroy(_confirmDlg); _confirmDlg = null; }
            _rootGo.SetActive(true);
            if (_buttonsBar != null) _buttonsBar.SetActive(true);
            if (_settingsHost != null) _settingsHost.SetActive(false);
            if (PreloaderUI.Instantiated && PreloaderUI.Instance.MenuTaskBar != null)
                PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
            GamePlayerOwner.IgnoreInputWithKeepResetLook = true;
            try { GamePlayerOwner.SetIgnoreInput(true); } catch { }
            try
            {
                if (EFT.UI.UIEventSystem.Instance != null)
                    EFT.UI.UIEventSystem.Instance.Enable();
                if (UnityEngine.EventSystems.EventSystem.current != null)
                    UnityEngine.EventSystems.EventSystem.current.enabled = true;
            }
            catch { }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CloseOverlay()
        {
            LastClosedFrame = Time.frameCount;
            if (_confirmDlg != null) { Destroy(_confirmDlg); _confirmDlg = null; }
            if (_rootGo != null) _rootGo.SetActive(false);
            if (_settingsHost != null) _settingsHost.SetActive(false);
            if (PreloaderUI.Instantiated && PreloaderUI.Instance.MenuTaskBar != null)
                PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
            if (CommonUI.Instantiated && CommonUI.Instance != null && CommonUI.Instance.MenuScreen != null)
                CommonUI.Instance.MenuScreen.gameObject.SetActive(false);
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            try { mp?.SetInventoryOpened(false); } catch { }
            GamePlayerOwner.IgnoreInputWithKeepResetLook = false;
            try { GamePlayerOwner.SetIgnoreInput(false); } catch { }
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void OpenSettings()
        {
            if (_buttonsBar != null) _buttonsBar.SetActive(false);
            if (_settingsHost != null)
            {
                var srt = _settingsHost.GetComponent<RectTransform>();
                if (srt != null)
                {
                    srt.anchorMin = new Vector2(0.5f, 0.5f);
                    srt.anchorMax = new Vector2(0.5f, 0.5f);
                    srt.pivot = new Vector2(0.5f, 0.5f);
                    Vector2 cs = FastMenuWidgets.GetCanvasScreenSize(srt);
                    srt.sizeDelta = new Vector2(Mathf.Round(cs.x * 0.88f), Mathf.Round(cs.y * 0.84f));
                    srt.anchoredPosition = Vector2.zero;
                }
                _settingsHost.SetActive(true);
            }
        }

        private void ShowDisconnectConfirm(TMP_FontAsset? font)
        {
            if (_rootGo == null) return;
            if (_buttonsBar != null) _buttonsBar.SetActive(false);
            if (_confirmDlg != null) { Destroy(_confirmDlg); _confirmDlg = null; }
            var old = _rootGo.transform.Find("DisconnectConfirmDialog");
            if (old != null) Destroy(old.gameObject);

            var dlg = FastMenuWidgets.CreatePanel("DisconnectConfirmDialog", _rootGo.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.065f, 0.99f), FastMenuWidgets.TextGold);
            _confirmDlg = dlg;
            var drt = dlg.GetComponent<RectTransform>();
            drt.sizeDelta = new Vector2(300f, 120f);
            drt.anchoredPosition = Vector2.zero;

            FastMenuWidgets.CreateText(dlg.transform, font, Loc.T("Отключиться от рейда?", "Disconnect from raid?"), 13f,
                new Vector2(0.06f, 0.48f), new Vector2(0.94f, 0.90f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var yesBtn = FastMenuWidgets.CreateButton(dlg.transform, font, Loc.Eft("YES", "ДА", "YES"), 12f,
                FastMenuWidgets.BtnDanger, Color.white, () => { Destroy(dlg); _confirmDlg = null; DisconnectRaid(); });
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.10f, 0.12f);
            yrt.anchorMax = new Vector2(0.46f, 0.40f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(dlg.transform, font, Loc.Eft("NO", "НЕТ", "NO"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => { Destroy(dlg); _confirmDlg = null; CloseOverlay(); });
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.54f, 0.12f);
            nrt.anchorMax = new Vector2(0.90f, 0.40f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private void DisconnectRaid()
        {
            CloseOverlay();
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (mp != null && Singleton<AbstractGame>.Instantiated && Singleton<AbstractGame>.Instance is EFT.LocalGame lg)
            {
                try { lg.Stop(mp.ProfileId, ExitStatus.Left, null, 0f); } catch { }
            }
        }

        private void Update()
        {
            if (_rootGo == null || !_rootGo.activeSelf) return;
            if (!CustomDragState.IsActuallyInRaid)
            {
                CloseOverlay();
                return;
            }
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;
            if (Time.frameCount > _openedFrame && Input.GetMouseButtonDown(0) &&
                _buttonsBar != null && _buttonsBar.activeSelf &&
                (_settingsHost == null || !_settingsHost.activeSelf) &&
                (_confirmDlg == null || !_confirmDlg.activeSelf))
            {
                if (_settingsBtnRt != null && RectTransformUtility.RectangleContainsScreenPoint(_settingsBtnRt, Input.mousePosition, null))
                {
                    OpenSettings();
                    return;
                }
                if (_discBtnRt != null && RectTransformUtility.RectangleContainsScreenPoint(_discBtnRt, Input.mousePosition, null))
                {
                    ShowDisconnectConfirm(_font);
                    return;
                }
            }
            if (Time.frameCount > _openedFrame &&
                ((_settingsHost != null && _settingsHost.activeSelf) || (_confirmDlg != null && _confirmDlg.activeSelf)) &&
                _raycaster != null)
            {
                if (Input.GetMouseButtonDown(0))
                {
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    var ped = new UnityEngine.EventSystems.PointerEventData(es)
                    {
                        position = Input.mousePosition,
                        pressPosition = Input.mousePosition,
                        button = UnityEngine.EventSystems.PointerEventData.InputButton.Left
                    };
                    var results = new List<UnityEngine.EventSystems.RaycastResult>();
                    _raycaster.Raycast(ped, results);
                    if (results.Count > 0)
                    {
                        var hitGo = results[0].gameObject;
                        UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(hitGo, ped, UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler);
                        _dragTarget = UnityEngine.EventSystems.ExecuteEvents.GetEventHandler<UnityEngine.EventSystems.IDragHandler>(hitGo);
                        if (_dragTarget != null)
                        {
                            ped.pointerDrag = _dragTarget;
                            UnityEngine.EventSystems.ExecuteEvents.Execute(_dragTarget, ped, UnityEngine.EventSystems.ExecuteEvents.beginDragHandler);
                        }
                        _lastMousePos = Input.mousePosition;
                        UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(hitGo, ped, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
                        var inp = hitGo.GetComponentInParent<TMP_InputField>();
                        if (inp != null)
                        {
                            if (es != null) es.SetSelectedGameObject(inp.gameObject, ped);
                            inp.ActivateInputField();
                        }
                        else
                        {
                            UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(hitGo, ped, UnityEngine.EventSystems.ExecuteEvents.selectHandler);
                        }
                    }
                }
                else if (Input.GetMouseButton(0) && _dragTarget != null)
                {
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    var ped = new UnityEngine.EventSystems.PointerEventData(es)
                    {
                        position = Input.mousePosition,
                        delta = (Vector2)Input.mousePosition - _lastMousePos,
                        button = UnityEngine.EventSystems.PointerEventData.InputButton.Left,
                        dragging = true,
                        pointerDrag = _dragTarget
                    };
                    _lastMousePos = Input.mousePosition;
                    UnityEngine.EventSystems.ExecuteEvents.Execute(_dragTarget, ped, UnityEngine.EventSystems.ExecuteEvents.dragHandler);
                }
                else if (Input.GetMouseButtonUp(0) && _dragTarget != null)
                {
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    var ped = new UnityEngine.EventSystems.PointerEventData(es)
                    {
                        position = Input.mousePosition,
                        button = UnityEngine.EventSystems.PointerEventData.InputButton.Left,
                        pointerDrag = _dragTarget
                    };
                    UnityEngine.EventSystems.ExecuteEvents.Execute(_dragTarget, ped, UnityEngine.EventSystems.ExecuteEvents.endDragHandler);
                    _dragTarget = null;
                }
                else if (Mathf.Abs(Input.mouseScrollDelta.y) > 0.01f)
                {
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    var ped = new UnityEngine.EventSystems.PointerEventData(es)
                    {
                        position = Input.mousePosition,
                        scrollDelta = Input.mouseScrollDelta
                    };
                    var results = new List<UnityEngine.EventSystems.RaycastResult>();
                    _raycaster.Raycast(ped, results);
                    if (results.Count > 0)
                    {
                        UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(results[0].gameObject, ped, UnityEngine.EventSystems.ExecuteEvents.scrollHandler);
                    }
                }
            }
            if (Time.frameCount > _openedFrame && Input.GetKeyDown(KeyCode.Escape))
                CloseOverlay();
        }
    }

    internal sealed class InRaidGrenadeSelectorHUD : MonoBehaviour
    {
        private static InRaidGrenadeSelectorHUD? _instance;
        private GameObject? _barRoot;
        private RectTransform? _stripRt;
        private TMP_FontAsset? _font;
        private readonly List<ThrowWeap> _grenades = new();
        private int _selectedIdx;
        private bool _wheelActivated;
        private const float SlotWidth = 72f;
        private const float SlotSpacing = 6f;

        public static bool IsWheelActive => _instance != null && _instance._wheelActivated;

        public static void EnsureInitializedForRaid()
        {
            if (_instance != null) return;
            var go = new GameObject("FastMenu_InRaidGrenadeSelector", typeof(Canvas), typeof(CanvasScaler));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 195;
            var scaler = go.GetComponent<CanvasScaler>();
            FastMenuWidgets.ApplyAdaptiveCanvasScale(scaler);
            _instance = go.AddComponent<InRaidGrenadeSelectorHUD>();
            _instance._font = FastMenuWidgets.GetTarkovFont();
            _instance.BuildUI();
        }

        public static void ResetState()
        {
            if (_instance == null) return;
            _instance._wheelActivated = false;
            _instance._grenades.Clear();
            if (_instance._barRoot != null) _instance._barRoot.SetActive(false);
        }

        private void BuildUI()
        {
            var barGo = new GameObject("GrenadeSelectorBar", typeof(RectTransform), typeof(RectMask2D));
            barGo.transform.SetParent(transform, false);
            var brt = barGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.28f, 0.085f);
            brt.anchorMax = new Vector2(0.72f, 0.185f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            _barRoot = barGo;

            var stripGo = FastMenuWidgets.CreateRect("GrenadeStrip", _barRoot.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Color.clear);
            _stripRt = stripGo.GetComponent<RectTransform>();
            _stripRt.pivot = new Vector2(0.5f, 0.5f);
            _stripRt.sizeDelta = new Vector2(0f, 84f);

            // Fixed yellow selection frame strictly in the center (4 visible border edges)
            var frameGo = FastMenuWidgets.CreateRect("CenterYellowFrame", _barRoot.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Color.clear);
            var frt = frameGo.GetComponent<RectTransform>();
            frt.pivot = new Vector2(0.5f, 0.5f);
            frt.sizeDelta = new Vector2(SlotWidth + 6f, 84f);
            frameGo.GetComponent<Image>().raycastTarget = false;
            Color yCol = new Color(0.98f, 0.85f, 0.20f, 1f);
            void AddEdge(string eName, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
            {
                var eg = FastMenuWidgets.CreateRect(eName, frameGo.transform, aMin, aMax, yCol);
                var ert = eg.GetComponent<RectTransform>();
                ert.offsetMin = oMin;
                ert.offsetMax = oMax;
                eg.GetComponent<Image>().raycastTarget = false;
            }
            AddEdge("Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -3f), Vector2.zero);
            AddEdge("Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 3f));
            AddEdge("Left", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(3f, 0f));
            AddEdge("Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-3f, 0f), Vector2.zero);

            _barRoot.SetActive(false);
        }

        private static List<ThrowWeap> CollectPlayerGrenades(EFT.Player mp)
        {
            var list = new List<ThrowWeap>();
            var eq = mp.InventoryController?.Inventory?.Equipment;
            if (eq == null) return list;
            foreach (var st in new[] { EquipmentSlot.Pockets, EquipmentSlot.TacticalVest })
            {
                if (eq.GetSlot(st)?.ContainedItem is CompoundItem ci)
                {
                    foreach (var gr in ci.GetAllItems().OfType<ThrowWeap>())
                    {
                        if (gr != null && !list.Contains(gr))
                            list.Add(gr);
                    }
                }
            }
            return list;
        }

        private void RebuildStrip()
        {
            if (_stripRt == null) return;
            for (int i = _stripRt.childCount - 1; i >= 0; i--)
                Destroy(_stripRt.GetChild(i).gameObject);

            float step = SlotWidth + SlotSpacing;
            float totalW = _grenades.Count * step;
            _stripRt.sizeDelta = new Vector2(totalW, 84f);

            for (int i = 0; i < _grenades.Count; i++)
            {
                var gr = _grenades[i];
                var slot = FastMenuWidgets.CreatePanel($"GSlot_{i}", _stripRt,
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                var srt = slot.GetComponent<RectTransform>();
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.sizeDelta = new Vector2(SlotWidth, 78f);
                srt.anchoredPosition = new Vector2(i * step + step * 0.5f, 0f);

                var iconGo = FastMenuWidgets.CreateRect("Icon", slot.transform,
                    new Vector2(0.08f, 0.20f), new Vector2(0.92f, 0.92f), Color.white);
                var img = iconGo.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                CustomDragState.BindItemIcon(img, gr);

                var lbl = FastMenuWidgets.CreateText(slot.transform, _font, gr.LocalizedShortName(), 12f,
                    new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.24f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                lbl.enableWordWrapping = false;
                lbl.overflowMode = TextOverflowModes.Ellipsis;
            }
            UpdateStripPosition();
        }

        private void UpdateStripPosition()
        {
            if (_stripRt == null || _grenades.Count == 0) return;
            float step = SlotWidth + SlotSpacing;
            float totalW = _grenades.Count * step;
            // Center of slot i in strip local coordinates (pivot 0.5) is: (i * step + step * 0.5f) - totalW * 0.5f
            float slotCenterX = (_selectedIdx * step + step * 0.5f) - totalW * 0.5f;
            _stripRt.anchoredPosition = new Vector2(-slotCenterX, 0f);
        }

        private void Update()
        {
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var mp = gw?.MainPlayer;
            if (!FastMenuPlugin.IsRaidUiActive || mp == null || mp.HealthController == null || !mp.HealthController.IsAlive || InRaidInventoryHUD.IsOpen)
            {
                if (_wheelActivated) ResetState();
                return;
            }

            if (Input.GetKeyDown(KeyCode.G))
            {
                var list = CollectPlayerGrenades(mp);
                if (list.Count >= 2)
                {
                    _grenades.Clear();
                    _grenades.AddRange(list);
                    var inHands = mp.HandsController?.Item as ThrowWeap;
                    int curIdx = inHands != null ? _grenades.IndexOf(inHands) : -1;
                    _selectedIdx = curIdx >= 0 ? curIdx : 0;
                    _wheelActivated = true;
                    if (_barRoot != null) _barRoot.SetActive(true);
                    RebuildStrip();
                }
                else
                {
                    _wheelActivated = false;
                }
            }

            if (Input.GetKey(KeyCode.G) && _wheelActivated && _grenades.Count >= 2)
            {
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    int delta = scroll > 0f ? -1 : 1;
                    _selectedIdx = Mathf.Clamp(_selectedIdx + delta, 0, _grenades.Count - 1);
                    UpdateStripPosition();
                }
            }

            if (Input.GetKeyUp(KeyCode.G) && _wheelActivated)
            {
                ThrowWeap? chosen = (_selectedIdx >= 0 && _selectedIdx < _grenades.Count) ? _grenades[_selectedIdx] : null;
                ResetState();
                if (chosen != null)
                {
                    try { mp.SetInHands(chosen, _ => { }); } catch { }
                }
            }
        }
    }

    internal sealed class InRaidMagSelectorHUD : MonoBehaviour
    {
        private static InRaidMagSelectorHUD? _instance;
        private GameObject? _barRoot;
        private RectTransform? _stripRt;
        private TMP_FontAsset? _font;
        private readonly List<Magazine> _mags = new();
        private int _selectedIdx;
        private bool _wheelActivated;
        private bool _pendingHold;
        private float _holdStartTime;
        private GamePlayerOwner? _cachedOwner;
        private const float SlotWidth = 72f;
        private const float SlotSpacing = 6f;

        public static bool IsWheelActive => _instance != null && _instance._wheelActivated;

        public static void EnsureInitializedForRaid()
        {
            if (_instance != null) return;
            var go = new GameObject("FastMenu_InRaidMagSelector", typeof(Canvas), typeof(CanvasScaler));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 195;
            var scaler = go.GetComponent<CanvasScaler>();
            FastMenuWidgets.ApplyAdaptiveCanvasScale(scaler);
            _instance = go.AddComponent<InRaidMagSelectorHUD>();
            _instance._font = FastMenuWidgets.GetTarkovFont();
            _instance.BuildUI();
        }

        public static void ResetState()
        {
            if (_instance == null) return;
            _instance._wheelActivated = false;
            _instance._pendingHold = false;
            _instance._mags.Clear();
            if (_instance._barRoot != null) _instance._barRoot.SetActive(false);
        }

        private void BuildUI()
        {
            var barGo = new GameObject("MagSelectorBar", typeof(RectTransform), typeof(RectMask2D));
            barGo.transform.SetParent(transform, false);
            var brt = barGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.28f, 0.085f);
            brt.anchorMax = new Vector2(0.72f, 0.185f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            _barRoot = barGo;

            var stripGo = FastMenuWidgets.CreateRect("MagStrip", _barRoot.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Color.clear);
            _stripRt = stripGo.GetComponent<RectTransform>();
            _stripRt.pivot = new Vector2(0.5f, 0.5f);
            _stripRt.sizeDelta = new Vector2(0f, 84f);

            var frameGo = FastMenuWidgets.CreateRect("CenterYellowFrame", _barRoot.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Color.clear);
            var frt = frameGo.GetComponent<RectTransform>();
            frt.pivot = new Vector2(0.5f, 0.5f);
            frt.sizeDelta = new Vector2(SlotWidth + 6f, 84f);
            frameGo.GetComponent<Image>().raycastTarget = false;
            Color yCol = new Color(0.98f, 0.85f, 0.20f, 1f);
            void AddEdge(string eName, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
            {
                var eg = FastMenuWidgets.CreateRect(eName, frameGo.transform, aMin, aMax, yCol);
                var ert = eg.GetComponent<RectTransform>();
                ert.offsetMin = oMin;
                ert.offsetMax = oMax;
                eg.GetComponent<Image>().raycastTarget = false;
            }
            AddEdge("Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -3f), Vector2.zero);
            AddEdge("Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 3f));
            AddEdge("Left", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(3f, 0f));
            AddEdge("Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-3f, 0f), Vector2.zero);

            _barRoot.SetActive(false);
        }

        private static List<Magazine> CollectCompatibleMags(EFT.Player mp, Weapon? weapon)
        {
            var list = new List<Magazine>();
            if (weapon == null) return list;
            var invCtrl = mp.InventoryController;
            var eq = invCtrl?.Inventory?.Equipment;
            var magSlot = weapon.GetMagazineSlot();
            if (eq == null || invCtrl == null || magSlot == null) return list;

            foreach (var st in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets })
            {
                if (eq.GetSlot(st)?.ContainedItem is CompoundItem ci)
                {
                    foreach (var mag in ci.GetAllItems().OfType<Magazine>())
                    {
                        if (mag == null || list.Contains(mag)) continue;
                        if (magSlot.CanAccept(mag))
                            list.Add(mag);
                    }
                }
            }
            return list;
        }

        private void RebuildStrip()
        {
            if (_stripRt == null) return;
            for (int i = _stripRt.childCount - 1; i >= 0; i--)
                Destroy(_stripRt.GetChild(i).gameObject);

            float step = SlotWidth + SlotSpacing;
            float totalW = _mags.Count * step;
            _stripRt.sizeDelta = new Vector2(totalW, 84f);

            for (int i = 0; i < _mags.Count; i++)
            {
                var mag = _mags[i];
                var slot = FastMenuWidgets.CreatePanel($"MSlot_{i}", _stripRt,
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    FastMenuWidgets.SlotBg, FastMenuWidgets.BorderOlive);
                var srt = slot.GetComponent<RectTransform>();
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.sizeDelta = new Vector2(SlotWidth, 78f);
                srt.anchoredPosition = new Vector2(i * step + step * 0.5f, 0f);

                var iconGo = FastMenuWidgets.CreateRect("Icon", slot.transform,
                    new Vector2(0.08f, 0.22f), new Vector2(0.92f, 0.90f), Color.white);
                var img = iconGo.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                CustomDragState.BindItemIcon(img, mag);

                var cntLbl = FastMenuWidgets.CreateText(slot.transform, _font, $"{mag.Count}/{mag.MaxCount}", 12f,
                    new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.26f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                cntLbl.enableWordWrapping = false;
                cntLbl.overflowMode = TextOverflowModes.Ellipsis;
            }
            UpdateStripPosition();
        }

        private void UpdateStripPosition()
        {
            if (_stripRt == null || _mags.Count == 0) return;
            float step = SlotWidth + SlotSpacing;
            float totalW = _mags.Count * step;
            float slotCenterX = (_selectedIdx * step + step * 0.5f) - totalW * 0.5f;
            _stripRt.anchoredPosition = new Vector2(-slotCenterX, 0f);
        }

        private void Update()
        {
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var mp = gw?.MainPlayer;
            if (!FastMenuPlugin.IsRaidUiActive || mp == null || mp.HealthController == null || !mp.HealthController.IsAlive ||
                InRaidInventoryHUD.IsOpen || InRaidPauseOverlay.IsOpen)
            {
                if (_wheelActivated || _pendingHold) ResetState();
                return;
            }

            bool modHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ||
                           Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                           Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            if (Input.GetKeyDown(KeyCode.R))
            {
                if (modHeld)
                {
                    _pendingHold = false;
                    if (_wheelActivated) ResetState();
                }
                else
                {
                    _pendingHold = true;
                    _holdStartTime = Time.unscaledTime;
                }
            }

            if (Input.GetKey(KeyCode.R))
            {
                if (modHeld)
                {
                    _pendingHold = false;
                    if (_wheelActivated) ResetState();
                }
                else
                {
                    float scroll = Input.mouseScrollDelta.y;
                    if (!_wheelActivated && _pendingHold &&
                        (Time.unscaledTime - _holdStartTime >= 0.16f || Mathf.Abs(scroll) > 0.01f))
                    {
                        var weapon = mp.HandsController?.Item as Weapon;
                        var list = CollectCompatibleMags(mp, weapon);
                        if (list.Count >= 1)
                        {
                            _mags.Clear();
                            _mags.AddRange(list);
                            _selectedIdx = 0;
                            _wheelActivated = true;
                            if (_barRoot != null) _barRoot.SetActive(true);
                            RebuildStrip();
                        }
                        else
                        {
                            _pendingHold = false;
                        }
                    }

                    if (_wheelActivated && _mags.Count >= 2 && Mathf.Abs(scroll) > 0.01f)
                    {
                        int delta = scroll > 0f ? -1 : 1;
                        _selectedIdx = Mathf.Clamp(_selectedIdx + delta, 0, _mags.Count - 1);
                        UpdateStripPosition();
                    }
                }
            }

            if (Input.GetKeyUp(KeyCode.R))
            {
                _pendingHold = false;
                if (_wheelActivated)
                {
                    Magazine? chosen = (_selectedIdx >= 0 && _selectedIdx < _mags.Count) ? _mags[_selectedIdx] : null;
                    var weapon = mp.HandsController?.Item as Weapon;
                    ResetState();
                    if (chosen != null && weapon != null)
                    {
                        try
                        {
                            if (_cachedOwner == null)
                                _cachedOwner = mp.GetComponent<GamePlayerOwner>() ?? UnityEngine.Object.FindObjectOfType<GamePlayerOwner>();
                            _cachedOwner?.SwitchMagazine(weapon, chosen);
                        }
                        catch { }
                    }
                }
            }
        }
    }

    internal class InRaidQuickSlotsOverlay : MonoBehaviour
    {
        private const string PrefShowQuickBar = "FastMenu_ShowInRaidQuickBar";
        private static InRaidQuickSlotsOverlay? _instance;

        private TMP_FontAsset? _font;
        private Material? _outlinedMat;
        private RectTransform? _rootRt;
        private RectTransform? _rowRt;
        private InRaidOverlayEditFrame? _editFrame;
        private float _nextRefreshAt;
        private string _lastSignature = "";

        public static bool IsUserVisible => PlayerPrefs.GetInt(PrefShowQuickBar, 1) == 1;

        public static void SetUserVisible(bool visible)
        {
            PlayerPrefs.SetInt(PrefShowQuickBar, visible ? 1 : 0);
            PlayerPrefs.Save();
            if (_instance != null)
            {
                _instance.gameObject.SetActive(visible);
                if (visible) _instance.Refresh(force: true);
            }
        }

        public static void Show()
        {
            if (_instance == null)
            {
                var go = new GameObject("FastMenu_InRaidQuickSlotsOverlay", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                DontDestroyOnLoad(go);
                var canvas = go.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 192;

                var scaler = go.GetComponent<CanvasScaler>();
                FastMenuWidgets.ApplyAdaptiveCanvasScale(scaler);

                _instance = go.AddComponent<InRaidQuickSlotsOverlay>();
                _instance.BuildUI();
            }
            _instance.gameObject.SetActive(IsUserVisible);
            if (IsUserVisible) _instance.Refresh(force: true);
        }

        public static void Hide()
        {
            if (_instance != null)
            {
                Destroy(_instance.gameObject);
                _instance = null;
            }
        }

        private void BuildUI()
        {
            _font = FastMenuWidgets.GetTarkovFont();
            if (_font != null && _font.material != null)
            {
                _outlinedMat = new Material(_font.material);
                _outlinedMat.EnableKeyword("OUTLINE_ON");
                _outlinedMat.EnableKeyword("UNDERLAY_ON");
                _outlinedMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.14f);
                _outlinedMat.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(0, 0, 0, 230));
                _outlinedMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.4f);
                _outlinedMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.4f);
                _outlinedMat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.20f);
                _outlinedMat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.15f);
                _outlinedMat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.85f));
            }

            // Draggable, resizable, lockable quick slots bar via shared helper
            var rootGo = FastMenuWidgets.CreateRect("QuickSlotsRoot", transform,
                Vector2.zero, Vector2.zero, Color.clear);
            rootGo.GetComponent<Image>().raycastTarget = false;
            _rootRt = rootGo.GetComponent<RectTransform>();

            var rowGo = new GameObject("QuickSlotsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            rowGo.transform.SetParent(rootGo.transform, false);
            _rowRt = rowGo.GetComponent<RectTransform>();
            _rowRt.anchorMin = new Vector2(0f, 1f);
            _rowRt.anchorMax = new Vector2(0f, 1f);
            _rowRt.pivot = new Vector2(0f, 1f);
            _rowRt.anchoredPosition = Vector2.zero;

            _editFrame = InRaidOverlayEditFrame.Attach(
                _rootRt,
                _font,
                "QuickSlots",
                Loc.T("ОБД", "QSL"),
                new Vector2(760f, 1044f),
                new Vector2(400f, 64f),
                new Vector2(180f, 36f),
                new Vector2(960f, 200f),
                scaleContent: _rowRt,
                baseContentSize: new Vector2(400f, 64f),
                defaultFontSize: 11,
                minFont: 6,
                maxFont: 28,
                onFontChanged: sz =>
                {
                    if (_rowRt == null) return;
                    foreach (var t in _rowRt.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        if (t != null) t.fontSize = sz;
                    }
                });

            var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.UpperCenter;
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var csf = rowGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private void Update()
        {
            if (!CustomDragState.IsActuallyInRaid) return;
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (mp == null || mp.HealthController == null || !mp.HealthController.IsAlive) return;
            _editFrame?.SetEditMode(InRaidInventoryHUD.IsOpen);
            if (Time.unscaledTime >= _nextRefreshAt)
            {
                _nextRefreshAt = Time.unscaledTime + 0.2f;
                Refresh(force: false);
            }
        }

        private static readonly (EBoundItem Key, string Label)[] BoundOrder =
        {
            (EBoundItem.Item4, "4"),
            (EBoundItem.Item5, "5"),
            (EBoundItem.Item6, "6"),
            (EBoundItem.Item7, "7"),
            (EBoundItem.Item8, "8"),
            (EBoundItem.Item9, "9"),
            (EBoundItem.Item10, "0")
        };

        private void Refresh(bool force)
        {
            if (_rowRt == null) return;
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            var invCtrl = mp?.InventoryController;
            var inv = invCtrl?.Inventory;
            var eq = inv?.Equipment;
            if (eq == null) return;

            CustomQuickSlotsBar.TryAutoRebind(invCtrl);

            var entries = new List<(string Label, Item Item, bool IsMemory)>(11);
            void TryAddSlot(EquipmentSlot slot, string label)
            {
                var it = eq.GetSlot(slot)?.ContainedItem;
                if (it != null) entries.Add((label, it, false));
            }

            TryAddSlot(EquipmentSlot.Scabbard, CustomQuickSlotsBar.GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Knife, "V"));
            TryAddSlot(EquipmentSlot.Holster, CustomQuickSlotsBar.GetGameKeyShortLabel(EFT.InputSystem.EGameKey.SecondaryWeapon, "1"));
            TryAddSlot(EquipmentSlot.FirstPrimaryWeapon, CustomQuickSlotsBar.GetGameKeyShortLabel(EFT.InputSystem.EGameKey.PrimaryWeaponFirst, "2"));
            TryAddSlot(EquipmentSlot.SecondPrimaryWeapon, CustomQuickSlotsBar.GetGameKeyShortLabel(EFT.InputSystem.EGameKey.PrimaryWeaponSecond, "3"));

            var bound = inv?.FastAccess?.BoundItems;
            foreach (var (key, label) in BoundOrder)
            {
                string dispLbl = CustomQuickSlotsBar.ResolveSlotLabel(key, label);
                if (bound != null && bound.TryGetValue(key, out var item) && item != null)
                {
                    CustomQuickSlotsBar.RememberBind(key, item);
                    entries.Add((dispLbl, item, false));
                }
                else if (CustomQuickSlotsBar.TryGetMemoryItem(key, out var memItem) && memItem != null)
                {
                    entries.Add((dispLbl, memItem, true));
                }
            }

            string heldId = mp?.HandsController?.Item?.Id ?? "";
            var sb = new System.Text.StringBuilder(128);
            sb.Append(heldId).Append('|');
            for (int i = 0; i < entries.Count; i++)
                sb.Append(entries[i].Label).Append(':').Append(entries[i].Item.Id).Append(entries[i].IsMemory ? 'M' : 'A').Append(';');
            string sig = sb.ToString();
            if (!force && sig == _lastSignature) return;
            _lastSignature = sig;

            for (int i = _rowRt.childCount - 1; i >= 0; i--)
                Destroy(_rowRt.GetChild(i).gameObject);

            foreach (var (label, item, isMemory) in entries)
            {
                var cellSize = item.CalculateCellSize();
                float h = 42f;
                float w = Mathf.Clamp(h * cellSize.X / Mathf.Max(1, cellSize.Y), 38f, 92f);

                var slotGo = new GameObject($"Quick_{label}", typeof(RectTransform), typeof(LayoutElement));
                slotGo.transform.SetParent(_rowRt, false);
                var le = slotGo.GetComponent<LayoutElement>();
                le.preferredWidth = w;
                le.preferredHeight = h;

                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slotGo.transform, false);
                var irt = iconGo.GetComponent<RectTransform>();
                irt.anchorMin = Vector2.zero;
                irt.anchorMax = Vector2.one;
                irt.offsetMin = new Vector2(2f, 2f);
                irt.offsetMax = new Vector2(-2f, -2f);

                var img = iconGo.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                bool isHeld = !isMemory && !string.IsNullOrEmpty(heldId) && item.Id == heldId;
                Color targetCol = isMemory
                    ? new Color(0.45f, 0.45f, 0.45f, 0.45f)
                    : (isHeld ? Color.white : new Color(0.92f, 0.92f, 0.92f, 0.88f));
                CustomDragState.BindItemIcon(img, item, targetCol);

                var lblGo = new GameObject("Key", typeof(RectTransform), typeof(TextMeshProUGUI));
                lblGo.transform.SetParent(slotGo.transform, false);
                var lrt = lblGo.GetComponent<RectTransform>();
                lrt.anchorMin = new Vector2(0f, 1f);
                lrt.anchorMax = new Vector2(0f, 1f);
                lrt.pivot = new Vector2(0f, 1f);
                lrt.anchoredPosition = new Vector2(1f, 0f);
                lrt.sizeDelta = new Vector2(18f, 16f);

                var tmp = lblGo.GetComponent<TextMeshProUGUI>();
                if (_font != null) tmp.font = _font;
                if (_outlinedMat != null) tmp.fontSharedMaterial = _outlinedMat;
                tmp.fontSize = InRaidOverlayEditFrame.GetFontSize("QuickSlots", 11, 6, 28);
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.TopLeft;
                tmp.color = isMemory
                    ? new Color(0.65f, 0.65f, 0.65f, 0.55f)
                    : (isHeld ? FastMenuWidgets.TextGold : new Color(0.92f, 0.92f, 0.92f, 0.95f));
                tmp.text = label;
                tmp.raycastTarget = false;
            }
        }
    }
}
