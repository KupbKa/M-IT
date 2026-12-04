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
        public const string PluginVersion = "2.0.3";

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
        internal static bool? ChosenUseMod;
        internal static bool VanillaDoubleTapO;
        internal static bool IsModActive => Enabled.Value && ChosenUseMod != false;
        internal static bool IsMenuActive => IsModActive && EnableCustomMenu.Value;
        internal static bool IsRaidUiActive => IsModActive && EnableInRaidUI.Value;
        internal static FastMenuPlugin? Instance { get; private set; }
        internal static readonly Stopwatch BootTimer = Stopwatch.StartNew();
        private float _lastOKeyTime = -10f;

        private Harmony? _harmony;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
#if !PUBLIC_RELEASE
            ModTrace.Init();
#endif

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
                    ? "Включает кастомный интерфейс в рейде (HUD здоровья/стамины, инвентарь по Tab, быстрые слоты, задачи, селекторы гранат и магазинов). Если выключено — используется стандартный интерфейс игры."
                    : "Enables a custom interface in raids (health/stamina HUD, inventory tab, quick slots, tasks, grenade and magazine selectors). When disabled, the default game interface is used."
            );

            EnableInRaidUI.SettingChanged += (_, __) =>
            {
                if (!CustomDragState.IsActuallyInRaid) return;
                if (IsRaidUiActive)
                    GameWorldStartedPatch.EnableCustomRaidUiLive();
                else
                    GameWorldStartedPatch.DisableCustomRaidUiLive();
            };

            WorkWithProfileDuringLoading = Config.Bind(
                secGeneral,
                ru ? "Работать при загрузке с профилем" : "Work on startup with profile",
                false,
                ru
                    ? "Если включено — во время загрузки и выхода из рейда открывается быстрое меню с поэтапной блокировкой разделов. Если выключено — показывается обычный экран загрузки."
                    : "If enabled, a quick menu with step-by-step section locking appears during loading and raid exit. If disabled, the standard loading screen appears."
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
            if (ChosenUseMod == null && UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.O))
            {
                float now = UnityEngine.Time.unscaledTime;
                if (now - _lastOKeyTime <= 0.45f)
                    VanillaDoubleTapO = true;
                _lastOKeyTime = now;
            }

#if !PUBLIC_RELEASE
            bool ctrl = UnityEngine.Input.GetKey(UnityEngine.KeyCode.LeftControl) || UnityEngine.Input.GetKey(UnityEngine.KeyCode.RightControl);
            bool alt = UnityEngine.Input.GetKey(UnityEngine.KeyCode.LeftAlt) || UnityEngine.Input.GetKey(UnityEngine.KeyCode.RightAlt);
            bool shift = UnityEngine.Input.GetKey(UnityEngine.KeyCode.LeftShift) || UnityEngine.Input.GetKey(UnityEngine.KeyCode.RightShift);
            if (ctrl && shift && UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F9))
            {
                ModTrace.DumpSnapshot();
            }
            if (alt && shift && UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F9))
            {
                DevToolsOverlay.Toggle();
            }

            DevPlayerHelper.TickPerFrame();
#endif
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
