using System.Collections;
using UnityEngine;

[CreateAssetMenu(fileName = "NormalHealEffectVisual", menuName = "SRPG/Effects/Client/NormalHeal")]
public class NormalHealEffectVisual : ClientActiveEffectBase
{
    public AudioClip healSfx;
    [Tooltip("When the charging swirl starts on the caster, after its cast begins (seconds at 1x). It lasts about 0.5")]
    [SerializeField] private float chargeDelay = 0.95f;
    [Tooltip("Longest wait after the heal VFX for the rest of the caster's clip (seconds at 1x)")]
    [SerializeField] private float postHitHold = 0.5f;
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
        Vector3 casterPos = caster.transform.position;
        Vector3 targetPos = scene.movableTilemap.GetCellCenterWorld(result.TargetCells[0]);
        yield return scene.cameraController.GlideTo((casterPos + targetPos) / 2f);

        caster.isResolvingAnimation = true;
        caster.FaceToward(targetPos);

        bool released = false;
        Coroutine healVfx = null;
        if (scene.vfx != null) scene.vfx.StartCoroutine(Charge());
        yield return caster.PlayToHit("Cast", lastHit =>
        {
            if (!lastHit) return;
            released = true;
            if (AudioManager.Instance != null && healSfx != null)
                AudioManager.Instance.PlaySFX(healSfx);
            session.LandImpact(result);
            if (target != null && scene.vfx != null)
                healVfx = scene.vfx.StartCoroutine(scene.vfx.Play("BeingHealedVFX", targetPos, scale: target.transform.lossyScale.y));
        });
        if (healVfx != null) yield return healVfx;
        yield return caster.WaitSettled(postHitHold);
        caster.isResolvingAnimation = false;

        IEnumerator Charge()
        {
            yield return new WaitForSeconds(UnitAnimationSpeed.Duration(chargeDelay));
            if (!released) yield return scene.vfx.Play("SpellSourceVFX", casterPos, scale: caster.transform.lossyScale.y);
        }
    }
}
