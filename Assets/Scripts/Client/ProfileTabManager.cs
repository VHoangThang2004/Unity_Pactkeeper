using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// The player's profile over the main menu: their representative character, level, rank, team and collection.
/// Built in code. Positions as in the preview (E:/ClaudeHelpers/Profile), on a 1920 x 1080 stage in the middle of the panel.
/// </summary>
public class ProfileTabManager : MonoBehaviour
{
    [SerializeField] private BackendConfig config;
    [SerializeField] private UnitPrefabRegistry unitPrefabRegistry;
    [SerializeField] private GameObject panel;
    [SerializeField] private Sprite editIcon;
    [Tooltip("In the order of RankingManager.RankNames.")]
    [SerializeField] private Sprite[] rankTierSprites;

    [Header("On the main menu")]
    [SerializeField] private Image menuProfileImage;
    [SerializeField] private TMP_Text mainMenuUsernameText;
    [SerializeField] private TMP_Text mainMenuWelcomeText;

    public const int MaxNameLength = 20; // the server refuses longer ones
    private const int MaxMottoLength = 120, TeamSize = 5;

    private static readonly Color Cream = new Color32(0xF3, 0xE6, 0xCC, 0xFF);
    private static readonly Color Dim = new Color32(0xC0, 0xAD, 0x90, 0xFF);
    private static readonly Color Gold = new Color32(0xFF, 0xD0, 0x50, 0xFF);
    private static readonly Color Line = new Color32(0x6B, 0x4A, 0x35, 0xFF);
    private static readonly Color Well = new Color32(0x1D, 0x15, 0x19, 0xFF);
    private static readonly Color Ink = new Color32(0x2B, 0x1C, 0x12, 0xFF);
    private static readonly Color Shade = new Color32(0x0A, 0x06, 0x08, 0xC9);
    private static readonly Color Bad = new Color32(0xFF, 0x9A, 0x86, 0xFF);

    private Sprite _defaultMenuSprite;
    private RectTransform _stage, _content;
    private GameObject _popup;
    private TextMeshProUGUI _status;
    private Image _avatar;
    private PlayerProfileResponse _profile;
    private int[] _team = Array.Empty<int>();
    private StoryProgressData _story;
    private int _avatarId, _loadSerial;

    private void Awake()
    {
        if (menuProfileImage != null) _defaultMenuSprite = menuProfileImage.sprite;
        this.HidePanelImmediate(panel);
    }

