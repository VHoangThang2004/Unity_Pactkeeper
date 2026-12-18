using UnityEngine;
using TMPro;

/// <summary>
/// Prefab script for message bubbles in the chat right panel.
///
/// Layout:
///   - My message     : right side bubble (playerBubble)
///   - Friend message : left side bubble
/// </summary>
public class ChatMessageItem : MonoBehaviour
{
    [Header("My Message Bubble (right side)")]
    [SerializeField] private GameObject playerBubble;
    [SerializeField] private TMP_Text   playerMessageText;
    [SerializeField] private TMP_Text   playerTimeText;

    [Header("Friend Message Bubble (left side)")]
    [SerializeField] private GameObject friendBubble;
    [SerializeField] private TMP_Text   friendSenderNameText;
    [SerializeField] private TMP_Text   friendMessageText;
    [SerializeField] private TMP_Text   friendTimeText;

    private static readonly Color32 InkBrownColor    = new Color32(0x2B, 0x1B, 0x12, 0xFF); // #2B1B12 on light parchment bubble
    private static readonly Color32 TimeParchmentCol = new Color32(0xC8, 0xB6, 0x96, 0xE6); // Warm parchment on dark wood bg
    private static readonly Color32 SenderUmberColor = new Color32(0xE8, 0xD4, 0xB0, 0xFF); // Warm cream on dark wood bg

    void Awake()
    {
        ApplyReadableTextColors();
    }

    public void Setup(DirectChatMessageDto msg)
    {
        ApplyReadableTextColors();

        bool isMyMessage = msg.senderId == PlayerSession.PlayerId
            || (!string.IsNullOrEmpty(msg.senderUsername)
                && msg.senderUsername == PlayerSession.Username);

        if (playerBubble != null) playerBubble.SetActive(isMyMessage);
        if (friendBubble != null) friendBubble.SetActive(!isMyMessage);

        string timeStr = FormatTime(msg.createdAt);

        if (isMyMessage)
        {
            if (playerMessageText != null) playerMessageText.text = msg.text;
            if (playerTimeText    != null) playerTimeText.text    = timeStr;
        }
        else
        {
            if (friendSenderNameText != null) friendSenderNameText.text = msg.senderUsername;
            if (friendMessageText    != null) friendMessageText.text    = msg.text;
            if (friendTimeText       != null) friendTimeText.text       = timeStr;
        }
    }

    private void ApplyReadableTextColors()
    {
        if (playerMessageText != null)
        {
            playerMessageText.color = InkBrownColor;
            playerMessageText.alignment = TextAlignmentOptions.MidlineLeft;
            playerMessageText.margin = new Vector4(12f, 6f, 12f, 6f);
        }
        if (friendMessageText != null)
        {
            friendMessageText.color = InkBrownColor;
            friendMessageText.alignment = TextAlignmentOptions.MidlineLeft;
            friendMessageText.margin = new Vector4(12f, 6f, 12f, 6f);
        }
        if (playerTimeText       != null) playerTimeText.color       = TimeParchmentCol;
        if (friendTimeText       != null) friendTimeText.color       = TimeParchmentCol;
        if (friendSenderNameText != null) friendSenderNameText.color = SenderUmberColor;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    static string FormatTime(string iso)
    {
        if (string.IsNullOrEmpty(iso)) return string.Empty;

        if (System.DateTime.TryParse(iso,
                null,
                System.Globalization.DateTimeStyles.RoundtripKind,
                out var dt))
        {
            var local = dt.ToLocalTime();
            return local.Date == System.DateTime.Today
                ? local.ToString("HH:mm")
                : local.ToString("dd/MM HH:mm");
        }

        return iso;
    }
}
