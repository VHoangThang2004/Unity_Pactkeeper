using TMPro;
using UnityEngine;

/// <summary>
/// ZZZ-inspired 2-column dark-fantasy pixel-art UI layout & card restyler for FriendTabManager (3_MainMenu).
/// Uses bespoke 9-slice pixel sprites from Resources/UI/SocialKit/ so Friend and Chat share one cohesive kit:
///   - Full-screen dimmed backdrop blocking click-through to MainMenu
///   - Left vertical navigation rail (My Friends / Requests / Add & Search) with true active-tab sprite swap
///   - Unified dark-walnut right chamber across all 3 tabs (eliminating flat brown Search prototype box)
///   - ZZZ-style 2-tier horizontal Friend/Request/Search cards (Lv badge on avatar corner, bio left, status & pixel CTAs right)
/// </summary>
public sealed class FriendSocialPolishUI : MonoBehaviour
{
    public enum CardKind { Friend, Request, Search }

    private const string FriendFramePath  = "UI/SocialKit/UI_Social_FriendFrame";
    private const string PanelWellPath    = "UI/SocialKit/UI_Social_PanelWell";
    private const string NavActivePath    = "UI/SocialKit/UI_Social_NavTab_Active";
    private const string NavIdlePath      = "UI/SocialKit/UI_Social_NavTab_Idle";
    private const string FriendCardPath   = "UI/SocialKit/UI_Social_FriendCard";
    private const string BtnGoldPath      = "UI/SocialKit/UI_Social_Btn_Gold";
    private const string BtnBronzePath    = "UI/SocialKit/UI_Social_Btn_Bronze";
    private const string BtnCrimsonPath   = "UI/SocialKit/UI_Social_Btn_Crimson";
    private const string InputBoxPath     = "UI/SocialKit/UI_Social_InputBox";
    private const string IconSearchPath   = "UI/SocialKit/UI_Social_Icon_Search";
    private const string IconEnvelopePath = "UI/SocialKit/UI_Social_Icon_Envelope";

    private static readonly Color32 DimBackdropColor  = new Color32(0x0A, 0x07, 0x06, 0xBC); // ~74% alpha
    private static readonly Color32 ActiveTabInkColor = new Color32(0x26, 0x14, 0x08, 0xFF);
    private static readonly Color32 IdleTabCreamColor = new Color32(0xEB, 0xDC, 0xBF, 0xFF);
    private static readonly Color32 NameCreamColor    = new Color32(0xFF, 0xF6, 0xE2, 0xFF);
    private static readonly Color32 BioParchmentColor = new Color32(0xCA, 0xB7, 0x97, 0xFF);
    private static readonly Color32 GoldTextColor     = new Color32(0xFF, 0xE2, 0x8A, 0xFF);
    private static readonly Color32 LevelPillBg       = new Color32(0x18, 0x11, 0x0C, 0xF2);
    private static readonly Color32 LevelPillBorder   = new Color32(0xE0, 0xB2, 0x4A, 0xFF);
    private static readonly Color32 OnlineGreenColor  = new Color32(0x62, 0xD9, 0x7E, 0xFF);
    private static readonly Color32 BattleAmberColor  = new Color32(0xFF, 0xCF, 0x64, 0xFF);
    private static readonly Color32 OfflineMutedColor = new Color32(0x9A, 0x8D, 0x7E, 0xFF);

    private Sprite _friendFrameSprite;
    private Sprite _panelWellSprite;
    private Sprite _navActiveSprite;
    private Sprite _navIdleSprite;
    private Sprite _friendCardSprite;
    private Sprite _btnGoldSprite;
    private Sprite _btnBronzeSprite;
    private Sprite _btnCrimsonSprite;
    private Sprite _inputBoxSprite;
    private Sprite _iconSearchSprite;
    private Sprite _iconEnvelopeSprite;

    private GameObject _dimBackdrop;
    private RectTransform _leftNavRail;
    private RectTransform _rightChamberWell;
    private TMP_Text _sectionHeaderText;
    private TMP_FontAsset _font;
    private bool _built;

    public void Initialize(
        GameObject panel,
        UnityEngine.UI.Button closeButton,
        TMP_Text onlineCountText,
        UnityEngine.UI.Button friendsTabButton,
        UnityEngine.UI.Button requestsTabButton,
        UnityEngine.UI.Button searchTabButton,
        GameObject requestsBadge,
        GameObject friendsView,
        GameObject requestsView,
        GameObject searchView,
        TMP_InputField searchInput,
        TMP_Text emptyFriendText,
        TMP_Text emptyRequestsText,
        TMP_Text emptySearchText,
        System.Action onBackdropClicked)
    {
        if (_built || panel == null) return;
        _built = true;

        LoadSprites();
        _font = ResolveFont();

        // If the scene was baked with Tools -> Pactkeeper -> Apply Friend & Chat UI To Assets,
        // bind directly to the native Scene GameObjects and NEVER overwrite Inspector/Scene View edits!
        if (panel.transform.Find("FriendLeftNavRail") != null)
        {
            BindBakedScene(panel, onBackdropClicked);
            return;
        }

        BuildDimBackdrop(panel, onBackdropClicked);
        BuildTwoColumnStructure(
            panel, closeButton, onlineCountText,
            friendsTabButton, requestsTabButton, searchTabButton, requestsBadge,
            friendsView, requestsView, searchView, searchInput,
            emptyFriendText, emptyRequestsText, emptySearchText);
    }

