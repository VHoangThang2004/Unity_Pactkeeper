using UnityEngine;

/// <summary>
/// The ring around the aimed tile. After a click it runs around once (ConfirmDelay), then turns gold: now a second click
/// gives the order. For a move it also shows the unit, faint, on the tile it would go to.
/// There is one for the whole board, and it reads the lock from the session every frame, so it can't be missing or
/// left behind on an old tile, whoever set the lock. Nobody needs to call it.
/// </summary>
public class TargetMarker : MonoBehaviour
{
    private const float Pixel = 1f / 32f;   // same pixel size as the hover brackets
    private const int SortingOrder = 10;    // same as the unit bodies (Depth puts it in front), so the HP bars (11) stay on top
    private const float Depth = -0.05f;
    private const float Half = 0.5f - Pixel;
    private static readonly Color Dark = new Color32(14, 18, 28, 255), Running = Color.white, Ready = new Color32(0xFF, 0xD0, 0x50, 255), Aimed = new Color32(0xFF, 0xE9, 0xB0, 255);
    // Starts at the top and runs clockwise
    private static readonly Vector2[] Path = { new(0f, Half), new(Half, Half), new(Half, -Half), new(-Half, -Half), new(-Half, Half), new(0f, Half) };

    private static Sprite dot;

    private ClientMatchSession session;
    private ClientScene scene;
    private readonly SpriteRenderer[] back = new SpriteRenderer[5], front = new SpriteRenderer[5];
    private SpriteRenderer ghost;

    public static void Create(ClientMatchSession session, ClientScene scene)
    {
        var marker = new GameObject("TargetMarker").AddComponent<TargetMarker>();
        marker.session = session;
        marker.scene = scene;
        for (int i = 0; i < 5; i++)
        {
            marker.back[i] = marker.Part("Back", Depth);
            marker.front[i] = marker.Part("Front", Depth - 0.01f);
        }
        marker.ghost = marker.Part("Ghost", 0f);
    }

    private SpriteRenderer Part(string name, float depth)
    {
        var sr = new GameObject(name).AddComponent<SpriteRenderer>();
        sr.transform.SetParent(transform, false);
        sr.transform.localPosition = Vector3.forward * depth;
        sr.sortingOrder = SortingOrder;
        sr.enabled = false;
        return sr;
    }

    private void LateUpdate()
    {
        if (session == null || scene == null) { Destroy(gameObject); return; } // the match is gone

        bool shown = session.isTargetLocked && scene.movableTilemap != null;
        Vector3Int cell = new Vector3Int(session.currentPreviewCell.x, session.currentPreviewCell.y, 0);
        if (shown) transform.position = scene.movableTilemap.GetCellCenterWorld(cell);

        bool clicked = session.TargetClickedAt >= 0f && TutorialContext.IsBoardOpen;
        float progress = clicked ? session.ConfirmProgress : 1f;
        Draw(back, shown ? 1f : 0f, 3.5f * Pixel, Dark);
        Draw(front, shown ? progress : 0f, 1.75f * Pixel, !clicked ? Aimed : progress < 1f ? Running : Ready);
        // The hover corners lie on top of the ring: hidden while the mouse rests on the aimed tile
        if (scene.hoverHighlight != null && scene.hoverHighlight.TryGetComponent(out SpriteRenderer corners))
            corners.enabled = !shown || scene.movableTilemap.WorldToCell(corners.transform.position) != cell;
        DrawGhost(shown && session.currentSkillId / 1000 == 1 && session.GetUnitDataAt(cell) == null);
    }

    // The first `progress` (0..1) of the way around the tile
    private static void Draw(SpriteRenderer[] parts, float progress, float width, Color color)
    {
        float left = progress * 8f * Half;
        for (int i = 0; i < parts.Length; i++)
        {
            Vector2 from = Path[i], way = Path[i + 1] - from;
            float length = Mathf.Min(left, way.magnitude);
            left -= length;
            parts[i].enabled = length > 0f;
            if (length <= 0f) continue;
            way = way.normalized;
            Vector2 middle = from + way * (length / 2f);
            parts[i].sprite = Dot();
            parts[i].color = color;
            parts[i].transform.localPosition = new Vector3(middle.x, middle.y, parts[i].transform.localPosition.z);
            parts[i].transform.localScale = new Vector3(Mathf.Abs(way.x) * length + width, Mathf.Abs(way.y) * length + width, 1f);
        }
    }

    private void DrawGhost(bool shown)
    {
        ClientUnit unit = shown ? scene.GetSceneUnitById(session.selectedUnitId) : null;
        SpriteRenderer body = unit != null && unit.UnitAnimator != null ? unit.UnitAnimator.GetComponent<SpriteRenderer>() : null;
        ghost.enabled = body != null;
        if (body == null) return;
        ghost.sprite = body.sprite; // it breathes along with the unit
        ghost.flipX = body.flipX;
        ghost.color = new Color(1f, 1f, 1f, 0.75f);
        ghost.transform.localScale = body.transform.lossyScale;
        UnitData data = session.GetUnitDataById(session.selectedUnitId);
        ghost.transform.position = body.transform.position + transform.position - scene.movableTilemap.GetCellCenterWorld(data.CurrentCell);
    }

    private static Sprite Dot()
    {
        if (dot != null) return dot;
        var texture = new Texture2D(1, 1) { filterMode = FilterMode.Point };
        texture.SetPixel(0, 0, Color.white);
        texture.Apply();
        return dot = Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
    }
}
