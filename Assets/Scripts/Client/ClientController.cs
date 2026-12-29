using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Thin intersection layer. Starts client init, routes bridge RPCs to session,
/// routes input to interaction system, routes decisions to bridge.
/// Does not own any data or scene objects — those live in ClientMatchSession and ClientScene.
/// </summary>
public class ClientController : MonoBehaviour, ISyncedBridgeClient
{
    public event System.Action OnMatchReady;
    public event System.Action<bool, string, int, int> OnStoryMatchEndedEvent;
    public bool IsMatchReady { get; private set; }
    public bool IsConnecting { get; private set; }

    public SyncedBridge bridge;

    [Header("Data")]
    [SerializeField] public ClientMatchSession session;

    [Header("Ref")]
    [SerializeField] private ClientScene scene;
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] private FormationPrepManager prep; // null in scenes without formation prep

    public ClientScene Scene => scene;

    [Header("Audio")]
    public AudioClip battleBGM;

    // -------------------------------------------------------
    // Error Guard
    // -------------------------------------------------------

    private int trialErrorCount = 0;
    private int totalErrorCount = 0;
    private bool initPackageReceived = false;


    IEnumerator ClientGuard()
    {
        while (true)
        {
            if (trialErrorCount > 10 || totalErrorCount > 50)
            {
                Debug.LogError("[ClientController] Too many errors — critically wrong!");
                // TODO: disconnect, return to main menu
                yield break;
            }
            yield return new WaitForSeconds(60f);
            trialErrorCount = 0;
        }
    }

    void IncrementErrors()
    {
        trialErrorCount++;
        totalErrorCount++;
    }

    // -------------------------------------------------------
    // Unity
    // -------------------------------------------------------
    private void Start()
    {
        scene.loadingScreen.Show("Connecting to the battle server", 0.35f);
        StartCoroutine(ConnectWithRetry());
    }

    [Header("Connection Retry")]
    [Tooltip("Total StartClient attempts before giving up (with WebSockets/TCP, ECONNREFUSED fails immediately while the dedicated server is booting).")]
    [SerializeField] private int connectMaxAttempts = 8;
    [Tooltip("Seconds to wait for the SyncedBridge to spawn after each StartClient attempt.")]
    [SerializeField] private float connectAttemptTimeout = 15f;
    [SerializeField] private float connectRetryDelay = 1.0f;

    /// <summary>
    /// Previously a single StartClient() call: if the freshly spawned server was not listening yet
    /// (or crashed), ClientMenuReturner swallowed the disconnect during tutorials and the screen stayed on
    /// "Connecting to server..." forever. Now we retry a few times, then leave cleanly.
    /// </summary>
    IEnumerator ConnectWithRetry()
    {
        IsConnecting = true;
        for (int attempt = 1; attempt <= connectMaxAttempts; attempt++)
        {
            if (attempt > 1)
            {
                scene.loadingScreen.Show($"Connecting to the battle server, try {attempt} of {connectMaxAttempts}", 0.35f);

                var nm = NetworkManager.Singleton;
                if (nm != null)
                {
                    if (nm.IsListening)
                        nm.Shutdown();

                    float shutdownWait = 0f;
                    while (nm != null && (nm.IsListening || nm.ShutdownInProgress) && shutdownWait < 2f)
                    {
                        shutdownWait += Time.unscaledDeltaTime;
                        yield return null;
                    }
                }
                yield return new WaitForSecondsRealtime(connectRetryDelay);
            }

            bool started = ConnectToServer();
            if (!started)
            {
                Debug.LogWarning($"[ClientController] Connect attempt {attempt}/{connectMaxAttempts} failed to start client (transport/shutdown busy).");
                continue;
            }

            float waited = 0f;
            while (bridge == null && waited < connectAttemptTimeout)
            {
                // StartClient failed or the server refused/closed the connection -> retry right away
                if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening) break;
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            if (bridge != null)
            {
                IsConnecting = false;
                yield break; // OnBridgeReady took over
            }
            Debug.LogWarning($"[ClientController] Connect attempt {attempt}/{connectMaxAttempts} failed.");
        }

        IsConnecting = false;

        Debug.LogError("[ClientController] Could not reach the battle server - leaving the match.");
        scene.loadingScreen.Show("The battle server did not answer. Going back to the menu.");
        yield return new WaitForSecondsRealtime(2f);

        bool wasTutorial = TutorialContext.IsActive;
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            NetworkManager.Singleton.Shutdown();
        TutorialContext.Reset();

        string dest = wasTutorial && sceneConfig != null && Application.CanStreamedLevelBeLoaded(sceneConfig.storyProgressScene)
            ? sceneConfig.storyProgressScene
            : (sceneConfig != null ? sceneConfig.mainMenuScene : "3_MainMenu");
        UnityEngine.SceneManagement.SceneManager.LoadScene(dest);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrapNetworkManagerInEditor()
    {
#if UNITY_EDITOR
        if (NetworkManager.Singleton != null)
            return;

        if (FindAnyObjectByType<NetworkManager>(FindObjectsInactive.Include) != null)
            return;

        CreateFallbackEditorNetworkManager();
#endif
    }

#if UNITY_EDITOR
    private static NetworkManager CreateFallbackEditorNetworkManager()
    {
        var go = new GameObject("NetworkManager (EditorAutoBootstrap)");
        go.SetActive(false);

        var transport = go.AddComponent<UnityTransport>();
        transport.UseWebSockets = true;
        transport.UseEncryption = false;
        transport.MaxPacketQueueSize = 1024;
        transport.MaxPayloadSize = 6144;
        transport.HeartbeatTimeoutMS = 500;
        transport.ConnectTimeoutMS = 1000;
        transport.MaxConnectAttempts = 60;
        transport.DisconnectTimeoutMS = 30000;

        var nm = go.AddComponent<NetworkManager>();
        nm.RunInBackground = true;

        var config = new NetworkConfig
        {
            ProtocolVersion = 0,
            NetworkTransport = transport,
            TickRate = 30,
            ClientConnectionBufferTimeout = 10,
            ConnectionApproval = true,
            EnableTimeResync = false,
            TimeResyncInterval = 30,
            EnsureNetworkVariableLengthSafety = false,
            EnableSceneManagement = false,
            ForceSamePrefabs = false,
            RecycleNetworkIds = true,
            NetworkIdRecycleDelay = 120,
            RpcHashSize = HashSize.VarIntFourBytes,
            LoadSceneTimeOut = 120,
            SpawnTimeout = 10,
            EnableNetworkLogs = true,
            AutoSpawnPlayerPrefabClientSide = true
        };

        var prefabsList = UnityEditor.AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(
            "Assets/Prefabs/Network/MyNetworkPrefabsList.asset");
        if (prefabsList != null)
        {
            config.Prefabs.NetworkPrefabsLists.Add(prefabsList);
        }
        else
        {
            Debug.LogWarning("[ClientController] Could not find Assets/Prefabs/Network/MyNetworkPrefabsList.asset for Editor auto-bootstrap.");
        }

        nm.NetworkConfig = config;
        go.AddComponent<PersistentObject>();
        go.SetActive(true);

        Debug.Log("[ClientController] Play Mode started outside 0_Bootstrap — auto-created Editor NetworkManager (WebSockets + MyNetworkPrefabsList).");
        return nm;
    }
#endif

    bool ConnectToServer()
    {
        var nm = NetworkManager.Singleton;
#if UNITY_EDITOR
        if (nm == null)
            nm = CreateFallbackEditorNetworkManager();
#endif
        if (nm == null)
        {
            Debug.LogError("[ClientController] NetworkManager.Singleton is null! Make sure the game starts from 0_Bootstrap.");
            return false;
        }

        var transport = nm.GetComponent<UnityTransport>();
        if (transport == null)
        {
            Debug.LogError("[ClientController] UnityTransport component is missing on NetworkManager!");
            return false;
        }

        if (string.IsNullOrEmpty(PlayerSession.ServerIp) || PlayerSession.ServerPort <= 0)
        {
            Debug.LogError($"[ClientController] Invalid battle server endpoint '{PlayerSession.ServerIp}:{PlayerSession.ServerPort}'.");
            return false;
        }

        transport.SetConnectionData(
            PlayerSession.ServerIp,
            (ushort)PlayerSession.ServerPort);

        nm.NetworkConfig.ConnectionData =
            Encoding.UTF8.GetBytes(PlayerSession.Token ?? string.Empty);

        return nm.StartClient();
    }

    
    public void OnBridgeReady(SyncedBridge bridge)
    {
        this.bridge = bridge;
        IsConnecting = false;
        scene.loadingScreen.Show("Loading the map and the units", 0.7f);
        StartCoroutine(ClientGuard());
        StartCoroutine(InitSequence());
    }


    void Update()
    {
        scene.cameraController.Move(scene.input.MoveInput, scene.input.IsFastMove);
        if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()) // over the UI the wheel scrolls the UI
            scene.cameraController.Zoom(scene.input.ZoomInput);
    }

    // -------------------------------------------------------
    // Init Sequence
    // -------------------------------------------------------

    IEnumerator InitSequence()
    {
        while (!TryInitRegistries())
        {
            Debug.LogError("[ClientController] Registry init failed, retrying...");
            IncrementErrors();
            yield return new WaitForSeconds(1f);
        }
        // Request initial state — SyncMachine takes over once snapshot arrives
        StartCoroutine(SyncReceiverLoop());
        //Init complete, ready to receive first snapshot of the match session
        scene.syncMachine.Init();
        session.Init();
        yield return TryRequestInitialStateServer();

        // Wait until first sync confirmed (with timeout)
        float initTimeout = 30f;
        float elapsed = 0f;
        while (session.CurrentToken == -1 && elapsed < initTimeout)
        {
            if (prep == null || !prep.IsActive) // formation prep can legitimately take minutes
                elapsed += Time.deltaTime;
            yield return null;
        }

        if (session.CurrentToken == -1)
        {
            Debug.LogError("[ClientController] Init sequence timed out waiting for first snapshot");
            IncrementErrors();
            yield break;
        }

        Debug.Log("[ClientController] Client initialized successfully.");

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayBattleBGMForCurrentScene(battleBGM);

        //Start the statemachines that requires data from now on
        scene.visualController.StartUILoop();
        IsMatchReady = true;
        OnMatchReady?.Invoke();
    }

    IEnumerator TryRequestInitialStateServer()
    {
        while (!initPackageReceived)
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening || bridge == null || !bridge.IsSpawned)
            {
                Debug.LogWarning("[ClientController] Connection closed before initial state package arrived.");
                yield break;
            }
            bridge.RequestInitialStateServerRpc();
            yield return new WaitForSeconds(1f);
        }
    }

    bool TryInitRegistries()
    {
        try
        {
            scene.unitPrefabRegistry.Init();
            scene.skillLibrary.Init();
            session.mapRegistry.Init();
            scene.effectRegistry.Init();
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[ClientController] Registry init exception: {e.Message}");
            return false;
        }
    }
    // -------------------------------------------------------
    // Bridge -> Server
    // -------------------------------------------------------

    public void TryDecision(int unitId, Vector3Int target, DecisionType type, int skillId)
        => bridge.SendDecisionServerRpc(unitId, target, type, skillId, session.CurrentToken);

    public void RequestForfeit()
    {
        if (bridge != null)
        {
            Debug.Log("[ClientController] Sending forfeit request to server.");
            bridge.RequestForfeitServerRpc();
        }
        else
        {
            Debug.LogWarning("[ClientController] Cannot forfeit — SyncedBridge is null.");
        }
    }

    // -------------------------------------------------------
    // Bridge -> Client (from SyncedBridge RPCs)
    // -------------------------------------------------------

    //Snapshot queue (to makes sure sync packages doesnt friendly fire)

    private struct SnapshotPackage
    {
        public SessionSnapshotData snapshot;
        public ResolveData resolve;
        public SecretData secret;
        public DecisionRequestData decision;
        public int token;
    }
    private Queue<SnapshotPackage> snapshotQueue = new Queue<SnapshotPackage>();
    private SnapshotPackage? latestNonResolvePackage = null;
    public bool HasPendingSnapshots => snapshotQueue.Count > 0 || latestNonResolvePackage.HasValue;
    public void OnSnapshotReceived(SessionSnapshotData snapshot, ResolveData resolve, SecretData secret, DecisionRequestData decision, int token)
    {
        var pkg = new SnapshotPackage
        {
            snapshot = snapshot,
            resolve = resolve,
            secret = secret,
            decision = decision,
            token = token
        };

        if (resolve.HasResolve)
        {
            snapshotQueue.Enqueue(pkg);
            latestNonResolvePackage = null;
        }
        else
            latestNonResolvePackage = pkg;

        initPackageReceived = true;
    }

    IEnumerator SyncReceiverLoop()
    {
        while (true)
        {
            if (session.SyncState == SyncStateValue.Idle || session.SyncState == SyncStateValue.Uninitialized)
            {
                SnapshotPackage? pkg = null;

                if (snapshotQueue.Count > 0)
                    pkg = snapshotQueue.Dequeue();
                else if (latestNonResolvePackage.HasValue)
                {
                    pkg = latestNonResolvePackage.Value;
                    latestNonResolvePackage = null;
                }

                if (pkg.HasValue) // only process if token is newer than current session token
                    yield return session.ApplySnapshot(pkg.Value.snapshot, pkg.Value.resolve, pkg.Value.secret, pkg.Value.decision, pkg.Value.token);
            }

            yield return null;
        }
    }

    // Server answers RequestInitialState with this while formation prep runs (repeats every ~1s)
    public bool InPrep => prep != null && prep.IsActive;
    public FormationPrepManager Prep => prep;

    public void OnPrepInfo(string mapId, int teamId, float secondsLeft, bool otherReady, LineupData lineup)
    {
        if (prep == null || teamId < 0) return;
        if (prep.IsActive) prep.SyncTimer(secondsLeft, otherReady);
        else prep.Begin(mapId, teamId, secondsLeft, lineup);
    }

    public void OnPrepEnded()
    {
        if (prep == null || !prep.IsActive) return;
        prep.End();
        startingBattle = true;
        UISceneTransition.Cover("Starting the battle");
    }

    private bool startingBattle;

    /// <summary>The first board of the battle is on the screen.</summary>
    public void OnBoardReady()
    {
        if (!startingBattle) return;
        startingBattle = false;
        UISceneTransition.Drop();
    }

    public void OnUnitSpawned(UnitData unitData)
    {
        // Ignored — ClientSpawner handles unit sync via token system
    }

    public void OnStoryMatchEnded(bool playerWon, string failReason, int instantsUsed, int unitsLost)
    {
        Debug.Log($"[ClientController] Story match ended — playerWon={playerWon}, reason='{failReason}', instants={instantsUsed}, lost={unitsLost}");
        OnStoryMatchEndedEvent?.Invoke(playerWon, failReason, instantsUsed, unitsLost);
    }

}