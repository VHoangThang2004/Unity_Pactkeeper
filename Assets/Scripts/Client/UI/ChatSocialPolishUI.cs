using TMPro;
using UnityEngine;

/// <summary>
/// ZZZ-inspired dark-fantasy polish controller for 14_Chat that PRESERVES the original hand-drawn
/// medieval wood + stone frames, red "CHAT" banner ribbon, and sword/shield pennants on LeftPanel & RightPanel:
///   - Keeps LeftPanel & RightPanel's original ornate frame sprites untouched (never overwritten!)
///   - Adds a subtle recessed dark-walnut texture well + embossed "FRIENDS" watermark INSIDE the frames
///   - Adds a clean Active Conversation Header bar (Avatar + Friend Name + circular live status dot) below the red CHAT banner
///   - Safely pads the message viewport so bubbles & avatars never touch the right shield pennant or frame borders
///   - Provides centered ZZZ-style timestamp divider pills between message clusters
/// </summary>
public sealed class ChatSocialPolishUI : MonoBehaviour
{
    private static readonly Color32 CreamTextColor    = new Color32(0xFF, 0xF6, 0xE2, 0xFF);
    private static readonly Color32 MutedTextColor    = new Color32(0xC2, 0xB0, 0x94, 0xFF);
    private static readonly Color32 DividerLineColor  = new Color32(0xA8, 0x80, 0x3E, 0xB8);
    private static readonly Color32 TimestampBgColor  = new Color32(0x16, 0x0F, 0x0B, 0xD2);
    private static readonly Color32 OnlineGreenColor  = new Color32(0x62, 0xD9, 0x7E, 0xFF);
    private static readonly Color32 BattleAmberColor  = new Color32(0xFF, 0xCF, 0x64, 0xFF);
    private static readonly Color32 OfflineMutedColor = new Color32(0x9A, 0x8D, 0x7E, 0xFF);

    private static Sprite _circleDotSprite;

    private TMP_FontAsset _font;
    private bool _built;

    // Active conversation header widgets
    private GameObject _headerRoot;
    private UnityEngine.UI.Image _headerAvatarImg;
    private TextMeshProUGUI _headerNameText;
    private UnityEngine.UI.Image _headerStatusDot;
    private TextMeshProUGUI _headerStatusText;

