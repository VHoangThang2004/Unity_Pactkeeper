using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Inspector-editable Prefab view for 8_UnitConfig's pixel-art Unit Switcher bar (Left/Right pixel arrows + index counter).
/// Backing prefab: Assets/Resources/UI/Prefabs/UnitConfigSwitcherBar.prefab.
/// </summary>
public class UnitConfigSwitcherBarView : MonoBehaviour
{
    public const string ResourcePrefabPath = "UI/Prefabs/UnitConfigSwitcherBar";

    [SerializeField] private Button prevButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private TextMeshProUGUI counterText;

    public Button PrevButton => prevButton;
    public Button NextButton => nextButton;
    public TextMeshProUGUI CounterText => counterText;
}
