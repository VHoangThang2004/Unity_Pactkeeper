using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// One row in the mailbox list.
/// </summary>
public class NotificationItem : MonoBehaviour
{
    static readonly Color32 ReadColor = new Color32(0xA9, 0xA9, 0xA9, 0xFF);

    [Header("UI Elements")]
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private TMP_Text timeText;
    [SerializeField] private Image iconType;
    [SerializeField] private Image selectedBackground;

    private NotificationDto notification;
    private MailboxManager mailboxManager;
    private Color defaultBackgroundColor = Color.white;
    private GameObject gift;
    private GameObject frame;

    public NotificationDto Notification => notification;

    void Awake()
    {
        if (selectedBackground != null)
            defaultBackgroundColor = selectedBackground.color;
    }

    public void Setup(NotificationDto notification, MailboxManager mailboxManager, Sprite typeIcon, Sprite gemIcon)
    {
        this.notification = notification;
        this.mailboxManager = mailboxManager;

        if (messageText != null)
        {
            if (string.IsNullOrEmpty(notification.title))
                messageText.text = notification.message;
            else
                messageText.text = notification.title + "\n" + notification.message;
        }

        if (timeText != null)
            timeText.text = MailboxManager.FormatListDate(notification.createdAt);

        if (iconType != null)
        {
            iconType.sprite = typeIcon;
            iconType.enabled = typeIcon != null;
        }

        if (selectedBackground != null)
            selectedBackground.gameObject.SetActive(true);

        if (notification.HoldsGift && timeText != null)
        {
            // The gems still inside, under the date
            Vector2 date = timeText.rectTransform.anchoredPosition;
            TMP_Text amount = Instantiate(timeText, timeText.transform.parent);
            gift = amount.gameObject;
            gift.name = "Gift";
            amount.text = notification.rewardGems.ToString();
            amount.alignment = TextAlignmentOptions.MidlineRight;
            amount.rectTransform.sizeDelta = new Vector2(72f, timeText.rectTransform.sizeDelta.y); // ends where the date ends
            amount.rectTransform.anchoredPosition = date + new Vector2(-14f, -18f);
            timeText.rectTransform.anchoredPosition = date + new Vector2(0f, 16f);
            UIBuild.Picture(UIBuild.Rect("Gem", amount.transform, -20f, 9f, 32f, 30f), gemIcon, true);
        }

        ApplyReadVisual();
    }

    /// <summary>The gems go away once they are claimed.</summary>
    public void ApplyGift()
    {
        if (gift != null) gift.SetActive(notification.HoldsGift);
    }

    public void ApplyReadVisual()
    {
        if (selectedBackground == null || notification == null)
            return;

        selectedBackground.color = notification.isRead ? ReadColor : defaultBackgroundColor;
    }

    public void OnClick()
    {
        if (notification == null || mailboxManager == null)
            return;

        mailboxManager.OnNotificationSelected(this, notification);
    }

    public void SetSelected(bool isSelected)
    {
        if (frame == null && selectedBackground != null)
        {
            var row = selectedBackground.rectTransform;
            Image box = UIBuild.Box("Frame", row.parent, 0f, 0f, 0f, 0f, new Color32(0x2B, 0x1C, 0x12, 0xFF), new Color32(0xFF, 0xD0, 0x50, 0xFF), 4f);
            box.rectTransform.anchorMin = row.anchorMin;
            box.rectTransform.anchorMax = row.anchorMax;
            box.rectTransform.pivot = row.pivot;
            box.rectTransform.anchoredPosition = row.anchoredPosition;
            box.rectTransform.sizeDelta = row.sizeDelta + new Vector2(6f, 6f);
            box.transform.SetSiblingIndex(row.GetSiblingIndex()); // behind the row
            frame = box.gameObject;
        }
        if (frame != null) frame.SetActive(isSelected);
        ApplyReadVisual();
    }
}
