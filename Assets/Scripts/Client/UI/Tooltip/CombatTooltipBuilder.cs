using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds rich, accurate tactical TooltipData for Combat Skill Bar buttons,
/// Wait/Confirm/Cancel actions, Battle Grid units, and live Damage/Skill Forecasts.
/// Purely client-side (zero Server/Shared changes).
/// </summary>
public static class CombatTooltipBuilder
{
    private const int EffectIdIronBody         = 20008;
    private const int EffectIdAssassinPassive  = 20011;
    private const int EffectIdPiercingShot     = 20015;
    private const int EffectIdCatastrophe      = 20017;
    private const int EffectIdFury             = 20021;
    private const int EffectIdChargingStrike   = 20022;

    private static readonly HashSet<int> InnatePassiveEffectIds = new HashSet<int>
    {
        20006, // PhysicianPassive
        20007, // TankerPassive
        20009, // WarriorPassive
        20011, // AssassinPassive
        20013, // ArcherPassive
        20016, // DruidPassive
        20018, // SlayerPassive (The Berserker)
    };

    // -------------------------------------------------------
    // 1. Combat Skill Bar Slot Tooltip
    // -------------------------------------------------------

    public static TooltipData BuildSkillSlotTooltip(
        ClientMatchSession session,
        ClientScene scene,
        SkillSlotUI.SkillSlotType slotType,
        int skillId,
        Selectable slotSelectable,
        RectTransform anchorRect)
    {
        if (session == null || scene == null)
            return default;

        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        if (unit == null)
            return default;

        if (skillId <= 0)
        {
            return new TooltipData
            {
                Title = $"{GetSlotDisplayLabel(slotType)} Slot",
                BadgeText = "EMPTY",
                BadgeColor = TooltipData.NeutralBadgeColor,
                BodyText = "No skill equipped in this slot.",
                AnchorRect = anchorRect
            };
        }

        SkillDefinition skill = scene.skillLibrary != null ? scene.skillLibrary.Get(skillId) : null;
        if (skill == null)
            return default;

        ResolveTimingBadge(skill, slotType, scene.effectRegistry, out string badgeText, out Color badgeColor);

        int stepCost = Mathf.Max(0, Mathf.RoundToInt(unit.CurrentStepBase * skill.stepCostMultiplier));
        string statsLine;
        if (slotType == SkillSlotUI.SkillSlotType.UniquePassive)
        {
            statsLine = "Always Active  |  Cost: 0 SP";
        }
        else
        {
            var statsSb = new StringBuilder();
            statsSb.Append($"Cost: {skill.skillPointCost} SP  |  +{stepCost} Steps (x{skill.stepCostMultiplier:0.##})");
            string limitStr = FormatUsageLimit(unit, skill);
            if (!string.IsNullOrEmpty(limitStr))
                statsSb.Append($"  |  {limitStr}");
            statsLine = statsSb.ToString();
        }

        string body = BuildConciseSkillDescription(skill, unit, scene.effectRegistry);
        string lockReason = EvaluateSkillLockReason(session, unit, skill, slotType, slotSelectable);

        string footer = slotType == SkillSlotUI.SkillSlotType.UniquePassive
            ? "Right-click for full inspect panel"
            : "Left-click to arm  ·  Right-click to inspect";

        return new TooltipData
        {
            Title = skill.skillName,
            BadgeText = badgeText,
            BadgeColor = badgeColor,
            StatsLine = statsLine,
            BodyText = body,
            HighlightLine = lockReason,
            HighlightColor = TooltipData.LockRedColor,
            FooterHint = footer,
            AnchorRect = anchorRect
        };
    }

    public static TooltipData BuildWaitButtonTooltip(
        ClientMatchSession session,
        Selectable button,
        RectTransform anchorRect)
    {
        if (session == null)
            return default;

        string lockReason = null;
        if (button != null && !button.IsInteractable())
            lockReason = TutorialContext.IsGuidedBattleTutorial ? "Follow tutorial step" : "Wait is currently locked";
        else if (!session.IsMyTurn())
            lockReason = "Opponent is deciding";

        int readyCount = session.ownedReadyUnitIds != null ? session.ownedReadyUnitIds.Count : 0;
        string stats = readyCount > 0
            ? $"{readyCount} ally unit{(readyCount == 1 ? "" : "s")} still ready"
            : "All ally units committed";

        return new TooltipData
        {
            Title = "End Turn (Wait)",
            BadgeText = "TIMELINE",
            BadgeColor = TooltipData.InstantBadgeColor,
            StatsLine = stats,
            BodyText = "Finish issuing commands for this Instant. When both sides Wait, queued Delayed attacks resolve together and time resumes.",
            HighlightLine = lockReason,
            HighlightColor = TooltipData.LockRedColor,
            FooterHint = "Click to end your turn for this Instant",
            AnchorRect = anchorRect
        };
    }

