using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The one full-screen moment of a match, played when time pauses:
/// dim → time flows (clock + counter) → land → eyes surface (closed) → acting eyes open → turn call → brighten.
/// Built/wired by the editor menu SRPG/Setup Pause Overlay. Every optional ref is skipped when not wired.
/// Positions/scales set in the scene are the "rest" layout; the sequence animates around them and restores them.
/// </summary>
public class EyesCanvasUI : MonoBehaviour
{
    [Header("Refs")]
    public GameObject panelRoot;
    public CanvasGroup rootCanvasGroup;
    public Image leftEyeImage;   // my team
    public Image rightEyeImage;  // enemy
    public Image leftGlow;       // optional, behind the left eye
    public Image rightGlow;      // optional, behind the right eye

    [Header("Eyes")]
    public Sprite[] eyeFrames;   // closed → open
    public Color leftTint = new Color(0.45f, 0.7f, 1f);
    public Color rightTint = new Color(1f, 0.45f, 0.4f);
    [Range(0f, 1f)] public float idleEyeDim = 0.45f; // brightness of an eye whose team doesn't act
    public float eyeSurfaceDur = 0.5f;
    public float eyeSurfaceRise = 60f;   // eyes rise this many px while fading in
    public float eyeOpenDur = 0.6f;
    public float eyeStagger = 0.2f;      // right eye opens this long after the left

    [Header("Fade")]
    public float backgroundFadeDur = 0.4f;
    public float fadeStartAlpha = 0f;
    public float fadeEndAlpha = 1f;

    [Header("Time Flow")]
    public TMP_Text flowText;            // instant counter
    public Image clockImage;
    public Sprite[] clockFrames;         // running frames (loop)
    public Sprite clockStoppedFrame;     // shown when time lands on the paused instant
    public float flowSecPerInstant = 0.25f;
    public float flowMinDur = 1.2f;
    public float flowMaxDur = 3f;
    public float clockFps = 12f;
    [Tooltip("Seconds the number takes to fade out before each change (and back in after)")]
    public float numberBlinkHalf = 0.06f;
    [Range(0f, 1f)] public float numberBlinkMinAlpha = 0.15f;
    public float landPunchScale = 1.25f;
    public float landDur = 0.3f;
    public float clockShrinkScale = 0.45f; // clock + counter shrink to this while the eyes surface
    public float clockRise = 260f;         // …and move up this many px

    [Header("Turn Call")]
    public TMP_Text turnText;              // placed under the deciding eye
    public float turnBannerDur = 0.9f;
    public float glowPulseSpeed = 2.5f;

    [Header("Audio")]
    public AudioClip eyeSfx;
    public AudioClip tickSfx;
    [Range(0f, 1f)] public float tickVolume = 0.5f;
    public AudioClip clunkSfx;

    public bool IsPlaying { get; private set; }

    // Rest layout captured from the scene (restored after every sequence)
    bool layoutCaptured;
    Vector2 leftEyePos, rightEyePos, clockPos, flowPos;
    Vector3 clockScale, flowScale;

    void CaptureLayout()
    {
        if (layoutCaptured) return;
        layoutCaptured = true;
        if (leftEyeImage != null) leftEyePos = leftEyeImage.rectTransform.anchoredPosition;
        if (rightEyeImage != null) rightEyePos = rightEyeImage.rectTransform.anchoredPosition;
        if (clockImage != null) { clockPos = clockImage.rectTransform.anchoredPosition; clockScale = clockImage.rectTransform.localScale; }
        if (flowText != null) { flowPos = flowText.rectTransform.anchoredPosition; flowScale = flowText.rectTransform.localScale; }
    }

    void RestoreLayout()
    {
        if (!layoutCaptured) return;
        if (leftEyeImage != null) leftEyeImage.rectTransform.anchoredPosition = leftEyePos;
        if (rightEyeImage != null) rightEyeImage.rectTransform.anchoredPosition = rightEyePos;
        if (clockImage != null) { clockImage.rectTransform.anchoredPosition = clockPos; clockImage.rectTransform.localScale = clockScale; }
        if (flowText != null) { flowText.rectTransform.anchoredPosition = flowPos; flowText.rectTransform.localScale = flowScale; flowText.alpha = 1f; }
    }

