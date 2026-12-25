using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Event-driven battle observer for all Story chapters (C0-C4).
/// Watches authoritative ClientMatchSession transitions and emits structured PlotEvents
/// onto PlotDirector without hardcoded per-scene checks.
/// </summary>
public class TutorialTrigger : MonoBehaviour
{
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientInteractionSystem interactionSystem;

    // Match-wide one-shot guards
    private bool _firedInitAtInstant0 = false;
    private bool _firedPlayerTurn = false;
    private bool _firedMultiUnitReady = false;
    private bool _firedEnemyActed = false;
    private bool _firedAllyLowHP = false;
    private bool _firedAllyFallen = false;
    private bool _firedInstantWarning = false;
    private bool _firedFirstKill = false;

    // Continuous state-change trackers (for multi-instant event emission)
    private int _lastPausedInstant = -1;
    private bool _wasTargetLocked = false;
    private int _lastSelectedUnitId = -1;
    private int _initialAllyCount = -1;
    private int _lastEnemyCount = -1;
    private int _lastCompletedResolveCount = 0;
    private bool _sawEnemyActionInResolve = false;
    private readonly Dictionary<int, int> _lastUnitNextStep = new();
    private readonly Dictionary<int, int> _lastUnitMoveUses = new();
    private readonly Dictionary<int, int> _lastUnitWeaponUses = new();
    private readonly Dictionary<int, int> _lastUnitClassUses = new();
    private readonly Dictionary<int, int> _lastUnitTrinketUses = new();
    private readonly Dictionary<int, int> _lastEnemyHp = new();
    private readonly Dictionary<int, int> _lastEnemyMaxHp = new();

    public void BindBattleReferences(ClientMatchSession matchSession, ClientInteractionSystem interaction)
    {
        if (matchSession != null) session = matchSession;
        if (interaction != null) interactionSystem = interaction;
    }

    void Update()
    {
        if (session == null)
        {
            session = FindAnyObjectByType<ClientMatchSession>();
            if (session == null) return;
        }
        if (interactionSystem == null)
            interactionSystem = FindAnyObjectByType<ClientInteractionSystem>();

        // 1. Detect enemy actions during resolve replay
        if (!_firedEnemyActed && session.LastResolve.HasResolve && session.LastResolve.ResolveResults != null)
        {
            foreach (var res in session.LastResolve.ResolveResults)
            {
                if (res.SourceUnitId > 0 && !session.IsMyUnit(res.SourceUnitId))
                {
                    _sawEnemyActionInResolve = true;
                    break;
                }
            }
        }

        // Only emit gameplay/UI plot events when snapshot sync is settled
        if (session.SyncState != SyncStateValue.Idle || session.CurrentToken < 0)
            return;

        int curInstant = session.Timeline.currentInstant;
        var ownedTeam = session.GetOwnedTeamData();
        var enemyTeam = session.GetEnemyTeamData();
        int enemyCount = session.CountRealUnits(enemyTeam);
        int ownedCount = session.CountRealUnits(ownedTeam);

        if (_initialAllyCount < 0 && ownedCount > 0)
            _initialAllyCount = ownedCount;
        if (_lastEnemyCount < 0 && enemyCount > 0)
            _lastEnemyCount = enemyCount;

        // 2. MatchInitAtInstant0 — fires once right when Instant 0 pauses (via Server Pause Ghost)
        if (!_firedInitAtInstant0 && curInstant == 0 && session.Timeline.isPaused && session.HasReadyGhostForMyTeam())
        {
            _firedInitAtInstant0 = true;
            PlotDirector.Emit(new PlotEvent
            {
                EventId = PlotEventIds.MatchInitAtInstant0,
                Instant = 0,
                RemainingEnemies = enemyCount
            });
        }

        // 3. InstantPaused & PlayerTurn & MultiUnitReady (supports both real ready units and Pause Ghosts)
        bool hasPlayerActorOrGhost = (session.ownedReadyUnitIds != null && session.ownedReadyUnitIds.Count > 0)
                                     || session.HasReadyGhostForMyTeam();
        if (session.Timeline.isPaused && session.IsMyTurn() && hasPlayerActorOrGhost)
        {
            if (!_firedPlayerTurn)
            {
                _firedPlayerTurn = true;
                PlotDirector.Emit(new PlotEvent
                {
                    EventId = PlotEventIds.PlayerTurn,
                    Instant = curInstant,
                    RemainingEnemies = enemyCount
                });
            }

            if (curInstant != _lastPausedInstant)
            {
                bool hadPreviousPaused = _lastPausedInstant >= 0;
                _lastPausedInstant = curInstant;
                PlotDirector.Emit(new PlotEvent
                {
                    EventId = PlotEventIds.InstantPaused,
                    Instant = curInstant,
                    RemainingEnemies = enemyCount
                });
                if (hadPreviousPaused)
                {
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.TimeFlowed,
                        Instant = curInstant,
                        RemainingEnemies = enemyCount
                    });
                }
            }

