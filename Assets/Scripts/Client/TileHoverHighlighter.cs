using UnityEngine;

public enum TileHoverContext
{
    Neutral,
    ValidTarget,
    Ally,
    Enemy
}

/// <summary>
/// Upgraded tactical grid hover cursor attached to scene.hoverHighlight.
/// Provides smooth world-space glide, lock-in pop (1.12x -> 1.00x) synced with SFX_UI_Hover,
/// gentle breathing pulse, and 4 high-contrast tactical context colors on top of range tiles.
/// </summary>
public class TileHoverHighlighter : MonoBehaviour
{
    private const float GlideSharpness = 24f;
    private const float ColorSharpness = 18f;
    private const float PopDuration = 0.11f;
    private const float PopStartScale = 1.12f;
    private const float BreatheAmplitude = 0.025f;
    private const float BreatheSpeed = 4.2f;
    private const int MinSortingOrder = 11;

    private static readonly Color NeutralColor     = new Color(1.00f, 0.94f, 0.72f, 0.96f); // Warm parchment gold
    private static readonly Color ValidTargetColor = new Color(0.22f, 0.96f, 0.80f, 1.00f); // Bright tactical cyan-emerald
    private static readonly Color AllyColor        = new Color(0.32f, 1.00f, 0.44f, 1.00f); // Crisp emerald ally
    private static readonly Color EnemyColor       = new Color(1.00f, 0.28f, 0.24f, 1.00f); // Vibrant crimson enemy

    private static Sprite fallbackBracketSprite;

    private SpriteRenderer spriteRenderer;
    private Vector3 baseScale = Vector3.one;
    private Vector3 targetWorldPos;
    private Color targetColor = NeutralColor;
    private bool hasTarget;
    private float popElapsed = PopDuration;

    private void Awake()
    {
        EnsureConfigured();
    }

    private void OnEnable()
    {
        EnsureConfigured();
        popElapsed = PopDuration;
        transform.localScale = baseScale;
    }

    private void OnDisable()
    {
        hasTarget = false;
        popElapsed = PopDuration;
        transform.localScale = baseScale;
    }

    public void EnsureConfigured()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        if (spriteRenderer != null)
        {
            if (spriteRenderer.sortingOrder < MinSortingOrder)
                spriteRenderer.sortingOrder = MinSortingOrder;

            // Safety fallback: if a scene/map still references Unity's tiny built-in square or null, replace with crisp 4-corner brackets.
            if (spriteRenderer.sprite == null || spriteRenderer.sprite.name == "Background")
            {
                spriteRenderer.sprite = GetOrCreateFallbackBracketSprite();
                transform.localScale = Vector3.one;
            }
        }

        // Preserve exact 1-tile scale for our 32-PPU bracket sprite (avoid stale 6x/7x stretch from legacy square).
        if (spriteRenderer != null && spriteRenderer.sprite != null &&
            (spriteRenderer.sprite.name == "tile_hover_brackets" || spriteRenderer.sprite == fallbackBracketSprite))
        {
            baseScale = Vector3.one;
        }
        else
        {
            Vector3 s = transform.localScale;
            baseScale = (Mathf.Abs(s.x) > 0.001f && Mathf.Abs(s.y) > 0.001f) ? s : Vector3.one;
        }
    }

    public void SetTarget(Vector3 worldPos, TileHoverContext context, bool isNewCell, bool snapImmediately)
    {
        EnsureConfigured();

        targetWorldPos = worldPos;
        targetColor = ResolveColor(context);

        if (!hasTarget || snapImmediately)
        {
            transform.position = worldPos;
            if (spriteRenderer != null)
                spriteRenderer.color = targetColor;
            hasTarget = true;
        }

        if (isNewCell || snapImmediately)
        {
            popElapsed = 0f;
            transform.localScale = baseScale * PopStartScale;
        }
    }

    private void Update()
    {
        if (!hasTarget) return;

        float dt = Time.unscaledDeltaTime;

        // Smooth glide toward target cell center
        float posT = 1f - Mathf.Exp(-GlideSharpness * dt);
        transform.position = Vector3.Lerp(transform.position, targetWorldPos, posT);

        // Smooth context color transition
        if (spriteRenderer != null)
        {
            float colT = 1f - Mathf.Exp(-ColorSharpness * dt);
            spriteRenderer.color = Color.Lerp(spriteRenderer.color, targetColor, colT);
        }

        // Lock-in pop (1.12x -> 1.00x) + gentle breathing pulse
        float scaleMul;
        if (popElapsed < PopDuration)
        {
            popElapsed += dt;
            float u = Mathf.Clamp01(popElapsed / PopDuration);
            float easeOut = 1f - (1f - u) * (1f - u);
            scaleMul = Mathf.Lerp(PopStartScale, 1f, easeOut);
        }
        else
        {
            scaleMul = 1f + (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * BreatheSpeed)) * BreatheAmplitude;
        }

        transform.localScale = new Vector3(
            baseScale.x * scaleMul,
            baseScale.y * scaleMul,
            baseScale.z);
    }

    private static Color ResolveColor(TileHoverContext context)
    {
        switch (context)
        {
            case TileHoverContext.ValidTarget: return ValidTargetColor;
            case TileHoverContext.Ally:        return AllyColor;
            case TileHoverContext.Enemy:       return EnemyColor;
            default:                           return NeutralColor;
        }
    }

    private static Sprite GetOrCreateFallbackBracketSprite()
    {
        if (fallbackBracketSprite != null) return fallbackBracketSprite;

        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "tile_hover_brackets"
        };

        var pixels = new Color32[size * size];
        var outline = new Color32(14, 18, 28, 220);
        var white   = new Color32(255, 255, 255, 255);
        var soft    = new Color32(240, 245, 255, 215);

        void SetSym(int x, int y, Color32 c)
        {
            pixels[y * size + x] = c;
            pixels[y * size + (size - 1 - x)] = c;
            pixels[(size - 1 - y) * size + x] = c;
            pixels[(size - 1 - y) * size + (size - 1 - x)] = c;
        }

        for (int i = 0; i <= 10; i++)
        {
            SetSym(i, 0, outline);
            SetSym(0, i, outline);
        }
        for (int i = 3; i <= 10; i++)
        {
            SetSym(i, 3, outline);
            SetSym(3, i, outline);
        }
        SetSym(10, 1, outline); SetSym(10, 2, outline);
        SetSym(1, 10, outline); SetSym(2, 10, outline);

        for (int i = 1; i <= 9; i++)
        {
            SetSym(i, 1, white);
            SetSym(i, 2, white);
            SetSym(1, i, white);
            SetSym(2, i, white);
        }

        SetSym(3, 3, soft);
        SetSym(4, 4, outline);

        tex.SetPixels32(pixels);
        tex.Apply(false, true);

        fallbackBracketSprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            32f);

        return fallbackBracketSprite;
    }
}
