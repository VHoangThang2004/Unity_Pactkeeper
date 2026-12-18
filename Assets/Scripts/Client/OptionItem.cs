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

    // Cohesive dark medieval palette for crisp badge + cream text legibility
    static readonly Color32 UsingRowBg       = new Color32(0x1D, 0x35, 0x24, 0xF5);
    static readonly Color32 AvailableRowBg   = new Color32(0x2D, 0x20, 0x16, 0xF2);
    static readonly Color32 HoverRowBg       = new Color32(0x3F, 0x2E, 0x1F, 0xFA);
    static readonly Color32 UnequipRowBg     = new Color32(0x47, 0x23, 0x1C, 0xF2);
    static readonly Color32 WarmCreamText    = new Color32(0xFF, 0xF3, 0xD6, 0xFF);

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
            nameText.textWrappingMode = TextWrappingModes.NoWrap;
            nameText.overflowMode = TextOverflowModes.Ellipsis;
        }
        if (iconImage != null)
        {
            iconImage.sprite = icon;
            iconImage.preserveAspect = true;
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

        // Nudge nameText upward slightly to give the inline pill strip clean vertical breathing room
        if (nameText != null)
        {
            var nrt = nameText.rectTransform;
            nrt.anchoredPosition = new Vector2(nrt.anchoredPosition.x, 12f);
        }

        _badgeRowObj = new GameObject("InlineBadgeStrip", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        _badgeRowObj.transform.SetParent(transform, false);

        var rt = _badgeRowObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot     = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(88f, 6f);
        rt.offsetMax = new Vector2(-12f, 28f);

        var hlg = _badgeRowObj.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 6f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;

        int maxBadges = Mathf.Min(badges.Count, 4);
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
        border.effectColor = spec.BorderColor;
        border.effectDistance = new Vector2(1f, -1f);

        var hlg = pill.GetComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(6, 6, 1, 1);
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
        tmp.fontSize = 12f;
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
