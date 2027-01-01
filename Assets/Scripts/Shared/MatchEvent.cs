using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public enum MatchEventType : byte
{
    InstantPaused,
    Ordered,   // a unit got a command
    Resolved,  // an effect happened: who was hit, what they gained
    Waited,    // the player chose to wait
    TimedOut,  // the player's time ran out
    NoneReady, // the team has no ready unit left, so nobody was asked
    GaveUp
}

/// <summary>
/// One thing that happened in the match: data only, the client finds its own words and pictures.
/// The server keeps all of them, so a player who comes back gets the whole battle log.
/// What is still going on (attacks that have not landed) is in TimelineData.attackOrders.
/// </summary>
public struct MatchEvent : INetworkSerializable
{
    public struct Hit : INetworkSerializable
    {
        public int UnitId, UId; // UId too: the unit may be gone by the time a player comes back
        public sbyte Team;
        public short Change;    // HP
        public bool Died;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref UnitId);
            s.SerializeValue(ref UId);
            s.SerializeValue(ref Team);
            s.SerializeValue(ref Change);
            s.SerializeValue(ref Died);
        }
    }

    public MatchEventType Type;
    public sbyte Team; // -1 = nobody's
    public short Instant;

    // Ordered and Resolved only
    public int UnitId, UId;
    public int SkillId;         // 0 = a passive, set off by the event before it
    public short CellX, CellY;  // Ordered: the cell it was aimed at

    // Resolved only
    public int EffectId;
    public Hit[] Hits;
    public int[] Gained;        // statuses the one target got, or the unit itself if it aimed at no one

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Type);
        s.SerializeValue(ref Team);
        s.SerializeValue(ref Instant);
        if (Type != MatchEventType.Ordered && Type != MatchEventType.Resolved) return;

        s.SerializeValue(ref UnitId);
        s.SerializeValue(ref UId);
        s.SerializeValue(ref SkillId);
        if (Type == MatchEventType.Ordered)
        {
            s.SerializeValue(ref CellX);
            s.SerializeValue(ref CellY);
            return;
        }
        s.SerializeValue(ref EffectId);
        if (!s.IsReader) { Hits ??= Array.Empty<Hit>(); Gained ??= Array.Empty<int>(); }
        s.SerializeValue(ref Hits);
        s.SerializeValue(ref Gained);
    }

    /// <summary>
    /// What one result did, by comparing the units before and after it. The server records it, the client shows it live:
    /// both use this, so the battle log looks the same after a reconnect.
    /// </summary>
    public static MatchEvent Of(ResolveResult result, int skillId, bool attack, int instant, List<UnitData> before, List<UnitData> after, Func<int, int> teamOf)
    {
        int team = teamOf(result.SourceUnitId);
        var hits = new List<Hit>();
        foreach (UnitData old in before)
        {
            UnitData now = after.Find(u => u.Id == old.Id);
            int change = (now?.CurrentHP ?? 0) - old.CurrentHP;
            bool aimedAt = skillId != 0 && old.Id != result.SourceUnitId && !(attack && teamOf(old.Id) == team)
                && result.TargetCells != null && result.TargetCells.Exists(c => c.x == old.CurrentCell.x && c.y == old.CurrentCell.y);
            if (change == 0 && !aimedAt) continue;
            hits.Add(new Hit { UnitId = old.Id, UId = old.UId, Team = (sbyte)teamOf(old.Id), Change = (short)change, Died = now == null || now.CurrentHP <= 0 });
        }

        var gained = new List<int>();
        if (skillId != 0 && hits.Count < 2)
        {
            int got = hits.Count == 1 ? hits[0].UnitId : result.SourceUnitId;
            ActiveEffectView[] had = before.Find(u => u.Id == got)?.ActiveEffects, has = after.Find(u => u.Id == got)?.ActiveEffects;
            foreach (ActiveEffectView effect in has ?? Array.Empty<ActiveEffectView>())
                if (had == null || !Array.Exists(had, e => e.EffectId == effect.EffectId && e.Stacks >= effect.Stacks))
                    gained.Add(effect.EffectId);
        }

        return new MatchEvent
        {
            Type = MatchEventType.Resolved,
            Team = (sbyte)team,
            Instant = (short)instant,
            UnitId = result.SourceUnitId,
            UId = before.Find(u => u.Id == result.SourceUnitId)?.UId ?? 0,
            SkillId = skillId,
            EffectId = result.EffectId,
            Hits = hits.ToArray(),
            Gained = gained.ToArray()
        };
    }
}
