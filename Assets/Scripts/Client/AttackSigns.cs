using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A small see-through "!" in the middle of every tile a waiting attack is aimed at. The whole board shares one beat:
/// all my team's signs, all the enemy's signs, a pause. At most one per team and tile: who attacks is in the battle log.
/// There is one for the whole board and it reads the battle log every frame, so nobody needs to call it.
/// </summary>
public class AttackSigns : MonoBehaviour
{
    private const float Beat = 0.7f;
    private const float Opacity = 0.6f;
    private const float PixelsPerUnit = 24.5f; // 14 pixels = 0.57 of a tile
    private const int SortingOrder = 10;       // like the unit bodies (Depth puts it in front), so the HP bars (11) stay on top
    private const float Depth = -0.04f;
    private static readonly Color Mine = new Color32(0x4D, 0xB4, 0xFF, 255), Enemy = new Color32(0xFF, 0x5A, 0x48, 255);

    private static Sprite mySign, enemySign;

    private ClientMatchSession session;
    private ClientScene scene;
    private readonly List<SpriteRenderer> signs = new();

    public static void Create(ClientMatchSession session, ClientScene scene)
    {
        var made = new GameObject("AttackSigns").AddComponent<AttackSigns>();
        made.session = session;
        made.scene = scene;
    }

    /// <summary>The tiles one side aims at right now.</summary>
    public static HashSet<Vector3Int> Targeted(BattleLog log, bool mine)
    {
        var cells = new HashSet<Vector3Int>();
        foreach (BattleLog.Row row in log.Rows)
            if (row.Waiting && row.Actor.Mine == mine) cells.UnionWith(log.AimedCells(row));
        return cells;
    }

    private void LateUpdate()
    {
        if (session == null || scene == null) { Destroy(gameObject); return; } // the match is gone

        float time = Time.time / Beat % 3f, part = time % 1f;
        int turn = (int)time; // 0 = mine, 1 = the enemy's, 2 = pause
        int used = 0;
        bool replaying = session.SyncState == SyncStateValue.Resolving; // look at what happens, not at what is planned
        if (turn < 2 && !replaying && session.BattleLog != null && scene.movableTilemap != null)
        {
            Sprite sprite = turn == 0 ? mySign ??= Sign(Mine) : enemySign ??= Sign(Enemy);
            var color = new Color(1f, 1f, 1f, Opacity * Mathf.Min(1f, part / 0.25f, (1f - part) / 0.3f));
            foreach (Vector3Int cell in Targeted(session.BattleLog, turn == 0))
            {
                if (used == signs.Count) signs.Add(NewSign());
                SpriteRenderer sr = signs[used++];
                sr.enabled = true;
                sr.sprite = sprite;
                sr.color = color;
                sr.transform.position = scene.movableTilemap.GetCellCenterWorld(cell) + new Vector3(0f, 0.1f, Depth);
            }
        }
        for (int i = used; i < signs.Count; i++) signs[i].enabled = false;
    }

    private SpriteRenderer NewSign()
    {
        var sr = new GameObject("Sign").AddComponent<SpriteRenderer>();
        sr.transform.SetParent(transform, false);
        sr.sortingOrder = SortingOrder;
        return sr;
    }

    private static Sprite Sign(Color team)
    {
        string[] art = // o = outline, # = team colour, w = white
        {
            "......oo......",
            ".....o##o.....",
            ".....o##o.....",
            "....o####o....",
            "....o#ww#o....",
            "...o##ww##o...",
            "...o##ww##o...",
            "..o###ww###o..",
            "..o########o..",
            ".o####ww####o.",
            ".o##########o.",
            "oooooooooooooo",
        };
        int w = art[0].Length, h = art.Length;
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = art[h - 1 - y][x];
                texture.SetPixel(x, y, c == '#' ? team : c == 'w' ? Color.white : c == 'o' ? new Color32(26, 10, 12, 255) : Color.clear);
            }
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), PixelsPerUnit);
    }
}
