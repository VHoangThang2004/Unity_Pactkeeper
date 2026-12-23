using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using System.Linq;

public enum ServerSessionState
{
    None,
    Flowing,
    InstantPaused,
    DecisionWaiting,
    Resolving,
    Finished,
}

public enum WinCondition
{
    MostUnitsAlive,  // PvP default — whoever has more units wins on timeout
    EliminateAll,    // PvE default — must eliminate all enemies to win
}

public class ServerTimelineManager : MonoBehaviour
{
    // -------------------------------------------------------
    // Config
    // -------------------------------------------------------

    [Header("Refs")]
    private SyncedBridge bridge;
    [SerializeField] private ServerMatchSession session;
    [SerializeField] private SpeedConfig speedConfig;
    [SerializeField] private SkillLibrary skillLibrary;
    [SerializeField] private ServerSpawnManager spawnManager;

    [Header("Match Settings")]
    [SerializeField] public bool isPvE = false;
    [SerializeField] public WinCondition winCondition = WinCondition.MostUnitsAlive;



    // Internal coroutine control — not observable, not session data
    private Coroutine timelineLoopCoroutine;
    private int timelineGenerationId = 0;
    private bool waitingForDecision = false;
    private bool acceptingDecision = false; // opens before decisionDelay so early decisions are latched, not rejected
    private bool lastDecisionResolved = false;
    private (int unitId, Vector3Int sourceCell, Vector3Int targetCell, DecisionType decisionType, int skillCardId)? pendingDecision = null;

    // Transient per-instant records — live and die within one instant
    private List<(int unitId, SkillDefinition skilldef, List<ResolveResult> results)> actionRecord;
    private List<(int unitId, Vector3Int sourceCell, Vector3Int targetCell, int effectId, int skillCardId)> effectRecord;
    // Sync token — control concern, client/server handshake only
    private int Token = 0;
    public int CurrentToken => Token;
    private float _matchStartTime = 0f;
    private bool _firstDebtRecapGhostSpawned = false;
    // 55 min: must report before the backend's 60-min record limit (counted from record creation, i.e. incl. lobby + prep)
    private const float MAX_MATCH_DURATION = 3300f;
    private const float DISCONNECT_TIMEOUT = 60f;   // 60s after all clients disconnect

    // -------------------------------------------------------
    // State Machine
    // -------------------------------------------------------

    void TransitionTo(ServerSessionState next)
    {
        Debug.Log($"[Timeline] {session.TimelineState} -> {next} at instant {session.CurrentInstant}");
        session.TimelineState = next;
    }

    // -------------------------------------------------------
    // Pack builders — ONLY way to update LastSnapshot/LastResolve/LastDecision
    // Always update all three together — never partial
    // -------------------------------------------------------

    /// <summary>
    /// Non-resolve broadcast — snapshot is final current state.
    /// </summary>
    public void PackFinal()
    {
        UnitRecalculator.RecalculateAll(session);
        session.LastSnapshot = GetSnapshot();
        session.LastResolve = default;
        session.LastDecision = BuildDecision();
        GetSetNewToken();
    }

    /// <summary>
    /// Resolve broadcast — snapshotBefore captured before effects applied.
    /// </summary>
    // Runs queued passive triggers (FIFO, including ones they queue) and appends their results right after the
    // result that caused them
    void ResolveTriggers(List<ResolveResult> into)
    {
        while (session.PendingTriggers.Count > 0)
        {
            var trigger = session.PendingTriggers[0];
            session.PendingTriggers.RemoveAt(0);
            var r = trigger();
            if (r.EffectId == -1) continue;
            into.Add(r);
        }
    }

    void PackResolve(SessionSnapshotData snapshotBefore, ResolveData resolve)
    {
        UnitRecalculator.RecalculateAll(session);
        session.LastSnapshot = snapshotBefore;
        session.LastResolve = resolve;
        session.LastDecision = default;
        GetSetNewToken();
    }

    // -------------------------------------------------------
    // Init
    // -------------------------------------------------------
    public void InitTimeline(SyncedBridge bridge)
    {
        this.bridge = bridge;
        actionRecord = new List<(int, SkillDefinition, List<ResolveResult>)>();
        effectRecord = new List<(int, Vector3Int, Vector3Int, int, int)>();
        List<TeamData> teams = session.GetAllTeamData();
        foreach (var team in teams)
            team.Overtime = (int)session.matchConfig.overtimePerTeam;

        if (session.backendClient != null && session.backendClient.Mode == "story")
        {
            isPvE = true;
            winCondition = WinCondition.EliminateAll;
        }

        session.FlaggedTeamId = isPvE ? 0 : session.GetOtherTeamId(0);
        _firstDebtRecapGhostSpawned = false;

        TransitionTo(ServerSessionState.Flowing);
        LogInstantFlowing(session.CurrentInstant);

        Debug.Log("[Timeline] Initialized and pack ready.");
    }
    public void RunTimeline()
    {
        _matchStartTime = Time.time;
        StopAllCoroutines();
        int gen = ++timelineGenerationId;
        StartCoroutine(WaitingTimeProcess());
        StartCoroutine(DisconnectWatchdog());
        StartCoroutine(MatchTimeoutWatchdog());
        timelineLoopCoroutine = StartCoroutine(TimelineLoop(gen));
        Debug.Log("[Timeline] Running.");
    }

    IEnumerator WaitingTimeProcess()
    {
        // PvE: no time pressure — player and AI can take as long as needed
        if (isPvE) yield break;

        while (true)
        {
            TeamData currentTeam = session.GetCurrentTurnTeamData();
            if (waitingForDecision && currentTeam != null)
            {
                if (currentTeam.WaitDuration > 0)
                    currentTeam.WaitDuration--;
                else
                    currentTeam.Overtime--;
            }
            yield return new WaitForSeconds(1f);
        }
    }

    // -------------------------------------------------------
    // Main Loop
    // -------------------------------------------------------

