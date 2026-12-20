using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum AmbientBackgroundMode
{
    AutoByScene,
    SunbeamAndDust,
    CandlelightFlicker,
    GachaArcaneAndCandle
}

/// <summary>
/// Lightweight procedural 2D ambient background FX layer (pure Unity UI Images, zero VideoPlayer/MP4).
/// Automatically mounts directly above the scene's background sprite (HomeBg / GenericBg) and strictly
/// below foreground frames (UnitBg / TeamBg), buttons, panels, and TutorialDialogBox.
/// Every generated Graphic enforces raycastTarget = false.
/// </summary>
public class AmbientBackgroundFX : MonoBehaviour
{
    [SerializeField] private AmbientBackgroundMode mode = AmbientBackgroundMode.AutoByScene;

    private struct DustParticle
    {
        public RectTransform rect;
        public Image image;
        public Vector2 normPos;
        public Vector2 normVel;
        public float age;
        public float lifetime;
        public float maxAlpha;
        public float swayPhase;
        public float swayAmp;
    }

    // Shared cached procedural sprites (created once, Point-filtered where pixel-art)
    private static Sprite pixelSquareSprite;
    private static Sprite sunbeamSprite;
    private static Sprite softRadialGlowSprite;
    private static Sprite arcaneOuterRingSprite;
    private static Sprite arcaneInnerRingSprite;

    private RectTransform rootRect;
    private AmbientBackgroundMode activeMode;

    // Mode A — Sunbeam & Dust
    private Image sunbeamImage;
    private readonly List<DustParticle> dustMotes = new List<DustParticle>(24);

    // Mode B & C — Candlelight Flicker
    private RectTransform candleGlowRect;
    private Image candleGlowImage;
    private RectTransform candleCoreRect;
    private Image candleCoreImage;
    private float candleNoiseSeed;

    // Mode C — Rotating Pixel-Art Arcane Circle & Sparks
    private RectTransform arcaneOuterRect;
    private Image arcaneOuterImage;
    private RectTransform arcaneInnerRect;
    private Image arcaneInnerImage;
    private readonly List<DustParticle> arcaneSparks = new List<DustParticle>(16);

    private bool initialized;
    private bool useAnimatedSpriteBackground;

    public void Initialize(AmbientBackgroundMode targetMode, bool hasAnimatedSpriteBackground = false)
    {
        mode = targetMode;
        useAnimatedSpriteBackground = hasAnimatedSpriteBackground;
        if (initialized) return;
        BuildEffects();
    }

    private void Start()
    {
        if (!initialized)
            BuildEffects();
    }

    private void BuildEffects()
    {
        if (initialized || Application.isBatchMode) return;
        initialized = true;

        rootRect = transform as RectTransform;
        activeMode = mode == AmbientBackgroundMode.AutoByScene
            ? ResolveModeForScene(gameObject.scene.name)
            : mode;

        if (activeMode == AmbientBackgroundMode.AutoByScene)
            return;

        candleNoiseSeed = Random.Range(1f, 97f);

        switch (activeMode)
        {
            case AmbientBackgroundMode.SunbeamAndDust:
                BuildSunbeamAndDust(includeProceduralDust: !useAnimatedSpriteBackground);
                break;

            case AmbientBackgroundMode.CandlelightFlicker:
                if (!useAnimatedSpriteBackground)
                    BuildCandlelightFlicker();
                break;

            case AmbientBackgroundMode.GachaArcaneAndCandle:
                if (!useAnimatedSpriteBackground)
                    BuildCandlelightFlicker();
                BuildArcaneCircleAndSparks();
                break;
        }
    }

    // -------------------------------------------------------
    // Mode A — Sunbeam & Floating Pixel Dust (1_Login, 3_MainMenu over HomeBg / idle_bg_spritesheet)
    // -------------------------------------------------------

