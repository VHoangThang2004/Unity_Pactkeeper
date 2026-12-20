using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Inspector-editable Prefab view for 11_Ranking's Tier Progress Bar widget.
/// Backing prefab: Assets/Resources/UI/Prefabs/RankingProgressWidget.prefab.
/// </summary>
public class RankingProgressWidgetView : MonoBehaviour
{
    public const string ResourcePrefabPath = "UI/Prefabs/RankingProgressWidget";

    [SerializeField] private TextMeshProUGUI progressLabelText;
    [SerializeField] private Image progressFillImage;
    [SerializeField] private Image nextTierBadgeImage;
    [SerializeField] private TextMeshProUGUI nextTierCaptionText;

    public TextMeshProUGUI ProgressLabelText => progressLabelText;
    public Image ProgressFillImage => progressFillImage;
    public Image NextTierBadgeImage => nextTierBadgeImage;
    public TextMeshProUGUI NextTierCaptionText => nextTierCaptionText;
}
