using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What every unit did in this match, one row per action. No UI here.
/// A queued attack gets its row when it is confirmed (the server sends the list of waiting attacks) and its outcome when it lands.
/// Everything else gets its row from the result itself.
/// </summary>
public class BattleLog
{
    public struct Face
    {
        public int Id, Team;
        public Sprite Portrait;
        public bool Mine;
    }

    public struct Hit
    {
        public Face Unit;
        public string Number; // HP change, "" = none
        public bool Died;
    }

    public class Row
    {
        public int Instant, UnitId;
        public Face Actor;
        public SkillDefinition Skill;
        public bool Waiting;    // a queued attack that still has to land
        public float Age;       // seconds it has been finished and in view
        public string Note = ""; // "missed", "cancelled"
        public readonly List<Hit> Hits = new();
        public readonly List<Sprite> Gained = new(); // statuses the one target got, or the unit itself if it aimed at no one
        public Vector3Int[] Cells = System.Array.Empty<Vector3Int>(); // what it would hit, seen from Origin; the aimed cell first
        public Vector3Int Origin;  // where the attacker stood in that snapshot; a push shown after it moves the aim too
    }

    public readonly List<Row> Rows = new();

    private readonly ClientMatchSession session;
    private readonly ClientScene scene;
    private readonly Dictionary<int, Face> faces = new(); // kept: the unit may be dead by the time its row is drawn
    private Row lastLanded;

    /// <summary>Where the last result hit nobody, if it was an attack.</summary>
    public Vector3Int? MissedAt { get; private set; }

    public BattleLog(ClientMatchSession session, ClientScene scene)
    {
        this.session = session;
        this.scene = scene;
    }

    /// <summary>After every snapshot: adds newly ordered attacks, moves the aim of the known ones, closes those the server dropped.</summary>
    public void ReadOrders()
    {
        foreach (UnitData unit in session.units) FaceOf(unit.Id);

        int instant = session.Timeline.currentInstant;
        AttackOrder[] orders = session.Timeline.attackOrders ?? System.Array.Empty<AttackOrder>();
        foreach (Row row in Rows)
            if (row.Waiting && !(row.Instant == instant && System.Array.Exists(orders, o => o.UnitId == row.UnitId && o.SkillId == row.Skill.skillId)))
                Finish(row, "cancelled");

        foreach (AttackOrder order in orders)
        {
            SkillDefinition skill = scene.skillLibrary.Get(order.SkillId);
            UnitData unit = session.GetUnitDataById(order.UnitId);
            if (unit == null || skill == null || order.Cells.Length == 0) continue;

            Row row = Rows.Find(r => r.Waiting && r.UnitId == unit.Id && r.Skill == skill);
            if (row == null)
            {
                row = Add(instant, unit.Id, skill);
                row.Waiting = true;
            }
            row.Cells = order.Cells;
            row.Origin = unit.CurrentCell;
        }
    }

    /// <summary>The instant is over: what still waits will never land (its attacker died, or only an ally stood there).</summary>
    public void CancelWaiting()
    {
        foreach (Row row in Rows)
            if (row.Waiting) Finish(row, "cancelled");
    }

    /// <summary>A result has just changed the units. `before` = the units as they were.</summary>
    public void Land(ResolveResult result, List<UnitData> before)
    {
        MissedAt = null;
        SkillDefinition skill = null;
        if (result.EffectId < 20000) // a passive is set off by the action before it, so it belongs to that row
        {
            skill = Rows.Find(r => r.Waiting && r.UnitId == result.SourceUnitId && Has(r.Skill, result.EffectId))?.Skill
                ?? SkillOf(before.Find(u => u.Id == result.SourceUnitId), result.EffectId);
            if (skill == null) return;
        }
        Land(MatchEvent.Of(result, skill?.skillId ?? 0, IsAttack(skill), session.Timeline.currentInstant, before, session.units, id => FaceOf(id).Team));
        if (skill != null && lastLanded.Note == "missed") MissedAt = AimedCell(lastLanded);
    }

    /// <summary>For a player who has just (re)joined: every row so far, from the server's list.</summary>
    public void ReadHistory(MatchEvent[] events)
    {
        foreach (MatchEvent e in events ?? System.Array.Empty<MatchEvent>())
        {
            if (e.Type == MatchEventType.InstantPaused) CancelWaiting();
            else if (e.Type == MatchEventType.Resolved) Land(e);
            else if (e.Type == MatchEventType.Ordered)
            {
                FaceOf(e.UnitId, e.UId, e.Team);
                SkillDefinition skill = scene.skillLibrary.Get(e.SkillId);
                if (IsAttack(skill)) Add(e.Instant, e.UnitId, skill).Waiting = true;
            }
        }
        foreach (Row row in Rows) row.Age = 999f; // old news: only in the window, not flying in beside the board
    }

