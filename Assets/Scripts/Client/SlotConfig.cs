using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.VisualScripting;
using System.Linq;

public class SlotConfig : MonoBehaviour
{
    public enum SlotType { MovementSkill, ClassSkill, Weapon, Trinket }

    [Header("Slot Display")]
    [SerializeField] private Image slotIcon;
    [SerializeField] private TextMeshProUGUI slotNameText;
    [SerializeField] private GameObject emptyIndicator;

    [Header("Description Panel")]
    [SerializeField] private GameObject descriptionPanel;
    [SerializeField] private Transform ContentContainer;

    [SerializeField] private TextMeshProUGUI ItemNameText;
    [SerializeField] private TextMeshProUGUI ItemDesctext;
    [SerializeField] private TextMeshProUGUI SkillNameText;
    [SerializeField] private TextMeshProUGUI SkillDescText;

    [SerializeField] private TextMeshProUGUI TargetPatternType;
    [SerializeField] private PatternInfo TargetPatternInfo;
    [SerializeField] private TextMeshProUGUI AoePatternType;
    [SerializeField] private PatternInfo AoePatternInfo;


    [Header("Select Options Panel")]
    [SerializeField] private GameObject selectOptionsPanel;
    [SerializeField] private Transform optionsContainer;
    [SerializeField] private GameObject optionItemPrefab;

    private UnitConfigManager manager;
    private SlotType slotType;
    private bool _isPrimaryTutorialSlot;
    private readonly System.Collections.Generic.List<OptionItem> _spawnedOptions = new();

    public SlotType Type => slotType;
    public GameObject DescriptionPanel => descriptionPanel;
    public GameObject SelectOptionsPanel => selectOptionsPanel;
    public Transform OptionsContainer => optionsContainer;

    public bool HasEquippedItem()
    {
        if (manager?.CurrentUnit == null || manager.CurrentUnitDataWithUnlockedClass == null)
            return false;

        return slotType switch
        {
            SlotType.MovementSkill => manager.CurrentUnitDataWithUnlockedClass.equippedMovementSkillId != -1,
            SlotType.ClassSkill => manager.CurrentUnitDataWithUnlockedClass.equippedClassSkillId != -1,
            SlotType.Weapon => !string.IsNullOrEmpty(manager.CurrentUnitDataWithUnlockedClass.equippedOwnedWeaponId) &&
                               manager.CurrentUnit.equippedWeapon != null &&
                               manager.CurrentUnit.equippedWeapon.definitionId > 0,
            SlotType.Trinket => !string.IsNullOrEmpty(manager.CurrentUnitDataWithUnlockedClass.equippedOwnedTrinketId) &&
                                manager.CurrentUnit.equippedTrinket != null &&
                                manager.CurrentUnit.equippedTrinket.definitionId > 0,
            _ => false
        };
    }

    public void SetPrimaryTutorialSlot(bool isPrimary)
    {
        _isPrimaryTutorialSlot = isPrimary;
        if (_isPrimaryTutorialSlot)
        {
            BindSlotActionTutorialTargets();
            BindOptionTutorialTargets();
        }
    }

    private void BindSlotActionTutorialTargets()
    {
        Button slotBtn = FindButtonCallingMethod("OnClickSlot");
        if (slotBtn != null)
            AttachTutorialTarget(slotBtn.gameObject, "UC_SLOT", slotType == SlotType.Weapon ? "WSLOT" : "TSLOT");

        Button changeBtn = FindButtonCallingMethod("OnClickChange");
        if (changeBtn != null)
            AttachTutorialTarget(changeBtn.gameObject, "UC_BTN_CHANGE");

        Button unequipBtn = FindButtonCallingMethod("OnClickUnequip");
        if (unequipBtn != null)
            AttachTutorialTarget(unequipBtn.gameObject, "UC_BTN_UNEQUIP");
    }

    private void BindOptionTutorialTargets()
    {
        if (!_isPrimaryTutorialSlot)
            return;

        OptionItem firstAvailable = null;
        OptionItem secondAvailable = null;
        OptionItem unequipItem = null;

        for (int i = 0; i < _spawnedOptions.Count; i++)
        {
            var opt = _spawnedOptions[i];
            if (opt == null) continue;

            if (opt.IsUnequipOption)
            {
                unequipItem = opt;
                continue;
            }

            if (!opt.IsCurrentlyEquipped)
            {
                if (firstAvailable == null)
                    firstAvailable = opt;
                else if (secondAvailable == null)
                    secondAvailable = opt;
            }
        }

        if (firstAvailable != null)
        {
            GameObject targetGo = firstAvailable.EquipButton != null ? firstAvailable.EquipButton.gameObject : firstAvailable.gameObject;
            if (secondAvailable != null)
            {
                AttachTutorialTarget(targetGo, "UC_OPT_AVAILABLE", "UC_OPT_1");
                GameObject targetGo2 = secondAvailable.EquipButton != null ? secondAvailable.EquipButton.gameObject : secondAvailable.gameObject;
                AttachTutorialTarget(targetGo2, "UC_OPT_2");
            }
            else
            {
                AttachTutorialTarget(targetGo, "UC_OPT_AVAILABLE", "UC_OPT_1", "UC_OPT_2");
            }
        }

        if (unequipItem != null)
        {
            GameObject unequipGo = unequipItem.EquipButton != null ? unequipItem.EquipButton.gameObject : unequipItem.gameObject;
            AttachTutorialTarget(unequipGo, "UC_OPT_UNEQUIP");
        }
    }

