using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>Builds the tooltip of a Shop item card.</summary>
public static class EquipmentTooltipBuilder
{
    public static TooltipData BuildShopItemTooltip(
        ShopTabManager shopManager,
        ShopTabManager.PlayerShopItemDto item,
        int playerGems,
        WeaponDefinitionRegistry weaponRegistry,
        TrinketDefinitionRegistry trinketRegistry,
        UnitPrefabRegistry unitPrefabRegistry)
    {
        if (shopManager == null || item == null || item.reward == null)
            return default;

        string title = shopManager.GetRewardName(item.reward);
        string badgeText = item.reward.type != null ? item.reward.type.ToUpperInvariant() : "ITEM";
        Color badgeColor = TooltipData.NeutralBadgeColor;
        var bodySb = new StringBuilder();

        switch (item.reward.type)
        {
            case "Weapon":
                {
                    var def = weaponRegistry != null ? weaponRegistry.GetDefinition(item.reward.definitionId) : null;
                    badgeText = def != null
                        ? $"T{item.rewardTier} {CombatTooltipBuilder.GetClassNameById(def.classId)}"
                        : $"T{item.rewardTier} WEAPON";
                    badgeColor = TooltipData.DelayedBadgeColor;
                    if (def != null)
                    {
                        string bonuses = FormatStatBonuses(def.statModifiers);
                        bodySb.Append(!string.IsNullOrEmpty(bonuses) ? $"<b>Stats:</b> {bonuses}" : "Equippable class weapon.");
                        bodySb.Append($"\nClass: {CombatTooltipBuilder.GetClassNameById(def.classId)}");
                    }
                    else
                    {
                        bodySb.Append("Equippable weapon added to your armory.");
                    }
                    break;
                }

            case "Trinket":
                {
                    var def = trinketRegistry != null ? trinketRegistry.GetDefinition(item.reward.definitionId) : null;
                    badgeText = $"T{item.rewardTier} TRINKET";
                    badgeColor = TooltipData.InstantBadgeColor;
                    if (def != null)
                    {
                        string bonuses = FormatStatBonuses(def.statModifiers);
                        bodySb.Append(!string.IsNullOrEmpty(bonuses) ? $"<b>Stats:</b> {bonuses}" : "Equippable tactical relic.");
                        bodySb.Append("\nCan be equipped by any unit in Unit Config.");
                    }
                    else
                    {
                        bodySb.Append("Equippable tactical trinket added to your armory.");
                    }
                    break;
                }

            case "Unit":
                {
                    string classLabel = CombatTooltipBuilder.GetClassNameById(item.reward.classId);
                    badgeText = $"T{item.rewardTier} {classLabel}";
                    badgeColor = TooltipData.PassiveBadgeColor;
                    bodySb.Append($"Recruit <b>{title}</b> ({classLabel} class). Duplicate units convert into Gem compensation.");
                    break;
                }

            default: // Gems
                badgeText = "GEMS";
                badgeColor = TooltipData.HalfInstantBadgeColor;
                bodySb.Append($"Grants <b>{item.reward.amount} Gems</b> for Gacha summons and shop purchases.");
                break;
        }

        string limitStr = item.HasPurchaseLimit && item.HasRemainingPurchases
            ? $"  |  {item.remainingPurchases}/{item.purchaseLimit} left"
            : (item.HasPurchaseLimit ? $"  |  Limit {item.purchaseLimit}" : "  |  Unlimited");
        string qtyStr = item.reward.amount > 1 && item.reward.type != "Gems" ? $" (x{item.reward.amount})" : "";
        string statsLine = $"Price: {item.price} Gems{qtyStr}{limitStr}";

        bool soldOut = item.HasPurchaseLimit && item.HasRemainingPurchases && item.remainingPurchases <= 0;
        bool cantAfford = !soldOut && playerGems < item.price;

        string highlight = null;
        Color hiColor = TooltipData.LockRedColor;
        if (soldOut)
            highlight = "Sold out";
        else if (cantAfford)
            highlight = $"Not enough Gems (have {playerGems}, need {item.price})";

        return new TooltipData
        {
            Title = title,
            BadgeText = badgeText,
            BadgeColor = badgeColor,
            StatsLine = statsLine,
            BodyText = bodySb.ToString(),
            HighlightLine = highlight,
            HighlightColor = hiColor,
            FooterHint = soldOut ? "No purchases remaining" : "Click to Purchase"
        };
    }

    private static string FormatStatBonuses(EquipmentStatModifiersDto mods)
    {
        if (mods == null) return string.Empty;
        var parts = new List<string>();
        if (mods.maxHP != 0)            parts.Add(FormatSigned(mods.maxHP, "HP", ""));
        if (mods.speed != 0)            parts.Add(FormatSigned(mods.speed, "SPD", ""));
        if (mods.maxSkillPoint != 0)    parts.Add(FormatSigned(mods.maxSkillPoint, "Max SP", ""));
        if (mods.damageMultiplier != 0) parts.Add(FormatSigned(mods.damageMultiplier, "DMG", "%"));
        if (mods.damageReduction != 0)  parts.Add(FormatSigned(mods.damageReduction, "DEF", "%"));
        return string.Join("  |  ", parts);
    }

    private static string FormatSigned(int val, string label, string suffix)
    {
        string sign = val > 0 ? "+" : "";
        return $"{sign}{val}{suffix} {label}";
    }
}
