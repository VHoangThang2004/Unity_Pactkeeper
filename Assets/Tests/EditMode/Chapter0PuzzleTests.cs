using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Plays the intended solution of every Chapter 0 puzzle with the real maps, skills, Steps, SP and damage.
/// Fails when a balance change makes a puzzle unsolvable, or a line in a script untrue.
/// </summary>
public class Chapter0PuzzleTests
{
    private const int A = 1, W = 3;            // UIds
    private const int Move = 0, Hit = 1, Class = 2;

    private GameObject _host;
    private GridMapAsset _unusedMap;
    private ServerMatchSession _session;
    private StoryEncounterConfig _cfg;
    private GridMapAsset _map;
    private SpeedConfig _speeds;
    private Dictionary<int, UnitData> _heroes;
    private List<UnitData> _dummies;

    [TearDown]
    public void TearDown() { if (_host != null) UnityEngine.Object.DestroyImmediate(_host); }

    // scene, then (Instant, unit, skill, x, y)
    private static readonly Dictionary<int, (int t, int u, int s, int x, int y)[]> Solutions = new()
    {
        [1] = new[] { (0, A, Move, 1, 0) },
        [2] = new[] { (0, A, Move, 0, 0), (2, A, Move, 2, 1) },
        [3] = new[] { (0, A, Move, -1, 0), (2, A, Move, 1, 1), (4, A, Move, 3, 0) },
        [4] = new[] { (1, A, Move, -1, -1), (3, A, Move, 1, 0) },
        [5] = new[] { (0, A, Hit, 0, 0) },
        [6] = new[] { (1, A, Move, 0, 0), (1, A, Hit, 0, -1) },
        [7] = new[] { (1, A, Move, 0, 0), (1, A, Class, 0, 0), (1, A, Move, 2, 1), (1, A, Hit, 2, 0) },
        [8] = new[] { (7, A, Move, -1, -1), (9, A, Move, 1, 0), (9, A, Hit, 2, 0), (15, A, Move, 3, -1), (15, A, Class, 3, -1), (15, A, Move, 2, 1), (15, A, Hit, 2, 0) },
        [9] = new[] { (1, W, Move, 1, 0), (1, W, Hit, 2, 0), (1, A, Hit, -2, 0) },
        [10] = new[] { (1, W, Class, 0, 1), (1, A, Hit, 0, 2) },
        [11] = new[] { (1, A, Move, -2, 0), (3, A, Move, -1, 2), (5, W, Class, 0, 1), (5, A, Hit, 0, 2) },
        [12] = new[] { (3, A, Move, 0, 2), (5, A, Move, 2, 1), (5, A, Hit, 2, 0), (5, W, Class, 1, 0), (5, W, Move, 1, 0), (5, W, Hit, 2, 0) },
    };

    // Plausible wrong tries that must lose
    private static readonly Dictionary<int, (int t, int u, int s, int x, int y)[]> Misses = new()
    {
        [6] = new[] { (1, A, Move, -1, -1), (1, A, Hit, 0, -1) },                                 // from the side: 1 of 2 HP
        [12] = new[] { (3, W, Hit, 1, 0) },                                                       // swings too early
    };

    private static IEnumerable<int> Scenes => Solutions.Keys;
    private static IEnumerable<int> MissScenes => Misses.Keys;

    [TestCaseSource(nameof(Scenes))]
    public void Solution_WinsInTime(int scene)
    {
        Load(scene);
        Assert.IsTrue(Play(Solutions[scene]), $"C0_S{scene}: the intended solution does not win.");
        int limit = _cfg.challengeRules.maxInstantsLimit;
        if (limit > 0) Assert.LessOrEqual(Solutions[scene].Last().t, limit);
    }

    [TestCaseSource(nameof(MissScenes))]
    public void Miss_DoesNotWin(int scene)
    {
        Load(scene);
        Assert.IsFalse(Play(Misses[scene]));
        Assert.IsTrue(_heroes.Values.All(u => u.CurrentStep > 0 && LastInstant() + u.CurrentStep > _cfg.challengeRules.maxInstantsLimit || u.UId != Misses[scene][0].u),
            $"C0_S{scene}: that unit gets another turn in time, so the script's \"too late\" is wrong.");
        int LastInstant() => Misses[scene].Last().t;
    }

    // Jumps needed with only Sneaky Steps: 1, 2 and 3 for the first puzzles; in puzzle 4 the tile next to the goal is the slow way
    [TestCase(1, 1), TestCase(2, 2), TestCase(3, 3), TestCase(4, 2)]
    public void FewestJumps(int scene, int expected)
    {
        Load(scene);
        Vector2Int goal = _map.goalCells.Single();
        Assert.AreEqual(expected, Jumps(_map.GetSpawn(0), goal));
        if (scene != 4) return;
        Assert.AreEqual(3, Jumps(new Vector2Int(0, 0), goal), "The tile next to the goal must be the slow way.");
        int second = 1 + 2; // first pause at 1, a jump costs 2 Steps
        Assert.Greater(second + 2, _cfg.challengeRules.maxInstantsLimit, "Three jumps must be too many.");
    }

