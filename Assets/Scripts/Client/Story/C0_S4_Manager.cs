using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

/// <summary>
/// Chapter 0 Scene 4 - Unit config tutorial.
/// Fetches the first unit in the player's team loadout, sets it in PlayerSession,
/// then loads 8_UnitConfigNew additively so the tutorial can guide the player.
/// </summary>
public class C0_S4_Manager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;

    [Header("Refs")]
    [SerializeField] private PlotSequencer sequencer;

    void Start() => StartCoroutine(Run());

    IEnumerator Run()
    {
        TutorialContext.IsActive = true;
        UnitConfigScreen.IsOverlay = false;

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
                Debug.LogWarning("[C0_S4] No unit found in team loadout - the config screen falls back to first owned unit.");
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

        int chapter = sequencer != null && sequencer.Plot != null ? sequencer.Plot.chapterId : 0;
        int scene = sequencer != null && sequencer.Plot != null ? sequencer.Plot.sceneId : 6;

        yield return StartCoroutine(StoryClient.CompleteAndAdvance(config, this,
            next => { TutorialContext.Reset(); StoryClient.RouteToStoryScene(next, config, this); },
            () => { TutorialContext.Reset(); SceneManager.LoadScene("3_MainMenu"); },
            chapterId: chapter,
            sceneId: scene
        ));
    }

    IEnumerator FetchFirstUnitId(System.Action<string> onResult)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/TeamLoadout/first-unit-id");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[C0_S4] Failed to fetch first unit id: {request.error}");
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
