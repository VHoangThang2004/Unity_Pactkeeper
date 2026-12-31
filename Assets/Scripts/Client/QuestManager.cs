using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Quest panel manager — left list + right detail.
/// API:
///   GET  /api/rewardrule/active          — active quest definitions
///   GET  /api/rewardprogress             — player progress records
///   POST /api/rewardprogress/{id}/claim  — claim a completed quest reward
/// </summary>
public class QuestManager : MonoBehaviour
{
    // ── DTOs ──────────────────────────────────────────────────────────────────

    public class QuestDisplayData
    {
        public RewardRuleDto     rule;
        public RewardProgressDto progress;
    }

    [System.Serializable]
    public class RewardConditionDto { public string field; public string op; public string value; }

    [System.Serializable]
    public class RewardDto
    {
        public string type;         // "Unit"|"Weapon"|"Trinket"|"Gems"
        public int    definitionId;
        public int    classId;
        public int    amount;
    }

    [System.Serializable]
    public class RewardRuleDto
    {
        public string               id;
        public string               title;
        public string               description;
        public string               actionType;   // "MatchResult"|"GachaPull"|"StoryProgress"|"Purchase"
        public RewardConditionDto[] conditions;
        public string               accumulateField;
        public int                  targetCount;
        public RewardDto            reward;
        public bool                 isActive;
    }

    [System.Serializable]
    public class RewardProgressDto
    {
        public string id;
        public string ruleId;
        public int    currentCount;
        public bool   isCompleted;
        public string completedAt;
        public bool   isReceived;
        public string receivedAt;
    }

    [System.Serializable] private class RuleArrayWrapper     { public RewardRuleDto[]     items; }
    [System.Serializable] private class ProgressArrayWrapper { public RewardProgressDto[] items; }

    // ── Inspector ─────────────────────────────────────────────────────────────

    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig   sceneConfig;

    [Header("Scene Mode")]
    [SerializeField] private bool isStandaloneScene = false;

    [Header("Registries")]
    [SerializeField] private WeaponDefinitionRegistry  weaponRegistry;
    [SerializeField] private TrinketDefinitionRegistry trinketRegistry;
    [SerializeField] private ClassDefinitionRegistry   classRegistry;
    [SerializeField] private UnitPrefabRegistry        unitPrefabRegistry;
    [SerializeField] private Sprite                    gemDefaultSprite;

