using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Wires up the tutorial / hybrid / challenge overlay for any Story PvE battle scene.
/// Loads 5_ClientMatch additively, binds TutorialTarget IDs, drives PlotSequencer,
/// and handles Server Victory / Defeat / Retry outcomes cleanly.
/// </summary>
public class BattleTutorialStarter : MonoBehaviour
{
    [SerializeField] private ClientController controller;
    [SerializeField] private PlotSequencer sequencer;
    [UnityEngine.Serialization.FormerlySerializedAs("trigger")]
    [SerializeField] private TutorialTrigger tutorialTrigger;
    [SerializeField] private string additiveBattleSceneName = "5_ClientMatch";

    [Tooltip("List of plots and their trigger conditions. Leave empty for pure Challenge stages.")]
    [SerializeField] private List<PlotSequencer.PlotEntry> plots;

    [SerializeField] private BackendConfig backendConfig;

    [Header("Outcome UI")]
    [Tooltip("Prefab UI Canvas for the Victory overlay (Assets/Prefabs/UI/StoryWinOverlay.prefab).")]
    [SerializeField] private StoryWinOverlayUI winOverlayPrefab;
    [Tooltip("Prefab UI Canvas for the Defeat overlay (Assets/Prefabs/UI/StoryDefeatOverlay.prefab).")]
    [SerializeField] private StoryDefeatOverlayUI defeatOverlayPrefab;
    [Tooltip("Prefab UI Canvas for the live in-battle Objective panel (Assets/Prefabs/UI/StoryObjectivePanel.prefab).")]
    [SerializeField] private StoryObjectiveUI objectivePanelPrefab;
    [Tooltip("Optional custom stage clear condition summary shown on StoryWinOverlay / StoryDefeatOverlay. Leave empty to auto-generate.")]
    [SerializeField] private string stageClearConditionText;
    [Tooltip("Max ally deaths allowed on this stage (-1 = no special cap, 1 = C3_S2, 2 = C4_S1). Leave -99 to auto-detect.")]
    [SerializeField] private int maxAllyDeathsAllowed = -99;

    private bool _tutorialStarted = false;
    private bool _outcomeHandled = false;
    private bool _winOverlayShown = false;
    private bool _isTransitioning = false;
    private bool _serverConfirmedScriptedVictory = false;
    private int _serverVictoryInstants = -1;
    private int _serverVictoryUnitsLost = 0;

    private int _chapterId = -1;
    private int _sceneId = -1;
    private bool _hasPlotSteps = false;
    private bool _usesServerVictoryOutcome = false;

    private GameObject _resultOverlayRoot;
    private GameObject _winOverlayRoot;
    private GameObject _demoSkipCanvasRoot;
    private Button _demoSkipButton;
    private StoryObjectiveUI _objectiveUI;
    private TutorialReplayUIController _replayUI;
    private readonly List<(CanvasGroup group, float originalAlpha)> _dimmedSecondaryHud = new List<(CanvasGroup, float)>();

    void Start()
    {
        TutorialContext.Reset();
        _hasPlotSteps = HasAnyPlotNodes();
        _usesServerVictoryOutcome = !_hasPlotSteps || HasReleaseToFreePlayNode() || !HasCompleteAndExitNode();

        // Only mark TutorialContext.IsActive when scripted tutorial nodes are present;
        // pure Challenge stages enter free play immediately.
        TutorialContext.IsActive = _hasPlotSteps;
        TutorialContext.IsFreePlayBattle = !_hasPlotSteps;

        if (sequencer == null)
            sequencer = GetComponent<PlotSequencer>() ?? FindAnyObjectByType<PlotSequencer>();
        if (tutorialTrigger == null)
            tutorialTrigger = GetComponent<TutorialTrigger>() ?? FindAnyObjectByType<TutorialTrigger>();

        if (sequencer != null)
            sequencer.SetAllowSkip(false);

        _replayUI = GetComponent<TutorialReplayUIController>() ?? FindAnyObjectByType<TutorialReplayUIController>();
        if (_replayUI == null)
            _replayUI = gameObject.AddComponent<TutorialReplayUIController>();
        _replayUI.ConfigureDependencies(backendConfig, sequencer);
        _replayUI.PrepareUI(deferUntilReady: true);

        StartCoroutine(InitBattleOverlayRoutine());
    }

    void OnDisable()
    {
        RestoreSecondaryHudAlpha();
    }

    void OnDestroy()
    {
        RestoreSecondaryHudAlpha();
        if (controller != null)
        {
            controller.OnMatchReady -= StartTutorial;
            controller.OnStoryMatchEndedEvent -= HandleStoryMatchEnded;
        }
        PlotDirector.Clear();
        TutorialContext.Reset();
        if (_resultOverlayRoot != null)
            Destroy(_resultOverlayRoot);
        if (_winOverlayRoot != null)
            Destroy(_winOverlayRoot);
        if (_demoSkipCanvasRoot != null)
            Destroy(_demoSkipCanvasRoot);
        if (_objectiveUI != null)
            Destroy(_objectiveUI.gameObject);
    }

    private bool HasAnyPlotNodes()
    {
        if (plots == null || plots.Count == 0) return false;
        for (int i = 0; i < plots.Count; i++)
        {
            if (plots[i]?.plot?.nodes != null && plots[i].plot.nodes.Count > 0)
                return true;
        }
        return false;
    }

    private bool HasReleaseToFreePlayNode()
    {
        if (plots == null) return false;
        for (int i = 0; i < plots.Count; i++)
        {
            var nodes = plots[i]?.plot?.nodes;
            if (nodes == null) continue;
            for (int n = 0; n < nodes.Count; n++)
            {
                if (nodes[n].type == PlotNodeType.ReleaseToFreePlay)
                    return true;
            }
        }
        return false;
    }

    private bool HasCompleteAndExitNode()
    {
        if (plots == null) return false;
        for (int i = 0; i < plots.Count; i++)
        {
            var nodes = plots[i]?.plot?.nodes;
            if (nodes == null) continue;
            for (int n = 0; n < nodes.Count; n++)
            {
                if (nodes[n].type == PlotNodeType.CompleteAndExit)
                    return true;
            }
        }
        return false;
    }

