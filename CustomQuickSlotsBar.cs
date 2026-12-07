using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomQuickSlotClick : MonoBehaviour, IPointerClickHandler
    {
        public Action<PointerEventData>? OnClick;
        public void OnPointerClick(PointerEventData eventData) => OnClick?.Invoke(eventData);
    }

    internal class CustomQuickSlotsBar : MonoBehaviour
    {
        private static readonly (string Label, EBoundItem Key, bool Bindable)[] SlotsDef =
        {
            ("G", EBoundItem.ItemG, false),
            ("V", EBoundItem.ItemV, false),
            ("1", EBoundItem.Item1, false),
            ("2", EBoundItem.Item2, false),
            ("3", EBoundItem.Item3, false),
            ("4", EBoundItem.Item4, true),
            ("5", EBoundItem.Item5, true),
            ("6", EBoundItem.Item6, true),
            ("7", EBoundItem.Item7, true),
            ("8", EBoundItem.Item8, true),
            ("9", EBoundItem.Item9, true),
            ("0", EBoundItem.Item10, true)
        };

        internal static string GetPressTypeShortLetter(EFT.InputSystem.EPressType pt) => pt switch
        {
            EFT.InputSystem.EPressType.Press => Loc.T("-н.", "-p."),
            EFT.InputSystem.EPressType.Release => Loc.T("-о.", "-r."),
            EFT.InputSystem.EPressType.Continuous => Loc.T("-з.", "-c."),
            EFT.InputSystem.EPressType.DoubleClick => Loc.T("-д.", "-d."),
            _ => ""
        };

        private static string FormatVariantsFirstKey(EFT.InputSystem.KeyGroup? kg)
        {
            if (kg?.variants == null || kg.variants.Count == 0) return "";
            var v = kg.variants[0];
            if (v?.keyCode == null || v.keyCode.Count == 0) return "";
            var nonEmpty = new List<string>();
            foreach (var k in v.keyCode)
            {
                if (k != KeyCode.None)
                {
                    string s = k switch
                    {
                        KeyCode.Mouse0 => "LMB",
                        KeyCode.Mouse1 => "RMB",
                        KeyCode.Mouse2 => "MMB",
                        >= KeyCode.Alpha0 and <= KeyCode.Alpha9 => ((int)(k - KeyCode.Alpha0)).ToString(),
                        >= KeyCode.Keypad0 and <= KeyCode.Keypad9 => $"N{(int)(k - KeyCode.Keypad0)}",
                        _ => k.ToString()
                    };
                    nonEmpty.Add(s);
                }
            }
            return nonEmpty.Count > 0 ? string.Join("+", nonEmpty) : "";
        }

        internal static string GetGameKeyShortLabel(EFT.InputSystem.EGameKey gameKey, string fallback, bool includePressLetter = false)
        {
            try
            {
                var sm = Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance;
                var list = sm?.Control?.Settings?.UserKeyBindings?.Value;
                if (list != null)
                {
                    foreach (var kg in list)
                    {
                        if (kg == null || kg.keyName != gameKey) continue;
                        string baseKey = FormatVariantsFirstKey(kg);
                        if (!string.IsNullOrEmpty(baseKey))
                        {
                            if (!includePressLetter) return baseKey;
                            int sameKeyCount = 0;
                            foreach (var other in list)
                            {
                                if (other == null) continue;
                                if (other.keyName < EFT.InputSystem.EGameKey.Slot4 || other.keyName > EFT.InputSystem.EGameKey.Slot0) continue;
                                if (string.Equals(FormatVariantsFirstKey(other), baseKey, StringComparison.Ordinal))
                                    sameKeyCount++;
                            }
                            return sameKeyCount > 1 ? baseKey + GetPressTypeShortLetter(kg.pressType) : baseKey;
                        }
                    }
                }
            }
            catch { }
            return fallback;
        }

        private InventoryController _invController = null!;
        private TMP_FontAsset? _font;
        private readonly Dictionary<EBoundItem, Image> _slotIcons = new();
        private readonly Dictionary<EBoundItem, TextMeshProUGUI> _slotCounts = new();
        private readonly Dictionary<EBoundItem, (TextMeshProUGUI Label, string Fallback)> _slotLabels = new();
        private static readonly Dictionary<EFT.InputSystem.EGameKey, float> _lastTapTime = new();
        private static readonly Dictionary<EFT.InputSystem.EGameKey, float> _holdStartTime = new();
        private static readonly HashSet<EFT.InputSystem.EGameKey> _holdTriggered = new();
        internal static readonly Dictionary<EBoundItem, string> SharedMemoryTemplateIds = new();
        internal static readonly Dictionary<EBoundItem, Item> SharedMemoryItems = new();
        private readonly HashSet<InventoryController> _subscribedControllers = new();
        private bool _isAutoRebinding;

        internal static void RememberBind(EBoundItem key, Item? item)
        {
            if (item == null || key < EBoundItem.Item4 || key > EBoundItem.Item10) return;
            foreach (var k in new List<EBoundItem>(SharedMemoryItems.Keys))
            {
                if (k != key && SharedMemoryItems[k]?.Id == item.Id)
                {
                    SharedMemoryItems.Remove(k);
                    SharedMemoryTemplateIds.Remove(k);
                }
            }
            SharedMemoryTemplateIds[key] = item.StringTemplateId;
            SharedMemoryItems[key] = item;
        }

        internal static void ForgetBind(EBoundItem key)
        {
            SharedMemoryTemplateIds.Remove(key);
            SharedMemoryItems.Remove(key);
        }

        internal static bool TryGetMemoryItem(EBoundItem key, out Item? item)
        {
            return SharedMemoryItems.TryGetValue(key, out item) && item != null;
        }

        public void Init(InventoryController invController, TMP_FontAsset? font)
        {
            _font = font;
            BuildBar();
            SetInventoryController(invController);
        }

        public void SetInventoryController(InventoryController invController)
        {
            if (invController == null) return;
            _invController = invController;
            if (_subscribedControllers.Add(invController))
            {
                var captured = invController;
                invController.AddItemEvent += _ => { if (this != null && gameObject != null && _invController == captured) Refresh(); };
                invController.RemoveItemEvent += _ => { if (this != null && gameObject != null && _invController == captured) Refresh(); };
                invController.RefreshItemEvent += _ => { if (this != null && gameObject != null && _invController == captured) Refresh(); };
            }
            Refresh();
        }

        private void BuildBar()
        {
            var hlg = gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(4, 4, 4, 4);
            hlg.spacing = 4f;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            foreach (var (label, key, bindable) in SlotsDef)
            {
                var slotGo = new GameObject($"QuickSlot_{label}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(CustomDropZone), typeof(CustomQuickSlotClick));
                slotGo.transform.SetParent(transform, false);
                slotGo.GetComponent<Image>().color = new Color(0.06f, 0.065f, 0.075f, 1f);

                var outl = slotGo.GetComponent<Outline>();
                outl.effectColor = new Color(0.32f, 0.30f, 0.24f, 0.85f);
                outl.effectDistance = new Vector2(1f, -1f);

                // Key label top-left
                var lblGo = new GameObject("KeyLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
                lblGo.transform.SetParent(slotGo.transform, false);
                var lrt = lblGo.GetComponent<RectTransform>();
                lrt.anchorMin = new Vector2(0.08f, 0.60f);
                lrt.anchorMax = new Vector2(0.85f, 0.96f);
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = Vector2.zero;
                var ltmp = lblGo.GetComponent<TextMeshProUGUI>();
                if (_font != null) ltmp.font = _font;
                _slotLabels[key] = (ltmp, label);
                ltmp.text = ResolveSlotLabel(key, label);
                ltmp.fontSize = 12f;
                ltmp.alignment = TextAlignmentOptions.TopLeft;
                ltmp.color = new Color(0.68f, 0.65f, 0.56f, 1f);
                ltmp.raycastTarget = false;

                // Item icon
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slotGo.transform, false);
                var irt = iconGo.GetComponent<RectTransform>();
                irt.anchorMin = new Vector2(0.10f, 0.08f);
                irt.anchorMax = new Vector2(0.90f, 0.88f);
                irt.offsetMin = Vector2.zero;
                irt.offsetMax = Vector2.zero;
                var iconImg = iconGo.GetComponent<Image>();
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                iconImg.enabled = false;
                _slotIcons[key] = iconImg;

                // Stack count bottom-right
                var cntGo = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI));
                cntGo.transform.SetParent(slotGo.transform, false);
                var crt = cntGo.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(0.10f, 0.02f);
                crt.anchorMax = new Vector2(0.94f, 0.36f);
                crt.offsetMin = Vector2.zero;
                crt.offsetMax = Vector2.zero;
                var ctmp = cntGo.GetComponent<TextMeshProUGUI>();
                if (_font != null) ctmp.font = _font;
                ctmp.fontSize = 12f;
                ctmp.alignment = TextAlignmentOptions.BottomRight;
                ctmp.color = new Color(0.75f, 0.88f, 0.58f, 1f);
                ctmp.raycastTarget = false;
                _slotCounts[key] = ctmp;

                if (bindable)
                {
                    var capturedKey = key;
                    slotGo.GetComponent<CustomDropZone>().OnDropAction = _ => TryBindDragged(capturedKey);
                    slotGo.GetComponent<CustomQuickSlotClick>().OnClick = ped =>
                    {
                        if (ped.button == PointerEventData.InputButton.Right)
                        {
                            ForgetBind(capturedKey);
                            _invController.UnbindItem(capturedKey, null);
                            Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
                        }
                    };
                }
            }
        }

        internal static string ResolveSlotLabel(EBoundItem key, string fallback) => key switch
        {
            EBoundItem.ItemV => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Knife, fallback),
            EBoundItem.Item1 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.SecondaryWeapon, fallback),
            EBoundItem.Item2 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.PrimaryWeaponFirst, fallback),
            EBoundItem.Item3 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.PrimaryWeaponSecond, fallback),
            EBoundItem.Item4 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Slot4, fallback, true),
            EBoundItem.Item5 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Slot5, fallback, true),
            EBoundItem.Item6 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Slot6, fallback, true),
            EBoundItem.Item7 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Slot7, fallback, true),
            EBoundItem.Item8 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Slot8, fallback, true),
            EBoundItem.Item9 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Slot9, fallback, true),
            EBoundItem.Item10 => GetGameKeyShortLabel(EFT.InputSystem.EGameKey.Slot0, fallback, true),
            _ => fallback
        };

        internal static bool IsGameKeyTriggered(EFT.InputSystem.EGameKey gameKey, KeyCode fallback1, KeyCode fallback2)
        {
            try
            {
                var sm = Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance;
                var list = sm?.Control?.Settings?.UserKeyBindings?.Value;
                if (list != null)
                {
                    foreach (var kg in list)
                    {
                        if (kg == null || kg.keyName != gameKey || kg.variants == null) continue;
                        bool anyBound = false;
                        foreach (var v in kg.variants)
                        {
                            if (v?.keyCode == null || v.keyCode.Count == 0) continue;
                            var nonNone = new List<KeyCode>();
                            foreach (var k in v.keyCode)
                            {
                                if (k != KeyCode.None) nonNone.Add(k);
                            }
                            if (nonNone.Count == 0) continue;
                            anyBound = true;

                            bool CheckChord(EFT.InputSystem.EPressType pt)
                            {
                                if (nonNone.Count == 1)
                                {
                                    KeyCode k = nonNone[0];
                                    switch (pt)
                                    {
                                        case EFT.InputSystem.EPressType.Release:
                                            return Input.GetKeyUp(k);
                                        case EFT.InputSystem.EPressType.DoubleClick:
                                            if (Input.GetKeyDown(k))
                                            {
                                                float now = Time.unscaledTime;
                                                if (_lastTapTime.TryGetValue(gameKey, out float prev) && (now - prev) <= 0.35f)
                                                {
                                                    _lastTapTime.Remove(gameKey);
                                                    return true;
                                                }
                                                _lastTapTime[gameKey] = now;
                                            }
                                            return false;
                                        case EFT.InputSystem.EPressType.Continuous:
                                            if (Input.GetKeyDown(k))
                                            {
                                                _holdStartTime[gameKey] = Time.unscaledTime;
                                                _holdTriggered.Remove(gameKey);
                                            }
                                            if (Input.GetKey(k) && !_holdTriggered.Contains(gameKey) &&
                                                _holdStartTime.TryGetValue(gameKey, out float hs) && (Time.unscaledTime - hs) >= 0.25f)
                                            {
                                                _holdTriggered.Add(gameKey);
                                                return true;
                                            }
                                            if (Input.GetKeyUp(k))
                                            {
                                                _holdStartTime.Remove(gameKey);
                                                _holdTriggered.Remove(gameKey);
                                            }
                                            return false;
                                        default:
                                            return Input.GetKeyDown(k);
                                    }
                                }
                                else
                                {
                                    bool allHeld = true;
                                    bool anyDown = false;
                                    bool anyUp = false;
                                    foreach (var k in nonNone)
                                    {
                                        if (Input.GetKeyDown(k)) anyDown = true;
                                        if (Input.GetKeyUp(k)) anyUp = true;
                                        if (!Input.GetKey(k) && !Input.GetKeyUp(k)) { allHeld = false; }
                                    }
                                    return pt == EFT.InputSystem.EPressType.Release ? (anyUp && allHeld) : (allHeld && anyDown);
                                }
                            }

                            if (CheckChord(kg.pressType)) return true;
                        }
                        if (anyBound) return false;
                    }
                }
            }
            catch { }
            return Input.GetKeyDown(fallback1) || Input.GetKeyDown(fallback2);
        }

        private void Update()
        {
            if (_invController == null || CustomDragState.IsScavSelected) return;
            var hovered = CustomDragState.HoveredItem;
            if (hovered == null) return;
            var es = EventSystem.current;
            var selGo = es != null ? es.currentSelectedGameObject : null;
            if (selGo != null && selGo.GetComponent<TMP_InputField>() != null) return;

            EBoundItem? pressedKey = null;
            if (IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot4, KeyCode.Alpha4, KeyCode.Keypad4)) pressedKey = EBoundItem.Item4;
            else if (IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot5, KeyCode.Alpha5, KeyCode.Keypad5)) pressedKey = EBoundItem.Item5;
            else if (IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot6, KeyCode.Alpha6, KeyCode.Keypad6)) pressedKey = EBoundItem.Item6;
            else if (IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot7, KeyCode.Alpha7, KeyCode.Keypad7)) pressedKey = EBoundItem.Item7;
            else if (IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot8, KeyCode.Alpha8, KeyCode.Keypad8)) pressedKey = EBoundItem.Item8;
            else if (IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot9, KeyCode.Alpha9, KeyCode.Keypad9)) pressedKey = EBoundItem.Item9;
            else if (IsGameKeyTriggered(EFT.InputSystem.EGameKey.Slot0, KeyCode.Alpha0, KeyCode.Keypad0)) pressedKey = EBoundItem.Item10;

            if (pressedKey.HasValue)
            {
                TryBindItem(hovered, pressedKey.Value);
            }
        }

        private void TryBindDragged(EBoundItem key)
        {
            var dragged = CustomDragState.DraggedItem;
            if (dragged == null || _invController == null) return;
            TryBindItem(dragged, key);
        }

        private void TryBindItem(Item item, EBoundItem key)
        {
            if (item == null || _invController == null) return;
            if (!_invController.IsAtBindablePlace(item)) return;

            var bound = _invController.Inventory?.FastAccess?.BoundItems;
            if (bound != null)
            {
                if (bound.ContainsKey(key))
                    try { _invController.UnbindItem(key, null); } catch { }
                foreach (var kv in new List<KeyValuePair<EBoundItem, Item>>(bound))
                {
                    if (kv.Key != key && kv.Value?.Id == item.Id)
                        try { _invController.UnbindItem(kv.Key, null); } catch { }
                }
            }

            var res = BindResult.Run(_invController, item, key, false);
            if (res.Succeeded)
            {
                RememberBind(key, item);
                _ = _invController.TryRunNetworkTransaction(res, null);
                Refresh();
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        public void Refresh()
        {
            if (_invController?.FastAccess == null) return;

            if (!_isAutoRebinding)
            {
                _isAutoRebinding = true;
                try
                {
                    TryAutoRebindFromMemory();
                }
                finally
                {
                    _isAutoRebinding = false;
                }
            }

            foreach (var (_, key, _) in SlotsDef)
            {
                Item? item = GetDisplayItemForSlot(key);
                if (_slotIcons.TryGetValue(key, out var img))
                {
                    if (item != null)
                    {
                        img.enabled = true;
                        CustomDragState.BindItemIcon(img, item, Color.white);
                        if (key >= EBoundItem.Item4 && key <= EBoundItem.Item10)
                            RememberBind(key, item);
                    }
                    else if (key >= EBoundItem.Item4 && key <= EBoundItem.Item10 &&
                             TryGetMemoryItem(key, out var memItem) && memItem != null)
                    {
                        img.enabled = true;
                        CustomDragState.BindItemIcon(img, memItem, new Color(0.45f, 0.45f, 0.45f, 0.45f));
                    }
                    else
                    {
                        img.enabled = false;
                        img.sprite = null;
                    }
                }

                if (_slotCounts.TryGetValue(key, out var cnt))
                {
                    cnt.text = item != null && item.StackObjectsCount > 1 ? item.StackObjectsCount.ToString() : "";
                }
                if (_slotLabels.TryGetValue(key, out var lblPair) && lblPair.Label != null)
                {
                    string nextLbl = ResolveSlotLabel(key, lblPair.Fallback);
                    if (lblPair.Label.text != nextLbl) lblPair.Label.text = nextLbl;
                }
            }
        }

        private void OnEnable()
        {
            if (_invController != null) Refresh();
        }

        private Item? GetDisplayItemForSlot(EBoundItem key)
        {
            if (key == EBoundItem.Item1) return _invController.Inventory?.Equipment?.GetSlot(EquipmentSlot.Holster)?.ContainedItem;
            if (key == EBoundItem.Item2) return _invController.Inventory?.Equipment?.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem;
            if (key == EBoundItem.Item3) return _invController.Inventory?.Equipment?.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem;
            if (key == EBoundItem.ItemV) return _invController.Inventory?.Equipment?.GetSlot(EquipmentSlot.Scabbard)?.ContainedItem;
            return _invController.FastAccess.GetBoundItem(key);
        }

        private void TryAutoRebindFromMemory()
        {
            TryAutoRebind(_invController);
        }

        internal static void TryAutoRebind(InventoryController? invController)
        {
            if (SharedMemoryTemplateIds.Count == 0 || invController?.Inventory?.Equipment == null || invController.FastAccess == null) return;

            foreach (var kv in new Dictionary<EBoundItem, string>(SharedMemoryTemplateIds))
            {
                if (invController.FastAccess.GetBoundItem(kv.Key) != null) continue;

                var candidate = FindBindableItemByTemplate(invController, kv.Value);
                if (candidate != null)
                {
                    var res = BindResult.Run(invController, candidate, kv.Key, false);
                    if (res.Succeeded)
                    {
                        SharedMemoryItems[kv.Key] = candidate;
                        _ = invController.TryRunNetworkTransaction(res, null);
                    }
                }
            }
        }

        private static Item? FindBindableItemByTemplate(InventoryController invController, string templateId)
        {
            foreach (var slotType in new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets })
            {
                var container = invController.Inventory.Equipment.GetSlot(slotType)?.ContainedItem as CompoundItem;
                if (container?.Grids == null) continue;
                foreach (var grid in container.Grids)
                {
                    foreach (var kv in grid.ItemCollection)
                    {
                        if (kv.Key.StringTemplateId == templateId && invController.IsAtBindablePlace(kv.Key))
                            return kv.Key;
                    }
                }
            }
            return null;
        }
    }
}
