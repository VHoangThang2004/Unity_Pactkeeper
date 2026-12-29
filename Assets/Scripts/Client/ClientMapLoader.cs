using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Pure map loading worker. Called by ClientSyncMachine.
/// No token awareness — SyncMachine handles that.
/// Loads map prefab, wires ClientScene refs, signals completion.
/// </summary>
public class ClientMapLoader : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;

    private string loadedMapId = null;
    private GameObject spawnedMap = null;

    /// <summary>
    /// Called by ClientSyncMachine. Loads map if changed, wires refs, calls onComplete(success).
    /// </summary>
    public IEnumerator Load(Action<bool> onComplete)
    {
        string targetMapId = session.MapId;

        // No map change needed — but the POV team may only be known now (map was loaded early by formation prep)
        if (targetMapId == loadedMapId)
        {
            ApplyPovMirror();
            scene.cameraController.SetBoard(UsedTiles(scene.movableTilemap));
            onComplete(true);
            yield break;
        }

        if (string.IsNullOrEmpty(targetMapId) || session.MapAsset == null)
        {
            Debug.LogError("[ClientMapLoader] No map asset to load!");
            onComplete(false);
            yield break;
        }

        // Destroy previous
        if (spawnedMap != null)
        {
            Destroy(spawnedMap);
            scene.ClearMapRefs();
            scene.ClearUnits();
        }

        // Instantiate
        spawnedMap = Instantiate(session.MapAsset.tilemapPrefab, Vector3.zero, Quaternion.identity);
        spawnedMap.name = $"Map_{session.MapAsset.name}";
        if (gameObject.scene.IsValid() && spawnedMap.scene != gameObject.scene)
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(spawnedMap, gameObject.scene);

        ApplyMapVisualTheme(spawnedMap, session.MapAsset);
        MarkGoals(spawnedMap.GetComponent<MapPrefab>(), session.MapAsset);

        var mapPrefab = spawnedMap.GetComponent<MapPrefab>();
        if (mapPrefab == null || mapPrefab.movableTilemap == null || mapPrefab.rangeTilemap == null)
        {
            Debug.LogError("[ClientMapLoader] MapPrefab missing or incomplete!");
            Destroy(spawnedMap);
            onComplete(false);
            yield break;
        }

        // Wire scene refs
        scene.SetMapRefs(mapPrefab.movableTilemap, mapPrefab.rangeTilemap, mapPrefab.highlighter, mapPrefab);
        mirrored = false; // fresh instance
        ApplyPovMirror();
        scene.cameraController.SetBoard(UsedTiles(scene.movableTilemap));
        scene.clientInteractionSystem.Init();

        loadedMapId = targetMapId;
        Debug.Log($"[ClientMapLoader] Map '{loadedMapId}' loaded.");

        onComplete(true);
        yield break;
    }

    // Team 0 spawns left. When I'm team 1, mirror the whole map root horizontally so my team is always on the left.
    // Units, clicks (WorldToCell), range/AoE tiles and VFX all go through the tilemap transform, so they follow.
    // Mirrored around the movable area's own center so the camera bounds still fit non-symmetric maps.
    [Tooltip("Mirror the board for the team-1 player so their team is on the left. Untick to disable instantly.")]
    [SerializeField] private bool mirrorForTeam1 = true;
    private bool mirrored;
    private int povTeamHint = -1;

    // Formation prep loads the map before the first snapshot (teams unknown) — it tells us our team up front
    public void SetPovTeam(int teamId) => povTeamHint = teamId;

    // Idempotent: re-checked on every Load, toggles only when the wanted state differs
    private void ApplyPovMirror()
    {
        if (spawnedMap == null || scene.movableTilemap == null) return;

        int myTeam = session.GetMyTeam();
        int pov = myTeam >= 0 ? myTeam : povTeamHint;
        bool want = mirrorForTeam1 && pov == 1;
        if (want == mirrored) return;

        // Centre of the tiles that actually exist. (localBounds covers the tilemap's whole allocated grid, which can be
        // far bigger/off-centre than the board — mirroring around it threw the map off-camera.)
        float centerX = UsedTiles(scene.movableTilemap).center.x;

        Transform root = spawnedMap.transform;
        Vector3 scale = root.localScale;
        scale.x = -scale.x;
        root.localScale = scale;
        root.position = new Vector3(2f * centerX - root.position.x, root.position.y, root.position.z); // reflect about that centre
        mirrored = want;
        Debug.Log($"[ClientMapLoader] POV team={pov} (session={myTeam}, prepHint={povTeamHint}) → mirrored={mirrored}, centerX={centerX:0.##}, mapX={root.position.x:0.##}");
    }

    // Gold tile with the hover brackets, under the units
    private static void MarkGoals(MapPrefab map, GridMapAsset mapAsset)
    {
        if (map == null || map.movableTilemap == null || map.highlighter == null || !mapAsset.HasGoal) return;
        foreach (Vector2Int cell in mapAsset.goalCells)
        {
            GameObject mark = Instantiate(map.highlighter, map.movableTilemap.GetCellCenterWorld((Vector3Int)cell), Quaternion.identity, map.highlighter.transform.parent);
            mark.name = "GoalMark";
            mark.SetActive(true);
            var frame = mark.GetComponent<SpriteRenderer>();
            frame.color = new Color32(0xFF, 0xD2, 0x4A, 0xFF);
            frame.sortingOrder = 4;

            var fill = new GameObject("Fill").AddComponent<SpriteRenderer>();
            fill.transform.SetParent(mark.transform, false);
            Texture2D white = Texture2D.whiteTexture;
            fill.sprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(0.5f, 0.5f), white.width);
            fill.color = new Color32(0xFF, 0xC4, 0x20, 0xB8);
            fill.sortingLayerID = frame.sortingLayerID;
            fill.sortingOrder = 2; // over the floor and grid, under the blue range tiles
        }
    }

    private static Bounds UsedTiles(UnityEngine.Tilemaps.Tilemap tm)
    {
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        foreach (Vector3Int c in tm.cellBounds.allPositionsWithin)
        {
            if (!tm.HasTile(c)) continue;
            Vector3 cell = tm.GetCellCenterWorld(c);
            min = Vector3.Min(min, cell);
            max = Vector3.Max(max, cell);
        }
        if (min.x > max.x) return new Bounds(tm.transform.position, Vector3.zero);
        var tiles = new Bounds((min + max) * 0.5f, max - min);
        Vector3 cellSize = Vector3.Scale(tm.cellSize, tm.transform.lossyScale);
        tiles.Expand(new Vector3(Mathf.Abs(cellSize.x), Mathf.Abs(cellSize.y), 0f)); // from cell centres to cell edges
        return tiles;
    }

    private static void ApplyMapVisualTheme(GameObject mapRoot, GridMapAsset mapAsset)
    {
        if (mapRoot == null || mapAsset == null)
            return;

        if (mapAsset.floorSpriteOverride == null && !mapAsset.useFloorTint)
            return;

        Transform floorTransform = mapRoot.transform.Find("floor");
        SpriteRenderer floorRenderer = floorTransform != null
            ? floorTransform.GetComponent<SpriteRenderer>()
            : null;

        if (floorRenderer == null)
        {
            foreach (var sr in mapRoot.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr != null && sr.gameObject.name == "floor")
                {
                    floorRenderer = sr;
                    break;
                }
            }
        }

        if (floorRenderer == null)
            return;

        if (mapAsset.floorSpriteOverride != null)
            floorRenderer.sprite = mapAsset.floorSpriteOverride;

        if (mapAsset.useFloorTint && mapAsset.floorTint.a > 0.01f)
            floorRenderer.color = mapAsset.floorTint;
    }
}