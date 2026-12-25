using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Chapter 0 Scene 15 - Unit config tutorial.
/// Fetches the first unit in the player's team loadout, sets it in PlayerSession,
/// then loads 8_UnitConfigNew additively so the tutorial can guide the player.
/// </summary>
public class C0_S15_Manager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;

    [Header("Refs")]
    [SerializeField] private PlotSequencer sequencer;
    [Tooltip("The first time only: the way from the main menu to the story map, and how the map works.")]
    [SerializeField] private PlotConfig menuLines, mapLines;

    void Start() => StartCoroutine(Run());

    IEnumerator Run()
    {
        TutorialContext.IsActive = true;

        var replayUI = GetComponent<TutorialReplayUIController>() ?? FindAnyObjectByType<TutorialReplayUIController>();
        if (replayUI == null)
            replayUI = gameObject.AddComponent<TutorialReplayUIController>();
        replayUI.ConfigureDependencies(config, sequencer);
        replayUI.PrepareUI(deferUntilReady: true);

        // Fetch first unit in team loadout (fallback to existing selection or first owned unit)
        yield return StartCoroutine(FetchFirstUnitId(unitId =>
        {
            if (!string.IsNullOrEmpty(unitId))
                PlayerSession.SelectedOwnedUnitId = unitId;
            else if (string.IsNullOrEmpty(PlayerSession.SelectedOwnedUnitId))
                Debug.LogWarning("[C0_S15] No unit found in team loadout - the config screen falls back to first owned unit.");
        }));

        yield return SceneManager.LoadSceneAsync("8_UnitConfigNew", LoadSceneMode.Additive);

        var screen = FindAnyObjectByType<UnitConfigScreen>();
        if (screen != null) yield return screen.PrepareTutorial();

        SceneTransitionOverlay.Hide();
        replayUI.NotifySceneReady();

        bool done = false;
        sequencer.StartPlot(() => done = true);
        yield return new WaitUntil(() => done);

        PlayerSession.OnboardingStage = "Completed";
        bool firstTime = !PlayerSession.IsStoryReplay;

        int chapter = sequencer != null && sequencer.Plot != null ? sequencer.Plot.chapterId : 0;
        int scene = sequencer != null && sequencer.Plot != null ? sequencer.Plot.sceneId : 6;

        yield return StartCoroutine(StoryClient.CompleteAndAdvance(config, this,
            next =>
            {
                if (firstTime && next.chapterId == 1 && next.sceneId == 1 && !next.isCompleted)
                {
                    StartCoroutine(ShowTheWayToTheStory());
                    return;
                }
                TutorialContext.Reset();
                StoryClient.RouteToStoryScene(next, config, this);
            },
            () => { TutorialContext.Reset(); SceneManager.LoadScene("3_MainMenu"); },
            chapterId: chapter,
            sceneId: scene
        ));
    }

    // Training is over: main menu, Story button, story map. Ends with only the map open
    IEnumerator ShowTheWayToTheStory()
    {
        PlayerSession.IsAutoResumed = false;
        SceneTransitionOverlay.Show("Loading...");
        yield return SceneManager.UnloadSceneAsync("8_UnitConfigNew");
        yield return SceneManager.LoadSceneAsync("3_MainMenu", LoadSceneMode.Additive);
        yield return null;
        var menu = FindAnyObjectByType<MainMenuManager>();
        yield return WaitUpTo(12f, () => !menu.IsLoading);
        foreach (Button b in FindObjectsByType<Button>())
            for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                if (b.onClick.GetPersistentMethodName(i) == nameof(MainMenuManager.GoToStoryProgress))
                    b.gameObject.AddComponent<TutorialTarget>().Configure("StoryButton");
        SceneTransitionOverlay.Hide();
        yield return sequencer.PlayOutsideMatch(menuLines);

        SceneTransitionOverlay.Show("Loading...");
        yield return SceneManager.LoadSceneAsync("10_StoryProgress", LoadSceneMode.Additive);
        yield return SceneManager.UnloadSceneAsync("3_MainMenu");
        yield return WaitUpTo(12f, () => TutorialTargetRegistry.Get("StoryPlay") != null);
        SceneTransitionOverlay.Hide();
        if (TutorialTargetRegistry.Get("StoryPlay") != null) // else the map says itself that it could not load
            yield return sequencer.PlayOutsideMatch(mapLines);

        TutorialContext.Reset();
        SceneManager.SetActiveScene(SceneManager.GetSceneByName("10_StoryProgress"));
        SceneManager.UnloadSceneAsync(gameObject.scene);
    }

    static IEnumerator WaitUpTo(float seconds, System.Func<bool> done)
    {
        for (float t = 0f; t < seconds && !done(); t += Time.unscaledDeltaTime) yield return null;
    }

    IEnumerator FetchFirstUnitId(System.Action<string> onResult)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/TeamLoadout/first-unit-id");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[C0_S15] Failed to fetch first unit id: {request.error}");
            onResult?.Invoke(string.Empty);
            yield break;
        }

        var response = JsonUtility.FromJson<FirstUnitIdResponse>(request.downloadHandler.text);
        onResult?.Invoke(response?.ownedUnitId ?? string.Empty);
    }

    [System.Serializable]
    private class FirstUnitIdResponse
    {
        public string ownedUnitId;
    }
}
