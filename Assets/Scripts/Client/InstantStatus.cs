using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class InstantStatus : MonoBehaviour
{
    [SerializeField] private Sprite OpenSprite;
    [SerializeField] private Sprite CloseSprite;
    [SerializeField] private Image StatusImg;

    [Header("Blink")]
    [SerializeField] private float blinkHalfDur = 0.35f; // squash + expand = 0.7s total; resolve replay waits on this
    [SerializeField] private AudioClip blinkSfx; // optional

    public void UpdateInstantStatus(bool openEye)
    {
        if (!openEye)
        {
            StatusImg.sprite = CloseSprite;
        }
        else
        {
            StatusImg.sprite = OpenSprite;
        }
    }

    // Small-eye animation: squash shut, swap sprite, expand. Used instead of the full-screen eye mid-instant.
    // Scale as set up in the scene (the enemy eye is mirrored: x = -1). Captured once; the blink only squashes Y.
    private Vector3 baseScale;
    private bool baseScaleCaptured;

    public IEnumerator Blink(bool openEye)
    {
        Transform t = StatusImg.transform;
        if (!baseScaleCaptured)
        {
            baseScale = t.localScale;
            baseScaleCaptured = true;
        }
        t.localScale = baseScale; // an interrupted blink must never leave the eye squashed

        if (AudioManager.Instance != null && blinkSfx != null)
            AudioManager.Instance.PlaySFX(blinkSfx);

        yield return ScaleY(t, 1f, 0f);
        UpdateInstantStatus(openEye);
        yield return ScaleY(t, 0f, 1f);
    }

    IEnumerator ScaleY(Transform t, float from, float to)
    {
        for (float e = 0f; e < blinkHalfDur; e += Time.deltaTime)
        {
            t.localScale = new Vector3(baseScale.x, baseScale.y * Mathf.Lerp(from, to, e / blinkHalfDur), baseScale.z);
            yield return null;
        }
        t.localScale = new Vector3(baseScale.x, baseScale.y * to, baseScale.z);
    }
}
