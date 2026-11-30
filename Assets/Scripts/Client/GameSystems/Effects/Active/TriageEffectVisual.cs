using System.Collections;
using UnityEngine;

/// <summary>
/// Triage!: thunder strikes the caster (charging up), then strikes the ally — who is jolted back into the
/// ready queue, so the second strike is the bigger one and the eye ends on that unit.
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
    [SerializeField] private float beatBetweenStrikes = 0.15f;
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

        // 1) Caster charges up
        yield return Strike(scene, caster, casterFlash, 0.45f, shakeTime: 0.2f, shakeMag: 0.08f);

        if (target == null || target == caster) yield break;
        yield return new WaitForSeconds(UnitAnimationSpeed.Duration(beatBetweenStrikes));

        // 2) The ally is jolted awake — bigger hit
        yield return Strike(scene, target, targetFlash, 0.7f, shakeTime: 0.3f, shakeMag: 0.16f);
    }

    IEnumerator Strike(ClientScene scene, ClientUnit unit, Color flash, float flashTime, float shakeTime, float shakeMag)
    {
        Vector3 pos = unit.transform.position;
        yield return scene.cameraController.GlideTo(pos);

        if (AudioManager.Instance != null && thunderSfx != null)
            AudioManager.Instance.PlaySFX(thunderSfx);
        unit.Flash(flash, flashTime);
        scene.cameraController.Shake(shakeTime, shakeMag);

        if (scene.vfx != null)
            yield return scene.vfx.Play(strikeVfxState, pos + (Vector3)boltOffset, scale: boltScale, tint: flash); // bolt shares the unit's flash colour
        else
            yield return new WaitForSeconds(UnitAnimationSpeed.Duration(flashTime));
    }
}
