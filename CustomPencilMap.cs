using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal enum MapLootCategory
    {
        Other = 0,
        Medical = 1,
        Provisions = 2,
        AmmoWeapon = 3,
        Keys = 4,
        Valuables = 5
    }

    internal sealed class MapVisitedCell
    {
        public int Gx;
        public int Gz;
        public float Y;
    }

    internal sealed class MapTrailPoint
    {
        public float X;
        public float Y;
        public float Z;
    }

    internal sealed class MapContainerPin
    {
        public string Id = "";
        public string Name = "";
        public string TemplateId = "";
        public float X;
        public float Y;
        public float Z;
        public bool Uncertain;
    }

    internal sealed class MapLootPin
    {
        public string SpotKey = "";
        public string Label = "";
        public string TemplateId = "";
        public MapLootCategory Category;
        public float X;
        public float Y;
        public float Z;
        public bool Uncertain;
    }

    internal sealed class MapDoorPin
    {
        public string Id = "";
        public string KeyId = "";
        public string KeyName = "";
        public float X;
        public float Y;
        public float Z;
        public bool CurrentlyUnlocked;
    }

    internal sealed class PencilMapData
    {
        public string ProfileId = "";
        public string LocationId = "";
        public List<MapVisitedCell> VisitedCells = new();
        public List<MapTrailPoint> Trail = new();
        public Dictionary<string, MapContainerPin> Containers = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, MapLootPin> FloorLoot = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, MapDoorPin> LockedDoors = new(StringComparer.OrdinalIgnoreCase);
    }

    internal static class PencilMapStore
    {
        public const float CellSizeMeters = 2.5f;
        private static readonly Dictionary<string, PencilMapData> _cache = new(StringComparer.OrdinalIgnoreCase);

        public static string NormalizeLocationId(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return "unknown";
            if (raw.Equals("factory4_day", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("factory4_night", StringComparison.OrdinalIgnoreCase))
                return "factory4";
            if (raw.Equals("Sandbox_high", StringComparison.OrdinalIgnoreCase))
                return "Sandbox";
            return raw;
        }

        public static string GetMapDisplayName(string locId)
        {
            return NormalizeLocationId(locId) switch
            {
                "bigmap" => Loc.Eft("bigmap"),
                "factory4" => Loc.Eft("Factory"),
                "Woods" => Loc.Eft("Woods"),
                "Shoreline" => Loc.Eft("Shoreline"),
                "Interchange" => Loc.Eft("Interchange"),
                "RezervBase" => Loc.Eft("RezervBase"),
                "Lighthouse" => Loc.Eft("Lighthouse"),
                "TarkovStreets" => Loc.Eft("TarkovStreets"),
                "laboratory" => Loc.Eft("Laboratory"),
                "Sandbox" => Loc.Eft("Sandbox"),
                _ => locId
            };
        }

        private static string MapsDir => Path.Combine(BepInEx.Paths.ConfigPath, "M&IT_Maps");

        private static string Sanitize(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                s = s.Replace(c, '_');
            return s;
        }

        private static string GetFilePath(string profileId, string locationId)
        {
            string normLoc = NormalizeLocationId(locationId);
            return Path.Combine(MapsDir, $"{Sanitize(profileId)}_{Sanitize(normLoc)}.json");
        }

        public static PencilMapData Load(string profileId, string locationId)
        {
            if (string.IsNullOrEmpty(profileId)) profileId = "default";
            string normLoc = NormalizeLocationId(locationId);
            string cacheKey = $"{profileId}::{normLoc}";
            if (_cache.TryGetValue(cacheKey, out var cached))
                return cached;

            string path = GetFilePath(profileId, normLoc);
            PencilMapData? data = null;
            if (File.Exists(path))
            {
                try
                {
                    data = JsonConvert.DeserializeObject<PencilMapData>(File.ReadAllText(path));
                }
                catch (Exception ex)
                {
                    FastMenuPlugin.Log.LogWarning($"[PencilMap] Load failed ({path}): {ex.Message}");
                }
            }

            if (data == null)
            {
                data = new PencilMapData
                {
                    ProfileId = profileId,
                    LocationId = normLoc
                };
            }
            data.ProfileId = profileId;
            data.LocationId = normLoc;
            data.VisitedCells ??= new();
            data.Trail ??= new();
            data.Containers ??= new(StringComparer.OrdinalIgnoreCase);
            data.FloorLoot ??= new(StringComparer.OrdinalIgnoreCase);
            data.LockedDoors ??= new(StringComparer.OrdinalIgnoreCase);

            _cache[cacheKey] = data;
            return data;
        }

        public static void Save(PencilMapData? data)
        {
            if (data == null || string.IsNullOrEmpty(data.ProfileId) || string.IsNullOrEmpty(data.LocationId)) return;
            try
            {
                Directory.CreateDirectory(MapsDir);
                string path = GetFilePath(data.ProfileId, data.LocationId);
                File.WriteAllText(path, JsonConvert.SerializeObject(data, Formatting.None));
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[PencilMap] Save failed: {ex.Message}");
            }
        }

        public static List<string> GetSavedLocationsForProfile(string profileId)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(profileId)) return result;
            try
            {
                if (!Directory.Exists(MapsDir)) return result;
                string prefix = Sanitize(profileId) + "_";
                foreach (var file in Directory.GetFiles(MapsDir, $"{prefix}*.json"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (name.Length > prefix.Length)
                        result.Add(name.Substring(prefix.Length));
                }
            }
            catch { }
            return result;
        }

        public static long CellKey(int gx, int gz) => ((long)gx << 32) ^ (uint)gz;
        public static int ToCell(float coord) => Mathf.FloorToInt(coord / CellSizeMeters);
    }

    internal static class PencilMapTracker
    {
        private static PencilMapData? _activeData;
        private static readonly HashSet<long> _visitedSet = new();
        private static readonly HashSet<string> _playerTouchedItemIds = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _seenContainersThisRaid = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _seenLootSpotsThisRaid = new(StringComparer.OrdinalIgnoreCase);

        private static GameWorld? _cachedWorld;
        private static LootableContainer[]? _cachedContainers;
        private static Door[]? _cachedDoors;

        private static float _nextMoveSampleAt;
        private static float _nextObjScanAt;
        private static float _nextAutoSaveAt;
        private static Vector3 _lastTrailPos;
        private static bool _hasTrailPos;
        private static bool _dirty;

        public static PencilMapData? ActiveData => _activeData;
        public static int Version { get; private set; }

        public static void MarkPlayerDroppedItem(Item? item)
        {
            if (item == null) return;
            _playerTouchedItemIds.Add(item.Id);
            if (item is CompoundItem ci)
            {
                foreach (var sub in ci.GetAllItems())
                {
                    if (sub != null) _playerTouchedItemIds.Add(sub.Id);
                }
            }
        }

        public static bool IsPlayerDroppedItem(Item? item) =>
            item != null && _playerTouchedItemIds.Contains(item.Id);

        public static void ResetForNewRaid()
        {
            SaveIfDirty();
            InRaidInventoryHUD.ClearRevealedFloorItems();
            _activeData = null;
            _visitedSet.Clear();
            _playerTouchedItemIds.Clear();
            _seenContainersThisRaid.Clear();
            _seenLootSpotsThisRaid.Clear();
            _cachedWorld = null;
            _cachedContainers = null;
            _cachedDoors = null;
            _hasTrailPos = false;
            _dirty = false;
        }

        public static void SaveIfDirty()
        {
            if (_dirty && _activeData != null)
            {
                PencilMapStore.Save(_activeData);
                _dirty = false;
            }
        }

        private static void EnsureSessionInitialized(GameWorld gw, Player mp)
        {
            if (_cachedWorld == gw && _activeData != null) return;

            SaveIfDirty();
            _cachedWorld = gw;
            _visitedSet.Clear();
            _seenContainersThisRaid.Clear();
            _seenLootSpotsThisRaid.Clear();
            _hasTrailPos = false;

            string profileId = mp.Profile?.Id ?? CustomDragState.EftSession?.Profile?.Id ?? "default";
            string locId = gw.LocationId;
            if (string.IsNullOrEmpty(locId))
                locId = PlayerPrefs.GetString("FastMenu_LastLocationId", "bigmap");

            _activeData = PencilMapStore.Load(profileId, locId);
            foreach (var c in _activeData.VisitedCells)
                _visitedSet.Add(PencilMapStore.CellKey(c.Gx, c.Gz));

            _cachedContainers = UnityEngine.Object.FindObjectsOfType<LootableContainer>();
            _cachedDoors = UnityEngine.Object.FindObjectsOfType<Door>();

            // Snapshot player's starting inventory IDs so items dropped later are never marked as world floor loot
            var inv = mp.InventoryController?.Inventory;
            if (inv?.Equipment != null)
            {
                foreach (var it in inv.Equipment.GetAllItems())
                {
                    if (it != null) _playerTouchedItemIds.Add(it.Id);
                }
            }

            _nextMoveSampleAt = 0f;
            _nextObjScanAt = 0f;
            _nextAutoSaveAt = Time.unscaledTime + 25f;
            Version++;
        }

        public static void Tick(GameWorld? gw, Player? mp)
        {
            if (!FastMenuPlugin.EnablePencilMap.Value) return;
            if (gw == null || mp == null || !CustomDragState.IsActuallyInRaid) return;
            EnsureSessionInitialized(gw, mp);
            if (_activeData == null) return;

            float now = Time.unscaledTime;
            Vector3 pos = mp.Position;

            if (now >= _nextMoveSampleAt)
            {
                _nextMoveSampleAt = now + 0.35f;
                RevealRadius(pos, 2);

                if (!_hasTrailPos || Vector3.Distance(_lastTrailPos, pos) >= 4.0f)
                {
                    _lastTrailPos = pos;
                    _hasTrailPos = true;
                    _activeData.Trail.Add(new MapTrailPoint { X = pos.x, Y = pos.y, Z = pos.z });
                    if (_activeData.Trail.Count > 2400)
                        _activeData.Trail.RemoveRange(0, _activeData.Trail.Count - 2400);
                    _dirty = true;
                    Version++;
                }
            }

            if (now >= _nextObjScanAt)
            {
                _nextObjScanAt = now + 1.25f;
                ScanNearbyContainers(pos);
                ScanNearbyDoors(pos);
                ScanNearbyFloorLoot(gw, mp, pos);
            }

            if (now >= _nextAutoSaveAt)
            {
                _nextAutoSaveAt = now + 30f;
                SaveIfDirty();
            }
        }

        private static void RevealRadius(Vector3 pos, int cellRadius)
        {
            if (_activeData == null) return;
            int cx = PencilMapStore.ToCell(pos.x);
            int cz = PencilMapStore.ToCell(pos.z);
            bool addedAny = false;
            for (int dx = -cellRadius; dx <= cellRadius; dx++)
            {
                for (int dz = -cellRadius; dz <= cellRadius; dz++)
                {
                    if (dx * dx + dz * dz > cellRadius * cellRadius + 1) continue;
                    int gx = cx + dx;
                    int gz = cz + dz;
                    long key = PencilMapStore.CellKey(gx, gz);
                    if (_visitedSet.Add(key))
                    {
                        _activeData.VisitedCells.Add(new MapVisitedCell { Gx = gx, Gz = gz, Y = pos.y });
                        addedAny = true;
                    }
                }
            }
            if (addedAny)
            {
                _dirty = true;
                Version++;
            }
        }

        private static string ResolveTemplateName(string? tplId, string fallback)
        {
            if (string.IsNullOrEmpty(tplId)) return fallback;
            string locName = Loc.Eft($"{tplId} ShortName", "", "");
            if (string.IsNullOrEmpty(locName) || locName.Contains("ShortName"))
                locName = Loc.Eft($"{tplId} Name", "", "");
            if (string.IsNullOrEmpty(locName) || locName.Contains(" Name"))
                return fallback;
            return locName;
        }

        private static void ScanNearbyContainers(Vector3 pos)
        {
            if (_activeData == null || _cachedContainers == null) return;
            bool changed = false;

            foreach (var c in _cachedContainers)
            {
                if (c == null || !c.gameObject.activeInHierarchy || !c.enabled) continue;
                Vector3 cp = c.transform.position;
                if (Mathf.Abs(cp.y - pos.y) > 4.2f) continue;
                float dx = cp.x - pos.x;
                float dz = cp.z - pos.z;
                if (dx * dx + dz * dz > 14f * 14f) continue;

                string cid = !string.IsNullOrEmpty(c.Id) ? c.Id : $"c_{Mathf.RoundToInt(cp.x)}_{Mathf.RoundToInt(cp.z)}";
                _seenContainersThisRaid.Add(cid);

                string cname = ResolveTemplateName(c.Template, !string.IsNullOrEmpty(c.name) ? c.name : Loc.T("Контейнер", "Container"));
                if (_activeData.Containers.TryGetValue(cid, out var existing))
                {
                    if (existing.Uncertain)
                    {
                        existing.Uncertain = false;
                        changed = true;
                    }
                }
                else
                {
                    _activeData.Containers[cid] = new MapContainerPin
                    {
                        Id = cid,
                        Name = cname,
                        TemplateId = c.Template ?? "",
                        X = cp.x,
                        Y = cp.y,
                        Z = cp.z,
                        Uncertain = false
                    };
                    changed = true;
                }
            }

            // Revisit check: previously remembered containers nearby that are NOT present in this raid become Uncertain (?)
            foreach (var kv in _activeData.Containers)
            {
                var pin = kv.Value;
                if (pin == null || pin.Uncertain || _seenContainersThisRaid.Contains(pin.Id)) continue;
                if (Mathf.Abs(pin.Y - pos.y) > 3.5f) continue;
                float dx = pin.X - pos.x;
                float dz = pin.Z - pos.z;
                if (dx * dx + dz * dz <= 10.5f * 10.5f)
                {
                    pin.Uncertain = true;
                    changed = true;
                }
            }

            if (changed)
            {
                _dirty = true;
                Version++;
            }
        }

        private static void ScanNearbyDoors(Vector3 pos)
        {
            if (_activeData == null || _cachedDoors == null) return;
            bool changed = false;

            foreach (var d in _cachedDoors)
            {
                if (d == null || !d.gameObject.activeInHierarchy) continue;
                if (string.IsNullOrEmpty(d.KeyId)) continue;
                bool isLocked = d.DoorState == EDoorState.Locked;
                if (!isLocked && !_activeData.LockedDoors.ContainsKey(d.Id ?? "")) continue;

                Vector3 dp = d.transform.position;
                if (Mathf.Abs(dp.y - pos.y) > 4.2f) continue;
                float dx = dp.x - pos.x;
                float dz = dp.z - pos.z;
                if (dx * dx + dz * dz > 14f * 14f) continue;

                string did = !string.IsNullOrEmpty(d.Id) ? d.Id : $"d_{Mathf.RoundToInt(dp.x)}_{Mathf.RoundToInt(dp.z)}";
                string keyName = ResolveTemplateName(d.KeyId, d.KeyId);

                if (_activeData.LockedDoors.TryGetValue(did, out var existing))
                {
                    if (existing.CurrentlyUnlocked != !isLocked)
                    {
                        existing.CurrentlyUnlocked = !isLocked;
                        changed = true;
                    }
                }
                else if (isLocked)
                {
                    _activeData.LockedDoors[did] = new MapDoorPin
                    {
                        Id = did,
                        KeyId = d.KeyId,
                        KeyName = keyName,
                        X = dp.x,
                        Y = dp.y,
                        Z = dp.z,
                        CurrentlyUnlocked = false
                    };
                    changed = true;
                }
            }

            if (changed)
            {
                _dirty = true;
                Version++;
            }
        }

        private static MapLootCategory ClassifyLoot(Item item)
        {
            if (item is Meds) return MapLootCategory.Medical;
            if (item is FoodDrink) return MapLootCategory.Provisions;
            if (item.GetItemComponent<KeyComponent>() != null || item.GetItemComponent<KeycardComponent>() != null) return MapLootCategory.Keys;
            if (item is Weapon || item is Ammo || item is Magazine || item is Mod) return MapLootCategory.AmmoWeapon;
            if (item is BarterItem) return MapLootCategory.Valuables;
            return MapLootCategory.Other;
        }

        private static void ScanNearbyFloorLoot(GameWorld gw, Player mp, Vector3 pos)
        {
            if (_activeData == null || gw.LootItems == null) return;
            bool changed = false;

            for (int i = 0; i < gw.LootItems.Count; i++)
            {
                var li = gw.LootItems.GetByIndex(i);
                if (li == null || !li.gameObject.activeInHierarchy || li.Item == null) continue;
                if (li is Corpse || li.Item is InventoryEquipment) continue;
                // Exclude any item that belonged to a player/bot or was dropped by the player
                if (li.LastOwner != null || _playerTouchedItemIds.Contains(li.Item.Id)) continue;

                Vector3 lp = li.transform.position;
                if (Mathf.Abs(lp.y - pos.y) > 3.5f) continue;
                float dx = lp.x - pos.x;
                float dz = lp.z - pos.z;
                if (dx * dx + dz * dz > 11f * 11f) continue;

                string spotKey = $"l_{Mathf.RoundToInt(lp.x / 1.5f)}_{Mathf.RoundToInt(lp.y / 2f)}_{Mathf.RoundToInt(lp.z / 1.5f)}";
                _seenLootSpotsThisRaid.Add(spotKey);

                string label = Loc.ItemShortName(li.Item);
                var cat = ClassifyLoot(li.Item);

                if (_activeData.FloorLoot.TryGetValue(spotKey, out var existing))
                {
                    if (existing.Uncertain || existing.TemplateId != li.Item.StringTemplateId)
                    {
                        existing.Uncertain = false;
                        existing.Label = label;
                        existing.TemplateId = li.Item.StringTemplateId;
                        existing.Category = cat;
                        changed = true;
                    }
                }
                else
                {
                    _activeData.FloorLoot[spotKey] = new MapLootPin
                    {
                        SpotKey = spotKey,
                        Label = label,
                        TemplateId = li.Item.StringTemplateId,
                        Category = cat,
                        X = lp.x,
                        Y = lp.y,
                        Z = lp.z,
                        Uncertain = false
                    };
                    changed = true;
                }
            }

            // Revisit check for floor loot spots
            foreach (var kv in _activeData.FloorLoot)
            {
                var pin = kv.Value;
                if (pin == null || pin.Uncertain || _seenLootSpotsThisRaid.Contains(pin.SpotKey)) continue;
                if (Mathf.Abs(pin.Y - pos.y) > 3.0f) continue;
                float dx = pin.X - pos.x;
                float dz = pin.Z - pos.z;
                if (dx * dx + dz * dz <= 7.5f * 7.5f)
                {
                    pin.Uncertain = true;
                    changed = true;
                }
            }

            if (changed)
            {
                _dirty = true;
                Version++;
            }
        }
    }

    [HarmonyPatch(typeof(InventoryController), nameof(InventoryController.ThrowItem))]
    internal static class PencilMapThrowItemTrackPatch
    {
        private static void Prefix(InventoryController __instance, Item item)
        {
            if (CustomDragState.IsActuallyInRaid && item != null)
                PencilMapTracker.MarkPlayerDroppedItem(item);
        }
    }
}