    private void BindBakedScene(GameObject panel, System.Action onBackdropClicked)
    {
        Transform parent = panel.transform.parent;
        if (parent != null)
        {
            Transform dimTf = parent.Find("FriendDimBackdrop");
            if (dimTf != null)
            {
                _dimBackdrop = dimTf.gameObject;
                var dimBtn = _dimBackdrop.GetComponent<UnityEngine.UI.Button>();
                if (dimBtn != null)
                {
                    dimBtn.onClick.RemoveAllListeners();
                    dimBtn.onClick.AddListener(() => onBackdropClicked?.Invoke());
                }
                _dimBackdrop.SetActive(panel.activeSelf);
            }
            else
            {
                BuildDimBackdrop(panel, onBackdropClicked);
            }
        }

        _sectionHeaderText = panel.transform.Find("SectionHeaderTitle")?.GetComponent<TMP_Text>();
    }

    public void SetBackdropVisible(bool visible)
    {
        if (_dimBackdrop != null)
            _dimBackdrop.SetActive(visible);
    }

    public void UpdateActiveTabVisuals(
        UnityEngine.UI.Button friendsTab,
        UnityEngine.UI.Button requestsTab,
        UnityEngine.UI.Button searchTab,
        int activeIndex)
    {
        ApplyNavTabSprite(friendsTab,  activeIndex == 0, "My Friends");
        ApplyNavTabSprite(requestsTab, activeIndex == 1, "Requests");
        ApplyNavTabSprite(searchTab,   activeIndex == 2, "Add / Search");

        if (_sectionHeaderText != null)
        {
            _sectionHeaderText.text = activeIndex switch
            {
                0 => "MY FRIENDS",
                1 => "FRIEND REQUESTS",
                _ => "FIND PLAYERS"
            };
        }
    }

    // -------------------------------------------------------
    // 1. Dim Backdrop & ZZZ Two-Column Shell
    // -------------------------------------------------------

