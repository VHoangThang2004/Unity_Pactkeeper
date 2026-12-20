using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Prefab script for a single leaderboard entry in the ranking list.
/// Displays: rank position, username, level, rank badge icon, and score.
/// Clicking shows player detail in the right panel via RankingManager.
/// </summary>
public class LeaderboardEntryCard : MonoBehaviour
{
    [Header("UI Elements")]
    [SerializeField] private TMP_Text rankPositionText;  // "1", "2", "3", etc.
    [SerializeField] private TMP_Text usernameText;      // Player username
    [SerializeField] private TMP_Text levelText;         // "Lv 12"
    [SerializeField] private Image    rankBadgeImage;    // Sprite tương ứng với rank tier (7 bậc + Unranked)
    [SerializeField] private TMP_Text rankNameText;      // "Beginner", "Master", "Pactkeeper", etc.
    [SerializeField] private TMP_Text scoreText;         // Điểm số (rating/MMR)

    [Header("Visual Feedback")]
    [SerializeField] private Image    backgroundImage;   // Card background
    [SerializeField] private Image    numberFrame;
    [Tooltip("0 = Top 1, 1 = Top 2, 2 = Top 3, 3 = Rank 4+")]
    [SerializeField] private Sprite[] backgroundSprites = new Sprite[4];
    [Tooltip("0 = Top 1, 1 = Top 2, 2 = Top 3, 3 = Rank 4+")]
    [SerializeField] private Sprite[] numberFrameSprites = new Sprite[4];
    [SerializeField] private Color    normalColor = new Color(0.2f, 0.2f, 0.2f, 0.8f);
    [SerializeField] private Color    highlightColor = new Color(0.3f, 0.3f, 0.4f, 0.9f);
    [SerializeField] private Color    topThreeColor = new Color(0.4f, 0.3f, 0.1f, 0.9f);

    // ── Runtime ───────────────────────────────────────────────────────────────

    private RankingManager.LeaderboardEntryData data;
    private RankingManager manager;

    // ── Setup ─────────────────────────────────────────────────────────────────

    public void Setup(RankingManager.LeaderboardEntryData entryData, RankingManager rankingManager)
    {
        data    = entryData;
        manager = rankingManager;

        // Rank position
        if (rankPositionText != null)
        {
            rankPositionText.text = entryData.position.ToString();
            rankPositionText.fontStyle = entryData.position <= 3 ? FontStyles.Bold : FontStyles.Normal;
            rankPositionText.color = entryData.position switch
            {
                1 => new Color32(0xFF, 0xDF, 0x5A, 0xFF), // Gold
                2 => new Color32(0xE2, 0xEB, 0xF5, 0xFF), // Silver
                3 => new Color32(0xF0, 0xA4, 0x62, 0xFF), // Bronze
                _ => new Color32(0xFF, 0xF3, 0xD6, 0xFF)
            };
        }

        // Username (never clip with "[YOU]" suffix; highlight current player in warm gold instead)
        if (usernameText != null)
        {
            usernameText.text = entryData.username;
            usernameText.textWrappingMode = TextWrappingModes.NoWrap;
            usernameText.overflowMode = TextOverflowModes.Ellipsis;
            usernameText.color = entryData.isCurrentPlayer
                ? new Color32(0xFF, 0xDE, 0x6A, 0xFF)
                : Color.white;
        }

        // Level (prevent "Lv\n2" wrapping on 2-digit or wider glyphs)
        if (levelText != null)
        {
            levelText.text = $"Lv {entryData.level}";
            levelText.textWrappingMode = TextWrappingModes.NoWrap;
            levelText.overflowMode = TextOverflowModes.Overflow;
        }

        // Rank badge sprite — RankingManager sẽ cung cấp sprite array theo tier
        if (rankBadgeImage != null && entryData.rankBadgeSprite != null)
            rankBadgeImage.sprite = entryData.rankBadgeSprite;

        // Rank name
        if (rankNameText != null)
            rankNameText.text = entryData.rankName;

        // Score (cohesive warm gold/cream instead of harsh legacy red)
        if (scoreText != null)
        {
            scoreText.text = entryData.score.ToString();
            scoreText.color = entryData.position <= 3 || entryData.isCurrentPlayer
                ? new Color32(0xFF, 0xDF, 0x66, 0xFF)
                : new Color32(0xFF, 0xF3, 0xD6, 0xFF);
        }

        ApplyPlacementArt(entryData.position, entryData.isCurrentPlayer);
    }

