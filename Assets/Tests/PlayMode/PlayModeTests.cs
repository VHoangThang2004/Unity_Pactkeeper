using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

/// <summary>
/// FN-18: PlayMode UI Prefab Runtime & Overlay Lifecycle Verification
/// Runs real Unity frame loops (IEnumerator / yield return null) on core UI prefabs
/// without requiring Backend HTTP servers or active multiplayer networking.
/// </summary>
public class PlayModeTests
{
    private Camera _testCamera;
    private GameObject _canvasGo;
    private TutorialSpotlightView _spotlight;
    private TutorialDialogBoxUI _dialog;
    private HoverTooltipUI _tooltip;
    private CombatActionNoticeUI _notice;

    [SetUp]
    public void SetUp()
    {
        var camGo = new GameObject("TestCamera");
        _testCamera = camGo.AddComponent<Camera>();
        _testCamera.orthographic = true;
        _testCamera.orthographicSize = 5f;
        _testCamera.transform.position = new Vector3(4.5f, 3.5f, -10f);
    }

    [TearDown]
    public void TearDown()
    {
        if (_spotlight != null) Object.Destroy(_spotlight.gameObject);
        if (_dialog != null) Object.Destroy(_dialog.gameObject);
        if (_tooltip != null) Object.Destroy(_tooltip.gameObject);
        if (_notice != null) Object.Destroy(_notice.gameObject);
        if (_canvasGo != null) Object.Destroy(_canvasGo);
        if (_testCamera != null) Object.Destroy(_testCamera.gameObject);
    }

    [UnityTest]
    public IEnumerator FN18_TutorialSpotlight_FocusWorldCell_ShowsTightCutoutAndHidesCleanly()
    {
        var prefab = Resources.Load<TutorialSpotlightView>(TutorialSpotlightView.ResourcePrefabPath);
        Assert.IsNotNull(prefab, "Missing TutorialSpotlight.prefab.");

        _spotlight = Object.Instantiate(prefab);
        yield return null;

        bool focused = _spotlight.FocusWorldCell(new Vector2Int(4, 3), _testCamera, instant: true);
        yield return null;

        Assert.IsTrue(focused);
        Assert.IsTrue(_spotlight.IsVisible);
        Assert.Greater(_spotlight.CurrentHoleCanvasRect.width, 0f);
        Assert.Greater(_spotlight.CurrentHoleCanvasRect.height, 0f);

        _spotlight.HideImmediate();
        yield return null;

        Assert.IsFalse(_spotlight.IsVisible);
    }

    [UnityTest]
    public IEnumerator FN18_TutorialDialogBox_ShowAndSwitchPositions_UpdatesStateCleanly()
    {
        var prefab = Resources.Load<TutorialDialogBoxUI>("UI/TutorialDialogBox");
        Assert.IsNotNull(prefab, "Missing TutorialDialogBox.prefab.");

        _dialog = Object.Instantiate(prefab);
        yield return null;

        _dialog.Show("Tutorial", "Inspect Paladin passive.", DialogPosition.Bottom, showContinueHint: true);
        yield return null;

        Assert.IsTrue(_dialog.IsVisible);
        Assert.AreEqual(DialogPosition.Bottom, _dialog.CurrentPosition);

        _dialog.SetPosition(DialogPosition.Top);
        yield return null;
        Assert.AreEqual(DialogPosition.Top, _dialog.CurrentPosition);

        _dialog.SetPosition(DialogPosition.BottomAboveSkillBar);
        yield return null;
        Assert.AreEqual(DialogPosition.BottomAboveSkillBar, _dialog.CurrentPosition);

        _dialog.Hide();
        yield return null;
        Assert.IsFalse(_dialog.IsVisible);
    }

