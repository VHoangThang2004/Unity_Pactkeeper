using System.Collections.Generic;
using UnityEngine;

public enum CoachingSkillTiming
{
    Unknown = 0,
    Instant = 1,
    HalfInstant = 2,
    NonInstant = 3
}

/// <summary>
/// Event-driven, non-blocking tactical coach for Chapter 0:
///   - C0_S1 (Phase 3): Basic Move & Attack finishing the 1-HP Dummy
///   - C0_S2: Instant, Half-Instant, and Non-Instant skill mastery vs Moving Tanker-pattern Dummies
///   - C0_S3: First real 3v3 battle against Active Tactical AI
/// Watches real player decisions via PlotDirector.OnEvent and delivers concise, lore-free,
/// one-shot gameplay hints without ever locking board input or railroading clicks.
/// </summary>
public class DecisionReactiveCoach : MonoBehaviour
{
    private ClientMatchSession _session;
    private PlotSequencer _sequencer;
    private int _chapterId = -1;
    private int _sceneId = -1;
    private bool _subscribed = false;
    private readonly HashSet<string> _shownHintKeys = new();

    public void Configure(ClientMatchSession session, PlotSequencer sequencer, int chapterId, int sceneId)
    {
        _session = session;
        _sequencer = sequencer;
        _chapterId = chapterId;
        _sceneId = sceneId;
        _shownHintKeys.Clear();

        if (!_subscribed)
        {
            PlotDirector.OnEvent += HandlePlotEvent;
            _subscribed = true;
        }
    }

    private void OnDestroy()
    {
        if (_subscribed)
        {
            PlotDirector.OnEvent -= HandlePlotEvent;
            _subscribed = false;
        }
    }

    public static CoachingSkillTiming ClassifySkillTiming(int skillId)
    {
        if (skillId <= 0) return CoachingSkillTiming.Unknown;

        // Half-Instant: resolves immediately, then removes the unit from the Ready Queue
        if (skillId == 2005 || skillId == 3005)
            return CoachingSkillTiming.HalfInstant;

        // Non-Instant (Delayed): locks target tile, removes unit from Ready Queue, resolves at end of Instant
        if (skillId == 2001 || skillId == 2002 || skillId == 2003 || skillId == 2004 || skillId == 2006)
            return CoachingSkillTiming.NonInstant;

        // Instant: resolves immediately and unit stays in the Ready Queue
        if ((skillId >= 1001 && skillId <= 1006) ||
            skillId == 3001 || skillId == 3002 || skillId == 3003 || skillId == 3004 || skillId == 3006 ||
            (skillId >= 4001 && skillId <= 4004))
            return CoachingSkillTiming.Instant;

        return CoachingSkillTiming.Unknown;
    }

    private void HandlePlotEvent(PlotEvent evt)
    {
        if (!TutorialContext.IsFreePlayBattle || TutorialContext.HasBattleEnded)
            return;
        if (_sequencer == null)
            return;
        if (_session == null)
            _session = FindAnyObjectByType<ClientMatchSession>();

        int selectedHeroUId = 0;
        bool isEnemyUnit = false;
        int selectedUnitSP = 0;
        int damagedTargetRemainingHp = -1;
        int damagedTargetMaxHp = -1;
        bool isBelowEnemyBlindSpot = false;

        if (_session != null && evt.UnitId > 0)
        {
            var u = _session.GetUnitDataById(evt.UnitId);
            if (u != null && !u.IsGhost)
            {
                selectedHeroUId = u.UId;
                isEnemyUnit = !_session.IsMyUnit(u.Id);
                selectedUnitSP = u.CurrentSkillPoint;
                damagedTargetRemainingHp = u.CurrentHP;
                damagedTargetMaxHp = u.MaxHP;
            }
        }

        if (_session != null && _chapterId == 0 && _sceneId == 1)
        {
            var myTeam = _session.GetOwnedTeamData();
            var foeTeam = _session.GetEnemyTeamData();
            if (myTeam?.unitIds != null && foeTeam?.unitIds != null)
            {
                for (int i = 0; i < myTeam.unitIds.Count && !isBelowEnemyBlindSpot; i++)
                {
                    var ally = _session.GetUnitDataById(myTeam.unitIds[i]);
                    if (ally == null || ally.IsGhost || ally.UId != 1) continue;
                    for (int j = 0; j < foeTeam.unitIds.Count; j++)
                    {
                        var foe = _session.GetUnitDataById(foeTeam.unitIds[j]);
                        if (foe == null || foe.IsGhost || foe.CurrentHP <= 0) continue;
                        if (ally.CurrentCell.x == foe.CurrentCell.x && ally.CurrentCell.y == foe.CurrentCell.y - 1)
                        {
                            isBelowEnemyBlindSpot = true;
                            break;
                        }
                    }
                }
            }
        }

        if (TryEvaluateTip(
            _chapterId,
            _sceneId,
            evt,
            selectedHeroUId,
            isEnemyUnit,
            selectedUnitSP,
            damagedTargetRemainingHp,
            damagedTargetMaxHp,
            _shownHintKeys,
            out string hintKey,
            out string tipMessage,
            isBelowEnemyBlindSpot))
        {
            _shownHintKeys.Add(hintKey);
            _sequencer.EnqueueNonBlockingTip(tipMessage, 4.4f);
        }
    }

