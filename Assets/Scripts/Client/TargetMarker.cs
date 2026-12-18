using UnityEngine;

/// <summary>
/// Four arrows pressing in on the tile of the locked target; the hover brackets (TileHoverHighlighter) show the mouse.
/// There is one for the whole board, and it reads the lock from the session every frame, so it can't be missing or
/// left behind on an old tile, whoever set the lock. Nobody needs to call it.
/// </summary>
public class TargetMarker : MonoBehaviour
{
    private const float Pixel = 1f / 32f;   // same pixel size as the hover brackets
    private const int SortingOrder = 10;    // same as the unit bodies (Depth puts it in front), so the HP bars (11) stay on top
    private const float Depth = -0.05f;
    private const float SnapTime = 0.14f;

    private static Sprite arrow;

    private ClientMatchSession session;
    private ClientScene scene;
    private readonly SpriteRenderer[] arrows = new SpriteRenderer[4];
    private Vector3Int? shownCell; // null = hidden
    private float lockedAt;

    public static void Create(ClientMatchSession session, ClientScene scene)
    {
        var marker = new GameObject("TargetMarker").AddComponent<TargetMarker>();
        marker.session = session;
        marker.scene = scene;
        for (int i = 0; i < 4; i++)
        {
            var sr = new GameObject("Arrow").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(marker.transform, false);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, 90f * i);
            sr.sprite = Arrow();
            sr.sortingOrder = SortingOrder;
            sr.enabled = false;
            marker.arrows[i] = sr;
        }
    }

    private void LateUpdate()
    {
        if (session == null || scene == null) { Destroy(gameObject); return; } // the match is gone

        Vector3Int? cell = null;
        if (session.isTargetLocked && scene.movableTilemap != null)
            cell = new Vector3Int(session.currentPreviewCell.x, session.currentPreviewCell.y, 0);

        if (cell != shownCell)
        {
            shownCell = cell;
            lockedAt = Time.unscaledTime;
            foreach (var sr in arrows) sr.enabled = cell.HasValue;
        }
        if (!cell.HasValue) return;

        transform.position = scene.movableTilemap.GetCellCenterWorld(cell.Value) + Vector3.forward * Depth;

        UnitData unit = session.GetUnitDataAt(cell.Value);
        Color color = TileHoverHighlighter.ResolveColor(
            unit == null ? TileHoverContext.ValidTarget : session.IsMyUnit(unit.Id) ? TileHoverContext.Ally : TileHoverContext.Enemy);

        // Snap in from outside, overshoot by one pixel, then press in and out gently. Whole pixels only
        float age = Time.unscaledTime - lockedAt, away = 1f - Mathf.Clamp01(age / SnapTime);
        float press = away > 0f ? -7f * away * away : age < 0.22f ? 1f : 0.5f - 0.5f * Mathf.Cos((age - 0.22f) * 4.2f);
        foreach (var sr in arrows)
        {
            sr.transform.localPosition = sr.transform.localRotation * Vector3.up * (0.5f - Mathf.Round(press) * Pixel);
            sr.color = color;
        }
    }

    /// <summary>Points down; its pivot sits on the tile's edge.</summary>
    private static Sprite Arrow()
    {
        if (arrow != null) return arrow;

        string[] art = // o = outline, # = tinted
        {
            "oooooooooooo",
            "oo########oo",
            ".oo######oo.",
            "..oo####oo..",
            "...oo##oo...",
            "....oooo....",
            ".....oo.....",
        };
        int w = art[0].Length, h = art.Length;
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = art[h - 1 - y][x];
                texture.SetPixel(x, y, c == '#' ? Color.white : c == 'o' ? new Color32(14, 18, 28, 255) : Color.clear);
            }
        texture.Apply();
        return arrow = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 4f / h), 1f / Pixel);
    }
}