    [UnityTest]
    public IEnumerator FN18_TutorialDialogBox_TypewriterFastForward_NeverSkipsGuidedStepAndAdvancesOnSecondClick()
    {
        var prefab = Resources.Load<TutorialDialogBoxUI>("UI/TutorialDialogBox");
        Assert.IsNotNull(prefab, "Missing TutorialDialogBox.prefab.");

        _dialog = Object.Instantiate(prefab);
        yield return null;

        // 1. Guided step mode: advance callback is null -> clicking fast-forwards typewriter ONLY
        _dialog.SetOnPanelClick(null);
        _dialog.Show("Commander Reinhardt", "Move our Assassin to the highlighted clearing tile.", DialogPosition.Bottom, showContinueHint: false);
        yield return null;

        Assert.IsTrue(_dialog.IsTyping, "Dialogue should stream via typewriter initially.");
        _dialog.HandleDialogPanelClicked();
        Assert.IsFalse(_dialog.IsTyping, "Clicking dialog box while typing must immediately reveal full line.");
        Assert.AreEqual(int.MaxValue, _dialog.BodyText.maxVisibleCharacters);

        // Clicking again when no advance callback is bound stays visible and does not skip
        _dialog.HandleDialogPanelClicked();
        Assert.IsTrue(_dialog.IsVisible, "Guided dialog must remain visible until real target is clicked.");

        // 2. Pure TextBox dialogue mode: 1st click fast-forwards text, 2nd click invokes advance callback
        int advanceCount = 0;
        _dialog.SetOnPanelClick(() => advanceCount++);
        _dialog.Show("Commander Reinhardt", "Hold the line, Varek! Both flanks are closing in.", DialogPosition.Bottom, showContinueHint: true);
        yield return null;

        Assert.IsTrue(_dialog.IsTyping);
        _dialog.HandleDialogPanelClicked();
        Assert.IsFalse(_dialog.IsTyping, "First click on TextBox while typing must finish typewriter first.");
        Assert.AreEqual(0, advanceCount, "First click while typing must NOT skip straight to the next dialogue node.");

        _dialog.HandleDialogPanelClicked();
        Assert.AreEqual(1, advanceCount, "Second click after text finishes must advance cleanly.");

        _dialog.Hide();
        yield return null;
    }

    [UnityTest]
    public IEnumerator FN18_ComponentLoadingView_ShowAndHideImmediate_MountsOnContainerCleanly()
    {
        _canvasGo = new GameObject("TestLoadingCanvas", typeof(RectTransform), typeof(Canvas));
        var canvas = _canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        yield return null;

        var view = ComponentLoadingView.Show(_canvasGo.transform, "Fetching Roster", compact: false, dimBackground: true);
        yield return null;

        Assert.IsNotNull(view, "ComponentLoadingView.Show should instantiate prefab.");
        Assert.IsTrue(view.gameObject.activeSelf);
        Assert.AreSame(_canvasGo.transform, view.transform.parent);

        ComponentLoadingView.HideImmediate(_canvasGo.transform);
        yield return null;

        Assert.IsFalse(view.gameObject.activeSelf);
    }