    static void SetActive(Component c, bool on) { if (c != null) c.gameObject.SetActive(on); }
    static void SetAlpha(Graphic g, float a) { if (g == null) return; var c = g.color; c.a = a; g.color = c; }
    static float EaseOut(float t) => 1f - (1f - t) * (1f - t);
    static void Play(AudioClip clip, float volume = 1f)
    {
        if (clip != null && AudioManager.Instance != null) AudioManager.Instance.PlaySFX(clip, volume);
    }

    void HideAll()
    {
        SetActive(flowText, false);
        SetActive(clockImage, false);
        SetActive(turnText, false);
        SetActive(leftEyeImage, false);
        SetActive(rightEyeImage, false);
        SetActive(leftGlow, false);
        SetActive(rightGlow, false);
    }

    public void StopAndHide()
    {
        StopAllCoroutines();
        IsPlaying = false;
        HideAll();
        RestoreLayout();
        if (rootCanvasGroup != null)
        {
            rootCanvasGroup.alpha = 0f;
            rootCanvasGroup.interactable = false;
            rootCanvasGroup.blocksRaycasts = false;
        }
        if (panelRoot != null)
            panelRoot.SetActive(false);
    }

    public IEnumerator BackgroundFades(bool fadeIn)
    {
        if (rootCanvasGroup == null)
            yield break;

        float startAlpha = fadeIn ? fadeStartAlpha : fadeEndAlpha;
        float endAlpha = fadeIn ? fadeEndAlpha : 0f;

        rootCanvasGroup.alpha = startAlpha;

        float elapsed = 0f;
        while (elapsed < backgroundFadeDur)
        {
            elapsed += Time.deltaTime;
            float t = backgroundFadeDur > 0f ? Mathf.Clamp01(elapsed / backgroundFadeDur) : 1f;
            rootCanvasGroup.alpha = Mathf.Lerp(startAlpha, endAlpha, t);
            yield return null;
        }

        rootCanvasGroup.alpha = endAlpha;
    }

    // -------------------------------------------------------
    // Beats
    // -------------------------------------------------------

