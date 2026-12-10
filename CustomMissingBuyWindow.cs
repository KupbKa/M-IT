using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EFT;
using EFT.InventoryLogic;
using EFT.Trading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    /// <summary>
    /// Единое окно обмена, крафта, постройки и покупки сборки:
    /// - Работает как временный инвентарь: если нужно 3 зажигалки и 2 спичек, показываются все 3+2 слота отдельно с реальными пропорциями предметов.
    /// - Изначально слоты серые; клик открывает всплывающий выбор без фона и крестика (только иконки предметов в их реальных размерах).
    /// - Клик вне иконок закрывает всплывающий выбор.
    /// - Сумма считается по всем выбранным слотам.
    /// </summary>
    internal class CustomMissingBuyWindow : MonoBehaviour
    {
        private static CustomMissingBuyWindow? _active;
        private const string RefTraderId = "6617beeaa9cfa777ca915b7c";
        private const string GpCoinTplId = "5d235b4d86f7742e017bc88a";

        private string _title = "";
        private string _actionLabel = "";
        private InventoryController _invController = null!;
        private TMP_FontAsset? _font;
        private Func<Dictionary<string, List<Item>>, Task>? _onCompleted;
        private Action? _onClosed;
        private bool _pickOneMode;

        private RectTransform _gridHost = null!;
        private TextMeshProUGUI _statusText = null!;
        private Button _actionBtn = null!;
        private TextMeshProUGUI _actionBtnTxt = null!;
        private Button? _skipBtn;
        private IReadOnlyDictionary<string, List<string>>? _childTplsByContainer;
        private GameObject? _pickerPopup;
        private readonly List<RectTransform> _pickerTiles = new();
        private int _pickerOpenedFrame;
        private bool _requireFull100 = true;
        private bool _requireWorkingWeapon = true;
        private Button? _full100Btn;
        private Button? _workingWepBtn;
        private Button? _closeBtn;
        private GameObject? _busyOverlay;
        private RectTransform? _busyFillRt;
        private TextMeshProUGUI? _busyText;
        private bool _isBusy;

        private readonly List<NeededEntry> _entries = new();
        private readonly Dictionary<string, List<OfferVariant>> _variantsByTpl = new();
        private readonly Dictionary<int, OfferVariant?> _selectedBySlot = new();
        private readonly Dictionary<string, Item> _dummyItemsByTpl = new();
        private readonly HashSet<string> _failedOfferIds = new(StringComparer.OrdinalIgnoreCase);

        internal sealed class NeededEntry
        {
            public int SlotIndex;
            public string TemplateId = "";
            public int NeedCount = 1;
        }

        private sealed class OfferVariant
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
            public string? BlockReason;
            public bool IsDisabled => !string.IsNullOrEmpty(BlockReason) || (!IsStash && Trader == null && RagfairOffer == null);
        }

        public static bool IsOpen => _active != null;

        public static void CloseActive()
        {
            if (_active != null)
            {
                Destroy(_active.gameObject);
                _active = null;
            }
        }

        public static void Open(
            string title,
            IEnumerable<(string TemplateId, int NeedCount)> items,
            InventoryController invController,
            Transform canvasRoot,
            TMP_FontAsset? font,
            Func<Dictionary<string, List<Item>>, Task>? onCompleted = null,
            string? actionLabel = null,
            IReadOnlyDictionary<string, List<string>>? childTplsByContainer = null,
            Action? onClosed = null,
            bool pickOneMode = false)
        {
            CloseActive();
            if (invController == null || canvasRoot == null) return;

            var grouped = items
                .Where(x => !string.IsNullOrEmpty(x.TemplateId) && x.NeedCount > 0)
                .GroupBy(x => x.TemplateId)
                .Select(g => (TemplateId: g.Key, NeedCount: g.Sum(x => x.NeedCount)))
                .ToList();
            if (grouped.Count == 0) return;

            var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
            var list = new List<NeededEntry>();
            int slotIdx = 0;
            foreach (var g in grouped)
            {
                Item? probe = factory?.GetPresetItem(g.TemplateId) ?? factory?.CreateItem(MongoID.Generate(), g.TemplateId, null);
                bool isMoney = g.TemplateId == "5449016a4bdc2d6f028b456f"
                    || g.TemplateId == "5696686a4bdc2da3298b456a"
                    || g.TemplateId == "569668774bdc2da2298b4568"
                    || g.TemplateId == GpCoinTplId;
                bool keepGrouped = g.NeedCount > 20 || isMoney || probe is Ammo;
                if (keepGrouped)
                {
                    list.Add(new NeededEntry { SlotIndex = slotIdx++, TemplateId = g.TemplateId, NeedCount = g.NeedCount });
                }
                else
                {
                    for (int k = 0; k < g.NeedCount; k++)
                        list.Add(new NeededEntry { SlotIndex = slotIdx++, TemplateId = g.TemplateId, NeedCount = 1 });
                }
            }

            var win = FastMenuWidgets.CreatePanel("UnifiedMissingBuyWin", canvasRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.05f, 0.055f, 0.06f, 0.99f), FastMenuWidgets.BorderOlive);
            var rt = win.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(540f, 520f);
            rt.anchoredPosition = Vector2.zero;
            win.AddComponent<BringWindowToFrontOnDown>().TargetWindow = rt;

            _active = win.AddComponent<CustomMissingBuyWindow>();
            _active._title = title;
            _active._actionLabel = string.IsNullOrEmpty(actionLabel) ? Loc.T("ОБМЕНЯТЬ", "BARTER") : actionLabel;
            _active._invController = invController;
            _active._font = font;
            _active._onCompleted = onCompleted;
            _active._onClosed = onClosed;
            _active._pickOneMode = pickOneMode;
            _active._childTplsByContainer = childTplsByContainer;
            _active._entries.AddRange(list);

            _active.BuildUI();
            _ = _active.RefreshAllOffersAsync();
        }

        private void Update()
        {
            if (_pickerPopup == null) return;
            if (Time.frameCount <= _pickerOpenedFrame) return;

            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))
            {
                Vector2 mouse = Input.mousePosition;
                bool insideAny = false;
                for (int i = 0; i < _pickerTiles.Count; i++)
                {
                    var tile = _pickerTiles[i];
                    if (tile != null && RectTransformUtility.RectangleContainsScreenPoint(tile, mouse, null))
                    {
                        insideAny = true;
                        break;
                    }
                }
                if (!insideAny)
                    ClosePicker();
            }
        }

        private void OnDestroy()
        {
            ClosePicker();
            if (_active == this) _active = null;
            var cb = _onClosed;
            _onClosed = null;
            cb?.Invoke();
        }

        private void ClosePicker()
        {
            _pickerTiles.Clear();
            if (_pickerPopup != null)
            {
                Destroy(_pickerPopup);
                _pickerPopup = null;
            }
        }

        private void BuildUI()
        {
            var header = FastMenuWidgets.CreatePanel("Header", transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.09f, 0.095f, 0.105f, 1f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -34f);
            hrt.offsetMax = Vector2.zero;
            header.AddComponent<CustomWindowDragHeader>().TargetWindow = GetComponent<RectTransform>();

            FastMenuWidgets.CreateText(header.transform, _font, _title, 12f,
                new Vector2(0.02f, 0f), new Vector2(0.60f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            _full100Btn = FastMenuWidgets.CreateButton(header.transform, _font, "100%", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    _requireFull100 = !_requireFull100;
                    UpdateFilterBtnsVisual();
                    _selectedBySlot.Clear();
                    _variantsByTpl.Clear();
                    _ = RefreshAllOffersAsync();
                });
            var f100rt = _full100Btn.GetComponent<RectTransform>();
            f100rt.anchorMin = new Vector2(0.61f, 0.14f);
            f100rt.anchorMax = new Vector2(0.715f, 0.86f);
            f100rt.offsetMin = Vector2.zero;
            f100rt.offsetMax = Vector2.zero;
            var f100Hover = _full100Btn.gameObject.AddComponent<HideoutReqHover>();
            f100Hover.CanvasRoot = transform.root;
            f100Hover.Font = _font;
            f100Hover.Text = Loc.T("100%: выбирать предметы со 100% прочностью, ресурсом и лечением (кроме патронов)", "100%: pick items with 100% durability, resource, and healing (except ammo)");

            _workingWepBtn = FastMenuWidgets.CreateButton(header.transform, _font, Loc.T("РАБОЧЕЕ", "OPERABLE"), 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    _requireWorkingWeapon = !_requireWorkingWeapon;
                    UpdateFilterBtnsVisual();
                    _selectedBySlot.Clear();
                    _variantsByTpl.Clear();
                    _ = RefreshAllOffersAsync();
                });
            var wwrt = _workingWepBtn.GetComponent<RectTransform>();
            wwrt.anchorMin = new Vector2(0.725f, 0.14f);
            wwrt.anchorMax = new Vector2(0.905f, 0.86f);
            wwrt.offsetMin = Vector2.zero;
            wwrt.offsetMax = Vector2.zero;
            var wwHover = _workingWepBtn.gameObject.AddComponent<HideoutReqHover>();
            wwHover.CanvasRoot = transform.root;
            wwHover.Font = _font;
            wwHover.Text = Loc.T("РАБОЧЕЕ: искать целое рабочее оружие (вкл) или любое (выкл)", "OPERABLE: search functional weapons only (on) or any (off)");
            UpdateFilterBtnsVisual();

            _closeBtn = FastMenuWidgets.CreateButton(header.transform, _font, "X", 12f,
                FastMenuWidgets.BtnDanger, FastMenuWidgets.TextBeige, () => Destroy(gameObject));
            var crt = _closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.92f, 0.12f);
            crt.anchorMax = new Vector2(0.985f, 0.88f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            var scrollHost = FastMenuWidgets.CreateRect("ScrollHost", transform,
                new Vector2(0.02f, 0.13f), new Vector2(0.98f, 0.91f), Color.clear);
            var (_, content) = FastMenuWidgets.CreateVerticalScroll(scrollHost.transform, "MissingBuyScroll");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            _gridHost = content;

            _statusText = FastMenuWidgets.CreateText(transform, _font, Loc.T("Поиск предметов в схроне и на рынке...", "Searching items in stash and market..."), 12f,
                new Vector2(0.02f, 0.085f), new Vector2(0.98f, 0.125f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextDim);

            _actionBtn = FastMenuWidgets.CreateButton(transform, _font, _actionLabel, 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => _ = ExecuteExchangeAsync(false));
            _actionBtnTxt = _actionBtn.GetComponentInChildren<TextMeshProUGUI>();
            var bbrt = _actionBtn.GetComponent<RectTransform>();
            bbrt.anchorMin = new Vector2(0.02f, 0.015f);
            bbrt.anchorMax = new Vector2(_onCompleted != null ? 0.64f : 0.98f, 0.080f);
            bbrt.offsetMin = Vector2.zero;
            bbrt.offsetMax = Vector2.zero;
            _actionBtn.interactable = false;

            if (_onCompleted != null)
            {
                _skipBtn = FastMenuWidgets.CreateButton(transform, _font, Loc.Eft("Tutorial_ConfirmationDialog_Decline"), 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => _ = ExecuteExchangeAsync(true));
                var sbrt = _skipBtn.GetComponent<RectTransform>();
                sbrt.anchorMin = new Vector2(0.66f, 0.015f);
                sbrt.anchorMax = new Vector2(0.98f, 0.080f);
                sbrt.offsetMin = Vector2.zero;
                sbrt.offsetMax = Vector2.zero;
                _skipBtn.interactable = false;
            }
        }

        private void UpdateFilterBtnsVisual()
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
                if (t != null) t.color = _workingWepBtn.interactable && _requireWorkingWeapon ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim;
            }
            bool hasWeapons = _dummyItemsByTpl.Values.Any(it => it is Weapon);
            bool hasQuality = _dummyItemsByTpl.Values.Any(it => it != null && (
                it.GetItemComponent<RepairableComponent>() != null ||
                it.GetItemComponent<MedKitComponent>() != null ||
                it.GetItemComponent<ResourceComponent>() != null ||
                it.GetItemComponent<FoodDrinkComponent>() != null));
            if (_workingWepBtn != null) _workingWepBtn.gameObject.SetActive(hasWeapons);
            if (_full100Btn != null)
            {
                _full100Btn.gameObject.SetActive(hasQuality);
                var rt = _full100Btn.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(hasWeapons ? 0.61f : 0.805f, 0.14f);
                    rt.anchorMax = new Vector2(hasWeapons ? 0.715f : 0.91f, 0.86f);
                }
            }
        }

        private static float GetWeaponDurabilityPct(Item? it)
        {
            var rep = it?.GetItemComponent<RepairableComponent>();
            if (rep == null || rep.MaxDurability <= 0f) return 1f;
            return Mathf.Clamp01(rep.Durability / rep.MaxDurability);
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
                if (rep != null && rep.MaxDurability > 0f && rep.Durability < rep.MaxDurability - 0.05f)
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

        private static int GetMarketTier(OfferVariant v)
        {
            if (string.Equals(v.Trader?.Id, RefTraderId, StringComparison.OrdinalIgnoreCase) || v.PriceSuffix == "GP")
                return 2; // Ref / GP last
            if (v.RagfairOffer != null)
                return 1; // Ragfair second
            return 0; // Regular traders first
        }

        private static bool IsBetterMarketOffer(OfferVariant cand, OfferVariant? cur)
        {
            if (cur == null) return true;
            int cTier = GetMarketTier(cand);
            int oTier = GetMarketTier(cur);
            if (cTier != oTier) return cTier < oTier;

            if (cand.Item is Weapon)
            {
                float cPct = GetWeaponDurabilityPct(cand.Item);
                float oPct = GetWeaponDurabilityPct(cur.Item);
                bool cFull = cPct >= 0.999f;
                bool oFull = oPct >= 0.999f;
                if (cFull != oFull) return cFull;
                if (!cFull && Math.Abs(cPct - oPct) > 0.005f) return cPct > oPct;
            }
            return cand.SortRubPrice != cur.SortRubPrice ? cand.SortRubPrice < cur.SortRubPrice : cand.Price < cur.Price;
        }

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
            AddFrom(CustomDragState.EftSession?.Traders);
            return list;
        }

        private List<Item> CollectAllPlayerStashItems()
        {
            var list = new List<Item>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddAll(IEnumerable<Item>? src, Item? skipRoot = null)
            {
                if (src == null) return;
                foreach (var it in src)
                {
                    if (it == null || ReferenceEquals(it, skipRoot) || string.IsNullOrEmpty(it.Id)) continue;
                    if (it is Stash || it is SortingTable) continue;
                    if (CustomDragState.IsItemLockedOrInLockedContainer(it)) continue;
                    if (seen.Add(it.Id))
                        list.Add(it);
                }
            }
            var stash1 = _invController?.Inventory?.Stash;
            AddAll(stash1?.GetAllItems(), stash1);
            var sortTable = _invController?.Inventory?.SortingTable;
            AddAll(sortTable?.GetAllItems(), sortTable);
            var stash2 = CustomDragState.EftSession?.Profile?.Inventory?.Stash;
            if (!ReferenceEquals(stash2, stash1))
                AddAll(stash2?.GetAllItems(), stash2);
            return list;
        }

        private async Task<List<EFT.UI.Ragfair.Offer>> QueryLiveRagfairOffersForTemplateAsync(IEftSession session, string tplId, int limit = 100)
        {
            var result = new List<EFT.UI.Ragfair.Offer>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Collect(IEnumerable<EFT.UI.Ragfair.Offer>? offers)
            {
                if (offers == null) return;
                foreach (var o in offers)
                {
                    if (o == null || string.IsNullOrEmpty(o.Id)) continue;
                    if (o.Item?.StringTemplateId != tplId) continue;
                    if (seenIds.Add(o.Id))
                        result.Add(o);
                }
            }
            bool HasUsableOffer() => result.Any(o =>
                !o.Locked && !o.NotAvailable && o.CanBeBought && o.CurrentItemCount > 0 && o.OnlyMoney &&
                !_failedOfferIds.Contains(o.Id) && MatchesQualityFilters(o.Item));

            int condFrom = _requireFull100 ? 100 : 0;
            bool onlyFunc = _requireWorkingWeapon;

            static async Task<T?> WithTimeout<T>(Task<T> task, int ms = 2500) where T : struct
            {
                var completed = await Task.WhenAny(task, Task.Delay(ms));
                return ReferenceEquals(completed, task) ? await task : null;
            }

            try
            {
                var rBuild = await WithTimeout(session.GetOffers(0, limit, 5, false, 0, 0, 0, 0, 0, condFrom, 100, false, true, 0, onlyFunc,
                    "", "", "", new Dictionary<string, int> { [tplId] = 1 }, 1, false));
                if (this == null || gameObject == null) return result;
                if (rBuild.HasValue && rBuild.Value.Succeed) Collect(rBuild.Value.Value?.offers);

                if (!HasUsableOffer())
                {
                    var rHb = await WithTimeout(session.GetOffers(0, limit, 5, false, 0, 0, 0, 0, 0, condFrom, 100, false, true, 0, onlyFunc,
                        tplId, "", "", new Dictionary<string, int>(), 0, false));
                    if (this == null || gameObject == null) return result;
                    if (rHb.HasValue && rHb.Value.Succeed) Collect(rHb.Value.Value?.offers);
                }

                if (!HasUsableOffer())
                {
                    var rPlayers = await WithTimeout(session.GetOffers(0, limit, 5, false, 0, 0, 0, 0, 0, condFrom, 100, false, true, 2, onlyFunc,
                        "", "", "", new Dictionary<string, int> { [tplId] = 1 }, 1, false));
                    if (this == null || gameObject == null) return result;
                    if (rPlayers.HasValue && rPlayers.Value.Succeed) Collect(rPlayers.Value.Value?.offers);
                }
            }
            catch { }
            return result;
        }

        private async Task RefreshAllOffersAsync()
        {
            _isBusy = true;
            _actionBtn.interactable = false;
            if (_statusText != null) _statusText.text = Loc.T("Загрузка вариантов из схрона, торговцев и барахолки...", "Loading options from stash, traders, and Flea Market...");

            try
            {
                var session = CustomDragState.EftSession;
                var stashItems = CollectAllPlayerStashItems();
                var factory = Comfort.Common.Singleton<EFT.ItemFactory>.Instance;
                var traders = GetAllTraders();
                int playerLv = session?.Profile?.Info?.Level ?? 1;
                int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;

                foreach (var tr in traders)
                {
                    if (tr.CurrentAssortment == null)
                    {
                        try
                        {
                            var refreshTask = tr.RefreshAssortment(true, false);
                            await Task.WhenAny(refreshTask, Task.Delay(2500));
                        }
                        catch { }
                        if (this == null || gameObject == null) return;
                    }
                }

            var stashCountsByTpl = stashItems
                .Where(i => !string.IsNullOrEmpty(i.StringTemplateId))
                .GroupBy(i => i.StringTemplateId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Sum(x => Math.Max(1, x.StackObjectsCount)), StringComparer.OrdinalIgnoreCase);

            var distinctTpls = _entries.Select(e => e.TemplateId).Distinct().ToList();
            foreach (string tplId in distinctTpls)
            {
                int maxNeed = _entries.Where(e => e.TemplateId == tplId).Max(e => e.NeedCount);
                var variants = new List<OfferVariant>();
                var blockedReasons = new List<string>();

                // 1. Stash items
                var inStash = stashItems.Where(i => i.StringTemplateId == tplId && MatchesQualityFilters(i))
                    .OrderByDescending(i => i.GetItemComponent<RepairableComponent>()?.Durability
                        ?? i.GetItemComponent<MedKitComponent>()?.HpResource
                        ?? i.GetItemComponent<ResourceComponent>()?.Value
                        ?? 1f)
                    .ToList();
                int totalStashCount = inStash.Sum(i => Math.Max(1, i.StackObjectsCount));

                if (maxNeed == 1 && inStash.Count > 0)
                {
                    foreach (var stIt in inStash)
                    {
                        string cond = FormatConditionText(stIt);
                        string fir = stIt.SpawnedInSession ? " [✓]" : "";
                        string lbl = !string.IsNullOrEmpty(cond) ? $"{Loc.Eft("Tutorial_TabGearStash_Title")} ({cond}){fir}" : $"{Loc.Eft("Tutorial_TabGearStash_Title")}{fir}";
                        variants.Add(new OfferVariant
                        {
                            Item = stIt,
                            IsStash = true,
                            StashCount = stIt.StackObjectsCount,
                            Price = 0,
                            SellerLabel = lbl
                        });
                    }
                }
                else if (totalStashCount >= maxNeed && inStash.Count > 0)
                {
                    variants.Add(new OfferVariant
                    {
                        Item = inStash[0],
                        IsStash = true,
                        StashCount = totalStashCount,
                        Price = 0,
                        SellerLabel = $"{Loc.Eft("Tutorial_TabGearStash_Title")} ({totalStashCount})"
                    });
                }

                // 2. Collect purchasable offers (Trader money + Ragfair money), sorted cheapest first
                OfferVariant? cheapestMarket = null;
                var marketOffers = new List<OfferVariant>();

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
                        if (!MatchesQualityFilters(it)) continue;
                        string trName = Loc.TraderName(tr);
                        if (!it.UnlimitedCount && it.StackObjectsCount < maxNeed)
                        {
                            blockedReasons.Add(Loc.T($"{trName}: нет в наличии", $"{trName}: out of stock"));
                            continue;
                        }
                        if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent + maxNeed > it.BuyRestrictionMax)
                        {
                            blockedReasons.Add(Loc.T($"{trName}: лимит ({it.BuyRestrictionCurrent}/{it.BuyRestrictionMax})", $"{trName}: limit ({it.BuyRestrictionCurrent}/{it.BuyRestrictionMax})"));
                            continue;
                        }
                        if (!isFence)
                        {
                            int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                            if (reqLl > tr.LoyaltyLevel)
                            {
                                blockedReasons.Add(Loc.T($"Нужен {trName} УР.{reqLl}", $"Requires {trName} LL{reqLl}"));
                                continue;
                            }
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
                        long realPrice = (long)Math.Ceiling((double)reqs[0][0].count);
                        long sortRub = (long)Math.Ceiling(reqs[0][0].count * mult);
                        string suffix = curTpl == "5696686a4bdc2da3298b456a" ? "$"
                                      : curTpl == "569668774bdc2da2298b4568" ? "€"
                                      : curTpl == GpCoinTplId ? "GP" : "₽";
                        if (curTpl == GpCoinTplId)
                        {
                            int gpInStash = stashCountsByTpl.TryGetValue(GpCoinTplId, out var gp) ? gp : 0;
                            if (gpInStash < realPrice * maxNeed)
                            {
                                blockedReasons.Add(Loc.T($"Недостаточно GP ({gpInStash}/{realPrice * maxNeed})", $"Not enough GP ({gpInStash}/{realPrice * maxNeed})"));
                                continue;
                            }
                        }

                        var cand = new OfferVariant
                        {
                            Item = it,
                            IsStash = false,
                            Price = realPrice,
                            SortRubPrice = sortRub,
                            PriceSuffix = suffix,
                            Trader = tr,
                            SellerLabel = Loc.TraderName(tr)
                        };
                        marketOffers.Add(cand);
                        if (IsBetterMarketOffer(cand, cheapestMarket))
                            cheapestMarket = cand;
                    }
                }

                if (session?.RagFair != null && playerLv >= minLv)
                {
                    try
                    {
                        var offers = await QueryLiveRagfairOffersForTemplateAsync(session, tplId, 100);
                        if (this == null || gameObject == null) return;
                        foreach (var off in offers)
                        {
                            if (off == null || off.Locked || off.NotAvailable || !off.CanBeBought || off.CurrentItemCount <= 0) continue;
                            if (_failedOfferIds.Contains(off.Id)) continue;
                            if (off.Item?.StringTemplateId != tplId) continue;
                            if (!MatchesQualityFilters(off.Item)) continue;
                            if (!off.OnlyMoney || off.Requirements == null || off.Requirements.Length == 0) continue;
                            string reqTpl = off.Requirements[0]?.TemplateId ?? "";
                            if (reqTpl != "5449016a4bdc2d6f028b456f" &&
                                reqTpl != "5696686a4bdc2da3298b456a" &&
                                reqTpl != "569668774bdc2da2298b4568") continue;
                            if (off.BuyRestrictionMax > 0 && off.BuyRestrictionCurrent >= off.BuyRestrictionMax) continue;

                            bool isTraderOffer = off.User?.MemberType == EMemberCategory.Trader || off.LoyaltyLevel > 0;
                            if (isTraderOffer)
                            {
                                var tr = traders.FirstOrDefault(t => t.Id == off.User?.Id);
                                if (tr != null && ((tr.Info != null && !tr.Info.Unlocked && !string.Equals(tr.Id, RefTraderId, StringComparison.OrdinalIgnoreCase)) || tr.LoyaltyLevel < off.LoyaltyLevel))
                                    continue;
                                if (tr == null && off.LoyaltyLevel > 1) continue;
                            }

                            long rfRealPrice = reqTpl == "5696686a4bdc2da3298b456a" || reqTpl == "569668774bdc2da2298b4568"
                                ? (long)Math.Ceiling(off.Requirements[0].PreciseCount)
                                : off.RequirementsCost;
                            double rfMult = reqTpl == "5696686a4bdc2da3298b456a" ? 150.0
                                          : reqTpl == "569668774bdc2da2298b4568" ? 165.0 : 1.0;
                            string rfSuffix = reqTpl == "5696686a4bdc2da3298b456a" ? "$"
                                            : reqTpl == "569668774bdc2da2298b4568" ? "€" : "₽";

                            var cand = new OfferVariant
                            {
                                Item = off.Item,
                                IsStash = false,
                                Price = rfRealPrice,
                                SortRubPrice = (long)Math.Ceiling(rfRealPrice * rfMult),
                                PriceSuffix = rfSuffix,
                                RagfairOffer = off,
                                SellerLabel = off.User?.Nickname ?? Loc.Eft("RAG FAIR")
                            };
                            marketOffers.Add(cand);
                            if (IsBetterMarketOffer(cand, cheapestMarket))
                                cheapestMarket = cand;
                        }
                    }
                    catch { }
                }
                else if (playerLv < minLv)
                {
                    blockedReasons.Add(Loc.T($"Барахолка с {minLv} ур.", $"Flea Market at lv {minLv}"));
                }

                foreach (var mo in marketOffers
                    .OrderBy(GetMarketTier)
                    .ThenBy(v => v.SortRubPrice > 0 ? v.SortRubPrice : v.Price)
                    .Take(16))
                {
                    variants.Add(mo);
                }

                Item? dummy = inStash.FirstOrDefault() ?? cheapestMarket?.Item;
                if (dummy == null && factory != null)
                    dummy = factory.GetPresetItem(tplId) ?? factory.CreateItem(MongoID.Generate(), tplId, null);
                if (dummy != null)
                    _dummyItemsByTpl[tplId] = dummy;

                if (variants.Count == 0 && dummy != null)
                {
                    string reason = blockedReasons.FirstOrDefault() ?? Loc.T("Такого предмета нигде нет", "Item not available anywhere");
                    variants.Add(new OfferVariant
                    {
                        Item = dummy,
                        IsStash = false,
                        Price = 0,
                        SellerLabel = reason,
                        BlockReason = reason
                    });
                }

                _variantsByTpl[tplId] = variants;
            }

            foreach (var entry in _entries)
            {
                if (!_variantsByTpl.TryGetValue(entry.TemplateId, out var variants))
                {
                    _selectedBySlot[entry.SlotIndex] = null;
                    continue;
                }
                if (_selectedBySlot.TryGetValue(entry.SlotIndex, out var prevSel) && prevSel != null)
                {
                    bool stillExists = variants.Any(x => !x.IsDisabled &&
                        ((x.IsStash && prevSel.IsStash && x.Item.Id == prevSel.Item.Id) ||
                         (!x.IsStash && !prevSel.IsStash && x.Trader == prevSel.Trader && x.RagfairOffer?.Id == prevSel.RagfairOffer?.Id)));
                    if (!stillExists) _selectedBySlot[entry.SlotIndex] = null;
                }
                else
                {
                    _selectedBySlot[entry.SlotIndex] = null;
                }
            }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[MissingBuy] RefreshAllOffersAsync error: {ex.Message}");
            }
            finally
            {
                if (this != null && gameObject != null)
                {
                    _isBusy = false;
                    UpdateFilterBtnsVisual();
                    if (!_pickOneMode)
                        AutoSelectAllBest();
                    else
                        Render();
                }
            }
        }

        private static string FormatConditionText(Item it)
        {
            var rep = it.GetItemComponent<RepairableComponent>();
            if (rep != null) return $"{rep.Durability:0}/{rep.MaxDurability:0}";
            var mk = it.GetItemComponent<MedKitComponent>();
            if (mk != null) return $"{mk.HpResource:0}/{mk.MaxHpResource:0}";
            var key = it.GetItemComponent<KeyComponent>();
            if (key?.Template != null && key.Template.MaximumNumberOfUsage > 0)
                return $"{Math.Max(0, key.Template.MaximumNumberOfUsage - key.NumberOfUsages)}/{key.Template.MaximumNumberOfUsage}";
            var res = it.GetItemComponent<ResourceComponent>();
            if (res != null && res.MaxResource > 1f) return $"{res.Value:0}/{res.MaxResource:0}";
            return "";
        }

        private void Render()
        {
            if (_gridHost == null) return;
            for (int i = _gridHost.childCount - 1; i >= 0; i--)
                Destroy(_gridHost.GetChild(i).gameObject);

            const int cols = 7;
            const float cell = 64f;
            const float gap = 4f;

            var packed = FastMenuWidgets.PackItemsTight(_entries,
                e => _dummyItemsByTpl.TryGetValue(e.TemplateId, out var d) ? d : null!,
                cols, out int totalRows);

            long totalRub = 0;
            long totalUsd = 0;
            long totalEur = 0;
            long totalGp = 0;
            int selectedCount = 0;
            int unavailableCount = 0;

            var usedStashCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in _entries)
            {
                if (_selectedBySlot.TryGetValue(e.SlotIndex, out var s) && s != null && !s.IsDisabled && s.IsStash && s.Item != null)
                {
                    usedStashCounts[s.Item.Id] = (usedStashCounts.TryGetValue(s.Item.Id, out int u) ? u : 0) + Math.Max(1, e.NeedCount);
                }
            }

            foreach (var (entry, gx, gy, gw, gh) in packed)
            {
                string tplId = entry.TemplateId;
                _variantsByTpl.TryGetValue(tplId, out var variants);
                variants ??= new List<OfferVariant>();
                _selectedBySlot.TryGetValue(entry.SlotIndex, out var sel);
                _dummyItemsByTpl.TryGetValue(tplId, out var dummyItem);

                bool hasUsable = (sel != null && !sel.IsDisabled) || variants.Any(v =>
                {
                    if (v.IsDisabled) return false;
                    if (!v.IsStash) return true;
                    if (v.Item == null) return false;
                    int maxCap = Math.Max(v.StashCount, Math.Max(1, v.Item.StackObjectsCount));
                    int used = usedStashCounts.TryGetValue(v.Item.Id, out int u) ? u : 0;
                    return used + Math.Max(1, entry.NeedCount) <= maxCap;
                });
                if (!hasUsable) unavailableCount++;
                if (sel != null && !sel.IsDisabled)
                {
                    selectedCount++;
                    if (!sel.IsStash)
                    {
                        long addVal = sel.Price * entry.NeedCount;
                        if (sel.PriceSuffix == "$") totalUsd += addVal;
                        else if (sel.PriceSuffix == "€") totalEur += addVal;
                        else if (sel.PriceSuffix == "GP") totalGp += addVal;
                        else totalRub += addVal;
                    }
                }

                Item? displayItem = sel?.Item ?? dummyItem ?? variants.FirstOrDefault()?.Item;

                Color borderColor = !hasUsable
                    ? new Color(0.75f, 0.25f, 0.25f, 0.9f)
                    : (sel != null
                        ? (sel.IsStash ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold)
                        : new Color(0.35f, 0.36f, 0.38f, 0.9f));

                Color bgColor = sel != null
                    ? FastMenuWidgets.SlotBg
                    : new Color(0.08f, 0.085f, 0.09f, 0.92f);

                float cardW = gw * cell + (gw - 1) * gap;
                float cardH = gh * cell + (gh - 1) * gap;
                float px = gx * (cell + gap) + 4f;
                float py = -gy * (cell + gap) - 4f;

                var card = FastMenuWidgets.CreatePanel($"Card_{entry.SlotIndex}_{tplId}", _gridHost,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), bgColor, borderColor);
                var crt = card.GetComponent<RectTransform>();
                crt.pivot = new Vector2(0f, 1f);
                crt.anchoredPosition = new Vector2(px, py);
                crt.sizeDelta = new Vector2(cardW, cardH);

                if (displayItem != null)
                {
                    string itemTitle = Loc.ItemShortName(displayItem);
                    if (entry.NeedCount > 1) itemTitle += $" x{entry.NeedCount}";
                    var nameLbl = FastMenuWidgets.CreateText(card.transform, _font, itemTitle, 12f,
                        new Vector2(0f, 0.76f), new Vector2(1f, 0.98f),
                        TextAlignmentOptions.TopLeft, sel != null ? FastMenuWidgets.TextBeige : FastMenuWidgets.TextDim);
                    nameLbl.rectTransform.offsetMin = new Vector2(3f, 0f);
                    nameLbl.rectTransform.offsetMax = new Vector2(-19f, -1f);
                    nameLbl.enableWordWrapping = false;
                    nameLbl.overflowMode = TextOverflowModes.Ellipsis;

                    var iconGo = FastMenuWidgets.CreateRect("Icon", card.transform,
                        new Vector2(0.06f, 0.22f), new Vector2(0.94f, 0.78f),
                        sel != null ? Color.white : new Color(0.42f, 0.42f, 0.45f, 0.65f));
                    var img = iconGo.GetComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    CustomDragState.BindItemIcon(img, displayItem);

                    var hover = card.AddComponent<RagfairOfferHover>();
                    hover.Item = displayItem;
                    hover.CanvasRoot = transform.root;
                    hover.Font = _font;
                }

                string subTxt;
                Color subCol;
                if (!hasUsable)
                {
                    subTxt = variants.FirstOrDefault(v => !string.IsNullOrEmpty(v.BlockReason))?.BlockReason ?? Loc.T("Нет в продаже", "Not for sale");
                    subCol = new Color(0.92f, 0.36f, 0.34f, 1f);
                }
                else if (sel == null)
                {
                    subTxt = Loc.Eft("SelectPresetButton/SelectPreset");
                    subCol = new Color(0.68f, 0.68f, 0.70f, 1f);
                }
                else if (sel.IsStash)
                {
                    subTxt = sel.SellerLabel;
                    subCol = FastMenuWidgets.TextGreen;
                }
                else
                {
                    subTxt = $"{sel.Price * entry.NeedCount:N0} {sel.PriceSuffix}";
                    subCol = FastMenuWidgets.TextGold;
                }

                var subLbl = FastMenuWidgets.CreateText(card.transform, _font, subTxt, 12f,
                    new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.22f),
                    TextAlignmentOptions.BottomRight, subCol);
                subLbl.enableWordWrapping = false;
                subLbl.overflowMode = TextOverflowModes.Ellipsis;

                var cardBtn = card.AddComponent<Button>();
                cardBtn.transition = Selectable.Transition.None;
                var capturedEntry = entry;
                cardBtn.onClick.AddListener(() =>
                {
                    if (_isBusy) return;
                    OpenPickerForEntry(capturedEntry, crt);
                });

                var removeBtn = FastMenuWidgets.CreateButton(card.transform, _font, "✕", 12f,
                    new Color(0.38f, 0.12f, 0.12f, 0.92f), FastMenuWidgets.TextBeige, () =>
                    {
                        if (_isBusy) return;
                        ClosePicker();
                        _entries.Remove(capturedEntry);
                        _selectedBySlot.Remove(capturedEntry.SlotIndex);
                        Render();
                    });
                var rbrt = removeBtn.GetComponent<RectTransform>();
                rbrt.anchorMin = new Vector2(1f, 1f);
                rbrt.anchorMax = new Vector2(1f, 1f);
                rbrt.pivot = new Vector2(1f, 1f);
                rbrt.anchoredPosition = new Vector2(-2f, -2f);
                rbrt.sizeDelta = new Vector2(16f, 16f);
            }

            float contentW = cols * (cell + gap) + 8f;
            float contentH = Math.Max(1, totalRows) * (cell + gap) + 8f;
            _gridHost.sizeDelta = new Vector2(contentW, Math.Max(140f, contentH));

            var winRt = GetComponent<RectTransform>();
            if (winRt != null)
            {
                Vector2 cs = FastMenuWidgets.GetCanvasScreenSize(winRt);
                float winW = Mathf.Clamp(contentW + 36f, 380f, cs.x * 0.88f);
                float winH = Mathf.Clamp(contentH + 122f, 280f, cs.y * 0.86f);
                winRt.sizeDelta = new Vector2(winW, winH);
            }

            bool allSelected = _pickOneMode
                ? selectedCount > 0
                : (_entries.Count == 0 || (selectedCount == _entries.Count && unavailableCount == 0));
            _actionBtn.interactable = !_isBusy && allSelected;
            if (_skipBtn != null) _skipBtn.interactable = !_isBusy && _entries.Count > 0;
            if (_actionBtnTxt != null)
            {
                var parts = new List<string>();
                if (totalRub > 0) parts.Add($"{totalRub:N0} ₽");
                if (totalUsd > 0) parts.Add($"{totalUsd:N0} $");
                if (totalEur > 0) parts.Add($"{totalEur:N0} €");
                if (totalGp > 0) parts.Add($"{totalGp:N0} GP");
                _actionBtnTxt.text = parts.Count > 0 ? $"{_actionLabel} ({string.Join(" + ", parts)})" : _actionLabel;
            }

            if (_statusText != null)
            {
                if (_pickOneMode)
                {
                    _statusText.text = selectedCount > 0
                        ? Loc.T($"Выбрано: {selectedCount} — нажмите {_actionLabel}", $"Selected: {selectedCount} — click {_actionLabel}")
                        : Loc.T("Нажмите на нужную деталь, чтобы выбрать из схрона или купить", "Click a compatible part to pick from stash or buy");
                }
                else if (_entries.Count == 0)
                    _statusText.text = Loc.T($"Все предметы исключены — нажмите {_actionLabel}", $"All items excluded — click {_actionLabel}");
                else if (unavailableCount > 0)
                    _statusText.text = Loc.T($"<color=#E86050>Предмет(ов) нет ни в схроне, ни в продаже: {unavailableCount}</color> (можно убрать через ✕)", $"<color=#E86050>Item(s) not in stash or market: {unavailableCount}</color> (remove via ✕)");
                else if (!allSelected)
                    _statusText.text = Loc.T($"Выбрано: {selectedCount}/{_entries.Count} — нажмите на серые иконки для выбора", $"Selected: {selectedCount}/{_entries.Count} — click gray icons to choose");
                else
                    _statusText.text = Loc.T($"Всё выбрано ({selectedCount}/{_entries.Count}) — нажмите {_actionLabel}", $"All selected ({selectedCount}/{_entries.Count}) — click {_actionLabel}");
            }
        }

        private void OpenPickerForEntry(NeededEntry entry, RectTransform anchorCard, int page = 0)
        {
            ClosePicker();
            if (!_variantsByTpl.TryGetValue(entry.TemplateId, out var rawVariants)) return;

            var usedStashCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _selectedBySlot)
            {
                if (kv.Key != entry.SlotIndex && kv.Value != null && kv.Value.IsStash && kv.Value.Item != null)
                {
                    int slotNeed = _entries.FirstOrDefault(x => x.SlotIndex == kv.Key)?.NeedCount ?? 1;
                    usedStashCounts[kv.Value.Item.Id] = (usedStashCounts.TryGetValue(kv.Value.Item.Id, out int u) ? u : 0) + Math.Max(1, slotNeed);
                }
            }

            var variants = rawVariants.Where(v =>
            {
                if (!v.IsStash || v.Item == null) return true;
                int maxCap = Math.Max(v.StashCount, Math.Max(1, v.Item.StackObjectsCount));
                int used = usedStashCounts.TryGetValue(v.Item.Id, out int u) ? u : 0;
                return used + Math.Max(1, entry.NeedCount) <= maxCap;
            }).ToList();
            if (variants.Count == 0)
            {
                var market = rawVariants.FirstOrDefault(v => !v.IsStash);
                if (market != null) variants.Add(market);
                else if (_dummyItemsByTpl.TryGetValue(entry.TemplateId, out var dummy))
                {
                    variants.Add(new OfferVariant
                    {
                        Item = dummy,
                        IsStash = false,
                        Price = 0,
                        SellerLabel = Loc.T("Нет свободных", "None available"),
                        BlockReason = Loc.T("Все экземпляры уже выбраны", "All instances already selected")
                    });
                }
            }

            const int pageSize = 8;
            int totalPages = Math.Max(1, (variants.Count + pageSize - 1) / pageSize);
            page = ((page % totalPages) + totalPages) % totalPages;
            var pageVariants = variants.Skip(page * pageSize).Take(pageSize).ToList();

            var picker = new GameObject("ItemPickerPopup", typeof(RectTransform));
            picker.transform.SetParent(transform.root, false);
            _pickerPopup = picker;
            _pickerOpenedFrame = Time.frameCount;
            _pickerTiles.Clear();

            const int pCols = 4;
            const float pCell = 78f; // +50% larger than 52f
            const float pGap = 6f;
            const float navH = 30f;
            var packed = FastMenuWidgets.PackItemsTight(pageVariants, v => v.Item, pCols, out int pRows);

            float totalW = Math.Max(220f, pCols * (pCell + pGap));
            float gridH = Math.Max(1, pRows) * (pCell + pGap);
            float totalH = gridH + navH + 4f;
            var prt = picker.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0f, 1f);
            prt.sizeDelta = new Vector2(totalW, totalH);
            Vector2 psc = FastMenuWidgets.GetCanvasScale(prt);
            prt.position = anchorCard.position + new Vector3((anchorCard.rect.width * 0.5f + 8f) * psc.x, anchorCard.rect.height * 0.5f * psc.y, 0f);
            Vector3 pPos = prt.position;
            pPos.x = Mathf.Clamp(pPos.x, 12f, Math.Max(12f, Screen.width - totalW * psc.x - 12f));
            pPos.y = Mathf.Clamp(pPos.y, totalH * psc.y + 12f, Math.Max(totalH * psc.y + 12f, Screen.height - 12f));
            prt.position = pPos;
            picker.transform.SetAsLastSibling();

            _selectedBySlot.TryGetValue(entry.SlotIndex, out var curSelected);

            foreach (var (v, gx, gy, gw, gh) in packed)
            {
                var capturedVar = v;
                float tw = gw * pCell + (gw - 1) * pGap;
                float th = gh * pCell + (gh - 1) * pGap;
                float tx = gx * (pCell + pGap);
                float ty = -gy * (pCell + pGap);

                bool isCur = ReferenceEquals(v, curSelected) ||
                    (curSelected != null && v.IsStash == curSelected.IsStash &&
                     ((v.IsStash && v.Item?.Id == curSelected.Item?.Id) ||
                      (!v.IsStash && v.Trader == curSelected.Trader && v.RagfairOffer?.Id == curSelected.RagfairOffer?.Id)));

                Color tileBg = v.IsDisabled
                    ? new Color(0.14f, 0.06f, 0.06f, 0.94f)
                    : (v.IsStash ? new Color(0.08f, 0.14f, 0.09f, 0.95f) : new Color(0.15f, 0.12f, 0.06f, 0.95f));
                Color tileBorder = isCur
                    ? Color.white
                    : (v.IsDisabled ? new Color(0.75f, 0.25f, 0.25f, 0.9f) : (v.IsStash ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold));

                var tile = FastMenuWidgets.CreatePanel("PickTile", picker.transform,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), tileBg, tileBorder);
                var trt = tile.GetComponent<RectTransform>();
                trt.pivot = new Vector2(0f, 1f);
                trt.anchoredPosition = new Vector2(tx, ty);
                trt.sizeDelta = new Vector2(tw, th);
                _pickerTiles.Add(trt);

                var iconGo = FastMenuWidgets.CreateRect("Icon", tile.transform,
                    new Vector2(0.06f, 0.22f), new Vector2(0.94f, 0.94f), Color.white);
                var img = iconGo.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                if (v.Item != null) CustomDragState.BindItemIcon(img, v.Item);

                string badge = v.IsDisabled
                    ? Loc.Eft("None", "Нет", "None")
                    : (v.IsStash ? v.SellerLabel : $"{v.Price * entry.NeedCount:N0} {v.PriceSuffix}");
                Color badgeCol = v.IsDisabled
                    ? new Color(0.92f, 0.36f, 0.34f, 1f)
                    : (v.IsStash ? FastMenuWidgets.TextGreen : FastMenuWidgets.TextGold);

                var lbl = FastMenuWidgets.CreateText(tile.transform, _font, badge, 12f,
                    new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.24f),
                    TextAlignmentOptions.BottomRight, badgeCol);
                lbl.enableWordWrapping = false;
                lbl.overflowMode = TextOverflowModes.Ellipsis;

                var hover = tile.AddComponent<RagfairOfferHover>();
                hover.Item = v.Item;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;

                if (!v.IsDisabled)
                {
                    var btn = tile.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    btn.onClick.AddListener(() =>
                    {
                        _selectedBySlot[entry.SlotIndex] = capturedVar;
                        ClosePicker();
                        Render();
                    });
                }
            }

            // Bottom bar with < and > arrows to cycle/page through all offers
            var navPanel = FastMenuWidgets.CreatePanel("PickerNav", picker.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Color(0.06f, 0.065f, 0.075f, 0.96f), FastMenuWidgets.BorderOlive);
            var nrt = navPanel.GetComponent<RectTransform>();
            nrt.pivot = new Vector2(0f, 1f);
            nrt.anchoredPosition = new Vector2(0f, -gridH - 2f);
            nrt.sizeDelta = new Vector2(totalW, navH);
            _pickerTiles.Add(nrt);

            void CycleVariant(int delta)
            {
                if (totalPages > 1)
                {
                    OpenPickerForEntry(entry, anchorCard, page + delta);
                    return;
                }
                var enabled = variants.Where(x => !x.IsDisabled).ToList();
                if (enabled.Count == 0) return;
                int idx = curSelected != null ? enabled.FindIndex(x => ReferenceEquals(x, curSelected)) : -1;
                int nextIdx = ((idx + delta) % enabled.Count + enabled.Count) % enabled.Count;
                _selectedBySlot[entry.SlotIndex] = enabled[nextIdx];
                Render();
                OpenPickerForEntry(entry, anchorCard, page);
            }

            var prevBtn = FastMenuWidgets.CreateButton(navPanel.transform, _font, "◀", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => CycleVariant(-1));
            var pbrt = prevBtn.GetComponent<RectTransform>();
            pbrt.anchorMin = new Vector2(0.02f, 0.1f);
            pbrt.anchorMax = new Vector2(0.28f, 0.9f);
            pbrt.offsetMin = Vector2.zero;
            pbrt.offsetMax = Vector2.zero;
            _pickerTiles.Add(pbrt);

            string navText = totalPages > 1
                ? $"{page + 1} / {totalPages}  ({variants.Count})"
                : Loc.T($"Варианты: {variants.Count}", $"Options: {variants.Count}");
            FastMenuWidgets.CreateText(navPanel.transform, _font, navText, 12f,
                new Vector2(0.30f, 0.05f), new Vector2(0.70f, 0.95f),
                TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var nextBtn = FastMenuWidgets.CreateButton(navPanel.transform, _font, "▶", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => CycleVariant(1));
            var nbrt = nextBtn.GetComponent<RectTransform>();
            nbrt.anchorMin = new Vector2(0.72f, 0.1f);
            nbrt.anchorMax = new Vector2(0.98f, 0.9f);
            nbrt.offsetMin = Vector2.zero;
            nbrt.offsetMax = Vector2.zero;
            _pickerTiles.Add(nbrt);
        }

        private void AutoSelectAllBest()
        {
            if (_isBusy) return;
            ClosePicker();

            var usedStashCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in _entries)
            {
                if (_selectedBySlot.TryGetValue(entry.SlotIndex, out var cur) && cur != null && !cur.IsDisabled && cur.IsStash && cur.Item != null)
                    usedStashCounts[cur.Item.Id] = (usedStashCounts.TryGetValue(cur.Item.Id, out int u) ? u : 0) + Math.Max(1, entry.NeedCount);
            }

            foreach (var entry in _entries)
            {
                if (_selectedBySlot.TryGetValue(entry.SlotIndex, out var cur) && cur != null && !cur.IsDisabled)
                    continue;
                if (!_variantsByTpl.TryGetValue(entry.TemplateId, out var variants) || variants.Count == 0)
                    continue;

                // 1. Сначала ищем свободный предмет в схроне (с учётом размера стака)
                var stashPick = variants.FirstOrDefault(v =>
                {
                    if (!v.IsStash || v.IsDisabled || v.Item == null) return false;
                    int maxCap = Math.Max(v.StashCount, Math.Max(1, v.Item.StackObjectsCount));
                    int used = usedStashCounts.TryGetValue(v.Item.Id, out int u) ? u : 0;
                    return used + Math.Max(1, entry.NeedCount) <= maxCap;
                });
                if (stashPick != null)
                {
                    usedStashCounts[stashPick.Item.Id] = (usedStashCounts.TryGetValue(stashPick.Item.Id, out int u) ? u : 0) + Math.Max(1, entry.NeedCount);
                    _selectedBySlot[entry.SlotIndex] = stashPick;
                    continue;
                }

                // 2. Иначе самый дешёвый вариант у торговцев (или на барахолке)
                var marketPick = variants
                    .Where(v => !v.IsStash && !v.IsDisabled)
                    .OrderBy(v => v.Trader != null ? 0 : 1)
                    .ThenBy(v => v.SortRubPrice > 0 ? v.SortRubPrice : v.Price)
                    .FirstOrDefault();
                if (marketPick != null)
                    _selectedBySlot[entry.SlotIndex] = marketPick;
            }

            Render();
        }

        private async Task<OfferVariant?> FindNextCheapestOfferAsync(string tplId, int needQty)
        {
            var session = CustomDragState.EftSession;
            var traders = GetAllTraders();
            OfferVariant? best = null;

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
                    if (it == null || it.StringTemplateId != tplId || _failedOfferIds.Contains(it.Id)) continue;
                    if (!it.UnlimitedCount && it.StackObjectsCount < needQty) continue;
                    if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent + needQty > it.BuyRestrictionMax) continue;
                    if (!isFence)
                    {
                        int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                        if (reqLl > tr.LoyaltyLevel) continue;
                    }
                    var reqs = assort.GetSchemeForItem(it);
                    if (reqs == null || reqs.Count == 0 || reqs[0].Count != 1) continue;
                    string curTpl = reqs[0][0]._tpl;
                    if (curTpl != "5449016a4bdc2d6f028b456f" && curTpl != "5696686a4bdc2da3298b456a" && curTpl != "569668774bdc2da2298b4568") continue;
                    double mult = curTpl == "5696686a4bdc2da3298b456a" ? 150.0 : curTpl == "569668774bdc2da2298b4568" ? 165.0 : 1.0;
                    long realPrice = (long)Math.Ceiling((double)reqs[0][0].count);
                    long sortRub = (long)Math.Ceiling(reqs[0][0].count * mult);
                    string suffix = curTpl == "5696686a4bdc2da3298b456a" ? "$" : curTpl == "569668774bdc2da2298b4568" ? "€" : "₽";
                    var cand = new OfferVariant { Item = it, Price = realPrice, SortRubPrice = sortRub, PriceSuffix = suffix, Trader = tr, SellerLabel = tr.LocalizedName };
                    if (best == null || (cand.SortRubPrice > 0 ? cand.SortRubPrice : cand.Price) < (best.SortRubPrice > 0 ? best.SortRubPrice : best.Price)) best = cand;
                }
            }

            int playerLv = session?.Profile?.Info?.Level ?? 1;
            int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
            if (session?.RagFair != null && playerLv >= minLv)
            {
                try
                {
                    var offers = await QueryLiveRagfairOffersForTemplateAsync(session, tplId, 80);
                    foreach (var off in offers)
                    {
                        if (off == null || off.Locked || off.NotAvailable || !off.CanBeBought || off.CurrentItemCount < needQty) continue;
                        if (_failedOfferIds.Contains(off.Id) || off.Item?.StringTemplateId != tplId || !off.OnlyMoney) continue;
                        string rfTpl = off.Requirements != null && off.Requirements.Length > 0 ? off.Requirements[0].TemplateId : "";
                        if (rfTpl != "5449016a4bdc2d6f028b456f" &&
                            rfTpl != "5696686a4bdc2da3298b456a" &&
                            rfTpl != "569668774bdc2da2298b4568") continue;
                        long rfPrice = (rfTpl == "5696686a4bdc2da3298b456a" || rfTpl == "569668774bdc2da2298b4568") && off.Requirements != null && off.Requirements.Length > 0
                            ? (long)Math.Ceiling(off.Requirements[0].PreciseCount)
                            : off.RequirementsCost;
                        string rfSuffix = rfTpl == "5696686a4bdc2da3298b456a" ? "$"
                                        : rfTpl == "569668774bdc2da2298b4568" ? "€" : "₽";
                        double rfMult = rfTpl == "5696686a4bdc2da3298b456a" ? 150.0
                                      : rfTpl == "569668774bdc2da2298b4568" ? 165.0 : 1.0;
                        var cand = new OfferVariant
                        {
                            Item = off.Item,
                            Price = rfPrice,
                            SortRubPrice = (long)Math.Ceiling(rfPrice * rfMult),
                            PriceSuffix = rfSuffix,
                            RagfairOffer = off,
                            SellerLabel = off.User?.Nickname ?? Loc.Eft("RAG FAIR")
                        };
                        if (best == null || (cand.SortRubPrice > 0 ? cand.SortRubPrice : cand.Price) < (best.SortRubPrice > 0 ? best.SortRubPrice : best.Price)) best = cand;
                    }
                }
                catch { }
            }
            return best;
        }

        private void SetBusyProgress(bool busy, float progress01, string message)
        {
            if (this == null || gameObject == null) return;
            if (_closeBtn != null) _closeBtn.interactable = !busy;
            if (!busy)
            {
                if (_busyOverlay != null) _busyOverlay.SetActive(false);
                return;
            }
            if (_busyOverlay == null)
            {
                _busyOverlay = FastMenuWidgets.CreateRect("MissingBuyBusyOverlay", transform,
                    Vector2.zero, Vector2.one, new Color(0.10f, 0.11f, 0.12f, 0.80f));
                _busyOverlay.GetComponent<Image>().raycastTarget = true;

                var box = FastMenuWidgets.CreatePanel("BusyBox", _busyOverlay.transform,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Color(0.06f, 0.065f, 0.075f, 0.98f), FastMenuWidgets.BorderOlive);
                var brt = box.GetComponent<RectTransform>();
                brt.sizeDelta = new Vector2(420f, 76f);
                brt.anchoredPosition = Vector2.zero;

                _busyText = FastMenuWidgets.CreateText(box.transform, _font, message, 12f,
                    new Vector2(0.04f, 0.45f), new Vector2(0.96f, 0.90f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

                var track = FastMenuWidgets.CreateRect("Track", box.transform,
                    new Vector2(0.05f, 0.16f), new Vector2(0.95f, 0.36f),
                    new Color(0.14f, 0.15f, 0.16f, 1f));
                var fill = FastMenuWidgets.CreateRect("Fill", track.transform,
                    new Vector2(0f, 0f), new Vector2(0f, 1f),
                    FastMenuWidgets.TextGold);
                _busyFillRt = fill.GetComponent<RectTransform>();
            }
            _busyOverlay.SetActive(true);
            _busyOverlay.transform.SetAsLastSibling();
            if (_busyText != null) _busyText.text = message;
            if (_busyFillRt != null)
                _busyFillRt.anchorMax = new Vector2(Mathf.Clamp01(progress01), 1f);
        }

        private static async Task<bool> WithTimeoutAsync(Task task, int timeoutMs)
        {
            var delay = Task.Delay(timeoutMs);
            var done = await Task.WhenAny(task, delay);
            return ReferenceEquals(done, task);
        }

        private static async Task<(bool Completed, T? Value)> WithTimeoutAsync<T>(Task<T> task, int timeoutMs)
        {
            var delay = Task.Delay(timeoutMs);
            var done = await Task.WhenAny(task, delay);
            if (!ReferenceEquals(done, task)) return (false, default);
            return (true, await task);
        }

        internal static async Task<bool> DevExecuteActiveAsync()
        {
            for (int i = 0; i < 60 && _active == null; i++)
                await Task.Delay(100);
            var win = _active;
            if (win == null) return false;
            for (int i = 0; i < 120 && win != null && win._isBusy; i++)
                await Task.Delay(100);
            if (win == null) return false;
            await win.ExecuteExchangeAsync(false);
            return true;
        }

        private async Task ExecuteExchangeAsync(bool allowSkipMissing = false)
        {
            if (_isBusy) return;
            var stash = _invController?.Inventory?.Stash;
            var stashGrid = stash?.Grid;
            if (stash == null || stashGrid == null) return;

            if (_entries.Count == 0)
            {
                var emptyResult = new Dictionary<string, List<Item>>();
                var cbEmpty = _onCompleted;
                Destroy(gameObject);
                if (cbEmpty != null) await cbEmpty(emptyResult);
                CustomDragState.OnRefreshRequested?.Invoke();
                return;
            }

            var skipChildQuota = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (!allowSkipMissing && !_pickOneMode)
            {
                foreach (var entry in _entries)
                {
                    if (!_selectedBySlot.TryGetValue(entry.SlotIndex, out var sel) || sel == null || sel.IsDisabled)
                    {
                        if (_statusText != null) _statusText.text = Loc.T("Выберите все необходимые предметы перед обменом", "Select all required items before bartering");
                        return;
                    }
                }
            }
            else if (_childTplsByContainer != null)
            {
                foreach (var entry in _entries)
                {
                    if (!_selectedBySlot.TryGetValue(entry.SlotIndex, out var sel) || sel == null || sel.IsDisabled)
                    {
                        if (_childTplsByContainer.TryGetValue(entry.TemplateId, out var children))
                        {
                            foreach (var ch in children)
                                skipChildQuota[ch] = skipChildQuota.TryGetValue(ch, out int q) ? q + 1 : 1;
                        }
                    }
                }
            }

            _isBusy = true;
            _actionBtn.interactable = false;
            if (_skipBtn != null) _skipBtn.interactable = false;
            if (_statusText != null) _statusText.text = Loc.T("Выполнение обмена...", "Executing barter...");
            ClosePicker();
            SetBusyProgress(true, 0.02f, Loc.T($"Подготовка (0/{_entries.Count})...", $"Preparing (0/{_entries.Count})..."));
            var resultByTpl = new Dictionary<string, List<Item>>();
            var failedItems = new List<(string Name, string Reason)>();

            CustomDragState.SuppressCharRefresh = true;
            CustomMedicineWindow.SuppressOfferErrors = true;
            try
            {
                FastMenuPlugin.Log.LogInfo($"[FastMenu] ExecuteExchangeAsync started: {_entries.Count} slots for '{_title}' (skip={allowSkipMissing})");
                // Batch purchase all selected Ragfair-only entries in one packet (with up to 3 re-search retries)
                var preBoughtBatchCounts = new Dictionary<int, int>();
                if (CustomDragState.EftSession?.RagFair != null)
                {
                    var rfPending = new List<NeededEntry>();
                    foreach (var e in _entries)
                    {
                        if (_selectedBySlot.TryGetValue(e.SlotIndex, out var s) &&
                            s != null && !s.IsDisabled && !s.IsStash && s.Trader == null && s.RagfairOffer != null)
                        {
                            rfPending.Add(e);
                        }
                    }

                    if (rfPending.Count > 0)
                    {
                        var remainingBySlot = new Dictionary<int, int>();
                        var curOffersBySlot = new Dictionary<int, EFT.UI.Ragfair.Offer>();
                        foreach (var e in rfPending)
                        {
                            remainingBySlot[e.SlotIndex] = e.NeedCount;
                            curOffersBySlot[e.SlotIndex] = _selectedBySlot[e.SlotIndex]!.RagfairOffer!;
                        }

                        var rfApi = CustomDragState.EftSession.RagFair;
                        SetBusyProgress(true, 0.20f, Loc.T("Пакетная покупка на барахолке...", "Batch buying on Flea Market..."));
                        var batch = new EFT.CommoditiesToPurchase();
                        var batchSlots = new List<(NeededEntry Entry, EFT.UI.Ragfair.Offer Offer, int Take)>();
                        var reservedMoneyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var e in rfPending)
                        {
                            if (!remainingBySlot.TryGetValue(e.SlotIndex, out int need) || need <= 0) continue;
                            if (!curOffersBySlot.TryGetValue(e.SlotIndex, out var off) || off == null) continue;
                            int take = Math.Min(need, off.CurrentItemCount);
                            if (take <= 0) continue;
                            var refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, off, take);
                            if (refs == null || refs.Count == 0) continue;
                            bool conflictsMoney = false;
                            foreach (var rf in refs)
                            {
                                if (reservedMoneyIds.Contains(rf.Id)) { conflictsMoney = true; break; }
                            }
                            if (conflictsMoney) continue;
                            foreach (var rf in refs)
                                reservedMoneyIds.Add(rf.Id);
                            batch.Add(new EFT.CommodityToPurchase(off, take, refs));
                            batchSlots.Add((e, off, take));
                        }
                        if (batch.Count > 0)
                        {
                            var beforeBatch = new HashSet<string>(stash.GetAllItems().Where(i => i != null).Select(i => i.Id));
                            FastMenuPlugin.Log.LogInfo($"[FastMenu] Batch RagFair.Purchase({batch.Count} offers)...");
                            var rBatch = await rfApi.Purchase(batch);
                            if (this == null || gameObject == null) return;
                            FastMenuPlugin.Log.LogInfo($"[FastMenu] Batch RagFair.Purchase result: succeed={rBatch.Succeed}, err={rBatch.Error}");

                            if (rBatch.Succeed)
                            {
                                var newItems = stash.GetAllItems().Where(i => i != null && !ReferenceEquals(i, stash) && !beforeBatch.Contains(i.Id)).ToList();
                                foreach (var (e, off, take) in batchSlots)
                                {
                                    if (!resultByTpl.TryGetValue(e.TemplateId, out var rl))
                                    {
                                        rl = new List<Item>();
                                        resultByTpl[e.TemplateId] = rl;
                                    }
                                    foreach (var ni in newItems.Where(x => x.StringTemplateId == e.TemplateId))
                                    {
                                        if (!rl.Any(x => x.Id == ni.Id)) rl.Add(ni);
                                    }
                                    int rem = remainingBySlot[e.SlotIndex] - take;
                                    if (rem <= 0)
                                    {
                                        remainingBySlot.Remove(e.SlotIndex);
                                        preBoughtBatchCounts[e.SlotIndex] = e.NeedCount;
                                    }
                                    else
                                    {
                                        remainingBySlot[e.SlotIndex] = rem;
                                    }
                                }
                            }
                            else
                            {
                                CustomDragState.PurgeDeadPaymentStackFromError(rBatch.Error, _invController);
                                foreach (var (_, off, _) in batchSlots)
                                    _failedOfferIds.Add(off.Id);
                            }
                        }
                    }
                }

                int processedSlots = 0;
                int totalSlots = Math.Max(1, _entries.Count);
                foreach (var entry in _entries)
                {
                    processedSlots++;
                    float slotPct = 0.85f * (processedSlots - 1) / totalSlots;
                    SetBusyProgress(true, Math.Max(0.02f, slotPct), Loc.T($"Покупка и подготовка: {processedSlots}/{totalSlots} ({Mathf.RoundToInt(slotPct * 100f)}%)", $"Buying & preparing: {processedSlots}/{totalSlots} ({Mathf.RoundToInt(slotPct * 100f)}%)"));
                    string tplId = entry.TemplateId;
                    if (preBoughtBatchCounts.ContainsKey(entry.SlotIndex))
                        continue;
                    if (!_selectedBySlot.TryGetValue(entry.SlotIndex, out var sel) || sel == null || sel.IsDisabled)
                    {
                        if (allowSkipMissing) continue;
                        continue;
                    }
                    if (allowSkipMissing && skipChildQuota.TryGetValue(tplId, out int sq) && sq > 0)
                    {
                        skipChildQuota[tplId] = sq - 1;
                        continue;
                    }
                    if (!resultByTpl.TryGetValue(tplId, out var resList))
                    {
                        resList = new List<Item>();
                        resultByTpl[tplId] = resList;
                    }

                    if (sel.IsStash)
                    {
                        var sortTbl = _invController?.Inventory?.SortingTable;
                        if (_invController != null && sortTbl != null && sel.Item != null &&
                            sortTbl.GetAllItems().Any(x => ReferenceEquals(x, sel.Item)))
                        {
                            var freeLoc = stashGrid.FindFreeSpace(sel.Item);
                            if (freeLoc != null)
                            {
                                var mv = ItemManipulator.Move(sel.Item, stashGrid.CreateItemAddress(freeLoc), _invController, true);
                                if (mv.Succeeded)
                                {
                                    await _invController.TryRunNetworkTransaction(mv, null);
                                    if (CustomDragState.EftSession != null)
                                        await CustomDragState.EftSession.FlushOperationQueue();
                                }
                            }
                        }
                        if (sel.Item != null && !resList.Any(x => x.Id == sel.Item.Id))
                            resList.Add(sel.Item);
                        continue;
                    }

                    int qty = entry.NeedCount;
                    string itemName = sel.Item?.LocalizedShortName() ?? tplId;
                    bool bought = false;
                    string lastReason = Loc.T("Товар недоступен", "Item unavailable");

                    if (sel.Trader != null && sel.Trader.CurrentAssortment != null)
                    {
                        int remaining = qty;
                        int safety = 0;
                        OfferVariant? curVar = sel;
                        while (remaining > 0 && safety++ < 25)
                        {
                            if (curVar == null)
                            {
                                curVar = await FindNextCheapestOfferAsync(tplId, 1);
                                if (curVar == null) break;
                            }

                            if (curVar.Trader != null && curVar.Trader.CurrentAssortment != null)
                            {
                                var assort = curVar.Trader.CurrentAssortment;
                                int maxStock = (curVar.Item == null || curVar.Item.UnlimitedCount) ? remaining : Math.Min(remaining, curVar.Item.StackObjectsCount);
                                if (curVar.Item != null && curVar.Item.BuyRestrictionMax > 0)
                                    maxStock = Math.Min(maxStock, Math.Max(0, curVar.Item.BuyRestrictionMax - curVar.Item.BuyRestrictionCurrent));
                                int take = Math.Max(1, Math.Min(remaining, maxStock));
                                if (maxStock <= 0)
                                {
                                    if (curVar.Item != null) _failedOfferIds.Add(curVar.Item.Id);
                                    curVar = null;
                                    continue;
                                }

                                assort.SelectItem(curVar.Item);
                                assort.CurrentQuantity = take;
                                var stashItems = stash.GetAllItems().Where(i => i != null && !ReferenceEquals(i, stash)).ToList();
                                if (!CustomDragState.PrepareTraderRequisites(assort, stashItems))
                                {
                                    lastReason = Loc.T("Недостаточно средств в схроне", "Not enough money in stash");
                                    break;
                                }
                                var before = new HashSet<string>(stash.GetAllItems().Where(i => i != null).Select(i => i.Id));
                                var res = await assort.Purchase();
                                if (this == null || gameObject == null) return;
                                if (res.Succeed)
                                {
                                    var addedItems = stash.GetAllItems().Where(i => i != null && !ReferenceEquals(i, stash) && !before.Contains(i.Id)).ToList();
                                    if (addedItems.Count == 0 && CustomDragState.EftSession != null)
                                    {
                                        await CustomDragState.EftSession.FlushOperationQueue();
                                        if (this == null || gameObject == null) return;
                                        addedItems = stash.GetAllItems().Where(i => i != null && !ReferenceEquals(i, stash) && !before.Contains(i.Id)).ToList();
                                    }
                                    resList.AddRange(addedItems);
                                    remaining -= take;
                                    if (remaining > 0)
                                    {
                                        if (curVar.Item != null) _failedOfferIds.Add(curVar.Item.Id);
                                        curVar = null;
                                    }
                                }
                                else
                                {
                                    if (curVar.Item != null) _failedOfferIds.Add(curVar.Item.Id);
                                    lastReason = $"{curVar.SellerLabel}: {res.Error ?? Loc.T("товар раскупили", "out of stock")}";
                                    try { await WithTimeoutAsync(curVar.Trader.RefreshAssortment(true, false), 2500); } catch { }
                                    if (this == null || gameObject == null) return;
                                    curVar = null;
                                }
                            }
                            else if (curVar.RagfairOffer != null && CustomDragState.EftSession?.RagFair != null)
                            {
                                int take = Math.Min(remaining, curVar.RagfairOffer.CurrentItemCount);
                                if (take <= 0)
                                {
                                    _failedOfferIds.Add(curVar.RagfairOffer.Id);
                                    curVar = null;
                                    continue;
                                }
                                var refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, curVar.RagfairOffer, take);
                                if (refs == null)
                                {
                                    lastReason = Loc.T("Недостаточно средств (₽/$/€) в схроне", "Not enough funds (₽/$/€) in stash");
                                    break;
                                }
                                var before2 = new HashSet<string>(stashGrid.Items.Select(i => i.Id));
                                if (CustomDragState.EftSession != null)
                                    await WithTimeoutAsync(CustomDragState.EftSession.FlushOperationQueue(), 5000);
                                var rfApi = CustomDragState.EftSession?.RagFair;
                                if (rfApi == null) break;
                                var (r2Ok, r2) = await WithTimeoutAsync(rfApi.Purchase(
                                    new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(curVar.RagfairOffer, take, refs) }), 15000);
                                if (r2Ok && r2.Failed && CustomDragState.PurgeDeadPaymentStackFromError(r2.Error, _invController))
                                {
                                    refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, curVar.RagfairOffer, take);
                                    if (refs != null && CustomDragState.EftSession?.RagFair != null)
                                    {
                                        before2 = new HashSet<string>(stashGrid.Items.Select(i => i.Id));
                                        (r2Ok, r2) = await WithTimeoutAsync(CustomDragState.EftSession.RagFair.Purchase(
                                            new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(curVar.RagfairOffer, take, refs) }), 15000);
                                    }
                                }
                                if (r2Ok && r2.Failed && r2.Error != null &&
                                    (r2.Error.IndexOf("transaction is in progress", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     r2.Error.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0))
                                {
                                    await System.Threading.Tasks.Task.Delay(300);
                                    if (CustomDragState.EftSession != null)
                                        await WithTimeoutAsync(CustomDragState.EftSession.FlushOperationQueue(), 5000);
                                    (r2Ok, r2) = await WithTimeoutAsync(rfApi.Purchase(
                                        new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(curVar.RagfairOffer, take, refs) }), 15000);
                                }
                                if (this == null || gameObject == null) return;
                                if (!r2Ok)
                                {
                                    _failedOfferIds.Add(curVar.RagfairOffer.Id);
                                    lastReason = $"{Loc.Eft("RAG FAIR")}: {Loc.T("Таймаут ответа сервера", "Server response timeout")}";
                                    curVar = null;
                                    continue;
                                }
                                if (!r2.Failed)
                                {
                                    if (CustomDragState.EftSession != null)
                                        await WithTimeoutAsync(CustomDragState.EftSession.FlushOperationQueue(), 5000);
                                    resList.AddRange(stashGrid.Items.Where(i => i != null && !before2.Contains(i.Id)));
                                    remaining -= take;
                                    if (remaining > 0)
                                    {
                                        _failedOfferIds.Add(curVar.RagfairOffer.Id);
                                        curVar = null;
                                    }
                                }
                                else
                                {
                                    _failedOfferIds.Add(curVar.RagfairOffer.Id);
                                    lastReason = $"{Loc.Eft("RAG FAIR")}: {r2.Error ?? Loc.T("лот уже куплен", "offer already sold")}";
                                    curVar = null;
                                }
                            }
                        }
                        bought = remaining <= 0;
                    }
                    else if (sel.RagfairOffer != null && CustomDragState.EftSession?.RagFair != null)
                    {
                        var liveOffers = await QueryLiveRagfairOffersForTemplateAsync(CustomDragState.EftSession, tplId, 100);
                        if (this == null || gameObject == null) return;

                        var allLive = liveOffers
                            .Where(o => o != null && !o.Locked && !o.NotAvailable && o.CanBeBought && o.CurrentItemCount > 0 && o.OnlyMoney && !_failedOfferIds.Contains(o.Id))
                            .ToList();

                        var candidates = new List<EFT.UI.Ragfair.Offer>();
                        var exact = allLive.FirstOrDefault(o => o.Id == sel.RagfairOffer.Id);
                        if (exact != null) candidates.Add(exact);
                        foreach (var extra in allLive.Where(o => o.Id != sel.RagfairOffer.Id).OrderBy(o => o.RequirementsCost).Take(20))
                            candidates.Add(extra);

                        var before = new HashSet<string>(stash.GetAllItems().Where(i => i != null).Select(i => i.Id));
                        int remaining = qty;
                        foreach (var cand in candidates)
                        {
                            if (remaining <= 0) break;
                            int take = Math.Min(remaining, cand.CurrentItemCount);
                            if (take <= 0) continue;
                            var refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, cand, take);
                            if (refs == null)
                            {
                                lastReason = Loc.T("Недостаточно средств (₽/$/€) в схроне", "Not enough funds (₽/$/€) in stash");
                                break;
                            }
                            var rfApi = CustomDragState.EftSession?.RagFair;
                            if (rfApi == null) break;
                            var (rOk, r) = await WithTimeoutAsync(rfApi.Purchase(
                                new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(cand, take, refs) }), 15000);
                            if (rOk && r.Failed && CustomDragState.PurgeDeadPaymentStackFromError(r.Error, _invController))
                            {
                                refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, cand, take);
                                if (refs != null && CustomDragState.EftSession?.RagFair != null)
                                {
                                    (rOk, r) = await WithTimeoutAsync(CustomDragState.EftSession.RagFair.Purchase(
                                        new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(cand, take, refs) }), 15000);
                                }
                            }
                            if (rOk && r.Failed && r.Error != null &&
                                (r.Error.IndexOf("transaction is in progress", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 r.Error.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                await System.Threading.Tasks.Task.Delay(350);
                                refs = await CustomDragState.BuildExactRagfairRefsAsync(_invController, cand, take);
                                if (refs != null && CustomDragState.EftSession?.RagFair != null)
                                {
                                    (rOk, r) = await WithTimeoutAsync(CustomDragState.EftSession.RagFair.Purchase(
                                        new EFT.CommoditiesToPurchase { new EFT.CommodityToPurchase(cand, take, refs) }), 15000);
                                }
                            }
                            if (this == null || gameObject == null) return;
                            if (!rOk)
                            {
                                _failedOfferIds.Add(cand.Id);
                                lastReason = $"{Loc.Eft("RAG FAIR")}: {Loc.T("Таймаут ответа сервера", "Server response timeout")}";
                                continue;
                            }
                            if (r.Failed)
                            {
                                _failedOfferIds.Add(cand.Id);
                                lastReason = $"{Loc.Eft("RAG FAIR")}: {r.Error ?? Loc.T("лот уже куплен", "offer already sold")}";
                                continue;
                            }
                            if (CustomDragState.EftSession != null)
                                await WithTimeoutAsync(CustomDragState.EftSession.FlushOperationQueue(), 5000);
                            remaining -= take;
                        }

                        if (remaining == 0)
                        {
                            if (CustomDragState.EftSession != null)
                                await WithTimeoutAsync(CustomDragState.EftSession.FlushOperationQueue(), 5000);
                            resList.AddRange(stash.GetAllItems().Where(i => i != null && !ReferenceEquals(i, stash) && !before.Contains(i.Id)));
                            bought = true;
                        }
                    }

                    if (!bought)
                        failedItems.Add((itemName, lastReason));
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] ExecuteExchangeAsync exception: {ex}");
                failedItems.Add((Loc.T("Обмен", "Barter"), ex.Message));
            }
            finally
            {
                CustomMedicineWindow.SuppressOfferErrors = false;
                CustomDragState.SuppressCharRefresh = false;
                _isBusy = false;
                if (this != null && _actionBtn != null) _actionBtn.interactable = true;
            }

            if (this == null || gameObject == null) return;
            if (failedItems.Count > 0)
            {
                string summary = string.Join("; ", failedItems.Select(f => $"{f.Name}: {f.Reason}"));
                FastMenuPlugin.Log.LogWarning($"[FastMenu] ExecuteExchangeAsync failed ({failedItems.Count}): {summary}");
                SetBusyProgress(false, 0f, "");
                await RefreshAllOffersAsync();
                if (_statusText != null)
                {
                    string uiSummary = string.Join("; ", failedItems.Take(2).Select(f => $"{f.Name}: {f.Reason}"));
                    _statusText.text = $"<color=#E86050>{Loc.T("Ошибка покупки", "Purchase error")}:</color> {uiSummary}";
                }
                CustomDragState.OnRefreshRequested?.Invoke();
                return;
            }

            SetBusyProgress(true, 0.90f, Loc.T($"Выполнение: {_actionLabel}...", $"Executing: {_actionLabel}..."));
            var cb = _onCompleted;
            if (cb != null) await cb(resultByTpl);
            foreach (var list in resultByTpl.Values)
                foreach (var it in list)
                    if (it is Weapon) CustomDragState.InvalidateItemIcon(it);
            if (this != null && gameObject != null)
            {
                SetBusyProgress(true, 1f, Loc.T("Готово! (100%)", "Done! (100%)"));
                await System.Threading.Tasks.Task.Delay(180);
                if (this != null && gameObject != null)
                    Destroy(gameObject);
            }
            CustomDragState.OnRefreshRequested?.Invoke();
        }
    }
}
