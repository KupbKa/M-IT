using System;
using System.Collections.Generic;
using System.IO;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using Newtonsoft.Json;
using UnityEngine;

namespace FastMenu
{
    internal enum ModLanguageMode
    {
        Auto = 0,
        Ru = 1,
        En = 2
    }

    internal static class Loc
    {
        private const string PrefKey = "FastMenu_ModLanguage";
        private static ModLanguageMode? _cachedMode;
        public static event Action? OnLanguageChanged;

        public static ModLanguageMode Mode
        {
            get
            {
                if (!_cachedMode.HasValue)
                {
                    int raw = PlayerPrefs.GetInt(PrefKey, 0);
                    _cachedMode = Enum.IsDefined(typeof(ModLanguageMode), raw)
                        ? (ModLanguageMode)raw
                        : ModLanguageMode.Auto;
                }
                return _cachedMode.Value;
            }
            set
            {
                if (_cachedMode == value) return;
                _cachedMode = value;
                PlayerPrefs.SetInt(PrefKey, (int)value);
                PlayerPrefs.Save();
                OnLanguageChanged?.Invoke();
            }
        }

        public static string GameCulture
        {
            get
            {
                try
                {
                    return LocalizationManager.Instance?.Culture ?? "en";
                }
                catch
                {
                    return "en";
                }
            }
        }

        public static bool IsGameRu =>
            GameCulture.StartsWith("ru", StringComparison.OrdinalIgnoreCase);

        public static bool IsRu
        {
            get
            {
                return Mode switch
                {
                    ModLanguageMode.Ru => true,
                    ModLanguageMode.En => false,
                    _ => IsGameRu
                };
            }
        }

        public static string TargetCulture => IsRu ? "ru" : "en";

        public static bool MatchesGameCulture =>
            (IsRu && IsGameRu) || (!IsRu && GameCulture.StartsWith("en", StringComparison.OrdinalIgnoreCase));

        private static readonly Dictionary<string, Dictionary<string, string>> _diskLocales = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _attemptedDiskLocales = new(StringComparer.OrdinalIgnoreCase);