    IEnumerator TimelineLoop(int gen)
    {
        List<TeamData> teams = session.GetAllTeamData();
        var activeEncounter = isPvE ? session.GetStoryEncounter() : null;
        int effectiveMaxInstant = session.GetEffectiveMaxInstant();

        while (session.CurrentInstant <= effectiveMaxInstant)
        {
            if (gen != timelineGenerationId) yield break;
            TransitionTo(ServerSessionState.Flowing);
            session.CurrentTeamTurnId = -1;

            // Check elimination or challenge ally-loss fail condition immediately at instant start
            if (HasTeamElimination())
            {
                yield return StartCoroutine(EndMatch());
                yield break;
            }
            if (IsChallengeAllyDeathExceeded(activeEncounter, teams, out string earlyFailReason))
            {
                yield return StartCoroutine(EndMatch(forcedWinnerId: teams[1].playerId, forcedFailReason: earlyFailReason));
                yield break;
            }

            AllRegenSP();
            actionRecord.Clear();
            effectRecord.Clear();
            // ponytail: InstantStart/InstantEnd have no resolve pack, so triggers queued there are dropped; give them a PackResolve when a passive needs it
            if (session.PendingTriggers.Count > 0)
            {
                Debug.LogWarning($"[Timeline] Dropping {session.PendingTriggers.Count} leftover passive trigger(s) — emitted outside a resolve batch.");
                session.PendingTriggers.Clear();
            }
            session.ResetInstantSkillUsage();

            // Tick
            TickAllUnits();
            TickAllEffects();
            PassiveHooks.InstantStart(session); // after the tick, so 1-instant buffs have already expired
            bool newUnitsReady = UpdateReadyQueue();
            // Reset per-instant tracking
            foreach (var team in teams)
                team.WaitDuration = (int)session.matchConfig.actWaitWindowPerInstantPerReadyUnit * session.OwnedReadyUnitCount(team.teamId);

            // Flowing instants are computed back to back with no broadcast and no delay: the next paused-instant
            // snapshot carries the final state, and the client shows the whole flow as one "time flows" beat.
            bool allReady = AreAllActiveUnitsReady(session.units, session.ReadyUnitIds);
            if (!ShouldPauseTimeline(session.units, session.ReadyUnitIds, newUnitsReady))
            {
                session.CurrentInstant++;
                continue;
            }

            // Instant paused — run decision loop
            if (!newUnitsReady)
                session.ConsecutivePassInstants++;
            else
                session.ConsecutivePassInstants = 0;

            bool hasOnlyImmobileEnemies = isPvE && HasOnlyImmobileUnits(1);
            bool waitForTutorialClient = (activeEncounter != null && activeEncounter.waitForClientTutorialComplete) || hasOnlyImmobileEnemies;
            if (!waitForTutorialClient && session.ConsecutivePassInstants > 2)
            {
                yield return StartCoroutine(EndMatch());
                yield break;
            }
            if (HasTeamElimination())
            {
                yield return StartCoroutine(EndMatch());
                yield break;
            }
            TransitionTo(ServerSessionState.InstantPaused);
            LogInstantPaused(session.CurrentInstant);
            yield return RunDecisionLoop(gen);

            if (gen != timelineGenerationId) yield break;

            // Always broadcast after decision loop — even if no decisions made
            PackFinal();
            BroadcastSnapshot();


            // foreach (var unit in session.units)
            //     Debug.Log($"[PreResolve] Unit {unit.Id} HP={unit.CurrentHP}");

            // End of instant — resolve non-instant effects
            yield return ResolveEffectRecord();

            // Apply step costs + final broadcast
            ApplyStepCosts();
            PassiveHooks.InstantEnd(session); // last stage of a paused instant — after all resolves
            PackFinal();
            BroadcastSnapshot();

            // End immediately if the resolve phase eliminated a team or exceeded ally loss limit
            if (HasTeamElimination())
            {
                yield return StartCoroutine(EndMatch());
                yield break;
            }
            if (IsChallengeAllyDeathExceeded(activeEncounter, teams, out string postResolveFailReason))
            {
                yield return StartCoroutine(EndMatch(forcedWinnerId: teams[1].playerId, forcedFailReason: postResolveFailReason));
                yield break;
            }

            session.CurrentInstant++;
        }

        // Match end
        PackFinal();
        BroadcastSnapshot();
        Debug.Log("[Timeline] Match ended — max instant reached.");
        yield return StartCoroutine(EndMatch(forcedFailReason: $"Turn limit reached ({effectiveMaxInstant} Instants)."));
    }

    private bool HasTeamElimination()
    {
        var allUnits = session.GetAllUnits();
        if (allUnits == null || allUnits.Count == 0) return true;
        int firstTeam = -1;
        for (int i = 0; i < allUnits.Count; i++)
        {
            if (allUnits[i].IsGhost) continue;
            int teamId = session.GetTeamIdByUnitId(allUnits[i].Id);
            if (firstTeam == -1) firstTeam = teamId;
            else if (teamId != firstTeam) return false;
        }
        return true;
    }

    // -------------------------------------------------------
    // Decision Loop
    // -------------------------------------------------------
    IEnumerator RunDecisionLoop(int gen)
    {
        List<TeamData> teams = session.GetAllTeamData();
        session.ReloadInstant();
        session.CurrentTeamTurnId = session.FlaggedTeamId;

        while (true)
        {
            if (gen != timelineGenerationId) yield break;
            if (!TeamHasReady(0) && !TeamHasReady(1)) yield break;
            if (teams[0].isInstantEnded && teams[1].isInstantEnded) yield break;
            yield return HandleTeamTurn(session.CurrentTeamTurnId, gen);
        }
    }
    IEnumerator HandleTeamTurn(int currentTeamId, int gen)
    {
        if (gen != timelineGenerationId) yield break;
        TeamData currentTeam = session.GetTeamDataByTeamId(currentTeamId);
        if (currentTeam.isInstantEnded || !TeamHasReady(currentTeamId))
        {
            session.CurrentTeamTurnId = session.GetOppositeTeamId(currentTeamId);
            yield break;
        }

        // Never open a turn with only a few seconds left (e.g. after burning the window on the previous decision)
        currentTeam.WaitDuration = Mathf.Max(currentTeam.WaitDuration, session.matchConfig.minWaitPerTurn);

        TransitionTo(ServerSessionState.DecisionWaiting);
        PackFinal();
        BroadcastSnapshot(); // broadcast ONCE when turn opens

        while (true)
        {
            if (gen != timelineGenerationId) yield break;
            TransitionTo(ServerSessionState.DecisionWaiting);
            yield return WaitForDecision(currentTeamId, gen);

            if (pendingDecision == null)
            {
                // waited or timed out
                currentTeam.isInstantEnded = true;
                PackFinal();
                BroadcastSnapshot();
                yield return WaitForClientVisuals(gen);
                yield break;
            }

            yield return ResolveDecisionEffects(currentTeamId);

            if (lastDecisionResolved)
            {
                session.CurrentTeamTurnId = session.GetOppositeTeamId(currentTeamId);
                session.FlaggedTeamId = session.CurrentTeamTurnId;
                yield break;
            }
            // invalid resolution — loop silently, no rebroadcast
            // client already got resync from HandleDecision
        }
    }

