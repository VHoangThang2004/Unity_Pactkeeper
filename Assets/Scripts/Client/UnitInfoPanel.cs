using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The selected unit at the left of the command bar, own or enemy: the unit itself, live from the board, its step plate,
/// name, HP and skill points (the same bars as on the unit, so previews and effects play here too) and its steps in words.
/// </summary>
public class UnitInfoPanel : MonoBehaviour
{
    private const float Pixel = 6f, Width = 655f; // UI units per art pixel of the portrait; the width everything was laid out for

    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;
    [SerializeField] private RectTransform content;
    [SerializeField] private Image portrait; // its pivot stands on the ground
    [SerializeField] private Image portraitRim;
    [SerializeField] private StepPlate stepPlate;
    [SerializeField] private UnitBar hpBar;
    [SerializeField] private SkillPointBar spBar;
    [SerializeField] private TextMeshProUGUI nameText, hpText, spText, stepsText, actionText;
    [SerializeField] private Color allyColor = new Color32(0x4F, 0xB8, 0xFF, 255);
    [SerializeField] private Color enemyColor = new Color32(0xFF, 0x50, 0x5C, 255);

    private int shownId = -1;
    private (int hp, int maxHp, int sp, int maxSp)? shownPoints;
    private (int step, int debt, bool canAct, int cost)? shownSteps;

    private void Update() => Refresh();

    /// <summary>Call when the panel opens, so it never shows the last unit for a frame.</summary>
    public void Refresh()
    {
        UnitData data = session.GetUnitDataById(session.selectedUnitId);
        ClientUnit unit = scene.GetSceneUnitById(session.selectedUnitId);
        if (data == null || unit == null) return; // killed: keeps its last state until the panel closes

        if (shownId != data.Id)
        {
            shownId = data.Id;
            shownPoints = null;
            shownSteps = null;
            bool mine = session.IsMyUnit(data.Id);
            nameText.text = scene.unitPrefabRegistry.GetName(data.UId);
            portraitRim.color = mine ? allyColor : enemyColor;
            stepPlate.SetTeam(mine);
            stepPlate.Forget();
            spBar.Forget();
        }

        // Narrow screens leave less room
        float room = ((RectTransform)transform).rect.width / Width;
        content.localScale = room < 0.99f ? new Vector3(room, room, 1f) : Vector3.one;

        ShowPortrait(unit);
        unit.ShowOn(stepPlate, spBar);

        var points = (data.CurrentHP, data.MaxHP, data.CurrentSkillPoint, data.MaxSkillPoint);
        if (shownPoints != points && session.InstantsLeftToFlow == 0) // refills show once the clock has landed, as on the unit
        {
            shownPoints = points;
            hpBar.Init(data.MaxHP, session.IsMyUnit(data.Id) ? BarType.AllyHP : BarType.EnemyHP); // starts over: the hit effects belong to the board
            hpBar.UpdateValue(data.CurrentHP, data.MaxHP);
            hpText.text = $"{data.CurrentHP} {Small(data.MaxHP)}";
            spText.text = $"{data.CurrentSkillPoint} {Small(data.MaxSkillPoint)}";
        }

        var steps = (unit.Steps.step, unit.Steps.debt, unit.Steps.canAct, data.CurrentStepBase);
        if (shownSteps == steps) return;
        shownSteps = steps;
        stepsText.text = StepsInWords(unit.Steps.step, unit.Steps.debt, unit.Steps.canAct);
        actionText.text = data.CurrentStepBase > StepPlate.InfiniteStepThreshold
            ? "Training Target (Never acts)"
            : $"Full action <color=#FFE9B0>+{data.CurrentStepBase}</color>";
    }

    private static string Small(int max) => $"<size=24><alpha=#BF>/ {max}";

    private static string StepsInWords(int step, int debt, bool canAct)
    {
        if (step > StepPlate.InfiniteStepThreshold) return "Immobile (<color=#FFE9B0>∞</color> steps)";
        if (step > 0) return $"{Steps(step + debt)} left";
        if (canAct) return debt > 0 ? $"<color=#FFD050>Ready</color>, owes {Steps(debt)}" : "<color=#FFD050>Ready to act</color>";
        return debt > 0 ? $"Acted, owes {Steps(debt)}" : "Acted";

        static string Steps(int n) => $"<color=#FFE9B0>{n}</color> step{(n == 1 ? "" : "s")}";
    }

    // Whatever the unit is doing on the board, facing the way its team does. Its body is placed so that its feet stand at the same spot
    // for every unit (SRPG/Normalize Unit Prefabs), and the same numbers put them on the portrait's ground.
    private void ShowPortrait(ClientUnit unit)
    {
        if (unit.UnitAnimator == null || !unit.UnitAnimator.TryGetComponent(out SpriteRenderer body) || body.sprite == null) return;
        Sprite sprite = body.sprite;
        Vector3 place = body.transform.localPosition, scale = body.transform.localScale;
        float feet = ClientUnit.FeetY / unit.transform.localScale.y;

        portrait.sprite = sprite;
        portrait.rectTransform.sizeDelta = sprite.rect.size * Pixel;
        portrait.rectTransform.pivot = sprite.pivot / sprite.rect.size;
        float side = session.IsMyUnit(shownId) ? 1f : -1f;
        portrait.rectTransform.localScale = new Vector3(side, 1f, 1f);
        portrait.rectTransform.anchoredPosition = new Vector2(side * place.x / scale.x, (place.y - feet) / scale.y) * (sprite.pixelsPerUnit * Pixel);
    }
}
