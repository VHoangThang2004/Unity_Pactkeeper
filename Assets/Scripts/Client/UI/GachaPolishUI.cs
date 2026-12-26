using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Client-side visual & UX polish controller for 9_Gacha:
///   - Restyles the 5 bottom buttons (Pull 1 silver-rimmed, Pull 10 gold-rimmed + "SAVE 100" ribbon,
///     compact wood/bronze History & Rates, gilded Inspect Unit button) in-place so C0_S13 tutorial targets stay intact
///   - Soft dark gradient vignette behind featured banner description text
///   - Top-corner dark ribbon timer + Pity Counter pill ("Guaranteed Unit: X / 80")
/// </summary>
public class GachaPolishUI : MonoBehaviour
{
    private static readonly Color32 WarmCreamColor      = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
    public  static readonly Color32 InkColor            = new Color32(0x3A, 0x24, 0x12, 0xFF); // dark text on parchment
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

    private static Sprite _vignetteSprite;

    private GachaManager _manager;
    private bool _built;
    private Material _outlinedTextMat;

    // Banner widgets
    private TextMeshProUGUI _pityCounterText;
    private Image _roll1GemIcon;
    private Image _roll10GemIcon;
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

    public void Initialize(GachaManager manager, Sprite gemSprite, Toggle skipToggle)
    {
        if (_built || manager == null) return;
        _built = true;
        _manager = manager;

        PolishBackButton();
        AddBannerDescriptionVignette();
        PolishBannerTimerAndPityPill();
        PolishBottomBannerButtons(gemSprite);
        ArrangeBottomBar(skipToggle);
        InkTexts(manager.ratesPanel);
        InkTexts(manager.historyPanel);
        InkTexts(manager.errorPanel);
        if (manager.historyPanel != null && manager.historyPanel.transform.Find("Box/Title") is RectTransform title)
        {
            title.anchoredPosition = new Vector2(0f, title.anchoredPosition.y);
            title.GetComponent<TMP_Text>().horizontalAlignment = HorizontalAlignmentOptions.Center;
        }
    }

    // The popups are parchment: white text on it is hard to read
    private static void InkTexts(GameObject popup)
    {
        if (popup == null) return;
        foreach (var text in popup.GetComponentsInChildren<TMP_Text>(true))
            if (text.color == Color.white && text.GetComponentInParent<Button>(true) == null)
                text.color = InkColor;
    }

    // One row, bottom right: [Inspect] [History] [Rates]   [Pull 1] [Pull 10], with Skip above Pull 10
    private void ArrangeBottomBar(Toggle skipToggle)
    {
        const float rowY = 139f;
        Place(_manager.roll10Button, 0f, rowY);
        Place(_manager.roll1Button, 256f, rowY);
        Place(_manager.dropRatesButton, 532f, rowY);
        Place(_manager.viewHistoryButton, 736f, rowY);
        Place(FindPreviewButton(), 940f, rowY);

        if (skipToggle == null) return;
        var rt = (RectTransform)skipToggle.transform;
        rt.localScale = Vector3.one;
        rt.sizeDelta = new Vector2(236f, 44f);
        Place(skipToggle, 0f, rowY + 84f);
        if (skipToggle.targetGraphic != null)
        {
            var box = skipToggle.targetGraphic.rectTransform;
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            box.sizeDelta = new Vector2(40f, 43f);
        }
        var label = skipToggle.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(52f, 0f); label.rectTransform.offsetMax = Vector2.zero;
            label.enableAutoSizing = false;
            label.fontSize = 22f;
            label.color = WarmCreamColor;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            ApplyDarkOutline(label);
        }
    }

    // Right edge at the same line as the gem counter; the parents differ, so it goes through the canvas.
    // Height counts from the canvas middle (1920x1080 layout), like everything else on this screen.
    private void Place(Selectable item, float fromRight, float centreY)
    {
        if (item == null) return;
        const float margin = 58f;
        var canvas = (RectTransform)item.GetComponentInParent<Canvas>(true).rootCanvas.transform;
        var rt = (RectTransform)item.transform;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.position = canvas.TransformPoint(canvas.rect.xMax - margin - fromRight - rt.rect.width * 0.5f, centreY - 540f, 0f);
    }

    // The selected banner is bright with a gold edge, the others are dimmed
    public static void MarkSelectedBanner(Transform list, int selected)
    {
        if (list == null) return;
        foreach (Transform item in list)
        {
            var view = item.GetComponent<GachaBannerButton>();
            if (view == null || view.bannerImage == null) continue;
            bool on = item.name == $"BannerItem_{selected}";
            view.bannerImage.color = on ? Color.white : new Color(0.45f, 0.45f, 0.45f, 1f);
            view.bannerImage.rectTransform.offsetMin = Vector2.one * (on ? 6f : 0f);
            view.bannerImage.rectTransform.offsetMax = Vector2.one * (on ? -6f : 0f);
            if (item.TryGetComponent(out Image edge) && edge != view.bannerImage) // the frame behind the picture
            {
                edge.sprite = null;
                edge.color = GoldRimColor;
                edge.enabled = on;
            }
        }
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

        // The guarantee is "a unit", not "the featured unit"
        if (_pityCounterText != null)
            _pityCounterText.text = banner.pityThreshold > 0
                ? $"Guaranteed Unit: <color=#FFD966>{pityCount} / {banner.pityThreshold}</color>"
                : "No Guarantee";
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
            trt.anchoredPosition = new Vector2(357f, 326f);
            trt.sizeDelta = new Vector2(540f, 56f);
            _manager.bannerTitleText.font = TMP_Settings.defaultFontAsset;
            _manager.bannerTitleText.fontSize = 34f;
            _manager.bannerTitleText.fontStyle = FontStyles.Bold;
            _manager.bannerTitleText.color = GoldBrightColor;
            _manager.bannerTitleText.alignment = TextAlignmentOptions.MidlineLeft;
            ApplyDarkOutline(_manager.bannerTitleText);
        }

        var drt = _manager.bannerDescText.rectTransform;
        drt.anchoredPosition = new Vector2(357f, 198f);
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
        vrt.anchoredPosition = new Vector2(357f, 232f);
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
                trtPill.anchoredPosition = new Vector2(0f, -14f);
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
                prtPill.anchoredPosition = new Vector2(-264f, -14f);
                prtPill.sizeDelta = new Vector2(316f, 42f);
                prtPill.localScale = Vector3.one;
            }
            _pityCounterText = pityPill.LabelText;
            pityPill.SetText("Guaranteed Unit");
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
        _pityCounterText.text = "Guaranteed Unit";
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
                out _roll1GemIcon, out _roll1PriceText);
        }

        // 2. Pull 10 — Gold-rimmed CTA with Gem icon + "1500" + "SAVE 100" corner ribbon
        if (_manager.roll10Button != null)
        {
            StylePullCtaButton(
                _manager.roll10Button, "PULL 10", "1500",
                GoldBtnBg, GoldRimColor, gemSprite,
                addSaveRibbon: true,
                out _roll10GemIcon, out _roll10PriceText);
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
        out Image gemImg, out TextMeshProUGUI priceTmp)
    {
        gemImg = null;
        priceTmp = null;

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
        phlg.childForceExpandWidth = false;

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
        pObj.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize; // keeps gem + price centred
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
