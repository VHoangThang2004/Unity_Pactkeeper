using System.Collections;
using UnityEngine;

/// <summary>
/// Triage!: while the Physician casts, a clock of light winds back behind the ally (TriageClock). On the cast's Hit marker
/// it reaches zero: the steps change hands, "-N" floats off the ally and it is ready.
/// Subclass of ApplyBuffEffectVisual so the existing asset keeps its fields (instant type, description).
/// </summary>
[CreateAssetMenu(fileName = "TriageEffectVisual", menuName = "SRPG/Effects/Client/Triage")]
public class TriageEffectVisual : ApplyBuffEffectVisual
{
    [Header("Triage")]
    [SerializeField] private AudioClip hitSfx;
    [SerializeField] private Color allyGlow = new Color(1f, 0.96f, 0.78f);

    public override IEnumerator Replay(ResolveResult result, ClientScene scene, ClientMatchSession session)
    {
        ClientUnit caster = scene.GetSceneUnitById(result.SourceUnitId);
        if (caster == null) yield break;

        bool aimed = result.TargetCells != null && result.TargetCells.Count > 0;
        UnitData allyData = aimed ? session.GetUnitDataAt(result.TargetCells[0]) : null;
        ClientUnit ally = allyData != null ? scene.GetSceneUnitById(allyData.Id) : null;
        Vector3 aim = aimed ? scene.movableTilemap.GetCellCenterWorld(result.TargetCells[0]) : caster.transform.position;

        // The server only moves steps between allies; anything else fizzles, so only the cast plays
        int steps = allyData != null && session.IsMyUnit(allyData.Id) == session.IsMyUnit(result.SourceUnitId) ? allyData.CurrentStep : 0;

        yield return scene.cameraController.GlideTo((caster.transform.position + aim) / 2f); // one view of both units

        caster.isResolvingAnimation = true;
        caster.FaceToward(aim);

        Coroutine clock = steps > 0 ? session.StartCoroutine(TriageClock.Play(aim, steps, caster, scene.GetAllSceneUnits())) : null;
        yield return caster.PlayToHit("Cast", lastHit =>
        {
            if (!lastHit) return;
            session.LandImpact(result);
            if (steps <= 0 || ally == null) return;
            ally.PopSteps(-steps);
            ally.Flash(allyGlow, 0.4f);
            if (AudioManager.Instance != null && hitSfx != null) AudioManager.Instance.PlaySFX(hitSfx);
        });
        if (clock != null)
        {
            yield return new WaitForSeconds(UnitAnimationSpeed.Duration(0.5f)); // once its light has faded
            if (ally != null) ally.HopIfReady();
            yield return clock;
        }
        yield return caster.WaitSettled(1f);
        caster.isResolvingAnimation = false;
    }
}
