using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The small square at the left end of a unit's bars (UnitCanvas prefab), also copied onto the ready queue portraits.
///   dark, white number  counting down: steps left
///   gold, alarm icon    ready to act, nothing owed yet
///   gold, dark number   ready to act, already owes this many steps
///   dark, gold number   main action used, owes this many steps once the instant ends
/// Gold therefore always means "can act now". The rim shows the team.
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

    private (int value, bool ready)? shown; // null = nothing shown yet, so the first value never flashes
    private Color plateColor;
    private float flashUntil;

    public void SetTeam(bool mine) => rim.color = mine ? allyRim : enemyRim;

    public void Show(int step, int debt, bool canAct)
    {
        bool counting = step > 0;
        bool ready = !counting && canAct;
        int value = counting ? step : debt;

        if (shown.HasValue && shown.Value != (value, ready)) flashUntil = Time.time + flashTime;
        shown = (value, ready);

        plateColor = ready ? gold : dark;
        alarmIcon.enabled = value <= 0;
        alarmIcon.color = ready ? dark : gold;
        number.Show(value > 0 ? value.ToString() : "", counting ? Color.white : ready ? dark : gold);
        Update();
    }

    void Update() => plate.color = Time.time < flashUntil ? Color.white : plateColor;
}
