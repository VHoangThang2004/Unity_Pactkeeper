using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Central runtime loader & 9-slice helper for Pactkeeper's bespoke Dark Fantasy Pixel-Art UI Kit
/// stored under Assets/Resources/UI/GeneratedKit/ and Assets/Resources/UI/PixelComponents/.
/// Wraps each loaded Texture2D with exact 9-slice borders and FilterMode.Point so every UI modal,
/// button, parchment card, ribbon, stat chip, progress bar, tactical cell, and rarity frame matches
/// the game's cohesive 16-bit medieval pixel-art aesthetic.
/// </summary>
public static class PactkeeperUISpriteKit
{
    private const string BasePath = "UI/GeneratedKit/";
    private const string ComponentsPath = "UI/PixelComponents/";

    private static Sprite _modalDarkWood;
    private static Sprite _parchmentPanel;
    private static Sprite _buttonGold;
    private static Sprite _buttonSilver;
    private static Sprite _emptyUnitSlot;
    private static Sprite _ribbonGold;

    // Ornate 16-bit Dark-Fantasy Pixel-Art sprites (Nano Banana processed, spriteMode=1)
    private static Sprite _ornatePanelDarkOak;
    private static Sprite _ornateBtnGold;
    private static Sprite _ornateBtnWood;
    private static Sprite _chatRowPlaque;
    private static Sprite _equipRowPlaque;

    // PixelComponents sprites
    private static Sprite _pedestalStone;
    private static Sprite _ribbonDeployed;
    private static Sprite _badgeSaveRibbon;
    private static Sprite _statChipDark;
    private static Sprite _plaqueInfoPill;
    private static Sprite _arrowLeft;
    private static Sprite _arrowRight;
    private static Sprite _closeBtnPixel;
    private static Sprite _gridCellEmpty;
    private static Sprite _gridCellSelf;
    private static Sprite _gridCellRange;
    private static Sprite _gridCellAoE;
    private static Sprite _progressBarFrame;
    private static Sprite _progressBarFillGold;
    private static Sprite _rarityCommon;
    private static Sprite _rarityRare;
    private static Sprite _rarityEpic;
    private static Sprite _rarityLegendary;

    public static Sprite OrnatePanelDarkOak  => _ornatePanelDarkOak  != null ? _ornatePanelDarkOak  : (_ornatePanelDarkOak  = LoadSliced(ComponentsPath, "UI_OrnatePanel_DarkOak", new Vector4(44, 44, 44, 44)));
    public static Sprite OrnateBtnGold       => _ornateBtnGold       != null ? _ornateBtnGold       : (_ornateBtnGold       = LoadSliced(ComponentsPath, "UI_OrnateBtn_Gold",      new Vector4(34, 18, 34, 18)));
    public static Sprite OrnateBtnWood       => _ornateBtnWood       != null ? _ornateBtnWood       : (_ornateBtnWood       = LoadSliced(ComponentsPath, "UI_OrnateBtn_Wood",      new Vector4(34, 18, 34, 18)));
    public static Sprite ChatRowPlaque       => _chatRowPlaque       != null ? _chatRowPlaque       : (_chatRowPlaque       = LoadSliced(ComponentsPath, "UI_ChatRow_Plaque",      new Vector4(88, 16, 28, 16)));
    public static Sprite EquipRowPlaque      => _equipRowPlaque      != null ? _equipRowPlaque      : (_equipRowPlaque      = LoadSliced(ComponentsPath, "UI_EquipRow_Plaque",     new Vector4(96, 18, 34, 18)));

