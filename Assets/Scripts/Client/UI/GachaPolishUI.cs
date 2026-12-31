using System;
using TMPro;
using UnityEngine;

/// <summary>
/// Client-side visual & layout redesign controller for 9_Gacha (1920x1080):
///   - Preserves the full-screen animated CandleBg_Animator background around the entire hall
///   - Sleek left vertical dark-mahogany banner rail with golden active-tab bezel & chevron
///   - Framed center-right Hero Banner Showcase Card with 16:9 aspect-preserved PromoImage,
///     left editorial gradient scrim, category ribbon, bold gilded title, highlighted Pity/Guarantee
///     plaque with progress bar, description, and bottom-left duration readout
///   - Balanced bottom dock over the candlelit desk: [Inspect Unit] [History] [Rates] on left,
///     [PULL 1] [PULL 10] (+ Skip toggle cleanly above) on right, keeping C0_S13 targets intact
/// </summary>
public class GachaPolishUI : MonoBehaviour
{
    private const string HeroFrameSpritePath       = "UI/GachaRedesign/UI_Gacha_HeroFrame";
    private const string BannerRailSpritePath      = "UI/GachaRedesign/UI_Gacha_BannerRail";
    private const string TabActiveFrameSpritePath  = "UI/GachaRedesign/UI_Gacha_TabFrame_Active";
    private const string TabIdleFrameSpritePath    = "UI/GachaRedesign/UI_Gacha_TabFrame_Idle";
    private const string CategoryRibbonSpritePath  = "UI/GachaRedesign/UI_Gacha_CategoryRibbon";
    private const string GuaranteeStripSpritePath  = "UI/GachaRedesign/UI_Gacha_GuaranteeStrip";

    // Hero Showcase Card coordinates in 1920x1080 canvas space (origin = center)
    private const float RailLeftMargin    = 36f;
    private const float RailWidth         = 264f;
    private const float HeroLeftFromEdge  = 354f; // 54px gap from left rail
    private const float HeroRightFromEdge = 64f;
    private const float HeroTopFromEdge   = 156f; // leaves top bar + flickering candle visible
    private const float HeroBottomFromEdge = 216f; // leaves candlelit desk + bottom dock visible

    private static readonly Color32 WarmCreamColor      = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
    private static readonly Color32 ParchmentBodyColor  = new Color32(0xF0, 0xE1, 0xC2, 0xFF);
    private static readonly Color32 AntiqueGoldColor    = new Color32(0xDF, 0xC1, 0x86, 0xFF);
    public  static readonly Color32 InkColor            = new Color32(0x3A, 0x24, 0x12, 0xFF);
    private static readonly Color32 DarkOutlineColor    = new Color32(0x14, 0x0D, 0x09, 0xFF);
    private static readonly Color32 SilverRimColor      = new Color32(0xC8, 0xD4, 0xE3, 0xFF);
    private static readonly Color32 SilverBtnBg         = new Color32(0x23, 0x28, 0x34, 0xFA);
    private static readonly Color32 GoldRimColor        = new Color32(0xFF, 0xD9, 0x66, 0xFF);
    private static readonly Color32 GoldBrightColor     = new Color32(0xFF, 0xE6, 0x99, 0xFF);
    private static readonly Color32 GoldBtnBg           = new Color32(0x8C, 0x5D, 0x14, 0xFA);
    private static readonly Color32 WoodBtnBg           = new Color32(0x27, 0x1C, 0x14, 0xF5);
    private static readonly Color32 BronzeRimColor      = new Color32(0x9E, 0x7B, 0x48, 0xFF);
    private static readonly Color32 InspectBtnBg        = new Color32(0x3B, 0x28, 0x14, 0xFA);
    private static readonly Color32 LimitedRibbonTint   = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
    private static readonly Color32 PermanentRibbonTint = new Color32(0xD8, 0xB8, 0x92, 0xFF);

    // Rarity frame/glow colors (referenced by GachaManager / GachaRevealUI)
    public static readonly Color32 RarityCommonColor    = new Color32(0x9E, 0x9E, 0x9E, 0xFF);
    public static readonly Color32 RarityRareColor      = new Color32(0x3B, 0x9E, 0xFF, 0xFF);
    public static readonly Color32 RarityEpicColor      = new Color32(0xA8, 0x55, 0xF7, 0xFF);
    public static readonly Color32 RarityLegendaryColor = new Color32(0xFF, 0xD7, 0x00, 0xFF);

    private static Sprite _horizontalScrimSprite;
    private static Sprite _cachedTabActiveFrame;
    private static Sprite _cachedTabIdleFrame;

    private GachaManager _manager;
    private bool _built;
    private Material _outlinedTextMat;

    // Redesigned Hero Card widgets
    private RectTransform _heroCardRect;
    private UnityEngine.UI.Image _categoryRibbonImage;
    private TextMeshProUGUI _categoryRibbonText;
    private TextMeshProUGUI _pityCounterText;
    private UnityEngine.UI.Image _pityProgressFill;
    private UnityEngine.UI.Image _roll1GemIcon;
    private UnityEngine.UI.Image _roll10GemIcon;
    private TextMeshProUGUI _roll1PriceText;
    private TextMeshProUGUI _roll10PriceText;

    void OnDestroy()
    {
        if (_outlinedTextMat != null)
        {
            Destroy(_outlinedTextMat);
            _outlinedTextMat = null;
        }
    }

    public void Initialize(GachaManager manager, Sprite gemSprite, UnityEngine.UI.Toggle skipToggle)
    {
        if (_built || manager == null) return;
        _built = true;
        _manager = manager;

        PolishBackButton();
        EnsureAnimatedBackgroundVisible();
        BuildLeftBannerRail();
        BuildFramedHeroShowcase();
        PolishBottomBannerButtons(gemSprite);
        ArrangeBottomBar(skipToggle);
        InkTexts(manager.ratesPanel);
        InkTexts(manager.historyPanel);
        InkTexts(manager.errorPanel);
        if (manager.historyPanel != null && manager.historyPanel.transform.Find("Box/Title") is RectTransform title)
        {
            title.anchoredPosition = new Vector2(0f, title.anchoredPosition.y);
            var titleTmp = title.GetComponent<TMP_Text>();
            if (titleTmp != null)
                titleTmp.horizontalAlignment = HorizontalAlignmentOptions.Center;
        }
    }

