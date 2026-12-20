using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Client-side visual polish & UX controller for 8_UnitConfig:
///   - Legible wood-and-gold "< Unit List" back button matching 7_UnitList
///   - Persistent Compact Stats Strip (HP / SPD / SP) docked beneath the left Unit portrait
///     with Live Stat Delta Preview (green #2E8B57 / red #D94343) that is NEVER covered by popups
///   - In-place Unit Switcher (< and > arrows) flanking the unit portrait/name header
///   - Parchment contrast polish (deep crimson #6E1D1D titles, dark ink #2B1B12 body)
/// </summary>
public class UnitConfigPolishUI : MonoBehaviour
{
    public static readonly Color32 WarmCreamColor      = new Color32(0xFF, 0xF3, 0xD6, 0xFF); // #FFF3D6
    public static readonly Color32 DarkOutlineColor    = new Color32(0x18, 0x11, 0x0C, 0xFF); // #18110C
    public static readonly Color32 ParchmentCrimson    = new Color32(0x6E, 0x1D, 0x1D, 0xFF); // #6E1D1D
    public static readonly Color32 ParchmentInkBrown   = new Color32(0x2B, 0x1B, 0x12, 0xFF); // #2B1B12
    public static readonly Color32 GoldTrimColor       = new Color32(0xC8, 0xA2, 0x52, 0xFF);
    public static readonly Color32 WoodBgColor         = new Color32(0x2B, 0x1D, 0x14, 0xFA);
    public static readonly Color32 StatsStripBgColor   = new Color32(0x1A, 0x13, 0x0F, 0xF2);

    private const string PositiveGreenHex = "#2E8B57";
    private const string NegativeRedHex   = "#D94343";
    private const string NormalCreamHex   = "#FFF3D6";

    public event Action<int> OnSwitchUnitDelta;

    private bool _built;
    private Material _outlinedTextMat;

    // Persistent Compact Stats Strip
    private GameObject _statsStripRoot;
    private TextMeshProUGUI _stripHpText;
    private TextMeshProUGUI _stripSpdText;
    private TextMeshProUGUI _stripSpText;
    private TextMeshProUGUI _stripSecondaryText;
    private TextMeshProUGUI _stripHeaderBadge;

    // Unit Switcher arrows
    private GameObject _switcherRoot;
    private Button _prevUnitBtn;
    private Button _nextUnitBtn;
    private TextMeshProUGUI _unitCounterText;

    void OnDestroy()
    {
        if (_outlinedTextMat != null)
        {
            Destroy(_outlinedTextMat);
            _outlinedTextMat = null;
        }
    }

