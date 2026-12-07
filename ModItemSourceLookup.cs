using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using EFT.InventoryLogic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FastMenu
{
    /// <summary>
    /// Фоновый сборщик и кэш соответствия «TemplateId -> Название мода» по JSON-файлам в user/mods.
    /// Не сканирует .dll-моды и ничего не запускает, пока настройка выключена.
    /// </summary>
    internal static class ModItemSourceLookup
    {
        private sealed class CachePayload
        {
            public string Fingerprint { get; set; } = "";
            public Dictionary<string, string> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        }

        private static Dictionary<string, string>? _modByTemplateId;
        private static int _loadState; // 0 = idle, 1 = loading, 2 = loaded

        private static string CacheFilePath =>
            Path.Combine(BepInEx.Paths.ConfigPath, "M&IT_ModItemSourceCache.json");

        public static void EnsureLoadedAsync()
        {
            if (FastMenuPlugin.ShowModItemSource?.Value != true) return;
            if (Interlocked.CompareExchange(ref _loadState, 1, 0) != 0) return;

            Task.Run(() =>
            {
                try
                {
                    var map = LoadOrBuildMap();
                    Volatile.Write(ref _modByTemplateId, map);
                    Volatile.Write(ref _loadState, 2);
                }
                catch (Exception ex)
                {
                    Volatile.Write(ref _loadState, 0);
                    FastMenuPlugin.Log?.LogWarning($"[M&IT] ModItemSourceLookup failed: {ex.Message}");
                }
            });
        }

        public static bool TryGetModName(Item? item, out string modName)
        {
            modName = "";
            if (FastMenuPlugin.ShowModItemSource?.Value != true) return false;
            if (item == null || string.IsNullOrEmpty(item.TemplateId)) return false;

            var map = Volatile.Read(ref _modByTemplateId);
            if (map == null)
            {
                EnsureLoadedAsync();
                return false;
            }

            return map.TryGetValue(item.TemplateId, out modName) && !string.IsNullOrEmpty(modName);
        }

        private static Dictionary<string, string> LoadOrBuildMap()
        {
            var modsRoots = FindUserModsRoots();
            if (modsRoots.Count == 0)
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string? vanillaItemsPath = FindVanillaItemsJsonPath();
            string fingerprint = ComputeFingerprint(modsRoots, vanillaItemsPath);

            var cached = TryReadCache(fingerprint);
            if (cached != null)
                return cached;

            var vanillaIds = LoadVanillaItemIds(vanillaItemsPath);
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string root in modsRoots)
            {
                string[] modDirs;
                try
                {
                    modDirs = Directory.GetDirectories(root);
                }
                catch
                {
                    continue;
                }

                foreach (string modDir in modDirs.OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    string dirName = Path.GetFileName(modDir);
                    if (ShouldSkipDirectory(dirName)) continue;

                    string modName = ReadModDisplayName(modDir, dirName);
                    ScanModDirectory(modDir, modName, vanillaIds, result);
                }
            }

            TryWriteCache(fingerprint, result);
            return result;
        }

        private static string GetGameRootPath()
        {
            return Path.GetFullPath(Path.Combine(BepInEx.Paths.PluginPath, "..", ".."));
        }

        private static List<string> FindUserModsRoots()
        {
            string gameRoot = GetGameRootPath();
            var candidates = new[]
            {
                Path.Combine(gameRoot, "SPT_Runtime", "user", "mods"),
                Path.Combine(gameRoot, "SPT", "user", "mods"),
                Path.Combine(gameRoot, "user", "mods")
            };

            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string c in candidates)
            {
                try
                {
                    string full = Path.GetFullPath(c);
                    if (seen.Add(full) && Directory.Exists(full))
                        found.Add(full);
                }
                catch { }
            }
            return found;
        }

        private static string? FindVanillaItemsJsonPath()
        {
            string gameRoot = GetGameRootPath();
            var candidates = new[]
            {
                Path.Combine(gameRoot, "SPT_Runtime", "SPT_Data", "database", "templates", "items.json"),
                Path.Combine(gameRoot, "SPT", "SPT_Data", "database", "templates", "items.json"),
                Path.Combine(gameRoot, "SPT_Data", "Server", "database", "templates", "items.json"),
                Path.Combine(gameRoot, "SPT_Data", "database", "templates", "items.json")
            };

            foreach (string p in candidates)
            {
                if (File.Exists(p)) return p;
            }
            return null;
        }

        private static string ComputeFingerprint(List<string> modsRoots, string? vanillaItemsPath)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(vanillaItemsPath))
            {
                try
                {
                    sb.Append("v:").Append(File.GetLastWriteTimeUtc(vanillaItemsPath).Ticks).Append(';');
                }
                catch { }
            }

            foreach (string root in modsRoots)
            {
                sb.Append("r:").Append(root).Append('|');
                try
                {
                    foreach (string dir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                    {
                        string name = Path.GetFileName(dir);
                        if (ShouldSkipDirectory(name)) continue;
                        sb.Append(name).Append(':').Append(Directory.GetLastWriteTimeUtc(dir).Ticks).Append(';');
                    }
                }
                catch { }
            }
            return sb.ToString();
        }

        private static Dictionary<string, string>? TryReadCache(string expectedFingerprint)
        {
            try
            {
                string path = CacheFilePath;
                if (!File.Exists(path)) return null;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                var payload = JsonConvert.DeserializeObject<CachePayload>(raw);
                if (payload == null || !string.Equals(payload.Fingerprint, expectedFingerprint, StringComparison.Ordinal))
                    return null;
                return new Dictionary<string, string>(payload.Items, StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return null;
            }
        }

        private static void TryWriteCache(string fingerprint, Dictionary<string, string> items)
        {
            try
            {
                string path = CacheFilePath;
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var payload = new CachePayload
                {
                    Fingerprint = fingerprint,
                    Items = items
                };
                File.WriteAllText(path, JsonConvert.SerializeObject(payload), Encoding.UTF8);
            }
            catch { }
        }

        private static HashSet<string> LoadVanillaItemIds(string? itemsJsonPath)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(itemsJsonPath) || !File.Exists(itemsJsonPath))
                return ids;

            try
            {
                using var sr = new StreamReader(itemsJsonPath, Encoding.UTF8);
                using var reader = new JsonTextReader(sr);
                while (reader.Read())
                {
                    if (reader.TokenType == JsonToken.PropertyName && reader.Depth == 1 && reader.Value is string key)
                    {
                        if (IsMongoId(key))
                            ids.Add(key);
                        reader.Skip();
                    }
                }
            }
            catch { }

            return ids;
        }

        private static string ReadModDisplayName(string modDir, string fallbackDirName)
        {
            try
            {
                string pkgPath = Path.Combine(modDir, "package.json");
                if (File.Exists(pkgPath))
                {
                    var obj = JObject.Parse(File.ReadAllText(pkgPath, Encoding.UTF8));
                    string? name = obj.Value<string>("name");
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        name = name.Trim();
                        int slash = name.LastIndexOf('/');
                        if (name.StartsWith("@") && slash >= 0 && slash + 1 < name.Length)
                            name = name.Substring(slash + 1);
                        return name;
                    }
                }
            }
            catch { }
            return fallbackDirName;
        }

        private static void ScanModDirectory(string modDir, string modName, HashSet<string> vanillaIds, Dictionary<string, string> output)
        {
            var stack = new Stack<string>();
            stack.Push(modDir);

            while (stack.Count > 0)
            {
                string current = stack.Pop();
                try
                {
                    foreach (string sub in Directory.GetDirectories(current))
                    {
                        if (!ShouldSkipDirectory(Path.GetFileName(sub)))
                            stack.Push(sub);
                    }
                }
                catch { }

                string[] files;
                try
                {
                    files = Directory.GetFiles(current, "*.json");
                }
                catch
                {
                    continue;
                }

                foreach (string file in files)
                {
                    string fileName = Path.GetFileName(file);
                    if (string.Equals(fileName, "package.json", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fileName, "package-lock.json", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fileName, "tsconfig.json", StringComparison.OrdinalIgnoreCase))
                        continue;

                    try
                    {
                        var fi = new FileInfo(file);
                        if (fi.Length == 0 || fi.Length > 5 * 1024 * 1024) continue;

                        string text = File.ReadAllText(file, Encoding.UTF8);
                        var token = JToken.Parse(text);
                        ExtractCreatedItemIds(token, modName, vanillaIds, output);
                    }
                    catch { }
                }
            }
        }

        private static void ExtractCreatedItemIds(JToken token, string modName, HashSet<string> vanillaIds, Dictionary<string, string> output)
        {
            if (token is JObject obj)
            {
                string? newId = GetStringIgnoreCase(obj, "newId");
                if (IsMongoId(newId) &&
                    (HasPropertyIgnoreCase(obj, "itemTplToClone") ||
                     HasPropertyIgnoreCase(obj, "overrideProperties") ||
                     HasPropertyIgnoreCase(obj, "locales")))
                {
                    if (!vanillaIds.Contains(newId!) && !output.ContainsKey(newId!))
                        output[newId!] = modName;
                }

                string? id = obj.Value<string>("_id");
                if (IsMongoId(id) &&
                    obj["_parent"] != null &&
                    obj["_props"] is JObject)
                {
                    string? type = obj.Value<string>("_type");
                    if (string.IsNullOrEmpty(type) || string.Equals(type, "Item", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!vanillaIds.Contains(id!) && !output.ContainsKey(id!))
                            output[id!] = modName;
                    }
                }

                foreach (var prop in obj.Properties())
                {
                    if (IsMongoId(prop.Name) && prop.Value is JObject valObj)
                    {
                        if (HasPropertyIgnoreCase(valObj, "itemTplToClone") &&
                            !vanillaIds.Contains(prop.Name) &&
                            !output.ContainsKey(prop.Name))
                        {
                            output[prop.Name] = modName;
                        }
                    }

                    if (prop.Value is JObject || prop.Value is JArray)
                        ExtractCreatedItemIds(prop.Value, modName, vanillaIds, output);
                }
            }
            else if (token is JArray arr)
            {
                foreach (var item in arr)
                {
                    if (item is JObject || item is JArray)
                        ExtractCreatedItemIds(item, modName, vanillaIds, output);
                }
            }
        }

        private static string? GetStringIgnoreCase(JObject obj, string name)
        {
            foreach (var p in obj.Properties())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.Type == JTokenType.String)
                    return p.Value.Value<string>();
            }
            return null;
        }

        private static bool HasPropertyIgnoreCase(JObject obj, string name)
        {
            foreach (var p in obj.Properties())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool ShouldSkipDirectory(string dirName)
        {
            return string.IsNullOrEmpty(dirName) ||
                   dirName.StartsWith(".") ||
                   string.Equals(dirName, "node_modules", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "bin", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "obj", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsMongoId(string? s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 24) return false;
            for (int i = 0; i < 24; i++)
            {
                char c = s[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return false;
            }
            return true;
        }
    }
}
