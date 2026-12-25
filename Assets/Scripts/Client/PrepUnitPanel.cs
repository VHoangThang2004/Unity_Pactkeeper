using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Battle prep: the bottom bar for one unit. It is a copy of the battle's bottom bar (unit info + skill bar) without its battle scripts,
/// filled from the saved loadout. Click a slot to pick another skill or item (saved at once), right-click to read it on the rule card.
/// </summary>
public class PrepUnitPanel : MonoBehaviour
{
    private const float Pixel = 6f, Tile = 76f, VisibleTiles = 7f; // portrait: UI units per art pixel, as in the battle
    private static readonly Color Gold = new Color32(0xEE, 0xC0, 0x44, 255), Cream = new Color32(0xFF, 0xE9, 0xB0, 255),
        BadgeFill = new Color32(0x24, 0x18, 0x12, 255), BadgeEdge = new Color32(0x7A, 0x54, 0x26, 255);

    private UnitLoadoutStore store;
    private ClientScene scene;
    private WeaponDefinitionRegistry weapons;
    private TrinketDefinitionRegistry trinkets;

    private string ownedUnitId;
    private UnitSlot? picking;
    private readonly Dictionary<UnitSlot, Image> icons = new();
    private Image passiveIcon, portrait, rim, wood;
    private BarType bars;
    private Sprite slotFrame;
    private UnitBar hpBar;
    private SkillPointBar spBar;
    private TextMeshProUGUI nameText, hpText, spText, stepsText, actionText;
    private RectTransform picker;

    private OwnedUnitDto Unit => store.data.Units.FirstOrDefault(u => u.ownedUnitId == ownedUnitId);

    /// <param name="bar">A rect where the battle's bottom bar is.</param>
    /// <param name="buttonLook">A button to copy for "Units" (back to the list).</param>
    public static PrepUnitPanel Create(RectTransform bar, RectTransform battleBar, Button buttonLook, ClientScene scene,
        WeaponDefinitionRegistry weapons, TrinketDefinitionRegistry trinkets, Action back)
    {
        var panel = UIBuild.Fill("PrepUnitPanel", bar).gameObject.AddComponent<PrepUnitPanel>();
        (panel.scene, panel.weapons, panel.trinkets) = (scene, weapons, trinkets);
        panel.Build(battleBar, buttonLook, back);
        return panel;
    }

    private void OnDestroy()
    {
        if (store != null) store.Changed -= Draw;
    }

    public void Show(string ownedUnitId, UnitLoadoutStore from, bool enemy)
    {
        if (store != from)
        {
            if (store != null) store.Changed -= Draw;
            store = from;
            store.Changed += Draw;
        }
        bars = enemy ? BarType.EnemyHP : BarType.AllyHP;
        rim.color = enemy ? new Color32(0xFF, 0x50, 0x5C, 255) : new Color32(0x4F, 0xB8, 0xFF, 255);
        this.ownedUnitId = ownedUnitId;
        picking = null;
        gameObject.SetActive(true);
        Draw();
    }

    // -------------------------------------------------------
    // Build
    // -------------------------------------------------------

