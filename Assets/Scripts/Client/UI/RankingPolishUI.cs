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

        BuildStickyMyRankFooter(leaderboardScrollRect);
        BuildRankProgressBar(playerDetailPanel, detailScoreText);
        EnsureRankTierPopupPolished();
    }

    // -------------------------------------------------------
    // 1. Sticky "My Rank" Footer — Reuses Native LeaderboardEntryCard Prefab!
    // -------------------------------------------------------

    private void BuildStickyMyRankFooter(ScrollRect scrollRect)
    {
        if (scrollRect == null) return;
        _leaderboardScrollRect = scrollRect;
        var scrollRt = scrollRect.GetComponent<RectTransform>();
        Transform leftPanel = scrollRect.transform.parent;
        if (scrollRt == null || leftPanel == null) return;

        // Keep LeaderboardScrollView full height! Sticky overlay appears ONLY when player's real row
        // scrolls out of view (docking cleanly at TOP or BOTTOM edge — ZERO duplicate when visible!).
        _stickyFooterRoot = new GameObject("StickyMyRankOverlay", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(RectMask2D));
        _stickyFooterRoot.transform.SetParent(leftPanel, false);
        _stickyFooterRoot.transform.SetAsLastSibling();

        _stickyFooterRect = _stickyFooterRoot.GetComponent<RectTransform>();
        _stickyFooterRect.localScale = Vector3.one;

        var backdrop = _stickyFooterRoot.GetComponent<Image>();
        backdrop.color = new Color32(0x16, 0x10, 0x0C, 0xF5);
        backdrop.raycastTarget = true;

        var border = _stickyFooterRoot.GetComponent<Outline>();
        border.effectColor = new Color32(0x8C, 0x6B, 0x3B, 0xE0); // Subtle dark bronze matching leaderboard frame (no glaring yellow box)
        border.effectDistance = new Vector2(1.5f, -1.5f);

        // Instantiate exact native LeaderboardEntryCard prefab at TOP-LEFT (0,1) with size (0,0)
        // matching VerticalLayoutGroup's exact placement (its children span x:0..917, y:0..-67).
        if (_stickyCardPrefab != null)
        {
            var cardObj = Instantiate(_stickyCardPrefab, _stickyFooterRoot.transform);
            cardObj.name = "StickyMyRankCard";

            // Disable any root Image so it NEVER paints a stray white rectangle!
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
                crt.anchoredPosition = new Vector2(0f, 0f);
                crt.sizeDelta = Vector2.zero;
                crt.localScale = Vector3.one;
            }
            _stickyCardInstance = cardObj.GetComponent<LeaderboardEntryCard>();
        }

        DockStickyOverlay(dockAtTop: false);
        _stickyFooterRoot.SetActive(false);
    }

    private void DockStickyOverlay(bool dockAtTop)
    {
        if (_stickyFooterRect == null || _leaderboardScrollRect == null) return;
        var scrollRt = _leaderboardScrollRect.GetComponent<RectTransform>();
        if (scrollRt == null) return;

        const float rowHeight = 67f;
        float sideInset = Mathf.Abs(scrollRt.sizeDelta.x) * 0.5f;
        float centerShiftX = scrollRt.anchoredPosition.x;
        float leftInset  = Mathf.Max(28f, sideInset + centerShiftX);
        float rightInset = Mathf.Max(28f, sideInset - centerShiftX);

        if (dockAtTop)
        {
            // Pin cleanly right at the top of LeaderboardScrollView (just below "No / Name | Level / Rank | Score")
            float topOffset = scrollRt.anchoredPosition.y;
            _stickyFooterRect.anchorMin = new Vector2(0f, 1f);
            _stickyFooterRect.anchorMax = new Vector2(1f, 1f);
            _stickyFooterRect.pivot     = new Vector2(0.5f, 1f);
            _stickyFooterRect.offsetMin = new Vector2(leftInset, topOffset - rowHeight);
            _stickyFooterRect.offsetMax = new Vector2(-rightInset, topOffset);
        }
        else
        {
            // Pin cleanly inside the bottom edge of LeaderboardScrollView (with 4px inset clear of corner gems)
            float bottomFromTop = scrollRt.anchoredPosition.y - scrollRt.sizeDelta.y + 4f;
            _stickyFooterRect.anchorMin = new Vector2(0f, 1f);
            _stickyFooterRect.anchorMax = new Vector2(1f, 1f);
            _stickyFooterRect.pivot     = new Vector2(0.5f, 1f);
            _stickyFooterRect.offsetMin = new Vector2(leftInset, bottomFromTop);
            _stickyFooterRect.offsetMax = new Vector2(-rightInset, bottomFromTop + rowHeight);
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
        if (parent.Find("RankProgressBarWidget") != null) return;

        // Nudge ScoreText up slightly inside its existing box to give crisp vertical breathing room
        float targetY = -286f;
        if (detailScoreText != null)
        {
            var srt = detailScoreText.rectTransform;
            srt.anchoredPosition = new Vector2(srt.anchoredPosition.x, srt.anchoredPosition.y + 8f);
            targetY = srt.anchoredPosition.y - 62f;
        }

        // Sleek compact progress strip (clean thin brass border — fits neatly between Score box and Winrate/Matches)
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
