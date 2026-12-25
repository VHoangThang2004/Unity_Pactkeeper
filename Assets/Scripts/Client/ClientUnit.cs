using TMPro;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

/// <summary>
/// Visual representation of a unit. Wired to ClientMatchSession via Init().
/// Auto-update loop watches own UnitData entry in session — reacts automatically
/// when data changes (step count, position, hp, etc.). No one needs to call this directly.
/// </summary>
public class ClientUnit : MonoBehaviour
{
    [Header("Visuals")]
    [SerializeField] public Sprite unitImg;
    [SerializeField] public Animator UnitAnimator;
    [SerializeField] public GameObject UnitAura;

    [SerializeField] private UnitBar hpBar;

    [Header("InitRefs")] //put here so notice when something is not initiallized
    private ClientMatchSession session;
    private ClientScene scene;
    public StepPlate StepPlate { get; private set; } // part of the shared UnitCanvas prefab
    public RectTransform StepPlateRect => StepPlate != null ? StepPlate.transform as RectTransform : null;
    public RectTransform HpBarRect => hpBar != null ? hpBar.transform as RectTransform : null;
    private StepPopup stepPopup;                      // same
    private SkillPointBar spBar;                      // same
    private int lastStepTotal = -1;                   // -1 = nothing read yet
    private float previewStart;

    // -------------------------------------------------------
    // Data
    // -------------------------------------------------------

    public int unitId; // pointer to data in session

    public bool isResolvingAnimation = false; // can be fetched from afar
    public bool isAtBeforeSnapshot = false; // a mark that makes sure only 1 animation process is running for this unit only.

    // -------------------------------------------------------
    // Init (called by ClientSpawner)
    // -------------------------------------------------------

    public void Init(UnitData unitData, ClientMatchSession session, ClientScene scene)
    {
        this.session = session;
        this.scene = scene;
        if (unitData == null)
        {
            Debug.LogError("NULL data at initallizer, FATAL ERROR!!!!");
            return;
        }
        unitId = unitData.Id;
        //TODO in the future: data has list of active skillIds, link that onto buttons? Or let the visual controller link that on the main UI, for now using individual UIs
        if (session.IsMyUnit(unitId))
        {
            hpBar.Init(unitData.MaxHP, BarType.AllyHP);
        }
        else
        {
            hpBar.Init(unitData.MaxHP, BarType.EnemyHP);
        }
        FaceHome();
        StepPlate = GetComponentInChildren<StepPlate>(true);
        stepPopup = GetComponentInChildren<StepPopup>(true);
        spBar = GetComponentInChildren<SkillPointBar>(true);
        StepPlate?.SetTeam(session.IsMyUnit(unitId));
        UpdateStepUI();
        UpdateBars();

        SyncPositionToCurrentSession();

        StartCoroutine(AutoUpdate());
        ApplyAnimationSpeed();
    }

    // Art faces right. The board is mirrored so my team is always on the left (ClientMapLoader),
    // so: my units face right, enemies face left. Turning mirrors body + hover marker about the unit's
    // root axis (art is centred on x = 0 by SRPG/Normalize Unit Prefabs), so units turn in place.
    // The aura is a child of the body, so it flips with it.
    // Bars/text (UnitCanvas) are never mirrored.
    private bool facingRight = true;
    public bool FacingRight => facingRight;

    public void Face(bool right)
    {
        if (right == facingRight) return;
        facingRight = right;
        MirrorX(UnitAnimator != null ? UnitAnimator.transform : null);
    }

    /// <summary>A plain picture on the board, without a match (battle setup).</summary>
    public void ShowAsPreview(bool mine) => Face(mine);

    /// <summary>Turns toward a world position; straight up/down keeps the current facing.</summary>
    public void FaceToward(Vector3 worldPos)
    {
        float dx = worldPos.x - transform.position.x;
        if (Mathf.Abs(dx) > 0.01f) Face(dx > 0f);
    }

    /// <summary>Back to the resting direction: toward the enemy side.</summary>
    public void FaceHome() => Face(session.IsMyUnit(unitId));

    // -------------------------------------------------------
    // Body animation
    // -------------------------------------------------------
    /// <summary>Plays a body state from its start. Returns false if this unit doesn't have it (e.g. placeholder units only have Idle1).</summary>
    public bool PlayAnim(string state)
    {
        if (settleRoutine != null) StopCoroutine(settleRoutine); // a new action replaces the old one's follow-through
        settling = false;
        actionHash = 0;
        SetInFront(false);
        SetLunge(Vector3.zero);
        if (!HasAnim(state)) return false;
        UnitAnimator.Play(state, 0, 0f);
        return true;
    }

