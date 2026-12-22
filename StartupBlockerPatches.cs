using System;
using System.Threading.Tasks;
using EFT;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    // 1. Capture a random Tarkov loading sprite from SplashScreenPanel and disable BSG's splash screen immediately
    [HarmonyPatch(typeof(SplashScreenPanel))]
    internal static class SplashScreenBlockerPatch
    {
        private static SplashScreenPanel? _vanillaSplashPanel;

        public static void RestoreVanillaSplash()
        {
            try
            {
                if (_vanillaSplashPanel != null && _vanillaSplashPanel.gameObject != null)
                {
                    _vanillaSplashPanel.gameObject.SetActive(true);
                }
            }
            catch { }
        }

        [HarmonyPatch(nameof(SplashScreenPanel.Awake))]
        [HarmonyPostfix]
        private static void AwakePostfix(SplashScreenPanel __instance)
        {
            if (!FastMenuPlugin.IsMenuActive) return;

            try
            {
                _vanillaSplashPanel = __instance;
                var picked = FastMenuUI.GetCustomBootSprite();

                __instance.StopAllCoroutines();
                __instance.gameObject.SetActive(false);
                if (Camera.main != null) Camera.main.backgroundColor = Color.black;

                FastMenuUI.SetLoadingSprites(picked != null ? new[] { picked } : null);
                FastMenuUI.SetBootSplashSprite(picked);
                if (FastMenuPlugin.ChosenUseMod == true)
                {
                    FastMenuUI.ShowLoadingScreen(picked, "Инициализация M&IT...", 0.15f);
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"SplashScreenBlockerPatch error: {ex.Message}");
            }
        }
    }

    // 2. Block heavy 3D EnvironmentUI scenes and remove top glow / glare
    [HarmonyPatch(typeof(EnvironmentUI))]
    internal static class EnvironmentUIBlockerPatch
    {
        [HarmonyPatch(nameof(EnvironmentUI.Awake))]
        [HarmonyPostfix]
        private static void AwakePostfix(EnvironmentUI __instance)
        {
            ClearEnvironment(__instance);
        }

        [HarmonyPatch(nameof(EnvironmentUI.SwitchGlows))]
        [HarmonyPrefix]
        private static bool SwitchGlowsPrefix(EnvironmentUI __instance)
        {
            if (!FastMenuPlugin.IsMenuActive || FastMenuUI.IsInFirstPersonHideout) return true;
            ClearEnvironment(__instance);
            return false;
        }

        [HarmonyPatch(nameof(EnvironmentUI.ScheduleEnvironmentLoading))]
        [HarmonyPrefix]
        private static bool ScheduleEnvironmentLoadingPrefix(ref Task __result)
        {
            if (!FastMenuPlugin.IsMenuActive || FastMenuUI.IsInFirstPersonHideout) return true;
            __result = Task.CompletedTask;
            return false;
        }

        [HarmonyPatch(nameof(EnvironmentUI.SetEnvironmentAsync))]
        [HarmonyPrefix]
        private static bool SetEnvironmentAsyncPrefix(EnvironmentUI __instance, ref Task __result)
        {
            if (!FastMenuPlugin.IsMenuActive || FastMenuUI.IsInFirstPersonHideout) return true;
            ClearEnvironment(__instance);
            __result = Task.CompletedTask;
            return false;
        }

        [HarmonyPatch(nameof(EnvironmentUI.RefreshEnvironmentAsync))]
        [HarmonyPrefix]
        private static bool RefreshEnvironmentAsyncPrefix(EnvironmentUI __instance, ref Task __result)
        {
            if (!FastMenuPlugin.IsMenuActive || FastMenuUI.IsInFirstPersonHideout) return true;
            ClearEnvironment(__instance);
            __result = Task.CompletedTask;
            return false;
        }

        private static void ClearEnvironment(EnvironmentUI env)
        {
            if (!FastMenuPlugin.IsMenuActive) return;
            try
            {
                (AccessTools.Field(typeof(EnvironmentUI), "_topGlowRegularImage")?.GetValue(env) as Image)?.gameObject.SetActive(false);
                (AccessTools.Field(typeof(EnvironmentUI), "_topGlowPveImage")?.GetValue(env) as Image)?.gameObject.SetActive(false);
                (AccessTools.Field(typeof(EnvironmentUI), "_commonContainer")?.GetValue(env) as GameObject)?.SetActive(false);
                (AccessTools.Field(typeof(EnvironmentUI), "_environmentShading")?.GetValue(env) as Component)?.gameObject.SetActive(false);

                var cam = AccessTools.Field(typeof(EnvironmentUI), "_alignmentCamera")?.GetValue(env) as Camera;
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Color.black;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"ClearEnvironment error: {ex.Message}");
            }
        }
    }

    // 3. Hide PreloaderUI bottom-right spinners and track boot stages on our progress bar
    [HarmonyPatch(typeof(TarkovApplication))]
    internal static class TarkovApplicationBootProgressPatch
    {
        private static bool _bootChoiceDone;

        [HarmonyPatch(nameof(TarkovApplication.LoadLoginScenes))]
        [HarmonyPrefix]
        private static bool LoadLoginScenesPrefix(TarkovApplication __instance, ref Task __result)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            if (!_bootChoiceDone)
            {
                __result = WaitForChoiceThenLoadLoginScenes(__instance);
                return false;
            }
            HideVanillaLoaders();
            FastMenuUI.UpdateLoadingProgress(Loc.T("Загрузка сцен...", "Loading scenes..."), 0.25f);
            return true;
        }

        private static async Task WaitForChoiceThenLoadLoginScenes(TarkovApplication app)
        {
            bool useMod = await FastMenuUI.WaitForBootModeChoiceAsync();
            _bootChoiceDone = true;
            if (!useMod)
            {
                FastMenuPlugin.DisableForVanilla();
                SplashScreenBlockerPatch.RestoreVanillaSplash();
            }
            else
            {
                HideVanillaLoaders();
                FastMenuUI.UpdateLoadingProgress(Loc.T("Загрузка сцен...", "Loading scenes..."), 0.25f);
            }
            await app.LoadLoginScenes();
        }

        [HarmonyPatch(nameof(TarkovApplication.PrepareGame))]
        [HarmonyPrefix]
        private static void PrepareGamePrefix()
        {
            if (!FastMenuPlugin.IsMenuActive) return;
            HideVanillaLoaders();
            FastMenuUI.UpdateLoadingProgress(Loc.T("Загрузка конфигурации...", "Loading configuration..."), 0.45f);
        }

        [HarmonyPatch(nameof(TarkovApplication.PrepareData))]
        [HarmonyPrefix]
        private static void PrepareDataPrefix()
        {
            if (!FastMenuPlugin.IsMenuActive) return;
            HideVanillaLoaders();
            FastMenuUI.UpdateLoadingProgress(Loc.T("Загрузка профиля...", "Loading profile..."), 0.65f);
        }

        [HarmonyPatch(nameof(TarkovApplication.LoadHandbook))]
        [HarmonyPrefix]
        private static void LoadHandbookPrefix()
        {
            if (!FastMenuPlugin.IsMenuActive) return;
            FastMenuUI.UpdateLoadingProgress(Loc.T("Загрузка справочника...", "Loading handbook..."), 0.78f);
        }

        [HarmonyPatch(nameof(TarkovApplication.LoadLocations))]
        [HarmonyPrefix]
        private static void LoadLocationsPrefix()
        {
            if (!FastMenuPlugin.IsMenuActive) return;
            FastMenuUI.UpdateLoadingProgress(Loc.T("Загрузка локаций...", "Loading locations..."), 0.88f);
        }

        [HarmonyPatch(nameof(TarkovApplication.MainMenuLoad))]
        [HarmonyPrefix]
        private static void MainMenuLoadPrefix()
        {
            if (!FastMenuPlugin.IsMenuActive) return;
            HideVanillaLoaders();
            FastMenuUI.UpdateLoadingProgress(Loc.T("Подготовка M&IT...", "Preparing M&IT..."), 0.94f);
        }

        private static void HideVanillaLoaders()
        {
            if (!PreloaderUI.Instantiated) return;
            var loader = AccessTools.Field(typeof(PreloaderUI), "_loader")?.GetValue(PreloaderUI.Instance) as GameObject;
            if (loader != null) loader.SetActive(false);

            var bottomBg = AccessTools.Field(typeof(PreloaderUI), "_bottomPanelBackground")?.GetValue(PreloaderUI.Instance) as GameObject;
            if (bottomBg != null) bottomBg.SetActive(false);

            foreach (var spinner in PreloaderUI.Instance.GetComponentsInChildren<ProgressSpinner>(true))
            {
                spinner.gameObject.SetActive(false);
            }
        }
    }

    // 3b. Permanently block PreloaderUI.SetLoaderStatus and ProgressSpinner.Show so the spinning circle never appears
    [HarmonyPatch(typeof(PreloaderUI))]
    internal static class PreloaderLoaderBlockerPatch
    {
        [HarmonyPatch(nameof(PreloaderUI.SetLoaderStatus))]
        [HarmonyPrefix]
        private static bool SetLoaderStatusPrefix()
        {
            return !FastMenuPlugin.IsMenuActive;
        }
    }

    [HarmonyPatch(typeof(ProgressSpinner))]
    internal static class ProgressSpinnerBlockerPatch
    {
        [HarmonyPatch(nameof(ProgressSpinner.Show))]
        [HarmonyPrefix]
        private static bool ShowPrefix(ProgressSpinner __instance)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            __instance.gameObject.SetActive(false);
            return false;
        }
    }

    // 4. Completely block vanilla MenuScreen from loading and show our lightweight FastMenuUI instead
    [HarmonyPatch(typeof(MainMenuShowOperation))]
    internal static class MainMenuBlockerPatch
    {
        [HarmonyPatch(nameof(MainMenuShowOperation.ShowMenuScreen))]
        [HarmonyPrefix]
        private static bool ShowMenuScreenPrefix(MainMenuShowOperation __instance, ref Task<bool> __result)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;

            try
            {
                if (PreloaderUI.Instantiated && PreloaderUI.Instance.MenuTaskBar != null)
                {
                    PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
                }

                FastMenuUI.UpdateLoadingProgress(Loc.Eft("Arena/Armory/LevelReward/unlockedState"), 1f);
                FastMenuUI.ShowMainShell(__instance);

                __result = Task.FromResult(true);
                return false;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"FastMenu ShowMenuScreenPrefix error: {ex}");
                return true;
            }
        }

        [HarmonyPatch(nameof(MainMenuShowOperation.TryOpenMainMenu))]
        [HarmonyPrefix]
        private static bool TryOpenMainMenuPrefix(MainMenuShowOperation __instance, ref Task __result)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;

            FastMenuUI.ShowMainShell(__instance);
            __result = Task.CompletedTask;
            return false;
        }

        [HarmonyPatch(nameof(MainMenuShowOperation.Unsubscribe))]
        [HarmonyFinalizer]
        private static Exception? UnsubscribeFinalizer(Exception? __exception)
        {
            if (__exception != null && FastMenuPlugin.IsMenuActive)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] Suppressed MainMenuShowOperation.Unsubscribe exception: {__exception.Message}");
                return null;
            }
            return __exception;
        }
    }

    // 4b. First-person Hideout mode ("ВОЙТИ В УБЕЖИЩЕ"): hide all Hideout UI/icons and restrict interactions strictly to Shooting Range & Gym
    [HarmonyPatch]
    internal static class FirstPersonHideoutRestrictionPatch
    {
        private static bool IsAllowedHideoutArea(EFT.Hideout.HideoutArea? area)
        {
            if (area?.Data?.Template == null) return false;
            var t = area.Data.Template.Type;
            return t == EAreaType.ShootingRange || t == EAreaType.Gym;
        }

        internal static bool IsAreaBuilt(EFT.Hideout.HideoutArea? area) =>
            area?.Data != null && area.Data.CurrentLevel > 0;

        [HarmonyPatch(typeof(EFT.Hideout.HideoutController), nameof(EFT.Hideout.HideoutController.HideoutAwake))]
        [HarmonyPrefix]
        private static void HideoutAwakePrefix()
        {
            if (FastMenuPlugin.IsMenuActive && FastMenuUI.IsInFirstPersonHideout)
                FastMenuUI.UpdateLoadingProgress(Loc.T("Загрузка комнат убежища...", "Loading hideout areas..."), 0.65f);
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutController), nameof(EFT.Hideout.HideoutController.InitHideoutAreas))]
        [HarmonyPostfix]
        private static void InitHideoutAreasPostfix()
        {
            if (FastMenuPlugin.IsMenuActive && FastMenuUI.IsInFirstPersonHideout)
                FastMenuUI.UpdateLoadingProgress(Loc.T("Подготовка персонажа...", "Preparing character..."), 0.88f);
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutScreenRear), nameof(EFT.Hideout.HideoutScreenRear.Show),
            typeof(EFT.Hideout.AreaData[]), typeof(EFT.HideoutPlayerOwner), typeof(IEftSession), typeof(bool), typeof(bool), typeof(string))]
        [HarmonyPrefix]
        private static void HideoutRearShowPrefix(ref bool firstPerson)
        {
            if (FastMenuPlugin.IsMenuActive && FastMenuUI.IsInFirstPersonHideout)
            {
                firstPerson = true;
                FastMenuUI.UpdateLoadingProgress(Loc.T("Вход в убежище...", "Entering hideout..."), 0.95f);
            }
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutScreenRear), nameof(EFT.Hideout.HideoutScreenRear.Show),
            typeof(EFT.Hideout.AreaData[]), typeof(EFT.HideoutPlayerOwner), typeof(IEftSession), typeof(bool), typeof(bool), typeof(string))]
        [HarmonyPostfix]
        private static void HideoutRearShowPostfix(EFT.Hideout.HideoutScreenRear __instance, EFT.HideoutPlayerOwner playerOwner, Task __result)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return;
            _ = EnforceFirstPersonHideoutAsync(__instance, playerOwner, __result);
        }

        private static async Task EnforceFirstPersonHideoutAsync(EFT.Hideout.HideoutScreenRear rear, EFT.HideoutPlayerOwner? playerOwner, Task? showTask)
        {
            try
            {
                if (showTask != null) await showTask;
                await Task.Delay(50);
                if (!FastMenuUI.IsInFirstPersonHideout || rear == null) return;

                if (PreloaderUI.Instantiated && PreloaderUI.Instance.MenuTaskBar != null)
                    PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);

                var overlay = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_hideoutScreenOverlay")?.GetValue(rear) as EFT.Hideout.HideoutScreenOverlay;
                if (overlay != null)
                {
                    if (overlay.CanvasGroup != null)
                    {
                        overlay.CanvasGroup.alpha = 0f;
                        overlay.CanvasGroup.interactable = false;
                        overlay.CanvasGroup.blocksRaycasts = false;
                    }
                    foreach (var fn in new[] { "_areasPanel", "_areaScreenContainer", "_enterHideoutButtonSpawner", "_returnToMenuButtonSpawner", "_customizationButton", "_generatorButton", "_changeLightButton" })
                    {
                        var comp = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenOverlay), fn)?.GetValue(overlay);
                        if (comp is Component c && c.gameObject != null) c.gameObject.SetActive(false);
                        else if (comp is GameObject go) go.SetActive(false);
                    }
                }

                var iconsTr = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_areaIconsContainer")?.GetValue(rear) as Transform;
                if (iconsTr != null) iconsTr.gameObject.SetActive(false);
                rear.SetAreaIconsVisible(false);

                var hud = rear.GetComponent<FirstPersonHideoutHUD>() ?? rear.gameObject.AddComponent<FirstPersonHideoutHUD>();
                hud.Bind(rear, playerOwner);

                if (playerOwner?.Player != null)
                {
                    FastMenuUI.Sync3DHideoutAreaStashes();
                    CustomHideoutView.ApplySavedLightingToHideoutController(CustomDragState.EftSession?.Profile?.Id);
                    FastMenuUI.TeleportPlayerNearHideoutArea(playerOwner, FastMenuUI.TargetFirstPersonArea);
                }

                FastMenuUI.UpdateLoadingProgress(Loc.Eft("Arena/Armory/LevelReward/unlockedState"), 1f);
                FastMenuUI.HideLoadingScreenOnly();
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            catch (Exception ex)
            {
                FastMenuUI.HideLoadingScreenOnly();
                FastMenuPlugin.Log.LogWarning($"[FastMenu] EnforceFirstPersonHideoutAsync: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutScreenRear), nameof(EFT.Hideout.HideoutScreenRear.SetPointOfView))]
        [HarmonyPrefix]
        private static void SetPointOfViewPrefix(EFT.Hideout.HideoutScreenRear __instance, ref bool firstPerson)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return;
            var qte = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_hideoutAreaQTEScreen")?.GetValue(__instance) as Component;
            if (qte != null && qte.gameObject.activeInHierarchy) return;
            var owner = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_playerOwner")?.GetValue(__instance) as EFT.HideoutPlayerOwner;
            if (owner != null && owner.InShootingRange) return;
            firstPerson = true;
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutScreenRear), nameof(EFT.Hideout.HideoutScreenRear.SetAreaIconsVisible))]
        [HarmonyPrefix]
        private static void SetAreaIconsVisiblePrefix(EFT.Hideout.HideoutScreenRear __instance, ref bool visible)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return;
            visible = false;
            var iconsTr = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_areaIconsContainer")?.GetValue(__instance) as Transform;
            if (iconsTr != null && iconsTr.gameObject.activeSelf) iconsTr.gameObject.SetActive(false);
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutScreenRear), "DestroyFakePlayerCollider")]
        [HarmonyFinalizer]
        private static Exception? DestroyFakePlayerColliderFinalizer(Exception? __exception)
        {
            if (__exception != null)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] Suppressed DestroyFakePlayerCollider exception: {__exception.Message}");
                return null;
            }
            return null;
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), nameof(EFT.HideoutPlayerOwner.SelectArea))]
        [HarmonyPrefix]
        private static bool SelectAreaPrefix()
        {
            return !(FastMenuPlugin.IsMenuActive && FastMenuUI.IsInFirstPersonHideout);
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), nameof(EFT.HideoutPlayerOwner.ShowAreaItemsTransferScreen))]
        [HarmonyPrefix]
        private static bool ShowAreaItemsTransferScreenPrefix()
        {
            return !(FastMenuPlugin.IsMenuActive && FastMenuUI.IsInFirstPersonHideout);
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), "TranslateInventoryScreenInput")]
        [HarmonyPrefix]
        private static bool TranslateInventoryScreenInputPrefix(ref bool __result)
        {
            if (FastMenuPlugin.IsMenuActive && FastMenuUI.IsInFirstPersonHideout)
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), nameof(EFT.HideoutPlayerOwner.HideoutAreaInteraction))]
        [HarmonyPrefix]
        private static bool HideoutAreaInteractionPrefix(EFT.Hideout.HideoutArea area, bool inSight)
        {
            if (FastMenuPlugin.IsMenuActive && FastMenuUI.IsInFirstPersonHideout && inSight)
            {
                if (!IsAreaBuilt(area))
                {
                    FirstPersonHideoutHUD.SetTargetArea(null);
                    return false;
                }
                if (!IsAllowedHideoutArea(area))
                {
                    FirstPersonHideoutHUD.SetTargetArea(area);
                    return false;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), nameof(EFT.HideoutPlayerOwner.HideoutAreaInteraction))]
        [HarmonyPrefix]
        private static void HideoutAreaInteractionPrefix(EFT.Hideout.HideoutArea area, ref bool inSight)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return;
            if (inSight && area?.Data?.Template?.Type == EAreaType.Gym)
            {
                var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
                if (hc != null && hc.HasSevereMusclePainEffect())
                {
                    FirstPersonHideoutHUD.SetTargetArea(area);
                    inSight = false;
                }
            }
        }

        private static bool HasSevereMusclePain(EFT.HideoutPlayerOwner? owner)
        {
            var hc1 = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
            if (hc1 != null && hc1.HasSevereMusclePainEffect()) return true;
            var hc2 = owner?.Player?.HealthController as EFT.HealthSystem.OfflineHealthController;
            return hc2 != null && hc2.HasSevereMusclePainEffect();
        }

        private static bool IsGymInteractive(EFT.HideoutPlayerOwner? owner, object? interactive = null)
        {
            if (owner?.HideoutArea?.Data?.Template?.Type == EAreaType.Gym) return true;
            if (FirstPersonHideoutHUD.IsTargetingGym()) return true;
            if (interactive is EFT.Hideout.HideoutArea ha && ha.Data?.Template?.Type == EAreaType.Gym) return true;
            if (interactive is EFT.Hideout.IHideoutAreaWrapper haw && haw.Area?.Data?.Template?.Type == EAreaType.Gym) return true;
            var io = owner?.Player?.InteractableObject;
            if (io is EFT.Hideout.IHideoutAreaWrapper haw2 && haw2.Area?.Data?.Template?.Type == EAreaType.Gym) return true;
            return false;
        }

        [HarmonyPatch(typeof(EFT.InteractionContextHelper), nameof(EFT.InteractionContextHelper.GetAvailableHideoutActions))]
        [HarmonyPostfix]
        private static void GetAvailableHideoutActionsPostfix(EFT.HideoutPlayerOwner owner, EFT.IInteractive interactive, EFT.UI.AvailableInteractionState __result)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout || __result == null) return;
            if (IsGymInteractive(owner, interactive) && HasSevereMusclePain(owner))
            {
                __result.Actions?.Clear();
            }
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), nameof(EFT.HideoutPlayerOwner.HideoutAreaInteraction))]
        [HarmonyPostfix]
        private static void HideoutAreaInteractionPostfix(EFT.Hideout.HideoutArea area, bool inSight)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return;
            if (!inSight && area?.Data?.Template?.Type == EAreaType.Gym)
            {
                var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
                if (hc != null && hc.HasSevereMusclePainEffect())
                    return;
            }
            FirstPersonHideoutHUD.SetTargetArea(inSight && IsAreaBuilt(area) ? area : null);
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), nameof(EFT.HideoutPlayerOwner.SelectSpecialAreaAction))]
        [HarmonyPrefix]
        private static bool SelectSpecialAreaActionPrefix(EFT.HideoutPlayerOwner __instance, EFT.Hideout.HideoutArea area)
        {
            if (FastMenuPlugin.IsMenuActive && FastMenuUI.IsInFirstPersonHideout)
            {
                if (!IsAllowedHideoutArea(area)) return false;
                if (area?.Data?.Template?.Type == EAreaType.Gym)
                {
                    var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
                    if (hc != null && hc.HasSevereMusclePainEffect())
                    {
                        FastMenuUI.ShowBottomRightToast("Нельзя тренироваться: усталость мышц!");
                        return false;
                    }
                    var rear = UnityEngine.Object.FindObjectOfType<EFT.Hideout.HideoutScreenRear>();
                    var qte = rear != null
                        ? AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_hideoutAreaQTEScreen")?.GetValue(rear) as EFT.Hideout.HideoutAreaQTEOverlay
                        : null;
                    if (qte != null && rear != null && area.Data != null)
                    {
                        if (rear.HideoutCameraController != null)
                        {
                            rear.HideoutCameraController.SetActiveState(true);
                            rear.HideoutCameraController.AreaSelected = true;
                        }
                        rear.SetPointOfView(false);
                        __instance.SetPointOfView(false);
                        if (__instance.Player != null)
                            __instance.Player.PointOfView = EFT.EPointOfView.ThirdPerson;
                        __instance.HideSkinsForGym(true);
                        var specCam = AccessTools.Property(area.GetType(), "SpecialActionCamera")?.GetValue(area);
                        if (specCam != null)
                        {
                            if (specCam is Component scComp) scComp.gameObject.SetActive(true);
                            AccessTools.Property(specCam.GetType(), "Priority")?.SetValue(specCam, 100);
                            rear.HideoutCameraController?.SetCameraPosition(specCam);
                        }
                        qte.Show(__instance, area.Data, rear);
                        _ = qte.SpecialAreaActionSelected(area.Data, false);
                        return false;
                    }
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutAreaQTEOverlay), nameof(EFT.Hideout.HideoutAreaQTEOverlay.Close))]
        [HarmonyPostfix]
        private static void HideoutQteClosePostfix()
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return;
            var rear = UnityEngine.Object.FindObjectOfType<EFT.Hideout.HideoutScreenRear>();
            if (rear != null)
            {
                var owner = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_playerOwner")?.GetValue(rear) as EFT.HideoutPlayerOwner;
                foreach (var a in UnityEngine.Object.FindObjectsOfType<EFT.Hideout.HideoutArea>())
                {
                    if (a != null && a.Data?.Template?.Type == EAreaType.Gym)
                    {
                        var specCam = AccessTools.Property(a.GetType(), "SpecialActionCamera")?.GetValue(a);
                        if (specCam != null)
                            AccessTools.Property(specCam.GetType(), "Priority")?.SetValue(specCam, 0);
                    }
                }
                if (rear.HideoutCameraController != null)
                {
                    rear.HideoutCameraController.AreaSelected = false;
                    rear.HideoutCameraController.SetActiveState(false);
                }
                owner?.HideSkinsForGym(false);
                rear.SetPointOfView(true);
                owner?.SetPointOfView(true);
                if (owner?.Player != null)
                    owner.Player.PointOfView = EFT.EPointOfView.FirstPerson;
            }
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), nameof(EFT.HideoutPlayerOwner.EnterShootingRange))]
        [HarmonyPostfix]
        private static void EnterShootingRangePostfix(EFT.HideoutPlayerOwner __instance)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return;
            if (__instance?.Player != null)
                __instance.Player.PointOfView = EFT.EPointOfView.FirstPerson;
            if (PreloaderUI.Instantiated && PreloaderUI.Instance?.MenuTaskBar != null)
                PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
            if (CommonUI.Instantiated && CommonUI.Instance?.HideoutScreenOverlay != null)
                CommonUI.Instance.HideoutScreenOverlay.gameObject.SetActive(false);
            FastMenuUI.SetSptBottomBarVisible(false);
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutAreaQTEOverlay), nameof(EFT.Hideout.HideoutAreaQTEOverlay.Show))]
        [HarmonyPrefix]
        private static bool QteShowPrefix(EFT.Hideout.AreaData areaData)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return true;
            if (areaData?.Template?.Type == EAreaType.Gym)
            {
                var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
                if (hc != null && hc.HasSevereMusclePainEffect())
                {
                    FastMenuUI.ShowBottomRightToast("Нельзя тренироваться: усталость мышц!");
                    return false;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutAreaQTEOverlay), nameof(EFT.Hideout.HideoutAreaQTEOverlay.SpecialAreaActionSelected))]
        [HarmonyPrefix]
        private static bool QteSpecialActionPrefix(EFT.Hideout.AreaData data)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return true;
            if (data?.Template?.Type == EAreaType.Gym)
            {
                var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
                if (hc != null && hc.HasSevereMusclePainEffect())
                    return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(EFT.HideoutPlayerOwner), nameof(EFT.HideoutPlayerOwner.TranslateCommand))]
        [HarmonyPrefix]
        private static bool PlayerOwnerTranslateCommandPrefix(EFT.HideoutPlayerOwner __instance, EFT.InputSystem.ECommand command, ref EFT.InputSystem.InputNode.ETranslateResult __result)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return true;
            if (command == EFT.InputSystem.ECommand.BeginInteracting &&
                IsGymInteractive(__instance) && HasSevereMusclePain(__instance))
            {
                FastMenuUI.ShowBottomRightToast("Нельзя тренироваться: усталость мышц!");
                __result = EFT.InputSystem.InputNode.ETranslateResult.BlockAll;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(EFT.Hideout.HideoutScreenRear), "TranslateCommand")]
        [HarmonyPrefix]
        private static bool RearTranslateCommandPrefix(EFT.Hideout.HideoutScreenRear __instance, EFT.InputSystem.ECommand command, ref EFT.InputSystem.InputNode.ETranslateResult __result)
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuUI.IsInFirstPersonHideout) return true;
            if (command == EFT.InputSystem.ECommand.Escape)
            {
                var owner = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_playerOwner")?.GetValue(__instance) as EFT.HideoutPlayerOwner;
                if (owner != null && owner.InShootingRange)
                {
                    _ = owner.ExitShootingRange();
                    FastMenuUI.ExitFirstPersonHideoutAsync();
                    __result = EFT.InputSystem.InputNode.ETranslateResult.BlockAll;
                    return false;
                }
                var qte = AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_hideoutAreaQTEScreen")?.GetValue(__instance) as Component;
                if (qte != null && qte.gameObject.activeInHierarchy)
                    return true;

                FastMenuUI.ExitFirstPersonHideoutAsync();
                __result = EFT.InputSystem.InputNode.ETranslateResult.BlockAll;
                return false;
            }
            return true;
        }
    }

    internal class FirstPersonHideoutHUD : MonoBehaviour
    {
        private static EFT.Hideout.HideoutArea? _targetArea;
        private EFT.Hideout.HideoutScreenRear? _rear;
        private EFT.HideoutPlayerOwner? _owner;
        private GameObject? _canvasGo;
        private RectTransform? _panelRt;
        private TMPro.TextMeshProUGUI? _titleTxt;
        private TMPro.TextMeshProUGUI? _actionsTxt;
        private TMPro.TextMeshProUGUI? _hintTxt;
        private int _selectedIndex;

        public static void SetTargetArea(EFT.Hideout.HideoutArea? area) => _targetArea = area;
        public static bool IsTargetingGym() => _targetArea?.Data?.Template?.Type == EAreaType.Gym;

        public void Bind(EFT.Hideout.HideoutScreenRear rear, EFT.HideoutPlayerOwner? owner)
        {
            _rear = rear;
            _owner = owner;
            BuildUI();
        }

        public void SetVisible(bool visible)
        {
            if (_canvasGo != null && _canvasGo.activeSelf != visible)
                _canvasGo.SetActive(visible);
        }

        private void OnDestroy()
        {
            _targetArea = null;
            if (_canvasGo != null) Destroy(_canvasGo);
        }

        private void BuildUI()
        {
            if (_canvasGo != null) return;
            _canvasGo = new GameObject("FastMenu_FpHideoutHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = _canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = _canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var panel = FastMenuWidgets.CreatePanel("InteractionBox", _canvasGo.transform,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Color(0.05f, 0.055f, 0.06f, 0.90f), FastMenuWidgets.BorderOlive);
            _panelRt = panel.GetComponent<RectTransform>();
            _panelRt.pivot = new Vector2(0.5f, 0f);
            _panelRt.anchoredPosition = new Vector2(0f, 88f);
            _panelRt.sizeDelta = new Vector2(360f, 92f);

            _titleTxt = FastMenuWidgets.CreateText(panel.transform, null, "", 13f,
                new Vector2(0.04f, 0.64f), new Vector2(0.96f, 0.95f),
                TMPro.TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
            _actionsTxt = FastMenuWidgets.CreateText(panel.transform, null, "", 13f,
                new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.64f),
                TMPro.TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);

            var hintGo = FastMenuWidgets.CreatePanel("HintBox", _canvasGo.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Color(0.05f, 0.055f, 0.06f, 0.78f), FastMenuWidgets.BorderOlive);
            var hrt = hintGo.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(1f, 1f);
            hrt.anchoredPosition = new Vector2(-18f, -18f);
            hrt.sizeDelta = new Vector2(310f, 34f);
            _hintTxt = FastMenuWidgets.CreateText(hintGo.transform, null, "[ESC] Выйти в меню", 12f,
                new Vector2(0.04f, 0f), new Vector2(0.96f, 1f),
                TMPro.TextAlignmentOptions.Center, FastMenuWidgets.TextBeige);
        }

        private void Update()
        {
            if (_canvasGo != null && _canvasGo.activeSelf != FastMenuUI.IsInFirstPersonHideout)
                _canvasGo.SetActive(FastMenuUI.IsInFirstPersonHideout);

            if (!FastMenuUI.IsInFirstPersonHideout || _owner == null || _panelRt == null)
            {
                if (_panelRt != null) _panelRt.gameObject.SetActive(false);
                return;
            }

            if (_owner.InShootingRange)
            {
                _panelRt.gameObject.SetActive(false);
                if (_hintTxt != null) _hintTxt.text = "[ПКМ] Прицел  |  [R] Перезарядка  |  [ESC] Выйти из тира";
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    _ = _owner.ExitShootingRange();
                    FastMenuUI.ExitFirstPersonHideoutAsync();
                }
                return;
            }

            var qte = _rear != null
                ? AccessTools.Field(typeof(EFT.Hideout.HideoutScreenRear), "_hideoutAreaQTEScreen")?.GetValue(_rear) as Component
                : null;
            if (qte != null && qte.gameObject.activeInHierarchy)
            {
                _panelRt.gameObject.SetActive(false);
                if (_hintTxt != null) _hintTxt.text = "[ESC] Закончить тренировку";
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (qte is EFT.Hideout.HideoutAreaQTEOverlay qteOverlay)
                        qteOverlay.Close();
                    else
                        AccessTools.Method(qte.GetType(), "Close")?.Invoke(qte, null);
                }
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                FastMenuUI.ExitFirstPersonHideoutAsync();
                return;
            }

            if (_hintTxt != null) _hintTxt.text = "[ESC] Выйти в меню";

            var area = _targetArea ?? _owner.HideoutArea;
            if (area?.Data?.Template == null || !FirstPersonHideoutRestrictionPatch.IsAreaBuilt(area))
            {
                _panelRt.gameObject.SetActive(false);
                return;
            }

            if (area.Data.Template.Type != EAreaType.ShootingRange && area.Data.Template.Type != EAreaType.Gym)
            {
                _panelRt.gameObject.SetActive(true);
                if (_titleTxt != null) _titleTxt.text = CustomHideoutView.GetAreaNameRu(area.Data.Template.Type).ToUpperInvariant();
                if (_actionsTxt != null) _actionsTxt.text = $"<color=#E0C060>[F] ▶ {Loc.T("Открыть комнату", "Open Zone")}</color>";
                _panelRt.sizeDelta = new Vector2(360f, 78f);

                if (Input.GetKeyDown(KeyCode.F))
                    FastMenuUI.ExitFirstPersonHideoutAsync(area.Data.Template.Type);
                return;
            }

            var state = _owner.AvailableInteractionState?.Value;
            var actions = state?.Actions;
            if (actions == null || actions.Count == 0)
            {
                _panelRt.gameObject.SetActive(false);
                return;
            }

            if (_selectedIndex >= actions.Count) _selectedIndex = 0;
            float scroll = Input.mouseScrollDelta.y;
            if (scroll > 0.05f) _selectedIndex = (_selectedIndex - 1 + actions.Count) % actions.Count;
            else if (scroll < -0.05f) _selectedIndex = (_selectedIndex + 1) % actions.Count;

            _panelRt.gameObject.SetActive(true);
            string areaTitle = area.Data.Template.Type == EAreaType.ShootingRange ? "ТИР" : "СПОРТЗАЛ";
            bool gymSeverePain = false;
            if (area.Data.Template.Type == EAreaType.Gym)
            {
                var hc = CustomDragState.HealthController as EFT.HealthSystem.OfflineHealthController;
                gymSeverePain = hc != null && hc.HasSevereMusclePainEffect();
            }

            if (_titleTxt != null) _titleTxt.text = areaTitle;

            var lines = new System.Text.StringBuilder();
            if (gymSeverePain)
            {
                lines.AppendLine("<color=#E06050>УСТАЛОСТЬ МЫШЦ — тренировка недоступна</color>");
            }
            else
            {
                for (int i = 0; i < actions.Count; i++)
                {
                    var act = actions[i];
                    string label = !string.IsNullOrEmpty(act.Name) ? act.Name.Localized() : areaTitle;
                    if (i == _selectedIndex)
                        lines.AppendLine($"<color=#E0C060>[F] ▶ {label}</color>");
                    else
                        lines.AppendLine($"<color=#A09B8C>    {label}</color>");
                }
            }
            if (_actionsTxt != null) _actionsTxt.text = lines.ToString().TrimEnd();
            _panelRt.sizeDelta = new Vector2(360f, Math.Max(78f, 44f + (gymSeverePain ? 1 : actions.Count) * 24f));

            if (Input.GetKeyDown(KeyCode.F))
            {
                if (gymSeverePain)
                {
                    FastMenuUI.ShowBottomRightToast("Нельзя тренироваться: усталость мышц!");
                    return;
                }
                var chosen = actions[_selectedIndex];
                if (!chosen.Disabled && chosen.Action != null)
                {
                    chosen.Action.Invoke();
                }
                else if (area.Data.Template.Type == EAreaType.ShootingRange)
                {
                    _owner.EnterShootingRange();
                }
                else if (area.Data.Template.Type == EAreaType.Gym)
                {
                    _owner.SelectSpecialAreaAction(area);
                }
            }
        }
    }

    // 5. Skip post-raid vanilla screens (SessionResult / HealthTreatment) and return directly to FastMenuUI
    [HarmonyPatch(typeof(TarkovApplication))]
    internal static class PostRaidBlockerPatch
    {
        [HarmonyPatch(nameof(TarkovApplication.LocalGameMatching))]
        [HarmonyPrefix]
        private static void LocalGameMatchingPrefix(bool inTransition)
        {
            if (!FastMenuPlugin.IsMenuActive || !inTransition) return;
            FastMenuUI.ShowTransitLoadingScreen();
        }

        [HarmonyPatch("LocalGameCreate")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void TarkovAppLocalGameCreatePrefix()
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuPlugin.WorkWithProfileDuringLoading.Value) return;
            FastMenuUI.LockSectionsForFinalRaidSync();
            try { CustomDragState.EftSession?.FlushOperationQueue(); } catch { }
        }

        [HarmonyPatch(nameof(TarkovApplication.ShowSessionResult))]
        [HarmonyPrefix]
        private static bool ShowSessionResultPrefix(TarkovApplication __instance, string profileId, Profile savageProfile, JsonType.LocationSettings.Location location, ExitStatus exitStatus, TimeSpan exitTime, ref Task __result)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;

            try
            {
                InRaidInventoryHUD.CloseHUD();
                FastMenuUI.TrySyncFikaScavPostRaidProfile(__instance.Session ?? CustomDragState.EftSession, ref savageProfile, profileId);
                FastMenuUI.OnFikaPostRaidExit(exitStatus == ExitStatus.Transit);
                if (savageProfile != null && profileId == savageProfile.Id)
                {
                    CustomDragState.ActiveScavProfile = savageProfile;
                    bool survived = exitStatus == ExitStatus.Survived || exitStatus == ExitStatus.Runner;
                    CustomCharacterView.SetScavPostRaidLoot(survived);
                    double now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    if (savageProfile.Info != null && savageProfile.Info.SavageLockTime <= now)
                    {
                        savageProfile.Info.SavageLockTime = now + CustomCharacterView.GetScavCooldownSeconds(CustomDragState.EftSession);
                    }
                    if (savageProfile.Info != null)
                        CustomCharacterView.SaveScavLockTime(savageProfile.Info.SavageLockTime);
                }
                FastMenuUI.HideRaidLoadingScreen();
                CustomDragState.IsRaidLoadingLocked = false;
                InRaidTasksOverlay.Hide();
                InRaidQuickSlotsOverlay.Hide();
                var raidProf = (savageProfile != null && profileId == savageProfile.Id)
                    ? savageProfile
                    : (__instance.Session?.Profile ?? CustomDragState.EftSession?.Profile);
                FastMenuUI.RecordRaidResult(location, exitStatus, exitTime, raidProf);
                if (exitStatus == ExitStatus.Transit)
                    FastMenuUI.ShowTransitLoadingScreen();
                else if (FastMenuPlugin.WorkWithProfileDuringLoading.Value)
                    FastMenuUI.ShowPostRaidMainMenu();
                else
                    FastMenuUI.ShowPostRaidLoadingScreen();
                __result = ObserveComebackAsync(__instance.ComebackToMainMenu(), __instance, FastMenuUI.CurrentMenuOp);
                return false;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"PostRaidBlockerPatch error: {ex}");
                return true;
            }
        }

        private static async Task ObserveComebackAsync(Task comebackTask, TarkovApplication app, MainMenuShowOperation? oldOp)
        {
            try
            {
                FastMenuPlugin.Log.LogInfo("[FastMenu] ComebackToMainMenu started...");
                await comebackTask;
                FastMenuPlugin.Log.LogInfo("[FastMenu] ComebackToMainMenu completed.");
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] ComebackToMainMenu error: {ex}");
            }

            // PrepareGame() launches PrepareData() -> RunProfile() -> MainMenu() asynchronously;
            // wait for MainMenuBlockerPatch (or TarkovApplication._menuOperation) to receive the fresh post-raid MainMenuShowOperation.
            var menuOpField = AccessTools.Field(typeof(TarkovApplication), "_menuOperation");
            for (int i = 0; i < 300; i++)
            {
                if (!ReferenceEquals(FastMenuUI.CurrentMenuOp, oldOp) && FastMenuUI.CurrentMenuOp != null)
                    return;

                var candidateOp = menuOpField?.GetValue(app) as MainMenuShowOperation;
                if (candidateOp != null && !ReferenceEquals(candidateOp, oldOp))
                {
                    FastMenuPlugin.Log.LogInfo("[FastMenu] ObserveComebackAsync: binding fresh TarkovApplication._menuOperation.");
                    FastMenuUI.ShowMainShell(candidateOp);
                    return;
                }

                await Task.Delay(100);
            }

            FastMenuPlugin.Log.LogWarning("[FastMenu] ObserveComebackAsync timed out waiting for new MainMenuShowOperation; invoking MainMenu(null) fallback.");
            try
            {
                menuOpField?.SetValue(app, null);
                var mmTask = AccessTools.Method(typeof(TarkovApplication), "MainMenu")?.Invoke(app, new object?[] { null }) as Task;
                if (mmTask != null) await mmTask;
                var fallbackOp = menuOpField?.GetValue(app) as MainMenuShowOperation;
                if (fallbackOp != null && !ReferenceEquals(fallbackOp, oldOp))
                    FastMenuUI.ShowMainShell(fallbackOp);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"[FastMenu] ObserveComebackAsync MainMenu fallback error: {ex}");
            }
        }
    }

    // 6. Replace vanilla MatchmakerTimeHasCome raid loading UI with FastMenu's clean loading screen
    [HarmonyPatch(typeof(EFT.UI.Matchmaker.MatchmakerTimeHasCome))]
    internal static class RaidLoadingBlockerPatch
    {
        public static EFT.UI.Matchmaker.MatchmakerTimeHasCome? ActiveMatchmakerScreen;

        [HarmonyPatch(nameof(EFT.UI.Matchmaker.MatchmakerTimeHasCome.Show), typeof(EFT.UI.Matchmaker.MatchmakerTimeHasCome.TimeHasComeScreenController))]
        [HarmonyPostfix]
        private static void ShowPostfix(EFT.UI.Matchmaker.MatchmakerTimeHasCome __instance, EFT.UI.Matchmaker.MatchmakerTimeHasCome.TimeHasComeScreenController controller)
        {
            ActiveMatchmakerScreen = __instance;
            if (!FastMenuPlugin.IsMenuActive) return;
            try
            {
                var cg = __instance.GetComponent<CanvasGroup>() ?? __instance.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = 0f;
                cg.interactable = false;
                cg.blocksRaycasts = false;

                var names = new System.Collections.Generic.List<string>();
                var playersCtrl = AccessTools.Field(typeof(EFT.UI.Matchmaker.MatchmakerTimeHasCome), "matchmakerPlayersController_0")?.GetValue(__instance) as EFT.UI.Matchmaker.MatchmakerPlayersController;
                if (playersCtrl?.GroupPlayers != null)
                {
                    foreach (var gp in playersCtrl.GroupPlayers)
                    {
                        var nick = gp?.Info?.Nickname;
                        if (!string.IsNullOrEmpty(nick)) names.Add(nick);
                    }
                }
                FastMenuUI.ShowRaidLoadingScreen(names);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"RaidLoadingBlockerPatch Show error: {ex.Message}");
            }
        }

        [HarmonyPatch(nameof(EFT.UI.Matchmaker.MatchmakerTimeHasCome.ChangeStatus))]
        [HarmonyPostfix]
        private static void ChangeStatusPostfix(string status, float? progress)
        {
            if (!FastMenuPlugin.IsMenuActive) return;
            FastMenuUI.UpdateRaidLoadingProgress(status, progress);
        }

        [HarmonyPatch("OnDestroy")]
        [HarmonyPostfix]
        private static void OnDestroyPostfix()
        {
            ActiveMatchmakerScreen = null;
            FastMenuUI.HideRaidLoadingScreen();
        }
    }

    [HarmonyPatch(typeof(EFT.InventoryLogic.ItemController), nameof(EFT.InventoryLogic.ItemController.Locked), MethodType.Setter)]
    internal static class ItemControllerUnlockDuringLoadPatch
    {
        [HarmonyPrefix]
        private static void Prefix(EFT.InventoryLogic.ItemController __instance, ref bool value)
        {
            if (value && FastMenuPlugin.IsMenuActive && FastMenuPlugin.WorkWithProfileDuringLoading.Value &&
                ReferenceEquals(__instance, CustomDragState.InvController))
            {
                value = false;
            }
        }
    }

    [HarmonyPatch(typeof(EFT.LocalGame), nameof(EFT.LocalGame.Create))]
    internal static class LocalGameCreateSyncPatch
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            if (!FastMenuPlugin.IsMenuActive || !FastMenuPlugin.WorkWithProfileDuringLoading.Value) return;
            FastMenuUI.LockSectionsForFinalRaidSync();
            try { CustomDragState.EftSession?.FlushOperationQueue(); } catch { }
        }
    }

    // 7. Hide FastMenu raid loading screen as soon as the raid world actually starts
    [HarmonyPatch(typeof(EFT.GameWorld))]
    internal static class GameWorldStartedPatch
    {
        [HarmonyPatch(nameof(EFT.GameWorld.OnGameStarted))]
        [HarmonyPostfix]
        private static void OnGameStartedPostfix()
        {
            if (!CustomDragState.IsActuallyInRaid) return;
            FastMenuPlugin.LatchRaidUiForCurrentRaid();
            FastMenuUI.HideAllForRaid();
            InRaidExfilPrompt.ResetState();
            if (FastMenuPlugin.IsRaidUiActive)
            {
                InRaidExfilPrompt.EnsureInitializedForRaid();
                InRaidGrenadeSelectorHUD.EnsureInitializedForRaid();
                InRaidMagSelectorHUD.EnsureInitializedForRaid();
                InRaidTasksOverlay.Show();
                InRaidQuickSlotsOverlay.Show();
            }
            if (PreloaderUI.Instantiated)
            {
                if (PreloaderUI.Instance.MenuTaskBar != null)
                    PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
                try { PreloaderUI.Instance.SetBlackImageAlpha(0f); } catch { }
            }
            if (FastMenuPlugin.IsRaidUiActive)
            {
                DisableVanillaRaidScreens();
                CustomSettingsView.ApplySavedSettingsOnStartup();
            }

            UnlockRaidInput();
            if (FastMenuPlugin.Instance != null)
                FastMenuPlugin.Instance.StartCoroutine(EnsureRaidInputUnlockedCoroutine());

            AudioListener.pause = false;
            if (AudioListener.volume <= 0.01f) AudioListener.volume = 1f;
        }

        private static void UnlockRaidInput()
        {
            try
            {
                GamePlayerOwner.IgnoreInputWithKeepResetLook = false;
                GamePlayerOwner.IgnoreInputInNPCDialog = false;
                GamePlayerOwner.SetIgnoreInput(false);
                var mp = Comfort.Common.Singleton<EFT.GameWorld>.Instantiated
                    ? Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer
                    : null;
                if (mp != null)
                {
                    if (!InRaidInventoryHUD.IsOpen)
                        mp.SetInventoryOpened(false);
                    var gpo = mp.GetComponent<GamePlayerOwner>();
                    if (gpo != null && !(gpo is EFT.HideoutPlayerOwner))
                    {
                        gpo.enabled = true;
                        if (FastMenuPlugin.IsRaidUiActive && !InRaidInventoryHUD.IsOpen && !InRaidPauseOverlay.IsOpen)
                        {
                            var sm = EFT.UI.Screens.EftScreenManager.Instance;
                            if (sm != null && !sm.CheckCurrentScreen(EFT.UI.Screens.EEftScreenType.BattleUI))
                            {
                                try
                                {
                                    var bsc = AccessTools.Field(typeof(GamePlayerOwner), "BattleUIScreenController")?.GetValue(gpo) as EFT.UI.IBattleUIScreenController;
                                    bsc?.ShowScreen(EFT.UI.Screens.EScreenState.Root);
                                    if (!sm.CheckCurrentScreen(EFT.UI.Screens.EEftScreenType.BattleUI))
                                        AccessTools.Method(typeof(GamePlayerOwner), "ShowBattleUIScreen")?.Invoke(gpo, null);
                                }
                                catch { }
                            }
                            var battleScreen = CommonUI.Instantiated ? CommonUI.Instance?.EftBattleUIScreen : null;
                            if (battleScreen != null && !battleScreen.gameObject.activeSelf)
                                battleScreen.gameObject.SetActive(true);
                            var ap = battleScreen?.ActionPanel;
                            if (ap != null)
                            {
                                if (!ap.gameObject.activeSelf) ap.gameObject.SetActive(true);
                                ap.enabled = true;
                                if (AccessTools.Field(typeof(EFT.UI.ActionPanel), "_owner")?.GetValue(ap) == null)
                                {
                                    try { ap.Show(gpo); } catch { }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            if (!InRaidInventoryHUD.IsOpen)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private static void HideVanillaBattleHudPanels(EFT.UI.EftBattleUIScreen? screen)
        {
            if (screen == null) return;
            try
            {
                InRaidExfilPrompt.EnsureInitializedForRaid();
                InRaidGrenadeSelectorHUD.EnsureInitializedForRaid();
                InRaidMagSelectorHUD.EnsureInitializedForRaid();
                var mp = Comfort.Common.Singleton<GameWorld>.Instantiated ? Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer : null;
                if (mp != null) InRaidMinimalHud.EnsureAndTick(mp);
                if (!screen.gameObject.activeSelf)
                    screen.gameObject.SetActive(true);
                var actionPanel = screen.ActionPanel;
                if (actionPanel != null)
                {
                    if (!actionPanel.gameObject.activeSelf)
                        actionPanel.gameObject.SetActive(true);
                    actionPanel.transform.localScale = Vector3.one;
                }

                foreach (var p in screen.GetComponentsInChildren<EFT.UI.CharacterHealthPanel>(true))
                    if (p != null) p.transform.localScale = Vector3.zero;
                foreach (var p in screen.GetComponentsInChildren<EFT.UI.BattleStancePanel>(true))
                    if (p != null) p.transform.localScale = Vector3.zero;
                foreach (var p in screen.GetComponentsInChildren<EFT.UI.InventoryScreenQuickAccessPanel>(true))
                    if (p != null) p.transform.localScale = Vector3.zero;
                foreach (var p in screen.GetComponentsInChildren<EFT.UI.AmmoCountPanel>(true))
                    if (p != null) p.transform.localScale = Vector3.zero;
                foreach (var p in screen.GetComponentsInChildren<EFT.UI.LocationTimeUIPanel>(true))
                    if (p != null) p.transform.localScale = Vector3.zero;
                foreach (var p in screen.GetComponentsInChildren<EFT.UI.Gestures.GesturesQuickPanel>(true))
                    if (p != null) p.transform.localScale = Vector3.zero;
                foreach (var p in screen.GetComponentsInChildren<EFT.UI.ExtractionTimersPanel>(true))
                    if (p != null) p.transform.localScale = Vector3.zero;
            }
            catch { }
        }

        private static void DisableVanillaRaidScreens()
        {
            try
            {
                if (CommonUI.Instantiated && CommonUI.Instance != null)
                {
                    if (CommonUI.Instance.InventoryScreen != null)
                        CommonUI.Instance.InventoryScreen.gameObject.SetActive(false);
                    if (CommonUI.Instance.MenuScreen != null)
                        CommonUI.Instance.MenuScreen.gameObject.SetActive(false);
                    if (CommonUI.Instance.HideoutScreenOverlay != null)
                        CommonUI.Instance.HideoutScreenOverlay.gameObject.SetActive(false);
                    if (CommonUI.Instance.HandbookScreen != null)
                        CommonUI.Instance.HandbookScreen.gameObject.SetActive(false);
                    if (CommonUI.Instance.TransferItemsScreen != null)
                        CommonUI.Instance.TransferItemsScreen.gameObject.SetActive(false);
                    if (CommonUI.Instance.EftBattleUIScreen != null)
                        HideVanillaBattleHudPanels(CommonUI.Instance.EftBattleUIScreen);
                }
            }
            catch { }
        }

        public static void EnableCustomRaidUiLive()
        {
            if (!CustomDragState.IsActuallyInRaid || !FastMenuPlugin.IsRaidUiActive) return;
            try
            {
                InRaidExfilPrompt.EnsureInitializedForRaid();
                InRaidGrenadeSelectorHUD.EnsureInitializedForRaid();
                InRaidMagSelectorHUD.EnsureInitializedForRaid();
                InRaidTasksOverlay.Show();
                InRaidQuickSlotsOverlay.Show();
                DisableVanillaRaidScreens();
                var mp = Comfort.Common.Singleton<EFT.GameWorld>.Instantiated
                    ? Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer
                    : null;
                if (mp != null) InRaidMinimalHud.EnsureAndTick(mp);
            }
            catch { }
        }

        public static void DisableCustomRaidUiLive()
        {
            try
            {
                InRaidInventoryHUD.CleanupAllRaidOverlays();
                if (CommonUI.Instantiated && CommonUI.Instance?.EftBattleUIScreen != null)
                {
                    var screen = CommonUI.Instance.EftBattleUIScreen;
                    if (!screen.gameObject.activeSelf) screen.gameObject.SetActive(true);
                    var ap = screen.ActionPanel;
                    if (ap != null)
                    {
                        ap.transform.localScale = Vector3.one;
                        var cg = ap.GetComponent<CanvasGroup>();
                        if (cg != null) cg.alpha = 1f;
                    }
                    foreach (var p in screen.GetComponentsInChildren<EFT.UI.CharacterHealthPanel>(true))
                        if (p != null) p.transform.localScale = Vector3.one;
                    foreach (var p in screen.GetComponentsInChildren<EFT.UI.BattleStancePanel>(true))
                        if (p != null) p.transform.localScale = Vector3.one;
                    foreach (var p in screen.GetComponentsInChildren<EFT.UI.InventoryScreenQuickAccessPanel>(true))
                        if (p != null) p.transform.localScale = Vector3.one;
                    foreach (var p in screen.GetComponentsInChildren<EFT.UI.AmmoCountPanel>(true))
                        if (p != null) p.transform.localScale = Vector3.one;
                    foreach (var p in screen.GetComponentsInChildren<EFT.UI.LocationTimeUIPanel>(true))
                        if (p != null) p.transform.localScale = Vector3.one;
                    foreach (var p in screen.GetComponentsInChildren<EFT.UI.Gestures.GesturesQuickPanel>(true))
                        if (p != null) p.transform.localScale = Vector3.one;
                    foreach (var p in screen.GetComponentsInChildren<EFT.UI.ExtractionTimersPanel>(true))
                        if (p != null) p.transform.localScale = Vector3.one;
                }
            }
            catch { }
        }

        public static void ResetRaidInputState()
        {
            InRaidInventoryScreenPatch.ResetPendingController();
            try
            {
                GamePlayerOwner.IgnoreInputWithKeepResetLook = false;
                GamePlayerOwner.SetIgnoreInput(false);
            }
            catch { }
        }

        private static System.Collections.IEnumerator EnsureRaidInputUnlockedCoroutine()
        {
            yield return new WaitForSecondsRealtime(0.25f);
            FastMenuUI.HideAllForRaid();
            if (FastMenuPlugin.IsRaidUiActive) DisableVanillaRaidScreens();
            FastMenuColorGradeHelper.EnsureLoaded();
            if (Camera.main != null) FastMenuColorGradeHelper.AttachToCamera(Camera.main);
            FastMenuColorGradeHelper.SaveAndApplyAll();
            UnlockRaidInput();
            yield return new WaitForSecondsRealtime(0.75f);
            if (CustomDragState.IsActuallyInRaid)
            {
                FastMenuUI.HideAllForRaid();
                if (FastMenuPlugin.IsRaidUiActive) DisableVanillaRaidScreens();
                AudioListener.pause = false;
                if (AudioListener.volume <= 0.01f) AudioListener.volume = 1f;
                try
                {
                    if (Comfort.Common.Singleton<BetterAudio>.Instantiated)
                        Comfort.Common.Singleton<BetterAudio>.Instance?.FadeInVolumeBeforeRaid(0.15f);
                    Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance?.Sound?.Settings?.ForceApplyVolumeSettings();
                }
                catch { }
                if (Camera.main != null) FastMenuColorGradeHelper.AttachToCamera(Camera.main);
                FastMenuColorGradeHelper.SaveAndApplyAll();
                UnlockRaidInput();
            }
            yield return new WaitForSecondsRealtime(1.25f);
            if (CustomDragState.IsActuallyInRaid && !InRaidInventoryHUD.IsOpen && !InRaidPauseOverlay.IsOpen)
            {
                FastMenuUI.HideAllForRaid();
                if (FastMenuPlugin.IsRaidUiActive) DisableVanillaRaidScreens();
                UnlockRaidInput();
            }
        }
    }

    // 8. Completely hide vanilla bottom MenuTaskBar during loading and in-raid
    [HarmonyPatch(typeof(EFT.UI.MenuTaskBar))]
    internal static class MenuTaskBarBlockerPatch
    {
        private static void HideTaskBar(EFT.UI.MenuTaskBar? inst)
        {
            if (inst == null) return;
            inst.transform.localScale = Vector3.zero;
            inst.gameObject.SetActive(false);
        }

        [HarmonyPatch("Awake")]
        [HarmonyPostfix]
        private static void AwakePostfix(EFT.UI.MenuTaskBar __instance)
        {
            if (FastMenuPlugin.IsMenuActive) HideTaskBar(__instance);
        }

        [HarmonyPatch(nameof(EFT.UI.MenuTaskBar.OnScreenChanged))]
        [HarmonyPrefix]
        private static bool OnScreenChangedPrefix(EFT.UI.MenuTaskBar __instance)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            HideTaskBar(__instance);
            return false;
        }

        [HarmonyPatch(nameof(EFT.UI.MenuTaskBar.PreparingRaid))]
        [HarmonyPrefix]
        private static bool PreparingRaidPrefix(EFT.UI.MenuTaskBar __instance)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            HideTaskBar(__instance);
            return false;
        }

        [HarmonyPatch(nameof(EFT.UI.MenuTaskBar.SetMenuChatBarVisibility))]
        [HarmonyPrefix]
        private static bool SetMenuChatBarVisibilityPrefix(EFT.UI.MenuTaskBar __instance)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            HideTaskBar(__instance);
            return false;
        }

        [HarmonyPatch(nameof(EFT.UI.MenuTaskBar.SetTaskBarInteractable))]
        [HarmonyPrefix]
        private static bool SetTaskBarInteractablePrefix(EFT.UI.MenuTaskBar __instance)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            HideTaskBar(__instance);
            return false;
        }

        [HarmonyPatch(nameof(EFT.UI.MenuTaskBar.SetCustomButtonsAvailability))]
        [HarmonyPrefix]
        private static bool SetCustomButtonsAvailabilityPrefix(EFT.UI.MenuTaskBar __instance)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            HideTaskBar(__instance);
            return false;
        }
    }

    // 9. Replace vanilla in-raid InventoryScreen with lightweight overlay InRaidInventoryHUD
    [HarmonyPatch(typeof(EFT.UI.InventoryScreen))]
    internal static class InRaidInventoryScreenPatch
    {
        private static EFT.UI.InventoryScreen.InventoryScreenController? _pendingScreenController;

        public static void ResetPendingController()
        {
            if (_pendingScreenController != null)
            {
                try { _pendingScreenController.CloseScreenForced(); } catch { }
                _pendingScreenController = null;
            }
            InRaidInventoryHUD.SetScreenController(null);
        }

        [HarmonyPatch(nameof(EFT.UI.InventoryScreen.Show), new[] { typeof(EFT.UI.InventoryScreen.InventoryScreenController) })]
        [HarmonyPrefix]
        private static void ShowControllerPrefix(EFT.UI.InventoryScreen.InventoryScreenController controller)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            _pendingScreenController = controller;
            InRaidInventoryHUD.SetScreenController(controller);
        }

        [HarmonyPatch(nameof(EFT.UI.InventoryScreen.Show), new[]
        {
            typeof(EFT.HealthSystem.IHealthController),
            typeof(EFT.InventoryLogic.InventoryController),
            typeof(EFT.Quests.QuestController),
            typeof(EFT.Achievements.AchievementsController),
            typeof(EFT.Prestige.PrestigeController),
            typeof(EFT.InventoryLogic.CompoundItem),
            typeof(EFT.UI.EInventoryTab),
            typeof(EFT.IEftSession),
            typeof(EFT.InventoryLogic.ItemContext),
            typeof(bool)
        })]
        [HarmonyPrefix]
        private static bool ShowPrefix(
            EFT.HealthSystem.IHealthController healthController,
            EFT.InventoryLogic.InventoryController controller,
            EFT.Quests.QuestController questController,
            EFT.InventoryLogic.CompoundItem lootItem)
        {
            if (!FastMenuPlugin.IsRaidUiActive || !CustomDragState.IsActuallyInRaid) return true;
            var mainPlayer = Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer;
            if (mainPlayer == null)
                return true;

            if (Time.frameCount <= InRaidInventoryHUD.LastClosedFrame + 1)
            {
                FastMenuPlugin.Log.LogInfo($"[FastMenu] InventoryScreen.ShowPrefix skipped by LastClosedFrame ({Time.frameCount} <= {InRaidInventoryHUD.LastClosedFrame + 1})");
                // Same-frame or next-frame Tab bounce: close the vanilla controller too so player isn't stuck in inventory!
                try { _pendingScreenController?.CloseScreenForced(); } catch { }
                _pendingScreenController = null;
                InRaidInventoryHUD.SetScreenController(null);
                try { mainPlayer.SetInventoryOpened(false); } catch { }
                EFT.GamePlayerOwner.IgnoreInputWithKeepResetLook = false;
                try { EFT.GamePlayerOwner.SetIgnoreInput(false); } catch { }
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                return false;
            }

            if (PreloaderUI.Instantiated)
            {
                if (PreloaderUI.Instance.MenuTaskBar != null)
                    PreloaderUI.Instance.MenuTaskBar.gameObject.SetActive(false);
                try { PreloaderUI.Instance.SetBlackImageAlpha(0f); } catch { }
            }

            InRaidInventoryHUD.Show(healthController, controller, lootItem, questController);
            return false;
        }
    }

    // 9b. Block vanilla in-raid MenuScreen (Escape pause menu) and show lightweight InRaidPauseOverlay instead;
    // when custom in-raid UI is disabled, place a compact SETTINGS button in the bottom-right corner.
    [HarmonyPatch(typeof(EFT.UI.MenuScreen))]
    internal static class MenuScreenInRaidBlockerPatch
    {
        private const string InjectedSettingsBtnName = "FastMenu_VanillaPauseSettingsBtn";
        private static readonly System.Reflection.FieldInfo? _screenControllerField =
            AccessTools.Field(typeof(EFT.UI.MenuScreen), "ScreenController");

        [HarmonyPatch(nameof(EFT.UI.MenuScreen.ShowInRaid))]
        [HarmonyPrefix]
        private static bool ShowInRaidPrefix(EFT.UI.MenuScreen __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return true;
            try { if (__instance != null) __instance.gameObject.SetActive(false); } catch { }
            if (Time.frameCount > InRaidPauseOverlay.LastClosedFrame + 1)
                InRaidPauseOverlay.Toggle();
            return false;
        }

        [HarmonyPatch(nameof(EFT.UI.MenuScreen.ShowInRaid))]
        [HarmonyPostfix]
        private static void ShowInRaidPostfix(EFT.UI.MenuScreen __instance)
        {
            if (!FastMenuPlugin.IsMenuActive || FastMenuPlugin.IsRaidUiActive || __instance == null) return;
            try
            {
                string label = Loc.Eft("SETTINGS", "НАСТРОЙКИ", "SETTINGS");
                var existing = __instance.transform.Find(InjectedSettingsBtnName);
                if (existing != null)
                {
                    var txt = existing.GetComponentInChildren<TMPro.TMP_Text>();
                    if (txt != null) txt.text = label;
                    existing.SetAsLastSibling();
                    existing.gameObject.SetActive(true);
                    return;
                }

                var btn = FastMenuWidgets.CreateButton(
                    __instance.transform,
                    FastMenuWidgets.GetTarkovFont(),
                    label,
                    14f,
                    FastMenuWidgets.BtnNormal,
                    FastMenuWidgets.TextGold,
                    () => OpenCustomSettingsAndCloseMenu(__instance));
                btn.name = InjectedSettingsBtnName;
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(1f, 0f);
                rt.sizeDelta = new Vector2(180f, 42f);
                rt.anchoredPosition = new Vector2(-28f, 28f);
                btn.transform.SetAsLastSibling();
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"FastMenu ShowInRaidPostfix error: {ex}");
            }
        }

        private static void OpenCustomSettingsAndCloseMenu(EFT.UI.MenuScreen menuScreen)
        {
            try
            {
                var sc = _screenControllerField?.GetValue(menuScreen) as EFT.UI.MenuScreen.MainMenuBaseScreenController;
                if (sc != null)
                    sc.CloseScreen();
                else if (menuScreen != null)
                    menuScreen.gameObject.SetActive(false);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"FastMenu close vanilla MenuScreen warning: {ex.Message}");
                try { if (menuScreen != null) menuScreen.gameObject.SetActive(false); } catch { }
            }

            InRaidPauseOverlay.OpenSettingsOnly();
        }

        [HarmonyPatch(nameof(EFT.UI.MenuScreen.Show), new[] { typeof(EFT.UI.MenuScreen.MainMenuBaseScreenController) })]
        [HarmonyPrefix]
        private static bool ShowMainMenuControllerPrefix(EFT.UI.MenuScreen __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive || !CustomDragState.IsActuallyInRaid) return true;
            try { if (__instance != null) __instance.gameObject.SetActive(false); } catch { }
            return false;
        }
    }

    // 9c. Hide vanilla in-raid HUD panels (old health, stamina, quick slots) via zero scale after Show so internal state & coroutines initialize cleanly while keeping ActionPanel ("Открыть" / F interaction) visible
    [HarmonyPatch(typeof(EFT.UI.CharacterHealthPanel))]
    internal static class CharacterHealthPanelBlockerPatch
    {
        [HarmonyPatch(nameof(EFT.UI.CharacterHealthPanel.Show))]
        [HarmonyPostfix]
        private static void ShowPostfix(EFT.UI.CharacterHealthPanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }

        [HarmonyPatch(nameof(EFT.UI.CharacterHealthPanel.AnimatedShow))]
        [HarmonyPostfix]
        private static void AnimatedShowPostfix(EFT.UI.CharacterHealthPanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.BattleStancePanel))]
    internal static class BattleStancePanelBlockerPatch
    {
        [HarmonyPatch(nameof(EFT.UI.BattleStancePanel.Show))]
        [HarmonyPostfix]
        private static void ShowPostfix(EFT.UI.BattleStancePanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }

        [HarmonyPatch(nameof(EFT.UI.BattleStancePanel.AnimatedShow))]
        [HarmonyPostfix]
        private static void AnimatedShowPostfix(EFT.UI.BattleStancePanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.InventoryScreenQuickAccessPanel))]
    internal static class QuickAccessPanelBlockerPatch
    {
        [HarmonyPatch(nameof(EFT.UI.InventoryScreenQuickAccessPanel.Show), new[]
        {
            typeof(EFT.InventoryLogic.InventoryController),
            typeof(EFT.UI.ItemUiContext),
            typeof(EFT.GamePlayerOwner),
            typeof(EFT.UI.Insurance.InsuranceCompany)
        })]
        [HarmonyPostfix]
        private static void ShowPostfix(EFT.UI.InventoryScreenQuickAccessPanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }

        [HarmonyPatch(nameof(EFT.UI.InventoryScreenQuickAccessPanel.AnimatedShow))]
        [HarmonyPostfix]
        private static void AnimatedShowPostfix(EFT.UI.InventoryScreenQuickAccessPanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.ExtractionTimersPanel))]
    internal static class ExtractionTimersPanelBlockerPatch
    {
        [HarmonyPatch("Awake")]
        [HarmonyPostfix]
        private static void AwakePostfix(EFT.UI.ExtractionTimersPanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }

        [HarmonyPatch(nameof(EFT.UI.ExtractionTimersPanel.Reveal))]
        [HarmonyPostfix]
        private static void RevealPostfix(EFT.UI.ExtractionTimersPanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }

        [HarmonyPatch(nameof(EFT.UI.ExtractionTimersPanel.ShowTimer))]
        [HarmonyPostfix]
        private static void ShowTimerPostfix(EFT.UI.ExtractionTimersPanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            if (__instance != null) __instance.transform.localScale = Vector3.zero;
        }
    }

    // 9d. Intercept Escape before RaidMainMenuScreenController is pushed onto ScreenManager, and block Reload when Shift is held
    [HarmonyPatch(typeof(EFT.EftGamePlayerOwner))]
    internal static class EftGamePlayerOwnerCommandBlockerPatch
    {
        [HarmonyPatch("TranslateExitScreenInput")]
        [HarmonyPrefix]
        private static bool TranslateExitScreenInputPrefix(EFT.InputSystem.ECommand command, ref bool __result)
        {
            if (CustomDragState.IsActuallyInRaid &&
                command == EFT.InputSystem.ECommand.Escape &&
                (InRaidPauseOverlay.IsOpen || Time.frameCount <= InRaidPauseOverlay.LastClosedFrame + 1))
            {
                __result = true;
                return false;
            }
            if (!FastMenuPlugin.IsRaidUiActive || !CustomDragState.IsActuallyInRaid) return true;
            if (command != EFT.InputSystem.ECommand.Escape)
            {
                __result = false;
                return false;
            }
            if (!InRaidInventoryHUD.IsOpen && Time.frameCount > InRaidPauseOverlay.LastClosedFrame + 1)
                InRaidPauseOverlay.Toggle();
            __result = true;
            return false;
        }

        [HarmonyPatch(nameof(EFT.EftGamePlayerOwner.TranslateCommand))]
        [HarmonyPrefix]
        private static bool TranslateCommandPrefix(EFT.InputSystem.ECommand command, ref EFT.InputSystem.InputNode.ETranslateResult __result)
        {
            if (!FastMenuPlugin.IsRaidUiActive || !CustomDragState.IsActuallyInRaid) return true;
            bool isStandingStill = !Input.GetKey(KeyCode.W) && !Input.GetKey(KeyCode.A) &&
                                   !Input.GetKey(KeyCode.S) && !Input.GetKey(KeyCode.D);
            if (InRaidMagSelectorHUD.IsWheelActive &&
                (command == EFT.InputSystem.ECommand.ReloadWeapon || command == EFT.InputSystem.ECommand.QuickReloadWeapon))
            {
                __result = EFT.InputSystem.InputNode.ETranslateResult.Ignore;
                return false;
            }
            if (FastMenuPlugin.EnableRaidMagLoadWhileWalking.Value &&
                isStandingStill &&
                (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) &&
                (command == EFT.InputSystem.ECommand.ReloadWeapon || command == EFT.InputSystem.ECommand.QuickReloadWeapon))
            {
                __result = EFT.InputSystem.InputNode.ETranslateResult.Ignore;
                return false;
            }
            return true;
        }
    }

    // 9e. Block FirearmController reload only when standing still with Shift (for InRaidMagLoader) or when InRaidMagLoader is active/transitioning hands; allow reload while sprinting
    [HarmonyPatch(typeof(EFT.Player.FirearmController))]
    internal static class FirearmControllerReloadBlockerPatch
    {
        [HarmonyPatch(nameof(EFT.Player.FirearmController.CanStartReload))]
        [HarmonyPrefix]
        private static bool CanStartReloadPrefix(ref bool __result)
        {
            if (!FastMenuPlugin.IsRaidUiActive || !CustomDragState.IsActuallyInRaid) return true;
            bool isStandingStill = !Input.GetKey(KeyCode.W) && !Input.GetKey(KeyCode.A) &&
                                   !Input.GetKey(KeyCode.S) && !Input.GetKey(KeyCode.D);
            bool magLoaderKey = FastMenuPlugin.EnableRaidMagLoadWhileWalking.Value &&
                                isStandingStill && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            if (magLoaderKey || InRaidMagLoader.IsLoading || InRaidMagLoader.IsTransitioningHands)
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(nameof(EFT.Player.FirearmController.CanStartReload))]
        [HarmonyPostfix]
        private static void CanStartReloadPostfix(EFT.Player.FirearmController __instance, ref bool __result)
        {
            if (__result || !FastMenuPlugin.IsRaidUiActive || !CustomDragState.IsActuallyInRaid || __instance == null) return;
            if (InRaidMagLoader.IsLoading || InRaidMagLoader.IsTransitioningHands) return;
            var player = Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer;
            if (player != null && ReferenceEquals(player.HandsController, __instance) &&
                player.MovementContext != null && player.MovementContext.IsSprintEnabled &&
                !__instance.IsInReloadOperation())
            {
                __result = true;
            }
        }

        [HarmonyPatch(nameof(EFT.Player.FirearmController.SprintStateChangedEvent))]
        [HarmonyPrefix]
        private static bool SprintStateChangedEventPrefix(bool value)
        {
            if (FastMenuPlugin.IsRaidUiActive && CustomDragState.IsActuallyInRaid && value)
                return false;
            return true;
        }

        [HarmonyPatch(nameof(EFT.Player.FirearmController.ChangeFireMode))]
        [HarmonyPostfix]
        private static void ChangeFireModePostfix(EFT.Player.FirearmController __instance, bool __result, EFT.InventoryLogic.Weapon.EFireMode fireMode)
        {
            if (!FastMenuPlugin.IsRaidUiActive || !CustomDragState.IsActuallyInRaid || !__result) return;
            var player = Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer;
            if (player != null && ReferenceEquals(player.HandsController, __instance))
                InRaidMinimalHud.ShowFireModeToast(fireMode);
        }
    }

    [HarmonyPatch(typeof(EFT.UI.ActionPanel))]
    internal static class ActionPanelBlockerPatch
    {
        private static void HideActionPanel(EFT.UI.ActionPanel? inst)
        {
            if (inst == null) return;
            inst.transform.localScale = Vector3.zero;
            var cg = inst.GetComponent<CanvasGroup>() ?? inst.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            cg.blocksRaycasts = false;
            cg.interactable = false;
        }

        [HarmonyPatch(nameof(EFT.UI.ActionPanel.Show))]
        [HarmonyPostfix]
        private static void ShowPostfix(EFT.UI.ActionPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive) HideActionPanel(__instance);
        }

        [HarmonyPatch("AvailableInteractionStateChangedHandler")]
        [HarmonyPostfix]
        private static void AvailableInteractionStateChangedPostfix(EFT.UI.ActionPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive) HideActionPanel(__instance);
        }

        [HarmonyPatch(nameof(EFT.UI.ActionPanel.ShowPointer))]
        [HarmonyPrefix]
        private static bool ShowPointerPrefix(EFT.UI.ActionPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive) { HideActionPanel(__instance); return false; }
            return true;
        }

        [HarmonyPatch("Update")]
        [HarmonyPostfix]
        private static void UpdatePostfix(EFT.UI.ActionPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive) HideActionPanel(__instance);
        }
    }

    [HarmonyPatch(typeof(EFT.UI.AmmoCountPanel))]
    internal static class AmmoCountPanelBlockerPatch
    {
        private static void HideAmmoPanel(EFT.UI.AmmoCountPanel? inst)
        {
            if (inst == null) return;
            inst.transform.localScale = Vector3.zero;
        }

        [HarmonyPatch(nameof(EFT.UI.AmmoCountPanel.ShowFireMode))]
        [HarmonyPostfix]
        private static void ShowFireModePostfix(EFT.UI.AmmoCountPanel __instance, EFT.InventoryLogic.Weapon.EFireMode fireMode)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            HideAmmoPanel(__instance);
            InRaidMinimalHud.ShowFireModeToast(fireMode);
        }

        [HarmonyPatch(nameof(EFT.UI.AmmoCountPanel.Show), new[] { typeof(string), typeof(string) })]
        [HarmonyPostfix]
        private static void ShowPostfix(EFT.UI.AmmoCountPanel __instance, string message, string details)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            HideAmmoPanel(__instance);
            InRaidMinimalHud.ShowAmmoStatusToast(message, details);
        }
    }

    [HarmonyPatch(typeof(EFT.PlayerOwner))]
    internal static class InRaidCursorPatch
    {
        [HarmonyPatch(nameof(EFT.PlayerOwner.ShouldLockCursor))]
        [HarmonyPrefix]
        private static bool ShouldLockCursorPrefix(ref EFT.InputSystem.ECursorResult __result)
        {
            if (InRaidInventoryHUD.IsOpen || InRaidPauseOverlay.IsOpen)
            {
                __result = EFT.InputSystem.ECursorResult.ShowCursor;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.BattleUIScreen<EFT.UI.EftBattleUIScreen.EftBattleUIScreenController, EFT.UI.Screens.EEftScreenType>))]
    internal static class EftBattleUIScreenCursorPatch
    {
        [HarmonyPatch("ShouldLockCursor")]
        [HarmonyPrefix]
        private static bool ShouldLockCursorPrefix(ref EFT.InputSystem.ECursorResult __result)
        {
            if (InRaidInventoryHUD.IsOpen || InRaidPauseOverlay.IsOpen)
            {
                __result = EFT.InputSystem.ECursorResult.ShowCursor;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(UnityEngine.EventSystems.StandaloneInputModule), nameof(UnityEngine.EventSystems.StandaloneInputModule.Process))]
    internal static class StandaloneInputModuleCursorUnlockPatch
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            if (InRaidInventoryHUD.IsOpen || InRaidPauseOverlay.IsOpen)
            {
                if (Cursor.lockState != CursorLockMode.None)
                    Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible)
                    Cursor.visible = true;
            }
        }
    }

    [HarmonyPatch]
    internal static class ActiveHealthBodyPartsPriorityPatch
    {
        [HarmonyTargetMethod]
        private static System.Reflection.MethodBase? TargetMethod() =>
            AccessTools.Method(typeof(EFT.HealthSystem.ActiveHealthController), "BodyPartsPriority",
                new[] { typeof(EFT.InventoryLogic.Item), typeof(bool) });

        [HarmonyPostfix]
        private static void Postfix(EFT.HealthSystem.ActiveHealthController __instance, ref EFT.NetworkPackets.OneAndList<EBodyPart> __result)
        {
            if (__instance == null || __result.Length <= 1) return;
            try
            {
                var list = new System.Collections.Generic.List<EBodyPart>(__result.Length);
                bool hasHead = false, hasChest = false;
                for (int i = 0; i < __result.Length; i++)
                {
                    var bp = __result[i];
                    if (bp == EBodyPart.Head) hasHead = true;
                    else if (bp == EBodyPart.Chest) hasChest = true;
                    list.Add(bp);
                }
                if (!hasHead && !hasChest) return;

                float headPct = hasHead ? __instance.GetBodyPartHealth(EBodyPart.Head, false).Normalized : float.MaxValue;
                float chestPct = hasChest ? __instance.GetBodyPartHealth(EBodyPart.Chest, false).Normalized : float.MaxValue;

                var front = new System.Collections.Generic.List<EBodyPart>(2);
                if (hasHead && hasChest)
                {
                    if (headPct <= chestPct)
                    {
                        front.Add(EBodyPart.Head);
                        front.Add(EBodyPart.Chest);
                    }
                    else
                    {
                        front.Add(EBodyPart.Chest);
                        front.Add(EBodyPart.Head);
                    }
                }
                else if (hasHead) front.Add(EBodyPart.Head);
                else front.Add(EBodyPart.Chest);

                var reordered = new EFT.NetworkPackets.OneAndList<EBodyPart>(front[0]);
                for (int i = 1; i < front.Count; i++)
                    reordered.Add(front[i]);
                foreach (var bp in list)
                {
                    if (bp != EBodyPart.Head && bp != EBodyPart.Chest)
                        reordered.Add(bp);
                }
                __result = reordered;
            }
            catch { }
        }
    }

    // 8. Replace vanilla profile creation screens (Side/Nick/Head/Voice) with FastMenu's lightweight CustomProfileCreator for brand-new accounts
    [HarmonyPatch(typeof(TarkovApplication))]
    internal static class ProfileCreatorPatch
    {
        [HarmonyPatch(nameof(TarkovApplication.CreateProfile))]
        [HarmonyPrefix]
        private static bool CreateProfilePrefix(TarkovApplication __instance, ref Task __result)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            try
            {
                if (__instance.Session == null) return true;
                __result = CustomProfileCreator.ShowAsync(__instance.Session);
                return false;
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogError($"ProfileCreatorPatch error: {ex}");
                return true;
            }
        }
    }

    // 9. In-Raid Loot Price Tag: append minimal Ragfair price per 1 slot onto the interaction prompt
    [HarmonyPatch(typeof(EFT.UI.ActionPanel))]
    internal static class ActionPanelLootPricePatch
    {
        private static readonly System.Reflection.FieldInfo? _ownerField =
            AccessTools.Field(typeof(EFT.UI.ActionPanel), "_owner");
        private static readonly System.Reflection.FieldInfo? _itemNameField =
            AccessTools.Field(typeof(EFT.UI.ActionPanel), "_itemName");
        private const string TagMarker = "\n<size=82%>";

        [HarmonyPatch("AvailableInteractionStateChangedHandler")]
        [HarmonyPostfix]
        private static void InteractionChangedPostfix(EFT.UI.ActionPanel __instance)
        {
            if (!FastMenuPlugin.IsRaidUiActive) return;
            try
            {
                var owner = _ownerField?.GetValue(__instance) as EFT.GamePlayerOwner;
                var itemName = _itemNameField?.GetValue(__instance) as TMPro.TextMeshProUGUI;
                if (owner?.Player == null || itemName == null) return;

                if (owner.Player.InteractableObject is EFT.Interactive.LootItem lootItem && lootItem.Item != null)
                {
                    var item = lootItem.Item;
                    ApplyPriceTag(itemName, item, () =>
                    {
                        if (__instance != null && itemName != null && owner?.Player?.InteractableObject == lootItem)
                            ApplyPriceTag(itemName, item, null);
                    });
                }
            }
            catch { }
        }

        private static void ApplyPriceTag(TMPro.TextMeshProUGUI itemName, EFT.InventoryLogic.Item item, Action? onUpdated)
        {
            if (!RagfairPriceCache.TryGetPriceTagText(item, out string tag, onUpdated)) return;
            itemName.richText = true;
            string current = itemName.text ?? string.Empty;
            int idx = current.IndexOf(TagMarker, StringComparison.Ordinal);
            if (idx >= 0) current = current[..idx];
            itemName.text = $"{current}{TagMarker}{tag}</size>";
        }
    }

    // 9g. Remove "Modding" ("МОДИФИЦИРОВАТЬ") from floor LootItem interaction menu
    [HarmonyPatch(typeof(EFT.InteractionContextHelper), nameof(EFT.InteractionContextHelper.GetAvailableActions), new[] { typeof(EFT.GamePlayerOwner), typeof(EFT.Interactive.LootItem) })]
    internal static class LootItemRemoveModdingActionPatch
    {
        [HarmonyPostfix]
        private static void Postfix(EFT.UI.AvailableInteractionState __result)
        {
            if (!FastMenuPlugin.IsRaidUiActive || __result?.Actions == null) return;
            int removed = __result.Actions.RemoveAll(a =>
                a != null && !string.IsNullOrEmpty(a.Name) &&
                (a.Name.Equals("Modding", StringComparison.OrdinalIgnoreCase)
                 || a.Name.Equals("Modify", StringComparison.OrdinalIgnoreCase)
                 || a.Name.Localized().Equals("МОДИФИЦИРОВАТЬ", StringComparison.OrdinalIgnoreCase)));
            if (removed > 0 && __result.SelectedAction != null && !__result.Actions.Contains(__result.SelectedAction))
            {
                __result.SelectedAction = __result.Actions.Find(a => a != null && !a.Disabled)
                                       ?? (__result.Actions.Count > 0 ? __result.Actions[0] : null);
            }
        }
    }

    // 10. Prevent repeating quest accept/complete/subtrack sounds (allow at most once per cooldown window)
    [HarmonyPatch(typeof(EFT.UI.GUISounds))]
    internal static class QuestSoundThrottlePatch
    {
        private static readonly System.Collections.Generic.Dictionary<EUISoundType, float> _lastPlayed = new();
        private static float _lastAnyCompleteAt = -999f;

        [HarmonyPatch(nameof(EFT.UI.GUISounds.PlayUISound))]
        [HarmonyPrefix]
        private static bool PlayUISoundPrefix(EUISoundType soundType)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            switch (soundType)
            {
                case EUISoundType.QuestStarted:
                case EUISoundType.QuestFailed:
                {
                    float now = Time.unscaledTime;
                    if (_lastPlayed.TryGetValue(soundType, out float prev) && now - prev < 5f)
                        return false;
                    _lastPlayed[soundType] = now;
                    return true;
                }
                case EUISoundType.QuestCompleted:
                case EUISoundType.QuestFinished:
                case EUISoundType.QuestSubTrackComplete:
                {
                    float now = Time.unscaledTime;
                    if (now - _lastAnyCompleteAt < 4f)
                        return false;
                    if (_lastPlayed.TryGetValue(soundType, out float prev) && now - prev < 5f)
                        return false;
                    _lastPlayed[soundType] = now;
                    _lastAnyCompleteAt = now;
                    return true;
                }
                default:
                    return true;
            }
        }
    }

    // 11. Manual Enter-confirmed extraction prompt (suppresses automatic timer & vanilla exit box)
    [HarmonyPatch(typeof(EFT.Interactive.ExfiltrationPoint))]
    internal static class ManualExfiltrationPointPatch
    {
        [HarmonyPatch(nameof(EFT.Interactive.ExfiltrationPoint.OnPlayerEnter))]
        [HarmonyPostfix]
        private static void OnPlayerEnterPostfix(EFT.Interactive.ExfiltrationPoint __instance, Player obj)
        {
            if (FastMenuPlugin.IsRaidUiActive && obj != null && obj.IsYourPlayer)
                InRaidExfilPrompt.OnEnterZone(__instance, obj);
        }

        [HarmonyPatch(nameof(EFT.Interactive.ExfiltrationPoint.OnPlayerExit))]
        [HarmonyPostfix]
        private static void OnPlayerExitPostfix(EFT.Interactive.ExfiltrationPoint __instance, Player obj)
        {
            if (FastMenuPlugin.IsRaidUiActive && obj != null && obj.IsYourPlayer)
                InRaidExfilPrompt.OnExitZone(__instance, obj);
        }

        [HarmonyPatch(nameof(EFT.Interactive.ExfiltrationPoint.Proceed))]
        [HarmonyPrefix]
        private static bool ProceedPrefix(EFT.Interactive.ExfiltrationPoint __instance, Player player)
        {
            if (FastMenuPlugin.IsRaidUiActive && player != null && player.IsYourPlayer && !InRaidExfilPrompt.AllowManualExfil)
            {
                if (!InRaidExfilPrompt.IsInExfilZone && __instance != null)
                    InRaidExfilPrompt.OnEnterZone(__instance, player);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(EFT.Interactive.TransitPoint))]
    internal static class ManualTransitPointPatch
    {
        [HarmonyPatch(nameof(EFT.Interactive.TransitPoint.GroupEnter))]
        [HarmonyPostfix]
        private static void GroupEnterPostfix(EFT.Interactive.TransitPoint __instance, Player player)
        {
            if (FastMenuPlugin.IsRaidUiActive && player != null && player.IsYourPlayer)
                InRaidExfilPrompt.OnEnterTransitZone(__instance, player);
        }

        [HarmonyPatch(nameof(EFT.Interactive.TransitPoint.GroupExit))]
        [HarmonyPostfix]
        private static void GroupExitPostfix(EFT.Interactive.TransitPoint __instance, Player player)
        {
            if (FastMenuPlugin.IsRaidUiActive && player != null && player.IsYourPlayer)
                InRaidExfilPrompt.OnExitTransitZone(__instance, player);
        }
    }

    [HarmonyPatch(typeof(EFT.ClientTransitController))]
    internal static class ClientTransitControllerBlockerPatch
    {
        [HarmonyPatch(nameof(EFT.ClientTransitController.ShowInteraction))]
        [HarmonyPrefix]
        private static bool ShowInteractionPrefix()
        {
            return !FastMenuPlugin.IsRaidUiActive;
        }

        [HarmonyPatch(nameof(EFT.ClientTransitController.InteractionAction))]
        [HarmonyPrefix]
        private static bool InteractionActionPrefix()
        {
            return !FastMenuPlugin.IsRaidUiActive;
        }

        [HarmonyPatch(nameof(EFT.ClientTransitController.OpenTransferItemsScreen))]
        [HarmonyPrefix]
        private static bool OpenTransferItemsScreenPrefix()
        {
            return !FastMenuPlugin.IsRaidUiActive;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.ExtractionTimersPanel))]
    internal static class HideVanillaExfilPanelPatch
    {
        private static readonly System.Reflection.FieldInfo? MainDescField =
            AccessTools.Field(typeof(EFT.UI.ExtractionTimersPanel), "_mainDescription");
        private static readonly System.Reflection.FieldInfo? TimersPanelField =
            AccessTools.Field(typeof(EFT.UI.ExtractionTimersPanel), "_timersPanel");
        private static readonly System.Reflection.FieldInfo? MainContainerField =
            AccessTools.Field(typeof(EFT.UI.ExtractionTimersPanel), "_mainContainer");
        private static readonly System.Reflection.FieldInfo? ContainerField =
            AccessTools.Field(typeof(EFT.UI.ExtractionTimersPanel), "_container");
        private static readonly System.Reflection.FieldInfo? MainTimerPanelField =
            AccessTools.Field(typeof(EFT.UI.ExtractionTimersPanel), "_mainTimerPanel");
        private static readonly System.Reflection.FieldInfo? CanvasGroupField =
            AccessTools.Field(typeof(EFT.UI.ExtractionTimersPanel), "_canvasGroup");

        private static void SetVanillaPanelsVisible(EFT.UI.ExtractionTimersPanel inst, bool visible)
        {
            if (inst != null)
                inst.transform.localScale = visible ? Vector3.one : Vector3.zero;
            if (CanvasGroupField?.GetValue(inst) is CanvasGroup cg && cg != null)
            {
                cg.alpha = visible ? 1f : 0f;
                cg.blocksRaycasts = visible;
            }
            if (MainDescField?.GetValue(inst) is RectTransform rt && rt != null)
                rt.gameObject.SetActive(visible);
            if (TimersPanelField?.GetValue(inst) is RectTransform trt && trt != null)
                trt.gameObject.SetActive(visible);
            if (MainContainerField?.GetValue(inst) is RectTransform mcrt && mcrt != null)
                mcrt.gameObject.SetActive(visible);
            if (ContainerField?.GetValue(inst) is RectTransform crt && crt != null)
                crt.gameObject.SetActive(visible);
            if (MainTimerPanelField?.GetValue(inst) is Component mtp && mtp != null)
                mtp.gameObject.SetActive(visible);
        }

        [HarmonyPatch(nameof(EFT.UI.ExtractionTimersPanel.SwitchTimers))]
        [HarmonyPrefix]
        private static bool SwitchTimersPrefix(EFT.UI.ExtractionTimersPanel __instance, bool showOnePoint)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                SetVanillaPanelsVisible(__instance, false);
                return false;
            }
            return true;
        }

        [HarmonyPatch(nameof(EFT.UI.ExtractionTimersPanel.UpdateExfiltrationTimers))]
        [HarmonyPrefix]
        private static bool UpdateExfiltrationTimersPrefix(EFT.UI.ExtractionTimersPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                SetVanillaPanelsVisible(__instance, false);
                return false;
            }
            return true;
        }

        [HarmonyPatch("ShowTimer")]
        [HarmonyPrefix]
        private static bool ShowTimerPrefix(EFT.UI.ExtractionTimersPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                SetVanillaPanelsVisible(__instance, false);
                return false;
            }
            return true;
        }

        [HarmonyPatch("SetMainTimerState")]
        [HarmonyPrefix]
        private static bool SetMainTimerStatePrefix(EFT.UI.ExtractionTimersPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                SetVanillaPanelsVisible(__instance, false);
                return false;
            }
            return true;
        }

        [HarmonyPatch("Reveal")]
        [HarmonyPrefix]
        private static bool RevealPrefix(EFT.UI.ExtractionTimersPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                SetVanillaPanelsVisible(__instance, false);
                return false;
            }
            return true;
        }

        [HarmonyPatch("Co_PullUpPanel")]
        [HarmonyPrefix]
        private static bool CoPullUpPanelPrefix(EFT.UI.ExtractionTimersPanel __instance, ref System.Collections.IEnumerator __result)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                SetVanillaPanelsVisible(__instance, false);
                __result = EmptyCoroutine();
                return false;
            }
            return true;
        }

        [HarmonyPatch("Co_PullUpPanelWithTimers")]
        [HarmonyPrefix]
        private static bool CoPullUpPanelWithTimersPrefix(EFT.UI.ExtractionTimersPanel __instance, ref System.Collections.IEnumerator __result)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                SetVanillaPanelsVisible(__instance, false);
                __result = EmptyCoroutine();
                return false;
            }
            return true;
        }

        [HarmonyPatch("Update")]
        [HarmonyPrefix]
        private static bool UpdatePrefix(EFT.UI.ExtractionTimersPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                SetVanillaPanelsVisible(__instance, false);
                return false;
            }
            return true;
        }

        private static System.Collections.IEnumerator EmptyCoroutine()
        {
            yield break;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.BattleUIPanelExitTrigger))]
    internal static class BattleUIPanelExitTriggerBlockerPatch
    {
        private static void HidePanel(EFT.UI.BattleUIPanelExitTrigger? inst)
        {
            if (inst == null) return;
            inst.transform.localScale = Vector3.zero;
            inst.gameObject.SetActive(false);
        }

        [HarmonyPatch(nameof(EFT.UI.BattleUIPanelExitTrigger.Show))]
        [HarmonyPrefix]
        private static bool ShowPrefix(EFT.UI.BattleUIPanelExitTrigger __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive) { HidePanel(__instance); return false; }
            return true;
        }

        [HarmonyPatch(nameof(EFT.UI.BattleUIPanelExitTrigger.ShowRequirements))]
        [HarmonyPrefix]
        private static bool ShowRequirementsPrefix(EFT.UI.BattleUIPanelExitTrigger __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive) { HidePanel(__instance); return false; }
            return true;
        }

        [HarmonyPatch("Co_Countdown")]
        [HarmonyPrefix]
        private static bool CoCountdownPrefix(EFT.UI.BattleUIPanelExitTrigger __instance, ref System.Collections.IEnumerator __result)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                HidePanel(__instance);
                __result = EmptyCoroutine();
                return false;
            }
            return true;
        }

        private static System.Collections.IEnumerator EmptyCoroutine()
        {
            yield break;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.BattleTimer.ExitTimerPanel))]
    internal static class ExitTimerPanelBlockerPatch
    {
        [HarmonyPatch(nameof(EFT.UI.BattleTimer.ExitTimerPanel.Show))]
        [HarmonyPrefix]
        private static bool ShowPrefix(EFT.UI.BattleTimer.ExitTimerPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                if (__instance != null)
                {
                    __instance.transform.localScale = Vector3.zero;
                    __instance.gameObject.SetActive(false);
                }
                return false;
            }
            return true;
        }

        [HarmonyPatch(nameof(EFT.UI.BattleTimer.ExitTimerPanel.UpdateTimer))]
        [HarmonyPrefix]
        private static bool UpdateTimerPrefix(EFT.UI.BattleTimer.ExitTimerPanel __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                if (__instance != null)
                {
                    __instance.transform.localScale = Vector3.zero;
                    __instance.gameObject.SetActive(false);
                }
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.BattleUIPanelExtraction))]
    internal static class BattleUIPanelExtractionBlockerPatch
    {
        private static void HidePanel(EFT.UI.BattleUIPanelExtraction? inst)
        {
            if (inst == null) return;
            inst.transform.localScale = Vector3.zero;
            inst.gameObject.SetActive(false);
        }

        [HarmonyPatch(nameof(EFT.UI.BattleUIPanelExtraction.Show), new[] { typeof(string) })]
        [HarmonyPrefix]
        private static bool Show1Prefix(EFT.UI.BattleUIPanelExtraction __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive) { HidePanel(__instance); return false; }
            return true;
        }

        [HarmonyPatch(nameof(EFT.UI.BattleUIPanelExtraction.Show), new[] { typeof(string), typeof(float) })]
        [HarmonyPrefix]
        private static bool Show2Prefix(EFT.UI.BattleUIPanelExtraction __instance)
        {
            if (FastMenuPlugin.IsRaidUiActive) { HidePanel(__instance); return false; }
            return true;
        }

        [HarmonyPatch("Co_Countdown")]
        [HarmonyPrefix]
        private static bool CoCountdownPrefix(EFT.UI.BattleUIPanelExtraction __instance, ref System.Collections.IEnumerator __result)
        {
            if (FastMenuPlugin.IsRaidUiActive)
            {
                HidePanel(__instance);
                __result = EmptyCoroutine();
                return false;
            }
            return true;
        }

        private static System.Collections.IEnumerator EmptyCoroutine()
        {
            yield break;
        }
    }

    [HarmonyPatch(typeof(EFT.UI.PreloaderUI))]
    internal static class PreloaderUIOfferErrorBlockerPatch
    {
        private static bool ShouldSuppress(string? message)
        {
            if (!FastMenuPlugin.IsMenuActive) return false;
            if (CustomMedicineWindow.SuppressOfferErrors) return true;
            if (!string.IsNullOrEmpty(message) &&
                (message!.IndexOf("Unable to complete SSL connection", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("Cannot connect to destination host", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("Request timeout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("operation has timed out", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("Assortment update cooldown", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] Suppressed network/SSL error popup: {message}");
                return true;
            }
            if (CustomMedicineWindow.IsActiveOpen && !string.IsNullOrEmpty(message) &&
                (message.IndexOf("больше не существует", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("no longer exist", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("OfferNotFound", StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            return false;
        }

        [HarmonyPatch(nameof(EFT.UI.PreloaderUI.ShowCriticalErrorScreen))]
        [HarmonyPrefix]
        private static bool ShowCriticalErrorScreenPrefix(string message) => !ShouldSuppress(message);

        [HarmonyPatch(nameof(EFT.UI.PreloaderUI.ShowErrorScreen), typeof(string), typeof(string), typeof(Action))]
        [HarmonyPrefix]
        private static bool ShowErrorScreenPrefix(string message) => !ShouldSuppress(message);

        [HarmonyPatch(nameof(EFT.UI.PreloaderUI.ShowErrorScreen), typeof(string), typeof(Exception), typeof(Action))]
        [HarmonyPrefix]
        private static bool ShowErrorScreenExPrefix(Exception exception) => !ShouldSuppress(exception?.Message);
    }

    [HarmonyPatch(typeof(EFT.UI.ErrorScreen))]
    internal static class ErrorScreenCooldownBlockerPatch
    {
        [HarmonyPatch(nameof(EFT.UI.ErrorScreen.Show), typeof(string), typeof(string), typeof(float), typeof(EFT.UI.ErrorScreen.EButtonType), typeof(bool))]
        [HarmonyPrefix]
        private static bool ShowPrefix(string message)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            if (CustomMedicineWindow.SuppressOfferErrors) return false;
            if (!string.IsNullOrEmpty(message) &&
                (message.IndexOf("Assortment update cooldown", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("Unable to complete SSL connection", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("Cannot connect to destination host", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("Request timeout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 message.IndexOf("operation has timed out", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] Suppressed ErrorScreen popup: {message}");
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(EFT.Communications.NotificationManager), nameof(EFT.Communications.NotificationManager.DisplayNotification))]
    internal static class HideoutNotificationSuppressPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(EFT.Communications.Notification notification)
        {
            if (!FastMenuPlugin.IsMenuActive || notification == null) return true;
            if (notification is EFT.Communications.HideoutNotification ||
                notification is EFT.Communications.HideoutItemNotification ||
                notification is EFT.Communications.HideoutAreaNotification)
            {
                return false;
            }
            return true;
        }
    }

    // Allow modifying/equipping weapons without vital parts out-of-raid (and in-raid when in-raid modding bypass is active)
    [HarmonyPatch(typeof(EFT.InventoryLogic.ItemManipulator), "CheckMissingParts")]
    internal static class OutOfRaidEquippedWeaponModdingPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(ref EFT.InventoryLogic.Slot.MissingVitalPartsError? error, ref bool __result)
        {
            if (!FastMenuPlugin.IsMenuActive) return true;
            if (CustomDragState.IsActuallyInRaid && !CustomDragState.CanBypassInRaidModdingLock(CustomDragState.InvController))
                return true;
            error = null;
            __result = true;
            return false;
        }
    }

    // Bypass Mod.CanBeMoved's in-raid / RaidModdable / Slot.Required lock when in-raid modding is enabled
    [HarmonyPatch(typeof(EFT.InventoryLogic.Mod), nameof(EFT.InventoryLogic.Mod.CanBeMoved))]
    internal static class InRaidModCanBeMovedPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(EFT.InventoryLogic.Mod __instance, ref Diz.LanguageExtensions.Option<bool> __result)
        {
            if (!FastMenuPlugin.IsMenuActive || !CustomDragState.IsActuallyInRaid) return true;
            if (!CustomDragState.CanBypassInRaidModdingLock(CustomDragState.InvController)) return true;
            if (__instance?.Parent?.Container is EFT.InventoryLogic.Slot srcSlot && srcSlot.Locked) return true;
            __result = true;
            return false;
        }
    }

    // Bypass MovePathCheck's in-raid / RaidModdable / Slot.Required lock while still enforcing DestinationCheck
    [HarmonyPatch(typeof(EFT.InventoryLogic.ItemManipulator), "MovePathCheck")]
    internal static class InRaidMovePathCheckPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(
            EFT.InventoryLogic.Item item,
            EFT.InventoryLogic.ItemAddress to,
            EFT.InventoryLogic.ItemController itemController,
            ref Diz.LanguageExtensions.Option<Diz.LanguageExtensions.None> __result)
        {
            if (!FastMenuPlugin.IsMenuActive || !CustomDragState.IsActuallyInRaid) return true;
            if (!CustomDragState.CanBypassInRaidModdingLock(CustomDragState.InvController)) return true;

            var srcSlot = item?.Parent?.Container as EFT.InventoryLogic.Slot;
            var dstSlot = to?.Container as EFT.InventoryLogic.Slot;
            bool touchesWeaponMod =
                item is EFT.InventoryLogic.Mod ||
                (srcSlot != null && (srcSlot.ParentItem is EFT.InventoryLogic.Weapon || srcSlot.ParentItem is EFT.InventoryLogic.Mod)) ||
                (dstSlot != null && (dstSlot.ParentItem is EFT.InventoryLogic.Weapon || dstSlot.ParentItem is EFT.InventoryLogic.Mod));
            if (!touchesWeaponMod) return true;
            if ((srcSlot != null && srcSlot.Locked) || (dstSlot != null && dstSlot.Locked)) return true;
            if (to?.Container?.ID == "Dogtag") return true;

            var destRes = EFT.InventoryLogic.ItemManipulator.DestinationCheck(item!.Parent, to, itemController);
            __result = destRes.Failed
                ? (Diz.LanguageExtensions.Option<Diz.LanguageExtensions.None>)destRes.Error
                : Diz.LanguageExtensions.None._;
            return false;
        }
    }

    // Memory cleanup optimization adapted from SPT Speedups (author: Kaz)
    [HarmonyPatch(typeof(InGameMemoryManagement), nameof(InGameMemoryManagement.Collect),
        new[] { typeof(int), typeof(GCCollectionMode), typeof(bool), typeof(bool), typeof(bool) })]
    internal static class MemoryCleanupOptimizationPatch
    {
        private static float _lastCleanupTime = -999f;
        private static long _lastHeapBytes;

        [HarmonyPrefix]
        private static bool Prefix(bool force, ref float __result)
        {
            if (!FastMenuPlugin.IsMenuActive || !(FastMenuPlugin.EnableMemoryCleanupOptimization?.Value ?? true))
                return true;

            float now = UnityEngine.Time.realtimeSinceStartup;
            long currentHeap = GC.GetTotalMemory(false);
            if (!force && now - _lastCleanupTime < 60f && (currentHeap - _lastHeapBytes) < 256L * 1024L * 1024L)
            {
                InGameMemoryManagement.GCEnabled = true;
                __result = 0f;
                return false;
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            GC.Collect();
            sw.Stop();
            _lastCleanupTime = now;
            _lastHeapBytes = GC.GetTotalMemory(false);
            InGameMemoryManagement.GCEnabled = true;
            __result = (float)sw.Elapsed.TotalMilliseconds;
            return false;
        }
    }
}