    public Material GetOrCreateDarkOutlineMaterial(TMP_Text referenceText)
    {
        if (_outlinedTextMat != null)
            return _outlinedTextMat;

        Material baseMat = referenceText != null ? referenceText.fontSharedMaterial : null;
        if (baseMat == null && TMP_Settings.defaultFontAsset != null)
            baseMat = TMP_Settings.defaultFontAsset.material;
        if (baseMat == null)
            return null;

        _outlinedTextMat = new Material(baseMat);
        _outlinedTextMat.EnableKeyword("OUTLINE_ON");
        _outlinedTextMat.EnableKeyword("UNDERLAY_ON");

        if (_outlinedTextMat.HasProperty(ShaderUtilities.ID_OutlineWidth))
            _outlinedTextMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.24f);
        if (_outlinedTextMat.HasProperty(ShaderUtilities.ID_OutlineColor))
            _outlinedTextMat.SetColor(ShaderUtilities.ID_OutlineColor, DarkOutlineColor);
        if (_outlinedTextMat.HasProperty(ShaderUtilities.ID_UnderlayColor))
            _outlinedTextMat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color32(0x18, 0x11, 0x0C, 0xE0));
        if (_outlinedTextMat.HasProperty(ShaderUtilities.ID_UnderlayOffsetX))
            _outlinedTextMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.45f);
        if (_outlinedTextMat.HasProperty(ShaderUtilities.ID_UnderlayOffsetY))
            _outlinedTextMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.55f);

        return _outlinedTextMat;
    }

    public void Initialize(UnitConfigManager manager)
    {
        if (_built || manager == null)
            return;
        _built = true;

        Canvas canvas = manager.currentUnitContainer != null
            ? manager.currentUnitContainer.GetComponentInParent<Canvas>()
            : FindAnyObjectByType<Canvas>();

        if (canvas == null)
            return;

        Transform canvasRoot = canvas.transform;
        PolishBackToUnitListButton(canvasRoot);
        PolishPassivePanelContrast(canvasRoot);
        // Native 8_UnitConfig already has a dedicated STATS panel (with live stat delta preview);
        // do NOT spawn a duplicate stats strip over the unit's name plate!
        BuildUnitSwitcherArrows(canvasRoot, manager);
    }

    public void UpdateUnitSwitcherVisibility(int currentIndex, int totalCount, bool allowSwitch)
    {
        if (_switcherRoot == null) return;

        bool show = allowSwitch && totalCount > 1 && !UnitConfigManager.IsOverlay &&
                    !TutorialContext.IsActive && PlayerSession.OnboardingStage != "NeedUnitConfig";
        _switcherRoot.SetActive(show);

        if (show && _unitCounterText != null)
            _unitCounterText.text = $"{currentIndex + 1} / {totalCount}";
    }

    public void UpdateStatsStrip(UnitGradeStatsDto current, UnitGradeStatsDto preview = null)
    {
        if (_statsStripRoot == null || current == null)
            return;

        bool isPreviewing = preview != null;
        if (_stripHeaderBadge != null)
        {
            _stripHeaderBadge.text = isPreviewing ? "STAT PREVIEW" : "UNIT STATS";
            _stripHeaderBadge.color = isPreviewing ? new Color32(0x4E, 0xE2, 0xC0, 0xFF) : GoldTrimColor;
        }

        if (_stripHpText != null)
            _stripHpText.text = FormatStripStat("HP", current.maxHP, isPreviewing ? preview.maxHP : current.maxHP, string.Empty);
        if (_stripSpdText != null)
            _stripSpdText.text = FormatStripStat("SPD", current.speed, isPreviewing ? preview.speed : current.speed, string.Empty);
        if (_stripSpText != null)
            _stripSpText.text = FormatStripStat("SP", current.maxSkillPoint, isPreviewing ? preview.maxSkillPoint : current.maxSkillPoint, string.Empty);

        if (_stripSecondaryText != null)
        {
            string dmg = FormatStripStat("DMG", current.damageMultiplier, isPreviewing ? preview.damageMultiplier : current.damageMultiplier, "%");
            string def = FormatStripStat("DEF", current.damageReduction, isPreviewing ? preview.damageReduction : current.damageReduction, "%");
            _stripSecondaryText.text = $"{dmg}   -   {def}";
        }
    }

    public static string FormatStatDeltaRichText(string label, int curVal, int nextVal, string suffix)
    {
        int delta = nextVal - curVal;
        if (delta == 0)
            return $"{label}: {curVal}{suffix}";

        string hex = delta > 0 ? PositiveGreenHex : NegativeRedHex;
        string sign = delta > 0 ? "+" : "";
        return $"{label}: <color={hex}><b>{curVal}{suffix} -> {nextVal}{suffix} ({sign}{delta}{suffix})</b></color>";
    }

    private static string FormatStripStat(string label, int curVal, int nextVal, string suffix)
    {
        int delta = nextVal - curVal;
        if (delta == 0)
            return $"<color=#C8B58E>{label}:</color> <color={NormalCreamHex}><b>{curVal}{suffix}</b></color>";

        string hex = delta > 0 ? PositiveGreenHex : NegativeRedHex;
        string sign = delta > 0 ? "+" : "";
        return $"<color=#C8B58E>{label}:</color> <color={hex}><b>{curVal} -> {nextVal}{suffix} ({sign}{delta}{suffix})</b></color>";
    }

    // -------------------------------------------------------
    // 1. "< Unit List" Wood-Framed Button (matches 7_UnitList)
    // -------------------------------------------------------

    private void PolishBackToUnitListButton(Transform canvasRoot)
    {
        Transform btnTf = canvasRoot.Find("BackToUnitListButton");
        if (btnTf == null)
            return;

        var rt = btnTf.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.localScale = Vector3.one; // Fix 8_UnitConfig's tiny baked scale on the UnitList button
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot     = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(28f, -22f);
            rt.sizeDelta = new Vector2(188f, 54f);
        }

        // Remove duplicate Button components if present in 8_UnitConfig
        var buttons = btnTf.GetComponents<Button>();
        for (int i = 1; i < buttons.Length; i++)
            Destroy(buttons[i]);
        if (buttons.Length > 0 && buttons[0] != null)
        {
            buttons[0].transition = Selectable.Transition.ColorTint;
            buttons[0].spriteState = default;
        }

        var img = btnTf.GetComponent<Image>();
        if (img != null)
        {
            if (!PactkeeperUISpriteKit.ApplySilverButton(img, 2.0f))
            {
                img.sprite = null;
                img.color = WoodBgColor;
                var border = btnTf.GetOrAddComponent<Outline>();
                border.effectColor = GoldTrimColor;
                border.effectDistance = new Vector2(2.5f, -2.5f);
            }
        }

        // Restyle existing TMP label inside button cleanly
        var existingTmp = btnTf.GetComponentInChildren<TMP_Text>(true);
        if (existingTmp != null)
        {
            var trt = existingTmp.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(10f, 0f);
            trt.offsetMax = new Vector2(-10f, 0f);

            existingTmp.font = TMP_Settings.defaultFontAsset;
            existingTmp.text = "Unit List";
            existingTmp.enableAutoSizing = false;
            existingTmp.fontSize = 24f;
            existingTmp.fontStyle = FontStyles.Bold;
            existingTmp.color = WarmCreamColor;
            existingTmp.alignment = TextAlignmentOptions.Center;
            existingTmp.raycastTarget = false;

            Material outlineMat = GetOrCreateDarkOutlineMaterial(existingTmp);
            if (outlineMat != null)
                existingTmp.fontMaterial = outlineMat;
        }
    }

    // -------------------------------------------------------
    // 2. Parchment Contrast on Center PassivePanel
    // -------------------------------------------------------

    private void PolishPassivePanelContrast(Transform canvasRoot)
    {
        Transform panel = canvasRoot.Find("Panel");
        if (panel == null) return;

        Transform passivePanel = panel.Find("PassivePanel");
        if (passivePanel != null)
        {
            var pName = passivePanel.Find("PassiveName")?.GetComponent<TMP_Text>();
            if (pName != null)
            {
                pName.color = ParchmentCrimson;
                pName.fontStyle = FontStyles.Bold;
            }

            foreach (var tmp in passivePanel.GetComponentsInChildren<TMP_Text>(true))
            {
                if (tmp == null || tmp == pName) continue;
                tmp.color = ParchmentInkBrown;
            }
        }
    }

    // -------------------------------------------------------
    // 3. Persistent Non-Blocking Compact Stats Strip (Left Column, Under Portrait)
    // -------------------------------------------------------

    private void BuildPersistentCompactStatsStrip(Transform canvasRoot, UnitConfigManager manager)
    {
        Transform hostParent = manager.currentUnitContainer != null && manager.currentUnitContainer.transform.parent != null
            ? manager.currentUnitContainer.transform.parent
            : canvasRoot;

        // Hide legacy unused UnitClasses placeholder box if sitting under UnitContainer
        Transform legacyClasses = hostParent.Find("UnitClasses");
        if (legacyClasses != null)
            legacyClasses.gameObject.SetActive(false);

        _statsStripRoot = new GameObject("PersistentCompactStatsStrip", typeof(RectTransform), typeof(Image), typeof(Outline));
        _statsStripRoot.transform.SetParent(hostParent, false);
        _statsStripRoot.transform.SetAsLastSibling();

        float leftColumnX = manager.currentUnitContainer != null
            ? manager.currentUnitContainer.GetComponent<RectTransform>().anchoredPosition.x
            : -595f;

        var rt = _statsStripRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(leftColumnX, -322f);
        rt.sizeDelta = new Vector2(468f, 134f);

        var bg = _statsStripRoot.GetComponent<Image>();
        bg.raycastTarget = false;
        if (!PactkeeperUISpriteKit.ApplyInfoPill(bg, 1.45f))
        {
            bg.color = StatsStripBgColor;
            var border = _statsStripRoot.GetComponent<Outline>();
            border.effectColor = GoldTrimColor;
            border.effectDistance = new Vector2(2f, -2f);
        }

        // Header label
        var hdrObj = new GameObject("Header", typeof(RectTransform), typeof(TextMeshProUGUI));
        hdrObj.transform.SetParent(_statsStripRoot.transform, false);
        var hrt = hdrObj.GetComponent<RectTransform>();
        hrt.anchorMin = new Vector2(0f, 1f);
        hrt.anchorMax = new Vector2(1f, 1f);
        hrt.pivot     = new Vector2(0.5f, 1f);
        hrt.anchoredPosition = new Vector2(0f, -6f);
        hrt.sizeDelta = new Vector2(-20f, 22f);

        _stripHeaderBadge = hdrObj.GetComponent<TextMeshProUGUI>();
        _stripHeaderBadge.font = TMP_Settings.defaultFontAsset;
        _stripHeaderBadge.text = "UNIT STATS";
        _stripHeaderBadge.fontSize = 14f;
        _stripHeaderBadge.fontStyle = FontStyles.Bold;
        _stripHeaderBadge.color = GoldTrimColor;
        _stripHeaderBadge.alignment = TextAlignmentOptions.Center;
        _stripHeaderBadge.raycastTarget = false;

        // Primary 3 stats stack (HP, SPD, SP — clean full-width lines so deltas like "120 -> 125 (+5)" never wrap!)
        var primaryCol = new GameObject("PrimaryStats", typeof(RectTransform), typeof(VerticalLayoutGroup));
        primaryCol.transform.SetParent(_statsStripRoot.transform, false);
        var prt = primaryCol.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0f, 0f);
        prt.anchorMax = new Vector2(1f, 1f);
        prt.offsetMin = new Vector2(18f, 30f);
        prt.offsetMax = new Vector2(-18f, -28f);

        var vlg = primaryCol.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 2f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = true;

        _stripHpText  = CreateStripStatLine(primaryCol.transform, "HP",  20f);
        _stripSpdText = CreateStripStatLine(primaryCol.transform, "SPD", 20f);
        _stripSpText  = CreateStripStatLine(primaryCol.transform, "SP",  20f);

        // Secondary compact line (DMG% | DEF%)
        var secObj = new GameObject("SecondaryStats", typeof(RectTransform), typeof(TextMeshProUGUI));
        secObj.transform.SetParent(_statsStripRoot.transform, false);
        var srt = secObj.GetComponent<RectTransform>();
        srt.anchorMin = new Vector2(0f, 0f);
        srt.anchorMax = new Vector2(1f, 0f);
        srt.pivot     = new Vector2(0.5f, 0f);
        srt.anchoredPosition = new Vector2(0f, 6f);
        srt.sizeDelta = new Vector2(-24f, 22f);

        _stripSecondaryText = secObj.GetComponent<TextMeshProUGUI>();
        _stripSecondaryText.font = TMP_Settings.defaultFontAsset;
        _stripSecondaryText.fontSize = 14.5f;
        _stripSecondaryText.color = WarmCreamColor;
        _stripSecondaryText.alignment = TextAlignmentOptions.Center;
        _stripSecondaryText.textWrappingMode = TextWrappingModes.NoWrap;
        _stripSecondaryText.raycastTarget = false;
    }

    private static TextMeshProUGUI CreateStripStatLine(Transform parent, string name, float fontSize)
    {
        var obj = new GameObject($"Stat_{name}", typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        var tmp = obj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.fontSize = fontSize;
        tmp.color = WarmCreamColor;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 14f;
        tmp.fontSizeMax = fontSize;
        tmp.raycastTarget = false;
        return tmp;
    }

    // -------------------------------------------------------
    // 4. In-Place Unit Switcher (< and > Arrows)
    // -------------------------------------------------------

    private void BuildUnitSwitcherArrows(Transform canvasRoot, UnitConfigManager manager)
    {
        Transform hostParent = manager.currentUnitContainer != null && manager.currentUnitContainer.transform.parent != null
            ? manager.currentUnitContainer.transform.parent
            : canvasRoot;

        var unitRt = manager.currentUnitContainer != null
            ? manager.currentUnitContainer.GetComponent<RectTransform>()
            : null;
        float centerX = unitRt != null ? unitRt.anchoredPosition.x : -595f;
        float headerY = unitRt != null ? unitRt.anchoredPosition.y - 196f : -115f;

        // Load Inspector-editable pixel-art Prefab (with UI_Arrow_Left / UI_Arrow_Right sprites)
        var prefab = Resources.Load<UnitConfigSwitcherBarView>(UnitConfigSwitcherBarView.ResourcePrefabPath);
        if (prefab != null)
        {
            var view = Instantiate(prefab, hostParent);
            view.name = "InPlaceUnitSwitcher";
            view.transform.SetAsLastSibling();

            var vrt = view.GetComponent<RectTransform>();
            if (vrt != null)
            {
                vrt.anchoredPosition = new Vector2(centerX, headerY);
                vrt.localScale = Vector3.one;
            }

            _switcherRoot = view.gameObject;
            _prevUnitBtn = view.PrevButton;
            _nextUnitBtn = view.NextButton;
            _unitCounterText = view.CounterText;

            if (_prevUnitBtn != null)
                _prevUnitBtn.onClick.AddListener(() => OnSwitchUnitDelta?.Invoke(-1));
            if (_nextUnitBtn != null)
                _nextUnitBtn.onClick.AddListener(() => OnSwitchUnitDelta?.Invoke(1));

            _switcherRoot.SetActive(false);
            return;
        }

        _switcherRoot = new GameObject("InPlaceUnitSwitcher", typeof(RectTransform));
        _switcherRoot.transform.SetParent(hostParent, false);
        _switcherRoot.transform.SetAsLastSibling();

        var rt = _switcherRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(centerX, headerY);
        rt.sizeDelta = new Vector2(540f, 56f);

        _prevUnitBtn = CreateArrowButton(_switcherRoot.transform, "PrevUnitBtn", "PREV", new Vector2(-246f, 0f));
        _prevUnitBtn.onClick.AddListener(() => OnSwitchUnitDelta?.Invoke(-1));

        _nextUnitBtn = CreateArrowButton(_switcherRoot.transform, "NextUnitBtn", "NEXT", new Vector2(246f, 0f));
        _nextUnitBtn.onClick.AddListener(() => OnSwitchUnitDelta?.Invoke(1));

        // Subtle unit index badge tucked neatly above the portrait
        var cntObj = new GameObject("UnitIndexCounter", typeof(RectTransform), typeof(Image), typeof(Outline));
        cntObj.transform.SetParent(_switcherRoot.transform, false);
        var crt = cntObj.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0.5f, 0.5f);
        crt.anchorMax = new Vector2(0.5f, 0.5f);
        crt.anchoredPosition = new Vector2(0f, 444f);
        crt.sizeDelta = new Vector2(96f, 28f);

        var cBg = cntObj.GetComponent<Image>();
        cBg.color = StatsStripBgColor;
        cBg.raycastTarget = false;
        var cBorder = cntObj.GetComponent<Outline>();
        cBorder.effectColor = GoldTrimColor;
        cBorder.effectDistance = new Vector2(1.5f, -1.5f);

        var cTxtObj = new GameObject("CounterLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        cTxtObj.transform.SetParent(cntObj.transform, false);
        var ctrt = cTxtObj.GetComponent<RectTransform>();
        ctrt.anchorMin = Vector2.zero;
        ctrt.anchorMax = Vector2.one;
        ctrt.offsetMin = Vector2.zero;
        ctrt.offsetMax = Vector2.zero;

        _unitCounterText = cTxtObj.GetComponent<TextMeshProUGUI>();
        _unitCounterText.font = TMP_Settings.defaultFontAsset;
        _unitCounterText.fontSize = 15.5f;
        _unitCounterText.fontStyle = FontStyles.Bold;
        _unitCounterText.color = WarmCreamColor;
        _unitCounterText.alignment = TextAlignmentOptions.Center;
        _unitCounterText.raycastTarget = false;

        _switcherRoot.SetActive(false);
    }

    private Button CreateArrowButton(Transform parent, string name, string glyph, Vector2 pos)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
        obj.transform.SetParent(parent, false);
        var rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(72f, 40f);

        var img = obj.GetComponent<Image>();
        if (!PactkeeperUISpriteKit.ApplySilverButton(img, 2.2f))
        {
            img.color = WoodBgColor;
            var border = obj.GetComponent<Outline>();
            border.effectColor = GoldTrimColor;
            border.effectDistance = new Vector2(2f, -2f);
        }

        var btn = obj.GetComponent<Button>();
        btn.targetGraphic = img;

        var lbl = new GameObject("Glyph", typeof(RectTransform), typeof(TextMeshProUGUI));
        lbl.transform.SetParent(obj.transform, false);
        var lrt = lbl.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;

        var tmp = lbl.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = glyph;
        tmp.fontSize = 16.5f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = WarmCreamColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;

        return btn;
    }
}