        private static Dictionary<string, string>? GetDiskLocale(string culture)
        {
            if (_diskLocales.TryGetValue(culture, out var cached)) return cached;
            if (!_attemptedDiskLocales.Add(culture)) return null;
            try
            {
                string fileName = $"{culture}.json";
                var candidates = new List<string>();
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                for (int i = 0; i < 4 && !string.IsNullOrEmpty(baseDir); i++)
                {
                    candidates.Add(Path.Combine(baseDir, "SPT_Runtime", "SPT_Data", "database", "locales", "global", fileName));
                    candidates.Add(Path.Combine(baseDir, "SPT_Data", "database", "locales", "global", fileName));
                    candidates.Add(Path.Combine(baseDir, "SPT_Data", "Server", "database", "locales", "global", fileName));
                    baseDir = Path.GetDirectoryName(baseDir) ?? "";
                }
                foreach (var path in candidates)
                {
                    if (!File.Exists(path)) continue;
                    string json = File.ReadAllText(path);
                    var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
                    if (dict != null && dict.Count > 0)
                    {
                        _diskLocales[culture] = dict;
                        return dict;
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool TryEftRaw(string? key, out string value)
        {
            value = "";
            if (string.IsNullOrEmpty(key)) return false;
            string culture = TargetCulture;
            try
            {
                var lm = LocalizationManager.Instance;
                if (lm != null)
                {
                    if (MatchesGameCulture && lm.HasValidLocalization(key))
                    {
                        string v = lm.LocalizedValue(key);
                        if (!string.IsNullOrEmpty(v) && !string.Equals(v, key, StringComparison.Ordinal))
                        {
                            value = v;
                            return true;
                        }
                    }
                    if (lm.ContainsCulture(culture) && lm.TryGetLocalization(key, culture, out string v2) &&
                        !string.IsNullOrEmpty(v2))
                    {
                        value = v2;
                        return true;
                    }
                }
            }
            catch { }

            if (!MatchesGameCulture)
            {
                var disk = GetDiskLocale(culture);
                if (disk != null && disk.TryGetValue(key, out var dv) &&
                    !string.IsNullOrEmpty(dv))
                {
                    value = dv;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Checks EFT's original LocalizationManager (or SPT's target locale dictionary on disk) first;
        /// otherwise uses the explicit fallback for the active language.
        /// </summary>
        public static string Eft(string key, string fallbackRu, string fallbackEn)
        {
            if (TryEftRaw(key, out var val))
                return val;
            return IsRu ? fallbackRu : fallbackEn;
        }

        public static string Key(string? key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            if (TryEftRaw(key, out var val)) return val;
            try
            {
                string loc = key.Localized();
                if (!string.IsNullOrEmpty(loc)) return loc;
            }
            catch { }
            return key;
        }

        public static string ItemName(Item? item)
        {
            if (item == null) return "";
            if (MatchesGameCulture) return item.LocalizedName();
            if (!string.IsNullOrEmpty(item.StringTemplateId) && TryEftRaw($"{item.StringTemplateId} Name", out var n))
                return n;
            if (!string.IsNullOrEmpty(item.Name) && TryEftRaw(item.Name, out var n2))
                return n2;
            return item.LocalizedName();
        }

        public static string ItemShortName(Item? item)
        {
            if (item == null) return "";
            if (MatchesGameCulture) return item.LocalizedShortName();
            if (!string.IsNullOrEmpty(item.StringTemplateId) && TryEftRaw($"{item.StringTemplateId} ShortName", out var n))
                return n;
            if (!string.IsNullOrEmpty(item.ShortName) && TryEftRaw(item.ShortName, out var n2))
                return n2;
            return item.LocalizedShortName();
        }

        public static string ItemDesc(Item? item)
        {
            if (item == null) return "";
            if (MatchesGameCulture) return item.Description?.Localized() ?? "";
            if (!string.IsNullOrEmpty(item.StringTemplateId) && TryEftRaw($"{item.StringTemplateId} Description", out var d))
                return d;
            if (!string.IsNullOrEmpty(item.Description) && TryEftRaw(item.Description, out var d2))
                return d2;
            return item.Description?.Localized() ?? "";
        }

        public static string TplName(string? tpl)
        {
            if (string.IsNullOrEmpty(tpl)) return "";
            if (TryEftRaw($"{tpl} Name", out var n)) return n;
            return $"{tpl} Name".Localized();
        }

        public static string TplShortName(string? tpl)
        {
            if (string.IsNullOrEmpty(tpl)) return "";
            if (TryEftRaw($"{tpl} ShortName", out var n)) return n;
            return $"{tpl} ShortName".Localized();
        }

        public static string TraderName(EFT.Trading.Trader? trader, string fallbackId = "")
        {
            string id = trader?.Id ?? fallbackId;
            if (!MatchesGameCulture && !string.IsNullOrEmpty(id))
            {
                if (TryEftRaw($"{id} Nickname", out var nick)) return nick;
                string? rawNick = trader?.Settings?.Nickname;
                if (!string.IsNullOrEmpty(rawNick) && TryEftRaw(rawNick, out var nick2)) return nick2;
            }
            if (trader != null)
            {
                if (!string.IsNullOrEmpty(trader.LocalizedName) &&
                    !trader.LocalizedName.EndsWith("Nickname", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(trader.LocalizedName, trader.Id, StringComparison.OrdinalIgnoreCase))
                    return trader.LocalizedName;
                string? rawNick = trader.Settings?.Nickname;
                if (!string.IsNullOrEmpty(rawNick))
                {
                    string loc = Key(rawNick);
                    if (!string.IsNullOrEmpty(loc) && loc != rawNick && !loc.EndsWith("Nickname", StringComparison.OrdinalIgnoreCase))
                        return loc;
                }
            }
            if (!string.IsNullOrEmpty(id) && TryEftRaw($"{id} Nickname", out var fbNick))
                return fbNick;
            return !string.IsNullOrEmpty(id) ? id : fallbackId;
        }

        public static string QuestName(Quest? q)
        {
            if (q == null) return "";
            if (!MatchesGameCulture)
            {
                if (!string.IsNullOrEmpty(q.Template?.NameLocaleKey) && TryEftRaw(q.Template.NameLocaleKey, out var n1))
                    return n1;
                if (!string.IsNullOrEmpty(q.Id) && TryEftRaw($"{q.Id} name", out var n2))
                    return n2;
            }
            return q.Template?.Name ?? q.Id;
        }

        public static string QuestDesc(Quest? q)
        {
            if (q == null) return "";
            if (!MatchesGameCulture)
            {
                if (!string.IsNullOrEmpty(q.Template?.Description) && TryEftRaw(q.Template.Description, out var d1))
                    return d1;
                if (!string.IsNullOrEmpty(q.Id) && TryEftRaw($"{q.Id} description", out var d2))
                    return d2;
            }
            return q.Description ?? "";
        }

        public static string LocationName(JsonType.LocationSettings.Location? loc)
        {
            if (loc == null) return "";
            if (!MatchesGameCulture)
            {
                if (!string.IsNullOrEmpty(loc.Id))
                {
                    if (TryEftRaw(loc.Id, out var n1)) return n1;
                    if (TryEftRaw($"{loc.Id} Name", out var n2)) return n2;
                }
                if (!string.IsNullOrEmpty(loc._Id) && TryEftRaw($"{loc._Id} Name", out var n3)) return n3;
                if (!string.IsNullOrEmpty(loc.Name) && TryEftRaw(loc.Name, out var n4)) return n4;
                if (string.Equals(loc.Id, "laboratory", StringComparison.OrdinalIgnoreCase))
                    return IsRu ? "Лаборатория" : "The Lab";
            }
            return string.IsNullOrEmpty(loc.LocalizedName) ? loc.Name : loc.LocalizedName;
        }

        public static string QuestSuccessMsg(Quest? q)
        {
            if (q == null) return "";
            if (!MatchesGameCulture)
            {
                if (!string.IsNullOrEmpty(q.Template?.SuccessMessageText) && TryEftRaw(q.Template.SuccessMessageText, out var m1))
                    return m1;
                if (!string.IsNullOrEmpty(q.Id) && TryEftRaw($"{q.Id} successMessageText", out var m2))
                    return m2;
            }
            string raw = q.Template?.SuccessMessageText?.Localized() ?? "";
            return !string.IsNullOrEmpty(raw) ? raw : "";
        }

        public static string ConditionText(Condition? cond)
        {
            if (cond == null) return "";
            if (!MatchesGameCulture)
            {
                string cid = cond.id.ToString();
                if (!string.IsNullOrEmpty(cid) && TryEftRaw(cid, out var v))
                    return v;
            }
            return !string.IsNullOrEmpty(cond.FormattedDescription)
                ? cond.FormattedDescription
                : Key(cond.id.ToString());
        }

        public static string T(string ru, string en) => IsRu ? ru : en;

        public static string T(string ru)
        {
            if (IsRu || string.IsNullOrEmpty(ru)) return ru;
            return RuToEn.TryGetValue(ru, out var en) ? en : ru;
        }

        private static readonly Dictionary<string, string> RuToEn = new(StringComparer.Ordinal)
        {
            // Navigation & Common
            ["ПЕРСОНАЖ"] = "CHARACTER",
            ["ТОРГОВЛЯ"] = "TRADING",
            ["БАРАХОЛКА"] = "FLEA MARKET",
            ["УБЕЖИЩЕ"] = "HIDEOUT",
            ["КВЕСТЫ"] = "TASKS",
            ["СООБЩЕНИЯ"] = "MESSAGES",
            ["НАСТРОЙКИ"] = "SETTINGS",
            ["В РЕЙД"] = "PLAY",
            ["ВЫХОД"] = "EXIT",
            ["ЗАКРЫТЬ"] = "CLOSE",
            ["ОТМЕНА"] = "CANCEL",
            ["СОХРАНИТЬ"] = "SAVE",
            ["ДА"] = "YES",
            ["НЕТ"] = "NO",
            ["ОК"] = "OK",
            ["ПОИСК..."] = "SEARCH...",
            ["ОЧИСТИТЬ"] = "CLEAR",
            ["ОБНОВИТЬ"] = "REFRESH",
            ["КУПИТЬ"] = "BUY",
            ["ПРОДАТЬ"] = "SELL",
            ["ОБМЕНЯТЬ"] = "BARTER",
            ["КРАФТИТЬ"] = "CRAFT",
            ["СКРАФТИТЬ"] = "CRAFT",
            ["ПУСТО"] = "EMPTY",
            ["Не изучено"] = "Not examined",
            ["Внутри предметы"] = "Contains items",

            // Settings
            ["ЯЗЫК / LANGUAGE"] = "LANGUAGE",
            ["Язык интерфейса"] = "Interface language",
            ["Авто (как в игре)"] = "Auto (Game)",
            ["Русский"] = "Russian",
            ["English"] = "English",
            ["3D-ГРАФИКА (МИР И 3D-МОДЕЛИ, БЕЗ ИНТЕРФЕЙСА)"] = "3D GRAPHICS (WORLD & 3D MODELS, NO UI)",
            ["Яркость (3D / Мир)"] = "Brightness (3D / World)",
            ["Контрастность (3D / Мир)"] = "Contrast (3D / World)",
            ["Гамма (3D / Мир)"] = "Gamma (3D / World)",
            ["Сбросить 3D"] = "Reset 3D",
            ["ВСЕ НАСТРОЙКИ"] = "ALL SETTINGS",
            ["УПРАВЛЕНИЕ"] = "CONTROLS",
            ["МОДЫ"] = "MODS",
            ["ИНФО"] = "INFO",
            ["ИГРА"] = "GAME",
            ["ГРАФИКА"] = "GRAPHICS",
            ["ЗВУК"] = "SOUND",
            ["ГРАФИКА И ЗВУК"] = "GRAPHICS & SOUND",
            ["POSTFX — ЦВЕТОКОРРЕКЦИЯ И ФИЛЬТРЫ"] = "POSTFX — COLOR GRADING & FILTERS",
            ["УСТАНОВЛЕННЫЕ МОДЫ (BEPINEX)"] = "INSTALLED MODS (BEPINEX)",
            ["Настройки управления пока недоступны."] = "Control settings are not available yet.",
            ["Настройки PostFX пока недоступны."] = "PostFX settings are not available yet.",

            // Context Menus
            ["ОСМОТРЕТЬ"] = "EXAMINE",
            ["СБОРКА"] = "EDIT PRESET",
            ["ПОПОЛНИТЬ"] = "TOP UP",
            ["ПРОВЕРИТЬ МАГАЗИН"] = "CHECK MAGAZINE",
            ["ДОСТАТЬ ПАТРОНЫ"] = "UNLOAD AMMO",
            ["РАЗРЯДИТЬ"] = "UNLOAD",
            ["РАСПАКОВАТЬ"] = "UNPACK",
            ["ИСПОЛЬЗОВАТЬ"] = "USE",
            ["ПОИСК НА БАРАХОЛКЕ"] = "FILTER BY ITEM",
            ["НАЙТИ ПО СВЯЗИ"] = "LINKED SEARCH",
            ["НАЙТИ ПО НЕОБХОДИМОМУ"] = "REQUIRED SEARCH",
            ["ЗАКРЕПИТЬ"] = "PIN",
            ["ОТКРЕПИТЬ"] = "UNPIN",
            ["ЗАБЛОКИРОВАТЬ"] = "LOCK",
            ["РАЗБЛОКИРОВАТЬ"] = "UNLOCK",
            ["ВЫБРОСИТЬ"] = "DISCARD",
            ["УДАЛИТЬ"] = "DELETE",
            ["НАДЕТЬ"] = "EQUIP",
            ["СНЯТЬ"] = "UNEQUIP",
            ["СНЯТЬ МОДУЛИ"] = "DISASSEMBLE",

            // Character & Stash
            ["СХРОН"] = "STASH",
            ["СОРТИРОВКА"] = "SORT",
            ["СТОЛ"] = "SORTING TABLE",
            ["ОДЕТЬСЯ"] = "QUICK EQUIP",
            ["СБРОСИТЬ"] = "UNEQUIP ALL",
            ["СТРАХОВАТЬ"] = "INSURE",
            ["ЗАСТРАХОВАТЬ ВСЁ"] = "INSURE ALL",
            ["ЧИНИТЬ"] = "REPAIR",
            ["ПОЧИНИТЬ ВСЁ"] = "REPAIR ALL",
            ["ПОМЕТИТЬ МУСОР"] = "MARK JUNK",
            ["ПРОДАТЬ МУСОР"] = "SELL JUNK",
            ["УШИ"] = "EARPIECE",
            ["ГОЛОВА"] = "HEADWEAR",
            ["ЛИЦО"] = "FACE COVER",
            ["ПОВЯЗКА"] = "ARMBAND",
            ["ЖЕТОН"] = "DOGTAG",
            ["БРОНЯ"] = "BODY ARMOR",
            ["ГЛАЗА"] = "EYEWEAR",
            ["НА РЕМНЕ"] = "ON SLING",
            ["КОБУРА"] = "HOLSTER",
            ["НА СПИНЕ"] = "ON BACK",
            ["НОЖНЫ"] = "SCABBARD",
            ["РАЗГРУЗКА"] = "TACTICAL RIG",
            ["РЮКЗАК"] = "BACKPACK",
            ["ПОДСУМОК"] = "POUCH",
            ["КАРМАНЫ"] = "POCKETS",
            ["СПЕЦ СЛОТЫ"] = "SPECIAL SLOTS",

            // Hideout
            ["ПОВТОРИТЬ КРАФТ"] = "REPEAT CRAFT",
            ["ПОВТОРИТЬ КРАФТ ПО КОМНАТАМ"] = "REPEAT CRAFT BY STATIONS",
            ["ЗАБРАТЬ ВСЁ"] = "GET ALL",
            ["СЛОТЫ ФИЛЬТРОВ ДЛЯ ВОДЫ"] = "WATER FILTER SLOTS",
            ["МАКС."] = "MAX",

            // Quest FIR tooltip
            ["НУЖЕН ДЛЯ КВЕСТОВ:"] = "NEEDED FOR QUESTS:",
            ["(сейчас)"] = "(active)",
            ["(будет)"] = "(upcoming)",
            ["Передать"] = "Hand over",
            ["Найти в рейде"] = "Find in raid",
        };
    }
}
