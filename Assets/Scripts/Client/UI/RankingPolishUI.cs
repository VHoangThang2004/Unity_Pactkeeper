using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Client-side visual & UX polish controller for 11_Ranking:
///   1. Sticky "My Rank" Footer pinned at the bottom of LeftPanel (distinct gold border, clickable to focus own stats)
///   2. Rank Progress Bar in Right Panel ("YOUR RANK") below Score showing progress toward next tier + next tier emblem
///   3. Fixes Rank Tier Popup header alignment (clean top banner plate, zero wooden border clipping) + card container padding
/// </summary>
public class RankingPolishUI : MonoBehaviour
{
    private const string WideLeaderboardFramePath = "UI/Ranking/UI_Leaderboard_Frame_Wide";

    // Exact LeaderboardEntryCard local X centers (card width = 917.2px) + uniform fit scale inside the complete 4-sided parchment window
    private const float RowFitScale = 0.95f;
    private const float ColNoX      = 43.6f;
    private const float ColNameX    = 208.0f;
    private const float ColLevelX   = 405.1f;
    private const float ColRankX    = 620.0f;
    private const float ColScoreX   = 865.9f;

    private static readonly Color32 HeaderInkColor   = new Color32(0x2B, 0x19, 0x0E, 0xFF);
    private static readonly Color32 WarmCreamColor   = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
    private static readonly Color32 MutedCreamColor  = new Color32(0xD6, 0xC6, 0xAA, 0xFF);
    private static readonly Color32 GoldBrightColor  = new Color32(0xFF, 0xD9, 0x66, 0xFF);
    private static readonly Color32 GoldTrimColor    = new Color32(0xC8, 0xA2, 0x52, 0xFF);
    private static readonly Color32 DarkWoodBg       = new Color32(0x1D, 0x15, 0x10, 0xFA);
    private static readonly Color32 FooterBg         = new Color32(0x28, 0x1E, 0x13, 0xFC);
    private static readonly Color32 TrackBg          = new Color32(0x10, 0x0B, 0x08, 0xFA);
    private static readonly Color32 ProgressFillCol  = new Color32(0xE8, 0xB4, 0x3C, 0xFF);

    private bool _built;

    // Sticky "My Rank" Overlay (reuses native LeaderboardEntryCard with exact (0,1) top-left alignment;
    // automatically hides when player's real row is visible in the viewport to prevent duplicates,
    // and docks to TOP or BOTTOM edge when scrolled past!)
    private GameObject _stickyFooterRoot;
    private RectTransform _stickyFooterRect;
    private GameObject _stickyCardPrefab;
    private LeaderboardEntryCard _stickyCardInstance;
    private RankingManager _rankingManager;
    private ScrollRect _leaderboardScrollRect;
    private RectTransform _myListRowRect;
    private bool _hasMyEntry;
    private readonly Vector3[] _vpCorners = new Vector3[4];
    private readonly Vector3[] _rowCorners = new Vector3[4];

    // Right Panel Rank Progress Bar
    private GameObject _progressRoot;
    private TextMeshProUGUI _progressLabelText;
    private Image _progressFillImg;
    private Image _nextTierBadgeImg;
    private TextMeshProUGUI _nextTierCaptionText;

    // Popup polish flag
    private bool _popupPolished;
    private GameObject _rankTierPopupPanel;
    private Transform _rankTierCardContainer;

    public void Initialize(
        ScrollRect leaderboardScrollRect,
        GameObject playerDetailPanel,
        TMP_Text detailScoreText,
        GameObject rankTierPopupPanel,
        Transform rankTierCardContainer,
        GameObject entryCardPrefab = null,
        RankingManager rankingManager = null)
    {
        if (_built) return;
        _built = true;

        _rankTierPopupPanel = rankTierPopupPanel;
        _rankTierCardContainer = rankTierCardContainer;
        _stickyCardPrefab = entryCardPrefab;
        _rankingManager = rankingManager;

        PolishLeaderboardFrameAndHeaders(leaderboardScrollRect);
        BuildStickyMyRankFooter(leaderboardScrollRect);
        BuildRankProgressBar(playerDetailPanel, detailScoreText);
        EnsureRankTierPopupPolished();
    }

