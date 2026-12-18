using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Prefab script for a single rank tier card in the horizontal scroll popup.
/// Displays: rank badge, rank name, and min score required.
/// The lock overlay hides once the viewed player has reached this tier.
/// </summary>
public class RankTierCard : MonoBehaviour
{
    [Header("UI Elements")]
    [SerializeField] private Image    rankBadgeImage;     // Rank badge icon (large display)
    [SerializeField] private TMP_Text rankNameText;       // "Beginner", "Master", "Pactkeeper", etc.
    [SerializeField] private TMP_Text minScoreText;       // "Required: 3000 points"
    [SerializeField] private GameObject loreLockedOverlay;

    public void Setup(RankingManager.RankTierDisplayData data, int playerRankTier)
    {
        if (rankBadgeImage != null && data.badgeSprite != null)
            rankBadgeImage.sprite = data.badgeSprite;

        if (rankNameText != null)
            rankNameText.text = data.rankName;

        if (minScoreText != null)
        {
            if (data.tier == -1)
                minScoreText.text = "No requirement";
            else
                minScoreText.text = $"Required: {data.minScore}+ points";
        }

        bool unlocked = data.tier <= playerRankTier;
        if (loreLockedOverlay != null)
            loreLockedOverlay.SetActive(!unlocked);

        bool isCurrent = data.tier == playerRankTier;
        ApplyCurrentTierHighlight(isCurrent);
    }

    private void ApplyCurrentTierHighlight(bool isCurrent)
    {
        var outline = GetComponent<Outline>();
        if (isCurrent)
        {
            if (outline == null) outline = gameObject.AddComponent<Outline>();
            outline.enabled = true;
            outline.effectColor = new Color32(0xFF, 0xD7, 0x00, 0xFF); // Glowing gold border
            outline.effectDistance = new Vector2(3f, -3f);
        }
        else if (outline != null)
        {
            outline.enabled = false;
        }

        Transform existingPill = transform.Find("CurrentTierPill");
        if (!isCurrent)
        {
            if (existingPill != null) existingPill.gameObject.SetActive(false);
            return;
        }

        if (existingPill != null)
        {
            existingPill.gameObject.SetActive(true);
            existingPill.SetAsLastSibling();
            return;
        }

        var pillObj = new GameObject("CurrentTierPill", typeof(RectTransform), typeof(Image), typeof(Outline));
        pillObj.transform.SetParent(transform, false);
        pillObj.transform.SetAsLastSibling();

        var rt = pillObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot     = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -8f);
        rt.sizeDelta = new Vector2(104f, 24f);

        var bg = pillObj.GetComponent<Image>();
        bg.color = new Color32(0x1D, 0x52, 0x33, 0xFA);
        bg.raycastTarget = false;

        var brd = pillObj.GetComponent<Outline>();
        brd.effectColor = new Color32(0xFF, 0xD7, 0x00, 0xFF);
        brd.effectDistance = new Vector2(1.5f, -1.5f);

        var lblObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(pillObj.transform, false);
        var lrt = lblObj.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;

        var tmp = lblObj.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = "CURRENT";
        tmp.fontSize = 13f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = new Color32(0xFF, 0xE6, 0x80, 0xFF);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
    }
}
