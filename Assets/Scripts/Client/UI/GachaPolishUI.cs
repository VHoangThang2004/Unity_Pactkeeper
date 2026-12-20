using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Client-side visual & UX polish controller for 9_Gacha:
///   - Restyles the 5 bottom buttons (Pull 1 silver-rimmed, Pull 10 gold-rimmed + "SAVE 100" ribbon,
///     compact wood/bronze History & Rates, gilded Inspect Unit button) in-place so C0_S4 tutorial targets stay intact
///   - Soft dark gradient vignette behind featured banner description text
///   - Top-corner dark ribbon timer + Pity Counter pill ("Guaranteed Featured: X / 50")
///   - Pull Results Overlay overhaul: dimmed #0B0908@82% backdrop, rarity frames & rotating gold light rays,
///     staggered reveal (0.07s, unscaledDeltaTime) with click-anywhere fast-forward, NEW! corner badge,
///     HoverTooltipUI on every card, and styled Confirm + Pull 10 Again buttons (hidden during C0_S4 tutorial)
/// </summary>
public class GachaPolishUI : MonoBehaviour
{
    private static readonly Color32 WarmCreamColor      = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
    private static readonly Color32 DarkOutlineColor    = new Color32(0x18, 0x11, 0x0C, 0xFF);
    private static readonly Color32 SilverRimColor      = new Color32(0xC8, 0xD4, 0xE3, 0xFF);
    private static readonly Color32 SilverBtnBg         = new Color32(0x23, 0x28, 0x34, 0xFA);
    private static readonly Color32 GoldRimColor        = new Color32(0xFF, 0xD9, 0x66, 0xFF);
    private static readonly Color32 GoldBrightColor     = new Color32(0xFF, 0xD9, 0x66, 0xFF);
    private static readonly Color32 GoldBtnBg           = new Color32(0x8C, 0x5D, 0x14, 0xFA);
    private static readonly Color32 WoodBtnBg           = new Color32(0x27, 0x1C, 0x14, 0xF5);
    private static readonly Color32 BronzeRimColor      = new Color32(0x9E, 0x7B, 0x48, 0xFF);
    private static readonly Color32 InspectBtnBg        = new Color32(0x3B, 0x28, 0x14, 0xFA);

    // Rarity frame/glow colors
    public static readonly Color32 RarityCommonColor    = new Color32(0x9E, 0x9E, 0x9E, 0xFF); // Bronze/Grey
    public static readonly Color32 RarityRareColor      = new Color32(0x3B, 0x9E, 0xFF, 0xFF); // Sapphire Blue
    public static readonly Color32 RarityEpicColor      = new Color32(0xA8, 0x55, 0xF7, 0xFF); // Arcane Purple
    public static readonly Color32 RarityLegendaryColor = new Color32(0xFF, 0xD7, 0x00, 0xFF); // Radiant Gold

    private static Sprite _sunburstSprite;
    private static Sprite _vignetteSprite;

    private GachaManager _manager;
    private bool _built;
    private Material _outlinedTextMat;

    // Banner widgets
    private TextMeshProUGUI _pityCounterText;
    private Image _roll10GlowPulse;
    private Image _roll1GemIcon;
    private Image _roll10GemIcon;
    private TextMeshProUGUI _roll1PriceText;
    private TextMeshProUGUI _roll10PriceText;

    // Results overlay widgets
    private GameObject _resultsFastForwardBtnObj;
    private Button _pull10AgainButton;
    private Coroutine _staggerRoutine;
    private bool _fastForwardRequested;
    private readonly List<RectTransform> _rotatingRays = new();

    void OnDestroy()
    {
        if (_outlinedTextMat != null)
        {
            Destroy(_outlinedTextMat);
            _outlinedTextMat = null;
        }
    }

    void Update()
    {
        // Subtle glow pulse on Pull 10 CTA
        if (_roll10GlowPulse != null && _roll10GlowPulse.gameObject.activeInHierarchy)
        {
            float a = 0.25f + 0.16f * Mathf.Sin(Time.unscaledTime * 2.8f);
            Color c = _roll10GlowPulse.color;
            c.a = a;
            _roll10GlowPulse.color = c;
        }

        // Rotate radiant gold light rays behind Legendary / Unit result cards
        for (int i = _rotatingRays.Count - 1; i >= 0; i--)
        {
            var rt = _rotatingRays[i];
            if (rt == null)
            {
                _rotatingRays.RemoveAt(i);
                continue;
            }
            if (rt.gameObject.activeInHierarchy)
                rt.Rotate(0f, 0f, -24f * Time.unscaledDeltaTime);
        }
    }

    public void Initialize(GachaManager manager, Sprite gemSprite)
    {
        if (_built || manager == null) return;
        _built = true;
        _manager = manager;

        PolishBackButton();
        AddBannerDescriptionVignette();
        PolishBannerTimerAndPityPill();
        PolishBottomBannerButtons(gemSprite);
        PolishResultsOverlayChrome();
    }

    public void RefreshBannerOverlay(GachaBannerDto banner, int pityCount, Sprite gemSprite)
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

