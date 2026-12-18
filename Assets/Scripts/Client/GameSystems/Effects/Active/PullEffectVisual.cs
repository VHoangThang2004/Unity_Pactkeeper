using System.Collections;
using UnityEngine;

[CreateAssetMenu(fileName = "PullEffectVisual", menuName = "SRPG/Effects/Client/PullEffect")]
public class PullEffectVisual : ClientActiveEffectBase
{
    [Header("Audio")]
    [SerializeField] private AudioClip pullSfx;

    public override InstantType InstantType => InstantType.Instant;
    public override string GetDescription(UnitData unit,ClientEffectRegistry effectRegistry)
    {
        return " Pull the selected enemy target.";
    }

    public override IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session)
    {
        if (result.TargetCells == null || result.TargetCells.Count == 0) yield break;

        UnitData sourceUnit = session.GetUnitDataById(result.SourceUnitId);
        UnitData targetUnit = session.GetUnitDataAt(result.TargetCells[0]);
        if (sourceUnit == null || targetUnit == null) yield break;

        UnitData postTargetData = result.Partial.Units.Find(u => u.Id == targetUnit.Id);
        if (postTargetData == null) yield break;

        ClientUnit sourceSceneUnit = scene.GetSceneUnitById(result.SourceUnitId);
        ClientUnit targetSceneUnit = scene.GetSceneUnitById(targetUnit.Id);
        if (sourceSceneUnit == null || targetSceneUnit == null) yield break;

        Vector3 targetStartPos = targetSceneUnit.transform.position;
        yield return scene.cameraController.GlideTo((sourceSceneUnit.transform.position + targetStartPos) / 2f);

        // The vine is thrown on the cast's Hit marker
        sourceSceneUnit.isResolvingAnimation = true;
        sourceSceneUnit.FaceToward(targetStartPos);
        yield return sourceSceneUnit.PlayToHit("Cast", _ => { });

        if (AudioManager.Instance != null && pullSfx != null)
            AudioManager.Instance.PlaySFX(pullSfx);
        targetSceneUnit.isResolvingAnimation = true;
        targetSceneUnit.SetBarsMoving(true);
        yield return VinePull.Play(sourceSceneUnit, targetSceneUnit, scene.movableTilemap.GetCellCenterWorld(postTargetData.CurrentCell));
        targetSceneUnit.SetBarsMoving(false);
        targetSceneUnit.isResolvingAnimation = false;

        yield return sourceSceneUnit.WaitSettled(1f);
        sourceSceneUnit.isResolvingAnimation = false;
    }
}
