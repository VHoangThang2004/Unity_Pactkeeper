using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Chapter 0: twelve small puzzles, one new idea each. Writes their maps, encounters, plots and scenes (C0_S1..C0_S12).
/// Menu "SRPG/Build Chapter 0 Puzzles" or batchmode: -executeMethod StoryTutorialOverhaulBuilder.RunChapter0Batch
/// </summary>
public static partial class StoryTutorialOverhaulBuilder
{
    private const string EncounterDir = "Assets/Data/Server/Story/Chapter0_Encounter";
    private const string StoryMapPrefabDir = "Assets/Prefabs/Maps/Story";
    private const int Assassin = 1, Warrior = 3;

    private class Puzzle
    {
        public int chapter;
        public int scene;
        public string Id => $"C{chapter}S{scene}";
        public string[] board;      // top row first: A Assassin, W Warrior, S start tile, D dummy, 1-9 enemies in that order, X goal, . free, # boulder. Null = keep the big map of that scene
        public Vector2Int topLeft;
        public string goal, miss;
        public int lastInstant;     // 0 = the normal 150
        public List<StoryUnitEntry> heroes;
        public List<StoryUnitEntry> dummies = new(); // Chapter 1: the enemies
        public int pick;            // 0 = everybody fights; else the player picks this many of the heroes and their tiles
        public List<PlotNode> setup; // lines while the player picks
        public List<PlotNode> nodes;
    }

    [MenuItem("SRPG/Build Chapter 0 Puzzles")]
    public static void BuildChapter0()
    {
        var puzzles = Chapter0Puzzles();
        var mapRegistry = AssetDatabase.LoadAssetAtPath<MapRegistry>($"{MapsDir}/MapRegistry.asset");
        var encounterRegistry = AssetDatabase.LoadAssetAtPath<StoryEncounterRegistry>("Assets/Data/Server/Story/StoryEncounterRegistry.asset");
        var prefabByShape = new Dictionary<string, GameObject>();

        foreach (Puzzle p in puzzles)
        {
            if (p.board != null) BuildPuzzleMap(p, prefabByShape);
            AddToList(mapRegistry, "entries", $"{MapsDir}/Map_C0S{p.scene}.asset", $"MD_PVE_C0S{p.scene}");

            string encounterPath = $"{EncounterDir}/Encounter_C0_S{p.scene}.asset";
            if (AssetDatabase.LoadAssetAtPath<StoryEncounterConfig>(encounterPath) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<StoryEncounterConfig>(), encounterPath);
            UpdateEncounter($"Chapter0_Encounter/Encounter_C0_S{p.scene}.asset", 0, p.scene, $"MD_PVE_C0S{p.scene}", p.heroes, p.dummies, maxInstants: p.lastInstant);
            AddToList(encounterRegistry, "encounters", encounterPath);

            PlotConfig plot = GetOrCreatePlot($"Plot_C0_S{p.scene}.asset", 0, p.scene, p.nodes);
            plot.goalText = p.goal;
            plot.missTip = p.miss;
        }
        AssetDatabase.SaveAssets();

        foreach (Puzzle p in puzzles)
            BuildPuzzleScenes(p.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Chapter0] 12 puzzles built.");
    }

    public static void RunChapter0Batch()
    {
        try { BuildChapter0(); }
        catch (Exception ex)
        {
            Debug.LogError($"[Chapter0] {ex}");
            EditorApplication.Exit(1);
        }
    }

    // -------------------------------------------------------------------------
    // Maps, lists, scenes
    // -------------------------------------------------------------------------

