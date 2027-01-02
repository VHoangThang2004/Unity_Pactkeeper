using TMPro;
using UnityEngine;

/// <summary>
/// Prefab script for message bubbles in the chat right panel.
/// Styled with ZZZ-inspired dual-side avatars + unified SocialKit pixel speech bubbles:
///   - My message     : right-aligned warm gilded parchment bubble + my avatar on far right
///   - Friend message : left-aligned ivory-stone parchment bubble + friend avatar on far left
/// </summary>
public class ChatMessageItem : MonoBehaviour
{
    private const string BubbleMeSpritePath     = "UI/SocialKit/UI_Social_Bubble_Me";
    private const string BubbleFriendSpritePath = "UI/SocialKit/UI_Social_Bubble_Friend";

    private static readonly Color32 InkBrownColor    = new Color32(0x24, 0x15, 0x0B, 0xFF);
    private static readonly Color32 TimeParchmentCol = new Color32(0xB8, 0xA6, 0x8C, 0xE6);
    private static readonly Color32 SenderCreamColor = new Color32(0xE8, 0xD4, 0xB0, 0xFF);
    private static readonly Color32 AvatarBorderGold = new Color32(0xD8, 0xA8, 0x48, 0xFF);
    private static readonly Color32 AvatarBorderIron = new Color32(0x88, 0x7E, 0x78, 0xFF);

    private static Sprite _cachedBubbleMe;
    private static Sprite _cachedBubbleFriend;

    [Header("My Message Bubble (right side)")]
    [SerializeField] private GameObject playerBubble;
    [SerializeField] private TMP_Text playerMessageText;
    [SerializeField] private TMP_Text playerTimeText;

    [Header("Friend Message Bubble (left side)")]
    [SerializeField] private GameObject friendBubble;
    [SerializeField] private TMP_Text friendSenderNameText;
    [SerializeField] private TMP_Text friendMessageText;
    [SerializeField] private TMP_Text friendTimeText;

    private UnityEngine.UI.Image _playerAvatarImg;
    private UnityEngine.UI.Image _friendAvatarImg;
    private bool _isMyMessage;
    private bool _styled;

    public void RefreshAvatars(Sprite myAvatarSprite, Sprite friendAvatarSprite)
    {
        if (_isMyMessage) ApplyAvatar(_playerAvatarImg, myAvatarSprite);
        else ApplyAvatar(_friendAvatarImg, friendAvatarSprite);
    }

    void Awake()
    {
        if (_cachedBubbleMe == null)     _cachedBubbleMe     = Resources.Load<Sprite>(BubbleMeSpritePath);
        if (_cachedBubbleFriend == null) _cachedBubbleFriend = Resources.Load<Sprite>(BubbleFriendSpritePath);
        EnsureUnifiedBubbleStyle();
    }

    public void Setup(DirectChatMessageDto msg, Sprite myAvatarSprite = null, Sprite friendAvatarSprite = null)
    {
        EnsureUnifiedBubbleStyle();

        bool isMyMessage = msg.senderId == PlayerSession.PlayerId
            || (!string.IsNullOrEmpty(msg.senderUsername)
                && msg.senderUsername == PlayerSession.Username);
        _isMyMessage = isMyMessage;

        if (playerBubble != null) playerBubble.SetActive(isMyMessage);
        if (friendBubble != null) friendBubble.SetActive(!isMyMessage);

        string timeStr = FormatTime(msg.createdAt);

        if (isMyMessage)
        {
            ApplyAvatar(_playerAvatarImg, myAvatarSprite);
            float bubbleHeight = LayoutBubbleAndMeasure(playerBubble, playerMessageText, msg.text, isRight: true);
            if (playerTimeText != null)
            {
                playerTimeText.text = timeStr;
                PositionTimeLabel(playerTimeText, bubbleHeight, isRight: true);
            }
            SetRowHeight(bubbleHeight + 28f);
        }
        else
        {
            ApplyAvatar(_friendAvatarImg, friendAvatarSprite);
            if (friendSenderNameText != null)
            {
                friendSenderNameText.text = msg.senderUsername;
                var srt = friendSenderNameText.rectTransform;
                srt.anchorMin = new Vector2(0f, 1f);
                srt.anchorMax = new Vector2(0f, 1f);
                srt.pivot = new Vector2(0f, 1f);
                srt.anchoredPosition = new Vector2(68f, -2f);
                srt.sizeDelta = new Vector2(360f, 22f);
            }

            float bubbleHeight = LayoutBubbleAndMeasure(friendBubble, friendMessageText, msg.text, isRight: false);
            if (friendTimeText != null)
            {
                friendTimeText.text = timeStr;
                PositionTimeLabel(friendTimeText, bubbleHeight + 22f, isRight: false);
            }
            SetRowHeight(bubbleHeight + 50f);
        }
    }

