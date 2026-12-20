using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum RosterClassFilter
{
    All,
    Tank,
    Warrior,
    Assassin,
    Archer,
    Support
}

public class UnitRosterEntryData
{
    public int uId;
    public string ownedUnitId;
    public string displayName;
    public int primaryClassId;
    public int[] classIds;
    public bool isOwned;
    public bool isDeployed;
    public int deployedSlotIndex = -1;
    public Sprite portrait;
    public Sprite fullFrame;
    public Sprite halfFrame;

    public int hp;
    public int hpBonus;
    public int speed;
    public int speedBonus;
    public int maxSp;
    public int spBonus;

    public string roleTag;
    public string passiveTitle;
    public string passiveDescription;
}

/// <summary>
/// Builds and drives the 60/40 Split-View layout, Top Team Deployment Bar counter,
/// polished wood-and-gold Back button, Class Filter Bar, and Right-Column Quick-Preview Panel
/// for 7_UnitList (Client-only, zero Inspector rewiring required).
/// </summary>
public class UnitListSplitViewUI : MonoBehaviour
{
    private static readonly Color32 GoldActiveColor       = new Color32(0xD4, 0xAF, 0x37, 0xFF); // #D4AF37
    private static readonly Color32 GoldTrimColor         = new Color32(0xC8, 0xA2, 0x52, 0xFF);
    private static readonly Color32 GoldBrightColor       = new Color32(0xF5, 0xD2, 0x7A, 0xFF);
    private static readonly Color32 DarkWoodPanelColor    = new Color32(0x18, 0x12, 0x0E, 0xEA);
    private static readonly Color32 DarkCardBgColor       = new Color32(0x1D, 0x15, 0x10, 0xF5);
    private static readonly Color32 DarkParchmentInset    = new Color32(0x27, 0x1C, 0x14, 0xF2);
    private static readonly Color32 FilterInactiveBg      = new Color32(0x2A, 0x1F, 0x17, 0xF0);
    private static readonly Color32 WarmIvoryColor        = new Color32(0xFF, 0xF3, 0xD6, 0xFF); // #FFF3D6
    private static readonly Color32 CreamTextColor        = new Color32(0xDF, 0xD2, 0xB8, 0xFF);
    private static readonly Color32 DarkInkColor          = new Color32(0x1A, 0x11, 0x0B, 0xFF);
    private static readonly Color32 BronzeBorderColor     = new Color32(0x9E, 0x7B, 0x48, 0xCC);
    private static readonly Color32 SilhouettePreviewTint = new Color32(22, 22, 28, 232);

    private static readonly Color32 HpBarColor            = new Color32(0xD9, 0x4B, 0x4B, 0xFF);
    private static readonly Color32 SpeedBarColor         = new Color32(0xE5, 0xA9, 0x3C, 0xFF);
    private static readonly Color32 SpBarColor            = new Color32(0x4C, 0xC9, 0xF0, 0xFF);
    private static readonly Color32 BarTrackColor         = new Color32(0x11, 0x0D, 0x0A, 0xFF);

    private static readonly Color32 DeployBtnBg           = new Color32(0x27, 0x62, 0x3D, 0xFF);
    private static readonly Color32 RemoveBtnBg           = new Color32(0x6E, 0x2B, 0x2B, 0xFF);
    private static readonly Color32 ConfigGoldBtnBg       = new Color32(0xB8, 0x86, 0x28, 0xFF);

    private static Sprite _pedestalGlowSprite;

    public event Action<RosterClassFilter> OnFilterChanged;
    public event Action OnDeployOrRemoveClicked;
    public event Action OnConfigureClicked;
    public event Action OnObtainInGachaClicked;

    private Canvas _rootCanvas;
    private bool _built;

    // Top bar
    private TextMeshProUGUI _teamCounterText;
    private Material _backLabelMat;

    // Filter bar
    private readonly Dictionary<RosterClassFilter, Button> _filterButtons = new();
    private readonly Dictionary<RosterClassFilter, Image> _filterBgImages = new();
    private readonly Dictionary<RosterClassFilter, TextMeshProUGUI> _filterLabels = new();
    private RosterClassFilter _activeFilter = RosterClassFilter.All;

    // Preview panel refs
    private Transform _formationPanelTransform;
    private Transform _leftListPanelTransform;
    private GameObject _previewRoot;
    private Image _previewPortrait;
    private GameObject _previewLockOverlay;
    private Button _previewQuickRemoveBtn;
    private TextMeshProUGUI _previewNameText;
    private Outline _previewClassBadgeBorder;
    private TextMeshProUGUI _previewClassBadgeText;
    private TextMeshProUGUI _previewRoleTagText;

    private StatBarView _hpBar;
    private StatBarView _speedBar;
    private StatBarView _spBar;

    private TextMeshProUGUI _passiveTitleText;
    private TextMeshProUGUI _passiveDescText;

    private Button _deployToggleBtn;
    private Image _deployToggleBg;
    private TextMeshProUGUI _deployToggleLabel;
    private Button _configureBtn;
    private Button _gachaBtn;

    private UnitRosterEntryData _currentEntry;

    private struct StatBarView
    {
        public Image fillImage;
        public TextMeshProUGUI valueText;
    }

    public RosterClassFilter ActiveFilter => _activeFilter;

    void OnDestroy()
    {
        if (_backLabelMat != null)
        {
            Destroy(_backLabelMat);
            _backLabelMat = null;
        }
    }

    void Update()
    {
        // Gentle idle breathing animation on large preview portrait
        if (_previewPortrait != null && _previewPortrait.enabled && _currentEntry != null && _currentEntry.isOwned)
        {
            float pulse = 1.0f + 0.03f * Mathf.Sin(Time.unscaledTime * 2.2f);
            _previewPortrait.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
        }
    }

