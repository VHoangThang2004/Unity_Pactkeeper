using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

public struct OptionBadgeSpec
{
    public string Text;
    public Color32 BgColor;
    public Color32 TextColor;
    public Color32 BorderColor;
}

public class OptionItem : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IScrollHandler,
    IBeginDragHandler
{
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private GameObject OtherEquippedIndicator;
    [SerializeField] private GameObject UsingIndicator;
    [SerializeField] private Button equipButton;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image backgroundImage;

    // Subtle multiplicative tints for UI_EquipRow_Plaque (rich dark-oak & bronze medallion plaque)
    static readonly Color32 UsingRowBg       = new Color32(0xC6, 0xF5, 0xCE, 0xFF);
    static readonly Color32 AvailableRowBg   = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
    static readonly Color32 HoverRowBg       = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
    static readonly Color32 UnequipRowBg     = new Color32(0xF2, 0xBE, 0xB4, 0xFF);
    static readonly Color32 WarmCreamText    = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
    private const float RowContentLeftInset  = 136f;
    private const float RowContentRightInset = -24f;

    public Button EquipButton => equipButton;
    public string OptionName => nameText != null ? nameText.text : string.Empty;
    public bool IsUnequipOption { get; private set; }
    public bool IsCurrentlyEquipped { get; private set; }

    private Action _onHoverEnter;
    private Action _onHoverExit;
    private Color32 _baseBgColor;
    private bool _isHovered;
    private GameObject _badgeRowObj;

    void OnDisable()
    {
        if (_isHovered)
        {
            _isHovered = false;
            _onHoverExit?.Invoke();
        }
        ApplyBgColor(_baseBgColor);
    }

    public void Setup(string name, bool isEquipped, bool equippedByOther, Sprite icon, Action onEquip, bool isUnequip = false)
    {
        IsUnequipOption = isUnequip;
        if (nameText != null)
        {
            nameText.text = name;
            nameText.font = TMP_Settings.defaultFontAsset;
            nameText.color = WarmCreamText;
            nameText.fontStyle = FontStyles.Bold;
            nameText.enableAutoSizing = true;
            nameText.fontSizeMin = 15f;
            nameText.fontSizeMax = 21f;
            nameText.alignment = TextAlignmentOptions.MidlineLeft;
            nameText.textWrappingMode = TextWrappingModes.NoWrap;
            nameText.overflowMode = TextOverflowModes.Ellipsis;

            // Anchor cleanly to the right of the carved circular bronze medallion socket
            var nrt = nameText.rectTransform;
            nrt.anchorMin = new Vector2(0f, 0f);
            nrt.anchorMax = new Vector2(1f, 1f);
            nrt.pivot     = new Vector2(0.5f, 0.5f);
            nrt.offsetMin = new Vector2(RowContentLeftInset, 16f);
            nrt.offsetMax = new Vector2(RowContentRightInset, -16f);
        }
        if (iconImage != null)
        {
            iconImage.sprite = icon;
            iconImage.preserveAspect = true;

            // Seat IconMask dead-center inside UI_EquipRow_Plaque's circular bronze medallion
            var maskRt = iconImage.transform.parent as RectTransform;
            if (maskRt != null && maskRt.parent == transform)
            {
                maskRt.localScale = Vector3.one;
                maskRt.anchorMin = new Vector2(0f, 0.5f);
                maskRt.anchorMax = new Vector2(0f, 0.5f);
                maskRt.pivot     = new Vector2(0.5f, 0.5f);
                maskRt.anchoredPosition = new Vector2(74f, 0f);
                maskRt.sizeDelta = new Vector2(78f, 78f);

                var maskImg = maskRt.GetComponent<Image>();
                if (maskImg != null)
                    maskImg.color = new Color32(0x2A, 0x1D, 0x14, 0xFF);
            }
        }

        bool isUsing = isEquipped && !equippedByOther;
        IsCurrentlyEquipped = isUsing;
        // Hide legacy red corner ribbon when we render crisp inline EQUIPPED / IN USE badges
        UsingIndicator?.SetActive(false);
        OtherEquippedIndicator?.SetActive(false);

        if (equipButton != null)
        {
            equipButton.transition = Selectable.Transition.None;
            equipButton.onClick.RemoveAllListeners();
            equipButton.interactable = !isEquipped || isUnequip;
            if (!isEquipped || isUnequip)
                equipButton.onClick.AddListener(() => onEquip());
        }

        _baseBgColor = isUnequip ? UnequipRowBg : (isUsing ? UsingRowBg : AvailableRowBg);
        Image bg = backgroundImage != null ? backgroundImage : GetComponent<Image>();
        if (bg != null)
            PactkeeperUISpriteKit.ApplyEquipRowPlaque(bg, _baseBgColor, 0.68f);
        ApplyBgColor(_baseBgColor);
    }

    public void ConfigureInlineBadgesAndPreview(
        List<OptionBadgeSpec> badges,
        Action onHoverEnter,
        Action onHoverExit)
    {
        _onHoverEnter = onHoverEnter;
        _onHoverExit  = onHoverExit;

        if (_badgeRowObj != null)
            Destroy(_badgeRowObj);

        if (badges == null || badges.Count == 0)
            return;

        // Place nameText in the upper oak band and inline tags cleanly below it — zero icon overlap
        if (nameText != null)
        {
            var nrt = nameText.rectTransform;
            nrt.anchorMin = new Vector2(0f, 0.46f);
            nrt.anchorMax = new Vector2(1f, 1f);
            nrt.pivot     = new Vector2(0.5f, 0.5f);
            nrt.offsetMin = new Vector2(RowContentLeftInset, 0f);
            nrt.offsetMax = new Vector2(RowContentRightInset, -16f);
        }

        _badgeRowObj = new GameObject("InlineBadgeStrip", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        _badgeRowObj.transform.SetParent(transform, false);

        var rt = _badgeRowObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0.46f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(RowContentLeftInset, 16f);
        rt.offsetMax = new Vector2(RowContentRightInset, -6f);

        var hlg = _badgeRowObj.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 6f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;

        int maxBadges = Mathf.Min(badges.Count, 3);
        for (int i = 0; i < maxBadges; i++)
            CreateInlinePill(_badgeRowObj.transform, badges[i]);
    }

    private static void CreateInlinePill(Transform parent, OptionBadgeSpec spec)
    {
        var pill = new GameObject("BadgePill", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        pill.transform.SetParent(parent, false);

        var bg = pill.GetComponent<Image>();
        bg.color = spec.BgColor;
        bg.raycastTarget = false;

        var border = pill.GetComponent<Outline>();
        border.effectColor = new Color32(0x16, 0x0E, 0x09, 0xEE);
        border.effectDistance = new Vector2(1.2f, -1.2f);

        var hlg = pill.GetComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(7, 7, 2, 2);
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        var csf = pill.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        var lblObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(pill.transform, false);
        var tmp = lblObj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = spec.Text;
        tmp.fontSize = 11.5f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = spec.TextColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _isHovered = true;
        if (!IsCurrentlyEquipped)
            ApplyBgColor(HoverRowBg);
        _onHoverEnter?.Invoke();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!_isHovered) return;
        _isHovered = false;
        ApplyBgColor(_baseBgColor);
        _onHoverExit?.Invoke();
    }

    public void OnScroll(PointerEventData eventData)
    {
        if (_isHovered)
        {
            _isHovered = false;
            ApplyBgColor(_baseBgColor);
            _onHoverExit?.Invoke();
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (_isHovered)
        {
            _isHovered = false;
            ApplyBgColor(_baseBgColor);
            _onHoverExit?.Invoke();
        }
    }

    private void ApplyBgColor(Color32 color)
    {
        Image background = backgroundImage != null ? backgroundImage : GetComponent<Image>();
        if (background != null)
            background.color = color;
    }
}
