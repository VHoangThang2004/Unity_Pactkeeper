using System.Collections;
using UnityEngine;

/// <summary>
/// Push!: the caster swings its weapon from its own tile and the target flies back on the last Hit marker.
/// When the tile behind is taken, the target only bumps against it and bounces back.
/// </summary>
[CreateAssetMenu(fileName = "PushEffectVisual", menuName = "SRPG/Effects/Client/PushEffect")]
public class PushEffectVisual : ClientActiveEffectBase
{
    [Header("Audio")]
    [SerializeField] private AudioClip pushSfx;

    [Header("Impact (seconds at 1x, a tile is 1)")]
    [SerializeField] private float flyTime = 0.3f;
    [SerializeField] private float blockedBump = 0.3f;
    [SerializeField] private float impactShake = 0.1f;
    [SerializeField] private float lunge = 0.25f;
    [Tooltip("Longest wait after the shove for the rest of the caster's clip. Longer clips finish while the battle moves on")]
    [SerializeField] private float postHitHold = 0.75f;

    public override InstantType InstantType => InstantType.Instant;
    public override string GetDescription(UnitData unit,ClientEffectRegistry effectRegistry)
    {
        return " Push the selected enemy target.";
    }

    public override IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session)
    {
        if (result.TargetCells == null || result.TargetCells.Count == 0) yield break;

        UnitData targetData = session.GetUnitDataAt(result.TargetCells[0]);
        if (targetData == null) yield break;
        UnitData postTargetData = result.Partial.Units.Find(u => u.Id == targetData.Id);
        ClientUnit caster = scene.GetSceneUnitById(result.SourceUnitId);
        ClientUnit target = scene.GetSceneUnitById(targetData.Id);
        if (postTargetData == null || caster == null || target == null) yield break;

        Vector3 start = target.transform.position;
        Vector3 end = scene.movableTilemap.GetCellCenterWorld(postTargetData.CurrentCell);
        Vector3 toTarget = start - caster.transform.position;
        Vector3 direction = toTarget.normalized;
        yield return scene.cameraController.GlideTo((caster.transform.position + start) / 2f);

        caster.isResolvingAnimation = true;
        target.isResolvingAnimation = true;
        caster.FaceToward(start);
        target.SetInFront(false); // it may still be finishing a long swing of its own: the weapon must pass over it

        Coroutine flight = null;
        float reach = lunge + (toTarget.magnitude - 1f) * 0.5f; // a diagonal target is further away
        yield return caster.PlayToHit(caster.AttackStateToward(start), lastHit =>
        {
            if (!lastHit) return;
            if (AudioManager.Instance != null && pushSfx != null)
                AudioManager.Instance.PlaySFX(pushSfx);
            scene.cameraController.Shake(0.15f, impactShake);
            if (scene.vfx != null)
                scene.vfx.PlayHit(start, direction, damage: 0, killed: false);
            session.LandImpact(result);
            flight = session.StartCoroutine(Fly());
        }, direction * reach);
        yield return flight;
        yield return caster.WaitSettled(postHitHold);
        caster.isResolvingAnimation = false;

        IEnumerator Fly()
        {
            bool blocked = (end - start).sqrMagnitude < 0.01f;
            target.SetBarsMoving(true);
            for (float t = 0f; t < 1f; t += Time.deltaTime / UnitAnimationSpeed.Duration(flyTime))
            {
                target.transform.position = blocked
                    ? start + direction * (blockedBump * Mathf.Sin(Mathf.Sqrt(t) * Mathf.PI)) // out fast, back slower
                    : Vector3.Lerp(start, end, 1f - (1f - t) * (1f - t) * (1f - t));          // thrown: fast, then slides to a stop
                yield return null;
            }
            target.transform.position = end;
            target.SetBarsMoving(false);
            target.isResolvingAnimation = false;
        }
    }
}