    // -------------------------------------------------------
    // Wait For Decision
    // -------------------------------------------------------

    IEnumerator WaitForDecision(int team, int gen)
    {
        // Open the window BEFORE waiting: a decision sent meanwhile is latched (no client spam needed)
        pendingDecision = null;
        acceptingDecision = true;
        session.CurrentTeamTurnId = team;
        yield return WaitForClientVisuals(gen); // the decision timer starts only once every player has seen the turn open
        if (isPvE && team == 1)
            yield return new WaitForSeconds(0.7f); // AI beat after the player's view settles
        if (gen != timelineGenerationId) yield break;
        List<TeamData> teams = session.GetAllTeamData();
        waitingForDecision = acceptingDecision; // already decided during the delay => skip the wait (timer never ticks)

        while (waitingForDecision && (teams[team].WaitDuration > 0 || teams[team].Overtime > 0))
        {
            if (gen != timelineGenerationId) yield break;
            yield return null;
        }

        waitingForDecision = false;
        acceptingDecision = false;
        if (gen != timelineGenerationId) yield break;

        if (pendingDecision == null)
        {
            if (teams[team].WaitDuration <= 0 && teams[team].Overtime <= 0)
            {
                Debug.Log($"[Timeline] Team {team} timed out — auto-wait.");
                session.Stats.Timeout(team);
            }
            else
                Debug.Log($"[Timeline] Team {team} decided to wait.");

            LogTeamWait(team);
        }
        else
        {
            Debug.Log($"[Timeline] Team {team} decided: {pendingDecision}");
        }
    }

    // -------------------------------------------------------
    // Resolve Decision Effects
    // -------------------------------------------------------

    IEnumerator ResolveDecisionEffects(int team)
    {
        lastDecisionResolved = false;
        if (pendingDecision == null) yield break;

        var (unitId, sourceCell, targetCell, decisionType, skillCardId) = pendingDecision.Value;
        SkillDefinition skillDef = skillLibrary.Get(skillCardId);

        if (skillDef == null)
        {
            Debug.LogError($"[Timeline] No SkillDefinition for action={decisionType} skillCardId={skillCardId}!");
            yield break;
        }
        // Check skill usage limit
        if (!session.CanUseSkill(unitId, skillCardId, skillDef))
        {
            Debug.LogWarning($"[Timeline] Unit {unitId} cannot use skill {skillCardId}");
            yield break;
        }

        var actionResults = new List<ResolveResult>();

        // Sort effects into buckets
        var immediateEffectIds = new List<int>();
        bool removeFromRQ = false;

        foreach (var effectId in skillDef.effectIds)
        {
            var effect = session.effectRegistry.Get(effectId);
            if (effect == null) continue;
            switch (effect.InstantType)
            {
                case InstantType.Instant:
                    immediateEffectIds.Add(effectId);
                    break;
                case InstantType.HalfInstant:
                    immediateEffectIds.Add(effectId);
                    removeFromRQ = true;
                    break;
                case InstantType.NonInstant:
                    effectRecord.Add((unitId, sourceCell, targetCell, effectId, skillCardId));
                    removeFromRQ = true;
                    break;
                case InstantType.PassiveBuff:
                    break;
            }
        }


        TransitionTo(ServerSessionState.Resolving);

        var snapshotBefore = GetSnapshot();

        foreach (var effectId in immediateEffectIds)
        {
            var effect = session.effectRegistry.Get(effectId);
            if (effect is ServerActiveEffectBase serverEffect)
            {
                var result = serverEffect.Apply(session, unitId, sourceCell, targetCell);
                if (result.EffectId == -1)
                {
                    yield break;
                }
                actionResults.Add(result);
                ResolveTriggers(actionResults);
            }
        }
        lastDecisionResolved = true;
        // wait till resolved to mark, otherwise its not a valid request (doesnt count)
        actionRecord.Add((unitId, skillDef, actionResults));
        session.RecordSkillUsage(unitId, skillCardId);
        var actingUnit = session.GetUnitByUnitId(unitId);
        if (actingUnit != null)
            LogTeamCommand(team, actingUnit, skillDef, targetCell);
        if (actingUnit != null)
        {
            actingUnit.CurrentSkillPoint = Mathf.Max(0, actingUnit.CurrentSkillPoint - skillDef.skillPointCost);
            actingUnit.NextStepMultiplier += skillDef.stepCostMultiplier;

            actingUnit.NextStep = Mathf.Max(0, Mathf.RoundToInt(actingUnit.CurrentStepBase * actingUnit.NextStepMultiplier));
        }
        if (removeFromRQ)
            session.ReadyUnitIds.Remove(unitId);

        // Post command timing
        if (actingUnit != null)
        {
            PassiveHooks.Command(session, actingUnit, new CommandContext
            {
                Skill = skillDef,
                Slot = actingUnit.GetSlot(skillCardId),
                IsAttack = System.Array.Exists(skillDef.effectIds, id => session.effectRegistry.Get(id) is DamageEffectServerBase),
                SourceCell = sourceCell,
                TargetCell = targetCell,
            });
            ResolveTriggers(actionResults);
        }

        // Checked after the command hook (Triage/passives may re-add ready units).
        // Empty ready queue => team auto-waits; last log line tells the client to close that eye.
        if (removeFromRQ && !TeamHasReady(team))
            LogTeamWait(team);

        // Atomic full pack write
        PackResolve(snapshotBefore, new ResolveData
        {
            HasResolve = true,
            ResolveResults = actionResults,
        });
        BroadcastSnapshot();

        yield return WaitForClientVisuals(timelineGenerationId);
    }

