using System.Collections;
using UnityEngine;

[CreateAssetMenu(fileName = "ApplyBuffEffectVisual", menuName = "SRPG/Effects/Client/ApplyBuffEffect")]
public class ApplyBuffEffectVisual : ClientActiveEffectBase
{
    [SerializeField] private InstantType instantType = InstantType.Instant; // must match the server effect (Triage = HalfInstant)
    public override InstantType InstantType => instantType;
    public int[] buffEffectIds;
    [TextArea] public string descriptionOverride; // for buff-type effects with no buff list (e.g. Triage)

    [Header("Buff look (so each buff reads differently)")]
    [Tooltip("Body tint on cast. Alpha 0 = no flash.")]
    [SerializeField] protected Color flashColor = new Color(1f, 1f, 1f, 0f);
    [SerializeField] protected float flashTime = 0.6f;
    [Tooltip("Quick hop on cast (world units). 0 = none.")]
    [SerializeField] protected float hopHeight = 0f;
    [Tooltip("Optional extra VfxPlayer state played on the unit (e.g. ArrowSourceVFX). Empty = none.")]
    [SerializeField] protected string extraVfxState = "";
    [SerializeField] protected float extraVfxScale = 0.5f;
    [Header("Audio")]
    [SerializeField] protected AudioClip castSfx;
    public override string GetDescription(UnitData unit, ClientEffectRegistry effectRegistry)
    {
        if (!string.IsNullOrEmpty(descriptionOverride)) return descriptionOverride;
        string description = "Apply buff(s) to the target:";
        foreach (int eId in buffEffectIds)
        {
            description += "\n +" + effectRegistry.Get(eId)?.GetDescription(unit, effectRegistry);
        }
        return description;
    }

    public override IEnumerator Replay(
    ResolveResult result,
    ClientScene scene,
    ClientMatchSession session)
    {
        if (result.TargetCells == null || result.TargetCells.Count == 0) yield break;

        UnitData targetData = session.GetUnitDataAt(result.TargetCells[0]);
        ClientUnit sceneUnit = targetData != null ? scene.GetSceneUnitById(targetData.Id) : null;
        if (sceneUnit == null) yield break;

        yield return scene.cameraController.GlideTo(sceneUnit.transform.position);

        if (sceneUnit.VFXAnimator != null)
        {
            sceneUnit.VFXAnimator.SetBool("IsIdling", false);
            sceneUnit.VFXAnimator.Play("SpellSourceVFX", 0, 0f);

        }

        if (AudioManager.Instance != null && castSfx != null)
            AudioManager.Instance.PlaySFX(castSfx);

        if (flashColor.a > 0f) sceneUnit.Flash(flashColor, flashTime);
        if (!string.IsNullOrEmpty(extraVfxState) && scene.vfx != null)
            session.StartCoroutine(scene.vfx.Play(extraVfxState, sceneUnit.transform.position, scale: extraVfxScale));

        float total = UnitAnimationSpeed.Duration(resolveDuration);
        float spent = 0f;
        if (hopHeight > 0f)
        {
            float half = UnitAnimationSpeed.Duration(0.15f);
            yield return Nudge(sceneUnit, Vector3.up * hopHeight, half, half);
            spent = half * 2f;
        }
        yield return new WaitForSeconds(Mathf.Max(0f, total - spent));

        if (sceneUnit.VFXAnimator != null)
        {
            sceneUnit.VFXAnimator.SetBool("IsIdling", true);
            sceneUnit.VFXAnimator.Play("NoEffect", 0, 0f);

        }
    }

    /// Moves the unit's body out by `offset` and back (eased). Blocks the unit's auto position-sync meanwhile.
    protected static IEnumerator Nudge(ClientUnit unit, Vector3 offset, float outTime, float backTime)
    {
        Vector3 start = unit.transform.position;
        unit.isResolvingAnimation = true;
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.0001f, outTime))
        {
            unit.transform.position = start + offset * Mathf.SmoothStep(0f, 1f, t);
            yield return null;
        }
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.0001f, backTime))
        {
            unit.transform.position = start + offset * (1f - Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        unit.transform.position = start;
        unit.isResolvingAnimation = false;
    }
}