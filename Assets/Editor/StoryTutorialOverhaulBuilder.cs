using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Idempotent Unity Editor builder for the Story Tutorial, Training Dummy (uId=99),
/// Server Pause Ghost & Event-Driven Plot Overhaul across C0_S1..C4_S1.
/// Run via menu "SRPG/Apply Story Tutorial & Event-Driven Overhaul" or batchmode:
///   -executeMethod StoryTutorialOverhaulBuilder.RunBatch
/// </summary>
public static class StoryTutorialOverhaulBuilder
{
    private const string DummyFolder = "Assets/Prefabs/Units/99_TrainingDummy";
    private const string DummyIdlePng = DummyFolder + "/dummy_idle.png";
    private const string DummyDeathPng = DummyFolder + "/dummy_death.png";
    private const string DummyIdleAnimPath = DummyFolder + "/DummyIdle.anim";
    private const string DummyDeathAnimPath = DummyFolder + "/DummyDeath.anim";
    private const string DummyControllerPath = DummyFolder + "/TrainingDummy.controller";
    private const string DummyPrefabPath = DummyFolder + "/TrainingDummyUnit.prefab";
    private const string VikingPrefabPath = "Assets/Prefabs/Units/3_VikingUnit/VikingUnit.prefab";

    private const string InfinityPng = "Assets/Prefabs/Units/UnitUI/step_infinity.png";
    private const string ResourceInfinityPng = "Assets/Resources/UI/step_infinity.png";
    private const string UnitCanvasPrefabPath = "Assets/Prefabs/Units/UnitCanvas.prefab";
    private const string UnitRegistryPath = "Assets/Data/Client/Units/UnitPrefabRegistry.asset";

    private const string MapsDir = "Assets/Data/Shared/Maps";
    private const string PlotsDir = "Assets/Data/Client/Story";
    private const string StoryScenesDir = "Assets/Scenes/StoryScenes";

    [MenuItem("SRPG/Apply Story Tutorial & Event-Driven Overhaul")]
    public static void RunFromMenu()
    {
        RunAll();
        EditorUtility.DisplayDialog("SRPG Overhaul", "Story Tutorial, Training Dummy & Event-Driven Plot Overhaul applied cleanly!", "OK");
    }

    public static void RunBatch()
    {
        try
        {
            RunAll();
            Debug.Log("[StoryTutorialOverhaulBuilder] Batch build finished with 0 errors.");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[StoryTutorialOverhaulBuilder] Fatal error: {ex}");
            EditorApplication.Exit(1);
        }
    }

    private static void RunAll()
    {
        Debug.Log("[StoryTutorialOverhaulBuilder] === STEP 4: Sprites, Training Dummy Prefab & StepPlate Infinity ===");
        ConfigureInfinitySprite();
        SliceSpriteSheet(DummyIdlePng, "dummy_idle", 2, 48, 48);
        SliceSpriteSheet(DummyDeathPng, "dummy_death", 6, 48, 48);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Sprite[] idleFrames = LoadSortedSprites(DummyIdlePng);
        Sprite[] deathFrames = LoadSortedSprites(DummyDeathPng);
        Sprite infinitySprite = AssetDatabase.LoadAssetAtPath<Sprite>(InfinityPng);

        if (idleFrames.Length < 2)
            throw new InvalidOperationException($"Expected >= 2 idle sprites in {DummyIdlePng}, found {idleFrames.Length}.");
        if (deathFrames.Length < 6)
            throw new InvalidOperationException($"Expected >= 6 death sprites in {DummyDeathPng}, found {deathFrames.Length}.");
        if (infinitySprite == null)
            throw new InvalidOperationException($"Failed to load Sprite at {InfinityPng}.");

        AnimationClip idleClip = BuildSpriteClip(DummyIdleAnimPath, idleFrames, new[] { 0f, 0.50f }, loop: true, endWithNull: false, loopTailFrame: idleFrames[0], loopTailTime: 1.0f);
        AnimationClip deathClip = BuildSpriteClip(DummyDeathAnimPath, deathFrames, new[] { 0f, 0.08f, 0.16f, 0.25f, 0.35f, 0.47f }, loop: false, endWithNull: true, nullTime: 0.60f);
        AnimatorController controller = BuildDummyAnimatorController(idleClip, deathClip);
        GameObject dummyPrefab = BuildTrainingDummyPrefab(controller, idleFrames[0]);

        UnitPrefabNormalizer.NormalizeAll();
        BindInfinitySpriteOnUnitCanvas(infinitySprite);
        RegisterTrainingDummyInRegistry(dummyPrefab, idleFrames[0]);

        Debug.Log("[StoryTutorialOverhaulBuilder] === STEP 5: Overhaul 11 Maps, 11 Encounters, Plots & Scenes ===");
        UpdateAllStoryMapSpawns();
        UpdateAllStoryEncounters();
        var tipPlotPaths = BuildEventDrivenTipPlots();
        var stagePlotPaths = RewriteAllBattlePlotAssets();

        // Save newly created/modified Plot assets to disk BEFORE OpenScene(..., Single) unloads unused objects
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        WireAllBattleScenes(stagePlotPaths, tipPlotPaths);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }

    // -------------------------------------------------------------------------
    // PART A: Sprites, Animations, Controller, Prefab, Registry & StepPlate
    // -------------------------------------------------------------------------

    private static void ConfigureInfinitySprite()
    {
        foreach (string path in new[] { InfinityPng, ResourceInfinityPng })
        {
            if (!File.Exists(path)) continue;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 23f;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
    }

    private static void SliceSpriteSheet(string assetPath, string prefix, int frameCount, int frameW, int frameH)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
            throw new FileNotFoundException($"Missing texture at {assetPath}");

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = 23f;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
        dataProvider.InitSpriteEditorDataProvider();

        var rects = new SpriteRect[frameCount];
        for (int i = 0; i < frameCount; i++)
        {
            rects[i] = new SpriteRect
            {
                name = $"{prefix}_{i}",
                rect = new Rect(i * frameW, 0, frameW, frameH),
                alignment = SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f),
                spriteID = GUID.Generate()
            };
        }

