using System;
using System.Diagnostics;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace FastMenu
{
    internal enum ItemPriceDisplayMode
    {
        За_слот,
        Полная,
        Всё_вместе,
        Выключить
    }

    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class FastMenuPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.spt.fastmenu";
        public const string PluginName = "M&IT";
        public const string PluginVersion = "2.1.0";
        internal const bool EnableDevTools = false;

        internal static ManualLogSource Log = null!;
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> EnableCustomMenu = null!;
        internal static ConfigEntry<bool> EnableInRaidUI = null!;
        internal static ConfigEntry<bool> WorkWithProfileDuringLoading = null!;
        internal static ConfigEntry<bool> EnableRaidMagLoadWhileWalking = null!;
        internal static ConfigEntry<bool> EnableQuickCancelMedTripleTap = null!;
        internal static ConfigEntry<bool> EnableItemPriceDisplay = null!;
        internal static ConfigEntry<string> PriceDisplayMode = null!;
        internal static ConfigEntry<bool> EnableMultiSelectAndSwap = null!;
        internal static ConfigEntry<bool> EnableWeaponCustomizer = null!;
        internal static ConfigEntry<bool> EnableConsumableMerge = null!;
        internal static ConfigEntry<bool> EnableFoldableContainers = null!;
        internal static ConfigEntry<string> InRaidModdingMode = null!;
        internal static ConfigEntry<bool> EnableMemoryCleanupOptimization = null!;
        internal static ConfigEntry<string> FloorVicinityMode = null!;
        internal static ConfigEntry<bool> FloorVicinityUseAttention = null!;
        internal static ConfigEntry<UnityEngine.KeyCode> FloorVicinityKey = null!;
        internal static ConfigEntry<UnityEngine.KeyCode> MagazinePresetQuickLoadKey = null!;
        internal static ConfigEntry<bool> ShowModItemSource = null!;

        internal static int GetFloorVicinityMode()
        {
            string val = FloorVicinityMode?.Value ?? "";
            if (val.IndexOf("Выкл", StringComparison.OrdinalIgnoreCase) >= 0 ||
                val.IndexOf("Off", StringComparison.OrdinalIgnoreCase) >= 0)
                return 0;
            if (val.IndexOf("прямо на полу", StringComparison.OrdinalIgnoreCase) >= 0 ||
                val.IndexOf("Directly on Floor", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2;
            return 1;
        }

        internal static int GetInRaidModdingMode()
        {
            string val = InRaidModdingMode?.Value ?? "";
            if (val.IndexOf("Всегда", StringComparison.OrdinalIgnoreCase) >= 0 ||
                val.IndexOf("Always", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2;
            if (val.IndexOf("Выкл", StringComparison.OrdinalIgnoreCase) >= 0 ||
                val.IndexOf("Off", StringComparison.OrdinalIgnoreCase) >= 0)
                return 0;
            return 1;
        }
        internal static bool? ChosenUseMod;
        internal static bool VanillaDoubleTapO;
        private static bool? _raidUiForCurrentRaid;
        internal static void LatchRaidUiForCurrentRaid() => _raidUiForCurrentRaid = EnableInRaidUI.Value;
        internal static bool IsModActive => Enabled.Value && ChosenUseMod != false;
        internal static bool IsMenuActive => IsModActive && EnableCustomMenu.Value;
        internal static bool IsRaidUiActive => IsModActive && (CustomDragState.IsActuallyInRaid ? (_raidUiForCurrentRaid ?? EnableInRaidUI.Value) : EnableInRaidUI.Value);
        internal static FastMenuPlugin? Instance { get; private set; }
        internal static readonly Stopwatch BootTimer = Stopwatch.StartNew();
        private float _lastOKeyTime = -10f;

        private Harmony? _harmony;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Loc.TryEftRaw("EXIT", out _);

            bool ru = Loc.IsRuAtStartup();
            string secGeneral = ru ? "Общие" : "General";
            string secRaid = ru ? "Рейд" : "Raid";
            string secTips = ru ? "Подсказки" : "Tips";
            string secInv = ru ? "Инвентарь" : "Inventory";

            Enabled = Config.Bind(
                secGeneral,
                ru ? "Включить FastMenu" : "Enable FastMenu",
                true,
                ru
                    ? "Блокирует тяжёлое ванильное меню и загружает быструю оболочку FastMenu."
                    : "Block the heavy vanilla menu and load the clean FastMenu shell directly."
            );

            EnableCustomMenu = Config.Bind(
                secGeneral,
                ru ? "Включить меню (M&IT)" : "Enable menu (M&IT)",
                true,
                ru
                    ? "Включает кастомное быстрое меню M&IT вместо стандартного меню игры. Изменение вступает в силу после перезапуска."
                    : "Enables a custom M&IT quick menu instead of the standard game menu. The change takes effect after a restart."
            );

            EnableInRaidUI = Config.Bind(
                secGeneral,
                ru ? "Включить UI в рейде" : "Enable UI in raid",
                true,
                ru
                    ? "Включает кастомный интерфейс в рейде (HUD здоровья/стамины, инвентарь по Tab, быстрые слоты, задачи, селекторы гранат и магазинов). Если выключено — используется стандартный интерфейс игры. Изменение вступает в силу в следующем рейде."
                    : "Enables a custom interface in raids (health/stamina HUD, inventory tab, quick slots, tasks, grenade and magazine selectors). When disabled, the default game interface is used. Takes effect in the next raid."
            );

            EnableInRaidUI.SettingChanged += (_, __) =>
            {
                if (CustomDragState.IsActuallyInRaid)
                    Log?.LogInfo("FastMenu: EnableInRaidUI changed during raid; will apply in the next raid.");
            };

            WorkWithProfileDuringLoading = Config.Bind(
                secGeneral,
                ru ? "Работать при загрузке с профилем" : "Work on startup with profile",
                false,
                ru
                    ? "Если включено — во время загрузки и выхода из рейда открывается быстрое меню с поэтапной блокировкой разделов. Если выключено — показывается обычный экран загрузки."
                    : "If enabled, a quick menu with step-by-step section locking appears during loading and raid exit. If disabled, the standard loading screen appears."
            );

            EnableMemoryCleanupOptimization = Config.Bind(
                secGeneral,
                ru ? "Оптимизация очистки памяти (SPT Speedups — Kaz)" : "Memory Cleanup Optimization (SPT Speedups — Kaz)",
                true,
                ru
                    ? "Оптимизация из мода SPT Speedups (автор: Kaz).\n" +
                      "Заменяет 4 последовательные полные сборки мусора в InGameMemoryManagement.Collect на один вызов GC.Collect() и пропускает повторные очистки, если прошло менее 60 секунд и выделено менее 256 МБ памяти."
                    : "Optimization from SPT Speedups mod (author: Kaz).\n" +
                      "Replaces 4 consecutive full GC passes in InGameMemoryManagement.Collect with a single GC.Collect() call and skips redundant cleanups within 60 seconds when less than 256 MB was allocated."
            );

            EnableRaidMagLoadWhileWalking = Config.Bind(
                secRaid,
                ru ? "Зарядка и разрядка магазинов при ходьбе" : "Loading and unloading magazines while walking",
                true,
                ru
                    ? "Заряжание и разрядка магазинов на ходу в рейде. Скорость ходьбы зависит от навыка «Заряжание магазинов»: мин. 30%, макс. 70% (+1% за каждый уровень)."
                    : "Loading and unloading magazines on the move in a raid. Walking speed depends on the \"Magazine Drills\" skill: min 30%, max 70% (+1% per level)."
            );

            EnableQuickCancelMedTripleTap = Config.Bind(
                secRaid,
                ru ? "Сброс лечения тройным нажатием ЛКМ" : "Reset healing by triple-clicking LMB",
                true,
                ru
                    ? "Мгновенно отменяет лечение тройным нажатием левой кнопки мыши, чтобы быстро достать оружие."
                    : "Instantly cancel healing by triple-clicking the left mouse button to quickly draw your weapon."
            );

            EnableItemPriceDisplay = Config.Bind(
                secTips,
                ru ? "Показывать стоимость предметов" : "Show item prices",
                true,
                ru
                    ? "Отображать стоимость предмета во всплывающей подсказке при наведении."
                    : "Display item price in tooltip on hover."
            );

            string[] priceModes = ru
                ? new[] { "За слот", "Полная", "Всё вместе", "Выключить" }
                : new[] { "Per slot", "Total", "Both", "Off" };
            PriceDisplayMode = Config.Bind(
                secTips,
                ru ? "Формат отображения цены" : "Price display format",
                priceModes[0],
                new ConfigDescription(
                    ru
                        ? "Выбор формата цены: за слот, полная стоимость или оба значения вместе."
                        : "Select the price format: per slot, full price, or both.",
                    new AcceptableValueList<string>(priceModes))
            );

            ShowModItemSource = Config.Bind(
                secTips,
                ru ? "Показывать источник мода для предметов" : "Show mod source for items",
                false,
                ru
                    ? "Показывает в тултипе и шапке осмотра название мода (читает JSON-описания в user/mods; моды, создающие предметы только внутри .dll, не определяются)."
                    : "Shows the source mod name in tooltips and inspect header (reads JSON definitions in user/mods; mods that create items purely inside .dll cannot be detected)."
            );
            ShowModItemSource.SettingChanged += (_, __) =>
            {
                if (ShowModItemSource.Value)
                    ModItemSourceLookup.EnsureLoadedAsync();
            };
            if (ShowModItemSource.Value)
                ModItemSourceLookup.EnsureLoadedAsync();

            EnableMultiSelectAndSwap = Config.Bind(
                secInv,
                ru ? "Мульти-выделение и обмен предметами" : "Multi-selection and item exchange",
                true,
                ru
                    ? "Включает расширенное управление предметами в инвентаре (как в UI Fixes):\n" +
                      "• Выделение рамкой (Box Select): зажмите ЛКМ на пустом месте сетки и тяните рамку, чтобы выделить сразу несколько предметов.\n" +
                      "• Выделение по одному (Shift + ЛКМ): добавляет или снимает отдельные предметы с выделения.\n" +
                      "• Групповое перетаскивание и быстрые клики: перетащите выделенную группу в другое место или в контейнер/рюкзак, либо используйте Ctrl + ЛКМ (быстрый перенос / продажа) и Alt + ЛКМ (надеть) для всей группы сразу.\n" +
                      "• Групповое контекстное меню (ПКМ): сразу для всех выделенных предметов можно застраховать, надеть, снять, зарядить/разрядить, установить/снять модули, закрепить или заблокировать.\n" +
                      "• Обмен предметов местами (Swap): перетащите предмет прямо на другой предмет в сетке, и они поменяются местами без необходимости освобождать пустые клетки."
                    : "Enables advanced inventory item management (like in UI Fixes):\n" +
                      "• Box Select: click and drag on an empty area of the grid to select multiple items at once.\n" +
                      "• Select one by one (Shift + LMB): adds or removes individual items from the selection.\n" +
                      "• Group drag & quick clicks: drag the selected group to another location or container/backpack, or use Ctrl + LMB (quick move/sell) and Alt + LMB (equip) for the entire group.\n" +
                      "• Group context menu (RMB): insure, equip, unequip, load/unload, install/remove mods, pin or lock all selected items at once.\n" +
                      "• Swap: drag an item directly onto another item in the grid and they will swap places without needing empty space."
            );

            EnableWeaponCustomizer = Config.Bind(
                secInv,
                ru ? "Подгонка обвесов (WeaponCustomizer)" : "Attachment fine-tuning (WeaponCustomizer)",
                true,
                ru
                    ? "Идея взята из мода WeaponCustomizer (автор: tyfon7).\n" +
                      "Позволяет визуально сдвигать установленные обвесы строго по центральной оси ствола в 3D-редакторе сборки (синие квадратики при наведении):\n" +
                      "• Можно двигать: тактические рукоятки, фонарики/ЛЦУ, крепления для оптики/прицелов, прицелы (не стоящие на креплении), приклады на трубе.\n" +
                      "• Ctrl + ЛКМ по синему квадратику — сдвиг строго вдоль ствола\n" +
                      "• ПКМ по синему квадратику — сброс смещения детали\n" +
                      "• Кнопка «СБРОС СДВИГА» — возврат всех деталей оружия в исходные координаты\n" +
                      "Применяется в 3D-превью, на иконках оружия и в рейде (без влияния на характеристики)."
                    : "Inspired by WeaponCustomizer mod (author: tyfon7).\n" +
                      "Allows visually sliding installed attachments strictly along the central barrel axis in the 3D weapon workbench (blue squares on hover):\n" +
                      "• Movable parts: foregrips, flashlights/lasers, optic/scope mounts, sights (not mounted on a mount), and stocks on a buffer tube.\n" +
                      "• Ctrl + LMB on a blue square — slide along barrel axis\n" +
                      "• RMB on a blue square — reset that part\n" +
                      "• \"RESET POS\" button — reset all parts on the weapon\n" +
                      "Applies in 3D preview, weapon icons, and in raid (purely visual, no stat changes)."
            );
            EnableWeaponCustomizer.SettingChanged += (_, _) =>
            {
                CustomDragState.ClearIconCache();
                CustomDragState.OnRefreshRequested?.Invoke();
            };

            EnableConsumableMerge = Config.Bind(
                secInv,
                ru ? "Объединение расходников (Drag-and-Drop)" : "Consumable merge (Drag-and-Drop)",
                true,
                ru
                    ? "Позволяет перетаскивать один предмет с ограниченным ресурсом на другой такой же (одинаковый TemplateId) для объединения остатков:\n" +
                      "• Медицина (MedKit, Drugs, Stimulator), еда/вода (FoodDrink), ключи и ключ-карты, ремнаборы.\n" +
                      "• При смешивании FIR и не-FIR статус «Найдено в рейде» снимается с результата и остатка.\n" +
                      "• В схроне синхронизируется через серверный мод MITMergeServer.dll, в рейде работает локально."
                    : "Allows dragging one limited-resource item onto another identical item (same TemplateId) to combine remaining uses:\n" +
                      "• Meds (MedKit, Drugs, Stimulator), Food/Drink, Keys/Keycards, Repair Kits.\n" +
                      "• Mixing FIR and non-FIR clears Found-In-Raid on both result and remainder.\n" +
                      "• In stash syncs via MITMergeServer.dll; in raid runs locally."
            );

            EnableFoldableContainers = Config.Bind(
                secInv,
                ru ? "Складывание рюкзаков и разгрузок" : "Collapsible backpacks and rigs",
                true,
                ru
                    ? "Позволяет складывать пустые рюкзаки и разгрузки (без лута, бронеплит и вставок) в размер Width×1:\n" +
                      "• СКМ по предмету или пункт «Сложить / Разложить» в контекстном меню (ПКМ).\n" +
                      "• В меню синхронизируется через серверный мод MITMergeServer.dll, в рейде работает локально."
                    : "Allows folding empty backpacks and rigs (no loot, plates, or soft inserts) to Width×1:\n" +
                      "• Middle-click or Fold / Unfold in right-click context menu.\n" +
                      "• In menu syncs via MITMergeServer.dll; in raid runs locally."
            );

            string[] raidModdingModes = ru
                ? new[] { "Выкл. (как в оригинале)", "Только с мультитулом", "Всегда (без мультитула)" }
                : new[] { "Off (Vanilla)", "With Multitool", "Always (No Multitool)" };
            InRaidModdingMode = Config.Bind(
                secRaid,
                ru ? "Разбор оружия в рейде" : "In-raid weapon modding",
                raidModdingModes[1],
                new ConfigDescription(
                    ru
                        ? "Выбор режима разбора и сборки оружия в рейде:\n" +
                          "• Выкл. (как в оригинале) — детали, не предназначенные для полевого моддинга, и жизненно важные слоты заблокированы.\n" +
                          "• Только с мультитулом — можно снимать, выбрасывать и ставить любые детали, если в карманах, разгрузке или спецслотах есть мультитул.\n" +
                          "• Всегда (без мультитула) — можно разбирать и собирать любые детали в рейде без мультитула."
                        : "Select in-raid weapon modding mode:\n" +
                          "• Off (Vanilla) — non-raid-moddable and vital parts are locked.\n" +
                          "• With Multitool — allowed to remove, discard, and install any weapon parts when a multitool is in pockets, rig, or special slots.\n" +
                          "• Always (No Multitool) — allowed to mod any parts in raid without a multitool.",
                    new AcceptableValueList<string>(raidModdingModes))
            );

            string[] floorModes = ru
                ? new[] { "Окно «Рядом на полу»", "Иконки прямо на полу", "Выкл." }
                : new[] { "Nearby Floor Window", "Icons Directly on Floor", "Off" };
            FloorVicinityMode = Config.Bind(
                secRaid,
                ru ? "Режим лута рядом на полу (Vicinity)" : "Nearby floor loot mode (Vicinity)",
                floorModes[1],
                new ConfigDescription(
                    ru
                        ? "Выбор отображения предметов на полу рядом с вами по клавише (по умолчанию H):\n" +
                          "• Окно «Рядом на полу» — компактное окно со списком предметов.\n" +
                          "• Иконки прямо на полу — иконки поверх предметов в мире (ЛКМ, Ctrl+ЛКМ или перетаскивание).\n" +
                          "• Выкл. — отключить функцию."
                        : "Select how nearby floor items appear when pressing the hotkey (default H):\n" +
                          "• Nearby Floor Window — compact window.\n" +
                          "• Icons Directly on Floor — icons projected onto world items (LMB, Ctrl+LMB, or drag).\n" +
                          "• Off — disable feature.",
                    new AcceptableValueList<string>(floorModes))
            );

            FloorVicinityUseAttention = Config.Bind(
                secRaid,
                ru ? "Поиск лута на полу по навыку Внимательность" : "Floor loot search time by Attention skill",
                true,
                ru
                    ? "Если включено — не сброшенные вами предметы на полу появляются постепенно в зависимости от уровня навыка «Внимательность». Если выключено — все предметы видны сразу."
                    : "When enabled, world floor loot reveals progressively based on your Attention skill level. When disabled, all items appear immediately."
            );

            FloorVicinityKey = Config.Bind(
                secRaid,
                ru ? "Клавиша осмотра лута рядом на полу" : "Nearby floor loot hotkey",
                UnityEngine.KeyCode.H,
                ru
                    ? "Клавиша для открытия инвентаря с окном предметов рядом на полу (по умолчанию H — рядом с WASD, не занята в оригинале). Можно также переназначить в Настройки -> Управление."
                    : "Hotkey to open inventory with nearby floor loot (default H — near WASD, unbound in vanilla). Can also be rebound in Settings -> Controls."
            );

            MagazinePresetQuickLoadKey = Config.Bind(
                secRaid,
                ru ? "Клавиша зарядки магазина по пресету" : "Magazine preset quick-load hotkey",
                UnityEngine.KeyCode.K,
                ru
                    ? "Клавиша для запуска непрерывной зарядки выбранного/текущего магазина по активному пресету в рейде (по умолчанию K)."
                    : "Hotkey to start loading the selected or current magazine using the active preset in raid (default K)."
            );

            if (!Enabled.Value) return;

            _harmony = new Harmony(PluginGuid);
            foreach (var type in typeof(FastMenuPlugin).Assembly.GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
                try
                {
                    _harmony.CreateClassProcessor(type).Patch();
                }
                catch (Exception ex)
                {
                    Log.LogError($"Failed to apply patch {type.Name}: {ex.Message}");
                }
            }

            Log.LogInfo($"{PluginName} v{PluginVersion} loaded.");
        }

        internal static void DisableForVanilla()
        {
            ChosenUseMod = false;
            try
            {
                Instance?._harmony?.UnpatchSelf();
            }
            catch (Exception ex)
            {
                Log.LogWarning($"DisableForVanilla unpatch error: {ex.Message}");
            }
            Log.LogInfo("M&IT disabled for this session: launching Original Tarkov.");
        }

        private void Update()
        {
            if (EnableDevTools &&
                (UnityEngine.Input.GetKey(UnityEngine.KeyCode.LeftAlt) || UnityEngine.Input.GetKey(UnityEngine.KeyCode.RightAlt)) &&
                (UnityEngine.Input.GetKey(UnityEngine.KeyCode.LeftShift) || UnityEngine.Input.GetKey(UnityEngine.KeyCode.RightShift)) &&
                UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F9))
            {
                DevToolsOverlay.Toggle();
            }

            DevPlayerHelper.TickPerFrame();

            if (ChosenUseMod == null && UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.O))
            {
                float now = UnityEngine.Time.unscaledTime;
                if (now - _lastOKeyTime <= 0.45f)
                    VanillaDoubleTapO = true;
                _lastOKeyTime = now;
            }
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