    static int PlacementIndex(int position)
    {
        if (position <= 1) return 0;
        if (position == 2) return 1;
        if (position == 3) return 2;
        return 3;
    }

    static Sprite SpriteAt(Sprite[] sprites, int index)
    {
        if (sprites == null || index < 0 || index >= sprites.Length) return null;
        return sprites[index];
    }

    void ApplyPlacementArt(int position, bool isCurrentPlayer)
    {
        int index = PlacementIndex(position);
        Sprite background = SpriteAt(backgroundSprites, index);
        if (backgroundImage != null)
        {
            if (background != null)
            {
                backgroundImage.sprite = background;
                backgroundImage.color = position switch
                {
                    1 => new Color(1.00f, 0.96f, 0.80f, 1f), // Subtle Gold metallic tint
                    2 => new Color(0.92f, 0.96f, 1.00f, 1f), // Subtle Silver metallic tint
                    3 => new Color(1.00f, 0.89f, 0.78f, 1f), // Subtle Bronze metallic tint
                    _ => isCurrentPlayer ? new Color(1.00f, 0.95f, 0.82f, 1f) : Color.white
                };
            }
            else
            {
                backgroundImage.color = position switch
                {
                    1 => new Color32(0x4E, 0x3D, 0x16, 0xF0),
                    2 => new Color32(0x36, 0x3F, 0x4A, 0xF0),
                    3 => new Color32(0x47, 0x2E, 0x1D, 0xF0),
                    _ => isCurrentPlayer ? new Color32(0x3B, 0x30, 0x18, 0xF0) : normalColor
                };
            }
        }

        Sprite frame = SpriteAt(numberFrameSprites, index);
        if (numberFrame != null && frame != null)
        {
            numberFrame.sprite = frame;
            numberFrame.color = position switch
            {
                1 => new Color32(0xFF, 0xE6, 0x80, 0xFF),
                2 => new Color32(0xDF, 0xEC, 0xF8, 0xFF),
                3 => new Color32(0xF0, 0xAE, 0x74, 0xFF),
                _ => Color.white
            };
        }

        // Crisp metallic border for Top-3 or current player row
        if (position <= 3 || isCurrentPlayer)
        {
            var outline = gameObject.GetOrAddComponent<Outline>();
            outline.enabled = true;
            outline.effectColor = isCurrentPlayer
                ? new Color32(0xFF, 0xD7, 0x00, 0xFF)
                : position switch
                {
                    1 => new Color32(0xFF, 0xD7, 0x00, 0xE6), // Gold
                    2 => new Color32(0xD8, 0xE2, 0xEC, 0xD8), // Silver
                    _ => new Color32(0xE0, 0x91, 0x53, 0xD8)  // Bronze
                };
            outline.effectDistance = isCurrentPlayer ? new Vector2(2.5f, -2.5f) : new Vector2(2f, -2f);
        }
    }

    bool HasPlacementSprite()
    {
        return data != null && SpriteAt(backgroundSprites, PlacementIndex(data.position)) != null;
    }

    // ── Click ─────────────────────────────────────────────────────────────────

    public void OnClick()
    {
        if (data == null || manager == null) return;
        manager.OnEntryCardClicked(data);
    }

    // ── Hover (optional visual feedback) ──────────────────────────────────────

    public void OnPointerEnter()
    {
        if (backgroundImage != null && data.position > 3 && !HasPlacementSprite())
            backgroundImage.color = highlightColor;
    }

    public void OnPointerExit()
    {
        if (backgroundImage != null && data.position > 3 && !HasPlacementSprite())
            backgroundImage.color = normalColor;
    }
}
