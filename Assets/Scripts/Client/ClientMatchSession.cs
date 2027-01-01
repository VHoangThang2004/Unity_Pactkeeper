using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public enum SyncStateValue
{
    Uninitialized = -1,
    Idle = 0,
    Syncing = 2,
    Resolving = 3
}

public class ClientMatchSession : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] public MapRegistry mapRegistry;
    [SerializeField] private ClientScene scene;

    // -------------------------------------------------------
    // Sync State Machine
    // -------------------------------------------------------
    public SyncStateValue SyncState { get; private set; } = SyncStateValue.Uninitialized;
    public bool IsSceneSyncing => scene.syncMachine.IsSyncing;

    private const float SCENE_SYNC_TIMEOUT = 60f;
    private const float RESOLVE_SYNC_TIMEOUT = 30f;
    private const float HP_BAR_TIMEOUT = 2f; // safety cap: a stuck bar never freezes the battle

    // -------------------------------------------------------
    // Token System
    // -------------------------------------------------------
    public int PendingToken = -1;
    public int CurrentToken = -1;
    public int CompletedResolveCount { get; private set; } = 0;
    [Tooltip("Calm look at the board (HP, steps) after an instant is over, before the clock runs on")]
    [SerializeField] private float timeFlowHold = 1f;
    [SerializeField] private float preResolveBuffer = 0.5f; // pause between the eye/log update and the resolve replay

    /// <summary>
    /// Instants the big clock still has to run through. The data is already at the new instant, so until this is 0 the board
    /// shows earlier numbers: steps tick down with the clock; bars and the ready queue wait for it to land.
    /// </summary>
    public int InstantsLeftToFlow { get; set; }

    public BattleLog BattleLog { get; private set; }

    public bool ResistInteractionState() => SyncState != SyncStateValue.Idle;
    public bool MaintainInteractionState() => SyncState == SyncStateValue.Idle;

    // -------------------------------------------------------
    // Game Data
    // -------------------------------------------------------
    public int CurrentTeamTurn { get; private set; } = -1;
    public List<UnitData> units = new List<UnitData>();
    public List<TeamData> teams = new List<TeamData>();
    public List<int> ownedReadyUnitIds = new List<int>();
    public List<int> enemyReadyUnitIds = new List<int>();

    // -------------------------------------------------------
    // Map
    // -------------------------------------------------------

    [Header("Config")]
    public MatchConfig matchConfig;
    public string MapId { get; private set; }
    public GridMapAsset MapAsset { get; private set; }
    public GridMap Map { get; private set; }

    // -------------------------------------------------------
    // Timeline
    // -------------------------------------------------------
    public TimelineData Timeline { get; private set; }

    // -------------------------------------------------------
    // Decision Data
    // -------------------------------------------------------
    public DecisionRequestData LastDecisionRequest { get; private set; }
    public int waitDur = 0;
    public int maxWaitDur = 0;
    public int overtimeDur = 0;
    public int maxOvertimeDur = 0;

    // -------------------------------------------------------
    // Resolve + Secret
    // -------------------------------------------------------
    public ResolveData LastResolve { get; private set; }
    public SecretData LastSecret { get; private set; }

    // -------------------------------------------------------
    // Interaction State
    // -------------------------------------------------------
    public int selectedUnitId { get; set; } = -1;
    public Vector3Int currentCellMouseOn { get; set; } = default;
    public Vector3Int currentPreviewCell { get; set; } = default;
    public bool isTargetLocked { get; set; } = false;

    // Click twice: the first click on a tile aims, a second one on the same tile gives the order,
    // but only after ConfirmDelay, so a nervous double click never does
    public const float ConfirmDelay = 0.5f;
    public float TargetClickedAt { get; set; } = -1f; // unscaled time, -1 = the game aimed by itself, no click yet
    public float ConfirmProgress => TargetClickedAt < 0f ? 0f : Mathf.Clamp01((Time.unscaledTime - TargetClickedAt) / ConfirmDelay);
    public bool IsAimedByClick(Vector3Int cell) => isTargetLocked && TargetClickedAt >= 0f && cell.x == currentPreviewCell.x && cell.y == currentPreviewCell.y;

    // -------------------------------------------------------
    // Pattern Preview Data
    // -------------------------------------------------------
    public List<Vector3Int> CurrentTargetableCells { get; set; } = new List<Vector3Int>();
    public List<Vector3Int> CurrentAoECells { get; set; } = new List<Vector3Int>();

    public void ClearPatternData()
    {
        CurrentTargetableCells.Clear();
        CurrentAoECells.Clear();
        isTargetLocked = false;
    }

    public int currentSkillId = -1;
    readonly Dictionary<int, int> chosenSkillByUnit = new Dictionary<int, int>();

    public void SetChosenSkill(int unitId, int skillId)
    {
        if (unitId < 0 || skillId <= 0)
            return;
        chosenSkillByUnit[unitId] = skillId;
    }

    public bool TryGetChosenSkill(int unitId, out int skillId)
    {
        return chosenSkillByUnit.TryGetValue(unitId, out skillId) && skillId > 0;
    }
    public bool isOnCell { get; set; } = false;

    // -------------------------------------------------------
    // Snapshot Apply
    // -------------------------------------------------------

    public IEnumerator ApplySnapshot(
        SessionSnapshotData before,
        ResolveData resolve,
        SecretData secret,
        DecisionRequestData decision,
        int token)
    {
        if (SyncState != SyncStateValue.Idle && SyncState != SyncStateValue.Uninitialized)
        {
            Debug.LogWarning($"[ClientMatchSession] ApplySnapshot called during {SyncState}, ignoring");
            yield break;
        }

        // Where time stood before this snapshot (the "time flows" beat rolls from here). First snapshot = nothing to roll from.
        int fromInstant = SyncState == SyncStateValue.Uninitialized ? -1 : Timeline.currentInstant;

        SyncState = SyncStateValue.Syncing;
        PendingToken = token;

        if (PendingToken > CurrentToken)
            scene.clientInteractionSystem.StopDecisionSpam();

        int instantsToFlow = fromInstant >= 0 && before.HasTimeline ? Mathf.Max(0, before.Timeline.currentInstant - fromInstant) : 0;
        if (instantsToFlow > 0) // before the new data, so the board still shows how the last instant ended
        {
            BattleLog?.CancelWaiting();
            yield return new WaitForSeconds(timeFlowHold);
            yield return scene.visualController.WaitForEffectTags();
        }

        if (before.HasMapId) LoadMapData(before.MapId);
        InstantsLeftToFlow = instantsToFlow;
        ApplyFullSnapshot(before);

        LastResolve = resolve;
        LastSecret = secret;

        StartCoroutine(scene.syncMachine.RequestSync());
        yield return WaitForSceneSyncWithTimeout(SCENE_SYNC_TIMEOUT);
        Debug.Log($"[ClientMatchSession] Initial sync completed for snapshot token {token}");

        ApplyDecisionRequest(decision);
        scene.visualController.UpdateReadyUnitBar();

        if (BattleLog == null)
        {
            BattleLog = new BattleLog(this, scene);
            BattleLog.ReadHistory(before.Timeline.events);
        }
        BattleLog.ReadOrders();
        yield return scene.visualController.ApplyEvents(before.Timeline, fromInstant);
        InstantsLeftToFlow = 0; // also when no clock was shown
        foreach (ClientUnit unit in scene.spawnedUnits) unit.HopIfReady(); // the board is bright again
        Debug.Log($"[ClientMatchSession] Logs applied for snapshot token {token}");

        if (resolve.HasResolve)
        {
            yield return new WaitForSeconds(preResolveBuffer); // breathing room after the eye/log update so the player can follow
            Debug.Log($"[ClientMatchSession] Starting resolve replay for snapshot token {token}");
            yield return ResolveReplay();
        }

        LastResolve = default;
        CurrentToken = PendingToken;
        SyncState = SyncStateValue.Idle;
        scene.controller?.bridge?.VisualsDoneServerRpc(CurrentToken); // server waits for this before moving on
        if (TutorialContext.IsGuidedBattleTutorial)
            scene.clientInteractionSystem?.ForceLockedInputState();
        else
            scene.clientInteractionSystem?.ForceNoneState();
        scene.visualController?.UpdateReadyUnitBar();
        scene.visualController?.UpdateVisualOnStateChange();
        scene.loadingScreen.Hide();
        scene.controller?.OnBoardReady();
    }

    private IEnumerator WaitForSceneSyncWithTimeout(float timeout)
    {
        float elapsed = 0f;
        while (IsSceneSyncing && elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (elapsed >= timeout)
        {
            Debug.LogError($"[ClientMatchSession] Scene sync timeout ({timeout}s)! Force-resetting to idle.");
            scene.syncMachine.ForceReset();
            SyncState = SyncStateValue.Idle;
        }
    }


    void ApplyFullSnapshot(SessionSnapshotData snap)
    {
        if (snap.HasCurrentTeamTurn) CurrentTeamTurn = snap.CurrentTeamTurn;
        if (snap.HasTeams) teams = snap.Teams ?? new List<TeamData>();
        if (snap.HasUnits && snap.Units != null)
        {
            units.RemoveAll(u => !snap.Units.Exists(s => s.Id == u.Id));
            // scene.spawnedUnits.RemoveAll(s => !snap.Units.Exists(u => u.Id == s.unitId));
            foreach (var unit in snap.Units)
            {
                int index = units.FindIndex(u => u.Id == unit.Id);
                if (index == -1) units.Add(unit);
                else units[index] = unit;
            }
        }
        if (snap.HasTimeline)
            Timeline = snap.Timeline;

        Debug.Log($"[ClientMatchSession] Full snapshot applied. TeamTurn:{CurrentTeamTurn}, Units:{units.Count}, Timeline Instant:{Timeline.currentInstant}");
    }


    // -------------------------------------------------------
    // Resolve Replay
    // -------------------------------------------------------

    IEnumerator ResolveReplay()
    {
        if (!LastResolve.HasResolve) yield break;
        if (LastResolve.ResolveResults == null) yield break;

        SyncState = SyncStateValue.Resolving;
        var viewBeforeReplay = scene.cameraController.GetView(); // calm return here once the replay is done

        foreach (var result in LastResolve.ResolveResults)
        {
            yield return scene.visualController.WaitForEffectTags(); // what the last one changed

            // Play visual
            var effectVisual = scene.effectRegistry.Get(result.EffectId);

            // The caster's aura would distract from its own animation; everyone else keeps theirs until they act
            GameObject casterAura = scene.GetSceneUnitById(result.SourceUnitId)?.UnitAura;
            bool casterAuraWasOn = casterAura != null && casterAura.activeSelf;
            if (casterAuraWasOn) casterAura.SetActive(false);
            bool isQueuedEffect = effectVisual != null && effectVisual.InstantType == InstantType.NonInstant;

            resultLanded = false;
            if (effectVisual != null && effectVisual.resolveDuration > 0f)
            {
                Debug.Log($"[Session] Started resolving effect {effectVisual.effectId}");
                yield return effectVisual.Replay(result, scene, this);
                Debug.Log($"[Session] Ended resolving effect {effectVisual.effectId}");
            }

            LandImpact(result); // does nothing if the visual already landed it on its impact frame
            yield return new WaitWhile(() => Time.time < missedUntil);

            // Let the hit land on the HP bar before anything else happens (killed units are removed by the sync below)
            yield return WaitForHpBars();
            yield return PlayDeaths();

            // Sync scene with timeout
            SyncState = SyncStateValue.Syncing;
            yield return scene.syncMachine.RequestSync();
            SyncState = SyncStateValue.Resolving;

            // An instant skill (e.g. a move) doesn't use up the queued attack, so its aura comes back
            if (casterAuraWasOn && !isQueuedEffect && casterAura != null) casterAura.SetActive(true);
        }
        yield return new WaitForSeconds(0.15f); // small buffer to ensure all visuals are done before allowing interaction/syncing new packs
        yield return scene.cameraController.ReturnTo(viewBeforeReplay); // input unlocks only after the camera has settled back
        CompletedResolveCount++;
    }

    private float missedUntil; // "Missed" is in view
    private bool resultLanded; // the result being replayed has already been applied

    /// <summary>
    /// Applies a result's data: HP bars and numbers react at once. An effect's Replay calls it on its impact frame;
    /// effects without one get it when their Replay ends. Read pre-hit data (GetUnitDataAt…) before calling this.
    /// Killed units stay in the scene until the sync that follows the replay.
    /// </summary>
    public void LandImpact(ResolveResult result)
    {
        if (resultLanded) return;
        resultLanded = true;

        // Snapshot active passive/status effects before applying resolve data to detect passive procs
        bool isDirectBuffCast = scene.effectRegistry.Get(result.EffectId) is ApplyBuffEffectVisual;
        var preProcStacks = CapturePassiveEffectStacks();
        var unitsBefore = new List<UnitData>(units);

        // Apply data
        if (result.Partial.HasMapId && result.Partial.HasTeams &&
            result.Partial.HasUnits && result.Partial.HasTimeline)
            ApplyFullSnapshot(result.Partial);
        else
            ApplyPartialSnapshot(result.Partial);

        RefreshAllSceneUnitBars();
        BattleLog?.Land(result, unitsBefore);
        if (BattleLog?.MissedAt is Vector3Int missed)
        {
            FloatingCombatText.Spawn(scene.movableTilemap.GetCellCenterWorld(missed), 0, false, gameObject.scene, scene.visualController.WordFont, "Missed");
            missedUntil = Time.time + FloatingCombatText.DamageDuration;
        }

        if (!isDirectBuffCast && HasNewPassiveProc(preProcStacks) && AudioManager.Instance != null)
            AudioManager.Instance.PlayCombat(CombatSfxType.PassiveProc, 0.85f);
    }

    void ApplyPartialSnapshot(SessionSnapshotData partial)
    {
        if (partial.HasCurrentTeamTurn) CurrentTeamTurn = partial.CurrentTeamTurn;
        if (partial.HasTeams && partial.Teams != null) teams = partial.Teams;
        if (partial.HasUnits && partial.Units != null)
            foreach (var unit in partial.Units)
            {
                int index = units.FindIndex(u => u.Id == unit.Id);
                if (index == -1) units.Add(unit);
                else units[index] = unit;
                Debug.Log($"[Session] ResolveData unit: ID{unit.Id}-UID{unit.UId}-HP{unit.CurrentHP}");
            }
        if (partial.HasTimeline)
            Timeline = partial.Timeline;
    }

    private void RefreshAllSceneUnitBars()
    {
        if (scene == null) return;
        var sceneUnits = scene.GetAllSceneUnits();
        if (sceneUnits == null) return;
        for (int i = 0; i < sceneUnits.Count; i++)
        {
            if (sceneUnits[i] == null) continue;
            if (GetUnitDataById(sceneUnits[i].unitId) == null)
                sceneUnits[i].DropHpToZero(); // killed by this result
            else
                sceneUnits[i].UpdateBars();
        }
    }

    // Units this result killed: gone from the data, still on the board until the sync that follows. They fall together.
    private IEnumerator PlayDeaths()
    {
        var dead = scene.GetAllSceneUnits().FindAll(u => u != null && GetUnitDataById(u.unitId) == null);
        if (dead.Count == 0) yield break;

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayCombat(CombatSfxType.UnitKO);
        foreach (Coroutine death in dead.ConvertAll(u => StartCoroutine(u.PlayDeath())))
            yield return death;
    }

    // Returns at once when no bar is playing an effect (moves, buffs, …)
    private IEnumerator WaitForHpBars()
    {
        float waited = 0f;
        while (waited < HP_BAR_TIMEOUT && scene.GetAllSceneUnits().Exists(u => u != null && !u.IsHpBarSettled))
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private Dictionary<(int unitId, int effectId), int> CapturePassiveEffectStacks()
    {
        var map = new Dictionary<(int, int), int>();
        if (units == null) return map;
        foreach (var u in units)
        {
            if (u?.ActiveEffects == null) continue;
            foreach (var eff in u.ActiveEffects)
            {
                if (eff.EffectId < 20000) continue;
                map[(u.Id, eff.EffectId)] = eff.Stacks;
            }
        }
        return map;
    }

    private bool HasNewPassiveProc(Dictionary<(int unitId, int effectId), int> before)
    {
        if (units == null) return false;
        foreach (var u in units)
        {
            if (u?.ActiveEffects == null) continue;
            foreach (var eff in u.ActiveEffects)
            {
                if (eff.EffectId < 20000) continue;
                if (!before.TryGetValue((u.Id, eff.EffectId), out int oldStacks) || eff.Stacks > oldStacks)
                    return true;
            }
        }
        return false;
    }

    void ApplyDecisionRequest(DecisionRequestData data)
    {
        LastDecisionRequest = data;
        waitDur = data.RemainingWaitDuration;
        maxWaitDur = data.RemainingWaitDuration;
        // maxWaitDur = data.MaxWaitDuration;
        overtimeDur = data.RemainingOvertime;
        maxOvertimeDur = data.MaxOvertime;
        // update ready units

        ownedReadyUnitIds.Clear();
        enemyReadyUnitIds.Clear();
        if (data.ReadyUnitIds == null) { return; }
        var team = GetOwnedTeamData();
        if (team == null) return;
        foreach (int unitId in data.ReadyUnitIds)
        {
            var unitData = GetUnitDataById(unitId);
            if (unitData != null && unitData.IsGhost) continue; // Ghosts never appear in Ready Queue

            if (team.unitIds.Contains(unitId))
            {
                ownedReadyUnitIds.Add(unitId);
            }
            else
            {
                enemyReadyUnitIds.Add(unitId);
            }
        }

        // if (ownedReadyUnitIds.Count == 0) GetOwnedTeamData().isInstantEnded = true;
        // if (enemyReadyUnitIds.Count == 0) GetOwnedTeamData().isInstantEnded = true;

        scene?.visualController?.UpdateReadyUnitBar();
    }

    public void LoadMapData(string mapId)
    {
        if (string.IsNullOrEmpty(mapId)) return;
        if (MapId == mapId) return;

        MapAsset = mapRegistry.Get(mapId);
        if (MapAsset == null)
        {
            Debug.LogError($"[ClientMatchSession] No map asset for '{mapId}'!");
            return;
        }

        MapId = mapId;
        Map = new GridMap();
        Map.Init(MapAsset);
    }

    // -------------------------------------------------------
    // Unit Helpers
    // -------------------------------------------------------

    public UnitData GetUnitDataById(int unitId) => units.Find(u => u.Id == unitId);

    /// <summary>
    /// The unit used a skill that ends its turn this instant (attack, heal…): same rule as the server's removeFromRQ.
    /// Unlike the ready list, this stays right while skills play and after the last ready unit has acted.
    /// </summary>
    public bool HasUsedMainAction(UnitData unit)
    {
        if (unit.SkillUsages == null || scene.skillLibrary == null) return false;
        foreach (var usage in unit.SkillUsages)
        {
            if (usage.UsageThisInstant <= 0) continue;
            var skill = scene.skillLibrary.Get(usage.SkillId);
            if (skill == null) continue;
            foreach (int effectId in skill.effectIds)
                if (scene.effectRegistry.Get(effectId)?.InstantType is InstantType.HalfInstant or InstantType.NonInstant)
                    return true;
        }
        return false;
    }

    /// <summary>Steps left + owed. With a target locked: what they would be if the player confirmed now.</summary>
    public int StepsAfterConfirm(UnitData unit)
    {
        int now = unit.CurrentStep + unit.NextStep;
        if (!IsAboutToAct(out UnitData caster, out SkillDefinition skill)) return now;

        // Triage: the ally's steps move over to the caster (same rule as TriageEffectServer)
        UnitData relieved = null;
        foreach (int effectId in skill.effectIds)
            if (scene.effectRegistry.Get(effectId) is TriageEffectVisual)
                relieved = GetUnitDataAt(currentPreviewCell);
        if (relieved != null && (relieved == caster || IsMyUnit(relieved.Id) != IsMyUnit(caster.Id))) relieved = null;

        if (unit == relieved) return unit.NextStep;
        if (unit != caster || caster.CurrentStepBase <= 0) return now;

        // The server rounds the whole instant's cost once, so the multiplier spent so far is worked out from the steps owed.
        // (Counting skill uses would be wrong: the Assassin's Limit break resets its move.)
        // ponytail: exact while every stepCostMultiplier is a multiple of 0.25 and the base is above 4; else send NextStepMultiplier
        float spent = Mathf.Round(4f * caster.NextStep / caster.CurrentStepBase) / 4f;
        int owed = Mathf.RoundToInt(caster.CurrentStepBase * (spent + skill.stepCostMultiplier));
        return caster.CurrentStep + owed + (relieved?.CurrentStep ?? 0);
    }

    // A target is locked: only the confirmation is missing
    private bool IsAboutToAct(out UnitData caster, out SkillDefinition skill)
    {
        (caster, skill) = (null, null);
        if (!isTargetLocked || !isUnitReady(selectedUnitId)) return false;
        caster = GetUnitDataById(selectedUnitId);
        skill = scene.skillLibrary.Get(currentSkillId);
        return caster != null && skill != null;
    }

    private const int PhysicianPassiveId = 20006;

    /// <summary>The skill points this unit would have if the player confirmed now. Null = it isn't the one about to act.</summary>
    public int? SkillPointsAfterConfirm(UnitData unit)
    {
        if (!IsAboutToAct(out UnitData caster, out SkillDefinition skill) || unit != caster) return null;
        int after = Mathf.Max(0, unit.CurrentSkillPoint - skill.skillPointCost);

        // Physician passive: healing an ally who is hurt gives 1 SP, after the cost is paid (same rule as PhysicianPassive)
        if (System.Array.Exists(unit.ActiveEffects ?? System.Array.Empty<ActiveEffectView>(), e => e.EffectId == PhysicianPassiveId)
            && System.Array.Exists(skill.effectIds, id => scene.effectRegistry.Get(id) is NormalHealEffectVisual)
            && GetUnitDataAt(currentPreviewCell) is { } target && target.CurrentHP < target.MaxHP && IsMyUnit(target.Id) == IsMyUnit(unit.Id))
            after = Mathf.Min(after + 1, unit.MaxSkillPoint);
        return after;
    }

    public bool isUnitReady(int unitId)
    {
        if (LastDecisionRequest.ReadyUnitIds == null) return false;
        foreach (var id in LastDecisionRequest.ReadyUnitIds)
            if (id == unitId) return true;
        return false;
    }

    public bool HasReadyGhostForMyTeam()
    {
        if (LastDecisionRequest.ReadyUnitIds == null) return false;
        var team = GetOwnedTeamData();
        if (team?.unitIds == null) return false;
        foreach (int id in LastDecisionRequest.ReadyUnitIds)
        {
            if (!team.unitIds.Contains(id)) continue;
            var u = GetUnitDataById(id);
            if (u != null && u.IsGhost) return true;
        }
        return false;
    }

    public int CountRealUnits(TeamData team)
    {
        if (team?.unitIds == null) return 0;
        int count = 0;
        for (int i = 0; i < team.unitIds.Count; i++)
        {
            var u = GetUnitDataById(team.unitIds[i]);
            if (u != null && !u.IsGhost) count++;
        }
        return count;
    }

    public List<int> GetAllUnitIds()
    {
        var res = new List<int>();
        foreach (var u in units)
            if (!u.IsGhost) res.Add(u.Id);
        return res;
    }

    public UnitData GetUnitDataAt(Vector3Int cell) =>
        units.Find(u => !u.IsGhost && u.CurrentCell.x == cell.x && u.CurrentCell.y == cell.y);

    // -------------------------------------------------------
    // Team Helpers
    // -------------------------------------------------------

    //true => eye open = (isInstantEnded = false)
    public int GetTeamIdByUnitId(int unitId)
    {
        foreach (var team in teams)
            if (team.unitIds.Contains(unitId)) return team.teamId;
        return -1;
    }

    public TeamData GetTeamDataById(int teamId) =>
        teams.Find(t => t.teamId == teamId);
    public TeamData GetOwnedTeamData()
    {
        if (NetworkManager.Singleton == null) return null;
        return teams?.Find(t => t.clientId == NetworkManager.Singleton.LocalClientId);
    }

    public TeamData GetEnemyTeamData()
    {
        if (NetworkManager.Singleton == null) return null;
        return teams?.Find(t => t.clientId != NetworkManager.Singleton.LocalClientId);
    }

    public int GetMyTeam()
    {
        if (teams == null || teams.Count < 2) return -1;
        if (NetworkManager.Singleton == null) return -1;
        return teams[0].clientId == NetworkManager.Singleton.LocalClientId ? 0 :
               teams[1].clientId == NetworkManager.Singleton.LocalClientId ? 1 : -1;
    }

    public bool IsMyTurn()
    {
        int myTeam = GetMyTeam();
        if (myTeam == -1) return false;
        return LastDecisionRequest.DecisionTeam == myTeam;
    }

    public bool IsMyUnit(int unitId) => GetOwnedTeamData()?.unitIds.Contains(unitId) ?? false;
    public bool IsUnitDataExisting(int unitId) => units.Exists(u => u.Id == unitId);

    // public List<int> GetOwnedReadyUnitIds()
    // {
    //     var owned = new List<int>();
    //     var team = GetOwnedTeamData();
    //     if (team == null) return owned;
    //     foreach (var unit in units)
    //         if (isUnitReady(unit.Id) && team.unitIds.Contains(unit.Id))
    //             owned.Add(unit.Id);
    //     return owned;
    // }

    // -------------------------------------------------------
    // Data Loop
    // -------------------------------------------------------

    private float loopFrequency = 1f;

    public void Init()
    {
        SyncState = SyncStateValue.Idle;
        StartCoroutine(DataLoop());
    }

    IEnumerator DataLoop()
    {
        while (true)
        {
            if (ResistInteractionState())
                Resisting();
            else
                Maintaining();
            yield return new WaitForSeconds(loopFrequency);
        }
    }

    private void Resisting() { }

    private void Maintaining()
    {
        if (Timeline.isPaused && SyncState == SyncStateValue.Idle)
            CountDownDurations();
    }

    public void CountDownDurations()
    {
        if (waitDur > 0) waitDur--;
        else overtimeDur--;
    }
}