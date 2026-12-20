using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The clock between the two ready bars: the instant inside, a green slice of the face for how much of the match is gone
/// (its edge is the hand), and a pointer at the team that decides. After every decision the pointer goes up to the top
/// and waits while it plays out; then the deciding team's eye twitches and the pointer comes down to it, even when the
/// same team goes on. It goes in while time flows. Painted pixel by pixel into one tiny texture, like SkillPointBar.
/// Placed by SRPG/Setup Turn Clock. Outside Play mode it shows a sample (22 of 150, enemy decides), never saved.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(RawImage))]
public class TurnClock : MonoBehaviour
{
    const int Size = 46;                          // art pixels; the pointer needs the room around the rim
    const float C = Size / 2f, Face = 12.5f, RingIn = 13.2f, RingOut = 15.6f, Rim = 16.6f;
    const float PointerTime = 0.3f, TurnSpeed = 300f; // seconds to come out; degrees per second round the rim
    const float TwitchLead = 0.35f;               // the eye twitches this long before the pointer comes down
    const float Me = -90f, Top = 0f, Enemy = 90f; // pointer angles in degrees, clockwise from the top: always passes the top
    public const float LiftScale = 5f / 3f;       // size in the middle of the screen while time flows
    const int LiftOrder = 1;                      // over the pause overlay (same canvas, order 0) while lifted
    const float SweepWidth = 75f;                 // degrees of light behind the sweep

    [SerializeField] private InstantStatus myEye, enemyEye;

    static readonly Color32 Cream = new(0xEF, 0xE0, 0xB8, 255), CreamShade = new(0xD8, 0xC4, 0x96, 255);
    static readonly Color32 Slice = new(0x86, 0xCF, 0x62, 255), SliceShade = new(0x5F, 0xAE, 0x48, 255), Hand = new(0x2F, 0x5A, 0x24, 255);
    static readonly Color32 Gold = new(0xC8, 0x90, 0x2C, 255), GoldLight = new(0xF0, 0xC4, 0x5C, 255), Tick = new(0x8A, 0x6A, 0x3A, 255);
    static readonly Color32 Line = new(0x3A, 0x24, 0x12, 255), Outline = new(0x2A, 0x1A, 0x10, 255);
    static readonly Color32 Ally = new(0x4F, 0xB8, 0xFF, 255), Foe = new(0xFF, 0x50, 0x5C, 255); // UnitBar's team colours
    static readonly Color32 Waiting = new(0xFF, 0xF8, 0xDC, 255); // at the top: nobody's yet; also the sweep's light

    Texture2D texture;
    readonly Color32[] pixels = new Color32[Size * Size];
    int instant, max = 1;
    float? decider;                               // where the pointer belongs; null = nobody decides (time flows)
    bool busy, parked;                            // busy = a decision is still playing out; parked = held at the top for it
    float angle = Enemy, outness, lead;
    float sweep = -1f;                            // instants run so far while time flows (the light goes round once each); < 0 = off
    (int, int, float, float, float) painted = (-1, 0, 0f, 0f, 0f);
    Vector3 home;
    bool homeKnown;
    Canvas lift;

    /// <param name="myTurn">Who decides now; null while time flows.</param>
    /// <param name="busy">A decision is still playing out: a parked pointer stays at the top.</param>
    public void Show(int instant, int max, bool? myTurn, bool busy)
    {
        this.instant = instant;
        this.max = Mathf.Max(1, max);
        this.busy = busy;
        float? next = myTurn == null ? null : myTurn.Value ? Me : Enemy;
        // A snapshot names the next decider before its log says a decision was made (Park): don't follow it yet,
        // or the pointer goes to the next team, then up, and comes back to it a second time
        if (busy && next != null && decider != null && next != decider) return;
        decider = next;
    }

    /// <summary>A decision was confirmed: up to the top until it has played out.</summary>
    public void Park() => parked = true;

    /// <summary>While time flows (EyesCanvasUI): the number changes on the tick, not at the next Show.</summary>
    public void SetInstant(int instant) => this.instant = instant;

    /// <param name="instantsRun">Instants run so far, with fractions; below 0 = no light.</param>
    public void SetSweep(float instantsRun) => sweep = instantsRun;

    /// <summary>0 = in its place in the top bar, 1 = over the pause overlay, `offset` (canvas units) from the middle of the
    /// screen and `scale` times its size.</summary>
    public void Lift(float t, Vector2 offset = default, float scale = LiftScale)
    {
        var rt = (RectTransform)transform;
        if (!homeKnown) { home = rt.localPosition; homeKnown = true; }
        if (lift == null && !TryGetComponent(out lift)) lift = gameObject.AddComponent<Canvas>();
        bool up = t > 0f;
        lift.overrideSorting = up; // only while lifted: at home it must not cover menus or tutorial dims
        lift.sortingOrder = up ? LiftOrder : 0;
        Vector3 middle = rt.parent.InverseTransformPoint(lift.rootCanvas.transform.position);
        rt.localPosition = Vector3.Lerp(home, new Vector3(middle.x + offset.x, middle.y + offset.y, home.z), t);
        rt.localScale = Vector3.one * Mathf.Lerp(1f, scale, t);
    }