    public static TooltipData BuildConfirmButtonTooltip(
        ClientMatchSession session,
        ClientScene scene,
        Selectable button,
        RectTransform anchorRect)
    {
        if (session == null || scene == null)
            return default;

        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        SkillDefinition skill = (session.currentSkillId > 0 && scene.skillLibrary != null)
            ? scene.skillLibrary.Get(session.currentSkillId)
            : null;

        string unitName = (unit != null && scene.unitPrefabRegistry != null)
            ? scene.unitPrefabRegistry.GetName(unit.UId)
            : "Selected Unit";

        string stats = null;
        string forecast = null;
        Color hiColor = TooltipData.ForecastGoldColor;

        if (unit != null && skill != null)
        {
            int stepCost = Mathf.Max(0, Mathf.RoundToInt(unit.CurrentStepBase * skill.stepCostMultiplier));
            stats = $"{unitName}: {skill.skillName}  |  {skill.skillPointCost} SP  |  +{stepCost} Steps";

            if (session.isTargetLocked)
            {
                UnitData targetUnit = session.GetUnitDataAt(session.currentPreviewCell);
                if (targetUnit != null)
                    forecast = ComputeActionForecast(session, scene, unit, skill, targetUnit);
            }
        }

        if (button != null && !button.IsInteractable())
        {
            forecast = TutorialContext.IsGuidedBattleTutorial ? "Follow tutorial step" : "Select a valid target tile first";
            hiColor = TooltipData.LockRedColor;
        }

        return new TooltipData
        {
            Title = "Confirm Command",
            BadgeText = "EXECUTE",
            BadgeColor = TooltipData.ForecastGoldColor,
            StatsLine = stats,
            BodyText = "Lock in this command and send it to the battle timeline.",
            HighlightLine = forecast,
            HighlightColor = hiColor,
            FooterHint = "Click to execute",
            AnchorRect = anchorRect
        };
    }

    public static TooltipData BuildCancelButtonTooltip(RectTransform anchorRect)
    {
        return new TooltipData
        {
            Title = "Cancel Selection",
            BadgeText = "ACTION",
            BadgeColor = TooltipData.NeutralBadgeColor,
            BodyText = "Deselect the current unit and clear target preview without spending SP or Steps.",
            FooterHint = "Click to return to board view",
            AnchorRect = anchorRect
        };
    }

    // -------------------------------------------------------
    // 2. Battle Grid Unit Tooltip & Live Combat Forecast
    // -------------------------------------------------------

