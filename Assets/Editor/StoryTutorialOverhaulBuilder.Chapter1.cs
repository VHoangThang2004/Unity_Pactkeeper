using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Chapter 1: five battles against enemies who fight back. 1 and 2 have a fixed team, from 3 on the player sets up lent units.
/// Menu "SRPG/Build Chapter 1 Battles" or batchmode: -executeMethod StoryTutorialOverhaulBuilder.RunChapter1Batch
/// Chapter1BattleTests plays every lineup; run SRPG/Build Story Map after a change.
/// </summary>
public static partial class StoryTutorialOverhaulBuilder
{
    private const string Encounter1Dir = "Assets/Data/Server/Story/Chapter1_Encounter";
    private const int Tank = 2, Archer = 4, Physician = 5;

    [MenuItem("SRPG/Build Chapter 1 Battles")]
    public static void BuildChapter1()
    {
        var battles = Chapter1Battles();
        var mapRegistry = AssetDatabase.LoadAssetAtPath<MapRegistry>($"{MapsDir}/MapRegistry.asset");
        var encounterRegistry = AssetDatabase.LoadAssetAtPath<StoryEncounterRegistry>("Assets/Data/Server/Story/StoryEncounterRegistry.asset");
        var prefabByShape = new Dictionary<string, GameObject>();

        foreach (Puzzle b in battles)
        {
            b.chapter = 1;
            BuildPuzzleMap(b, prefabByShape);
            AddToList(mapRegistry, "entries", $"{MapsDir}/Map_{b.Id}.asset", $"MD_PVE_{b.Id}");

            string encounterPath = $"{Encounter1Dir}/Encounter_C1_S{b.scene}.asset";
            if (AssetDatabase.LoadAssetAtPath<StoryEncounterConfig>(encounterPath) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<StoryEncounterConfig>(), encounterPath);
            UpdateEncounter($"Chapter1_Encounter/Encounter_C1_S{b.scene}.asset", 1, b.scene, $"MD_PVE_{b.Id}", b.heroes, b.dummies);
            AssetDatabase.LoadAssetAtPath<StoryEncounterConfig>(encounterPath).unitsToPlace = b.pick;
            AddToList(encounterRegistry, "encounters", encounterPath);

            PlotConfig plot = GetOrCreatePlot($"Plot_C1_S{b.scene}.asset", 1, b.scene, b.nodes);
            plot.goalText = b.goal;
            plot.missTip = b.miss;
            if (b.setup != null) GetOrCreatePlot($"Plot_C1_S{b.scene}_Setup.asset", 1, b.scene, b.setup);
        }
        AssetDatabase.SaveAssets();

        foreach (Puzzle b in battles)
        {
            var plots = new List<(string, string)> { ($"{PlotsDir}/Plot_C1_S{b.scene}.asset", PlotEventIds.InstantPaused) };
            if (b.setup != null) plots.Add(($"{PlotsDir}/Plot_C1_S{b.scene}_Setup.asset", PlotEventIds.PrepShown));
            SetInScene($"C1_S{b.scene}", "C0_S1", "plots", typeof(BattleTutorialStarter), plots.ToArray());
            SetInScene($"C1_S{b.scene}_Server", "C0_S1_Server", "encounterConfig", $"{Encounter1Dir}/Encounter_C1_S{b.scene}.asset", null);
        }

        // The end of Chapter 0 shows the way here
        GetOrCreatePlot("Plot_C0_S15_Menu.asset", 0, 15, L(
            Text("Home sweet home, Commander. No dummies in here."),
            GuidedClick("StoryButton", "And this is the way to the real battles. Go on, click it.")));
        GetOrCreatePlot("Plot_C0_S15_Map.asset", 0, 15, L(
            Text("Every battle tells you how to win, and how to lose. Reading it is allowed.", "StoryBar"),
            Text("Press PLAY when you're ready. I'm right behind you. Quite far behind you.", "StoryPlay")));
        AssetDatabase.SaveAssets();
        SetInScene("C0_S15", "C0_S15", "menuLines", $"{PlotsDir}/Plot_C0_S15_Menu.asset", typeof(C0_S15_Manager));
        SetInScene("C0_S15", "C0_S15", "mapLines", $"{PlotsDir}/Plot_C0_S15_Map.asset", typeof(C0_S15_Manager));
        AssetDatabase.SaveAssets();
        Debug.Log("[Chapter1] 5 battles built.");
    }