    private void Build(RectTransform battleBar, Button buttonLook, Action back)
    {
        // Copied while inactive, so the battle scripts on the copy never wake up; they are removed before it is shown
        RectTransform holder = UIBuild.Fill("Holder", transform);
        holder.gameObject.SetActive(false);
        var copy = (RectTransform)Instantiate(battleBar.gameObject, holder, false).transform;
        (copy.anchorMin, copy.anchorMax, copy.offsetMin, copy.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        copy.gameObject.SetActive(true); // the battle turns its bar off outside a turn, the copy came with that

        foreach (SkillSlotUI slot in copy.GetComponentsInChildren<SkillSlotUI>(true))
        {
            Image icon = slot.GetComponent<Image>();
            SkillSlotUI.SkillSlotType type = slot.SlotType;
            var click = slot.GetComponent<ExtendedButton>();
            DestroyImmediate(slot);
            if (type == SkillSlotUI.SkillSlotType.UniquePassive)
            {
                passiveIcon = icon;
                if (click != null) Rewire(click, () => Inspect(null), () => Inspect(null));
                continue;
            }
            UnitSlot unitSlot = type switch
            {
                SkillSlotUI.SkillSlotType.Weapon => UnitSlot.Weapon,
                SkillSlotUI.SkillSlotType.Trinket => UnitSlot.Trinket,
                SkillSlotUI.SkillSlotType.Movement => UnitSlot.Movement,
                _ => UnitSlot.ClassSkill
            };
            icons[unitSlot] = icon;
            if (click != null) Rewire(click, () => TogglePicker(unitSlot), () => Inspect(unitSlot));
            foreach (Transform part in icon.transform.parent) // battle badges and SP cost: only the frame and the icon stay
                if (part != icon.transform && !part.name.StartsWith("Frame")) part.gameObject.SetActive(false);
        }
        foreach (var info in copy.GetComponentsInChildren<UnitInfoPanel>(true)) DestroyImmediate(info);
        foreach (var target in copy.GetComponentsInChildren<TutorialTarget>(true)) DestroyImmediate(target); // the battle's own stay the tutorial's
        foreach (var tip in copy.GetComponentsInChildren<UIHoverTooltipTrigger>(true)) DestroyImmediate(tip);
        foreach (var button in copy.GetComponentsInChildren<Button>(true)) button.onClick = new Button.ButtonClickedEvent();

        Transform content = copy.Find("CharacterInfoPanel/Content");
        portrait = content.Find("Portrait").GetComponentsInChildren<Image>(true).First(i => i.name == "Unit");
        rim = content.Find("Portrait/Rim").GetComponent<Image>();
        nameText = content.Find("Name").GetComponent<TextMeshProUGUI>();
        hpText = content.Find("HpText").GetComponent<TextMeshProUGUI>();
        spText = content.Find("SpText").GetComponent<TextMeshProUGUI>();
        stepsText = content.Find("StepsText").GetComponent<TextMeshProUGUI>();
        actionText = content.Find("ActionText").GetComponent<TextMeshProUGUI>();
        hpBar = content.GetComponentInChildren<UnitBar>(true);
        spBar = content.GetComponentInChildren<SkillPointBar>(true);
        content.Find("StepPlate").gameObject.SetActive(false); // turn state: nothing to show before the battle
        wood = copy.Find("CharacterInfoPanel/Wood").GetComponent<Image>();
        slotFrame = copy.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.name.StartsWith("Frame_for"))?.sprite;
        holder.gameObject.SetActive(true);

        // "Units", on the bar's top edge above the portrait, in the battle's button look
        var backButton = Instantiate(buttonLook.gameObject, transform, false).GetComponent<Button>();
        backButton.name = "Units";
        backButton.onClick = new Button.ButtonClickedEvent();
        backButton.onClick.AddListener(() => back());
        backButton.interactable = true;
        var backRect = (RectTransform)backButton.transform;
        (backRect.anchorMin, backRect.anchorMax, backRect.pivot) = (new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f));
        (backRect.anchoredPosition, backRect.sizeDelta) = (new Vector2(24f, -6f), new Vector2(150f, 64f));
        backButton.GetComponentInChildren<TMP_Text>().text = "< Units";

