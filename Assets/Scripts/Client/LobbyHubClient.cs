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
            StartCoroutine(SessionValidationLoop());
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
            mainThreadQueue.Enqueue(() => OnConnected?.Invoke());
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
    public class MatchReadyData
    {
        public string matchId;
        public string serverIp;
        public int serverPort;
        public string mode;
        public string player1Name;
        public string player2Name;
    }

    [Serializable]
    public class FriendPresenceData
    {
        public string playerId;
        public bool isOnline;
        public string status; // "idle", "in_match", "offline"
    }
}
