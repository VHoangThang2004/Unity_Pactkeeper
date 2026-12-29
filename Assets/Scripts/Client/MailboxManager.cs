using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Mailbox UI manager. Fetches notifications from backend and displays them.
/// Wire UI in the Inspector; panel starts hidden until Open() is called.
/// </summary>
public class MailboxManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;

    [Header("Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button closeButton;

    [Header("Left Panel - List")]
    [SerializeField] private Transform notificationListContainer;
    [SerializeField] private GameObject notificationItemPrefab;
    [SerializeField] private Button readAllButton;

    [Header("Right Panel - Detail")]
    [SerializeField] private GameObject detailPanel;
    [SerializeField] private TMP_Text detailTitleText;
    [SerializeField] private TMP_Text detailMessageText;
    [SerializeField] private TMP_Text detailTimeText;
    [SerializeField] private Image detailTypeIcon;
    [SerializeField] private GameObject detailEmptyState;

    [Header("Reward Claim")]
    [SerializeField] private Button claimButton;
    [SerializeField] private Image rewardImage;
    [SerializeField] private TMP_Text rewardAmountText;

    [Header("Empty State")]
    [SerializeField] private GameObject emptyStatePanel;

    [Header("Filters")]
    [SerializeField] private Button allButton;
    [SerializeField] private Button systemButton;
    [SerializeField] private Button noticeButton;

    [Header("Type Icons")]
    [SerializeField] private NotificationTypeIcon[] typeIcons;

    static readonly Color32 ActiveFilterColor = new Color32(0xA9, 0xA9, 0xA9, 0xFF);

    enum MailFilter { All, System, Notice }

    readonly List<NotificationDto> notifications = new List<NotificationDto>();
    readonly List<NotificationItem> spawnedItems = new List<NotificationItem>();
    NotificationItem selectedItem;
    MailFilter filter = MailFilter.All;
    Color allDefaultColor = Color.white;
    Color systemDefaultColor = Color.white;
    Color noticeDefaultColor = Color.white;

    void Awake()
    {
        if (closeButton != null)
            closeButton.onClick.AddListener(Close);
        if (readAllButton != null)
            readAllButton.onClick.AddListener(ReadAll);
        if (claimButton != null)
            claimButton.onClick.AddListener(ClaimSelectedReward);

        PrepareFilterButton(allButton, MailFilter.All, ref allDefaultColor);
        PrepareFilterButton(systemButton, MailFilter.System, ref systemDefaultColor);
        PrepareFilterButton(noticeButton, MailFilter.Notice, ref noticeDefaultColor);
        ApplyFilterColors();

        HidePanel();
        HideDetailPanel();
        HideRewardSection();
    }

    void OnDestroy()
    {
        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);
        if (readAllButton != null)
            readAllButton.onClick.RemoveListener(ReadAll);
        if (claimButton != null)
            claimButton.onClick.RemoveListener(ClaimSelectedReward);
        if (allButton != null)
            allButton.onClick.RemoveAllListeners();
        if (systemButton != null)
            systemButton.onClick.RemoveAllListeners();
        if (noticeButton != null)
            noticeButton.onClick.RemoveAllListeners();
    }

    public void Open()
    {
        this.OpenPanel(panel);
        HideDetailPanel();
        selectedItem = null;
        filter = MailFilter.All;
        ApplyFilterColors();
        StartCoroutine(LoadNotifications());
    }

    public void Close()
    {
        this.ClosePanel(panel);
        HideDetailPanel();
        selectedItem = null;
    }

    IEnumerator LoadNotifications()
    {
        if (config == null)
        {
            Debug.LogError("[Mailbox] Config is null!");
            yield break;
        }

        // Clear existing items
        foreach (Transform child in notificationListContainer)
            Destroy(child.gameObject);

        notifications.Clear();

        Transform mailHost = notificationListContainer != null && notificationListContainer.parent != null
            ? notificationListContainer.parent
            : (panel != null ? panel.transform : null);
        ComponentLoadingView.Show(mailHost, "Loading Mail");

        // Fetch notifications
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/game-notification");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        ComponentLoadingView.Hide(mailHost);

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Mailbox] FetchNotifications failed: {request.error}");
            ShowEmptyState();
            yield break;
        }

        var wrapper = JsonUtility.FromJson<NotificationArrayWrapper>("{\"items\":" + request.downloadHandler.text + "}");
        if (wrapper != null && wrapper.items != null)
        {
            foreach (var notification in wrapper.items)
                notification.ApplyReadState();
            notifications.AddRange(wrapper.items);
        }

        RebuildList();
    }

    public void OnNotificationSelected(NotificationItem item, NotificationDto notification)
    {
        // Deselect previous item
        if (selectedItem != null)
            selectedItem.SetSelected(false);

        // Select new item
        selectedItem = item;
        selectedItem.SetSelected(true);

        // Show detail
        ShowNotificationDetail(notification);

        if (!notification.isRead)
        {
            notification.isRead = true;
            notification.read = true;
            item.ApplyReadVisual();
            StartCoroutine(MarkAsRead(notification.id));
        }
    }

    void ShowNotificationDetail(NotificationDto notification)
    {
        if (detailPanel == null)
            return;

        detailPanel.SetActive(true);

        if (detailEmptyState != null)
            detailEmptyState.SetActive(false);

        if (detailTitleText != null)
            detailTitleText.text = notification.title;

        if (detailMessageText != null)
            detailMessageText.text = notification.message;

        if (detailTimeText != null)
            detailTimeText.text = FormatDetailTime(notification.createdAt);

        if (detailTypeIcon != null)
        {
            Sprite icon = IconFor(notification.type);
            detailTypeIcon.sprite = icon;
            detailTypeIcon.enabled = icon != null;
        }

        ApplyRewardSection(notification);
    }

    void ApplyRewardSection(NotificationDto notification)
    {
        bool hasReward = notification != null && notification.isClaimable && notification.rewardGems > 0;
        if (rewardImage != null)
        {
            rewardImage.gameObject.SetActive(hasReward);
            rewardImage.enabled = hasReward && rewardImage.sprite != null;
        }

        if (rewardAmountText != null)
        {
            rewardAmountText.gameObject.SetActive(hasReward);
            rewardAmountText.text = hasReward ? $"x{notification.rewardGems}" : string.Empty;
        }

        if (claimButton != null)
        {
            bool canClaim = hasReward && !notification.isClaimed;
            claimButton.gameObject.SetActive(canClaim);
            claimButton.interactable = canClaim;
        }
    }

    void HideRewardSection()
    {
        if (claimButton != null)
        {
            claimButton.interactable = false;
            claimButton.gameObject.SetActive(false);
        }
        if (rewardImage != null)
        {
            rewardImage.enabled = false;
            rewardImage.gameObject.SetActive(false);
        }
        if (rewardAmountText != null)
        {
            rewardAmountText.text = string.Empty;
            rewardAmountText.gameObject.SetActive(false);
        }
    }

    void ClaimSelectedReward()
    {
        if (selectedItem == null || config == null)
            return;

        NotificationDto notification = selectedItem.Notification;
        if (notification == null || !notification.isClaimable || notification.isClaimed || notification.rewardGems <= 0)
            return;

        claimButton.interactable = false;
        StartCoroutine(ClaimReward(notification));
    }

    IEnumerator ClaimReward(NotificationDto notification)
    {
        using var request = UnityWebRequest.PostWwwForm(
            $"{config.backendUrl}/api/game-notification/{notification.id}/claim", "");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Mailbox] ClaimReward failed: {request.error} {request.downloadHandler?.text}");
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Error);
            CombatActionNoticeUI.Show("Failed to claim mail reward. Please try again.", CombatNoticeTone.Error, playSoftSfx: false);
            ApplyRewardSection(notification);
            yield break;
        }

        var result = JsonUtility.FromJson<ClaimRewardResponse>(request.downloadHandler.text);
        if (result == null || !result.success)
        {
            Debug.LogError($"[Mailbox] ClaimReward returned an invalid response: {request.downloadHandler.text}");
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Error);
            CombatActionNoticeUI.Show("Could not claim this mail reward.", CombatNoticeTone.Error, playSoftSfx: false);
            ApplyRewardSection(notification);
            yield break;
        }

        notification.isClaimed = true;
        ApplyRewardSection(notification);

        GameObject gemObject = GameObject.Find("Gem");
        TMP_Text gemBalanceText = gemObject != null ? gemObject.GetComponentInChildren<TMP_Text>() : null;
        if (gemBalanceText != null)
            gemBalanceText.text = result.gemsBalance.ToString(CultureInfo.InvariantCulture);

        if (result.alreadyClaimed)
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Error);
            CombatActionNoticeUI.Show("This mail reward was already claimed.", CombatNoticeTone.Warning, playSoftSfx: false);
        }
        else
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.RewardClaim);

            int claimedGems = result.rewardGems > 0 ? result.rewardGems : notification.rewardGems;
            MailboxRewardModalUI.Show(claimedGems, result.gemsBalance, notification.title);
        }

        var dots = FindAnyObjectByType<NotificationDotManager>();
        if (dots != null)
            dots.RefreshMailbox();
    }

    public static string FormatListDate(string createdAt)
    {
        return TryParseTime(createdAt, out var time)
            ? time.ToLocalTime().ToString("MM/dd", CultureInfo.InvariantCulture)
            : createdAt;
    }

    static string FormatDetailTime(string createdAt)
    {
        return TryParseTime(createdAt, out var time)
            ? time.ToLocalTime().ToString("MM/dd/yyyy HH:mm", CultureInfo.InvariantCulture)
            : createdAt;
    }

    static bool TryParseTime(string createdAt, out DateTime time)
    {
        return DateTime.TryParse(createdAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time);
    }

    public Sprite IconFor(string type)
    {
        if (typeIcons == null || string.IsNullOrEmpty(type))
            return null;

        foreach (var entry in typeIcons)
        {
            if (entry != null && string.Equals(entry.type, type, StringComparison.OrdinalIgnoreCase))
                return entry.icon;
        }

        return null;
    }

    public IEnumerator MarkAsRead(string notificationId)
    {
        using var request = UnityWebRequest.PostWwwForm(
            $"{config.backendUrl}/api/game-notification/{notificationId}/read", "");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Mailbox] MarkAsRead failed: {request.error}");
            yield break;
        }

        var dots = FindAnyObjectByType<NotificationDotManager>();
        if (dots != null)
            dots.RefreshMailbox();
    }

    public void ReadAll()
    {
        StartCoroutine(ReadAllCoroutine());
    }

    IEnumerator ReadAllCoroutine()
    {
        using var request = UnityWebRequest.PostWwwForm(
            $"{config.backendUrl}/api/game-notification/read-all", "");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Mailbox] ReadAll failed: {request.error}");
            yield break;
        }

        // Update all notifications as read
        foreach (var notification in notifications)
        {
            notification.isRead = true;
            notification.read = true;
        }

        foreach (var item in spawnedItems)
            item.ApplyReadVisual();

        var dots = FindAnyObjectByType<NotificationDotManager>();
        if (dots != null)
            dots.RefreshMailbox();
    }

    void HidePanel()
    {
        this.HidePanelImmediate(panel);
    }

    void HideDetailPanel()
    {
        if (detailPanel != null)
            detailPanel.SetActive(false);
        if (detailEmptyState != null)
            detailEmptyState.SetActive(true);
    }

    void ShowEmptyState()
    {
        if (emptyStatePanel != null)
            emptyStatePanel.SetActive(true);
    }

    void HideEmptyState()
    {
        if (emptyStatePanel != null)
            emptyStatePanel.SetActive(false);
    }

    void PrepareFilterButton(Button button, MailFilter value, ref Color defaultColor)
    {
        if (button == null)
            return;

        button.transition = Selectable.Transition.None;
        Image image = button.targetGraphic as Image;
        if (image != null)
            defaultColor = image.color;

        MailFilter captured = value;
        button.onClick.AddListener(() => SetFilter(captured));
    }

    void SetFilter(MailFilter value)
    {
        filter = value;
        ApplyFilterColors();
        selectedItem = null;
        HideDetailPanel();
        RebuildList();
    }

    void ApplyFilterColors()
    {
        SetFilterColor(allButton, filter == MailFilter.All ? ActiveFilterColor : allDefaultColor);
        SetFilterColor(systemButton, filter == MailFilter.System ? ActiveFilterColor : systemDefaultColor);
        SetFilterColor(noticeButton, filter == MailFilter.Notice ? ActiveFilterColor : noticeDefaultColor);
    }

    static void SetFilterColor(Button button, Color color)
    {
        if (button == null)
            return;

        Image image = button.targetGraphic as Image;
        if (image != null)
            image.color = color;
    }

    void RebuildList()
    {
        spawnedItems.Clear();
        if (notificationListContainer != null)
        {
            foreach (Transform child in notificationListContainer)
                Destroy(child.gameObject);
        }

        int shown = 0;
        foreach (var notification in notifications)
        {
            if (!PassesFilter(notification))
                continue;

            shown++;
            if (notificationItemPrefab == null || notificationListContainer == null)
                continue;

            var item = Instantiate(notificationItemPrefab, notificationListContainer);
            var itemScript = item.GetComponent<NotificationItem>();
            if (itemScript == null)
                continue;

            itemScript.Setup(notification, this, IconFor(notification.type));
            spawnedItems.Add(itemScript);
        }

        if (shown == 0)
            ShowEmptyState();
        else
            HideEmptyState();
    }

    bool PassesFilter(NotificationDto notification)
    {
        if (filter == MailFilter.All)
            return true;

        string type = notification.type ?? string.Empty;
        if (filter == MailFilter.System)
            return type.Equals("System", StringComparison.OrdinalIgnoreCase)
                || type.Equals("Maintenance", StringComparison.OrdinalIgnoreCase);

        return type.Equals("Announcement", StringComparison.OrdinalIgnoreCase)
            || type.Equals("MatchResult", StringComparison.OrdinalIgnoreCase)
            || type.Equals("reward", StringComparison.OrdinalIgnoreCase)
            || type.Equals("Quest", StringComparison.OrdinalIgnoreCase);
    }

    [System.Serializable]
    private class NotificationArrayWrapper
    {
        public NotificationDto[] items;
    }

    [System.Serializable]
    private class ClaimRewardResponse
    {
        public bool success;
        public bool alreadyClaimed;
        public int rewardGems;
        public int gemsBalance;
    }
}

[System.Serializable]
public class NotificationTypeIcon
{
    public string type;
    public Sprite icon;
}
