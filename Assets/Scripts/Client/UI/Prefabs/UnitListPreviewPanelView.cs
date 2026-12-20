using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Inspector-editable Prefab view for 7_UnitList's Right-Column Quick-Preview Panel.
/// Backing prefab: Assets/Resources/UI/Prefabs/UnitListPreviewPanel.prefab.
/// </summary>
public class UnitListPreviewPanelView : MonoBehaviour
{
    public const string ResourcePrefabPath = "UI/Prefabs/UnitListPreviewPanel";

    [Header("Stage")]
    [SerializeField] private Image portraitImage;
    [SerializeField] private GameObject lockOverlay;
    [SerializeField] private Image lockIconImage;

    [Header("Identity")]
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI roleTagText;

    [Header("Numeric Stat Chips")]
    [SerializeField] private TextMeshProUGUI hpValueText;
    [SerializeField] private TextMeshProUGUI speedValueText;
    [SerializeField] private TextMeshProUGUI spValueText;

    [Header("Passive Box")]
    [SerializeField] private TextMeshProUGUI passiveTitleText;
    [SerializeField] private TextMeshProUGUI passiveDescText;

    [Header("Action Buttons")]
    [SerializeField] private Button deployToggleButton;
    [SerializeField] private Image deployToggleBg;
    [SerializeField] private TextMeshProUGUI deployToggleLabel;
    [SerializeField] private Button configureButton;
    [SerializeField] private Button gachaButton;

    public Image PortraitImage => portraitImage;
    public GameObject LockOverlay => lockOverlay;
    public Image LockIconImage => lockIconImage;
    public TextMeshProUGUI NameText => nameText;
    public TextMeshProUGUI RoleTagText => roleTagText;
    public TextMeshProUGUI HpValueText => hpValueText;
    public TextMeshProUGUI SpeedValueText => speedValueText;
    public TextMeshProUGUI SpValueText => spValueText;
    public TextMeshProUGUI PassiveTitleText => passiveTitleText;
    public TextMeshProUGUI PassiveDescText => passiveDescText;
    public Button DeployToggleButton => deployToggleButton;
    public Image DeployToggleBg => deployToggleBg;
    public TextMeshProUGUI DeployToggleLabel => deployToggleLabel;
    public Button ConfigureButton => configureButton;
    public Button GachaButton => gachaButton;
}
