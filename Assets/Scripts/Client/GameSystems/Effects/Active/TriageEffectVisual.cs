using System.Collections;
using UnityEngine;

/// <summary>
/// Triage!: thunder strikes the caster as its cast begins (charging up), then strikes the ally on the cast's Hit marker —
/// who is jolted back into the ready queue, so the second strike is the bigger one and the eye ends on that unit.
/// Subclass of ApplyBuffEffectVisual so the existing asset keeps its fields (instant type, description).
/// </summary>
[CreateAssetMenu(fileName = "TriageEffectVisual", menuName = "SRPG/Effects/Client/Triage")]
public class TriageEffectVisual : ApplyBuffEffectVisual
{
    [Header("Triage VFX")]
    [SerializeField] private string strikeVfxState = "LightningVFX";
    [SerializeField] private AudioClip thunderSfx;
    [SerializeField] private Color casterFlash = new Color(0.55f, 0.85f, 1f); // electric blue
    [SerializeField] private Color targetFlash = new Color(1f, 0.85f, 0.3f);  // gold: "you're ready"
    [Tooltip("Bolt size vs the default VFX (default VFX is ~3.2 tiles tall). 0.5 ≈ 1.6 tiles.")]
    [SerializeField] private float boltScale = 0.5f;
    [Tooltip("Shift from the unit's tile centre, so the bolt's tip lands on the unit (units' feet sit at y = -0.4).")]
    [SerializeField] private Vector2 boltOffset = new Vector2(0f, 0.3f);

    public override IEnumerator Replay(ResolveResult result, ClientScene scene, ClientMatchSession session)
    {
        ClientUnit caster = scene.GetSceneUnitById(result.SourceUnitId);
        if (caster == null) yield break;

        ClientUnit target = null;
        if (result.TargetCells != null && result.TargetCells.Count > 0)
        {
            UnitData targetData = session.GetUnitDataAt(result.TargetCells[0]);
            if (targetData != null) target = scene.GetSceneUnitById(targetData.Id);
        }

        // One view of both units, so the camera never has to move between the strikes
        Vector3 aim = result.TargetCells != null && result.TargetCells.Count > 0
            ? scene.movableTilemap.GetCellCenterWorld(result.TargetCells[0])
            : caster.transform.position;
        yield return scene.cameraController.GlideTo((caster.transform.position + aim) / 2f);

        caster.isResolvingAnimation = true;
        caster.FaceToward(aim);

        // 1) Caster charges up
        session.StartCoroutine(Strike(scene, caster, casterFlash, 0.45f, shakeTime: 0.2f, shakeMag: 0.08f));

        // 2) The ally is jolted awake — bigger hit. The steps change hands at the same moment
        Coroutine strike = null;
        yield return caster.PlayToHit("Cast", lastHit =>
        {
            if (!lastHit) return;
            session.LandImpact(result);
            if (target != null && target != caster)
                strike = session.StartCoroutine(Strike(scene, target, targetFlash, 0.7f, shakeTime: 0.3f, shakeMag: 0.16f));
        });
        if (strike != null) yield return strike;
        yield return caster.WaitSettled(1f);
        caster.isResolvingAnimation = false;
    }

    IEnumerator Strike(ClientScene scene, ClientUnit unit, Color flash, float flashTime, float shakeTime, float shakeMag)
    {
        if (AudioManager.Instance != null && thunderSfx != null)
            AudioManager.Instance.PlaySFX(thunderSfx);
        unit.Flash(flash, flashTime);
        scene.cameraController.Shake(shakeTime, shakeMag);

        if (scene.vfx != null)
            yield return scene.vfx.Play(strikeVfxState, unit.transform.position + (Vector3)boltOffset, scale: boltScale, tint: flash); // bolt shares the unit's flash colour
        else
            yield return new WaitForSeconds(UnitAnimationSpeed.Duration(flashTime));
    }
}