    // -------------------------------------------------------
    // Resolve Effect Record
    // -------------------------------------------------------

    IEnumerator ResolveEffectRecord()
    {
        if (effectRecord.Count == 0) yield break;

        // Capture before state FIRST
        var snapshotBefore = GetSnapshot();

        // FIFO: effectRecord is appended in commit order (ResolveDecisionEffects), so no sort — first committed, first landed

        TransitionTo(ServerSessionState.Resolving);

        var allResults = new List<ResolveResult>();

        foreach (var (unitId, sourceCell, targetCell, effectId, skillCardId) in effectRecord)
        {
            var effect = session.effectRegistry.Get(effectId);
            if (effect is ServerActiveEffectBase serverEffect)
            {
                var result = serverEffect.Apply(session, unitId, sourceCell, targetCell);
                if (result.EffectId == -1) continue;
                allResults.Add(result);
                ResolveTriggers(allResults);
            }
        }

        PackResolve(snapshotBefore, new ResolveData
        {
            HasResolve = true,
            ResolveResults = allResults,
        });
        BroadcastSnapshot();

        yield return WaitForClientVisuals(timelineGenerationId);
    }

    // -------------------------------------------------------
    // Step Costs
    // -------------------------------------------------------

    void ApplyStepCosts()
    {
        var totals = new Dictionary<int, float>();

        foreach (var (unitId, skillDef, results) in actionRecord)
        {
            if (!totals.ContainsKey(unitId)) totals[unitId] = 0f;
            totals[unitId] += skillDef.stepCostMultiplier;
        }

        foreach (var kvp in totals)
        {
            var unit = session.GetUnitByUnitId(kvp.Key);
            if (unit == null) continue;


            int newStep = Mathf.Max(0, Mathf.RoundToInt(unit.CurrentStepBase * kvp.Value));
            unit.CurrentStep += newStep;
            unit.NextStep = 0;
            unit.NextStepMultiplier = 0f;
            unit.StepAlt = !unit.StepAlt;
            Vector2Int stepRange = speedConfig.GetStepRange(unit.Speed);
            unit.CurrentStepBase = unit.StepAlt ? stepRange.y : stepRange.x;

            if (newStep == 0)
                session.ReadyUnitIds.Add(unit.Id);


            Debug.Log($"[Timeline] Unit {unit.Id} step: base={unit.CurrentStepBase} x mult={kvp.Value} = {newStep}");
        }

        // Retire any Tutorial Pause Ghost that triggered on this paused instant (CurrentStep == 0)
        // so it never lingers in ReadyUnitIds or affects unit counts.
        var expiredGhosts = new List<int>();
        foreach (var u in session.units)
        {
            if (u.IsGhost && u.CurrentStep <= 0)
                expiredGhosts.Add(u.Id);
        }
        for (int i = 0; i < expiredGhosts.Count; i++)
        {
            session.RemoveUnit(expiredGhosts[i]);
            Debug.Log($"[Timeline] Retired Pause Ghost Id={expiredGhosts[i]} after Instant {session.CurrentInstant}.");
        }

        // Optional Step-Debt recap pause (e.g. C0_S1): first time a player unit finishes an instant with step debt >= 2,
        // spawn a single 1-step Ghost so the very next instant pauses naturally on the server to show step debt ticking down.
        var activeEncounter = isPvE ? session.GetStoryEncounter() : null;
        if (activeEncounter != null && activeEncounter.pauseOneInstantAfterFirstDebt && !_firstDebtRecapGhostSpawned && spawnManager != null)
        {
            var team0 = session.GetTeamDataByTeamId(0);
            if (team0?.unitIds != null)
            {
                foreach (int uid in team0.unitIds)
                {
                    var u = session.GetUnitByUnitId(uid);
                    if (u != null && !u.IsGhost && u.CurrentStep >= 2 && u.CurrentStep < SpeedConfig.InfiniteStep)
                    {
                        _firstDebtRecapGhostSpawned = true;
                        spawnManager.SpawnGhostUnit(0, 1);
                        Debug.Log($"[Timeline] Spawned 1-step Step-Debt recap Ghost after Instant {session.CurrentInstant} (unit {u.Id} owes {u.CurrentStep} steps).");
                        break;
                    }
                }
            }
        }
    }

    // -------------------------------------------------------
    // Handler (called by SyncedBridge)
    // -------------------------------------------------------

