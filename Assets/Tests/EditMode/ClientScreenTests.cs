using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// FN-19: Client screens and lobby connection
/// (camera keeps the board visible, chat bubbles fit their text, readable text colours, one lobby connection, loading screen)
/// </summary>
public class ClientScreenTests
{
    private readonly List<Object> _created = new();

    [TearDown]
    public void TearDown()
    {
        foreach (var o in _created)
            if (o != null) Object.DestroyImmediate(o);
        _created.Clear();
    }

    private static object Private(object target, string field) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

    private ClientCameraController NewCamera()
    {
        var go = new GameObject("TestCamera");
        _created.Add(go);
        var controller = go.AddComponent<ClientCameraController>();
        controller.cam = go.AddComponent<Camera>();
        controller.cam.orthographic = true;
        controller.cam.orthographicSize = 5f;
        controller.cam.aspect = 16f / 9f;
        return controller;
    }

    [TestCase(-3f, 4f)]
    [TestCase(5f, 0f)]
    [TestCase(1f, 2f)]
    public void FN19_Camera_CentringOnAnyUnit_KeepsTheBoardClearOfTheBars(float x, float y)
    {
        var camera = NewCamera();
        var board = new Bounds(new Vector3(1f, 2f, 0f), new Vector3(8.9f, 5.57f, 0f));
        camera.SetBoard(board);
        camera.CenterOn(new Vector3(x, y, 0f), instant: true);

        Vector3 low = camera.cam.WorldToViewportPoint(board.min), high = camera.cam.WorldToViewportPoint(board.max);
        Assert.GreaterOrEqual(low.x, 0f, "left edge is on screen");
        Assert.LessOrEqual(high.x, 0.84f, "right edge stays clear of the goal box");
        Assert.GreaterOrEqual(low.y, 0.235f, "bottom row stays above the skill panel");
        Assert.LessOrEqual(high.y, 0.835f, "top row stays below the top bars");
    }

    [Test]
    public void FN19_Camera_BoardLargerThanTheScreen_StillFollowsTheUnit()
    {
        var camera = NewCamera();
        camera.SetBoard(new Bounds(Vector3.zero, new Vector3(30f, 20f, 0f)));
        camera.CenterOn(new Vector3(4f, 3f, 0f), instant: true);
        Assert.AreEqual(4f, camera.transform.position.x, 0.001f);
        Assert.AreEqual(3f, camera.transform.position.y, 0.001f);
    }

    [Test]
    public void FN19_ChatBubble_GrowsOnlyForLongMessages()
    {
        float normal = BubbleHeight("Rematch tonight?", out float normalRow);
        float tall = BubbleHeight(string.Concat(Enumerable.Repeat("Sure, I want to try a new lineup. ", 6)), out float tallRow);
        Assert.AreEqual(0f, normalRow, "a normal message keeps the usual row");
        Assert.Greater(tall, normal);
        Assert.AreEqual(tall - normal, tallRow, 0.5f, "the row grows as much as the bubble, so messages don't overlap");
    }

