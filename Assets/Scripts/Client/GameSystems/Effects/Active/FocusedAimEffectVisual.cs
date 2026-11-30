using System.Collections;
using UnityEngine;

/// <summary>
/// Focused aim.: the archer slowly draws back (away from where it faces) while glowing gold and a glint plays,
/// then snaps forward with a small "locked in" shake.
/// Subclass of ApplyBuffEffectVisual so the existing asset keeps its fields (buffs, description, instant type).
/// </summary>
[CreateAssetMenu(fileName = "FocusedAimEffectVisual", menuName = "SRPG/Effects/Client/FocusedAim")]
public class FocusedAimEffectVisual : ApplyBuffEffectVisual
{
    [Header("Focused aim look")]
    [SerializeField] private string glintVfxState = "ArrowSourceVFX";
    [SerializeField] private float glintScale = 0.5f;
    [SerializeField] private Color drawFlash = new Color(1f, 0.85f, 0.35f); // gold
    [SerializeField] private float drawDistance = 0.18f;
    [SerializeField] private float drawTime = 0.45f;  // slow pull
    [SerializeField] private float snapTime = 0.07f;  // fast release
    [SerializeField] private AudioClip drawSfx;
    [SerializeField] private AudioClip lockSfx;

    public override IEnumerator Replay(ResolveResult result, ClientScene scene, ClientMatchSession session)
    {
        ClientUnit unit = null;
        if (result.TargetCells != null && result.TargetCells.Count > 0)
        {
            UnitData d = session.GetUnitDataAt(result.TargetCells[0]);
            if (d != null) unit = scene.GetSceneUnitById(d.Id);
        }
        if (unit == null) unit = scene.GetSceneUnitById(result.SourceUnitId);
        if (unit == null) yield break;

        yield return scene.cameraController.GlideTo(unit.transform.position);

        // Facing comes from the body's mirror (enemies are mirrored to face left)
        float facing = unit.UnitAnimator != null && unit.UnitAnimator.transform.localScale.x < 0f ? -1f : 1f;
        Vector3 start = unit.transform.position;
        Vector3 drawn = start + Vector3.right * (-facing * drawDistance);

        if (AudioManager.Instance != null && drawSfx != null) AudioManager.Instance.PlaySFX(drawSfx);
        unit.Flash(drawFlash, drawTime + 0.4f);
        if (scene.vfx != null && !string.IsNullOrEmpty(glintVfxState))
            session.StartCoroutine(scene.vfx.Play(glintVfxState, start, flipX: facing < 0f, scale: glintScale));

        unit.isResolvingAnimation = true;
        float tDraw = UnitAnimationSpeed.Duration(drawTime);
        for (float t = 0f; t < 1f; t += Time.deltaTime / tDraw)
        {
            unit.transform.position = Vector3.Lerp(start, drawn, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        // Release: snap forward + lock-in jolt
        if (AudioManager.Instance != null && lockSfx != null) AudioManager.Instance.PlaySFX(lockSfx);
        scene.cameraController.Shake(0.12f, 0.06f);
        float tSnap = UnitAnimationSpeed.Duration(snapTime);
        for (float t = 0f; t < 1f; t += Time.deltaTime / tSnap)
        {
            unit.transform.position = Vector3.Lerp(drawn, start, t);
            yield return null;
        }
        unit.transform.position = start;
        unit.isResolvingAnimation = false;

        yield return new WaitForSeconds(UnitAnimationSpeed.Duration(0.25f)); // let the glow settle before moving on
    }
}
