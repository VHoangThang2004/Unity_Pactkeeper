using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static StoryMapScreen;

public class StoryMapTests
{
    private static readonly SceneDto[] Scenes = new[] { 1, 2, 3, 14 }.Select(i => new SceneDto { sceneId = i, type = i == 14 ? "Dialogue" : "Battle" }).ToArray();

    private static string States(int chapter, int scene, bool done = false, bool chapterDone = false, int shown = 0) =>
        string.Concat(Scenes.Select((_, i) => StateOf(new ProgressDto { chapterId = chapter, sceneId = scene, isCompleted = done, isChapterCompleted = chapterDone }, shown, Scenes, i).ToString()[0]));

    [Test]
    public void Map_UnlocksTheSameScenesAsTheBackend()
    {
        Assert.AreEqual("NLLL", States(0, 0), "before the first battle");
        Assert.AreEqual("DNLL", States(0, 2));
        Assert.AreEqual("DDNL", States(0, 2, done: true), "won, but not moved on yet");
        Assert.AreEqual("DDDL", States(0, 13), "at the gacha lesson");
        Assert.AreEqual("DDDD", States(1, 1), "a later chapter");
        Assert.AreEqual("DDDD", States(0, 14, done: true, chapterDone: true));
        Assert.AreEqual("LLLL", States(0, 3, shown: 1), "a chapter ahead");
    }

    [Test]
    public void Map_ShowsTheRealWinAndLoseRules()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/10_StoryProgress.unity", OpenSceneMode.Additive);
        try
        {
            var screen = scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<StoryMapScreen>(true)).First(s => s != null);
            SerializedProperty list = new SerializedObject(screen).FindProperty("rules");
            var encounters = AssetDatabase.FindAssets("t:StoryEncounterConfig", new[] { "Assets/Data/Server/Story" })
                .Select(g => AssetDatabase.LoadAssetAtPath<StoryEncounterConfig>(AssetDatabase.GUIDToAssetPath(g))).ToList();
            Assert.AreEqual(encounters.Count, list.arraySize, "Run SRPG/Build Story Map.");
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty rule = list.GetArrayElementAtIndex(i);
                var e = encounters.Single(x => x.chapterId == rule.FindPropertyRelative("chapterId").intValue && x.sceneId == rule.FindPropertyRelative("sceneId").intValue);
                int limit = e.challengeRules.maxInstantsLimit;
                Assert.AreEqual(limit > 0 ? limit : 150, rule.FindPropertyRelative("lastInstant").intValue, $"{e.name}: run SRPG/Build Story Map.");
                Assert.AreEqual(e.challengeRules.maxAllyDeathsAllowed, rule.FindPropertyRelative("maxDeaths").intValue, $"{e.name}: run SRPG/Build Story Map.");
                Assert.AreEqual(e.unitsToPlace, rule.FindPropertyRelative("pick").intValue, $"{e.name}: run SRPG/Build Story Map.");
                Assert.IsNotEmpty(rule.FindPropertyRelative("goal").stringValue);
            }
        }
        finally { EditorSceneManager.CloseScene(scene, true); }

        Assert.AreEqual("Lose: Instant 151 begins", LoseText(new BattleRule { chapterId = 0, lastInstant = 150, maxDeaths = -1 }));
        Assert.AreEqual("Lose: 2 of your units fall, or Instant 151 begins", LoseText(new BattleRule { chapterId = 1, lastInstant = 150, maxDeaths = 1 }));
    }
}