            if (!_firedMultiUnitReady && session.ownedReadyUnitIds.Count >= 2)
            {
                _firedMultiUnitReady = true;
                PlotDirector.Emit(new PlotEvent
                {
                    EventId = PlotEventIds.MultiUnitReady,
                    Instant = curInstant,
                    RemainingEnemies = enemyCount
                });
            }
        }

        // 4. Unit selection transition
        if (session.selectedUnitId != _lastSelectedUnitId)
        {
            _lastSelectedUnitId = session.selectedUnitId;
            if (_lastSelectedUnitId > 0)
            {
                PlotDirector.Emit(new PlotEvent
                {
                    EventId = PlotEventIds.UnitSelected,
                    Instant = curInstant,
                    UnitId = _lastSelectedUnitId,
                    RemainingEnemies = enemyCount
                });
            }
        }

        if (session.isTargetLocked != _wasTargetLocked)
        {
            _wasTargetLocked = session.isTargetLocked;
            if (_wasTargetLocked)
                PlotDirector.Emit(new PlotEvent { EventId = PlotEventIds.TargetAimed, Instant = curInstant, UnitId = session.selectedUnitId, SkillId = session.currentSkillId });
        }

        // 5. Track owned unit skill usage (MoveUsed, AttackQueued, SkillLimitReached, StepDebtIncurred)
        if (ownedTeam?.unitIds != null)
        {
            for (int i = 0; i < ownedTeam.unitIds.Count; i++)
            {
                var unit = session.GetUnitDataById(ownedTeam.unitIds[i]);
                if (unit == null || unit.IsGhost) continue;

                // Step debt incurred (0 -> >0)
                int prevDebt = _lastUnitNextStep.TryGetValue(unit.Id, out int pd) ? pd : 0;
                if (unit.NextStep > prevDebt && prevDebt == 0)
                {
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.StepDebtIncurred,
                        Instant = curInstant,
                        UnitId = unit.Id,
                        RemainingEnemies = enemyCount
                    });
                }
                _lastUnitNextStep[unit.Id] = unit.NextStep;

                // Skill usage tracking (uses monotonic UsageTotal so Half-Instant / Non-Instant skills
                // that close an Instant and trigger ResetInstantSkillUsage are never missed!)
                int moveUses = GetSkillUsageTotal(unit, unit.MovementSkillId);
                int prevMoveUses = _lastUnitMoveUses.TryGetValue(unit.Id, out int pm) ? pm : 0;
                if (moveUses > prevMoveUses)
                {
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.MoveUsed,
                        Instant = curInstant,
                        UnitId = unit.Id,
                        SkillId = unit.MovementSkillId,
                        RemainingEnemies = enemyCount
                    });
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.SkillUsed,
                        Instant = curInstant,
                        UnitId = unit.Id,
                        SkillId = unit.MovementSkillId,
                        RemainingEnemies = enemyCount
                    });
                    if (GetSkillUsageThisInstant(unit, unit.MovementSkillId) >= 1)
                    {
                        PlotDirector.Emit(new PlotEvent
                        {
                            EventId = PlotEventIds.SkillLimitReached,
                            Instant = curInstant,
                            UnitId = unit.Id,
                            SkillId = unit.MovementSkillId,
                            RemainingEnemies = enemyCount
                        });
                    }
                }
                _lastUnitMoveUses[unit.Id] = moveUses;

                int weaponUses = GetSkillUsageTotal(unit, unit.WeaponSkillId);
                int prevWeaponUses = _lastUnitWeaponUses.TryGetValue(unit.Id, out int pw) ? pw : 0;
                if (weaponUses > prevWeaponUses)
                {
                    if (unit.WeaponSkillId != 2005) // 2005 is Physician Heal! (Half-Instant), not a Delayed Weapon Attack
                    {
                        PlotDirector.Emit(new PlotEvent
                        {
                            EventId = PlotEventIds.AttackQueued,
                            Instant = curInstant,
                            UnitId = unit.Id,
                            SkillId = unit.WeaponSkillId,
                            RemainingEnemies = enemyCount
                        });
                    }
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.SkillUsed,
                        Instant = curInstant,
                        UnitId = unit.Id,
                        SkillId = unit.WeaponSkillId,
                        RemainingEnemies = enemyCount
                    });
                }
                _lastUnitWeaponUses[unit.Id] = weaponUses;

                int classUses = GetSkillUsageTotal(unit, unit.ClassSkillId);
                int prevClassUses = _lastUnitClassUses.TryGetValue(unit.Id, out int pc) ? pc : 0;
                if (classUses > prevClassUses)
                {
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.SkillUsed,
                        Instant = curInstant,
                        UnitId = unit.Id,
                        SkillId = unit.ClassSkillId,
                        RemainingEnemies = enemyCount
                    });
                }
                _lastUnitClassUses[unit.Id] = classUses;

                int trinketUses = GetSkillUsageTotal(unit, unit.TrinketSkillId);
                int prevTrinketUses = _lastUnitTrinketUses.TryGetValue(unit.Id, out int pt) ? pt : 0;
                if (trinketUses > prevTrinketUses)
                {
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.SkillUsed,
                        Instant = curInstant,
                        UnitId = unit.Id,
                        SkillId = unit.TrinketSkillId,
                        RemainingEnemies = enemyCount
                    });
                }
                _lastUnitTrinketUses[unit.Id] = trinketUses;
            }
        }

        // 6. Enemy damage & kill detection
        var currentEnemyIds = new HashSet<int>();
        if (enemyTeam?.unitIds != null)
        {
            for (int i = 0; i < enemyTeam.unitIds.Count; i++)
            {
                var foe = session.GetUnitDataById(enemyTeam.unitIds[i]);
                if (foe == null || foe.IsGhost) continue;
                currentEnemyIds.Add(foe.Id);
                if (_lastEnemyHp.TryGetValue(foe.Id, out int prevHp) && foe.CurrentHP < prevHp)
                {
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.UnitDamaged,
                        Instant = curInstant,
                        UnitId = foe.Id,
                        RemainingEnemies = enemyCount,
                        Value = prevHp - foe.CurrentHP
                    });
                }
                _lastEnemyHp[foe.Id] = foe.CurrentHP;
                _lastEnemyMaxHp[foe.Id] = foe.MaxHP;
            }
        }

        if (_lastEnemyCount > 0 && enemyCount < _lastEnemyCount)
        {
            int killedOneShotMaxHp = 0;
            int killedUnitId = -1;
            foreach (var kv in _lastEnemyHp)
            {
                if (!currentEnemyIds.Contains(kv.Key))
                {
                    killedUnitId = kv.Key;
                    // If the unit died from full HP (e.g. 2 HP -> 0 HP Ambush 1-shot), pass its MaxHP in Value
                    int maxHp = _lastEnemyMaxHp.TryGetValue(kv.Key, out int mh) ? mh : kv.Value;
                    if (kv.Value >= maxHp && maxHp > killedOneShotMaxHp)
                        killedOneShotMaxHp = maxHp;
                }
            }

            _lastEnemyCount = enemyCount;
            PlotDirector.Emit(new PlotEvent
            {
                EventId = PlotEventIds.UnitKilled,
                Instant = curInstant,
                UnitId = killedUnitId,
                RemainingEnemies = enemyCount,
                Value = killedOneShotMaxHp
            });
            if (!_firedFirstKill)
                _firedFirstKill = true;
            if (enemyCount == 0)
            {
                PlotDirector.Emit(new PlotEvent
                {
                    EventId = PlotEventIds.BattleWon,
                    Instant = curInstant,
                    RemainingEnemies = 0
                });
            }
        }

        // 7. Timed challenge warning (e.g. C0_S2 <= 6 instants remaining with dummies still up)
        if (!_firedInstantWarning
            && session.Timeline.maxInstant > 0
            && session.Timeline.maxInstant < 100
            && enemyCount > 0
            && (session.Timeline.maxInstant - curInstant) <= 6
            && session.Timeline.isPaused
            && session.IsMyTurn())
        {
            _firedInstantWarning = true;
            PlotDirector.Emit(new PlotEvent
            {
                EventId = PlotEventIds.InstantWarning,
                Instant = curInstant,
                RemainingEnemies = enemyCount
            });
        }

        // 8. Free-play reactive combat coaching triggers
        if (TutorialContext.IsFreePlayBattle)
        {
            if (!_firedEnemyActed && _sawEnemyActionInResolve && session.Timeline.isPaused && session.IsMyTurn())
            {
                _firedEnemyActed = true;
                PlotDirector.Emit(new PlotEvent
                {
                    EventId = PlotEventIds.EnemyActed,
                    Instant = curInstant,
                    RemainingEnemies = enemyCount
                });
            }

            if (ownedTeam?.unitIds != null)
            {
                if (!_firedAllyFallen && _initialAllyCount > 0 && ownedCount < _initialAllyCount)
                {
                    _firedAllyFallen = true;
                    PlotDirector.Emit(new PlotEvent
                    {
                        EventId = PlotEventIds.AllyFallen,
                        Instant = curInstant,
                        RemainingEnemies = enemyCount
                    });
                }

                if (!_firedAllyLowHP)
                {
                    for (int i = 0; i < ownedTeam.unitIds.Count; i++)
                    {
                        var unit = session.GetUnitDataById(ownedTeam.unitIds[i]);
                        if (unit != null && !unit.IsGhost && unit.MaxHP > 1 && unit.CurrentHP > 0 && unit.CurrentHP <= 1)
                        {
                            _firedAllyLowHP = true;
                            PlotDirector.Emit(new PlotEvent
                            {
                                EventId = PlotEventIds.AllyLowHP,
                                Instant = curInstant,
                                UnitId = unit.Id,
                                RemainingEnemies = enemyCount
                            });
                            break;
                        }
                    }
                }
            }
        }

        _lastCompletedResolveCount = session.CompletedResolveCount;
    }

    private static int GetSkillUsageThisInstant(UnitData unit, int skillId)
    {
        if (unit?.SkillUsages == null || skillId <= 0) return 0;
        for (int i = 0; i < unit.SkillUsages.Length; i++)
        {
            if (unit.SkillUsages[i].SkillId == skillId)
                return unit.SkillUsages[i].UsageThisInstant;
        }
        return 0;
    }

    private static int GetSkillUsageTotal(UnitData unit, int skillId)
    {
        if (unit?.SkillUsages == null || skillId <= 0) return 0;
        for (int i = 0; i < unit.SkillUsages.Length; i++)
        {
            if (unit.SkillUsages[i].SkillId == skillId)
                return unit.SkillUsages[i].UsageTotal;
        }
        return 0;
    }

    public void ResetAll()
    {
        _firedInitAtInstant0 = false;
        _firedPlayerTurn = false;
        _firedMultiUnitReady = false;
        _firedEnemyActed = false;
        _firedAllyLowHP = false;
        _firedAllyFallen = false;
        _firedInstantWarning = false;
        _firedFirstKill = false;
        _lastPausedInstant = -1;
        _lastSelectedUnitId = -1;
        _initialAllyCount = -1;
        _lastEnemyCount = -1;
        _lastCompletedResolveCount = 0;
        _sawEnemyActionInResolve = false;
        _lastUnitNextStep.Clear();
        _lastUnitMoveUses.Clear();
        _lastUnitWeaponUses.Clear();
        _lastUnitClassUses.Clear();
        _lastUnitTrinketUses.Clear();
        _lastEnemyHp.Clear();
        _lastEnemyMaxHp.Clear();
    }
}
