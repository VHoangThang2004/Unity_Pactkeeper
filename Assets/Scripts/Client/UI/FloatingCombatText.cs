using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Self-contained world-space floating combat number that pops upward with an elastic scale punch
/// and arcs back downward under gravity before fading out.
/// Survives independently in the match scene even if the target unit is eliminated on that hit.
/// </summary>
public class FloatingCombatText : MonoBehaviour
{
    public const float HealDuration = 0.85f;
    public const float DamageDuration = 0.82f;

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
        TMP_FontAsset fontAsset = null)
    {
        if (amount <= 0)
            return;

        var rootGo = new GameObject(isHeal ? $"FloatingHeal_+{amount}" : $"FloatingDmg_-{amount}");
        if (targetScene.IsValid() && rootGo.scene != targetScene)
            SceneManager.MoveGameObjectToScene(rootGo, targetScene);

        // Slight horizontal jitter so multi-hit skills never stack identically
        float jitterX = Random.Range(-0.14f, 0.14f);
        float jitterY = Random.Range(-0.04f, 0.06f);
        rootGo.transform.position = worldPosition + new Vector3(jitterX, jitterY, 0f);

        var canvas = rootGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 28;

        var canvasRt = rootGo.GetComponent<RectTransform>();
        canvasRt.sizeDelta = new Vector2(220f, 90f);
        canvasRt.localScale = new Vector3(0.01f, 0.01f, 1f);

        var cg = rootGo.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;
        cg.interactable = false;

        var textGo = new GameObject("Label", typeof(RectTransform));
        textGo.transform.SetParent(rootGo.transform, false);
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
        float baseFontSize = isHeal
            ? 34f
            : Mathf.Clamp(34f + (amount - 1) * 3.5f, 34f, 48f);
        tmp.fontSize = baseFontSize;
        tmp.text = isHeal ? $"+{amount}" : $"-{amount}";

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
        popup._textRect = textRt;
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
            // Snappy ballistic pop up + gravity drop down for damage
            float dirX = Random.value < 0.5f ? -1f : 1f;
            popup._velocity = new Vector2(dirX * Random.Range(0.28f, 0.62f), Random.Range(2.25f, 2.65f));
            popup._gravity = -8.4f;
            popup._duration = DamageDuration;
            popup._targetColor = amount >= 3
                ? new Color(1f, 0.24f, 0.22f, 1f)
                : new Color(1f, 0.36f, 0.24f, 1f);
            popup._flashColor = new Color(1f, 0.96f, 0.68f, 1f);
        }

        tmp.color = popup._flashColor;
        textRt.localScale = Vector3.one * 0.35f;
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