    private void BuildSunbeamAndDust(bool includeProceduralDust = true)
    {
        // Subtle diagonal warm sunlight shaft from upper-right window toward desk
        var beamGo = CreateFxChild("SunbeamOverlay", rootRect);
        var beamRt = beamGo.GetComponent<RectTransform>();
        beamRt.anchorMin = Vector2.zero;
        beamRt.anchorMax = Vector2.one;
        beamRt.offsetMin = Vector2.zero;
        beamRt.offsetMax = Vector2.zero;

        sunbeamImage = beamGo.GetComponent<Image>();
        sunbeamImage.sprite = GetOrCreateSunbeamSprite();
        sunbeamImage.color = new Color(1.00f, 0.90f, 0.62f, 0.085f);
        sunbeamImage.raycastTarget = false;

        if (!includeProceduralDust)
            return;

        // 20 crisp 2x2 / 3x3 pixel-art golden dust motes drifting diagonally from upper-right window
        Sprite sq = GetOrCreatePixelSquareSprite();
        const int dustCount = 20;
        for (int i = 0; i < dustCount; i++)
        {
            var go = CreateFxChild($"DustMote_{i}", rootRect);
            var rt = go.GetComponent<RectTransform>();
            float pxSize = (i % 3 == 0) ? 3f : 2f;
            rt.sizeDelta = new Vector2(pxSize, pxSize);

            var img = go.GetComponent<Image>();
            img.sprite = sq;
            img.raycastTarget = false;

            var p = CreateDustMote(rt, img, prewarm: true);
            dustMotes.Add(p);
        }
    }

    private DustParticle CreateDustMote(RectTransform rt, Image img, bool prewarm)
    {
        float life = Random.Range(4.8f, 8.2f);
        float age = prewarm ? Random.Range(0f, life) : 0f;
        // Start along upper-right window & sunbeam diagonal
        Vector2 startPos = new Vector2(Random.Range(0.54f, 0.98f), Random.Range(0.52f, 0.97f));
        Vector2 vel = new Vector2(-Random.Range(0.022f, 0.048f), -Random.Range(0.015f, 0.034f));

        if (prewarm)
            startPos += vel * age;

        var p = new DustParticle
        {
            rect = rt,
            image = img,
            normPos = startPos,
            normVel = vel,
            age = age,
            lifetime = life,
            maxAlpha = Random.Range(0.32f, 0.68f),
            swayPhase = Random.Range(0f, Mathf.PI * 2f),
            swayAmp = Random.Range(0.002f, 0.006f)
        };

        ApplyNormalizedPosition(rt, p.normPos);
        return p;
    }

    // -------------------------------------------------------
    // Mode B — Candlelight Flicker (7_UnitList, 8_UnitConfig, 4_Lobby over GenericBg)
    // -------------------------------------------------------

    private void BuildCandlelightFlicker()
    {
        Sprite glow = GetOrCreateSoftRadialGlowSprite();

        // Broad warm amber halo over top-left candle & surrounding book/wood planks (~0.10, 0.87)
        var haloGo = CreateFxChild("CandleWarmGlow", rootRect);
        candleGlowRect = haloGo.GetComponent<RectTransform>();
        candleGlowRect.anchorMin = new Vector2(0.095f, 0.865f);
        candleGlowRect.anchorMax = new Vector2(0.095f, 0.865f);
        candleGlowRect.pivot = new Vector2(0.5f, 0.5f);
        candleGlowRect.anchoredPosition = Vector2.zero;
        candleGlowRect.sizeDelta = new Vector2(440f, 440f);

        candleGlowImage = haloGo.GetComponent<Image>();
        candleGlowImage.sprite = glow;
        candleGlowImage.color = new Color(1.00f, 0.62f, 0.20f, 0.22f);
        candleGlowImage.raycastTarget = false;

        // Tighter warm flame highlight right over the candle wick (~0.06, 0.91)
        var coreGo = CreateFxChild("CandleFlameCore", rootRect);
        candleCoreRect = coreGo.GetComponent<RectTransform>();
        candleCoreRect.anchorMin = new Vector2(0.062f, 0.905f);
        candleCoreRect.anchorMax = new Vector2(0.062f, 0.905f);
        candleCoreRect.pivot = new Vector2(0.5f, 0.5f);
        candleCoreRect.anchoredPosition = Vector2.zero;
        candleCoreRect.sizeDelta = new Vector2(130f, 130f);

        candleCoreImage = coreGo.GetComponent<Image>();
        candleCoreImage.sprite = glow;
        candleCoreImage.color = new Color(1.00f, 0.86f, 0.48f, 0.26f);
        candleCoreImage.raycastTarget = false;
    }

