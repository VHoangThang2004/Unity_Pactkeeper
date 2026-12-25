using UnityEngine;

/// <summary>
/// Canonical event IDs emitted by battle/client systems across all Story chapters (C0-C4).
/// </summary>
public static class PlotEventIds
{
    public const string MatchInitAtInstant0 = "MatchInitAtInstant0";
    public const string InstantPaused       = "InstantPaused";
    public const string PlayerTurn          = "PlayerTurn";
    public const string UnitSelected        = "UnitSelected";
    public const string SkillSelected       = "SkillSelected";
    public const string MoveUsed            = "MoveUsed";
    public const string AttackQueued        = "AttackQueued";
    public const string SkillUsed           = "SkillUsed";
    public const string SkillLimitReached   = "SkillLimitReached";
    public const string StepDebtIncurred    = "StepDebtIncurred";
    public const string WaitPressed         = "WaitPressed";
    public const string TimeFlowed          = "TimeFlowed";
    public const string UnitDamaged         = "UnitDamaged";
    public const string UnitKilled          = "UnitKilled";
    public const string EnemyActed          = "EnemyActed";
    public const string InstantWarning      = "InstantWarning";
    public const string MultiUnitReady      = "MultiUnitReady";
    public const string AllyLowHP           = "AllyLowHP";
    public const string AllyFallen          = "AllyFallen";
    public const string BattleWon           = "BattleWon";
    public const string TargetAimed         = "TargetAimed";
    public const string CardClosed          = "CardClosed";
    public const string PrepShown           = "PrepShown"; // battle setup is open: these lines play before the match
}

/// <summary>
/// Typed payload carried by the unified Event-Driven PlotDirector bus.
/// </summary>
public struct PlotEvent
{
    public string EventId;
    public int Instant;
    public int UnitId;
    public int SkillId;
    public Vector3Int TargetCell;
    public int RemainingEnemies;
    public int Value;
}

/// <summary>
/// Static event-driven bus for all story plots and tutorial beats across Chapters 0-4.
/// Game systems emit meaningful events via PlotDirector.Emit(evt) or PlotDirector.Trigger(id).
/// PlotSequencer subscribes and reacts cleanly without hardcoded per-scene polling hacks.
/// </summary>
public static class PlotDirector
{
    public static event System.Action<string> OnTrigger;
    public static event System.Action<PlotEvent> OnEvent;

    public static void Trigger(string triggerId)
    {
        if (string.IsNullOrEmpty(triggerId))
            return;

        Emit(new PlotEvent { EventId = triggerId });
    }

    public static void Emit(PlotEvent evt)
    {
        if (string.IsNullOrEmpty(evt.EventId))
            return;

        Debug.Log($"[PlotDirector] Event: {evt.EventId} (instant={evt.Instant}, unit={evt.UnitId}, skill={evt.SkillId}, enemiesLeft={evt.RemainingEnemies})");
        OnEvent?.Invoke(evt);
        OnTrigger?.Invoke(evt.EventId);
    }

    public static void Clear()
    {
        OnTrigger = null;
        OnEvent = null;
    }
}
