using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Interactive Unit Showcase Preview Modal for 9_Gacha (and reusable from any unit catalog).
/// Left half: Dark stone pedestal + Point-filtered animated unit sprite + [Idle] & [Test Skill / Attack] buttons with VFX & SFX.
/// Right half: Name, Class Badge, Gold Rarity Stars, Archetype tag, HP/SPD/SP bars, Passive box,
///             and 3 selectable Skill slots (Movement, Class, Weapon) with inline 5x5 Tactical Pattern Grid.
/// </summary>
public class GachaUnitPreviewModal : MonoBehaviour
{
    private static readonly Color32 ScrimColor          = new Color32(0x0B, 0x09, 0x08, 0xD2);
    private static readonly Color32 ModalBgColor        = new Color32(0x18, 0x12, 0x0E, 0xFA);
    private static readonly Color32 StageBgColor        = new Color32(0x11, 0x0C, 0x0A, 0xFA);
    private static readonly Color32 InsetBgColor        = new Color32(0x24, 0x1A, 0x13, 0xF5);
    private static readonly Color32 GoldTrimColor       = new Color32(0xD4, 0xAF, 0x37, 0xFF);
    private static readonly Color32 GoldBrightColor     = new Color32(0xFF, 0xD9, 0x66, 0xFF);
    private static readonly Color32 WarmCreamColor      = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
    private static readonly Color32 MutedCreamColor     = new Color32(0xD6, 0xC6, 0xAA, 0xFF);
    private static readonly Color32 BronzeBorderColor   = new Color32(0x8F, 0x6D, 0x3F, 0xCC);
    private static readonly Color32 HpBarColor          = new Color32(0xD9, 0x4B, 0x4B, 0xFF);
    private static readonly Color32 SpdBarColor         = new Color32(0xE5, 0xA9, 0x3C, 0xFF);
    private static readonly Color32 SpBarColor          = new Color32(0x4C, 0xC9, 0xF0, 0xFF);
    private static readonly Color32 BarTrackColor       = new Color32(0x10, 0x0B, 0x09, 0xFF);

    private static readonly Color32 PatternEmptyFill    = new Color32(0x2B, 0x27, 0x24, 0xFF);
    private static readonly Color32 PatternSelfGold     = new Color32(0xD4, 0xAF, 0x37, 0xFF);
    private static readonly Color32 PatternRangeBlue    = new Color32(0x3B, 0x82, 0xF6, 0xFF);
    private static readonly Color32 PatternAoeEmber     = new Color32(0xE0, 0x5A, 0x3A, 0xFF);

    private static Sprite _pedestalSprite;
    private static Sprite _slashVfxSprite;

    public class ShowcaseUnitModel
    {
        public int uId;
        public string displayName;
        public int primaryClassId;
        public int rarityStars = 5;
        public string archetypeTag;
        public int hp;
        public int speed;
        public int maxSp;
        public string passiveTitle;
        public string passiveDesc;
        public Sprite fallbackSprite;
        public GameObject unitPrefab;
        public bool isRateUp;
        public List<ShowcaseSkillEntry> skills = new();
    }

    public class ShowcaseSkillEntry
    {
        public string slotLabel; // "Movement", "Class Skill", "Weapon Skill"
        public string skillName;
        public Sprite icon;
        public string timingBadge; // "INSTANT" | "DELAYED" | "HALF"
        public Color32 timingColor;
        public string description;
        public int spCost;
        public List<Vector2Int> targetCells = new();
        public List<Vector2Int> aoeCells = new();
    }

    private GameObject _rootObj;
    private Canvas _parentCanvas;
    private bool _built;
    private bool _usingPrefabView;

    // Multi-unit switcher
    private List<ShowcaseUnitModel> _units = new();
    private int _currentIndex;
    private GameObject _switcherBar;
    private TextMeshProUGUI _switcherCounter;

    // Left stage
    private Image _unitStageImage;
    private Image _pedestalGlow;
    private Image _vfxBurstImage;
    private Button _idleBtn;
    private Button _testSkillBtn;
    private TextMeshProUGUI _stageActionStatus;
    private GameObject _offscreenActor;
    private Animator _actorAnimator;
    private SpriteRenderer _actorRenderer;
    private Coroutine _attackShowcaseRoutine;
    private Vector2 _portraitBasePos;

    // Right tactical profile
    private TextMeshProUGUI _nameText;
    private GameObject _rateUpTag;
    private Outline _classBadgeBorder;
    private TextMeshProUGUI _classBadgeText;
    private TextMeshProUGUI _starsText;
    private TextMeshProUGUI _archetypeText;

    private Image _hpFill;
    private TextMeshProUGUI _hpVal;
    private Image _spdFill;
    private TextMeshProUGUI _spdVal;
    private Image _spFill;
    private TextMeshProUGUI _spVal;

    private TextMeshProUGUI _passiveTitle;
    private TextMeshProUGUI _passiveDesc;

    // 3 Skill slots + inline 5x5 tactical pattern inspector
    private readonly List<Button> _skillTabButtons = new();
    private readonly List<Image> _skillTabBgs = new();
    private readonly List<Outline> _skillTabBorders = new();
    private readonly List<Image> _skillTabIcons = new();
    private readonly List<TextMeshProUGUI> _skillTabNames = new();
    private readonly List<TextMeshProUGUI> _skillTabBadges = new();

    private TextMeshProUGUI _selectedSkillTitle;
    private TextMeshProUGUI _selectedSkillDesc;
    private readonly Image[,] _patternCells = new Image[5, 5];

    public bool IsOpen => _rootObj != null && _rootObj.activeSelf;

    void OnDestroy()
    {
        DestroyOffscreenActor();
    }

    void Update()
    {
        if (!IsOpen) return;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Close();
            return;
        }
#endif

        // Sync live Animator SpriteRenderer onto the UI preview portrait
        if (_actorRenderer != null && _actorRenderer.sprite != null && _unitStageImage != null)
        {
            _unitStageImage.sprite = _actorRenderer.sprite;
            _unitStageImage.color = Color.white;
        }

        // Gentle pedestal ambient glow (skip fading when using crisp opaque pixel-art stone pedestal Prefab)
        if (!_usingPrefabView && _pedestalGlow != null)
        {
            float a = 0.45f + 0.14f * Mathf.Sin(Time.unscaledTime * 2.4f);
            Color c = _pedestalGlow.color;
            c.a = a;
            _pedestalGlow.color = c;
        }