    private bool HasAnim(string state) =>
        state != null && UnitAnimator != null && UnitAnimator.HasState(0, Animator.StringToHash(state));

    /// <summary>The attack state for a target in that direction; a unit without that clip uses the closest one it has (null = none).</summary>
    public string AttackStateToward(Vector3 worldPos)
    {
        Vector3 d = worldPos - transform.position;
        string wanted = Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? "Attack" : d.y > 0f ? "AttackUp" : "AttackDown";
        return Array.Find(new[] { wanted, "Attack", "AttackDown", "AttackUp", "Cast" }, HasAnim);
    }

    private int actionHash;          // state started by PlayToHit, 0 = none
    private bool settling;           // its follow-through is still playing
    private Coroutine settleRoutine;

    /// <summary>When the last hit of the action started by PlayToHit comes, in seconds at 1x after its start.</summary>
    public float HitTime { get; private set; }

    private bool IsActionPlaying => actionHash != 0 && UnitAnimator.isActiveAndEnabled
        && UnitAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash == actionHash;

    /// <summary>
    /// Plays an action and calls `onHit` at each "Hit" event of its clip (drag the marker in the Animation window to retime
    /// the hit). The argument is true on the last hit; returns right after it. Follows the animator, so any speed works.
    /// `lunge` (world units) throws the body that far just before the first hit; WaitSettled brings it back.
    /// </summary>
    public IEnumerator PlayToHit(string state, Action<bool> onHit, Vector3 lunge = default)
    {
        if (!PlayAnim(state))
        {
            HitTime = 0.3f; // no clip: a short beat, then the hit
            yield return new WaitForSeconds(UnitAnimationSpeed.Duration(HitTime));
            onHit(true);
            yield break;
        }

        UnitAnimator.Update(0f); // enter the state now, so its clip can be read
        actionHash = Animator.StringToHash(state);
        AnimationClip clip = UnitAnimator.GetCurrentAnimatorClipInfo(0)[0].clip;
        float[] hits = Array.ConvertAll(Array.FindAll(clip.events, e => e.functionName == "Hit"), e => e.time);
        if (hits.Length == 0) hits = new[] { clip.length * 0.5f };
        HitTime = hits[^1] / UnitAnimator.GetCurrentAnimatorStateInfo(0).speed; // the Physician's cast state runs at 2x

        SetInFront(true); // until the action is over, so bars never cover the swing
        float lungeStart = Mathf.Max(0f, hits[0] - LungeInTime);
        for (int i = 0; i < hits.Length; i++)
        {
            float now;
            while (IsActionPlaying && (now = UnitAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime * clip.length) < hits[i])
            {
                float k = Mathf.InverseLerp(lungeStart, hits[0], now);
                SetLunge(lunge * (k * k)); // speeds up into the hit
                yield return null;
            }
            SetLunge(lunge);
            onHit(i == hits.Length - 1);
        }
    }

    private const float LungeInTime = 0.15f, LungeHoldTime = 0.12f, LungeBackTime = 0.25f; // seconds at 1x
    private const int InFrontOrder = 13; // unit bars are 11, VFX 14
    private Vector3 lungeOffset;
    private int bodyOrder;
    private bool inFront;

    // Moves only the body, so the bars stay on the unit's tile
    private void SetLunge(Vector3 worldOffset)
    {
        if (worldOffset == lungeOffset || UnitAnimator == null) return;
        UnitAnimator.transform.position += worldOffset - lungeOffset;
        lungeOffset = worldOffset;
    }

    /// <summary>Draws the body above every other unit and bar. PlayToHit turns it on for the length of the action.</summary>
    public void SetInFront(bool on)
    {
        if (on == inFront || UnitAnimator == null || !UnitAnimator.TryGetComponent(out SpriteRenderer body)) return;
        inFront = on;
        if (on) bodyOrder = body.sortingOrder;
        body.sortingOrder = on ? InFrontOrder : bodyOrder;
    }

    /// <summary>
    /// After PlayToHit: waits for the rest of the clip, at most `maxSeconds` (at 1x). A longer clip keeps playing
    /// on its own while the battle moves on. Either way the unit turns home once the clip is over.
    /// </summary>
    public IEnumerator WaitSettled(float maxSeconds)
    {
        settling = true;
        settleRoutine = StartCoroutine(Settle());
        for (float t = 0f; settling && t < UnitAnimationSpeed.Duration(maxSeconds); t += Time.deltaTime)
            yield return null;
    }