    public static Sprite ModalDarkWood  => OrnatePanelDarkOak != null ? OrnatePanelDarkOak : (_modalDarkWood  != null ? _modalDarkWood  : (_modalDarkWood  = LoadSliced(BasePath, "UI_ModalFrame_DarkWood", new Vector4(10, 10, 10, 10))));
    public static Sprite ParchmentPanel => _parchmentPanel != null ? _parchmentPanel : (_parchmentPanel = LoadSliced(BasePath, "UI_Panel_ParchmentCard", new Vector4(10, 10, 10, 10)));
    public static Sprite ButtonGold     => OrnateBtnGold != null ? OrnateBtnGold : (_buttonGold     != null ? _buttonGold     : (_buttonGold     = LoadSliced(BasePath, "UI_Button_GoldCTA",      new Vector4(6, 6, 6, 6))));
    public static Sprite ButtonSilver   => OrnateBtnWood != null ? OrnateBtnWood : (_buttonSilver   != null ? _buttonSilver   : (_buttonSilver   = LoadSliced(BasePath, "UI_Button_SilverWood",   new Vector4(6, 6, 6, 6))));
    public static Sprite EmptyUnitSlot  => _emptyUnitSlot  != null ? _emptyUnitSlot  : (_emptyUnitSlot  = LoadSimple(BasePath, "UI_Slot_EmptyUnit"));
    public static Sprite RibbonGold     => _ribbonGold     != null ? _ribbonGold     : (_ribbonGold     = LoadSliced(BasePath, "UI_Banner_RibbonGold",   new Vector4(6, 6, 6, 6)));

    public static Sprite PedestalStone       => _pedestalStone       != null ? _pedestalStone       : (_pedestalStone       = LoadSimple(ComponentsPath, "UI_Pedestal_Stone"));
    public static Sprite RibbonDeployed      => _ribbonDeployed      != null ? _ribbonDeployed      : (_ribbonDeployed      = LoadSliced(ComponentsPath, "UI_Ribbon_Deployed", new Vector4(8, 6, 8, 6)));
    public static Sprite BadgeSaveRibbon     => _badgeSaveRibbon     != null ? _badgeSaveRibbon     : (_badgeSaveRibbon     = LoadSliced(ComponentsPath, "UI_Badge_SaveRibbon", new Vector4(8, 6, 8, 6)));
    public static Sprite StatChipDark        => _statChipDark        != null ? _statChipDark        : (_statChipDark        = LoadSliced(ComponentsPath, "UI_StatChip_Dark", new Vector4(26, 18, 26, 18)));
    public static Sprite PlaqueInfoPill      => _plaqueInfoPill      != null ? _plaqueInfoPill      : (_plaqueInfoPill      = LoadSliced(ComponentsPath, "UI_Plaque_InfoPill", new Vector4(28, 18, 28, 18)));
    public static Sprite ArrowLeft           => _arrowLeft           != null ? _arrowLeft           : (_arrowLeft           = LoadSimple(ComponentsPath, "UI_Arrow_Left"));
    public static Sprite ArrowRight          => _arrowRight          != null ? _arrowRight          : (_arrowRight          = LoadSimple(ComponentsPath, "UI_Arrow_Right"));
    public static Sprite CloseBtnPixel       => _closeBtnPixel       != null ? _closeBtnPixel       : (_closeBtnPixel       = LoadSimple(ComponentsPath, "UI_CloseBtn_Pixel"));
    public static Sprite GridCellEmpty       => _gridCellEmpty       != null ? _gridCellEmpty       : (_gridCellEmpty       = LoadSimple(ComponentsPath, "UI_GridCell_Empty"));
    public static Sprite GridCellSelf        => _gridCellSelf        != null ? _gridCellSelf        : (_gridCellSelf        = LoadSimple(ComponentsPath, "UI_GridCell_Self"));
    public static Sprite GridCellRange       => _gridCellRange       != null ? _gridCellRange       : (_gridCellRange       = LoadSimple(ComponentsPath, "UI_GridCell_Range"));
    public static Sprite GridCellAoE         => _gridCellAoE         != null ? _gridCellAoE         : (_gridCellAoE         = LoadSimple(ComponentsPath, "UI_GridCell_AoE"));
    public static Sprite ProgressBarFrame    => _progressBarFrame    != null ? _progressBarFrame    : (_progressBarFrame    = LoadSliced(ComponentsPath, "UI_ProgressBar_Frame", new Vector4(28, 12, 28, 12)));
    public static Sprite ProgressBarFillGold => _progressBarFillGold != null ? _progressBarFillGold : (_progressBarFillGold = LoadSimple(ComponentsPath, "UI_ProgressBar_FillGold"));
    public static Sprite RarityCommon        => _rarityCommon        != null ? _rarityCommon        : (_rarityCommon        = LoadSliced(ComponentsPath, "UI_RarityFrame_Common", new Vector4(10, 10, 10, 10)));
    public static Sprite RarityRare          => _rarityRare          != null ? _rarityRare          : (_rarityRare          = LoadSliced(ComponentsPath, "UI_RarityFrame_Rare", new Vector4(10, 10, 10, 10)));
    public static Sprite RarityEpic          => _rarityEpic          != null ? _rarityEpic          : (_rarityEpic          = LoadSliced(ComponentsPath, "UI_RarityFrame_Epic", new Vector4(10, 10, 10, 10)));
    public static Sprite RarityLegendary     => _rarityLegendary     != null ? _rarityLegendary     : (_rarityLegendary     = LoadSliced(ComponentsPath, "UI_RarityFrame_Legendary", new Vector4(10, 10, 10, 10)));

