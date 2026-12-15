using UnityEngine;

/// <summary>
/// Lightweight data payload rendered by HoverTooltipUI.
/// All optional sections collapse cleanly when null or empty.
/// </summary>
public struct TooltipData
{
    public static readonly Color InstantBadgeColor     = new Color32(0x4E, 0xE2, 0xC0, 0xFF); // #4EE2C0 cyan
    public static readonly Color HalfInstantBadgeColor = new Color32(0x6D, 0xB8, 0xFF, 0xFF); // #6DB8FF sky blue
    public static readonly Color DelayedBadgeColor     = new Color32(0xF5, 0xA6, 0x23, 0xFF); // #F5A623 amber
    public static readonly Color PassiveBadgeColor     = new Color32(0xE8, 0xC4, 0x5A, 0xFF); // #E8C45A gold
    public static readonly Color AllyBadgeColor        = new Color32(0x52, 0xA8, 0xFF, 0xFF); // #52A8FF blue
    public static readonly Color EnemyBadgeColor       = new Color32(0xFF, 0x5A, 0x5A, 0xFF); // #FF5A5A red
    public static readonly Color NeutralBadgeColor     = new Color32(0xC8, 0xA2, 0x52, 0xFF); // #C8A252 bronze-gold

    public static readonly Color ForecastGoldColor     = new Color32(0xFF, 0xD9, 0x66, 0xFF); // #FFD966 bright gold
    public static readonly Color LockRedColor          = new Color32(0xFF, 0x6B, 0x6B, 0xFF); // #FF6B6B soft red

    public string Title;
    public string BadgeText;
    public Color BadgeColor;
    public string StatsLine;
    public string BodyText;
    public string HighlightLine;
    public Color HighlightColor;
    public string FooterHint;
    public RectTransform AnchorRect;
    public bool PreferDockBelow;

    public bool HasContent =>
        !string.IsNullOrWhiteSpace(Title) ||
        !string.IsNullOrWhiteSpace(StatsLine) ||
        !string.IsNullOrWhiteSpace(BodyText) ||
        !string.IsNullOrWhiteSpace(HighlightLine);
}