    private static void BuildPuzzleMap(Puzzle p, Dictionary<string, GameObject> prefabByShape)
    {
        var free = new List<Vector2Int>();
        var boulders = new List<Vector2Int>();
        var team0 = new List<Vector2Int>();
        var warriors = new List<Vector2Int>();
        var team1 = new List<Vector2Int>();
        var enemies = new SortedDictionary<char, Vector2Int>();
        var goals = new List<Vector2Int>();
        for (int row = 0; row < p.board.Length; row++)
            for (int col = 0; col < p.board[row].Length; col++)
            {
                var cell = new Vector2Int(p.topLeft.x + col, p.topLeft.y - row);
                char c = p.board[row][col];
                if (c == '#') { boulders.Add(cell); continue; }
                free.Add(cell);
                if (c is 'A' or 'S') team0.Add(cell);
                else if (c == 'W') warriors.Add(cell);
                else if (c == 'D') team1.Add(cell);
                else if (c == 'X') goals.Add(cell);
                else if (c is >= '1' and <= '9') enemies.Add(c, cell);
                else if (c != '.') throw new InvalidOperationException($"{p.Id}: unknown sign '{c}'");
            }
        team0.AddRange(warriors); // same order as the heroes
        team1.AddRange(enemies.Values);

        string shape = string.Join(" ", free) + "|" + string.Join(" ", boulders);
        if (!prefabByShape.TryGetValue(shape, out GameObject prefab))
            prefab = prefabByShape[shape] = BuildPuzzleMapPrefab($"{StoryMapPrefabDir}/MapPrefab_{p.Id}.prefab", free, boulders);

        string path = $"{MapsDir}/Map_{p.Id}.asset";
        var map = AssetDatabase.LoadAssetAtPath<GridMapAsset>(path);
        if (map == null)
        {
            map = ScriptableObject.CreateInstance<GridMapAsset>();
            AssetDatabase.CreateAsset(map, path);
        }
        var look = AssetDatabase.LoadAssetAtPath<GridMapAsset>($"{MapsDir}/Map_{(p.chapter == 0 ? "C0S8" : $"C{p.chapter}S1")}.asset"); // the chapter's floor picture
        (map.width, map.height, map.originX, map.originY) = (9, 7, -4, -3);
        map.walkable = new bool[9 * 7];
        foreach (Vector2Int c in free) map.walkable[(c.y + 3) * 9 + c.x + 4] = true;
        map.tilemapPrefab = prefab;
        map.floorSpriteOverride = look.floorSpriteOverride;
        map.goalCells = goals.ToArray();
        EditorUtility.SetDirty(map);
        SetMapSpawns($"Map_{p.Id}.asset", team0.ToArray(), team1.ToArray());
    }

