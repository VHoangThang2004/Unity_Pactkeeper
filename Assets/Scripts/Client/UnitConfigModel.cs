using System;
using System.Collections.Generic;
using UnityEngine;

public enum UnitSlot { Movement, ClassSkill, Weapon, Trinket }

[Serializable]
public class UnitDefinitionDto
{
    public int uId;
    public string unitName;
    public int passiveSkillId;
    public int[] classIds;
    public UnitDefinitionStatsDto[] statsByGrade;
}

[Serializable]
public class UnitDefinitionStatsDto : UnitGradeStatsDto
{
    public int grade;
}

[Serializable]
public class ClassDefinitionDto
{
    public int classId;
    public int movementSkillId;
    public int classSkillId;
}

/// <summary>Something that fits in a slot: a skill, or a weapon / trinket the player owns.</summary>
public class UnitOption
{
    public UnitSlot slot;
    public string id;          // what the backend wants: the skill id, or the owned item's id
    public int definitionId;   // weapon / trinket definition, for its icon
    public int skillId;
    public string itemName;    // weapon / trinket only
    public EquipmentStatModifiersDto mods; // weapon / trinket only
}

/// <summary>
/// What the unit config screen shows: the player's units and items, plus the definitions. Loaded once; every change is
/// made here first (the same rules as the backend's PlayerProfileService) and saved afterwards by UnitConfigScreen.
/// </summary>
public class UnitConfigModel
{
    [Serializable]
    private class Changeable // everything the player can change on this screen
    {
        public OwnedUnitDto[] units;
    }

    private Changeable _now = new() { units = new OwnedUnitDto[0] };

    public OwnedWeaponDto[] ownedWeapons = new OwnedWeaponDto[0];
    public OwnedTrinketDto[] ownedTrinkets = new OwnedTrinketDto[0];
    public UnitDefinitionDto[] unitDefinitions = new UnitDefinitionDto[0];
    public ClassDefinitionDto[] classDefinitions = new ClassDefinitionDto[0];
    public WeaponDefinitionDto[] weaponDefinitions = new WeaponDefinitionDto[0];
    public TrinketDefinitionDto[] trinketDefinitions = new TrinketDefinitionDto[0];

    public OwnedUnitDto[] Units => _now.units;

    public void SetUnits(OwnedUnitDto[] units) => _now.units = units;

    public void SetProfile(PlayerProfileResponse profile)
    {
        _now.units = profile.ownedUnits ?? new OwnedUnitDto[0];
        ownedWeapons = profile.ownedWeapons ?? new OwnedWeaponDto[0];
        ownedTrinkets = profile.ownedTrinkets ?? new OwnedTrinketDto[0];
        Array.Sort(_now.units, (a, b) => a.unitDefinitionUId.CompareTo(b.unitDefinitionUId)); // the order of the arrows
    }

    /// <summary>A copy to go back to if the backend refuses a change.</summary>
    public string Snapshot() => JsonUtility.ToJson(_now);
    public void Restore(string snapshot) => _now = JsonUtility.FromJson<Changeable>(snapshot);

    public OwnedUnitDto Owned(int uId) => Array.Find(Units, u => u.unitDefinitionUId == uId);
    public UnitDefinitionDto Definition(int uId) => Array.Find(unitDefinitions, d => d.uId == uId);

    // -------------------------------------------------------
    // Slots
    // -------------------------------------------------------

    /// <summary>What this unit may put in the slot: skills of its unlocked classes, weapons of those classes, any trinket.</summary>
    public List<UnitOption> Options(OwnedUnitDto unit, UnitSlot slot)
    {
        var options = new List<UnitOption>();
        if (unit == null) return options;
        bool Unlocked(int classId) => unit.unlockedClassIds != null && Array.IndexOf(unit.unlockedClassIds, classId) >= 0;

        switch (slot)
        {
            case UnitSlot.Movement:
            case UnitSlot.ClassSkill:
                foreach (var c in classDefinitions)
                {
                    int skillId = slot == UnitSlot.Movement ? c.movementSkillId : c.classSkillId;
                    if (Unlocked(c.classId) && skillId > 0)
                        options.Add(new UnitOption { slot = slot, id = skillId.ToString(), skillId = skillId });
                }
                break;

            case UnitSlot.Weapon:
                foreach (var w in ownedWeapons)
                {
                    var def = Array.Find(weaponDefinitions, d => d.weaponId == w.weaponDefinitionId);
                    if (def != null && Unlocked(def.classId))
                        options.Add(new UnitOption { slot = slot, id = w.ownedWeaponId, definitionId = def.weaponId, skillId = def.skillId, itemName = def.name, mods = def.statModifiers });
                }
                break;

            case UnitSlot.Trinket:
                foreach (var t in ownedTrinkets)
                {
                    var def = Array.Find(trinketDefinitions, d => d.trinketId == t.trinketDefinitionId);
                    if (def != null)
                        options.Add(new UnitOption { slot = slot, id = t.ownedTrinketId, definitionId = def.trinketId, skillId = def.skillId, itemName = def.name, mods = def.statModifiers });
                }
                break;
        }
        return options;
    }