    private IEnumerator InitBattleOverlayRoutine()
    {
        if (controller == null)
            controller = FindAnyObjectByType<ClientController>();

        // Load the shared battle scene additively if not already in scene
        if (controller == null && !string.IsNullOrEmpty(additiveBattleSceneName))
        {
            var existingBattleScene = SceneManager.GetSceneByName(additiveBattleSceneName);
            if (!existingBattleScene.isLoaded)
            {
                Debug.Log($"[BattleTutorialStarter] Loading shared battle scene '{additiveBattleSceneName}' additively...");
                yield return SceneManager.LoadSceneAsync(additiveBattleSceneName, LoadSceneMode.Additive);
            }

            yield return null;
            controller = FindAnyObjectByType<ClientController>();
        }

        SceneTransitionOverlay.Hide();

        if (controller == null)
        {
            Debug.LogError("[BattleTutorialStarter] ClientController could not be found even after additive load!");
            yield break;
        }

        controller.OnStoryMatchEndedEvent -= HandleStoryMatchEnded;
        controller.OnStoryMatchEndedEvent += HandleStoryMatchEnded;

        ClientScene scene = controller.Scene != null ? controller.Scene : FindAnyObjectByType<ClientScene>();
        WireBattleReferences(scene);

        if (controller.IsMatchReady)
            StartTutorial();
        else
        {
            controller.OnMatchReady += StartTutorial;
            yield return PlayPrepLines();
        }
    }

    // Reinhardt explains the setup before the match runs; not again after a Retry
    private IEnumerator PlayPrepLines()
    {
        PlotConfig lines = plots?.Find(p => p.startTrigger == PlotEventIds.PrepShown)?.plot;
        FormationPrepManager prep = controller.Prep;
        if (lines == null || prep == null || sequencer == null) yield break;
        yield return new WaitUntil(() => prep.IsShown || controller.IsMatchReady);
        if (!prep.IsShown || prep.IsRetry) yield break;
        EnsureTarget(prep.CountBox, "UnitCount", null, null);
        EnsureTarget(prep.ConfirmBox, "PrepConfirm", null, null);
        EnsureTarget(prep.UnitList, "UnitList", null, null);
        yield return sequencer.PlayOutsideMatch(lines);
    }

    private void WireBattleReferences(ClientScene scene)
    {
        if (scene == null)
        {
            Debug.LogWarning("[BattleTutorialStarter] ClientScene not found when wiring battle references.");
            return;
        }

        if (sequencer != null)
            sequencer.BindBattleReferences(scene.cam, scene.clientInteractionSystem, scene.input);

        if (tutorialTrigger != null)
            tutorialTrigger.BindBattleReferences(scene.session, scene.clientInteractionSystem);

        BindBattleTutorialTargets(scene);
    }

    private void BindBattleTutorialTargets(ClientScene scene)
    {
        string sceneName = SceneManager.GetActiveScene().name;
        string scenePrefix = sceneName.Replace("_", "");

        int plotCh = ResolveChapterId();
        int plotSc = ResolveSceneId();
        string plotPrefix = (plotCh >= 0 && plotSc >= 0) ? $"C{plotCh}S{plotSc}" : null;

        var vc = scene.visualController;
        if (vc != null)
        {
            if (vc.ConfirmButtonCanvasGroup != null)
                EnsureTarget(vc.ConfirmButtonCanvasGroup.gameObject, "ConfirmButton", scenePrefix, plotPrefix);
            if (vc.myInstantStatus != null)
                EnsureTarget(vc.myInstantStatus.gameObject, "YourEye", scenePrefix, plotPrefix);
            if (vc.enemyInstantStatus != null)
                EnsureTarget(vc.enemyInstantStatus.gameObject, "EnemyEye", scenePrefix, plotPrefix);
            if (vc.cancelButtonLayer != null)
                EnsureTarget(vc.cancelButtonLayer, "CancelButton", scenePrefix, plotPrefix);
            if (vc.waitButtonLayer != null)
                EnsureTarget(vc.waitButtonLayer, "WaitButton", scenePrefix, plotPrefix);
            if (vc.TurnClock != null) // the instant counter
            {
                EnsureTarget(vc.TurnClock.gameObject, "1", scenePrefix, plotPrefix);
                EnsureTarget(vc.TurnClock.gameObject, "TurnClock", scenePrefix, plotPrefix);
            }

            if (vc.UnitInfo != null)
                EnsureTarget(vc.UnitInfo.gameObject, "CharStat", scenePrefix, plotPrefix);

            if (vc.OwnedReadyUnitCanvasGroups != null)
            {
                for (int i = 0; i < vc.OwnedReadyUnitCanvasGroups.Length; i++)
                {
                    if (vc.OwnedReadyUnitCanvasGroups[i] != null)
                        EnsureTarget(vc.OwnedReadyUnitCanvasGroups[i].gameObject, $"Unit{i + 1}", scenePrefix, plotPrefix);
                }
                if (vc.OwnedReadyUnitCanvasGroups.Length > 0 &&
                    vc.OwnedReadyUnitCanvasGroups[0] != null &&
                    vc.OwnedReadyUnitCanvasGroups[0].transform.parent != null)
                {
                    EnsureTarget(vc.OwnedReadyUnitCanvasGroups[0].transform.parent.gameObject, "OwnedReadyBar", scenePrefix, plotPrefix);
                }
            }

            if (vc.EnemyReadyUnitCanvasGroups != null &&
                vc.EnemyReadyUnitCanvasGroups.Length > 0 &&
                vc.EnemyReadyUnitCanvasGroups[0] != null &&
                vc.EnemyReadyUnitCanvasGroups[0].transform.parent != null)
            {
                EnsureTarget(vc.EnemyReadyUnitCanvasGroups[0].transform.parent.gameObject, "3", scenePrefix, plotPrefix);
            }

            if (TutorialTargetRegistry.Get("X") == null)
            {
                var logButton = GameObject.Find("BattleLogButton");
                if (logButton != null)
                    EnsureTarget(logButton, "X", scenePrefix, plotPrefix);
            }

            if (vc.ActionMenuUI != null)
            {
                var skillPanel = vc.ActionMenuUI.transform.Find("SkillPanel");
                if (skillPanel != null)
                    EnsureTarget(skillPanel.gameObject, "Skills", scenePrefix, plotPrefix);
            }
        }

        if (scene.InspectCard != null)
        {
            EnsureTarget(scene.InspectCard.gameObject, "InspectPanel", scenePrefix, plotPrefix);
            EnsureTarget(scene.InspectCard.Kind.gameObject, "STYPE", scenePrefix, plotPrefix);
            EnsureTarget(scene.InspectCard.Limit.gameObject, "CardLimit", scenePrefix, plotPrefix);
            EnsureTarget(scene.InspectCard.CloseButton.gameObject, "CardClose", scenePrefix, plotPrefix);
        }
        if (scene.mainWeaponSkillSlot != null)
        {
            EnsureTarget(scene.mainWeaponSkillSlot.gameObject, "WSKILL", scenePrefix, plotPrefix);
            if (scene.mainWeaponSkillSlot.transform.parent != null &&
                scene.mainWeaponSkillSlot.transform.parent.parent != null)
            {
                EnsureTarget(scene.mainWeaponSkillSlot.transform.parent.parent.gameObject, "Skills", scenePrefix, plotPrefix);
            }
        }
        if (scene.classSkillSlot != null)
            EnsureTarget(scene.classSkillSlot.gameObject, "CSKILL", scenePrefix, plotPrefix);
        if (scene.trinketSkillSlot != null)
            EnsureTarget(scene.trinketSkillSlot.gameObject, "TSKILL", scenePrefix, plotPrefix);
        if (scene.uniquePassiveSlot != null)
            EnsureTarget(scene.uniquePassiveSlot.gameObject, "PSKILL", scenePrefix, plotPrefix);

        if (sequencer != null && sequencer.TextBoxPanel != null)
            EnsureTarget(sequencer.TextBoxPanel, "END", scenePrefix, plotPrefix);
    }

