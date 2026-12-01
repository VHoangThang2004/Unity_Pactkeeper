using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Chapter 0 Scene 4 - Main Menu -> Gacha Summon tutorial (Dialogue type).
/// Phase 1: Loads 3_MainMenu additively, highlights the Gacha button (C0S4_GACHA).
/// Phase 2: When the player clicks Gacha, swaps additive subscene to 9_Gacha,
///          binds C0S4_ROLL10, C0S4_CLOSE_RESULT, and C0S4_BACK, and completes C0_S4 -> C0_S5.
/// </summary>
public class StorySceneWithAdditiveManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private string additiveSceneName = "3_MainMenu";

    [Header("Refs")]
    [SerializeField] private PlotSequencer sequencer;

    private bool _switchingToGacha;

    void Start()
    {
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        TutorialContext.IsActive = true;

        var replayUI = GetComponent<TutorialReplayUIController>() ?? FindAnyObjectByType<TutorialReplayUIController>();
        if (replayUI == null)
            replayUI = gameObject.AddComponent<TutorialReplayUIController>();
        replayUI.ConfigureDependencies(config, sequencer);
        replayUI.PrepareUI(deferUntilReady: true);

        // Sync current story progress with backend BEFORE loading 3_MainMenu additively
        // so the one-time C0_S4 Starter Gems (+1,600) grant is committed before MainMenuManager.FetchProfile().
        if (config != null && PlayerSession.IsLoggedIn)
        {
            yield return StartCoroutine(StoryClient.GetCurrent(config, _ => { }));
        }

        // Load 3_MainMenu additively - player sees the real menu underneath
        yield return SceneManager.LoadSceneAsync(additiveSceneName, LoadSceneMode.Additive);

        yield return null;
        yield return null;

        // Bind C0S4_GACHA onto the Gacha button in 3_MainMenu
        Button gachaBtn = FindButtonByMethod("GoToGacha");
        if (gachaBtn != null)
        {
            AttachTutorialTarget(gachaBtn.gameObject, "C0S4_GACHA");
            gachaBtn.onClick.AddListener(OnGachaButtonClickedInTutorial);
        }

        replayUI.NotifySceneReady();

        // Start the tutorial plot (Nodes 0..2 on 3_MainMenu, Nodes 3..5 on 9_Gacha)
        bool done = false;
        sequencer.StartPlot(() => done = true);
        yield return new WaitUntil(() => done);

        int chapter = sequencer != null && sequencer.Plot != null ? sequencer.Plot.chapterId : 0;
        int scene = sequencer != null && sequencer.Plot != null ? sequencer.Plot.sceneId : 4;

        yield return StartCoroutine(StoryClient.CompleteAndAdvance(
            config, this,
            next =>
            {
                TutorialContext.Reset();
                StoryClient.RouteToStoryScene(next, config, this);
            },
            () =>
            {
                Debug.LogWarning($"[StorySceneWithAdditive] Failed to complete story progress for C{chapter}_S{scene}.");
                TutorialContext.Reset();
                SceneManager.LoadScene("3_MainMenu");
            },
            chapterId: chapter,
            sceneId: scene
        ));
    }

    private void OnGachaButtonClickedInTutorial()
    {
        if (_switchingToGacha) return;
        _switchingToGacha = true;
        StartCoroutine(SwapMainMenuToGachaAdditiveRoutine());
    }

    private IEnumerator SwapMainMenuToGachaAdditiveRoutine()
    {
        var menuScene = SceneManager.GetSceneByName(additiveSceneName);
        if (menuScene.isLoaded)
            yield return SceneManager.UnloadSceneAsync(menuScene);

        yield return SceneManager.LoadSceneAsync("9_Gacha", LoadSceneMode.Additive);
        yield return null;

        // Disable extra AudioListeners/EventSystems in 9_Gacha if duplicate
        GachaManager gacha = null;
        float wait = 0f;
        while (wait < 12f)
        {
            if (gacha == null)
                gacha = FindAnyObjectByType<GachaManager>();

            if (gacha != null &&
                (gacha.loadingScreen == null || !gacha.loadingScreen.IsVisible) &&
                gacha.roll10Button != null)
            {
                break;
            }
            wait += Time.deltaTime;
            yield return null;
        }

        if (gacha != null)
        {
            if (gacha.roll10Button != null)
                AttachTutorialTarget(gacha.roll10Button.gameObject, "C0S4_ROLL10");

            if (gacha.resultsCloseButton != null)
                AttachTutorialTarget(gacha.resultsCloseButton.gameObject, "C0S4_CLOSE_RESULT");

            Button backBtn = FindButtonByMethod("OnClickReturnMainMenu");
            if (backBtn != null)
                AttachTutorialTarget(backBtn.gameObject, "C0S4_BACK");
        }
    }

    private static Button FindButtonByMethod(string methodName)
    {
        var allButtons = FindObjectsByType<Button>(FindObjectsInactive.Include);
        foreach (var btn in allButtons)
        {
            if (btn == null) continue;
            int count = btn.onClick.GetPersistentEventCount();
            for (int i = 0; i < count; i++)
            {
                if (btn.onClick.GetPersistentMethodName(i) == methodName)
                    return btn;
            }
        }
        return null;
    }

    private static void AttachTutorialTarget(GameObject go, string primaryId, params string[] aliasIds)
    {
        if (go == null || string.IsNullOrEmpty(primaryId)) return;
        var tt = go.GetComponent<TutorialTarget>();
        if (tt == null)
            tt = go.AddComponent<TutorialTarget>();
        TutorialTargetRegistry.Unregister(primaryId, tt);
        if (aliasIds != null)
        {
            for (int i = 0; i < aliasIds.Length; i++)
            {
                if (!string.IsNullOrEmpty(aliasIds[i]))
                    TutorialTargetRegistry.Unregister(aliasIds[i], tt);
            }
        }
        tt.Configure(primaryId, aliasIds);
    }
}