    // -------------------------------------------------------
    // Mode C — Pixel-Art Rotating Arcane Circle & Golden Sparks (9_Gacha over GenericBg)
    // -------------------------------------------------------

    private void BuildArcaneCircleAndSparks()
    {
        // Outer crisp pixel-art arcane rune ring centered on empty dark wooden tabletop
        var outerGo = CreateFxChild("ArcaneRuneRingOuter", rootRect);
        arcaneOuterRect = outerGo.GetComponent<RectTransform>();
        arcaneOuterRect.anchorMin = new Vector2(0.5f, 0.5f);
        arcaneOuterRect.anchorMax = new Vector2(0.5f, 0.5f);
        arcaneOuterRect.pivot = new Vector2(0.5f, 0.5f);
        arcaneOuterRect.anchoredPosition = Vector2.zero;
        arcaneOuterRect.sizeDelta = new Vector2(460f, 460f);

        arcaneOuterImage = outerGo.GetComponent<Image>();
        arcaneOuterImage.sprite = GetOrCreateArcaneOuterRingSprite();
        arcaneOuterImage.color = new Color(0.98f, 0.78f, 0.34f, 0.24f);
        arcaneOuterImage.raycastTarget = false;

        // Counter-rotating inner pixel-art rune star for subtle arcane depth
        var innerGo = CreateFxChild("ArcaneRuneRingInner", rootRect);
        arcaneInnerRect = innerGo.GetComponent<RectTransform>();
        arcaneInnerRect.anchorMin = new Vector2(0.5f, 0.5f);
        arcaneInnerRect.anchorMax = new Vector2(0.5f, 0.5f);
        arcaneInnerRect.pivot = new Vector2(0.5f, 0.5f);
        arcaneInnerRect.anchoredPosition = Vector2.zero;
        arcaneInnerRect.sizeDelta = new Vector2(280f, 280f);

        arcaneInnerImage = innerGo.GetComponent<Image>();
        arcaneInnerImage.sprite = GetOrCreateArcaneInnerRingSprite();
        arcaneInnerImage.color = new Color(1.00f, 0.85f, 0.48f, 0.18f);
        arcaneInnerImage.raycastTarget = false;

        // 12 tiny upward-drifting golden pixel sparks rising from center arcane circle
        Sprite sq = GetOrCreatePixelSquareSprite();
        const int sparkCount = 12;
        for (int i = 0; i < sparkCount; i++)
        {
            var go = CreateFxChild($"ArcaneSpark_{i}", rootRect);
            var rt = go.GetComponent<RectTransform>();
            float pxSize = (i % 3 == 0) ? 3f : 2f;
            rt.sizeDelta = new Vector2(pxSize, pxSize);

            var img = go.GetComponent<Image>();
            img.sprite = sq;
            img.raycastTarget = false;

            arcaneSparks.Add(CreateArcaneSpark(rt, img, prewarm: true));
        }
    }

    private DustParticle CreateArcaneSpark(RectTransform rt, Image img, bool prewarm)
    {
        float life = Random.Range(3.2f, 5.8f);
        float age = prewarm ? Random.Range(0f, life) : 0f;
        Vector2 startPos = new Vector2(Random.Range(0.35f, 0.65f), Random.Range(0.28f, 0.58f));
        Vector2 vel = new Vector2(Random.Range(-0.006f, 0.006f), Random.Range(0.028f, 0.055f));

        if (prewarm)
            startPos += vel * age;

        var p = new DustParticle
        {
            rect = rt,
            image = img,
            normPos = startPos,
            normVel = vel,
            age = age,
            lifetime = life,
            maxAlpha = Random.Range(0.40f, 0.78f),
            swayPhase = Random.Range(0f, Mathf.PI * 2f),
            swayAmp = Random.Range(0.004f, 0.009f)
        };

        ApplyNormalizedPosition(rt, p.normPos);
        return p;
    }