    [Test]
    public void EveryPuzzle_IsWiredFromMapToScenes()
    {
        foreach (int scene in Scenes)
        {
            Load(scene);
            Assert.AreEqual(_cfg.aiUnits.Count == 0, _map.HasGoal, $"C0_S{scene}: a battle needs an enemy or a goal tile.");
            Assert.IsTrue(_cfg.waitForClientTutorialComplete, $"C0_S{scene}: waiting must not end the match.");
            var plot = PactkeeperTestFixture.LoadAsset<PlotConfig>($"Assets/Data/Client/Story/Plot_C0_S{scene}.asset");
            Assert.IsNotEmpty(plot.goalText);
            Assert.AreEqual(_cfg.challengeRules.maxInstantsLimit > 0, !string.IsNullOrEmpty(plot.missTip), $"C0_S{scene}: a tip for every puzzle that can be lost.");
            Assert.AreEqual(PlotNodeType.CompleteAndExit, plot.nodes.Last().type);
            foreach (PlotNode n in plot.nodes.Where(n => n.type == PlotNodeType.GuidedCellClick))
                Assert.IsTrue(_session.Map.IsWalkable(n.targetCell.x, n.targetCell.y), $"C0_S{scene}: {n.targetCell} is not on the board.");
            foreach (var (profile, kind) in new[] { ("Windows", ""), ("Linux Server", "_Server") })
                StringAssert.Contains($"/C0_S{scene}{kind}.unity", System.IO.File.ReadAllText($"Assets/Settings/Build Profiles/{profile}.asset"), $"{profile} build list");

            // Client map: the clickable tiles are exactly the walkable cells
            var movable = _map.tilemapPrefab.GetComponent<MapPrefab>().movableTilemap;
            for (int x = -4; x <= 4; x++)
                for (int y = -3; y <= 3; y++)
                    Assert.AreEqual(_session.Map.IsWalkable(x, y), movable.HasTile(new Vector3Int(x, y, 0)), $"C0_S{scene}: tile ({x},{y})");
        }
    }

    [Test]
    public void GoalTile_DecidesTheBattle_OnlyWhenReached()
    {
        Load(1);
        var timeline = _host.AddComponent<ServerTimelineManager>();
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        typeof(ServerTimelineManager).GetField("session", any).SetValue(timeline, _session);
        timeline.isPvE = true;
        bool Decided() => (bool)typeof(ServerTimelineManager).GetMethod("HasTeamElimination", any).Invoke(timeline, null);

        Assert.IsFalse(Decided(), "No enemy on the map must not count as a win.");
        _heroes[A].CurrentCell = new Vector3Int(1, 0, 0);
        Assert.IsTrue(Decided());
    }

    // -------------------------------------------------------------------------

    private void Load(int scene)
    {
        TearDown();
        var reg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        reg.Init();
        _cfg = reg.Get(0, scene);
        var maps = PactkeeperTestFixture.LoadAsset<MapRegistry>(PactkeeperTestFixture.MapRegistryPath);
        maps.Init();
        _map = maps.Get(_cfg.mapId);

        _session = PactkeeperTestFixture.CreateHeadlessServerSession(out _host, out _unusedMap, new List<UnitData>(), new List<int>(), new List<int>());
        _session.Map.Init(_map);
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        typeof(ServerMatchSession).GetProperty("MapAsset", any).SetValue(_session, _map);

        // The game's own list (server: SpeedConfig of the match scene)
        _speeds = PactkeeperTestFixture.LoadAsset<SpeedConfig>("Assets/Data/Server/SpeedConfig_PVP_Patch1.asset");
        var spawner = _host.AddComponent<ServerSpawnManager>();
        typeof(ServerSpawnManager).GetField("session", any).SetValue(spawner, _session);
        typeof(ServerSpawnManager).GetField("speedConfig", any).SetValue(spawner, _speeds);
        typeof(ServerSpawnManager).GetField("suppressSpawnRpcs", any).SetValue(spawner, true);

        UnitData Spawn(int team, int i, StoryUnitEntry e)
        {
            Vector2Int c = _map.GetSpawn(team, i);
            UnitData u = spawner.SpawnUnit(team, e.ToUnitLoadout(), c.x, c.y);
            Assert.IsNotNull(u, $"C0_S{scene}: spawn {c} is blocked.");
            return u;
        }
        _heroes = _cfg.playerUnits.Select((e, i) => Spawn(0, i, e)).ToDictionary(u => u.UId);
        _dummies = _cfg.aiUnits.Select((e, i) => Spawn(1, i, e)).ToList();
    }