    [Header("Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button     closeButton;
    [SerializeField] private Button     backButton;

    [Header("Quest Tab (mở bằng 4 nút menu, đóng bằng BackButton)")]
    [Tooltip("GameObject QuestTab. Để trống thì tự tìm con tên 'QuestTab' của panel.")]
    [SerializeField] private GameObject questTab;
    [SerializeField] private Button entryMatchButton;
    [SerializeField] private Button entryGachaButton;
    [SerializeField] private Button entryStoryButton;
    [SerializeField] private Button entryPurchaseButton;

    // ── Filter Tab Buttons (All / MatchResult / GachaPull / StoryProgress / Purchase) ──

    [Header("Filter Tabs — Buttons")]
    [SerializeField] private Button filterAllButton;
    [SerializeField] private Button filterMatchButton;
    [SerializeField] private Button filterGachaButton;
    [SerializeField] private Button filterStoryButton;
    [SerializeField] private Button filterPurchaseButton;

    [Header("Filter Tabs — Selected Sprite (dùng chung cho cả 5 nút)")]
    [SerializeField] private Sprite tabSelectedSprite;

    [Header("Left Panel — Quest List")]
    [SerializeField] private Transform  questListContainer;
    [SerializeField] private GameObject questItemPrefab;
    [SerializeField] private GameObject emptyStatePanel;

    [Header("Right Panel — Quest Detail")]
    [SerializeField] private GameObject detailPanel;
    [SerializeField] private GameObject detailEmptyState;

    [SerializeField] private TMP_Text detailQuestNameText;
    [SerializeField] private Image    detailActionTypeImage;  // icon theo actionType

    [Header("Action Type Icons")]
    [Tooltip("Index: 0=MatchResult, 1=GachaPull, 2=StoryProgress, 3=Purchase")]
    [SerializeField] private Sprite[] actionTypeSprites;
    [SerializeField] private TMP_Text detailDescriptionText;

    [SerializeField] private TMP_Text detailProgressText;
    [SerializeField] private Slider   detailProgressBar;

    // Reward box
    [SerializeField] private TMP_Text detailRewardDetailsText;  // "Gems  x 200" / "Weapon  x 1"
    [SerializeField] private Image    detailRewardIcon;
    [SerializeField] private Image    detailRewardFrame;

    [SerializeField] private TMP_Text detailStatusText;
    [SerializeField] private Button   claimButton;
    [SerializeField] private TMP_Text claimButtonText;
    [SerializeField] private Button   trackButton;
    [SerializeField] private Button   goButton;

    // ── Runtime ───────────────────────────────────────────────────────────────

    private List<QuestDisplayData>  allQuests    = new();
    private readonly List<QuestItem> _spawnedItems = new();
    private QuestItem               selectedItem;
    private QuestDisplayData        selectedData;
    private Dictionary<string, int> questNumberMap = new();
    private string                  currentFilter  = "All";

    // Sprite gốc của từng tab — lưu lúc Awake để restore khi deselect
    private Sprite _origSpriteAll, _origSpriteMatch, _origSpriteGacha, _origSpriteStory, _origSpritePurchase;

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    void Awake()
    {
        if (closeButton != null) closeButton.onClick.AddListener(OnCloseClick);
        if (backButton  != null) backButton.onClick.AddListener(OnBackClick);
        if (claimButton != null) claimButton.onClick.AddListener(OnClickClaim);
        if (trackButton != null) trackButton.onClick.AddListener(OnClickTrack);
        if (goButton != null) goButton.onClick.AddListener(OnClickGo);
        EnsureTrackLabel();

        if (filterAllButton      != null) filterAllButton.onClick.AddListener(() => SetFilter("All"));
        if (filterMatchButton    != null) filterMatchButton.onClick.AddListener(() => SetFilter("MatchResult"));
        if (filterGachaButton    != null) filterGachaButton.onClick.AddListener(() => SetFilter("GachaPull"));
        if (filterStoryButton    != null) filterStoryButton.onClick.AddListener(() => SetFilter("StoryProgress"));
        if (filterPurchaseButton != null) filterPurchaseButton.onClick.AddListener(() => SetFilter("Purchase"));

        if (questTab == null && panel != null)
        {
            Transform found = panel.transform.Find("QuestTab");
            if (found != null) questTab = found.gameObject;
        }
        if (entryMatchButton    != null) entryMatchButton.onClick.AddListener(() => OpenQuestTab("MatchResult"));
        if (entryGachaButton    != null) entryGachaButton.onClick.AddListener(() => OpenQuestTab("GachaPull"));
        if (entryStoryButton    != null) entryStoryButton.onClick.AddListener(() => OpenQuestTab("StoryProgress"));
        if (entryPurchaseButton != null) entryPurchaseButton.onClick.AddListener(() => OpenQuestTab("Purchase"));
        // Lưu sprite gốc (đã set sẵn trên scene) để restore khi deselect
        _origSpriteAll      = GetButtonSprite(filterAllButton);
        _origSpriteMatch    = GetButtonSprite(filterMatchButton);
        _origSpriteGacha    = GetButtonSprite(filterGachaButton);
        _origSpriteStory    = GetButtonSprite(filterStoryButton);
        _origSpritePurchase = GetButtonSprite(filterPurchaseButton);

        if (isStandaloneScene)
        {
            if (!PlayerSession.IsLoggedIn)
            {
                SceneManager.LoadScene(sceneConfig.mainMenuScene);
                return;
            }
            if (panel != null) panel.SetActive(true);
            HideQuestTab();
            HideDetailPanel();
            StartCoroutine(LoadQuestsCoroutine());
        }
        else
        {
            HidePanel();
            HideDetailPanel();
        }
    }

    void OnDestroy()
    {
        if (closeButton != null) closeButton.onClick.RemoveListener(OnCloseClick);
        if (backButton  != null) backButton.onClick.RemoveListener(OnBackClick);
        if (claimButton != null) claimButton.onClick.RemoveListener(OnClickClaim);
        if (trackButton != null) trackButton.onClick.RemoveListener(OnClickTrack);
        if (goButton != null) goButton.onClick.RemoveListener(OnClickGo);

        if (filterAllButton      != null) filterAllButton.onClick.RemoveAllListeners();
        if (filterMatchButton    != null) filterMatchButton.onClick.RemoveAllListeners();
        if (filterGachaButton    != null) filterGachaButton.onClick.RemoveAllListeners();
        if (filterStoryButton    != null) filterStoryButton.onClick.RemoveAllListeners();
        if (filterPurchaseButton != null) filterPurchaseButton.onClick.RemoveAllListeners();
        if (entryMatchButton     != null) entryMatchButton.onClick.RemoveAllListeners();
        if (entryGachaButton     != null) entryGachaButton.onClick.RemoveAllListeners();
        if (entryStoryButton     != null) entryStoryButton.onClick.RemoveAllListeners();
        if (entryPurchaseButton  != null) entryPurchaseButton.onClick.RemoveAllListeners();
    }

    // ── Public API ────────────────────────────────────────────────────────────

    public void Open()
    {
        if (panel != null) panel.SetActive(true);
        HideDetailPanel();
        selectedItem = null;
        selectedData = null;
        StartCoroutine(LoadQuestsCoroutine());
    }

    public void Close()
    {
        if (isStandaloneScene)
        {
            UISceneTransition.LoadScene(sceneConfig.mainMenuScene);
        }
        else
        {
            HidePanel();
            HideDetailPanel();
            ClearList();
            selectedItem = null;
            selectedData = null;
        }
    }

    void OnCloseClick()
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Cancel);
        Close();
    }

