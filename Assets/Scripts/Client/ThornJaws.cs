using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The Druid's attack: thorns sprout around every target as the tree grows, snap shut on the attacker's Hit marker
/// (full bloom), then turn yellow and crumble together with the leaves. Drawn by code, in front of and behind the unit.
/// </summary>
public static class ThornJaws
{
    // Seconds at 1x, counted from the Hit marker. They follow the tree in DruidAttack.anim, whose marker is at 3.65
    const float GrowTime = 1.55f;                      // from the stomp (2.10) to full bloom; shorter if the clip hits sooner
    const float SnapTime = 0.12f;                      // the jaws close this long before the hit
    const float YellowFrom = 0.95f, YellowTo = 1.25f;  // leaves turn at 4.63 - 4.88
    const float CrumbleFrom = 1.25f, End = 1.85f;      // and fall until 5.5
    const int BehindOrder = 9, FrontOrder = 12;        // bodies are 10, unit bars 11, an acting body 13
    const int Margin = 24;                             // room around the cells, in pixels

    static readonly Color32 Outline = new(10, 30, 16, 255), Crack = new(58, 44, 52, 255);
    static readonly Color32 Soil = new(84, 66, 44, 255), SoilLight = new(134, 106, 70, 255);
    static readonly Color32 Green = new(33, 112, 48, 255), GreenLight = new(66, 184, 84, 255), GreenPale = new(190, 240, 180, 255);
    static readonly Color32 Dry = new(92, 78, 34, 255), DryLight = new(132, 112, 48, 255), DryPale = new(178, 158, 92, 255);

    // Foot of each thorn from the cell's centre, its height, how far the tip leans in, and its turn in the sprouting order
    static readonly (float x, float height, float lean, float delay)[] Back = { (-7, 19, 4, 0.06f), (7, 19, -4, 0f) };
    static readonly (float x, float height, float lean, float delay)[] Front = { (-11, 16, 7, 0f), (-4, 8, 2, 0.08f), (4, 8, -2, 0.04f), (11, 16, -7, 0.06f) };

    /// <summary>Start it together with `attacker`.PlayToHit: it reads from there when the hit will be.</summary>
    public static IEnumerator Play(List<Vector3> cells, ClientUnit attacker)
    {
        yield return null; // PlayToHit has started the clip by now
        if (attacker == null) yield break;
        float t = -attacker.HitTime, grow = Mathf.Min(GrowTime, attacker.HitTime);
        while (t < -grow)
        {
            yield return null;
            t += Time.deltaTime * UnitAnimationSpeed.Multiplier;
        }

        const float Ppt = PixelCanvas.PixelsPerTile;
        Vector3 topLeft = new Vector3(cells.Min(c => c.x), cells.Max(c => c.y), 0f) + new Vector3(-Margin, Margin, 0f) / Ppt;
        int w = Mathf.CeilToInt((cells.Max(c => c.x) - topLeft.x) * Ppt) + Margin, h = Mathf.CeilToInt((topLeft.y - cells.Min(c => c.y)) * Ppt) + Margin;
        var behind = new PixelCanvas("ThornsBehind", topLeft, w, h, BehindOrder);
        var front = new PixelCanvas("ThornsFront", topLeft, w, h, FrontOrder);
        var centres = cells.OrderByDescending(c => c.y).Select(c => new Vector2(c.x - topLeft.x, topLeft.y - c.y) * Ppt).ToList(); // nearer rows on top

        for (; t < End; t += Time.deltaTime * UnitAnimationSpeed.Multiplier)
        {
            behind.Clear();
            front.Clear();
            foreach (Vector2 c in centres) Draw(behind, front, c, t, grow);
            float crumbled = Mathf.Clamp01((t - CrumbleFrom) / (End - CrumbleFrom));
            behind.Crumble(crumbled);
            front.Crumble(crumbled);
            behind.Show();
            front.Show();
            yield return null;
        }
        behind.Destroy();
        front.Destroy();
    }

