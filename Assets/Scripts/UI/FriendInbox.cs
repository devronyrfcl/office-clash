using System;
using System.Collections.Generic;
using System.Text;
using PlayFab;
using PlayFab.ClientModels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class FriendInbox : MonoBehaviour
{
    [Serializable] class Message { public string id, from, to, fromName, toName, body; public long at; }
    [Serializable] class Inbox { public Message[] messages; }
    [Serializable] class SendResult { public bool ok, uncertain; public string message; }
    [SerializeField] GameObject popup;
    [SerializeField] Button openButton, closeButton, sendButton;
    [SerializeField] TMP_InputField input;
    [SerializeField] TMP_Text title, status, conversation, badge;
    [SerializeField] Transform friendContent;
    [SerializeField] GameObject friendTemplate;
    [SerializeField] ScrollRect conversationScroll;
    readonly Dictionary<string, string> friends = new Dictionary<string, string>();
    Message[] messages = Array.Empty<Message>();
    string selected, pendingId, pendingBody, pendingFriend, playerId;
    bool fetching, sending;
    float nextPoll;
    int generation, unread;

    void Awake()
    {
        openButton.onClick.AddListener(Open);
        closeButton.onClick.AddListener(Close);
        sendButton.onClick.AddListener(Send);
        input.characterLimit = 120;
        input.lineType = TMP_InputField.LineType.SingleLine;
        conversation.richText = false;
        popup.SetActive(false);
        UpdateBadge();
    }
    void OnEnable() { nextPoll = 0; }
    void OnDisable() { generation++; fetching = false; }
    void Update()
    {
        if (!PlayFabClientAPI.IsClientLoggedIn()) return;
        var id = PlayFabSettings.staticPlayer.PlayFabId;
        if (id != playerId)
        {
            playerId = id; selected = null; messages = Array.Empty<Message>(); friends.Clear(); unread = 0;
            pendingId = pendingBody = pendingFriend = null; UpdateBadge(); nextPoll = 0;
        }
        if (!fetching && Time.unscaledTime >= nextPoll) { nextPoll = Time.unscaledTime + 8f; RefreshMessages(); }
    }
    public void Open()
    {
        if (!PlayFabClientAPI.IsClientLoggedIn()) return;
        popup.SetActive(true); popup.transform.SetAsLastSibling();
        unread = 0; UpdateBadge(); status.text = "Loading conversations...";
        RefreshFriends();
        if (!fetching) RefreshMessages();
        RenderMessages();
    }

    public void OpenConversation(string friendId, string displayName)
    {
        if (string.IsNullOrEmpty(friendId) || !PlayFabClientAPI.IsClientLoggedIn()) return;
        string currentPlayer = PlayFabSettings.staticPlayer.PlayFabId;
        if (playerId != currentPlayer)
        {
            generation++; fetching = false;
            messages = Array.Empty<Message>(); friends.Clear(); selected = null; unread = 0;
            playerId = currentPlayer;
        }
        Open();
        selected = friendId;
        friends[friendId] = string.IsNullOrWhiteSpace(displayName) ? "Friend" : displayName;
        pendingId = pendingBody = pendingFriend = null;
        input.text = "";
        RenderFriends();
        RenderMessages();
    }

    public void Close() { popup.SetActive(false); }
    void RefreshFriends()
    {
        int request = generation;
        PlayFabClientAPI.GetFriendsList(new GetFriendsListRequest(), result => {
            if (this == null || request != generation) return;
            friends.Clear();
            if (result.Friends != null) foreach (var f in result.Friends) {
                if (string.IsNullOrEmpty(f.FriendPlayFabId)) continue;
                friends[f.FriendPlayFabId] = !string.IsNullOrWhiteSpace(f.TitleDisplayName) ? f.TitleDisplayName : (!string.IsNullOrWhiteSpace(f.Username) ? f.Username : "Friend");
            }
            RenderFriends();
            if (popup.activeSelf) RenderMessages();
        }, error => { if (this != null && request == generation && popup.activeSelf) status.text = "Could not load friends. Reopen to retry."; });
    }
    void RefreshMessages()
    {
        if (!PlayFabClientAPI.IsClientLoggedIn()) return;
        fetching = true;
        int request = generation;
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "getFriendInbox" }, result => {
            if (this == null || request != generation) return;
            fetching = false;
            Inbox inbox = null;
            try { if (result.Error == null) inbox = JsonUtility.FromJson<Inbox>(result.FunctionResult as string); } catch (Exception) { }
            if (inbox == null || inbox.messages == null) { if (popup.activeSelf) status.text = "Inbox unavailable. Check your connection."; return; }
            var known = new HashSet<string>();
            foreach (var m in messages) if (m != null) known.Add(m.id);
            foreach (var m in inbox.messages)
                if (m != null && m.to == playerId && !known.Contains(m.id) && messages.Length > 0 && !popup.activeSelf) unread++;
            messages = inbox.messages;
            UpdateBadge();
            if (popup.activeSelf) { RenderFriends(); RenderMessages(); }
        }, error => { if (this == null || request != generation) return; fetching = false; if (popup.activeSelf) status.text = "Inbox unavailable. Check your connection."; });
    }
    void RenderFriends()
    {
        foreach (Transform child in friendContent) if (child.gameObject != friendTemplate) Destroy(child.gameObject);
        var entries = new Dictionary<string, string>(friends);
        foreach (var m in messages) {
            if (m == null) continue;
            var id = m.from == playerId ? m.to : m.from;
            var name = m.from == playerId ? m.toName : m.fromName;
            if (!string.IsNullOrEmpty(id) && !entries.ContainsKey(id)) entries[id] = string.IsNullOrEmpty(name) ? "Player" : name;
        }
        foreach (var pair in entries) {
            string id = pair.Key, name = pair.Value;
            var row = Instantiate(friendTemplate, friendContent); row.SetActive(true);
            row.GetComponentInChildren<TMP_Text>(true).text = name;
            row.GetComponent<Button>().onClick.AddListener(() => { selected = id; pendingId = pendingBody = pendingFriend = null; input.text = ""; RenderMessages(); });
        }
        status.text = entries.Count == 0 ? "Add a friend to start a conversation." : "Choose a friend to chat.";
    }
    void RenderMessages()
    {
        if (string.IsNullOrEmpty(selected)) { title.text = "SELECT A CHAT"; conversation.gameObject.SetActive(true); conversation.text = "Choose a friend to start chatting."; sendButton.interactable = false; return; }
        string name;
        if (!friends.TryGetValue(selected, out name)) {
            name = "Player";
            foreach (var m in messages) if (m != null && (m.from == selected || m.to == selected)) { name = m.from == selected ? m.fromName : m.toName; break; }
        }
        title.text = string.IsNullOrEmpty(name) ? "CHAT" : name;
        DrawConversation(name);
        sendButton.interactable = !sending && friends.ContainsKey(selected);
        status.text = friends.ContainsKey(selected) ? "Messages are saved in your inbox." : "Add this player as a friend to reply.";
        Canvas.ForceUpdateCanvases();
        if (conversationScroll != null) conversationScroll.verticalNormalizedPosition = 0;
    }

    void DrawConversation(string name)
    {
        var content = conversation.transform.parent;
        foreach (Transform child in content)
            if (child.name == "MessageRow") Destroy(child.gameObject);
        int count = 0;
        float availableWidth = Mathf.Max(300f, ((RectTransform)content).rect.width - 40f);
        float maxBubbleWidth = Mathf.Min(720f, availableWidth * .72f);
        foreach (var message in messages)
        {
            if (message == null || !((message.from == playerId && message.to == selected) ||
                (message.from == selected && message.to == playerId))) continue;
            count++;
            bool mine = message.from == playerId;
            var row = new GameObject("MessageRow", typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(content, false);
            var bubble = new GameObject("Bubble", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            bubble.transform.SetParent(row.transform, false);
            var image = bubble.GetComponent<UnityEngine.UI.Image>();
            image.sprite = friendTemplate.GetComponent<UnityEngine.UI.Image>().sprite;
            image.type = UnityEngine.UI.Image.Type.Sliced;
            image.color = mine ? new Color(.15f, .40f, .84f, 1f) : new Color(.18f, .23f, .33f, 1f);
            var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(bubble.transform, false);
            var label = textObject.GetComponent<TMP_Text>();
            label.font = conversation.font; label.fontSize = 28; label.color = Color.white;
            label.richText = false; label.text = message.body; label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            var preferred = label.GetPreferredValues(message.body, maxBubbleWidth - 44f, 0f);
            float width = Mathf.Clamp(preferred.x + 44f, 90f, maxBubbleWidth);
            float height = Mathf.Max(58f, preferred.y + 30f);
            row.GetComponent<LayoutElement>().preferredHeight = height + 6f;
            var rect = (RectTransform)bubble.transform;
            rect.anchorMin = rect.anchorMax = mine ? new Vector2(1f, .5f) : new Vector2(0f, .5f);
            rect.pivot = mine ? new Vector2(1f, .5f) : new Vector2(0f, .5f);
            rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(width, height);
            var labelRect = (RectTransform)label.transform;
            labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(22f, 10f); labelRect.offsetMax = new Vector2(-22f, -10f);
        }
        conversation.gameObject.SetActive(count == 0);
        if (count == 0) conversation.text = "Say hello!";
    }

    void Send()
    {
        if (sending || string.IsNullOrEmpty(selected) || !friends.ContainsKey(selected)) return;
        string body = input.text.Trim();
        if (string.IsNullOrEmpty(body)) { status.text = "Write a message first."; return; }
        if (pendingId == null || pendingBody != body || pendingFriend != selected) {
            pendingId = Guid.NewGuid().ToString("N"); pendingBody = body; pendingFriend = selected;
        }
        string target = selected, text = body, messageId = pendingId;
        sending = true; sendButton.interactable = false; status.text = "Sending...";
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest {
            FunctionName = "sendFriendMessage", FunctionParameter = new { friendId = target, body = text, id = messageId }
        }, result => {
            if (this == null) return;
            sending = false;
            SendResult response = null;
            try { if (result.Error == null) response = JsonUtility.FromJson<SendResult>(result.FunctionResult as string); } catch (Exception) { }
            if (response == null || !response.ok) {
                status.text = response != null && !string.IsNullOrEmpty(response.message) ? response.message : "Delivery could not be confirmed. Retry this message.";
                sendButton.interactable = friends.ContainsKey(selected); return;
            }
            if (pendingId == messageId) { pendingId = pendingBody = pendingFriend = null; if (selected == target && input.text.Trim() == text) input.text = ""; }
            sendButton.interactable = friends.ContainsKey(selected);
            if (!fetching) RefreshMessages();
        }, error => { if (this == null) return; sending = false; sendButton.interactable = friends.ContainsKey(selected); status.text = "Delivery could not be confirmed. Retry this message."; });
    }
    void UpdateBadge() { if (badge != null) { badge.gameObject.SetActive(unread > 0); badge.text = unread > 9 ? "9+" : unread.ToString(); } }
}