    public void InitializeLayout(UnitListManager manager)
    {
        if (_built || manager == null)
            return;
        _built = true;

        _rootCanvas = manager.unitListContainer != null
            ? manager.unitListContainer.GetComponentInParent<Canvas>()
            : FindAnyObjectByType<Canvas>();

        if (_rootCanvas == null)
            return;

        Transform canvasRoot = _rootCanvas.transform;
        PolishBackButton(canvasRoot);
        BuildTeamBarAndCounter(canvasRoot, manager);
        BuildLeftRosterColumn(canvasRoot, manager);
        BuildRightPreviewPanel(canvasRoot);
        SetActiveFilter(RosterClassFilter.All, notify: false);
    }

    public void UpdateTeamCounter(int deployedCount, int maxCount)
    {
        if (_teamCounterText != null)
            _teamCounterText.text = $"TEAM: <color=#F5D27A>{deployedCount}</color> / {maxCount}";
    }

    /// <summary>
    /// Displays or hides the pixel-art ComponentLoadingOverlay prefab across the 3 UnitList panels
    /// (Team Loadout Bar, Reserve Roster Grid, Quick-Preview Panel) while fetching backend data.
    /// </summary>
    public void SetLoadingState(bool loading)
    {
        if (loading)
        {
            if (_previewPortrait != null) _previewPortrait.enabled = false;
            if (_previewLockOverlay != null) _previewLockOverlay.SetActive(false);
            if (_deployToggleBtn != null) _deployToggleBtn.gameObject.SetActive(false);
            if (_configureBtn != null) _configureBtn.gameObject.SetActive(false);
            if (_gachaBtn != null) _gachaBtn.gameObject.SetActive(false);

            ComponentLoadingView.Show(_formationPanelTransform, "Loading Squad", compact: true);
            ComponentLoadingView.Show(_leftListPanelTransform, "Loading Units");
            ComponentLoadingView.Show(_previewRoot != null ? _previewRoot.transform : null, "Loading Details");
        }
        else
        {
            ComponentLoadingView.Hide(_formationPanelTransform);
            ComponentLoadingView.Hide(_leftListPanelTransform);
            ComponentLoadingView.Hide(_previewRoot != null ? _previewRoot.transform : null);
        }
    }

    public void SetActiveFilter(RosterClassFilter filter, bool notify = true)
    {
        _activeFilter = filter;
        foreach (var kvp in _filterBgImages)
        {
            bool active = kvp.Key == filter;
            bool usedSprite = active
                ? PactkeeperUISpriteKit.ApplyGoldButton(kvp.Value, 2.2f)
                : PactkeeperUISpriteKit.ApplySilverButton(kvp.Value, 2.2f);
            if (!usedSprite)
                kvp.Value.color = active ? GoldActiveColor : FilterInactiveBg;
            if (_filterLabels.TryGetValue(kvp.Key, out var lbl) && lbl != null)
                lbl.color = usedSprite ? (active ? WarmIvoryColor : CreamTextColor) : (active ? DarkInkColor : CreamTextColor);
        }

        if (notify)
            OnFilterChanged?.Invoke(filter);
    }

    public void ShowPreview(UnitRosterEntryData entry, bool isTeamFull)
    {
        _currentEntry = entry;
        if (_previewRoot == null)
            return;

        if (entry == null)
        {
            _previewNameText.text = "SELECT A UNIT";
            _previewRoleTagText.text = "Click any unit card to inspect details";
            _previewPortrait.enabled = false;
            _previewLockOverlay.SetActive(false);
            if (_previewQuickRemoveBtn != null)
                _previewQuickRemoveBtn.gameObject.SetActive(false);
            _deployToggleBtn.gameObject.SetActive(false);
            _configureBtn.gameObject.SetActive(false);
            _gachaBtn.gameObject.SetActive(false);
            return;
        }

        // Portrait + silhouette
        _previewPortrait.sprite = entry.portrait;
        _previewPortrait.enabled = entry.portrait != null;
        _previewPortrait.color = entry.isOwned ? Color.white : SilhouettePreviewTint;
        _previewPortrait.rectTransform.localScale = Vector3.one;
        _previewLockOverlay.SetActive(!entry.isOwned);

        // Quick-remove "X" button on deployed units (optional)
        if (_previewQuickRemoveBtn != null)
            _previewQuickRemoveBtn.gameObject.SetActive(entry.isOwned && entry.isDeployed && !TutorialContext.IsActive);

        // Identity
        _previewNameText.text = entry.displayName.ToUpperInvariant();
        _previewNameText.color = entry.isOwned ? WarmIvoryColor : new Color32(0xBC, 0xB4, 0xC4, 0xFF);

        if (_previewClassBadgeText != null)
        {
            UnitContainer.GetClassBadgeStyle(entry.primaryClassId, out string code, out Color32 accent);
            _previewClassBadgeText.text = code;
            _previewClassBadgeText.color = accent;
            if (_previewClassBadgeBorder != null)
                _previewClassBadgeBorder.effectColor = accent;
        }

        string statusSuffix = entry.isOwned
            ? (entry.isDeployed ? "  <color=#76E693>[Deployed]</color>" : string.Empty)
            : "  <color=#B4AEC2>[Locked]</color>";
        _previewRoleTagText.text = $"{entry.roleTag}{statusSuffix}";

        // Horizontal stat bars
        UpdateStatBar(_hpBar, entry.hp, entry.hpBonus, 10f);
        UpdateStatBar(_speedBar, entry.speed, entry.speedBonus, 160f);
        UpdateStatBar(_spBar, entry.maxSp, entry.spBonus, 5f);

        // Passive box
        _passiveTitleText.text = $"PASSIVE - {entry.passiveTitle}";
        _passiveDescText.text = entry.passiveDescription;

        // Bottom CTAs
        if (entry.isOwned)
        {
            _gachaBtn.gameObject.SetActive(false);
            _configureBtn.gameObject.SetActive(true);
            _deployToggleBtn.gameObject.SetActive(true);

            if (entry.isDeployed)
            {
                _deployToggleBg.color = _deployToggleBg.sprite != null
                    ? new Color32(0xF5, 0xCA, 0xCA, 0xFF)
                    : (Color)RemoveBtnBg;
                _deployToggleLabel.text = "Remove from Team";
                _deployToggleBtn.interactable = !TutorialContext.IsActive;
            }
            else
            {
                _deployToggleBg.color = _deployToggleBg.sprite != null
                    ? new Color32(0xCE, 0xF5, 0xDA, 0xFF)
                    : (Color)DeployBtnBg;
                _deployToggleLabel.text = isTeamFull ? "Team Full (5/5)" : "Deploy to Team";
                _deployToggleBtn.interactable = !isTeamFull && !TutorialContext.IsActive;
            }
        }
        else
        {
            _deployToggleBtn.gameObject.SetActive(false);
            _configureBtn.gameObject.SetActive(false);
            _gachaBtn.gameObject.SetActive(true);
        }
    }