    private IEnumerator Settle()
    {
        Vector3 from = lungeOffset;
        if (from != Vector3.zero)
            for (float t = -LungeHoldTime; t < LungeBackTime; t += Time.deltaTime * UnitAnimationSpeed.Multiplier)
            {
                SetLunge(from * (1f - Mathf.SmoothStep(0f, 1f, t / LungeBackTime)));
                yield return null;
            }
        SetLunge(Vector3.zero);

        while (IsActionPlaying) yield return null;
        SetInFront(false);
        FaceHome();
        settling = false;
    }

    /// <summary>Plays the death clip to its end (its last frame is empty). The caller removes the unit afterwards.</summary>
    public IEnumerator PlayDeath()
    {
        isResolvingAnimation = true;
        if (UnitAura != null) UnitAura.SetActive(false);
        FadeBars(0f);
        if (!PlayAnim("Death")) yield break;

        UnitAnimator.Update(0f); // enter the state now, so its progress can be read
        // The null check covers the scene being torn down mid-clip
        while (this != null && UnitAnimator.isActiveAndEnabled && UnitAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)
            yield return null;
    }

    /// <summary>Walks to `end` facing the way it goes, in front of every bar, then rests. `seconds` is at 1x battle speed.</summary>
    public IEnumerator WalkTo(Vector3 end, float seconds)
    {
        isResolvingAnimation = true;
        Vector3 start = transform.position;
        FaceToward(end);
        PlayAnim("Walk");
        SetInFront(true);
        SetBarsMoving(true);

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / UnitAnimationSpeed.Duration(seconds);
            transform.position = Vector3.Lerp(start, end, t);
            yield return null;
        }