    private Button FindButtonCallingMethod(string methodName)
    {
        var allButtons = FindObjectsByType<Button>(FindObjectsInactive.Include);
        foreach (var btn in allButtons)
        {
            if (btn == null) continue;
            int count = btn.onClick.GetPersistentEventCount();
            for (int i = 0; i < count; i++)
            {
                if (btn.onClick.GetPersistentTarget(i) == this &&
                    btn.onClick.GetPersistentMethodName(i) == methodName)
                {
                    return btn;
                }
            }
        }
        return null;
    }

    private static void AttachTutorialTarget(GameObject go, string primaryId, params string[] aliasIds)
    {
        if (go == null || string.IsNullOrEmpty(primaryId)) return;
        var tt = go.GetComponent<TutorialTarget>();
        if (tt == null)
            tt = go.AddComponent<TutorialTarget>();
        TutorialTargetRegistry.Unregister(primaryId, tt);
        if (aliasIds != null)
        {
            for (int i = 0; i < aliasIds.Length; i++)
            {
                if (!string.IsNullOrEmpty(aliasIds[i]))
                    TutorialTargetRegistry.Unregister(aliasIds[i], tt);
            }
        }
        tt.Configure(primaryId, aliasIds);
    }

    public void Init(UnitConfigManager mgr, SlotType type)
    {
        manager = mgr;
        slotType = type;
        ApplyPlankAndParchmentTypography();
        Refresh();
    }

    private void ApplyPlankAndParchmentTypography()
    {
        // 1. Hanging wooden plank label: warm cream #FFF3D6 with crisp dark #18110C outline
        if (slotNameText != null)
        {
            slotNameText.font = TMP_Settings.defaultFontAsset;
            slotNameText.color = UnitConfigPolishUI.WarmCreamColor;
            slotNameText.fontStyle = FontStyles.Bold;
            Material mat = manager?.PolishUI != null ? manager.PolishUI.GetOrCreateDarkOutlineMaterial(slotNameText) : null;
            if (mat != null)
                slotNameText.fontMaterial = mat;
        }

        // 2. Parchment detail panel titles -> deep crimson #6E1D1D, body -> dark ink brown #2B1B12
        StyleParchmentTitle(ItemNameText);
        StyleParchmentTitle(SkillNameText);
        StyleParchmentTitle(TargetPatternType);
        StyleParchmentTitle(AoePatternType);
        StyleParchmentBody(ItemDesctext);
        StyleParchmentBody(SkillDescText);

        // 3. Ensure Change / Unequip buttons in DescriptionPanel have crisp readable labels
        if (descriptionPanel != null)
        {
            foreach (var btn in descriptionPanel.GetComponentsInChildren<Button>(true))
            {
                var tmp = btn.GetComponentInChildren<TMP_Text>(true);
                if (tmp != null)
                {
                    tmp.font = TMP_Settings.defaultFontAsset;
                    tmp.color = UnitConfigPolishUI.WarmCreamColor;
                    tmp.fontStyle = FontStyles.Bold;
                }
            }
        }
    }

    private static void StyleParchmentTitle(TMP_Text tmp)
    {
        if (tmp == null) return;
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.color = UnitConfigPolishUI.ParchmentCrimson;
        tmp.fontStyle = FontStyles.Bold;
    }

    private static void StyleParchmentBody(TMP_Text tmp)
    {
        if (tmp == null) return;
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.color = UnitConfigPolishUI.ParchmentInkBrown;
    }

    public void Refresh()
    {
        CloseAll();
        UpdateSlotDisplay();
        AttachEquippedSlotTooltip();
        RebuildOptions();
    }

    private void AttachEquippedSlotTooltip()
    {
        Button slotBtn = FindButtonCallingMethod("OnClickSlot");
        GameObject targetGo = slotBtn != null
            ? slotBtn.gameObject
            : (slotIcon != null ? slotIcon.gameObject : gameObject);
        RectTransform anchor = targetGo != null ? targetGo.transform as RectTransform : null;

        UIHoverTooltipTrigger.Attach(
            targetGo,
            () => EquipmentTooltipBuilder.BuildEquippedSlotTooltip(manager, slotType, anchor),
            delay: 0.15f,
            anchor: anchor);
    }

    // -------------------------------------------------------
    // Slot Display
    // -------------------------------------------------------

