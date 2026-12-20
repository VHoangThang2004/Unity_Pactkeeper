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
        Transform t = Unsquashed();

        if (AudioManager.Instance != null && blinkSfx != null)
            AudioManager.Instance.PlaySFX(blinkSfx);

        yield return ScaleY(t, 1f, 0f, blinkHalfDur);
        UpdateInstantStatus(openEye);
        yield return ScaleY(t, 0f, 1f, blinkHalfDur);
    }

    /// <summary>A quick half-close and open: the turn comes (back) to this team. TurnClock plays it before its pointer comes down.</summary>
    public IEnumerator Twitch()
    {
        Transform t = Unsquashed();
        yield return ScaleY(t, 1f, 0.35f, 0.07f);
        yield return ScaleY(t, 0.35f, 1f, 0.13f);
    }

    Transform Unsquashed()
    {
        Transform t = StatusImg.transform;
        if (!baseScaleCaptured)
        {
            baseScale = t.localScale;
            baseScaleCaptured = true;
        }
        t.localScale = baseScale; // an interrupted blink must never leave the eye squashed
        return t;
    }

    IEnumerator ScaleY(Transform t, float from, float to, float duration)
    {
        for (float e = 0f; e < duration; e += Time.deltaTime)
        {
            t.localScale = new Vector3(baseScale.x, baseScale.y * Mathf.Lerp(from, to, e / duration), baseScale.z);
            yield return null;
        }
        t.localScale = new Vector3(baseScale.x, baseScale.y * to, baseScale.z);
    }
}