    // The exam map (C0_S8) repainted: same floor picture, grid only under the small board, boulders where the board has them
    private static GameObject BuildPuzzleMapPrefab(string path, List<Vector2Int> free, List<Vector2Int> boulders)
    {
        GameObject root = PrefabUtility.LoadPrefabContents($"{StoryMapPrefabDir}/MapPrefab_C0S8.prefab");
        try
        {
            Tilemap Layer(string name) => root.GetComponentsInChildren<Tilemap>(true).Single(t => t.name == name);
            Tilemap movable = Layer("MovableTileMap"), frame = Layer("FrameTileMap"), trees = Layer("Trees");
            TileBase even = movable.GetTile(Vector3Int.zero), odd = movable.GetTile(Vector3Int.right), grid = frame.GetTile(Vector3Int.zero);
            var boulder = AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Prefabs/MapComponents/Obstacles/Tile_Obstacle_MossBoulder.asset");
            if (even == null || odd == null || grid == null || boulder == null)
                throw new InvalidOperationException("Missing tiles for the puzzle maps");

            foreach (Tilemap t in new[] { movable, frame, trees }) t.ClearAllTiles();
            foreach (Vector2Int c in free)
            {
                movable.SetTile((Vector3Int)c, ((c.x + c.y) & 1) == 0 ? even : odd);
                frame.SetTile((Vector3Int)c, grid);
            }
            foreach (Vector2Int c in boulders) trees.SetTile((Vector3Int)c, boulder);
            root.name = System.IO.Path.GetFileNameWithoutExtension(path);
            return PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void AddToList(UnityEngine.Object registry, string listName, string assetPath, string mapId = null)
    {
        var asset = AssetDatabase.LoadMainAssetAtPath(assetPath) ?? throw new InvalidOperationException($"Missing {assetPath}");
        var so = new SerializedObject(registry);
        SerializedProperty list = so.FindProperty(listName);
        SerializedProperty Ref(int i) => mapId == null ? list.GetArrayElementAtIndex(i) : list.GetArrayElementAtIndex(i).FindPropertyRelative("asset");
        for (int i = 0; i < list.arraySize; i++)
            if (Ref(i).objectReferenceValue == asset) return;
        list.InsertArrayElementAtIndex(list.arraySize);
        Ref(list.arraySize - 1).objectReferenceValue = asset;
        if (mapId != null) list.GetArrayElementAtIndex(list.arraySize - 1).FindPropertyRelative("mapId").stringValue = mapId;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(registry);
    }

    // All battle scenes are the same scene; only the plot (client) and the encounter (server) differ
    private static void BuildPuzzleScenes(int sceneId)
    {
        SetInScene($"C0_S{sceneId}", "C0_S1", "plots", $"{PlotsDir}/Plot_C0_S{sceneId}.asset", typeof(BattleTutorialStarter));
        SetInScene($"C0_S{sceneId}_Server", "C0_S1_Server", "encounterConfig", $"{EncounterDir}/Encounter_C0_S{sceneId}.asset", null);
    }

    private static void SetInScene(string sceneName, string template, string field, string assetPath, Type owner) =>
        SetInScene(sceneName, template, field, owner, (assetPath, PlotEventIds.InstantPaused));

    /// <param name="assets">One asset, or for a list (plots): each with the event that starts it.</param>
    private static void SetInScene(string sceneName, string template, string field, Type owner, params (string path, string trigger)[] assets)
    {
        string path = $"{StoryScenesDir}/{sceneName}.unity";
        if (AssetDatabase.LoadMainAssetAtPath(path) == null && !AssetDatabase.CopyAsset($"{StoryScenesDir}/{template}.unity", path))
            throw new InvalidOperationException($"Could not create {path}");

        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        var loaded = assets.Select(a => AssetDatabase.LoadMainAssetAtPath(a.path)).ToArray(); // after OpenScene, which unloads unused assets
        int found = 0;
        foreach (MonoBehaviour mb in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true)))
        {
            if (mb == null || (owner != null && mb.GetType() != owner)) continue;
            var so = new SerializedObject(mb);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) continue;
            if (prop.isArray)
            {
                prop.arraySize = loaded.Length;
                for (int i = 0; i < loaded.Length; i++)
                {
                    prop.GetArrayElementAtIndex(i).FindPropertyRelative("startTrigger").stringValue = assets[i].trigger;
                    prop.GetArrayElementAtIndex(i).FindPropertyRelative("plot").objectReferenceValue = loaded[i];
                }
            }
            else prop.objectReferenceValue = loaded[0];
            so.ApplyModifiedPropertiesWithoutUndo();
            found++;
        }
        if (found != 1 || loaded.Contains(null))
            throw new InvalidOperationException($"{sceneName}: expected one '{field}' and {string.Join(", ", assets.Select(a => a.path))}, found {found}");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    // -------------------------------------------------------------------------
    // Units and script steps
    // -------------------------------------------------------------------------

    /// <param name="firstPause">The Instant at which the unit is ready for the first time.</param>
    private static StoryUnitEntry Fighter(int uId, int firstPause, bool move = true, bool attack = true, bool passive = true, bool classSkill = true, int sp = 0)
    {
        StoryUnitEntry u = uId == Assassin
            ? Hero(uId, hp: 3, curHp: 3, maxSp: 3, curSp: sp, spd: 150, initStep: firstPause + 1)
            : Hero(uId, hp: 4, curHp: 4, maxSp: 3, curSp: sp, spd: 130, initStep: firstPause + 1);
        if (!move) u.movementSkillId = -1;
        if (!attack) u.weaponSkillId = -1;
        if (!passive) u.passiveSkillId = -1;
        if (!classSkill) { u.classSkillId = -1; u.maxSkillPoint = 0; } // no SP bar before there is something to buy
        return u;
    }

    private static List<T> L<T>(params T[] items) => new(items);
    private static Vector2Int V(int x, int y) => new(x, y);

    private static PlotNode On(int uId, PlotNode node) { node.selectUId = uId; return node; }

    // Free play until the battle is won, with a line (and later a highlight) for a stuck player
    private static PlotNode Play(string hint, params Vector2Int[] tiles)
    {
        PlotNode node = Hint(WaitEvent(PlotEventIds.BattleWon, ""), hint);
        node.spotlightTiles = tiles;
        return node;
    }

    private static PlotNode Hint(PlotNode node, string hint) { node.hintText = hint; return node; }
    private static PlotNode FirstJump() => Hint(WaitEvent(PlotEventIds.MoveUsed, ""), "Select him, pick a tile, then confirm.");