    public static bool MatchesClassFilter(int primaryClassId, RosterClassFilter filter)
    {
        return filter switch
        {
            RosterClassFilter.All      => true,
            RosterClassFilter.Tank     => primaryClassId == 2,
            RosterClassFilter.Warrior  => primaryClassId == 3 || primaryClassId == 7,
            RosterClassFilter.Assassin => primaryClassId == 1,
            RosterClassFilter.Archer   => primaryClassId == 4,
            RosterClassFilter.Support  => primaryClassId == 5 || primaryClassId == 6,
            _                          => true
        };
    }

    // -------------------------------------------------------
    // 1. Back Button (High-Contrast Wood & Gold)
    // -------------------------------------------------------

    private void PolishBackButton(Transform canvasRoot)
    {
        Transform backTf = canvasRoot.Find("BackToMenuButton");
        if (backTf == null)
            return;

        var rt = backTf.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.localScale = Vector3.one; // 7_UnitList had 0.535x scale on BackToMenuButton
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot     = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(32f, -20f);
            rt.sizeDelta = new Vector2(178f, 54f);
        }

        // Remove duplicate Button components if present (7_UnitList had 2 Button components)
        var buttons = backTf.GetComponents<Button>();
        for (int i = 1; i < buttons.Length; i++)
            Destroy(buttons[i]);
        if (buttons.Length > 0 && buttons[0] != null)
        {
            // Clear legacy SpriteSwap transition so hovering/clicking Back never reverts to old oval arrow sprite
            buttons[0].transition = Selectable.Transition.ColorTint;
            buttons[0].spriteState = default;
            var cols = buttons[0].colors;
            cols.normalColor = Color.white;
            cols.highlightedColor = new Color(1f, 0.96f, 0.88f, 1f);
            cols.pressedColor = new Color(0.84f, 0.78f, 0.70f, 1f);
            buttons[0].colors = cols;
        }

        var img = backTf.GetComponent<Image>();
        if (img != null)
        {
            if (!PactkeeperUISpriteKit.ApplySilverButton(img, 2.0f))
            {
                img.sprite = null;
                img.color = new Color32(0x2B, 0x1D, 0x14, 0xFA); // rich wood
                var border = backTf.GetOrAddComponent<Outline>();
                border.effectColor = GoldTrimColor;
                border.effectDistance = new Vector2(2.5f, -2.5f);
            }
        }

        // Hide any old raw icon children and replace with crisp "<- Back" label
        for (int i = 0; i < backTf.childCount; i++)
            backTf.GetChild(i).gameObject.SetActive(false);

