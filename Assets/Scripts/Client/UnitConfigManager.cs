using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public class UnitConfigManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] public SceneConfig sceneConfig;
    [SerializeField] public BackendConfig clientBackendConfig;
    [SerializeField] public UnitPrefabRegistry unitPrefabRegistry;
    [SerializeField] public ClassDefinitionRegistry classLibrary;

    [SerializeField] public SkillLibrary skillLibrary;
    [SerializeField] public ClientEffectRegistry effectRegistry;
    [SerializeField] public WeaponDefinitionRegistry weaponRegistry;
    [SerializeField] public TrinketDefinitionRegistry trinketRegistry;

    [Header("Loading")]
    [SerializeField] private LoadingScreen loadingScreen;
    [Header("UI")]
    [SerializeField] public UnitContainer currentUnitContainer;
    [SerializeField] public TextMeshProUGUI unitHp;
    [SerializeField] public TextMeshProUGUI unitSP;
    [SerializeField] public TextMeshProUGUI unitSpeed;
    [SerializeField] public TextMeshProUGUI unitDamageMultiplier;
    [SerializeField] public TextMeshProUGUI unitDamageReduction;

    [Header("Unique Passive (PassivePanel, below the stats) — one per unit, display only")]
    [SerializeField] private Image passiveIcon;
    [SerializeField] private TextMeshProUGUI passiveName;
    [SerializeField] private TextMeshProUGUI passiveDescription;

    [Header("Slots")]
    [SerializeField] public SlotConfig movementSkillSlot;
    [SerializeField] public SlotConfig classSkillSlot;
    [SerializeField] public SlotConfig weaponSlot;
    [SerializeField] public SlotConfig trinketSlot;

    // -------------------------------------------------------
    // Central Data
    // -------------------------------------------------------
    public UnitConfigDto CurrentUnit { get; private set; }
    public OwnedUnitDto CurrentUnitDataWithUnlockedClass { get; private set; }
    public UnitGradeStatsDto CurrentStats { get; private set; }
    public List<ClassSkillResultDto> AvailableMovementSkills { get; private set; } = new();
    public List<ClassSkillResultDto> AvailableClassSkills { get; private set; } = new();
    public List<OwnedWeaponResultDto> AvailableWeapons { get; private set; } = new();
    public List<OwnedTrinketResultDto> AvailableTrinkets { get; private set; } = new();
    public List<WeaponDefinitionDto> WeaponDefinitions { get; private set; } = new();
    public List<TrinketDefinitionDto> TrinketDefinitions { get; private set; } = new();

    private readonly List<OwnedUnitDto> _allOwnedUnits = new();
    private UnitConfigPolishUI _polishUI;
    public UnitConfigPolishUI PolishUI => _polishUI;

    //triggers

    public void OnClickCloseAll()
    {
        movementSkillSlot.CloseAll();
        classSkillSlot.CloseAll();
        weaponSlot.CloseAll();
        trinketSlot.CloseAll();
    }



    // Overlay mode: 8_ loaded additively on top of the match during formation prep
    public static bool IsOverlay { get; set; }
    public bool IsBusy { get; private set; } = true;
    [Header("Overlay")]
    [SerializeField] private GameObject mainMenuButton; // hidden in overlay mode

    void Awake()
    {
        IsBusy = true;
        if (!IsOverlay) return;
        // The match scene already owns camera, audio listener and event system
        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            foreach (var c in root.GetComponentsInChildren<Camera>(true)) c.gameObject.SetActive(false);
            foreach (var l in root.GetComponentsInChildren<AudioListener>(true)) l.enabled = false;
            foreach (var e in root.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true)) e.gameObject.SetActive(false);
        }
        if (mainMenuButton != null) mainMenuButton.SetActive(false);
    }

    void Start()
    {
        unitPrefabRegistry.Init();
        skillLibrary.Init();
        weaponRegistry.Init();
        trinketRegistry.Init();
        effectRegistry.Init();
        classLibrary.Init();

        _polishUI = gameObject.GetOrAddComponent<UnitConfigPolishUI>();
        _polishUI.Initialize(this);
        _polishUI.OnSwitchUnitDelta += HandleSwitchOwnedUnitDelta;

        StartCoroutine(FullInitSequence(loadingScreen));
    }

    void OnDestroy()
    {
        if (_polishUI != null)
            _polishUI.OnSwitchUnitDelta -= HandleSwitchOwnedUnitDelta;
    }

    // -------------------------------------------------------
    // Init
    // -------------------------------------------------------

    private Transform GetSceneLoadingHost()
    {
        Canvas canvas = currentUnitContainer != null
            ? currentUnitContainer.GetComponentInParent<Canvas>()
            : null;
        if (canvas != null)
            return canvas.rootCanvas.transform;

        canvas = FindAnyObjectByType<Canvas>();
        return canvas != null ? canvas.rootCanvas.transform : null;
    }

    IEnumerator FullInitSequence(LoadingScreen screen)
    {
        IsBusy = true;
        // Reserve full-screen Tavern Loading Screen for Battle scenes; UI scenes use 0.15s black fade
        screen?.Hide();

        // Clear baked dummy placeholder text so "PASSIVEPASSIVE..." never flashes before API completes
        if (passiveName != null && CurrentUnit == null) passiveName.text = string.Empty;
        if (passiveDescription != null && CurrentUnit == null) passiveDescription.text = string.Empty;

        // Cover the entire 8_UnitConfig Canvas edge-to-edge with the pixel-art Loading Overlay prefab
        Transform sceneHost = GetSceneLoadingHost();
        ComponentLoadingView.Show(sceneHost, "Loading Unit");

        yield return FetchPlayerProfile();
        yield return FetchUnitConfig();
        yield return FetchSkillOptions();
        yield return FetchEquipmentOptions();
        PopulateAllSlots();

        ComponentLoadingView.Hide(sceneHost);

        screen?.Hide();
        IsBusy = false;
    }

    public IEnumerator ReinitEquipment()
    {
        yield return FetchUnitConfig();
        yield return FetchEquipmentOptions();
        weaponSlot?.Refresh();
        trinketSlot?.Refresh();
    }

    /// -------------------------------
    /// Recalculate
    /// -------------------------------
    /// 


    private void RecalculateStats()
    {
        if (CurrentUnit == null) return;
        CurrentStats = new UnitGradeStatsDto
        {
            maxHP = CurrentUnit.gradeStats.maxHP + (CurrentUnit.equippedWeapon != null ? CurrentUnit.equippedWeapon.maxHP : 0)
                    + (CurrentUnit.equippedTrinket != null ? CurrentUnit.equippedTrinket.maxHP : 0),
            maxSkillPoint = CurrentUnit.gradeStats.maxSkillPoint + (CurrentUnit.equippedWeapon != null ? CurrentUnit.equippedWeapon.maxSkillPoint : 0)
                            + (CurrentUnit.equippedTrinket != null ? CurrentUnit.equippedTrinket.maxSkillPoint : 0),
            speed = CurrentUnit.gradeStats.speed + (CurrentUnit.equippedWeapon != null ? CurrentUnit.equippedWeapon.speed : 0)
                    + (CurrentUnit.equippedTrinket != null ? CurrentUnit.equippedTrinket.speed : 0),
            damageMultiplier = CurrentUnit.gradeStats.damageMultiplier + (CurrentUnit.equippedWeapon != null ? CurrentUnit.equippedWeapon.damageMultiplier : 0)
                               + (CurrentUnit.equippedTrinket != null ? CurrentUnit.equippedTrinket.damageMultiplier : 0),
            damageReduction = CurrentUnit.gradeStats.damageReduction + (CurrentUnit.equippedWeapon != null ? CurrentUnit.equippedWeapon.damageReduction : 0)
                               + (CurrentUnit.equippedTrinket != null ? CurrentUnit.equippedTrinket.damageReduction : 0)
        };

        unitHp.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.HpFormat, CurrentStats.maxHP);
        unitSP.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.SpFormat, CurrentStats.maxSkillPoint);
        unitSpeed.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.SpeedFormat, CurrentStats.speed);
        unitDamageMultiplier.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.DmgPercentFormat, CurrentStats.damageMultiplier);
        unitDamageReduction.text = Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.DmgReductionFormat, CurrentStats.damageReduction);

        _polishUI?.UpdateStatsStrip(CurrentStats, preview: null);
    }

    public void PreviewEquipmentDelta(SlotConfig.SlotType slotType, EquipmentStatModifiersDto candidateMods)
    {
        if (CurrentUnit == null || CurrentStats == null) return;
        if (slotType != SlotConfig.SlotType.Weapon && slotType != SlotConfig.SlotType.Trinket) return;

        var otherEquip = slotType == SlotConfig.SlotType.Weapon ? CurrentUnit.equippedTrinket : CurrentUnit.equippedWeapon;
        int candHp  = candidateMods != null ? candidateMods.maxHP : 0;
        int candSp  = candidateMods != null ? candidateMods.maxSkillPoint : 0;
        int candSpd = candidateMods != null ? candidateMods.speed : 0;
        int candDmg = candidateMods != null ? candidateMods.damageMultiplier : 0;
        int candDef = candidateMods != null ? candidateMods.damageReduction : 0;

        var projected = new UnitGradeStatsDto
        {
            maxHP            = CurrentUnit.gradeStats.maxHP + (otherEquip != null ? otherEquip.maxHP : 0) + candHp,
            maxSkillPoint    = CurrentUnit.gradeStats.maxSkillPoint + (otherEquip != null ? otherEquip.maxSkillPoint : 0) + candSp,
            speed            = CurrentUnit.gradeStats.speed + (otherEquip != null ? otherEquip.speed : 0) + candSpd,
            damageMultiplier = CurrentUnit.gradeStats.damageMultiplier + (otherEquip != null ? otherEquip.damageMultiplier : 0) + candDmg,
            damageReduction  = CurrentUnit.gradeStats.damageReduction + (otherEquip != null ? otherEquip.damageReduction : 0) + candDef
        };

        _polishUI?.UpdateStatsStrip(CurrentStats, projected);

        if (unitHp != null)               unitHp.text = UnitConfigPolishUI.FormatStatDeltaRichText("HP", CurrentStats.maxHP, projected.maxHP, "");
        if (unitSP != null)               unitSP.text = UnitConfigPolishUI.FormatStatDeltaRichText("SP", CurrentStats.maxSkillPoint, projected.maxSkillPoint, "");
        if (unitSpeed != null)            unitSpeed.text = UnitConfigPolishUI.FormatStatDeltaRichText("SPD", CurrentStats.speed, projected.speed, "");
        if (unitDamageMultiplier != null) unitDamageMultiplier.text = UnitConfigPolishUI.FormatStatDeltaRichText("DMG", CurrentStats.damageMultiplier, projected.damageMultiplier, "%");
        if (unitDamageReduction != null)  unitDamageReduction.text = UnitConfigPolishUI.FormatStatDeltaRichText("DEF", CurrentStats.damageReduction, projected.damageReduction, "%");
    }

    public void ClearStatPreview()
    {
        if (CurrentStats == null) return;
        RecalculateStats();
    }

    private void HandleSwitchOwnedUnitDelta(int delta)
    {
        if (IsBusy || IsOverlay || TutorialContext.IsActive || PlayerSession.OnboardingStage == "NeedUnitConfig")
            return;
        if (_allOwnedUnits.Count <= 1)
            return;

        int curIdx = _allOwnedUnits.FindIndex(u => u.ownedUnitId == PlayerSession.SelectedOwnedUnitId);
        if (curIdx < 0) curIdx = 0;
        int nextIdx = (curIdx + delta + _allOwnedUnits.Count) % _allOwnedUnits.Count;

        CurrentUnitDataWithUnlockedClass = _allOwnedUnits[nextIdx];
        PlayerSession.SelectedOwnedUnitId = CurrentUnitDataWithUnlockedClass.ownedUnitId;

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.TabOpen);

        OnClickCloseAll();
        HoverTooltipUI.Hide();
        StartCoroutine(SwitchUnitInPlaceSequence());
    }

    private IEnumerator SwitchUnitInPlaceSequence()
    {
        IsBusy = true;
        yield return FetchUnitConfig();
        yield return FetchSkillOptions();
        yield return FetchEquipmentOptions();
        PopulateAllSlots();
        RefreshUnitSwitcherUI();
        IsBusy = false;
    }

    private void RefreshUnitSwitcherUI()
    {
        if (_polishUI == null) return;
        int curIdx = _allOwnedUnits.FindIndex(u => u.ownedUnitId == PlayerSession.SelectedOwnedUnitId);
        if (curIdx < 0) curIdx = 0;
        _polishUI.UpdateUnitSwitcherVisibility(curIdx, _allOwnedUnits.Count, allowSwitch: true);
    }


    // -------------------------------------------------------
    // Fetch
    // -------------------------------------------------------
    IEnumerator FetchPlayerProfile()
    {
        using var request = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/PlayerProfile");
        clientBackendConfig.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            loadingScreen?.Show(Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.FailedLoadUnits));
            Debug.LogError($"[UnitList] FetchOwnedUnits: {request.error}");
            yield break;
        }

        var profile = JsonUtility.FromJson<PlayerProfileResponse>(request.downloadHandler.text);
        List<OwnedUnitDto> ownedUnits = profile.ownedUnits != null ? new List<OwnedUnitDto>(profile.ownedUnits) : new List<OwnedUnitDto>();
        ownedUnits.Sort((a, b) => a.unitDefinitionUId.CompareTo(b.unitDefinitionUId));

        _allOwnedUnits.Clear();
        _allOwnedUnits.AddRange(ownedUnits);

        CurrentUnitDataWithUnlockedClass = _allOwnedUnits.Find(u => u.ownedUnitId == PlayerSession.SelectedOwnedUnitId);
        if (CurrentUnitDataWithUnlockedClass == null && _allOwnedUnits.Count > 0)
        {
            CurrentUnitDataWithUnlockedClass = _allOwnedUnits[0];
            PlayerSession.SelectedOwnedUnitId = _allOwnedUnits[0].ownedUnitId;
        }
        RefreshUnitSwitcherUI();
    }

    IEnumerator FetchUnitConfig()
    {
        using var request = UnityWebRequest.Get(
            $"{clientBackendConfig.backendUrl}/api/PlayerProfile/unit/{PlayerSession.SelectedOwnedUnitId}");
        clientBackendConfig.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[UnitConfig] FetchUnitConfig: {request.error} {request}");
            yield break;
        }
        CurrentUnit = JsonUtility.FromJson<UnitConfigDto>(request.downloadHandler.text);
        RecalculateStats();
        if (CurrentStats != null)
        {
            Debug.Log(
                "[UnitConfig] Stats\n" +
                $"HP: {CurrentStats.maxHP}\n" +
                $"DMG: {CurrentStats.damageMultiplier}%\n" +
                $"SP: {CurrentStats.maxSkillPoint}\n" +
                $"SPD: {CurrentStats.speed}\n" +
                $"DMG Reduction: {CurrentStats.damageReduction}%");
        }

        var prefab = unitPrefabRegistry.Get(CurrentUnit.uId);
        Sprite portrait = prefab != null ? prefab.GetComponent<ClientUnit>()?.unitImg : null;
        int[] unlockedClasses = CurrentUnitDataWithUnlockedClass != null ? CurrentUnitDataWithUnlockedClass.unlockedClassIds : null;
        currentUnitContainer.Setup(
                        CurrentUnit.ownedUnitId,
                        CurrentUnit.uId,
                        portrait,
                        unitPrefabRegistry.GetName(CurrentUnit.uId),
                        unlockedClasses != null && unlockedClasses.Length > 0 ? classLibrary.GetFullFrame(unlockedClasses[0]) : null,
                        unlockedClasses != null && unlockedClasses.Length > 1 ? classLibrary.GetHalfFrame(unlockedClasses[1]) : null,
                        false);


        Debug.Log($"[UnitConfig] Loaded unit {CurrentUnit.ownedUnitId} uId={CurrentUnit.uId}");
    }

    IEnumerator FetchSkillOptions()
    {
        if (CurrentUnitDataWithUnlockedClass == null || CurrentUnitDataWithUnlockedClass.unlockedClassIds.Length == 0)
            yield break;

        string body = JsonUtility.ToJson(new ClassIdFilterDto { classIds = CurrentUnitDataWithUnlockedClass.unlockedClassIds.ToList() });
        byte[] bodyBytes = System.Text.Encoding.UTF8.GetBytes(body);
        using (var req = new UnityWebRequest(
            $"{clientBackendConfig.backendUrl}/api/ClassDefinition/movement-skills", "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(bodyBytes);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            Debug.Log($"[UnitConfig] FetchSkillOptions movement-skills response: {req.downloadHandler.text}");

            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<ClassSkillResultWrapper>(
                    "{\"items\":" + req.downloadHandler.text + "}");
                AvailableMovementSkills = wrapper.items != null ?
                    new List<ClassSkillResultDto>(wrapper.items) : new();
                Debug.Log($"[UnitConfig] Loaded {AvailableMovementSkills.Count} movement skills for classes {string.Join(", ", CurrentUnitDataWithUnlockedClass.unlockedClassIds.ToList())}");
            }
        }

        using (var req = new UnityWebRequest(
            $"{clientBackendConfig.backendUrl}/api/ClassDefinition/class-skills", "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(bodyBytes);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            Debug.Log($"[UnitConfig] FetchSkillOptions class-skills response: {req.downloadHandler.text}");

            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<ClassSkillResultWrapper>(
                    "{\"items\":" + req.downloadHandler.text + "}");
                AvailableClassSkills = wrapper.items != null ?
                    new List<ClassSkillResultDto>(wrapper.items) : new();
                Debug.Log($"[UnitConfig] Loaded {AvailableClassSkills.Count} class skills for classes {string.Join(", ", CurrentUnitDataWithUnlockedClass.unlockedClassIds.ToList())}");
            }
        }
    }

    IEnumerator FetchEquipmentOptions()
    {
        using (var req = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/WeaponDefinition"))
        {
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<WeaponDefinitionWrapper>(
                    "{\"items\":" + req.downloadHandler.text + "}");
                WeaponDefinitions = wrapper.items != null ?
                    new List<WeaponDefinitionDto>(wrapper.items) : new();
            }
        }

        using (var req = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/TrinketDefinition"))
        {
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<TrinketDefinitionWrapper>(
                    "{\"items\":" + req.downloadHandler.text + "}");
                TrinketDefinitions = wrapper.items != null ?
                    new List<TrinketDefinitionDto>(wrapper.items) : new();
            }
        }

        using (var req = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/PlayerProfile"))
        {
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                var profile = JsonUtility.FromJson<PlayerProfileResponse>(req.downloadHandler.text);

                var equippedWeaponIds = new HashSet<string>();
                var equippedTrinketIds = new HashSet<string>();
                foreach (var u in profile.ownedUnits ?? new OwnedUnitDto[0])
                {
                    if (!string.IsNullOrEmpty(u.equippedOwnedWeaponId))
                        equippedWeaponIds.Add(u.equippedOwnedWeaponId);
                    if (!string.IsNullOrEmpty(u.equippedOwnedTrinketId))
                        equippedTrinketIds.Add(u.equippedOwnedTrinketId);
                }

                AvailableWeapons = new List<OwnedWeaponResultDto>();
                foreach (var w in profile.ownedWeapons ?? new OwnedWeaponDto[0])
                {
                    // Only show weapons whose class is unlocked by this unit
                    var weaponDef = WeaponDefinitions.Find(d => d.weaponId == w.weaponDefinitionId);
                    if (weaponDef == null) continue;
                    if (!CurrentUnitDataWithUnlockedClass.unlockedClassIds.Contains(weaponDef.classId)) continue;

                    AvailableWeapons.Add(new OwnedWeaponResultDto
                    {
                        ownedWeaponId = w.ownedWeaponId,
                        weaponDefinitionId = w.weaponDefinitionId,
                        isEquipped = equippedWeaponIds.Contains(w.ownedWeaponId)
                    });
                }

                AvailableTrinkets = new List<OwnedTrinketResultDto>();
                foreach (var t in profile.ownedTrinkets ?? new OwnedTrinketDto[0])
                    AvailableTrinkets.Add(new OwnedTrinketResultDto
                    {
                        ownedTrinketId = t.ownedTrinketId,
                        trinketDefinitionId = t.trinketDefinitionId,
                        isEquipped = equippedTrinketIds.Contains(t.ownedTrinketId)
                    });
            }
        }

    }

    // -------------------------------------------------------
    // Populate
    // -------------------------------------------------------

    void PopulateAllSlots()
    {
        if (CurrentUnit == null) return;
        movementSkillSlot?.Init(this, SlotConfig.SlotType.MovementSkill);
        classSkillSlot?.Init(this, SlotConfig.SlotType.ClassSkill);
        weaponSlot?.Init(this, SlotConfig.SlotType.Weapon);
        trinketSlot?.Init(this, SlotConfig.SlotType.Trinket);
        ShowUniquePassive();

        OnClickCloseAll();
        BindTutorialTargetsForC0S6();
    }

    public SlotConfig GetPrimaryTutorialSlot()
    {
        if (AvailableWeapons != null && AvailableWeapons.Count >= 2 && weaponSlot != null)
            return weaponSlot;
        if (trinketSlot != null)
            return trinketSlot;
        return weaponSlot;
    }

    public void BindTutorialTargetsForC0S6()
    {
        if (movementSkillSlot != null) movementSkillSlot.SetPrimaryTutorialSlot(false);
        if (classSkillSlot != null) classSkillSlot.SetPrimaryTutorialSlot(false);
        if (weaponSlot != null) weaponSlot.SetPrimaryTutorialSlot(false);
        if (trinketSlot != null) trinketSlot.SetPrimaryTutorialSlot(false);

        SlotConfig targetSlot = GetPrimaryTutorialSlot();
        if (targetSlot != null)
            targetSlot.SetPrimaryTutorialSlot(true);
    }

    // Fills PassivePanel: icon, name, skill description + each effect's description
    void ShowUniquePassive()
    {
        int id = CurrentUnit.passiveSkillId;
        SkillDefinition skill = id > 0 ? skillLibrary.Get(id) : null;

        if (passiveIcon != null)
        {
            passiveIcon.sprite = skill?.icon;
            passiveIcon.enabled = skill?.icon != null;
        }
        if (passiveName != null)
            passiveName.text = skill != null ? skill.skillName : Loc.Get(LocTables.UnitConfig, LocKeys.UnitConfig.Empty);
        if (passiveDescription != null)
        {
            var unit = new UnitData
            {
                MaxHP = CurrentStats?.maxHP ?? 0,
                MaxSkillPoint = CurrentStats?.maxSkillPoint ?? 0,
                Speed = CurrentStats?.speed ?? 0,
                DamageMultiplier = CurrentStats?.damageMultiplier ?? 100,
                DamageReduction = CurrentStats?.damageReduction ?? 0,
            };
            // Skill text, then every effect it carries or grants (each once — see ClientEffectRegistry.Describe)
            string effects = skill != null ? effectRegistry.Describe(skill.effectIds, unit) : "";
            passiveDescription.text = ((skill?.description ?? "") + "\n" + effects).Trim();
        }

        GameObject passiveHoverTarget = passiveIcon != null ? passiveIcon.gameObject : (passiveName != null ? passiveName.gameObject : null);
        if (passiveHoverTarget != null)
        {
            RectTransform passiveAnchor = passiveHoverTarget.transform as RectTransform;
            UIHoverTooltipTrigger.Attach(
                passiveHoverTarget,
                () => EquipmentTooltipBuilder.BuildUnitPassiveTooltip(this, passiveAnchor),
                delay: 0.15f,
                anchor: passiveAnchor);
        }
    }

    // -------------------------------------------------------
    // Patch
    // -------------------------------------------------------

    public IEnumerator PatchMovementSkill(int skillId)
    {
        IsBusy = true;
        yield return PatchRequest("movement-skill",
            JsonUtility.ToJson(new UpdateSkillDto { skillId = skillId }));
        CurrentUnit.equippedMovementSkillId = skillId;
        CurrentUnitDataWithUnlockedClass.equippedMovementSkillId = skillId;
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Equip);
        movementSkillSlot?.Refresh();
        BindTutorialTargetsForC0S6();
        IsBusy = false;
    }

    public IEnumerator PatchClassSkill(int skillId)
    {
        IsBusy = true;
        yield return PatchRequest("class-skill",
            JsonUtility.ToJson(new UpdateSkillDto { skillId = skillId }));
        CurrentUnit.equippedClassSkillId = skillId;
        CurrentUnitDataWithUnlockedClass.equippedClassSkillId = skillId;
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Equip);
        classSkillSlot?.Refresh();
        BindTutorialTargetsForC0S6();
        IsBusy = false;
    }

    public IEnumerator PatchWeapon(string ownedWeaponId)
    {
        IsBusy = true;
        yield return PatchRequest("weapon",
            JsonUtility.ToJson(new UpdateWeaponDto { ownedWeaponId = ownedWeaponId }));
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Equip);
        yield return FullInitSequence(null);
    }

    public IEnumerator PatchTrinket(string ownedTrinketId)
    {
        IsBusy = true;
        yield return PatchRequest("trinket",
            JsonUtility.ToJson(new UpdateTrinketDto { ownedTrinketId = ownedTrinketId }));
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Equip);
        yield return FullInitSequence(null);
    }

    IEnumerator PatchRequest(string endpoint, string body)
    {
        string url = $"{clientBackendConfig.backendUrl}/api/PlayerProfile/unit/" +
                     $"{PlayerSession.SelectedOwnedUnitId}/{endpoint}";
        using var req = new UnityWebRequest(url, "PATCH");
        req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        clientBackendConfig.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            Debug.LogError($"[UnitConfig] PATCH {endpoint} failed: {req.error}");
    }

    // -------------------------------------------------------
    // Navigation
    // -------------------------------------------------------

    public void OnClickReturnMainMenu()
    {
        if (IsOverlay) { CloseOverlay(); return; }
        if (TutorialContext.IsActive)
        {
            Debug.Log("[UnitConfig] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        UISceneTransition.LoadScene(sceneConfig.mainMenuScene);
    }

    public void OnClickReturnUnitList()
    {
        if (IsOverlay) { CloseOverlay(); return; }
        if (TutorialContext.IsActive)
        {
            Debug.Log("[UnitConfig] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        UISceneTransition.LoadScene(sceneConfig.unitListScene);
    }

    void CloseOverlay() => UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(gameObject.scene);

    // -------------------------------------------------------
    // DTOs
    // -------------------------------------------------------

    [System.Serializable] public class UpdateSkillDto { public int skillId; }
    [System.Serializable] public class UpdateWeaponDto { public string ownedWeaponId; }
    [System.Serializable] public class UpdateTrinketDto { public string ownedTrinketId; }
    [System.Serializable] public class ClassIdFilterDto { public List<int> classIds; }
    [System.Serializable] private class ClassSkillResultWrapper { public ClassSkillResultDto[] items; }
    [System.Serializable] private class WeaponDefinitionWrapper { public WeaponDefinitionDto[] items; }
    [System.Serializable] private class TrinketDefinitionWrapper { public TrinketDefinitionDto[] items; }
}