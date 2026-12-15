using TMPro;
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
    [SerializeField] public GameObject hoverUnit;
    [SerializeField] public Animator UnitAnimator;
    [SerializeField] public Animator VFXAnimator;
    [SerializeField] public GameObject VFXSprite;
    [SerializeField] public GameObject UnitAura;

    [SerializeField] private TextMeshProUGUI stepText;
    [SerializeField] private UnitBar hpBar;
    [SerializeField] private UnitBar spBar;

    [Header("InitRefs")] //put here so notice when something is not initiallized
    private ClientMatchSession session;
    private ClientScene scene;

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
        spBar.Init(unitData.MaxSkillPoint, BarType.SkillPoint);
        FaceEnemySide();
        UpdateStepUI();
        UpdateBars();

        SyncPositionToCurrentSession();

        StartCoroutine(AutoUpdate());
        ApplyAnimationSpeed();
    }

    // Art faces right. The board is mirrored so my team is always on the left (ClientMapLoader),
    // so: my units face right, enemies face left. Enemies mirror body + hover marker + aura about the unit's
    // root axis (art is centred on x = 0 by SRPG/Normalize Unit Prefabs), so they flip in place.
    // Bars/text (UnitCanvas) and the VFX sprite (directional AtkLeft/AtkRight) are never mirrored.
    void FaceEnemySide()
    {
        if (session.IsMyUnit(unitId)) return;
        MirrorX(UnitAnimator != null ? UnitAnimator.transform : null);
        MirrorX(hoverUnit != null ? hoverUnit.transform : null);
        MirrorX(UnitAura != null ? UnitAura.transform : null);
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
        t.localScale = new Vector3(-Mathf.Abs(s.x), s.y, s.z);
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
        if (VFXAnimator != null)
            VFXAnimator.speed = UnitAnimationSpeed.Multiplier;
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
    public void UpdateBars()
    {
        if (session == null) return;
        UnitData data = session.GetUnitDataById(unitId);
        if (data == null || hpBar == null) return;
        hpBar.UpdateValue(data.CurrentHP, data.MaxHP);
        if (spBar != null)
            spBar.UpdateValue(data.CurrentSkillPoint, data.MaxSkillPoint);
    }

    public void NotifyEliminated()
    {
        if (hpBar != null)
            hpBar.SpawnEliminationPopupIfNeeded(transform.position + Vector3.up * 0.45f);
    }

    public void UpdateStepUI()
    {
        if (stepText == null) return;
        stepText.text = session.GetUnitDataById(unitId)?.CurrentStep.ToString();
        if (stepText.text == "0")
        {
            stepText.text = "";
        }
    }

    // -------------------------------------------------------
    // Safe Ally Hover Bounce (visual child localPosition.y ONLY — never touches root transform.position)
    // -------------------------------------------------------
    private Coroutine hoverBounceRoutine;
    private bool visualBaseYCaptured;
    private float visualBaseLocalY;

    public void PlayHoverBounce()
    {
        if (!isActiveAndEnabled || isResolvingAnimation) return;
        if (session != null && session.SyncState != SyncStateValue.Idle) return;

        Transform visualRoot = UnitAnimator != null ? UnitAnimator.transform : null;
        if (visualRoot == null) return;

        if (!visualBaseYCaptured)
        {
            visualBaseLocalY = visualRoot.localPosition.y;
            visualBaseYCaptured = true;
        }

        StopHoverBounce();
        hoverBounceRoutine = StartCoroutine(HoverBounceRoutine(visualRoot));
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

    private IEnumerator HoverBounceRoutine(Transform visualRoot)
    {
        const float duration = 0.12f;
        const float height = 0.11f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            if (visualRoot == null || isResolvingAnimation || (session != null && session.SyncState != SyncStateValue.Idle))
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