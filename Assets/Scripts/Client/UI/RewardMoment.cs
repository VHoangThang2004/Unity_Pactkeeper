using System;
using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The one way the game hands out a reward. Big: a chest drops in, opens and the gems fly into the counter. Quick: they fly
/// straight from the pressed button, nothing covers the screen. Nobody has to click, a click only skips ahead.
/// It belongs to the open scene, so leaving the scene ends it.
/// </summary>
public class RewardMoment : MonoBehaviour, IPointerDownHandler
{
    private const string PicturePath = "UI/Reward/";
    private const int SortingOrder = 600; // over every menu window, below the scene change
    private const float HoldSeconds = 1.6f;
    private const int BigReward = 1000;

    private static readonly Color Cream = new Color32(0xF3, 0xE6, 0xCC, 0xFF);
    private static readonly Color Gold = new Color32(0xFF, 0xD0, 0x50, 0xFF);
    private static readonly Color Shade = new Color32(0x08, 0x06, 0x06, 0xF8);

    private static RewardMoment _running;

    private RectTransform _root, _counter, _counterGem;
    private CanvasGroup _show;
    private TextMeshProUGUI _balance;
    private Action _counted;
    private bool _clicked;
    private int _landed;

    // -------------------------------------------------------
    // Starting it
    // -------------------------------------------------------

    /// <param name="balance">The player's gems with this reward already in.</param>
    /// <param name="counted">Runs once when all gems have landed, or as soon as the show is cut short.</param>
    public static void Big(string title, int gems, int balance, bool special = false, Action counted = null)
    {
        if (gems <= 0)
        {
            counted?.Invoke();
            return;
        }
        RewardMoment moment = Create();
        moment._counted = counted;
        moment.StartCoroutine(moment.RunBig(title, gems, balance, special || gems >= BigReward));
    }

    /// <param name="gems">0 when the reward is something else, then only its picture and text jump out.</param>
    /// <param name="balance">The player's gems with this reward already in, negative when not known.</param>
    public static void Quick(RectTransform from, string text, Sprite picture, int gems = 0, int balance = -1)
    {
        RewardMoment moment = Create();
        moment.StartCoroutine(moment.RunQuick(from, text, picture, gems, balance));
    }

    public void OnPointerDown(PointerEventData eventData) => _clicked = true;

    private void OnDestroy() => Counted();

    private void Counted()
    {
        Action counted = _counted;
        _counted = null;
        counted?.Invoke();
    }

    /// <summary>The more gems, the bigger the pile.</summary>
    public static string PileFor(int gems) => gems >= BigReward ? "Gems3" : gems >= 200 ? "Gems2" : "Gems1";

    /// <summary>What the counter shows after some of the flying gems have landed.</summary>
    public static int BalanceAfter(int balance, int gems, int landed, int flying) => balance - gems + (int)((long)gems * landed / flying);

    private static RewardMoment Create()
    {
        if (_running != null) Destroy(_running.gameObject); // the newest one counts
        var go = new GameObject("RewardMoment");
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        _running = go.AddComponent<RewardMoment>();
        _running._root = (RectTransform)go.transform;
        return _running;
    }

    // -------------------------------------------------------
    // The two shows. Positions are from the middle of the screen, on a 1920 x 1080 stage
    // -------------------------------------------------------

