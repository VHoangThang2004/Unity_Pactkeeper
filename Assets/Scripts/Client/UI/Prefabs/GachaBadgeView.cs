using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Reusable Inspector-editable Prefab view for pixel-art plaques & corner ribbons
/// (Gacha Pity Counter, Banner Timer, SAVE 100 ribbon, NEW! badge, DEPLOYED ribbon).
/// Backing prefabs:
///   - Assets/Resources/UI/Prefabs/GachaInfoPill.prefab
///   - Assets/Resources/UI/Prefabs/GachaRibbonBadge.prefab
/// </summary>
public class GachaBadgeView : MonoBehaviour
{
    public const string InfoPillPrefabPath = "UI/Prefabs/GachaInfoPill";
    public const string RibbonBadgePrefabPath = "UI/Prefabs/GachaRibbonBadge";

    [SerializeField] private Image backgroundImage;
    [SerializeField] private TextMeshProUGUI labelText;

    public Image BackgroundImage => backgroundImage;
    public TextMeshProUGUI LabelText => labelText;

    public void SetText(string text)
    {
        if (labelText != null)
            labelText.text = text ?? string.Empty;
    }
}