    private static void EnsureTarget(GameObject go, string canonicalId, string scenePrefix, string plotPrefix)
    {
        if (go == null || string.IsNullOrEmpty(canonicalId)) return;
        var target = go.GetComponent<TutorialTarget>();
        if (target == null)
            target = go.AddComponent<TutorialTarget>();

        string prefixedScene = !string.IsNullOrEmpty(scenePrefix) ? $"{scenePrefix}_{canonicalId}" : null;
        string prefixedPlot = !string.IsNullOrEmpty(plotPrefix) ? $"{plotPrefix}_{canonicalId}" : null;

        target.Configure(
            canonicalId,
            prefixedScene,
            prefixedPlot,
            $"C0S1_{canonicalId}",
            $"C0S2_{canonicalId}",
            $"C0S3_{canonicalId}");
    }

    void StartTutorial()
    {
        if (_tutorialStarted) return;
        _tutorialStarted = true;

        _chapterId = ResolveChapterId();
        _sceneId = ResolveSceneId();

        Debug.Log($"[BattleTutorialStarter] Match ready (ch={_chapterId}, sc={_sceneId}, hasPlots={_hasPlotSteps}, serverOutcome={_usesServerVictoryOutcome}).");

        if (_hasPlotSteps && sequencer != null)
            sequencer.SetBlockerOnly(true);

        bool waitForReset = false;
        int tokenBeforeReset = controller?.session != null ? controller.session.CurrentToken : -1;

        if (_sceneId >= 1 && controller != null && controller.bridge != null)
        {
            waitForReset = IsClientSnapshotDirtyForScene(_chapterId, _sceneId);
            if (waitForReset)
            {
                // Only force a board reset on the server when the current snapshot is actually dirty
                // (e.g. seamless overlay swap on an existing server). On a freshly spawned server (such as C4_S1),
                // skipping redundant AdvanceTutorialPhaseServerRpc prevents a second snapshot reload / loading flash.
                controller.bridge.AdvanceTutorialPhaseServerRpc(_sceneId, true);
            }
        }

        StartCoroutine(WaitForCountingInstantThenStart(waitForReset, tokenBeforeReset, _chapterId, _sceneId));
    }

    private int ResolveChapterId()
    {
        if (plots != null && plots.Count > 0 && plots[0].plot != null)
            return plots[0].plot.chapterId;

        string sceneName = SceneManager.GetActiveScene().name;
        int sIdx = sceneName.IndexOf("_S", System.StringComparison.OrdinalIgnoreCase);
        if (sceneName.StartsWith("C", System.StringComparison.OrdinalIgnoreCase) && sIdx > 1 &&
            int.TryParse(sceneName.Substring(1, sIdx - 1), out int parsedCh))
        {
            return parsedCh;
        }

        return PlayerSession.SelectedStoryChapterId;
    }

    private int ResolveSceneId()
    {
        if (plots != null && plots.Count > 0 && plots[0].plot != null && plots[0].plot.sceneId > 0)
            return plots[0].plot.sceneId;

        string sceneName = SceneManager.GetActiveScene().name;
        int sIdx = sceneName.IndexOf("_S", System.StringComparison.OrdinalIgnoreCase);
        if (sIdx >= 0 && int.TryParse(sceneName.Substring(sIdx + 2), out int parsed))
            return parsed;

        return PlayerSession.SelectedStorySceneId;
    }

    private bool IsClientSnapshotDirtyForScene(int chapterId, int sceneId)
    {
        var sess = controller?.session;
        if (sess == null) return false;

        if (sess.Timeline.currentInstant > 0) return true;

        if (sess.units != null && sess.MapAsset != null && sess.teams != null)
        {
            for (int t = 0; t < sess.teams.Count; t++)
            {
                var team = sess.teams[t];
                if (team?.unitIds == null) continue;
                int realSpawnIndex = 0;
                // More start tiles than units: the player chose, so any of them is right
                Vector2Int[] tiles = sess.MapAsset.teamSpawns[team.teamId].positions;
                bool chosen = tiles.Length > sess.CountRealUnits(team);
                for (int i = 0; i < team.unitIds.Count; i++)
                {
                    var unit = sess.GetUnitDataById(team.unitIds[i]);
                    if (unit == null || unit.IsGhost) continue;
                    if (chosen && System.Array.Exists(tiles, t => t.x == unit.CurrentCell.x && t.y == unit.CurrentCell.y)) continue;
                    Vector2Int spawnPt = sess.MapAsset.GetSpawn(team.teamId, realSpawnIndex++);
                    if (unit.CurrentCell.x != spawnPt.x || unit.CurrentCell.y != spawnPt.y)
                        return true;
                }
            }
        }

        return false;
    }

