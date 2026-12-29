using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

public class ClientVisualController : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;

    [Header("Camera")]
    public ClientCameraController cameraController;


    [Header("UI Elements")]

    [Tooltip("Left bar — normal time (blue/green). Shown when waitDur > 0.")]
    [SerializeField] private Image myTimerBar;
    [Tooltip("Left bar — overtime (red). Shown when waitDur == 0 and overtimeDur > 0.")]
    [SerializeField] private Image myOvertimeBar;

    [Tooltip("Right bar — normal time (blue/green). Shown when it's enemy turn + waitDur > 0.")]
    [SerializeField] private Image enemyTimerBar;
    [Tooltip("Right bar — overtime (red). Shown when it's enemy turn + overtime.")]
    [SerializeField] private Image enemyOvertimeBar;

    [SerializeField] public GameObject waitButtonLayer;
    [SerializeField] public GameObject cancelButtonLayer;
    [SerializeField] private CanvasGroup confirmButtonCanvasGroup;


    [SerializeField] public GameObject ActionMenuUI;
    [SerializeField] public UnitInfoPanel UnitInfo;

    [SerializeField] public InstantStatus myInstantStatus;
    [SerializeField] public InstantStatus enemyInstantStatus;


    [SerializeField] private CanvasGroup[] OwnedReadyUnitCanvasGroup;
    [SerializeField] private Image[] OwnedReadyUnitIcon;
    [SerializeField] private CanvasGroup[] EnemyReadyUnitCanvasGroup;
    [SerializeField] private Image[] EnemyReadyUnitIcon;

    [Tooltip("The clock between the ready bars (SRPG/Setup Turn Clock): instant, match progress, who decides")]
    [SerializeField] private TurnClock turnClock;

    public TurnClock TurnClock => turnClock;
    public CanvasGroup ConfirmButtonCanvasGroup => confirmButtonCanvasGroup;
    public CanvasGroup[] OwnedReadyUnitCanvasGroups => OwnedReadyUnitCanvasGroup;
    public CanvasGroup[] EnemyReadyUnitCanvasGroups => EnemyReadyUnitCanvasGroup;

    private void Start()
    {
        AttachActionButtonTooltips();
    }

    private void AttachActionButtonTooltips()
    {
        if (waitButtonLayer != null)
        {
            var waitBtn = waitButtonLayer.GetComponentInChildren<Button>(true);
            GameObject waitGo = waitBtn != null ? waitBtn.gameObject : waitButtonLayer;
            RectTransform waitAnchor = waitGo.transform as RectTransform;
            UIHoverTooltipTrigger.Attach(
                waitGo,
                () => CombatTooltipBuilder.BuildWaitButtonTooltip(session, waitBtn, waitAnchor),
                delay: 0.06f,
                anchor: waitAnchor);
        }

        if (confirmButtonCanvasGroup != null)
        {
            var confirmBtn = confirmButtonCanvasGroup.GetComponentInChildren<Button>(true);
            GameObject confirmGo = confirmBtn != null ? confirmBtn.gameObject : confirmButtonCanvasGroup.gameObject;
            RectTransform confirmAnchor = confirmGo.transform as RectTransform;
            UIHoverTooltipTrigger.Attach(
                confirmGo,
                () =>
                {
                    // Sit above Cancel, not on it: the player may still change their mind
                    var cancel = cancelButtonLayer != null ? cancelButtonLayer.GetComponentInChildren<Button>() : null;
                    return CombatTooltipBuilder.BuildConfirmButtonTooltip(session, scene, confirmBtn,
                        cancel != null ? (RectTransform)cancel.transform : confirmAnchor);
                },
                delay: 0.06f,
                anchor: confirmAnchor);
        }

        if (cancelButtonLayer != null)
        {
            var cancelBtn = cancelButtonLayer.GetComponentInChildren<Button>(true);
            GameObject cancelGo = cancelBtn != null ? cancelBtn.gameObject : cancelButtonLayer;
            RectTransform cancelAnchor = cancelGo.transform as RectTransform;
            UIHoverTooltipTrigger.Attach(
                cancelGo,
                () => CombatTooltipBuilder.BuildCancelButtonTooltip(cancelAnchor),
                delay: 0.06f,
                anchor: cancelAnchor);
        }
    }




    // -------------------------------------------------------
    // State Change — controls visibility of UI elements
    // -------------------------------------------------------

    public void UpdateReadyUnitBar()
    {
        if (session.InstantsLeftToFlow > 0) return; // the clock hasn't landed yet
        // foreach (TeamData team in session.teams)
        // {
        //     bool hasUnitReady = false;
        //     foreach (int unitId in team.unitIds)
        //     {
        //         ClientUnit unit = scene.GetSceneUnitById(unitId);
        //         if (unit != null)
        //         {
        //             hasUnitReady = session.isUnitReady(unitId) || hasUnitReady;
        //         }
        //     }
        //     // team.isInstantEnded = false;
        //     team.isInstantEnded = team.isInstantEnded || !hasUnitReady;
        // }

        FillReadyQueue(OwnedReadyUnitCanvasGroup, OwnedReadyUnitIcon, session.ownedReadyUnitIds);
        FillReadyQueue(EnemyReadyUnitCanvasGroup, EnemyReadyUnitIcon, session.enemyReadyUnitIds);

        if (OwnedReadyUnitCanvasGroup != null && OwnedReadyUnitCanvasGroup.Length > 0 &&
            OwnedReadyUnitCanvasGroup[0] != null && OwnedReadyUnitCanvasGroup[0].transform.parent is RectTransform ownedParent)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(ownedParent);
        }
        if (EnemyReadyUnitCanvasGroup != null && EnemyReadyUnitCanvasGroup.Length > 0 &&
            EnemyReadyUnitCanvasGroup[0] != null && EnemyReadyUnitCanvasGroup[0].transform.parent is RectTransform enemyParent)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(enemyParent);
        }
    }

    private readonly Dictionary<CanvasGroup, StepPlate> queuePlates = new();

    private void FillReadyQueue(CanvasGroup[] slots, Image[] icons, List<int> unitIds)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            bool used = i < unitIds.Count;
            slots[i].alpha = used ? 1 : 0;
            slots[i].interactable = used;
            slots[i].blocksRaycasts = used;
            if (!used) continue;

            ClientUnit unit = scene.GetSceneUnitById(unitIds[i]);
            icons[i].sprite = unit?.unitImg;

            // Steps owed, at the bottom of the portrait: a copy of the unit's step plate. Nothing owed = clean portrait
            int debt = session.GetUnitDataById(unitIds[i])?.NextStep ?? 0;
            if (!queuePlates.TryGetValue(slots[i], out StepPlate plate))
            {
                if (unit == null || unit.StepPlate == null) continue;
                plate = queuePlates[slots[i]] = Instantiate(unit.StepPlate, slots[i].transform, false);
                var rt = (RectTransform)plate.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 4f);
                rt.localScale = Vector3.one * 3f; // 3 screen pixels per art pixel
                plate.SetTeam(session.IsMyUnit(unitIds[i]));
            }
            plate.gameObject.SetActive(debt > 0);
            plate.Show(step: 0, debt, canAct: true); // in the queue = ready
        }
    }

    // Time runs until the first unit gets ready, so next up = the smallest steps left + owed (all of them on a tie).
    // With a target locked it already shows who would be next after confirming.
    // While the clock runs, the pulse stays on the units it is running toward.
    private void UpdateNextUp()
    {
        if (session.units == null || session.InstantsLeftToFlow > 0) return;

        int smallest = int.MaxValue;
        foreach (UnitData unit in session.units)
        {
            int steps = session.StepsAfterConfirm(unit);
            if (steps > 0) smallest = Mathf.Min(smallest, steps);
        }

        foreach (ClientUnit sceneUnit in scene.GetAllSceneUnits())
        {
            if (sceneUnit == null || sceneUnit.StepPlate == null) continue;
            UnitData unit = session.GetUnitDataById(sceneUnit.unitId);
            sceneUnit.StepPlate.SetNextUp(unit != null && session.StepsAfterConfirm(unit) == smallest);
        }
    }

    private readonly Dictionary<int, ActiveEffectView[]> shownEffects = new(); // per unit id, as of the last look

    private readonly EffectTags effectTags = new();
    private void Update()
    {
        effectTags.Tick(Time.deltaTime);
        if (skillGlow != null) // the selected skill's glow breathes
            skillGlow.color = new Color(1f, 1f, 1f, 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 2f));
    }

    /// <summary>Waits until the statuses gained and lost so far have been shown (at most 5 s).</summary>
    public IEnumerator WaitForEffectTags()
    {
        ShowEffectChanges();
        for (float waited = 0f; effectTags.Playing && waited < 5f; waited += Time.deltaTime) yield return null;
    }

    // Compares every unit's statuses with the last look, so it catches them all: hits, skills, conversions, timers running out
    private void ShowEffectChanges()
    {
        // Timers that ran out show once the eye is gone: it still covers the board for a while after the clock has landed
        if (session.units == null || session.InstantsLeftToFlow > 0 || scene.eyesCanvasUI.IsPlaying) return;

        foreach (UnitData unit in session.units)
        {
            var now = unit.ActiveEffects ?? System.Array.Empty<ActiveEffectView>();
            bool known = shownEffects.TryGetValue(unit.Id, out var before);
            if (known && ReferenceEquals(before, now)) continue;
            shownEffects[unit.Id] = now;
            ClientUnit sceneUnit = scene.GetSceneUnitById(unit.Id);
            if (!known || sceneUnit == null || unit.CurrentHP <= 0) continue;

            var changes = new List<(Sprite from, Sprite to)>();
            var changedInto = new List<int>();
            foreach (var old in before)
            {
                if (Has(now, old.EffectId) || !scene.effectRegistry.Exists(old.EffectId)) continue;
                // Gone, but what it turns into is here: full Momentum became Charging Strike
                int into = System.Array.Find(scene.effectRegistry.Get(old.EffectId).relatedEffectIds, id => Has(now, id));
                changedInto.Add(into);
                changes.Add((Icon(old.EffectId), Icon(into)));
            }
            foreach (var effect in now)
                if (!Has(before, effect.EffectId, effect.Stacks) && !changedInto.Contains(effect.EffectId)) changes.Add((null, Icon(effect.EffectId)));

            changes.RemoveAll(change => change.from == null && change.to == null); // server-only effect, or no icon
            if (changes.Count > 0) effectTags.Add(sceneUnit, changes);
        }

        bool Has(ActiveEffectView[] effects, int id, int stacks = 1) => System.Array.Exists(effects, e => e.EffectId == id && e.Stacks >= stacks);
        Sprite Icon(int id) => scene.effectRegistry.Exists(id) ? scene.effectRegistry.Get(id).statusIcon : null;
    }

    public void UpdateVisualOnStateChange()
    {
        var state = scene?.clientInteractionSystem?.stateMachine?.currentState;
        ClearRange();
        RedrawRange();
        scene.InspectCard.Close();
        // scene.IsCenteringCell = false;
        scene.visualController.UpdateReadyUnitBar();

        if (state is UnitSelectedState)
        {
            ShowWaitButton(false);
            ShowCancelButton(true);
            ShowActionMenu(true);

            if (session.isTargetLocked)
            {
                Vector3Int x = session.CurrentTargetableCells.Find(cell => cell.x == session.currentPreviewCell.x && cell.y == session.currentPreviewCell.y);
                UnitData selectedUnit = session.GetUnitDataById(session.selectedUnitId);
                bool canCast = SkillAvailabilityChecker.Evaluate(session, scene, selectedUnit, session.currentSkillId).CanUse;
                ShowConfirmButton(x.z == 1 && session.isUnitReady(session.selectedUnitId) && canCast);
            }
            else
            {
                ShowConfirmButton(false);
            }
        }
        else if (state is NoneState)
        {
            ShowWaitButton(true);
            ShowCancelButton(false);
            ShowConfirmButton(false);
            ShowActionMenu(false);
            ActionMenuUI.SetActive(false);
        }
        else if (state is LockedInputState)
        {
            ShowWaitButton(false);
            ShowCancelButton(false);
            ShowConfirmButton(false);
            ShowActionMenu(false);
            ActionMenuUI.SetActive(false);
        }

        RefreshBottomSkillIndicator();
    }

    // -------------------------------------------------------
    // Range Display — dumb redraw from session data
    // -------------------------------------------------------

    public void RedrawRange()
    {
        bool isOwned = session.IsMyUnit(session.selectedUnitId);
        ClearRange();
        if (scene.rangeTilemap == null) return;

        var newTarget = new HashSet<Vector3Int>(session.CurrentTargetableCells);

        scene.rangeTilemap.ClearAllTiles();

        foreach (var cell in newTarget)
        {
            TileBase tile = (isOwned && cell.z == 1) ? scene.mapPrefab.rangeTileBase : scene.mapPrefab.enemyRangeTileBase;
            scene.rangeTilemap.SetTile(cell, tile);
            Debug.Log($"cell[{cell}] is set {(isOwned && cell.z == 1)}");
        }
    }
    public void ClearRange()
    {
        if (scene.rangeTilemap != null)
            scene.rangeTilemap.ClearAllTiles();
    }

    // -------------------------------------------------------
    //Center cell highlight
    // -------------------------------------------------------

    public void HighlightCell(Vector3Int cell)
    {
        scene.IsCenteringCell = true;
        scene.hoverHighlight.SetActive(true);
        scene.hoverHighlight.transform.position = scene.movableTilemap.GetCellCenterWorld(cell);
    }

    // -------------------------------------------------------
    // Button Visibility
    // -------------------------------------------------------

    public void ShowWaitButton(bool isShown)
    {
        waitButtonLayer.SetActive(session.IsMyTurn() && isShown && scene.clientInteractionSystem.decisionSpamRoutine == null);
    }

    public void ShowCancelButton(bool isShown)
    {
        cancelButtonLayer.SetActive(session.IsMyTurn() && isShown);
    }

    public Sprite noSkillIcon;
    [SerializeField] private GameObject skillIndicatorBottomPrefab;

    GameObject bottomSkillIndicator, skillNamePlate;
    Image skillGlow;
    Vector3 slotScale;

    public void ShowActionMenu(bool isShown)
    {
        if (isShown)
        {
            ActionMenuUI.SetActive(true);
            foreach (SkillSlotUI slot in ActionMenuUI.GetComponentsInChildren<SkillSlotUI>(true))
                slot.RefreshIcon();
            UnitInfo.Refresh();
        }
        else
        {
            ActionMenuUI.SetActive(false);
            HideBottomSkillIndicator();
        }
    }

    // The selected skill: its slot is a little bigger and higher, with a blue ring behind it that glows, and its name on top
    void RefreshBottomSkillIndicator()
    {
        if (skillIndicatorBottomPrefab == null || ActionMenuUI == null || !ActionMenuUI.activeInHierarchy)
        {
            HideBottomSkillIndicator();
            return;
        }

        SkillSlotUI[] slots = ActionMenuUI.GetComponentsInChildren<SkillSlotUI>(true);
        SkillSlotUI selected = session.currentSkillId > 0 ? System.Array.Find(slots, slot => slot.BoundSkillId == session.currentSkillId) : null;

        foreach (SkillSlotUI slot in slots)
        {
            var root = (RectTransform)slot.transform.parent;
            if (slotScale == Vector3.zero) slotScale = root.localScale;
            root.localScale = slotScale * (slot == selected ? 1.04f : 1f);
            root.pivot = new Vector2(0.5f, slot == selected ? 0.32f : 0.5f); // growing from a low point lifts it about 8 px; the layout group keeps this
        }
        var panel = (RectTransform)slots[0].transform.parent.parent;
        LayoutRebuilder.ForceRebuildLayoutImmediate(panel);

        if (selected == null)
        {
            HideBottomSkillIndicator();
            return;
        }

        if (bottomSkillIndicator == null)
        {
            bottomSkillIndicator = Instantiate(skillIndicatorBottomPrefab, panel);
            skillNamePlate = bottomSkillIndicator.transform.GetChild(0).gameObject;
            skillNamePlate.transform.SetParent(panel, false);
            skillGlow = bottomSkillIndicator.transform.GetChild(0).GetComponent<Image>();
            bottomSkillIndicator.transform.SetAsFirstSibling(); // ring behind the slots, so the lock stays readable
            skillNamePlate.transform.SetAsLastSibling(); // name in front
        }

        var slotRoot = (RectTransform)selected.transform.parent;
        Vector3 center = slotRoot.TransformPoint(slotRoot.rect.center);
        bottomSkillIndicator.transform.position = center;
        skillNamePlate.transform.position = center;
        skillNamePlate.transform.localPosition += Vector3.up * 109f; // the ring's top rim
        skillNamePlate.GetComponentInChildren<TMPro.TMP_Text>(true).text = scene.skillLibrary.Get(session.currentSkillId).skillName;
        bottomSkillIndicator.SetActive(true);
        skillNamePlate.SetActive(true);
    }

    void HideBottomSkillIndicator()
    {
        if (bottomSkillIndicator == null) return;
        bottomSkillIndicator.SetActive(false);
        skillNamePlate.SetActive(false);
    }

    public void ShowConfirmButton(bool isShown)
    {
        bool show = session.IsMyTurn() && isShown;
        confirmButtonCanvasGroup.alpha = show ? 1f : 0f;
        confirmButtonCanvasGroup.interactable = show;
        confirmButtonCanvasGroup.blocksRaycasts = show;
    }

    //-------------------------------------------------------
    // The server's log lines: they drive the auras and the eyes (the battle log has its own data: BattleLog.cs)
    //_______________________________________________________
    private string[] prevLogs = new string[0];

    private void ProcessAura(TimelineData timeline)
    {
        if (timeline.timelinelog == null || timeline.timelinelog.Length == 0)
        {
            Debug.LogWarning("[ProcessAura] timelinelog is null or empty.");
            return;
        }

        foreach (ClientUnit clientUnit in scene.spawnedUnits)
            if (clientUnit.UnitAura != null) clientUnit.UnitAura.SetActive(false);

        // This instant's queued attacks have already landed: the log still lists them, but nobody is waiting to strike
        if (session.DelayedResolvedInstant == timeline.currentInstant) return;
        session.DelayedResolvedInstant = -1;

        for (int i = timeline.timelinelog.Length - 1; i >= 0; i--)
        {
            string log = timeline.timelinelog[i];
            Debug.Log($"[ProcessAura] log[{i}]: {log}");

            if (log.Contains("paused"))
            {
                Debug.Log($"[ProcessAura] Hit paused at [{i}], stopping.");
                return;
            }

            if (!log.Contains("SID")) continue;

            int searchFrom = 0;
            int unitId = -1;
            int skillId = -1;

            while (searchFrom < log.Length)
            {
                int linkStart = log.IndexOf("\"ID ", searchFrom);
                if (linkStart < 0) break;

                int linkEnd = log.IndexOf('"', linkStart + 1);
                if (linkEnd < 0) break;

                string linkContent = log.Substring(linkStart + 1, linkEnd - linkStart - 1);
                Debug.Log($"[ProcessAura] linkContent: '{linkContent}'");

                if (linkContent.Contains("SID"))
                {
                    string[] parts = linkContent.Split(' ');
                    if (parts.Length >= 4 &&
                        int.TryParse(parts[1], out unitId) &&
                        int.TryParse(parts[3], out skillId))
                    {
                        Debug.Log($"[ProcessAura] Parsed unitId={unitId} skillId={skillId}");
                        break;
                    }
                    else
                        Debug.LogWarning($"[ProcessAura] Failed to parse from '{linkContent}' parts={parts.Length}");
                }

                searchFrom = linkEnd + 1;
            }

            if (unitId < 0 || skillId < 0)
            {
                Debug.LogWarning($"[ProcessAura] Could not parse unitId/skillId from log: {log}");
                continue;
            }

            var skill = scene.skillLibrary.Get(skillId);
            if (skill == null)
            {
                Debug.LogWarning($"[ProcessAura] Skill {skillId} not found.");
                continue;
            }

            bool hasNonInstant = false;
            foreach (var eId in skill.effectIds)
            {
                var effect = scene.effectRegistry.Get(eId);
                if (effect != null && effect.InstantType == InstantType.NonInstant)
                {
                    hasNonInstant = true;
                    break;
                }
            }

            Debug.Log($"[ProcessAura] skillId={skillId} hasNonInstant={hasNonInstant}");

            if (!hasNonInstant) continue;

            var clientUnit = scene.GetSceneUnitById(unitId);
            if (clientUnit == null)
            {
                Debug.LogWarning($"[ProcessAura] ClientUnit {unitId} not found in scene.");
                continue;
            }

            Debug.Log($"[ProcessAura] Activating aura for unit {unitId}.");
            clientUnit.UnitAura?.SetActive(true);
        }
    }

    public IEnumerator ApplyLogs(TimelineData timeline, int fromInstant = -1)
    {
        ProcessAura(timeline);
        bool logsChanged = prevLogs.Length != timeline.timelinelog.Length;
        if (!logsChanged)
        {
            for (int i = 0; i < Mathf.Min(prevLogs.Length, timeline.timelinelog.Length); i++)
            {
                if (!prevLogs[i].Equals(timeline.timelinelog[i]))
                {
                    logsChanged = true;
                }
            }
        }
        string lastLog = timeline.timelinelog.Length > 0 ? timeline.timelinelog[timeline.timelinelog.Length - 1] : "";
        Debug.Log($"[ClientVisualController] last log: {lastLog} Losgs changed: {logsChanged}");
        if (!logsChanged)
        {
            // Time moved on without a new pause: the last instant is over, let the clock reach it
            if (fromInstant >= 0 && timeline.currentInstant > fromInstant)
                yield return scene.eyesCanvasUI.PlayEyeSequence(false, false, false, fromInstant: fromInstant, toInstant: timeline.currentInstant, onTick: OnClockTick, timeUp: true);
            yield break; // no change in logs, skip rest of the sequence
        }

        prevLogs = timeline.timelinelog.Clone() as string[];

        Debug.Log($"Logs changed, checking for state changes...You ended? {session.GetOwnedTeamData().isInstantEnded} Enemy ended? {session.GetEnemyTeamData().isInstantEnded}");

        if (lastLog.Contains("paused"))
        {
            Debug.Log($"Timeline paused, playing eye sequence (time flowed {fromInstant} → {timeline.currentInstant})");
            yield return scene.eyesCanvasUI.PlayEyeSequence(!session.GetOwnedTeamData().isInstantEnded, !session.GetEnemyTeamData().isInstantEnded, session.IsMyTurn(),
                myInstantStatus, enemyInstantStatus, fromInstant, timeline.currentInstant, OnClockTick);
        }
        else
        {
            int commandedTeam = ExtractTeamFromLog(lastLog);
            if (commandedTeam >= 0 && fromInstant >= 0) turnClock?.Park(); // a decision: the pointer waits at the top until it has played out
            if (session.GetTeamDataById(commandedTeam)?.isInstantEnded == true)
            {
                // Mid-instant: only the small top eye blinks — the full-screen eye is reserved for a new paused instant
                Debug.Log($"Instant ended for team {commandedTeam}, blinking small eye. My team: {session.GetMyTeam()}");
                if (commandedTeam == session.GetMyTeam())
                    yield return myInstantStatus.Blink(!session.GetOwnedTeamData().isInstantEnded);
                else
                    yield return enemyInstantStatus.Blink(!session.GetEnemyTeamData().isInstantEnded);
            }

        }
    }

    // The board keeps time with the big clock
    private void OnClockTick(int instantsLeft)
    {
        session.InstantsLeftToFlow = instantsLeft;
        foreach (ClientUnit unit in scene.spawnedUnits)
        {
            unit.UpdateStepUI();
            unit.UpdateBars();
        }
        if (instantsLeft == 0) UpdateReadyUnitBar();
    }

    private int ExtractTeamFromLog(string log)
    {
        if (log.StartsWith("Team 0"))
            return 0;
        if (log.StartsWith("Team 1"))
            return 1;
        return -1;
    }

    // -------------------------------------------------------
    // UI Loop — data only, dumb updates every tick
    // -------------------------------------------------------

    public void StartUILoop()
    {
        shownEffects.Clear();
        TargetMarker.Create(session, scene);
        StartCoroutine(UILoop());
    }

    private bool turnFlip = false;
    private int lastOvertimeTickSecond = -1;

    IEnumerator UILoop()
    {
        while (true)
        {
            // The pointer goes in while time flows (or is about to: both teams are done) and comes out at the pause sequence's turn call
            if (turnClock != null)
            {
                bool bothDone = session.GetOwnedTeamData()?.isInstantEnded == true && session.GetEnemyTeamData()?.isInstantEnded == true;
                bool someoneDecides = session.Timeline.isPaused && session.InstantsLeftToFlow == 0 && !bothDone
                    && (scene.eyesCanvasUI == null || !scene.eyesCanvasUI.IsPlaying || scene.eyesCanvasUI.TurnCalled);
                turnClock.Show(session.Timeline.currentInstant - session.InstantsLeftToFlow, session.Timeline.maxInstant,
                    someoneDecides ? session.IsMyTurn() : (bool?)null, busy: session.SyncState != SyncStateValue.Idle);
            }

            UpdateNextUp();
            ShowEffectChanges();

            // Turn flip — update button visibility on turn change
            bool isMyTurn = session.IsMyTurn();

            // ── Timebars ──────────────────────────────────────────────────────
            // Chỉ hiện timebar của bên đang đến lượt, ẩn bên còn lại.
            // Mỗi bên có 2 bar: normalBar (xanh, khi waitDur > 0)
            //                   overtimeBar (đỏ, khi waitDur == 0)

            var timerBar        = isMyTurn ? myTimerBar        : enemyTimerBar;
            var overtimeBar     = isMyTurn ? myOvertimeBar     : enemyOvertimeBar;
            var otherTimerBar   = isMyTurn ? enemyTimerBar     : myTimerBar;
            var otherOvertimeBar= isMyTurn ? enemyOvertimeBar  : myOvertimeBar;

            bool isInOvertime = session.waitDur <= 0;

            // Bar của người đang đến lượt
            if (timerBar != null)
            {
                timerBar.enabled    = !isInOvertime;
                timerBar.fillAmount = !isInOvertime && session.maxWaitDur > 0
                    ? (float)session.waitDur / session.maxWaitDur
                    : 0f;
            }
            if (overtimeBar != null)
            {
                overtimeBar.enabled    = isInOvertime;
                overtimeBar.fillAmount = isInOvertime && session.maxOvertimeDur > 0
                    ? (float)session.overtimeDur / session.maxOvertimeDur
                    : 0f;
            }

            if (isMyTurn && isInOvertime && session.Timeline.isPaused && session.SyncState == SyncStateValue.Idle
                && session.overtimeDur > 0 && session.overtimeDur <= 5)
            {
                if (lastOvertimeTickSecond != session.overtimeDur)
                {
                    lastOvertimeTickSecond = session.overtimeDur;
                    if (AudioManager.Instance != null)
                        AudioManager.Instance.PlayCombat(CombatSfxType.OvertimeTick);
                }
            }
            else if (!isInOvertime || !isMyTurn)
            {
                lastOvertimeTickSecond = -1;
            }

            // Bar của người không đến lượt — ẩn cả 2
            if (otherTimerBar    != null) { otherTimerBar.enabled    = false; otherTimerBar.fillAmount    = 0f; }
            if (otherOvertimeBar != null) { otherOvertimeBar.enabled = false; otherOvertimeBar.fillAmount = 0f; }

            if (turnFlip != isMyTurn)
            {
                UpdateVisualOnStateChange();
                turnFlip = isMyTurn;
            }

            // Range + shadow — redraw every tick if unit selected
            if (scene?.clientInteractionSystem?.stateMachine?.currentState is UnitSelectedState)
            {
                // Update confirm button based on target lock
                // RedrawRange();
                if (session.isTargetLocked)
                {
                    Vector3Int x = session.CurrentTargetableCells.Find(cell => cell.x == session.currentPreviewCell.x && cell.y == session.currentPreviewCell.y);
                    ShowConfirmButton(x.z == 1 && session.isUnitReady(session.selectedUnitId));
                }
                else
                {
                    ShowConfirmButton(false);
                }

            }

            yield return new WaitForSeconds(0.1f);
        }
    }
}