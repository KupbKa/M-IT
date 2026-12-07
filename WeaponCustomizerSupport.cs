using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FastMenu
{
    [Serializable]
    internal struct AttachmentOffsetData
    {
        public float PosX;
        public float PosY;
        public float PosZ;
        public float RotX;
        public float RotY;
        public float RotZ;

        [JsonIgnore]
        public Vector3 Position => new Vector3(PosX, PosY, PosZ);

        [JsonIgnore]
        public Vector3 Rotation => new Vector3(RotX, RotY, RotZ);

        public bool IsZero()
        {
            return Mathf.Abs(PosX) < 0.0001f && Mathf.Abs(PosY) < 0.0001f && Mathf.Abs(PosZ) < 0.0001f &&
                   Mathf.Abs(RotX) < 0.01f && Mathf.Abs(RotY) < 0.01f && Mathf.Abs(RotZ) < 0.01f;
        }
    }

    internal class CustomAttachmentOffsetApplied : MonoBehaviour
    {
        public Vector3 OrigLocalPos;
        public Quaternion OrigLocalRot;
        public bool Captured;
    }

    internal static class AttachmentOffsetStore
    {
        private static readonly string SavePath = Path.Combine(BepInEx.Paths.ConfigPath, "M&IT_WeaponOffsets.json");
        private static Dictionary<string, AttachmentOffsetData>? _offsets;

        private static Dictionary<string, AttachmentOffsetData> EnsureLoaded()
        {
            if (_offsets != null) return _offsets;
            _offsets = new Dictionary<string, AttachmentOffsetData>(StringComparer.Ordinal);
            try
            {
                if (File.Exists(SavePath))
                {
                    string json = File.ReadAllText(SavePath);
                    var loaded = JsonConvert.DeserializeObject<Dictionary<string, AttachmentOffsetData>>(json);
                    if (loaded != null)
                    {
                        foreach (var kv in loaded)
                            _offsets[kv.Key] = kv.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log?.LogWarning($"[WeaponCustomizer] Failed to load offsets: {ex.Message}");
            }
            return _offsets;
        }

        public static void Save()
        {
            try
            {
                var dict = EnsureLoaded();
                var dir = Path.GetDirectoryName(SavePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir!);
                File.WriteAllText(SavePath, JsonConvert.SerializeObject(dict, Formatting.Indented));
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log?.LogWarning($"[WeaponCustomizer] Failed to save offsets: {ex.Message}");
            }
        }

        public static string MakeKey(string weaponTplId, string slotPath, string modTplId)
            => $"{weaponTplId}|{slotPath}|{modTplId}";

        public static bool TryGetOffset(string? weaponTplId, string? slotPath, string? modTplId, out AttachmentOffsetData data)
        {
            data = default;
            if (string.IsNullOrEmpty(weaponTplId) || string.IsNullOrEmpty(slotPath) || string.IsNullOrEmpty(modTplId))
                return false;
            return EnsureLoaded().TryGetValue(MakeKey(weaponTplId!, slotPath!, modTplId!), out data);
        }

        public static void SetOffset(string weaponTplId, string slotPath, string modTplId, Vector3 pos, Vector3 rot)
        {
            var data = new AttachmentOffsetData
            {
                PosX = pos.x,
                PosY = pos.y,
                PosZ = pos.z,
                RotX = rot.x,
                RotY = rot.y,
                RotZ = rot.z
            };
            var dict = EnsureLoaded();
            string key = MakeKey(weaponTplId, slotPath, modTplId);
            if (data.IsZero())
                dict.Remove(key);
            else
                dict[key] = data;
        }

        public static void RemoveOffset(string weaponTplId, string slotPath, string modTplId)
        {
            EnsureLoaded().Remove(MakeKey(weaponTplId, slotPath, modTplId));
            Save();
        }

        public static void ClearWeaponOffsets(string? weaponTplId)
        {
            if (string.IsNullOrEmpty(weaponTplId)) return;
            var dict = EnsureLoaded();
            string prefix = weaponTplId + "|";
            var keys = dict.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            for (int i = 0; i < keys.Count; i++)
                dict.Remove(keys[i]);
            Save();
        }

        private static readonly Dictionary<string, bool> _dovetailSlotCache = new(StringComparer.Ordinal);

        private static bool IsDovetailItemOrSlot(Slot slot)
        {
            if (slot.ContainedItem != null)
            {
                string n = slot.ContainedItem.LocalizedName() ?? "";
                string sn = slot.ContainedItem.LocalizedShortName() ?? "";
                if (n.IndexOf("ласточкин хвост", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("ласточкин хвост", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("dovetail", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("dovetail", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("затыльник", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("затыльник", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("buttpad", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("buttpad", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("butt-pad", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("recoil pad", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            string parentTpl = slot.ParentItem?.StringTemplateId ?? "";
            string cacheKey = $"{parentTpl}|{slot.ID}";
            if (_dovetailSlotCache.TryGetValue(cacheKey, out bool cached))
                return cached;

            bool isDovetailSlot = false;
            if (slot.Filters != null)
            {
                for (int fi = 0; fi < slot.Filters.Length && !isDovetailSlot; fi++)
                {
                    var filter = slot.Filters[fi]?.Filter;
                    if (filter == null) continue;
                    for (int i = 0; i < filter.Length; i++)
                    {
                        string tplStr = filter[i].ToString();
                        string locName = ($"{tplStr} Name").Localized();
                        string rawLoc = tplStr.Localized();
                        if ((!string.IsNullOrEmpty(locName) &&
                             (locName.IndexOf("ласточкин хвост", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              locName.IndexOf("dovetail", StringComparison.OrdinalIgnoreCase) >= 0)) ||
                            (!string.IsNullOrEmpty(rawLoc) &&
                             (rawLoc.IndexOf("ласточкин хвост", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              rawLoc.IndexOf("dovetail", StringComparison.OrdinalIgnoreCase) >= 0)))
                        {
                            isDovetailSlot = true;
                            break;
                        }
                    }
                }
            }

            _dovetailSlotCache[cacheKey] = isDovetailSlot;
            return isDovetailSlot;
        }

        public static bool IsSlotMovable(string? slotPath, Slot? slot)
        {
            if (slot == null || string.IsNullOrEmpty(slotPath)) return false;
            if (IsDovetailItemOrSlot(slot)) return false;
            string id = slot.ID ?? "";
            int slashIdx = slotPath!.LastIndexOf('/');
            string parentPath = slashIdx > 0 ? slotPath.Substring(0, slashIdx) : "";

            // 1. Foregrips
            if (id.StartsWith("mod_foregrip", StringComparison.OrdinalIgnoreCase))
                return true;

            // 2. Flashlights / Tactical lasers
            if (id.StartsWith("mod_tactical", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("mod_flashlight", StringComparison.OrdinalIgnoreCase))
                return true;

            // 3. Optic / scope mounts
            if (id.StartsWith("mod_mount", StringComparison.OrdinalIgnoreCase))
                return true;

            // 4. Scopes/sights ONLY if NOT mounted on an optic/scope mount or another scope
            if (id.StartsWith("mod_scope", StringComparison.OrdinalIgnoreCase))
            {
                bool onMount = parentPath.IndexOf("mod_mount", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               parentPath.IndexOf("mod_scope", StringComparison.OrdinalIgnoreCase) >= 0;
                return !onMount;
            }

            // 5. Stocks ONLY if mounted on a buffer tube / stock adapter (has parent mod_stock in path)
            if (id.StartsWith("mod_stock", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrEmpty(parentPath) &&
                       parentPath.IndexOf("mod_stock", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            return false;
        }

        public static void ResetBoneToOriginal(Transform? bone)
        {
            if (bone == null) return;
            var marker = bone.GetComponent<CustomAttachmentOffsetApplied>();
            if (marker != null && marker.Captured)
            {
                bone.localPosition = marker.OrigLocalPos;
                bone.localRotation = marker.OrigLocalRot;
            }
        }

        public static void ApplySingleBoneOffset(Transform? bone, AttachmentOffsetData data)
        {
            if (bone == null) return;
            var marker = bone.GetComponent<CustomAttachmentOffsetApplied>();
            if (marker == null)
                marker = bone.gameObject.AddComponent<CustomAttachmentOffsetApplied>();
            if (!marker.Captured)
            {
                marker.OrigLocalPos = bone.localPosition;
                marker.OrigLocalRot = bone.localRotation;
                marker.Captured = true;
            }
            bone.localPosition = marker.OrigLocalPos + data.Position;
            bone.localRotation = marker.OrigLocalRot * Quaternion.Euler(data.Rotation);
        }

        public static void ApplyOffsets(GameObject? rootGo, Item? item)
        {
            if (rootGo == null) return;

            var existing = rootGo.GetComponentsInChildren<CustomAttachmentOffsetApplied>(true);
            for (int i = 0; i < existing.Length; i++)
            {
                var m = existing[i];
                if (m != null && m.Captured)
                {
                    m.transform.localPosition = m.OrigLocalPos;
                    m.transform.localRotation = m.OrigLocalRot;
                }
            }

            if (FastMenuPlugin.EnableWeaponCustomizer == null || !FastMenuPlugin.EnableWeaponCustomizer.Value)
                return;
            if (item is not Weapon weapon)
                return;

            string weaponTplId = weapon.StringTemplateId;
            if (string.IsNullOrEmpty(weaponTplId)) return;

            ApplySlotsRecursive(rootGo.transform, weapon, weaponTplId, "");
        }

        private static void ApplySlotsRecursive(Transform root, CompoundItem parentItem, string weaponTplId, string prefix)
        {
            if (parentItem.Slots == null) return;
            for (int i = 0; i < parentItem.Slots.Length; i++)
            {
                var slot = parentItem.Slots[i];
                if (slot == null || slot.ContainedItem == null) continue;
                string slotPath = string.IsNullOrEmpty(prefix) ? slot.ID : $"{prefix}/{slot.ID}";
                var mod = slot.ContainedItem;

                if (IsSlotMovable(slotPath, slot) &&
                    TryGetOffset(weaponTplId, slotPath, mod.StringTemplateId, out var offset) && !offset.IsZero())
                {
                    var bone = CustomBuildsView.FindBoneTransformBySlotPath(root, slotPath);
                    if (bone != null)
                        ApplySingleBoneOffset(bone, offset);
                }

                if (mod is CompoundItem childCi)
                    ApplySlotsRecursive(root, childCi, weaponTplId, slotPath);
            }
        }
    }

    [HarmonyPatch(typeof(ObjectsFactory))]
    internal static class ObjectsFactoryWeaponCustomizerPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ObjectsFactory.CreateItem), typeof(Item), typeof(bool))]
        private static void CreateItem_Simple_Postfix(Item item, GameObject __result)
        {
            AttachmentOffsetStore.ApplyOffsets(__result, item);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ObjectsFactory.CreateItem), typeof(Item), typeof(ECameraType), typeof(IPlayer), typeof(bool))]
        private static void CreateItem_Full_Postfix(Item item, GameObject __result)
        {
            AttachmentOffsetStore.ApplyOffsets(__result, item);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ObjectsFactory.CreateCleanLootPrefab), typeof(Item), typeof(ECameraType), typeof(IPlayer))]
        private static void CreateCleanLootPrefab_Postfix(Item item, GameObject __result)
        {
            AttachmentOffsetStore.ApplyOffsets(__result, item);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ObjectsFactory.CreateLootPrefab), typeof(Item), typeof(ECameraType), typeof(IPlayer))]
        private static void CreateLootPrefab_Postfix(Item item, GameObject __result)
        {
            AttachmentOffsetStore.ApplyOffsets(__result, item);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ObjectsFactory.CreateItemUsablePrefab), typeof(Item), typeof(IPlayer))]
        private static void CreateItemUsablePrefab_Postfix(Item item, GameObject __result)
        {
            AttachmentOffsetStore.ApplyOffsets(__result, item);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ObjectsFactory.CreateCleanLootPrefabAsync), typeof(Item), typeof(IPlayer))]
        private static void CreateCleanLootPrefabAsync_Postfix(Item item, ref Task<GameObject> __result)
        {
            if (__result == null || item is not Weapon) return;
            var capturedItem = item;
            var scheduler = SynchronizationContext.Current != null
                ? TaskScheduler.FromCurrentSynchronizationContext()
                : TaskScheduler.Default;
            __result = __result.ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    AttachmentOffsetStore.ApplyOffsets(t.Result, capturedItem);
                return t.Result!;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, scheduler);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ObjectsFactory.CreateItemUsablePrefabAsync), typeof(Item), typeof(IPlayer))]
        private static void CreateItemUsablePrefabAsync_Postfix(Item item, ref Task<GameObject> __result)
        {
            if (__result == null || item is not Weapon) return;
            var capturedItem = item;
            var scheduler = SynchronizationContext.Current != null
                ? TaskScheduler.FromCurrentSynchronizationContext()
                : TaskScheduler.Default;
            __result = __result.ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    AttachmentOffsetStore.ApplyOffsets(t.Result, capturedItem);
                return t.Result!;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, scheduler);
        }
    }

    internal class WeaponModOffsetDotHandler : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        public Weapon? Weapon;
        public string SlotPath = "";
        public Item? ModItem;
        public Transform? Bone;
        public Transform? WeaponRoot;
        public Camera? Cam;
        public Action<string>? OnStatusText;
        public Action? OnCommitAndRefreshIcon;
        public bool IsDragging { get; private set; }

        public void OnPointerDown(PointerEventData eventData) { }

        private static bool IsCtrlHeld() =>
            Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && IsCtrlHeld())
                IsDragging = true;
        }

        private Vector3 GetBarrelWorldDirection()
        {
            if (WeaponRoot != null)
            {
                var front = CustomBuildsView.FindBoneTransformBySlotPath(WeaponRoot, "mod_muzzle")
                         ?? CustomBuildsView.FindBoneTransformBySlotPath(WeaponRoot, "fireport")
                         ?? CustomBuildsView.FindBoneTransformBySlotPath(WeaponRoot, "mod_barrel");
                var rear = CustomBuildsView.FindBoneTransformBySlotPath(WeaponRoot, "mod_stock")
                        ?? CustomBuildsView.FindBoneTransformBySlotPath(WeaponRoot, "mod_pistol_grip")
                        ?? CustomBuildsView.FindBoneTransformBySlotPath(WeaponRoot, "mod_reciever");
                if (front != null && rear != null)
                {
                    Vector3 dir = front.position - rear.position;
                    if (dir.sqrMagnitude > 0.0001f)
                        return dir.normalized;
                }
                return WeaponRoot.right;
            }
            return Cam != null ? Cam.transform.right : Vector3.right;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsDragging || !IsCtrlHeld() || Weapon == null || ModItem == null || Bone == null || Cam == null)
                return;

            AttachmentOffsetStore.TryGetOffset(Weapon.StringTemplateId, SlotPath, ModItem.StringTemplateId, out var cur);
            Vector3 pos = cur.Position;

            Vector3 barrelWorldDir = GetBarrelWorldDirection();
            Vector2 scr0 = Cam.WorldToScreenPoint(Bone.position);
            Vector2 scr1 = Cam.WorldToScreenPoint(Bone.position + barrelWorldDir * 0.1f);
            Vector2 scrAxis = scr1 - scr0;
            if (scrAxis.sqrMagnitude < 0.001f) return;

            float signedPx = Vector2.Dot(eventData.delta, scrAxis.normalized);
            Vector3 worldDelta = barrelWorldDir * (signedPx * 0.00045f);
            Vector3 localDelta = Bone.parent != null
                ? Bone.parent.InverseTransformDirection(worldDelta)
                : worldDelta;
            pos += localDelta;

            AttachmentOffsetStore.SetOffset(Weapon.StringTemplateId, SlotPath, ModItem.StringTemplateId, pos, Vector3.zero);
            AttachmentOffsetStore.ApplySingleBoneOffset(Bone, new AttachmentOffsetData
            {
                PosX = pos.x,
                PosY = pos.y,
                PosZ = pos.z,
                RotX = 0f,
                RotY = 0f,
                RotZ = 0f
            });
            OnStatusText?.Invoke($"{Loc.ItemShortName(ModItem)}  [{pos.x:F3}, {pos.y:F3}, {pos.z:F3}]");
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!IsDragging) return;
            IsDragging = false;
            AttachmentOffsetStore.Save();
            OnCommitAndRefreshIcon?.Invoke();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right && Weapon != null && ModItem != null)
            {
                AttachmentOffsetStore.RemoveOffset(Weapon.StringTemplateId, SlotPath, ModItem.StringTemplateId);
                AttachmentOffsetStore.ResetBoneToOriginal(Bone);
                OnStatusText?.Invoke(Loc.T("Смещение сброшено", "Offset reset") + $": {Loc.ItemShortName(ModItem)}");
                OnCommitAndRefreshIcon?.Invoke();
            }
        }
    }
}
