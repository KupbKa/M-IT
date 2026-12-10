using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.Quests;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal static class DevModeState
    {
        public static bool GodMode;
        public static bool NoHungerDehydration;
        public static bool InfiniteStamina;
        public static bool NoOverweight;
    }

    [HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.ApplyDamage))]
    internal static class DevGodModeApplyDamagePatch
    {
        private static bool Prefix(ActiveHealthController __instance, EDamageType damageType, ref float __result)
        {
            if (!DevModeState.GodMode && !DevModeState.NoHungerDehydration) return true;
            if (!DevPlayerHelper.IsLocalPlayerHealth(__instance)) return true;

            if (DevModeState.GodMode)
            {
                __result = 0f;
                return false;
            }

            if (DevModeState.NoHungerDehydration &&
                (damageType == EDamageType.Dehydration || damageType == EDamageType.Exhaustion))
            {
                __result = 0f;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.DestroyBodyPart))]
    internal static class DevGodModeDestroyPartPatch
    {
        private static bool Prefix(ActiveHealthController __instance)
        {
            if (!DevModeState.GodMode) return true;
            return !DevPlayerHelper.IsLocalPlayerHealth(__instance);
        }
    }

    [HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.Kill))]
    internal static class DevGodModeKillPatch
    {
        private static bool Prefix(ActiveHealthController __instance)
        {
            if (!DevModeState.GodMode) return true;
            return !DevPlayerHelper.IsLocalPlayerHealth(__instance);
        }
    }

    [HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.ChangeEnergy))]
    internal static class DevNoHungerPatch
    {
        private static bool Prefix(ActiveHealthController __instance, ref float value)
        {
            if (!DevModeState.NoHungerDehydration) return true;
            if (!DevPlayerHelper.IsLocalPlayerHealth(__instance)) return true;
            if (value < 0f) return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.ChangeHydration))]
    internal static class DevNoDehydrationPatch
    {
        private static bool Prefix(ActiveHealthController __instance, ref float value)
        {
            if (!DevModeState.NoHungerDehydration) return true;
            if (!DevPlayerHelper.IsLocalPlayerHealth(__instance)) return true;
            if (value < 0f) return false;
            return true;
        }
    }

    internal static class DevPlayerHelper
    {
        public static Player? GetLocalPlayer()
        {
            if (!Singleton<GameWorld>.Instantiated) return null;
            return Singleton<GameWorld>.Instance?.MainPlayer;
        }

        public static bool IsLocalPlayerHealth(ActiveHealthController hc)
        {
            if (hc == null) return false;
            var p = GetLocalPlayer();
            return p != null && ReferenceEquals(p.HealthController, hc);
        }

        public static void TickPerFrame()
        {
            if (!DevModeState.InfiniteStamina && !DevModeState.NoOverweight) return;
            var p = GetLocalPlayer();
            if (p == null) return;
            var phys = p.Physical;
            if (phys == null) return;

            if (DevModeState.InfiniteStamina)
            {
                if (phys.Stamina != null)
                {
                    phys.Stamina.Current = phys.Stamina.TotalCapacity.Value;
                    phys.Stamina.Overuse = 0f;
                }
                if (phys.HandsStamina != null)
                {
                    phys.HandsStamina.Current = phys.HandsStamina.TotalCapacity.Value;
                    phys.HandsStamina.Overuse = 0f;
                }
            }
            if (DevModeState.NoOverweight)
            {
                phys.Overweight = 0f;
                phys.WalkOverweight = 0f;
                phys.SprintOverweight = 0f;
                phys.WalkSpeedLimit = 1f;
            }
        }

        public static string HealLocalPlayerFull()
        {
            var p = GetLocalPlayer();
            if (p == null) return "Персонаж сейчас не в рейде.";
            if (p.HealthController is ActiveHealthController ahc)
            {
                ahc.RestoreFullHealth();
                ahc.ChangeEnergy(100f);
                ahc.ChangeHydration(100f);
                return "Здоровье, энергия и вода полностью восстановлены!";
            }
            return "Не удалось получить контроллер здоровья.";
        }
    }

    internal sealed class DevToolsDragBar : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        public RectTransform TargetWindow = null!;
        private Vector2 _offset;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (TargetWindow == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                TargetWindow.parent as RectTransform, eventData.position, eventData.pressEventCamera, out var localPt);
            _offset = TargetWindow.anchoredPosition - localPt;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (TargetWindow == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                TargetWindow.parent as RectTransform, eventData.position, eventData.pressEventCamera, out var localPt);
            TargetWindow.anchoredPosition = localPt + _offset;
        }
    }

    internal class DevToolsOverlay : MonoBehaviour
    {
        private static DevToolsOverlay? _instance;
        private Canvas _canvas = null!;
        private GameObject _windowGo = null!;
        private RectTransform _windowRt = null!;
        private TMP_FontAsset? _font;

        private TextMeshProUGUI _statusLbl = null!;
        private TextMeshProUGUI _godCheckLbl = null!;
        private TextMeshProUGUI _hungerCheckLbl = null!;
        private TextMeshProUGUI _staminaCheckLbl = null!;
        private TextMeshProUGUI _weightCheckLbl = null!;

        private TextMeshProUGUI _hideoutRoomLbl = null!;
        private TextMeshProUGUI _playerLevelLbl = null!;
        private RectTransform _skillsContainer = null!;
        private bool _skillsExpanded;
        private TextMeshProUGUI _skillsToggleBtnLbl = null!;
        private TextMeshProUGUI _questHeaderLbl = null!;
        private RectTransform _questTasksContainer = null!;
        private TextMeshProUGUI _menuProfCheckLbl = null!;

        private float _nextContextRefresh;
        private string _lastContextKey = "";

        private const string RubTpl = "5449016a4bdc2d6f028b456f";
        private const string UsdTpl = "5696686a4bdc2da3298b456a";
        private const string EurTpl = "569668774bdc2da2298b4568";

        public static void HideIfOpen()
        {
            if (_instance != null && _instance._windowGo != null && _instance._windowGo.activeSelf)
                _instance._windowGo.SetActive(false);
        }

        public static void Toggle()
        {
            if (_instance == null)
            {
                var go = new GameObject("FastMenu_DevToolsOverlay");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<DevToolsOverlay>();
                _instance.BuildUI();
                _instance._windowGo.SetActive(true);
                _instance.RefreshState();
                return;
            }

            bool next = !_instance._windowGo.activeSelf;
            _instance._windowGo.SetActive(next);
            if (next)
            {
                _instance._windowGo.transform.SetAsLastSibling();
                _instance.RefreshState(true);
            }
        }

        private void Update()
        {
            if (_windowGo != null && _windowGo.activeSelf && Time.unscaledTime >= _nextContextRefresh)
            {
                _nextContextRefresh = Time.unscaledTime + 0.35f;
                RefreshState(false);
            }
        }

        private void BuildUI()
        {
            _font = FastMenuWidgets.GetTarkovFont();

            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32500;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            FastMenuWidgets.ApplyAdaptiveCanvasScale(scaler);
            gameObject.AddComponent<GraphicRaycaster>();

            // Полупрозрачное окно, которое можно двигать за шапку и закрыть крестиком
            _windowGo = FastMenuWidgets.CreatePanel("DevWindow", transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.055f, 0.062f, 0.075f, 0.86f), new Color(0.45f, 0.42f, 0.30f, 0.95f));
            _windowRt = _windowGo.GetComponent<RectTransform>();
            _windowRt.sizeDelta = new Vector2(520f, 710f);
            _windowRt.anchoredPosition = new Vector2(0f, 0f);

            // Шапка (перетаскивание + заголовок + крестик X)
            var header = FastMenuWidgets.CreatePanel("DevHeader", _windowGo.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Color(0.09f, 0.10f, 0.12f, 0.95f), FastMenuWidgets.BorderOlive);
            var hrt = header.GetComponent<RectTransform>();
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.offsetMin = new Vector2(0f, -38f);
            hrt.offsetMax = new Vector2(0f, 0f);
            var drag = header.AddComponent<DevToolsDragBar>();
            drag.TargetWindow = _windowRt;

            var closeBtn = FastMenuWidgets.CreateButton(header.transform, _font, "✕", 14f,
                FastMenuWidgets.BtnDanger, Color.white, () => _windowGo.SetActive(false));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.91f, 0.12f);
            crt.anchorMax = new Vector2(0.985f, 0.88f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            // Панель вкладок: [ Читы ] [ Быстрый тест ] [ Тесты / Диагн. ]
            var tabBar = FastMenuWidgets.CreateRect("DevTabBar", _windowGo.transform,
                new Vector2(0.02f, 0.892f), new Vector2(0.98f, 0.938f), Color.clear);
            var thlg = tabBar.AddComponent<HorizontalLayoutGroup>();
            thlg.spacing = 6f;
            thlg.childControlWidth = true;
            thlg.childControlHeight = true;
            thlg.childForceExpandWidth = true;

            // Прокручиваемое тело окна
            var (scrollGo, body) = FastMenuWidgets.CreateVerticalScroll(_windowGo.transform, "DevBodyScroll");
            var scrt = scrollGo.GetComponent<RectTransform>();
            scrt.anchorMin = new Vector2(0.02f, 0.07f);
            scrt.anchorMax = new Vector2(0.98f, 0.886f);
            scrt.offsetMin = Vector2.zero;
            scrt.offsetMax = Vector2.zero;
            body.offsetMin = Vector2.zero;
            body.offsetMax = Vector2.zero;

            var vlg = body.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 6, 8);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = body.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform MakeTabContainer(string name)
            {
                var go = FastMenuWidgets.CreateRect(name, body, Vector2.zero, Vector2.one, Color.clear);
                var tvlg = go.AddComponent<VerticalLayoutGroup>();
                tvlg.spacing = 6f;
                tvlg.childControlWidth = true;
                tvlg.childControlHeight = true;
                tvlg.childForceExpandWidth = true;
                tvlg.childForceExpandHeight = false;
                go.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                return go.GetComponent<RectTransform>();
            }

            var cheatsBody = MakeTabContainer("TabCheatsBody");
            var quickTestBody = MakeTabContainer("TabQuickTestBody");
            var diagBody = MakeTabContainer("TabDiagBody");

            Button[] tabBtns = new Button[3];
            void SelectDevTab(int tabIdx)
            {
                cheatsBody.gameObject.SetActive(tabIdx == 0);
                quickTestBody.gameObject.SetActive(tabIdx == 1);
                diagBody.gameObject.SetActive(tabIdx == 2);
                for (int i = 0; i < 3; i++)
                {
                    if (tabBtns[i] == null) continue;
                    var img = tabBtns[i].GetComponent<Image>();
                    var txt = tabBtns[i].GetComponentInChildren<TextMeshProUGUI>();
                    if (img != null) img.color = (i == tabIdx) ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                    if (txt != null) txt.color = (i == tabIdx) ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige;
                }
            }

            tabBtns[0] = FastMenuWidgets.CreateButton(tabBar.transform, _font, "Читы", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => SelectDevTab(0));
            tabBtns[1] = FastMenuWidgets.CreateButton(tabBar.transform, _font, "Быстрый тест", 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => SelectDevTab(1));
            tabBtns[2] = FastMenuWidgets.CreateButton(tabBar.transform, _font, "Тесты / Диагн.", 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => SelectDevTab(2));
            SelectDevTab(0);

            // --- 1. ДЕНЬГИ ---
            AddSectionHeader(cheatsBody, "ДЕНЬГИ (В СХРОН)");
            var moneyRow = FastMenuWidgets.CreateRect("MoneyRow", cheatsBody, Vector2.zero, Vector2.one, Color.clear);
            moneyRow.AddComponent<LayoutElement>().preferredHeight = 32f;
            var hlgMoney = moneyRow.AddComponent<HorizontalLayoutGroup>();
            hlgMoney.spacing = 6f;
            hlgMoney.childControlWidth = true;
            hlgMoney.childControlHeight = true;
            hlgMoney.childForceExpandWidth = true;

            FastMenuWidgets.CreateButton(moneyRow.transform, _font, "+1 000 000 ₽", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, () => GiveMoneyAsync(RubTpl, 1_000_000, "₽"));
            FastMenuWidgets.CreateButton(moneyRow.transform, _font, "+50 000 $", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, () => GiveMoneyAsync(UsdTpl, 50_000, "$"));
            FastMenuWidgets.CreateButton(moneyRow.transform, _font, "+50 000 €", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, () => GiveMoneyAsync(EurTpl, 50_000, "€"));

            // --- 2. ВЫЖИВАНИЕ И БОЙ ---
            AddSectionHeader(cheatsBody, "ПЕРСОНАЖ И РЕЙД");
            _godCheckLbl = AddToggleRow(cheatsBody, "Бессмертие (God Mode)", () =>
            {
                DevModeState.GodMode = !DevModeState.GodMode;
                RefreshToggleLabels();
                SetStatus(DevModeState.GodMode ? "Бессмертие ВКЛЮЧЕНО." : "Бессмертие ВЫКЛЮЧЕНО.");
            });

            _hungerCheckLbl = AddToggleRow(cheatsBody, "  └ Не умирать от голода и воды", () =>
            {
                DevModeState.NoHungerDehydration = !DevModeState.NoHungerDehydration;
                RefreshToggleLabels();
                SetStatus(DevModeState.NoHungerDehydration ? "Защита от голода и воды ВКЛЮЧЕНА." : "Голод и вода работают как обычно.");
            });

            _staminaCheckLbl = AddToggleRow(cheatsBody, "Бесконечная выносливость", () =>
            {
                DevModeState.InfiniteStamina = !DevModeState.InfiniteStamina;
                RefreshToggleLabels();
                SetStatus(DevModeState.InfiniteStamina ? "Бесконечная выносливость ВКЛЮЧЕНА." : "Выносливость работает как обычно.");
            });

            _weightCheckLbl = AddToggleRow(cheatsBody, "Без перегруза", () =>
            {
                DevModeState.NoOverweight = !DevModeState.NoOverweight;
                RefreshToggleLabels();
                SetStatus(DevModeState.NoOverweight ? "Перегруз ОТКЛЮЧЁН." : "Перегруз работает как обычно.");
            });

            var healRow = FastMenuWidgets.CreateRect("HealRaidRow", cheatsBody, Vector2.zero, Vector2.one, Color.clear);
            healRow.AddComponent<LayoutElement>().preferredHeight = 30f;
            var hlgHeal = healRow.AddComponent<HorizontalLayoutGroup>();
            hlgHeal.spacing = 6f;
            hlgHeal.childControlWidth = true;
            hlgHeal.childControlHeight = true;
            hlgHeal.childForceExpandWidth = true;
            FastMenuWidgets.CreateButton(healRow.transform, _font, "Вылечить всё в рейде", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => SetStatus(DevPlayerHelper.HealLocalPlayerFull()));

            // --- 2b. УРОВЕНЬ И НАВЫКИ ---
            AddSectionHeader(cheatsBody, "УРОВЕНЬ И НАВЫКИ");
            var lvlRow = FastMenuWidgets.CreateRect("PlayerLevelRow", cheatsBody, Vector2.zero, Vector2.one, Color.clear);
            lvlRow.AddComponent<LayoutElement>().preferredHeight = 30f;
            _playerLevelLbl = FastMenuWidgets.CreateText(lvlRow.transform, _font, "Уровень игрока: --", 12.5f,
                new Vector2(0.01f, 0f), new Vector2(0.56f, 1f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);

            var lvl1Btn = FastMenuWidgets.CreateButton(lvlRow.transform, _font, "+1 Ур.", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => AddPlayerLevel(1));
            var l1rt = lvl1Btn.GetComponent<RectTransform>();
            l1rt.anchorMin = new Vector2(0.57f, 0.06f);
            l1rt.anchorMax = new Vector2(0.77f, 0.94f);
            l1rt.offsetMin = Vector2.zero;
            l1rt.offsetMax = Vector2.zero;

            var lvl5Btn = FastMenuWidgets.CreateButton(lvlRow.transform, _font, "+5 Ур.", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, () => AddPlayerLevel(5));
            var l5rt = lvl5Btn.GetComponent<RectTransform>();
            l5rt.anchorMin = new Vector2(0.79f, 0.06f);
            l5rt.anchorMax = new Vector2(0.99f, 0.94f);
            l5rt.offsetMin = Vector2.zero;
            l5rt.offsetMax = Vector2.zero;

            var skillsHdrRow = FastMenuWidgets.CreateRect("SkillsHdrRow", cheatsBody, Vector2.zero, Vector2.one, Color.clear);
            skillsHdrRow.AddComponent<LayoutElement>().preferredHeight = 28f;
            var skToggleBtn = FastMenuWidgets.CreateButton(skillsHdrRow.transform, _font, "▶ Навыки персонажа", 12f,
                new Color(0.11f, 0.12f, 0.14f, 0.90f), FastMenuWidgets.TextBeige, () =>
                {
                    _skillsExpanded = !_skillsExpanded;
                    RebuildSkillsList();
                });
            _skillsToggleBtnLbl = skToggleBtn.GetComponentInChildren<TextMeshProUGUI>();
            _skillsToggleBtnLbl.alignment = TextAlignmentOptions.MidlineLeft;
            _skillsToggleBtnLbl.margin = new Vector4(8f, 0f, 8f, 0f);
            var stbrt = skToggleBtn.GetComponent<RectTransform>();
            stbrt.anchorMin = new Vector2(0f, 0.04f);
            stbrt.anchorMax = new Vector2(0.72f, 0.96f);
            stbrt.offsetMin = Vector2.zero;
            stbrt.offsetMax = Vector2.zero;

            var allMaxBtn = FastMenuWidgets.CreateButton(skillsHdrRow.transform, _font, "Все: 51", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, MaxAllSkills);
            var amrt = allMaxBtn.GetComponent<RectTransform>();
            amrt.anchorMin = new Vector2(0.74f, 0.04f);
            amrt.anchorMax = new Vector2(0.99f, 0.96f);
            amrt.offsetMin = Vector2.zero;
            amrt.offsetMax = Vector2.zero;

            var skContGo = FastMenuWidgets.CreateRect("DevSkillsList", cheatsBody, Vector2.zero, Vector2.one, Color.clear);
            _skillsContainer = skContGo.GetComponent<RectTransform>();
            var skvlg = skContGo.AddComponent<VerticalLayoutGroup>();
            skvlg.spacing = 3f;
            skvlg.childControlWidth = true;
            skvlg.childControlHeight = true;
            skvlg.childForceExpandWidth = true;
            skvlg.childForceExpandHeight = false;
            skContGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // --- 3. УБЕЖИЩЕ ---
            AddSectionHeader(cheatsBody, "УБЕЖИЩЕ (ОТКРЫТАЯ КОМНАТА)");
            _hideoutRoomLbl = FastMenuWidgets.CreateText(cheatsBody, _font, "Откройте комнату в Убежище", 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _hideoutRoomLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            var hideRow = FastMenuWidgets.CreateRect("HideoutDevRow", cheatsBody, Vector2.zero, Vector2.one, Color.clear);
            hideRow.AddComponent<LayoutElement>().preferredHeight = 32f;
            var hlgHide = hideRow.AddComponent<HorizontalLayoutGroup>();
            hlgHide.spacing = 6f;
            hlgHide.childControlWidth = true;
            hlgHide.childControlHeight = true;
            hlgHide.childForceExpandWidth = true;

            FastMenuWidgets.CreateButton(hideRow.transform, _font, "Мгновенный крафт", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    var hv = CustomHideoutView.ActiveInstance;
                    SetStatus(hv != null ? hv.DevInstantCraftCurrentArea() : "Раздел Убежище не открыт.");
                });
            FastMenuWidgets.CreateButton(hideRow.transform, _font, "Мгновенное строительство", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, () =>
                {
                    var hv = CustomHideoutView.ActiveInstance;
                    SetStatus(hv != null ? hv.DevInstantBuildCurrentArea() : "Раздел Убежище не открыт.");
                });

            // --- 3.5 ТЕСТЫ / ДИАГНОСТИКА (ВКЛАДКА 3) ---
            AddSectionHeader(diagBody, "ДИАГНОСТИКА ИНТЕРФЕЙСА И РЕЙДА");
            var raidToolsRow = FastMenuWidgets.CreateRect("RaidToolsRow", diagBody, Vector2.zero, Vector2.one, Color.clear);
            raidToolsRow.AddComponent<LayoutElement>().preferredHeight = 30f;
            var hlgRaid = raidToolsRow.AddComponent<HorizontalLayoutGroup>();
            hlgRaid.spacing = 6f;
            hlgRaid.childControlWidth = true;
            hlgRaid.childControlHeight = true;
            hlgRaid.childForceExpandWidth = true;

            FastMenuWidgets.CreateButton(raidToolsRow.transform, _font, "Обновить интерфейс", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    CustomDragState.OnStashRefreshRequested?.Invoke();
                    CustomDragState.OnRefreshRequested?.Invoke();
                    RefreshState(true);
                    SetStatus("Интерфейс обновлён.");
                });
            FastMenuWidgets.CreateButton(raidToolsRow.transform, _font, "Тест лута на полу", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    InRaidInventoryHUD.TriggerFloorVicinityDiagnostic();
                    SetStatus("Тест лута на полу запущен (см. D:\\SPT\\floor_diag.txt)");
                });
            FastMenuWidgets.CreateButton(raidToolsRow.transform, _font, "Тест схрон/торговцы", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                {
                    _ = RunMenuTraderDiagAsync();
                    SetStatus("Тест торговцев и страховки запущен (см. D:\\SPT\\menu_diag.txt)");
                });

            AddSectionHeader(diagBody, "СТРЕСС-ТЕСТ И ПРОФАЙЛЕР МЕНЮ");
            var stressRow = FastMenuWidgets.CreateRect("StressDevRow", diagBody, Vector2.zero, Vector2.one, Color.clear);
            stressRow.AddComponent<LayoutElement>().preferredHeight = 32f;
            var hlgStress = stressRow.AddComponent<HorizontalLayoutGroup>();
            hlgStress.spacing = 6f;
            hlgStress.childControlWidth = true;
            hlgStress.childControlHeight = true;
            hlgStress.childForceExpandWidth = true;

            FastMenuWidgets.CreateButton(stressRow.transform, _font, "Забить профиль (кейсы+квесты)", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, SeedHeavyProfileStressTest);
            FastMenuWidgets.CreateButton(stressRow.transform, _font, "Бенчмарк лагов (мс + GC)", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, RunMenuLagBenchmark);

            _menuProfCheckLbl = AddToggleRow(diagBody, "Профайлер Update() в лог", () =>
            {
                FastMenuUI.EnableMenuProfiler = !FastMenuUI.EnableMenuProfiler;
                RefreshToggleLabels();
                SetStatus(FastMenuUI.EnableMenuProfiler
                    ? "Профайлер меню ВКЛ (смотри BepInEx/LogOutput.log)"
                    : "Профайлер меню ВЫКЛ");
            });

            var scaleRow = FastMenuWidgets.CreateRect("UiScalePreviewRow", diagBody, Vector2.zero, Vector2.one, Color.clear);
            scaleRow.AddComponent<LayoutElement>().preferredHeight = 32f;
            var hlgScale = scaleRow.AddComponent<HorizontalLayoutGroup>();
            hlgScale.spacing = 4f;
            hlgScale.childControlWidth = true;
            hlgScale.childControlHeight = true;
            hlgScale.childForceExpandWidth = true;

            void ApplySimulatedMonitor(float simW, float simH, string title, bool shrinkAllSides = false)
            {
                var oldSim = GameObject.Find("DevMonitorSimBars");
                if (oldSim != null) Destroy(oldSim);

                Vector2 aMin = Vector2.zero;
                Vector2 aMax = Vector2.one;

                float scrW = Math.Max(1f, Screen.width);
                float scrH = Math.Max(1f, Screen.height);
                float scrAspect = scrW / scrH;
                float simAspect = simW / Math.Max(1f, simH);

                if (shrinkAllSides)
                {
                    float rx = Mathf.Clamp(simW / scrW, 0.35f, 1f);
                    float ry = Mathf.Clamp(simH / scrH, 0.35f, 1f);
                    aMin = new Vector2((1f - rx) * 0.5f, (1f - ry) * 0.5f);
                    aMax = new Vector2(1f - (1f - rx) * 0.5f, 1f - (1f - ry) * 0.5f);
                }
                else if (simAspect > scrAspect + 0.01f)
                {
                    float keepH = Mathf.Clamp(scrAspect / simAspect, 0.25f, 1f);
                    float padY = (1f - keepH) * 0.5f;
                    aMin = new Vector2(0f, padY);
                    aMax = new Vector2(1f, 1f - padY);
                }
                else if (simAspect < scrAspect - 0.01f)
                {
                    float keepW = Mathf.Clamp(simAspect / scrAspect, 0.25f, 1f);
                    float padX = (1f - keepW) * 0.5f;
                    aMin = new Vector2(padX, 0f);
                    aMax = new Vector2(1f - padX, 1f);
                }

                FastMenuUI.SetDevViewportBounds(aMin, aMax);

                foreach (var sc in Resources.FindObjectsOfTypeAll<CanvasScaler>())
                {
                    if (sc == null || sc.gameObject == null || !sc.gameObject.scene.IsValid()) continue;
                    sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    sc.referenceResolution = new Vector2(simW, simH);
                    sc.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                }

                if (aMin != Vector2.zero || aMax != Vector2.one)
                {
                    var barsGo = new GameObject("DevMonitorSimBars", typeof(Canvas));
                    DontDestroyOnLoad(barsGo);
                    var bc = barsGo.GetComponent<Canvas>();
                    bc.renderMode = RenderMode.ScreenSpaceOverlay;
                    bc.sortingOrder = 32500;

                    void AddBar(string name, Vector2 min, Vector2 max)
                    {
                        if (max.x <= min.x || max.y <= min.y) return;
                        var b = FastMenuWidgets.CreateRect(name, barsGo.transform, min, max, Color.black);
                        var img = b.GetComponent<Image>();
                        if (img != null) img.raycastTarget = false;
                    }
                    AddBar("TopBar", new Vector2(0f, aMax.y), new Vector2(1f, 1f));
                    AddBar("BottomBar", new Vector2(0f, 0f), new Vector2(1f, aMin.y));
                    AddBar("LeftBar", new Vector2(0f, aMin.y), new Vector2(aMin.x, aMax.y));
                    AddBar("RightBar", new Vector2(aMax.x, aMin.y), new Vector2(1f, aMax.y));
                }

                SetStatus($"Имитация экрана: {title} ({simW:0}x{simH:0})");
            }

            FastMenuWidgets.CreateButton(scaleRow.transform, _font, "16:9 (Норма)", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () => ApplySimulatedMonitor(1920f, 1080f, "16:9 Норма"));
            FastMenuWidgets.CreateButton(scaleRow.transform, _font, "21:9 (Полосы)", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => ApplySimulatedMonitor(2560f, 1080f, "21:9 Ультраширокий"));
            FastMenuWidgets.CreateButton(scaleRow.transform, _font, "4:3 (Полосы)", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => ApplySimulatedMonitor(1440f, 1080f, "4:3 Квадратный"));
            FastMenuWidgets.CreateButton(scaleRow.transform, _font, "720p (Рамка)", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => ApplySimulatedMonitor(1280f, 720f, "720p Малый", shrinkAllSides: true));

            // --- 3.5 РАСКЛАДКА КАРМАНОВ РАЗГРУЗОК И СУМОК ---
            AddSectionHeader(diagBody, "РАСКЛАДКА КАРМАНОВ РАЗГРУЗОК / СУМОК");
            var rigRow = FastMenuWidgets.CreateRect("RigLayoutRow", diagBody, Vector2.zero, Vector2.one, Color.clear);
            rigRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;
            var rhlg = rigRow.AddComponent<HorizontalLayoutGroup>();
            rhlg.spacing = 6f;
            rhlg.childControlWidth = true;
            rhlg.childControlHeight = true;
            rhlg.childForceExpandWidth = false;
            rhlg.childForceExpandHeight = true;

            TextMeshProUGUI? rigModeBtnTxt = null;
            var rigModeBtn = FastMenuWidgets.CreateButton(rigRow.transform, _font,
                $"Режим раскладки: {FastMenuWidgets.GetRigGridLayoutModeName()}", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    FastMenuWidgets.CycleRigGridLayoutMode();
                    string modeName = FastMenuWidgets.GetRigGridLayoutModeName();
                    if (rigModeBtnTxt != null)
                        rigModeBtnTxt.text = $"Режим раскладки: {modeName}";
                    CustomDragState.OnRefreshRequested?.Invoke();
                    CustomInspectWindow.RefreshAllOpen();
                    SetStatus($"Раскладка разгрузок: {modeName} (отступ {FastMenuWidgets.RigGridGapPx:0}px)");
                });
            rigModeBtnTxt = rigModeBtn.GetComponentInChildren<TextMeshProUGUI>();
            var rble = rigModeBtn.gameObject.AddComponent<LayoutElement>();
            rble.flexibleWidth = 1f;

            var gapInput = FastMenuWidgets.CreateInputField(rigRow.transform, _font, ((int)FastMenuWidgets.RigGridGapPx).ToString(), 12.5f,
                Vector2.zero, Vector2.one);
            gapInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            gapInput.SetTextWithoutNotify(((int)FastMenuWidgets.RigGridGapPx).ToString());
            if (gapInput.textComponent != null)
            {
                gapInput.textComponent.alignment = TextAlignmentOptions.Center;
                gapInput.textComponent.color = FastMenuWidgets.TextGold;
            }
            var gile = gapInput.gameObject.AddComponent<LayoutElement>();
            gile.preferredWidth = 64f;
            gile.minWidth = 64f;
            gapInput.onEndEdit.AddListener(val =>
            {
                if (int.TryParse(val, out int px))
                {
                    px = Mathf.Clamp(px, 0, 32);
                    FastMenuWidgets.RigGridGapPx = px;
                    gapInput.SetTextWithoutNotify(px.ToString());
                    CustomDragState.OnRefreshRequested?.Invoke();
                    CustomInspectWindow.RefreshAllOpen();
                    SetStatus($"Расстояние между кусочками: {px} px");
                }
                else
                {
                    gapInput.SetTextWithoutNotify(((int)FastMenuWidgets.RigGridGapPx).ToString());
                }
            });

            var diagBtn = FastMenuWidgets.CreateButton(diagBody, _font, "ПРОВЕРКА СИСТЕМ (ДИАГНОСТИКА В ЛОГ)", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, RunSystemDiagnostics);
            diagBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;

            var undressDiagBtn = FastMenuWidgets.CreateButton(diagBody, _font, "ТЕСТ СНЯТИЯ ЭКИПИРОВКИ (В ЛОГ)", 12.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, RunUndressDiagnostics);
            undressDiagBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;

            AddSectionHeader(diagBody, "ЗАПИСЬ НОВЫХ ТОЧЕК В РЕЙДЕ");
            var ptsRow = FastMenuWidgets.CreateRect("DevRaidPointsRow", diagBody, Vector2.zero, Vector2.one, Color.clear);
            ptsRow.AddComponent<LayoutElement>().preferredHeight = 30f;
            var phlg = ptsRow.AddComponent<HorizontalLayoutGroup>();
            phlg.spacing = 6f;
            phlg.childControlWidth = true;
            phlg.childControlHeight = true;
            phlg.childForceExpandWidth = true;

            FastMenuWidgets.CreateButton(ptsRow.transform, _font, "Записать точку в рейде", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, RecordRaidPoint);
            FastMenuWidgets.CreateButton(ptsRow.transform, _font, "Очистить точки", 12f,
                FastMenuWidgets.BtnDanger, Color.white, ClearRecordedRaidPoints);

            // --- БЫСТРЫЙ ТЕСТ (ВКЛАДКА 2 — СРЕДНЯЯ) ---
            AddSectionHeader(quickTestBody, "АККАУНТ И АВТОТЕСТ МЕНЮ");
            int nextTestNum = GetNextTestAccountNumber();
            var accRow = FastMenuWidgets.CreateRect("DevQuickMenuRow", quickTestBody, Vector2.zero, Vector2.one, Color.clear);
            accRow.AddComponent<LayoutElement>().preferredHeight = 32f;
            var ahlg = accRow.AddComponent<HorizontalLayoutGroup>();
            ahlg.spacing = 6f;
            ahlg.childControlWidth = true;
            ahlg.childControlHeight = true;
            ahlg.childForceExpandWidth = true;

            TextMeshProUGUI? accBtnTxt = null;
            var accBtn = FastMenuWidgets.CreateButton(accRow.transform, _font,
                $"Создать аккаунт Standard: TestPlayer_{nextTestNum}", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, () =>
                {
                    _ = CreateTestStandardAccountAsync(txt =>
                    {
                        if (accBtnTxt != null) accBtnTxt.text = txt;
                    });
                });
            accBtnTxt = accBtn.GetComponentInChildren<TextMeshProUGUI>();

            FastMenuWidgets.CreateButton(accRow.transform, _font, "Автотест меню (до рейда)", 11.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    _ = DevMenuAutotest.RunFullMenuAutotestAsync(SetStatus);
                });
            FastMenuWidgets.CreateButton(accRow.transform, _font, "Автотест после рейда", 11.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, () =>
                {
                    _ = DevMenuAutotest.RunPostRaidAutotestAsync(SetStatus);
                });

            AddSectionHeader(quickTestBody, "ЭПИЦЕНТР: ТОЧКИ МАРШРУТА И ВЫХОДЫ");
            var tpRow1 = FastMenuWidgets.CreateRect("DevTpRow1", quickTestBody, Vector2.zero, Vector2.one, Color.clear);
            tpRow1.AddComponent<LayoutElement>().preferredHeight = 30f;
            var tp1Hlg = tpRow1.AddComponent<HorizontalLayoutGroup>();
            tp1Hlg.spacing = 6f;
            tp1Hlg.childControlWidth = true;
            tp1Hlg.childControlHeight = true;
            tp1Hlg.childForceExpandWidth = true;

            FastMenuWidgets.CreateButton(tpRow1.transform, _font, "1. Труп с ключом", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige,
                () => TeleportPlayer(new Vector3(-59.421f, 24.227f, 28.337f), -186.3f, "Труп с ключом"));
            FastMenuWidgets.CreateButton(tpRow1.transform, _font, "2. Квестовая дверь", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige,
                () => TeleportPlayer(new Vector3(-17.346f, 29.725f, 59.590f), 177.1f, "Квестовая дверь"));
            FastMenuWidgets.CreateButton(tpRow1.transform, _font, "3. Медицина (FIR)", 12f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, TeleportToNearestMedicalLoot);

            var tpRow2 = FastMenuWidgets.CreateRect("DevTpRow2", quickTestBody, Vector2.zero, Vector2.one, Color.clear);
            tpRow2.AddComponent<LayoutElement>().preferredHeight = 30f;
            var tp2Hlg = tpRow2.AddComponent<HorizontalLayoutGroup>();
            tp2Hlg.spacing = 6f;
            tp2Hlg.childControlWidth = true;
            tp2Hlg.childControlHeight = true;
            tp2Hlg.childForceExpandWidth = true;

            FastMenuWidgets.CreateButton(tpRow2.transform, _font, "4. Выход: Такси", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold,
                () => TeleportPlayer(new Vector3(-21.561f, 22.668f, 116.831f), 91.7f, "Выход у такси"));
            FastMenuWidgets.CreateButton(tpRow2.transform, _font, "5. Выход: МЧС / Медпункт", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold,
                () => TeleportPlayer(new Vector3(152.893f, 23.289f, -99.418f), -25.4f, "Выход МЧС"));
            FastMenuWidgets.CreateButton(tpRow2.transform, _font, "6. К трупу с файером", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold,
                () => TeleportPlayer(new Vector3(214.665f, 16.068f, 38.515f), 255.7f, "Труп с файером"));

            // --- 4. ЗАДАЧИ ВЫБРАННОГО КВЕСТА ---
            AddSectionHeader(cheatsBody, "ЗАДАЧИ ВЫБРАННОГО КВЕСТА");
            _questHeaderLbl = FastMenuWidgets.CreateText(cheatsBody, _font, "Откройте раздел Квесты и выберите квест", 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _questHeaderLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            var qContGo = FastMenuWidgets.CreateRect("DevQuestTasks", cheatsBody, Vector2.zero, Vector2.one, Color.clear);
            _questTasksContainer = qContGo.GetComponent<RectTransform>();
            var qvlg = qContGo.AddComponent<VerticalLayoutGroup>();
            qvlg.spacing = 4f;
            qvlg.childControlWidth = true;
            qvlg.childControlHeight = true;
            qvlg.childForceExpandWidth = true;
            qvlg.childForceExpandHeight = false;
            var qcsf = qContGo.AddComponent<ContentSizeFitter>();
            qcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Статусная строка внизу окна
            _statusLbl = FastMenuWidgets.CreateText(_windowGo.transform, _font, "Готово.", 12f,
                new Vector2(0.03f, 0.012f), new Vector2(0.97f, 0.062f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            RefreshToggleLabels();
        }

        private void AddSectionHeader(RectTransform parent, string title)
        {
            var hdr = FastMenuWidgets.CreateText(parent, _font, title, 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);
            var le = hdr.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 22f;
        }

        private TextMeshProUGUI AddToggleRow(RectTransform parent, string label, Action onClick)
        {
            var btn = FastMenuWidgets.CreateButton(parent, _font, "[ ] " + label, 12.5f,
                new Color(0.11f, 0.12f, 0.14f, 0.90f), FastMenuWidgets.TextBeige, onClick);
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 28f;
            var txt = btn.GetComponentInChildren<TextMeshProUGUI>();
            txt.alignment = TextAlignmentOptions.MidlineLeft;
            txt.margin = new Vector4(10f, 0f, 8f, 0f);
            txt.tag = label;
            return txt;
        }

        private void RefreshToggleLabels()
        {
            UpdateCheckLabel(_godCheckLbl, DevModeState.GodMode, "Бессмертие (God Mode)");
            UpdateCheckLabel(_hungerCheckLbl, DevModeState.NoHungerDehydration, "  └ Не умирать от голода и воды");
            UpdateCheckLabel(_staminaCheckLbl, DevModeState.InfiniteStamina, "Бесконечная выносливость");
            UpdateCheckLabel(_weightCheckLbl, DevModeState.NoOverweight, "Без перегруза");
            UpdateCheckLabel(_menuProfCheckLbl, FastMenuUI.EnableMenuProfiler, "Профайлер Update() в лог");
        }

        private void SeedHeavyProfileStressTest()
        {
            var invCtrl = CustomDragState.InvController;
            var stashGrid = invCtrl?.Inventory?.Stash?.Grid;
            var factory = Singleton<ItemFactory>.Instantiated ? Singleton<ItemFactory>.Instance : null;
            if (invCtrl == null || stashGrid == null || factory == null)
            {
                SetStatus("Сначала зайдите в главное меню с загруженным профилем.");
                return;
            }

            // Pick real container templates dynamically: large cases/bags & 1x1 filler items
            var containerTpls = new List<string>();
            var smallItemTpls = new List<string>();
            foreach (var kv in factory.ItemTemplates)
            {
                var tpl = kv.Value;
                if (tpl == null || tpl.QuestItem) continue;
                if (tpl is CompoundItemTemplate cit && cit.Grids != null && cit.Grids.Length > 0)
                {
                    int cap = cit.Grids.Sum(g => g.GridWidth * g.GridHeight);
                    if (cap >= 16 && tpl.Width <= 4 && tpl.Height <= 4 && containerTpls.Count < 16)
                        containerTpls.Add(tpl._id);
                }
                else if (tpl.Width == 1 && tpl.Height == 1 && !(tpl is CompoundItemTemplate) && smallItemTpls.Count < 24)
                {
                    smallItemTpls.Add(tpl._id);
                }
                if (containerTpls.Count >= 16 && smallItemTpls.Count >= 24) break;
            }

            if (containerTpls.Count == 0 || smallItemTpls.Count == 0)
            {
                SetStatus("Не найдены шаблоны контейнеров/предметов в ItemFactory.");
                return;
            }

            int createdContainers = 0;
            int createdItems = 0;
            int maxDepth = 4;

            void PopulateRecursive(EFT.InventoryLogic.Grid targetGrid, int depth, int maxContainersAtLevel)
            {
                if (depth < maxDepth)
                {
                    for (int c = 0; c < maxContainersAtLevel; c++)
                    {
                        string cTpl = containerTpls[(depth * 3 + c) % containerTpls.Count];
                        var cont = factory.CreateItem(MongoID.Generate(), cTpl, null) as CompoundItem;
                        if (cont == null || cont.Grids == null || cont.Grids.Length == 0) continue;
                        var res = targetGrid.AddAnywhere(cont, EErrorHandlingType.Ignore);
                        if (!res.Succeeded) continue;
                        createdContainers++;
                        foreach (var subGrid in cont.Grids)
                        {
                            if (subGrid != null)
                                PopulateRecursive(subGrid, depth + 1, depth == 0 ? 3 : 2);
                        }
                    }
                }

                // Fill remaining space in this grid with 1x1 items
                for (int i = 0; i < 80; i++)
                {
                    string sTpl = smallItemTpls[(createdItems + i) % smallItemTpls.Count];
                    var it = factory.CreateItem(MongoID.Generate(), sTpl, null);
                    if (it == null) continue;
                    var res = targetGrid.AddAnywhere(it, EErrorHandlingType.Ignore);
                    if (!res.Succeeded) break;
                    createdItems++;
                }
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            PopulateRecursive(stashGrid, 0, 8);

            // Activate up to 50 quests in QuestController
            int activatedQuests = 0;
            var qc = CustomDragState.QuestController;
            if (qc?.Quests != null)
            {
                System.Reflection.MethodInfo? setStatusMi = null;
                foreach (var q in qc.Quests)
                {
                    if (q == null || activatedQuests >= 50) break;
                    if (q.QuestStatus == EQuestStatus.Locked || q.QuestStatus == EQuestStatus.AvailableForStart)
                    {
                        try
                        {
                            setStatusMi ??= AccessTools.Method(q.GetType(), "SetStatus");
                            setStatusMi?.Invoke(q, new object[] { EQuestStatus.Started, true, false });
                            activatedQuests++;
                        }
                        catch { }
                    }
                }
            }

            sw.Stop();
            FastMenuUI.MarkNavScanDirty();
            UnityEngine.Object.FindObjectOfType<CustomStashView>()?.Refresh();
            CustomDragState.OnRefreshRequested?.Invoke();
            string msg = $"Стресс-профиль готов за {sw.Elapsed.TotalMilliseconds:F0}мс: контейнеров +{createdContainers} (глубина {maxDepth}), предметов +{createdItems}, квестов +{activatedQuests}.";
            FastMenuPlugin.Log.LogInfo($"[StressTest] {msg}");
            SetStatus(msg);
        }

        private void RunMenuLagBenchmark()
        {
            var invCtrl = CustomDragState.InvController;
            var qc = CustomDragState.QuestController;
            var session = CustomDragState.EftSession;
            var socialNet = AccessTools.Property(session?.GetType(), "SocialNetwork")?.GetValue(session) as SocialNetwork;
            if (invCtrl == null)
            {
                SetStatus("Нет активного InventoryController.");
                return;
            }

            int totalItems = 0;
            var stash = invCtrl.Inventory?.Stash;
            if (stash != null)
            {
                foreach (var _ in stash.GetAllItems()) totalItems++;
            }
            int activeQuests = qc?.Quests?.Count(q => q != null && q.QuestStatus == EQuestStatus.Started) ?? 0;

            const int iters = 5;
            double sumQuests = 0, sumSellJunk = 0, sumMsg = 0, sumHideout = 0;
            long memBefore = GC.GetTotalMemory(false);
            int gc0Before = GC.CollectionCount(0);

            var sw = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < iters; i++)
            {
                sw.Restart();
                _ = CustomQuestsView.GetNavCounts(qc, invCtrl);
                sw.Stop();
                sumQuests += sw.Elapsed.TotalMilliseconds;

                sw.Restart();
                _ = FastMenuWidgets.CountMarkedForSaleInInventory(invCtrl);
                sw.Stop();
                sumSellJunk += sw.Elapsed.TotalMilliseconds;

                sw.Restart();
                _ = CustomMessagesView.GetTotalUnreadAndRewardCounts(socialNet);
                sw.Stop();
                sumMsg += sw.Elapsed.TotalMilliseconds;

                sw.Restart();
                _ = CustomHideoutView.GetReadyProductionCount(session);
                sw.Stop();
                sumHideout += sw.Elapsed.TotalMilliseconds;
            }

            long memAfter = GC.GetTotalMemory(false);
            int gc0Delta = GC.CollectionCount(0) - gc0Before;

            double avgQ = sumQuests / iters;
            double avgSJ = sumSellJunk / iters;
            double avgM = sumMsg / iters;
            double avgH = sumHideout / iters;
            double avgTotal = avgQ + avgSJ + avgM + avgH;
            double allocKb = Math.Max(0L, memAfter - memBefore) / 1024.0 / iters;

            string report =
                $"=== Menu Lag Benchmark ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===\n" +
                $"Stash items (GetAllItems): {totalItems} | Active quests: {activeQuests}\n" +
                $"Avg per 3.5s tick ({iters} runs):\n" +
                $"  Quests.GetNavCounts:      {avgQ:F2} ms\n" +
                $"  CountMarkedForSale:       {avgSJ:F2} ms\n" +
                $"  Messages.UnreadAndReward: {avgM:F2} ms\n" +
                $"  Hideout.ReadyCount:       {avgH:F2} ms\n" +
                $"  TOTAL BLINK TICK:         {avgTotal:F2} ms | Alloc ~{allocKb:F0} KB/tick | GC0 +{gc0Delta}\n";

            FastMenuPlugin.Log.LogInfo("\n" + report);
            try
            {
                string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(BepInEx.Paths.PluginPath, "..", "..", "FastMenuMod", "selftest"));
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "menu_lag_benchmark.txt"), report);
            }
            catch { }

            SetStatus($"Тик={avgTotal:F1}мс (Квесты={avgQ:F1}, Схрон={avgSJ:F1}, Сообщ={avgM:F1}) | {totalItems} предм, {activeQuests} кв.");
        }

        private static void UpdateCheckLabel(TextMeshProUGUI? lbl, bool active, string title)
        {
            if (lbl == null) return;
            lbl.text = (active ? "<color=#7CC850>[✓]</color> " : "<color=#8E897A>[ ]</color> ") + title +
                       (active ? "  <color=#7CC850>(ВКЛ)</color>" : "  <color=#8E897A>(ВЫКЛ)</color>");
        }

        private void SetStatus(string text)
        {
            if (_statusLbl != null) _statusLbl.text = text;
        }

        private async System.Threading.Tasks.Task RunMenuTraderDiagAsync()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"=== MENU / TRADER / INSURANCE DIAGNOSTIC {DateTime.Now:HH:mm:ss} ===");
            try
            {
                var session = CustomDragState.EftSession;
                var tSession = CustomDragState.TradingSession;
                var inv = CustomDragState.InvController;
                sb.AppendLine($"Session={(session != null)} Trading={(tSession != null)} Inv={(inv != null)} Lv={session?.Profile?.Info?.Level}");

                if (session != null)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var ft = session.FlushOperationQueue();
                    var done = await System.Threading.Tasks.Task.WhenAny(ft, System.Threading.Tasks.Task.Delay(4000));
                    sb.AppendLine($"FlushOperationQueue: completed={ReferenceEquals(done, ft)} ms={sw.ElapsedMilliseconds}");
                }

                var traders = tSession?.Traders?.Where(t => t != null).ToList();
                sb.AppendLine($"Traders count={traders?.Count ?? 0}");
                if (traders != null)
                {
                    foreach (var tr in traders)
                    {
                        sb.AppendLine($"  Trader {tr.Id} '{tr.LocalizedName}' LL={tr.LoyaltyLevel} assort={(tr.CurrentAssortment != null)} txInProg={tr.CurrentAssortment?.TransactionInProgress}");
                    }
                }

                var stash = inv?.Inventory?.Stash;
                var stashItems = stash?.GetAllItems().Where(i => i != null && !ReferenceEquals(i, stash)).ToList() ?? new List<Item>();
                sb.AppendLine($"Stash items={stashItems.Count}");

                // Test magazine sell price on Prapor & Mechanic
                var mag = stashItems.OfType<Magazine>().FirstOrDefault();
                if (mag != null && traders != null)
                {
                    sb.AppendLine($"Test Mag: '{mag.LocalizedShortName()}' id={mag.Id} count={mag.Count}/{mag.MaxCount}");
                    foreach (var tid in new[] { "54cb50c76803fa8b248b4571", "5a7c2eca46aef81a7ca2145d" })
                    {
                        var tr = traders.FirstOrDefault(t => t.Id == tid);
                        if (tr?.CurrentAssortment != null)
                        {
                            bool canSell = tr.CurrentAssortment.CanPrepareItemToSell(mag);
                            var pr = tr.GetUserItemPrice(mag);
                            sb.AppendLine($"  SellCheck '{tr.LocalizedName}': canSell={canSell} price={(pr.HasValue ? $"{pr.Value.Amount} {pr.Value.CurrencyId}" : "null")}");
                        }
                    }
                }

                // Test buying 1 cheap item from Prapor or Therapist
                var buyTrader = traders?.FirstOrDefault(t => t.Id == "54cb50c76803fa8b248b4571" && t.CurrentAssortment != null)
                             ?? traders?.FirstOrDefault(t => t.CurrentAssortment != null);
                if (buyTrader?.CurrentAssortment != null)
                {
                    var assort = buyTrader.CurrentAssortment;
                    var grid = (buyTrader.TraderController?.RootItem as CompoundItem)?.Grids?.FirstOrDefault();
                    Item? cheapItem = null;
                    if (grid != null)
                    {
                        foreach (var kv in grid.ItemCollection)
                        {
                            var it = kv.Key;
                            if (it == null) continue;
                            var reqs = assort.GetSchemeForItem(it);
                            if (reqs != null && reqs.Count > 0 && reqs[0].Count == 1 && reqs[0][0]._tpl == "5449016a4bdc2d6f028b456f" && reqs[0][0].count <= 5000)
                            {
                                cheapItem = it;
                                break;
                            }
                        }
                    }
                    if (cheapItem != null)
                    {
                        assort.SelectItem(cheapItem);
                        assort.CurrentQuantity = 1;
                        bool prep = CustomDragState.PrepareTraderRequisites(assort, stashItems);
                        sb.AppendLine($"BuyTest '{buyTrader.LocalizedName}' item='{cheapItem.LocalizedShortName()}' prep={prep}");
                        if (prep)
                        {
                            var pt = assort.Purchase();
                            var pDone = await System.Threading.Tasks.Task.WhenAny(pt, System.Threading.Tasks.Task.Delay(6000));
                            if (ReferenceEquals(pDone, pt))
                            {
                                var r = await pt;
                                sb.AppendLine($"  Purchase result: Succeed={r.Succeed} Failed={r.Failed} Error='{r.Error}'");
                            }
                            else sb.AppendLine("  Purchase TIMEOUT 6s");
                        }
                    }
                }

                // Test insurance on 1 item
                var ic = tSession?.InsuranceCompany;
                var insItem = stashItems.FirstOrDefault(it => ic != null && ic.ItemTypeAvailableForInsurance(it) && !ic.Insured(it.Id));
                sb.AppendLine($"InsuranceCompany={(ic != null)} SelectedInsurer={ic?.SelectedInsurerId} testItem='{insItem?.LocalizedShortName() ?? "none"}'");
                if (tSession != null && ic != null && insItem != null)
                {
                    string insId = string.IsNullOrEmpty(ic.SelectedInsurerId) ? "54cb50c76803fa8b248b4571" : ic.SelectedInsurerId;
                    var tcs = new System.Threading.Tasks.TaskCompletionSource<string>();
                    tSession.InsureItems(new[] { insItem.Id }, insId, r =>
                    {
                        tcs.TrySetResult($"Succeed={r.Succeed} Error='{r.Error}'");
                    });
                    var iDone = await System.Threading.Tasks.Task.WhenAny(tcs.Task, System.Threading.Tasks.Task.Delay(6000));
                    sb.AppendLine($"  Direct InsureItems: {(ReferenceEquals(iDone, tcs.Task) ? await tcs.Task : "TIMEOUT 6s")}");
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"EXCEPTION: {ex}");
            }

            string text = sb.ToString();
            System.IO.File.WriteAllText(@"D:\SPT\menu_diag.txt", text);
            FastMenuPlugin.Log.LogInfo(text);
            SetStatus("Тест завершён -> D:\\SPT\\menu_diag.txt");
        }

        private void RefreshState(bool force = false)
        {
            RefreshToggleLabels();
            RefreshPlayerLevelLabel();
            if (force && _skillsExpanded)
                RebuildSkillsList();

            var hv = CustomHideoutView.ActiveInstance;
            string roomStr = (hv != null && hv.IsHideoutTabActive && hv.SelectedAreaType >= 0)
                ? $"Открыта комната: <color=#E0C060>{hv.GetSelectedAreaTitle()}</color>"
                : "Откройте комнату в разделе Убежище";
            if (_hideoutRoomLbl != null) _hideoutRoomLbl.text = roomStr;

            var qv = CustomQuestsView.ActiveInstance;
            List<Quest> targetQuests = (qv != null && qv.IsQuestTabActive)
                ? qv.GetDevTargetQuests()
                : new List<Quest>();

            string ctxKey = targetQuests.Count > 0
                ? string.Join("|", targetQuests.Select(q => $"{q.Id}:{q.QuestStatus}:{q.CompletedConditions?.Count ?? 0}")) + ":" + (qv != null && qv.IsTasksOnlyMode ? "T" : "S")
                : "NONE";

            if (!force && ctxKey == _lastContextKey) return;
            _lastContextKey = ctxKey;

            for (int i = _questTasksContainer.childCount - 1; i >= 0; i--)
                Destroy(_questTasksContainer.GetChild(i).gameObject);

            if (targetQuests.Count == 0 || qv == null)
            {
                _questHeaderLbl.text = "Откройте раздел Квесты (или Задачи) и выберите квест";
                return;
            }

            if (qv.IsTasksOnlyMode)
            {
                _questHeaderLbl.text = $"Открыто квестов в разделе «Задачи»: <color=#E0C060>{targetQuests.Count}</color>";
            }
            else
            {
                string qName = targetQuests[0].Template?.Name ?? targetQuests[0].Id;
                _questHeaderLbl.text = $"Квест: <color=#E0C060>{qName}</color>";
            }

            int shownRows = 0;
            foreach (var selQ in targetQuests)
            {
                if (selQ.Conditions == null || !selQ.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var conds) || conds == null || conds.Count == 0)
                    continue;

                string qName = selQ.Template?.Name ?? selQ.Id;
                foreach (var cond in conds)
                {
                    if (cond == null) continue;
                    bool done = selQ.IsConditionDone(cond);
                    if (qv.IsTasksOnlyMode && done) continue;

                    double cur = selQ.ProgressCheckers != null && selQ.ProgressCheckers.TryGetValue(cond, out var chk) ? chk.CurrentValue : 0;
                    string title = !string.IsNullOrEmpty(cond.FormattedDescription) ? cond.FormattedDescription : cond.id.ToString().Localized();
                    string col = done ? "#7CC850" : "#D6CFC0";
                    string mark = done ? "✓" : $"{cur:0.#}/{cond.value:0.#}";
                    string prefix = qv.IsTasksOnlyMode ? $"<color=#E0C060>[{qName}]</color> " : "• ";

                    var row = FastMenuWidgets.CreateRect("DevCondRow", _questTasksContainer, Vector2.zero, Vector2.one, Color.clear);
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = 28f;

                    bool canComplete = !done && (selQ.QuestStatus == EQuestStatus.Started || selQ.QuestStatus == EQuestStatus.AvailableForFinish);
                    var txt = FastMenuWidgets.CreateText(row.transform, _font, $"{prefix}<color={col}>[{mark}] {title}</color>", 12f,
                        new Vector2(0f, 0f), new Vector2(canComplete ? 0.88f : 1f, 1f),
                        TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                    txt.enableWordWrapping = true;
                    shownRows++;

                    if (canComplete)
                    {
                        var capturedQ = selQ;
                        var capturedCond = cond;
                        var doneBtn = FastMenuWidgets.CreateButton(row.transform, _font, "✓", 12f,
                            FastMenuWidgets.BtnActive, FastMenuWidgets.TextGreen, () =>
                            {
                                qv.DevCompleteCondition(capturedQ, capturedCond);
                                RefreshState(true);
                                SetStatus($"Задача квеста «{qName}» отмечена выполненной.");
                            });
                        var dbrt = doneBtn.GetComponent<RectTransform>();
                        dbrt.anchorMin = new Vector2(0.89f, 0.08f);
                        dbrt.anchorMax = new Vector2(0.99f, 0.92f);
                        dbrt.offsetMin = Vector2.zero;
                        dbrt.offsetMax = Vector2.zero;
                    }
                }
            }

            if (shownRows == 0)
            {
                var emptyLbl = FastMenuWidgets.CreateText(_questTasksContainer, _font, "• Нет активных задач", 12f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
                emptyLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;
            }
        }

        private void RefreshPlayerLevelLabel()
        {
            if (_playerLevelLbl == null) return;
            var info = CustomDragState.EftSession?.Profile?.Info;
            _playerLevelLbl.text = info != null
                ? $"Уровень игрока: <color=#E0C060>{info.Level}</color>"
                : "Уровень игрока: --";
        }

        private void AddPlayerLevel(int delta)
        {
            var info = CustomDragState.EftSession?.Profile?.Info;
            if (info == null)
            {
                SetStatus("Профиль ещё не загружен.");
                return;
            }
            int targetLv = Math.Clamp(info.Level + delta, 1, 79);
            info.Experience = ProfileInfo.GetExperience(targetLv);
            RefreshPlayerLevelLabel();
            CustomDragState.OnRefreshRequested?.Invoke();
            _ = SendProfileCommandsAndRedeemAsync(new[] { $"spt profile level {targetLv}" }, $"Уровень игрока сохранён на сервере: {targetLv}.");
        }

        private async void MaxAllSkills()
        {
            var skills = CustomDragState.EftSession?.Profile?.Skills?.Skills;
            if (skills == null)
            {
                SetStatus("Навыки не загружены.");
                return;
            }
            var cmds = new List<string>();
            foreach (var sk in skills)
            {
                if (sk == null || sk.Level >= 51) continue;
                sk.SetLevel(51);
                cmds.Add($"spt profile skill {sk.Id} 51");
            }
            RebuildSkillsList();
            CustomDragState.OnRefreshRequested?.Invoke();
            if (cmds.Count > 0)
                await SendProfileCommandsAndRedeemAsync(cmds, $"Максимальный уровень (51) сохранён для {cmds.Count} навыков.");
            else
                SetStatus("Все навыки уже максимального уровня (51).");
        }

        private void RebuildSkillsList()
        {
            if (_skillsToggleBtnLbl != null)
                _skillsToggleBtnLbl.text = (_skillsExpanded ? "▼ " : "▶ ") + "Навыки персонажа";

            if (_skillsContainer == null) return;
            for (int i = _skillsContainer.childCount - 1; i >= 0; i--)
                Destroy(_skillsContainer.GetChild(i).gameObject);

            if (!_skillsExpanded) return;

            var skills = CustomDragState.EftSession?.Profile?.Skills?.Skills;
            if (skills == null) return;

            foreach (var sk in skills)
            {
                if (sk == null) continue;
                var capturedSk = sk;
                string skName = CustomHideoutView.GetSkillNameRu(sk.Id.ToString());

                var row = FastMenuWidgets.CreateRect("DevSkillRow", _skillsContainer, Vector2.zero, Vector2.one,
                    new Color(0.09f, 0.10f, 0.12f, 0.78f));
                row.AddComponent<LayoutElement>().preferredHeight = 26f;

                var lbl = FastMenuWidgets.CreateText(row.transform, _font, $"{skName}  <color=#E0C060>(Ур. {sk.Level})</color>", 12f,
                    new Vector2(0.02f, 0f), new Vector2(0.60f, 1f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                lbl.enableWordWrapping = false;
                lbl.overflowMode = TextOverflowModes.Ellipsis;

                void AddStepBtn(string btnText, float xMin, float xMax, int targetDelta, bool isMax)
                {
                    var b = FastMenuWidgets.CreateButton(row.transform, _font, btnText, 12f,
                        FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () =>
                        {
                            int nextLv = isMax ? 51 : Math.Clamp(capturedSk.Level + targetDelta, 0, 51);
                            capturedSk.SetLevel(nextLv);
                            RebuildSkillsList();
                            CustomDragState.OnRefreshRequested?.Invoke();
                            _ = SendProfileCommandsAndRedeemAsync(
                                new[] { $"spt profile skill {capturedSk.Id} {nextLv}" },
                                $"{skName}: Ур. {capturedSk.Level} (сохранено на сервере)");
                        });
                    var brt = b.GetComponent<RectTransform>();
                    brt.anchorMin = new Vector2(xMin, 0.08f);
                    brt.anchorMax = new Vector2(xMax, 0.92f);
                    brt.offsetMin = Vector2.zero;
                    brt.offsetMax = Vector2.zero;
                }

                AddStepBtn("+1", 0.61f, 0.73f, 1, false);
                AddStepBtn("+10", 0.74f, 0.86f, 10, false);
                AddStepBtn("51", 0.87f, 0.99f, 51, true);
            }
        }

        private static async System.Threading.Tasks.Task<(SocialNetwork? Social, ChatShared.UpdatableChatDialogue? Dlg)> GetOrOpenCommandoDialogueAsync(IEftSession session)
        {
            var social = AccessTools.Property(session.GetType(), "SocialNetwork")?.GetValue(session) as SocialNetwork;
            if (social == null) return (null, null);

            if (social.Dialogues == null || !social.Dialogues.Any())
            {
                var updTcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
                social.UpdateDialogueList(() => updTcs.TrySetResult(true));
                await updTcs.Task;
            }

            const string commandoId = "6723fd51c5924c57ce0ca01e";
            var commandoDlg = social.Dialogues?.FirstOrDefault(d =>
                d != null && (string.Equals(d._id, commandoId, StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(d.Name, "Commando", StringComparison.OrdinalIgnoreCase) ||
                              (social.GetDialogueHeaderByType(d)?.IndexOf("Commando", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0));

            if (commandoDlg == null && social.FriendsList != null)
            {
                var cmdFriend = social.FriendsList.FirstOrDefault(f =>
                    f != null && (string.Equals(f.Id, commandoId, StringComparison.OrdinalIgnoreCase) ||
                                  (f.Info?.Nickname?.IndexOf("Commando", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0));
                if (cmdFriend != null && !social.TryGetDialog(cmdFriend.Id, out commandoDlg))
                {
                    var roomInfo = new ChatShared.ChatRoomInformation
                    {
                        Id = cmdFriend.Id,
                        Name = cmdFriend.Info?.Nickname ?? "Commando",
                        type = 1,
                        Users = new[] { cmdFriend }
                    };
                    commandoDlg = social.CreateDialogue(roomInfo, false);
                }
            }

            if (commandoDlg == null && !social.TryGetDialog(commandoId, out commandoDlg))
            {
                var roomInfo = new ChatShared.ChatRoomInformation
                {
                    Id = commandoId,
                    Name = "Commando",
                    type = 1,
                    Users = Array.Empty<ChatShared.UpdatableChatMember>()
                };
                commandoDlg = social.CreateDialogue(roomInfo, false);
            }

            return (social, commandoDlg);
        }

        internal static async System.Threading.Tasks.Task<bool> GiveRealItemsViaCommandoAsync(string tplId, int count)
        {
            if (string.IsNullOrEmpty(tplId) || count <= 0) return false;
            try
            {
                var session = CustomDragState.EftSession;
                if (session == null) return false;
                var (social, commandoDlg) = await GetOrOpenCommandoDialogueAsync(session);
                if (social == null || commandoDlg == null) return false;

                var sendTcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
                var msg = new ChatShared.DialogueChatMessage
                {
                    Text = $"spt give {tplId} {count}",
                    Type = ChatShared.EMessageType.UserMessage
                };
                social.SendMessage(commandoDlg, ChatShared.EMessageType.UserMessage, msg, () => sendTcs.TrySetResult(true));
                await sendTcs.Task;

                await System.Threading.Tasks.Task.Delay(450);
                social.UpdateDialogMessages(commandoDlg, 0);
                await System.Threading.Tasks.Task.Delay(350);

                var toRedeem = commandoDlg.ChatMessages?
                    .Where(m => m?.ProfileChangeEvents != null)
                    .SelectMany(m => m.ProfileChangeEvents
                        .Where(ev => ev != null && !ev.Redeemed)
                        .Select(ev => new ChatShared.ChatMessageProfileEvent
                        {
                            MessageId = !string.IsNullOrEmpty(ev.MessageId) ? ev.MessageId : m._id,
                            EventId = ev.Id
                        }))
                    .ToArray();
                if (toRedeem != null && toRedeem.Length > 0)
                {
                    await session.RedeemProfileRewards(toRedeem);
                    await session.FlushOperationQueue();
                    return true;
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[FastMenu] GiveRealItemsViaCommando error: {ex.Message}");
            }
            return false;
        }

        private async System.Threading.Tasks.Task SendProfileCommandsAndRedeemAsync(IReadOnlyList<string> commands, string statusSuccess)
        {
            try
            {
                var session = CustomDragState.EftSession;
                if (session == null) return;
                var (social, commandoDlg) = await GetOrOpenCommandoDialogueAsync(session);
                if (social == null || commandoDlg == null)
                {
                    SetStatus("Диалог «Commando» не найден (изменение только локально).");
                    return;
                }

                SetStatus("Сохранение на сервере Commando...");
                foreach (var cmd in commands)
                {
                    var sendTcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
                    var msg = new ChatShared.DialogueChatMessage
                    {
                        Text = cmd,
                        Type = ChatShared.EMessageType.UserMessage
                    };
                    social.SendMessage(commandoDlg, ChatShared.EMessageType.UserMessage, msg, () => sendTcs.TrySetResult(true));
                    await sendTcs.Task;
                    if (commands.Count > 1)
                        await System.Threading.Tasks.Task.Delay(40);
                }

                await System.Threading.Tasks.Task.Delay(450);
                social.UpdateDialogMessages(commandoDlg, 0);
                await System.Threading.Tasks.Task.Delay(350);

                var toRedeem = commandoDlg.ChatMessages?
                    .Where(m => m?.ProfileChangeEvents != null)
                    .SelectMany(m => m.ProfileChangeEvents
                        .Where(ev => ev != null && !ev.Redeemed)
                        .Select(ev => new ChatShared.ChatMessageProfileEvent
                        {
                            MessageId = !string.IsNullOrEmpty(ev.MessageId) ? ev.MessageId : m._id,
                            EventId = ev.Id
                        }))
                    .ToArray();
                if (toRedeem != null && toRedeem.Length > 0)
                {
                    await session.RedeemProfileRewards(toRedeem);
                    await session.FlushOperationQueue();
                }

                RefreshPlayerLevelLabel();
                if (_skillsExpanded) RebuildSkillsList();
                CustomDragState.OnRefreshRequested?.Invoke();
                SetStatus(statusSuccess);
            }
            catch (Exception ex)
            {
                SetStatus("Ошибка сохранения на сервере: " + ex.Message);
            }
        }

        private async void GiveMoneyAsync(string tplId, int totalAmount, string symbol)
        {
            try
            {
                var session = CustomDragState.EftSession;
                var invController = CustomDragState.InvController;
                var stash = session?.Profile?.Inventory?.Stash;
                if (session == null || invController == null || stash == null)
                {
                    SetStatus("Откройте меню профиля (схрон), чтобы выдать деньги.");
                    return;
                }

                var (social, commandoDlg) = await GetOrOpenCommandoDialogueAsync(session);
                if (social == null)
                {
                    SetStatus("Не найден SocialNetwork для отправки команды SPT.");
                    return;
                }
                if (commandoDlg == null)
                {
                    FastMenuPlugin.Log.LogWarning("[FastMenu Dev] Commando dialogue could not be opened.");
                    SetStatus("Диалог «Commando» не найден.");
                    return;
                }

                SetStatus($"Запрос на сервер Commando (+{totalAmount:N0} {symbol})...");
                var sendTcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
                var msg = new ChatShared.DialogueChatMessage
                {
                    Text = $"spt give {tplId} {totalAmount}",
                    Type = ChatShared.EMessageType.UserMessage
                };
                social.SendMessage(commandoDlg, ChatShared.EMessageType.UserMessage, msg, () => sendTcs.TrySetResult(true));
                await sendTcs.Task;

                // Ждём ответа сервера и забираем пачки из почты прямо в схрон
                int movedAmount = 0;
                for (int attempt = 0; attempt < 3 && movedAmount == 0; attempt++)
                {
                    await System.Threading.Tasks.Task.Delay(attempt == 0 ? 450 : 500);
                    var attTcs = new System.Threading.Tasks.TaskCompletionSource<ChatShared.DialogueChatMessage[]?>();
                    social.AllAttachmentsFromDialog(commandoDlg._id, msgs => attTcs.TrySetResult(msgs));
                    var msgs = await attTcs.Task;
                    if (msgs == null) continue;

                    foreach (var m in msgs)
                    {
                        var items = m?.Items?.Stash?.Grid?.Items?.ToList();
                        if (items == null) continue;
                        foreach (var item in items)
                        {
                            if (item == null || item.StringTemplateId != tplId) continue;
                            var res = ItemManipulator.QuickFindAppropriatePlace(
                                item, invController, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                            if (res.Succeeded)
                            {
                                var tx = await invController.TryRunNetworkTransaction(res, null);
                                if (tx.Succeed)
                                    movedAmount += item.StackObjectsCount;
                            }
                        }
                    }
                }

                CustomDragState.OnStashRefreshRequested?.Invoke();
                CustomDragState.OnRefreshRequested?.Invoke();
                SetStatus(movedAmount > 0
                    ? $"Выдано и сохранено на сервере: +{movedAmount:N0} {symbol}"
                    : $"Команда отправлена! Заберите {totalAmount:N0} {symbol} во вкладке «Сообщения → Commando».");
            }
            catch (Exception ex)
            {
                SetStatus("Ошибка выдачи денег: " + ex.Message);
            }
        }

        private void RunSystemDiagnostics()
        {
            var sb = new System.Text.StringBuilder();
            var invCtrl = CustomDragState.InvController;
            var sess = CustomDragState.EftSession;
            sb.AppendLine("=== FASTMENU DIAGNOSTICS ===");
            sb.AppendLine($"Loc: Mode={Loc.Mode}, IsRu={Loc.IsRu}, GameCulture={Loc.GameCulture}, TargetCulture={Loc.TargetCulture}");
            sb.AppendLine($"InvController: {(invCtrl != null ? $"Locked={invCtrl.Locked}" : "null")}, SuppressCharRefresh={CustomDragState.SuppressCharRefresh}");
            sb.AppendLine($"RigGridMode={FastMenuWidgets.GetRigGridLayoutModeName()} ({FastMenuWidgets.RigGridLayoutMode}), Gap={FastMenuWidgets.RigGridGapPx:0}px");

            if (invCtrl?.Inventory?.Equipment != null)
            {
                foreach (var sl in invCtrl.Inventory.Equipment.AllSlots)
                {
                    if (sl == null) continue;
                    string itemStr = sl.ContainedItem != null ? $"{sl.ContainedItem.LocalizedShortName()} ({sl.ContainedItem.Id})" : "empty";
                    sb.AppendLine($"  Slot {sl.ID}: {itemStr}, Locked={sl.Locked}");
                }
            }

            var testedTpls = new HashSet<string>();
            var containers = new List<EFT.InventoryLogic.CompoundItem>();
            if (invCtrl?.Inventory?.Equipment != null)
            {
                foreach (var it in invCtrl.Inventory.Equipment.GetAllItems())
                    if (it is EFT.InventoryLogic.CompoundItem ci && ci.Grids != null && ci.Grids.Length > 1 && testedTpls.Add(ci.StringTemplateId))
                        containers.Add(ci);
            }
            if (invCtrl?.Inventory?.Stash != null)
            {
                foreach (var it in invCtrl.Inventory.Stash.GetAllItems().Take(150))
                    if (it is EFT.InventoryLogic.CompoundItem ci && ci.Grids != null && ci.Grids.Length > 1 && testedTpls.Add(ci.StringTemplateId))
                        containers.Add(ci);
            }

            int okRigs = 0;
            foreach (var ci in containers.Take(12))
            {
                var packed = FastMenuWidgets.PackContainerGrids(ci, 36f, 520f, 4f, out float pw, out float ph);
                sb.AppendLine($"  Rig '{ci.LocalizedShortName()}' ({ci.StringTemplateId}): grids={ci.Grids.Length}, packed={packed.Count}, size={pw:0}x{ph:0}");
                okRigs++;
            }

            string report = sb.ToString();
            FastMenuPlugin.Log.LogInfo(report);
            SetStatus($"Диагностика записана в LogOutput.log (слоты/разгрузки: {okRigs} проверено, Locked={invCtrl?.Locked})");
        }

        private const string TestAccPrefKey = "FastMenu_DevTestAccNum";
        private static readonly string RoutePointsFilePath = System.IO.Path.Combine(@"D:\SPT\FastMenuMod", "test_route_points.txt");
        private static int _recordedPointIndex;

        private static int GetNextTestAccountNumber()
        {
            int num = Math.Max(1, PlayerPrefs.GetInt(TestAccPrefKey, 0) + 1);
            try
            {
                string profDir = @"D:\SPT\SPT_Runtime\user\profiles";
                if (System.IO.Directory.Exists(profDir))
                {
                    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var f in System.IO.Directory.GetFiles(profDir, "*.json"))
                    {
                        try
                        {
                            string head = System.IO.File.ReadAllText(f);
                            if (head.Length > 512) head = head.Substring(0, 512);
                            var m = System.Text.RegularExpressions.Regex.Match(head, "\"username\"\\s*:\\s*\"([^\"]+)\"");
                            if (m.Success) used.Add(m.Groups[1].Value);
                        }
                        catch { }
                    }
                    while (used.Contains($"TestPlayer_{num}"))
                        num++;
                }
            }
            catch { }
            return num;
        }

        private static string GetSptBackendUrl()
        {
            try
            {
                foreach (var arg in Environment.GetCommandLineArgs())
                {
                    if (string.IsNullOrEmpty(arg)) continue;
                    var m = System.Text.RegularExpressions.Regex.Match(arg, @"BackendUrl['""]?\s*:\s*['""]([^'""]+)['""]");
                    if (m.Success) return m.Groups[1].Value.TrimEnd('/');
                }
            }
            catch { }
            return "https://127.0.0.1:6969";
        }

        private async System.Threading.Tasks.Task CreateTestStandardAccountAsync(Action<string> updateBtnLabel)
        {
            int num = GetNextTestAccountNumber();
            string username = $"TestPlayer_{num}";
            string backend = GetSptBackendUrl();
            SetStatus($"Создание аккаунта {username} (Standard)...");

            try
            {
                using var handler = new System.Net.Http.HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (_, _, _, _) => true
                };
                using var http = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
                string json = $"{{\"username\":\"{username}\",\"password\":\"\",\"edition\":\"Standard\"}}";
                using var content = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json");
                var resp = await http.PostAsync($"{backend}/launcher/v2/register", content);
                string body = await resp.Content.ReadAsStringAsync();

                if (resp.IsSuccessStatusCode)
                {
                    PlayerPrefs.SetInt(TestAccPrefKey, num);
                    PlayerPrefs.Save();
                    int nextNum = GetNextTestAccountNumber();
                    updateBtnLabel?.Invoke($"Создать аккаунт Standard: TestPlayer_{nextNum}");
                    FastMenuPlugin.Log.LogInfo($"[DevTools] Created Standard account: {username}, resp={body}");
                    SetStatus($"Аккаунт {username} (Standard) создан! Выберите его в SPT Launcher.");
                }
                else
                {
                    FastMenuPlugin.Log.LogWarning($"[DevTools] Register failed ({resp.StatusCode}): {body}");
                    SetStatus($"Ошибка создания {username}: HTTP {(int)resp.StatusCode}");
                }
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[DevTools] CreateTestStandardAccountAsync error: {ex}");
                SetStatus($"Ошибка создания аккаунта: {ex.Message}");
            }
        }

        private void RecordRaidPoint()
        {
            var p = DevPlayerHelper.GetLocalPlayer();
            if (p == null)
            {
                SetStatus("Запись точек работает только в рейде.");
                return;
            }

            _recordedPointIndex++;
            Vector3 pos = p.Transform.position;
            float yaw = p.MovementContext != null ? p.MovementContext.Rotation.x : p.Transform.eulerAngles.y;
            string locId = !string.IsNullOrEmpty(p.Location) ? p.Location : "unknown";

            string lookInfo = "";
            try
            {
                var cam = Camera.main;
                if (cam != null && Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, 6f))
                {
                    var door = hit.collider.GetComponentInParent<EFT.Interactive.Door>();
                    var cont = hit.collider.GetComponentInParent<EFT.Interactive.LootableContainer>();
                    var loot = hit.collider.GetComponentInParent<EFT.Interactive.LootItem>();
                    var exfil = hit.collider.GetComponentInParent<EFT.Interactive.ExfiltrationPoint>();
                    if (door != null)
                        lookInfo = $" | Door: id={door.Id}, keyId={door.KeyId}, state={door.DoorState}";
                    else if (cont != null)
                        lookInfo = $" | Container: id={cont.Id}, tpl={cont.Template}";
                    else if (loot != null)
                        lookInfo = $" | Loot: name={loot.Name}, tpl={loot.TemplateId}";
                    else if (exfil != null)
                        lookInfo = $" | Exfil: {exfil.Settings?.Name}";
                    else
                        lookInfo = $" | Hit: {hit.collider.gameObject.name} ({hit.distance:F2}m)";
                }
            }
            catch { }

            string line = $"Point #{_recordedPointIndex} [{DateTime.Now:HH:mm:ss}] Map={locId} Pos=({pos.x:F3}, {pos.y:F3}, {pos.z:F3}) Yaw={yaw:F1}{lookInfo}";
            FastMenuPlugin.Log.LogInfo($"[DevRoutePoint] {line}");
            try
            {
                System.IO.File.AppendAllText(RoutePointsFilePath, line + Environment.NewLine, System.Text.Encoding.UTF8);
            }
            catch (Exception ex)
            {
                FastMenuPlugin.Log.LogWarning($"[DevRoutePoint] File write error: {ex.Message}");
            }

            SetStatus($"Точка #{_recordedPointIndex} записана ({pos.x:F1}, {pos.y:F1}, {pos.z:F1}){lookInfo}");
        }

        private void ClearRecordedRaidPoints()
        {
            _recordedPointIndex = 0;
            try
            {
                if (System.IO.File.Exists(RoutePointsFilePath))
                    System.IO.File.Delete(RoutePointsFilePath);
            }
            catch { }
            SetStatus("Записанные точки маршрута очищены.");
        }

        private static int _medLootCycleIdx;

        private void TeleportPlayer(Vector3 pos, float yaw, string label)
        {
            var p = DevPlayerHelper.GetLocalPlayer();
            if (p == null)
            {
                SetStatus("Телепорт работает только в рейде.");
                return;
            }
            try
            {
                p.Teleport(pos, false);
                if (p.MovementContext != null)
                    p.MovementContext.Rotation = new Vector2(yaw, 0f);
                SetStatus($"Телепорт: {label} ({pos.x:F1}, {pos.y:F1}, {pos.z:F1})");
            }
            catch (Exception ex)
            {
                SetStatus($"Ошибка телепорта: {ex.Message}");
            }
        }

        private void TeleportToNearestMedicalLoot()
        {
            var p = DevPlayerHelper.GetLocalPlayer();
            if (p == null)
            {
                SetStatus("Телепорт к медицине работает только в рейде.");
                return;
            }

            var targets = new List<(Vector3 Pos, string Name, float Dist)>();
            Vector3 pPos = p.Transform.position;

            foreach (var li in Resources.FindObjectsOfTypeAll<EFT.Interactive.LootItem>())
            {
                if (li == null || !li.gameObject.scene.IsValid() || li.Item == null) continue;
                if (li.Item is Meds)
                    targets.Add((li.transform.position, li.Item.LocalizedShortName(), Vector3.Distance(pPos, li.transform.position)));
            }

            foreach (var lc in Resources.FindObjectsOfTypeAll<EFT.Interactive.LootableContainer>())
            {
                if (lc == null || !lc.gameObject.scene.IsValid() || lc.ItemOwner?.RootItem == null) continue;
                var med = lc.ItemOwner.RootItem.GetAllItems().FirstOrDefault(it => it is Meds);
                if (med != null)
                    targets.Add((lc.transform.position, $"{med.LocalizedShortName()} (конт.)", Vector3.Distance(pPos, lc.transform.position)));
            }

            if (targets.Count == 0)
            {
                SetStatus("Не найдено медицины на карте.");
                return;
            }

            targets.Sort((a, b) => a.Dist.CompareTo(b.Dist));
            var pick = targets[_medLootCycleIdx % targets.Count];
            _medLootCycleIdx++;
            TeleportPlayer(pick.Pos + new Vector3(0f, 0.4f, -0.7f), 0f, $"Мед #{_medLootCycleIdx}: {pick.Name}");
        }

        private void TeleportToExfil(string label, params string[] namePatterns)
        {
            var p = DevPlayerHelper.GetLocalPlayer();
            if (p == null)
            {
                SetStatus("Телепорт к выходу работает только в рейде.");
                return;
            }
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var points = gw?.ExfiltrationController?.ExfiltrationPoints;
            if (points == null || points.Length == 0)
            {
                SetStatus("Точки выхода не найдены.");
                return;
            }

            EFT.Interactive.ExfiltrationPoint? matched = null;
            foreach (var pat in namePatterns)
            {
                matched = points.FirstOrDefault(ep =>
                    ep?.Settings?.Name != null &&
                    ep.Settings.Name.IndexOf(pat, StringComparison.OrdinalIgnoreCase) >= 0);
                if (matched != null) break;
            }

            if (matched == null)
            {
                string allNames = string.Join(", ", points.Where(e => e?.Settings?.Name != null).Select(e => e.Settings.Name));
                FastMenuPlugin.Log.LogInfo($"[DevTools] Available exfils: {allNames}");
                SetStatus($"Выход «{label}» не найден. Доступны: {allNames}");
                return;
            }

            TeleportPlayer(matched.transform.position + Vector3.up * 0.5f, 0f, $"Выход {matched.Settings.Name}");
        }

        private void TeleportToFlareCorpseOrExfil()
        {
            var p = DevPlayerHelper.GetLocalPlayer();
            if (p == null)
            {
                SetStatus("Телепорт к трупу с файером работает только в рейде.");
                return;
            }

            // 1. Ищем труп/контейнер/лут с зелёным сигнальным патроном (RSP-30 Green: 62178be9d0050232da3485d9 / flare)
            foreach (var lc in Resources.FindObjectsOfTypeAll<EFT.Interactive.LootableContainer>())
            {
                if (lc == null || !lc.gameObject.scene.IsValid() || lc.ItemOwner?.RootItem == null) continue;
                bool hasFlare = lc.ItemOwner.RootItem.GetAllItems().Any(it =>
                    it != null && (it.StringTemplateId == "62178be9d0050232da3485d9" ||
                                   (it.Name != null && it.Name.IndexOf("flare", StringComparison.OrdinalIgnoreCase) >= 0)));
                if (hasFlare)
                {
                    TeleportPlayer(lc.transform.position + new Vector3(0f, 0.5f, -0.8f), 0f, "Труп/контейнер с файером");
                    return;
                }
            }
            foreach (var li in Resources.FindObjectsOfTypeAll<EFT.Interactive.LootItem>())
            {
                if (li == null || !li.gameObject.scene.IsValid() || li.Item == null) continue;
                if (li.Item.StringTemplateId == "62178be9d0050232da3485d9" ||
                    (li.Item.Name != null && li.Item.Name.IndexOf("flare", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    TeleportPlayer(li.transform.position + new Vector3(0f, 0.5f, -0.8f), 0f, "Файер на земле/трупе");
                    return;
                }
            }

            SetStatus("Телепорт к трупу с файером: используйте точку 6.");
        }

        private void RunUndressDiagnostics()
        {
            var invCtrl = CustomDragState.InvController;
            var equip = invCtrl?.Inventory?.Equipment;
            var stashGrid = invCtrl?.Inventory?.Stash?.Grid;
            if (invCtrl == null || equip == null || stashGrid == null)
            {
                SetStatus("Нет активного инвентаря/схрона.");
                return;
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== UNDRESS DIAGNOSTICS ===");
            sb.AppendLine($"IsActuallyInRaid={CustomDragState.IsActuallyInRaid}, IsRaidLoadingLocked={CustomDragState.IsRaidLoadingLocked}, InvLocked={invCtrl.Locked}, Suppress={CustomDragState.SuppressCharRefresh}");
            sb.AppendLine($"DraggedItem={CustomDragState.DraggedItem?.LocalizedShortName() ?? "none"}, DraggedGroup={CustomDragState.DraggedGroup.Count}, IsScav={CustomDragState.IsScavSelected}");

            int canMoveCount = 0;
            int failCount = 0;
            foreach (var sl in equip.AllSlots)
            {
                if (sl?.ContainedItem == null) continue;
                var it = sl.ContainedItem;
                bool ownerOk = it.Owner == invCtrl;
                bool canQuick = CustomDragState.CanQuickOrGroupMoveItem(invCtrl, it);
                bool hasSpace = stashGrid.TryFindLocationForItem(it, out var stashAddr);
                string simStr = "no-space";
                if (hasSpace && stashAddr != null)
                {
                    var sim = EFT.InventoryLogic.ItemManipulator.Move(it, stashAddr, invCtrl, true);
                    simStr = sim.Succeeded ? "OK" : $"FAIL({sim.Error})";
                    if (sim.Succeeded) canMoveCount++; else failCount++;
                }
                else
                {
                    failCount++;
                }
                sb.AppendLine($"  Slot {sl.ID}: {it.LocalizedShortName()} | ownerOk={ownerOk}, canQuick={canQuick}, locked={sl.Locked}, sim={simStr}");
            }

            string report = sb.ToString();
            FastMenuPlugin.Log.LogInfo(report);
            DevMenuAutotest.LogLiveEvent(report);
            SetStatus($"Тест снятия: OK={canMoveCount}, FAIL={failCount} (см. LogOutput.log и autotest_log.txt)");
        }
    }
}
