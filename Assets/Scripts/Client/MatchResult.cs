using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// A finished match as GET /api/match/history/{id} sends it, and what the result screen reads from it for one of the two players.
/// </summary>
[Serializable]
public class MatchResult
{
    public string matchId, player1Id, player2Id, player1Name, player2Name, mode, status;
    public Details result;

    [Serializable]
    public class Details
    {
        public string winnerId, forfeitPlayerId;
        public int durationSeconds, totalInstants;
        public bool isForfeit;
        public int player1RatingDelta, player2RatingDelta;
        public int player1ExpGained, player2ExpGained;
        public int player1GemsGained, player2GemsGained;
        public Team[] afterMatchTeamData;
    }

    [Serializable]
    public class Team
    {
        public string playerId;
        public int unitsAlive, totalUnits;
        public Unit[] units;
    }

    [Serializable]
    public class Unit
    {
        public int uId, damageDealt, damageTaken, healingDone, kills;
        public bool alive;
        public int diedAtInstant = -1, killedByUId = -1;
    }

    /// <summary>Killer is -1 when nobody dealt the last blow.</summary>
    public struct Kill
    {
        public int Instant, Killer, Victim;
        public bool Mine; // an enemy unit fell
    }

    public bool IsReady => status == "completed" && result != null;
    public bool IsDraw => string.IsNullOrEmpty(result.winnerId);

    public bool Won(string me)
    {
        if (IsDraw) return false;
        return result.isForfeit && !string.IsNullOrEmpty(result.forfeitPlayerId) ? result.forfeitPlayerId != me : result.winnerId == me;
    }

    private bool IsFirst(string me) => me == player1Id;
    public string EnemyName(string me)
    {
        string name = IsFirst(me) ? player2Name : player1Name;
        return string.IsNullOrEmpty(name) ? "Enemy" : name; // matches from before the server sent names
    }
    public int RatingDelta(string me) => IsFirst(me) ? result.player1RatingDelta : result.player2RatingDelta;
    public int Exp(string me) => IsFirst(me) ? result.player1ExpGained : result.player2ExpGained;
    public int Gems(string me) => IsFirst(me) ? result.player1GemsGained : result.player2GemsGained;

    public Team TeamOf(string me, bool enemy)
    {
        string id = enemy == IsFirst(me) ? player2Id : player1Id;
        return result.afterMatchTeamData?.FirstOrDefault(t => t.playerId == id) ?? new Team { units = Array.Empty<Unit>() };
    }

    /// <summary>Best first: most kills, then damage, then healing.</summary>
    public static List<Unit> Ranked(Team team) => (team.units ?? Array.Empty<Unit>())
        .OrderByDescending(u => u.kills).ThenByDescending(u => u.damageDealt).ThenByDescending(u => u.healingDone).ToList();

    public List<Kill> Kills(string me) => new[] { false, true }
        .SelectMany(enemy => Ranked(TeamOf(me, enemy)).Where(u => !u.alive)
            .Select(u => new Kill { Instant = Mathf.Max(0, u.diedAtInstant), Killer = u.killedByUId, Victim = u.uId, Mine = enemy }))
        .OrderBy(k => k.Instant).ToList();

    /// <summary>Why the match ended, seen from one player.</summary>
    public string Reason(string me)
    {
        bool won = Won(me);
        if (result.isForfeit) return won ? "The enemy gave up" : "You gave up";
        int mine = TeamOf(me, false).unitsAlive, theirs = TeamOf(me, true).unitsAlive;
        if (IsDraw) return mine == 0 && theirs == 0 ? "Both teams fell" : "Time ran out with equal units left";
        if (won) return theirs == 0 ? "All enemy units defeated" : "Time ran out, you had more units left";
        return mine == 0 ? "All your units fell" : "Time ran out, the enemy had more units left";
    }

    /// <summary>Where each kill stands on the timeline. Kills close together move apart, so none hides another.</summary>
    public static float[] Spread(IReadOnlyList<int> instants, int end, float width, float gap)
    {
        var x = new float[instants.Count];
        if (x.Length > 1) gap = Mathf.Min(gap, width / (x.Length - 1));
        for (int i = 0; i < x.Length; i++)
        {
            x[i] = width * instants[i] / Mathf.Max(1, end);
            if (i > 0) x[i] = Mathf.Max(x[i], x[i - 1] + gap);
        }
        for (int i = x.Length - 1; i >= 0; i--)
            x[i] = Mathf.Max(0f, Mathf.Min(x[i], width - gap * (x.Length - 1 - i)));
        return x;
    }
}
