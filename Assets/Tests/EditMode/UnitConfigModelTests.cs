using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>The unit config screen's rules for equipping and stats. They must match the backend's PlayerProfileService.</summary>
public class UnitConfigModelTests
{
    private UnitConfigModel _data;

    [SetUp]
    public void SetUp()
    {
        // Read from JSON like the real thing, so the field names are checked too
        _data = new UnitConfigModel
        {
            unitDefinitions = new[]
            {
                JsonUtility.FromJson<UnitDefinitionDto>("{\"uId\":1,\"passiveSkillId\":5001,\"classIds\":[1],\"statsByGrade\":[{\"grade\":1,\"maxHP\":2,\"speed\":130,\"maxSkillPoint\":2,\"damageMultiplier\":100,\"damageReduction\":0},{\"grade\":2,\"maxHP\":3,\"speed\":140,\"maxSkillPoint\":2,\"damageMultiplier\":110,\"damageReduction\":0}]}"),
                JsonUtility.FromJson<UnitDefinitionDto>("{\"uId\":7,\"classIds\":[3,2],\"statsByGrade\":[{\"grade\":1,\"maxHP\":4,\"speed\":120,\"maxSkillPoint\":2,\"damageMultiplier\":100,\"damageReduction\":0}]}")
            },
            classDefinitions = new[]
            {
                new ClassDefinitionDto { classId = 1, movementSkillId = 1001, classSkillId = 3001 },
                new ClassDefinitionDto { classId = 2, movementSkillId = 1002, classSkillId = 3002 },
                new ClassDefinitionDto { classId = 3, movementSkillId = 1003, classSkillId = 3003 }
            },
            weaponDefinitions = new[]
            {
                new WeaponDefinitionDto { weaponId = 11, classId = 1, skillId = 2001, name = "Dagger", statModifiers = new EquipmentStatModifiersDto { speed = -5 } },
                new WeaponDefinitionDto { weaponId = 13, classId = 3, skillId = 2003, name = "Axe", statModifiers = new EquipmentStatModifiersDto { maxHP = 1 } }
            },
            trinketDefinitions = new[] { new TrinketDefinitionDto { trinketId = 21, skillId = 4001, name = "Heels", statModifiers = new EquipmentStatModifiersDto { speed = 10 } } }
        };
        _data.SetProfile(new PlayerProfileResponse
        {
            ownedUnits = new[]
            {
                new OwnedUnitDto { ownedUnitId = "a", unitDefinitionUId = 1, grade = 2, unlockedClassIds = new[] { 1 }, equippedMovementSkillId = 1001, equippedClassSkillId = -1, equippedOwnedWeaponId = "w1", equippedOwnedTrinketId = "t1" },
                new OwnedUnitDto { ownedUnitId = "b", unitDefinitionUId = 7, grade = 1, unlockedClassIds = new[] { 3 }, equippedMovementSkillId = -1, equippedClassSkillId = -1 }
            },
            ownedWeapons = new[] { new OwnedWeaponDto { ownedWeaponId = "w1", weaponDefinitionId = 11 }, new OwnedWeaponDto { ownedWeaponId = "w2", weaponDefinitionId = 13 } },
            ownedTrinkets = new[] { new OwnedTrinketDto { ownedTrinketId = "t1", trinketDefinitionId = 21 } }
        });
    }

    [Test]
    public void Options_OnlyFromUnlockedClasses()
    {
        CollectionAssert.AreEqual(new[] { "w1" }, _data.Options(_data.Owned(1), UnitSlot.Weapon).Select(o => o.id));
        CollectionAssert.AreEqual(new[] { "1003" }, _data.Options(_data.Owned(7), UnitSlot.Movement).Select(o => o.id), "the second class is not unlocked yet");
        CollectionAssert.AreEqual(new[] { "t1" }, _data.Options(_data.Owned(7), UnitSlot.Trinket).Select(o => o.id), "trinkets fit everyone");
        Assert.IsNull(_data.Equipped(_data.Owned(1), UnitSlot.ClassSkill), "-1 is an empty slot");
    }

    [Test]
    public void Stats_AreGradePlusEquipment_AndPreviewChangesNothing()
    {
        Assert.AreEqual(140 - 5 + 10, _data.Stats(1).speed);
        Assert.AreEqual(110, _data.Stats(1).damageMultiplier);
        Assert.AreEqual(140 + 10, _data.Stats(1, UnitSlot.Weapon, null).speed);
        Assert.AreEqual(140 - 5 + 10, _data.Stats(1).speed);
    }

    [Test]
    public void EquippingAnItemOfAnotherUnit_TakesItFromThatUnit_AndCanBeTakenBack()
    {
        string before = _data.Snapshot();
        UnitOption heels = _data.Options(_data.Owned(7), UnitSlot.Trinket)[0];
        Assert.AreSame(_data.Owned(1), _data.OtherOwner(_data.Owned(7), heels));

        _data.Equip(_data.Owned(7), UnitSlot.Trinket, heels);
        Assert.AreEqual("t1", _data.Owned(7).equippedOwnedTrinketId);
        Assert.IsNull(_data.Equipped(_data.Owned(1), UnitSlot.Trinket));

        _data.Restore(before);
        Assert.AreEqual("t1", _data.Owned(1).equippedOwnedTrinketId);
        Assert.IsNull(_data.Equipped(_data.Owned(7), UnitSlot.Trinket));
    }
}