    private float LayoutBubbleAndMeasure(GameObject bubbleRoot, TMP_Text msgText, string message, bool isRight)
    {
        if (bubbleRoot == null || msgText == null)
            return 56f;

        Transform bgTf = msgText.transform.parent;
        if (bgTf is RectTransform bgRt)
        {
            const float maxBubbleWidth = 640f;
            const float minBubbleWidth = 110f;
            const float padX = 20f;
            const float padY = 12f;

            msgText.text = message ?? string.Empty;
            msgText.textWrappingMode = TextWrappingModes.Normal;
            Vector2 pref = msgText.GetPreferredValues(msgText.text, maxBubbleWidth - padX * 2f, 0f);
            float bw = Mathf.Clamp(pref.x + padX * 2f + 10f, minBubbleWidth, maxBubbleWidth);
            float bh = Mathf.Max(52f, pref.y + padY * 2f);

            // Disable any ContentSizeFitter/LayoutGroup on legacy prefab bubble so our exact pixel sizing holds
            var csf = bgTf.GetComponent<UnityEngine.UI.ContentSizeFitter>();
            if (csf != null) csf.enabled = false;
            var hlg = bgTf.GetComponent<UnityEngine.UI.HorizontalOrVerticalLayoutGroup>();
            if (hlg != null) hlg.enabled = false;

            if (isRight)
            {
                bgRt.anchorMin = new Vector2(1f, 1f);
                bgRt.anchorMax = new Vector2(1f, 1f);
                bgRt.pivot = new Vector2(1f, 1f);
                bgRt.anchoredPosition = new Vector2(-68f, -4f);
            }
            else
            {
                bgRt.anchorMin = new Vector2(0f, 1f);
                bgRt.anchorMax = new Vector2(0f, 1f);
                bgRt.pivot = new Vector2(0f, 1f);
                bgRt.anchoredPosition = new Vector2(68f, -26f);
            }
            // Reset legacy 180-degree Y-axis flip baked into ChatMessageItem.prefab's PlayerBubble/BAckgroundChat & PMessage
            // (which previously mirrored the player bubble outward to the right over the avatar!)
            bgRt.localRotation = Quaternion.identity;
            bgRt.sizeDelta = new Vector2(bw, bh);
            bgRt.localScale = Vector3.one;

            var trt = msgText.rectTransform;
            trt.localRotation = Quaternion.identity;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.offsetMin = new Vector2(padX, padY);
            trt.offsetMax = new Vector2(-padX, -padY);
            trt.localScale = Vector3.one;
            return bh;
        }
        return 56f;
    }

