using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.Trading;

namespace FastMenu
{
    internal static class DevMenuAutotest
    {
        private static bool _isRunning;
        private static readonly System.Random Rng = new System.Random();
        private static readonly string AutotestLogPath = Path.Combine(@"D:\SPT\FastMenuMod", "autotest_log.txt");
        public static bool CaptureLiveLogs { get; private set; }

        private static void OnUnityLog(string condition, string stackTrace, UnityEngine.LogType type)
        {
            if (!CaptureLiveLogs) return;
            if (type == UnityEngine.LogType.Error || type == UnityEngine.LogType.Exception ||
                type == UnityEngine.LogType.Assert || type == UnityEngine.LogType.Warning ||
                (condition != null && condition.Contains("[FastMenu]", StringComparison.OrdinalIgnoreCase)))
            {
                string extra = (type == UnityEngine.LogType.Exception && !string.IsNullOrEmpty(stackTrace))
                    ? $" | {stackTrace.Split('\n')[0].Trim()}"
                    : "";
                WriteAutotestLog($"[LIVE:{type}] {condition}{extra}");
            }
        }

        public static void LogLiveEvent(string msg)
        {
            if (!CaptureLiveLogs) return;
            WriteAutotestLog($"[LIVE:EVENT] {msg}");
        }

        public static void LogFreezeTrace(string msg)
        {
            if (!FastMenuPlugin.EnableDevTools) return;
            WriteAutotestLog($"[TRACE] {msg}");
        }

        private static void StartLiveCapture()
        {
            CaptureLiveLogs = true;
            UnityEngine.Application.logMessageReceived -= OnUnityLog;
            UnityEngine.Application.logMessageReceived += OnUnityLog;
            WriteAutotestLog("=== НАЧАТ СБОР ЖИВЫХ ОШИБОК ПОСЛЕ ТЕСТА (ДО ВЫХОДА ИЗ ИГРЫ) ===");
        }

        private static void WriteAutotestLog(string line, bool overwrite = false)
        {
            try
            {
                string entry = $"[{DateTime.Now:HH:mm:ss.fff}] {line}{Environment.NewLine}";
                if (overwrite)
                    File.WriteAllText(AutotestLogPath, entry, System.Text.Encoding.UTF8);
                else
                    File.AppendAllText(AutotestLogPath, entry, System.Text.Encoding.UTF8);
            }
            catch { }
        }