    // -------------------------------------------------------
    // 0. Widened Pixel-Exact Leaderboard Frame + 5 Aligned Column Headers
    // -------------------------------------------------------

    private void PolishLeaderboardFrameAndHeaders(UnityEngine.UI.ScrollRect scrollRect)
    {
        if (scrollRect == null) return;

        var leftPanelRt = scrollRect.transform.parent as RectTransform;
        if (leftPanelRt == null) return;

        // 1. Widen LeftPanel cleanly (1116px, x: 12..1128 on 1920x1080, leaving crisp gap before RightPanel at x=1137)
        leftPanelRt.anchorMin = Vector2.zero;
        leftPanelRt.anchorMax = Vector2.one;
        leftPanelRt.pivot = new Vector2(0.5f, 0.5f);
        leftPanelRt.offsetMin = new Vector2(12f, 0f);
        leftPanelRt.offsetMax = new Vector2(-792f, -101.76f);

        // 2. Swap Frame to complete 4-sided pixel-art parchment & wood/iron Leaderboard frame (560x452)
        Transform frameTf = leftPanelRt.Find("Frame");
        if (frameTf is RectTransform frameRt)
        {
            frameRt.anchorMin = Vector2.zero;
            frameRt.anchorMax = Vector2.one;
            frameRt.pivot = new Vector2(0.5f, 0.5f);
            frameRt.offsetMin = Vector2.zero;
            frameRt.offsetMax = Vector2.zero;

            var frameImg = frameTf.GetComponent<UnityEngine.UI.Image>();
            Sprite wideSprite = Resources.Load<Sprite>(WideLeaderboardFramePath);
            if (frameImg != null && wideSprite != null)
            {
                frameImg.sprite = wideSprite;
                frameImg.type = UnityEngine.UI.Image.Type.Simple;
                frameImg.color = Color.white;
                frameImg.raycastTarget = false;
            }
        }

        // 3. UI_Leaderboard_Frame_Wide now has a complete 4-sided frame + continuous aged parchment interior,
        //    so disable legacy Background1 completely!
        Transform bg1Tf = leftPanelRt.Find("Background1");
        if (bg1Tf != null)
            bg1Tf.gameObject.SetActive(false);

        if (frameTf != null)
            frameTf.SetSiblingIndex(0);

        // 4. Seat LeaderboardScrollView strictly INSIDE the continuous parchment opening (x=49..510, y=92..405 of 560x452)
        //    with clean symmetrical margins on ALL 4 sides (left=108, right=108, bottom=108 above bottom frame, top=205 below ink divider)!
        const float scrollLeftInset   = 108f;
        const float scrollRightInset  = 108f;
        const float scrollBottomInset = 108f;
        const float scrollTopInset    = 205f;
        var scrollRt = scrollRect.transform as RectTransform;
        if (scrollRt != null)
        {
            scrollRt.SetSiblingIndex(1);
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.pivot = new Vector2(0.5f, 0.5f);
            scrollRt.offsetMin = new Vector2(scrollLeftInset, scrollBottomInset);
            scrollRt.offsetMax = new Vector2(-scrollRightInset, -scrollTopInset);

            var scrollBg = scrollRt.GetComponent<UnityEngine.UI.Image>();
            if (scrollBg != null) scrollBg.color = Color.clear;
        }

        // Viewport inset cleanly away from right scrollbar (width = 900 - 26 = 874px; fits 917.2 * 0.95 = 871.3px cards with zero clipping!)
        if (scrollRect.viewport != null)
        {
            scrollRect.viewport.anchorMin = Vector2.zero;
            scrollRect.viewport.anchorMax = Vector2.one;
            scrollRect.viewport.offsetMin = Vector2.zero;
            scrollRect.viewport.offsetMax = new Vector2(-26f, 0f);
        }

        if (scrollRect.content != null)
        {
            scrollRect.content.localScale = new Vector3(RowFitScale, RowFitScale, 1f);
        }

        if (scrollRect.verticalScrollbar != null && scrollRect.verticalScrollbar.transform is RectTransform sbRt)
        {
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = new Vector2(-1f, 0f);
            sbRt.sizeDelta = new Vector2(18f, -6f);
        }

        // 5. Build 5 dynamic TMP column headers ("No", "Name", "Level", "Rank", "Score") sharing the exact
        //    left origin (108px) & 0.95x horizontal mapping as Viewport rows, seated cleanly above the ink divider line!
        if (leftPanelRt.Find("LeaderboardColumnHeaders") == null)
        {
            var headerBar = new GameObject("LeaderboardColumnHeaders", typeof(RectTransform));
            headerBar.transform.SetParent(leftPanelRt, false);
            headerBar.transform.SetAsLastSibling();

            var hbRt = headerBar.GetComponent<RectTransform>();
            hbRt.anchorMin = new Vector2(0f, 1f);
            hbRt.anchorMax = new Vector2(1f, 1f);
            hbRt.pivot = new Vector2(0f, 1f);
            hbRt.offsetMin = new Vector2(scrollLeftInset, -192f);
            hbRt.offsetMax = new Vector2(-scrollRightInset, -120f);
            hbRt.localScale = Vector3.one;

            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font == null)
            {
                var anyTmp = FindAnyObjectByType<TMP_Text>();
                if (anyTmp != null) font = anyTmp.font;
            }

            CreateColumnHeaderLabel(headerBar.transform, "Header_No",    "No",    ColNoX    * RowFitScale, 80f,  font);
            CreateColumnHeaderLabel(headerBar.transform, "Header_Name",  "Name",  ColNameX  * RowFitScale, 240f, font);
            CreateColumnHeaderLabel(headerBar.transform, "Header_Level", "Level", ColLevelX * RowFitScale, 106f, font);
            CreateColumnHeaderLabel(headerBar.transform, "Header_Rank",  "Rank",  ColRankX  * RowFitScale, 228f, font);
            CreateColumnHeaderLabel(headerBar.transform, "Header_Score", "Score", ColScoreX * RowFitScale, 124f, font);
        }