    public bool HandleDecision(ulong senderClientId, int unitId, Vector3Int target, DecisionType decisionType, int skillcardId, int clientToken)
    {
        int senderTeamId = session.GetTeamNumberByClientId(senderClientId);
        Debug.Log($"[Server] Decision received: client={senderClientId} teamId = {senderTeamId} unit={unitId} target={target} type={decisionType} skill={skillcardId}");

        if (clientToken != Token)
        {
            Debug.LogWarning($"[Timeline] Token mismatch (client={clientToken} server={Token}) — resyncing.");
            SendSnapshotToClient(senderClientId);
            return false;
        }

        // Token matched above => sender already has the latest snapshot; duplicates are just dropped (no resync spam)
        if (session.TimelineState != ServerSessionState.DecisionWaiting || !acceptingDecision)
        {
            Debug.LogWarning($"[Timeline] Wrong state ({session.TimelineState}) — ignored.");
            return false;
        }

        if (senderTeamId != session.CurrentTeamTurnId)
        {
            Debug.LogWarning($"[Timeline] Team {senderTeamId} sent but team {session.CurrentTeamTurnId}'s turn — ignored.");
            return false;
        }

        if (unitId == -1)
        {
            pendingDecision = null;
            waitingForDecision = false;
            acceptingDecision = false;
            Debug.Log($"[Timeline] Team {senderTeamId} chose wait.");
            // session.AddLog($"Team {senderTeam} — wait."); // truncated (log later in decision loop)
            return true;
        }

        if (!session.ReadyUnitIds.Contains(unitId))
        {
            Debug.LogWarning($"[Server] Unit {unitId} not in readyUnitIds");
            SendSnapshotToClient(senderClientId);
            return false;
        }

        var unit = session.GetUnitByUnitId(unitId);
        if (unit == null)
        {
            Debug.LogWarning($"[Server] Unit {unitId} not found");
            SendSnapshotToClient(senderClientId);
            return false;
        }

        if (session.GetTeamIdByUnitId(unitId) != senderTeamId)
        {
            Debug.LogWarning($"[Server] Unit {unitId} not owned by team {senderTeamId}");
            SendSnapshotToClient(senderClientId);
            return false;
        }
        SkillDefinition skillDef = session.skillLibrary.Get(skillcardId);
        if (skillDef == null && decisionType != DecisionType.Wait)
        {
            Debug.LogWarning($"[Server] SkillDefinition {skillcardId} not found");
            SendSnapshotToClient(senderClientId);
            return false;
        }
        if (skillDef != null)
        {
            //decides to use a skill, need to validate 
            if (!session.CanUseSkill(unitId, skillcardId, skillDef))
            {
                Debug.LogWarning($"[Server] Invalid skill usage: unit={unitId} skill={skillcardId}");
                SendSnapshotToClient(senderClientId);
                return false;
            }
            if (!session.IsValidSkillTarget(unit, skillcardId, target))
            {
                Debug.LogWarning($"[Server] Invalid skill/target: unit={unitId} skill={skillcardId} target={target}");
                SendSnapshotToClient(senderClientId);
                return false;
            }
        }

        // Command is logged in ResolveDecisionEffects, only once it actually resolves
        pendingDecision = (unitId, unit.CurrentCell, target, decisionType, skillcardId);
        waitingForDecision = false;
        acceptingDecision = false;
        Debug.Log($"[Server] Decision accepted: unit={unitId} target={target}");
        return true;
    }

    // Read-only state ServerAIController polls to know when it's the AI's turn.
    public bool IsWaitingForDecision => waitingForDecision;
    public int CurrentDecisionTeamId => session.CurrentTeamTurnId;

    // -------------------------------------------------------
    // Tick
    // -------------------------------------------------------

    public static bool IsImmobileNonGhostUnit(UnitData u)
    {
        return u != null && !u.IsGhost && (u.Speed < 0 || u.CurrentStep >= SpeedConfig.InfiniteStep);
    }

    public static bool AreAllActiveUnitsReady(IReadOnlyList<UnitData> units, ICollection<int> readyUnitIds)
    {
        if (units == null || readyUnitIds == null) return false;
        int activeUnitCount = 0;
        int activeReadyCount = 0;
        for (int i = 0; i < units.Count; i++)
        {
            var u = units[i];
            if (u == null || u.IsGhost || IsImmobileNonGhostUnit(u)) continue;
            activeUnitCount++;
            if (readyUnitIds.Contains(u.Id)) activeReadyCount++;
        }
        return activeUnitCount > 0 && activeReadyCount >= activeUnitCount;
    }

    public static bool ShouldPauseTimeline(IReadOnlyList<UnitData> units, ICollection<int> readyUnitIds, bool newUnitsReady)
    {
        return newUnitsReady || AreAllActiveUnitsReady(units, readyUnitIds);
    }

    private bool HasOnlyImmobileUnits(int teamId)
    {
        var team = session.GetTeamDataByTeamId(teamId);
        if (team?.unitIds == null || team.unitIds.Count == 0) return false;
        int realCount = 0;
        for (int i = 0; i < team.unitIds.Count; i++)
        {
            var u = session.GetUnitByUnitId(team.unitIds[i]);
            if (u == null || u.IsGhost) continue;
            realCount++;
            if (!IsImmobileNonGhostUnit(u))
                return false;
        }
        return realCount > 0;
    }

    void TickAllUnits()
    {
        foreach (var unit in session.units)
        {
            // Immobile targets (e.g. C0_S1 Straw Dummy with Speed = -1) stay at InfiniteStep permanently;
            // Pause Ghosts (IsGhost = true) have Speed = -1 by design and MUST still tick down to 0.
            if (IsImmobileNonGhostUnit(unit))
                continue;
            if (unit.CurrentStep > 0)
                unit.CurrentStep--;
        }
    }
    void AllRegenSP()
    {
        // SP regen
        foreach (var unit in session.units)
        {
            bool wasCommanded = actionRecord.Exists(a => a.unitId == unit.Id);
            if (wasCommanded || unit.CurrentSkillPoint >= unit.MaxSkillPoint)
            {
                unit.ConsecutiveRegenInstants = 0;
            }
            else
            {
                unit.ConsecutiveRegenInstants++;
                if (unit.ConsecutiveRegenInstants >= session.matchConfig.conseRegenCap)
                {
                    unit.ConsecutiveRegenInstants = 0;
                    unit.CurrentSkillPoint += 1;
                }
            }
        }
    }

    bool TickAllEffects()
    {
        bool anyChanged = false;

        foreach (var unit in session.units)
        {
            var activeEffects = session.GetUnitActiveEffects(unit.Id);
            bool anyRemoved = false;

            for (int i = activeEffects.Count - 1; i >= 0; i--)
            {
                if (activeEffects[i] is not ActiveEffectInstance instance) continue;
                bool expired = false;

                // Stack loss — applies to permanent statuses too (0 = none, -1 = all)
                int loss = instance.effect.stacksLostPerInstant;
                if (loss != 0)
                {
                    instance.stacks = loss < 0 ? 0 : instance.stacks - loss;
                    expired |= instance.stacks <= 0;
                }

                // Duration
                if (!instance.isPermanent)
                {
                    instance.remainingInstants--;
                    expired |= instance.remainingInstants <= 0;
                }

                if (expired)
                {
                    activeEffects.RemoveAt(i);
                    anyRemoved = true;
                }
            }

            if (anyRemoved)
            {
                anyChanged = true; // views refresh in PackFinal → RecalculateAll
            }
        }

        return anyChanged;
    }

    // -------------------------------------------------------
    // Ready Unit Queries
    // -------------------------------------------------------

