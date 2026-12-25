using UnityEngine;

/// <summary>
/// Single source of truth for a map. Walkability is baked by TilemapBakerWindow.
/// Spawn points are filled manually in the Inspector after baking.
/// Shared by both server and client — bundled in build like any other asset.
/// </summary>
[CreateAssetMenu(fileName = "Map_", menuName = "SRPG/Grid Map Asset")]
public class GridMapAsset : ScriptableObject
{
    [Header("Baked Data (do not edit manually)")]
    public int width;
    public int height;
    public int originX;
    public int originY;
    public bool[] walkable;

    [Header("Visuals")]
    [Tooltip("Prefab containing the Grid with all Tilemap layers. Client instantiates this at match start.")]
    public GameObject tilemapPrefab;
    [Tooltip("Optional override sprite for the 'floor' SpriteRenderer inside tilemapPrefab (used for per-chapter PvE themes).")]
    public Sprite floorSpriteOverride;
    public bool useFloorTint = false;
    public Color floorTint = Color.white;

    [Header("Goal (puzzle maps only)")]
    [Tooltip("Reaching one of these tiles wins the battle. Such a map needs no enemy. Empty on normal maps.")]
    public Vector2Int[] goalCells;

    public bool HasGoal => goalCells != null && goalCells.Length > 0;
    public bool IsGoal(Vector3Int cell) => HasGoal && System.Array.IndexOf(goalCells, new Vector2Int(cell.x, cell.y)) >= 0;

    [Header("Spawn Points (fill after baking)")]
    public TeamSpawnPoints[] teamSpawns;

    [System.Serializable]
    public class TeamSpawnPoints
    {
        public Vector2Int[] positions;
    }

    public Vector2Int GetSpawn(int team, int index = 0)
    {
        if (teamSpawns == null || team >= teamSpawns.Length)
        {
            Debug.LogError($"[GridMapAsset] No spawn data for team {team}!");
            return Vector2Int.zero;
        }

        var spawns = teamSpawns[team];
        if (spawns.positions == null || spawns.positions.Length == 0)
        {
            Debug.LogError($"[GridMapAsset] Team {team} has no spawn positions!");
            return Vector2Int.zero;
        }

        if (index >= spawns.positions.Length)
        {
            Debug.LogWarning($"[GridMapAsset] Team {team} spawn index {index} out of range, using 0.");
            index = 0;
        }

        return spawns.positions[index];
    }
}