    static void Draw(PixelCanvas behind, PixelCanvas front, Vector2 cell, float t, float grow)
    {
        float ground = cell.y + 7f;
        float grown = 1f + t / grow; // 0 = stomp, 1 = full bloom
        float shut = Mathf.Clamp01(1f + t / SnapTime);
        shut *= shut; // speeds up into the bite
        float bounce = t > 0f ? 0.12f * Mathf.Max(0f, 1f - t / 0.1f) : 0.12f * shut;
        float tremble = t < -SnapTime && t > -0.45f ? (Mathf.FloorToInt(t * 28f) % 2 == 0 ? 0.5f : -0.5f) : 0f;
        float dry = Mathf.Round(Mathf.SmoothStep(0f, 1f, (t - YellowFrom) / (YellowTo - YellowFrom)) * 4f) / 4f; // in steps, like the tree
        Color32 dark = Color32.Lerp(Green, Dry, dry), light = Color32.Lerp(GreenLight, DryLight, dry), pale = Color32.Lerp(GreenPale, DryPale, dry);

        // The ground splits open first
        float crack = 10f * Mathf.SmoothStep(0f, 1f, grown / 0.2f);
        for (float i = -Mathf.Round(crack); i <= crack; i++)
        {
            float y = ground + 2f + Mathf.Sin(i * 1.7f) * 0.8f;
            front.Set(cell.x + i, y, Crack);
            if (Mathf.Abs(i) < crack * 0.6f) front.Set(cell.x + i, y + 1f, Crack);
        }

        foreach (var (x, height, lean, delay) in Back)
            Thorn(behind, cell.x + x + tremble, ground - 4f, height, lean * Mathf.Lerp(-0.6f, 1f, shut), Height(delay));
        foreach (var (x, height, lean, delay) in Front)
        {
            float y = ground + (Mathf.Abs(x) < 6f ? 2f : 1f);
            Thorn(front, cell.x + x + tremble, y, height, lean * Mathf.Lerp(-0.6f, 1f, shut), Height(delay));
            Mound(cell.x + x, y + 1f, Mathf.RoundToInt(2f * Mathf.SmoothStep(0f, 1f, (grown - 0.12f - delay) / 0.15f)));
        }

        // Sprouts with the branches, rises with the leaves, then the last third comes at once with the bite
        float Height(float delay)
        {
            float p = grown - delay;
            return 0.4f * Mathf.SmoothStep(0f, 1f, (p - 0.2f) / 0.4f) + 0.25f * Mathf.SmoothStep(0f, 1f, (p - 0.6f) / 0.25f) + 0.35f * shut + bounce;
        }

        void Mound(float x, float y, int half)
        {
            if (half <= 0) return;
            for (int i = -half; i <= half; i++)
            {
                int top = Mathf.RoundToInt((1f - (float)(i * i) / (half * half)) * 2f);
                for (int j = 0; j <= top; j++) front.Set(x + i, y - j, j == top ? SoilLight : Soil);
                front.Set(x + i, y + 1f, Outline);
            }
        }

        // A curved, tapered thorn that slides up out of the ground at (x, y)
        void Thorn(PixelCanvas canvas, float x, float y, float height, float lean, float shown)
        {
            if (shown <= 0.02f) return;
            const float Width = 1.8f;
            float top = height * shown, buried = Mathf.Max(0f, 1f - shown);
            var rows = new List<(float x, float y, float half, float q)>();
            for (int i = 0; i <= Mathf.CeilToInt(height); i++)
            {
                float up = i - (height - top), q = Mathf.Min(1f, i / height);
                if (up < 0f) continue;
                rows.Add((x + lean * (Mathf.Pow(q, 2.2f) - Mathf.Pow(buried, 1.5f) * 0.5f), y - up, Width * Mathf.Pow(1f - q, 0.75f), q));
            }
            foreach (var (cx, cy, half, _) in rows)
                for (int i = Mathf.FloorToInt(cx - half - 1f); i <= Mathf.CeilToInt(cx + half + 1f); i++)
                {
                    if (Mathf.Abs(i - cx) <= half + 1.1f) canvas.Set(i, cy, Outline);
                    if (Mathf.Abs(i - cx) <= half + 0.3f) canvas.Set(i, cy - 1f, Outline);
                }
            foreach (var (cx, cy, half, q) in rows)
                for (int i = Mathf.FloorToInt(cx - half); i <= Mathf.CeilToInt(cx + half); i++)
                {
                    float d = i - cx;
                    if (Mathf.Abs(d) > half + 0.1f) continue;
                    bool lit = d < -half * 0.15f;
                    canvas.Set(i, cy, q > 0.9f || d <= -half + 0.9f ? pale : q < 0.12f ? (lit ? SoilLight : Soil) : lit ? light : dark);
                }
        }
    }
}
