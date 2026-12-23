using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The one full-screen moment of a match, played when time pauses: the sides blur and darken (PauseBlur) → the top bar's
/// clock rises to the middle and counts the instants → lands → moves up and waits while the eyes surface (closed) and the
/// acting eyes open → turn call: the deciding eye glows, the clock points at it → the screen brightens, the clock flies home.
/// Wired by SRPG/Setup Turn Clock. Eye positions set in the scene are the "rest" layout; the sequence animates around them.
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
    [Tooltip("The clock in the top bar: rises to the middle while time flows")]
    public TurnClock turnClock;
    public float liftDur = 0.45f;
    [Tooltip("Where the clock waits while the eyes open: canvas units from the screen's middle, and its size")]
    public Vector2 clockWatchOffset = new Vector2(0f, 260f);
    public float clockWatchScale = 270f / 184f;
    public float flowSecPerInstant = 0.25f;
    public float flowMinDur = 1.2f;
    public float flowMaxDur = 3f;
    public float landPunchScale = 1.25f;
    public float landDur = 0.3f;

    [Header("Turn Call")]
    public float turnBannerDur = 0.9f;
    public float glowPulseSpeed = 2.5f;

    [Header("Audio")]
    public AudioClip eyeSfx;
    public AudioClip tickSfx;
    [Range(0f, 1f)] public float tickVolume = 0.5f;
    public AudioClip clunkSfx;

    public bool IsPlaying { get; private set; }
    /// <summary>The turn call has begun: the clock's pointer may show the deciding team.</summary>
    public bool TurnCalled { get; private set; }

    // Rest layout captured from the scene (restored after every sequence)
    bool layoutCaptured;
    Vector2 leftEyePos, rightEyePos;
    bool flowed; // time flowed this sequence, so the clock is up

    void CaptureLayout()
    {
        if (layoutCaptured) return;
        layoutCaptured = true;
        if (leftEyeImage != null) leftEyePos = leftEyeImage.rectTransform.anchoredPosition;
        if (rightEyeImage != null) rightEyePos = rightEyeImage.rectTransform.anchoredPosition;
    }

    void RestoreLayout()
    {
        if (layoutCaptured)
        {
            if (leftEyeImage != null) leftEyeImage.rectTransform.anchoredPosition = leftEyePos;
            if (rightEyeImage != null) rightEyeImage.rectTransform.anchoredPosition = rightEyePos;
        }
        if (turnClock != null) { turnClock.Lift(0f); turnClock.SetSweep(-1f); }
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
        TurnCalled = false;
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

    // Beat 2: the clock rises to the middle first (the eye gets there before anything moves), then counts from → to with an
    // ease-out (fast first, the last instants slow down), a tick per change and a light going once round its face per instant
    IEnumerator TimeFlow(int fromInstant, int toInstant, System.Action<int> onTick)
    {
        flowed = turnClock != null && fromInstant >= 0 && toInstant > fromInstant;
        if (!flowed) yield break;

        turnClock.SetInstant(fromInstant);
        onTick?.Invoke(toInstant - fromInstant);
        yield return LiftClock(0f, 1f);

        int steps = toInstant - fromInstant, shown = 0;
        float dur = Mathf.Clamp(flowSecPerInstant * steps, flowMinDur, flowMaxDur);
        for (float elapsed = 0f; elapsed < dur; )
        {
            elapsed += Time.deltaTime;
            float run = EaseOut(Mathf.Clamp01(elapsed / dur)) * steps;
            int idx = Mathf.Min(steps, Mathf.FloorToInt(run + 1e-4f));
            turnClock.SetSweep(run);
            if (idx != shown)
            {
                shown = idx;
                Play(tickSfx, tickVolume);
                turnClock.SetInstant(fromInstant + idx);
                onTick?.Invoke(steps - idx);
            }
            yield return null;
        }
        turnClock.SetSweep(-1f);
        turnClock.SetInstant(toInstant);
    }

    IEnumerator LiftClock(float from, float to)
    {
        for (float elapsed = 0f; elapsed < liftDur; )
        {
            elapsed += Time.deltaTime;
            turnClock.Lift(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, elapsed / liftDur)));
            yield return null;
        }
        turnClock.Lift(to);
    }

    // Beat 3: the clock punches with a clunk; it stays up while the eyes open
    IEnumerator Land()
    {
        if (!flowed) yield break;
        Play(clunkSfx);
        for (float elapsed = 0f; elapsed < landDur; )
        {
            elapsed += Time.deltaTime;
            turnClock.Lift(1f, Vector2.zero, TurnClock.LiftScale * Mathf.Lerp(landPunchScale, 1f, EaseOut(Mathf.Clamp01(elapsed / landDur))));
            yield return null;
        }
    }

    // Beat 4: eyes fade in closed while rising; the clock moves up and waits above them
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
            if (flowed) turnClock.Lift(1f, clockWatchOffset * t, Mathf.Lerp(TurnClock.LiftScale, clockWatchScale, t));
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

    // Beat 6: the deciding team's eye glows and pulses; the clock's pointer turns to it (ClientVisualController reads TurnCalled)
    IEnumerator TurnCall(bool leftDecides)
    {
        TurnCalled = true;
        Image glow = leftDecides ? leftGlow : rightGlow;
        Color tint = leftDecides ? leftTint : rightTint;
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
            yield return null;
        }
    }

    // Beat 7, with the brighten: the clock flies home
    IEnumerator ClockHome()
    {
        for (float elapsed = 0f; elapsed < backgroundFadeDur; )
        {
            elapsed += Time.deltaTime;
            turnClock.Lift(1f - Mathf.SmoothStep(0f, 1f, elapsed / backgroundFadeDur), clockWatchOffset, clockWatchScale);
            yield return null;
        }
        turnClock.Lift(0f);
    }

    // -------------------------------------------------------
    // Sequence
    // -------------------------------------------------------

    /// <param name="leftActs">my team acts this instant (its eye opens)</param>
    /// <param name="rightActs">the enemy acts this instant</param>
    /// <param name="leftDecides">my team decides first (its eye glows, the clock points left)</param>
    /// <param name="onTick">called on every change of the clock's number, with the instants it still has to run</param>
    public IEnumerator PlayEyeSequence(bool leftActs, bool rightActs, bool leftDecides,
        InstantStatus myInstantStatus = null, InstantStatus enemyInstantStatus = null,
        int fromInstant = -1, int toInstant = -1, System.Action<int> onTick = null)
    {
        bool anyRealActor = leftActs || rightActs;
        bool willFlow = turnClock != null && fromInstant >= 0 && toInstant > fromInstant;

        // Ghost-only pause at initial Instant 0 (no real actors, no flow): keep board bright and eyes closed.
        if (!anyRealActor && !willFlow)
        {
            myInstantStatus?.UpdateInstantStatus(false);
            enemyInstantStatus?.UpdateInstantStatus(false);
            if (turnClock != null && toInstant >= 0) turnClock.SetInstant(toInstant);
            yield break;
        }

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

        if (!anyRealActor)
        {
            // Ghost-only step tick (e.g. Instant 0 -> 1 or Step-Debt 9 -> 10):
            // Flow TurnClock & StepPlates cleanly without surfacing/opening fake eyes!
            myInstantStatus?.UpdateInstantStatus(false);
            enemyInstantStatus?.UpdateInstantStatus(false);
            yield return TimeFlow(fromInstant, toInstant, onTick);
            yield return Land();
            if (flowed) yield return LiftClock(1f, 0f);
        }
        else
        {
            yield return BackgroundFades(true);                    // 1. dim, blur the sides
            yield return TimeFlow(fromInstant, toInstant, onTick); // 2. time flows
            yield return Land();                                    // 3. land
            yield return Surface(leftActs, rightActs);              // 4. eyes surface
            yield return OpenEyes(leftActs, rightActs);             // 5. acting eyes open
            myInstantStatus?.UpdateInstantStatus(leftActs);
            enemyInstantStatus?.UpdateInstantStatus(rightActs);
            yield return TurnCall(leftDecides);                     // 6. turn call (the deciding team always has ready units)
            if (flowed) StartCoroutine(ClockHome());                // 7. brighten, the clock flies home meanwhile
            yield return BackgroundFades(false);
        }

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