        int threshold = banner.pityThreshold > 0 ? banner.pityThreshold : 50;
        if (_pityCounterText != null)
            _pityCounterText.text = $"Guaranteed Featured: <color=#FFD966>{pityCount} / {threshold}</color>";
    }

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
            return "Ends in: < 1h";

        int days = (int)remain.TotalDays;
        int hours = remain.Hours;
        return days > 0 ? $"Ends in: {days}d {hours}h" : $"Ends in: {hours}h";
    }

    // -------------------------------------------------------
    // Pull Results: Rarity Frames, Rotating Rays, NEW!, Tooltips, Stagger Reveal
    // -------------------------------------------------------

    public void DecorateAndRevealResults(
        List<GameObject> spawnedCards,
        GachaPullResultItemDto[] results,
        Func<GachaPullResultItemDto, TooltipData> tooltipFactory,
        bool allowPull10Again)
    {
        _rotatingRays.Clear();
        _fastForwardRequested = false;

        if (_manager != null && _manager.resultsPanel != null)
        {
            // Ensure full-screen dark backdrop covers the banner chrome cleanly on top of GachaDetailsPanel
            _manager.resultsPanel.transform.SetAsLastSibling();
        }

        bool showPull10Again = false;
        if (_pull10AgainButton != null)
        {
            bool hideForTutorial = TutorialContext.IsActive ||
                                   PlayerSession.OnboardingStage == "NeedGacha" ||
                                   PlayerSession.OnboardingStage == "NeedUnitConfig";
            showPull10Again = allowPull10Again && !hideForTutorial;
            _pull10AgainButton.gameObject.SetActive(showPull10Again);
        }

        // Center Confirm button cleanly at x=0 when Pull 10 Again is hidden (e.g. Roll 1 or Tutorial)
        if (_manager != null && _manager.resultsCloseButton != null)
        {
            var crt = _manager.resultsCloseButton.GetComponent<RectTransform>();
            if (crt != null)
                crt.anchoredPosition = new Vector2(showPull10Again ? -130f : 0f, crt.anchoredPosition.y);
        }

        var animItems = new List<(RectTransform rt, CanvasGroup cg, bool isLegendary)>(spawnedCards.Count);

        for (int i = 0; i < spawnedCards.Count && i < results.Length; i++)
        {
            GameObject cardGo = spawnedCards[i];
            var result = results[i];
            if (cardGo == null || result == null) continue;

            int rarityLevel = ResolveRarityLevel(result); // 0=Common, 1=Rare, 2=Epic, 3=Legendary/Unit
            Color32 rarityColor = rarityLevel switch
            {
                3 => RarityLegendaryColor,
                2 => RarityEpicColor,
                1 => RarityRareColor,
                _ => RarityCommonColor
            };

            // Clean up any flat rectangular Outline on ornate pixel-art cards (frames already express rarity cleanly)
            var existingOutline = cardGo.GetComponent<Outline>();
            if (existingOutline != null)
                existingOutline.enabled = false;

            // Back-Glow (rotating radiant gold light rays behind Legendary / Unit pulls)
            if (rarityLevel >= 2)
            {
                var glowObj = new GameObject("RarityBackGlow", typeof(RectTransform), typeof(Image));
                glowObj.transform.SetParent(cardGo.transform, false);
                glowObj.transform.SetAsFirstSibling();
                var glowRt = glowObj.GetComponent<RectTransform>();
                glowRt.anchorMin = new Vector2(0.5f, 0.5f);
                glowRt.anchorMax = new Vector2(0.5f, 0.5f);
                glowRt.sizeDelta = rarityLevel >= 3 ? new Vector2(310f, 310f) : new Vector2(240f, 240f);

                var glowImg = glowObj.GetComponent<Image>();
                glowImg.sprite = GetOrCreateSunburstSprite();
                glowImg.color = new Color(rarityColor.r / 255f, rarityColor.g / 255f, rarityColor.b / 255f, rarityLevel >= 3 ? 0.62f : 0.28f);
                glowImg.raycastTarget = false;
                if (rarityLevel >= 3)
                    _rotatingRays.Add(glowRt);
            }

            // Only attach fallback pixel rarity frame & NEW! badge if card is NOT using UnitGachaPrefab
            // (UnitGachaPrefab already carries bespoke framed art + diagonal Tag_New ribbon)
            bool hasNativeBadge = cardGo.GetComponent<UnitGachaPrefab>() != null;
            if (!hasNativeBadge && cardGo.transform.Find("PixelRarityFrame") == null)
            {
                var rFrameObj = new GameObject("PixelRarityFrame", typeof(RectTransform), typeof(Image));
                rFrameObj.transform.SetParent(cardGo.transform, false);
                rFrameObj.transform.SetAsLastSibling();
                var rfRt = rFrameObj.GetComponent<RectTransform>();
                rfRt.anchorMin = Vector2.zero;
                rfRt.anchorMax = Vector2.one;
                rfRt.offsetMin = new Vector2(-4f, -4f);
                rfRt.offsetMax = new Vector2(4f, 4f);
                var rfImg = rFrameObj.GetComponent<Image>();
                rfImg.raycastTarget = false;
                if (!PactkeeperUISpriteKit.ApplyRarityFrame(rfImg, rarityLevel, 0.45f))
                    Destroy(rFrameObj);
            }

            bool isNonGem = result.reward != null && !string.Equals(result.reward.type, "Gems", StringComparison.OrdinalIgnoreCase);
            if (!hasNativeBadge && isNonGem && !result.isDuplicate)
                AttachNewCornerBadge(cardGo.transform);

            // Hover tooltip showing stats immediately
            var capturedResult = result;
            if (tooltipFactory != null)
            {
                UIHoverTooltipTrigger.Attach(
                    cardGo,
                    () => tooltipFactory(capturedResult),
                    delay: 0.10f);
            }

            // Prepare for staggered reveal
            var cg = cardGo.GetOrAddComponent<CanvasGroup>();
            cg.alpha = 0f;
            var rt = cardGo.GetComponent<RectTransform>();
            if (rt != null) rt.localScale = Vector3.one * 0.7f;
            animItems.Add((rt, cg, rarityLevel >= 3));
        }

        if (_staggerRoutine != null)
            StopCoroutine(_staggerRoutine);
        _staggerRoutine = StartCoroutine(StaggerRevealRoutine(animItems));
    }

    private IEnumerator StaggerRevealRoutine(List<(RectTransform rt, CanvasGroup cg, bool isLegendary)> items)
    {
        if (_resultsFastForwardBtnObj != null)
            _resultsFastForwardBtnObj.SetActive(items.Count > 1);

        const float interval = 0.07f;
        for (int i = 0; i < items.Count; i++)
        {
            if (_fastForwardRequested)
                break;

            var item = items[i];
            if (item.rt != null && item.cg != null)
                StartCoroutine(PopCardRoutine(item.rt, item.cg));

            if (AudioManager.Instance != null)
            {
                if (item.isLegendary)
                    AudioManager.Instance.PlayUI(UISfxType.RewardClaim, 0.85f);
                else
                    AudioManager.Instance.PlayUI(UISfxType.Click, 0.45f);
            }

            float wait = 0f;
            while (wait < interval && !_fastForwardRequested)
            {
                wait += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        // If user clicked anywhere to fast-forward, snap all remaining cards cleanly
        if (_fastForwardRequested)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].cg != null) items[i].cg.alpha = 1f;
                if (items[i].rt != null) items[i].rt.localScale = Vector3.one;
            }
        }

        if (_resultsFastForwardBtnObj != null)
            _resultsFastForwardBtnObj.SetActive(false);

        _staggerRoutine = null;
    }

    private IEnumerator PopCardRoutine(RectTransform rt, CanvasGroup cg)
    {
        const float growDur = 0.11f;
        const float settleDur = 0.08f;

        float t = 0f;
        while (t < growDur && !_fastForwardRequested)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / growDur);
            if (cg != null) cg.alpha = p;
            if (rt != null) rt.localScale = Vector3.one * Mathf.Lerp(0.70f, 1.06f, p);
            yield return null;
        }

        t = 0f;
        while (t < settleDur && !_fastForwardRequested)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / settleDur);
            if (cg != null) cg.alpha = 1f;
            if (rt != null) rt.localScale = Vector3.one * Mathf.Lerp(1.06f, 1.0f, p);
            yield return null;
        }

        if (cg != null) cg.alpha = 1f;
        if (rt != null) rt.localScale = Vector3.one;
    }

    private static int ResolveRarityLevel(GachaPullResultItemDto result)
    {
        if (result?.reward == null) return 0;
        if (string.Equals(result.reward.type, "Unit", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(result.reward.type, "Class", StringComparison.OrdinalIgnoreCase))
            return 3; // Radiant Gold Legendary
        if (string.Equals(result.reward.type, "Weapon", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(result.reward.type, "Trinket", StringComparison.OrdinalIgnoreCase))
            return result.reward.definitionId >= 7 ? 2 : 1; // Tier 2 Epic Purple vs Tier 1 Sapphire Blue
        return 0; // Common Gems Bronze/Grey
    }

    private static void AttachNewCornerBadge(Transform cardTransform)
    {
        if (cardTransform.Find("GachaNewCornerBadge") != null) return;

        var prefab = Resources.Load<GachaBadgeView>(GachaBadgeView.RibbonBadgePrefabPath);
        if (prefab != null)
        {
            var badge = Instantiate(prefab, cardTransform);
            badge.name = "GachaNewCornerBadge";
            badge.transform.SetAsLastSibling();
            var brt = badge.GetComponent<RectTransform>();
            if (brt != null)
            {
                brt.anchorMin = new Vector2(1f, 1f);
                brt.anchorMax = new Vector2(1f, 1f);
                brt.pivot     = new Vector2(1f, 1f);
                brt.anchoredPosition = new Vector2(4f, 4f);
                brt.sizeDelta = new Vector2(64f, 24f);
                brt.localScale = Vector3.one;
            }
            badge.SetText("NEW!");
            return;
        }

        var obj = new GameObject("GachaNewCornerBadge", typeof(RectTransform), typeof(Image), typeof(Outline));
        obj.transform.SetParent(cardTransform, false);
        obj.transform.SetAsLastSibling();

        var rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot     = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(4f, 4f);
        rt.sizeDelta = new Vector2(58f, 24f);

        var bg = obj.GetComponent<Image>();
        bg.color = new Color32(0xC9, 0x2A, 0x2A, 0xFA);
        bg.raycastTarget = false;

        var brd = obj.GetComponent<Outline>();
        brd.effectColor = RarityLegendaryColor;
        brd.effectDistance = new Vector2(1.5f, -1.5f);

        var lblObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(obj.transform, false);
        var lrt = lblObj.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;

        var tmp = lblObj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = "NEW!";
        tmp.fontSize = 13f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = GoldBrightColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
    }

    // -------------------------------------------------------
    // Banner Styling Helpers
    // -------------------------------------------------------

    private void PolishBackButton()
    {
        var canvas = _manager.roll1Button != null ? _manager.roll1Button.GetComponentInParent<Canvas>() : FindAnyObjectByType<Canvas>();
        if (canvas == null) return;
        var backTf = canvas.transform.Find("BackToMenuButton");
        if (backTf == null) return;

        var rt = backTf.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.localScale = Vector3.one; // 9_Gacha had 0.535x scale on BackToMenuButton
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot     = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(28f, -22f);
            rt.sizeDelta = new Vector2(172f, 56f);
        }

        var buttons = backTf.GetComponents<Button>();
        for (int i = 1; i < buttons.Length; i++) Destroy(buttons[i]);
        if (buttons.Length > 0 && buttons[0] != null)
        {
            buttons[0].transition = Selectable.Transition.ColorTint;
            buttons[0].spriteState = default;
        }

        var img = backTf.GetComponent<Image>();
        if (img != null)
        {
            if (!PactkeeperUISpriteKit.ApplySilverButton(img, 2.0f))
            {
                img.sprite = null;
                img.color = WoodBtnBg;
                var outl = backTf.GetOrAddComponent<Outline>();
                outl.effectColor = GoldRimColor;
                outl.effectDistance = new Vector2(2f, -2f);
            }
        }

        for (int i = 0; i < backTf.childCount; i++) backTf.GetChild(i).gameObject.SetActive(false);

        var lbl = new GameObject("BackLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        lbl.transform.SetParent(backTf, false);
        var lrt = lbl.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
        var tmp = lbl.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = "Back";
        tmp.fontSize = 24f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = WarmCreamColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        ApplyDarkOutline(tmp);
    }

    private void AddBannerDescriptionVignette()
    {
        if (_manager.bannerDescText == null) return;
        Transform parent = _manager.bannerDescText.transform.parent;
        if (parent == null || parent.Find("BannerDescVignette") != null) return;

        // Shift Title & Desc cleanly below top-right Timer & Pity ribbons (no collision!)
        if (_manager.bannerTitleText != null)
        {
            var trt = _manager.bannerTitleText.rectTransform;
            trt.anchoredPosition = new Vector2(340f, 326f);
            trt.sizeDelta = new Vector2(540f, 56f);
            _manager.bannerTitleText.font = TMP_Settings.defaultFontAsset;
            _manager.bannerTitleText.fontSize = 34f;
            _manager.bannerTitleText.fontStyle = FontStyles.Bold;
            _manager.bannerTitleText.color = GoldBrightColor;
            _manager.bannerTitleText.alignment = TextAlignmentOptions.MidlineLeft;
            ApplyDarkOutline(_manager.bannerTitleText);
        }

        var drt = _manager.bannerDescText.rectTransform;
        drt.anchoredPosition = new Vector2(340f, 198f);
        drt.sizeDelta = new Vector2(540f, 188f);
        _manager.bannerDescText.font = TMP_Settings.defaultFontAsset;
        _manager.bannerDescText.fontSize = 21f;
        _manager.bannerDescText.color = WarmCreamColor;
        _manager.bannerDescText.alignment = TextAlignmentOptions.TopLeft;
        _manager.bannerDescText.textWrappingMode = TextWrappingModes.Normal;
        ApplyDarkOutline(_manager.bannerDescText);

        var vig = new GameObject("BannerDescVignette", typeof(RectTransform), typeof(Image));
        vig.transform.SetParent(parent, false);

        int descIdx = _manager.bannerDescText.transform.GetSiblingIndex();
        int titleIdx = _manager.bannerTitleText != null ? _manager.bannerTitleText.transform.GetSiblingIndex() : descIdx;
        vig.transform.SetSiblingIndex(Mathf.Min(descIdx, titleIdx));

        var vrt = vig.GetComponent<RectTransform>();
        vrt.anchorMin = drt.anchorMin;
        vrt.anchorMax = drt.anchorMax;
        vrt.pivot     = drt.pivot;
        vrt.anchoredPosition = new Vector2(340f, 232f);
        vrt.sizeDelta = new Vector2(588f, 286f);

        var img = vig.GetComponent<Image>();
        img.sprite = GetOrCreateVignetteSprite();
        img.color = new Color32(0x0D, 0x09, 0x07, 0xC8);
        img.raycastTarget = false;
    }

    private void PolishBannerTimerAndPityPill()
    {
        if (_manager.bannerExpireTimeText == null) return;
        Transform detailsParent = _manager.bannerExpireTimeText.transform.parent;
        if (detailsParent == null) return;

        var pillPrefab = Resources.Load<GachaBadgeView>(GachaBadgeView.InfoPillPrefabPath);
        if (pillPrefab != null)
        {
            // Top-right dark oak & gold pixel plaque for Banner Timer
            var timerPill = Instantiate(pillPrefab, detailsParent);
            timerPill.name = "BannerTimerRibbon";
            var trtPill = timerPill.GetComponent<RectTransform>();
            if (trtPill != null)
            {
                trtPill.anchorMin = new Vector2(1f, 1f);
                trtPill.anchorMax = new Vector2(1f, 1f);
                trtPill.pivot     = new Vector2(1f, 1f);
                trtPill.anchoredPosition = new Vector2(-18f, -14f);
                trtPill.sizeDelta = new Vector2(252f, 42f);
                trtPill.localScale = Vector3.one;
            }
            if (timerPill.LabelText != null)
                timerPill.LabelText.gameObject.SetActive(false);

            _manager.bannerExpireTimeText.transform.SetParent(timerPill.transform, false);
            var timerTextRt = _manager.bannerExpireTimeText.rectTransform;
            timerTextRt.anchorMin = Vector2.zero; timerTextRt.anchorMax = Vector2.one;
            timerTextRt.offsetMin = new Vector2(18f, 2f); timerTextRt.offsetMax = new Vector2(-18f, -2f);
            _manager.bannerExpireTimeText.font = TMP_Settings.defaultFontAsset;
            _manager.bannerExpireTimeText.fontSize = 15.5f;
            _manager.bannerExpireTimeText.fontStyle = FontStyles.Bold;
            _manager.bannerExpireTimeText.color = WarmCreamColor;
            _manager.bannerExpireTimeText.alignment = TextAlignmentOptions.Center;
            _manager.bannerExpireTimeText.textWrappingMode = TextWrappingModes.NoWrap;
            _manager.bannerExpireTimeText.raycastTarget = false;

            // Pity Counter pixel plaque tucked neatly beside Timer
            var pityPill = Instantiate(pillPrefab, detailsParent);
            pityPill.name = "PityCounterPill";
            var prtPill = pityPill.GetComponent<RectTransform>();
            if (prtPill != null)
            {
                prtPill.anchorMin = new Vector2(1f, 1f);
                prtPill.anchorMax = new Vector2(1f, 1f);
                prtPill.pivot     = new Vector2(1f, 1f);
                prtPill.anchoredPosition = new Vector2(-280f, -14f);
                prtPill.sizeDelta = new Vector2(316f, 42f);
                prtPill.localScale = Vector3.one;
            }
            _pityCounterText = pityPill.LabelText;
            pityPill.SetText("Guaranteed Featured: <color=#FFD966>0 / 50</color>");
            return;
        }

        // Fallback if prefab is missing
        var ribbon = new GameObject("BannerTimerRibbon", typeof(RectTransform), typeof(Image), typeof(Outline));
        ribbon.transform.SetParent(detailsParent, false);
        var rrt = ribbon.GetComponent<RectTransform>();
        rrt.anchorMin = new Vector2(1f, 1f);
        rrt.anchorMax = new Vector2(1f, 1f);
        rrt.pivot     = new Vector2(1f, 1f);
        rrt.anchoredPosition = new Vector2(-18f, -14f);
        rrt.sizeDelta = new Vector2(252f, 40f);

        var rBg = ribbon.GetComponent<Image>();
        rBg.raycastTarget = false;
        if (!PactkeeperUISpriteKit.ApplyGoldRibbon(rBg, 2.2f))
        {
            rBg.color = new Color32(0x16, 0x10, 0x0C, 0xE6);
            var rOut = ribbon.GetComponent<Outline>();
            rOut.effectColor = BronzeRimColor;
            rOut.effectDistance = new Vector2(1.5f, -1.5f);
        }

        _manager.bannerExpireTimeText.transform.SetParent(ribbon.transform, false);
        var trt = _manager.bannerExpireTimeText.rectTransform;
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(28f, 0f); trt.offsetMax = new Vector2(-28f, 0f);
        _manager.bannerExpireTimeText.font = TMP_Settings.defaultFontAsset;
        _manager.bannerExpireTimeText.fontSize = 15.5f;
        _manager.bannerExpireTimeText.fontStyle = FontStyles.Bold;
        _manager.bannerExpireTimeText.color = WarmCreamColor;
        _manager.bannerExpireTimeText.alignment = TextAlignmentOptions.Center;
        _manager.bannerExpireTimeText.textWrappingMode = TextWrappingModes.NoWrap;
        _manager.bannerExpireTimeText.raycastTarget = false;

        // Pity Counter pill tucked cleanly beside the timer ribbon
        var pityObj = new GameObject("PityCounterPill", typeof(RectTransform), typeof(Image), typeof(Outline));
        pityObj.transform.SetParent(detailsParent, false);
        var prt = pityObj.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(1f, 1f);
        prt.anchorMax = new Vector2(1f, 1f);
        prt.pivot     = new Vector2(1f, 1f);
        prt.anchoredPosition = new Vector2(-280f, -14f);
        prt.sizeDelta = new Vector2(316f, 40f);

        var pBg = pityObj.GetComponent<Image>();
        pBg.raycastTarget = false;
        if (!PactkeeperUISpriteKit.ApplyGoldRibbon(pBg, 2.2f))
        {
            pBg.color = new Color32(0x16, 0x10, 0x0C, 0xE6);
            var pOut = pityObj.GetComponent<Outline>();
            pOut.effectColor = GoldRimColor;
            pOut.effectDistance = new Vector2(1.5f, -1.5f);
        }

        var pTxtObj = new GameObject("PityText", typeof(RectTransform), typeof(TextMeshProUGUI));
        pTxtObj.transform.SetParent(pityObj.transform, false);
        var ptrt = pTxtObj.GetComponent<RectTransform>();
        ptrt.anchorMin = Vector2.zero; ptrt.anchorMax = Vector2.one;
        ptrt.offsetMin = new Vector2(28f, 0f); ptrt.offsetMax = new Vector2(-28f, 0f);

        _pityCounterText = pTxtObj.GetComponent<TextMeshProUGUI>();
        _pityCounterText.font = TMP_Settings.defaultFontAsset;
        _pityCounterText.text = "Guaranteed Featured: <color=#FFD966>0 / 50</color>";
        _pityCounterText.fontSize = 15.5f;
        _pityCounterText.fontStyle = FontStyles.Bold;
        _pityCounterText.color = WarmCreamColor;
        _pityCounterText.alignment = TextAlignmentOptions.Center;
        _pityCounterText.textWrappingMode = TextWrappingModes.NoWrap;
        _pityCounterText.raycastTarget = false;
    }

    private void PolishBottomBannerButtons(Sprite gemSprite)
    {
        // 1. Pull 1 — Silver-rimmed ornate dark button with blue Gem icon + "160"
        if (_manager.roll1Button != null)
        {
            StylePullCtaButton(
                _manager.roll1Button, "PULL 1", "160",
                SilverBtnBg, SilverRimColor, gemSprite,
                addSaveRibbon: false,
                out _roll1GemIcon, out _roll1PriceText, out _);
        }

        // 2. Pull 10 — Gold-rimmed glowing CTA with Gem icon + "1500" + "SAVE 100" corner ribbon
        if (_manager.roll10Button != null)
        {
            StylePullCtaButton(
                _manager.roll10Button, "PULL 10", "1500",
                GoldBtnBg, GoldRimColor, gemSprite,
                addSaveRibbon: true,
                out _roll10GemIcon, out _roll10PriceText, out _roll10GlowPulse);
        }

        // 3. History & Rates — compact dark wood/bronze buttons
        StyleUtilityButton(_manager.viewHistoryButton, "History", WoodBtnBg, BronzeRimColor);
        StyleUtilityButton(_manager.dropRatesButton,   "Rates",   WoodBtnBg, BronzeRimColor);

        // 4. Inspect Unit — high-visibility gilded button aligned cleanly along bottom bar
        var prevBtn = FindPreviewButton();
        if (prevBtn != null)
        {
            StyleUtilityButton(prevBtn, "Inspect Unit", InspectBtnBg, GoldRimColor);
            prevBtn.interactable = true;
            var rt = prevBtn.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.sizeDelta = new Vector2(204f, 64f);
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -360f);
            }
        }
    }

    private Button FindPreviewButton()
    {
        var all = FindObjectsByType<Button>(FindObjectsInactive.Include);
        foreach (var b in all)
            if (b != null && b.name == "PreviewButton") return b;
        return null;
    }

    private void StylePullCtaButton(
        Button btn, string title, string priceStr,
        Color32 bgColor, Color32 rimColor, Sprite gemSprite,
        bool addSaveRibbon,
        out Image gemImg, out TextMeshProUGUI priceTmp, out Image glowPulseImg)
    {
        gemImg = null;
        priceTmp = null;
        glowPulseImg = null;

        // Clean duplicate Button components (9_Gacha had 2 on roll buttons)
        var dupBtns = btn.GetComponents<Button>();
        for (int i = 1; i < dupBtns.Length; i++) Destroy(dupBtns[i]);

        var rt = btn.GetComponent<RectTransform>();
        if (rt != null)
            rt.sizeDelta = new Vector2(236f, 94f);

        var bg = btn.GetComponent<Image>();
        if (bg != null)
        {
            bool applied = addSaveRibbon
                ? PactkeeperUISpriteKit.ApplyGoldButton(bg, 1.8f)
                : PactkeeperUISpriteKit.ApplySilverButton(bg, 1.8f);
            if (!applied)
            {
                bg.sprite = null;
                bg.color = bgColor;
                var border = btn.GetOrAddComponent<Outline>();
                border.effectColor = rimColor;
                border.effectDistance = new Vector2(3f, -3f);
            }
        }

        // Hide raw child placeholder text
        for (int i = 0; i < btn.transform.childCount; i++)
            btn.transform.GetChild(i).gameObject.SetActive(false);

        if (addSaveRibbon)
        {
            // Subtle outer glow pulse
            var glowObj = new GameObject("GoldCtaGlow", typeof(RectTransform), typeof(Image));
            glowObj.transform.SetParent(btn.transform, false);
            glowObj.transform.SetAsFirstSibling();
            var grt = glowObj.GetComponent<RectTransform>();
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(-6f, -6f); grt.offsetMax = new Vector2(6f, 6f);
            glowPulseImg = glowObj.GetComponent<Image>();
            glowPulseImg.color = new Color32(0xFF, 0xD7, 0x00, 0x55);
            glowPulseImg.raycastTarget = false;
        }

        // Top Title ("PULL 1" / "PULL 10")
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

        // Bottom Price Row: [GemIcon] 160 / 1500
        var priceRow = new GameObject("PriceRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        priceRow.transform.SetParent(btn.transform, false);
        var prt = priceRow.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0f, 0f); prt.anchorMax = new Vector2(1f, 0.48f);
        prt.offsetMin = new Vector2(10f, 6f); prt.offsetMax = new Vector2(-10f, 0f);
        var phlg = priceRow.GetComponent<HorizontalLayoutGroup>();
        phlg.spacing = 6f;
        phlg.childAlignment = TextAnchor.MiddleCenter;
        phlg.childControlWidth = false; phlg.childControlHeight = false;

        var gIconObj = new GameObject("GemIcon", typeof(RectTransform), typeof(Image));
        gIconObj.transform.SetParent(priceRow.transform, false);
        gIconObj.GetComponent<RectTransform>().sizeDelta = new Vector2(26f, 26f);
        gemImg = gIconObj.GetComponent<Image>();
        gemImg.sprite = gemSprite;
        gemImg.preserveAspect = true;
        gemImg.enabled = gemSprite != null;
        gemImg.raycastTarget = false;

        var pObj = new GameObject("PriceText", typeof(RectTransform), typeof(TextMeshProUGUI));
        pObj.transform.SetParent(priceRow.transform, false);
        pObj.GetComponent<RectTransform>().sizeDelta = new Vector2(78f, 30f);
        priceTmp = pObj.GetComponent<TextMeshProUGUI>();
        priceTmp.font = TMP_Settings.defaultFontAsset;
        priceTmp.text = priceStr;
        priceTmp.fontSize = 22f;
        priceTmp.fontStyle = FontStyles.Bold;
        priceTmp.color = GoldBrightColor;
        priceTmp.alignment = TextAlignmentOptions.MidlineLeft;
        priceTmp.raycastTarget = false;
        ApplyDarkOutline(priceTmp);

        // "SAVE 100" corner ribbon on Pull 10 (loaded from GachaRibbonBadge.prefab)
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
                    rRt.pivot     = new Vector2(1f, 1f);
                    rRt.anchoredPosition = new Vector2(8f, 10f);
                    rRt.sizeDelta = new Vector2(98f, 26f);
                    rRt.localScale = Vector3.one;
                }
                ribView.SetText("SAVE 100");
            }
            else
            {
                var rib = new GameObject("SaveRibbon", typeof(RectTransform), typeof(Image), typeof(Outline));
                rib.transform.SetParent(btn.transform, false);
                var rRt = rib.GetComponent<RectTransform>();
                rRt.anchorMin = new Vector2(1f, 1f); rRt.anchorMax = new Vector2(1f, 1f); rRt.pivot = new Vector2(1f, 1f);
                rRt.anchoredPosition = new Vector2(8f, 10f);
                rRt.sizeDelta = new Vector2(96f, 24f);
                var rBg = rib.GetComponent<Image>();
                rBg.color = new Color32(0xB8, 0x24, 0x24, 0xFA);
                rBg.raycastTarget = false;
                var rOut = rib.GetComponent<Outline>();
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

    private void StyleUtilityButton(Button btn, string label, Color32 bgColor, Color32 rimColor)
    {
        if (btn == null) return;
        var dupBtns = btn.GetComponents<Button>();
        for (int i = 1; i < dupBtns.Length; i++) Destroy(dupBtns[i]);

        var rt = btn.GetComponent<RectTransform>();
        if (rt != null)
            rt.sizeDelta = new Vector2(188f, 60f);

        var bg = btn.GetComponent<Image>();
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
                var border = btn.GetOrAddComponent<Outline>();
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

    private void PolishResultsOverlayChrome()
    {
        if (_manager.resultsPanel == null) return;

        // 1. Stretch ResultsPanel full-screen & apply rich opaque-dark scrim (#0A0806 @ 95%) so banner buttons behind NEVER bleed through
        var panelRt = _manager.resultsPanel.GetComponent<RectTransform>();
        if (panelRt != null)
        {
            panelRt.anchorMin = Vector2.zero;
            panelRt.anchorMax = Vector2.one;
            panelRt.pivot     = new Vector2(0.5f, 0.5f);
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;
        }

        var panelBg = _manager.resultsPanel.GetOrAddComponent<Image>();
        panelBg.sprite = null;
        panelBg.color = new Color32(0x0A, 0x08, 0x06, 0xF2);
        panelBg.raycastTarget = true;

        // Hide any raw solid box image on ResultsGrid so only the crisp cards float over the dark theater scrim
        if (_manager.resultsContainer != null)
        {
            var gridBg = _manager.resultsContainer.GetComponent<Image>();
            if (gridBg != null)
                gridBg.color = Color.clear;
        }

        // 2. Click-anywhere fast-forward overlay (active only while staggered reveal is playing)
        _resultsFastForwardBtnObj = new GameObject("FastForwardOverlay", typeof(RectTransform), typeof(Image), typeof(Button));
        _resultsFastForwardBtnObj.transform.SetParent(_manager.resultsPanel.transform, false);
        _resultsFastForwardBtnObj.transform.SetAsLastSibling();
        var ffRt = _resultsFastForwardBtnObj.GetComponent<RectTransform>();
        ffRt.anchorMin = Vector2.zero; ffRt.anchorMax = Vector2.one;
        ffRt.offsetMin = Vector2.zero; ffRt.offsetMax = Vector2.zero;
        _resultsFastForwardBtnObj.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
        var ffBtn = _resultsFastForwardBtnObj.GetComponent<Button>();
        ffBtn.transition = Selectable.Transition.None;
        ffBtn.onClick.AddListener(() => _fastForwardRequested = true);
        _resultsFastForwardBtnObj.SetActive(false);

        // 3. Restyle existing Close button into styled "Confirm" button (preserves C0S4_CLOSE_RESULT!)
        if (_manager.resultsCloseButton != null)
        {
            StyleUtilityButton(_manager.resultsCloseButton, "Confirm", new Color32(0x27, 0x62, 0x3D, 0xFF), GoldRimColor);
            var crt = _manager.resultsCloseButton.GetComponent<RectTransform>();
            if (crt != null)
            {
                crt.sizeDelta = new Vector2(220f, 58f);
                crt.anchoredPosition = new Vector2(-130f, crt.anchoredPosition.y);
            }

            // 4. Add "Pull 10 Again" button beside Confirm
            var againObj = new GameObject("Pull10AgainButton", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
            againObj.transform.SetParent(_manager.resultsCloseButton.transform.parent, false);
            var art = againObj.GetComponent<RectTransform>();
            if (crt != null)
            {
                art.anchorMin = crt.anchorMin;
                art.anchorMax = crt.anchorMax;
                art.pivot     = crt.pivot;
                art.anchoredPosition = new Vector2(130f, crt.anchoredPosition.y);
            }
            art.sizeDelta = new Vector2(236f, 58f);

            var aImg = againObj.GetComponent<Image>();
            if (!PactkeeperUISpriteKit.ApplyGoldButton(aImg, 2.0f))
            {
                aImg.color = GoldBtnBg;
                var aOut = againObj.GetComponent<Outline>();
                aOut.effectColor = GoldBrightColor;
                aOut.effectDistance = new Vector2(2.5f, -2.5f);
            }

            _pull10AgainButton = againObj.GetComponent<Button>();
            _pull10AgainButton.targetGraphic = aImg;
            _pull10AgainButton.onClick.AddListener(() =>
            {
                _manager.OnClickCloseResults();
                _manager.OnClickRoll10();
            });

            var aLbl = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            aLbl.transform.SetParent(againObj.transform, false);
            var alrt = aLbl.GetComponent<RectTransform>();
            alrt.anchorMin = Vector2.zero; alrt.anchorMax = Vector2.one;
            alrt.offsetMin = Vector2.zero; alrt.offsetMax = Vector2.zero;
            var aTmp = aLbl.GetComponent<TextMeshProUGUI>();
            aTmp.font = TMP_Settings.defaultFontAsset;
            aTmp.text = "Pull 10 Again";
            aTmp.fontSize = 21f;
            aTmp.fontStyle = FontStyles.Bold;
            aTmp.color = WarmCreamColor;
            aTmp.alignment = TextAlignmentOptions.Center;
            aTmp.raycastTarget = false;
            ApplyDarkOutline(aTmp);
        }
    }

    private void ApplyDarkOutline(TMP_Text tmp)
    {
        if (tmp == null) return;

        // CRITICAL: Always enforce unified defaultFontAsset before assigning _outlinedTextMat!
        // Assigning a material cloned from RobotoSlab onto a different font asset corrupts glyph UVs.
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

    private static Sprite GetOrCreateSunburstSprite()
    {
        if (_sunburstSprite != null) return _sunburstSprite;
        const int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[s * s];
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float dx = (x - c) / c;
                float dy = (y - c) / c;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx);
                float rays = 0.55f + 0.45f * Mathf.Cos(angle * 10f);
                float radial = r <= 1f ? Mathf.Pow(1f - r, 1.4f) : 0f;
                float a = Mathf.Clamp01(radial * rays);
                px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        _sunburstSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 32f);
        return _sunburstSprite;
    }

    private static Sprite GetOrCreateVignetteSprite()
    {
        if (_vignetteSprite != null) return _vignetteSprite;
        const int w = 64, h = 64;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            float ny = Mathf.Abs((y / (float)(h - 1)) * 2f - 1f);
            float vy = Mathf.Clamp01(1f - Mathf.Pow(ny, 2.2f));
            for (int x = 0; x < w; x++)
            {
                float nx = Mathf.Abs((x / (float)(w - 1)) * 2f - 1f);
                float vx = Mathf.Clamp01(1f - Mathf.Pow(nx, 2.2f));
                float a = Mathf.Clamp01(vx * vy * 1.15f);
                px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        _vignetteSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
        return _vignetteSprite;
    }
}