        PlayAnim("Idle1"); // also puts the body back behind the bars
        SetBarsMoving(false);
        FaceHome();
        isResolvingAnimation = false;
    }

    // -------------------------------------------------------
    // Flash: tint the body sprite to `color`, then fade back. VFX helper for skill visuals.
    // -------------------------------------------------------
    private SpriteRenderer bodyRenderer;
    private Color bodyBaseColor = Color.white;
    private Coroutine flashRoutine;

    public void Flash(Color color, float duration)
    {
        if (bodyRenderer == null)
        {
            bodyRenderer = UnitAnimator != null ? UnitAnimator.GetComponent<SpriteRenderer>() : null;
            if (bodyRenderer == null) return;
            bodyBaseColor = bodyRenderer.color; // captured once, so overlapping flashes never leave a tint behind
        }
        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(FlashRoutine(color, UnitAnimationSpeed.Duration(duration)));
    }

    IEnumerator FlashRoutine(Color color, float duration)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            bodyRenderer.color = Color.Lerp(color, bodyBaseColor, t / duration);
            yield return null;
        }
        bodyRenderer.color = bodyBaseColor;
        flashRoutine = null;
    }

    void MirrorX(Transform t)
    {
        if (t == null || t == transform) return; // never mirror the root (it carries the bars)
        Vector3 p = t.localPosition, s = t.localScale;
        t.localPosition = new Vector3(-p.x, p.y, p.z);
        t.localScale = new Vector3(-s.x, s.y, s.z);
    }

    void OnEnable()
    {
        UnitAnimationSpeed.Changed += ApplyAnimationSpeed;
        ApplyAnimationSpeed();
    }

    void OnDisable()
    {
        UnitAnimationSpeed.Changed -= ApplyAnimationSpeed;
        StopHoverBounce();
    }

    public void ApplyAnimationSpeed()
    {
        if (UnitAnimator != null)
            UnitAnimator.speed = UnitAnimationSpeed.Multiplier;
    }

    IEnumerator AutoUpdate()
    {
        while (true)
        {
            //an exception, does not affect the other processes
            UpdateStepUI();
            UpdateBars();

            yield return new WaitForSeconds(0.1f);
            //emergency sync: stop all animations and starts brute sync
            //sync only once, so that the resolve from other place can take place smoothly and uninterrupted
            if (session == null || scene == null || scene.movableTilemap == null)
                continue;

            UnitData currentData = session.GetUnitDataById(unitId);
            if (currentData == null)
                continue; // Unit was killed/removed from session snapshot; wait cleanly until ClientSpawner destroys this GameObject

            if (session.SyncState != SyncStateValue.Idle)
            {
                if (!isAtBeforeSnapshot)
                {
                    isAtBeforeSnapshot = true;
                    SyncPositionToCurrentSession(); // position is synced here because it only runs once (isBeforeSnapshot)
                }
                //ignores the part after if sync is not done (might be in resolving progress)
                continue;
            }

            isAtBeforeSnapshot = false; //gets here means syncing completed, flip this back so it can be reused in future syncs
            Vector3Int currentCellFromTransform = scene.movableTilemap.WorldToCell(transform.position);
            if (currentCellFromTransform != currentData.CurrentCell)
            {
                SyncPositionToCurrentSession();
            }

        }
    }

    // -------------------------------------------------------
    // UI
    // -------------------------------------------------------
    public const float FeetY = -0.31f; // feet line relative to the tile centre, set by SRPG/Normalize Unit Prefabs

    /// <summary>What the step plate shows right now.</summary>
    public (int step, int debt, bool canAct, int? preview) Steps { get; private set; }
    private (int points, int max, int progress, int needed)? skillPoints;
    private int? skillPointPreview;

    /// <summary>Shows this unit's steps and skill points on a second plate and bar (the info panel).</summary>
    public void ShowOn(StepPlate plate, SkillPointBar bar)
    {
        plate.Show(Steps.step, Steps.debt, Steps.canAct, Steps.preview);
        if (skillPoints is { } s) bar.Show(s.points, s.max, s.progress, s.needed);
        bar.Preview(skillPointPreview);
    }

    public void UpdateBars()
    {
        if (session == null || session.InstantsLeftToFlow > 0) return; // refills show once the clock has landed
        UnitData data = session.GetUnitDataById(unitId);
        if (data == null || hpBar == null) return;
        hpBar.UpdateValue(data.CurrentHP, data.MaxHP);
        if (spBar == null) return;
        // Any action breaks the recovery: the server starts counting from 0 again when this instant ends
        bool recovering = data.CurrentSkillPoint < data.MaxSkillPoint && !Array.Exists(data.SkillUsages ?? Array.Empty<SkillUsageData>(), u => u.UsageThisInstant > 0);
        var s = (data.CurrentSkillPoint, data.MaxSkillPoint, recovering ? data.ConsecutiveRegenInstants : -1, session.matchConfig.conseRegenCap);
        skillPoints = s;
        spBar.Show(s.Item1, s.Item2, s.Item3, s.Item4);
    }

    // Final blow: a killed unit vanishes from the session data, so nothing else ever sets its bar to 0
    public void DropHpToZero()
    {
        if (hpBar != null) hpBar.DropToZero();
    }

    private CanvasGroup barsGroup;
    private Coroutine barsFade;

    /// <summary>Fades the unit's bars (1 = normal), e.g. while a weapon swings across them.</summary>
    public void FadeBars(float alpha)
    {
        if (hpBar == null) return;
        if (barsGroup == null) barsGroup = hpBar.GetComponentInParent<Canvas>().gameObject.AddComponent<CanvasGroup>();
        if (barsFade != null) StopCoroutine(barsFade);
        barsFade = StartCoroutine(FadeBarsTo(alpha));
    }

    private const float MovingBarsAlpha = 0.3f;
    private const int BarsOrder = 11, MovingBarsOrder = 8; // bodies are 10, their aura 9

    /// <summary>
    /// While a unit moves its bars have nothing new to say (HP changes land afterwards): they fade, and slide under the units
    /// it passes, whose own bars stay readable.
    /// </summary>
    public void SetBarsMoving(bool on)
    {
        if (hpBar == null) return;
        FadeBars(on ? MovingBarsAlpha : 1f);
        hpBar.GetComponentInParent<Canvas>().sortingOrder = on ? MovingBarsOrder : BarsOrder;
    }

    private IEnumerator FadeBarsTo(float alpha)
    {
        while (!Mathf.Approximately(barsGroup.alpha, alpha))
        {
            barsGroup.alpha = Mathf.MoveTowards(barsGroup.alpha, alpha, Time.deltaTime * 3f);
            yield return null;
        }
    }

    public bool IsHpBarSettled => hpBar == null || hpBar.IsSettled;

    /// <summary>"-N" for steps taken away by a skill. Rising steps pop by themselves; falling ones are usually just the clock.</summary>
    public void PopSteps(int change) => stepPopup?.Play(change);

    public void UpdateStepUI()
    {
        UnitData data = session.GetUnitDataById(unitId);
        if (StepPlate == null || data == null) return;

        // Immobile / Training Dummy (> 100 steps): always show ∞ and never pop step numbers or count visually
        if (data.CurrentStep > StepPlate.InfiniteStepThreshold)
        {
            Steps = (data.CurrentStep, 0, false, null);
            StepPlate.Show(data.CurrentStep, 0, false, null);
            if (spBar != null) spBar.Preview(null);
            lastStepTotal = data.CurrentStep;
            return;
        }

        // While the big clock runs, this ticks down with it, from the steps shown before (a unit that had none stays ready)
        int timeLeft = session.InstantsLeftToFlow, step = data.CurrentStep;
        if (timeLeft > 0) step = Mathf.Max(step, Mathf.Min(step + timeLeft, lastStepTotal));
        if (step > 0) wasCounting = true;

        // Target locked: blink between the steps now and what they would be after confirming, new number first
        int total = data.CurrentStep + data.NextStep, after = session.StepsAfterConfirm(data);
        int? pointsAfter = session.SkillPointsAfterConfirm(data);
        if (after == total && pointsAfter == null) previewStart = Time.unscaledTime;
        bool showAfter = Mathf.Repeat(Time.unscaledTime - previewStart, 0.9f) < 0.55f;

        Steps = (step, data.NextStep, !session.HasUsedMainAction(data), showAfter && after != total ? after : null);
        StepPlate.Show(Steps.step, Steps.debt, Steps.canAct, Steps.preview);
        skillPointPreview = showAfter ? pointsAfter : null;
        if (spBar != null) spBar.Preview(skillPointPreview);
        if (timeLeft > 0) return;

        // Steps left + steps owed: only a decision raises it. Ticking lowers it, and debt turning into countdown leaves it equal.
        if (lastStepTotal >= 0 && total > lastStepTotal) stepPopup?.Play(total - lastStepTotal);
        lastStepTotal = total;
    }

    private bool wasCounting; // counted down since its last "ready" hop

    /// <summary>One small hop if this unit has just gone from counting down to ready.</summary>
    public void HopIfReady()
    {
        if (!wasCounting || session.GetUnitDataById(unitId) is not { CurrentStep: 0 }) return;
        wasCounting = false;
        Bounce(3f / PixelCanvas.PixelsPerTile / transform.lossyScale.y, UnitAnimationSpeed.Duration(0.26f), onlyWhileIdle: false);
    }

    // -------------------------------------------------------
    // Safe Ally Hover Bounce (visual child localPosition.y ONLY — never touches root transform.position)
    // -------------------------------------------------------
    private Coroutine hoverBounceRoutine;
    private bool visualBaseYCaptured;
    private float visualBaseLocalY;

    public void PlayHoverBounce()
    {
        if (session != null && session.SyncState != SyncStateValue.Idle) return;
        Bounce(0.11f, 0.12f, onlyWhileIdle: true);
    }

    private void Bounce(float height, float duration, bool onlyWhileIdle)
    {
        if (!isActiveAndEnabled || isResolvingAnimation) return;

        Transform visualRoot = UnitAnimator != null ? UnitAnimator.transform : null;
        if (visualRoot == null) return;

        if (!visualBaseYCaptured)
        {
            visualBaseLocalY = visualRoot.localPosition.y;
            visualBaseYCaptured = true;
        }

        StopHoverBounce();
        hoverBounceRoutine = StartCoroutine(HoverBounceRoutine(visualRoot, height, duration, onlyWhileIdle));
    }

    public void StopHoverBounce()
    {
        if (hoverBounceRoutine != null)
        {
            StopCoroutine(hoverBounceRoutine);
            hoverBounceRoutine = null;
        }

        Transform visualRoot = UnitAnimator != null ? UnitAnimator.transform : null;
        if (visualRoot != null && visualBaseYCaptured)
        {
            Vector3 lp = visualRoot.localPosition;
            lp.y = visualBaseLocalY;
            visualRoot.localPosition = lp;
        }
    }

    private IEnumerator HoverBounceRoutine(Transform visualRoot, float height, float duration, bool onlyWhileIdle)
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            if (visualRoot == null || isResolvingAnimation || (onlyWhileIdle && session != null && session.SyncState != SyncStateValue.Idle))
                break;

            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float offsetY = Mathf.Sin(t * Mathf.PI) * height;

            Vector3 lp = visualRoot.localPosition;
            lp.y = visualBaseLocalY + offsetY;
            visualRoot.localPosition = lp;
            yield return null;
        }

        if (visualRoot != null)
        {
            Vector3 lp = visualRoot.localPosition;
            lp.y = visualBaseLocalY;
            visualRoot.localPosition = lp;
        }

        hoverBounceRoutine = null;
    }

    // -------------------------------------------------------
    // Position
    // -------------------------------------------------------

    public void SyncPositionToCurrentSession()
    {
        StopHoverBounce();
        if (session == null || scene == null || scene.movableTilemap == null) return;
        UnitData data = session.GetUnitDataById(unitId);
        if (data == null) return;
        transform.position = scene.movableTilemap.GetCellCenterWorld(data.CurrentCell);
    }
    public void SyncPositionToTarget(Vector3Int cell)
    {
        transform.position = scene.movableTilemap.GetCellCenterWorld(cell);
    }

}