    private void BuildDimBackdrop(GameObject panel, System.Action onBackdropClicked)
    {
        Transform parent = panel.transform.parent;
        if (parent == null) return;

        Transform existing = parent.Find("FriendDimBackdrop");
        if (existing != null)
        {
            _dimBackdrop = existing.gameObject;
            return;
        }

        _dimBackdrop = new GameObject("FriendDimBackdrop", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        _dimBackdrop.transform.SetParent(parent, false);
        _dimBackdrop.transform.SetSiblingIndex(panel.transform.GetSiblingIndex());

        var rt = _dimBackdrop.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;

        var img = _dimBackdrop.GetComponent<UnityEngine.UI.Image>();
        img.color = DimBackdropColor;
        img.raycastTarget = true;

        var btn = _dimBackdrop.GetComponent<UnityEngine.UI.Button>();
        btn.transition = UnityEngine.UI.Selectable.Transition.None;
        btn.onClick.AddListener(() => onBackdropClicked?.Invoke());

        _dimBackdrop.SetActive(panel.activeSelf);
    }

    private void BuildTwoColumnStructure(
        GameObject panel,
        UnityEngine.UI.Button closeButton,
        TMP_Text onlineCountText,
        UnityEngine.UI.Button friendsTabButton,
        UnityEngine.UI.Button requestsTabButton,
        UnityEngine.UI.Button searchTabButton,
        GameObject requestsBadge,
        GameObject friendsView,
        GameObject requestsView,
        GameObject searchView,
        TMP_InputField searchInput,
        TMP_Text emptyFriendText,
        TMP_Text emptyRequestsText,
        TMP_Text emptySearchText)
    {
        Transform root = panel.transform;

        // Swap outer frame to our clean bespoke UI_Social_FriendFrame if loaded
        bool hasNewFrame = false;
        var panelImg = panel.GetComponent<UnityEngine.UI.Image>();
        if (panelImg != null && _friendFrameSprite != null)
        {
            panelImg.sprite = _friendFrameSprite;
            panelImg.type = UnityEngine.UI.Image.Type.Simple;
            panelImg.color = Color.white;
            panelImg.preserveAspect = false;
            hasNewFrame = true;
        }

        float outerPadX    = hasNewFrame ? 64f  : 50f;
        float outerBottom  = hasNewFrame ? 62f  : 42f;
        float topBarHeight = hasNewFrame ? 190f : 108f;
        float headerMidY   = hasNewFrame ? -108f : -62f;
        const float navWidth = 296f;
        const float colGap = 18f;
        float rightColLeft = outerPadX + navWidth + colGap;

        var titleObj = new GameObject("SocialHubTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleObj.transform.SetParent(root, false);
        var titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(0f, 1f);
        titleRt.pivot = new Vector2(0f, 0.5f);
        titleRt.anchoredPosition = hasNewFrame ? new Vector2(outerPadX + 12f, headerMidY) : new Vector2(92f, headerMidY);
        titleRt.sizeDelta = hasNewFrame ? new Vector2(navWidth, 48f) : new Vector2(318f, 40f);
        var titleTmp = titleObj.GetComponent<TextMeshProUGUI>();
        if (_font != null) titleTmp.font = _font;
        titleTmp.text = "SOCIAL";
        titleTmp.fontSize = hasNewFrame ? 32f : 26f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.color = GoldTextColor;
        titleTmp.alignment = hasNewFrame ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
        titleTmp.raycastTarget = false;

        var secObj = new GameObject("SectionHeaderTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
        secObj.transform.SetParent(root, false);
        var secRt = secObj.GetComponent<RectTransform>();
        secRt.anchorMin = new Vector2(0f, 1f);
        secRt.anchorMax = new Vector2(0f, 1f);
        secRt.pivot = new Vector2(0f, 0.5f);
        secRt.anchoredPosition = hasNewFrame ? new Vector2(rightColLeft + 6f, headerMidY) : new Vector2(468f, headerMidY);
        secRt.sizeDelta = new Vector2(480f, 44f);
        _sectionHeaderText = secObj.GetComponent<TextMeshProUGUI>();
        if (_font != null) _sectionHeaderText.font = _font;
        _sectionHeaderText.text = "MY FRIENDS";
        _sectionHeaderText.fontSize = 26f;
        _sectionHeaderText.fontStyle = FontStyles.Bold;
        _sectionHeaderText.color = NameCreamColor;
        _sectionHeaderText.alignment = TextAlignmentOptions.MidlineLeft;
        _sectionHeaderText.raycastTarget = false;

        if (onlineCountText != null)
        {
            var ocRt = onlineCountText.rectTransform;
            ocRt.anchorMin = new Vector2(1f, 1f);
            ocRt.anchorMax = new Vector2(1f, 1f);
            ocRt.pivot = new Vector2(1f, 0.5f);
            ocRt.anchoredPosition = hasNewFrame ? new Vector2(-162f, headerMidY) : new Vector2(-132f, headerMidY);
            ocRt.sizeDelta = new Vector2(300f, 44f);
            if (_font != null) onlineCountText.font = _font;
            onlineCountText.fontSize = 22f;
            onlineCountText.fontStyle = FontStyles.Bold;
            onlineCountText.color = GoldTextColor;
            onlineCountText.alignment = TextAlignmentOptions.MidlineRight;
            onlineCountText.raycastTarget = false;
        }

        if (hasNewFrame && closeButton != null && closeButton.transform is RectTransform cRt)
        {
            cRt.anchorMin = new Vector2(1f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = new Vector2(-78f, headerMidY);
            cRt.sizeDelta = new Vector2(62f, 62f);
            cRt.localScale = Vector3.one;
        }

        // 1. Left Vertical Navigation Rail (ZZZ-style vertical dark-walnut channel)
        var railObj = new GameObject("FriendLeftNavRail", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        railObj.transform.SetParent(root, false);
        railObj.transform.SetSiblingIndex(0);
        _leftNavRail = railObj.GetComponent<RectTransform>();
        _leftNavRail.anchorMin = new Vector2(0f, 0f);
        _leftNavRail.anchorMax = new Vector2(0f, 1f);
        _leftNavRail.pivot = new Vector2(0f, 0.5f);
        _leftNavRail.offsetMin = new Vector2(outerPadX, outerBottom);
        _leftNavRail.offsetMax = new Vector2(outerPadX + navWidth, -topBarHeight);
        _leftNavRail.localScale = Vector3.one;
        ApplySlicedWell(railObj.GetComponent<UnityEngine.UI.Image>());

        // Stack the 3 real nav buttons vertically inside the Left Nav Rail
        PlaceVerticalNavButton(friendsTabButton,  0, "My Friends");
        PlaceVerticalNavButton(requestsTabButton, 1, "Requests");
        PlaceVerticalNavButton(searchTabButton,   2, "Add / Search");

        // Pin Requests unread badge neatly onto the top-right corner of RequestsButton
        if (requestsBadge != null && requestsTabButton != null)
        {
            requestsBadge.transform.SetParent(requestsTabButton.transform, false);
            requestsBadge.transform.SetAsLastSibling();
            if (requestsBadge.transform is RectTransform brt)
            {
                brt.anchorMin = new Vector2(1f, 1f);
                brt.anchorMax = new Vector2(1f, 1f);
                brt.pivot = new Vector2(0.5f, 0.5f);
                brt.anchoredPosition = new Vector2(-12f, -10f);
                brt.sizeDelta = new Vector2(28f, 28f);
                brt.localScale = Vector3.one;
            }
        }

        // 2. Right Main Content Chamber (unified dark walnut well shared by all 3 tabs!)
        var wellObj = new GameObject("FriendRightChamberWell", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        wellObj.transform.SetParent(root, false);
        wellObj.transform.SetSiblingIndex(1);
        _rightChamberWell = wellObj.GetComponent<RectTransform>();
        _rightChamberWell.anchorMin = Vector2.zero;
        _rightChamberWell.anchorMax = Vector2.one;
        _rightChamberWell.pivot = new Vector2(0.5f, 0.5f);
        _rightChamberWell.offsetMin = new Vector2(rightColLeft, outerBottom);
        _rightChamberWell.offsetMax = new Vector2(-outerPadX, -topBarHeight);
        _rightChamberWell.localScale = Vector3.one;
        ApplySlicedWell(wellObj.GetComponent<UnityEngine.UI.Image>());

        // Align all 3 ScrollViews cleanly inside the Right Content Chamber
        ConfigureScrollViewInsideChamber(friendsView,  rightColLeft + 14f, outerPadX + 14f, topBarHeight + 14f, outerBottom + 14f);
        ConfigureScrollViewInsideChamber(requestsView, rightColLeft + 14f, outerPadX + 14f, topBarHeight + 14f, outerBottom + 14f);
        ConfigureScrollViewInsideChamber(searchView,   rightColLeft + 14f, outerPadX + 14f, topBarHeight + 88f, outerBottom + 14f);

        // 3. Sleek Medieval Search Input Bar pinned cleanly across the top of the Right Chamber (Search tab)
        if (searchInput != null)
        {
            var siRt = searchInput.GetComponent<RectTransform>();
            if (siRt != null)
            {
                siRt.anchorMin = new Vector2(0f, 1f);
                siRt.anchorMax = new Vector2(1f, 1f);
                siRt.pivot = new Vector2(0.5f, 1f);
                siRt.offsetMin = new Vector2(rightColLeft + 18f, -(topBarHeight + 74f));
                siRt.offsetMax = new Vector2(-(outerPadX + 18f), -(topBarHeight + 16f));
                siRt.localScale = Vector3.one;
            }

            var siImg = searchInput.GetComponent<UnityEngine.UI.Image>();
            if (siImg != null && _inputBoxSprite != null)
            {
                siImg.sprite = _inputBoxSprite;
                siImg.type = UnityEngine.UI.Image.Type.Sliced;
                siImg.color = Color.white;
            }

            // Crisp pixel-art magnifying glass icon inside left edge of search bar
            if (searchInput.transform.Find("SearchPixelIcon") == null && _iconSearchSprite != null)
            {
                var icObj = new GameObject("SearchPixelIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                icObj.transform.SetParent(searchInput.transform, false);
                var icRt = icObj.GetComponent<RectTransform>();
                icRt.anchorMin = new Vector2(0f, 0.5f);
                icRt.anchorMax = new Vector2(0f, 0.5f);
                icRt.pivot = new Vector2(0f, 0.5f);
                icRt.anchoredPosition = new Vector2(16f, 0f);
                icRt.sizeDelta = new Vector2(30f, 30f);
                var icImg = icObj.GetComponent<UnityEngine.UI.Image>();
                icImg.sprite = _iconSearchSprite;
                icImg.preserveAspect = true;
                icImg.raycastTarget = false;
            }

            // Clean centered text area inside search bar
            var textArea = searchInput.transform.Find("Text Area") as RectTransform;
            if (textArea != null)
            {
                textArea.anchorMin = Vector2.zero;
                textArea.anchorMax = Vector2.one;
                textArea.offsetMin = new Vector2(56f, 6f);
                textArea.offsetMax = new Vector2(-20f, -6f);
            }

            if (searchInput.textComponent != null)
            {
                if (_font != null) searchInput.textComponent.font = _font;
                searchInput.textComponent.fontSize = 21f;
                searchInput.textComponent.color = NameCreamColor;
                searchInput.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
            }
            if (searchInput.placeholder is TMP_Text ph)
            {
                if (_font != null) ph.font = _font;
                ph.text = "Search players by username or ID...";
                ph.fontSize = 20f;
                ph.fontStyle = FontStyles.Italic;
                ph.color = new Color32(0xAA, 0x98, 0x7E, 0xD8);
                ph.alignment = TextAlignmentOptions.MidlineLeft;
            }
        }

        // 4. Clean illustrated empty states (no flat prototype double-box!)
        PolishEmptyState(emptyFriendText,   _iconEnvelopeSprite, "No Friends Yet");
        PolishEmptyState(emptyRequestsText, _iconEnvelopeSprite, "No Pending Requests");
        PolishEmptyState(emptySearchText,   _iconSearchSprite,   "Type a username or ID to search");

        // Ensure Close button stays cleanly on top-right
        if (closeButton != null && closeButton.transform.parent != null)
            closeButton.transform.parent.SetAsLastSibling();
    }

    private void PlaceVerticalNavButton(UnityEngine.UI.Button btn, int index, string labelText)
    {
        if (btn == null || _leftNavRail == null) return;

        btn.transform.SetParent(_leftNavRail, false);
        var rt = btn.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -(22f + index * 84f));
            rt.sizeDelta = new Vector2(256f, 68f);
            rt.localScale = Vector3.one;
        }

        // Normalize Button colors so Selectable never dims the active gold sprite
        var cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.06f, 1.04f, 1f, 1f);
        cb.pressedColor = new Color(0.90f, 0.86f, 0.82f, 1f);
        cb.selectedColor = Color.white;
        btn.colors = cb;

        var label = btn.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            if (_font != null) label.font = _font;
            label.text = labelText;
            label.fontSize = 22f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
        }
    }

    private void ApplyNavTabSprite(UnityEngine.UI.Button btn, bool active, string labelText)
    {
        if (btn == null) return;

        var img = btn.GetComponent<UnityEngine.UI.Image>();
        if (img != null)
        {
            Sprite sp = active ? _navActiveSprite : _navIdleSprite;
            if (sp != null)
            {
                img.sprite = sp;
                img.type = UnityEngine.UI.Image.Type.Sliced;
            }
            img.color = Color.white;
        }

        var label = btn.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.text = labelText;
            label.color = active ? ActiveTabInkColor : IdleTabCreamColor;
        }
    }

    private static void ConfigureScrollViewInsideChamber(
        GameObject viewObj, float left, float right, float top, float bottom)
    {
        if (viewObj == null) return;

        var rt = viewObj.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            rt.localScale = Vector3.one;
        }

        // Remove any opaque prototype background & Outline on the ScrollView itself so FriendRightChamberWell shines uniformly
        var bg = viewObj.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bg.sprite = null;
            bg.color = new Color(0f, 0f, 0f, 0f);
        }
        var oldOutline = viewObj.GetComponent<UnityEngine.UI.Outline>();
        if (oldOutline != null) oldOutline.enabled = false;

        var scroll = viewObj.GetComponent<UnityEngine.UI.ScrollRect>();
        if (scroll != null)
        {
            if (scroll.viewport != null)
            {
                scroll.viewport.anchorMin = Vector2.zero;
                scroll.viewport.anchorMax = Vector2.one;
                scroll.viewport.offsetMin = new Vector2(4f, 4f);
                scroll.viewport.offsetMax = new Vector2(-24f, -4f);
            }
            if (scroll.content != null)
            {
                var vlg = scroll.content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.padding = new RectOffset(6, 6, 6, 10);
                    vlg.spacing = 12f;
                    vlg.childControlWidth = true;
                    vlg.childControlHeight = true;
                    vlg.childForceExpandWidth = true;
                    vlg.childForceExpandHeight = false;
                }
            }
        }
    }

    private void PolishEmptyState(TMP_Text emptyText, Sprite iconSprite, string defaultCaption)
    {
        if (emptyText == null) return;

        var rt = emptyText.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, -18f);
        rt.sizeDelta = new Vector2(680f, 54f);

        if (_font != null) emptyText.font = _font;
        if (string.IsNullOrWhiteSpace(emptyText.text))
            emptyText.text = defaultCaption;
        emptyText.fontSize = 23f;
        emptyText.fontStyle = FontStyles.Bold;
        emptyText.color = BioParchmentColor;
        emptyText.alignment = TextAlignmentOptions.Center;
        emptyText.raycastTarget = false;

        // Attach a clean pixel icon directly as child of emptyText (so SetActive toggles both together!)
        if (iconSprite != null && emptyText.transform.Find("EmptyPixelIcon") == null)
        {
            var icObj = new GameObject("EmptyPixelIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            icObj.transform.SetParent(emptyText.transform, false);
            var icRt = icObj.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0.5f, 1f);
            icRt.anchorMax = new Vector2(0.5f, 1f);
            icRt.pivot = new Vector2(0.5f, 0f);
            icRt.anchoredPosition = new Vector2(0f, 14f);
            icRt.sizeDelta = new Vector2(48f, 48f);
            var icImg = icObj.GetComponent<UnityEngine.UI.Image>();
            icImg.sprite = iconSprite;
            icImg.color = new Color(1f, 1f, 1f, 0.85f);
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;
        }
    }

    // -------------------------------------------------------
    // 2. ZZZ Two-Tier Dark-Fantasy Card Restyler
    // -------------------------------------------------------

    public void PolishCard(GameObject itemObj, CardKind kind, bool isOnline = false, string status = "offline")
    {
        if (itemObj == null) return;

        Transform root = itemObj.transform;
        Color32 statusCol = status == "in_match" ? BattleAmberColor : (isOnline ? OnlineGreenColor : OfflineMutedColor);

        // If prefab was baked via SocialUIAssetBaker, preserve all Prefab RectTransforms/styles
        // and only update live dynamic states (online presence color & button interactable label color).
        if (root.Find("AvatarLevelPill") != null)
        {
            var bakedDot = FindChild<UnityEngine.UI.Image>(root, "StatusDot");
            if (bakedDot != null) bakedDot.color = statusCol;
            var bakedStatus = FindChild<TMP_Text>(root, "StatusText");
            if (bakedStatus != null) bakedStatus.color = statusCol;

            if (kind == CardKind.Friend)
            {
                var chBtn = FindChild<UnityEngine.UI.Button>(root, "ChallengeButton");
                if (chBtn != null)
                {
                    var lbl = chBtn.GetComponentInChildren<TMP_Text>(true);
                    if (lbl != null) lbl.color = chBtn.interactable ? NameCreamColor : new Color32(0xA4, 0x98, 0x8A, 0xCC);
                }
            }
            else if (kind == CardKind.Search)
            {
                var actionBtn = FindChild<UnityEngine.UI.Button>(root, "ActionButton");
                if (actionBtn != null)
                {
                    var img = actionBtn.GetComponent<UnityEngine.UI.Image>();
                    Sprite sp = actionBtn.interactable ? _btnGoldSprite : _btnBronzeSprite;
                    if (img != null && sp != null) img.sprite = sp;
                    var lbl = actionBtn.GetComponentInChildren<TMP_Text>(true);
                    if (lbl != null) lbl.color = actionBtn.interactable ? NameCreamColor : new Color32(0xA4, 0x98, 0x8A, 0xCC);
                }
            }
            return;
        }

        // Fallback (before baking): restyle dynamically at runtime
        var le = itemObj.GetComponent<UnityEngine.UI.LayoutElement>();
        if (le == null) le = itemObj.AddComponent<UnityEngine.UI.LayoutElement>();
        le.minHeight = 104f;
        le.preferredHeight = 104f;
        le.flexibleHeight = 0f;

        // Replace flat pinkish-gray background with rich dark-walnut & bronze pixel banner card
        var rootImg = itemObj.GetComponent<UnityEngine.UI.Image>();
        if (rootImg != null && _friendCardSprite != null)
        {
            rootImg.sprite = _friendCardSprite;
            rootImg.type = UnityEngine.UI.Image.Type.Sliced;
            rootImg.color = Color.white;
        }

        // Disable any legacy HorizontalLayoutGroup on prefab root so our exact ZZZ 2-tier anchors hold cleanly
        var hlg = itemObj.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        if (hlg != null) hlg.enabled = false;

        // --- LEFT: Circular Avatar + Corner Level Badge Pill (ZZZ pattern!) ---
        var avatarImg = FindChild<UnityEngine.UI.Image>(root, "Avatar");
        if (avatarImg != null)
        {
            // Keep avatar's frame parent or avatar itself cleanly docked on far left
            RectTransform avatarHost = avatarImg.transform.parent != root && avatarImg.transform.parent is RectTransform pRt
                ? pRt
                : avatarImg.rectTransform;
            avatarHost.anchorMin = new Vector2(0f, 0.5f);
            avatarHost.anchorMax = new Vector2(0f, 0.5f);
            avatarHost.pivot = new Vector2(0f, 0.5f);
            avatarHost.anchoredPosition = new Vector2(20f, 0f);
            avatarHost.sizeDelta = new Vector2(74f, 74f);
            avatarHost.localScale = Vector3.one;
            avatarImg.preserveAspect = true;
        }

        var levelTxt = FindChild<TMP_Text>(root, "LevelText");
        if (levelTxt != null)
        {
            // Wrap LevelText in a crisp miniature gold-rimmed pill tucked onto the top-left corner of the Avatar!
            Transform pillTf = root.Find("AvatarLevelPill");
            RectTransform pillRt;
            if (pillTf == null)
            {
                var pillObj = new GameObject("AvatarLevelPill", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Outline));
                pillObj.transform.SetParent(root, false);
                pillObj.transform.SetAsLastSibling();
                pillRt = pillObj.GetComponent<RectTransform>();
                var pillBg = pillObj.GetComponent<UnityEngine.UI.Image>();
                pillBg.color = LevelPillBg;
                pillBg.raycastTarget = false;
                var pillOut = pillObj.GetComponent<UnityEngine.UI.Outline>();
                pillOut.effectColor = LevelPillBorder;
                pillOut.effectDistance = new Vector2(1.5f, -1.5f);
                pillTf = pillObj.transform;
            }
            else
            {
                pillRt = pillTf as RectTransform;
            }

            if (pillRt != null)
            {
                pillRt.anchorMin = new Vector2(0f, 1f);
                pillRt.anchorMax = new Vector2(0f, 1f);
                pillRt.pivot = new Vector2(0f, 1f);
                pillRt.anchoredPosition = new Vector2(14f, -10f);
                pillRt.sizeDelta = new Vector2(54f, 22f);
                pillRt.localScale = Vector3.one;
            }

            // Hide legacy LevelBackground child (in FriendItem.prefab it lives under NameText!)
            var oldLvBg = FindChild<UnityEngine.UI.Image>(root, "LevelBackground");
            if (oldLvBg != null) oldLvBg.gameObject.SetActive(false);

            levelTxt.transform.SetParent(pillTf, false);
            var lrt = levelTxt.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(2f, 0f);
            lrt.offsetMax = new Vector2(-2f, 0f);
            lrt.localScale = Vector3.one;
            if (_font != null) levelTxt.font = _font;
            levelTxt.fontSize = 13.5f;
            levelTxt.fontStyle = FontStyles.Bold;
            levelTxt.color = GoldTextColor;
            levelTxt.alignment = TextAlignmentOptions.Center;
            levelTxt.textWrappingMode = TextWrappingModes.NoWrap;
            levelTxt.raycastTarget = false;
        }

        // --- CENTER-LEFT: Username (top) + Bio/Signature (bottom) ---
        var nameTxt = FindChild<TMP_Text>(root, "NameText");
        if (nameTxt != null)
        {
            var nrt = nameTxt.rectTransform;
            nrt.anchorMin = new Vector2(0f, 0.5f);
            nrt.anchorMax = new Vector2(0f, 0.5f);
            nrt.pivot = new Vector2(0f, 0.5f);
            nrt.anchoredPosition = new Vector2(112f, 18f);
            nrt.sizeDelta = new Vector2(520f, 36f);
            nrt.localScale = Vector3.one;
            if (_font != null) nameTxt.font = _font;
            nameTxt.fontSize = 25f;
            nameTxt.fontStyle = FontStyles.Bold;
            nameTxt.color = NameCreamColor;
            nameTxt.alignment = TextAlignmentOptions.MidlineLeft;
            nameTxt.textWrappingMode = TextWrappingModes.NoWrap;
            nameTxt.overflowMode = TextOverflowModes.Ellipsis;
            nameTxt.raycastTarget = false;
        }

        var sigTxt = FindChild<TMP_Text>(root, "SignatureText");
        if (sigTxt != null)
        {
            var srt = sigTxt.rectTransform;
            srt.anchorMin = new Vector2(0f, 0.5f);
            srt.anchorMax = new Vector2(0f, 0.5f);
            srt.pivot = new Vector2(0f, 0.5f);
            srt.anchoredPosition = new Vector2(112f, -18f);
            srt.sizeDelta = new Vector2(540f, 28f);
            srt.localScale = Vector3.one;
            if (_font != null) sigTxt.font = _font;
            sigTxt.fontSize = 17f;
            sigTxt.fontStyle = FontStyles.Italic;
            sigTxt.color = BioParchmentColor;
            sigTxt.alignment = TextAlignmentOptions.MidlineLeft;
            sigTxt.textWrappingMode = TextWrappingModes.NoWrap;
            sigTxt.overflowMode = TextOverflowModes.Ellipsis;
            sigTxt.raycastTarget = false;
        }

        // --- RIGHT TOP: Presence Dot + Status Label (cleanly right-aligned like ZZZ!) ---
        var statusDot = FindChild<UnityEngine.UI.Image>(root, "StatusDot");
        var statusTxt = FindChild<TMP_Text>(root, "StatusText");

        if (statusTxt != null)
        {
            var stRt = statusTxt.rectTransform;
            stRt.anchorMin = new Vector2(1f, 1f);
            stRt.anchorMax = new Vector2(1f, 1f);
            stRt.pivot = new Vector2(1f, 1f);
            stRt.anchoredPosition = new Vector2(-24f, -14f);
            stRt.sizeDelta = new Vector2(150f, 24f);
            stRt.localScale = Vector3.one;
            if (_font != null) statusTxt.font = _font;
            statusTxt.fontSize = 16f;
            statusTxt.fontStyle = FontStyles.Bold;
            statusTxt.color = statusCol;
            statusTxt.alignment = TextAlignmentOptions.MidlineRight;
            statusTxt.textWrappingMode = TextWrappingModes.NoWrap;
            statusTxt.raycastTarget = false;
        }

        if (statusDot != null)
        {
            var dotRt = statusDot.rectTransform;
            dotRt.anchorMin = new Vector2(1f, 1f);
            dotRt.anchorMax = new Vector2(1f, 1f);
            dotRt.pivot = new Vector2(1f, 0.5f);
            dotRt.anchoredPosition = new Vector2(-114f, -26f);
            dotRt.sizeDelta = new Vector2(12f, 12f);
            dotRt.localScale = Vector3.one;
            statusDot.color = statusCol;
            statusDot.raycastTarget = false;
        }

        // --- RIGHT BOTTOM: Unified Pixel-Art Action Buttons (same design family, zero squished icons!) ---
        if (kind == CardKind.Friend)
        {
            var removeBtn = FindChild<UnityEngine.UI.Button>(root, "RemoveButton");
            var chatBtn = FindNamedButtonCI(root, "chatbutton");
            var challengeBtn = FindChild<UnityEngine.UI.Button>(root, "ChallengeButton");

            StyleCardActionButton(removeBtn,    _btnCrimsonSprite, "X",       new Vector2(-22f, 16f),  new Vector2(42f, 38f),  18f);
            StyleCardActionButton(chatBtn,      _btnGoldSprite,    "Message", new Vector2(-74f, 16f),  new Vector2(128f, 38f), 17f);
            StyleCardActionButton(challengeBtn, _btnBronzeSprite,  "Invite",  new Vector2(-212f, 16f), new Vector2(114f, 38f), 17f);
        }
        else if (kind == CardKind.Request)
        {
            var declineBtn = FindChild<UnityEngine.UI.Button>(root, "DeclineButton");
            var acceptBtn  = FindChild<UnityEngine.UI.Button>(root, "AcceptButton");

            StyleCardActionButton(declineBtn, _btnCrimsonSprite, "Decline", new Vector2(-22f, 16f),  new Vector2(118f, 40f), 17f);
            StyleCardActionButton(acceptBtn,  _btnGoldSprite,    "Accept",  new Vector2(-290f, 16f), new Vector2(126f, 40f), 17f);
        }
        else if (kind == CardKind.Search)
        {
            var actionBtn = FindChild<UnityEngine.UI.Button>(root, "ActionButton")
                ?? FindChild<UnityEngine.UI.Button>(root, "AcceptButton")
                ?? FindChild<UnityEngine.UI.Button>(root, "ChallengeButton");
            if (actionBtn != null)
            {
                var existingTmp = actionBtn.GetComponentInChildren<TMP_Text>(true);
                string txt = existingTmp != null && !string.IsNullOrWhiteSpace(existingTmp.text) ? existingTmp.text : "Add Friend";
                Sprite sp = actionBtn.interactable ? _btnGoldSprite : _btnBronzeSprite;
                StyleCardActionButton(actionBtn, sp, txt, new Vector2(-22f, 16f), new Vector2(150f, 40f), 17f);
            }

            var friended = root.Find("Friended");
            if (friended is RectTransform frt)
            {
                frt.anchorMin = new Vector2(1f, 0f);
                frt.anchorMax = new Vector2(1f, 0f);
                frt.pivot = new Vector2(1f, 0f);
                frt.anchoredPosition = new Vector2(-24f, 20f);
                frt.sizeDelta = new Vector2(130f, 34f);
            }
        }
    }

    private void StyleCardActionButton(
        UnityEngine.UI.Button btn, Sprite sprite, string labelText, Vector2 anchoredPos, Vector2 size, float fontSize)
    {
        if (btn == null) return;

        var rt = btn.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;
        }

        // Clear any legacy SpriteSwap disabledSprite AND stale Image.overrideSprite (e.g. old baked "INVITE" graphic)
        btn.spriteState = default;
        btn.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
        var cb = UnityEngine.UI.ColorBlock.defaultColorBlock;
        cb.normalColor      = Color.white;
        cb.highlightedColor = new Color(1.08f, 1.05f, 1.00f, 1f);
        cb.pressedColor     = new Color(0.86f, 0.82f, 0.78f, 1f);
        cb.selectedColor    = Color.white;
        cb.disabledColor    = new Color(0.62f, 0.58f, 0.54f, 0.72f);
        cb.colorMultiplier  = 1f;
        cb.fadeDuration     = 0.08f;
        btn.colors = cb;

        var img = btn.GetComponent<UnityEngine.UI.Image>();
        if (img != null)
        {
            img.overrideSprite = null;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = UnityEngine.UI.Image.Type.Sliced;
                img.color = Color.white;
            }
        }

        // Force Selectable to immediately apply our new ColorTint state (especially when disabled)
        bool wasInteractable = btn.interactable;
        btn.interactable = !wasInteractable;
        btn.interactable = wasInteractable;

        // Hide stray sub-icons (like old vector chat icon or squished box icon) and ensure one crisp centered TMP label
        TMP_Text label = null;
        for (int i = 0; i < btn.transform.childCount; i++)
        {
            Transform child = btn.transform.GetChild(i);
            var tmp = child.GetComponent<TMP_Text>();
            if (tmp != null && label == null)
            {
                label = tmp;
                child.gameObject.SetActive(true);
            }
            else
            {
                child.gameObject.SetActive(false);
            }
        }

        if (label == null)
        {
            var lblObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblObj.transform.SetParent(btn.transform, false);
            label = lblObj.GetComponent<TextMeshProUGUI>();
        }

        var lrt = label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(6f, 2f);
        lrt.offsetMax = new Vector2(-6f, -2f);
        lrt.localScale = Vector3.one;

        if (_font != null) label.font = _font;
        label.text = labelText;
        label.fontSize = fontSize;
        label.fontStyle = FontStyles.Bold;
        label.color = btn.interactable ? NameCreamColor : new Color32(0xA4, 0x98, 0x8A, 0xCC);
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
    }

    // -------------------------------------------------------
    // Helpers
    // -------------------------------------------------------

    private void ApplySlicedWell(UnityEngine.UI.Image img)
    {
        if (img == null) return;
        if (_panelWellSprite != null)
        {
            img.sprite = _panelWellSprite;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = Color.white;
        }
        else
        {
            img.color = new Color32(0x1E, 0x15, 0x10, 0xF2);
        }
        img.raycastTarget = false;
    }

    private void LoadSprites()
    {
        _friendFrameSprite  = Resources.Load<Sprite>(FriendFramePath);
        _panelWellSprite    = Resources.Load<Sprite>(PanelWellPath);
        _navActiveSprite    = Resources.Load<Sprite>(NavActivePath);
        _navIdleSprite      = Resources.Load<Sprite>(NavIdlePath);
        _friendCardSprite   = Resources.Load<Sprite>(FriendCardPath);
        _btnGoldSprite      = Resources.Load<Sprite>(BtnGoldPath);
        _btnBronzeSprite    = Resources.Load<Sprite>(BtnBronzePath);
        _btnCrimsonSprite   = Resources.Load<Sprite>(BtnCrimsonPath);
        _inputBoxSprite     = Resources.Load<Sprite>(InputBoxPath);
        _iconSearchSprite   = Resources.Load<Sprite>(IconSearchPath);
        _iconEnvelopeSprite = Resources.Load<Sprite>(IconEnvelopePath);
    }

    private static TMP_FontAsset ResolveFont()
    {
        if (TMP_Settings.defaultFontAsset != null)
            return TMP_Settings.defaultFontAsset;
        var anyTmp = FindAnyObjectByType<TMP_Text>();
        return anyTmp != null ? anyTmp.font : null;
    }

    private static T FindChild<T>(Transform root, string exactName) where T : Component
    {
        Transform direct = root.Find(exactName);
        if (direct != null && direct.TryGetComponent(out T directComp))
            return directComp;
        foreach (var c in root.GetComponentsInChildren<T>(true))
            if (string.Equals(c.gameObject.name, exactName, System.StringComparison.OrdinalIgnoreCase))
                return c;
        return null;
    }

    private static UnityEngine.UI.Button FindNamedButtonCI(Transform root, string name)
    {
        foreach (var b in root.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            if (string.Equals(b.gameObject.name, name, System.StringComparison.OrdinalIgnoreCase))
                return b;
        return null;
    }
}
