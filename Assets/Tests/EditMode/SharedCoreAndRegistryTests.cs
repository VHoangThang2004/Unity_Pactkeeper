using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// FN-01 (GridMap), FN-02 (PatternResolver), FN-03 (UnitData/SkillSlot), FN-04 (Registries & Localization).
/// Pure Unity EditMode tests with zero Backend API dependency.
/// </summary>
public class SharedCoreAndRegistryTests
{
    private SkillPattern _pattern;
    private SkillDefinition _skill;

    [TearDown]
    public void TearDown()
    {
        if (_pattern != null) Object.DestroyImmediate(_pattern);
        if (_skill != null) Object.DestroyImmediate(_skill);
    }

    // -------------------------------------------------------
    // FN-01: GridMap edge & boundary behaviors
    // -------------------------------------------------------

    [Test]
    public void FN01_GridMap_InBounds_RejectsNegativeAndExceedingCoords()
    {
        var asset = PactkeeperTestFixture.CreateWalkableMapAsset(9, 7, -4, -3);
        try
        {
            var grid = new GridMap();
            grid.Init(asset);

            // InBounds checks normalized 0..Width-1 / 0..Height-1 array indices; IsWalkable translates world coords
            Assert.IsTrue(grid.InBounds(0, 0));
            Assert.IsTrue(grid.InBounds(8, 6));
            Assert.IsFalse(grid.InBounds(-1, 0));
            Assert.IsFalse(grid.InBounds(9, 0));
            Assert.IsFalse(grid.InBounds(0, -1));
            Assert.IsFalse(grid.InBounds(0, 7));
            Assert.IsTrue(grid.IsWalkable(-4, -3));
            Assert.IsTrue(grid.IsWalkable(4, 3));
            Assert.IsFalse(grid.IsWalkable(-5, 0));
            Assert.IsFalse(grid.IsWalkable(5, 0));
        }
        finally { Object.DestroyImmediate(asset); }
    }

    [Test]
    public void FN01_GridMap_SetWalkable_OutOfBounds_IsSafeNoOp()
    {
        var asset = PactkeeperTestFixture.CreateWalkableMapAsset(3, 3, 0, 0);
        try
        {
            var grid = new GridMap();
            grid.Init(asset);

            Assert.DoesNotThrow(() => grid.SetWalkable(-99, 99, false));
            Assert.IsTrue(grid.IsWalkable(1, 1));
        }
        finally { Object.DestroyImmediate(asset); }
    }

    // -------------------------------------------------------
    // FN-02: PatternResolver (Translate, SnapTo8Dir, Rotate)
    // -------------------------------------------------------

    [Test]
    public void FN02_PatternResolver_TranslateTargetPattern_OffsetsFromCasterCell()
    {
        _pattern = ScriptableObject.CreateInstance<SkillPattern>();
        _pattern.cells = new[] { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, -1) };
        _skill = ScriptableObject.CreateInstance<SkillDefinition>();
        _skill.targetPattern = _pattern;

