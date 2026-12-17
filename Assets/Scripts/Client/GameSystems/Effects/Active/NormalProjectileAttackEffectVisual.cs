using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NormalProjectileAttackEffectVisual", menuName = "SRPG/Effects/Client/NormalProjectileAttack")]
public class NormalProjectileAttackEffectVisual : ClientActiveEffectBase
{
    public override InstantType InstantType => InstantType.NonInstant;
    public string sourceVFXname;
    public AudioClip shootSfx;
    public AudioClip impactSfx;

    [Tooltip("Thorns grow around every target cell and snap shut on the attacker's Hit marker")]
    [SerializeField] private bool thorns;

    [Header("Projectile (empty = none: the damage lands on the attacker's Hit marker)")]
    [Tooltip("Flies from the attacker to the target, drawn pointing right. The damage lands when it arrives")]
    [SerializeField] private Sprite projectile;
    [Tooltip("Tiles per second at 1x")]
    [SerializeField] private float projectileSpeed = 10f;
    [Tooltip("Where it leaves the weapon: x = forward, y = to the weapon's side (below a level crossbow, in front of a raised one)")]
    [SerializeField] private Vector2 muzzle = new Vector2(0.45f, 0.1f);

    [Header("Timing (seconds at 1x)")]
    [Tooltip("When the source VFX + sound play: negative = on the attacker's Hit marker (a bow firing), otherwise this long after its clip starts (a spell charging)")]
    [SerializeField] private float sourceVfxDelay = -1f;
    [Tooltip("Longest wait after the hit for the rest of the attacker's clip. Longer clips finish while the battle moves on")]
    [SerializeField] private float postHitHold = 0.75f;

    [Header("Impact")]
    [SerializeField] private Color hitFlash = new Color(1f, 0.35f, 0.35f);
    [SerializeField] private float impactShake = 0.07f;
    [Tooltip("Where the impact's shards fly without a projectile, e.g. a spike shoots up (0,1). A projectile's fly on the way it was going")]
    [SerializeField] private Vector2 impactDirection = Vector2.up;

    public override string GetDescription(UnitData unit, ClientEffectRegistry effectRegistry)
    {
        return " Deal " + Mathf.RoundToInt(baseValue * unit.DamageMultiplier / 100) + " damage to selected enemy target.";
    }

    public override IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session)
    {
        ClientUnit attacker = scene.GetSceneUnitById(result.SourceUnitId);
        if (attacker == null) yield break;

        if (result.TargetCells == null || result.TargetCells.Count == 0)
            yield break;
        if (scene.vfx == null)
        {
            Debug.LogWarning("[ProjectileVisual] ClientScene.vfx not assigned — skipping VFX.");
            yield break;
        }

        Vector3 startPos = attacker.transform.position;
        var targetPositions = new List<Vector3>();
        var hpBefore = new List<(int id, Vector3 pos, int hp)>(); // units this can hurt, read before the damage lands
        foreach (var cell in result.TargetCells)
        {
            Vector3 pos = scene.movableTilemap.GetCellCenterWorld(cell);
            targetPositions.Add(pos);
            UnitData unit = session.GetUnitDataAt(cell);
            if (unit != null && session.IsMyUnit(unit.Id) != session.IsMyUnit(result.SourceUnitId)) // no friendly fire (matches the server)
                hpBefore.Add((unit.Id, pos, unit.CurrentHP));
        }

        yield return scene.cameraController.GlideTo((startPos + targetPositions[0]) / 2f);

        attacker.isResolvingAnimation = true;
        attacker.FaceToward(targetPositions[0]);

        bool released = false;
        if (sourceVfxDelay >= 0f) scene.vfx.StartCoroutine(Charge());
        if (thorns) scene.vfx.StartCoroutine(ThornJaws.Play(targetPositions, attacker)); // withers on its own while the battle moves on
        yield return attacker.PlayToHit(attacker.AttackStateToward(targetPositions[0]), lastHit =>
        {
            if (!lastHit) return;
            released = true;
            if (sourceVfxDelay < 0f) PlaySource();
            if (projectile == null) Land();
        });

        if (projectile != null)
        {
            Vector3 aim = targetPositions[0] - startPos;
            bool level = Mathf.Abs(aim.x) >= Mathf.Abs(aim.y);
            Vector3 aside = (level ? Vector3.down : attacker.FacingRight ? Vector3.right : Vector3.left) * muzzle.y;
            float seconds = Mathf.Max(0f, aim.magnitude - muzzle.x) / projectileSpeed;
            Coroutine flight = null;
            foreach (Vector3 pos in targetPositions) // a volley arrives together
                flight = scene.vfx.StartCoroutine(scene.vfx.Fly(projectile,
                    startPos + (pos - startPos).normalized * muzzle.x + aside, pos + aside, seconds));
            yield return flight;
            Land();
        }

        yield return attacker.WaitSettled(postHitHold);
        attacker.isResolvingAnimation = false;

        IEnumerator Charge()
        {
            yield return new WaitForSeconds(UnitAnimationSpeed.Duration(sourceVfxDelay));
            if (!released) PlaySource();
        }

        void PlaySource()
        {
            if (AudioManager.Instance != null && shootSfx != null)
                AudioManager.Instance.PlaySFX(shootSfx);
            scene.vfx.StartCoroutine(scene.vfx.Play(sourceVFXname, startPos));
        }

        void Land()
        {
            if (AudioManager.Instance != null && impactSfx != null)
                AudioManager.Instance.PlaySFX(impactSfx);
            scene.cameraController.Shake(0.12f, impactShake); // one small jolt for the volley
            session.LandImpact(result);
            foreach (var (id, pos, hp) in hpBefore)
            {
                UnitData after = session.GetUnitDataById(id); // null = killed
                ClientUnit target = scene.GetSceneUnitById(id);
                if (target != null) target.Flash(hitFlash, 0.3f);
                Vector3 direction = projectile != null ? (pos - startPos).normalized : (Vector3)impactDirection;
                scene.vfx.PlayHit(pos, direction, hp - (after?.CurrentHP ?? 0), killed: after == null || after.CurrentHP <= 0);
            }
        }
    }
}
