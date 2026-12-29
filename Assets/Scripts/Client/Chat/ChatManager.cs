using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Scene manager for 14_Chat (Friend Direct Messaging).
///
/// Features:
///   - Left Panel  : List of accepted friends with live presence, latest message previews, and unread counts.
///   - Right Panel : Full message history with selected friend, InputField, and Send button.
///   - Real-time   : Receives direct messages via LobbyHub (OnDirectMessageReceived).
/// </summary>
public class ChatManager : MonoBehaviour
{
    // ── Static Routing ────────────────────────────────────────────────────────
    public static string PendingTargetFriendId;
    public static string PendingTargetFriendUsername;

    // ── Inspector ─────────────────────────────────────────────────────────────

    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig   sceneConfig;

    [Header("Left Panel — Friend Conversation List")]
    [SerializeField] private Transform  listContainer;      // VerticalLayoutGroup content
    [SerializeField] private GameObject chatListItemPrefab;
    [SerializeField] private GameObject loadingIndicator;

    [Header("Right Panel — Message View")]
    [SerializeField] private Transform  messageContainer;   // VerticalLayoutGroup content (inside ScrollRect)
    [SerializeField] private ScrollRect messageScrollRect;
    [SerializeField] private GameObject chatMessageItemPrefab;
    [SerializeField] private TMP_InputField inputField;
    [SerializeField] private Button     sendButton;
    [SerializeField] private Button     backButton;
    [SerializeField] private GameObject emptyState;         // "Select a friend to chat"

    // ── Runtime State ─────────────────────────────────────────────────────────

    private string _selectedFriendId;
    private string _selectedFriendUsername;
    private ChatListItem _selectedListItem;
    private bool _isSending;

    private readonly Dictionary<string, ChatListItem> _listItemViews = new();
    private readonly Dictionary<string, DirectChatConversationDto> _conversationsCache = new();
    private readonly List<GameObject> _messageObjects = new();
    private ChatSocialPolishUI _polishUI;
    private Sprite _myAvatarSprite;
    private DateTime? _lastRenderedMsgTimeUtc;

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    void Awake()
    {
        if (sendButton != null) sendButton.onClick.AddListener(OnSendClicked);
        if (backButton != null) backButton.onClick.AddListener(OnBackClicked);

        // Allow Enter key to send (strictly guarded against empty/whitespace messages)
        if (inputField != null)
        {
            inputField.lineType = TMP_InputField.LineType.SingleLine;
            inputField.onSubmit.AddListener(OnInputSubmit);

            // Ensure crisp readability on dark medieval input box
            if (inputField.textComponent != null)
            {
                inputField.textComponent.color = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
                inputField.textComponent.margin = new Vector4(12f, 0f, 12f, 0f);
            }
            if (inputField.placeholder is TMP_Text ph)
            {
                ph.text = "Type a message...";
                ph.color = new Color32(0xC9, 0xB8, 0x98, 0xD8);
                ph.margin = new Vector4(12f, 0f, 12f, 0f);
            }
        }

        if (emptyState != null) emptyState.SetActive(true);

        _polishUI = GetComponent<ChatSocialPolishUI>();
        if (_polishUI == null) _polishUI = gameObject.AddComponent<ChatSocialPolishUI>();
        _polishUI.Initialize(transform, backButton, inputField, sendButton, messageScrollRect);
    }

    void Start()
    {
        if (!PlayerSession.IsLoggedIn)
        {
            SceneManager.LoadScene(sceneConfig.mainMenuScene);
            return;
        }

        // Hook real-time events from LobbyHubClient
        if (LobbyHubClient.Instance != null)
        {
            LobbyHubClient.Instance.OnDirectMessageReceived += OnDirectMessageReceived;
            LobbyHubClient.Instance.OnFriendPresenceChanged += OnFriendPresenceChanged;
        }

        StartCoroutine(LoadConversations());
        StartCoroutine(FetchFriendAvatars());
        StartCoroutine(FetchMyAvatar());
    }

