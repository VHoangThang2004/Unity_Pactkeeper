using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Builds rich TooltipData for 8_UnitConfig (Equipped Slots, OptionItem skill & equipment rows
/// with live green/red stat delta comparison, Passive panel) and Shop item cards.
/// </summary>
public static class EquipmentTooltipBuilder
{
    private const string GreenHex = "#5CE67A";
    private const string RedHex   = "#FF6B6B";
    private const string MutedHex = "#CFC7B8";

    // -------------------------------------------------------
    // 1. Equipped Slot Hover Tooltip (8_UnitConfig)
    // -------------------------------------------------------

    public static TooltipData BuildEquippedSlotTooltip(
        UnitConfigManager manager,
        SlotConfig.SlotType slotType,
        RectTransform anchorRect)
    {
        if (manager == null || manager.CurrentUnit == null)
            return default;

        switch (slotType)
        {
            case SlotConfig.SlotType.MovementSkill:
                return BuildEquippedSkillSlot(manager, manager.CurrentUnit.equippedMovementSkillId, "Movement Slot", anchorRect);

            case SlotConfig.SlotType.ClassSkill:
                return BuildEquippedSkillSlot(manager, manager.CurrentUnit.equippedClassSkillId, "Class Skill Slot", anchorRect);

            case SlotConfig.SlotType.Weapon:
                if (manager.CurrentUnit.equippedWeapon == null || manager.CurrentUnit.equippedWeapon.definitionId <= 0)
                {
                    return new TooltipData
                    {
                        Title = "Weapon Slot",
                        BadgeText = "EMPTY",
                        BadgeColor = TooltipData.NeutralBadgeColor,
                        BodyText = "No weapon equipped on this unit.",
                        FooterHint = "Click to choose a Weapon",
                        AnchorRect = anchorRect
                    };
                }
                {
                    var def = manager.WeaponDefinitions?.Find(w => w.weaponId == manager.CurrentUnit.equippedWeapon.definitionId);
                    string wName = def?.name ?? $"Weapon #{manager.CurrentUnit.equippedWeapon.definitionId}";
                    string classBadge = def != null ? CombatTooltipBuilder.GetClassNameById(def.classId) : "WEAPON";
                    string statsLine = FormatEquipmentStatsLine(def?.statModifiers, manager.CurrentUnit.equippedWeapon);
                    string body = BuildGrantedSkillSnippet(manager, def != null ? def.skillId : manager.CurrentUnit.equippedWeapon.skillId);
                    return new TooltipData
                    {
                        Title = wName,
                        BadgeText = classBadge,
                        BadgeColor = TooltipData.DelayedBadgeColor,
                        StatsLine = statsLine,
                        BodyText = body,
                        FooterHint = "Click to inspect or swap Weapon",
                        AnchorRect = anchorRect
                    };
                }

            case SlotConfig.SlotType.Trinket:
                if (manager.CurrentUnit.equippedTrinket == null || manager.CurrentUnit.equippedTrinket.definitionId <= 0)
                {
                    return new TooltipData
                    {
                        Title = "Trinket Slot",
                        BadgeText = "EMPTY",
                        BadgeColor = TooltipData.NeutralBadgeColor,
                        BodyText = "No trinket equipped on this unit.",
                        FooterHint = "Click to choose a Trinket",
                        AnchorRect = anchorRect
                    };
                }
                {
                    var def = manager.TrinketDefinitions?.Find(t => t.trinketId == manager.CurrentUnit.equippedTrinket.definitionId);
                    string tName = def?.name ?? $"Trinket #{manager.CurrentUnit.equippedTrinket.definitionId}";
                    string statsLine = FormatEquipmentStatsLine(def?.statModifiers, manager.CurrentUnit.equippedTrinket);
                    string body = BuildGrantedSkillSnippet(manager, def != null ? def.skillId : manager.CurrentUnit.equippedTrinket.skillId);
                    return new TooltipData
                    {
                        Title = tName,
                        BadgeText = "TRINKET",
                        BadgeColor = TooltipData.InstantBadgeColor,
                        StatsLine = statsLine,
                        BodyText = body,
                        FooterHint = "Click to inspect or swap Trinket",
                        AnchorRect = anchorRect
                    };
                }
        }

        return default;
    }

    private static TooltipData BuildEquippedSkillSlot(
        UnitConfigManager manager,
        int skillId,
        string emptyTitle,
        RectTransform anchorRect)
    {
        if (skillId <= 0)
        {
            return new TooltipData
            {
                Title = emptyTitle,
                BadgeText = "EMPTY",
                BadgeColor = TooltipData.NeutralBadgeColor,
                BodyText = "No skill equipped in this slot.",
                FooterHint = "Click to choose a skill",
                AnchorRect = anchorRect
            };
        }

        var skill = manager.skillLibrary != null ? manager.skillLibrary.Get(skillId) : null;
        if (skill == null)
            return default;

        ResolveSkillTiming(skill, manager.effectRegistry, out string badge, out Color badgeColor);
        string stats = $"Cost: {skill.skillPointCost} SP  |  Step x{skill.stepCostMultiplier:0.##}";
        string body = DescribeSkillForConfig(manager, skill);

        return new TooltipData
        {
            Title = skill.skillName,
            BadgeText = badge,
            BadgeColor = badgeColor,
            StatsLine = stats,
            BodyText = body,
            FooterHint = "Click to inspect pattern or change",
            AnchorRect = anchorRect
        };
    }

    public static TooltipData BuildUnitPassiveTooltip(UnitConfigManager manager, RectTransform anchorRect)
    {
        if (manager?.CurrentUnit == null || manager.CurrentUnit.passiveSkillId <= 0)
            return default;

        var skill = manager.skillLibrary != null ? manager.skillLibrary.Get(manager.CurrentUnit.passiveSkillId) : null;
        if (skill == null)
            return default;

        return new TooltipData
        {
            Title = skill.skillName,
            BadgeText = "PASSIVE",
            BadgeColor = TooltipData.PassiveBadgeColor,
            StatsLine = "Unique Passive  |  Always Active",
            BodyText = DescribeSkillForConfig(manager, skill),
            AnchorRect = anchorRect
        };
    }

    // -------------------------------------------------------
    // 2. OptionItem Hover Tooltips (Skills, Weapons, Trinkets, Unequip)
    // -------------------------------------------------------

    public static TooltipData BuildSkillOptionTooltip(
        UnitConfigManager manager,
        int skillId,
        int classId,
        bool isEquipped)
    {
        if (manager == null || manager.skillLibrary == null)
            return default;

        var skill = manager.skillLibrary.Get(skillId);
        if (skill == null)
            return default;

        ResolveSkillTiming(skill, manager.effectRegistry, out string badge, out Color badgeColor);
        string classLabel = classId > 0 ? $"{CombatTooltipBuilder.GetClassNameById(classId)}  |  " : "";
        string stats = $"{classLabel}Cost: {skill.skillPointCost} SP  |  Step x{skill.stepCostMultiplier:0.##}";
        string body = DescribeSkillForConfig(manager, skill);

        return new TooltipData
        {
            Title = skill.skillName,
            BadgeText = badge,
            BadgeColor = badgeColor,
            StatsLine = stats,
            BodyText = body,
            HighlightLine = isEquipped ? "Currently equipped" : null,
            HighlightColor = TooltipData.ForecastGoldColor,
            FooterHint = isEquipped ? "Already active on this unit" : "Click to Equip"
        };
    }

    public static TooltipData BuildWeaponOptionTooltip(
        UnitConfigManager manager,
        WeaponDefinitionDto candidate,
        bool isThisUnit,
        bool equippedByOther)
    {
        if (manager == null || candidate == null)
            return default;

        string classBadge = CombatTooltipBuilder.GetClassNameById(candidate.classId);
        var current = manager.CurrentUnit?.equippedWeapon;
        bool hasCurrent = current != null && current.definitionId > 0;

        string statsLine = FormatStatBonuses(candidate.statModifiers);
        var bodySb = new StringBuilder();

        if (!isThisUnit)
        {
            string deltaLine = BuildDeltaComparison(
                candidate.statModifiers,
                hasCurrent ? current.maxHP : 0,
                hasCurrent ? current.speed : 0,
                hasCurrent ? current.maxSkillPoint : 0,
                hasCurrent ? current.damageMultiplier : 0,
                hasCurrent ? current.damageReduction : 0);
            if (!string.IsNullOrEmpty(deltaLine))
                bodySb.Append($"<b>vs Equipped:</b> {deltaLine}");
        }

        string skillSnippet = BuildGrantedSkillSnippet(manager, candidate.skillId);
        if (!string.IsNullOrEmpty(skillSnippet))
        {
            if (bodySb.Length > 0) bodySb.Append("\n");
            bodySb.Append(skillSnippet);
        }

        string highlight = null;
        Color hiColor = TooltipData.ForecastGoldColor;
        if (isThisUnit)
            highlight = "Currently equipped on this unit";
        else if (equippedByOther)
            highlight = "Equipped by another unit - clicking transfers it here";

        return new TooltipData
        {
            Title = candidate.name,
            BadgeText = classBadge,
            BadgeColor = TooltipData.DelayedBadgeColor,
            StatsLine = string.IsNullOrEmpty(statsLine) ? "No direct stat bonus" : statsLine,
            BodyText = bodySb.ToString(),
            HighlightLine = highlight,
            HighlightColor = hiColor,
            FooterHint = isThisUnit ? "Currently equipped" : "Click to Equip"
        };
    }

    public static TooltipData BuildTrinketOptionTooltip(
        UnitConfigManager manager,
        TrinketDefinitionDto candidate,
        bool isThisUnit,
        bool equippedByOther)
    {
        if (manager == null || candidate == null)
            return default;

        var current = manager.CurrentUnit?.equippedTrinket;
        bool hasCurrent = current != null && current.definitionId > 0;

        string statsLine = FormatStatBonuses(candidate.statModifiers);
        var bodySb = new StringBuilder();

        if (!isThisUnit)
        {
            string deltaLine = BuildDeltaComparison(
                candidate.statModifiers,
                hasCurrent ? current.maxHP : 0,
                hasCurrent ? current.speed : 0,
                hasCurrent ? current.maxSkillPoint : 0,
                hasCurrent ? current.damageMultiplier : 0,
                hasCurrent ? current.damageReduction : 0);
            if (!string.IsNullOrEmpty(deltaLine))
                bodySb.Append($"<b>vs Equipped:</b> {deltaLine}");
        }

        string skillSnippet = BuildGrantedSkillSnippet(manager, candidate.skillId);
        if (!string.IsNullOrEmpty(skillSnippet))
        {
            if (bodySb.Length > 0) bodySb.Append("\n");
            bodySb.Append(skillSnippet);
        }

        string highlight = null;
        Color hiColor = TooltipData.ForecastGoldColor;
        if (isThisUnit)
            highlight = "Currently equipped on this unit";
        else if (equippedByOther)
            highlight = "Equipped by another unit - clicking transfers it here";

        return new TooltipData
        {
            Title = candidate.name,
            BadgeText = "TRINKET",
            BadgeColor = TooltipData.InstantBadgeColor,
            StatsLine = string.IsNullOrEmpty(statsLine) ? "No direct stat bonus" : statsLine,
            BodyText = bodySb.ToString(),
            HighlightLine = highlight,
            HighlightColor = hiColor,
            FooterHint = isThisUnit ? "Currently equipped" : "Click to Equip"
        };
    }

    public static TooltipData BuildUnequipOptionTooltip(UnitConfigManager manager, SlotConfig.SlotType slotType)
    {
        if (manager?.CurrentUnit == null)
            return default;

        string deltaLine = null;
        if (slotType == SlotConfig.SlotType.Weapon && manager.CurrentUnit.equippedWeapon != null && manager.CurrentUnit.equippedWeapon.definitionId > 0)
        {
            var cur = manager.CurrentUnit.equippedWeapon;
            deltaLine = BuildDeltaComparison(null, cur.maxHP, cur.speed, cur.maxSkillPoint, cur.damageMultiplier, cur.damageReduction);
        }
        else if (slotType == SlotConfig.SlotType.Trinket && manager.CurrentUnit.equippedTrinket != null && manager.CurrentUnit.equippedTrinket.definitionId > 0)
        {
            var cur = manager.CurrentUnit.equippedTrinket;
            deltaLine = BuildDeltaComparison(null, cur.maxHP, cur.speed, cur.maxSkillPoint, cur.damageMultiplier, cur.damageReduction);
        }

        string body = !string.IsNullOrEmpty(deltaLine)
            ? $"Removes current item.\n<b>Stat change:</b> {deltaLine}"
            : "Clears the currently equipped item from this slot.";

        return new TooltipData
        {
            Title = "Unequip Slot",
            BadgeText = "REMOVE",
            BadgeColor = TooltipData.LockRedColor,
            BodyText = body,
            FooterHint = "Click to Unequip"
        };
    }

    // -------------------------------------------------------
    // 3. Shop Item Card Tooltip
    // -------------------------------------------------------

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

    // -------------------------------------------------------
    // Formatting Helpers
    // -------------------------------------------------------

    private static string FormatEquipmentStatsLine(EquipmentStatModifiersDto mods, EquippedEquipmentDataDto fallback)
    {
        if (mods != null)
        {
            string s = FormatStatBonuses(mods);
            if (!string.IsNullOrEmpty(s)) return s;
        }
        if (fallback != null)
        {
            var temp = new EquipmentStatModifiersDto
            {
                maxHP = fallback.maxHP,
                speed = fallback.speed,
                maxSkillPoint = fallback.maxSkillPoint,
                damageMultiplier = fallback.damageMultiplier,
                damageReduction = fallback.damageReduction
            };
            string s = FormatStatBonuses(temp);
            if (!string.IsNullOrEmpty(s)) return s;
        }
        return "No direct stat bonus";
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

    private static string BuildDeltaComparison(
        EquipmentStatModifiersDto cand,
        int curHp, int curSpd, int curSp, int curDmg, int curRed)
    {
        int dHp  = (cand != null ? cand.maxHP : 0) - curHp;
        int dSpd = (cand != null ? cand.speed : 0) - curSpd;
        int dSp  = (cand != null ? cand.maxSkillPoint : 0) - curSp;
        int dDmg = (cand != null ? cand.damageMultiplier : 0) - curDmg;
        int dRed = (cand != null ? cand.damageReduction : 0) - curRed;

        var parts = new List<string>();
        AppendColoredDelta(parts, dHp,  "HP", "");
        AppendColoredDelta(parts, dSpd, "SPD", "");
        AppendColoredDelta(parts, dSp,  "Max SP", "");
        AppendColoredDelta(parts, dDmg, "DMG", "%");
        AppendColoredDelta(parts, dRed, "DEF", "%");

        if (parts.Count == 0)
            return $"<color={MutedHex}>No stat change</color>";

        return string.Join(", ", parts);
    }

    private static void AppendColoredDelta(List<string> list, int delta, string label, string suffix)
    {
        if (delta == 0) return;
        string hex = delta > 0 ? GreenHex : RedHex;
        string sign = delta > 0 ? "+" : "";
        list.Add($"<color={hex}><b>{sign}{delta}{suffix} {label}</b></color>");
    }

    private static string FormatSigned(int val, string label, string suffix)
    {
        string sign = val > 0 ? "+" : "";
        return $"{sign}{val}{suffix} {label}";
    }

    private static string BuildGrantedSkillSnippet(UnitConfigManager manager, int skillId)
    {
        if (manager == null || skillId <= 0 || manager.skillLibrary == null)
            return string.Empty;

        var skill = manager.skillLibrary.Get(skillId);
        if (skill == null) return string.Empty;

        string desc = DescribeSkillForConfig(manager, skill);
        string costPart = $"{skill.skillPointCost} SP, x{skill.stepCostMultiplier:0.##} Step";
        if (string.IsNullOrEmpty(desc))
            return $"<b>Skill - {skill.skillName}</b> ({costPart})";

        return $"<b>Skill - {skill.skillName}</b> ({costPart}): {desc}";
    }

    private static string DescribeSkillForConfig(UnitConfigManager manager, SkillDefinition skill)
    {
        if (skill == null) return string.Empty;

        var unit = new UnitData
        {
            MaxHP = manager.CurrentStats?.maxHP ?? 0,
            MaxSkillPoint = manager.CurrentStats?.maxSkillPoint ?? 0,
            Speed = manager.CurrentStats?.speed ?? 0,
            DamageMultiplier = manager.CurrentStats?.damageMultiplier ?? 100,
            DamageReduction = manager.CurrentStats?.damageReduction ?? 0,
        };

        string effectDesc = manager.effectRegistry != null
            ? manager.effectRegistry.Describe(skill.effectIds, unit)
            : string.Empty;
        string raw = skill.description != null ? skill.description.Trim() : string.Empty;

        string combined;
        if (!string.IsNullOrWhiteSpace(effectDesc))
        {
            if (string.IsNullOrWhiteSpace(raw) ||
                raw.Equals("Select any cell", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("Select an empty cell", StringComparison.OrdinalIgnoreCase))
                combined = effectDesc;
            else
                combined = $"{raw} - {effectDesc}";
        }
        else
        {
            combined = raw;
        }

        combined = combined.Trim();
        while (combined.Contains("  "))
            combined = combined.Replace("  ", " ");
        return combined;
    }

    private static void ResolveSkillTiming(
        SkillDefinition skill,
        ClientEffectRegistry registry,
        out string badge,
        out Color color)
    {
        if (skill != null && skill.effectIds != null && skill.effectIds.Length > 0 && registry != null && registry.Exists(skill.effectIds[0]))
        {
            var eff = registry.Get(skill.effectIds[0]);
            if (eff != null)
            {
                switch (eff.InstantType)
                {
                    case InstantType.Instant:
                        badge = "INSTANT";
                        color = TooltipData.InstantBadgeColor;
                        return;
                    case InstantType.HalfInstant:
                        badge = "HALF-INSTANT";
                        color = TooltipData.HalfInstantBadgeColor;
                        return;
                    case InstantType.NonInstant:
                        badge = "DELAYED";
                        color = TooltipData.DelayedBadgeColor;
                        return;
                    case InstantType.PassiveBuff:
                        badge = "PASSIVE";
                        color = TooltipData.PassiveBadgeColor;
                        return;
                }
            }
        }

        badge = "SKILL";
        color = TooltipData.NeutralBadgeColor;
    }
}
