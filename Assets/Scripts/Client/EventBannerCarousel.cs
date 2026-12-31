using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The sign that hangs from the name plate on the main menu: one picture per running event, changing by itself.
/// It stops while the mouse is on it. A click opens the event that is shown (see MainMenuManager.OpenShownEvent).
/// </summary>
public class EventBannerCarousel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public const string RookBanner = "rook";
    private const int RookId = 7;
    private const float Width = 700f, Height = 200f, Border = 17f;
    private const float ShowSeconds = 5f, SlideSeconds = 0.45f;
    private const string PicturePath = "UI/EventBanners/";

    [Tooltip("The double first top-up event stays hidden until this is on.")]
    [SerializeField] private bool showTopUpEvent;

    private static readonly Color Gold = new Color32(0xFF, 0xD0, 0x50, 0xFF);
    private static readonly Color Red = new Color32(0xC2, 0x1D, 0x16, 0xFF);
    private static readonly Color Dark = new Color32(0x1B, 0x0F, 0x0A, 0xFF);
    private static readonly Color Pale = new Color32(0xF3, 0xE6, 0xCC, 0x66);

    public struct Slide
    {
        public string key, picture, title, text;
        public bool rewardReady;
    }

    /// <summary>The event on show, empty while loading or when nothing runs.</summary>
    public string ShownKey => _slides.Count > 0 ? _slides[Wrap(_target, _slides.Count)].key : string.Empty;

    /// <summary>The gacha banner behind the character picture.</summary>
    public string GachaBannerId { get; private set; }

    private List<Slide> _slides = new();
    private readonly List<RectTransform> _pictures = new();
    private readonly List<Image> _marks = new();
    private RectTransform _window;
    private GameObject _arrows;
    private Image _frame;
    private int _target;
    private float _from, _at, _slideTime = 1f, _shownFor;
    private bool _hovered;

    private void Awake()
    {
        _frame = GetComponent<Image>();
        UseFrame();
        _window = UIBuild.Rect("Window", transform, Border, Border, Width, Height);
        var back = _window.gameObject.AddComponent<Image>();
        back.color = Dark;
        back.raycastTarget = false;
        _window.gameObject.AddComponent<Mask>(); // not RectMask2D: the sign swings, and that one can't cut at an angle

        foreach (float x in new[] { 51.5f, 407.5f }) // where ProfileChainHoverAnimator hooks its chains in
        {
            RectTransform ring = UIBuild.Rect("Ring", transform, 0f, 0f, 46f, 46f);
            ring.anchorMin = ring.anchorMax = new Vector2(x / 457f, 1f - 21.5f / 192f);
            ring.pivot = new Vector2(0.5f, 0.5f);
            ring.anchoredPosition = Vector2.zero;
            UIBuild.Picture(ring, Resources.Load<Sprite>(PicturePath + "Ring"));
        }
        ComponentLoadingView.Show(_window, "Loading", true, false);
    }

    private void OnDisable() => _hovered = false;
    public void OnPointerEnter(PointerEventData eventData) => SetHovered(true);
    public void OnPointerExit(PointerEventData eventData) => SetHovered(false);

    private void SetHovered(bool on)
    {
        _hovered = on;
        if (_arrows != null) _arrows.SetActive(on);
    }

    private void UseFrame()
    {
        if (_frame == null || _frame.sprite == PactkeeperUISpriteKit.OrnatePanelDarkOak) return;
        _frame.sprite = PactkeeperUISpriteKit.OrnatePanelDarkOak;
        _frame.type = Image.Type.Sliced;
    }

    private void Update()
    {
        UseFrame(); // the chain animation puts its own parchment here when the menu opens
        if (_slides.Count < 2) return;

        if (_slideTime < 1f)
        {
            _slideTime = Mathf.Min(1f, _slideTime + Time.unscaledDeltaTime / SlideSeconds);
            _at = Mathf.Lerp(_from, _target, 1f - Mathf.Pow(1f - _slideTime, 3f));
            Place();
        }
        else if (!_hovered && (_shownFor += Time.unscaledDeltaTime) >= ShowSeconds) Go(_target + 1);
    }

    // -------------------------------------------------------
    // What to show
    // -------------------------------------------------------

    /// <summary>The answers of /api/events and, when known, /api/gachabanner/active.</summary>
    public void Apply(string eventsJson, GachaBannerDto[] banners = null)
    {
        if (banners != null) GachaBannerId = CharacterBanner(banners)?.id;
        Show(SlidesFor(eventsJson, !string.IsNullOrEmpty(GachaBannerId), showTopUpEvent));
    }

    public static GachaBannerDto CharacterBanner(GachaBannerDto[] banners) => banners?.FirstOrDefault(b => b?.items != null
        && b.items.Any(i => i != null && i.isFeatured && i.reward != null && i.reward.type == "Unit" && i.reward.definitionId == RookId));

    /// <summary>Only what this player can still do. Never empty, so the sign always has a picture.</summary>
    public static List<Slide> SlidesFor(string eventsJson, bool rookBanner, bool topUp)
    {
        var slides = new List<Slide>();
        EventDto[] events = string.IsNullOrEmpty(eventsJson) ? null : JsonUtility.FromJson<OverviewDto>(eventsJson)?.events;

        if (Running(EventSceneManager.KeyLogin7Days) is { } login)
        {
            int gems = login.loginDays?.Sum(d => d.rewardGems) ?? 0;
            Add(login.eventKey, "login", "7-Day Login", gems > 0 ? $"Up to {Number(gems)} free gems" : "Free gems every day", Ready(login.loginDays));
        }
        if (Running(EventSceneManager.KeyAscensionRewards) is { } ascension)
            Add(ascension.eventKey, "ascension", "Ascension Rewards", "Level up, collect gems", Ready(ascension.ascensionItems));
        if (Running(EventSceneManager.KeyVisitWebsite) is { } visit)
            Add(visit.eventKey, "website", "Visit our website", visit.visitRewardGems > 0 ? $"{Number(visit.visitRewardGems)} free gems" : "Free gems", false);
        if (rookBanner) Add(RookBanner, "rook", "Rook, the Slayer", "Higher chance now", false);
        if (topUp && Running(EventSceneManager.KeyX2FirstTopUp) is { } doubled)
            Add(doubled.eventKey, "topup", "Double first top-up", "Twice the gems", false);

        if (slides.Count == 0)
            Add(string.Empty, "login", events != null ? "All events finished" : "Events", events != null ? "New ones will come" : "See what is running", false);
        return slides;

        EventDto Running(string key) => events?.FirstOrDefault(e => e != null && e.eventKey == key && e.isEnabled && !e.isTimeExpired && !e.isCompleted);
        void Add(string key, string picture, string title, string text, bool ready) =>
            slides.Add(new Slide { key = key, picture = picture, title = title, text = text, rewardReady = ready });
    }

    private static bool Ready(SlotDto[] rewards) => rewards != null && rewards.Any(r => r != null && r.isUnlocked && !r.isClaimed);
    private static string Number(int value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Which picture belongs to a position that keeps counting up or down.</summary>
    public static int Wrap(int position, int count) => (position % count + count) % count;

    // -------------------------------------------------------
    // Building and moving
    // -------------------------------------------------------

    private void Show(List<Slide> slides)
    {
        if (slides.SequenceEqual(_slides)) return;
        string before = ShownKey;
        ComponentLoadingView.HideImmediate(_window);
        foreach (RectTransform old in _pictures) Destroy(old.gameObject);
        _pictures.Clear();
        _marks.Clear();
        if (_arrows != null) Destroy(_arrows);
        if (_window.Find("Marks") is { } oldMarks) Destroy(oldMarks.gameObject);
        _arrows = null;

        _slides = slides;
        foreach (Slide slide in slides) _pictures.Add(Build(slide));
        if (slides.Count > 1) BuildControls();

        _target = Mathf.Max(0, slides.FindIndex(s => s.key == before));
        _at = _target;
        _slideTime = 1f;
        _shownFor = 0f;
        Place();
    }

    private RectTransform Build(Slide slide)
    {
        RectTransform rect = UIBuild.Rect(slide.picture, _window, 0f, 0f, Width, Height);
        UIBuild.Picture(rect, Resources.Load<Sprite>(PicturePath + slide.picture));
        Text(66f, 44f, slide.title, 35f, Color.white);
        Text(109f, 32f, slide.text, 23f, Gold);
        if (slide.rewardReady)
        {
            Transform label = UIBuild.Box("Ready", rect, 510f, 146f, 164f, 34f, Red, Dark).transform;
            UIBuild.Text("Text", label, 6f, 2f, 152f, 30f, "Reward ready", 20f, Color.white, TextAlignmentOptions.Center);
        }
        return rect;

        void Text(float y, float height, string content, float size, Color color)
        {
            // A dark copy below it, so it can be read on a bright picture too
            UIBuild.Text("Shade", rect, 200f, y + 3f, 474f, height, content, size, Color.black, TextAlignmentOptions.MidlineRight);
            UIBuild.Text("Text", rect, 200f, y, 474f, height, content, size, color, TextAlignmentOptions.MidlineRight);
        }
    }

    private void BuildControls()
    {
        RectTransform arrows = UIBuild.Fill("Arrows", _window);
        _arrows = arrows.gameObject;
        const float step = 26f;
        float side = step * _slides.Count / 2f + 8f; // beside the marks, away from the titles
        Arrow("Previous", Width / 2f - side - 44f, "UI_Arrow_Left", -1);
        Arrow("Next", Width / 2f + side, "UI_Arrow_Right", 1);
        _arrows.SetActive(_hovered);

        RectTransform marks = UIBuild.Rect("Marks", _window, (Width - step * _slides.Count) / 2f, 164f, step * _slides.Count, 36f);
        for (int i = 0; i < _slides.Count; i++)
        {
            int index = i;
            var press = UIBuild.Rect("Mark", marks, i * step, 0f, step, 36f).gameObject.AddComponent<Image>(); // bigger than the mark, easier to hit
            press.color = Color.clear;
            UIBuild.Button(press, () => Go(_target + index - Wrap(_target, _slides.Count)));
            _marks.Add(UIBuild.Box("Box", press.transform, 5f, 12f, 16f, 14f, Pale, Dark).transform.GetChild(0).GetComponent<Image>());
        }

        void Arrow(string label, float x, string sprite, int by) => UIBuild.Button(
            UIBuild.Picture(UIBuild.Rect(label, arrows, x, 149f, 44f, 44f), Resources.Load<Sprite>("UI/PixelComponents/" + sprite)), () => Go(_target + by));
    }

    private void Go(int position)
    {
        _shownFor = 0f;
        if (position == _target) return;
        _from = _at;
        _target = position;
        _slideTime = 0f;
        Place();
    }

    private void Place()
    {
        int count = _pictures.Count;
        for (int i = 0; i < count; i++)
        {
            // Every picture takes the shorter way round, so the first follows the last without running back
            float away = count == 1 ? 0f : Mathf.Repeat(i - _at + count / 2f, count) - count / 2f;
            _pictures[i].gameObject.SetActive(Mathf.Abs(away) < 1f);
            _pictures[i].anchoredPosition = new Vector2(Mathf.Round(away * Width), 0f);
        }
        int shown = Wrap(_target, count);
        for (int i = 0; i < _marks.Count; i++) _marks[i].color = i == shown ? Gold : Pale;
    }

    [Serializable]
    private class SlotDto
    {
        public int rewardGems;
        public bool isUnlocked, isClaimed;
    }

    [Serializable]
    private class EventDto
    {
        public string eventKey;
        public bool isEnabled, isTimeExpired, isCompleted;
        public SlotDto[] loginDays, ascensionItems;
        public int visitRewardGems;
    }

    [Serializable]
    private class OverviewDto { public EventDto[] events; }
}