    public static TooltipData BuildGridUnitTooltip(
        ClientMatchSession session,
        ClientScene scene,
        UnitData hoveredUnit)
    {
        if (session == null || scene == null || hoveredUnit == null)
            return default;

        bool isAlly = session.IsMyUnit(hoveredUnit.Id);
        string unitName = scene.unitPrefabRegistry != null
            ? scene.unitPrefabRegistry.GetName(hoveredUnit.UId)
            : $"Unit {hoveredUnit.UId}";
        if (string.IsNullOrWhiteSpace(unitName))
            unitName = $"Unit {hoveredUnit.UId}";

        string classLabel = GetClassNameByPassive(hoveredUnit.PassiveSkillId);
        string title = (!string.IsNullOrEmpty(classLabel) &&
                        !unitName.Equals(classLabel, StringComparison.OrdinalIgnoreCase))
            ? $"{unitName} ({classLabel})"
            : unitName;

        bool isReady = session.isUnitReady(hoveredUnit.Id);
        string readiness = isReady ? "<color=#4EE2C0>Ready</color>" : $"{hoveredUnit.CurrentStep} Steps";
        string statsLine = $"HP {hoveredUnit.CurrentHP}/{hoveredUnit.MaxHP}  |  SPD {hoveredUnit.Speed}  |  SP {hoveredUnit.CurrentSkillPoint}/{hoveredUnit.MaxSkillPoint}  |  {readiness}";

        var bodySb = new StringBuilder();

        // Passive ability (always surfaced explicitly!)
        string passiveLine = BuildPassiveSummary(hoveredUnit, scene.skillLibrary, scene.effectRegistry);
        if (!string.IsNullOrEmpty(passiveLine))
            bodySb.Append(passiveLine);

        // Active Buffs & Debuffs with remaining Instants
        string statusLines = BuildActiveStatusLines(hoveredUnit, session, scene.effectRegistry);
        if (!string.IsNullOrEmpty(statusLines))
        {
            if (bodySb.Length > 0) bodySb.Append("\n");
            bodySb.Append(statusLines);
        }

        // Combat Forecast if player has an active skill targeting this hovered unit's tile
        string forecastLine = null;
        UnitData selectedAttacker = session.GetUnitDataById(session.selectedUnitId);
        if (selectedAttacker != null &&
            session.IsMyUnit(selectedAttacker.Id) &&
            session.currentSkillId > 0 &&
            IsCellSelectableTarget(session, hoveredUnit.CurrentCell))
        {
            SkillDefinition activeSkill = scene.skillLibrary != null
                ? scene.skillLibrary.Get(session.currentSkillId)
                : null;
            if (activeSkill != null)
                forecastLine = ComputeActionForecast(session, scene, selectedAttacker, activeSkill, hoveredUnit);
        }

        string footer = isAlly
            ? (isReady ? "Click to command this unit" : "Recovering on the Timeline")
            : (!string.IsNullOrEmpty(forecastLine) ? "Click tile to lock target" : "Click to inspect enemy range");

        return new TooltipData
        {
            Title = title,
            BadgeText = isAlly ? "ALLY" : "ENEMY",
            BadgeColor = isAlly ? TooltipData.AllyBadgeColor : TooltipData.EnemyBadgeColor,
            StatsLine = statsLine,
            BodyText = bodySb.ToString(),
            HighlightLine = forecastLine,
            HighlightColor = TooltipData.ForecastGoldColor,
            FooterHint = footer,
            AnchorRect = null
        };
    }

    // -------------------------------------------------------
    // Tactical Forecast Math (mirrors DamagePipeline.cs)
    // -------------------------------------------------------

