using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// What every unit did in this match, one row per action. No UI here.
/// A queued attack gets its row when it is confirmed (read from the ids in the server's log line) and its outcome when it lands.
/// Everything else gets its row from the result itself.
/// </summary>
public class BattleLog
{
    public struct Face
    {
        public int Id;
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
        public Vector3Int Cell;    // aimed at, seen from Origin
        public Vector3Int? Origin; // where the attacker stood when it confirmed. null = unknown
    }

    private static readonly Regex Order = new("ID (\\d+) SID (\\d+)\".*\"Cell (-?\\d+) (-?\\d+)\"");

    public readonly List<Row> Rows = new();

    private readonly ClientMatchSession session;
    private readonly ClientScene scene;
    private readonly Dictionary<int, Face> faces = new(); // kept: the unit may be dead by the time its row is drawn
    private Row lastLanded;

    public BattleLog(ClientMatchSession session, ClientScene scene)
    {
        this.session = session;
        this.scene = scene;
    }

    /// <summary>After every snapshot: adds the attacks confirmed in this instant, closes those that will never land.</summary>
    public void ReadOrders(bool joinedNow)
    {
        foreach (UnitData unit in session.units) FaceOf(unit.Id);

        int instant = session.Timeline.currentInstant;
        bool landed = session.DelayedResolvedInstant == instant; // this instant's attacks are done
        if (landed || Rows.Exists(r => r.Waiting && r.Instant != instant)) CancelWaiting();
        if (landed) return;

        string[] lines = session.Timeline.timelinelog ?? System.Array.Empty<string>();
        for (int i = System.Array.FindLastIndex(lines, l => l.Contains("paused")) + 1; i < lines.Length; i++)
        {
            Match order = Order.Match(lines[i]);
            if (!order.Success) continue;
            int Id(int group) => int.Parse(order.Groups[group].Value);
            SkillDefinition skill = scene.skillLibrary.Get(Id(2));
            UnitData unit = session.GetUnitDataById(Id(1));
            if (unit == null || !IsAttack(skill) || Rows.Exists(r => r.Instant == instant && r.UnitId == unit.Id && r.Skill == skill)) continue;

            Row row = Add(unit.Id, skill);
            row.Waiting = true;
            row.Cell = new Vector3Int(Id(3), Id(4), 0);
            if (!joinedNow) row.Origin = unit.CurrentCell; // after a reconnect it may have been moved already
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
        bool passive = result.EffectId >= 20000; // set off by the action before it, so it belongs to that row
        bool attack = false;
        Row row = lastLanded;
        if (!passive)
        {
            row = Rows.Find(r => r.Waiting && r.UnitId == result.SourceUnitId && Has(r.Skill, result.EffectId));
            if (row == null)
            {
                SkillDefinition skill = SkillOf(before.Find(u => u.Id == result.SourceUnitId), result.EffectId);
                if (skill == null) return;
                row = Add(result.SourceUnitId, skill);
            }
            lastLanded = row;
            attack = IsAttack(row.Skill);
        }
        if (row == null) return;

        foreach (UnitData old in before)
        {
            UnitData now = session.GetUnitDataById(old.Id);
            int change = (now?.CurrentHP ?? 0) - old.CurrentHP;
            bool aimedAt = !passive && old.Id != result.SourceUnitId && !(attack && FaceOf(old.Id).Mine == row.Actor.Mine)
                && result.TargetCells != null && result.TargetCells.Exists(c => c.x == old.CurrentCell.x && c.y == old.CurrentCell.y);
            if (change == 0 && !aimedAt) continue;
            row.Hits.Add(new Hit
            {
                Unit = FaceOf(old.Id),
                Number = change > 0 ? "+" + change : change < 0 || attack ? change.ToString() : "",
                Died = now == null || now.CurrentHP <= 0
            });
        }
        if (!passive && row.Hits.Count < 2)
        {
            int got = row.Hits.Count == 1 ? row.Hits[0].Unit.Id : result.SourceUnitId;
            ActiveEffectView[] had = before.Find(u => u.Id == got)?.ActiveEffects, has = session.GetUnitDataById(got)?.ActiveEffects;
            if (has != null)
                foreach (ActiveEffectView effect in has)
                {
                    bool isNew = had == null || !System.Array.Exists(had, e => e.EffectId == effect.EffectId && e.Stacks >= effect.Stacks);
                    Sprite icon = isNew && scene.effectRegistry.Exists(effect.EffectId) ? scene.effectRegistry.Get(effect.EffectId).statusIcon : null;
                    if (icon != null) row.Gained.Add(icon);
                }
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

    /// <summary>The cell a waiting attack would land on now: its aim moves along with the attacker.</summary>
    public Vector3Int? AimedCell(Row row)
    {
        UnitData attacker = session.GetUnitDataById(row.UnitId);
        if (attacker == null || row.Origin == null) return null;
        return row.Cell + attacker.CurrentCell - row.Origin.Value;
    }

    private Row Add(int unitId, SkillDefinition skill)
    {
        var row = new Row { Instant = session.Timeline.currentInstant, UnitId = unitId, Actor = FaceOf(unitId), Skill = skill };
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
        ClientUnit unit = scene.GetSceneUnitById(unitId);
        if (unit == null) return default;
        return faces[unitId] = new Face { Id = unitId, Portrait = unit.unitImg, Mine = session.IsMyUnit(unitId) };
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
