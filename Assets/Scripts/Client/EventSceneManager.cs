using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class EventSceneManager : MonoBehaviour
{
    public const string KeyLogin7Days       = "login_7_days";
    public const string KeyX2FirstTopUp     = "x2_first_topup";
    public const string KeyAscensionRewards = "ascension_rewards";
    public const string KeyVisitWebsite     = "visit_website";

    private const string Login7NormalResourcePath = "UI/EventTabs/UI_EventTab_Login7_Normal";
    private const string VisitSelectedResourcePath = "UI/EventTabs/UI_EventTab_Visit_Selected";
    private const float SelectedTabSlideOffsetX = 12f;

    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;

    [Header("Visit Event Link (chỉnh trực tiếp trong Inspector)")]
    [Tooltip("Đường dẫn trang landing page sẽ mở khi người chơi ấn Go ở Visit Event.")]
    [SerializeField] private string visitWebsiteUrl = "https://www.google.com";
    [Tooltip("Nếu bật, ấn nút Go ở Visit Event sẽ mở link và nhận thưởng luôn trong 1 lần bấm.")]
    [SerializeField] private bool autoClaimVisitOnGo = false;

    [Header("Navigation")]
    [SerializeField] private Button backButton;

    [Header("Splash Art")]
    [SerializeField] private Image splashArtImage;
    [SerializeField] private Sprite login7SplashSprite;
    [SerializeField] private Sprite x2TopUpSplashSprite;
    [SerializeField] private Sprite ascensionSplashSprite;
    [SerializeField] private Sprite visitWebsiteSplashSprite;

    [Header("Left Tab Buttons")]
    [SerializeField] private Button login7TabButton;
    [SerializeField] private Button x2TopUpTabButton;
    [SerializeField] private Button ascensionTabButton;
    [SerializeField] private Button visitWebsiteTabButton;

    [Header("Selected Tab Sprites (Event_Button_0..4)")]
    [SerializeField] private Sprite login7SelectedSprite;
    [SerializeField] private Sprite x2TopUpSelectedSprite;
    [SerializeField] private Sprite ascensionSelectedSprite;
    [SerializeField] private Sprite visitWebsiteSelectedSprite;

    [Header("Tab Visual Colors")]
    [SerializeField] private Color activeTabColor = Color.white;
    [SerializeField] private Color normalTabColor = new Color(0.95f, 0.95f, 0.95f, 1f);
    [SerializeField] private Color completedTabColor = new Color(0.80f, 0.76f, 0.76f, 1f);
    [SerializeField] private Color selectedCompletedTabColor = Color.white;
    [SerializeField] private Color selectedTabTextColor = new Color(0.22f, 0.11f, 0.04f, 1f);
    [SerializeField] private Color normalTabTextColor = Color.white;
    [SerializeField] private Color completedTabTextColor = new Color(0.88f, 0.84f, 0.80f, 1f);

    [Header("Content Header & Action Buttons")]
    [SerializeField] private TMP_Text eventNameText;
    [SerializeField] private TMP_Text eventDurationText;
    [SerializeField] private Button goButton;
    [SerializeField] private Button rewardButton;
    [SerializeField] private TMP_Text rewardAmountText;

    [Header("Login 7 Days Panel")]
    [SerializeField] private GameObject login7DaysPanel;
    [SerializeField] private Button[] loginClaimButtons;
    [SerializeField] private TMP_Text[] loginClaimButtonTexts;
    [SerializeField] private TMP_Text[] loginGemAmountTexts;
    [SerializeField] private GameObject[] loginTickObjects;

    [Header("Ascension Rewards Panel")]
    [SerializeField] private GameObject ascensionPanel;
    [SerializeField] private Button[] ascensionButtons;
    [SerializeField] private TMP_Text[] ascensionLevelTexts;
    [SerializeField] private TMP_Text[] ascensionAmountTexts;
    [SerializeField] private GameObject[] ascensionTickObjects;

    private PlayerEventsOverviewDto _overview;
    private string _selectedEventKey = KeyLogin7Days;
    private bool _hasUserSelectedTab;
    private float _overviewFetchedUnscaledTime;
    private float _nextCountdownTickTime;
    private bool _isBusy;

    private Sprite _login7NormalSprite;
    private Sprite _x2TopUpNormalSprite;
    private Sprite _ascensionNormalSprite;
    private Sprite _visitWebsiteNormalSprite;

    private TMP_Text _login7TabLabel;
    private TMP_Text _x2TopUpTabLabel;
    private TMP_Text _ascensionTabLabel;
    private TMP_Text _visitWebsiteTabLabel;

    private float _login7BaseX;
    private float _x2TopUpBaseX;
    private float _ascensionBaseX;
    private float _visitWebsiteBaseX;

    void Awake()
    {
        CacheTabDefaults();
        WireStaticListeners();
        ResetInitialVisuals();
    }

    void Start()
    {
        if (!PlayerSession.IsLoggedIn)
        {
            string loginScene = sceneConfig != null && !string.IsNullOrEmpty(sceneConfig.loginScene)
                ? sceneConfig.loginScene
                : "1_Login";
            SceneManager.LoadScene(loginScene);
            return;
        }

        StartCoroutine(FetchEventsOverview());
    }

    void OnDestroy()
    {
        UnwireStaticListeners();
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            BackToMainMenu();
            return;
        }

        if (_overview != null && Time.unscaledTime >= _nextCountdownTickTime)
        {
            _nextCountdownTickTime = Time.unscaledTime + 1f;
            UpdateTimedHeaderLabel();
        }
    }

    // ── Initialization & Listener Wiring ──────────────────────────────────────

    private void CacheTabDefaults()
    {
        Sprite cleanLogin7Normal = Resources.Load<Sprite>(Login7NormalResourcePath);
        Sprite cleanVisitSelected = Resources.Load<Sprite>(VisitSelectedResourcePath);

        _login7NormalSprite       = cleanLogin7Normal != null ? cleanLogin7Normal : GetButtonSprite(login7TabButton);
        _x2TopUpNormalSprite      = GetButtonSprite(x2TopUpTabButton);
        _ascensionNormalSprite    = GetButtonSprite(ascensionTabButton);
        _visitWebsiteNormalSprite = GetButtonSprite(visitWebsiteTabButton);

        if (cleanVisitSelected != null)
            visitWebsiteSelectedSprite = cleanVisitSelected;

        _login7TabLabel       = login7TabButton != null ? login7TabButton.GetComponentInChildren<TMP_Text>(true) : null;
        _x2TopUpTabLabel      = x2TopUpTabButton != null ? x2TopUpTabButton.GetComponentInChildren<TMP_Text>(true) : null;
        _ascensionTabLabel    = ascensionTabButton != null ? ascensionTabButton.GetComponentInChildren<TMP_Text>(true) : null;
        _visitWebsiteTabLabel = visitWebsiteTabButton != null ? visitWebsiteTabButton.GetComponentInChildren<TMP_Text>(true) : null;

        _login7BaseX       = GetButtonAnchoredX(login7TabButton);
        _x2TopUpBaseX      = GetButtonAnchoredX(x2TopUpTabButton);
        _ascensionBaseX    = GetButtonAnchoredX(ascensionTabButton);
        _visitWebsiteBaseX = GetButtonAnchoredX(visitWebsiteTabButton);

        // Ensure Unity Selectable ColorTint never darkens the selected tab after click
        ConfigureTabSelectableColors(login7TabButton);
        ConfigureTabSelectableColors(x2TopUpTabButton);
        ConfigureTabSelectableColors(ascensionTabButton);
        ConfigureTabSelectableColors(visitWebsiteTabButton);
    }

    private static float GetButtonAnchoredX(Button btn)
    {
        if (btn == null) return 0f;
        var rt = btn.transform as RectTransform;
        return rt != null ? rt.anchoredPosition.x : 0f;
    }

    private static void ConfigureTabSelectableColors(Button btn)
    {
        if (btn == null) return;
        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.06f, 1.04f, 1.00f, 1f);
        colors.selectedColor = Color.white;
        colors.pressedColor = new Color(0.90f, 0.86f, 0.82f, 1f);
        colors.colorMultiplier = 1f;
        btn.colors = colors;
    }

    private static Sprite GetButtonSprite(Button btn)
    {
        if (btn == null) return null;
        var img = btn.targetGraphic as Image ?? btn.GetComponent<Image>();
        return img != null ? img.sprite : null;
    }

    private void WireStaticListeners()
    {
        if (backButton != null)
            backButton.onClick.AddListener(BackToMainMenu);

        if (login7TabButton != null)
            login7TabButton.onClick.AddListener(() => SelectEventTab(KeyLogin7Days));
        if (x2TopUpTabButton != null)
            x2TopUpTabButton.onClick.AddListener(() => SelectEventTab(KeyX2FirstTopUp));
        if (ascensionTabButton != null)
            ascensionTabButton.onClick.AddListener(() => SelectEventTab(KeyAscensionRewards));
        if (visitWebsiteTabButton != null)
            visitWebsiteTabButton.onClick.AddListener(() => SelectEventTab(KeyVisitWebsite));

        if (goButton != null)
            goButton.onClick.AddListener(OnGoClicked);
        if (rewardButton != null)
            rewardButton.onClick.AddListener(OnVisitRewardClicked);

        if (loginClaimButtons != null)
        {
            for (int i = 0; i < loginClaimButtons.Length; i++)
            {
                int day = i + 1;
                if (loginClaimButtons[i] != null)
                    loginClaimButtons[i].onClick.AddListener(() => OnClaimLoginDayClicked(day));
            }
        }

        if (ascensionButtons != null)
        {
            for (int i = 0; i < ascensionButtons.Length; i++)
            {
                int slotIndex = i;
                if (ascensionButtons[i] != null)
                    ascensionButtons[i].onClick.AddListener(() => OnClaimAscensionSlotClicked(slotIndex));
            }
        }
    }

    private void UnwireStaticListeners()
    {
        if (backButton != null) backButton.onClick.RemoveListener(BackToMainMenu);
        if (login7TabButton != null) login7TabButton.onClick.RemoveAllListeners();
        if (x2TopUpTabButton != null) x2TopUpTabButton.onClick.RemoveAllListeners();
        if (ascensionTabButton != null) ascensionTabButton.onClick.RemoveAllListeners();
        if (visitWebsiteTabButton != null) visitWebsiteTabButton.onClick.RemoveAllListeners();
        if (goButton != null) goButton.onClick.RemoveListener(OnGoClicked);
        if (rewardButton != null) rewardButton.onClick.RemoveListener(OnVisitRewardClicked);

        if (loginClaimButtons != null)
        {
            for (int i = 0; i < loginClaimButtons.Length; i++)
                if (loginClaimButtons[i] != null) loginClaimButtons[i].onClick.RemoveAllListeners();
        }

        if (ascensionButtons != null)
        {
            for (int i = 0; i < ascensionButtons.Length; i++)
                if (ascensionButtons[i] != null) ascensionButtons[i].onClick.RemoveAllListeners();
        }
    }

    private void ResetInitialVisuals()
    {
        if (login7DaysPanel != null) login7DaysPanel.SetActive(false);
        if (ascensionPanel != null) ascensionPanel.SetActive(false);
        if (goButton != null) goButton.gameObject.SetActive(false);
        if (rewardButton != null) rewardButton.gameObject.SetActive(false);
        if (eventNameText != null) eventNameText.text = "Loading Events...";
        if (eventDurationText != null) eventDurationText.text = string.Empty;

        SetAllActive(loginTickObjects, false);
        SetAllActive(ascensionTickObjects, false);

        if (loginClaimButtons != null)
        {
            for (int i = 0; i < loginClaimButtons.Length; i++)
                SetClaimButtonVisibility(loginClaimButtons[i], visible: false, interactable: false);
        }
    }

    private static void SetAllActive(GameObject[] objects, bool active)
    {
        if (objects == null) return;
        for (int i = 0; i < objects.Length; i++)
        {
            if (objects[i] != null)
                objects[i].SetActive(active);
        }
    }

    // ── Public Navigation ─────────────────────────────────────────────────────

    public void BackToMainMenu()
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Cancel);
        string targetScene = sceneConfig != null && !string.IsNullOrEmpty(sceneConfig.mainMenuScene)
            ? sceneConfig.mainMenuScene
            : "3_MainMenu";
        UISceneTransition.LoadScene(targetScene);
    }

    public void SelectEventTab(string eventKey)
    {
        if (string.IsNullOrEmpty(eventKey))
            return;

        if (_selectedEventKey != eventKey && AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.TabOpen);
        _hasUserSelectedTab = true;
        _selectedEventKey = eventKey;
        RefreshUI();
    }

    // ── Network Calls ─────────────────────────────────────────────────────────

    private IEnumerator FetchEventsOverview()
    {
        if (config == null)
        {
            if (eventNameText != null) eventNameText.text = "Missing BackendConfig";
            yield break;
        }

        _isBusy = true;
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/events");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();
        _isBusy = false;

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[EventScene] FetchEventsOverview failed ({req.responseCode}): {req.error}");
            if (eventNameText != null) eventNameText.text = "Failed to load events";
            yield break;
        }

        var parsed = JsonUtility.FromJson<PlayerEventsOverviewDto>(req.downloadHandler.text);
        ApplyOverview(parsed);
    }

    private void OnClaimLoginDayClicked(int day)
    {
        if (_isBusy) return;
        StartCoroutine(PostEventAction($"{config.backendUrl}/api/events/login7/claim/{day}"));
    }

    private void OnClaimAscensionSlotClicked(int slotIndex)
    {
        if (_isBusy) return;
        var ev = FindEvent(KeyAscensionRewards);
        if (ev?.ascensionItems == null || slotIndex < 0 || slotIndex >= ev.ascensionItems.Length)
            return;

        int requiredLevel = ev.ascensionItems[slotIndex].requiredLevel;
        StartCoroutine(PostEventAction($"{config.backendUrl}/api/events/ascension/claim/{requiredLevel}"));
    }

    private void OnGoClicked()
    {
        if (_isBusy) return;

        if (_selectedEventKey == KeyX2FirstTopUp)
        {
            QuestTrackPresenter.PendingMenu = "TopUp";
            BackToMainMenu();
            return;
        }

        if (_selectedEventKey == KeyVisitWebsite)
        {
            OpenConfiguredWebsite();
            StartCoroutine(HandleVisitGoFlow());
        }
    }

    private void OnVisitRewardClicked()
    {
        if (_isBusy) return;
        StartCoroutine(PostEventAction($"{config.backendUrl}/api/events/visit/claim"));
    }

    private IEnumerator HandleVisitGoFlow()
    {
        yield return StartCoroutine(PostEventAction($"{config.backendUrl}/api/events/visit/go"));
        if (autoClaimVisitOnGo)
        {
            var visitEv = FindEvent(KeyVisitWebsite);
            if (visitEv != null && visitEv.websiteVisited && !visitEv.websiteRewardClaimed)
                yield return StartCoroutine(PostEventAction($"{config.backendUrl}/api/events/visit/claim"));
        }
    }

    private IEnumerator PostEventAction(string url)
    {
        if (config == null) yield break;

        _isBusy = true;
        RefreshUI();

        using var req = new UnityWebRequest(url, "POST");
        req.uploadHandler = new UploadHandlerRaw(Array.Empty<byte>());
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();
        _isBusy = false;

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogWarning($"[EventScene] Action failed ({req.responseCode}): {req.downloadHandler?.text ?? req.error}");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Error);
            RefreshUI();
            yield break;
        }

        if (url != null && url.IndexOf("/claim", StringComparison.OrdinalIgnoreCase) >= 0 && AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.RewardClaim);

        var actionResult = JsonUtility.FromJson<EventActionResultDto>(req.downloadHandler.text);
        if (actionResult?.overview != null)
            ApplyOverview(actionResult.overview);
        else
            yield return StartCoroutine(FetchEventsOverview());
    }

    private void OpenConfiguredWebsite()
    {
        string url = (visitWebsiteUrl ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(url))
        {
            Debug.LogWarning("[EventScene] visitWebsiteUrl is empty in Inspector.");
            return;
        }

        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url;
        }

        Application.OpenURL(url);
    }

    // ── UI Binding ────────────────────────────────────────────────────────────

    private void ApplyOverview(PlayerEventsOverviewDto overview)
    {
        if (overview == null) return;
        _overview = overview;
        _overviewFetchedUnscaledTime = Time.unscaledTime;

        if (!_hasUserSelectedTab)
            ChooseDefaultInitialTab();
        else if (FindEvent(_selectedEventKey) == null)
            _selectedEventKey = KeyLogin7Days;

        RefreshUI();
    }

    private void ChooseDefaultInitialTab()
    {
        string[] priority = { KeyLogin7Days, KeyX2FirstTopUp, KeyAscensionRewards, KeyVisitWebsite };
        for (int i = 0; i < priority.Length; i++)
        {
            if (priority[i] == KeyX2FirstTopUp &&
                (x2TopUpTabButton == null || !x2TopUpTabButton.gameObject.activeSelf))
                continue;

            var candidate = FindEvent(priority[i]);
            if (candidate != null && !IsEventFinishedOrEnded(candidate))
            {
                _selectedEventKey = priority[i];
                return;
            }
        }

        _selectedEventKey = KeyLogin7Days;
    }

    private bool IsEventFinishedOrEnded(EventItemStateDto ev)
    {
        if (ev == null) return true;
        if (!ev.isEnabled || ev.isTimeExpired || ev.isCompleted)
            return true;

        if (string.Equals(ev.eventType, "timed", StringComparison.OrdinalIgnoreCase))
        {
            long elapsed = Mathf.Max(0, Mathf.FloorToInt(Time.unscaledTime - _overviewFetchedUnscaledTime));
            if (ev.remainingSeconds - elapsed <= 0)
                return true;
        }

        return false;
    }

    private void RefreshUI()
    {
        if (_overview == null)
            return;

        BindTabButton(login7TabButton, _login7TabLabel, KeyLogin7Days, _login7NormalSprite, login7SelectedSprite, _login7BaseX);
        BindTabButton(x2TopUpTabButton, _x2TopUpTabLabel, KeyX2FirstTopUp, _x2TopUpNormalSprite, x2TopUpSelectedSprite, _x2TopUpBaseX);
        BindTabButton(ascensionTabButton, _ascensionTabLabel, KeyAscensionRewards, _ascensionNormalSprite, ascensionSelectedSprite, _ascensionBaseX);
        BindTabButton(visitWebsiteTabButton, _visitWebsiteTabLabel, KeyVisitWebsite, _visitWebsiteNormalSprite, visitWebsiteSelectedSprite, _visitWebsiteBaseX);

        var selected = FindEvent(_selectedEventKey);
        if (selected == null)
            return;

        if (eventNameText != null)
            eventNameText.text = selected.title;

        ApplySplashArt(_selectedEventKey);
        UpdateTimedHeaderLabel();

        bool showLogin7    = _selectedEventKey == KeyLogin7Days;
        bool showX2        = _selectedEventKey == KeyX2FirstTopUp;
        bool showAscension = _selectedEventKey == KeyAscensionRewards;
        bool showVisit     = _selectedEventKey == KeyVisitWebsite;

        if (login7DaysPanel != null) login7DaysPanel.SetActive(showLogin7);
        if (ascensionPanel != null) ascensionPanel.SetActive(showAscension);
        if (goButton != null) goButton.gameObject.SetActive(showX2 || showVisit);
        if (rewardButton != null) rewardButton.gameObject.SetActive(showVisit);

        if (showLogin7)
            BindLogin7DaysPanel(selected);
        else if (showX2)
            BindX2TopUpPanel(selected);
        else if (showAscension)
            BindAscensionPanel(selected);
        else if (showVisit)
            BindVisitWebsitePanel(selected);
    }

    private void BindTabButton(
        Button btn,
        TMP_Text label,
        string eventKey,
        Sprite normalSprite,
        Sprite selectedSprite,
        float baseAnchoredX)
    {
        if (btn == null) return;

        // Keep all tabs visible; always highlight the currently selected tab cleanly at full brightness
        btn.gameObject.SetActive(true);

        var ev = FindEvent(eventKey);
        bool isSelected = _selectedEventKey == eventKey;
        bool isFinished = IsEventFinishedOrEnded(ev);

        var img = btn.targetGraphic as UnityEngine.UI.Image ?? btn.GetComponent<UnityEngine.UI.Image>();
        if (img != null)
        {
            Sprite targetSprite = isSelected
                ? (selectedSprite != null ? selectedSprite : normalSprite)
                : normalSprite;

            if (targetSprite != null)
                img.sprite = targetSprite;

            if (isSelected)
            {
                // Selected tab ALWAYS highlights brightly at full gold — never dimmed even if completed/ended
                img.color = activeTabColor;
            }
            else if (isFinished)
            {
                // Subtle muted crimson (guard against legacy dark scene values like 0.42 gray)
                Color muted = completedTabColor;
                if (muted.r < 0.72f)
                    muted = new Color(0.80f, 0.76f, 0.76f, 1f);
                img.color = muted;
            }
            else
            {
                img.color = normalTabColor;
            }
        }

        // Subtle horizontal pop-out on the selected tab so the active selection is unmistakable
        if (btn.transform is RectTransform rt)
        {
            Vector2 pos = rt.anchoredPosition;
            pos.x = isSelected ? baseAnchoredX + SelectedTabSlideOffsetX : baseAnchoredX;
            rt.anchoredPosition = pos;
        }

        if (label != null)
        {
            if (isSelected)
            {
                label.color = selectedTabTextColor;
            }
            else if (isFinished)
            {
                Color mutedText = completedTabTextColor;
                if (mutedText.r < 0.78f)
                    mutedText = new Color(0.88f, 0.84f, 0.80f, 1f);
                label.color = mutedText;
            }
            else
            {
                label.color = normalTabTextColor;
            }
        }
    }

    private void ApplySplashArt(string eventKey)
    {
        if (splashArtImage == null) return;

        Sprite target = eventKey switch
        {
            KeyLogin7Days       => login7SplashSprite,
            KeyX2FirstTopUp     => x2TopUpSplashSprite,
            KeyAscensionRewards => ascensionSplashSprite,
            KeyVisitWebsite     => visitWebsiteSplashSprite,
            _                   => null
        };

        if (target != null)
            splashArtImage.sprite = target;
    }

    private void UpdateTimedHeaderLabel()
    {
        if (eventDurationText == null || _overview == null)
            return;

        var selected = FindEvent(_selectedEventKey);
        if (selected == null)
        {
            eventDurationText.text = string.Empty;
            return;
        }

        if (string.Equals(selected.eventType, "timed", StringComparison.OrdinalIgnoreCase))
        {
            if (!selected.isEnabled || selected.isTimeExpired)
            {
                eventDurationText.text = "Event Ended";
                return;
            }

            long elapsed = Mathf.Max(0, Mathf.FloorToInt(Time.unscaledTime - _overviewFetchedUnscaledTime));
            long rem = Math.Max(0L, selected.remainingSeconds - elapsed);

            if (rem <= 0 && selected.remainingSeconds > 0)
            {
                selected.isTimeExpired = true;
                RefreshUI();
                return;
            }

            string timeStr = FormatRemainingTime(rem);
            if (_selectedEventKey == KeyX2FirstTopUp && selected.x2FirstTopUpUsed)
                eventDurationText.text = $"Completed (Bonus Used) • {timeStr}";
            else if (selected.isCompleted)
                eventDurationText.text = $"Completed • {timeStr}";
            else
                eventDurationText.text = timeStr;
        }
        else if (_selectedEventKey == KeyAscensionRewards)
        {
            eventDurationText.text = selected.isCompleted
                ? $"Completed • Level {Mathf.Max(1, _overview.playerLevel)}"
                : $"Current Level: Lv.{Mathf.Max(1, _overview.playerLevel)}";
        }
        else if (_selectedEventKey == KeyVisitWebsite)
        {
            if (selected.websiteRewardClaimed || selected.isCompleted)
                eventDurationText.text = "Completed • Reward Claimed";
            else if (selected.websiteVisited)
                eventDurationText.text = "Reward unlocked! Tap Gem to claim";
            else
                eventDurationText.text = "Visit website to unlock reward";
        }
        else
        {
            eventDurationText.text = string.Empty;
        }
    }

    private static string FormatRemainingTime(long totalSeconds)
    {
        if (totalSeconds <= 0)
            return "Event Ended";

        long days = totalSeconds / 86400;
        long hours = (totalSeconds % 86400) / 3600;
        long minutes = (totalSeconds % 3600) / 60;

        if (days > 0)
            return $"{days}d {hours}h left";
        if (hours > 0)
            return $"{hours}h {minutes}m left";
        return $"{Math.Max(1L, minutes)}m left";
    }

    private void BindLogin7DaysPanel(EventItemStateDto ev)
    {
        bool eventEnded = !ev.isEnabled || ev.isTimeExpired;
        var slots = ev.loginDays;
        int count = slots != null ? slots.Length : 0;

        for (int i = 0; i < 7; i++)
        {
            bool hasSlot = i < count && slots[i] != null;
            int gems = hasSlot ? slots[i].rewardGems : 0;
            bool unlocked = hasSlot && slots[i].isUnlocked;
            bool claimed = hasSlot && slots[i].isClaimed;

            if (loginGemAmountTexts != null && i < loginGemAmountTexts.Length && loginGemAmountTexts[i] != null)
                loginGemAmountTexts[i].text = $"x{gems}";

            if (loginTickObjects != null && i < loginTickObjects.Length && loginTickObjects[i] != null)
                loginTickObjects[i].SetActive(claimed);

            // Hide Claim buttons on future locked days while keeping HorizontalLayoutGroup column alignment intact
            bool showClaimButton = unlocked || claimed;
            bool canClickClaim   = !eventEnded && unlocked && !claimed && !_isBusy;

            if (loginClaimButtons != null && i < loginClaimButtons.Length && loginClaimButtons[i] != null)
                SetClaimButtonVisibility(loginClaimButtons[i], showClaimButton, canClickClaim);

            if (loginClaimButtonTexts != null && i < loginClaimButtonTexts.Length && loginClaimButtonTexts[i] != null)
                loginClaimButtonTexts[i].text = claimed ? "Claimed" : "Claim";
        }
    }

    private static void SetClaimButtonVisibility(Button btn, bool visible, bool interactable)
    {
        if (btn == null) return;

        var cg = btn.GetComponent<CanvasGroup>();
        if (cg == null)
            cg = btn.gameObject.AddComponent<CanvasGroup>();

        cg.alpha          = visible ? 1f : 0f;
        cg.interactable   = visible && interactable;
        cg.blocksRaycasts = visible && interactable;
        btn.interactable  = visible && interactable;
    }

    private void BindX2TopUpPanel(EventItemStateDto ev)
    {
        bool eventEnded = !ev.isEnabled || ev.isTimeExpired;
        if (goButton != null)
            goButton.interactable = !eventEnded && !ev.x2FirstTopUpUsed && !_isBusy;
    }

    private void BindAscensionPanel(EventItemStateDto ev)
    {
        bool eventDisabled = !ev.isEnabled;
        var items = ev.ascensionItems;
        int count = items != null ? items.Length : 0;
        int uiLen = ascensionButtons != null ? ascensionButtons.Length : 0;

        for (int i = 0; i < uiLen; i++)
        {
            bool hasItem = i < count && items[i] != null;
            if (ascensionButtons[i] != null)
                ascensionButtons[i].gameObject.SetActive(hasItem);

            if (!hasItem) continue;

            var slot = items[i];
            if (ascensionLevelTexts != null && i < ascensionLevelTexts.Length && ascensionLevelTexts[i] != null)
                ascensionLevelTexts[i].text = slot.requiredLevel.ToString();

            if (ascensionAmountTexts != null && i < ascensionAmountTexts.Length && ascensionAmountTexts[i] != null)
                ascensionAmountTexts[i].text = $"x{slot.rewardGems}";

            if (ascensionTickObjects != null && i < ascensionTickObjects.Length && ascensionTickObjects[i] != null)
                ascensionTickObjects[i].SetActive(slot.isClaimed);

            if (ascensionButtons[i] != null)
                ascensionButtons[i].interactable = !eventDisabled && slot.isUnlocked && !slot.isClaimed && !_isBusy;
        }
    }

    private void BindVisitWebsitePanel(EventItemStateDto ev)
    {
        if (rewardAmountText != null)
            rewardAmountText.text = $"X{(ev.visitRewardGems > 0 ? ev.visitRewardGems : 1000)}";

        bool finished = !ev.isEnabled || ev.websiteRewardClaimed || ev.isCompleted;
        if (goButton != null)
            goButton.interactable = !finished && !_isBusy;

        if (rewardButton != null)
        {
            bool canClaim = !finished && ev.websiteVisited && !ev.websiteRewardClaimed && !_isBusy;
            rewardButton.interactable = canClaim;
        }
    }

    private EventItemStateDto FindEvent(string eventKey)
    {
        if (_overview?.events == null || string.IsNullOrEmpty(eventKey))
            return null;

        for (int i = 0; i < _overview.events.Length; i++)
        {
            var e = _overview.events[i];
            if (e != null && string.Equals(e.eventKey, eventKey, StringComparison.OrdinalIgnoreCase))
                return e;
        }
        return null;
    }

    // ── DTOs for JsonUtility ──────────────────────────────────────────────────

    [Serializable]
    private class LoginDaySlotDto
    {
        public int day;
        public int rewardGems;
        public bool isUnlocked;
        public bool isClaimed;
    }

    [Serializable]
    private class AscensionRewardSlotDto
    {
        public int requiredLevel;
        public int rewardGems;
        public bool isUnlocked;
        public bool isClaimed;
    }

    [Serializable]
    private class EventItemStateDto
    {
        public string eventKey;
        public string title;
        public string eventType;
        public bool isEnabled;
        public bool isTimeExpired;
        public bool isCompleted;
        public bool isVisible;
        public long remainingSeconds;
        public int cycleNumber;
        public int unlockedLoginDays;
        public LoginDaySlotDto[] loginDays;
        public bool x2FirstTopUpUsed;
        public AscensionRewardSlotDto[] ascensionItems;
        public int visitRewardGems;
        public bool websiteVisited;
        public bool websiteRewardClaimed;
    }

    [Serializable]
    private class PlayerEventsOverviewDto
    {
        public string todayDateKey;
        public int playerLevel;
        public int playerGems;
        public EventItemStateDto[] events;
    }

    [Serializable]
    private class EventActionResultDto
    {
        public bool success;
        public string message;
        public int rewardGemsGranted;
        public PlayerEventsOverviewDto overview;
    }
}