    public static string ComputeActionForecast(
        ClientMatchSession session,
        ClientScene scene,
        UnitData attacker,
        SkillDefinition skill,
        UnitData target)
    {
        if (attacker == null || skill == null || target == null || scene?.effectRegistry == null)
            return null;

        bool targetIsEnemy = session.IsMyUnit(attacker.Id) != session.IsMyUnit(target.Id);

        // Check utility skills first by skillId / effect visual type
        if (skill.skillId == 2005) // Heal!
        {
            if (targetIsEnemy) return null;
            int afterHp = Mathf.Min(target.MaxHP, target.CurrentHP + 1);
            bool restoresMissing = target.CurrentHP < target.MaxHP;
            string spNote = (restoresMissing && attacker.PassiveSkillId == 5005) ? " (+1 SP!)" : "";
            return restoresMissing
                ? $"Forecast: +1 HP ({target.CurrentHP} → {afterHp} HP){spNote}"
                : $"Forecast: Target already at full HP ({target.CurrentHP}/{target.MaxHP})";
        }
        if (skill.skillId == 3002) // Guard!
            return "Forecast: Swap places immediately (Instant)";
        if (skill.skillId == 3003) // Push!
            return "Forecast: Shove target 1 tile away (Instant)";
        if (skill.skillId == 3005) // Triage!
            return $"Forecast: Wake ally immediately (-{target.CurrentStep} Steps)";
        if (skill.skillId == 3006) // Pull!
            return "Forecast: Drag target adjacent + gain AoE Thorns";

        // Damage skill check
        if (!targetIsEnemy || skill.effectIds == null || skill.effectIds.Length == 0)
            return null;

        ClientActiveEffectBase dmgEffect = null;
        for (int i = 0; i < skill.effectIds.Length; i++)
        {
            var eff = scene.effectRegistry.Exists(skill.effectIds[i])
                ? scene.effectRegistry.Get(skill.effectIds[i])
                : null;
            if (eff is NormalAttackEffectVisual || eff is NormalProjectileAttackEffectVisual)
            {
                dmgEffect = eff;
                break;
            }
        }

        if (dmgEffect == null || dmgEffect.baseValue <= 0)
            return null;

        long multNum = 1;
        long multDen = 1;
        var bonusTags = new List<string>();
        bool isWeaponSkill = skill.skillId == attacker.WeaponSkillId;

        // Assassin Ambush: 2x when attacking from row above (target.y < attacker.y)
        bool hasAssassinPassive = attacker.PassiveSkillId == 5001 || HasActiveEffect(attacker, EffectIdAssassinPassive, out _);
        if (hasAssassinPassive && target.CurrentCell.y < attacker.CurrentCell.y)
        {
            multNum *= 2;
            bonusTags.Add("Ambush x2!");
        }

        // Weapon multiplier statuses (Charging Strike, Piercing Shot, Fury)
        if (isWeaponSkill)
        {
            if (HasActiveEffect(attacker, EffectIdChargingStrike, out int csStacks))
            {
                int mult = 1 << Mathf.Clamp(csStacks, 1, 4);
                multNum *= mult;
                bonusTags.Add($"Charging Strike x{mult}!");
            }
            if (HasActiveEffect(attacker, EffectIdPiercingShot, out int psStacks))
            {
                int mult = 1 << Mathf.Clamp(psStacks, 1, 4);
                multNum *= mult;
                bonusTags.Add($"Piercing Shot x{mult}!");
            }
            if (HasActiveEffect(attacker, EffectIdFury, out int furyStacks))
            {
                int mult = 1 << Mathf.Clamp(furyStacks, 1, 4);
                multNum *= mult;
                bonusTags.Add($"Fury x{mult}!");
            }
        }

        int reduction = Mathf.Clamp(target.DamageReduction, 0, 90);
        long raw = (long)dmgEffect.baseValue * attacker.DamageMultiplier * (100 - reduction) * multNum
                   / (10000L * multDen);

        int cap = int.MaxValue;
        bool cappedByIronBody = false;
        if (HasActiveEffect(target, EffectIdIronBody, out _))
        {
            cap = 1;
            if (raw > 1) cappedByIronBody = true;
        }

        int finalDmg = (int)Math.Max(1L, Math.Min(raw, cap));
        int remainingHp = Mathf.Max(0, target.CurrentHP - finalDmg);

        var sb = new StringBuilder();
        sb.Append($"Forecast: {finalDmg} DMG");

        if (bonusTags.Count > 0)
            sb.Append($" ({string.Join(", ", bonusTags)})");
        if (cappedByIronBody)
            sb.Append(" [Iron Body cap]");
        if (isWeaponSkill && HasActiveEffect(attacker, EffectIdCatastrophe, out _))
            sb.Append(" [All-Enemies AoE]");

        if (remainingHp <= 0)
            sb.Append(" → KO!");
        else
            sb.Append($" ({target.CurrentHP} → {remainingHp} HP)");

        return sb.ToString();
    }

    // -------------------------------------------------------
    // Helpers
    // -------------------------------------------------------

    private static bool HasActiveEffect(UnitData unit, int effectId, out int stacks)
    {
        stacks = 0;
        if (unit?.ActiveEffects == null) return false;
        for (int i = 0; i < unit.ActiveEffects.Length; i++)
        {
            if (unit.ActiveEffects[i].EffectId == effectId)
            {
                stacks = Mathf.Max(1, unit.ActiveEffects[i].Stacks);
                return true;
            }
        }
        return false;
    }

    private static bool IsCellSelectableTarget(ClientMatchSession session, Vector3Int cell)
    {
        if (session?.CurrentTargetableCells == null) return false;
        for (int i = 0; i < session.CurrentTargetableCells.Count; i++)
        {
            var c = session.CurrentTargetableCells[i];
            if (c.x == cell.x && c.y == cell.y && c.z == 1)
                return true;
        }
        return false;
    }

    private static void ResolveTimingBadge(
        SkillDefinition skill,
        SkillSlotUI.SkillSlotType slotType,
        ClientEffectRegistry registry,
        out string text,
        out Color color)
    {
        if (slotType == SkillSlotUI.SkillSlotType.UniquePassive)
        {
            text = "PASSIVE";
            color = TooltipData.PassiveBadgeColor;
            return;
        }

        if (skill.effectIds != null && skill.effectIds.Length > 0 && registry != null && registry.Exists(skill.effectIds[0]))
        {
            var eff = registry.Get(skill.effectIds[0]);
            if (eff != null)
            {
                switch (eff.InstantType)
                {
                    case InstantType.Instant:
                        text = "INSTANT";
                        color = TooltipData.InstantBadgeColor;
                        return;
                    case InstantType.HalfInstant:
                        text = "HALF-INSTANT";
                        color = TooltipData.HalfInstantBadgeColor;
                        return;
                    case InstantType.NonInstant:
                        text = "DELAYED";
                        color = TooltipData.DelayedBadgeColor;
                        return;
                    case InstantType.PassiveBuff:
                        text = "PASSIVE";
                        color = TooltipData.PassiveBadgeColor;
                        return;
                }
            }
        }

        text = "SKILL";
        color = TooltipData.NeutralBadgeColor;
    }

