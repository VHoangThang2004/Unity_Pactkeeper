using System.Collections;
using UnityEngine;

[CreateAssetMenu(fileName = "NormalAttackEffectVisual", menuName = "SRPG/Effects/Client/NormalAttack")]
public class NormalAttackEffectVisual : ClientActiveEffectBase
{
    public AudioClip hitSfx;
    [Header("Impact")]
    [SerializeField] private Color hitFlash = new Color(1f, 0.35f, 0.35f);
    [SerializeField] private float impactShake = 0.07f;
    [SerializeField] private float hitStop = 0.05f;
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

        ClientUnit sceneUnit = scene.GetSceneUnitById(result.SourceUnitId);
        if (sceneUnit == null) yield break;
        yield return scene.cameraController.GlideTo(sceneUnit.transform.position);

        if (result.TargetCells == null || result.TargetCells.Count == 0)
            yield break;

        UnitData targetData = session.GetUnitDataAt(result.TargetCells[0]);
        if (targetData != null)
        {
            ClientUnit targetUnit = scene.GetSceneUnitById(targetData.Id);
            targetUnit.VFXAnimator.SetBool("IsIdling", false);
            targetUnit.VFXAnimator.Play("HitVFX", 0, 0f);
        }


        // ClientUnit targetUnit = scene.GetSceneUnitById(targetData.Id);
        // if (targetUnit == null) yield break;

        sceneUnit.isResolvingAnimation = true;
        // targetUnit.isResolvingAnimation = true;

        Vector3 startPos = sceneUnit.transform.position;
        Vector3 targetPos = scene.movableTilemap.GetCellCenterWorld(result.TargetCells[0]);
        float stopDistance = 0.8f; // world units before target
        Vector3 dir = (targetPos - startPos).normalized;
        Vector3 midPos = targetPos - dir * stopDistance;

        float valX = 0f, valY = 0f;
        if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.y))
            valX = dir.x > 0 ? 1f : -1f;
        else
            valY = dir.y > 0 ? 1f : -1f;

        if (sceneUnit.VFXAnimator != null)
        {
            sceneUnit.VFXAnimator.SetFloat("ValX", valX);
            sceneUnit.VFXAnimator.SetFloat("ValY", valY);
            sceneUnit.VFXAnimator.SetBool("IsAttacking", true);
            sceneUnit.VFXAnimator.SetBool("IsIdling", false);
        }

        float half = UnitAnimationSpeed.Duration(resolveDuration * 0.5f);

        // Move toward target
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / half;
            sceneUnit.transform.position = Vector3.Lerp(startPos, midPos, t);
            yield return null;
        }

        if (AudioManager.Instance != null && hitSfx != null)
        {
            AudioManager.Instance.PlaySFX(hitSfx);
        }

        // Impact punch: red flash on the target, small jolt, brief hit-stop before pulling back
        if (targetData != null) scene.GetSceneUnitById(targetData.Id)?.Flash(hitFlash, 0.3f);
        scene.cameraController.Shake(0.12f, impactShake);
        yield return new WaitForSeconds(UnitAnimationSpeed.Duration(hitStop));

        // Move back
        t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / half;
            sceneUnit.transform.position = Vector3.Lerp(midPos, startPos, t);
            yield return null;
        }
        if (targetData != null)
        {
            ClientUnit targetUnit = scene.GetSceneUnitById(targetData.Id);
            targetUnit.VFXAnimator.SetBool("IsIdling", true);
            targetUnit.VFXAnimator.Play("NoEffect", 0, 0f);
        }


        sceneUnit.transform.position = startPos;

        if (sceneUnit.VFXAnimator != null)
        {
            sceneUnit.VFXAnimator.SetBool("IsAttacking", false);
            sceneUnit.VFXAnimator.SetBool("IsIdling", true);
        }

        sceneUnit.isResolvingAnimation = false;
        // yield return new WaitForSeconds(2f);
    }
}