    private IEnumerator RunBig(string title, int gems, int balance, bool special)
    {
        RectTransform all = UIBuild.Fill("Show", _root);
        _show = all.gameObject.AddComponent<CanvasGroup>();
        var shade = all.gameObject.AddComponent<Image>(); // also keeps clicks away from the screen behind
        shade.color = Shade;
        BuildCounter(balance - gems);

        Image glow = Picture("Light", all, 0f, 80f, 900f);
        glow.color = Color.clear;
        Label(all, 362f, 54f, Color.white)(title);
        Image chest = Picture(special ? "ChestGold" : "Chest", all, 0f, -270f, 500f);
        chest.rectTransform.pivot = new Vector2(0.5f, 0f);
        Image pile = Picture(PileFor(gems), all, 0f, 110f, gems >= BigReward ? 330f : gems >= 200 ? 290f : 210f);
        pile.rectTransform.localScale = Vector3.zero;
        Action<string> number = Label(all, -345f, 92f, Gold);
        number("");

        Transform box = chest.transform;
        yield return Step(0.43f, true, t =>
        {
            _show.alpha = Mathf.Min(1f, t * 3f);
            float fall = Mathf.Min(1f, t / 0.7f), bounce = Mathf.Max(0f, (t - 0.7f) / 0.3f);
            box.localPosition = new Vector3(0f, -270f + 700f * (1f - fall * fall) + 26f * Mathf.Sin(bounce * Mathf.PI));
            float flat = fall < 1f ? 0f : 0.12f * (1f - bounce);
            box.localScale = new Vector3(1f + flat, 1f - flat, 1f);
        });
        yield return Step(0.45f, true, t => box.localRotation = Quaternion.Euler(0f, 0f, 3f * Mathf.Sin(t * Mathf.PI * 6f) * (1f - t)));
        yield return Step(0.09f, true, t => box.localScale = new Vector3(1f + 0.12f * t, 1f - 0.2f * t, 1f));

        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.RewardClaim);
        SetPicture(chest, "ChestOpen", 500f);
        for (int i = 0; i < 12; i++) StartCoroutine(Burst(all, i));
        yield return Step(0.6f, true, t =>
        {
            float open = Mathf.Min(1f, t * 2.3f);
            box.localScale = Vector3.LerpUnclamped(new Vector3(0.92f, 1.14f, 1f), Vector3.one, Overshoot(open));
            glow.color = new Color(1f, 1f, 1f, Mathf.Min(1f, t * 2.5f) * (1f - 0.25f * t));
            glow.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.03f, 1f - (1f - t) * (1f - t));
            float jump = Mathf.Min(1f, t * 1.7f);
            pile.transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.2f, 1f, Overshoot(jump));
            pile.transform.localPosition = new Vector3(0f, Mathf.LerpUnclamped(-90f, 110f, Overshoot(jump)));
            number(t < 1f ? $"+{Number(Mathf.RoundToInt(gems * t))}" : $"+{Number(gems)} gems");
        });

        _clicked = false;
        for (float waited = 0f; waited < HoldSeconds && !_clicked; waited += Time.unscaledDeltaTime) yield return null;

        pile.enabled = false;
        shade.raycastTarget = false; // the player can go on while the gems still fly
        StartCoroutine(Step(0.4f, false, t => _show.alpha = 1f - t));
        yield return Fly(new Vector2(0f, 110f), 12, 420f, gems, balance);
        yield return Leave();
    }

    private IEnumerator RunQuick(RectTransform from, string text, Sprite picture, int gems, int balance)
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.RewardClaim);
        yield return null; // the new canvas only knows its real size after one frame
        Vector2 start = from != null ? Local(from) : Vector2.zero;
        RectTransform note = UIBuild.Rect("Note", _root, 0f, 0f, 0f, 0f);
        note.anchorMin = note.anchorMax = new Vector2(0.5f, 0.5f);
        _show = note.gameObject.AddComponent<CanvasGroup>();
        _show.blocksRaycasts = false;
        Label(note, 0f, 54f, Gold)(text);
        bool fly = gems > 0 && balance >= 0;
        if (!fly && picture != null)
        {
            Image image = UIBuild.Picture(Middle(UIBuild.Rect("Picture", note, 0f, 0f, 150f, 150f), 0f, 120f), picture, true);
            image.enabled = true;
        }

        StartCoroutine(Step(fly ? 1.1f : 1.9f, false, t =>
        {
            float come = Mathf.Min(1f, t * 5f), go = Mathf.Max(0f, (t - 0.75f) * 4f);
            note.localPosition = start + new Vector2(0f, Mathf.Lerp(130f, 200f, come) + 20f * go);
            note.localScale = Vector3.one * Mathf.LerpUnclamped(0.5f, 1f, Overshoot(come));
            _show.alpha = come * (1f - go);
        }));
        if (!fly)
        {
            yield return new WaitForSecondsRealtime(2f);
            Destroy(gameObject);
            yield break;
        }
        BuildCounter(balance - gems);
        yield return Fly(start, 7, 240f, gems, balance);
        yield return Leave();
    }

    private IEnumerator Leave()
    {
        Counted();
        yield return new WaitForSecondsRealtime(0.7f);
        yield return Step(0.22f, false, t => _counter.anchoredPosition = new Vector2(-40f, Mathf.Lerp(-28f, 100f, t)));
        Destroy(gameObject);
    }

    // -------------------------------------------------------
    // Pieces
    // -------------------------------------------------------

    /// <summary>One movement from 0 to 1. A skipped one goes straight to its end.</summary>
    private IEnumerator Step(float seconds, bool canSkip, Action<float> draw)
    {
        for (float time = 0f; time < seconds && !(canSkip && _clicked); time += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
        {
            draw(time / seconds);
            yield return null;
        }
        draw(1f);
    }

    /// <summary>A small gem that jumps out of the chest and falls down.</summary>
    private IEnumerator Burst(Transform parent, int index)
    {
        Image gem = Picture("Gems1", parent, 0f, -20f, 34f + index % 3 * 14f);
        float side = (index - 5.5f) * 62f + UnityEngine.Random.Range(-20f, 20f), height = UnityEngine.Random.Range(230f, 420f);
        yield return Step(0.78f, true, t =>
        {
            gem.transform.localPosition = new Vector3(side * t, -20f + height * 4f * t * (1f - t) - 260f * t * t);
            gem.transform.localRotation = Quaternion.Euler(0f, 0f, -side * t * 0.5f);
            gem.color = new Color(1f, 1f, 1f, Mathf.Min(1f, (1f - t) * 6f));
        });
        Destroy(gem.gameObject);
    }

    private IEnumerator Fly(Vector2 start, int count, float spread, int gems, int balance)
    {
        _landed = 0;
        for (int i = 0; i < count; i++) StartCoroutine(FlyOne(start, 0.62f + i * 0.045f, spread, count, gems, balance));
        while (_landed < count) yield return null;
    }

    private IEnumerator FlyOne(Vector2 start, float seconds, float spread, int count, int gems, int balance)
    {
        Image gem = Picture("Gems1", _root, start.x, start.y, 60f);
        Vector2 aside = start + new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(-0.2f, 0.5f)) * spread;
        Vector2 end = Local(_counterGem);
        yield return Step(seconds, false, t =>
        {
            float outward = Mathf.Min(1f, t / 0.35f), home = Mathf.Max(0f, (t - 0.35f) / 0.65f);
            Vector2 at = Vector2.Lerp(start, aside, 1f - (1f - outward) * (1f - outward));
            gem.transform.localPosition = Vector2.Lerp(at, end, home * home);
            gem.transform.localScale = Vector3.one * (home > 0f ? Mathf.Lerp(1f, 0.7f, home) : Mathf.Lerp(0.3f, 1f, outward));
        });
        Destroy(gem.gameObject);
        _balance.text = Number(BalanceAfter(balance, gems, ++_landed, count));
        yield return Step(0.11f, false, t => _counter.localScale = Vector3.one * Mathf.Lerp(1.1f, 1f, t));
    }

    private void BuildCounter(int balance)
    {
        _counter = UIBuild.Rect("Counter", _root, 0f, 0f, 300f, 68f);
        _counter.anchorMin = _counter.anchorMax = _counter.pivot = Vector2.one;
        _counter.anchoredPosition = new Vector2(-40f, -28f);
        Image frame = UIBuild.Picture(_counter, PactkeeperUISpriteKit.OrnatePanelDarkOak);
        frame.type = Image.Type.Sliced;
        frame.pixelsPerUnitMultiplier = 3f;
        _counterGem = UIBuild.Rect("Gem", _counter, 12f, 8f, 52f, 52f);
        UIBuild.Picture(_counterGem, Resources.Load<Sprite>(PicturePath + "Gems1"), true);
        _balance = UIBuild.Text("Balance", _counter, 70f, 12f, 206f, 44f, Number(balance), 32f, Cream, TextAlignmentOptions.MidlineRight);
        StartCoroutine(Step(0.22f, false, t => _counter.anchoredPosition = new Vector2(-40f, Mathf.Lerp(100f, -28f, t))));
    }

    private Image Picture(string picture, Transform parent, float x, float y, float width)
    {
        Image image = UIBuild.Picture(Middle(UIBuild.Rect(picture, parent, 0f, 0f, 0f, 0f), x, y), null);
        SetPicture(image, picture, width);
        return image;
    }

    private static void SetPicture(Image image, string picture, float width)
    {
        image.sprite = Resources.Load<Sprite>(PicturePath + picture);
        image.enabled = image.sprite != null;
        if (image.sprite != null) image.rectTransform.sizeDelta = new Vector2(width, width * image.sprite.rect.height / image.sprite.rect.width);
    }

    /// <summary>A line of text with a dark copy below it. The result changes both.</summary>
    private static Action<string> Label(Transform parent, float y, float size, Color color)
    {
        TextMeshProUGUI back = Line(y - 4f, Color.black), front = Line(y, color);
        return content => back.text = front.text = content;

        TextMeshProUGUI Line(float at, Color tone)
        {
            TextMeshProUGUI text = UIBuild.Text("Text", parent, 0f, 0f, 1400f, size * 1.3f, "", size, tone, TextAlignmentOptions.Center);
            Middle(text.rectTransform, 0f, at);
            return text;
        }
    }

    private static RectTransform Middle(RectTransform rect, float x, float y)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    /// <summary>The middle of something on any canvas, as a position on this one.</summary>
    private Vector2 Local(RectTransform other)
    {
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(CameraOf(other), other.TransformPoint(other.rect.center));
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screen, CameraOf(_root), out Vector2 local);
        return local;
    }

    private static Camera CameraOf(Component part)
    {
        Canvas canvas = part.GetComponentInParent<Canvas>()?.rootCanvas;
        return canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
    }

    private static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>0 to 1, going a little too far before it settles.</summary>
    private static float Overshoot(float t) => 1f + 2.7f * Mathf.Pow(t - 1f, 3f) + 1.7f * Mathf.Pow(t - 1f, 2f);
}