    private static string FormatUsageLimit(UnitData unit, SkillDefinition skill)
    {
        int usedInstant = 0;
        int usedTotal = 0;
        if (unit.SkillUsages != null)
        {
            for (int i = 0; i < unit.SkillUsages.Length; i++)
            {
                if (unit.SkillUsages[i].SkillId == skill.skillId)
                {
                    usedInstant = unit.SkillUsages[i].UsageThisInstant;
                    usedTotal = unit.SkillUsages[i].UsageTotal;
                    break;
                }
            }
        }

        if (skill.useLimitTotal > 0)
            return $"{Mathf.Max(0, skill.useLimitTotal - usedTotal)}/{skill.useLimitTotal} left";
        if (skill.useLimitPerInstant > 0)
            return $"{usedInstant}/{skill.useLimitPerInstant} this Instant";
        return null;
    }

    private static string BuildConciseSkillDescription(SkillDefinition skill, UnitData unit, ClientEffectRegistry registry)
    {
        string effectDesc = registry != null ? registry.Describe(skill.effectIds, unit) : string.Empty;
        string rawSkillDesc = skill.description != null ? skill.description.Trim() : string.Empty;

        if (!string.IsNullOrWhiteSpace(effectDesc))
        {
            // Avoid redundant generic prompts like "Select any cell" if effectDesc already explains the action
            if (string.IsNullOrWhiteSpace(rawSkillDesc) ||
                rawSkillDesc.Equals("Select any cell", StringComparison.OrdinalIgnoreCase) ||
                rawSkillDesc.Equals("Select an empty cell", StringComparison.OrdinalIgnoreCase))
                return CleanMultiline(effectDesc);

            return CleanMultiline($"{rawSkillDesc}\n{effectDesc}");
        }

        return CleanMultiline(rawSkillDesc);
    }

    private static string EvaluateSkillLockReason(
        ClientMatchSession session,
        UnitData unit,
        SkillDefinition skill,
        SkillSlotUI.SkillSlotType slotType,
        Selectable slotSelectable)
    {
        if (!session.IsMyUnit(unit.Id))
            return "Enemy unit - inspect only";

        if (slotType == SkillSlotUI.SkillSlotType.UniquePassive)
            return null;

        if (slotSelectable != null && !slotSelectable.IsInteractable() && TutorialContext.IsGuidedBattleTutorial)
            return "Follow tutorial step";

        if (!session.IsMyTurn())
            return "Wait for your turn";

        if (!session.isUnitReady(unit.Id))
            return unit.CurrentStep > 0
                ? $"Recovering ({unit.CurrentStep} steps remaining)"
                : "Action already queued";

        if (unit.CurrentSkillPoint < skill.skillPointCost)
            return $"Not enough SP (need {skill.skillPointCost}, have {unit.CurrentSkillPoint})";

        if (unit.SkillUsages != null)
        {
            for (int i = 0; i < unit.SkillUsages.Length; i++)
            {
                var u = unit.SkillUsages[i];
                if (u.SkillId != skill.skillId) continue;
                if (skill.useLimitPerInstant != -1 && u.UsageThisInstant >= skill.useLimitPerInstant)
                    return "Already used this Instant";
                if (skill.useLimitTotal != -1 && u.UsageTotal >= skill.useLimitTotal)
                    return "No uses remaining";
                break;
            }
        }

        if (skill.targetPattern != null && !HasSelectableTarget(unit, skill.skillId))
            return "No valid target in range";

        if (slotSelectable != null && !slotSelectable.IsInteractable())
            return "Currently unavailable";

        return null;
    }

    private static bool HasSelectableTarget(UnitData unit, int skillId)
    {
        if (unit?.SkillPatterns == null) return false;
        for (int i = 0; i < unit.SkillPatterns.Length; i++)
        {
            if (unit.SkillPatterns[i].SkillId != skillId) continue;
            var cells = unit.SkillPatterns[i].TargetCells;
            if (cells == null) return false;
            for (int c = 0; c < cells.Length; c++)
                if (cells[c].z == 1) return true;
            return false;
        }
        return false;
    }

