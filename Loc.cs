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

        public static ModLanguageMode PendingMode
        {
            get
            {
                int raw = PlayerPrefs.GetInt(PrefKey, (int)ModLanguageMode.En);
                return raw == (int)ModLanguageMode.Ru ? ModLanguageMode.Ru : ModLanguageMode.En;
            }
            set
            {
                PlayerPrefs.SetInt(PrefKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static ModLanguageMode Mode
        {
            get
            {
                if (!_cachedMode.HasValue)
                {
                    int raw = PlayerPrefs.GetInt(PrefKey, (int)ModLanguageMode.En);
                    _cachedMode = raw == (int)ModLanguageMode.Ru ? ModLanguageMode.Ru : ModLanguageMode.En;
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

        public static bool IsRuAtStartup()
        {
            return Mode == ModLanguageMode.Ru;
        }

        public static string TargetCulture => IsRu ? "ru" : "en";

        public static bool MatchesGameCulture =>
            (IsRu && IsGameRu) || (!IsRu && GameCulture.StartsWith("en", StringComparison.OrdinalIgnoreCase));

        public static void SyncGameLanguage(bool applyNow = true, bool saveSetting = true, ModLanguageMode? overrideMode = null)
        {
            try
            {
                var mode = overrideMode ?? Mode;
                string target = mode == ModLanguageMode.Ru ? "ru" : "en";

                var sm = Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance;
                var langSetting = sm?.Game?.Settings?.Language;
                if (langSetting != null && !string.Equals(langSetting.Value, target, StringComparison.OrdinalIgnoreCase))
                {
                    langSetting.Value = target;
                    if (saveSetting && sm?.Game != null)
                        _ = sm.Game.Save();
                }

                if (!applyNow) return;

                var lm = LocalizationManager.Instance;
                if (lm == null) return;
                if (string.Equals(lm.Culture, target, StringComparison.OrdinalIgnoreCase)) return;

                if (lm.ContainsCulture(target) || lm.ContainsMainMenuCulture(target))
                {
                    lm.Culture = target;
                    lm.UpdateApplicationLanguage();
                    FastMenuPlugin.Log?.LogInfo($"FastMenu: synced EFT game language to '{target}'");
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log?.LogWarning($"FastMenu: SyncGameLanguage warning: {ex.Message}");
            }
        }

        private static readonly Dictionary<string, Dictionary<string, string>> _diskLocales = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _attemptedDiskLocales = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Dictionary<string, string>> _diskReverseLocales = new(StringComparer.OrdinalIgnoreCase);

        private static Dictionary<string, string>? GetDiskReverseLocale(string culture)
        {
            if (_diskReverseLocales.TryGetValue(culture, out var cached)) return cached;
            var dict = GetDiskLocale(culture);
            if (dict == null) return null;
            var rev = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in dict)
            {
                if (!string.IsNullOrEmpty(kv.Value) && !string.IsNullOrEmpty(kv.Key) && !rev.ContainsKey(kv.Value))
                    rev[kv.Value] = kv.Key;
            }
            _diskReverseLocales[culture] = rev;
            return rev;
        }

        public static bool TryTranslateViaDiskLocale(string? textInGameCulture, out string translated)
        {
            translated = "";
            if (string.IsNullOrEmpty(textInGameCulture)) return false;
            var rev = GetDiskReverseLocale(GameCulture);
            string? key = null;
            if (rev == null || !rev.TryGetValue(textInGameCulture, out key))
            {
                if (!IsRu)
                    GetDiskReverseLocale("ru")?.TryGetValue(textInGameCulture, out key);
            }
            if (string.IsNullOrEmpty(key)) return false;
            var target = GetDiskLocale(TargetCulture);
            if (target != null && target.TryGetValue(key!, out var val) && !string.IsNullOrEmpty(val))
            {
                translated = val;
                return true;
            }
            return false;
        }

        private static Dictionary<string, string>? GetDiskLocale(string culture)
        {
            if (_diskLocales.TryGetValue(culture, out var cached)) return cached;
            if (!_attemptedDiskLocales.Add(culture)) return null;
            try
            {
                string fileName = $"{culture}.json";
                var candidates = new List<string>();
                string gameRoot = BepInEx.Paths.GameRootPath;
                if (!string.IsNullOrEmpty(gameRoot))
                {
                    candidates.Add(Path.Combine(gameRoot, "SPT_Runtime", "SPT_Data", "database", "locales", "global", fileName));
                    candidates.Add(Path.Combine(gameRoot, "SPT_Data", "database", "locales", "global", fileName));
                    candidates.Add(Path.Combine(gameRoot, "SPT_Data", "Server", "database", "locales", "global", fileName));
                }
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
                    var jo = Newtonsoft.Json.Linq.JObject.Parse(json);
                    var ciDict = new Dictionary<string, string>(jo.Count, StringComparer.OrdinalIgnoreCase);
                    foreach (var prop in jo.Properties())
                    {
                        if (prop.Value != null && prop.Value.Type == Newtonsoft.Json.Linq.JTokenType.String)
                        {
                            string? val = (string?)prop.Value;
                            if (!string.IsNullOrEmpty(val))
                                ciDict[prop.Name] = val;
                        }
                    }
                    if (ciDict.Count > 0)
                    {
                        _diskLocales[culture] = ciDict;
                        FastMenuPlugin.Log.LogInfo($"[Loc] Loaded disk locale '{culture}' ({ciDict.Count} keys) from {path}");
                        return ciDict;
                    }
                }
                FastMenuPlugin.Log.LogWarning($"[Loc] Disk locale '{fileName}' not found (gameRoot='{gameRoot}', baseDir='{AppDomain.CurrentDomain.BaseDirectory}')");
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[Loc] GetDiskLocale('{culture}') failed: {ex}");
            }
            return null;
        }

        public static bool TryEftRaw(string? key, out string value)
        {
            value = "";
            if (string.IsNullOrEmpty(key)) return false;
            string culture = TargetCulture;

            var disk = GetDiskLocale(culture);
            if (disk != null && disk.TryGetValue(key, out var dv) &&
                !string.IsNullOrEmpty(dv))
            {
                value = dv;
                return true;
            }

            if (MatchesGameCulture)
            {
                try
                {
                    var lm = LocalizationManager.Instance;
                    if (lm != null && lm.HasValidLocalization(key))
                    {
                        string v = lm.LocalizedValue(key);
                        if (!string.IsNullOrEmpty(v) && !string.Equals(v, key, StringComparison.Ordinal))
                        {
                            value = v;
                            return true;
                        }
                    }
                }
                catch { }
            }

            try
            {
                var lm = LocalizationManager.Instance;
                if (lm != null && lm.ContainsCulture(culture) && lm.TryGetLocalization(key, culture, out string v2) &&
                    !string.IsNullOrEmpty(v2))
                {
                    value = v2;
                    return true;
                }
            }
            catch { }

            return false;
        }

        /// <summary>
        /// Checks EFT's original LocalizationManager (or SPT's target locale dictionary on disk) first;
        /// otherwise uses the explicit fallback for the active language.
        /// </summary>
        public static string Eft(string key) => TryEftRaw(key, out var val) ? val : Key(key);

        public static string Eft(string key, string fallbackRu, string fallbackEn)
        {
            if (TryEftRaw(key, out var val))
                return val;
            return IsRu ? fallbackRu : fallbackEn;
        }

        public static string TransliterateToLatin(string? text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            bool hasCyr = false;
            for (int i = 0; i < text!.Length; i++)
            {
                char c = text[i];
                if ((c >= 'А' && c <= 'я') || c == 'Ё' || c == 'ё') { hasCyr = true; break; }
            }
            if (!hasCyr) return text;

            var sb = new System.Text.StringBuilder(text.Length + 8);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                string? rep = c switch
                {
                    'А' => "A", 'а' => "a", 'Б' => "B", 'б' => "b", 'В' => "V", 'в' => "v",
                    'Г' => "G", 'г' => "g", 'Д' => "D", 'д' => "d", 'Е' => "E", 'е' => "e",
                    'Ё' => "Yo", 'ё' => "yo", 'Ж' => "Zh", 'ж' => "zh", 'З' => "Z", 'з' => "z",
                    'И' => "I", 'и' => "i", 'Й' => "Y", 'й' => "y", 'К' => "K", 'к' => "k",
                    'Л' => "L", 'л' => "l", 'М' => "M", 'м' => "m", 'Н' => "N", 'н' => "n",
                    'О' => "O", 'о' => "o", 'П' => "P", 'п' => "p", 'Р' => "R", 'р' => "r",
                    'С' => "S", 'с' => "s", 'Т' => "T", 'т' => "t", 'У' => "U", 'у' => "u",
                    'Ф' => "F", 'ф' => "f", 'Х' => "Kh", 'х' => "kh", 'Ц' => "Ts", 'ц' => "ts",
                    'Ч' => "Ch", 'ч' => "ch", 'Ш' => "Sh", 'ш' => "sh", 'Щ' => "Shch", 'щ' => "shch",
                    'Ъ' => "", 'ъ' => "", 'Ы' => "Y", 'ы' => "y", 'Ь' => "", 'ь' => "",
                    'Э' => "E", 'э' => "e", 'Ю' => "Yu", 'ю' => "yu", 'Я' => "Ya", 'я' => "ya",
                    _ => null
                };
                if (rep != null) sb.Append(rep);
                else sb.Append(c);
            }
            return sb.ToString();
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
            if (!string.IsNullOrEmpty(item.StringTemplateId) && TryEftRaw($"{item.StringTemplateId} Name", out var n))
                return n;
            if (!string.IsNullOrEmpty(item.Name) && TryEftRaw(item.Name, out var n2))
                return n2;
            return item.LocalizedName();
        }

        public static string ItemShortName(Item? item)
        {
            if (item == null) return "";
            if (!string.IsNullOrEmpty(item.StringTemplateId) && TryEftRaw($"{item.StringTemplateId} ShortName", out var n))
                return n;
            if (!string.IsNullOrEmpty(item.ShortName) && TryEftRaw(item.ShortName, out var n2))
                return n2;
            return item.LocalizedShortName();
        }

        public static string ItemDesc(Item? item)
        {
            if (item == null) return "";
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
            if (!string.IsNullOrEmpty(id))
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
            if (!string.IsNullOrEmpty(q.Template?.NameLocaleKey) && TryEftRaw(q.Template.NameLocaleKey, out var n1))
                return n1;
            if (!string.IsNullOrEmpty(q.Id) && TryEftRaw($"{q.Id} name", out var n2))
                return n2;
            if (!MatchesGameCulture && !string.IsNullOrEmpty(q.Template?.Name) && TryTranslateViaDiskLocale(q.Template.Name, out var n3))
                return n3;
            return q.Template?.Name?.Localized() ?? q.Id;
        }

        public static string QuestDesc(Quest? q)
        {
            if (q == null) return "";
            if (!string.IsNullOrEmpty(q.Template?.Description) && TryEftRaw(q.Template.Description, out var d1))
                return d1;
            if (!string.IsNullOrEmpty(q.Id) && TryEftRaw($"{q.Id} description", out var d2))
                return d2;
            if (!MatchesGameCulture && !string.IsNullOrEmpty(q.Description) && TryTranslateViaDiskLocale(q.Description, out var d3))
                return d3;
            return q.Description ?? "";
        }

        public static string LocationName(JsonType.LocationSettings.Location? loc)
        {
            if (loc == null) return "";
            if (!string.IsNullOrEmpty(loc.Id))
            {
                if (TryEftRaw(loc.Id, out var n1)) return n1;
                if (TryEftRaw($"{loc.Id} Name", out var n2)) return n2;
            }
            if (!string.IsNullOrEmpty(loc._Id) && TryEftRaw($"{loc._Id} Name", out var n3)) return n3;
            if (!string.IsNullOrEmpty(loc.Name) && TryEftRaw(loc.Name, out var n4)) return n4;
            if (string.Equals(loc.Id, "laboratory", StringComparison.OrdinalIgnoreCase))
                return TryEftRaw("Laboratory", out var lab) ? lab : (IsRu ? "Лаборатория" : "The Lab");
            return string.IsNullOrEmpty(loc.LocalizedName) ? loc.Name : loc.LocalizedName;
        }

        public static string QuestLocationName(string? locId)
        {
            if (string.IsNullOrEmpty(locId)) return "";
            if (string.Equals(locId, "any", StringComparison.OrdinalIgnoreCase))
                return IsRu ? "Любая" : "Any";
            try
            {
                var locs = CustomDragState.EftSession?.LocationSettings?.locations?.Values;
                if (locs != null)
                {
                    foreach (var l in locs)
                    {
                        if (l == null) continue;
                        if (string.Equals(l._Id, locId, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(l.Id, locId, StringComparison.OrdinalIgnoreCase))
                        {
                            string name = LocationName(l);
                            if (!string.IsNullOrEmpty(name)) return name;
                        }
                    }
                }
            }
            catch { }
            if (TryEftRaw($"{locId} Name", out var n1) && !string.IsNullOrEmpty(n1)) return n1;
            if (TryEftRaw(locId, out var n2) && !string.IsNullOrEmpty(n2)) return n2;
            return locId;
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
            if (!MatchesGameCulture && !string.IsNullOrEmpty(raw) && TryTranslateViaDiskLocale(raw, out var m3))
                return m3;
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
                if (!string.IsNullOrEmpty(cond.FormattedDescription) && TryTranslateViaDiskLocale(cond.FormattedDescription, out var tv))
                    return tv;
                if (TryFormatDynamicCondition(cond, out var dyn))
                    return dyn;
            }
            return !string.IsNullOrEmpty(cond.FormattedDescription)
                ? cond.FormattedDescription
                : Key(cond.id.ToString());
        }

        private static bool TryFormatDynamicCondition(Condition cond, out string text)
        {
            text = "";
            if (cond is ConditionHandoverItem ho && ho.target != null && ho.target.Length > 0)
            {
                var names = new List<string>();
                foreach (var tpl in ho.target)
                {
                    string n = TplName(tpl);
                    if (!string.IsNullOrEmpty(n)) names.Add(n);
                }
                if (names.Count == 0) return false;
                string itemStr = string.Join(" / ", names);
                string fir = ho.onlyFoundInRaid
                    ? (TryEftRaw("QuestCondition/HandoverItem/OnlyFoundInRaid", out var firLoc) ? firLoc : T(" найденный в рейде", " found in raid"))
                    : "";
                string dur = "";
                string durStrict = "";
                if (ho.minDurability > 0 || (ho.maxDurability > 0 && ho.maxDurability < 100))
                {
                    if (ho.minDurability == ho.maxDurability)
                        durStrict = TryEftRaw("QuestCondition/HandoverItem/DurabilityStrict", out var dsLoc)
                            ? string.Format(dsLoc, ho.minDurability)
                            : T($" (состояние {ho.minDurability}%)", $" ({ho.minDurability}% durability)");
                    else
                        dur = TryEftRaw("QuestCondition/HandoverItem/Durability", out var dLoc)
                            ? string.Format(dLoc, ho.minDurability, ho.maxDurability)
                            : T($" (состояние от {ho.minDurability}% до {ho.maxDurability}%)", $" ({ho.minDurability}% to {ho.maxDurability}% durability)");
                }
                if (TryEftRaw("QuestCondition/HandoverItem", out var hoTpl))
                {
                    text = hoTpl
                        .Replace("{onlyfoundinraid}", fir)
                        .Replace("{item}", itemStr)
                        .Replace("{durability}", dur)
                        .Replace("{durabilitystrict}", durStrict);
                    return true;
                }
                text = T($"Передать{fir} товар: \"{itemStr}\"{dur}{durStrict}", $"Hand over the{fir} item: \"{itemStr}\"{dur}{durStrict}");
                return true;
            }
            if (cond is ConditionFindItem fi && fi.target != null && fi.target.Length > 0)
            {
                var names = new List<string>();
                foreach (var tpl in fi.target)
                {
                    string n = TplName(tpl);
                    if (!string.IsNullOrEmpty(n)) names.Add(n);
                }
                if (names.Count == 0) return false;
                string itemStr = string.Join(" / ", names);
                text = fi.onlyFoundInRaid
                    ? T($"Найти в рейде: \"{itemStr}\"", $"Find in raid: \"{itemStr}\"")
                    : T($"Найти: \"{itemStr}\"", $"Find: \"{itemStr}\"");
                return true;
            }
            if (cond is ConditionCounterCreator ccc && ccc.Conditions != null)
            {
                ConditionKills? killsCond = null;
                ConditionLocation? locCond = null;
                ConditionExitName? exitCond = null;
                bool hasExitStatus = false;
                foreach (var sub in ccc.Conditions)
                {
                    if (sub is ConditionKills ck) killsCond = ck;
                    else if (sub is ConditionLocation cl) locCond = cl;
                    else if (sub is ConditionExitName ce) exitCond = ce;
                    else if (sub is ConditionExitStatus) hasExitStatus = true;
                }
                if (hasExitStatus && killsCond == null)
                {
                    string locStr = TryEftRaw("QuestCondition/SurviveOnLocation/Any", out var anyLoc) ? anyLoc : T("любой локации", "any location");
                    if (locCond?.target != null && locCond.target.Length > 0 && !string.Equals(locCond.target[0], "any", StringComparison.OrdinalIgnoreCase))
                    {
                        var lNames = new List<string>();
                        foreach (var lid in locCond.target)
                        {
                            if (TryEftRaw($"{lid} Name", out var ln) || TryEftRaw(lid, out ln))
                                lNames.Add(ln);
                        }
                        if (lNames.Count > 0) locStr = string.Join(" / ", lNames);
                    }
                    string exitStr = "";
                    if (exitCond != null && !string.IsNullOrEmpty(exitCond.exitName))
                    {
                        string exLocName = TryEftRaw(exitCond.exitName, out var exn) ? exn : exitCond.exitName;
                        exitStr = TryEftRaw("QuestCondition/SurviveOnLocation/ExitName", out var exTpl)
                            ? string.Format(exTpl, exLocName)
                            : T($", выйдя через \"{exLocName}\"", $" by extracting through the \"{exLocName}\"");
                    }
                    if (TryEftRaw("QuestCondition/SurviveOnLocation", out var survTpl))
                    {
                        text = survTpl.Replace("{location}", locStr).Replace("{exitName}", exitStr);
                        return true;
                    }
                }
                if (killsCond != null)
                {
                    string targetStr = TryEftRaw($"QuestCondition/Elimination/Kill/Target/{killsCond.target}", out var tLoc)
                        ? tLoc
                        : killsCond.target.ToString();
                    string oneSess = "";
                    string bodyPart = "";
                    if (killsCond.bodyPart != null && killsCond.bodyPart.Length > 0)
                    {
                        string bpKey = $"QuestCondition/Elimination/Kill/BodyPart/{killsCond.bodyPart[0]}";
                        string bpName = TryEftRaw(bpKey, out var bpLoc) ? bpLoc : killsCond.bodyPart[0].ToString();
                        bodyPart = TryEftRaw("QuestCondition/Elimination/Kill/BodyPart", out var bpTpl) ? string.Format(bpTpl, bpName) : $" ({bpName})";
                    }
                    string distStr = "";
                    if (killsCond.distance != null && killsCond.distance.value > 0 && TryEftRaw("QuestCondition/Elimination/Kill/Distance", out var dTpl))
                    {
                        distStr = string.Format(dTpl, "", killsCond.distance.value);
                    }
                    if (TryEftRaw("QuestCondition/Elimination/Kill", out var killTpl) && TryEftRaw("QuestCondition/Elimination", out var elimTpl))
                    {
                        string killPart = killTpl
                            .Replace("{target}", targetStr)
                            .Replace("{botrole}", "")
                            .Replace("{bodypart}", bodyPart)
                            .Replace("{distance}", distStr)
                            .Replace("{weapon}", "")
                            .Replace("{weapontype}", "")
                            .Replace("{onesession}", oneSess);
                        text = elimTpl
                            .Replace("{kill}", killPart)
                            .Replace("{zone}", "")
                            .Replace("{enemyPreset}", "")
                            .Replace("{playerPreset}", "")
                            .Replace("{resetOnSessionEnd}", "");
                        return true;
                    }
                }
            }
            return false;
        }

        public static string T(string ru, string en) => IsRu ? ru : en;
    }
}