    bool UpdateReadyQueue()
    {
        bool anyNew = false;
        foreach (var unit in session.units)
        {
            if (unit.CurrentStep == 0 && !session.ReadyUnitIds.Contains(unit.Id))
            {
                session.ReadyUnitIds.Add(unit.Id);
                anyNew = true;
            }
            if (unit.CurrentStep > 0 && session.ReadyUnitIds.Contains(unit.Id))
                session.ReadyUnitIds.Remove(unit.Id);
        }
        return anyNew;
    }

    bool TeamHasReady(int teamId)
    {
        foreach (int id in session.ReadyUnitIds)
            if (session.GetTeamIdByUnitId(id) == teamId) return true;
        session.GetTeamDataByTeamId(teamId).isInstantEnded = true;
        return false;
    }

    // -------------------------------------------------------
    // Broadcasts
    // -------------------------------------------------------

    SessionSnapshotData GetSnapshot() => session.FullSnapshot();

    public void SendSnapshotToClient(ulong clientId) => SendSnapshot(clientId);

    public void SendSnapshot(ulong clientId)
    {
        // AI, unbound team (NO_CLIENT_ID) or disconnected player — no network client to send to
        if (!NetworkManager.Singleton.ConnectedClients.ContainsKey(clientId)) return;
        int team = session.GetTeamNumberByClientId(clientId);
        SecretData secret = session.GetSecretData(team);
        ClientRpcParams rpcParams = new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { clientId } }
        };

        var snapshot = session.LastSnapshot;
        if (snapshot.Teams != null)
            foreach (var snapTeam in snapshot.Teams)
            {
                var liveTeam = session.GetTeamDataByTeamId(snapTeam.teamId);
                if (liveTeam != null) snapTeam.clientId = liveTeam.clientId;
            }

        bridge.SendSnapshotToClientRpc(snapshot, session.LastResolve, secret, session.LastDecision, Token, rpcParams);
    }

    // -------------------------------------------------------
    // Client visuals ack — the server never runs ahead of what players have seen
    // -------------------------------------------------------

    readonly Dictionary<ulong, int> visualsDoneToken = new();

    public void HandleVisualsDone(ulong clientId, int token)
    {
        if (!visualsDoneToken.TryGetValue(clientId, out int prev) || token > prev)
            visualsDoneToken[clientId] = token;
    }

    // Waits until every connected player client (the set BroadcastSnapshot sends to) has acked the current Token,
    // capped by clientVisualsTimeout. No player clients (AI vs AI) → returns at once; a disconnected client leaves the set.
    IEnumerator WaitForClientVisuals(int gen)
    {
        int token = Token;
        float elapsed = 0f;
        while (elapsed < session.matchConfig.clientVisualsTimeout)
        {
            if (gen != timelineGenerationId) yield break;
            bool allDone = true;
            foreach (var clientId in NetworkManager.Singleton.ConnectedClientsIds)
            {
                if (clientId == NetworkManager.Singleton.LocalClientId) continue;
                if (!visualsDoneToken.TryGetValue(clientId, out int acked) || acked < token) { allDone = false; break; }
            }
            if (allDone) yield break;
            elapsed += Time.deltaTime;
            yield return null;
        }
        Debug.LogWarning($"[Timeline] Client visuals ack for token {token} timed out after {session.matchConfig.clientVisualsTimeout}s — continuing.");
    }

    public void BroadcastSnapshot()
    {
        foreach (var clientId in NetworkManager.Singleton.ConnectedClientsIds)
        {
            if (clientId == NetworkManager.Singleton.LocalClientId) continue;
            SendSnapshot(clientId);
        }
    }

    public void RestartTimelineForTutorialPhase()
    {
        Debug.Log($"[Timeline] Restarting timeline for tutorial phase from Instant 0 (was at Instant {session.CurrentInstant})...");

        StopAllCoroutines();
        int gen = ++timelineGenerationId;
        timelineLoopCoroutine = null;

        waitingForDecision = false;
        acceptingDecision = false;
        pendingDecision = null;
        lastDecisionResolved = false;

        actionRecord?.Clear();
        effectRecord?.Clear();
        session.ClearLogs();
        session.ResetInstantSkillUsage();

        session.CurrentInstant = 0;
        session.ConsecutivePassInstants = 0;
        session.CurrentTeamTurnId = -1;
        _firstDebtRecapGhostSpawned = false;

        List<TeamData> teams = session.GetAllTeamData();
        foreach (var team in teams)
        {
            team.isInstantEnded = false;
            team.WaitDuration = 0;
        }

        // Re-check ready units in case any unit has CurrentStep == 0
        session.ReadyUnitIds.Clear();
        foreach (var unit in session.GetAllUnits())
        {
            if (unit.CurrentStep == 0 && !session.ReadyUnitIds.Contains(unit.Id))
            {
                session.ReadyUnitIds.Add(unit.Id);
            }
        }

        TransitionTo(ServerSessionState.Flowing);
        LogInstantFlowing(session.CurrentInstant);

        PackFinal();
        BroadcastSnapshot();

        StartCoroutine(WaitingTimeProcess());
        StartCoroutine(DisconnectWatchdog());
        StartCoroutine(MatchTimeoutWatchdog());
        timelineLoopCoroutine = StartCoroutine(TimelineLoop(gen));
    }

    DecisionRequestData BuildDecision()
    {
        if (session.CurrentTeamTurnId == -1) return default;

        List<TeamData> teams = session.GetAllTeamData();
        int teamId = session.CurrentTeamTurnId;
        int waitDur = 0;
        int overtime = 0;
        if (teamId >= 0 && teamId < teams.Count)
        {
            waitDur = teams[teamId].WaitDuration;
            overtime = teams[teamId].Overtime;
        }

        return new DecisionRequestData
        {
            Instant = session.CurrentInstant,
            DecisionTeam = teamId,
            RemainingWaitDuration = waitDur,
            MaxWaitDuration = (int)session.matchConfig.actWaitWindowPerInstantPerReadyUnit * 5,
            RemainingOvertime = overtime,
            MaxOvertime = (int)session.matchConfig.overtimePerTeam,
            ReadyUnitIds = session.ReadyUnitIds.ToArray()
        };
    }

    public int GetSetNewToken() => Token++;

    ulong GetClientIdForTeam(int teamId)
    {
        if (teamId < 0 || teamId >= session.GetAllTeamData().Count) return 0;
        return session.GetTeamDataByTeamId(teamId).clientId;
    }
    void LogInstantFlowing(int instant)
    {
        session.AddLog($"~ Instant {instant} flows by ~");
    }

    void LogInstantPaused(int instant)
    {
        session.AddLog($"Instant {instant} paused.");
    }

    void LogTeamWait(int teamId)
    {
        session.AddLog($"Team {teamId} — wait.");
    }

    void LogTeamCommand(int teamId, UnitData unit, SkillDefinition skill, Vector3Int target)
    {
        string unitLink = $"<link=\"ID {unit.Id}\"><u>Unit {unit.UId}</u></link>";
        string skillLink = $"<link=\"ID {unit.Id} SID {skill.skillId}\"><u>{skill.skillName}</u></link>";
        string cellLink = $"<link=\"Cell {target.x} {target.y}\"><u>({target.x},{target.y})</u></link>";
        session.AddLog($"Team {teamId} — {unitLink} used {skillLink} on {cellLink}.");
    }
    // -------------------------------------------------------
    // Watchdogs
    // -------------------------------------------------------

    // Cancel match if all real clients disconnect for 60s
    IEnumerator DisconnectWatchdog()
    {
        float disconnectedSince = -1f;

        while (session.TimelineState != ServerSessionState.Finished)
        {
            int realClients = 0;
            foreach (var id in NetworkManager.Singleton.ConnectedClientsIds)
                if (id != NetworkManager.Singleton.LocalClientId) realClients++;

            if (realClients == 0)
            {
                float timeout = isPvE ? 3f : DISCONNECT_TIMEOUT;
                if (disconnectedSince < 0)
                    disconnectedSince = Time.time;
                else if (Time.time - disconnectedSince >= timeout)
                {
                    Debug.Log($"[Timeline] All clients disconnected for {timeout}s — cancelling match.");
                    yield return StartCoroutine(EndMatch());
                    yield break;
                }
            }
            else
            {
                disconnectedSince = -1f; // reset if someone reconnects
            }

            yield return new WaitForSeconds(1f);
        }
    }

    // End the match once it has run MAX_MATCH_DURATION
    IEnumerator MatchTimeoutWatchdog()
    {
        while (session.TimelineState != ServerSessionState.Finished)
        {
            if (Time.time - _matchStartTime >= MAX_MATCH_DURATION)
            {
                Debug.Log($"[Timeline] Match exceeded {MAX_MATCH_DURATION / 60f:0} minutes — ending match.");
                yield return StartCoroutine(EndMatch());
                yield break;
            }
            yield return new WaitForSeconds(30f);
        }
    }

    // -------------------------------------------------------
    // Match End
    // -------------------------------------------------------
    public void ForfeitMatch(ulong forfeitingClientId)
    {
        if (session.TimelineState == ServerSessionState.Finished)
        {
            Debug.LogWarning("[Timeline] Forfeit ignored — match already finished.");
            return;
        }

        var teams = session.GetAllTeamData();
        if (teams == null || teams.Count < 2)
        {
            Debug.LogError("[Timeline] Forfeit failed — invalid teams count.");
            return;
        }

        string winnerId = string.Empty;
        string forfeitPlayerId = string.Empty;
        var backendClient = session.backendClient;
        bool isStory = (backendClient != null && backendClient.Mode == "story") || isPvE;

        int forfeitingTeamIndex = 0;
        if (teams[1].clientId == forfeitingClientId)
        {
            forfeitingTeamIndex = 1;
        }

        forfeitPlayerId = MatchIdentityRegistry.GetPlayerId(teams[forfeitingTeamIndex].clientId);
        if (string.IsNullOrEmpty(forfeitPlayerId))
            forfeitPlayerId = teams[forfeitingTeamIndex].playerId;

        if (isStory)
        {
            // In story mode, player is team 0. If player forfeits, AI wins
            winnerId = "AI";
        }
        else
        {
            // In PvP / Ranked / Friendly: winner is the other team's player
            int winningTeamIndex = (forfeitingTeamIndex == 0) ? 1 : 0;
            winnerId = MatchIdentityRegistry.GetPlayerId(teams[winningTeamIndex].clientId);
            if (string.IsNullOrEmpty(winnerId))
                winnerId = teams[winningTeamIndex].playerId;
        }

        session.AddLog($"Team {forfeitingTeamIndex} forfeited the match.");
        Debug.Log($"[Timeline] Forfeit processed for clientId={forfeitingClientId} (player={forfeitPlayerId}). Winner={winnerId}");
        StartCoroutine(EndMatch(winnerId, isForfeit: true, forfeitPlayerId: forfeitPlayerId));
    }

    public void CompleteTutorialStage(ulong requestingClientId)
    {
        if (session.TimelineState == ServerSessionState.Finished)
        {
            Debug.LogWarning("[Timeline] CompleteTutorialStage ignored — match already finished.");
            return;
        }

        var backendClient = session.backendClient;
        bool isStory = (backendClient != null && backendClient.Mode == "story") || isPvE;
        var activeEncounter = isPvE ? session.GetStoryEncounter() : null;
        bool isChapter0 = (activeEncounter != null && activeEncounter.chapterId == 0)
            || (backendClient != null && backendClient.ChapterId == 0);
        if (!isStory || !isChapter0)
        {
            Debug.LogWarning($"[Timeline] CompleteTutorialStage rejected — only Chapter 0 tutorial stages are allowed (clientId={requestingClientId}, isStory={isStory}, chapterId={activeEncounter?.chapterId ?? backendClient?.ChapterId ?? -1}).");
            return;
        }

        var teams = session.GetAllTeamData();
        if (teams == null || teams.Count == 0)
        {
            Debug.LogError("[Timeline] CompleteTutorialStage failed — invalid teams.");
            return;
        }

        string playerId = teams[0].playerId;
        if (string.IsNullOrEmpty(playerId))
            playerId = MatchIdentityRegistry.GetPlayerId(teams[0].clientId);

        timelineGenerationId++;
        session.AddLog($"Tutorial stage completed by clientId={requestingClientId}.");
        Debug.Log($"[Timeline] Tutorial stage complete requested by clientId={requestingClientId} (player={playerId}) -> ending match as story victory.");
        StartCoroutine(EndMatch(forcedWinnerId: playerId, forceStoryVictory: true));
    }

    private int CountAliveRealUnits(TeamData team)
    {
        if (team?.unitIds == null) return 0;
        int count = 0;
        for (int i = 0; i < team.unitIds.Count; i++)
        {
            var u = session.GetUnitByUnitId(team.unitIds[i]);
            if (u != null && !u.IsGhost) count++;
        }
        return count;
    }

    private bool IsChallengeAllyDeathExceeded(StoryEncounterConfig encounter, List<TeamData> teams, out string reason)
    {
        reason = null;
        if (encounter?.challengeRules == null || encounter.challengeRules.maxAllyDeathsAllowed < 0)
            return false;
        if (teams == null || teams.Count == 0)
            return false;

        int initialAllies = session.GetTeamLoadoutDataByTeamId(teams[0].teamId)?.Units?.Count ?? 0;
        int aliveRealAllies = CountAliveRealUnits(teams[0]);
        int alliesLost = Mathf.Max(0, initialAllies - aliveRealAllies);
        if (alliesLost > encounter.challengeRules.maxAllyDeathsAllowed)
        {
            reason = encounter.challengeRules.maxAllyDeathsAllowed == 0
                ? "Challenge failed: an ally unit fell in battle."
                : $"Challenge failed: more than {encounter.challengeRules.maxAllyDeathsAllowed} ally units fell.";
            return true;
        }
        return false;
    }

    IEnumerator EndMatch(string forcedWinnerId = null, bool isForfeit = false, string forfeitPlayerId = null, string forcedFailReason = null, bool forceStoryVictory = false)
    {
        if (session.TimelineState == ServerSessionState.Finished)
        {
            Debug.Log("[Timeline] EndMatch ignored — match already finished.");
            yield break;
        }
        TransitionTo(ServerSessionState.Finished);

        var teams = session.GetAllTeamData();
        int team0Units = CountAliveRealUnits(teams[0]);
        int team1Units = CountAliveRealUnits(teams[1]);
        int totalTeam0 = session.GetTeamLoadoutDataByTeamId(teams[0].teamId)?.Units?.Count ?? 0;
        int alliesLost = Mathf.Max(0, totalTeam0 - team0Units);

        string winnerId = forcedWinnerId;
        if (string.IsNullOrEmpty(winnerId))
        {
            if (winCondition == WinCondition.EliminateAll)
            {
                // PvE: only wins if opponent is fully eliminated
                if (team1Units == 0 && team0Units > 0)
                    winnerId = MatchIdentityRegistry.GetPlayerId(teams[0].clientId);
                else if (team0Units == 0 && team1Units > 0)
                    winnerId = MatchIdentityRegistry.GetPlayerId(teams[1].clientId);
                // else: no winner (timeout/draw — no progress reported for story)
            }
            else
            {
                // PvP: more units alive = winner
                if (team0Units > team1Units)
                    winnerId = MatchIdentityRegistry.GetPlayerId(teams[0].clientId);
                else if (team1Units > team0Units)
                    winnerId = MatchIdentityRegistry.GetPlayerId(teams[1].clientId);
            }
        }

        Debug.Log($"[Timeline] Match ended — winner={winnerId} isForfeit={isForfeit}");

        int totalTeam1 = session.GetTeamLoadoutDataByTeamId(teams[1].teamId)?.Units?.Count ?? 0;
        var afterMatchData = new AfterMatchPlayerReport[]
        {
            new AfterMatchPlayerReport
            {
                playerId = teams[0].playerId,
                unitsAlive = team0Units,
                totalUnits = totalTeam0,
                unitsDefeated = Mathf.Max(0, totalTeam1 - team1Units),
                loadout = LoadoutUnitReport.From(session.GetTeamLoadoutDataByTeamId(teams[0].teamId))
            },
            new AfterMatchPlayerReport
            {
                playerId = teams[1].playerId,
                unitsAlive = team1Units,
                totalUnits = totalTeam1,
                unitsDefeated = alliesLost,
                loadout = LoadoutUnitReport.From(session.GetTeamLoadoutDataByTeamId(teams[1].teamId))
            }
        };
        session.Stats.FillReport(session, teams[0].teamId, afterMatchData[0]);
        session.Stats.FillReport(session, teams[1].teamId, afterMatchData[1]);
        int durationSeconds = Mathf.RoundToInt(Time.time - _matchStartTime);

        // Report to the backend. The server never quits itself — ReportResult shuts the network down,
        // reports, and waits for the backend to stop this process.
        var backendClient = session.backendClient;
        if (backendClient == null)
        {
            Debug.LogError("[Timeline] No backend client — match result can't be reported.");
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.Shutdown();
            yield break;
        }

        if (backendClient.Mode == "story")
        {
            // Player is always team 0 in story mode. Player wins if AI team (1) is wiped and winner is player,
            // or if a guided tutorial stage explicitly reported completion (forceStoryVictory).
            bool challengeFailed = !string.IsNullOrEmpty(forcedFailReason);
            bool playerWon = !challengeFailed && (forceStoryVictory || (winnerId == teams[0].playerId && team1Units == 0 && team0Units > 0));
            string storyPlayerId = teams[0].playerId;

            string failReason = forcedFailReason;
            if (!playerWon && string.IsNullOrEmpty(failReason))
            {
                if (isForfeit) failReason = "You forfeited the battle.";
                else if (team0Units == 0) failReason = "All of your warriors fell in battle.";
                else failReason = "Failed to defeat all enemies in time.";
            }

            if (playerWon)
                yield return StartCoroutine(backendClient.ReportBattleComplete(storyPlayerId));
            else
                Debug.Log($"[Timeline] Story battle not won ({failReason}) — no progress reported.");

            if (bridge != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                bridge.StoryMatchEndedClientRpc(playerWon, failReason ?? string.Empty, session.CurrentInstant, alliesLost);
                // Grace window so client finishes resolving the killing blow & receives outcome RPC before transport teardown
                yield return new WaitForSeconds(1.5f);
            }
        }

        backendClient.ReportResult(
            winnerId, durationSeconds, session.CurrentInstant, afterMatchData, isForfeit, forfeitPlayerId);
    }

}