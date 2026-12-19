using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Central runtime loader & 9-slice helper for Pactkeeper's bespoke Dark Fantasy Pixel-Art UI Kit
/// stored under Assets/Resources/UI/GeneratedKit/.
/// Wraps each loaded Texture2D with exact 9-slice borders and FilterMode.Point so every UI modal,
/// button, parchment card, ribbon, and empty unit slot matches the game's medieval pixel-art aesthetic.
/// </summary>
public static class PactkeeperUISpriteKit
{
    private const string BasePath = "UI/GeneratedKit/";

    private static Sprite _modalDarkWood;
    private static Sprite _parchmentPanel;
    private static Sprite _buttonGold;
    private static Sprite _buttonSilver;
    private static Sprite _emptyUnitSlot;
    private static Sprite _ribbonGold;

    public static Sprite ModalDarkWood  => _modalDarkWood  != null ? _modalDarkWood  : (_modalDarkWood  = LoadSliced("UI_ModalFrame_DarkWood", new Vector4(10, 10, 10, 10)));
    public static Sprite ParchmentPanel => _parchmentPanel != null ? _parchmentPanel : (_parchmentPanel = LoadSliced("UI_Panel_ParchmentCard", new Vector4(10, 10, 10, 10)));
    public static Sprite ButtonGold     => _buttonGold     != null ? _buttonGold     : (_buttonGold     = LoadSliced("UI_Button_GoldCTA",      new Vector4(6, 6, 6, 6)));
    public static Sprite ButtonSilver   => _buttonSilver   != null ? _buttonSilver   : (_buttonSilver   = LoadSliced("UI_Button_SilverWood",   new Vector4(6, 6, 6, 6)));
    public static Sprite EmptyUnitSlot  => _emptyUnitSlot  != null ? _emptyUnitSlot  : (_emptyUnitSlot  = LoadSimple("UI_Slot_EmptyUnit"));
    public static Sprite RibbonGold     => _ribbonGold     != null ? _ribbonGold     : (_ribbonGold     = LoadSliced("UI_Banner_RibbonGold",   new Vector4(6, 6, 6, 6)));

    public static bool ApplyModalFrame(Image img, float ppuMult = 2.4f)
    {
        // Chunky 48x48 pixel-art frame (10px border): normalize caller ppuMult so borders render at crisp ~30-36px (3x-3.6x pixel scale)
        float scaledPpu = Mathf.Clamp(ppuMult * (10f / 80f), 0.26f, 0.42f);
        return ApplySliced(img, ModalDarkWood, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplyParchmentPanel(Image img, float ppuMult = 2.4f)
    {
        float scaledPpu = Mathf.Clamp(ppuMult * (10f / 80f), 0.26f, 0.42f);
        return ApplySliced(img, ParchmentPanel, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplyGoldButton(Image img, float ppuMult = 2.0f)
    {
        float scaledPpu = Mathf.Clamp(ppuMult * (6f / 38f), 0.28f, 0.46f);
        return ApplySliced(img, ButtonGold, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplySilverButton(Image img, float ppuMult = 2.0f)
    {
        float scaledPpu = Mathf.Clamp(ppuMult * (6f / 38f), 0.28f, 0.46f);
        return ApplySliced(img, ButtonSilver, Color.white, scaledPpu, disableOutline: true);
    }

    public static bool ApplyWoodButton(Image img, float ppuMult = 2.0f)
    {
        // Warm bronze tint over dark-iron button sprite for secondary medieval utility buttons
        float scaledPpu = Mathf.Clamp(ppuMult * (6f / 38f), 0.28f, 0.46f);
        return ApplySliced(img, ButtonSilver, new Color32(0xEB, 0xD7, 0xBD, 0xFF), scaledPpu, disableOutline: true);
    }

    public static bool ApplyGoldRibbon(Image img, float ppuMult = 1.8f)
    {
        float scaledPpu = Mathf.Clamp(ppuMult * (6f / 34f), 0.30f, 0.50f);
        return ApplySliced(img, RibbonGold, Color.white, scaledPpu, disableOutline: true);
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

    private static Sprite LoadSliced(string assetName, Vector4 border)
    {
        var tex = Resources.Load<Texture2D>(BasePath + assetName);
        if (tex == null) return null;

        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;

        // Clamp borders safely to texture dimensions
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

    private static Sprite LoadSimple(string assetName)
    {
        var tex = Resources.Load<Texture2D>(BasePath + assetName);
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
