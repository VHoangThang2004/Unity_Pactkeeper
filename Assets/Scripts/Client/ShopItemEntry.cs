using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

public class ShopItemEntry : MonoBehaviour,
    IPointerClickHandler,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerDownHandler,
    IPointerUpHandler
{
    static readonly Color32 HoverColor      = new Color32(0xFF, 0xF6, 0xC8, 0xFF);
    static readonly Color32 PressedColor    = new Color32(0xDC, 0xCE, 0xA2, 0xFF);
    static readonly Color32 CardInkColor    = new Color32(0x2B, 0x1B, 0x12, 0xFF); // Crisp dark ink on tan parchment
    static readonly Color32 SubtitleColor   = new Color32(0x5C, 0x3E, 0x24, 0xFF); // Warm dark bronze on tan parchment
    static readonly Color32 PriceInkColor   = new Color32(0x16, 0x3F, 0x6E, 0xFF); // Deep sapphire ink next to Gem icon

    const float HoverScale   = 1.035f;
    const float PressedScale = 0.97f;
    const float ScaleSpeed   = 14f;

    [Header("UI Elements")]
    [SerializeField] private Image     rewardIcon;
    [SerializeField] private Image     rewardFrame;
    [SerializeField] private TMP_Text  rewardNameText;
    [SerializeField] private TMP_Text  priceText;
    [SerializeField] private TMP_Text  limitText;
    [SerializeField] private TMP_Text  tierText;
    [SerializeField] private Image     cardImage;
    [SerializeField] private Image     selectedBackground;
    [SerializeField] private Image     soldOutOverlay;

    ShopTabManager.PlayerShopItemDto itemData;
    ShopTabManager manager;
    Color normalColor = Color.white;
    TMP_Text subtitleText;
    Image priceGemIcon;
    GameObject priceRowObj;
    bool isHovered;
    bool isPressed;
    float currentScale = 1f;
    bool namePosAdjusted;
    bool soldOutStyled;
    Coroutine shakeRoutine;

    void Awake()
    {
        if (cardImage == null)
            cardImage = GetComponent<Image>();
        if (cardImage != null)
            normalColor = cardImage.color;

        var button = GetComponent<Button>();
        if (button != null)
            button.transition = Selectable.Transition.None;
    }

    void OnDisable()
    {
        isHovered = false;
        isPressed = false;
        currentScale = 1f;
        transform.localScale = Vector3.one;
        if (cardImage != null)
            cardImage.color = normalColor;
    }

    void Update()
    {
        float target = IsSoldOut() ? 1f : (isPressed ? PressedScale : (isHovered ? HoverScale : 1f));
        if (Mathf.Abs(currentScale - target) > 0.001f)
        {
            currentScale = Mathf.Lerp(currentScale, target, Mathf.Clamp01(Time.unscaledDeltaTime * ScaleSpeed));
            transform.localScale = Vector3.one * currentScale;
        }
    }

    public void Setup(ShopTabManager.PlayerShopItemDto data, ShopTabManager shopManager)
    {
        itemData = data;
        manager  = shopManager;

        if (rewardNameText != null)
        {
            rewardNameText.text = shopManager.GetRewardName(data.reward);
            rewardNameText.color = CardInkColor;
            rewardNameText.fontStyle = FontStyles.Bold;
            rewardNameText.textWrappingMode = TextWrappingModes.NoWrap;
            rewardNameText.overflowMode = TextOverflowModes.Ellipsis;
            rewardNameText.enableAutoSizing = true;
            rewardNameText.fontSizeMin = 15f;
            rewardNameText.fontSizeMax = 21f;
            if (!namePosAdjusted)
            {
                var nrt = rewardNameText.rectTransform;
                nrt.anchoredPosition = new Vector2(nrt.anchoredPosition.x, nrt.anchoredPosition.y + 11f);
                nrt.sizeDelta = new Vector2(Mathf.Max(nrt.sizeDelta.x, 210f), 28f);
                namePosAdjusted = true;
            }
        }

        EnsureSubtitleText();
        if (subtitleText != null)
        {
            string sub = shopManager.GetRewardShortSubtitle(data.reward);
            subtitleText.text = sub;
            subtitleText.gameObject.SetActive(!string.IsNullOrEmpty(sub));
        }

        if (priceText != null)
        {
            priceText.text = data.price.ToString();
            priceText.color = PriceInkColor;
            priceText.fontStyle = FontStyles.Bold;
            priceText.textWrappingMode = TextWrappingModes.NoWrap;
        }

        EnsurePriceGemIcon(shopManager.GemIconSprite);

        if (tierText != null)
            tierText.text = data.rewardTier.ToString();

        ApplyLimit();
        shopManager.ApplyRewardVisuals(data.reward, rewardIcon, rewardFrame);

        bool soldOut = IsSoldOut();
        EnsureSoldOutOverlayStyled();
        if (soldOutOverlay != null)
        {
            soldOutOverlay.gameObject.SetActive(soldOut);
            if (soldOut) soldOutOverlay.transform.SetAsLastSibling();
        }

        SetSelected(false);
        isHovered = false;
        isPressed = false;
        currentScale = 1f;
        transform.localScale = Vector3.one;
        if (cardImage != null)
            cardImage.color = normalColor;

        UIHoverTooltipTrigger.Attach(
            gameObject,
            () => manager != null ? manager.BuildItemTooltip(itemData) : default,
            delay: 0.15f);
    }

    private void EnsureSubtitleText()
    {
        if (subtitleText != null || rewardNameText == null)
            return;

        var subObj = new GameObject("SubtitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
        subObj.transform.SetParent(rewardNameText.transform.parent, false);

        var nrt = rewardNameText.rectTransform;
        var srt = subObj.GetComponent<RectTransform>();
        srt.anchorMin = nrt.anchorMin;
        srt.anchorMax = nrt.anchorMax;
        srt.pivot     = nrt.pivot;
        srt.anchoredPosition = new Vector2(nrt.anchoredPosition.x, nrt.anchoredPosition.y - 21f);
        srt.sizeDelta = new Vector2(Mathf.Max(nrt.sizeDelta.x, 210f), 20f);

        subtitleText = subObj.GetComponent<TextMeshProUGUI>();
        subtitleText.font = rewardNameText.font != null ? rewardNameText.font : TMP_Settings.defaultFontAsset;
        subtitleText.fontSize = 13.5f;
        subtitleText.fontStyle = FontStyles.Italic;
        subtitleText.color = SubtitleColor;
        subtitleText.alignment = TextAlignmentOptions.Center;
        subtitleText.textWrappingMode = TextWrappingModes.NoWrap;
        subtitleText.overflowMode = TextOverflowModes.Ellipsis;
        subtitleText.raycastTarget = false;
    }

    private void EnsureSoldOutOverlayStyled()
    {
        if (soldOutStyled || soldOutOverlay == null)
            return;
        soldOutStyled = true;

        // Match the exact torn-edge parchment card silhouette pixel-for-pixel by copying cardImage.sprite
        // so transparent margins/notches around the paper border NEVER receive rectangular dark spillover!
        var srt = soldOutOverlay.rectTransform;
        srt.anchorMin = Vector2.zero;
        srt.anchorMax = Vector2.one;
        srt.pivot     = new Vector2(0.5f, 0.5f);
        srt.offsetMin = Vector2.zero;
        srt.offsetMax = Vector2.zero;
        srt.localScale = Vector3.one;

        if (cardImage != null && cardImage.sprite != null)
        {
            soldOutOverlay.sprite = cardImage.sprite;
            soldOutOverlay.type = cardImage.type;
            soldOutOverlay.preserveAspect = cardImage.preserveAspect;
        }
        else
        {
            soldOutOverlay.sprite = null;
        }
        soldOutOverlay.color = new Color32(0x14, 0x0E, 0x0A, 0xAC);
        soldOutOverlay.raycastTarget = false; // allow clicks to hit card so error SFX + toast fire!

        // Hide any raw unstyled child TMP_Text from prefab
        for (int i = 0; i < soldOutOverlay.transform.childCount; i++)
            soldOutOverlay.transform.GetChild(i).gameObject.SetActive(false);

        // Inset "SOLD OUT" banner strictly INSIDE the parchment card's inner decorative border line (9% inset per side)
        var stamp = new GameObject("SoldOutStamp", typeof(RectTransform), typeof(Image), typeof(Outline));
        stamp.transform.SetParent(soldOutOverlay.transform, false);
        var stRt = stamp.GetComponent<RectTransform>();
        stRt.anchorMin = new Vector2(0.09f, 0.5f);
        stRt.anchorMax = new Vector2(0.91f, 0.5f);
        stRt.pivot     = new Vector2(0.5f, 0.5f);
        stRt.anchoredPosition = new Vector2(0f, 4f);
        stRt.sizeDelta = new Vector2(0f, 36f);

        var stBg = stamp.GetComponent<Image>();
        stBg.color = new Color32(0x6E, 0x1D, 0x1D, 0xF5);
        stBg.raycastTarget = false;

        var stOut = stamp.GetComponent<Outline>();
        stOut.effectColor = new Color32(0xD4, 0xA8, 0x4E, 0xFF);
        stOut.effectDistance = new Vector2(1.5f, -1.5f);

        var lblObj = new GameObject("SoldOutLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(stamp.transform, false);
        var lrt = lblObj.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;

        var tmp = lblObj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = "SOLD OUT";
        tmp.fontSize = 19f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = new Color32(0xFF, 0xF0, 0xCC, 0xFF);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
    }

    private void EnsurePriceGemIcon(Sprite gemSprite)
    {
        if (priceText == null || gemSprite == null)
            return;

        if (priceRowObj == null)
        {
            var prt = priceText.rectTransform;
            Transform origParent = priceText.transform.parent;

            // Reuse prefab's built-in GemIcon so we NEVER render duplicate gem icons!
            Transform existingGemTf = transform.Find("GemIcon");
            if (existingGemTf == null && origParent != null)
                existingGemTf = origParent.Find("GemIcon");

            priceRowObj = new GameObject("PriceRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            priceRowObj.transform.SetParent(origParent, false);

            var rowRt = priceRowObj.GetComponent<RectTransform>();
            rowRt.anchorMin = prt.anchorMin;
            rowRt.anchorMax = prt.anchorMax;
            rowRt.pivot     = new Vector2(0.5f, 0.5f);
            rowRt.anchoredPosition = new Vector2(0f, prt.anchoredPosition.y - 2f);
            rowRt.sizeDelta = new Vector2(180f, 30f);

            var hlg = priceRowObj.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            GameObject iconObj;
            if (existingGemTf != null)
            {
                iconObj = existingGemTf.gameObject;
                iconObj.transform.SetParent(priceRowObj.transform, false);
                iconObj.transform.localScale = Vector3.one;
                priceGemIcon = iconObj.GetOrAddComponent<Image>();
            }
            else
            {
                iconObj = new GameObject("PriceGemIcon", typeof(RectTransform), typeof(Image));
                iconObj.transform.SetParent(priceRowObj.transform, false);
                priceGemIcon = iconObj.GetComponent<Image>();
            }

            var irt = iconObj.GetComponent<RectTransform>();
            irt.sizeDelta = new Vector2(22f, 22f);
            var ile = iconObj.GetOrAddComponent<LayoutElement>();
            ile.minWidth = 22f;
            ile.preferredWidth = 22f;
            ile.preferredHeight = 22f;

            priceGemIcon.preserveAspect = true;
            priceGemIcon.raycastTarget = false;

            priceText.transform.SetParent(priceRowObj.transform, false);
            priceText.alignment = TextAlignmentOptions.MidlineLeft;
            priceText.raycastTarget = false;
            var ple = priceText.gameObject.GetOrAddComponent<LayoutElement>();
            ple.preferredHeight = 28f;
            var csf = priceText.gameObject.GetOrAddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        priceGemIcon.sprite = gemSprite;
        priceGemIcon.enabled = true;
    }

    public void OnClick()
    {
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left)
            return;
        if (itemData == null || manager == null)
            return;

        if (IsSoldOut())
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Error, 0.85f);
            PlayRejectedShake();
            manager.NotifySoldOut(itemData);
            return;
        }

        manager.RequestPurchase(this, itemData);
    }

    private void PlayRejectedShake()
    {
        if (!gameObject.activeInHierarchy) return;
        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        shakeRoutine = StartCoroutine(ShakeCardRoutine());
    }

    private System.Collections.IEnumerator ShakeCardRoutine()
    {
        var rt = transform as RectTransform;
        if (rt == null) yield break;
        Vector2 basePos = rt.anchoredPosition;
        const float duration = 0.22f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float decay = 1f - Mathf.Clamp01(elapsed / duration);
            float offset = Mathf.Sin(elapsed * 55f) * 6f * decay;
            rt.anchoredPosition = basePos + new Vector2(offset, 0f);
            yield return null;
        }
        rt.anchoredPosition = basePos;
        shakeRoutine = null;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (IsSoldOut()) return;
        isHovered = true;
        RefreshVisualState();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        isPressed = false;
        RefreshVisualState();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || IsSoldOut())
            return;
        isPressed = true;
        RefreshVisualState();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPressed = false;
        RefreshVisualState();
    }

    private void RefreshVisualState()
    {
        if (cardImage == null) return;
        if (IsSoldOut())
            cardImage.color = normalColor;
        else if (isPressed)
            cardImage.color = PressedColor;
        else if (isHovered)
            cardImage.color = HoverColor;
        else
            cardImage.color = normalColor;
    }

    public void SetSelected(bool selected)
    {
        if (selectedBackground != null)
            selectedBackground.gameObject.SetActive(selected);
    }

    public void RefreshLimit(int remaining)
    {
        itemData.remainingPurchases = remaining;
        if (itemData.HasPurchaseLimit && remaining >= 0)
            itemData.purchasedCount = Mathf.Max(0, itemData.purchaseLimit - remaining);

        ApplyLimit();

        bool soldOut = itemData.HasPurchaseLimit && remaining >= 0 && remaining <= 0;
        EnsureSoldOutOverlayStyled();
        if (soldOutOverlay != null)
        {
            soldOutOverlay.gameObject.SetActive(soldOut);
            if (soldOut) soldOutOverlay.transform.SetAsLastSibling();
        }
        if (soldOut)
        {
            isHovered = false;
            isPressed = false;
            RefreshVisualState();
        }
    }

    void ApplyLimit()
    {
        if (limitText == null || itemData == null)
            return;

        if (!itemData.HasPurchaseLimit)
        {
            limitText.text = string.Empty;
            return;
        }

        int purchased = itemData.purchasedCount;
        if (itemData.HasRemainingPurchases)
            purchased = Mathf.Max(0, itemData.purchaseLimit - itemData.remainingPurchases);
        limitText.text = $"{purchased}/{itemData.purchaseLimit}";
    }

    bool IsSoldOut()
    {
        return itemData != null
            && itemData.HasPurchaseLimit
            && itemData.HasRemainingPurchases
            && itemData.remainingPurchases <= 0;
    }
}