    /// <summary>Null = the slot is empty.</summary>
    public UnitOption Equipped(OwnedUnitDto unit, UnitSlot slot) =>
        unit == null ? null : Options(unit, slot).Find(o => o.id == EquippedId(unit, slot));

    private static string EquippedId(OwnedUnitDto unit, UnitSlot slot) => slot switch
    {
        UnitSlot.Movement => unit.equippedMovementSkillId.ToString(),
        UnitSlot.ClassSkill => unit.equippedClassSkillId.ToString(),
        UnitSlot.Weapon => unit.equippedOwnedWeaponId,
        _ => unit.equippedOwnedTrinketId
    };

    /// <summary>The other unit that has this item now; it loses the item when it is equipped here.</summary>
    public OwnedUnitDto OtherOwner(OwnedUnitDto unit, UnitOption option) =>
        option == null || option.slot < UnitSlot.Weapon ? null : Array.Find(Units, u => u != unit && EquippedId(u, option.slot) == option.id);

    /// <param name="option">Null = empty the slot.</param>
    public void Equip(OwnedUnitDto unit, UnitSlot slot, UnitOption option)
    {
        OwnedUnitDto other = OtherOwner(unit, option);
        if (other != null) SetEquipped(other, slot, null);
        SetEquipped(unit, slot, option);
    }

    private static void SetEquipped(OwnedUnitDto unit, UnitSlot slot, UnitOption option)
    {
        switch (slot)
        {
            case UnitSlot.Movement: unit.equippedMovementSkillId = option?.skillId ?? -1; break;
            case UnitSlot.ClassSkill: unit.equippedClassSkillId = option?.skillId ?? -1; break;
            case UnitSlot.Weapon: unit.equippedOwnedWeaponId = option?.id ?? ""; break;
            default: unit.equippedOwnedTrinketId = option?.id ?? ""; break;
        }
    }

    // -------------------------------------------------------
    // Stats
    // -------------------------------------------------------

    /// <summary>The unit's stats with what it has equipped. A unit the player does not own: its first grade, bare.</summary>
    public UnitGradeStatsDto Stats(int uId) => Stats(uId, null, null);

    /// <summary>The same, as if <paramref name="option"/> (null = nothing) were in <paramref name="changed"/>.</summary>
    public UnitGradeStatsDto Stats(int uId, UnitSlot? changed, UnitOption option)
    {
        OwnedUnitDto unit = Owned(uId);
        var grades = Definition(uId)?.statsByGrade;
        var sum = new UnitGradeStatsDto { damageMultiplier = 100 };
        if (grades != null && grades.Length > 0)
        {
            UnitGradeStatsDto own = unit == null ? grades[0] : Array.Find(grades, g => g.grade == unit.grade) ?? grades[^1];
            sum.maxHP = own.maxHP;
            sum.maxSkillPoint = own.maxSkillPoint;
            sum.speed = own.speed;
            sum.damageMultiplier = own.damageMultiplier;
            sum.damageReduction = own.damageReduction;
        }

        foreach (var slot in new[] { UnitSlot.Weapon, UnitSlot.Trinket })
        {
            var mods = (slot == changed ? option : Equipped(unit, slot))?.mods;
            if (mods == null) continue;
            sum.maxHP += mods.maxHP;
            sum.maxSkillPoint += mods.maxSkillPoint;
            sum.speed += mods.speed;
            sum.damageMultiplier += mods.damageMultiplier;
            sum.damageReduction += mods.damageReduction;
        }
        return sum;
    }
}
