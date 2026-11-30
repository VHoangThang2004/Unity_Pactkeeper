using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// SRPG/Normalize Unit Prefabs — bakes consistent size + alignment into every unit prefab:
/// same visible height, feet on one baseline, art centred on x = 0 (so mirroring for enemies is clean).
/// Measures the real opaque pixels of every frame (union, so animation never jitters) instead of trusting
/// PPU / hand offsets. Texture import settings are untouched. Safe to re-run (idempotent).
/// </summary>
public static class UnitPrefabNormalizer
{
    // Tunables (world units; a tile is 1×1, the unit root sits on the tile centre)
    const float RootScale = 0.8f;     // uniform root scale for every unit (bars / VFX children scale with it)
    const float TargetHeight = 0.8f;  // visible art height
    const float MaxWidth = 0.95f;     // wide units are capped so they never spill past the tile
    const float BaselineY = -0.4f;    // feet line relative to the tile centre
    const float AlphaCutoff = 0.1f;

    const string UnitsFolder = "Assets/Prefabs/Units";

    [MenuItem("SRPG/Normalize Unit Prefabs")]
    public static void NormalizeAll()
    {
        var log = new StringBuilder("[UnitNormalizer] unit | rootScale old→new | body scale old→new | body pos old→new | aura scale×\n");
        int done = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { UnitsFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var unit = root.GetComponent<ClientUnit>();
                if (unit == null) continue;

                if (Normalize(root, unit, out string row))
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    done++;
                }
                log.AppendLine($"{root.name} | {row}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        Debug.Log(log.ToString());
        Debug.Log($"[UnitNormalizer] Normalized {done} unit prefab(s).");
    }

    static bool Normalize(GameObject root, ClientUnit unit, out string row)
    {
        row = "skipped";
        SpriteRenderer sr = unit.UnitAnimator != null ? unit.UnitAnimator.GetComponent<SpriteRenderer>() : null;
        if (sr == null) sr = root.GetComponentInChildren<SpriteRenderer>(true);
        if (sr == null || sr.sprite == null) { row = "skipped: no body sprite"; return false; }

        Transform body = sr.transform;
        if (body == root.transform) { row = "skipped: body sprite is on the root"; return false; }

        if (!MeasureOpaqueBounds(sr.sprite, out Rect px))
        {
            row = "skipped: no opaque pixels";
            return false;
        }

        float ppu = sr.sprite.pixelsPerUnit;
        Transform rt = root.transform;
        float oldRoot = rt.localScale.x;
        float oldK = Mathf.Abs(body.localScale.x);
        Vector3 oldPos = body.localPosition;
        float oldWorldPerPx = oldRoot * oldK / ppu;

        // World size of one pixel so the art is TargetHeight tall (capped by width)
        float s = Mathf.Min(TargetHeight / px.height, MaxWidth / px.width);
        float k = s * ppu / RootScale; // body local scale

        // Root-local position: centre the art on x = 0, feet on the baseline
        float x = -k * px.center.x / ppu;
        float y = BaselineY / RootScale - k * px.yMin / ppu;

        rt.localScale = new Vector3(RootScale, RootScale, 1f);
        body.localScale = new Vector3(k, k, 1f);
        body.localPosition = new Vector3(x, y, oldPos.z);

        if (unit.hoverUnit != null)
        {
            var h = unit.hoverUnit.transform;
            h.localPosition = new Vector3(0f, h.localPosition.y, h.localPosition.z);
        }

        // Aura: keep it around the art's visible centre, and resize it by the same factor the art changed by
        float auraRatio = oldWorldPerPx > 0f ? s / oldWorldPerPx : 1f;
        if (unit.UnitAura != null)
        {
            var a = unit.UnitAura.transform;
            float artCenterY = y + k * px.center.y / ppu;
            a.localPosition = new Vector3(0f, artCenterY, a.localPosition.z);
            a.localScale = new Vector3(Mathf.Abs(a.localScale.x) * auraRatio, a.localScale.y * auraRatio, a.localScale.z);
        }

        row = $"{oldRoot:0.##}→{RootScale:0.##} | {oldK:0.###}→{k:0.###} | ({oldPos.x:0.###},{oldPos.y:0.###})→({x:0.###},{y:0.###}) | ×{auraRatio:0.###}";
        return true;
    }

    /// Union of opaque pixel bounds over every sprite in the body sprite's texture, in pixels relative to the pivot.
    static bool MeasureOpaqueBounds(Sprite reference, out Rect bounds)
    {
        bounds = default;
        Texture2D tex = reference.texture;
        Color32[] pixels = ReadPixels(tex);
        if (pixels == null) return false;

        var sprites = new List<Sprite>();
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(tex)))
            if (o is Sprite sp) sprites.Add(sp);
        if (sprites.Count == 0) sprites.Add(reference);

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        byte cutoff = (byte)(AlphaCutoff * 255f);

        foreach (Sprite sp in sprites)
        {
            Rect r = sp.rect;
            int x0 = (int)r.x, y0 = (int)r.y, w = (int)r.width, h = (int)r.height;
            for (int py = 0; py < h; py++)
                for (int pxl = 0; pxl < w; pxl++)
                {
                    if (pixels[(y0 + py) * tex.width + (x0 + pxl)].a <= cutoff) continue;
                    float lx = pxl - sp.pivot.x, ly = py - sp.pivot.y;
                    if (lx < minX) minX = lx;
                    if (ly < minY) minY = ly;
                    if (lx + 1 > maxX) maxX = lx + 1;
                    if (ly + 1 > maxY) maxY = ly + 1;
                }
        }

        if (minX == float.MaxValue) return false;
        bounds = Rect.MinMaxRect(minX, minY, maxX, maxY);
        return true;
    }

    // Reads any texture (even non-readable) by blitting it through a temporary RenderTexture
    static Color32[] ReadPixels(Texture2D tex)
    {
        RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        RenderTexture prev = RenderTexture.active;
        try
        {
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            copy.Apply();
            Color32[] result = copy.GetPixels32();
            Object.DestroyImmediate(copy);
            return result;
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
        }
    }
}
