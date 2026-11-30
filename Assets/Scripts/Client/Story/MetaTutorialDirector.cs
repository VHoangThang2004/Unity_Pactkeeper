using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Orchestrates the post-Chapter 0 guided meta-game onboarding across:
///   3_MainMenu -> 9_Gacha (Fixed 10x Pull) -> 3_MainMenu -> 7_UnitList -> 8_UnitConfig (Equip / Swap / Unequip / Re-equip).
/// Uses a full-screen raycast blocker (sortingOrder 900) + temporary target Canvas elevation (sortingOrder 950)
/// + dark-fantasy guidance card & Skip Tutorial escape (sortingOrder 960), registered via TutorialTargetRegistry.
/// </summary>
public class MetaTutorialDirector : MonoBehaviour
{
    private static MetaTutorialDirector _instance;

    private Canvas _blockerCanvas;
    private Image _dimmerImage;

    private Canvas _hudCanvas;
    private RectTransform _hudRoot;
    private RectTransform _highlightRing;
    private Image _highlightRingImage;
    private RectTransform _dialogCard;
    private TMP_Text _headerText;
    private TMP_Text _bodyText;
    private Button _skipButton;

    private BackendConfig _cachedConfig;
    private Coroutine _sceneFlowRoutine;

    // Elevated target restoration state
    private GameObject _elevatedTarget;
    private Canvas _targetCanvas;
    private bool _addedCanvas;
    private bool _prevOverrideSorting;
    private int _prevSortingOrder;
    private GraphicRaycaster _targetRaycaster;
    private bool _addedRaycaster;
    private readonly List<(Button button, bool prevInteractable)> _suppressedChildButtons = new();
    private readonly List<(Behaviour behaviour, bool prevEnabled)> _suppressedBehaviours = new();

    private static readonly Color DimmerVisibleColor = new Color(0.03f, 0.02f, 0.05f, 0.72f);
    private static readonly Color DimmerTransparentBlockColor = new Color(0f, 0f, 0f, 0.01f);

    private static void AutoBootstrap()
    {
        // Chapter 0 scenes C0_S4 (Main Menu -> Gacha), C0_S5 (UnitList), and C0_S6 (Scene 8 UnitConfig)
        // now drive the entire Gacha & UnitConfig onboarding directly through PlotSequencer.
    }

    public static MetaTutorialDirector EnsureInstance()
    {
        if (_instance != null)
            return _instance;

        var go = new GameObject("MetaTutorialDirector");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<MetaTutorialDirector>();
        return _instance;
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        BuildOverlayUI();
        HideOverlayImmediate();

        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
    }

    private void OnDestroy()
    {
        if (_instance == this)
            _instance = null;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        ClearElevatedTarget();
    }

    private void Update()
    {
        // Dev / presentation emergency shortcut (F9) in addition to the on-screen Skip Tutorial button
        if (_hudCanvas != null && _hudCanvas.gameObject.activeSelf &&
            Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame)
        {
            OnClickSkipTutorial();
        }
    }

    private void LateUpdate()
    {
        if (_hudCanvas == null || !_hudCanvas.gameObject.activeSelf)
            return;

        if (_elevatedTarget == null || !_elevatedTarget.activeInHierarchy)
        {
            if (_highlightRing != null)
                _highlightRing.gameObject.SetActive(false);
            return;
        }

        var targetRect = _elevatedTarget.GetComponent<RectTransform>();
        if (targetRect == null)
            return;

        UpdateHighlightAndDialogPlacement(targetRect);
    }

    private void OnSceneUnloaded(Scene scene)
    {
        ClearElevatedTarget();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive)
            return;