        if (_attackShowcaseRoutine == null && _unitStageImage != null)
        {
            float s = 1f + 0.025f * Mathf.Sin(Time.unscaledTime * 2.6f);
            _unitStageImage.rectTransform.localScale = new Vector3(s, s, 1f);
        }
    }

    public void Open(Canvas canvas, List<ShowcaseUnitModel> units, int initialIndex = 0)
    {
        if (canvas == null || units == null || units.Count == 0)
            return;

        _parentCanvas = canvas;
        if (!_built)
            BuildUI();

        _units = units;
        _currentIndex = Mathf.Clamp(initialIndex, 0, _units.Count - 1);

        _rootObj.SetActive(true);
        _rootObj.transform.SetAsLastSibling();
        BindCurrentUnit();
    }

    public void Close()
    {
        if (_attackShowcaseRoutine != null)
        {
            StopCoroutine(_attackShowcaseRoutine);
            _attackShowcaseRoutine = null;
        }
        DestroyOffscreenActor();
        if (_rootObj != null)
            _rootObj.SetActive(false);
    }

    void RefreshRateUpTag(bool show)
    {
        if (_nameText == null)
            return;

        if (_rateUpTag == null)
        {
            _rateUpTag = new GameObject("RateUpTag", typeof(RectTransform), typeof(Image));
            _rateUpTag.transform.SetParent(_nameText.transform.parent, false);

            var image = _rateUpTag.GetComponent<Image>();
            image.color = new Color32(0xC4, 0x8A, 0x12, 0xFF);
            image.raycastTarget = false;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(_rateUpTag.transform, false);
            var labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            var label = labelGo.GetComponent<TextMeshProUGUI>();
            label.text = "Rate-Up";
            label.font = _nameText.font;
            label.fontSize = 16f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color32(0x2B, 0x1B, 0x08, 0xFF);
            label.raycastTarget = false;
        }

        _rateUpTag.SetActive(show);
        if (!show)
            return;

        _nameText.ForceMeshUpdate();
        var nameRt = _nameText.rectTransform;
        var tagRt = _rateUpTag.GetComponent<RectTransform>();
        tagRt.anchorMin = new Vector2(0f, 1f);
        tagRt.anchorMax = new Vector2(0f, 1f);
        tagRt.pivot = new Vector2(0f, 1f);
        tagRt.sizeDelta = new Vector2(92f, 28f);

        float nameLeft = nameRt.anchoredPosition.x - nameRt.rect.width * nameRt.pivot.x;
        float x = nameLeft + Mathf.Min(_nameText.preferredWidth, nameRt.rect.width) + 10f;
        tagRt.anchoredPosition = new Vector2(x, nameRt.anchoredPosition.y - 6f);
    }

    private void BindCurrentUnit()
    {
        if (_units == null || _units.Count == 0) return;
        var model = _units[_currentIndex];

        if (_switcherBar != null)
        {
            _switcherBar.SetActive(_units.Count > 1);
            if (_switcherCounter != null)
                _switcherCounter.text = $"{_currentIndex + 1} / {_units.Count}";
        }

        // Identity
        _nameText.text = UnitPrefabRegistry.NormalizeUnitDisplayName(model.displayName).ToUpperInvariant();
        RefreshRateUpTag(model.isRateUp);
        UnitContainer.GetClassBadgeStyle(model.primaryClassId, out string code, out Color32 accent);
        if (_classBadgeText != null)
        {
            _classBadgeText.text = code;
            _classBadgeText.color = accent;
        }
        if (_classBadgeBorder != null)
            _classBadgeBorder.effectColor = accent;

        int stars = Mathf.Clamp(model.rarityStars, 1, 5);
        _starsText.text = $"{stars}-STAR FEATURED";
        _archetypeText.text = model.archetypeTag;

        // Stats
        SetBar(_hpFill, _hpVal, model.hp, 10f);
        SetBar(_spdFill, _spdVal, model.speed, 160f);
        SetBar(_spFill, _spVal, model.maxSp, 5f);

        // Passive
        _passiveTitle.text = $"PASSIVE - {model.passiveTitle}";
        _passiveDesc.text = model.passiveDesc;

        // Skills (up to 3 slots)
        for (int i = 0; i < 3; i++)
        {
            bool has = i < model.skills.Count && model.skills[i] != null;
            _skillTabButtons[i].gameObject.SetActive(has);
            if (!has) continue;

            var sk = model.skills[i];
            _skillTabIcons[i].sprite = sk.icon;
            _skillTabIcons[i].enabled = sk.icon != null;
            _skillTabNames[i].text = sk.skillName;
            _skillTabBadges[i].text = sk.timingBadge;
            _skillTabBadges[i].color = sk.timingColor;
        }

        if (model.skills.Count > 0)
            SelectSkillTab(0);
        else
            ClearSkillInspector();

        // Pedestal accent tint based on class (keep crisp stone pedestal white in Prefab view)
        if (_pedestalGlow != null)
            _pedestalGlow.color = _usingPrefabView
                ? Color.white
                : new Color(accent.r / 255f, accent.g / 255f, accent.b / 255f, 0.55f);

        SpawnOffscreenActor(model);
        PlayIdleShowcase();
    }

    private void SpawnOffscreenActor(ShowcaseUnitModel model)
    {
        DestroyOffscreenActor();

        if (_unitStageImage != null)
        {
            _unitStageImage.sprite = model.fallbackSprite;
            _unitStageImage.enabled = model.fallbackSprite != null || model.unitPrefab != null;
            _unitStageImage.color = Color.white;
            _unitStageImage.rectTransform.anchoredPosition = _portraitBasePos;
            _unitStageImage.rectTransform.localScale = Vector3.one;
        }

        if (model.unitPrefab == null)
            return;

        _offscreenActor = Instantiate(model.unitPrefab);
        _offscreenActor.name = "GachaShowcaseActor";
        _offscreenActor.transform.position = new Vector3(0f, -450f, 0f);
        foreach (var r in _offscreenActor.GetComponentsInChildren<Renderer>(true))
            r.enabled = false;

        var cu = _offscreenActor.GetComponent<ClientUnit>();
        _actorAnimator = cu != null ? cu.UnitAnimator : _offscreenActor.GetComponentInChildren<Animator>();
        if (_actorAnimator != null)
        {
            _actorRenderer = _actorAnimator.GetComponent<SpriteRenderer>();
            _actorAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }
    }

    private void DestroyOffscreenActor()
    {
        if (_offscreenActor != null)
            Destroy(_offscreenActor);
        _offscreenActor = null;
        _actorAnimator = null;
        _actorRenderer = null;
    }

    private void PlayIdleShowcase()
    {
        if (_attackShowcaseRoutine != null)
        {
            StopCoroutine(_attackShowcaseRoutine);
            _attackShowcaseRoutine = null;
        }
        if (_vfxBurstImage != null)
            _vfxBurstImage.gameObject.SetActive(false);
        if (_unitStageImage != null)
            _unitStageImage.rectTransform.anchoredPosition = _portraitBasePos;

        if (_actorAnimator != null)
            TryPlayAnimatorState(_actorAnimator, "Idle1", "Idle");

        if (_stageActionStatus != null)
            _stageActionStatus.text = "Stance: Idle";
    }

    private void PlayTestSkillShowcase()
    {
        if (_attackShowcaseRoutine != null)
            StopCoroutine(_attackShowcaseRoutine);
        _attackShowcaseRoutine = StartCoroutine(TestSkillShowcaseRoutine());
    }

    private IEnumerator TestSkillShowcaseRoutine()
    {
        var model = _units[_currentIndex];
        UnitContainer.GetClassBadgeStyle(model.primaryClassId, out _, out Color32 vfxAccent);

        if (_stageActionStatus != null)
            _stageActionStatus.text = "Casting Signature Skill!";

        // Play combat SFX
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayCombat(CombatSfxType.PassiveProc, 0.9f);
            AudioManager.Instance.PlayUI(UISfxType.Equip, 0.7f);
        }

        // Trigger real attack animation if present in Animator
        if (_actorAnimator != null)
            TryPlayAnimatorState(_actorAnimator, "Attack", "Attack1", "Skill", "Cast");

        // Windup + forward lunge + VFX burst
        float elapsed = 0f;
        const float windup = 0.12f;
        while (elapsed < windup)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / windup);
            if (_unitStageImage != null)
            {
                _unitStageImage.rectTransform.anchoredPosition = _portraitBasePos + new Vector2(-14f * t, 0f);
                _unitStageImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.94f, t);
            }
            yield return null;
        }

        // Strike lunge + VFX flash
        if (_vfxBurstImage != null)
        {
            _vfxBurstImage.gameObject.SetActive(true);
            _vfxBurstImage.color = vfxAccent;
            _vfxBurstImage.rectTransform.localScale = Vector3.one * 0.5f;
        }

        elapsed = 0f;
        const float strike = 0.22f;
        while (elapsed < strike)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / strike);
            float ease = 1f - (1f - t) * (1f - t);
            if (_unitStageImage != null)
            {
                _unitStageImage.rectTransform.anchoredPosition = _portraitBasePos + new Vector2(Mathf.Lerp(-14f, 44f, ease), 8f * Mathf.Sin(t * Mathf.PI));
                _unitStageImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.12f, ease);
            }
            if (_vfxBurstImage != null)
            {
                _vfxBurstImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.55f, 1.45f, ease);
                _vfxBurstImage.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-28f, 18f, ease));
                Color c = vfxAccent;
                c.a = Mathf.Lerp(0.95f, 0f, t * t);
                _vfxBurstImage.color = c;
            }
            yield return null;
        }

        if (_vfxBurstImage != null)
            _vfxBurstImage.gameObject.SetActive(false);

        // Return to pedestal cleanly
        elapsed = 0f;
        const float recover = 0.22f;
        while (elapsed < recover)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / recover);
            if (_unitStageImage != null)
            {
                _unitStageImage.rectTransform.anchoredPosition = Vector2.Lerp(_portraitBasePos + new Vector2(44f, 0f), _portraitBasePos, t);
                _unitStageImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.12f, 1f, t);
            }
            yield return null;
        }

        if (_actorAnimator != null)
            TryPlayAnimatorState(_actorAnimator, "Idle1", "Idle");
        if (_stageActionStatus != null)
            _stageActionStatus.text = "Stance: Idle";

        _attackShowcaseRoutine = null;
    }

    private static void TryPlayAnimatorState(Animator animator, params string[] stateNames)
    {
        if (animator == null || stateNames == null) return;
        for (int i = 0; i < stateNames.Length; i++)
        {
            int hash = Animator.StringToHash(stateNames[i]);
            if (animator.HasState(0, hash))
            {
                animator.Play(hash, 0, 0f);
                return;
            }
        }
    }

    private void SelectSkillTab(int index)
    {
        if (_units == null || _units.Count == 0) return;
        var model = _units[_currentIndex];
        if (index < 0 || index >= model.skills.Count) return;

        for (int i = 0; i < _skillTabBgs.Count; i++)
        {
            bool active = i == index;
            if (_usingPrefabView)
            {
                _skillTabBgs[i].color = active ? Color.white : new Color32(0xC2, 0xB4, 0xA4, 0xFF);
            }
            else
            {
                _skillTabBgs[i].color = active ? new Color32(0x3B, 0x2A, 0x1A, 0xFA) : InsetBgColor;
                if (i < _skillTabBorders.Count && _skillTabBorders[i] != null)
                    _skillTabBorders[i].effectColor = active ? GoldBrightColor : BronzeBorderColor;
            }
        }

        var sk = model.skills[index];
        _selectedSkillTitle.text = $"{sk.slotLabel}: <color=#FFD966>{sk.skillName}</color>   <color=#9CD8FF>({sk.spCost} SP)</color>";
        _selectedSkillDesc.text = string.IsNullOrWhiteSpace(sk.description)
            ? "Tactical combat ability."
            : sk.description;

        Render5x5Pattern(sk.targetCells, sk.aoeCells);
    }

    private void ClearSkillInspector()
    {
        _selectedSkillTitle.text = "No skill preview available";
        _selectedSkillDesc.text = string.Empty;
        Render5x5Pattern(null, null);
    }

    private void Render5x5Pattern(List<Vector2Int> targetCells, List<Vector2Int> aoeCells)
    {
        var targetSet = new HashSet<Vector2Int>();
        if (targetCells != null)
            foreach (var c in targetCells) targetSet.Add(c);

        var aoeSet = new HashSet<Vector2Int>();
        if (aoeCells != null)
            foreach (var c in aoeCells) aoeSet.Add(c);

        Sprite pixelEmpty = PactkeeperUISpriteKit.GridCellEmpty;
        Sprite pixelSelf  = PactkeeperUISpriteKit.GridCellSelf;
        Sprite pixelRange = PactkeeperUISpriteKit.GridCellRange;
        Sprite pixelAoe   = PactkeeperUISpriteKit.GridCellAoE;
        bool usePixelCells = pixelEmpty != null && pixelSelf != null && pixelRange != null && pixelAoe != null;

        for (int row = 0; row < 5; row++)
        {
            for (int col = 0; col < 5; col++)
            {
                var img = _patternCells[row, col];
                if (img == null) continue;

                int ox = col - 2;
                int oy = 2 - row;
                var offset = new Vector2Int(ox, oy);

                if (usePixelCells)
                {
                    img.color = Color.white;
                    if (ox == 0 && oy == 0)
                        img.sprite = pixelSelf;
                    else if (aoeSet.Contains(offset) && !targetSet.Contains(offset))
                        img.sprite = pixelAoe;
                    else if (targetSet.Contains(offset))
                        img.sprite = pixelRange;
                    else
                        img.sprite = pixelEmpty;
                }
                else
                {
                    if (ox == 0 && oy == 0)
                        img.color = PatternSelfGold;
                    else if (aoeSet.Contains(offset) && !targetSet.Contains(offset))
                        img.color = PatternAoeEmber;
                    else if (targetSet.Contains(offset))
                        img.color = PatternRangeBlue;
                    else
                        img.color = PatternEmptyFill;
                }
            }
        }
    }

    // -------------------------------------------------------
    // Build Modal UI
    // -------------------------------------------------------

    private void BuildUI()
    {
        _built = true;

        var prefab = Resources.Load<GachaUnitPreviewModalView>(GachaUnitPreviewModalView.ResourcePrefabPath);
        if (prefab != null)
        {
            _usingPrefabView = true;
            var view = Instantiate(prefab, _parentCanvas.transform);
            view.name = "GachaUnitPreviewModal_Root";
            var rt = view.GetComponent<RectTransform>();
            if (rt != null)
                rt.localScale = Vector3.one;

            _rootObj = view.gameObject;
            if (view.BackdropCloseButton != null)
                view.BackdropCloseButton.onClick.AddListener(Close);
            if (view.CloseButton != null)
                view.CloseButton.onClick.AddListener(Close);

            _switcherBar = view.SwitcherBar;
            _switcherCounter = view.SwitcherCounterText;
            if (view.PrevUnitButton != null)
                view.PrevUnitButton.onClick.AddListener(() => { _currentIndex = (_currentIndex - 1 + _units.Count) % _units.Count; BindCurrentUnit(); });
            if (view.NextUnitButton != null)
                view.NextUnitButton.onClick.AddListener(() => { _currentIndex = (_currentIndex + 1) % _units.Count; BindCurrentUnit(); });

            _pedestalGlow = view.PedestalImage;
            _unitStageImage = view.UnitPortraitImage;
            _portraitBasePos = _unitStageImage != null ? _unitStageImage.rectTransform.anchoredPosition : new Vector2(0f, 34f);

            _vfxBurstImage = view.VfxBurstImage;
            if (_vfxBurstImage != null)
            {
                _vfxBurstImage.sprite = GetOrCreateSlashVfxSprite();
                _vfxBurstImage.gameObject.SetActive(false);
            }
            _stageActionStatus = view.StanceLabelText;
            _idleBtn = view.IdleButton;
            if (_idleBtn != null) _idleBtn.onClick.AddListener(PlayIdleShowcase);
            _testSkillBtn = view.TestSkillButton;
            if (_testSkillBtn != null) _testSkillBtn.onClick.AddListener(PlayTestSkillShowcase);

            _nameText = view.NameText;
            _classBadgeBorder = null;
            _classBadgeText = null;
            _starsText = view.StarsText;
            _archetypeText = view.ArchetypeText;

            _hpFill = null; _hpVal = view.HpValueText;
            _spdFill = null; _spdVal = view.SpeedValueText;
            _spFill = null; _spVal = view.SpValueText;

            _passiveTitle = view.PassiveTitleText;
            _passiveDesc = view.PassiveDescText;

            _skillTabButtons.Clear();
            _skillTabBgs.Clear();
            _skillTabBorders.Clear();
            _skillTabIcons.Clear();
            _skillTabNames.Clear();
            _skillTabBadges.Clear();
            if (view.SkillSlotButtons != null)
            {
                for (int i = 0; i < view.SkillSlotButtons.Length; i++)
                {
                    int idx = i;
                    var btn = view.SkillSlotButtons[i];
                    if (btn != null) btn.onClick.AddListener(() => SelectSkillTab(idx));
                    _skillTabButtons.Add(btn);
                    _skillTabBgs.Add(view.SkillSlotBgs != null && i < view.SkillSlotBgs.Length ? view.SkillSlotBgs[i] : null);
                    _skillTabBorders.Add(null);
                    _skillTabIcons.Add(view.SkillSlotIcons != null && i < view.SkillSlotIcons.Length ? view.SkillSlotIcons[i] : null);
                    _skillTabNames.Add(view.SkillSlotNames != null && i < view.SkillSlotNames.Length ? view.SkillSlotNames[i] : null);
                    _skillTabBadges.Add(view.SkillSlotBadges != null && i < view.SkillSlotBadges.Length ? view.SkillSlotBadges[i] : null);
                }
            }

            _selectedSkillTitle = view.SelectedSkillTitleText;
            _selectedSkillDesc = view.SelectedSkillDescText;

            if (view.PatternGridContainer != null)
            {
                Sprite emptyCellSpr = PactkeeperUISpriteKit.GridCellEmpty;
                for (int r = 0; r < 5; r++)
                {
                    for (int c = 0; c < 5; c++)
                    {
                        var cellObj = new GameObject($"Cell_{r}_{c}", typeof(RectTransform), typeof(Image));
                        cellObj.transform.SetParent(view.PatternGridContainer, false);
                        var cImg = cellObj.GetComponent<Image>();
                        cImg.sprite = emptyCellSpr;
                        cImg.color = emptyCellSpr != null ? Color.white : PatternEmptyFill;
                        cImg.raycastTarget = false;
                        _patternCells[r, c] = cImg;
                    }
                }
            }
            return;
        }

        // Fallback if prefab is missing
        _rootObj = new GameObject("GachaUnitPreviewModal_Root", typeof(RectTransform), typeof(Image), typeof(Button));
        _rootObj.transform.SetParent(_parentCanvas.transform, false);
        var rootRt = _rootObj.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        var scrim = _rootObj.GetComponent<Image>();
        scrim.color = ScrimColor;
        scrim.raycastTarget = true;
        var scrimBtn = _rootObj.GetComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(Close);

        // Centered Modal Frame (enlarged 1480 x 820 so all passive rules, stats & skills fit comfortably!)
        var card = new GameObject("ModalFrame", typeof(RectTransform), typeof(Image), typeof(Outline));
        card.transform.SetParent(_rootObj.transform, false);
        var cardRt = card.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(1480f, 820f);

        var cardBg = card.GetComponent<Image>();
        cardBg.raycastTarget = true; // absorb clicks inside modal
        if (!PactkeeperUISpriteKit.ApplyModalFrame(cardBg, 1.6f))
        {
            cardBg.color = ModalBgColor;
            var cardBorder = card.GetComponent<Outline>();
            cardBorder.effectColor = GoldTrimColor;
            cardBorder.effectDistance = new Vector2(3f, -3f);
        }

        // Close (X) cleanly inside top-right oak frame rail
        var closeBtn = CreateStyledButton(card.transform, "CloseBtn", "X", new Color32(0x6E, 0x26, 0x26, 0xFF), GoldTrimColor, 22f);
        var clRt = closeBtn.GetComponent<RectTransform>();
        clRt.anchorMin = new Vector2(1f, 1f);
        clRt.anchorMax = new Vector2(1f, 1f);
        clRt.pivot     = new Vector2(1f, 1f);
        clRt.anchoredPosition = new Vector2(-34f, -30f);
        clRt.sizeDelta = new Vector2(44f, 44f);
        closeBtn.onClick.AddListener(Close);

        // --- LEFT HALF: Interactive 2D Stage ---
        var leftStage = new GameObject("LeftStage", typeof(RectTransform), typeof(Image), typeof(Outline));
        leftStage.transform.SetParent(card.transform, false);
        var lsRt = leftStage.GetComponent<RectTransform>();
        lsRt.anchorMin = new Vector2(0f, 0f);
        lsRt.anchorMax = new Vector2(0.39f, 1f);
        lsRt.offsetMin = new Vector2(38f, 36f);
        lsRt.offsetMax = new Vector2(-12f, -36f);
        leftStage.GetComponent<Image>().color = StageBgColor;
        leftStage.GetComponent<Image>().raycastTarget = false;
        var lsBorder = leftStage.GetComponent<Outline>();
        lsBorder.effectColor = BronzeBorderColor;
        lsBorder.effectDistance = new Vector2(1.5f, -1.5f);

        // Multi-unit switcher at top of stage (shown if banner has >1 unit)
        _switcherBar = new GameObject("UnitSwitcherBar", typeof(RectTransform));
        _switcherBar.transform.SetParent(leftStage.transform, false);
        var swRt = _switcherBar.GetComponent<RectTransform>();
        swRt.anchorMin = new Vector2(0f, 1f);
        swRt.anchorMax = new Vector2(1f, 1f);
        swRt.pivot     = new Vector2(0.5f, 1f);
        swRt.anchoredPosition = new Vector2(0f, -14f);
        swRt.sizeDelta = new Vector2(-28f, 42f);

        var prevBtn = CreateStyledButton(_switcherBar.transform, "PrevBtn", "PREV", InsetBgColor, GoldTrimColor, 16f);
        var pRt = prevBtn.GetComponent<RectTransform>();
        pRt.anchorMin = new Vector2(0f, 0.5f); pRt.anchorMax = new Vector2(0f, 0.5f); pRt.pivot = new Vector2(0f, 0.5f);
        pRt.sizeDelta = new Vector2(74f, 38f);
        prevBtn.onClick.AddListener(() => { _currentIndex = (_currentIndex - 1 + _units.Count) % _units.Count; BindCurrentUnit(); });

        var nextBtn = CreateStyledButton(_switcherBar.transform, "NextBtn", "NEXT", InsetBgColor, GoldTrimColor, 16f);
        var nRt = nextBtn.GetComponent<RectTransform>();
        nRt.anchorMin = new Vector2(1f, 0.5f); nRt.anchorMax = new Vector2(1f, 0.5f); nRt.pivot = new Vector2(1f, 0.5f);
        nRt.sizeDelta = new Vector2(74f, 38f);
        nextBtn.onClick.AddListener(() => { _currentIndex = (_currentIndex + 1) % _units.Count; BindCurrentUnit(); });

        _switcherCounter = CreateText(_switcherBar.transform, "Counter", "1 / 1", 19f, GoldBrightColor, FontStyles.Bold, TextAlignmentOptions.Center);
        StretchFill(_switcherCounter.rectTransform, 80f, 0f, -80f, 0f);

        // Stone Pedestal Glow
        var pedObj = new GameObject("PedestalGlow", typeof(RectTransform), typeof(Image));
        pedObj.transform.SetParent(leftStage.transform, false);
        var pedRt = pedObj.GetComponent<RectTransform>();
        pedRt.anchorMin = new Vector2(0.5f, 0.5f);
        pedRt.anchorMax = new Vector2(0.5f, 0.5f);
        pedRt.anchoredPosition = new Vector2(0f, -72f);
        pedRt.sizeDelta = new Vector2(310f, 68f);
        _pedestalGlow = pedObj.GetComponent<Image>();
        _pedestalGlow.sprite = GetOrCreatePedestalSprite();
        _pedestalGlow.raycastTarget = false;

        // Large Unit Portrait
        var portObj = new GameObject("UnitPortrait", typeof(RectTransform), typeof(Image));
        portObj.transform.SetParent(leftStage.transform, false);
        var portRt = portObj.GetComponent<RectTransform>();
        portRt.anchorMin = new Vector2(0.5f, 0.5f);
        portRt.anchorMax = new Vector2(0.5f, 0.5f);
        _portraitBasePos = new Vector2(0f, 34f);
        portRt.anchoredPosition = _portraitBasePos;
        portRt.sizeDelta = new Vector2(240f, 240f);
        _unitStageImage = portObj.GetComponent<Image>();
        _unitStageImage.preserveAspect = true;
        _unitStageImage.raycastTarget = false;

        // VFX Slash Burst overlay
        var vfxObj = new GameObject("SkillVfxBurst", typeof(RectTransform), typeof(Image));
        vfxObj.transform.SetParent(leftStage.transform, false);
        var vfxRt = vfxObj.GetComponent<RectTransform>();
        vfxRt.anchorMin = new Vector2(0.5f, 0.5f);
        vfxRt.anchorMax = new Vector2(0.5f, 0.5f);
        vfxRt.anchoredPosition = new Vector2(68f, 34f);
        vfxRt.sizeDelta = new Vector2(180f, 180f);
        _vfxBurstImage = vfxObj.GetComponent<Image>();
        _vfxBurstImage.sprite = GetOrCreateSlashVfxSprite();
        _vfxBurstImage.preserveAspect = true;
        _vfxBurstImage.raycastTarget = false;
        vfxObj.SetActive(false);

        // Stance label
        _stageActionStatus = CreateText(leftStage.transform, "StanceLabel", "Stance: Idle", 15f, MutedCreamColor, FontStyles.Italic, TextAlignmentOptions.Center);
        var stRt = _stageActionStatus.rectTransform;
        stRt.anchorMin = new Vector2(0f, 0f); stRt.anchorMax = new Vector2(1f, 0f); stRt.pivot = new Vector2(0.5f, 0f);
        stRt.anchoredPosition = new Vector2(0f, 92f);
        stRt.sizeDelta = new Vector2(-24f, 26f);

        // Interactive [Idle] and [Test Skill / Attack] buttons
        var stageBtnRow = new GameObject("StageButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        stageBtnRow.transform.SetParent(leftStage.transform, false);
        var sbrRt = stageBtnRow.GetComponent<RectTransform>();
        sbrRt.anchorMin = new Vector2(0f, 0f);
        sbrRt.anchorMax = new Vector2(1f, 0f);
        sbrRt.pivot     = new Vector2(0.5f, 0f);
        sbrRt.offsetMin = new Vector2(22f, 22f);
        sbrRt.offsetMax = new Vector2(-22f, 76f);
        var sHlg = stageBtnRow.GetComponent<HorizontalLayoutGroup>();
        sHlg.spacing = 12f;
        sHlg.childControlWidth = true; sHlg.childControlHeight = true;
        sHlg.childForceExpandWidth = true; sHlg.childForceExpandHeight = true;

        _idleBtn = CreateStyledButton(stageBtnRow.transform, "IdleBtn", "Idle", InsetBgColor, BronzeBorderColor, 19f);
        _idleBtn.onClick.AddListener(PlayIdleShowcase);

        _testSkillBtn = CreateStyledButton(stageBtnRow.transform, "TestSkillBtn", "Test Skill / Attack", new Color32(0x9E, 0x6B, 0x1E, 0xFF), GoldBrightColor, 19f);
        _testSkillBtn.onClick.AddListener(PlayTestSkillShowcase);

        // --- RIGHT HALF: Spacious Tactical Profile (61% width for full passive & skill readability) ---
        var rightCol = new GameObject("RightProfile", typeof(RectTransform));
        rightCol.transform.SetParent(card.transform, false);
        var rcRt = rightCol.GetComponent<RectTransform>();
        rcRt.anchorMin = new Vector2(0.39f, 0f);
        rcRt.anchorMax = new Vector2(1f, 1f);
        rcRt.offsetMin = new Vector2(18f, 36f);
        rcRt.offsetMax = new Vector2(-38f, -36f);

        // Identity Header
        _nameText = CreateText(rightCol.transform, "UnitName", "SLAYER", 36f, WarmCreamColor, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        var nmRt = _nameText.rectTransform;
        nmRt.anchorMin = new Vector2(0f, 1f); nmRt.anchorMax = new Vector2(1f, 1f); nmRt.pivot = new Vector2(0.5f, 1f);
        nmRt.offsetMin = new Vector2(0f, -44f); nmRt.offsetMax = new Vector2(-60f, -2f);

        // Redundant 3-letter class pill intentionally omitted (Archetype line already states class clearly).
        _classBadgeBorder = null;
        _classBadgeText = null;

        // Single-line Rarity + Archetype row
        _starsText = CreateText(rightCol.transform, "RarityStars", "5-STAR FEATURED", 17.5f, GoldBrightColor, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        _starsText.textWrappingMode = TextWrappingModes.NoWrap;
        var strRt = _starsText.rectTransform;
        strRt.anchorMin = new Vector2(0f, 1f); strRt.anchorMax = new Vector2(0f, 1f); strRt.pivot = new Vector2(0f, 1f);
        strRt.anchoredPosition = new Vector2(0f, -48f);
        strRt.sizeDelta = new Vector2(215f, 26f);

        _archetypeText = CreateText(rightCol.transform, "Archetype", "Warrior - Frontline Bruiser", 18f, MutedCreamColor, FontStyles.Italic, TextAlignmentOptions.MidlineLeft);
        _archetypeText.textWrappingMode = TextWrappingModes.NoWrap;
        _archetypeText.overflowMode = TextOverflowModes.Ellipsis;
        var arcRt = _archetypeText.rectTransform;
        arcRt.anchorMin = new Vector2(0f, 1f); arcRt.anchorMax = new Vector2(1f, 1f); arcRt.pivot = new Vector2(0.5f, 1f);
        arcRt.offsetMin = new Vector2(224f, -74f); arcRt.offsetMax = new Vector2(-12f, -48f);

        // Clear Numeric Tactical Stat Chips (HP, SPEED, SP — exact values, no misleading progress bars!)
        var statStack = new GameObject("StatBars", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        statStack.transform.SetParent(rightCol.transform, false);
        var ssRt = statStack.GetComponent<RectTransform>();
        ssRt.anchorMin = new Vector2(0f, 1f); ssRt.anchorMax = new Vector2(1f, 1f); ssRt.pivot = new Vector2(0.5f, 1f);
        ssRt.offsetMin = new Vector2(0f, -174f); ssRt.offsetMax = new Vector2(0f, -84f);
        var ssHlg = statStack.GetComponent<HorizontalLayoutGroup>();
        ssHlg.spacing = 12f;
        ssHlg.childControlWidth = true; ssHlg.childControlHeight = true;
        ssHlg.childForceExpandWidth = true; ssHlg.childForceExpandHeight = true;

        CreateBarRow(statStack.transform, "HP",    HpBarColor,  out _hpFill,  out _hpVal);
        CreateBarRow(statStack.transform, "SPEED", SpdBarColor, out _spdFill, out _spdVal);
        CreateBarRow(statStack.transform, "SP",    SpBarColor,  out _spFill,  out _spVal);

        // Generous Scrollable Passive Ability Box (182px tall + vertical ScrollRect so long passives NEVER clip!)
        var passiveBox = new GameObject("PassiveBox", typeof(RectTransform), typeof(Image), typeof(Outline));
        passiveBox.transform.SetParent(rightCol.transform, false);
        var pbRt = passiveBox.GetComponent<RectTransform>();
        pbRt.anchorMin = new Vector2(0f, 1f); pbRt.anchorMax = new Vector2(1f, 1f); pbRt.pivot = new Vector2(0.5f, 1f);
        pbRt.offsetMin = new Vector2(0f, -368f); pbRt.offsetMax = new Vector2(0f, -186f);
        passiveBox.GetComponent<Image>().color = InsetBgColor;
        passiveBox.GetComponent<Image>().raycastTarget = true;
        var pbBorder = passiveBox.GetComponent<Outline>();
        pbBorder.effectColor = BronzeBorderColor;
        pbBorder.effectDistance = new Vector2(1.5f, -1.5f);

        var leftStripe = new GameObject("GoldStripe", typeof(RectTransform), typeof(Image));
        leftStripe.transform.SetParent(passiveBox.transform, false);
        var lsStripeRt = leftStripe.GetComponent<RectTransform>();
        lsStripeRt.anchorMin = new Vector2(0f, 0f); lsStripeRt.anchorMax = new Vector2(0f, 1f); lsStripeRt.pivot = new Vector2(0f, 0.5f);
        lsStripeRt.sizeDelta = new Vector2(5f, 0f);
        leftStripe.GetComponent<Image>().color = GoldTrimColor;
        leftStripe.GetComponent<Image>().raycastTarget = false;

        _passiveTitle = CreateText(passiveBox.transform, "PassiveTitle", "PASSIVE", 19f, GoldBrightColor, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        var ptRt = _passiveTitle.rectTransform;
        ptRt.anchorMin = new Vector2(0f, 1f); ptRt.anchorMax = new Vector2(1f, 1f); ptRt.pivot = new Vector2(0.5f, 1f);
        ptRt.offsetMin = new Vector2(18f, -36f); ptRt.offsetMax = new Vector2(-14f, -8f);

        // ScrollRect viewport for long multi-stack passives
        var pScrollObj = new GameObject("PassiveScroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D));
        pScrollObj.transform.SetParent(passiveBox.transform, false);
        var pScrollRt = pScrollObj.GetComponent<RectTransform>();
        StretchFill(pScrollRt, 18f, 10f, -14f, -38f);

        var pContentObj = new GameObject("PassiveDesc", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(ContentSizeFitter));
        pContentObj.transform.SetParent(pScrollObj.transform, false);
        var pcRt = pContentObj.GetComponent<RectTransform>();
        pcRt.anchorMin = new Vector2(0f, 1f);
        pcRt.anchorMax = new Vector2(1f, 1f);
        pcRt.pivot     = new Vector2(0.5f, 1f);
        pcRt.anchoredPosition = Vector2.zero;
        pcRt.sizeDelta = new Vector2(0f, 140f);

        var pCsf = pContentObj.GetComponent<ContentSizeFitter>();
        pCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        pCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        _passiveDesc = pContentObj.GetComponent<TextMeshProUGUI>();
        _passiveDesc.font = TMP_Settings.defaultFontAsset;
        _passiveDesc.fontSize = 17f;
        _passiveDesc.lineSpacing = 6f;
        _passiveDesc.color = WarmCreamColor;
        _passiveDesc.alignment = TextAlignmentOptions.TopLeft;
        _passiveDesc.textWrappingMode = TextWrappingModes.Normal;
        _passiveDesc.raycastTarget = false;

        var pScroll = pScrollObj.GetComponent<ScrollRect>();
        pScroll.viewport = pScrollRt;
        pScroll.content = pcRt;
        pScroll.horizontal = false;
        pScroll.vertical = true;
        pScroll.scrollSensitivity = 22f;
        pScroll.movementType = ScrollRect.MovementType.Clamped;

        // 3 Skill Slots Row
        var skillsRow = new GameObject("SkillTabsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        skillsRow.transform.SetParent(rightCol.transform, false);
        var skrRt = skillsRow.GetComponent<RectTransform>();
        skrRt.anchorMin = new Vector2(0f, 1f); skrRt.anchorMax = new Vector2(1f, 1f); skrRt.pivot = new Vector2(0.5f, 1f);
        skrRt.offsetMin = new Vector2(0f, -456f); skrRt.offsetMax = new Vector2(0f, -382f);
        var skHlg = skillsRow.GetComponent<HorizontalLayoutGroup>();
        skHlg.spacing = 12f;
        skHlg.childControlWidth = true; skHlg.childControlHeight = true;
        skHlg.childForceExpandWidth = true; skHlg.childForceExpandHeight = true;

        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var tabObj = new GameObject($"SkillSlot_{i}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
            tabObj.transform.SetParent(skillsRow.transform, false);
            var bg = tabObj.GetComponent<Image>();
            bg.color = InsetBgColor;
            var brd = tabObj.GetComponent<Outline>();
            brd.effectColor = BronzeBorderColor;
            brd.effectDistance = new Vector2(1.5f, -1.5f);
            var btn = tabObj.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() => SelectSkillTab(idx));

            var iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconObj.transform.SetParent(tabObj.transform, false);
            var irt = iconObj.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0f, 0.5f); irt.anchorMax = new Vector2(0f, 0.5f); irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(10f, 0f);
            irt.sizeDelta = new Vector2(48f, 48f);
            var icImg = iconObj.GetComponent<Image>();
            icImg.preserveAspect = true; icImg.raycastTarget = false;

            var sName = CreateText(tabObj.transform, "Name", "Skill", 16f, WarmCreamColor, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            sName.textWrappingMode = TextWrappingModes.NoWrap; sName.overflowMode = TextOverflowModes.Ellipsis;
            StretchFill(sName.rectTransform, 66f, 28f, -8f, -6f);

            var sBadge = CreateText(tabObj.transform, "Timing", "INSTANT", 13f, new Color32(0x4E, 0xE2, 0xC0, 0xFF), FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            StretchFill(sBadge.rectTransform, 66f, 8f, -8f, -40f);

            _skillTabButtons.Add(btn);
            _skillTabBgs.Add(bg);
            _skillTabBorders.Add(brd);
            _skillTabIcons.Add(icImg);
            _skillTabNames.Add(sName);
            _skillTabBadges.Add(sBadge);
        }

        // Bottom Skill Detail + 5x5 Tactical Pattern Grid (spacious ~280px height)
        var inspBox = new GameObject("SkillInspectorBox", typeof(RectTransform), typeof(Image), typeof(Outline));
        inspBox.transform.SetParent(rightCol.transform, false);
        var ibRt = inspBox.GetComponent<RectTransform>();
        ibRt.anchorMin = new Vector2(0f, 0f); ibRt.anchorMax = new Vector2(1f, 1f);
        ibRt.offsetMin = new Vector2(0f, 0f); ibRt.offsetMax = new Vector2(0f, -470f);
        inspBox.GetComponent<Image>().color = StageBgColor;
        inspBox.GetComponent<Image>().raycastTarget = false;
        var ibBorder = inspBox.GetComponent<Outline>();
        ibBorder.effectColor = BronzeBorderColor;
        ibBorder.effectDistance = new Vector2(1.5f, -1.5f);

        // Left side of inspector: skill title & description
        _selectedSkillTitle = CreateText(inspBox.transform, "SkillTitle", "Skill", 20f, WarmCreamColor, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        var sttRt = _selectedSkillTitle.rectTransform;
        sttRt.anchorMin = new Vector2(0f, 1f); sttRt.anchorMax = new Vector2(1f, 1f); sttRt.pivot = new Vector2(0.5f, 1f);
        sttRt.offsetMin = new Vector2(18f, -42f); sttRt.offsetMax = new Vector2(-236f, -12f);

        _selectedSkillDesc = CreateText(inspBox.transform, "SkillDesc", string.Empty, 17.5f, MutedCreamColor, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        _selectedSkillDesc.textWrappingMode = TextWrappingModes.Normal;
        _selectedSkillDesc.lineSpacing = 6f;
        _selectedSkillDesc.enableAutoSizing = true; _selectedSkillDesc.fontSizeMin = 14f; _selectedSkillDesc.fontSizeMax = 18f;
        StretchFill(_selectedSkillDesc.rectTransform, 18f, 16f, -236f, -48f);

        // Right side of inspector: 5x5 Tactical Pattern Grid + Legend
        var gridHost = new GameObject("Pattern5x5", typeof(RectTransform), typeof(GridLayoutGroup));
        gridHost.transform.SetParent(inspBox.transform, false);
        var gRt = gridHost.GetComponent<RectTransform>();
        gRt.anchorMin = new Vector2(1f, 0.5f); gRt.anchorMax = new Vector2(1f, 0.5f); gRt.pivot = new Vector2(1f, 0.5f);
        gRt.anchoredPosition = new Vector2(-28f, 16f);
        gRt.sizeDelta = new Vector2(184f, 184f);

        var glg = gridHost.GetComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(34f, 34f);
        glg.spacing = new Vector2(3f, 3f);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 5;

        for (int row = 0; row < 5; row++)
        {
            for (int col = 0; col < 5; col++)
            {
                var cell = new GameObject($"C_{row}_{col}", typeof(RectTransform), typeof(Image), typeof(Outline));
                cell.transform.SetParent(gridHost.transform, false);
                var cImg = cell.GetComponent<Image>();
                cImg.color = PatternEmptyFill;
                cImg.raycastTarget = false;
                var cOut = cell.GetComponent<Outline>();
                cOut.effectColor = new Color32(0x46, 0x3E, 0x38, 0xFF);
                cOut.effectDistance = new Vector2(1f, -1f);
                _patternCells[row, col] = cImg;
            }
        }

        // Compact legend under 5x5 grid
        var legend = CreateText(
            inspBox.transform, "PatternLegend",
            "<color=#D4AF37>\u25A0</color> Self  <color=#3B82F6>\u25A0</color> Range  <color=#E05A3A>\u25A0</color> AoE",
            13f, MutedCreamColor, FontStyles.Bold, TextAlignmentOptions.Center);
        var legRt = legend.rectTransform;
        legRt.anchorMin = new Vector2(1f, 0f); legRt.anchorMax = new Vector2(1f, 0f); legRt.pivot = new Vector2(1f, 0f);
        legRt.anchoredPosition = new Vector2(-10f, 12f);
        legRt.sizeDelta = new Vector2(194f, 22f);

        _rootObj.SetActive(false);
    }

    private void CreateBarRow(Transform parent, string label, Color32 color, out Image fillImg, out TextMeshProUGUI valText)
    {
        fillImg = null;
        var chip = new GameObject($"StatChip_{label}", typeof(RectTransform), typeof(Image), typeof(Outline));
        chip.transform.SetParent(parent, false);

        var chipBg = chip.GetComponent<Image>();
        chipBg.color = InsetBgColor;
        chipBg.raycastTarget = false;

        var chipBorder = chip.GetComponent<Outline>();
        chipBorder.effectColor = BronzeBorderColor;
        chipBorder.effectDistance = new Vector2(1.5f, -1.5f);

        var topAccent = new GameObject("Accent", typeof(RectTransform), typeof(Image));
        topAccent.transform.SetParent(chip.transform, false);
        var aRt = topAccent.GetComponent<RectTransform>();
        aRt.anchorMin = new Vector2(0f, 1f);
        aRt.anchorMax = new Vector2(1f, 1f);
        aRt.pivot     = new Vector2(0.5f, 1f);
        aRt.sizeDelta = new Vector2(0f, 4f);
        var aImg = topAccent.GetComponent<Image>();
        aImg.color = color;
        aImg.raycastTarget = false;

        var lbl = CreateText(chip.transform, "Lbl", label, 15.5f, color, FontStyles.Bold, TextAlignmentOptions.Center);
        var lRt = lbl.rectTransform;
        lRt.anchorMin = new Vector2(0f, 0.56f);
        lRt.anchorMax = new Vector2(1f, 0.94f);
        lRt.offsetMin = new Vector2(4f, 0f);
        lRt.offsetMax = new Vector2(-4f, -4f);

        valText = CreateText(chip.transform, "Val", "0", 26f, WarmCreamColor, FontStyles.Bold, TextAlignmentOptions.Center);
        valText.enableAutoSizing = true;
        valText.fontSizeMin = 17f;
        valText.fontSizeMax = 26f;
        var vRt = valText.rectTransform;
        vRt.anchorMin = new Vector2(0f, 0.06f);
        vRt.anchorMax = new Vector2(1f, 0.58f);
        vRt.offsetMin = new Vector2(4f, 0f);
        vRt.offsetMax = new Vector2(-4f, 0f);
    }

    private static void SetBar(Image fillImg, TextMeshProUGUI valText, int val, float maxRef)
    {
        if (valText != null)
            valText.text = val.ToString();
    }

    private static Button CreateStyledButton(Transform parent, string name, string text, Color32 bg, Color32 border, float size)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
        obj.transform.SetParent(parent, false);
        var img = obj.GetComponent<Image>();
        img.color = bg;
        var outl = obj.GetComponent<Outline>();
        outl.effectColor = border;
        outl.effectDistance = new Vector2(2f, -2f);
        var btn = obj.GetComponent<Button>();
        btn.targetGraphic = img;

        var lbl = CreateText(obj.transform, "Label", text, size, WarmCreamColor, FontStyles.Bold, TextAlignmentOptions.Center);
        StretchFill(lbl.rectTransform, 6f, 0f, -6f, 0f);
        return btn;
    }

    private static TextMeshProUGUI CreateText(Transform parent, string name, string text, float size, Color32 color, FontStyles style, TextAlignmentOptions align)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        var tmp = obj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void StretchFill(RectTransform rt, float left, float bottom, float right, float top)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(right, top);
    }

    private static Sprite GetOrCreatePedestalSprite()
    {
        if (_pedestalSprite != null) return _pedestalSprite;
        const int w = 64, h = 16;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[w * h];
        float cx = (w - 1) * 0.5f, cy = (h - 1) * 0.5f;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = Mathf.Sqrt(Mathf.Pow((x - cx) / cx, 2f) + Mathf.Pow((y - cy) / cy, 2f));
                float a = d <= 1f ? Mathf.Pow(1f - d, 1.4f) : 0f;
                px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        _pedestalSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
        return _pedestalSprite;
    }

    private static Sprite GetOrCreateSlashVfxSprite()
    {
        if (_slashVfxSprite != null) return _slashVfxSprite;
        const int s = 32;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[s * s];
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float nx = (x - 10f) / 18f;
                float ny = (y - 16f) / 14f;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                bool arc = d >= 0.62f && d <= 0.96f && nx > -0.2f;
                px[y * s + x] = arc ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        _slashVfxSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 32f);
        return _slashVfxSprite;
    }
}