        var caster = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(2, 1, 0));
        var cells = PatternResolver.TranslateTargetPattern(_skill, caster);

        Assert.AreEqual(3, cells.Count);
        CollectionAssert.Contains(cells, new Vector3Int(3, 1, 0));
        CollectionAssert.Contains(cells, new Vector3Int(1, 1, 0));
        CollectionAssert.Contains(cells, new Vector3Int(2, 0, 0));
    }

    [Test]
    public void FN02_PatternResolver_TranslateTargetPattern_NullPattern_ReturnsEmptyList()
    {
        _skill = ScriptableObject.CreateInstance<SkillDefinition>();
        _skill.targetPattern = null;
        var caster = PactkeeperTestFixture.CreateUnit(1, 1, Vector3Int.zero);

        var cells = PatternResolver.TranslateTargetPattern(_skill, caster);
        Assert.IsNotNull(cells);
        Assert.AreEqual(0, cells.Count);
    }

    [TestCase(0, 0, 0, 1)]
    [TestCase(3, 1, 1, 0)]
    [TestCase(-3, 1, -1, 0)]
    [TestCase(1, 4, 0, 1)]
    [TestCase(0, -2, 0, -1)]
    [TestCase(2, 2, 1, 1)]
    [TestCase(-2, -2, -1, -1)]
    public void FN02_PatternResolver_SnapTo8Dir_MapsVectorsToCardinalOrDiagonal(int dx, int dy, int ex, int ey)
    {
        Assert.AreEqual(new Vector2Int(ex, ey), PatternResolver.SnapTo8Dir(dx, dy));
    }

    [Test]
    public void FN02_PatternResolver_RotateOffset_CardinalDirectionsRotateCleanly()
    {
        var forward = new Vector2Int(0, 1);
        Assert.AreEqual(new Vector2Int(0, 1), PatternResolver.RotateOffset(forward, new Vector2Int(0, 1)));
        Assert.AreEqual(new Vector2Int(-1, 0), PatternResolver.RotateOffset(forward, new Vector2Int(1, 0)));
        Assert.AreEqual(new Vector2Int(0, -1), PatternResolver.RotateOffset(forward, new Vector2Int(0, -1)));
        Assert.AreEqual(new Vector2Int(1, 0), PatternResolver.RotateOffset(forward, new Vector2Int(-1, 0)));
    }

    [Test]
    public void FN02_PatternResolver_TranslateAoEPattern_NullPattern_ReturnsEmptyList()
    {
        var cells = PatternResolver.TranslateAoEPattern(null, Vector3Int.zero, new Vector3Int(1, 0, 0));
        Assert.IsNotNull(cells);
        Assert.AreEqual(0, cells.Count);
    }

    [Test]
    public void FN02_PatternResolver_TranslateAoEPattern_SingleTarget_ReturnsTargetCell()
    {
        _pattern = ScriptableObject.CreateInstance<SkillPattern>();
        _pattern.cells = new[] { Vector2Int.zero };

        var cells = PatternResolver.TranslateAoEPattern(_pattern, new Vector3Int(0, 0, 0), new Vector3Int(2, 0, 0));
        Assert.AreEqual(1, cells.Count);
        Assert.AreEqual(new Vector3Int(2, 0, 0), cells[0]);
    }

    // -------------------------------------------------------
    // FN-03: UnitData & SkillSlot
    // -------------------------------------------------------

    [Test]
    public void FN03_UnitData_Clone_DeepCopiesSkillUsagesAndActiveEffects()
    {
        var original = PactkeeperTestFixture.CreateUnit(1, 1, new Vector3Int(1, 2, 0));
        original.ActiveEffects = new[] { new ActiveEffectView { EffectId = 20008, ExpiresAtInstant = -1, Stacks = 1 } };

        var clone = original.Clone();
        clone.SkillUsages[0].UsageThisInstant = 5;
        clone.ActiveEffects[0].Stacks = 3;

        Assert.AreEqual(0, original.SkillUsages[0].UsageThisInstant);
        Assert.AreEqual(1, original.ActiveEffects[0].Stacks);
    }

    [Test]
    public void FN03_UnitData_GetSlot_ZeroOrUnknownSkillId_ReturnsNone()
    {
        var unit = PactkeeperTestFixture.CreateUnit(1, 1, Vector3Int.zero, trinketSkillId: 4001, passiveSkillId: 5001);
        Assert.AreEqual(SkillSlot.None, unit.GetSlot(0));
        Assert.AreEqual(SkillSlot.None, unit.GetSlot(-1));
        Assert.AreEqual(SkillSlot.None, unit.GetSlot(99999));
    }

    [Test]
    public void FN03_UnitData_BaseStatsInitialization_PreservesAllCombatFields()
    {
        var slayer = PactkeeperTestFixture.CreateUnit(7, 7, new Vector3Int(0, 0, 0), hp: 3, speed: 110, sp: 2, passiveSkillId: 5007);
        Assert.AreEqual(3, slayer.BaseMaxHP);
        Assert.AreEqual(110, slayer.BaseSpeed);
        Assert.AreEqual(2, slayer.BaseMaxSkillPoint);
        Assert.AreEqual(100, slayer.BaseDamageMultiplier);
        Assert.AreEqual(0, slayer.BaseDamageReduction);
    }

    // -------------------------------------------------------
    // FN-04: Production Registries (Maps, Skills, Effects, Loc)
    // -------------------------------------------------------

    [Test]
    public void FN04_MapRegistry_ContainsDefaultPvpAndAllStoryMapsC0ToC4()
    {
        var reg = PactkeeperTestFixture.LoadAsset<MapRegistry>(PactkeeperTestFixture.MapRegistryPath);
        Assert.IsNotNull(reg);
        reg.Init();

        string[] expectedMaps =
        {
            "MD_PVP_001",
            "MD_PVE_C0S1", "MD_PVE_C0S2", "MD_PVE_C0S3", "MD_PVE_C0S4", "MD_PVE_C0S5", "MD_PVE_C0S6",
            "MD_PVE_C0S7", "MD_PVE_C0S8", "MD_PVE_C0S9", "MD_PVE_C0S10", "MD_PVE_C0S11", "MD_PVE_C0S12",
            "MD_PVE_C1S1", "MD_PVE_C1S2", "MD_PVE_C1S3", "MD_PVE_C1S4", "MD_PVE_C1S5",
            "MD_PVE_C2S1", "MD_PVE_C2S2",
            "MD_PVE_C3S1", "MD_PVE_C3S2",
            "MD_PVE_C4S1"
        };
        foreach (string mapId in expectedMaps)
        {
            Assert.IsTrue(reg.Exists(mapId), $"Missing mapId '{mapId}' in MapRegistry.");
            var asset = reg.Get(mapId);
            Assert.IsNotNull(asset);
            Assert.Greater(asset.width, 0);
            Assert.Greater(asset.height, 0);
        }
    }

    [Test]
    public void FN04_MapRegistry_UnknownMapId_ReturnsFalseForExists()
    {
        var reg = PactkeeperTestFixture.LoadAsset<MapRegistry>(PactkeeperTestFixture.MapRegistryPath);
        reg.Init();
        Assert.IsFalse(reg.Exists("NON_EXISTENT_MAP_999"));
    }

    [Test]
    public void FN04_SkillLibrary_ResolvesAll29CoreSkills_MoveWeaponClassTrinketPassive()
    {
        var lib = PactkeeperTestFixture.LoadAsset<SkillLibrary>(PactkeeperTestFixture.SkillLibraryPath);
        Assert.IsNotNull(lib);
        lib.Init();

        int[] requiredIds =
        {
            1001, 1002, 1003, 1004, 1005, 1006, // 6 Moves
            2001, 2002, 2003, 2004, 2005, 2006, // 6 Weapons
            3001, 3002, 3003, 3004, 3005, 3006, // 6 Class Skills
            4001, 4002, 4003, 4004,             // 4 Trinket Skills (incl. Strut!)
            5001, 5002, 5003, 5004, 5005, 5006, 5007 // 7 Unique Passives (Assassin..Slayer)
        };
        foreach (int id in requiredIds)
        {
            Assert.IsTrue(lib.Exists(id), $"SkillLibrary missing skillId {id}");
            Assert.IsNotNull(lib.Get(id));
        }
        Assert.IsNull(lib.Get(0));
        Assert.IsNull(lib.Get(-5));
    }

    [Test]
    public void FN04_WeaponTargetPatterns_MatchActualUnityDefinitions_SwordShieldVerticalAndAxeHorizontal()
    {
        var lib = PactkeeperTestFixture.LoadAsset<SkillLibrary>(PactkeeperTestFixture.SkillLibraryPath);
        lib.Init();

        var swordShield = lib.Get(2002);
        Assert.AreEqual(2, swordShield.targetPattern.cells.Length);
        CollectionAssert.Contains(swordShield.targetPattern.cells, new Vector2Int(0, 1));
        CollectionAssert.Contains(swordShield.targetPattern.cells, new Vector2Int(0, -1));

        var axe = lib.Get(2003);
        Assert.AreEqual(2, axe.targetPattern.cells.Length);
        CollectionAssert.Contains(axe.targetPattern.cells, new Vector2Int(1, 0));
        CollectionAssert.Contains(axe.targetPattern.cells, new Vector2Int(-1, 0));
    }

    [Test]
    public void FN04_Loc_ResolvesKnownKeysFormatsArgsAndFallsBackSafely()
    {
        Assert.AreEqual("Loading...", Loc.Get(LocTables.Shared, LocKeys.Shared.Loading));
        Assert.AreEqual("HP: 4", Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.HpFormat, 4));
        Assert.AreEqual("UNKNOWN_KEY_XYZ", Loc.Get(LocTables.Shared, "UNKNOWN_KEY_XYZ"));
        Assert.AreEqual(string.Empty, Loc.Get(null, null));
    }

    [Test]
    public void FN04_ServerAndClientEffectRegistries_InitializeCleanlyWithCoreIds()
    {
        var serverReg = PactkeeperTestFixture.LoadAsset<ServerEffectRegistry>(PactkeeperTestFixture.ServerEffectRegistryPath);
        var clientReg = PactkeeperTestFixture.LoadAsset<ClientEffectRegistry>(PactkeeperTestFixture.ClientEffectRegistryPath);
        Assert.IsNotNull(serverReg);
        Assert.IsNotNull(clientReg);

        serverReg.Init();
        clientReg.Init();

        Assert.IsTrue(serverReg.Exists(10001)); // Move
        Assert.IsTrue(serverReg.Exists(10002)); // Attack
        Assert.IsTrue(serverReg.Exists(10015)); // Strut VerticalMove
        Assert.IsTrue(serverReg.Exists(20018)); // Slayer Passive
        Assert.IsTrue(serverReg.Exists(20022)); // Charging Strike
        Assert.IsTrue(clientReg.Exists(10002));
    }
}