    // -------------------------------------------------------
    // Per-Frame Unscaled Animation Loop
    // -------------------------------------------------------

    private void Update()
    {
        if (!initialized) return;

        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime;

        if (sunbeamImage != null)
        {
            // Gentle sinusoidal breathing strictly in [0.05 .. 0.12]
            float breath = 0.5f + 0.5f * Mathf.Sin(t * 0.9f);
            float alpha = Mathf.Lerp(0.05f, 0.12f, breath);
            sunbeamImage.color = new Color(1.00f, 0.91f, 0.64f, alpha);
        }

        if (dustMotes.Count > 0)
        {
            for (int i = 0; i < dustMotes.Count; i++)
            {
                var p = dustMotes[i];
                p.age += dt;
                if (p.age >= p.lifetime || p.normPos.x < 0.04f || p.normPos.y < 0.04f)
                {
                    p = CreateDustMote(p.rect, p.image, prewarm: false);
                }
                else
                {
                    p.normPos += p.normVel * dt;
                    float sway = Mathf.Sin(t * 1.4f + p.swayPhase) * p.swayAmp;
                    ApplyNormalizedPosition(p.rect, new Vector2(p.normPos.x, p.normPos.y + sway));

                    float u = Mathf.Clamp01(p.age / p.lifetime);
                    float fade = Mathf.Sin(u * Mathf.PI);
                    p.image.color = new Color(1.00f, 0.93f, 0.68f, p.maxAlpha * fade);
                }
                dustMotes[i] = p;
            }
        }

        if (candleGlowImage != null && candleGlowRect != null)
        {
            float n1 = Mathf.PerlinNoise(t * 2.7f, candleNoiseSeed);
            float n2 = Mathf.PerlinNoise(t * 6.3f, candleNoiseSeed + 19.3f);
            float flicker = n1 * 0.7f + n2 * 0.3f;

            float haloScale = Mathf.Lerp(0.93f, 1.07f, flicker);
            candleGlowRect.localScale = new Vector3(haloScale, haloScale, 1f);
            candleGlowImage.color = new Color(1.00f, 0.62f, 0.20f, Mathf.Lerp(0.15f, 0.27f, flicker));

            if (candleCoreImage != null && candleCoreRect != null)
            {
                float coreScale = Mathf.Lerp(0.90f, 1.12f, n2);
                candleCoreRect.localScale = new Vector3(coreScale, coreScale, 1f);
                candleCoreImage.color = new Color(1.00f, 0.88f, 0.50f, Mathf.Lerp(0.18f, 0.34f, flicker));
            }
        }

        if (arcaneOuterRect != null && arcaneOuterImage != null)
        {
            // Smooth ~12 deg/sec clockwise rotation + subtle pulse
            arcaneOuterRect.Rotate(0f, 0f, -12f * dt);
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 1.6f);
            arcaneOuterImage.color = new Color(0.98f, 0.78f, 0.34f, Mathf.Lerp(0.18f, 0.32f, pulse));

            if (arcaneInnerRect != null && arcaneInnerImage != null)
            {
                arcaneInnerRect.Rotate(0f, 0f, 7.5f * dt);
                arcaneInnerImage.color = new Color(1.00f, 0.86f, 0.50f, Mathf.Lerp(0.12f, 0.24f, 1f - pulse));
            }
        }

