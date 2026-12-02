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
                if (set.Count > 500)
                {
                    var trimmed = set.Skip(set.Count - 400).ToList();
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
            var dsrt = dlgScrollGo.GetComponent<RectTransform>();
            dsrt.anchorMin = new Vector2(0f, 0.08f);
            dsrt.anchorMax = new Vector2(1f, 1f);
            dsrt.offsetMin = Vector2.zero;
            dsrt.offsetMax = Vector2.zero;
            _listContent = content;

            var receiveAllTradersBtn = FastMenuWidgets.CreateButton(listPanel.transform, _font, Loc.T("СОБРАТЬ ВСЁ", "COLLECT ALL"), 11.5f,
                FastMenuWidgets.BtnActive, FastMenuWidgets.TextGold, OnClaimAllDialoguesClicked);
            var ratrt = receiveAllTradersBtn.GetComponent<RectTransform>();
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

        private bool _requestedDialogueListUpdate;

        public void Refresh()
        {
            if (_listContent == null || _social?.Dialogues == null) return;
            if (!_requestedDialogueListUpdate)
            {
                _requestedDialogueListUpdate = true;
                try { _social.UpdateDialogueList(() => { if (this != null && gameObject != null) Refresh(); }); } catch { }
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

            foreach (var dlg in _social.Dialogues)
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

                card.AddComponent<Button>().onClick.AddListener(() => SelectDialogue(captured, title));
            }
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
                if (!dlg.MessagesLoaded && !dlg.Updating)
                {
                    try
                    {
                        _social.UpdateDialogMessages(dlg, 0);
                        _ = WaitAndReloadDialogueAsync(dlg, title);
                    }
                    catch { }
                }
            }

            for (int i = _chatContent.childCount - 1; i >= 0; i--)
                Destroy(_chatContent.GetChild(i).gameObject);

            if (dlg.ChatMessages != null)
            {
                var msgs = dlg.ChatMessages.Where(m => m != null).Reverse().Take(40).ToList();
                if (msgs.Count == 0 && !dlg.MessagesLoaded)
                {
                    FastMenuWidgets.CreateText(_chatContent, _font, Loc.T("Загрузка сообщений с сервера...", "Loading messages from server..."), 11.5f,
                        Vector2.zero, Vector2.one, TextAlignmentOptions.Center, FastMenuWidgets.TextDim);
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

        private void RefreshAttachmentsGrid(ChatShared.UpdatableChatDialogue dlg)
        {
            if (_attachContent == null || _social == null) return;
            for (int i = _attachContent.childCount - 1; i >= 0; i--)
                Destroy(_attachContent.GetChild(i).gameObject);

            if (_attachHeader != null) _attachHeader.text = Loc.T("ИНВЕНТАРЬ СООБЩЕНИЙ (ЗАГРУЗКА...)", "MESSAGE ATTACHMENTS (LOADING...)");
            _social.AllAttachmentsFromDialog(dlg._id, msgs =>
            {
                RenderAttachmentMessages(msgs);
            });
        }

        private void RefreshAttachmentsGridForMessage(ChatShared.UpdatableChatDialogue dlg, ChatShared.DialogueChatMessage targetMsg)
        {
            if (_attachContent == null || _social == null) return;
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
            if (this == null || _attachContent == null) return;
            for (int i = _attachContent.childCount - 1; i >= 0; i--)
                Destroy(_attachContent.GetChild(i).gameObject);

            var items = new List<Item>();
            if (msgs != null)
            {
                foreach (var m in msgs)
                {
                    var list = m?.Items?.Stash?.Grid?.Items;
                    if (list != null) items.AddRange(list.Where(x => x != null));
                }
            }

            if (_attachHeader != null)
                _attachHeader.text = items.Count > 0 ? Loc.T($"ИНВЕНТАРЬ СООБЩЕНИЙ ({items.Count})", $"MESSAGE ATTACHMENTS ({items.Count})") : Loc.T("ИНВЕНТАРЬ СООБЩЕНИЙ (ПУСТО)", "MESSAGE ATTACHMENTS (EMPTY)");
            if (_claimBtn != null)
                _claimBtn.gameObject.SetActive(items.Count > 0 && _invController != null);

            if (items.Count == 0)
            {
                if (_attachGridHost != null) _attachGridHost.SetActive(false);
                _attachContent.sizeDelta = new Vector2(_attachContent.sizeDelta.x, 300f);
                return;
            }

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
                var tile = FastMenuWidgets.SpawnStashStyleTile(_attachContent, captured, p.X, p.Y, p.W, p.H, cell, _font,
                    btm, FastMenuWidgets.BorderOlive, () => _ = ClaimSingleItemAsync(captured));
                var hover = tile.AddComponent<RagfairOfferHover>();
                hover.Item = captured;
                hover.CanvasRoot = transform.root;
                hover.Font = _font;
                tile.AddComponent<CanvasGroup>();
                var cDrag = tile.AddComponent<ClaimAttachmentDraggable>();
                cDrag.Item = captured;
                cDrag.CanvasRoot = transform.root;
                cDrag.OnClaimed = () =>
                {
                    Refresh();
                    if (_selectedDialogue != null) SelectDialogue(_selectedDialogue, _selectedTitle);
                };
            }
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

            // Если забираем деньги автоматически — сначала дополняем существующие пачки до максимума
            if (targetX < 0 && targetY < 0 && IsMoneyTpl(item.StringTemplateId) && item.StackMaxSize > 1)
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
                Refresh();
                if (_selectedDialogue != null) SelectDialogue(_selectedDialogue, _selectedTitle);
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
        private CanvasGroup? _cg;

        public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Left || Item == null) return;
            _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            _cg.blocksRaycasts = false;
            _cg.alpha = 0.55f;
            var iconImg = transform.Find("Icon")?.GetComponent<Image>();
            CustomDragState.BeginDragClaimItem(Item, iconImg != null ? iconImg.sprite : null, CanvasRoot, OnClaimed);
        }

        public void OnDrag(UnityEngine.EventSystems.PointerEventData eventData) { }

        public void OnEndDrag(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (_cg != null) { _cg.blocksRaycasts = true; _cg.alpha = 1f; }
            CustomDragState.EndDrag();
        }
    }

}
