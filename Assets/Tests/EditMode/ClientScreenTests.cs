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
        Assert.AreEqual(normal + 50f, normalRow, 0.5f, "a normal friend message keeps the fixed bubble + header/time row height");
        Assert.Greater(tall, normal, "a long message must expand the speech bubble vertically");
        Assert.Greater(tallRow, normalRow, "a long message must expand the row height so messages don't overlap");
        Assert.AreEqual(tall - normal, tallRow - normalRow, 0.5f, "the row grows by the exact bubble height delta");
    }

    private float BubbleHeight(string message, out float rowHeight)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/ChatMessageItem.prefab");
        var go = Object.Instantiate(prefab);
        _created.Add(go);
        var item = go.GetComponent<ChatMessageItem>();
        item.Setup(new DirectChatMessageDto { senderId = "someone-else", senderUsername = "Ironjaw", text = message });
        var row = go.GetComponent<LayoutElement>();
        rowHeight = row != null ? row.preferredHeight : 0f;
        var msgText = (TMP_Text)Private(item, "friendMessageText");
        var bgRt = msgText.transform.parent as RectTransform;
        return bgRt != null ? bgRt.sizeDelta.y : msgText.rectTransform.rect.height;
    }

    [Test]
    public void FN19_ChatBubble_PlayerMessage_RightAlignedWithZeroFlipRotation()
    {
        string prevId = PlayerSession.PlayerId;
        string prevName = PlayerSession.Username;
        try
        {
            PlayerSession.PlayerId = "me-unit-test";
            PlayerSession.Username = "Varek";

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/ChatMessageItem.prefab");
            var go = Object.Instantiate(prefab);
            _created.Add(go);
            var item = go.GetComponent<ChatMessageItem>();
            item.Setup(new DirectChatMessageDto { senderId = "me-unit-test", senderUsername = "Varek", text = "Ready for ranked!" });

            var playerBubble = (GameObject)Private(item, "playerBubble");
            var friendBubble = (GameObject)Private(item, "friendBubble");
            var playerText = (TMP_Text)Private(item, "playerMessageText");
            var bgRt = playerText.transform.parent as RectTransform;

            Assert.IsTrue(playerBubble.activeSelf, "own message must activate playerBubble");
            Assert.IsFalse(friendBubble.activeSelf, "own message must hide friendBubble");
            Assert.AreEqual(Quaternion.identity, bgRt.localRotation, "player bubble background must not inherit legacy 180-deg Y flip");
            Assert.AreEqual(Quaternion.identity, playerText.rectTransform.localRotation, "player message text must not be mirrored");
            Assert.AreEqual(new Vector2(1f, 1f), bgRt.pivot, "player bubble must anchor/pivot to top-right");
        }
        finally
        {
            PlayerSession.PlayerId = prevId;
            PlayerSession.Username = prevName;
        }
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

    [Test]
    public void FN19_LoadingScreen_ShowsEachClassWithItsOwnSkills()
    {
        var screen = AssetDatabase.LoadAssetAtPath<LoadingScreen>("Assets/Resources/UI/LoadingScreen.prefab");
        var classes = (ClassDefinitionRegistry)Private(screen, "classes");
        for (int id = 1; id <= 6; id++) // the Slayer has no class skills and no card yet
        {
            var entry = classes.Get(id);
            // Same numbers as the ClassDefinitions and WeaponDefinitions of the backend
            Assert.AreEqual((1000 + id, 2000 + id, 3000 + id), (entry.move.skillId, entry.attack.skillId, entry.classSkill.skillId));
            Assert.IsNotEmpty(LoadingScreen.ClassSkillText(id));
            foreach (var skill in new[] { entry.move, entry.attack, entry.classSkill })
                Assert.IsTrue(skill.targetPattern.cells.All(c => Mathf.Abs(c.x) <= 3 && Mathf.Abs(c.y) <= 3), $"{skill.skillName} fits in the 7 x 7 grid");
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

    private const string LoginEvent = "{\"eventKey\":\"login_7_days\",\"isEnabled\":true,\"loginDays\":[{\"rewardGems\":600,\"isUnlocked\":true},{\"rewardGems\":1000}]}";
    private const string FinishedVisit = "{\"eventKey\":\"visit_website\",\"isEnabled\":true,\"isCompleted\":true}";
    private const string TopUpEvent = "{\"eventKey\":\"x2_first_topup\",\"isEnabled\":true}";

    [Test]
    public void FN19_EventSign_ShowsOnlyRunningEvents_WithTheRealRewards()
    {
        string json = $"{{\"events\":[{LoginEvent},{FinishedVisit},{TopUpEvent}]}}";
        var slides = EventBannerCarousel.SlidesFor(json, true, false);
        CollectionAssert.AreEqual(new[] { "login_7_days", "rook" }, slides.Select(s => s.key));
        Assert.AreEqual("Up to 1,600 free gems", slides[0].text);
        Assert.IsTrue(slides[0].rewardReady);
        Assert.AreEqual(3, EventBannerCarousel.SlidesFor(json, true, true).Count, "the top-up event only when it is switched on");
    }

    [TestCase(null, "Events")]
    [TestCase("{\"events\":[" + FinishedVisit + "]}", "All events finished")]
    public void FN19_EventSign_IsNeverEmpty(string json, string title) =>
        Assert.AreEqual(title, EventBannerCarousel.SlidesFor(json, false, false).Single().title);

    [TestCase(5, 5, 0)]
    [TestCase(-1, 5, 4)]
    [TestCase(-6, 5, 4)]
    public void FN19_EventSign_GoesRoundInBothDirections(int position, int count, int expected) =>
        Assert.AreEqual(expected, EventBannerCarousel.Wrap(position, count));

    [TestCase("login")]
    [TestCase("ascension")]
    [TestCase("website")]
    [TestCase("rook")]
    [TestCase("topup")]
    [TestCase("Ring")]
    public void FN19_EventSign_HasEveryPicture(string picture) =>
        Assert.IsNotNull(Resources.Load<Sprite>("UI/EventBanners/" + picture));

    [TestCase(150, "Gems1")]
    [TestCase(200, "Gems2")]
    [TestCase(3000, "Gems3")]
    public void FN19_RewardMoment_BiggerRewardBiggerPile(int gems, string pile) => Assert.AreEqual(pile, RewardMoment.PileFor(gems));

    [TestCase(0, 12480)]
    [TestCase(5, 12542)]
    [TestCase(12, 12630)]
    public void FN19_RewardMoment_CounterEndsAtTheNewBalance(int landed, int expected) =>
        Assert.AreEqual(expected, RewardMoment.BalanceAfter(12630, 150, landed, 12));

    [TestCase("Chest")]
    [TestCase("ChestGold")]
    [TestCase("ChestOpen")]
    [TestCase("Light")]
    [TestCase("Gems1")]
    [TestCase("Gems2")]
    [TestCase("Gems3")]
    public void FN19_RewardMoment_HasEveryPicture(string picture) =>
        Assert.IsNotNull(Resources.Load<Sprite>("UI/Reward/" + picture));

    [Test]
    public void FN19_MatchTimer_NeverCatchesClicks()
    {
        // It lies over the top of the open windows, also while it is not to be seen
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/3_MainMenu.unity", UnityEditor.SceneManagement.OpenSceneMode.Additive);
        try
        {
            var timer = scene.GetRootGameObjects().Select(o => o.GetComponentInChildren<MatchmakingTimerUI>(true)).First(t => t != null);
            foreach (Graphic part in timer.GetComponentsInChildren<Graphic>(true))
                Assert.IsFalse(part.raycastTarget, part.name);
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
    }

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

    [Test]
    public void FN19_C0S0_AnimatedSpriteSheets_AndDialogueFrameSpritesExist()
    {
        string[] sheets =
        {
            "StorySlides/sheet_c0_ambush",
            "StorySlides/sheet_c0_heavenly_eye",
            "StorySlides/sheet_c0_pactkeeper_awaken",
            "StorySlides/sheet_c0_reinhardt_briefing"
        };
        foreach (string path in sheets)
        {
            Sprite[] frames = Resources.LoadAll<Sprite>(path);
            Assert.IsNotNull(frames, $"Missing sprite sheet at Resources/{path}");
            Assert.GreaterOrEqual(frames.Length, 8, $"Expected >= 8 animation frames in {path}");
            Assert.AreEqual(FilterMode.Point, frames[0].texture.filterMode, $"{path} must use Point filtering for crisp 16-bit pixel art");
        }

        Sprite box = Resources.Load<Sprite>("StorySlides/UI_Story_DialogueBox");
        Sprite plaque = Resources.Load<Sprite>("StorySlides/UI_Story_SpeakerPlaque");
        Assert.IsNotNull(box, "Missing Resources/StorySlides/UI_Story_DialogueBox");
        Assert.IsNotNull(plaque, "Missing Resources/StorySlides/UI_Story_SpeakerPlaque");
        Assert.AreEqual(FilterMode.Point, box.texture.filterMode);
        Assert.AreEqual(FilterMode.Point, plaque.texture.filterMode);
    }

    [Test]
    public void FN19_RankingPolish_WideFrameSprite_AndProgressCalculation()
    {
        Sprite frame = Resources.Load<Sprite>("UI/Ranking/UI_Leaderboard_Frame_Wide");
        Assert.IsNotNull(frame, "Missing Resources/UI/Ranking/UI_Leaderboard_Frame_Wide");
        Assert.AreEqual(FilterMode.Point, frame.texture.filterMode, "Leaderboard frame must remain Point-filtered");
        Assert.GreaterOrEqual(frame.texture.width, 500, "Leaderboard frame must remain wide enough to prevent row clipping");

        var host = new GameObject("RankingPolishHost", typeof(RectTransform));
        _created.Add(host);
        var polish = host.AddComponent<RankingPolishUI>();
        var detailPanel = new GameObject("DetailPanel", typeof(RectTransform));
        detailPanel.transform.SetParent(host.transform, false);

        polish.Initialize(null, detailPanel, null, null, null);

        polish.UpdateRankProgress(150, currentTier: 1, currentTierMinScore: 100, nextTierMinScore: 200, nextTierName: "Captain", nextTierBadge: null, isMaxTier: false);
        var fill = (Image)Private(polish, "_progressFillImg");
        var label = (TextMeshProUGUI)Private(polish, "_progressLabelText");
        var caption = (TextMeshProUGUI)Private(polish, "_nextTierCaptionText");
        Assert.AreEqual(0.5f, fill.fillAmount, 0.001f);
        StringAssert.Contains("150 / 200", label.text);
        StringAssert.Contains("Captain", label.text);
        Assert.AreEqual("NEXT", caption.text);

        polish.UpdateRankProgress(0, currentTier: -1, currentTierMinScore: 0, nextTierMinScore: 100, nextTierName: "Master", nextTierBadge: null, isMaxTier: false);
        Assert.AreEqual(0f, fill.fillAmount, 0.001f);

        polish.UpdateRankProgress(720, currentTier: 6, currentTierMinScore: 600, nextTierMinScore: 600, nextTierName: "Union", nextTierBadge: null, isMaxTier: true);
        Assert.AreEqual(1f, fill.fillAmount, 0.001f);
        StringAssert.Contains("MAX TIER REACHED", label.text);
        Assert.AreEqual("MAX", caption.text);
    }

    [Test]
    public void FN19_BespokePixelUIKits_MailboxSocialGachaProfileChain_ExistAndPointFiltered()
    {
        string[] paths =
        {
            "UI/SocialKit/UI_Social_Bubble_Me",
            "UI/SocialKit/UI_Social_Bubble_Friend",
            "UI/SocialKit/UI_Social_FriendFrame",
            "UI/SocialKit/UI_Social_StatusDot",
            "UI/GachaRedesign/UI_Gacha_HeroFrame",
            "UI/GachaRedesign/UI_Gacha_BannerRail",
            "UI/GachaRedesign/UI_Gacha_TabFrame_Active",
            "UI/GachaRedesign/UI_Gacha_TabFrame_Idle",
            "UI/GachaRedesign/UI_Gacha_CategoryRibbon",
            "UI/GachaRedesign/UI_Gacha_GuaranteeStrip",
            "UI/ProfileChain/UI_ProfileHeader_NoChain",
            "UI/ProfileChain/UI_EventParchment_NoChain",
            "UI/ProfileChain/UI_ChainLink_Front",
            "UI/ProfileChain/UI_ChainLink_Side"
        };

        foreach (string path in paths)
        {
            Sprite sp = Resources.Load<Sprite>(path);
            Assert.IsNotNull(sp, $"Missing bespoke pixel sprite at Resources/{path}");
            Assert.AreEqual(FilterMode.Point, sp.texture.filterMode, $"Sprite Resources/{path} must use Point filtering");
        }
    }

    // The counter comes from the server, for the banner list and after every pull
    [TestCase(30, 12, false, "Guaranteed Unit: 12 / 30")]
    [TestCase(30, 0, true, "Guaranteed Rate-up Unit: 0 / 30")]
    [TestCase(0, 5, false, "No Guarantee")]
    public void FN19_GachaCounter_ShowsTheServersNumbers(int threshold, int pulls, bool rateUp, string expected)
    {
        string state = $"\"pullsSinceRare\":{pulls},\"guaranteedFeatured\":{(rateUp ? "true" : "false")}";
        var banner = JsonUtility.FromJson<GachaBannerDto>($"{{\"pityThreshold\":{threshold},{state}}}");
        Assert.AreEqual(expected, System.Text.RegularExpressions.Regex.Replace(GachaPolishUI.PityLabel(banner), "<.*?>", ""));

        var pull = JsonUtility.FromJson<GachaPullResponseDto>("{" + state + "}");
        Assert.AreEqual((pulls, rateUp), (pull.pullsSinceRare, pull.guaranteedFeatured));
    }

    [TestCase(0, "100 to Master")]
    [TestCase(284, "16 to Pactkeeper")]
    [TestCase(300, "100 to Warlord")]
    [TestCase(640, "Highest rank")]
    public void FN19_Profile_SaysWhatIsMissingToTheNextRank(int rating, string expected) =>
        Assert.AreEqual(expected, ProfileTabManager.ToNextRank(rating));

    [TestCase("{\"shownUnitId\":4,\"ownedUnits\":[{\"unitDefinitionUId\":2},{\"unitDefinitionUId\":4}]}", 4)]
    [TestCase("{\"ownedUnits\":[{\"unitDefinitionUId\":2}]}", 2)]
    [TestCase("{\"ownedUnits\":[]}", 0)]
    public void FN19_Profile_ShowsTheChosenUnit_OrTheFirstOwnedOne(string json, int expected) =>
        Assert.AreEqual(expected, ProfileTabManager.ShownUnit(JsonUtility.FromJson<PlayerProfileResponse>(json)));

    [Test]
    public void FN19_Profile_HasTheSameRankBadgesAsTheRankingScreen()
    {
        string Badges(string scene, string field) => System.Text.RegularExpressions.Regex.Match(
            System.IO.File.ReadAllText($"Assets/Scenes/{scene}.unity").Replace("\r", ""), $@"\n  {field}:\n((?:  - .*\n)+)").Groups[1].Value;

        string ranking = Badges("11_Ranking", "rankBadgeSprites");
        Assert.AreEqual(RankingManager.RankNames.Length, ranking.Split("- ").Length - 1);
        Assert.AreEqual(ranking, Badges("3_MainMenu", "rankTierSprites"));
    }

    private const string FoundMatch = "{\"matchId\":\"m\",\"mode\":\"MODE\",\"player1Name\":\"Ana\",\"player2Name\":\"Ben\"," +
        "\"player1\":{\"playerId\":\"a\",\"level\":3,\"rating\":120,\"shownUnitId\":4},\"player2\":{\"playerId\":\"b\",\"level\":9,\"rating\":640,\"shownUnitId\":7}}";

    [TestCase("a", "Ana", 4, "Ben", 7)]
    [TestCase("b", "Ben", 7, "Ana", 4)]
    public void FN19_MatchFound_ThisPlayerIsAlwaysOnTheLeft(string myId, string left, int leftUnit, string right, int rightUnit)
    {
        var match = MatchmakingManager.MatchFor(JsonUtility.FromJson<LobbyHubClient.MatchReadyData>(FoundMatch.Replace("MODE", "friendly")), myId, null);
        Assert.AreEqual((left, leftUnit, right, rightUnit), (match.me.name, match.me.unitId, match.opponent.name, match.opponent.unitId));
        Assert.IsNull(match.me.badge, "a rank badge outside of ranked matches");
    }

    [Test]
    public void FN19_MatchFound_RankedShowsTheBadgeOfEachPlayer()
    {
        var badges = Enumerable.Range(0, 7).Select(_ => Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.zero)).ToArray();
        var match = MatchmakingManager.MatchFor(JsonUtility.FromJson<MatchmakingManager.CurrentMatchResponse>(FoundMatch.Replace("MODE", "ranked")), "a", badges);
        Assert.AreSame(badges[1], match.me.badge);
        Assert.AreSame(badges[6], match.opponent.badge);
    }

    private static QuestManager.Quest Quest(string title, string period, bool done = false, bool claimed = false, int chapter = -1) => new()
    {
        rule = new QuestManager.RewardRuleDto
        {
            id = title, title = title, resetPeriod = period, actionType = chapter >= 0 ? "StoryProgress" : "MatchResult",
            conditions = chapter >= 0 ? new[] { new QuestManager.RewardConditionDto { field = "chapterId", op = "==", value = chapter.ToString() } } : null
        },
        progress = new QuestManager.RewardProgressDto { ruleId = title, isCompleted = done, isReceived = claimed }
    };

    [Test]
    public void FN19_QuestBoard_SplitsSections_ReadyFirst_ClaimedLast_OnlyTheNextChapter()
    {
        var all = new[]
        {
            Quest("claimed", "Lifetime", true, true), Quest("running", "Lifetime"), Quest("ready", "Lifetime", true), Quest("day", "Daily"), Quest("week", "Weekly"),
            Quest("ch2", "Lifetime", chapter: 2), Quest("ch1", "Lifetime", true, chapter: 1), Quest("ch0", "Lifetime", true, true, 0),
        };
        string Names(QuestManager.Section s) => string.Join(" ", QuestManager.OnBoard(all, s).Select(q => q.rule.id));
        Assert.AreEqual("day", Names(QuestManager.Section.Daily));
        Assert.AreEqual("week", Names(QuestManager.Section.Weekly));
        Assert.AreEqual("ready ch1 running claimed", Names(QuestManager.Section.Achievements));
        Assert.AreEqual(QuestManager.Section.Achievements, QuestManager.SectionOf(new QuestManager.RewardRuleDto()), "a quest from an older server");
    }

    [TestCase(19200, "5h 20m")]
    [TestCase(363600, "4d 5h")]
    [TestCase(86400, "1d 0h")]
    [TestCase(3541, "1h 0m")]
    [TestCase(0, "1m")]
    public void FN19_QuestBoard_TimeLeft(int seconds, string expected) => Assert.AreEqual(expected, QuestManager.TimeLeft(seconds));

    [Test]
    public void FN19_QuestBoard_ShortChapterTitle_AndAllPicturesExist()
    {
        Assert.AreEqual("The Iron Wall", QuestManager.TitleOf(new QuestManager.RewardRuleDto { actionType = "StoryProgress", title = "Chapter 1 Clear: The Iron Wall" }));
        Assert.AreEqual("Win: now", QuestManager.TitleOf(new QuestManager.RewardRuleDto { actionType = "MatchResult", title = "Win: now" }));
        foreach (string name in new[] { "Board", "NoteA", "NoteB", "Pin", "Count", "Stamp" })
            Assert.IsNotNull(Resources.Load<Sprite>("UI/Quest/Quest" + name), name);
    }

    // Strong lights wash the board out: one small light per unit, and the battle colours stay in the battle.
    [Test]
    public void BattleLighting_StaysSoft_AndOutOfTheMenus()
    {
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Units" }))
        {
            var unit = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (unit.GetComponent<ClientUnit>() == null) continue;
            var lights = System.Array.FindAll(unit.GetComponentsInChildren<Behaviour>(true), b => b != null && b.GetType().Name == "Light2D");
            Assert.AreEqual(1, lights.Length, unit.name);
            Assert.LessOrEqual(new UnityEditor.SerializedObject(lights[0]).FindProperty("m_Intensity").floatValue, 0.5f, unit.name);
        }
        StringAssert.DoesNotContain(UnityEditor.AssetDatabase.AssetPathToGUID("Assets/Settings/CombatPostProcessProfile.asset"),
            System.IO.File.ReadAllText("Assets/UniversalRenderPipelineGlobalSettings.asset"), "the menus must not use the battle colours");
    }

    [TestCase(true, 0, false, ExpectedResult = true, TestName = "FN17_DeleteRead_ReadNewsGoes")]
    [TestCase(false, 0, false, ExpectedResult = false, TestName = "FN17_DeleteRead_UnreadStays")]
    [TestCase(true, 300, false, ExpectedResult = false, TestName = "FN17_DeleteRead_UnclaimedGiftStays")]
    [TestCase(true, 300, true, ExpectedResult = true, TestName = "FN17_DeleteRead_ClaimedGiftGoes")]
    public bool FN17_DeleteRead(bool read, int gems, bool claimed) =>
        new NotificationDto { isRead = read, rewardGems = gems, isClaimable = gems > 0, isClaimed = claimed }.IsOld;
}
