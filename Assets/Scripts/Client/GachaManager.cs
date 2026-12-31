using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Networking;
using TMPro;

public class GachaManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] public SceneConfig sceneConfig;
    [SerializeField] public BackendConfig clientBackendConfig;
    [SerializeField] public UnitPrefabRegistry unitPrefabRegistry;
    [SerializeField] public ClassDefinitionRegistry classLibrary;
    [Header("Unit reveal card (same as the unit config screen)")]
    [SerializeField] private Sprite cardFront;
    [SerializeField] private Sprite cardBack;
    [SerializeField] private Sprite cardShadow;
    [SerializeField] private InspectCard inspectCardPrefab;
    [SerializeField] private Toggle skipToggle; // the hall's Skip toggle
    [SerializeField] public SkillLibrary skillLibrary;
    [SerializeField] public ClientEffectRegistry effectRegistry;
    [SerializeField] public WeaponDefinitionRegistry weaponRegistry;
    [SerializeField] public TrinketDefinitionRegistry trinketRegistry;

    [Header("Loading")]
    [SerializeField] public LoadingScreen loadingScreen;

    [Header("UI Display")]
    [SerializeField] private TextMeshProUGUI gemsText;

    [Header("Banners List")]
    [SerializeField] public Transform unitListContainer;
    [SerializeField] public GameObject unitContainerPrefab; // dùng cho banner list buttons (fallback)

    [Header("Gacha Result Card")]
    [Tooltip("Danh sách icon Gems theo mức số lượng. Sắp xếp tăng dần theo minAmount.\n"
           + "Ví dụ: 0 => UI1 (50 gems), 51 => UI2 (100 gems), 101 => UI3 (150+ gems)")]
    [SerializeField] private Sprite priceGem; // the one gem beside prices and balances; gemIcons are the big reward pictures
    [SerializeField] private GemIconEntry[] gemIcons = new GemIconEntry[3];

    [Header("Details Panel References")]
    [SerializeField] public Image bannerPromotionalImage;
    [SerializeField] public TMP_Text bannerTitleText;
    [SerializeField] public TMP_Text bannerDescText;
    [SerializeField] public TMP_Text bannerExpireTimeText;
    [SerializeField] public Button dropRatesButton;
    [SerializeField] public Button roll1Button;
    [SerializeField] public Button roll10Button;

    [Header("Rates Popup (Wired in Editor)")]
    [SerializeField] public GameObject ratesPanel;
    [SerializeField] public TMP_Text ratesText;
    [SerializeField] public Button ratesCloseButton;

    [Header("History Popup (Wired in Editor)")]
    [SerializeField] public Button viewHistoryButton;
    [SerializeField] public GameObject historyPanel;
    [SerializeField] public Transform historyContent;
    [SerializeField] public GameObject historyItemTemplate;
    [SerializeField] public Button historyCloseButton;

    [Header("Preview")]
    [SerializeField] private GameObject previewPanel;
    [SerializeField] private Button previewButton;
    [SerializeField] private Transform previewContainer;
    [SerializeField] private GameObject previewDetail;
    [SerializeField] private Button previewDetailCloseButton;
    [SerializeField] private Image unitPreviewImage;
    [SerializeField] private TMP_Text unitNameText;
    [SerializeField] private TMP_Text basicStatText;
    [SerializeField] private TMP_Text passiveText;

    [Header("Error Popup (Wired in Editor)")]
    [SerializeField] public GameObject errorPanel;
    [SerializeField] public TMP_Text errorText;
    [SerializeField] public Button errorCloseButton;

    [Header("Custom Banner Settings")]
    [SerializeField] public GachaBannerRegistry bannerRegistry;
    [SerializeField] public GameObject bannerButtonPrefab;

    private List<GachaBannerDto> activeBanners = new List<GachaBannerDto>();
    private GachaBannerDto selectedBanner;
    private TMP_FontAsset gameFont;

    private List<WeaponDefinitionDto> weaponDefinitions = new List<WeaponDefinitionDto>();
    private List<TrinketDefinitionDto> trinketDefinitions = new List<TrinketDefinitionDto>();
    // Each owned unit's unlocked classes (from the profile, kept up to date after pulls): a new class for an owned unit is a second class
    private readonly Dictionary<int, List<int>> ownedClasses = new Dictionary<int, List<int>>();
    private readonly Dictionary<RewardDto, GachaMailbox.UnitLook> pulledLooks = new Dictionary<RewardDto, GachaMailbox.UnitLook>();
    private List<PreviewUnitDto> unitCatalog = new List<PreviewUnitDto>();
    private List<PreviewClassDto> classCatalog = new List<PreviewClassDto>();
    private GameObject idleActor;
    private SpriteRenderer idleBody;
    private GameObject previewOutsideClick;
    private GameObject detailOutsideClick;
    private GachaPolishUI _polishUI;
    private GachaUnitPreviewModal _showcaseModal;
    private string _lastPullType = "Single";

    void Start()
    {
        // Initialize registries
        if (unitPrefabRegistry != null) unitPrefabRegistry.Init();
        if (classLibrary != null) classLibrary.Init();
        if (weaponRegistry != null) weaponRegistry.Init();
        if (trinketRegistry != null) trinketRegistry.Init();
        if (bannerRegistry != null) bannerRegistry.Init();
        if (skillLibrary != null) skillLibrary.Init();
        if (effectRegistry != null) effectRegistry.Init();

        // Try to capture font asset from the scene
        var existingText = FindAnyObjectByType<TMP_Text>();
        if (existingText != null) gameFont = existingText.font;

        // Setup UI panels dynamically as a fallback if not wired in Inspector
        SetupFallbacksIfNeeded();
        SetupHistoryPopupIfNeeded();
        if (previewPanel != null)
            previewPanel.SetActive(false);
        if (previewDetail != null)
            previewDetail.SetActive(false);
        if (previewButton != null)
            previewButton.onClick.AddListener(OnClickPreview);
        if (previewDetailCloseButton != null)
            previewDetailCloseButton.onClick.AddListener(ClosePreviewDetail);
        EnsurePreviewOutsideClick();

        // Phase 4: Visual polish & interactive Unit Showcase modal (client-side only)
        _polishUI = gameObject.GetOrAddComponent<GachaPolishUI>();
        _showcaseModal = gameObject.GetOrAddComponent<GachaUnitPreviewModal>();
        _polishUI.Initialize(this, priceGem, skipToggle);
        GachaMailbox.BindSkip(skipToggle);

        // Start initialization sequence
        StartCoroutine(InitSequence());
    }

    void SetupFallbacksIfNeeded()
    {
        if (bannerTitleText == null || bannerDescText == null || roll1Button == null || roll10Button == null)
        {
            Debug.Log("[GachaManager] Details Panel UI fields missing, setting up dynamically.");
            SetupDetailsPanel();
        }
        else
        {
            roll1Button.onClick.RemoveAllListeners();
            roll1Button.onClick.AddListener(OnClickRoll1);
            roll10Button.onClick.RemoveAllListeners();
            roll10Button.onClick.AddListener(OnClickRoll10);
            if (dropRatesButton != null)
            {
                dropRatesButton.onClick.RemoveAllListeners();
                dropRatesButton.onClick.AddListener(OnClickShowRates);
            }
        }

        if (ratesPanel == null)
        {
            Debug.Log("[GachaManager] Rates Panel missing, setting up dynamically.");
            SetupRatesPopup();
        }
        else if (ratesCloseButton != null)
        {
            ratesCloseButton.onClick.RemoveAllListeners();
            ratesCloseButton.onClick.AddListener(OnClickCloseRates);
        }

        if (errorPanel == null)
        {
            Debug.Log("[GachaManager] Error Panel missing, setting up dynamically.");
            SetupErrorPopup();
        }
        else if (errorCloseButton != null)
        {
            errorCloseButton.onClick.RemoveAllListeners();
            errorCloseButton.onClick.AddListener(OnClickCloseError);
        }
    }

    // Gacha scene startup sequence: loads item/unit catalogs, current gem balance,
    // and active banners from the backend, then binds the default banner UI.
    IEnumerator InitSequence()
    {
        // Reserve full-screen Tavern Loading Screen for Battle scenes; UI scenes use 0.15s black fade
        loadingScreen?.Hide();
        if (gemsText != null)
            gemsText.text = "---";

        Canvas rootCanvas = bannerPromotionalImage != null
            ? bannerPromotionalImage.GetComponentInParent<Canvas>()?.rootCanvas
            : FindAnyObjectByType<Canvas>()?.rootCanvas;
        Transform sceneHost = rootCanvas != null ? rootCanvas.transform : null;
        ComponentLoadingView.Show(sceneHost, "Loading Banners");
        _loadFailed = false;

        // 1. Fetch Weapon and Trinket definitions from the backend catalog
        yield return StartCoroutine(FetchCatalogDefinitions());
        yield return StartCoroutine(FetchUnitCatalog());

        // 2. Fetch Player Profile to render starting gems balance
        yield return StartCoroutine(FetchPlayerProfile());

        // 3. Fetch Active Summons Banners
        yield return StartCoroutine(FetchActiveBanners());

        // 4. Render Banners
        PopulateBannersList();

        // 5. Select Default Banner
        if (activeBanners.Count > 0)
        {
            SelectBanner(activeBanners.Find(b => b.id == OpenBannerId) ?? activeBanners[0]);
            OpenBannerId = null;
        }

        ComponentLoadingView.Hide(sceneHost);
        if (_loadFailed || activeBanners.Count == 0) ShowLoadProblem(sceneHost, _loadFailed);
    }

    IEnumerator FetchCatalogDefinitions()
    {
        using (var req = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/WeaponDefinition"))
        {
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<WeaponDefinitionWrapper>("{\"items\":" + req.downloadHandler.text + "}");
                if (wrapper != null && wrapper.items != null)
                    weaponDefinitions = new List<WeaponDefinitionDto>(wrapper.items);
            }
        }

        using (var req = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/TrinketDefinition"))
        {
            clientBackendConfig.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<TrinketDefinitionWrapper>("{\"items\":" + req.downloadHandler.text + "}");
                if (wrapper != null && wrapper.items != null)
                    trinketDefinitions = new List<TrinketDefinitionDto>(wrapper.items);
            }
        }
    }

    [System.Serializable] private class WeaponDefinitionWrapper { public WeaponDefinitionDto[] items; }
    [System.Serializable] private class TrinketDefinitionWrapper { public TrinketDefinitionDto[] items; }

    IEnumerator FetchPlayerProfile()
    {
        using var request = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/PlayerProfile");
        clientBackendConfig.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Gacha] FetchPlayerProfile failed: {request.error}");
            _loadFailed = true;
            yield break;
        }

        var profile = JsonUtility.FromJson<PlayerProfileResponse>(request.downloadHandler.text);
        if (!string.IsNullOrEmpty(profile.onboardingStage))
            PlayerSession.OnboardingStage = profile.onboardingStage;
        UpdateGemsDisplay(profile.gems);
        ownedClasses.Clear();
        if (profile.ownedUnits != null)
            foreach (OwnedUnitDto unit in profile.ownedUnits)
                if (unit != null) ownedClasses[unit.unitDefinitionUId] = new List<int>(unit.unlockedClassIds ?? new int[0]);
    }

    IEnumerator FetchActiveBanners()
    {
        using var request = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/gachabanner/active");
        clientBackendConfig.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Gacha] FetchActiveBanners failed: {request.error}");
            _loadFailed = true;
            yield break;
        }

        var wrapper = JsonUtility.FromJson<GachaBannersWrapper>("{\"items\":" + request.downloadHandler.text + "}");
        activeBanners = wrapper != null && wrapper.items != null ? new List<GachaBannerDto>(wrapper.items) : new List<GachaBannerDto>();
    }

    void UpdateGemsDisplay(int gems)
    {
        if (gemsText != null)
        {
            gemsText.text = gems.ToString();
        }
    }

    /// <summary>The banner to open with, set by the event sign on the main menu.</summary>
    public static string OpenBannerId;

    private bool _loadFailed;

    /// <summary>Tells why there is nothing to see, with a way out. Trying again only helps when the connection failed.</summary>
    internal void ShowLoadProblem(Transform host, bool failed)
    {
        RectTransform cover = UIBuild.Fill("LoadProblem", host);
        cover.offsetMax = new Vector2(0f, -150f); // the gems and the back button stay visible
        cover.gameObject.AddComponent<Image>().color = new Color32(0x0A, 0x06, 0x08, 0xC4);

        RectTransform window = UIBuild.Rect("Window", cover, 0f, 0f, 940f, 420f);
        window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f);
        window.anchoredPosition = new Vector2(0f, 85f);
        UIBuild.Picture(window, PactkeeperUISpriteKit.OrnatePanelDarkOak).type = Image.Type.Sliced;

        UIBuild.Text("Title", window, 70f, 90f, 800f, 56f, Loc.Get(LocTables.Gacha, failed ? LocKeys.Gacha.FetchBannersFailed : LocKeys.Gacha.NoActiveBanners),
            40f, new Color32(0xF3, 0xE6, 0xCC, 0xFF), TextAlignmentOptions.Center);
        UIBuild.Text("Text", window, 70f, 154f, 800f, 44f, failed ? Loc.Get(LocTables.Gacha, LocKeys.Gacha.ConnectionError) : "Please come back later.",
            28f, new Color32(0xC0, 0xAD, 0x90, 0xFF), TextAlignmentOptions.Center);

        ProblemButton(window, failed ? 140f : 320f, "Back", false, OnClickReturnMainMenu);
        if (failed) ProblemButton(window, 500f, "Try again", true, () =>
        {
            Destroy(cover.gameObject);
            StartCoroutine(InitSequence());
        });
    }

    private static void ProblemButton(Transform window, float x, string label, bool gold, System.Action onClick)
    {
        Image image = UIBuild.Rect(label, window, x, 260f, 300f, 84f).gameObject.AddComponent<Image>();
        if (gold) PactkeeperUISpriteKit.ApplyGoldButton(image);
        else PactkeeperUISpriteKit.ApplyWoodButton(image);
        UIBuild.Text("Label", image.transform, 24f, 12f, 252f, 58f, label, 32f,
            gold ? new Color32(0x2B, 0x1C, 0x12, 0xFF) : new Color32(0xF3, 0xE6, 0xCC, 0xFF), TextAlignmentOptions.Center);
        UIBuild.Button(image, onClick);
    }

    void PopulateBannersList()
    {
        if (unitListContainer == null) return;

        foreach (Transform child in unitListContainer)
        {
            Destroy(child.gameObject);
        }

        for (int i = 0; i < activeBanners.Count; i++)
        {
            var banner = activeBanners[i];
            
            // Determine which prefab to use (custom banner button vs original unit card container)
            GameObject usePrefab = (bannerButtonPrefab != null) ? bannerButtonPrefab : unitContainerPrefab;
            GameObject itemGo = Instantiate(usePrefab, unitListContainer);
            itemGo.name = $"BannerItem_{i}";

            GachaBannerButton bannerBtn = itemGo.GetComponent<GachaBannerButton>();
            if (bannerBtn != null && bannerRegistry != null)
            {
                var art = bannerRegistry.GetArt(banner.id, banner.name);
                bannerBtn.Setup(art?.listButtonArt);
                
                Button btn = bannerBtn.button;
                if (btn == null) btn = itemGo.GetComponent<Button>();
                if (btn != null)
                {
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => SelectBanner(banner));
                }
            }
            else
            {
                UnitContainer container = itemGo.GetComponent<UnitContainer>();
                if (container != null)
                {
                    Sprite bannerIcon = null;
                    var featured = System.Array.Find(banner.items, x => x.isFeatured);
                    if (featured == null && banner.items.Length > 0) featured = banner.items[0];
                    if (featured != null)
                    {
                        bannerIcon = GetRewardIcon(featured.reward);
                    }

                    container.Setup(
                        banner.id,
                        i,
                        bannerIcon,
                        banner.name,
                        null,
                        null,
                        false
                    );
                }

                Button btn = itemGo.GetComponent<Button>();
                if (btn == null) btn = itemGo.GetComponentInChildren<Button>();
                if (btn != null)
                {
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => SelectBanner(banner));
                }
            }
        }
    }

    static string FormatBannerTime(GachaBannerDto banner)
    {
        if (banner == null || string.IsNullOrEmpty(banner.expiryDate))
            return "Permanent Banner";

        if (!System.DateTime.TryParse(
                banner.expiryDate,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind,
                out System.DateTime end))
            return "Permanent Banner";

        System.TimeSpan remain = end.ToUniversalTime() - System.DateTime.UtcNow;
        if (remain.TotalHours < 1)
            return "This Banner will end in: 0 days 0 hours";

        int days = (int)remain.TotalDays;
        int hours = remain.Hours;
        return $"This Banner will end in: {days} days {hours} hours";
    }

    public void SelectBanner(GachaBannerDto banner)
    {
        selectedBanner = banner;
        if (selectedBanner == null) return;

        Debug.Log($"[GachaManager] Selected Banner: {banner.name}");
        GachaPolishUI.MarkSelectedBanner(unitListContainer, activeBanners.IndexOf(banner));

        if (bannerTitleText != null) bannerTitleText.text = banner.name;
        if (bannerDescText != null) bannerDescText.text = banner.description;
        if (bannerExpireTimeText != null) bannerExpireTimeText.text = GachaPolishUI.FormatCompactBannerTimer(banner);
        _polishUI?.RefreshBannerOverlay(banner, priceGem);

        if (bannerPromotionalImage != null)
        {
            Sprite customPromoSprite = null;
            if (bannerRegistry != null)
            {
                var art = bannerRegistry.GetArt(banner.id, banner.name);
                if (art != null) customPromoSprite = art.Value.promoArt;
            }

            if (customPromoSprite != null)
            {
                bannerPromotionalImage.sprite = customPromoSprite;
                bannerPromotionalImage.color = Color.white;
            }
            else
            {
                var featured = System.Array.Find(banner.items, x => x.isFeatured);
                if (featured == null && banner.items.Length > 0) featured = banner.items[0];
                if (featured != null)
                {
                    bannerPromotionalImage.sprite = GetRewardIcon(featured.reward);
                    bannerPromotionalImage.color = Color.white;
                }
                else
                {
                    bannerPromotionalImage.sprite = null;
                    bannerPromotionalImage.color = new Color(0.2f, 0.2f, 0.25f, 1f);
                }
            }
        }

        if (previewPanel != null && previewPanel.activeSelf)
            ShowPreviewUnits();
    }

    public void OnClickPreview()
    {
        if (selectedBanner == null)
            return;

        if (_showcaseModal != null)
        {
            if (previewPanel != null) previewPanel.SetActive(false);
            if (previewDetail != null) previewDetail.SetActive(false);

            var models = BuildShowcaseModelsForBanner(selectedBanner);
            if (models.Count > 0)
            {
                Canvas canvas = roll1Button != null
                    ? roll1Button.GetComponentInParent<Canvas>()
                    : FindAnyObjectByType<Canvas>();
                if (canvas != null)
                {
                    _showcaseModal.Open(canvas, models, 0);
                    return;
                }
            }
        }

        // Legacy fallback if modal cannot be built
        if (previewPanel == null)
            return;
        bool show = !previewPanel.activeSelf;
        previewPanel.SetActive(show);
        SetOutsideClick(previewOutsideClick, previewPanel, show);
        if (show)
            ShowPreviewUnits();
        else
            ClosePreviewDetail();
    }

    private List<GachaUnitPreviewModal.ShowcaseUnitModel> BuildShowcaseModelsForBanner(GachaBannerDto banner)
    {
        var result = new List<GachaUnitPreviewModal.ShowcaseUnitModel>();
        var orderedIds = new List<int>();
        var seen = new HashSet<int>();

        // 1. Featured units first
        if (banner?.items != null)
        {
            foreach (var item in banner.items)
            {
                if (item?.reward == null || item.reward.type != "Unit" || !item.isFeatured) continue;
                if (seen.Add(item.reward.definitionId))
                    orderedIds.Add(item.reward.definitionId);
            }
            // 2. Other units in banner pool
            foreach (var item in banner.items)
            {
                if (item?.reward == null || item.reward.type != "Unit") continue;
                if (seen.Add(item.reward.definitionId))
                    orderedIds.Add(item.reward.definitionId);
            }
        }

        // 3. Fallback to unit catalog if banner has no unit items yet
        if (orderedIds.Count == 0 && unitCatalog != null)
        {
            foreach (var u in unitCatalog)
            {
                if (u != null && seen.Add(u.uId))
                    orderedIds.Add(u.uId);
            }
        }

        foreach (int unitId in orderedIds)
        {
            var model = BuildSingleShowcaseModel(unitId);
            if (model != null)
                result.Add(model);
        }

        return result;
    }

    private GachaUnitPreviewModal.ShowcaseUnitModel BuildSingleShowcaseModel(int unitId)
    {
        PreviewUnitDto unit = FindPreviewUnit(unitId);
        PreviewGradeStatsDto stats = null;
        if (unit?.statsByGrade != null)
        {
            foreach (var entry in unit.statsByGrade)
            {
                if (entry != null && entry.grade == 1) { stats = entry; break; }
            }
            if (stats == null && unit.statsByGrade.Length > 0)
                stats = unit.statsByGrade[0];
        }

        int primaryClassId = (unit?.classIds != null && unit.classIds.Length > 0) ? unit.classIds[0] : 1;
        string displayName = GetRewardName(new RewardDto { type = "Unit", definitionId = unitId });
        displayName = UnitPrefabRegistry.NormalizeUnitDisplayName(displayName);

        var statUnit = new UnitData
        {
            MaxHP = stats != null ? stats.maxHP : 4,
            MaxSkillPoint = stats != null ? stats.maxSkillPoint : 2,
            Speed = stats != null ? stats.speed : 110,
            DamageMultiplier = stats != null ? stats.damageMultiplier : 100,
            DamageReduction = stats != null ? stats.damageReduction : 0
        };

        SkillDefinition passive = unit != null && skillLibrary != null ? skillLibrary.Get(unit.passiveSkillId) : null;
        string passiveName = passive != null && !string.IsNullOrEmpty(passive.skillName) ? passive.skillName : "Tactical Trait";
        string passiveBody = passive != null && !string.IsNullOrEmpty(passive.description) ? passive.description : "";
        if (passive != null && effectRegistry != null)
        {
            string effects = effectRegistry.Describe(passive.effectIds, statUnit);
            if (!string.IsNullOrEmpty(effects))
                passiveBody = string.IsNullOrEmpty(passiveBody) ? effects : (passiveBody + "\n" + effects);
        }
        if (string.IsNullOrWhiteSpace(passiveBody))
            passiveBody = "Signature combat trait active throughout battle.";
        else
        {
            // Strip redundant leading "Passive" header line so passive rules start immediately
            string trimmed = passiveBody.Trim();
            if (trimmed.StartsWith("Passive\n", System.StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring("Passive\n".Length).TrimStart();
            else if (trimmed.StartsWith("Passive\r\n", System.StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring("Passive\r\n".Length).TrimStart();
            passiveBody = trimmed;
        }

        var model = new GachaUnitPreviewModal.ShowcaseUnitModel
        {
            uId = unitId,
            displayName = displayName,
            primaryClassId = primaryClassId,
            rarityStars = 5,
            archetypeTag = ResolveArchetypeTag(primaryClassId),
            hp = statUnit.MaxHP,
            speed = statUnit.Speed,
            maxSp = statUnit.MaxSkillPoint,
            passiveTitle = passiveName,
            passiveDesc = passiveBody.Replace("\u2014", "-"),
            unitPrefab = unitPrefabRegistry != null ? unitPrefabRegistry.Get(unitId) : null,
            fallbackSprite = GetRewardIcon(new RewardDto { type = "Unit", definitionId = unitId }),
            isRateUp = IsRateUpUnit(unitId)
        };

        // 3 Skill slots: Movement, Class Skill, Weapon Skill
        PreviewClassDto cls = classCatalog != null ? classCatalog.Find(c => c != null && c.classId == primaryClassId) : null;
        if (cls != null)
        {
            if (cls.movementSkillId > 0)
            {
                var moveEntry = BuildShowcaseSkillEntry("Movement", cls.movementSkillId, statUnit);
                if (moveEntry != null) model.skills.Add(moveEntry);
            }
            if (cls.classSkillId > 0)
            {
                var clsEntry = BuildShowcaseSkillEntry("Class Skill", cls.classSkillId, statUnit);
                if (clsEntry != null) model.skills.Add(clsEntry);
            }
        }

        // Signature / class-matching Weapon Skill
        WeaponDefinitionDto matchingWeapon = weaponDefinitions != null
            ? weaponDefinitions.Find(w => w != null && w.classId == primaryClassId && w.skillId > 0)
            : null;
        if (matchingWeapon != null)
        {
            var weapEntry = BuildShowcaseSkillEntry("Weapon Skill", matchingWeapon.skillId, statUnit);
            if (weapEntry != null)
            {
                if (weapEntry.icon == null && weaponRegistry != null)
                    weapEntry.icon = weaponRegistry.GetIcon(matchingWeapon.weaponId);
                model.skills.Add(weapEntry);
            }
        }

        return model;
    }

    private GachaUnitPreviewModal.ShowcaseSkillEntry BuildShowcaseSkillEntry(string slotLabel, int skillId, UnitData statUnit)
    {
        SkillDefinition skill = skillLibrary != null ? skillLibrary.Get(skillId) : null;
        if (skill == null) return null;

        string timingBadge = "DELAYED";
        Color32 timingColor = new Color32(0xF5, 0xA6, 0x23, 0xFF);
        var aoeCells = new List<Vector2Int>();

        if (skill.effectIds != null && skill.effectIds.Length > 0 && effectRegistry != null)
        {
            ClientActiveEffectBase eff = effectRegistry.Get(skill.effectIds[0]);
            if (eff != null)
            {
                if (eff.InstantType == InstantType.Instant)
                {
                    timingBadge = "INSTANT";
                    timingColor = new Color32(0x4E, 0xE2, 0xC0, 0xFF);
                }
                else if (eff.InstantType == InstantType.HalfInstant)
                {
                    timingBadge = "HALF";
                    timingColor = new Color32(0x6D, 0xB8, 0xFF, 0xFF);
                }
                if (eff.aoePattern != null && eff.aoePattern.cells != null)
                    aoeCells.AddRange(eff.aoePattern.cells);
            }
        }

        var targetCells = new List<Vector2Int>();
        if (skill.targetPattern != null && skill.targetPattern.cells != null)
            targetCells.AddRange(skill.targetPattern.cells);

        string desc = !string.IsNullOrEmpty(skill.description) ? skill.description : "";
        if (effectRegistry != null && skill.effectIds != null && skill.effectIds.Length > 0)
        {
            string effDesc = effectRegistry.Describe(skill.effectIds, statUnit);
            if (!string.IsNullOrEmpty(effDesc))
                desc = string.IsNullOrEmpty(desc) ? effDesc : (desc + "\n" + effDesc);
        }

        return new GachaUnitPreviewModal.ShowcaseSkillEntry
        {
            slotLabel = slotLabel,
            skillName = !string.IsNullOrEmpty(skill.skillName) ? skill.skillName : slotLabel,
            icon = skill.icon,
            timingBadge = timingBadge,
            timingColor = timingColor,
            description = (string.IsNullOrWhiteSpace(desc) ? "Tactical combat ability." : desc).Replace("\u2014", "-"),
            spCost = skill.skillPointCost,
            targetCells = targetCells,
            aoeCells = aoeCells
        };
    }

    private static string ResolveArchetypeTag(int classId)
    {
        return classId switch
        {
            1 => "Assassin - High-Ground Burst",
            2 => "Tank - Shield Vanguard",
            3 => "Warrior - Frontline Bruiser",
            4 => "Archer - Long-Range Precision",
            5 => "Mage - Arcane Control",
            6 => "Support - Nature Tactician",
            7 => "Warrior - Frontline Berserker",
            _ => "Tactical Specialist"
        };
    }

    void ClosePreviewDetail()
    {
        if (previewDetail != null)
            previewDetail.SetActive(false);
        SetOutsideClick(detailOutsideClick, previewDetail, false);
        if (idleActor != null)
            Destroy(idleActor);
        idleActor = null;
        idleBody = null;
    }

    void EnsurePreviewOutsideClick()
    {
        previewOutsideClick = CreateOutsideClick(previewPanel, "PreviewOutsideClick", ClosePreviewPanel);
        detailOutsideClick = CreateOutsideClick(previewDetail, "PreviewDetailOutsideClick", ClosePreviewDetail);
    }

    void ClosePreviewPanel()
    {
        if (previewPanel != null)
            previewPanel.SetActive(false);
        SetOutsideClick(previewOutsideClick, previewPanel, false);
        ClosePreviewDetail();
    }

    GameObject CreateOutsideClick(GameObject panel, string name, System.Action close)
    {
        if (panel == null || panel.transform.parent == null)
            return null;

        GameObject click = new GameObject(name, typeof(RectTransform));
        click.transform.SetParent(panel.transform.parent, false);

        RectTransform rect = click.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = click.AddComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0f);

        Button button = click.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => close());

        CanvasGroup group = click.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
        return click;
    }

    void SetOutsideClick(GameObject click, GameObject panel, bool open)
    {
        if (click == null || panel == null)
            return;

        click.transform.SetSiblingIndex(panel.transform.GetSiblingIndex());
        CanvasGroup group = click.GetComponent<CanvasGroup>();
        if (group == null)
            return;
        group.blocksRaycasts = open;
        group.interactable = open;
    }

    void ShowPreviewUnits()
    {
        if (previewContainer == null || selectedBanner == null || selectedBanner.items == null)
            return;

        foreach (Transform child in previewContainer)
            Destroy(child.gameObject);

        bool limited = false;
        var units = new List<BannerItemDto>();
        var seen = new HashSet<int>();
        foreach (BannerItemDto item in selectedBanner.items)
        {
            if (item == null || item.reward == null || item.reward.type != "Unit")
                continue;
            if (!seen.Add(item.reward.definitionId))
                continue;
            if (item.isFeatured)
                limited = true;
            units.Add(item);
        }

        if (unitContainerPrefab == null)
            return;

        foreach (BannerItemDto item in units)
        {
            if (limited && !item.isFeatured)
                continue;

            int unitId = item.reward.definitionId;
            GameObject cardGo = Instantiate(unitContainerPrefab, previewContainer);
            UnitContainer container = cardGo.GetComponent<UnitContainer>();
            if (container != null)
            {
                Sprite fullFrame = null;
                Sprite halfFrame = null;
                PreviewUnitDto definition = FindPreviewUnit(unitId);
                if (classLibrary != null && definition != null && definition.classIds != null)
                {
                    if (definition.classIds.Length > 0)
                        fullFrame = classLibrary.GetFullFrame(definition.classIds[0]);
                    if (definition.classIds.Length > 1)
                        halfFrame = classLibrary.GetHalfFrame(definition.classIds[1]);
                }

                container.Setup(
                    "preview",
                    unitId,
                    GetRewardIcon(item.reward),
                    GetRewardName(item.reward),
                    fullFrame,
                    halfFrame,
                    false);
            }

            Button button = cardGo.GetComponent<Button>();
            if (button == null)
                button = cardGo.GetComponentInChildren<Button>();
            if (button == null)
                button = cardGo.AddComponent<Button>();
            button.onClick.AddListener(() => ShowUnitDetail(unitId));
        }

        StartCoroutine(ResetPreviewScroll());
    }

    PreviewUnitDto FindPreviewUnit(int unitId)
    {
        if (unitCatalog == null)
            return null;

        foreach (PreviewUnitDto unit in unitCatalog)
        {
            if (unit != null && unit.uId == unitId)
                return unit;
        }

        return null;
    }

    IEnumerator ResetPreviewScroll()
    {
        yield return null;
        RectTransform content = previewContainer as RectTransform;
        if (content != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        ScrollRect scroll = previewPanel != null ? previewPanel.GetComponent<ScrollRect>() : null;
        if (scroll != null)
            scroll.horizontalNormalizedPosition = 0f;
    }

    IEnumerator FetchUnitCatalog()
    {
        using (var request = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/UnitDefinition"))
        {
            clientBackendConfig.SetHeaders(request, PlayerSession.Token);
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
            {
                var wrapped = JsonUtility.FromJson<PreviewUnitListDto>("{\"items\":" + request.downloadHandler.text + "}");
                unitCatalog = wrapped != null && wrapped.items != null
                    ? new List<PreviewUnitDto>(wrapped.items)
                    : new List<PreviewUnitDto>();
            }
            else
                Debug.LogError($"[Gacha] Unit catalog failed: {request.error}");
        }

        using (var request = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/ClassDefinition"))
        {
            clientBackendConfig.SetHeaders(request, PlayerSession.Token);
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
            {
                var wrapped = JsonUtility.FromJson<PreviewClassListDto>("{\"items\":" + request.downloadHandler.text + "}");
                classCatalog = wrapped != null && wrapped.items != null
                    ? new List<PreviewClassDto>(wrapped.items)
                    : new List<PreviewClassDto>();
            }
            else
                Debug.LogError($"[Gacha] Class catalog failed: {request.error}");
        }
    }

    void LateUpdate()
    {
        if (idleBody == null || unitPreviewImage == null || idleBody.sprite == null)
            return;
        if (previewDetail != null && !previewDetail.activeInHierarchy)
            return;
        unitPreviewImage.sprite = idleBody.sprite;
        unitPreviewImage.color = Color.white;
    }

    void ShowUnitDetail(int unitId)
    {
        if (previewDetail == null)
            return;

        PreviewUnitDto unit = unitCatalog.Find(u => u.uId == unitId);

        PreviewGradeStatsDto stats = null;
        if (unit != null && unit.statsByGrade != null)
        {
            foreach (PreviewGradeStatsDto entry in unit.statsByGrade)
            {
                if (entry != null && entry.grade == 1)
                    stats = entry;
            }
            if (stats == null && unit.statsByGrade.Length > 0)
                stats = unit.statsByGrade[0];
        }

        SkillDefinition passive = unit != null && skillLibrary != null ? skillLibrary.Get(unit.passiveSkillId) : null;
        string passiveName = passive != null ? passive.skillName : "-";
        string passiveBody = passive != null ? passive.description ?? "" : "";
        if (passive != null && effectRegistry != null)
        {
            var statUnit = new UnitData
            {
                MaxHP = stats != null ? stats.maxHP : 0,
                MaxSkillPoint = stats != null ? stats.maxSkillPoint : 0,
                Speed = stats != null ? stats.speed : 0,
                DamageMultiplier = stats != null ? stats.damageMultiplier : 100,
                DamageReduction = stats != null ? stats.damageReduction : 0
            };
            string effects = effectRegistry.Describe(passive.effectIds, statUnit);
            if (!string.IsNullOrEmpty(effects))
                passiveBody = (passiveBody + "\n" + effects).Trim();
        }

        string statsText = stats == null
            ? "-"
            : Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.HpFormat, stats.maxHP) + "\n"
              + Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.SpFormat, stats.maxSkillPoint) + "\n"
              + Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.SpeedFormat, stats.speed) + "\n"
              + Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.DmgPercentFormat, stats.damageMultiplier) + "\n"
              + Loc.Format(LocTables.UnitConfig, LocKeys.UnitConfig.DmgReductionFormat, stats.damageReduction);

        if (unitNameText != null)
            unitNameText.text = GetRewardName(new RewardDto { type = "Unit", definitionId = unitId });
        RefreshDetailRateUpTag(IsRateUpUnit(unitId));
        if (basicStatText != null)
            basicStatText.text = statsText;
        if (passiveText != null)
            passiveText.text = (passiveName + "\n" + passiveBody).Trim();

        PlayUnitIdle(unitId);
        previewDetail.SetActive(true);
        previewDetail.transform.SetAsLastSibling();
        SetOutsideClick(detailOutsideClick, previewDetail, true);
    }

    bool IsRateUpUnit(int unitId)
    {
        if (selectedBanner == null || selectedBanner.items == null)
            return false;

        bool limited = false;
        bool featured = false;
        foreach (BannerItemDto item in selectedBanner.items)
        {
            if (item == null || !item.isFeatured)
                continue;
            limited = true;
            if (item.reward != null
                && string.Equals(item.reward.type, "Unit", System.StringComparison.OrdinalIgnoreCase)
                && item.reward.definitionId == unitId)
                featured = true;
        }

        return limited && featured;
    }

    void RefreshDetailRateUpTag(bool show)
    {
        if (unitNameText == null)
            return;

        Transform parent = unitNameText.transform.parent;
        Transform existing = parent != null ? parent.Find("RateUpTag") : null;
        if (!show)
        {
            if (existing != null)
                existing.gameObject.SetActive(false);
            return;
        }

        GameObject tag = existing != null ? existing.gameObject : CreateRateUpTag(parent);
        tag.SetActive(true);

        var nameRt = unitNameText.rectTransform;
        var tagRt = tag.GetComponent<RectTransform>();
        tagRt.anchorMin = nameRt.anchorMin;
        tagRt.anchorMax = nameRt.anchorMax;
        tagRt.pivot = new Vector2(0f, 0.5f);
        tagRt.sizeDelta = new Vector2(92f, 28f);
        tagRt.anchoredPosition = nameRt.anchoredPosition + new Vector2(nameRt.sizeDelta.x * 0.5f + 8f, 0f);
    }

    static GameObject CreateRateUpTag(Transform parent)
    {
        var tag = new GameObject("RateUpTag", typeof(RectTransform), typeof(Image));
        tag.transform.SetParent(parent, false);

        var image = tag.GetComponent<Image>();
        image.color = new Color32(0xC4, 0x8A, 0x12, 0xFF);
        image.raycastTarget = false;

        var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelGo.transform.SetParent(tag.transform, false);
        var labelRt = labelGo.GetComponent<RectTransform>();
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = Vector2.zero;
        labelRt.offsetMax = Vector2.zero;

        var label = labelGo.GetComponent<TextMeshProUGUI>();
        label.text = "Rate-Up";
        label.fontSize = 16f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color32(0x2B, 0x1B, 0x08, 0xFF);
        label.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null)
            label.font = TMP_Settings.defaultFontAsset;

        return tag;
    }

    void PlayUnitIdle(int unitId)
    {
        if (idleActor != null)
            Destroy(idleActor);
        idleActor = null;
        idleBody = null;

        GameObject prefab = unitPrefabRegistry != null ? unitPrefabRegistry.Get(unitId) : null;
        if (prefab == null)
            return;

        idleActor = Instantiate(prefab);
        idleActor.name = "PreviewIdleActor";
        idleActor.transform.position = new Vector3(0f, -300f, 0f);
        foreach (Renderer renderer in idleActor.GetComponentsInChildren<Renderer>(true))
            renderer.enabled = false;
        if (unitPreviewImage != null)
            unitPreviewImage.preserveAspect = true;

        ClientUnit visual = idleActor.GetComponent<ClientUnit>();
        Animator animator = visual != null ? visual.UnitAnimator : idleActor.GetComponentInChildren<Animator>();
        if (animator == null)
            return;

        idleBody = animator.GetComponent<SpriteRenderer>();
        animator.Play("Idle1", 0, 0f);
        animator.Update(0f);
    }

    [System.Serializable]
    class PreviewUnitListDto { public PreviewUnitDto[] items; }

    [System.Serializable]
    class PreviewUnitDto
    {
        public int uId;
        public string unitName;
        public int passiveSkillId;
        public int[] classIds;
        public PreviewGradeStatsDto[] statsByGrade;
    }

    [System.Serializable]
    class PreviewGradeStatsDto
    {
        public int grade;
        public int maxHP;
        public int maxSkillPoint;
        public int speed;
        public int damageMultiplier;
        public int damageReduction;
    }

    [System.Serializable]
    class PreviewClassListDto { public PreviewClassDto[] items; }

    [System.Serializable]
    class PreviewClassDto
    {
        public int classId;
        public string name;
        public int movementSkillId;
        public int classSkillId;
    }


    Sprite GetRewardIcon(RewardDto reward)
    {
        if (reward == null) return null;
        switch (reward.type)
        {
            case "Unit":
                if (unitPrefabRegistry != null)
                {
                    GameObject unitPrefab = unitPrefabRegistry.Get(reward.definitionId);
                    return unitPrefab?.GetComponent<ClientUnit>()?.unitImg;
                }
                break;
            case "Weapon":
                if (weaponRegistry != null)
                    return weaponRegistry.GetIcon(reward.definitionId);
                break;
            case "Trinket":
                if (trinketRegistry != null)
                    return trinketRegistry.GetIcon(reward.definitionId);
                break;
            case "Gems":
                return GetGemIcon(reward.amount);
        }
        return null;
    }

    /// <summary>
    /// Chọn gem icon phù hợp dựa vào số lượng gems.
    /// GemIconEntry được sắp theo minAmount tăng dần trong Inspector.
    /// Ví dụ: [{minAmount:0, icon:gem1}, {minAmount:51, icon:gem2}, {minAmount:101, icon:gem3}]
    /// </summary>
    Sprite GetGemIcon(int amount)
    {
        if (gemIcons == null || gemIcons.Length == 0) return null;

        Sprite result = gemIcons[0].icon; // fallback = icon nhỏ nhất
        foreach (var entry in gemIcons)
        {
            if (amount >= entry.minAmount && entry.icon != null)
                result = entry.icon;
        }
        return result;
    }

    string GetRewardName(RewardDto reward)
    {
        if (reward == null) return "Unknown";
        switch (reward.type)
        {
            case "Unit":
                return unitPrefabRegistry != null ? unitPrefabRegistry.GetName(reward.definitionId) : $"Unit {reward.definitionId}";
            case "Weapon":
                var wDef = weaponDefinitions.Find(d => d.weaponId == reward.definitionId);
                return wDef != null ? wDef.name : $"Weapon {reward.definitionId}";
            case "Trinket":
                var tDef = trinketDefinitions.Find(d => d.trinketId == reward.definitionId);
                return tDef != null ? tDef.name : $"Trinket {reward.definitionId}";
            case "Gems":
                return $"{reward.amount} Gems";
        }
        return "Unknown";
    }

    public void OnClickRoll1()
    {
        if (selectedBanner == null) return;
        StartCoroutine(SendPullRequest("Single"));
    }

    public void OnClickRoll10()
    {
        if (selectedBanner == null) return;
        StartCoroutine(SendPullRequest("Ten"));
    }

    // Main Unity pull flow: disables roll buttons, calls POST /api/gacha/pull, updates local
    // onboarding/gem state, plays the chest reveal animation, and renders result cards.
    IEnumerator SendPullRequest(string pullType)
    {
        _lastPullType = pullType;
        SetRollButtons(false);

        // During Story Replay of C0_S13 only, preview the tutorial summon locally
        // without calling the backend or deducting real gems.
        if (PlayerSession.IsStoryReplay && TutorialContext.IsActive && pullType == "Ten")
        {
            var replayResults = BuildTutorialFallbackResults();
                GachaMailbox replayBox = OpenMailbox();
            if (replayBox != null) { PrepareLooks(replayResults); replayBox.Deliver(replayResults); yield return new WaitUntil(() => replayBox.Done); }
            SetRollButtons(true);
            yield break;
        }

        GachaMailbox mailbox = OpenMailbox(); // it waits for the answer itself: no loading screen
        if (mailbox == null) UISceneTransition.Cover("Summoning");
        yield return FetchPlayerProfile(); // fresh owned classes (they may have changed since the screen opened): they decide the class merge

        var dto = new GachaPullRequestDto { bannerId = selectedBanner.id, pullType = pullType };
        string body = JsonUtility.ToJson(dto);
        byte[] bodyBytes = System.Text.Encoding.UTF8.GetBytes(body);

        using (var request = new UnityWebRequest($"{clientBackendConfig.backendUrl}/api/gacha/pull", "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(bodyBytes);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            clientBackendConfig.SetHeaders(request, PlayerSession.Token);

            yield return request.SendWebRequest();

            UISceneTransition.Drop();

            if (request.result != UnityWebRequest.Result.Success)
            {
                mailbox?.Fail();
                string errMsg = "Summon failed.";
                try
                {
                    var errorObj = JsonUtility.FromJson<ErrorResponse>(request.downloadHandler.text);
                    if (errorObj != null && !string.IsNullOrEmpty(errorObj.message))
                        errMsg = errorObj.message;
                }
                catch {}
                
                Debug.LogError($"[Gacha] Pull failed: {request.error} | Response: {request.downloadHandler.text}");
                ShowErrorPopup(errMsg);
                SetRollButtons(true);
                yield break;
            }

            var response = JsonUtility.FromJson<GachaPullResponseDto>(request.downloadHandler.text);
            if (PlayerSession.OnboardingStage == "NeedGacha" && pullType == "Ten")
                PlayerSession.OnboardingStage = "NeedUnitConfig";
            UpdateGemsDisplay(response.gemsRemaining);
            GachaBannerDto pulledBanner = selectedBanner;
            if (pulledBanner != null) // shown after the reveal: it would give away a unit
            {
                pulledBanner.pullsSinceRare = response.pullsSinceRare;
                pulledBanner.guaranteedFeatured = response.guaranteedFeatured;
            }
            if (mailbox != null) { PrepareLooks(response.results); mailbox.Deliver(response.results); yield return new WaitUntil(() => mailbox.Done); }
            if (pulledBanner != null && pulledBanner == selectedBanner)
                _polishUI?.RefreshBannerOverlay(pulledBanner, priceGem);
            SetRollButtons(true);
        }
    }

    // The mailbox reveal (envelopes); null = no canvas to show it on
    GachaMailbox OpenMailbox()
    {
        Canvas canvas = roll1Button != null ? roll1Button.GetComponentInParent<Canvas>() : null;
        if (canvas == null) return null;
        bool skip = GachaMailbox.SkipWanted; // the hall's "Skip Animation" toggle
        return GachaMailbox.Open((RectTransform)canvas.rootCanvas.transform, GetRewardIcon, GetRewardName,
            reward => pulledLooks.TryGetValue(reward, out var look) ? look : UnitLookOf(reward, null), new[] { cardFront, cardBack, cardShadow }, inspectCardPrefab, effectRegistry, BuildResultTooltip, skip);
    }

    // The class card, character art and battle sprite the unit reveal shows
    // The looks of the pulled units, in pull order: what was owned before each one decides if it is a second class
    void PrepareLooks(GachaPullResultItemDto[] results)
    {
        pulledLooks.Clear();
        if (results == null) return;
        foreach (GachaPullResultItemDto result in results)
        {
            RewardDto reward = result?.reward;
            if (reward == null || !string.Equals(reward.type, "Unit", System.StringComparison.OrdinalIgnoreCase)) continue;
            ownedClasses.TryGetValue(reward.definitionId, out List<int> before);
            pulledLooks[reward] = UnitLookOf(reward, before?.ToArray());
            if (before == null) ownedClasses[reward.definitionId] = before = new List<int>();
            if (!before.Contains(reward.classId)) before.Add(reward.classId);
        }
    }

    // ownedBefore: the unit's classes before this pull (null = not owned)
    GachaMailbox.UnitLook UnitLookOf(RewardDto reward, int[] ownedBefore)
    {
        int[] classes = { reward.classId };
        GameObject prefab = unitPrefabRegistry != null ? unitPrefabRegistry.Get(reward.definitionId) : null;
        // An owned unit with any other class merges, also when it had them all already
        int[] others = ownedBefore != null ? ownedBefore.Where(c => c != reward.classId).ToArray() : new int[0];
        bool second = others.Length > 0;
        int[] both = second ? others.Concat(classes).ToArray() : null;
        Debug.Log($"[Gacha] Unit {reward.definitionId} class {reward.classId}: owned before [{(ownedBefore == null ? "not owned" : string.Join(",", ownedBefore))}] -> {(second ? "class merge" : "single class")}");
        return new GachaMailbox.UnitLook
        {
            oldCard = second && classLibrary != null ? classLibrary.GetCard(others) : null,
            oldSign = second && classLibrary != null ? classLibrary.GetSign(others) : null,
            oldClasses = second ? string.Join(" · ", others.Select(CombatTooltipBuilder.GetClassNameById)) : null,
            mixedCard = second && classLibrary != null ? classLibrary.GetCard(both) : null,
            mixedClasses = second ? string.Join(" · ", both.Select(CombatTooltipBuilder.GetClassNameById)) : null,
            card = classLibrary != null ? classLibrary.GetCard(classes) : null,
            sign = classLibrary != null ? classLibrary.GetSign(classes) : null,
            art = unitPrefabRegistry != null ? unitPrefabRegistry.GetArt(reward.definitionId) : null,
            classes = CombatTooltipBuilder.GetClassNameById(reward.classId),
            prefab = prefab != null ? prefab.GetComponent<ClientUnit>() : null,
            stats = PreviewStats(reward.definitionId),
            passive = PassiveEffect(reward.definitionId),
        };
    }

    // Grade 1 numbers from the banner preview data, as the unit preview shows them
    UnitData PreviewStats(int unitId)
    {
        PreviewUnitDto unit = FindPreviewUnit(unitId);
        if (unit?.statsByGrade == null || unit.statsByGrade.Length == 0) return null;
        PreviewGradeStatsDto s = System.Array.Find(unit.statsByGrade, e => e != null && e.grade == 1) ?? unit.statsByGrade[0];
        return new UnitData { MaxHP = s.maxHP, MaxSkillPoint = s.maxSkillPoint, Speed = s.speed, DamageMultiplier = s.damageMultiplier, DamageReduction = s.damageReduction };
    }

    ClientActiveEffectBase PassiveEffect(int unitId)
    {
        PreviewUnitDto unit = FindPreviewUnit(unitId);
        if (unit == null || skillLibrary == null || effectRegistry == null || !skillLibrary.Exists(unit.passiveSkillId)) return null;
        SkillDefinition skill = skillLibrary.Get(unit.passiveSkillId);
        return skill.effectIds != null && skill.effectIds.Length > 0 && effectRegistry.Exists(skill.effectIds[0]) ? effectRegistry.Get(skill.effectIds[0]) : null;
    }

    void SetRollButtons(bool interactable)
    {
        if (roll1Button != null)
            roll1Button.interactable = interactable;
        if (roll10Button != null)
            roll10Button.interactable = interactable;
    }

    [System.Serializable]
    private class ErrorResponse { public string message; }

    private TooltipData BuildResultTooltip(GachaPullResultItemDto result)
    {
        if (result?.reward == null) return default;
        var reward = result.reward;
        string name = UnitPrefabRegistry.NormalizeUnitDisplayName(GetRewardName(reward));

        string badge = "COMMON";
        Color badgeColor = GachaPolishUI.RarityCommonColor;
        string statsLine = "";
        string body = "";

        if (string.Equals(reward.type, "Unit", System.StringComparison.OrdinalIgnoreCase))
        {
            badge = "LEGENDARY UNIT";
            badgeColor = GachaPolishUI.RarityLegendaryColor;
            var u = FindPreviewUnit(reward.definitionId);
            if (u?.statsByGrade != null && u.statsByGrade.Length > 0)
            {
                var s = u.statsByGrade[0];
                statsLine = $"HP {s.maxHP} | SPD {s.speed} | SP {s.maxSkillPoint}";
            }
            body = "Deployable tactical unit added to your roster.";
        }
        else if (string.Equals(reward.type, "Weapon", System.StringComparison.OrdinalIgnoreCase))
        {
            bool isEpic = reward.definitionId >= 7;
            badge = isEpic ? "EPIC WEAPON" : "RARE WEAPON";
            badgeColor = isEpic ? GachaPolishUI.RarityEpicColor : GachaPolishUI.RarityRareColor;
            var w = weaponDefinitions.Find(d => d != null && d.weaponId == reward.definitionId);
            if (w != null)
            {
                statsLine = FormatEquipmentStatsSummary(w.statModifiers);
                var sk = skillLibrary != null ? skillLibrary.Get(w.skillId) : null;
                body = sk != null && !string.IsNullOrEmpty(sk.skillName)
                    ? $"Weapon Skill: {sk.skillName}"
                    : "Equippable weapon granting combat skill.";
            }
        }
        else if (string.Equals(reward.type, "Trinket", System.StringComparison.OrdinalIgnoreCase))
        {
            bool isEpic = reward.definitionId >= 7;
            badge = isEpic ? "EPIC TRINKET" : "RARE TRINKET";
            badgeColor = isEpic ? GachaPolishUI.RarityEpicColor : GachaPolishUI.RarityRareColor;
            var t = trinketDefinitions.Find(d => d != null && d.trinketId == reward.definitionId);
            if (t != null)
            {
                statsLine = FormatEquipmentStatsSummary(t.statModifiers);
                var sk = skillLibrary != null ? skillLibrary.Get(t.skillId) : null;
                body = sk != null && !string.IsNullOrEmpty(sk.skillName)
                    ? $"Passive: {sk.skillName}"
                    : "Equippable tactical trinket.";
            }
        }
        else if (string.Equals(reward.type, "Gems", System.StringComparison.OrdinalIgnoreCase))
        {
            badge = "CURRENCY";
            badgeColor = GachaPolishUI.RarityCommonColor;
            statsLine = $"+{reward.amount} Gems";
            body = "Used for summons and shop purchases.";
        }

        string highlight = result.isDuplicate
            ? (result.compensationGems > 0
                ? $"Duplicate - Converted to +{result.compensationGems} Gems"
                : "Duplicate - Added to inventory")
            : "NEW! Added to collection";
        Color highlightColor = result.isDuplicate
            ? new Color32(0x74, 0xC0, 0xFC, 0xFF)
            : TooltipData.ForecastGoldColor;

        return new TooltipData
        {
            Title = name,
            BadgeText = badge,
            BadgeColor = badgeColor,
            StatsLine = statsLine,
            BodyText = body,
            HighlightLine = highlight,
            HighlightColor = highlightColor
        };
    }

    private static string FormatEquipmentStatsSummary(EquipmentStatModifiersDto m)
    {
        if (m == null) return "";
        var parts = new List<string>();
        if (m.maxHP != 0) parts.Add($"{(m.maxHP > 0 ? "+" : "")}{m.maxHP} HP");
        if (m.speed != 0) parts.Add($"{(m.speed > 0 ? "+" : "")}{m.speed} SPD");
        if (m.maxSkillPoint != 0) parts.Add($"{(m.maxSkillPoint > 0 ? "+" : "")}{m.maxSkillPoint} SP");
        if (m.damageMultiplier != 0) parts.Add($"{(m.damageMultiplier > 0 ? "+" : "")}{m.damageMultiplier}% DMG");
        if (m.damageReduction != 0) parts.Add($"{(m.damageReduction > 0 ? "+" : "")}{m.damageReduction}% DEF");
        return string.Join(" | ", parts);
    }

    public void OnClickShowRates()
    {
        if (selectedBanner == null) return;
        StartCoroutine(FetchDropRates(selectedBanner.id));
    }

    IEnumerator FetchDropRates(string bannerId)
    {
        UISceneTransition.Cover("Loading the rates");

        using (var request = UnityWebRequest.Get($"{clientBackendConfig.backendUrl}/api/gachabanner/{bannerId}/droprates"))
        {
            clientBackendConfig.SetHeaders(request, PlayerSession.Token);
            yield return request.SendWebRequest();

            UISceneTransition.Drop();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[Gacha] FetchDropRates failed: {request.error}");
                ShowErrorPopup("Failed to load drop rates.");
                yield break;
            }

            var ratesDto = JsonUtility.FromJson<BannerDropRatesDto>(request.downloadHandler.text);
            if (ratesPanel != null) ratesPanel.SetActive(true); // on first: the grid needs the panel's real width
            BuildRates(ratesDto.items);
        }
    }

    // Units first, then equipment, then the common things; every group shows its total chance.
    void BuildRates(DropRateItemDto[] items)
    {
        if (ratesText == null || items == null) return;

        // The old text object is the scroll content: keep it as the holder, without its text and its size fitter
        var content = ratesText.rectTransform;
        ratesText.enabled = false;
        var fitter = content.GetComponent<ContentSizeFitter>();
        if (fitter != null) fitter.enabled = false;
        UIBuild.Clear(content);
        Canvas.ForceUpdateCanvases();

        Color cream = new Color32(0xFF, 0xF3, 0xD6, 0xFF), gold = new Color32(0xFF, 0xD9, 0x66, 0xFF), soft = new Color32(0xCD, 0xB6, 0x8A, 0xFF);
        Color wood = new Color32(0x24, 0x18, 0x12, 0xFF), edge = new Color32(0x7A, 0x54, 0x26, 0xFF);
        Color ink = GachaPolishUI.InkColor;
        const int columns = 3;
        const float gap = 10f, cellHeight = 68f;
        float width = content.rect.width - gap * 2f, cellWidth = (width - gap * (columns - 1)) / columns, y = gap;

        int pity = selectedBanner != null ? selectedBanner.pityThreshold : 0;
        if (pity > 0)
        {
            string rule = $"No unit in {pity - 1} pulls? Pull {pity} is always a unit.";
            if (items.Any(i => i.isFeatured)) rule += " Not a rate-up unit? Then your next unit is one.";
            UIBuild.Text("PityRule", content, gap, y, width, 30f, rule, 20f, ink, TextAlignmentOptions.MidlineLeft);
            y += 40f;
        }

        foreach (var group in items.GroupBy(i => i.rewardTier).OrderByDescending(g => g.Key))
        {
            string title = group.Key >= 3 ? "Units" : group.Key == 2 ? "Equipment with bonus stats" : "Basic equipment and gems";
            UIBuild.Text("GroupTitle", content, gap, y, width * 0.7f, 36f, title, 26f, ink, TextAlignmentOptions.MidlineLeft);
            UIBuild.Text("GroupTotal", content, gap + width * 0.7f, y, width * 0.3f, 36f, $"{group.Sum(i => i.dropRate):0.00}%", 26f, ink, TextAlignmentOptions.MidlineRight);
            y += 42f;

            int n = 0;
            foreach (var item in group.OrderByDescending(i => i.isFeatured).ThenByDescending(i => i.dropRate))
            {
                bool unit = item.reward.type == "Unit";
                Transform cell = UIBuild.Box("Rate", content, gap + n % columns * (cellWidth + gap), y + n / columns * (cellHeight + gap),
                    cellWidth, cellHeight, wood, item.isFeatured ? gold : edge).transform;
                UIBuild.Picture(UIBuild.Rect("Icon", cell, 8f, 8f, 52f, 52f), GetRewardIcon(item.reward), true);

                // The class tells apart the two entries of a unit with two classes
                string note = unit ? CombatTooltipBuilder.GetClassNameById(item.reward.classId) : item.reward.type;
                if (item.isFeatured) note += " · <color=#FFD966>Rate up</color>";
                UIBuild.Text("Name", cell, 70f, 8f, cellWidth - 164f, 28f, GetRewardName(item.reward), 20f, cream, TextAlignmentOptions.MidlineLeft);
                UIBuild.Text("Note", cell, 70f, 36f, cellWidth - 164f, 24f, note, 16f, soft, TextAlignmentOptions.MidlineLeft);
                UIBuild.Text("Chance", cell, cellWidth - 90f, 8f, 80f, 52f, $"{item.dropRate:0.00}%", 20f, item.isFeatured ? gold : cream, TextAlignmentOptions.MidlineRight);
                n++;
            }
            y += Mathf.CeilToInt(n / (float)columns) * (cellHeight + gap) + 14f;
        }

        content.pivot = new Vector2(0.5f, 1f);
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y);
        content.anchoredPosition = new Vector2(content.anchoredPosition.x, 0f); // back to the top
    }

    public void OnClickCloseRates()
    {
        if (ratesPanel != null)
        {
            ratesPanel.SetActive(false);
        }
    }

    // ── Gacha History ─────────────────────────────────────────────────────────

    void SetupHistoryPopupIfNeeded()
    {
        if (viewHistoryButton == null)
        {
            var btnGo = GameObject.Find("ViewHistoryButton");
            if (btnGo != null)
                viewHistoryButton = btnGo.GetComponent<Button>();
        }

        if (historyPanel == null)
        {
            var allTransforms = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var t in allTransforms)
            {
                if (t != null && t.name == "ViewHistoryPanel")
                {
                    historyPanel = t.gameObject;
                    break;
                }
            }
        }

        if (historyPanel != null)
        {
            if (historyCloseButton == null)
            {
                Transform closeTf = historyPanel.transform.Find("Box/CloseButton");
                if (closeTf != null)
                    historyCloseButton = closeTf.GetComponent<Button>();
            }

            if (historyContent == null)
            {
                Transform contentTf = historyPanel.transform.Find("Box/ScrollView/Viewport/Content");
                if (contentTf != null)
                    historyContent = contentTf;
            }

            if (historyItemTemplate == null && historyContent != null)
            {
                Transform itemTf = historyContent.Find("GachaHistoryItem");
                if (itemTf != null)
                    historyItemTemplate = itemTf.gameObject;
            }
        }

        EnsureHistoryLayout();

        if (historyItemTemplate != null)
            historyItemTemplate.SetActive(false);

        if (historyPanel != null)
            historyPanel.SetActive(false);

        if (viewHistoryButton != null)
        {
            viewHistoryButton.onClick.RemoveListener(OnClickShowHistory);
            viewHistoryButton.onClick.AddListener(OnClickShowHistory);
        }

        if (historyCloseButton != null)
        {
            historyCloseButton.onClick.RemoveListener(OnClickCloseHistory);
            historyCloseButton.onClick.AddListener(OnClickCloseHistory);
        }
    }

    void EnsureHistoryLayout()
    {
        if (historyContent == null)
            return;

        // Remove any accidental TMP_Text placed directly on Content (e.g. duplicated from RatesScrollView)
        var strayText = historyContent.GetComponent<TMP_Text>();
        if (strayText != null)
            DestroyImmediate(strayText);

        var vlg = historyContent.GetComponent<VerticalLayoutGroup>();
        if (vlg == null)
            vlg = historyContent.gameObject.AddComponent<VerticalLayoutGroup>();

        vlg.spacing = 6f;
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = historyContent.GetComponent<ContentSizeFitter>();
        if (csf == null)
            csf = historyContent.gameObject.AddComponent<ContentSizeFitter>();

        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    public void OnClickShowHistory()
    {
        if (selectedBanner == null || string.IsNullOrEmpty(selectedBanner.id))
            return;

        if (historyPanel == null)
            SetupHistoryPopupIfNeeded();

        StartCoroutine(FetchGachaHistory(selectedBanner.id, 1, 20));
    }

    public void OnClickCloseHistory()
    {
        if (historyPanel != null)
            historyPanel.SetActive(false);
    }

    IEnumerator FetchGachaHistory(string bannerId, int page = 1, int pageSize = 20)
    {
        UISceneTransition.Cover("Loading the history");

        string escapedBannerId = UnityWebRequest.EscapeURL(bannerId ?? string.Empty);
        string url = $"{clientBackendConfig.backendUrl}/api/gacha/history?bannerId={escapedBannerId}&page={page}&pageSize={pageSize}";
        using (var request = UnityWebRequest.Get(url))
        {
            clientBackendConfig.SetHeaders(request, PlayerSession.Token);
            yield return request.SendWebRequest();

            UISceneTransition.Drop();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[Gacha] FetchGachaHistory failed: {request.error} | Body: {request.downloadHandler?.text}");
                ShowErrorPopup("Failed to load gacha history.");
                yield break;
            }

            var historyResponse = JsonUtility.FromJson<GachaHistoryResponseDto>(request.downloadHandler.text);
            PopulateHistoryRows(historyResponse);

            if (historyPanel != null)
            {
                historyPanel.transform.SetAsLastSibling();
                historyPanel.SetActive(true);

                var scrollRect = historyPanel.GetComponentInChildren<ScrollRect>(true);
                if (scrollRect != null)
                {
                    Canvas.ForceUpdateCanvases();
                    scrollRect.verticalNormalizedPosition = 1f;
                }
            }
        }
    }

    void PopulateHistoryRows(GachaHistoryResponseDto historyResponse)
    {
        if (historyContent == null || historyItemTemplate == null)
            return;

        EnsureHistoryLayout();

        for (int i = historyContent.childCount - 1; i >= 0; i--)
        {
            GameObject child = historyContent.GetChild(i).gameObject;
            if (child == historyItemTemplate)
                continue;
            Destroy(child);
        }

        const int maxDisplayedItems = 100;
        int spawned = 0;

        if (historyResponse?.items != null)
        {
            foreach (var entry in historyResponse.items)
            {
                if (entry?.items == null)
                    continue;

                string formattedDate = FormatHistoryTimestamp(entry.timestamp);
                string bannerLabel = !string.IsNullOrEmpty(entry.bannerName)
                    ? entry.bannerName
                    : (selectedBanner != null && !string.IsNullOrEmpty(selectedBanner.name) ? selectedBanner.name : "Summon");

                foreach (var pulledItem in entry.items)
                {
                    if (pulledItem?.reward == null)
                        continue;

                    string itemName = GetHistoryRewardName(pulledItem.reward);
                    int amount = Mathf.Max(1, pulledItem.reward.amount);
                    SpawnHistoryRow(itemName, $"X{amount}", formattedDate, bannerLabel, ResolveHistoryTier(pulledItem.reward));

                    spawned++;
                    if (spawned >= maxDisplayedItems)
                        break;
                }

                if (spawned >= maxDisplayedItems)
                    break;
            }
        }

        if (spawned == 0)
        {
            SpawnHistoryRow("No summons yet", "-", "-", "-", 1);
        }
    }

    void SpawnHistoryRow(string itemName, string amountText, string timeText, string bannerName, int tier)
    {
        GameObject rowGo = Instantiate(historyItemTemplate, historyContent);
        rowGo.name = "GachaHistoryRow";
        rowGo.SetActive(true);

        var rowImage = rowGo.GetComponent<Image>();
        if (rowImage != null)
            rowImage.enabled = false;

        var layoutElement = rowGo.GetComponent<LayoutElement>();
        if (layoutElement == null)
            layoutElement = rowGo.AddComponent<LayoutElement>();
        layoutElement.minHeight = 48f;
        layoutElement.preferredHeight = 48f;

        BindHistoryCell(rowGo.transform, "ItemName", itemName, HistoryTierColor(tier));
        BindHistoryCell(rowGo.transform, "Amount", amountText);
        BindHistoryCell(rowGo.transform, "TimeStamp", timeText);
        BindHistoryCell(rowGo.transform, "BannerName", bannerName);
    }

    int ResolveHistoryTier(RewardDto reward)
    {
        if (reward == null)
            return 1;

        if (selectedBanner != null && selectedBanner.items != null)
        {
            foreach (BannerItemDto item in selectedBanner.items)
            {
                if (item?.reward == null)
                    continue;
                if (item.reward.definitionId != reward.definitionId)
                    continue;
                if (!string.Equals(item.reward.type, reward.type, System.StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.Equals(reward.type, "Gems", System.StringComparison.OrdinalIgnoreCase)
                    && item.reward.amount != reward.amount)
                    continue;
                return item.rewardTier > 0 ? item.rewardTier : 1;
            }
        }

        return string.Equals(reward.type, "Unit", System.StringComparison.OrdinalIgnoreCase) ? 3 : 1;
    }

    static Color HistoryTierColor(int tier)
    {
        if (tier >= 3)
            return new Color32(0xB8, 0x86, 0x0B, 0xFF);
        if (tier == 2)
            return new Color32(0x7B, 0x2F, 0xBE, 0xFF);
        return Color.black;
    }

    static void BindHistoryCell(Transform rowRoot, string childName, string value, Color? color = null)
    {
        Transform cellTf = rowRoot.Find(childName);
        if (cellTf == null)
            return;

        if (cellTf is RectTransform cellRt)
        {
            Vector2 pos = cellRt.anchoredPosition;
            pos.y = 0f;
            cellRt.anchoredPosition = pos;
        }

        var tmp = cellTf.GetComponent<TMP_Text>();
        if (tmp != null)
        {
            tmp.text = value ?? string.Empty;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            if (color.HasValue)
                tmp.color = color.Value;
        }
    }

    string GetHistoryRewardName(RewardDto reward)
    {
        if (reward == null)
            return "Unknown";

        if (string.Equals(reward.type, "Gems", System.StringComparison.OrdinalIgnoreCase))
            return "Gems";

        return GetRewardName(reward);
    }

    static string FormatHistoryTimestamp(string rawTimestamp)
    {
        if (string.IsNullOrWhiteSpace(rawTimestamp))
            return "-";

        if (System.DateTimeOffset.TryParse(
            rawTimestamp,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind,
            out var dto))
        {
            var vnTime = dto.ToUniversalTime().AddHours(7);
            return vnTime.ToString("dd-MM-yyyy");
        }

        if (System.DateTime.TryParse(rawTimestamp, out var dt))
            return dt.ToLocalTime().ToString("dd-MM-yyyy");

        return rawTimestamp;
    }

    public void OnClickReturnMainMenu()
    {
        if (TutorialContext.IsActive)
        {
            Debug.Log("[Gacha] Tutorial active - deferring scene transition to StoryScene manager.");
            return;
        }
        if (sceneConfig == null)
        {
            UISceneTransition.LoadScene("3_MainMenu");
        }
        else
        {
            UISceneTransition.LoadScene(sceneConfig.mainMenuScene);
        }
    }

    private static GachaPullResultItemDto[] BuildTutorialFallbackResults()
    {
        return new GachaPullResultItemDto[]
        {
            new() { reward = new RewardDto { type = "Unit",    definitionId = 6,  classId = 6, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Weapon",  definitionId = 7,  classId = 1, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Weapon",  definitionId = 8,  classId = 2, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Weapon",  definitionId = 9,  classId = 3, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Weapon",  definitionId = 10, classId = 4, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Weapon",  definitionId = 11, classId = 5, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Weapon",  definitionId = 12, classId = 6, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Trinket", definitionId = 5,  classId = 0, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Trinket", definitionId = 6,  classId = 0, amount = 1 }, isDuplicate = false, compensationGems = 0 },
            new() { reward = new RewardDto { type = "Trinket", definitionId = 7,  classId = 0, amount = 1 }, isDuplicate = false, compensationGems = 0 },
        };
    }

    // -------------------------------------------------------
    // Dynamic Fallback UI Creation
    // -------------------------------------------------------

    void SetupDetailsPanel()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        GameObject detailPanelGo = new GameObject("GachaDetailsPanel", typeof(RectTransform));
        detailPanelGo.transform.SetParent(canvas.transform, false);
        RectTransform rt = detailPanelGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(-150f, 60f);
        rt.sizeDelta = new Vector2(900f, 500f);

        Image bgImage = detailPanelGo.AddComponent<Image>();
        bgImage.color = new Color(0.12f, 0.12f, 0.16f, 0.95f);

        GameObject promoGo = new GameObject("PromoImage", typeof(RectTransform));
        promoGo.transform.SetParent(detailPanelGo.transform, false);
        RectTransform promoRt = promoGo.GetComponent<RectTransform>();
        promoRt.anchorMin = new Vector2(0f, 0.5f);
        promoRt.anchorMax = new Vector2(0f, 0.5f);
        promoRt.anchoredPosition = new Vector2(200f, 0f);
        promoRt.sizeDelta = new Vector2(350f, 400f);
        bannerPromotionalImage = promoGo.AddComponent<Image>();
        bannerPromotionalImage.color = new Color(0.2f, 0.2f, 0.25f, 1f);

        GameObject titleGo = new GameObject("BannerTitle", typeof(RectTransform));
        titleGo.transform.SetParent(detailPanelGo.transform, false);
        RectTransform titleRt = titleGo.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.5f, 1f);
        titleRt.anchorMax = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(180f, -60f);
        titleRt.sizeDelta = new Vector2(480f, 50f);
        bannerTitleText = titleGo.AddComponent<TextMeshProUGUI>();
        if (gameFont != null) bannerTitleText.font = gameFont;
        bannerTitleText.fontSize = 32;
        bannerTitleText.alignment = TextAlignmentOptions.Left;
        bannerTitleText.color = new Color32(0xE8, 0xC1, 0x5A, 0xFF);

        GameObject descGo = new GameObject("BannerDesc", typeof(RectTransform));
        descGo.transform.SetParent(detailPanelGo.transform, false);
        RectTransform descRt = descGo.GetComponent<RectTransform>();
        descRt.anchorMin = new Vector2(0.5f, 1f);
        descRt.anchorMax = new Vector2(0.5f, 1f);
        descRt.anchoredPosition = new Vector2(180f, -170f);
        descRt.sizeDelta = new Vector2(480f, 120f);
        bannerDescText = descGo.AddComponent<TextMeshProUGUI>();
        if (gameFont != null) bannerDescText.font = gameFont;
        bannerDescText.fontSize = 20;
        bannerDescText.alignment = TextAlignmentOptions.TopLeft;
        bannerDescText.color = Color.white;

        Sprite buttonSprite = null;
        var existingButton = FindAnyObjectByType<Button>();
        if (existingButton != null)
        {
            var img = existingButton.GetComponent<Image>();
            if (img != null) buttonSprite = img.sprite;
        }

        GameObject roll1Go = CreateUIButton("Roll1Button", detailPanelGo.transform, "Roll 1 Time", new Vector2(480f, -380f), new Vector2(200f, 60f), buttonSprite);
        roll1Button = roll1Go.GetComponent<Button>();
        roll1Button.onClick.AddListener(OnClickRoll1);
        roll1Button.GetComponent<Image>().color = new Color(0.18f, 0.48f, 0.76f);

        GameObject roll10Go = CreateUIButton("Roll10Button", detailPanelGo.transform, "Roll 10 Times", new Vector2(700f, -380f), new Vector2(200f, 60f), buttonSprite);
        roll10Button = roll10Go.GetComponent<Button>();
        roll10Button.onClick.AddListener(OnClickRoll10);
        roll10Button.GetComponent<Image>().color = new Color(0.78f, 0.56f, 0.16f);

        GameObject rateGo = CreateUIButton("RatesButton", detailPanelGo.transform, "Drop Rates", new Vector2(480f, -270f), new Vector2(150f, 40f), buttonSprite);
        dropRatesButton = rateGo.GetComponent<Button>();
        dropRatesButton.onClick.AddListener(OnClickShowRates);
        dropRatesButton.GetComponent<Image>().color = new Color(0.35f, 0.35f, 0.45f);
        var rateText = rateGo.GetComponentInChildren<TMP_Text>();
        if (rateText != null) rateText.fontSize = 16;
    }

    GameObject CreateUIButton(string name, Transform parent, string text, Vector2 anchoredPos, Vector2 size, Sprite sprite)
    {
        GameObject btnGo = new GameObject(name, typeof(RectTransform));
        btnGo.transform.SetParent(parent, false);
        RectTransform rt = btnGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = btnGo.AddComponent<Image>();
        img.sprite = sprite;
        img.type = Image.Type.Sliced;

        Button btn = btnGo.AddComponent<Button>();

        GameObject txtGo = new GameObject("Text", typeof(RectTransform));
        txtGo.transform.SetParent(btnGo.transform, false);
        RectTransform txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.sizeDelta = Vector2.zero;

        var tmpText = txtGo.AddComponent<TextMeshProUGUI>();
        if (gameFont != null) tmpText.font = gameFont;
        tmpText.text = text;
        tmpText.fontSize = 20;
        tmpText.color = Color.white;
        tmpText.alignment = TextAlignmentOptions.Center;

        return btnGo;
    }

    void SetupRatesPopup()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        ratesPanel = new GameObject("GachaRatesPanel", typeof(RectTransform));
        ratesPanel.transform.SetParent(canvas.transform, false);
        RectTransform rt = ratesPanel.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        ratesPanel.SetActive(false);

        Image dim = ratesPanel.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.8f);

        GameObject box = new GameObject("Box", typeof(RectTransform));
        box.transform.SetParent(ratesPanel.transform, false);
        RectTransform boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(600f, 500f);
        Image boxImg = box.AddComponent<Image>();
        boxImg.color = new Color(0.18f, 0.18f, 0.22f, 1f);

        GameObject titleGo = new GameObject("Title", typeof(RectTransform));
        titleGo.transform.SetParent(box.transform, false);
        RectTransform titleRt = titleGo.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.5f, 1f);
        titleRt.anchorMax = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -30f);
        titleRt.sizeDelta = new Vector2(500f, 40f);
        var titleText = titleGo.AddComponent<TextMeshProUGUI>();
        if (gameFont != null) titleText.font = gameFont;
        titleText.text = Loc.Get(LocTables.Gacha, LocKeys.Gacha.BannerDropRates);
        titleText.fontSize = 24;
        titleText.color = new Color32(0xE8, 0xC1, 0x5A, 0xFF);
        titleText.alignment = TextAlignmentOptions.Center;

        // Create Scroll View container
        GameObject scrollViewGo = new GameObject("RatesScrollView", typeof(RectTransform));
        scrollViewGo.transform.SetParent(box.transform, false);
        RectTransform scrollRt = scrollViewGo.GetComponent<RectTransform>();
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(30f, 100f); // Leave space at bottom for close button
        scrollRt.offsetMax = new Vector2(-30f, -80f); // Leave space at top for title

        ScrollRect scrollRect = scrollViewGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;

        // Create Viewport
        GameObject viewportGo = new GameObject("Viewport", typeof(RectTransform));
        viewportGo.transform.SetParent(scrollViewGo.transform, false);
        RectTransform viewRt = viewportGo.GetComponent<RectTransform>();
        viewRt.anchorMin = Vector2.zero;
        viewRt.anchorMax = Vector2.one;
        viewRt.sizeDelta = Vector2.zero;
        
        viewportGo.AddComponent<Image>().color = new Color(0, 0, 0, 0.1f); // Subtle background
        viewportGo.AddComponent<Mask>().showMaskGraphic = false;

        // Create Content
        GameObject contentGo = new GameObject("Content", typeof(RectTransform));
        contentGo.transform.SetParent(viewportGo.transform, false);
        RectTransform contentRt = contentGo.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 320f); // Adjust height dynamically via size fitter

        ratesText = contentGo.AddComponent<TextMeshProUGUI>();
        if (gameFont != null) ratesText.font = gameFont;
        ratesText.fontSize = 18;
        ratesText.color = Color.white;
        ratesText.alignment = TextAlignmentOptions.TopLeft;

        // Add size fitter to Content so it updates height automatically based on text length
        ContentSizeFitter fitter = contentGo.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        scrollRect.viewport = viewRt;
        scrollRect.content = contentRt;

        Sprite buttonSprite = null;
        var existingButton = FindAnyObjectByType<Button>();
        if (existingButton != null)
        {
            var img = existingButton.GetComponent<Image>();
            if (img != null) buttonSprite = img.sprite;
        }

        GameObject closeBtnGo = CreateUIButton("CloseButton", box.transform, "Close", new Vector2(0f, 40f), new Vector2(140f, 45f), buttonSprite);
        RectTransform closeRt = closeBtnGo.GetComponent<RectTransform>();
        closeRt.anchorMin = new Vector2(0.5f, 0f);
        closeRt.anchorMax = new Vector2(0.5f, 0f);
        closeRt.anchoredPosition = new Vector2(0f, 40f);

        ratesCloseButton = closeBtnGo.GetComponent<Button>();
        ratesCloseButton.onClick.AddListener(OnClickCloseRates);
        ratesCloseButton.GetComponent<Image>().color = new Color(0.6f, 0.2f, 0.2f);
    }

    public void ShowErrorPopup(string message)
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Error);
        if (errorText != null) errorText.text = message;
        if (errorPanel != null) errorPanel.SetActive(true);
    }

    public void OnClickCloseError()
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Cancel);
        if (errorPanel != null) errorPanel.SetActive(false);
    }

    void SetupErrorPopup()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        errorPanel = new GameObject("GachaErrorPanel", typeof(RectTransform));
        errorPanel.transform.SetParent(canvas.transform, false);
        RectTransform rt = errorPanel.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        errorPanel.SetActive(false);

        Image dim = errorPanel.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.8f);

        GameObject box = new GameObject("Box", typeof(RectTransform));
        box.transform.SetParent(errorPanel.transform, false);
        RectTransform boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(500f, 300f);
        Image boxImg = box.AddComponent<Image>();
        boxImg.color = new Color(0.22f, 0.15f, 0.15f, 1f); // Dark red background tint

        GameObject titleGo = new GameObject("Title", typeof(RectTransform));
        titleGo.transform.SetParent(box.transform, false);
        RectTransform titleRt = titleGo.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.5f, 1f);
        titleRt.anchorMax = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -30f);
        titleRt.sizeDelta = new Vector2(400f, 40f);
        var titleText = titleGo.AddComponent<TextMeshProUGUI>();
        if (gameFont != null) titleText.font = gameFont;
        titleText.text = Loc.Get(LocTables.Gacha, LocKeys.Gacha.Notice);
        titleText.fontSize = 24;
        titleText.color = new Color32(0xE8, 0xC1, 0x5A, 0xFF);
        titleText.alignment = TextAlignmentOptions.Center;

        GameObject textGo = new GameObject("ContentText", typeof(RectTransform));
        textGo.transform.SetParent(box.transform, false);
        RectTransform textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = new Vector2(0.5f, 0.5f);
        textRt.anchorMax = new Vector2(0.5f, 0.5f);
        textRt.anchoredPosition = new Vector2(0f, -10f);
        textRt.sizeDelta = new Vector2(400f, 120f);
        errorText = textGo.AddComponent<TextMeshProUGUI>();
        if (gameFont != null) errorText.font = gameFont;
        errorText.fontSize = 18;
        errorText.color = Color.white;
        errorText.alignment = TextAlignmentOptions.Center;

        Sprite buttonSprite = null;
        var existingButton = FindAnyObjectByType<Button>();
        if (existingButton != null)
        {
            var img = existingButton.GetComponent<Image>();
            if (img != null) buttonSprite = img.sprite;
        }

        GameObject closeBtnGo = CreateUIButton("CloseButton", box.transform, "Close", new Vector2(0f, 40f), new Vector2(140f, 45f), buttonSprite);
        RectTransform closeRt = closeBtnGo.GetComponent<RectTransform>();
        closeRt.anchorMin = new Vector2(0.5f, 0f);
        closeRt.anchorMax = new Vector2(0.5f, 0f);
        closeRt.anchoredPosition = new Vector2(0f, 40f);

        errorCloseButton = closeBtnGo.GetComponent<Button>();
        errorCloseButton.onClick.AddListener(OnClickCloseError);
        errorCloseButton.GetComponent<Image>().color = new Color(0.6f, 0.2f, 0.2f);
    }
}
