using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI.Builds;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FastMenu
{
    internal class CustomMessagesView : MonoBehaviour
    {
        private SocialNetwork? _social;
        private InventoryController? _invController;
        private TMP_FontAsset? _font;
        private RectTransform _listContent = null!;
        private RectTransform _chatContent = null!;
        private RectTransform _attachContent = null!;
        private GameObject _attachGridHost = null!;
        private TextMeshProUGUI _chatHeader = null!;
        private TextMeshProUGUI _attachHeader = null!;
        private Button _backBtn = null!;
        private Button _claimBtn = null!;
        private ChatShared.UpdatableChatDialogue? _selectedDialogue;
        private string _selectedTitle = "";
        private static HashSet<string>? _readMessageIds;

        private static HashSet<string> EnsureReadMessagesLoaded()
        {
            if (_readMessageIds != null) return _readMessageIds;
            _readMessageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string raw = PlayerPrefs.GetString("FastMenu_ReadMsgIds", "");
            if (!string.IsNullOrEmpty(raw))
            {
                foreach (var id in raw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                    _readMessageIds.Add(id);
            }
            return _readMessageIds;
        }

        private static void MarkMessageRead(string? msgId)
        {
            if (string.IsNullOrEmpty(msgId)) return;
            var set = EnsureReadMessagesLoaded();
            if (set.Add(msgId))
            {
                if (set.Count > 2000)
                {
                    var trimmed = set.Skip(set.Count - 1800).ToList();
                    set.Clear();
                    foreach (var t in trimmed) set.Add(t);
                }
                PlayerPrefs.SetString("FastMenu_ReadMsgIds", string.Join("|", set));
                PlayerPrefs.Save();
            }
        }

        public void Init(SocialNetwork? social, InventoryController? invController, TMP_FontAsset? font)
        {
            _social = social;
            _invController = invController;
            _font = font;

            // 1. Left: Traders / Dialogues (0.01 .. 0.14 X)
            var listPanel = FastMenuWidgets.CreatePanel("DialoguesList", transform,
                new Vector2(0.01f, 0.01f), new Vector2(0.14f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);
            var (dlgScrollGo, content) = FastMenuWidgets.CreateVerticalScroll(listPanel.transform, "DialoguesScroll");
            if (dlgScrollGo.verticalScrollbar != null)
            {
                dlgScrollGo.verticalScrollbar.gameObject.SetActive(false);
                dlgScrollGo.verticalScrollbar = null;
            }
            var dsrt = dlgScrollGo.GetComponent<RectTransform>();
            dsrt.anchorMin = new Vector2(0f, 0.08f);
            dsrt.anchorMax = new Vector2(1f, 1f);
            dsrt.offsetMin = new Vector2(4f, 4f);
            dsrt.offsetMax = new Vector2(-4f, -4f);
            _listContent = content;

            var markAllReadBtn = FastMenuWidgets.CreateButton(listPanel.transform, _font, Loc.T("ПРОЧИТАТЬ ВСЕ", "MARK ALL READ"), 11.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, OnMarkAllReadClicked);
            var marTxt = markAllReadBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (marTxt != null) { marTxt.enableAutoSizing = true; marTxt.fontSizeMin = 8.5f; marTxt.fontSizeMax = 11.5f; }
            var ratrt = markAllReadBtn.GetComponent<RectTransform>();
            ratrt.anchorMin = new Vector2(0.04f, 0.01f);
            ratrt.anchorMax = new Vector2(0.96f, 0.07f);
            ratrt.offsetMin = Vector2.zero;
            ratrt.offsetMax = Vector2.zero;
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 2. Middle: Chat Messages (0.15 .. 0.54 X)
            var chatPanel = FastMenuWidgets.CreatePanel("ChatPanel", transform,
                new Vector2(0.15f, 0.01f), new Vector2(0.54f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            _chatHeader = FastMenuWidgets.CreateText(chatPanel.transform, _font, Loc.T("Выберите диалог слева", "Select a dialogue on the left"), 13.5f,
                new Vector2(0.02f, 0.92f), new Vector2(0.80f, 0.99f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            _backBtn = FastMenuWidgets.CreateButton(chatPanel.transform, _font, Loc.Eft("BACK", "НАЗАД", "BACK"), 11f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () =>
                {
                    if (_selectedDialogue != null) SelectDialogue(_selectedDialogue, _selectedTitle);
                });
            var bbrt = _backBtn.GetComponent<RectTransform>();
            bbrt.anchorMin = new Vector2(0.81f, 0.925f);
            bbrt.anchorMax = new Vector2(0.98f, 0.985f);
            bbrt.offsetMin = Vector2.zero;
            bbrt.offsetMax = Vector2.zero;
            _backBtn.gameObject.SetActive(false);

            var (scrollGo, chatContent) = FastMenuWidgets.CreateVerticalScroll(chatPanel.transform, "ChatScroll");
            var srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.01f, 0.01f);
            srt.anchorMax = new Vector2(0.99f, 0.91f);
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = Vector2.zero;
            _chatContent = chatContent;
            var cvlg = chatContent.gameObject.AddComponent<VerticalLayoutGroup>();
            cvlg.padding = new RectOffset(8, 8, 6, 6);
            cvlg.spacing = 4f;
            cvlg.childControlWidth = true;
            cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            chatContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 3. Right: Message Attachments Inventory (0.55 .. 0.99 X)
            var attachPanel = FastMenuWidgets.CreatePanel("AttachmentsPanel", transform,
                new Vector2(0.55f, 0.01f), new Vector2(0.99f, 0.99f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            _attachHeader = FastMenuWidgets.CreateText(attachPanel.transform, _font, Loc.T("ИНВЕНТАРЬ СООБЩЕНИЙ", "MESSAGE ATTACHMENTS"), 13f,
                new Vector2(0.02f, 0.92f), new Vector2(0.98f, 0.99f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            var attachGridHost = FastMenuWidgets.CreateRect("AttachGridHost", attachPanel.transform,
                new Vector2(0.01f, 0.105f), new Vector2(0.99f, 0.915f), Color.clear);
            _attachGridHost = attachGridHost;
            FastMenuWidgets.CreateStashStyleGrid(attachGridHost.transform, "MsgAttachmentsGrid", CustomDragState.CurrentStashCellSize, out _attachContent);
            _attachGridHost.SetActive(false);

            _claimBtn = FastMenuWidgets.CreateButton(attachPanel.transform, _font, Loc.Eft("RECEIVE ALL", "ЗАБРАТЬ ВСЁ", "RECEIVE ALL"), 13f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, OnClaimClicked);
            var cbrt = _claimBtn.GetComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0.03f, 0.015f);
            cbrt.anchorMax = new Vector2(0.97f, 0.09f);
            cbrt.offsetMin = Vector2.zero;
            cbrt.offsetMax = Vector2.zero;
            _claimBtn.gameObject.SetActive(false);

            Refresh();
        }

        public void Rebind(SocialNetwork? social, InventoryController? invController)
        {
            if (social != null) _social = social;
            if (invController != null) _invController = invController;
            Refresh();
        }

        private static int _cachedTotalRewardItems;
        private static bool _isScanningRewards;
        private static float _nextRewardScanAt;
        private static readonly HashSet<string> _preloadedDialogIds = new();

        public static void InvalidateRewardCountCache()
        {
            _nextRewardScanAt = 0f;
        }

        private static async System.Threading.Tasks.Task ScanAllRewardItemsAsync(SocialNetwork social)
        {
            if (_isScanningRewards || social?.Dialogues == null) return;
            _isScanningRewards = true;
            try
            {
                int total = 0;
                var dlgs = social.Dialogues.Where(d => d != null && (d.HasMessagesWithRewards || d.AttachmentsNew > 0)).ToList();
                foreach (var dlg in dlgs)
                {
                    var tcs = new System.Threading.Tasks.TaskCompletionSource<int>();
                    try
                    {
                        social.AllAttachmentsFromDialog(dlg._id, msgs =>
                        {
                            int cnt = 0;
                            if (msgs != null)
                            {
                                foreach (var m in msgs)
                                {
                                    var list = m?.Items?.Stash?.Grid?.Items;
                                    if (list != null) cnt += list.Count(x => x != null);
                                }
                            }
                            tcs.TrySetResult(cnt);
                        });
                    }
                    catch { tcs.TrySetResult(0); }

                    var completed = await System.Threading.Tasks.Task.WhenAny(tcs.Task, System.Threading.Tasks.Task.Delay(3000));
                    if (completed == tcs.Task)
                        total += tcs.Task.Result;
                }
                _cachedTotalRewardItems = total;
            }
            finally
            {
                _isScanningRewards = false;
            }
        }

        public static (int Unread, int Rewards) GetTotalUnreadAndRewardCounts(SocialNetwork? social)
        {
            if (social?.Dialogues == null) return (0, 0);
            var readSet = EnsureReadMessagesLoaded();
            int unread = 0;
            foreach (var dlg in social.Dialogues)
            {
                if (dlg == null) continue;
                if (!dlg.MessagesLoaded && !dlg.Updating && _preloadedDialogIds.Add(dlg._id))
                {
                    try { social.UpdateDialogMessages(dlg, 0); } catch { }
                }
                if (dlg.ChatMessages != null && dlg.ChatMessages.Count > 0)
                {
                    foreach (var msg in dlg.ChatMessages)
                    {
                        if (msg != null && !string.IsNullOrEmpty(msg._id) && !readSet.Contains(msg._id))
                            unread++;
                    }
                }
                else
                {
                    unread += Math.Max(0, dlg.New);
                }
            }

            if (Time.unscaledTime >= _nextRewardScanAt && !_isScanningRewards)
            {
                _nextRewardScanAt = Time.unscaledTime + 12f;
                _ = ScanAllRewardItemsAsync(social);
            }

            return (unread, _cachedTotalRewardItems);
        }

        private bool _requestedDialogueListUpdate;
        private bool _isUpdatingDialogueList;

        public void Refresh()
        {
            if (_listContent == null || _social?.Dialogues == null) return;
            if (!_requestedDialogueListUpdate && !_isUpdatingDialogueList)
            {
                _requestedDialogueListUpdate = true;
                _isUpdatingDialogueList = true;
                try
                {
                    _social.UpdateDialogueList(() =>
                    {
                        _isUpdatingDialogueList = false;
                        if (this != null && gameObject != null) Refresh();
                    });
                }
                catch
                {
                    _isUpdatingDialogueList = false;
                }
            }
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                Destroy(_listContent.GetChild(i).gameObject);

            var traders = new List<EFT.Trading.Trader>();
            var seenTraders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void CollectTraders(IEnumerable<EFT.Trading.Trader>? src)
            {
                if (src == null) return;
                foreach (var t in src)
                {
                    if (t != null && !string.IsNullOrEmpty(t.Id) && seenTraders.Add(t.Id))
                        traders.Add(t);
                }
            }
            CollectTraders(CustomDragState.TradingSession?.DisplayableTraders);
            CollectTraders(CustomDragState.EftSession?.Traders);

            foreach (var dlg in _social.Dialogues.Where(d => d != null).OrderByDescending(d => d.Pinned))
            {
                if (dlg == null) continue;
                var captured = dlg;
                string title = "";
                try { title = _social.GetDialogueHeaderByType(dlg); } catch { }
                if (string.IsNullOrEmpty(title)) title = dlg.Name ?? dlg._id;
                string badge = dlg.HasMessagesWithRewards ? " ★" : "";

                var card = FastMenuWidgets.CreatePanel($"Dlg_{dlg._id}", _listContent, Vector2.zero, Vector2.one,
                    _selectedDialogue == dlg ? FastMenuWidgets.BtnActive : new Color(0.08f, 0.09f, 0.10f, 1f),
                    dlg.HasMessagesWithRewards ? FastMenuWidgets.TextGold : FastMenuWidgets.BorderOlive);
                var cle = card.AddComponent<LayoutElement>();
                cle.preferredHeight = 110f;
                cle.minHeight = 110f;

                if (dlg.Pinned)
                {
                    var pinTxt = FastMenuWidgets.CreateText(card.transform, _font, Loc.T("ЗАКР.", "PIN"), 8f,
                        new Vector2(0.05f, 0.80f), new Vector2(0.45f, 0.96f),
                        TextAlignmentOptions.TopLeft, FastMenuWidgets.TextGold);
                    pinTxt.raycastTarget = false;
                }

                var matchedTrader = traders.FirstOrDefault(t =>
                    string.Equals(t.Id, dlg._id, StringComparison.OrdinalIgnoreCase) ||
                    (dlg.ActiveUsers != null && dlg.ActiveUsers.Any(u => u != null && string.Equals(u.Id, t.Id, StringComparison.OrdinalIgnoreCase))) ||
                    string.Equals(t.LocalizedName, title, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.Settings?.Nickname?.Localized(), title, StringComparison.OrdinalIgnoreCase));
                if (matchedTrader != null)
                {
                    title = Loc.TraderName(matchedTrader, title);
                    var ig = FastMenuWidgets.CreateRect("Avatar", card.transform, new Vector2(0.05f, 0.24f), new Vector2(0.95f, 0.96f), Color.clear);
                    var img = ig.GetComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    _ = matchedTrader.GetAndAssignAvatar(img, System.Threading.CancellationToken.None);
                }

                FastMenuWidgets.CreateText(card.transform, _font, title + badge, 10.5f,
                    new Vector2(0.03f, 0.02f), new Vector2(0.97f, matchedTrader != null ? 0.24f : 0.96f),
                    TextAlignmentOptions.Center, dlg.HasMessagesWithRewards ? FastMenuWidgets.TextGold : FastMenuWidgets.TextBeige);

                string capturedTitle = title;
                card.AddComponent<Button>().onClick.AddListener(() => SelectDialogue(captured, capturedTitle));
                var rClick = card.AddComponent<DialogueRightClickHandler>();
                rClick.OnRightClick = pos => ShowDialogueContextMenu(captured, capturedTitle, pos);
            }
        }

        private sealed class DialogueRightClickHandler : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
        {
            public Action<Vector2>? OnRightClick;
            public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right)
                    OnRightClick?.Invoke(eventData.position);
            }
        }

        private void ShowDialogueContextMenu(ChatShared.UpdatableChatDialogue dlg, string title, Vector2 screenPos)
        {
            if (_social == null || dlg == null) return;
            Transform canvasRoot = GetComponentInParent<Canvas>()?.transform ?? transform;

            var blocker = FastMenuWidgets.CreateContextMenuBlocker(canvasRoot);

            var menu = FastMenuWidgets.CreatePanel("DialogueContextMenu", blocker.transform, Vector2.zero, Vector2.zero,
                new Color(0.06f, 0.065f, 0.075f, 0.99f), FastMenuWidgets.BorderOlive);
            var mrt = menu.GetComponent<RectTransform>();
            mrt.pivot = new Vector2(0f, 1f);
            mrt.anchorMin = new Vector2(0f, 0f);
            mrt.anchorMax = new Vector2(0f, 0f);
            mrt.position = new Vector2(
                Mathf.Clamp(screenPos.x, 8f, Math.Max(8f, Screen.width - 210f)),
                Mathf.Clamp(screenPos.y, 140f, Math.Max(140f, Screen.height - 8f)));
            mrt.sizeDelta = new Vector2(204f, 10f);

            var vlg = menu.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 3f;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            menu.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            void AddOption(string label, Color textColor, Action action)
            {
                var btn = FastMenuWidgets.CreateButton(menu.transform, _font, label, 11.5f,
                    FastMenuWidgets.BtnNormal, textColor, () =>
                    {
                        FastMenuWidgets.CloseContextMenu();
                        action();
                    });
                btn.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
            }

            // 1. PinDialog / UnpinDialog
            if (dlg.Pinned)
            {
                AddOption(Loc.T("ОТКРЕПИТЬ ДИАЛОГ", "UNPIN DIALOGUE"), FastMenuWidgets.TextGold, () =>
                {
                    try { _social.UnpinDialog(dlg); } catch { }
                    Refresh();
                });
            }
            else
            {
                AddOption(Loc.T("ЗАКРЕПИТЬ ДИАЛОГ", "PIN DIALOGUE"), FastMenuWidgets.TextGold, () =>
                {
                    try { _social.PinDialog(dlg); } catch { }
                    Refresh();
                });
            }

            // 2. DeleteDialogMessages
            AddOption(Loc.T("ОЧИСТИТЬ СООБЩЕНИЯ", "CLEAR MESSAGES"), FastMenuWidgets.TextBeige, () =>
            {
                ShowDialogueConfirmDialog(
                    Loc.T($"Очистить сообщения в «{title}»?", $"Clear messages in \"{title}\"?"),
                    () =>
                    {
                        try { _social.DeleteDialogMessages(dlg); } catch { }
                        Refresh();
                        if (_selectedDialogue == dlg) SelectDialogue(dlg, title);
                    });
            });

            // 3. DeleteDialog (только для ЧВК / игроков / групповых чатов)
            if (dlg.Type == ChatShared.EMessageType.UserMessage || dlg.Type == ChatShared.EMessageType.GroupChatMessage)
            {
                AddOption(Loc.T("УДАЛИТЬ ДИАЛОГ", "DELETE DIALOGUE"), new Color(0.95f, 0.55f, 0.55f, 1f), () =>
                {
                    ShowDialogueConfirmDialog(
                        Loc.T($"Удалить диалог с «{title}»?", $"Delete dialogue with \"{title}\"?"),
                        () =>
                        {
                            try { _social.DeleteDialog(dlg); } catch { }
                            if (_selectedDialogue == dlg)
                            {
                                _selectedDialogue = null;
                                _selectedTitle = "";
                                if (_chatHeader != null)
                                    _chatHeader.text = Loc.T("Выберите диалог слева", "Select a dialogue on the left");
                                if (_chatContent != null)
                                {
                                    for (int i = _chatContent.childCount - 1; i >= 0; i--)
                                        Destroy(_chatContent.GetChild(i).gameObject);
                                }
                            }
                            Refresh();
                        });
                });
            }
        }

        private void ShowDialogueConfirmDialog(string question, Action onConfirm)
        {
            Transform root = GetComponentInParent<Canvas>()?.transform ?? transform;
            var oldConfirm = root.Find("DialogueActionConfirmDialog");
            if (oldConfirm != null) Destroy(oldConfirm.gameObject);

            var dlg = FastMenuWidgets.CreatePanel("DialogueActionConfirmDialog", root,
                new Vector2(0.37f, 0.40f), new Vector2(0.63f, 0.58f),
                new Color(0.06f, 0.065f, 0.07f, 0.99f), FastMenuWidgets.TextGold);

            var qTxt = FastMenuWidgets.CreateText(dlg.transform, _font, question, 13.5f,
                new Vector2(0.06f, 0.48f), new Vector2(0.94f, 0.90f), TextAlignmentOptions.Center, FastMenuWidgets.TextGold);
            qTxt.enableWordWrapping = true;

            var yesBtn = FastMenuWidgets.CreateButton(dlg.transform, _font, Loc.T("ДА", "YES"), 12.5f,
                FastMenuWidgets.BtnActive, Color.white, () =>
                {
                    Destroy(dlg);
                    onConfirm();
                });
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.08f, 0.12f);
            yrt.anchorMax = new Vector2(0.46f, 0.38f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(dlg.transform, _font, Loc.T("НЕТ", "NO"), 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => Destroy(dlg));
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.54f, 0.12f);
            nrt.anchorMax = new Vector2(0.92f, 0.38f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private void SelectDialogue(ChatShared.UpdatableChatDialogue dlg, string title)
        {
            _selectedDialogue = dlg;
            _selectedTitle = title;
            _chatHeader.text = title;
            _backBtn.gameObject.SetActive(false);

            if (_social != null)
            {
                try { _social.SetSelectedStatus(dlg, true); } catch { }
                if (!dlg.MessagesLoaded)
                {
                    if (!dlg.Updating)
                    {
                        try { _social.UpdateDialogMessages(dlg, 0); } catch { }
                    }
                    _ = WaitAndReloadDialogueAsync(dlg, title);
                }
            }

            for (int i = _chatContent.childCount - 1; i >= 0; i--)
                Destroy(_chatContent.GetChild(i).gameObject);

            if (dlg.ChatMessages != null)
            {
                var msgs = dlg.ChatMessages.Where(m => m != null).Reverse().Take(40).ToList();
                if (msgs.Count == 0 && !dlg.MessagesLoaded)
                {
                    var loadBox = FastMenuWidgets.CreateRect("MsgLoadingBox", _chatContent, Vector2.zero, Vector2.one, Color.clear);
                    loadBox.AddComponent<LayoutElement>().preferredHeight = 56f;
                    FastMenuWidgets.CreateText(loadBox.transform, _font, Loc.T("Загрузка сообщений с сервера...", "Loading messages from server..."), 11.5f,
                        new Vector2(0.05f, 0.45f), new Vector2(0.95f, 0.95f), TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                    var barBg = FastMenuWidgets.CreatePanel("MsgLoadBarBg", loadBox.transform,
                        new Vector2(0.18f, 0.16f), new Vector2(0.82f, 0.36f),
                        new Color(0.06f, 0.065f, 0.075f, 1f), FastMenuWidgets.BorderOlive);
                    var barFill = FastMenuWidgets.CreateRect("MsgLoadBarFill", barBg.transform,
                        Vector2.zero, new Vector2(0.2f, 1f), FastMenuWidgets.TextGold);
                    barFill.AddComponent<MsgLoadBarAnimator>();
                }
                else if (msgs.Count == 0)
                {
                    var emptyTxt = FastMenuWidgets.CreateText(_chatContent, _font, Loc.T("Сообщений нет", "No messages"), 11.5f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
                    emptyTxt.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
                }
                foreach (var msg in msgs)
                {
                    var capturedMsg = msg;
                    string? tplLoc = !string.IsNullOrEmpty(msg.templateId) && !Loc.MatchesGameCulture && Loc.TryEftRaw(msg.templateId, out var tTxt) ? tTxt : null;
                    string rawTxt = tplLoc ?? (!string.IsNullOrEmpty(msg.Text) ? msg.Text : (!string.IsNullOrEmpty(msg.templateId) ? Loc.Key(msg.templateId) : Loc.T("Сообщение", "Message")));
                    string oneLine = rawTxt.Replace("\n", " ").Replace("\r", "");
                    if (oneLine.Length > 85) oneLine = oneLine[..85] + "...";
                    string star = msg.HasRewards ? "★ " : "";
                    string date = msg.LocalDateTime != default ? msg.LocalDateTime.ToString("dd.MM HH:mm") + "  " : "";

                    bool isRead = !string.IsNullOrEmpty(msg._id) && EnsureReadMessagesLoaded().Contains(msg._id);
                    Color borderColor = !isRead ? FastMenuWidgets.TextGold : new Color(0.35f, 0.36f, 0.38f, 0.85f);

                    var row = FastMenuWidgets.CreatePanel($"Msg_{msg._id}", _chatContent, Vector2.zero, Vector2.one,
                        FastMenuWidgets.BtnNormal, borderColor);
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = 34f;
                    rle.minHeight = 34f;

                    var openBtn = FastMenuWidgets.CreateButton(row.transform, _font,
                        $"<color=#E0C060>{star}{date}</color>{oneLine}", 11.5f,
                        Color.clear, FastMenuWidgets.TextBeige, () => OpenMessageDetail(dlg, capturedMsg, title));
                    var obrt = openBtn.GetComponent<RectTransform>();
                    obrt.anchorMin = new Vector2(0.01f, 0f);
                    obrt.anchorMax = new Vector2(0.99f, 1f);
                    obrt.offsetMin = Vector2.zero;
                    obrt.offsetMax = Vector2.zero;
                    var otmp = openBtn.GetComponentInChildren<TextMeshProUGUI>();
                    if (otmp != null) otmp.alignment = TextAlignmentOptions.MidlineLeft;
                }
            }
            _claimBtn.gameObject.SetActive(dlg.HasMessagesWithRewards && _invController != null);
            RefreshAttachmentsGrid(dlg);
        }

        private sealed class MsgLoadBarAnimator : MonoBehaviour
        {
            private RectTransform? _rt;
            private void Awake() => _rt = GetComponent<RectTransform>();
            private void Update()
            {
                if (_rt == null) return;
                float t = Mathf.Repeat(Time.unscaledTime * 1.1f, 1f);
                float x0 = Mathf.Clamp01(t - 0.28f);
                float x1 = Mathf.Clamp01(t + 0.06f);
                _rt.anchorMin = new Vector2(x0, 0f);
                _rt.anchorMax = new Vector2(x1, 1f);
            }
        }

        private async System.Threading.Tasks.Task WaitAndReloadDialogueAsync(ChatShared.UpdatableChatDialogue dlg, string title)
        {
            for (int i = 0; i < 20; i++)
            {
                await System.Threading.Tasks.Task.Delay(150);
                if (this == null || gameObject == null || _selectedDialogue != dlg) return;
                if (dlg.MessagesLoaded || !dlg.Updating) break;
            }
            if (this != null && gameObject != null && _selectedDialogue == dlg)
                SelectDialogue(dlg, title);
        }

        private readonly List<Item> _currentAttachmentItems = new();
        private readonly HashSet<Item> _selectedAttachItems = new();
        private readonly Dictionary<Item, Image> _attachTileBgs = new();

        private void RefreshAttachmentsGrid(ChatShared.UpdatableChatDialogue dlg)
        {
            if (_attachContent == null || _social == null) return;
            for (int i = _attachContent.childCount - 1; i >= 0; i--)
                Destroy(_attachContent.GetChild(i).gameObject);

            _selectedAttachItems.Clear();
            _attachTileBgs.Clear();
            if (_attachHeader != null) _attachHeader.text = Loc.T("ИНВЕНТАРЬ СООБЩЕНИЙ (ЗАГРУЗКА...)", "MESSAGE ATTACHMENTS (LOADING...)");
            _social.AllAttachmentsFromDialog(dlg._id, msgs =>
            {
                RenderAttachmentMessages(msgs);
            });
        }

        private void RefreshAttachmentsGridForMessage(ChatShared.UpdatableChatDialogue dlg, ChatShared.DialogueChatMessage targetMsg)
        {
            if (_attachContent == null || _social == null) return;
            _selectedAttachItems.Clear();
            _attachTileBgs.Clear();
            var directItems = targetMsg.Items?.Stash?.Grid?.Items?.Where(x => x != null).ToList();
            if (directItems != null && directItems.Count > 0)
            {
                RenderAttachmentMessages(new[] { targetMsg });
                return;
            }
            _social.AllAttachmentsFromDialog(dlg._id, msgs =>
            {
                var matched = msgs?.Where(m => m != null && m._id == targetMsg._id).ToArray();
                if (matched != null && matched.Length > 0)
                    RenderAttachmentMessages(matched);
                else
                    RenderAttachmentMessages(msgs);
            });
        }

        private void RenderAttachmentMessages(ChatShared.DialogueChatMessage[]? msgs)
        {
            _currentAttachmentItems.Clear();
            if (msgs != null)
            {
                foreach (var m in msgs)
                {
                    var list = m?.Items?.Stash?.Grid?.Items;
                    if (list != null) _currentAttachmentItems.AddRange(list.Where(x => x != null));
                }
            }
            RenderAttachmentItemsList(preserveScroll: false);
        }

        private void RenderAttachmentItemsList(bool preserveScroll)
        {
            if (this == null || _attachContent == null) return;

            var attachScroll = _attachContent.GetComponentInParent<ScrollRect>();
            float savedScrollY = preserveScroll && attachScroll != null ? attachScroll.verticalNormalizedPosition : 1f;

            for (int i = _attachContent.childCount - 1; i >= 0; i--)
                Destroy(_attachContent.GetChild(i).gameObject);
            _attachTileBgs.Clear();

            var items = _currentAttachmentItems;
            _selectedAttachItems.RemoveWhere(it => it == null || !items.Contains(it));

            if (_attachHeader != null)
                _attachHeader.text = items.Count > 0
                    ? Loc.T($"ИНВЕНТАРЬ СООБЩЕНИЙ ({items.Count}) — Shift+ЛКМ: мультивыбор", $"MESSAGE ATTACHMENTS ({items.Count}) — Shift+LMB: multi-select")
                    : Loc.T("ИНВЕНТАРЬ СООБЩЕНИЙ (ПУСТО)", "MESSAGE ATTACHMENTS (EMPTY)");
            if (_claimBtn != null)
                _claimBtn.gameObject.SetActive(items.Count > 0 && _invController != null);

            if (items.Count == 0)
            {
                if (_attachGridHost != null) _attachGridHost.SetActive(false);
                _attachContent.sizeDelta = new Vector2(_attachContent.sizeDelta.x, 300f);
                InvalidateRewardCountCache();
                return;
            }
            InvalidateRewardCountCache();

            if (_attachGridHost != null) _attachGridHost.SetActive(true);

            float cell = CustomDragState.CurrentStashCellSize;
            float viewW = Math.Max(320f, ((RectTransform)_attachContent.parent).rect.width);
            int cols = Math.Max(4, Mathf.FloorToInt(viewW / cell));
            var packed = FastMenuWidgets.PackItemsTight(items, it => it, cols, out _);
            int rows = packed.Count == 0 ? 1 : packed.Max(p => p.Y + p.H);
            _attachContent.sizeDelta = new Vector2(cols * cell, Math.Max(6, rows) * cell);

            foreach (var p in packed)
            {
                var captured = p.Entry;
                string btm = captured.StackObjectsCount > 1 ? captured.StackObjectsCount.ToString() : "";
                bool isSel = _selectedAttachItems.Contains(captured);
                Color borderCol = isSel ? FastMenuWidgets.TextGreen : FastMenuWidgets.BorderOlive;
                GameObject? tileRef = null;
                tileRef = FastMenuWidgets.SpawnStashStyleTile(_attachContent, captured, p.X, p.Y, p.W, p.H, cell, _font,
                    btm, borderCol, () =>
                    {
                        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                        if (shift)
                        {
                            if (!_selectedAttachItems.Add(captured))
                                _selectedAttachItems.Remove(captured);
                            if (tileRef != null)
                            {
                                var img = tileRef.GetComponent<Image>();
                                if (img != null)
                                    img.color = _selectedAttachItems.Contains(captured)
                                        ? new Color(0.16f, 0.28f, 0.16f, 0.95f)
                                        : new Color(0.08f, 0.09f, 0.10f, 0.95f);
                            }
                            return;
                        }
                        _ = ClaimSingleItemAsync(captured);
                    });
                if (tileRef != null)
                {
                    var bgImg = tileRef.GetComponent<Image>();
                    if (bgImg != null)
                    {
                        _attachTileBgs[captured] = bgImg;
                        if (isSel) bgImg.color = new Color(0.16f, 0.28f, 0.16f, 0.95f);
                    }
                }
                var hover = tileRef.AddComponent<RagfairOfferHover>();
                hover.Item = captured;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
                tileRef.AddComponent<CanvasGroup>();
                var cDrag = tileRef.AddComponent<ClaimAttachmentDraggable>();
                cDrag.Item = captured;
                cDrag.CanvasRoot = transform.root;
                cDrag.GetMultiSelected = () => _selectedAttachItems.Count > 1 && _selectedAttachItems.Contains(captured)
                    ? _selectedAttachItems.Where(x => x != null && _currentAttachmentItems.Contains(x)).ToList()
                    : null;
                cDrag.OnClaimed = () =>
                {
                    RemoveClaimedItemsFromView(cDrag.LastDraggedItems ?? new List<Item> { captured });
                };
            }

            if (preserveScroll && attachScroll != null)
            {
                Canvas.ForceUpdateCanvases();
                attachScroll.verticalNormalizedPosition = Mathf.Clamp01(savedScrollY);
            }
        }

        private void RemoveClaimedItemsFromView(IEnumerable<Item> claimed)
        {
            foreach (var it in claimed)
            {
                _currentAttachmentItems.Remove(it);
                _selectedAttachItems.Remove(it);
            }
            RenderAttachmentItemsList(preserveScroll: true);
        }

        private void OnMarkAllReadClicked()
        {
            Transform root = GetComponentInParent<Canvas>()?.transform ?? transform;
            var oldConfirm = root.Find("MarkAllReadConfirmDialog");
            if (oldConfirm != null) Destroy(oldConfirm.gameObject);

            var dlg = FastMenuWidgets.CreatePanel("MarkAllReadConfirmDialog", root,
                new Vector2(0.38f, 0.40f), new Vector2(0.62f, 0.58f),
                new Color(0.06f, 0.065f, 0.07f, 0.99f), FastMenuWidgets.TextGold);

            FastMenuWidgets.CreateText(dlg.transform, _font, Loc.T("Прочитать все сообщения?", "Mark all messages as read?"), 14f,
                new Vector2(0.06f, 0.48f), new Vector2(0.94f, 0.90f), TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            var yesBtn = FastMenuWidgets.CreateButton(dlg.transform, _font, Loc.T("ДА", "YES"), 12.5f,
                FastMenuWidgets.BtnActive, Color.white, () =>
                {
                    Destroy(dlg);
                    MarkAllMessagesRead();
                });
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.08f, 0.12f);
            yrt.anchorMax = new Vector2(0.46f, 0.38f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(dlg.transform, _font, Loc.T("НЕТ", "NO"), 12.5f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, () => Destroy(dlg));
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.54f, 0.12f);
            nrt.anchorMax = new Vector2(0.92f, 0.38f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        private void MarkAllMessagesRead()
        {
            if (_social?.Dialogues == null) return;
            var set = EnsureReadMessagesLoaded();
            int added = 0;
            foreach (var dlg in _social.Dialogues)
            {
                if (dlg == null) continue;
                if (dlg.ChatMessages != null)
                {
                    foreach (var m in dlg.ChatMessages)
                    {
                        if (m != null && !string.IsNullOrEmpty(m._id) && set.Add(m._id))
                            added++;
                    }
                }
                if (!dlg.MessagesLoaded && !dlg.Updating)
                {
                    try { _social.UpdateDialogMessages(dlg, 0); } catch { }
                }
            }
            if (set.Count > 2000)
            {
                var trimmed = set.Skip(set.Count - 1800).ToList();
                set.Clear();
                foreach (var t in trimmed) set.Add(t);
            }
            PlayerPrefs.SetString("FastMenu_ReadMsgIds", string.Join("|", set));
            PlayerPrefs.Save();

            if (_chatHeader != null)
                _chatHeader.text = Loc.T($"Отмечено прочитанными: {added}", $"Marked as read: {added}");
            Refresh();
            if (_selectedDialogue != null) SelectDialogue(_selectedDialogue, _selectedTitle);
        }

        private async void OnClaimAllDialoguesClicked()
        {
            if (_social?.Dialogues == null || _invController?.Inventory?.Stash == null) return;
            var stash = _invController.Inventory.Stash;
            int moved = 0;
            foreach (var dlg in _social.Dialogues.Where(d => d != null).ToList())
            {
                var tcs = new System.Threading.Tasks.TaskCompletionSource<ChatShared.DialogueChatMessage[]?>();
                _social.AllAttachmentsFromDialog(dlg._id, msgs => tcs.TrySetResult(msgs));
                var msgs = await tcs.Task;
                if (msgs == null) continue;
                foreach (var m in msgs)
                {
                    var items = m?.Items?.Stash?.Grid?.Items?.ToList();
                    if (items == null) continue;
                    foreach (var item in items)
                    {
                        if (item == null) continue;
                        var res = ItemManipulator.QuickFindAppropriatePlace(
                            item, _invController, new[] { stash }, ItemManipulator.EMoveItemOrder.PickUp, true);
                        if (res.Succeeded)
                        {
                            _ = _invController.TryRunNetworkTransaction(res, null);
                            moved++;
                        }
                    }
                }
            }
            if (_chatHeader != null)
                _chatHeader.text = moved > 0 ? Loc.T($"Собрано от всех торговцев: {moved}", $"Collected from all traders: {moved}") : Loc.T("Нет предметов для сбора", "No items to collect");
            CustomDragState.OnRefreshRequested?.Invoke();
            Refresh();
            if (_selectedDialogue != null) SelectDialogue(_selectedDialogue, _selectedTitle);
        }

        private static async System.Threading.Tasks.Task<ChatShared.DialogueChatMessage[]?> FindTraderDialogueMessagesAsync(
            SocialNetwork? social, string traderId, string? traderName)
        {
            if (social?.Dialogues == null) return null;
            var dlg = social.Dialogues.FirstOrDefault(d =>
                d != null && (string.Equals(d._id, traderId, StringComparison.OrdinalIgnoreCase) ||
                              (!string.IsNullOrEmpty(traderName) && string.Equals(d.Name, traderName, StringComparison.OrdinalIgnoreCase)) ||
                              (!string.IsNullOrEmpty(traderName) && string.Equals(social.GetDialogueHeaderByType(d), traderName, StringComparison.OrdinalIgnoreCase))));
            if (dlg == null) return null;

            var tcs = new System.Threading.Tasks.TaskCompletionSource<ChatShared.DialogueChatMessage[]?>();
            social.AllAttachmentsFromDialog(dlg._id, msgs => tcs.TrySetResult(msgs));
            return await tcs.Task;
        }

        private static bool IsQuestRewardMessage(ChatShared.DialogueChatMessage? m, EFT.Quests.Quest quest)
        {
            if (m == null) return false;
            string? tplId = m.templateId;
            string? key = quest.Template?.QuestSuccessMessageKey;
            string? successTxt = quest.Template?.SuccessMessageText;

            if (!string.IsNullOrEmpty(tplId))
            {
                if (!string.IsNullOrEmpty(key) && string.Equals(tplId, key, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(successTxt) && string.Equals(tplId, successTxt, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(quest.Id) && string.Equals(tplId, quest.Id, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(quest.Template?.Id) && string.Equals(tplId, quest.Template.Id, StringComparison.OrdinalIgnoreCase))
                    return true;
                return false;
            }

            if (m.Type != ChatShared.EMessageType.QuestSuccess) return false;
            if (!string.IsNullOrEmpty(m.Text))
            {
                if (!string.IsNullOrEmpty(successTxt) && string.Equals(m.Text, successTxt, StringComparison.Ordinal))
                    return true;
                if (!string.IsNullOrEmpty(key) && string.Equals(m.Text, key.Localized(), StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        public static async System.Threading.Tasks.Task<List<Item>> GetDialogueUnclaimedItemsAsync(
            SocialNetwork? social, string traderId, string? traderName = null, bool ragfairOnly = false)
        {
            var result = new List<Item>();
            var msgs = await FindTraderDialogueMessagesAsync(social, traderId, traderName);
            if (msgs == null) return result;
            foreach (var m in msgs)
            {
                if (m == null) continue;
                if (ragfairOnly && m.Type != ChatShared.EMessageType.FleamarketMessage) continue;
                var items = m.Items?.Stash?.Grid?.Items;
                if (items != null) result.AddRange(items.Where(x => x != null));
            }
            return result;
        }

        public static async System.Threading.Tasks.Task<List<Item>> GetQuestUnclaimedItemsAsync(
            SocialNetwork? social, string traderId, string? traderName, EFT.Quests.Quest? quest)
        {
            var result = new List<Item>();
            if (quest == null) return result;
            var msgs = await FindTraderDialogueMessagesAsync(social, traderId, traderName);
            if (msgs == null) return result;
            foreach (var m in msgs)
            {
                if (!IsQuestRewardMessage(m, quest)) continue;
                var items = m?.Items?.Stash?.Grid?.Items;
                if (items != null) result.AddRange(items.Where(x => x != null));
            }
            return result;
        }

        public static async System.Threading.Tasks.Task<HashSet<EFT.Quests.Quest>> GetQuestsWithUnclaimedRewardsAsync(
            SocialNetwork? social,
            IEnumerable<EFT.Quests.Quest> quests,
            Func<string, string?>? getTraderName = null)
        {
            var result = new HashSet<EFT.Quests.Quest>();
            if (social?.Dialogues == null || quests == null) return result;

            var byTrader = quests
                .Where(q => q != null && !string.IsNullOrEmpty(q.Template?.TraderId))
                .GroupBy(q => q.Template!.TraderId!, StringComparer.OrdinalIgnoreCase);

            foreach (var grp in byTrader)
            {
                var msgs = await FindTraderDialogueMessagesAsync(social, grp.Key, getTraderName?.Invoke(grp.Key));
                if (msgs == null || msgs.Length == 0) continue;

                var questList = grp.ToList();
                foreach (var m in msgs)
                {
                    var items = m?.Items?.Stash?.Grid?.Items;
                    if (items == null || !items.Any(x => x != null)) continue;

                    foreach (var q in questList)
                    {
                        if (!result.Contains(q) && IsQuestRewardMessage(m, q))
                            result.Add(q);
                    }
                }
            }
            return result;
        }

        private static bool IsMoneyTpl(string? tpl) =>
            tpl == "5449016a4bdc2d6f028b456f" ||
            tpl == "5696686a4bdc2da3298b456a" ||
            tpl == "569668774bdc2da2298b4568";

        public static async System.Threading.Tasks.Task<bool> ClaimAttachmentItemAsync(
            InventoryController? invCtrl, Item? item, int targetX = -1, int targetY = -1, ItemRotation rot = ItemRotation.Horizontal)
        {
            var stashGrid = invCtrl?.Inventory?.Stash?.Grid;
            if (invCtrl == null || stashGrid == null || item == null) return false;

            // Если забираем любой стакающийся предмет автоматически (клик / Ctrl+клик / Забрать всё) — сначала дополняем существующие пачки в схроне
            if (targetX < 0 && targetY < 0 && item.StackMaxSize > 1)
            {
                var allStashItems = invCtrl.Inventory.Stash.GetAllItems()
                    .Where(x => x != null && x != item && x.StringTemplateId == item.StringTemplateId && x.StackObjectsCount < x.StackMaxSize)
                    .OrderByDescending(x => x.StackObjectsCount)
                    .ToList();

                foreach (var targetStack in allStashItems)
                {
                    if (item.StackObjectsCount <= 0) return true;
                    int space = targetStack.StackMaxSize - targetStack.StackObjectsCount;
                    if (space <= 0) continue;

                    if (item.StackObjectsCount <= space)
                    {
                        var mergeRes = ItemManipulator.Merge(item, targetStack, invCtrl, true);
                        if (mergeRes.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(mergeRes, null);
                            return true;
                        }
                    }
                    else
                    {
                        var transferRes = ItemManipulator.TransferMax(item, targetStack, space, invCtrl, true);
                        if (transferRes.Succeeded)
                        {
                            await invCtrl.TryRunNetworkTransaction(transferRes, null);
                        }
                    }
                }
            }

            ItemAddress? addr = null;
            if (targetX >= 0 && targetY >= 0 && stashGrid.HasFreeSpace(item, new LocationInGrid(targetX, targetY, rot)))
            {
                addr = stashGrid.CreateItemAddress(new LocationInGrid(targetX, targetY, rot));
            }
            else if (stashGrid.TryFindLocationForItem(item, out var autoAddr))
            {
                addr = autoAddr;
            }
            if (addr == null) return false;

            var res = ItemManipulator.Move(item, addr, invCtrl, true);
            if (!res.Succeeded) return false;
            await invCtrl.TryRunNetworkTransaction(res, null);
            return true;
        }

        private async System.Threading.Tasks.Task ClaimSingleItemAsync(Item item)
        {
            if (await ClaimAttachmentItemAsync(_invController, item))
            {
                CustomDragState.OnRefreshRequested?.Invoke();
                RemoveClaimedItemsFromView(new[] { item });
            }
        }

        private void OpenMessageDetail(ChatShared.UpdatableChatDialogue dlg, ChatShared.DialogueChatMessage msg, string title)
        {
            MarkMessageRead(msg._id);
            _chatHeader.text = $"{title}  ({msg.LocalDateTime:dd.MM.yyyy HH:mm})";
            _backBtn.gameObject.SetActive(true);

            for (int i = _chatContent.childCount - 1; i >= 0; i--)
                Destroy(_chatContent.GetChild(i).gameObject);

            string? tplLoc = !string.IsNullOrEmpty(msg.templateId) && !Loc.MatchesGameCulture && Loc.TryEftRaw(msg.templateId, out var tTxt) ? tTxt : null;
            string fullTxt = tplLoc ?? (!string.IsNullOrEmpty(msg.Text) ? msg.Text : (!string.IsNullOrEmpty(msg.templateId) ? Loc.Key(msg.templateId) : ""));
            var txt = FastMenuWidgets.CreateText(_chatContent, _font, fullTxt, 13f, Vector2.zero, Vector2.one,
                TextAlignmentOptions.TopLeft, FastMenuWidgets.TextBeige);
            txt.enableWordWrapping = true;
            txt.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _claimBtn.gameObject.SetActive(dlg.HasMessagesWithRewards && _invController != null);
            RefreshAttachmentsGrid(dlg);
        }

        private void OnClaimClicked()
        {
            if (_social == null || _selectedDialogue == null || _invController == null) return;
            _claimBtn.interactable = false;
            _social.AllAttachmentsFromDialog(_selectedDialogue._id, msgs => ClaimAttachments(msgs));
        }

        private async void ClaimAttachments(ChatShared.DialogueChatMessage[]? msgs)
        {
            if (_invController?.Inventory?.Stash == null)
            {
                if (_claimBtn != null) _claimBtn.interactable = true;
                return;
            }

            int moved = 0;
            if (msgs != null)
            {
                var stash = _invController.Inventory.Stash;
                foreach (var msg in msgs)
                {
                    var items = msg?.Items?.Stash?.Grid?.Items?.ToList();
                    if (items == null) continue;
                    foreach (var item in items)
                    {
                        if (await ClaimAttachmentItemAsync(_invController, item))
                            moved++;
                    }
                }
            }

            if (_claimBtn != null)
            {
                _claimBtn.interactable = true;
                _claimBtn.gameObject.SetActive(false);
            }
            _chatHeader.text = Loc.T($"Забрано в схрон предметов: {moved}", $"Claimed items to stash: {moved}");
            CustomDragState.OnRefreshRequested?.Invoke();
            Refresh();
            if (_selectedDialogue != null) SelectDialogue(_selectedDialogue, _selectedTitle);
        }
    }

    internal class ClaimAttachmentDraggable : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
    {
        public Item Item = null!;
        public Transform CanvasRoot = null!;
        public Action? OnClaimed;
        public Func<List<Item>?>? GetMultiSelected;
        public List<Item>? LastDraggedItems;
        private CanvasGroup? _cg;

        public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Left || Item == null) return;
            _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            _cg.blocksRaycasts = false;
            _cg.alpha = 0.55f;
            var iconImg = transform.Find("Icon")?.GetComponent<Image>();
            var multi = GetMultiSelected?.Invoke();
            if (multi != null && multi.Count > 1)
            {
                LastDraggedItems = multi;
                CustomDragState.BeginDragClaimItems(multi, iconImg != null ? iconImg.sprite : null, CanvasRoot, OnClaimed);
            }
            else
            {
                LastDraggedItems = null;
                CustomDragState.BeginDragClaimItem(Item, iconImg != null ? iconImg.sprite : null, CanvasRoot, OnClaimed);
            }
        }

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData) { }

        public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (_cg != null) { _cg.blocksRaycasts = true; _cg.alpha = 1f; }
            CustomDragState.EndDrag();
        }
    }

}
