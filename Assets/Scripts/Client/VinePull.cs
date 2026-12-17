using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Druid's pull: a green vine and a brown root, twisted like a rope, shoot out of the leaf shield, wind around the
/// target, stretch thin while it resists, then snap it over. Drawn by code so it can bend and stretch at any angle.
/// </summary>
public static class VinePull
{
    // When each part ends (seconds at 1x)
    const float Shoot = 0.26f, Wrap = 0.52f, Taut = 0.9f, Yank = 1.16f, End = 1.5f;
    const int BehindOrder = 9, FrontOrder = 12; // bodies are 10, unit bars 11, an acting body 13
    const float Thickness = 0.95f, Coils = 1.8f, Tau = Mathf.PI * 2f;
    const int Margin = 24; // room around both units, in pixels

    static readonly Color32 Outline = new(10, 30, 16, 255);
    static readonly Color32 Green = new(33, 112, 48, 255), GreenLight = new(66, 184, 84, 255);
    static readonly Color32 Brown = new(84, 66, 44, 255), BrownLight = new(134, 106, 70, 255);

    struct Point
    {
        public float x, y, r;
        public float along; // distance along the relaxed vine, so its leaves spread apart when it stretches
        public float twist; // > 0 = this strand is on top
    }

    /// <summary>Pulls `target` to `end`; its own position = the pull is blocked: one tug, then the vine lets go.</summary>
    public static IEnumerator Play(ClientUnit caster, ClientUnit target, Vector3 end)
    {
        const float Ppt = PixelCanvas.PixelsPerTile;
        Vector3 start = target.transform.position;
        bool blocked = (end - start).sqrMagnitude < 0.01f;
        Vector3 shield = caster.transform.position + new Vector3(caster.FacingRight ? 7f : -7f, -4f) / Ppt;

        Vector3 min = Vector3.Min(Vector3.Min(shield, start), end), max = Vector3.Max(Vector3.Max(shield, start), end);
        Vector3 topLeft = new Vector3(min.x - Margin / Ppt, max.y + Margin / Ppt, 0f);
        int w = Mathf.CeilToInt((max.x - min.x) * Ppt) + Margin * 2, h = Mathf.CeilToInt((max.y - min.y) * Ppt) + Margin * 2;
        var behind = new PixelCanvas("VineBehind", topLeft, w, h, BehindOrder);
        var front = new PixelCanvas("VineFront", topLeft, w, h, FrontOrder);
        Vector2 Px(Vector3 p) => new Vector2(p.x - topLeft.x, topLeft.y - p.y) * Ppt;

        // The caster keeps its staff raised until the pull is over
        Vector3 aim = start - caster.transform.position;
        caster.SetInFront(aim.y > Mathf.Abs(aim.x)); // going up, the vine passes behind its head
        if (caster.UnitAnimator != null) caster.UnitAnimator.speed = 0f;

        bool holding = true;
        for (float t = 0f; t < End; t += Time.deltaTime * UnitAnimationSpeed.Multiplier)
        {
            if (caster == null || target == null) break; // the scene is closing
            if (holding && t >= Yank)
            {
                holding = false;
                caster.ApplyAnimationSpeed();
            }
            behind.Clear();
            front.Clear();
            Vector2 at = Draw(behind, front, Px(shield), Px(start), Px(end), t, blocked);
            target.transform.position = new Vector3(topLeft.x + Mathf.Round(at.x) / Ppt, topLeft.y - Mathf.Round(at.y) / Ppt, start.z);
            behind.Show();
            front.Show();
            yield return null;
        }

        behind.Destroy();
        front.Destroy();
        if (caster != null && holding) caster.ApplyAnimationSpeed();
        if (target != null) target.transform.position = end;
    }

