using UnityEngine;

public enum SkillUnavailableReason
{
    None = 0,
    EmptySlot,
    PassiveOnly,
    EnemyUnit,
    NotYourTurn,
    UnitNotReady,
    NotEnoughSP,
    InstantLimitReached,
    TotalLimitReached,
    NoValidTarget
}

public struct SkillAvailabilityResult
{
    public bool CanUse;
    public SkillUnavailableReason Reason;
    public string ShortTag;
    public Color TagColor;
    public string UserMessage;
    public bool IsPreviewOnly;
}

/// <summary>
/// Single client-side source of truth for whether a unit's skill can currently be cast.
/// Mirrors ServerMatchSession.CanUseSkill rules so SkillSlotUI dimming/tags, Confirm button gating,
/// HoverTooltipUI lock reasons, and CombatActionNoticeUI banners always stay 100% consistent.
/// </summary>
public static class SkillAvailabilityChecker
{
    private static readonly Color RedTagColor    = new Color32(0xFF, 0x7B, 0x7B, 0xFF); // #FF7B7B (NO SP)
    private static readonly Color AmberTagColor  = new Color32(0xFF, 0xB8, 0x6B, 0xFF); // #FFB86B (NO TGT)
    private static readonly Color SilverTagColor = new Color32(0xC8, 0xC4, 0xBC, 0xFF); // #C8C4BC (USED / 0 LEFT)
    private static readonly Color SlateTagColor  = new Color32(0x9E, 0xB8, 0xD6, 0xFF); // #9EB8D6 (WAIT / ENEMY)

    public static SkillAvailabilityResult Evaluate(
        ClientMatchSession session,
        ClientScene scene,
        UnitData unit,
        int skillId,
        SkillSlotUI.SkillSlotType? slotType = null)
    {
        if (session == null || scene == null || unit == null)
        {
            return new SkillAvailabilityResult
            {
                CanUse = false,
                Reason = SkillUnavailableReason.EmptySlot,
                ShortTag = string.Empty,
                TagColor = SilverTagColor,
                UserMessage = "No unit selected",
                IsPreviewOnly = false
            };
        }

        if (skillId <= 0)
        {
            return new SkillAvailabilityResult
            {
                CanUse = false,
                Reason = SkillUnavailableReason.EmptySlot,
                ShortTag = string.Empty,
                TagColor = SilverTagColor,
                UserMessage = "No skill equipped",
                IsPreviewOnly = false
            };
        }

        SkillDefinition skill = scene.skillLibrary != null ? scene.skillLibrary.Get(skillId) : null;
        if (skill == null)
        {
            return new SkillAvailabilityResult
            {
                CanUse = false,
                Reason = SkillUnavailableReason.EmptySlot,
                ShortTag = string.Empty,
                TagColor = SilverTagColor,
                UserMessage = "No skill equipped",
                IsPreviewOnly = false
            };
        }

        bool isPassive = slotType == SkillSlotUI.SkillSlotType.UniquePassive ||
                         skill.targetPattern == null ||
                         skillId == unit.PassiveSkillId;
        if (isPassive)
        {
            return new SkillAvailabilityResult
            {
                CanUse = true,
                Reason = SkillUnavailableReason.PassiveOnly,
                ShortTag = string.Empty,
                TagColor = TooltipData.PassiveBadgeColor,
                UserMessage = null,
                IsPreviewOnly = false
            };
        }

        if (!session.IsMyUnit(unit.Id))
        {
            return new SkillAvailabilityResult
            {
                CanUse = false,
                Reason = SkillUnavailableReason.EnemyUnit,
                ShortTag = "ENEMY",
                TagColor = SlateTagColor,
                UserMessage = "Enemy unit - inspect only",
                IsPreviewOnly = true
            };
        }

        if (!session.IsMyTurn())
        {
            return new SkillAvailabilityResult
            {
                CanUse = false,
                Reason = SkillUnavailableReason.NotYourTurn,
                ShortTag = "WAIT",
                TagColor = SlateTagColor,
                UserMessage = "Wait for your turn",
                IsPreviewOnly = true
            };
        }

        if (!session.isUnitReady(unit.Id))
        {
            string msg = unit.CurrentStep > 0
                ? $"Unit recovering ({unit.CurrentStep} step{(unit.CurrentStep == 1 ? "" : "s")} left)"
                : "Action already queued";
            return new SkillAvailabilityResult
            {
                CanUse = false,
                Reason = SkillUnavailableReason.UnitNotReady,
                ShortTag = "WAIT",
                TagColor = SlateTagColor,
                UserMessage = msg,
                IsPreviewOnly = true
            };
        }

        if (unit.CurrentSkillPoint < skill.skillPointCost)
        {
            return new SkillAvailabilityResult
            {
                CanUse = false,
                Reason = SkillUnavailableReason.NotEnoughSP,
                ShortTag = "NO SP",
                TagColor = RedTagColor,
                UserMessage = $"Not enough SP (need {skill.skillPointCost}, have {unit.CurrentSkillPoint})",
                IsPreviewOnly = true
            };
        }

        if (unit.SkillUsages != null)
        {
            for (int i = 0; i < unit.SkillUsages.Length; i++)
            {
                var usage = unit.SkillUsages[i];
                if (usage.SkillId != skill.skillId) continue;

                if (skill.useLimitPerInstant != -1 && usage.UsageThisInstant >= skill.useLimitPerInstant)
                {
                    return new SkillAvailabilityResult
                    {
                        CanUse = false,
                        Reason = SkillUnavailableReason.InstantLimitReached,
                        ShortTag = "USED",
                        TagColor = SilverTagColor,
                        UserMessage = "Already used this Instant",
                        IsPreviewOnly = true
                    };
                }

                if (skill.useLimitTotal != -1 && usage.UsageTotal >= skill.useLimitTotal)
                {
                    return new SkillAvailabilityResult
                    {
                        CanUse = false,
                        Reason = SkillUnavailableReason.TotalLimitReached,
                        ShortTag = "0 LEFT",
                        TagColor = SilverTagColor,
                        UserMessage = "No uses remaining",
                        IsPreviewOnly = true
                    };
                }
                break;
            }
        }

        if (!HasSelectableTarget(unit, skill.skillId))
        {
            return new SkillAvailabilityResult
            {
                CanUse = false,
                Reason = SkillUnavailableReason.NoValidTarget,
                ShortTag = "NO TGT",
                TagColor = AmberTagColor,
                UserMessage = "No valid target in range",
                IsPreviewOnly = true
            };
        }

        return new SkillAvailabilityResult
        {
            CanUse = true,
            Reason = SkillUnavailableReason.None,
            ShortTag = string.Empty,
            TagColor = Color.white,
            UserMessage = null,
            IsPreviewOnly = false
        };
    }

    public static bool HasSelectableTarget(UnitData unit, int skillId)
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
}
