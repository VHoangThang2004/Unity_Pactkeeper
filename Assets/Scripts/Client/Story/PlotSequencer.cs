using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using System;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.Animations;
using System.Threading.Tasks;

/// <summary>
/// Reads a PlotConfig and drives the tutorial UI step by step.
/// Lives in the C{x}_S{y} story scene.
/// Calls onComplete when all nodes are finished.
/// </summary>
public class PlotSequencer : MonoBehaviour
{
    [Header("Plot")]
    [SerializeField] private PlotConfig plot;
    public PlotConfig Plot => plot;

    [Header("Shared Tutorial Dialog Prefab")]
    [SerializeField] private TutorialDialogBoxUI dialogBoxPrefab;

    [Header("Shared Tutorial Spotlight Prefab")]
    [SerializeField] private TutorialSpotlightView spotlightPrefab;

    [Header("TextBox UI (Legacy Fallback)")]
    [SerializeField] private GameObject textBoxPanel;
    [SerializeField] private TMP_Text dialogueText;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button skipButton;

    private TutorialDialogBoxUI _dialogBox;
    private TutorialSpotlightView _spotlight;
    private const string DefaultDialogPrefabPath = "UI/TutorialDialogBox";

    [Header("GuidedClick UI")]
    [SerializeField] private GameObject blockerPanel;
    [SerializeField] private GameObject tutorialButton;
    [SerializeField] private GameObject highlighter;
    [SerializeField] private AnimationClip highlighterClip;
    [SerializeField] private float highlighterScaleMultiplier = 1.75f;
    [SerializeField] private Vector2 highlighterExtraPadding = new Vector2(36f, 36f);

    private PlayableGraph _highlighterGraph;

    [Header("GuidedCellClick UI")]
    [Tooltip("Camera used to convert world cell position to screen position.")]
    [SerializeField] private Camera gameCamera;
    [SerializeField] private ClientInteractionSystem interactionSystem; // C0_S1 only (guided cell click)
    [SerializeField] private InputReader inputReader; // C0_S1 only (guided right click)
    [SerializeField] private bool allowSkip = true;

    private ClientScene _clientScene;
    private ClientMatchSession matchSession;
    private ClientController _clientController;
    private EyesCanvasUI _eyesCanvasUI;
    private int _tokenAtLastDecision = -1;
    private int _resolveCountAtLastDecision = -1;
    private int _instantAtLastWaitDecision = -1;
    private bool _awaitNextPausedInstantAfterWait = false;
    private readonly System.Collections.Generic.Queue<PlotEntry> _queuedTriggeredPlots = new();
    private readonly System.Collections.Generic.Queue<(string text, float duration)> _nonBlockingTipQueue = new();
    private Coroutine _nonBlockingTipRoutine;

    public GameObject TextBoxPanel => _dialogBox != null ? _dialogBox.DialogPanelObject : textBoxPanel;

    private int _currentIndex = 0;
    private bool _waitingForInput = false;
    private System.Action _onComplete;
    private System.Action _onReleasedToFreePlay;

    private TutorialTarget _guidedDragSourceTarget;
    private UnitContainer _guidedDragSourceContainer;
    private UnitListDragHandler _guidedDragHandler;
    private bool _guidedDragInProgress;
    private bool _guidedDropCompleted;

    private GameObject _slideOverlayRoot;
    private Image _slideBackdropImage;
    private TMP_Text _slidePlaceholderLabel;

    /// <summary>
    /// Set to true when C0_S0 has just played the 4-slide Visual Novel intro in this session
    /// so C0_S1 does not repeat the same 4 slides back-to-back.
    /// </summary>
    public static bool HasShownChapter0IntroSlides { get; set; } = false;

    void Awake()
    {
        EnsureDialogBox();
        EnsureSpotlight();
        EnsureTransparentPanels();
        EnsureHighlightSorting();
        if (_spotlight == null)
            EnsureHighlighterAnimation();
        if (_dialogBox == null)
            ApplyDefaultBottomTextBoxLayout();
        HideAll();
    }

    private void EnsureSpotlight()
    {
        if (_spotlight != null)
            return;

        TutorialSpotlightView prefab = spotlightPrefab != null
            ? spotlightPrefab
            : Resources.Load<TutorialSpotlightView>(TutorialSpotlightView.ResourcePrefabPath);

        if (prefab == null)
        {
            Debug.LogWarning($"[PlotSequencer] Shared TutorialSpotlight prefab not found at Resources/{TutorialSpotlightView.ResourcePrefabPath}. Falling back to legacy highlighter.");
            return;
        }

        _spotlight = Instantiate(prefab);
        _spotlight.name = "PlotSequencer_TutorialSpotlight";
        if (gameObject.scene.IsValid())
            SceneManager.MoveGameObjectToScene(_spotlight.gameObject, gameObject.scene);

        _spotlight.SetSortingOrder(1001);
        _spotlight.HideImmediate();

        if (highlighter != null)
            highlighter.SetActive(false);
    }

    private void EnsureDialogBox()
    {
        if (_dialogBox != null)
            return;

        TutorialDialogBoxUI prefab = dialogBoxPrefab != null
            ? dialogBoxPrefab
            : Resources.Load<TutorialDialogBoxUI>(DefaultDialogPrefabPath);

        if (prefab == null)
        {
            Debug.LogWarning($"[PlotSequencer] Shared TutorialDialogBox prefab not found at Resources/{DefaultDialogPrefabPath}. Falling back to legacy textBoxPanel.");
            return;
        }

        _dialogBox = Instantiate(prefab);
        _dialogBox.name = "PlotSequencer_TutorialDialogBox";
        if (gameObject.scene.IsValid())
            SceneManager.MoveGameObjectToScene(_dialogBox.gameObject, gameObject.scene);

        _dialogBox.SetSortingOrder(1005);
        _dialogBox.Hide();

        if (textBoxPanel != null)
            textBoxPanel.SetActive(false);
    }

    private bool IsInspectCardActive()
    {
        return _clientScene != null &&
               _clientScene.InspectCard != null &&
               _clientScene.InspectCard.gameObject.activeInHierarchy;
    }

    private bool IsSkillBarActive()
    {
        return _clientScene != null &&
               _clientScene.mainWeaponSkillSlot != null &&
               _clientScene.mainWeaponSkillSlot.gameObject.activeInHierarchy;
    }

    private bool IsSlideOverlayActive()
    {
        return _slideOverlayRoot != null && _slideOverlayRoot.activeSelf;
    }

    private DialogPosition ResolveDefaultDialogPosition()
    {
        if (IsSlideOverlayActive())
            return DialogPosition.Bottom;

        if (IsInspectCardActive())
            return DialogPosition.Top;

        return IsSkillBarActive() ? DialogPosition.BottomAboveSkillBar : DialogPosition.Bottom;
    }

    private DialogPosition ResolveDialogPositionForScreenY(float targetScreenY)
    {
        // The card is in the middle: normally the box goes above it, but not over a target at the top (the clock)
        if (IsInspectCardActive())
            return targetScreenY > Screen.height * 0.8f ? DialogPosition.BottomEdge : DialogPosition.Top;

        float screenMid = Screen.height * 0.5f;
        if (targetScreenY < screenMid)
            return DialogPosition.Top;

        return IsSkillBarActive() ? DialogPosition.BottomAboveSkillBar : DialogPosition.Bottom;
    }

    private DialogPosition ResolveDialogPositionForTarget(TutorialTarget target)
    {
        if (target == null || target.RectTransform == null)
            return ResolveDefaultDialogPosition();

        CalculateScreenRect(target, out Vector2 centerScreen, out _);
        return ResolveDialogPositionForScreenY(centerScreen.y);
    }

    private bool IsDialogVisible()
    {
        if (_dialogBox != null)
            return _dialogBox.IsVisible;
        return textBoxPanel != null && textBoxPanel.activeSelf;
    }

    private void ShowDialog(string body, DialogPosition position = DialogPosition.Bottom, bool showContinueHint = false, string title = "Commander Reinhardt")
    {
        EnsureDialogBox();

        if (_dialogBox != null)
        {
            if (textBoxPanel != null && textBoxPanel.activeSelf)
                textBoxPanel.SetActive(false);

            _dialogBox.SetOnPanelClick(null);
            _dialogBox.Show(title, body, position, showContinueHint);
            return;
        }

        if (textBoxPanel != null)
        {
            ApplyDefaultBottomTextBoxLayout();
            textBoxPanel.SetActive(true);
            if (dialogueText != null)
                dialogueText.text = body ?? string.Empty;
        }
    }

    private void BindDialogPanelClick(UnityEngine.Events.UnityAction onClick)
    {
        if (_dialogBox != null)
        {
            _dialogBox.SetOnPanelClick(onClick);
            return;
        }

        if (textBoxPanel == null)
            return;

        var boxBtn = textBoxPanel.GetComponent<Button>();
        if (boxBtn == null)
        {
            boxBtn = textBoxPanel.AddComponent<Button>();
            boxBtn.transition = Selectable.Transition.None;
        }
        boxBtn.onClick.RemoveAllListeners();
        if (onClick != null)
            boxBtn.onClick.AddListener(onClick);
    }

    private void HideDialog()
    {
        if (_dialogBox != null)
        {
            _dialogBox.SetOnPanelClick(null);
            _dialogBox.Hide();
        }
        if (textBoxPanel != null)
            textBoxPanel.SetActive(false);
    }

    private void EnsureTransparentPanels()
    {
        if (blockerPanel != null)
        {
            var img = blockerPanel.GetComponent<Image>();
            if (img != null)
                img.color = new Color(0f, 0f, 0f, 0f);
        }
        if (nextButton != null)
        {
            var img = nextButton.GetComponent<Image>();
            if (img != null)
                img.color = new Color(0f, 0f, 0f, 0f);
        }
        if (tutorialButton != null)
        {
            var img = tutorialButton.GetComponent<Image>();
            if (img != null)
                img.color = new Color(0f, 0f, 0f, 0f);
        }
    }

    private void EnsureHighlightSorting()
    {
        if (highlighter != null)
        {
            var hCanvas = highlighter.GetComponent<Canvas>();
            if (hCanvas != null)
            {
                hCanvas.overrideSorting = true;
                hCanvas.sortingOrder = 1001;
            }
        }
        if (tutorialButton != null)
        {
            var bCanvas = tutorialButton.GetComponent<Canvas>();
            if (bCanvas != null)
            {
                bCanvas.overrideSorting = true;
                bCanvas.sortingOrder = 1002;
            }
        }
        if (textBoxPanel != null)
        {
            var tbCanvas = textBoxPanel.GetComponent<Canvas>();
            if (tbCanvas != null)
            {
                tbCanvas.overrideSorting = true;
                tbCanvas.sortingOrder = 1005;
            }
        }
        if (nextButton != null)
        {
            var nbCanvas = nextButton.GetComponent<Canvas>();
            if (nbCanvas != null)
            {
                nbCanvas.overrideSorting = true;
                nbCanvas.sortingOrder = 1006;
            }
        }
    }

    void OnDestroy()
    {
        PlotDirector.OnTrigger -= HandleTrigger;
        if (_highlighterGraph.IsValid())
            _highlighterGraph.Destroy();
        if (_spotlight != null)
            Destroy(_spotlight.gameObject);
        if (_dialogBox != null)
            Destroy(_dialogBox.gameObject);
    }

    private void EnsureHighlighterAnimation()
    {
        if (highlighter == null) return;

#if UNITY_EDITOR
        if (highlighterClip == null)
        {
            highlighterClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AnimationClip>(
                "Assets/Prefabs/Sprites/HighLighter/Highlighter.anim");
        }
#endif

        if (highlighterClip == null) return;

        var animator = highlighter.GetComponent<Animator>();
        if (animator == null)
            animator = highlighter.AddComponent<Animator>();

        animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        if (!_highlighterGraph.IsValid())
        {
            _highlighterGraph = PlayableGraph.Create("TutorialHighlighterGraph");
            _highlighterGraph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);
            var output = AnimationPlayableOutput.Create(_highlighterGraph, "HighlighterOutput", animator);
            var clipPlayable = AnimationClipPlayable.Create(_highlighterGraph, highlighterClip);
            output.SetSourcePlayable(clipPlayable);
        }

