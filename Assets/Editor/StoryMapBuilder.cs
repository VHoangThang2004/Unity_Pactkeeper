using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Sets up 10_StoryProgress: puts StoryMapScreen in, with its pictures and the win/lose rules of every story battle.
/// Run it again after a battle's goal or limits change (StoryMapTests fails when it is out of date).
/// </summary>
public static class StoryMapBuilder
{
    public const string ScenePath = "Assets/Scenes/10_StoryProgress.unity";
    private const string Art = "Assets/UI_Asset/StoryProgress/";

    [MenuItem("SRPG/Build Story Map")]
    public static void Build()
    {
        foreach (string icon in new[] { "Icon_Lock", "Icon_Book", "Icon_Arrow", "Glow", "Fade" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath($"{Art}{icon}.png");
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = icon.StartsWith("Icon") ? FilterMode.Point : FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var canvas = Object.FindAnyObjectByType<Canvas>().transform;
        var screen = Object.FindAnyObjectByType<StoryMapScreen>();

        var so = new SerializedObject(screen);
        void Set(string field, Object value) { Debug.Assert(value != null, $"[StoryMap] {field} not found"); so.FindProperty(field).objectReferenceValue = value; }
        void SetAll(string field, params Object[] values)
        {
            so.FindProperty(field).arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) Set($"{field}.Array.data[{i}]", values[i]);
        }
        Set("config", AssetDatabase.LoadAssetAtPath<Object>("Assets/Data/Client/ClientBackendConfig.asset"));
        Set("sceneConfig", AssetDatabase.LoadAssetAtPath<SceneConfig>("Assets/Data/Shared/SceneConfig.asset"));
        Set("canvas", canvas);
        Set("loadingIndicator", canvas.Find("LoadingIndicator").gameObject);
        Set("emptyState", canvas.Find("EmptyState").gameObject);
        Set("font", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/MedievalPixelSerif-Regular SDF.asset"));
        SetAll("backgrounds", Sprite("StoryProgress_Sheet", "Background"), Sprite("chapter1_panel_background"), Sprite("twilight_overlook_scene_1920x1080"),
            Sprite("forest_ruins_scene_1920x1080"), Sprite("eclipse_castle_scene_1920x1080"));
        SetAll("covers", Sprite("../chapter0_cover_280x320"), Sprite("../chapter1_cover_280x320"), Sprite("../chapter2_cover_280x320"), Sprite("../chapter3"), Sprite("../chapter4"));
        Set("nodeDone", Sprite("StoryProgress_Sheet", "Node_Complete"));
        Set("nodeOpen", Sprite("StoryProgress_Sheet", "Node_Empty"));
        Set("lockIcon", Sprite("Icon_Lock"));
        Set("bookIcon", Sprite("Icon_Book"));
        Set("arrowIcon", Sprite("Icon_Arrow"));
        Set("glow", Sprite("Glow"));
        Set("fade", Sprite("Fade"));

        List<StoryMapScreen.BattleRule> rules = Rules();
        SerializedProperty list = so.FindProperty("rules");
        list.arraySize = rules.Count;
        for (int i = 0; i < rules.Count; i++)
        {
            SerializedProperty e = list.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("chapterId").intValue = rules[i].chapterId;
            e.FindPropertyRelative("sceneId").intValue = rules[i].sceneId;
            e.FindPropertyRelative("goal").stringValue = rules[i].goal;
            e.FindPropertyRelative("lastInstant").intValue = rules[i].lastInstant;
            e.FindPropertyRelative("maxDeaths").intValue = rules[i].maxDeaths;
            e.FindPropertyRelative("pick").intValue = rules[i].pick;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[StoryMap] Built, {rules.Count} battle rules.");
    }

    /// <summary>What the server really uses: the encounter's limits, else the normal match length.</summary>
    public static List<StoryMapScreen.BattleRule> Rules()
    {
        int normal = AssetDatabase.LoadAssetAtPath<MatchConfig>("Assets/Data/Shared/MatchConfig/SingleStoryMatchConfig.asset").maxInstant;
        return AssetDatabase.FindAssets("t:StoryEncounterConfig", new[] { "Assets/Data/Server/Story" })
            .Select(g => AssetDatabase.LoadAssetAtPath<StoryEncounterConfig>(AssetDatabase.GUIDToAssetPath(g)))
            .OrderBy(e => e.chapterId).ThenBy(e => e.sceneId)
            .Select(e =>
            {
                var plot = AssetDatabase.LoadAssetAtPath<PlotConfig>($"Assets/Data/Client/Story/Plot_C{e.chapterId}_S{e.sceneId}.asset");
                int limit = e.challengeRules.maxInstantsLimit;
                return new StoryMapScreen.BattleRule
                {
                    chapterId = e.chapterId,
                    sceneId = e.sceneId,
                    goal = plot != null && !string.IsNullOrEmpty(plot.goalText) ? plot.goalText : "Defeat every enemy",
                    lastInstant = limit > 0 ? Mathf.Min(limit, normal) : normal,
                    maxDeaths = e.challengeRules.maxAllyDeathsAllowed,
                    pick = e.unitsToPlace
                };
            }).ToList();
    }

    private static Sprite Sprite(string file, string part = null) =>
        AssetDatabase.LoadAllAssetsAtPath(System.IO.Path.GetFullPath($"{Art}{file}.png").Replace('\\', '/').Substring(Application.dataPath.Length - 6))
            .OfType<Sprite>().OrderByDescending(s => s.rect.width * s.rect.height).FirstOrDefault(s => part == null || s.name == part);
}
