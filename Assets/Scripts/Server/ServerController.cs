using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

public class ServerController : MonoBehaviour, ISyncedBridgeServer
{
    [Header("Bridge")]
    [SerializeField] private SyncedBridge bridgePrefab;
    public SyncedBridge bridge;
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] ServerMatchSession session;
    [SerializeField] ServerSpawnManager spawnManager;
    [SerializeField] ServerTimelineManager timeline;
    [SerializeField] private ServerAIController aiController; // story mode only — leave null in PvP scenes


    private ServerBackendClient backendClient;
    private int trialErrorCount = 0;
    private int totalErrorCount = 0;

    // -------------------------------------------------------
    // Session Guard
    // -------------------------------------------------------

    IEnumerator SessionGuard()
    {
        while (true)
        {
            if (trialErrorCount > 10 || totalErrorCount > 50)
            {
                yield return StartCoroutine(Shutdown("too many errors"));
                yield break;
            }
            yield return new WaitForSeconds(60f);
            trialErrorCount = 0;
        }
    }
    // Cancels the match. Never quits: the backend stops this process once the report lands (or as an orphan / at the limit).
    IEnumerator Shutdown(string reason)
    {
        Debug.LogError($"[ServerController] Ending match: {reason} " +
                       $"(trialErrors={trialErrorCount} totalErrors={totalErrorCount})");
        backendClient.EndMatch(reason);
        yield break;
    }




    void IncrementErrors()
    {
        trialErrorCount++;
        totalErrorCount++;
    }

    // -------------------------------------------------------
    // Init
    // -------------------------------------------------------

    void Start()
    {
        if (!NetworkManager.Singleton.IsServer)
            return;

        var bridge = Instantiate(bridgePrefab);
        bridge.NetworkObject.Spawn();

        Debug.Log("[Server] SyncedBridge spawned");
    }

    public void OnBridgeReady(SyncedBridge bridge)
    {
        this.bridge = bridge;
        Debug.Log("[ServerController] Bridge registered.");
        StartSequence();
    }
    private void StartSequence()
    {
        backendClient = FindAnyObjectByType<ServerBackendClient>();
        if (backendClient == null)
            Debug.LogError("[ServerController] ServerBackendClient not found!");

        StartCoroutine(SessionGuard());
        StartCoroutine(InitSequence());
    }
    private int clientsReceivedInit = 0;


    private bool serverReady = false;

    IEnumerator InitSequence()
    {

        // 0. Wait for backend client to finish fetching
        var bc = FindAnyObjectByType<ServerBackendClient>();
        if (bc != null)
            yield return new WaitUntil(() => bc.IsReady);

        // 0b. Formation prep — players edit formation/equipment/spawn positions before anything spawns
        if (session.IsLoadoutConfigurable())
            yield return StartCoroutine(PrepPhase());

        // 1. Init session
        while (!session.Init())
        {
            Debug.LogError("[ServerController] MatchSession failed, retrying...");
            IncrementErrors();
            yield return new WaitForSeconds(1f);
        }

        // 2. Spawn all units
        while (!spawnManager.spawnAll())
        {
            Debug.LogError("[ServerController] SpawnManager failed, retrying...");
            IncrementErrors();
            yield return new WaitForSeconds(1f);
        }

        // 3. Init timeline — sets up records, inits skill library, transitions to Flowing
        timeline.InitTimeline(bridge);

        // 4. Recalculate all units — applies passive buffs onto stats
        UnitRecalculator.RecalculateAll(session);

        // 5. Build full pack — snapshot captures fully buffed unit states
        timeline.PackFinal();

        Debug.Log("[ServerController] Ready — waiting for clients to request init.");

        // 6. Wait for all clients to request init
        // Waiting is not an error (slow loaders used to trip SessionGuard after ~10s) — explicit timeout instead
        serverReady = true;
        const float clientInitTimeout = 60f;
        float waitStart = Time.time;
        while (clientsReceivedInit < session.matchConfig.requiredClients)
        {
            if (Time.time - waitStart > clientInitTimeout)
            {
                yield return StartCoroutine(Shutdown(
                    $"only {clientsReceivedInit}/{session.matchConfig.requiredClients} clients initialized within {clientInitTimeout}s"));
                yield break;
            }
            yield return new WaitForSeconds(1f);
        }

        // 7. Grace period — let clients finish their own init
        Debug.Log($"[ServerController] All clients initialized — grace period {session.matchConfig.postInitGracePeriod}s.");
        yield return new WaitForSeconds(session.matchConfig.postInitGracePeriod);

        // 8. Start timeline loop
        Debug.Log("[ServerController] Starting timeline.");
        timeline.RunTimeline();

        // 9. Start AI controller — story mode only
        if (backendClient.Mode == "story" && aiController != null)
        {
            aiController.StartAI();
            Debug.Log("[ServerController] AI controller started.");
        }
    }

    // -------------------------------------------------------
    // Formation Prep
    // -------------------------------------------------------

    private bool inPrep = false;
    private float prepDeadline;
    private readonly HashSet<int> readyTeams = new();

    IEnumerator PrepPhase()
    {
        // No IncrementErrors while waiting — players may take a while to load in
        int humanTeams = session.matchConfig.requiredClients;
        yield return new WaitUntil(() =>
            NetworkManager.Singleton.ConnectedClientsIds.Count(id => id != NetworkManager.Singleton.LocalClientId) >= humanTeams);

        bool lineup = session.LineupEncounter() != null; // story: lent units, and as much time as the player wants
        prepDeadline = lineup ? float.PositiveInfinity : Time.time + session.matchConfig.prepDuration;
        inPrep = true;
        Debug.Log($"[ServerController] PrepPhase start — {(lineup ? "no time limit" : session.matchConfig.prepDuration + "s")}.");

        float alone = 0f;
        while (readyTeams.Count < humanTeams && Time.time < prepDeadline)
        {
            alone = NetworkManager.Singleton.ConnectedClientsIds.Any(id => id != NetworkManager.Singleton.LocalClientId) ? 0f : alone + Time.deltaTime;
            if (lineup && alone > 60f) // without a time limit nothing else would end this match
            {
                yield return StartCoroutine(Shutdown("the player left during setup"));
                yield return new WaitWhile(() => true);
            }
            yield return null;
        }

        inPrep = false;
        Debug.Log($"[ServerController] PrepPhase end — ready={readyTeams.Count}/{humanTeams} timeout={Time.time >= prepDeadline}");
        bridge.PrepEndedClientRpc();
        if (lineup) yield break; // nothing was saved

        // Let in-flight formation/equipment saves land, then pull the edited loadouts
        yield return new WaitForSeconds(2f);
        yield return StartCoroutine(backendClient.FetchLoadouts());
        Debug.Log("[ServerController] Loadouts re-fetched after prep.");
    }

    public void HandlePrepSubmit(ulong clientId, int[] uIds, int[] spawnIndices, bool ready)
    {
        if (!inPrep) return;
        int teamId = session.TeamIdForPlayer(MatchIdentityRegistry.GetPlayerId(clientId));
        if (teamId < 0) return;

        session.SetPlacement(teamId, uIds, spawnIndices);
        if (ready && session.PrepPlacements[teamId].Count > 0) readyTeams.Add(teamId);
        else readyTeams.Remove(teamId); // the player took it back while time is left
        Debug.Log($"[ServerController] Prep submit team={teamId} units={uIds.Length} ready={ready}");
    }

    public void HandleAllInitialStateRequest(ulong clientId)
    {
        if (inPrep)
        {
            int teamId = session.TeamIdForPlayer(MatchIdentityRegistry.GetPlayerId(clientId));
            bridge.PrepInfoClientRpc(session.ResolveMapId(), teamId, prepDeadline - Time.time,
                readyTeams.Any(t => t != teamId), session.LineupInfo(),
                new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { clientId } } });
            return;
        }
        if (!serverReady) return; // ignore request if not ready
        if (clientId == NetworkManager.Singleton.LocalClientId) return;

        session.RebindPlayerClientIfNeeded(clientId);
        timeline.SendSnapshotToClient(clientId);
        clientsReceivedInit++;

        Debug.Log($"[ServerController] Client {clientId} received init ({clientsReceivedInit}/{session.matchConfig.requiredClients})");
    }
    public void HandleDecision(ulong clientId, int unitId, Vector3Int target, DecisionType decisionType, int skillCardId, int clientToken)
    {
        timeline.HandleDecision(clientId, unitId, target, decisionType, skillCardId, clientToken);
    }

    public void HandleVisualsDone(ulong clientId, int token) => timeline.HandleVisualsDone(clientId, token);

    public void HandleAdvanceTutorialPhase(int newSceneId, bool forceCleanReset = false)
    {
        if (backendClient != null && newSceneId > 0)
            backendClient.SceneId = newSceneId;

        if (!session.AdvanceTutorialPhase(newSceneId, spawnManager, forceCleanReset))
            return;

        UnitRecalculator.RecalculateAll(session);
        timeline.RestartTimelineForTutorialPhase();
    }

    public void HandleForfeit(ulong clientId)
    {
        Debug.Log($"[ServerController] Forfeit requested by clientId={clientId}");
        if (inPrep && session.LineupEncounter() != null) // no battle to lose yet
        {
            bridge.StoryMatchEndedClientRpc(false, "You left before the battle.", 0, 0);
            backendClient.EndMatch("left during setup");
            return;
        }
        timeline?.ForfeitMatch(clientId);
    }

    public void HandleCompleteTutorialStage(ulong clientId)
    {
        Debug.Log($"[ServerController] Tutorial stage completion requested by clientId={clientId}");
        timeline?.CompleteTutorialStage(clientId);
    }
}
