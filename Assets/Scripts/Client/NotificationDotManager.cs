using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

public class NotificationDotManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;

    [Tooltip("Background re-check interval (seconds).")]
    [SerializeField] private float refreshIntervalSeconds = 60f;

    [Header("Dot GameObjects")]
    [SerializeField] private GameObject mailboxDot;
    [SerializeField] private GameObject friendDot;
    [SerializeField] private GameObject chatDot;
    [SerializeField] private GameObject questDot;

    [System.Serializable] private class NotificationDto { public bool isRead; }
    [System.Serializable] private class NotificationWrapper { public NotificationDto[] items; }

    [System.Serializable] private class FriendRequestStub { public string requestId; }
    [System.Serializable] private class FriendRequestWrapper { public FriendRequestStub[] items; }

    [System.Serializable] private class RewardProgressStub { public bool isCompleted; public bool isReceived; }
    [System.Serializable] private class RewardProgressWrapper { public RewardProgressStub[] items; }

    MonoBehaviour _runner;
    bool _autoRefreshStarted;
    bool _hubHooked;

    void OnEnable()
    {
        TryHookHub();
    }

    void OnDisable()
    {
        UnhookHub();
    }

    public void SetRunner(MonoBehaviour runner)
    {
        _runner = runner;
    }

    public void RefreshAll()
    {
        var host = GetRunner();
        if (host == null)
            return;

        host.StartCoroutine(EnsureHubHooked());
        host.StartCoroutine(CheckMailbox());
        host.StartCoroutine(CheckFriend());
        host.StartCoroutine(CheckChat());
        host.StartCoroutine(CheckQuest());
    }

    public void StartAutoRefresh()
    {
        if (_autoRefreshStarted) return;

        var host = GetRunner();
        if (host == null)
            return;

        _autoRefreshStarted = true;
        host.StartCoroutine(AutoRefreshLoop());
    }

    public void RefreshMailbox() => Run(CheckMailbox());

    public void RefreshFriend() => Run(CheckFriend());

    public void ClearChatDot() => SetDot(chatDot, false);

    void TryHookHub()
    {
        if (_hubHooked || LobbyHubClient.Instance == null)
            return;

        LobbyHubClient.Instance.OnFriendRequestReceived += OnFriendRequestReceived;
        LobbyHubClient.Instance.OnDirectMessageReceived += OnDirectMessageReceived;
        _hubHooked = true;
    }

    void UnhookHub()
    {
        if (!_hubHooked || LobbyHubClient.Instance == null)
        {
            _hubHooked = false;
            return;
        }

        LobbyHubClient.Instance.OnFriendRequestReceived -= OnFriendRequestReceived;
        LobbyHubClient.Instance.OnDirectMessageReceived -= OnDirectMessageReceived;
        _hubHooked = false;
    }

    IEnumerator EnsureHubHooked()
    {
        while (!_hubHooked && LobbyHubClient.Instance == null)
            yield return null;

        TryHookHub();
    }

    void OnFriendRequestReceived(string _) => SetDot(friendDot, true);

    void OnDirectMessageReceived(DirectChatMessageDto message)
    {
        if (message != null && message.senderId == PlayerSession.PlayerId)
            return;

        SetDot(chatDot, true);
    }

    IEnumerator CheckMailbox()
    {
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/game-notification");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            yield break;

        var wrapper = JsonUtility.FromJson<NotificationWrapper>(
            "{\"items\":" + req.downloadHandler.text + "}");

        bool hasUnread = false;
        if (wrapper != null && wrapper.items != null)
        {
            foreach (var n in wrapper.items)
            {
                if (!n.isRead)
                {
                    hasUnread = true;
                    break;
                }
            }
        }

        SetDot(mailboxDot, hasUnread);
    }

    IEnumerator CheckFriend()
    {
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/friends/requests");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            yield break;

        var wrapper = JsonUtility.FromJson<FriendRequestWrapper>(
            "{\"items\":" + req.downloadHandler.text + "}");

        bool hasPending = wrapper != null && wrapper.items != null && wrapper.items.Length > 0;
        SetDot(friendDot, hasPending);
    }

    IEnumerator CheckChat()
    {
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/chat/unread-count");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            yield break;

        var res = JsonUtility.FromJson<DirectChatUnreadCountResponse>(req.downloadHandler.text);
        SetDot(chatDot, res != null && res.totalUnreadCount > 0);
    }

    IEnumerator CheckQuest()
    {
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/rewardprogress");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            yield break;

        var wrapper = JsonUtility.FromJson<RewardProgressWrapper>(
            "{\"items\":" + req.downloadHandler.text + "}");

        bool claimable = false;
        if (wrapper != null && wrapper.items != null)
        {
            foreach (var progress in wrapper.items)
            {
                if (progress.isCompleted && !progress.isReceived)
                {
                    claimable = true;
                    break;
                }
            }
        }

        SetDot(questDot, claimable);
    }

    IEnumerator AutoRefreshLoop()
    {
        while (true)
        {
            yield return new WaitForSeconds(refreshIntervalSeconds);
            if (PlayerSession.IsLoggedIn)
                RefreshAll();
        }
    }

    void SetDot(GameObject dot, bool show)
    {
        if (dot == null || dot == gameObject)
            return;

        if (dot.activeSelf != show)
            dot.SetActive(show);
    }

    void Run(IEnumerator routine)
    {
        var host = GetRunner();
        if (host != null)
            host.StartCoroutine(routine);
    }

    MonoBehaviour GetRunner()
    {
        if (isActiveAndEnabled) return this;
        if (_runner != null && _runner.isActiveAndEnabled) return _runner;
        return null;
    }
}
