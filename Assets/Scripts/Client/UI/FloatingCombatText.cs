using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Self-contained world-space combat number. Damage: white on a red burst that stands still above the unit.
/// Heal: a green number that floats up.
/// Survives independently in the match scene even if the target unit is eliminated on that hit.
/// </summary>
public class FloatingCombatText : MonoBehaviour
{
    public const float HealDuration = 0.85f;
    public const float DamageDuration = 1f;

    private RectTransform _textRect;
    private TextMeshProUGUI _mainText;
    private CanvasGroup _canvasGroup;

    private Vector3 _worldPos;
    private Vector2 _velocity;
    private float _gravity;
    private float _duration;
    private float _elapsed;
    private Color _targetColor;
    private Color _flashColor;

    public static void Spawn(
        Vector3 worldPosition,
        int amount,
        bool isHeal,
        Scene targetScene,
        TMP_FontAsset fontAsset = null,
        string word = null) // instead of a number: "Missed"
    {
        if (amount <= 0 && word == null)
            return;

        var rootGo = new GameObject(isHeal ? $"FloatingHeal_+{amount}" : $"FloatingDmg_-{amount}");
        if (targetScene.IsValid() && rootGo.scene != targetScene)
            SceneManager.MoveGameObjectToScene(rootGo, targetScene);

        rootGo.transform.position = worldPosition + (isHeal ? new Vector3(Random.Range(-0.14f, 0.14f), 0f, 0f) : new Vector3(0f, word == null ? 0.32f : 0f, 0f));

        var canvas = rootGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 28;

        var canvasRt = rootGo.GetComponent<RectTransform>();
        canvasRt.sizeDelta = new Vector2(220f, 90f);
        canvasRt.localScale = new Vector3(0.01f, 0.01f, 1f);

        var cg = rootGo.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;
        cg.interactable = false;

        var popGo = new GameObject("Pop", typeof(RectTransform)); // burst and number grow together
        popGo.transform.SetParent(rootGo.transform, false);
        if (!isHeal && word == null)
        {
            var burst = new GameObject("Burst", typeof(RectTransform)).AddComponent<Image>();
            burst.transform.SetParent(popGo.transform, false);
            burst.rectTransform.sizeDelta = Vector2.one * Mathf.Min(72f + (amount - 1) * 6f, 96f);
            burst.sprite = Burst();
            burst.raycastTarget = false;
        }

        if (word != null)
        {
            var strip = new GameObject("Strip", typeof(RectTransform)).AddComponent<Image>(); // readable on light tiles
            strip.transform.SetParent(popGo.transform, false);
            strip.rectTransform.sizeDelta = new Vector2(92f, 32f);
            strip.color = new Color32(0x24, 0x16, 0x12, 0xE0);
            strip.raycastTarget = false;
        }

        var textGo = new GameObject("Label", typeof(RectTransform));
        textGo.transform.SetParent(popGo.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = new Vector2(0.5f, 0.5f);
        textRt.anchorMax = new Vector2(0.5f, 0.5f);
        textRt.sizeDelta = new Vector2(220f, 80f);
        textRt.anchoredPosition = Vector2.zero;

        var tmp = textGo.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset resolvedFont = fontAsset != null ? fontAsset : TMP_Settings.defaultFontAsset;
        if (resolvedFont != null)
            tmp.font = resolvedFont;

        tmp.raycastTarget = false;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;

        // Heavy hits look slightly bigger for extra punch
        float baseFontSize = word != null ? 22f : isHeal
            ? 34f
            : Mathf.Clamp(38f + (amount - 1) * 3f, 38f, 50f);
        tmp.fontSize = baseFontSize;
        tmp.text = word ?? (isHeal ? $"+{amount}" : amount.ToString());

        // Crisp dark pixel-style outline + drop shadow so numbers pop on every tile
        var outline = textGo.AddComponent<Outline>();
        outline.effectColor = new Color(0.05f, 0.02f, 0.04f, 0.96f);
        outline.effectDistance = new Vector2(2.2f, -2.2f);
        outline.useGraphicAlpha = true;

        var shadow = textGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(0f, -3.4f);
        shadow.useGraphicAlpha = true;

        var popup = rootGo.AddComponent<FloatingCombatText>();
        popup._textRect = (RectTransform)popGo.transform;
        popup._mainText = tmp;
        popup._canvasGroup = cg;
        popup._worldPos = rootGo.transform.position;

        if (isHeal)
        {
            // Gentle upward float with soft arc for heals
            popup._velocity = new Vector2(Random.Range(-0.22f, 0.22f), 1.55f);
            popup._gravity = -2.6f;
            popup._duration = HealDuration;
            popup._targetColor = new Color(0.32f, 1f, 0.58f, 1f);
            popup._flashColor = new Color(0.92f, 1f, 0.95f, 1f);
        }
        else
        {
            popup._duration = DamageDuration;
            popup._targetColor = popup._flashColor = Color.white;
        }

        tmp.color = popup._flashColor;
        popGo.transform.localScale = Vector3.one * 0.35f;
    }

    private static Sprite burstSprite;

    // Eight uneven spikes with a dark rim, drawn once
    private static Sprite Burst()
    {
        if (burstSprite != null) return burstSprite;
        const int size = 25;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - size / 2, dy = y - size / 2;
                float inside = 7.6f + 2.8f * Mathf.Cos(Mathf.Atan2(dy, dx) * 8f + 0.5f) - Mathf.Sqrt(dx * dx + dy * dy);
                texture.SetPixel(x, y, inside > 0f ? new Color32(0xD8, 0x28, 0x1F, 255) : inside > -1.4f ? new Color32(0x2A, 0x06, 0x06, 255) : Color.clear);
            }
        texture.Apply();
        return burstSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 1f);
    }

    private void Update()
    {
        float dt = Time.deltaTime * UnitAnimationSpeed.Multiplier;
        if (dt <= 0f)
            return;

        _elapsed += dt;
        float t = Mathf.Clamp01(_elapsed / _duration);

        // Ballistic motion: launches upward, reaches apex, then drops downward under gravity
        _velocity.y += _gravity * dt;
        _worldPos.x += _velocity.x * dt;
        _worldPos.y += _velocity.y * dt;
        transform.position = _worldPos;

        // Elastic scale pop on impact: 0.35 -> 1.35 -> 0.96 -> 1.0
        if (_textRect != null)
        {
            float scale;
            if (t < 0.14f)
            {
                float k = t / 0.14f;
                scale = Mathf.Lerp(0.35f, 1.36f, 1f - (1f - k) * (1f - k));
            }
            else if (t < 0.28f)
            {
                float k = (t - 0.14f) / 0.14f;
                scale = Mathf.Lerp(1.36f, 0.96f, k);
            }
            else if (t < 0.38f)
            {
                float k = (t - 0.28f) / 0.10f;
                scale = Mathf.Lerp(0.96f, 1.0f, k);
            }
            else
            {
                scale = Mathf.Lerp(1.0f, 0.88f, (t - 0.38f) / 0.62f);
            }

            _textRect.localScale = new Vector3(scale, scale, 1f);
        }

        // Flash bright gold/white on spawn, then settle into damage/heal color
        if (_mainText != null)
        {
            float colorBlend = Mathf.Clamp01(_elapsed / 0.16f);
            _mainText.color = Color.Lerp(_flashColor, _targetColor, colorBlend);
        }

        // Fade out during the final drop phase
        if (_canvasGroup != null)
        {
            _canvasGroup.alpha = t < 0.66f
                ? 1f
                : Mathf.Clamp01(1f - (t - 0.66f) / 0.34f);
        }

        if (_elapsed >= _duration)
        {
            Destroy(gameObject);
        }
    }
}
