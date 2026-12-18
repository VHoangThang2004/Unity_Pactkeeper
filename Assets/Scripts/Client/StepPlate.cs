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
    [SerializeField] private Image rim;
    [SerializeField] private Image plate;
    [SerializeField] private Image alarmIcon;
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

    public void SetTeam(bool mine) => teamRim = mine ? allyRim : enemyRim;

    /// <summary>The next number belongs to another unit: no blink for the difference.</summary>
    public void Forget() => shown = null;

    /// <summary>This unit is the one time will stop for next.</summary>
    public void SetNextUp(bool on) => nextUp = on;

    /// <param name="preview">Shown instead of the real number while a cost preview blinks; 0 = would be ready.</param>
    public void Show(int step, int debt, bool canAct, int? preview = null)
    {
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
        alarmIcon.enabled = value <= 0;
        alarmIcon.color = ready ? dark : gold;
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
