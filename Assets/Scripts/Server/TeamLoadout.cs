using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class TeamLoadout
{
    public int TeamId;
    public ulong ClientId;
    public string PlayerId = string.Empty;
    public List<PlayerUnitLoadout> Units;
}

public class PlayerUnitLoadout
{
    public int UId;
    public int PassiveSkillId;
    public int MovementSkillId;
    public int WeaponSkillId;
    public int ClassSkillId;
    public int TrinketSkillId;
    public int MaxHP;
    public int CurrentHP;
    public int MaxSkillPoint;
    public int CurrentSkillPoint;
    public int Speed;
    public int InitialStepOverride = -1;
    public int DamageMultiplier;
    public int DamageReduction;
}   