    private void Update()
    {
        if (_popup != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ClosePopup();
    }

    public void Open()
    {
        BuildFrame();
        this.OpenPanel(panel);
        StartCoroutine(Load());
    }

    public void Close()
    {
        ClosePopup();
        this.ClosePanel(panel);
    }

    /// <summary>The avatar the server has for this player, also shown on the main menu.</summary>
    public void ApplySavedAvatar(int avatarId)
    {
        _avatarId = avatarId;
        Sprite sprite = AvatarSpriteCatalog.ResolveAvatar(avatarId);
        if (sprite == null) sprite = _defaultMenuSprite;
        if (sprite == null) return;
        if (menuProfileImage != null) menuProfileImage.sprite = sprite;
        if (_avatar != null) _avatar.sprite = sprite;
    }

    /// <summary>The unit that stands for the player: what the server says, or the first one they own.</summary>
    public static int ShownUnit(PlayerProfileResponse profile) =>
        profile.shownUnitId > 0 ? profile.shownUnitId : profile.ownedUnits?.FirstOrDefault()?.unitDefinitionUId ?? 0;

    /// <summary>What is missing to the next rank, for example "16 to Pactkeeper".</summary>
    public static string ToNextRank(int rating)
    {
        int next = RankingManager.TierOf(rating) + 1;
        return next < RankingManager.RankNames.Length
            ? $"{RankingManager.RankMinScores[next] - rating} to {RankingManager.RankNames[next]}" : "Highest rank";
    }

    // -------------------------------------------------------
    // Loading and saving
    // -------------------------------------------------------

    private IEnumerator Load()
    {
        int serial = ++_loadSerial;
        SetStatus(null);
        if (_profile == null) ComponentLoadingView.Show(panel.transform, "Loading Profile"); // later the old values stay until the new ones are here

        PlayerProfileResponse profile = null;
        int[] team = Array.Empty<int>();
        StoryProgressData story = null;
        var parts = new[]
        {
            StartCoroutine(Get("PlayerProfile", json => profile = JsonUtility.FromJson<PlayerProfileResponse>(json))),
            StartCoroutine(Get("TeamLoadout", json => team = JsonUtility.FromJson<IntArrayWrapper>("{\"items\":" + json + "}").items)),
            StartCoroutine(StoryClient.GetCurrent(config, progress => story = progress, () => { }))
        };
        foreach (Coroutine part in parts) yield return part;
        if (serial != _loadSerial) yield break; // opened again meanwhile

        ComponentLoadingView.Hide(panel.transform);
        if (profile == null)
        {
            if (_profile == null) ShowLoadFailed();
            else SetStatus("The newest values could not be loaded.");
            yield break;
        }
        (_profile, _team, _story) = (profile, team ?? Array.Empty<int>(), story);
        BuildContent();
        ApplySavedAvatar(profile.avatarId);
    }

    private IEnumerator Get(string address, Action<string> onSuccess)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/{address}");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success) onSuccess(request.downloadHandler.text);
        else Debug.LogWarning($"[Profile] {address} failed: {request.error}");
    }