    private static string BuildPassiveSummary(UnitData unit, SkillLibrary skillLib, ClientEffectRegistry registry)
    {
        switch (unit.PassiveSkillId)
        {
            case 5001:
                return "<color=#E8C45A><b>Passive - Ambush:</b></color> 2x DMG when attacking from the row above.";
            case 5002:
                return "<color=#E8C45A><b>Passive - The Guardian:</b></color> Acting grants Iron Body (caps next hit to 1 DMG).";
            case 5003:
                return "<color=#E8C45A><b>Passive - Assault:</b></color> +1 Momentum per move; 3 stacks → Charging Strike (2x DMG).";
            case 5004:
                return "<color=#E8C45A><b>Passive - Steady Aim:</b></color> 2 resolved attacks → Piercing Shot (2x DMG).";
            case 5005:
                return "<color=#E8C45A><b>Passive - The Physician:</b></color> Healing a wounded ally restores +1 SP.";
            case 5006:
                return "<color=#E8C45A><b>Passive - Nature's Force:</b></color> Pull! grants Catastrophe naturelle! (all-enemies AoE).";
            case 5007:
                return "<color=#E8C45A><b>Passive - The Berserker:</b></color> Taking damage grants Hot Blooded & Anger (2 → Fury 2x).";
        }

        if (unit.PassiveSkillId > 0 && skillLib != null)
        {
            var passive = skillLib.Get(unit.PassiveSkillId);
            if (passive != null)
            {
                string desc = registry != null ? registry.Describe(passive.effectIds, unit) : passive.description;
                if (!string.IsNullOrWhiteSpace(desc))
                    return $"<color=#E8C45A><b>Passive - {passive.skillName}:</b></color> {CleanMultiline(desc)}";
            }
        }
        return null;
    }

    private static string BuildActiveStatusLines(UnitData unit, ClientMatchSession session, ClientEffectRegistry registry)
    {
        if (unit?.ActiveEffects == null || unit.ActiveEffects.Length == 0 || registry == null)
            return null;

        int now = session.Timeline.currentInstant;
        var lines = new List<string>();

        for (int i = 0; i < unit.ActiveEffects.Length; i++)
        {
            var view = unit.ActiveEffects[i];
            if (InnatePassiveEffectIds.Contains(view.EffectId))
                continue;

            if (!registry.Exists(view.EffectId))
                continue;

            var eff = registry.Get(view.EffectId);
            if (eff == null) continue;

            string statusName = !string.IsNullOrWhiteSpace(eff.statusName) ? eff.statusName : eff.name;
            string stackPart = view.Stacks > 1 ? $" x{view.Stacks}" : "";
            string durPart = view.IsPermanent
                ? "Until triggered"
                : $"{view.RemainingAt(now)} Instant{(view.RemainingAt(now) == 1 ? "" : "s")}";
            string colorHex = eff.isDebuff ? "#FF8080" : "#7FE5FF";

            lines.Add($"<color={colorHex}>• {statusName}{stackPart} ({durPart})</color>");
        }

        return lines.Count > 0 ? string.Join("\n", lines) : null;
    }

    public static string GetClassNameByPassive(int passiveSkillId) => passiveSkillId switch
    {
        5001 => "Assassin",
        5002 => "Tank",
        5003 => "Warrior",
        5004 => "Archer",
        5005 => "Physician",
        5006 => "Druid",
        5007 => "Slayer",
        _ => string.Empty
    };

    public static string GetClassNameById(int classId) => classId switch
    {
        1 => "Assassin",
        2 => "Tank",
        3 => "Warrior",
        4 => "Archer",
        5 => "Physician",
        6 => "Druid",
        7 => "Slayer",
        _ => "Equipment"
    };

    private static string GetSlotDisplayLabel(SkillSlotUI.SkillSlotType slotType) => slotType switch
    {
        SkillSlotUI.SkillSlotType.Movement => "Movement",
        SkillSlotUI.SkillSlotType.Weapon => "Weapon",
        SkillSlotUI.SkillSlotType.Class => "Class",
        SkillSlotUI.SkillSlotType.Trinket => "Trinket",
        SkillSlotUI.SkillSlotType.UniquePassive => "Passive",
        _ => "Skill"
    };

    private static string CleanMultiline(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        string trimmed = input.Trim();
        while (trimmed.Contains("  "))
            trimmed = trimmed.Replace("  ", " ");
        while (trimmed.Contains("\n\n\n"))
            trimmed = trimmed.Replace("\n\n\n", "\n\n");
        return trimmed;
    }
}