    public static void RunChapter1Batch()
    {
        try
        {
            BuildChapter1();
            StoryMapBuilder.Build();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Chapter1] {ex}");
            EditorApplication.Exit(1);
        }
    }

    // The player's units all start without SP and first act around Instant 8, so the first SP is earned by then
    private static StoryUnitEntry Ally(int uId, int firstStep = 9) => uId switch
    {
        Assassin => Hero(uId, hp: 3, curHp: 3, maxSp: 3, curSp: 0, spd: 150, initStep: firstStep),
        Tank => Hero(uId, hp: 4, curHp: 4, maxSp: 3, curSp: 0, spd: 125, initStep: firstStep),
        Warrior => Hero(uId, hp: 4, curHp: 4, maxSp: 3, curSp: 0, spd: 130, initStep: firstStep),
        Archer => Hero(uId, hp: 3, curHp: 3, maxSp: 3, curSp: 0, spd: 140, initStep: firstStep),
        _ => Hero(uId, hp: 3, curHp: 3, maxSp: 3, curSp: 0, spd: 145, initStep: firstStep),
    };

    private static StoryUnitEntry Enemy(int uId, int hp, int firstStep, int speed = 105, bool boss = false) =>
        Hero(uId, hp: hp, curHp: hp, maxSp: 3, curSp: 0, spd: speed, initStep: firstStep, isBoss: boss, customProfile: true,
            profile: uId == Tank ? AIBehaviorProfile.Defensive : AIBehaviorProfile.Aggressive);

    private const string DefeatAll = "Defeat all enemies";

    private static List<Puzzle> Chapter1Battles() => new()
    {
        new Puzzle
        {
            scene = 1, topLeft = V(-3, 1), goal = DefeatAll,
            miss = "Look at the enemy's Steps before you move next to them.",
            board = new[] { ".......",
                            ".S...1.",
                            "......." },
            heroes = L(Ally(Warrior, firstStep: 4)),
            dummies = L(Enemy(Warrior, hp: 3, firstStep: 6)),
            nodes = L(
                TextOnTiles("A real enemy at last, Commander. This one hits back.", V(2, 0)),
                Text("Red Steps belong to the enemy. At 0, they act, just like we do.", "EnemyUnit0_StepPlate"),
                Text("So count before you walk up to them. Whoever is ready first swings first.", "PlayerUnit0_StepPlate"),
                Hint(WaitEvent(PlotEventIds.TimeFlowed, ""), "Select the Warrior, move, then press Wait."),
                Text("When this red eye opens, it's the enemy's turn. No peeking needed, it's right here.", "EnemyEye"),
                Play("Hit when your Steps are lower. Step away when theirs are."),
                Complete("One down. They looked surprised. I like that look."))
        },
        new Puzzle
        {
            scene = 2, topLeft = V(-3, 2), goal = DefeatAll,
            miss = "Click an enemy, then their weapon. Don't end the Instant on a red tile.",
            board = new[] { ".......",
                            "S....1.",
                            "..#....",
                            "S....2.",
                            "......." },
            heroes = L(Ally(Tank), Ally(Assassin)),
            dummies = L(Enemy(Warrior, hp: 3, firstStep: 11), Enemy(Archer, hp: 2, firstStep: 12)),
            nodes = L(
                Text("Careful from here on: units with 0 HP fall. Lose them all, and we lose.", "GoalPanel"),
                TextOnTiles("Click an enemy, then their weapon, to see where they can hit.", V(2, 1), V(2, -1)),
                TextOnTiles("The Archer hits exactly 2 tiles away. Stand right next to them, and they can only stare.", V(2, -1)),
                Hint(WaitEvent(PlotEventIds.TimeFlowed, ""), "Move closer, but stay off the tiles they can hit."),
                On(Tank, Text("Someone in trouble? Guard! swaps the Tank with a unit next to them. After acting, the next hit barely hurts.", "CSKILL")),
                Play("Get the Assassin above an enemy, and strike down for double damage."),
                Complete("Everybody home, more or less in one piece. That's a good day."))
        },
        new Puzzle
        {
            scene = 3, topLeft = V(-4, 2), goal = DefeatAll, pick = 2,
            miss = "Try other tiles: the Tank in the gap, the Archer 2 tiles from whoever walks in.",
            board = new[] { "S..#....",
                            ".S.#..1.",
                            "S.......",
                            ".S.#..2.",
                            "S..#...." },
            heroes = L(Ally(Tank), Ally(Archer)),
            dummies = L(Enemy(Warrior, hp: 3, firstStep: 11), Enemy(Warrior, hp: 3, firstStep: 12)),
            setup = L(
                Text("New privilege, Commander: you decide where we stand."),
                TextOnTiles("One gap in the rocks. Everyone has to come through here.", V(-1, 0)),
                TextOnTiles("Click an enemy to see where they can hit after one move.", V(2, 1), V(2, -1)),
                Text("Drag both units onto the blue tiles, then confirm. Take all the time you need.", "UnitCount")),
            nodes = L(
                Play("The Archer hits 2 tiles away in a straight line. Keep the Tank between them and the enemy."),
                Complete("They ran into the Tank. Twice. Good spot, Commander."))
        },
        new Puzzle
        {
            scene = 4, topLeft = V(-4, 2), goal = DefeatAll, pick = 2,
            miss = "Maybe another pair? Look at who they brought, then choose who beats it.",
            board = new[] { "..S......",
                            "S....1...",
                            "..S.#..3.",
                            "S....2...",
                            "..S......" },
            heroes = L(Ally(Assassin), Ally(Tank), Ally(Warrior), Ally(Archer)),
            dummies = L(Enemy(Warrior, hp: 2, firstStep: 11), Enemy(Warrior, hp: 2, firstStep: 12), Enemy(Archer, hp: 2, firstStep: 12)),
            setup = L(
                Text("Four volunteers, two places. You choose who fights.", "UnitList"),
                TextOnTiles("Two axes in front, a bow behind them. Who would you send?", V(1, 1), V(1, -1), V(3, 0))),
            nodes = L(
                Play("Bait one of them out of the group, then strike together."),
                Complete("Good choice. The other two are pretending not to be jealous."))
        },
        new Puzzle
        {
            scene = 5, topLeft = V(-4, 2), goal = DefeatAll, pick = 3,
            miss = "Their Tank blocks one hit after acting. Strike twice, or go for the others first.",
            board = new[] { "..S....2.",
                            "S...#....",
                            "..S...1.4",
                            "S...#....",
                            "..S....3." },
            heroes = L(Ally(Assassin), Ally(Tank), Ally(Warrior), Ally(Archer), Ally(Physician)),
            dummies = L(Enemy(Tank, hp: 4, firstStep: 11, boss: true), Enemy(Warrior, hp: 2, firstStep: 12), Enemy(Warrior, hp: 2, firstStep: 12), Enemy(Archer, hp: 2, firstStep: 13)),
            setup = L(
                TextOnTiles("The Iron Wall. That Tank shrugs off the next hit after every action.", V(2, 0)),
                Text("Five units, three places, no new tricks. This one is all yours, Commander.", "UnitList")),
            nodes = L(
                Play("Two hits in one Instant get through the Tank's guard. Or take out the others first."),
                Complete("The Iron Wall is down! I'll have it melted into medals. Small ones."))
        },
    };
}
