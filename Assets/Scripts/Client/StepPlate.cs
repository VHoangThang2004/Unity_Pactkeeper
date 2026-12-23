using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The small square at the left end of a unit's bars (UnitCanvas prefab), also copied onto the ready queue portraits.
///   dark, white number  counting down: steps left (plus any it already owes, e.g. the Physician after Triage)
///   gold, alarm icon    ready to act, nothing owed yet
///   gold, dark number   ready to act, already owes this many steps
///   dark, gold number   main action used, owes this many steps once the instant ends
/// Gold therefore always means "can act now". The rim shows the team, and breathes white on whoever is up next.
/// </summary>
public class StepPlate : MonoBehaviour
{
    public const int InfiniteStepThreshold = 100;

    [SerializeField] private Image rim;
    [SerializeField] private Image plate;
    [SerializeField] private Image alarmIcon;
    [SerializeField] private Sprite infinityIcon;
    [SerializeField] private PixelNumber number;

    [SerializeField] private Color dark = new Color32(0x14, 0x10, 0x18, 255);
    [SerializeField] private Color gold = new Color32(0xFF, 0xD0, 0x50, 255);
    [SerializeField] private Color allyRim = new Color32(0x4F, 0xB8, 0xFF, 255);
    [SerializeField] private Color enemyRim = new Color32(0xFF, 0x50, 0x5C, 255);
    [Tooltip("White blink when the number or state changes")]
    [SerializeField] private float flashTime = 0.12f;

    [Header("Up next")]
    [Tooltip("Seconds per breath")]
    [SerializeField] private float pulseTime = 1.1f;
    [Tooltip("How much thicker the rim gets, in art pixels")]
    [SerializeField] private float pulseGrow = 1.3f;

    private (int value, bool ready)? shown; // null = nothing shown yet, so the first value never flashes
    private Color plateColor;
    private float flashUntil;
    private Color teamRim;
    private bool nextUp;
    private Sprite _defaultAlarmSprite;
    private Vector2 _defaultAlarmSize;
    private bool _capturedAlarmDefaults;
    private static Sprite _proceduralInfinitySprite;

    public bool IsShowingInfinity { get; private set; }

    void Awake()
    {
        CaptureAlarmDefaults();
    }

    private void CaptureAlarmDefaults()
    {
        if (_capturedAlarmDefaults || alarmIcon == null) return;
        _defaultAlarmSprite = alarmIcon.sprite;
        _defaultAlarmSize = alarmIcon.rectTransform != null ? alarmIcon.rectTransform.sizeDelta : new Vector2(8f, 8f);
        _capturedAlarmDefaults = true;
    }

    private static Sprite _resourceInfinitySprite;

    private Sprite GetInfinitySprite()
    {
        if (infinityIcon != null) return infinityIcon;
        if (_resourceInfinitySprite == null)
            _resourceInfinitySprite = Resources.Load<Sprite>("UI/step_infinity");
        if (_resourceInfinitySprite != null) return _resourceInfinitySprite;
        if (_proceduralInfinitySprite != null) return _proceduralInfinitySprite;

        // Crisp 10x8 pixel-art infinity fallback (matches step_infinity.png & step_digits.png)
        string[] grid =
        {
            "..........",
            ".##....##.",
            "#..#..#..#",
            "#...##...#",
            "#...##...#",
            "#..#..#..#",
            ".##....##.",
            ".........."
        };
        const int w = 10, h = 8;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "StepPlateInfinityFallback",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[(h - 1 - y) * w + x] = grid[y][x] == '#' ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
        tex.SetPixels32(px);
        tex.Apply(false, true);
        _proceduralInfinitySprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 23f);
        return _proceduralInfinitySprite;
    }

    public void SetTeam(bool mine) => teamRim = mine ? allyRim : enemyRim;

    /// <summary>The next number belongs to another unit: no blink for the difference.</summary>
    public void Forget() => shown = null;

    /// <summary>This unit is the one time will stop for next.</summary>
    public void SetNextUp(bool on) => nextUp = on;

    /// <param name="preview">Shown instead of the real number while a cost preview blinks; 0 = would be ready.</param>
    public void Show(int step, int debt, bool canAct, int? preview = null)
    {
        CaptureAlarmDefaults();

        if (step > InfiniteStepThreshold)
        {
            IsShowingInfinity = true;
            shown = (int.MaxValue, false);
            plateColor = dark;
            if (alarmIcon != null)
            {
                alarmIcon.sprite = GetInfinitySprite();
                if (alarmIcon.rectTransform != null)
                    alarmIcon.rectTransform.sizeDelta = new Vector2(10f, 8f);
                alarmIcon.enabled = true;
                alarmIcon.color = Color.white;
            }
            if (number != null)
                number.Show("", Color.white);
            Update();
            return;
        }

        IsShowingInfinity = false;
        if (alarmIcon != null && _capturedAlarmDefaults)
        {
            if (alarmIcon.sprite != _defaultAlarmSprite)
                alarmIcon.sprite = _defaultAlarmSprite;
            if (alarmIcon.rectTransform != null && alarmIcon.rectTransform.sizeDelta != _defaultAlarmSize)
                alarmIcon.rectTransform.sizeDelta = _defaultAlarmSize;
        }

        bool counting = step > 0;
        bool ready = !counting && canAct;
        int value = step + debt;

        if (shown.HasValue && shown.Value != (value, ready)) flashUntil = Time.time + flashTime;
        shown = (value, ready);

        if (preview.HasValue)
        {
            value = preview.Value;
            if (value == 0) (counting, ready) = (false, true);
        }

        plateColor = ready ? gold : dark;
        if (alarmIcon != null)
        {
            alarmIcon.enabled = value <= 0;
            alarmIcon.color = ready ? dark : gold;
        }
        if (number != null)
            number.Show(value > 0 ? value.ToString() : "", counting ? Color.white : ready ? dark : gold);
        Update();
    }

    void Update()
    {
        plate.color = Time.time < flashUntil ? Color.white : plateColor;

        // One shared clock, so units that are tied breathe together
        float pulse = nextUp ? 0.5f - 0.5f * Mathf.Cos(Time.time / pulseTime * 2f * Mathf.PI) : 0f;
        rim.color = Color.Lerp(teamRim, Color.white, pulse);
        rim.rectTransform.sizeDelta = ((RectTransform)transform).sizeDelta + Vector2.one * (2f * pulseGrow * pulse);
    }
}