    private IEnumerator WaitForCountingInstantThenStart(bool waitForReset, int tokenBeforeReset, int chapterId, int sceneId)
    {
        if (waitForReset)
        {
            Debug.Log($"[BattleTutorialStarter] Waiting for server phase reset snapshot (token > {tokenBeforeReset})...");
            UISceneTransition.Cover();

            yield return new WaitUntil(() =>
                controller != null &&
                controller.session != null &&
                controller.session.CurrentToken > tokenBeforeReset &&
                controller.session.SyncState == SyncStateValue.Idle);

            UISceneTransition.Drop();
        }

        yield return new WaitUntil(() =>
            controller != null &&
            controller.session != null &&
            controller.session.SyncState == SyncStateValue.Idle &&
            controller.session.Timeline.isPaused &&
            controller.session.IsMyTurn() &&
            ((controller.session.ownedReadyUnitIds != null && controller.session.ownedReadyUnitIds.Count > 0) ||
             controller.session.HasReadyGhostForMyTeam()) &&
            controller.Scene != null &&
            controller.Scene.spawnedUnits != null &&
            controller.Scene.spawnedUnits.Count > 0);

        BindDynamicUnitTargets(controller != null ? controller.Scene : null);

        if (_replayUI != null)
            _replayUI.NotifySceneReady();

        EnsureObjectivePanelShown();
        if (_hasPlotSteps)
            ApplyC0S1ProgressiveHudDimming(chapterId, sceneId);
        CreateDemoSkipButtonIfEligible(chapterId, sceneId);
        if (_objectiveUI != null)
        {
            TutorialContext.IsActive = true; // the board takes no clicks yet
            TutorialContext.IsFreePlayBattle = false;
            yield return _objectiveUI.Announce();
        }

        if (!_hasPlotSteps || sequencer == null)
        {
            Debug.Log("[BattleTutorialStarter] Challenge mode (no blocking plots) — entering free tactical combat.");
            TutorialContext.ReleaseToFreePlay();
            controller?.Scene?.clientInteractionSystem?.ForceNoneState();
            yield break;
        }

        Debug.Log($"[BattleTutorialStarter] Starting event-driven plot sequencer at Instant {controller.session.Timeline.currentInstant}.");

        foreach (var entry in plots)
        {
            if (entry.startTrigger == PlotEventIds.PlayerTurn ||
                entry.startTrigger == PlotEventIds.MatchInitAtInstant0 ||
                entry.startTrigger == PlotEventIds.InstantPaused)
                entry.startTrigger = string.Empty;
        }

        sequencer.StartPlotWithTriggers(
            plots,
            onComplete: () =>
            {
                if (_outcomeHandled) return;
                _outcomeHandled = true;
                TutorialContext.HasBattleEnded = true;
                _objectiveUI?.MarkTutorialCompleted();
                RestoreSecondaryHudAlpha();
                HideDemoSkipButton();
                Debug.Log("[BattleTutorialStarter] Scripted tutorial plot complete - notifying server and presenting Story Win Overlay.");
                int curInstant = _serverVictoryInstants >= 0
                    ? _serverVictoryInstants
                    : (controller != null && controller.session != null ? controller.session.Timeline.currentInstant : 0);
                StartCoroutine(NotifyServerTutorialCompleteAndShowWin(curInstant, _serverVictoryUnitsLost));
            },
            onReleasedToFreePlay: () =>
            {
                Debug.Log("[BattleTutorialStarter] Plot released to free tactical combat — awaiting Server match result.");
            });
    }

    private IEnumerator NotifyServerTutorialCompleteAndShowWin(int curInstant, int unitsLost = 0)
    {
        // Guard: if server already confirmed real-kill victory (e.g. the enemy died 3 -> 0 HP),
        // skip redundant CompleteTutorialStageServerRpc and proceed directly to single Victory overlay.
        if (!_serverConfirmedScriptedVictory &&
            controller != null && controller.bridge != null &&
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            Debug.Log("[BattleTutorialStarter] Sending CompleteTutorialStageServerRpc to headless server.");
            controller.bridge.CompleteTutorialStageServerRpc();

            float waitStart = Time.realtimeSinceStartup;
            while (!_serverConfirmedScriptedVictory &&
                   Time.realtimeSinceStartup - waitStart < 1.5f &&
                   NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                yield return null;
            }
        }

        ShowWinOverlay(BuildVictorySubtitle(isScriptedTutorial: true), curInstant, unitsLost);
    }

    // -------------------------------------------------------
    // Skip button (Chapter 0 battles)
    // -------------------------------------------------------