        dataProvider.SetSpriteRects(rects);
        dataProvider.Apply();
        importer.SaveAndReimport();
    }

    private static Sprite[] LoadSortedSprites(string assetPath)
    {
        return AssetDatabase.LoadAllAssetsAtPath(assetPath)
            .OfType<Sprite>()
            .OrderBy(s => s.rect.x)
            .ToArray();
    }

    private static AnimationClip BuildSpriteClip(
        string clipPath,
        Sprite[] frames,
        float[] times,
        bool loop,
        bool endWithNull,
        Sprite loopTailFrame = null,
        float loopTailTime = 1f,
        float nullTime = 0.6f)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (clip == null)
        {
            clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, clipPath);
        }

        clip.frameRate = 60f;
        var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
        var keys = new List<ObjectReferenceKeyframe>();

        for (int i = 0; i < frames.Length && i < times.Length; i++)
        {
            keys.Add(new ObjectReferenceKeyframe { time = times[i], value = frames[i] });
        }
        if (loop && loopTailFrame != null)
        {
            keys.Add(new ObjectReferenceKeyframe { time = loopTailTime, value = loopTailFrame });
        }
        if (endWithNull)
        {
            keys.Add(new ObjectReferenceKeyframe { time = nullTime, value = null });
        }

        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys.ToArray());

        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AnimatorController BuildDummyAnimatorController(AnimationClip idleClip, AnimationClip deathClip)
    {
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(DummyControllerPath) != null)
            AssetDatabase.DeleteAsset(DummyControllerPath);

        var controller = AnimatorController.CreateAnimatorControllerAtPath(DummyControllerPath);
        controller.AddParameter("IsIdling", AnimatorControllerParameterType.Bool);
        controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
        controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
        controller.AddParameter("MoveY", AnimatorControllerParameterType.Float);

        var rootSm = controller.layers[0].stateMachine;
        var idleState = rootSm.AddState("Idle1", new Vector3(320, 40, 0));
        idleState.motion = idleClip;
        rootSm.defaultState = idleState;

        var walkState = rootSm.AddState("Walk", new Vector3(320, 90, 0));
        walkState.motion = idleClip;
        walkState.speed = 2.2f;

        var deathState = rootSm.AddState("Death", new Vector3(320, 140, 0));
        deathState.motion = deathClip;

        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static GameObject BuildTrainingDummyPrefab(AnimatorController controller, Sprite idleSprite)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath) != null)
            AssetDatabase.DeleteAsset(DummyPrefabPath);

        if (!AssetDatabase.CopyAsset(VikingPrefabPath, DummyPrefabPath))
            throw new InvalidOperationException($"Failed to copy {VikingPrefabPath} -> {DummyPrefabPath}");

        GameObject root = PrefabUtility.LoadPrefabContents(DummyPrefabPath);
        try
        {
            root.name = "TrainingDummyUnit";
            var unit = root.GetComponent<ClientUnit>();
            if (unit == null)
                throw new InvalidOperationException("Cloned TrainingDummyUnit is missing ClientUnit component.");

            Animator anim = unit.UnitAnimator != null ? unit.UnitAnimator : root.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.runtimeAnimatorController = controller;
                var bodySr = anim.GetComponent<SpriteRenderer>();
                if (bodySr != null)
                    bodySr.sprite = idleSprite;
            }

            if (unit.UnitAura != null)
            {
                var auraSr = unit.UnitAura.GetComponent<SpriteRenderer>();
                if (auraSr != null)
                    auraSr.sprite = idleSprite;
            }

            PrefabUtility.SaveAsPrefabAsset(root, DummyPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        return AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
    }

    private static void BindInfinitySpriteOnUnitCanvas(Sprite infinitySprite)
    {
        // Bind on UnitCanvas.prefab only; StepPlate auto-loads Resources/UI/step_infinity
        // so shared scene 5_ClientMatch.unity stays completely untouched.
        GameObject ucRoot = PrefabUtility.LoadPrefabContents(UnitCanvasPrefabPath);
        try
        {
            var plates = ucRoot.GetComponentsInChildren<StepPlate>(true);
            foreach (var sp in plates)
            {
                var so = new SerializedObject(sp);
                var prop = so.FindProperty("infinityIcon");
                if (prop != null)
                {
                    prop.objectReferenceValue = infinitySprite;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            PrefabUtility.SaveAsPrefabAsset(ucRoot, UnitCanvasPrefabPath);
            Debug.Log($"[StoryTutorialOverhaulBuilder] Bound step_infinity sprite on {plates.Length} StepPlate(s) in UnitCanvas.prefab.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(ucRoot);
        }
    }

    private static void RegisterTrainingDummyInRegistry(GameObject dummyPrefab, Sprite dummyArt)
    {
        var registry = AssetDatabase.LoadAssetAtPath<UnitPrefabRegistry>(UnitRegistryPath);
        if (registry == null)
            throw new FileNotFoundException($"Missing UnitPrefabRegistry at {UnitRegistryPath}");

        var so = new SerializedObject(registry);
        var entriesProp = so.FindProperty("entries");
        int existingIndex = -1;
        for (int i = 0; i < entriesProp.arraySize; i++)
        {
            var elem = entriesProp.GetArrayElementAtIndex(i);
            int uId = elem.FindPropertyRelative("uId").intValue;
            if (uId == 99)
                existingIndex = i;
            else
                elem.FindPropertyRelative("isNonPlayable").boolValue = false;
        }

        if (existingIndex < 0)
        {
            existingIndex = entriesProp.arraySize;
            entriesProp.InsertArrayElementAtIndex(existingIndex);
        }

        var dummyElem = entriesProp.GetArrayElementAtIndex(existingIndex);
        dummyElem.FindPropertyRelative("uId").intValue = 99;
        dummyElem.FindPropertyRelative("unitName").stringValue = "Straw Dummy";
        dummyElem.FindPropertyRelative("prefab").objectReferenceValue = dummyPrefab;
        dummyElem.FindPropertyRelative("art").objectReferenceValue = dummyArt;
        dummyElem.FindPropertyRelative("isNonPlayable").boolValue = true;

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(registry);
        Debug.Log("[StoryTutorialOverhaulBuilder] Registered uId=99 (Straw Dummy, isNonPlayable=true) in UnitPrefabRegistry.asset.");
    }

    // -------------------------------------------------------------------------
    // PART B: Update All 11 Story Map Spawns (Verified Walkable & Distinct)
    // -------------------------------------------------------------------------

    private static void UpdateAllStoryMapSpawns()
    {
        SetMapSpawns("Map_C0S1.asset",
            new[] { new Vector2Int(-3, 0) },
            new[] { new Vector2Int(2, 0) });

        SetMapSpawns("Map_C0S2.asset",
            new[] { new Vector2Int(-2, 0), new Vector2Int(-3, 0), new Vector2Int(-2, -1) },
            new[] { new Vector2Int(1, 0), new Vector2Int(2, 1), new Vector2Int(2, -1) });

        SetMapSpawns("Map_C0S3.asset",
            new[] { new Vector2Int(-2, 0), new Vector2Int(-2, 1), new Vector2Int(-3, 0) },
            new[] { new Vector2Int(1, 0), new Vector2Int(2, 1), new Vector2Int(1, -1) });

        SetMapSpawns("Map_C1S1.asset",
            new[] { new Vector2Int(-1, 0), new Vector2Int(-2, 0) },
            new[] { new Vector2Int(1, 0), new Vector2Int(2, 1) });

        SetMapSpawns("Map_C1S2.asset",
            new[] { new Vector2Int(-3, 0), new Vector2Int(-1, 0) },
            new[] { new Vector2Int(1, 0), new Vector2Int(2, 1) });

        SetMapSpawns("Map_C1S3.asset",
            new[] { new Vector2Int(-1, 0), new Vector2Int(-2, -1), new Vector2Int(-2, 1) },
            new[] { new Vector2Int(2, 0), new Vector2Int(1, -1), new Vector2Int(2, 1) });

        SetMapSpawns("Map_C2S1.asset",
            new[] { new Vector2Int(-2, -1), new Vector2Int(-1, 0) },
            new[] { new Vector2Int(1, 0), new Vector2Int(2, 1) });

        SetMapSpawns("Map_C2S2.asset",
            new[] { new Vector2Int(-2, 1), new Vector2Int(-2, -1) },
            new[] { new Vector2Int(1, 0), new Vector2Int(2, -1) });

        SetMapSpawns("Map_C3S1.asset",
            new[] { new Vector2Int(-1, 0), new Vector2Int(-2, 0) },
            new[] { new Vector2Int(1, 0), new Vector2Int(2, 0) });

        SetMapSpawns("Map_C3S2.asset",
            new[] { new Vector2Int(-1, 0), new Vector2Int(-1, 1), new Vector2Int(-2, 0) },
            new[] { new Vector2Int(3, 0), new Vector2Int(1, 0), new Vector2Int(1, -1) });

        SetMapSpawns("Map_C4S1.asset",
            new[] { new Vector2Int(-2, 0), new Vector2Int(-2, -1), new Vector2Int(-3, 1), new Vector2Int(-3, -1) },
            new[] { new Vector2Int(2, 0), new Vector2Int(1, 0), new Vector2Int(2, -1) });
    }

    private static void SetMapSpawns(string fileName, Vector2Int[] team0, Vector2Int[] team1)
    {
        string path = $"{MapsDir}/{fileName}";
        var map = AssetDatabase.LoadAssetAtPath<GridMapAsset>(path);
        if (map == null)
            throw new FileNotFoundException($"Missing GridMapAsset at {path}");

        var grid = new GridMap();
        grid.Init(map);

        var seen = new HashSet<Vector2Int>();
        foreach (var p in team0.Concat(team1))
        {
            if (!grid.IsWalkable(p.x, p.y))
                throw new InvalidOperationException($"{fileName}: spawn ({p.x},{p.y}) is NOT walkable!");
            if (!seen.Add(p))
                throw new InvalidOperationException($"{fileName}: duplicate spawn ({p.x},{p.y})!");
        }

        map.teamSpawns = new[]
        {
            new GridMapAsset.TeamSpawnPoints { positions = team0 },
            new GridMapAsset.TeamSpawnPoints { positions = team1 }
        };
        EditorUtility.SetDirty(map);
    }

    // -------------------------------------------------------------------------
    // PART C: Overhaul All 11 Story Encounters (Zero AlwaysWait, Ghosts + Multi-Unit)
    // -------------------------------------------------------------------------

    private static StoryUnitEntry Hero(
        int uId, int hp, int curHp, int maxSp, int curSp, int spd, int initStep,
        int trinket = -1, bool isBoss = false, bool customProfile = false, AIBehaviorProfile profile = AIBehaviorProfile.Balanced)
    {
        int passive = 5000 + uId;
        int move = uId == 7 ? 1003 : 1000 + uId;
        int weapon = uId == 7 ? 2003 : 2000 + uId;
        int cls = uId == 7 ? 3003 : 3000 + uId;

        return new StoryUnitEntry
        {
            uId = uId,
            passiveSkillId = passive,
            movementSkillId = move,
            weaponSkillId = weapon,
            classSkillId = cls,
            trinketSkillId = trinket,
            maxHP = hp,
            currentHP = curHp,
            maxSkillPoint = maxSp,
            currentSkillPoint = curSp,
            speed = spd,
            initialStepOverride = initStep,
            damageMultiplier = 100,
            damageReduction = 0,
            useCustomProfile = customProfile,
            unitProfile = profile,
            isBoss = isBoss
        };
    }

    private static StoryUnitEntry StrawDummy(int hp = 1)
    {
        return new StoryUnitEntry
        {
            uId = 99,
            passiveSkillId = -1,
            movementSkillId = -1,
            weaponSkillId = -1,
            classSkillId = -1,
            trinketSkillId = -1,
            maxHP = hp,
            currentHP = hp,
            maxSkillPoint = 0,
            currentSkillPoint = 0,
            speed = 100,
            initialStepOverride = 9999, // +9999 steps => never enters Ready Queue, StepPlate renders ∞
            damageMultiplier = 100,
            damageReduction = 0,
            useCustomProfile = false,
            unitProfile = AIBehaviorProfile.Balanced,
            isBoss = false
        };
    }

    private static StoryUnitEntry MovingStrawDummy(int hp = 2, int spd = 110, int initStep = 10)
    {
        return new StoryUnitEntry
        {
            uId = 99,
            passiveSkillId = -1,
            movementSkillId = 1002, // Tanker Movement pattern: (+/-1,0), (+/-2,0), (0,+/-1)
            weaponSkillId = -1,     // Harmless training target
            classSkillId = -1,
            trinketSkillId = -1,
            maxHP = hp,
            currentHP = hp,
            maxSkillPoint = 0,
            currentSkillPoint = 0,
            speed = spd,
            initialStepOverride = initStep,
            damageMultiplier = 100,
            damageReduction = 0,
            useCustomProfile = false,
            unitProfile = AIBehaviorProfile.Balanced,
            isBoss = false
        };
    }

    private static void UpdateEncounter(
        string relPath,
        int ch, int sc, string mapId,
        List<StoryUnitEntry> players,
        List<StoryUnitEntry> enemies,
        AIBehaviorProfile profile = AIBehaviorProfile.Balanced,
        int maxInstants = 0,
        int maxAllyDeaths = -1,
        List<int> ghostSteps = null)
    {
        string path = "Assets/Data/Server/Story/" + relPath;
        var enc = AssetDatabase.LoadAssetAtPath<StoryEncounterConfig>(path);
        if (enc == null)
            throw new FileNotFoundException($"Missing StoryEncounterConfig at {path}");

        enc.chapterId = ch;
        enc.sceneId = sc;
        enc.mapId = mapId;
        enc.playerUnits = players;
        enc.aiUnits = enemies;
        enc.alwaysWait = false;
        enc.aiMode = StoryAIMode.Tactical;
        enc.behaviorProfile = profile;
        enc.scriptedActions = new List<ScriptedAIAction>();
        enc.challengeRules = new ChallengeRules
        {
            maxInstantsLimit = maxInstants,
            maxAllyDeathsAllowed = maxAllyDeaths
        };
        enc.waitForClientTutorialComplete = false;
        enc.ghostInitialSteps = ghostSteps ?? new List<int>();

        EditorUtility.SetDirty(enc);
    }

    private static void UpdateAllStoryEncounters()
    {
        // C0_S1: 1 Normal Assassin at (-3,0) (SPD=150 -> stepRange (8,7), initialStep=-1 => spawns at 8, Ready at Clock 7 -> (+2) Clock 9 -> (+6) Clock 15)
        //        + 3 Static Pause Ghosts [1, 2, 9] (pauses natively via Server UpdateReadyQueue at Clock 0, Clock 1, and Clock 8!)
        //        vs 1 Immobile Straw Dummy at (+2,0) (3 HP, initialStepOverride=9999 => ∞), maxInstantsLimit=15 (< 16 Instants win condition!).
        UpdateEncounter("Chapter0_Encounter/Encounter_C0_S1.asset", 0, 1, "MD_PVE_C0S1",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 1, hp: 3, curHp: 3, maxSp: 3, curSp: 0, spd: 150, initStep: -1)
            },
            enemies: new List<StoryUnitEntry>
            {
                StrawDummy(hp: 3)
            },
            maxInstants: 15,
            ghostSteps: new List<int> { 1, 2, 9 });

        // C0_S2: Skill Timing Lab (Instant / Half-Instant / Non-Instant) vs 3 AI-Moving Straw Dummies (Tanker Move pattern 1002, no attacks!)
        //        Assassin (-2,0 EVEN parity -> Move + Limit Break + Move reaches (1,1) above Dummy 1 at Instant 7!)
        //        + Physician (-3,0 -> in immediate Book Heal! range of both Assassin and injured Warrior (-2,-1)!)
        //        + Injured Warrior (-2,-1, 2/4 HP, SP=2, initStep=9 -> Move triggers Assault +1 DMG = 2 DMG 1-shot + Instant Push!)
        UpdateEncounter("Chapter0_Encounter/Encounter_C0_S2.asset", 0, 2, "MD_PVE_C0S2",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 1, hp: 3, curHp: 3, maxSp: 3, curSp: 2, spd: 150, initStep: 8),
                Hero(uId: 5, hp: 3, curHp: 3, maxSp: 3, curSp: 3, spd: 130, initStep: 9),
                Hero(uId: 3, hp: 4, curHp: 2, maxSp: 3, curSp: 2, spd: 130, initStep: 9)
            },
            enemies: new List<StoryUnitEntry>
            {
                MovingStrawDummy(hp: 2, spd: 110, initStep: 9),
                MovingStrawDummy(hp: 2, spd: 110, initStep: 10),
                MovingStrawDummy(hp: 2, spd: 110, initStep: 11)
            },
            maxInstants: 0);

        // C0_S3: First Real 3v3 Active Tactical Skirmish (zero AlwaysWait!)
        UpdateEncounter("Chapter0_Encounter/Encounter_C0_S3.asset", 0, 3, "MD_PVE_C0S3",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 2, hp: 4, curHp: 4, maxSp: 3, curSp: 1, spd: 120, initStep: 9),
                Hero(uId: 1, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 150, initStep: 8),
                Hero(uId: 4, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 130, initStep: 9)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 3, hp: 3, curHp: 3, maxSp: 3, curSp: 0, spd: 105, initStep: 11),
                Hero(uId: 4, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 105, initStep: 12),
                Hero(uId: 1, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 110, initStep: 12)
            },
            profile: AIBehaviorProfile.Balanced);

        // C1_S1: Ch.1-1 Shield Wall & Frontline Guard (2v2)
        UpdateEncounter("Chapter1_Encounter/Encounter_C1_S1.asset", 1, 1, "MD_PVE_C1S1",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 2, hp: 4, curHp: 4, maxSp: 3, curSp: 1, spd: 130, initStep: 9),
                Hero(uId: 3, hp: 4, curHp: 3, maxSp: 3, curSp: 1, spd: 130, initStep: 9)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 3, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 105, initStep: 11, customProfile: true, profile: AIBehaviorProfile.Aggressive),
                Hero(uId: 1, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 110, initStep: 12, customProfile: true, profile: AIBehaviorProfile.Aggressive)
            },
            profile: AIBehaviorProfile.Aggressive);

        // C1_S2: Ch.1-2 Sightlines, Blind Spots & Crossfire (2v2)
        UpdateEncounter("Chapter1_Encounter/Encounter_C1_S2.asset", 1, 2, "MD_PVE_C1S2",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 4, hp: 3, curHp: 3, maxSp: 3, curSp: 2, spd: 145, initStep: 8),
                Hero(uId: 2, hp: 4, curHp: 4, maxSp: 3, curSp: 1, spd: 125, initStep: 9)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 3, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 105, initStep: 11),
                Hero(uId: 2, hp: 4, curHp: 4, maxSp: 3, curSp: 1, spd: 100, initStep: 12, customProfile: true, profile: AIBehaviorProfile.Defensive)
            },
            profile: AIBehaviorProfile.Defensive);

        // C1_S3: Ch.1-3 Bridgehead Clash (3v3, Max 1 Loss)
        UpdateEncounter("Chapter1_Encounter/Encounter_C1_S3.asset", 1, 3, "MD_PVE_C1S3",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 2, hp: 4, curHp: 4, maxSp: 3, curSp: 1, spd: 125, initStep: 9),
                Hero(uId: 3, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 130, initStep: 9),
                Hero(uId: 4, hp: 3, curHp: 3, maxSp: 3, curSp: 2, spd: 140, initStep: 8)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 2, hp: 4, curHp: 4, maxSp: 3, curSp: 1, spd: 105, initStep: 11, isBoss: true, customProfile: true, profile: AIBehaviorProfile.Defensive),
                Hero(uId: 3, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 105, initStep: 12, customProfile: true, profile: AIBehaviorProfile.Aggressive),
                Hero(uId: 4, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 105, initStep: 12)
            },
            profile: AIBehaviorProfile.Balanced,
            maxAllyDeaths: 1);

        // C2_S1: Ch.2-1 Field Medicine & Triage Tempo (2v2)
        UpdateEncounter("Chapter2_Encounter/Encounter_C2_S1.asset", 2, 1, "MD_PVE_C2S1",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 5, hp: 3, curHp: 3, maxSp: 3, curSp: 2, spd: 145, initStep: 8),
                Hero(uId: 3, hp: 4, curHp: 2, maxSp: 3, curSp: 1, spd: 125, initStep: 10)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 3, hp: 3, curHp: 3, maxSp: 3, curSp: 0, spd: 105, initStep: 11, customProfile: true, profile: AIBehaviorProfile.Aggressive),
                Hero(uId: 4, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 105, initStep: 12)
            },
            profile: AIBehaviorProfile.Balanced);

        // C2_S2: Ch.2-2 Trinkets & Range/Mobility Mastery (2v2)
        UpdateEncounter("Chapter2_Encounter/Encounter_C2_S2.asset", 2, 2, "MD_PVE_C2S2",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 4, hp: 3, curHp: 3, maxSp: 3, curSp: 2, spd: 135, initStep: 9, trinket: 4002),
                Hero(uId: 3, hp: 4, curHp: 4, maxSp: 3, curSp: 2, spd: 130, initStep: 9, trinket: 4003)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 2, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 105, initStep: 11, trinket: 4001, customProfile: true, profile: AIBehaviorProfile.Defensive),
                Hero(uId: 3, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 105, initStep: 12)
            },
            profile: AIBehaviorProfile.Defensive);

        // C3_S1: Ch.3-1 Briar Control & Pull Isolation (2v2)
        UpdateEncounter("Chapter3_Encounter/Encounter_C3_S1.asset", 3, 1, "MD_PVE_C3S1",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 6, hp: 4, curHp: 4, maxSp: 3, curSp: 2, spd: 145, initStep: 8),
                Hero(uId: 1, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 135, initStep: 9)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 1, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 105, initStep: 11, customProfile: true, profile: AIBehaviorProfile.Aggressive),
                Hero(uId: 4, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 105, initStep: 11)
            },
            profile: AIBehaviorProfile.Aggressive);

        // C3_S2: Ch.3-2 Nature's Force Combo (3v3, Max 1 Loss)
        UpdateEncounter("Chapter3_Encounter/Encounter_C3_S2.asset", 3, 2, "MD_PVE_C3S2",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 6, hp: 4, curHp: 4, maxSp: 3, curSp: 2, spd: 130, initStep: 9, trinket: 4002),
                Hero(uId: 1, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 145, initStep: 8),
                Hero(uId: 3, hp: 4, curHp: 4, maxSp: 3, curSp: 2, spd: 130, initStep: 9, trinket: 4003)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 4, hp: 4, curHp: 4, maxSp: 3, curSp: 1, spd: 105, initStep: 11, trinket: 4002, isBoss: true),
                Hero(uId: 2, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 105, initStep: 11, customProfile: true, profile: AIBehaviorProfile.Defensive),
                Hero(uId: 3, hp: 2, curHp: 2, maxSp: 3, curSp: 0, spd: 105, initStep: 12, customProfile: true, profile: AIBehaviorProfile.Aggressive)
            },
            profile: AIBehaviorProfile.Balanced,
            maxAllyDeaths: 1);

        // C4_S1: Ch.4 Finale - Throne of the Eclipse (4v3, Max 2 Losses)
        UpdateEncounter("Chapter4_Encounter/Encounter_C4_S1.asset", 4, 1, "MD_PVE_C4S1",
            players: new List<StoryUnitEntry>
            {
                Hero(uId: 2, hp: 5, curHp: 5, maxSp: 3, curSp: 2, spd: 130, initStep: 9, trinket: 4003),
                Hero(uId: 3, hp: 4, curHp: 4, maxSp: 3, curSp: 2, spd: 135, initStep: 9, trinket: 4003),
                Hero(uId: 4, hp: 3, curHp: 3, maxSp: 3, curSp: 3, spd: 140, initStep: 8, trinket: 4002),
                Hero(uId: 5, hp: 3, curHp: 3, maxSp: 4, curSp: 3, spd: 145, initStep: 8)
            },
            enemies: new List<StoryUnitEntry>
            {
                Hero(uId: 7, hp: 5, curHp: 5, maxSp: 3, curSp: 1, spd: 100, initStep: 11, isBoss: true, customProfile: true, profile: AIBehaviorProfile.Aggressive),
                Hero(uId: 2, hp: 3, curHp: 3, maxSp: 3, curSp: 1, spd: 105, initStep: 11, customProfile: true, profile: AIBehaviorProfile.Defensive),
                Hero(uId: 1, hp: 2, curHp: 2, maxSp: 3, curSp: 1, spd: 120, initStep: 10, customProfile: true, profile: AIBehaviorProfile.Aggressive)
            },
            profile: AIBehaviorProfile.Balanced,
            maxAllyDeaths: 2);
    }

    // -------------------------------------------------------------------------
    // PART D: Rewrite All Battle Plots & Create Reusable Event-Driven Tip Plots
    // -------------------------------------------------------------------------

    private static PlotConfig GetOrCreatePlot(string fileName, int ch, int sc, List<PlotNode> nodes)
    {
        string path = $"{PlotsDir}/{fileName}";
        var plot = AssetDatabase.LoadAssetAtPath<PlotConfig>(path);
        if (plot == null)
        {
            plot = ScriptableObject.CreateInstance<PlotConfig>();
            AssetDatabase.CreateAsset(plot, path);
        }

        plot.chapterId = ch;
        plot.sceneId = sc;
        plot.nodes = nodes;
        EditorUtility.SetDirty(plot);
        return plot;
    }

    private static PlotNode Text(string body, string targetId = "", bool nonBlocking = false, float delay = 0f) => new PlotNode
    {
        type = PlotNodeType.TextBox,
        text = body,
        tutorialTargetId = targetId,
        isNonBlockingTip = nonBlocking,
        delay = delay,
        targetWaitTimeout = 10f
    };

    private static PlotNode GuidedClick(string targetId, string body) => new PlotNode
    {
        type = PlotNodeType.GuidedClick,
        tutorialTargetId = targetId,
        text = body,
        delay = 0f,
        targetWaitTimeout = 10f
    };

    private static PlotNode GuidedCell(Vector2Int cell, string body) => new PlotNode
    {
        type = PlotNodeType.GuidedCellClick,
        targetCell = cell,
        text = body,
        delay = 0f,
        targetWaitTimeout = 10f
    };

    private static PlotNode WaitEvent(
        string eventId,
        string body,
        bool softHighlight = false,
        string targetId = "",
        Vector2Int cell = default,
        bool hasSecondCell = false,
        Vector2Int secondCell = default,
        string secondTargetId = "") => new PlotNode
    {
        type = PlotNodeType.WaitForEvent,
        waitEventId = eventId,
        text = body,
        softHighlightOnly = softHighlight,
        tutorialTargetId = targetId,
        secondaryTutorialTargetId = secondTargetId,
        targetCell = cell,
        hasSecondaryTargetCell = hasSecondCell,
        secondaryTargetCell = secondCell,
        delay = 0f,
        targetWaitTimeout = 10f
    };

    private static PlotNode ReleaseFreePlay(string body = "", float delay = 0f) => new PlotNode
    {
        type = PlotNodeType.ReleaseToFreePlay,
        text = body,
        delay = delay,
        targetWaitTimeout = 10f
    };

    private static Dictionary<string, string> BuildEventDrivenTipPlots()
    {
        var tips = new Dictionary<string, string>();

        GetOrCreatePlot("Plot_Tip_MultiUnitReady.asset", 0, 0, new List<PlotNode>
        {
            Text("Tactical Tip: Multiple allies are ready on the same Instant! Pick any portrait in the Blue Ready Queue to choose who acts first before closing the Instant.", nonBlocking: true, delay: 4.5f)
        });
        tips[PlotEventIds.MultiUnitReady] = $"{PlotsDir}/Plot_Tip_MultiUnitReady.asset";

        GetOrCreatePlot("Plot_Tip_FirstDummyKill.asset", 0, 0, new List<PlotNode>
        {
            Text("Clean takedown! Keep watching the Instant counter on the right and coordinate your squad so every step counts.", nonBlocking: true, delay: 4.0f)
        });
        tips[PlotEventIds.UnitKilled] = $"{PlotsDir}/Plot_Tip_FirstDummyKill.asset";

        GetOrCreatePlot("Plot_Tip_InstantWarning.asset", 0, 0, new List<PlotNode>
        {
            Text("Time Warning: Only a few Instants remain! Commit finishing strikes directly instead of spending extra Instants repositioning.", nonBlocking: true, delay: 4.5f)
        });
        tips[PlotEventIds.InstantWarning] = $"{PlotsDir}/Plot_Tip_InstantWarning.asset";

        tips[PlotEventIds.EnemyActed] = $"{PlotsDir}/Plot_Tip_EnemyActed.asset";
        tips[PlotEventIds.AllyLowHP] = $"{PlotsDir}/Plot_Tip_AllyLowHP.asset";
        tips[PlotEventIds.AllyFallen] = $"{PlotsDir}/Plot_Tip_AllyFallen.asset";

        return tips;
    }

    private static Dictionary<string, string> RewriteAllBattlePlotAssets()
    {
        var plots = new Dictionary<string, string>();

        // C0_S1: Exact 7 -> 9 -> 15 (< 16 Instants, 3-HP Dummy) Tactical Onboarding Arc!
        GetOrCreatePlot("Plot_C0_S1.asset", 0, 1, new List<PlotNode>
        {
            // Story entry + clear < 16 Instant objective
            Text("We are at the training yard. Goal: destroy the 3-HP Straw Dummy before Instant 16 (within 15 Instants)."),

            // Phase 1: What the HUD says before anyone is ready (Instant 0 -> 1 -> 7)
            Text("Blue represents your side (left Eye, left Ready Queue, blue health bars). Red on the right is the enemy. Both Eyes are closed right now because no unit is ready yet.", "YourEye"),
            Text("The center Clock shows the current Instant (0). Time only pauses on an Instant when a unit reaches 0 Steps.", "TurnClock"),
            Text("Your Assassin's badge shows 7 Steps remaining - still counting down, not ready yet.", "PlayerUnit0_StepPlate"),
            Text("The 3-HP Straw Dummy shows an infinity icon - it never reaches 0 Steps and never acts.", "EnemyUnit0_StepPlate"),
            GuidedClick("WaitButton", "Time is paused at Instant 0. Click Wait to advance 1 Instant."),

            // Instant 1 (Ghost #2: initialStep=2)
            Text("Instant 1: 1 Instant passed, so your Assassin ticked down from 7 to 6 Steps - still not ready.", "PlayerUnit0_StepPlate"),
            GuidedClick("WaitButton", "Click Wait again to let time flow until your Assassin reaches 0 Steps."),

            // Phase 2: Instant 7 - Reading your Turn, Ready Queue, Tiny Gold Clock, Dual-Method Selection & 1st Move (-3,0) -> (-1,-1) (+2 Step Debt)
            Text("Instant 7: The Blue Eye opens and the Clock hand points left - it is now your turn!", "YourEye"),
            Text("Look at the Blue Ready Queue: portraits here show every ally currently at 0 Steps waiting for orders.", "OwnedReadyBar"),
            Text("Look at your Assassin's health bar too: the number badge turned into a small gold clock, showing this unit is Ready.", "PlayerUnit0_StepPlate"),
            WaitEvent(
                PlotEventIds.UnitSelected,
                "2 ways to select a ready unit: click the unit directly on its board tile, OR click its portrait in the Blue Ready Queue. Select your Assassin now.",
                softHighlight: true,
                targetId: "Unit1",
                hasSecondCell: true,
                secondCell: new Vector2Int(-3, 0)),

            Text("4 Skill Slots: Sneaky Steps (blue L-shape Move, Instant) | Dagger Thrust (Delayed attack, ends turn) | Limit Break (1 SP, resets Move) | Ambush Passive (2x DMG from the tile directly above).", "Skills"),
            GuidedCell(new Vector2Int(-1, -1), "Use Sneaky Steps (2 tiles right, 1 tile down) to leap closer to the Dummy. Click the highlighted blue tile."),
            GuidedClick("ConfirmButton", "Click Confirm to execute the move."),

            Text("Sneaky Steps is now dimmed: each skill has a per-instant use limit (1 use per Instant).", "Skills"),
            Text("Gold +2 is Step Debt: moving alone costs 2 Steps, so you will be ready again in 2 Instants.", "PlayerUnit0_StepPlate"),
            GuidedClick("WaitButton", "No target is in Dagger range yet. Click Wait to close Instant 7."),

            // Instant 8 (Ghost #3: initialStep=9)
            Text("Instant 8: Step Debt ticked down from 2 to 1.", "PlayerUnit0_StepPlate"),
            GuidedClick("WaitButton", "Click Wait to reach Instant 9."),

            // Instant 9: Leap (-1,-1) -> (+1,0) + Side Slash (+2,0) => 1 DMG (3->2 HP), Total +6 Steps -> flows to Instant 15!
            WaitEvent(
                PlotEventIds.UnitSelected,
                "Instant 9: Only 2 Instants passed because you only moved, and your Move limit reset! Select your Assassin (via board tile or Blue Ready Queue).",
                softHighlight: true,
                targetId: "Unit1",
                hasSecondCell: true,
                secondCell: new Vector2Int(-1, -1)),
            GuidedCell(new Vector2Int(1, 0), "Leap right beside the Straw Dummy: click the highlighted blue tile to its left."),
            GuidedClick("ConfirmButton", "Click Confirm to leap beside the Dummy."),
            GuidedCell(new Vector2Int(2, 0), "Move is Instant so your Assassin can still act! Click the Dummy to lock Dagger Thrust (Move 2 + Attack 4 = 6 Steps total, ending your turn)."),
            GuidedClick("ConfirmButton", "Click Confirm to strike the Dummy and end Instant 9."),

            // Phase 3: Instant 15 (15 / 15 Final Instant < 16!) - Free Tactical Puzzle: Move (+3,-1) -> Limit Break -> Move (+2,+1) -> Ambush 2x DMG KO!
            Text("Instant 15 - final Instant before 16! Moving + attacking cost 6 Steps (9 -> 15), and your side strike dealt 1 DMG, leaving the Dummy with 2 HP.", "TurnClock"),
            Text("Another 1-DMG side hit will run out of time! Ambush deals 2x DMG (2 DMG) from the tile directly above, and Limit Break (1 SP) resets Sneaky Steps so you can leap twice this Instant. Finish the Dummy before Instant 16!", "Skills"),
            ReleaseFreePlay()
        });
        plots["C0_S1"] = $"{PlotsDir}/Plot_C0_S1.asset";

        // C0_S2: Skill Timing Lab (Instant / Half-Instant / Non-Instant) vs 3 Moving Tanker-Pattern Dummies + DecisionReactiveCoach
        GetOrCreatePlot("Plot_C0_S2.asset", 0, 2, new List<PlotNode>
        {
            Text("Next drill: 3 moving Straw Dummies (Tanker move pattern, no attacks). Master the 3 Skill Timing types and watch red Step counters."),
            Text("Instant (Move, Limit Break, Push): happens right away and the unit stays in the Blue Ready Queue to chain another skill.", "OwnedReadyBar"),
            Text("Half-Instant (Physician Heal, Triage): happens right away, then ends that unit's turn for this Instant."),
            Text("Non-Instant (Weapon attacks): locks a tile, ends that unit's turn, and strikes at Instant end - if a Dummy is in the Red Ready Queue, it can walk off your locked tile before the strike lands!", "3"),
            ReleaseFreePlay()
        });
        plots["C0_S2"] = $"{PlotsDir}/Plot_C0_S2.asset";

        // C0_S3: First Real 3v3 Skirmish - Active Tactical AI + DecisionReactiveCoach
        GetOrCreatePlot("Plot_C0_S3.asset", 0, 3, new List<PlotNode>
        {
            Text("Final test: a real 3v3 skirmish against active AI enemies."),
            Text("Red badges show enemy Steps remaining. Click any enemy unit to inspect their skills, SP, and attack range.", "3"),
            ReleaseFreePlay()
        });
        plots["C0_S3"] = $"{PlotsDir}/Plot_C0_S3.asset";

        // C1_S1..C4_S1: Tight, lore-light campaign briefings (1 setting line + 1 concrete tactical rule)
        GetOrCreatePlot("Plot_C1_S1.asset", 1, 1, new List<PlotNode>
        {
            Text("Chapter 1-1: Border Patrol. Defeat both enemy units."),
            Text("Your Warrior starts injured (3/4 HP). Use Paladin's Guard! (1 SP) to protect your frontline while Warrior builds Assault momentum."),
            ReleaseFreePlay()
        });
        plots["C1_S1"] = $"{PlotsDir}/Plot_C1_S1.asset";

        GetOrCreatePlot("Plot_C1_S2.asset", 1, 2, new List<PlotNode>
        {
            Text("Chapter 1-2: Crossroads Ambush. Defeat both enemy units."),
            Text("Block the center lane with Paladin while Archer moves diagonally to keep targets exactly 2 tiles away."),
            ReleaseFreePlay()
        });
        plots["C1_S2"] = $"{PlotsDir}/Plot_C1_S2.asset";

        GetOrCreatePlot("Plot_C1_S3.asset", 1, 3, new List<PlotNode>
        {
            Text("Chapter 1-3: Bridgehead Clash. Defeat all 3 enemies with at most 1 ally fallen."),
            Text("Eliminate the 2-HP flankers first, then surround the 4-HP Boss Paladin."),
            ReleaseFreePlay()
        });
        plots["C1_S3"] = $"{PlotsDir}/Plot_C1_S3.asset";

        GetOrCreatePlot("Plot_C2_S1.asset", 2, 1, new List<PlotNode>
        {
            Text("Chapter 2-1: Ashen Causeway. Defeat both enemy units."),
            Text("Physician's Heal restores 1 HP and grants +1 SP to injured allies; Triage! (3 SP) pulls an ally straight into the Ready Queue."),
            ReleaseFreePlay()
        });
        plots["C2_S1"] = $"{PlotsDir}/Plot_C2_S1.asset";

        GetOrCreatePlot("Plot_C2_S2.asset", 2, 2, new List<PlotNode>
        {
            Text("Chapter 2-2: Narrow Pass. Defeat both enemy units."),
            Text("Use Far Sight (Archer) to extend Bow range horizontally and Turbo (Warrior) to extend Movement range."),
            ReleaseFreePlay()
        });
        plots["C2_S2"] = $"{PlotsDir}/Plot_C2_S2.asset";

        GetOrCreatePlot("Plot_C3_S1.asset", 3, 1, new List<PlotNode>
        {
            Text("Chapter 3-1: Thorngrove Ruins. Defeat both enemy units."),
            Text("Use Druid's Pull! (1 SP) to drag the enemy Archer straight into Assassin's high-ground Ambush tile."),
            ReleaseFreePlay()
        });
        plots["C3_S1"] = $"{PlotsDir}/Plot_C3_S1.asset";

        GetOrCreatePlot("Plot_C3_S2.asset", 3, 2, new List<PlotNode>
        {
            Text("Chapter 3-2: Ruin Commander. Defeat all 3 enemies with at most 1 ally fallen."),
            Text("Combine Druid Pull, Assassin high-ground burst, and Warrior Turbo to isolate the 4-HP Boss Archer."),
            ReleaseFreePlay()
        });
        plots["C3_S2"] = $"{PlotsDir}/Plot_C3_S2.asset";

        GetOrCreatePlot("Plot_C4_S1.asset", 4, 1, new List<PlotNode>
        {
            Text("Chapter 4 Finale: Throne of the Eclipse. Defeat the Boss Slayer and escort with at most 2 allies fallen."),
            Text("Clear the 2-HP Shadow Assassin early, sustain your frontline with Physician, and burst down Slayer (5 HP)."),
            ReleaseFreePlay()
        });
        plots["C4_S1"] = $"{PlotsDir}/Plot_C4_S1.asset";

        return plots;
    }

    // -------------------------------------------------------------------------
    // PART E: Wire All 11 Story Battle Scenes (BattleTutorialStarter.plots)
    // -------------------------------------------------------------------------

    private static void WireAllBattleScenes(Dictionary<string, string> stagePlotPaths, Dictionary<string, string> tipPlotPaths)
    {
        var sceneConfigs = new (string sceneKey, string startTrigger, string[] tipEvents)[]
        {
            // Chapter 0 uses DecisionReactiveCoach for adaptive, non-duplicating mid-battle tips
            ("C0_S1", PlotEventIds.MatchInitAtInstant0, Array.Empty<string>()),
            ("C0_S2", PlotEventIds.InstantPaused, Array.Empty<string>()),
            ("C0_S3", PlotEventIds.InstantPaused, Array.Empty<string>()),
            ("C1_S1", PlotEventIds.InstantPaused, new[] { PlotEventIds.EnemyActed, PlotEventIds.AllyLowHP }),
            ("C1_S2", PlotEventIds.InstantPaused, new[] { PlotEventIds.EnemyActed, PlotEventIds.AllyLowHP }),
            ("C1_S3", PlotEventIds.InstantPaused, new[] { PlotEventIds.MultiUnitReady, PlotEventIds.EnemyActed, PlotEventIds.AllyLowHP, PlotEventIds.AllyFallen }),
            ("C2_S1", PlotEventIds.InstantPaused, new[] { PlotEventIds.EnemyActed, PlotEventIds.AllyLowHP }),
            ("C2_S2", PlotEventIds.InstantPaused, new[] { PlotEventIds.EnemyActed, PlotEventIds.AllyLowHP }),
            ("C3_S1", PlotEventIds.InstantPaused, new[] { PlotEventIds.EnemyActed, PlotEventIds.AllyLowHP }),
            ("C3_S2", PlotEventIds.InstantPaused, new[] { PlotEventIds.MultiUnitReady, PlotEventIds.EnemyActed, PlotEventIds.AllyLowHP, PlotEventIds.AllyFallen }),
            ("C4_S1", PlotEventIds.InstantPaused, new[] { PlotEventIds.MultiUnitReady, PlotEventIds.EnemyActed, PlotEventIds.AllyLowHP, PlotEventIds.AllyFallen })
        };

        foreach (var (sceneKey, startTrigger, tipEvents) in sceneConfigs)
        {
            string scenePath = $"{StoryScenesDir}/{sceneKey}.unity";
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            BattleTutorialStarter starter = null;
            foreach (var rootObj in scene.GetRootGameObjects())
            {
                starter = rootObj.GetComponentInChildren<BattleTutorialStarter>(true);
                if (starter != null) break;
            }

            if (starter == null)
                throw new InvalidOperationException($"BattleTutorialStarter not found in {scenePath}");

            var mainPlot = AssetDatabase.LoadAssetAtPath<PlotConfig>(stagePlotPaths[sceneKey]);
            if (mainPlot == null)
                throw new InvalidOperationException($"Failed to load main PlotConfig at {stagePlotPaths[sceneKey]}");

            var so = new SerializedObject(starter);
            var plotsProp = so.FindProperty("plots");
            plotsProp.ClearArray();

            int idx = 0;
            plotsProp.InsertArrayElementAtIndex(idx);
            var mainElem = plotsProp.GetArrayElementAtIndex(idx++);
            mainElem.FindPropertyRelative("plot").objectReferenceValue = mainPlot;
            mainElem.FindPropertyRelative("startTrigger").stringValue = startTrigger;

            foreach (string evtId in tipEvents)
            {
                if (!tipPlotPaths.TryGetValue(evtId, out var tipPath))
                    continue;
                var tipPlot = AssetDatabase.LoadAssetAtPath<PlotConfig>(tipPath);
                if (tipPlot == null)
                    throw new InvalidOperationException($"Failed to load tip PlotConfig at {tipPath} for event {evtId}");

                plotsProp.InsertArrayElementAtIndex(idx);
                var tipElem = plotsProp.GetArrayElementAtIndex(idx++);
                tipElem.FindPropertyRelative("plot").objectReferenceValue = tipPlot;
                tipElem.FindPropertyRelative("startTrigger").stringValue = evtId;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(starter);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[StoryTutorialOverhaulBuilder] Wired {idx} event-driven plot entries in {sceneKey}.unity.");
        }
    }
}