        if (arcaneSparks.Count > 0)
        {
            for (int i = 0; i < arcaneSparks.Count; i++)
            {
                var p = arcaneSparks[i];
                p.age += dt;
                if (p.age >= p.lifetime || p.normPos.y > 0.86f)
                {
                    p = CreateArcaneSpark(p.rect, p.image, prewarm: false);
                }
                else
                {
                    p.normPos += p.normVel * dt;
                    float sway = Mathf.Sin(t * 2.2f + p.swayPhase) * p.swayAmp;
                    ApplyNormalizedPosition(p.rect, new Vector2(p.normPos.x + sway, p.normPos.y));

                    float u = Mathf.Clamp01(p.age / p.lifetime);
                    float fade = Mathf.Sin(u * Mathf.PI);
                    p.image.color = new Color(1.00f, 0.86f, 0.42f, p.maxAlpha * fade);
                }
                arcaneSparks[i] = p;
            }
        }
    }

    // -------------------------------------------------------
    // Helpers & Procedural Pixel-Art Textures
    // -------------------------------------------------------

    public static AmbientBackgroundMode ResolveModeForScene(string sceneName)
    {
        switch (sceneName)
        {
            case "1_Login":
            case "3_MainMenu":
                return AmbientBackgroundMode.SunbeamAndDust;

            case "7_UnitList":
            case "8_UnitConfig":
            case "4_Lobby":
                return AmbientBackgroundMode.CandlelightFlicker;

            case "9_Gacha":
                return AmbientBackgroundMode.GachaArcaneAndCandle;

            default:
                return AmbientBackgroundMode.AutoByScene;
        }
    }

    private static GameObject CreateFxChild(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.raycastTarget = false;
        return go;
    }

    private static void ApplyNormalizedPosition(RectTransform rt, Vector2 norm)
    {
        rt.anchorMin = norm;
        rt.anchorMax = norm;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
    }

    private static Sprite GetOrCreatePixelSquareSprite()
    {
        if (pixelSquareSprite != null) return pixelSquareSprite;

        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "AmbientFX_PixelSquare"
        };
        var white = new Color32(255, 255, 255, 255);
        tex.SetPixels32(new[] { white, white, white, white });
        tex.Apply(false, true);

        pixelSquareSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 100f);
        return pixelSquareSprite;
    }

    private static Sprite GetOrCreateSunbeamSprite()
    {
        if (sunbeamSprite != null) return sunbeamSprite;

        const int w = 128;
        const int h = 72;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            name = "AmbientFX_DiagonalSunbeam"
        };

        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / (h - 1);
            for (int x = 0; x < w; x++)
            {
                float nx = (float)x / (w - 1);
                // Diagonal shaft originating from upper-right window (nx ~ 0.85..1.0, ny ~ 0.65..1.0)
                // angling down-left across the desk (~45 degrees)
                float diagDist = Mathf.Abs((nx - ny * 0.68f) - 0.34f);
                float shaft = Mathf.Clamp01(1f - diagDist / 0.32f);
                shaft = shaft * shaft;

                // Secondary softer parallel ray matching upper window pane
                float diagDist2 = Mathf.Abs((nx - ny * 0.68f) - 0.12f);
                float shaft2 = Mathf.Clamp01(1f - diagDist2 / 0.16f);
                shaft2 = shaft2 * shaft2 * 0.45f;

                // Fade intensity from upper-right source toward lower-left desk
                float sourceFade = Mathf.Clamp01((nx * 0.65f + ny * 0.55f) - 0.12f);
                float a = Mathf.Clamp01((shaft + shaft2) * sourceFade);
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        sunbeamSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        return sunbeamSprite;
    }

    private static Sprite GetOrCreateSoftRadialGlowSprite()
    {
        if (softRadialGlowSprite != null) return softRadialGlowSprite;

        const int size = 96;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            name = "AmbientFX_RadialGlow"
        };

        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            float dy = (y - half) / half;
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float falloff = Mathf.Clamp01(1f - r);
                falloff = falloff * falloff * (3f - 2f * falloff);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(falloff * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        softRadialGlowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return softRadialGlowSprite;
    }

    private static Sprite GetOrCreateArcaneOuterRingSprite()
    {
        if (arcaneOuterRingSprite != null) return arcaneOuterRingSprite;

        const int size = 160;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "AmbientFX_ArcaneOuterRing"
        };

        var pixels = new Color32[size * size];
        float cx = (size - 1) * 0.5f;
        float cy = (size - 1) * 0.5f;

        void SetPx(int x, int y, byte alpha)
        {
            if (x < 0 || x >= size || y < 0 || y >= size) return;
            int idx = y * size + x;
            if (alpha > pixels[idx].a)
                pixels[idx] = new Color32(255, 255, 255, alpha);
        }

        void DrawCircle(float radius, float thickness, byte alpha, bool dashed = false, int dashCount = 24)
        {
            for (int y = 0; y < size; y++)
            {
                float dy = y - cy;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - cx;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (Mathf.Abs(r - radius) <= thickness * 0.5f)
                    {
                        if (dashed)
                        {
                            float ang = Mathf.Atan2(dy, dx) + Mathf.PI;
                            int seg = Mathf.FloorToInt((ang / (Mathf.PI * 2f)) * dashCount * 2f);
                            if ((seg & 1) == 1) continue;
                        }
                        SetPx(x, y, alpha);
                    }
                }
            }
        }

        void DrawLine(Vector2 a, Vector2 b, byte alpha)
        {
            int steps = Mathf.CeilToInt(Vector2.Distance(a, b) * 1.5f);
            for (int i = 0; i <= steps; i++)
            {
                float u = steps > 0 ? (float)i / steps : 0f;
                int x = Mathf.RoundToInt(Mathf.Lerp(a.x, b.x, u));
                int y = Mathf.RoundToInt(Mathf.Lerp(a.y, b.y, u));
                SetPx(x, y, alpha);
            }
        }

        // Crisp concentric pixel-art alchemy circles
        DrawCircle(74f, 2.0f, 240);
        DrawCircle(69f, 1.2f, 165, dashed: true, dashCount: 24);
        DrawCircle(61f, 1.8f, 220);
        DrawCircle(44f, 1.3f, 150);

        // 8 cardinal & diagonal diamond rune nodes + radial ticks between outer rings
        for (int i = 0; i < 8; i++)
        {
            float rad = i * Mathf.PI * 0.25f;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            Vector2 center = new Vector2(cx, cy);
            DrawLine(center + dir * 61f, center + dir * 74f, 210);

            // Pixel diamond rune sitting on radius 67.5
            Vector2 node = center + dir * 67.5f;
            int nx = Mathf.RoundToInt(node.x);
            int ny = Mathf.RoundToInt(node.y);
            for (int oy = -2; oy <= 2; oy++)
            {
                for (int ox = -2; ox <= 2; ox++)
                {
                    if (Mathf.Abs(ox) + Mathf.Abs(oy) <= 2)
                        SetPx(nx + ox, ny + oy, 255);
                }
            }
        }

        // Inscribed 8-point double square (classic dark-fantasy summoning sigil)
        for (int s = 0; s < 2; s++)
        {
            float offset = s * Mathf.PI * 0.25f;
            Vector2[] pts = new Vector2[4];
            for (int k = 0; k < 4; k++)
            {
                float rad = offset + k * Mathf.PI * 0.5f;
                pts[k] = new Vector2(cx + Mathf.Cos(rad) * 60f, cy + Mathf.Sin(rad) * 60f);
            }
            for (int k = 0; k < 4; k++)
                DrawLine(pts[k], pts[(k + 1) % 4], 175);
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        arcaneOuterRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return arcaneOuterRingSprite;
    }

    private static Sprite GetOrCreateArcaneInnerRingSprite()
    {
        if (arcaneInnerRingSprite != null) return arcaneInnerRingSprite;

        const int size = 112;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "AmbientFX_ArcaneInnerRing"
        };

        var pixels = new Color32[size * size];
        float cx = (size - 1) * 0.5f;
        float cy = (size - 1) * 0.5f;

        void SetPx(int x, int y, byte alpha)
        {
            if (x < 0 || x >= size || y < 0 || y >= size) return;
            int idx = y * size + x;
            if (alpha > pixels[idx].a)
                pixels[idx] = new Color32(255, 255, 255, alpha);
        }

        void DrawLine(Vector2 a, Vector2 b, byte alpha)
        {
            int steps = Mathf.CeilToInt(Vector2.Distance(a, b) * 1.5f);
            for (int i = 0; i <= steps; i++)
            {
                float u = steps > 0 ? (float)i / steps : 0f;
                SetPx(Mathf.RoundToInt(Mathf.Lerp(a.x, b.x, u)), Mathf.RoundToInt(Mathf.Lerp(a.y, b.y, u)), alpha);
            }
        }

        // Inner dotted circle + 6-point hexagram sigil
        for (int y = 0; y < size; y++)
        {
            float dy = y - cy;
            for (int x = 0; x < size; x++)
            {
                float dx = x - cx;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (Mathf.Abs(r - 48f) <= 0.8f)
                {
                    float ang = Mathf.Atan2(dy, dx) + Mathf.PI;
                    int seg = Mathf.FloorToInt((ang / (Mathf.PI * 2f)) * 36f);
                    if ((seg & 1) == 0) SetPx(x, y, 210);
                }
                else if (Mathf.Abs(r - 22f) <= 0.7f)
                {
                    SetPx(x, y, 160);
                }
            }
        }

        for (int tri = 0; tri < 2; tri++)
        {
            float offset = tri * Mathf.PI / 3f;
            Vector2[] pts = new Vector2[3];
            for (int k = 0; k < 3; k++)
            {
                float rad = offset + k * (Mathf.PI * 2f / 3f);
                pts[k] = new Vector2(cx + Mathf.Cos(rad) * 46f, cy + Mathf.Sin(rad) * 46f);
            }
            for (int k = 0; k < 3; k++)
                DrawLine(pts[k], pts[(k + 1) % 3], 185);
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        arcaneInnerRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return arcaneInnerRingSprite;
    }
}

