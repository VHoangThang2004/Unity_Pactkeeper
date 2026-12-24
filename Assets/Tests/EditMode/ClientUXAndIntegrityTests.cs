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
        StringAssert.Contains("KO!", forecast);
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
        StringAssert.Contains("Forecast:", tip.HighlightLine);
        StringAssert.Contains("KO!", tip.HighlightLine);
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
        AvatarSpriteCatalog.CacheFriendAvatar("invalid_avatar_zero", 0);
        Assert.IsFalse(AvatarSpriteCatalog.TryGetCachedFriendAvatar("", out _));
        Assert.IsFalse(AvatarSpriteCatalog.TryGetCachedFriendAvatar("invalid_avatar_zero", out _));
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
        Assert.IsNotNull(Resources.Load<QuestRewardToastUI>("UI/QuestRewardToast"), "Missing Resources/UI/QuestRewardToast.prefab");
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
        for (int uId = 1; uId <= 5; uId++)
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
                if (genderRegex.IsMatch(text))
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
    public void FN17_DecisionReactiveCoach_EmitsContextAwareTipsOncePerDecision()
    {
        // Verify skill timing classification across Instant / Half-Instant / Non-Instant
        Assert.AreEqual(CoachingSkillTiming.Instant, DecisionReactiveCoach.ClassifySkillTiming(1001), "Move (1001) must classify as Instant.");
        Assert.AreEqual(CoachingSkillTiming.Instant, DecisionReactiveCoach.ClassifySkillTiming(3001), "Limit Break (3001) must classify as Instant.");
        Assert.AreEqual(CoachingSkillTiming.Instant, DecisionReactiveCoach.ClassifySkillTiming(3003), "Push! (3003) must classify as Instant.");
        Assert.AreEqual(CoachingSkillTiming.HalfInstant, DecisionReactiveCoach.ClassifySkillTiming(2005), "Physician Heal! (2005) must classify as Half-Instant.");
        Assert.AreEqual(CoachingSkillTiming.HalfInstant, DecisionReactiveCoach.ClassifySkillTiming(3005), "Physician Triage! (3005) must classify as Half-Instant.");
        Assert.AreEqual(CoachingSkillTiming.NonInstant, DecisionReactiveCoach.ClassifySkillTiming(2001), "Dagger Thrust (2001) must classify as Non-Instant.");
        Assert.AreEqual(CoachingSkillTiming.NonInstant, DecisionReactiveCoach.ClassifySkillTiming(2003), "Axe Swing (2003) must classify as Non-Instant.");

        var shown = new HashSet<string>();

        // 1. C0_S1: Side hit (1 DMG on 2-HP Dummy), blind-spot below Dummy, and Limit Break coaching (one-shot only)
        bool emittedUsedLb = DecisionReactiveCoach.TryEvaluateTip(
            0, 1,
            new PlotEvent { EventId = PlotEventIds.SkillUsed, SkillId = 3001 },
            unitUId: 1, isEnemyUnit: false, unitSP: 1, targetRemainingHp: 2, targetMaxHp: 3,
            shown, out string kUsedLb, out string mUsedLb);
        Assert.IsTrue(emittedUsedLb);
        Assert.AreEqual("c0s1_used_limit_break", kUsedLb);
        StringAssert.Contains("Ambush", mUsedLb);
        shown.Add(kUsedLb);

        bool emittedBlind = DecisionReactiveCoach.TryEvaluateTip(
            0, 1,
            new PlotEvent { EventId = PlotEventIds.MoveUsed, SkillId = 1001 },
            unitUId: 1, isEnemyUnit: false, unitSP: 1, targetRemainingHp: 3, targetMaxHp: 3,
            shown, out string kBlind, out string mBlind, isBelowEnemyBlindSpot: true);
        Assert.IsTrue(emittedBlind);
        Assert.AreEqual("c0s1_blind_spot", kBlind);
        StringAssert.Contains("never Up", mBlind);
        shown.Add(kBlind);

        bool emittedLb = DecisionReactiveCoach.TryEvaluateTip(
            0, 1,
            new PlotEvent { EventId = PlotEventIds.SkillLimitReached, SkillId = 1001 },
            unitUId: 1, isEnemyUnit: false, unitSP: 1, targetRemainingHp: 2, targetMaxHp: 2,
            shown, out string kLb, out string mLb);
        Assert.IsTrue(emittedLb);
        Assert.AreEqual("c0s1_limit_break", kLb);
        StringAssert.Contains("Limit Break", mLb);
        shown.Add(kLb);

        bool repeatLb = DecisionReactiveCoach.TryEvaluateTip(
            0, 1,
            new PlotEvent { EventId = PlotEventIds.SkillLimitReached, SkillId = 1001 },
            unitUId: 1, isEnemyUnit: false, unitSP: 1, targetRemainingHp: 2, targetMaxHp: 2,
            shown, out _, out _);
        Assert.IsFalse(repeatLb, "One-shot coaching tip must not repeat after being shown.");

        // 2. C0_S2: Inspecting Moving Dummy + using Instant, Half-Instant, and Non-Instant skills
        bool emittedDummy = DecisionReactiveCoach.TryEvaluateTip(
            0, 2,
            new PlotEvent { EventId = PlotEventIds.UnitSelected },
            unitUId: 99, isEnemyUnit: true, unitSP: 0, targetRemainingHp: 2, targetMaxHp: 2,
            shown, out string kDummy, out string mDummy);
        Assert.IsTrue(emittedDummy);
        Assert.AreEqual("c0s2_inspect_dummy", kDummy);
        StringAssert.Contains("Tanker", mDummy);
        shown.Add(kDummy);

        bool emittedHalf = DecisionReactiveCoach.TryEvaluateTip(
            0, 2,
            new PlotEvent { EventId = PlotEventIds.SkillUsed, SkillId = 2005 },
            unitUId: 5, isEnemyUnit: false, unitSP: 2, targetRemainingHp: 3, targetMaxHp: 3,
            shown, out string kHalf, out string mHalf);
        Assert.IsTrue(emittedHalf);
        Assert.AreEqual("c0s2_used_half_instant", kHalf);
        StringAssert.Contains("Half-Instant", mHalf);
        shown.Add(kHalf);

        bool emittedInstant = DecisionReactiveCoach.TryEvaluateTip(
            0, 2,
            new PlotEvent { EventId = PlotEventIds.SkillUsed, SkillId = 3003 },
            unitUId: 3, isEnemyUnit: false, unitSP: 1, targetRemainingHp: 3, targetMaxHp: 4,
            shown, out string kInst, out string mInst);
        Assert.IsTrue(emittedInstant);
        Assert.AreEqual("c0s2_used_push", kInst);
        StringAssert.Contains("Instant", mInst);
        shown.Add(kInst);

        bool emittedNonInst = DecisionReactiveCoach.TryEvaluateTip(
            0, 2,
            new PlotEvent { EventId = PlotEventIds.SkillUsed, SkillId = 2001 },
            unitUId: 1, isEnemyUnit: false, unitSP: 2, targetRemainingHp: 3, targetMaxHp: 3,
            shown, out string kNonInst, out string mNonInst);
        Assert.IsTrue(emittedNonInst);
        Assert.AreEqual("c0s2_used_non_instant", kNonInst);
        StringAssert.Contains("Non-Instant", mNonInst);
        shown.Add(kNonInst);

        bool emittedWait = DecisionReactiveCoach.TryEvaluateTip(
            0, 2,
            new PlotEvent { EventId = PlotEventIds.WaitPressed, Value = 1 },
            unitUId: 0, isEnemyUnit: false, unitSP: 0, targetRemainingHp: -1, targetMaxHp: -1,
            shown, out string kWait, out string mWait);
        Assert.IsTrue(emittedWait);
        Assert.AreEqual("c0s2_idle_ready_wait", kWait);
        StringAssert.Contains("Ready Queue", mWait);
        shown.Add(kWait);

        // 3. C0_S3: Inspecting an enemy unit triggers enemy-reading tip
        bool emittedEnemy = DecisionReactiveCoach.TryEvaluateTip(
            0, 3,
            new PlotEvent { EventId = PlotEventIds.UnitSelected },
            unitUId: 3, isEnemyUnit: true, unitSP: 0, targetRemainingHp: 3, targetMaxHp: 3,
            shown, out string kEnemy, out string mEnemy);
        Assert.IsTrue(emittedEnemy);
        Assert.AreEqual("c0s3_inspect_enemy", kEnemy);
        StringAssert.Contains("Step", mEnemy);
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
}
