using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public class FriendTabManager : MonoBehaviour
{
    public static FriendTabManager Instance { get; private set; }

    [Header("Configuration")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;

    [Header("Panel / Sidebar Drawer")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button openButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private TMP_Text onlineCountText;

    [Header("Navigation Sub-Tabs")]
    [SerializeField] private Button friendsTabButton;
    [SerializeField] private Button requestsTabButton;
    [SerializeField] private Button searchTabButton;
    [SerializeField] private GameObject friendsView;
    [SerializeField] private GameObject requestsView;
    [SerializeField] private GameObject searchView;

    [Header("Friend List UI")]
    [SerializeField] private Transform friendsContainer;
    [SerializeField] private GameObject friendItemPrefab;
    [SerializeField] private TMP_Text emptyStateText;

    [Header("Pending Requests UI")]
    [SerializeField] private Transform requestsContainer;
    [SerializeField] private GameObject requestItemPrefab;
    [SerializeField] private TMP_Text emptyRequestsText;
    [SerializeField] private GameObject requestsBadge;
    [SerializeField] private TMP_Text requestsBadgeCountText;

    [Header("Search Friend UI")]
    [SerializeField] private TMP_InputField searchInput;
    [SerializeField] private Transform searchContainer;
    [SerializeField] private GameObject searchItemPrefab;
    [SerializeField] private TMP_Text searchStatusText;
    [SerializeField] private TMP_Text emptySearchText;

    [Header("Add Friend UI (Legacy/Optional)")]
    [SerializeField] private TMP_InputField addFriendInput;
    [SerializeField] private Button addFriendButton;
    [SerializeField] private TMP_Text addFriendStatusText;

    [Header("Confirm Remove Friend Panel")]
    [SerializeField] private GameObject confirmPanel;
    [SerializeField] private TMP_Text   confirmMessageText;  // "Remove [username]?"
    [SerializeField] private Button     confirmYesButton;
    [SerializeField] private Button     confirmNoButton;

    public BackendConfig Config => config;

    // Cache of friends: playerId -> FriendProfile
    private readonly Dictionary<string, FriendProfile> friendsCache = new();
    private readonly Dictionary<string, GameObject> friendItemViews = new();
    private readonly List<GameObject> requestItemViews = new();
    private readonly List<GameObject> searchItemViews = new();

    private Coroutine searchDebounceCoroutine;
    private GameObject searchEmptyStateCard;
    private static Sprite _cachedMagnifierSprite;
    private FriendSocialPolishUI _socialPolishUI;

    private static readonly Color32 SearchSoftCreamColor   = new Color32(0xD8, 0xC8, 0xA8, 0xFF); // #D8C8A8
    private static readonly Color32 SearchPanelBgColor     = new Color32(0x22, 0x19, 0x13, 0xD6); // warm dark wood/parchment
    private static readonly Color32 SearchCardBgColor      = new Color32(0x2C, 0x20, 0x17, 0xE0);
    private static readonly Color32 SearchCardBorderColor  = new Color32(0x9E, 0x7B, 0x48, 0x99);

    // Pending removal — stored while waiting for player to confirm
    private string pendingRemovePlayerId;
    private string pendingRemoveUsername;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        EnsureLobbyHubClient();
        InitializeSearchTabUI();
        InitializeSocialPolishUI();

        if (openButton != null) openButton.onClick.AddListener(Open);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (addFriendButton != null) addFriendButton.onClick.AddListener(OnAddFriendClicked);

        if (friendsTabButton != null) friendsTabButton.onClick.AddListener(SwitchToFriendsTab);
        if (requestsTabButton != null) requestsTabButton.onClick.AddListener(SwitchToRequestsTab);
        if (searchTabButton != null) searchTabButton.onClick.AddListener(SwitchToSearchTab);

        if (searchInput != null) searchInput.onValueChanged.AddListener(OnSearchInputChanged);

        if (confirmYesButton != null) confirmYesButton.onClick.AddListener(OnConfirmYes);
        if (confirmNoButton  != null) confirmNoButton.onClick.AddListener(OnConfirmNo);

        UpdateTabButtonStates(0);
        HidePanel();
    }

    private void EnsureLobbyHubClient()
    {
        if (LobbyHubClient.Instance == null)
        {
            var existing = FindAnyObjectByType<LobbyHubClient>();
            if (existing != null)
            {
                if (existing.Config == null && config != null)
                    existing.SetConfig(config);
            }
            else
            {
                var go = new GameObject("LobbyHubClient");
                var hub = go.AddComponent<LobbyHubClient>();
                if (config != null) hub.SetConfig(config);
                Debug.Log("[FriendTabManager] Auto-created LobbyHubClient GameObject.");
            }
        }
        else if (LobbyHubClient.Instance.Config == null && config != null)
        {
            LobbyHubClient.Instance.SetConfig(config);
        }
    }

    private void InitializeSearchTabUI()
    {
        // 1. Setup Search Tab Button if missing
        if (searchTabButton == null && requestsTabButton != null)
        {
            var btnObj = Instantiate(requestsTabButton.gameObject, requestsTabButton.transform.parent);
            btnObj.name = "SearchButton";

            var rt = btnObj.GetComponent<RectTransform>();
            if (rt != null)
            {
                // Place it symmetrically next to RequestsButton
                rt.anchoredPosition = new Vector2(244f, rt.anchoredPosition.y);
            }

            // Remove any request notification badge on the cloned button
            var badge = btnObj.transform.Find("HasRequest");
            if (badge != null) Destroy(badge.gameObject);

            var label = btnObj.GetComponentInChildren<TMP_Text>();
            if (label != null) label.text = "Search";

            searchTabButton = btnObj.GetComponent<Button>();
        }

        // 2. Setup Search View & Container if missing
        if (searchView == null && friendsView != null)
        {
            var viewObj = Instantiate(friendsView, friendsView.transform.parent);
            viewObj.name = "SearchView";
            searchView = viewObj;

            var scroll = viewObj.GetComponent<ScrollRect>();
            if (scroll != null && scroll.content != null)
            {
                searchContainer = scroll.content;
                for (int i = searchContainer.childCount - 1; i >= 0; i--)
                {
                    Destroy(searchContainer.GetChild(i).gameObject);
                }
            }

            emptySearchText = viewObj.GetComponentInChildren<TMP_Text>();
            if (emptySearchText != null)
            {
                emptySearchText.text = "Type a username or ID to search";
                emptySearchText.gameObject.SetActive(true);
            }

            searchView.SetActive(false);
        }

        // 3. Setup Search Input
        if (searchInput == null && addFriendInput != null)
        {
            searchInput = addFriendInput;
            var inputRt = searchInput.GetComponent<RectTransform>();
            if (inputRt != null)
            {
                inputRt.anchoredPosition = new Vector2(0f, 350f);
                inputRt.sizeDelta = new Vector2(600f, 50f);
            }

            var placeholder = searchInput.placeholder as TMP_Text;
            if (placeholder != null) placeholder.text = "Search by username or ID...";
        }

        // 4. Hide legacy add button & status
        if (addFriendButton != null) addFriendButton.gameObject.SetActive(false);
        if (addFriendStatusText != null) addFriendStatusText.gameObject.SetActive(false);
    }

    void Start()
    {
        EnsureLobbyHubClient();

        if (LobbyHubClient.Instance != null)
        {
            LobbyHubClient.Instance.Connect();
            LobbyHubClient.Instance.OnConnected += HandleLobbyConnected;
            LobbyHubClient.Instance.OnFriendPresenceChanged += HandlePresenceChanged;
            LobbyHubClient.Instance.OnFriendRequestReceived += HandleNewFriendRequest;
            LobbyHubClient.Instance.OnFriendRequestAccepted += HandleFriendRequestAccepted;
            LobbyHubClient.Instance.OnFriendRemoved += HandleFriendRemoved;
        }

        SwitchToFriendsTab();

        // Fetch initial snapshot once on Main Menu start
        StartCoroutine(FetchFriendsList());
        StartCoroutine(FetchPendingRequestsCount());
    }

    void OnDestroy()
    {
        if (openButton != null) openButton.onClick.RemoveListener(Open);
        if (closeButton != null) closeButton.onClick.RemoveListener(Close);
        if (addFriendButton != null) addFriendButton.onClick.RemoveListener(OnAddFriendClicked);

        if (friendsTabButton != null) friendsTabButton.onClick.RemoveListener(SwitchToFriendsTab);
        if (requestsTabButton != null) requestsTabButton.onClick.RemoveListener(SwitchToRequestsTab);
        if (searchTabButton != null) searchTabButton.onClick.RemoveListener(SwitchToSearchTab);

        if (searchInput != null) searchInput.onValueChanged.RemoveListener(OnSearchInputChanged);

        if (confirmYesButton != null) confirmYesButton.onClick.RemoveListener(OnConfirmYes);
        if (confirmNoButton  != null) confirmNoButton.onClick.RemoveListener(OnConfirmNo);

        if (LobbyHubClient.Instance != null)
        {
            LobbyHubClient.Instance.OnConnected -= HandleLobbyConnected;
            LobbyHubClient.Instance.OnFriendPresenceChanged -= HandlePresenceChanged;
            LobbyHubClient.Instance.OnFriendRequestReceived -= HandleNewFriendRequest;
            LobbyHubClient.Instance.OnFriendRequestAccepted -= HandleFriendRequestAccepted;
            LobbyHubClient.Instance.OnFriendRemoved -= HandleFriendRemoved;
        }

        if (Instance == this) Instance = null;
    }

    private void HandleLobbyConnected()
    {
        Debug.Log("[FriendTabManager] LobbyHub connected. Refreshing friends list with live presence!");
        StartCoroutine(FetchFriendsList());
        StartCoroutine(FetchPendingRequestsCount());
    }

    public void Open()
    {
        _socialPolishUI?.SetBackdropVisible(true);
        this.OpenPanel(panel);
        SwitchToFriendsTab();
        StartCoroutine(FetchFriendsList());
        StartCoroutine(FetchPendingRequestsCount());
    }

    public void Close()
    {
        _socialPolishUI?.SetBackdropVisible(false);
        this.ClosePanel(panel);
    }

    public void Toggle()
    {
        if (panel == null) return;
        var anim = panel.GetComponent<PanelAnimator>();
        bool isOpen = anim != null ? anim.IsVisible : panel.activeSelf;
        if (isOpen) Close();
        else Open();
    }

    private void HidePanel()
    {
        _socialPolishUI?.SetBackdropVisible(false);
        this.HidePanelImmediate(panel);
    }

    // -------------------------------------------------------
    // Sub-Tab Navigation
    // -------------------------------------------------------

    public void SwitchToFriendsTab()
    {
        if (friendsView != null) friendsView.SetActive(true);
        if (requestsView != null) requestsView.SetActive(false);
        if (searchView != null) searchView.SetActive(false);
        if (searchInput != null) searchInput.gameObject.SetActive(false);
        UpdateTabButtonStates(0);
    }

    public void SwitchToRequestsTab()
    {
        if (friendsView != null) friendsView.SetActive(false);
        if (requestsView != null) requestsView.SetActive(true);
        if (searchView != null) searchView.SetActive(false);
        if (searchInput != null) searchInput.gameObject.SetActive(false);
        UpdateTabButtonStates(1);
        StartCoroutine(FetchPendingRequestsList());
    }

    public void SwitchToSearchTab()
    {
        if (friendsView != null) friendsView.SetActive(false);
        if (requestsView != null) requestsView.SetActive(false);
        if (searchView != null) searchView.SetActive(true);
        if (searchInput != null) searchInput.gameObject.SetActive(true);
        UpdateTabButtonStates(2);

        if (searchInput != null && !string.IsNullOrWhiteSpace(searchInput.text))
        {
            OnSearchInputChanged(searchInput.text);
        }
        else
        {
            ClearSearchResults();
            SetSearchEmptyState(true, "Type a username or ID to search");
        }
    }

    private void InitializeSocialPolishUI()
    {
        if (panel == null) return;
        _socialPolishUI = panel.GetComponent<FriendSocialPolishUI>();
        if (_socialPolishUI == null)
            _socialPolishUI = panel.AddComponent<FriendSocialPolishUI>();

        _socialPolishUI.Initialize(
            panel,
            closeButton,
            onlineCountText,
            friendsTabButton,
            requestsTabButton,
            searchTabButton,
            requestsBadge,
            friendsView,
            requestsView,
            searchView,
            searchInput,
            emptyStateText,
            emptyRequestsText,
            emptySearchText,
            Close);
    }

    private void UpdateTabButtonStates(int activeIndex)
    {
        if (_socialPolishUI != null)
        {
            _socialPolishUI.UpdateActiveTabVisuals(friendsTabButton, requestsTabButton, searchTabButton, activeIndex);
            return;
        }
        ApplyTabVisual(friendsTabButton, activeIndex == 0);
        ApplyTabVisual(requestsTabButton, activeIndex == 1);
        ApplyTabVisual(searchTabButton, activeIndex == 2);
    }

    private static void ApplyTabVisual(Button btn, bool active)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null)
            img.color = active ? Color.white : new Color(0.76f, 0.70f, 0.64f, 0.92f);

        var label = btn.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
            label.color = active ? new Color32(0xFF, 0xF3, 0xD6, 0xFF) : new Color32(0xD8, 0xC8, 0xA8, 0xFF);
    }

    private void ApplySearchTabPolish()
    {
        // 1. Replace plain transparent/black void with a warm translucent dark-parchment/wood container
        if (searchView != null)
        {
            var bgImg = searchView.GetComponent<Image>();
            if (bgImg != null && bgImg.color.a < 0.1f)
            {
                bgImg.sprite = null;
                bgImg.color = SearchPanelBgColor;
                var border = searchView.GetOrAddComponent<Outline>();
                border.effectColor = SearchCardBorderColor;
                border.effectDistance = new Vector2(1.5f, -1.5f);
            }
        }

        if (searchStatusText != null)
            searchStatusText.color = SearchSoftCreamColor;

        // 2. Build a warm empty-state container with subtle magnifying-glass icon + soft cream text (#D8C8A8)
        if (emptySearchText != null && searchEmptyStateCard == null)
        {
            var parent = emptySearchText.transform.parent;
            searchEmptyStateCard = new GameObject("SearchEmptyStateCard", typeof(RectTransform), typeof(Image), typeof(Outline));
            searchEmptyStateCard.transform.SetParent(parent, false);
            searchEmptyStateCard.transform.SetSiblingIndex(emptySearchText.transform.GetSiblingIndex());

            var cardRt = searchEmptyStateCard.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot     = new Vector2(0.5f, 0.5f);
            cardRt.anchoredPosition = new Vector2(0f, 32f);
            cardRt.sizeDelta = new Vector2(640f, 152f);

            var cardImg = searchEmptyStateCard.GetComponent<Image>();
            cardImg.raycastTarget = false;
            if (!PactkeeperUISpriteKit.ApplyModalFrame(cardImg, 2.4f))
            {
                cardImg.color = SearchCardBgColor;
                var cardBorder = searchEmptyStateCard.GetComponent<Outline>();
                cardBorder.effectColor = SearchCardBorderColor;
                cardBorder.effectDistance = new Vector2(1.5f, -1.5f);
            }

            // Subtle magnifying-glass icon above the placeholder text
            var iconObj = new GameObject("SearchMagnifierIcon", typeof(RectTransform), typeof(Image));
            iconObj.transform.SetParent(searchEmptyStateCard.transform, false);
            var iconRt = iconObj.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0.5f, 0.5f);
            iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.pivot     = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = new Vector2(0f, 28f);
            iconRt.sizeDelta = new Vector2(40f, 40f);

            var iconImg = iconObj.GetComponent<Image>();
            iconImg.sprite = GetOrCreateMagnifierSprite();
            iconImg.color = new Color32(0xD8, 0xC8, 0xA8, 0xD8);
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            // Reparent emptySearchText cleanly inside the card right below the icon
            emptySearchText.transform.SetParent(searchEmptyStateCard.transform, false);
            var txtRt = emptySearchText.rectTransform;
            txtRt.anchorMin = new Vector2(0f, 0f);
            txtRt.anchorMax = new Vector2(1f, 0.5f);
            txtRt.pivot     = new Vector2(0.5f, 0.5f);
            txtRt.offsetMin = new Vector2(24f, 12f);
            txtRt.offsetMax = new Vector2(-24f, -4f);

            emptySearchText.color = SearchSoftCreamColor;
            emptySearchText.alignment = TextAlignmentOptions.Center;
            emptySearchText.enableAutoSizing = true;
            emptySearchText.fontSizeMin = 20f;
            emptySearchText.fontSizeMax = 28f;
            emptySearchText.raycastTarget = false;
        }
        else if (emptySearchText != null)
        {
            emptySearchText.color = SearchSoftCreamColor;
        }
    }

    private void SetSearchEmptyState(bool visible, string message = null)
    {
        if (emptySearchText != null)
        {
            if (message != null)
                emptySearchText.text = message;
            emptySearchText.color = SearchSoftCreamColor;
            emptySearchText.gameObject.SetActive(visible);
        }

        if (searchEmptyStateCard != null)
            searchEmptyStateCard.SetActive(visible);
    }

    private static Sprite GetOrCreateMagnifierSprite()
    {
        if (_cachedMagnifierSprite != null)
            return _cachedMagnifierSprite;

        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        var pixels = new Color32[size * size];
        var clear = new Color32(0, 0, 0, 0);
        var fg    = new Color32(255, 255, 255, 255);
        for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

        // Draw crisp pixel-art magnifying glass (circle centered at (13, 19), radius 8, handle to bottom-right)
        float cx = 13f, cy = 19f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - cx;
                float dy = y - cy;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                if (dist >= 6.4f && dist <= 9.0f)
                {
                    pixels[y * size + x] = fg;
                }
            }
        }

        // Handle diagonal from (19, 13) down-right to (27, 5)
        for (int step = 0; step <= 9; step++)
        {
            int hx = 19 + step;
            int hy = 13 - step;
            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    if (Mathf.Abs(ox) + Mathf.Abs(oy) > 1) continue;
                    int px = hx + ox;
                    int py = hy + oy;
                    if (px >= 0 && px < size && py >= 0 && py < size)
                        pixels[py * size + px] = fg;
                }
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        _cachedMagnifierSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
        return _cachedMagnifierSprite;
    }

    // -------------------------------------------------------
    // Initial Snapshot & Data Loading
    // -------------------------------------------------------

    public IEnumerator FetchFriendsList()
    {
        if (!PlayerSession.IsLoggedIn) yield break;

        Transform loadHost = friendsView != null ? friendsView.transform : (friendsContainer != null ? friendsContainer.parent : null);
        if (emptyStateText != null) emptyStateText.gameObject.SetActive(false);
        ComponentLoadingView.Show(loadHost, "Loading Friends");

        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/friends");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[FriendTabManager] Failed to fetch friends: {request.error}");
            ComponentLoadingView.Hide(loadHost);
            yield break;
        }

        string raw = request.downloadHandler.text;
        Debug.Log($"[FriendTabManager] Fetched friends response: {raw}");

        string json = $"{{\"friends\":{raw}}}";
        var wrapper = JsonUtility.FromJson<FriendsListWrapper>(json);

        friendsCache.Clear();
        if (wrapper?.friends != null)
        {
            foreach (var friend in wrapper.friends)
            {
                friendsCache[friend.playerId] = friend;
                AvatarSpriteCatalog.CacheFriendAvatar(friend.playerId, friend.avatarId);
            }
        }

        RebuildFriendListView();
        UpdateOnlineCount();
        ComponentLoadingView.Hide(loadHost);
    }

    private IEnumerator FetchPendingRequestsCount()
    {
        if (!PlayerSession.IsLoggedIn) yield break;

        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/friends/requests");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            string json = $"{{\"requests\":{request.downloadHandler.text}}}";
            var wrapper = JsonUtility.FromJson<FriendRequestsWrapper>(json);
            int count = wrapper?.requests?.Length ?? 0;

            if (requestsBadge != null)
                requestsBadge.SetActive(count > 0);
            if (requestsBadgeCountText != null)
                requestsBadgeCountText.text = count > 0 ? count.ToString() : string.Empty;
        }
    }

    public IEnumerator FetchPendingRequestsList()
    {
        if (!PlayerSession.IsLoggedIn) yield break;

        Transform loadHost = requestsView != null ? requestsView.transform : (requestsContainer != null ? requestsContainer.parent : null);
        if (emptyRequestsText != null) emptyRequestsText.gameObject.SetActive(false);
        ComponentLoadingView.Show(loadHost, "Loading Requests");

        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/friends/requests");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[FriendTabManager] Failed to fetch pending requests: {request.error}");
            ComponentLoadingView.Hide(loadHost);
            yield break;
        }

        string json = $"{{\"requests\":{request.downloadHandler.text}}}";
        var wrapper = JsonUtility.FromJson<FriendRequestsWrapper>(json);

        // Update badge
        int count = wrapper?.requests?.Length ?? 0;
        if (requestsBadge != null) requestsBadge.SetActive(count > 0);
        if (requestsBadgeCountText != null) requestsBadgeCountText.text = count > 0 ? count.ToString() : string.Empty;

        RebuildRequestsListView(wrapper?.requests ?? new FriendRequestItem[0]);
        ComponentLoadingView.Hide(loadHost);
    }

    // -------------------------------------------------------
    // UI Rendering: Friends List
    // -------------------------------------------------------

    private void RebuildFriendListView()
    {
        if (friendsContainer == null) return;

        foreach (var view in friendItemViews.Values)
        {
            if (view != null) Destroy(view);
        }
        friendItemViews.Clear();

        if (friendsCache.Count == 0)
        {
            if (emptyStateText != null) emptyStateText.gameObject.SetActive(true);
            return;
        }

        if (emptyStateText != null) emptyStateText.gameObject.SetActive(false);

        foreach (var kvp in friendsCache)
        {
            CreateFriendItemView(kvp.Value);
        }
    }

    private void CreateFriendItemView(FriendProfile friend)
    {
        if (friendItemPrefab == null || friendsContainer == null) return;

        var itemObj = Instantiate(friendItemPrefab, friendsContainer);
        friendItemViews[friend.playerId] = itemObj;

        UpdateFriendItemView(itemObj, friend);

        // Chat button — opens 14_Chat with this friend pre-selected
        var chatBtn = FindNamedButton(itemObj.transform, "chatbutton");
        if (chatBtn != null)
        {
            chatBtn.gameObject.SetActive(true);
            chatBtn.onClick.RemoveAllListeners();
            chatBtn.onClick.AddListener(() => OpenChatWithFriend(friend));
        }

        // Remove friend button — opens confirm panel first
        var removeBtn = itemObj.transform.Find("RemoveButton")?.GetComponent<Button>();
        if (removeBtn != null)
        {
            removeBtn.onClick.RemoveAllListeners();
            removeBtn.onClick.AddListener(() => ShowConfirmPanel(friend.playerId, friend.username));
        }
    }

    private static Button FindNamedButton(Transform root, string name)
    {
        foreach (var button in root.GetComponentsInChildren<Button>(true))
        {
            if (string.Equals(button.gameObject.name, name, System.StringComparison.OrdinalIgnoreCase))
                return button;
        }
        return null;
    }

    private void OpenChatWithFriend(FriendProfile friend)
    {
        AvatarSpriteCatalog.CacheFriendAvatar(friend.playerId, friend.avatarId);
        ChatManager.PendingTargetFriendId = friend.playerId;
        ChatManager.PendingTargetFriendUsername = friend.username;
        string targetScene = sceneConfig != null ? sceneConfig.chatScene : "14_Chat";
        UISceneTransition.LoadScene(targetScene);
    }

    private void UpdateFriendItemView(GameObject itemObj, FriendProfile friend)
    {
        var nameText  = itemObj.transform.Find("NameText")?.GetComponent<TMP_Text>();
        var levelText = itemObj.transform.Find("LevelText")?.GetComponent<TMP_Text>();

        if (nameText  != null) nameText.text  = friend.username;
        if (levelText != null) levelText.text = $"Lv.{friend.level}";

        SetSignature(itemObj, friend.signature);
        SetAvatar(itemObj, friend.avatarId);

        var statusDot = itemObj.transform.Find("StatusDot")?.GetComponent<Image>();
        var statusLabel = itemObj.transform.Find("StatusText")?.GetComponent<TMP_Text>();

        if (statusDot != null)
        {
            if (friend.status == "in_match")
                statusDot.color = new Color32(0xE8, 0xC1, 0x5A, 0xFF);
            else if (friend.isOnline)
                statusDot.color = new Color32(0x58, 0xB8, 0x6B, 0xFF);
            else
                statusDot.color = new Color32(0x7A, 0x72, 0x68, 0xFF);
        }

        if (statusLabel != null)
        {
            if (friend.status == "in_match") statusLabel.text = "In Battle";
            else if (friend.isOnline) statusLabel.text = "Online";
            else statusLabel.text = "Offline";
        }

        var challengeBtn = itemObj.transform.Find("ChallengeButton")?.GetComponent<Button>();
        if (challengeBtn != null)
        {
            challengeBtn.onClick.RemoveAllListeners();
            challengeBtn.interactable = friend.isOnline && friend.status != "in_match";
            challengeBtn.onClick.AddListener(() => OnChallengeClicked(friend));
        }

        _socialPolishUI?.PolishCard(itemObj, FriendSocialPolishUI.CardKind.Friend, friend.isOnline, friend.status);
    }

    private void UpdateOnlineCount()
    {
        int onlineCount = 0;
        foreach (var f in friendsCache.Values)
        {
            if (f.isOnline) onlineCount++;
        }

        if (onlineCountText != null)
            onlineCountText.text = $"Online ({onlineCount}/{friendsCache.Count})";
    }

    // -------------------------------------------------------
    // UI Rendering: Pending Requests
    // -------------------------------------------------------

    private void RebuildRequestsListView(FriendRequestItem[] requests)
    {
        if (requestsContainer == null) return;

        foreach (var view in requestItemViews)
        {
            if (view != null) Destroy(view);
        }
        requestItemViews.Clear();

        if (requests == null || requests.Length == 0)
        {
            if (emptyRequestsText != null) emptyRequestsText.gameObject.SetActive(true);
            return;
        }

        if (emptyRequestsText != null) emptyRequestsText.gameObject.SetActive(false);

        foreach (var req in requests)
        {
            CreateRequestItemView(req);
        }
    }

    private void CreateRequestItemView(FriendRequestItem req)
    {
        if (requestItemPrefab == null || requestsContainer == null) return;

        var itemObj = Instantiate(requestItemPrefab, requestsContainer);
        requestItemViews.Add(itemObj);

        var nameText  = itemObj.transform.Find("NameText")?.GetComponent<TMP_Text>();
        var levelText = itemObj.transform.Find("LevelText")?.GetComponent<TMP_Text>();

        if (nameText  != null) nameText.text  = req.senderUsername;
        if (levelText != null) levelText.text = $"Lv.{req.senderLevel}";

        SetSignature(itemObj, req.signature);
        SetAvatar(itemObj, req.avatarId);

        var acceptBtn = itemObj.transform.Find("AcceptButton")?.GetComponent<Button>();
        if (acceptBtn != null)
        {
            acceptBtn.onClick.RemoveAllListeners();
            acceptBtn.onClick.AddListener(() => StartCoroutine(AcceptFriendRequest(req.requestId)));
        }

        var declineBtn = itemObj.transform.Find("DeclineButton")?.GetComponent<Button>();
        if (declineBtn != null)
        {
            declineBtn.onClick.RemoveAllListeners();
            declineBtn.onClick.AddListener(() => StartCoroutine(DeclineFriendRequest(req.requestId)));
        }

        _socialPolishUI?.PolishCard(itemObj, FriendSocialPolishUI.CardKind.Request);
    }

    // -------------------------------------------------------
    // UI Rendering: Search Results
    // -------------------------------------------------------

    // Debounces player search input (>= 2 chars) before querying GET /api/friends/search
    private void OnSearchInputChanged(string text)
    {
        if (searchDebounceCoroutine != null)
        {
            StopCoroutine(searchDebounceCoroutine);
            searchDebounceCoroutine = null;
        }

        string trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length < 2)
        {
            ClearSearchResults();
            SetSearchEmptyState(true, trimmed.Length == 0
                ? "Type a username or ID to search"
                : "Type at least 2 characters...");
            if (searchStatusText != null) searchStatusText.text = string.Empty;
            return;
        }

        searchDebounceCoroutine = StartCoroutine(DebounceSearchRoutine(trimmed));
    }

    private IEnumerator DebounceSearchRoutine(string query)
    {
        yield return new WaitForSeconds(0.35f);
        yield return StartCoroutine(PerformSearch(query));
    }

    private void ClearSearchResults()
    {
        foreach (var view in searchItemViews)
        {
            if (view != null) Destroy(view);
        }
        searchItemViews.Clear();
    }

    private IEnumerator PerformSearch(string query)
    {
        if (searchStatusText != null)
            searchStatusText.text = string.Empty;
        SetSearchEmptyState(false);

        Transform searchHost = searchView != null ? searchView.transform : (searchContainer != null ? searchContainer.parent : null);
        ComponentLoadingView.Show(searchHost, "Searching");

        string encoded = UnityWebRequest.EscapeURL(query);
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/friends/search?q={encoded}&limit=10");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        ComponentLoadingView.Hide(searchHost);
        if (searchStatusText != null) searchStatusText.text = string.Empty;

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[FriendTabManager] Search failed ({req.responseCode}): {req.error}");
            ClearSearchResults();
            SetSearchEmptyState(true, "Search failed. Please try again.");
            yield break;
        }

        string raw = req.downloadHandler.text;
        string json = $"{{\"results\":{raw}}}";
        var wrapper = JsonUtility.FromJson<SearchResultsWrapper>(json);

        RebuildSearchResultsView(wrapper?.results);
    }

    private void RebuildSearchResultsView(SearchPlayerResultItem[] results)
    {
        ClearSearchResults();

        var container = searchContainer != null ? searchContainer : friendsContainer;
        if (container == null) return;

        if (results == null || results.Length == 0)
        {
            SetSearchEmptyState(true, "No players found");
            return;
        }

        SetSearchEmptyState(false);

        var prefab = searchItemPrefab != null ? searchItemPrefab : (requestItemPrefab != null ? requestItemPrefab : friendItemPrefab);
        if (prefab == null) return;

        foreach (var item in results)
        {
            CreateSearchResultItemView(item, container, prefab);
        }
    }

    private void CreateSearchResultItemView(SearchPlayerResultItem player, Transform container, GameObject prefab)
    {
        var itemObj = Instantiate(prefab, container);
        searchItemViews.Add(itemObj);

        var nameText = itemObj.transform.Find("NameText")?.GetComponent<TMP_Text>();
        var levelText = itemObj.transform.Find("LevelText")?.GetComponent<TMP_Text>();

        if (nameText != null) nameText.text = player.username;
        if (levelText != null) levelText.text = $"Lv.{player.level}";

        SetSignature(itemObj, player.signature);
        SetAvatar(itemObj, player.avatarId);

        var statusDot = itemObj.transform.Find("StatusDot")?.GetComponent<Image>();
        var statusLabel = itemObj.transform.Find("StatusText")?.GetComponent<TMP_Text>();

        if (statusDot != null)
        {
            if (player.status == "in_match")
                statusDot.color = new Color32(0xE8, 0xC1, 0x5A, 0xFF);
            else if (player.isOnline)
                statusDot.color = new Color32(0x58, 0xB8, 0x6B, 0xFF);
            else
                statusDot.color = new Color32(0x7A, 0x72, 0x68, 0xFF);
        }

        if (statusLabel != null)
        {
            if (player.status == "in_match") statusLabel.text = "In Battle";
            else if (player.isOnline) statusLabel.text = "Online";
            else statusLabel.text = "Offline";
        }

        // Hide unwanted buttons from template
        var removeBtn = itemObj.transform.Find("RemoveButton");
        if (removeBtn != null) removeBtn.gameObject.SetActive(false);

        var chatBtn = itemObj.transform.Find("CHatButton");
        if (chatBtn != null) chatBtn.gameObject.SetActive(false);

        var declineBtn = itemObj.transform.Find("DeclineButton");
        if (declineBtn != null) declineBtn.gameObject.SetActive(false);

        // Find primary action button (ActionButton in FriendSearchRequest, or AcceptButton / ChallengeButton)
        Button actionButton = null;
        TMP_Text actionBtnText = null;

        var actionBtn = itemObj.transform.Find("ActionButton")?.GetComponent<Button>();
        var acceptBtn = itemObj.transform.Find("AcceptButton")?.GetComponent<Button>();
        var challengeBtn = itemObj.transform.Find("ChallengeButton")?.GetComponent<Button>();

        if (actionBtn != null)
        {
            actionButton = actionBtn;
            actionBtnText = actionBtn.GetComponentInChildren<TMP_Text>();
        }
        else if (acceptBtn != null)
        {
            actionButton = acceptBtn;
            actionBtnText = acceptBtn.GetComponentInChildren<TMP_Text>();
        }
        else if (challengeBtn != null)
        {
            actionButton = challengeBtn;
            actionBtnText = challengeBtn.GetComponentInChildren<TMP_Text>();
        }

        var friendedMark = itemObj.transform.Find("Friended");
        if (friendedMark != null) friendedMark.gameObject.SetActive(false);

        if (actionButton != null)
        {
            actionButton.gameObject.SetActive(true);
            actionButton.onClick.RemoveAllListeners();

            switch (player.relationship)
            {
                case "friend":
                    actionButton.gameObject.SetActive(false);
                    if (friendedMark != null) friendedMark.gameObject.SetActive(true);
                    break;

                case "pending_sent":
                    if (actionBtnText != null) actionBtnText.text = "Sent";
                    actionButton.interactable = false;
                    break;

                case "pending_received":
                    if (actionBtnText != null) actionBtnText.text = "Accept";
                    actionButton.interactable = true;
                    actionButton.onClick.AddListener(() =>
                    {
                        StartCoroutine(SendFriendRequest(player.playerId, actionButton, actionBtnText));
                    });
                    break;

                default: // "none"
                    if (actionBtnText != null) actionBtnText.text = "Add Friend";
                    actionButton.interactable = true;
                    actionButton.onClick.AddListener(() =>
                    {
                        StartCoroutine(SendFriendRequest(player.playerId, actionButton, actionBtnText));
                    });
                    break;
            }
        }

        _socialPolishUI?.PolishCard(itemObj, FriendSocialPolishUI.CardKind.Search, player.isOnline, player.status);
    }

    private IEnumerator SendFriendRequest(string targetPlayerId, Button actionBtn, TMP_Text actionBtnText)
    {
        if (actionBtn != null) actionBtn.interactable = false;
        if (actionBtnText != null) actionBtnText.text = "...";

        string json = $"{{\"targetUsernameOrId\":\"{targetPlayerId}\"}}";
        using var req = new UnityWebRequest($"{config.backendUrl}/api/friends/request", "POST");
        req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            string resp = req.downloadHandler?.text ?? "";
            bool accepted = resp.Contains("request_accepted");
            Debug.Log($"[FriendTabManager] Friend request sent to {targetPlayerId}. Response: {resp}");
            if (accepted)
            {
                if (actionBtn != null) actionBtn.gameObject.SetActive(false);
                var friendedMark = actionBtn != null ? actionBtn.transform.parent.Find("Friended") : null;
                if (friendedMark != null) friendedMark.gameObject.SetActive(true);
            }
            else
            {
                if (actionBtnText != null) actionBtnText.text = "Sent";
                if (actionBtn != null) actionBtn.interactable = false;
            }
            if (accepted)
            {
                StartCoroutine(FetchFriendsList());
            }
        }
        else
        {
            string rawErr = req.downloadHandler?.text;
            Debug.LogError($"[FriendTabManager] Friend request to {targetPlayerId} failed: {rawErr ?? req.error}");
            if (actionBtnText != null) actionBtnText.text = "Add Friend";
            if (actionBtn != null) actionBtn.interactable = true;
        }
    }

    // -------------------------------------------------------
    // Real-Time SignalR Event Handlers
    // -------------------------------------------------------

    private void HandlePresenceChanged(LobbyHubClient.FriendPresenceData presence)
    {
        Debug.Log($"[FriendTabManager] HandlePresenceChanged: playerId={presence.playerId}, isOnline={presence.isOnline}, status={presence.status}");

        if (friendsCache.TryGetValue(presence.playerId, out var friend))
        {
            friend.isOnline = presence.isOnline;
            friend.status = presence.status;

            if (friendItemViews.TryGetValue(presence.playerId, out var itemObj) && itemObj != null)
            {
                UpdateFriendItemView(itemObj, friend);
            }
            UpdateOnlineCount();
        }
        else if (presence.isOnline)
        {
            Debug.Log($"[FriendTabManager] Received online presence for friend {presence.playerId} not in local cache. Fetching updated friends list!");
            StartCoroutine(FetchFriendsList());
        }
    }

    private void HandleNewFriendRequest(string _)
    {
        StartCoroutine(FetchPendingRequestsCount());
        if (requestsView != null && requestsView.activeSelf)
        {
            StartCoroutine(FetchPendingRequestsList());
        }
    }

    private void HandleFriendRequestAccepted(string _)
    {
        Debug.Log("[FriendTabManager] Friend request was accepted, refreshing friends list!");
        StartCoroutine(FetchFriendsList());
        StartCoroutine(FetchPendingRequestsCount());
    }

    private void HandleFriendRemoved(string _)
    {
        Debug.Log("[FriendTabManager] Friend was removed, refreshing friends list!");
        StartCoroutine(FetchFriendsList());
    }

    // -------------------------------------------------------
    // Actions: Challenge, Accept, Decline, Add Friend
    // -------------------------------------------------------

    // Sends a friendly match challenge via LobbyHubClient and opens the 30s outgoing waiting modal
    private void OnChallengeClicked(FriendProfile friend)
    {
        Debug.Log($"[FriendTabManager] Challenging friend: {friend.username} ({friend.playerId})");

        if (LobbyHubClient.Instance == null)
        {
            Debug.LogError("[FriendTabManager] LobbyHubClient.Instance is null — cannot send invite.");
            return;
        }

        StartCoroutine(LobbyHubClient.Instance.SendMatchInvite(
            friend.playerId,
            inviteId =>
            {
                Debug.Log($"[FriendTabManager] Invite sent, inviteId={inviteId}");

                if (MatchInviteModal.Instance != null)
                {
                    MatchInviteModal.Instance.ShowOutgoingWaiting(inviteId, friend.username);
                }
                else
                {
                    Debug.LogError("[FriendTabManager] MatchInviteModal.Instance is null — " +
                                   "make sure MatchInviteModal prefab is in the scene.");
                }
            },
            error =>
            {
                Debug.LogError($"[FriendTabManager] Failed to send challenge: {error}");
            }
        ));
    }

    // Accepts an incoming friend request (POST /api/friends/requests/{requestId}/accept) and refreshes lists
    private IEnumerator AcceptFriendRequest(string requestId)
    {
        using var req = new UnityWebRequest($"{config.backendUrl}/api/friends/requests/{requestId}/accept", "POST");
        req.uploadHandler = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            Debug.Log("[FriendTabManager] Friend request accepted!");
            StartCoroutine(FetchFriendsList());
            StartCoroutine(FetchPendingRequestsList());
            var dots = FindAnyObjectByType<NotificationDotManager>();
            if (dots != null)
                dots.RefreshFriend();
        }
        else
        {
            Debug.LogError($"[FriendTabManager] Accept failed ({req.responseCode}): {req.downloadHandler?.text ?? req.error}");
        }
    }

    private IEnumerator DeclineFriendRequest(string requestId)
    {
        using var req = new UnityWebRequest($"{config.backendUrl}/api/friends/requests/{requestId}/decline", "POST");
        req.uploadHandler = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            Debug.Log("[FriendTabManager] Friend request declined.");
            StartCoroutine(FetchPendingRequestsList());
            var dots = FindAnyObjectByType<NotificationDotManager>();
            if (dots != null)
                dots.RefreshFriend();
        }
        else
        {
            Debug.LogError($"[FriendTabManager] Decline failed ({req.responseCode}): {req.downloadHandler?.text ?? req.error}");
        }
    }

    // -------------------------------------------------------
    // Confirm Remove Friend Panel
    // -------------------------------------------------------

    private void ShowConfirmPanel(string targetPlayerId, string username)
    {
        pendingRemovePlayerId = targetPlayerId;
        pendingRemoveUsername = username;

        if (confirmMessageText != null)
            confirmMessageText.text = $"Remove {username} from friends?";

        if (confirmPanel != null) confirmPanel.SetActive(true);
    }

    private void OnConfirmYes()
    {
        if (confirmPanel != null) confirmPanel.SetActive(false);

        if (!string.IsNullOrEmpty(pendingRemovePlayerId))
            StartCoroutine(RemoveFriend(pendingRemovePlayerId, pendingRemoveUsername));

        pendingRemovePlayerId = null;
        pendingRemoveUsername = null;
    }

    private void OnConfirmNo()
    {
        if (confirmPanel != null) confirmPanel.SetActive(false);

        pendingRemovePlayerId = null;
        pendingRemoveUsername = null;
    }

    private IEnumerator RemoveFriend(string targetPlayerId, string username)
    {
        Debug.Log($"[FriendTabManager] Removing friend: {username} ({targetPlayerId})");

        // DELETE /api/Friends/{targetPlayerId}
        using var req = new UnityWebRequest($"{config.backendUrl}/api/Friends/{targetPlayerId}", "DELETE");
        req.uploadHandler   = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"[FriendTabManager] Friend {username} removed successfully.");

            // Remove from local cache and destroy UI immediately (don't wait for SignalR)
            friendsCache.Remove(targetPlayerId);
            if (friendItemViews.TryGetValue(targetPlayerId, out var itemObj))
            {
                if (itemObj != null) Destroy(itemObj);
                friendItemViews.Remove(targetPlayerId);
            }

            UpdateOnlineCount();

            // Show empty state if no friends left
            if (friendsCache.Count == 0 && emptyStateText != null)
                emptyStateText.gameObject.SetActive(true);
        }
        else
        {
            string err = req.downloadHandler?.text ?? req.error;
            Debug.LogError($"[FriendTabManager] Remove friend failed ({req.responseCode}): {err}");
        }
    }

    private void OnAddFriendClicked()
    {
        if (addFriendInput == null || string.IsNullOrWhiteSpace(addFriendInput.text)) return;
        string target = addFriendInput.text.Trim();

        StartCoroutine(SendFriendRequest(target));
    }

    private IEnumerator SendFriendRequest(string targetUsernameOrId)
    {
        if (addFriendStatusText != null)
        {
            addFriendStatusText.text = "Sending request...";
            addFriendStatusText.color = Color.white;
        }

        string json = $"{{\"targetUsernameOrId\":\"{targetUsernameOrId}\"}}";
        using var req = new UnityWebRequest($"{config.backendUrl}/api/friends/request", "POST");
        req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            string rawErr = req.downloadHandler?.text;
            Debug.LogError($"[FriendTabManager] Friend request failed ({req.responseCode}): {rawErr ?? req.error}");
            if (addFriendStatusText != null)
            {
                addFriendStatusText.text  = ParseFriendErrorMessage(rawErr);
                addFriendStatusText.color = new Color32(0xD9, 0x53, 0x4F, 0xFF);
            }
        }
        else
        {
            Debug.Log($"[FriendTabManager] Friend request sent successfully: {req.downloadHandler?.text}");
            if (addFriendStatusText != null)
            {
                addFriendStatusText.text = "Friend request sent!";
                addFriendStatusText.color = new Color(0.18f, 0.72f, 0.35f); // green
            }
            if (addFriendInput != null) addFriendInput.text = string.Empty;
        }
    }

    // -------------------------------------------------------
    // Error message helpers
    // -------------------------------------------------------

    /// <summary>
    /// Parse raw JSON error from backend (e.g. {"message":"request_already_sent"})
    /// and return a human-readable string to show in UI.
    /// </summary>
    private string ParseFriendErrorMessage(string rawJson)
    {
        if (string.IsNullOrEmpty(rawJson))
            return "Something went wrong. Please try again.";

        // Parse {"message":"..."} from backend
        string code = string.Empty;
        try
        {
            var wrapper = JsonUtility.FromJson<BackendErrorDto>(rawJson);
            if (!string.IsNullOrEmpty(wrapper?.message))
                code = wrapper.message;
        }
        catch { /* rawJson is not valid JSON — fall through */ }

        // Map error codes → friendly messages
        return code switch
        {
            "request_already_sent"   => "Friend request already sent.",
            "already_friends"        => "You are already friends with this player.",
            "player_not_found"       => "Player not found.",
            "cannot_add_self"        => "You cannot add yourself as a friend.",
            "request_already_exists" => "A pending request already exists.",
            _ when !string.IsNullOrEmpty(code) => code.Replace("_", " "), // fallback: humanize code
            _                        => "Failed to send request. Please try again."
        };
    }

    [Serializable]
    private class BackendErrorDto
    {
        public string message;
    }

    // -------------------------------------------------------
    // DTOs
    // -------------------------------------------------------

    [Serializable]
    public class FriendProfile
    {
        public string playerId;
        public string username;
        public int level;
        public bool isOnline;
        public string status; // "idle", "in_match", "offline"
        public string signature;
        public int avatarId;
    }

    [Serializable]
    private class FriendsListWrapper
    {
        public FriendProfile[] friends;
    }

    [Serializable]
    private class FriendRequestsWrapper
    {
        public FriendRequestItem[] requests;
    }

    [Serializable]
    private class FriendRequestItem
    {
        public string requestId;
        public string senderPlayerId;
        public string senderUsername;
        public int senderLevel;
        public string createdAt;
        public string signature;
        public int avatarId;
    }

    [Serializable]
    private class SearchResultsWrapper
    {
        public SearchPlayerResultItem[] results;
    }

    [Serializable]
    public class SearchPlayerResultItem
    {
        public string playerId;
        public string username;
        public int level;
        public string relationship; // "none", "friend", "pending_sent", "pending_received"
        public bool isOnline;
        public string status;
        public string signature;
        public int avatarId;
    }

    static void SetSignature(GameObject itemObj, string signature)
    {
        var signatureText = FindNamed<TMP_Text>(itemObj.transform, "SignatureText");
        if (signatureText != null)
            signatureText.text = signature ?? string.Empty;
    }

    static void SetAvatar(GameObject itemObj, int avatarId)
    {
        if (avatarId <= 0)
            return;

        var avatar = FindNamed<Image>(itemObj.transform, "Avatar");
        if (avatar == null)
            return;

        var sprite = AvatarSpriteCatalog.ResolveAvatar(avatarId);
        if (sprite != null)
            avatar.sprite = sprite;
    }

    static T FindNamed<T>(Transform root, string name) where T : Component
    {
        foreach (var component in root.GetComponentsInChildren<T>(true))
        {
            if (string.Equals(component.gameObject.name, name, StringComparison.Ordinal))
                return component;
        }
        return null;
    }
}
