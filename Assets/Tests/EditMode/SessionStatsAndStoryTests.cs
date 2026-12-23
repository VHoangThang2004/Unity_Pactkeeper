using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// FN-11: ServerMatchSession State, Effect Views, Skill Usage Tracking & MatchStats Aggregation
/// FN-12: StoryEncounterRegistry & StoryEncounterConfig (Chapters 0-4, AI Modes, Challenge Rules & Boss Slayer)
/// </summary>
public class SessionStatsAndStoryTests
{
    private GameObject _hostGo;
    private GridMapAsset _mapAsset;
    private ServerMatchSession _session;

    [TearDown]
    public void TearDown()
    {
        if (_hostGo != null) Object.DestroyImmediate(_hostGo);
        if (_mapAsset != null) Object.DestroyImmediate(_mapAsset);
        _hostGo = null;
        _mapAsset = null;
        _session = null;
    }

    // ---------------------------------------------------------
    // FN-11: ServerMatchSession & MatchStats
    // ---------------------------------------------------------

    [Test]
    public void FN11_AddEffect_ReAddingCapsStacksAndRefreshesDuration()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 3, new Vector3Int(0, 0, 0));
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData> { unit }, new List<int> { 1 }, new List<int>());

        // Clone a real concrete ServerPassiveEffectBase asset (e.g., 20017 Catastrophe Naturelle) so we never mutate disk assets
        var template = _session.effectRegistry.Get(20017) as ServerPassiveEffectBase;
        Assert.IsNotNull(template);
        var buff = Object.Instantiate(template);
        buff.effectId = 99001;
        buff.durationInstants = 4;
        buff.maxStacks = 2;
        buff.isPermanent = false;

        try
        {
            var inst1 = _session.AddEffect(unit.Id, buff);
            Assert.AreEqual(1, inst1.stacks);
            Assert.AreEqual(4, inst1.remainingInstants);

            inst1.remainingInstants = 1;
            var inst2 = _session.AddEffect(unit.Id, buff);
            Assert.AreSame(inst1, inst2);
            Assert.AreEqual(2, inst2.stacks);
            Assert.AreEqual(4, inst2.remainingInstants, "Re-adding must refresh remaining instants.");

            var inst3 = _session.AddEffect(unit.Id, buff);
            Assert.AreEqual(2, inst3.stacks, "Stacks must cap at maxStacks.");
        }
        finally
        {
            Object.DestroyImmediate(buff);
        }
    }

    [Test]
    public void FN11_SyncEffectViews_ComputesExpiryInstantAndPermanentMinusOne()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData> { unit }, new List<int> { 1 }, new List<int>());
        _session.CurrentInstant = 10;

        var template = _session.effectRegistry.Get(20017) as ServerPassiveEffectBase;
        Assert.IsNotNull(template);
        var tempBuff = Object.Instantiate(template);
        tempBuff.effectId = 99002;
        tempBuff.durationInstants = 5;
        tempBuff.maxStacks = 3;
        tempBuff.isPermanent = false;

        var permBuff = Object.Instantiate(template);
        permBuff.effectId = 99003;
        permBuff.durationInstants = 0;
        permBuff.maxStacks = 1;
        permBuff.isPermanent = true;

        try
        {
            _session.AddEffect(unit.Id, tempBuff);
            _session.AddEffect(unit.Id, permBuff, permanent: true);
            _session.SyncEffectViews(unit);

            Assert.AreEqual(2, unit.ActiveEffects.Length);
            var tempView = unit.ActiveEffects.First(v => v.EffectId == 99002);
            var permView = unit.ActiveEffects.First(v => v.EffectId == 99003);
            Assert.AreEqual(15, tempView.ExpiresAtInstant, "Temporary effect expires at CurrentInstant + remainingInstants.");
            Assert.AreEqual(-1, permView.ExpiresAtInstant, "Permanent effect must report ExpiresAtInstant = -1.");
        }
        finally
        {
            Object.DestroyImmediate(tempBuff);
            Object.DestroyImmediate(permBuff);
        }
    }

    [Test]
    public void FN11_RemoveEffect_RemovesInstanceCleanly()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData> { unit }, new List<int> { 1 }, new List<int>());

        var template = _session.effectRegistry.Get(20017) as ServerPassiveEffectBase;
        Assert.IsNotNull(template);
        var buff = Object.Instantiate(template);
        buff.effectId = 99004;
        buff.durationInstants = 3;
        buff.maxStacks = 1;

        try
        {
            var inst = _session.AddEffect(unit.Id, buff);
            Assert.AreEqual(1, _session.GetUnitActiveEffects(unit.Id).Count);

            _session.RemoveEffect(unit.Id, inst);
            _session.SyncEffectViews(unit);
            Assert.AreEqual(0, _session.GetUnitActiveEffects(unit.Id).Count);
            Assert.AreEqual(0, unit.ActiveEffects.Length);
        }
        finally
        {
            Object.DestroyImmediate(buff);
        }
    }

    [Test]
    public void FN11_SecretData_IsolatedPerTeamAndSafeOutOfBounds()
    {
        var u0 = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData> { u0 }, new List<int> { 1 }, new List<int>());

        _session.SetSecretData(0, new SecretData { Data = "team0_secret" });
        _session.SetSecretData(1, new SecretData { Data = "team1_secret" });
        _session.SetSecretData(-1, new SecretData { Data = "ignored" });
        _session.SetSecretData(99, new SecretData { Data = "ignored" });

        Assert.AreEqual("team0_secret", _session.GetSecretData(0).Data);
        Assert.AreEqual("team1_secret", _session.GetSecretData(1).Data);
        Assert.AreEqual(default(SecretData), _session.GetSecretData(-1));
        Assert.AreEqual(default(SecretData), _session.GetSecretData(99));
    }

    [Test]
    public void FN11_CanUseSkill_AndRecordSkillUsage_RespectsSPAndInstantLimits()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 3, new Vector3Int(0, 0, 0), sp: 1, weaponSkillId: 2001);
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData> { unit }, new List<int> { 1 }, new List<int>());

        var skill = ScriptableObject.CreateInstance<SkillDefinition>();
        skill.skillId = 2001;
        skill.skillPointCost = 1;
        skill.useLimitPerInstant = 1;
        skill.useLimitTotal = 2;

        try
        {
            Assert.IsTrue(_session.CanUseSkill(unit.Id, 2001, skill));

            _session.RecordSkillUsage(unit.Id, 2001);
            Assert.IsFalse(_session.CanUseSkill(unit.Id, 2001, skill), "Instant limit (1) should block second use in same instant.");

            _session.ResetInstantSkillUsage();
            Assert.IsTrue(_session.CanUseSkill(unit.Id, 2001, skill), "After instant reset, 2nd total use should be allowed.");

            _session.RecordSkillUsage(unit.Id, 2001);
            _session.ResetInstantSkillUsage();
            Assert.IsFalse(_session.CanUseSkill(unit.Id, 2001, skill), "Total limit (2) must block 3rd use permanently.");

            unit.CurrentSkillPoint = 0;
            skill.useLimitTotal = -1;
            Assert.IsFalse(_session.CanUseSkill(unit.Id, 2001, skill), "0 SP must block 1 SP skill.");
        }
        finally
        {
            Object.DestroyImmediate(skill);
        }
    }

    [Test]
    public void FN11_ReloadInstant_MarksTeamEndedWhenNoUnitsReady()
    {
        var u0 = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var u1 = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0));
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData> { u0, u1 }, new List<int> { 1 }, new List<int> { 2 });

        _session.ReadyUnitIds = new List<int> { 1 };
        _session.ReloadInstant();

        Assert.AreEqual(1, _session.OwnedReadyUnitCount(0));
        Assert.AreEqual(0, _session.OwnedReadyUnitCount(1));
        Assert.IsFalse(_session.GetTeamDataByTeamId(0).isInstantEnded);
        Assert.IsTrue(_session.GetTeamDataByTeamId(1).isInstantEnded);
    }

    [Test]
    public void FN11_MatchStats_AggregatesDamageHealKillsTimeoutsAndFillReport()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 3, new Vector3Int(0, 0, 0));
        var medic = PactkeeperTestFixture.CreateUnit(2, 5, new Vector3Int(-1, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(3, 1, new Vector3Int(1, 0, 0));
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData> { ally, medic, enemy },
            new List<int> { 1, 2 }, new List<int> { 3 });
        _session.CurrentInstant = 7;

        _session.Stats.Damage(_session, ally, enemy, dealt: 2, killed: true);
        _session.Stats.Heal(_session, medic, restored: 1);
        _session.Stats.SkillUsed(_session, ally, 2001);
        _session.Stats.SkillUsed(_session, ally, 2001);
        _session.Stats.Timeout(teamId: 0);

        var team0Report = new AfterMatchPlayerReport();
        var team1Report = new AfterMatchPlayerReport();
        _session.Stats.FillReport(_session, 0, team0Report);
        _session.Stats.FillReport(_session, 1, team1Report);

        Assert.AreEqual(2, team0Report.damageDealt);
        Assert.AreEqual(1, team0Report.healingDone);
        Assert.AreEqual(1, team0Report.timeouts);
        Assert.AreEqual(2, team0Report.units.Length);
        var allyReport = team0Report.units.First(u => u.uId == 3);
        Assert.AreEqual(1, allyReport.kills);
        Assert.IsTrue(allyReport.alive);
        Assert.AreEqual(2, allyReport.skillUses.First(s => s.skillId == 2001).count);

        Assert.AreEqual(2, team1Report.damageTaken);
        var enemyReport = team1Report.units.First(u => u.uId == 1);
        Assert.IsFalse(enemyReport.alive);
        Assert.AreEqual(7, enemyReport.diedAtInstant);
        Assert.AreEqual(3, enemyReport.killedByUId);
    }

    [Test]
    public void FN11_CanUseSkill_AndIsValidSkillTarget_RejectUnknownUnitAndInvalidTarget()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 3, new Vector3Int(0, 0, 0), sp: 2, weaponSkillId: 2001);
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData> { unit }, new List<int> { 1 }, new List<int>());
        UnitRecalculator.RecalculateAll(_session);

        var skill = ScriptableObject.CreateInstance<SkillDefinition>();
        skill.skillId = 2001;
        skill.skillPointCost = 1;
        skill.useLimitPerInstant = 1;
        skill.useLimitTotal = -1;

        try
        {
            Assert.IsFalse(_session.CanUseSkill(9999, 2001, skill), "Unknown unitId must be rejected by CanUseSkill.");
            Assert.IsFalse(_session.IsValidSkillTarget(unit, 9999, new Vector3Int(1, 0, 0)), "Skill not in unit's active slots must be rejected.");
            Assert.IsFalse(_session.IsValidSkillTarget(unit, 2001, new Vector3Int(9, 9, 0)), "Out-of-pattern target cell must be rejected.");
        }
        finally
        {
            Object.DestroyImmediate(skill);
        }
    }

    // ---------------------------------------------------------
    // FN-12: StoryEncounterRegistry & StoryEncounterConfig
    // ---------------------------------------------------------

    [Test]
    public void FN12_StoryEncounterRegistry_AllElevenCampaignStagesExist()
    {
        var reg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        Assert.IsNotNull(reg, "StoryEncounterRegistry.asset must exist.");
        reg.Init();

        var expectedStages = new (int ch, int sc)[]
        {
            (0, 1), (0, 2), (0, 3),
            (1, 1), (1, 2), (1, 3),
            (2, 1), (2, 2),
            (3, 1), (3, 2),
            (4, 1)
        };

        foreach (var (ch, sc) in expectedStages)
        {
            var cfg = reg.Get(ch, sc);
            Assert.IsNotNull(cfg, $"Missing StoryEncounterConfig for C{ch}_S{sc}.");
            Assert.IsFalse(string.IsNullOrEmpty(cfg.mapId), $"C{ch}_S{sc} must have a valid mapId.");
            Assert.Greater(cfg.aiUnits.Count, 0, $"C{ch}_S{sc} must define at least 1 AI enemy unit.");
        }
    }

    [Test]
    public void FN12_StoryEncounterRegistry_MissingStageLogsErrorAndReturnsNull()
    {
        var reg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        reg.Init();

        LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("No encounter found"));
        Assert.IsNull(reg.Get(99, 99));
    }

    [Test]
    public void FN12_StoryEncounterConfig_EffectiveAIModeProgressionAcrossChapters()
    {
        var reg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        reg.Init();

        var allStages = new (int ch, int sc)[]
        {
            (0, 1), (0, 2), (0, 3),
            (1, 1), (1, 2), (1, 3),
            (2, 1), (2, 2),
            (3, 1), (3, 2),
            (4, 1)
        };

        foreach (var (ch, sc) in allStages)
        {
            var cfg = reg.Get(ch, sc);
            Assert.IsNotNull(cfg, $"Missing StoryEncounterConfig for C{ch}_S{sc}.");
            Assert.IsFalse(cfg.alwaysWait, $"C{ch}_S{sc} must not enable deprecated alwaysWait AutoSkip.");
            Assert.AreNotEqual(StoryAIMode.AlwaysWait, cfg.GetEffectiveAIMode(), $"C{ch}_S{sc} must never resolve to AlwaysWait.");

            if (ch == 0 && sc == 1)
            {
                Assert.AreEqual(1, cfg.playerUnits.Count, "C0_S1 basics drill uses 1 Assassin.");
                Assert.AreEqual(1, cfg.playerUnits[0].uId, "C0_S1 hero must be Assassin (uId=1).");
                Assert.AreEqual(140, cfg.playerUnits[0].speed, "C0_S1 Assassin uses speed=140 (8,8) for exact 7 -> 9 instant rhythm.");
                Assert.AreEqual(8, cfg.playerUnits[0].initialStepOverride, "C0_S1 Assassin starts at initStep=8 (displays 7 at Instant 0, ready at Instant 7).");
                Assert.AreEqual(1, cfg.aiUnits.Count, "C0_S1 basics drill uses 1 immobile Straw Dummy.");
                Assert.AreEqual(99, cfg.aiUnits[0].uId, "C0_S1 enemy must be Straw Dummy (uId=99).");
                Assert.AreEqual(2, cfg.aiUnits[0].maxHP, "C0_S1 Straw Dummy must have 2 HP so high-ground Ambush (2x DMG) 1-shots while side hits (1 DMG) teach positioning.");
                Assert.AreEqual(-1, cfg.aiUnits[0].speed, "C0_S1 Straw Dummy must have speed=-1 (infinite steps).");
                Assert.AreEqual(0, cfg.challengeRules.maxInstantsLimit, "C0_S1 onboarding must have no timeout fail (maxInstantsLimit=0).");
                CollectionAssert.AreEqual(new[] { 1, 2 }, cfg.ghostOriginalSteps, "C0_S1 must configure Server Pause Ghosts at original steps [1, 2].");
                Assert.IsTrue(cfg.pauseOneInstantAfterFirstDebt, "C0_S1 must enable 1-instant Step-Debt recap Pause Ghost.");
            }
            else if (ch == 0 && sc == 2)
            {
                Assert.AreEqual(3, cfg.playerUnits.Count, "C0_S2 Skill Timing Lab must spawn 3 heroes (Assassin, Physician, Warrior).");
                CollectionAssert.AreEqual(new[] { 1, 5, 3 }, cfg.playerUnits.Select(u => u.uId).ToArray(),
                    "C0_S2 must include Assassin (1), Physician (5 for Half-Instant Heal/Triage), and Warrior (3 for Instant Push + Non-Instant Axe Swing).");
                Assert.AreEqual(3, cfg.aiUnits.Count, "C0_S2 Skill Timing Lab must spawn 3 moving Straw Dummies.");
                Assert.IsTrue(cfg.aiUnits.All(u => u.uId == 99 && u.movementSkillId == 1002 && u.weaponSkillId == -1 && u.speed > 0),
                    "All C0_S2 targets must be moving harmless Straw Dummies using Tanker's movement pattern (1002) and weaponSkillId=-1.");
                Assert.AreEqual(0, cfg.challengeRules.maxInstantsLimit, "C0_S2 Skill Timing Lab must have no timeout fail (maxInstantsLimit=0).");
            }
            else
            {
                Assert.GreaterOrEqual(cfg.playerUnits.Count, 2, $"C{ch}_S{sc} must have >= 2 player units (multi-unit combat).");
                Assert.GreaterOrEqual(cfg.aiUnits.Count, 2, $"C{ch}_S{sc} must have >= 2 AI units (no solo battles outside C0_S1).");
            }
        }
    }

    [Test]
    public void FN12_ServerSpawnManager_InitialStepOverride_DummyInfinite_AndPauseGhosts()
    {
        _session = PactkeeperTestFixture.CreateHeadlessServerSession(
            out _hostGo, out _mapAsset, new List<UnitData>(), new List<int>(), new List<int>());
        var spawner = _hostGo.AddComponent<ServerSpawnManager>();

        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(ServerSpawnManager).GetField("session", flags).SetValue(spawner, _session);
        typeof(ServerSpawnManager).GetField("speedConfig", flags).SetValue(spawner, PactkeeperTestFixture.LoadAsset<SpeedConfig>(PactkeeperTestFixture.SpeedConfigPath));

        var warriorLoadout = new PlayerUnitLoadout
        {
            UId = 3, MaxHP = 3, CurrentHP = 3, MaxSkillPoint = 3, CurrentSkillPoint = 0,
            Speed = 130, InitialStepOverride = 10, MovementSkillId = 1003, WeaponSkillId = 2003, ClassSkillId = 3003, PassiveSkillId = 5003
        };
        var dummyLoadout = new PlayerUnitLoadout
        {
            UId = 99, MaxHP = 1, CurrentHP = 1, MaxSkillPoint = 0, CurrentSkillPoint = 0,
            Speed = -1, InitialStepOverride = -1, MovementSkillId = -1, WeaponSkillId = -1, ClassSkillId = -1, PassiveSkillId = -1
        };

        var warrior = spawner.SpawnUnit(0, warriorLoadout, -2, 0);
        var dummy = spawner.SpawnUnit(1, dummyLoadout, 1, 0);
        var ghost0 = spawner.SpawnGhostUnit(teamNumber: 0, originalStep: 1);
        var ghost1 = spawner.SpawnGhostUnit(teamNumber: 0, originalStep: 2);

        Assert.AreEqual(10, warrior.CurrentStep, "InitialStepOverride=10 must override SpeedConfig default step.");
        Assert.AreEqual(SpeedConfig.InfiniteStep, dummy.CurrentStep, "speed=-1 Straw Dummy must start at InfiniteStep (9999).");
        Assert.IsTrue(ghost0.IsGhost && ghost1.IsGhost, "Pause Ghosts must report IsGhost=true.");
        Assert.AreEqual(UnitData.GhostUId, ghost0.UId);
        Assert.AreEqual(1, ghost0.CurrentStep);
        Assert.AreEqual(2, ghost1.CurrentStep);

        var occupied = _session.GetOccupiedCells(-1);
        Assert.IsTrue(occupied.Contains(new Vector3Int(-2, 0, 0)));
        Assert.IsTrue(occupied.Contains(new Vector3Int(1, 0, 0)));
        Assert.AreEqual(2, occupied.Count, "Pause Ghosts must never occupy board cells.");
        Assert.IsNull(_session.GetUnitAt(ghost0.CurrentCell), "GetUnitAt must ignore Pause Ghosts.");
    }

    [Test]
    public void FN12_ServerTimeline_ImmobileDummy_AllActiveReadyPausesCleanlyWithoutJumpingTo151()
    {
        var assassin = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(-1, -1, 0), speed: 140);
        assassin.CurrentStep = 0;

        var immobileDummy = PactkeeperTestFixture.CreateUnit(2, 99, new Vector3Int(2, 0, 0), speed: -1);
        immobileDummy.CurrentStep = SpeedConfig.InfiniteStep;

        var unitsWithImmobile = new List<UnitData> { assassin, immobileDummy };
        var readyIds = new List<int> { 1 };

        Assert.IsTrue(ServerTimelineManager.IsImmobileNonGhostUnit(immobileDummy),
            "Straw Dummy with speed=-1 and InfiniteStep must be classified as immobile.");
        Assert.IsFalse(ServerTimelineManager.IsImmobileNonGhostUnit(assassin),
            "Active player hero must not be classified as immobile.");
        Assert.IsTrue(ServerTimelineManager.AreAllActiveUnitsReady(unitsWithImmobile, readyIds),
            "When Assassin is ready at 0 steps and the only other unit is an immobile Dummy, AreAllActiveUnitsReady must return true.");
        Assert.IsTrue(ServerTimelineManager.ShouldPauseTimeline(unitsWithImmobile, readyIds, newUnitsReady: false),
            "Pressing Wait with Assassin still at 0 steps against an immobile Dummy must pause on the next Instant instead of fast-forwarding to Instant 151!");

        // Contrast: when fighting a moving Dummy (C0_S2, speed=110, CurrentStep=4), AreAllActiveUnitsReady is false
        // so time flows normally when Assassin has step debt, or pauses only while Assassin is in ReadyUnitIds.
        var movingDummy = PactkeeperTestFixture.CreateUnit(3, 99, new Vector3Int(1, 0, 0), speed: 110);
        movingDummy.CurrentStep = 4;
        var unitsWithMoving = new List<UnitData> { assassin, movingDummy };
        Assert.IsFalse(ServerTimelineManager.AreAllActiveUnitsReady(unitsWithMoving, readyIds),
            "A moving Dummy (speed=110, step=4) is an active timeline participant and is not ready yet.");

        var emptyReady = new List<int>();
        assassin.CurrentStep = 2;
        Assert.IsFalse(ServerTimelineManager.ShouldPauseTimeline(unitsWithImmobile, emptyReady, newUnitsReady: false),
            "When Assassin has Step Debt (step=2) and ReadyUnitIds is empty, timeline must flow until Assassin reaches 0.");
    }

    [Test]
    public void FN12_StoryEncounterConfig_Chapter4BossSlayerMetadataValid()
    {
        var reg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        reg.Init();

        var c4s1 = reg.Get(4, 1);
        Assert.IsNotNull(c4s1);
        var boss = c4s1.aiUnits.FirstOrDefault(u => u.isBoss);
        Assert.IsNotNull(boss, "C4_S1 must mark a Boss/VIP AI unit.");
        Assert.AreEqual(7, boss.uId, "Chapter 4 Boss must be Slayer (uId = 7).");
        Assert.AreEqual(5007, boss.passiveSkillId, "Slayer Boss must carry The Berserker passive (5007).");
        Assert.GreaterOrEqual(c4s1.challengeRules.maxAllyDeathsAllowed, 0, "C4_S1 should enforce an ally death challenge limit.");
    }

    [Test]
    public void FN12_StoryEncounterConfig_ChallengeRulesAndLoadoutConversionValid()
    {
        var reg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        reg.Init();

        var c1s3 = reg.Get(1, 3);
        var c3s2 = reg.Get(3, 2);
        Assert.AreEqual(1, c1s3.challengeRules.maxAllyDeathsAllowed, "C1_S3 challenge rule expects maxAllyDeathsAllowed = 1.");
        Assert.AreEqual(1, c3s2.challengeRules.maxAllyDeathsAllowed, "C3_S2 challenge rule expects maxAllyDeathsAllowed = 1.");

        var aiLoadout = c1s3.ToAITeamLoadout();
        Assert.AreEqual(1, aiLoadout.TeamId);
        Assert.AreEqual("AI", aiLoadout.PlayerId);
        Assert.AreEqual(c1s3.aiUnits.Count, aiLoadout.Units.Count);

        var entry = new StoryUnitEntry { uId = 1, maxHP = 2, currentHP = 0, maxSkillPoint = 2, currentSkillPoint = 5, speed = 150 };
        var unitLoadout = entry.ToUnitLoadout();
        Assert.AreEqual(2, unitLoadout.CurrentHP, "currentHP <= 0 must default to maxHP.");
        Assert.AreEqual(2, unitLoadout.CurrentSkillPoint, "currentSkillPoint must clamp to maxSkillPoint.");
    }

    [Test]
    public void FN12_StoryEncounterMaps_AllReferencedMapIdsExistInMapRegistry()
    {
        var encReg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        var mapReg = PactkeeperTestFixture.LoadAsset<MapRegistry>(PactkeeperTestFixture.MapRegistryPath);
        encReg.Init();
        mapReg.Init();

        var stages = new (int ch, int sc)[]
        {
            (0, 1), (0, 2), (0, 3),
            (1, 1), (1, 2), (1, 3),
            (2, 1), (2, 2),
            (3, 1), (3, 2),
            (4, 1)
        };

        foreach (var (ch, sc) in stages)
        {
            var cfg = encReg.Get(ch, sc);
            var mapAsset = mapReg.Get(cfg.mapId);
            Assert.IsNotNull(mapAsset, $"Story stage C{ch}_S{sc} references mapId '{cfg.mapId}' missing from MapRegistry.");
        }
    }

    [Test]
    public void FN12_StoryMaps_AllElevenHaveDistinctObstaclesWalkableSpawnsAndConnectedPaths()
    {
        var encReg = PactkeeperTestFixture.LoadAsset<StoryEncounterRegistry>(PactkeeperTestFixture.StoryEncounterRegistryPath);
        var mapReg = PactkeeperTestFixture.LoadAsset<MapRegistry>(PactkeeperTestFixture.MapRegistryPath);
        encReg.Init();
        mapReg.Init();

        var stages = new (int ch, int sc)[]
        {
            (0, 1), (0, 2), (0, 3),
            (1, 1), (1, 2), (1, 3),
            (2, 1), (2, 2),
            (3, 1), (3, 2),
            (4, 1)
        };

        foreach (var (ch, sc) in stages)
        {
            var cfg = encReg.Get(ch, sc);
            var mapAsset = mapReg.Get(cfg.mapId);
            Assert.IsNotNull(mapAsset);
            Assert.IsNotNull(mapAsset.tilemapPrefab, $"C{ch}_S{sc} missing tilemapPrefab.");
            Assert.AreNotEqual("DefaultMap", mapAsset.tilemapPrefab.name, $"C{ch}_S{sc} should use its dedicated non-chessboard Story Map prefab.");

            int blocked = mapAsset.walkable.Count(w => !w);
            Assert.Greater(blocked, 0, $"C{ch}_S{sc} should have non-walkable obstacle cells.");

            var grid = new GridMap();
            grid.Init(mapAsset);

            Assert.IsNotNull(mapAsset.teamSpawns);
            Assert.GreaterOrEqual(mapAsset.teamSpawns.Length, 2, $"C{ch}_S{sc} map must define spawns for Team 0 and Team 1.");
            Assert.GreaterOrEqual(mapAsset.teamSpawns[0].positions.Length, cfg.playerUnits.Count, $"C{ch}_S{sc} map Team 0 spawn count must fit all {cfg.playerUnits.Count} player units.");
            Assert.GreaterOrEqual(mapAsset.teamSpawns[1].positions.Length, cfg.aiUnits.Count, $"C{ch}_S{sc} map Team 1 spawn count must fit all {cfg.aiUnits.Count} AI units.");

            var allSpawns = new List<Vector2Int>();
            if (mapAsset.teamSpawns != null)
            {
                foreach (var ts in mapAsset.teamSpawns)
                {
                    if (ts?.positions == null) continue;
                    foreach (var pos in ts.positions)
                    {
                        Assert.IsTrue(grid.IsWalkable(pos.x, pos.y), $"C{ch}_S{sc} spawn {pos} must be walkable!");
                        allSpawns.Add(pos);
                    }
                }
            }

            Assert.GreaterOrEqual(allSpawns.Count, 2, $"C{ch}_S{sc} must define spawns for both teams.");
            var visited = new HashSet<Vector2Int> { allSpawns[0] };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(allSpawns[0]);
            var dirs = new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                foreach (var d in dirs)
                {
                    var nb = cur + d;
                    if (!visited.Contains(nb) && grid.IsWalkable(nb.x, nb.y))
                    {
                        visited.Add(nb);
                        queue.Enqueue(nb);
                    }
                }
            }

            foreach (var sp in allSpawns)
                Assert.IsTrue(visited.Contains(sp), $"C{ch}_S{sc} spawn {sp} must be reachable from {allSpawns[0]}!");
        }
    }
}