/// <summary>
/// Automatically mounts AmbientBackgroundFX behind foreground UI panels on supported scenes
/// (1_Login, 3_MainMenu, 4_Lobby, 7_UnitList, 8_UnitConfig, 9_Gacha), right above the background sprite.
/// </summary>
public class AmbientBackgroundFXAutoBinder : MonoBehaviour
{
    private static AmbientBackgroundFXAutoBinder instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Application.isBatchMode) return;
        if (instance != null) return;

        var go = new GameObject("AmbientBackgroundFXAutoBinder");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<AmbientBackgroundFXAutoBinder>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        StartCoroutine(AttachNextFrame(SceneManager.GetActiveScene()));
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return;
        StartCoroutine(AttachNextFrame(scene));
    }

    private IEnumerator AttachNextFrame(Scene scene)
    {
        yield return null;
        if (!scene.IsValid() || !scene.isLoaded) yield break;

        AmbientBackgroundMode targetMode = AmbientBackgroundFX.ResolveModeForScene(scene.name);
        if (targetMode == AmbientBackgroundMode.AutoByScene) yield break;

        // Avoid duplicates if scene already has an AmbientBackgroundFX placed manually
        var roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && roots[i].GetComponentInChildren<AmbientBackgroundFX>(true) != null)
                yield break;
        }

        Image bgImage = FindPrimaryBackgroundImage(roots, targetMode);
        if (bgImage == null || bgImage.transform.parent == null)
            yield break;

        // Skip procedural overlay if background already runs a dedicated full-screen video loop
        if (bgImage.GetComponent<SeamlessVideoBackground>() != null)
            yield break;

        var bgAnimator = bgImage.GetComponent<Animator>();
        bool hasAnimatedBg = bgAnimator != null && bgAnimator.enabled && bgAnimator.runtimeAnimatorController != null;

        // If a 2D sprite-sheet Animator already drives the background natively (CandlelightFlicker on
        // UnitList/UnitConfig, or the 8-frame outdoor animated village/castle on 1_Login), skip mounting
        // an extra procedural indoor sunbeam/candle overlay.
        if (hasAnimatedBg && (targetMode == AmbientBackgroundMode.CandlelightFlicker || scene.name == "1_Login"))
            yield break;

        var fxGo = new GameObject(
            "__AmbientBackgroundFX",
            typeof(RectTransform),
            typeof(CanvasGroup),
            typeof(LayoutElement),
            typeof(AmbientBackgroundFX));

        fxGo.transform.SetParent(bgImage.transform.parent, false);
        // Place directly above the opaque background sprite (HomeBg / GenericBg / animated sprite sheet)
        // and strictly behind transparent UI frames (UnitBg / TeamBg), buttons, cards, and TutorialDialogBox.
        fxGo.transform.SetSiblingIndex(bgImage.transform.GetSiblingIndex() + 1);

        var rt = fxGo.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;

        var cg = fxGo.GetComponent<CanvasGroup>();
        cg.interactable = false;
        cg.blocksRaycasts = false;

        var le = fxGo.GetComponent<LayoutElement>();
        le.ignoreLayout = true;

        var fx = fxGo.GetComponent<AmbientBackgroundFX>();
        fx.Initialize(targetMode, hasAnimatedBg);
    }

    private static Image FindPrimaryBackgroundImage(GameObject[] roots, AmbientBackgroundMode mode)
    {
        Image bestBySprite = null;
        Image bestByName = null;
        Image bestFallback = null;
        int bestCanvasOrder = int.MaxValue;

        for (int r = 0; r < roots.Length; r++)
        {
            if (roots[r] == null) continue;
            var canvases = roots[r].GetComponentsInChildren<Canvas>(true);
            for (int c = 0; c < canvases.Length; c++)
            {
                var canvas = canvases[c];
                if (canvas == null || !canvas.isRootCanvas || !canvas.gameObject.activeInHierarchy) continue;
                // Skip high-sorting overlay canvases (loading screen, tutorial dialog, replay bar, popups)
                if (canvas.sortingOrder >= 500) continue;

                var images = canvas.GetComponentsInChildren<Image>(true);
                for (int i = 0; i < images.Length; i++)
                {
                    var img = images[i];
                    if (img == null || !img.gameObject.activeInHierarchy) continue;
                    // Never attach to Slider tracks named "Background"
                    if (img.GetComponentInParent<Slider>(true) != null) continue;

                    string n = img.gameObject.name;
                    bool isNamedBg =
                        n.Equals("BackGround", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("Background1", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("Background", System.StringComparison.OrdinalIgnoreCase);

                    // Skip regular clickable buttons unless it is the full-screen background itself (e.g. click-to-dismiss in 8_UnitConfig)
                    if (img.GetComponent<Button>() != null && !isNamedBg) continue;

                    Rect rect = img.rectTransform.rect;
                    bool isMaskOrOverlay =
                        n.IndexOf("Mask", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Dim", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Overlay", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isMaskOrOverlay) continue;

                    // Priority 1: Exact full-screen sprite match (animated sprite sheets or legacy HomeBg / GenericBg)
                    if (img.sprite != null && rect.width >= 900f && rect.height >= 500f)
                    {
                        string sn = img.sprite.name;
                        bool matchesSprite = mode == AmbientBackgroundMode.SunbeamAndDust
                            ? (sn.IndexOf("candle_sprite_sheet_2x2_4x_clean", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               sn.IndexOf("idle_bg_spritesheet", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               sn.IndexOf("Background_Image_MainMenu", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               sn.IndexOf("HomeBg", System.StringComparison.OrdinalIgnoreCase) >= 0)
                            : (sn.IndexOf("candle_sprite_sheet", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               sn.IndexOf("GenericBg", System.StringComparison.OrdinalIgnoreCase) >= 0);

                        if (matchesSprite)
                        {
                            bestBySprite = img;
                            break;
                        }
                    }

                    bool isFullScreenBg = rect.width >= 1200f && rect.height >= 650f;
                    if (!isFullScreenBg) continue;

                    bool isPrimaryCanvas = canvas.sortingOrder <= bestCanvasOrder;
                    if (isNamedBg)
                    {
                        if (bestByName == null || isPrimaryCanvas)
                        {
                            bestByName = img;
                            bestCanvasOrder = canvas.sortingOrder;
                        }
                    }

                    if ((bestFallback == null || isPrimaryCanvas) && img.transform.parent == canvas.transform)
                    {
                        bestFallback = img;
                        bestCanvasOrder = canvas.sortingOrder;
                    }
                }
                if (bestBySprite != null) break;
            }
            if (bestBySprite != null) break;
        }

        return bestBySprite ?? bestByName ?? bestFallback;
    }
}