        RefreshForCurrentScene(null);
    }

    public void RefreshForCurrentScene(BackendConfig config)
    {
        if (config != null)
            _cachedConfig = config;

        if (_sceneFlowRoutine != null)
        {
            StopCoroutine(_sceneFlowRoutine);
            _sceneFlowRoutine = null;
        }

        ClearElevatedTarget();

        if (!PlayerSession.IsLoggedIn || TutorialContext.IsActive || !PlayerSession.IsMetaOnboardingActive)
        {
            HideOverlayImmediate();
            return;
        }

        string activeScene = SceneManager.GetActiveScene().name;
        switch (activeScene)
        {
            case "3_MainMenu":
                _sceneFlowRoutine = StartCoroutine(RunMainMenuFlow());
                break;
            case "9_Gacha":
                _sceneFlowRoutine = StartCoroutine(RunGachaFlow());
                break;
            case "7_UnitList":
                _sceneFlowRoutine = StartCoroutine(RunUnitListFlow());
                break;
            case "8_UnitConfig":
                _sceneFlowRoutine = StartCoroutine(RunUnitConfigFlow());
                break;
            default:
                HideOverlayImmediate();
                break;
        }
    }

    // =====================================================================
    // Scene 1: 3_MainMenu
    // =====================================================================

    private IEnumerator RunMainMenuFlow()
    {
        HideOverlayImmediate();

        // Wait for MainMenuManager & its profile/story check to settle
        MainMenuManager menu = null;
        float wait = 0f;
        while (wait < 15f)
        {
            if (TutorialContext.IsActive || !PlayerSession.IsLoggedIn)
            {
                HideOverlayImmediate();
                yield break;
            }

            if (menu == null)
                menu = FindAnyObjectByType<MainMenuManager>();

            var loadingObj = GameObject.Find("LoadingScreen");
            bool isLoading = loadingObj != null && loadingObj.activeInHierarchy;

            if (menu != null && !isLoading)
                break;

            wait += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return null;

        if (TutorialContext.IsActive || !PlayerSession.IsMetaOnboardingActive)
        {
            HideOverlayImmediate();
            yield break;
        }

        TryCaptureBackendConfig();

        if (PlayerSession.OnboardingStage == "NeedGacha")
        {
            Button gachaBtn = FindButtonByMethod("GoToGacha");
            if (gachaBtn == null)
            {
                Debug.LogWarning("[MetaTutorial] Could not find GoToGacha button on 3_MainMenu.");
                yield break;
            }

            RegisterAndSpotlight(
                gachaBtn.gameObject,
                "mainmenu_gacha",
                "SANCTUM SUMMONS",
                "You've earned 1,600 Starter Gems! Open the Gacha Hall to summon new allies and Tier-2 armaments for your squad.");

            while (SceneManager.GetActiveScene().name == "3_MainMenu" && PlayerSession.OnboardingStage == "NeedGacha")
                yield return null;
        }
        else if (PlayerSession.OnboardingStage == "NeedUnitConfig")
        {
            Button unitsBtn = FindButtonByMethod("GoToUnitList");
            if (unitsBtn == null)
            {
                Debug.LogWarning("[MetaTutorial] Could not find GoToUnitList button on 3_MainMenu.");
                yield break;
            }

            RegisterAndSpotlight(
                unitsBtn.gameObject,
                "mainmenu_units",
                "ARMING THE VANGUARD",
                "Your newly summoned weapons are ready! Open Units to select a warrior and configure their loadout.");

            while (SceneManager.GetActiveScene().name == "3_MainMenu" && PlayerSession.OnboardingStage == "NeedUnitConfig")
                yield return null;
        }

        HideOverlayImmediate();
    }

    // =====================================================================
    // Scene 2: 9_Gacha
    // =====================================================================

    private IEnumerator RunGachaFlow()
    {
        HideOverlayImmediate();

        GachaManager gacha = null;
        float wait = 0f;
        while (wait < 15f)
        {
            if (gacha == null)
                gacha = FindAnyObjectByType<GachaManager>();

            if (gacha != null &&
                (gacha.loadingScreen == null || !gacha.loadingScreen.IsVisible) &&
                gacha.roll10Button != null &&
                gacha.roll10Button.gameObject.activeInHierarchy &&
                gacha.roll10Button.interactable)
            {
                break;
            }

            wait += Time.unscaledDeltaTime;
            yield return null;
        }

        if (gacha == null)
            yield break;

        if (gacha.clientBackendConfig != null)
            _cachedConfig = gacha.clientBackendConfig;

        if (PlayerSession.OnboardingStage == "NeedGacha")
        {
            bool rollClicked = false;
            UnityEngine.Events.UnityAction onRoll10 = () => rollClicked = true;
            gacha.roll10Button.onClick.AddListener(onRoll10);

            RegisterAndSpotlight(
                gacha.roll10Button.gameObject,
                "gacha_pull10",
                "FIRST COVENANT SUMMON",
                "Perform a 10x Summon (1,500 Gems) to recruit a new warrior and unlock stat-boosting weapons!");

            while (!rollClicked &&
                   PlayerSession.OnboardingStage == "NeedGacha" &&
                   (gacha.resultsPanel == null || !gacha.resultsPanel.activeInHierarchy))
            {
                yield return null;
            }

            if (gacha.roll10Button != null)
                gacha.roll10Button.onClick.RemoveListener(onRoll10);

            // Let chest animation play unobstructed while blocking stray background clicks
            SetSilentBlockerWhileBusy();

            while (SceneManager.GetActiveScene().name == "9_Gacha" &&
                   (gacha.resultsPanel == null || !gacha.resultsPanel.activeInHierarchy))
            {
                // If an error popup occurred (e.g. network hiccup), let the player close it and retry Roll 10
                if (gacha.errorPanel != null && gacha.errorPanel.activeInHierarchy && gacha.errorCloseButton != null)
                {
                    RegisterAndSpotlight(
                        gacha.errorCloseButton.gameObject,
                        "gacha_close_error",
                        "CONNECTION RETRY",
                        "Close this notice and press 10x Summon again.");
                    yield return new WaitUntil(() => gacha.errorPanel == null || !gacha.errorPanel.activeInHierarchy);
                    if (PlayerSession.OnboardingStage == "NeedGacha" && gacha.roll10Button != null)
                    {
                        RegisterAndSpotlight(
                            gacha.roll10Button.gameObject,
                            "gacha_pull10",
                            "FIRST COVENANT SUMMON",
                            "Perform a 10x Summon (1,500 Gems) to recruit a new warrior and unlock stat-boosting weapons!");
                    }
                }
                yield return null;
            }

            // Results panel is now open -> wait briefly for flash fade, then spotlight Confirm/Close
            yield return new WaitForSecondsRealtime(0.35f);

            if (gacha.resultsCloseButton != null)
            {
                RegisterAndSpotlight(
                    gacha.resultsCloseButton.gameObject,
                    "gacha_close_result",
                    "RELICS ACQUIRED",
                    "Druid and Tier-2 class weapons have joined your arsenal! Close the summon results to continue.");

                yield return new WaitUntil(() => gacha.resultsPanel == null || !gacha.resultsPanel.activeInHierarchy);
            }
        }

        if (PlayerSession.OnboardingStage == "NeedUnitConfig" && SceneManager.GetActiveScene().name == "9_Gacha")
        {
            yield return null;
            Button backBtn = FindButtonByMethod("OnClickReturnMainMenu");
            if (backBtn != null)
            {
                RegisterAndSpotlight(
                    backBtn.gameObject,
                    "gacha_back",
                    "RETURN TO SANCTUM",
                    "Return to the Main Menu so we can equip your new weapons in the Unit Config chamber.");

                while (SceneManager.GetActiveScene().name == "9_Gacha" && PlayerSession.OnboardingStage == "NeedUnitConfig")
                    yield return null;
            }
        }

        HideOverlayImmediate();
    }

    // =====================================================================
    // Scene 3: 7_UnitList
    // =====================================================================

    private IEnumerator RunUnitListFlow()
    {
        HideOverlayImmediate();

        if (PlayerSession.OnboardingStage != "NeedUnitConfig" || TutorialContext.IsActive)
            yield break;

        UnitListManager ulm = null;
        float wait = 0f;
        while (wait < 15f)
        {
            if (ulm == null)
                ulm = FindAnyObjectByType<UnitListManager>();

            if (ulm != null && !ulm.IsBusy)
                break;

            wait += Time.unscaledDeltaTime;
            yield return null;
        }

        if (ulm == null)
            yield break;

        if (ulm.clientBackendConfig != null)
            _cachedConfig = ulm.clientBackendConfig;

        yield return null;

        // Prefer an active formation starter unit (uId 1..5) so it is guaranteed to own both Tier-1 & Tier-2 weapons
        UnitContainer targetUnit = null;
        if (ulm.formationSlots != null)
        {
            targetUnit = ulm.formationSlots.Find(s => s != null && !s.isEmpty && s.uId >= 1 && s.uId <= 5)
                      ?? ulm.formationSlots.Find(s => s != null && !s.isEmpty);
        }

        if (targetUnit == null && ulm.unitListItems != null)
        {
            targetUnit = ulm.unitListItems.Find(i => i != null && !i.isEmpty && i.uId >= 1 && i.uId <= 5)
                      ?? ulm.unitListItems.Find(i => i != null && !i.isEmpty);
        }

        if (targetUnit == null)
        {
            Debug.LogWarning("[MetaTutorial] No unit found in 7_UnitList.");
            yield break;
        }

        RegisterAndSpotlight(
            targetUnit.gameObject,
            "unitlist_target_unit",
            "SELECT A WARRIOR",
            "Click this warrior to enter the Unit Configuration chamber and attune their weapons.",
            protectUnitContainerClick: true);

        while (SceneManager.GetActiveScene().name == "7_UnitList" && PlayerSession.OnboardingStage == "NeedUnitConfig")
            yield return null;

        HideOverlayImmediate();
    }

    // =====================================================================
    // Scene 4: 8_UnitConfig (Select -> Equip -> Swap -> Unequip -> Re-equip)
    // =====================================================================

    private IEnumerator RunUnitConfigFlow()
    {
        HideOverlayImmediate();

        if (PlayerSession.OnboardingStage != "NeedUnitConfig" || TutorialContext.IsActive || UnitConfigManager.IsOverlay)
            yield break;

        UnitConfigManager mgr = null;
        float wait = 0f;
        while (wait < 15f)
        {
            if (mgr == null)
                mgr = FindAnyObjectByType<UnitConfigManager>();

            if (mgr != null && !mgr.IsBusy && mgr.CurrentUnit != null)
                break;

            wait += Time.unscaledDeltaTime;
            yield return null;
        }

        if (mgr == null || mgr.CurrentUnit == null)
            yield break;

        if (mgr.clientBackendConfig != null)
            _cachedConfig = mgr.clientBackendConfig;

        yield return null;

        // Primary target is Weapon slot; gracefully fall back to Trinket slot if < 2 weapons are available
        bool useWeaponSlot = mgr.AvailableWeapons != null && mgr.AvailableWeapons.Count >= 2 && mgr.weaponSlot != null;
        SlotConfig targetSlot = useWeaponSlot ? mgr.weaponSlot : mgr.trinketSlot;
        string slotLabel = useWeaponSlot ? "Weapon" : "Trinket";

        if (targetSlot == null)
            yield break;

        Button slotBtn = FindSlotButton(targetSlot, "OnClickSlot");
        if (slotBtn == null)
        {
            Debug.LogWarning("[MetaTutorial] Could not locate OnClickSlot button in 8_UnitConfig.");
            yield break;
        }

        // ── Step 1 & 2: Ensure an initial item is equipped ───────────────────
        if (!HasSlotEquipped(mgr, targetSlot))
        {
            while (SceneManager.GetActiveScene().name == "8_UnitConfig" &&
                   PlayerSession.OnboardingStage == "NeedUnitConfig" &&
                   !HasSlotEquipped(mgr, targetSlot))
            {
                if (mgr.IsBusy)
                {
                    SetSilentBlockerWhileBusy();
                    yield return null;
                    continue;
                }

                if (targetSlot.SelectOptionsPanel != null && targetSlot.SelectOptionsPanel.activeInHierarchy)
                {
                    yield return null;
                    OptionItem firstOpt = FindOptionItem(targetSlot, preferFirst: true);
                    if (firstOpt != null && firstOpt.EquipButton != null)
                    {
                        EnsureOptionVisibleInScroll(firstOpt.transform as RectTransform, scrollToTop: true);
                        RegisterAndSpotlight(
                            firstOpt.gameObject,
                            "unitconfig_option_1",
                            $"STEP 2/5 — EQUIP {slotLabel.ToUpperInvariant()}",
                            $"Select this {slotLabel.ToLowerInvariant()} to equip it onto your warrior.");
                    }
                }
                else
                {
                    slotBtn = FindSlotButton(targetSlot, "OnClickSlot");
                    if (slotBtn != null)
                    {
                        RegisterAndSpotlight(
                            slotBtn.gameObject,
                            "unitconfig_slot_weapon",
                            $"STEP 1/5 — SELECT {slotLabel.ToUpperInvariant()} SLOT",
                            $"Click the {slotLabel} slot to view compatible armaments in your inventory.");
                    }
                }

                yield return null;
            }
        }

        // ── Step 3: Swap to the second item (Tier-2 stat upgrade) ────────────
        string initialEquippedId = GetEquippedItemId(mgr, targetSlot);
        while (SceneManager.GetActiveScene().name == "8_UnitConfig" &&
               PlayerSession.OnboardingStage == "NeedUnitConfig")
        {
            if (mgr.IsBusy)
            {
                SetSilentBlockerWhileBusy();
                yield return null;
                continue;
            }

            string currentId = GetEquippedItemId(mgr, targetSlot);
            if (!string.IsNullOrEmpty(currentId) && currentId != initialEquippedId)
                break;

            if (targetSlot.SelectOptionsPanel != null && targetSlot.SelectOptionsPanel.activeInHierarchy)
            {
                yield return null;
                OptionItem swapOpt = FindOptionItem(targetSlot, preferFirst: false);
                if (swapOpt != null && swapOpt.EquipButton != null)
                {
                    EnsureOptionVisibleInScroll(swapOpt.transform as RectTransform, scrollToTop: true);
                    RegisterAndSpotlight(
                        swapOpt.gameObject,
                        "unitconfig_option_2",
                        $"STEP 3/5 — SWAP {slotLabel.ToUpperInvariant()}",
                        $"Switch to your newly summoned Tier-2 {slotLabel.ToLowerInvariant()} to boost combat stats!");
                }
            }
            else if (targetSlot.DescriptionPanel != null && targetSlot.DescriptionPanel.activeInHierarchy)
            {
                Button changeBtn = FindSlotButton(targetSlot, "OnClickChange");
                if (changeBtn != null)
                {
                    RegisterAndSpotlight(
                        changeBtn.gameObject,
                        "unitconfig_btn_change",
                        $"STEP 3/5 — SWAP {slotLabel.ToUpperInvariant()}",
                        "Press Change to compare options and swap to a stronger armament.");
                }
            }
            else
            {
                slotBtn = FindSlotButton(targetSlot, "OnClickSlot");
                if (slotBtn != null)
                {
                    RegisterAndSpotlight(
                        slotBtn.gameObject,
                        "unitconfig_slot_weapon",
                        $"STEP 3/5 — INSPECT & SWAP",
                        $"Click the {slotLabel} slot again to inspect your equipped gear and swap it.");
                }
            }

            yield return null;
        }

        // ── Step 4: Unequip the item ─────────────────────────────────────────
        while (SceneManager.GetActiveScene().name == "8_UnitConfig" &&
               PlayerSession.OnboardingStage == "NeedUnitConfig" &&
               HasSlotEquipped(mgr, targetSlot))
        {
            if (mgr.IsBusy)
            {
                SetSilentBlockerWhileBusy();
                yield return null;
                continue;
            }

            if (targetSlot.DescriptionPanel != null && targetSlot.DescriptionPanel.activeInHierarchy)
            {
                Button unequipBtn = FindSlotButton(targetSlot, "OnClickUnequip");
                if (unequipBtn != null)
                {
                    RegisterAndSpotlight(
                        unequipBtn.gameObject,
                        "unitconfig_btn_unequip",
                        "STEP 4/5 — UNEQUIP GEAR",
                        "Need to reassign gear to another warrior? Press Unequip to clear this slot.");
                }
            }
            else if (targetSlot.SelectOptionsPanel != null && targetSlot.SelectOptionsPanel.activeInHierarchy)
            {
                yield return null;
                OptionItem unequipOpt = FindUnequipOptionItem(targetSlot);
                if (unequipOpt != null)
                {
                    RegisterAndSpotlight(
                        unequipOpt.gameObject,
                        "unitconfig_btn_unequip",
                        "STEP 4/5 — UNEQUIP GEAR",
                        "Press Unequip to remove the current selection.");
                }
            }
            else
            {
                slotBtn = FindSlotButton(targetSlot, "OnClickSlot");
                if (slotBtn != null)
                {
                    RegisterAndSpotlight(
                        slotBtn.gameObject,
                        "unitconfig_slot_weapon",
                        "STEP 4/5 — UNEQUIP GEAR",
                        $"Open the {slotLabel} slot once more to practice unequipping gear.");
                }
            }

            yield return null;
        }

        // ── Step 5: Re-equip Tier-2 gear so warrior is battle-ready, then exit ─
        while (SceneManager.GetActiveScene().name == "8_UnitConfig" &&
               PlayerSession.OnboardingStage == "NeedUnitConfig" &&
               !HasSlotEquipped(mgr, targetSlot))
        {
            if (mgr.IsBusy)
            {
                SetSilentBlockerWhileBusy();
                yield return null;
                continue;
            }

            if (targetSlot.SelectOptionsPanel != null && targetSlot.SelectOptionsPanel.activeInHierarchy)
            {
                yield return null;
                OptionItem bestOpt = FindOptionItem(targetSlot, preferFirst: false);
                if (bestOpt != null)
                {
                    EnsureOptionVisibleInScroll(bestOpt.transform as RectTransform, scrollToTop: true);
                    RegisterAndSpotlight(
                        bestOpt.gameObject,
                        "unitconfig_option_2",
                        "STEP 5/5 — READY FOR BATTLE",
                        $"Equip your Tier-2 {slotLabel.ToLowerInvariant()} back so your warrior enters combat at full strength!");
                }
            }
            else
            {
                slotBtn = FindSlotButton(targetSlot, "OnClickSlot");
                if (slotBtn != null)
                {
                    RegisterAndSpotlight(
                        slotBtn.gameObject,
                        "unitconfig_slot_weapon",
                        "STEP 5/5 — RE-EQUIP & FINISH",
                        $"Click the {slotLabel} slot to re-equip your weapon before returning to the Sanctum.");
                }
            }

            yield return null;
        }

        // Persist onboarding completion immediately once the warrior is re-armed
        if (PlayerSession.OnboardingStage == "NeedUnitConfig")
        {
            PlayerSession.OnboardingStage = "Completed";
            StartCoroutine(PostCompleteOnboardingRoutine());
        }

        if (SceneManager.GetActiveScene().name == "8_UnitConfig")
        {
            Button returnBtn = FindButtonByMethod("OnClickReturnMainMenu") ?? FindButtonByMethod("OnClickReturnUnitList");
            if (returnBtn != null)
            {
                RegisterAndSpotlight(
                    returnBtn.gameObject,
                    "unitconfig_btn_save",
                    "ONBOARDING COMPLETE",
                    "Loadout saved! Return to the Sanctum—Story Chapters 1–4 and PvP Battle are now unlocked!");

                while (SceneManager.GetActiveScene().name == "8_UnitConfig" &&
                       _hudCanvas != null && _hudCanvas.gameObject.activeSelf)
                {
                    yield return null;
                }
            }
        }

        HideOverlayImmediate();
    }

    // =====================================================================
    // Slot & Button Lookup Helpers
    // =====================================================================

    private static bool HasSlotEquipped(UnitConfigManager mgr, SlotConfig slot)
    {
        if (mgr?.CurrentUnit == null || slot == null)
            return false;

        return slot.Type == SlotConfig.SlotType.Weapon
            ? mgr.CurrentUnit.equippedWeapon != null
            : mgr.CurrentUnit.equippedTrinket != null;
    }

    private static string GetEquippedItemId(UnitConfigManager mgr, SlotConfig slot)
    {
        if (mgr?.CurrentUnitDataWithUnlockedClass == null || slot == null)
            return string.Empty;

        return slot.Type == SlotConfig.SlotType.Weapon
            ? (mgr.CurrentUnitDataWithUnlockedClass.equippedOwnedWeaponId ?? string.Empty)
            : (mgr.CurrentUnitDataWithUnlockedClass.equippedOwnedTrinketId ?? string.Empty);
    }

    private static OptionItem FindOptionItem(SlotConfig slot, bool preferFirst)
    {
        if (slot == null || slot.OptionsContainer == null)
            return null;

        OptionItem chosen = null;
        foreach (Transform child in slot.OptionsContainer)
        {
            if (child == null || !child.gameObject.activeInHierarchy)
                continue;
            var opt = child.GetComponent<OptionItem>();
            if (opt == null || opt.IsUnequipOption || opt.IsCurrentlyEquipped)
                continue;

            chosen = opt;
            if (preferFirst)
                return chosen;
        }
        return chosen;
    }

    private static OptionItem FindUnequipOptionItem(SlotConfig slot)
    {
        if (slot == null || slot.OptionsContainer == null)
            return null;

        foreach (Transform child in slot.OptionsContainer)
        {
            if (child == null || !child.gameObject.activeInHierarchy)
                continue;
            var opt = child.GetComponent<OptionItem>();
            if (opt != null && opt.IsUnequipOption)
                return opt;
        }
        return null;
    }

    private static void EnsureOptionVisibleInScroll(RectTransform itemRect, bool scrollToTop)
    {
        if (itemRect == null) return;
        var scroll = itemRect.GetComponentInParent<ScrollRect>();
        if (scroll != null)
            scroll.verticalNormalizedPosition = scrollToTop ? 1f : 0f;
    }

    private static Button FindSlotButton(SlotConfig targetSlot, string methodName)
    {
        if (targetSlot == null) return null;
        var allButtons = FindObjectsByType<Button>(FindObjectsInactive.Include);
        foreach (var btn in allButtons)
        {
            if (btn == null || !btn.gameObject.activeInHierarchy)
                continue;

            int count = btn.onClick.GetPersistentEventCount();
            for (int i = 0; i < count; i++)
            {
                if (btn.onClick.GetPersistentTarget(i) == targetSlot &&
                    btn.onClick.GetPersistentMethodName(i) == methodName)
                {
                    return btn;
                }
            }
        }
        return null;
    }

    private static Button FindButtonByMethod(string methodName)
    {
        var allButtons = FindObjectsByType<Button>(FindObjectsInactive.Exclude);
        foreach (var btn in allButtons)
        {
            if (btn == null || !btn.gameObject.activeInHierarchy)
                continue;

            int count = btn.onClick.GetPersistentEventCount();
            for (int i = 0; i < count; i++)
            {
                if (btn.onClick.GetPersistentMethodName(i) == methodName)
                    return btn;
            }
        }
        return null;
    }

    private void TryCaptureBackendConfig()
    {
        if (_cachedConfig != null) return;
        var assets = Resources.FindObjectsOfTypeAll<BackendConfig>();
        if (assets != null && assets.Length > 0)
            _cachedConfig = assets[0];
    }

    // =====================================================================
    // Spotlight, Target Elevation & Completion API
    // =====================================================================

    private void RegisterAndSpotlight(
        GameObject targetGo,
        string registryKey,
        string header,
        string message,
        bool protectUnitContainerClick = false)
    {
        if (targetGo == null)
            return;

        if (_elevatedTarget == targetGo &&
            _hudCanvas != null && _hudCanvas.gameObject.activeSelf &&
            _bodyText != null && _bodyText.text == message)
        {
            return;
        }

        ClearElevatedTarget();
        Canvas.ForceUpdateCanvases();

        var tt = targetGo.GetComponent<TutorialTarget>();
        if (tt == null)
            tt = targetGo.AddComponent<TutorialTarget>();
        tt.Configure(registryKey);

        var resolved = TutorialTargetRegistry.Get(registryKey);
        GameObject finalGo = resolved != null ? resolved.gameObject : targetGo;

        _blockerCanvas.gameObject.SetActive(true);
        _dimmerImage.color = DimmerVisibleColor;
        _dimmerImage.raycastTarget = true;

        ElevateTarget(finalGo, protectUnitContainerClick);

        _hudCanvas.gameObject.SetActive(true);
        if (_dialogCard != null)
            _dialogCard.gameObject.SetActive(true);
        if (_headerText != null)
            _headerText.text = header;
        if (_bodyText != null)
            _bodyText.text = message;

        var rect = finalGo.GetComponent<RectTransform>();
        if (rect != null)
            UpdateHighlightAndDialogPlacement(rect);
    }

    private void SetSilentBlockerWhileBusy()
    {
        ClearElevatedTarget();
        if (_blockerCanvas != null)
        {
            _blockerCanvas.gameObject.SetActive(true);
            _dimmerImage.color = DimmerTransparentBlockColor;
            _dimmerImage.raycastTarget = true;
        }
        if (_highlightRing != null)
            _highlightRing.gameObject.SetActive(false);
        if (_dialogCard != null)
            _dialogCard.gameObject.SetActive(false);
    }

    private void ElevateTarget(GameObject targetGo, bool protectUnitContainerClick)
    {
        _elevatedTarget = targetGo;

        if (protectUnitContainerClick)
        {
            var drag = targetGo.GetComponent<UnitListDragHandler>();
            if (drag != null && drag.enabled)
            {
                _suppressedBehaviours.Add((drag, true));
                drag.enabled = false;
            }

            var childButtons = targetGo.GetComponentsInChildren<Button>(true);
            foreach (var b in childButtons)
            {
                if (b == null) continue;
                bool isOpenConfigBtn = false;
                int cnt = b.onClick.GetPersistentEventCount();
                for (int i = 0; i < cnt; i++)
                {
                    string m = b.onClick.GetPersistentMethodName(i);
                    if (m == "OnClick" || m == "OnClickConfigure")
                    {
                        isOpenConfigBtn = true;
                        break;
                    }
                }
                if (!isOpenConfigBtn && b.interactable)
                {
                    _suppressedChildButtons.Add((b, b.interactable));
                    b.interactable = false;
                }
            }
        }

        _targetCanvas = targetGo.GetComponent<Canvas>();
        if (_targetCanvas == null)
        {
            _targetCanvas = targetGo.AddComponent<Canvas>();
            _addedCanvas = true;
        }
        else
        {
            _addedCanvas = false;
            _prevOverrideSorting = _targetCanvas.overrideSorting;
            _prevSortingOrder = _targetCanvas.sortingOrder;
        }

        _targetCanvas.overrideSorting = true;
        _targetCanvas.sortingOrder = 950;

        _targetRaycaster = targetGo.GetComponent<GraphicRaycaster>();
        if (_targetRaycaster == null)
        {
            _targetRaycaster = targetGo.AddComponent<GraphicRaycaster>();
            _addedRaycaster = true;
        }
        else
        {
            _addedRaycaster = false;
        }
    }

    private void ClearElevatedTarget()
    {
        for (int i = 0; i < _suppressedChildButtons.Count; i++)
        {
            var (btn, prev) = _suppressedChildButtons[i];
            if (btn != null)
                btn.interactable = prev;
        }
        _suppressedChildButtons.Clear();

        for (int i = 0; i < _suppressedBehaviours.Count; i++)
        {
            var (beh, prev) = _suppressedBehaviours[i];
            if (beh != null)
                beh.enabled = prev;
        }
        _suppressedBehaviours.Clear();

        // Remove GraphicRaycaster BEFORE Canvas because GraphicRaycaster requires Canvas
        if (_addedRaycaster && _targetRaycaster != null)
        {
            DestroyImmediate(_targetRaycaster);
        }
        _targetRaycaster = null;
        _addedRaycaster = false;

        if (_targetCanvas != null)
        {
            if (_addedCanvas)
            {
                DestroyImmediate(_targetCanvas);
            }
            else
            {
                _targetCanvas.overrideSorting = _prevOverrideSorting;
                _targetCanvas.sortingOrder = _prevSortingOrder;
            }
        }
        _targetCanvas = null;
        _addedCanvas = false;
        _elevatedTarget = null;
    }

    private void HideOverlayImmediate()
    {
        ClearElevatedTarget();
        if (_blockerCanvas != null)
            _blockerCanvas.gameObject.SetActive(false);
        if (_hudCanvas != null)
            _hudCanvas.gameObject.SetActive(false);
    }

    private void OnClickSkipTutorial()
    {
        Debug.Log("[MetaTutorial] Skip Tutorial pressed — marking onboarding Completed.");
        PlayerSession.OnboardingStage = "Completed";
        if (_sceneFlowRoutine != null)
        {
            StopCoroutine(_sceneFlowRoutine);
            _sceneFlowRoutine = null;
        }
        HideOverlayImmediate();
        StartCoroutine(PostCompleteOnboardingRoutine());
    }

    private IEnumerator PostCompleteOnboardingRoutine()
    {
        TryCaptureBackendConfig();
        if (_cachedConfig == null || string.IsNullOrEmpty(PlayerSession.Token))
            yield break;

        using var req = new UnityWebRequest($"{_cachedConfig.backendUrl}/api/PlayerProfile/onboarding/complete", "POST");
        req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes("{}"));
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        _cachedConfig.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            Debug.LogWarning($"[MetaTutorial] Complete onboarding request failed: {req.error}");
    }

    // =====================================================================
    // Dynamic Dark-Fantasy Overlay UI Builder
    // =====================================================================

    private void UpdateHighlightAndDialogPlacement(RectTransform targetRect)
    {
        if (_hudRoot == null || targetRect == null)
            return;

        Canvas sourceCanvas = targetRect.GetComponentInParent<Canvas>();
        Camera uiCam = (sourceCanvas != null && sourceCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? sourceCanvas.worldCamera
            : null;

        Vector3[] corners = new Vector3[4];
        targetRect.GetWorldCorners(corners);
        Vector2 minScreen = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 maxScreen = new Vector2(float.MinValue, float.MinValue);

        for (int i = 0; i < 4; i++)
        {
            Vector2 sp = RectTransformUtility.WorldToScreenPoint(uiCam, corners[i]);
            minScreen = Vector2.Min(minScreen, sp);
            maxScreen = Vector2.Max(maxScreen, sp);
        }

        Vector2 centerScreen = (minScreen + maxScreen) * 0.5f;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_hudRoot, minScreen, null, out Vector2 minLocal) &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_hudRoot, maxScreen, null, out Vector2 maxLocal))
        {
            Vector2 centerLocal = (minLocal + maxLocal) * 0.5f;
            Vector2 sizeLocal = (maxLocal - minLocal) + new Vector2(22f, 22f);

            if (_highlightRing != null)
            {
                _highlightRing.gameObject.SetActive(true);
                _highlightRing.anchoredPosition = centerLocal;
                _highlightRing.sizeDelta = new Vector2(Mathf.Max(64f, sizeLocal.x), Mathf.Max(48f, sizeLocal.y));
                float pulse = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 5.5f);
                _highlightRing.localScale = new Vector3(pulse, pulse, 1f);
            }
        }

        if (_dialogCard != null && _dialogCard.gameObject.activeSelf)
        {
            bool targetInBottomHalf = centerScreen.y < (Screen.height * 0.5f);
            _dialogCard.anchoredPosition = targetInBottomHalf
                ? new Vector2(0f, 345f)
                : new Vector2(0f, -345f);
        }
    }

    private void BuildOverlayUI()
    {
        // 1. Blocker Canvas (sortingOrder = 900)
        var blockerGo = new GameObject("MetaTutorialBlockerCanvas");
        blockerGo.transform.SetParent(transform, false);
        _blockerCanvas = blockerGo.AddComponent<Canvas>();
        _blockerCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _blockerCanvas.sortingOrder = 900;

        var blockerScaler = blockerGo.AddComponent<CanvasScaler>();
        blockerScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        blockerScaler.referenceResolution = new Vector2(1920f, 1080f);
        blockerScaler.matchWidthOrHeight = 0.5f;
        blockerGo.AddComponent<GraphicRaycaster>();

        var dimmerGo = new GameObject("DimmerBlocker");
        dimmerGo.transform.SetParent(blockerGo.transform, false);
        var dimmerRect = dimmerGo.AddComponent<RectTransform>();
        dimmerRect.anchorMin = Vector2.zero;
        dimmerRect.anchorMax = Vector2.one;
        dimmerRect.sizeDelta = Vector2.zero;
        _dimmerImage = dimmerGo.AddComponent<Image>();
        _dimmerImage.color = DimmerVisibleColor;
        _dimmerImage.raycastTarget = true;

        // 2. HUD Canvas (sortingOrder = 960) — Highlight Ring, Dialog Card, Skip Button
        var hudGo = new GameObject("MetaTutorialHudCanvas");
        hudGo.transform.SetParent(transform, false);
        _hudCanvas = hudGo.AddComponent<Canvas>();
        _hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _hudCanvas.sortingOrder = 960;

        var hudScaler = hudGo.AddComponent<CanvasScaler>();
        hudScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        hudScaler.referenceResolution = new Vector2(1920f, 1080f);
        hudScaler.matchWidthOrHeight = 0.5f;
        hudGo.AddComponent<GraphicRaycaster>();
        _hudRoot = hudGo.GetComponent<RectTransform>();

        // Golden Spotlight Border Ring (4 thin edges so center is completely transparent)
        var ringGo = new GameObject("SpotlightFrame");
        ringGo.transform.SetParent(hudGo.transform, false);
        _highlightRing = ringGo.AddComponent<RectTransform>();
        _highlightRing.anchorMin = new Vector2(0.5f, 0.5f);
        _highlightRing.anchorMax = new Vector2(0.5f, 0.5f);
        _highlightRing.pivot = new Vector2(0.5f, 0.5f);
        _highlightRingImage = ringGo.AddComponent<Image>();
        _highlightRingImage.color = new Color32(0xF5, 0xC4, 0x51, 0x22);
        _highlightRingImage.raycastTarget = false;
        var ringOutline = ringGo.AddComponent<Outline>();
        ringOutline.effectColor = new Color32(0xFF, 0xD2, 0x64, 0xFF);
        ringOutline.effectDistance = new Vector2(4f, -4f);

        // Dark-Fantasy Dialog Card
        var cardGo = new GameObject("TutorialDialogCard");
        cardGo.transform.SetParent(hudGo.transform, false);
        _dialogCard = cardGo.AddComponent<RectTransform>();
        _dialogCard.anchorMin = new Vector2(0.5f, 0.5f);
        _dialogCard.anchorMax = new Vector2(0.5f, 0.5f);
        _dialogCard.pivot = new Vector2(0.5f, 0.5f);
        _dialogCard.sizeDelta = new Vector2(980f, 165f);
        _dialogCard.anchoredPosition = new Vector2(0f, -345f);

        var cardBg = cardGo.AddComponent<Image>();
        cardBg.color = new Color32(0x1B, 0x12, 0x0D, 0xF4);
        cardBg.raycastTarget = false;
        var cardOutline = cardGo.AddComponent<Outline>();
        cardOutline.effectColor = new Color32(0xD8, 0xA8, 0x4E, 0xFF);
        cardOutline.effectDistance = new Vector2(3f, -3f);

        var headerGo = new GameObject("HeaderText");
        headerGo.transform.SetParent(cardGo.transform, false);
        var headerRect = headerGo.AddComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0.5f, 1f);
        headerRect.anchoredPosition = new Vector2(0f, -14f);
        headerRect.sizeDelta = new Vector2(-56f, 32f);
        _headerText = headerGo.AddComponent<TextMeshProUGUI>();
        _headerText.fontSize = 20f;
        _headerText.fontStyle = FontStyles.Bold;
        _headerText.alignment = TextAlignmentOptions.Left;
        _headerText.color = new Color32(0xE8, 0xBA, 0x5A, 0xFF);
        _headerText.raycastTarget = false;

        var bodyGo = new GameObject("BodyText");
        bodyGo.transform.SetParent(cardGo.transform, false);
        var bodyRect = bodyGo.AddComponent<RectTransform>();
        bodyRect.anchorMin = new Vector2(0f, 0f);
        bodyRect.anchorMax = new Vector2(1f, 1f);
        bodyRect.offsetMin = new Vector2(28f, 16f);
        bodyRect.offsetMax = new Vector2(-28f, -50f);
        _bodyText = bodyGo.AddComponent<TextMeshProUGUI>();
        _bodyText.fontSize = 25f;
        _bodyText.alignment = TextAlignmentOptions.TopLeft;
        _bodyText.textWrappingMode = TextWrappingModes.Normal;
        _bodyText.color = new Color32(0xF5, 0xE8, 0xCE, 0xFF);
        _bodyText.raycastTarget = false;

        // Compact Skip Tutorial Button (Top-Right)
        var skipGo = new GameObject("SkipTutorialButton");
        skipGo.transform.SetParent(hudGo.transform, false);
        var skipRect = skipGo.AddComponent<RectTransform>();
        skipRect.anchorMin = new Vector2(1f, 1f);
        skipRect.anchorMax = new Vector2(1f, 1f);
        skipRect.pivot = new Vector2(1f, 1f);
        skipRect.anchoredPosition = new Vector2(-24f, -20f);
        skipRect.sizeDelta = new Vector2(168f, 44f);

        var skipImg = skipGo.AddComponent<Image>();
        skipImg.color = new Color32(0x2A, 0x1B, 0x14, 0xEB);
        skipImg.raycastTarget = true;
        var skipOutline = skipGo.AddComponent<Outline>();
        skipOutline.effectColor = new Color32(0xC9, 0x9B, 0x49, 0xFF);
        skipOutline.effectDistance = new Vector2(2f, -2f);

        _skipButton = skipGo.AddComponent<Button>();
        _skipButton.targetGraphic = skipImg;
        _skipButton.onClick.AddListener(OnClickSkipTutorial);

        var skipLabelGo = new GameObject("Label");
        skipLabelGo.transform.SetParent(skipGo.transform, false);
        var skipLabelRect = skipLabelGo.AddComponent<RectTransform>();
        skipLabelRect.anchorMin = Vector2.zero;
        skipLabelRect.anchorMax = Vector2.one;
        skipLabelRect.sizeDelta = Vector2.zero;
        var skipLabel = skipLabelGo.AddComponent<TextMeshProUGUI>();
        skipLabel.text = "Skip Tutorial";
        skipLabel.fontSize = 18f;
        skipLabel.fontStyle = FontStyles.Bold;
        skipLabel.alignment = TextAlignmentOptions.Center;
        skipLabel.color = new Color32(0xF0, 0xDC, 0xB4, 0xFF);
        skipLabel.raycastTarget = false;
    }
}
