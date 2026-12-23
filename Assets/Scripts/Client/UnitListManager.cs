using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using TMPro;

public class UnitListManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] public SceneConfig sceneConfig;
    [SerializeField] public BackendConfig clientBackendConfig;
    [SerializeField] public UnitPrefabRegistry unitPrefabRegistry;
    [SerializeField] public ClassDefinitionRegistry classLibrary;

    [Header("Loading")]
    [SerializeField] public LoadingScreen loadingScreen;

    [Header("Formation (fixed 5 slots — pre-placed in inspector)")]
    [SerializeField] public List<UnitContainer> formationSlots;

    [Header("Unit List (spawned at runtime)")]
    [SerializeField] public Transform unitListContainer;
    [SerializeField] public GameObject unitContainerPrefab;

    [Header("State Machine")]
    [SerializeField] public UnitListStateMachine stateMachine;

    public List<OwnedUnitDto> ownedUnits = new();
    public List<int> formationUIds = new();
    public List<UnitContainer> unitListItems = new();

    public bool IsBusy { get; private set; } = true;
    private bool _initialTutorialSetupDone = false;

    // Catalog & equipment stat caches for Split-View Quick-Preview and Locked Silhouettes
    private readonly Dictionary<string, OwnedWeaponDto> _ownedWeaponsById = new();
    private readonly Dictionary<string, OwnedTrinketDto> _ownedTrinketsById = new();
    private readonly Dictionary<int, WeaponDefinitionDto> _weaponDefsById = new();
    private readonly Dictionary<int, TrinketDefinitionDto> _trinketDefsById = new();
    private readonly Dictionary<int, CatalogUnitDto> _catalogByUId = new();
    private readonly Dictionary<int, UnitRosterEntryData> _rosterModelsByUId = new();
    private readonly List<UnitContainer> _lockedListItems = new();

    private UnitListSplitViewUI _splitViewUI;
    private int _selectedUId = -1;

    void Awake()
    {
        IsBusy = true;
    }

    void Start()
    {
        unitPrefabRegistry.Init();
        classLibrary.Init();

        _splitViewUI = gameObject.GetOrAddComponent<UnitListSplitViewUI>();
        _splitViewUI.InitializeLayout(this);
        _splitViewUI.OnFilterChanged += HandleClassFilterChanged;
        _splitViewUI.OnDeployOrRemoveClicked += HandlePreviewDeployToggle;
        _splitViewUI.OnConfigureClicked += HandlePreviewConfigure;
        _splitViewUI.OnObtainInGachaClicked += HandlePreviewObtainInGacha;

        StartCoroutine(InitSequence());
    }

    void OnDestroy()
    {
        if (_splitViewUI != null)
        {
            _splitViewUI.OnFilterChanged -= HandleClassFilterChanged;
            _splitViewUI.OnDeployOrRemoveClicked -= HandlePreviewDeployToggle;
            _splitViewUI.OnConfigureClicked -= HandlePreviewConfigure;
            _splitViewUI.OnObtainInGachaClicked -= HandlePreviewObtainInGacha;
        }
    }

    IEnumerator InitSequence()
    {
        IsBusy = true;
        // Reserve full-screen Tavern Loading Screen for Battle scenes; UI scenes use 0.15s black fade
        loadingScreen?.Hide();

        // Clear baked scene Paladin placeholders immediately & show per-component pixel-art Loading Prefabs
        if (formationSlots != null)
        {
            foreach (var slot in formationSlots)
            {
                if (slot != null)
                    slot.SetEmpty();
            }
        }
        _splitViewUI?.SetLoadingState(true);

        yield return StartCoroutine(FetchPlayerProfileFull());
        yield return StartCoroutine(FetchFormation());
        yield return StartCoroutine(FetchCatalogAndEquipmentDefs());

        if (TutorialContext.IsActive && !_initialTutorialSetupDone)
        {
            _initialTutorialSetupDone = true;
            EnsureTutorialFormationHasBenchAndEmptySlot();
        }

        BuildRosterModels();
        PopulateFormationSlots();
        PopulateUnitList();
        EnsureBenchDropZone();

        stateMachine.Init(formationSlots, unitListItems);
        UpdateTeamCounterUI();
        RestoreOrPickInitialSelection();

        _splitViewUI?.SetLoadingState(false);
        loadingScreen?.Hide();
        loadingScreen = null;
        IsBusy = false;
    }

    void EnsureTutorialFormationHasBenchAndEmptySlot()
    {
        if (ownedUnits == null || ownedUnits.Count == 0 || formationUIds == null)
            return;

        if (ownedUnits.Count == 1)
        {
            // With only 1 owned unit, place it on the bench initially so the player can drag it into a slot
            formationUIds.Clear();
            return;
        }

        int maxAllowedInFormation = Mathf.Min(formationSlots != null && formationSlots.Count > 1 ? formationSlots.Count - 1 : 4, ownedUnits.Count - 1);
        if (formationUIds.Count > maxAllowedInFormation)
        {
            formationUIds.RemoveRange(maxAllowedInFormation, formationUIds.Count - maxAllowedInFormation);
        }
    }

    // -------------------------------------------------------
    // Fetch (PlayerProfile + TeamLoadout + Catalog + Equip Defs)
    // -------------------------------------------------------

    IEnumerator FetchPlayerProfileFull()
    {
        if (clientBackendConfig == null)
            yield break;

        using var request = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/PlayerProfile");
        clientBackendConfig.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[UnitListManager] FetchPlayerProfileFull failed: {request.error}");
            loadingScreen?.Show("Failed to load units.");
            yield break;
        }

        var profile = JsonUtility.FromJson<PlayerProfileResponse>(request.downloadHandler.text);
        ownedUnits = profile?.ownedUnits != null ? new List<OwnedUnitDto>(profile.ownedUnits) : new List<OwnedUnitDto>();

        _ownedWeaponsById.Clear();
        if (profile?.ownedWeapons != null)
        {
            foreach (var w in profile.ownedWeapons)
                if (w != null && !string.IsNullOrEmpty(w.ownedWeaponId))
                    _ownedWeaponsById[w.ownedWeaponId] = w;
        }

        _ownedTrinketsById.Clear();
        if (profile?.ownedTrinkets != null)
        {
            foreach (var t in profile.ownedTrinkets)
                if (t != null && !string.IsNullOrEmpty(t.ownedTrinketId))
                    _ownedTrinketsById[t.ownedTrinketId] = t;
        }
    }

    IEnumerator FetchFormation()
    {
        yield return FormationApi.GetFormation(clientBackendConfig, uIds => formationUIds = uIds);
    }

    IEnumerator FetchCatalogAndEquipmentDefs()
    {
        if (clientBackendConfig == null)
            yield break;

        // Fetch only once per scene lifetime
        if (_catalogByUId.Count == 0)
        {
            using var req = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/UnitDefinition");
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<CatalogUnitListWrapper>("{\"items\":" + req.downloadHandler.text + "}");
                if (wrapper?.items != null)
                {
                    foreach (var u in wrapper.items)
                        if (u != null) _catalogByUId[u.uId] = u;
                }
            }
        }

        if (_weaponDefsById.Count == 0)
        {
            using var req = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/WeaponDefinition");
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<WeaponDefListWrapper>("{\"items\":" + req.downloadHandler.text + "}");
                if (wrapper?.items != null)
                {
                    foreach (var w in wrapper.items)
                        if (w != null) _weaponDefsById[w.weaponId] = w;
                }
            }
        }

        if (_trinketDefsById.Count == 0)
        {
            using var req = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/TrinketDefinition");
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<TrinketDefListWrapper>("{\"items\":" + req.downloadHandler.text + "}");
                if (wrapper?.items != null)
                {
                    foreach (var t in wrapper.items)
                        if (t != null) _trinketDefsById[t.trinketId] = t;
                }
            }
        }
    }

    // -------------------------------------------------------
    // Build Unified Roster Models (Owned + Locked Silhouettes)
    // -------------------------------------------------------

    private void BuildRosterModels()
    {
        _rosterModelsByUId.Clear();

        var ownedByUId = new Dictionary<int, OwnedUnitDto>();
        foreach (var o in ownedUnits)
            if (o != null) ownedByUId[o.unitDefinitionUId] = o;

        var deployedIndexByUId = new Dictionary<int, int>();
        for (int i = 0; i < formationUIds.Count; i++)
            deployedIndexByUId[formationUIds[i]] = i;

        var allUIds = new SortedSet<int>();
        foreach (var kv in ownedByUId) allUIds.Add(kv.Key);
        foreach (var kv in _catalogByUId) allUIds.Add(kv.Key);
        if (unitPrefabRegistry != null && unitPrefabRegistry.Entries != null)
        {
            for (int i = 0; i < unitPrefabRegistry.Entries.Count; i++)
            {
                if (unitPrefabRegistry.Entries[i].isNonPlayable) continue;
                allUIds.Add(unitPrefabRegistry.Entries[i].uId);
            }
        }

        foreach (int uId in allUIds)
        {
            if (uId <= 0) continue;
            if (unitPrefabRegistry != null && unitPrefabRegistry.IsNonPlayable(uId)) continue;

            ownedByUId.TryGetValue(uId, out var owned);
            _catalogByUId.TryGetValue(uId, out var cat);

            var prefab = unitPrefabRegistry != null ? unitPrefabRegistry.Get(uId) : null;
            Sprite portrait = prefab != null ? prefab.GetComponent<ClientUnit>()?.unitImg : null;

            string rawName = unitPrefabRegistry != null ? unitPrefabRegistry.GetName(uId) : (cat?.unitName ?? $"Unit {uId}");
            string displayName = UnitPrefabRegistry.NormalizeUnitDisplayName(rawName);

            int[] classIds = (owned != null && owned.unlockedClassIds != null && owned.unlockedClassIds.Length > 0)
                ? owned.unlockedClassIds
                : (cat != null && cat.classIds != null && cat.classIds.Length > 0 ? cat.classIds : new[] { InferDefaultClassId(uId) });
            int primaryClassId = classIds.Length > 0 ? classIds[0] : InferDefaultClassId(uId);

            Sprite fullFrame = classLibrary != null ? classLibrary.GetFullFrame(primaryClassId) : null;
            Sprite halfFrame = (classLibrary != null && classIds.Length > 1) ? classLibrary.GetHalfFrame(classIds[1]) : null;

            // Compute base grade stats + equipped modifiers
            int grade = owned != null && owned.grade > 0 ? owned.grade : 1;
            GetBaseStats(uId, grade, cat, out int baseHp, out int baseSpeed, out int baseSp);

            int hpBonus = 0, spdBonus = 0, spBonus = 0;
            if (owned != null)
            {
                if (!string.IsNullOrEmpty(owned.equippedOwnedWeaponId) &&
                    _ownedWeaponsById.TryGetValue(owned.equippedOwnedWeaponId, out var ow) &&
                    _weaponDefsById.TryGetValue(ow.weaponDefinitionId, out var wDef) &&
                    wDef.statModifiers != null)
                {
                    hpBonus  += wDef.statModifiers.maxHP;
                    spdBonus += wDef.statModifiers.speed;
                    spBonus  += wDef.statModifiers.maxSkillPoint;
                }

                if (!string.IsNullOrEmpty(owned.equippedOwnedTrinketId) &&
                    _ownedTrinketsById.TryGetValue(owned.equippedOwnedTrinketId, out var ot) &&
                    _trinketDefsById.TryGetValue(ot.trinketDefinitionId, out var tDef) &&
                    tDef.statModifiers != null)
                {
                    hpBonus  += tDef.statModifiers.maxHP;
                    spdBonus += tDef.statModifiers.speed;
                    spBonus  += tDef.statModifiers.maxSkillPoint;
                }
            }

            GetLoreAndPassive(uId, out string roleTag, out string passiveTitle, out string passiveDesc);

            int slotIdx = -1;
            bool deployed = owned != null && deployedIndexByUId.TryGetValue(uId, out slotIdx);
            if (!deployed) slotIdx = -1;

            _rosterModelsByUId[uId] = new UnitRosterEntryData
            {
                uId                = uId,
                ownedUnitId        = owned != null ? owned.ownedUnitId : string.Empty,
                displayName        = displayName,
                primaryClassId     = primaryClassId,
                classIds           = classIds,
                isOwned            = owned != null,
                isDeployed         = deployed,
                deployedSlotIndex  = slotIdx,
                portrait           = portrait,
                fullFrame          = fullFrame,
                halfFrame          = halfFrame,
                hp                 = Mathf.Max(1, baseHp + hpBonus),
                hpBonus            = hpBonus,
                speed              = Mathf.Max(1, baseSpeed + spdBonus),
                speedBonus         = spdBonus,
                maxSp              = Mathf.Max(0, baseSp + spBonus),
                spBonus            = spBonus,
                roleTag            = roleTag,
                passiveTitle       = passiveTitle,
                passiveDescription = passiveDesc
            };
        }
    }

    // -------------------------------------------------------
    // Populate
    // -------------------------------------------------------

    void PopulateFormationSlots()
    {
        for (int i = 0; i < formationSlots.Count; i++)
        {
            var slot = formationSlots[i];
            slot.Init(stateMachine);
            AttachDrag(slot);

            if (i < formationUIds.Count)
            {
                OwnedUnitDto unit = ownedUnits.Find(u => u.unitDefinitionUId == formationUIds[i]);
                if (unit != null)
                    BindUnit(slot, unit, true);
                else
                    slot.SetEmpty();
            }
            else
            {
                slot.SetEmpty();
            }

            ConfigureFormationSlotTutorialTargets(slot, i);
        }
    }

    void ConfigureFormationSlotTutorialTargets(UnitContainer slot, int slotIndex)
    {
        if (slot == null) return;

        if (slot.EmptySlotStatePanel != null)
        {
            var emptyTarget = slot.EmptySlotStatePanel.GetComponent<TutorialTarget>();
            if (emptyTarget == null)
                emptyTarget = slot.EmptySlotStatePanel.AddComponent<TutorialTarget>();
            TutorialTargetRegistry.Unregister("C0S3_1", emptyTarget);
            emptyTarget.Configure("C0S3_1");
        }

        if (slot.MainFrameObject != null)
        {
            var mainTarget = slot.MainFrameObject.GetComponent<TutorialTarget>();
            if (mainTarget == null)
                mainTarget = slot.MainFrameObject.AddComponent<TutorialTarget>();

            if (slotIndex == 0)
                mainTarget.Configure("C0S3_4", "C0S3_5", "C0S3_0");
            else
                mainTarget.Configure("C0S3_0");
        }
    }

    void PopulateUnitList()
    {
        foreach (Transform child in unitListContainer) Destroy(child.gameObject);
        unitListItems.Clear();
        _lockedListItems.Clear();

        var formationOwnedIds = new HashSet<string>();
        foreach (var slot in formationSlots)
            if (slot != null && !slot.isEmpty) formationOwnedIds.Add(slot.ownedUnitId);

        RosterClassFilter activeFilter = _splitViewUI != null ? _splitViewUI.ActiveFilter : RosterClassFilter.All;
        bool isGuidedTutorial = TutorialContext.IsActive;

        ownedUnits.Sort((a, b) => a.unitDefinitionUId.CompareTo(b.unitDefinitionUId));

        // 1. Owned reserve units only: units deployed in the top Team Loadout bar disappear from
        //    the bottom list, and immediately reappear here when removed or dragged out.
        foreach (var unit in ownedUnits)
        {
            bool isDeployed = formationOwnedIds.Contains(unit.ownedUnitId);
            if (isDeployed)
                continue;

            int classId = _rosterModelsByUId.TryGetValue(unit.unitDefinitionUId, out var model)
                ? model.primaryClassId
                : InferDefaultClassId(unit.unitDefinitionUId);

            if (!isGuidedTutorial && !UnitListSplitViewUI.MatchesClassFilter(classId, activeFilter))
                continue;

            var go = Instantiate(unitContainerPrefab, unitListContainer);
            var container = go.GetComponent<UnitContainer>();
            container.Init(stateMachine);
            BindUnit(container, unit, false);
            container.SetDeployedRibbon(false);
            AttachDrag(container);

            if (container.MainFrameObject != null)
            {
                var benchTarget = container.MainFrameObject.GetComponent<TutorialTarget>();
                if (benchTarget == null)
                    benchTarget = container.MainFrameObject.AddComponent<TutorialTarget>();
                TutorialTargetRegistry.Unregister("C0S3_0", benchTarget);
                benchTarget.Configure("C0S3_2");
            }

            unitListItems.Add(container);
        }

        // 2. Locked Unit Silhouettes (normal play only — rendered right after owned units)
        if (!isGuidedTutorial)
        {
            var lockedModels = new List<UnitRosterEntryData>();
            foreach (var kv in _rosterModelsByUId)
            {
                if (!kv.Value.isOwned && UnitListSplitViewUI.MatchesClassFilter(kv.Value.primaryClassId, activeFilter))
                    lockedModels.Add(kv.Value);
            }
            lockedModels.Sort((a, b) => a.uId.CompareTo(b.uId));

            foreach (var lm in lockedModels)
            {
                var go = Instantiate(unitContainerPrefab, unitListContainer);
                var container = go.GetComponent<UnitContainer>();
                container.Init(stateMachine);
                container.SetupLocked(lm.uId, lm.primaryClassId, lm.portrait, lm.displayName, lm.fullFrame);
                _lockedListItems.Add(container);
            }
        }

        RefreshSelectionHighlights();
    }

    // -------------------------------------------------------
    // Public Selection, Filtering & Actions
    // -------------------------------------------------------

    public void SelectUnitForPreview(int uId)
    {
        if (!_rosterModelsByUId.TryGetValue(uId, out var model))
            return;

        _selectedUId = uId;
        RefreshSelectionHighlights();
        _splitViewUI?.ShowPreview(model, IsTeamFull());
    }

    public bool IsUnitDeployed(string ownedUnitId)
    {
        if (string.IsNullOrEmpty(ownedUnitId) || formationSlots == null) return false;
        for (int i = 0; i < formationSlots.Count; i++)
        {
            if (formationSlots[i] != null && !formationSlots[i].isEmpty && formationSlots[i].ownedUnitId == ownedUnitId)
                return true;
        }
        return false;
    }

    public bool IsTeamFull()
    {
        if (formationSlots == null) return true;
        for (int i = 0; i < formationSlots.Count; i++)
        {
            if (formationSlots[i] != null && formationSlots[i].isEmpty)
                return false;
        }
        return true;
    }

    public int GetDeployedCount()
    {
        if (formationSlots == null) return 0;
        int c = 0;
        for (int i = 0; i < formationSlots.Count; i++)
            if (formationSlots[i] != null && !formationSlots[i].isEmpty) c++;
        return c;
    }

    private void UpdateTeamCounterUI()
    {
        int maxSlots = formationSlots != null && formationSlots.Count > 0 ? formationSlots.Count : 5;
        _splitViewUI?.UpdateTeamCounter(GetDeployedCount(), maxSlots);
    }

    private void RestoreOrPickInitialSelection()
    {
        if (_selectedUId > 0 && _rosterModelsByUId.ContainsKey(_selectedUId))
        {
            SelectUnitForPreview(_selectedUId);
            return;
        }

        // Prefer first deployed unit, then first owned unit, then any catalog unit
        for (int i = 0; i < formationSlots.Count; i++)
        {
            if (formationSlots[i] != null && !formationSlots[i].isEmpty && _rosterModelsByUId.ContainsKey(formationSlots[i].uId))
            {
                SelectUnitForPreview(formationSlots[i].uId);
                return;
            }
        }

        if (ownedUnits.Count > 0 && _rosterModelsByUId.ContainsKey(ownedUnits[0].unitDefinitionUId))
        {
            SelectUnitForPreview(ownedUnits[0].unitDefinitionUId);
            return;
        }

        foreach (var kv in _rosterModelsByUId)
        {
            SelectUnitForPreview(kv.Key);
            return;
        }

        _splitViewUI?.ShowPreview(null, IsTeamFull());
    }

    private void RefreshSelectionHighlights()
    {
        if (formationSlots != null)
        {
            for (int i = 0; i < formationSlots.Count; i++)
            {
                var s = formationSlots[i];
                if (s != null) s.SetCardSelected(!s.isEmpty && s.uId == _selectedUId);
            }
        }
        for (int i = 0; i < unitListItems.Count; i++)
        {
            var item = unitListItems[i];
            if (item != null) item.SetCardSelected(item.uId == _selectedUId);
        }
        for (int i = 0; i < _lockedListItems.Count; i++)
        {
            var item = _lockedListItems[i];
            if (item != null) item.SetCardSelected(item.uId == _selectedUId);
        }
    }

    private void HandleClassFilterChanged(RosterClassFilter filter)
    {
        PopulateUnitList();
        stateMachine.UpdateUnitListItems(unitListItems);
    }

    private void HandlePreviewDeployToggle()
    {
        if (IsBusy || TutorialContext.IsActive) return;
        if (!_rosterModelsByUId.TryGetValue(_selectedUId, out var model) || !model.isOwned)
            return;

        if (model.isDeployed)
        {
            for (int i = 0; i < formationSlots.Count; i++)
            {
                if (formationSlots[i] != null && !formationSlots[i].isEmpty && formationSlots[i].ownedUnitId == model.ownedUnitId)
                {
                    stateMachine.OnClickRemove(formationSlots[i]);
                    return;
                }
            }
        }
        else
        {
            UnitContainer emptySlot = null;
            for (int i = 0; i < formationSlots.Count; i++)
            {
                if (formationSlots[i] != null && formationSlots[i].isEmpty)
                {
                    emptySlot = formationSlots[i];
                    break;
                }
            }

            if (emptySlot == null)
            {
                CombatActionNoticeUI.Show("Team is full (5/5). Remove a unit first.", CombatNoticeTone.Warning);
                return;
            }

            var unitDto = ownedUnits.Find(u => u.ownedUnitId == model.ownedUnitId);
            if (unitDto == null) return;

            BindUnit(emptySlot, unitDto, true);
            stateMachine.SaveCurrentFormation();
        }
    }

    private void HandlePreviewConfigure()
    {
        if (!_rosterModelsByUId.TryGetValue(_selectedUId, out var model) || !model.isOwned)
            return;

        stateMachine.ConfigureOwnedUnit(model.ownedUnitId);
    }

    private void HandlePreviewObtainInGacha()
    {
        if (TutorialContext.IsActive) return;
        string gachaScene = sceneConfig != null && !string.IsNullOrEmpty(sceneConfig.gachaScene)
            ? sceneConfig.gachaScene
            : "9_Gacha";
        UISceneTransition.LoadScene(gachaScene);
    }

    public void RebuildUnitList()
    {
        BuildRosterModels();
        PopulateUnitList();
        stateMachine.UpdateUnitListItems(unitListItems);
        UpdateTeamCounterUI();
        RestoreOrPickInitialSelection();
    }

    public void BindUnit(UnitContainer container, OwnedUnitDto unit, bool asFormationSlot)
    {
        var prefab = unitPrefabRegistry.Get(unit.unitDefinitionUId);
        Sprite portrait = prefab != null ? prefab.GetComponent<ClientUnit>()?.unitImg : null;
        string unitName = unitPrefabRegistry.GetName(unit.unitDefinitionUId);

        container.Setup(
            unit.ownedUnitId,
            unit.unitDefinitionUId,
            portrait,
            unitName,
            unit.unlockedClassIds != null && unit.unlockedClassIds.Length > 0 ? classLibrary.GetFullFrame(unit.unlockedClassIds[0]) : null,
            unit.unlockedClassIds != null && unit.unlockedClassIds.Length > 1 ? classLibrary.GetHalfFrame(unit.unlockedClassIds[1]) : null,
            asFormationSlot);

        if (_rosterModelsByUId.TryGetValue(unit.unitDefinitionUId, out var model))
        {
            container.ConfigureRosterVisuals(model.primaryClassId, model.hp, model.speed, model.isDeployed, model.displayName);
        }
        else
        {
            int fallbackClass = (unit.unlockedClassIds != null && unit.unlockedClassIds.Length > 0)
                ? unit.unlockedClassIds[0]
                : InferDefaultClassId(unit.unitDefinitionUId);
            container.ConfigureRosterVisuals(fallbackClass, 0, 0, asFormationSlot, unitName);
        }
    }

    void AttachDrag(UnitContainer container)
    {
        if (container != null && container.GetComponent<UnitListDragHandler>() == null)
            container.gameObject.AddComponent<UnitListDragHandler>();
    }

    void EnsureBenchDropZone()
    {
        if (unitListContainer == null) return;

        MarkBench(unitListContainer.gameObject);
        var scroll = unitListContainer.GetComponentInParent<UnityEngine.UI.ScrollRect>();
        if (scroll == null) return;

        MarkBench(scroll.gameObject);
        if (scroll.viewport != null)
            MarkBench(scroll.viewport.gameObject);
    }

    static void MarkBench(GameObject go)
    {
        if (go != null && go.GetComponent<UnitListDropCatcher>() == null)
            go.AddComponent<UnitListDropCatcher>();
    }

    public void OnClickReturnMainMenu()
    {
        if (TutorialContext.IsActive)
        {
            Debug.Log("[UnitList] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        UISceneTransition.LoadScene(sceneConfig.mainMenuScene);
    }

    public IEnumerator SaveFormationToBackend(List<int> uIds)
    {
        IsBusy = true;
        yield return FormationApi.SaveFormation(clientBackendConfig, uIds);
        yield return StartCoroutine(InitSequence());
        IsBusy = false;
    }

    // -------------------------------------------------------
    // Static Metadata Fallbacks & Catalog DTOs
    // -------------------------------------------------------

    private static int InferDefaultClassId(int uId) => uId switch
    {
        1 => 1, // Assassin
        2 => 2, // Paladin (Tank)
        3 => 3, // Viking (Warrior)
        4 => 4, // Archer
        5 => 5, // Doc (Physician / Support)
        6 => 6, // Druid (Support)
        7 => 7, // Slayer (Warrior)
        _ => 1
    };

    private static void GetBaseStats(int uId, int grade, CatalogUnitDto cat, out int hp, out int speed, out int maxSp)
    {
        if (cat?.statsByGrade != null && cat.statsByGrade.Length > 0)
        {
            CatalogGradeStatsDto chosen = cat.statsByGrade[0];
            for (int i = 0; i < cat.statsByGrade.Length; i++)
            {
                if (cat.statsByGrade[i] != null && cat.statsByGrade[i].grade == grade)
                {
                    chosen = cat.statsByGrade[i];
                    break;
                }
            }
            if (chosen != null)
            {
                hp = chosen.maxHP;
                speed = chosen.speed;
                maxSp = chosen.maxSkillPoint;
                return;
            }
        }

        // Graceful fallback stats if catalog API was unreachable
        switch (uId)
        {
            case 1: hp = 3; speed = 130; maxSp = 2; break; // Assassin
            case 2: hp = 5; speed = 100; maxSp = 2; break; // Paladin
            case 3: hp = 4; speed = 110; maxSp = 2; break; // Viking
            case 4: hp = 3; speed = 120; maxSp = 2; break; // Archer
            case 5: hp = 3; speed = 115; maxSp = 3; break; // Doc
            case 6: hp = 3; speed = 120; maxSp = 2; break; // Druid
            case 7: hp = 4; speed = 125; maxSp = 2; break; // Slayer
            default: hp = 3; speed = 110; maxSp = 2; break;
        }
    }

    private static void GetLoreAndPassive(int uId, out string roleTag, out string passiveTitle, out string passiveDesc)
    {
        switch (uId)
        {
            case 1:
                roleTag = "Assassin - High-Ground Burst";
                passiveTitle = "Ambush";
                passiveDesc = "2x DMG (Critical Hit) when attacking enemies positioned on tiles below your row.";
                break;
            case 2:
                roleTag = "Tank - Frontline Guardian";
                passiveTitle = "The Protector";
                passiveDesc = "At the end of an Instant when commanded, gains Iron Body to absorb incoming hits.";
                break;
            case 3:
                roleTag = "Warrior - Momentum Bruiser";
                passiveTitle = "Assault";
                passiveDesc = "Each movement skill grants +1 Momentum. 3 Momentum converts into Charging Strike.";
                break;
            case 4:
                roleTag = "Archer - Long-Range Marksman";
                passiveTitle = "Steady Aim";
                passiveDesc = "After using a normal attack, gains Steady Aim to empower follow-up Piercing shots.";
                break;
            case 5:
                roleTag = "Support - Combat Medic";
                passiveTitle = "Bedside Manner";
                passiveDesc = "After successfully healing an injured ally with missing HP, immediately recover 1 SP.";
                break;
            case 6:
                roleTag = "Support - Nature Controller";
                passiveTitle = "Nature's Force";
                passiveDesc = "After using a Class Skill, gains 1 stack of Catastrophe Naturelle! for amplified area impact.";
                break;
            case 7:
                roleTag = "Warrior - Berserk Finisher";
                passiveTitle = "The Berserker";
                passiveDesc = "Taking damage grants Hot Blooded lifesteal and +1 Anger. 2 Anger stacks unleash x2 Fury.";
                break;
            default:
                roleTag = "Tactical Unit";
                passiveTitle = "Innate Talent";
                passiveDesc = "Deploy this unit to test its tactical abilities in combat.";
                break;
        }
    }

    [System.Serializable] private class CatalogUnitListWrapper { public CatalogUnitDto[] items; }
    [System.Serializable] private class WeaponDefListWrapper   { public WeaponDefinitionDto[] items; }
    [System.Serializable] private class TrinketDefListWrapper  { public TrinketDefinitionDto[] items; }

    [System.Serializable]
    private class CatalogUnitDto
    {
        public int uId;
        public string unitName;
        public int passiveSkillId;
        public int[] classIds;
        public CatalogGradeStatsDto[] statsByGrade;
    }

    [System.Serializable]
    private class CatalogGradeStatsDto
    {
        public int grade;
        public int maxHP;
        public int maxSkillPoint;
        public int speed;
    }
}