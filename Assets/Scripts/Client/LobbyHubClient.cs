using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

public class LobbyHubClient : MonoBehaviour
{
    private static LobbyHubClient _instance;
    public static LobbyHubClient Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindAnyObjectByType<LobbyHubClient>();
            }
            return _instance;
        }
        private set => _instance = value;
    }

    [SerializeField] private BackendConfig config;
    public BackendConfig Config => config;

    public void SetConfig(BackendConfig cfg)
    {
        if (config == null) config = cfg;
    }

    public bool IsConnected => webSocket != null && webSocket.State == WebSocketState.Open;

    // Events dispatched on Unity Main Thread
    public event Action OnConnected;
    public event Action OnDisconnected;
    public event Action<MatchInviteData> OnMatchInviteReceived;
    public event Action<MatchReadyData> OnMatchReady;
    public event Action<FriendPresenceData> OnFriendPresenceChanged;
    public event Action<string> OnMatchInviteDeclined;
    public event Action<string> OnMatchInviteCancelled;
    public event Action<string> OnFriendRequestReceived;
    public event Action<string> OnFriendRequestAccepted;
    public event Action<string> OnFriendRemoved;
    public event Action<DirectChatMessageDto> OnDirectMessageReceived;
    public event Action<MaintenanceScheduledData> OnMaintenanceScheduled;
    public event Action<MaintenanceNoticeData> OnMaintenanceNotice;
    public event Action<MaintenanceDrainingData> OnMaintenanceDraining;
    public event Action<string> OnMaintenanceCancelled;
    public event Action OnServerLaunched;

    private ClientWebSocket webSocket;
    private CancellationTokenSource cts;
    private readonly ConcurrentQueue<Action> mainThreadQueue = new();
    private TutorialDialogBoxUI sessionReplacedDialog;
    private bool forcedLogoutNoticeShown;

    private const char RecordSeparator = '\x1e';

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            // Destroy duplicate gameObject since it is on dedicated PresenceManager
            Destroy(transform.root.gameObject);
            return;
        }
        _instance = this;
        DontDestroyOnLoad(transform.root.gameObject);
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        // When returning to login or logged out, disconnect and clean up persistent manager
        if (scene.name == "1_Login" || !PlayerSession.IsLoggedIn)
        {
            if (MaintenanceBannerUI.HasInstance)
                MaintenanceBannerUI.Instance.HideImmediate();
            Disconnect();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this) _instance = null;
            Destroy(transform.root.gameObject);
            return;
        }

        // Ensure connected whenever a new scene loads while logged in
        if (PlayerSession.IsLoggedIn && !IsConnected)
        {
            Connect();
        }
    }

    void Start()
    {
        // Auto-connect as soon as PresenceManager starts if player is logged in
        if (PlayerSession.IsLoggedIn && !IsConnected)
        {
            Connect();
        }
        if (PlayerSession.IsLoggedIn)
        {
            StartCoroutine(SessionValidationLoop());
            StartCoroutine(SyncActiveMaintenanceBanner());
        }
    }

    private IEnumerator SessionValidationLoop()
    {
        var wait = new WaitForSecondsRealtime(10f);
        while (PlayerSession.IsLoggedIn)
        {
            yield return wait;
            if (!PlayerSession.IsLoggedIn || config == null) yield break;

            using var request = UnityWebRequest.Get($"{config.backendUrl.TrimEnd('/')}/api/auth/session");
            config.SetHeaders(request, PlayerSession.Token);
            request.timeout = 5;
            yield return request.SendWebRequest();

            if (request.responseCode == 401 || request.responseCode == 403)
            {
                if ((request.downloadHandler?.text ?? string.Empty).IndexOf("session_replaced", StringComparison.OrdinalIgnoreCase) >= 0)
                    HandleSessionReplaced();
                else
                    HandleSessionExpired();
                yield break;
            }
        }
    }

    void Update()
    {
        while (mainThreadQueue.TryDequeue(out var action))
        {
            try
            {
                action?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LobbyHubClient] Error invoking main thread action: {ex}");
            }
        }
    }

    void OnDestroy()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        if (_instance == this)
        {
            Disconnect();
            _instance = null;
        }
    }

    public void Connect()
    {
        if (cts != null) return; // already connecting or connected: a second socket would break the first
        if (!PlayerSession.IsLoggedIn)
        {
            Debug.LogWarning("[LobbyHubClient] Cannot connect — not logged in.");
            return;
        }

        var attempt = cts = new CancellationTokenSource();
        var token = attempt.Token;
        var socket = webSocket = new ClientWebSocket();
        Task.Run(async () =>
        {
            await ConnectAsync(socket, token);
            Interlocked.CompareExchange(ref cts, null, attempt); // ended: allow a new connection, unless one replaced it already
        });
    }

    public void Disconnect()
    {
        cts?.Cancel();
        cts?.Dispose();
        cts = null;

        if (webSocket != null)
        {
            try
            {
                if (webSocket.State == WebSocketState.Open || webSocket.State == WebSocketState.Connecting)
                {
                    webSocket.Abort();
                }
                webSocket.Dispose();
            }
            catch { }
            webSocket = null;
        }
        Debug.Log("[LobbyHubClient] Disconnected from lobby hub.");
        mainThreadQueue.Enqueue(() => OnDisconnected?.Invoke());
    }

    private async Task ConnectAsync(ClientWebSocket socket, CancellationToken token)
    {
        try
        {
            if (config == null)
            {
                Debug.LogError("[LobbyHubClient] Cannot connect — BackendConfig is not assigned!");
                return;
            }

            string baseUrl = config.backendUrl.TrimEnd('/');
            string wsScheme = baseUrl.StartsWith("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
            string rawHost = baseUrl.Substring(baseUrl.IndexOf("://", StringComparison.Ordinal) + 3);
            string wsUrl = $"{wsScheme}://{rawHost}/hubs/lobby?access_token={Uri.EscapeDataString(PlayerSession.Token)}";

            socket.Options.SetRequestHeader("ngrok-skip-browser-warning", "true");

            Debug.Log($"[LobbyHubClient] Connecting to {rawHost}..."); // never log wsUrl: it holds the login token
            await socket.ConnectAsync(new Uri(wsUrl), token);

            // SignalR Handshake
            string handshake = $"{{\"protocol\":\"json\",\"version\":1}}{RecordSeparator}";
            byte[] handshakeBytes = Encoding.UTF8.GetBytes(handshake);
            await socket.SendAsync(new ArraySegment<byte>(handshakeBytes), WebSocketMessageType.Text, true, token);

            Debug.Log("[LobbyHubClient] Connected and sent handshake.");

            _ = Task.Run(() => PingLoopAsync(socket, token), token);
            await ReceiveLoopAsync(socket, token);
        }
        catch (Exception) when (token.IsCancellationRequested) { } // we disconnected on purpose
        catch (Exception ex)
        {
            Debug.LogError($"[LobbyHubClient] Connection error: {ex.Message}");
        }
    }

    private async Task PingLoopAsync(ClientWebSocket socket, CancellationToken token)
    {
        byte[] pingBytes = Encoding.UTF8.GetBytes($"{{\"type\":6}}{RecordSeparator}");
        while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            try
            {
                await Task.Delay(15000, token);
                if (socket.State == WebSocketState.Open)
                    await socket.SendAsync(new ArraySegment<byte>(pingBytes), WebSocketMessageType.Text, true, token);
            }
            catch { break; }
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken token)
    {
        var buffer = new byte[8192];
        var ms = new MemoryStream();

        while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                Debug.Log("[LobbyHubClient] Server closed connection.");
                break;
            }

            ms.Write(buffer, 0, result.Count);

            if (result.EndOfMessage)
            {
                string rawText = Encoding.UTF8.GetString(ms.ToArray());
                ms.SetLength(0);

                string[] messages = rawText.Split(RecordSeparator);
                foreach (var msg in messages)
                {
                    if (string.IsNullOrWhiteSpace(msg)) continue;
                    ProcessSignalRMessage(msg.Trim());
                }
            }
        }
    }

    private void ProcessSignalRMessage(string json)
    {
        // SignalR Handshake response acknowledgement
        if (json == "{}")
        {
            Debug.Log("[LobbyHubClient] SignalR handshake acknowledged by server. Connected & Online!");
            mainThreadQueue.Enqueue(() =>
            {
                OnConnected?.Invoke();
                if (this != null && isActiveAndEnabled && PlayerSession.IsLoggedIn)
                    StartCoroutine(SyncActiveMaintenanceBanner());
            });
            return;
        }

        // Ping response
        if (json.Contains("\"type\":6")) return;

        try
        {
            var hubMsg = JsonUtility.FromJson<SignalRInvocationMessage>(json);
            if (hubMsg == null || string.IsNullOrEmpty(hubMsg.target)) return;

            // Dispatch incoming SignalR LobbyHub frames onto the Unity main thread
            switch (hubMsg.target)
            {
                case "ReceiveMatchInvite":
                    int argsIdx = json.IndexOf("\"arguments\":[", StringComparison.Ordinal);
                    if (argsIdx >= 0)
                    {
                        string argObj = ExtractFirstJsonObject(json, argsIdx + 12);
                        if (!string.IsNullOrEmpty(argObj))
                        {
                            var invite = JsonUtility.FromJson<MatchInviteData>(argObj);
                            mainThreadQueue.Enqueue(() => OnMatchInviteReceived?.Invoke(invite));
                        }
                    }
                    break;

                case "MatchReady":
                    int readyIdx = json.IndexOf("\"arguments\":[", StringComparison.Ordinal);
                    if (readyIdx >= 0)
                    {
                        string argObj = ExtractFirstJsonObject(json, readyIdx + 12);
                        if (!string.IsNullOrEmpty(argObj))
                        {
                            var matchReady = JsonUtility.FromJson<MatchReadyData>(argObj);
                            mainThreadQueue.Enqueue(() => OnMatchReady?.Invoke(matchReady));
                        }
                    }
                    break;

                case "SessionReplaced":
                    mainThreadQueue.Enqueue(HandleSessionReplaced);
                    break;

                case "OnMaintenanceForceLogout":
                    mainThreadQueue.Enqueue(HandleMaintenanceForceLogout);
                    break;

                case "OnMaintenanceScheduled":
                {
                    int schedIdx = json.IndexOf("\"arguments\":[", StringComparison.Ordinal);
                    if (schedIdx >= 0)
                    {
                        string argObj = ExtractFirstJsonObject(json, schedIdx + 12);
                        if (!string.IsNullOrEmpty(argObj))
                        {
                            var data = JsonUtility.FromJson<MaintenanceScheduledData>(argObj);
                            mainThreadQueue.Enqueue(() =>
                            {
                                OnMaintenanceScheduled?.Invoke(data);
                                if (data != null && PlayerSession.IsLoggedIn)
                                {
                                    MaintenanceBannerUI.Instance.ShowScheduled(
                                        data.cycleId,
                                        data.title,
                                        data.message,
                                        data.scheduledStartUtc,
                                        data.scheduledEndUtc,
                                        data.maxDrainMinutes);
                                }
                            });
                        }
                    }
                    break;
                }

                case "OnMaintenanceNotice":
                {
                    int noticeIdx = json.IndexOf("\"arguments\":[", StringComparison.Ordinal);
                    if (noticeIdx >= 0)
                    {
                        string argObj = ExtractFirstJsonObject(json, noticeIdx + 12);
                        if (!string.IsNullOrEmpty(argObj))
                        {
                            var data = JsonUtility.FromJson<MaintenanceNoticeData>(argObj);
                            mainThreadQueue.Enqueue(() =>
                            {
                                OnMaintenanceNotice?.Invoke(data);
                                if (data != null && PlayerSession.IsLoggedIn)
                                {
                                    MaintenanceBannerUI.Instance.ShowNotice(
                                        data.cycleId,
                                        data.reminder,
                                        data.title,
                                        data.scheduledStartUtc);
                                }
                            });
                        }
                    }
                    break;
                }

                case "OnMaintenanceDraining":
                {
                    int drainIdx = json.IndexOf("\"arguments\":[", StringComparison.Ordinal);
                    if (drainIdx >= 0)
                    {
                        string argObj = ExtractFirstJsonObject(json, drainIdx + 12);
                        if (!string.IsNullOrEmpty(argObj))
                        {
                            var data = JsonUtility.FromJson<MaintenanceDrainingData>(argObj);
                            mainThreadQueue.Enqueue(() =>
                            {
                                OnMaintenanceDraining?.Invoke(data);
                                if (data != null && PlayerSession.IsLoggedIn)
                                {
                                    MaintenanceBannerUI.Instance.ShowDraining(
                                        data.cycleId,
                                        data.title,
                                        data.message,
                                        data.drainDeadlineUtc);
                                }
                            });
                        }
                    }
                    break;
                }

                case "OnMaintenanceCancelled":
                {
                    string cancelledId = string.Empty;
                    int cancelIdx = json.IndexOf("\"arguments\":[", StringComparison.Ordinal);
                    if (cancelIdx >= 0)
                    {
                        string argObj = ExtractFirstJsonObject(json, cancelIdx + 12);
                        if (!string.IsNullOrEmpty(argObj))
                        {
                            var data = JsonUtility.FromJson<MaintenanceCancelledData>(argObj);
                            cancelledId = data != null ? data.cycleId : string.Empty;
                        }
                    }
                    mainThreadQueue.Enqueue(() =>
                    {
                        OnMaintenanceCancelled?.Invoke(cancelledId);
                        if (MaintenanceBannerUI.HasInstance)
                            MaintenanceBannerUI.Instance.Hide();
                    });
                    break;
                }

                case "OnServerLaunched":
                    mainThreadQueue.Enqueue(() =>
                    {
                        OnServerLaunched?.Invoke();
                        if (MaintenanceBannerUI.HasInstance)
                            MaintenanceBannerUI.Instance.Hide();
                    });
                    break;

                case "OnFriendPresenceChanged":
                    int presIdx = json.IndexOf("\"arguments\":[", StringComparison.Ordinal);
                    if (presIdx >= 0)
                    {
                        string argObj = ExtractFirstJsonObject(json, presIdx + 12);
                        if (!string.IsNullOrEmpty(argObj))
                        {
                            var pres = JsonUtility.FromJson<FriendPresenceData>(argObj);
                            Debug.Log($"[LobbyHubClient] Received OnFriendPresenceChanged: playerId={pres.playerId}, isOnline={pres.isOnline}, status={pres.status}");
                            mainThreadQueue.Enqueue(() => OnFriendPresenceChanged?.Invoke(pres));
                        }
                    }
                    break;

                case "MatchInviteDeclined":
                    mainThreadQueue.Enqueue(() => OnMatchInviteDeclined?.Invoke("declined"));
                    break;

                case "MatchInviteCancelled":
                    mainThreadQueue.Enqueue(() => OnMatchInviteCancelled?.Invoke("cancelled"));
                    break;

                case "ReceiveFriendRequest":
                    mainThreadQueue.Enqueue(() => OnFriendRequestReceived?.Invoke("new_request"));
                    break;

                case "FriendRequestAccepted":
                    mainThreadQueue.Enqueue(() => OnFriendRequestAccepted?.Invoke("accepted"));
                    break;

                case "FriendRemoved":
                    mainThreadQueue.Enqueue(() => OnFriendRemoved?.Invoke("removed"));
                    break;

                case "ReceiveDirectMessage":
                    int msgIdx = json.IndexOf("\"arguments\":[", StringComparison.Ordinal);
                    if (msgIdx >= 0)
                    {
                        string argObj = ExtractFirstJsonObject(json, msgIdx + 12);
                        if (!string.IsNullOrEmpty(argObj))
                        {
                            var chatMsg = JsonUtility.FromJson<DirectChatMessageDto>(argObj);
                            mainThreadQueue.Enqueue(() => OnDirectMessageReceived?.Invoke(chatMsg));
                        }
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[LobbyHubClient] Failed to parse SignalR frame: {ex.Message}\nRaw: {json}");
        }
    }

    public void HandleSessionReplaced()
    {
        if (!PlayerSession.IsLoggedIn) return;
        if (forcedLogoutNoticeShown || PlayerSession.HasSessionReplacementNotice) return;

        Debug.Log($"[LobbyHubClient] {PlayerSession.SessionReplacedMessage}");
        PlayerSession.MarkSessionReplaced();
        forcedLogoutNoticeShown = true;

        ShowForcedLogoutDialog("Session Notice", PlayerSession.SessionReplacedMessage);
    }

    private void HandleMaintenanceForceLogout()
    {
        if (!PlayerSession.IsLoggedIn || forcedLogoutNoticeShown) return;

        forcedLogoutNoticeShown = true;
        if (MaintenanceBannerUI.HasInstance)
            MaintenanceBannerUI.Instance.HideImmediate();
        Debug.Log($"[LobbyHubClient] {PlayerSession.MaintenanceLogoutMessage}");
        ShowForcedLogoutDialog("Maintenance Notice", PlayerSession.MaintenanceLogoutMessage);
    }

    private void ShowForcedLogoutDialog(string title, string message)
    {
        if (sessionReplacedDialog == null)
        {
            var prefab = Resources.Load<TutorialDialogBoxUI>("UI/TutorialDialogBox");
            if (prefab != null)
            {
                sessionReplacedDialog = Instantiate(prefab);
                sessionReplacedDialog.name = "SessionReplacedDialog";
                sessionReplacedDialog.SetSortingOrder(2000);
            }
        }

        if (sessionReplacedDialog == null)
        {
            Debug.LogError("[LobbyHubClient] Could not load the session replacement dialog. Keeping the current session open until confirmation UI is available.");
            return;
        }

        sessionReplacedDialog.ShowSessionReplacement(
            title,
            message,
            ConfirmSessionReplacement);
    }

    private void ConfirmSessionReplacement()
    {
        if (sessionReplacedDialog != null)
            sessionReplacedDialog.Hide();

        PlayerSession.Clear();
        var networkManager = Unity.Netcode.NetworkManager.Singleton;
        if (networkManager != null && networkManager.IsListening)
            networkManager.Shutdown();

        UnityEngine.SceneManagement.SceneManager.LoadScene("1_Login");
    }

    public void HandleSessionExpired()
    {
        if (!PlayerSession.IsLoggedIn) return;
        if (MaintenanceBannerUI.HasInstance)
            MaintenanceBannerUI.Instance.HideImmediate();
        Debug.LogWarning("[LobbyHubClient] Access token expired or is no longer accepted; returning to Login.");
        PlayerSession.Clear();

        var networkManager = Unity.Netcode.NetworkManager.Singleton;
        if (networkManager != null && networkManager.IsListening)
            networkManager.Shutdown();

        UnityEngine.SceneManagement.SceneManager.LoadScene("1_Login");
    }

    private string ExtractFirstJsonObject(string text, int startIndex)
    {
        int start = text.IndexOf('{', startIndex);
        if (start < 0) return string.Empty;

        int depth = 0;
        for (int i = start; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}')
            {
                depth--;
                if (depth == 0) return text.Substring(start, i - start + 1);
            }
        }
        return string.Empty;
    }

    // -------------------------------------------------------
    // REST API Helpers
    // -------------------------------------------------------

    // Calls POST /api/friends/match/invite to create a 30s challenge and trigger ReceiveMatchInvite on target
    public IEnumerator SendMatchInvite(string targetPlayerId, Action<string> onSuccess, Action<string> onError)
    {
        string json = $"{{\"targetPlayerId\":\"{targetPlayerId}\"}}";
        using var req = new UnityWebRequest($"{config.backendUrl}/api/friends/match/invite", "POST");
        req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            onError?.Invoke(ExtractFriendlyHttpError(req, "Unable to send match invite. Please try again."));
        else
        {
            var res = JsonUtility.FromJson<InviteResponse>(req.downloadHandler.text);
            onSuccess?.Invoke(res.inviteId);
        }
    }

    // Calls POST /api/friends/match/invite/{inviteId}/accept to spawn the friendly match and emit MatchReady
    public IEnumerator AcceptMatchInvite(string inviteId, Action<MatchReadyData> onSuccess, Action<string> onError)
    {
        using var req = new UnityWebRequest($"{config.backendUrl}/api/friends/match/invite/{inviteId}/accept", "POST");
        req.uploadHandler = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            onError?.Invoke(ExtractFriendlyHttpError(req, "Unable to accept match invite. Please try again."));
        else
        {
            var joinInfo = JsonUtility.FromJson<MatchReadyData>(req.downloadHandler.text);
            onSuccess?.Invoke(joinInfo);
        }
    }

    [Serializable]
    private class ApiErrorResponse
    {
        public string message;
        public string error;
    }

    private static string ExtractFriendlyHttpError(UnityWebRequest req, string fallback)
    {
        string body = req.downloadHandler != null ? req.downloadHandler.text : null;
        if (!string.IsNullOrWhiteSpace(body))
        {
            string trimmed = body.Trim();
            if (trimmed.StartsWith("{"))
            {
                try
                {
                    var parsed = JsonUtility.FromJson<ApiErrorResponse>(trimmed);
                    if (parsed != null)
                    {
                        if (!string.IsNullOrWhiteSpace(parsed.message)) return parsed.message.Trim();
                        if (!string.IsNullOrWhiteSpace(parsed.error))   return parsed.error.Trim();
                    }
                }
                catch { }
            }
            else if (!trimmed.StartsWith("<") && trimmed.Length <= 160)
            {
                return trimmed.Trim('"');
            }
        }

        if (req.result == UnityWebRequest.Result.ConnectionError)
            return "Unable to connect to the server. Please check your connection.";

        return fallback;
    }

    public IEnumerator DeclineMatchInvite(string inviteId, Action onDone = null)
    {
        using var req = new UnityWebRequest($"{config.backendUrl}/api/friends/match/invite/{inviteId}/decline", "POST");
        req.uploadHandler = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();
        onDone?.Invoke();
    }

    public IEnumerator CancelMatchInvite(string inviteId, Action onDone = null)
    {
        using var req = new UnityWebRequest($"{config.backendUrl}/api/friends/match/invite/{inviteId}/cancel", "POST");
        req.uploadHandler = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();
        onDone?.Invoke();
    }

    private IEnumerator SyncActiveMaintenanceBanner()
    {
        if (!PlayerSession.IsLoggedIn || config == null || string.IsNullOrWhiteSpace(config.backendUrl))
            yield break;

        string baseUrl = config.backendUrl.TrimEnd('/');

        // 1. Check public system config for active maintenance/draining OR active SCHEDULED cycle
        bool backendSupportsScheduledField = false;
        using (var cfgReq = UnityWebRequest.Get($"{baseUrl}/api/system/config"))
        {
            config.SetHeaders(cfgReq, PlayerSession.Token);
            cfgReq.timeout = 6;
            yield return cfgReq.SendWebRequest();

            if (!PlayerSession.IsLoggedIn) yield break;

            if (cfgReq.result == UnityWebRequest.Result.Success && !string.IsNullOrWhiteSpace(cfgReq.downloadHandler?.text))
            {
                string rawCfg = cfgReq.downloadHandler.text;
                backendSupportsScheduledField = rawCfg.IndexOf("scheduledCycleId", StringComparison.OrdinalIgnoreCase) >= 0;
                try
                {
                    var sysCfg = JsonUtility.FromJson<PublicSystemConfigResponse>(rawCfg);
                    if (sysCfg != null)
                    {
                        if (sysCfg.maintenanceMode)
                        {
                            MaintenanceBannerUI.Instance.ShowDraining(
                                "system-config",
                                sysCfg.maintenanceTitle,
                                sysCfg.maintenanceMessage,
                                sysCfg.maintenanceEstimatedEndUtc);
                            yield break;
                        }

                        if (!string.IsNullOrEmpty(sysCfg.scheduledCycleId))
                        {
                            MaintenanceBannerUI.Instance.ShowScheduled(
                                sysCfg.scheduledCycleId,
                                sysCfg.scheduledMaintenanceTitle,
                                sysCfg.scheduledMaintenanceMessage,
                                sysCfg.scheduledMaintenanceStartUtc,
                                sysCfg.scheduledMaintenanceEndUtc);
                            yield break;
                        }

                        if (backendSupportsScheduledField)
                        {
                            // Backend explicitly reports no active maintenance and no scheduled cycle
                            if (MaintenanceBannerUI.HasInstance)
                                MaintenanceBannerUI.Instance.Hide();
                            yield break;
                        }
                    }
                }
                catch { }
            }
        }

        // 2. If not draining yet, check recent Maintenance advance-schedule notices in Mailbox
        // so players who log in AFTER Admin scheduled maintenance still see the top bar immediately.
        using (var mailReq = UnityWebRequest.Get($"{baseUrl}/api/game-notification"))
        {
            config.SetHeaders(mailReq, PlayerSession.Token);
            mailReq.timeout = 6;
            yield return mailReq.SendWebRequest();

            if (!PlayerSession.IsLoggedIn) yield break;
            if (mailReq.result != UnityWebRequest.Result.Success) yield break;

            string body = mailReq.downloadHandler?.text;
            if (string.IsNullOrWhiteSpace(body)) yield break;

            try
            {
                var wrapper = JsonUtility.FromJson<MaintenanceMailArrayWrapper>($"{{\"items\":{body}}}");
                if (wrapper?.items == null || wrapper.items.Length == 0) yield break;

                DateTime nowUtc = DateTime.UtcNow;
                MaintenanceMailItem latestMaint = null;
                DateTime latestCreatedUtc = DateTime.MinValue;

                foreach (var item in wrapper.items)
                {
                    if (item == null || !string.Equals(item.type, "Maintenance", StringComparison.OrdinalIgnoreCase))
                        continue;

                    DateTime created = DateTime.MinValue;
                    if (!string.IsNullOrWhiteSpace(item.createdAt))
                        DateTime.TryParse(item.createdAt, System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out created);

                    if (latestMaint == null || created > latestCreatedUtc)
                    {
                        latestMaint = item;
                        latestCreatedUtc = created;
                    }
                }

                if (latestMaint == null) yield break;

                // Compensation or completion mail means maintenance already finished — do not show schedule banner
                if (latestMaint.rewardGems > 0 || latestMaint.hasReward) yield break;

                string lowerTitle = (latestMaint.title ?? string.Empty).ToLowerInvariant();
                if (lowerTitle.Contains("complete") || lowerTitle.Contains("restored") || lowerTitle.Contains("reopen") || lowerTitle.Contains("compensation"))
                    yield break;

                if (MaintenanceBannerUI.TryExtractVnScheduledTimeUtc(latestMaint.message, out DateTime schedUtc))
                {
                    // Show if scheduled start is still upcoming (or within a 30m grace window)
                    if (schedUtc > nowUtc.AddMinutes(-30))
                    {
                        MaintenanceBannerUI.Instance.ShowRawNotice(
                            latestMaint.id,
                            latestMaint.title,
                            latestMaint.message,
                            schedUtc,
                            urgent: false);
                    }
                }
                else if (!latestMaint.isRead && !latestMaint.read && latestCreatedUtc >= nowUtc.AddHours(-6))
                {
                    // Custom notice without a timestamp: show if unread and created recently
                    MaintenanceBannerUI.Instance.ShowRawNotice(
                        latestMaint.id,
                        latestMaint.title,
                        latestMaint.message,
                        null,
                        urgent: false);
                }
            }
            catch { }
        }
    }

    // -------------------------------------------------------
    // DTOs
    // -------------------------------------------------------

    [Serializable]
    private class SignalRInvocationMessage
    {
        public int type;
        public string target;
    }

    [Serializable]
    private class InviteResponse
    {
        public string inviteId;
    }

    [Serializable]
    public class MatchInviteData
    {
        public string inviteId;
        public string senderPlayerId;
        public string senderUsername;
        public int expiresInSeconds;
    }

    [Serializable]
    public class MatchReadyData : MatchmakingManager.CurrentMatchResponse { }

    [Serializable]
    public class FriendPresenceData
    {
        public string playerId;
        public bool isOnline;
        public string status; // "idle", "in_match", "offline"
    }

    [Serializable]
    public class MaintenanceScheduledData
    {
        public string cycleId;
        public string title;
        public string message;
        public string scheduledStartUtc;
        public string scheduledEndUtc;
        public int maxDrainMinutes;
    }

    [Serializable]
    public class MaintenanceNoticeData
    {
        public string cycleId;
        public string reminder;
        public string title;
        public string scheduledStartUtc;
    }

    [Serializable]
    public class MaintenanceDrainingData
    {
        public string cycleId;
        public string title;
        public string message;
        public string drainDeadlineUtc;
    }

    [Serializable]
    private class MaintenanceCancelledData
    {
        public string cycleId;
    }

    [Serializable]
    private class PublicSystemConfigResponse
    {
        public bool maintenanceMode;
        public string maintenanceTitle;
        public string maintenanceMessage;
        public string maintenanceEstimatedEndUtc;
        public string scheduledCycleId;
        public string scheduledMaintenanceTitle;
        public string scheduledMaintenanceMessage;
        public string scheduledMaintenanceStartUtc;
        public string scheduledMaintenanceEndUtc;
    }

    [Serializable]
    private class MaintenanceMailItem
    {
        public string id;
        public string type;
        public string title;
        public string message;
        public bool isRead;
        public bool read;
        public string createdAt;
        public int rewardGems;
        public bool hasReward;
    }

    [Serializable]
    private class MaintenanceMailArrayWrapper
    {
        public MaintenanceMailItem[] items;
    }
}
