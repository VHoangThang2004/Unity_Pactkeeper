using TMPro;
using UnityEngine;

/// <summary>
/// Prefab script for conversation entries in the chat left panel.
/// Styled with unified Resources/UI/SocialKit/ pixel sprites (ZZZ-inspired clean two-line card:
/// circular Avatar, Username + unread pill on top, colored dot status + readable preview below).
/// </summary>
public class ChatListItem : MonoBehaviour
{
    private const string RowActiveSpritePath = "UI/SocialKit/UI_Social_ChatRow_Active";
    private const string RowIdleSpritePath   = "UI/SocialKit/UI_Social_ChatRow_Idle";

    private static readonly Color32 SelectedNameInk     = new Color32(0x24, 0x14, 0x0A, 0xFF);
    private static readonly Color32 SelectedPreviewInk  = new Color32(0x4A, 0x34, 0x22, 0xFF);
    private static readonly Color32 IdleNameCream       = new Color32(0xFF, 0xF6, 0xE2, 0xFF);
    private static readonly Color32 IdlePreviewCream    = new Color32(0xC8, 0xB6, 0x98, 0xFF);

    private static Sprite _cachedActiveSprite;
    private static Sprite _cachedIdleSprite;

    [Header("UI Elements")]
    [SerializeField] private GameObject selectedBackground;
    [SerializeField] private UnityEngine.UI.Image avatarImage;
    [SerializeField] private TMP_Text senderNameText;
    [SerializeField] private TMP_Text lastMessageText;

    private System.Action _onClick;
    private UnityEngine.UI.Button _button;
    private bool _isSelected;
    private bool _layoutPolished;

    private string _cachedUsername;
    private bool _cachedIsOnline;
    private string _cachedStatus;
    private string _cachedLatestMessage;
    private int _cachedUnreadCount;

    public string FriendPlayerId { get; private set; } = string.Empty;
    public Sprite CurrentAvatarSprite => avatarImage != null ? avatarImage.sprite : null;

    void Awake()
    {
        if (_cachedActiveSprite == null) _cachedActiveSprite = Resources.Load<Sprite>(RowActiveSpritePath);
        if (_cachedIdleSprite == null)   _cachedIdleSprite   = Resources.Load<Sprite>(RowIdleSpritePath);

        // If ChatListItem.prefab was baked via SocialUIAssetBaker (it already carries a LayoutElement),
        // respect all Prefab Inspector layout edits instead of overriding RectTransforms at runtime!
        var existingLe = GetComponent<UnityEngine.UI.LayoutElement>();
        if (existingLe != null)
        {
            _layoutPolished = true;
            return;
        }

        var le = gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        le.minHeight = 94f;
        le.preferredHeight = 94f;
        le.flexibleHeight = 0f;

        ApplyUnifiedLayout();
    }

    public void SetupAsFriend(DirectChatConversationDto conv, System.Action onClick)
    {
        FriendPlayerId = conv.friendPlayerId;

        UpdateDisplay(
            conv.friendUsername,
            conv.isOnline,
            conv.status,
            conv.latestMessageText,
            conv.unreadCount);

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
        _cachedUsername = username;
        _cachedIsOnline = isOnline;
        _cachedStatus = status;
        _cachedLatestMessage = latestMessage;
        _cachedUnreadCount = unreadCount;

        RefreshTextFormatting();
    }

    public void SetSelected(bool selected)
    {
        _isSelected = selected;

        if (selectedBackground != null)
            selectedBackground.SetActive(false); // Replaced by crisp unified 9-slice SocialKit row sprite

        var rowImg = GetComponent<UnityEngine.UI.Image>();
        if (rowImg != null)
        {
            Sprite target = selected ? _cachedActiveSprite : _cachedIdleSprite;
            if (target != null)
            {
                rowImg.sprite = target;
                rowImg.type = UnityEngine.UI.Image.Type.Sliced;
                rowImg.color = Color.white;
            }
            else
            {
                rowImg.color = selected ? new Color32(0xFF, 0xF7, 0xE2, 0xFF) : new Color32(0x32, 0x22, 0x19, 0xFF);
            }
        }

        RefreshTextFormatting();
    }