    [UnityTest]
    public IEnumerator FN18_HoverTooltipUI_PrefabLifecycle_NonBlockingRaycastsAndOwnerHide()
    {
        var prefab = Resources.Load<HoverTooltipUI>("UI/HoverTooltip");
        Assert.IsNotNull(prefab, "Missing UI/HoverTooltip.prefab.");

        // Clear any RuntimeInitializeOnLoadMethod bootstrapped singleton (interactive Editor PlayMode)
        foreach (var existing in Object.FindObjectsByType<HoverTooltipUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Object.DestroyImmediate(existing.gameObject);

        _tooltip = Object.Instantiate(prefab);
        yield return null;

        var cg = _tooltip.GetComponentInChildren<CanvasGroup>(true);
        Assert.IsNotNull(cg, "HoverTooltipUI must have a CanvasGroup.");
        Assert.IsFalse(cg.blocksRaycasts, "Tooltip must never block raycasts.");
        Assert.IsFalse(cg.interactable, "Tooltip must not be interactable.");

        var canvas = _tooltip.GetComponent<Canvas>();
        Assert.IsNotNull(canvas);
        Assert.Less(canvas.sortingOrder, 960, "Tooltip sortingOrder must stay below TutorialDialogBox (960+).");

        // Exercise internal show + owner-guarded hide cleanly even in -batchmode
        var ownerA = new object();
        var ownerB = new object();
        var data = new TooltipData { Title = "Dagger", BadgeText = "DELAYED", BodyText = "Deals 1 DMG." };
        var showInternal = typeof(HoverTooltipUI).GetMethod("ShowInternal", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(showInternal);
        showInternal.Invoke(_tooltip, new object[] { ownerA, (System.Func<TooltipData>)(() => data), 0f, true });
        yield return null;

        Assert.IsTrue(HoverTooltipUI.IsVisible);

        HoverTooltipUI.HideIfOwner(ownerB);
        yield return null;
        Assert.IsTrue(HoverTooltipUI.IsVisible, "HideIfOwner with wrong owner must not dismiss tooltip.");

        HoverTooltipUI.HideIfOwner(ownerA);
        yield return null;
        Assert.IsFalse(HoverTooltipUI.IsVisible, "HideIfOwner with matching owner must dismiss tooltip.");
    }

    [UnityTest]
    public IEnumerator FN18_CombatActionNoticeUI_ShowInternalAndHide_TransitionsCleanly()
    {
        var prefab = Resources.Load<CombatActionNoticeUI>("UI/CombatActionNotice");
        Assert.IsNotNull(prefab, "Missing UI/CombatActionNotice.prefab.");

        foreach (var existing in Object.FindObjectsByType<CombatActionNoticeUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Object.DestroyImmediate(existing.gameObject);

        _notice = Object.Instantiate(prefab);
        yield return null;

        var showInternal = typeof(CombatActionNoticeUI).GetMethod("ShowInternal", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(showInternal);
        showInternal.Invoke(_notice, new object[] { "Not enough SP", CombatNoticeTone.Error, false });
        yield return null;

        var playingField = typeof(CombatActionNoticeUI).GetField("_isPlaying", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsTrue((bool)playingField.GetValue(_notice));

        CombatActionNoticeUI.Hide();
        yield return null;
        Assert.IsFalse((bool)playingField.GetValue(_notice));
    }

    [UnityTest]
    public IEnumerator FN18_StoryGoal_CrossesOutFallenEnemies_AndAnnounces()
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        TutorialContext.Reset();
        var nmGo = new GameObject("TestGoalNetworkManager");
        nmGo.AddComponent<Unity.Netcode.NetworkManager>();
        var go = new GameObject("TestGoalMatch");
        go.SetActive(false); // data only
        StoryObjectiveUI goal = null;
        try
        {
            yield return null;
            var session = go.AddComponent<ClientMatchSession>();
            var scene = go.AddComponent<ClientScene>();
            var controller = go.AddComponent<ClientController>();
            scene.unitPrefabRegistry = UnityEditor.AssetDatabase.LoadAssetAtPath<UnitPrefabRegistry>(
                UnityEditor.AssetDatabase.GUIDToAssetPath(UnityEditor.AssetDatabase.FindAssets("t:UnitPrefabRegistry")[0]));
            scene.unitPrefabRegistry.Init();
            controller.session = session;
            typeof(ClientController).GetField("scene", any).SetValue(controller, scene);
            typeof(ClientController).GetProperty("IsMatchReady", any).SetValue(controller, true);

            UnitData Unit(int id, int uId) => new UnitData { Id = id, UId = uId, CurrentHP = 3, MaxHP = 3 };
            ulong me = Unity.Netcode.NetworkManager.Singleton.LocalClientId;
            session.units = new System.Collections.Generic.List<UnitData> { Unit(1, 2), Unit(3, 3), Unit(4, 4) };
            session.teams = new System.Collections.Generic.List<TeamData>
            {
                new TeamData { teamId = 0, clientId = me, unitIds = new System.Collections.Generic.List<int> { 1 } },
                new TeamData { teamId = 1, clientId = me + 1UL, unitIds = new System.Collections.Generic.List<int> { 3, 4 } }
            };
            // One enemy fell before this player came back
            typeof(ClientMatchSession).GetProperty("Timeline", any).SetValue(session, new TimelineData
            {
                maxInstant = 150,
                events = new[] { new MatchEvent { Type = MatchEventType.Resolved, UnitId = 1, UId = 2, Hits = new[] { new MatchEvent.Hit { UnitId = 5, UId = 4, Team = 1, Died = true } } } }
            });
            typeof(ClientMatchSession).GetProperty("SyncState", any).SetValue(session, SyncStateValue.Idle);

            goal = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<StoryObjectiveUI>("Assets/Prefabs/UI/StoryObjectivePanel.prefab"));
            goal.Configure(controller, -1);
            goal.Show();
            int Count(string part) => goal.GetComponentsInChildren<RectTransform>().Count(r => r.name == part);
            yield return null;
            Assert.AreEqual(3, Count("Enemy"), "every enemy of this battle, the fallen one too");
            Assert.AreEqual(2, Count("Cross"), "one crossed out (two bars)");
            Assert.IsFalse(goal.Panel.gameObject.activeSelf, "the box with the rules stays out of the way");

            session.units.RemoveAt(1);
            session.teams[1].unitIds.Remove(3);
            Coroutine band = goal.StartCoroutine(goal.Announce());
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(3, Count("Enemy"));
            Assert.AreEqual(4, Count("Cross"));
            Assert.AreEqual(1, Count("GoalBand"));
            yield return band;
            yield return null;
            Assert.AreEqual(0, Count("GoalBand"), "gone by itself");

            TutorialContext.IsActive = true;
            yield return null;
            yield return null;
            Assert.IsTrue(goal.Panel.gameObject.activeSelf, "a guided tutorial points at the box");
            Assert.AreEqual(0, Count("Enemy"));
        }
        finally
        {
            TutorialContext.Reset();
            if (goal != null) Object.Destroy(goal.gameObject);
            Object.Destroy(go);
            Object.Destroy(nmGo);
        }
    }

    [UnityTest]
    public IEnumerator FN18_ClientMatchSession_PauseGhostFiltering_ExcludesGhostsFromReadyQueueAndCounts()
    {
        var nmGo = new GameObject("TestPlayModeNetworkManager");
        var nm = nmGo.AddComponent<Unity.Netcode.NetworkManager>();
        var go = new GameObject("TestClientMatchSessionGhostFilter");
        try
        {
            var session = go.AddComponent<ClientMatchSession>();
            yield return null;

            ulong localClientId = Unity.Netcode.NetworkManager.Singleton != null
                ? Unity.Netcode.NetworkManager.Singleton.LocalClientId
                : 0UL;

            var warrior = new UnitData { Id = 1, UId = 3, CurrentHP = 3, MaxHP = 3, CurrentStep = 9, CurrentCell = new Vector3Int(-2, 0, 0) };
            var ghost = new UnitData { Id = 2, UId = UnitData.GhostUId, CurrentHP = 1, MaxHP = 1, CurrentStep = 0, CurrentCell = new Vector3Int(-999, -999, 0) };
            var dummy = new UnitData { Id = 3, UId = 99, CurrentHP = 1, MaxHP = 1, CurrentStep = 9999, CurrentCell = new Vector3Int(1, 0, 0) };

            session.units = new System.Collections.Generic.List<UnitData> { warrior, ghost, dummy };
            session.teams = new System.Collections.Generic.List<TeamData>
            {
                new TeamData { teamId = 0, clientId = localClientId, unitIds = new System.Collections.Generic.List<int> { 1, 2 } },
                new TeamData { teamId = 1, clientId = localClientId + 1UL, unitIds = new System.Collections.Generic.List<int> { 3 } }
            };

            // Simulate Instant 0 server decision packet where ONLY Pause Ghost (Id=2) is ready for Team 0
            var applyDecision = typeof(ClientMatchSession).GetMethod("ApplyDecisionRequest", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(applyDecision);
            applyDecision.Invoke(session, new object[]
            {
                new DecisionRequestData
                {
                    DecisionTeam = 0,
                    ReadyUnitIds = new[] { 2 }
                }
            });
            yield return null;

            Assert.AreEqual(0, session.ownedReadyUnitIds.Count, "Pause Ghost must NEVER appear in client ownedReadyUnitIds Ready Queue.");
            Assert.IsTrue(session.HasReadyGhostForMyTeam(), "ClientMatchSession must recognize an active Pause Ghost pause for my team.");
            Assert.AreEqual(1, session.CountRealUnits(session.teams[0]), "CountRealUnits must exclude Pause Ghosts.");
            Assert.AreEqual(1, session.CountRealUnits(session.teams[1]), "CountRealUnits must count real Straw Dummies.");
            Assert.IsFalse(session.GetAllUnitIds().Contains(2), "GetAllUnitIds must exclude Pause Ghosts.");
        }
        finally
        {
            Object.Destroy(go);
            Object.Destroy(nmGo);
        }
    }


    [UnityTest]
    public IEnumerator FN19_LoadingScreen_FadesOutAsOnePicture()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            Assert.Ignore("Needs a graphics card");
        _canvasGo = new GameObject("Canvas", typeof(Canvas));
        _canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var screen = Object.Instantiate(Resources.Load<LoadingScreen>("UI/LoadingScreen"), _canvasGo.transform);
        screen.Show("Loading");
        yield return null;

        typeof(LoadingScreen).GetField("_since", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, -100f); // it was up long enough
        screen.Hide();
        yield return null;
        yield return null;

        Assert.IsFalse(screen.IsVisible);
        Graphic[] shown = screen.GetComponentsInChildren<Graphic>();
        Assert.AreEqual(1, shown.Length, "only one flat picture may fade, layers fade unevenly");
        Assert.IsInstanceOf<RawImage>(shown[0]);

        screen.Show("Loading"); // a new loading during the fade brings everything back
        Assert.IsTrue(screen.IsVisible);
        Assert.Greater(screen.GetComponentsInChildren<Graphic>().Length, 3);
    }

    [UnityTest]
    public IEnumerator FN18_RewardMoment_OpensAndCountsByItself_ThenCleansUp()
    {
        RewardMoment.Big("Season reward", 1500, 3200);
        var moment = Object.FindAnyObjectByType<RewardMoment>();
        yield return new WaitForSecondsRealtime(2.2f);
        var texts = moment.GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text).ToArray();
        CollectionAssert.Contains(texts, "+1,500 gems", "nobody has to click the chest");
        CollectionAssert.Contains(texts, "1,700", "the counter still shows the gems from before");

        float limit = Time.realtimeSinceStartup + 6f;
        bool counted = false;
        while (moment != null && Time.realtimeSinceStartup < limit)
        {
            counted |= moment.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text == "3,200");
            yield return null;
        }
        Assert.IsTrue(counted, "the counter ends at the new balance");
        Assert.IsTrue(moment == null, "nothing may stay on the screen");
    }

    [UnityTest]
    public IEnumerator FN18_RewardMoment_QuickOneStartsAtThePressedButton()
    {
        _canvasGo = new GameObject("Screen", typeof(Canvas));
        _canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var button = new GameObject("Claim", typeof(RectTransform)).GetComponent<RectTransform>();
        button.SetParent(_canvasGo.transform, false);
        button.position = new Vector3(Screen.width * 0.7f, Screen.height * 0.3f);

        RewardMoment.Quick(button, "+150 Gems", null, 150, 3200);
        var moment = Object.FindAnyObjectByType<RewardMoment>();
        yield return null;
        yield return null;
        var note = (RectTransform)moment.transform.Find("Note");
        Assert.AreEqual(button.position.x, note.position.x, Screen.width * 0.02f);
        Assert.AreEqual(button.position.y, note.position.y, Screen.height * 0.2f, "the text sits just above the button");
        Object.Destroy(moment.gameObject);
    }

    [UnityTest]
    public IEnumerator FN18_RewardMoment_CutShort_StillUpdatesTheMenuCounter()
    {
        int told = 0;
        RewardMoment.Big("Season reward", 150, 3200, counted: () => told++);
        var moment = Object.FindAnyObjectByType<RewardMoment>();
        yield return null;
        Assert.AreEqual(0, told, "not before the gems have landed");
        Object.Destroy(moment.gameObject);
        yield return null;
        Assert.AreEqual(1, told);
    }

    [UnityTest]
    public IEnumerator FN18_RewardMoment_ClickSkipsToTheResult()
    {
        RewardMoment.Big("Season reward", 150, 3200);
        var moment = Object.FindAnyObjectByType<RewardMoment>();
        yield return null;
        moment.OnPointerDown(null);
        yield return null;
        yield return null;
        yield return null;
        Assert.IsTrue(moment.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text == "+150 gems"));
        Object.Destroy(moment.gameObject);
    }
}
