using System.Collections;
using UnityEngine;

[CreateAssetMenu(fileName = "ClassSkillAssasinEffectClient", menuName = "SRPG/Effects/Client/ClassSkillAssasin")]
public class ClassSkillAssasinEffectClient : ClientActiveEffectBase
{
    public override InstantType InstantType => InstantType.Instant;

    [Header("Limit break look")]
    [SerializeField] private Color spikeColor = new Color(1f, 0.25f, 0.25f); // blood red
    [SerializeField] private AudioClip spikeSfx;
    public override string GetDescription(UnitData unit,ClientEffectRegistry effectRegistry)
    {
        return " reactive the movement skill.";
    }

    public override IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session)
    {
        if (result.TargetCells == null || result.TargetCells.Count == 0) yield break;

        ClientUnit sceneUnit = scene.GetSceneUnitById(result.SourceUnitId);
        if (sceneUnit == null) yield break;

        yield return scene.cameraController.GlideTo(sceneUnit.transform.position);

        if (sceneUnit.VFXAnimator != null)
        {
            sceneUnit.VFXAnimator.SetBool("IsIdling", false);
            sceneUnit.VFXAnimator.Play("SpellSourceVFX", 0, 0f);

        }

        // Power spike: red flash + jolt, then a quick second pulse — reads as "limits broken"
        if (AudioManager.Instance != null && spikeSfx != null) AudioManager.Instance.PlaySFX(spikeSfx);
        sceneUnit.Flash(spikeColor, 0.25f);
        scene.cameraController.Shake(0.18f, 0.1f);
        float pulseGap = UnitAnimationSpeed.Duration(0.22f);
        yield return new WaitForSeconds(pulseGap);
        sceneUnit.Flash(spikeColor, 0.35f);
        scene.cameraController.Shake(0.12f, 0.06f);

        yield return new WaitForSeconds(Mathf.Max(0f, UnitAnimationSpeed.Duration(resolveDuration) - pulseGap));
        if (sceneUnit.VFXAnimator != null)
        {
            sceneUnit.VFXAnimator.SetBool("IsIdling", true);
            sceneUnit.VFXAnimator.Play("NoEffect", 0, 0f);

        }
    }
}