    // BackButton: ở scene standalone chỉ tắt QuestTab (thoát scene dùng closeButton).
    void OnBackClick()
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Cancel);
        if (isStandaloneScene && questTab != null) CloseQuestTab();
        else Close();
    }

    // ── Quest Tab ─────────────────────────────────────────────────────────────

    /// <summary>Mở QuestTab và lọc theo actionType (MatchResult / GachaPull / StoryProgress / Purchase).</summary>
    public void OpenQuestTab(string filter)
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.TabOpen);
        if (questTab != null) questTab.SetActive(true);
        SetFilter(filter);
    }

    public void CloseQuestTab()
    {
        HideQuestTab();
        HideDetailPanel();
        selectedItem = null;
        selectedData = null;
    }

    void HideQuestTab() { if (questTab != null) questTab.SetActive(false); }

    // ── Filter ────────────────────────────────────────────────────────────────

    void SetFilter(string filter)
    {
        currentFilter = filter;
        UpdateTabSprites();
        RenderList(preferredRuleId: null, autoSelectFirst: true);
    }

    void UpdateTabSprites()
    {
        SetTabSprite(filterAllButton,      currentFilter == "All",           tabSelectedSprite, _origSpriteAll);
        SetTabSprite(filterMatchButton,    currentFilter == "MatchResult",   tabSelectedSprite, _origSpriteMatch);
        SetTabSprite(filterGachaButton,    currentFilter == "GachaPull",     tabSelectedSprite, _origSpriteGacha);
        SetTabSprite(filterStoryButton,    currentFilter == "StoryProgress", tabSelectedSprite, _origSpriteStory);
        SetTabSprite(filterPurchaseButton, currentFilter == "Purchase",      tabSelectedSprite, _origSpritePurchase);
    }

    static void SetTabSprite(Button btn, bool isActive, Sprite activeSprite, Sprite normalSprite)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img == null) return;
        var target = isActive ? activeSprite : normalSprite;
        if (target != null) img.sprite = target;
    }

    static Sprite GetButtonSprite(Button btn)
    {
        if (btn == null) return null;
        var img = btn.GetComponent<Image>();
        return img != null ? img.sprite : null;
    }

    // ── Called by QuestItem ───────────────────────────────────────────────────

    public void OnQuestSelected(QuestItem item, QuestDisplayData data)
    {
        if (selectedItem != null) selectedItem.SetSelected(false);
        selectedItem = item;
        selectedData = data;
        selectedItem.SetSelected(true);
        ShowDetail(data);
    }

    public int GetQuestNumber(string ruleId)
    {
        questNumberMap.TryGetValue(ruleId, out int n);
        return n;
    }

    public string GetQuestTitle(RewardRuleDto rule)
    {
        if (rule != null && !string.IsNullOrWhiteSpace(rule.title))       return rule.title;
        if (rule != null && !string.IsNullOrWhiteSpace(rule.description)) return rule.description;
        int num = rule != null ? GetQuestNumber(rule.id) : 0;
        return num > 0 ? $"Quest #{num}" : "Quest";
    }

    // ── Data loading ──────────────────────────────────────────────────────────

    IEnumerator LoadQuestsCoroutine()
    {
        ClearList();
        allQuests.Clear();
        questNumberMap.Clear();

        Transform listHost = questListContainer != null && questListContainer.parent != null
            ? questListContainer.parent
            : (questTab != null ? questTab.transform : (panel != null ? panel.transform : null));
        if (emptyStatePanel != null) emptyStatePanel.SetActive(false);
        ComponentLoadingView.Show(listHost, "Loading Quests");

        weaponRegistry?.Init();
        trinketRegistry?.Init();
        classRegistry?.Init();
        unitPrefabRegistry?.Init();

        RewardRuleDto[] rules = null;
        using (var req = UnityWebRequest.Get($"{config.backendUrl}/api/rewardrule/active"))
        {
            config.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                ComponentLoadingView.Hide(listHost);
                ShowEmptyState();
                yield break;
            }
            rules = JsonUtility.FromJson<RuleArrayWrapper>("{\"items\":" + req.downloadHandler.text + "}").items;
        }

        if (rules == null || rules.Length == 0)
        {
            ComponentLoadingView.Hide(listHost);
            ShowEmptyState();
            yield break;
        }

        RewardProgressDto[] progressList = null;
        using (var req = UnityWebRequest.Get($"{config.backendUrl}/api/rewardprogress"))
        {
            config.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
                progressList = JsonUtility.FromJson<ProgressArrayWrapper>("{\"items\":" + req.downloadHandler.text + "}").items;
        }

        var progressMap = new Dictionary<string, RewardProgressDto>();
        if (progressList != null)
            foreach (var p in progressList)
                if (!string.IsNullOrEmpty(p.ruleId)) progressMap[p.ruleId] = p;

        int number = 1;
        foreach (var rule in rules)
        {
            progressMap.TryGetValue(rule.id ?? "", out var progress);
            if (!string.IsNullOrEmpty(rule.id)) questNumberMap[rule.id] = number++;
            allQuests.Add(new QuestDisplayData { rule = rule, progress = progress });
        }

        string pendingFocusId = QuestTrackPresenter.ConsumePendingFocusRuleId();
        if (!string.IsNullOrEmpty(pendingFocusId) && HasQuestRule(pendingFocusId))
        {
            if (questTab != null && !questTab.activeSelf)
                questTab.SetActive(true);
            currentFilter = "All";
            UpdateTabSprites();
            RenderList(preferredRuleId: pendingFocusId, autoSelectFirst: true);
        }
        else
        {
            bool tabOpen = questTab == null || questTab.activeInHierarchy;
            UpdateTabSprites();
            RenderList(preferredRuleId: null, autoSelectFirst: tabOpen);
        }

        RefreshEntryDots();
        ComponentLoadingView.Hide(listHost);
    }

    bool HasQuestRule(string ruleId)
    {
        if (string.IsNullOrEmpty(ruleId)) return false;
        for (int i = 0; i < allQuests.Count; i++)
        {
            if (allQuests[i]?.rule != null && allQuests[i].rule.id == ruleId)
                return true;
        }
        return false;
    }

    void RenderList(string preferredRuleId = null, bool autoSelectFirst = false)
    {
        ClearList();
        selectedItem = null;
        selectedData = null;

        var filtered = GetFilteredQuests();
        if (filtered.Count == 0)
        {
            ShowEmptyState();
            HideDetailPanel();
            return;
        }
        HideEmptyState();

        QuestItem targetItem = null;
        foreach (var questData in filtered)
        {
            var obj  = Instantiate(questItemPrefab, questListContainer);
            var item = obj.GetComponent<QuestItem>();
            if (item == null) continue;

            item.Setup(questData, this);
            _spawnedItems.Add(item);

            if (targetItem == null && !string.IsNullOrEmpty(preferredRuleId) && item.RuleId == preferredRuleId)
                targetItem = item;
        }

        if (targetItem == null && autoSelectFirst && _spawnedItems.Count > 0)
            targetItem = _spawnedItems[0];

        if (targetItem != null)
            OnQuestSelected(targetItem, targetItem.Data);
        else
            HideDetailPanel();
    }

    List<QuestDisplayData> GetFilteredQuests()
    {
        var result = new List<QuestDisplayData>(allQuests.Count);
        foreach (var q in allQuests)
        {
            if (q?.rule == null) continue;
            if (currentFilter == "All" || MatchesFilter(q.rule.actionType, currentFilter))
                result.Add(q);
        }

        result.Sort((a, b) =>
        {
            int pa = GetQuestSortPriority(a);
            int pb = GetQuestSortPriority(b);
            if (pa != pb) return pa.CompareTo(pb);
            return GetQuestNumber(a.rule?.id ?? string.Empty).CompareTo(GetQuestNumber(b.rule?.id ?? string.Empty));
        });

        return result;
    }

    static int GetQuestSortPriority(QuestDisplayData q)
    {
        var p = q?.progress;
        if (p != null && p.isCompleted && !p.isReceived) return 0; // Claimable first
        if (p != null && p.isReceived)                   return 4; // Claimed last
        if (QuestTrackPresenter.IsTracking(q?.rule?.id)) return 1; // Currently tracked
        if (p != null && p.currentCount > 0)             return 2; // In progress
        return 3;                                                  // Not started
    }

    static bool MatchesFilter(string actionType, string filter)
    {
        if (string.IsNullOrEmpty(filter) || filter == "All")
            return true;
        if (filter == "Purchase")
            return actionType == "Purchase" || actionType == "ShopPurchase";
        return actionType == filter;
    }

    // ── Detail panel ──────────────────────────────────────────────────────────

    void ShowDetail(QuestDisplayData data)
    {
        if (detailPanel      != null) detailPanel.SetActive(true);
        if (detailEmptyState != null) detailEmptyState.SetActive(false);

        var rule     = data.rule;
        var progress = data.progress;

        if (detailQuestNameText   != null) detailQuestNameText.text = GetQuestTitle(rule);

        // Action type icon
        if (detailActionTypeImage != null)
            detailActionTypeImage.sprite = GetActionTypeSprite(rule.actionType);
        if (detailDescriptionText != null)
            detailDescriptionText.text = !string.IsNullOrWhiteSpace(rule.description)
                ? rule.description
                : BuildDescription(rule);

        int target  = Mathf.Max(rule.targetCount, 1);
        int current = Mathf.Min(progress?.currentCount ?? 0, target);

        if (detailProgressText != null) detailProgressText.text = $"Progress: {current} / {target}";
        if (detailProgressBar  != null) { detailProgressBar.minValue = 0; detailProgressBar.maxValue = target; detailProgressBar.value = current; }

        if (rule.reward != null)
        {
            if (detailRewardDetailsText != null)
                detailRewardDetailsText.text = BuildRewardText(rule.reward);
            ApplyRewardVisuals(rule.reward);
        }

        if (detailStatusText != null) detailStatusText.text = GetStatusLabel(progress);
        RefreshQuestActions(data);
    }

    void RefreshQuestActions(QuestDisplayData data)
    {
        var progress = data?.progress;
        bool completed = progress != null && progress.isCompleted;
        bool claimed = progress != null && progress.isReceived;

        if (trackButton != null) trackButton.gameObject.SetActive(!completed);
        if (goButton != null) goButton.gameObject.SetActive(!completed);
        if (claimButton != null) claimButton.gameObject.SetActive(completed);

        if (completed)
        {
            if (claimButton != null) claimButton.interactable = !claimed;
            if (claimButtonText != null)
            {
                RememberTextColor(claimButtonText, ref _claimTextColor, ref _claimTextColorSaved);
                claimButtonText.text = claimed ? "Claimed" : "Claim";
                claimButtonText.color = claimed ? DoneTextColor : _claimTextColor;
            }
            return;
        }

        var label = trackButton != null ? trackButton.GetComponentInChildren<TMP_Text>(true) : null;
        if (label != null)
        {
            RememberTextColor(label, ref _trackTextColor, ref _trackTextColorSaved);
            bool tracking = QuestTrackPresenter.IsTracking(data?.rule?.id);
            label.text = tracking ? "Untrack" : "Track";
            label.color = tracking ? TrackedTextColor : _trackTextColor;
        }
    }

    static readonly Color DoneTextColor    = new Color(0.25f, 0.8f, 0.3f, 1f);
    static readonly Color TrackedTextColor = new Color32(0xFF, 0xE0, 0x7D, 0xFF); // #FFE07D readable warm gold
    Color _claimTextColor;
    Color _trackTextColor;
    bool _claimTextColorSaved;
    bool _trackTextColorSaved;

    static void RememberTextColor(TMP_Text label, ref Color saved, ref bool savedFlag)
    {
        if (savedFlag)
            return;
        saved = label.color;
        savedFlag = true;
    }

    void OnClickTrack()
    {
        if (selectedData?.rule == null || string.IsNullOrEmpty(selectedData.rule.id))
            return;
        if (selectedData.progress != null && selectedData.progress.isCompleted)
            return;

        if (QuestTrackPresenter.IsTracking(selectedData.rule.id))
        {
            QuestTrackPresenter.Forget();
            CombatActionNoticeUI.Show("Stopped tracking quest", CombatNoticeTone.Warning, playSoftSfx: false);
        }
        else
        {
            string title = GetQuestTitle(selectedData.rule);
            string body = !string.IsNullOrWhiteSpace(selectedData.rule.description)
                ? selectedData.rule.description
                : title;
            QuestTrackPresenter.Remember(selectedData.rule.id, selectedData.rule.actionType, body);
            CombatActionNoticeUI.Show($"Tracking quest: {title}", CombatNoticeTone.Warning, playSoftSfx: false);
        }

        RefreshTrackedBadges();
        RefreshQuestActions(selectedData);
    }

    void RefreshTrackedBadges()
    {
        for (int i = 0; i < _spawnedItems.Count; i++)
        {
            var item = _spawnedItems[i];
            if (item == null) continue;
            bool completed = item.Data?.progress != null && item.Data.progress.isCompleted;
            item.SetTracked(!completed && QuestTrackPresenter.IsTracking(item.RuleId));
        }
    }

    void OnClickGo()
    {
        if (selectedData?.rule == null)
            return;

        QuestTrackPresenter.Go(selectedData.rule.actionType, sceneConfig, null);
    }

    void EnsureTrackLabel()
    {
        if (trackButton == null || trackButton.GetComponentInChildren<TMP_Text>(true) != null)
            return;

        var labelObject = new GameObject("Text", typeof(RectTransform));
        labelObject.transform.SetParent(trackButton.transform, false);
        var rect = labelObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        var label = labelObject.AddComponent<TextMeshProUGUI>();
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = 18;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        label.text = "Track";
    }

    void RefreshEntryDots()
    {
        SetEntryDot(entryStoryButton, HasClaimable("StoryProgress"));
        SetEntryDot(entryGachaButton, HasClaimable("GachaPull"));
        SetEntryDot(entryMatchButton, HasClaimable("MatchResult"));
        SetEntryDot(entryPurchaseButton, HasClaimable("Purchase"));
    }

    bool HasClaimable(string actionType)
    {
        foreach (var quest in allQuests)
        {
            if (quest.rule == null || !MatchesFilter(quest.rule.actionType, actionType) || quest.progress == null)
                continue;
            if (quest.progress.isCompleted && !quest.progress.isReceived)
                return true;
        }

        return false;
    }

    static void SetEntryDot(Button button, bool show)
    {
        if (button == null)
            return;

        foreach (Transform child in button.transform)
        {
            if (!child.name.StartsWith("NotificationDot"))
                continue;
            if (child.gameObject.activeSelf != show)
                child.gameObject.SetActive(show);
        }
    }

    // ── Claim ─────────────────────────────────────────────────────────────────

    void OnClickClaim()
    {
        if (selectedData?.progress == null) return;
        if (!selectedData.progress.isCompleted || selectedData.progress.isReceived) return;
        StartCoroutine(ClaimCoroutine(selectedData));
    }

    IEnumerator ClaimCoroutine(QuestDisplayData data)
    {
        if (claimButton != null) claimButton.interactable = false;

        using var req = new UnityWebRequest($"{config.backendUrl}/api/rewardprogress/{data.progress.id}/claim", "POST");
        req.uploadHandler   = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Quest] Claim failed: {req.error}");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Error);
            CombatActionNoticeUI.Show("Failed to claim reward. Please try again.", CombatNoticeTone.Error, playSoftSfx: false);
            if (claimButton != null) claimButton.interactable = true;
            yield break;
        }

        data.progress.isReceived = true;

        if (QuestTrackPresenter.IsTracking(data.rule?.id))
            QuestTrackPresenter.Forget();

        RewardDto reward = data.rule?.reward;
        int gems = reward != null && (string.IsNullOrEmpty(reward.type) || reward.type == "Gems") ? reward.amount : 0;
        int balance = -1;
        if (gems > 0)
        {
            using var profile = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile");
            config.SetHeaders(profile, PlayerSession.Token);
            profile.timeout = 3; // without the balance only the text shows
            yield return profile.SendWebRequest();
            if (profile.result == UnityWebRequest.Result.Success)
                balance = JsonUtility.FromJson<PlayerProfileResponse>(profile.downloadHandler.text)?.gems ?? -1;
        }
        ResolveRewardSprites(reward, out Sprite rewardIcon, out _);
        RewardMoment.Quick(claimButton != null ? (RectTransform)claimButton.transform : null, BuildClaimToastRewardText(reward), rewardIcon, gems, balance);

        RenderList(preferredRuleId: data.rule?.id, autoSelectFirst: true);
        RefreshEntryDots();
    }

    // ── Reward visuals ────────────────────────────────────────────────────────

    void ResolveRewardSprites(RewardDto reward, out Sprite iconSprite, out Sprite frameSprite)
    {
        iconSprite  = gemDefaultSprite;
        frameSprite = null;
        if (reward == null) return;

        switch (reward.type)
        {
            case "Unit":
                Sprite body = unitPrefabRegistry?.Get(reward.definitionId)?.GetComponent<ClientUnit>()?.unitImg;
                iconSprite = body ?? gemDefaultSprite;
                if (classRegistry != null)
                    frameSprite = classRegistry.GetFullFrame(reward.classId) ?? classRegistry.GetHalfFrame(reward.classId);
                break;
            case "Weapon":
                iconSprite = weaponRegistry?.GetIcon(reward.definitionId) ?? gemDefaultSprite;
                break;
            case "Trinket":
                iconSprite = trinketRegistry?.GetIcon(reward.definitionId) ?? gemDefaultSprite;
                break;
            default:
                iconSprite = gemDefaultSprite;
                break;
        }
    }

    void ApplyRewardVisuals(RewardDto reward)
    {
        ResolveRewardSprites(reward, out Sprite iconSprite, out Sprite frameSprite);

        if (detailRewardIcon != null)
            detailRewardIcon.sprite = iconSprite;

        if (detailRewardFrame != null)
        {
            bool showFrame = frameSprite != null;
            if (showFrame) detailRewardFrame.sprite = frameSprite;
            detailRewardFrame.gameObject.SetActive(showFrame);
        }
    }

    string BuildClaimToastRewardText(RewardDto reward)
    {
        if (reward == null) return "Reward Received";
        if (string.IsNullOrEmpty(reward.type) || reward.type == "Gems")
            return $"+{reward.amount} Gems";

        string name = GetRewardName(reward);
        return reward.amount > 1 ? $"{name} x{reward.amount}" : $"+1 {name}";
    }

    // ── Text helpers ──────────────────────────────────────────────────────────

    Sprite GetActionTypeSprite(string actionType)
    {
        if (actionTypeSprites == null || actionTypeSprites.Length == 0) return null;

        int index = actionType switch
        {
            "MatchResult"   => 0,
            "GachaPull"     => 1,
            "StoryProgress" => 2,
            "Purchase"      => 3,
            "ShopPurchase"  => 3,
            _               => -1
        };

        return index >= 0 && index < actionTypeSprites.Length ? actionTypeSprites[index] : null;
    }

    string BuildRewardText(RewardDto reward)
    {
        if (reward == null) return string.Empty;
        return $"{GetRewardName(reward)}  x {reward.amount}";
    }

    string GetRewardName(RewardDto reward)
    {
        switch (reward.type)
        {
            case "Weapon":  return weaponRegistry?.GetDefinition(reward.definitionId)?.name  ?? "Weapon";
            case "Trinket": return trinketRegistry?.GetDefinition(reward.definitionId)?.name ?? "Trinket";
            case "Unit":    return unitPrefabRegistry?.GetName(reward.definitionId)           ?? "Unit";
            default:        return "Gems";
        }
    }

    static string BuildDescription(RewardRuleDto rule)
    {
        if (rule == null) return string.Empty;
        string CondVal(string field)
        {
            if (rule.conditions == null) return null;
            foreach (var c in rule.conditions)
                if (string.Equals(c.field, field, System.StringComparison.OrdinalIgnoreCase)) return c.value;
            return null;
        }

        int    t = rule.targetCount;
        string s = t > 1 ? "s" : "";

        switch (rule.actionType)
        {
            case "MatchResult":
                bool mustWin = string.Equals(CondVal("won"), "true", System.StringComparison.OrdinalIgnoreCase);
                string alive = CondVal("unitsAlive");
                if (mustWin && !string.IsNullOrEmpty(alive)) return $"Win {t} match{s} with at least {alive} units surviving.";
                if (mustWin) return $"Win {t} match{s}.";
                return $"Complete {t} match{s}.";

            case "GachaPull":
                if (string.Equals(rule.accumulateField, "pullCount", System.StringComparison.OrdinalIgnoreCase))
                    return $"Perform a total of {t} gacha pull{s}.";
                string tier = CondVal("rarestTier");
                if (!string.IsNullOrEmpty(tier))
                    return $"Pull a {(tier == "3" ? "unit (Tier 3)" : $"Tier {tier} item")} from gacha.";
                return $"Perform {t} gacha pull{s}.";

            case "Purchase":
                return string.Equals(rule.accumulateField, "gemsAmount", System.StringComparison.OrdinalIgnoreCase)
                    ? $"Spend a total of {t} gems on purchases."
                    : $"Complete {t} top-up purchase{s}.";

            case "ShopPurchase":
                return string.Equals(rule.accumulateField, "gemsSpent", System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(rule.accumulateField, "gemsAmount", System.StringComparison.OrdinalIgnoreCase)
                    ? $"Spend a total of {t} gems in the shop."
                    : $"Purchase {t} item{s} in the shop.";

            case "StoryProgress":
                string ch = CondVal("chapterId");
                return !string.IsNullOrEmpty(ch) ? $"Complete Chapter {ch} of the story mode." : $"Reach story milestone {t}.";

            default:
                return $"Complete this quest {t} time{s}.";
        }
    }

    static string FormatActionType(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        var sb = new System.Text.StringBuilder();
        sb.Append(char.ToUpper(raw[0]));
        for (int i = 1; i < raw.Length; i++)
        {
            if (char.IsUpper(raw[i]) && !char.IsUpper(raw[i - 1])) sb.Append(' ');
            sb.Append(raw[i]);
        }
        return sb.ToString();
    }

    static string GetStatusLabel(RewardProgressDto p)
    {
        if (p == null)       return "Status: Not Started";
        if (p.isReceived)    return "Status: Claimed";
        if (p.isCompleted)   return "Status: Completed - Ready to Claim";
        return "Status: In Progress";
    }

    // ── UI helpers ────────────────────────────────────────────────────────────

    void HidePanel()      { if (panel != null) panel.SetActive(false); }
    void HideDetailPanel()
    {
        if (detailPanel      != null) detailPanel.SetActive(false);
        if (detailEmptyState != null) detailEmptyState.SetActive(true);
        if (trackButton != null) trackButton.gameObject.SetActive(false);
        if (goButton != null) goButton.gameObject.SetActive(false);
        if (claimButton != null) claimButton.gameObject.SetActive(false);
    }
    void ClearList()
    {
        _spawnedItems.Clear();
        if (questListContainer == null) return;
        foreach (Transform t in questListContainer) Destroy(t.gameObject);
    }
    void ShowEmptyState() { if (emptyStatePanel != null) emptyStatePanel.SetActive(true); }
    void HideEmptyState() { if (emptyStatePanel != null) emptyStatePanel.SetActive(false); }
}
