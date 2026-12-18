using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The short battle log at the left edge: attacks that still have to land, in landing order, and what has just happened.
/// Waiting rows stay, finished ones fade. Never catches the mouse.
/// </summary>
public class BattleLogList : MonoBehaviour
{
    private const int MaxRows = 5;
    private const float Stay = 3f, Fade = 0.6f;

    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;
    [SerializeField] private BattleLogRow rowPrefab;
    [SerializeField] private GameObject window; // the whole log: hides this list while it is open

    private readonly List<(BattleLogRow row, CanvasGroup group)> slots = new();

    private void Update()
    {
        BattleLog log = session.BattleLog;
        int used = 0;
        if (log != null)
        {
            foreach (BattleLog.Row row in log.Rows)
            {
                if (!row.Waiting && !scene.eyesCanvasUI.IsPlaying) row.Age += Time.deltaTime; // nothing fades behind the big eye
                if (window.activeSelf || row.Age > Stay + Fade || used == MaxRows || row.Skill.skillId / 1000 == 1) continue; // moves can be seen on the board
                if (used == slots.Count)
                {
                    BattleLogRow slot = Instantiate(rowPrefab, transform);
                    slots.Add((slot, slot.GetComponent<CanvasGroup>()));
                }
                slots[used].row.gameObject.SetActive(true);
                slots[used].row.Show(log, row);
                slots[used].group.alpha = 1f - Mathf.Clamp01((row.Age - Stay) / Fade);
                used++;
            }
        }
        for (int i = used; i < slots.Count; i++) slots[i].row.gameObject.SetActive(false);
    }
}
