using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// FN-05 (SpeedConfig), FN-06 (DamagePipeline & HealPipeline), FN-07 (UnitRecalculator & 5 Pattern Reach Buffs).
/// </summary>
public class CombatPipelineAndSpeedTests
{
    private GameObject _sessionGo;
    private GridMapAsset _mapAsset;
    private SpeedConfig _tempSpeedConfig;

    [TearDown]
    public void TearDown()
    {
        if (_sessionGo != null) Object.DestroyImmediate(_sessionGo);
        if (_mapAsset != null) Object.DestroyImmediate(_mapAsset);
        if (_tempSpeedConfig != null) Object.DestroyImmediate(_tempSpeedConfig);
    }

    // -------------------------------------------------------
    // FN-05: SpeedConfig (Step Range & Alternating Steps)
    // -------------------------------------------------------

    [Test]
    public void FN05_SpeedConfig_ProductionAsset_LoadsValidNonOverlappingTiers()
    {
        var cfg = PactkeeperTestFixture.LoadAsset<SpeedConfig>(PactkeeperTestFixture.SpeedConfigPath);
        Assert.IsNotNull(cfg);
        Assert.IsNotNull(cfg.tiers);
        Assert.Greater(cfg.tiers.Length, 0);

        Vector2Int slowRange = cfg.GetStepRange(100);
        Vector2Int fastRange = cfg.GetStepRange(150);
        Assert.GreaterOrEqual(slowRange.y, fastRange.x, "Higher speed must not require more base steps than lower speed.");
    }

