using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NormalProjectileAttackEffectVisual", menuName = "SRPG/Effects/Client/NormalProjectileAttack")]
public class NormalProjectileAttackEffectVisual : ClientActiveEffectBase
{
    public override InstantType InstantType => InstantType.NonInstant;
    public string sourceVFXname;
    public string targetVFXname;
    public AudioClip shootSfx;
    public AudioClip impactSfx;
    [UnityEngine.Tooltip("Art is drawn left→right: mirror the VFX when the target is to the attacker's left")]
    public bool flipTowardTarget = true;
    [Header("Impact")]
    [SerializeField] private Color hitFlash = new Color(1f, 0.35f, 0.35f);
    [SerializeField] private float impactShake = 0.07f;

    public override string GetDescription(UnitData unit, ClientEffectRegistry effectRegistry)
    {
        return " Deal " + Mathf.RoundToInt(baseValue * unit.DamageMultiplier / 100) + " damage to selected enemy target.";
    }

    public override IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session)
    {

        ClientUnit sceneUnit = scene.GetSceneUnitById(result.SourceUnitId);
        if (sceneUnit == null) yield break;

        if (result.TargetCells == null || result.TargetCells.Count == 0)
            yield break;
        if (scene.vfx == null)
        {
            Debug.LogWarning("[ProjectileVisual] ClientScene.vfx not assigned — skipping VFX.");
            yield break;
        }

        // VFX are spawned by VfxPlayer — the unit's own sprite is never moved, and every hit cell gets an impact
        Vector3 startPos = sceneUnit.transform.position;
        var targetPositions = new List<Vector3>();
        foreach (var cell in result.TargetCells)
            targetPositions.Add(scene.movableTilemap.GetCellCenterWorld(cell));

        yield return scene.cameraController.GlideTo((startPos + targetPositions[0]) / 2f);

        if (AudioManager.Instance != null && shootSfx != null)
            AudioManager.Instance.PlaySFX(shootSfx);

        // Source faces the aimed (first) target; each impact faces away from the attacker
        bool sourceFlip = flipTowardTarget && targetPositions[0].x < startPos.x;
        float shotStart = Time.time;
        yield return scene.vfx.Play(sourceVFXname, startPos, sourceFlip);
        float animLength = Time.time - shotStart;
        yield return new WaitForSeconds(MathF.Max(UnitAnimationSpeed.Duration(resolveDuration) - animLength * 2, 0));

        if (AudioManager.Instance != null && impactSfx != null)
            AudioManager.Instance.PlaySFX(impactSfx);

        // Impact punch: every unit in the hit cells flashes red, one small jolt for the volley
        foreach (var cell in result.TargetCells)
        {
            UnitData hit = session.GetUnitDataAt(cell);
            bool isEnemyOfShooter = hit != null && session.IsMyUnit(hit.Id) != session.IsMyUnit(result.SourceUnitId);
            if (isEnemyOfShooter) // no friendly fire (matches the server), so allies in the area don't flash
                scene.GetSceneUnitById(hit.Id)?.Flash(hitFlash, 0.3f);
        }
        scene.cameraController.Shake(0.12f, impactShake);

        yield return scene.vfx.PlayAll(targetVFXname, targetPositions, flipTowardTarget ? startPos.x : (float?)null);
    }
}