    private void CreateDemoSkipButtonIfEligible(int chapterId, int sceneId)
    {
        // In Story Replay mode (Ch.0-Ch.4), TutorialReplayUIController already renders its own ReplayBar Skip button.
        // Never spawn a second Skip button during Replay, and never spawn outside Chapter 0.
        if (PlayerSession.IsStoryReplay)
        {
            HideDemoSkipButton();
            return;
        }

        if ((chapterId >= 0 ? chapterId : ResolveChapterId()) != 0)
            return;

        if (_demoSkipCanvasRoot != null)
        {
            _demoSkipCanvasRoot.SetActive(true);
            return;
        }

        var canvasGo = new GameObject("DemoTutorialSkipCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Above PlotSequencer blocker/dialog (1000..1006), below ReplayBar (1020) and StoryWinOverlay (5000).
        canvas.sortingOrder = 1015;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Place cleanly below StoryObjectivePanel (-16, -278, height ~100) so it never overlaps the objective box.
        Button btn = CloneExistingSkipButtonVisual(canvasGo.transform, "Skip Scene", new Vector2(-16f, -396f), new Vector2(156f, 44f));
        if (btn == null)
        {
            var btnGo = new GameObject("DemoSkipButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(canvasGo.transform, false);
            var btnRt = btnGo.GetComponent<RectTransform>();
            btnRt.anchorMin = new Vector2(1f, 1f);
            btnRt.anchorMax = new Vector2(1f, 1f);
            btnRt.pivot = new Vector2(1f, 1f);
            btnRt.anchoredPosition = new Vector2(-16f, -396f);
            btnRt.sizeDelta = new Vector2(156f, 44f);

            var btnImg = btnGo.GetComponent<Image>();
            btnImg.color = new Color(0.10f, 0.09f, 0.15f, 0.94f);

            var outline = btnGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.83f, 0.69f, 0.22f, 0.92f);
            outline.effectDistance = new Vector2(2f, -2f);

            btn = btnGo.GetComponent<Button>();

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(btnGo.transform, false);
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;

            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            tmp.text = "Skip Scene";
            tmp.fontSize = 20f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
        }

        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(OnDemoSkipClicked);

        _demoSkipButton = btn;
        _demoSkipCanvasRoot = canvasGo;
    }

    private Button CloneExistingSkipButtonVisual(Transform parent, string labelText, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        if (_replayUI == null)
            return null;

        var prefabField = typeof(TutorialReplayUIController).GetField(
            "replayBarPrefab",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var sourcePrefab = prefabField?.GetValue(_replayUI) as StoryReplayBarUI;
        if (sourcePrefab == null)
            return null;

        Transform skipTemplate = sourcePrefab.transform.Find("ReplayBarContainer/SkipSceneButton");
        if (skipTemplate == null)
            return null;

        GameObject clonedGo = Instantiate(skipTemplate.gameObject, parent, false);
        clonedGo.name = "DemoSkipButton";
        clonedGo.SetActive(true);

        var layoutEl = clonedGo.GetComponent<LayoutElement>();
        if (layoutEl != null)
            Destroy(layoutEl);

        var rt = clonedGo.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = sizeDelta;
        }

        var tmp = clonedGo.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
        {
            tmp.text = labelText;
            tmp.raycastTarget = false;
        }

        var clonedBtn = clonedGo.GetComponent<Button>();
        if (clonedBtn != null)
            clonedBtn.interactable = true;

        return clonedBtn;
    }

    private void HideDemoSkipButton()
    {
        if (_demoSkipCanvasRoot != null)
            _demoSkipCanvasRoot.SetActive(false);
    }

    private void OnDemoSkipClicked()
    {
        if (_outcomeHandled || _isTransitioning)
            return;

        if (_demoSkipButton != null)
            _demoSkipButton.interactable = false;

        _outcomeHandled = true;
        _isTransitioning = true;
        TutorialContext.HasBattleEnded = true;

        RestoreSecondaryHudAlpha();
        HideDemoSkipButton();
        if (_replayUI != null)
            _replayUI.Hide();
        if (_objectiveUI != null)
            _objectiveUI.Hide();
        if (sequencer != null)
            sequencer.StopAllCoroutines();

        StopBattleVisualsAndShowTransitionCurtain("Skipping stage...");
        StartCoroutine(DemoSkipAndAdvanceRoutine());
    }

    private IEnumerator DemoSkipAndAdvanceRoutine()
    {
        if (controller != null && controller.bridge != null &&
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            Debug.Log("[BattleTutorialStarter] Demo Skip clicked — sending CompleteTutorialStageServerRpc.");
            controller.bridge.CompleteTutorialStageServerRpc();

            float waitStart = Time.realtimeSinceStartup;
            while (!_serverConfirmedScriptedVictory &&
                   Time.realtimeSinceStartup - waitStart < 1.0f &&
                   NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                yield return null;
            }
        }

        yield return StartCoroutine(AdvanceAfterVictoryRoutine());
    }

    // -------------------------------------------------------
    // Server Win / Loss Outcome & Unexpected Disconnect Handling
    // -------------------------------------------------------

    private void HandleStoryMatchEnded(bool playerWon, string failReason, int instantsUsed, int unitsLost)
    {
        if (playerWon)
        {
            _serverConfirmedScriptedVictory = true;
            _serverVictoryInstants = instantsUsed;
            _serverVictoryUnitsLost = unitsLost;
        }

        if (_outcomeHandled) return;

        // Safeguard 1: If still running a guided PlotSequencer flow (not yet released to Free Play)
        // and the player won (e.g. a real kill 3 -> 0 HP), mark objective complete and let
        // PlotSequencer finish its final CompleteAndExit dialogue node so Victory opens ONCE ONLY.
        if (playerWon && TutorialContext.IsActive && !TutorialContext.IsFreePlayBattle && HasCompleteAndExitNode())
        {
            _serverConfirmedScriptedVictory = true;
            TutorialContext.HasBattleEnded = true;
            _objectiveUI?.MarkTutorialCompleted();
            Debug.Log("[BattleTutorialStarter] Server confirmed scripted tutorial victory — letting PlotSequencer finish final CompleteAndExit node.");
            return;
        }

        _outcomeHandled = true;
        TutorialContext.HasBattleEnded = true;
        HideDemoSkipButton();
        if (_replayUI != null)
            _replayUI.Hide();

        if (sequencer != null)
        {
            sequencer.StopAllCoroutines();
            sequencer.SetBlockerOnly(false); // a line may still be open when time runs out
        }

        if (controller != null && controller.Scene != null && controller.Scene.clientInteractionSystem != null)
        {
            controller.Scene.clientInteractionSystem.StopDecisionSpam();
            controller.Scene.clientInteractionSystem.ForceNoneState();
        }

        StartCoroutine(WaitForVisualsAndPresentOutcome(playerWon, failReason, instantsUsed, unitsLost));
    }

    private IEnumerator WaitForVisualsAndPresentOutcome(bool playerWon, string failReason, int instantsUsed, int unitsLost)
    {
        // Let killing blow / death animations and resolve replay settle on the client before cutting away or showing overlay
        float settleStart = Time.realtimeSinceStartup;
        const float minSettleSeconds = 2.0f;
        const float maxWaitSeconds = 12.0f;

        while (Time.realtimeSinceStartup - settleStart < minSettleSeconds)
            yield return null;

        var sess = controller != null ? controller.session : null;
        while (sess != null &&
               (sess.SyncState != SyncStateValue.Idle || sess.IsSceneSyncing || controller.HasPendingSnapshots ||
                sess.Timeline.currentInstant < instantsUsed) && // the clock still has to run to the deadline
               Time.realtimeSinceStartup - settleStart < maxWaitSeconds)
        {
            yield return null;
        }
        if (_objectiveUI != null)
            _objectiveUI.Hide();

        if (playerWon)
        {
            Debug.Log($"[BattleTutorialStarter] Victory settled! (Instants={instantsUsed}, Lost={unitsLost})");
            ShowWinOverlay(BuildVictorySubtitle(isScriptedTutorial: false), instantsUsed, unitsLost);
        }
        else
        {
            Debug.Log($"[BattleTutorialStarter] Defeat settled: {failReason}");
            ShowDefeatOverlay(failReason, instantsUsed, unitsLost);
        }
    }

    /// <summary>
    /// Called by ClientMenuReturner if the dedicated server disconnects unexpectedly
    /// (for example if the player loses or times out before RPC arrives, or after scripted EndMatch).
    /// </summary>
    public void HandleUnexpectedDisconnect()
    {
        if (_outcomeHandled || _isTransitioning) return;

        // Never show DEFEAT overlay for disconnects that happen during initial connection retries before match starts
        if (controller == null || controller.IsConnecting || (!controller.IsMatchReady && !controller.InPrep))
        {
            Debug.Log("[BattleTutorialStarter] Ignoring disconnect before match is ready (initial connection retry).");
            return;
        }

        // If server already reported scripted victory and PlotSequencer is still showing the final CompleteAndExit text,
        // do nothing — the player's click on CompleteAndExit will perform HTTP CompleteAndAdvance.
        if (_serverConfirmedScriptedVictory && TutorialContext.IsActive && !TutorialContext.IsFreePlayBattle)
            return;

        var sess = controller != null ? controller.session : null;
        var ownedTeam = sess?.GetOwnedTeamData();
        var enemyTeam = sess?.GetEnemyTeamData();
        bool appearsWon = sess != null && sess.CountRealUnits(enemyTeam) == 0 && sess.CountRealUnits(ownedTeam) > 0;

        if (appearsWon)
        {
            HandleStoryMatchEnded(true, string.Empty, sess != null ? sess.Timeline.currentInstant : 0, 0);
        }
        else if (TutorialContext.IsFreePlayBattle || _usesServerVictoryOutcome || ResolveChapterId() > 0)
        {
            HandleStoryMatchEnded(false, "Connection to battle server ended.", sess != null ? sess.Timeline.currentInstant : 0, 0);
        }
    }

    private void StopBattleVisualsAndShowTransitionCurtain(string message = "Loading", bool intoBattle = false)
    {
        RestoreSecondaryHudAlpha();
        if (controller != null && controller.Scene != null)
        {
            controller.Scene.eyesCanvasUI?.StopAndHide();
            controller.Scene.visualController?.StopAllCoroutines();
            if (controller.Scene.clientInteractionSystem != null)
            {
                controller.Scene.clientInteractionSystem.StopDecisionSpam();
                controller.Scene.clientInteractionSystem.ForceLockedInputState();
            }
        }
        if (intoBattle) SceneTransitionOverlay.Show(message, 0.1f);
        else UISceneTransition.Cover(message); // turns into the full screen by itself when another battle follows
    }

    private void AdvanceAfterVictory()
    {
        if (_isTransitioning) return;
        _isTransitioning = true;
        StopBattleVisualsAndShowTransitionCurtain();
        StartCoroutine(AdvanceAfterVictoryRoutine());
    }

    private IEnumerator AdvanceAfterVictoryRoutine()
    {
        // If this match was settled by Server EndMatch (Hybrid/Challenge or final scripted victory),
        // tear down the dying client transport before transitioning so the next stage spawns/connects cleanly.
        if (_usesServerVictoryOutcome || TutorialContext.HasBattleEnded)
            yield return StartCoroutine(ShutdownNetworkIfListening());

        int ch = _chapterId >= 0 ? _chapterId : ResolveChapterId();
        int sc = _sceneId > 0 ? _sceneId : ResolveSceneId();

        yield return StartCoroutine(StoryClient.CompleteAndAdvance(
            backendConfig,
            this,
            nextProgress =>
            {
                TutorialContext.Reset();
                StoryClient.RouteToStoryScene(nextProgress, backendConfig, this);
            },
            () =>
            {
                Debug.LogError("[BattleTutorialStarter] Failed to advance story after victory.");
                TutorialContext.Reset();
                string fallback = Application.CanStreamedLevelBeLoaded("10_StoryProgress") ? "10_StoryProgress" : "3_MainMenu";
                SceneManager.LoadScene(fallback);
            },
            ch,
            sc));
    }

    // -------------------------------------------------------
    // Runtime Victory & Defeat / Retry / Exit Overlays
    // -------------------------------------------------------

    private void ShowWinOverlay(string subtitle, int instantsUsed, int unitsLost)
    {
        // Strict single-show guard (prevents double Victory popup when server kill + Plot CompleteAndExit converge)
        if (_winOverlayShown)
            return;
        _winOverlayShown = true;

        RestoreSecondaryHudAlpha();
        HideDemoSkipButton();
        if (_replayUI != null)
            _replayUI.Hide();
        if (_objectiveUI != null)
            _objectiveUI.Hide();

        if (controller != null && controller.Scene != null && controller.Scene.loadingScreen != null)
            controller.Scene.loadingScreen.Hide();

        if (controller != null && controller.Scene != null && controller.Scene.clientInteractionSystem != null)
        {
            controller.Scene.clientInteractionSystem.StopDecisionSpam();
            controller.Scene.clientInteractionSystem.ForceNoneState();
        }

        // Use the ornate VICTORY ribbon across all combat clears (C0_S1..C4_S1) so outcomes stay unambiguous
        bool isTrainingDrill = false;
        string customTitle = null;

        int maxInstants = ResolveMaxInstants();
        int maxDeaths = ResolveMaxAllyDeathsAllowed();
        string clearSummary = BuildClearConditionSummary(maxInstants, maxDeaths);

        if (_winOverlayRoot != null)
        {
            var existingUi = _winOverlayRoot.GetComponent<StoryWinOverlayUI>();
            if (existingUi != null)
                existingUi.Show(subtitle, instantsUsed, unitsLost, OnWinContinueClicked, clearSummary, maxInstants, maxDeaths, customTitle, isTrainingDrill);
            else
                _winOverlayRoot.SetActive(true);
            return;
        }

        if (winOverlayPrefab != null)
        {
            var instance = Instantiate(winOverlayPrefab);
            _winOverlayRoot = instance.gameObject;
            instance.Show(subtitle, instantsUsed, unitsLost, OnWinContinueClicked, clearSummary, maxInstants, maxDeaths, customTitle, isTrainingDrill);
            return;
        }

        Debug.LogWarning("[BattleTutorialStarter] winOverlayPrefab is not assigned — advancing directly.");
        AdvanceAfterVictory();
    }

    private void OnWinContinueClicked()
    {
        StopBattleVisualsAndShowTransitionCurtain();
        if (_winOverlayRoot != null)
            _winOverlayRoot.SetActive(false);
        AdvanceAfterVictory();
    }

    private void ShowDefeatOverlay(string failReason, int instantsUsed, int unitsLost)
    {
        if (_replayUI != null)
            _replayUI.Hide();
        if (_objectiveUI != null)
            _objectiveUI.Hide();

        if (controller != null && controller.Scene != null && controller.Scene.loadingScreen != null)
            controller.Scene.loadingScreen.Hide();

        int maxInstants = ResolveMaxInstants();
        int maxDeaths = ResolveMaxAllyDeathsAllowed();
        string clearSummary = BuildClearConditionSummary(maxInstants, maxDeaths);
        bool isTimeUp = StoryDefeatOverlayUI.ShouldShowTimeUpBanner(instantsUsed, maxInstants, unitsLost);
        string tip = Puzzle != null ? Puzzle.missTip : null;

        if (_resultOverlayRoot != null)
        {
            var existingUi = _resultOverlayRoot.GetComponent<StoryDefeatOverlayUI>();
            if (existingUi != null)
                existingUi.Show(failReason, instantsUsed, unitsLost, OnRetryClicked, OnExitToMapClicked, clearSummary, maxInstants, maxDeaths, isTimeUp, tip);
            else
                _resultOverlayRoot.SetActive(true);
            return;
        }

        if (defeatOverlayPrefab != null)
        {
            var instance = Instantiate(defeatOverlayPrefab);
            _resultOverlayRoot = instance.gameObject;
            instance.Show(failReason, instantsUsed, unitsLost, OnRetryClicked, OnExitToMapClicked, clearSummary, maxInstants, maxDeaths, isTimeUp, tip);
            return;
        }

        Debug.LogError("[BattleTutorialStarter] defeatOverlayPrefab is not assigned! Assign StoryDefeatOverlay.prefab in Inspector.");
    }

    private void BindDynamicUnitTargets(ClientScene scene)
    {
        if (scene == null || scene.session == null || scene.spawnedUnits == null)
            return;

        string sceneName = SceneManager.GetActiveScene().name;
        string scenePrefix = sceneName.Replace("_", "");
        int plotCh = ResolveChapterId();
        int plotSc = ResolveSceneId();
        string plotPrefix = (plotCh >= 0 && plotSc >= 0) ? $"C{plotCh}S{plotSc}" : null;

        int playerIdx = 0;
        int enemyIdx = 0;
        for (int i = 0; i < scene.spawnedUnits.Count; i++)
        {
            ClientUnit cu = scene.spawnedUnits[i];
            if (cu == null) continue;
            bool isMine = scene.session.IsMyUnit(cu.unitId);
            string sidePrefix = isMine ? $"PlayerUnit{playerIdx++}" : $"EnemyUnit{enemyIdx++}";

            if (cu.StepPlate != null)
                EnsureTarget(cu.StepPlate.gameObject, $"{sidePrefix}_StepPlate", scenePrefix, plotPrefix);
            if (cu.HpBarRect != null)
                EnsureTarget(cu.HpBarRect.gameObject, $"{sidePrefix}_HpBar", scenePrefix, plotPrefix);
        }
    }

    private void EnsureObjectivePanelShown()
    {
        int ch = _chapterId >= 0 ? _chapterId : ResolveChapterId();
        int sc = _sceneId > 0 ? _sceneId : ResolveSceneId();
        if (objectivePanelPrefab == null)
            return;

        if (ch < 0)
            return;

        if (_objectiveUI == null)
            _objectiveUI = Instantiate(objectivePanelPrefab);

        _objectiveUI.Configure(controller, ResolveMaxAllyDeathsAllowed(), Puzzle != null ? Puzzle.goalText : null, enemiesFight: ch > 0);
        _objectiveUI.Show();
        EnsureTarget(_objectiveUI.Panel.gameObject, "GoalPanel", null, null);
    }

    // -------------------------------------------------------
    // The first puzzles dim what they don't teach
    // -------------------------------------------------------

    private void ApplyC0S1ProgressiveHudDimming(int chapterId, int sceneId)
    {
        RestoreSecondaryHudAlpha();
        if (chapterId != 0 || sceneId > 4)
            return;

        var vc = controller?.Scene?.visualController;
        if (vc == null)
            return;

        DimHudObject(GameObject.Find("BattleLogButton"), 0.25f);

        var waitingLayout = GameObject.Find("WaitingTimeLayout");
        if (waitingLayout != null)
            DimHudObject(waitingLayout, 0.25f);
    }

    private void DimHudObject(GameObject target, float dimmedAlpha)
    {
        if (target == null) return;
        var cg = target.GetComponent<CanvasGroup>();
        if (cg == null)
            cg = target.AddComponent<CanvasGroup>();

        for (int i = 0; i < _dimmedSecondaryHud.Count; i++)
        {
            if (_dimmedSecondaryHud[i].group == cg)
                return;
        }

        _dimmedSecondaryHud.Add((cg, cg.alpha));
        cg.alpha = dimmedAlpha;
    }

    private void RestoreSecondaryHudAlpha()
    {
        if (_dimmedSecondaryHud.Count == 0)
            return;

        for (int i = 0; i < _dimmedSecondaryHud.Count; i++)
        {
            var entry = _dimmedSecondaryHud[i];
            if (entry.group != null)
                entry.group.alpha = entry.originalAlpha;
        }
        _dimmedSecondaryHud.Clear();
    }

    // The plot with the goal and tip of this battle (Chapters 0 and 1), null in the others
    private PlotConfig Puzzle => plots?.Find(p => p.plot != null && !string.IsNullOrEmpty(p.plot.goalText))?.plot;

    private int ResolveMaxInstants()
    {
        if (controller != null && controller.session != null && controller.session.Timeline.maxInstant > 0)
            return controller.session.Timeline.maxInstant;
        return 150;
    }

    private int ResolveMaxAllyDeathsAllowed()
    {
        if (maxAllyDeathsAllowed != -99)
            return maxAllyDeathsAllowed;

        int ch = _chapterId >= 0 ? _chapterId : ResolveChapterId();
        int sc = _sceneId > 0 ? _sceneId : ResolveSceneId();
        if (ch == 3 && sc == 2)
            return 1;
        if (ch == 4 && sc == 1)
            return 2;
        return -1;
    }

    private string BuildVictorySubtitle(bool isScriptedTutorial)
    {
        int ch = _chapterId >= 0 ? _chapterId : ResolveChapterId();
        int sc = _sceneId > 0 ? _sceneId : ResolveSceneId();

        if (Puzzle != null)
            return "Goal reached!";

        return isScriptedTutorial
            ? "Tactical training completed! Stage cleared."
            : "All enemies defeated! Stage cleared.";
    }

    private string BuildClearConditionSummary(int maxInstants, int maxDeaths)
    {
        if (!string.IsNullOrEmpty(stageClearConditionText))
            return stageClearConditionText;

        int ch = _chapterId >= 0 ? _chapterId : ResolveChapterId();
        int sc = _sceneId > 0 ? _sceneId : ResolveSceneId();

        if (Puzzle != null)
            return $"Goal: {Puzzle.goalText} before Instant {maxInstants + 1}";

        if (ch == 4 && sc == 1)
            return $"Clear Condition: Defeat Boss Slayer & all enemies  •  Max Allies Fallen: {maxDeaths}  •  Limit: {maxInstants} Instants";

        if (maxDeaths >= 0)
            return $"Clear Condition: Defeat all enemies  •  Max Allies Fallen: {maxDeaths}  •  Limit: {maxInstants} Instants";

        return $"Clear Condition: Defeat all enemies within {maxInstants} Instants";
    }

    private void OnRetryClicked()
    {
        if (_isTransitioning) return;
        _isTransitioning = true;
        StopBattleVisualsAndShowTransitionCurtain("Preparing the battle", intoBattle: true);
        StartCoroutine(RetryBattleRoutine());
    }

    private void OnExitToMapClicked()
    {
        if (_isTransitioning) return;
        _isTransitioning = true;
        StopBattleVisualsAndShowTransitionCurtain("Returning to map...");
        StartCoroutine(ExitToMapRoutine());
    }

    private IEnumerator ShutdownNetworkIfListening()
    {
        var nm = NetworkManager.Singleton;
        if (nm != null)
        {
            if (nm.IsListening)
                nm.Shutdown();

            float wait = 0f;
            while (nm != null && (nm.IsListening || nm.ShutdownInProgress) && wait < 2f)
            {
                wait += Time.unscaledDeltaTime;
                yield return null;
            }
        }
    }

    private IEnumerator RetryBattleRoutine()
    {
        yield return StartCoroutine(ShutdownNetworkIfListening());

        int ch = _chapterId >= 0 ? _chapterId : ResolveChapterId();
        int sc = _sceneId > 0 ? _sceneId : ResolveSceneId();
        bool isReplay = PlayerSession.IsStoryReplay;
        bool wasAutoResumed = PlayerSession.IsAutoResumed;

        bool matchReady = false;
        if (isReplay)
        {
            yield return StartCoroutine(StoryClient.StartSelectedStoryMatch(
                backendConfig, ch, sc, autoResume: false,
                data =>
                {
                    PlayerSession.IsStoryReplay = true;
                    PlayerSession.IsAutoResumed = wasAutoResumed;
                    matchReady = !string.IsNullOrEmpty(data.matchId);
                },
                err => Debug.LogError($"[BattleTutorialStarter] Retry replay match failed: {err}")));
        }
        else
        {
            yield return StartCoroutine(StoryClient.StartStoryMatch(
                backendConfig,
                match =>
                {
                    PlayerSession.MatchId = match.matchId;
                    PlayerSession.ServerIp = match.serverIp;
                    PlayerSession.ServerPort = match.serverPort;
                    matchReady = true;
                },
                () => Debug.LogError("[BattleTutorialStarter] Retry story match failed.")));
        }

        TutorialContext.Reset();
        if (matchReady)
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
        else
        {
            string fallback = Application.CanStreamedLevelBeLoaded("10_StoryProgress") ? "10_StoryProgress" : "3_MainMenu";
            SceneManager.LoadScene(fallback);
        }
    }

    private IEnumerator ExitToMapRoutine()
    {
        yield return StartCoroutine(ShutdownNetworkIfListening());
        if (backendConfig != null)
            yield return StartCoroutine(StoryClient.TerminateStoryMatch(backendConfig));

        PlayerSession.IsStoryReplay = false;
        PlayerSession.IsAutoResumed = false;
        TutorialContext.Reset();
        string dest = Application.CanStreamedLevelBeLoaded("10_StoryProgress") ? "10_StoryProgress" : "3_MainMenu";
        UISceneTransition.LoadScene(dest);
    }
}
