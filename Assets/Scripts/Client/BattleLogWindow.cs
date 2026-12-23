using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

/// <summary>
/// The whole battle log, opened with the book button. Click a portrait to select that unit, a skill to read its rules,
/// the crosshair of an attack aimed at an empty cell to look at that cell (it lights up while pointed at, and a moment after).
/// Only the rows in view exist, so a long match costs nothing.
/// </summary>
public class BattleLogWindow : MonoBehaviour
{
    private const float RowHeight = 46f, TitleHeight = 28f, RowWidth = 284f; // two targets fit at full size
    private const float MinSeen = 74f, MaxSeen = 558f, Frame = 70f; // the window grows with its rows; Frame = header and borders

    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;
    [SerializeField] private BattleLogRow rowPrefab;
    [SerializeField] private TextMeshProUGUI title; // "INSTANT 12", copied for every instant in view
    [SerializeField] private RectTransform viewport, content;
    [SerializeField] private Button close;

    private readonly List<BattleLogRow> rows = new();
    private readonly List<TextMeshProUGUI> titles = new();
    private bool toNewest;
    private Vector3Int? marked;   // the lit cell
    private TileBase markedWas;   // what the range layer showed there before
    private float unmarkAt = float.PositiveInfinity;
    private const float Linger = 1f;

    private void Awake() => close.onClick.AddListener(Toggle);

    private void OnEnable() => toNewest = true;

    private void OnDisable() => Mark(null);

    public void Toggle()
    {
        gameObject.SetActive(!gameObject.activeSelf);
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.TabOpen);
    }

    private void Update()
    {
        if (marked != null && Time.time >= unmarkAt) Mark(null);
        BattleLog log = session.BattleLog;
        float top = content.anchoredPosition.y, oldHeight = content.sizeDelta.y;
        bool atNewest = top >= oldHeight - viewport.rect.height - 1f;
        float height = 0f;
        int instant = -1;
        if (log != null)
            foreach (BattleLog.Row row in log.Rows)
            {
                height += RowHeight + (row.Instant != instant ? TitleHeight : 0f);
                instant = row.Instant;
            }

        var window = (RectTransform)transform;
        float seen = Mathf.Clamp(height, MinSeen, MaxSeen);
        if (window.sizeDelta.y != seen + Frame) window.sizeDelta = new Vector2(window.sizeDelta.x, seen + Frame);

        // Follows new rows, unless the player has scrolled up to read
        if (toNewest || (height != oldHeight && atNewest)) top = Mathf.Max(0f, height - seen);
        toNewest = false;
        if (height != oldHeight) content.sizeDelta = new Vector2(content.sizeDelta.x, height);
        if (top != content.anchoredPosition.y) content.anchoredPosition = new Vector2(0f, top);

        int usedRows = 0, usedTitles = 0;
        float y = 0f;
        instant = -1;
        if (log != null)
            foreach (BattleLog.Row row in log.Rows)
            {
                if (row.Instant != instant)
                {
                    instant = row.Instant;
                    if (InView(y, TitleHeight))
                    {
                        if (usedTitles == titles.Count) titles.Add(Instantiate(title, content));
                        bool now = instant == session.Timeline.currentInstant;
                        TextMeshProUGUI text = titles[usedTitles++];
                        text.text = now ? $"NOW: INSTANT {instant}" : $"INSTANT {instant}";
                        text.color = now ? new Color32(0xFF, 0xD8, 0x70, 255) : new Color32(0xC9, 0xA5, 0x6A, 255);
                        Place(text.rectTransform, 8f, y);
                    }
                    y += TitleHeight;
                }
                if (InView(y, RowHeight))
                {
                    if (usedRows == rows.Count) rows.Add(NewRow());
                    BattleLogRow view = rows[usedRows++];
                    view.Show(log, row, inWindow: true);
                    var rect = (RectTransform)view.transform;
                    Place(rect, 4f, y + 1f);
                    rect.localScale = Vector3.one * Mathf.Min(1f, RowWidth / Mathf.Max(1f, rect.rect.width)); // three targets with skulls are too wide
                }
                y += RowHeight;
            }
        for (int i = usedRows; i < rows.Count; i++) rows[i].gameObject.SetActive(false);
        for (int i = usedTitles; i < titles.Count; i++) titles[i].gameObject.SetActive(false);

        bool InView(float from, float size) => from + size > top && from < top + seen;
    }

    private static void Place(RectTransform item, float x, float y)
    {
        item.gameObject.SetActive(true);
        item.anchoredPosition = new Vector2(x, -y);
    }

    private BattleLogRow NewRow()
    {
        BattleLogRow row = Instantiate(rowPrefab, content);
        row.GetComponent<CanvasGroup>().blocksRaycasts = true;
        row.UnitClicked += SelectUnit;
        row.SkillClicked += skill => scene.InspectCard.ShowSkill(skill);
        row.AimPointed += (shown, over) =>
        {
            Vector3Int? cell = session.BattleLog?.AimedCell(shown);
            if (over && cell != null) { Mark(cell); unmarkAt = float.PositiveInfinity; }
            else if (!over) unmarkAt = Time.time + Linger;
        };
        row.AimClicked += shown =>
        {
            Vector3Int? cell = session.BattleLog?.AimedCell(shown);
            if (cell == null || scene.movableTilemap == null) return;
            Mark(cell);
            if (!TutorialContext.IsGuidedBattleTutorial && !scene.clientInteractionSystem.IsLocked)
                scene.cameraController.CenterOn(scene.movableTilemap.GetCellCenterWorld(cell.Value));
        };
        return row;
    }

    // Lights one cell with the hit-preview tile, giving back what was there
    private void Mark(Vector3Int? cell)
    {
        Tilemap map = scene.rangeTilemap;
        if (map == null || scene.mapPrefab == null) return;
        if (marked != null && map.GetTile(marked.Value) == scene.mapPrefab.aoePreviewTileBase) map.SetTile(marked.Value, markedWas);
        marked = cell;
        if (cell == null) return;
        markedWas = map.GetTile(cell.Value);
        map.SetTile(cell.Value, scene.mapPrefab.aoePreviewTileBase);
    }

    private void SelectUnit(int unitId)
    {
        if (TutorialContext.IsGuidedBattleTutorial || scene.clientInteractionSystem.IsLocked) return; // the board can't be used now either
        if (session.GetUnitDataById(unitId) != null) scene.clientInteractionSystem.HandleDecisionSelectUnit(unitId);
    }
}
