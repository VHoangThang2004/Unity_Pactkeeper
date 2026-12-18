using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A see-through picture on the board that code draws on pixel by pixel, for effects that change shape every frame
/// (vines). Its pixels are the size of the unit art's. x goes right and y goes DOWN, in pixels from the top left corner.
/// </summary>
public class PixelCanvas
{
    public const float PixelsPerTile = 26f;

    readonly int width, height;
    readonly Color32[] pixels;
    readonly Texture2D texture;
    readonly Sprite sprite;
    readonly GameObject go;

    public PixelCanvas(string name, Vector3 topLeft, int width, int height, int sortingOrder)
    {
        this.width = width;
        this.height = height;
        pixels = new Color32[width * height];
        texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0f, 1f), PixelsPerTile, 0, SpriteMeshType.FullRect);
        go = new GameObject(name);
        go.transform.position = topLeft;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = sortingOrder;
        Show();
    }

    public void MoveTo(Vector3 topLeft) => go.transform.position = topLeft;

    public void Clear() => System.Array.Clear(pixels, 0, pixels.Length);

    public void Set(float x, float y, Color32 color)
    {
        int i = Mathf.FloorToInt(x + 0.5f), j = Mathf.FloorToInt(y + 0.5f);
        if (i >= 0 && j >= 0 && i < width && j < height) pixels[(height - 1 - j) * width + i] = color;
    }

    public void Dot(float x, float y, float radius, Color32 color)
    {
        for (int j = Mathf.FloorToInt(y - radius); j <= Mathf.CeilToInt(y + radius); j++)
            for (int i = Mathf.FloorToInt(x - radius); i <= Mathf.CeilToInt(x + radius); i++)
                if ((i - x) * (i - x) + (j - y) * (j - y) <= radius * radius) Set(i, j, color);
    }

    /// <summary>One bright pixel, or a small star.</summary>
    public void Spark(float x, float y, bool big, Color32 core, Color32 glow)
    {
        Set(x, y, core);
        if (!big) return;
        Set(x + 1f, y, glow); Set(x - 1f, y, glow);
        Set(x, y + 1f, glow); Set(x, y - 1f, glow);
    }

    /// <summary>Wipes the place of every unit's HP bars, so what crosses them passes behind.</summary>
    public void ClearBars(List<ClientUnit> units)
    {
        foreach (ClientUnit unit in units)
        {
            if (unit == null) continue;
            Vector3 p = (unit.transform.position - go.transform.position) * PixelsPerTile;
            for (int y = 6; y <= 13; y++)
                for (int x = -13; x <= 13; x++) Set(Mathf.Round(p.x) + x, Mathf.Round(-p.y) + y, default);
        }
    }

    /// <summary>Lets what was drawn fall apart, pixel by pixel: 0 = whole, 1 = all gone.</summary>
    public void Crumble(float amount)
    {
        if (amount <= 0f) return;
        for (int y = 0; y < height; y++) // from the bottom row up, so a falling pixel is never picked up twice
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (pixels[i].a == 0) continue;
                float loose = amount * 1.3f - Mathf.Repeat(Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.547f, 1f); // each pixel has its own moment
                if (loose <= 0f) continue;
                int landing = y - Mathf.RoundToInt(loose * 20f);
                if (loose < 0.3f && landing >= 0) pixels[landing * width + x] = pixels[i];
                pixels[i] = default;
            }
    }

    /// <summary>Puts what was drawn on screen.</summary>
    public void Show()
    {
        texture.SetPixels32(pixels);
        texture.Apply(false);
    }

    public void Destroy()
    {
        Object.Destroy(go);
        Object.Destroy(sprite);
        Object.Destroy(texture);
    }
}
