using System.Collections;
using UnityEngine;

[CreateAssetMenu(fileName = "Effect_Move_Visual", menuName = "SRPG/Effects/Client/Move")]
public class MoveEffectVisual : ClientActiveEffectBase
{
    public AudioClip moveSfx;
    public override InstantType InstantType => InstantType.Instant;
    public override string GetDescription(UnitData unit, ClientEffectRegistry effectRegistry)
    {
        return " Move to the selected empty cell.";
    }
    public override IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session)
    {
        ClientUnit sceneUnit = scene.GetSceneUnitById(result.SourceUnitId);
        if (sceneUnit == null) yield break;

        if (result.TargetCells == null || result.TargetCells.Count == 0)
        {
            sceneUnit.SyncPositionToCurrentSession();
            yield break;
        }
        
        Vector3 sourcePos = scene.movableTilemap.GetCellCenterWorld(result.SourceCell);
        Vector3 targetPos = scene.movableTilemap.GetCellCenterWorld(result.TargetCells[0]);
        Vector3 midPoint = (sourcePos + targetPos) / 2f;
        yield return scene.cameraController.GlideTo(midPoint);

        UnitData unitData = session.GetUnitDataById(sceneUnit.unitId);
        Vector3Int targetCell = result.TargetCells[0];

        if (AudioManager.Instance != null && moveSfx != null)
        {
            AudioManager.Instance.PlaySFX(moveSfx);
        }

        yield return sceneUnit.WalkTo(targetPos, resolveDuration);
        unitData.CurrentCell = targetCell;
    }
}