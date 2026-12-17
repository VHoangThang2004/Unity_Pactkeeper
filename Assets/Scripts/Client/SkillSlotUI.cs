using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SkillSlotUI : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;

    [Header("Slot Config")]
    [SerializeField] private SkillSlotType slotType;

    [Header("UI")]
    [SerializeField] private Image icon;

    public enum SkillSlotType { Weapon, Class, Trinket, UniquePassive, Movement }

    private static readonly Color AvailableIconColor   = Color.white;
    private static readonly Color UnavailableIconColor = new Color(0.42f, 0.42f, 0.46f, 0.78f);
    private static readonly Color EmptySlotIconColor   = new Color(0.35f, 0.35f, 0.38f, 0.55f);
    private static readonly Color TagStripBgColor      = new Color(0.08f, 0.06f, 0.06f, 0.86f);

    private Selectable _selectable;
    private GameObject _unavailableTagRoot;
    private Image _unavailableTagBg;
    private TextMeshProUGUI _unavailableTagText;

    public int BoundSkillId => GetSkillId();
    public SkillSlotType SlotType => slotType;

    private void Awake()
    {
        EnsureHoverTooltip();
    }

    private void OnEnable()
    {
        EnsureHoverTooltip();
    }

    private void EnsureHoverTooltip()
    {
        if (_selectable == null)
            _selectable = GetComponent<Selectable>() ?? GetComponentInParent<Selectable>();

        RectTransform anchor = transform as RectTransform;
        UIHoverTooltipTrigger.Attach(
            gameObject,
            () => CombatTooltipBuilder.BuildSkillSlotTooltip(session, scene, slotType, GetSkillId(), _selectable, anchor),
            delay: 0.06f,
            anchor: anchor);
    }

    int GetSkillId()
    {
        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        if (unit == null) return -1;
        return slotType switch
        {
            SkillSlotType.Weapon => unit.WeaponSkillId,
            SkillSlotType.Class => unit.ClassSkillId,
            SkillSlotType.Trinket => unit.TrinketSkillId,
            SkillSlotType.UniquePassive => unit.PassiveSkillId,
            SkillSlotType.Movement => unit.MovementSkillId,
            _ => -1
        };
    }

    public void OnSelect()
    {
        int skillId = GetSkillId();
        if (skillId <= 0)
        {
            if (!TutorialContext.IsGuidedBattleTutorial)
                CombatActionNoticeUI.Show("No skill equipped", CombatNoticeTone.Warning);
            return;
        }

        // Passive skills cannot be selected as active targeting actions; inspect them instead
        // so the unit's active move/attack targeting range is preserved without warning spam.
        if (slotType == SkillSlotType.UniquePassive)
        {
            OnInspect();
            return;
        }

        scene.clientInteractionSystem.HandleDecisionSelectSkill(skillId);
    }

    public void OnInspect()
    {
        int skillId = GetSkillId();
        if (skillId <= 0)
        {
            if (!TutorialContext.IsGuidedBattleTutorial)
                CombatActionNoticeUI.Show("No skill equipped", CombatNoticeTone.Warning);
            return;
        }
        SkillDefinition skill = scene.skillLibrary.Get(skillId);
        if (skill == null) return;
        Debug.Log($"[Inspect] {skill.skillName} — {skill.skillPointCost} SP, x{skill.stepCostMultiplier} step");

        scene.clientInteractionSystem.HandleDecisionInspectSkill(skillId);
    }

    public void RefreshIcon()
    {
        EnsureHoverTooltip();
        int skillId = GetSkillId();
        if (skillId <= 0)
        {
            if (icon != null)
            {
                icon.sprite = scene.visualController.noSkillIcon;
                icon.color = EmptySlotIconColor;
            }
            SetUnavailableBadge(false, string.Empty, Color.white);
            return;
        }

        SkillDefinition skill = scene.skillLibrary.Get(skillId);
        if (icon != null)
            icon.sprite = skill != null ? skill.icon : scene.visualController.noSkillIcon;

        UnitData unit = session != null ? session.GetUnitDataById(session.selectedUnitId) : null;
        var availability = SkillAvailabilityChecker.Evaluate(session, scene, unit, skillId, slotType);

        if (availability.CanUse || availability.Reason == SkillUnavailableReason.PassiveOnly)
        {
            if (icon != null) icon.color = AvailableIconColor;
            SetUnavailableBadge(false, string.Empty, Color.white);
        }
        else
        {
            if (icon != null) icon.color = UnavailableIconColor;
            bool showTag = !string.IsNullOrEmpty(availability.ShortTag);
            SetUnavailableBadge(showTag, availability.ShortTag, availability.TagColor);
        }
    }

    private void EnsureUnavailableBadge()
    {
        if (_unavailableTagRoot != null)
            return;

        Transform parent = icon != null ? icon.transform : transform;
        _unavailableTagRoot = new GameObject("AvailabilityBadge", typeof(RectTransform), typeof(Image));
        _unavailableTagRoot.transform.SetParent(parent, false);

        var rect = _unavailableTagRoot.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.06f, 0.04f);
        rect.anchorMax = new Vector2(0.94f, 0.30f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        _unavailableTagBg = _unavailableTagRoot.GetComponent<Image>();
        _unavailableTagBg.color = TagStripBgColor;
        _unavailableTagBg.raycastTarget = false;

        var txtObj = new GameObject("TagText", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(_unavailableTagRoot.transform, false);
        var txtRect = txtObj.GetComponent<RectTransform>();
        txtRect.anchorMin = Vector2.zero;
        txtRect.anchorMax = Vector2.one;
        txtRect.offsetMin = new Vector2(2f, 0f);
        txtRect.offsetMax = new Vector2(-2f, 0f);

        _unavailableTagText = txtObj.GetComponent<TextMeshProUGUI>();
        _unavailableTagText.fontStyle = FontStyles.Bold;
        _unavailableTagText.alignment = TextAlignmentOptions.Center;
        _unavailableTagText.enableAutoSizing = true;
        _unavailableTagText.fontSizeMin = 9f;
        _unavailableTagText.fontSizeMax = 15f;
        _unavailableTagText.textWrappingMode = TextWrappingModes.NoWrap;
        _unavailableTagText.raycastTarget = false;

        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            var anyTmp = FindAnyObjectByType<TMP_Text>();
            if (anyTmp != null) font = anyTmp.font;
        }
        if (font != null)
            _unavailableTagText.font = font;
    }

    private void SetUnavailableBadge(bool visible, string tag, Color color)
    {
        if (!visible)
        {
            if (_unavailableTagRoot != null && _unavailableTagRoot.activeSelf)
                _unavailableTagRoot.SetActive(false);
            return;
        }

        EnsureUnavailableBadge();
        if (_unavailableTagText != null)
        {
            _unavailableTagText.text = tag;
            _unavailableTagText.color = color;
        }
        if (_unavailableTagRoot != null)
        {
            _unavailableTagRoot.transform.SetAsLastSibling();
            if (!_unavailableTagRoot.activeSelf)
                _unavailableTagRoot.SetActive(true);
        }
    }
}