    private void RefreshTextFormatting()
    {
        ApplyUnifiedLayout();

        // Clean dot presence indicator matching Friend modal (no "[Offline]" code brackets!)
        string dotHex = _cachedStatus == "in_match"
            ? (_isSelected ? "#9E5B00" : "#FFCF64")
            : (_cachedIsOnline
                ? (_isSelected ? "#187A3C" : "#62D97E")
                : (_isSelected ? "#6B5B4D" : "#9A8D7E"));

        string statusWord = _cachedStatus == "in_match" ? "In Battle" : (_cachedIsOnline ? "Online" : "Offline");
        string unreadTag = _cachedUnreadCount > 0 ? $"  <color=#D93838>({_cachedUnreadCount})</color>" : string.Empty;

        if (senderNameText != null)
        {
            if (TMP_Settings.defaultFontAsset != null)
                senderNameText.font = TMP_Settings.defaultFontAsset;
            senderNameText.color = _isSelected ? SelectedNameInk : IdleNameCream;
            senderNameText.text = $"{_cachedUsername}{unreadTag}";
        }

        if (lastMessageText != null)
        {
            if (TMP_Settings.defaultFontAsset != null)
                lastMessageText.font = TMP_Settings.defaultFontAsset;
            lastMessageText.color = _isSelected ? SelectedPreviewInk : IdlePreviewCream;

            string preview = string.IsNullOrWhiteSpace(_cachedLatestMessage)
                ? $"<color={dotHex}>● {statusWord}</color>"
                : $"<color={dotHex}>●</color> {_cachedLatestMessage}";
            lastMessageText.text = preview;
        }
    }

    private void ApplyUnifiedLayout()
    {
        if (_layoutPolished) return;
        _layoutPolished = true;

        if (avatarImage != null)
        {
            var aRt = avatarImage.rectTransform;
            aRt.anchorMin = new Vector2(0f, 0.5f);
            aRt.anchorMax = new Vector2(0f, 0.5f);
            aRt.pivot = new Vector2(0f, 0.5f);
            aRt.anchoredPosition = new Vector2(18f, 0f);
            aRt.sizeDelta = new Vector2(62f, 62f);
            aRt.localScale = Vector3.one;
            avatarImage.preserveAspect = true;
            avatarImage.raycastTarget = false;
        }

        if (senderNameText != null)
        {
            var nRt = senderNameText.rectTransform;
            nRt.anchorMin = new Vector2(0f, 0.5f);
            nRt.anchorMax = new Vector2(1f, 1f);
            nRt.pivot = new Vector2(0f, 0.5f);
            nRt.offsetMin = new Vector2(96f, 2f);
            nRt.offsetMax = new Vector2(-18f, -10f);
            senderNameText.fontSize = 22f;
            senderNameText.fontStyle = FontStyles.Bold;
            senderNameText.alignment = TextAlignmentOptions.MidlineLeft;
            senderNameText.textWrappingMode = TextWrappingModes.NoWrap;
            senderNameText.overflowMode = TextOverflowModes.Ellipsis;
            senderNameText.raycastTarget = false;
        }

        if (lastMessageText != null)
        {
            var mRt = lastMessageText.rectTransform;
            mRt.anchorMin = new Vector2(0f, 0f);
            mRt.anchorMax = new Vector2(1f, 0.5f);
            mRt.pivot = new Vector2(0f, 0.5f);
            mRt.offsetMin = new Vector2(96f, 10f);
            mRt.offsetMax = new Vector2(-18f, -2f);
            lastMessageText.fontSize = 16.5f;
            lastMessageText.fontStyle = FontStyles.Normal;
            lastMessageText.alignment = TextAlignmentOptions.MidlineLeft;
            lastMessageText.textWrappingMode = TextWrappingModes.NoWrap;
            lastMessageText.overflowMode = TextOverflowModes.Ellipsis;
            lastMessageText.raycastTarget = false;
        }
    }

    void WireClick(System.Action onClick)
    {
        _onClick = onClick;

        _button = GetComponent<UnityEngine.UI.Button>();
        if (_button == null) _button = gameObject.AddComponent<UnityEngine.UI.Button>();

        var cb = _button.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.06f, 1.04f, 1f, 1f);
        cb.pressedColor = new Color(0.92f, 0.88f, 0.84f, 1f);
        cb.selectedColor = Color.white;
        _button.colors = cb;

        _button.onClick.RemoveAllListeners();
        _button.onClick.AddListener(() => _onClick?.Invoke());
    }
}