    // -------------------------------------------------------
    // 1. Preserve Animated Background & Top Header
    // -------------------------------------------------------

    private void EnsureAnimatedBackgroundVisible()
    {
        var canvas = ResolveMainCanvas();
        if (canvas == null) return;

        // Guarantee BackGroundMask / BackGround Animator stays active and unobstructed
        var bgMask = canvas.transform.Find("BackGroundMask");
        if (bgMask != null)
        {
            bgMask.gameObject.SetActive(true);
            var bg = bgMask.Find("BackGround");
            if (bg != null)
            {
                bg.gameObject.SetActive(true);
                var anim = bg.GetComponent<Animator>();
                if (anim != null) anim.enabled = true;
            }
        }

        // Ensure GachaDetailsPanel itself does not draw an opaque full-screen box over BackGround
        if (_manager.bannerPromotionalImage != null && _manager.bannerPromotionalImage.transform.parent != null)
        {
            var detailsImg = _manager.bannerPromotionalImage.transform.parent.GetComponent<UnityEngine.UI.Image>();
            if (detailsImg != null)
            {
                detailsImg.color = new Color(0f, 0f, 0f, 0f);
                detailsImg.raycastTarget = false;
            }
        }
    }

    private Canvas ResolveMainCanvas()
    {
        if (_manager != null && _manager.roll1Button != null)
            return _manager.roll1Button.GetComponentInParent<Canvas>(true)?.rootCanvas;
        return FindAnyObjectByType<Canvas>();
    }

    // -------------------------------------------------------
    // 2. Sleek Left Vertical Banner Rail (Genshin-inspired Dark Fantasy)
    // -------------------------------------------------------

    private void BuildLeftBannerRail()
    {
        var canvas = ResolveMainCanvas();
        if (canvas == null) return;

        Transform listPanelTf = canvas.transform.Find("GachaListPanel");
        if (listPanelTf == null) return;

        var listRt = listPanelTf as RectTransform;
        if (listRt != null)
        {
            // Align vertically with Hero Showcase Card (156px from top, 216px from bottom -> height 708px)
            listRt.anchorMin = new Vector2(0f, 0f);
            listRt.anchorMax = new Vector2(0f, 1f);
            listRt.pivot = new Vector2(0f, 0.5f);
            listRt.offsetMin = new Vector2(RailLeftMargin, HeroBottomFromEdge);
            listRt.offsetMax = new Vector2(RailLeftMargin + RailWidth, -HeroTopFromEdge);
            listRt.localScale = Vector3.one;
        }

        // Keep root image transparent; style GachaScroll cleanly with bespoke smoked-mahogany pixel rail
        var listImg = listPanelTf.GetComponent<UnityEngine.UI.Image>();
        if (listImg != null) listImg.enabled = false;

        Transform scrollTf = listPanelTf.Find("GachaScroll");
        if (scrollTf is RectTransform scrollRt)
        {
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.pivot = new Vector2(0.5f, 0.5f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;
            scrollRt.localScale = Vector3.one;

            var scrollImg = scrollTf.GetComponent<UnityEngine.UI.Image>();
            if (scrollImg != null)
            {
                Sprite railSprite = Resources.Load<Sprite>(BannerRailSpritePath);
                if (railSprite != null)
                {
                    scrollImg.sprite = railSprite;
                    scrollImg.type = UnityEngine.UI.Image.Type.Sliced;
                    scrollImg.color = Color.white;
                }
                else
                {
                    scrollImg.sprite = null;
                    scrollImg.color = new Color32(0x16, 0x0F, 0x0C, 0xCC);
                }
            }

            Transform viewportTf = scrollTf.Find("Viewport");
            if (viewportTf is RectTransform vpRt)
            {
                vpRt.anchorMin = Vector2.zero;
                vpRt.anchorMax = Vector2.one;
                vpRt.pivot = new Vector2(0.5f, 0.5f);
                vpRt.offsetMin = new Vector2(14f, 16f);
                vpRt.offsetMax = new Vector2(-10f, -16f);
                vpRt.localScale = Vector3.one;
            }
        }

        // Tighten vertical list layout so 16:9 banner thumbnails sit crisply inside the slim rail
        if (_manager.unitListContainer != null)
        {
            var vlg = _manager.unitListContainer.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.padding = new RectOffset(4, 12, 6, 6);
                vlg.spacing = 14f;
                vlg.childAlignment = TextAnchor.UpperCenter;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;
            }
        }
    }

    // -------------------------------------------------------
    // 3. Framed Hero Banner Showcase Card (Preserves Animated Desk Perimeter)
    // -------------------------------------------------------

