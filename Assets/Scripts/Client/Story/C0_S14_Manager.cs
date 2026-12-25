using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Chapter 0 Scene 14 - Unit List tutorial (Dialogue type).
/// Loads 7_UnitList additively underneath, runs the plot sequence,
/// then completes story progress and advances to C0_S15.
///
/// Uses TutorialContext.IsActive = true before additive load so
/// UnitListManager skips its own init flow.
/// </summary>
public class C0_S14_Manager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private string additiveSceneName = "7_UnitList";

    [Header("Refs")]
    [SerializeField] private PlotSequencer sequencer;

    void Start()
    {
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        // Signal to UnitListManager: skip normal flow, you're a subscene
        TutorialContext.IsActive = true;

        var replayUI = GetComponent<TutorialReplayUIController>() ?? FindAnyObjectByType<TutorialReplayUIController>();
        if (replayUI == null)
            replayUI = gameObject.AddComponent<TutorialReplayUIController>();
        replayUI.ConfigureDependencies(config, sequencer);
        replayUI.PrepareUI(deferUntilReady: true);

        // Load 7_UnitList additively - player sees the real unit list underneath
        yield return SceneManager.LoadSceneAsync(additiveSceneName, LoadSceneMode.Additive);

        // Wait for UnitListManager to finish fetching roster & hiding its LoadingScreen
        // so the first tutorial dialog never pops over the tavern loading screen.
        UnitListManager ulm = null;
        float wait = 0f;
        while (wait < 12f)
        {
            if (ulm == null)
                ulm = FindAnyObjectByType<UnitListManager>();
            if (ulm != null && !ulm.IsBusy && (ulm.loadingScreen == null || !ulm.loadingScreen.IsVisible))
                break;
            wait += Time.unscaledDeltaTime;
            yield return null;
        }

        SceneTransitionOverlay.Hide();
        yield return null;
        yield return null;
        replayUI.NotifySceneReady();

        // Start the tutorial plot
        bool done = false;
        sequencer.StartPlot(() => done = true);
        yield return new WaitUntil(() => done);

        // Plot complete - mark scene done on backend then advance.
        int chapter = sequencer != null && sequencer.Plot != null ? sequencer.Plot.chapterId : 0;
        int scene = sequencer != null && sequencer.Plot != null ? sequencer.Plot.sceneId : 5;

        yield return StartCoroutine(StoryClient.CompleteAndAdvance(
            config, this,
            next =>
            {
                TutorialContext.Reset();
                StoryClient.RouteToStoryScene(next, config, this);
            },
            () =>
            {
                Debug.LogWarning($"[C0_S14] Failed to complete story progress for C{chapter}_S{scene} - returning to main menu.");
                TutorialContext.Reset();
                SceneManager.LoadScene("3_MainMenu");
            },
            chapterId: chapter,
            sceneId: scene
        ));
    }
}