        public static async Task RunFullMenuAutotestAsync(Action<string> setStatus)
        {
            if (_isRunning)
            {
                setStatus("Автотест уже выполняется!");
                return;
            }
            var invCtrl = CustomDragState.InvController;
            var sess = CustomDragState.EftSession;
            var stash = invCtrl?.Inventory?.Stash;
            var stashGrid = stash?.Grids?.FirstOrDefault();
            var equip = invCtrl?.Inventory?.Equipment;
            if (invCtrl == null || sess == null || stash == null || stashGrid == null || equip == null)
            {
                setStatus("Автотест: сначала откройте главное меню с загруженным профилем.");
                return;
            }

            _isRunning = true;
            CaptureLiveLogs = false;
            UnityEngine.Application.logMessageReceived -= OnUnityLog;
            WriteAutotestLog("=== НАЧАЛО АВТОТЕСТА МЕНЮ (ДО РЕЙДА) ===", overwrite: true);
            void Step(string msg)
            {
                FastMenuPlugin.Log.LogInfo($"[MenuAutotest] {msg}");
                WriteAutotestLog(msg);
                setStatus($"Автотест: {msg}");
            }

            try
            {
                FastMenuUI.DevSwitchWorkspaceSection("ПЕРСОНАЖ");
                await Task.Delay(200);

                var charView = CustomCharacterView.ActiveInstance;
                if (charView != null)
                {
                    Step("1/10 Сброс разгрузки, карманов и рюкзака в схрон...");
                    await charView.DevDumpContainersToStashAsync();
                    await Task.Delay(150);

                    Step("2/10 Нажатие «Быстрый сбор»...");
                    await charView.DevQuickEquipAsync();
                    await Task.Delay(200);
                }

                Step("3/10 Покупка очков и балаклавы/маски...");
                await TryBuyAndEquipSlotAsync(invCtrl, stashGrid, EquipmentSlot.Eyewear, Step);
                await Task.Delay(250);
                await TryBuyAndEquipSlotAsync(invCtrl, stashGrid, EquipmentSlot.FaceCover, Step);
                await Task.Delay(300);

                Step("3б/10 Перенос случайной суммы (5 000–250 000 ₽) в подсумок...");
                await PutRandomRoublesInSecuredAsync(invCtrl, stashGrid, equip, Step);

                Step("4/10 Тест переноса в рюкзак (аптечка, еда, вода, 3 рандомных, 3 способа + группа)...");
                await TestBackpackTransfersAsync(invCtrl, stash, stashGrid, equip, Step);

                Step("5/10 Оружие в схрон -> Сборка (доступный прицел + детали) -> обратно в руки...");
                await TestWeaponBuildFlowAsync(invCtrl, stash, stashGrid, equip, Step);

                Step("6/10 Сообщения: прочитать все и забрать предметы...");
                FastMenuUI.DevSwitchWorkspaceSection("СООБЩЕНИЯ");
                await Task.Delay(250);
                if (CustomMessagesView.ActiveInstance != null)
                {
                    await CustomMessagesView.ActiveInstance.DevUpdateAndSelectAllTradersAsync();
                    CustomMessagesView.ActiveInstance.DevMarkAllRead();
                    await Task.Delay(200);
                    await CustomMessagesView.ActiveInstance.DevClaimAllAttachmentsAsync();
                    await Task.Delay(150);
                }

                Step("7/10 Торговцы: покупка <=30к (клик, Ctrl, перетаскивание) + 10 патронов...");
                FastMenuUI.DevSwitchWorkspaceSection("ТОРГОВЦЫ");
                await Task.Delay(300);
                await TestTraderBuyAndSellAsync(invCtrl, stashGrid, Step);

                Step("8/10 Квесты: взятие всех доступных квестов...");
                FastMenuUI.DevSwitchWorkspaceSection("КВЕСТЫ");
                await Task.Delay(250);
                if (CustomQuestsView.ActiveInstance != null)
                {
                    int accQ = await CustomQuestsView.ActiveInstance.DevAcceptAllAvailableQuestsAsync();
                    Step($"Взято квестов: {accQ}");
                    await Task.Delay(250);
                }

                Step("9/10 Выбор карты Эпицентр и запуск игры...");
                FastMenuUI.DevSwitchWorkspaceSection("ПЕРСОНАЖ");
                await Task.Delay(150);
                bool mapOk = FastMenuUI.TrySelectMapById("sandbox", out string? mapName)
                          || FastMenuUI.TrySelectMapById("Sandbox_high", out mapName);
                Step($"Карта выбрана: {mapName ?? "не найдена"} (ok={mapOk}). Запуск рейда...");
                await Task.Delay(250);
                DevToolsOverlay.HideIfOpen();
                FastMenuUI.DevStartRaid();

                Step("Автотест (до рейда) завершён без исключений.");
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[MenuAutotest] Error: {ex}");
                WriteAutotestLog($"[ERROR] {ex}");
                setStatus($"Ошибка автотеста: {ex.Message}");
            }
            finally
            {
                _isRunning = false;
                CustomDragState.EndDrag();
                CustomDragState.ClearSelection();
                CustomDragState.SuppressCharRefresh = false;
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        public static async Task RunPostRaidAutotestAsync(Action<string> setStatus)
        {
            if (_isRunning)
            {
                setStatus("Автотест уже выполняется!");
                return;
            }
            var invCtrl = CustomDragState.InvController;
            var sess = CustomDragState.EftSession;
            var stash = invCtrl?.Inventory?.Stash;
            var stashGrid = stash?.Grids?.FirstOrDefault();
            var equip = invCtrl?.Inventory?.Equipment;
            if (invCtrl == null || sess == null || stash == null || stashGrid == null || equip == null)
            {
                setStatus("Автотест после рейда: нет загруженного профиля.");
                return;
            }

            _isRunning = true;
            WriteAutotestLog("=== НАЧАЛО АВТОТЕСТА ПОСЛЕ РЕЙДА ===", overwrite: !File.Exists(AutotestLogPath));
            void Step(string msg)
            {
                FastMenuPlugin.Log.LogInfo($"[PostRaidAutotest] {msg}");
                WriteAutotestLog($"[POST-RAID] {msg}");
                setStatus($"После рейда: {msg}");
            }

            try
            {
                // 1. Персонаж: Сброс разгрузки/сумки/карманов -> Быстрый сбор
                FastMenuUI.DevSwitchWorkspaceSection("ПЕРСОНАЖ");
                await Task.Delay(200);
                var charView = CustomCharacterView.ActiveInstance;
                if (charView != null)
                {
                    Step("1/7 Сброс разгрузки, сумки и карманов в схрон...");
                    await charView.DevDumpContainersToStashAsync();
                    await Task.Delay(150);

                    Step("2/7 Нажатие «Быстрый сбор»...");
                    await charView.DevQuickEquipAsync();
                    await Task.Delay(200);
                }

                // 2. Квесты: сдача квестовых предметов из квестового хранилища + сдача квеста и забор наград (ЛКМ, перетаскивание, группа)
                FastMenuUI.DevSwitchWorkspaceSection("КВЕСТЫ");
                await Task.Delay(300);
                var qv = CustomQuestsView.ActiveInstance;
                var qc = qv?.DevGetQuestController();
                if (qv != null && qc?.Quests != null)
                {
                    Step("3/7 Сдача квестового предмета из квестового хранилища...");
                    var questStorageItems = new List<Item>();
                    var profInv = sess.Profile?.Inventory;
                    if (profInv?.QuestRaidItems != null)
                        questStorageItems.AddRange(profInv.QuestRaidItems.GetAllItems().Where(i => i != null && i != profInv.QuestRaidItems));
                    if (profInv?.QuestStashItems != null)
                        questStorageItems.AddRange(profInv.QuestStashItems.GetAllItems().Where(i => i != null && i != profInv.QuestStashItems));

                    var startedQuests = qc.Quests.Where(q => q != null && q.QuestStatus == EQuestStatus.Started).ToList();
                    foreach (var qItem in questStorageItems)
                    {
                        foreach (var sq in startedQuests)
                        {
                            qv.DevSelectQuest(sq);
                            CustomDragState.DraggedItem = qItem;
                            CustomDragState.DraggedGroup.Clear();
                            await qv.DevHandoverDraggedAsync();
                            CustomDragState.EndDrag();
                            await Task.Delay(200);
                            if (sq.QuestStatus == EQuestStatus.AvailableForFinish)
                            {
                                bool fin = await qv.DevFinishQuestAsync(sq);
                                Step($"Квест '{sq.Template?.Name}' сдан: {fin}");
                                await Task.Delay(300);
                                break;
                            }
                        }
                    }

                    // Если есть квест, уже готовый к сдаче (AvailableForFinish) — тоже сдаём и забираем награды 3 способами
                    var readyToFinish = qc.Quests.Where(q => q != null && q.QuestStatus == EQuestStatus.AvailableForFinish).ToList();
                    foreach (var fq in readyToFinish)
                    {
                        bool fin = await qv.DevFinishQuestAsync(fq);
                        Step($"Сдан готовый квест '{fq.Template?.Name}': {fin}");
                        await Task.Delay(250);
                    }
                }

                // Забираем награды за первый квест 3 способами: 1-я ЛКМ, 2-я перетаскиванием, остальные группой
                Step("4/7 Забор наград за квест (ЛКМ, перетаскивание, группа)...");
                await ClaimAttachmentsThreeWaysAsync(stashGrid, Step);

                // 3. Квест с 3 медицинами (сдача: 1 мышкой, 2 группой -> сдать квест -> забрать все предметы)
                if (qv != null && qc?.Quests != null)
                {
                    Step("5/7 Поиск квеста на сдачу 3 медикаментов (FIR)...");
                    var medQuest = qc.Quests.FirstOrDefault(q =>
                        q != null && q.QuestStatus == EQuestStatus.Started &&
                        q.Conditions != null &&
                        q.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var cl) &&
                        cl != null &&
                        cl.OfType<ConditionHandoverItem>().Any(c => !q.IsConditionDone(c)));

                    if (medQuest != null)
                    {
                        qv.DevSelectQuest(medQuest);
                        var firMeds = stashGrid.Items
                            .Where(it => it is Meds && it.SpawnedInSession && it.PinLockState != EItemPinLockState.Locked)
                            .Take(3)
                            .ToList();

                        if (firMeds.Count >= 1)
                        {
                            CustomDragState.DraggedItem = firMeds[0];
                            CustomDragState.DraggedGroup.Clear();
                            await qv.DevHandoverDraggedAsync();
                            CustomDragState.EndDrag();
                            Step($"Сдана 1 медицина мышкой: {firMeds[0].LocalizedShortName()}");
                            await Task.Delay(250);
                        }
                        if (firMeds.Count >= 2)
                        {
                            CustomDragState.DraggedItem = firMeds[1];
                            CustomDragState.DraggedGroup.Clear();
                            CustomDragState.DraggedGroup.AddRange(firMeds.Skip(1));
                            await qv.DevHandoverDraggedAsync();
                            CustomDragState.EndDrag();
                            CustomDragState.ClearSelection();
                            Step($"Сданы остальные медицины группой: {firMeds.Count - 1} шт.");
                            await Task.Delay(250);
                        }
                        if (medQuest.QuestStatus == EQuestStatus.AvailableForFinish)
                        {
                            bool fin = await qv.DevFinishQuestAsync(medQuest);
                            Step($"Квест с медициной сдан: {fin}");
                            await Task.Delay(300);
                        }
                    }

                    FastMenuUI.DevSwitchWorkspaceSection("СООБЩЕНИЯ");
                    await Task.Delay(250);
                    if (CustomMessagesView.ActiveInstance != null)
                    {
                        await CustomMessagesView.ActiveInstance.DevUpdateAndSelectAllTradersAsync();
                        await CustomMessagesView.ActiveInstance.DevClaimAllAttachmentsAsync();
                        Step("Награды забраны кнопкой «Забрать все предметы».");
                        await Task.Delay(150);
                    }

                    // 4. Забрать все доступные квесты
                    Step("6/7 Забор всех доступных квестов...");
                    FastMenuUI.DevSwitchWorkspaceSection("КВЕСТЫ");
                    await Task.Delay(250);
                    int accQ = await qv.DevAcceptAllAvailableQuestsAsync();
                    Step($"Взято новых доступных квестов: {accQ}");
                    await Task.Delay(300);
                }

                // 5. Сообщения после взятия квестов (плакаты/стартовые предметы/деньги: 1 мышкой в клетку, 2 ЛКМ, остальное группой)
                Step("7/7 Забор стартовых предметов/плакатов из сообщений (перетаскивание, ЛКМ, группа)...");
                await ClaimAttachmentsThreeWaysAsync(stashGrid, Step);

                FastMenuUI.DevSwitchWorkspaceSection("ПЕРСОНАЖ");
                await Task.Delay(200);
                CustomDragState.EndDrag();
                CustomDragState.ClearSelection();
                CustomDragState.SuppressCharRefresh = false;
                CustomDragState.IsRaidLoadingLocked = false;
                CustomCharacterView.ActiveInstance?.Refresh();

                // 8/8 Выложить в схрон с персонажа: голова, маска, очки, броня, наушники, оружие
                Step("8/8 Выкладка экипировки с персонажа в схрон (голова, маска, очки, броня, наушники, оружие)...");
                var undressSlots = new[]
                {
                    EquipmentSlot.Headwear,
                    EquipmentSlot.FaceCover,
                    EquipmentSlot.Eyewear,
                    EquipmentSlot.ArmorVest,
                    EquipmentSlot.Earpiece,
                    EquipmentSlot.FirstPrimaryWeapon
                };
                foreach (var slType in undressSlots)
                {
                    var sl = equip.GetSlot(slType);
                    var eqItem = sl?.ContainedItem;
                    if (eqItem == null)
                    {
                        Step($"  {slType}: пусто");
                        continue;
                    }
                    if (stashGrid.TryFindLocationForItem(eqItem, out var stashAddr) && stashAddr != null)
                    {
                        bool ok = CustomDragState.TryMove(invCtrl, eqItem, stashAddr, simulate: false, skipRefresh: false);
                        Step($"  {slType} ({eqItem.LocalizedShortName()}) -> схрон: {(ok ? "OK" : "FAIL")}");
                        await Task.Delay(180);
                    }
                    else
                    {
                        Step($"  {slType} ({eqItem.LocalizedShortName()}) -> схрон: НЕТ МЕСТА");
                    }
                }
                CustomCharacterView.ActiveInstance?.Refresh();

                Step($"Автотест после рейда завершён. State: InvLocked={invCtrl.Locked}, Dragged={CustomDragState.DraggedItem?.LocalizedShortName() ?? "none"}, Suppress={CustomDragState.SuppressCharRefresh}");
                StartLiveCapture();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[PostRaidAutotest] Error: {ex}");
                WriteAutotestLog($"[POST-RAID ERROR] {ex}");
                setStatus($"Ошибка после рейда: {ex.Message}");
            }
            finally
            {
                _isRunning = false;
                CustomDragState.EndDrag();
                CustomDragState.ClearSelection();
                CustomDragState.SuppressCharRefresh = false;
                CustomDragState.IsRaidLoadingLocked = false;
                CustomDragState.OnRefreshRequested?.Invoke();
            }
        }

        private static async Task ClaimAttachmentsThreeWaysAsync(Grid stashGrid, Action<string> step)
        {
            FastMenuUI.DevSwitchWorkspaceSection("СООБЩЕНИЯ");
            await Task.Delay(250);
            var mv = CustomMessagesView.ActiveInstance;
            if (mv == null) return;

            await mv.DevUpdateAndSelectAllTradersAsync();
            var atts = mv.DevGetCurrentAttachments();
            if (atts.Count == 0)
            {
                step("В сообщениях нет вложений для забора.");
                return;
            }

            if (atts.Count >= 1)
            {
                // 1-й: ЛКМ (автопоиск места)
                bool ok1 = await mv.DevClaimSingleAttachmentAsync(atts[0], -1, -1);
                step($"Вложение #1 (ЛКМ): {atts[0].LocalizedShortName()} -> {ok1}");
                await Task.Delay(200);
            }
            if (atts.Count >= 2)
            {
                // 2-й: перетаскивание в конкретную клетку схрона
                var cell = stashGrid.FindFreeSpace(atts[1]);
                bool ok2 = await mv.DevClaimSingleAttachmentAsync(atts[1], cell?.x ?? -1, cell?.y ?? -1);
                step($"Вложение #2 (перетаскивание): {atts[1].LocalizedShortName()} -> {ok2}");
                await Task.Delay(200);
            }
            if (atts.Count >= 3)
            {
                // Остальные: групповой забор
                await mv.DevClaimAllAttachmentsAsync();
                step($"Остальные вложения ({atts.Count - 2} шт.) забраны в схрон.");
                await Task.Delay(150);
            }
        }

        private static async Task TryBuyAndEquipSlotAsync(
            InventoryController invCtrl, Grid stashGrid, EquipmentSlot slotType, Action<string> step)
        {
            var equip = invCtrl.Inventory?.Equipment;
            var slot = equip?.GetSlot(slotType);
            if (slot == null) return;

            var tv = CustomTradersView.ActiveInstance;
            var tSess = CustomDragState.TradingSession;
            if (tv != null && tSess?.Traders != null)
            {
                var allOffers = new List<(Trader Trader, Item Offer)>();
                foreach (var trader in tSess.Traders)
                {
                    if (trader == null || trader.Info == null || !trader.Info.Available) continue;
                    var assort = trader.CurrentAssortment;
                    var trGrid = (trader.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    if (assort == null || trGrid == null) continue;

                    foreach (var it in trGrid.ItemCollection.Keys)
                    {
                        if (it == null || !slot.CanAccept(it)) continue;
                        if (!it.UnlimitedCount && it.StackObjectsCount < 1) continue;
                        if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent >= it.BuyRestrictionMax) continue;
                        int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                        if (reqLl > trader.LoyaltyLevel) continue;
                        var sc = assort.GetSchemeForItem(it);
                        if (sc != null && sc.Count == 1 && sc[0].Count == 1 && sc[0][0]._tpl == "5449016a4bdc2d6f028b456f")
                            allOffers.Add((trader, it));
                    }
                }

                if (allOffers.Count > 0)
                {
                    var pick = allOffers[Rng.Next(allOffers.Count)];
                    tv.DevSelectTrader(pick.Trader);
                    await tv.DevBuyItemAsync(pick.Offer, -1, -1, 1);
                    step($"Куплено случайно для {slotType}: {pick.Offer.LocalizedShortName()}");
                    await Task.Delay(200);
                }
            }

            if (slot.ContainedItem == null)
            {
                var candidates = stashGrid.Items.Where(it => it != null && slot.CanAccept(it)).ToList();
                if (candidates.Count > 0)
                {
                    var stashItem = candidates[Rng.Next(candidates.Count)];
                    var moveRes = ItemManipulator.Move(stashItem, slot.CreateItemAddress(), invCtrl, true);
                    if (moveRes.Succeeded)
                        await invCtrl.TryRunNetworkTransaction(moveRes);
                }
            }
        }

        private static async Task PutRandomRoublesInSecuredAsync(
            InventoryController invCtrl, Grid stashGrid, InventoryEquipment equip, Action<string> step)
        {
            var sec = equip.GetSlot(EquipmentSlot.SecuredContainer)?.ContainedItem as CompoundItem;
            var secGrid = sec?.Grids?.FirstOrDefault();
            if (secGrid == null) return;

            int amount = Rng.Next(5000, 250001);
            var roubleStack = stashGrid.Items
                .Where(it => it != null && it.StringTemplateId == "5449016a4bdc2d6f028b456f" && it.PinLockState != EItemPinLockState.Locked)
                .OrderByDescending(it => it.StackObjectsCount)
                .FirstOrDefault();
            if (roubleStack == null) return;

            int take = Math.Min(amount, roubleStack.StackObjectsCount);
            var freeLoc = secGrid.FindFreeSpace(roubleStack);
            if (freeLoc == null) return;
            var addr = secGrid.CreateItemAddress(freeLoc);

            if (take < roubleStack.StackObjectsCount)
            {
                var sp = ItemManipulator.SplitExact(roubleStack, take, addr, invCtrl, invCtrl, true);
                if (sp.Succeeded)
                {
                    await invCtrl.TryRunNetworkTransaction(sp);
                    step($"В подсумок положено {take:N0} ₽");
                }
            }
            else
            {
                var mv = ItemManipulator.Move(roubleStack, addr, invCtrl, true);
                if (mv.Succeeded)
                {
                    await invCtrl.TryRunNetworkTransaction(mv);
                    step($"В подсумок положено {take:N0} ₽");
                }
            }
            await Task.Delay(150);
        }

        private static async Task MoveItemBetweenStashAndBackpackAsync(
            InventoryController invCtrl, Grid stashGrid, CompoundItem bp, Item item, bool quickMethod)
        {
            if (item == null || bp?.Grids == null || bp.Grids.Length == 0) return;

            if (quickMethod)
            {
                var toBp = ItemManipulator.QuickFindAppropriatePlace(item, invCtrl, new[] { bp }, ItemManipulator.EMoveItemOrder.PickUp, true);
                if (toBp.Succeeded)
                    await invCtrl.TryRunNetworkTransaction(toBp);
            }
            else
            {
                var loc = bp.Grids[0].FindFreeSpace(item);
                if (loc != null)
                {
                    var toBp = ItemManipulator.Move(item, bp.Grids[0].CreateItemAddress(loc), invCtrl, true);
                    if (toBp.Succeeded)
                        await invCtrl.TryRunNetworkTransaction(toBp);
                }
            }
            await Task.Delay(120);

            if (item.IsChildOf(bp))
            {
                var backLoc = stashGrid.FindFreeSpace(item);
                if (backLoc != null)
                {
                    var toStash = ItemManipulator.Move(item, stashGrid.CreateItemAddress(backLoc), invCtrl, true);
                    if (toStash.Succeeded)
                        await invCtrl.TryRunNetworkTransaction(toStash);
                }
            }
            await Task.Delay(100);
        }

        private static async Task TestBackpackTransfersAsync(
            InventoryController invCtrl, CompoundItem stash, Grid stashGrid, InventoryEquipment equip, Action<string> step)
        {
            var bp = equip.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem;
            if (bp == null)
            {
                step("Пропуск теста рюкзака: рюкзак не надет.");
                return;
            }

            var stashItems = stashGrid.Items.Where(it => it != null && it.PinLockState != EItemPinLockState.Locked).ToList();
            var carMed = stashItems.FirstOrDefault(it => it.StringTemplateId == "590c661e86f7741e566b646a")
                      ?? stashItems.FirstOrDefault(it => it is Meds);
            var food = stashItems.FirstOrDefault(it => it is FoodDrink fd && (fd.Template?.ParentId == "5448e8d04bdc2ddf718b4569" || it.StringTemplateId != "5448fee04bdc2dbc018b4567"));
            var drink = stashItems.FirstOrDefault(it => it is FoodDrink && it != food);
            var random3 = stashItems
                .Where(it => it != carMed && it != food && it != drink && !(it is CompoundItem) && !(it is Money) && it.Width <= 2 && it.Height <= 2)
                .OrderBy(_ => Rng.Next())
                .Take(3)
                .ToList();

            var singles = new List<Item>();
            if (carMed != null) singles.Add(carMed);
            if (food != null) singles.Add(food);
            if (drink != null) singles.Add(drink);
            singles.AddRange(random3);

            foreach (var it in singles)
            {
                await MoveItemBetweenStashAndBackpackAsync(invCtrl, stashGrid, bp, it, quickMethod: false);
                await MoveItemBetweenStashAndBackpackAsync(invCtrl, stashGrid, bp, it, quickMethod: true);
            }

            if (random3.Count > 0)
            {
                foreach (var it in random3)
                {
                    var loc = bp.Grids.Select(g => new { g, l = g.FindFreeSpace(it) }).FirstOrDefault(x => x.l != null);
                    if (loc != null)
                    {
                        var mv = ItemManipulator.Move(it, loc.g.CreateItemAddress(loc.l), invCtrl, true);
                        if (mv.Succeeded) await invCtrl.TryRunNetworkTransaction(mv);
                    }
                }
                await Task.Delay(200);
                foreach (var it in random3)
                {
                    if (!it.IsChildOf(bp)) continue;
                    var back = ItemManipulator.QuickFindAppropriatePlace(it, invCtrl, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                    if (back.Succeeded) await invCtrl.TryRunNetworkTransaction(back);
                }
                await Task.Delay(150);
            }
        }

        private static async Task TestWeaponBuildFlowAsync(
            InventoryController invCtrl, CompoundItem stash, Grid stashGrid, InventoryEquipment equip, Action<string> step)
        {
            var wepSlot = equip.GetSlot(EquipmentSlot.FirstPrimaryWeapon);
            var weapon = wepSlot?.ContainedItem as Weapon;
            bool wasInHands = weapon != null;

            if (weapon != null)
            {
                var loc = stashGrid.FindFreeSpace(weapon);
                if (loc != null)
                {
                    var mv = ItemManipulator.Move(weapon, stashGrid.CreateItemAddress(loc), invCtrl, true);
                    if (mv.Succeeded)
                    {
                        await invCtrl.TryRunNetworkTransaction(mv);
                        await Task.Delay(250);
                    }
                }
            }
            else
            {
                weapon = stashGrid.Items.OfType<Weapon>().FirstOrDefault();
            }

            if (weapon == null)
            {
                step("Пропуск сборки: нет оружия в руках или схроне.");
                return;
            }

            FastMenuUI.OpenWeaponBuildInBuildsTab(weapon, weapon.LocalizedShortName());
            await Task.Delay(350);

            if (CustomBuildsView.ActiveInstance != null)
            {
                bool ok = CustomBuildsView.ActiveInstance.DevSwapHandguardAndScopeAndBuy(out string sum);
                step($"Сборка оружия: {(ok ? sum : "ошибка " + sum)}");
                if (ok)
                {
                    bool built = await CustomMissingBuyWindow.DevExecuteActiveAsync();
                    step($"Покупка/сборка деталей завершена: {built}");
                    await Task.Delay(500);
                }
            }

            FastMenuUI.DevSwitchWorkspaceSection("ПЕРСОНАЖ");
            await Task.Delay(250);
            var wepToEquip = (weapon.IsChildOf(stash) ? weapon : null)
                          ?? stashGrid.Items.OfType<Weapon>().FirstOrDefault(w => w.StringTemplateId == weapon.StringTemplateId)
                          ?? stashGrid.Items.OfType<Weapon>().FirstOrDefault();
            if (wepToEquip != null && wepSlot != null && wepSlot.ContainedItem == null)
            {
                var backMv = ItemManipulator.Move(wepToEquip, wepSlot.CreateItemAddress(), invCtrl, true);
                if (backMv.Succeeded)
                    await invCtrl.TryRunNetworkTransaction(backMv);
                await Task.Delay(200);
            }
        }

        private static async Task TestTraderBuyAndSellAsync(
            InventoryController invCtrl, Grid stashGrid, Action<string> step)
        {
            var tv = CustomTradersView.ActiveInstance;
            var tSess = CustomDragState.TradingSession;
            if (tv == null || tSess?.Traders == null)
            {
                step("Пропуск торговцев: окно торговцев не инициализировано.");
                return;
            }

            Trader? pickedTrader = null;
            List<Item> cheapOffers = new();
            Item? ammoOffer = null;

            foreach (var tr in tSess.Traders.OrderBy(_ => Rng.Next()))
            {
                if (tr == null || tr.Info == null || !tr.Info.Available) continue;
                var assort = tr.CurrentAssortment;
                var trGrid = (tr.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                if (assort == null || trGrid == null) continue;

                var cands = trGrid.ItemCollection.Keys.Where(it =>
                {
                    if (it == null) return false;
                    if (!it.UnlimitedCount && it.StackObjectsCount < 1) return false;
                    if (it.BuyRestrictionMax > 0 && it.BuyRestrictionCurrent >= it.BuyRestrictionMax) return false;
                    int reqLl = assort.LoyalLevelItems != null && assort.LoyalLevelItems.TryGetValue(it.Id, out var lvl) ? lvl : 1;
                    if (reqLl > tr.LoyaltyLevel) return false;
                    var sc = assort.GetSchemeForItem(it);
                    if (sc == null || sc.Count != 1 || sc[0].Count != 1) return false;
                    var req = sc[0][0];
                    return req != null && req._tpl == "5449016a4bdc2d6f028b456f" && req.count > 0 && req.count <= 30000;
                }).ToList();

                if (cands.Count > 0)
                {
                    pickedTrader = tr;
                    cheapOffers = cands;
                    ammoOffer = cands.FirstOrDefault(it => it is Ammo && (it.UnlimitedCount || it.StackObjectsCount >= 10));
                    break;
                }
            }

            if (pickedTrader != null && cheapOffers.Count > 0)
            {
                tv.DevSelectTrader(pickedTrader);
                await Task.Delay(250);

                var shuffled = cheapOffers.OrderBy(_ => Rng.Next()).ToList();
                var buy1 = shuffled[0];
                await tv.DevBuyItemAsync(buy1, -1, -1, 1);
                await Task.Delay(150);

                var buy2 = shuffled.Count > 1 ? shuffled[1] : shuffled[0];
                if (buy2 != buy1 || buy2.UnlimitedCount)
                    await tv.DevBuyItemAsync(buy2, -1, -1, 1);
                await Task.Delay(150);

                var buy3 = shuffled.Count > 2 ? shuffled[2] : shuffled[0];
                if ((buy3 != buy1 && buy3 != buy2) || buy3.UnlimitedCount)
                {
                    var freeCell = stashGrid.FindFreeSpace(buy3);
                    if (freeCell != null)
                        await tv.DevBuyItemAsync(buy3, freeCell.x, freeCell.y, 1);
                    else
                        await tv.DevBuyItemAsync(buy3, -1, -1, 1);
                }
                await Task.Delay(150);

                if (ammoOffer != null)
                {
                    await tv.DevBuyItemAsync(ammoOffer, -1, -1, 10);
                    await Task.Delay(150);
                }

                step("Продажа случайных вещей (клик/Ctrl, перетаскивание, группа)...");
                var sellables = stashGrid.Items
                    .Where(it => it != null && it.PinLockState != EItemPinLockState.Locked &&
                                 !(it is CompoundItem) && !(it is Money) && !(it is Weapon))
                    .OrderBy(_ => Rng.Next())
                    .Take(6)
                    .ToList();

                if (sellables.Count >= 1)
                {
                    tv.DevQuickSellItem(sellables[0]);
                    await Task.Delay(250);
                }
                if (sellables.Count >= 2)
                {
                    tv.DevQuickSellItem(sellables[1]);
                    await Task.Delay(250);
                }
                if (sellables.Count >= 3)
                {
                    tv.DevSellDraggedItem(sellables[2]);
                    await Task.Delay(250);
                }
                if (sellables.Count >= 4)
                {
                    CustomTradersView.EnqueueSellBestPrice(sellables.Skip(3), invCtrl, expandNested: false, targetTrader: pickedTrader);
                    await Task.Delay(500);
                }
            }
        }
    }
}