    private void Land(MatchEvent e)
    {
        FaceOf(e.UnitId, e.UId, e.Team);
        SkillDefinition skill = e.SkillId == 0 ? null : scene.skillLibrary.Get(e.SkillId);
        bool attack = IsAttack(skill);
        if (skill != null)
            lastLanded = Rows.Find(r => r.Waiting && r.UnitId == e.UnitId && r.Skill == skill) ?? Add(e.Instant, e.UnitId, skill);
        Row row = lastLanded;
        if (row == null) return;

        foreach (MatchEvent.Hit hit in e.Hits)
            row.Hits.Add(new Hit
            {
                Unit = FaceOf(hit.UnitId, hit.UId, hit.Team),
                Number = hit.Change > 0 ? "+" + hit.Change : hit.Change < 0 || attack ? hit.Change.ToString() : "",
                Died = hit.Died
            });
        foreach (int effectId in e.Gained)
        {
            Sprite icon = scene.effectRegistry.Exists(effectId) ? scene.effectRegistry.Get(effectId).statusIcon : null;
            if (icon != null) row.Gained.Add(icon);
        }
        bool moved = row.Skill.skillId / 1000 == 1;
        Finish(row, attack && row.Hits.Count == 0 ? "missed" : moved ? "moved" : row.Note);
    }

    /// <summary>Who a waiting attack would hit if it landed now. The aim moves along with the attacker, like on the server.</summary>
    public Face? TargetOf(Row row)
    {
        Vector3Int? cell = AimedCell(row);
        if (cell == null) return null;
        UnitData target = session.GetUnitDataAt(cell.Value);
        if (target == null) return null;
        Face face = FaceOf(target.Id);
        return face.Mine == row.Actor.Mine ? null : face;
    }

    /// <summary>The cell a waiting attack would land on now.</summary>
    public Vector3Int? AimedCell(Row row)
    {
        foreach (Vector3Int cell in AimedCells(row)) return cell;
        return null;
    }

    /// <summary>Every cell a waiting attack would hit now: the aim moves along with the attacker.</summary>
    public IEnumerable<Vector3Int> AimedCells(Row row)
    {
        UnitData attacker = session.GetUnitDataById(row.UnitId);
        if (attacker == null) yield break;
        foreach (Vector3Int cell in row.Cells) yield return cell + attacker.CurrentCell - row.Origin;
    }

    private Row Add(int instant, int unitId, SkillDefinition skill)
    {
        var row = new Row { Instant = instant, UnitId = unitId, Actor = FaceOf(unitId), Skill = skill };
        Rows.Add(row);
        return row;
    }

    private static void Finish(Row row, string note)
    {
        row.Waiting = false;
        row.Note = note;
    }

    private Face FaceOf(int unitId)
    {
        if (faces.TryGetValue(unitId, out Face face)) return face;
        UnitData unit = session.GetUnitDataById(unitId);
        return unit == null ? new Face { Team = -1 } : FaceOf(unitId, unit.UId, session.IsMyUnit(unitId) ? session.GetMyTeam() : 1 - session.GetMyTeam());
    }

    // From the server's list: works for a unit that is no longer on the board
    private Face FaceOf(int unitId, int uId, int team)
    {
        if (faces.TryGetValue(unitId, out Face face)) return face;
        GameObject prefab = scene.unitPrefabRegistry.Get(uId);
        return faces[unitId] = new Face { Id = unitId, Team = team, Mine = team == session.GetMyTeam(), Portrait = prefab != null ? prefab.GetComponent<ClientUnit>()?.unitImg : null };
    }

    private static bool Has(SkillDefinition skill, int effectId) => System.Array.IndexOf(skill.effectIds, effectId) >= 0;

    private bool IsAttack(SkillDefinition skill) => skill != null && skill.effectIds.Length > 0
        && scene.effectRegistry.Exists(skill.effectIds[0]) && scene.effectRegistry.Get(skill.effectIds[0]).InstantType == InstantType.NonInstant;

    private SkillDefinition SkillOf(UnitData unit, int effectId)
    {
        if (unit == null) return null;
        foreach (int id in new[] { unit.MovementSkillId, unit.WeaponSkillId, unit.ClassSkillId, unit.TrinketSkillId })
        {
            SkillDefinition skill = id > 0 ? scene.skillLibrary.Get(id) : null;
            if (skill != null && Has(skill, effectId)) return skill;
        }
        return null;
    }
}
