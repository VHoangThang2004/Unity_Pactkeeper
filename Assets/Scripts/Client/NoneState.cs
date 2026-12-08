using UnityEngine;
using System.Collections;

public class NoneState : IInteractionState
{
    private readonly ClientMatchSession session;
    private readonly ClientScene scene;
    private readonly InteractionStateMachine sm;

    public NoneState(ClientMatchSession session, ClientScene scene, InteractionStateMachine sm)
    {
        this.session = session;
        this.scene = scene;
        this.sm = sm;
    }

    public void OnEnter(int? unitId = null, int? skillId = null)
    {
        session.selectedUnitId = -1;
        session.currentSkillId = -1;
        session.currentPreviewCell = default;
        session.ClearPatternData();

        scene.visualController.UpdateVisualOnStateChange();
        Debug.Log("[State] → None");
    }

    public void OnExit() { }

    public void OnTileClick(Vector3Int cell)
    {
        UnitData unit = session.GetUnitDataAt(cell);
        Debug.Log($"Nonstate: detected click on {cell}, unit at this tile is {unit}");
        if (unit != null)
            sm.GoToUnitSelected(unit.Id);
    }

    public void OnTileHover(Vector3Int cell) { }

    public void OnDecision()
    {
        Debug.LogWarning("[NoneState] OnDecision called — nothing to decide.");
    }

    public void Cancel()
    {
        Debug.LogWarning("[NoneState] Cancel called — already in none state.");
    }

    public void ApplyWait()
    {
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.WaitTurn);
        scene.clientInteractionSystem.decisionSpamRoutine = session.StartCoroutine(SpamDecision());
    }
    private IEnumerator SpamDecision()
    {
        const float timeout = 2.5f;
        const float interval = 1f; // server latches early decisions; this is only a slow fallback (TCP/WebSocket)

        float elapsed = 0f;

        while (elapsed < timeout)
        {
            scene.controller.bridge.SendDecisionServerRpc(-1, default, DecisionType.Wait, -1, session.CurrentToken);
            yield return new WaitForSeconds(interval);
            elapsed += interval;
        }
    }
}