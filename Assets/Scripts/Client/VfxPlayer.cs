using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns one-shot VFX from code (pooled), instead of borrowing the VFX sprite nested in each unit prefab.
/// Uses the existing VFXSprite.prefab + VfxController, so every state name ("HitVFX", "ArrowTargetVFX", …) still works.
/// Any number can play at once — e.g. one impact per AoE target.
/// </summary>
public class VfxPlayer : MonoBehaviour
{
    [Tooltip("Prefabs/VFXs/VFXSprite.prefab — root at the spawn point, Animator (VfxController) on a child")]
    [SerializeField] private GameObject vfxPrefab;

    private readonly Stack<GameObject> pool = new();

    /// <summary>
    /// Plays `state` at `worldPos` and finishes when its clip has played once. `flipX` mirrors the whole VFX
    /// (art faces right by default). `setup` can set animator params first. `scale` resizes this one play
    /// (1 = prefab size); it's always reset from the prefab, so pooled instances never keep another play's size.
    /// `tint` multiplies the VFX sprite colour for this play (null = original colours; also reset every play).
    /// `angle` turns it counter-clockwise, in degrees.
    /// `onHit` is called at the clip's "Hit" event (e.g. the spike bursting out), or at the start if it has none.
    /// </summary>
    public IEnumerator Play(string state, Vector3 worldPos, bool flipX = false, Action<Animator> setup = null, float scale = 1f, Color? tint = null, float angle = 0f, Action onHit = null)
    {
        if (vfxPrefab == null || string.IsNullOrEmpty(state)) yield break;

        GameObject go = pool.Count > 0 ? pool.Pop() : Instantiate(vfxPrefab, transform);
        go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, 0f, angle));
        Vector3 baseScale = vfxPrefab.transform.localScale;
        go.transform.localScale = new Vector3(
            Mathf.Abs(baseScale.x) * scale * (flipX ? -1f : 1f),
            baseScale.y * scale,
            baseScale.z);
        foreach (var sr in go.GetComponentsInChildren<SpriteRenderer>(true))
            sr.color = tint ?? Color.white;
        go.SetActive(true);

        Animator anim = go.GetComponentInChildren<Animator>();
        anim.Rebind();
        anim.speed = UnitAnimationSpeed.Multiplier;
        anim.SetBool("IsIdling", false);
        setup?.Invoke(anim);
        anim.Play(state, 0, 0f);

        yield return null; // let the animator enter the state before reading its clip
        AnimationClip clip = anim.GetCurrentAnimatorClipInfo(0)[0].clip; // its length is at 1x (the state info's is already sped up)
        float hitTime = 0f;
        if (onHit != null)
        {
            AnimationEvent marker = Array.Find(clip.events, e => e.functionName == "Hit");
            hitTime = marker?.time ?? 0f;
            yield return new WaitForSeconds(hitTime / Mathf.Max(0.01f, anim.speed));
            onHit();
        }
        yield return new WaitForSeconds((clip.length - hitTime) / Mathf.Max(0.01f, anim.speed));

        go.SetActive(false);
        pool.Push(go);
    }

    /// <summary>
    /// Hit impact on a unit; its size tells how hard the hit was: 1 damage small, 2+ medium, killing blow big.
    /// `direction` is the way the blow travels: the shards fly that way.
    /// </summary>
    public void PlayHit(Vector3 unitPos, Vector3 direction, int damage, bool killed)
    {
        string state = killed ? "HitKillVFX" : damage >= 2 ? "HitMediumVFX" : "HitSmallVFX";
        StartCoroutine(Play(state, unitPos - direction * 0.08f, angle: killed ? 0f : AngleOf(direction))); // the kill burst is round
    }

    private static float AngleOf(Vector3 direction) => Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

    /// <summary>Flies `sprite` (drawn pointing right) straight from `from` to `to`.</summary>
    public IEnumerator Fly(Sprite sprite, Vector3 from, Vector3 to, float seconds)
    {
        var go = new GameObject(sprite.name);
        go.transform.SetParent(transform, false);
        go.transform.SetPositionAndRotation(from, Quaternion.Euler(0f, 0f, AngleOf(to - from)));
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = vfxPrefab.GetComponentInChildren<SpriteRenderer>(true).sortingOrder;

        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, UnitAnimationSpeed.Duration(seconds)))
        {
            go.transform.position = Vector3.Lerp(from, to, t);
            yield return null;
        }
        Destroy(go);
    }
}
