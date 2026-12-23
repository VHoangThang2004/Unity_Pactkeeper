using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One action in the battle log: who, which skill, on whom, what happened.</summary>
public class BattleLogRow : MonoBehaviour
{
    [Serializable]
    private struct Face
    {
        public GameObject root;
        public Image portrait, frame;
        public Button button;
        public PixelNumber number; // null on the actor
        public GameObject skull;
    }

    [SerializeField] private Face actor;
    [SerializeField] private Image background, skill;
    [SerializeField] private Button skillButton;
    [SerializeField] private GameObject arrow;
    [SerializeField] private GameObject nobody; // crosshair: a waiting attack that would hit no one
    [SerializeField] private Face[] targets;
    [SerializeField] private Image[] gained; // statuses, only in the window: on the board the tags show them
    [SerializeField] private GameObject hourglass;
    [SerializeField] private TextMeshProUGUI note;
    [SerializeField] private Image glow; // gold frame, flashes when the action lands

    private static readonly Color Mine = new Color32(0x4F, 0x86, 0xE8, 255), Enemy = new Color32(0xE0, 0x52, 0x4C, 255);
    private static readonly Color Loss = new Color32(0xFF, 0x6B, 0x5E, 255), Gain = new Color32(0x6F, 0xDC, 0x7A, 255);
    private const float GlowTime = 0.6f;

    public event Action<int> UnitClicked;
    public event Action<SkillDefinition> SkillClicked;
    public event Action<BattleLog.Row> AimClicked;        // the crosshair: an attack aimed at an empty cell
    public event Action<BattleLog.Row, bool> AimPointed;  // pointer over the crosshair, or gone

    private BattleLog.Row shown;
    private readonly int[] targetIds = new int[3];

    private void Awake()
    {
        actor.button.onClick.AddListener(() => UnitClicked?.Invoke(shown.UnitId));
        skillButton.onClick.AddListener(() => SkillClicked?.Invoke(shown.Skill));
        nobody.GetComponent<Image>().raycastTarget = true;
        nobody.AddComponent<Button>().onClick.AddListener(() => AimClicked?.Invoke(shown));
        nobody.AddComponent<PointerOver>().changed = over => AimPointed?.Invoke(shown, over);
        for (int i = 0; i < targets.Length; i++)
        {
            int index = i;
            targets[i].button.onClick.AddListener(() => UnitClicked?.Invoke(targetIds[index]));
        }
    }

    public void Show(BattleLog log, BattleLog.Row row, bool inWindow = false)
    {
        shown = row;
        background.enabled = !inWindow;
        for (int i = 0; i < gained.Length; i++)
        {
            bool has = inWindow && i < row.Gained.Count;
            gained[i].gameObject.SetActive(has);
            if (has) gained[i].sprite = row.Gained[i];
        }

        Set(actor, row.Actor);
        skill.sprite = row.Skill.icon;

        BattleLog.Face? aimedAt = row.Waiting ? log.TargetOf(row) : null;
        for (int i = 0; i < targets.Length; i++)
        {
            bool hit = i < row.Hits.Count;
            bool used = hit || (i == 0 && aimedAt != null);
            targets[i].root.SetActive(used);
            if (!used) continue;
            BattleLog.Face unit = hit ? row.Hits[i].Unit : aimedAt.Value;
            targetIds[i] = unit.Id;
            Set(targets[i], unit);
            string number = hit ? row.Hits[i].Number : "";
            targets[i].number.gameObject.SetActive(number != "");
            if (number != "") targets[i].number.Show(number, number[0] == '+' ? Gain : Loss);
            targets[i].skull.SetActive(hit && row.Hits[i].Died);
        }
        nobody.SetActive(row.Waiting && aimedAt == null);
        hourglass.SetActive(row.Waiting);

        string text = row.Hits.Count > targets.Length ? $"+{row.Hits.Count - targets.Length}" : row.Note;
        note.gameObject.SetActive(text != "");
        note.text = text;
        arrow.SetActive(row.Waiting || row.Hits.Count > 0 || text is "missed" or "cancelled");
        glow.color = new Color(1f, 0.85f, 0.44f, row.Waiting ? 0f : 1f - Mathf.Clamp01(row.Age / GlowTime));
    }

    private static void Set(Face slot, BattleLog.Face face)
    {
        slot.portrait.sprite = face.Portrait;
        slot.portrait.enabled = face.Portrait != null;
        slot.frame.color = face.Mine ? Mine : Enemy;
    }
}
