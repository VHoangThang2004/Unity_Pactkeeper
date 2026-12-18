using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Shows above a unit which statuses it just gained and lost, as small icons. Gained: fades in and out again.
/// Lost: fades in, then vanishes like a dying unit, its pixels flashing white from top to bottom and rising as dust.
/// Changed (Anger into Fury): fades in, the same white flash turns it into the new one, which fades out.
/// One after the other for the whole board, so the eye can follow.
/// </summary>
public class EffectTags
{
    // Seconds at 1x
    const float GainedTime = 1f, LostTime = 1.2f, ChangedTime = 1.25f;
    const float Step = 0.25f;                            // the next one starts this long after the last
    const int MaxShown = 5;                              // all that can overlap: ChangedTime / Step
    const float FadeIn = 0.2f, FadeOut = 0.35f;
    const float ChangeFrom = 0.3f, Sweep = 0.35f, White = 0.08f, Dust = 0.34f;
    const float Opacity = 0.8f;

    const int IconSize = 16, Spacing = 18, Margin = 10;  // pixels
    const int Height = 26;                               // the icons' centre above the unit's
    const int Order = 26;                                // over units and bars, under damage numbers

    private static readonly Dictionary<Sprite, Color32[]> art = new();

    private class Tag
    {
        public ClientUnit unit;
        public Color32[] from, to; // gained: no from, lost: no to
        public int row;
        public Vector3 offset;
        public float start;
        public PixelCanvas canvas;
    }

    private readonly List<Tag> tags = new(); // playing and waiting, in order
    private float clock, nextStart;

    public bool Playing => tags.Count > 0;

    /// <summary>Puts a unit's changes at the end of the queue.</summary>
    public void Add(ClientUnit unit, List<(Sprite from, Sprite to)> changes)
    {
        int row = 0; // above the ones this unit is still showing
        while (tags.Exists(t => t.unit == unit && t.row == row)) row++;

        int width = Mathf.Min(changes.Count, MaxShown) * Spacing - (Spacing - IconSize);
        for (int i = 0; i < changes.Count; i++)
        {
            float start = Mathf.Max(clock, nextStart);
            nextStart = start + Step;
            int slot = i % MaxShown; // the sixth takes the first one's place, which is free again by then
            tags.Add(new Tag
            {
                unit = unit, from = Pixels(changes[i].from), to = Pixels(changes[i].to), row = row, start = start,
                offset = new Vector3(slot * Spacing - width / 2 - Margin, Height + row * Spacing + IconSize / 2 + Margin) / PixelCanvas.PixelsPerTile,
            });
        }
    }

    /// <summary>Call every frame.</summary>
    public void Tick(float deltaTime)
    {
        clock += deltaTime * UnitAnimationSpeed.Multiplier;
        for (int i = 0; i < tags.Count; i++)
        {
            Tag tag = tags[i];
            float t = clock - tag.start;
            if (tag.unit == null || t >= Life(tag.from, tag.to))
            {
                tag.canvas?.Destroy();
                tags.RemoveAt(i--);
                continue;
            }
            if (t < 0f) continue;

            Vector3 position = tag.unit.transform.position + tag.offset; // it may still be walking
            tag.canvas ??= new PixelCanvas("EffectTag", position, IconSize + 2 * Margin, IconSize + 2 * Margin, Order);
            tag.canvas.MoveTo(position);
            tag.canvas.Clear();
            Draw(tag.canvas, tag.from, tag.to, t);
            tag.canvas.Show();
        }
    }

    static void Draw(PixelCanvas canvas, Color32[] from, Color32[] to, float t)
    {
        float fade = Opacity * Mathf.Clamp01(t / FadeIn);
        if (to != null) fade *= Mathf.Clamp01((Life(from, to) - t) / FadeOut);
        Color32 dust = to == null ? DustColour(from) : default;

        for (int y = 0; y < IconSize; y++)
            for (int x = 0; x < IconSize; x++)
            {
                int i = y * IconSize + x;
                bool wasSolid = from != null && from[i].a >= 128, isSolid = to != null && to[i].a >= 128;
                // A white line runs down the old icon; behind it is the new one, or only dust
                float passed = from == null ? White : t - ChangeFrom - Sweep * y / IconSize - Noise(x, y, 1) * 0.07f;
                if (passed < 0f)
                {
                    if (wasSolid) canvas.Set(Margin + x, Margin + y, Faded(from[i], fade));
                }
                else if (passed < White)
                {
                    if (wasSolid || isSolid) canvas.Set(Margin + x, Margin + y, Faded(new Color32(255, 255, 255, 255), Opacity));
                }
                else if (to != null)
                {
                    if (isSolid) canvas.Set(Margin + x, Margin + y, Faded(to[i], fade));
                }
                else if (wasSolid)
                {
                    float life = (passed - White) / Dust;
                    if (life > 1f || Noise(x, y, 2) < 0.3f + life * 0.65f) continue; // thins out as it rises
                    canvas.Set(Margin + x + Mathf.Round((Noise(x, y, 3) - 0.5f) * 5f * life),
                               Margin + y - Mathf.Round(life * (4f + Noise(x, y, 4) * 5f)), Faded(dust, Opacity));
                }
            }
    }

    static float Life(Color32[] from, Color32[] to) => from == null ? GainedTime : to == null ? LostTime : ChangedTime;

    static Color32 Faded(Color32 color, float opacity) => new(color.r, color.g, color.b, (byte)(255f * opacity));

    public static float Noise(int x, int y, int seed) => Mathf.Repeat(Mathf.Sin(x * 12.9898f + y * 78.233f + seed * 37.719f) * 43758.547f, 1f);

    // The average of the icon's colourful pixels (of all of them if it is grey, like Iron Body)
    static Color32 DustColour(Color32[] icon)
    {
        var solid = icon.Where(p => p.a >= 128).ToList();
        var vivid = solid.Where(p => Mathf.Max(p.r, p.g, p.b) - Mathf.Min(p.r, p.g, p.b) > 60).ToList();
        if (vivid.Count < solid.Count / 5) vivid = solid;
        return new Color32((byte)vivid.Average(p => p.r), (byte)vivid.Average(p => p.g), (byte)vivid.Average(p => p.b), 255);
    }

    // The icon's pixels, top row first. Copied through the graphics card, because icon textures can't be read directly
    static Color32[] Pixels(Sprite icon)
    {
        if (icon == null) return null;
        if (art.TryGetValue(icon, out var pixels)) return pixels;

        var rt = RenderTexture.GetTemporary(icon.texture.width, icon.texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(icon.texture, rt);
        var before = RenderTexture.active;
        RenderTexture.active = rt;
        var copy = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(icon.rect.x, icon.rect.y, IconSize, IconSize), 0, 0, false);
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(rt);

        var bottomUp = copy.GetPixels32();
        Object.Destroy(copy);
        pixels = new Color32[bottomUp.Length];
        for (int y = 0; y < IconSize; y++)
            System.Array.Copy(bottomUp, (IconSize - 1 - y) * IconSize, pixels, y * IconSize, IconSize);
        return art[icon] = pixels;
    }
}