    // Beat 2: the counter steps from → to with an ease-out (fast first, the last instants slow down), blinking on each
    // change with a tick; clock frames loop meanwhile. Returns false (does nothing) when no time flowed.
    bool flowed;
    IEnumerator PlayTimeFlow(int fromInstant, int toInstant, System.Action<int> onTick)
    {
        flowed = flowText != null && fromInstant >= 0 && toInstant > fromInstant;
        if (!flowed) yield break;

        SetActive(flowText, true);
        SetActive(clockImage, true);
        int steps = toInstant - fromInstant;
        float dur = Mathf.Clamp(flowSecPerInstant * steps, flowMinDur, flowMaxDur);
        // Ease-out progress p = 1-(1-t)^2 → change k happens at t_k = 1 - sqrt(1 - k/steps). The first step is the shortest.
        float ChangeTime(int k) => dur * (1f - Mathf.Sqrt(1f - (float)k / steps));
        float blinkHalf = Mathf.Min(numberBlinkHalf, ChangeTime(1) * 0.5f);

        int shown = -1;
        float elapsed = 0f;
        while (elapsed < dur + blinkHalf) // + blinkHalf: let the last number fade back in
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            int idx = Mathf.Min(steps, Mathf.FloorToInt(EaseOut(t) * steps + 1e-4f));
            if (idx != shown)
            {
                if (shown >= 0) Play(tickSfx, tickVolume);
                shown = idx;
                flowText.text = (fromInstant + idx).ToString();
                onTick?.Invoke(steps - idx);
            }

            // Distance in seconds to the nearest change (the start doesn't count as a change)
            float sinceLast = idx > 0 ? elapsed - ChangeTime(idx) : float.MaxValue;
            float toNext = idx < steps ? ChangeTime(idx + 1) - elapsed : float.MaxValue;
            float nearest = Mathf.Min(sinceLast, toNext);
            flowText.alpha = blinkHalf > 0f ? Mathf.Lerp(numberBlinkMinAlpha, 1f, Mathf.Clamp01(nearest / blinkHalf)) : 1f;

            if (clockImage != null && clockFrames != null && clockFrames.Length > 0)
                clockImage.sprite = clockFrames[(int)(elapsed * clockFps) % clockFrames.Length];
            yield return null;
        }
        flowText.text = toInstant.ToString();
        flowText.alpha = 1f;
    }

    // Beat 3: the clock locks on its stopped frame, the number punches
    IEnumerator Land()
    {
        if (!flowed) yield break;
        if (clockImage != null && clockStoppedFrame != null) clockImage.sprite = clockStoppedFrame;
        Play(clunkSfx);
        float elapsed = 0f;
        while (elapsed < landDur)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / landDur);
            flowText.rectTransform.localScale = flowScale * Mathf.Lerp(landPunchScale, 1f, EaseOut(t));
            yield return null;
        }
        flowText.rectTransform.localScale = flowScale;
    }

    // Beat 4: eyes fade in closed while rising; the clock + counter shrink and drift up out of the way
    IEnumerator Surface(bool leftActs, bool rightActs)
    {
        PrepareEye(leftEyeImage, leftTint, leftActs);
        PrepareEye(rightEyeImage, rightTint, rightActs);

        float elapsed = 0f;
        while (elapsed < eyeSurfaceDur)
        {
            elapsed += Time.deltaTime;
            float t = EaseOut(Mathf.Clamp01(elapsed / eyeSurfaceDur));
            SurfaceEye(leftEyeImage, leftEyePos, t);
            SurfaceEye(rightEyeImage, rightEyePos, t);
            if (flowed)
            {
                if (clockImage != null)
                {
                    clockImage.rectTransform.localScale = clockScale * Mathf.Lerp(1f, clockShrinkScale, t);
                    clockImage.rectTransform.anchoredPosition = clockPos + Vector2.up * clockRise * t;
                }
                flowText.rectTransform.localScale = flowScale * Mathf.Lerp(1f, clockShrinkScale, t);
                flowText.rectTransform.anchoredPosition = flowPos + Vector2.up * clockRise * t;
            }
            yield return null;
        }
        SurfaceEye(leftEyeImage, leftEyePos, 1f);
        SurfaceEye(rightEyeImage, rightEyePos, 1f);
    }

    void PrepareEye(Image eye, Color tint, bool acts)
    {
        if (eye == null) return;
        if (eyeFrames != null && eyeFrames.Length > 0) eye.sprite = eyeFrames[0];
        Color c = acts ? tint : tint * idleEyeDim;
        c.a = 0f;
        eye.color = c;
        eye.gameObject.SetActive(true);
    }

    void SurfaceEye(Image eye, Vector2 restPos, float t)
    {
        if (eye == null) return;
        eye.rectTransform.anchoredPosition = restPos + Vector2.down * eyeSurfaceRise * (1f - t);
        SetAlpha(eye, t);
    }

    // Beat 5: acting eyes open frame by frame (left first, right after a stagger)
    IEnumerator OpenEyes(bool leftActs, bool rightActs)
    {
        if (!leftActs && !rightActs) yield break;
        Play(eyeSfx);
        if (leftActs) StartCoroutine(OpenEye(leftEyeImage));
        if (leftActs && rightActs) yield return new WaitForSeconds(eyeStagger);
        if (rightActs) StartCoroutine(OpenEye(rightEyeImage));
        yield return new WaitForSeconds(eyeOpenDur);
    }

    IEnumerator OpenEye(Image eye)
    {
        if (eye == null || eyeFrames == null || eyeFrames.Length == 0) yield break;
        float elapsed = 0f;
        while (elapsed < eyeOpenDur)
        {
            elapsed += Time.deltaTime;
            int f = Mathf.Min(eyeFrames.Length - 1, Mathf.FloorToInt(Mathf.Clamp01(elapsed / eyeOpenDur) * eyeFrames.Length));
            eye.sprite = eyeFrames[f];
            yield return null;
        }
        eye.sprite = eyeFrames[eyeFrames.Length - 1];
    }

    // Beat 6: the deciding team's eye glows and pulses, the turn text appears under it
    IEnumerator TurnCall(bool leftDecides, string turnLabel)
    {
        Image glow = leftDecides ? leftGlow : rightGlow;
        Color tint = leftDecides ? leftTint : rightTint;
        Vector2 eyePos = leftDecides ? leftEyePos : rightEyePos;

        if (turnText != null && !string.IsNullOrEmpty(turnLabel))
        {
            turnText.text = turnLabel;
            turnText.color = Color.Lerp(tint, Color.white, 0.5f);
            var pos = turnText.rectTransform.anchoredPosition;
            turnText.rectTransform.anchoredPosition = new Vector2(eyePos.x, pos.y);
            turnText.gameObject.SetActive(true);
        }
        if (glow != null)
        {
            glow.color = new Color(tint.r, tint.g, tint.b, 0f);
            glow.gameObject.SetActive(true);
        }

        float elapsed = 0f;
        while (elapsed < turnBannerDur)
        {
            elapsed += Time.deltaTime;
            if (glow != null)
            {
                float rise = Mathf.Clamp01(elapsed / 0.25f);
                float pulse = 0.75f + 0.25f * Mathf.Sin(elapsed * glowPulseSpeed * Mathf.PI * 2f);
                SetAlpha(glow, rise * pulse);
            }
            if (turnText != null) turnText.alpha = Mathf.Clamp01(elapsed / 0.2f);
            yield return null;
        }
    }

    // -------------------------------------------------------
    // Sequence
    // -------------------------------------------------------

    /// <param name="leftActs">my team acts this instant (its eye opens)</param>
    /// <param name="rightActs">the enemy acts this instant</param>
    /// <param name="leftDecides">my team decides first (glow + turn text on the left)</param>
    /// <param name="onTick">called on every change of the clock's number, with the instants it still has to run</param>
    public IEnumerator PlayEyeSequence(bool leftActs, bool rightActs, bool leftDecides,
        InstantStatus myInstantStatus = null, InstantStatus enemyInstantStatus = null,
        int fromInstant = -1, int toInstant = -1, string turnLabel = null, System.Action<int> onTick = null)
    {
        IsPlaying = true;
        Debug.Log($"[EyesCanvasUI] Pause sequence: leftActs={leftActs} rightActs={rightActs} leftDecides={leftDecides} flow {fromInstant}→{toInstant}");

        CaptureLayout();
        RestoreLayout();
        HideAll();
        if (panelRoot != null) panelRoot.SetActive(true);
        if (rootCanvasGroup != null)
        {
            rootCanvasGroup.alpha = fadeStartAlpha;
            rootCanvasGroup.interactable = true;
            rootCanvasGroup.blocksRaycasts = true;
        }

        yield return BackgroundFades(true);               // 1. dim
        yield return PlayTimeFlow(fromInstant, toInstant, onTick); // 2. time flows
        yield return Land();                               // 3. land
        yield return Surface(leftActs, rightActs);         // 4. eyes surface
        yield return OpenEyes(leftActs, rightActs);        // 5. acting eyes open
        myInstantStatus?.UpdateInstantStatus(leftActs);
        enemyInstantStatus?.UpdateInstantStatus(rightActs);
        yield return TurnCall(leftDecides, turnLabel);     // 6. turn call (the deciding team always has ready units)
        yield return BackgroundFades(false);               // 7. brighten

        HideAll();
        RestoreLayout();
        if (rootCanvasGroup != null)
        {
            rootCanvasGroup.interactable = false;
            rootCanvasGroup.blocksRaycasts = false;
        }
        if (panelRoot != null) panelRoot.SetActive(false);
        IsPlaying = false;
    }
}