    // Same order as ServerTimelineManager.TimelineLoop: SP, tick, commands, landing hits, Step costs
    private bool Play((int t, int u, int s, int x, int y)[] commands)
    {
        int spRest = PactkeeperTestFixture.LoadAsset<MatchConfig>("Assets/Data/Shared/MatchConfig/SingleStoryMatchConfig.asset").conseRegenCap;
        var cost = new Dictionary<int, float>();
        for (int t = 0; t <= commands.Last().t; t++)
        {
            foreach (UnitData u in _heroes.Values)
            {
                if (cost.ContainsKey(u.Id) || u.CurrentSkillPoint >= u.MaxSkillPoint) u.ConsecutiveRegenInstants = 0;
                else if (++u.ConsecutiveRegenInstants >= spRest) { u.ConsecutiveRegenInstants = 0; u.CurrentSkillPoint++; }
                if (u.CurrentStep > 0) u.CurrentStep--;
            }
            cost.Clear();
            _session.ResetInstantSkillUsage();
            _session.CurrentInstant = t;

            var landing = new List<Action>();
            var done = new HashSet<int>(); // an attack ends the unit's turn
            foreach (var c in commands.Where(c => c.t == t))
            {
                UnitData unit = _heroes[c.u];
                int skillId = c.s == Move ? unit.MovementSkillId : c.s == Hit ? unit.WeaponSkillId : unit.ClassSkillId;
                SkillDefinition skill = _session.skillLibrary.Get(skillId);
                string what = $"Instant {t}: {skill?.skillName} on ({c.x},{c.y})";
                Assert.IsNotNull(skill, $"Instant {t}: unit {c.u} does not have that skill.");
                Assert.AreEqual(0, unit.CurrentStep, $"{what}: not ready.");
                Assert.IsFalse(done.Contains(unit.Id), $"{what}: turn is over.");
                Assert.IsTrue(_session.CanUseSkill(unit.Id, skillId, skill), $"{what}: locked or too little SP.");

                Vector3Int from = unit.CurrentCell, to = new(c.x, c.y, 0);
                CollectionAssert.Contains(skill.targetPattern.cells, new Vector2Int(to.x - from.x, to.y - from.y), $"{what}: out of reach from {from}.");
                bool attack = false;
                foreach (int id in skill.effectIds)
                {
                    var effect = (ServerActiveEffectBase)_session.effectRegistry.Get(id);
                    if (effect.InstantType == InstantType.NonInstant) { attack = true; landing.Add(() => effect.Apply(_session, unit.Id, from, to)); }
                    else Assert.AreNotEqual(-1, effect.Apply(_session, unit.Id, from, to).EffectId, $"{what}: refused.");
                }
                _session.RecordSkillUsage(unit.Id, skillId);
                unit.CurrentSkillPoint -= skill.skillPointCost;
                cost[unit.Id] = (cost.TryGetValue(unit.Id, out float sum) ? sum : 0f) + skill.stepCostMultiplier;
                if (attack) done.Add(unit.Id);
                PassiveHooks.Command(_session, unit, new CommandContext { Skill = skill, Slot = unit.GetSlot(skillId), IsAttack = attack, SourceCell = from, TargetCell = to });
            }
            if (_heroes.Values.Any(u => _map.IsGoal(u.CurrentCell))) return true;
            foreach (Action hit in landing) hit();
            if (_dummies.Count > 0 && _dummies.All(d => d.CurrentHP <= 0)) return true;

            foreach (UnitData u in _heroes.Values.Where(u => cost.ContainsKey(u.Id)))
            {
                u.CurrentStep += Mathf.RoundToInt(u.CurrentStepBase * cost[u.Id]);
                u.StepAlt = !u.StepAlt;
                Vector2Int range = _speeds.GetStepRange(u.Speed);
                u.CurrentStepBase = u.StepAlt ? range.y : range.x;
            }
        }
        return false;
    }

    private int Jumps(Vector2Int start, Vector2Int goal)
    {
        var steps = _session.skillLibrary.Get(1001).targetPattern.cells;
        var dist = new Dictionary<Vector2Int, int> { [start] = 0 };
        var queue = new Queue<Vector2Int>(new[] { start });
        while (queue.Count > 0)
        {
            Vector2Int c = queue.Dequeue();
            if (c == goal) return dist[c];
            foreach (Vector2Int s in steps)
                if (_session.Map.IsWalkable(c.x + s.x, c.y + s.y) && dist.TryAdd(c + s, dist[c] + 1)) queue.Enqueue(c + s);
        }
        return -1;
    }
}