    /// <summary>
    /// Pure decision-evaluation rule table (unit-testable in EditMode).
    /// Returns true and a concise, straightforward mechanical tip when the player's decision
    /// matches a coaching milestone that has not been shown yet.
    /// </summary>
    public static bool TryEvaluateTip(
        int chapterId,
        int sceneId,
        PlotEvent evt,
        int unitUId,
        bool isEnemyUnit,
        int unitSP,
        int targetRemainingHp,
        int targetMaxHp,
        HashSet<string> shownKeys,
        out string hintKey,
        out string tipMessage,
        bool isBelowEnemyBlindSpot = false)
    {
        hintKey = null;
        tipMessage = null;

        if (chapterId != 0 || shownKeys == null)
            return false;

        bool TryEmit(string key, string msg, out string k, out string m)
        {
            if (shownKeys.Contains(key))
            {
                k = null;
                m = null;
                return false;
            }
            k = key;
            m = msg;
            return true;
        }

        // ---------------------------------------------------------
        // C0_S1 (Instant 15 Finisher Puzzle: 3-HP Dummy at 2 HP, < 16 Instants via Move -> Limit Break -> Move -> Ambush 2x DMG)
        // ---------------------------------------------------------
        if (sceneId == 1)
        {
            if (evt.EventId == PlotEventIds.SkillUsed && evt.SkillId == 3001)
            {
                return TryEmit("c0s1_used_limit_break",
                    "Sneaky Steps reset! Now leap onto the tile directly above the Dummy and strike downward with Dagger Thrust for 2x DMG Ambush!",
                    out hintKey, out tipMessage);
            }

            if ((evt.EventId == PlotEventIds.MoveUsed || evt.EventId == PlotEventIds.WaitPressed) && isBelowEnemyBlindSpot)
            {
                return TryEmit("c0s1_blind_spot",
                    "Blind spot: Dagger Thrust only strikes Left, Right, or Down - never Up! Use Limit Break (1 SP) to leap above the Dummy.",
                    out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.UnitDamaged && evt.Value == 1 && targetRemainingHp > 0)
            {
                return TryEmit("c0s1_side_hit",
                    "Side attacks deal 1 DMG. Remember: Assassin's Ambush passive deals 2x DMG from the tile directly above!",
                    out hintKey, out tipMessage);
            }

            if ((evt.EventId == PlotEventIds.SkillLimitReached || evt.EventId == PlotEventIds.MoveUsed) && unitSP >= 1)
            {
                return TryEmit("c0s1_limit_break",
                    "1st leap done! Cast Limit Break (1 SP, Instant) to reset Sneaky Steps, then leap onto the tile directly above the Dummy!",
                    out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.WaitPressed && evt.Value > 0)
            {
                return TryEmit("c0s1_wait_remind",
                    "Final Instant! Select your Assassin, use Limit Break + Sneaky Steps to reach the tile above the Dummy, and strike with Dagger Thrust.",
                    out hintKey, out tipMessage);
            }

            return false;
        }

        // ---------------------------------------------------------
        // C0_S2 (Instant / Half-Instant / Non-Instant Lab vs Moving Tanker-Pattern Dummies)
        // ---------------------------------------------------------
        if (sceneId == 2)
        {
            if (evt.EventId == PlotEventIds.UnitSelected)
            {
                if (isEnemyUnit && unitUId == 99)
                    return TryEmit("c0s2_inspect_dummy",
                        "Moving Dummy: uses Tanker's Move pattern (1-2 tiles sideways or 1 tile up/down) and has no attack.",
                        out hintKey, out tipMessage);

                if (!isEnemyUnit)
                {
                    if (unitUId == 1)
                        return TryEmit("c0s2_select_assassin",
                            "Assassin: Move & Limit Break (1 SP) are Instant; Dagger Thrust is Non-Instant (2x DMG from tile directly above).",
                            out hintKey, out tipMessage);
                    if (unitUId == 5)
                        return TryEmit("c0s2_select_physician",
                            "Physician: Heal! & Triage! (3 SP) are Half-Instant - they resolve right away, then end Physician's turn.",
                            out hintKey, out tipMessage);
                    if (unitUId == 3)
                        return TryEmit("c0s2_select_warrior",
                            "Warrior: Move & Push! (1 SP) are Instant; Axe Swing is Non-Instant (hits left/right at Instant end).",
                            out hintKey, out tipMessage);
                }
            }

            if (evt.EventId == PlotEventIds.SkillUsed)
            {
                CoachingSkillTiming timing = ClassifySkillTiming(evt.SkillId);
                if (timing == CoachingSkillTiming.HalfInstant)
                {
                    if (evt.SkillId == 3005)
                        return TryEmit("c0s2_used_triage",
                            "Half-Instant (Triage!): ally's Step Debt reset to 0 immediately so they can act now, and Physician's turn ended.",
                            out hintKey, out tipMessage);

                    return TryEmit("c0s2_used_half_instant",
                        "Half-Instant (Heal!): restored 1 HP + 1 SP immediately, then removed Physician from the Ready Queue.",
                        out hintKey, out tipMessage);
                }

                if (timing == CoachingSkillTiming.Instant)
                {
                    if (evt.SkillId == 3001)
                        return TryEmit("c0s2_used_limit_break",
                            "Instant (Limit Break): Move limit reset immediately - Assassin stays in the Ready Queue to leap again!",
                            out hintKey, out tipMessage);
                    if (evt.SkillId == 3003)
                        return TryEmit("c0s2_used_push",
                            "Instant (Push!): shoved the target 1 tile immediately - Warrior stays in the Ready Queue to act again!",
                            out hintKey, out tipMessage);

                    return TryEmit("c0s2_used_instant",
                        "Instant skill resolved immediately - this unit stays in the Blue Ready Queue to chain another skill.",
                        out hintKey, out tipMessage);
                }

                if (timing == CoachingSkillTiming.NonInstant)
                {
                    return TryEmit("c0s2_used_non_instant",
                        "Non-Instant (Delayed Attack): tile locked and unit's turn ended. Damage resolves at Instant end - watch if a ready Dummy moves!",
                        out hintKey, out tipMessage);
                }
            }

            if (evt.EventId == PlotEventIds.AttackQueued)
            {
                return TryEmit("c0s2_used_non_instant",
                    "Non-Instant (Delayed Attack): tile locked and unit's turn ended. Damage resolves at Instant end - watch if a ready Dummy moves!",
                    out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.EnemyActed)
            {
                return TryEmit("c0s2_dummy_moved",
                    "A Dummy moved! Because Non-Instant attacks resolve at Instant end, check red Step badges before locking targets.",
                    out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.WaitPressed && evt.Value > 0)
            {
                return TryEmit("c0s2_idle_ready_wait",
                    "Unused ready ally in the Blue Ready Queue. Command all ready units before pressing Wait.",
                    out hintKey, out tipMessage);
            }

            return false;
        }

        // ---------------------------------------------------------
        // C0_S3 (First Real 3v3 Battle vs Active Tactical AI)
        // ---------------------------------------------------------
        if (sceneId == 3)
        {
            if (evt.EventId == PlotEventIds.UnitSelected)
            {
                if (isEnemyUnit)
                    return TryEmit("c0s3_inspect_enemy",
                        "Enemy inspected: check their red Step counter and skill range before placing your units.",
                        out hintKey, out tipMessage);

                if (unitUId == 2)
                    return TryEmit("c0s3_select_paladin",
                        "Paladin: Advance into the lane and use Guard! (1 SP) to block incoming enemy damage.",
                        out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.WaitPressed && evt.Value > 0)
            {
                return TryEmit("c0s3_idle_ready_wait",
                    "Unused ready ally in the Blue Ready Queue. Act with every ready unit before pressing Wait.",
                    out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.EnemyActed)
            {
                return TryEmit("c0s3_enemy_acted",
                    "Enemy acted and gained Step Debt. Counterattack while their red Step counter is high.",
                    out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.UnitKilled && evt.RemainingEnemies > 0)
            {
                return TryEmit("c0s3_first_kill",
                    "1 enemy down. Focus the enemy with the lowest red Step counter next.",
                    out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.AllyLowHP)
            {
                return TryEmit("c0s3_ally_low_hp",
                    "An ally is at 1 HP. Pull back out of enemy range or cast Guard! before ending the Instant.",
                    out hintKey, out tipMessage);
            }

            if (evt.EventId == PlotEventIds.AllyFallen)
            {
                return TryEmit("c0s3_ally_fallen",
                    "An ally fell. Focus fire on damaged enemies to cut incoming attacks.",
                    out hintKey, out tipMessage);
            }
        }

        return false;
    }
}