    /// <param name="onDone">Gets null when it was saved, otherwise the reason why not.</param>
    private IEnumerator Save(string address, object body, Action<string> onDone)
    {
        using var request = UnityWebRequest.Put($"{config.backendUrl}/api/{address}", JsonUtility.ToJson(body));
        request.method = "PATCH";
        request.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            onDone(null);
            yield break;
        }
        Debug.LogWarning($"[Profile] Saving {address} failed ({request.responseCode}): {request.error}");
        string reason = request.responseCode == 400 ? request.downloadHandler.text.Trim().Trim('"') : string.Empty;
        onDone(reason.Length > 0 && reason[0] != '{' ? reason : "It could not be saved. Please try again.");
    }

    private void ChooseAvatar(int id)
    {
        ClosePopup();
        int before = _avatarId;
        if (id == before) return;
        ApplySavedAvatar(id);
        StartCoroutine(Save("playerprofile/avatar", new AvatarBody { avatarId = id }, error =>
        {
            SetStatus(error);
            if (error != null && _avatarId == id) ApplySavedAvatar(before);
        }));
    }

    private void ChooseRepresentative(int unitId)
    {
        ClosePopup();
        int before = _profile.shownUnitId;
        if (unitId == ShownUnit(_profile)) return;
        PlayerProfileResponse saving = _profile;
        Show(unitId);
        StartCoroutine(Save("playerprofile/representative", new RepresentativeBody { unitId = unitId }, error =>
        {
            SetStatus(error);
            if (error != null && _profile == saving && _profile.shownUnitId == unitId) Show(before);
        }));

        void Show(int id)
        {
            _profile.shownUnitId = id;
            BuildContent();
        }
    }

    private void SaveMotto(TMP_InputField field)
    {
        string motto = field.text.Trim(), before = _profile.signature ?? string.Empty;
        if (motto == before) return;
        _profile.signature = motto;
        StartCoroutine(Save("playerprofile/signature", new SignatureBody { signature = motto }, error =>
        {
            SetStatus(error);
            if (error == null) return;
            _profile.signature = before;
            if (field != null) field.SetTextWithoutNotify(before);
        }));
    }

    private void SaveName(string newName, TextMeshProUGUI hint, Button save)
    {
        newName = newName.Trim();
        if (newName.Length == 0)
        {
            Hint("Your name can't be empty.", Bad);
            return;
        }
        if (newName == _profile.username)
        {
            ClosePopup();
            return;
        }
        if (!save.interactable) return; // already on its way
        save.interactable = false;
        Hint("Saving...", Dim);
        StartCoroutine(Save("auth/username", new ChangeUsernameBody { newUsername = newName }, error =>
        {
            if (error != null)
            {
                if (hint == null) SetStatus(error); // the window was closed meanwhile
                else
                {
                    Hint(error, Bad);
                    save.interactable = true;
                }
                return;
            }
            PlayerSession.Username = _profile.username = newName;
            if (mainMenuUsernameText != null) mainMenuUsernameText.text = newName;
            if (mainMenuWelcomeText != null)
                mainMenuWelcomeText.text = Loc.Format(LocTables.MainMenu, LocKeys.MainMenu.WelcomeUser, newName);
            if (hint != null) ClosePopup();
            BuildContent();
        }));

        void Hint(string text, Color color)
        {
            hint.text = text;
            hint.color = color;
        }
    }

    // -------------------------------------------------------
    // The window
    // -------------------------------------------------------

    private void BuildFrame()
    {
        if (_stage != null) return;
        unitPrefabRegistry.Init();
        _stage = UIBuild.Rect("Stage", panel.transform, 0f, 0f, 1920f, 1080f);
        _stage.anchorMin = _stage.anchorMax = _stage.pivot = new Vector2(0.5f, 0.5f);
        _stage.anchoredPosition = Vector2.zero;

        Frame(_stage, 120f, 60f, 1680f, 960f);
        _content = UIBuild.Fill("Content", _stage);
        UIBuild.Button(UIBuild.Picture(UIBuild.Rect("Close", _stage, 1690f, 92f, 72f, 72f), PactkeeperUISpriteKit.CloseBtnPixel), Close);
        _status = Text(_stage, 724f, 1026f, 1030f, 36f, "", 26f, Bad, TextAlignmentOptions.MidlineRight);
    }

    private void SetStatus(string text) => _status.text = text ?? string.Empty;

    private void ShowLoadFailed()
    {
        UIBuild.Clear(_content);
        Text(_content, 460f, 440f, 1000f, 60f, "Your profile could not be loaded.", 40f, Cream, TextAlignmentOptions.Center);
        TextButton(_content, 800f, 540f, 320f, "Try again", true, () =>
        {
            UIBuild.Clear(_content);
            StartCoroutine(Load());
        });
    }

    private void BuildContent()
    {
        UIBuild.Clear(_content);
        BuildRepresentative();
        BuildIdentity();
        BuildRank();
        BuildTeam();

        WellBox(724f, 858f, 1030f, 118f);
        int all = unitPrefabRegistry.GetPlayableEntries().Count;
        Count(724f, 225f, $"{_profile.ownedUnits?.Length ?? 0} / {all}", "Units");
        Count(949f, 225f, $"{_profile.ownedWeapons?.Length ?? 0}", "Weapons");
        Count(1174f, 225f, $"{_profile.ownedTrinkets?.Length ?? 0}", "Trinkets");
        Count(1399f, 345f, _story != null ? $"Chapter {_story.chapterId}" : "-",
            _story == null ? "Story" : _story.isChapterCompleted ? "Story, completed" : $"Story, scene {_story.sceneId}");
    }

    private void BuildRepresentative()
    {
        int shown = ShownUnit(_profile);
        Image frame = UIBuild.Box("Representative", _content, 164f, 104f, 520f, 872f, Well, Line, 4f);
        var window = UIBuild.Rect("Window", frame.transform, 4f, 4f, 512f, 864f);
        window.gameObject.AddComponent<RectMask2D>();
        UIBuild.Picture(UIBuild.Rect("Art", window, -4f, 0f, 520f, 866f), unitPrefabRegistry.GetArt(shown));

        var fade = UIBuild.Rect("Fade", window, 0f, 480f, 512f, 160f).gameObject.AddComponent<UpFade>();
        fade.color = new Color32(0x0A, 0x06, 0x08, 0xE6);
        fade.raycastTarget = false;
        UIBuild.Picture(UIBuild.Rect("Dark", window, 0f, 640f, 512f, 224f), null).enabled = true;
        window.Find("Dark").GetComponent<Image>().color = fade.color;

        Text(window, 26f, 640f, 460f, 36f, "Representative", 28f, Gold);
        Text(window, 26f, 674f, 460f, 70f, shown > 0 ? unitPrefabRegistry.GetName(shown) : "No unit yet", 60f, Cream, TextAlignmentOptions.MidlineLeft);
        TextButton(window, 26f, 766f, 460f, "Change character", false, OpenRepresentatives);
    }

    private void BuildIdentity()
    {
        _avatar = UIBuild.Picture(UIBuild.Rect("Avatar", _content, 724f, 112f, 140f, 140f), null, true);
        _avatar.enabled = true;
        ApplySavedAvatar(_avatarId);
        UIBuild.Button(_avatar, OpenAvatars);

        TextMeshProUGUI username = Text(_content, 890f, 108f, 690f, 70f, _profile.username, 60f, Cream, TextAlignmentOptions.MidlineLeft);
        username.textWrappingMode = TextWrappingModes.NoWrap;
        username.ForceMeshUpdate();
        EditButton(_content, 890f + Mathf.Min(690f, username.textBounds.size.x) + 20f, 118f, OpenRename);

        bool top = _profile.isMaxLevel || _profile.maxLevel > 0 && _profile.level >= _profile.maxLevel;
        int needed = Mathf.Max(1, _profile.maxExperience);
        Text(_content, 890f, 184f, 280f, 34f, $"Level {_profile.level}", 28f, Cream);
        Text(_content, 1170f, 184f, 280f, 34f, top ? "Highest level" : $"{_profile.experience} / {needed} XP", 28f, Dim, TextAlignmentOptions.TopRight);
        Bar(890f, 220f, 560f, top ? 1f : (float)_profile.experience / needed);
        Text(_content, 1490f, 188f, 264f, 30f, "Player ID", 24f, Dim);
        Text(_content, 1490f, 218f, 264f, 30f, HashToUid(_profile.playerId), 24f, Cream);

        TMP_InputField motto = Field(_content, 724f, 282f, 1030f, 72f, _profile.signature, "Write a motto", MaxMottoLength, 28f, 74f);
        motto.onValueChanged.AddListener(_ => FitMotto(motto));
        FitMotto(motto);
        motto.onEndEdit.AddListener(_ => SaveMotto(motto));
        EditButton(_content, 1694f, 294f, motto.ActivateInputField);
    }

    private static void FitMotto(TMP_InputField field) => field.pointSize = field.text.Length > 55 ? 21f : 28f; // long ones need two lines

    private void BuildRank()
    {
        int tier = RankingManager.TierOf(_profile.rating), matches = _profile.rankWins + _profile.rankLosses;
        WellBox(724f, 378f, 1030f, 216f);
        UIBuild.Picture(UIBuild.Rect("Badge", _content, 746f, 396f, 180f, 180f), tier < rankTierSprites.Length ? rankTierSprites[tier] : null, true);
        Text(_content, 956f, 396f, 500f, 62f, RankingManager.RankNames[tier], 48f, Cream, TextAlignmentOptions.MidlineLeft);
        Text(_content, 956f, 472f, 200f, 36f, $"{_profile.rating} points", 28f, Cream);
        Text(_content, 1156f, 472f, 300f, 36f, ToNextRank(_profile.rating), 24f, Dim, TextAlignmentOptions.TopRight);
        Bar(956f, 512f, 500f, tier == RankingManager.RankNames.Length - 1 ? 1f : RankingManager.BarOf(_profile.rating, _profile.rating).to);

        Text(_content, 1480f, 400f, 260f, 52f, matches > 0 ? $"{Mathf.RoundToInt(100f * _profile.rankWins / matches)}%" : "-", 44f, Cream, TextAlignmentOptions.Center);
        Text(_content, 1480f, 452f, 260f, 36f, "Winrate", 28f, Dim, TextAlignmentOptions.Center);
        Text(_content, 1480f, 504f, 260f, 74f, $"{_profile.rankWins} wins\n{_profile.rankLosses} losses", 28f, Dim, TextAlignmentOptions.Center);
    }

    private void BuildTeam()
    {
        Text(_content, 724f, 610f, 500f, 36f, "Current team", 28f, Gold);
        for (int i = 0; i < TeamSize; i++)
        {
            int unit = i < _team.Length ? _team[i] : 0;
            Transform slot = WellBox(724f + i * 212.5f, 654f, 180f, 180f);
            if (unit > 0) MatchResultManager.UnitPicture(unitPrefabRegistry, slot, unit, 90f, 78f, 4f, true);
            Text(slot, 6f, 138f, 168f, 36f, unit > 0 ? unitPrefabRegistry.GetName(unit) : "Empty", 28f, unit > 0 ? Cream : Dim, TextAlignmentOptions.Center);
        }
    }

    private void Count(float x, float width, string number, string label)
    {
        Text(_content, x, 868f, width, 54f, number, 44f, Cream, TextAlignmentOptions.Center);
        Text(_content, x, 922f, width, 38f, label, 28f, Dim, TextAlignmentOptions.Center);
    }

    // -------------------------------------------------------
    // The small windows over it
    // -------------------------------------------------------

    private RectTransform OpenPopup(float x, float y, float width, float height)
    {
        ClosePopup();
        RectTransform root = UIBuild.Fill("Popup", _stage);
        _popup = root.gameObject;
        var shade = UIBuild.Rect("Shade", root, -1920f, -1080f, 5760f, 3240f).gameObject.AddComponent<Image>(); // past the stage on every screen shape
        shade.color = Shade;
        var outside = shade.gameObject.AddComponent<Button>();
        outside.transition = Selectable.Transition.None;
        outside.onClick.AddListener(ClosePopup);
        Frame(root, x, y, width, height);
        return root;
    }

    private void ClosePopup()
    {
        if (_popup == null) return;
        _popup.SetActive(false);
        Destroy(_popup);
        _popup = null;
    }

    private void OpenRepresentatives()
    {
        RectTransform root = OpenPopup(90f, 180f, 1740f, 750f);
        Text(root, 150f, 246f, 1200f, 60f, "Choose your representative", 48f, Cream, TextAlignmentOptions.MidlineLeft);
        Text(root, 150f, 312f, 1500f, 40f, "Shown on your profile and to your opponent when a match is found.", 28f, Dim);

        var owned = new HashSet<int>((_profile.ownedUnits ?? Array.Empty<OwnedUnitDto>()).Select(u => u.unitDefinitionUId));
        List<UnitPrefabRegistry.Entry> units = unitPrefabRegistry.GetPlayableEntries();
        var cards = new List<(int id, Image edge, TextMeshProUGUI name)>();
        int chosen = ShownUnit(_profile);
        float step = Mathf.Min(234f, 1620f / Mathf.Max(1, units.Count)), left = 960f - (step * units.Count - 22f) / 2f;
        for (int i = 0; i < units.Count; i++)
        {
            UnitPrefabRegistry.Entry unit = units[i];
            bool mine = owned.Contains(unit.uId);
            Image edge = UIBuild.Box("Card", _popup.transform, left + i * step, 376f, step - 22f, 420f, Well, Line, 5f);
            Image art = UIBuild.Picture(UIBuild.Rect("Art", edge.transform, 5f, 5f, step - 32f, (step - 32f) * 5f / 3f), unit.art);
            TextMeshProUGUI label = Text(edge.transform, 5f, 352f, step - 32f, 60f, unit.unitName, 30f, mine ? Cream : Dim, TextAlignmentOptions.Center);
            if (mine)
            {
                cards.Add((unit.uId, edge, label));
                UIBuild.Button(edge, () => { chosen = unit.uId; Mark(); });
            }
            else
            {
                art.color = new Color(0.28f, 0.28f, 0.3f);
                Text(edge.transform, 5f, 130f, step - 32f, 90f, "Not owned\nyet", 28f, Cream, TextAlignmentOptions.Center);
            }
        }
        Mark();
        TextButton(root, 660f, 822f, 280f, "Cancel", false, ClosePopup);
        TextButton(root, 980f, 822f, 280f, "Choose", true, () => ChooseRepresentative(chosen));

        void Mark()
        {
            foreach (var (id, edge, label) in cards)
            {
                edge.color = id == chosen ? Gold : Line;
                label.color = id == chosen ? Gold : Cream;
            }
        }
    }

    private void OpenAvatars()
    {
        RectTransform root = OpenPopup(370f, 230f, 1180f, 640f);
        Text(root, 430f, 290f, 900f, 60f, "Choose your avatar", 48f, Cream, TextAlignmentOptions.MidlineLeft);
        for (int id = 1; AvatarSpriteCatalog.ResolveAvatar(id) != null; id++)
        {
            int avatar = id;
            float x = 440f + (id - 1) % 5 * 215f, y = 380f + (id - 1) / 5 * 215f;
            if (id == _avatarId) UIBuild.Box("Chosen", root, x - 10f, y - 10f, 200f, 200f, Well, Gold, 5f);
            UIBuild.Button(UIBuild.Picture(UIBuild.Rect("Avatar", root, x, y, 180f, 180f), AvatarSpriteCatalog.ResolveAvatar(id), true), () => ChooseAvatar(avatar));
        }
    }

    private void OpenRename()
    {
        RectTransform root = OpenPopup(510f, 310f, 900f, 450f);
        Text(root, 580f, 364f, 760f, 60f, "Change your name", 48f, Cream, TextAlignmentOptions.MidlineLeft);
        TMP_InputField field = Field(root, 580f, 454f, 760f, 92f, _profile.username, "Your name", MaxNameLength, 40f, 24f);
        TextMeshProUGUI hint = Text(root, 580f, 560f, 760f, 40f, $"At most {MaxNameLength} letters", 28f, Dim);
        TextButton(root, 580f, 630f, 360f, "Cancel", false, ClosePopup);
        Button save = null;
        save = TextButton(root, 980f, 630f, 360f, "Save", true, () => SaveName(field.text, hint, save));
        field.onSubmit.AddListener(_ => SaveName(field.text, hint, save));
        field.ActivateInputField();
    }

    // -------------------------------------------------------
    // Pieces
    // -------------------------------------------------------

    private static TextMeshProUGUI Text(Transform parent, float x, float y, float width, float height, string content, float size, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.TopLeft) => UIBuild.Text("Text", parent, x, y, width, height, content, size, color, align, 16f);

    private Transform WellBox(float x, float y, float width, float height) =>
        UIBuild.Box("Well", _content, x, y, width, height, Well, Line, 4f).transform;

    private static void Frame(Transform parent, float x, float y, float width, float height)
    {
        var frame = UIBuild.Rect("Frame", parent, x, y, width, height).gameObject.AddComponent<Image>(); // also catches clicks
        PactkeeperUISpriteKit.ApplyModalFrame(frame);
    }

    private void Bar(float x, float y, float width, float part)
    {
        RectTransform bar = UIBuild.Rect("Bar", _content, x, y, width, 40f);
        UIBuild.Picture(bar, PactkeeperUISpriteKit.ProgressBarFrame).type = Image.Type.Sliced;
        RectTransform inside = UIBuild.Fill("Inside", bar);
        inside.offsetMin = new Vector2(14f, 12f);
        inside.offsetMax = new Vector2(-14f, -12f);
        RectTransform fill = UIBuild.Fill("Fill", inside);
        fill.anchorMax = new Vector2(Mathf.Clamp01(part), 1f);
        UIBuild.Picture(fill, PactkeeperUISpriteKit.ProgressBarFillGold);
    }

    private static Button TextButton(Transform parent, float x, float y, float width, string label, bool gold, Action onClick)
    {
        var image = UIBuild.Rect(label, parent, x, y, width, 74f).gameObject.AddComponent<Image>();
        if (gold) PactkeeperUISpriteKit.ApplyGoldButton(image);
        else PactkeeperUISpriteKit.ApplyWoodButton(image);
        Text(image.transform, 16f, 6f, width - 32f, 62f, label, 28f, gold ? Ink : Cream, TextAlignmentOptions.Center);
        return UIBuild.Button(image, onClick);
    }

    private void EditButton(Transform parent, float x, float y, Action onClick) =>
        UIBuild.Button(UIBuild.Picture(UIBuild.Rect("Edit", parent, x, y, 62f, 48f), editIcon, true), onClick);

    private static TMP_InputField Field(Transform parent, float x, float y, float width, float height, string content, string empty, int limit, float size, float right)
    {
        Image box = UIBuild.Box("Field", parent, x, y, width, height, Well, Line, 4f);
        box.gameObject.SetActive(false); // the field looks for its parts when it wakes up
        box.raycastTarget = true;
        RectTransform view = UIBuild.Fill("View", box.transform);
        view.offsetMin = new Vector2(24f, 6f);
        view.offsetMax = new Vector2(-right, -6f);
        view.gameObject.AddComponent<RectMask2D>();

        var field = box.gameObject.AddComponent<TMP_InputField>();
        field.textViewport = view;
        field.textComponent = Part("", Cream);
        field.placeholder = Part(empty, Dim);
        field.pointSize = size; // it sets the size of its texts itself
        field.targetGraphic = box;
        field.customCaretColor = true;
        field.caretColor = Gold;
        field.caretWidth = 3;
        field.selectionColor = new Color(1f, 0.82f, 0.31f, 0.35f);
        field.characterLimit = limit;
        field.lineType = limit > MaxNameLength ? TMP_InputField.LineType.MultiLineSubmit : TMP_InputField.LineType.SingleLine; // a long motto uses a second line, Enter still ends it
        field.SetTextWithoutNotify(content ?? string.Empty);
        box.gameObject.SetActive(true);
        return field;

        TextMeshProUGUI Part(string text, Color color)
        {
            TextMeshProUGUI part = Text(view, 0f, 0f, 0f, 0f, text, size, color, TextAlignmentOptions.MidlineLeft);
            part.enableAutoSizing = false; // the field places its cursor wrong with it
            part.fontSize = size;
            RectTransform rect = part.rectTransform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            (rect.anchorMin, rect.anchorMax, rect.offsetMin, rect.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            return part;
        }
    }

    /// <summary>The player id as a ten digit number, always the same for the same player.</summary>
    private static string HashToUid(string playerId)
    {
        if (string.IsNullOrEmpty(playerId)) return "0000000000";
        ulong hash = 14695981039346656037UL; // FNV-1a
        foreach (char c in playerId)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }
        return (hash % 10_000_000_000UL).ToString("D10");
    }

    /// <summary>A box that goes from its colour at the bottom to see-through at the top.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    private class UpFade : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh); // corners: bottom left, top left, top right, bottom right
            for (int i = 1; i < 3; i++)
            {
                UIVertex corner = default;
                mesh.PopulateUIVertex(ref corner, i);
                corner.color.a = 0;
                mesh.SetUIVertex(corner, i);
            }
        }
    }

    [Serializable] private class IntArrayWrapper { public int[] items; }
    [Serializable] private class AvatarBody { public int avatarId; }
    [Serializable] private class RepresentativeBody { public int unitId; }
    [Serializable] private class SignatureBody { public string signature; }
    [Serializable] private class ChangeUsernameBody { public string newUsername; }
}
