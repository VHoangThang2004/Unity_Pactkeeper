using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

/// <summary>
/// Chapter 0 Scene 4 - Unit config tutorial.
/// Fetches the first unit in the player's team loadout, sets it in PlayerSession,
/// then loads 8_UnitConfig additively so the tutorial can guide the player.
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
        UnitConfigManager.IsOverlay = false;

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
                Debug.LogWarning("[C0_S4] No unit found in team loadout - UnitConfigManager will fallback to first owned unit.");
        }));

        yield return SceneManager.LoadSceneAsync("8_UnitConfig", LoadSceneMode.Additive);
        yield return null;
        yield return null;

        // Wait for UnitConfigManager to finish loading unit & equipment data
        UnitConfigManager ucm = null;
        float wait = 0f;
        while (wait < 12f)
        {
            if (ucm == null)
                ucm = FindAnyObjectByType<UnitConfigManager>();
            if (ucm != null && !ucm.IsBusy && ucm.CurrentUnit != null)
                break;
            wait += Time.deltaTime;
            yield return null;
        }

        // Ensure the primary tutorial slot starts empty so Node 3 (UC_SLOT) always opens SelectOptionsPanel first,
        // while also ensuring MovementSkill & ClassSkill are equipped so the unit is combat-ready.
        if (ucm != null && ucm.CurrentUnit != null)
        {
            if (ucm.CurrentUnit.equippedMovementSkillId == -1 &&
                ucm.AvailableMovementSkills != null && ucm.AvailableMovementSkills.Count > 0)
            {
                yield return StartCoroutine(ucm.PatchMovementSkill(ucm.AvailableMovementSkills[0].skillId));
            }

            if (ucm.CurrentUnit.equippedClassSkillId == -1 &&
                ucm.AvailableClassSkills != null && ucm.AvailableClassSkills.Count > 0)
            {
                yield return StartCoroutine(ucm.PatchClassSkill(ucm.AvailableClassSkills[0].skillId));
            }

            SlotConfig tutorialSlot = ucm.GetPrimaryTutorialSlot();
            if (tutorialSlot != null && tutorialSlot.HasEquippedItem())
            {
                if (tutorialSlot.Type == SlotConfig.SlotType.Weapon)
                    yield return StartCoroutine(ucm.PatchWeapon(string.Empty));
                else if (tutorialSlot.Type == SlotConfig.SlotType.Trinket)
                    yield return StartCoroutine(ucm.PatchTrinket(string.Empty));
            }
            ucm.BindTutorialTargetsForC0S6();
        }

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
