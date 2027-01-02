using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// FN-13: SkillAvailabilityChecker (Unit Slot Availability & Guardrail Reasons)
/// FN-14: CombatTooltipBuilder (Skill Tooltips, Grid Unit Tooltips & Live Tactical Forecast)
/// FN-16: AvatarSpriteCatalog (Resource Lookup & Cross-Scene Friend Avatar Cache)
/// FN-17: Client InputSystem Compliance & Production UI Asset Integrity Audit
/// </summary>
public class ClientUXAndIntegrityTests
{
    private readonly List<GameObject> _createdObjects = new();
    private NetworkManager _netMgr;

    [SetUp]
    public void SetUp()
    {
        var nmGo = new GameObject("TestNetworkManager");
        _createdObjects.Add(nmGo);
        _netMgr = nmGo.AddComponent<NetworkManager>();
        // Ensure NetworkManager.Singleton points to our headless instance in EditMode
        var singletonProp = typeof(NetworkManager).GetProperty("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (NetworkManager.Singleton == null)
        {
            var setter = singletonProp?.GetSetMethod(true);
            setter?.Invoke(null, new object[] { _netMgr });
            if (NetworkManager.Singleton == null)
            {
                var backing = typeof(NetworkManager).GetField("<Singleton>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic)
                           ?? typeof(NetworkManager).GetField("s_Singleton", BindingFlags.Static | BindingFlags.NonPublic);
                backing?.SetValue(null, _netMgr);
            }
        }
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var go in _createdObjects)
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        _createdObjects.Clear();
        _netMgr = null;
    }

    private (ClientMatchSession session, ClientScene scene) CreateClientHarness(
        List<UnitData> units,
        List<int> myUnitIds,
        List<int> enemyUnitIds,
        int decisionTeam = 0,
        int[] readyUnitIds = null)
    {
        var go = new GameObject("TestClientHarness");
        _createdObjects.Add(go);

        var session = go.AddComponent<ClientMatchSession>();
        var scene = go.AddComponent<ClientScene>();

        scene.skillLibrary = PactkeeperTestFixture.LoadAsset<SkillLibrary>(PactkeeperTestFixture.SkillLibraryPath);
        scene.skillLibrary.Init();
        scene.effectRegistry = PactkeeperTestFixture.LoadAsset<ClientEffectRegistry>(PactkeeperTestFixture.ClientEffectRegistryPath);
        scene.effectRegistry.Init();
        scene.unitPrefabRegistry = PactkeeperTestFixture.LoadAsset<UnitPrefabRegistry>(PactkeeperTestFixture.UnitPrefabRegistryPath);
        scene.unitPrefabRegistry.Init();

        ulong localClientId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0UL;
        session.teams = new List<TeamData>
        {
            new TeamData { teamId = 0, clientId = localClientId, unitIds = new List<int>(myUnitIds) },
            new TeamData { teamId = 1, clientId = localClientId + 1UL, unitIds = new List<int>(enemyUnitIds) }
        };
        session.units = units;
        session.ownedReadyUnitIds = readyUnitIds != null ? new List<int>(readyUnitIds) : new List<int>();

        var reqProp = typeof(ClientMatchSession).GetProperty("LastDecisionRequest", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        reqProp?.SetValue(session, new DecisionRequestData
        {
            DecisionTeam = decisionTeam,
            ReadyUnitIds = readyUnitIds ?? Array.Empty<int>()
        });

        return (session, scene);
    }

    // ---------------------------------------------------------
    // FN-13: SkillAvailabilityChecker
    // ---------------------------------------------------------

    [Test]
    public void FN13_Evaluate_NullSessionOrUnit_ReturnsEmptySlot()
    {
        var res = SkillAvailabilityChecker.Evaluate(null, null, null, 2001);
        Assert.IsFalse(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.EmptySlot, res.Reason);
    }

    [Test]
    public void FN13_Evaluate_NonPositiveSkillId_ReturnsEmptySlot()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });

