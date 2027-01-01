using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full loading screen: one character with a tip about their passive, a lineup of the classes with their skills, or both players of a found match.
/// The bar shows only when a caller knows the real progress, and never runs backwards.
/// Several of these can follow each other while a battle loads (the one that survives scene changes, then the battle's own),
/// so what is shown is shared between them.
/// </summary>
public class LoadingScreen : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private TextMeshProUGUI loadingText;
    [SerializeField] private UnitPrefabRegistry units;
    [SerializeField] private ClassDefinitionRegistry classes;

    public const int Lineup = 0;
    private const int ClassCount = 7;
    private const int Match = ClassCount + 1;
    private const int SameLoadingFrames = 60; // a new Show within this many frames continues the same loading
    private const float LineupSeconds = 5f, FadeSeconds = 0.4f;
    private const float ReadSeconds = 3f; // long enough to see the character and read the tip

    private static readonly Color Cream = new Color32(0xF3, 0xE6, 0xCC, 0xFF);
    private static readonly Color Gold = new Color32(0xFF, 0xD0, 0x50, 0xFF);
    private static readonly Color Line = new Color32(0x6B, 0x4A, 0x35, 0xFF);
    private static readonly Color Dim = new Color32(0xC0, 0xAD, 0x90, 0xFF);
    private static readonly Color CardAside = new Color32(0xA0, 0x9A, 0x9C, 0xFF);
    private static readonly Color LineupTone = new Color32(0x12, 0x10, 0x12, 0xFF);

    // Unit id = class id. The colour behind each picture is taken from its own dark parts.
    private static readonly Color32[] Tones =
    {
        default, new(0x0C, 0x12, 0x1B, 0xFF), new(0x15, 0x16, 0x1D, 0xFF), new(0x17, 0x0D, 0x09, 0xFF), new(0x17, 0x10, 0x0D, 0xFF),
        new(0x0F, 0x10, 0x15, 0xFF), new(0x08, 0x16, 0x13, 0xFF), new(0x1C, 0x0A, 0x12, 0xFF)
    };

    private static int _loadings, _start = -1, _look, _lastFrame = int.MinValue / 2;
    private static float _progress, _barShown, _lineupSince, _since;
    private static string _message;
    private static MatchFound _match;
    private static bool _matchWaits;

    private RectTransform _content, _barFill;
    private GameObject _bar;
    private TextMeshProUGUI _percent;
    private RectTransform _skills; // of the class in front
    private int _skillsOf;
    private readonly List<(int id, Image card, TextMeshProUGUI name)> _cards = new();
    private int _builtLook = -1;
    private MatchFound _builtMatch;

    private CanvasGroup _group;
    private bool _leaving, _hideWanted;
    private RawImage _picture; // what fades out: one flat picture, so all parts leave at the same time

    /// <summary>False once it starts to fade out.</summary>
    public bool IsVisible => !_leaving && panel != null && panel.activeInHierarchy;

    /// <summary>What the n-th loading shows: every third is the lineup, the others go through all characters without a repeat.</summary>
    public static int LookFor(int loading, int start) =>
        loading % 3 == 2 ? Lineup : (loading - loading / 3 + start) % ClassCount + 1;

    /// <summary>The bar never runs backwards. A negative value means "not known" and changes nothing.</summary>
    public static float NextProgress(float current, float wanted) => Mathf.Max(current, Mathf.Clamp01(wanted));

    /// <summary>The next Show starts a new loading with these two players.</summary>
    public static void SetMatch(MatchFound match)
    {
        _match = match;
        _matchWaits = true;
    }

    /// <summary>The passive of a unit. Not for the class lineup: a class only decides move, attack and class skill.</summary>
    public static string TipFor(int uId) => uId switch
    {
        1 => "Strike from above: hitting the tiles below you deals double damage.",
        2 => "Act with the Tank, and the next hit on it deals at most 1 damage.",
        3 => "Keep moving: 3 moves close together load an attack with double damage.",
        4 => "Keep shooting: every second attack loads one with double damage.",
        5 => "Healing a hurt ally gives 1 SP back.",
        6 => "Use the class skill first: the next weapon attack hits every enemy in reach.",
        7 => "Getting hurt makes the Slayer stronger: the next hit also heals it.",
        _ => string.Empty
    };

    /// <param name="progress">0 to 1 when the caller knows how far the loading is, otherwise leave it out.</param>
    public void Show(string message = null, float progress = -1f)
    {
        _leaving = _hideWanted = false;
        DropPicture();
        if (panel != null) panel.SetActive(true);
        if (_group == null) _group = gameObject.GetOrAddComponent<CanvasGroup>();
        _group.alpha = 1f;
        _group.blocksRaycasts = true;

        if (_matchWaits || Time.frameCount < _lastFrame || Time.frameCount - _lastFrame > SameLoadingFrames)
        {
            if (_start < 0) _start = Random.Range(0, ClassCount);
            _look = _matchWaits ? Match : LookFor(_loadings++, _start);
            _matchWaits = false;
            _progress = _barShown = 0f;
            _lineupSince = Time.unscaledTime;
            _since = Time.realtimeSinceStartup;
            _message = null;
        }
        _message = message ?? _message ?? Loc.Get(LocTables.Shared, LocKeys.Shared.Loading);
        _lastFrame = Time.frameCount;
        _progress = NextProgress(_progress, progress);

        Build();
        Refresh(1f);
    }

    // Some scenes switch the object on directly instead of calling Show
    private void OnEnable() => Show();

    /// <summary>True until the screen was up long enough to be read.</summary>
    public static bool TooEarlyToHide(float secondsShown) => secondsShown < ReadSeconds;

    /// <summary>Goes away softly, but never before it could be read. IsVisible stays true until then, so nothing starts behind it.</summary>
    public void Hide()
    {
        if (!IsVisible || _group == null)
        {
            if (!_leaving && panel != null) panel.SetActive(false);
            return;
        }
        _hideWanted = true; // Update does the rest
    }

    private void Update()
    {
        if (_leaving)
        {
            _group.alpha -= Mathf.Min(Time.unscaledDeltaTime, 1f / 30f) / FadeSeconds;
            if (_group.alpha > 0f) return;
            _leaving = false;
            DropPicture();
            panel.SetActive(false);
            return;
        }
        if (!IsVisible || _content == null) return;
        if (_hideWanted && !TooEarlyToHide(Time.realtimeSinceStartup - _since))
        {
            _hideWanted = false;
            _leaving = true;
            _group.blocksRaycasts = false;
            TakePicture();
            return;
        }
        _lastFrame = Time.frameCount;
        _barShown = Mathf.MoveTowards(_barShown, _progress, Time.unscaledDeltaTime);
        Refresh(Time.unscaledDeltaTime * 4f);
    }

    /// <summary>Replaces the finished screen by one picture of itself. Fading the layers one by one lets the ones below shine through.</summary>
    private void TakePicture()
    {
        Canvas root = GetComponentInParent<Canvas>()?.rootCanvas;
        if (root == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        Rect size = root.pixelRect;
        if (size.width < 1f || size.height < 1f) return;

        var target = new RenderTexture((int)size.width, (int)size.height, 24);
        var camera = new GameObject("PictureCamera").AddComponent<Camera>();
        camera.enabled = false;
        camera.transform.position = new Vector3(0f, 0f, -50000f); // far from everything in the scene
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 10f;
        camera.targetTexture = target;

        var canvas = new GameObject("PictureCanvas").AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 5f;
        canvas.scaleFactor = root.scaleFactor;
        canvas.referencePixelsPerUnit = root.referencePixelsPerUnit;
        canvas.additionalShaderChannels = root.additionalShaderChannels;

        _content.SetParent(canvas.transform, false);
        Canvas.ForceUpdateCanvases();
        camera.Render();
        _content.SetParent(transform, false);
        _content.gameObject.SetActive(false);
        camera.targetTexture = null;
        Destroy(canvas.gameObject);
        Destroy(camera.gameObject);

        _picture = UIBuild.Fill("Picture", transform).gameObject.AddComponent<RawImage>();
        _picture.texture = target;
        _picture.raycastTarget = false;
    }

    private void DropPicture()
    {
        if (_picture == null) return;
        var texture = (RenderTexture)_picture.texture;
        Destroy(_picture.gameObject);
        _picture = null;
        texture.Release();
        Destroy(texture);
        if (_content != null) _content.gameObject.SetActive(true);
    }

    private void OnDestroy()
    {
        if (_picture != null) ((RenderTexture)_picture.texture).Release();
    }

    private void Refresh(float blend)
    {
        if (_bar == null) return;
        loadingText.text = _message;
        _bar.SetActive(_progress > 0f);
        _barFill.anchorMax = new Vector2(_barShown, 1f);
        _percent.text = Mathf.RoundToInt(_barShown * 100f) + "%";

        if (_cards.Count == 0) return;
        int front = (_loadings / 3 + (int)((Time.unscaledTime - _lineupSince) / LineupSeconds)) % _cards.Count; // the next lineup starts with the next class
        for (int i = 0; i < _cards.Count; i++)
        {
            var (id, card, label) = _cards[i];
            bool chosen = i == front;
            card.color = Color.Lerp(card.color, chosen ? Color.white : CardAside, blend);
            label.color = chosen ? Gold : Dim;
            RectTransform rect = card.rectTransform;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, Mathf.Lerp(rect.anchoredPosition.y, chosen ? -90f : -120f, blend));
            if (chosen && _skillsOf != id) ShowSkills(id);
        }
    }

    // -------------------------------------------------------
    // Building. Positions as in the preview (E:/ClaudeHelpers/StyleSheet), on a 1920 x 1080 stage in the middle of the screen
    // -------------------------------------------------------

    private void Build()
    {
        if (_builtLook == _look && _content != null && (_look != Match || _builtMatch == _match)) return;
        _builtMatch = _match;
        _builtLook = _look;
        if (_content != null)
        {
            // Text and hourglass belong to the prefab, keep them
            loadingText.transform.SetParent(transform, false);
            GetComponentInChildren<SpriteFrameAnimator>(true)?.transform.SetParent(transform, false);
            Destroy(_content.gameObject);
        }
        _cards.Clear();
        _skillsOf = 0;

        var hourglass = GetComponentInChildren<SpriteFrameAnimator>(true);
        _content = UIBuild.Fill("Content", transform);
        var backdrop = _content.gameObject.AddComponent<Image>(); // also catches clicks, so nothing behind can be pressed
        backdrop.color = _look is Lineup or Match ? LineupTone : Tones[_look];

        RectTransform stage = UIBuild.Rect("Stage", _content, 0f, 0f, 1920f, 1080f);
        stage.anchorMin = stage.anchorMax = stage.pivot = new Vector2(0.5f, 0.5f);
        stage.anchoredPosition = Vector2.zero;

        if (_look == Match) _content.gameObject.AddComponent<MatchFoundLook>().Build(_match, units, stage);
        else if (_look == Lineup) BuildLineup(stage);
        else BuildCharacter(stage, _look);

        var (x, y, width) = _look switch { Match => (510f, 950f, 900f), Lineup => (380f, 880f, 1160f), _ => (900f, 850f, 860f) };
        float glass = _look == Match ? 112f : 128f;
        if (hourglass != null) Place((RectTransform)hourglass.transform, stage, x, y, glass, glass);
        Place(loadingText.rectTransform, stage, x + 154f, y + 14f, width - 254f, 40f);
        loadingText.alignment = TextAlignmentOptions.Left;
        loadingText.color = Cream;
        loadingText.enableAutoSizing = true;
        loadingText.fontSizeMin = 20f;
        loadingText.fontSizeMax = 28f;

        RectTransform bar = UIBuild.Rect("Bar", stage, x + 154f, y + 62f, width - 154f, 40f);
        _bar = bar.gameObject;
        UIBuild.Picture(bar, PactkeeperUISpriteKit.ProgressBarFrame).type = Image.Type.Sliced;
        RectTransform inside = UIBuild.Fill("Inside", bar);
        inside.offsetMin = new Vector2(14f, 12f);
        inside.offsetMax = new Vector2(-14f, -12f);
        _barFill = UIBuild.Fill("Fill", inside);
        UIBuild.Picture(_barFill, PactkeeperUISpriteKit.ProgressBarFillGold);
        _percent = UIBuild.Text("Percent", bar, width - 254f, -48f, 100f, 40f, "", 28f, Cream, TextAlignmentOptions.Right);
    }

    private static void Place(RectTransform rect, Transform parent, float x, float y, float width, float height)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private void BuildCharacter(Transform stage, int uId)
    {
        UnitPrefabRegistry.Entry unit = default;
        if (units != null)
            foreach (var entry in units.Entries)
                if (entry.uId == uId) unit = entry;

        UIBuild.Picture(UIBuild.Rect("Art", stage, 150f, 0f, 648f, 1080f), unit.art);
        Fade(stage, 149f, 141f, Tones[uId]);
        Fade(stage, 799f, -141f, Tones[uId]);

        UIBuild.Text("Name", stage, 900f, 236f, 860f, 110f, unit.unitName, 96f, Cream, TextAlignmentOptions.BottomLeft);
        UIBuild.Text("Class", stage, 900f, 356f, 860f, 52f, CombatTooltipBuilder.GetClassNameById(uId), 40f, Gold);
        UIBuild.Rect("Line", stage, 900f, 448f, 860f, 3f).gameObject.AddComponent<Image>().color = Line;
        UIBuild.Text("TipTitle", stage, 900f, 478f, 860f, 40f, "Passive", 28f, Dim);
        UIBuild.Text("Tip", stage, 900f, 520f, 860f, 200f, TipFor(uId), 40f, Cream);
    }

    /// <summary>Blends the edge of the picture into the colour behind it. A negative width fades to the left.</summary>
    private static void Fade(Transform stage, float x, float width, Color tone)
    {
        var rect = UIBuild.Rect("Fade", stage, x, 0f, Mathf.Abs(width), 1080f);
        if (width < 0f) rect.localScale = new Vector3(-1f, 1f, 1f);
        rect.gameObject.AddComponent<EdgeFade>().color = tone;
    }

    private void BuildLineup(Transform stage)
    {
        const float cardWidth = 270f, gap = 30f;
        for (int id = 1; id <= ClassCount; id++)
        {
            Sprite card = classes != null ? classes.GetCard(new[] { id }) : null;
            if (card == null) continue; // the Slayer has no card yet, it joins by itself once it has one
            _cards.Add((id, UIBuild.Picture(UIBuild.Rect("Card", stage, 0f, 120f, cardWidth, 450f), card),
                UIBuild.Text("Class", stage, 0f, 590f, cardWidth, 44f, CombatTooltipBuilder.GetClassNameById(id), 32f, Dim, TextAlignmentOptions.Top)));
        }

        float step = Mathf.Min(cardWidth + gap, 1890f / Mathf.Max(1, _cards.Count));
        float left = (1920f - step * _cards.Count + step - cardWidth) / 2f;
        for (int i = 0; i < _cards.Count; i++)
        {
            _cards[i].card.rectTransform.anchoredPosition = new Vector2(left + i * step, -120f);
            _cards[i].name.rectTransform.anchoredPosition = new Vector2(left + i * step, -590f);
        }
    }

    /// <summary>What a class skill does, short enough for a loading screen.</summary>
    public static string ClassSkillText(int classId) => classId switch
    {
        1 => "The move can be used once more in this Instant.",
        2 => "Swaps places with an ally.",
        3 => "Pushes a unit 1 tile away.",
        4 => "Attacks and skills reach 1 tile further for 10 Instants.",
        5 => "Takes over an ally's remaining Steps, so the ally is ready now.",
        6 => "Pulls a unit closer.",
        _ => ""
    };

    private void ShowSkills(int classId)
    {
        _skillsOf = classId;
        if (_skills != null) Destroy(_skills.gameObject);
        _skills = UIBuild.Rect("Skills", _cards[0].card.transform.parent, 150f, 656f, 1620f, Grid);
        var entry = classes.Get(classId);
        ShowSkill(0f, "Move", entry.move, entry.move != null ? entry.move.skillName : "", new Color32(0x4F, 0xB8, 0xFF, 0xFF));
        ShowSkill(540f, "Attack", entry.attack, entry.attack != null ? entry.attack.skillName : "", new Color32(0xFF, 0x50, 0x5C, 0xFF));
        ShowSkill(1080f, "Class skill", entry.classSkill, ClassSkillText(classId), Gold);
    }

    private const int Reach = 3; // tiles to each side: the longest reach is the Druid's pull
    private const float Cell = 27f, Grid = Cell * (2 * Reach + 1);

    // The tiles it reaches, drawn from the skill itself; the small light square is the unit
    private void ShowSkill(float x, string title, SkillDefinition skill, string text, Color color)
    {
        if (skill == null) return;
        for (int dx = -Reach; dx <= Reach; dx++)
            for (int dy = -Reach; dy <= Reach; dy++)
            {
                bool reached = System.Array.IndexOf(skill.targetPattern.cells, new Vector2Int(dx, dy)) >= 0;
                UIBuild.Rect("Tile", _skills, x + (dx + Reach) * Cell, (Reach - dy) * Cell, Cell - 3f, Cell - 3f)
                    .gameObject.AddComponent<Image>().color = reached ? color : new Color32(0x2E, 0x26, 0x28, 0xFF);
            }
        UIBuild.Rect("Unit", _skills, x + Reach * Cell + 6f, Reach * Cell + 6f, Cell - 15f, Cell - 15f).gameObject.AddComponent<Image>().color = Cream;
        UIBuild.Text("Title", _skills, x + Grid + 20f, 14f, 320f, 44f, title, 34f, color);
        UIBuild.Text("Text", _skills, x + Grid + 20f, 62f, 310f, 120f, text, 26f, Cream);
    }

    /// <summary>A box that goes from its colour on the left to see-through on the right.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal class EdgeFade : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh); // corners: bottom left, top left, top right, bottom right
            for (int i = 2; i < 4; i++)
            {
                UIVertex corner = default;
                mesh.PopulateUIVertex(ref corner, i);
                corner.color.a = 0;
                mesh.SetUIVertex(corner, i);
            }
        }
    }
}
