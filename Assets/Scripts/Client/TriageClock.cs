using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Triage: a clock of light behind the ally winds backwards once. Its hand knocks off one mark per step the ally still had,
/// they fly into the Physician's book, and the hand reaches the top on the cast's Hit marker: nothing left to wait for.
/// Drawn by code, in front of and behind the unit, never over its HP bars.
/// </summary>
public static class TriageClock
{
    // Seconds at 1x, counted from the Hit marker
    const float Open = -1f, OpenTime = 0.2f, Wind = -0.8f, FadeFrom = 0.4f, End = 0.75f;
    const float FlyTime = 0.38f;                  // of a mark, from the clock to the book
    const float ChargeFrom = -1.03f;              // sparks gather on the book
    const int Radius = 13;
    const int BehindOrder = 9, FrontOrder = 12;   // bodies are 10, unit bars 11, an acting body 13
    const int Margin = 28;                        // room around the two units, in pixels
    const float DialUp = 8f;                      // the dial's centre, in pixels over the tile's centre
    const float Floor = 5f;                     // the ally's bars start below this (pixels under the tile centre)

    static readonly Color32 White = new(255, 252, 232, 255), Pale = new(255, 236, 168, 255);
    static readonly Color32 Gold = new(255, 208, 80, 255), Outline = new(150, 96, 34, 255);

    /// <summary>Start it together with `caster`.PlayToHit: it reads from there when the hit will be.</summary>
    public static IEnumerator Play(Vector3 ally, int steps, ClientUnit caster, List<ClientUnit> units)
    {
        yield return null; // PlayToHit has started the clip by now
        if (caster == null) yield break;

        const float Ppt = PixelCanvas.PixelsPerTile;
        Vector3 from = caster.transform.position, min = Vector3.Min(from, ally), max = Vector3.Max(from, ally);
        Vector3 topLeft = new Vector3(min.x, max.y, 0f) + new Vector3(-Margin, Margin, 0f) / Ppt;
        int w = Mathf.CeilToInt((max.x - min.x) * Ppt) + 2 * Margin, h = Mathf.CeilToInt((max.y - min.y) * Ppt) + 2 * Margin;
        var behind = new PixelCanvas("TriageBehind", topLeft, w, h, BehindOrder);
        var front = new PixelCanvas("TriageFront", topLeft, w, h, FrontOrder);
        Vector2 unit = Pixel(ally), book = Pixel(from) + BookOffset(caster);
        Vector2 Pixel(Vector3 p) => new Vector2(Mathf.Round((p.x - topLeft.x) * Ppt), Mathf.Round((topLeft.y - p.y) * Ppt));

        for (float t = -caster.HitTime; t < End; t += Time.deltaTime * UnitAnimationSpeed.Multiplier)
        {
            behind.Clear();
            front.Clear();
            Clock(behind, front, unit, t);
            Marks(front, unit, book, steps, t);
            BookSparks(front, book, t, ChargeFrom, 0.1f, White, Gold);
            front.ClearBars(units);
            behind.Show();
            front.Show();
            yield return null;
        }
        behind.Destroy();
        front.Destroy();
    }

    static void Clock(PixelCanvas behind, PixelCanvas front, Vector2 unit, float t)
    {
        if (t < Open) return;
        float x = unit.x, y = unit.y - DialUp;
        float open = Opened(t), r = Radius * open, fade = 1f - Mathf.SmoothStep(0f, 1f, (t - FadeFrom) / (End - FadeFrom));
        float turned = Mathf.SmoothStep(0f, 1f, (t - Wind) / -Wind), hand = Angle(turned);

        // The dial. Light trails behind the hand, so the eye sees which way it goes
        for (int j = -Radius; j <= Radius; j++)
            for (int i = -Radius; i <= Radius; i++)
            {
                if (i * i + j * j >= (r - 0.5f) * (r - 0.5f)) continue;
                float glow = 0f;
                if (t >= 0f) glow = 1f - t / 0.2f; // all of it lights up on the hit
                else if (turned > 0f)
                {
                    float behindHand = Mathf.Repeat(Mathf.Atan2(j, i) - hand, 2f * Mathf.PI);
                    if (behindHand < turned * 2f * Mathf.PI) glow = 1f - behindHand / 1.5f;
                }
                glow = Mathf.Clamp01(glow);
                behind.Set(x + i, y + j, Alpha(glow > 0f ? White : Pale, (70f + 150f * glow) * fade));
            }
        Circle(behind, x, y, r + 1f, Alpha(Outline, 255f * fade));
        Circle(behind, x, y, r, Alpha(t >= 0f && t < 0.12f ? White : Pale, 255f * fade));

        if (t < 0.12f)
        {
            Vector2 dir = new Vector2(Mathf.Cos(hand), Mathf.Sin(hand));
            for (int pass = 0; pass < 2; pass++)
                for (float q = 0f; q <= (Radius - 2.5f) * open; q += 0.5f)
                {
                    float hx = x + dir.x * q, hy = y + dir.y * q;
                    if (pass == 1) { front.Set(hx, hy, White); continue; }
                    front.Set(hx + 1f, hy, Outline); front.Set(hx - 1f, hy, Outline);
                    front.Set(hx, hy + 1f, Outline); front.Set(hx, hy - 1f, Outline);
                }
        }
        if (t >= 0f && t < 0.16f) Circle(front, x, y, Radius + 1.5f + t * 18f, White, lowest: unit.y + Floor);
    }