    void OnEnable()
    {
        if (Application.isPlaying) return;
        (instant, max, angle, outness) = (22, 150, Enemy, 1f);
        Paint();
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        if (parked && !busy && angle == Top && outness >= 1f)
        {
            parked = false;
            InstantStatus eye = decider == Me ? myEye : decider == Enemy ? enemyEye : null;
            if (eye != null) { eye.StartCoroutine(eye.Twitch()); lead = TwitchLead; }
        }

        float? want = parked ? Top : decider;
        float step = Time.deltaTime / PointerTime;
        if (want is not float target) outness = Mathf.MoveTowards(outness, 0f, step);
        else if (outness <= 0f) { angle = target; outness = Mathf.MoveTowards(0f, 1f, step); } // comes out where it belongs
        else if (angle != target)
        {
            if (lead > 0f) lead -= Time.deltaTime;
            else angle = Mathf.MoveTowards(angle, target, TurnSpeed * Time.deltaTime);
        }
        else outness = Mathf.MoveTowards(outness, 1f, step);

        if (painted != (instant, max, angle, outness, sweep)) Paint();
    }

    void Paint()
    {
        painted = (instant, max, angle, outness, sweep);
        float share = Mathf.Clamp01((float)instant / max) * 360f;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = x + 0.5f - C, dy = y + 0.5f - C, r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Repeat(Mathf.Atan2(dx, -dy) * Mathf.Rad2Deg, 360f);
                bool shade = dx + dy > 7f, light = dx + dy < -4f;
                Color32 c = r < Face ? (a < share ? (shade ? SliceShade : Slice) : (shade ? CreamShade : Cream))
                          : r < RingIn ? Line : r < RingOut ? (light ? GoldLight : Gold) : r < Rim ? Outline : default;
                if (sweep >= 0f && r < Face) // light trails behind the sweep, so the eye sees time run
                {
                    float behind = Mathf.Repeat(sweep * 360f - a, 360f);
                    if (behind < SweepWidth) c = Color32.Lerp(c, Waiting, 0.6f * (1f - behind / SweepWidth));
                }
                pixels[(Size - 1 - y) * Size + x] = c;
            }

        for (int t = 0; t < 4; t++) Ray(t * 90f, 10.5f, 12.3f, Tick);
        Ray(share, 0f, 12f, Hand);
        Number();
        if (outness > 0f) Pointer(Ease(outness));

        if (texture == null)
        {
            texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            GetComponent<RawImage>().texture = texture;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false);
    }

    void Number()
    {
        string s = instant.ToString();
        int x = Mathf.RoundToInt(C - (s.Length * 8 - 2) / 2f), y = (int)C - 5; // 3x5 digits at 2x, 2 apart
        foreach (char ch in s)
        {
            string glyph = SkillPointBar.Digits[ch - '0'];
            for (int i = 0; i < glyph.Length; i++)
                if (glyph[i] == '#')
                    for (int u = 0; u < 4; u++) Set(x + i % 3 * 2 + u % 2, y + i / 3 * 2 + u / 2, Outline);
            x += 8;
        }
    }

    // A bracket hugging the rim and an arrow head, in the colour of the team it points at
    void Pointer(float e)
    {
        Color32 color = angle > 20f ? Foe : angle < -20f ? Ally : Waiting; // right = enemy, left = me
        float span = 43f * e;
        for (float a = -span; a <= span; a += 1f) { Ray(angle + a, 17.3f, 17.3f, color); Ray(angle + a, 18.1f, 18.1f, color); }
        float th = angle * Mathf.Deg2Rad, len = 5f * e;
        Vector2 out_ = new(Mathf.Sin(th), -Mathf.Cos(th)), side = new(Mathf.Cos(th), Mathf.Sin(th));
        for (float q = 0f; q <= len; q += 0.35f)
        {
            float w = 3f * (1f - q / (len + 0.01f));
            for (float k = -w; k <= w; k += 0.35f)
            {
                Vector2 p = new Vector2(C, C) + out_ * (17f + q) + side * k;
                Set(p.x, p.y, color);
            }
        }
    }

    // A line out from the centre, from radius `from` to `to`
    void Ray(float degrees, float from, float to, Color32 color)
    {
        float a = degrees * Mathf.Deg2Rad;
        for (float q = from; q <= to + 0.01f; q += 0.4f) Set(C + Mathf.Sin(a) * q, C - Mathf.Cos(a) * q, color);
    }

    // y goes down
    void Set(float x, float y, Color32 color)
    {
        int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
        if (i >= 0 && j >= 0 && i < Size && j < Size) pixels[(Size - 1 - j) * Size + i] = color;
    }

    static float Ease(float t) => 1f - (1f - t) * (1f - t);

    void OnDisable()
    {
        if (texture == null) return;
        if (Application.isPlaying) Destroy(texture); else DestroyImmediate(texture);
        texture = null;
        painted = (-1, 0, 0f, 0f, 0f); // paints again when enabled
    }
}