    [TestCase(100, 10, 10)]
    [TestCase(115, 9, 10)]
    [TestCase(125, 9, 9)]
    [TestCase(155, 7, 8)]
    public void FN05_SpeedConfig_GetStepRange_MapsStandardSpeedBrackets(int speed, int expectedLow, int expectedHigh)
    {
        _tempSpeedConfig = ScriptableObject.CreateInstance<SpeedConfig>();
        _tempSpeedConfig.tiers = new[]
        {
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(0, 109),   stepRange = new Vector2Int(10, 10) },
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(110, 119), stepRange = new Vector2Int(9, 10) },
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(120, 129), stepRange = new Vector2Int(9, 9) },
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(130, 139), stepRange = new Vector2Int(8, 9) },
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(140, 149), stepRange = new Vector2Int(8, 8) },
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(150, 159), stepRange = new Vector2Int(7, 8) },
        };

        Vector2Int range = _tempSpeedConfig.GetStepRange(speed);
        Assert.AreEqual(expectedLow, range.x);
        Assert.AreEqual(expectedHigh, range.y);
    }

    [Test]
    public void FN05_SpeedConfig_GetNextStep_AlternatesBetweenLowAndHighStep()
    {
        _tempSpeedConfig = ScriptableObject.CreateInstance<SpeedConfig>();
        _tempSpeedConfig.tiers = new[]
        {
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(150, 159), stepRange = new Vector2Int(7, 8) }
        };

        Assert.AreEqual(7, _tempSpeedConfig.GetNextStep(155, useLow: true));
        Assert.AreEqual(8, _tempSpeedConfig.GetNextStep(155, useLow: false));
    }

    [Test]
    public void FN05_SpeedConfig_OutOfBoundsSpeed_ClampsToLowestOrHighestTier()
    {
        _tempSpeedConfig = ScriptableObject.CreateInstance<SpeedConfig>();
        _tempSpeedConfig.tiers = new[]
        {
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(50, 100),  stepRange = new Vector2Int(10, 10) },
            new SpeedConfig.SpeedTier { speedRange = new Vector2Int(150, 200), stepRange = new Vector2Int(7, 7) },
        };

        Assert.AreEqual(new Vector2Int(10, 10), _tempSpeedConfig.GetStepRange(10));
        Assert.AreEqual(new Vector2Int(7, 7), _tempSpeedConfig.GetStepRange(999));
    }

    [Test]
    public void FN05_SpeedConfig_EmptyTiers_ReturnsSafeFallback()
    {
        _tempSpeedConfig = ScriptableObject.CreateInstance<SpeedConfig>();
        _tempSpeedConfig.tiers = new SpeedConfig.SpeedTier[0];
        UnityEngine.TestTools.LogAssert.Expect(LogType.Error, "[SpeedConfig] No tiers defined!");

        Assert.AreEqual(new Vector2Int(8, 9), _tempSpeedConfig.GetStepRange(120));
    }

    [Test]
    public void FN05_SpeedConfig_NegativeSpeed_ReturnsInfiniteStep9999()
    {
        var cfg = PactkeeperTestFixture.LoadAsset<SpeedConfig>(PactkeeperTestFixture.SpeedConfigPath);
        Assert.IsNotNull(cfg);
        Assert.AreEqual(new Vector2Int(SpeedConfig.InfiniteStep, SpeedConfig.InfiniteStep), cfg.GetStepRange(-1));
        Assert.AreEqual(new Vector2Int(SpeedConfig.InfiniteStep, SpeedConfig.InfiniteStep), cfg.GetStepRange(-99));
        Assert.AreEqual(SpeedConfig.InfiniteStep, cfg.GetNextStep(-1, useLow: true));
        Assert.AreEqual(SpeedConfig.InfiniteStep, cfg.GetNextStep(-1, useLow: false));
    }

    // -------------------------------------------------------
    // FN-06: DamagePipeline & HealPipeline
    // -------------------------------------------------------

    [Test]
    public void FN06_DamagePipeline_BaselineAttack_DealsExactBaseDamage()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var target = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, target }, new List<int> { 1 }, new List<int> { 2 });

        var ctx = DamagePipeline.Compute(session, attacker, target, baseValue: 1);
        Assert.AreEqual(1, ctx.Final);
    }

    [Test]
    public void FN06_DamagePipeline_MultiplicativeBuffStacking_X2ThenX2EqualsX4()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var target = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 6);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, target }, new List<int> { 1 }, new List<int> { 2 });

        var crit = session.effectRegistry.Get(20012) as ServerPassiveEffectBase; // Critical Hit x2
        var fury = session.effectRegistry.Get(20021) as ServerPassiveEffectBase; // Fury x2
        session.AddEffect(attacker.Id, crit);
        session.AddEffect(attacker.Id, fury);

        var ctx = DamagePipeline.Compute(session, attacker, target, baseValue: 1);
        Assert.AreEqual(4, ctx.Final);
    }

    [Test]
    public void FN06_DamagePipeline_ReductionClampedAt90Percent_AndMinDamageIsOne()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var target = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 5);
        target.DamageReduction = 250; // Extreme reduction -> clamped to 90%
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, target }, new List<int> { 1 }, new List<int> { 2 });

        var ctxLow = DamagePipeline.Compute(session, attacker, target, baseValue: 1);
        Assert.AreEqual(90, ctxLow.ReductionPercent);
        Assert.AreEqual(1, ctxLow.Final, "Damage can never drop below 1.");

        var ctxHigh = DamagePipeline.Compute(session, attacker, target, baseValue: 20);
        Assert.AreEqual(2, ctxHigh.Final, "20 * (100 - 90)% = 2.");
    }

    [Test]
    public void FN06_DamagePipeline_IronBodyCap_OverridesMultipliedDamageToOne()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var target = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, target }, new List<int> { 1 }, new List<int> { 2 });

        var fury = session.effectRegistry.Get(20021) as ServerPassiveEffectBase;
        var ironBody = session.effectRegistry.Get(20008) as ServerPassiveEffectBase;
        session.AddEffect(attacker.Id, fury);
        session.AddEffect(target.Id, ironBody);

        var ctx = DamagePipeline.Compute(session, attacker, target, baseValue: 3);
        Assert.AreEqual(1, ctx.Cap);
        Assert.AreEqual(1, ctx.Final);
    }

    [Test]
    public void FN06_DamagePipeline_Apply_LethalHitKillsTargetAndRecordsStats()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var target = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 1);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, target }, new List<int> { 1 }, new List<int> { 2 });

        var ctx = DamagePipeline.Compute(session, attacker, target, baseValue: 3);
        bool killed = DamagePipeline.Apply(session, ref ctx);

        Assert.IsTrue(killed);
        Assert.IsNull(session.GetUnitByUnitId(2), "Dead unit must be removed from session.");
        Assert.AreEqual(1, session.Stats.Get(session, attacker).Kills);
        Assert.AreEqual(1, session.Stats.Get(session, attacker).DamageDealt, "Overkill damage must not inflate DamageDealt.");
    }

    [Test]
    public void FN06_HealPipeline_Apply_ClampsAtMaxHPAndReturnsActualRestored()
    {
        var doc = PactkeeperTestFixture.CreateUnit(1, 5, new Vector3Int(0, 0, 0));
        var ally = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        ally.CurrentHP = 3;
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { doc, ally }, new List<int> { 1, 2 }, new List<int>());

        var ctx = HealPipeline.Compute(doc, ally, baseValue: 3);
        HealPipeline.Apply(session, ref ctx);

        Assert.AreEqual(4, ally.CurrentHP);
        Assert.AreEqual(1, ctx.Restored);
        Assert.AreEqual(1, session.Stats.Get(session, doc).HealingDone);
    }

    [Test]
    public void FN06_HealPipeline_Apply_FullHPTarget_RestoresZero()
    {
        var doc = PactkeeperTestFixture.CreateUnit(1, 5, new Vector3Int(0, 0, 0));
        var ally = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { doc, ally }, new List<int> { 1, 2 }, new List<int>());

        var ctx = HealPipeline.Compute(doc, ally, baseValue: 1);
        HealPipeline.Apply(session, ref ctx);

        Assert.AreEqual(0, ctx.Restored);
        Assert.AreEqual(4, ally.CurrentHP);
    }

    [Test]
    public void FN06_DamagePipeline_Compute_InvalidNegativeBaseOrReduction_ClampsSafely()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var target = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 5);
        target.DamageReduction = -50; // Abnormal negative reduction must clamp to 0%, never inflate damage
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, target }, new List<int> { 1 }, new List<int> { 2 });

        var ctxNegBase = DamagePipeline.Compute(session, attacker, target, baseValue: -5);
        Assert.AreEqual(0, ctxNegBase.ReductionPercent, "Negative DamageReduction must clamp to 0%.");
        Assert.AreEqual(1, ctxNegBase.Final, "Negative base damage must clamp safely to minimum 1 DMG.");

        var ctxPosBase = DamagePipeline.Compute(session, attacker, target, baseValue: 2);
        Assert.AreEqual(0, ctxPosBase.ReductionPercent);
        Assert.AreEqual(2, ctxPosBase.Final, "Negative reduction must not amplify damage beyond base value.");
    }

    // -------------------------------------------------------
    // FN-07: UnitRecalculator & All 5 Pattern Reach Buffs
    // -------------------------------------------------------

    private HashSet<Vector2Int> GetPatternCoords(UnitData unit, int skillId)
    {
        var p = unit.SkillPatterns.First(x => x.SkillId == skillId);
        return new HashSet<Vector2Int>(p.TargetCells.Select(c => new Vector2Int(c.x, c.y)));
    }

    [Test]
    public void FN07_HorizontalReachBuff_FarSight_ExtendsBowHorizontallyOnly()
    {
        var archer = PactkeeperTestFixture.CreateUnit(1, 4, Vector3Int.zero, moveSkillId: 1004, weaponSkillId: 2004, classSkillId: 3004, trinketSkillId: 4002);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { archer }, new List<int> { 1 }, new List<int>());

        session.AddEffect(archer.Id, session.effectRegistry.Get(20002) as ServerPassiveEffectBase); // Far Sight
        UnitRecalculator.RecalculateAll(session);

        var bowCells = GetPatternCoords(archer, 2004);
        Assert.IsTrue(bowCells.Contains(new Vector2Int(-3, 0)));
        Assert.IsTrue(bowCells.Contains(new Vector2Int(3, 0)));
        Assert.IsFalse(bowCells.Contains(new Vector2Int(0, 3)));
        Assert.IsFalse(bowCells.Contains(new Vector2Int(0, -3)));
    }

    [Test]
    public void FN07_VerticalReachBuff_SharpSight_ExtendsStaffVertically_From4To12Cells()
    {
        var druid = PactkeeperTestFixture.CreateUnit(1, 6, Vector3Int.zero, moveSkillId: 1006, weaponSkillId: 2006, classSkillId: 3006, trinketSkillId: 4004);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { druid }, new List<int> { 1 }, new List<int>());

        session.AddEffect(druid.Id, session.effectRegistry.Get(20003) as ServerPassiveEffectBase); // Sharp Sight
        UnitRecalculator.RecalculateAll(session);

        var staffCells = GetPatternCoords(druid, 2006);
        Assert.AreEqual(12, staffCells.Count);
        Assert.IsTrue(staffCells.Contains(new Vector2Int(2, 1)));
        Assert.IsTrue(staffCells.Contains(new Vector2Int(-2, -1)));
    }

    [Test]
    public void FN07_FocusedAimBuff_ExtendsBowOnBothAxesSimultaneously()
    {
        var archer = PactkeeperTestFixture.CreateUnit(1, 4, Vector3Int.zero, moveSkillId: 1004, weaponSkillId: 2004, classSkillId: 3004);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { archer }, new List<int> { 1 }, new List<int>());

        session.AddEffect(archer.Id, session.effectRegistry.Get(20001) as ServerPassiveEffectBase); // Focused Aim
        UnitRecalculator.RecalculateAll(session);

        var bowCells = GetPatternCoords(archer, 2004);
        Assert.IsTrue(bowCells.Contains(new Vector2Int(-3, 0)));
        Assert.IsTrue(bowCells.Contains(new Vector2Int(3, 0)));
        Assert.IsTrue(bowCells.Contains(new Vector2Int(0, 3)));
        Assert.IsTrue(bowCells.Contains(new Vector2Int(0, -3)));
    }

    [Test]
    public void FN07_MovementHorizontalReachBuff_Turbo_ExtendsTankMoveHorizontallyOnly()
    {
        var tank = PactkeeperTestFixture.CreateUnit(1, 2, Vector3Int.zero, moveSkillId: 1002, weaponSkillId: 2002, classSkillId: 3002, trinketSkillId: 4003);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { tank }, new List<int> { 1 }, new List<int>());

        session.AddEffect(tank.Id, session.effectRegistry.Get(20004) as ServerPassiveEffectBase); // Turbo
        UnitRecalculator.RecalculateAll(session);

        var moveCells = GetPatternCoords(tank, 1002);
        Assert.AreEqual(8, moveCells.Count);
        Assert.IsTrue(moveCells.Contains(new Vector2Int(-3, 0)));
        Assert.IsTrue(moveCells.Contains(new Vector2Int(3, 0)));
        Assert.IsFalse(moveCells.Contains(new Vector2Int(0, 2)));
        Assert.IsFalse(moveCells.Contains(new Vector2Int(0, -2)));
    }

    [Test]
    public void FN07_MovementHorizontalReachBuff_Turbo_ExtendsArcherMoveFrom8To12Cells()
    {
        var archer = PactkeeperTestFixture.CreateUnit(1, 4, Vector3Int.zero, moveSkillId: 1004, weaponSkillId: 2004, classSkillId: 3004, trinketSkillId: 4003);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { archer }, new List<int> { 1 }, new List<int>());

        session.AddEffect(archer.Id, session.effectRegistry.Get(20004) as ServerPassiveEffectBase);
        UnitRecalculator.RecalculateAll(session);

        var moveCells = GetPatternCoords(archer, 1004);
        Assert.AreEqual(12, moveCells.Count);
        Assert.IsTrue(moveCells.Contains(new Vector2Int(-3, 2)));
        Assert.IsTrue(moveCells.Contains(new Vector2Int(3, -2)));
    }

    [Test]
    public void FN07_MovementVerticalReachBuff_Strut_ExtendsTankMoveVerticallyOnly()
    {
        var tank = PactkeeperTestFixture.CreateUnit(1, 2, Vector3Int.zero, moveSkillId: 1002, weaponSkillId: 2002, classSkillId: 3002, trinketSkillId: 4001);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { tank }, new List<int> { 1 }, new List<int>());

        session.AddEffect(tank.Id, session.effectRegistry.Get(20005) as ServerPassiveEffectBase); // Strut
        UnitRecalculator.RecalculateAll(session);

        var moveCells = GetPatternCoords(tank, 1002);
        Assert.AreEqual(8, moveCells.Count);
        Assert.IsTrue(moveCells.Contains(new Vector2Int(0, 2)));
        Assert.IsTrue(moveCells.Contains(new Vector2Int(0, -2)));
        Assert.IsFalse(moveCells.Contains(new Vector2Int(3, 0)));
    }

    [Test]
    public void FN07_ReachBuffs_DoNotMutateFixedPatternSkills_LikeWarriorPush()
    {
        var warrior = PactkeeperTestFixture.CreateUnit(1, 3, Vector3Int.zero, moveSkillId: 1003, weaponSkillId: 2003, classSkillId: 3003, trinketSkillId: 4002);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { warrior }, new List<int> { 1 }, new List<int>());

        session.AddEffect(warrior.Id, session.effectRegistry.Get(20002) as ServerPassiveEffectBase); // Far Sight
        session.AddEffect(warrior.Id, session.effectRegistry.Get(20003) as ServerPassiveEffectBase); // Sharp Sight
        UnitRecalculator.RecalculateAll(session);

        var pushCells = GetPatternCoords(warrior, 3003);
        Assert.AreEqual(8, pushCells.Count, "Push! has isTargetPatternFixed=1 and must remain strictly 8 adjacent cells.");
    }

    [Test]
    public void FN07_UnitRecalculator_RemovesBuffCleanly_RestoringBasePattern()
    {
        var tank = PactkeeperTestFixture.CreateUnit(1, 2, Vector3Int.zero, moveSkillId: 1002, weaponSkillId: 2002, classSkillId: 3002);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { tank }, new List<int> { 1 }, new List<int>());

        var inst = session.AddEffect(tank.Id, session.effectRegistry.Get(20004) as ServerPassiveEffectBase);
        UnitRecalculator.RecalculateAll(session);
        Assert.AreEqual(8, GetPatternCoords(tank, 1002).Count);

        session.RemoveEffect(tank.Id, inst);
        UnitRecalculator.RecalculateAll(session);
        Assert.AreEqual(6, GetPatternCoords(tank, 1002).Count);
    }

    [Test]
    public void FN07_UnitRecalculator_InvalidNegativeOrUnknownSkillId_SkipsGracefullyWithoutCrash()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 2, Vector3Int.zero, moveSkillId: 1002, weaponSkillId: 2002, classSkillId: 99999, trinketSkillId: -1);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { unit }, new List<int> { 1 }, new List<int>());

        Assert.DoesNotThrow(() => UnitRecalculator.RecalculateAll(session));
        Assert.AreEqual(2, unit.SkillPatterns.Length, "Only valid movement and weapon skills should produce patterns; -1 and unknown 99999 must be skipped.");
        Assert.IsFalse(unit.SkillPatterns.Any(p => p.SkillId == 99999));
        Assert.IsFalse(unit.SkillPatterns.Any(p => p.SkillId == -1));
    }
}