        Canvas.ForceUpdateCanvases();
    }

    private static void CreateColumnHeaderLabel(
        Transform parent, string objName, string text, float centerX, float width, TMP_FontAsset font)
    {
        var go = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(centerX, 0f);
        rt.sizeDelta = new Vector2(width, 48f);
        rt.localScale = Vector3.one;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = 26f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = HeaderInkColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
    }

    // -------------------------------------------------------
    // 1. Sticky "My Rank" Footer — Reuses Native LeaderboardEntryCard Prefab!
    // -------------------------------------------------------

    private void BuildStickyMyRankFooter(ScrollRect scrollRect)
    {
        if (scrollRect == null) return;
        _leaderboardScrollRect = scrollRect;

        // Parent directly inside the ScrollRect's Viewport so horizontal bounds match real rows
        // pixel-for-pixel and NEVER overlap the right scrollbar gutter or outer frame!
        Transform hostParent = scrollRect.viewport != null ? (Transform)scrollRect.viewport : scrollRect.transform;
        if (hostParent == null) return;

        // Clean mask container ONLY (no extra dark box fill, no protruding yellow/bronze Outline!)
        _stickyFooterRoot = new GameObject("StickyMyRankOverlay", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        _stickyFooterRoot.transform.SetParent(hostParent, false);
        _stickyFooterRoot.transform.SetAsLastSibling();

        _stickyFooterRect = _stickyFooterRoot.GetComponent<RectTransform>();
        _stickyFooterRect.localScale = Vector3.one;

        // Transparent raycast blocker behind the card so scrolled rows behind aren't clicked through
        var backdrop = _stickyFooterRoot.GetComponent<Image>();
        backdrop.color = new Color(0f, 0f, 0f, 0f);
        backdrop.raycastTarget = true;

        // Instantiate exact native LeaderboardEntryCard prefab at TOP-LEFT (0,1) with size (0,0).
        // LeaderboardEntryCard's Background child sits at y=+5..-62 relative to root, so offset y=-5
        // aligns Background flush from y=0..-67 with ZERO top clipping and ZERO extra bottom space!
        if (_stickyCardPrefab != null)
        {
            var cardObj = Instantiate(_stickyCardPrefab, _stickyFooterRoot.transform);
            cardObj.name = "StickyMyRankCard";

            var rootImg = cardObj.GetComponent<Image>();
            if (rootImg != null) rootImg.enabled = false;
            var rootOut = cardObj.GetComponent<Outline>();
            if (rootOut != null) rootOut.enabled = false;

            var crt = cardObj.GetComponent<RectTransform>();
            if (crt != null)
            {
                crt.anchorMin = new Vector2(0f, 1f);
                crt.anchorMax = new Vector2(0f, 1f);
                crt.pivot     = new Vector2(0f, 1f);
                crt.anchoredPosition = new Vector2(0f, -5f * RowFitScale);
                crt.sizeDelta = Vector2.zero;
                crt.localScale = new Vector3(RowFitScale, RowFitScale, 1f);
            }
            _stickyCardInstance = cardObj.GetComponent<LeaderboardEntryCard>();
        }

        DockStickyOverlay(dockAtTop: false);
        _stickyFooterRoot.SetActive(false);
    }

    private void DockStickyOverlay(bool dockAtTop)
    {
        if (_stickyFooterRect == null) return;

        // Exact scaled height of LeaderboardEntryCard's Background sprite (67px * RowFitScale) — zero excess gap!
        const float rowHeight = 67f * RowFitScale;

        if (dockAtTop)
        {
            _stickyFooterRect.anchorMin = new Vector2(0f, 1f);
            _stickyFooterRect.anchorMax = new Vector2(1f, 1f);
            _stickyFooterRect.pivot     = new Vector2(0.5f, 1f);
            _stickyFooterRect.offsetMin = new Vector2(0f, -rowHeight);
            _stickyFooterRect.offsetMax = Vector2.zero;
        }
        else
        {
            _stickyFooterRect.anchorMin = new Vector2(0f, 0f);
            _stickyFooterRect.anchorMax = new Vector2(1f, 0f);
            _stickyFooterRect.pivot     = new Vector2(0.5f, 0f);
            _stickyFooterRect.offsetMin = Vector2.zero;
            _stickyFooterRect.offsetMax = new Vector2(0f, rowHeight);
        }
    }

    public void UpdateStickyMyRank(RankingManager.LeaderboardEntryData myEntry, Action onClick, RectTransform myListRowRect = null)
    {
        if (_stickyFooterRoot == null) return;
        _myListRowRect = myListRowRect;

        if (myEntry == null || _stickyCardInstance == null)
        {
            _hasMyEntry = false;
            _stickyFooterRoot.SetActive(false);
            return;
        }

        _hasMyEntry = true;
        _stickyCardInstance.Setup(myEntry, _rankingManager);

        // Keep root image/outline disabled after Setup (LeaderboardEntryCard.Setup adds Outline for current player)
        var cardRootImg = _stickyCardInstance.GetComponent<Image>();
        if (cardRootImg != null) cardRootImg.enabled = false;
        var cardRootOut = _stickyCardInstance.GetComponent<Outline>();
        if (cardRootOut != null) cardRootOut.enabled = false;

        RefreshStickyVisibility();
    }

    void LateUpdate()
    {
        if (_hasMyEntry)
            RefreshStickyVisibility();
    }

    private void RefreshStickyVisibility()
    {
        if (_stickyFooterRoot == null || _leaderboardScrollRect == null) return;

        // If the player is outside the top-100 list (no row in list), always show pinned at bottom
        if (_myListRowRect == null)
        {
            DockStickyOverlay(dockAtTop: false);
            if (!_stickyFooterRoot.activeSelf)
            {
                _stickyFooterRoot.SetActive(true);
                _stickyFooterRoot.transform.SetAsLastSibling();
            }
            return;
        }

        RectTransform viewport = _leaderboardScrollRect.viewport != null
            ? _leaderboardScrollRect.viewport
            : _leaderboardScrollRect.GetComponent<RectTransform>();
        if (viewport == null) return;

        viewport.GetWorldCorners(_vpCorners);
        float vpBottom = _vpCorners[0].y;
        float vpTop    = _vpCorners[1].y;

        // LeaderboardEntryCard's visible row extends ~67px below its (0,0) top-left root
        Vector3 rowTopWorld    = _myListRowRect.TransformPoint(new Vector3(0f, 0f, 0f));
        Vector3 rowBottomWorld = _myListRowRect.TransformPoint(new Vector3(0f, -66f, 0f));
        float rowCenterY = (rowTopWorld.y + rowBottomWorld.y) * 0.5f;

        bool isVisibleInViewport = rowCenterY >= vpBottom && rowCenterY <= vpTop;
        if (isVisibleInViewport)
        {
            // Player's real row is on screen -> hide sticky overlay so there is ZERO duplicate!
            if (_stickyFooterRoot.activeSelf)
                _stickyFooterRoot.SetActive(false);
        }
        else
        {
            // Scrolled past above -> dock TOP; scrolled above it -> dock BOTTOM
            bool dockTop = rowCenterY > vpTop;
            DockStickyOverlay(dockTop);
            if (!_stickyFooterRoot.activeSelf)
                _stickyFooterRoot.SetActive(true);
            _stickyFooterRoot.transform.SetAsLastSibling();
        }
    }

    // -------------------------------------------------------
    // 2. Rank Progress Bar in Right Panel ("YOUR RANK")
    // -------------------------------------------------------

    private void BuildRankProgressBar(GameObject playerDetailPanel, TMP_Text detailScoreText)
    {
        if (playerDetailPanel == null) return;

        Transform parent = playerDetailPanel.transform;
        if (parent.Find("RankProgressBarWidget") != null || parent.Find("RankingProgressWidget") != null) return;

        // Seat ScoreText dead-center inside our ornate gold-riveted Score plaque,
        // leaving a clean 85px gap below for the Rank Progress Bar (zero overlap on Score or Winrate/Matches)
        float targetY = -290f;

        // Load Inspector-editable pixel-art Prefab first
        var prefab = Resources.Load<RankingProgressWidgetView>(RankingProgressWidgetView.ResourcePrefabPath);
        if (prefab != null)
        {
            var view = Instantiate(prefab, parent);
            view.name = "RankProgressBarWidget";
            var vrt = view.GetComponent<RectTransform>();
            if (vrt != null)
            {
                vrt.anchoredPosition = new Vector2(0f, targetY);
                vrt.localScale = Vector3.one;
            }

            _progressRoot = view.gameObject;
            _progressLabelText = view.ProgressLabelText;
            _progressFillImg = view.ProgressFillImage;
            _nextTierBadgeImg = view.NextTierBadgeImage;
            _nextTierCaptionText = view.NextTierCaptionText;
            return;
        }

        // Fallback if prefab is missing
        _progressRoot = new GameObject("RankProgressBarWidget", typeof(RectTransform), typeof(Image), typeof(Outline));
        _progressRoot.transform.SetParent(parent, false);
        var rt = _progressRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, targetY);
        rt.sizeDelta = new Vector2(412f, 44f);

        var bg = _progressRoot.GetComponent<Image>();
        bg.color = DarkWoodBg;
        bg.raycastTarget = false;
        var brd = _progressRoot.GetComponent<Outline>();
        brd.effectColor = GoldTrimColor;
        brd.effectDistance = new Vector2(1.5f, -1.5f);

        // Left section (label + slim gold bar track)
        var lblObj = new GameObject("ProgressLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(_progressRoot.transform, false);
        var lrt = lblObj.GetComponent<RectTransform>();
        lrt.anchorMin = new Vector2(0f, 0.48f); lrt.anchorMax = new Vector2(1f, 1f);
        lrt.offsetMin = new Vector2(12f, 0f);   lrt.offsetMax = new Vector2(-52f, -2f);

        _progressLabelText = lblObj.GetComponent<TextMeshProUGUI>();
        _progressLabelText.font = TMP_Settings.defaultFontAsset;
        _progressLabelText.text = "0 / 100 pts to Master";
        _progressLabelText.fontSize = 13.5f;
        _progressLabelText.fontStyle = FontStyles.Bold;
        _progressLabelText.color = WarmCreamColor;
        _progressLabelText.alignment = TextAlignmentOptions.MidlineLeft;
        _progressLabelText.textWrappingMode = TextWrappingModes.NoWrap;
        _progressLabelText.raycastTarget = false;

        // Track
        var trackObj = new GameObject("Track", typeof(RectTransform), typeof(Image), typeof(Outline));
        trackObj.transform.SetParent(_progressRoot.transform, false);
        var trt = trackObj.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0f, 0f); trt.anchorMax = new Vector2(1f, 0.42f);
        trt.offsetMin = new Vector2(12f, 6f); trt.offsetMax = new Vector2(-52f, -1f);
        var tBg = trackObj.GetComponent<Image>();
        tBg.color = TrackBg;
        tBg.raycastTarget = false;
        var tOut = trackObj.GetComponent<Outline>();
        tOut.effectColor = new Color32(0x6E, 0x54, 0x2F, 0xCC);
        tOut.effectDistance = new Vector2(1f, -1f);

        // Fill
        var fillObj = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillObj.transform.SetParent(trackObj.transform, false);
        var frt = fillObj.GetComponent<RectTransform>();
        frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
        frt.offsetMin = new Vector2(1.5f, 1.5f); frt.offsetMax = new Vector2(-1.5f, -1.5f);
        _progressFillImg = fillObj.GetComponent<Image>();
        _progressFillImg.color = ProgressFillCol;
        _progressFillImg.type = Image.Type.Filled;
        _progressFillImg.fillMethod = Image.FillMethod.Horizontal;
        _progressFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
        _progressFillImg.fillAmount = 0f;
        _progressFillImg.raycastTarget = false;

        // Right section: Compact Next-tier emblem + tiny "NEXT" caption
        var nextBadgeObj = new GameObject("NextTierBadge", typeof(RectTransform), typeof(Image));
        nextBadgeObj.transform.SetParent(_progressRoot.transform, false);
        var nrt = nextBadgeObj.GetComponent<RectTransform>();
        nrt.anchorMin = new Vector2(1f, 0.5f); nrt.anchorMax = new Vector2(1f, 0.5f);
        nrt.pivot     = new Vector2(1f, 0.5f);
        nrt.anchoredPosition = new Vector2(-10f, 4f);
        nrt.sizeDelta = new Vector2(26f, 26f);
        _nextTierBadgeImg = nextBadgeObj.GetComponent<Image>();
        _nextTierBadgeImg.preserveAspect = true;
        _nextTierBadgeImg.raycastTarget = false;

        var capObj = new GameObject("NextCaption", typeof(RectTransform), typeof(TextMeshProUGUI));
        capObj.transform.SetParent(_progressRoot.transform, false);
        var crt = capObj.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(1f, 0f); crt.anchorMax = new Vector2(1f, 0f);
        crt.pivot     = new Vector2(1f, 0f);
        crt.anchoredPosition = new Vector2(-6f, 1f);
        crt.sizeDelta = new Vector2(36f, 12f);
        _nextTierCaptionText = capObj.GetComponent<TextMeshProUGUI>();
        _nextTierCaptionText.font = TMP_Settings.defaultFontAsset;
        _nextTierCaptionText.text = "NEXT";
        _nextTierCaptionText.fontSize = 9f;
        _nextTierCaptionText.fontStyle = FontStyles.Bold;
        _nextTierCaptionText.color = GoldBrightColor;
        _nextTierCaptionText.alignment = TextAlignmentOptions.Center;
        _nextTierCaptionText.raycastTarget = false;
    }

    public void UpdateRankProgress(
        int score,
        int currentTier,
        int currentTierMinScore,
        int nextTierMinScore,
        string nextTierName,
        Sprite nextTierBadge,
        bool isMaxTier)
    {
        if (_progressRoot == null) return;

        if (isMaxTier)
        {
            if (_progressLabelText != null)
                _progressLabelText.text = "<color=#FFD966>MAX TIER REACHED - UNION</color>";
            if (_progressFillImg != null)
                _progressFillImg.fillAmount = 1f;
            if (_nextTierBadgeImg != null)
            {
                _nextTierBadgeImg.sprite = nextTierBadge;
                _nextTierBadgeImg.enabled = nextTierBadge != null;
            }
            if (_nextTierCaptionText != null)
                _nextTierCaptionText.text = "MAX";
            return;
        }

        if (currentTier < 0)
        {
            if (_progressLabelText != null)
                _progressLabelText.text = $"0 / {nextTierMinScore} pts to {nextTierName}";
            if (_progressFillImg != null)
                _progressFillImg.fillAmount = 0f;
        }
        else
        {
            int span = Mathf.Max(1, nextTierMinScore - currentTierMinScore);
            int gained = Mathf.Clamp(score - currentTierMinScore, 0, span);
            float ratio = Mathf.Clamp01((float)gained / span);

            if (_progressLabelText != null)
                _progressLabelText.text = $"{score} / {nextTierMinScore} pts to <color=#FFD966>{nextTierName}</color>";
            if (_progressFillImg != null)
                _progressFillImg.fillAmount = ratio;
        }

        if (_nextTierBadgeImg != null)
        {
            _nextTierBadgeImg.sprite = nextTierBadge;
            _nextTierBadgeImg.enabled = nextTierBadge != null;
        }
        if (_nextTierCaptionText != null)
            _nextTierCaptionText.text = "NEXT";
    }

    // -------------------------------------------------------
    // 3. Fix Rank Tier Popup Alignment & Card Padding
    // -------------------------------------------------------

    public void EnsureRankTierPopupPolished()
    {
        if (_popupPolished || _rankTierPopupPanel == null)
            return;
        _popupPolished = true;

        // Locate "Title" inside RankTierPopup (often clips top wooden border)
        TMP_Text titleTmp = null;
        foreach (var tmp in _rankTierPopupPanel.GetComponentsInChildren<TMP_Text>(true))
        {
            if (tmp != null && tmp.gameObject.name.IndexOf("Title", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                titleTmp = tmp;
                break;
            }
        }

        if (titleTmp != null && titleTmp.transform.parent != null && titleTmp.transform.parent.Find("RankTierBannerPlate") == null)
        {
            Transform titleParent = titleTmp.transform.parent;
            var origRt = titleTmp.rectTransform;

            var plate = new GameObject("RankTierBannerPlate", typeof(RectTransform), typeof(Image), typeof(Outline));
            plate.transform.SetParent(titleParent, false);
            plate.transform.SetAsLastSibling();

            var prt = plate.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 1f);
            prt.anchorMax = new Vector2(0.5f, 1f);
            prt.pivot     = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0f, -18f);
            prt.sizeDelta = new Vector2(360f, 52f);

            var pBg = plate.GetComponent<Image>();
            pBg.raycastTarget = false;
            if (!PactkeeperUISpriteKit.ApplyGoldRibbon(pBg, 1.8f))
            {
                pBg.color = DarkWoodBg;
                var pOut = plate.GetComponent<Outline>();
                pOut.effectColor = GoldTrimColor;
                pOut.effectDistance = new Vector2(2f, -2f);
            }

            // Re-parent title cleanly inside the banner plate
            titleTmp.transform.SetParent(plate.transform, false);
            StretchFull(origRt);
            origRt.offsetMin = new Vector2(12f, 2f);
            origRt.offsetMax = new Vector2(-12f, -2f);
            titleTmp.font = TMP_Settings.defaultFontAsset;
            titleTmp.fontSize = 26f;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.color = WarmCreamColor;
            titleTmp.alignment = TextAlignmentOptions.Center;
            titleTmp.raycastTarget = false;
        }

        // Clean horizontal padding & spacing around tier cards
        if (_rankTierCardContainer != null)
        {
            var hlg = _rankTierCardContainer.GetComponent<HorizontalLayoutGroup>();
            if (hlg != null)
            {
                hlg.padding = new RectOffset(28, 28, 16, 16);
                hlg.spacing = Mathf.Max(hlg.spacing, 18f);
                hlg.childAlignment = TextAnchor.MiddleLeft;
            }
        }
    }

    // -------------------------------------------------------
    // Helpers
    // -------------------------------------------------------

    private static TextMeshProUGUI CreateFooterText(
        string name, Transform parent, string text, float fontSize,
        FontStyles style, Color32 color, TextAlignmentOptions align,
        float preferredWidth, float flexibleWidth = 0f)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        obj.transform.SetParent(parent, false);
        var le = obj.GetComponent<LayoutElement>();
        le.preferredWidth = preferredWidth;
        if (flexibleWidth > 0f) le.flexibleWidth = flexibleWidth;

        var tmp = obj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
