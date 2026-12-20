using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Inspector-editable Prefab view for 9_Gacha's Interactive Unit Showcase Preview Modal.
/// Backing prefab: Assets/Resources/UI/Prefabs/GachaUnitPreviewModal.prefab.
/// </summary>
public class GachaUnitPreviewModalView : MonoBehaviour
{
    public const string ResourcePrefabPath = "UI/Prefabs/GachaUnitPreviewModal";

    [Header("Modal Shell")]
    [SerializeField] private Button backdropCloseButton;
    [SerializeField] private Button closeButton;

    [Header("Left Stage")]
    [SerializeField] private GameObject switcherBar;
    [SerializeField] private Button prevUnitButton;
    [SerializeField] private Button nextUnitButton;
    [SerializeField] private TextMeshProUGUI switcherCounterText;
    [SerializeField] private Image pedestalImage;
    [SerializeField] private Image unitPortraitImage;
    [SerializeField] private Image vfxBurstImage;
    [SerializeField] private TextMeshProUGUI stanceLabelText;
    [SerializeField] private Button idleButton;
    [SerializeField] private Button testSkillButton;

    [Header("Right Tactical Profile")]
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI starsText;
    [SerializeField] private TextMeshProUGUI archetypeText;
    [SerializeField] private TextMeshProUGUI hpValueText;
    [SerializeField] private TextMeshProUGUI speedValueText;
    [SerializeField] private TextMeshProUGUI spValueText;
    [SerializeField] private TextMeshProUGUI passiveTitleText;
    [SerializeField] private TextMeshProUGUI passiveDescText;

    [Header("Skill Slots (3)")]
    [SerializeField] private Button[] skillSlotButtons;
    [SerializeField] private Image[] skillSlotBgs;
    [SerializeField] private Image[] skillSlotIcons;
    [SerializeField] private TextMeshProUGUI[] skillSlotNames;
    [SerializeField] private TextMeshProUGUI[] skillSlotBadges;

    [Header("Skill Inspector & 5x5 Grid")]
    [SerializeField] private TextMeshProUGUI selectedSkillTitleText;
    [SerializeField] private TextMeshProUGUI selectedSkillDescText;
    [SerializeField] private Transform patternGridContainer;

    public Button BackdropCloseButton => backdropCloseButton;
    public Button CloseButton => closeButton;
    public GameObject SwitcherBar => switcherBar;
    public Button PrevUnitButton => prevUnitButton;
    public Button NextUnitButton => nextUnitButton;
    public TextMeshProUGUI SwitcherCounterText => switcherCounterText;
    public Image PedestalImage => pedestalImage;
    public Image UnitPortraitImage => unitPortraitImage;
    public Image VfxBurstImage => vfxBurstImage;
    public TextMeshProUGUI StanceLabelText => stanceLabelText;
    public Button IdleButton => idleButton;
    public Button TestSkillButton => testSkillButton;
    public TextMeshProUGUI NameText => nameText;
    public TextMeshProUGUI StarsText => starsText;
    public TextMeshProUGUI ArchetypeText => archetypeText;
    public TextMeshProUGUI HpValueText => hpValueText;
    public TextMeshProUGUI SpeedValueText => speedValueText;
    public TextMeshProUGUI SpValueText => spValueText;
    public TextMeshProUGUI PassiveTitleText => passiveTitleText;
    public TextMeshProUGUI PassiveDescText => passiveDescText;
    public Button[] SkillSlotButtons => skillSlotButtons;
    public Image[] SkillSlotBgs => skillSlotBgs;
    public Image[] SkillSlotIcons => skillSlotIcons;
    public TextMeshProUGUI[] SkillSlotNames => skillSlotNames;
    public TextMeshProUGUI[] SkillSlotBadges => skillSlotBadges;
    public TextMeshProUGUI SelectedSkillTitleText => selectedSkillTitleText;
    public TextMeshProUGUI SelectedSkillDescText => selectedSkillDescText;
    public Transform PatternGridContainer => patternGridContainer;
}