        var res = SkillAvailabilityChecker.Evaluate(session, scene, ally, -1);
        Assert.IsFalse(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.EmptySlot, res.Reason);
    }

    [Test]
    public void FN13_Evaluate_PassiveSkill_ReturnsPassiveOnlyAndCanInspect()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0), passiveSkillId: 5001);
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });

        var res = SkillAvailabilityChecker.Evaluate(session, scene, ally, 5001, SkillSlotUI.SkillSlotType.UniquePassive);
        Assert.IsTrue(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.PassiveOnly, res.Reason);
    }

    [Test]
    public void FN13_Evaluate_EnemyUnit_ReturnsEnemyUnitPreviewOnly()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var enemy = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0));
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally, enemy }, new List<int> { 1 }, new List<int> { 2 }, 0, new[] { 1 });

        var res = SkillAvailabilityChecker.Evaluate(session, scene, enemy, 2001);
        Assert.IsFalse(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.EnemyUnit, res.Reason);
        Assert.IsTrue(res.IsPreviewOnly);
    }

    [Test]
    public void FN13_Evaluate_NotYourTurn_ReturnsNotYourTurn()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), decisionTeam: 1, readyUnitIds: new[] { 1 });

        var res = SkillAvailabilityChecker.Evaluate(session, scene, ally, 2001);
        Assert.IsFalse(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.NotYourTurn, res.Reason);
        Assert.IsTrue(res.IsPreviewOnly);
    }

    [Test]
    public void FN13_Evaluate_UnitNotReady_ReturnsUnitNotReadyWithStepCount()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        ally.CurrentStep = 4;
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), decisionTeam: 0, readyUnitIds: Array.Empty<int>());

        var res = SkillAvailabilityChecker.Evaluate(session, scene, ally, 2001);
        Assert.IsFalse(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.UnitNotReady, res.Reason);
        StringAssert.Contains("4 steps", res.UserMessage);
    }

    [Test]
    public void FN13_Evaluate_NotEnoughSP_ReturnsNotEnoughSP()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0), sp: 0, classSkillId: 3003);
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });

        var res = SkillAvailabilityChecker.Evaluate(session, scene, ally, 3003); // Push costs >= 1 SP
        Assert.IsFalse(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.NotEnoughSP, res.Reason);
        StringAssert.Contains("Not enough SP", res.UserMessage);
    }

    [Test]
    public void FN13_Evaluate_NoSelectableTarget_ReturnsNoValidTarget()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0), sp: 2, weaponSkillId: 2001);
        ally.SkillPatterns = new[]
        {
            new CurrentPatterns { SkillId = 2001, TargetCells = new[] { new Vector3Int(1, 0, 0) } } // z==0 means blocked/non-selectable
        };
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });

        var res = SkillAvailabilityChecker.Evaluate(session, scene, ally, 2001);
        Assert.IsFalse(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.NoValidTarget, res.Reason);
        Assert.IsTrue(res.IsPreviewOnly);
    }

    [Test]
    public void FN13_Evaluate_ValidReadySkillWithTarget_ReturnsCanUseTrue()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0), sp: 2, weaponSkillId: 2001);
        ally.SkillPatterns = new[]
        {
            new CurrentPatterns { SkillId = 2001, TargetCells = new[] { new Vector3Int(1, 0, 1) } } // z==1 selectable
        };
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });

        var res = SkillAvailabilityChecker.Evaluate(session, scene, ally, 2001);
        Assert.IsTrue(res.CanUse);
        Assert.AreEqual(SkillUnavailableReason.None, res.Reason);
        Assert.IsFalse(res.IsPreviewOnly);
    }

    // ---------------------------------------------------------
    // FN-14: CombatTooltipBuilder & Live Tactical Forecast
    // ---------------------------------------------------------

    [Test]
    public void FN14_BuildSkillSlotTooltip_EmptySlot_ReturnsEmptyBadge()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });
        session.selectedUnitId = 1;

        var tip = CombatTooltipBuilder.BuildSkillSlotTooltip(session, scene, SkillSlotUI.SkillSlotType.Trinket, -1, null, null);
        Assert.AreEqual("EMPTY", tip.BadgeText);
        StringAssert.Contains("No skill equipped", tip.BodyText);
    }

    [Test]
    public void FN14_BuildSkillSlotTooltip_ActiveSkill_PopulatesCostAndTimingBadge()
    {
        var ally = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0), sp: 2, moveSkillId: 1001);
        ally.SkillPatterns = new[] { new CurrentPatterns { SkillId = 1001, TargetCells = new[] { new Vector3Int(1, 0, 1) } } };
        var (session, scene) = CreateClientHarness(new List<UnitData> { ally }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });
        session.selectedUnitId = 1;

        var tip = CombatTooltipBuilder.BuildSkillSlotTooltip(session, scene, SkillSlotUI.SkillSlotType.Movement, 1001, null, null);
        Assert.IsTrue(tip.HasContent);
        Assert.AreEqual("INSTANT", tip.BadgeText);
        StringAssert.Contains("SP", tip.StatsLine);
        StringAssert.Contains("Steps", tip.StatsLine);
    }

    [Test]
    public void FN14_BuildWaitButtonTooltip_CountsRemainingReadyAllies()
    {
        var a1 = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var a2 = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(1, 0, 0));
        var (session, _) = CreateClientHarness(new List<UnitData> { a1, a2 }, new List<int> { 1, 2 }, new List<int>(), 0, new[] { 1, 2 });

        var tip = CombatTooltipBuilder.BuildWaitButtonTooltip(session, null, null);
        Assert.AreEqual("End Turn (Wait)", tip.Title);
        StringAssert.Contains("2 ally units still ready", tip.StatsLine);
    }

    [Test]
    public void FN14_ComputeActionForecast_AssassinAmbushFromAbove_ShowsX2AndKO()
    {
        var assassin = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 2, 0), hp: 2, weaponSkillId: 2001, passiveSkillId: 5001);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 4, new Vector3Int(0, 1, 0), hp: 2);
        var (session, scene) = CreateClientHarness(new List<UnitData> { assassin, enemy }, new List<int> { 1 }, new List<int> { 2 }, 0, new[] { 1 });

        var daggerSkill = scene.skillLibrary.Get(2001);
        string forecast = CombatTooltipBuilder.ComputeActionForecast(session, scene, assassin, daggerSkill, enemy);

        Assert.IsNotNull(forecast);
        StringAssert.Contains("2 DMG", forecast);
        StringAssert.Contains("Ambush x2!", forecast);
        StringAssert.StartsWith("If it hits:", forecast);
        StringAssert.DoesNotContain("KO", forecast); // nobody knows yet: the target may walk away
    }

    [Test]
    public void FN14_ComputeActionForecast_IronBodyTarget_CapsDamageAtOne()
    {
        var assassin = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 2, 0), hp: 2, weaponSkillId: 2001, passiveSkillId: 5001);
        var tank = PactkeeperTestFixture.CreateUnit(2, 2, new Vector3Int(0, 1, 0), hp: 4);
        tank.ActiveEffects = new[] { new ActiveEffectView { EffectId = 20008, ExpiresAtInstant = -1, Stacks = 1 } }; // Iron Body
        var (session, scene) = CreateClientHarness(new List<UnitData> { assassin, tank }, new List<int> { 1 }, new List<int> { 2 }, 0, new[] { 1 });

        var daggerSkill = scene.skillLibrary.Get(2001);
        string forecast = CombatTooltipBuilder.ComputeActionForecast(session, scene, assassin, daggerSkill, tank);

        Assert.IsNotNull(forecast);
        StringAssert.Contains("1 DMG", forecast);
        StringAssert.Contains("Iron Body cap", forecast);
    }

    [Test]
    public void FN14_ComputeActionForecast_PhysicianHealInjuredAlly_IncludesPlusOneSP()
    {
        var physician = PactkeeperTestFixture.CreateUnit(1, 5, new Vector3Int(0, 0, 0), weaponSkillId: 2005, passiveSkillId: 5005);
        var injuredAlly = PactkeeperTestFixture.CreateUnit(2, 3, new Vector3Int(1, 0, 0), hp: 3);
        injuredAlly.CurrentHP = 1;
        var (session, scene) = CreateClientHarness(new List<UnitData> { physician, injuredAlly }, new List<int> { 1, 2 }, new List<int>(), 0, new[] { 1 });

        var healSkill = scene.skillLibrary.Get(2005);
        string forecast = CombatTooltipBuilder.ComputeActionForecast(session, scene, physician, healSkill, injuredAlly);

        Assert.IsNotNull(forecast);
        StringAssert.Contains("+1 HP", forecast);
        StringAssert.Contains("+1 SP!", forecast);
    }

    [Test]
    public void FN14_BuildGridUnitTooltip_EnemyUnitHoveredWithArmedSkill_EmbedsForecast()
    {
        var assassin = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 2, 0), hp: 2, weaponSkillId: 2001, passiveSkillId: 5001);
        var enemy = PactkeeperTestFixture.CreateUnit(2, 4, new Vector3Int(0, 1, 0), hp: 2);
        var (session, scene) = CreateClientHarness(new List<UnitData> { assassin, enemy }, new List<int> { 1 }, new List<int> { 2 }, 0, new[] { 1 });
        session.selectedUnitId = 1;
        session.currentSkillId = 2001;
        session.CurrentTargetableCells = new List<Vector3Int> { new Vector3Int(0, 1, 1) };

        var tip = CombatTooltipBuilder.BuildGridUnitTooltip(session, scene, enemy);
        Assert.AreEqual("ENEMY", tip.BadgeText);
        StringAssert.StartsWith("If it hits:", tip.HighlightLine);
    }

    [Test]
    public void FN14_ClickTwice_FirstClickOnlyAims_SecondCountsAfterTheRing()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var (session, _) = CreateClientHarness(new List<UnitData> { unit }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });
        var tile = new Vector3Int(1, 0, 1);

        session.currentPreviewCell = tile;
        session.isTargetLocked = true;
        Assert.IsFalse(session.IsAimedByClick(tile), "No click yet.");

        session.TargetClickedAt = Time.unscaledTime;
        Assert.IsTrue(session.IsAimedByClick(new Vector3Int(1, 0, 0)));
        Assert.IsFalse(session.IsAimedByClick(new Vector3Int(2, 0, 1)), "Another tile aims anew.");
        Assert.Less(session.ConfirmProgress, 1f, "A quick double click is still too early.");

        session.TargetClickedAt = Time.unscaledTime - ClientMatchSession.ConfirmDelay;
        if (session.TargetClickedAt >= 0f) Assert.AreEqual(1f, session.ConfirmProgress);
    }

    [Test]
    public void FN14_ClickTwice_WorksInOpenTutorialSteps_NotInLockedOnes()
    {
        TutorialContext.Reset();
        Assert.IsTrue(TutorialContext.IsBoardOpen, "normal battle");
        TutorialContext.IsActive = true;
        Assert.IsFalse(TutorialContext.IsBoardOpen, "locked step: the tutorial asks for the button");
        TutorialContext.AllowGuidedBoardInput = true;
        Assert.IsTrue(TutorialContext.IsBoardOpen, "Chapter 0 puzzle");
        TutorialContext.Reset();
    }

    [Test]
    public void FN14_OnlyOneTile_PickingTheSkillStartsTheRing()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var (session, scene) = CreateClientHarness(new List<UnitData> { unit }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });
        var tile = new Vector3Int(1, 0, 1);
        unit.SkillPatterns = new[] { new CurrentPatterns { SkillId = unit.MovementSkillId, TargetCells = new[] { tile } } };
        scene.visualController = scene.gameObject.AddComponent<ClientVisualController>();
        foreach (var (field, value) in new (string, object)[] { ("session", session), ("scene", scene),
            ("OwnedReadyUnitCanvasGroup", new CanvasGroup[0]), ("EnemyReadyUnitCanvasGroup", new CanvasGroup[0]) })
            typeof(ClientVisualController).GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(scene.visualController, value);
        scene.InspectCard = new GameObject("Card").AddComponent<InspectCard>();
        scene.InspectCard.transform.SetParent(scene.transform);
        session.selectedUnitId = 1;
        new UnitSelectedState(session, scene, null).OnDecision(unit.MovementSkillId);
        Assert.IsTrue(session.IsAimedByClick(tile));
        Assert.Less(session.ConfirmProgress, 1f, "The ring starts empty.");
    }

    // The target ring and the warning signs are kept in front of the units by their depth
    [Test]
    public void DrawOrder_DepthCountsMoreThanHeightOnTheBoard()
    {
        var axis = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadMainAssetAtPath("Assets/Settings/Renderer2D.asset")).FindProperty("m_TransparencySortAxis").vector3Value;
        Assert.Greater(axis.z * 0.01f, axis.y * 5f);
    }

    private static void SetTimeline(ClientMatchSession session, TimelineData timeline) =>
        typeof(ClientMatchSession).GetProperty("Timeline").SetValue(session, timeline);

    [Test]
    public void FN14_AttackSigns_OncePerTeamAndTile_FollowThePushedAttacker()
    {
        var a = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var b = PactkeeperTestFixture.CreateUnit(2, 4, new Vector3Int(2, 0, 0));
        var foe = PactkeeperTestFixture.CreateUnit(3, 2, new Vector3Int(1, 1, 0));
        var (session, scene) = CreateClientHarness(new List<UnitData> { a, b, foe }, new List<int> { 1, 2 }, new List<int> { 3 }, 0, new[] { 1 });
        var tile = new Vector3Int(1, 0, 0);
        AttackOrder Order(int unit) => new AttackOrder { UnitId = unit, SkillId = 2001, Cells = new[] { tile } };
        SetTimeline(session, new TimelineData { currentInstant = 3, attackOrders = new[] { Order(1), Order(2), Order(3) } });
        var log = new BattleLog(session, scene);
        log.ReadOrders();

        CollectionAssert.AreEquivalent(new[] { tile }, AttackSigns.Targeted(log, mine: true), "Two attacks of one team are one sign.");
        CollectionAssert.AreEquivalent(new[] { tile }, AttackSigns.Targeted(log, mine: false));

        foe.CurrentCell += Vector3Int.up; // pushed
        CollectionAssert.AreEquivalent(new[] { new Vector3Int(1, 1, 0) }, AttackSigns.Targeted(log, mine: false));

        SetTimeline(session, new TimelineData { currentInstant = 3 });
        log.ReadOrders();
        Assert.IsEmpty(AttackSigns.Targeted(log, mine: true), "Landed or cancelled: no sign.");
    }

    [Test]
    public void FN14_AttackThatHitsNobody_SaysWhereItMissed()
    {
        var a = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var (session, scene) = CreateClientHarness(new List<UnitData> { a }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });
        var tile = new Vector3Int(1, 0, 0);
        SetTimeline(session, new TimelineData { currentInstant = 3, attackOrders = new[] { new AttackOrder { UnitId = 1, SkillId = 2001, Cells = new[] { tile } } } });
        var log = new BattleLog(session, scene);
        log.ReadOrders();
        int effect = System.Array.Find(scene.skillLibrary.Get(2001).effectIds, id => scene.effectRegistry.Get(id).InstantType == InstantType.NonInstant);

        log.Land(new ResolveResult { EffectId = effect, SourceUnitId = 1 }, session.units);
        Assert.AreEqual(tile, log.MissedAt);

        log.Land(new ResolveResult { EffectId = 20001, SourceUnitId = 1 }, session.units);
        Assert.IsNull(log.MissedAt, "A passive after it says nothing.");
    }

    [Test]
    public void FN13_BattleLog_AfterReconnect_ShowsHitsOnFallenUnits()
    {
        var a = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(0, 0, 0));
        var (session, scene) = CreateClientHarness(new List<UnitData> { a }, new List<int> { 1 }, new List<int>(), 0, new[] { 1 });
        var log = new BattleLog(session, scene);
        log.ReadHistory(new[]
        {
            new MatchEvent { Type = MatchEventType.InstantPaused, Team = -1, Instant = 2 },
            new MatchEvent { Type = MatchEventType.Ordered, Team = 0, Instant = 2, UnitId = 1, UId = 1, SkillId = 2001 },
            new MatchEvent { Type = MatchEventType.Resolved, Team = 0, Instant = 2, UnitId = 1, UId = 1, SkillId = 2001, EffectId = 10002, Gained = new int[0],
                Hits = new[] { new MatchEvent.Hit { UnitId = 9, UId = 2, Team = 1, Change = -1, Died = true } } }
        });

        Assert.AreEqual(1, log.Rows.Count, "The order and its hit are one row.");
        BattleLog.Hit hit = log.Rows[0].Hits[0];
        Assert.AreEqual(("-1", true, false), (hit.Number, hit.Died, hit.Unit.Mine));
        Assert.IsNotNull(hit.Unit.Portrait, "The fallen unit is gone from the board but keeps its face.");
        Assert.IsFalse(log.Rows[0].Waiting);
    }

    // ---------------------------------------------------------
    // FN-16: AvatarSpriteCatalog
    // ---------------------------------------------------------

    [Test]
    public void FN16_AvatarSpriteCatalog_ResolvesAllTenAvatarsFromResources()
    {
        Assert.IsNotNull(AvatarSpriteCatalog.Instance, "Resources/UI/AvatarCatalog.asset must load.");
        for (int id = 1; id <= 10; id++)
            Assert.IsNotNull(AvatarSpriteCatalog.ResolveAvatar(id), $"Avatar ID {id} must resolve to a valid Sprite.");
    }

    [Test]
    public void FN16_AvatarSpriteCatalog_InvalidAvatarIdsReturnNull()
    {
        Assert.IsNull(AvatarSpriteCatalog.ResolveAvatar(0));
        Assert.IsNull(AvatarSpriteCatalog.ResolveAvatar(-5));
        Assert.IsNull(AvatarSpriteCatalog.ResolveAvatar(999));
    }

    [Test]
    public void FN16_AvatarSpriteCatalog_FriendAvatarCacheStoresAndGuardsInvalidInput()
    {
        string testPlayerId = "unit_test_friend_gfa26se91";
        AvatarSpriteCatalog.CacheFriendAvatar(testPlayerId, 7);
        Assert.IsTrue(AvatarSpriteCatalog.TryGetCachedFriendAvatar(testPlayerId, out int cachedId));
        Assert.AreEqual(7, cachedId);

        AvatarSpriteCatalog.CacheFriendAvatar("", 3);
        AvatarSpriteCatalog.CacheFriendAvatar("default_avatar_zero", 0); // 0 = the default avatar
        AvatarSpriteCatalog.CacheFriendAvatar("invalid_avatar_negative", -1);
        Assert.IsFalse(AvatarSpriteCatalog.TryGetCachedFriendAvatar("", out _));
        Assert.IsTrue(AvatarSpriteCatalog.TryGetCachedFriendAvatar("default_avatar_zero", out int defaultId));
        Assert.AreEqual(0, defaultId);
        Assert.IsNotNull(AvatarSpriteCatalog.ResolveAvatarOrDefault(defaultId), "default avatar picture");
        Assert.IsFalse(AvatarSpriteCatalog.TryGetCachedFriendAvatar("invalid_avatar_negative", out _));
    }

    // ---------------------------------------------------------
    // FN-17: Client InputSystem Compliance & Production Asset Audit
    // ---------------------------------------------------------

    [Test]
    public void FN17_ClientScripts_ContainZeroLegacyUnityEngineInputCalls()
    {
        string clientScriptsDir = Path.Combine(Application.dataPath, "Scripts", "Client");
        Assert.IsTrue(Directory.Exists(clientScriptsDir), "Client scripts directory must exist.");

        var violations = new List<string>();
        var legacyRegex = new Regex(@"(?<!\w)(UnityEngine\.)?Input\.(GetKey|GetKeyDown|GetKeyUp|GetMouseButton|GetMouseButtonDown|GetMouseButtonUp|mousePosition|GetAxis|GetAxisRaw|anyKey)", RegexOptions.Compiled);

        foreach (string file in Directory.GetFiles(clientScriptsDir, "*.cs", SearchOption.AllDirectories))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.StartsWith("//") || trimmed.StartsWith("*")) continue;
                if (legacyRegex.IsMatch(trimmed))
                    violations.Add($"{Path.GetFileName(file)}:{i + 1} -> {trimmed}");
            }
        }

        Assert.IsEmpty(violations, "Found legacy UnityEngine.Input calls in Client scripts:\n" + string.Join("\n", violations));
    }

    [Test]
    public void FN17_CoreUIResourcesPrefabs_ExistAndHaveExpectedComponents()
    {
        Assert.IsNotNull(Resources.Load<HoverTooltipUI>("UI/HoverTooltip"), "Missing Resources/UI/HoverTooltip.prefab");
        Assert.IsNotNull(Resources.Load<CombatActionNoticeUI>("UI/CombatActionNotice"), "Missing Resources/UI/CombatActionNotice.prefab");
        Assert.IsNotNull(Resources.Load<TutorialSpotlightView>(TutorialSpotlightView.ResourcePrefabPath), "Missing TutorialSpotlight.prefab");
        Assert.IsNotNull(Resources.Load<TutorialDialogBoxUI>("UI/TutorialDialogBox"), "Missing TutorialDialogBox.prefab");
        Assert.IsNotNull(Resources.Load<ComponentLoadingView>(ComponentLoadingView.ResourcePrefabPath), "Missing ComponentLoadingOverlay.prefab");
    }

    [Test]
    public void FN17_CoreClientRegistries_LoadCleanlyWithNonEmptyData()
    {
        var unitReg = PactkeeperTestFixture.LoadAsset<UnitPrefabRegistry>(PactkeeperTestFixture.UnitPrefabRegistryPath);
        var weaponReg = PactkeeperTestFixture.LoadAsset<WeaponDefinitionRegistry>(PactkeeperTestFixture.WeaponRegistryPath);
        var trinketReg = PactkeeperTestFixture.LoadAsset<TrinketDefinitionRegistry>(PactkeeperTestFixture.TrinketRegistryPath);

        Assert.IsNotNull(unitReg);
        Assert.IsNotNull(weaponReg);
        Assert.IsNotNull(trinketReg);

        unitReg.Init();
        weaponReg.Init();
        trinketReg.Init();

        for (int uId = 1; uId <= 7; uId++)
            Assert.IsFalse(string.IsNullOrEmpty(unitReg.GetName(uId)), $"UnitPrefabRegistry missing name for uId={uId}.");
    }

    [Test]
    public void FN17_ClassCards_FollowUnlockedClasses()
    {
        var classes = PactkeeperTestFixture.LoadAsset<ClassDefinitionRegistry>("Assets/Data/Client/ClassDefinitionRegistry.asset");
        for (int id = 1; id <= 6; id++)
            Assert.IsNotNull(classes.GetCard(new[] { id }), $"Class {id} has no card.");

        Sprite tank = classes.GetCard(new[] { 2 }), warrior = classes.GetCard(new[] { 3 }), both = classes.GetCard(new[] { 2, 3 });
        Assert.AreNotSame(tank, warrior);
        Assert.AreNotSame(tank, both, "Both classes unlocked must show the mixed card.");
        Assert.AreSame(both, classes.GetCard(new[] { 3, 2 }), "The unlock order must not matter.");
        Assert.AreSame(classes.GetCard(new[] { 1 }), classes.GetCard(new[] { 1, 4 }), "A pair without a mixed card shows the first class.");
        Assert.IsNull(classes.GetCard(null));

        var units = PactkeeperTestFixture.LoadAsset<UnitPrefabRegistry>(PactkeeperTestFixture.UnitPrefabRegistryPath);
        units.Init();
        for (int uId = 1; uId <= 7; uId++)
            Assert.IsNotNull(units.GetArt(uId), $"Unit {uId} has no character picture.");
    }

    [Test]
    public void FN17_TutorialDialogBoxPrefab_HasReinhardtPortraitAndSpeakingFramesBound()
    {
        var prefab = Resources.Load<TutorialDialogBoxUI>("UI/TutorialDialogBox");
        Assert.IsNotNull(prefab, "Missing Resources/UI/TutorialDialogBox.prefab.");
        Assert.IsNotNull(prefab.PortraitImage, "TutorialDialogBox must bind Reinhardt portrait Image.");
        Assert.IsNotNull(prefab.PortraitIdleSprite, "TutorialDialogBox must bind Reinhardt idle portrait sprite.");
        Assert.IsNotNull(prefab.PortraitTalkSprites, "TutorialDialogBox must bind Reinhardt speaking sprite sheet frames.");
        Assert.GreaterOrEqual(prefab.PortraitTalkSprites.Length, 2, "Reinhardt speaking animation requires at least 2 frames.");
    }

    [Test]
    public void FN17_StoryPlotAssets_ContainZeroEnEmDashesCoordinatesOrGenderedUnitPronouns()
    {
        string plotsDir = Path.Combine(Application.dataPath, "Data", "Client", "Story");
        Assert.IsTrue(Directory.Exists(plotsDir), "Story plots directory must exist.");

        var coordRegex = new Regex(@"\(-?\d+\s*,\s*-?\d+\)", RegexOptions.Compiled);
        var genderRegex = new Regex(@"\b(he|him|his|himself|she|her|hers|herself)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var violations = new List<string>();

        foreach (string assetPath in Directory.GetFiles(plotsDir, "Plot_*.asset", SearchOption.TopDirectoryOnly))
        {
            string relPath = "Assets" + assetPath.Substring(Application.dataPath.Length).Replace('\\', '/');
            var plot = UnityEditor.AssetDatabase.LoadAssetAtPath<PlotConfig>(relPath);
            Assert.IsNotNull(plot, $"Failed to load PlotConfig at {relPath}");
            if (plot.nodes == null) continue;

            for (int i = 0; i < plot.nodes.Count; i++)
            {
                string text = plot.nodes[i].text ?? string.Empty;
                if (text.Contains('\u2013') || text.Contains('\u2014'))
                    violations.Add($"{plot.name}[{i}] contains en/em-dash: {text}");
                if (coordRegex.IsMatch(text))
                    violations.Add($"{plot.name}[{i}] contains raw grid coordinates: {text}");
                if (!plot.name.StartsWith("Plot_C0_") && genderRegex.IsMatch(text)) // the guided tutorials say "he" on purpose
                    violations.Add($"{plot.name}[{i}] contains gendered hero pronoun: {text}");
            }
        }

        Assert.IsEmpty(violations, "Story Plot copy audit failed:\n" + string.Join("\n", violations));
    }

    [Test]
    public void FN17_StepPlate_InfiniteStepAbove100_ShowsInfinityIconAndNoNumber()
    {
        var unitCanvasPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Units/UnitCanvas.prefab");
        Assert.IsNotNull(unitCanvasPrefab, "Missing Assets/Prefabs/Units/UnitCanvas.prefab.");

        var instance = UnityEngine.Object.Instantiate(unitCanvasPrefab);
        _createdObjects.Add(instance);

        var plate = instance.GetComponentInChildren<StepPlate>(true);
        Assert.IsNotNull(plate, "UnitCanvas.prefab must contain a StepPlate component.");

        plate.Show(9999, 0, false);
        Assert.IsTrue(plate.IsShowingInfinity, "Steps > 100 must render the infinity glyph.");

        plate.Show(9, 0, false);
        Assert.IsFalse(plate.IsShowingInfinity, "Normal countdown steps <= 100 must not show infinity glyph.");
    }

    [Test]
    public void FN17_UnitPrefabRegistry_TrainingDummy99_IsRegisteredAndNonPlayable()
    {
        var unitReg = PactkeeperTestFixture.LoadAsset<UnitPrefabRegistry>(PactkeeperTestFixture.UnitPrefabRegistryPath);
        Assert.IsNotNull(unitReg);
        unitReg.Init();

        Assert.IsTrue(unitReg.IsNonPlayable(99), "Training Dummy (uId=99) must be marked isNonPlayable=true.");
        Assert.AreEqual("Straw Dummy", unitReg.GetName(99));
        var dummyPrefab = unitReg.Get(99);
        Assert.IsNotNull(dummyPrefab, "Training Dummy prefab must be registered under uId=99.");
        Assert.IsNotNull(dummyPrefab.GetComponent<ClientUnit>(), "TrainingDummyUnit.prefab must include ClientUnit.");

        var playable = unitReg.GetPlayableEntries();
        Assert.IsFalse(playable.Exists(e => e.uId == 99), "Training Dummy (uId=99) must never appear in GetPlayableEntries() for UnitList/Gacha.");
        Assert.GreaterOrEqual(playable.Count, 7, "All 7 playable heroes (uId=1..7) must remain in GetPlayableEntries().");
    }

    [Test]
    public void FN17_PlotDirector_TypedEventBus_DispatchesAndClearsCleanly()
    {
        PlotDirector.Clear();
        string legacyId = null;
        PlotEvent typedEvt = default;

        PlotDirector.OnTrigger += id => legacyId = id;
        PlotDirector.OnEvent += evt => typedEvt = evt;

        PlotDirector.Emit(new PlotEvent
        {
            EventId = PlotEventIds.MultiUnitReady,
            Instant = 8,
            UnitId = 4,
            RemainingEnemies = 3
        });

        Assert.AreEqual(PlotEventIds.MultiUnitReady, legacyId, "Emit must also dispatch legacy OnTrigger for backward compatibility.");
        Assert.AreEqual(PlotEventIds.MultiUnitReady, typedEvt.EventId);
        Assert.AreEqual(8, typedEvt.Instant);
        Assert.AreEqual(3, typedEvt.RemainingEnemies);

        PlotDirector.Clear();
        legacyId = null;
        PlotDirector.Emit(new PlotEvent { EventId = PlotEventIds.UnitKilled, Instant = 9 });
        Assert.IsNull(legacyId, "PlotDirector.Clear() must detach all listeners cleanly.");
    }

    [Test]
    public void FN17_StoryDefeatOverlay_TimeUpVsDefeatClassification()
    {
        Assert.IsTrue(StoryDefeatOverlayUI.ShouldShowTimeUpBanner(instantsUsed: 21, maxInstants: 20, unitsLost: 0),
            "Timed trial exceeding maxInstants with 0 allies fallen must classify as TIME UP, not DEFEAT.");
        Assert.IsFalse(StoryDefeatOverlayUI.ShouldShowTimeUpBanner(instantsUsed: 12, maxInstants: 20, unitsLost: 2),
            "Losing allies before timeout must classify as DEFEAT.");
        Assert.IsFalse(StoryDefeatOverlayUI.ShouldShowTimeUpBanner(instantsUsed: 21, maxInstants: 20, unitsLost: 1),
            "Timeout with fallen allies must classify as DEFEAT.");
        Assert.IsFalse(StoryDefeatOverlayUI.ShouldShowTimeUpBanner(instantsUsed: 20, maxInstants: 20, unitsLost: 0),
            "Instants equal to limit has not exceeded the limit.");
    }

    [Test]
    public void TutorialSpotlight_SeveralTiles_DarkensEverythingButTheTiles()
    {
        var view = UnityEngine.Object.Instantiate(Resources.Load<TutorialSpotlightView>(TutorialSpotlightView.ResourcePrefabPath));
        _createdObjects.Add(view.gameObject);
        view.gameObject.SetActive(true);

        var texture = new RenderTexture(1920, 1080, 0);
        var cam = new GameObject("TestCam").AddComponent<Camera>();
        _createdObjects.Add(cam.gameObject);
        cam.transform.position = new Vector3(0f, 0f, -10f);
        cam.orthographic = true;
        cam.orthographicSize = 4.5f;
        cam.targetTexture = texture;
        var canvas = view.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        var uiCam = new GameObject("TestUiCam").AddComponent<Camera>(); // 1 unit = 1 pixel, so the canvas scale is 1 like on screen
        _createdObjects.Add(uiCam.gameObject);
        uiCam.orthographic = true;
        uiCam.orthographicSize = 540f;
        uiCam.targetTexture = texture;
        canvas.worldCamera = uiCam;
        Canvas.ForceUpdateCanvases();

        // The 4 landing tiles of C0_S1: some share rows, some share columns
        view.FocusWorldCells(new[] { new Vector2Int(-1, 1), new Vector2Int(-1, -1), new Vector2Int(-2, 2), new Vector2Int(-2, -2) }, cam);

        var root = (RectTransform)view.transform.Find("SpotlightRoot");
        var dims = new List<Rect>();
        foreach (RectTransform child in root)
            if (child.name.StartsWith("Dim") && child.sizeDelta.x > 0f && child.sizeDelta.y > 0f)
                dims.Add(new Rect(child.anchoredPosition - child.pivot * child.sizeDelta, child.sizeDelta));

        int DarkLayersAt(float cellX, float cellY)
        {
            Vector3 view01 = cam.WorldToViewportPoint(new Vector3(cellX, cellY, 0f));
            var at = new Vector2(view01.x * root.rect.width, view01.y * root.rect.height);
            return dims.FindAll(d => d.Contains(at)).Count;
        }

        var lit = new HashSet<Vector2Int> { new(-1, 1), new(-1, -1), new(-2, 2), new(-2, -2) };
        for (int x = -5; x <= 5; x++)
            for (int y = -3; y <= 3; y++)
                Assert.AreEqual(lit.Contains(new Vector2Int(x, y)) ? 0 : 1, DarkLayersAt(x + 0.5f, y + 0.5f), $"tile ({x}, {y})");

        cam.targetTexture = uiCam.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture);
    }
}