    private float BubbleHeight(string message, out float extraRow)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/ChatMessageItem.prefab");
        var go = Object.Instantiate(prefab);
        _created.Add(go);
        var item = go.GetComponent<ChatMessageItem>();
        item.Setup(new DirectChatMessageDto { senderId = "someone-else", senderUsername = "Ironjaw", text = message });
        var row = go.GetComponent<LayoutElement>();
        extraRow = row != null ? row.preferredHeight : 0f;
        return ((TMP_Text)Private(item, "friendMessageText")).rectTransform.rect.height;
    }

    [Test]
    public void FN19_ScreenText_ContrastsWithItsBackground()
    {
        var mail = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/NotificationItem.prefab");
        foreach (var text in mail.GetComponentsInChildren<TMP_Text>(true))
            Assert.Less(text.color.grayscale, 0.3f, $"mailbox text '{text.name}' must be dark on the light row");

        var settings = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/SettingCanvasRemake.prefab");
        string[] buttons = { "SaveButton", "QuitButton", "LogoutButton", "AudioButton", "ControlButton" };
        foreach (string name in buttons)
        {
            var button = settings.GetComponentsInChildren<Button>(true).Single(b => b.name == name);
            Assert.Greater(button.GetComponentInChildren<TMP_Text>(true).color.grayscale, 0.8f, $"'{name}' text must be light on the dark button");
        }
    }

    [Test]
    public void FN19_LobbyHub_ConnectTwice_KeepsTheFirstConnection()
    {
        string oldToken = PlayerSession.Token;
        var go = new GameObject("TestLobbyHub");
        _created.Add(go);
        var config = ScriptableObject.CreateInstance<BackendConfig>(); // not destroyed here: the background attempt may still read it
        config.backendUrl = "http://127.0.0.1:1"; // nothing listens here
        var hub = go.AddComponent<LobbyHubClient>();
        hub.SetConfig(config);
        try
        {
            PlayerSession.Token = "test-token";
            hub.Connect();
            object first = Private(hub, "webSocket");
            hub.Connect();
            Assert.IsNotNull(first);
            Assert.AreSame(first, Private(hub, "webSocket"));
        }
        finally
        {
            hub.Disconnect();
            PlayerSession.Token = oldToken;
        }
    }

    [Test]
    public void FN19_LobbyHub_NeverLogsTheLoginToken()
    {
        var leaks = File.ReadAllLines("Assets/Scripts/Client/LobbyHubClient.cs")
            .Where(line => line.Contains("Debug.Log") && (line.Contains("{wsUrl}") || line.Contains("PlayerSession.Token")));
        CollectionAssert.IsEmpty(leaks);
    }

    [Test]
    public void FN19_LoadingScreen_GoesThroughAllCharacters_NeverTheSameTwiceInARow()
    {
        for (int start = 0; start < 7; start++)
        {
            var looks = Enumerable.Range(0, 21).Select(n => LoadingScreen.LookFor(n, start)).ToList();
            Assert.AreEqual(7, looks.Count(l => l == LoadingScreen.Lineup), "every third loading shows the class lineup");
            for (int uId = 1; uId <= 7; uId++)
                Assert.AreEqual(2, looks.Count(l => l == uId), $"character {uId}");
            for (int n = 1; n < looks.Count; n++)
                Assert.AreNotEqual(looks[n - 1], looks[n]);
        }
    }

    [TestCase(0.35f, 0.7f, 0.7f)]
    [TestCase(0.7f, 0.35f, 0.7f)]
    [TestCase(0.35f, -1f, 0.35f)]
    [TestCase(0.9f, 3f, 1f)]
    public void FN19_LoadingScreen_BarNeverRunsBackwards(float current, float wanted, float expected) =>
        Assert.AreEqual(expected, LoadingScreen.NextProgress(current, wanted), 0.0001f);

    [TestCase("Assets/Resources/UI/LoadingScreen.prefab")]
    [TestCase("Assets/Prefabs/UI/LoadingScreen.prefab")]
    public void FN19_LoadingScreen_EveryCharacterHasPictureNameAndTip(string path)
    {
        var screen = AssetDatabase.LoadAssetAtPath<LoadingScreen>(path);
        Assert.IsNotNull(Private(screen, "loadingText"));
        Assert.IsNotNull(Private(screen, "classes"));
        var units = ((UnitPrefabRegistry)Private(screen, "units")).Entries;
        for (int uId = 1; uId <= 7; uId++)
        {
            var unit = units.Single(u => u.uId == uId);
            Assert.IsNotNull(unit.art, $"picture of {uId}");
            Assert.IsNotEmpty(unit.unitName, $"name of {uId}");
            Assert.IsNotEmpty(LoadingScreen.TipFor(uId), $"tip of {uId}");
        }
    }

    [TestCase(0, 0f, false, true)]   // a new scene first gets a moment to start
    [TestCase(2, 0.1f, false, false)]
    [TestCase(9, 0.4f, true, true)]  // still loading: the hourglass stays, no empty page
    [TestCase(99, 8.1f, true, false)] // very slow server: show the new screen anyway
    public void FN19_SceneChange_WaitsForTheContent_ButNotForever(int frames, float seconds, bool stillLoading, bool expected) =>
        Assert.AreEqual(expected, UISceneTransition.KeepWaiting(frames, seconds, stillLoading));

    [TestCase(0.4f, true)]
    [TestCase(2.9f, true)]
    [TestCase(3.1f, false)]
    public void FN19_LoadingScreen_StaysLongEnoughToRead(float secondsShown, bool stays) =>
        Assert.AreEqual(stays, LoadingScreen.TooEarlyToHide(secondsShown));

    [Test]
    public void FN19_BackButton_SamePlaceAndPicture_WhateverItWasBefore()
    {
        var go = new GameObject("Back", typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.localScale = Vector3.one * 0.54f; // like the old ones in Units and Gacha
        rect.anchoredPosition = new Vector2(500f, 500f);

        UnityEngine.UI.Image image = UIBuild.BackButton(rect, "Units");

        Assert.IsNotNull(image.sprite, "the shared arrow picture is missing");
        Assert.AreEqual(Vector3.one, rect.localScale);
        Assert.AreEqual(new Vector2(24f, -16f), rect.anchoredPosition);
        Assert.AreEqual(new Vector2(72f, 72f), rect.sizeDelta);
        Assert.AreEqual("Units", go.GetComponentInChildren<TMPro.TextMeshProUGUI>().text);
        Object.DestroyImmediate(go);
    }

    [TestCase("GET", "PlayerProfile", true, true)]
    [TestCase("PUT", "TeamLoadout", true, false)]
    [TestCase("PATCH", "PlayerProfile/unit/u1/weapon", false, true)]
    [TestCase("POST", "gacha/pull", false, false)]
    [TestCase("POST", "shop/purchase", false, false)]
    [TestCase("POST", "Auth/login", false, false)]
    public void FN19_Cache_ForgetsWhatAChangeMadeOld(string method, string path, bool keepsUnits, bool keepsSquad)
    {
        foreach (string known in new[] { "PlayerProfile", "TeamLoadout", "UnitDefinition" }) ApiCache.Put(known, "x");
        var config = ScriptableObject.CreateInstance<BackendConfig>();
        using (var request = new UnityEngine.Networking.UnityWebRequest($"http://127.0.0.1/api/{path}", method))
            config.SetHeaders(request, "token"); // every request of the game goes through here

        Assert.AreEqual(keepsUnits, ApiCache.Get("PlayerProfile") != null, "units");
        Assert.AreEqual(keepsSquad, ApiCache.Get("TeamLoadout") != null, "squad");
        Assert.IsNotNull(ApiCache.Get("UnitDefinition"), "the rules of the game don't change while playing");

        ApiCache.Watch(new UnityEngine.Networking.UnityWebRequest("http://127.0.0.1/api/x", "POST")); // leave nothing for other tests
        Object.DestroyImmediate(config);
    }

    [Test]
    public void FN19_NoRainbowText_InAnyScreen()
    {
        foreach (string folder in new[] { "Assets/Scenes", "Assets/Prefabs", "Assets/Resources" })
            foreach (string file in System.IO.Directory.GetFiles(folder, "*.*", System.IO.SearchOption.AllDirectories))
                if (file.EndsWith(".unity") || file.EndsWith(".prefab"))
                    StringAssert.DoesNotContain("m_enableVertexGradient: 1", System.IO.File.ReadAllText(file), file);
    }

    private static MatchResult.Unit Fighter(int id, int kills, int damage, int healing, int diedAt = -1, int killer = -1) =>
        new() { uId = id, kills = kills, damageDealt = damage, healingDone = healing, alive = diedAt < 0, diedAtInstant = diedAt, killedByUId = killer };

    /// <summary>"me" is the second player, to catch mixed up sides.</summary>
    private static MatchResult FinishedMatch(string winner, int myUnitsLeft, int theirUnitsLeft, string gaveUp = null) => new()
    {
        player1Id = "foe", player2Id = "me", player1Name = "Ironjaw", player2Name = "Varek", mode = "ranked", status = "completed",
        result = new MatchResult.Details
        {
            winnerId = winner, isForfeit = gaveUp != null, forfeitPlayerId = gaveUp, totalInstants = 64,
            player1RatingDelta = -13, player2RatingDelta = 16, player1GemsGained = 20, player2GemsGained = 80, player2ExpGained = 40,
            afterMatchTeamData = new[]
            {
                new MatchResult.Team { playerId = "foe", unitsAlive = theirUnitsLeft, totalUnits = 5, units = new[] { Fighter(1, 1, 3, 0, 29, 7), Fighter(5, 0, 1, 2) } },
                new MatchResult.Team { playerId = "me", unitsAlive = myUnitsLeft, totalUnits = 5, units = new[] { Fighter(5, 0, 4, 3), Fighter(4, 0, 4, 0, 12, 1), Fighter(7, 1, 2, 0) } }
            }
        }
    };

    [TestCase("me", 3, 0, null, "All enemy units defeated")]
    [TestCase("foe", 0, 2, null, "All your units fell")]
    [TestCase("me", 3, 2, null, "Time ran out, you had more units left")]
    [TestCase("foe", 1, 2, null, "Time ran out, the enemy had more units left")]
    [TestCase("", 2, 2, null, "Time ran out with equal units left")]
    [TestCase("", 0, 0, null, "Both teams fell")]
    [TestCase("me", 5, 5, "foe", "The enemy gave up")]
    [TestCase("foe", 5, 5, "me", "You gave up")]
    public void FN19_Result_SaysWhyTheMatchEnded(string winner, int mine, int theirs, string gaveUp, string reason)
    {
        MatchResult match = FinishedMatch(winner, mine, theirs, gaveUp);
        Assert.AreEqual(reason, match.Reason("me"));
        Assert.AreEqual(winner == "me", match.Won("me"));
        Assert.AreEqual(winner == "", match.IsDraw);
    }

    [Test]
    public void FN19_Result_ShowsEachPlayerTheirOwnSide()
    {
        MatchResult match = FinishedMatch("me", 2, 1);
        Assert.AreEqual("Ironjaw", match.EnemyName("me"));
        Assert.AreEqual("Varek", match.EnemyName("foe"));
        Assert.AreEqual((16, 40, 80), (match.RatingDelta("me"), match.Exp("me"), match.Gems("me")));
        Assert.AreEqual((-13, 0, 20), (match.RatingDelta("foe"), match.Exp("foe"), match.Gems("foe")));

        CollectionAssert.AreEqual(new[] { 7, 5, 4 }, MatchResult.Ranked(match.TeamOf("me", false)).Select(u => u.uId), "kills first, then damage, then healing");
        var kills = match.Kills("me");
        CollectionAssert.AreEqual(new[] { 12, 29 }, kills.Select(k => k.Instant));
        Assert.AreEqual((1, 4, false), (kills[0].Killer, kills[0].Victim, kills[0].Mine));
        Assert.AreEqual((7, 1, true), (kills[1].Killer, kills[1].Victim, kills[1].Mine));
    }

    [Test]
    public void FN19_Result_KillsOnTheTimelineNeverCoverEachOther()
    {
        float[] far = MatchResult.Spread(new[] { 10, 50 }, 100, 700f, 78f);
        CollectionAssert.AreEqual(new[] { 70f, 350f }, far, "with enough room each stands at its instant");

        float[] tight = MatchResult.Spread(new[] { 3, 3, 60, 61, 62, 62, 63, 64, 64, 64 }, 64, 700f, 78f);
        Assert.GreaterOrEqual(tight[0], 0f);
        Assert.LessOrEqual(tight[^1], 700.01f);
        for (int i = 1; i < tight.Length; i++) Assert.GreaterOrEqual(tight[i] - tight[i - 1], 77.7f);
        Assert.IsEmpty(MatchResult.Spread(new int[0], 0, 700f, 78f));
    }

    [TestCase(268, 284, 0.68f, 0.84f)]
    [TestCase(292, 308, 0f, 0.08f)] // rank up: the bar starts again
    [TestCase(205, 192, 1f, 0.92f)] // rank lost
    [TestCase(5, 0, 0.05f, 0f)]
    [TestCase(720, 736, 1f, 1f)] // nothing above the highest rank
    public void FN19_Result_RankBar(int before, int after, float from, float to)
    {
        var bar = RankingManager.BarOf(before, after);
        Assert.AreEqual(from, bar.from, 0.001f);
        Assert.AreEqual(to, bar.to, 0.001f);
    }
}
