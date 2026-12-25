using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The rule card: what a skill or status does, always explained with the same labelled lines.
/// Left: what the unit has now (stacks, time left, or the skill's cost). Right: the rules, then buttons to the statuses it gives.
/// All texts come from the effect's client asset ("Rule Card" fields).
/// </summary>
public class InspectCard : MonoBehaviour
{
    [Serializable]
    private struct Line
    {
        public GameObject root;
        public Image icon;
        public TextMeshProUGUI label, text;
        public Button button;
    }

    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;

    [Header("Header")]
    [SerializeField] private TextMeshProUGUI title;
    [SerializeField] private TextMeshProUGUI kind;
    [SerializeField] private Image kindFrame;
    [SerializeField] private Button back, close;

    [Header("Left side")]
    [SerializeField] private Image icon;
    [SerializeField] private RectTransform stackBoxes, timeBar; // one child per stack / instant, made from the first; its child is the filling
    [SerializeField] private TextMeshProUGUI stackText, timeText, stepText, spText;
    [SerializeField] private GameObject spCost;

    [Header("Right side")]
    [SerializeField] private TextMeshProUGUI summary;
    [SerializeField] private Line[] rules;
    [SerializeField] private Line[] links;
    [SerializeField] private Sprite[] ruleIcons; // in the order of RuleKind

    private static readonly string[] RuleLabels = { "GAIN", "FULL", "TIMER", "USED UP", "WHEN", "THEN", "TARGET", "TIMING" };
    private static readonly Color32[] RuleColours =
    {
        new(0x1F, 0x6B, 0x34, 255), new(0x7D, 0x55, 0x08, 255), new(0x1D, 0x5F, 0x96, 255), new(0x9C, 0x24, 0x32, 255),
        new(0x9A, 0x54, 0x08, 255), new(0x7D, 0x55, 0x08, 255), new(0x9C, 0x24, 0x32, 255), new(0x1D, 0x5F, 0x96, 255)
    };
    private static readonly Color32 Blue = new(0x7F, 0xD0, 0xFF, 255), Grey = new(0xC9, 0xCE, 0xD8, 255), Gold = new(0xFF, 0xD8, 0x70, 255), Red = new(0xFF, 0x8A, 0x80, 255);

    private readonly Stack<Action> history = new(); // cards to go back to
    private Action shown;

    public TextMeshProUGUI Kind => kind;
    public TextMeshProUGUI Limit => timeText;
    public Button CloseButton => close;

    // The unit config screen shows this card without a match
    private ClientEffectRegistry outsideEffects;
    private Func<UnitData> outsideUnit;
    private bool InMatch => outsideUnit == null;
    private ClientEffectRegistry Effects => InMatch ? scene.effectRegistry : outsideEffects;
    private UnitData Unit => InMatch ? session.GetUnitDataById(session.selectedUnitId) : outsideUnit();

    /// <summary>Battle prep: fill in the numbers for this unit (null = back to the selected unit in the match).</summary>
    public void ShowNumbersFor(Func<UnitData> unit)
    {
        outsideEffects = scene.effectRegistry;
        outsideUnit = unit;
    }

    /// <summary>Call once after creating the card where no match is running. It then stays open: no close button.</summary>
    public void UseOutsideMatch(ClientEffectRegistry effects, Func<UnitData> unit)
    {
        outsideEffects = effects;
        outsideUnit = unit;
        close.gameObject.SetActive(false);
    }

    private void Awake()
    {
        back.onClick.AddListener(() => Draw(history.Pop()));
        close.onClick.AddListener(Close);
    }

    public void Close() => gameObject.SetActive(false);

    private void OnDisable()
    {
        if (TutorialContext.IsActive) PlotDirector.Trigger(PlotEventIds.CardClosed);
    }

    public void ShowEffect(int effectId) => Open(() => DrawEffect(effectId));

