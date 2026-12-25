using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Plays the Chapter 1 battles with the server's own battle loop and its AI on both sides. The AI plays the player's units
/// worse than a person would, so a lineup it wins with is a fair one, and what matters is the difference between lineups.
/// </summary>
public class Chapter1BattleTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private const int FirstLineup = 3, Scenes = 5;

    private GameObject _host, _network;
    private NetworkManager _before;
    private ServerMatchSession _session;
    private ServerTimelineManager _timeline;
    private ServerAIController[] _players;
    private StoryEncounterConfig _own;
    private bool _over;

    [SetUp]
    public void SetUp()
    {
        Debug.unityLogger.logEnabled = false; // the server logs every step
        _before = NetworkManager.Singleton;
        _network = new GameObject("TestNetwork");
        _network.AddComponent<NetworkManager>().SetSingleton(); // never started: the loop only asks it who is connected (nobody)
    }

    [TearDown]
    public void TearDown()
    {
        Debug.unityLogger.logEnabled = true;
        End();
        UnityEngine.Object.DestroyImmediate(_network);
        if (_before != null) _before.SetSingleton();
    }

    private void End()
    {
        if (_host != null) UnityEngine.Object.DestroyImmediate(_host);
        if (_own != null) UnityEngine.Object.DestroyImmediate(_own);
    }

    // -------------------------------------------------------------------------

    [Test]
    public void EveryBattle_IsWired([NUnit.Framework.Range(1, Scenes)] int scene)
    {
        StoryEncounterConfig cfg = Config(scene);
        GridMapAsset map = Map(cfg);
        Assert.IsTrue(cfg.waitForClientTutorialComplete, "Waiting must not end the match.");
        Assert.AreEqual(scene >= FirstLineup, cfg.unitsToPlace > 0);
        Assert.AreEqual(cfg.aiUnits.Count, map.teamSpawns[1].positions.Length);
        int tiles = map.teamSpawns[0].positions.Length;
        if (cfg.unitsToPlace > 0)
        {
            Assert.Greater(tiles, cfg.unitsToPlace, "More start tiles than units, or there is nothing to choose.");
            Assert.GreaterOrEqual(cfg.playerUnits.Count, cfg.unitsToPlace);
            Assert.AreEqual(cfg.playerUnits.Count, cfg.playerUnits.Select(u => u.uId).Distinct().Count(), "A lent unit is known by its uId.");
        }
        else Assert.AreEqual(cfg.playerUnits.Count, tiles);
        Assert.IsTrue(cfg.playerUnits.All(u => u.currentSkillPoint == 0), "SP is earned, never given.");

        var plot = PactkeeperTestFixture.LoadAsset<PlotConfig>($"Assets/Data/Client/Story/Plot_C1_S{scene}.asset");
        Assert.IsNotEmpty(plot.goalText);
        Assert.IsNotEmpty(plot.missTip);
        Assert.AreEqual(PlotNodeType.CompleteAndExit, plot.nodes.Last().type);
        foreach (var (profile, kind) in new[] { ("Windows", ""), ("Linux Server", "_Server") })
            StringAssert.Contains($"/C1_S{scene}{kind}.unity", System.IO.File.ReadAllText($"Assets/Settings/Build Profiles/{profile}.asset"), $"{profile} build list");
    }

    [Test]
    public void Setup_TakesOnlyWhatTheBattleAllows()
    {
        StoryEncounterConfig cfg = Config(4); // 2 of Assassin 1, Tank 2, Warrior 3, Archer 4 on 5 tiles
        Dictionary<int, int> Check(int[] units, int[] tiles) => ServerMatchSession.CheckPlacement(cfg, 5, units, tiles);

        CollectionAssert.AreEquivalent(new[] { 1, 4 }, Check(new[] { 1, 4 }, new[] { 0, 3 }).Keys);
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, Check(new[] { 1, 2, 3 }, new[] { 0, 1, 2 }).Keys, "one too many");
        CollectionAssert.AreEquivalent(new[] { 2 }, Check(new[] { 7, 2 }, new[] { 0, 1 }).Keys, "not lent here");
        CollectionAssert.AreEquivalent(new[] { 1 }, Check(new[] { 1, 1 }, new[] { 0, 1 }).Keys, "the same unit twice");
        CollectionAssert.AreEquivalent(new[] { 1 }, Check(new[] { 1, 2 }, new[] { 3, 3 }).Keys, "two on one tile");
        Assert.IsEmpty(Check(new[] { 1, 2 }, new[] { -1, 5 }), "no such tile");
    }

    [Test]
    public void Setup_LineupSurvivesTheNetwork()
    {
        StoryEncounterConfig cfg = Config(5);
        LineupData sent = cfg.ToLineupData(Map(cfg).teamSpawns[1].positions);
        using var writer = new FastBufferWriter(256, Unity.Collections.Allocator.Temp, 65536);
        writer.WriteNetworkSerializable(sent);
        using var reader = new FastBufferReader(writer, Unity.Collections.Allocator.Temp);
        reader.ReadNetworkSerializable(out LineupData got);
        Assert.AreEqual(3, got.pick);
        CollectionAssert.AreEqual(cfg.playerUnits.Select(u => u.uId), got.roster.Select(u => u.UId));
        CollectionAssert.AreEqual(Map(cfg).teamSpawns[1].positions, got.enemies.Select(u => (Vector2Int)u.CurrentCell));
        Assert.AreEqual(cfg.aiUnits[0].maxHP, got.enemies[0].MaxHP);
    }

    [Test]
    public void LentUnit_ShowsItsRealNumbersAndSkills()
    {
        UnitData tank = Config(4).playerUnits.First(u => u.uId == 2).ToUnitData(default);
        UnitConfigModel data = UnitLoadoutStore.Lent(tank, "x").data;
        OwnedUnitDto unit = data.Units.Single();
        Assert.AreEqual(4, data.Stats(2).maxHP);
        Assert.AreEqual(125, data.Stats(2).speed);
        Assert.AreEqual(1002, data.Equipped(unit, UnitSlot.Movement).skillId);
        Assert.AreEqual(2002, data.Equipped(unit, UnitSlot.Weapon).skillId);
        Assert.AreEqual(3002, data.Equipped(unit, UnitSlot.ClassSkill).skillId);
        Assert.IsNull(data.Equipped(unit, UnitSlot.Trinket));
        Assert.AreEqual(5002, data.Definition(2).passiveSkillId);
    }

    [TestCase(1), TestCase(2)]
    public void FixedTeam_CanWin(int scene) =>
        Assert.IsTrue(Fight(scene, Config(scene).playerUnits.Select((u, i) => (u.uId, i)).ToArray()).won);

    // Several teams must be able to win, and the choice must matter
    [TestCase(3), TestCase(4), TestCase(5)]
    public void Lineup_Matters(int scene)
    {
        var byTeam = AllLineups(scene, every: scene == 5 ? 7 : 1)
            .GroupBy(l => string.Join("+", l.Select(p => p.uId)))
            .ToDictionary(g => g.Key, g => g.Select(l => Fight(scene, l)).ToList());
        var report = new StringBuilder($"C1_S{scene}\n");
        foreach (var (team, fights) in byTeam)
            report.AppendLine($"{team}: {fights.Count(f => f.won)}/{fights.Count} won, " +
                $"{(fights.Any(f => f.won) ? fights.Where(f => f.won).Average(f => f.instants) : 0):0} instants, {fights.Average(f => f.lost):0.0} lost");
        TestContext.WriteLine(report);

        int all = byTeam.Values.Sum(f => f.Count), won = byTeam.Values.Sum(f => f.Count(x => x.won));
        if (scene > FirstLineup) Assert.GreaterOrEqual(byTeam.Values.Count(f => f.Any(x => x.won)), 2, $"At least two teams must be able to win.\n{report}");
        Assert.Greater(won, 0, $"Nobody wins.\n{report}");
        Assert.Less(won, all, $"Every lineup wins, so the setup does not matter.\n{report}");
    }

    // -------------------------------------------------------------------------

    private static StoryEncounterConfig Config(int scene)
    {
        var reg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        reg.Init();
        return reg.Get(1, scene);
    }

    private static GridMapAsset Map(StoryEncounterConfig cfg)
    {
        var maps = PactkeeperTestFixture.LoadAsset<MapRegistry>(PactkeeperTestFixture.MapRegistryPath);
        maps.Init();
        return maps.Get(cfg.mapId);
    }

    /// <summary>Every team on every choice of tiles; `every` &gt; 1 takes only each n-th.</summary>
    private static IEnumerable<(int uId, int tile)[]> AllLineups(int scene, int every)
    {
        StoryEncounterConfig cfg = Config(scene);
        int tiles = Map(cfg).teamSpawns[0].positions.Length, n = 0;
        IEnumerable<(int, int)[]> Add((int uId, int tile)[] soFar, int from)
        {
            if (soFar.Length == cfg.unitsToPlace) { if (n++ % every == 0) yield return soFar; yield break; }
            for (int u = from; u < cfg.playerUnits.Count; u++)
                for (int t = 0; t < tiles; t++)
                    if (soFar.All(p => p.tile != t))
                        foreach (var l in Add(soFar.Append((cfg.playerUnits[u].uId, t)).ToArray(), u + 1)) yield return l;
        }
        return Add(Array.Empty<(int, int)>(), 0);
    }

    private (bool won, int instants, int lost) Fight(int scene, (int uId, int tile)[] lineup)
    {
        End();
        StoryEncounterConfig cfg = Config(scene);
        GridMapAsset map = Map(cfg);
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(out _host, out GridMapAsset unused, new List<UnitData>(), new List<int>(), new List<int>());
        UnityEngine.Object.DestroyImmediate(unused);
        _session.Map.Init(map);
        typeof(ServerMatchSession).GetProperty("MapAsset", Any).SetValue(_session, map);
        _session.matchConfig = PactkeeperTestFixture.LoadAsset<MatchConfig>("Assets/Data/Shared/MatchConfig/SingleStoryMatchConfig.asset");

        var speeds = PactkeeperTestFixture.LoadAsset<SpeedConfig>("Assets/Data/Server/SpeedConfig_PVP_Patch1.asset");
        var spawner = _host.AddComponent<ServerSpawnManager>();
        Set(spawner, "session", _session);
        Set(spawner, "speedConfig", speeds);
        Set(spawner, "suppressSpawnRpcs", true);
        _own = ScriptableObject.CreateInstance<StoryEncounterConfig>();
        _own.behaviorProfile = AIBehaviorProfile.Aggressive;
        foreach (var (uId, tile) in lineup)
        {
            StoryUnitEntry unit = cfg.playerUnits.First(u => u.uId == uId);
            _own.aiUnits.Add(unit);
            Vector2Int c = map.GetSpawn(0, tile);
            spawner.SpawnUnit(0, unit.ToUnitLoadout(), c.x, c.y);
        }
        for (int i = 0; i < cfg.aiUnits.Count; i++)
            spawner.SpawnUnit(1, cfg.aiUnits[i].ToUnitLoadout(), map.GetSpawn(1, i).x, map.GetSpawn(1, i).y);

        _timeline = _host.AddComponent<ServerTimelineManager>();
        Set(_timeline, "session", _session);
        Set(_timeline, "skillLibrary", _session.skillLibrary);
        Set(_timeline, "speedConfig", speeds);
        _timeline.InitTimeline(null);
        _timeline.isPvE = true;
        _session.FlaggedTeamId = 0;
        UnitRecalculator.RecalculateAll(_session);
        _timeline.PackFinal();

        _players = new[] { _own, cfg }.Select((config, team) =>
        {
            var ai = _host.AddComponent<ServerAIController>();
            Set(ai, "session", _session);
            Set(ai, "timeline", _timeline);
            Set(ai, "encounterConfig", config);
            Set(ai, "myTeamId", team);
            return ai;
        }).ToArray();

        _session.CurrentInstant = 0;
        _over = false;
        Run((IEnumerator)typeof(ServerTimelineManager).GetMethod("TimelineLoop", Any).Invoke(_timeline, new object[] { typeof(ServerTimelineManager).GetField("timelineGenerationId", Any).GetValue(_timeline) }));
        int mine = Alive(0), theirs = Alive(1);
        return (theirs == 0 && mine > 0, _session.CurrentInstant, lineup.Length - mine);
    }

    private int Alive(int team) => _session.GetTeamDataByTeamId(team).unitIds.Count(id => _session.GetUnitByUnitId(id) is { CurrentHP: > 0 });

    // Runs the loop without Play mode: waits are skipped, and whoever has the turn decides at once. Stops before the match is reported
    private void Run(IEnumerator routine)
    {
        while (!_over && routine.MoveNext())
        {
            if (routine.Current is IEnumerator inner and not CustomYieldInstruction) Run(inner);
            else if (_timeline.IsWaitingForDecision)
            {
                int team = _timeline.CurrentDecisionTeamId;
                for (int t = 0; t < 2; t++) _session.GetTeamDataByTeamId(t).clientId = t == team ? ServerMatchSession.AI_CLIENT_ID : 7;
                typeof(ServerAIController).GetMethod("MakeDecision", Any).Invoke(_players[team], null);
            }
            _over |= Alive(0) == 0 || Alive(1) == 0 || _session.CurrentInstant >= 149;
        }
    }

    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Any).SetValue(target, value);
}