        picker = UIBuild.Rect("Picker", transform, 0, -90, 10, 90);
    }

    private static void Rewire(ExtendedButton click, UnityAction left, UnityAction right)
    {
        click.onLeftClick = new UnityEvent();
        click.onRightClick = new UnityEvent();
        click.onHold = new UnityEvent();
        click.onLeftClick.AddListener(left);
        click.onRightClick.AddListener(right);
    }

    // -------------------------------------------------------
    // Draw
    // -------------------------------------------------------

    private void Draw()
    {
        OwnedUnitDto unit = Unit;
        if (unit == null || !gameObject.activeSelf) return;
        int uId = unit.unitDefinitionUId;

        ShowPortrait(scene.unitPrefabRegistry.Get(uId));
        string classes = unit.unlockedClassIds == null ? "" : string.Join(" · ", unit.unlockedClassIds.Select(CombatTooltipBuilder.GetClassNameById));
        nameText.text = $"{scene.unitPrefabRegistry.GetName(uId)} <size=24><alpha=#BF>{classes}";
        UnitGradeStatsDto s = store.data.Stats(uId);
        hpBar.Init(s.maxHP, bars);
        hpBar.UpdateValue(s.maxHP, s.maxHP);
        spBar.Show(0, s.maxSkillPoint, -1, 1); // every unit starts without SP
        hpText.text = $"{s.maxHP} {Small(s.maxHP)}";
        spText.text = $"0 {Small(s.maxSkillPoint)}";
        stepsText.text = $"Speed <color=#FFE9B0>{s.speed}</color>";
        actionText.text = $"Dmg <color=#FFE9B0>{s.damageMultiplier}%</color>  Def <color=#FFE9B0>{s.damageReduction}%</color>";

        foreach (var (slot, icon) in icons)
            SetIcon(icon, Icon(store.data.Equipped(unit, slot)));
        SetIcon(passiveIcon, Passive(uId)?.icon);
        DrawPicker(unit);
    }

    private static string Small(int max) => $"<size=24><alpha=#BF>/ {max}";

    // The unit standing on the portrait's ground, as the battle shows it (same numbers as UnitInfoPanel)
    private void ShowPortrait(GameObject prefab)
    {
        var unit = prefab != null ? prefab.GetComponent<ClientUnit>() : null;
        SpriteRenderer body = unit != null && unit.UnitAnimator != null ? unit.UnitAnimator.GetComponent<SpriteRenderer>() : null;
        portrait.enabled = body != null && body.sprite != null;
        if (!portrait.enabled) return;
        Sprite sprite = body.sprite;
        Vector3 place = body.transform.localPosition, scale = body.transform.localScale;
        float feet = ClientUnit.FeetY / unit.transform.localScale.y;
        portrait.sprite = sprite;
        portrait.rectTransform.sizeDelta = sprite.rect.size * Pixel;
        portrait.rectTransform.pivot = sprite.pivot / sprite.rect.size;
        portrait.rectTransform.localScale = Vector3.one;
        portrait.rectTransform.anchoredPosition = new Vector2(place.x / scale.x, (place.y - feet) / scale.y) * (sprite.pixelsPerUnit * Pixel);
    }

    private static void SetIcon(Image icon, Sprite sprite)
    {
        if (icon == null) return;
        icon.sprite = sprite;
        icon.color = sprite != null ? Color.white : new Color(1f, 1f, 1f, 0f);
    }

    // A wood strip above the clicked slot; more than fit scroll sideways with the wheel
    private void DrawPicker(OwnedUnitDto unit)
    {
        UIBuild.Clear(picker);
        if (picking == null) return;
        UnitSlot slot = picking.Value;
        List<UnitOption> options = store.data.Options(unit, slot);
        UnitOption equipped = store.data.Equipped(unit, slot);
        if (equipped != null) options.Insert(0, null); // "Take off"

        var self = (RectTransform)transform;
        float width = 28f + Mathf.Clamp(options.Count, 3, VisibleTiles) * Tile;
        float x = self.InverseTransformPoint(icons[slot].rectTransform.position).x + self.rect.width / 2f - width / 2f;
        picker.anchoredPosition = new Vector2(Mathf.Clamp(x, 0f, self.rect.width - width), 92f);
        picker.sizeDelta = new Vector2(width, 96f);

        Image back = UIBuild.Fill("Wood", picker).gameObject.AddComponent<Image>();
        (back.sprite, back.type, back.pixelsPerUnitMultiplier, back.color) = (wood.sprite, wood.type, wood.pixelsPerUnitMultiplier, wood.color);

        if (options.Count == 0)
        {
            UIBuild.Text("None", picker, 14, 0, width - 28, 96, "Nothing to choose", 22, Cream, TextAlignmentOptions.Center);
            return;
        }

        RectTransform view = UIBuild.Rect("View", picker, 14, 10, width - 28, 76);
        view.gameObject.AddComponent<RectMask2D>();
        view.gameObject.AddComponent<Image>().color = Color.clear; // catches the wheel between the tiles
        RectTransform row = UIBuild.Rect("Row", view, 0, 0, options.Count * Tile, 76);
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        (scroll.content, scroll.viewport, scroll.vertical, scroll.movementType) = (row, view, false, ScrollRect.MovementType.Clamped);
        scroll.scrollSensitivity = -12f; // wheel down = to the right, as on the unit config screen

        // Above the strip, shown while pointing at an item a teammate wears
        TextMeshProUGUI note = UIBuild.Text("Note", picker, 0, -40, Mathf.Max(width, 560f), 36, "", 22, Gold, TextAlignmentOptions.BottomLeft);
        note.raycastTarget = false;

        for (int i = 0; i < options.Count; i++)
        {
            UnitOption option = options[i];
            bool on = option != null && option.id == equipped?.id;
            RectTransform tile = UIBuild.Rect(option == null ? "Take off" : "Option", row, i * Tile + 2, 2, 72, 72);
            Image frame = UIBuild.Picture(tile, slotFrame);
            frame.color = on ? Gold : Color.white;
            UIBuild.Button(frame, () => Equip(slot, option));
            if (option == null) UIBuild.Text("Label", tile, 4, 4, 64, 64, "Take off", 17, Cream, TextAlignmentOptions.Center);
            if (option == null) continue;
            UIBuild.Picture(UIBuild.Fill("Icon", tile, 9), Icon(option), true).raycastTarget = false;

            // A teammate wears it now: their face in the corner, and a warning while pointing at it
            OwnedUnitDto owner = store.data.OtherOwner(unit, option);
            if (owner == null) continue;
            Image who = UIBuild.Box("NowOn", tile, 42, 42, 30, 30, BadgeFill, BadgeEdge, 1);
            GameObject prefab = scene.unitPrefabRegistry.Get(owner.unitDefinitionUId);
            UIBuild.Picture(UIBuild.Fill("Unit", who.transform, 1), prefab != null ? prefab.GetComponent<ClientUnit>()?.unitImg : null, true);
            foreach (Graphic part in who.GetComponentsInChildren<Graphic>()) part.raycastTarget = false; // clicks go to the tile
            string warning = $"Worn by {scene.unitPrefabRegistry.GetName(owner.unitDefinitionUId)}: picking it takes it off them";
            frame.gameObject.AddComponent<PointerOver>().changed = over => note.text = over ? warning : "";
        }
        if (equipped != null) // start with the equipped one in view
            row.anchoredPosition = new Vector2(-Mathf.Clamp((options.FindIndex(o => o?.id == equipped.id) - 2) * Tile, 0f, Mathf.Max(0f, row.sizeDelta.x - view.sizeDelta.x)), row.anchoredPosition.y);
    }

    // -------------------------------------------------------
    // Input
    // -------------------------------------------------------

    private void TogglePicker(UnitSlot slot)
    {
        if (store.ReadOnly) // nothing to choose: a click reads it
        {
            Inspect(slot);
            return;
        }
        picking = picking == slot ? null : slot;
        Draw();
    }

    private void Equip(UnitSlot slot, UnitOption option)
    {
        OwnedUnitDto unit = Unit;
        picking = null;
        if (unit != null && option?.id != store.data.Equipped(unit, slot)?.id)
        {
            store.Equip(unit, slot, option);
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(option == null ? UISfxType.Unequip : UISfxType.Equip);
        }
        Draw();
    }

    /// <param name="slot">Null = the passive.</param>
    private void Inspect(UnitSlot? slot)
    {
        OwnedUnitDto unit = Unit;
        if (unit == null) return;
        SkillDefinition skill = slot == null ? Passive(unit.unitDefinitionUId) : Skill(store.data.Equipped(unit, slot.Value));
        if (skill == null)
        {
            CombatActionNoticeUI.Show("No skill equipped", CombatNoticeTone.Warning);
            return;
        }
        scene.InspectCard.ShowSkill(skill);
    }

    /// <summary>The unit the rule card fills its numbers in for.</summary>
    public UnitData ShownUnitData()
    {
        OwnedUnitDto unit = Unit;
        UnitGradeStatsDto s = unit != null ? store.data.Stats(unit.unitDefinitionUId) : new UnitGradeStatsDto();
        return new UnitData { MaxHP = s.maxHP, MaxSkillPoint = s.maxSkillPoint, Speed = s.speed, DamageMultiplier = s.damageMultiplier, DamageReduction = s.damageReduction };
    }

    // -------------------------------------------------------
    // Lookups
    // -------------------------------------------------------

    private SkillDefinition Skill(UnitOption option) =>
        option != null && scene.skillLibrary.Exists(option.skillId) ? scene.skillLibrary.Get(option.skillId) : null;

    private SkillDefinition Passive(int uId)
    {
        int id = store.data.Definition(uId)?.passiveSkillId ?? -1;
        return scene.skillLibrary.Exists(id) ? scene.skillLibrary.Get(id) : null;
    }

    private Sprite Icon(UnitOption option)
    {
        if (option == null) return null;
        if (option.slot == UnitSlot.Weapon && !store.ReadOnly) return weapons.GetIcon(option.definitionId);
        if (option.slot == UnitSlot.Trinket) return trinkets.GetIcon(option.definitionId);
        return Skill(option)?.icon;
    }
}
