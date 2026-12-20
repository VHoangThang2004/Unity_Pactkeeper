using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Overlay tab for player profile on the Main Menu.
/// Wire UI in the Inspector; panel starts hidden until Open() is called.
/// </summary>
public class ProfileTabManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private UnitPrefabRegistry unitPrefabRegistry;
    [SerializeField] private ClassDefinitionRegistry classLibrary;

    [Header("Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button closeButton;

    // ── Identity ──────────────────────────────────────────────────────────────

    [Header("Identity")]
    [SerializeField] private Image    avatarImage;
    [SerializeField] private Button   avatarButton;
    [SerializeField] private TMP_Text usernameText;
    [SerializeField] private TMP_Text uidText;         // "UID: abc123"
    [SerializeField] private TMP_Text levelText;       // "Lv.X"
    [SerializeField] private TMP_Text statusText;      // loading / error indicator

    [Header("Experience")]
    [SerializeField] private Slider   experienceSlider; // interactable = false
    [SerializeField] private TMP_Text experienceText;   // "X/100"
    [Tooltip("Max XP per level — set here if BE does not expose it.")]
    [SerializeField] private int      maxExperiencePerLevel = 100;

    [Header("Signature & Profile Editing")]
    [SerializeField] private TMP_InputField signatureInputField;
    [SerializeField] private TMP_InputField changeNameInputField;
    [SerializeField] private Button         editProfileButton;
    [SerializeField] private GameObject     changeAvatarPanel;
    [SerializeField] private Image          menuProfileImage;
    [SerializeField] private TMP_Text       mainMenuUsernameText;
    [SerializeField] private TMP_Text       mainMenuWelcomeText;

    // ── Collection counts ─────────────────────────────────────────────────────

    [Header("Collection counts (numbers only — labels are fixed on scene)")]
    [SerializeField] private TMP_Text gemsText;
    [SerializeField] private TMP_Text unitsCountText;
    [SerializeField] private TMP_Text weaponsCountText;
    [SerializeField] private TMP_Text trinketsCountText;

    [Header("Story (optional)")]
    [SerializeField] private TMP_Text storyProgressText;

    // ── Rank / Stats ──────────────────────────────────────────────────────────

    [Header("Rank")]
    [Tooltip("Sprites indexed by rankTier (0 = Unranked/Beginner, 1 = Master, ...). " +
             "Add entries here; index matches rankTier value from API.")]
    [SerializeField] private Sprite[] rankTierSprites;
    [SerializeField] private Image    rankTierImage;   // hiển thị sprite tương ứng
    [SerializeField] private TMP_Text ratingText;      // điểm rating

    [Header("Match Stats")]
    [SerializeField] private TMP_Text matchCountText;  // "000000 Matches"
    [SerializeField] private TMP_Text winrateText;     // "Winrate: 36%"

    // ── Formation preview ─────────────────────────────────────────────────────

    [Header("Formation preview (optional, max 5)")]
    [SerializeField] private List<Image>    formationPortraits;
    [SerializeField] private List<Image>    formationFrames;
    [SerializeField] private List<Image>    formationHalfFrames;
    [SerializeField] private List<TMP_Text> formationNames;

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    Sprite _defaultProfileSprite;
    Sprite _defaultMenuSprite;
    Image[] _avatarOptions = System.Array.Empty<Image>();
    int _currentAvatarId;
    int _loadSerial;
    int _avatarEpoch;
    string _savedSignature = string.Empty;
    string _savedUsername = string.Empty;
    bool _isSavingUsername;

    GameObject _renameModalRoot;
    TMP_Text _renameModalHintText;
    Button _renameSaveButton;
    Button _renameCancelButton;
    Material _xpTextMaterialInstance;
    bool _statsAligned;

    void Awake()
    {
        if (avatarButton == null && avatarImage != null)
            avatarButton = avatarImage.GetOrAddComponent<Button>();

        if (changeNameInputField == null && panel != null)
        {
            Transform found = panel.transform.Find("CHangeName") ?? panel.transform.Find("ChangeName");
            if (found != null)
                changeNameInputField = found.GetComponent<TMP_InputField>();
        }

        if (closeButton != null)
            closeButton.onClick.AddListener(Close);
        if (editProfileButton != null)
            editProfileButton.onClick.AddListener(OnEditProfileClicked);
        if (avatarButton != null)
            avatarButton.onClick.AddListener(OnAvatarClicked);
        if (signatureInputField != null)
            signatureInputField.onEndEdit.AddListener(OnSignatureEnded);
        if (changeNameInputField != null)
        {
            changeNameInputField.onSubmit.AddListener(OnChangeNameSubmitted);
            BuildMedievalRenameModal();
        }

        ApplyXpTextContrast();
        ApplyStatsColumnPolish();

        if (avatarImage != null)
            _defaultProfileSprite = avatarImage.sprite;
        if (menuProfileImage != null)
            _defaultMenuSprite = menuProfileImage.sprite;

        CollectAvatarOptions();
        if (changeAvatarPanel != null)
            changeAvatarPanel.SetActive(false);

        HidePanel();
        ClearStatus();
    }

    void Update()
    {
#if ENABLE_INPUT_SYSTEM
        if (_renameModalRoot != null && _renameModalRoot.activeSelf &&
            Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CloseRenameModal();
        }
#endif
    }

    void OnDestroy()
    {
        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);
        if (editProfileButton != null)
            editProfileButton.onClick.RemoveListener(OnEditProfileClicked);
        if (avatarButton != null)
            avatarButton.onClick.RemoveListener(OnAvatarClicked);
        if (signatureInputField != null)
            signatureInputField.onEndEdit.RemoveListener(OnSignatureEnded);
        if (changeNameInputField != null)
            changeNameInputField.onSubmit.RemoveListener(OnChangeNameSubmitted);
        if (_renameSaveButton != null)
            _renameSaveButton.onClick.RemoveListener(OnRenameSaveClicked);
        if (_renameCancelButton != null)
            _renameCancelButton.onClick.RemoveListener(CloseRenameModal);
        if (_xpTextMaterialInstance != null)
        {
            Destroy(_xpTextMaterialInstance);
            _xpTextMaterialInstance = null;
        }

        for (int i = 0; i < _avatarOptions.Length; i++)
        {
            if (_avatarOptions[i] == null)
                continue;
            var button = _avatarOptions[i].GetComponent<Button>();
            if (button != null)
                button.onClick.RemoveAllListeners();
        }
    }

    // ── Public API ────────────────────────────────────────────────────────────

    public void Open()
    {
        this.OpenPanel(panel);
        ClearStatus();
        StartCoroutine(LoadProfileTab());
    }

    public void Close()
    {
        if (changeAvatarPanel != null)
            changeAvatarPanel.SetActive(false);
        CloseRenameModal();
        this.ClosePanel(panel);
    }

    public void ApplySavedAvatar(int avatarId)
    {
        ApplyAvatar(avatarId);
    }

    // ── Data loading ──────────────────────────────────────────────────────────

    IEnumerator LoadProfileTab()
    {
        if (config == null) { SetStatus("Failed to load profile"); yield break; }

        int serial = ++_loadSerial;
        int avatarEpoch = _avatarEpoch;
        ClearStatus();
        Transform loadHost = panel != null ? panel.transform : null;
        ComponentLoadingView.Show(loadHost, "Loading Profile");

        PlayerProfileResponse profile = null;
        yield return StartCoroutine(FetchProfile(p => profile = p));

        if (serial != _loadSerial)
        {
            ComponentLoadingView.Hide(loadHost);
            yield break;
        }
        if (profile == null)
        {
            ComponentLoadingView.Hide(loadHost);
            SetStatus("Failed to load profile");
            yield break;
        }

        BindProfile(profile, avatarEpoch == _avatarEpoch);

        List<int> formationUIds = new();
        yield return StartCoroutine(FetchFormation(formationUIds));
        BindFormation(profile, formationUIds);

        yield return StartCoroutine(FetchStoryProgress());

        ComponentLoadingView.Hide(loadHost);
        ClearStatus();
    }

    IEnumerator FetchProfile(System.Action<PlayerProfileResponse> onSuccess)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[ProfileTab] FetchProfile failed: {request.error}");
            yield break;
        }

        var profile = JsonUtility.FromJson<PlayerProfileResponse>(request.downloadHandler.text);
        onSuccess?.Invoke(profile);
    }

    IEnumerator FetchFormation(List<int> dest)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/TeamLoadout");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogWarning($"[ProfileTab] FetchFormation failed: {request.error}");
            yield break;
        }

        var wrapper = JsonUtility.FromJson<IntArrayWrapper>("{\"items\":" + request.downloadHandler.text + "}");
        if (wrapper?.items == null) yield break;

        dest.Clear();
        dest.AddRange(wrapper.items);
    }

    IEnumerator FetchStoryProgress()
    {
        if (storyProgressText == null) yield break;

        bool loaded = false;
        yield return StartCoroutine(StoryClient.GetCurrent(config,
            progress => { loaded = true; BindStory(progress); },
            ()       => { storyProgressText.text = "Story unavailable"; }));

        if (!loaded && storyProgressText != null && string.IsNullOrEmpty(storyProgressText.text))
            storyProgressText.text = "Story unavailable";
    }

    // ── Bind ──────────────────────────────────────────────────────────────────

    void BindProfile(PlayerProfileResponse profile, bool applyAvatar)
    {
        // Username
        _savedUsername = profile.username ?? string.Empty;
        if (usernameText != null)
            usernameText.text = _savedUsername;

        // UID — hash playerId thành 10 chữ số cho gọn
        if (uidText != null)
            uidText.text = $"UID: {HashToUid(profile.playerId)}";

        // Level
        if (levelText != null)
            levelText.text = $"Lv.{profile.level}";

        // Experience — slider + text ("X/Max" or "MAX" at level cap)
        bool reachedMaxLevel = profile.isMaxLevel || (profile.maxLevel > 0 && profile.level >= profile.maxLevel);
        int requiredExp = profile.maxExperience > 0 ? profile.maxExperience : Mathf.Max(1, maxExperiencePerLevel);
        if (experienceSlider != null)
        {
            experienceSlider.minValue = 0;
            if (reachedMaxLevel)
            {
                experienceSlider.maxValue = 1;
                experienceSlider.value    = 1;
            }
            else
            {
                experienceSlider.maxValue = requiredExp;
                experienceSlider.value    = Mathf.Clamp(profile.experience, 0, requiredExp);
            }
        }
        if (experienceText != null)
            experienceText.text = reachedMaxLevel ? "MAX" : $"{profile.experience}/{requiredExp}";

        // Collection counts — numbers only
        if (gemsText != null)
            gemsText.text = profile.gems.ToString();

        int unitCount    = profile.ownedUnits    != null ? profile.ownedUnits.Length    : 0;
        int weaponCount  = profile.ownedWeapons  != null ? profile.ownedWeapons.Length  : 0;
        int trinketCount = profile.ownedTrinkets != null ? profile.ownedTrinkets.Length : 0;

        if (unitsCountText   != null) unitsCountText.text   = unitCount.ToString();
        if (weaponsCountText != null) weaponsCountText.text = weaponCount.ToString();
        if (trinketsCountText!= null) trinketsCountText.text= trinketCount.ToString();

        // Rating (high-contrast warm gold on dark wood badge box)
        if (ratingText != null)
        {
            ratingText.text = $"{profile.rating} pts";
            ratingText.color = new Color32(0xFF, 0xD9, 0x66, 0xFF);
            ratingText.fontStyle = FontStyles.Bold;
        }

        // Rank tier sprite
        if (rankTierImage != null)
        {
            int tier   = profile.rankTier;
            Sprite spr = (rankTierSprites != null && tier >= 0 && tier < rankTierSprites.Length)
                ? rankTierSprites[tier]
                : null;

            rankTierImage.sprite  = spr;
            rankTierImage.enabled = spr != null;
        }

        // Match stats
        int totalMatches = profile.rankWins + profile.rankLosses;
        int winratePct   = totalMatches > 0
            ? Mathf.RoundToInt((float)profile.rankWins / totalMatches * 100f)
            : 0;

        if (matchCountText != null)
        {
            matchCountText.text = $"{totalMatches:D1} Matches";
            matchCountText.color = new Color32(0xF5, 0xE8, 0xD0, 0xFF);
        }

        if (winrateText != null)
        {
            winrateText.text = $" {winratePct}%";
            winrateText.color = new Color32(0xFF, 0xF3, 0xD6, 0xFF);
        }

        if (applyAvatar)
            ApplyAvatar(profile.avatarId);

        _savedSignature = profile.signature ?? string.Empty;
        if (signatureInputField != null && !signatureInputField.isFocused)
            signatureInputField.SetTextWithoutNotify(_savedSignature);
    }

    void BindStory(StoryProgressData progress)
    {
        if (storyProgressText == null || progress == null) return;

        storyProgressText.text = progress.isChapterCompleted
            ? $"Chapter {progress.chapterId} Completed"
            : $"Chapter {progress.chapterId} - Scene {progress.sceneId}";
    }

    void BindFormation(PlayerProfileResponse profile, List<int> formationUIds)
    {
        if (formationPortraits == null || formationPortraits.Count == 0) return;

        if (unitPrefabRegistry != null) unitPrefabRegistry.Init();
        if (classLibrary       != null) classLibrary.Init();

        var owned = profile.ownedUnits != null
            ? new List<OwnedUnitDto>(profile.ownedUnits)
            : new List<OwnedUnitDto>();

        for (int i = 0; i < formationPortraits.Count; i++)
        {
            var image         = formationPortraits[i];
            if (image == null) continue;

            var frameImage    = (formationFrames     != null && i < formationFrames.Count)     ? formationFrames[i]     : null;
            var halfFrameImg  = (formationHalfFrames != null && i < formationHalfFrames.Count) ? formationHalfFrames[i] : null;
            var nameText      = (formationNames      != null && i < formationNames.Count)      ? formationNames[i]      : null;

            bool hasUnit = i < formationUIds.Count && formationUIds[i] > 0;
            if (!hasUnit)
            {
                ApplyEmptyFormationSlotVisual(image, frameImage, halfFrameImg, nameText);
                continue;
            }

            int uId  = formationUIds[i];
            var unit = owned.Find(u => u.unitDefinitionUId == uId);

            if (unit == null)
            {
                ApplyEmptyFormationSlotVisual(image, frameImage, halfFrameImg, nameText);
                continue;
            }

            Sprite portrait   = null;
            Sprite fullFrame  = null;
            Sprite halfFrame  = null;
            string unitName   = string.Empty;

            if (unitPrefabRegistry != null)
            {
                var prefab     = unitPrefabRegistry.Get(uId);
                var clientUnit = prefab?.GetComponent<ClientUnit>();
                portrait       = clientUnit?.unitImg;
                unitName       = unitPrefabRegistry.GetName(uId);
            }

            if (classLibrary != null)
            {
                fullFrame = unit.unlockedClassIds?.Length > 0 ? classLibrary.GetFullFrame(unit.unlockedClassIds[0]) : null;
                halfFrame = unit.unlockedClassIds?.Length > 1 ? classLibrary.GetHalfFrame(unit.unlockedClassIds[1]) : null;
            }

            image.sprite  = portrait;
            image.enabled = portrait != null;
            image.color   = portrait != null ? Color.white : new Color(1f, 1f, 1f, 0.15f);

            if (frameImage != null)
            {
                frameImage.sprite  = fullFrame;
                frameImage.enabled = fullFrame != null;
                frameImage.color   = fullFrame != null ? Color.white : new Color(1f, 1f, 1f, 0.15f);
            }

            if (halfFrameImg != null)
            {
                halfFrameImg.sprite  = halfFrame;
                halfFrameImg.enabled = halfFrame != null;
                halfFrameImg.color   = halfFrame != null ? Color.white : new Color(1f, 1f, 1f, 0.15f);
            }

            if (nameText != null) nameText.text = unitName;
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    static void ApplyEmptyFormationSlotVisual(Image portraitImg, Image frameImg, Image halfFrameImg, TMP_Text nameText)
    {
        if (nameText != null)
            nameText.text = string.Empty;
        if (halfFrameImg != null)
            halfFrameImg.enabled = false;

        Image slotTarget = frameImg != null ? frameImg : portraitImg;
        if (slotTarget != null && PactkeeperUISpriteKit.ApplyEmptyUnitSlot(slotTarget))
        {
            slotTarget.enabled = true;
            if (portraitImg != null && portraitImg != slotTarget)
                portraitImg.enabled = false;
            return;
        }

        if (portraitImg != null) SetPortraitEmpty(portraitImg);
        if (frameImg != null) SetPortraitEmpty(frameImg);
    }

    static void SetPortraitEmpty(Image image)
    {
        image.sprite = null;
        image.color  = new Color(1f, 1f, 1f, 0.15f);
    }

    /// <summary>
    /// Chuyển playerId (MongoDB ObjectId string) thành UID 10 chữ số.
    /// Deterministic — cùng playerId luôn ra cùng UID.
    /// </summary>
    static string HashToUid(string playerId)
    {
        if (string.IsNullOrEmpty(playerId)) return "0000000000";

        // Dùng FNV-1a 64-bit để tránh collision hơn GetHashCode()
        ulong hash = 14695981039346656037UL;
        foreach (char c in playerId)
        {
            hash ^= (ulong)c;
            hash *= 1099511628211UL;
        }

        // Lấy 10 chữ số cuối (mod 10^10)
        ulong uid = hash % 10_000_000_000UL;
        return uid.ToString("D10"); // luôn đủ 10 chữ số, thêm leading zero nếu thiếu
    }

    void OnEditProfileClicked()
    {
        if (changeAvatarPanel != null)
            changeAvatarPanel.SetActive(false);

        if (changeNameInputField == null || _isSavingUsername)
            return;

        if (_renameModalRoot == null)
            BuildMedievalRenameModal();

        bool willOpen = _renameModalRoot != null
            ? !_renameModalRoot.activeSelf
            : !changeNameInputField.gameObject.activeSelf;

        if (willOpen)
            OpenRenameModal();
        else
            CloseRenameModal();
    }

    void OpenRenameModal()
    {
        ClearStatus();
        if (_renameModalHintText != null)
            _renameModalHintText.text = string.Empty;

        if (_renameModalRoot != null)
        {
            _renameModalRoot.SetActive(true);
            _renameModalRoot.transform.SetAsLastSibling();
        }

        if (changeNameInputField != null)
        {
            changeNameInputField.gameObject.SetActive(true);
            string current = !string.IsNullOrEmpty(_savedUsername)
                ? _savedUsername
                : (usernameText != null ? usernameText.text : PlayerSession.Username);
            changeNameInputField.SetTextWithoutNotify(current ?? string.Empty);
            changeNameInputField.ActivateInputField();
            changeNameInputField.Select();
        }
    }

    void CloseRenameModal()
    {
        if (_renameModalRoot != null)
            _renameModalRoot.SetActive(false);
        else if (changeNameInputField != null)
            changeNameInputField.gameObject.SetActive(false);
    }

    void OnAvatarClicked()
    {
        CloseRenameModal();

        if (changeAvatarPanel == null)
            return;
        changeAvatarPanel.SetActive(!changeAvatarPanel.activeSelf);
    }

    void OnRenameSaveClicked()
    {
        if (changeNameInputField == null) return;
        SubmitNewUsername(changeNameInputField.text);
    }

    void OnChangeNameSubmitted(string rawText)
    {
        SubmitNewUsername(rawText);
    }

    void SubmitNewUsername(string rawText)
    {
        if (_isSavingUsername)
            return;

        string nextName = (rawText ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(nextName))
        {
            if (_renameModalHintText != null)
                _renameModalHintText.text = "Display name cannot be empty.";
            return;
        }

        if (nextName == _savedUsername)
        {
            CloseRenameModal();
            return;
        }

        CloseRenameModal();
        StartCoroutine(SaveUsername(nextName));
    }

    // ── Profile Visual Polish (Rename Modal, XP Contrast, Left Stats Alignment) ──

    void BuildMedievalRenameModal()
    {
        if (_renameModalRoot != null || changeNameInputField == null || panel == null)
            return;

        TMP_FontAsset font = (usernameText != null && usernameText.font != null)
            ? usernameText.font
            : TMP_Settings.defaultFontAsset;

        // 1. Full-panel dark scrim to prevent accidental clicks on Signature / background
        _renameModalRoot = new GameObject("RenameModalOverlay", typeof(RectTransform), typeof(Image), typeof(Button));
        _renameModalRoot.transform.SetParent(panel.transform, false);
        var overlayRt = _renameModalRoot.GetComponent<RectTransform>();
        overlayRt.anchorMin = new Vector2(-1f, -1f);
        overlayRt.anchorMax = new Vector2(2f, 2f);
        overlayRt.offsetMin = Vector2.zero;
        overlayRt.offsetMax = Vector2.zero;

        var overlayImg = _renameModalRoot.GetComponent<Image>();
        overlayImg.color = new Color32(0x0B, 0x08, 0x06, 0xB8);
        overlayImg.raycastTarget = true;

        var overlayBtn = _renameModalRoot.GetComponent<Button>();
        overlayBtn.transition = Selectable.Transition.None;
        overlayBtn.onClick.AddListener(CloseRenameModal);

        // 2. Centered medieval card panel
        var dialog = new GameObject("RenameDialogBox", typeof(RectTransform), typeof(Image), typeof(Outline));
        dialog.transform.SetParent(_renameModalRoot.transform, false);
        var dialogRt = dialog.GetComponent<RectTransform>();
        dialogRt.anchorMin = new Vector2(0.5f, 0.5f);
        dialogRt.anchorMax = new Vector2(0.5f, 0.5f);
        dialogRt.pivot     = new Vector2(0.5f, 0.5f);
        dialogRt.anchoredPosition = Vector2.zero;
        dialogRt.sizeDelta = new Vector2(580f, 300f);

        var dialogImg = dialog.GetComponent<Image>();
        dialogImg.raycastTarget = true;
        if (!PactkeeperUISpriteKit.ApplyModalFrame(dialogImg, 2.2f))
        {
            dialogImg.color = new Color32(0x1E, 0x16, 0x12, 0xFA);
            var dialogBorder = dialog.GetComponent<Outline>();
            dialogBorder.effectColor = new Color32(0xC8, 0xA2, 0x52, 0xFF);
            dialogBorder.effectDistance = new Vector2(3f, -3f);
        }

        // 3. Title: "Change Display Name"
        var titleObj = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleObj.transform.SetParent(dialog.transform, false);
        var titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot     = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -24f);
        titleRt.sizeDelta = new Vector2(-48f, 44f);

        var titleTmp = titleObj.GetComponent<TextMeshProUGUI>();
        titleTmp.text = "Change Display Name";
        titleTmp.font = font;
        titleTmp.fontSize = 30f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.color = new Color32(0xF5, 0xD2, 0x7A, 0xFF);
        titleTmp.alignment = TextAlignmentOptions.Center;
        titleTmp.raycastTarget = false;

        // 4. Reparent and restyle existing TMP_InputField cleanly inside modal
        changeNameInputField.transform.SetParent(dialog.transform, false);
        var inputRt = changeNameInputField.GetComponent<RectTransform>();
        inputRt.anchorMin = new Vector2(0.5f, 0.5f);
        inputRt.anchorMax = new Vector2(0.5f, 0.5f);
        inputRt.pivot     = new Vector2(0.5f, 0.5f);
        inputRt.anchoredPosition = new Vector2(0f, 14f);
        inputRt.sizeDelta = new Vector2(490f, 64f);
        inputRt.localScale = Vector3.one;

        var inputBg = changeNameInputField.GetComponent<Image>();
        if (inputBg != null)
            inputBg.color = new Color32(0xF2, 0xE6, 0xCE, 0xFF); // clean warm parchment input

        var inputOutline = changeNameInputField.GetOrAddComponent<Outline>();
        inputOutline.effectColor = new Color32(0x8F, 0x6D, 0x3F, 0xFF);
        inputOutline.effectDistance = new Vector2(2f, -2f);

        if (changeNameInputField.textComponent != null)
        {
            changeNameInputField.textComponent.font = font;
            changeNameInputField.textComponent.color = new Color32(0x2B, 0x1B, 0x12, 0xFF);
            changeNameInputField.textComponent.fontSize = 26f;
            changeNameInputField.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
        }
        if (changeNameInputField.placeholder is TMP_Text ph)
        {
            ph.font = font;
            ph.text = "Enter new display name...";
            ph.color = new Color32(0x7A, 0x65, 0x50, 0xD8);
            ph.fontSize = 24f;
            ph.alignment = TextAlignmentOptions.MidlineLeft;
        }
        changeNameInputField.lineType = TMP_InputField.LineType.SingleLine;
        changeNameInputField.gameObject.SetActive(true);

        // 5. Validation hint label
        var hintObj = new GameObject("HintText", typeof(RectTransform), typeof(TextMeshProUGUI));
        hintObj.transform.SetParent(dialog.transform, false);
        var hintRt = hintObj.GetComponent<RectTransform>();
        hintRt.anchorMin = new Vector2(0.5f, 0.5f);
        hintRt.anchorMax = new Vector2(0.5f, 0.5f);
        hintRt.pivot     = new Vector2(0.5f, 0.5f);
        hintRt.anchoredPosition = new Vector2(0f, -34f);
        hintRt.sizeDelta = new Vector2(490f, 26f);

        _renameModalHintText = hintObj.GetComponent<TextMeshProUGUI>();
        _renameModalHintText.text = string.Empty;
        _renameModalHintText.font = font;
        _renameModalHintText.fontSize = 17f;
        _renameModalHintText.color = new Color32(0xFF, 0x7B, 0x7B, 0xFF);
        _renameModalHintText.alignment = TextAlignmentOptions.Center;
        _renameModalHintText.raycastTarget = false;

        // 6. Save & Cancel buttons
        _renameSaveButton = CreateModalButton(
            dialog.transform, "SaveButton", "Save",
            new Vector2(-105f, -92f), new Vector2(180f, 50f),
            new Color32(0x2E, 0x6E, 0x46, 0xFF), new Color32(0xD4, 0xAF, 0x5A, 0xFF), font);
        _renameSaveButton.onClick.AddListener(OnRenameSaveClicked);

        _renameCancelButton = CreateModalButton(
            dialog.transform, "CancelButton", "Cancel",
            new Vector2(105f, -92f), new Vector2(180f, 50f),
            new Color32(0x6B, 0x2D, 0x2D, 0xFF), new Color32(0xB8, 0x8A, 0x52, 0xFF), font);
        _renameCancelButton.onClick.AddListener(CloseRenameModal);

        _renameModalRoot.SetActive(false);
    }

    static Button CreateModalButton(
        Transform parent, string name, string label,
        Vector2 pos, Vector2 size, Color32 bgColor, Color32 borderColor, TMP_FontAsset font)
    {
        var btnObj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
        btnObj.transform.SetParent(parent, false);
        var rt = btnObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        var img = btnObj.GetComponent<Image>();
        bool isGold = bgColor.g > bgColor.r;
        if (isGold && PactkeeperUISpriteKit.ApplyGoldButton(img, 2.0f))
        {
            img.color = new Color32(0xCE, 0xF5, 0xDA, 0xFF); // subtle emerald-gold tint for Save
        }
        else if (!isGold && PactkeeperUISpriteKit.ApplySilverButton(img, 2.0f))
        {
            img.color = new Color32(0xF5, 0xD0, 0xD0, 0xFF); // subtle crimson-iron tint for Cancel
        }
        else
        {
            img.color = bgColor;
            var outline = btnObj.GetComponent<Outline>();
            outline.effectColor = borderColor;
            outline.effectDistance = new Vector2(2f, -2f);
        }

        var btn = btnObj.GetComponent<Button>();
        btn.targetGraphic = img;

        var txtObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(btnObj.transform, false);
        var txtRt = txtObj.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        var tmp = txtObj.GetComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.font = font;
        tmp.fontSize = 23f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = new Color32(0xFA, 0xF3, 0xE3, 0xFF);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        return btn;
    }

    void ApplyXpTextContrast()
    {
        if (experienceText == null) return;

        experienceText.color = Color.white;
        experienceText.fontStyle |= FontStyles.Bold;

        if (experienceText.fontSharedMaterial != null)
        {
            if (_xpTextMaterialInstance != null)
                Destroy(_xpTextMaterialInstance);

            _xpTextMaterialInstance = new Material(experienceText.fontSharedMaterial);
            _xpTextMaterialInstance.EnableKeyword("OUTLINE_ON");
            _xpTextMaterialInstance.EnableKeyword("UNDERLAY_ON");

            var darkOutline = new Color32(0x18, 0x11, 0x0C, 0xFF); // #18110C
            if (_xpTextMaterialInstance.HasProperty(ShaderUtilities.ID_OutlineWidth))
                _xpTextMaterialInstance.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.25f);
            if (_xpTextMaterialInstance.HasProperty(ShaderUtilities.ID_OutlineColor))
                _xpTextMaterialInstance.SetColor(ShaderUtilities.ID_OutlineColor, darkOutline);
            if (_xpTextMaterialInstance.HasProperty(ShaderUtilities.ID_UnderlayColor))
                _xpTextMaterialInstance.SetColor(ShaderUtilities.ID_UnderlayColor, new Color32(0x18, 0x11, 0x0C, 0xEB));
            if (_xpTextMaterialInstance.HasProperty(ShaderUtilities.ID_UnderlayOffsetX))
                _xpTextMaterialInstance.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.45f);
            if (_xpTextMaterialInstance.HasProperty(ShaderUtilities.ID_UnderlayOffsetY))
                _xpTextMaterialInstance.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.55f);
            if (_xpTextMaterialInstance.HasProperty(ShaderUtilities.ID_UnderlayDilate))
                _xpTextMaterialInstance.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.22f);
            if (_xpTextMaterialInstance.HasProperty(ShaderUtilities.ID_UnderlaySoftness))
                _xpTextMaterialInstance.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.18f);

            experienceText.fontMaterial = _xpTextMaterialInstance;
        }
    }

    void ApplyStatsColumnPolish()
    {
        if (_statsAligned) return;
        _statsAligned = true;

        // Align all left-column stat rows neatly as: Label (left-aligned) | Value (right-aligned)
        // preserving exact child Tag horizontal start while unifying the right value edge.
        AlignStatRow(gemsText,      targetRightLocalInOverall: 320f, hasRightIcon: true);
        AlignStatRow(unitsCountText,    targetRightLocalInOverall: 320f, hasRightIcon: false);
        AlignStatRow(weaponsCountText,  targetRightLocalInOverall: 320f, hasRightIcon: false);
        AlignStatRow(trinketsCountText, targetRightLocalInOverall: 320f, hasRightIcon: false);
    }

    static void AlignStatRow(TMP_Text valueTmp, float targetRightLocalInOverall, bool hasRightIcon)
    {
        if (valueTmp == null) return;

        var valRt = valueTmp.rectTransform;
        var parentRt = valRt.parent as RectTransform;
        float parentOffsetX = parentRt != null ? parentRt.anchoredPosition.x : 0f;

        // Record child Tag(s) and icon world/parent positions before adjusting value rect
        var childSnapshots = new List<(RectTransform rt, Vector3 worldPos)>();
        for (int i = 0; i < valRt.childCount; i++)
        {
            if (valRt.GetChild(i) is RectTransform crt)
                childSnapshots.Add((crt, crt.position));
        }

        // Right-align the numeric value cleanly with uniform right edge & no wrapping
        float desiredWidth = 340f;
        float desiredCenterX = targetRightLocalInOverall - parentOffsetX - (desiredWidth * 0.5f);
        valRt.anchoredPosition = new Vector2(desiredCenterX, valRt.anchoredPosition.y);
        valRt.sizeDelta = new Vector2(desiredWidth, valRt.sizeDelta.y);
        valueTmp.alignment = TextAlignmentOptions.MidlineRight;
        valueTmp.textWrappingMode = TextWrappingModes.NoWrap;
        valueTmp.overflowMode = TextOverflowModes.Overflow;

        // Restore child Tag left alignment (prevent "Units\n:" wrap!) and place Gem icon cleanly right of value
        for (int i = 0; i < childSnapshots.Count; i++)
        {
            var (crt, oldWorldPos) = childSnapshots[i];
            crt.position = oldWorldPos;

            var childTmp = crt.GetComponent<TMP_Text>();
            if (childTmp != null)
            {
                childTmp.alignment = TextAlignmentOptions.MidlineLeft;
                childTmp.textWrappingMode = TextWrappingModes.NoWrap;
                childTmp.overflowMode = TextOverflowModes.Overflow;
                if (crt.sizeDelta.x < 185f)
                    crt.sizeDelta = new Vector2(185f, Mathf.Max(crt.sizeDelta.y, 38f));
                if (hasRightIcon && !string.IsNullOrEmpty(childTmp.text))
                    childTmp.text = childTmp.text.TrimEnd() + " ";
            }
            else if (hasRightIcon && crt.GetComponent<Image>() != null)
            {
                // Place Gem icon cleanly to the right of the right-aligned Gems value
                crt.anchoredPosition = new Vector2((desiredWidth * 0.5f) + 34f, 0f);
                var img = crt.GetComponent<Image>();
                img.preserveAspect = true;
            }
        }
    }

    public Sprite GetAvatarSprite(int avatarId)
    {
        if (_avatarOptions.Length == 0)
            CollectAvatarOptions();
        if (avatarId <= 0 || avatarId > _avatarOptions.Length || _avatarOptions[avatarId - 1] == null)
            return null;
        return _avatarOptions[avatarId - 1].sprite;
    }

    public static Sprite ResolveAvatar(int avatarId)
    {
        var managers = FindObjectsByType<ProfileTabManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (managers != null && managers.Length > 0)
        {
            Sprite sceneSprite = managers[0].GetAvatarSprite(avatarId);
            if (sceneSprite != null)
                return sceneSprite;
        }
        return AvatarSpriteCatalog.ResolveAvatar(avatarId);
    }

    void CollectAvatarOptions()
    {
        if (_avatarOptions.Length > 0 || changeAvatarPanel == null)
            return;

        var images = new List<Image>();
        var root = changeAvatarPanel.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            var image = child.GetComponent<Image>();
            var button = child.GetComponent<Button>();
            if (image == null || button == null)
                continue;

            int avatarId = images.Count + 1;
            button.onClick.AddListener(() => OnAvatarPicked(avatarId));
            images.Add(image);
        }

        _avatarOptions = images.ToArray();
    }

    void OnAvatarPicked(int avatarId)
    {
        _avatarEpoch++;
        int previous = _currentAvatarId;
        ApplyAvatar(avatarId);
        if (changeAvatarPanel != null)
            changeAvatarPanel.SetActive(false);
        StartCoroutine(SaveAvatar(avatarId, previous));
    }

    void OnSignatureEnded(string text)
    {
        text ??= string.Empty;
        if (text == _savedSignature)
            return;
        StartCoroutine(SaveSignature(text));
    }

    IEnumerator SaveAvatar(int avatarId, int previous)
    {
        if (config == null)
            yield break;

        using var request = Patch($"{config.backendUrl}/api/playerprofile/avatar", $"{{\"avatarId\":{avatarId}}}");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.responseCode >= 200 && request.responseCode < 300)
            yield break;

        Debug.LogError($"[ProfileTab] Save avatar failed ({request.responseCode}): {request.error}");
        if (_currentAvatarId == avatarId)
            ApplyAvatar(previous);
    }

    IEnumerator SaveSignature(string text)
    {
        if (config == null)
            yield break;

        string json = JsonUtility.ToJson(new SignatureBody { signature = text });
        using var request = Patch($"{config.backendUrl}/api/playerprofile/signature", json);
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.responseCode >= 200 && request.responseCode < 300)
        {
            _savedSignature = text;
            yield break;
        }

        Debug.LogError($"[ProfileTab] Save signature failed ({request.responseCode}): {request.error}");
        if (signatureInputField != null && !signatureInputField.isFocused)
            signatureInputField.SetTextWithoutNotify(_savedSignature);
    }

    IEnumerator SaveUsername(string newUsername)
    {
        if (config == null)
            yield break;

        _isSavingUsername = true;
        string previous = _savedUsername;
        if (usernameText != null)
            usernameText.text = newUsername;

        string json = JsonUtility.ToJson(new ChangeUsernameBody { newUsername = newUsername });
        using var request = Patch($"{config.backendUrl}/api/auth/username", json);
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();
        _isSavingUsername = false;

        if (request.responseCode >= 200 && request.responseCode < 300)
        {
            _savedUsername = newUsername;
            PlayerSession.Username = newUsername;

            if (usernameText != null)
                usernameText.text = newUsername;
            if (mainMenuUsernameText != null)
                mainMenuUsernameText.text = newUsername;
            if (mainMenuWelcomeText != null)
                mainMenuWelcomeText.text = Loc.Format(LocTables.MainMenu, LocKeys.MainMenu.WelcomeUser, newUsername);

            ClearStatus();
            yield break;
        }

        string serverError = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
        if (string.IsNullOrWhiteSpace(serverError))
            serverError = "Failed to change username.";
        else
            serverError = serverError.Trim().Trim('"');

        Debug.LogWarning($"[ProfileTab] Change username failed ({request.responseCode}): {serverError}");
        if (usernameText != null)
            usernameText.text = previous;
        SetStatus(serverError);
    }

    static UnityWebRequest Patch(string url, string json)
    {
        var request = UnityWebRequest.Put(url, json);
        request.method = "PATCH";
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        return request;
    }

    [System.Serializable]
    class SignatureBody
    {
        public string signature;
    }

    [System.Serializable]
    class ChangeUsernameBody
    {
        public string newUsername;
    }

    void ApplyAvatar(int avatarId)
    {
        _currentAvatarId = avatarId;
        Sprite chosen = null;
        if (avatarId > 0 && avatarId <= _avatarOptions.Length)
            chosen = _avatarOptions[avatarId - 1] != null ? _avatarOptions[avatarId - 1].sprite : null;

        SetAvatarImage(avatarImage, chosen, _defaultProfileSprite);
        SetAvatarImage(menuProfileImage, chosen, _defaultMenuSprite);
    }

    static void SetAvatarImage(Image image, Sprite chosen, Sprite fallback)
    {
        if (image == null)
            return;

        var sprite = chosen != null ? chosen : fallback;
        if (sprite == null)
            return;

        image.sprite = sprite;
        image.enabled = true;
    }

    void HidePanel()     { this.HidePanelImmediate(panel); }
    void SetStatus(string msg) { if (statusText != null) statusText.text = msg ?? string.Empty; }
    void ClearStatus()   { SetStatus(string.Empty); }

    [System.Serializable] private class IntArrayWrapper { public int[] items; }
}
