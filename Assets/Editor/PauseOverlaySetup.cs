using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// SRPG/Setup Pause Overlay — one click for the paused-instant overlay (EyesCanvasUI):
/// 1. Fixes import settings of Assets/UI_Asset/PausedSceneAssets (Point filter, no compression, grid slicing).
/// 2. In the open 5_ClientMatch scene, builds the missing children of EyesPanel (background layers, glows),
///    removes the old eye Animators and wires every EyesCanvasUI field.
/// Safe to re-run: existing objects are reused, and positions you've adjusted are kept (only new objects get a default spot).
/// </summary>
public static class PauseOverlaySetup
{
    const string Dir = "Assets/UI_Asset/PausedSceneAssets/";
    const string EyeSheet = Dir + "pactkeeper_eye_150.png";
    const string ClockSheet = Dir + "pactkeeper_clock_150.png";
    const string GlowPng = Dir + "pactkeeper_glow_150.png";
    const string VignettePng = Dir + "bg_vignette_480x270.png";
    const string HazePng = Dir + "bg_haze_left_240x270.png";
    const string DustSheet = Dir + "bg_dust_sheet_32x8.png";
    const string TickWav = "Assets/Prefabs/SoundEffects/pactkeeper_tick.wav";
    const string ClunkWav = "Assets/Prefabs/SoundEffects/pactkeeper_clunk.wav";

    [MenuItem("SRPG/Setup Pause Overlay")]
    public static void Run()
    {
        // ---- 1. Import settings ----
        ImportPixel(EyeSheet, 150, 150);
        ImportPixel(ClockSheet, 150, 150);
        ImportPixel(DustSheet, 8, 8);
        ImportPixel(GlowPng);
        ImportPixel(VignettePng);
        ImportPixel(HazePng);

        // ---- 2. Scene ----
        var ui = Object.FindAnyObjectByType<EyesCanvasUI>(FindObjectsInactive.Include);
        if (ui == null || ui.panelRoot == null)
        {
            EditorUtility.DisplayDialog("Setup Pause Overlay", "Open the 5_ClientMatch scene first (no EyesCanvasUI with a Panel Root found).", "OK");
            return;
        }

        Undo.RecordObject(ui, "Setup Pause Overlay");
        var panel = ui.panelRoot.transform;

        Sprite[] eyeFrames = LoadFrames(EyeSheet);
        Sprite[] clockFrames = LoadFrames(ClockSheet);
        Sprite glow = LoadFrames(GlowPng).FirstOrDefault();
        Sprite vignette = LoadFrames(VignettePng).FirstOrDefault();
        Sprite haze = LoadFrames(HazePng).FirstOrDefault();

        // Background layers, drawn first (behind everything): vignette tinted dark green, team hazes on each half
        var vig = GetOrCreateImage(panel, "BG_Vignette", out bool vigNew);
        vig.transform.SetSiblingIndex(0);
        vig.sprite = vignette;
        if (vigNew) { Stretch(vig.rectTransform, Vector2.zero, Vector2.one); vig.color = new Color(0.13f, 0.17f, 0.14f, 1f); }

        var hazeL = GetOrCreateImage(panel, "BG_HazeLeft", out bool hlNew);
        hazeL.transform.SetSiblingIndex(1);
        hazeL.sprite = haze;
        if (hlNew) { Stretch(hazeL.rectTransform, Vector2.zero, new Vector2(0.5f, 1f)); hazeL.color = new Color(0.3f, 0.5f, 1f, 0.35f); }

        var hazeR = GetOrCreateImage(panel, "BG_HazeRight", out bool hrNew);
        hazeR.transform.SetSiblingIndex(2);
        hazeR.sprite = haze;
        if (hrNew)
        {
            Stretch(hazeR.rectTransform, new Vector2(0.5f, 0f), Vector2.one);
            hazeR.rectTransform.localScale = new Vector3(-1f, 1f, 1f); // the haze art is the left half: mirror it
            hazeR.color = new Color(1f, 0.35f, 0.3f, 0.35f);
        }

        // Eyes: 600x600 = the 150px frames at exactly 4x. The old Animators would overwrite the sprite every frame: remove them.
        foreach (var eye in new[] { ui.leftEyeImage, ui.rightEyeImage })
        {
            if (eye == null) continue;
            var anim = eye.GetComponent<Animator>();
            if (anim != null) Undo.DestroyObjectImmediate(anim);
            Undo.RecordObject(eye.rectTransform, "Setup Pause Overlay");
            Undo.RecordObject(eye, "Setup Pause Overlay");
            SetCentred(eye.rectTransform, new Vector2(eye == ui.leftEyeImage ? -450f : 450f, -60f), 600f); // plan.png
            eye.preserveAspect = true;
            eye.raycastTarget = false;
            if (eyeFrames.Length > 0) eye.sprite = eyeFrames[eyeFrames.Length - 1];
        }

        // Glows sit right behind each eye, same spot, 1.5x bigger
        ui.leftGlow = MakeGlow(panel, "LeftGlow", ui.leftEyeImage, glow);
        ui.rightGlow = MakeGlow(panel, "RightGlow", ui.rightEyeImage, glow);

        // Clock: 600x600 (4x) like the eyes
        if (ui.clockImage != null)
        {
            Undo.RecordObject(ui.clockImage.rectTransform, "Setup Pause Overlay");
            Undo.RecordObject(ui.clockImage, "Setup Pause Overlay");
            SetCentred(ui.clockImage.rectTransform, Vector2.zero, 600f); // plan.png: phases 1-3 at centre
            ui.clockImage.preserveAspect = true;
            ui.clockImage.raycastTarget = false;
            if (clockFrames.Length > 0) ui.clockImage.sprite = clockFrames[0];
        }

        // Turn text under the eyes (x follows the deciding eye at runtime); y 400 clashed with the shrunken clock at (0, 370)
        if (ui.turnText != null) { Undo.RecordObject(ui.turnText.rectTransform, "Setup Pause Overlay"); ui.turnText.rectTransform.anchoredPosition = new Vector2(0f, -300f); }

        // Wire the component
        ui.clockShrinkScale = 0.5f; // plan.png: phase 4+ clock is 300x300…
        ui.clockRise = 370f;        // …at (0, 370)
        ui.eyeFrames = eyeFrames;
        if (clockFrames.Length > 1)
        {
            ui.clockFrames = clockFrames.Take(clockFrames.Length - 1).ToArray(); // running frames
            ui.clockStoppedFrame = clockFrames[clockFrames.Length - 1];          // last frame = grey "stopped" clock
        }
        ui.tickSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(TickWav);
        ui.clunkSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(ClunkWav);

        EditorUtility.SetDirty(ui);
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);

