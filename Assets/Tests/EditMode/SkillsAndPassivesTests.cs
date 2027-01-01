using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// FN-08 (Move/Attack/Heal Active Effects), FN-09 (6 Class Skills CS3001..CS3006),
/// FN-10 (All 7 Unique Passives P5001..P5007: Assassin, Paladin, Viking, Archer, Doc, Druid, Slayer).
/// </summary>
public class SkillsAndPassivesTests
{
    private GameObject _sessionGo;
    private GridMapAsset _mapAsset;

    [TearDown]
    public void TearDown()
    {
        if (_sessionGo != null) Object.DestroyImmediate(_sessionGo);
        if (_mapAsset != null) Object.DestroyImmediate(_mapAsset);
    }

    // -------------------------------------------------------
    // FN-08: Basic Active Effects (Move, Attack, Heal)
    // -------------------------------------------------------

    [Test]
    public void FN08_MoveEffect_ValidEmptyWalkableCell_UpdatesUnitPosition()
    {
        var u = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { u }, new List<int> { 1 }, new List<int>());
        var move = session.effectRegistry.Get(10001) as MoveEffectServer;

        var res = move.Apply(session, u.Id, u.CurrentCell, new Vector3Int(1, 2, 0));
        Assert.AreNotEqual(-1, res.EffectId);
        Assert.AreEqual(new Vector3Int(1, 2, 0), u.CurrentCell);
    }

    [Test]
    public void FN08_MoveEffect_OccupiedOrUnwalkableCell_FizzlesWithoutMoving()
    {
        var u1 = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var u2 = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0));
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { u1, u2 }, new List<int> { 1 }, new List<int> { 2 });
        session.Map.SetWalkable(-1, 0, false);
        var move = session.effectRegistry.Get(10001) as MoveEffectServer;

        var resOccupied = move.Apply(session, u1.Id, u1.CurrentCell, new Vector3Int(1, 0, 0));
        Assert.AreEqual(-1, resOccupied.EffectId);
        Assert.AreEqual(Vector3Int.zero, u1.CurrentCell);

        var resBlocked = move.Apply(session, u1.Id, u1.CurrentCell, new Vector3Int(-1, 0, 0));
        Assert.AreEqual(-1, resBlocked.EffectId);
        Assert.AreEqual(Vector3Int.zero, u1.CurrentCell);
    }

    [Test]
    public void FN08_NormalAttackEffect_DealsDamageToEnemyAtTargetCell()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, enemy }, new List<int> { 1 }, new List<int> { 2 });
        var atk = session.effectRegistry.Get(10002) as NormalAttackEffectServer;

        var res = atk.Apply(session, attacker.Id, attacker.CurrentCell, enemy.CurrentCell);
        Assert.AreNotEqual(-1, res.EffectId);
        Assert.AreEqual(3, enemy.CurrentHP);
    }

    [Test]
    public void FN08_NormalAttackEffect_EmptyCell_ResolvesCleanlyWithNoCrash()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker }, new List<int> { 1 }, new List<int>());
        var atk = session.effectRegistry.Get(10002) as NormalAttackEffectServer;

        var res = atk.Apply(session, attacker.Id, attacker.CurrentCell, new Vector3Int(1, 0, 0));
        Assert.AreNotEqual(-1, res.EffectId);
    }

    [Test]
    public void FN08_QueuedAttack_SnapshotSendsLiveTargetCell_ThroughTheNetwork()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, enemy }, new List<int> { 1 }, new List<int> { 2 });
        session.QueuedAttacks.Add((attacker.Id, attacker.CurrentCell, enemy.CurrentCell, 10002, 2001));

        AttackOrder[] Sent()
        {
            using var writer = new Unity.Netcode.FastBufferWriter(1024, Unity.Collections.Allocator.Temp, 65536);
            writer.WriteNetworkSerializable(session.FullSnapshot().Timeline);
            using var reader = new Unity.Netcode.FastBufferReader(writer, Unity.Collections.Allocator.Temp);
            reader.ReadNetworkSerializable(out TimelineData received);
            return received.attackOrders;
        }

        AttackOrder order = Sent()[0];
        Assert.AreEqual((attacker.Id, 2001, new Vector3Int(1, 0, 0)), (order.UnitId, order.SkillId, order.Cells[0]));

        attacker.CurrentCell = new Vector3Int(0, 1, 0); // pushed one tile: the aim moves along
        Assert.AreEqual(new Vector3Int(1, 1, 0), Sent()[0].Cells[0]);
        Assert.AreEqual(4, enemy.CurrentHP, "Looking ahead must not hurt anyone.");

        session.Kill(attacker.Id);
        Assert.AreEqual(0, Sent().Length, "A fallen attacker's order is gone.");
    }

    [Test]
    public void FN08_MatchEvents_KeepTheWholeMatch_AndStaySmall()
    {
        var attacker = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 1);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { attacker, enemy }, new List<int> { 1 }, new List<int> { 2 });
        List<UnitData> before = session.GetAllCopyUnits();
        var result = (session.effectRegistry.Get(10002) as NormalAttackEffectServer).Apply(session, attacker.Id, attacker.CurrentCell, enemy.CurrentCell);
        MatchEvent landed = MatchEvent.Of(result, 2001, true, 3, before, session.GetAllCopyUnits(), id => id - 1);

        int Bytes(MatchEvent[] sent, out MatchEvent[] got)
        {
            using var writer = new Unity.Netcode.FastBufferWriter(1024, Unity.Collections.Allocator.Temp, 1 << 20);
            writer.WriteNetworkSerializable(new TimelineData { events = sent });
            using var reader = new Unity.Netcode.FastBufferReader(writer, Unity.Collections.Allocator.Temp);
            reader.ReadNetworkSerializable(out TimelineData received);
            got = received.events;
            return writer.Length;
        }

        session.AddEvent(MatchEventType.InstantPaused);
        session.Events.Add(landed);
        Bytes(session.FullSnapshot().Timeline.events, out MatchEvent[] back);
        Assert.AreEqual(MatchEventType.InstantPaused, back[0].Type);
        MatchEvent.Hit hit = back[1].Hits[0];
        Assert.AreEqual((2, 2, (sbyte)1, (short)-1, true), (hit.UnitId, hit.UId, hit.Team, hit.Change, hit.Died), "The fallen unit must still be known.");

        // A very long match: 100 paused instants, each with 2 orders that hit someone and 2 waits
        var all = new List<MatchEvent>();
        for (int i = 0; i < 100; i++)
            for (int team = 0; team < 2; team++)
            {
                if (team == 0) all.Add(new MatchEvent { Type = MatchEventType.InstantPaused, Team = -1, Instant = (short)i });
                all.Add(new MatchEvent { Type = MatchEventType.Ordered, Instant = (short)i, UnitId = 1, UId = 1, SkillId = 2001 });
                all.Add(landed);
                all.Add(new MatchEvent { Type = MatchEventType.Waited, Instant = (short)i });
            }
        int bytes = Bytes(all.ToArray(), out back);
        Debug.Log($"[MatchEvents] {all.Count} events = {bytes} bytes");
        Assert.AreEqual(all.Count, back.Length);
        Assert.Less(bytes, 16000);
    }

    [Test]
    public void FN08_NormalHealEffect_HealsWoundedAllyAndRejectsEnemy()
    {
        var doc = PactkeeperTestFixture.CreateUnit(1, 5, new Vector3Int(0, 0, 0));
        var ally = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        ally.CurrentHP = 2;
        var enemy = PactkeeperTestFixture.CreateUnit(3, 1, new Vector3Int(-1, 0, 0), hp: 4);
        enemy.CurrentHP = 1;
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { doc, ally, enemy }, new List<int> { 1, 2 }, new List<int> { 3 });
        var heal = session.effectRegistry.Get(10003) as NormalHealEffectServer;

        var resAlly = heal.Apply(session, doc.Id, doc.CurrentCell, ally.CurrentCell);
        Assert.AreNotEqual(-1, resAlly.EffectId);
        Assert.AreEqual(3, ally.CurrentHP);

        var resEnemy = heal.Apply(session, doc.Id, doc.CurrentCell, enemy.CurrentCell);
        Assert.AreEqual(1, enemy.CurrentHP, "Healing an enemy target must NOT change enemy HP.");
        Assert.AreEqual(1, resEnemy.Partial.Units.Count, "Enemy heal rejection returns caster-only partial snapshot.");
    }

    [Test]
    public void FN08_NormalHealEffect_TimingIsHalfInstant()
    {
        var serverReg = PactkeeperTestFixture.LoadAsset<ServerEffectRegistry>(PactkeeperTestFixture.ServerEffectRegistryPath);
        serverReg.Init();
        var heal = serverReg.Get(10003) as NormalHealEffectServer;
        Assert.AreEqual(InstantType.HalfInstant, heal.InstantType);
    }

    // -------------------------------------------------------
    // FN-09: All 6 Class Skills (CS3001 .. CS3006)
    // -------------------------------------------------------

    [Test]
    public void FN09_LimitBreak_CS3001_ResetsAssassinMovementUsageCounterToZero()
    {
        var assassin = PactkeeperTestFixture.CreateUnit(1, 1, Vector3Int.zero, moveSkillId: 1001, classSkillId: 3001);
        assassin.SkillUsages[0].UsageThisInstant = 1;
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { assassin }, new List<int> { 1 }, new List<int>());
        var limitBreak = session.effectRegistry.Get(10006) as ClassSkillAssasinEffectServer;

        var res = limitBreak.Apply(session, assassin.Id, assassin.CurrentCell, assassin.CurrentCell);
        Assert.AreNotEqual(-1, res.EffectId);
        Assert.AreEqual(0, assassin.SkillUsages[0].UsageThisInstant);
        Assert.AreEqual(InstantType.Instant, limitBreak.InstantType);
    }

    [Test]
    public void FN09_Guard_CS3002_SwapsPositionsWithAlly()
    {
        var tank = PactkeeperTestFixture.CreateUnit(1, 2, new Vector3Int(0, 0, 0), moveSkillId: 1002, classSkillId: 3002);
        var ally = PactkeeperTestFixture.CreateUnit(2, 3, new Vector3Int(1, 0, 0));
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { tank, ally }, new List<int> { 1, 2 }, new List<int>());
        var guard = session.effectRegistry.Get(10005) as GuardEffectServer;

        var res = guard.Apply(session, tank.Id, tank.CurrentCell, ally.CurrentCell);
        Assert.AreNotEqual(-1, res.EffectId);
        Assert.AreEqual(new Vector3Int(1, 0, 0), tank.CurrentCell);
        Assert.AreEqual(new Vector3Int(0, 0, 0), ally.CurrentCell);
    }

    [Test]
    public void FN09_Guard_CS3002_RejectsEnemyTarget()
    {
        var tank = PactkeeperTestFixture.CreateUnit(1, 2, new Vector3Int(0, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(2, 1, new Vector3Int(1, 0, 0));
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { tank, enemy }, new List<int> { 1 }, new List<int> { 2 });
        var guard = session.effectRegistry.Get(10005) as GuardEffectServer;

        var res = guard.Apply(session, tank.Id, tank.CurrentCell, enemy.CurrentCell);
        Assert.AreEqual(-1, res.EffectId);
        Assert.AreEqual(Vector3Int.zero, tank.CurrentCell);
    }

    [Test]
    public void FN09_Push_CS3003_ShovesAdjacentTargetExactlyOneTileAway()
    {
        var warrior = PactkeeperTestFixture.CreateUnit(1, 3, new Vector3Int(0, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0));
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { warrior, enemy }, new List<int> { 1 }, new List<int> { 2 });
        var push = session.effectRegistry.Get(10007) as PushEffectServer;

        var res = push.Apply(session, warrior.Id, warrior.CurrentCell, enemy.CurrentCell);
        Assert.AreNotEqual(-1, res.EffectId);
        Assert.AreEqual(new Vector3Int(2, 0, 0), enemy.CurrentCell);
    }

    [Test]
    public void FN09_Push_CS3003_WhenDestinationBlocked_ResolvesWithoutMovingTarget()
    {
        var warrior = PactkeeperTestFixture.CreateUnit(1, 3, new Vector3Int(0, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0));
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { warrior, enemy }, new List<int> { 1 }, new List<int> { 2 });
        session.Map.SetWalkable(2, 0, false);
        var push = session.effectRegistry.Get(10007) as PushEffectServer;

        var res = push.Apply(session, warrior.Id, warrior.CurrentCell, enemy.CurrentCell);
        Assert.AreNotEqual(-1, res.EffectId);
        Assert.AreEqual(new Vector3Int(1, 0, 0), enemy.CurrentCell);
    }

    [Test]
    public void FN09_FocusedAim_CS3004_Applies10InstantDualAxisBuffToArcher()
    {
        var archer = PactkeeperTestFixture.CreateUnit(1, 4, Vector3Int.zero, moveSkillId: 1004, weaponSkillId: 2004, classSkillId: 3004);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { archer }, new List<int> { 1 }, new List<int>());
        var focusedAim = session.effectRegistry.Get(10009) as ApplyBuffEffectServer;

        var res = focusedAim.Apply(session, archer.Id, archer.CurrentCell, archer.CurrentCell);
        Assert.AreNotEqual(-1, res.EffectId);
        var active = session.GetUnitActiveEffects(archer.Id).Find(e => e.effect.effectId == 20001);
        Assert.IsNotNull(active);
        Assert.AreEqual(10, active.remainingInstants);
    }

    [Test]
    public void FN09_Triage_CS3005_TransfersAllyStepCooldownOntoDocAndWakesAlly()
    {
        var doc = PactkeeperTestFixture.CreateUnit(1, 5, new Vector3Int(0, 0, 0), moveSkillId: 1005, weaponSkillId: 2005, classSkillId: 3005);
        var ally = PactkeeperTestFixture.CreateUnit(2, 3, new Vector3Int(1, 0, 0));
        ally.CurrentStep = 6;
        doc.CurrentStep = 0;
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { doc, ally }, new List<int> { 1, 2 }, new List<int>());
        var triage = session.effectRegistry.Get(10014) as TriageEffectServer;

        var res = triage.Apply(session, doc.Id, doc.CurrentCell, ally.CurrentCell);
        Assert.AreNotEqual(-1, res.EffectId);
        Assert.AreEqual(0, ally.CurrentStep, "Triage! must wake the ally immediately (CurrentStep = 0).");
        Assert.GreaterOrEqual(doc.CurrentStep, 6, "Doc must absorb the ally's cooldown steps.");
        Assert.AreEqual(InstantType.HalfInstant, triage.InstantType);
    }

    [Test]
    public void FN09_Triage_CS3005_RejectsEnemyTarget()
    {
        var doc = PactkeeperTestFixture.CreateUnit(1, 5, new Vector3Int(0, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(2, 1, new Vector3Int(1, 0, 0));
        enemy.CurrentStep = 5;
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { doc, enemy }, new List<int> { 1 }, new List<int> { 2 });
        var triage = session.effectRegistry.Get(10014) as TriageEffectServer;

        var res = triage.Apply(session, doc.Id, doc.CurrentCell, enemy.CurrentCell);
        Assert.AreEqual(5, enemy.CurrentStep, "Triage on an enemy must NOT reduce enemy steps.");
        Assert.IsFalse(session.ReadyUnitIds.Contains(enemy.Id), "Enemy must NOT be added to ReadyUnitIds.");
        Assert.AreEqual(1, res.Partial.Units.Count, "Enemy triage rejection returns caster-only partial snapshot.");
    }

    [Test]
    public void FN09_Pull_CS3006_DragsDistantTargetAdjacentToDruid_AndIsInstant()
    {
        var druid = PactkeeperTestFixture.CreateUnit(1, 6, new Vector3Int(0, 0, 0), moveSkillId: 1006, weaponSkillId: 2006, classSkillId: 3006);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 4, new Vector3Int(3, 0, 0));
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { druid, enemy }, new List<int> { 1 }, new List<int> { 2 });
        var pull = session.effectRegistry.Get(10008) as PullEffectServer;

        var res = pull.Apply(session, druid.Id, druid.CurrentCell, enemy.CurrentCell);
        Assert.AreNotEqual(-1, res.EffectId);
        Assert.AreEqual(InstantType.Instant, pull.InstantType);
        Assert.AreEqual(new Vector3Int(1, 0, 0), enemy.CurrentCell);
    }

    // -------------------------------------------------------
    // FN-10: All 7 Unique Passives (P5001 .. P5007)
    // -------------------------------------------------------

    [Test]
    public void FN10_AssassinPassive_Ambush_TriggersX2CritWhenAttackingRowBelow()
    {
        var assassin = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 1, 0), weaponSkillId: 2001, passiveSkillId: 5001);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(0, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { assassin, enemy }, new List<int> { 1 }, new List<int> { 2 });
        session.ApplyUniquePassive(assassin);

        PassiveHooks.Command(session, assassin, new CommandContext
        {
            Skill = session.skillLibrary.Get(2001),
            Slot = SkillSlot.Weapon,
            IsAttack = true,
            SourceCell = assassin.CurrentCell,
            TargetCell = enemy.CurrentCell
        });
        PactkeeperTestFixture.DrainPendingTriggers(session);

        var ctx = DamagePipeline.Compute(session, assassin, enemy, baseValue: 1);
        Assert.AreEqual(2, ctx.Final);
    }

    [Test]
    public void FN10_AssassinPassive_Ambush_DoesNotTriggerOnHorizontalStrike()
    {
        var assassin = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0), weaponSkillId: 2001, passiveSkillId: 5001);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { assassin, enemy }, new List<int> { 1 }, new List<int> { 2 });
        session.ApplyUniquePassive(assassin);

        PassiveHooks.Command(session, assassin, new CommandContext
        {
            Skill = session.skillLibrary.Get(2001),
            Slot = SkillSlot.Weapon,
            IsAttack = true,
            SourceCell = assassin.CurrentCell,
            TargetCell = enemy.CurrentCell
        });
        PactkeeperTestFixture.DrainPendingTriggers(session);

        var ctx = DamagePipeline.Compute(session, assassin, enemy, baseValue: 1);
        Assert.AreEqual(1, ctx.Final);
    }

    [Test]
    public void FN10_TankerPassive_TheGuardian_GrantsIronBodyAtInstantEndAfterCommand()
    {
        var tank = PactkeeperTestFixture.CreateUnit(1, 2, Vector3Int.zero, moveSkillId: 1002, weaponSkillId: 2002, passiveSkillId: 5002);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { tank }, new List<int> { 1 }, new List<int>());
        session.ApplyUniquePassive(tank);

        PassiveHooks.Command(session, tank, new CommandContext
        {
            Skill = session.skillLibrary.Get(1002),
            Slot = SkillSlot.Movement,
            IsAttack = false,
            SourceCell = Vector3Int.zero,
            TargetCell = new Vector3Int(1, 0, 0)
        });
        PassiveHooks.InstantEnd(session);
        PactkeeperTestFixture.DrainPendingTriggers(session);

        Assert.IsNotNull(session.GetUnitActiveEffects(tank.Id).Find(e => e.effect.effectId == 20008), "Tank must gain Iron Body (20008).");
    }

    [Test]
    public void FN10_WarriorPassive_Assault_ThreeMovesConvertMomentumIntoChargingStrikeX2()
    {
        var warrior = PactkeeperTestFixture.CreateUnit(1, 3, Vector3Int.zero, moveSkillId: 1003, weaponSkillId: 2003, passiveSkillId: 5003);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 5);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { warrior, enemy }, new List<int> { 1 }, new List<int> { 2 });
        session.ApplyUniquePassive(warrior);

        var moveCmd = new CommandContext { Skill = session.skillLibrary.Get(1003), Slot = SkillSlot.Movement, IsAttack = false };
        for (int i = 0; i < 3; i++)
        {
            PassiveHooks.Command(session, warrior, moveCmd);
            PactkeeperTestFixture.DrainPendingTriggers(session);
        }

        var cs = session.GetUnitActiveEffects(warrior.Id).Find(e => e.effect.effectId == 20022);
        Assert.IsNotNull(cs, "3 Momentum stacks must convert into Charging Strike (20022).");
        var ctx = DamagePipeline.Compute(session, warrior, enemy, baseValue: 1);
        Assert.AreEqual(2, ctx.Final);
    }

    [Test]
    public void FN10_WarriorPassive_Assault_TwoMovesOnly_DoesNotYetGrantChargingStrike()
    {
        var warrior = PactkeeperTestFixture.CreateUnit(1, 3, Vector3Int.zero, moveSkillId: 1003, weaponSkillId: 2003, passiveSkillId: 5003);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { warrior }, new List<int> { 1 }, new List<int>());
        session.ApplyUniquePassive(warrior);

        var moveCmd = new CommandContext { Skill = session.skillLibrary.Get(1003), Slot = SkillSlot.Movement, IsAttack = false };
        PassiveHooks.Command(session, warrior, moveCmd);
        PactkeeperTestFixture.DrainPendingTriggers(session);
        PassiveHooks.Command(session, warrior, moveCmd);
        PactkeeperTestFixture.DrainPendingTriggers(session);

        var momentum = session.GetUnitActiveEffects(warrior.Id).Find(e => e.effect.effectId == 20010);
        Assert.IsNotNull(momentum);
        Assert.AreEqual(2, momentum.stacks);
        Assert.IsNull(session.GetUnitActiveEffects(warrior.Id).Find(e => e.effect.effectId == 20022));
    }

    [Test]
    public void FN10_ArcherPassive_SteadyAim_EveryTwoAttacksGrantsPiercingShotX2()
    {
        var archer = PactkeeperTestFixture.CreateUnit(1, 4, Vector3Int.zero, weaponSkillId: 2004, passiveSkillId: 5004);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(2, 0, 0), hp: 5);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { archer, enemy }, new List<int> { 1 }, new List<int> { 2 });
        session.ApplyUniquePassive(archer);
        var atk = session.effectRegistry.Get(10004) as DamageEffectServerBase;

        PassiveHooks.AttackResolved(session, archer, atk);
        PactkeeperTestFixture.DrainPendingTriggers(session);
        Assert.IsNull(session.GetUnitActiveEffects(archer.Id).Find(e => e.effect.effectId == 20015));

        PassiveHooks.AttackResolved(session, archer, atk);
        PactkeeperTestFixture.DrainPendingTriggers(session);
        Assert.IsNotNull(session.GetUnitActiveEffects(archer.Id).Find(e => e.effect.effectId == 20015), "2nd attack must grant Piercing Shot (20015).");
        Assert.AreEqual(2, DamagePipeline.Compute(session, archer, enemy, baseValue: 1).Final);
    }

    [Test]
    public void FN10_PhysicianPassive_ThePhysician_RefundsOneSPOnWoundedHeal_ZeroOnFullHP()
    {
        var doc = PactkeeperTestFixture.CreateUnit(1, 5, Vector3Int.zero, sp: 3, weaponSkillId: 2005, passiveSkillId: 5005);
        doc.CurrentSkillPoint = 1;
        var ally = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        ally.CurrentHP = 3;
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { doc, ally }, new List<int> { 1, 2 }, new List<int>());
        session.ApplyUniquePassive(doc);

        var heal1 = HealPipeline.Compute(doc, ally, baseValue: 1);
        HealPipeline.Apply(session, ref heal1);
        // PhysicianPassive primes on OnHealDone and refunds +1 SP on Post Command hook (after SP cost is paid)
        PassiveHooks.Command(session, doc, new CommandContext
        {
            Skill = session.skillLibrary.Get(2005),
            Slot = SkillSlot.Weapon,
            IsAttack = false,
            SourceCell = doc.CurrentCell,
            TargetCell = ally.CurrentCell
        });
        PactkeeperTestFixture.DrainPendingTriggers(session);
        Assert.AreEqual(2, doc.CurrentSkillPoint, "Healing missing HP must refund +1 SP on Post command.");

        // Second heal at full HP grants 0 SP
        var heal2 = HealPipeline.Compute(doc, ally, baseValue: 1);
        HealPipeline.Apply(session, ref heal2);
        PassiveHooks.Command(session, doc, new CommandContext
        {
            Skill = session.skillLibrary.Get(2005),
            Slot = SkillSlot.Weapon,
            IsAttack = false,
            SourceCell = doc.CurrentCell,
            TargetCell = ally.CurrentCell
        });
        PactkeeperTestFixture.DrainPendingTriggers(session);
        Assert.AreEqual(2, doc.CurrentSkillPoint, "Healing full-HP ally must grant 0 SP.");
    }

    [Test]
    public void FN10_DruidPassive_NaturesForce_ClassSkillGrantsCatastropheNaturelle()
    {
        var druid = PactkeeperTestFixture.CreateUnit(1, 6, Vector3Int.zero, moveSkillId: 1006, weaponSkillId: 2006, classSkillId: 3006, passiveSkillId: 5006);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { druid }, new List<int> { 1 }, new List<int>());
        session.ApplyUniquePassive(druid);

        PassiveHooks.Command(session, druid, new CommandContext
        {
            Skill = session.skillLibrary.Get(3006),
            Slot = SkillSlot.Class,
            IsAttack = false
        });
        PactkeeperTestFixture.DrainPendingTriggers(session);

        Assert.IsNotNull(session.GetUnitActiveEffects(druid.Id).Find(e => e.effect.effectId == 20017), "Pull! must awaken Catastrophe Naturelle! (20017).");
    }

    [Test]
    public void FN10_Catastrophe_LookingAheadShowsEveryCellButDoesNotSpendIt()
    {
        var druid = PactkeeperTestFixture.CreateUnit(1, 6, new Vector3Int(0, 0, 0), weaponSkillId: 2001);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { druid, enemy }, new List<int> { 1 }, new List<int> { 2 });
        druid.SkillPatterns = new[] { new CurrentPatterns { SkillId = 2001, TargetCells = new[] { new Vector3Int(1, 0, 1), new Vector3Int(0, 1, 1) } } };
        session.AddEffect(druid.Id, session.effectRegistry.Get(20017) as ServerPassiveEffectBase);
        ActiveEffectInstance status = session.GetUnitActiveEffects(druid.Id).Find(e => e.effect.effectId == 20017);
        var attack = session.effectRegistry.Get(System.Array.Find(session.skillLibrary.Get(2001).effectIds, id => session.effectRegistry.Get(id) is DamageEffectServerBase)) as DamageEffectServerBase;

        Assert.AreEqual(2, attack.CellsHit(session, druid, druid.CurrentCell, enemy.CurrentCell).Count);
        druid.WeaponSkillId = 3001; // the next attack that lands is not a weapon attack
        attack.Apply(session, druid.Id, druid.CurrentCell, new Vector3Int(0, 1, 0));
        Assert.Contains(status, session.GetUnitActiveEffects(druid.Id), "Only an attack that used the status may spend it.");
    }

    [Test]
    public void FN10_DruidPassive_NaturesForce_NonClassSlotCommand_DoesNotGrantCatastrophe()
    {
        var druid = PactkeeperTestFixture.CreateUnit(1, 6, Vector3Int.zero, moveSkillId: 1006, weaponSkillId: 2006, classSkillId: 3006, passiveSkillId: 5006);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { druid }, new List<int> { 1 }, new List<int>());
        session.ApplyUniquePassive(druid);

        PassiveHooks.Command(session, druid, new CommandContext
        {
            Skill = session.skillLibrary.Get(2006),
            Slot = SkillSlot.Weapon,
            IsAttack = true
        });
        PactkeeperTestFixture.DrainPendingTriggers(session);

        Assert.IsNull(session.GetUnitActiveEffects(druid.Id).Find(e => e.effect.effectId == 20017), "Weapon attack must NOT trigger Druid's Class-skill passive Catastrophe Naturelle!");
    }

    [Test]
    public void FN10_SlayerPassive_TheBerserker_TakingDamageGrantsHotBloodedAndAnger_TwoAngerGrantsFury()
    {
        var slayer = PactkeeperTestFixture.CreateUnit(1, 7, Vector3Int.zero, hp: 5, moveSkillId: 1003, weaponSkillId: 2003, classSkillId: 3003, passiveSkillId: 5007);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 1, new Vector3Int(1, 0, 0), hp: 4);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { slayer, enemy }, new List<int> { 1 }, new List<int> { 2 });
        session.ApplyUniquePassive(slayer);

        // Hit 1 -> Hot Blooded + 1 Anger
        var hit1 = DamagePipeline.Compute(session, enemy, slayer, 1);
        DamagePipeline.Apply(session, ref hit1);
        PactkeeperTestFixture.DrainPendingTriggers(session);

        Assert.IsNotNull(session.GetUnitActiveEffects(slayer.Id).Find(e => e.effect.effectId == 20019), "Must gain Hot Blooded (20019).");
        var anger = session.GetUnitActiveEffects(slayer.Id).Find(e => e.effect.effectId == 20020);
        Assert.IsNotNull(anger);
        Assert.AreEqual(1, anger.stacks);

        // Hit 2 -> 2 Anger converts into Fury (20021) x2 damage
        var hit2 = DamagePipeline.Compute(session, enemy, slayer, 1);
        DamagePipeline.Apply(session, ref hit2);
        PactkeeperTestFixture.DrainPendingTriggers(session);

        Assert.IsNotNull(session.GetUnitActiveEffects(slayer.Id).Find(e => e.effect.effectId == 20021), "2 Anger must convert into Fury (20021).");
        Assert.AreEqual(2, DamagePipeline.Compute(session, slayer, enemy, baseValue: 1).Final);
    }

    [Test]
    public void FN10_SlayerHotBlooded_LifestealOverhealPermanentlyRaisesMaxHP()
    {
        var slayer = PactkeeperTestFixture.CreateUnit(1, 7, Vector3Int.zero, hp: 3, weaponSkillId: 2003, passiveSkillId: 5007);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0), hp: 5);
        var session = PactkeeperTestFixture.CreateHeadlessServerSession(out _sessionGo, out _mapAsset, new List<UnitData> { slayer, enemy }, new List<int> { 1 }, new List<int> { 2 });
        session.AddEffect(slayer.Id, session.effectRegistry.Get(20019) as ServerPassiveEffectBase); // Hot Blooded

        // Slayer at full 3/3 HP deals 2 damage -> heals 2 -> overheals to 5/5 MaxHP!
        var ctx = DamagePipeline.Compute(session, slayer, enemy, baseValue: 2);
        DamagePipeline.Apply(session, ref ctx);
        PactkeeperTestFixture.DrainPendingTriggers(session);

        Assert.AreEqual(5, slayer.CurrentHP);
        Assert.GreaterOrEqual(slayer.MaxHP, 5);
    }
}