    void UpdateSlotDisplay()
    {
        if (manager?.CurrentUnit == null) return;

        bool hasItem = false;
        string name = "";

        switch (slotType)
        {
            case SlotType.MovementSkill:
                hasItem = manager.CurrentUnit.equippedMovementSkillId != -1;
                if (hasItem)
                {
                    var skill = manager.skillLibrary.Get(manager.CurrentUnit.equippedMovementSkillId);
                    if (skill == null)
                    {
                        slotIcon.sprite = emptyIndicator.GetComponent<Image>()?.sprite;
                        name = Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.Empty);
                    }
                    else
                    {
                        name = skill?.skillName ?? $"Skill {manager.CurrentUnit.equippedMovementSkillId}";
                        if (slotIcon != null) slotIcon.sprite = skill?.icon ?? emptyIndicator.GetComponent<Image>()?.sprite;
                    }
                }
                else
                {
                    if (slotIcon != null) slotIcon.sprite = emptyIndicator.GetComponent<Image>()?.sprite;
                    name = Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.Empty);
                }
                break;

            case SlotType.ClassSkill:
                hasItem = manager.CurrentUnit.equippedClassSkillId != -1;
                if (hasItem)
                {
                    var skill = manager.skillLibrary.Get(manager.CurrentUnit.equippedClassSkillId);
                    if (skill == null)
                    {
                        slotIcon.sprite = emptyIndicator.GetComponent<Image>()?.sprite;
                        name = Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.Empty);
                    }
                    else
                    {
                        name = skill?.skillName ?? $"Skill {manager.CurrentUnit.equippedClassSkillId}";
                        if (slotIcon != null) slotIcon.sprite = skill?.icon ?? emptyIndicator.GetComponent<Image>()?.sprite;
                    }
                }
                else
                {
                    if (slotIcon != null) slotIcon.sprite = emptyIndicator.GetComponent<Image>()?.sprite;
                    name = Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.Empty);
                }
                break;

            case SlotType.Weapon:
                hasItem = HasEquippedItem();
                if (hasItem)
                {
                    if (slotIcon != null) slotIcon.sprite = manager.weaponRegistry.GetIcon(manager.CurrentUnit.equippedWeapon.definitionId);
                    var def = manager.WeaponDefinitions.Find(w => w.weaponId == manager.CurrentUnit.equippedWeapon.definitionId);
                    name = def?.name ?? $"Weapon {manager.CurrentUnit.equippedWeapon.definitionId}";
                }
                else
                {
                    if (slotIcon != null) slotIcon.sprite = emptyIndicator.GetComponent<Image>()?.sprite;
                    name = Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.Empty);
                }
                break;

            case SlotType.Trinket:
                hasItem = HasEquippedItem();
                if (hasItem)
                {
                    if (slotIcon != null) slotIcon.sprite = manager.trinketRegistry.GetIcon(manager.CurrentUnit.equippedTrinket.definitionId);
                    var def = manager.TrinketDefinitions.Find(t => t.trinketId == manager.CurrentUnit.equippedTrinket.definitionId);
                    name = def?.name ?? $"Trinket {manager.CurrentUnit.equippedTrinket.definitionId}";
                }
                else
                {
                    if (slotIcon != null) slotIcon.sprite = emptyIndicator.GetComponent<Image>()?.sprite;
                    name = Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.Empty);
                }
                break;
        }

        if (slotNameText != null) slotNameText.text = hasItem ? name : Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.Empty);
        if (emptyIndicator != null) emptyIndicator.SetActive(!hasItem);
    }

    // -------------------------------------------------------
    // Options
    // -------------------------------------------------------

    void RebuildOptions()
    {
        _spawnedOptions.Clear();
        if (optionsContainer == null) return;
        for (int i = optionsContainer.childCount - 1; i >= 0; i--)
        {
            Transform child = optionsContainer.GetChild(i);
            child.SetParent(null, false);
            Destroy(child.gameObject);
        }
        if (manager?.CurrentUnit == null) return;

        switch (slotType)
        {
            case SlotType.MovementSkill:
                foreach (var s in manager.AvailableMovementSkills)
                {
                    var skill = manager.skillLibrary.Get(s.skillId);
                    string name = skill?.skillName ?? $"Skill {s.skillId}";
                    bool equipped = s.skillId == manager.CurrentUnit.equippedMovementSkillId;
                    int id = s.skillId;
                    int cId = s.classId;
                    var badges = BuildSkillOptionBadges(skill, equipped, false);
                    SpawnOption(name, equipped, false, skill?.icon ?? emptyIndicator.GetComponent<Image>()?.sprite,
                        () => manager.StartCoroutine(manager.PatchMovementSkill(id)),
                        () => EquipmentTooltipBuilder.BuildSkillOptionTooltip(manager, id, cId, equipped),
                        badges,
                        null,
                        null);
                }
                if (manager.CurrentUnit.equippedMovementSkillId != -1)
                    SpawnUnequipOption(() => manager.StartCoroutine(manager.PatchMovementSkill(-1)));
                break;

            case SlotType.ClassSkill:
                foreach (var s in manager.AvailableClassSkills)
                {
                    var skill = manager.skillLibrary.Get(s.skillId);
                    string name = skill?.skillName ?? $"Skill {s.skillId}";
                    bool equipped = s.skillId == manager.CurrentUnit.equippedClassSkillId;
                    int id = s.skillId;
                    int cId = s.classId;
                    var badges = BuildSkillOptionBadges(skill, equipped, false);
                    SpawnOption(name, equipped, false, skill?.icon ?? emptyIndicator.GetComponent<Image>()?.sprite,
                        () => manager.StartCoroutine(manager.PatchClassSkill(id)),
                        () => EquipmentTooltipBuilder.BuildSkillOptionTooltip(manager, id, cId, equipped),
                        badges,
                        null,
                        null);
                }
                if (manager.CurrentUnit.equippedClassSkillId != -1)
                    SpawnUnequipOption(() => manager.StartCoroutine(manager.PatchClassSkill(-1)));
                break;

            case SlotType.Weapon:
                foreach (var w in manager.AvailableWeapons)
                {
                    var def = manager.WeaponDefinitions.Find(d => d.weaponId == w.weaponDefinitionId);
                    string name = def?.name ?? $"Weapon {w.weaponDefinitionId}";
                    bool isThisUnit = w.ownedWeaponId == manager.CurrentUnitDataWithUnlockedClass.equippedOwnedWeaponId;
                    bool equippedByOther = w.isEquipped && !isThisUnit;
                    string id = w.ownedWeaponId;
                    WeaponDefinitionDto capturedDef = def;
                    SkillDefinition grantedSkill = def != null && def.skillId > 0 ? manager.skillLibrary.Get(def.skillId) : null;
                    var badges = BuildEquipmentOptionBadges(def?.statModifiers, grantedSkill, isThisUnit, equippedByOther);
                    SpawnOption(name, isThisUnit, equippedByOther, manager.weaponRegistry.GetIcon(w.weaponDefinitionId) ?? emptyIndicator.GetComponent<Image>()?.sprite,
                        () => manager.StartCoroutine(manager.PatchWeapon(id)),
                        () => EquipmentTooltipBuilder.BuildWeaponOptionTooltip(manager, capturedDef, isThisUnit, equippedByOther),
                        badges,
                        () => manager?.PreviewEquipmentDelta(SlotType.Weapon, capturedDef?.statModifiers),
                        () => manager?.ClearStatPreview());
                }
                if (HasEquippedItem())
                    SpawnUnequipOption(() => manager.StartCoroutine(manager.PatchWeapon(string.Empty)));
                break;

            case SlotType.Trinket:
                foreach (var t in manager.AvailableTrinkets)
                {
                    var def = manager.TrinketDefinitions.Find(d => d.trinketId == t.trinketDefinitionId);
                    string name = def?.name ?? $"Trinket {t.trinketDefinitionId}";
                    string tId = t.ownedTrinketId;
                    bool isThisUnit = tId == manager.CurrentUnitDataWithUnlockedClass.equippedOwnedTrinketId;
                    bool equippedByOther = t.isEquipped && !isThisUnit;
                    TrinketDefinitionDto capturedDef = def;
                    SkillDefinition grantedSkill = def != null && def.skillId > 0 ? manager.skillLibrary.Get(def.skillId) : null;
                    var badges = BuildEquipmentOptionBadges(def?.statModifiers, grantedSkill, isThisUnit, equippedByOther);
                    SpawnOption(name, isThisUnit, equippedByOther, manager.trinketRegistry.GetIcon(t.trinketDefinitionId) ?? emptyIndicator.GetComponent<Image>()?.sprite,
                        () => manager.StartCoroutine(manager.PatchTrinket(tId)),
                        () => EquipmentTooltipBuilder.BuildTrinketOptionTooltip(manager, capturedDef, isThisUnit, equippedByOther),
                        badges,
                        () => manager?.PreviewEquipmentDelta(SlotType.Trinket, capturedDef?.statModifiers),
                        () => manager?.ClearStatPreview());
                }
                if (HasEquippedItem())
                    SpawnUnequipOption(() => manager.StartCoroutine(manager.PatchTrinket(string.Empty)));
                break;
        }

        if (_isPrimaryTutorialSlot)
        {
            BindSlotActionTutorialTargets();
            BindOptionTutorialTargets();
        }
    }

    void SpawnOption(
        string name,
        bool isEquipped,
        bool equippedByOther,
        Sprite icon,
        Action onEquip,
        Func<TooltipData> tooltipProvider = null,
        System.Collections.Generic.List<OptionBadgeSpec> badges = null,
        Action onHoverEnter = null,
        Action onHoverExit = null)
    {
        var go = Instantiate(optionItemPrefab, optionsContainer);
        var opt = go.GetComponent<OptionItem>();
        if (opt != null)
        {
            opt.Setup(name, isEquipped, equippedByOther, icon, () =>
            {
                manager?.ClearStatPreview();
                CloseAll();
                onEquip();
            });
            opt.ConfigureInlineBadgesAndPreview(badges, onHoverEnter, onHoverExit);
            if (tooltipProvider != null)
            {
                GameObject hoverTarget = opt.EquipButton != null ? opt.EquipButton.gameObject : opt.gameObject;
                UIHoverTooltipTrigger.Attach(hoverTarget, tooltipProvider, delay: 0.15f);
            }
            _spawnedOptions.Add(opt);
        }
    }

    void SpawnUnequipOption(Action onUnequip)
    {
        var go = Instantiate(optionItemPrefab, optionsContainer);
        var opt = go.GetComponent<OptionItem>();
        if (opt != null)
        {
            opt.Setup("Unequip", false, false, emptyIndicator.GetComponent<Image>()?.sprite, () =>
            {
                manager?.ClearStatPreview();
                CloseAll();
                onUnequip();
            }, true);

            bool isEquipSlot = slotType == SlotType.Weapon || slotType == SlotType.Trinket;
            var badges = new System.Collections.Generic.List<OptionBadgeSpec>
            {
                new OptionBadgeSpec
                {
                    Text = "CLEAR SLOT",
                    BgColor = new Color32(0x36, 0x1A, 0x16, 0xEE),
                    TextColor = new Color32(0xFF, 0xB8, 0xA8, 0xFF),
                    BorderColor = new Color32(0xD9, 0x43, 0x43, 0xCC)
                }
            };
            opt.ConfigureInlineBadgesAndPreview(
                badges,
                isEquipSlot ? () => manager?.PreviewEquipmentDelta(slotType, null) : (Action)null,
                isEquipSlot ? () => manager?.ClearStatPreview() : (Action)null);

            GameObject hoverTarget = opt.EquipButton != null ? opt.EquipButton.gameObject : opt.gameObject;
            UIHoverTooltipTrigger.Attach(
                hoverTarget,
                () => EquipmentTooltipBuilder.BuildUnequipOptionTooltip(manager, slotType),
                delay: 0.15f);
            _spawnedOptions.Add(opt);
        }
    }

    private System.Collections.Generic.List<OptionBadgeSpec> BuildSkillOptionBadges(SkillDefinition skill, bool isEquipped, bool equippedByOther)
    {
        var list = new System.Collections.Generic.List<OptionBadgeSpec>(3);
        if (isEquipped)
            list.Add(MakeEquippedBadge());
        else if (equippedByOther)
            list.Add(MakeInUseBadge());

        if (skill != null)
        {
            AddSkillTimingBadge(list, skill);
            list.Add(new OptionBadgeSpec
            {
                Text = $"{skill.skillPointCost} SP",
                BgColor = new Color32(0x16, 0x20, 0x2C, 0xEC),
                TextColor = new Color32(0x9C, 0xD8, 0xFF, 0xFF),
                BorderColor = new Color32(0x4C, 0xA6, 0xE0, 0xB8)
            });
        }
        return list;
    }

    private System.Collections.Generic.List<OptionBadgeSpec> BuildEquipmentOptionBadges(
        EquipmentStatModifiersDto mods, SkillDefinition grantedSkill, bool isEquipped, bool equippedByOther)
    {
        var list = new System.Collections.Generic.List<OptionBadgeSpec>(4);
        if (isEquipped)
            list.Add(MakeEquippedBadge());
        else if (equippedByOther)
            list.Add(MakeInUseBadge());

        if (mods != null)
        {
            TryAddStatBadge(list, mods.maxHP, "HP", "");
            TryAddStatBadge(list, mods.speed, "SPD", "");
            TryAddStatBadge(list, mods.maxSkillPoint, "SP", "");
            TryAddStatBadge(list, mods.damageMultiplier, "DMG", "%");
            TryAddStatBadge(list, mods.damageReduction, "DEF", "%");
        }

        if (grantedSkill != null && list.Count < 4)
            AddSkillTimingBadge(list, grantedSkill);

        return list;
    }

    private void AddSkillTimingBadge(System.Collections.Generic.List<OptionBadgeSpec> list, SkillDefinition skill)
    {
        if (skill == null || skill.effectIds == null || skill.effectIds.Length == 0 || manager?.effectRegistry == null)
            return;
        if (!manager.effectRegistry.Exists(skill.effectIds[0]))
            return;

        var eff = manager.effectRegistry.Get(skill.effectIds[0]);
        if (eff == null) return;

        switch (eff.InstantType)
        {
            case InstantType.Instant:
                list.Add(new OptionBadgeSpec
                {
                    Text = "INSTANT",
                    BgColor = new Color32(0x0F, 0x24, 0x22, 0xF0),
                    TextColor = new Color32(0x4E, 0xE2, 0xC0, 0xFF), // #4EE2C0 cyan
                    BorderColor = new Color32(0x4E, 0xE2, 0xC0, 0xCC)
                });
                break;
            case InstantType.NonInstant:
                list.Add(new OptionBadgeSpec
                {
                    Text = "DELAYED",
                    BgColor = new Color32(0x2B, 0x1D, 0x0E, 0xF0),
                    TextColor = new Color32(0xF5, 0xA6, 0x23, 0xFF), // #F5A623 amber
                    BorderColor = new Color32(0xF5, 0xA6, 0x23, 0xCC)
                });
                break;
            case InstantType.HalfInstant:
                list.Add(new OptionBadgeSpec
                {
                    Text = "HALF",
                    BgColor = new Color32(0x14, 0x22, 0x33, 0xF0),
                    TextColor = new Color32(0x7C, 0xC4, 0xFA, 0xFF),
                    BorderColor = new Color32(0x7C, 0xC4, 0xFA, 0xCC)
                });
                break;
        }
    }

    private static void TryAddStatBadge(System.Collections.Generic.List<OptionBadgeSpec> list, int val, string label, string suffix)
    {
        if (val == 0 || list.Count >= 4) return;
        bool pos = val > 0;
        list.Add(new OptionBadgeSpec
        {
            Text = $"{(pos ? "+" : "")}{val}{suffix} {label}",
            BgColor = pos ? new Color32(0x13, 0x2E, 0x1E, 0xF0) : new Color32(0x33, 0x16, 0x16, 0xF0),
            TextColor = pos ? new Color32(0x6D, 0xE3, 0x94, 0xFF) : new Color32(0xFF, 0x80, 0x80, 0xFF),
            BorderColor = pos ? new Color32(0x2E, 0x8B, 0x57, 0xE0) : new Color32(0xD9, 0x43, 0x43, 0xE0)
        });
    }

    private static OptionBadgeSpec MakeEquippedBadge() => new OptionBadgeSpec
    {
        Text = "EQUIPPED",
        BgColor = new Color32(0x18, 0x44, 0x27, 0xF5),
        TextColor = new Color32(0xE8, 0xFF, 0xB8, 0xFF),
        BorderColor = new Color32(0x76, 0xE6, 0x93, 0xFF)
    };

    private static OptionBadgeSpec MakeInUseBadge() => new OptionBadgeSpec
    {
        Text = "IN USE",
        BgColor = new Color32(0x2E, 0x25, 0x1A, 0xF0),
        TextColor = new Color32(0xE0, 0xC4, 0x8E, 0xFF),
        BorderColor = new Color32(0xA6, 0x85, 0x4E, 0xCC)
    };

    // -------------------------------------------------------
    // Panel Control
    // -------------------------------------------------------

    public void CloseAll()
    {
        manager?.ClearStatPreview();
        descriptionPanel?.SetActive(false);
        selectOptionsPanel?.SetActive(false);
    }

    public void OnClickSlot()
    {
        if (manager?.CurrentUnit == null) return;
        manager.OnClickCloseAll();
        if (ContentContainer != null)
            ContentContainer.localPosition = new Vector3(ContentContainer.localPosition.x, 0f, ContentContainer.localPosition.z);

        bool hasItem = slotType switch
        {
            SlotType.MovementSkill => manager.CurrentUnitDataWithUnlockedClass.equippedMovementSkillId != -1,
            SlotType.ClassSkill => manager.CurrentUnitDataWithUnlockedClass.equippedClassSkillId != -1,
            SlotType.Weapon => manager.CurrentUnitDataWithUnlockedClass.equippedOwnedWeaponId != null && manager.CurrentUnitDataWithUnlockedClass.equippedOwnedWeaponId != "",
            SlotType.Trinket => manager.CurrentUnitDataWithUnlockedClass.equippedOwnedTrinketId != null && manager.CurrentUnitDataWithUnlockedClass.equippedOwnedTrinketId != "",
            _ => false
        };

        if (hasItem)
        {
            UpdateDescriptionPanel();
            descriptionPanel?.SetActive(true);
        }
        else
            selectOptionsPanel?.SetActive(true);
    }

    void UpdateDescriptionPanel()
    {
        if (ItemNameText == null || SkillDescText == null) return;
        ItemNameText.text = "";
        ItemDesctext.text = "";
        SkillNameText.text = "";
        SkillDescText.text = "";
        switch (slotType)
        {
            case SlotType.MovementSkill:
                {
                    var skill = manager.skillLibrary.Get(manager.CurrentUnit.equippedMovementSkillId);
                    if (skill != null)
                    {
                        UnitData unit = new UnitData
                        {
                            MaxHP = manager.CurrentStats.maxHP,
                            MaxSkillPoint = manager.CurrentStats.maxSkillPoint,
                            Speed = manager.CurrentStats.speed,
                            DamageMultiplier = manager.CurrentStats.damageMultiplier,
                            DamageReduction = manager.CurrentStats.damageReduction
                        };
                        string totalLimit = skill.useLimitTotal > 0 ? skill.useLimitTotal.ToString() : "∞";
                        string instantLimit = skill.useLimitPerInstant > 0 ? skill.useLimitPerInstant.ToString() : "∞";

                        SkillNameText.text = skill?.skillName ?? $"Skill {manager.CurrentUnit.equippedMovementSkillId}";
                        SkillDescText.text = skill.description + " => ";
                        string tptype = skill.isTargetPatternFixed ? "Fixed" : "Flexible";
                        TargetPatternType.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.TargetPatternFormat, tptype);
                        TargetPatternInfo?.Init(skill.targetPattern.cells.ToList(), true);
                        if (skill.effectIds.Length > 0)
                        {
                            var effect0 = manager.effectRegistry.Get(skill.effectIds[0]);
                            if (effect0 != null)
                            {
                                string aoetype = effect0.isAoePatternFixed ? "Fixed" : "Flexible";
                                AoePatternType.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.AoePatternFormat, aoetype);
                                AoePatternInfo?.Init(effect0.aoePattern.cells.ToList(), false);
                            }
                        }
                        foreach (var effectId in skill.effectIds)
                        {
                            ClientActiveEffectBase effect = manager.effectRegistry.Get(effectId);
                            SkillDescText.text += " " + effect.GetDescription(unit, manager.effectRegistry);
                        }
                        SkillDescText.text += $"\nSP Cost: {skill.skillPointCost}";
                        SkillDescText.text += $"\nStep multiplier: x{skill.stepCostMultiplier}";
                        SkillDescText.text += $"\nLimit per instant: {instantLimit} | Total Limit: {totalLimit}";

                    }
                    break;
                }
            case SlotType.ClassSkill:
                {
                    var skill = manager.skillLibrary.Get(manager.CurrentUnit.equippedClassSkillId);
                    if (skill != null)
                    {
                        UnitData unit = new UnitData
                        {
                            MaxHP = manager.CurrentStats.maxHP,
                            MaxSkillPoint = manager.CurrentStats.maxSkillPoint,
                            Speed = manager.CurrentStats.speed,
                            DamageMultiplier = manager.CurrentStats.damageMultiplier,
                            DamageReduction = manager.CurrentStats.damageReduction
                        };
                        string totalLimit = skill.useLimitTotal > 0 ? skill.useLimitTotal.ToString() : "∞";
                        string instantLimit = skill.useLimitPerInstant > 0 ? skill.useLimitPerInstant.ToString() : "∞";

                        SkillNameText.text = skill.skillName;
                        SkillDescText.text = skill.description + " => ";
                        string tptype = skill.isTargetPatternFixed ? "Fixed" : "Flexible";
                        TargetPatternType.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.TargetPatternFormat, tptype);
                        TargetPatternInfo?.Init(skill.targetPattern.cells.ToList(), true);
                        if (skill.effectIds.Length > 0)
                        {
                            var effect0 = manager.effectRegistry.Get(skill.effectIds[0]);
                            if (effect0 != null)
                            {
                                string aoetype = effect0.isAoePatternFixed ? "Fixed" : "Flexible";
                                AoePatternType.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.AoePatternFormat, aoetype);
                                AoePatternInfo?.Init(effect0.aoePattern.cells.ToList(), false);
                            }
                        }
                        foreach (var effectId in skill.effectIds)
                        {
                            ClientActiveEffectBase effect = manager.effectRegistry.Get(effectId);
                            SkillDescText.text += " " + effect.GetDescription(unit, manager.effectRegistry);
                        }
                        SkillDescText.text += $"\nSP Cost: {skill.skillPointCost}";
                        SkillDescText.text += $"\nStep multiplier: x{skill.stepCostMultiplier}";
                        SkillDescText.text += $"\nLimit per instant: {instantLimit} | Total Limit: {totalLimit}";
                    }
                    break;
                }
            case SlotType.Weapon:
                {
                    var def = manager.WeaponDefinitions.Find(
                        w => w.weaponId == manager.CurrentUnit.equippedWeapon.definitionId);
                    if (def != null)
                    {
                        ItemNameText.text = def.name;
                        string hpBonus = def.statModifiers.maxHP != 0 ? $"HP+{def.statModifiers.maxHP}\n " : "";
                        string spBonus = def.statModifiers.maxSkillPoint != 0 ? $"SP+{def.statModifiers.maxSkillPoint} \n" : "";
                        string speedBonus = def.statModifiers.speed != 0 ? $"Speed+{def.statModifiers.speed} \n" : "";
                        string damageBonus = def.statModifiers.damageMultiplier != 0 ? $"DMG +{def.statModifiers.damageMultiplier}% \n" : "";
                        string reductionBonus = def.statModifiers.damageReduction != 0 ? $"DMG Reduction +{def.statModifiers.damageReduction}% \n" : "";
                        ItemDesctext.text = hpBonus + spBonus + speedBonus + damageBonus + reductionBonus;
                        var skill = manager.skillLibrary.Get(def.skillId);
                        if (skill != null)
                        {
                            UnitData unit = new UnitData
                            {
                                MaxHP = manager.CurrentStats.maxHP,
                                MaxSkillPoint = manager.CurrentStats.maxSkillPoint,
                                Speed = manager.CurrentStats.speed,
                                DamageMultiplier = manager.CurrentStats.damageMultiplier,
                                DamageReduction = manager.CurrentStats.damageReduction
                            };
                            string totalLimit = skill.useLimitTotal > 0 ? skill.useLimitTotal.ToString() : "∞";
                            string instantLimit = skill.useLimitPerInstant > 0 ? skill.useLimitPerInstant.ToString() : "∞";

                            SkillNameText.text = skill.skillName;
                            SkillDescText.text = skill.description + " => ";
                            string tptype = skill.isTargetPatternFixed ? "Fixed" : "Flexible";
                            TargetPatternType.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.TargetPatternFormat, tptype);
                            TargetPatternInfo?.Init(skill.targetPattern.cells.ToList(), true);
                            if (skill.effectIds.Length > 0)
                            {
                                var effect0 = manager.effectRegistry.Get(skill.effectIds[0]);
                                if (effect0 != null)
                                {
                                    string aoetype = effect0.isAoePatternFixed ? "Fixed" : "Flexible";
                                    AoePatternType.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.AoePatternFormat, aoetype);
                                    AoePatternInfo?.Init(effect0.aoePattern.cells.ToList(), false);
                                }
                            }
                            foreach (var effectId in skill.effectIds)
                            {
                                ClientActiveEffectBase effect = manager.effectRegistry.Get(effectId);
                                SkillDescText.text += " " + effect.GetDescription(unit, manager.effectRegistry);
                            }
                            SkillDescText.text += $"\nSP Cost: {skill.skillPointCost}";
                            SkillDescText.text += $"\nStep multiplier: x{skill.stepCostMultiplier}";
                            SkillDescText.text += $"\nLimit per instant: {instantLimit} | Total Limit: {totalLimit}";
                        }
                    }
                    break;
                }
            case SlotType.Trinket:
                {
                    var def = manager.TrinketDefinitions.Find(
                        t => t.trinketId == manager.CurrentUnit.equippedTrinket.definitionId);
                    if (def != null)
                    {
                        ItemNameText.text = def.name;
                        string hpBonus = def.statModifiers.maxHP != 0 ? $"HP+{def.statModifiers.maxHP}\n " : "";
                        string spBonus = def.statModifiers.maxSkillPoint != 0 ? $"SP+{def.statModifiers.maxSkillPoint} \n" : "";
                        string speedBonus = def.statModifiers.speed != 0 ? $"Speed+{def.statModifiers.speed} \n" : "";
                        string damageBonus = def.statModifiers.damageMultiplier != 0 ? $"DMG +{def.statModifiers.damageMultiplier}% \n" : "";
                        string reductionBonus = def.statModifiers.damageReduction != 0 ? $"DMG Reduction +{def.statModifiers.damageReduction}% \n" : "";
                        ItemDesctext.text = hpBonus + spBonus + speedBonus + damageBonus + reductionBonus;

                        var skill = manager.skillLibrary.Get(def.skillId);
                        if (skill != null)
                        {
                            UnitData unit = new UnitData
                            {
                                MaxHP = manager.CurrentStats.maxHP,
                                MaxSkillPoint = manager.CurrentStats.maxSkillPoint,
                                Speed = manager.CurrentStats.speed,
                                DamageMultiplier = manager.CurrentStats.damageMultiplier,
                                DamageReduction = manager.CurrentStats.damageReduction
                            };
                            string totalLimit = skill.useLimitTotal > 0 ? skill.useLimitTotal.ToString() : "∞";
                            string instantLimit = skill.useLimitPerInstant > 0 ? skill.useLimitPerInstant.ToString() : "∞";

                            SkillNameText.text = skill.skillName;
                            SkillDescText.text = skill.description + " => ";
                            string tptype = skill.isTargetPatternFixed ? "Fixed" : "Flexible";
                            TargetPatternType.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.TargetPatternFormat, tptype);
                            TargetPatternInfo?.Init(skill.targetPattern.cells.ToList(), true);
                            if (skill.effectIds.Length > 0)
                            {
                                var effect0 = manager.effectRegistry.Get(skill.effectIds[0]);
                                if (effect0 != null)
                                {
                                    string aoetype = effect0.isAoePatternFixed ? "Fixed" : "Flexible";
                                    AoePatternType.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.AoePatternFormat, aoetype);
                                    AoePatternInfo?.Init(effect0.aoePattern.cells.ToList(), false);
                                }
                            }
                            foreach (var effectId in skill.effectIds)
                            {
                                ClientActiveEffectBase effect = manager.effectRegistry.Get(effectId);
                                SkillDescText.text += " " + effect.GetDescription(unit, manager.effectRegistry);
                            }
                            SkillDescText.text += $"\nSP Cost: {skill.skillPointCost}";
                            SkillDescText.text += $"\nStep multiplier: x{skill.stepCostMultiplier}";
                            SkillDescText.text += $"\nLimit per instant: {instantLimit} | Total Limit: {totalLimit}";
                        }
                    }
                    break;
                }
        }
    }

    public void OnClickChange()
    {
        descriptionPanel?.SetActive(true);
        selectOptionsPanel?.SetActive(true);
    }

    public void OnClickUnequip()
    {
        CloseAll();
        switch (slotType)
        {
            case SlotType.MovementSkill:
                manager.StartCoroutine(manager.PatchMovementSkill(-1)); break;
            case SlotType.ClassSkill:
                manager.StartCoroutine(manager.PatchClassSkill(-1)); break;
            case SlotType.Weapon:
                manager.StartCoroutine(manager.PatchWeapon(string.Empty)); break;
            case SlotType.Trinket:
                manager.StartCoroutine(manager.PatchTrinket(string.Empty)); break;
        }
    }

    public void OnClickCloseDescription() => descriptionPanel?.SetActive(false);
    public void OnClickCloseOptions() => selectOptionsPanel?.SetActive(false);
}