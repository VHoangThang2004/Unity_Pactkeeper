using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Healing: two green ribbons wind up around the unit, in front of it and behind it; at t = 0 the health lands, a ring
/// opens at its feet and small crosses float up. Used by the Physician's heal and the Slayer's Hot Blooded.
/// </summary>
public static class HealRibbons
{
    // Seconds at 1x, counted from the moment the health lands
    public const float Lead = 0.35f;              // the ribbons start this long before
    public const float MainPart = 0.75f;          // the ribbons are gone; only a few crosses still float off
    const float End = 1.3f;
    const float ChargeFrom = -1.03f;              // sparks gather on the Physician's book
    const int BehindOrder = 9, FrontOrder = 14;   // over an acting body (13): the Physician can heal themselves
    const int Margin = 24;                        // room around the units, in pixels

    public static readonly Color Glow = new(0.72f, 1f, 0.78f);
    static readonly Color32 White = new(238, 255, 240, 255), Pale = new(170, 246, 188, 255);
    static readonly Color32 Green = new(84, 208, 122, 255), Outline = new(22, 84, 50, 255);

    /// <summary>With a `caster`: start it together with its PlayToHit, the health lands on the Hit marker. Without: it lands after Lead.</summary>
    public static IEnumerator Play(Vector3 unit, List<ClientUnit> units, ClientUnit caster = null)
    {
        float t = -Lead;
        Vector3 from = unit;
        if (caster != null)
        {
            yield return null; // PlayToHit has started the clip by now
            if (caster == null) yield break;
            t = -caster.HitTime;
            from = caster.transform.position;
        }

        const float Ppt = PixelCanvas.PixelsPerTile;
        Vector3 min = Vector3.Min(from, unit), max = Vector3.Max(from, unit);
        Vector3 topLeft = new Vector3(min.x, max.y, 0f) + new Vector3(-Margin, Margin, 0f) / Ppt;
        int w = Mathf.CeilToInt((max.x - min.x) * Ppt) + 2 * Margin, h = Mathf.CeilToInt((max.y - min.y) * Ppt) + 2 * Margin;
        var behind = new PixelCanvas("HealBehind", topLeft, w, h, BehindOrder);
        var front = new PixelCanvas("HealFront", topLeft, w, h, FrontOrder);
        Vector2 centre = Pixel(unit) + Vector2.down * 3f, source = Pixel(from);
        Vector2 Pixel(Vector3 p) => new Vector2(Mathf.Round((p.x - topLeft.x) * Ppt), Mathf.Round((topLeft.y - p.y) * Ppt));

        for (; t < End; t += Time.deltaTime * UnitAnimationSpeed.Multiplier)
        {
            behind.Clear();
            front.Clear();
            Ring(behind, front, centre, t);
            for (int ribbon = 0; ribbon < 2; ribbon++) Ribbon(behind, front, centre, ribbon * Mathf.PI, t);
            for (int i = 0; i < 5; i++) Cross(i % 2 == 0 ? front : behind, centre, i, t);
            if (caster != null) TriageClock.BookSparks(front, source + TriageClock.BookOffset(caster), t, ChargeFrom, -Lead, White, Green);
            front.ClearBars(units);
            behind.Show();
            front.Show();
            yield return null;
        }
        behind.Destroy();
        front.Destroy();
    }

    // Two turns from the feet to above the head, narrowing. Its light head runs ahead, the tail follows
    static void Ribbon(PixelCanvas behind, PixelCanvas front, Vector2 unit, float turn, float t)
    {
        for (int i = 0; i < 110; i++)
        {
            float up = (t + Lead) / 0.75f - i * 0.0045f;
            if (up < 0f || up > 1f) continue;
            float angle = up * Mathf.PI * 4f + turn, x = unit.x + Mathf.Cos(angle) * Mathf.Lerp(12f, 8f, up);
            float y = Mathf.Lerp(unit.y + 7f, unit.y - 18f, up) + Mathf.Sin(angle) * 2.6f;
            PixelCanvas canvas = Mathf.Sin(angle) > 0f ? front : behind;
            int thick = i < 70 ? 3 : 2;
            for (int q = 0; q < thick; q++)
                canvas.Set(x, y + q, q == 0 ? (i < 25 ? White : Pale) : q == thick - 1 ? Outline : Green);
        }
    }

    static void Ring(PixelCanvas behind, PixelCanvas front, Vector2 unit, float t)
    {
        if (t < 0f || t > 0.4f) return;
        float open = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.35f), 2f), r = Mathf.Lerp(5f, 12.5f, open);
        byte alpha = (byte)(255f * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.15f) / 0.25f)));
        Color32 light = Pale, dark = Outline;
        light.a = dark.a = alpha;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < 100; i++)
            {
                float a = i / 100f * 2f * Mathf.PI;
                (Mathf.Sin(a) > 0f ? front : behind).Set(unit.x + Mathf.Cos(a) * r, unit.y + 6f + Mathf.Sin(a) * r * 0.27f + 1 - pass, pass == 0 ? dark : light);
            }
    }

    static void Cross(PixelCanvas canvas, Vector2 unit, int i, float t)
    {
        float life = (t - 0.3f - i * 0.07f) / 0.7f;
        if (life < 0f || life >= 1f) return;
        float x = unit.x - 11f + i * 9 % 23 + Mathf.Round(Mathf.Sin(life * 4f + i)), y = Mathf.Round(unit.y + 5f - life * 20f - i % 3 * 2);
        if (life >= 0.8f) { canvas.Set(x, y, White); return; } // a last twinkle

        int arm = life < 0.12f || life > 0.65f ? 1 : 2;
        for (int pass = 0; pass < 2; pass++) // outline first
            for (int q = -arm; q <= arm; q++)
            {
                if (pass == 1) { canvas.Set(x + q, y, Pale); canvas.Set(x, y + q, Pale); continue; }
                canvas.Set(x + q, y + 1f, Outline); canvas.Set(x + q, y - 1f, Outline);
                canvas.Set(x + 1f, y + q, Outline); canvas.Set(x - 1f, y + q, Outline);
            }
        foreach (int end in new[] { -arm - 1, arm + 1 }) { canvas.Set(x + end, y, Outline); canvas.Set(x, y + end, Outline); }
        canvas.Set(x, y, White);
    }
}