    void OnDestroy()
    {
        if (sendButton != null) sendButton.onClick.RemoveListener(OnSendClicked);
        if (backButton != null) backButton.onClick.RemoveListener(OnBackClicked);
        if (inputField != null) inputField.onSubmit.RemoveListener(OnInputSubmit);

        if (LobbyHubClient.Instance != null)
        {
            LobbyHubClient.Instance.OnDirectMessageReceived -= OnDirectMessageReceived;
            LobbyHubClient.Instance.OnFriendPresenceChanged -= OnFriendPresenceChanged;
        }
    }

    // ── Left Panel: Conversations ─────────────────────────────────────────────

    IEnumerator LoadConversations()
    {
        if (loadingIndicator != null) loadingIndicator.SetActive(true);

        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/chat/conversations");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (loadingIndicator != null) loadingIndicator.SetActive(false);

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Chat] Failed to load conversations: {req.error}");
            if (emptyState != null) emptyState.SetActive(true);
            yield break;
        }

        ClearList();
        _conversationsCache.Clear();

        var wrapper = JsonUtility.FromJson<DirectChatConversationListWrapper>(
            "{\"items\":" + req.downloadHandler.text + "}");

        var convList = wrapper?.items != null
            ? new List<DirectChatConversationDto>(wrapper.items)
            : new List<DirectChatConversationDto>();

        foreach (var conv in convList)
        {
            _conversationsCache[conv.friendPlayerId] = conv;
            SpawnListItem(conv);
        }

        // Handle pre-selected target friend if opened from Friend sidebar
        if (!string.IsNullOrEmpty(PendingTargetFriendId))
        {
            string targetId = PendingTargetFriendId;
            string targetName = PendingTargetFriendUsername;
            PendingTargetFriendId = null;
            PendingTargetFriendUsername = null;

            if (_conversationsCache.TryGetValue(targetId, out var targetConv))
            {
                SelectConversation(targetConv);
            }
            else
            {
                // Create a temporary conversation entry for this friend
                var newConv = new DirectChatConversationDto
                {
                    friendPlayerId = targetId,
                    friendUsername = !string.IsNullOrEmpty(targetName) ? targetName : "Friend",
                    friendLevel = 1,
                    isOnline = true,
                    status = "idle",
                    latestMessageText = "",
                    latestMessageTime = "",
                    unreadCount = 0
                };
                _conversationsCache[targetId] = newConv;
                SpawnListItem(newConv);
                SelectConversation(newConv);
            }
        }
        else if (convList.Count > 0)
        {
            // Auto-select the first conversation
            SelectConversation(convList[0]);
        }
        else
        {
            if (emptyState != null) emptyState.SetActive(true);
        }
    }

    void SpawnListItem(DirectChatConversationDto conv)
    {
        if (chatListItemPrefab == null || listContainer == null) return;

        var obj = Instantiate(chatListItemPrefab, listContainer);
        var item = obj.GetComponent<ChatListItem>();
        if (item == null) return;

        var capturedConv = conv;
        item.SetupAsFriend(capturedConv, () => SelectConversation(capturedConv));
        if (AvatarSpriteCatalog.TryGetCachedFriendAvatar(conv.friendPlayerId, out int cachedAvatarId))
            item.SetAvatar(cachedAvatarId);
        _listItemViews[conv.friendPlayerId] = item;
    }

    IEnumerator FetchFriendAvatars()
    {
        if (config == null || !PlayerSession.IsLoggedIn)
            yield break;

        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/friends");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            yield break;

        string json = $"{{\"friends\":{req.downloadHandler.text}}}";
        var wrapper = JsonUtility.FromJson<FriendAvatarListWrapper>(json);
        if (wrapper?.friends == null)
            yield break;

        foreach (var entry in wrapper.friends)
        {
            if (entry == null || string.IsNullOrEmpty(entry.playerId))
                continue;

            AvatarSpriteCatalog.CacheFriendAvatar(entry.playerId, entry.avatarId);
            if (_listItemViews.TryGetValue(entry.playerId, out var itemView) && itemView != null)
                itemView.SetAvatar(entry.avatarId);

            if (entry.playerId == _selectedFriendId && _conversationsCache.TryGetValue(entry.playerId, out var activeConv))
            {
                Sprite friendSp = ProfileTabManager.ResolveAvatar(entry.avatarId) ?? AvatarSpriteCatalog.ResolveAvatar(entry.avatarId);
                _polishUI?.SetActiveFriendHeader(activeConv.friendUsername, activeConv.isOnline, activeConv.status, friendSp);
                RefreshRenderedMessageAvatars();
            }
        }
    }

    IEnumerator FetchMyAvatar()
    {
        if (config == null || !PlayerSession.IsLoggedIn)
            yield break;

        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            yield break;

        var prof = JsonUtility.FromJson<SelfAvatarProfileDto>(req.downloadHandler.text);
        if (prof != null && prof.avatarId > 0)
        {
            _myAvatarSprite = ProfileTabManager.ResolveAvatar(prof.avatarId)
                ?? AvatarSpriteCatalog.ResolveAvatar(prof.avatarId);
            RefreshRenderedMessageAvatars();
        }
    }

    private void RefreshRenderedMessageAvatars()
    {
        Sprite friendSp = ResolveFriendAvatarSprite(_selectedFriendId);
        for (int i = 0; i < _messageObjects.Count; i++)
        {
            if (_messageObjects[i] == null) continue;
            var item = _messageObjects[i].GetComponent<ChatMessageItem>();
            item?.RefreshAvatars(_myAvatarSprite, friendSp);
        }
    }

    void SelectConversation(DirectChatConversationDto conv)
    {
        _selectedFriendId = conv.friendPlayerId;
        _selectedFriendUsername = conv.friendUsername;

        if (emptyState != null) emptyState.SetActive(false);

        // Update list item selection visual
        if (_selectedListItem != null)
            _selectedListItem.SetSelected(false);

        if (_listItemViews.TryGetValue(conv.friendPlayerId, out var itemView))
        {
            _selectedListItem = itemView;
            _selectedListItem.SetSelected(true);

            // Clear unread indicator locally
            conv.unreadCount = 0;
            itemView.UpdateDisplay(conv.friendUsername, conv.isOnline, conv.status, conv.latestMessageText, 0);
        }

        _polishUI?.SetActiveFriendHeader(
            conv.friendUsername,
            conv.isOnline,
            conv.status,
            ResolveFriendAvatarSprite(conv.friendPlayerId));

        StartCoroutine(FetchMessages(conv.friendPlayerId));
        StartCoroutine(MarkConversationAsRead(conv.friendPlayerId));
    }

    void ClearList()
    {
        _listItemViews.Clear();
        if (listContainer == null) return;
        foreach (Transform child in listContainer)
            Destroy(child.gameObject);
    }

    // ── Right Panel: Messages ─────────────────────────────────────────────────

    // Fetches recent direct message history (GET /api/chat/messages/{friendPlayerId}) for the selected friend
    IEnumerator FetchMessages(string friendPlayerId)
    {
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/chat/messages/{friendPlayerId}");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Chat] Failed to fetch messages: {req.error}");
            yield break;
        }

        var wrapper = JsonUtility.FromJson<DirectChatMessageListWrapper>(
            "{\"items\":" + req.downloadHandler.text + "}");

        RenderMessages(wrapper?.items ?? Array.Empty<DirectChatMessageDto>());
    }

    void RenderMessages(DirectChatMessageDto[] messages)
    {
        ClearMessages();

        foreach (var msg in messages)
            SpawnMessageBubble(msg);

        ScrollToBottom();
    }

    void SpawnMessageBubble(DirectChatMessageDto msg)
    {
        if (chatMessageItemPrefab == null || messageContainer == null || msg == null) return;

        // Insert centered ZZZ-style timestamp pill whenever gap >= 15 minutes or first message
        if (_polishUI != null && DateTime.TryParse(msg.createdAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var utc))
        {
            if (!_lastRenderedMsgTimeUtc.HasValue || (utc - _lastRenderedMsgTimeUtc.Value).TotalMinutes >= 15.0)
            {
                var local = utc.ToLocalTime();
                string stamp = local.Date == DateTime.Today
                    ? $"Today {local:HH:mm}"
                    : local.ToString("dd/MM/yyyy HH:mm");
                var divObj = _polishUI.SpawnTimestampDivider(messageContainer, stamp);
                if (divObj != null) _messageObjects.Add(divObj);
            }
            _lastRenderedMsgTimeUtc = utc;
        }

        var obj  = Instantiate(chatMessageItemPrefab, messageContainer);
        var item = obj.GetComponent<ChatMessageItem>();
        item?.Setup(msg, _myAvatarSprite, ResolveFriendAvatarSprite(_selectedFriendId));
        _messageObjects.Add(obj);
    }

    private Sprite ResolveFriendAvatarSprite(string friendPlayerId)
    {
        if (string.IsNullOrEmpty(friendPlayerId)) return null;
        if (_listItemViews.TryGetValue(friendPlayerId, out var view) && view != null && view.CurrentAvatarSprite != null)
            return view.CurrentAvatarSprite;
        if (AvatarSpriteCatalog.TryGetCachedFriendAvatar(friendPlayerId, out int avatarId))
            return ProfileTabManager.ResolveAvatar(avatarId) ?? AvatarSpriteCatalog.ResolveAvatar(avatarId);
        return null;
    }

    void ClearMessages()
    {
        _lastRenderedMsgTimeUtc = null;
        foreach (var obj in _messageObjects)
            if (obj != null) Destroy(obj);
        _messageObjects.Clear();
    }

    void ScrollToBottom()
    {
        StartCoroutine(ScrollToBottomNextFrame());
    }

    IEnumerator ScrollToBottomNextFrame()
    {
        yield return null; // Wait 1 frame for layout rebuild
        if (messageScrollRect != null)
            messageScrollRect.verticalNormalizedPosition = 0f;
    }

    // ── Send Message ──────────────────────────────────────────────────────────

    void OnInputSubmit(string submittedText)
    {
        if (string.IsNullOrWhiteSpace(submittedText))
        {
            if (inputField != null && !string.IsNullOrEmpty(inputField.text))
                inputField.SetTextWithoutNotify(string.Empty);
            return;
        }

        OnSendClicked();
    }

    void OnSendClicked()
    {
        if (inputField == null || _isSending) return;

        string inputText = inputField.text;
        if (string.IsNullOrWhiteSpace(inputText))
        {
            if (!string.IsNullOrEmpty(inputText))
                inputField.SetTextWithoutNotify(string.Empty);
            return;
        }

        string text = inputText.Trim();
        if (string.IsNullOrEmpty(_selectedFriendId)) return;

        inputField.SetTextWithoutNotify(string.Empty);
        inputField.ActivateInputField();

        StartCoroutine(SendMessageCoroutine(_selectedFriendId, text));
    }

    // Sends a direct message via POST /api/chat/messages; backend persists and pushes ReceiveDirectMessage via SignalR
    IEnumerator SendMessageCoroutine(string targetPlayerId, string text)
    {
        if (_isSending || string.IsNullOrWhiteSpace(text)) yield break;

        _isSending = true;
        if (sendButton != null) sendButton.interactable = false;

        string url = $"{config.backendUrl}/api/chat/messages";
        string json = JsonUtility.ToJson(new DirectChatSendRequest
        {
            receiverId = targetPlayerId,
            text = text
        });

        using var req = UnityWebRequest.PostWwwForm(url, "");
        var bodyBytes = System.Text.Encoding.UTF8.GetBytes(json);
        req.uploadHandler = new UploadHandlerRaw(bodyBytes);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        _isSending = false;
        if (sendButton != null) sendButton.interactable = true;

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Chat] SendMessage failed: {req.error}\n{req.downloadHandler.text}");
            yield break;
        }

        var sentMsg = JsonUtility.FromJson<DirectChatMessageDto>(req.downloadHandler.text);
        if (sentMsg != null)
        {
            SpawnMessageBubble(sentMsg);
            ScrollToBottom();

            // Update left panel preview
            if (_conversationsCache.TryGetValue(targetPlayerId, out var conv))
            {
                conv.latestMessageText = sentMsg.text;
                conv.latestMessageTime = sentMsg.createdAt;
                if (_listItemViews.TryGetValue(targetPlayerId, out var itemView))
                {
                    itemView.UpdateDisplay(conv.friendUsername, conv.isOnline, conv.status, sentMsg.text, conv.unreadCount);
                    itemView.transform.SetAsFirstSibling();
                }
            }
        }
    }

    // ── Real-Time SignalR Event Handlers ──────────────────────────────────────

    void OnDirectMessageReceived(DirectChatMessageDto msg)
    {
        if (msg == null) return;
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.ChatPing);

        // If message is from currently open conversation
        if (msg.senderId == _selectedFriendId)
        {
            SpawnMessageBubble(msg);
            ScrollToBottom();

            // Mark read immediately
            StartCoroutine(MarkConversationAsRead(msg.senderId));

            if (_conversationsCache.TryGetValue(msg.senderId, out var conv))
            {
                conv.latestMessageText = msg.text;
                conv.latestMessageTime = msg.createdAt;
                if (_listItemViews.TryGetValue(msg.senderId, out var itemView))
                {
                    itemView.UpdateDisplay(conv.friendUsername, conv.isOnline, conv.status, msg.text, 0);
                    itemView.transform.SetAsFirstSibling();
                }
            }
        }
        else
        {
            // Message from another friend -> increment unread count & update preview
            if (_conversationsCache.TryGetValue(msg.senderId, out var conv))
            {
                conv.unreadCount++;
                conv.latestMessageText = msg.text;
                conv.latestMessageTime = msg.createdAt;

                if (_listItemViews.TryGetValue(msg.senderId, out var itemView))
                {
                    itemView.UpdateDisplay(conv.friendUsername, conv.isOnline, conv.status, msg.text, conv.unreadCount);
                    itemView.transform.SetAsFirstSibling();
                }
            }
            else
            {
                // New conversation from a friend not yet in the list -> reload conversations
                StartCoroutine(LoadConversations());
            }
        }
    }

    void OnFriendPresenceChanged(LobbyHubClient.FriendPresenceData pres)
    {
        if (pres == null) return;

        if (_conversationsCache.TryGetValue(pres.playerId, out var conv))
        {
            conv.isOnline = pres.isOnline;
            conv.status = pres.status;

            if (_listItemViews.TryGetValue(pres.playerId, out var itemView))
            {
                itemView.UpdateDisplay(conv.friendUsername, conv.isOnline, conv.status, conv.latestMessageText, conv.unreadCount);
            }

            if (pres.playerId == _selectedFriendId)
            {
                _polishUI?.SetActiveFriendHeader(
                    conv.friendUsername,
                    conv.isOnline,
                    conv.status,
                    ResolveFriendAvatarSprite(conv.friendPlayerId));
            }
        }
    }

    IEnumerator MarkConversationAsRead(string friendPlayerId)
    {
        using var req = UnityWebRequest.PostWwwForm($"{config.backendUrl}/api/chat/messages/{friendPlayerId}/read", "");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();
    }

    void OnBackClicked()
    {
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Cancel);
        UISceneTransition.LoadScene(sceneConfig.mainMenuScene);
    }

    [System.Serializable]
    private class FriendAvatarEntry
    {
        public string playerId;
        public int avatarId;
    }

    [System.Serializable]
    private class FriendAvatarListWrapper
    {
        public FriendAvatarEntry[] friends;
    }

    [System.Serializable]
    private class SelfAvatarProfileDto
    {
        public int avatarId;
    }
}
