using System.Collections;
using UnityEngine;

/// <summary>The Physician's heal: green ribbons wind up around the ally (HealRibbons), the health lands on the cast's Hit marker.</summary>
[CreateAssetMenu(fileName = "NormalHealEffectVisual", menuName = "SRPG/Effects/Client/NormalHeal")]
public class NormalHealEffectVisual : ClientActiveEffectBase
{
    public AudioClip healSfx;
    public override InstantType InstantType => InstantType.HalfInstant;
    public override string GetDescription(UnitData unit,ClientEffectRegistry effectRegistry)
    {
        // UnitData unit = session.GetUnitDataById(unitId);
        return " Recover " + baseValue + " HP to selected ally target.";
    }

    public override IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session)
    {
        ClientUnit caster = scene.GetSceneUnitById(result.SourceUnitId);
        if (caster == null) yield break;
        if (result.TargetCells == null || result.TargetCells.Count == 0)
            yield break;

        UnitData targetData = session.GetUnitDataAt(result.TargetCells[0]);
        ClientUnit target = targetData != null ? scene.GetSceneUnitById(targetData.Id) : null;
        Vector3 targetPos = scene.movableTilemap.GetCellCenterWorld(result.TargetCells[0]);
        yield return scene.cameraController.GlideTo((caster.transform.position + targetPos) / 2f);

        // The server only heals allies; on an enemy or an empty tile only the cast plays
        bool heals = target != null && session.IsMyUnit(targetData.Id) == session.IsMyUnit(result.SourceUnitId);

        caster.isResolvingAnimation = true;
        caster.FaceToward(targetPos);
        if (heals) session.StartCoroutine(HealRibbons.Play(targetPos, scene.GetAllSceneUnits(), caster));
        yield return caster.PlayToHit("Cast", lastHit =>
        {
            if (!lastHit) return;
            session.LandImpact(result);
            if (!heals) return;
            target.Flash(HealRibbons.Glow, 0.5f);
            if (AudioManager.Instance != null && healSfx != null)
                AudioManager.Instance.PlaySFX(healSfx);
        });
        yield return new WaitForSeconds(UnitAnimationSpeed.Duration(heals ? HealRibbons.MainPart : 0.3f)); // the last crosses float off meanwhile
        yield return caster.WaitSettled(0.5f);
        caster.isResolvingAnimation = false;
    }
}
