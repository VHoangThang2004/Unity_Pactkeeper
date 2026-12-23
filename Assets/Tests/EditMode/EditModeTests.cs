using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public class EditModeTests
{
    private GridMapAsset _mapAsset;
    private GridMap _grid;

    [SetUp]
    public void SetUp()
    {
        _mapAsset = ScriptableObject.CreateInstance<GridMapAsset>();
        _mapAsset.width = 3;
        _mapAsset.height = 3;
        _mapAsset.originX = 0;
        _mapAsset.originY = 0;
        _mapAsset.walkable = new bool[9];
        for (int i = 0; i < 9; i++)
            _mapAsset.walkable[i] = true;

        _grid = new GridMap();
        _grid.Init(_mapAsset);
    }

    [TearDown]
    public void TearDown()
    {
        if (_mapAsset != null)
            Object.DestroyImmediate(_mapAsset);
    }

    // -------------------------------------------------------
    // 1. GridMap Tests
    // -------------------------------------------------------

    [TestCase(0, 0, true)]
    [TestCase(2, 2, true)]
    [TestCase(-1, 0, false)]
    [TestCase(0, -1, false)]
    [TestCase(3, 1, false)]
    [TestCase(1, 3, false)]
    public void GridMap_IsWalkable_ChecksBoundsCorrectly(int x, int y, bool expected)
    {
        Assert.AreEqual(expected, _grid.IsWalkable(x, y));
    }

    [Test]
    public void GridMap_SetWalkable_UpdatesOnlyTargetCell()
    {
        _grid.SetWalkable(1, 1, false);

        Assert.IsFalse(_grid.IsWalkable(1, 1));
        Assert.IsTrue(_grid.IsWalkable(0, 0));
    }

    [Test]
    public void GridMap_TranslatePos_WithNonZeroOrigin_OffsetsCoordinates()
    {
        _mapAsset.originX = -2;
        _mapAsset.originY = -1;
        _grid.Init(_mapAsset);

        Assert.AreEqual(new Vector2Int(2, 1), _grid.TranslatePos(0, 0));
        Assert.IsTrue(_grid.IsWalkable(-2, -1));
        Assert.IsFalse(_grid.IsWalkable(-3, -1));
    }

    // -------------------------------------------------------
    // 2. UnitData & Combat Math Tests
    // -------------------------------------------------------

    [Test]
    public void UnitData_GetSlot_ResolvesEveryEquippedSlot()
    {
        var unit = new UnitData
        {
            MovementSkillId = 10,
            WeaponSkillId = 20,
            ClassSkillId = 30,
            TrinketSkillId = 40,
            PassiveSkillId = 50,
        };

        Assert.AreEqual(SkillSlot.Movement, unit.GetSlot(10));
        Assert.AreEqual(SkillSlot.Weapon, unit.GetSlot(20));
        Assert.AreEqual(SkillSlot.Class, unit.GetSlot(30));
        Assert.AreEqual(SkillSlot.Trinket, unit.GetSlot(40));
        Assert.AreEqual(SkillSlot.Passive, unit.GetSlot(50));
        Assert.AreEqual(SkillSlot.None, unit.GetSlot(-1));
        Assert.AreEqual(SkillSlot.None, unit.GetSlot(999));
    }

    [Test]
    public void UnitData_Clone_CopiesValuesIndependently()
    {
        var original = new UnitData { Id = 7, CurrentHP = 5, MaxHP = 5, Speed = 120 };
        var copy = original.Clone();
        copy.CurrentHP = 2;

        Assert.AreEqual(5, original.CurrentHP);
        Assert.AreEqual(2, copy.CurrentHP);
        Assert.AreEqual(120, copy.Speed);
    }

    [Test]
    public void DamageContext_Multiply_ReducesFractionCorrectly()
    {
        var ctx = new DamageContext { MultNum = 1, MultDen = 1 };
        ctx.Multiply(200); // x2 (e.g. Assassin Ambush)
        ctx.Multiply(150); // x1.5 => total x3

        Assert.AreEqual(3L, ctx.MultNum);
        Assert.AreEqual(1L, ctx.MultDen);
    }

    [TestCase(100, 2, 2)]
    [TestCase(150, 2, 3)]
    [TestCase(50, 4, 2)]
    public void HealPipeline_Compute_ScalesWithDamageMultiplier(int multiplier, int baseHeal, int expectedHeal)
    {
        var source = new UnitData { DamageMultiplier = multiplier };
        var target = new UnitData { CurrentHP = 1, MaxHP = 5 };

        HealContext ctx = HealPipeline.Compute(source, target, baseHeal);

        Assert.AreEqual(expectedHeal, ctx.Amount);
    }

    // -------------------------------------------------------
    // 3. Prefab Integrity Tests
    // -------------------------------------------------------

    [Test]
    public void TutorialSpotlightPrefab_LoadsCleanly_AndNeverBlocksRaycasts()
    {
        var prefab = Resources.Load<TutorialSpotlightView>(TutorialSpotlightView.ResourcePrefabPath);
        Assert.IsNotNull(prefab, "Missing TutorialSpotlight.prefab in Resources/UI/Tutorial.");

        var instance = Object.Instantiate(prefab);
        try
        {
            var cg = instance.GetComponent<CanvasGroup>();
            Assert.IsNotNull(cg);
            Assert.IsFalse(cg.blocksRaycasts, "TutorialSpotlight CanvasGroup must not block clicks.");

            foreach (var graphic in instance.GetComponentsInChildren<Graphic>(true))
                Assert.IsFalse(graphic.raycastTarget, $"Graphic '{graphic.name}' must have raycastTarget = false.");

            // Verify dual-hole spotlight (Ready Queue portrait + Board Tile) never blocks raycasts and cleans up on single-hole switch
            Canvas.ForceUpdateCanvases();
            instance.FocusDualScreenRects(
                new Vector2(360f, 980f), new Vector2(84f, 84f), new Vector2(6f, 6f),
                new Vector2(720f, 600f), new Vector2(80f, 80f), new Vector2(4f, 4f),
                instant: true);
            Assert.IsTrue(instance.HasSecondaryHole, "FocusDualScreenRects must activate secondary spotlight cutout.");
            Assert.Greater(instance.CurrentHoleCanvasRect.width, 20f);
            Assert.Greater(instance.SecondaryHoleCanvasRect.width, 20f);
            foreach (var graphic in instance.GetComponentsInChildren<Graphic>(true))
                Assert.IsFalse(graphic.raycastTarget, $"Cloned dual-spotlight Graphic '{graphic.name}' must have raycastTarget = false.");

            instance.FocusScreenRect(new Vector2(500f, 500f), new Vector2(90f, 90f), new Vector2(6f, 6f), instant: true);
            Assert.IsFalse(instance.HasSecondaryHole, "Switching back to single-hole FocusScreenRect must deactivate secondary cutout.");
        }
        finally
        {
            Object.DestroyImmediate(instance.gameObject);
        }
    }

    [Test]
    public void TutorialDialogBoxPrefab_LoadsCleanly()
    {
        var prefab = Resources.Load<TutorialDialogBoxUI>("UI/TutorialDialogBox");
        Assert.IsNotNull(prefab, "Missing TutorialDialogBox.prefab in Resources/UI.");
    }

    [Test]
    public void PixelUIPrefabs_LoadCleanlyWithValidBindings()
    {
        var rankWidget = Resources.Load<RankingProgressWidgetView>(RankingProgressWidgetView.ResourcePrefabPath);
        Assert.IsNotNull(rankWidget, "Missing RankingProgressWidget.prefab");
        Assert.IsNotNull(rankWidget.ProgressFillImage);
        Assert.IsNotNull(rankWidget.NextTierBadgeImage);

        var infoPill = Resources.Load<GachaBadgeView>(GachaBadgeView.InfoPillPrefabPath);
        Assert.IsNotNull(infoPill, "Missing GachaInfoPill.prefab");
        Assert.IsNotNull(infoPill.BackgroundImage);

        var ribbon = Resources.Load<GachaBadgeView>(GachaBadgeView.RibbonBadgePrefabPath);
        Assert.IsNotNull(ribbon, "Missing GachaRibbonBadge.prefab");
        Assert.IsNotNull(ribbon.BackgroundImage);

        var unitPreview = Resources.Load<UnitListPreviewPanelView>(UnitListPreviewPanelView.ResourcePrefabPath);
        Assert.IsNotNull(unitPreview, "Missing UnitListPreviewPanel.prefab");
        Assert.IsNotNull(unitPreview.DeployToggleButton);
        Assert.IsNotNull(unitPreview.ConfigureButton);

        var gachaModal = Resources.Load<GachaUnitPreviewModalView>(GachaUnitPreviewModalView.ResourcePrefabPath);
        Assert.IsNotNull(gachaModal, "Missing GachaUnitPreviewModal.prefab");
        Assert.IsNotNull(gachaModal.CloseButton);
        Assert.IsNotNull(gachaModal.PatternGridContainer);
    }
}
