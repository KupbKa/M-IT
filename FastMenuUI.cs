using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EFT;
using EFT.HealthSystem;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using JsonType;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal class FastMenuUI : MonoBehaviour
    {
        private static FastMenuUI? _instance;
        public static readonly List<string> RaidHistory = new();
        private GameObject? _toastGo;
        private TextMeshProUGUI? _toastText;
        private float _toastHideAt;

        public static void ShowBottomRightToast(string message)
        {
            var ui = EnsureInstance();
            if (ui._toastGo == null)
            {
                ui._toastGo = CreatePanel("BottomRightToast", ui.transform,
                    new Vector2(0.73f, 0.088f), new Vector2(0.99f, 0.145f),
                    new Color(0.28f, 0.06f, 0.06f, 0.96f), new Color(0.90f, 0.25f, 0.25f, 1f));
                ui._toastText = ui.CreateText(ui._toastGo.transform, message, 13.5f,
                    new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f),
                    TextAlignmentOptions.Center, new Color(1f, 0.85f, 0.85f, 1f));
                ui._toastGo.GetComponent<Image>().raycastTarget = false;
            }
            if (ui._toastText != null) ui._toastText.text = message;
            ui._toastGo.transform.SetAsLastSibling();
            ui._toastGo.SetActive(true);
            ui._toastHideAt = Time.unscaledTime + 4.5f;
        }

        internal sealed class PostRaidStatEntry
        {
            public string DateStr = "";
            public string MapName = "";
            public string StatusText = "";
            public string StatusColorHex = "#E0C060";
            public string DurationStr = "";
            public string KilledByText = "";
            public long Kills;
            public long Headshots;
            public long PmcKills;
            public long ScavKills;
            public long BossKills;
            public long Damage;
            public long DamageArmor;
            public long ShotsFired;
            public long Hits;
            public long BloodLoss;
            public long BodyPartsLost;
            public long HealthGained;
            public long Fractures;
            public long Contusions;
            public long Dehydrations;
            public long Exhaustions;
            public long Drinks;
            public long Food;
            public long Meds;
            public long Pedometer;
            public long Looted;
            public long BodiesSearched;
            public long SafesSearched;
            public long RoublesFound;
            public long Exp;
            public long ExpKill;
            public long ExpLoot;
            public long ExpHeal;
            public long ExpExit;
            public long ExpExplore;
            public float SessionMult = 1f;
            public int ProfileLevel = 1;
            public long ProfileExpTotal;
            public long LongestShot;
            public float AvgKillDistance;
            public long KillStreak;
            public List<string> VictimLines = new();
        }

        public static readonly List<PostRaidStatEntry> PostRaidStats = LoadPostRaidStats();

        private static List<PostRaidStatEntry> LoadPostRaidStats()
        {
            var list = new List<PostRaidStatEntry>();
            try
            {
                string raw = PlayerPrefs.GetString("FastMenu_Last5Raids_v2", "");
                if (string.IsNullOrEmpty(raw)) return list;
                foreach (var line in raw.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = line.Split('|');
                    if (p.Length < 30) continue;
                    static long L(string s) => long.TryParse(s, out var v) ? v : 0;
                    var vLines = string.IsNullOrEmpty(p[29])
                        ? new List<string>()
                        : p[29].Split(new[] { ";;" }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    list.Add(new PostRaidStatEntry
                    {
                        DateStr = p[0], MapName = p[1], StatusText = p[2], StatusColorHex = p[3], DurationStr = p[4],
                        KilledByText = p[5],
                        Kills = L(p[6]), Headshots = L(p[7]), PmcKills = L(p[8]), ScavKills = L(p[9]), BossKills = L(p[10]),
                        Damage = L(p[11]), DamageArmor = L(p[12]), ShotsFired = L(p[13]), Hits = L(p[14]),
                        BloodLoss = L(p[15]), BodyPartsLost = L(p[16]), HealthGained = L(p[17]), Fractures = L(p[18]),
                        Contusions = L(p[19]), Dehydrations = L(p[20]), Exhaustions = L(p[21]), Drinks = L(p[22]),
                        Food = L(p[23]), Meds = L(p[24]), Pedometer = L(p[25]), Looted = L(p[26]),
                        BodiesSearched = L(p[27]), SafesSearched = L(p[28]),
                        RoublesFound = p.Length > 30 ? L(p[30]) : 0,
                        Exp = p.Length > 31 ? L(p[31]) : 0,
                        ExpKill = p.Length > 32 ? L(p[32]) : 0,
                        ExpLoot = p.Length > 33 ? L(p[33]) : 0,
                        ExpHeal = p.Length > 34 ? L(p[34]) : 0,
                        ExpExit = p.Length > 35 ? L(p[35]) : 0,
                        ExpExplore = p.Length > 36 ? L(p[36]) : 0,
                        SessionMult = p.Length > 37 && float.TryParse(p[37], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sm) ? sm : 1f,
                        ProfileLevel = p.Length > 38 && int.TryParse(p[38], out var plv) ? Math.Max(1, plv) : 1,
                        ProfileExpTotal = p.Length > 39 ? L(p[39]) : 0,
                        LongestShot = p.Length > 40 ? L(p[40]) : 0,
                        AvgKillDistance = p.Length > 41 && float.TryParse(p[41], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var akd) ? akd : 0f,
                        KillStreak = p.Length > 42 ? L(p[42]) : 0,
                        VictimLines = vLines
                    });
                }
            }
            catch { }
            if (list.Count > 5) list.RemoveRange(5, list.Count - 5);
            return list;
        }

        private static void SavePostRaidStats()
        {
            try
            {
                static string Clean(string s) => (s ?? "").Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ');
                var lines = PostRaidStats.Take(5).Select(x => string.Join("|", new[]
                {
                    Clean(x.DateStr), Clean(x.MapName), Clean(x.StatusText), x.StatusColorHex, x.DurationStr,
                    Clean(x.KilledByText),
                    x.Kills.ToString(), x.Headshots.ToString(), x.PmcKills.ToString(), x.ScavKills.ToString(), x.BossKills.ToString(),
                    x.Damage.ToString(), x.DamageArmor.ToString(), x.ShotsFired.ToString(), x.Hits.ToString(),
                    x.BloodLoss.ToString(), x.BodyPartsLost.ToString(), x.HealthGained.ToString(), x.Fractures.ToString(),
                    x.Contusions.ToString(), x.Dehydrations.ToString(), x.Exhaustions.ToString(), x.Drinks.ToString(),
                    x.Food.ToString(), x.Meds.ToString(), x.Pedometer.ToString(), x.Looted.ToString(),
                    x.BodiesSearched.ToString(), x.SafesSearched.ToString(),
                    string.Join(";;", x.VictimLines.Select(Clean)),
                    x.RoublesFound.ToString(), x.Exp.ToString(), x.ExpKill.ToString(), x.ExpLoot.ToString(), x.ExpHeal.ToString(), x.ExpExit.ToString(),
                    x.ExpExplore.ToString(), x.SessionMult.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                    x.ProfileLevel.ToString(), x.ProfileExpTotal.ToString(),
                    x.LongestShot.ToString(), x.AvgKillDistance.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture),
                    x.KillStreak.ToString()
                }));
                PlayerPrefs.SetString("FastMenu_Last5Raids_v2", string.Join("\n", lines));
                PlayerPrefs.Save();
            }
            catch { }
        }

        public static void RecordRaidResult(JsonType.LocationSettings.Location? location, ExitStatus status, TimeSpan duration, Profile? raidProfile = null)
        {
            string locName = location != null ? Loc.LocationName(location) : Loc.Eft("Unknown");
            var (stLabel, stHex) = status switch
            {
                ExitStatus.Survived => (Loc.Eft("Survived").ToUpperInvariant(), "#7CC850"),
                ExitStatus.Killed => (Loc.Eft("Killed in Action").ToUpperInvariant(), "#E05050"),
                ExitStatus.Left => (Loc.Eft("Left the Action").ToUpperInvariant(), "#E0B848"),
                ExitStatus.Runner => (Loc.Eft("Ran Through").ToUpperInvariant(), "#E0B848"),
                ExitStatus.MissingInAction => (Loc.Eft("Missing in Action", "ПРОПАЛ БЕЗ ВЕСТИ", "MISSING IN ACTION").ToUpperInvariant(), "#E05050"),
                ExitStatus.Transit => (Loc.T("ПЕРЕХОД", "TRANSIT"), "#7CC850"),
                _ => (status.ToString(), "#E0C060")
            };
            RaidHistory.Insert(0, $"[{DateTime.Now:HH:mm}]  {locName}  |  <color={stHex}>{stLabel}</color>  |  {Loc.Eft("TIMESTAMP")}: {duration:mm\\:ss}");
            if (RaidHistory.Count > 5) RaidHistory.RemoveRange(5, RaidHistory.Count - 5);

            var stats = raidProfile?.EftStats;
            var counters = stats?.SessionCounters;
            long expKill = CustomCharacterSubViews.GetSessionCounter(counters, "ExpKill");
            long expLoot = CustomCharacterSubViews.GetSessionCounter(counters, "ExpLooting");
            long expHeal = CustomCharacterSubViews.GetSessionCounter(counters, "ExpHeal");
            long expExit = CustomCharacterSubViews.GetSessionCounter(counters, "ExpExitStatus");
            long expTrigger = CustomCharacterSubViews.GetSessionCounter(counters, "ExpTrigger")
                            + CustomCharacterSubViews.GetSessionCounter(counters, "ExpExamine")
                            + CustomCharacterSubViews.GetSessionCounter(counters, "ExpDoorUnlocked")
                            + CustomCharacterSubViews.GetSessionCounter(counters, "ExpDoorBreached");
            double mult = stats != null && stats.SessionExperienceMult > 0f ? stats.SessionExperienceMult : 1.0;
            long baseExpSum = expKill + expLoot + expHeal + expExit + expTrigger;
            long totalExp = stats != null && stats.TotalSessionExperience > 0
                ? stats.TotalSessionExperience
                : (long)Math.Round(baseExpSum * mult);

            string killedBy = "";
            if (status == ExitStatus.Killed && stats?.Aggressor != null && !string.IsNullOrEmpty(stats.Aggressor.Name))
            {
                string wp = !string.IsNullOrEmpty(stats.Aggressor.WeaponName) ? $" ({stats.Aggressor.WeaponName.Localized()})" : "";
                string hitPart = stats.Aggressor.ColliderType switch
                {
                    EBodyPartColliderType.HeadCommon => Loc.Eft("Head"),
                    EBodyPartColliderType.ParietalHead => Loc.T("Голова (темя)", "Head (top)"),
                    EBodyPartColliderType.Eyes => Loc.T("Голова (глаза)", "Head (eyes)"),
                    EBodyPartColliderType.Ears => Loc.T("Голова (уши)", "Head (ears)"),
                    EBodyPartColliderType.Jaw => Loc.T("Голова (челюсть)", "Head (jaw)"),
                    EBodyPartColliderType.NeckFront or EBodyPartColliderType.NeckBack => Loc.Eft("neckfront"),
                    EBodyPartColliderType.SpineTop or EBodyPartColliderType.RibcageUp or EBodyPartColliderType.RibcageLow => Loc.Eft("Thorax", "Грудь", "Thorax"),
                    EBodyPartColliderType.SpineDown or EBodyPartColliderType.Pelvis or EBodyPartColliderType.PelvisBack => Loc.Eft("Stomach"),
                    EBodyPartColliderType.LeftUpperArm or EBodyPartColliderType.LeftForearm => Loc.Eft("Left arm", "Левая рука", "Left arm"),
                    EBodyPartColliderType.RightUpperArm or EBodyPartColliderType.RightForearm => Loc.Eft("Right arm", "Правая рука", "Right arm"),
                    EBodyPartColliderType.LeftThigh or EBodyPartColliderType.LeftCalf => Loc.Eft("Left leg", "Левая нога", "Left leg"),
                    EBodyPartColliderType.RightThigh or EBodyPartColliderType.RightCalf => Loc.Eft("Right leg", "Правая нога", "Right leg"),
                    _ => stats.Aggressor.ColliderType.ToString()
                };
                string agName = Loc.IsRu ? stats.Aggressor.Name : Loc.TransliterateToLatin(stats.Aggressor.Name);
                killedBy = $"{agName}{wp} — {hitPart}";
            }

            var vLines = new List<string>();
            float maxVictimDist = 0f;
            float sumVictimDist = 0f;
            int victimDistCnt = 0;
            if (stats?.Victims != null)
            {
                foreach (var v in stats.Victims)
                {
                    if (v == null) continue;
                    string wName = !string.IsNullOrEmpty(v.Weapon) ? Loc.Eft(v.Weapon) : "-";
                    string bPart = Loc.Eft(v.BodyPart.ToString());
                    if (v.Distance > 0f)
                    {
                        if (v.Distance > maxVictimDist) maxVictimDist = v.Distance;
                        sumVictimDist += v.Distance;
                        victimDistCnt++;
                    }
                    string vName = Loc.IsRu ? (v.Name ?? "") : Loc.TransliterateToLatin(v.Name ?? "");
                    vLines.Add($"{v.Time:mm\\:ss} • {vName} • {Loc.Eft("LVLKILLLIST")} {v.Level} • {v.Role} • {wName} • {v.Distance:0} {Loc.Eft("arena/Leaderboard/m")} • {bPart}");
                }
            }

            long longestShotCounter = CustomCharacterSubViews.GetSessionCounter(counters, "LongestShot");
            long longestShot = Math.Max(longestShotCounter, (long)Math.Round(maxVictimDist));
            float avgKillDist = victimDistCnt > 0 ? (sumVictimDist / victimDistCnt) : 0f;
            long killStreak = CustomCharacterSubViews.GetSessionCounter(counters, "LongestKillStreak");
            long killsCount = CustomCharacterSubViews.GetSessionCounter(counters, "Kills");
            if (killStreak <= 0 && killsCount > 0) killStreak = killsCount;

            PostRaidStats.Insert(0, new PostRaidStatEntry
            {
                DateStr = DateTime.Now.ToString("dd.MM HH:mm"),
                MapName = locName,
                StatusText = stLabel,
                StatusColorHex = stHex,
                DurationStr = $"{duration:mm\\:ss}",
                KilledByText = killedBy,
                Kills = killsCount,
                Headshots = CustomCharacterSubViews.GetSessionCounter(counters, "HeadShots"),
                PmcKills = CustomCharacterSubViews.GetSessionCounter(counters, "KilledPmc"),
                ScavKills = CustomCharacterSubViews.GetSessionCounter(counters, "KilledSavage"),
                BossKills = CustomCharacterSubViews.GetSessionCounter(counters, "KilledBoss"),
                Damage = CustomCharacterSubViews.GetSessionCounter(counters, "CauseBodyDamage") / 100,
                DamageArmor = CustomCharacterSubViews.GetSessionCounter(counters, "CauseArmorDamage") / 100,
                ShotsFired = CustomCharacterSubViews.GetSessionCounter(counters, "AmmoUsed"),
                Hits = CustomCharacterSubViews.GetSessionCounter(counters, "AmmoReached"),
                BloodLoss = CustomCharacterSubViews.GetSessionCounter(counters, "BloodLoss"),
                BodyPartsLost = CustomCharacterSubViews.GetSessionCounter(counters, "BodyPartsDestroyed"),
                HealthGained = CustomCharacterSubViews.GetSessionCounter(counters, "Heal"),
                Fractures = CustomCharacterSubViews.GetSessionCounter(counters, "Fractures"),
                Contusions = CustomCharacterSubViews.GetSessionCounter(counters, "Contusions"),
                Dehydrations = CustomCharacterSubViews.GetSessionCounter(counters, "Dehydrations"),
                Exhaustions = CustomCharacterSubViews.GetSessionCounter(counters, "Exhaustions"),
                Drinks = CustomCharacterSubViews.GetSessionCounter(counters, "UsedDrinks"),
                Food = CustomCharacterSubViews.GetSessionCounter(counters, "UsedFoods"),
                Meds = CustomCharacterSubViews.GetSessionCounter(counters, "Medicines"),
                Pedometer = CustomCharacterSubViews.GetSessionCounter(counters, "Pedometer"),
                Looted = CustomCharacterSubViews.GetSessionCounter(counters, "LootItem"),
                BodiesSearched = CustomCharacterSubViews.GetSessionCounter(counters, "BodiesLooted"),
                SafesSearched = CustomCharacterSubViews.GetSessionCounter(counters, "SafeLooted"),
                RoublesFound = CustomCharacterSubViews.GetSessionCounter(counters, "Money", "RUB"),
                Exp = totalExp,
                ExpKill = expKill,
                ExpLoot = expLoot,
                ExpHeal = expHeal,
                ExpExit = expExit,
                ExpExplore = expTrigger,
                SessionMult = (float)mult,
                ProfileLevel = raidProfile?.Info?.Level ?? 1,
                ProfileExpTotal = raidProfile?.Info?.Experience ?? 0,
                LongestShot = longestShot,
                AvgKillDistance = avgKillDist,
                KillStreak = killStreak,
                VictimLines = vLines
            });
            if (PostRaidStats.Count > 5) PostRaidStats.RemoveRange(5, PostRaidStats.Count - 5);
            SavePostRaidStats();
        }

        // Tarkov color palette
        private static readonly Color BgBlack = new(0.0f, 0.0f, 0.0f, 1f);
        private static readonly Color PanelDark = new(0.055f, 0.060f, 0.065f, 0.98f);
        private static readonly Color BtnNormal = new(0.11f, 0.12f, 0.13f, 0.98f);
        private static readonly Color BtnPlay = new(0.24f, 0.21f, 0.12f, 0.98f);
        private static readonly Color BtnDanger = new(0.28f, 0.11f, 0.10f, 0.98f);
        private static readonly Color BorderOlive = new(0.32f, 0.30f, 0.24f, 0.85f);
        private static readonly Color TextBeige = new(0.84f, 0.81f, 0.72f, 1f);
        private static readonly Color TextDim = new(0.56f, 0.54f, 0.48f, 1f);
        private static readonly Color FillGray = new(0.54f, 0.56f, 0.58f, 1f);

        private Canvas _canvas = null!;
        private GameObject _loadingRoot = null!;
        private Image _loadingBgImage = null!;
        private RectTransform _progressFillRt = null!;
        private TextMeshProUGUI _progressLabel = null!;
        private GameObject? _loadingPlayersPanel;
        private TextMeshProUGUI? _loadingPlayersText;
        private Sprite[]? _loadingSprites;
        private Sprite? _bootSplashSprite;
        private bool _raidLoadingActive;
        private bool _raidCancelRequested;
        private bool _raidCancelling;
        public static bool IsTransitLoading;
        public static bool IsInFirstPersonHideout;

        public static void HideLoadingScreenOnly()
        {
            if (_instance != null && _instance._loadingRoot != null)
                _instance._loadingRoot.SetActive(false);
        }

        public static void HideForBackendRecreate(string message)
        {
            if (_instance == null) return;
            FastMenuWidgets.CloseContextMenu();
            FastMenuWidgets.HideTooltip();
            _instance.CloseAllDropdowns();
            if (_instance._mainRoot != null) _instance._mainRoot.SetActive(false);
            ShowLoadingScreen(GetCustomBootSprite() ?? _instance._bootSplashSprite, message, 0.35f);
        }

        internal static EAreaType TargetFirstPersonArea = EAreaType.ShootingRange;

        public static void Sync3DHideoutAreaStashes()
        {
            try
            {
                var stashes = CustomDragState.InvController?.Inventory?.HideoutAreaStashes;
                if (stashes == null) return;
                var profStashes = CustomDragState.EftSession?.Profile?.Inventory?.HideoutAreaStashes;
                if (profStashes != null && !ReferenceEquals(profStashes, stashes))
                {
                    foreach (var kv in stashes)
                        profStashes[kv.Key] = kv.Value;
                }
                foreach (var area in UnityEngine.Object.FindObjectsOfType<EFT.Hideout.HideoutArea>(true))
                {
                    if (area?.StashController == null || area.Data?.Template == null) continue;
                    var aType = area.Data.Template.Type;
                    if (stashes.TryGetValue(aType, out var comp) && comp != null)
                    {
                        area.StashController.SetStash(comp);
                        if (area.gameObject.activeInHierarchy)
                            _ = area.StashController.UpdateStash(true);
                    }
                }
            }
            catch { }
        }

        public static void TeleportPlayerNearHideoutArea(EFT.HideoutPlayerOwner? playerOwner, EAreaType targetAreaType)
        {
            if (playerOwner?.Player == null) return;
            try
            {
                EFT.Hideout.HideoutArea? targetArea = null;
                EFT.Hideout.HideoutArea? weaponStandArea = null;
                foreach (var a in UnityEngine.Object.FindObjectsOfType<EFT.Hideout.HideoutArea>(true))
                {
                    if (a?.Data?.Template == null) continue;
                    if (a.Data.Template.Type == targetAreaType) targetArea = a;
                    else if (a.Data.Template.Type == EAreaType.WeaponStand) weaponStandArea = a;
                }
                if (targetArea == null) return;

                float baseFloorY = playerOwner.Player.Position.y;
                if (AccessTools.Field(typeof(EFT.HideoutPlayerOwner), "_startPlayerPosition")?.GetValue(playerOwner) is Vector3 startPos &&
                    Mathf.Abs(startPos.y) < 500f)
                {
                    baseFloorY = startPos.y;
                }

                Vector3 focusPos = targetArea.AreaIconPoint != null
                    ? targetArea.AreaIconPoint.position
                    : targetArea.transform.position;

                // Direction from table/bench out toward the room walkway
                Vector3 walkwayDir = Vector3.zero;
                if (targetAreaType == EAreaType.ShootingRange && weaponStandArea != null)
                {
                    Vector3 wsPos = weaponStandArea.AreaIconPoint != null
                        ? weaponStandArea.AreaIconPoint.position
                        : weaponStandArea.transform.position;
                    Vector3 toStand = wsPos - focusPos;
                    toStand.y = 0f;
                    if (toStand.sqrMagnitude > 0.09f)
                        walkwayDir = toStand.normalized;
                }
                if (walkwayDir.sqrMagnitude < 0.01f)
                {
                    Component? camComp = AccessTools.Property(targetArea.GetType(), "AreaCamera")?.GetValue(targetArea) as Component
                                      ?? AccessTools.Property(targetArea.GetType(), "SpecialActionCamera")?.GetValue(targetArea) as Component;
                    if (camComp != null)
                    {
                        Vector3 toCam = camComp.transform.position - focusPos;
                        toCam.y = 0f;
                        if (toCam.sqrMagnitude > 0.04f) walkwayDir = toCam.normalized;
                    }
                }
                if (walkwayDir.sqrMagnitude < 0.01f && targetArea.AreaIconPoint != null)
                {
                    Vector3 f = -targetArea.AreaIconPoint.forward;
                    f.y = 0f;
                    walkwayDir = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.back;
                }

                var candidatePts = new List<Vector3>();
                if (targetAreaType == EAreaType.ShootingRange && weaponStandArea != null)
                {
                    // Place player right beside the Shooting Range table on the side facing the Weapon Stand
                    foreach (float dist in new[] { 1.35f, 1.60f, 1.85f, 2.15f, 1.15f })
                        candidatePts.Add(new Vector3(focusPos.x, baseFloorY, focusPos.z) + walkwayDir * dist);
                }
                else
                {
                    var trigColliders = new List<Collider>();
                    var mainTrig = AccessTools.Field(typeof(EFT.Hideout.HideoutArea), "_trigger")?.GetValue(targetArea) as EFT.Hideout.HideoutAreaTrigger;
                    if (mainTrig != null)
                    {
                        trigColliders.AddRange(mainTrig.GetComponentsInChildren<Collider>(true).Where(c => c != null && c.isTrigger));
                        if (AccessTools.Field(typeof(EFT.Hideout.HideoutAreaTrigger), "_levelTriggers")?.GetValue(mainTrig) is System.Collections.IEnumerable lvlTrigs)
                        {
                            foreach (var lt in lvlTrigs)
                            {
                                if (lt is Component ltc)
                                    trigColliders.AddRange(ltc.GetComponentsInChildren<Collider>(true).Where(c => c != null && c.isTrigger));
                            }
                        }
                    }
                    trigColliders.AddRange(targetArea.GetComponentsInChildren<EFT.Hideout.HideoutAreaTrigger>(true)
                        .SelectMany(t => t.GetComponentsInChildren<Collider>(true))
                        .Where(c => c != null && c.isTrigger));

                    foreach (var tc in trigColliders.Distinct())
                    {
                        var b = tc.bounds;
                        if (b.size.sqrMagnitude < 0.01f) continue;
                        Vector3 centerXZ = new Vector3(b.center.x, baseFloorY, b.center.z);
                        candidatePts.Add(centerXZ + walkwayDir * 0.25f);
                        candidatePts.Add(centerXZ);
                        candidatePts.Add(centerXZ + walkwayDir * 0.55f);
                        candidatePts.Add(centerXZ + walkwayDir * 0.85f);
                    }
                    candidatePts.Add(new Vector3(focusPos.x, baseFloorY, focusPos.z) + walkwayDir * 1.55f);
                    candidatePts.Add(new Vector3(focusPos.x, baseFloorY, focusPos.z) + walkwayDir * 1.85f);
                    candidatePts.Add(new Vector3(focusPos.x, baseFloorY, focusPos.z) + walkwayDir * 2.15f);
                }

                Vector3 chosenPos = candidatePts[0];
                float chosenY = baseFloorY;
                foreach (var pt in candidatePts)
                {
                    float floorY = baseFloorY;
                    if (Physics.Raycast(new Vector3(pt.x, baseFloorY + 1.55f, pt.z), Vector3.down, out var hit, 2.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        // Reject elevated surfaces like the Shooting Range table or Gym bench (> 0.28m above floor)
                        if (hit.point.y > baseFloorY + 0.28f) continue;
                        floorY = hit.point.y;
                    }
                    // Reject points where player torso capsule collides with table/bench props
                    bool blocked = Physics.CheckCapsule(
                        new Vector3(pt.x, floorY + 0.55f, pt.z),
                        new Vector3(pt.x, floorY + 1.45f, pt.z),
                        0.24f,
                        Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore);
                    if (!blocked)
                    {
                        chosenPos = pt;
                        chosenY = floorY;
                        break;
                    }
                }

                playerOwner.Player.Teleport(new Vector3(chosenPos.x, chosenY + 0.03f, chosenPos.z));

                Vector3 lookVec = focusPos - new Vector3(chosenPos.x, focusPos.y, chosenPos.z);
                lookVec.y = 0f;
                if (lookVec.sqrMagnitude > 0.01f && playerOwner.Player.MovementContext != null)
                {
                    float yaw = Quaternion.LookRotation(lookVec.normalized, Vector3.up).eulerAngles.y;
                    playerOwner.Player.MovementContext.Rotation = new Vector2(yaw, 4f);
                }
                FirstPersonHideoutHUD.SetTargetArea(targetArea);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] TeleportPlayerNearHideoutArea({targetAreaType}): {ex.Message}");
            }
        }

        public static async void EnterFirstPersonHideout(EAreaType targetArea = EAreaType.ShootingRange)
        {
            TargetFirstPersonArea = targetArea;
            var ui = _instance;
            if (ui == null || ui._menuOp == null || ui._raidLoadingActive) return;
            try
            {
                FastMenuWidgets.CloseContextMenu();
                FastMenuWidgets.HideTooltip();
                CustomInspectWindow.CloseAll();
                CustomMedicineWindow.CloseActive();
                CustomMissingBuyWindow.CloseActive();
                if (FastMenuWidgets._activeFullscreen3D != null)
                {
                    UnityEngine.Object.Destroy(FastMenuWidgets._activeFullscreen3D);
                    FastMenuWidgets._activeFullscreen3D = null;
                }
                ui.CloseAllDropdowns();
                IsInFirstPersonHideout = true;
                if (ui._mainRoot != null) ui._mainRoot.SetActive(false);

                await CustomDragState.WaitPendingTransactionsAsync();
                if (CustomDragState.EftSession != null)
                    await CustomDragState.EftSession.FlushOperationQueue();

                RestoreMutedHideoutAudio();

                if (_cachedHideoutRear != null && _cachedHideoutOwner != null)
                {
                    _cachedHideoutRear.gameObject.SetActive(true);
                    Sync3DHideoutAreaStashes();
                    CustomHideoutView.ApplySavedLightingToHideoutController(CustomDragState.EftSession?.Profile?.Id);
                    _cachedHideoutOwner.enabled = true;
                    EFT.GamePlayerOwner.SetIgnoreInput(false);
                    TeleportPlayerNearHideoutArea(_cachedHideoutOwner, TargetFirstPersonArea);
                    var hud = _cachedHideoutRear.GetComponent<FirstPersonHideoutHUD>();
                    if (hud != null) hud.SetVisible(true);
                    HideLoadingScreenOnly();
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    FastMenuPlugin.Log.LogInfo($"[FastMenu] EnterFirstPersonHideout({TargetFirstPersonArea}): resumed cached hideout.");
                    return;
                }

                ShowLoadingScreen(GetCustomBootSprite() ?? ui._bootSplashSprite, Loc.T("ЗАГРУЗКА УБЕЖИЩА...", "LOADING HIDEOUT..."), 0.18f);

                UpdateLoadingProgress(Loc.T("Запуск 3D-убежища...", "Launching 3D Hideout..."), 0.55f);
                int tok = ++_hideoutAttemptToken;
                ui.StartCoroutine(HideoutLoadTimeoutGuard(ui, tok));

                var session = CustomDragState.EftSession;
                var prof = session?.Profile;
                var hc = ui._menuOp != null
                    ? AccessTools.Field(typeof(MainMenuShowOperation), "hideoutController")?.GetValue(ui._menuOp)
                    : null;
                if (hc == null)
                {
                    var ta = UnityEngine.Object.FindObjectOfType<TarkovApplication>();
                    hc = ta?.HideoutControllerAccess;
                }
                var handler = hc != null ? AccessTools.Method(hc.GetType(), "HideoutSelectedHandler") : null;
                FastMenuPlugin.Log.LogInfo($"[FastMenu] EnterFirstPersonHideout: RootScreen={EFT.UI.Screens.EftScreenManager.Instance?.RootScreenType}, hasHC={hc != null}, hasHandler={handler != null}");

                RestoreMutedHideoutAudio();

                if (hc != null && handler != null && prof != null && prof.Hideout != null && prof.Inventory != null)
                {
                    if (EFT.UI.Screens.EftScreenManager.Instance != null)
                    {
                        try { await EFT.UI.Screens.EftScreenManager.Instance.TryCloseAllScreens(); }
                        catch (Exception closeEx) { FastMenuPlugin.Log.LogWarning($"[FastMenu] TryCloseAllScreens warning: {closeEx.Message}"); }
                    }

                    var liveAreaStashes = CustomDragState.InvController?.Inventory?.HideoutAreaStashes ?? prof.Inventory.HideoutAreaStashes;
                    var hideoutData = new EFT.HideoutData(
                        prof.Hideout,
                        liveAreaStashes,
                        CustomDragState.InvController?.Inventory?.HideoutCustomizationStash ?? prof.Inventory.HideoutCustomizationStash,
                        false,
                        prof.AccountId ?? "",
                        prof.Nickname ?? "");
                    var task = handler.Invoke(hc, new object?[] { hideoutData, null }) as System.Threading.Tasks.Task;
                    if (task != null)
                    {
                        await task;
                        FastMenuPlugin.Log.LogInfo("[FastMenu] EnterFirstPersonHideout: HideoutSelectedHandler completed.");
                        return;
                    }
                }

                if (ui._menuOp != null)
                {
                    var openTaskMethod = AccessTools.Method(typeof(MainMenuShowOperation), "method_24");
                    if (openTaskMethod != null)
                    {
                        var task = openTaskMethod.Invoke(ui._menuOp, new object?[] { null }) as System.Threading.Tasks.Task;
                        if (task != null)
                        {
                            await task;
                            FastMenuPlugin.Log.LogInfo("[FastMenu] EnterFirstPersonHideout: method_24 completed.");
                            return;
                        }
                    }
                    ui._menuOp.ShowScreen(EFT.UI.EMenuType.Hideout, true);
                }
                else
                {
                    throw new InvalidOperationException("MainMenuShowOperation is null");
                }
            }
            catch (Exception ex)
            {
                IsInFirstPersonHideout = false;
                HideLoadingScreenOnly();
                if (ui._mainRoot != null) ui._mainRoot.SetActive(true);
                ShowBottomRightToast(Loc.T($"Не удалось войти в убежище: {ex.Message}", $"Failed to enter Hideout: {ex.Message}"));
                FastMenuPlugin.Log.LogError($"[FastMenu] EnterFirstPersonHideout error: {ex}");
            }
        }

        private static int _hideoutRetryCount;
        private static int _hideoutAttemptToken;

        private static System.Collections.IEnumerator HideoutLoadTimeoutGuard(FastMenuUI ui, int attemptToken)
        {
            yield return new WaitForSecondsRealtime(12f);
            if (ui != null && attemptToken == _hideoutAttemptToken &&
                IsInFirstPersonHideout && ui._loadingRoot != null && ui._loadingRoot.activeSelf)
            {
                IsInFirstPersonHideout = false;
                if (_hideoutRetryCount < 3)
                {
                    _hideoutRetryCount++;
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] Hideout load timeout, auto-retrying ({_hideoutRetryCount}/3)...");
                    UpdateLoadingProgress(Loc.T($"Повторный вход в убежище ({_hideoutRetryCount}/3)...", $"Re-entering Hideout ({_hideoutRetryCount}/3)..."), 0.3f);
                    EnterFirstPersonHideout(TargetFirstPersonArea);
                }
                else
                {
                    _hideoutRetryCount = 0;
                    HideLoadingScreenOnly();
                    if (ui._mainRoot != null) ui._mainRoot.SetActive(true);
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }
        }

        private static bool _exitingHideout;
        private static readonly List<AudioSource> _mutedHideoutAudio = new();
        private static EFT.Hideout.HideoutScreenRear? _cachedHideoutRear;
        private static EFT.HideoutPlayerOwner? _cachedHideoutOwner;

        private static void RestoreMutedHideoutAudio()
        {
            for (int i = 0; i < _mutedHideoutAudio.Count; i++)
            {
                var src = _mutedHideoutAudio[i];
                if (src != null)
                {
                    src.mute = false;
                    if (!src.isPlaying && src.loop) src.Play();
                }
            }
            _mutedHideoutAudio.Clear();
        }

        public static async void ExitFirstPersonHideoutAsync(EAreaType? openAreaType = null)
        {
            if (_exitingHideout) return;
            _exitingHideout = true;
            try
            {
                var ui = _instance;
                IsInFirstPersonHideout = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;

                try
                {
                    var rear = UnityEngine.Object.FindObjectOfType<EFT.Hideout.HideoutScreenRear>();
                    if (rear != null)
                    {
                        _cachedHideoutRear = rear;
                        _cachedHideoutOwner = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_playerOwner")?.GetValue(rear) as EFT.HideoutPlayerOwner;
                        var qte = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_hideoutAreaQTEScreen")?.GetValue(rear) as EFT.Hideout.HideoutAreaQTEOverlay;
                        if (qte != null && qte.gameObject.activeInHierarchy)
                        {
                            try { qte.Close(); } catch { qte.gameObject.SetActive(false); }
                        }
                        var hud = rear.GetComponent<FirstPersonHideoutHUD>();
                        if (hud != null) hud.SetVisible(false);
                        FirstPersonHideoutHUD.SetTargetArea(null);
                        if (_cachedHideoutOwner != null)
                        {
                            try { _cachedHideoutOwner.HideSkinsForGym(false); } catch { }
                            EFT.GamePlayerOwner.SetIgnoreInput(true);
                            _cachedHideoutOwner.enabled = false;
                        }
                        rear.gameObject.SetActive(false);
                    }
                    foreach (var ap in UnityEngine.Object.FindObjectsOfType<EFT.UI.ActionPanel>(true))
                        if (ap != null) ap.gameObject.SetActive(false);
                    foreach (var bs in UnityEngine.Object.FindObjectsOfType<EFT.UI.EftBattleUIScreen>(true))
                        if (bs != null) bs.gameObject.SetActive(false);
                    if (PreloaderUI.Instantiated && PreloaderUI.Instance?.MenuTaskBar != null)
                        PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
                    if (CommonUI.Instantiated && CommonUI.Instance != null)
                    {
                        if (CommonUI.Instance.HideoutScreenOverlay != null)
                            CommonUI.Instance.HideoutScreenOverlay.gameObject.SetActive(false);
                        if (CommonUI.Instance.MenuScreen != null)
                            CommonUI.Instance.MenuScreen.gameObject.SetActive(false);
                    }
                    SetSptBottomBarVisible(true);
                    if (EFT.UI.Screens.EftScreenManager.Instance != null)
                        await EFT.UI.Screens.EftScreenManager.Instance.TryCloseAllScreens();
                }
                catch { }

                // Глушим все звуки убежища (кроме UI-звуков меню) на время нахождения в меню
                try
                {
                    foreach (var src in UnityEngine.Object.FindObjectsOfType<AudioSource>(true))
                    {
                        if (src == null || src.mute) continue;
                        if (src.GetComponentInParent<EFT.UI.GUISounds>() != null) continue;
                        src.mute = true;
                        _mutedHideoutAudio.Add(src);
                    }
                }
                catch { }

                try
                {
                    if (EFT.UI.UIEventSystem.Instance != null)
                        EFT.UI.UIEventSystem.Instance.Enable();
                    if (UnityEngine.EventSystems.EventSystem.current != null)
                    {
                        UnityEngine.EventSystems.EventSystem.current.enabled = true;
                        UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
                    }
                }
                catch { }

                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ShowMainShell(ui?._menuOp);
                if (openAreaType.HasValue && ui != null)
                {
                    ui.ToggleWorkspaceSection("УБЕЖИЩЕ");
                    ui._customHideoutView?.SelectAreaByType(openAreaType.Value);
                }
                if (CustomDragState.EftSession != null)
                    _ = CustomDragState.EftSession.FlushOperationQueue();
                CustomDragState.OnRefreshRequested?.Invoke();
                if (ui?._mainRoot != null)
                {
                    ui._mainRoot.transform.SetAsLastSibling();
                    if (ui._canvas != null && ui._canvas.sortingOrder < 500)
                        ui._canvas.sortingOrder = 500;
                    var cg = ui._mainRoot.GetComponent<CanvasGroup>();
                    if (cg != null) { cg.interactable = true; cg.blocksRaycasts = true; }
                    var gr = ui.GetComponent<GraphicRaycaster>();
                    if (gr != null) gr.enabled = true;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] ExitFirstPersonHideoutAsync: {ex.Message}");
                ShowMainShell(_instance?._menuOp);
            }
            finally
            {
                _exitingHideout = false;
            }
        }
        private float _nextArtSwitchTime;
        private float _targetProgress;
        private float _displayProgress;
        private string _statusText = Loc.T("Инициализация...", "Initializing...");

        private GameObject _mainRoot = null!;

        internal static void SetDevViewportBounds(Vector2 anchorMin, Vector2 anchorMax)
        {
            if (_instance == null) return;
            void Apply(GameObject? go)
            {
                if (go == null) return;
                var rt = go.GetComponent<RectTransform>();
                if (rt == null) return;
                rt.anchorMin = anchorMin;
                rt.anchorMax = anchorMax;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            Apply(_instance._mainRoot);
            Apply(_instance._loadingRoot);
        }
        private GameObject? _raidBannerGo;
        private TextMeshProUGUI? _raidBannerText;
        private GameObject _exitConfirmPopup = null!;
        private GameObject _mapDropdown = null!;
        private GameObject _timeDropdown = null!;
        private GameObject _friendsDropdown = null!;
        private GameObject _leftWorkspace = null!;
        private GameObject _stashArea = null!;
        private GameObject _quickSlotsBarGo = null!;
        private TextMeshProUGUI _moneyText = null!;
        private Button? _mapBtn;
        private Button? _timeBtn;
        private TextMeshProUGUI _mapBtnText = null!;
        private TextMeshProUGUI _timeBtnText = null!;
        private Button? _startRaidBtn;
        private Image? _startRaidBtnImg;
        private TextMeshProUGUI? _startRaidBtnTxt;
        private ProfileStatus? _reconnectStatus;
        private bool _reconnectIsScav;
        private bool _isCheckingReconnect;
        private TextMeshProUGUI? _bgStatusText;
        private bool _isBackgroundLoading;
        private string _backgroundLoadingLabel = "";
        private static Sprite? _customBootSprite;
        private TMP_FontAsset? _tarkovFont;

        private MainMenuShowOperation? _menuOp;
        private CustomStashView? _customStash;
        private CustomCharacterView? _customCharView;
        private CustomQuestsView? _customQuestsView;
        private CustomTradersView? _customTradersView;
        private CustomRagfairView? _customRagfairView;
        private CustomBuildsView? _customBuildsView;
        private CustomHideoutView? _customHideoutView;
        private CustomMessagesView? _customMessagesView;
        private CustomSortingTableView? _customSortingTableView;
        private GameObject? _postRaidStatsHost;
        private Button? _exitNavBtn;
        private Action? _reinitNonSettingsViews;
        private CustomQuickSlotsBar? _customQuickSlots;
        private Image? _questsNavBtnImg;
        private Image? _ragfairNavBtnImg;
        private TextMeshProUGUI? _questsAvailTxt;
        private TextMeshProUGUI? _questsHandoverTxt;
        private TextMeshProUGUI? _questsFinishTxt;
        private TextMeshProUGUI? _ragfairSlotsTxt;
        private TextMeshProUGUI? _ragfairClaimTxt;
        private TextMeshProUGUI? _hideoutReadyTxt;
        private TextMeshProUGUI? _sellJunkCntTxt;
        private int _ragfairReturnCount;
        private TextMeshProUGUI? _msgUnreadTxt;
        private TextMeshProUGUI? _msgRewardTxt;
        private Image? _hideoutNavBtnImg;
        private Image? _sortingTableNavBtnImg;
        private Image? _sellJunkNavBtnImg;
        private Button? _sellJunkNavBtn;
        private bool _returningFromRaid;
        private HideoutReqHover? _startRaidHover;
        public static bool IsRagfairBlinkActive => _instance != null && _instance._blinkRagfair;

        private bool _blinkQuests;
        private bool _blinkRagfair;
        private bool _blinkHideout;
        private bool _blinkSortingTable;
        private bool _blinkSellJunk;
        private HideoutReqHover? _questsBlinkHover;
        private HideoutReqHover? _ragfairBlinkHover;
        private HideoutReqHover? _hideoutBlinkHover;
        private HideoutReqHover? _sortBlinkHover;
        private HideoutReqHover? _sellJunkBlinkHover;
        private float _nextBlinkCheckAt;
        private float _nextRagfairBlinkCheckAt;
        private bool _isCheckingRagfairBlink;
        private InventoryController? _boundMoneyInvCtrl;
        private readonly Dictionary<string, GameObject> _workspaceSections = new();
        private readonly Dictionary<string, Action> _sectionRefreshers = new();
        private readonly Dictionary<string, (GameObject Overlay, TextMeshProUGUI Label)> _sectionLockOverlays = new();
        private bool _isPostRaidFastUnlocked;
        private bool _isSelfReady;
        private bool _autoStartingGroupRaid;
        private GameObject? _groupInvitePopup;
        private EFT.UI.Matchmaker.MatchmakerPlayersController? _playersCtrl;
        private readonly List<(GameObject Root, Image Bg, Outline Border, TextMeshProUGUI ReadyTxt, TextMeshProUGUI LeaderTxt)> _fighterSlots = new();

        private class FikaLobbyInfo
        {
            public string ServerId = "";
            public string HostUsername = "";
            public int PlayerCount;
            public int Status; // 0 = LOADING, 1 = IN_GAME, 2 = COMPLETE (Joinable)
            public string Location = "";
            public ESideType Side;
            public EDateTime Time;
            public bool LocalPlayerInRaid;
            public bool LocalPlayerDied;
            public bool IsHeadless;
        }

        private class FikaOnlinePlayerInfo
        {
            public string Nickname = "";
            public int Level;
            public int Activity; // 0=Menu, 1=Raid, 2=Stash, 3=Hideout, 4=Flea
            public string Location = "";
        }

        private static System.Reflection.Assembly? _cachedFikaAsm;
        private readonly List<FikaLobbyInfo> _fikaLobbies = new();
        private readonly List<FikaOnlinePlayerInfo> _fikaOnlinePlayers = new();
        private readonly HashSet<string> _announcedFikaRaidIds = new();
        private float _nextFikaPollAt;
        private float _nextFikaPresenceSetAt;
        private bool _isPollingFika;
        private bool _isJoiningFikaRaid;
        private bool _fikaCurrentRoleIsClient;
        private bool _fikaWaitForFriendsThisRaid;
        private bool _fikaStartTriggeredThisRaid;
        private int _fikaHostWaitMode; // 0 = Auto (wait if other players online), 1 = Always wait, 2 = Solo auto-start
        private Button? _fikaWaitToggleBtn;
        private TextMeshProUGUI? _fikaWaitToggleTxt;
        private Image? _fikaWaitToggleImg;
        private Button? _fikaLaunchNowBtn;
        private TextMeshProUGUI? _fikaLaunchNowTxt;
        private Button? _fikaLoadingRootStartBtn;
        private TextMeshProUGUI? _fikaLoadingRootStartTxt;
        private Image? _groupWidgetBoxImg;

        private static System.Reflection.Assembly? GetFikaAssembly()
        {
            if (_cachedFikaAsm != null) return _cachedFikaAsm;
            _cachedFikaAsm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name.Equals("Fika.Core", StringComparison.OrdinalIgnoreCase));
            return _cachedFikaAsm;
        }

        private static bool IsFikaLoaded() =>
            GetFikaAssembly() != null ||
            BepInEx.Bootstrap.Chainloader.PluginInfos.Keys.Any(k => k.IndexOf("fika", StringComparison.OrdinalIgnoreCase) >= 0);

        private static Type? GetFikaBackendUtilsType() =>
            GetFikaAssembly()?.GetType("Fika.Core.Main.Utils.FikaBackendUtils");

        private static void FikaCleanUp(bool abortNetworkIfPreGame = false)
        {
            try
            {
                var asm = GetFikaAssembly();
                if (asm == null) return;
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
                var fbu = asm.GetType("Fika.Core.Main.Utils.FikaBackendUtils");
                if (abortNetworkIfPreGame && fbu != null && !Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated)
                {
                    bool isServer = (fbu.GetProperty("IsServer", flags)?.GetValue(null) as bool?) == true;
                    var prof = fbu.GetProperty("Profile", flags)?.GetValue(null) as Profile;
                    string? pid = prof?.Id;
                    if (!string.IsNullOrEmpty(pid))
                    {
                        _ = System.Threading.Tasks.Task.Run(() =>
                        {
                            try
                            {
                                var plrType = asm.GetType("Fika.Core.Networking.Models.PlayerLeftRequest");
                                var reqHandler = asm.GetType("Fika.Core.Networking.Http.FikaRequestHandler");
                                if (plrType != null && reqHandler != null)
                                {
                                    var plr = Activator.CreateInstance(plrType, new object[] { pid! });
                                    reqHandler.GetMethod("RaidLeave", flags)?.Invoke(null, new[] { plr });
                                }
                            }
                            catch { }
                        });
                    }
                    try
                    {
                        var nmu = asm.GetType("Fika.Core.Networking.NetManagerUtils");
                        try { nmu?.GetMethod("StopPinger", flags)?.Invoke(null, null); } catch { }
                        try { nmu?.GetMethod("DestroyNetManager", flags)?.Invoke(null, new object[] { isServer }); } catch { }
                    }
                    catch { }
                }
                fbu?.GetMethod("CleanUpVariables", flags)?.Invoke(null, null);
            }
            catch { }
        }

        public static void TrySyncFikaScavPostRaidProfile(IEftSession? session, ref Profile savageProfile, string profileId)
        {
            if (!IsFikaLoaded() || session == null) return;
            try
            {
                var asm = GetFikaAssembly();
                var fixPatch = asm?.GetType("Fika.Core.Main.Patches.Overrides.FixSavageInventoryScreenPatch_Override");
                var prefix = fixPatch?.GetMethod("PatchPrefix",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (prefix != null)
                {
                    object?[] args = new object?[] { session };
                    prefix.Invoke(null, args);
                    var updatedPet = session.ProfileOfPet
                        ?? session.AllProfiles?.FirstOrDefault(p => p?.Info != null && p.Info.Side == EPlayerSide.Savage);
                    if (updatedPet != null && (savageProfile == null || profileId == updatedPet.Id || profileId == savageProfile.Id))
                        savageProfile = updatedPet;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"TrySyncFikaScavPostRaidProfile warning: {ex.Message}");
            }
        }

        public static void OnFikaPostRaidExit(bool isTransit)
        {
            if (_instance != null)
            {
                _instance._fikaStartTriggeredThisRaid = false;
                if (!isTransit)
                    _instance._fikaCurrentRoleIsClient = false;
                if (_instance._fikaLoadingRootStartBtn != null)
                    _instance._fikaLoadingRootStartBtn.gameObject.SetActive(false);
            }
            if (!isTransit && IsFikaLoaded())
            {
                try
                {
                    var nmu = GetFikaAssembly()?.GetType("Fika.Core.Networking.NetManagerUtils");
                    nmu?.GetMethod("DisableLoadingScreenUI", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, null);
                }
                catch { }
            }
        }

        private static Profile? ResolveActiveRaidProfile(IEftSession? session, Profile? pmcProfile, bool isScav)
        {
            if (!isScav) return pmcProfile ?? session?.Profile;
            return CustomDragState.ActiveScavProfile
                ?? session?.ProfileOfPet
                ?? session?.AllProfiles?.FirstOrDefault(p => p?.Info != null && p.Info.Side == EPlayerSide.Savage)
                ?? pmcProfile;
        }

        private static async System.Threading.Tasks.Task<bool> FikaPrepareRaidAsync(
            IEftSession? session, Profile? pmcProfile, RaidSettings? raidSettings, EFT.UI.Matchmaker.MatchmakerPlayersController? playersCtrl, bool isScav)
        {
            var fbu = GetFikaBackendUtilsType();
            if (fbu == null || raidSettings == null) return true;
            try
            {
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
                var activeProfile = ResolveActiveRaidProfile(session, pmcProfile, isScav);
                if (activeProfile == null || string.IsNullOrEmpty(activeProfile.Id))
                {
                    FastMenuPlugin.Log.LogError("FikaPrepareRaidAsync: activeProfile is null!");
                    return false;
                }

                fbu.GetProperty("Profile", flags)?.SetValue(null, activeProfile);
                fbu.GetProperty("IsScav", flags)?.SetValue(null, isScav);
                fbu.GetProperty("IsSpectator", flags)?.SetValue(null, false);
                fbu.GetProperty("IsHeadlessRequester", flags)?.SetValue(null, false);
                fbu.GetProperty("IsReconnect", flags)?.SetValue(null, false);
                fbu.GetProperty("CachedRaidSettings", flags)?.SetValue(null, raidSettings);
                if (playersCtrl?.GroupPlayers != null)
                    fbu.GetProperty("GroupPlayers", flags)?.SetValue(null, playersCtrl.GroupPlayers);

                string hostNick = (fbu.GetProperty("PMCName", flags)?.GetValue(null) as string)
                    ?? pmcProfile?.Info?.Nickname
                    ?? activeProfile.Info?.Nickname
                    ?? "Host";

                var createTask = fbu.GetMethod("CreateMatch", flags)?.Invoke(null, new object[] { activeProfile.Id, hostNick, raidSettings }) as System.Threading.Tasks.Task;
                if (createTask != null) await createTask;

                // Ensure ClientType is Host (2) even if CreateMatch caught an error internally
                var clientTypeProp = fbu.GetProperty("ClientType", flags);
                if (clientTypeProp != null)
                {
                    var curVal = Convert.ToInt32(clientTypeProp.GetValue(null) ?? 0);
                    if (curVal != 2 && Enum.TryParse(clientTypeProp.PropertyType, "Host", out var hostVal))
                        clientTypeProp.SetValue(null, hostVal);
                }
                return true;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"FikaPrepareRaidAsync error: {ex}");
                return false;
            }
        }

        private void SetFikaMenuPresenceAsync(int presenceValue = 0)
        {
            if (!IsFikaLoaded()) return;
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    var asm = GetFikaAssembly();
                    var mmUi = asm?.GetType("Fika.Core.UI.Custom.MainMenuUIScript");
                    var enumType = asm?.GetType("Fika.Core.UI.FikaUIGlobals+EFikaPlayerPresence");
                    var upd = mmUi?.GetMethod("UpdatePresence", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (upd != null && enumType != null)
                    {
                        var val = Enum.ToObject(enumType, presenceValue);
                        upd.Invoke(null, new[] { val });
                    }
                }
                catch { }
            });
        }

        private bool HasOtherFikaPlayersOnline(string? selfNick)
        {
            if (_fikaOnlinePlayers.Count == 0) return false;
            foreach (var p in _fikaOnlinePlayers)
            {
                if (!string.IsNullOrEmpty(p.Nickname) &&
                    !string.Equals(p.Nickname, selfNick, StringComparison.OrdinalIgnoreCase) &&
                    !p.Nickname.StartsWith("headless_", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private async void PollFikaStateAsync(bool forceRefreshDropdown = false)
        {
            if (_isPollingFika || !IsFikaLoaded() || _menuOp == null) return;
            _isPollingFika = true;
            try
            {
                var raidSettings = AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_menuOp) as RaidSettings;
                var pmcProf = AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.GetValue(_menuOp) as Profile ?? CustomDragState.EftSession?.Profile;
                var session = AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession ?? CustomDragState.EftSession;
                var scavProf = ResolveActiveRaidProfile(session, pmcProf, true);
                string selfPmcId = pmcProf?.Id ?? "";
                string selfScavId = scavProf?.Id ?? "";
                string selfNick = pmcProf?.Info?.Nickname ?? "";

                var (lobbies, players) = await System.Threading.Tasks.Task.Run(() =>
                {
                    var lobList = new List<FikaLobbyInfo>();
                    var plList = new List<FikaOnlinePlayerInfo>();
                    try
                    {
                        var asm = GetFikaAssembly();
                        var reqHandler = asm?.GetType("Fika.Core.Networking.Http.FikaRequestHandler");
                        if (reqHandler == null) return (lobList, plList);
                        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;

                        var presArr = reqHandler.GetMethod("GetPlayerPresences", flags)?.Invoke(null, null) as Array;
                        if (presArr != null)
                        {
                            foreach (var item in presArr)
                            {
                                if (item == null) continue;
                                var itType = item.GetType();
                                string nick = itType.GetField("Nickname")?.GetValue(item) as string ?? "";
                                int lvl = Convert.ToInt32(itType.GetField("Level")?.GetValue(item) ?? 1);
                                int act = Convert.ToInt32(itType.GetField("Activity")?.GetValue(item) ?? 0);
                                string loc = "";
                                var riVal = itType.GetField("RaidInformation")?.GetValue(item);
                                if (riVal != null)
                                    loc = riVal.GetType().GetField("Location")?.GetValue(riVal) as string ?? "";
                                if (!string.IsNullOrEmpty(nick))
                                    plList.Add(new FikaOnlinePlayerInfo { Nickname = nick, Level = lvl, Activity = act, Location = loc });
                            }
                        }

                        if (raidSettings != null)
                        {
                            var lobArr = reqHandler.GetMethod("LocationRaids", flags)?.Invoke(null, new object[] { raidSettings }) as Array;
                            if (lobArr != null)
                            {
                                foreach (var item in lobArr)
                                {
                                    if (item == null) continue;
                                    var lt = item.GetType();
                                    string srvId = lt.GetField("ServerId")?.GetValue(item) as string ?? "";
                                    if (string.IsNullOrEmpty(srvId) || srvId == selfPmcId || srvId == selfScavId) continue;
                                    string hostUser = lt.GetField("HostUsername")?.GetValue(item) as string ?? Loc.T("Хост", "Host");
                                    bool isHeadless = (lt.GetField("IsHeadless")?.GetValue(item) as bool?) == true;
                                    int pCount = Convert.ToInt32(lt.GetField("PlayerCount")?.GetValue(item) ?? 1);
                                    if (isHeadless && pCount > 0) pCount--;
                                    int status = Convert.ToInt32(lt.GetField("Status")?.GetValue(item) ?? 0);
                                    string loc = lt.GetField("Location")?.GetValue(item) as string ?? "";
                                    var side = (ESideType)Convert.ToInt32(lt.GetField("Side")?.GetValue(item) ?? 0);
                                    var time = (EDateTime)Convert.ToInt32(lt.GetField("Time")?.GetValue(item) ?? 0);

                                    bool inRaid = false;
                                    bool died = false;
                                    if (lt.GetField("Players")?.GetValue(item) is System.Collections.IDictionary dict)
                                    {
                                        foreach (System.Collections.DictionaryEntry de in dict)
                                        {
                                            string k = de.Key?.ToString() ?? "";
                                            if (!string.IsNullOrEmpty(k) && (k == selfPmcId || k == selfScavId))
                                            {
                                                inRaid = true;
                                                died = (de.Value as bool?) == true;
                                                break;
                                            }
                                        }
                                    }

                                    lobList.Add(new FikaLobbyInfo
                                    {
                                        ServerId = srvId,
                                        HostUsername = hostUser,
                                        PlayerCount = pCount,
                                        Status = status,
                                        Location = loc,
                                        Side = side,
                                        Time = time,
                                        LocalPlayerInRaid = inRaid,
                                        LocalPlayerDied = died,
                                        IsHeadless = isHeadless
                                    });
                                }
                            }
                        }
                    }
                    catch { }
                    return (lobList, plList);
                });

                _fikaLobbies.Clear();
                _fikaLobbies.AddRange(lobbies);
                _fikaOnlinePlayers.Clear();
                _fikaOnlinePlayers.AddRange(players);

                foreach (var lob in _fikaLobbies)
                {
                    if ((lob.Status == 2 || (lob.Status == 1 && lob.LocalPlayerInRaid && !lob.LocalPlayerDied)) &&
                        _announcedFikaRaidIds.Add(lob.ServerId))
                    {
                        string mapName = GetLocalizedMapName(lob.Location);
                        string sideStr = lob.Side == ESideType.Savage ? Loc.Eft("Savage", "Дикий", "Scav") : Loc.Eft("PMC", "ЧВК", "PMC");
                        ShowBottomRightToast(Loc.T(
                            $"Кооп Fika: {lob.HostUsername} открыл рейд «{mapName}» ({sideStr}) — нажмите на иконки отряда сверху для входа!",
                            $"Fika Co-op: {lob.HostUsername} opened raid \"{mapName}\" ({sideStr}) — click the squad icons above to join!"));
                    }
                }

                RefreshGroupWidget();
                if (forceRefreshDropdown && _friendsDropdown != null && _friendsDropdown.activeSelf)
                    RebuildFriendsDropdownContent(0);
            }
            catch { }
            finally
            {
                _isPollingFika = false;
            }
        }

        private string GetLocalizedMapName(string locId)
        {
            if (string.IsNullOrEmpty(locId)) return Loc.Eft("MAP");
            try
            {
                var session = _menuOp != null
                    ? AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession
                    : CustomDragState.EftSession;
                var loc = session?.LocationSettings?.locations?.Values?.FirstOrDefault(l =>
                    l != null && string.Equals(l.Id, locId, StringComparison.OrdinalIgnoreCase));
                if (loc != null)
                {
                    string ln = Loc.LocationName(loc);
                    if (!string.IsNullOrEmpty(ln)) return ln;
                }
            }
            catch { }
            if (Loc.TryEftRaw(locId, out var rawLoc)) return rawLoc;
            if (Loc.TryEftRaw($"{locId} Name", out var rawLoc2)) return rawLoc2;
            string key = $"{locId} Name";
            string locStr = key.Localized();
            return !string.IsNullOrEmpty(locStr) && locStr != key ? locStr : locId;
        }

        private static int GetFikaConnectedPeersCount()
        {
            try
            {
                var asm = GetFikaAssembly();
                var fikaServerType = asm?.GetType("Fika.Core.Networking.FikaServer");
                if (fikaServerType == null) return 0;
                var singletonType = typeof(Comfort.Common.Singleton<>).MakeGenericType(fikaServerType);
                bool inst = (singletonType.GetProperty("Instantiated")?.GetValue(null) as bool?) == true;
                if (!inst) return 0;
                var srv = singletonType.GetProperty("Instance")?.GetValue(null);
                var netSrv = srv != null ? fikaServerType.GetProperty("NetServer")?.GetValue(srv) : null;
                if (netSrv == null) return 0;
                return Convert.ToInt32(netSrv.GetType().GetProperty("ConnectedPeersCount")?.GetValue(netSrv) ?? 0);
            }
            catch { return 0; }
        }

        private static List<(string Nick, float Pct)> GetFikaLoadingPlayersProgress()
        {
            var res = new List<(string, float)>();
            try
            {
                var asm = GetFikaAssembly();
                var lsuiType = asm?.GetType("LoadingScreenUI");
                var inst = lsuiType?.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null) as Component;
                if (inst == null) return res;

                // Prevent Fika's LoadingScreenUI canvas from blocking Stash/Traders clicks while in FastMenuUI
                if (_instance != null && _instance._mainRoot != null && _instance._mainRoot.activeSelf && FastMenuPlugin.WorkWithProfileDuringLoading.Value)
                {
                    var cg = inst.GetComponent<CanvasGroup>() ?? inst.gameObject.AddComponent<CanvasGroup>();
                    cg.alpha = 0f;
                    cg.interactable = false;
                    cg.blocksRaycasts = false;
                }

                var dictField = lsuiType!.GetField("_loadingPlayers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (dictField?.GetValue(inst) is System.Collections.IDictionary dict)
                {
                    foreach (System.Collections.DictionaryEntry de in dict)
                    {
                        var val = de.Value;
                        if (val == null) continue;
                        var vt = val.GetType();
                        var nickTmp = vt.GetField("Nickname")?.GetValue(val) as TMP_Text;
                        float prog = Convert.ToSingle(vt.GetProperty("Progress")?.GetValue(val) ?? 0f);
                        string nick = nickTmp != null ? nickTmp.text : "Игрок";
                        if (!string.IsNullOrEmpty(nick))
                            res.Add((nick, prog));
                    }
                }
            }
            catch { }
            return res;
        }

        private static EFT.UI.DefaultUIButton? FindFikaStartButton()
        {
            try
            {
                EFT.UI.Matchmaker.MatchmakerTimeHasCome? mthc = RaidLoadingBlockerPatch.ActiveMatchmakerScreen;
                if (mthc == null && EFT.UI.MenuUI.Instantiated)
                    mthc = EFT.UI.MenuUI.Instance.MatchmakerTimeHasCome;
                if (mthc == null) return null;
                var btns = mthc.GetComponentsInChildren<EFT.UI.DefaultUIButton>(true);
                for (int i = 0; i < btns.Length; i++)
                {
                    var b = btns[i];
                    if (b != null && b.gameObject.activeSelf && b.gameObject.name == "FikaStartButton")
                        return b;
                }
            }
            catch { }
            return null;
        }

        private void TriggerFikaStartRaidNow()
        {
            var btn = FindFikaStartButton();
            if (btn == null) return;
            _fikaStartTriggeredThisRaid = true;
            if (_fikaLaunchNowBtn != null) _fikaLaunchNowBtn.gameObject.SetActive(false);
            if (_fikaWaitToggleBtn != null) _fikaWaitToggleBtn.gameObject.SetActive(false);
            if (_fikaLoadingRootStartBtn != null) _fikaLoadingRootStartBtn.gameObject.SetActive(false);
            if (_raidBannerText != null) _raidBannerText.text = Loc.T("ЗАПУСК РЕЙДА...", "STARTING RAID...");
            try
            {
                btn.OnClick?.Invoke();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"TriggerFikaStartRaidNow warning: {ex.Message}");
            }
        }

        private async void JoinFikaRaidAsync(FikaLobbyInfo lobby)
        {
            if (_isJoiningFikaRaid || _raidLoadingActive || _menuOp == null) return;
            if (CustomSortingTableView.HasItems(CustomDragState.InvController))
            {
                ShowBottomRightToast(Loc.T("В сортировочном столе лежат предметы", "Sorting table contains items"));
                return;
            }

            bool wantScav = lobby.Side == ESideType.Savage;
            if (wantScav && !lobby.LocalPlayerInRaid && CustomCharacterView.IsScavOnCooldown(out double scavLeft))
            {
                ShowBottomRightToast(Loc.T($"Дикий перезаряжается ({TimeSpan.FromSeconds(scavLeft):mm\\:ss})!", $"Scav is on cooldown ({TimeSpan.FromSeconds(scavLeft):mm\\:ss})!"));
                return;
            }

            _isJoiningFikaRaid = true;
            CloseAllDropdowns();
            try
            {
                var session = AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession ?? CustomDragState.EftSession;
                var pmcProfile = AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.GetValue(_menuOp) as Profile ?? session?.Profile;
                var raidSettings = AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_menuOp) as RaidSettings;
                if (session == null || raidSettings == null)
                {
                    ShowBottomRightToast(Loc.T("Сессия ещё не готова", "Session is not ready yet"));
                    return;
                }

                // Sync PMC / Scav selection
                if (CustomDragState.IsScavSelected != wantScav)
                {
                    CustomDragState.IsScavSelected = wantScav;
                    _customCharView?.Refresh();
                }

                // Sync Location, Time, Side, and Local mode with Host's lobby
                var locations = session.LocationSettings?.locations?.Values;
                var matchedLoc = locations?.FirstOrDefault(l => l != null && string.Equals(l.Id, lobby.Location, StringComparison.OrdinalIgnoreCase));
                if (matchedLoc == null && lobby.Location.StartsWith("sandbox", StringComparison.OrdinalIgnoreCase))
                {
                    matchedLoc = locations?.FirstOrDefault(l => l != null && l.Id != null && l.Id.StartsWith("sandbox", StringComparison.OrdinalIgnoreCase));
                }
                if (matchedLoc != null)
                {
                    raidSettings.SelectedLocation = matchedLoc;
                    raidSettings.LocationId = matchedLoc.Id;
                    if (_mapBtnText != null)
                        _mapBtnText.text = Loc.LocationName(matchedLoc);
                }
                else
                {
                    raidSettings.LocationId = lobby.Location;
                }
                raidSettings.SelectedDateTime = lobby.Time;
                raidSettings.Side = lobby.Side;
                raidSettings.RaidMode = ERaidMode.Local;
                raidSettings.IsPveOffline = true;

                if (_timeBtnText != null)
                {
                    string? currTime = session.LocationTime;
                    if (!string.IsNullOrEmpty(currTime) && DateTime.TryParse(currTime, out var dt))
                        _timeBtnText.text = (lobby.Time == EDateTime.CURR ? dt : dt.AddHours(12)).ToString("HH:mm");
                }

                if (!wantScav && !CheckLocationAccessKeys(raidSettings, pmcProfile, out string keyErr))
                {
                    ShowBottomRightToast(keyErr);
                    return;
                }

                ShowBottomRightToast(Loc.T($"Подключение к хосту {lobby.HostUsername} по сети...", $"Connecting to host {lobby.HostUsername}..."));

                // Flush all pending stash/equipment changes to the server BEFORE joining
                await CustomDragState.WaitPendingTransactionsAsync();
                await session.FlushOperationQueue();
                await System.Threading.Tasks.Task.Delay(120);
                await session.FlushOperationQueue();
                var livePmc = CustomDragState.InvController?.Profile as Profile ?? session.Profile;
                if (livePmc != null && livePmc.Info?.Side != EPlayerSide.Savage)
                {
                    pmcProfile = livePmc;
                    AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.SetValue(_menuOp, livePmc);
                }
                try { AccessTools.Method(typeof(MainMenuShowOperation), "StoreProfile")?.Invoke(_menuOp, null); } catch { }

                var activeProfile = ResolveActiveRaidProfile(session, pmcProfile, wantScav);
                if (activeProfile == null || string.IsNullOrEmpty(activeProfile.Id))
                {
                    ShowBottomRightToast(Loc.T("Ошибка: профиль персонажа не найден", "Error: character profile not found"));
                    return;
                }

                var asm = GetFikaAssembly();
                var fbu = GetFikaBackendUtilsType();
                var mmScript = asm?.GetType("Fika.Core.UI.Custom.MatchMakerUIScript");
                if (fbu == null || mmScript == null)
                {
                    ShowBottomRightToast(Loc.T("Ошибка: Fika.Core не найден", "Error: Fika.Core not found"));
                    return;
                }

                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
                fbu.GetProperty("Profile", flags)?.SetValue(null, activeProfile);
                fbu.GetProperty("IsScav", flags)?.SetValue(null, wantScav);
                fbu.GetProperty("HostLocationId", flags)?.SetValue(null, lobby.Location);
                fbu.GetProperty("IsSpectator", flags)?.SetValue(null, false);
                fbu.GetProperty("IsHeadlessRequester", flags)?.SetValue(null, false);
                fbu.GetProperty("CachedRaidSettings", flags)?.SetValue(null, raidSettings);

                bool joined = false;
                var joinMethod = mmScript.GetMethod("JoinMatch", flags);
                if (joinMethod != null)
                {
                    var joinTask = joinMethod.Invoke(null, new object?[] { activeProfile.Id, lobby.ServerId, null, lobby.LocalPlayerInRaid }) as System.Threading.Tasks.Task<bool>;
                    if (joinTask != null)
                        joined = await joinTask;
                }

                // Dismiss any hidden vanilla ErrorScreen spawned by Fika behind FastMenuUI so input is never blocked
                if (!joined)
                {
                    try
                    {
                        if (EFT.UI.PreloaderUI.Instantiated)
                        {
                            foreach (var errScreen in EFT.UI.PreloaderUI.Instance.GetComponentsInChildren<EFT.UI.ErrorScreen>(true))
                            {
                                if (errScreen != null && errScreen.gameObject.activeSelf)
                                    errScreen.Close();
                            }
                        }
                    }
                    catch { }
                    ShowBottomRightToast(Loc.T(
                        $"Не удалось подключиться к {lobby.HostUsername} (проверьте Radmin VPN, UDP-порт Fika и статус рейда)",
                        $"Failed to connect to {lobby.HostUsername} (check Radmin VPN, Fika UDP port, and raid status)"));
                    return;
                }

                _fikaCurrentRoleIsClient = true;
                _fikaStartTriggeredThisRaid = false;
                _raidCancelRequested = false;
                _raidCancelling = false;
                SetMapAndTimeLocked(true);

                var names = new List<string> { lobby.HostUsername };
                string selfNick = activeProfile.Info?.Nickname ?? pmcProfile?.Info?.Nickname ?? "";
                if (!string.IsNullOrEmpty(selfNick) && !names.Contains(selfNick))
                    names.Add(selfNick);
                ShowRaidLoadingScreen(names);

                var tarkovApp = UnityEngine.Object.FindObjectOfType<TarkovApplication>();
                if (tarkovApp != null && tarkovApp.CurrentRaidSettings != null && tarkovApp.CurrentRaidSettings != raidSettings)
                {
                    tarkovApp.CurrentRaidSettings.SelectedLocation = raidSettings.SelectedLocation;
                    tarkovApp.CurrentRaidSettings.LocationId = raidSettings.LocationId;
                    tarkovApp.CurrentRaidSettings.SelectedDateTime = raidSettings.SelectedDateTime;
                    tarkovApp.CurrentRaidSettings.RaidMode = ERaidMode.Local;
                    tarkovApp.CurrentRaidSettings.IsPveOffline = true;
                    tarkovApp.CurrentRaidSettings.Side = raidSettings.Side;
                }

                var onReady = AccessTools.Field(typeof(MainMenuShowOperation), "action_3")?.GetValue(_menuOp) as Action;
                if (onReady == null)
                {
                    for (int w = 0; w < 40 && !_raidCancelRequested; w++)
                    {
                        await System.Threading.Tasks.Task.Delay(100);
                        onReady = AccessTools.Field(typeof(MainMenuShowOperation), "action_3")?.GetValue(_menuOp) as Action;
                        if (onReady != null) break;
                    }
                }
                if (tarkovApp != null && _menuOp != null)
                {
                    var menuOpField = AccessTools.Field(typeof(TarkovApplication), "_menuOperation");
                    var curTaOp = menuOpField?.GetValue(tarkovApp) as MainMenuShowOperation;
                    if (!ReferenceEquals(curTaOp, _menuOp))
                        menuOpField?.SetValue(tarkovApp, _menuOp);
                }
                if (onReady != null)
                {
                    onReady.Invoke();
                }
                else if (tarkovApp != null)
                {
                    var task = AccessTools.Method(typeof(TarkovApplication), "OnReadyToStartMatchingAsync")?.Invoke(tarkovApp, null) as System.Threading.Tasks.Task;
                    if (task != null) await task;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"JoinFikaRaidAsync error: {ex}");
                HideRaidLoadingScreen();
                if (_mainRoot != null) _mainRoot.SetActive(true);
                ShowBottomRightToast(Loc.T($"Ошибка подключения к рейду: {ex.Message}", $"Raid connection error: {ex.Message}"));
            }
            finally
            {
                _isJoiningFikaRaid = false;
            }
        }

        private static FastMenuUI EnsureInstance()
        {
            if (_instance != null) return _instance;

            var host = new GameObject("FastMenu_RootCanvas");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<FastMenuUI>();
            _instance.InitCanvas();
            return _instance;
        }

        public static Sprite? GetCustomBootSprite()
        {
            if (_customBootSprite != null) return _customBootSprite;
            try
            {
                var asm = typeof(FastMenuUI).Assembly;
                string? resName = asm.GetManifestResourceNames()
                    .FirstOrDefault(n => n.EndsWith("splash_5.png", StringComparison.OrdinalIgnoreCase));
                if (resName == null) return null;
                using var stream = asm.GetManifestResourceStream(resName);
                if (stream == null) return null;
                byte[] bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes, false)) return null;
                _customBootSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                return _customBootSprite;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"GetCustomBootSprite error: {ex.Message}");
                return null;
            }
        }

        public static void SetLoadingSprites(Sprite[]? sprites)
        {
            var ui = EnsureInstance();
            ui._loadingSprites = sprites;
        }

        public static void SetBootSplashSprite(Sprite? sprite)
        {
            var ui = EnsureInstance();
            ui._bootSplashSprite = sprite;
        }

        public static async System.Threading.Tasks.Task<bool> WaitForBootModeChoiceAsync()
        {
            var ui = EnsureInstance();
            ui.RefreshFont();
            if (ui._mainRoot != null) ui._mainRoot.SetActive(false);

            ShowLoadingScreen(GetCustomBootSprite() ?? ui._bootSplashSprite, Loc.T("Инициализация M&IT...", "Initializing M&IT..."), 0.15f);
            await System.Threading.Tasks.Task.Yield();

            bool useMod = !FastMenuPlugin.VanillaDoubleTapO;
            if (useMod)
            {
                FastMenuPlugin.ChosenUseMod = true;
            }
            else
            {
                FastMenuPlugin.ChosenUseMod = false;
                Destroy(ui.gameObject);
                _instance = null;
            }

            return useMod;
        }

        public static void SetSectionLock(string key, bool locked, string reason = "")
        {
            if (_instance == null) return;
            GameObject? host = null;
            if (key == "СХРОН")
                host = _instance._stashArea;
            else
                _instance._workspaceSections.TryGetValue(key, out host);
            if (host == null) return;

            if (key == "СХРОН" && _instance._sellJunkNavBtn != null)
            {
                _instance._sellJunkNavBtn.interactable = !locked;
                var stxt = _instance._sellJunkNavBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (stxt != null) stxt.color = locked ? TextDim : FastMenuWidgets.TextGold;
            }

            if (!locked)
            {
                if (_instance._sectionLockOverlays.TryGetValue(key, out var existing) && existing.Overlay != null)
                    existing.Overlay.SetActive(false);
                return;
            }

            if (!_instance._sectionLockOverlays.TryGetValue(key, out var entry) || entry.Overlay == null)
            {
                var ov = FastMenuWidgets.CreatePanel($"SectionLock_{key}", host.transform,
                    Vector2.zero, Vector2.one, new Color(0.14f, 0.15f, 0.17f, 0.78f), FastMenuWidgets.BorderOlive);
                var img = ov.GetComponent<Image>();
                if (img != null) img.raycastTarget = true;
                var txt = FastMenuWidgets.CreateText(ov.transform, _instance._tarkovFont, reason, 14f,
                    new Vector2(0.08f, 0.20f), new Vector2(0.92f, 0.80f),
                    TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
                txt.raycastTarget = false;
                entry = (ov, txt);
                _instance._sectionLockOverlays[key] = entry;
            }
            entry.Label.text = reason;
            entry.Overlay.SetActive(true);
            entry.Overlay.transform.SetAsLastSibling();
        }

        public static void UnlockAllSections()
        {
            if (_instance == null) return;
            if (_instance._sectionLockOverlays != null)
            {
                foreach (var kv in _instance._sectionLockOverlays)
                {
                    if (kv.Value.Overlay != null)
                        kv.Value.Overlay.SetActive(false);
                }
            }
            if (_instance._sellJunkNavBtn != null)
            {
                _instance._sellJunkNavBtn.interactable = true;
                var stxt = _instance._sellJunkNavBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (stxt != null) stxt.color = FastMenuWidgets.TextGold;
            }
            _instance.SetMapAndTimeLocked(false);
        }

        private void SetMapAndTimeLocked(bool locked)
        {
            if (_mapBtn != null) _mapBtn.interactable = !locked;
            if (_timeBtn != null) _timeBtn.interactable = !locked;
            if (_mapBtnText != null) _mapBtnText.color = locked ? TextDim : TextBeige;
            if (_timeBtnText != null) _timeBtnText.color = locked ? TextDim : TextBeige;
            if (locked)
            {
                if (_mapDropdown != null) _mapDropdown.SetActive(false);
                if (_timeDropdown != null) _timeDropdown.SetActive(false);
            }
        }

        public static void LockSectionsForFinalRaidSync()
        {
            CustomMissingBuyWindow.CloseActive();
            CustomMedicineWindow.CloseActive();
            CustomInspectWindow.CloseAll();
            FastMenuWidgets.CloseContextMenu();
            FastMenuWidgets.HideTooltip();
            if (_instance == null || !FastMenuPlugin.WorkWithProfileDuringLoading.Value) return;
            try
            {
                var liveProfile = CustomDragState.InvController?.Profile as Profile ?? CustomDragState.EftSession?.Profile;
                if (liveProfile != null && _instance._menuOp != null)
                {
                    AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.SetValue(_instance._menuOp, liveProfile);
                    AccessTools.Method(typeof(MainMenuShowOperation), "StoreProfile")?.Invoke(_instance._menuOp, null);
                }
            }
            catch { }
            string msg = Loc.T("СИНХРОНИЗАЦИЯ ПРОФИЛЯ\nПЕРЕД ВХОДОМ В РЕЙД...", "SYNCING PROFILE\nBEFORE ENTERING RAID...");
            foreach (var key in new[] { "ПЕРСОНАЖ", "СХРОН", "ТОРГОВЦЫ", "БАРАХОЛКА", "УБЕЖИЩЕ", "КВЕСТЫ", "СБОРКИ", "СООБЩЕНИЯ", "СОРТ. СТОЛ" })
                SetSectionLock(key, true, msg);
            if (_instance._raidBannerText != null)
                _instance._raidBannerText.text = Loc.T("СИНХРОНИЗАЦИЯ ПРОФИЛЯ...", "SYNCING PROFILE...");
        }

        public static void ShowRaidLoadingScreen(List<string>? playerNames)
        {
            var ui = EnsureInstance();
            ui.RefreshFont();
            ui.EnsureMainShellBuilt();
            ui.EnsureLoadingBuilt();
            CustomSettingsView.ApplySavedSettingsOnStartup();

            if (IsTransitLoading || !FastMenuPlugin.WorkWithProfileDuringLoading.Value)
            {
                ui._raidLoadingActive = true;
                ui.SetMapAndTimeLocked(true);
                ui._raidCancelling = false;
                if (ui._mainRoot != null) ui._mainRoot.SetActive(false);
                if (ui._loadingRoot != null) ui._loadingRoot.SetActive(true);
                if (ui._loadingPlayersPanel != null && playerNames != null && playerNames.Count > 0)
                {
                    ui._loadingPlayersPanel.SetActive(true);
                    if (ui._loadingPlayersText != null)
                        ui._loadingPlayersText.text = string.Join("\n", playerNames.Select(n => $"• {n}"));
                }
                UpdateLoadingProgress(IsTransitLoading ? Loc.T("ПЕРЕХОД НА ЛОКАЦИЮ...", "TRANSITING TO LOCATION...") : Loc.Eft("Map loading..."), IsTransitLoading ? 0.35f : 0.12f);
                return;
            }

            CustomDragState.IsRaidLoadingLocked = true;
            if (CustomDragState.InvController != null)
                CustomDragState.InvController.Locked = false;
            CustomDragState.EndDrag();

            if (ui._loadingRoot != null) ui._loadingRoot.SetActive(false);
            if (ui._mainRoot != null) ui._mainRoot.SetActive(true);

            // Phase 1: lock ПЕРСОНАЖ (equipment) and СОРТ. СТОЛ (sorting table); all other sections stay open until LocalGameCreate
            UnlockAllSections();
            SetSectionLock("ПЕРСОНАЖ", true,
                Loc.T(
                    "ЗАГРУЗКА РЕЙДА\nЭКИПИРОВКА ПЕРСОНАЖА ЗАБЛОКИРОВАНА\n\nВы можете работать со схроном, торговцами,\nбарахолкой, квестами и убежищем.",
                    "LOADING RAID\nCHARACTER EQUIPMENT IS LOCKED\n\nYou can still use stash, traders,\nflea market, quests, and hideout."));
            SetSectionLock("СОРТ. СТОЛ", true,
                Loc.T(
                    "ЗАГРУЗКА РЕЙДА\nСОРТИРОВОЧНЫЙ СТОЛ ЗАБЛОКИРОВАН\n\nВы можете работать со схроном, торговцами,\nбарахолкой, квестами и убежищем.",
                    "LOADING RAID\nSORTING TABLE IS LOCKED\n\nYou can still use stash, traders,\nflea market, quests, and hideout."));

            if ((ui._workspaceSections.TryGetValue("ПЕРСОНАЖ", out var charSec) && charSec.activeSelf) ||
                (ui._workspaceSections.TryGetValue("СОРТ. СТОЛ", out var sortSec) && sortSec.activeSelf))
                ui.ToggleWorkspaceSection("ТОРГОВЦЫ");

            if (ui._raidBannerGo != null)
            {
                bool showFikaHostBar = IsFikaLoaded() && !ui._fikaCurrentRoleIsClient && !IsTransitLoading;
                ui._raidBannerGo.SetActive(true);
                if (ui._fikaWaitToggleBtn != null)
                    ui._fikaWaitToggleBtn.gameObject.SetActive(showFikaHostBar);
                if (ui._fikaLaunchNowBtn != null)
                    ui._fikaLaunchNowBtn.gameObject.SetActive(false);
                ui.RefreshFikaWaitToggleVisual();
            }

            ui._raidLoadingActive = true;
            ui.SetMapAndTimeLocked(true);
            ui._raidCancelling = false;
            ui._displayProgress = 0.05f;
            ui._targetProgress = 0.12f;
            ui._statusText = Loc.T("ЗАГРУЗКА КАРТЫ", "LOADING MAP");
            if (ui._raidBannerText != null)
                ui._raidBannerText.text = ui._fikaCurrentRoleIsClient ? Loc.T("ПОДКЛ. К ХОСТУ", "JOINING HOST") : Loc.T("ЗАГРУЗКА КАРТЫ", "LOADING MAP");
        }

        private void RefreshFikaWaitToggleVisual()
        {
            if (_fikaWaitToggleBtn != null)
            {
                bool canUse = IsFikaLoaded() && !IsTransitLoading && !_fikaCurrentRoleIsClient && !_fikaStartTriggeredThisRaid &&
                    (_fikaLaunchNowBtn == null || !_fikaLaunchNowBtn.gameObject.activeSelf);
                if (_fikaWaitToggleBtn.gameObject.activeSelf != canUse)
                    _fikaWaitToggleBtn.gameObject.SetActive(canUse);
            }
            if (_fikaWaitToggleTxt != null)
            {
                _fikaWaitToggleTxt.text = _fikaWaitForFriendsThisRaid ? Loc.T("☑ ЖДАТЬ ДРУЗЕЙ", "☑ WAIT FOR FRIENDS") : Loc.T("☐ ЖДАТЬ ДРУЗЕЙ", "☐ WAIT FOR FRIENDS");
                _fikaWaitToggleTxt.color = _fikaWaitForFriendsThisRaid ? FastMenuWidgets.TextGreen : TextBeige;
            }
            if (_fikaWaitToggleImg != null)
                _fikaWaitToggleImg.color = _fikaWaitForFriendsThisRaid ? BtnPlay : BtnNormal;
        }

        public static void UpdateRaidLoadingProgress(string status, float? progress)
        {
            if (_instance == null || !_instance._raidLoadingActive) return;
            if (IsTransitLoading || !FastMenuPlugin.WorkWithProfileDuringLoading.Value)
            {
                float p = progress.HasValue ? Mathf.Max(_instance._targetProgress, Mathf.Clamp01(progress.Value)) : Mathf.Min(0.95f, _instance._targetProgress + 0.12f);
                UpdateLoadingProgress(string.IsNullOrEmpty(status) ? (IsTransitLoading ? Loc.T("ПЕРЕХОД НА ЛОКАЦИЮ...", "TRANSITING TO LOCATION...") : Loc.Eft("Map loading...")) : status, p);
                return;
            }
            bool changed = !string.IsNullOrEmpty(status) && status != _instance._statusText;
            if (!string.IsNullOrEmpty(status)) _instance._statusText = status;
            if (progress.HasValue)
                _instance._targetProgress = Mathf.Max(_instance._targetProgress, Mathf.Clamp01(progress.Value));
            else if (changed)
                _instance._targetProgress = Mathf.Min(0.95f, _instance._targetProgress + 0.14f);

            if (_instance._raidBannerText != null && (_instance._fikaLaunchNowBtn == null || !_instance._fikaLaunchNowBtn.gameObject.activeSelf))
                _instance._raidBannerText.text = _instance._fikaCurrentRoleIsClient ? Loc.T("ПОДКЛ. К ХОСТУ", "JOINING HOST") : Loc.T("ЗАГРУЗКА КАРТЫ", "LOADING MAP");
        }

        public static void HideRaidLoadingScreen()
        {
            if (_instance == null) return;
            _instance._customTradersView?.ClosePopups();
            _instance._customCharView?.ClosePopups();
            for (int i = _instance.transform.childCount - 1; i >= 0; i--)
            {
                var child = _instance.transform.GetChild(i).gameObject;
                if (child == _instance._mainRoot || child == _instance._loadingRoot ||
                    child == _instance._raidBannerGo || child == _instance._loadingPlayersPanel)
                    continue;
                Destroy(child);
            }
            _instance._raidLoadingActive = false;
            _instance._raidCancelRequested = false;
            _instance._raidCancelling = false;
            _instance._fikaStartTriggeredThisRaid = false;
            CustomDragState.IsRaidLoadingLocked = false;
            UnlockAllSections();
            if (_instance._raidBannerGo != null) _instance._raidBannerGo.SetActive(false);
            if (_instance._fikaWaitToggleBtn != null) _instance._fikaWaitToggleBtn.gameObject.SetActive(false);
            if (_instance._fikaLaunchNowBtn != null) _instance._fikaLaunchNowBtn.gameObject.SetActive(false);
            if (_instance._fikaLoadingRootStartBtn != null) _instance._fikaLoadingRootStartBtn.gameObject.SetActive(false);
            if (_instance._fikaWaitToggleBtn != null) _instance._fikaWaitToggleBtn.gameObject.SetActive(false);
            if (_instance._fikaLaunchNowBtn != null) _instance._fikaLaunchNowBtn.gameObject.SetActive(false);
            if (_instance._fikaLoadingRootStartBtn != null) _instance._fikaLoadingRootStartBtn.gameObject.SetActive(false);
            if (_instance._loadingPlayersPanel != null) _instance._loadingPlayersPanel.SetActive(false);
            if (_instance._loadingRoot != null) _instance._loadingRoot.SetActive(false);
            if (CustomDragState.IsActuallyInRaid && _instance._mainRoot != null)
            {
                _instance._mainRoot.SetActive(false);
            }
        }

        public static void OpenGuidedBuildForWeapon(Weapon weapon)
        {
            if (weapon == null || _instance == null) return;
            if (_instance._mainRoot != null && !_instance._mainRoot.activeSelf)
                _instance._mainRoot.SetActive(true);
            bool alreadyActive = _instance._workspaceSections.TryGetValue("СБОРКИ", out var bGo) && bGo.activeSelf;
            if (!alreadyActive)
            {
                _instance._customBuildsView?.PrepareExternalOpen(weapon, weapon.LocalizedShortName());
                _instance.ToggleWorkspaceSection("СБОРКИ");
            }
            else
            {
                _instance._customBuildsView?.OpenWeaponForGuidedBuild(weapon);
            }
        }

        public static void OpenWeaponBuildInBuildsTab(Weapon? weapon, string? title)
        {
            if (weapon == null || _instance == null) return;
            if (_instance._mainRoot != null && !_instance._mainRoot.activeSelf)
                _instance._mainRoot.SetActive(true);
            bool alreadyActive = _instance._workspaceSections.TryGetValue("СБОРКИ", out var bGo) && bGo.activeSelf;
            if (!alreadyActive)
            {
                _instance._customBuildsView?.PrepareExternalOpen(weapon, title);
                _instance.ToggleWorkspaceSection("СБОРКИ");
            }
            else
            {
                _instance._customBuildsView?.OpenBuildFromOutside(weapon, title);
            }
        }

        internal static void DevSwitchWorkspaceSection(string sectionName) => _instance?.ToggleWorkspaceSection(sectionName);
        internal static void DevStartRaid() => _instance?.OnStartOrCancelRaidClicked();

        public static void OpenRagfairSearchByTemplate(string templateId)
        {
            if (string.IsNullOrEmpty(templateId) || _instance == null) return;
            _instance.ToggleWorkspaceSection("БАРАХОЛКА");
            _instance._customRagfairView?.SearchOffers(handbookId: templateId);
        }

        public static void HideAllForRaid()
        {
            IsTransitLoading = false;
            IsInFirstPersonHideout = false;
            if (_cachedHideoutOwner != null)
            {
                try { _cachedHideoutOwner.enabled = false; } catch { }
                try { Destroy(_cachedHideoutOwner.gameObject); } catch { }
                _cachedHideoutOwner = null;
            }
            if (_cachedHideoutRear != null)
            {
                try
                {
                    var hud = _cachedHideoutRear.GetComponent<FirstPersonHideoutHUD>();
                    if (hud != null) hud.SetVisible(false);
                    _cachedHideoutRear.gameObject.SetActive(false);
                }
                catch { }
                _cachedHideoutRear = null;
            }
            try
            {
                foreach (var ho in UnityEngine.Object.FindObjectsOfType<EFT.HideoutPlayerOwner>(true))
                    if (ho != null) { ho.enabled = false; Destroy(ho.gameObject); }
                foreach (var hr in UnityEngine.Object.FindObjectsOfType<EFT.Hideout.HideoutScreenRear>(true))
                {
                    if (hr == null) continue;
                    var hud = hr.GetComponent<FirstPersonHideoutHUD>();
                    if (hud != null) hud.SetVisible(false);
                    hr.gameObject.SetActive(false);
                }
            }
            catch { }
            GameWorldStartedPatch.ResetRaidInputState();
            CustomInspectWindow.CloseAll();
            CustomMedicineWindow.CloseActive();
            CustomMissingBuyWindow.CloseActive();
            CustomMedicineWindow.CloseActive();
            FastMenuWidgets.CloseContextMenu();
            FastMenuWidgets.HideTooltip();
            if (EFT.UI.PreloaderUI.Instantiated)
            {
                try { EFT.UI.PreloaderUI.Instance.SetBlackImageAlpha(0f); } catch { }
            }
            if (_instance == null) return;
            _instance._customTradersView?.ClosePopups();
            _instance._customCharView?.ClosePopups();
            for (int i = _instance.transform.childCount - 1; i >= 0; i--)
            {
                var child = _instance.transform.GetChild(i).gameObject;
                if (child == _instance._mainRoot || child == _instance._loadingRoot ||
                    child == _instance._raidBannerGo || child == _instance._loadingPlayersPanel)
                    continue;
                Destroy(child);
            }
            _instance._raidLoadingActive = false;
            _instance._raidCancelRequested = false;
            _instance._raidCancelling = false;
            CustomDragState.IsRaidLoadingLocked = false;
            UnlockAllSections();
            if (_instance._raidBannerGo != null) _instance._raidBannerGo.SetActive(false);
            if (_instance._fikaWaitToggleBtn != null) _instance._fikaWaitToggleBtn.gameObject.SetActive(false);
            if (_instance._fikaLaunchNowBtn != null) _instance._fikaLaunchNowBtn.gameObject.SetActive(false);
            if (_instance._fikaLoadingRootStartBtn != null) _instance._fikaLoadingRootStartBtn.gameObject.SetActive(false);
            if (_instance._loadingPlayersPanel != null) _instance._loadingPlayersPanel.SetActive(false);
            if (_instance._loadingRoot != null) _instance._loadingRoot.SetActive(false);
            if (_instance._mainRoot != null) _instance._mainRoot.SetActive(false);
        }

        public static void ShowLoadingScreen(Sprite? backgroundSprite, string statusText, float progress)
        {
            var ui = EnsureInstance();
            ui.EnsureLoadingBuilt();

            ui._raidLoadingActive = false;
            if (ui._loadingPlayersPanel != null) ui._loadingPlayersPanel.SetActive(false);

            if (backgroundSprite != null)
            {
                ui._loadingBgImage.sprite = backgroundSprite;
                ui._loadingBgImage.color = Color.white;
            }
            else
            {
                ui._loadingBgImage.color = new Color(0.05f, 0.05f, 0.06f, 1f);
            }

            ui._loadingRoot.SetActive(true);
            if (ui._mainRoot != null) ui._mainRoot.SetActive(false);
            if (EFT.UI.PreloaderUI.Instantiated && EFT.UI.PreloaderUI.Instance?.MenuTaskBar != null)
            {
                EFT.UI.PreloaderUI.Instance.MenuTaskBar.transform.localScale = Vector3.zero;
                EFT.UI.PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
            }
            UpdateLoadingProgress(statusText, progress);
        }

        private async void CheckRagfairBlinkAsync()
        {
            if (_isCheckingRagfairBlink) return;
            var session = CustomDragState.EftSession;
            var social = session != null
                ? AccessTools.Property(session.GetType(), "SocialNetwork")?.GetValue(session) as SocialNetwork
                : null;
            if (social == null) return;
            _isCheckingRagfairBlink = true;
            try
            {
                var items = await CustomMessagesView.GetRagfairUnclaimedItemsAsync(social);
                _ragfairReturnCount = items.Count;
                _blinkRagfair = _ragfairReturnCount > 0;
            }
            catch
            {
                _ragfairReturnCount = 0;
                _blinkRagfair = false;
            }
            finally
            {
                _isCheckingRagfairBlink = false;
            }
        }

        private static string TranslateLoadingStatus(string status)
        {
            if (string.IsNullOrEmpty(status) || !Loc.IsRu) return status;
            if (status.IndexOf("Caching data", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Кэширование данных...";
            if (status.IndexOf("Map loading", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("Loading map", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Загрузка карты...";
            if (status.IndexOf("Loading loot", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Загрузка лута...";
            if (status.IndexOf("Creating loot pools", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Создание пулов лута...";
            if (status.IndexOf("Awaiting session start", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Ожидание начала сессии...";
            if (status.IndexOf("Synchronizing with other players", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Синхронизация с игроками...";
            if (status.IndexOf("Waiting for players", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Ожидание игроков...";
            if (status.IndexOf("Matching", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Поиск игры...";
            if (status.IndexOf("Deploying", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Высадка...";
            if (status.IndexOf("Leaving the game", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Выход из игры...";
            return status;
        }

        public static void UpdateLoadingProgress(string statusText, float progress)
        {
            if (_instance == null || _instance._loadingRoot == null) return;

            _instance._statusText = TranslateLoadingStatus(statusText);
            _instance._targetProgress = Mathf.Clamp01(progress);
        }

        public static void ShowEarlyBootShell(IEftSession? eftSession, Profile? profile)
        {
            if (profile == null) return;
            var ui = EnsureInstance();
            CustomDragState.IsScavSelected = false;
            CustomDragState.IsRagfairMode = false;
            CustomDragState.ActiveSellTrader = null;
            CustomDragState.BestSellPriceProvider = null;
            CustomDragState.OnQuickSellToTrader = null;
            ui.RefreshFont();
            ui.EnsureMainShellBuilt();
            CustomSettingsView.ApplySavedSettingsOnStartup();

            if (ui._loadingRoot != null) ui._loadingRoot.SetActive(false);
            ui._mainRoot.SetActive(true);
            if (ui._exitConfirmPopup != null) ui._exitConfirmPopup.SetActive(false);

            var earlyInv = new InventoryController(profile, true);
            ui.BindSessionAndProfile(eftSession, profile, earlyInv, null, null);
            ui.SetBackgroundLoading(true, Loc.T("ЗАГРУЗКА ИГРЫ...", "LOADING GAME..."));
            ui.CheckServerReconnectStatusAsync(eftSession);
            ShrinkSptWatermark();
        }

        public static void ShowTransitLoadingScreen()
        {
            InRaidInventoryHUD.CleanupAllRaidOverlays();
            IsTransitLoading = true;
            var ui = EnsureInstance();
            ShowLoadingScreen(GetCustomBootSprite() ?? ui._bootSplashSprite, Loc.T("ПЕРЕХОД НА ЛОКАЦИЮ...", "TRANSITING TO LOCATION..."), 0.15f);
        }

        public static void ShowPostRaidLoadingScreen()
        {
            InRaidInventoryHUD.CleanupAllRaidOverlays();
            GamePlayerOwner.IgnoreInputWithKeepResetLook = false;
            try { GamePlayerOwner.SetIgnoreInput(false); } catch { }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            var ui = EnsureInstance();
            ShowLoadingScreen(GetCustomBootSprite() ?? ui._bootSplashSprite, Loc.T("ВЫХОД ИЗ ИГРЫ...", "LEAVING GAME..."), 0.25f);
        }

        internal static MainMenuShowOperation? CurrentMenuOp => _instance?._menuOp;

        public static void ShowPostRaidMainMenu()
        {
            CustomDragState.IsRaidLoadingLocked = false;
            UnlockAllSections();
            InRaidInventoryHUD.CleanupAllRaidOverlays();
            GamePlayerOwner.IgnoreInputWithKeepResetLook = false;
            try { GamePlayerOwner.SetIgnoreInput(false); } catch { }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            var ui = EnsureInstance();
            ui._returningFromRaid = true;
            ui._isPostRaidFastUnlocked = false;
            ui._isSelfReady = false;
            ui._autoStartingGroupRaid = false;
            try { ui._playersCtrl?.SetCurrentPlayerReadyStatus(false, null); } catch { }
            ui.RefreshFont();
            ui.EnsureMainShellBuilt();
            CustomSettingsView.ApplySavedSettingsOnStartup();
            if (ui._loadingRoot != null) ui._loadingRoot.SetActive(false);
            ui._mainRoot.SetActive(true);
            ui.SetBackgroundLoading(true, Loc.T("ВЫГРУЗКА РЕЙДА...", "UNLOADING RAID..."));

            CustomMissingBuyWindow.CloseActive();
            CustomMedicineWindow.CloseActive();
            CustomInspectWindow.CloseAll();
            FastMenuWidgets.CloseContextMenu();
            FastMenuWidgets.HideTooltip();

            string exitMsg = Loc.T("ВЫГРУЗКА РЕЙДА\nОЖИДАНИЕ СИНХРОНИЗАЦИИ С СЕРВЕРОМ...", "UNLOADING RAID\nWAITING FOR SERVER SYNC...");
            foreach (var key in new[] { "ПЕРСОНАЖ", "СХРОН", "ТОРГОВЦЫ", "БАРАХОЛКА", "УБЕЖИЩЕ", "КВЕСТЫ", "СБОРКИ", "СОРТ. СТОЛ" })
                SetSectionLock(key, true, exitMsg);
            // Messages and Settings don't depend on post-raid profile save -> unlock immediately
            SetSectionLock("СООБЩЕНИЯ", false);
            SetSectionLock("НАСТРОЙКИ", false);
            if (PostRaidStats.Count > 0)
                ui.ShowPostRaidWorkspace(PostRaidStats[0]);
            else
                ui.ToggleWorkspaceSection("ПЕРСОНАЖ");
        }

        public static bool OpenPostRaidInWorkspace(PostRaidStatEntry rs)
        {
            if (_instance == null || _instance._postRaidStatsHost == null || rs == null) return false;
            _instance.ShowPostRaidWorkspace(rs);
            return true;
        }

        private void ShowPostRaidWorkspace(PostRaidStatEntry rs)
        {
            if (_postRaidStatsHost == null || rs == null) return;
            CustomCharacterSubViews.BuildPostRaidWorkspaceContent(_postRaidStatsHost.transform, rs, _tarkovFont, () =>
            {
                ToggleWorkspaceSection("ПЕРСОНАЖ");
            });
            ToggleWorkspaceSection("СТАТИСТИКА РЕЙДА");
        }

        private async void FastUnlockPostRaidSectionsAsync()
        {
            try
            {
                var session = CustomDragState.EftSession;
                if (session == null) return;

                // Wait for LocalGame teardown & /raid/profile/save to settle
                for (int i = 0; i < 50; i++)
                {
                    if (_isPostRaidFastUnlocked || !_isBackgroundLoading) return;
                    if (!Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated) break;
                    await System.Threading.Tasks.Task.Delay(100);
                }
                await System.Threading.Tasks.Task.Delay(180);
                if (_isPostRaidFastUnlocked || !_isBackgroundLoading) return;

                try { await System.Threading.Tasks.Task.WhenAny(session.FlushOperationQueue(), System.Threading.Tasks.Task.Delay(4000)); } catch { }
                try { await System.Threading.Tasks.Task.WhenAny(session.GetProfiles(), System.Threading.Tasks.Task.Delay(4000)); } catch { }
                if (_isPostRaidFastUnlocked || !_isBackgroundLoading) return;

                var freshProfile = session.Profile;
                if (freshProfile != null)
                {
                    var invCtrl = new EFT.InventoryLogic.OfflineInventoryController(session, freshProfile, freshProfile.Id);
                    var healthCtrl = new EFT.HealthSystem.OfflineHealthController(freshProfile.Health, invCtrl, freshProfile.Skills, true);
                    BindSessionAndProfile(session, freshProfile, invCtrl, healthCtrl, CustomDragState.QuestController);

                    foreach (var key in new[] { "ПЕРСОНАЖ", "СХРОН", "ТОРГОВЦЫ", "БАРАХОЛКА", "УБЕЖИЩЕ", "КВЕСТЫ", "СБОРКИ", "СОРТ. СТОЛ" })
                        SetSectionLock(key, false);
                    _isPostRaidFastUnlocked = true;
                    SetBackgroundLoading(true, Loc.T("ВЫГРУЗКА УРОВНЯ...", "UNLOADING LEVEL..."));
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"FastUnlockPostRaidSectionsAsync: {ex.Message}");
            }
        }

        private void SetBackgroundLoading(bool active, string label)
        {
            _isBackgroundLoading = active;
            _backgroundLoadingLabel = label;
            if (_startRaidBtn != null)
                _startRaidBtn.gameObject.SetActive(!active);
            if (_bgStatusText != null)
            {
                _bgStatusText.gameObject.SetActive(active);
                if (active) _bgStatusText.text = label;
            }
        }

        private async System.Threading.Tasks.Task FinalizePostRaidMenuOpAsync(MainMenuShowOperation? menuOp)
        {
            try
            {
                // Wait for any in-flight healing or inventory transactions performed during fast post-raid unlock
                await CustomCharacterView.WaitIfHealingAsync();
                await CustomDragState.WaitPendingTransactionsAsync();
                var session = CustomDragState.EftSession;
                if (session != null)
                {
                    try { await session.FlushOperationQueue(); } catch { }
                    await System.Threading.Tasks.Task.Delay(120);
                    try { await session.FlushOperationQueue(); } catch { }
                }

                if (menuOp != null)
                {
                    CustomDragState.AchievementsController = AccessTools.Field(typeof(MainMenuShowOperation), "achievementsController")?.GetValue(menuOp) as EFT.Achievements.AchievementsController;
                    CustomDragState.PrestigeController = AccessTools.Field(typeof(MainMenuShowOperation), "_prestigeController")?.GetValue(menuOp) as EFT.Prestige.PrestigeController;
                }

                // Never bind stale menuOp.InventoryController / menuOp.HealthController created inside PrepareGame() before our fast-unlock actions flushed!
                if (session != null)
                {
                    try { await session.GetProfiles(); } catch { }
                }

                if (session?.Profile != null)
                {
                    if (menuOp != null)
                        AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.SetValue(menuOp, session.Profile);

                    var invCtrl = new EFT.InventoryLogic.OfflineInventoryController(session, session.Profile, session.Profile.Id);
                    var healthCtrl = new EFT.HealthSystem.OfflineHealthController(session.Profile.Health, invCtrl, session.Profile.Skills, true);
                    var qCtrl = menuOp?.QuestController ?? CustomDragState.QuestController;
                    BindSessionAndProfile(session, session.Profile, invCtrl, healthCtrl, qCtrl);
                }
                else if (CustomDragState.InvController != null)
                {
                    var qCtrl = menuOp?.QuestController;
                    if (qCtrl != null)
                    {
                        CustomDragState.QuestController = qCtrl;
                        _customQuestsView?.Rebind(qCtrl, session as EFT.Trading.ITradingSession);
                    }
                }
                else
                {
                    BindRealStashAndMoney();
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"FinalizePostRaidMenuOpAsync: {ex.Message}");
            }
        }

        public static void ShowMainShell(MainMenuShowOperation? menuOp)
        {
            if (IsTransitLoading) return;
            bool returningFromFpHideout = IsInFirstPersonHideout;
            IsInFirstPersonHideout = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            var ui = EnsureInstance();
            bool skipStaleRebind = false;
            ui._menuOp = menuOp;
            ui._isPostRaidFastUnlocked = false;
            ui._isSelfReady = false;
            ui._autoStartingGroupRaid = false;
            try { ui._playersCtrl?.SetCurrentPlayerReadyStatus(false, null); } catch { }
            CustomDragState.IsRaidLoadingLocked = false;
            if (CustomDragState.InvController != null)
                CustomDragState.InvController.Locked = false;
            UnlockAllSections();
            if (!skipStaleRebind)
                CustomDragState.IsScavSelected = false;
            bool isTradingActive = ui._workspaceSections.TryGetValue("ТОРГОВЦЫ", out var activeTrGo) && activeTrGo != null && activeTrGo.activeSelf;
            bool isRagfairActive = ui._workspaceSections.TryGetValue("БАРАХОЛКА", out var activeRfGo) && activeRfGo != null && activeRfGo.activeSelf;
            CustomDragState.IsRagfairMode = isRagfairActive;
            CustomDragState.ActiveSellTrader = isTradingActive ? ui._customTradersView?.ActiveTrader : null;
            CustomDragState.BestSellPriceProvider = isTradingActive ? (item => ui._customTradersView != null ? ui._customTradersView.GetBestSellOffer(item) : (null, 0, "₽")) : null;
            CustomDragState.OnQuickSellToTrader = isTradingActive ? (item => ui._customTradersView?.QuickSellItem(item)) : null;
            ui.RefreshFont();
            ui.EnsureMainShellBuilt();
            CustomSettingsView.ApplySavedSettingsOnStartup();

            if (ui._loadingRoot != null) ui._loadingRoot.SetActive(false);
            ui._mainRoot.SetActive(true);
            if (ui._exitConfirmPopup != null) ui._exitConfirmPopup.SetActive(false);

            ui.SetBackgroundLoading(false, "");
            if (IsFikaLoaded()) FikaCleanUp();
            ui.BindMatchmakerController();
            if (skipStaleRebind)
            {
                _ = ui.FinalizePostRaidMenuOpAsync(menuOp);
            }
            else
            {
                ui.BindRealStashAndMoney();
            }
            ui.ApplySavedOrDefaultLocationAndTime();
            ui.RefreshGroupWidget();
            if (returningFromFpHideout)
                ui.ToggleWorkspaceSection("УБЕЖИЩЕ");
            else if (ui._returningFromRaid)
            {
                ui._returningFromRaid = false;
                ui.ToggleWorkspaceSection("ПЕРСОНАЖ");
            }
            ShrinkSptWatermark();

            AudioListener.pause = false;
            if (AudioListener.volume <= 0.01f) AudioListener.volume = 1f;
            try
            {
                var sm = Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance;
                if (sm?.Sound?.Controller != null && !sm.Sound.Controller.IsBound)
                    sm.Sound.Controller.CreateBindings();
                sm?.Sound?.Settings?.ForceApplyVolumeSettings();

                if (Comfort.Common.Singleton<EFT.UI.GUISounds>.Instantiated)
                {
                    var gs = Comfort.Common.Singleton<EFT.UI.GUISounds>.Instance;
                    if (!gs.BackgroundMusicActive)
                    {
                        gs.BackgroundMusicActive = true;
                        gs.PlayMenuBackgroundMusic();
                    }
                }
            }
            catch (Exception exAudio)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] Audio init warning: {exAudio.Message}");
            }

            FastMenuPlugin.Log.LogInfo($"FastMenu shell shown in {FastMenuPlugin.BootTimer.Elapsed.TotalSeconds:F2}s");
        }

        private static readonly List<GameObject> _hiddenBottomBars = new();

        public static void SetSptBottomBarVisible(bool visible)
        {
            if (!visible)
            {
                _hiddenBottomBars.Clear();
                if (PreloaderUI.Instantiated && PreloaderUI.Instance != null)
                {
                    foreach (var tmp in PreloaderUI.Instance.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        if (tmp == null || string.IsNullOrEmpty(tmp.text)) continue;
                        if (tmp.text.IndexOf("SPT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            tmp.text.IndexOf("LOCAL", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            var go = tmp.transform.parent != null && tmp.transform.parent != PreloaderUI.Instance.transform
                                ? tmp.transform.parent.gameObject
                                : tmp.gameObject;
                            if (go.activeSelf)
                            {
                                go.SetActive(false);
                                _hiddenBottomBars.Add(go);
                            }
                        }
                    }
                    foreach (var img in PreloaderUI.Instance.GetComponentsInChildren<Image>(true))
                    {
                        if (img == null || !img.gameObject.activeInHierarchy) continue;
                        var rt = img.rectTransform;
                        if (rt != null && rt.anchorMin.y <= 0.02f && rt.anchorMax.y <= 0.08f && rt.rect.height > 10f && rt.rect.height <= 64f && rt.rect.width >= Screen.width * 0.5f)
                        {
                            img.gameObject.SetActive(false);
                            _hiddenBottomBars.Add(img.gameObject);
                        }
                    }
                }
            }
            else
            {
                foreach (var go in _hiddenBottomBars)
                {
                    if (go != null) go.SetActive(true);
                }
                _hiddenBottomBars.Clear();
            }
        }

        private static void ShrinkSptWatermark()
        {
            if (!PreloaderUI.Instantiated || PreloaderUI.Instance == null) return;
            foreach (var tmp in PreloaderUI.Instance.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (tmp == null || string.IsNullOrEmpty(tmp.text)) continue;
                if (tmp.text.IndexOf("SPT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tmp.text.IndexOf("LOCAL", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    tmp.fontSize = 12f;
                }
            }
        }

        private const string LabsAccessKeycardTpl = "5c94bbff86f7747ee735c08f";

        private static bool HasLabsKeycardInEquipment(InventoryController? invCtrl)
        {
            var eq = invCtrl?.Inventory?.Equipment;
            if (eq == null) return false;
            foreach (var it in eq.GetAllItems())
            {
                if (it != null && it.StringTemplateId == LabsAccessKeycardTpl)
                    return true;
            }
            return false;
        }

        private bool IsSelectedLocationLabs()
        {
            var raidSettings = AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_menuOp) as RaidSettings;
            string? locId = raidSettings?.SelectedLocation?.Id ?? raidSettings?.LocationId;
            return string.Equals(locId, "laboratory", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool EnableMenuProfiler;
        internal static string LastProfilerSummary = "";
        private int _lastScreenW;
        private int _lastScreenH;
        private FullScreenMode _lastFullScreenMode;
        private int _pendingLayoutRefreshFrames;

        internal static void NotifyDisplayLayoutChanged()
        {
            if (_instance != null)
                _instance._pendingLayoutRefreshFrames = 2;
        }

        private void RefreshActiveWorkspaceAfterDisplayChange()
        {
            Canvas.ForceUpdateCanvases();
            _customStash?.Refresh();
            foreach (var kv in _workspaceSections)
            {
                if (kv.Value != null && kv.Value.activeSelf && _sectionRefreshers.TryGetValue(kv.Key, out var refresher))
                {
                    refresher();
                    break;
                }
            }
            _customQuickSlots?.Refresh();
            CustomInspectWindow.RefreshAllOpen();
        }

        private void Update()
        {
            if (!IsInFirstPersonHideout && !CustomDragState.IsActuallyInRaid && _mainRoot != null && _mainRoot.activeInHierarchy)
            {
                if (_lastScreenW == 0)
                {
                    _lastScreenW = Screen.width;
                    _lastScreenH = Screen.height;
                    _lastFullScreenMode = Screen.fullScreenMode;
                }
                else if (Screen.width != _lastScreenW || Screen.height != _lastScreenH || Screen.fullScreenMode != _lastFullScreenMode)
                {
                    _lastScreenW = Screen.width;
                    _lastScreenH = Screen.height;
                    _lastFullScreenMode = Screen.fullScreenMode;
                    _pendingLayoutRefreshFrames = 2;
                }
                if (_pendingLayoutRefreshFrames > 0)
                {
                    _pendingLayoutRefreshFrames--;
                    if (_pendingLayoutRefreshFrames == 0)
                        RefreshActiveWorkspaceAfterDisplayChange();
                }
            }

            System.Diagnostics.Stopwatch? profSw = EnableMenuProfiler ? System.Diagnostics.Stopwatch.StartNew() : null;
            int gc0Before = EnableMenuProfiler ? GC.CollectionCount(0) : 0;
            int gc2Before = EnableMenuProfiler ? GC.CollectionCount(2) : 0;
            string? blinkBreakdown = null;
            if (!IsInFirstPersonHideout && !CustomDragState.IsActuallyInRaid && _mainRoot != null && _mainRoot.activeInHierarchy)
            {
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;
                if (UnityEngine.EventSystems.EventSystem.current != null && !UnityEngine.EventSystems.EventSystem.current.enabled)
                    UnityEngine.EventSystems.EventSystem.current.enabled = true;
                if (CommonUI.Instantiated && CommonUI.Instance?.HideoutScreenOverlay != null &&
                    CommonUI.Instance.HideoutScreenOverlay.gameObject.activeSelf)
                {
                    CommonUI.Instance.HideoutScreenOverlay.gameObject.SetActive(false);
                }

                if (Input.GetKeyDown(KeyCode.Escape) && !CustomSettingsView.IsListeningForKey)
                {
                    if (UnityEngine.Object.FindObjectOfType<ItemPreview3DRotator>() == null)
                    {
                        if (CustomTradersView.IsQuantityPopupOpen) CustomTradersView.CloseQuantityPopup();
                        else if (FastMenuWidgets.IsContextMenuOpen) FastMenuWidgets.CloseContextMenu();
                        else if (CustomMissingBuyWindow.IsOpen) CustomMissingBuyWindow.CloseActive();
                        else if (CustomMedicineWindow.IsOpen) CustomMedicineWindow.CloseActive();
                        else CustomInspectWindow.CloseTopOpen();
                    }
                }
            }
            CustomDragState.UpdateGhost();
            if (CustomRagfairView.AutoSellQueueItemIds.Count > 0)
                _ = CustomRagfairView.ProcessAutoSellQueueTickAsync(CustomDragState.EftSession, CustomDragState.InvController, ShowBottomRightToast);
            UpdateRagfairAutoSellBar();

            if ((_raidLoadingActive || IsTransitLoading || (_loadingRoot != null && _loadingRoot.activeSelf)) &&
                EFT.UI.PreloaderUI.Instantiated && EFT.UI.PreloaderUI.Instance?.MenuTaskBar != null &&
                EFT.UI.PreloaderUI.Instance.MenuTaskBar.gameObject.activeSelf)
            {
                EFT.UI.PreloaderUI.Instance.MenuTaskBar.transform.localScale = Vector3.zero;
                EFT.UI.PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
            }

            if (Input.GetKeyDown(KeyCode.F))
            {
                var sel = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
                if (sel == null || sel.GetComponent<TMP_InputField>() == null)
                    FastMenuWidgets.HandleSellHotkeyF();
            }

            if ((_mapDropdown != null && _mapDropdown.activeSelf ||
                 _timeDropdown != null && _timeDropdown.activeSelf ||
                 _friendsDropdown != null && _friendsDropdown.activeSelf) &&
                (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            {
                bool insideOpen = false;
                if (_mapDropdown != null && _mapDropdown.activeSelf &&
                    RectTransformUtility.RectangleContainsScreenPoint(_mapDropdown.GetComponent<RectTransform>(), Input.mousePosition, null))
                    insideOpen = true;
                if (_timeDropdown != null && _timeDropdown.activeSelf &&
                    RectTransformUtility.RectangleContainsScreenPoint(_timeDropdown.GetComponent<RectTransform>(), Input.mousePosition, null))
                    insideOpen = true;
                if (_friendsDropdown != null && _friendsDropdown.activeSelf &&
                    RectTransformUtility.RectangleContainsScreenPoint(_friendsDropdown.GetComponent<RectTransform>(), Input.mousePosition, null))
                    insideOpen = true;
                if (_mapBtnText != null && _mapBtnText.transform.parent is RectTransform mapBtnRt &&
                    RectTransformUtility.RectangleContainsScreenPoint(mapBtnRt, Input.mousePosition, null))
                    insideOpen = true;
                if (_timeBtnText != null && _timeBtnText.transform.parent is RectTransform timeBtnRt &&
                    RectTransformUtility.RectangleContainsScreenPoint(timeBtnRt, Input.mousePosition, null))
                    insideOpen = true;
                if (_groupWidgetBoxImg != null && _groupWidgetBoxImg.rectTransform != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(_groupWidgetBoxImg.rectTransform, Input.mousePosition, null))
                    insideOpen = true;
                if (!insideOpen)
                    CloseAllDropdowns(null);
            }

            if (_startRaidBtn != null)
            {
                bool isCachedHideoutWorld = _cachedHideoutRear != null &&
                    (!Comfort.Common.Singleton<EFT.GameWorld>.Instantiated ||
                     Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer is EFT.HideoutPlayer);
                bool oldRaidExiting = !_raidLoadingActive &&
                    ((!isCachedHideoutWorld && (Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated ||
                                                Comfort.Common.Singleton<EFT.GameWorld>.Instantiated)) ||
                     CustomDragState.IsActuallyInRaid ||
                     (RaidLoadingBlockerPatch.ActiveMatchmakerScreen != null && RaidLoadingBlockerPatch.ActiveMatchmakerScreen.gameObject.activeInHierarchy));

                if (_raidLoadingActive)
                {
                    _startRaidBtn.interactable = false;
                    if (_startRaidBtnImg != null)
                        _startRaidBtnImg.color = new Color(0.18f, 0.18f, 0.19f, 0.9f);
                    if (_startRaidBtnTxt != null)
                    {
                        _startRaidBtnTxt.text = Loc.Eft("Loading...");
                        _startRaidBtnTxt.color = TextDim;
                    }
                    if (_startRaidHover != null)
                        _startRaidHover.Text = Loc.T("Загрузка карты в процессе", "Map loading in progress");
                }
                else if (oldRaidExiting)
                {
                    _startRaidBtn.interactable = false;
                    if (_startRaidBtnImg != null)
                        _startRaidBtnImg.color = new Color(0.18f, 0.18f, 0.19f, 0.9f);
                    if (_startRaidBtnTxt != null)
                    {
                        _startRaidBtnTxt.text = Loc.T("ВЫХОД...", "EXITING...");
                        _startRaidBtnTxt.color = TextDim;
                    }
                    if (_startRaidHover != null)
                        _startRaidHover.Text = Loc.T("Дождитесь полного выхода из предыдущего рейда", "Waiting for previous raid to finish exiting");
                }
                else
                {
                    bool hasReconnect = _reconnectStatus != null;
                    bool scavBlocked = !hasReconnect && CustomDragState.IsScavSelected && CustomCharacterView.IsScavOnCooldown(out _);
                    bool readyBlocked = !hasReconnect && !AreAllGroupPlayersReady(out _);
                    bool sortingBlocked = !hasReconnect && CustomSortingTableView.HasItems(CustomDragState.InvController);
                    bool isLabsSelected = !hasReconnect && IsSelectedLocationLabs();
                    bool labsHasKey = !isLabsSelected || HasLabsKeycardInEquipment(CustomDragState.InvController);
                    bool labsBlocked = isLabsSelected && !labsHasKey;
                    string weaponBlockErr = "";
                    bool weaponBlocked = !hasReconnect && !CustomDragState.IsScavSelected &&
                        !CheckEquippedWeaponsCanFire(CustomDragState.InvController, null, out weaponBlockErr);
                    if (isLabsSelected && _mapBtnText != null)
                    {
                        _mapBtnText.enableWordWrapping = true;
                        string labsTitle = Loc.Eft("laboratory Name", "Лаборатория", "The Lab");
                        _mapBtnText.text = labsHasKey
                            ? labsTitle
                            : $"{labsTitle}\n<size=12><color=#E05050>{Loc.T("нет ключа доступа", "no access keycard")}</color></size>";
                    }
                    bool dimBtn = scavBlocked || readyBlocked || sortingBlocked || labsBlocked || weaponBlocked;
                    _startRaidBtn.interactable = !scavBlocked && !sortingBlocked && !labsBlocked && !weaponBlocked;
                    if (_startRaidBtnImg != null)
                        _startRaidBtnImg.color = dimBtn ? new Color(0.18f, 0.18f, 0.19f, 0.9f) : BtnPlay;
                    if (_startRaidBtnTxt != null)
                    {
                        _startRaidBtnTxt.text = hasReconnect ? Loc.T("ПРОДОЛЖИТЬ ИГРУ", "RECONNECT") : Loc.T("НАЧАТЬ ИГРУ", "START RAID");
                        _startRaidBtnTxt.color = dimBtn ? TextDim : new Color(0.95f, 0.85f, 0.55f, 1f);
                    }
                    if (_startRaidHover != null)
                    {
                        if (hasReconnect)
                        {
                            string locName = !string.IsNullOrEmpty(_reconnectStatus!.location)
                                ? $"{_reconnectStatus.location} Name".Localized()
                                : Loc.T("Рейд", "Raid");
                            _startRaidHover.Text = Loc.T($"Персонаж в рейде ({locName}) — нажмите для возврата в игру", $"Character is in raid ({locName}) — click to reconnect");
                        }
                        else
                        {
                            string baseWarn = weaponBlocked ? weaponBlockErr
                                : labsBlocked ? Loc.T("Нет ключ-карты доступа в TerraGroup Labs", "Missing TerraGroup Labs access keycard")
                                : sortingBlocked ? Loc.T("В сортировочном столе лежат предметы", "Sorting table contains items") : "";

                            var qRaidCont = CustomDragState.InvController?.Inventory?.QuestRaidItems;
                            if (qRaidCont != null)
                            {
                                var qItems = qRaidCont.GetAllItems().Where(i => i != null && i != qRaidCont).ToList();
                                if (qItems.Count > 0)
                                {
                                    string qNames = string.Join(", ", qItems.Select(Loc.ItemShortName));
                                    string qWarn = Loc.T(
                                        $"<color=#FF4848>⚠ В инвентаре квестовых предметов с собой: {qNames}</color>",
                                        $"<color=#FF4848>⚠ Quest items in in-raid quest inventory: {qNames}</color>");
                                    baseWarn = string.IsNullOrEmpty(baseWarn) ? qWarn : $"{baseWarn}\n{qWarn}";
                                }
                            }
                            _startRaidHover.Text = baseWarn;
                        }
                    }
                }
            }

            if (_mainRoot != null && _mainRoot.activeInHierarchy)
            {
                if (Time.unscaledTime >= _nextBlinkCheckAt)
                {
                    bool scanHeavy = _navScanDirty;
                    _navScanDirty = false;
                    _nextBlinkCheckAt = Time.unscaledTime + 3.5f;

                    var bSw = EnableMenuProfiler ? System.Diagnostics.Stopwatch.StartNew() : null;
                    int hCnt = CustomHideoutView.GetReadyProductionCount(CustomDragState.EftSession);
                    _blinkHideout = hCnt > 0;
                    double tHideout = bSw != null ? bSw.Elapsed.TotalMilliseconds : 0;

                    double tQuests = 0;
                    if (scanHeavy)
                    {
                        double q0 = bSw != null ? bSw.Elapsed.TotalMilliseconds : 0;
                        _cachedQuestNavCounts = CustomQuestsView.GetNavCounts(CustomDragState.QuestController, CustomDragState.InvController);
                        if (bSw != null) tQuests = bSw.Elapsed.TotalMilliseconds - q0;
                        _blinkSortingTable = CustomSortingTableView.HasItems(CustomDragState.InvController);
                    }
                    var (qAvail, qHand, qFin) = _cachedQuestNavCounts;
                    _blinkQuests = qAvail > 0 || qHand > 0 || qFin > 0;

                    if (_hideoutBlinkHover != null)
                        _hideoutBlinkHover.Text = _blinkHideout ? CustomHideoutView.GetReadyProductionTooltip(CustomDragState.EftSession) : "";
                    if (_questsBlinkHover != null)
                        _questsBlinkHover.Text = _blinkQuests ? Loc.T("<color=#E0C060>Квесты:</color>\nЕсть готовые квесты или несобранные награды", "<color=#E0C060>Quests:</color>\nReady quests or unclaimed rewards available") : "";
                    if (_ragfairBlinkHover != null)
                        _ragfairBlinkHover.Text = _blinkRagfair ? Loc.T("<color=#E0C060>Барахолка:</color>\nЕсть предметы или деньги к получению", "<color=#E0C060>Flea Market:</color>\nItems or money ready to claim") : "";
                    if (_sortBlinkHover != null)
                        _sortBlinkHover.Text = _blinkSortingTable ? Loc.T("<color=#E0C060>Сорт. стол:</color>\nНа сортировочном столе лежат предметы", "<color=#E0C060>Sorting Table:</color>\nSorting table contains items") : "";
                    if (_sellJunkBlinkHover != null)
                        _sellJunkBlinkHover.Text = _blinkSellJunk ? Loc.T("<color=#E0C060>Продать мусор:</color>\nВ схроне есть отмеченные на продажу предметы (F)", "<color=#E0C060>Sell Junk:</color>\nStash has items marked for sale (F)") : "";
                    double tMsg = 0;
                    if (_msgUnreadTxt != null || _msgRewardTxt != null)
                    {
                        double m0 = bSw != null ? bSw.Elapsed.TotalMilliseconds : 0;
                        var socialNet = HarmonyLib.AccessTools.Property(CustomDragState.EftSession?.GetType(), "SocialNetwork")?.GetValue(CustomDragState.EftSession) as SocialNetwork;
                        var (unreadCnt, rewardCnt) = CustomMessagesView.GetTotalUnreadAndRewardCounts(socialNet);
                        if (_msgUnreadTxt != null)
                        {
                            _msgUnreadTxt.text = unreadCnt > 0 ? unreadCnt.ToString() : "";
                            _msgUnreadTxt.gameObject.SetActive(unreadCnt > 0);
                        }
                        if (_msgRewardTxt != null)
                        {
                            _msgRewardTxt.text = rewardCnt > 0 ? rewardCnt.ToString() : "";
                            _msgRewardTxt.gameObject.SetActive(rewardCnt > 0);
                        }
                        if (bSw != null) tMsg = bSw.Elapsed.TotalMilliseconds - m0;
                    }
                    if (_questsAvailTxt != null || _questsHandoverTxt != null || _questsFinishTxt != null)
                    {
                        if (_questsAvailTxt != null) { _questsAvailTxt.text = qAvail > 0 ? qAvail.ToString() : ""; _questsAvailTxt.gameObject.SetActive(qAvail > 0); }
                        if (_questsHandoverTxt != null) { _questsHandoverTxt.text = qHand > 0 ? qHand.ToString() : ""; _questsHandoverTxt.gameObject.SetActive(qHand > 0); }
                        if (_questsFinishTxt != null) { _questsFinishTxt.text = qFin > 0 ? qFin.ToString() : ""; _questsFinishTxt.gameObject.SetActive(qFin > 0); }
                    }
                    if (_ragfairSlotsTxt != null)
                    {
                        var rf = CustomDragState.EftSession?.RagFair;
                        if (rf != null && rf.MaxOffersCount > 0)
                        {
                            _ragfairSlotsTxt.text = rf.MyOffersCount.ToString();
                            _ragfairSlotsTxt.gameObject.SetActive(true);
                        }
                        else
                        {
                            _ragfairSlotsTxt.gameObject.SetActive(false);
                        }
                    }
                    if (_ragfairClaimTxt != null)
                    {
                        _ragfairClaimTxt.text = _ragfairReturnCount > 0 ? _ragfairReturnCount.ToString() : "";
                        _ragfairClaimTxt.gameObject.SetActive(_ragfairReturnCount > 0);
                    }
                    if (_hideoutReadyTxt != null)
                    {
                        _hideoutReadyTxt.text = hCnt > 0 ? hCnt.ToString() : "";
                        _hideoutReadyTxt.gameObject.SetActive(hCnt > 0);
                    }
                    _customHideoutView?.CheckAndCompleteFinishedUpgrades();
                    if (bSw != null)
                        blinkBreakdown = $"Hideout={tHideout:F2}ms Quests={tQuests:F2}ms Msg={tMsg:F2}ms TotalBlink={bSw.Elapsed.TotalMilliseconds:F2}ms";
                }

                if (_moneyDirty && _boundStashForMoney != null)
                {
                    _moneyDirty = false;
                    UpdateMoneyDisplay(_boundStashForMoney);
                }

                if (Time.unscaledTime >= _nextRagfairBlinkCheckAt)
                {
                    _nextRagfairBlinkCheckAt = Time.unscaledTime + 10.0f;
                    CheckRagfairBlinkAsync();
                }

                float pulse = Mathf.PingPong(Time.unscaledTime * 2.4f, 1f);
                float sortPulse = Mathf.PingPong(Time.unscaledTime * 0.8f, 1f);
                var blinkColor = new Color(0.32f, 0.44f, 0.14f, 1f);
                bool hideoutActive = _workspaceSections.TryGetValue("УБЕЖИЩЕ", out var hdGo) && hdGo != null && hdGo.activeSelf;
                bool questsActive = _workspaceSections.TryGetValue("КВЕСТЫ", out var qGo) && qGo != null && qGo.activeSelf;
                bool ragfairActive = _workspaceSections.TryGetValue("БАРАХОЛКА", out var rfGo) && rfGo != null && rfGo.activeSelf;
                if (_hideoutNavBtnImg != null && _hideoutNavBtnImg.color != BtnNormal)
                    _hideoutNavBtnImg.color = BtnNormal;
                if (_questsNavBtnImg != null && _questsNavBtnImg.color != BtnNormal)
                    _questsNavBtnImg.color = BtnNormal;
                if (_ragfairNavBtnImg != null && _ragfairNavBtnImg.color != BtnNormal)
                    _ragfairNavBtnImg.color = BtnNormal;
                if (_sortingTableNavBtnImg != null)
                    _sortingTableNavBtnImg.color = _blinkSortingTable ? Color.Lerp(BtnNormal, blinkColor, sortPulse) : BtnNormal;
                if (_sellJunkNavBtnImg != null && _sellJunkNavBtnImg.color != BtnNormal)
                    _sellJunkNavBtnImg.color = BtnNormal;

                if (IsFikaLoaded() && !CustomDragState.IsActuallyInRaid)
                {
                    if (!_raidLoadingActive)
                    {
                        if (Time.unscaledTime >= _nextFikaPresenceSetAt)
                        {
                            _nextFikaPresenceSetAt = Time.unscaledTime + 15.0f;
                            SetFikaMenuPresenceAsync(0);
                        }
                        if (Time.unscaledTime >= _nextFikaPollAt)
                        {
                            _nextFikaPollAt = Time.unscaledTime + 3.5f;
                            PollFikaStateAsync(false);
                        }
                    }

                    if (_groupWidgetBoxImg != null)
                    {
                        bool hasOpenRaid = _fikaLobbies.Any(l => l.Status == 2 || (l.Status == 1 && l.LocalPlayerInRaid && !l.LocalPlayerDied));
                        _groupWidgetBoxImg.color = hasOpenRaid ? Color.Lerp(BtnNormal, blinkColor, pulse) : BtnNormal;
                    }
                }
            }

            if (profSw != null)
            {
                profSw.Stop();
                double totalMs = profSw.Elapsed.TotalMilliseconds;
                int d0 = GC.CollectionCount(0) - gc0Before;
                int d2 = GC.CollectionCount(2) - gc2Before;
                if (blinkBreakdown != null || totalMs >= 4.0)
                {
                    LastProfilerSummary = $"Update={totalMs:F2}ms GC(+{d0}/+{d2}) {blinkBreakdown ?? ""}".Trim();
                    FastMenuPlugin.Log.LogInfo($"[MenuProfiler] {LastProfilerSummary}");
                }
            }

            if (_raidLoadingActive && IsFikaLoaded() && !_raidCancelling)
            {
                TickFikaRaidLoading();
            }

            if (!IsInFirstPersonHideout && _cachedHideoutRear != null && !CustomDragState.IsActuallyInRaid)
            {
                foreach (var src in UnityEngine.Object.FindObjectsOfType<AudioSource>(false))
                {
                    if (src == null || src.mute || !src.isPlaying) continue;
                    if (src.GetComponentInParent<EFT.UI.GUISounds>() != null) continue;
                    src.mute = true;
                    _mutedHideoutAudio.Add(src);
                }
            }

            if (_toastGo != null && _toastGo.activeSelf && Time.unscaledTime >= _toastHideAt)
                _toastGo.SetActive(false);

            if (_loadingRoot != null && _loadingRoot.activeSelf && _progressFillRt != null)
            {
                if (_raidLoadingActive && _loadingSprites != null && _loadingSprites.Length > 1 && Time.unscaledTime >= _nextArtSwitchTime)
                {
                    _nextArtSwitchTime = Time.unscaledTime + 8f;
                    _loadingBgImage.sprite = _loadingSprites[UnityEngine.Random.Range(0, _loadingSprites.Length)];
                }

                _displayProgress = Mathf.MoveTowards(_displayProgress, _targetProgress, Time.unscaledDeltaTime * 1.6f);
                _progressFillRt.anchorMax = new Vector2(_displayProgress, 1f);

                if (_progressLabel != null)
                {
                    int pct = Mathf.RoundToInt(_displayProgress * 100f);
                    _progressLabel.text = $"{_statusText}  {pct}%";
                }
            }
        }

        private void TickFikaRaidLoading()
        {
            var playersProg = GetFikaLoadingPlayersProgress();
            if (_loadingRoot != null && _loadingRoot.activeSelf && _loadingPlayersPanel != null && _loadingPlayersText != null && playersProg.Count > 0)
            {
                _loadingPlayersPanel.SetActive(true);
                _loadingPlayersText.text = string.Join("\n", playersProg.Select(p => $"• {p.Nick} — {Mathf.RoundToInt(p.Pct)}%"));
            }

            if (_fikaStartTriggeredThisRaid) return;

            var fikaStartBtn = FindFikaStartButton();
            if (fikaStartBtn == null) return;

            int peers = GetFikaConnectedPeersCount();
            int totalPlayers = Mathf.Max(playersProg.Count, peers + 1);

            if (!_fikaCurrentRoleIsClient)
            {
                // Host mode: if playing solo (not waiting for friends and 0 peers connected), auto-start raid immediately!
                if (!_fikaWaitForFriendsThisRaid && peers == 0)
                {
                    TriggerFikaStartRaidNow();
                    return;
                }

                // Waiting for Radmin VPN friends -> show prominent Start Raid button
                _targetProgress = 1f;
                _statusText = Loc.T($"ОЖИДАНИЕ ИГРОКОВ ({totalPlayers}) — ГОТОВО К ВХОДУ", $"WAITING FOR PLAYERS ({totalPlayers}) — READY TO DEPLOY");
                if (_raidBannerText != null)
                {
                    string pSummary = playersProg.Count > 1
                        ? $"\n<size=12>{string.Join(" | ", playersProg.Select(p => $"{p.Nick}:{Mathf.RoundToInt(p.Pct)}%"))}</size>"
                        : "";
                    _raidBannerText.text = $"<color=#78E068>{Loc.T("КАРТА ГОТОВА", "MAP READY")}</color>{pSummary}";
                }
                if (_fikaWaitToggleBtn != null) _fikaWaitToggleBtn.gameObject.SetActive(false);
                if (_fikaLaunchNowBtn != null)
                {
                    _fikaLaunchNowBtn.gameObject.SetActive(true);
                    if (_fikaLaunchNowTxt != null)
                        _fikaLaunchNowTxt.text = Loc.T($"▶ В БОЙ! ({totalPlayers})", $"▶ DEPLOY! ({totalPlayers})");
                }
                if (_loadingRoot != null && _loadingRoot.activeSelf && _fikaLoadingRootStartBtn != null)
                {
                    _fikaLoadingRootStartBtn.gameObject.SetActive(true);
                    if (_fikaLoadingRootStartTxt != null)
                        _fikaLoadingRootStartTxt.text = Loc.T($"▶ НАЧАТЬ РЕЙД ({totalPlayers} ИГР.)", $"▶ START RAID ({totalPlayers} PL.)");
                }
            }
            else
            {
                // Client mode (when server has AnyoneCanStartRaid enabled)
                _targetProgress = 1f;
                _statusText = Loc.T("ОЖИДАНИЕ ЗАПУСКА ХОСТОМ...", "WAITING FOR HOST TO START...");
                if (_raidBannerText != null)
                    _raidBannerText.text = $"<color=#78E068>{Loc.T("ЖДЁМ СТАРТА ХОСТА", "WAITING FOR HOST")}</color>";
                if (_fikaWaitToggleBtn != null) _fikaWaitToggleBtn.gameObject.SetActive(false);
                if (_fikaLaunchNowBtn != null)
                {
                    _fikaLaunchNowBtn.gameObject.SetActive(true);
                    if (_fikaLaunchNowTxt != null) _fikaLaunchNowTxt.text = Loc.T("▶ ЗАПРОСИТЬ СТАРТ", "▶ REQUEST START");
                }
                if (_loadingRoot != null && _loadingRoot.activeSelf && _fikaLoadingRootStartBtn != null)
                {
                    _fikaLoadingRootStartBtn.gameObject.SetActive(true);
                    if (_fikaLoadingRootStartTxt != null) _fikaLoadingRootStartTxt.text = Loc.T("▶ ЗАПРОСИТЬ СТАРТ РЕЙДА", "▶ REQUEST RAID START");
                }
            }
        }

        private void InitCanvas()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Below PreloaderUI/ItemUiContext so dragged items, tooltips and context menus render on top!
            _canvas.sortingOrder = 50;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            FastMenuWidgets.ApplyAdaptiveCanvasScale(scaler);

            gameObject.AddComponent<GraphicRaycaster>();
            RefreshFont();
        }

        private void RefreshFont()
        {
            var allFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            _tarkovFont = allFonts.FirstOrDefault(f => f != null && f.name.IndexOf("Bender", StringComparison.OrdinalIgnoreCase) >= 0)
                          ?? TMP_Settings.defaultFontAsset
                          ?? allFonts.FirstOrDefault(f => f != null);

            if (_tarkovFont != null)
            {
                foreach (var tmp in GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    tmp.font = _tarkovFont;
                }
            }
        }

        private void EnsureLoadingBuilt()
        {
            if (_loadingRoot != null) return;

            _loadingRoot = CreateRect("LoadingRoot", transform, Vector2.zero, Vector2.one, BgBlack);
            var loadCanvas = _loadingRoot.AddComponent<Canvas>();
            loadCanvas.overrideSorting = true;
            loadCanvas.sortingOrder = 15000;
            _loadingRoot.AddComponent<GraphicRaycaster>();

            var bgObj = CreateRect("BackgroundArt", _loadingRoot.transform, Vector2.zero, Vector2.one, new Color(0.05f, 0.05f, 0.06f, 1f));
            _loadingBgImage = bgObj.GetComponent<Image>();
            _loadingBgImage.preserveAspect = false;

            CreateRect("DarkOverlay", _loadingRoot.transform, Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.25f));

            // Borderless progress container in bottom-right
            var barBox = CreateRect("ProgressBox", _loadingRoot.transform,
                new Vector2(0.68f, 0.03f), new Vector2(0.98f, 0.085f),
                new Color(0.04f, 0.045f, 0.05f, 0.88f));

            var track = CreateRect("Track", barBox.transform, new Vector2(0.03f, 0.16f), new Vector2(0.97f, 0.40f), new Color(0.14f, 0.15f, 0.16f, 1f));
            var fillObj = CreateRect("Fill", track.transform, Vector2.zero, new Vector2(0.05f, 1f), FillGray);
            _progressFillRt = fillObj.GetComponent<RectTransform>();

            _progressLabel = CreateText(barBox.transform, Loc.T("Инициализация... 0%", "Initializing... 0%"), 15f,
                new Vector2(0.03f, 0.44f), new Vector2(0.97f, 0.92f),
                TextAlignmentOptions.MidlineLeft, TextBeige);

            _fikaLoadingRootStartBtn = CreateButton(_loadingRoot.transform, Loc.T("▶ НАЧАТЬ РЕЙД", "▶ START RAID"),
                new Vector2(0.73f, 0.098f), new Vector2(0.98f, 0.158f),
                new Color(0.18f, 0.42f, 0.16f, 0.98f), new Color(0.78f, 1f, 0.72f, 1f),
                () => TriggerFikaStartRaidNow());
            _fikaLoadingRootStartTxt = _fikaLoadingRootStartBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (_fikaLoadingRootStartTxt != null) _fikaLoadingRootStartTxt.fontSize = 15f;
            _fikaLoadingRootStartBtn.gameObject.SetActive(false);

            // Left players list (borderless, no background, no header, no numbers)
            _loadingPlayersPanel = CreateRect("RaidPlayersPanel", _loadingRoot.transform,
                new Vector2(0.025f, 0.45f), new Vector2(0.28f, 0.94f), Color.clear);
            _loadingPlayersPanel.GetComponent<Image>().raycastTarget = false;
            _loadingPlayersText = CreateText(_loadingPlayersPanel.transform, "", 16f,
                Vector2.zero, Vector2.one,
                TextAlignmentOptions.TopLeft, TextBeige);
            _loadingPlayersText.raycastTarget = false;
            _loadingPlayersPanel.SetActive(false);
        }

        private void EnsureMainShellBuilt()
        {
            if (_mainRoot != null) return;

            _mainRoot = CreateRect("MainShellRoot", transform, Vector2.zero, Vector2.one, BgBlack);

            // 1. TOP BAR (0.956 .. 0.996 Y)
            BuildTopBar(_mainRoot.transform);

            // 2. LEFT WORKSPACE (0.004 .. 0.674 X, 0.008 .. 0.950 Y)
            _leftWorkspace = CreatePanel("LeftWorkspace", _mainRoot.transform,
                new Vector2(0.004f, 0.008f), new Vector2(0.674f, 0.950f),
                PanelDark, BorderOlive);

            // 3. RIGHT SIDE: Search + Money (0.916 .. 0.950 Y)
            BuildStashHeader(_mainRoot.transform);

            // 4. RIGHT SIDE: Stash Area (0.082 .. 0.910 Y)
            _stashArea = CreatePanel("StashArea", _mainRoot.transform,
                new Vector2(0.680f, 0.082f), new Vector2(0.996f, 0.910f),
                PanelDark, BorderOlive);
            _stashArea.AddComponent<RectMask2D>();

            // 5. RIGHT SIDE: Quick Access Slots (0.008 .. 0.074 Y)
            BuildQuickSlotsBar(_mainRoot.transform);

            // 6. Build Top-bar Dropdowns LAST so they render ON TOP of workspace & MoneyBar
            BuildMapDropdown(_mainRoot.transform);
            BuildTimeDropdown(_mainRoot.transform);
            BuildFriendsDropdown(_mainRoot.transform);
            BuildExitDropdown(_mainRoot.transform);
        }

        private void BindRealStashAndMoney()
        {
            if (_stashArea == null) return;
            var eftSession = (_menuOp != null ? AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession : null)
                ?? CustomDragState.EftSession;
            var profile = (_menuOp != null ? AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.GetValue(_menuOp) as Profile : null)
                ?? _menuOp?.InventoryController?.Profile as Profile
                ?? eftSession?.Profile;
            if (_menuOp != null)
            {
                CustomDragState.AchievementsController = AccessTools.Field(typeof(MainMenuShowOperation), "achievementsController")?.GetValue(_menuOp) as EFT.Achievements.AchievementsController;
                CustomDragState.PrestigeController = AccessTools.Field(typeof(MainMenuShowOperation), "_prestigeController")?.GetValue(_menuOp) as EFT.Prestige.PrestigeController;
            }
            var invCtrl = _menuOp?.InventoryController;
            bool ownerMismatch = invCtrl != null &&
                ((invCtrl.Inventory?.Equipment != null && invCtrl.Inventory.Equipment.Owner != invCtrl) ||
                 (invCtrl.Inventory?.Stash != null && invCtrl.Inventory.Stash.Owner != invCtrl));
            if ((invCtrl == null || invCtrl.Inventory?.Stash == null || ownerMismatch) && eftSession != null && profile != null)
            {
                invCtrl = new EFT.InventoryLogic.OfflineInventoryController(eftSession, profile, profile.Id);
                FastMenuPlugin.Log.LogInfo($"[FastMenu] BindRealStashAndMoney: created fresh OfflineInventoryController for {profile.Id} (ownerMismatch={ownerMismatch})");
            }
            var healthCtrl = _menuOp?.HealthController;
            if (healthCtrl == null && profile?.Health != null && invCtrl != null)
            {
                var createdHc = new EFT.HealthSystem.OfflineHealthController(profile.Health, invCtrl, profile.Skills, true);
                if (_menuOp != null)
                    AccessTools.Field(typeof(MainMenuShowOperation), "_healthController")?.SetValue(_menuOp, createdHc);
                healthCtrl = createdHc;
            }
            var qCtrl = _menuOp?.QuestController ?? CustomDragState.QuestController;
            BindSessionAndProfile(eftSession, profile, invCtrl, healthCtrl, qCtrl);
        }

        private void BindSessionAndProfile(IEftSession? eftSession, Profile? profile, InventoryController? invController,
            EFT.HealthSystem.IHealthController? healthController, EFT.Quests.QuestController? questController)
        {
            if (_stashArea == null) return;

            try
            {
                var stash = invController?.Inventory?.Stash;
                if (invController == null || stash == null) return;
                CustomDragState.InvController = invController;
                FastMenuPlugin.Log.LogInfo($"[FastMenu] BindSessionAndProfile: invCtrl={invController.GetType().Name}, eqOwner={invController.Inventory?.Equipment?.Owner?.GetType().Name}, stashOwner={invController.Inventory?.Stash?.Owner?.GetType().Name}");
                if (eftSession != null) CustomDragState.EftSession = eftSession;
                if (eftSession is EFT.Trading.ITradingSession ts)
                {
                    CustomDragState.TradingSession = ts;
                    if (stash.Grid != null && ts.Traders != null)
                    {
                        var stashGridField = AccessTools.Field(typeof(EFT.Trading.Assortment), "_stashGrid");
                        foreach (var tr in ts.Traders)
                        {
                            var assort = tr?.CurrentAssortment;
                            if (assort != null && stashGridField != null)
                                stashGridField.SetValue(assort, stash.Grid);
                        }
                    }
                }
                if (questController != null) CustomDragState.QuestController = questController;

                if (_customStash == null)
                {
                    _customStash = _stashArea.AddComponent<CustomStashView>();
                    _customStash.Init(stash, invController, transform, _tarkovFont);
                }
                else
                {
                    _customStash.Rebind(stash, invController);
                }

                var offlineHealth = healthController as EFT.HealthSystem.OfflineHealthController;
                CustomDragState.HealthController = offlineHealth;
                if (_customCharView != null) _customCharView.Rebind(invController, offlineHealth, profile);
                if (_customTradersView != null) _customTradersView.Rebind(eftSession as EFT.Trading.ITradingSession, invController);
                if (_customQuestsView != null && questController != null)
                {
                    CustomDragState.QuestController = questController;
                    _customQuestsView.Rebind(questController, eftSession as EFT.Trading.ITradingSession);
                }
                if (_customRagfairView != null) _customRagfairView.Rebind(eftSession);
                if (_customBuildsView != null) _customBuildsView.Rebind(eftSession?.WeaponBuildsStorage);
                if (_customHideoutView != null) _customHideoutView.Rebind(eftSession);
                if (_customSortingTableView != null) _customSortingTableView.Rebind(invController);
                if (_workspaceSections.TryGetValue("ТОРГОВЦЫ", out var trSecGo) && trSecGo != null && trSecGo.activeSelf && _customTradersView != null)
                {
                    CustomDragState.ActiveSellTrader = _customTradersView.ActiveTrader;
                    CustomDragState.BestSellPriceProvider = item => _customTradersView.GetBestSellOffer(item);
                    CustomDragState.OnQuickSellToTrader = item => _customTradersView.QuickSellItem(item);
                }
                if (_customMessagesView != null)
                {
                    var socialRebind = eftSession != null ? AccessTools.Property(eftSession.GetType(), "SocialNetwork")?.GetValue(eftSession) as SocialNetwork : null;
                    _customMessagesView.Rebind(socialRebind, invController);
                }

                if (_leftWorkspace != null && _workspaceSections.Count == 0)
                {
                    var charHost = CreateRect("CustomCharacterHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    _customCharView = charHost.AddComponent<CustomCharacterView>();
                    RegisterSection("ПЕРСОНАЖ", charHost, () => _customCharView.Refresh());
                    try { _customCharView.Init(invController, offlineHealth, profile, transform, _tarkovFont); }
                    catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"CharView Init: {ex.Message}"); }

                    var questsHost = CreateRect("CustomQuestsHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    _customQuestsView = questsHost.AddComponent<CustomQuestsView>();
                    RegisterSection("КВЕСТЫ", questsHost, () => _customQuestsView.Refresh());
                    CustomDragState.QuestController = questController;
                    try { _customQuestsView.Init(questController, eftSession as EFT.Trading.ITradingSession, _tarkovFont); }
                    catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"QuestsView Init: {ex.Message}"); }

                    if (eftSession is EFT.Trading.ITradingSession tradingSession)
                    {
                        CustomDragState.TradingSession = tradingSession;
                        CustomDragState.EftSession = eftSession;
                        var tradersHost = CreateRect("CustomTradersHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                        _customTradersView = tradersHost.AddComponent<CustomTradersView>();
                        RegisterSection("ТОРГОВЦЫ", tradersHost, () => _customTradersView.RefreshTraders());
                        try { _customTradersView.Init(tradingSession, invController, transform, _tarkovFont); }
                        catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"TradersView Init: {ex.Message}"); }
                    }

                    var ragfairHost = CreateRect("CustomRagfairHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    _customRagfairView = ragfairHost.AddComponent<CustomRagfairView>();
                    RegisterSection("БАРАХОЛКА", ragfairHost, () => _customRagfairView.SearchOffers());
                    try { _customRagfairView.Init(eftSession, _tarkovFont); }
                    catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"RagfairView Init: {ex.Message}"); }

                    CustomDragState.OnRagfairSearchRequested = (item, mode) =>
                    {
                        if (!ragfairHost.activeSelf)
                            ToggleWorkspaceSection("БАРАХОЛКА");
                        _customRagfairView.SearchByItem(item, mode);
                    };

                    var buildsHost = CreateRect("CustomBuildsHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    _customBuildsView = buildsHost.AddComponent<CustomBuildsView>();
                    RegisterSection("СБОРКИ", buildsHost, () => _customBuildsView.Refresh());
                    try { _customBuildsView.Init(eftSession?.WeaponBuildsStorage, _tarkovFont); }
                    catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"BuildsView Init: {ex.Message}"); }

                    var hideoutHost = CreateRect("CustomHideoutHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    _customHideoutView = hideoutHost.AddComponent<CustomHideoutView>();
                    RegisterSection("УБЕЖИЩЕ", hideoutHost, () => _customHideoutView.Refresh());
                    try { _customHideoutView.Init(eftSession, _tarkovFont); }
                    catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"HideoutView Init: {ex.Message}"); }

                    var settingsHost = CreateRect("CustomSettingsHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    RegisterSection("НАСТРОЙКИ", settingsHost, null);
                    try { settingsHost.AddComponent<CustomSettingsView>().Init(_tarkovFont); }
                    catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"SettingsView Init: {ex.Message}"); }

                    var social = eftSession != null ? AccessTools.Property(eftSession.GetType(), "SocialNetwork")?.GetValue(eftSession) as SocialNetwork : null;
                    var msgHost = CreateRect("CustomMessagesHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    _customMessagesView = msgHost.AddComponent<CustomMessagesView>();
                    RegisterSection("СООБЩЕНИЯ", msgHost, () => _customMessagesView.Refresh());
                    try { _customMessagesView.Init(social, invController, _tarkovFont); }
                    catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"MessagesView Init: {ex.Message}"); }

                    var sortHost = CreateRect("CustomSortingTableHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    _customSortingTableView = sortHost.AddComponent<CustomSortingTableView>();
                    RegisterSection("СОРТ. СТОЛ", sortHost, () => _customSortingTableView.Refresh());
                    try { _customSortingTableView.Init(invController, transform, _tarkovFont); }
                    catch (Exception ex) { FastMenuPlugin.Log.LogWarning($"SortingTableView Init: {ex.Message}"); }

                    _postRaidStatsHost = CreateRect("CustomPostRaidStatsHost", _leftWorkspace.transform, Vector2.zero, Vector2.one, Color.clear);
                    RegisterSection("СТАТИСТИКА РЕЙДА", _postRaidStatsHost, null);

                    var capInv = invController;
                    var capHealth = offlineHealth;
                    var capProfile = profile;
                    var capQuest = questController;
                    var capEftSession = eftSession;
                    var capSocial = social;
                    _reinitNonSettingsViews = () =>
                    {
                        T ReinitHost<T>(string secKey, ref T? oldView) where T : Component
                        {
                            var h = _workspaceSections[secKey];
                            for (int i = h.transform.childCount - 1; i >= 0; i--)
                                Destroy(h.transform.GetChild(i).gameObject);
                            if (oldView != null) Destroy(oldView);
                            oldView = h.AddComponent<T>();
                            return oldView;
                        }
                        try { ReinitHost("ПЕРСОНАЖ", ref _customCharView).Init(capInv, capHealth, capProfile, transform, _tarkovFont); } catch { }
                        try { ReinitHost("КВЕСТЫ", ref _customQuestsView).Init(CustomDragState.QuestController ?? capQuest, (CustomDragState.EftSession ?? capEftSession) as EFT.Trading.ITradingSession, _tarkovFont); } catch { }
                        if ((CustomDragState.EftSession ?? capEftSession) is EFT.Trading.ITradingSession ts && _workspaceSections.ContainsKey("ТОРГОВЦЫ"))
                        {
                            try { ReinitHost("ТОРГОВЦЫ", ref _customTradersView).Init(ts, capInv, transform, _tarkovFont); } catch { }
                        }
                        try { ReinitHost("БАРАХОЛКА", ref _customRagfairView).Init(CustomDragState.EftSession ?? capEftSession, _tarkovFont); } catch { }
                        try { ReinitHost("СБОРКИ", ref _customBuildsView).Init((CustomDragState.EftSession ?? capEftSession)?.WeaponBuildsStorage, _tarkovFont); } catch { }
                        try { ReinitHost("УБЕЖИЩЕ", ref _customHideoutView).Init(CustomDragState.EftSession ?? capEftSession, _tarkovFont); } catch { }
                        try { ReinitHost("СООБЩЕНИЯ", ref _customMessagesView).Init(capSocial, capInv, _tarkovFont); } catch { }
                        try { ReinitHost("СОРТ. СТОЛ", ref _customSortingTableView).Init(capInv, transform, _tarkovFont); } catch { }
                    };

                    ToggleWorkspaceSection("ПЕРСОНАЖ");
                }

                if (_customQuickSlots == null && _quickSlotsBarGo != null)
                {
                    _customQuickSlots = _quickSlotsBarGo.AddComponent<CustomQuickSlotsBar>();
                    _customQuickSlots.Init(invController, _tarkovFont);
                }
                else
                {
                    _customQuickSlots?.SetInventoryController(invController);
                }

                CustomDragState.OnStashRefreshRequested = () =>
                {
                    _navScanDirty = true;
                    _customStash?.Refresh();
                    UpdateMoneyDisplay(stash);
                };

                CustomDragState.OnEquipRefreshRequested = () =>
                {
                    if (_customCharView != null && _customCharView.gameObject.activeInHierarchy)
                        _customCharView.Refresh();
                    _customQuickSlots?.Refresh();
                };

                CustomDragState.OnRefreshRequested = () =>
                {
                    _navScanDirty = true;
                    _customStash?.Refresh();
                    if (_customCharView != null && _customCharView.gameObject.activeInHierarchy)
                        _customCharView.Refresh();
                    if (_customSortingTableView != null && _customSortingTableView.gameObject.activeInHierarchy)
                        _customSortingTableView.Refresh();
                    _customTradersView?.RefreshTraderStatusUI();
                    if (_customQuestsView != null && _customQuestsView.gameObject.activeInHierarchy)
                        _customQuestsView.Refresh(force: true);
                    else
                        _customQuestsView?.RefreshTraderReputationBadges();
                    if (_customBuildsView != null && _customBuildsView.gameObject.activeInHierarchy)
                        _customBuildsView.Refresh();
                    _customQuickSlots?.Refresh();
                    UpdateMoneyDisplay(stash);
                };

                _boundStashForMoney = stash;
                UpdateMoneyDisplay(stash);
                ApplySavedOrDefaultLocationAndTime();
                if (!ReferenceEquals(_boundMoneyInvCtrl, invController))
                {
                    _boundMoneyInvCtrl = invController;
                    void OnInvMutated()
                    {
                        CustomQuestsView.StashMutationVersion++;
                        _navScanDirty = true;
                        if (!CustomDragState.SuppressCharRefresh)
                            _moneyDirty = true;
                    }
                    invController.AddItemEvent += _ => OnInvMutated();
                    invController.RemoveItemEvent += _ => OnInvMutated();
                    invController.RefreshItemEvent += _ => OnInvMutated();
                }
                RefreshSellJunkBadgeNow();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"BindRealStashAndMoney error: {ex}");
            }
        }

        private bool _navScanDirty = true;
        private (int Avail, int Hand, int Fin) _cachedQuestNavCounts;
        private int _cachedSellJunkCount;

        public static void MarkNavScanDirty()
        {
            if (_instance == null) return;
            _instance._navScanDirty = true;
            _instance._nextBlinkCheckAt = 0f;
        }

        public static void RefreshSellJunkBadgeNow()
        {
            if (_instance == null) return;
            int jCnt = FastMenuWidgets.CountMarkedForSaleInInventory(CustomDragState.InvController);
            _instance._cachedSellJunkCount = jCnt;
            _instance._blinkSellJunk = jCnt > 0;
            if (_instance._sellJunkCntTxt != null)
            {
                _instance._sellJunkCntTxt.text = jCnt > 0 ? jCnt.ToString() : "";
                _instance._sellJunkCntTxt.gameObject.SetActive(jCnt > 0);
            }
            if (_instance._sellJunkBlinkHover != null)
                _instance._sellJunkBlinkHover.Text = _instance._blinkSellJunk ? Loc.T("<color=#E0C060>Продать мусор:</color>\nВ схроне есть отмеченные на продажу предметы (F)", "<color=#E0C060>Sell Junk:</color>\nStash has items marked for sale (F)") : "";
        }
        private bool _moneyDirty;
        private Stash? _boundStashForMoney;
        private static readonly NumberFormatInfo SpaceNumberFormat = CreateSpaceNumberFormat();

        private static NumberFormatInfo CreateSpaceNumberFormat()
        {
            var nfi = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
            nfi.NumberGroupSeparator = " ";
            return nfi;
        }

        private static void SumMoneyRecursive(CompoundItem? container, ref long rub, ref long eur, ref long usd)
        {
            if (container == null) return;
            if (container.Grids != null)
            {
                for (int gi = 0; gi < container.Grids.Length; gi++)
                {
                    var grid = container.Grids[gi];
                    if (grid == null) continue;
                    foreach (var item in grid.Items)
                    {
                        if (item is Money money)
                        {
                            switch (money.StringTemplateId)
                            {
                                case "5449016a4bdc2d6f028b456f": rub += money.StackObjectsCount; break;
                                case "569668774bdc2da2298b4568": eur += money.StackObjectsCount; break;
                                case "5696686a4bdc2da3298b456a": usd += money.StackObjectsCount; break;
                            }
                        }
                        else if (item is CompoundItem nested)
                        {
                            SumMoneyRecursive(nested, ref rub, ref eur, ref usd);
                        }
                    }
                }
            }
            if (container.Slots != null)
            {
                for (int si = 0; si < container.Slots.Length; si++)
                {
                    var sub = container.Slots[si]?.ContainedItem as CompoundItem;
                    if (sub != null)
                        SumMoneyRecursive(sub, ref rub, ref eur, ref usd);
                }
            }
        }

        private void UpdateMoneyDisplay(Stash stash)
        {
            if (_moneyText == null || stash == null) return;

            try
            {
                long rub = 0, eur = 0, usd = 0;
                SumMoneyRecursive(stash, ref rub, ref eur, ref usd);
                _moneyText.text = $"₽ {rub.ToString("N0", SpaceNumberFormat)}   € {eur.ToString("N0", SpaceNumberFormat)}   $ {usd.ToString("N0", SpaceNumberFormat)}";
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"UpdateMoneyDisplay error: {ex.Message}");
            }
        }

        private void RegisterSection(string key, GameObject host, Action? onRefresh)
        {
            host.SetActive(false);
            _workspaceSections[key] = host;
            if (onRefresh != null) _sectionRefreshers[key] = onRefresh;
        }

        private void ToggleWorkspaceSection(string key)
        {
            if (!_workspaceSections.TryGetValue(key, out var target)) return;
            if (key == "СБОРКИ" && target.activeSelf) return;
            if (key != "ПЕРСОНАЖ") _customCharView?.ClosePopups();
            bool wasTrading = _workspaceSections.TryGetValue("ТОРГОВЦЫ", out var trGo) && trGo.activeSelf;
            bool wasRagfair = CustomDragState.IsRagfairMode;
            foreach (var kv in _workspaceSections) kv.Value.SetActive(false);
            target.SetActive(true);
            if (_sectionRefreshers.TryGetValue(key, out var refresh)) refresh();

            bool isTrading = key == "ТОРГОВЦЫ";
            bool isRagfair = key == "БАРАХОЛКА";
            CustomDragState.IsRagfairMode = isRagfair;
            CustomDragState.ActiveSellTrader = isTrading ? _customTradersView?.ActiveTrader : null;
            CustomDragState.BestSellPriceProvider = isTrading ? (item => _customTradersView != null ? _customTradersView.GetBestSellOffer(item) : (null, 0, "₽")) : null;
            CustomDragState.OnQuickSellToTrader = isTrading ? (item => _customTradersView?.QuickSellItem(item)) : null;
            if (wasTrading != isTrading || wasRagfair != isRagfair) _customStash?.Refresh();
        }

        private TextMeshProUGUI CreateNavBadgeLabel(Transform parent, Vector2 min, Vector2 max, TextAlignmentOptions align, Color color)
        {
            var t = FastMenuWidgets.CreateText(parent, _tarkovFont, "", 12f, min, max, align, color);
            t.fontStyle = FontStyles.Bold;
            t.raycastTarget = false;
            t.gameObject.SetActive(false);
            return t;
        }

        private readonly Dictionary<string, Button> _navButtons = new();

        private void BuildTopBar(Transform parent)
        {
            _navButtons.Clear();
            var topBar = CreateRect("TopBar", parent, new Vector2(0.004f, 0.956f), new Vector2(0.996f, 0.996f), new Color(0.03f, 0.035f, 0.04f, 1f));

            var leftRow = CreateHorizontalRow("LeftNav", topBar.transform, new Vector2(0f, 0f), new Vector2(0.495f, 1f), 3f);
            string[] leftButtons = { "ПЕРСОНАЖ", "КВЕСТЫ", "ТОРГОВЦЫ", "БАРАХОЛКА", "СБОРКИ", "УБЕЖИЩЕ", "СООБЩЕНИЯ" };
            foreach (var label in leftButtons)
            {
                string captured = label;
                var navBtn = CreateNavButton(leftRow.transform, GetNavDisplayLabel(captured), 75f, BtnNormal, TextBeige, () => ToggleWorkspaceSection(captured));
                _navButtons[captured] = navBtn;
                if (label == "КВЕСТЫ")
                {
                    _questsNavBtnImg = navBtn.GetComponent<Image>();
                    _questsBlinkHover = navBtn.gameObject.AddComponent<HideoutReqHover>();
                    _questsBlinkHover.CanvasRoot = transform;
                    _questsBlinkHover.Font = _tarkovFont;
                    _questsAvailTxt = CreateNavBadgeLabel(navBtn.transform, new Vector2(0.05f, 0.02f), new Vector2(0.36f, 0.42f), TextAlignmentOptions.BottomLeft, new Color(0.96f, 0.84f, 0.14f, 1f));
                    _questsHandoverTxt = CreateNavBadgeLabel(navBtn.transform, new Vector2(0.34f, 0.02f), new Vector2(0.66f, 0.42f), TextAlignmentOptions.Bottom, new Color(0.22f, 0.82f, 0.94f, 1f));
                    _questsFinishTxt = CreateNavBadgeLabel(navBtn.transform, new Vector2(0.64f, 0.02f), new Vector2(0.95f, 0.42f), TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGreen);
                }
                else if (label == "БАРАХОЛКА")
                {
                    _ragfairNavBtnImg = navBtn.GetComponent<Image>();
                    _ragfairBlinkHover = navBtn.gameObject.AddComponent<HideoutReqHover>();
                    _ragfairBlinkHover.CanvasRoot = transform;
                    _ragfairBlinkHover.Font = _tarkovFont;
                    _ragfairSlotsTxt = CreateNavBadgeLabel(navBtn.transform, new Vector2(0.05f, 0.02f), new Vector2(0.55f, 0.42f), TextAlignmentOptions.BottomLeft, TextBeige);
                    _ragfairClaimTxt = CreateNavBadgeLabel(navBtn.transform, new Vector2(0.56f, 0.02f), new Vector2(0.95f, 0.42f), TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGreen);
                }
                else if (label == "УБЕЖИЩЕ")
                {
                    _hideoutNavBtnImg = navBtn.GetComponent<Image>();
                    _hideoutBlinkHover = navBtn.gameObject.AddComponent<HideoutReqHover>();
                    _hideoutBlinkHover.CanvasRoot = transform;
                    _hideoutBlinkHover.Font = _tarkovFont;
                    _hideoutReadyTxt = CreateNavBadgeLabel(navBtn.transform, new Vector2(0.52f, 0.02f), new Vector2(0.95f, 0.42f), TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGreen);
                }
                else if (label == "СООБЩЕНИЯ")
                {
                    _msgUnreadTxt = CreateNavBadgeLabel(navBtn.transform, new Vector2(0.05f, 0.02f), new Vector2(0.48f, 0.42f), TextAlignmentOptions.BottomLeft, new Color(0.96f, 0.84f, 0.14f, 1f));
                    _msgRewardTxt = CreateNavBadgeLabel(navBtn.transform, new Vector2(0.52f, 0.02f), new Vector2(0.95f, 0.42f), TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGreen);
                }
            }
            var sellJunkBtn = CreateNavButton(leftRow.transform, Loc.T("ПРОДАТЬ МУСОР", "SELL JUNK"), 96f, BtnNormal, TextBeige, SellMarkedJunkAsync);
            _sellJunkNavBtn = sellJunkBtn;
            _sellJunkNavBtnImg = sellJunkBtn.GetComponent<Image>();
            _sellJunkCntTxt = CreateNavBadgeLabel(sellJunkBtn.transform, new Vector2(0.52f, 0.02f), new Vector2(0.95f, 0.42f), TextAlignmentOptions.BottomRight, FastMenuWidgets.TextGreen);
            _sellJunkBlinkHover = sellJunkBtn.gameObject.AddComponent<HideoutReqHover>();
            _sellJunkBlinkHover.CanvasRoot = transform;
            _sellJunkBlinkHover.Font = _tarkovFont;
            _sellJunkToRagfair = PlayerPrefs.GetInt("FastMenu_SellJunkRagfair", 0) == 1;
            _sellJunkWeaponParts = PlayerPrefs.GetInt("FastMenu_SellJunkWeaponParts", 0) == 1;
            SellJunkWeaponParts = _sellJunkWeaponParts;
            var fleaPartsCol = new GameObject("FleaPartsStack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            fleaPartsCol.transform.SetParent(leftRow.transform, false);
            var fpLe = fleaPartsCol.GetComponent<LayoutElement>();
            fpLe.preferredWidth = 76f;
            fpLe.minWidth = 76f;
            fpLe.flexibleWidth = 0f;
            fpLe.preferredHeight = 32f;
            var fpVlg = fleaPartsCol.GetComponent<VerticalLayoutGroup>();
            fpVlg.spacing = 2f;
            fpVlg.childControlWidth = true;
            fpVlg.childControlHeight = true;
            fpVlg.childForceExpandWidth = true;
            fpVlg.childForceExpandHeight = true;

            _sellJunkWeaponPartsChkBtn = CreateNavButton(fleaPartsCol.transform,
                _sellJunkWeaponParts ? Loc.T("☑ Детали", "☑ Parts") : Loc.T("☐ Детали", "☐ Parts"), 76f,
                BtnNormal,
                _sellJunkWeaponParts ? FastMenuWidgets.TextGreen : TextDim,
                ToggleSellJunkWeaponParts);
            var wpLe = _sellJunkWeaponPartsChkBtn.GetComponent<LayoutElement>();
            wpLe.preferredWidth = 76f;
            wpLe.minWidth = 76f;
            wpLe.flexibleWidth = 0f;
            wpLe.preferredHeight = 15f;
            var wpTxt = _sellJunkWeaponPartsChkBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (wpTxt != null)
            {
                wpTxt.enableAutoSizing = false;
                wpTxt.fontSize = 12f;
                wpTxt.margin = new Vector4(2f, 0f, 2f, 0f);
            }
            _sellJunkWeaponPartsHover = _sellJunkWeaponPartsChkBtn.gameObject.AddComponent<HideoutReqHover>();
            _sellJunkWeaponPartsHover.CanvasRoot = transform;
            _sellJunkWeaponPartsHover.Font = _tarkovFont;
            UpdateSellJunkWeaponPartsHoverText();

            _sellJunkRagfairChkBtn = CreateNavButton(fleaPartsCol.transform, _sellJunkToRagfair ? Loc.T("☑ Барах.", "☑ Flea") : Loc.T("☐ Барах.", "☐ Flea"), 76f,
                BtnNormal,
                _sellJunkToRagfair ? FastMenuWidgets.TextGreen : TextDim,
                ToggleSellJunkWeaponParts);
            _sellJunkRagfairChkBtn.onClick.RemoveAllListeners();
            _sellJunkRagfairChkBtn.onClick.AddListener(ToggleSellJunkToRagfair);
            var rfLe = _sellJunkRagfairChkBtn.GetComponent<LayoutElement>();
            rfLe.preferredWidth = 76f;
            rfLe.minWidth = 76f;
            rfLe.flexibleWidth = 0f;
            rfLe.preferredHeight = 15f;
            var rfTxt = _sellJunkRagfairChkBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (rfTxt != null)
            {
                rfTxt.enableAutoSizing = false;
                rfTxt.fontSize = 12f;
                rfTxt.margin = new Vector4(2f, 0f, 2f, 0f);
            }
            _sellJunkRagfairHover = _sellJunkRagfairChkBtn.gameObject.AddComponent<HideoutReqHover>();
            _sellJunkRagfairHover.CanvasRoot = transform;
            _sellJunkRagfairHover.Font = _tarkovFont;
            UpdateSellJunkRagfairHoverText();
            var sortNavBtn = CreateNavButton(leftRow.transform, GetNavDisplayLabel("СОРТ. СТОЛ"), 82f, BtnNormal, TextBeige, () => ToggleWorkspaceSection("СОРТ. СТОЛ"));
            _navButtons["СОРТ. СТОЛ"] = sortNavBtn;
            _sortingTableNavBtnImg = sortNavBtn.GetComponent<Image>();
            _sortBlinkHover = sortNavBtn.gameObject.AddComponent<HideoutReqHover>();
            _sortBlinkHover.CanvasRoot = transform;
            _sortBlinkHover.Font = _tarkovFont;

            var rightRow = CreateHorizontalRow("RightNav", topBar.transform, new Vector2(0.50f, 0f), new Vector2(1f, 1f), 4f);
            rightRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;

            BuildRagfairAutoSellBar(rightRow.transform);

            _raidBannerGo = FastMenuWidgets.CreateRect("RaidLoadingBanner", rightRow.transform, Vector2.zero, Vector2.one, Color.clear);
            _raidBannerGo.GetComponent<Image>().raycastTarget = false;
            var rble = _raidBannerGo.AddComponent<LayoutElement>();
            rble.preferredWidth = 124f;
            rble.minWidth = 110f;
            rble.preferredHeight = 28f;
            _raidBannerText = FastMenuWidgets.CreateText(_raidBannerGo.transform, _tarkovFont,
                Loc.T("ЗАГРУЗКА КАРТЫ", "LOADING MAP"), 11.5f, Vector2.zero, Vector2.one,
                TextAlignmentOptions.MidlineRight, FastMenuWidgets.TextGold);
            _raidBannerText.raycastTarget = false;
            _raidBannerGo.SetActive(false);

            _fikaWaitToggleBtn = CreateNavButton(rightRow.transform, Loc.T("☐ ЖДАТЬ ДРУЗЕЙ", "☐ WAIT FOR FRIENDS"), 118f, BtnNormal, TextBeige, () =>
            {
                _fikaWaitForFriendsThisRaid = !_fikaWaitForFriendsThisRaid;
                RefreshFikaWaitToggleVisual();
            });
            _fikaWaitToggleImg = _fikaWaitToggleBtn.GetComponent<Image>();
            _fikaWaitToggleTxt = _fikaWaitToggleBtn.GetComponentInChildren<TextMeshProUGUI>();
            var fikaWaitHover = _fikaWaitToggleBtn.gameObject.AddComponent<HideoutReqHover>();
            fikaWaitHover.CanvasRoot = transform;
            fikaWaitHover.Font = _tarkovFont;
            fikaWaitHover.Text = Loc.T(
                "Кооп Fika (хост): если включено, после загрузки карты игра подождёт друзей из Radmin VPN перед входом в рейд.",
                "Fika Co-op (Host): when enabled, waits for friends on Radmin VPN after map load before deploying.");
            _fikaWaitToggleBtn.gameObject.SetActive(false);

            _fikaLaunchNowBtn = CreateNavButton(rightRow.transform, Loc.T("▶ В БОЙ!", "▶ DEPLOY!"), 106f, new Color(0.18f, 0.42f, 0.16f, 1f), new Color(0.78f, 1f, 0.72f, 1f), () => TriggerFikaStartRaidNow());
            _fikaLaunchNowTxt = _fikaLaunchNowBtn.GetComponentInChildren<TextMeshProUGUI>();
            _fikaLaunchNowBtn.gameObject.SetActive(false);

            _mapBtn = CreateNavButton(rightRow.transform, Loc.T("ВЫБОР КАРТЫ", "SELECT MAP"), 122f, BtnNormal, TextBeige, ToggleMapDropdown);
            _mapBtnText = _mapBtn.GetComponentInChildren<TextMeshProUGUI>();
            _timeBtn = CreateNavButton(rightRow.transform, Loc.T("ВЫБОР ВРЕМЕНИ", "SELECT TIME"), 124f, BtnNormal, TextBeige, ToggleTimeDropdown);
            _timeBtnText = _timeBtn.GetComponentInChildren<TextMeshProUGUI>();
            _startRaidBtn = CreateNavButton(rightRow.transform, Loc.T("НАЧАТЬ ИГРУ", "START RAID"), 138f, BtnPlay, new Color(0.95f, 0.85f, 0.55f, 1f), OnStartOrCancelRaidClicked);
            _startRaidBtnImg = _startRaidBtn.GetComponent<Image>();
            _startRaidBtnTxt = _startRaidBtn.GetComponentInChildren<TextMeshProUGUI>();
            _startRaidHover = _startRaidBtn.gameObject.AddComponent<HideoutReqHover>();
            _startRaidHover.CanvasRoot = transform;
            _startRaidHover.Font = _tarkovFont;
            _startRaidHover.Text = "";
            _bgStatusText = CreateText(rightRow.transform, "", 12f, Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
            var bgsle = _bgStatusText.gameObject.AddComponent<LayoutElement>();
            bgsle.preferredWidth = 128f;
            bgsle.minWidth = 116f;
            bgsle.preferredHeight = 28f;
            _bgStatusText.gameObject.SetActive(false);
            if (_isBackgroundLoading) SetBackgroundLoading(true, _backgroundLoadingLabel);
            BuildGroupWidget(rightRow.transform);
            var settingsNavBtn = CreateNavButton(rightRow.transform, GetNavDisplayLabel("НАСТРОЙКИ"), 92f, BtnNormal, TextBeige, () => ToggleWorkspaceSection("НАСТРОЙКИ"));
            _navButtons["НАСТРОЙКИ"] = settingsNavBtn;
            _exitNavBtn = CreateNavButton(rightRow.transform, Loc.Eft("EXIT", "ВЫХОД", "EXIT"), 76f, BtnDanger, new Color(0.96f, 0.72f, 0.70f, 1f), ToggleExitConfirm);
            Loc.OnLanguageChanged -= RefreshNavLocalization;
            Loc.OnLanguageChanged += RefreshNavLocalization;
        }

        private static string GetNavDisplayLabel(string key) => key switch
        {
            "ПЕРСОНАЖ" => Loc.Eft("CHARACTER", "ПЕРСОНАЖ", "CHARACTER"),
            "КВЕСТЫ" => Loc.Eft("QUESTS", "КВЕСТЫ", "QUESTS"),
            "ТОРГОВЦЫ" => Loc.Eft("TRADING", "ТОРГОВЦЫ", "TRADING"),
            "БАРАХОЛКА" => Loc.Eft("FLEA MARKET", "БАРАХОЛКА", "FLEA MARKET"),
            "СБОРКИ" => Loc.Eft("PRESETS"),
            "УБЕЖИЩЕ" => Loc.Eft("HIDEOUT"),
            "СООБЩЕНИЯ" => Loc.Eft("MESSAGES", "СООБЩЕНИЯ", "MESSAGES"),
            "НАСТРОЙКИ" => Loc.Eft("SETTINGS"),
            "СОРТ. СТОЛ" => Loc.Eft("UI/Inventory/SortTableButtonCaption"),
            _ => key
        };

        private void RefreshNavLocalization()
        {
            foreach (var kv in _navButtons)
            {
                var txt = kv.Value != null ? kv.Value.GetComponentInChildren<TextMeshProUGUI>() : null;
                if (txt != null) txt.text = GetNavDisplayLabel(kv.Key);
            }
            if (_sellJunkNavBtn != null)
            {
                var jTxt = _sellJunkNavBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (jTxt != null) jTxt.text = Loc.T("ПРОДАТЬ МУСОР", "SELL JUNK");
            }
            if (_sellJunkRagfairChkBtn != null)
            {
                var txt = _sellJunkRagfairChkBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null) txt.text = _sellJunkToRagfair ? Loc.T("☑ Барах.", "☑ Flea") : Loc.T("☐ Барах.", "☐ Flea");
            }
            UpdateSellJunkRagfairHoverText();
            if (_sellJunkWeaponPartsChkBtn != null)
            {
                var txt = _sellJunkWeaponPartsChkBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null) txt.text = _sellJunkWeaponParts ? Loc.T("☑ Детали", "☑ Parts") : Loc.T("☐ Детали", "☐ Parts");
            }
            UpdateSellJunkWeaponPartsHoverText();
            if (_ragfairAutoSellHover != null)
            {
                _ragfairAutoSellHover.Text = Loc.T(
                    "Пока идёт продажа на барахолке через «Продать мусор», инвентарь может лагать.",
                    "While selling items on the Flea Market via Sell Junk, the inventory may lag.");
            }
            _lastAutoSellBarKey = "";
            if (_mapBtnText != null && _menuOp != null)
            {
                var rs = AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_menuOp) as RaidSettings;
                if (rs?.SelectedLocation != null)
                    _mapBtnText.text = Loc.LocationName(rs.SelectedLocation);
                else
                    _mapBtnText.text = Loc.T("ВЫБОР КАРТЫ", "SELECT MAP");
            }
            if (_exitNavBtn != null)
            {
                var eTxt = _exitNavBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (eTxt != null) eTxt.text = Loc.Eft("EXIT", "ВЫХОД", "EXIT");
            }
            if (_exitConfirmPopup != null)
            {
                var btns = _exitConfirmPopup.GetComponentsInChildren<Button>(true);
                if (btns.Length >= 2)
                {
                    var yTxt = btns[0].GetComponentInChildren<TextMeshProUGUI>();
                    if (yTxt != null) yTxt.text = Loc.Eft("Yes");
                    var nTxt = btns[1].GetComponentInChildren<TextMeshProUGUI>();
                    if (nTxt != null) nTxt.text = Loc.Eft("No");
                }
            }

            _reinitNonSettingsViews?.Invoke();
            CustomDragState.OnRefreshRequested?.Invoke();
        }

        private bool _sellJunkToRagfair;
        private Button? _sellJunkRagfairChkBtn;
        private HideoutReqHover? _sellJunkRagfairHover;
        public static bool SellJunkWeaponParts { get; private set; }
        private bool _sellJunkWeaponParts;
        private Button? _sellJunkWeaponPartsChkBtn;
        private HideoutReqHover? _sellJunkWeaponPartsHover;

        private GameObject? _ragfairAutoSellBarGo;
        private Image? _ragfairAutoSellFillImg;
        private TextMeshProUGUI? _ragfairAutoSellTxt;
        private HideoutReqHover? _ragfairAutoSellHover;
        private string _lastAutoSellBarKey = "";

        private void BuildRagfairAutoSellBar(Transform parent)
        {
            _ragfairAutoSellBarGo = new GameObject("RagfairAutoSellBar", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            _ragfairAutoSellBarGo.transform.SetParent(parent, false);
            var le = _ragfairAutoSellBarGo.GetComponent<LayoutElement>();
            le.preferredWidth = 225f;
            le.minWidth = 175f;
            le.preferredHeight = 28f;

            var hlg = _ragfairAutoSellBarGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 3f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            var barPanel = FastMenuWidgets.CreatePanel("ProgressPanel", _ragfairAutoSellBarGo.transform,
                Vector2.zero, Vector2.one, new Color(0.08f, 0.09f, 0.11f, 0.96f), BorderOlive);
            barPanel.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var fillGo = FastMenuWidgets.CreateRect("Fill", barPanel.transform, Vector2.zero, new Vector2(0f, 1f),
                new Color(0.22f, 0.52f, 0.22f, 0.85f));
            _ragfairAutoSellFillImg = fillGo.GetComponent<Image>();
            _ragfairAutoSellFillImg.raycastTarget = false;

            _ragfairAutoSellTxt = CreateText(barPanel.transform, "", 11f, Vector2.zero, Vector2.one,
                TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
            _ragfairAutoSellTxt.raycastTarget = false;

            _ragfairAutoSellHover = barPanel.AddComponent<HideoutReqHover>();
            _ragfairAutoSellHover.CanvasRoot = transform;
            _ragfairAutoSellHover.Font = _tarkovFont;
            _ragfairAutoSellHover.Text = Loc.T(
                "Пока идёт продажа на барахолке через «Продать мусор», инвентарь может лагать.",
                "While selling items on the Flea Market via Sell Junk, the inventory may lag.");

            var cancelBtn = FastMenuWidgets.CreateButton(_ragfairAutoSellBarGo.transform, _tarkovFont, "✕", 12f,
                BtnDanger, Color.white, () =>
                {
                    CustomRagfairView.CancelAutoSellQueue();
                    UpdateRagfairAutoSellBar();
                    ShowBottomRightToast(Loc.T("Продажа на барахолке отменена", "Flea Market auto-sell cancelled"));
                });
            cancelBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 26f;

            _ragfairAutoSellBarGo.SetActive(false);
        }

        private void UpdateRagfairAutoSellBar()
        {
            if (_ragfairAutoSellBarGo == null) return;
            int rem = CustomRagfairView.AutoSellQueueItemIds.Count;
            bool active = rem > 0 || CustomRagfairView.IsAutoSellInFlight;
            if (!active)
            {
                if (_ragfairAutoSellBarGo.activeSelf)
                {
                    _ragfairAutoSellBarGo.SetActive(false);
                    _lastAutoSellBarKey = "";
                }
                return;
            }

            if (!_ragfairAutoSellBarGo.activeSelf)
                _ragfairAutoSellBarGo.SetActive(true);

            int sold = CustomRagfairView.AutoSellSoldCount;
            int total = Math.Max(CustomRagfairView.AutoSellTotalCount, sold + rem);
            string key = $"{sold}/{rem}/{total}";
            if (key == _lastAutoSellBarKey) return;
            _lastAutoSellBarKey = key;

            if (_ragfairAutoSellFillImg != null)
            {
                float frac = total > 0 ? Mathf.Clamp01((float)sold / total) : 0f;
                var frt = _ragfairAutoSellFillImg.rectTransform;
                frt.anchorMax = new Vector2(frac, 1f);
            }
            if (_ragfairAutoSellTxt != null)
            {
                _ragfairAutoSellTxt.text = Loc.T(
                    $"Барах: {sold}/{total} (ост. {rem})",
                    $"Flea: {sold}/{total} (left {rem})");
            }
        }

        private void UpdateSellJunkRagfairHoverText()
        {
            if (_sellJunkRagfairHover == null) return;
            _sellJunkRagfairHover.Text = Loc.T(
                "Продается на барахолке: отмеченный мусор (F) выставляется по мин. цене -1 ₽ с очередью при занятых слотах.",
                "Sell on Flea Market: items marked as junk (F) are listed at min price -1 ₽ with queuing when slots are full.");
        }

        private void UpdateSellJunkWeaponPartsHoverText()
        {
            if (_sellJunkWeaponPartsHover == null) return;
            _sellJunkWeaponPartsHover.Text = Loc.T(
                "Продажа оружия по деталям (действует на все продажи — у торговцев и на барахолке, кнопка мусора, перенос одного предмета или группы и ПКМ): если включено — съёмные детали продаются отдельно, затем само оружие. Если выключено — оружие продаётся целиком.",
                "Sell weapon parts separately (applies to all sales — traders and Flea Market, junk button, dragging single items or groups, and right-click): when enabled, detachable parts are sold first, then the weapon. When disabled, weapons are sold whole.");
        }

        private void ToggleSellJunkWeaponParts()
        {
            _sellJunkWeaponParts = !_sellJunkWeaponParts;
            SellJunkWeaponParts = _sellJunkWeaponParts;
            PlayerPrefs.SetInt("FastMenu_SellJunkWeaponParts", _sellJunkWeaponParts ? 1 : 0);
            PlayerPrefs.Save();
            if (_sellJunkWeaponPartsChkBtn != null)
            {
                var txt = _sellJunkWeaponPartsChkBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null)
                {
                    txt.text = _sellJunkWeaponParts ? Loc.T("☑ Детали", "☑ Parts") : Loc.T("☐ Детали", "☐ Parts");
                    txt.color = _sellJunkWeaponParts ? FastMenuWidgets.TextGreen : TextDim;
                }
                var img = _sellJunkWeaponPartsChkBtn.GetComponent<Image>();
                if (img != null) img.color = BtnNormal;
            }
        }

        private void ToggleSellJunkToRagfair()
        {
            _sellJunkToRagfair = !_sellJunkToRagfair;
            PlayerPrefs.SetInt("FastMenu_SellJunkRagfair", _sellJunkToRagfair ? 1 : 0);
            PlayerPrefs.Save();
            if (_sellJunkRagfairChkBtn != null)
            {
                var txt = _sellJunkRagfairChkBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null)
                {
                    txt.text = _sellJunkToRagfair ? Loc.T("☑ Барах.", "☑ Flea") : Loc.T("☐ Барах.", "☐ Flea");
                    txt.color = _sellJunkToRagfair ? FastMenuWidgets.TextGreen : TextDim;
                }
                var img = _sellJunkRagfairChkBtn.GetComponent<Image>();
                if (img != null) img.color = BtnNormal;
            }
        }

        private async void SellMarkedJunkAsync()
        {
            if (_sectionLockOverlays.TryGetValue("СХРОН", out var stOv) && stOv.Overlay != null && stOv.Overlay.activeSelf)
            {
                ShowBottomRightToast(Loc.T("Схрон заблокирован — продажа мусора недоступна", "Stash is locked — selling junk is unavailable"));
                return;
            }
            if (_sellJunkToRagfair)
            {
                var session = CustomDragState.EftSession;
                var stash = CustomDragState.InvController?.Inventory?.Stash ?? session?.Profile?.Inventory?.Stash;
                if (session == null || stash == null) return;
                int minLv = EFT.UI.Ragfair.RagFair.Settings?.minUserLevel ?? 15;
                if ((session.Profile?.Info?.Level ?? 1) < minLv)
                {
                    ShowBottomRightToast(Loc.T($"Продажа на барахолке доступна с {minLv} уровня!", $"Flea market selling unlocks at level {minLv}!"));
                    return;
                }
                bool anyUnmarked = false;
                var rawMarked = new List<Item>();
                foreach (var it in stash.GetAllItems())
                {
                    if (it == null || it == stash || !FastMenuWidgets.IsMarkedForSale(it.Id)) continue;
                    if (CustomTradersView.IsItemSoldOrPending(it.Id)) continue;
                    rawMarked.Add(it);
                }
                List<Item> expanded = CustomDragState.ExpandItemsForSale(rawMarked);
                var marked = new List<string>();
                foreach (var it in expanded)
                {
                    if (!it.CanSellOnRagfair)
                    {
                        if (FastMenuWidgets.IsMarkedForSale(it.Id))
                        {
                            FastMenuWidgets.UnmarkForSale(it.Id);
                            anyUnmarked = true;
                        }
                        continue;
                    }
                    marked.Add(it.Id);
                }
                if (anyUnmarked)
                    CustomDragState.OnRefreshRequested?.Invoke();
                if (marked.Count == 0)
                {
                    ShowBottomRightToast(Loc.T("Нет помеченных предметов для барахолки (наведите и нажмите F)", "No marked items for Flea Market (hover and press F)"));
                    return;
                }
                int added = CustomRagfairView.EnqueueJunkForRagfairAutoSell(marked);
                ShowBottomRightToast(Loc.T($"В очередь барахолки добавлено: {added} шт. (авто-выставление по мин. цене -1 ₽)", $"Queued for Flea Market: {added} pcs (auto-listing at min price -1 ₽)"));
                await CustomRagfairView.ProcessAutoSellQueueTickAsync(session, CustomDragState.InvController, ShowBottomRightToast);
                return;
            }

            if (_customTradersView == null)
            {
                ShowBottomRightToast(Loc.T("Торговцы ещё не загружены", "Traders are not loaded yet"));
                return;
            }
            if (_customTradersView.IsSellingJunk)
            {
                ShowBottomRightToast(Loc.T("Продажа мусора уже выполняется...", "Selling junk is already in progress..."));
                return;
            }
            if (CustomRagfairView.AutoSellQueueItemIds.Count > 0 || CustomRagfairView.IsAutoSellInFlight)
            {
                CustomRagfairView.CancelAutoSellQueue();
            }
            for (int w = 0; w < 200 && CustomRagfairView.IsAutoSellInFlight; w++)
                await System.Threading.Tasks.Task.Delay(50);
            if (CustomRagfairView.IsAutoSellInFlight)
            {
                ShowBottomRightToast(Loc.T("Дождитесь завершения выставления на барахолку", "Wait for Flea Market listing to finish"));
                return;
            }
            if (CustomDragState.EftSession != null)
                await CustomDragState.EftSession.FlushOperationQueue();

            var (count, totalRub) = await _customTradersView.SellMarkedJunkFromStashAsync();
            if (count > 0)
            {
                _customStash?.Refresh();
                _customCharView?.Refresh();
                ShowBottomRightToast(Loc.T($"Продано мусора: {count} шт. (+{totalRub:N0} ₽)", $"Sold junk: {count} pcs (+{totalRub:N0} ₽)"));
            }
            else
            {
                ShowBottomRightToast(Loc.T("В схроне нет помеченного мусора (наведите и нажмите F)", "No marked junk in stash (hover and press F)"));
            }
        }

        private void ApplySavedOrDefaultLocationAndTime()
        {
            if (_menuOp == null) return;
            var session = AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession;
            var raidSettings = AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_menuOp) as RaidSettings;
            var locations = session?.LocationSettings?.locations?.Values?.Where(l => l != null && l.Enabled && !l.Locked && !l.IsHideout && (!l.IsSecret || string.Equals(l.Id, "laboratory", StringComparison.OrdinalIgnoreCase))).ToList();

            if (raidSettings != null && locations != null && locations.Count > 0)
            {
                string savedLocId = PlayerPrefs.GetString("FastMenu_LastLocationId", "");
                var picked = !string.IsNullOrEmpty(savedLocId)
                    ? locations.FirstOrDefault(l => string.Equals(l.Id, savedLocId, StringComparison.OrdinalIgnoreCase))
                    : null;

                if (picked == null)
                {
                    picked = locations.FirstOrDefault(l => string.Equals(l.Id, "factory4_day", StringComparison.OrdinalIgnoreCase))
                          ?? locations.FirstOrDefault(l => (l.Id != null && l.Id.IndexOf("factory", StringComparison.OrdinalIgnoreCase) >= 0 && l.Id.IndexOf("night", StringComparison.OrdinalIgnoreCase) < 0)
                                                        || (l.LocalizedName != null && l.LocalizedName.IndexOf("Завод", StringComparison.OrdinalIgnoreCase) >= 0))
                          ?? locations[0];
                }

                raidSettings.SelectedLocation = picked;
                raidSettings.LocationId = picked.Id;
                raidSettings.RaidMode = ERaidMode.Local;
                raidSettings.IsPveOffline = true;
                raidSettings.Side = ESideType.Pmc;

                if (_mapBtnText != null)
                    _mapBtnText.text = Loc.LocationName(picked);

                string? currTime = session?.LocationTime;
                if (string.IsNullOrEmpty(currTime)) currTime = DateTime.Now.ToString("HH:mm:ss");
                string currDisp = currTime;
                string altDisp = "03:00";
                EDateTime defaultDt = EDateTime.CURR;

                if (DateTime.TryParse(currTime, out var dt))
                {
                    currDisp = dt.ToString("HH:mm");
                    altDisp = dt.AddHours(12).ToString("HH:mm");
                    // Always prefer daytime (07:00 .. 19:00)
                    bool currIsDay = dt.Hour >= 7 && dt.Hour < 19;
                    defaultDt = currIsDay ? EDateTime.CURR : EDateTime.PAST;
                }

                raidSettings.SelectedDateTime = defaultDt;
                if (_timeBtnText != null)
                    _timeBtnText.text = defaultDt == EDateTime.CURR ? currDisp : altDisp;
            }
        }

        private async void CheckServerReconnectStatusAsync(IEftSession? session)
        {
            session ??= CustomDragState.EftSession;
            if (session == null || _isCheckingReconnect) return;
            _isCheckingReconnect = true;
            try
            {
                try { await session.GetProfiles(); } catch { }
                var pmc = session.GetProfileStatus(false);
                var scav = session.GetProfileStatus(true);
                if (pmc != null && (pmc.status == EProfileStatus.Busy || pmc.status == EProfileStatus.MatchWait || pmc.status == EProfileStatus.Transfer))
                {
                    _reconnectStatus = pmc;
                    _reconnectIsScav = false;
                }
                else if (scav != null && (scav.status == EProfileStatus.Busy || scav.status == EProfileStatus.MatchWait || scav.status == EProfileStatus.Transfer))
                {
                    _reconnectStatus = scav;
                    _reconnectIsScav = true;
                }
                else
                {
                    _reconnectStatus = null;
                    _reconnectIsScav = false;
                }
            }
            catch
            {
                _reconnectStatus = null;
                _reconnectIsScav = false;
            }
            finally
            {
                _isCheckingReconnect = false;
            }
        }

        private void OnStartOrCancelRaidClicked()
        {
            if (_raidLoadingActive) return;
            if (_playersCtrl != null && _playersCtrl.IsMeInGroup && _playersCtrl.GroupPlayers != null && _playersCtrl.GroupPlayers.Count > 1)
            {
                if (!_isSelfReady)
                {
                    _isSelfReady = true;
                    _playersCtrl.SetCurrentPlayerReadyStatus(true, RefreshGroupWidget);
                    RefreshGroupWidget();
                }
                if (!AreAllGroupPlayersReady(out string readyMsg))
                {
                    ShowBottomRightToast(readyMsg);
                    return;
                }
            }
            SetMapAndTimeLocked(true);
            StartRaid();
        }

        private async void CancelRaidLoading()
        {
            if (!_raidLoadingActive || _raidCancelling) return;
            _raidCancelling = true;
            _raidCancelRequested = true;
            if (_raidBannerText != null) _raidBannerText.text = Loc.T("ОТМЕНА ЗАГРУЗКИ...", "CANCELLING LOAD...");

            // If Fika CoopGame is already created and MainPlayer exists (e.g. waiting for friends or in InitPlayer), abort via CoopGame.StopFromCancel
            if (IsFikaLoaded() && Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated &&
                Comfort.Common.Singleton<EFT.GameWorld>.Instantiated &&
                Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer != null)
            {
                try
                {
                    var game = Comfort.Common.Singleton<EFT.AbstractGame>.Instance;
                    var mp = Comfort.Common.Singleton<EFT.GameWorld>.Instance.MainPlayer;
                    var stopMethod = game?.GetType().GetMethod("StopFromCancel",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance,
                        null, new[] { typeof(string), typeof(ExitStatus) }, null);
                    if (game != null && stopMethod != null && mp != null)
                    {
                        stopMethod.Invoke(game, new object[] { mp.ProfileId, ExitStatus.Left });
                        return;
                    }
                }
                catch (Exception ex)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] Fika StopFromCancel error: {ex.Message}");
                }
            }

            if (IsFikaLoaded())
                FikaCleanUp(abortNetworkIfPreGame: true);

            bool invokedAbort = false;
            var mthc = RaidLoadingBlockerPatch.ActiveMatchmakerScreen
                ?? UnityEngine.Object.FindObjectOfType<EFT.UI.Matchmaker.MatchmakerTimeHasCome>();
            if (mthc != null)
            {
                try
                {
                    AccessTools.Method(typeof(EFT.UI.Matchmaker.MatchmakerTimeHasCome), "AbortMatching")?.Invoke(mthc, null);
                    invokedAbort = true;
                }
                catch (Exception ex)
                {
                    FastMenuPlugin.Log.LogWarning($"[FastMenu] AbortMatching error: {ex.Message}");
                }
            }

            if (!invokedAbort && _playersCtrl != null)
            {
                try { _playersCtrl.MatchingAbort(); invokedAbort = true; } catch { }
            }
            if (!invokedAbort)
            {
                var tarkovApp = UnityEngine.Object.FindObjectOfType<TarkovApplication>();
                if (tarkovApp?.Matchmaker != null)
                {
                    try { tarkovApp.Matchmaker.MatchingAbort(); invokedAbort = true; } catch { }
                }
            }

            if (!invokedAbort)
            {
                HideRaidLoadingScreen();
                return;
            }

            // Wait for old game/matchmaker teardown to finish before hiding loading screen
            for (int i = 0; i < 60; i++)
            {
                await System.Threading.Tasks.Task.Delay(250);
                if (this == null || !_raidLoadingActive || !_raidCancelling) return;
                bool stillAlive = Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated ||
                                  Comfort.Common.Singleton<EFT.GameWorld>.Instantiated ||
                                  (RaidLoadingBlockerPatch.ActiveMatchmakerScreen != null &&
                                   RaidLoadingBlockerPatch.ActiveMatchmakerScreen.gameObject.activeInHierarchy);
                if (!stillAlive && i >= 4)
                {
                    HideRaidLoadingScreen();
                    return;
                }
            }
            if (this != null && _raidLoadingActive && _raidCancelling &&
                !Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated &&
                !Comfort.Common.Singleton<EFT.GameWorld>.Instantiated)
            {
                HideRaidLoadingScreen();
            }
        }

        private async void StartRaid()
        {
            DevToolsOverlay.HideIfOpen();
            _raidCancelRequested = false;
            _raidCancelling = false;
            CustomInspectWindow.CloseEquippedWindows(CustomDragState.InvController);
            if (_reconnectStatus != null)
            {
                try
                {
                    var recSession = CustomDragState.EftSession
                        ?? AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession;
                    var tarkovApp = UnityEngine.Object.FindObjectOfType<TarkovApplication>();
                    var recMethod = tarkovApp != null ? AccessTools.Method(typeof(TarkovApplication), "GameReconnect") : null;
                    if (tarkovApp != null && recMethod != null)
                    {
                        var scavProf = recSession?.AllProfiles?.FirstOrDefault(p => p?.Info != null && p.Info.Side == EPlayerSide.Savage);
                        string nick = recSession?.Profile?.Info?.Nickname ?? Loc.Eft("Player");
                        ShowRaidLoadingScreen(new List<string> { nick });
                        var task = recMethod.Invoke(tarkovApp, new object?[]
                        {
                            _reconnectStatus.profileid,
                            _reconnectIsScav,
                            scavProf,
                            true,
                            false
                        }) as System.Threading.Tasks.Task;
                        if (task != null) await task;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    FastMenuPlugin.Log.LogError($"GameReconnect error: {ex}");
                    HideRaidLoadingScreen();
                    if (_mainRoot != null) _mainRoot.SetActive(true);
                    CheckServerReconnectStatusAsync(CustomDragState.EftSession);
                    return;
                }
            }

            if (_menuOp == null) return;
            if (CustomSortingTableView.HasItems(CustomDragState.InvController))
            {
                ShowBottomRightToast(Loc.T("В сортировочном столе лежат предметы", "Sorting table contains items"));
                return;
            }
            try
            {
                var session = AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession;
                var profile = AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.GetValue(_menuOp) as Profile;
                var raidSettings = AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_menuOp) as RaidSettings;
                if (raidSettings != null)
                {
                    if (!AreAllGroupPlayersReady(out string readyErr))
                    {
                        ShowBottomRightToast(readyErr);
                        return;
                    }

                    // Both pure SPT and Fika (Solo/Host) use LocalGameMatching -> LocalGameCreate (ERaidMode.Local)
                    raidSettings.RaidMode = ERaidMode.Local;
                    raidSettings.IsPveOffline = true;

                    bool scavLocked = CustomCharacterView.IsScavOnCooldown(out double scavLeft);
                    if (CustomDragState.IsScavSelected && scavLocked)
                    {
                        ShowBottomRightToast(Loc.T($"Дикий перезаряжается ({TimeSpan.FromSeconds(scavLeft):mm\\:ss})!", $"Scav is on cooldown ({TimeSpan.FromSeconds(scavLeft):mm\\:ss})!"));
                        return;
                    }
                    raidSettings.Side = CustomDragState.IsScavSelected ? ESideType.Savage : ESideType.Pmc;

                    if (raidSettings.SelectedLocation == null)
                        ApplySavedOrDefaultLocationAndTime();

                    if (!CustomDragState.IsScavSelected && !CheckLocationAccessKeys(raidSettings, profile, out string keyErr))
                    {
                        ShowBottomRightToast(keyErr);
                        return;
                    }
                    if (!CustomDragState.IsScavSelected && !CheckEquippedWeaponsCanFire(CustomDragState.InvController, profile, out string weaponErr))
                    {
                        ShowBottomRightToast(weaponErr);
                        return;
                    }

                    if (raidSettings.SelectedLocation != null)
                    {
                        PlayerPrefs.SetString("FastMenu_LastLocationId", raidSettings.SelectedLocation.Id);
                        PlayerPrefs.SetInt("FastMenu_LastDateTime", raidSettings.SelectedDateTime == EDateTime.PAST ? 1 : 0);
                        PlayerPrefs.Save();
                    }

                    if (!CustomDragState.IsScavSelected)
                        CustomCharacterView.SaveRaidLoadout(CustomDragState.InvController, profile ?? CustomDragState.InvController?.Profile as Profile);
                }

                SetSectionLock("СОРТ. СТОЛ", true,
                    Loc.T(
                        "ЗАГРУЗКА РЕЙДА\nСОРТИРОВОЧНЫЙ СТОЛ ЗАБЛОКИРОВАН\n\nВы можете работать со схроном, торговцами,\nбарахолкой, квестами и убежищем.",
                        "LOADING RAID\nSORTING TABLE IS LOCKED\n\nYou can still use stash, traders,\nflea market, quests, and hideout."));
                if (_workspaceSections.TryGetValue("СОРТ. СТОЛ", out var sortSecNow) && sortSecNow.activeSelf)
                    ToggleWorkspaceSection("ТОРГОВЦЫ");

                // Persist all stash/equipment changes to SPT backend before entering raid
                await CustomDragState.WaitPendingTransactionsAsync();
                if (session != null)
                {
                    await session.FlushOperationQueue();
                    await System.Threading.Tasks.Task.Delay(150);
                    await session.FlushOperationQueue();
                    var liveProfile = CustomDragState.InvController?.Profile as Profile ?? session.Profile;
                    if (liveProfile != null && liveProfile.Info?.Side != EPlayerSide.Savage)
                    {
                        profile = liveProfile;
                        AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.SetValue(_menuOp, liveProfile);
                    }
                }
                try
                {
                    var ta = UnityEngine.Object.FindObjectOfType<TarkovApplication>();
                    var taOp = ta != null ? AccessTools.Field(typeof(TarkovApplication), "_menuOperation")?.GetValue(ta) as MainMenuShowOperation : null;
                    if (taOp != null && !ReferenceEquals(taOp, _menuOp) &&
                        AccessTools.Field(typeof(MainMenuShowOperation), "_healthController")?.GetValue(taOp) != null)
                    {
                        _menuOp = taOp;
                    }
                }
                catch { }
                try { AccessTools.Method(typeof(MainMenuShowOperation), "StoreProfile")?.Invoke(_menuOp, null); } catch { }

                if (IsFikaLoaded())
                {
                    _fikaCurrentRoleIsClient = false;
                    _fikaStartTriggeredThisRaid = false;
                    _fikaHostWaitMode = PlayerPrefs.GetInt("FastMenu_FikaHostWaitMode", 0);
                    _fikaWaitForFriendsThisRaid = _fikaHostWaitMode == 1 ||
                        (_fikaHostWaitMode == 0 && HasOtherFikaPlayersOnline(profile?.Info?.Nickname));

                    bool fikaOk = await FikaPrepareRaidAsync(session, profile, raidSettings, _playersCtrl, CustomDragState.IsScavSelected);
                    if (!fikaOk)
                    {
                        SetSectionLock("СОРТ. СТОЛ", false);
                        SetMapAndTimeLocked(false);
                        ShowBottomRightToast(Loc.T("Ошибка создания сессии Fika — проверьте SPT.Server и мод fika-server", "Failed to create Fika session — check SPT.Server and fika-server mod"));
                        return;
                    }
                }
                if (_raidCancelRequested)
                {
                    HideRaidLoadingScreen();
                    return;
                }

                FastMenuWidgets.CloseContextMenu();
                CloseAllDropdowns();

                var pNames = new List<string>();
                if (_playersCtrl?.GroupPlayers != null && _playersCtrl.GroupPlayers.Count > 0)
                {
                    foreach (var gp in _playersCtrl.GroupPlayers)
                    {
                        var nick = gp?.Info?.Nickname;
                        if (!string.IsNullOrEmpty(nick)) pNames.Add(nick);
                    }
                }
                if (pNames.Count == 0 && !string.IsNullOrEmpty(profile?.Info?.Nickname))
                    pNames.Add(profile!.Info.Nickname);
                ShowRaidLoadingScreen(pNames);

                var tarkovApp = UnityEngine.Object.FindObjectOfType<TarkovApplication>();
                if (tarkovApp != null && raidSettings != null && tarkovApp.CurrentRaidSettings != null && tarkovApp.CurrentRaidSettings != raidSettings)
                {
                    tarkovApp.CurrentRaidSettings.SelectedLocation = raidSettings.SelectedLocation;
                    tarkovApp.CurrentRaidSettings.LocationId = raidSettings.LocationId;
                    tarkovApp.CurrentRaidSettings.SelectedDateTime = raidSettings.SelectedDateTime;
                    tarkovApp.CurrentRaidSettings.RaidMode = ERaidMode.Local;
                    tarkovApp.CurrentRaidSettings.IsPveOffline = true;
                    tarkovApp.CurrentRaidSettings.Side = raidSettings.Side;
                }

                var onReady = AccessTools.Field(typeof(MainMenuShowOperation), "action_3")?.GetValue(_menuOp) as Action;
                if (onReady == null)
                {
                    for (int w = 0; w < 40 && !_raidCancelRequested; w++)
                    {
                        await System.Threading.Tasks.Task.Delay(100);
                        onReady = AccessTools.Field(typeof(MainMenuShowOperation), "action_3")?.GetValue(_menuOp) as Action;
                        if (onReady != null) break;
                    }
                }
                if (tarkovApp != null && _menuOp != null)
                {
                    var menuOpField = AccessTools.Field(typeof(TarkovApplication), "_menuOperation");
                    var curTaOp = menuOpField?.GetValue(tarkovApp) as MainMenuShowOperation;
                    if (!ReferenceEquals(curTaOp, _menuOp))
                        menuOpField?.SetValue(tarkovApp, _menuOp);
                }
                if (onReady != null)
                {
                    onReady.Invoke();
                }
                else if (tarkovApp != null)
                {
                    var task = AccessTools.Method(typeof(TarkovApplication), "OnReadyToStartMatchingAsync")?.Invoke(tarkovApp, null) as System.Threading.Tasks.Task;
                    if (task != null) await task;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"StartRaid error: {ex}");
                HideRaidLoadingScreen();
                if (_mainRoot != null) _mainRoot.SetActive(true);
            }
        }

        private class GroupIconClickHandler : MonoBehaviour, IPointerClickHandler
        {
            public Action<PointerEventData>? OnClick;
            public void OnPointerClick(PointerEventData eventData) => OnClick?.Invoke(eventData);
        }

        private void BindMatchmakerController()
        {
            if (_menuOp == null) return;
            var ctrl = AccessTools.Field(typeof(MainMenuShowOperation), "_matchmakerPlayersController")?.GetValue(_menuOp)
                as EFT.UI.Matchmaker.MatchmakerPlayersController;
            if (ctrl == null || ctrl == _playersCtrl) return;

            if (_playersCtrl != null)
            {
                _playersCtrl.OnGroupCreated -= RefreshGroupWidget;
                _playersCtrl.OnGroupRemoved -= RefreshGroupWidget;
                _playersCtrl.OnGroupStatusChanged -= RefreshGroupWidget;
                _playersCtrl.OnRaidReadyStatusChanged -= OnRaidReadyChanged;
                _playersCtrl.OnInviteReceived -= OnGroupInviteReceived;
            }
            _playersCtrl = ctrl;
            _playersCtrl.OnGroupCreated += RefreshGroupWidget;
            _playersCtrl.OnGroupRemoved += RefreshGroupWidget;
            _playersCtrl.OnGroupStatusChanged += RefreshGroupWidget;
            _playersCtrl.OnRaidReadyStatusChanged += OnRaidReadyChanged;
            _playersCtrl.OnInviteReceived += OnGroupInviteReceived;
            if (_playersCtrl.SupportsLookingForGroup && !_playersCtrl.IsLookingForGroup)
            {
                try { _ = _playersCtrl.StartLookingForGroup(); } catch { }
            }
        }

        private void OnRaidReadyChanged(EFT.UI.Matchmaker.RaidPlayer _, bool __) => RefreshGroupWidget();

        private void OnGroupInviteReceived(EFT.GroupInvite invite)
        {
            if (invite == null) return;
            try
            {
                ShowCustomGroupInvitePopup(invite);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"OnGroupInviteReceived error: {ex.Message}");
                try { _playersCtrl?.ShowInviteInGroupWindow(invite); } catch { }
            }
        }

        private void ShowCustomGroupInvitePopup(EFT.GroupInvite invite)
        {
            if (_groupInvitePopup != null) Destroy(_groupInvitePopup);
            string senderNick = invite.FromProfile?.Info?.Nickname ?? invite.From ?? Loc.Eft("Player");
            int senderLv = invite.FromProfile?.Info?.Level ?? 0;
            string lvPart = senderLv > 0 ? Loc.T($" (Ур. {senderLv})", $" (Lv. {senderLv})") : "";

            _groupInvitePopup = CreatePanel("GroupInvitePopup", transform,
                new Vector2(0.34f, 0.40f), new Vector2(0.66f, 0.60f),
                new Color(0.045f, 0.05f, 0.06f, 0.99f), FastMenuWidgets.TextGold);
            _groupInvitePopup.transform.SetAsLastSibling();

            CreateText(_groupInvitePopup.transform,
                Loc.T(
                    $"<size=15><color=#E0C060>ПРИГЛАШЕНИЕ В ОТРЯД</color></size>\n\nБоец <color=#E8E2D0>{senderNick}{lvPart}</color> приглашает вас в группу.",
                    $"<size=15><color=#E0C060>SQUAD INVITATION</color></size>\n\nPlayer <color=#E8E2D0>{senderNick}{lvPart}</color> invites you to a group."),
                12.5f, new Vector2(0.05f, 0.34f), new Vector2(0.95f, 0.92f),
                TextAlignmentOptions.Center, TextBeige);

            CreateButton(_groupInvitePopup.transform, Loc.Eft("Accept", "ПРИНЯТЬ", "ACCEPT").ToUpperInvariant(), new Vector2(0.08f, 0.08f), new Vector2(0.47f, 0.28f),
                new Color(0.18f, 0.34f, 0.16f, 1f), FastMenuWidgets.TextGreen, () =>
                {
                    if (_groupInvitePopup != null) { Destroy(_groupInvitePopup); _groupInvitePopup = null; }
                    _isSelfReady = false;
                    _autoStartingGroupRaid = false;
                    try { _playersCtrl?.AcceptInvitation(invite); } catch { }
                    RefreshGroupWidget();
                });

            CreateButton(_groupInvitePopup.transform, Loc.Eft("Decline", "ОТКЛОНИТЬ", "DECLINE").ToUpperInvariant(), new Vector2(0.53f, 0.08f), new Vector2(0.92f, 0.28f),
                BtnDanger, Color.white, () =>
                {
                    if (_groupInvitePopup != null) { Destroy(_groupInvitePopup); _groupInvitePopup = null; }
                    try { _playersCtrl?.DeclineInvitation(invite); } catch { }
                });
        }

        private bool AreAllGroupPlayersReady(out string reason)
        {
            reason = "";
            if (_playersCtrl != null && _playersCtrl.IsMeInGroup && _playersCtrl.GroupPlayers != null && _playersCtrl.GroupPlayers.Count > 1)
            {
                foreach (var gp in _playersCtrl.GroupPlayers)
                {
                    if (gp == null) continue;
                    bool r = _playersCtrl.GetReadyStatus(gp.AccountId) || gp.IsReady;
                    if (!r)
                    {
                        reason = Loc.T(
                            $"Ожидание готовности: {gp.Info?.Nickname ?? gp.AccountId} не поставил галочку (✓) на иконке бойца!",
                            $"Waiting for ready: {gp.Info?.Nickname ?? gp.AccountId} has not checked (✓) their squad icon!");
                        return false;
                    }
                }
                if (!_playersCtrl.IsLeader)
                {
                    reason = Loc.T("Все бойцы готовы (✓) — ожидание запуска рейда лидером группы...", "All squad members ready (✓) — waiting for group leader to start...");
                    return false;
                }
                return true;
            }

            return true;
        }

        private static bool CheckEquippedWeaponsCanFire(InventoryController? invController, Profile? profile, out string error)
        {
            error = "";
            var equip = invController?.Inventory?.Equipment ?? profile?.Inventory?.Equipment;
            if (equip == null) return true;

            foreach (var slType in new[] { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster })
            {
                if (equip.GetSlot(slType)?.ContainedItem is Weapon w && w.MissingVitalParts != null && w.MissingVitalParts.Any())
                {
                    var missingNames = w.MissingVitalParts
                        .Select(sl => !string.IsNullOrEmpty(sl.Name) ? sl.Name.Localized() : sl.ID)
                        .Where(s => !string.IsNullOrEmpty(s))
                        .Distinct()
                        .Take(3);
                    string partsStr = string.Join(", ", missingNames);
                    error = string.IsNullOrEmpty(partsStr)
                        ? Loc.T($"Оружие «{w.LocalizedShortName()}» не может стрелять (отсутствует важная деталь)!", $"Weapon \"{w.LocalizedShortName()}\" cannot fire (missing vital part)!")
                        : Loc.T($"Оружие «{w.LocalizedShortName()}» не может стрелять (нет: {partsStr})!", $"Weapon \"{w.LocalizedShortName()}\" cannot fire (missing: {partsStr})!");
                    return false;
                }
            }
            return true;
        }

        private bool CheckLocationAccessKeys(RaidSettings raidSettings, Profile? profile, out string error)
        {
            error = "";
            var loc = raidSettings.SelectedLocation;
            if (loc?.AccessKeys == null || loc.AccessKeys.Length == 0) return true;

            string locName = Loc.LocationName(loc);
            var equip = CustomDragState.InvController?.Inventory?.Equipment ?? profile?.Inventory?.Equipment;
            bool selfHasKey = equip != null && equip.GetAllItems().Any(it => it != null && loc.AccessKeys.Contains(it.StringTemplateId));
            if (!selfHasKey)
            {
                error = Loc.T($"Для входа на «{locName}» нужна ключ-карта в снаряжении (подсумке/карманах/разгрузке)!", $"Entering \"{locName}\" requires a keycard in equipment (pouch/pockets/rig)!");
                return false;
            }

            if (_playersCtrl != null && _playersCtrl.IsMeInGroup && _playersCtrl.GroupPlayers != null && _playersCtrl.GroupPlayers.Count > 1)
            {
                foreach (var gp in _playersCtrl.GroupPlayers)
                {
                    if (gp != null && !gp.HasAccessToCoop)
                    {
                        error = Loc.T($"У игрока {gp.Info?.Nickname ?? gp.AccountId} нет доступа/ключ-карты для «{locName}»!", $"Player {gp.Info?.Nickname ?? gp.AccountId} lacks access/keycard for \"{locName}\"!");
                        return false;
                    }
                }
                if (_playersCtrl.GetCoopBlockReason(out var blockReason))
                {
                    error = Loc.T($"Вход в кооп для «{locName}» заблокирован ({blockReason}) — проверьте ключ-карты у всех игроков!", $"Co-op entry to \"{locName}\" is blocked ({blockReason}) — check keycards for all players!");
                    return false;
                }
            }
            return true;
        }

        private void RefreshGroupWidget()
        {
            if (_fighterSlots.Count == 0) return;
            var group = _playersCtrl?.GroupPlayers;
            string selfAid = _menuOp != null
                ? (AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.GetValue(_menuOp) as Profile)?.AccountId ?? ""
                : "";

            bool fikaActive = IsFikaLoaded() && (group == null || group.Count == 0);
            int fikaOnlineCount = fikaActive ? Mathf.Max(1, _fikaOnlinePlayers.Count(p => !p.Nickname.StartsWith("headless_", StringComparison.OrdinalIgnoreCase))) : 1;
            bool hasOpenFikaRaid = fikaActive && _fikaLobbies.Any(l => l.Status == 2 || (l.Status == 1 && l.LocalPlayerInRaid && !l.LocalPlayerDied));

            for (int i = 0; i < _fighterSlots.Count; i++)
            {
                var (root, bg, border, readyTxt, leaderTxt) = _fighterSlots[i];
                if (group != null && group.Count > 0)
                {
                    if (i < group.Count && group[i] != null)
                    {
                        var gp = group[i];
                        bool ready = _playersCtrl != null && (_playersCtrl.GetReadyStatus(gp.AccountId) || gp.IsReady);
                        if (gp.AccountId == selfAid) _isSelfReady = ready;
                        leaderTxt.text = gp.IsLeader ? "★" : "";
                        readyTxt.text = ready ? "✓" : "";
                        bg.color = ready ? new Color(0.14f, 0.24f, 0.13f, 1f) : new Color(0.11f, 0.13f, 0.15f, 1f);
                        border.effectColor = gp.IsLeader ? FastMenuWidgets.TextGold : new Color(0.45f, 0.42f, 0.32f, 0.9f);
                    }
                    else
                    {
                        leaderTxt.text = "";
                        readyTxt.text = "";
                        bg.color = new Color(0.06f, 0.065f, 0.075f, 1f);
                        border.effectColor = BorderOlive;
                    }
                }
                else if (fikaActive)
                {
                    if (i < fikaOnlineCount)
                    {
                        leaderTxt.text = i == 0 ? "★" : "";
                        readyTxt.text = (i > 0 && hasOpenFikaRaid) ? "▶" : (i == 0 && _isSelfReady ? "✓" : "");
                        bg.color = i == 0
                            ? new Color(0.12f, 0.16f, 0.14f, 1f)
                            : (hasOpenFikaRaid ? new Color(0.16f, 0.30f, 0.15f, 1f) : new Color(0.12f, 0.18f, 0.22f, 1f));
                        border.effectColor = i == 0
                            ? FastMenuWidgets.TextGold
                            : (hasOpenFikaRaid ? FastMenuWidgets.TextGreen : new Color(0.42f, 0.58f, 0.68f, 0.95f));
                    }
                    else
                    {
                        leaderTxt.text = "";
                        readyTxt.text = "";
                        bg.color = new Color(0.06f, 0.065f, 0.075f, 1f);
                        border.effectColor = BorderOlive;
                    }
                }
                else
                {
                    if (i == 0)
                    {
                        leaderTxt.text = "★";
                        readyTxt.text = _isSelfReady ? "✓" : "";
                        bg.color = _isSelfReady ? new Color(0.14f, 0.24f, 0.13f, 1f) : new Color(0.11f, 0.13f, 0.15f, 1f);
                        border.effectColor = FastMenuWidgets.TextGold;
                    }
                    else
                    {
                        leaderTxt.text = "";
                        readyTxt.text = "";
                        bg.color = new Color(0.06f, 0.065f, 0.075f, 1f);
                        border.effectColor = BorderOlive;
                    }
                }
            }

            CheckAutoStartGroupRaid();
        }

        private void CheckAutoStartGroupRaid()
        {
            if (_playersCtrl == null || !_playersCtrl.IsMeInGroup || _playersCtrl.GroupPlayers == null || _playersCtrl.GroupPlayers.Count <= 1)
            {
                _autoStartingGroupRaid = false;
                return;
            }
            bool everyoneReady = true;
            foreach (var gp in _playersCtrl.GroupPlayers)
            {
                if (gp == null) continue;
                if (!(_playersCtrl.GetReadyStatus(gp.AccountId) || gp.IsReady))
                {
                    everyoneReady = false;
                    break;
                }
            }
            if (!everyoneReady)
            {
                _autoStartingGroupRaid = false;
                return;
            }
            if (_playersCtrl.IsLeader && !_autoStartingGroupRaid && !_raidLoadingActive && !_isBackgroundLoading &&
                _mainRoot != null && _mainRoot.activeInHierarchy)
            {
                _autoStartingGroupRaid = true;
                ShowBottomRightToast(Loc.T("Все бойцы отряда готовы (✓) — запуск рейда!", "All squad members ready (✓) — starting raid!"));
                SetMapAndTimeLocked(true);
            StartRaid();
            }
        }

        private void BuildGroupWidget(Transform parent)
        {
            _fighterSlots.Clear();
            var box = new GameObject("GroupWidget", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(LayoutElement), typeof(HorizontalLayoutGroup));
            box.transform.SetParent(parent, false);
            _groupWidgetBoxImg = box.GetComponent<Image>();
            _groupWidgetBoxImg.color = BtnNormal;
            var outline = box.GetComponent<Outline>();
            outline.effectColor = BorderOlive;
            outline.effectDistance = new Vector2(1f, -1f);

            var le = box.GetComponent<LayoutElement>();
            le.preferredWidth = 132f;
            le.minWidth = 132f;
            le.preferredHeight = 32f;

            var hlg = box.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(4, 4, 5, 5);
            hlg.spacing = 3f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            for (int i = 0; i < 5; i++)
            {
                int slotIdx = i;
                var iconGo = new GameObject($"Fighter_{i}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(LayoutElement), typeof(GroupIconClickHandler));
                iconGo.transform.SetParent(box.transform, false);
                var ile = iconGo.GetComponent<LayoutElement>();
                ile.preferredWidth = 22f;
                ile.minWidth = 22f;
                ile.preferredHeight = 22f;
                ile.minHeight = 22f;

                var slotImg = iconGo.GetComponent<Image>();
                slotImg.color = slotIdx == 0 ? new Color(0.11f, 0.13f, 0.15f, 1f) : new Color(0.06f, 0.065f, 0.075f, 1f);
                var slotOut = iconGo.GetComponent<Outline>();
                slotOut.effectColor = slotIdx == 0 ? new Color(0.45f, 0.42f, 0.32f, 0.9f) : BorderOlive;
                slotOut.effectDistance = new Vector2(1f, -1f);

                // Clean 2-part player silhouette (head + shoulders)
                var iconColor = slotIdx == 0 ? TextBeige : TextDim;
                var head = CreateRect("Head", iconGo.transform, new Vector2(0.36f, 0.56f), new Vector2(0.64f, 0.84f), iconColor);
                head.GetComponent<Image>().raycastTarget = false;
                var body = CreateRect("Body", iconGo.transform, new Vector2(0.20f, 0.14f), new Vector2(0.80f, 0.48f), iconColor);
                body.GetComponent<Image>().raycastTarget = false;

                var leaderMark = CreateText(iconGo.transform, slotIdx == 0 ? "★" : "", 12f, Vector2.zero, Vector2.one, TextAlignmentOptions.TopLeft,
                    FastMenuWidgets.TextGold);
                leaderMark.raycastTarget = false;

                var readyCheck = CreateText(iconGo.transform, "", 13f, Vector2.zero, Vector2.one, TextAlignmentOptions.BottomRight,
                    new Color(0.45f, 0.90f, 0.35f, 1f));
                readyCheck.raycastTarget = false;

                _fighterSlots.Add((iconGo, slotImg, slotOut, readyCheck, leaderMark));

                iconGo.GetComponent<GroupIconClickHandler>().OnClick = ped =>
                {
                    if (IsFikaLoaded())
                    {
                        ToggleFriendsDropdown(slotIdx);
                        return;
                    }
                    if (ped.button == PointerEventData.InputButton.Right)
                    {
                        ToggleFriendsDropdown(slotIdx);
                    }
                    else if (ped.button == PointerEventData.InputButton.Left)
                    {
                        string selfAid = _menuOp != null
                            ? (AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.GetValue(_menuOp) as Profile)?.AccountId ?? ""
                            : "";
                        var grp = _playersCtrl?.GroupPlayers;
                        bool isOwnSlot = (grp == null || grp.Count == 0)
                            ? slotIdx == 0
                            : (slotIdx < grp.Count && grp[slotIdx]?.AccountId == selfAid);
                        bool isEmptySlot = (grp == null || grp.Count == 0)
                            ? slotIdx > 0
                            : slotIdx >= grp.Count;
                        if (isOwnSlot)
                        {
                            _isSelfReady = !_isSelfReady;
                            if (_playersCtrl != null)
                                _playersCtrl.SetCurrentPlayerReadyStatus(_isSelfReady, RefreshGroupWidget);
                            RefreshGroupWidget();
                        }
                        else if (isEmptySlot)
                        {
                            ToggleFriendsDropdown(slotIdx);
                        }
                    }
                };
            }
        }

        private void CloseAllDropdowns(GameObject? except = null)
        {
            if (_mapDropdown != null && _mapDropdown != except) _mapDropdown.SetActive(false);
            if (_timeDropdown != null && _timeDropdown != except) _timeDropdown.SetActive(false);
            if (_friendsDropdown != null && _friendsDropdown != except) _friendsDropdown.SetActive(false);
            if (_exitConfirmPopup != null && _exitConfirmPopup != except) _exitConfirmPopup.SetActive(false);
        }

        private void BuildMapDropdown(Transform mainRoot)
        {
            _mapDropdown = CreatePanel("MapDropdown", mainRoot,
                new Vector2(0.47f, 0.952f), new Vector2(0.62f, 0.952f),
                new Color(0.055f, 0.060f, 0.068f, 0.99f), BorderOlive);
            var mrt = _mapDropdown.GetComponent<RectTransform>();
            mrt.pivot = new Vector2(0.5f, 1f);
            mrt.sizeDelta = Vector2.zero;
            var csf = _mapDropdown.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _mapDropdown.SetActive(false);
        }

        private void ToggleMapDropdown()
        {
            if (_mapDropdown == null) return;
            bool next = !_mapDropdown.activeSelf;
            CloseAllDropdowns(_mapDropdown);
            _mapDropdown.SetActive(next);
            if (!next) return;
            _mapDropdown.transform.SetAsLastSibling();

            for (int i = _mapDropdown.transform.childCount - 1; i >= 0; i--)
                Destroy(_mapDropdown.transform.GetChild(i).gameObject);

            var vlg = _mapDropdown.GetComponent<VerticalLayoutGroup>() ?? _mapDropdown.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.spacing = 4f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;

            var session = AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession;
            var profile = AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.GetValue(_menuOp) as Profile;
            var raidSettings = AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_menuOp) as RaidSettings;
            var locations = session?.LocationSettings?.locations?.Values;
            int playerLevel = profile?.Info?.Level ?? 1;

            if (locations == null)
            {
                CreateDropdownRow(_mapDropdown.transform, Loc.T("Нет данных карт", "No map data"), false, null);
                return;
            }

            var filtered = new List<(JsonType.LocationSettings.Location Loc, string Label, bool IsLabs)>();
            foreach (var loc in locations.OrderBy(l => l.Name))
            {
                if (loc == null || loc.IsHideout) continue;
                bool isLabs = string.Equals(loc.Id, "laboratory", StringComparison.OrdinalIgnoreCase);
                if (!isLabs && loc.IsSecret) continue;
                if (!loc.Enabled || loc.Locked) continue;
                if (playerLevel < loc.RequiredPlayerLevelMin && !isLabs) continue;
                string idLow = (loc.Id ?? "").ToLowerInvariant();
                if (idLow.Contains("arena") || idLow.Contains("labyrinth") || idLow.Contains("suburbs") ||
                    idLow.Contains("terminal") || idLow.Contains("town"))
                    continue;

                string baseName = Loc.LocationName(loc);
                filtered.Add((loc, baseName, isLabs));
            }

            // Remove the first duplicate "Эпицентр" (keep the second one) and any other duplicate names by keeping last
            var dedupedReversed = new List<(JsonType.LocationSettings.Location Loc, string Label, bool IsLabs)>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = filtered.Count - 1; i >= 0; i--)
            {
                if (seenNames.Add(filtered[i].Label))
                    dedupedReversed.Add(filtered[i]);
            }
            dedupedReversed.Reverse();

            bool hasLabsKey = HasLabsKeycardInEquipment(CustomDragState.InvController);
            foreach (var (captured, baseLabel, isLabs) in dedupedReversed)
            {
                string noKeyStr = Loc.T("нет ключа доступа", "no access keycard");
                string label = (isLabs && !hasLabsKey)
                    ? $"{baseLabel}\n<size=12><color=#E05050>{noKeyStr}</color></size>"
                    : baseLabel;

                CreateDropdownRow(_mapDropdown.transform, label, true, () =>
                {
                    if (raidSettings != null)
                    {
                        raidSettings.SelectedLocation = captured;
                        raidSettings.LocationId = captured.Id;
                        try { _playersCtrl?.ApplyRaidSettings(raidSettings); } catch { }
                    }
                    PlayerPrefs.SetString("FastMenu_LastLocationId", captured.Id);
                    PlayerPrefs.Save();
                    if (_mapBtnText != null)
                    {
                        _mapBtnText.enableWordWrapping = true;
                        _mapBtnText.text = (isLabs && !HasLabsKeycardInEquipment(CustomDragState.InvController))
                            ? $"{baseLabel}\n<size=12><color=#E05050>{noKeyStr}</color></size>"
                            : baseLabel;
                    }
                    _mapDropdown.SetActive(false);
                });
            }
        }

        public static string? GetMapNameById(string? locationId)
        {
            if (string.IsNullOrEmpty(locationId)) return null;
            try
            {
                var locs = CustomDragState.EftSession?.LocationSettings?.locations?.Values;
                var match = locs?.FirstOrDefault(l => l != null &&
                    string.Equals(l.Id, locationId, StringComparison.OrdinalIgnoreCase));
                if (match == null) return null;
                return Loc.LocationName(match);
            }
            catch { return null; }
        }

        public static bool TrySelectMapById(string locationId, out string? mapName)
        {
            mapName = null;
            if (_instance == null || string.IsNullOrEmpty(locationId)) return false;
            try
            {
                var menuRaidSettings = _instance._menuOp != null
                    ? AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_instance._menuOp) as RaidSettings
                    : null;
                var app = Comfort.Common.Singleton<EFT.TarkovApplication>.Instance;
                var appRaidSettings = app?.CurrentRaidSettings;
                var locs = CustomDragState.EftSession?.LocationSettings?.locations?.Values;
                if (locs == null) return false;
                var match = locs.FirstOrDefault(l => l != null && l.Enabled && !l.Locked &&
                    string.Equals(l.Id, locationId, StringComparison.OrdinalIgnoreCase));
                if (match == null) return false;

                if (menuRaidSettings != null)
                {
                    menuRaidSettings.SelectedLocation = match;
                    menuRaidSettings.LocationId = match.Id;
                    try { _instance._playersCtrl?.ApplyRaidSettings(menuRaidSettings); } catch { }
                }
                if (appRaidSettings != null)
                {
                    appRaidSettings.SelectedLocation = match;
                    appRaidSettings.LocationId = match.Id;
                }
                PlayerPrefs.SetString("FastMenu_LastLocationId", match.Id);
                PlayerPrefs.Save();
                mapName = Loc.LocationName(match);
                if (_instance._mapBtnText != null)
                {
                    _instance._mapBtnText.enableWordWrapping = true;
                    _instance._mapBtnText.text = mapName;
                }
                return true;
            }
            catch { return false; }
        }

        private void BuildTimeDropdown(Transform mainRoot)
        {
            _timeDropdown = CreatePanel("TimeDropdown", mainRoot,
                new Vector2(0.56f, 0.855f), new Vector2(0.68f, 0.952f),
                new Color(0.055f, 0.060f, 0.068f, 0.99f), BorderOlive);
            _timeDropdown.SetActive(false);
        }

        private void ToggleTimeDropdown()
        {
            if (_timeDropdown == null) return;
            bool next = !_timeDropdown.activeSelf;
            CloseAllDropdowns(_timeDropdown);
            _timeDropdown.SetActive(next);
            if (!next) return;
            _timeDropdown.transform.SetAsLastSibling();

            for (int i = _timeDropdown.transform.childCount - 1; i >= 0; i--)
                Destroy(_timeDropdown.transform.GetChild(i).gameObject);

            var vlg = _timeDropdown.GetComponent<VerticalLayoutGroup>() ?? _timeDropdown.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.spacing = 4f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            var session = AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession;
            var raidSettings = AccessTools.Field(typeof(MainMenuShowOperation), "raidSettings_0")?.GetValue(_menuOp) as RaidSettings;

            string? currTime = session?.LocationTime;
            if (string.IsNullOrEmpty(currTime)) currTime = DateTime.Now.ToString("HH:mm:ss");
            string altTime = "03:00:00";
            if (DateTime.TryParse(currTime, out var dt))
            {
                currTime = dt.ToString("HH:mm");
                altTime = dt.AddHours(12).ToString("HH:mm");
            }

            CreateDropdownRow(_timeDropdown.transform, Loc.T($"ДЕНЬ / ТЕКУЩЕЕ ({currTime})", $"DAY / CURRENT ({currTime})"), true, () =>
            {
                if (raidSettings != null)
                {
                    raidSettings.SelectedDateTime = EDateTime.CURR;
                    try { _playersCtrl?.ApplyRaidSettings(raidSettings); } catch { }
                }
                PlayerPrefs.SetInt("FastMenu_LastDateTime", 0);
                PlayerPrefs.Save();
                if (_timeBtnText != null) _timeBtnText.text = currTime;
                _timeDropdown.SetActive(false);
            });
            CreateDropdownRow(_timeDropdown.transform, Loc.T($"НОЧЬ / СДВИГ ({altTime})", $"NIGHT / SHIFT ({altTime})"), true, () =>
            {
                if (raidSettings != null)
                {
                    raidSettings.SelectedDateTime = EDateTime.PAST;
                    try { _playersCtrl?.ApplyRaidSettings(raidSettings); } catch { }
                }
                PlayerPrefs.SetInt("FastMenu_LastDateTime", 1);
                PlayerPrefs.Save();
                if (_timeBtnText != null) _timeBtnText.text = altTime;
                _timeDropdown.SetActive(false);
            });
        }

        private void BuildFriendsDropdown(Transform mainRoot)
        {
            _friendsDropdown = CreatePanel("FriendsDropdown", mainRoot,
                new Vector2(0.70f, 0.952f), new Vector2(0.95f, 0.952f),
                new Color(0.055f, 0.060f, 0.068f, 0.99f), BorderOlive);
            var frt = _friendsDropdown.GetComponent<RectTransform>();
            frt.pivot = new Vector2(1f, 1f);
            frt.sizeDelta = Vector2.zero;
            var csf = _friendsDropdown.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _friendsDropdown.SetActive(false);
        }

        private void ToggleFriendsDropdown(int slotIdx = 0)
        {
            if (_friendsDropdown == null) return;
            bool next = !_friendsDropdown.activeSelf;
            CloseAllDropdowns(_friendsDropdown);
            _friendsDropdown.SetActive(next);
            if (!next) return;
            _friendsDropdown.transform.SetAsLastSibling();
            RebuildFriendsDropdownContent(slotIdx);
            if (IsFikaLoaded())
                PollFikaStateAsync(forceRefreshDropdown: true);
        }

        private void RebuildFriendsDropdownContent(int slotIdx = 0)
        {
            if (_friendsDropdown == null) return;
            for (int i = _friendsDropdown.transform.childCount - 1; i >= 0; i--)
                Destroy(_friendsDropdown.transform.GetChild(i).gameObject);

            var vlg = _friendsDropdown.GetComponent<VerticalLayoutGroup>() ?? _friendsDropdown.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.spacing = 4f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;

            if (IsFikaLoaded())
            {
                CreateDropdownRow(_friendsDropdown.transform, Loc.T("<color=#E0C060>КООП FIKA (СЕТЬ / RADMIN VPN)</color>", "<color=#E0C060>FIKA CO-OP (NETWORK / RADMIN VPN)</color>"), false, null);

                _fikaHostWaitMode = PlayerPrefs.GetInt("FastMenu_FikaHostWaitMode", 0);
                string modeLabel = _fikaHostWaitMode switch
                {
                    1 => Loc.T("РЕЖИМ ХОСТА: <color=#78E068>ЖДАТЬ ДРУЗЕЙ</color>", "HOST MODE: <color=#78E068>WAIT FOR FRIENDS</color>"),
                    2 => Loc.T("РЕЖИМ ХОСТА: <color=#E0C060>СОЛО (СРАЗУ В БОЙ)</color>", "HOST MODE: <color=#E0C060>SOLO (DEPLOY NOW)</color>"),
                    _ => Loc.T("РЕЖИМ ХОСТА: <color=#8CD4FF>АВТО (ПО ИГРОКАМ В СЕТИ)</color>", "HOST MODE: <color=#8CD4FF>AUTO (BY ONLINE PLAYERS)</color>")
                };
                CreateDropdownRow(_friendsDropdown.transform, modeLabel, true, () =>
                {
                    _fikaHostWaitMode = (_fikaHostWaitMode + 1) % 3;
                    PlayerPrefs.SetInt("FastMenu_FikaHostWaitMode", _fikaHostWaitMode);
                    PlayerPrefs.Save();
                    RebuildFriendsDropdownContent(slotIdx);
                });

                CreateDropdownRow(_friendsDropdown.transform, Loc.T("АКТИВНЫЕ РЕЙДЫ (ПОДКЛЮЧЕНИЕ):", "ACTIVE RAIDS (JOIN):"), false, null);
                if (_fikaLobbies.Count == 0)
                {
                    CreateDropdownRow(_friendsDropdown.transform, Loc.T("Нет открытых рейдов (нажмите НАЧАТЬ ИГРУ для хоста)", "No open raids (press START RAID to host)"), false, null);
                }
                else
                {
                    foreach (var lob in _fikaLobbies)
                    {
                        var capturedLob = lob;
                        string mapName = GetLocalizedMapName(lob.Location);
                        string sideStr = lob.Side == ESideType.Savage ? Loc.Eft("Savage", "Дикий", "Scav") : Loc.Eft("PMC", "ЧВК", "PMC");
                        string timeStr = lob.Time == EDateTime.CURR ? Loc.Eft("Day") : Loc.T("Ночь", "Night");
                        bool canJoinNew = lob.Status == 2;
                        bool canRejoin = lob.Status == 1 && lob.LocalPlayerInRaid && !lob.LocalPlayerDied;

                        if (canJoinNew)
                        {
                            CreateDropdownRow(_friendsDropdown.transform,
                                Loc.T($"<color=#78E068>▶ ВОЙТИ К {lob.HostUsername}:</color> {mapName} ({sideStr}, {timeStr}) [{lob.PlayerCount}]", $"<color=#78E068>▶ JOIN {lob.HostUsername}:</color> {mapName} ({sideStr}, {timeStr}) [{lob.PlayerCount}]"),
                                !_raidLoadingActive && !_isJoiningFikaRaid,
                                () => JoinFikaRaidAsync(capturedLob));
                        }
                        else if (canRejoin)
                        {
                            CreateDropdownRow(_friendsDropdown.transform,
                                Loc.T($"<color=#E0C060>↻ ВЕРНУТЬСЯ К {lob.HostUsername}:</color> {mapName} ({sideStr})", $"<color=#E0C060>↻ REJOIN {lob.HostUsername}:</color> {mapName} ({sideStr})"),
                                !_raidLoadingActive && !_isJoiningFikaRaid,
                                () => JoinFikaRaidAsync(capturedLob));
                        }
                        else if (lob.Status == 0)
                        {
                            CreateDropdownRow(_friendsDropdown.transform,
                                Loc.T($"⏳ {lob.HostUsername}: {mapName} (подготовка хоста...)", $"⏳ {lob.HostUsername}: {mapName} (host preparing...)"), false, null);
                        }
                        else
                        {
                            string why = (lob.LocalPlayerInRaid && lob.LocalPlayerDied) ? Loc.T("вы погибли", "you died") : Loc.T("рейд уже идёт", "raid in progress");
                            CreateDropdownRow(_friendsDropdown.transform,
                                $"🔒 {lob.HostUsername}: {mapName} ({why})", false, null);
                        }
                    }
                }

                CreateDropdownRow(_friendsDropdown.transform, Loc.T("ИГРОКИ НА СЕРВЕРЕ:", "PLAYERS ON SERVER:"), false, null);
                int onlineShown = 0;
                foreach (var pl in _fikaOnlinePlayers)
                {
                    if (string.IsNullOrEmpty(pl.Nickname) || pl.Nickname.StartsWith("headless_", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string actStr = pl.Activity switch
                    {
                        1 => string.IsNullOrEmpty(pl.Location) ? Loc.T("<color=#78E068>в рейде</color>", "<color=#78E068>in raid</color>") : Loc.T($"<color=#78E068>в рейде ({GetLocalizedMapName(pl.Location)})</color>", $"<color=#78E068>in raid ({GetLocalizedMapName(pl.Location)})</color>"),
                        2 => Loc.T("в схроне", "in stash"),
                        3 => Loc.T("в убежище", "in hideout"),
                        4 => Loc.T("на барахолке", "on flea market"),
                        _ => Loc.T("в меню", "in menu")
                    };
                    CreateDropdownRow(_friendsDropdown.transform, $"• {pl.Nickname} ({Loc.Eft("LVLKILLLIST")}{pl.Level}) — {actStr}", false, null);
                    onlineShown++;
                }
                if (onlineShown == 0)
                    CreateDropdownRow(_friendsDropdown.transform, Loc.T("Обновление списка игроков...", "Refreshing player list..."), false, null);

                CreateDropdownRow(_friendsDropdown.transform, Loc.T("↻ ОБНОВИТЬ СПИСОК РЕЙДОВ", "↻ REFRESH RAID LIST"), true, () =>
                {
                    PollFikaStateAsync(forceRefreshDropdown: true);
                });
                return;
            }

            var session = AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp);
            var profile = AccessTools.Field(typeof(MainMenuShowOperation), "profile_0")?.GetValue(_menuOp) as Profile;
            string selfAid = profile?.AccountId ?? "";
            var social = session != null ? AccessTools.Property(session.GetType(), "SocialNetwork")?.GetValue(session) as SocialNetwork : null;

            var grp = _playersCtrl?.GroupPlayers;
            if (grp != null && slotIdx >= 0 && slotIdx < grp.Count && grp[slotIdx] != null)
            {
                var target = grp[slotIdx];
                string tNick = target.Info?.Nickname ?? target.AccountId;
                CreateDropdownRow(_friendsDropdown.transform, Loc.T($"БОЕЦ: {tNick}", $"PLAYER: {tNick}") + (target.IsLeader ? " ★" : ""), false, null);
                if (target.AccountId != selfAid && _playersCtrl != null && _playersCtrl.IsLeader)
                {
                    CreateDropdownRow(_friendsDropdown.transform, Loc.T("★ ПЕРЕДАТЬ ЛИДЕРСТВО", "★ TRANSFER LEADERSHIP"), true, () =>
                    {
                        _playersCtrl.TransferLeadership(target.AccountId, RefreshGroupWidget);
                        _friendsDropdown.SetActive(false);
                        ShowBottomRightToast(Loc.T($"Лидерство передано: {tNick}", $"Leadership transferred to: {tNick}"));
                    });
                    CreateDropdownRow(_friendsDropdown.transform, Loc.T("✕ ИСКЛЮЧИТЬ ИЗ ГРУППЫ", "✕ KICK FROM GROUP"), true, () =>
                    {
                        _playersCtrl.RemovePlayerFromGroup(target.AccountId, RefreshGroupWidget);
                        _friendsDropdown.SetActive(false);
                    });
                }
            }

            if (_playersCtrl != null && _playersCtrl.IsMeInGroup)
            {
                if (_playersCtrl.IsLeader)
                {
                    CreateDropdownRow(_friendsDropdown.transform, Loc.T("РАСПУСТИТЬ ГРУППУ", "DISBAND GROUP"), true, () =>
                    {
                        _playersCtrl.DisbandGroup(RefreshGroupWidget);
                        _friendsDropdown.SetActive(false);
                    });
                }
                else
                {
                    CreateDropdownRow(_friendsDropdown.transform, Loc.T("ПОКИНУТЬ ГРУППУ", "LEAVE GROUP"), true, async () =>
                    {
                        _friendsDropdown.SetActive(false);
                        await _playersCtrl.LeaveGroup();
                        RefreshGroupWidget();
                    });
                }
            }

            if (_playersCtrl != null)
            {
                if (_playersCtrl.SupportsLookingForGroup && !_playersCtrl.IsLookingForGroup)
                {
                    try { _ = _playersCtrl.StartLookingForGroup(); } catch { }
                }
                try { _ = _playersCtrl.UpdateStatus(); } catch { }
            }

            CreateDropdownRow(_friendsDropdown.transform, Loc.T("ИГРОКИ НА СЕРВЕРЕ:", "PLAYERS ON SERVER:"), false, null);
            var shownAids = new HashSet<string> { selfAid };
            if (grp != null)
            {
                foreach (var gp in grp)
                    if (gp != null && !string.IsNullOrEmpty(gp.AccountId)) shownAids.Add(gp.AccountId);
            }

            int added = 0;
            if (_playersCtrl?.RaidReadyPlayers != null)
            {
                foreach (var rp in _playersCtrl.RaidReadyPlayers)
                {
                    if (rp == null || string.IsNullOrEmpty(rp.AccountId) || !shownAids.Add(rp.AccountId)) continue;
                    string nick = rp.Info?.Nickname ?? rp.AccountId;
                    int lv = rp.Info?.Level ?? 1;
                    var captured = rp;
                    CreateDropdownRow(_friendsDropdown.transform, $"+ {nick} ({Loc.Eft("LVLKILLLIST")}{lv})", true, () =>
                    {
                        _playersCtrl.SendInvite(captured, true, () => ShowBottomRightToast(Loc.T($"Приглашение отправлено: {nick}", $"Invite sent: {nick}")));
                        _friendsDropdown.SetActive(false);
                    });
                    added++;
                }
            }

            if (social?.FriendsList != null)
            {
                foreach (var f in social.FriendsList)
                {
                    if (f == null || !shownAids.Add(f.Id)) continue;
                    string nick = string.IsNullOrEmpty(f.LocalizedNickname) ? f.Id : f.LocalizedNickname;
                    string fid = f.Id;
                    CreateDropdownRow(_friendsDropdown.transform, $"+ {nick} ({Loc.Eft("friend")})", true, () =>
                    {
                        _playersCtrl?.SendInvite(fid, true, () => ShowBottomRightToast(Loc.T($"Приглашение отправлено: {nick}", $"Invite sent: {nick}")));
                        _friendsDropdown.SetActive(false);
                    });
                    added++;
                }
            }

            if (added == 0)
            {
                CreateDropdownRow(_friendsDropdown.transform, Loc.T("Нет других игроков (для коопа установите Fika в Настройках)", "No other players (install Fika in Settings for co-op)"), false, null);
            }

            CreateDropdownRow(_friendsDropdown.transform, Loc.T("↻ ОБНОВИТЬ СПИСОК", "↻ REFRESH LIST"), true, () =>
            {
                if (_playersCtrl != null) _ = _playersCtrl.StartLookingForGroup();
                _friendsDropdown.SetActive(false);
                ToggleFriendsDropdown(slotIdx);
            });
        }

        private void CreateDropdownRow(Transform parent, string label, bool interactable, Action? onClick)
        {
            var go = new GameObject("Row_" + label, typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 28f;
            go.GetComponent<Image>().color = interactable ? BtnNormal : new Color(0.05f, 0.055f, 0.06f, 0.9f);
            var outl = go.GetComponent<Outline>();
            outl.effectColor = new Color(0.24f, 0.23f, 0.19f, 0.7f);
            outl.effectDistance = new Vector2(1f, -1f);

            var btn = go.GetComponent<Button>();
            btn.interactable = interactable;
            if (interactable && onClick != null) btn.onClick.AddListener(() => onClick());

            CreateText(go.transform, label, 12f, new Vector2(0.05f, 0f), new Vector2(0.95f, 1f),
                TextAlignmentOptions.MidlineLeft, interactable ? TextBeige : TextDim);
        }

        private void BuildExitDropdown(Transform mainRoot)
        {
            _exitConfirmPopup = CreatePanel("ExitConfirmDropdown", mainRoot,
                new Vector2(0.905f, 0.902f), new Vector2(0.996f, 0.952f),
                new Color(0.06f, 0.065f, 0.07f, 0.99f), BorderOlive);

            CreateButton(_exitConfirmPopup.transform, Loc.Eft("Yes"), new Vector2(0.04f, 0.12f), new Vector2(0.48f, 0.88f),
                new Color(0.34f, 0.12f, 0.11f, 1f), TextBeige, async () =>
                {
                    FastMenuPlugin.Log.LogInfo("Exiting game via M&IT.");
                    try
                    {
                        var session = _menuOp != null
                            ? AccessTools.Field(typeof(MainMenuShowOperation), "iEftSession")?.GetValue(_menuOp) as IEftSession
                            : CustomDragState.EftSession;
                        if (session != null) await session.FlushOperationQueue();
                    }
                    catch { }
                    Application.Quit();
                });

            CreateButton(_exitConfirmPopup.transform, Loc.Eft("No"), new Vector2(0.52f, 0.12f), new Vector2(0.96f, 0.88f),
                BtnNormal, TextBeige, () => _exitConfirmPopup.SetActive(false));

            _exitConfirmPopup.transform.SetAsLastSibling();
            _exitConfirmPopup.SetActive(false);
        }

        private void ToggleExitConfirm()
        {
            if (_exitConfirmPopup != null)
            {
                bool next = !_exitConfirmPopup.activeSelf;
                CloseAllDropdowns(_exitConfirmPopup);
                _exitConfirmPopup.SetActive(next);
                _exitConfirmPopup.transform.SetAsLastSibling();
            }
        }

        private void BuildStashHeader(Transform parent)
        {
            var header = CreateRect("StashHeader", parent, new Vector2(0.680f, 0.916f), new Vector2(0.996f, 0.950f), Color.clear);

            var searchBox = CreatePanel("StashSearchInput", header.transform,
                new Vector2(0f, 0.05f), new Vector2(0.24f, 0.95f),
                new Color(0.07f, 0.075f, 0.085f, 1f), BorderOlive);
            searchBox.SetActive(false);

            var input = searchBox.AddComponent<TMP_InputField>();
            var textArea = CreateRect("TextArea", searchBox.transform, Vector2.zero, Vector2.one, Color.clear);
            textArea.AddComponent<RectMask2D>();
            var areaRt = textArea.GetComponent<RectTransform>();
            areaRt.offsetMin = new Vector2(6f, 2f);
            areaRt.offsetMax = new Vector2(-6f, -2f);

            var ph = CreateText(textArea.transform, Loc.T("Поиск...", "Search..."), 12f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, TextDim);
            ph.raycastTarget = false;
            var txt = CreateText(textArea.transform, "", 12f, Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, TextBeige);
            txt.raycastTarget = false;

            input.targetGraphic = searchBox.GetComponent<Image>();
            input.textViewport = areaRt;
            input.placeholder = ph;
            input.textComponent = txt;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.richText = false;
            input.customCaretColor = true;
            input.caretColor = Color.white;
            input.caretWidth = 2;
            input.caretBlinkRate = 0.85f;
            input.selectionColor = new Color(0.28f, 0.55f, 0.90f, 0.50f);
            searchBox.SetActive(true);
            input.onValueChanged.AddListener(val =>
            {
                _customStash?.SetSearchQuery(val);
            });

            CreateButton(header.transform, Loc.T("СОРТ", "SORT"), new Vector2(0.25f, 0.05f), new Vector2(0.34f, 0.95f),
                BtnNormal, TextBeige, () => _customStash?.SortStash());

            var moneyBox = CreatePanel("MoneyBar", header.transform,
                new Vector2(0.35f, 0.05f), new Vector2(1f, 0.95f),
                new Color(0.045f, 0.05f, 0.055f, 1f), BorderOlive);

            _moneyText = CreateText(moneyBox.transform, "₽ 0   € 0   $ 0", 14f,
                new Vector2(0.04f, 0f), new Vector2(0.96f, 1f),
                TextAlignmentOptions.MidlineRight, TextBeige);
        }

        private void BuildQuickSlotsBar(Transform parent)
        {
            _quickSlotsBarGo = CreatePanel("QuickSlotsBar", parent,
                new Vector2(0.680f, 0.008f), new Vector2(0.996f, 0.074f),
                PanelDark, BorderOlive);
        }

        #region UI Primitives
        private static GameObject CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color color) =>
            FastMenuWidgets.CreateRect(name, parent, anchorMin, anchorMax, color);

        private static GameObject CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color bgColor, Color borderColor) =>
            FastMenuWidgets.CreatePanel(name, parent, anchorMin, anchorMax, bgColor, borderColor);

        private static GameObject CreateHorizontalRow(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            return go;
        }

        private TextMeshProUGUI CreateText(Transform parent, string text, float fontSize, Vector2 anchorMin, Vector2 anchorMax, TextAlignmentOptions align, Color color) =>
            FastMenuWidgets.CreateText(parent, _tarkovFont, text, fontSize, anchorMin, anchorMax, align, color);

        private Button CreateNavButton(Transform parent, string label, float width, Color bgColor, Color textColor, Action? onClick)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            var img = go.GetComponent<Image>();
            img.color = bgColor;

            var outl = go.GetComponent<Outline>();
            outl.effectColor = BorderOlive;
            outl.effectDistance = new Vector2(1f, -1f);

            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width * 0.8f;
            le.preferredHeight = 32f;

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.25f, 1.22f, 1.15f, 1f);
            colors.pressedColor = new Color(0.80f, 0.78f, 0.72f, 1f);
            btn.colors = colors;
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            CreateText(go.transform, label, 12.5f, new Vector2(0.03f, 0f), new Vector2(0.97f, 1f), TextAlignmentOptions.Center, textColor);
            return btn;
        }

        private Button CreateButton(Transform parent, string label, Vector2 anchorMin, Vector2 anchorMax, Color bgColor, Color textColor, Action? onClick)
        {
            var go = CreatePanel("Btn_" + label, parent, anchorMin, anchorMax, bgColor, BorderOlive);
            var btn = go.AddComponent<Button>();
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            CreateText(go.transform, label, 13f, Vector2.zero, Vector2.one, TextAlignmentOptions.Center, textColor);
            return btn;
        }
        #endregion
    }
}