    public static bool ApplyModalFrame(Image img, float ppuMult = 1.2f)
    {
        Sprite spr = OrnatePanelDarkOak;
        if (spr != null)
            return ApplySliced(img, spr, Color.white, Mathf.Clamp(ppuMult > 1.8f ? 1.2f : ppuMult, 0.85f, 1.8f), disableOutline: true);
        float scaledPpu = Mathf.Clamp(ppuMult * (10f / 80f), 0.26f, 0.42f);
        return ApplySliced(img, ModalDarkWood, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplyParchmentPanel(Image img, float ppuMult = 2.4f)
    {
        float scaledPpu = Mathf.Clamp(ppuMult * (10f / 80f), 0.26f, 0.42f);
        return ApplySliced(img, ParchmentPanel, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplyGoldButton(Image img, float ppuMult = 1.25f)
    {
        Sprite spr = OrnateBtnGold;
        if (spr != null)
            return ApplySliced(img, spr, Color.white, Mathf.Clamp(ppuMult > 1.8f ? 1.25f : ppuMult, 0.9f, 1.8f), disableOutline: true);
        float scaledPpu = Mathf.Clamp(ppuMult * (6f / 38f), 0.28f, 0.46f);
        return ApplySliced(img, ButtonGold, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplySilverButton(Image img, float ppuMult = 1.25f)
    {
        Sprite spr = OrnateBtnWood;
        if (spr != null)
            return ApplySliced(img, spr, Color.white, Mathf.Clamp(ppuMult > 1.8f ? 1.25f : ppuMult, 0.9f, 1.8f), disableOutline: true);
        float scaledPpu = Mathf.Clamp(ppuMult * (6f / 38f), 0.28f, 0.46f);
        return ApplySliced(img, ButtonSilver, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplyWoodButton(Image img, float ppuMult = 1.25f)
    {
        Sprite spr = OrnateBtnWood;
        if (spr != null)
            return ApplySliced(img, spr, new Color32(0xF5, 0xE6, 0xD2, 0xFF), Mathf.Clamp(ppuMult > 1.8f ? 1.25f : ppuMult, 0.9f, 1.8f), disableOutline: true);
        float scaledPpu = Mathf.Clamp(ppuMult * (6f / 38f), 0.28f, 0.46f);
        return ApplySliced(img, ButtonSilver, new Color32(0xEB, 0xD7, 0xBD, 0xFF), scaledPpu, disableOutline: true);
    }

    public static bool ApplyChatRowPlaque(Image img, Color? tint = null, float ppuMult = 1.07f)
    {
        return ApplySliced(img, ChatRowPlaque, tint ?? Color.white, ppuMult, disableOutline: true);
    }

    public static bool ApplyEquipRowPlaque(Image img, Color? tint = null, float ppuMult = 0.68f)
    {
        return ApplySliced(img, EquipRowPlaque, tint ?? Color.white, ppuMult, disableOutline: true);
    }

    public static bool ApplyGoldRibbon(Image img, float ppuMult = 1.8f)
    {
        float scaledPpu = Mathf.Clamp(ppuMult * (6f / 34f), 0.30f, 0.50f);
        return ApplySliced(img, RibbonGold, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplyStatChip(Image img, float ppuMult = 1.35f)
    {
        return ApplySliced(img, StatChipDark, Color.white, Mathf.Clamp(ppuMult < 0.8f ? 1.35f : ppuMult, 0.95f, 1.8f), disableOutline: true);
    }

    public static bool ApplyInfoPill(Image img, float ppuMult = 1.25f)
    {
        return ApplySliced(img, PlaqueInfoPill, Color.white, Mathf.Clamp(ppuMult < 0.8f ? 1.25f : ppuMult, 0.95f, 1.8f), disableOutline: true);
    }

    public static bool ApplyDeployedRibbon(Image img, float ppuMult = 0.65f)
    {
        return ApplySliced(img, RibbonDeployed, Color.white, ppuMult, disableOutline: true);
    }

    public static bool ApplySaveRibbon(Image img, float ppuMult = 0.65f)
    {
        return ApplySliced(img, BadgeSaveRibbon, Color.white, ppuMult, disableOutline: true);
    }

    public static bool ApplyRarityFrame(Image img, int rarityLevel, float ppuMult = 0.45f)
    {
        Sprite spr = rarityLevel switch
        {
            3 => RarityLegendary,
            2 => RarityEpic,
            1 => RarityRare,
            _ => RarityCommon,
        };
        if (!ApplySliced(img, spr, Color.white, ppuMult, disableOutline: true))
            return false;
        img.fillCenter = false;
        return true;
    }

    public static bool ApplyEmptyUnitSlot(Image img)
    {
        if (img == null) return false;
        Sprite spr = EmptyUnitSlot;
        if (spr == null) return false;

        img.sprite = spr;
        img.type = Image.Type.Simple;
        img.preserveAspect = false;
        img.color = Color.white;
        DisableFlatOutline(img);
        return true;
    }

    private static bool ApplySliced(Image img, Sprite spr, Color tint, float ppuMult, bool disableOutline)
    {
        if (img == null || spr == null) return false;

        img.sprite = spr;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = ppuMult;
        img.color = tint;

        if (disableOutline)
            DisableFlatOutline(img);

        return true;
    }

    private static void DisableFlatOutline(Image img)
    {
        if (img == null) return;
        var outl = img.GetComponent<Outline>();
        if (outl != null)
            outl.enabled = false;
    }

    private static Sprite LoadSliced(string folder, string assetName, Vector4 border)
    {
        var tex = Resources.Load<Texture2D>(folder + assetName);
        if (tex == null) return null;

        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;

        float bx = Mathf.Min(border.x, tex.width * 0.4f);
        float by = Mathf.Min(border.y, tex.height * 0.4f);
        float bz = Mathf.Min(border.z, tex.width * 0.4f);
        float bw = Mathf.Min(border.w, tex.height * 0.4f);

        return Sprite.Create(
            tex,
            new Rect(0f, 0f, tex.width, tex.height),
            new Vector2(0.5f, 0.5f),
            100f,
            0u,
            SpriteMeshType.FullRect,
            new Vector4(bx, by, bz, bw));
    }

    private static Sprite LoadSimple(string folder, string assetName)
    {
        var tex = Resources.Load<Texture2D>(folder + assetName);
        if (tex == null) return null;

        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;

        return Sprite.Create(
            tex,
            new Rect(0f, 0f, tex.width, tex.height),
            new Vector2(0.5f, 0.5f),
            100f);
    }
}