        var lblObj = new GameObject("BackLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(backTf, false);
        var lrt = lblObj.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(8f, 0f);
        lrt.offsetMax = new Vector2(-8f, 0f);

        var tmp = lblObj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = "Back";
        tmp.fontSize = 25f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = WarmIvoryColor; // #FFF3D6
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        if (tmp.fontSharedMaterial != null)
        {
            _backLabelMat = new Material(tmp.fontSharedMaterial);
            _backLabelMat.EnableKeyword("OUTLINE_ON");
            if (_backLabelMat.HasProperty(ShaderUtilities.ID_OutlineWidth))
                _backLabelMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.22f);
            if (_backLabelMat.HasProperty(ShaderUtilities.ID_OutlineColor))
                _backLabelMat.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(0x18, 0x11, 0x0C, 0xFF));
            tmp.fontMaterial = _backLabelMat;
        }
    }

    // -------------------------------------------------------
    // 2. Top Team Deployment Bar & TEAM: X / 5 Counter
    // -------------------------------------------------------

    private void BuildTeamBarAndCounter(Transform canvasRoot, UnitListManager manager)
    {
        // Counter badge neatly under Back button on top-left
        var badgeObj = new GameObject("TeamCounterBadge", typeof(RectTransform), typeof(Image), typeof(Outline));
        badgeObj.transform.SetParent(canvasRoot, false);
        var brt = badgeObj.GetComponent<RectTransform>();
        brt.anchorMin = new Vector2(0f, 1f);
        brt.anchorMax = new Vector2(0f, 1f);
        brt.pivot     = new Vector2(0f, 1f);
        brt.anchoredPosition = new Vector2(32f, -88f);
        brt.sizeDelta = new Vector2(178f, 46f);

        var bImg = badgeObj.GetComponent<Image>();
        bImg.raycastTarget = false;
        if (!PactkeeperUISpriteKit.ApplyGoldRibbon(bImg, 2.0f))
        {
            bImg.color = DarkWoodPanelColor;
            var bBorder = badgeObj.GetComponent<Outline>();
            bBorder.effectColor = GoldTrimColor;
            bBorder.effectDistance = new Vector2(2f, -2f);
        }

        var txtObj = new GameObject("CounterText", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(badgeObj.transform, false);
        var trt = txtObj.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(8f, 0f);
        trt.offsetMax = new Vector2(-8f, 0f);

        _teamCounterText = txtObj.GetComponent<TextMeshProUGUI>();
        _teamCounterText.font = TMP_Settings.defaultFontAsset;
        _teamCounterText.text = "TEAM: 0 / 5";
        _teamCounterText.fontSize = 21f;
        _teamCounterText.fontStyle = FontStyles.Bold;
        _teamCounterText.color = WarmIvoryColor;
        _teamCounterText.alignment = TextAlignmentOptions.Center;
        _teamCounterText.raycastTarget = false;

        // Subtitle hint below counter
        var hintObj = new GameObject("TeamHintText", typeof(RectTransform), typeof(TextMeshProUGUI));
        hintObj.transform.SetParent(canvasRoot, false);
        var hrt = hintObj.GetComponent<RectTransform>();
        hrt.anchorMin = new Vector2(0f, 1f);
        hrt.anchorMax = new Vector2(0f, 1f);
        hrt.pivot     = new Vector2(0f, 1f);
        hrt.anchoredPosition = new Vector2(32f, -142f);
        hrt.sizeDelta = new Vector2(186f, 70f);

        var hintTmp = hintObj.GetComponent<TextMeshProUGUI>();
        hintTmp.font = TMP_Settings.defaultFontAsset;
        hintTmp.text = "Active Squad\nDrag or click cards to manage";
        hintTmp.fontSize = 14.5f;
        hintTmp.color = CreamTextColor;
        hintTmp.alignment = TextAlignmentOptions.TopLeft;
        hintTmp.raycastTarget = false;

        // Reposition FormationPanel cleanly into top horizontal bar (reset scene's 0.8x scale & replace stretched TeamBg_0 with 9-sliced oak frame)
        Transform formationTf = canvasRoot.Find("FormationPanel");
        _formationPanelTransform = formationTf;
        if (formationTf != null)
        {
            var frt = formationTf.GetComponent<RectTransform>();
            if (frt != null)
            {
                frt.localScale = Vector3.one;
                frt.anchorMin = new Vector2(0f, 1f);
                frt.anchorMax = new Vector2(1f, 1f);
                frt.pivot     = new Vector2(0.5f, 1f);
                frt.offsetMin = new Vector2(236f, -236f);
                frt.offsetMax = new Vector2(-32f, -16f);
            }

            var fBg = formationTf.GetOrAddComponent<Image>();
            fBg.raycastTarget = false;
            if (!PactkeeperUISpriteKit.ApplyModalFrame(fBg, 2.6f))
            {
                fBg.color = new Color32(0x14, 0x0E, 0x0A, 0xD8);
                var fBorder = formationTf.GetOrAddComponent<Outline>();
                fBorder.effectColor = BronzeBorderColor;
                fBorder.effectDistance = new Vector2(2f, -2f);
            }

            var vp = formationTf.Find("Viewport") as RectTransform;
            if (vp != null)
            {
                vp.anchorMin = Vector2.zero;
                vp.anchorMax = Vector2.one;
                vp.offsetMin = new Vector2(28f, 16f);
                vp.offsetMax = new Vector2(-28f, -16f);

                var content = vp.Find("Content") as RectTransform;
                if (content != null)
                {
                    content.anchorMin = Vector2.zero;
                    content.anchorMax = Vector2.one;
                    content.offsetMin = Vector2.zero;
                    content.offsetMax = Vector2.zero;

                    var grid = content.GetComponent<GridLayoutGroup>();
                    if (grid != null)
                    {
                        grid.cellSize = new Vector2(178f, 184f);
                        grid.spacing = new Vector2(28f, 10f);
                        grid.childAlignment = TextAnchor.MiddleCenter;
                        grid.constraint = GridLayoutGroup.Constraint.FixedRowCount;
                        grid.constraintCount = 1;
                    }
                }
            }
        }
    }

    // -------------------------------------------------------
    // 3. Left Column (~59%): Crisp 9-Sliced Parchment Roster Panel
    // -------------------------------------------------------

    private void BuildLeftRosterColumn(Transform canvasRoot, UnitListManager manager)
    {
        Transform listPanelTf = canvasRoot.Find("UnitListPanel");
        _leftListPanelTransform = listPanelTf;
        if (listPanelTf == null)
            return;

        var lrt = listPanelTf.GetComponent<RectTransform>();
        if (lrt != null)
        {
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(0.59f, 1f);
            lrt.pivot     = new Vector2(0.5f, 0.5f);
            lrt.offsetMin = new Vector2(32f, 24f);
            lrt.offsetMax = new Vector2(-10f, -252f);
        }

        // Keep UnitListPanel invisible & raycastable (bench drop zone) so only UnitScroll's crisp 9-sliced parchment frame draws
        var panelBg = listPanelTf.GetOrAddComponent<Image>();
        panelBg.sprite = null;
        panelBg.color = Color.clear;
        panelBg.raycastTarget = true;

        var oldOutline = listPanelTf.GetComponent<Outline>();
        if (oldOutline != null)
            oldOutline.enabled = false;

        // Class Filter Bar intentionally omitted so all reserve units stay cleanly visible at once.
        Transform oldFilter = listPanelTf.Find("ClassFilterBar");
        if (oldFilter != null)
            oldFilter.gameObject.SetActive(false);

        // Replace squished non-9-sliced TeamBg_1 on UnitScroll with crisp 9-sliced chunky pixel-art parchment frame
        Transform scrollTf = listPanelTf.Find("UnitScroll");
        if (scrollTf != null)
        {
            var srt = scrollTf.GetComponent<RectTransform>();
            if (srt != null)
            {
                // CRITICAL: Reset 7_UnitList's baked 1.2255x horizontal scale that clipped & distorted cards!
                srt.localScale = Vector3.one;
                srt.anchorMin = Vector2.zero;
                srt.anchorMax = Vector2.one;
                srt.offsetMin = Vector2.zero;
                srt.offsetMax = Vector2.zero;
            }

            var scrollImg = scrollTf.GetComponent<Image>();
            if (scrollImg != null)
            {
                PactkeeperUISpriteKit.ApplyParchmentPanel(scrollImg, 2.4f);
            }

            // Pad Viewport cleanly INSIDE the chunky wooden rails so cards never overlap the frame border!
            var vp = scrollTf.Find("Viewport") as RectTransform;
            if (vp != null)
            {
                vp.localScale = Vector3.one;
                vp.anchorMin = Vector2.zero;
                vp.anchorMax = Vector2.one;
                vp.offsetMin = new Vector2(32f, 30f);
                vp.offsetMax = new Vector2(-32f, -30f);
            }

            if (manager.unitListContainer != null)
            {
                if (manager.unitListContainer is RectTransform crt)
                {
                    crt.localScale = Vector3.one;
                    crt.anchorMin = new Vector2(0f, 1f);
                    crt.anchorMax = new Vector2(1f, 1f);
                    crt.pivot     = new Vector2(0.5f, 1f);
                    crt.anchoredPosition = Vector2.zero;
                }

                var contentGrid = manager.unitListContainer.GetComponent<GridLayoutGroup>();
                if (contentGrid != null)
                {
                    contentGrid.cellSize = new Vector2(216f, 244f);
                    contentGrid.spacing = new Vector2(18f, 18f);
                    contentGrid.padding = new RectOffset(14, 14, 10, 14);
                    contentGrid.childAlignment = TextAnchor.UpperLeft;
                    contentGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                    contentGrid.constraintCount = 4;
                }
            }
        }
    }

    private void CreateFilterTab(Transform parent, RosterClassFilter filter, string label)
    {
        var tabObj = new GameObject($"Filter_{label}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
        tabObj.transform.SetParent(parent, false);

        var bg = tabObj.GetComponent<Image>();
        bg.color = FilterInactiveBg;

        var border = tabObj.GetComponent<Outline>();
        border.effectColor = BronzeBorderColor;
        border.effectDistance = new Vector2(1.5f, -1.5f);

        var btn = tabObj.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(() => SetActiveFilter(filter, notify: true));

        var txtObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(tabObj.transform, false);
        var trt = txtObj.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(4f, 0f);
        trt.offsetMax = new Vector2(-4f, 0f);

        var tmp = txtObj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = label;
        tmp.fontSize = 19f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = CreamTextColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        _filterButtons[filter] = btn;
        _filterBgImages[filter] = bg;
        _filterLabels[filter] = tmp;
    }

    // -------------------------------------------------------
    // 4. Right Column (~40%): Unit Quick-Preview Panel
    // -------------------------------------------------------

    private void BuildRightPreviewPanel(Transform canvasRoot)
    {
        // Load Inspector-editable pixel-art Prefab first
        var prefab = Resources.Load<UnitListPreviewPanelView>(UnitListPreviewPanelView.ResourcePrefabPath);
        if (prefab != null)
        {
            var view = Instantiate(prefab, canvasRoot);
            view.name = "UnitQuickPreviewPanel";
            var vrt = view.GetComponent<RectTransform>();
            if (vrt != null)
                vrt.localScale = Vector3.one;

            _previewRoot = view.gameObject;
            _previewPortrait = view.PortraitImage;
            if (_previewPortrait != null)
                _previewPortrait.enabled = false;
            _previewLockOverlay = view.LockOverlay;
            if (view.LockIconImage != null)
                view.LockIconImage.sprite = UnitContainer.GetOrCreatePixelLockSprite();
            _previewQuickRemoveBtn = null;
            _previewClassBadgeBorder = null;
            _previewClassBadgeText = null;
            _previewNameText = view.NameText;
            _previewRoleTagText = view.RoleTagText;

            _hpBar    = new StatBarView { valueText = view.HpValueText };
            _speedBar = new StatBarView { valueText = view.SpeedValueText };
            _spBar    = new StatBarView { valueText = view.SpValueText };

            _passiveTitleText = view.PassiveTitleText;
            _passiveDescText = view.PassiveDescText;

            _deployToggleBtn = view.DeployToggleButton;
            _deployToggleBg = view.DeployToggleBg;
            _deployToggleLabel = view.DeployToggleLabel;
            if (_deployToggleBtn != null)
                _deployToggleBtn.onClick.AddListener(() => OnDeployOrRemoveClicked?.Invoke());

            _configureBtn = view.ConfigureButton;
            if (_configureBtn != null)
                _configureBtn.onClick.AddListener(() => OnConfigureClicked?.Invoke());

            _gachaBtn = view.GachaButton;
            if (_gachaBtn != null)
            {
                _gachaBtn.onClick.AddListener(() => OnObtainInGachaClicked?.Invoke());
                _gachaBtn.gameObject.SetActive(false);
            }
            return;
        }

        // Fallback if prefab is missing
        _previewRoot = new GameObject("UnitQuickPreviewPanel", typeof(RectTransform), typeof(Image), typeof(Outline));
        _previewRoot.transform.SetParent(canvasRoot, false);

        var prt = _previewRoot.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0.59f, 0f);
        prt.anchorMax = new Vector2(1f, 1f);
        prt.pivot     = new Vector2(0.5f, 0.5f);
        prt.offsetMin = new Vector2(10f, 24f);
        prt.offsetMax = new Vector2(-32f, -252f);

        var bg = _previewRoot.GetComponent<Image>();
        bg.raycastTarget = false;
        if (!PactkeeperUISpriteKit.ApplyModalFrame(bg, 2.4f))
        {
            bg.color = DarkCardBgColor;
            var border = _previewRoot.GetComponent<Outline>();
            border.effectColor = GoldTrimColor;
            border.effectDistance = new Vector2(2.5f, -2.5f);
        }

        // --- A. Pedestal Stage (padded cleanly inside carved oak rails of UI_ModalFrame_DarkWood) ---
        var stageObj = new GameObject("PreviewStage", typeof(RectTransform), typeof(Image));
        stageObj.transform.SetParent(_previewRoot.transform, false);
        var srt = stageObj.GetComponent<RectTransform>();
        srt.anchorMin = new Vector2(0f, 1f);
        srt.anchorMax = new Vector2(1f, 1f);
        srt.pivot     = new Vector2(0.5f, 1f);
        srt.offsetMin = new Vector2(36f, -264f);
        srt.offsetMax = new Vector2(-36f, -34f);

        var stageBg = stageObj.GetComponent<Image>();
        stageBg.color = new Color32(0x13, 0x0E, 0x0B, 0xF0);
        stageBg.raycastTarget = false;

        // Subtle stone/gold radial pedestal underneath the unit
        var pedObj = new GameObject("PedestalGlow", typeof(RectTransform), typeof(Image));
        pedObj.transform.SetParent(stageObj.transform, false);
        var pedRt = pedObj.GetComponent<RectTransform>();
        pedRt.anchorMin = new Vector2(0.5f, 0f);
        pedRt.anchorMax = new Vector2(0.5f, 0f);
        pedRt.pivot     = new Vector2(0.5f, 0f);
        pedRt.anchoredPosition = new Vector2(0f, 14f);
        pedRt.sizeDelta = new Vector2(260f, 52f);

        var pedImg = pedObj.GetComponent<Image>();
        pedImg.sprite = GetOrCreatePedestalSprite();
        pedImg.color = new Color32(0xD4, 0xAF, 0x5A, 0x85);
        pedImg.raycastTarget = false;

        // Large crisp Point-filtered unit sprite
        var portObj = new GameObject("PreviewPortrait", typeof(RectTransform), typeof(Image));
        portObj.transform.SetParent(stageObj.transform, false);
        var portRt = portObj.GetComponent<RectTransform>();
        portRt.anchorMin = new Vector2(0.5f, 0.5f);
        portRt.anchorMax = new Vector2(0.5f, 0.5f);
        portRt.pivot     = new Vector2(0.5f, 0.5f);
        portRt.anchoredPosition = new Vector2(0f, 8f);
        portRt.sizeDelta = new Vector2(192f, 192f);

        _previewPortrait = portObj.GetComponent<Image>();
        _previewPortrait.preserveAspect = true;
        _previewPortrait.raycastTarget = false;
        _previewPortrait.enabled = false; // Prevent white square flash before data loads

        // Lock overlay for locked units
        _previewLockOverlay = new GameObject("PreviewLockBadge", typeof(RectTransform), typeof(Image), typeof(Outline));
        _previewLockOverlay.transform.SetParent(stageObj.transform, false);
        var lbrt = _previewLockOverlay.GetComponent<RectTransform>();
        lbrt.anchorMin = new Vector2(0.5f, 0.5f);
        lbrt.anchorMax = new Vector2(0.5f, 0.5f);
        lbrt.sizeDelta = new Vector2(54f, 54f);
        var lbg = _previewLockOverlay.GetComponent<Image>();
        lbg.color = new Color32(0x16, 0x13, 0x1D, 0xE6);
        lbg.raycastTarget = false;
        var lborder = _previewLockOverlay.GetComponent<Outline>();
        lborder.effectColor = new Color32(0x9E, 0x94, 0xB0, 0xFF);
        lborder.effectDistance = new Vector2(2f, -2f);

        var lIconObj = new GameObject("LockIcon", typeof(RectTransform), typeof(Image));
        lIconObj.transform.SetParent(_previewLockOverlay.transform, false);
        var lirt = lIconObj.GetComponent<RectTransform>();
        lirt.anchorMin = new Vector2(0.5f, 0.5f);
        lirt.anchorMax = new Vector2(0.5f, 0.5f);
        lirt.sizeDelta = new Vector2(30f, 30f);
        var lIconImg = lIconObj.GetComponent<Image>();
        lIconImg.sprite = UnitContainer.GetOrCreatePixelLockSprite();
        lIconImg.color = new Color32(0xD4, 0xCE, 0xE0, 0xFF);
        lIconImg.preserveAspect = true;
        lIconImg.raycastTarget = false;
        _previewLockOverlay.SetActive(false);

        // Keep preview stage clean (bottom "Remove from Team" CTA already handles unassign cleanly)
        _previewQuickRemoveBtn = null;

        // --- B. Identity Row (Name + Role Tag) ---
        var headerRow = new GameObject("IdentityRow", typeof(RectTransform));
        headerRow.transform.SetParent(_previewRoot.transform, false);
        var hrt = headerRow.GetComponent<RectTransform>();
        hrt.anchorMin = new Vector2(0f, 1f);
        hrt.anchorMax = new Vector2(1f, 1f);
        hrt.pivot     = new Vector2(0.5f, 1f);
        hrt.offsetMin = new Vector2(36f, -342f);
        hrt.offsetMax = new Vector2(-36f, -274f);

        // Redundant 3-letter class pill intentionally omitted (Role Tag already states class & role clearly).
        _previewClassBadgeBorder = null;
        _previewClassBadgeText = null;

        // Unit Name
        var nameObj = new GameObject("PreviewName", typeof(RectTransform), typeof(TextMeshProUGUI));
        nameObj.transform.SetParent(headerRow.transform, false);
        var nrt = nameObj.GetComponent<RectTransform>();
        nrt.anchorMin = new Vector2(0f, 0.45f);
        nrt.anchorMax = new Vector2(1f, 1f);
        nrt.offsetMin = Vector2.zero;
        nrt.offsetMax = Vector2.zero;
        _previewNameText = nameObj.GetComponent<TextMeshProUGUI>();
        _previewNameText.font = TMP_Settings.defaultFontAsset;
        _previewNameText.fontSize = 31f;
        _previewNameText.fontStyle = FontStyles.Bold;
        _previewNameText.color = WarmIvoryColor;
        _previewNameText.alignment = TextAlignmentOptions.MidlineLeft;
        _previewNameText.raycastTarget = false;

        // Role Tag
        var roleObj = new GameObject("PreviewRoleTag", typeof(RectTransform), typeof(TextMeshProUGUI));
        roleObj.transform.SetParent(headerRow.transform, false);
        var rrt = roleObj.GetComponent<RectTransform>();
        rrt.anchorMin = new Vector2(0f, 0f);
        rrt.anchorMax = new Vector2(1f, 0.45f);
        rrt.offsetMin = Vector2.zero;
        rrt.offsetMax = Vector2.zero;
        _previewRoleTagText = roleObj.GetComponent<TextMeshProUGUI>();
        _previewRoleTagText.font = TMP_Settings.defaultFontAsset;
        _previewRoleTagText.fontSize = 17.5f;
        _previewRoleTagText.color = GoldBrightColor;
        _previewRoleTagText.alignment = TextAlignmentOptions.MidlineLeft;
        _previewRoleTagText.raycastTarget = false;

        // --- C. Numeric Tactical Stat Chips (HP, SPEED, SP — exact values, no misleading progress bars) ---
        var statsBox = new GameObject("StatsSection", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        statsBox.transform.SetParent(_previewRoot.transform, false);
        var stRt = statsBox.GetComponent<RectTransform>();
        stRt.anchorMin = new Vector2(0f, 1f);
        stRt.anchorMax = new Vector2(1f, 1f);
        stRt.pivot     = new Vector2(0.5f, 1f);
        stRt.offsetMin = new Vector2(36f, -456f);
        stRt.offsetMax = new Vector2(-36f, -356f);

        var stHlg = statsBox.GetComponent<HorizontalLayoutGroup>();
        stHlg.spacing = 12f;
        stHlg.childControlWidth = true;
        stHlg.childControlHeight = true;
        stHlg.childForceExpandWidth = true;
        stHlg.childForceExpandHeight = true;

        _hpBar    = CreateStatBarRow(statsBox.transform, "HP",    HpBarColor);
        _speedBar = CreateStatBarRow(statsBox.transform, "SPEED", SpeedBarColor);
        _spBar    = CreateStatBarRow(statsBox.transform, "SP",    SpBarColor);

        // --- D. Highlighted Passive Ability Box ---
        var passiveBox = new GameObject("PassiveBox", typeof(RectTransform), typeof(Image), typeof(Outline));
        passiveBox.transform.SetParent(_previewRoot.transform, false);
        var pbrt = passiveBox.GetComponent<RectTransform>();
        pbrt.anchorMin = new Vector2(0f, 0f);
        pbrt.anchorMax = new Vector2(1f, 1f);
        pbrt.offsetMin = new Vector2(36f, 110f);
        pbrt.offsetMax = new Vector2(-36f, -472f);

        var pBg = passiveBox.GetComponent<Image>();
        pBg.color = DarkParchmentInset;
        pBg.raycastTarget = false;

        var pBorder = passiveBox.GetComponent<Outline>();
        pBorder.effectColor = new Color32(0x8A, 0x6B, 0x3D, 0xB8);
        pBorder.effectDistance = new Vector2(1.5f, -1.5f);

        // Left Gold Accent Bar
        var accentObj = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
        accentObj.transform.SetParent(passiveBox.transform, false);
        var art = accentObj.GetComponent<RectTransform>();
        art.anchorMin = new Vector2(0f, 0f);
        art.anchorMax = new Vector2(0f, 1f);
        art.pivot     = new Vector2(0f, 0.5f);
        art.sizeDelta = new Vector2(5f, 0f);
        var aImg = accentObj.GetComponent<Image>();
        aImg.color = GoldActiveColor;
        aImg.raycastTarget = false;

        var pTitleObj = new GameObject("PassiveTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
        pTitleObj.transform.SetParent(passiveBox.transform, false);
        var ptRt = pTitleObj.GetComponent<RectTransform>();
        ptRt.anchorMin = new Vector2(0f, 1f);
        ptRt.anchorMax = new Vector2(1f, 1f);
        ptRt.pivot     = new Vector2(0.5f, 1f);
        ptRt.offsetMin = new Vector2(18f, -40f);
        ptRt.offsetMax = new Vector2(-14f, -10f);

        _passiveTitleText = pTitleObj.GetComponent<TextMeshProUGUI>();
        _passiveTitleText.font = TMP_Settings.defaultFontAsset;
        _passiveTitleText.fontSize = 19f;
        _passiveTitleText.fontStyle = FontStyles.Bold;
        _passiveTitleText.color = GoldBrightColor;
        _passiveTitleText.alignment = TextAlignmentOptions.MidlineLeft;
        _passiveTitleText.raycastTarget = false;

        var pDescObj = new GameObject("PassiveDesc", typeof(RectTransform), typeof(TextMeshProUGUI));
        pDescObj.transform.SetParent(passiveBox.transform, false);
        var pdRt = pDescObj.GetComponent<RectTransform>();
        pdRt.anchorMin = new Vector2(0f, 0f);
        pdRt.anchorMax = new Vector2(1f, 1f);
        pdRt.offsetMin = new Vector2(18f, 12f);
        pdRt.offsetMax = new Vector2(-16f, -44f);

        _passiveDescText = pDescObj.GetComponent<TextMeshProUGUI>();
        _passiveDescText.font = TMP_Settings.defaultFontAsset;
        _passiveDescText.fontSize = 18f;
        _passiveDescText.color = WarmIvoryColor;
        _passiveDescText.alignment = TextAlignmentOptions.TopLeft;
        _passiveDescText.textWrappingMode = TextWrappingModes.Normal;
        _passiveDescText.enableAutoSizing = true;
        _passiveDescText.fontSizeMin = 14f;
        _passiveDescText.fontSizeMax = 19f;
        _passiveDescText.raycastTarget = false;

        // --- E. Bottom Action Bar ---
        var btnBar = new GameObject("PreviewActionBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        btnBar.transform.SetParent(_previewRoot.transform, false);
        var bbrt = btnBar.GetComponent<RectTransform>();
        bbrt.anchorMin = new Vector2(0f, 0f);
        bbrt.anchorMax = new Vector2(1f, 0f);
        bbrt.pivot     = new Vector2(0.5f, 0f);
        bbrt.offsetMin = new Vector2(36f, 34f);
        bbrt.offsetMax = new Vector2(-36f, 94f);

        var bHlg = btnBar.GetComponent<HorizontalLayoutGroup>();
        bHlg.spacing = 14f;
        bHlg.childControlWidth = true;
        bHlg.childControlHeight = true;
        bHlg.childForceExpandWidth = true;
        bHlg.childForceExpandHeight = true;

        _deployToggleBtn = CreateActionButton(
            btnBar.transform, "DeployToggleBtn", "Deploy to Team",
            DeployBtnBg, GoldTrimColor, 21f, out _deployToggleBg, out _deployToggleLabel);
        _deployToggleBtn.onClick.AddListener(() => OnDeployOrRemoveClicked?.Invoke());

        _configureBtn = CreateActionButton(
            btnBar.transform, "ConfigureUnitBtn", "Configure Unit",
            ConfigGoldBtnBg, GoldBrightColor, 22f, out _, out _);
        _configureBtn.onClick.AddListener(() => OnConfigureClicked?.Invoke());

        _gachaBtn = CreateActionButton(
            btnBar.transform, "ObtainInGachaBtn", "Obtain in Gacha",
            ConfigGoldBtnBg, GoldBrightColor, 23f, out _, out _);
        _gachaBtn.onClick.AddListener(() => OnObtainInGachaClicked?.Invoke());
        _gachaBtn.gameObject.SetActive(false);
    }

    private StatBarView CreateStatBarRow(Transform parent, string label, Color32 accentColor)
    {
        var chip = new GameObject($"StatChip_{label}", typeof(RectTransform), typeof(Image), typeof(Outline));
        chip.transform.SetParent(parent, false);

        var chipBg = chip.GetComponent<Image>();
        chipBg.color = DarkParchmentInset;
        chipBg.raycastTarget = false;

        var chipBorder = chip.GetComponent<Outline>();
        chipBorder.effectColor = new Color32(0x8A, 0x6B, 0x3D, 0xC4);
        chipBorder.effectDistance = new Vector2(1.5f, -1.5f);

        // Crisp 4px color-coded top accent strip
        var topAccent = new GameObject("Accent", typeof(RectTransform), typeof(Image));
        topAccent.transform.SetParent(chip.transform, false);
        var aRt = topAccent.GetComponent<RectTransform>();
        aRt.anchorMin = new Vector2(0f, 1f);
        aRt.anchorMax = new Vector2(1f, 1f);
        aRt.pivot     = new Vector2(0.5f, 1f);
        aRt.sizeDelta = new Vector2(0f, 4f);
        var aImg = topAccent.GetComponent<Image>();
        aImg.color = accentColor;
        aImg.raycastTarget = false;

        // Uppercase stat label near top
        var lblObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(chip.transform, false);
        var lrt = lblObj.GetComponent<RectTransform>();
        lrt.anchorMin = new Vector2(0f, 0.56f);
        lrt.anchorMax = new Vector2(1f, 0.94f);
        lrt.offsetMin = new Vector2(6f, 0f);
        lrt.offsetMax = new Vector2(-6f, -4f);

        var lTmp = lblObj.GetComponent<TextMeshProUGUI>();
        lTmp.font = TMP_Settings.defaultFontAsset;
        lTmp.text = label;
        lTmp.fontSize = 16.5f;
        lTmp.fontStyle = FontStyles.Bold;
        lTmp.color = accentColor;
        lTmp.alignment = TextAlignmentOptions.Center;
        lTmp.raycastTarget = false;

        // Large exact numeric value centered in bottom half (no arbitrary max bar!)
        var valObj = new GameObject("Value", typeof(RectTransform), typeof(TextMeshProUGUI));
        valObj.transform.SetParent(chip.transform, false);
        var vrt = valObj.GetComponent<RectTransform>();
        vrt.anchorMin = new Vector2(0f, 0.06f);
        vrt.anchorMax = new Vector2(1f, 0.58f);
        vrt.offsetMin = new Vector2(6f, 0f);
        vrt.offsetMax = new Vector2(-6f, 0f);

        var vTmp = valObj.GetComponent<TextMeshProUGUI>();
        vTmp.font = TMP_Settings.defaultFontAsset;
        vTmp.text = "0";
        vTmp.fontSize = 27f;
        vTmp.fontStyle = FontStyles.Bold;
        vTmp.enableAutoSizing = true;
        vTmp.fontSizeMin = 17f;
        vTmp.fontSizeMax = 27f;
        vTmp.color = WarmIvoryColor;
        vTmp.alignment = TextAlignmentOptions.Center;
        vTmp.raycastTarget = false;

        return new StatBarView { fillImage = null, valueText = vTmp };
    }

    private static void UpdateStatBar(StatBarView bar, int value, int bonus, float maxReference)
    {
        if (bar.valueText != null)
        {
            if (bonus > 0)
                bar.valueText.text = $"{value} <size=74%><color=#76E693>(+{bonus})</color></size>";
            else if (bonus < 0)
                bar.valueText.text = $"{value} <size=74%><color=#FF7B7B>({bonus})</color></size>";
            else
                bar.valueText.text = value.ToString();
        }
    }

    private static Button CreateActionButton(
        Transform parent, string name, string text,
        Color32 bgColor, Color32 borderColor, float fontSize,
        out Image bgImg, out TextMeshProUGUI labelTmp)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
        obj.transform.SetParent(parent, false);

        bgImg = obj.GetComponent<Image>();
        bool isGoldCta = borderColor.Equals(GoldBrightColor);
        bool applied = isGoldCta
            ? PactkeeperUISpriteKit.ApplyGoldButton(bgImg, 2.0f)
            : PactkeeperUISpriteKit.ApplySilverButton(bgImg, 2.0f);
        if (!applied)
        {
            bgImg.color = bgColor;
            var border = obj.GetComponent<Outline>();
            border.effectColor = borderColor;
            border.effectDistance = new Vector2(2f, -2f);
        }

        var btn = obj.GetComponent<Button>();
        btn.targetGraphic = bgImg;

        var lblObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(obj.transform, false);
        var lrt = lblObj.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(8f, 0f);
        lrt.offsetMax = new Vector2(-8f, 0f);

        labelTmp = lblObj.GetComponent<TextMeshProUGUI>();
        labelTmp.font = TMP_Settings.defaultFontAsset;
        labelTmp.text = text;
        labelTmp.fontSize = fontSize;
        labelTmp.fontStyle = FontStyles.Bold;
        labelTmp.color = WarmIvoryColor;
        labelTmp.alignment = TextAlignmentOptions.Center;
        labelTmp.raycastTarget = false;

        return btn;
    }

    private static Sprite GetOrCreatePedestalSprite()
    {
        if (_pedestalGlowSprite != null) return _pedestalGlowSprite;

        const int w = 64;
        const int h = 16;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        var pixels = new Color32[w * h];
        float cx = (w - 1) * 0.5f;
        float cy = (h - 1) * 0.5f;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float nx = (x - cx) / cx;
                float ny = (y - cy) / cy;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                float alpha = d <= 1f ? Mathf.Pow(1f - d, 1.35f) : 0f;
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        _pedestalGlowSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
        return _pedestalGlowSprite;
    }
}
