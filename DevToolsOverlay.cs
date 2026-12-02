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

        private float _nextContextRefresh;
        private string _lastContextKey = "";

        private const string RubTpl = "5449016a4bdc2d6f028b456f";
        private const string UsdTpl = "5696686a4bdc2da3298b456a";
        private const string EurTpl = "569668774bdc2da2298b4568";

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
            _font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f != null && f.name.Contains("Bender"))
                    ?? TMP_Settings.defaultFontAsset;

            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32500;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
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

            // Прокручиваемое тело окна
            var (scrollGo, body) = FastMenuWidgets.CreateVerticalScroll(_windowGo.transform, "DevBodyScroll");
            var scrt = scrollGo.GetComponent<RectTransform>();
            scrt.anchorMin = new Vector2(0.02f, 0.07f);
            scrt.anchorMax = new Vector2(0.98f, 0.94f);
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

            // --- 1. ДЕНЬГИ ---
            AddSectionHeader(body, "ДЕНЬГИ (В СХРОН)");
            var moneyRow = FastMenuWidgets.CreateRect("MoneyRow", body, Vector2.zero, Vector2.one, Color.clear);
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
            AddSectionHeader(body, "ПЕРСОНАЖ И РЕЙД");
            _godCheckLbl = AddToggleRow(body, "Бессмертие (God Mode)", () =>
            {
                DevModeState.GodMode = !DevModeState.GodMode;
                RefreshToggleLabels();
                SetStatus(DevModeState.GodMode ? "Бессмертие ВКЛЮЧЕНО." : "Бессмертие ВЫКЛЮЧЕНО.");
            });

            _hungerCheckLbl = AddToggleRow(body, "  └ Не умирать от голода и воды", () =>
            {
                DevModeState.NoHungerDehydration = !DevModeState.NoHungerDehydration;
                RefreshToggleLabels();
                SetStatus(DevModeState.NoHungerDehydration ? "Защита от голода и воды ВКЛЮЧЕНА." : "Голод и вода работают как обычно.");
            });

            _staminaCheckLbl = AddToggleRow(body, "Бесконечная выносливость", () =>
            {
                DevModeState.InfiniteStamina = !DevModeState.InfiniteStamina;
                RefreshToggleLabels();
                SetStatus(DevModeState.InfiniteStamina ? "Бесконечная выносливость ВКЛЮЧЕНА." : "Выносливость работает как обычно.");
            });

            _weightCheckLbl = AddToggleRow(body, "Без перегруза", () =>
            {
                DevModeState.NoOverweight = !DevModeState.NoOverweight;
                RefreshToggleLabels();
                SetStatus(DevModeState.NoOverweight ? "Перегруз ОТКЛЮЧЁН." : "Перегруз работает как обычно.");
            });

            var raidToolsRow = FastMenuWidgets.CreateRect("RaidToolsRow", body, Vector2.zero, Vector2.one, Color.clear);
            raidToolsRow.AddComponent<LayoutElement>().preferredHeight = 30f;
            var hlgRaid = raidToolsRow.AddComponent<HorizontalLayoutGroup>();
            hlgRaid.spacing = 6f;
            hlgRaid.childControlWidth = true;
            hlgRaid.childControlHeight = true;
            hlgRaid.childForceExpandWidth = true;

            FastMenuWidgets.CreateButton(raidToolsRow.transform, _font, "Вылечить всё в рейде", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => SetStatus(DevPlayerHelper.HealLocalPlayerFull()));
            FastMenuWidgets.CreateButton(raidToolsRow.transform, _font, "Обновить интерфейс", 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    CustomDragState.OnStashRefreshRequested?.Invoke();
                    CustomDragState.OnRefreshRequested?.Invoke();
                    RefreshState(true);
                    SetStatus("Интерфейс обновлён.");
                });

            // --- 2b. УРОВЕНЬ И НАВЫКИ ---
            AddSectionHeader(body, "УРОВЕНЬ И НАВЫКИ");
            var lvlRow = FastMenuWidgets.CreateRect("PlayerLevelRow", body, Vector2.zero, Vector2.one, Color.clear);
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

            var skillsHdrRow = FastMenuWidgets.CreateRect("SkillsHdrRow", body, Vector2.zero, Vector2.one, Color.clear);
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

            var allMaxBtn = FastMenuWidgets.CreateButton(skillsHdrRow.transform, _font, "Все: 51", 11.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, MaxAllSkills);
            var amrt = allMaxBtn.GetComponent<RectTransform>();
            amrt.anchorMin = new Vector2(0.74f, 0.04f);
            amrt.anchorMax = new Vector2(0.99f, 0.96f);
            amrt.offsetMin = Vector2.zero;
            amrt.offsetMax = Vector2.zero;

            var skContGo = FastMenuWidgets.CreateRect("DevSkillsList", body, Vector2.zero, Vector2.one, Color.clear);
            _skillsContainer = skContGo.GetComponent<RectTransform>();
            var skvlg = skContGo.AddComponent<VerticalLayoutGroup>();
            skvlg.spacing = 3f;
            skvlg.childControlWidth = true;
            skvlg.childControlHeight = true;
            skvlg.childForceExpandWidth = true;
            skvlg.childForceExpandHeight = false;
            skContGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // --- 3. УБЕЖИЩЕ ---
            AddSectionHeader(body, "УБЕЖИЩЕ (ОТКРЫТАЯ КОМНАТА)");
            _hideoutRoomLbl = FastMenuWidgets.CreateText(body, _font, "Откройте комнату в Убежище", 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _hideoutRoomLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            var hideRow = FastMenuWidgets.CreateRect("HideoutDevRow", body, Vector2.zero, Vector2.one, Color.clear);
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

            // --- 4. ЗАДАЧИ ВЫБРАННОГО КВЕСТА ---
            AddSectionHeader(body, "ЗАДАЧИ ВЫБРАННОГО КВЕСТА");
            _questHeaderLbl = FastMenuWidgets.CreateText(body, _font, "Откройте раздел Квесты и выберите квест", 12f,
                Vector2.zero, Vector2.one, TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextDim);
            _questHeaderLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            var qContGo = FastMenuWidgets.CreateRect("DevQuestTasks", body, Vector2.zero, Vector2.one, Color.clear);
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
            _statusLbl = FastMenuWidgets.CreateText(_windowGo.transform, _font, "Готово.", 11.5f,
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

                var lbl = FastMenuWidgets.CreateText(row.transform, _font, $"{skName}  <color=#E0C060>(Ур. {sk.Level})</color>", 11.5f,
                    new Vector2(0.02f, 0f), new Vector2(0.60f, 1f),
                    TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
                lbl.enableWordWrapping = false;
                lbl.overflowMode = TextOverflowModes.Ellipsis;

                void AddStepBtn(string btnText, float xMin, float xMax, int targetDelta, bool isMax)
                {
                    var b = FastMenuWidgets.CreateButton(row.transform, _font, btnText, 10.5f,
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
    }
}