    // One per step, evenly around the dial. Each leaves when the hand passes it
    static void Marks(PixelCanvas front, Vector2 unit, Vector2 book, int steps, float t)
    {
        for (int i = 0; i < steps; i++)
        {
            float place = (i + 0.5f) / steps, angle = Angle(place);
            Vector2 home = new Vector2(unit.x + Mathf.Cos(angle) * (Radius - 0.5f), unit.y - DialUp + Mathf.Sin(angle) * (Radius - 0.5f));
            float leaves = Wind - Wind * (0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * place) / 3f)); // when the hand's SmoothStep gets there
            float flown = (t - leaves) / FlyTime;
            if (flown < 0f)
            {
                if (Opened(t) < 1f) continue;
                front.Set(home.x - 0.5f, home.y - 0.5f, White); front.Set(home.x + 0.5f, home.y - 0.5f, Gold);
                front.Set(home.x - 0.5f, home.y + 0.5f, Gold); front.Set(home.x + 0.5f, home.y + 0.5f, Gold);
            }
            else if (flown < 1f)
            {
                if (flown > 0.16f) Trail(flown - 0.16f);
                if (flown > 0.08f) Trail(flown - 0.08f);
                Vector2 p = Path(flown);
                front.Spark(p.x, p.y, big: true, White, Gold);
            }

            void Trail(float at) { Vector2 p = Path(at); front.Set(p.x, p.y, Alpha(Gold, 170f)); }
            Vector2 Path(float at) => Vector2.Lerp(home, book, Mathf.SmoothStep(0f, 1f, at)) + Vector2.down * (Mathf.Sin(at * Mathf.PI) * 8f);
        }
    }

    /// <summary>Where the Physician holds the raised book, in pixels from the tile's centre.</summary>
    public static Vector2 BookOffset(ClientUnit caster) => new(caster.FacingRight ? 12f : -12f, -8f);

    /// <summary>Sparks gather on the book while the cast builds up.</summary>
    public static void BookSparks(PixelCanvas front, Vector2 book, float t, float from, float to, Color32 core, Color32 glow)
    {
        if (t < from || t > to) return;
        for (int i = 0; i < 5; i++)
        {
            if (t - from < i * 0.12f) continue;
            float u = Mathf.Repeat((t - from) * 1.5f + i / 5f, 1f), angle = i * 2.4f + 1f, r = 9f * (1f - u);
            front.Spark(book.x + Mathf.Cos(angle) * r, book.y + Mathf.Sin(angle) * r * 0.7f, big: u > 0.45f, core, glow);
        }
    }

    static float Opened(float t) => 1f - Mathf.Pow(1f - Mathf.Clamp01((t - Open) / OpenTime), 2f);

    // 0 = at the top, 1 = once round, counter-clockwise (y goes down)
    static float Angle(float turned) => -turned * 2f * Mathf.PI - Mathf.PI / 2f;

    static void Circle(PixelCanvas canvas, float x, float y, float r, Color32 color, float lowest = float.MaxValue)
    {
        for (int i = 0; i < 200; i++)
        {
            float a = i / 200f * 2f * Mathf.PI, py = y + Mathf.Sin(a) * r;
            if (py <= lowest) canvas.Set(x + Mathf.Cos(a) * r, py, color);
        }
    }

    static Color32 Alpha(Color32 color, float alpha) => new(color.r, color.g, color.b, (byte)alpha);
}