    // Draws time t and returns where the target stands. All in canvas pixels (y down).
    static Vector2 Draw(PixelCanvas behind, PixelCanvas front, Vector2 shield, Vector2 start, Vector2 end, float t, bool blocked)
    {
        Vector2 pull = (shield - start).normalized;
        float tension = Mathf.SmoothStep(0f, 1f, (t - Wrap) / (Taut - Wrap - 0.12f));
        if (t >= Taut) tension *= Mathf.Max(0f, 1f - (t - Taut) / 0.1f);

        Vector2 unit = start;
        if (t > Wrap && t < Taut) // leans away from the pull, trembling
        {
            unit -= pull * (3f * tension);
            if (tension > 0.9f) unit += new Vector2(Mathf.Abs(pull.x), Mathf.Abs(pull.y)) * (Mathf.FloorToInt(t * 30f) % 2 == 0 ? -0.5f : 0.5f);
        }
        else if (t >= Taut)
        {
            float k = Mathf.Clamp01((t - Taut) / (Yank - Taut));
            if (blocked)
                unit += pull * (Mathf.SmoothStep(-3f, 0f, k) + Mathf.Sin(k * Mathf.PI) * 5f);
            else
            {
                unit += (end - start) * (k * k * (2.2f - 1.2f * k)) - pull * (3f * (1f - Mathf.Clamp01(k * 4f)));
                float z = t - Yank;
                if (z > 0f) unit += pull * (Mathf.Exp(-z * 14f) * Mathf.Sin(z * 38f) * 2.2f); // small bounce on arrival
            }
        }

        Vector2 body = unit + new Vector2(0f, 4f);
        float release = Mathf.Clamp01((t - Yank - 0.06f) / (End - Yank - 0.06f));

        // The coil is a spiral around the body: its near half goes in front of the unit, its far half behind
        float wrapped = Mathf.SmoothStep(0f, 1f, (t - Shoot) / (Wrap - Shoot));
        float side = shield.x >= body.x ? 1f : -1f, angle0 = Mathf.Atan2((shield.y - body.y) * 0.4f, shield.x - body.x);
        float coilWidth = Mathf.Lerp(11f, 9f, tension) + 0.3f;
        Point Coil(float turns)
        {
            float a = angle0 + side * turns * Tau;
            return new Point
            {
                x = body.x + Mathf.Cos(a) * coilWidth,
                y = body.y + Mathf.Lerp(3.5f, -7f, turns / Coils) + Mathf.Sin(a) * 2.6f,
                along = turns * 38f,
                twist = Mathf.Sin(a)
            };
        }

        void Coiled()
        {
            if (wrapped <= 0f || release >= 0.3f) return;
            const int Steps = 220;
            var parts = new List<(bool near, List<Point> points)>();
            for (int i = 0; i <= Steps * wrapped; i++)
            {
                Point p = Coil((float)i / Steps * Coils);
                bool near = p.twist >= -0.05f;
                float left = (Steps * wrapped - i) / Steps * Coils * Tau * coilWidth * 0.8f; // to the growing tip
                float r = Thickness * Mathf.Lerp(0.8f, 0.6f, tension);
                p.r = Mathf.Min(r, Mathf.Max(0.3f, left / 5f * Thickness));
                if (parts.Count == 0 || parts[^1].near != near) parts.Add((near, new List<Point>()));
                parts[^1].points.Add(p);
            }
            foreach (var (near, points) in parts)
                if (!near) Strand(behind, points, Green, GreenLight, leaves: false);
            foreach (var (near, points) in parts)
                if (near) Strand(front, points, Green, GreenLight, leaves: true);
        }

        // The stretch: slack hangs and waves, then pulls straight and thin
        Point knot = Coil(0f);
        Vector2 span = new Vector2(knot.x, knot.y) - shield;
        float length = span.magnitude, relaxed = (start - shield).magnitude;
        Vector2 normal = new Vector2(-span.y, span.x) / Mathf.Max(0.01f, length);
        if (normal.y < 0f || (Mathf.Abs(normal.y) < 0.2f && normal.x < 0f)) normal = -normal; // hang down

        float reach = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / Shoot), 2f);
        float shown = t < Shoot ? reach : 1f - Mathf.SmoothStep(0f, 1f, release * 1.5f);
        float slack = t < Shoot ? Mathf.Lerp(-9f, 3f, reach)
            : t < Taut ? Mathf.Lerp(3f, 0f, tension * 1.6f)
            : blocked ? 3f * Mathf.Clamp01((t - Taut) / 0.15f)
            : 5f * Mathf.Sin(Mathf.Clamp01((t - Taut) / (Yank - Taut + 0.1f)) * Mathf.PI);
        float wave = t < Shoot ? 3.2f * (1f - reach * 0.6f) : 1.6f * (1f - Mathf.Clamp01(tension * 1.5f)) * (t < Taut ? 1f : 0.6f);
        float hum = tension > 0.85f ? 0.6f * Mathf.Sin(t * 90f) : 0f;
        float radius = Thickness * Mathf.Lerp(1f, 0.42f, tension) * (t > Taut && release == 0f ? 1.12f : 1f);
        float twistWidth = Mathf.Lerp(2.3f, 1.2f, tension), twistLength = Mathf.Lerp(3.2f, 4.6f, tension);

        List<Point> Rope(float phase)
        {
            var points = new List<Point>();
            int steps = Mathf.CeilToInt(length * 2f);
            for (int i = 0; i <= steps * shown; i++)
            {
                float q = (float)i / steps, belly = Mathf.Sin(Mathf.PI * q), turn = q * length / twistLength + phase;
                float off = slack * belly + wave * Mathf.Sin(q * 9f - t * 16f) * Mathf.Min(1f, belly * 2f)
                    + hum * Mathf.Sin(q * Mathf.PI * 3f) + twistWidth * Mathf.Sin(turn) * Mathf.Min(1f, belly * 4f);
                Vector2 p = shield + span * q + normal * off;
                float tip = (shown - q) * length;
                points.Add(new Point
                {
                    x = p.x, y = p.y, along = q * relaxed, twist = Mathf.Cos(turn),
                    r = shown < 1f && tip < 6f ? Mathf.Max(0.3f, radius * tip / 6f) : radius
                });
            }
            return points;
        }

        void Stretched()
        {
            if (shown <= 0f) return;
            List<Point> root = Rope(0f);
            Strand(front, root, Brown, BrownLight, leaves: false);
            Strand(front, Rope(Mathf.PI), Green, GreenLight, leaves: true);
            var onTop = new List<Point>(); // the root again wherever it crosses over the vine
            foreach (Point p in root)
            {
                if (p.twist > 0f) { onTop.Add(p); continue; }
                Strand(front, onTop, Brown, BrownLight, leaves: false);
                onTop.Clear();
            }
            Strand(front, onTop, Brown, BrownLight, leaves: false);
        }

        bool fromBelow = pull.y >= 0.5f; // the caster stands below: the rope reaches the coil from the front
        if (!fromBelow) Stretched();
        Coiled();
        if (fromBelow) Stretched();

        if (release >= 0.3f) // the coil bursts into a few falling leaves
        {
            float k = (release - 0.3f) / 0.7f;
            for (int i = 0; i < 7; i++)
            {
                if (k > 0.65f + i % 3 * 0.12f) continue;
                float a = i * 2.4f + 0.5f;
                float x = body.x + Mathf.Cos(a) * (7f + k * 8f), y = body.y + Mathf.Sin(a) * 5f - 3f * Mathf.Sin(k * 3f) + k * k * 11f;
                front.Dot(x, y, 1.5f, Outline);
                front.Set(x, y, GreenLight);
                front.Set(x + (i % 2 == 0 ? -1f : 1f), y, Green);
            }
        }
        return unit;
    }

    static void Strand(PixelCanvas canvas, List<Point> points, Color32 color, Color32 light, bool leaves)
    {
        var leafAt = new List<(Vector2 pos, Vector2 along, Vector2 outward)>();
        if (leaves)
            for (int i = 1; i < points.Count - 3; i++)
            {
                Point p = points[i], q = points[i - 1];
                int n = Mathf.FloorToInt((p.along + 4f) / 9f); // one every 9 pixels, left and right in turn
                if (n == Mathf.FloorToInt((q.along + 4f) / 9f)) continue;
                Vector2 d = new Vector2(p.x - q.x, p.y - q.y).normalized, o = new Vector2(-d.y, d.x) * (n % 2 != 0 ? 1f : -1f);
                leafAt.Add((new Vector2(p.x, p.y) + o * p.r, d, o));
            }

        foreach (var (pos, along, outward) in leafAt)
            for (int i = 0; i < 3; i++) // base, middle, tip: the same three spots coloured in below
            {
                Vector2 p = pos + along * i + outward * (0.6f + 0.7f * i);
                canvas.Dot(p.x, p.y, 1.5f, Outline);
            }
        foreach (Point p in points) canvas.Dot(p.x, p.y, p.r + 1f, Outline);
        foreach (var (pos, along, outward) in leafAt)
        {
            Vector2 a = pos + outward * 0.6f, b = pos + along + outward * 1.3f, c = pos + along * 2f + outward * 2f;
            canvas.Set(a.x, a.y, color);
            canvas.Dot(b.x, b.y, 0.75f, light);
            canvas.Set(c.x, c.y, light);
        }
        foreach (Point p in points) canvas.Dot(p.x, p.y, p.r, color);
        foreach (Point p in points)
            if (p.along % 7f < 4.6f) canvas.Set(p.x, p.y - Mathf.Max(0.5f, p.r - 0.5f), light);
    }
}