    private static void PositionTimeLabel(TMP_Text timeTxt, float yBelowTop, bool isRight)
    {
        var trt = timeTxt.rectTransform;
        if (isRight)
        {
            trt.anchorMin = new Vector2(1f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(1f, 1f);
            trt.anchoredPosition = new Vector2(-72f, -(yBelowTop + 6f));
            timeTxt.alignment = TextAlignmentOptions.MidlineRight;
        }
        else
        {
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(0f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.anchoredPosition = new Vector2(72f, -(yBelowTop + 6f));
            timeTxt.alignment = TextAlignmentOptions.MidlineLeft;
        }
        trt.sizeDelta = new Vector2(180f, 20f);
    }

    private void SetRowHeight(float height)
    {
        var le = GetComponent<UnityEngine.UI.LayoutElement>();
        if (le == null) le = gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;

        if (transform is RectTransform rt)
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
    }

    private void EnsureUnifiedBubbleStyle()
    {
        if (_styled) return;
        _styled = true;

        // If ChatMessageItem.prefab was baked via SocialUIAssetBaker, bind directly to the native prefab avatar frames
        // (zero duplicate GameObjects created at runtime and zero Inspector overrides!)
        Transform bakedMyAvatar = playerBubble != null ? playerBubble.transform.Find("MyAvatarFrame/AvatarIcon") : null;
        Transform bakedFriendAvatar = friendBubble != null ? friendBubble.transform.Find("FriendAvatarFrame/AvatarIcon") : null;
        if (bakedMyAvatar != null && bakedFriendAvatar != null)
        {
            _playerAvatarImg = bakedMyAvatar.GetComponent<UnityEngine.UI.Image>();
            _friendAvatarImg = bakedFriendAvatar.GetComponent<UnityEngine.UI.Image>();
            return;
        }

        TMP_FontAsset font = TMP_Settings.defaultFontAsset;

        // Disable legacy VerticalLayoutGroup/ContentSizeFitter on PlayerBubble & FriendBubble
        // so they NEVER crush BAckgroundChat width to 0 or stack avatars vertically!
        DisableLegacyLayouts(playerBubble);
        DisableLegacyLayouts(friendBubble);

        // Stretch both PlayerBubble and FriendBubble across full row width cleanly
        StretchChildFull(playerBubble);
        StretchChildFull(friendBubble);

        // Apply crisp 9-slice SocialKit speech bubbles
        ApplyBubbleSprite(playerMessageText, _cachedBubbleMe);
        ApplyBubbleSprite(friendMessageText, _cachedBubbleFriend);

        // Create dual-side framed Avatars (ZZZ-inspired!)
        _playerAvatarImg = CreateSideAvatar(playerBubble, isRight: true);
        _friendAvatarImg = CreateSideAvatar(friendBubble, isRight: false);

        StyleMessageText(playerMessageText, font);
        StyleMessageText(friendMessageText, font);

        if (playerTimeText != null)
        {
            if (font != null) playerTimeText.font = font;
            playerTimeText.fontSize = 13.5f;
            playerTimeText.color = TimeParchmentCol;
            playerTimeText.raycastTarget = false;
        }
        if (friendTimeText != null)
        {
            if (font != null) friendTimeText.font = font;
            friendTimeText.fontSize = 13.5f;
            friendTimeText.color = TimeParchmentCol;
            friendTimeText.raycastTarget = false;
        }
        if (friendSenderNameText != null)
        {
            if (font != null) friendSenderNameText.font = font;
            friendSenderNameText.fontSize = 15f;
            friendSenderNameText.fontStyle = FontStyles.Bold;
            friendSenderNameText.color = SenderCreamColor;
            friendSenderNameText.alignment = TextAlignmentOptions.MidlineLeft;
            friendSenderNameText.raycastTarget = false;
        }
    }

    private static void DisableLegacyLayouts(GameObject bubbleRoot)
    {
        if (bubbleRoot == null) return;
        foreach (var lg in bubbleRoot.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true))
            lg.enabled = false;
        foreach (var csf in bubbleRoot.GetComponentsInChildren<UnityEngine.UI.ContentSizeFitter>(true))
            csf.enabled = false;
        foreach (var le in bubbleRoot.GetComponentsInChildren<UnityEngine.UI.LayoutElement>(true))
            le.enabled = false;
        var rootImg = bubbleRoot.GetComponent<UnityEngine.UI.Image>();
        if (rootImg != null) rootImg.enabled = false;
    }

    private static void StretchChildFull(GameObject child)
    {
        if (child == null || !(child.transform is RectTransform rt)) return;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;
    }

    private static void ApplyBubbleSprite(TMP_Text msgText, Sprite sprite)
    {
        if (msgText == null || msgText.transform.parent == null || sprite == null) return;
        var img = msgText.transform.parent.GetComponent<UnityEngine.UI.Image>();
        if (img != null)
        {
            img.sprite = sprite;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = Color.white;
            img.raycastTarget = false;
        }
    }

    private static UnityEngine.UI.Image CreateSideAvatar(GameObject bubbleRoot, bool isRight)
    {
        if (bubbleRoot == null) return null;

        var frame = new GameObject(isRight ? "MyAvatarFrame" : "FriendAvatarFrame",
            typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Outline));
        frame.transform.SetParent(bubbleRoot.transform, false);

        var frt = frame.GetComponent<RectTransform>();
        frt.anchorMin = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        frt.anchorMax = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        frt.pivot = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        frt.anchoredPosition = isRight ? new Vector2(-8f, -4f) : new Vector2(8f, -20f);
        frt.sizeDelta = new Vector2(48f, 48f);
        frt.localScale = Vector3.one;

        var fbg = frame.GetComponent<UnityEngine.UI.Image>();
        fbg.color = new Color32(0x1A, 0x12, 0x0D, 0xFA);
        fbg.raycastTarget = false;

        var fout = frame.GetComponent<UnityEngine.UI.Outline>();
        fout.effectColor = isRight ? AvatarBorderGold : AvatarBorderIron;
        fout.effectDistance = new Vector2(1.5f, -1.5f);

        var imgObj = new GameObject("AvatarIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        imgObj.transform.SetParent(frame.transform, false);
        var irt = imgObj.GetComponent<RectTransform>();
        irt.anchorMin = Vector2.zero;
        irt.anchorMax = Vector2.one;
        irt.offsetMin = new Vector2(3f, 3f);
        irt.offsetMax = new Vector2(-3f, -3f);

        var img = imgObj.GetComponent<UnityEngine.UI.Image>();
        img.preserveAspect = true;
        img.raycastTarget = false;
        img.enabled = false;
        return img;
    }

    private static void ApplyAvatar(UnityEngine.UI.Image img, Sprite sp)
    {
        if (img == null) return;
        if (sp == null) sp = AvatarSpriteCatalog.ResolveAvatarOrDefault(0);
        if (sp != null)
        {
            img.sprite = sp;
            img.color = Color.white;
            img.enabled = true;
        }
        else
        {
            img.enabled = false;
        }
    }

    private static void StyleMessageText(TMP_Text txt, TMP_FontAsset font)
    {
        if (txt == null) return;
        if (font != null) txt.font = font;
        txt.fontSize = 20f;
        txt.color = InkBrownColor;
        txt.alignment = TextAlignmentOptions.MidlineLeft;
        txt.margin = Vector4.zero;
        txt.raycastTarget = false;
    }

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