    private static PlotNode GoalAndTile(string body, Vector2Int tile)
    {
        PlotNode node = Text(body, "GoalPanel");
        node.hasSecondaryTargetCell = true;
        node.secondaryTargetCell = tile;
        return node;
    }

    private static PlotNode Confirm(string body = "") => GuidedClick("ConfirmButton", body);

    // -------------------------------------------------------------------------
    // The puzzles
    // -------------------------------------------------------------------------

    private static List<Puzzle> Chapter0Puzzles() => new()
    {
        // ---- Part 1: time and moving ----
        new Puzzle
        {
            scene = 1, topLeft = V(-1, 1), goal = "Reach the marked tile",
            board = new[] { "A..",
                            "..X",
                            "..." }, // two landing tiles: with only one, the game would aim by itself
            heroes = L(Fighter(Assassin, 0, attack: false, passive: false, classSkill: false)),
            nodes = L(
                GuidedClick("Unit1", "Welcome to the training yard, Commander. This is your Assassin. Select him."),
                GoalAndTile("This is your goal: reach the marked tile, and you win.", V(1, 0)),
                GuidedCell(V(1, 0), "He jumps like a chess knight. Nobody knows why. Pick it."),
                Confirm("Confirm, and he goes."),
                Play(""),
                Complete("Your first order, and nobody got hurt. Promising!"))
        },
        new Puzzle
        {
            scene = 2, topLeft = V(-2, 1), goal = "Reach the marked tile",
            board = new[] { "A...X",
                            "....." },
            heroes = L(Fighter(Assassin, 0, attack: false, passive: false, classSkill: false)),
            nodes = L(
                Text("Same trick, longer road. Your turn, Commander."),
                FirstJump(),
                On(Assassin, Text("Locked! A skill works once per Instant.", "MSKILL")),
                WaitEvent(PlotEventIds.WaitPressed, "Press Wait to let time pass.", softHighlight: true, targetId: "WaitButton"),
                Play("Ready again. One more jump!"),
                Complete("Patience, the hardest skill of all. You have it."))
        },
        new Puzzle
        {
            scene = 3, topLeft = V(-3, 1), goal = "Reach the marked tile",
            board = new[] { "A......",
                            "......X" },
            heroes = L(Fighter(Assassin, 0, attack: false, passive: false, classSkill: false)),
            nodes = L(
                Text("Three jumps. You know how this goes."),
                FirstJump(),
                Text("These are Steps, the price of acting. At 0, he is ready again.", "PlayerUnit0_StepPlate"),
                Hint(WaitEvent(PlotEventIds.TimeFlowed, ""), "Press Wait to let time pass."),
                Text("Every Instant takes 1 Step away.", "TurnClock"),
                Play("Jump, press Wait, and jump again."),
                Complete("Jump, wait, jump. Almost a dance."))
        },
        new Puzzle
        {
            scene = 4, topLeft = V(-2, 1), goal = "Reach the marked tile", lastInstant = 4,
            miss = "So close! And still so far. Fewer jumps, Commander.",
            board = new[] { "A....",
                            "...X.",
                            "....." },
            heroes = L(Fighter(Assassin, 1, attack: false, passive: false, classSkill: false)),
            nodes = L(
                Text("Now you can lose, too: if Instant 5 begins and you are not there, it's over. No tips this time!", "GoalPanel"),
                Play("The nearest tile is not always the fastest way.", V(-1, -1)),
                Complete("The long way was the short one. I knew that. Of course."))
        },

        // ---- Part 2: fighting ----
        new Puzzle
        {
            scene = 5, topLeft = V(-2, 1), goal = "Break the dummy",
            board = new[] { ".....",
                            ".AD..",
                            "....." },
            heroes = L(Fighter(Assassin, 0, move: false, passive: false, classSkill: false)),
            dummies = L(StrawDummy(1)),
            nodes = L(
                TextOnTiles("This is a dummy. It has 1 HP and no plans for today.", V(0, 0)),
                On(Assassin, Text("And this is his dagger. Choose it, then a tile next to him.", "WSKILL")),
                Hint(WaitEvent(PlotEventIds.TargetAimed, ""), "Select him, choose the dagger, then the dummy's tile."),
                Text("See it blinking? 4 Steps. Hitting costs more than jumping, and it ends his turn.", "PlayerUnit0_StepPlate"),
                Play("Aim at the dummy, then confirm.", V(0, 0)),
                Complete("An attack lands when the Instant ends. The dummy ended with it."))
        },
        new Puzzle
        {
            scene = 6, topLeft = V(-2, 1), goal = "Break the dummy", lastInstant = 4,
            miss = "1 damage from the side. What did the card say?",
            board = new[] { "A....",
                            ".....",
                            "..D.." },
            heroes = L(Fighter(Assassin, 1, classSkill: false)),
            dummies = L(StrawDummy(2)),
            nodes = L(
                On(Assassin, GuidedRightClick("PSKILL", "Something new! Right-click his passive.")),
                Text("Strike from right above, and the hit does double damage."),
                GuidedClick("CardClose", "Close it, and let's try it out."),
                Text("The dummy has 2 HP, and there's time for only one strike. You know what to do."),
                Play("Land right above it, then strike down.", V(0, 0)),
                Complete("From above! Rude, but effective."))
        },
        new Puzzle
        {
            scene = 7, topLeft = V(-2, 1), goal = "Break the dummy", lastInstant = 2,
            miss = "Two jumps in one pause, then strike.",
            board = new[] { "A....",
                            "....D",
                            "....." },
            heroes = L(Fighter(Assassin, 1, sp: 1)),
            dummies = L(StrawDummy(2)),
            nodes = L(
                Text("The spot above it is two jumps away, and this pause is all we have."),
                FirstJump(),
                On(Assassin, Text("Locked again? Limit Break unlocks his jump. It costs 1 SP, and he has one.", "CSKILL")),
                Play("Limit Break, jump above it, then strike.", V(2, 1)),
                Complete("Once per Instant, they said. He didn't listen."))
        },
        // Exam, nothing new. Jump at Instant 7, jump and strike at 9, then 2 HP and one pause are left at 15.
        new Puzzle
        {
            scene = 8, goal = "Break the dummy", lastInstant = 15,
            miss = "Jump away, Limit Break, land above it.",
            heroes = L(Fighter(Assassin, 7)),
            dummies = L(StrawDummy(3)),
            nodes = L(
                Text("A real test: 3 HP, before Instant 16. You already know everything you need.", "GoalPanel"),
                Choice("Want to try it alone?", "I've got this.", "Walk me through it.", skip: 1),
                // I've got this
                Play("Strike once early. Then jump away, Limit Break, and land above it.", V(2, 1)),
                // Walk me through it (skipped by itself after a win)
                On(Assassin, GuidedCell(V(-1, -1), "Too far for one jump. Let's get closer first.")),
                Confirm(),
                GuidedClick("WaitButton", "He already jumped, so end the pause. He's back at Instant 9."),
                On(Assassin, GuidedCell(V(1, 0), "Now he can land right next to it.")),
                Confirm(),
                On(Assassin, GuidedCell(V(2, 0), "Strike now. 1 damage here leaves only 2 for later.")),
                Confirm(),
                Text("15 already? This is our last chance!", "TurnClock"),
                On(Assassin, GuidedLeftClick("WSKILL", "Choose his attack.")),
                GuidedCell(V(2, 0), "Aim at the dummy, but don't confirm yet."),
                Text("One hit won't break it, and he needs 4 more Instants to strike again. Too slow!", "PlayerUnit0_StepPlate"),
                Text("From above. A second jump. You know both, Commander. Finish it!"),
                Play("Jump away, Limit Break, land above it.", V(3, -1), V(2, 1)),
                Complete("And that, my Commander, is how you handle a dummy elegantly. To be fair, it never moved. The next ones might."))
        },

        // ---- Part 3: two units ----
        new Puzzle
        {
            scene = 9, topLeft = V(-3, 0), goal = "Break both dummies", lastInstant = 2,
            miss = "One dummy each, gentlemen!",
            board = new[] { "AD.W.D" },
            heroes = L(Fighter(Assassin, 1), Fighter(Warrior, 1, classSkill: false)),
            dummies = L(StrawDummy(1), StrawDummy(1)),
            nodes = L(
                TextOnTiles("Meet the Warrior. Big axe, small patience.", V(0, 0)),
                TextOnTiles("Both are ready, so both can act in this pause. Choose who goes first.", V(-3, 0), V(0, 0)),
                Play("The Warrior walks one tile, then swings left or right. One dummy for each of them."),
                Complete("Two dummies, one Instant. Teamwork!"))
        },
        new Puzzle
        {
            scene = 10, topLeft = V(-3, 2), goal = "Break the dummy", lastInstant = 2,
            miss = "Push it to the Assassin. He'll take it from there.",
            board = new[] { "..A.",
                            "..#D",
                            "..#W" },
            heroes = L(Fighter(Assassin, 1), Fighter(Warrior, 1, sp: 1)),
            dummies = L(StrawDummy(1)),
            nodes = L(
                TextOnTiles("Boulders. Nobody can get next to this one.", V(0, 1)),
                On(Warrior, GuidedRightClick("CSKILL", "The Warrior has a new skill, too. Right-click it.")),
                Text("One tile, straight away from him. No damage, but the dummy has to go."),
                GuidedClick("CardClose", "Close it, and look at the board again."),
                Text("If we can't go to the dummy, the dummy comes to us."),
                Play("Push it to the Assassin. He'll take it from there.", V(0, 2)),
                Complete("I did say one of them might move."))
        },
        new Puzzle
        {
            scene = 11, topLeft = V(-3, 2), goal = "Break the dummy", lastInstant = 5,
            miss = "He needs his full rest, Commander. Every action starts it over.",
            board = new[] { "A...",
                            "..#D",
                            "..#W" },
            heroes = L(Fighter(Assassin, 1), Fighter(Warrior, 1)),
            dummies = L(StrawDummy(1)),
            nodes = L(
                On(Warrior, Text("Same dummy, but he has no SP. 5 Instants without acting give him 1.", "CharStat")),
                Play("Let the Warrior rest. The Assassin has some jumping to do anyway.", V(-2, 0), V(-1, 2)),
                Complete("He did nothing, and it won us the battle. Don't tell him."))
        },
        // Final exam. Both ready at Instant 3 and again at 5: the Warrior rests for one Push, the Assassin jumps.
        new Puzzle
        {
            scene = 12, goal = "Break the dummy", lastInstant = 5,
            miss = "A hit lands when the Instant ends. Who stands there by then?",
            heroes = L(Fighter(Assassin, 3), Fighter(Warrior, 3)),
            dummies = L(StrawDummy(3)),
            nodes = L(
                Text("Last lesson, Commander. 3 HP, two units, not much time.", "GoalPanel"),
                TextOnTiles("He could swing now, but he'd be back at Instant 7. Too late! Let him rest.", V(0, 0)),
                On(Assassin, GuidedCell(V(0, 2), "The Assassin can't rest over there. Bring him closer.")),
                Confirm(),
                GuidedClick("WaitButton", ""),
                TextOnTiles("He needs a tile above the dummy. None of these is.", V(2, 1), V(-1, 0), V(-2, 1)),
                TextOnTiles("This one is so close! If only the dummy stood one tile further...", V(2, 1), V(2, 0)),
                Choice("Do you see it too?", "I see it! Let me try.", "Show me.", skip: 2),
                // Let me try
                Text("Bold! If it fails, we start over. Good luck, Commander."),
                Play("Strike the empty tile first, then push the dummy onto it.", V(2, 1), V(2, 0)),
                // Show me (skipped by itself after a win)
                On(Assassin, GuidedCell(V(2, 1), "Jump above the empty tile.")),
                Confirm(),
                On(Assassin, GuidedCell(V(2, 0), "Now strike it. The hit lands when the Instant ends, remember?")),
                Confirm(),
                On(Warrior, GuidedLeftClick("CSKILL", "Time for a delivery!")),
                Confirm(),
                On(Warrior, GuidedCell(V(1, 0), "2 damage is waiting there. We need 1 more, so step closer.")),
                Confirm(),
                On(Warrior, GuidedCell(V(2, 0), "Now he may swing!")),
                Confirm(),
                Play(""),
                Complete("Two units, one moment. The dummy never saw it coming. Mostly because it has no eyes."))
        },
    };

    private static PlotNode Choice(string body, string first, string second, int skip) =>
        new() { type = PlotNodeType.Choice, text = body, choiceA = first, choiceB = second, choiceSkip = skip, delay = 0f };
}
