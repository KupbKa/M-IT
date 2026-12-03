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
        public const string PluginVersion = "2.0.2";

        internal static ManualLogSource Log = null!;
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> EnableCustomMenu = null!;
        internal static ConfigEntry<bool> EnableInRaidUI = null!;
        internal static ConfigEntry<bool> WorkWithProfileDuringLoading = null!;
        internal static ConfigEntry<bool> EnableRaidMagLoadWhileWalking = null!;
        internal static ConfigEntry<bool> EnableQuickCancelMedTripleTap = null!;
        internal static ConfigEntry<bool> EnableItemPriceDisplay = null!;
        internal static ConfigEntry<ItemPriceDisplayMode> PriceDisplayMode = null!;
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

            Enabled = Config.Bind(
                "General",
                "Enable FastMenu",
                true,
                "Block the heavy vanilla menu and load the clean FastMenu shell directly."
            );

            EnableCustomMenu = Config.Bind(
                "General",
                "Включить меню (M&IT)",
                true,
                "Включает кастомное быстрое меню M&IT вместо стандартного меню игры. Изменение вступает в силу после перезапуска."
            );

            EnableInRaidUI = Config.Bind(
                "General",
                "Включить UI в рейде",
                true,
                "Включает кастомный интерфейс в рейде (HUD здоровья/стамины, инвентарь по Tab, быстрые слоты, задачи, селекторы гранат и магазинов). Если выключено — используется стандартный интерфейс игры."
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
                "General",
                "Работать при загрузке с профилем",
                false,
                "Если включено — во время загрузки и выхода из рейда открывается быстрое меню с поэтапной блокировкой разделов. Если выключено — показывается обычный экран загрузки."
            );

            EnableRaidMagLoadWhileWalking = Config.Bind(
                "Рейд",
                "Зарядка и разрядка магазинов при ходьбе",
                true,
                "Заряжание и разряжание магазинов на ходу в рейде. Скорость ходьбы зависит от навыка «Заряжание магазинов»: мин. 30%, макс. 70% (+1% за каждый уровень)."
            );

            EnableQuickCancelMedTripleTap = Config.Bind(
                "Рейд",
                "Сброс лечения тройным нажатием ЛКМ",
                true,
                "Мгновенно отменяет лечение тройным нажатием левой кнопки мыши, чтобы быстро достать оружие."
            );

            EnableItemPriceDisplay = Config.Bind(
                "Подсказки",
                "Показывать стоимость предметов",
                true,
                "Отображать стоимость предмета в всплывающей подсказке при наведении."
            );

            PriceDisplayMode = Config.Bind(
                "Подсказки",
                "Формат отображения цены",
                ItemPriceDisplayMode.За_слот,
                "Выбор формата цены: за слот, полная стоимость или оба значения вместе."
            );

            EnableMultiSelectAndSwap = Config.Bind(
                "Инвентарь",
                "Мульти-выделение и обмен предметами",
                true,
                "Включает расширенное управление предметами в инвентаре (как в UI Fixes):\n" +
                "• Выделение рамкой (Box Select): зажмите ЛКМ на пустом месте сетки и тяните рамку, чтобы выделить сразу несколько предметов.\n" +
                "• Выделение по одному (Shift + ЛКМ): добавляет или снимает отдельные предметы с выделения.\n" +
                "• Групповое перетаскивание и быстрые клики: перетащите выделенную группу в другое место или в контейнер/рюкзак, либо используйте Ctrl + ЛКМ (быстрый перенос / продажа) и Alt + ЛКМ (надеть) для всей группы сразу.\n" +
                "• Групповое контекстное меню (ПКМ): сразу для всех выделенных предметов можно застраховать, надеть, снять, зарядить/разрядить, установить/снять модули, закрепить или заблокировать.\n" +
                "• Обмен предметов местами (Swap): перетащите предмет прямо на другой предмет в сетке, и они поменяются местами без необходимости освобождать пустые клетки."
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