    public void Initialize(
        Transform chatPanelRoot,
        UnityEngine.UI.Button backButton,
        TMP_InputField inputField,
        UnityEngine.UI.Button sendButton,
        UnityEngine.UI.ScrollRect messageScrollRect)
    {
        if (_built || chatPanelRoot == null) return;
        _built = true;

        _font = ResolveFont();

        // If 14_Chat.unity was baked via Tools -> Pactkeeper -> Apply Friend & Chat UI To Assets,
        // bind directly to the native Scene GameObjects and never override Inspector/Scene View edits!
        Transform bakedHeader = chatPanelRoot.Find("RightPanel/ActiveFriendHeader");
        if (bakedHeader != null)
        {
            _headerRoot       = bakedHeader.gameObject;
            _headerAvatarImg  = bakedHeader.Find("HeaderAvatarFrame/HeaderAvatar")?.GetComponent<UnityEngine.UI.Image>();
            _headerNameText   = bakedHeader.Find("HeaderFriendName")?.GetComponent<TextMeshProUGUI>();
            _headerStatusDot  = bakedHeader.Find("HeaderStatusDot")?.GetComponent<UnityEngine.UI.Image>();
            _headerStatusText = bakedHeader.Find("HeaderStatusText")?.GetComponent<TextMeshProUGUI>();
            if (_headerStatusDot != null && _headerStatusDot.sprite == null)
                _headerStatusDot.sprite = GetOrCreateCircleDotSprite();
            return;
        }

        // Fallback (before baking): build cleanly at runtime
        if (backButton != null && backButton.transform is RectTransform backRt)
        {
            backRt.anchorMin = new Vector2(0f, 1f);
            backRt.anchorMax = new Vector2(0f, 1f);
            backRt.pivot = new Vector2(0f, 1f);
            backRt.anchoredPosition = new Vector2(18f, -18f);
            backRt.sizeDelta = new Vector2(64f, 64f);
            backRt.localScale = Vector3.one;
        }

        // 2. LeftPanel — PRESERVE original hand-drawn wood & stone frame sprite completely untouched!
        //    Add only a subtle embossed "FRIENDS" watermark behind the conversation list.
        Transform leftTf = chatPanelRoot.Find("LeftPanel");
        if (leftTf is RectTransform)
        {
            Transform leftScrollTf = leftTf.Find("Scroll View");
            if (leftScrollTf is RectTransform)
            {
                // Subtle embossed "FRIENDS" watermark at bottom of left conversation area
                if (leftTf.Find("FriendsWatermark") == null)
                {
                    var wmObj = new GameObject("FriendsWatermark", typeof(RectTransform), typeof(TextMeshProUGUI));
                    wmObj.transform.SetParent(leftTf, false);
                    wmObj.transform.SetSiblingIndex(0);
                    var wmRt = wmObj.GetComponent<RectTransform>();
                    wmRt.anchorMin = new Vector2(0.5f, 0f);
                    wmRt.anchorMax = new Vector2(0.5f, 0f);
                    wmRt.pivot = new Vector2(0.5f, 0f);
                    wmRt.anchoredPosition = new Vector2(0f, 88f);
                    wmRt.sizeDelta = new Vector2(460f, 70f);
                    var wmTmp = wmObj.GetComponent<TextMeshProUGUI>();
                    if (_font != null) wmTmp.font = _font;
                    wmTmp.text = "FRIENDS";
                    wmTmp.fontSize = 48f;
                    wmTmp.fontStyle = FontStyles.Bold;
                    wmTmp.color = new Color32(0xC8, 0xB2, 0x8A, 0x22);
                    wmTmp.alignment = TextAlignmentOptions.Center;
                    wmTmp.raycastTarget = false;
                }

                var lsImg = leftScrollTf.GetComponent<UnityEngine.UI.Image>();
                if (lsImg != null) lsImg.color = Color.clear;

                var sr = leftScrollTf.GetComponent<UnityEngine.UI.ScrollRect>();
                if (sr != null && sr.content != null)
                {
                    var vlg = sr.content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
                    if (vlg != null)
                    {
                        vlg.padding = new RectOffset(8, 8, 8, 10);
                        vlg.spacing = 10f;
                        vlg.childControlWidth = true;
                        vlg.childControlHeight = true;
                        vlg.childForceExpandWidth = true;
                        vlg.childForceExpandHeight = false;
                    }
                }
            }
        }

        // 3. RightPanel — PRESERVE original hand-drawn wood + stone frame, red "CHAT" ribbon & sword/shield flags!
        //    Do NOT place any overlay panel over the frame so the hanging shield pennant stays 100% crisp.
        Transform rightTf = chatPanelRoot.Find("RightPanel");
        if (rightTf is RectTransform)
        {
            if (messageScrollRect != null && messageScrollRect.transform is RectTransform msRt)
            {
                float origX = msRt.anchoredPosition.x;
                float origW = msRt.sizeDelta.x > 100f ? msRt.sizeDelta.x : 940f;

                // Active Friend Header Bar seated cleanly at the top of the inner chat well (below red CHAT ribbon,
                // ending before the right hanging shield pennant!)
                BuildActiveFriendHeader(rightTf, origX, origW);

                // Message ScrollView cleanly below the Active Friend Header
                msRt.anchorMin = new Vector2(0.5f, 0.5f);
                msRt.anchorMax = new Vector2(0.5f, 0.5f);
                msRt.pivot = new Vector2(0.5f, 0.5f);
                msRt.anchoredPosition = new Vector2(origX, 16f);
                msRt.sizeDelta = new Vector2(origW, 662f);
                msRt.localScale = Vector3.one;

                var msImg = messageScrollRect.GetComponent<UnityEngine.UI.Image>();
                if (msImg != null) msImg.color = Color.clear;

                if (messageScrollRect.viewport != null)
                {
                    messageScrollRect.viewport.anchorMin = Vector2.zero;
                    messageScrollRect.viewport.anchorMax = Vector2.one;
                    messageScrollRect.viewport.offsetMin = new Vector2(4f, 0f);
                    messageScrollRect.viewport.offsetMax = new Vector2(-46f, 0f);
                }

                if (messageScrollRect.content != null)
                {
                    var vlg = messageScrollRect.content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
                    if (vlg != null)
                    {
                        vlg.padding = new RectOffset(10, 14, 12, 16);
                        vlg.spacing = 12f;
                        vlg.childControlWidth = true;
                        vlg.childControlHeight = true;
                        vlg.childForceExpandWidth = true;
                        vlg.childForceExpandHeight = false;
                    }
                }
            }

            // Keep original bottom input box & send button positions inside RightPanel's wood frame,
            // only improving text readability, margins, and crisp Send visual feedback!
            if (inputField != null)
            {
                if (inputField.textComponent != null)
                {
                    if (_font != null) inputField.textComponent.font = _font;
                    inputField.textComponent.fontSize = 22f;
                    inputField.textComponent.color = CreamTextColor;
                    inputField.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
                }
                if (inputField.placeholder is TMP_Text ph)
                {
                    if (_font != null) ph.font = _font;
                    ph.text = "Type a message...";
                    ph.fontSize = 20f;
                    ph.fontStyle = FontStyles.Italic;
                    ph.color = MutedTextColor;
                    ph.alignment = TextAlignmentOptions.MidlineLeft;
                }
            }
        }
    }

