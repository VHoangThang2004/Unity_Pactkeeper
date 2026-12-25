using UnityEngine;
using Unity.Netcode;

public class SyncedBridge : NetworkBehaviour
{
    private ISyncedBridgeServer server;
    private ISyncedBridgeClient client;

    public void RegisterServer(ISyncedBridgeServer serverInstance) => server = serverInstance;
    public void RegisterClient(ISyncedBridgeClient clientInstance) => client = clientInstance;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
            {
                if (mb is ISyncedBridgeServer s)
                {
                    RegisterServer(s);
                    s.OnBridgeReady(this);
                    break;
                }
            }
        }
        else
        {
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
            {
                if (mb is ISyncedBridgeClient c)
                {
                    RegisterClient(c);
                    c.OnBridgeReady(this);
                    break;
                }
            }
        }
    }

    // -------------------------------------------------------
    // CLIENT -> SERVER
    // -------------------------------------------------------

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestInitialStateServerRpc(RpcParams rpcParams = default)
    {
        server?.HandleAllInitialStateRequest(rpcParams.Receive.SenderClientId);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SendDecisionServerRpc(int unitId, Vector3Int target, DecisionType decisionType, int skillCardId, int clientToken, RpcParams rpcParams = default)
    {
        server?.HandleDecision(rpcParams.Receive.SenderClientId, unitId, target, decisionType, skillCardId, clientToken);
    }

    // Client finished applying (and animating) every snapshot up to `token`
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void VisualsDoneServerRpc(int token, RpcParams rpcParams = default)
    {
        server?.HandleVisualsDone(rpcParams.Receive.SenderClientId, token);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void AdvanceTutorialPhaseServerRpc(int newSceneId, bool forceCleanReset = false)
    {
        server?.HandleAdvanceTutorialPhase(newSceneId, forceCleanReset);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SubmitPrepServerRpc(int[] uIds, int[] spawnIndices, bool ready, RpcParams rpcParams = default)
    {
        server?.HandlePrepSubmit(rpcParams.Receive.SenderClientId, uIds, spawnIndices, ready);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestForfeitServerRpc(RpcParams rpcParams = default)
    {
        server?.HandleForfeit(rpcParams.Receive.SenderClientId);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void CompleteTutorialStageServerRpc(RpcParams rpcParams = default)
    {
        server?.HandleCompleteTutorialStage(rpcParams.Receive.SenderClientId);
    }

    // -------------------------------------------------------
    // SERVER -> ALL CLIENTS
    // -------------------------------------------------------

    [ClientRpc]
    public void PrepInfoClientRpc(string mapId, int teamId, float secondsLeft, bool otherReady, LineupData lineup, ClientRpcParams clientRpcParams = default)
    {
        client?.OnPrepInfo(mapId, teamId, secondsLeft, otherReady, lineup);
    }

    [ClientRpc]
    public void PrepEndedClientRpc()
    {
        client?.OnPrepEnded();
    }

    [ClientRpc]
    public void SpawnUnitClientRpc(UnitData unitData, ClientRpcParams clientRpcParams = default)
    {
        client?.OnUnitSpawned(unitData);
    }

    [ClientRpc]
    public void SendSnapshotToClientRpc(SessionSnapshotData before, ResolveData resolve, SecretData secret, DecisionRequestData decision, int token, ClientRpcParams clientRpcParams = default)
    {
        client?.OnSnapshotReceived(before, resolve, secret, decision, token);
    }

    [ClientRpc]
    public void StoryMatchEndedClientRpc(bool playerWon, string failReason, int instantsUsed, int unitsLost)
    {
        client?.OnStoryMatchEnded(playerWon, failReason, instantsUsed, unitsLost);
    }
}