    public void ShowSkill(SkillDefinition skill)
    {
        if (skill == null || skill.effectIds.Length == 0) Close();
        else if (skill.targetPattern == null) ShowEffect(skill.effectIds[0]); // a passive is its effect
        else Open(() => DrawSkill(skill));
    }

    private void Open(Action card)
    {
        history.Clear();
        Draw(card);
    }

    private void Draw(Action card)
    {
        shown = card;
        gameObject.SetActive(true);
        card();
        back.gameObject.SetActive(history.Count > 0);
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
    }

    private void DrawEffect(int effectId)
    {
        ClientActiveEffectBase effect = Effects.Get(effectId);
        UnitData unit = Unit;
        var active = unit?.ActiveEffects ?? Array.Empty<ActiveEffectView>();
        int at = Array.FindIndex(active, e => e.EffectId == effectId);
        bool has = at >= 0; // false: opened from another card, to read about it
        int stacks = has ? active[at].Stacks : 0;
        bool passive = Array.Exists(effect.rules, r => r.kind == RuleKind.When);

        DrawHeader(string.IsNullOrEmpty(effect.statusName) ? effect.name : effect.statusName, effect.statusIcon,
            passive ? "Passive" : effect.isDebuff ? "Debuff" : "Status", passive ? Grey : effect.isDebuff ? Red : Blue);

        ShowCost(false);
        int max = effect.maxStacks, duration = effect.durationInstants;
        Fill(stackBoxes, stacks, max > 1 ? max : 0);
        SetText(stackText, max <= 1 ? "" : has ? $"{stacks} / {max} STACKS" : $"UP TO {max} STACKS");

        int left = has ? active[at].RemainingAt(session.Timeline.currentInstant) : duration;
        Fill(timeBar, left, duration);
        SetText(timeText, passive ? "ALWAYS ON" : duration == 0 ? "NO TIME LIMIT" : duration == 1 ? "THIS INSTANT ONLY"
            : !has ? $"LASTS {duration} INSTANTS" : left == 1 ? "1 INSTANT LEFT" : $"{left} INSTANTS LEFT");

        DrawRules(effect, unit, stacks, effect.rules);
    }

    private void DrawSkill(SkillDefinition skill)
    {
        ClientActiveEffectBase effect = Effects.Get(skill.effectIds[0]); // active skills have one effect
        UnitData unit = Unit;
        if (unit == null) { Close(); return; }

        string type = (skill.skillId / 1000) switch { 1 => "Movement", 2 => "Weapon", 3 => "Class skill", 4 => "Trinket", _ => "Skill" };
        DrawHeader(skill.skillName, skill.icon, type, Gold);

        ShowCost(true);
        spCost.SetActive(skill.skillPointCost > 0);
        spText.text = $"{skill.skillPointCost} <size=14>SP</size>";
        // The real number of steps is only known in a match
        stepText.text = $"{(InMatch ? "+" : "x")}{skill.stepCostMultiplier * (InMatch ? unit.CurrentStepBase : 1):0.##} <size=14>STEPS</size>";
        Fill(stackBoxes, 0, 0);
        Fill(timeBar, 0, 0);

        var usages = unit.SkillUsages ?? Array.Empty<SkillUsageData>();
        int used = Array.FindIndex(usages, u => u.SkillId == skill.skillId);
        string limits = skill.useLimitPerInstant < 0 ? "" : InMatch ? $"{(used < 0 ? 0 : usages[used].UsageThisInstant)} / {skill.useLimitPerInstant} USED THIS INSTANT" : $"{skill.useLimitPerInstant} PER INSTANT";
        if (skill.useLimitTotal > 0) limits += InMatch ? $"\n{(used < 0 ? 0 : usages[used].UsageTotal)} / {skill.useLimitTotal} USED THIS MATCH" : $"\n{skill.useLimitTotal} PER MATCH";
        SetText(stackText, "");
        SetText(timeText, limits == "" ? "NO USE LIMIT" : limits.Trim());

        var lines = new List<RuleLine>(effect.rules);
        lines.Add(new RuleLine
        {
            kind = RuleKind.Timing,
            text = TimingText(effect)
        });
        DrawRules(effect, unit, 0, lines);
    }