    private void BuildActiveFriendHeader(Transform rightPanel, float centerX, float width)
    {
        if (rightPanel.Find("ActiveFriendHeader") != null) return;

        _headerRoot = new GameObject("ActiveFriendHeader", typeof(RectTransform));
        _headerRoot.transform.SetParent(rightPanel, false);
        var hrt = _headerRoot.GetComponent<RectTransform>();
        hrt.anchorMin = new Vector2(0.5f, 0.5f);
        hrt.anchorMax = new Vector2(0.5f, 0.5f);
        hrt.pivot = new Vector2(0.5f, 0.5f);
        hrt.anchoredPosition = new Vector2(centerX, 384f);
        hrt.sizeDelta = new Vector2(width - 16f, 64f);
        hrt.localScale = Vector3.one;

        // Framed Avatar on left of Active Friend Header
        var avFrame = new GameObject("HeaderAvatarFrame", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Outline));
        avFrame.transform.SetParent(_headerRoot.transform, false);
        var afRt = avFrame.GetComponent<RectTransform>();
        afRt.anchorMin = new Vector2(0f, 0.5f);
        afRt.anchorMax = new Vector2(0f, 0.5f);
        afRt.pivot = new Vector2(0f, 0.5f);
        afRt.anchoredPosition = new Vector2(8f, 2f);
        afRt.sizeDelta = new Vector2(48f, 48f);
        var afBg = avFrame.GetComponent<UnityEngine.UI.Image>();
        afBg.color = new Color32(0x18, 0x11, 0x0C, 0xFA);
        afBg.raycastTarget = false;
        var afOut = avFrame.GetComponent<UnityEngine.UI.Outline>();
        afOut.effectColor = new Color32(0xC8, 0x9C, 0x46, 0xFF);
        afOut.effectDistance = new Vector2(1.5f, -1.5f);

