using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using TMPro;

public class MainMenuManager : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TMP_Text welcomeText;
    [SerializeField] private TMP_Text profileText;
    [SerializeField] private TMP_Text gemsText;
    [SerializeField] private TMP_Text usernameText;
    [SerializeField] private TMP_Text eventBannerText;
    [SerializeField] private EventBannerTicker eventBannerTicker;
    [SerializeField] private GameObject loadingScreen;

    [Header("Audio")]
    public AudioClip mainMenuBGM;

    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;

    [Header("Ref")]
    [SerializeField] private MatchmakingManager matchmakingManager;
    [SerializeField] private MatchmodeMenuManager matchmodeMenuManager;
    [SerializeField] private ProfileTabManager profileTab;
    [SerializeField] private MailboxManager mailboxManager;
    [SerializeField] private SettingRemakeManager settingsManager;
    [SerializeField] private ShopTabManager shopTabManager;
    [SerializeField] private TopUpManager topUpManager;
    [SerializeField] private FriendTabManager friendTabManager;
    [SerializeField] private NotificationDotManager notificationDotManager;
    [SerializeField] private ReportTabManager reportTabManager;

    /// <summary>Set by "Play again" on the result screen: the menu starts searching for the same kind of match when it opens.</summary>
    public static string PlayAgainMode;
    private string _playAgain;

    void Start()
    {
        _playAgain = PlayAgainMode;
        PlayAgainMode = null;
        bool skipTavernLoading = UISceneTransition.LastLoadWasUIFade;
        UISceneTransition.ResetUIFadeFlag();

        if (!skipTavernLoading)
            loadingScreen?.SetActive(true);
        else
            loadingScreen?.SetActive(false);

        if (!PlayerSession.IsLoggedIn)
        {
            SceneManager.LoadScene("1_Login");
            return;
        }

        if (gemsText == null)
        {
            var gemObj = GameObject.Find("Gem");
            if (gemObj != null)
                gemsText = gemObj.GetComponentInChildren<TMP_Text>();
        }
        if (gemsText != null && gemsText.text == "11111")
            gemsText.text = "---";

        topUpManager?.Configure(config, gemsText);
        shopTabManager?.Configure(config, gemsText);

        if (usernameText == null)
        {
            var profileContainer = GameObject.Find("ProfileContainer");
            if (profileContainer != null)
                usernameText = profileContainer.GetComponentInChildren<TMP_Text>();
        }

        // Attach articulated iron-chain hover & pendulum physics between ProfileAndEventContainer and EventPanel
        ProfileChainHoverAnimator.AttachToMainMenu();

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayBGM(mainMenuBGM);
        }

        if (!skipTavernLoading)
            loadingScreen?.SetActive(true);
        welcomeText.text = Loc.Format(LocTables.MainMenu, LocKeys.MainMenu.WelcomeUser, PlayerSession.Username);
        if (usernameText != null)
            usernameText.text = PlayerSession.Username;

        StartCoroutine(FetchAllData());
    }

    IEnumerator FetchAllData()
    {
        yield return StartCoroutine(FetchProfile());
        StartCoroutine(FetchEventBannerSummary());

        // Refresh notification dots after profile is loaded
        if (notificationDotManager != null)
        {
            notificationDotManager.SetRunner(this);
            notificationDotManager.RefreshAll();
            notificationDotManager.StartAutoRefresh();
        }

        // ── 0. Skip all flow checks if loaded as additive subscene (e.g. under C0_S2)
        if (TutorialContext.IsActive)
        {
            HideLoading();
            yield break;
        }

        // ── 1. Ongoing match check ─────────────────────────────────────────
        bool reconnectedToPvP = false;
        yield return StartCoroutine(matchmakingManager.FetchCurrentMatch(
            match =>
            {
                if (match.mode == "pvp" || match.mode == "friendly" || match.mode == "ranked")
                {
                    reconnectedToPvP = true;
                    StartCoroutine(matchmakingManager.ShowMatchLoadingScreenAndLoad(match));
                }
                // story: PlayerSession already populated by FetchCurrentMatch, flow continues
            },
            () => { } // no ongoing match
        ));

        if (reconnectedToPvP) yield break;

        // ── 2. Story progress ──────────────────────────────────────────────
        bool stayOnMenu = true;
        yield return StartCoroutine(StoryClient.GetCurrent(config,
            progress =>
            {
                if (!progress.isCompleted && !progress.isChapterCompleted)
                    stayOnMenu = ResumeStory(progress);
            }));

        // ── 3. Normal main menu ────────────────────────────────────────────
        if (stayOnMenu)
        {
            HideLoading();
            var questTrack = GetComponent<QuestTrackPresenter>();
            if (questTrack != null)
                questTrack.ApplyPendingNavigation(this);
            if (!string.IsNullOrEmpty(_playAgain))
                matchmodeMenuManager?.StartMode(_playAgain);
        }
    }

    // -------------------------------------------------------
    // Story resume
    // -------------------------------------------------------

    // Returns true if the main menu should stay visible, false if transitioning away.
    // force=true ignores autoResume (server just advanced us here, or player pressed continue).
    bool ResumeStory(StoryProgressData progress, bool force = false)
    {
        Debug.Log($"[MainMenu] Resuming story: " +
                  $"ch={progress.chapterId} sc={progress.sceneId} " +
                  $"type={progress.sceneType} completed={progress.isCompleted} " +
                  $"autoResume={progress.autoResume} force={force}");

        // AutoResume only applies if Current Progress is NOT completed
        if (progress.isCompleted || progress.isChapterCompleted)
            return true;

        // Scene not completed, but config says don't auto-load it: stay on menu
        if (!force && !progress.autoResume)
            return true;

        PlayerSession.IsStoryReplay = false;
        PlayerSession.IsAutoResumed = true;

        var targetScene = $"C{progress.chapterId}_S{progress.sceneId}";

        if (targetScene == SceneManager.GetActiveScene().name)
        {
            HandleInlineStory(progress);
            return true;
        }

        if (progress.sceneType == "Battle")
        {
            StartCoroutine(RequestAndStartStoryBattle(targetScene));
            return false;
        }

        // Dialogue scenes own the stage — they load as Single and pull
        // whatever subscenes they need additively themselves.
        // (e.g. C0_S2 loads 3_MainMenu additively under itself)
        SceneManager.LoadScene(targetScene);
        return false;
    }

    IEnumerator RequestAndStartStoryBattle(string targetScene)
    {
        yield return StartCoroutine(StoryClient.StartStoryMatch(config,
            match =>
            {
                PlayerSession.MatchId = match.matchId;
                PlayerSession.MatchMode = "story";
                PlayerSession.ServerIp = match.serverIp;
                PlayerSession.ServerPort = match.serverPort;
            },
            () => Debug.LogError("[MainMenu] Failed to start story battle match.")));

        if (!string.IsNullOrEmpty(PlayerSession.MatchId))
        {
            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                string fallback = sceneConfig != null && !string.IsNullOrEmpty(sceneConfig.clientMatch)
                    ? sceneConfig.clientMatch
                    : "5_ClientMatch";
                Debug.Log($"[MainMenu] Overlay scene '{targetScene}' not found — loading shared battle scene '{fallback}' directly.");
                targetScene = fallback;
            }
            SceneManager.LoadScene(targetScene);
        }
    }

    void HandleInlineStory(StoryProgressData progress)
    {
        Debug.Log($"[MainMenu] Inline story ch={progress.chapterId} sc={progress.sceneId}");
        // TODO: activate tooltip overlay / tutorial panel
    }

    // -------------------------------------------------------
    // Story advancement
    // -------------------------------------------------------

    public IEnumerator CompleteAndContinue(int? chapterId = null, int? sceneId = null)
    {
        yield return StartCoroutine(StoryClient.CompleteAndAdvance(
            config, this,
            next => ResumeStory(next, force: false),
            () => Debug.LogWarning("[MainMenu] Story advance failed."),
            chapterId,
            sceneId
        ));
    }

    public IEnumerator AdvanceStory()
    {
        yield return StartCoroutine(StoryClient.StartNextScene(config,
            next => ResumeStory(next, force: true),
            () => Debug.LogWarning("[MainMenu] AdvanceStory failed.")
        ));
    }

    // -------------------------------------------------------
    // Profile
    // -------------------------------------------------------

    IEnumerator FetchProfile()
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            profileText.text = Loc.Get(LocTables.MainMenu, LocKeys.MainMenu.ProfileLoadFailed);
            yield break;
        }

        var profile = JsonUtility.FromJson<PlayerProfileResponse>(request.downloadHandler.text);
        PlayerSession.OnboardingStage = string.IsNullOrEmpty(profile.onboardingStage)
            ? "Completed"
            : profile.onboardingStage;

        profileText.text = Loc.Format(LocTables.MainMenu, LocKeys.MainMenu.ProfileFormat, profile.level, profile.experience);

        if (gemsText != null)
            gemsText.text = profile.gems.ToString();

        if (usernameText != null)
            usernameText.text = profile.username;

        if (profileTab != null)
            profileTab.ApplySavedAvatar(profile.avatarId);
    }

    // -------------------------------------------------------
    // Scene Navigation
    // -------------------------------------------------------

    public void OpenProfileTab()
    {
        profileTab?.Open();
    }

    public void CloseProfileTab()
    {
        profileTab?.Close();
    }

    public void OpenMailBoxTab()
    {
        mailboxManager?.Open();
    }

    public void CloseMailBoxTab()
    {
        mailboxManager?.Close();
    }
    public void OpenSettingsTab()
    {
        settingsManager?.Open();
    }

    public void CloseSettingsTab()
    {
        settingsManager?.Close();
    }

    public void OpenShopTab()
    {
        shopTabManager?.Open();
    }

    public void CloseShopTab()
    {
        shopTabManager?.Close();
    }

    public void OpenTopUpTab()
    {
        topUpManager?.Open();
    }

    public void CloseTopUpTab()
    {
        topUpManager?.Close();
    }

    public void OpenFriendTab()
    {
        friendTabManager?.Open();
    }

    public void CloseFriendTab()
    {
        friendTabManager?.Close();
    }

    // -------------------------------------------------------
    // Match Mode Menu (BATTLE button popup)
    // -------------------------------------------------------

    public void OpenMatchmodeMenu()
    {
        matchmodeMenuManager?.Open();
    }

    public void GoToUnitList()
    {
        matchmakingManager.OnClickCancel();
        if (TutorialContext.IsActive)
        {
            Debug.Log("[MainMenu] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        UISceneTransition.LoadScene(sceneConfig.unitListScene);
    }

    public void GoToGacha()
    {
        matchmakingManager.OnClickCancel();
        if (TutorialContext.IsActive)
        {
            Debug.Log("[MainMenu] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        UISceneTransition.LoadScene(sceneConfig.gachaScene);
    }

    public bool IsLoading => loadingScreen != null && loadingScreen.TryGetComponent(out LoadingScreen screen) && screen.IsVisible;

    private void HideLoading()
    {
        if (loadingScreen != null && loadingScreen.TryGetComponent(out LoadingScreen screen)) screen.Hide();
    }

    public void GoToStoryProgress()
    {
        matchmakingManager.OnClickCancel();
        if (TutorialContext.IsActive)
        {
            Debug.Log("[MainMenu] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        UISceneTransition.LoadScene(sceneConfig.storyProgressScene);
    }

    public void GoToRanking()
    {
        matchmakingManager.OnClickCancel();
        if (TutorialContext.IsActive)
        {
            Debug.Log("[MainMenu] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        UISceneTransition.LoadScene(sceneConfig.rankingScene);
    }

    public void GoToInventory()
    {
        matchmakingManager.OnClickCancel();
        if (TutorialContext.IsActive)
        {
            Debug.Log("[MainMenu] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        UISceneTransition.LoadScene(sceneConfig.inventoryScene);
    }

    public void GoToQuest()
    {
        matchmakingManager.OnClickCancel();
        UISceneTransition.LoadScene(sceneConfig.questScene);
    }

    public void GoToChat()
    {
        matchmakingManager.OnClickCancel();
        notificationDotManager?.ClearChatDot();
        UISceneTransition.LoadScene(sceneConfig.chatScene);
    }

    public void GoToEvent()
    {
        matchmakingManager?.OnClickCancel();
        if (TutorialContext.IsActive)
        {
            Debug.Log("[MainMenu] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        string targetScene = sceneConfig != null && !string.IsNullOrEmpty(sceneConfig.eventScene)
            ? sceneConfig.eventScene
            : "15_Event";
        UISceneTransition.LoadScene(targetScene);
    }

    IEnumerator FetchEventBannerSummary()
    {
        if (config == null)
            yield break;

        if (eventBannerTicker == null && eventBannerText != null)
            eventBannerTicker = eventBannerText.GetComponentInParent<EventBannerTicker>();

        if (eventBannerTicker == null && eventBannerText == null)
            yield break;

        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/events");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
            yield break;

        if (eventBannerTicker != null)
        {
            eventBannerTicker.ApplyEventsOverviewJson(request.downloadHandler.text);
            yield break;
        }

        var overview = JsonUtility.FromJson<EventBannerOverviewResponse>(request.downloadHandler.text);
        if (overview?.events == null)
            yield break;

        int activeCount = 0;
        for (int i = 0; i < overview.events.Length; i++)
        {
            if (overview.events[i] != null && overview.events[i].isVisible)
                activeCount++;
        }

        eventBannerText.text = activeCount > 0
            ? "Ongoing Events"
            : Loc.Get(LocTables.MainMenu, LocKeys.MainMenu.NoOngoingEvent);
    }

    [System.Serializable]
    private class EventBannerOverviewResponse
    {
        public EventBannerItemDto[] events;
    }

    [System.Serializable]
    private class EventBannerItemDto
    {
        public bool isVisible;
    }

    public void OpenReportTab()
    {
        reportTabManager?.Open();
    }

    public void CloseReportTab()
    {
        reportTabManager?.Close();
    }
}