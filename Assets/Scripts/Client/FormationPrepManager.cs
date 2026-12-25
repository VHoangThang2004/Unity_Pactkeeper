using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Pre-battle formation step (PvP / free-loadout story). Server drives it via PrepInfo/PrepEnded RPCs.
/// Player drags owned units from the list onto their team's spawn points, clicks a placed unit to edit it
/// then presses Confirm (where Wait is in battle); pressing it again takes it back while time is left.
/// The turn clock counts down and its two eyes show who is ready (closed = ready). Formation is saved with the same API as 7_UnitList;
/// spawn positions go to the server via SubmitPrepServerRpc.
/// </summary>
public class FormationPrepManager : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private ClientScene scene;
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientMapLoader mapLoader;
    [SerializeField] private BackendConfig backendConfig;
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] private ClassDefinitionRegistry classLibrary;

    [Header("UI")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Transform unitListContainer;
    [SerializeField] private GameObject unitContainerPrefab; // same prefab as 7_UnitList
    [SerializeField] private RectTransform battleSkillPanel; // its bottom bar is copied for one unit's info and skills
    [SerializeField] private WeaponDefinitionRegistry weaponRegistry;
    [SerializeField] private TrinketDefinitionRegistry trinketRegistry;
    [SerializeField] private Button readyButton;

    [Header("Rules")]
    [SerializeField] private int maxUnits = 5;

    public bool IsActive { get; private set; }

    private float deadline, total;
    private bool ready, otherReady;
    private Vector2Int[] spawns = Array.Empty<Vector2Int>();
    private List<OwnedUnitDto> ownedUnits = new();
    private UnitLoadoutStore store;
    private PrepUnitPanel unitPanel;
    private GameObject unitListRoot;
    private readonly Dictionary<int, OwnedUnitDto> placed = new();   // spawn index -> unit
    private readonly Dictionary<int, GameObject> ghosts = new();     // spawn index -> preview
    private readonly Dictionary<string, UnitContainer> listItems = new();
    private bool saving, dirty;

    // Story battles with lent units: nothing is loaded or saved, the server sends units and enemies
    private LineupData lineup;
    private bool Lent => lineup.pick > 0;
    private readonly Dictionary<string, UnitLoadoutStore> lentStores = new();
    private readonly List<GameObject> enemyGhosts = new();
    private static readonly Dictionary<string, Dictionary<int, int>> lastLineups = new(); // map -> (spawn index -> uId): kept for Retry
    private string mapId;
    private bool askedAboutFewer;
    private TextMeshProUGUI countText;
    private static readonly Color CountColor = new Color32(0xFF, 0xE9, 0xB0, 255), FullColor = new Color32(0xFF, 0xD2, 0x4A, 255);

    /// <summary>The board, the units and the buttons are there.</summary>
    public bool IsShown => IsActive && panel.activeSelf;
    /// <summary>The player already chose a lineup here, before a Retry.</summary>
    public bool IsRetry { get; private set; }

    private int boardPressIndex = -1;
    private OwnedUnitDto boardPressUnit;
    private Vector2 boardPressPosition;
    private bool boardDragging;
    private GameObject boardDragVisual;

    int MaxUnits => Mathf.Min(Lent ? lineup.pick : maxUnits, spawns.Length);
    int CanPlace => Mathf.Min(MaxUnits, ownedUnits.Count);

    void Awake()
    {
        panel.SetActive(false);
        readyButton.onClick.AddListener(OnClickReady);
    }

    void Update()
    {
        if (!IsActive) return;
        if (Lent) scene.visualController.TurnClock.Show(0, 1, null, false); // no countdown
        else scene.visualController.TurnClock.Show(Mathf.CeilToInt(Mathf.Max(0f, deadline - Time.time)), Mathf.CeilToInt(total), null, false);
        if (!ready) TrackBoardPointer();
    }

    // -------------------------------------------------------
    // Server-driven lifecycle
    // -------------------------------------------------------

    public void Begin(string mapId, int teamId, float secondsLeft, LineupData lineup)
    {
        IsActive = true;
        this.lineup = lineup;
        this.mapId = mapId;
        askedAboutFewer = false;
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayPreBattleBGM();
        total = secondsLeft;
        ready = otherReady = false;
        SyncTimer(secondsLeft, Lent); // story enemies are always ready
        readyButton.GetComponentInChildren<TMP_Text>().text = "Confirm";
        ShowEyes();
        StartCoroutine(BeginSequence(mapId, teamId));
    }

    public void SyncTimer(float secondsLeft, bool otherReady)
    {
        deadline = Time.time + secondsLeft;
        otherReady |= Lent;
        if (this.otherReady == otherReady) return;
        this.otherReady = otherReady;
        ShowEyes();
    }

    void ShowEyes()
    {
        scene.visualController.myInstantStatus.UpdateInstantStatus(!ready);
        scene.visualController.enemyInstantStatus.UpdateInstantStatus(!otherReady);
    }

    IEnumerator BeginSequence(string mapId, int teamId)
    {
        classLibrary.Init();

        // Show the real battlefield early; the first snapshot later sees the same mapId and skips reloading
        session.LoadMapData(mapId);
        mapLoader.SetPovTeam(teamId); // teams aren't in the session yet — mirror for team 1 right away
        yield return mapLoader.Load(_ => { });
        if (!IsActive) yield break;

        spawns = session.MapAsset.teamSpawns[teamId].positions;
        // Highlight own spawn points with the map's range tile (same look as move range in battle)
        MarkStartTiles();
        if (Lent) scene.cameraController.CenterOn(Vector3.zero); // the enemies matter as much as the start tiles
        else if (spawns.Length > 0) scene.cameraController.CenterOn(CellWorld(spawns[0]));

        if (Lent) SetUpLentUnits();
        else yield return LoadOwnUnits();
        if (!IsActive) yield break;

        BuildUnitList();
        BuildUnitPanel();
        BuildCount();
        Refresh();
        scene.loadingScreen.Hide();
        panel.SetActive(true);
        RequestSave();
    }

    void MarkStartTiles()
    {
        scene.rangeTilemap.ClearAllTiles();
        foreach (var s in spawns)
            scene.rangeTilemap.SetTile((Vector3Int)s, scene.mapPrefab.rangeTileBase);
    }

    IEnumerator LoadOwnUnits()
    {
        List<int> formation = new();
        yield return FormationApi.GetOwnedUnits(backendConfig, u => ownedUnits = u ?? new List<OwnedUnitDto>());
        yield return FormationApi.GetFormation(backendConfig, f => formation = f);
        if (!IsActive) yield break;

        // Saved formation starts on spawn points in order
        for (int i = 0; i < formation.Count && i < MaxUnits; i++)
        {
            var unit = ownedUnits.Find(u => u.unitDefinitionUId == formation[i]);
            if (unit != null) placed[i] = unit;
        }
    }

    // Starts empty: choosing is the point. After a Retry the last choice stands there again
    void SetUpLentUnits()
    {
        ownedUnits = new List<OwnedUnitDto>();
        foreach (UnitData u in lineup.roster) ownedUnits.Add(Lend(u, $"lent{u.UId}"));
        for (int i = 0; i < lineup.enemies.Length; i++)
        {
            UnitData u = lineup.enemies[i];
            OwnedUnitDto unit = Lend(u, $"enemy{i}");
            var prefab = scene.unitPrefabRegistry.Get(u.UId);
            if (prefab == null) continue;
            var ghost = Instantiate(prefab, scene.movableTilemap.GetCellCenterWorld(u.CurrentCell), Quaternion.identity);
            ghost.name = unit.ownedUnitId;
            ghost.GetComponent<ClientUnit>().ShowAsPreview(false);
            FillBars(ghost, u.MaxHP, u.MaxHP, u.CurrentSkillPoint, u.MaxSkillPoint, BarType.EnemyHP);
            enemyGhosts.Add(ghost);
        }

        IsRetry = lastLineups.TryGetValue(mapId, out var last);
        if (!IsRetry) return;
        foreach (var (idx, uId) in last)
        {
            var unit = ownedUnits.Find(u => u.unitDefinitionUId == uId);
            if (unit != null && idx < spawns.Length && placed.Count < MaxUnits) placed[idx] = unit;
        }
    }

    OwnedUnitDto Lend(UnitData u, string id)
    {
        lentStores[id] = UnitLoadoutStore.Lent(u, id);
        return lentStores[id].data.Units[0];
    }

    UnitLoadoutStore StoreOf(string ownedUnitId) => Lent ? lentStores[ownedUnitId] : store;

    // "Units 2/3" right above Confirm, so it is seen before confirming and stays while a unit is open
    void BuildCount()
    {
        if (countText != null) return;
        var plate = UIBuild.Box("UnitCount", readyButton.transform, 0, 0, 190, 50, new Color32(0x3A, 0x26, 0x18, 255), new Color32(0x7A, 0x54, 0x26, 255), 3);
        RectTransform rt = plate.rectTransform;
        (rt.anchorMin, rt.anchorMax, rt.pivot, rt.anchoredPosition) = (new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 8f));
        countText = UIBuild.Text("Text", plate.transform, 6, 5, 178, 40, "", 30, CountColor, TextAlignmentOptions.Center);
    }

    // What Reinhardt's lines point at
    public GameObject CountBox => countText.transform.parent.gameObject;
    public GameObject ConfirmBox => readyButton.gameObject;
    public GameObject UnitList => unitListContainer.GetComponentInParent<ScrollRect>(true).transform.parent.gameObject;

    public void End()
    {
        if (!IsActive) return;
        IsActive = false;
        ClearBoardPointer();
        scene.InspectCard.ShowNumbersFor(null);
        scene.InspectCard.Close();

        foreach (var g in ghosts.Values) Destroy(g);
        foreach (var g in enemyGhosts) Destroy(g);
        enemyGhosts.Clear();
        if (scene.rangeTilemap != null) scene.rangeTilemap.ClearAllTiles();
        foreach (var item in listItems.Values) Destroy(item.gameObject);
        ghosts.Clear(); listItems.Clear(); placed.Clear();
        panel.SetActive(false);
    }

    // -------------------------------------------------------
    // One unit's skills, in the bottom bar
    // -------------------------------------------------------

    void BuildUnitPanel()
    {
        if (unitPanel != null) return;
        weaponRegistry.Init();
        trinketRegistry.Init();
        if (!Lent)
        {
            store = new UnitLoadoutStore(this, backendConfig);
            store.Changed += ShowGhostBars;
            StartCoroutine(store.Load(ok =>
            {
                if (!ok) CombatActionNoticeUI.Show("Could not load your items", CombatNoticeTone.Warning);
                ShowGhostBars();
            }));
        }

        unitListRoot = unitListContainer.GetComponentInParent<ScrollRect>(true).transform.parent.gameObject;
        var place = (RectTransform)unitListRoot.transform;
        var bar = new GameObject("UnitBar", typeof(RectTransform)).GetComponent<RectTransform>();
        bar.SetParent(place.parent, false);
        (bar.anchorMin, bar.anchorMax, bar.pivot, bar.anchoredPosition, bar.sizeDelta) = (place.anchorMin, place.anchorMax, place.pivot, place.anchoredPosition, place.sizeDelta);
        unitPanel = PrepUnitPanel.Create(bar, (RectTransform)battleSkillPanel.parent, readyButton, scene, weaponRegistry, trinketRegistry, CloseUnit);
        unitPanel.gameObject.SetActive(false);
    }

    public void OpenUnit(string ownedUnitId)
    {
        if (!IsActive || unitPanel == null) return;
        UnitLoadoutStore from = StoreOf(ownedUnitId);
        if (!from.data.Units.Any(u => u.ownedUnitId == ownedUnitId))
        {
            CombatActionNoticeUI.Show("Still loading your items", CombatNoticeTone.Warning);
            return;
        }
        unitListRoot.SetActive(false);
        unitPanel.Show(ownedUnitId, from, enemy: false);
        scene.InspectCard.ShowNumbersFor(unitPanel.ShownUnitData);
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.CardSlide);
        MarkStartTiles(); // an enemy's reach may still be shown
    }

    // Its skills in the bottom bar, and on the board every tile it could hit after one move
    void OpenEnemy(int index)
    {
        string id = $"enemy{index}";
        UnitData enemy = lineup.enemies[index];
        OpenUnit(id);
        unitPanel.Show(id, lentStores[id], enemy: true);
        foreach (Vector3Int cell in Danger(enemy, scene.skillLibrary, c => scene.movableTilemap.HasTile(c)))
            scene.rangeTilemap.SetTile(cell, scene.mapPrefab.enemyRangeTileBase);
    }

    /// <summary>Every tile this unit could hit in one turn: attack from where it stands, or after one move.</summary>
    public static HashSet<Vector3Int> Danger(UnitData unit, SkillLibrary skills, Func<Vector3Int, bool> onBoard)
    {
        IEnumerable<Vector3Int> Reach(int skillId, Vector3Int from) =>
            !skills.Exists(skillId) || skills.Get(skillId).targetPattern == null ? Enumerable.Empty<Vector3Int>()
            : skills.Get(skillId).targetPattern.cells.Select(c => from + (Vector3Int)c).Where(onBoard);

        return Reach(unit.MovementSkillId, unit.CurrentCell).Append(unit.CurrentCell)
            .SelectMany(from => Reach(unit.WeaponSkillId, from)).ToHashSet();
    }

    void CloseUnit()
    {
        unitPanel.gameObject.SetActive(false);
        unitListRoot.SetActive(true);
        scene.InspectCard.Close();
        MarkStartTiles();
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Cancel);
    }

    void BuildUnitList()
    {
        ownedUnits.Sort((a, b) => a.unitDefinitionUId.CompareTo(b.unitDefinitionUId));
        foreach (var unit in ownedUnits)
        {
            var container = Instantiate(unitContainerPrefab, unitListContainer).GetComponent<UnitContainer>();
            var prefab = scene.unitPrefabRegistry.Get(unit.unitDefinitionUId);
            container.Setup(
                unit.ownedUnitId,
                unit.unitDefinitionUId,
                prefab != null ? prefab.GetComponent<ClientUnit>()?.unitImg : null,
                scene.unitPrefabRegistry.GetName(unit.unitDefinitionUId),
                unit.unlockedClassIds.Length > 0 ? classLibrary.GetFullFrame(unit.unlockedClassIds[0]) : null,
                unit.unlockedClassIds.Length > 1 ? classLibrary.GetHalfFrame(unit.unlockedClassIds[1]) : null,
                false);
            container.gameObject.AddComponent<PrepDragItem>().Init(this, unit);
            listItems[unit.ownedUnitId] = container;
        }
    }

    /// <summary>
    /// Called by PrepDragItem. Drop on own spawn point = place (swap if occupied);
    /// drop anywhere else = take the unit out of the formation.
    /// </summary>
    public void DropUnit(OwnedUnitDto unit, Vector2 screenPos)
    {
        if (!IsActive || ready) return;

        int target = SpawnIndexAt(screenPos);
        int current = -1;
        foreach (var (idx, u) in placed)
            if (u.ownedUnitId == unit.ownedUnitId) current = idx;

        if (target < 0)
        {
            if (current < 0 || (placed.Count <= 1 && !Lent))
            {
                Refresh();
                return;
            }
            placed.Remove(current);
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Cancel, 0.75f);
        }
        else
        {
            placed.TryGetValue(target, out var occupant);
            if (current >= 0)
            {
                placed.Remove(current);
                if (occupant != null) placed[current] = occupant;
            }
            else if (occupant == null && placed.Count >= MaxUnits)
            {
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlayUI(UISfxType.Error);
                CombatActionNoticeUI.Show($"Only {MaxUnits} units here. Swap one out.", CombatNoticeTone.Warning);
                Refresh();
                return;
            }
            placed[target] = unit;
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Equip);
        }

        Refresh();
        RequestSave();
    }

    void TrackBoardPointer()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 pos = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame)
            BeginBoardPress(pos);
        else if (boardPressIndex >= 0 && mouse.leftButton.isPressed)
            UpdateBoardPress(pos);
        else if (mouse.leftButton.wasReleasedThisFrame && boardPressIndex >= 0)
            EndBoardPress(pos);
    }

    void BeginBoardPress(Vector2 pos)
    {
        ClearBoardPointer();
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        int idx = SpawnIndexAt(pos);
        if (idx < 0 && Lent)
        {
            Vector3Int cell = CellAt(pos);
            int enemy = Array.FindIndex(lineup.enemies, e => e.CurrentCell == cell);
            if (enemy >= 0) OpenEnemy(enemy);
        }
        if (idx < 0 || !placed.TryGetValue(idx, out var unit)) return;

        boardPressIndex = idx;
        boardPressUnit = unit;
        boardPressPosition = pos;
    }

    void UpdateBoardPress(Vector2 pos)
    {
        if (!boardDragging && Vector2.Distance(pos, boardPressPosition) >= DragThreshold())
        {
            boardDragging = true;
            if (ghosts.TryGetValue(boardPressIndex, out var world) && world != null)
                world.SetActive(false);
            boardDragVisual = CreateDragGhost(boardPressUnit.unitDefinitionUId, pos);
        }

        if (boardDragging)
            MoveDragGhost(boardDragVisual, pos);
    }

    void EndBoardPress(Vector2 pos)
    {
        var unit = boardPressUnit;
        bool dragged = boardDragging;
        ClearBoardPointer();

        if (dragged)
        {
            DropUnit(unit, pos);
            return;
        }

        OpenUnit(unit.ownedUnitId);

    }

    // The units on the board are plain pictures with no battle data: their HP and SP bars are filled from the loadout (full HP and no SP, as the battle starts)
    void ShowGhostBars()
    {
        if (store == null && !Lent) return;
        foreach (var (idx, ghost) in ghosts)
        {
            if (ghost == null || !placed.TryGetValue(idx, out var unit)) continue;
            UnitGradeStatsDto s = StoreOf(unit.ownedUnitId).data.Stats(unit.unitDefinitionUId);
            if (s.maxHP <= 0) continue; // items not loaded yet
            FillBars(ghost, s.maxHP, s.maxHP, 0, s.maxSkillPoint, BarType.AllyHP);
        }
    }

    static void FillBars(GameObject ghost, int curHp, int maxHp, int curSp, int maxSp, BarType type)
    {
            var hp = ghost.GetComponentInChildren<UnitBar>(true);
            if (hp != null)
            {
                hp.Init(maxHp, type);
                hp.UpdateValue(curHp, maxHp);
            }
            var sp = ghost.GetComponentInChildren<SkillPointBar>(true);
            if (sp != null) sp.Show(curSp, maxSp, -1, 1);
    }

    void ClearBoardPointer()
    {
        if (boardDragVisual != null) Destroy(boardDragVisual);
        boardDragVisual = null;
        boardPressIndex = -1;
        boardPressUnit = null;
        boardDragging = false;
    }

    static float DragThreshold()
    {
        return EventSystem.current != null ? EventSystem.current.pixelDragThreshold : 10f;
    }

    void OnClickReady()
    {
        if (placed.Count == 0) return;
        if (!ready && placed.Count < CanPlace && !askedAboutFewer)
        {
            askedAboutFewer = true;
            CombatActionNoticeUI.Show($"You can still place {CanPlace - placed.Count} more. Confirm again to start anyway.", CombatNoticeTone.Warning);
            return;
        }
        ready = !ready;
        readyButton.GetComponentInChildren<TMP_Text>().text = ready ? "Change" : "Confirm";
        ShowEyes();
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(ready ? UISfxType.Confirm : UISfxType.Cancel);
        RequestSave();
    }

    // -------------------------------------------------------
    // Visuals
    // -------------------------------------------------------

    void Refresh()
    {
        // Units already on the board stay (only moved), so they don't pop in again after every change
        var old = ghosts.Values.Where(g => g != null).ToDictionary(g => g.name);
        ghosts.Clear();
        foreach (var (idx, unit) in placed)
        {
            if (old.Remove(unit.ownedUnitId, out var ghost))
            {
                ghost.transform.position = CellWorld(spawns[idx]);
                ghost.SetActive(true); // hidden while it was dragged
            }
            else
            {
                // Unit prefab without ClientUnit.Init() is a plain visual — nothing reads session data
                var prefab = scene.unitPrefabRegistry.Get(unit.unitDefinitionUId);
                if (prefab == null) continue;
                ghost = Instantiate(prefab, CellWorld(spawns[idx]), Quaternion.identity);
                ghost.name = unit.ownedUnitId;
            }
            ghosts[idx] = ghost;
        }
        foreach (var g in old.Values) Destroy(g);
        ShowGhostBars();

        // The list holds only the units not on the board
        foreach (var (id, item) in listItems)
            item.gameObject.SetActive(!placed.Values.Any(u => u.ownedUnitId == id));

        readyButton.interactable = placed.Count > 0;
        countText.text = $"Units {placed.Count}/{CanPlace}";
        countText.color = placed.Count >= CanPlace ? FullColor : CountColor;
    }

    // -------------------------------------------------------
    // Save (serialized so PUTs never land out of order)
    // -------------------------------------------------------

    void RequestSave()
    {
        dirty = true;
        if (!saving) StartCoroutine(SaveLoop());
    }

    IEnumerator SaveLoop()
    {
        saving = true;
        while (dirty && IsActive)
        {
            dirty = false;
            var ordered = placed.OrderBy(p => p.Key).ToList();
            int[] uIds = ordered.Select(p => p.Value.unitDefinitionUId).ToArray();
            int[] indices = ordered.Select(p => p.Key).ToArray();
            bool readyNow = ready;

            if (Lent && readyNow) lastLineups[mapId] = placed.ToDictionary(p => p.Key, p => p.Value.unitDefinitionUId);
            if (!Lent) yield return FormationApi.SaveFormation(backendConfig, uIds.ToList());
            if (IsActive) scene.controller.bridge.SubmitPrepServerRpc(uIds, indices, readyNow);
        }
        saving = false;
    }

    // -------------------------------------------------------
    // Helpers
    // -------------------------------------------------------

    Vector3 CellWorld(Vector2Int cell) => scene.movableTilemap.GetCellCenterWorld((Vector3Int)cell);

    // -------------------------------------------------------
    // Drag ghost: the real unit prefab at map size (same as the board previews), slightly faded,
    // feet just above the pointer so the cursor stays visible. World-space, so it never blocks UI raycasts.
    // -------------------------------------------------------
    [Header("Drag ghost")]
    [SerializeField] private float dragGhostAlpha = 0.8f;
    [Tooltip("Ghost position relative to the pointer (world units). Units' feet sit 0.4 below their root, so 0.45 puts the feet right above the cursor.")]
    [SerializeField] private Vector2 dragGhostOffset = new Vector2(0f, 0.45f);

    public GameObject CreateDragGhost(int unitDefinitionUId, Vector2 screenPos)
    {
        var prefab = scene.unitPrefabRegistry.Get(unitDefinitionUId);
        if (prefab == null) return null;

        var ghost = Instantiate(prefab); // no ClientUnit.Init() → plain visual, like the board previews
        foreach (var raycaster in ghost.GetComponentsInChildren<UnityEngine.UI.GraphicRaycaster>(true))
            Destroy(raycaster); // its little bar canvas must never swallow the drop
        foreach (var sr in ghost.GetComponentsInChildren<SpriteRenderer>(true))
        {
            var c = sr.color; c.a *= dragGhostAlpha; sr.color = c;
            sr.sortingOrder += 100; // above the units already on the board
        }
        MoveDragGhost(ghost, screenPos);
        return ghost;
    }

    public void MoveDragGhost(GameObject ghost, Vector2 screenPos)
    {
        if (ghost == null) return;
        Vector3 world = scene.cam.ScreenToWorldPoint(screenPos);
        ghost.transform.position = new Vector3(world.x + dragGhostOffset.x, world.y + dragGhostOffset.y, 0f);
    }

    int SpawnIndexAt(Vector2 screenPos)
    {
        Vector3Int cell = CellAt(screenPos);
        return Array.FindIndex(spawns, s => s.x == cell.x && s.y == cell.y);
    }

    Vector3Int CellAt(Vector2 screenPos)
    {
        Vector3 world = scene.cam.ScreenToWorldPoint(screenPos);
        world.z = 0;
        return scene.movableTilemap.WorldToCell(world);
    }
}
