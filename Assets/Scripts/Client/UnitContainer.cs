using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class UnitContainer : MonoBehaviour
{
    private static readonly Color32 SilhouetteTint      = new Color32(20, 20, 26, 230);    // Color(0.08, 0.08, 0.10, 0.90)
    private static readonly Color32 LockedFrameTint     = new Color32(48, 45, 56, 235);
    private static readonly Color32 GoldSelectionColor  = new Color32(0xF5, 0xD2, 0x7A, 0xFF);
    private static readonly Color32 DeployedBgColor     = new Color32(0x18, 0x45, 0x26, 0xF2);
    private static readonly Color32 DeployedBorderColor = new Color32(0x76, 0xE6, 0x93, 0xFF);
    private static readonly Color32 DeployedTextColor   = new Color32(0xE8, 0xFF, 0xB8, 0xFF);
    private static readonly Color32 LockedTagBgColor    = new Color32(0x17, 0x15, 0x1E, 0xEC);
    private static readonly Color32 LockedTagTextColor  = new Color32(0xB4, 0xAE, 0xC2, 0xFF);
    private static readonly Color32 EmptyHintColor      = new Color32(0xC8, 0xB5, 0x8E, 0xFF);
    private static readonly Color32 EmptyPlusColor      = new Color32(0xD4, 0xAF, 0x5A, 0xE6);

    private static Sprite _dashedGoldFrameSprite;
    private static Sprite _pixelLockSprite;

    [Header("Config")]
    public bool isFormationSlot = false;
    public int slotIndex = -1; // only for formation slots

    [Header("UI")]
    [SerializeField] private Image fullFrameImg;
    [SerializeField] private Image halfFrameImg;
    [SerializeField] private Image unitImage;
    [SerializeField] private TextMeshProUGUI unitNameText;
    [Header("State Panels")]
    [SerializeField] private GameObject defaultPanel;
    [SerializeField] private GameObject emptySlotStatePanel;

    public string ownedUnitId { get; private set; } = string.Empty;
    public int uId { get; private set; } = -1;
    public int primaryClassId { get; private set; } = 0;
    public bool isLocked { get; private set; } = false;
    public bool isEmpty => !isLocked && string.IsNullOrEmpty(ownedUnitId);

    public bool suppressNextClick;

    private UnitListStateMachine sm;
    private float _idlePhaseOffset;
    private bool _isCardSelected;
    private bool _emptySlotStyled;

    // Runtime visual decorations (zero prefab breaks, raycastTarget = false)
    private GameObject _selectionGlowObj;
    private GameObject _deployedRibbonObj;
    private GameObject _classBadgeObj;
    private Image _classBadgeBg;
    private Outline _classBadgeBorder;
    private TextMeshProUGUI _classBadgeLabel;
    private GameObject _miniStatStripObj;
    private TextMeshProUGUI _miniStatText;
    private GameObject _lockedOverlayObj;
    private GameObject _cardNameBackdropObj;
    private TextMeshProUGUI _cardNameLabel;

    public UnitListStateMachine StateMachine => sm;
    public GameObject DefaultPanel => defaultPanel;
    public GameObject EmptySlotStatePanel => emptySlotStatePanel;
    public GameObject MainFrameObject => fullFrameImg != null ? fullFrameImg.gameObject : gameObject;
    public Image UnitPortraitImage => unitImage;

    void Awake()
    {
        _idlePhaseOffset = Random.Range(0f, Mathf.PI * 2f);
        if (unitImage != null)
            unitImage.preserveAspect = true;
    }

    void OnDisable()
    {
        if (unitImage != null)
            unitImage.rectTransform.localScale = Vector3.one;
    }

    void Update()
    {
        // Subtle breathing idle scale on owned unit cards
        if (unitImage != null && !isEmpty && !isLocked && unitImage.sprite != null && unitImage.gameObject.activeInHierarchy)
        {
            float pulse = 1.0f + 0.025f * Mathf.Sin(Time.unscaledTime * 2.4f + _idlePhaseOffset);
            unitImage.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
        }
    }

    public void Init(UnitListStateMachine stateMachine)
    {
        sm = stateMachine;
    }

    public void Setup(string ownedUnitId, int uId, Sprite portrait, string unitName, Sprite fullFrame = null, Sprite halfFrame = null, bool isFormationSlot = true)
    {
        this.isLocked = false;
        this.ownedUnitId = ownedUnitId;
        this.uId = uId;
        this.isFormationSlot = isFormationSlot;

        string cleanName = UnitPrefabRegistry.NormalizeUnitDisplayName(unitName);

        if (unitImage != null)
        {
            unitImage.sprite = portrait;
            unitImage.color = Color.white;
            unitImage.preserveAspect = true;
            unitImage.enabled = portrait != null;
            unitImage.rectTransform.localScale = Vector3.one;
        }
        if (unitNameText != null)
            unitNameText.text = cleanName;

        if (fullFrameImg != null)
        {
            fullFrameImg.enabled = true;
            fullFrameImg.color = Color.white;
            if (fullFrame != null)
                fullFrameImg.sprite = fullFrame;
        }
        if (halfFrame != null && halfFrameImg != null)
        {
            halfFrameImg.gameObject.SetActive(true);
            halfFrameImg.sprite = halfFrame;
            halfFrameImg.color = Color.white;
        }
        else if (halfFrameImg != null)
        {
            halfFrameImg.gameObject.SetActive(false);
        }

        if (_lockedOverlayObj != null) _lockedOverlayObj.SetActive(false);
        EnsureEmptySlotStyled();
        ShowDefault();
    }

    public void SetupLocked(int uId, int classId, Sprite portrait, string unitName, Sprite fullFrame = null)
    {
        this.isLocked = true;
        this.ownedUnitId = string.Empty;
        this.uId = uId;
        this.primaryClassId = classId;
        this.isFormationSlot = false;

        string cleanName = UnitPrefabRegistry.NormalizeUnitDisplayName(unitName);

        if (unitImage != null)
        {
            unitImage.sprite = portrait;
            unitImage.color = SilhouetteTint;
            unitImage.preserveAspect = true;
            unitImage.enabled = portrait != null;
            unitImage.rectTransform.localScale = Vector3.one;
        }

        if (fullFrameImg != null)
        {
            fullFrameImg.enabled = true;
            if (fullFrame != null) fullFrameImg.sprite = fullFrame;
            fullFrameImg.color = LockedFrameTint;
        }
        if (halfFrameImg != null)
            halfFrameImg.gameObject.SetActive(false);

        if (unitNameText != null)
            unitNameText.text = cleanName;

        SetPanel(defaultPanel, true);
        SetPanel(emptySlotStatePanel, false);

        SetDeployedRibbon(false);
        ConfigureClassBadge(classId);
        EnsureDarkNamePlate(cleanName, isLockedCard: true);
        if (_miniStatStripObj != null) _miniStatStripObj.SetActive(false);
        EnsureLockedOverlay();
        if (_lockedOverlayObj != null) _lockedOverlayObj.SetActive(true);
    }

    public void ConfigureRosterVisuals(int classId, int hp, int speed, bool isDeployed, string displayName)
    {
        primaryClassId = classId;
        ConfigureClassBadge(classId);
        SetDeployedRibbon(isDeployed);
        EnsureDarkNamePlate(UnitPrefabRegistry.NormalizeUnitDisplayName(displayName), isLockedCard: false);

        if (!isFormationSlot && !isLocked && hp > 0)
            ConfigureMiniStatStrip(hp, speed);
        else if (_miniStatStripObj != null)
            _miniStatStripObj.SetActive(false);
    }

    public void SetDeployedRibbon(bool deployed)
    {
        // Deployed units now live exclusively in the top Team Bar — keep cards clean with no top-right ribbon.
        if (_deployedRibbonObj != null)
            _deployedRibbonObj.SetActive(false);
    }

    public void SetCardSelected(bool selected)
    {
        _isCardSelected = selected;
        // Keep clicked unit cards clean without a yellow rectangular selection box
        if (_selectionGlowObj != null)
            _selectionGlowObj.SetActive(false);
    }

    public void SetTint(Color tintColor)
    {
        if (isLocked) return;
        if (fullFrameImg != null) fullFrameImg.color = tintColor;
        if (halfFrameImg != null) halfFrameImg.color = tintColor;
        if (unitImage != null) unitImage.color = tintColor;
    }

    public void SetEmpty()
    {
        isLocked = false;
        ownedUnitId = string.Empty;
        uId = -1;
        primaryClassId = 0;

        if (unitImage != null)
        {
            unitImage.sprite = null;
            unitImage.enabled = false;
            unitImage.rectTransform.localScale = Vector3.one;
        }
        // Hide any previous unit's class frame so nothing bleeds behind UI_Slot_EmptyUnit!
        if (fullFrameImg != null) fullFrameImg.enabled = false;
        if (halfFrameImg != null) halfFrameImg.gameObject.SetActive(false);
        if (unitNameText != null) unitNameText.text = string.Empty;
        if (_classBadgeObj != null) _classBadgeObj.SetActive(false);
        if (_deployedRibbonObj != null) _deployedRibbonObj.SetActive(false);
        if (_miniStatStripObj != null) _miniStatStripObj.SetActive(false);
        if (_lockedOverlayObj != null) _lockedOverlayObj.SetActive(false);
        if (_cardNameBackdropObj != null) _cardNameBackdropObj.SetActive(false);
        SetCardSelected(false);

        EnsureEmptySlotStyled();
        ShowEmptySlotState();
    }

    // -------------------------------------------------------
    // Display States
    // -------------------------------------------------------

    public void ShowDefault()
    {
        if (isFormationSlot && isEmpty)
        {
            ShowEmptySlotState();
            return;
        }
        SetPanel(defaultPanel, true);
        SetPanel(emptySlotStatePanel, false);
    }

    public void ShowEmptySlotState()
    {
        EnsureEmptySlotStyled();
        if (emptySlotStatePanel == null)
        {
            SetPanel(defaultPanel, true);
            return;
        }
        SetPanel(defaultPanel, false);
        SetPanel(emptySlotStatePanel, true);
    }

    static void SetPanel(GameObject panel, bool active)
    {
        if (panel != null && panel.activeSelf != active)
            panel.SetActive(active);
    }

    // -------------------------------------------------------
    // Procedural Visual Upgrades (Dashed Empty Slot, Badges, Selection Glow)
    // -------------------------------------------------------

    private void EnsureEmptySlotStyled()
    {
        if (_emptySlotStyled || emptySlotStatePanel == null)
            return;
        _emptySlotStyled = true;

        var emptyRt = emptySlotStatePanel.GetComponent<RectTransform>();
        if (emptyRt != null)
        {
            emptyRt.anchorMin = Vector2.zero;
            emptyRt.anchorMax = Vector2.one;
            emptyRt.pivot     = new Vector2(0.5f, 0.5f);
            emptyRt.offsetMin = Vector2.zero;
            emptyRt.offsetMax = Vector2.zero;
            emptyRt.localScale = Vector3.one;
        }

        bool usedCustomEmptySlot = false;
        var img = emptySlotStatePanel.GetComponent<Image>();
        if (img != null)
        {
            img.raycastTarget = true; // Ensure drag-and-drop EventSystem.RaycastAll always hits empty Team Loadout slots!
            usedCustomEmptySlot = PactkeeperUISpriteKit.ApplyEmptyUnitSlot(img);
            if (!usedCustomEmptySlot)
            {
                img.sprite = GetOrCreateDashedGoldFrameSprite();
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1f;
                img.color = Color.white;
            }
        }

        // "+" icon (skip when bespoke UI_Slot_EmptyUnit already has carved gold "+")
        if (!usedCustomEmptySlot)
        {
            var plusObj = new GameObject("EmptyPlus", typeof(RectTransform), typeof(TextMeshProUGUI));
            plusObj.transform.SetParent(emptySlotStatePanel.transform, false);
            var plusRt = plusObj.GetComponent<RectTransform>();
            plusRt.anchorMin = new Vector2(0.5f, 0.5f);
            plusRt.anchorMax = new Vector2(0.5f, 0.5f);
            plusRt.pivot     = new Vector2(0.5f, 0.5f);
            plusRt.anchoredPosition = new Vector2(0f, 16f);
            plusRt.sizeDelta = new Vector2(64f, 64f);

            var plusTmp = plusObj.GetComponent<TextMeshProUGUI>();
            plusTmp.text = "+";
            plusTmp.font = TMP_Settings.defaultFontAsset;
            plusTmp.fontSize = 46f;
            plusTmp.fontStyle = FontStyles.Bold;
            plusTmp.color = EmptyPlusColor;
            plusTmp.alignment = TextAlignmentOptions.Center;
            plusTmp.raycastTarget = false;
        }

        // "Empty Slot" hint label (only show on procedural fallback; bespoke UI_Slot_EmptyUnit already has carved gold "+" cleanly)
        if (!usedCustomEmptySlot)
        {
            var hintObj = new GameObject("EmptyHint", typeof(RectTransform), typeof(TextMeshProUGUI));
            hintObj.transform.SetParent(emptySlotStatePanel.transform, false);
            var hintRt = hintObj.GetComponent<RectTransform>();
            hintRt.anchorMin = new Vector2(0f, 0f);
            hintRt.anchorMax = new Vector2(1f, 0f);
            hintRt.pivot     = new Vector2(0.5f, 0f);
            hintRt.anchoredPosition = new Vector2(0f, 18f);
            hintRt.sizeDelta = new Vector2(-24f, 26f);

            var hintTmp = hintObj.GetComponent<TextMeshProUGUI>();
            hintTmp.text = "Empty Slot";
            hintTmp.font = TMP_Settings.defaultFontAsset;
            hintTmp.fontSize = 17f;
            hintTmp.fontStyle = FontStyles.Bold;
            hintTmp.color = EmptyHintColor;
            hintTmp.alignment = TextAlignmentOptions.Center;
            hintTmp.raycastTarget = false;
        }

        // Hover tooltip for empty deployment slot
        UIHoverTooltipTrigger.Attach(
            emptySlotStatePanel,
            () => new TooltipData
            {
                Title = "Empty Team Slot",
                BadgeText = "TEAM",
                BadgeColor = TooltipData.PassiveBadgeColor,
                BodyText = "Select a unit below to deploy, or drag a unit card here."
            },
            delay: 0.12f);
    }

    private void EnsureDarkNamePlate(string displayName, bool isLockedCard)
    {
        // Hide the legacy inverted NameTag child so we render a crisp upright dark-backed nameplate
        if (unitNameText != null && unitNameText.transform.parent != null && unitNameText.transform.parent != transform)
            unitNameText.transform.parent.gameObject.SetActive(false);

        if (_cardNameBackdropObj == null)
        {
            _cardNameBackdropObj = new GameObject("CardNamePlate", typeof(RectTransform), typeof(Image));
            _cardNameBackdropObj.transform.SetParent(transform, false);
            var rt = _cardNameBackdropObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot     = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 6f);
            rt.sizeDelta = new Vector2(-12f, isFormationSlot ? 32f : 48f);

            var bg = _cardNameBackdropObj.GetComponent<Image>();
            bg.color = new Color32(0x14, 0x0E, 0x0A, 0xE6);
            bg.raycastTarget = false;

            var lblObj = new GameObject("NameLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblObj.transform.SetParent(_cardNameBackdropObj.transform, false);
            var lrt = lblObj.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, isFormationSlot ? 0f : 0.42f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.offsetMin = new Vector2(6f, 0f);
            lrt.offsetMax = new Vector2(-6f, -2f);

            _cardNameLabel = lblObj.GetComponent<TextMeshProUGUI>();
            _cardNameLabel.font = TMP_Settings.defaultFontAsset;
            _cardNameLabel.fontStyle = FontStyles.Bold;
            _cardNameLabel.alignment = TextAlignmentOptions.Center;
            _cardNameLabel.enableAutoSizing = true;
            _cardNameLabel.fontSizeMin = 13f;
            _cardNameLabel.fontSizeMax = isFormationSlot ? 18f : 19f;
            _cardNameLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _cardNameLabel.overflowMode = TextOverflowModes.Ellipsis;
            _cardNameLabel.raycastTarget = false;
        }

        _cardNameBackdropObj.SetActive(true);
        if (_cardNameLabel != null)
        {
            _cardNameLabel.text = string.IsNullOrEmpty(displayName) ? string.Empty : displayName.ToUpperInvariant();
            _cardNameLabel.color = isLockedCard
                ? new Color32(0xA8, 0xA0, 0xB0, 0xFF)
                : new Color32(0xFA, 0xF3, 0xE3, 0xFF);
        }
    }

    private void ConfigureMiniStatStrip(int hp, int speed)
    {
        if (_cardNameBackdropObj == null) return;

        if (_miniStatStripObj == null)
        {
            _miniStatStripObj = new GameObject("MiniStatStrip", typeof(RectTransform), typeof(TextMeshProUGUI));
            _miniStatStripObj.transform.SetParent(_cardNameBackdropObj.transform, false);
            var srt = _miniStatStripObj.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 0f);
            srt.anchorMax = new Vector2(1f, 0.44f);
            srt.offsetMin = new Vector2(6f, 2f);
            srt.offsetMax = new Vector2(-6f, 0f);

            _miniStatText = _miniStatStripObj.GetComponent<TextMeshProUGUI>();
            _miniStatText.font = TMP_Settings.defaultFontAsset;
            _miniStatText.fontSize = 13f;
            _miniStatText.color = new Color32(0xDF, 0xD2, 0xB8, 0xFF);
            _miniStatText.alignment = TextAlignmentOptions.Center;
            _miniStatText.textWrappingMode = TextWrappingModes.NoWrap;
            _miniStatText.raycastTarget = false;
        }

        _miniStatStripObj.SetActive(true);
        _miniStatText.text = $"<color=#FF8888>HP {hp}</color>  -  <color=#FFD275>SPD {speed}</color>";
    }

    private void ConfigureClassBadge(int classId)
    {
        // Unit frames already carry hand-drawn class emblems & border colors (and Quick-Preview shows the badge);
        // keep card corners clean without overlapping redundant top-left text tags.
        if (_classBadgeObj != null)
            _classBadgeObj.SetActive(false);
    }

    private void EnsureDeployedRibbon()
    {
        if (_deployedRibbonObj != null) return;

        _deployedRibbonObj = new GameObject("DeployedRibbon", typeof(RectTransform), typeof(Image), typeof(Outline));
        _deployedRibbonObj.transform.SetParent(transform, false);
        var rt = _deployedRibbonObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot     = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-8f, -8f);
        rt.sizeDelta = new Vector2(88f, 24f);

        var bg = _deployedRibbonObj.GetComponent<Image>();
        bg.raycastTarget = false;
        if (!PactkeeperUISpriteKit.ApplyDeployedRibbon(bg, 0.65f))
        {
            bg.color = DeployedBgColor;
            var border = _deployedRibbonObj.GetComponent<Outline>();
            border.effectColor = DeployedBorderColor;
            border.effectDistance = new Vector2(1.5f, -1.5f);
        }

        var lblObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(_deployedRibbonObj.transform, false);
        var lrt = lblObj.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(3f, 0f);
        lrt.offsetMax = new Vector2(-3f, 0f);

        var tmp = lblObj.GetComponent<TextMeshProUGUI>();
        tmp.text = "DEPLOYED";
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.fontSize = 11.5f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = DeployedTextColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
    }

    private void EnsureLockedOverlay()
    {
        if (_lockedOverlayObj != null) return;

        _lockedOverlayObj = new GameObject("LockedOverlay", typeof(RectTransform));
        _lockedOverlayObj.transform.SetParent(transform, false);
        var rootRt = _lockedOverlayObj.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        // Lock icon badge top-right
        var lockBadge = new GameObject("LockBadge", typeof(RectTransform), typeof(Image), typeof(Outline));
        lockBadge.transform.SetParent(_lockedOverlayObj.transform, false);
        var lbRt = lockBadge.GetComponent<RectTransform>();
        lbRt.anchorMin = new Vector2(1f, 1f);
        lbRt.anchorMax = new Vector2(1f, 1f);
        lbRt.pivot     = new Vector2(1f, 1f);
        lbRt.anchoredPosition = new Vector2(-8f, -8f);
        lbRt.sizeDelta = new Vector2(30f, 30f);

        var lbBg = lockBadge.GetComponent<Image>();
        lbBg.color = LockedTagBgColor;
        lbBg.raycastTarget = false;
        var lbBorder = lockBadge.GetComponent<Outline>();
        lbBorder.effectColor = new Color32(0x7E, 0x78, 0x8F, 0xCC);
        lbBorder.effectDistance = new Vector2(1f, -1f);

        var iconObj = new GameObject("LockIcon", typeof(RectTransform), typeof(Image));
        iconObj.transform.SetParent(lockBadge.transform, false);
        var irt = iconObj.GetComponent<RectTransform>();
        irt.anchorMin = new Vector2(0.5f, 0.5f);
        irt.anchorMax = new Vector2(0.5f, 0.5f);
        irt.sizeDelta = new Vector2(18f, 18f);

        var iconImg = iconObj.GetComponent<Image>();
        iconImg.sprite = GetOrCreatePixelLockSprite();
        iconImg.color = LockedTagTextColor;
        iconImg.preserveAspect = true;
        iconImg.raycastTarget = false;

        // "Locked" pill tucked in bottom of nameplate
        var tagObj = new GameObject("LockedTag", typeof(RectTransform), typeof(TextMeshProUGUI));
        tagObj.transform.SetParent(_lockedOverlayObj.transform, false);
        var trt = tagObj.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0f, 0f);
        trt.anchorMax = new Vector2(1f, 0f);
        trt.pivot     = new Vector2(0.5f, 0f);
        trt.anchoredPosition = new Vector2(0f, 8f);
        trt.sizeDelta = new Vector2(-16f, 20f);

        var tagTmp = tagObj.GetComponent<TextMeshProUGUI>();
        tagTmp.text = "LOCKED";
        tagTmp.font = TMP_Settings.defaultFontAsset;
        tagTmp.fontSize = 12f;
        tagTmp.fontStyle = FontStyles.Bold;
        tagTmp.color = LockedTagTextColor;
        tagTmp.alignment = TextAlignmentOptions.Center;
        tagTmp.raycastTarget = false;
    }

    private void EnsureSelectionGlow()
    {
        if (_selectionGlowObj != null) return;

        _selectionGlowObj = new GameObject("SelectionGlowBorder", typeof(RectTransform), typeof(Image));
        _selectionGlowObj.transform.SetParent(transform, false);
        _selectionGlowObj.transform.SetAsLastSibling();

        var rt = _selectionGlowObj.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(-3f, -3f);
        rt.offsetMax = new Vector2(3f, 3f);

        var img = _selectionGlowObj.GetComponent<Image>();
        img.sprite = GetOrCreateSelectionBorderSprite();
        img.type = Image.Type.Sliced;
        img.color = GoldSelectionColor;
        img.raycastTarget = false;
    }

    public static void GetClassBadgeStyle(int classId, out string shortCode, out Color32 accentColor)
    {
        switch (classId)
        {
            case 1: shortCode = "ASN"; accentColor = new Color32(0xC9, 0x7A, 0xFF, 0xFF); break; // Assassin
            case 2: shortCode = "TNK"; accentColor = new Color32(0x6C, 0xB4, 0xFF, 0xFF); break; // Tank
            case 3: shortCode = "WAR"; accentColor = new Color32(0xFF, 0x8A, 0x65, 0xFF); break; // Warrior
            case 4: shortCode = "ARC"; accentColor = new Color32(0x88, 0xE6, 0x7A, 0xFF); break; // Archer
            case 5: shortCode = "SUP"; accentColor = new Color32(0x5E, 0xE6, 0xD0, 0xFF); break; // Physician / Support
            case 6: shortCode = "SUP"; accentColor = new Color32(0x7B, 0xE8, 0x8B, 0xFF); break; // Druid / Support
            case 7: shortCode = "WAR"; accentColor = new Color32(0xFF, 0x5E, 0x6C, 0xFF); break; // Slayer / Warrior
            default: shortCode = "UNT"; accentColor = new Color32(0xD4, 0xAF, 0x5A, 0xFF); break;
        }
    }

    private static Sprite GetOrCreateDashedGoldFrameSprite()
    {
        if (_dashedGoldFrameSprite != null) return _dashedGoldFrameSprite;

        const int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        var bg     = new Color32(0x18, 0x12, 0x0E, 0xD0); // warm dark translucent
        var gold   = new Color32(0xD4, 0xAF, 0x5A, 0xDC); // dashed gold
        var corner = new Color32(0xF5, 0xD2, 0x7A, 0xFF); // crisp gold corners
        var pixels = new Color32[s * s];

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                bool onBorder = x < 3 || x >= s - 3 || y < 3 || y >= s - 3;
                if (!onBorder)
                {
                    pixels[y * s + x] = bg;
                    continue;
                }

                bool inCorner = (x < 9 || x >= s - 9) && (y < 9 || y >= s - 9);
                if (inCorner)
                {
                    pixels[y * s + x] = corner;
                }
                else
                {
                    int dashCoord = (y < 3 || y >= s - 3) ? x : y;
                    bool dashOn = ((dashCoord / 5) % 2) == 0;
                    pixels[y * s + x] = dashOn ? gold : bg;
                }
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        _dashedGoldFrameSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
        return _dashedGoldFrameSprite;
    }

    private static Sprite _selectionBorderSprite;
    private static Sprite GetOrCreateSelectionBorderSprite()
    {
        if (_selectionBorderSprite != null) return _selectionBorderSprite;

        const int s = 32;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        var clear = new Color32(0, 0, 0, 0);
        var solid = new Color32(255, 255, 255, 255);
        var soft  = new Color32(255, 255, 255, 110);
        var pixels = new Color32[s * s];

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, s - 1 - x), Mathf.Min(y, s - 1 - y));
                if (d < 3) pixels[y * s + x] = solid;
                else if (d < 5) pixels[y * s + x] = soft;
                else pixels[y * s + x] = clear;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        _selectionBorderSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(6, 6, 6, 6));
        return _selectionBorderSprite;
    }

    public static Sprite GetOrCreatePixelLockSprite()
    {
        if (_pixelLockSprite != null) return _pixelLockSprite;

        const int s = 16;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        var clear = new Color32(0, 0, 0, 0);
        var fg    = new Color32(255, 255, 255, 255);
        var pixels = new Color32[s * s];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

        // Shackle (rows 9..14, cols 5..10)
        for (int x = 5; x <= 10; x++) pixels[14 * s + x] = fg;
        for (int x = 4; x <= 11; x++) if (x <= 5 || x >= 10) pixels[13 * s + x] = fg;
        for (int y = 9; y <= 12; y++)
        {
            pixels[y * s + 4] = fg;
            pixels[y * s + 5] = fg;
            pixels[y * s + 10] = fg;
            pixels[y * s + 11] = fg;
        }
        // Body (rows 2..8, cols 3..12) with keyhole cut at (7..8, 4..6)
        for (int y = 2; y <= 8; y++)
        {
            for (int x = 3; x <= 12; x++)
            {
                bool keyhole = (x == 7 || x == 8) && (y >= 4 && y <= 6);
                pixels[y * s + x] = keyhole ? clear : fg;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        _pixelLockSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 16f);
        return _pixelLockSprite;
    }

    // -------------------------------------------------------
    // Button Callbacks (wired in inspector)
    // -------------------------------------------------------

    public void OnClick()
    {
        if (suppressNextClick)
        {
            suppressNextClick = false;
            return;
        }

        if (isLocked)
        {
            sm?.OnLockedUnitClicked(this);
            return;
        }

        sm?.OnContainerClicked(this);
    }

    public void OnClickChangeUnit()
    {
        sm?.OnClickChangeUnit(this);
    }

    public void OnClickConfigure()
    {
        sm?.OnClickConfigure(this);
    }

    public void OnClickRemove()
    {
        sm?.OnClickRemove(this);
    }

    public void OnClickEnterTeam()
    {
        sm?.OnClickEnterTeam(this);
    }

    public void OnClickSelectUnit()
    {
        sm?.OnClickSelectUnit(this);
    }
}