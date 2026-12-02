using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;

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
    bool _submittedViaEnter;

    void Awake()
    {
        if (avatarButton == null && avatarImage != null)
            avatarButton = avatarImage.GetComponent<Button>() ?? avatarImage.gameObject.AddComponent<Button>();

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
            changeNameInputField.onEndEdit.AddListener(OnChangeNameEndEdit);
            changeNameInputField.gameObject.SetActive(false);
        }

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
        {
            changeNameInputField.onSubmit.RemoveListener(OnChangeNameSubmitted);
            changeNameInputField.onEndEdit.RemoveListener(OnChangeNameEndEdit);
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
        if (changeNameInputField != null)
            changeNameInputField.gameObject.SetActive(false);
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
        SetStatus("Loading...");

        PlayerProfileResponse profile = null;
        yield return StartCoroutine(FetchProfile(p => profile = p));

        if (serial != _loadSerial)
            yield break;
        if (profile == null) { SetStatus("Failed to load profile"); yield break; }

        BindProfile(profile, avatarEpoch == _avatarEpoch);

        List<int> formationUIds = new();
        yield return StartCoroutine(FetchFormation(formationUIds));
        BindFormation(profile, formationUIds);

        yield return StartCoroutine(FetchStoryProgress());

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

        // Rating
        if (ratingText != null)
            ratingText.text = profile.rating.ToString();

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
            matchCountText.text = $"{totalMatches:D1} Matches";

        if (winrateText != null)
            winrateText.text = $"{winratePct}%";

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
                SetPortraitEmpty(image);
                if (frameImage   != null) SetPortraitEmpty(frameImage);
                if (halfFrameImg != null) SetPortraitEmpty(halfFrameImg);
                if (nameText     != null) nameText.text = string.Empty;
                continue;
            }

            int uId  = formationUIds[i];
            var unit = owned.Find(u => u.unitDefinitionUId == uId);

            if (unit == null)
            {
                SetPortraitEmpty(image);
                if (frameImage   != null) SetPortraitEmpty(frameImage);
                if (halfFrameImg != null) SetPortraitEmpty(halfFrameImg);
                if (nameText     != null) nameText.text = string.Empty;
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

        bool willOpen = !changeNameInputField.gameObject.activeSelf;
        changeNameInputField.gameObject.SetActive(willOpen);

        if (willOpen)
        {
            ClearStatus();
            changeNameInputField.transform.SetAsLastSibling();
            string current = !string.IsNullOrEmpty(_savedUsername)
                ? _savedUsername
                : (usernameText != null ? usernameText.text : PlayerSession.Username);
            changeNameInputField.SetTextWithoutNotify(current ?? string.Empty);
            changeNameInputField.ActivateInputField();
            changeNameInputField.Select();
        }
    }

    void OnAvatarClicked()
    {
        if (changeNameInputField != null)
            changeNameInputField.gameObject.SetActive(false);

        if (changeAvatarPanel == null)
            return;
        changeAvatarPanel.SetActive(!changeAvatarPanel.activeSelf);
    }

    void OnChangeNameSubmitted(string rawText)
    {
        if (_isSavingUsername)
            return;

        _submittedViaEnter = true;
        if (changeNameInputField != null)
            changeNameInputField.gameObject.SetActive(false);

        string nextName = (rawText ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(nextName) || nextName == _savedUsername)
            return;

        StartCoroutine(SaveUsername(nextName));
    }

    void OnChangeNameEndEdit(string _)
    {
        if (_submittedViaEnter)
        {
            _submittedViaEnter = false;
            return;
        }

        if (changeNameInputField != null && changeNameInputField.gameObject.activeSelf)
            changeNameInputField.gameObject.SetActive(false);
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
        if (managers == null || managers.Length == 0)
            return null;
        return managers[0].GetAvatarSprite(avatarId);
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