        var avObj = new GameObject("HeaderAvatar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        avObj.transform.SetParent(avFrame.transform, false);
        var avRt = avObj.GetComponent<RectTransform>();
        avRt.anchorMin = Vector2.zero;
        avRt.anchorMax = Vector2.one;
        avRt.offsetMin = new Vector2(3f, 3f);
        avRt.offsetMax = new Vector2(-3f, -3f);
        _headerAvatarImg = avObj.GetComponent<UnityEngine.UI.Image>();
        _headerAvatarImg.preserveAspect = true;
        _headerAvatarImg.raycastTarget = false;
        _headerAvatarImg.enabled = false;

        // Friend Username
        var nameObj = new GameObject("HeaderFriendName", typeof(RectTransform), typeof(TextMeshProUGUI));
        nameObj.transform.SetParent(_headerRoot.transform, false);
        var nRt = nameObj.GetComponent<RectTransform>();
        nRt.anchorMin = new Vector2(0f, 0.5f);
        nRt.anchorMax = new Vector2(1f, 0.5f);
        nRt.pivot = new Vector2(0f, 0.5f);
        nRt.offsetMin = new Vector2(70f, 0f);
        nRt.offsetMax = new Vector2(-180f, 28f);
        _headerNameText = nameObj.GetComponent<TextMeshProUGUI>();
        if (_font != null) _headerNameText.font = _font;
        _headerNameText.text = "Select a Friend";
        _headerNameText.fontSize = 23f;
        _headerNameText.fontStyle = FontStyles.Bold;
        _headerNameText.color = CreamTextColor;
        _headerNameText.alignment = TextAlignmentOptions.MidlineLeft;
        _headerNameText.textWrappingMode = TextWrappingModes.NoWrap;
        _headerNameText.raycastTarget = false;

        // Circular pixel status dot + label right under username
        var dotObj = new GameObject("HeaderStatusDot", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        dotObj.transform.SetParent(_headerRoot.transform, false);
        var dRt = dotObj.GetComponent<RectTransform>();
        dRt.anchorMin = new Vector2(0f, 0.5f);
        dRt.anchorMax = new Vector2(0f, 0.5f);
        dRt.pivot = new Vector2(0f, 0.5f);
        dRt.anchoredPosition = new Vector2(72f, -14f);
        dRt.sizeDelta = new Vector2(11f, 11f);
        _headerStatusDot = dotObj.GetComponent<UnityEngine.UI.Image>();
        _headerStatusDot.sprite = GetOrCreateCircleDotSprite();
        _headerStatusDot.color = OfflineMutedColor;
        _headerStatusDot.raycastTarget = false;

        var stObj = new GameObject("HeaderStatusText", typeof(RectTransform), typeof(TextMeshProUGUI));
        stObj.transform.SetParent(_headerRoot.transform, false);
        var stRt = stObj.GetComponent<RectTransform>();
        stRt.anchorMin = new Vector2(0f, 0.5f);
        stRt.anchorMax = new Vector2(0f, 0.5f);
        stRt.pivot = new Vector2(0f, 0.5f);
        stRt.anchoredPosition = new Vector2(89f, -14f);
        stRt.sizeDelta = new Vector2(200f, 22f);
        _headerStatusText = stObj.GetComponent<TextMeshProUGUI>();
        if (_font != null) _headerStatusText.font = _font;
        _headerStatusText.text = string.Empty;
        _headerStatusText.fontSize = 15f;
        _headerStatusText.fontStyle = FontStyles.Bold;
        _headerStatusText.color = OfflineMutedColor;
        _headerStatusText.alignment = TextAlignmentOptions.MidlineLeft;
        _headerStatusText.raycastTarget = false;

        // Antique gold separator line at bottom of active friend header (stops before the hanging right shield pennant)
        var lineObj = new GameObject("HeaderDivider", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        lineObj.transform.SetParent(_headerRoot.transform, false);
        var lRt = lineObj.GetComponent<RectTransform>();
        lRt.anchorMin = new Vector2(0f, 0f);
        lRt.anchorMax = new Vector2(1f, 0f);
        lRt.pivot = new Vector2(0.5f, 0f);
        lRt.offsetMin = new Vector2(4f, 0f);
        lRt.offsetMax = new Vector2(-64f, 2f);
        var lImg = lineObj.GetComponent<UnityEngine.UI.Image>();
        lImg.color = DividerLineColor;
        lImg.raycastTarget = false;
    }

    public void SetActiveFriendHeader(string username, bool isOnline, string status, Sprite avatarSprite)
    {
        if (_headerNameText != null)
            _headerNameText.text = string.IsNullOrWhiteSpace(username) ? "Direct Message" : username;

        Color32 col = status == "in_match" ? BattleAmberColor : (isOnline ? OnlineGreenColor : OfflineMutedColor);
        string statusStr = status == "in_match" ? "In Battle" : (isOnline ? "Online" : "Offline");

        if (_headerStatusDot != null) _headerStatusDot.color = col;
        if (_headerStatusText != null)
        {
            _headerStatusText.text = statusStr;
            _headerStatusText.color = col;
        }
        if (_headerAvatarImg != null)
        {
            if (avatarSprite != null)
            {
                _headerAvatarImg.sprite = avatarSprite;
                _headerAvatarImg.color = Color.white;
                _headerAvatarImg.enabled = true;
            }
            else
            {
                _headerAvatarImg.enabled = false;
            }
        }
    }

    public GameObject SpawnTimestampDivider(Transform parent, string formattedTimestamp)
    {
        var row = new GameObject("TimestampDivider", typeof(RectTransform), typeof(UnityEngine.UI.LayoutElement));
        row.transform.SetParent(parent, false);
        var le = row.GetComponent<UnityEngine.UI.LayoutElement>();
        le.minHeight = 30f;
        le.preferredHeight = 30f;

        var pill = new GameObject("Pill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        pill.transform.SetParent(row.transform, false);
        var pRt = pill.GetComponent<RectTransform>();
        pRt.anchorMin = new Vector2(0.5f, 0.5f);
        pRt.anchorMax = new Vector2(0.5f, 0.5f);
        pRt.pivot = new Vector2(0.5f, 0.5f);
        pRt.sizeDelta = new Vector2(204f, 24f);
        var pImg = pill.GetComponent<UnityEngine.UI.Image>();
        pImg.color = TimestampBgColor;
        pImg.raycastTarget = false;

        var lbl = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lbl.transform.SetParent(pill.transform, false);
        var lRt = lbl.GetComponent<RectTransform>();
        lRt.anchorMin = Vector2.zero;
        lRt.anchorMax = Vector2.one;
        lRt.offsetMin = Vector2.zero;
        lRt.offsetMax = Vector2.zero;
        var tmp = lbl.GetComponent<TextMeshProUGUI>();
        if (_font != null) tmp.font = _font;
        tmp.text = formattedTimestamp;
        tmp.fontSize = 13.5f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = MutedTextColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        return row;
    }

    private static Sprite GetOrCreateCircleDotSprite()
    {
        if (_circleDotSprite != null) return _circleDotSprite;
        const int sz = 16;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color32[sz * sz];
        float c = (sz - 1) * 0.5f;
        for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                px[y * sz + x] = d <= 6.2f ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        _circleDotSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 16f);
        return _circleDotSprite;
    }

    private static TMP_FontAsset ResolveFont()
    {
        if (TMP_Settings.defaultFontAsset != null)
            return TMP_Settings.defaultFontAsset;
        var anyTmp = FindAnyObjectByType<TMP_Text>();
        return anyTmp != null ? anyTmp.font : null;
    }
}
