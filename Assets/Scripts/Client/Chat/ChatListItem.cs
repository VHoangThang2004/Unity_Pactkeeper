using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Prefab script for conversation entries in the chat left panel.
/// </summary>
public class ChatListItem : MonoBehaviour
{
    [Header("UI Elements")]
    [SerializeField] private GameObject selectedBackground;
    [SerializeField] private Image      avatarImage;
    [SerializeField] private TMP_Text   senderNameText;
    [SerializeField] private TMP_Text   lastMessageText;

    private System.Action _onClick;
    private Button _button;

    public string FriendPlayerId { get; private set; } = string.Empty;

    void Awake()
    {
        // Guarantee stable row height under VerticalLayoutGroup(ChildControlHeight=true)
        // since Sliced Image preferredHeight only reports border height (~30px).
        var le = GetComponent<LayoutElement>();
        if (le == null) le = gameObject.AddComponent<LayoutElement>();
        if (le.preferredHeight < 92f) le.preferredHeight = 96f;
        if (le.minHeight < 92f) le.minHeight = 96f;
        le.flexibleHeight = 0f;
    }

    /// <summary>Sets up the list item as a friend conversation.</summary>
    public void SetupAsFriend(DirectChatConversationDto conv, System.Action onClick)
    {
        FriendPlayerId = conv.friendPlayerId;

        UpdateDisplay(
            conv.friendUsername,
            conv.isOnline,
            conv.status,
            conv.latestMessageText,
            conv.unreadCount
        );

        SetSelected(false);
        WireClick(onClick);
    }

    public void SetAvatar(int avatarId)
    {
        Sprite sprite = ProfileTabManager.ResolveAvatar(avatarId)
            ?? AvatarSpriteCatalog.ResolveAvatar(avatarId);
        SetAvatar(sprite);
    }

    public void SetAvatar(Sprite sprite)
    {
        if (avatarImage == null)
            return;

        if (sprite != null)
        {
            avatarImage.sprite = sprite;
            avatarImage.color = Color.white;
            avatarImage.preserveAspect = true;
            avatarImage.enabled = true;
        }
        else
        {
            avatarImage.enabled = avatarImage.sprite != null;
        }
    }

    public void UpdateDisplay(string username, bool isOnline, string status, string latestMessage, int unreadCount)
    {
        if (senderNameText != null)
        {
            if (TMP_Settings.defaultFontAsset != null)
                senderNameText.font = TMP_Settings.defaultFontAsset;
            senderNameText.color = new Color32(0x2B, 0x1B, 0x12, 0xFF); // Crisp dark ink on ornate parchment row
            string statusTag = isOnline
                ? (status == "in_match" ? " <color=#9E5B00>[Battle]</color>" : " <color=#187A3C>[Online]</color>")
                : " <color=#5A4C40>[Offline]</color>";

            string unreadTag = unreadCount > 0 ? $" <color=#B82424>({unreadCount})</color>" : "";
            senderNameText.text = $"{username}{statusTag}{unreadTag}";
        }

        if (lastMessageText != null)
        {
            if (TMP_Settings.defaultFontAsset != null)
                lastMessageText.font = TMP_Settings.defaultFontAsset;
            lastMessageText.color = new Color32(0x4A, 0x37, 0x28, 0xFF);
            lastMessageText.text = string.IsNullOrEmpty(latestMessage)
                ? "No messages yet"
                : latestMessage;
        }
    }

    public void SetSelected(bool selected)
    {
        if (selectedBackground != null)
        {
            selectedBackground.transform.SetAsFirstSibling(); // the frame goes behind the name and message
            selectedBackground.SetActive(selected);
        }

        var rowImg = GetComponent<Image>();
        if (rowImg != null)
            rowImg.color = selected ? new Color32(0xFF, 0xF7, 0xE2, 0xFF) : Color.white;
    }

    void WireClick(System.Action onClick)
    {
        _onClick = onClick;

        _button = GetComponent<Button>();
        if (_button == null) _button = gameObject.AddComponent<Button>();

        _button.onClick.RemoveAllListeners();
        _button.onClick.AddListener(() => _onClick?.Invoke());
    }
}