    private void DrawHeader(string name, Sprite sprite, string type, Color32 colour)
    {
        title.text = name;
        kind.text = type;
        kind.color = kindFrame.color = colour;
        icon.sprite = sprite;
        icon.enabled = sprite != null;
    }

    private void DrawRules(ClientActiveEffectBase effect, UnitData unit, int stacks, IReadOnlyList<RuleLine> lines)
    {
        // First line: the effect. What follows is a smaller note
        string[] parts = SummaryText(effect, unit, stacks, Effects)
            .Replace("<b>", "<b><color=#A3202C>").Replace("</b>", "</color></b>")
            .Split('\n', 2);
        summary.text = parts.Length == 1 ? parts[0] : $"{parts[0]}\n<size=17><color=#6B4A2C>{parts[1]}</color></size>";

        for (int i = 0; i < rules.Length; i++)
        {
            rules[i].root.SetActive(i < lines.Count);
            if (i >= lines.Count) continue;
            int k = (int)lines[i].kind;
            rules[i].icon.sprite = ruleIcons[k];
            rules[i].label.text = RuleLabels[k];
            rules[i].label.color = RuleColours[k];
            rules[i].text.text = lines[i].text;
        }

        int[] next = LinkedEffects(effect);
        for (int i = 0; i < links.Length; i++)
        {
            bool on = i < next.Length && Effects.Exists(next[i]);
            links[i].root.SetActive(on);
            if (!on) continue;
            int id = next[i];
            ClientActiveEffectBase target = Effects.Get(id);
            links[i].icon.sprite = target.statusIcon;
            links[i].text.text = target.statusName + "  ›";
            links[i].button.onClick.RemoveAllListeners();
            links[i].button.onClick.AddListener(() =>
            {
                history.Push(shown);
                if (!InMatch && AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.PageTurn);
                Draw(() => DrawEffect(id));
            });
        }
        links[0].root.transform.parent.gameObject.SetActive(next.Length > 0);
    }

    /// <summary>What the effect does, with its numbers filled in.</summary>
    public static string SummaryText(ClientActiveEffectBase effect, UnitData unit, int stacks, ClientEffectRegistry registry) =>
        (string.IsNullOrEmpty(effect.summary) ? effect.GetDescription(unit, registry) : effect.summary)
            .Replace("{power}", (1 << Mathf.Max(1, stacks)).ToString())
            .Replace("{damage}", Mathf.RoundToInt(effect.baseValue * (unit?.DamageMultiplier ?? 100) / 100f).ToString())
            .Replace("{baseValue}", effect.baseValue.ToString());

    private static string TimingText(ClientActiveEffectBase effect) => effect.InstantType switch
    {
        InstantType.Instant => "Happens right away. The unit can still act",
        InstantType.HalfInstant => "Happens right away, then the unit is done",
        _ => "Lands at the end of the instant, after attacks confirmed earlier"
    };

    /// <summary>The statuses this effect gives or uses.</summary>
    private static int[] LinkedEffects(ClientActiveEffectBase effect) =>
        effect is ApplyBuffEffectVisual buff ? buff.buffEffectIds : effect.relatedEffectIds;

    private void ShowCost(bool on)
    {
        spCost.SetActive(on);
        stepText.gameObject.SetActive(on);
    }

    private static void SetText(TextMeshProUGUI field, string text)
    {
        field.gameObject.SetActive(text != "");
        field.text = text;
    }

    private static void Fill(RectTransform row, int filled, int total)
    {
        row.gameObject.SetActive(total > 0);
        while (row.childCount < total) Instantiate(row.GetChild(0), row);
        for (int i = 0; i < row.childCount; i++)
        {
            row.GetChild(i).gameObject.SetActive(i < total);
            row.GetChild(i).GetChild(0).gameObject.SetActive(i < filled);
        }
    }
}