    private void BuildFramedHeroShowcase()
    {
        var canvas = ResolveMainCanvas();
        if (canvas == null || _manager.bannerPromotionalImage == null) return;

        Transform detailsParent = _manager.bannerPromotionalImage.transform.parent;
        if (detailsParent == null || detailsParent.Find("HeroShowcaseCard") != null) return;

        // Make GachaDetailsPanel match full canvas cleanly so anchored coordinates are 1:1 with 1920x1080
        if (detailsParent is RectTransform detailsRt)
        {
            detailsRt.anchorMin = Vector2.zero;
            detailsRt.anchorMax = Vector2.one;
            detailsRt.pivot = new Vector2(0.5f, 0.5f);
            detailsRt.offsetMin = Vector2.zero;
            detailsRt.offsetMax = Vector2.zero;
            detailsRt.localScale = Vector3.one;
        }

        // Create framed Hero Showcase Card at sibling 0 (behind PreviewPanel/Rates/History popups!)
        var heroObj = new GameObject("HeroShowcaseCard", typeof(RectTransform));
        heroObj.transform.SetParent(detailsParent, false);
        heroObj.transform.SetSiblingIndex(0);

        _heroCardRect = heroObj.GetComponent<RectTransform>();
        _heroCardRect.anchorMin = Vector2.zero;
        _heroCardRect.anchorMax = Vector2.one;
        _heroCardRect.pivot = new Vector2(0.5f, 0.5f);
        _heroCardRect.offsetMin = new Vector2(HeroLeftFromEdge, HeroBottomFromEdge);
        _heroCardRect.offsetMax = new Vector2(-HeroRightFromEdge, -HeroTopFromEdge);
        _heroCardRect.localScale = Vector3.one;

        // Soft drop shadow beneath the Hero Card so it floats tangibly over the animated wooden desk
        var shadowObj = new GameObject("HeroDropShadow", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        shadowObj.transform.SetParent(_heroCardRect, false);
        var shadowRt = shadowObj.GetComponent<RectTransform>();
        shadowRt.anchorMin = Vector2.zero;
        shadowRt.anchorMax = Vector2.one;
        shadowRt.offsetMin = new Vector2(-10f, -14f);
        shadowRt.offsetMax = new Vector2(12f, 8f);
        var shadowImg = shadowObj.GetComponent<UnityEngine.UI.Image>();
        shadowImg.color = new Color32(0x06, 0x04, 0x03, 0xAA);
        shadowImg.raycastTarget = false;

        // Clipped viewport inside the ornate brass frame (12px inset)
        var viewportObj = new GameObject("HeroArtViewport", typeof(RectTransform), typeof(UnityEngine.UI.RectMask2D));
        viewportObj.transform.SetParent(_heroCardRect, false);
        var vpRt = viewportObj.GetComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = new Vector2(12f, 12f);
        vpRt.offsetMax = new Vector2(-12f, -12f);
        vpRt.localScale = Vector3.one;

        // Reparent PromoImage into the clipped HeroArtViewport with 16:9 aspect-preserved EnvelopeParent!
        _manager.bannerPromotionalImage.transform.SetParent(viewportObj.transform, false);
        _manager.bannerPromotionalImage.transform.SetAsFirstSibling();
        var promoRt = _manager.bannerPromotionalImage.rectTransform;
        promoRt.anchorMin = Vector2.zero;
        promoRt.anchorMax = Vector2.one;
        promoRt.pivot = new Vector2(0.5f, 0.5f);
        promoRt.offsetMin = Vector2.zero;
        promoRt.offsetMax = Vector2.zero;
        promoRt.localScale = Vector3.one;
        _manager.bannerPromotionalImage.preserveAspect = false;
        _manager.bannerPromotionalImage.raycastTarget = false;

        var fitter = _manager.bannerPromotionalImage.GetComponent<UnityEngine.UI.AspectRatioFitter>();
        if (fitter == null)
            fitter = _manager.bannerPromotionalImage.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
        fitter.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = 16f / 9f;

        // Left-side editorial dark mahogany scrim (fades smoothly to 0% before center so right artwork shines!)
        var scrimObj = new GameObject("HeroLeftEditorialScrim", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        scrimObj.transform.SetParent(viewportObj.transform, false);
        var scrimRt = scrimObj.GetComponent<RectTransform>();
        scrimRt.anchorMin = new Vector2(0f, 0f);
        scrimRt.anchorMax = new Vector2(0.46f, 1f);
        scrimRt.offsetMin = Vector2.zero;
        scrimRt.offsetMax = Vector2.zero;
        var scrimImg = scrimObj.GetComponent<UnityEngine.UI.Image>();
        scrimImg.sprite = GetOrCreateLeftScrimSprite();
        scrimImg.color = new Color32(0x10, 0x0A, 0x07, 0xEA);
        scrimImg.raycastTarget = false;

        // --- Editorial Column Inside Left Third of Hero Card (Exact Genshin Reference Hierarchy) ---
        BuildHeroEditorialContent(viewportObj.transform);

        // Ornate Forged-Gold & Dark-Mahogany Pixel Frame on top of viewport edges (transparent center!)
        var frameObj = new GameObject("HeroShowcaseFrame", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        frameObj.transform.SetParent(_heroCardRect, false);
        frameObj.transform.SetAsLastSibling();
        var frameRt = frameObj.GetComponent<RectTransform>();
        frameRt.anchorMin = Vector2.zero;
        frameRt.anchorMax = Vector2.one;
        frameRt.offsetMin = new Vector2(-4f, -4f);
        frameRt.offsetMax = new Vector2(4f, 4f);
        var frameImg = frameObj.GetComponent<UnityEngine.UI.Image>();
        Sprite heroFrame = Resources.Load<Sprite>(HeroFrameSpritePath);
        if (heroFrame != null)
        {
            frameImg.sprite = heroFrame;
            frameImg.type = UnityEngine.UI.Image.Type.Sliced;
            frameImg.color = Color.white;
        }
        else
        {
            frameImg.color = Color.clear;
        }
        frameImg.raycastTarget = false;
    }

    private void BuildHeroEditorialContent(Transform parent)
    {
        const float leftPad = 36f;

        // 1. Top-Left Banner Category Ribbon ("PERMANENT SUMMON" / "LIMITED EVENT SUMMON")
        var ribObj = new GameObject("BannerCategoryRibbon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        ribObj.transform.SetParent(parent, false);
        var ribRt = ribObj.GetComponent<RectTransform>();
        ribRt.anchorMin = new Vector2(0f, 1f);
        ribRt.anchorMax = new Vector2(0f, 1f);
        ribRt.pivot = new Vector2(0f, 1f);
        ribRt.anchoredPosition = new Vector2(leftPad - 4f, -26f);
        ribRt.sizeDelta = new Vector2(286f, 40f);

        _categoryRibbonImage = ribObj.GetComponent<UnityEngine.UI.Image>();
        Sprite ribSprite = Resources.Load<Sprite>(CategoryRibbonSpritePath);
        if (ribSprite != null)
        {
            _categoryRibbonImage.sprite = ribSprite;
            _categoryRibbonImage.type = UnityEngine.UI.Image.Type.Sliced;
            _categoryRibbonImage.color = Color.white;
        }
        else
        {
            _categoryRibbonImage.color = new Color32(0x8E, 0x1E, 0x20, 0xF0);
        }
        _categoryRibbonImage.raycastTarget = false;

        var ribTxtObj = new GameObject("RibbonLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        ribTxtObj.transform.SetParent(ribObj.transform, false);
        var ribTxtRt = ribTxtObj.GetComponent<RectTransform>();
        ribTxtRt.anchorMin = Vector2.zero;
        ribTxtRt.anchorMax = Vector2.one;
        ribTxtRt.offsetMin = new Vector2(30f, 2f);
        ribTxtRt.offsetMax = new Vector2(-24f, -2f);
        _categoryRibbonText = ribTxtObj.GetComponent<TextMeshProUGUI>();
        _categoryRibbonText.font = TMP_Settings.defaultFontAsset;
        _categoryRibbonText.text = "PERMANENT SUMMON";
        _categoryRibbonText.fontSize = 15.5f;
        _categoryRibbonText.fontStyle = FontStyles.Bold;
        _categoryRibbonText.color = WarmCreamColor;
        _categoryRibbonText.alignment = TextAlignmentOptions.MidlineLeft;
        _categoryRibbonText.textWrappingMode = TextWrappingModes.NoWrap;
        _categoryRibbonText.raycastTarget = false;
        ApplyDarkOutline(_categoryRibbonText);

        // 2. Large Gilded Banner Title directly below Category Ribbon
        if (_manager.bannerTitleText != null)
        {
            _manager.bannerTitleText.transform.SetParent(parent, false);
            var trt = _manager.bannerTitleText.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(0f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.anchoredPosition = new Vector2(leftPad, -78f);
            trt.sizeDelta = new Vector2(510f, 102f);
            trt.localScale = Vector3.one;

            _manager.bannerTitleText.font = TMP_Settings.defaultFontAsset;
            _manager.bannerTitleText.fontSize = 42f;
            _manager.bannerTitleText.fontStyle = FontStyles.Bold;
            _manager.bannerTitleText.color = GoldBrightColor;
            _manager.bannerTitleText.alignment = TextAlignmentOptions.TopLeft;
            _manager.bannerTitleText.textWrappingMode = TextWrappingModes.Normal;
            _manager.bannerTitleText.overflowMode = TextOverflowModes.Ellipsis;
            _manager.bannerTitleText.raycastTarget = false;
            ApplyDarkOutline(_manager.bannerTitleText);
        }

        // 3. Highlighted Guarantee / Pity Callout Plaque (Genshin-style highlight bar with gold progress bar)
        var guarObj = new GameObject("PityCounterPlaque", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        guarObj.transform.SetParent(parent, false);
        var guarRt = guarObj.GetComponent<RectTransform>();
        guarRt.anchorMin = new Vector2(0f, 1f);
        guarRt.anchorMax = new Vector2(0f, 1f);
        guarRt.pivot = new Vector2(0f, 1f);
        guarRt.anchoredPosition = new Vector2(leftPad, -190f);
        guarRt.sizeDelta = new Vector2(452f, 70f);

        var guarBg = guarObj.GetComponent<UnityEngine.UI.Image>();
        Sprite guarSprite = Resources.Load<Sprite>(GuaranteeStripSpritePath);
        if (guarSprite != null)
        {
            guarBg.sprite = guarSprite;
            guarBg.type = UnityEngine.UI.Image.Type.Sliced;
            guarBg.color = Color.white;
        }
        else
        {
            guarBg.color = new Color32(0x46, 0x14, 0x16, 0xE8);
        }
        guarBg.raycastTarget = false;

        var pityTxtObj = new GameObject("PityText", typeof(RectTransform), typeof(TextMeshProUGUI));
        pityTxtObj.transform.SetParent(guarObj.transform, false);
        var pityTxtRt = pityTxtObj.GetComponent<RectTransform>();
        pityTxtRt.anchorMin = new Vector2(0f, 0.24f);
        pityTxtRt.anchorMax = new Vector2(1f, 1f);
        pityTxtRt.offsetMin = new Vector2(24f, 0f);
        pityTxtRt.offsetMax = new Vector2(-16f, -4f);

        _pityCounterText = pityTxtObj.GetComponent<TextMeshProUGUI>();
        _pityCounterText.font = TMP_Settings.defaultFontAsset;
        _pityCounterText.text = string.Empty; // filled when the banner arrives
        _pityCounterText.fontSize = 20f;
        _pityCounterText.fontStyle = FontStyles.Bold;
        _pityCounterText.color = WarmCreamColor;
        _pityCounterText.alignment = TextAlignmentOptions.MidlineLeft;
        _pityCounterText.textWrappingMode = TextWrappingModes.NoWrap;
        _pityCounterText.raycastTarget = false;
        ApplyDarkOutline(_pityCounterText);

        // Mini pixel progress track along bottom of the Guarantee Callout Plaque
        var trackObj = new GameObject("PityBarTrack", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        trackObj.transform.SetParent(guarObj.transform, false);
        var trackRt = trackObj.GetComponent<RectTransform>();
        trackRt.anchorMin = new Vector2(0f, 0f);
        trackRt.anchorMax = new Vector2(1f, 0f);
        trackRt.pivot = new Vector2(0f, 0f);
        trackRt.offsetMin = new Vector2(24f, 10f);
        trackRt.offsetMax = new Vector2(-20f, 17f);
        var trackImg = trackObj.GetComponent<UnityEngine.UI.Image>();
        trackImg.color = new Color32(0x18, 0x0C, 0x0B, 0xE0);
        trackImg.raycastTarget = false;

        var fillObj = new GameObject("PityBarFill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        fillObj.transform.SetParent(trackObj.transform, false);
        var fillRt = fillObj.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = new Vector2(0f, 1f);
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        _pityProgressFill = fillObj.GetComponent<UnityEngine.UI.Image>();
        _pityProgressFill.color = GoldRimColor;
        _pityProgressFill.raycastTarget = false;

        // 4. Banner Description neatly below the Guarantee Strip
        if (_manager.bannerDescText != null)
        {
            _manager.bannerDescText.transform.SetParent(parent, false);
            var drt = _manager.bannerDescText.rectTransform;
            drt.anchorMin = new Vector2(0f, 1f);
            drt.anchorMax = new Vector2(0f, 1f);
            drt.pivot = new Vector2(0f, 1f);
            drt.anchoredPosition = new Vector2(leftPad, -278f);
            drt.sizeDelta = new Vector2(452f, 230f);
            drt.localScale = Vector3.one;

            _manager.bannerDescText.font = TMP_Settings.defaultFontAsset;
            _manager.bannerDescText.fontSize = 20f;
            _manager.bannerDescText.color = ParchmentBodyColor;
            _manager.bannerDescText.alignment = TextAlignmentOptions.TopLeft;
            _manager.bannerDescText.textWrappingMode = TextWrappingModes.Normal;
            _manager.bannerDescText.raycastTarget = false;
            ApplyDarkOutline(_manager.bannerDescText);
        }

        // 5. Bottom-Left Timer / Duration Readout (Genshin-style bottom-left editorial footer)
        if (_manager.bannerExpireTimeText != null)
        {
            var timerBadge = new GameObject("BannerTimerFooter", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            timerBadge.transform.SetParent(parent, false);
            var tbRt = timerBadge.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 0f);
            tbRt.anchorMax = new Vector2(0f, 0f);
            tbRt.pivot = new Vector2(0f, 0f);
            tbRt.anchoredPosition = new Vector2(leftPad, 24f);
            tbRt.sizeDelta = new Vector2(360f, 40f);
            var tbImg = timerBadge.GetComponent<UnityEngine.UI.Image>();
            tbImg.color = new Color32(0x16, 0x0F, 0x0B, 0xB8);
            tbImg.raycastTarget = false;

            _manager.bannerExpireTimeText.transform.SetParent(timerBadge.transform, false);
            var trt = _manager.bannerExpireTimeText.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 2f);
            trt.offsetMax = new Vector2(-14f, -2f);
            trt.localScale = Vector3.one;

            _manager.bannerExpireTimeText.font = TMP_Settings.defaultFontAsset;
            _manager.bannerExpireTimeText.fontSize = 18f;
            _manager.bannerExpireTimeText.fontStyle = FontStyles.Bold;
            _manager.bannerExpireTimeText.color = AntiqueGoldColor;
            _manager.bannerExpireTimeText.alignment = TextAlignmentOptions.MidlineLeft;
            _manager.bannerExpireTimeText.textWrappingMode = TextWrappingModes.NoWrap;
            _manager.bannerExpireTimeText.raycastTarget = false;
            ApplyDarkOutline(_manager.bannerExpireTimeText);
        }
    }

    // -------------------------------------------------------
    // 4. Balanced Bottom Action Dock (Left Utility Row + Right Summon CTAs)
    // -------------------------------------------------------

    private void ArrangeBottomBar(UnityEngine.UI.Toggle skipToggle)
    {
        Canvas.ForceUpdateCanvases();
        const float bottomRowCenterY = 86f; // sits cleanly over the animated desk below Hero Card (216px)

        // Left utility cluster aligned with Hero Card left edge (x = 354px from left)
        PlaceFromLeft(FindPreviewButton(), HeroLeftFromEdge, bottomRowCenterY);
        PlaceFromLeft(_manager.viewHistoryButton, HeroLeftFromEdge + 220f, bottomRowCenterY);
        PlaceFromLeft(_manager.dropRatesButton, HeroLeftFromEdge + 424f, bottomRowCenterY);

        // Right Summon CTA cluster aligned with Hero Card right edge (64px from right)
        PlaceFromRight(_manager.roll10Button, HeroRightFromEdge, bottomRowCenterY);
        PlaceFromRight(_manager.roll1Button, HeroRightFromEdge + 258f, bottomRowCenterY);

        // Clean Skip toggle tucked neatly above Pull 10, still well below Hero Card bottom
        if (skipToggle == null) return;
        var rt = (RectTransform)skipToggle.transform;
        rt.localScale = Vector3.one;
        rt.sizeDelta = new Vector2(190f, 38f);
        PlaceFromRight(skipToggle, HeroRightFromEdge + 12f, bottomRowCenterY + 76f);

        if (skipToggle.targetGraphic != null)
        {
            var box = skipToggle.targetGraphic.rectTransform;
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            box.sizeDelta = new Vector2(34f, 36f);
        }
        var label = skipToggle.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(44f, 0f);
            label.rectTransform.offsetMax = Vector2.zero;
            label.enableAutoSizing = false;
            label.fontSize = 20f;
            label.color = WarmCreamColor;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            ApplyDarkOutline(label);
        }
    }

    private void PlaceFromLeft(UnityEngine.UI.Selectable item, float fromLeft, float centreYFromBottom)
    {
        if (item == null) return;
        var canvas = (RectTransform)item.GetComponentInParent<Canvas>(true).rootCanvas.transform;
        var rt = (RectTransform)item.transform;
        rt.pivot = new Vector2(0.5f, 0.5f);
        float targetX = canvas.rect.xMin + fromLeft + rt.rect.width * 0.5f;
        float targetY = canvas.rect.yMin + centreYFromBottom;
        rt.position = canvas.TransformPoint(targetX, targetY, 0f);
    }

    private void PlaceFromRight(UnityEngine.UI.Selectable item, float fromRight, float centreYFromBottom)
    {
        if (item == null) return;
        var canvas = (RectTransform)item.GetComponentInParent<Canvas>(true).rootCanvas.transform;
        var rt = (RectTransform)item.transform;
        rt.pivot = new Vector2(0.5f, 0.5f);
        float targetX = canvas.rect.xMax - fromRight - rt.rect.width * 0.5f;
        float targetY = canvas.rect.yMin + centreYFromBottom;
        rt.position = canvas.TransformPoint(targetX, targetY, 0f);
    }

    // -------------------------------------------------------
    // 5. Left Banner Rail Selection Highlight (Bespoke Gold Bezel + Chevron)
    // -------------------------------------------------------

    public static void MarkSelectedBanner(Transform list, int selected)
    {
        if (list == null) return;

        if (_cachedTabActiveFrame == null)
            _cachedTabActiveFrame = Resources.Load<Sprite>(TabActiveFrameSpritePath);
        if (_cachedTabIdleFrame == null)
            _cachedTabIdleFrame = Resources.Load<Sprite>(TabIdleFrameSpritePath);

        foreach (Transform item in list)
        {
            var view = item.GetComponent<GachaBannerButton>();
            if (view == null || view.bannerImage == null) continue;

            bool on = item.name == $"BannerItem_{selected}";

            // Guarantee crisp 16:9 thumbnail height inside slim vertical rail
            var le = item.GetComponent<UnityEngine.UI.LayoutElement>();
            if (le == null) le = item.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.minHeight = 126f;
            le.preferredHeight = 126f;

            // Keep root Graphic invisible (raycast only) so only the clean bespoke pixel bezel renders
            if (item.TryGetComponent(out UnityEngine.UI.Image rootImg) && rootImg != view.bannerImage)
            {
                rootImg.sprite = null;
                rootImg.color = new Color(0f, 0f, 0f, 0f);
                rootImg.enabled = true;
            }

            // Thumbnail image cleanly inset inside the pixel bezel (leave 12px on right for gold chevron!)
            var artRt = view.bannerImage.rectTransform;
            artRt.anchorMin = Vector2.zero;
            artRt.anchorMax = Vector2.one;
            artRt.offsetMin = new Vector2(on ? 8f : 6f, 6f);
            artRt.offsetMax = new Vector2(on ? -16f : -14f, -6f);
            view.bannerImage.color = on ? Color.white : new Color(0.54f, 0.52f, 0.50f, 1f);
            view.bannerImage.preserveAspect = false;

            // Dedicated pixel-art bezel overlay on top of the banner thumbnail
            Transform bezelTf = item.Find("TabPixelBezel");
            UnityEngine.UI.Image bezelImg;
            if (bezelTf == null)
            {
                var bezelObj = new GameObject("TabPixelBezel", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                bezelObj.transform.SetParent(item, false);
                bezelObj.transform.SetAsLastSibling();
                bezelImg = bezelObj.GetComponent<UnityEngine.UI.Image>();
                bezelImg.raycastTarget = false;
                bezelTf = bezelObj.transform;
            }
            else
            {
                bezelImg = bezelTf.GetComponent<UnityEngine.UI.Image>();
            }

            if (bezelTf is RectTransform bezelRt)
            {
                bezelRt.anchorMin = Vector2.zero;
                bezelRt.anchorMax = Vector2.one;
                bezelRt.offsetMin = new Vector2(on ? 2f : 2f, 0f);
                bezelRt.offsetMax = new Vector2(on ? 0f : -10f, 0f);
            }

            if (bezelImg != null)
            {
                Sprite targetFrame = on ? _cachedTabActiveFrame : _cachedTabIdleFrame;
                if (targetFrame != null)
                {
                    bezelImg.sprite = targetFrame;
                    bezelImg.type = UnityEngine.UI.Image.Type.Sliced;
                    bezelImg.color = Color.white;
                    bezelImg.enabled = true;
                }
                else
                {
                    bezelImg.enabled = false;
                }
            }
        }
    }

    // -------------------------------------------------------
    // 6. Live Banner Data Refresh
    // -------------------------------------------------------

    public void RefreshBannerOverlay(GachaBannerDto banner, Sprite gemSprite)
    {
        if (banner == null) return;

        int singlePrice = 160;
        int tenPrice = 1500;
        if (banner.pullOptions != null)
        {
            foreach (var opt in banner.pullOptions)
            {
                if (opt == null) continue;
                if (string.Equals(opt.pullType, "Single", StringComparison.OrdinalIgnoreCase) && opt.price > 0)
                    singlePrice = opt.price;
                else if (string.Equals(opt.pullType, "Ten", StringComparison.OrdinalIgnoreCase) && opt.price > 0)
                    tenPrice = opt.price;
            }
        }

        if (_roll1PriceText != null) _roll1PriceText.text = singlePrice.ToString();
        if (_roll10PriceText != null) _roll10PriceText.text = tenPrice.ToString();
        if (_roll1GemIcon != null && gemSprite != null) _roll1GemIcon.sprite = gemSprite;
        if (_roll10GemIcon != null && gemSprite != null) _roll10GemIcon.sprite = gemSprite;

        bool isLimited = !string.IsNullOrEmpty(banner.expiryDate);
        if (_categoryRibbonText != null)
            _categoryRibbonText.text = isLimited ? "LIMITED EVENT SUMMON" : "PERMANENT SUMMON";
        if (_categoryRibbonImage != null)
            _categoryRibbonImage.color = isLimited ? LimitedRibbonTint : PermanentRibbonTint;

        if (_pityCounterText != null)
        {
            _pityCounterText.text = PityLabel(banner);
        }
        if (_pityProgressFill != null)
        {
            float ratio = banner.pityThreshold > 0
                ? Mathf.Clamp01((float)banner.pullsSinceRare / banner.pityThreshold)
                : 0f;
            var fillRt = _pityProgressFill.rectTransform;
            fillRt.anchorMax = new Vector2(ratio, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
        }
    }

    public static string PityLabel(GachaBannerDto banner) => banner.pityThreshold <= 0
        ? "No Guarantee"
        : $"Guaranteed {(banner.guaranteedFeatured ? "Rate-up Unit" : "Unit")}: <color=#FFD966>{banner.pullsSinceRare} / {banner.pityThreshold}</color>";

    public static string FormatCompactBannerTimer(GachaBannerDto banner)
    {
        if (banner == null || string.IsNullOrEmpty(banner.expiryDate))
            return "Permanent Banner";

        if (!DateTime.TryParse(
                banner.expiryDate,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind,
                out DateTime end))
            return "Permanent Banner";

        TimeSpan remain = end.ToUniversalTime() - DateTime.UtcNow;
        if (remain.TotalHours < 1)
            return "Time Remaining: < 1h";

        int days = (int)remain.TotalDays;
        int hours = remain.Hours;
        return days > 0 ? $"Time Remaining: {days}d {hours}h" : $"Time Remaining: {hours}h";
    }

    // -------------------------------------------------------
    // 7. Button & Popup Styling Helpers
    // -------------------------------------------------------

    private static void InkTexts(GameObject popup)
    {
        if (popup == null) return;
        foreach (var text in popup.GetComponentsInChildren<TMP_Text>(true))
            if (text.color == Color.white && text.GetComponentInParent<UnityEngine.UI.Button>(true) == null)
                text.color = InkColor;
    }

    private void PolishBackButton()
    {
        var canvas = ResolveMainCanvas();
        if (canvas == null) return;
        var backTf = canvas.transform.Find("BackToMenuButton");
        if (backTf == null) return;

        var buttons = backTf.GetComponents<UnityEngine.UI.Button>();
        for (int i = 1; i < buttons.Length; i++) Destroy(buttons[i]);
        UIBuild.BackButton((RectTransform)backTf, "Gacha");
    }

    private void PolishBottomBannerButtons(Sprite gemSprite)
    {
        if (_manager.roll1Button != null)
        {
            StylePullCtaButton(
                _manager.roll1Button, "PULL 1", "160",
                SilverBtnBg, SilverRimColor, gemSprite,
                addSaveRibbon: false,
                out _roll1GemIcon, out _roll1PriceText);
        }

        if (_manager.roll10Button != null)
        {
            StylePullCtaButton(
                _manager.roll10Button, "PULL 10", "1500",
                GoldBtnBg, GoldRimColor, gemSprite,
                addSaveRibbon: true,
                out _roll10GemIcon, out _roll10PriceText);
        }

        StyleUtilityButton(_manager.viewHistoryButton, "History", WoodBtnBg, BronzeRimColor);
        StyleUtilityButton(_manager.dropRatesButton,   "Rates",   WoodBtnBg, BronzeRimColor);

        var prevBtn = FindPreviewButton();
        if (prevBtn != null)
        {
            StyleUtilityButton(prevBtn, "Inspect Unit", InspectBtnBg, GoldRimColor);
            prevBtn.interactable = true;
            var rt = prevBtn.GetComponent<RectTransform>();
            if (rt != null)
                rt.sizeDelta = new Vector2(204f, 62f);
        }
    }

    private UnityEngine.UI.Button FindPreviewButton()
    {
        var all = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include);
        foreach (var b in all)
            if (b != null && b.name == "PreviewButton") return b;
        return null;
    }

    private void StylePullCtaButton(
        UnityEngine.UI.Button btn, string title, string priceStr,
        Color32 bgColor, Color32 rimColor, Sprite gemSprite,
        bool addSaveRibbon,
        out UnityEngine.UI.Image gemImg, out TextMeshProUGUI priceTmp)
    {
        gemImg = null;
        priceTmp = null;

        var dupBtns = btn.GetComponents<UnityEngine.UI.Button>();
        for (int i = 1; i < dupBtns.Length; i++) Destroy(dupBtns[i]);

        var rt = btn.GetComponent<RectTransform>();
        if (rt != null)
            rt.sizeDelta = new Vector2(238f, 92f);

        var bg = btn.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bool applied = addSaveRibbon
                ? PactkeeperUISpriteKit.ApplyGoldButton(bg, 1.8f)
                : PactkeeperUISpriteKit.ApplySilverButton(bg, 1.8f);
            if (!applied)
            {
                bg.sprite = null;
                bg.color = bgColor;
                var border = btn.GetOrAddComponent<UnityEngine.UI.Outline>();
                border.effectColor = rimColor;
                border.effectDistance = new Vector2(3f, -3f);
            }
        }

        for (int i = 0; i < btn.transform.childCount; i++)
            btn.transform.GetChild(i).gameObject.SetActive(false);

        var tObj = new GameObject("PullTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
        tObj.transform.SetParent(btn.transform, false);
        var trt = tObj.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0f, 0.46f); trt.anchorMax = new Vector2(1f, 1f);
        trt.offsetMin = new Vector2(8f, 0f); trt.offsetMax = new Vector2(-8f, -6f);
        var tTmp = tObj.GetComponent<TextMeshProUGUI>();
        tTmp.font = TMP_Settings.defaultFontAsset;
        tTmp.text = title;
        tTmp.fontSize = 26f;
        tTmp.fontStyle = FontStyles.Bold;
        tTmp.color = WarmCreamColor;
        tTmp.alignment = TextAlignmentOptions.Center;
        tTmp.raycastTarget = false;
        ApplyDarkOutline(tTmp);

        var priceRow = new GameObject("PriceRow", typeof(RectTransform), typeof(UnityEngine.UI.HorizontalLayoutGroup));
        priceRow.transform.SetParent(btn.transform, false);
        var prt = priceRow.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0f, 0f); prt.anchorMax = new Vector2(1f, 0.48f);
        prt.offsetMin = new Vector2(10f, 6f); prt.offsetMax = new Vector2(-10f, 0f);
        var phlg = priceRow.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        phlg.spacing = 6f;
        phlg.childAlignment = TextAnchor.MiddleCenter;
        phlg.childControlWidth = false; phlg.childControlHeight = false;
        phlg.childForceExpandWidth = false;

        var gIconObj = new GameObject("GemIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        gIconObj.transform.SetParent(priceRow.transform, false);
        gIconObj.GetComponent<RectTransform>().sizeDelta = new Vector2(26f, 26f);
        gemImg = gIconObj.GetComponent<UnityEngine.UI.Image>();
        gemImg.sprite = gemSprite;
        gemImg.preserveAspect = true;
        gemImg.enabled = gemSprite != null;
        gemImg.raycastTarget = false;

        var pObj = new GameObject("PriceText", typeof(RectTransform), typeof(TextMeshProUGUI));
        pObj.transform.SetParent(priceRow.transform, false);
        pObj.GetComponent<RectTransform>().sizeDelta = new Vector2(78f, 30f);
        pObj.AddComponent<UnityEngine.UI.ContentSizeFitter>().horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
        priceTmp = pObj.GetComponent<TextMeshProUGUI>();
        priceTmp.font = TMP_Settings.defaultFontAsset;
        priceTmp.text = priceStr;
        priceTmp.fontSize = 22f;
        priceTmp.fontStyle = FontStyles.Bold;
        priceTmp.color = GoldBrightColor;
        priceTmp.alignment = TextAlignmentOptions.MidlineLeft;
        priceTmp.raycastTarget = false;
        ApplyDarkOutline(priceTmp);

        if (addSaveRibbon)
        {
            var ribPrefab = Resources.Load<GachaBadgeView>(GachaBadgeView.RibbonBadgePrefabPath);
            if (ribPrefab != null)
            {
                var ribView = Instantiate(ribPrefab, btn.transform);
                ribView.name = "SaveRibbon";
                var rRt = ribView.GetComponent<RectTransform>();
                if (rRt != null)
                {
                    rRt.anchorMin = new Vector2(1f, 1f);
                    rRt.anchorMax = new Vector2(1f, 1f);
                    rRt.pivot = new Vector2(1f, 1f);
                    rRt.anchoredPosition = new Vector2(8f, 10f);
                    rRt.sizeDelta = new Vector2(98f, 26f);
                    rRt.localScale = Vector3.one;
                }
                ribView.SetText("SAVE 100");
            }
            else
            {
                var rib = new GameObject("SaveRibbon", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Outline));
                rib.transform.SetParent(btn.transform, false);
                var rRt = rib.GetComponent<RectTransform>();
                rRt.anchorMin = new Vector2(1f, 1f); rRt.anchorMax = new Vector2(1f, 1f); rRt.pivot = new Vector2(1f, 1f);
                rRt.anchoredPosition = new Vector2(8f, 10f);
                rRt.sizeDelta = new Vector2(96f, 24f);
                var rBg = rib.GetComponent<UnityEngine.UI.Image>();
                rBg.color = new Color32(0xB8, 0x24, 0x24, 0xFA);
                rBg.raycastTarget = false;
                var rOut = rib.GetComponent<UnityEngine.UI.Outline>();
                rOut.effectColor = GoldBrightColor;
                rOut.effectDistance = new Vector2(1.5f, -1.5f);

                var rLbl = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                rLbl.transform.SetParent(rib.transform, false);
                var rlRt = rLbl.GetComponent<RectTransform>();
                rlRt.anchorMin = Vector2.zero; rlRt.anchorMax = Vector2.one;
                rlRt.offsetMin = Vector2.zero; rlRt.offsetMax = Vector2.zero;
                var rTmp = rLbl.GetComponent<TextMeshProUGUI>();
                rTmp.font = TMP_Settings.defaultFontAsset;
                rTmp.text = "SAVE 100";
                rTmp.fontSize = 13f;
                rTmp.fontStyle = FontStyles.Bold;
                rTmp.color = GoldBrightColor;
                rTmp.alignment = TextAlignmentOptions.Center;
                rTmp.raycastTarget = false;
            }
        }
    }

    private void StyleUtilityButton(UnityEngine.UI.Button btn, string label, Color32 bgColor, Color32 rimColor)
    {
        if (btn == null) return;
        var dupBtns = btn.GetComponents<UnityEngine.UI.Button>();
        for (int i = 1; i < dupBtns.Length; i++) Destroy(dupBtns[i]);

        var rt = btn.GetComponent<RectTransform>();
        if (rt != null)
            rt.sizeDelta = new Vector2(188f, 60f);

        var bg = btn.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bool isGoldBtn = rimColor.Equals(GoldRimColor);
            bool applied = isGoldBtn
                ? PactkeeperUISpriteKit.ApplyGoldButton(bg, 2.0f)
                : PactkeeperUISpriteKit.ApplyWoodButton(bg, 2.0f);
            if (!applied)
            {
                bg.sprite = null;
                bg.color = bgColor;
                var border = btn.GetOrAddComponent<UnityEngine.UI.Outline>();
                border.effectColor = rimColor;
                border.effectDistance = new Vector2(2f, -2f);
            }
        }

        var tmp = btn.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
        {
            tmp.font = TMP_Settings.defaultFontAsset;
            tmp.text = label;
            tmp.fontSize = 21f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = WarmCreamColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            ApplyDarkOutline(tmp);
        }
    }

    private void ApplyDarkOutline(TMP_Text tmp)
    {
        if (tmp == null) return;

        if (TMP_Settings.defaultFontAsset != null && tmp.font != TMP_Settings.defaultFontAsset)
            tmp.font = TMP_Settings.defaultFontAsset;

        if (_outlinedTextMat == null && tmp.font != null && tmp.font.material != null)
        {
            _outlinedTextMat = new Material(tmp.font.material);
            _outlinedTextMat.EnableKeyword("OUTLINE_ON");
            if (_outlinedTextMat.HasProperty(ShaderUtilities.ID_OutlineWidth))
                _outlinedTextMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.22f);
            if (_outlinedTextMat.HasProperty(ShaderUtilities.ID_OutlineColor))
                _outlinedTextMat.SetColor(ShaderUtilities.ID_OutlineColor, DarkOutlineColor);
        }

        if (_outlinedTextMat != null && tmp.font != null && tmp.font.material != null &&
            _outlinedTextMat.mainTexture == tmp.font.material.mainTexture)
        {
            tmp.fontMaterial = _outlinedTextMat;
        }
    }

    /// <summary>
    /// Smooth horizontal left-to-right fade scrim so the Hero Card's left editorial
    /// column stays razor-readable while the right featured artwork remains vibrant.
    /// </summary>
    private static Sprite GetOrCreateLeftScrimSprite()
    {
        if (_horizontalScrimSprite != null) return _horizontalScrimSprite;
        const int w = 64;
        var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color32[w];
        for (int x = 0; x < w; x++)
        {
            float t = x / (float)(w - 1);
            // Solid/rich on left 52%, then smooth ease-out fade to 0 on right edge
            float alpha = t < 0.52f ? 1f : Mathf.Pow(1f - (t - 0.52f) / 0.48f, 1.65f);
            px[x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        _horizontalScrimSprite = Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(0.5f, 0.5f), 32f);
        return _horizontalScrimSprite;
    }
}
