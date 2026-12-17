using System.Collections;
using UnityEngine;

[CreateAssetMenu(fileName = "NormalAttackEffectVisual", menuName = "SRPG/Effects/Client/NormalAttack")]
public class NormalAttackEffectVisual : ClientActiveEffectBase
{
    private const float Tile = 1f;         // world units
    private const float StepInTime = 0.3f; // seconds at 1x

    public AudioClip hitSfx;
    [Header("Impact")]
    [SerializeField] private Color hitFlash = new Color(1f, 0.35f, 0.35f);
    [SerializeField] private float impactShake = 0.07f;
    [Tooltip("Longest wait after the hit for the rest of the attacker's clip (seconds at 1x). Longer clips finish while the battle moves on.")]
    [SerializeField] private float postHitHold = 1f;
    [Tooltip("How far the attacker's body lunges at the target on the hit (a tile is 1)")]
    [SerializeField] private float lunge = 0.25f;
    [Tooltip("Up/down attacks swing across both units' bars: see-through this much until the hit (1 = don't fade)")]
    [Range(0f, 1f)]
    [SerializeField] private float barsAlpha = 0.7f;
    public override InstantType InstantType => InstantType.NonInstant;
    public override string GetDescription(UnitData unit,ClientEffectRegistry effectRegistry)
    {
        return " Deal " + Mathf.RoundToInt(baseValue * unit.DamageMultiplier / 100) + " damage to selected target.";
    }

    public override IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session)
    {
        ClientUnit attacker = scene.GetSceneUnitById(result.SourceUnitId);
        if (attacker == null) yield break;
        yield return scene.cameraController.GlideTo(attacker.transform.position);

        if (result.TargetCells == null || result.TargetCells.Count == 0)
            yield break;

        UnitData targetData = session.GetUnitDataAt(result.TargetCells[0]);
        ClientUnit target = targetData != null ? scene.GetSceneUnitById(targetData.Id) : null; // null = swings at an empty cell
        int hpBefore = targetData?.CurrentHP ?? 0;

        attacker.isResolvingAnimation = true;
        Vector3 startPos = attacker.transform.position;
        Vector3 targetPos = scene.movableTilemap.GetCellCenterWorld(result.TargetCells[0]);
        Vector3 toTarget = targetPos - startPos;

        // Melee swings from its own tile; only a longer reach has to step up to the target first
        bool vertical = Mathf.Abs(toTarget.y) > Mathf.Abs(toTarget.x);
        Vector3 side = vertical ? new Vector3(0f, Mathf.Sign(toTarget.y)) : new Vector3(Mathf.Sign(toTarget.x), 0f);
        bool stepIn = toTarget.magnitude > Tile * 1.1f;
        if (stepIn)
        {
            yield return attacker.WalkTo(targetPos - side * Tile, StepInTime);
            attacker.isResolvingAnimation = true; // WalkTo clears it
        }

        attacker.FaceToward(targetPos);
        if (target != null) target.SetInFront(false); // it may still be finishing a long swing of its own: the blade must pass over it
        if (vertical) FadeBars(barsAlpha);
        yield return attacker.PlayToHit(attacker.AttackStateToward(targetPos), lastHit =>
        {
            if (AudioManager.Instance != null && hitSfx != null)
                AudioManager.Instance.PlaySFX(hitSfx);
            scene.cameraController.Shake(0.12f, impactShake);
            if (lastHit)
            {
                session.LandImpact(result); // the damage is one number, so it drops once
                if (vertical) FadeBars(1f);
            }
            if (target == null) return;

            // HP is still untouched on the earlier hits, so those get the small impact
            UnitData after = session.GetUnitDataById(targetData.Id); // null = killed
            target.Flash(hitFlash, 0.3f);
            if (scene.vfx != null)
                scene.vfx.PlayHit(targetPos, side, hpBefore - (after?.CurrentHP ?? 0), killed: after == null || after.CurrentHP <= 0);
        }, side * lunge);
        yield return attacker.WaitSettled(postHitHold);

        if (stepIn) yield return attacker.WalkTo(startPos, StepInTime);
        attacker.isResolvingAnimation = false;

        void FadeBars(float alpha)
        {
            attacker.FadeBars(alpha);
            if (target != null) target.FadeBars(alpha);
        }
    }
}