        Debug.Log($"[PauseOverlaySetup] Done: {eyeFrames.Length} eye frames, {clockFrames.Length} clock frames (last = stopped), " +
                  $"glow={(glow != null)}, vignette={(vignette != null)}, haze={(haze != null)}, tick={(ui.tickSfx != null)}, clunk={(ui.clunkSfx != null)}. Save the scene.");
    }

    // -------------------------------------------------------
    // Import
    // -------------------------------------------------------

    // Pixel-art sprite import; cellW/cellH > 0 slices a grid (left→right, top→bottom). Re-slices only when the grid is wrong.
    static void ImportPixel(string path, int cellW = 0, int cellH = 0)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) { Debug.LogWarning($"[PauseOverlaySetup] Missing {path}"); return; }

        ti.textureType = TextureImporterType.Sprite;
        ti.filterMode = FilterMode.Point;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.spriteImportMode = cellW > 0 ? SpriteImportMode.Multiple : SpriteImportMode.Single;
        ti.SaveAndReimport();

        if (cellW <= 0) return;

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(ti);
        dp.InitSpriteEditorDataProvider();

        ti.GetSourceTextureWidthAndHeight(out int w, out int h);
        int cols = w / cellW, rows = h / cellH;
        var existing = dp.GetSpriteRects();
        bool gridOk = existing.Length == cols * rows &&
                      existing.All(r => Mathf.RoundToInt(r.rect.width) == cellW && Mathf.RoundToInt(r.rect.height) == cellH);
        if (gridOk) return; // keep sprite IDs stable on re-runs

        string baseName = System.IO.Path.GetFileNameWithoutExtension(path);
        var rects = new List<SpriteRect>();
        for (int row = 0; row < rows; row++)
            for (int col = 0; col < cols; col++)
                rects.Add(new SpriteRect
                {
                    name = $"{baseName}_{rects.Count}",
                    rect = new Rect(col * cellW, h - (row + 1) * cellH, cellW, cellH), // texture y is bottom-up
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                    spriteID = GUID.Generate(),
                });

        dp.SetSpriteRects(rects.ToArray());
        var names = dp.GetDataProvider<ISpriteNameFileIdDataProvider>();
        names?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
        dp.Apply();
        ti.SaveAndReimport();
        Debug.Log($"[PauseOverlaySetup] Sliced {path} into {rects.Count} frames of {cellW}x{cellH}.");
    }

    // Sprites of a texture in slice order (name suffix _0, _1, …); a Single sprite comes back alone
    static Sprite[] LoadFrames(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name.Substring(i + 1), out int n) ? n : 0; })
            .ToArray();
    }

    // -------------------------------------------------------
    // Scene helpers
    // -------------------------------------------------------

    static Image GetOrCreateImage(Transform parent, string name, out bool created)
    {
        var t = parent.Find(name);
        created = t == null;
        if (created)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            Undo.RegisterCreatedObjectUndo(go, "Setup Pause Overlay");
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            t = go.transform;
        }
        var img = t.GetComponent<Image>();
        Undo.RecordObject(img, "Setup Pause Overlay");
        img.raycastTarget = false;
        return img;
    }

    static void SetCentred(RectTransform rt, Vector2 pos, float size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(size, size);
    }

    static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static Image MakeGlow(Transform panel, string name, Image eye, Sprite glow)
    {
        if (eye == null) return null;
        var img = GetOrCreateImage(panel, name, out bool created);
        img.sprite = glow;
        img.preserveAspect = true;
        img.transform.SetSiblingIndex(eye.transform.GetSiblingIndex()); // right behind its eye
        Undo.RecordObject(img.rectTransform, "Setup Pause Overlay");
        SetCentred(img.rectTransform, eye.rectTransform.anchoredPosition, 600f); // plan.png: glow = eye rect
        if (created) img.color = new Color(1f, 1f, 1f, 0f);
        img.gameObject.SetActive(false); // the sequence shows it
        return img;
    }
}
