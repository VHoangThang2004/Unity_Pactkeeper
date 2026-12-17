using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// SRPG/Upgrade Unit Prefabs — replaces the old aura (a canvas with a static picture) with a UnitAuraOutline
/// under the body sprite, keeping each unit's aura colour. Safe to re-run: upgraded prefabs are skipped.
/// </summary>
public static class UnitPrefabUpgrade
{
    const string UnitsFolder = "Assets/Prefabs/Units";
    const string MaterialPath = UnitsFolder + "/UnitAuraOutline.mat";
    const string ShaderName = "Pactkeeper/Unit/AuraOutline";

    [MenuItem("SRPG/Upgrade Unit Prefabs")]
    public static void UpgradeAll()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null) { Debug.LogError($"[UnitUpgrade] Shader '{ShaderName}' not found."); return; }
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        var log = new StringBuilder("[UnitUpgrade] unit | result\n");
        int done = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { UnitsFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var unit = root.GetComponent<ClientUnit>();
                if (unit == null) continue;

                if (UpgradeAura(unit, material, out string row))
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
        AssetDatabase.SaveAssets();
        Debug.Log(log.ToString());
        Debug.Log($"[UnitUpgrade] Upgraded {done} unit prefab(s).");
    }

    static bool UpgradeAura(ClientUnit unit, Material material, out string row)
    {
        GameObject old = unit.UnitAura;
        if (old != null && old.GetComponent<UnitAuraOutline>() != null) { row = "aura already upgraded"; return false; }

        SpriteRenderer body = unit.UnitAnimator != null ? unit.UnitAnimator.GetComponent<SpriteRenderer>() : null;
        if (body == null) { row = "skipped: no body sprite"; return false; }

        // Old layout: Canvas > Mask (unit picture) > UnitImg (the coloured layer) — the colour is on the image that isn't a mask
        Color color = Color.red;
        if (old != null)
        {
            foreach (var image in old.GetComponentsInChildren<Image>(true))
                if (image.GetComponent<Mask>() == null) { color = image.color; break; }
            Object.DestroyImmediate(old);
        }
        color.a = 1f; // the pulse handles the fading

        var go = new GameObject("UnitAura");
        go.layer = body.gameObject.layer;
        go.transform.SetParent(body.transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = body.sprite;
        sr.sharedMaterial = material;
        sr.color = color;
        sr.sortingLayerID = body.sortingLayerID;
        sr.sortingOrder = body.sortingOrder - 1;
        go.AddComponent<UnitAuraOutline>();
        go.SetActive(false);

        unit.UnitAura = go;
        row = $"new aura, colour #{ColorUtility.ToHtmlStringRGB(color)}";
        return true;
    }
}