        if (!_highlighterGraph.IsPlaying())
            _highlighterGraph.Play();
    }

    private void ShowHighlighter()
    {
        if (highlighter == null) return;
        highlighter.SetActive(true);
        EnsureHighlighterAnimation();
    }

    public void SetAllowSkip(bool allow)
    {
        allowSkip = allow;
        if (!allow && skipButton != null)
            skipButton.gameObject.SetActive(false);
    }

    public void SetBlockerOnly(bool active)
    {
        HideAll();
        if (blockerPanel != null)
            blockerPanel.SetActive(active);
    }

    public void BindBattleReferences(Camera cam, ClientInteractionSystem interaction, InputReader input)
    {
        if (cam != null) gameCamera = cam;
        if (interaction != null) interactionSystem = interaction;
        if (input != null) inputReader = input;
        if (matchSession == null) matchSession = FindAnyObjectByType<ClientMatchSession>();
    }

    private void EnsureBattleReferences()
    {
        if (_clientScene != null && gameCamera != null && interactionSystem != null && inputReader != null &&
            matchSession != null && _clientController != null && _eyesCanvasUI != null)
            return;

        if (_clientScene == null)
            _clientScene = FindAnyObjectByType<ClientScene>();

        if (_clientScene != null)
        {
            if (gameCamera == null) gameCamera = _clientScene.cam;
            if (interactionSystem == null) interactionSystem = _clientScene.clientInteractionSystem;
            if (inputReader == null) inputReader = _clientScene.input;
            if (_eyesCanvasUI == null) _eyesCanvasUI = _clientScene.eyesCanvasUI;
        }
        if (gameCamera == null) gameCamera = Camera.main;
        if (interactionSystem == null) interactionSystem = FindAnyObjectByType<ClientInteractionSystem>();
        if (inputReader == null) inputReader = FindAnyObjectByType<InputReader>();
        if (matchSession == null) matchSession = FindAnyObjectByType<ClientMatchSession>();
        if (_clientController == null) _clientController = FindAnyObjectByType<ClientController>();
        if (_eyesCanvasUI == null) _eyesCanvasUI = FindAnyObjectByType<EyesCanvasUI>();
    }

    private bool IsEyeSequencePlaying()
    {
        return _eyesCanvasUI != null && _eyesCanvasUI.IsPlaying;
    }

    private bool HasPendingSnapshots()
    {
        return _clientController != null && _clientController.HasPendingSnapshots;
    }

    private bool AreAllEnemiesDefeated()
    {
        if (matchSession == null) return false;
        var enemyTeam = matchSession.GetEnemyTeamData();
        if (enemyTeam == null) return false;
        if (enemyTeam.unitIds == null || enemyTeam.unitIds.Count == 0) return true;

        for (int i = 0; i < enemyTeam.unitIds.Count; i++)
        {
            var u = matchSession.GetUnitDataById(enemyTeam.unitIds[i]);
            if (u != null && u.CurrentHP > 0)
                return false;
        }
        return true;
    }

    private bool IsBattleWon()
    {
        if (matchSession == null) return false;
        if (TutorialContext.HasBattleEnded) return true;
        bool hasGoal = matchSession.MapAsset != null && matchSession.MapAsset.HasGoal; // no enemy on such a map
        return !hasGoal && AreAllEnemiesDefeated();
    }

    private void SelectReadyUnit(int uId)
    {
        if (matchSession == null || interactionSystem == null || matchSession.ownedReadyUnitIds == null) return;
        foreach (int id in matchSession.ownedReadyUnitIds)
        {
            var unit = matchSession.GetUnitDataById(id);
            if (unit == null || unit.UId != uId) continue;
            if (matchSession.selectedUnitId == id && interactionSystem.stateMachine?.currentState is UnitSelectedState) return;
            bool prevAllow = TutorialContext.AllowGuidedBoardInput;
            TutorialContext.AllowGuidedBoardInput = true;
            interactionSystem.stateMachine?.GoToUnitSelected(id);
            TutorialContext.AllowGuidedBoardInput = prevAllow;
            return;
        }
    }

    private IEnumerator WaitForLoadingScreensHidden()
    {
        float waited = 0f;
        while (waited < 12f)
        {
            bool anyLoading = SceneTransitionOverlay.IsVisible || UISceneTransition.IsCovering;
            if (!anyLoading)
            {
                var loaders = FindObjectsByType<LoadingScreen>();
                for (int i = 0; i < loaders.Length; i++)
                {
                    if (loaders[i] != null && loaders[i].IsVisible)
                    {
                        anyLoading = true;
                        break;
                    }
                }
            }

            if (!anyLoading)
                break;

            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
    }

    /// <summary>
    /// Waits until any pending Server RPC decision (Confirm / Wait), Snapshot Sync, Eye sequence,
    /// and ResolveReplay have completely finished and Battle UI is refreshed.
    /// Compatible with Default-Locked input during guided tutorials.
    /// </summary>
    private IEnumerator WaitForBattleUIStable()
    {
        EnsureBattleReferences();
        if (matchSession == null || interactionSystem == null)
            yield break;

        // 1. If the previous tutorial step just triggered a server decision (ConfirmButton or WaitButton),
        // wait until the server responds with a newer token / snapshot.
        if (interactionSystem.decisionSpamRoutine != null || _tokenAtLastDecision >= 0)
        {
            float rpcWait = 0f;
            while (rpcWait < 4.0f)
            {
                bool tokenAdvanced = _tokenAtLastDecision < 0 || matchSession.CurrentToken > _tokenAtLastDecision;
                if (tokenAdvanced && interactionSystem.decisionSpamRoutine == null)
                    break;
                if (matchSession.SyncState != SyncStateValue.Idle || HasPendingSnapshots())
                    break;

                rpcWait += Time.deltaTime;
                yield return null;
            }
            yield return null;
        }

        // 2. Wait until snapshot sync, eye animation, effect resolve replay, queued snapshots,
        // and any intervening Enemy turn / timeline flow are all finished and the timeline is frozen
        // on Player's turn with at least one ready unit.
        // When the previous step was WaitButton, also require that the current instant has actually
        // advanced past _instantAtLastWaitDecision (and in C0_S2 that the queued attack resolve finished)
        // so closing dialogue NEVER appears while "Time is flowing" or combat animations are running.
        bool expectsResolveBeforeNextInstant = false;
        float requiredStableDuration = _awaitNextPausedInstantAfterWait ? 0.30f : 0.15f;
        float syncWait = 0f;
        float stableTimer = 0f;
        while (syncWait < 25f)
        {
            bool unlockedCheck = !TutorialContext.IsGuidedBattleTutorial &&
                                 (interactionSystem.stateMachine?.currentState is LockedInputState);
            bool hasReadyOwnedUnits = (matchSession.ownedReadyUnitIds != null &&
                                       matchSession.ownedReadyUnitIds.Count > 0) ||
                                      matchSession.HasReadyGhostForMyTeam();
            bool instantAdvanced = !_awaitNextPausedInstantAfterWait ||
                                   _instantAtLastWaitDecision < 0 ||
                                   matchSession.Timeline.currentInstant > _instantAtLastWaitDecision;
            bool resolveCompleted = !expectsResolveBeforeNextInstant ||
                                    matchSession.CompletedResolveCount > _resolveCountAtLastDecision;

            bool visualsBusy = matchSession.SyncState != SyncStateValue.Idle ||
                               matchSession.IsSceneSyncing ||
                               HasPendingSnapshots() ||
                               IsEyeSequencePlaying() ||
                               interactionSystem.decisionSpamRoutine != null;

            // If the battle already ended via real kill (e.g. the enemy died 3 -> 0 HP),
            // wait strictly for combat/KO visuals and eye animations to settle — do not wait for another turn.
            bool busy = TutorialContext.HasBattleEnded
                ? visualsBusy
                : (visualsBusy ||
                   unlockedCheck ||
                   !instantAdvanced ||
                   !resolveCompleted ||
                   !matchSession.Timeline.isPaused ||
                   !matchSession.IsMyTurn() ||
                   !hasReadyOwnedUnits);

            if (!busy)
            {
                float targetStable = TutorialContext.HasBattleEnded ? 0.35f : requiredStableDuration;
                stableTimer += Time.deltaTime;
                if (stableTimer >= targetStable)
                    break;
            }
            else
            {
                stableTimer = 0f;
            }

            syncWait += Time.deltaTime;
            yield return null;
        }

        _tokenAtLastDecision = -1;
        _awaitNextPausedInstantAfterWait = false;
        _instantAtLastWaitDecision = -1;

        // 3. Wait one frame and force canvas update so all layout groups and buttons settle.
        yield return null;
        Canvas.ForceUpdateCanvases();
    }

    /// <summary>
    /// Guard executed right before showing the final CompleteAndExit dialog in a battle tutorial.
    /// Keeps input locked until server combat resolution, queued snapshots, eye transitions,
    /// and all client-side slash/death visuals have completely finished (plus a 0.4s beat).
    /// </summary>
    private IEnumerator WaitForFinalBattleResolution()
    {
        EnsureBattleReferences();
        if (matchSession == null)
            yield break;

        if (blockerPanel != null)
            blockerPanel.SetActive(true);
        interactionSystem?.ForceLockedInputState();

        // _awaitNextPausedInstantAfterWait: the last click ended the Instant, so the queued attacks still have to land
        bool expectsVictoryKill = TutorialContext.HasBattleEnded || AreAllEnemiesDefeated() || _awaitNextPausedInstantAfterWait;
        bool expectsCombatResolve = _resolveCountAtLastDecision >= 0 && matchSession.CompletedResolveCount <= _resolveCountAtLastDecision;
        int resolveBaseline = _resolveCountAtLastDecision >= 0
            ? _resolveCountAtLastDecision
            : matchSession.CompletedResolveCount;

        float maxWait = expectsVictoryKill ? 18f : (expectsCombatResolve ? 16f : 12f);
        float elapsed = 0f;
        float settleTimer = 0f;

        while (elapsed < maxWait)
        {
            bool tokenAdvanced = _tokenAtLastDecision < 0 || matchSession.CurrentToken > _tokenAtLastDecision;
            bool resolveDone = !expectsCombatResolve || matchSession.CompletedResolveCount > resolveBaseline;
            bool victoryArrived = !expectsVictoryKill || TutorialContext.HasBattleEnded || AreAllEnemiesDefeated();

            bool stillBusy =
                !tokenAdvanced ||
                !resolveDone ||
                !victoryArrived ||
                (interactionSystem != null && interactionSystem.decisionSpamRoutine != null) ||
                matchSession.SyncState != SyncStateValue.Idle ||
                matchSession.IsSceneSyncing ||
                HasPendingSnapshots() ||
                IsEyeSequencePlaying();

            if (!stillBusy)
            {
                settleTimer += Time.unscaledDeltaTime;
                if (settleTimer >= 0.4f)
                    break;
            }
            else
            {
                settleTimer = 0f;
            }

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        _tokenAtLastDecision = -1;
        _resolveCountAtLastDecision = -1;
    }

    private bool IsTargetVisibleAndReady(TutorialTarget target, string targetId)
    {
        if (target == null || target.RectTransform == null)
            return false;

        // "END" is attached to TextBoxPanel which PlotSequencer activates itself.
        if (targetId == "END" || targetId.EndsWith("_END"))
            return true;

        if (!target.gameObject.activeInHierarchy)
            return false;

        var ulm = FindAnyObjectByType<UnitListManager>();
        if (ulm != null && ulm.IsBusy)
            return false;

        var configScreen = FindAnyObjectByType<UnitConfigScreen>();
        if (configScreen != null && configScreen.IsBusy)
            return false;

        var gm = FindAnyObjectByType<GachaManager>();
        if (gm != null && gm.loadingScreen != null && gm.loadingScreen.IsVisible)
            return false;
        if (targetId == "C0S4_ROLL10" && target.Button != null && !target.Button.interactable)
            return false;

        // Ensure no parent CanvasGroup is hiding the element (e.g., Unit1/Unit2 queue slot or ConfirmButton with alpha=0)
        var canvasGroups = target.GetComponentsInParent<CanvasGroup>(true);
        if (canvasGroups != null)
        {
            for (int i = 0; i < canvasGroups.Length; i++)
            {
                if (canvasGroups[i] != null && canvasGroups[i].alpha <= 0.01f)
                    return false;
            }
        }

        // For ready unit queue slots, ensure the timeline is paused on player's turn, sync is idle, and unit icon sprite is assigned
        if (targetId == "Unit1" || targetId.EndsWith("_Unit1"))
        {
            EnsureBattleReferences();
            if (matchSession != null &&
                (!matchSession.Timeline.isPaused ||
                 !matchSession.IsMyTurn() ||
                 matchSession.SyncState != SyncStateValue.Idle ||
                 matchSession.ownedReadyUnitIds == null ||
                 matchSession.ownedReadyUnitIds.Count < 1))
                return false;

            var imgs = target.GetComponentsInChildren<Image>(true);
            bool hasSprite = false;
            if (imgs != null)
            {
                for (int i = 0; i < imgs.Length; i++)
                {
                    if (imgs[i] != null && imgs[i].sprite != null)
                    {
                        hasSprite = true;
                        break;
                    }
                }
            }
            if (!hasSprite)
                return false;
        }
        else if (targetId == "Unit2" || targetId.EndsWith("_Unit2"))
        {
            EnsureBattleReferences();
            if (matchSession != null &&
                (!matchSession.Timeline.isPaused ||
                 !matchSession.IsMyTurn() ||
                 matchSession.SyncState != SyncStateValue.Idle ||
                 matchSession.ownedReadyUnitIds == null ||
                 matchSession.ownedReadyUnitIds.Count < 2))
                return false;

            var imgs = target.GetComponentsInChildren<Image>(true);
            bool hasSprite = false;
            if (imgs != null)
            {
                for (int i = 0; i < imgs.Length; i++)
                {
                    if (imgs[i] != null && imgs[i].sprite != null)
                    {
                        hasSprite = true;
                        break;
                    }
                }
            }
            if (!hasSprite)
                return false;
        }
        else if (targetId == "WaitButton" || targetId.EndsWith("_WaitButton"))
        {
            EnsureBattleReferences();
            if (matchSession != null &&
                (!matchSession.Timeline.isPaused ||
                 !matchSession.IsMyTurn() ||
                 matchSession.SyncState != SyncStateValue.Idle ||
                 matchSession.IsSceneSyncing))
                return false;

            if (interactionSystem != null &&
                (interactionSystem.decisionSpamRoutine != null ||
                 interactionSystem.stateMachine?.currentState is not NoneState))
                return false;

            if (target.Button != null && !target.Button.interactable)
                return false;
        }
        else if (targetId == "ConfirmButton" || targetId.EndsWith("_ConfirmButton") ||
                 targetId == "CancelButton" || targetId.EndsWith("_CancelButton"))
        {
            EnsureBattleReferences();
            if (matchSession != null &&
                (!matchSession.Timeline.isPaused ||
                 !matchSession.IsMyTurn() ||
                 matchSession.SyncState != SyncStateValue.Idle ||
                 matchSession.IsSceneSyncing))
                return false;

            if (interactionSystem != null && interactionSystem.decisionSpamRoutine != null)
                return false;
        }

        return true;
    }

    private void RebuildTargetLayout(TutorialTarget target)
    {
        if (target == null || target.RectTransform == null) return;
        Canvas.ForceUpdateCanvases();
        if (target.RectTransform.parent is RectTransform parentRect)
            LayoutRebuilder.ForceRebuildLayoutImmediate(parentRect);
        LayoutRebuilder.ForceRebuildLayoutImmediate(target.RectTransform);
    }

    private void EnsureWaitButtonReadyIfMyTurn(string targetId)
    {
        if (string.IsNullOrEmpty(targetId) ||
            !(targetId == "WaitButton" || targetId.EndsWith("_WaitButton")))
            return;

        if (!TutorialContext.IsGuidedBattleTutorial)
            return;

        EnsureBattleReferences();
        if (matchSession == null || interactionSystem == null)
            return;

        bool canShowWait =
            matchSession.SyncState == SyncStateValue.Idle &&
            !matchSession.IsSceneSyncing &&
            !HasPendingSnapshots() &&
            !IsEyeSequencePlaying() &&
            interactionSystem.decisionSpamRoutine == null &&
            matchSession.Timeline.isPaused &&
            matchSession.IsMyTurn();

        // Wait only exists when no unit is selected
        if (canShowWait && interactionSystem.stateMachine?.currentState is LockedInputState or UnitSelectedState)
            interactionSystem.ForceNoneStateForTutorial();
    }

    private void EnsureSkillsBarOpenIfTargeted(string targetId)
    {
        if (string.IsNullOrEmpty(targetId) || !(targetId == "Skills" || targetId.EndsWith("_Skills")))
            return;
        EnsureBattleReferences();
        if (IsSkillBarActive() || matchSession == null || interactionSystem == null)
            return;
        if (matchSession.SyncState == SyncStateValue.Idle &&
            matchSession.Timeline.isPaused &&
            matchSession.IsMyTurn() &&
            matchSession.ownedReadyUnitIds != null &&
            matchSession.ownedReadyUnitIds.Count > 0)
        {
            bool prevAllow = TutorialContext.AllowGuidedBoardInput;
            TutorialContext.AllowGuidedBoardInput = true;
            interactionSystem.stateMachine?.GoToUnitSelected(matchSession.ownedReadyUnitIds[0]);
            TutorialContext.AllowGuidedBoardInput = prevAllow;
        }
    }

    private bool TryGetPrimaryReadyPlayerUnitCell(out Vector2Int cell)
    {
        cell = Vector2Int.zero;
        if (matchSession == null) return false;

        if (matchSession.ownedReadyUnitIds != null && matchSession.ownedReadyUnitIds.Count > 0)
        {
            var readyUnit = matchSession.GetUnitDataById(matchSession.ownedReadyUnitIds[0]);
            if (readyUnit != null && !readyUnit.IsGhost)
            {
                cell = new Vector2Int(readyUnit.CurrentCell.x, readyUnit.CurrentCell.y);
                return true;
            }
        }

        var team = matchSession.GetOwnedTeamData();
        if (team?.unitIds != null)
        {
            for (int i = 0; i < team.unitIds.Count; i++)
            {
                var u = matchSession.GetUnitDataById(team.unitIds[i]);
                if (u != null && !u.IsGhost)
                {
                    cell = new Vector2Int(u.CurrentCell.x, u.CurrentCell.y);
                    return true;
                }
            }
        }

        return false;
    }

    private IEnumerator WaitForReadyTarget(string targetId, float timeout, Action<TutorialTarget> onFound)
    {
        if (string.IsNullOrEmpty(targetId))
        {
            onFound?.Invoke(null);
            yield break;
        }

        float maxWait = Mathf.Max(timeout, 12f);
        float waited = 0f;
        TutorialTarget target = null;

        while (waited < maxWait)
        {
            EnsureWaitButtonReadyIfMyTurn(targetId);
            EnsureSkillsBarOpenIfTargeted(targetId);
            target = TutorialTargetRegistry.Get(targetId);
            if (target == null && (targetId.StartsWith("PlayerUnit") || targetId.StartsWith("EnemyUnit")))
            {
                TryBindDynamicUnitTarget(targetId);
                target = TutorialTargetRegistry.Get(targetId);
            }
            if (IsTargetVisibleAndReady(target, targetId))
            {
                RebuildTargetLayout(target);
                onFound?.Invoke(target);
                yield break;
            }

            waited += Time.deltaTime;
            yield return null;
        }

        // Fallback if timeout expires: return registered target if any and rebuild layout
        EnsureWaitButtonReadyIfMyTurn(targetId);
        target = TutorialTargetRegistry.Get(targetId);
        if (target != null)
            RebuildTargetLayout(target);
        onFound?.Invoke(target);
    }

    private void TryBindDynamicUnitTarget(string targetId)
    {
        EnsureBattleReferences();
        if (_clientScene == null || matchSession == null || _clientScene.spawnedUnits == null)
            return;

        int playerIdx = 0;
        int enemyIdx = 0;
        for (int i = 0; i < _clientScene.spawnedUnits.Count; i++)
        {
            var cu = _clientScene.spawnedUnits[i];
            if (cu == null) continue;
            bool isMine = matchSession.IsMyUnit(cu.unitId);
            string prefix = isMine ? $"PlayerUnit{playerIdx++}" : $"EnemyUnit{enemyIdx++}";

            if (targetId == $"{prefix}_StepPlate" && cu.StepPlate != null)
            {
                var tt = cu.StepPlate.GetComponent<TutorialTarget>() ?? cu.StepPlate.gameObject.AddComponent<TutorialTarget>();
                tt.Configure(targetId);
                return;
            }
            if (targetId == $"{prefix}_HpBar" && cu.HpBarRect != null)
            {
                var tt = cu.HpBarRect.GetComponent<TutorialTarget>() ?? cu.HpBarRect.gameObject.AddComponent<TutorialTarget>();
                tt.Configure(targetId);
                return;
            }
        }
    }

    private static bool ContainsInteractiveBattleNodes(PlotConfig cfg)
    {
        if (cfg == null || cfg.nodes == null) return false;
        foreach (var n in cfg.nodes)
        {
            if (n.type == PlotNodeType.GuidedCellClick ||
                n.type == PlotNodeType.GuidedRightClick ||
                n.type == PlotNodeType.GuidedLeftClick ||
                n.type == PlotNodeType.WaitForEvent)
                return true;
        }
        return false;
    }

    public void StartPlot(System.Action onComplete)
    {
        _onComplete = onComplete;
        _currentIndex = 0;

        if (skipButton != null)
        {
            skipButton.onClick.RemoveAllListeners();
            skipButton.onClick.AddListener(SkipPlot);
        }

        StartCoroutine(RunPlot());
    }

    void SkipPlot()
    {
        if (!allowSkip || ContainsInteractiveBattleNodes(plot)) return;
        StopAllCoroutines();
        HideAll();
        _waitingForInput = false;
        _onComplete?.Invoke();
    }

    // -------------------------------------------------------
    // Multi-plot entry point - for scenes like C0_S1 where
    // different plots start on different game triggers.
    // Other scenes use StartPlot() directly - this is additive only.
    // -------------------------------------------------------

    [System.Serializable]
    public class PlotEntry
    {
        public PlotConfig plot;
        [Tooltip("Leave empty to start immediately on StartPlotWithTriggers call.")]
        public string startTrigger;
    }

    private System.Collections.Generic.Queue<PlotEntry> _pendingPlots;
    private bool _plotRunning = false;

    public void StartPlotWithTriggers(
        System.Collections.Generic.List<PlotEntry> plots,
        System.Action onComplete = null,
        System.Action onReleasedToFreePlay = null)
    {
        _onComplete = onComplete;
        _onReleasedToFreePlay = onReleasedToFreePlay;
        _pendingPlots = new System.Collections.Generic.Queue<PlotEntry>(plots);
        PlotDirector.OnTrigger -= HandleTrigger;
        PlotDirector.OnTrigger += HandleTrigger;
        StartCoroutine(ProcessPendingPlots());
    }

    IEnumerator ProcessPendingPlots()
    {
        // Start any plots with empty trigger immediately
        foreach (var entry in _pendingPlots)
        {
            if (string.IsNullOrEmpty(entry.startTrigger))
            {
                yield return StartCoroutine(RunPlotConfig(entry.plot));
            }
        }
    }

    void HandleTrigger(string triggerId)
    {
        Debug.Log($"[PlotSequencer] Received trigger: {triggerId}");
        if (_pendingPlots == null || _pendingPlots.Count == 0) return;

        var list = new System.Collections.Generic.List<PlotEntry>(_pendingPlots);
        foreach (var entry in list)
        {
            if (entry.startTrigger == triggerId)
            {
                _pendingPlots = new System.Collections.Generic.Queue<PlotEntry>(
                    list.FindAll(e => e != entry));
                if (_plotRunning)
                {
                    _queuedTriggeredPlots.Enqueue(entry);
                }
                else
                {
                    StartCoroutine(RunPlotConfig(entry.plot));
                }
                return;
            }
        }
    }

    private bool _outsideMatch; // battle setup and menus: there is no turn to wait for

    /// <summary>Lines over the battle setup or a menu, where no match runs.</summary>
    public IEnumerator PlayOutsideMatch(PlotConfig lines)
    {
        _outsideMatch = true;
        SetAllowSkip(false); // Skip ends the whole scene, and whoever called this would wait forever
        yield return StartCoroutine(RunPlotConfig(lines));
        _outsideMatch = false;
    }

    IEnumerator RunPlotConfig(PlotConfig config)
    {
        _plotRunning = true;
        // Temporarily swap plot and run it
        var previousPlot = plot;
        plot = config;
        _currentIndex = 0;
        _awaitNextPausedInstantAfterWait = false;
        _instantAtLastWaitDecision = -1;

        yield return StartCoroutine(WaitForLoadingScreensHidden());

        while (_currentIndex < plot.nodes.Count)
        {
            PlotNode node = plot.nodes[_currentIndex];
            // The player may win earlier than the script expects: only the closing line is left then
            if (node.type != PlotNodeType.CompleteAndExit && IsBattleWon())
            {
                _currentIndex++;
                continue;
            }
            if (!string.IsNullOrEmpty(node.slideId) && HasShownChapter0IntroSlides)
            {
                _currentIndex++;
                continue;
            }
            if (string.IsNullOrEmpty(node.slideId) && node.type != PlotNodeType.AutoAdvance)
                HasShownChapter0IntroSlides = false;

            yield return StartCoroutine(RunNode(node));
            if (node.type == PlotNodeType.ReleaseToFreePlay)
            {
                _currentIndex++;
                continue;
            }

            if (!node.isNonBlockingTip &&
                !TutorialContext.IsFreePlayBattle &&
                node.type != PlotNodeType.WaitForEvent &&
                blockerPanel != null)
                blockerPanel.SetActive(true);
            bool skipDelay = (node.type == PlotNodeType.GuidedDrag) &&
                             (_currentIndex + 1 < plot.nodes.Count) &&
                             (plot.nodes[_currentIndex + 1].type == PlotNodeType.GuidedDrop);
            _currentIndex++;
            if (!skipDelay && node.type != PlotNodeType.AutoAdvance && node.type != PlotNodeType.WaitForEvent)
                yield return new WaitForSeconds(0.15f);
        }

        HideAll();
        plot = previousPlot;
        _plotRunning = false;

        if (_queuedTriggeredPlots.Count > 0)
        {
            var nextEntry = _queuedTriggeredPlots.Dequeue();
            if (nextEntry?.plot != null)
                StartCoroutine(RunPlotConfig(nextEntry.plot));
        }
    }

    IEnumerator RunPlot()
    {
        _awaitNextPausedInstantAfterWait = false;
        _instantAtLastWaitDecision = -1;
        yield return StartCoroutine(WaitForLoadingScreensHidden());

        while (_currentIndex < plot.nodes.Count)
        {
            var node = plot.nodes[_currentIndex];
            if (!string.IsNullOrEmpty(node.slideId) && HasShownChapter0IntroSlides)
            {
                _currentIndex++;
                continue;
            }
            if (string.IsNullOrEmpty(node.slideId) && node.type != PlotNodeType.AutoAdvance)
                HasShownChapter0IntroSlides = false;

            yield return StartCoroutine(RunNode(node));
            if (node.type == PlotNodeType.ReleaseToFreePlay)
            {
                _currentIndex++;
                continue;
            }

            if (!node.isNonBlockingTip && !TutorialContext.IsFreePlayBattle && blockerPanel != null)
                blockerPanel.SetActive(true);
            bool skipDelay = (node.type == PlotNodeType.GuidedDrag) &&
                             (_currentIndex + 1 < plot.nodes.Count) &&
                             (plot.nodes[_currentIndex + 1].type == PlotNodeType.GuidedDrop);
            _currentIndex++;
            if (!skipDelay && node.type != PlotNodeType.AutoAdvance)
                yield return new WaitForSeconds(0.15f);
        }

        HideAll();
    }

    IEnumerator RunNode(PlotNode node)
    {
        EnsureBattleReferences();
        bool skipStableWait = _outsideMatch ||
                              node.isNonBlockingTip ||
                              node.type == PlotNodeType.ReleaseToFreePlay ||
                              node.type == PlotNodeType.CompleteAndExit ||
                              (node.type == PlotNodeType.WaitForEvent && node.selectUId <= 0); // a selection needs the player's turn
        if (!skipStableWait && (ContainsInteractiveBattleNodes(plot) || matchSession != null || FindAnyObjectByType<ClientMatchSession>() != null))
        {
            yield return StartCoroutine(WaitForBattleUIStable());
        }
        if (node.selectUId > 0)
            SelectReadyUnit(node.selectUId);

        EnsureSpotlight();
        if (_spotlight != null)
            _spotlight.Press = node.type switch
            {
                PlotNodeType.GuidedRightClick => TutorialMouseIcon.Press.Right,
                PlotNodeType.GuidedClick or PlotNodeType.GuidedLeftClick or PlotNodeType.GuidedCellClick or PlotNodeType.InspectCellClick => TutorialMouseIcon.Press.Left,
                PlotNodeType.CompleteAndExit when !string.IsNullOrEmpty(node.tutorialTargetId) => TutorialMouseIcon.Press.Left,
                _ => TutorialMouseIcon.Press.None
            };

        switch (node.type)
        {
            case PlotNodeType.TextBox:
                yield return StartCoroutine(RunTextBox(node));
                break;

            case PlotNodeType.GuidedClick:
                yield return StartCoroutine(RunGuidedClick(node));
                break;

            case PlotNodeType.GuidedRightClick:
                yield return StartCoroutine(RunGuidedRightClickExtendedButton(node));
                break;

            case PlotNodeType.GuidedLeftClick:
                yield return StartCoroutine(RunGuidedLeftClickExtendedButton(node));
                break;

            case PlotNodeType.GuidedCellClick:
                yield return StartCoroutine(RunGuidedCellClick(node));
                break;

            case PlotNodeType.InspectCellClick:
                yield return StartCoroutine(RunInspectCellClick(node));
                break;

            case PlotNodeType.GuidedDrag:
                yield return StartCoroutine(RunGuidedDrag(node));
                break;

            case PlotNodeType.GuidedDrop:
                yield return StartCoroutine(RunGuidedDrop(node));
                break;

            case PlotNodeType.AutoAdvance:
                yield return StartCoroutine(RunAutoAdvance(node));
                break;

            case PlotNodeType.CompleteAndExit:
                yield return StartCoroutine(RunCompleteAndExit(node));
                yield break;

            case PlotNodeType.ReleaseToFreePlay:
                yield return StartCoroutine(RunReleaseToFreePlay(node));
                break;

            case PlotNodeType.WaitForEvent:
                yield return StartCoroutine(RunWaitForEvent(node));
                break;

            case PlotNodeType.Choice:
                yield return StartCoroutine(RunChoice(node));
                break;
        }
    }

    // -------------------------------------------------------
    // Choice - two answers under Reinhardt's line
    // -------------------------------------------------------

    IEnumerator RunChoice(PlotNode node)
    {
        HideAll();
        if (blockerPanel != null)
            blockerPanel.SetActive(true);
        ShowDialog(node.text, DialogPosition.Top);

        var root = new GameObject("PlotChoice", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false); // dies with the scene
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1010; // over the blocker (1000) and the dialog box (1005)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        int picked = -1;
        string[] answers = { node.choiceA, node.choiceB };
        for (int i = 0; i < answers.Length; i++)
        {
            int answer = i;
            Image box = UIBuild.Box($"Answer{i}", root.transform, 0f, 0f, 420f, 76f, new Color32(0x3A, 0x26, 0x18, 0xFF), new Color32(0xE2, 0xB8, 0x5C, 0xFF), 4f);
            box.rectTransform.anchorMin = box.rectTransform.anchorMax = box.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            box.rectTransform.anchoredPosition = new Vector2(i == 0 ? -260f : 180f, 150f); // right under the dialog box, which sits 40 to the left
            UIBuild.Text("Label", box.transform, 14f, 8f, 392f, 60f, answers[i], 28f, new Color32(0xF3, 0xE5, 0xC8, 0xFF), TextAlignmentOptions.Center);
            UIBuild.Button(box, () => picked = answer);
        }

        while (picked < 0)
            yield return null;
        Destroy(root);
        HideAll();
        if (picked == 1)
            _currentIndex += node.choiceSkip;
    }

    // -------------------------------------------------------
    // TextBox - show text, wait for Next click
    // -------------------------------------------------------

    IEnumerator RunTextBox(PlotNode node)
    {
        EnsureBattleReferences();
        HideAll();
        ShowSlideIfPresent(node);

        if (node.isNonBlockingTip)
        {
            if (!string.IsNullOrEmpty(node.text))
                ShowDialog(node.text, ResolveDefaultDialogPosition(), showContinueHint: false, title: "Commander Reinhardt");
            while (_dialogBox != null && _dialogBox.IsTyping)
                yield return null;
            float tipDuration = node.delay > 0f ? node.delay : 4f;
            yield return new WaitForSeconds(tipDuration);
            HideAll();
            yield break;
        }

        if (nextButton != null)
        {
            var nbImg = nextButton.GetComponent<Image>();
            if (nbImg != null) nbImg.color = new Color(0f, 0f, 0f, 0f);
            nextButton.gameObject.SetActive(true);
        }
        if (skipButton != null)
            skipButton.gameObject.SetActive(allowSkip && !ContainsInteractiveBattleNodes(plot));

        TutorialTarget target = null;
        if (!string.IsNullOrEmpty(node.tutorialTargetId))
        {
            yield return StartCoroutine(WaitForReadyTarget(node.tutorialTargetId, node.targetWaitTimeout, t => target = t));

            if (target == null)
            {
                Debug.LogError($"[PlotSequencer] TextNode: target '{node.tutorialTargetId}' " +
                               $"not found after {node.targetWaitTimeout}s.");
            }
        }

        DialogPosition initialPos = target != null
            ? ResolveDialogPositionForTarget(target)
            : ResolveDefaultDialogPosition();

        ShowDialog(node.text, initialPos, showContinueHint: true);
        if (target != null)
        {
            PositionTargetHighlight(target);
        }
        else if (!TryFocusTiles(node) && !IsSlideOverlayActive() && IsInspectCardActive())
        {
            FocusInspectCardWithSpotlight();
        }

        _waitingForInput = true;
        if (nextButton != null)
        {
            var nbCg = nextButton.GetComponent<CanvasGroup>();
            if (nbCg != null)
            {
                nbCg.interactable = true;
                nbCg.blocksRaycasts = true;
            }
            nextButton.onClick.RemoveAllListeners();
            nextButton.onClick.AddListener(() =>
            {
                if (_dialogBox != null && _dialogBox.TryFastForwardTypewriter())
                    return;
                _waitingForInput = false;
            });
        }

        BindDialogPanelClick(() => _waitingForInput = false);

        // Always wait for the player to click the text box / screen to advance dialogue
        while (_waitingForInput)
        {
            if (target != null)
            {
                if (node.hasSecondaryTargetCell && _spotlight != null)
                    _spotlight.FocusTargetAndWorldCell(target, node.secondaryTargetCell, gameCamera != null ? gameCamera : Camera.main);
                else
                    PositionTargetHighlight(target);
            }
            else if (!TryFocusTiles(node) && !IsSlideOverlayActive())
            {
                if (IsInspectCardActive())
                {
                    FocusInspectCardWithSpotlight();
                    if (_dialogBox != null && _dialogBox.IsVisible)
                        _dialogBox.SetPosition(DialogPosition.Top);
                }
                else
                {
                    if (_spotlight != null && _spotlight.IsVisible)
                        _spotlight.Hide();
                    if (_dialogBox != null && _dialogBox.IsVisible)
                        _dialogBox.SetPosition(ResolveDefaultDialogPosition());
                }
            }
            yield return null;
        }

        HideAll();
    }

    /// <summary>Spotlights the tiles a text box talks about. False = it has none.</summary>
    private bool TryFocusTiles(PlotNode node)
    {
        if (_spotlight == null || node.spotlightTiles == null || node.spotlightTiles.Length == 0)
            return false;

        var cam = gameCamera != null ? gameCamera : Camera.main;
        _spotlight.FocusWorldCells(node.spotlightTiles, cam);
        if (_dialogBox != null && _dialogBox.IsVisible)
        {
            // Several tiles can be anywhere on the board, so the box stays below it, over the skill bar
            TutorialSpotlightView.TryComputeWorldCellScreenRect(node.spotlightTiles[0], cam, out Vector2 center, out _);
            _dialogBox.SetPosition(node.spotlightTiles.Length > 1 ? DialogPosition.BottomEdge : ResolveDialogPositionForScreenY(center.y));
        }
        return true;
    }

    private void FocusInspectCardWithSpotlight()
    {
        EnsureSpotlight();
        if (_spotlight == null || _clientScene == null || _clientScene.InspectCard == null)
            return;

        var cardRect = _clientScene.InspectCard.GetComponent<RectTransform>();
        if (cardRect != null)
            _spotlight.FocusRectTransform(cardRect, gameCamera, new Vector2(8f, 8f), showArrow: false);
    }

    // -------------------------------------------------------
    // GuidedClick - block everything, highlight target UI button
    // -------------------------------------------------------

    IEnumerator RunGuidedClick(PlotNode node)
    {
        HideOverlaysKeepBlocker();

        if (blockerPanel != null)
            blockerPanel.SetActive(true);

        bool isWaitTarget = !string.IsNullOrEmpty(node.tutorialTargetId) &&
                            (node.tutorialTargetId == "WaitButton" || node.tutorialTargetId.EndsWith("_WaitButton"));
        bool isConfirmTarget = !string.IsNullOrEmpty(node.tutorialTargetId) &&
                               (node.tutorialTargetId == "ConfirmButton" || node.tutorialTargetId.EndsWith("_ConfirmButton"));

        if (isWaitTarget)
            EnsureWaitButtonReadyIfMyTurn(node.tutorialTargetId);

        TutorialTarget target = null;
        yield return StartCoroutine(WaitForReadyTarget(node.tutorialTargetId, node.targetWaitTimeout, t => target = t));

        if (target == null)
        {
            Debug.LogError($"[PlotSequencer] GuidedClick: target '{node.tutorialTargetId}' " +
                           $"not found after {node.targetWaitTimeout}s.");
            yield break;
        }

        if (!string.IsNullOrEmpty(node.text))
            ShowDialog(node.text, ResolveDialogPositionForTarget(target), showContinueHint: false);

        PositionButtonHighlight(target);

        var btn = tutorialButton.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        _waitingForInput = true;

        if (target.Button != null)
        {
            var persistent = target.Button.onClick;
            btn.onClick.AddListener(() =>
            {
                if (isWaitTarget)
                {
                    EnsureWaitButtonReadyIfMyTurn(node.tutorialTargetId);
                    if (matchSession != null &&
                        (!matchSession.IsMyTurn() ||
                         matchSession.SyncState != SyncStateValue.Idle ||
                         matchSession.IsSceneSyncing ||
                         HasPendingSnapshots() ||
                         IsEyeSequencePlaying() ||
                         interactionSystem?.stateMachine?.currentState is not NoneState))
                    {
                        return;
                    }
                }

                if (isWaitTarget || isConfirmTarget)
                {
                    EnsureBattleReferences();
                    if (matchSession != null)
                    {
                        _tokenAtLastDecision = matchSession.CurrentToken;
                        _resolveCountAtLastDecision = matchSession.CompletedResolveCount;
                        bool closesPlayerInstant = isWaitTarget ||
                            (isConfirmTarget &&
                             matchSession.ownedReadyUnitIds != null &&
                             matchSession.ownedReadyUnitIds.Count <= 1 &&
                             !matchSession.HasReadyGhostForMyTeam() && // a ready ghost keeps the turn open: the player still has to Wait
                             matchSession.currentSkillId is (>= 2001 and <= 2006) or 3005); // attacks, Heal and Triage end the unit's turn
                        if (closesPlayerInstant)
                        {
                            _instantAtLastWaitDecision = matchSession.Timeline.currentInstant;
                            _awaitNextPausedInstantAfterWait = true;
                        }
                    }
                }
                bool prevAllow = TutorialContext.AllowGuidedBoardInput;
                TutorialContext.AllowGuidedBoardInput = true; // selecting a unit also picks its first skill, like in a normal battle
                persistent.Invoke();
                TutorialContext.AllowGuidedBoardInput = prevAllow;
                if (TutorialContext.IsGuidedBattleTutorial && (isWaitTarget || isConfirmTarget))
                    interactionSystem?.ForceLockedInputState();
                _waitingForInput = false;
            });
        }
        else if (target.ExtendedButton != null)
        {
            btn.onClick.AddListener(() =>
            {
                target.ExtendedButton.onLeftClick?.Invoke();
                _waitingForInput = false;
            });
        }
        else
        {
            btn.onClick.AddListener(() => _waitingForInput = false);
        }

        while (_waitingForInput)
        {
            if (isWaitTarget)
            {
                EnsureWaitButtonReadyIfMyTurn(node.tutorialTargetId);
                bool waitReady = target != null && target.gameObject.activeInHierarchy &&
                                 (matchSession == null || (matchSession.IsMyTurn() && matchSession.SyncState == SyncStateValue.Idle && !IsEyeSequencePlaying()));
                if (!waitReady)
                {
                    if (tutorialButton != null && tutorialButton.activeSelf) tutorialButton.SetActive(false);
                    if (highlighter != null && highlighter.activeSelf) highlighter.SetActive(false);
                    if (_spotlight != null && _spotlight.IsVisible) _spotlight.Hide();
                    yield return null;
                    continue;
                }
            }

            if (target != null) PositionButtonHighlight(target);
            yield return null;
        }

        if (TutorialContext.IsGuidedBattleTutorial)
            HideOverlaysKeepBlocker();
        else
            HideAll();
    }

    // -------------------------------------------------------

    IEnumerator RunGuidedRightClickExtendedButton(PlotNode node)
    {
        EnsureBattleReferences();
        HideAll();
        blockerPanel.SetActive(true);

        TutorialTarget target = null;
        yield return StartCoroutine(WaitForReadyTarget(node.tutorialTargetId, node.targetWaitTimeout, t => target = t));

        if (target == null || inputReader == null)
        {
            Debug.LogError($"[PlotSequencer] GuidedRightClick: target '{node.tutorialTargetId}' " +
                           $"not found after {node.targetWaitTimeout}s.");
            yield break;
        }

        if (!string.IsNullOrEmpty(node.text))
            ShowDialog(node.text, ResolveDialogPositionForTarget(target), showContinueHint: false);

        PositionButtonHighlight(target);
        var btn = tutorialButton.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();

        _waitingForInput = true;

        Action onRightClick = () =>
        {
            if (!_waitingForInput) return;
            var buttonRect = tutorialButton.GetComponent<RectTransform>();
            Vector2 mousePos = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
            if ((buttonRect != null && RectTransformUtility.RectangleContainsScreenPoint(buttonRect, mousePos)) ||
                (target.RectTransform != null && RectTransformUtility.RectangleContainsScreenPoint(target.RectTransform, mousePos)))
            {
                Debug.Log($"[PlotSequencer] GuidedRightClick: right-click detected on target '{node.tutorialTargetId}'");
                target.ExtendedButton?.onRightClick?.Invoke();
                _waitingForInput = false;
            }
        };

        inputReader.OnRightClick += onRightClick;
        while (_waitingForInput)
        {
            if (target != null) PositionButtonHighlight(target);
            yield return null;
        }
        inputReader.OnRightClick -= onRightClick;
        HideAll();
    }

    IEnumerator RunGuidedLeftClickExtendedButton(PlotNode node)
    {
        EnsureBattleReferences();
        HideAll();
        blockerPanel.SetActive(true);

        TutorialTarget target = null;
        yield return StartCoroutine(WaitForReadyTarget(node.tutorialTargetId, node.targetWaitTimeout, t => target = t));

        if (target == null || inputReader == null)
        {
            Debug.LogError($"[PlotSequencer] GuidedLeftClick: target '{node.tutorialTargetId}' " +
                           $"not found after {node.targetWaitTimeout}s.");
            yield break;
        }

        if (!string.IsNullOrEmpty(node.text))
            ShowDialog(node.text, ResolveDialogPositionForTarget(target), showContinueHint: false);

        PositionButtonHighlight(target);
        var btn = tutorialButton.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();

        _waitingForInput = true;

        btn.onClick.AddListener(() =>
        {
            if (!_waitingForInput) return;
            Debug.Log($"[PlotSequencer] GuidedLeftClick: button click on target '{node.tutorialTargetId}'");
            target.ExtendedButton?.onLeftClick?.Invoke();
            _waitingForInput = false;
        });

        Action onLeftClick = () =>
        {
            if (!_waitingForInput) return;
            var buttonRect = tutorialButton.GetComponent<RectTransform>();
            Vector2 mousePos = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
            if ((buttonRect != null && RectTransformUtility.RectangleContainsScreenPoint(buttonRect, mousePos)) ||
                (target.RectTransform != null && RectTransformUtility.RectangleContainsScreenPoint(target.RectTransform, mousePos)))
            {
                Debug.Log($"[PlotSequencer] GuidedLeftClick: left-click detected on target '{node.tutorialTargetId}'");
                target.ExtendedButton?.onLeftClick?.Invoke();
                _waitingForInput = false;
            }
        };

        inputReader.OnLeftClick += onLeftClick;
        while (_waitingForInput)
        {
            if (target != null) PositionButtonHighlight(target);
            yield return null;
        }
        inputReader.OnLeftClick -= onLeftClick;
        HideAll();
    }
    // -------------------------------------------------------
    // GuidedCellClick - highlight a world-space grid cell
    // -------------------------------------------------------

    IEnumerator RunGuidedCellClick(PlotNode node)
    {
        EnsureBattleReferences();
        HideAll();
        blockerPanel.SetActive(true);

        // If UnitSelectedState.OnDecision already auto-locked this exact single-target cell
        // (e.g. self-buff Trinket/Class skills or single-ally Guard!/Heal!/Triage!), advance directly to Confirm.
        if (matchSession != null &&
            matchSession.isTargetLocked &&
            matchSession.currentPreviewCell.x == node.targetCell.x &&
            matchSession.currentPreviewCell.y == node.targetCell.y)
        {
            Debug.Log($"[PlotSequencer] GuidedCellClick on {node.targetCell} already auto-locked — advancing directly.");
            HideAll();
            yield break;
        }

        if (interactionSystem != null && interactionSystem.stateMachine != null &&
            (interactionSystem.stateMachine.currentState is not UnitSelectedState || (matchSession != null && matchSession.currentSkillId <= 0)) &&
            matchSession != null && matchSession.ownedReadyUnitIds != null && matchSession.ownedReadyUnitIds.Count > 0)
        {
            int uId = matchSession.selectedUnitId != -1 ? matchSession.selectedUnitId : matchSession.ownedReadyUnitIds[0];
            bool prevAllow = TutorialContext.AllowGuidedBoardInput;
            TutorialContext.AllowGuidedBoardInput = true;
            interactionSystem.stateMachine.GoToUnitSelected(uId);
            TutorialContext.AllowGuidedBoardInput = prevAllow;
        }

        yield return null;

        // Convert cell (x,y) to exact projected screen bounds (handles any camera zoom/aspect)
        var cam = gameCamera != null ? gameCamera : Camera.main;
        PositionWorldCellHighlight(node.targetCell, cam, out Vector2 centerScreen);

        if (!string.IsNullOrEmpty(node.text))
            ShowDialog(node.text, ResolveDialogPositionForScreenY(centerScreen.y), showContinueHint: false);

        // Wait for player to click the cell
        // The highlight button acts as the click proxy
        var btn = tutorialButton.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        _waitingForInput = true;
        btn.onClick.AddListener(() =>
        {
            // Fire the actual cell click in the game
            if (interactionSystem != null && interactionSystem.stateMachine != null)
            {
                // Guard: If state machine is not in UnitSelectedState, do not advance
                if (interactionSystem.stateMachine.currentState is not UnitSelectedState)
                {
                    Debug.LogWarning($"[PlotSequencer] GuidedCellClick on {node.targetCell} ignored - StateMachine is in {interactionSystem.stateMachine.currentState?.GetType().Name}, not UnitSelectedState.");
                    if (matchSession != null && matchSession.ownedReadyUnitIds != null && matchSession.ownedReadyUnitIds.Count > 0)
                    {
                        int uId = matchSession.selectedUnitId != -1 ? matchSession.selectedUnitId : matchSession.ownedReadyUnitIds[0];
                        bool prevAllow = TutorialContext.AllowGuidedBoardInput;
                        TutorialContext.AllowGuidedBoardInput = true;
                        interactionSystem.stateMachine.GoToUnitSelected(uId);
                        TutorialContext.AllowGuidedBoardInput = prevAllow;
                    }
                    else
                    {
                        return;
                    }
                }

                var targetCell = new Vector3Int(node.targetCell.x, node.targetCell.y, 0);
                interactionSystem.stateMachine.OnTileHover(targetCell);
                interactionSystem.HandleTileClick(targetCell);
                interactionSystem.stateMachine.OnTileHover(targetCell);

                if (matchSession != null && (!matchSession.isTargetLocked || matchSession.currentPreviewCell.x != node.targetCell.x || matchSession.currentPreviewCell.y != node.targetCell.y))
                {
                    Debug.LogWarning($"[PlotSequencer] GuidedCellClick on {targetCell} failed to lock target - remaining on current step.");
                    return;
                }
            }
            _waitingForInput = false;
        });

        while (_waitingForInput)
        {
            PositionWorldCellHighlight(node.targetCell, cam, out centerScreen);
            if (IsDialogVisible())
                PositionTextBoxAwayFrom(centerScreen.y);
            yield return null;
        }

        HideAll();
    }

    // -------------------------------------------------------
    // InspectCellClick - highlight a world-space grid cell,
    // fire HandleTileClick and advance immediately WITHOUT
    // requiring isTargetLocked (used for inspecting a unit
    // already standing on that cell, e.g. "view his loadout").
    // -------------------------------------------------------

    IEnumerator RunInspectCellClick(PlotNode node)
    {
        EnsureBattleReferences();
        HideAll();
        blockerPanel.SetActive(true);

        yield return null;

        var cam = gameCamera != null ? gameCamera : Camera.main;
        PositionWorldCellHighlight(node.targetCell, cam, out Vector2 centerScreen);

        if (!string.IsNullOrEmpty(node.text))
            ShowDialog(node.text, ResolveDialogPositionForScreenY(centerScreen.y), showContinueHint: false);

        var btn = tutorialButton.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        _waitingForInput = true;
        btn.onClick.AddListener(() =>
        {
            if (interactionSystem != null && interactionSystem.stateMachine != null)
            {
                if (interactionSystem.stateMachine.currentState is LockedInputState)
                    interactionSystem.ForceNoneStateForTutorial();

                var targetCell = new Vector3Int(node.targetCell.x, node.targetCell.y, 0);
                interactionSystem.stateMachine.OnTileHover(targetCell);
                interactionSystem.HandleTileClick(targetCell);
                Debug.Log($"[PlotSequencer] InspectCellClick: fired HandleTileClick on {targetCell}, advancing immediately.");
            }
            // Advance regardless - this node does NOT require isTargetLocked
            _waitingForInput = false;
        });

        while (_waitingForInput)
        {
            PositionWorldCellHighlight(node.targetCell, cam, out centerScreen);
            if (IsDialogVisible())
                PositionTextBoxAwayFrom(centerScreen.y);
            yield return null;
        }

        HideAll();
    }

    private void PositionWorldCellHighlight(Vector2Int cell, Camera cam, out Vector2 centerScreen)
    {
        EnsureSpotlight();

        Vector2 sizeScreen;
        if (!TutorialSpotlightView.TryComputeWorldCellScreenRect(cell, cam, out centerScreen, out sizeScreen))
        {
            Vector3 worldPos = new Vector3(cell.x + 0.5f, cell.y + 0.5f, 0f);
            Vector3 sp = cam != null ? cam.WorldToScreenPoint(worldPos) : worldPos;
            centerScreen = new Vector2(sp.x, sp.y);
            sizeScreen = new Vector2(96f, 96f);
        }

        var buttonRect = tutorialButton != null ? tutorialButton.GetComponent<RectTransform>() : null;
        if (buttonRect != null)
        {
            var parentRect = buttonRect.parent as RectTransform;
            if (parentRect != null &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, centerScreen, null, out Vector2 localPoint))
            {
                buttonRect.anchoredPosition = localPoint;
                float scaleX = parentRect.lossyScale.x > 0f ? parentRect.lossyScale.x : 1f;
                float scaleY = parentRect.lossyScale.y > 0f ? parentRect.lossyScale.y : 1f;
                buttonRect.sizeDelta = new Vector2(
                    Mathf.Max(48f, sizeScreen.x / scaleX),
                    Mathf.Max(48f, sizeScreen.y / scaleY));
            }
            else
            {
                buttonRect.position = new Vector3(centerScreen.x, centerScreen.y, 0f);
                buttonRect.sizeDelta = new Vector2(Mathf.Max(48f, sizeScreen.x), Mathf.Max(48f, sizeScreen.y));
            }
            buttonRect.pivot = new Vector2(0.5f, 0.5f);
            tutorialButton.SetActive(true);
        }

        if (_spotlight != null)
        {
            if (highlighter != null && highlighter.activeSelf)
                highlighter.SetActive(false);
            _spotlight.FocusWorldCell(cell, cam);
        }
        else if (highlighter != null)
        {
            var highlighterRect = highlighter.GetComponent<RectTransform>();
            if (highlighterRect != null)
            {
                highlighterRect.position = new Vector3(centerScreen.x, centerScreen.y, 0f);
                highlighterRect.sizeDelta = sizeScreen * 1.15f;
                highlighterRect.pivot = new Vector2(0.5f, 0.5f);
            }
            ShowHighlighter();
        }
    }

    // -------------------------------------------------------
    // GuidedDrag & GuidedDrop
    // -------------------------------------------------------

    IEnumerator RunGuidedDrag(PlotNode node)
    {
        bool hasNextDropNode = (_currentIndex + 1 < plot.nodes.Count) &&
                               (plot.nodes[_currentIndex + 1].type == PlotNodeType.GuidedDrop);

        HideAll();
        blockerPanel.SetActive(true);

        TutorialTarget target = null;
        yield return StartCoroutine(WaitForReadyTarget(node.tutorialTargetId, node.targetWaitTimeout, t => target = t));

        if (target == null)
        {
            Debug.LogError($"[PlotSequencer] GuidedDrag: target '{node.tutorialTargetId}' " +
                           $"not found after {node.targetWaitTimeout}s.");
            yield break;
        }

        _guidedDragSourceTarget = target;
        _guidedDragSourceContainer = target.GetComponentInParent<UnitContainer>();
        _guidedDragHandler = target.GetComponentInParent<UnitListDragHandler>();
        _guidedDragInProgress = false;
        _guidedDropCompleted = false;

        if (!string.IsNullOrEmpty(node.text))
            ShowDialog(node.text, ResolveDialogPositionForTarget(target), showContinueHint: false);

        PositionButtonHighlight(target);

        var btnProxy = EnsureDragProxy(tutorialButton);
        var blockerProxy = EnsureDragProxy(blockerPanel);

        Action<PointerEventData> onBeginDrag = (eventData) =>
        {
            if (!_waitingForInput) return;
            if (!IsPointerNearTarget(eventData.pressPosition, target) &&
                !IsPointerNearRect(eventData.pressPosition, tutorialButton != null ? tutorialButton.GetComponent<RectTransform>() : null))
                return;

            if (_guidedDragHandler != null)
            {
                _guidedDragHandler.BeginTutorialDrag(eventData);
                _guidedDragInProgress = true;
            }

            if (hasNextDropNode)
            {
                _waitingForInput = false;
            }
        };

        Action<PointerEventData> onDrag = (eventData) =>
        {
            if (_guidedDragInProgress && _guidedDragHandler != null)
                _guidedDragHandler.OnDrag(eventData);
        };

        Action<PointerEventData> onEndDrag = (eventData) =>
        {
            if (!_guidedDragInProgress) return;
            var hitSlot = _guidedDragHandler != null ? _guidedDragHandler.ResolveDropSlot(eventData) : null;
            _guidedDragHandler?.CancelDrag();
            _guidedDragInProgress = false;

            if (hitSlot != null && hitSlot.isFormationSlot && _guidedDragSourceContainer != null && !_guidedDragSourceContainer.isEmpty)
            {
                var sm = _guidedDragSourceContainer.StateMachine != null
                    ? _guidedDragSourceContainer.StateMachine
                    : FindAnyObjectByType<UnitListStateMachine>();
                if (sm != null)
                {
                    sm.PlaceListItemIntoSlot(_guidedDragSourceContainer, hitSlot);
                    _guidedDropCompleted = true;
                    _waitingForInput = false;
                }
            }
        };

        BindDragProxies(btnProxy, blockerProxy, onBeginDrag, onDrag, onEndDrag);

        var btn = tutorialButton.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() =>
        {
            if (hasNextDropNode)
                _waitingForInput = false;
        });

        _waitingForInput = true;
        while (_waitingForInput)
        {
            if (!_guidedDragInProgress && target != null)
                PositionButtonHighlight(target);
            yield return null;
        }

        if (!hasNextDropNode)
        {
            ClearDragProxies(btnProxy, blockerProxy);
            HideAll();
        }
    }

    IEnumerator RunGuidedDrop(PlotNode node)
    {
        if (_guidedDropCompleted)
        {
            _guidedDropCompleted = false;
            yield return StartCoroutine(WaitForUnitListIdle());
            ClearDragProxies(
                tutorialButton != null ? tutorialButton.GetComponent<TutorialDragProxy>() : null,
                blockerPanel != null ? blockerPanel.GetComponent<TutorialDragProxy>() : null);
            HideAll();
            yield break;
        }

        if (blockerPanel != null) blockerPanel.SetActive(true);
        if (tutorialButton != null) tutorialButton.SetActive(true);

        TutorialTarget dropTarget = null;
        yield return StartCoroutine(WaitForReadyTarget(node.tutorialTargetId, node.targetWaitTimeout, t => dropTarget = t));

        if (dropTarget == null)
        {
            Debug.LogError($"[PlotSequencer] GuidedDrop: target '{node.tutorialTargetId}' " +
                           $"not found after {node.targetWaitTimeout}s.");
            _guidedDragHandler?.CancelDrag();
            _guidedDragInProgress = false;
            HideAll();
            yield break;
        }

        if (!string.IsNullOrEmpty(node.text))
            ShowDialog(node.text, ResolveDialogPositionForTarget(dropTarget), showContinueHint: false);

        PositionButtonHighlight(dropTarget);

        var btnProxy = EnsureDragProxy(tutorialButton);
        var blockerProxy = EnsureDragProxy(blockerPanel);

        Action<UnitContainer> completeDropIntoSlot = (preferredSlot) =>
        {
            if (!_waitingForInput) return;

            UnitContainer slotContainer = preferredSlot != null
                ? preferredSlot
                : (dropTarget != null ? dropTarget.GetComponentInParent<UnitContainer>() : null);

            if (_guidedDragSourceContainer == null || _guidedDragSourceContainer.isEmpty)
            {
                var ulm = FindAnyObjectByType<UnitListManager>();
                if (ulm != null && ulm.unitListItems != null)
                    _guidedDragSourceContainer = ulm.unitListItems.Find(u => u != null && !u.isEmpty);
            }

            if (slotContainer != null && slotContainer.isFormationSlot &&
                _guidedDragSourceContainer != null && !_guidedDragSourceContainer.isEmpty)
            {
                var sm = _guidedDragSourceContainer.StateMachine != null
                    ? _guidedDragSourceContainer.StateMachine
                    : FindAnyObjectByType<UnitListStateMachine>();
                if (sm != null)
                {
                    sm.PlaceListItemIntoSlot(_guidedDragSourceContainer, slotContainer);
                    _guidedDropCompleted = true;
                    _waitingForInput = false;
                }
            }
        };

        Action<PointerEventData> onBeginDrag = (eventData) =>
        {
            if (!_waitingForInput || _guidedDragInProgress) return;
            if (_guidedDragSourceTarget != null && IsPointerNearTarget(eventData.pressPosition, _guidedDragSourceTarget))
            {
                if (_guidedDragHandler != null)
                {
                    _guidedDragHandler.BeginTutorialDrag(eventData);
                    _guidedDragInProgress = true;
                }
            }
        };

        Action<PointerEventData> onDrag = (eventData) =>
        {
            if (_guidedDragInProgress && _guidedDragHandler != null)
                _guidedDragHandler.OnDrag(eventData);
        };

        Action<PointerEventData> onEndDrag = (eventData) =>
        {
            if (!_guidedDragInProgress) return;

            UnitContainer hitSlot = _guidedDragHandler != null ? _guidedDragHandler.ResolveDropSlot(eventData) : null;
            if (hitSlot == null && dropTarget != null && IsPointerNearTarget(eventData.position, dropTarget))
                hitSlot = dropTarget.GetComponentInParent<UnitContainer>();

            _guidedDragHandler?.CancelDrag();
            _guidedDragInProgress = false;

            if (hitSlot != null && hitSlot.isFormationSlot)
            {
                completeDropIntoSlot(hitSlot);
            }
        };

        BindDragProxies(btnProxy, blockerProxy, onBeginDrag, onDrag, onEndDrag);

        var btn = tutorialButton.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() => completeDropIntoSlot(null));

        _waitingForInput = true;
        while (_waitingForInput)
        {
            if (dropTarget != null)
                PositionButtonHighlight(dropTarget);
            yield return null;
        }

        ClearDragProxies(btnProxy, blockerProxy);
        yield return StartCoroutine(WaitForUnitListIdle());
        HideAll();
    }

    private IEnumerator WaitForUnitListIdle()
    {
        yield return null;
        var ulm = FindAnyObjectByType<UnitListManager>();
        float waited = 0f;
        while (ulm != null && ulm.IsBusy && waited < 5f)
        {
            waited += Time.deltaTime;
            yield return null;
        }
        yield return null;
        Canvas.ForceUpdateCanvases();
    }

    private static TutorialDragProxy EnsureDragProxy(GameObject go)
    {
        if (go == null) return null;
        var proxy = go.GetComponent<TutorialDragProxy>();
        if (proxy == null)
            proxy = go.AddComponent<TutorialDragProxy>();
        return proxy;
    }

    private static void BindDragProxies(
        TutorialDragProxy a,
        TutorialDragProxy b,
        Action<PointerEventData> onBegin,
        Action<PointerEventData> onDrag,
        Action<PointerEventData> onEnd)
    {
        if (a != null) a.Bind(onBegin, onDrag, onEnd);
        if (b != null) b.Bind(onBegin, onDrag, onEnd);
    }

    private static void ClearDragProxies(TutorialDragProxy a, TutorialDragProxy b)
    {
        if (a != null) a.Clear();
        if (b != null) b.Clear();
    }

    private bool IsPointerNearTarget(Vector2 screenPos, TutorialTarget target)
    {
        if (target == null || target.RectTransform == null) return false;
        CalculateScreenRect(target, out Vector2 center, out Vector2 size);
        Vector2 half = (size * 0.5f) + new Vector2(24f, 24f);
        return Mathf.Abs(screenPos.x - center.x) <= half.x &&
               Mathf.Abs(screenPos.y - center.y) <= half.y;
    }

    private static bool IsPointerNearRect(Vector2 screenPos, RectTransform rect)
    {
        if (rect == null) return false;
        return RectTransformUtility.RectangleContainsScreenPoint(rect, screenPos, null);
    }

    // -------------------------------------------------------
    // CompleteAndExit - final button, no real button onClick copied
    // -------------------------------------------------------

    IEnumerator RunCompleteAndExit(PlotNode node)
    {
        HideOverlaysKeepBlocker();

        if (blockerPanel != null)
            blockerPanel.SetActive(true);

        if (ContainsInteractiveBattleNodes(plot) || matchSession != null)
            yield return StartCoroutine(WaitForFinalBattleResolution());

        if (string.IsNullOrEmpty(node.tutorialTargetId))
        {
            // Case 1: node.text has content -> player must actively click Next (elevated above blocker) to confirm!
            if (!string.IsNullOrEmpty(node.text))
            {
                ShowDialog(node.text, DialogPosition.Bottom, showContinueHint: true);

                UnityEngine.Events.UnityAction completeAction = () =>
                {
                    if (!_waitingForInput) return;
                    if (_dialogBox != null && _dialogBox.TryFastForwardTypewriter())
                        return;
                    HideAll();
                    _waitingForInput = false;
                    _onComplete?.Invoke();
                };

                _waitingForInput = true;
                BindDialogPanelClick(completeAction);

                if (nextButton != null)
                {
                    var nbImg = nextButton.GetComponent<Image>();
                    if (nbImg != null)
                        nbImg.color = new Color(0f, 0f, 0f, 0f);

                    nextButton.gameObject.SetActive(true);

                    // Ensure nextButton CanvasGroup is interactive and click-blocking (transparent)
                    var nbCanvasGroup = nextButton.GetComponent<CanvasGroup>();
                    if (nbCanvasGroup != null)
                    {
                        nbCanvasGroup.interactable = true;
                        nbCanvasGroup.blocksRaycasts = true;
                    }

                    // Ensure nextButton Canvas is elevated above blockerPanel (1000) and dialogBox (1005)
                    var nbCanvas = nextButton.GetComponent<Canvas>();
                    if (nbCanvas != null)
                    {
                        nbCanvas.overrideSorting = true;
                        nbCanvas.sortingOrder = 1006;
                    }

                    nextButton.onClick.RemoveAllListeners();
                    nextButton.onClick.AddListener(completeAction);

                    // Wait for player to actively click (NO auto-timeout cutoff!)
                    while (_waitingForInput)
                    {
                        yield return null;
                    }
                }
                else
                {
                    // Fallback to tutorialButton if nextButton reference is missing
                    tutorialButton.SetActive(true);
                    var btn = tutorialButton.GetComponent<Button>();
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(completeAction);

                    while (_waitingForInput)
                    {
                        yield return null;
                    }
                }
            }
            else
            {
                // Case 2: No text and no tutorialTargetId -> auto-advance after delay
                float delayTime = node.delay > 0 ? node.delay : 1.0f;
                yield return new WaitForSeconds(delayTime);
                HideAll();
                _onComplete?.Invoke();
            }
        }
        else
        {
            TutorialTarget target = null;
            yield return StartCoroutine(WaitForReadyTarget(node.tutorialTargetId, node.targetWaitTimeout, t => target = t));

            if (target == null)
            {
                Debug.LogError($"[PlotSequencer] CompleteAndExit: target '{node.tutorialTargetId}' " +
                               $"not found after {node.targetWaitTimeout}s.");
                yield break;
            }

            if (!string.IsNullOrEmpty(node.text))
                ShowDialog(node.text, ResolveDialogPositionForTarget(target), showContinueHint: false);

            PositionButtonHighlight(target);

            var btn = tutorialButton.GetComponent<Button>();
            bool buttonClicked = false;
            btn.onClick.RemoveAllListeners();
            if (target.Button != null)
            {
                var persistent = target.Button.onClick;
                btn.onClick.AddListener(() => persistent.Invoke());
            }
            btn.onClick.AddListener(() =>
            {
                HideAll();
                buttonClicked = true;
                _onComplete?.Invoke();
            });

            while (!buttonClicked)
            {
                if (target != null) PositionButtonHighlight(target);
                yield return null;
            }
        }
    }

    // -------------------------------------------------------
    // AutoAdvance
    // -------------------------------------------------------

    IEnumerator RunAutoAdvance(PlotNode node)
    {
        if (TutorialContext.IsGuidedBattleTutorial)
        {
            HideOverlaysKeepBlocker();
            if (blockerPanel != null)
                blockerPanel.SetActive(true);
            EnsureBattleReferences();
            interactionSystem?.ForceLockedInputState();

            // WaitForBattleUIStable already waited for snapshot/eye/turn completion;
            // keep only a brief visual beat instead of multi-second dead pauses.
            float briefDelay = Mathf.Clamp(node.delay, 0f, 0.35f);
            if (briefDelay > 0f)
                yield return new WaitForSeconds(briefDelay);
            yield break;
        }

        HideAll();
        if (node.delay > 0f)
            yield return new WaitForSeconds(node.delay);
    }

    // -------------------------------------------------------
    // ReleaseToFreePlay - hand full tactical control to player vs AI
    // -------------------------------------------------------

    IEnumerator RunReleaseToFreePlay(PlotNode node)
    {
        HideAll();

        if (!string.IsNullOrEmpty(node.text))
        {
            ShowDialog(node.text, DialogPosition.Bottom, showContinueHint: false);
            float showDuration = node.delay > 0f ? node.delay : 3.5f;
            yield return new WaitForSeconds(showDuration);
            HideAll();
        }

        TutorialContext.ReleaseToFreePlay();
        EnsureBattleReferences();
        if (blockerPanel != null)
            blockerPanel.SetActive(false);
        if (interactionSystem != null)
        {
            if (matchSession == null || matchSession.SyncState == SyncStateValue.Idle)
                interactionSystem.ForceNoneState();
            else
                interactionSystem.PromiseUnlock();
        }
        Debug.Log("[PlotSequencer] Tutorial released control to free tactical combat vs AI.");
        _onReleasedToFreePlay?.Invoke();
    }

    // -------------------------------------------------------
    // WaitForEvent - Open real tactical agency (with optional soft spotlight) until event fires
    // -------------------------------------------------------

    private const float HintDelay = 10f;

    IEnumerator RunWaitForEvent(PlotNode node)
    {
        EnsureBattleReferences();
        HideAll();

        if (string.IsNullOrEmpty(node.waitEventId))
            yield break;

        // Open real tactical board & HUD controls cleanly while keeping tutorial plot listening
        TutorialContext.AllowGuidedBoardInput = true;
        EnsureSpotlight();
        if (blockerPanel != null)
            blockerPanel.SetActive(false);
        if (tutorialButton != null)
            tutorialButton.SetActive(false);
        if (nextButton != null)
            nextButton.gameObject.SetActive(false);

        if (interactionSystem != null)
        {
            if (interactionSystem.stateMachine?.currentState is LockedInputState ||
                node.waitEventId == PlotEventIds.WaitPressed ||
                node.waitEventId == PlotEventIds.UnitSelected)
            {
                interactionSystem.ForceNoneStateForTutorial();
            }
            else if (interactionSystem.stateMachine?.currentState is UnitSelectedState &&
                     matchSession != null &&
                     matchSession.selectedUnitId > 0 &&
                     matchSession.currentSkillId <= 0)
            {
                // Re-enter UnitSelectedState with AllowGuidedBoardInput=true so AutoSelectSkill draws blue Move tiles!
                interactionSystem.stateMachine.GoToUnitSelected(matchSession.selectedUnitId);
            }
        }

        TutorialTarget softTarget = null;
        if (node.softHighlightOnly && !string.IsNullOrEmpty(node.tutorialTargetId))
            softTarget = TutorialTargetRegistry.Get(node.tutorialTargetId);

        TutorialTarget secondarySoftTarget = null;
        if (node.softHighlightOnly && !string.IsNullOrEmpty(node.secondaryTutorialTargetId))
            secondarySoftTarget = TutorialTargetRegistry.Get(node.secondaryTutorialTargetId);

        bool hasSoftCell = node.softHighlightOnly && string.IsNullOrEmpty(node.tutorialTargetId) &&
                           (node.targetCell.x != 0 || node.targetCell.y != 0 || node.hasSecondaryTargetCell || node.waitEventId == PlotEventIds.MoveUsed || node.waitEventId == PlotEventIds.UnitKilled);

        if (!string.IsNullOrEmpty(node.text))
        {
            DialogPosition pos = DialogPosition.Top;
            if (node.waitEventId == PlotEventIds.UnitSelected)
                pos = DialogPosition.Bottom;
            else if (softTarget != null)
                pos = ResolveDialogPositionForTarget(softTarget);
            ShowDialog(node.text, pos, showContinueHint: false);
        }

        bool eventReceived = false;
        float quiet = 0f; // seconds without any player action, only counted while it is the player's turn
        bool hintShown = false;
        Action<PlotEvent> onEvent = evt =>
        {
            if (eventReceived) return;
            if (evt.EventId == node.waitEventId || evt.EventId == PlotEventIds.BattleWon)
                eventReceived = true;
            quiet = 0f;
            if (hintShown)
            {
                hintShown = false;
                HideAll();
            }
        };

        PlotDirector.OnEvent += onEvent;
        var cam = gameCamera != null ? gameCamera : Camera.main;

        while (!eventReceived && !TutorialContext.HasBattleEnded)
        {
            // Keep input unlocked whenever sync settles back to Idle during this open step
            if (matchSession != null &&
                matchSession.SyncState == SyncStateValue.Idle &&
                !IsEyeSequencePlaying() &&
                interactionSystem != null &&
                interactionSystem.stateMachine?.currentState is LockedInputState)
            {
                interactionSystem.ForceNoneStateForTutorial();
            }

            if (!string.IsNullOrEmpty(node.hintText) && matchSession != null &&
                matchSession.SyncState == SyncStateValue.Idle && matchSession.Timeline.isPaused && matchSession.IsMyTurn())
            {
                quiet += Time.deltaTime;
                if (!hintShown && quiet >= HintDelay)
                {
                    hintShown = true;
                    ShowDialog(node.hintText, DialogPosition.Top);
                }
                if (hintShown && quiet >= HintDelay * 2f && _spotlight != null && node.spotlightTiles != null && node.spotlightTiles.Length > 0)
                    _spotlight.FocusWorldCells(node.spotlightTiles, cam);
            }

            if (node.softHighlightOnly && _spotlight != null)
            {
                if (softTarget == null && !string.IsNullOrEmpty(node.tutorialTargetId))
                    softTarget = TutorialTargetRegistry.Get(node.tutorialTargetId);
                if (secondarySoftTarget == null && !string.IsNullOrEmpty(node.secondaryTutorialTargetId))
                    secondarySoftTarget = TutorialTargetRegistry.Get(node.secondaryTutorialTargetId);

                if (node.waitEventId == PlotEventIds.UnitSelected)
                {
                    // Dual-Spotlight BOTH selection methods simultaneously:
                    //   1) Ready Queue portrait (Unit1)  AND  2) The unit's live board cell!
                    TutorialTarget rqTarget = softTarget ?? TutorialTargetRegistry.Get("Unit1");
                    Vector2Int unitCell = node.hasSecondaryTargetCell ? node.secondaryTargetCell : node.targetCell;
                    if (TryGetPrimaryReadyPlayerUnitCell(out Vector2Int liveCell))
                        unitCell = liveCell;

                    if (rqTarget != null && rqTarget.gameObject.activeInHierarchy)
                        _spotlight.FocusTargetAndWorldCell(rqTarget, unitCell, cam);
                    else
                        _spotlight.FocusWorldCell(unitCell, cam);

                    if (_dialogBox != null && _dialogBox.IsVisible)
                        _dialogBox.SetPosition(DialogPosition.Bottom);
                }
                else if (node.waitEventId == PlotEventIds.MoveUsed)
                {
                    // Reactive 3-State Assistant during open Move step:
                    //   State A: Unit deselected -> dual-spotlight Ready Queue (Unit1) + Unit board cell!
                    //   State B: Move tile locked -> spotlight ConfirmButton!
                    //   State C: Unit selected, choosing tile -> soft-spotlight suggested tactical setup tile(s)!
                    if (matchSession != null && matchSession.selectedUnitId <= 0)
                    {
                        TutorialTarget rqTarget = TutorialTargetRegistry.Get("Unit1");
                        if (TryGetPrimaryReadyPlayerUnitCell(out Vector2Int liveCell))
                        {
                            if (rqTarget != null && rqTarget.gameObject.activeInHierarchy)
                                _spotlight.FocusTargetAndWorldCell(rqTarget, liveCell, cam);
                            else
                                _spotlight.FocusWorldCell(liveCell, cam);
                        }
                        if (_dialogBox != null && _dialogBox.IsVisible)
                            _dialogBox.SetPosition(DialogPosition.Bottom);
                    }
                    else if (matchSession != null && matchSession.isTargetLocked)
                    {
                        TutorialTarget confirmTarget = TutorialTargetRegistry.Get("ConfirmButton");
                        if (confirmTarget != null && confirmTarget.gameObject.activeInHierarchy)
                            _spotlight.FocusTarget(confirmTarget, cam);
                        if (_dialogBox != null && _dialogBox.IsVisible)
                            _dialogBox.SetPosition(DialogPosition.Top);
                    }
                    else
                    {
                        if (_dialogBox != null && _dialogBox.IsVisible)
                            _dialogBox.SetPosition(DialogPosition.Top);

                        if (node.hasSecondaryTargetCell)
                            _spotlight.FocusDualWorldCells(node.targetCell, node.secondaryTargetCell, cam);
                        else if (hasSoftCell)
                            _spotlight.FocusWorldCell(node.targetCell, cam);
                    }
                }
                else if (softTarget != null && softTarget.gameObject.activeInHierarchy)
                {
                    if (secondarySoftTarget != null && secondarySoftTarget.gameObject.activeInHierarchy)
                        _spotlight.FocusDualTargets(softTarget, secondarySoftTarget, cam);
                    else if (node.hasSecondaryTargetCell)
                        _spotlight.FocusTargetAndWorldCell(softTarget, node.secondaryTargetCell, cam);
                    else
                        _spotlight.FocusTarget(softTarget, cam);
                }
                else if (softTarget != null)
                {
                    _spotlight.Hide(); // e.g. a skill slot while no unit is selected
                }
                else if (hasSoftCell)
                {
                    if (node.hasSecondaryTargetCell)
                    {
                        _spotlight.FocusDualWorldCells(node.targetCell, node.secondaryTargetCell, cam);
                    }
                    else
                    {
                        var cellUnit = matchSession != null ? matchSession.GetUnitDataAt(new Vector3Int(node.targetCell.x, node.targetCell.y, 0)) : null;
                        bool allyArrivedForAttack = node.waitEventId == PlotEventIds.UnitDamaged && cellUnit != null && matchSession.IsMyUnit(cellUnit.Id);
                        if (allyArrivedForAttack)
                            _spotlight.Hide();
                        else
                            _spotlight.FocusWorldCell(node.targetCell, cam);
                    }
                }
            }

            yield return null;
        }

        PlotDirector.OnEvent -= onEvent;
        TutorialContext.AllowGuidedBoardInput = false;
        HideAll();

        // Wait cleanly for any in-flight resolve animation / next Ghost Pause instant to settle
        if (!TutorialContext.HasBattleEnded && matchSession != null)
        {
            if (node.waitEventId == PlotEventIds.WaitPressed)
            {
                _tokenAtLastDecision = matchSession.CurrentToken;
                _instantAtLastWaitDecision = matchSession.Timeline.currentInstant;
                _awaitNextPausedInstantAfterWait = true;
                yield return StartCoroutine(WaitForBattleUIStable());
            }
            else
            {
                float settleWait = 0f;
                while (settleWait < 5f && (matchSession.SyncState != SyncStateValue.Idle || matchSession.IsSceneSyncing))
                {
                    settleWait += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
        }
    }

    // -------------------------------------------------------
    // Helpers
    // -------------------------------------------------------

    private readonly Vector3[] _corners = new Vector3[4];

    private void CalculateScreenRect(TutorialTarget target, out Vector2 centerScreen, out Vector2 sizeScreen)
    {
        var targetRect = target.RectTransform;
        targetRect.GetWorldCorners(_corners);

        Canvas targetCanvas = target.GetComponentInParent<Canvas>();
        Camera targetCam = (targetCanvas != null && targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? (targetCanvas.worldCamera != null ? targetCanvas.worldCamera : (gameCamera != null ? gameCamera : Camera.main))
            : null;

        Vector2 minScreen = RectTransformUtility.WorldToScreenPoint(targetCam, _corners[0]);
        Vector2 maxScreen = minScreen;
        for (int i = 1; i < 4; i++)
        {
            Vector2 sp = RectTransformUtility.WorldToScreenPoint(targetCam, _corners[i]);
            minScreen = Vector2.Min(minScreen, sp);
            maxScreen = Vector2.Max(maxScreen, sp);
        }

        centerScreen = (minScreen + maxScreen) * 0.5f;
        sizeScreen = new Vector2(Mathf.Abs(maxScreen.x - minScreen.x), Mathf.Abs(maxScreen.y - minScreen.y));
    }

    void PositionButtonHighlight(TutorialTarget target)
    {
        if (target == null || target.RectTransform == null) return;
        EnsureSpotlight();
        RebuildTargetLayout(target);

        var buttonRect = tutorialButton.GetComponent<RectTransform>();
        var parentRect = buttonRect.parent as RectTransform;

        CalculateScreenRect(target, out Vector2 centerScreen, out Vector2 sizeScreen);

        if (parentRect != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, centerScreen, null, out Vector2 localPoint))
        {
            buttonRect.anchoredPosition = localPoint;

            float scaleX = parentRect.lossyScale.x > 0 ? parentRect.lossyScale.x : 1f;
            float scaleY = parentRect.lossyScale.y > 0 ? parentRect.lossyScale.y : 1f;
            Vector2 canvasSize = new Vector2(sizeScreen.x / scaleX, sizeScreen.y / scaleY);

            buttonRect.sizeDelta = canvasSize;

            if (_spotlight == null && highlighter != null)
            {
                var highlighterRect = highlighter.GetComponent<RectTransform>();
                highlighterRect.anchoredPosition = localPoint;
                highlighterRect.sizeDelta = canvasSize * highlighterScaleMultiplier + highlighterExtraPadding;
                highlighterRect.pivot = new Vector2(0.5f, 0.5f);
            }
        }
        else
        {
            buttonRect.position = target.RectTransform.position;
            buttonRect.sizeDelta = target.RectTransform.rect.size;

            if (_spotlight == null && highlighter != null)
            {
                var highlighterRect = highlighter.GetComponent<RectTransform>();
                highlighterRect.position = target.RectTransform.position;
                highlighterRect.sizeDelta = target.RectTransform.rect.size * highlighterScaleMultiplier + highlighterExtraPadding;
                highlighterRect.pivot = new Vector2(0.5f, 0.5f);
            }
        }

        buttonRect.pivot = new Vector2(0.5f, 0.5f);
        tutorialButton.SetActive(true);

        if (_spotlight != null)
        {
            if (highlighter != null && highlighter.activeSelf)
                highlighter.SetActive(false);
            _spotlight.FocusTarget(target, gameCamera);
        }
        else
        {
            ShowHighlighter();
        }

        // Move textbox away from target if it's visible
        if (IsDialogVisible())
            PositionTextBoxAwayFrom(centerScreen.y);
    }

    void PositionTargetHighlight(TutorialTarget target)
    {
        if (target == null || target.RectTransform == null) return;
        EnsureSpotlight();
        RebuildTargetLayout(target);

        CalculateScreenRect(target, out Vector2 centerScreen, out Vector2 sizeScreen);

        if (_spotlight != null)
        {
            if (highlighter != null && highlighter.activeSelf)
                highlighter.SetActive(false);
            _spotlight.FocusTarget(target, gameCamera);
        }
        else if (highlighter != null)
        {
            var highlighterRect = highlighter.GetComponent<RectTransform>();
            var parentRect = highlighterRect.parent as RectTransform;

            if (parentRect != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, centerScreen, null, out Vector2 localPoint))
            {
                highlighterRect.anchoredPosition = localPoint;

                float scaleX = parentRect.lossyScale.x > 0 ? parentRect.lossyScale.x : 1f;
                float scaleY = parentRect.lossyScale.y > 0 ? parentRect.lossyScale.y : 1f;
                Vector2 canvasSize = new Vector2(sizeScreen.x / scaleX, sizeScreen.y / scaleY);

                highlighterRect.sizeDelta = canvasSize * highlighterScaleMultiplier + highlighterExtraPadding;
            }
            else
            {
                highlighterRect.position = target.RectTransform.position;
                highlighterRect.sizeDelta = target.RectTransform.rect.size * highlighterScaleMultiplier + highlighterExtraPadding;
            }

            highlighterRect.pivot = new Vector2(0.5f, 0.5f);
            ShowHighlighter();
        }

        if (IsDialogVisible())
            PositionTextBoxAwayFrom(centerScreen.y);
    }

    void PositionTextBoxAwayFrom(RectTransform targetRect)
    {
        if (targetRect == null) return;
        PositionTextBoxAwayFrom(targetRect.position.y);
    }

    void PositionTextBoxAwayFrom(float targetScreenY)
    {
        if (_dialogBox != null)
        {
            if (_dialogBox.IsVisible)
                _dialogBox.SetPosition(ResolveDialogPositionForScreenY(targetScreenY));
            return;
        }

        if (textBoxPanel == null) return;
        var textRect = textBoxPanel.GetComponent<RectTransform>();
        if (textRect == null) return;

        float screenMid = Screen.height / 2f;
        bool placeAtTop = targetScreenY < screenMid;

        // When placed at the top, shift slightly left and narrow width so it clears Skip Scene / Exit to Map at top-right.
        // When placed at the bottom, raise Y slightly and shift slightly right so it clears the Unit Info panel at bottom-left.
        if (placeAtTop)
        {
            textRect.sizeDelta = new Vector2(-620f, 305f);
            textRect.anchoredPosition = new Vector2(-70f, 265f);
        }
        else
        {
            textRect.sizeDelta = new Vector2(-560f, 310f);
            textRect.anchoredPosition = new Vector2(45f, -268f);
        }

        NormalizeDialogueTextLayout();
    }

    private void ApplyDefaultBottomTextBoxLayout()
    {
        if (textBoxPanel == null) return;
        var textRect = textBoxPanel.GetComponent<RectTransform>();
        if (textRect == null) return;
        textRect.sizeDelta = new Vector2(-560f, 310f);
        textRect.anchoredPosition = new Vector2(45f, -268f);
        NormalizeDialogueTextLayout();
    }

    private void NormalizeDialogueTextLayout()
    {
        if (dialogueText == null) return;
        var dlgRect = dialogueText.rectTransform;
        if (dlgRect != null)
        {
            dlgRect.anchorMin = new Vector2(0f, 0f);
            dlgRect.anchorMax = new Vector2(1f, 1f);
            dlgRect.pivot = new Vector2(0.5f, 0.5f);
            dlgRect.offsetMin = new Vector2(88f, 26f);
            dlgRect.offsetMax = new Vector2(-88f, -76f);
        }

        dialogueText.enableAutoSizing = true;
        dialogueText.fontSizeMin = 20f;
        dialogueText.fontSizeMax = 42f;
        dialogueText.textWrappingMode = TextWrappingModes.Normal;
        dialogueText.overflowMode = TextOverflowModes.Ellipsis;
        dialogueText.color = Color.white;
    }

    void HideOverlaysKeepBlocker()
    {
        if (nextButton != null) nextButton.gameObject.SetActive(false);
        if (skipButton != null) skipButton.gameObject.SetActive(false);
        HideDialog();
        if (tutorialButton != null) tutorialButton.SetActive(false);
        if (highlighter != null) highlighter.SetActive(false);
        if (_spotlight != null) _spotlight.Hide();
        if (_slideOverlayRoot != null) _slideOverlayRoot.SetActive(false);
    }

    void HideAll()
    {
        HideOverlaysKeepBlocker();
        if (blockerPanel != null) blockerPanel.SetActive(false);
    }

    private void ShowSlideIfPresent(PlotNode node)
    {
        if (node == null || (string.IsNullOrEmpty(node.slideId) && node.slideSprite == null))
        {
            if (_slideOverlayRoot != null) _slideOverlayRoot.SetActive(false);
            return;
        }

        EnsureSlideOverlayCreated();
        if (_slideOverlayRoot == null) return;

        Sprite resolvedSprite = node.slideSprite;
        if (resolvedSprite == null && !string.IsNullOrEmpty(node.slideId))
        {
            resolvedSprite = Resources.Load<Sprite>($"StorySlides/{node.slideId}")
                          ?? Resources.Load<Sprite>(node.slideId);
        }

        if (_slideBackdropImage != null)
        {
            _slideBackdropImage.sprite = resolvedSprite;
            _slideBackdropImage.color = resolvedSprite != null
                ? Color.white
                : new Color(0.06f, 0.05f, 0.09f, 0.94f);
            _slideBackdropImage.preserveAspect = false;
        }

        if (_slidePlaceholderLabel != null)
        {
            bool showPlaceholder = resolvedSprite == null && !string.IsNullOrEmpty(node.slideId);
            _slidePlaceholderLabel.gameObject.SetActive(showPlaceholder);
            if (showPlaceholder)
            {
                _slidePlaceholderLabel.text = $"[ Illustration Placeholder: {node.slideId} ]";
            }
        }

        _slideOverlayRoot.SetActive(true);
    }

    private void EnsureSlideOverlayCreated()
    {
        if (_slideOverlayRoot != null) return;

        Transform parentCanvasTransform = textBoxPanel != null ? textBoxPanel.transform.parent : transform;
        _slideOverlayRoot = new GameObject("VN_SlideOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer), typeof(Image));
        _slideOverlayRoot.transform.SetParent(parentCanvasTransform, false);

        var rt = _slideOverlayRoot.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var slideCanvas = _slideOverlayRoot.GetComponent<Canvas>();
        slideCanvas.overrideSorting = true;
        slideCanvas.sortingOrder = 1001;

        _slideBackdropImage = _slideOverlayRoot.GetComponent<Image>();
        _slideBackdropImage.raycastTarget = false;
        _slideBackdropImage.color = new Color(0.06f, 0.05f, 0.09f, 0.94f);

        var labelObj = new GameObject("SlidePlaceholderLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelObj.transform.SetParent(_slideOverlayRoot.transform, false);
        var labelRt = labelObj.GetComponent<RectTransform>();
        labelRt.anchorMin = new Vector2(0.5f, 0.62f);
        labelRt.anchorMax = new Vector2(0.5f, 0.62f);
        labelRt.sizeDelta = new Vector2(900f, 80f);
        labelRt.anchoredPosition = Vector2.zero;

        _slidePlaceholderLabel = labelObj.GetComponent<TextMeshProUGUI>();
        TMP_FontAsset slideFont = (_dialogBox != null && _dialogBox.BodyText != null && _dialogBox.BodyText.font != null)
            ? _dialogBox.BodyText.font
            : (dialogueText != null ? dialogueText.font : null);
        if (slideFont != null)
            _slidePlaceholderLabel.font = slideFont;
        _slidePlaceholderLabel.fontSize = 26f;
        _slidePlaceholderLabel.alignment = TextAlignmentOptions.Center;
        _slidePlaceholderLabel.color = new Color(0.85f, 0.76f, 0.55f, 0.85f);
        _slidePlaceholderLabel.raycastTarget = false;

        _slideOverlayRoot.SetActive(false);
    }

    public void EnqueueNonBlockingTip(string message, float duration = 4.2f)
    {
        if (string.IsNullOrEmpty(message) || TutorialContext.HasBattleEnded)
            return;

        foreach (var queued in _nonBlockingTipQueue)
        {
            if (queued.text == message)
                return;
        }

        _nonBlockingTipQueue.Enqueue((message, Mathf.Clamp(duration, 2.5f, 8f)));
        if (_nonBlockingTipRoutine == null && isActiveAndEnabled)
            _nonBlockingTipRoutine = StartCoroutine(ProcessNonBlockingTipQueue());
    }

    private IEnumerator ProcessNonBlockingTipQueue()
    {
        while (_nonBlockingTipQueue.Count > 0 && !TutorialContext.HasBattleEnded)
        {
            // Never interrupt a blocking PlotConfig sequence
            while (_plotRunning && !TutorialContext.HasBattleEnded)
                yield return null;

            if (TutorialContext.HasBattleEnded)
                break;

            var (msg, dur) = _nonBlockingTipQueue.Dequeue();
            EnsureBattleReferences();
            ShowDialog(msg, ResolveDefaultDialogPosition(), showContinueHint: false, title: "Commander Reinhardt");

            bool dismissedEarly = false;
            BindDialogPanelClick(() =>
            {
                if (_dialogBox != null && _dialogBox.TryFastForwardTypewriter())
                    return;
                dismissedEarly = true;
            });

            while (!dismissedEarly && !TutorialContext.HasBattleEnded && !_plotRunning && _dialogBox != null && _dialogBox.IsTyping)
                yield return null;

            float elapsed = 0f;
            while (!dismissedEarly && !TutorialContext.HasBattleEnded && !_plotRunning && elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (!_plotRunning)
                HideDialog();

            if (_nonBlockingTipQueue.Count > 0 && !TutorialContext.HasBattleEnded)
                yield return new WaitForSecondsRealtime(0.25f);
        }

        _nonBlockingTipRoutine = null;
    }

    public void ButtonDebugger()
    {
        Debug.Log($"Button is clicked");
    }
}

public class TutorialDragProxy : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private Action<PointerEventData> _onBeginDrag;
    private Action<PointerEventData> _onDrag;
    private Action<PointerEventData> _onEndDrag;

    public void Bind(
        Action<PointerEventData> onBeginDrag,
        Action<PointerEventData> onDrag,
        Action<PointerEventData> onEndDrag)
    {
        _onBeginDrag = onBeginDrag;
        _onDrag = onDrag;
        _onEndDrag = onEndDrag;
    }

    public void Clear()
    {
        _onBeginDrag = null;
        _onDrag = null;
        _onEndDrag = null;
    }

    public void OnBeginDrag(PointerEventData eventData) => _onBeginDrag?.Invoke(eventData);
    public void OnDrag(PointerEventData eventData) => _onDrag?.Invoke(eventData);
    public void OnEndDrag(PointerEventData eventData) => _onEndDrag?.Invoke(eventData);
}
