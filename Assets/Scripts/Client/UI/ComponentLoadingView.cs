using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Prefab-driven pixel-art component loading overlay (Assets/Resources/UI/Loading/ComponentLoadingOverlay.prefab).
/// Animates the pixel-art Golden Hourglass sprite frames and trailing ellipsis dots on Time.unscaledDeltaTime
/// while a panel/component fetches backend data — zero procedural UI hierarchy construction.
/// </summary>
public class ComponentLoadingView : MonoBehaviour
{
    public const string ResourcePrefabPath = "UI/Loading/ComponentLoadingOverlay";

    [Header("Prefab References")]
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private UnityEngine.UI.Image _scrimImage;
    [SerializeField] private RectTransform _plaqueRect;
    [SerializeField] private UnityEngine.UI.Image _hourglassImage;
    [SerializeField] private TextMeshProUGUI _labelText;

    [Header("Pixel-Art Hourglass Animation Frames")]
    [SerializeField] private Sprite[] _hourglassFrames;
    [SerializeField] private float _frameDuration = 0.28f;
    [SerializeField] private float _dotInterval = 0.36f;
    [SerializeField] private float _fadeSpeed = 9f;

    private static ComponentLoadingView _cachedPrefab;
    private static readonly Dictionary<Transform, ComponentLoadingView> _activeByContainer = new();

    private string _baseLabel = "Loading";
    private bool _isShowing;
    private float _frameTimer;
    private int _frameIndex;
    private float _dotTimer;
    private int _dotCount;
    private Vector2 _hourglassBasePos;
    private bool _capturedBasePos;

    private static readonly Color32 ScrimDimColor = new Color32(0x12, 0x0C, 0x09, 0xE8);
    private static readonly Color32 ScrimTransparentColor = new Color32(0x12, 0x0C, 0x09, 0x00);

    // -------------------------------------------------------
    // Static Helper API (Instantiates Real Unity Prefab)
    // -------------------------------------------------------

    public static ComponentLoadingView Show(
        Transform container,
        string label = "Loading",
        bool compact = false,
        bool dimBackground = true)
    {
        if (container == null)
            return null;

        if (!_activeByContainer.TryGetValue(container, out var view) || view == null)
        {
            var prefab = LoadPrefab();
            if (prefab == null)
            {
                Debug.LogWarning($"[ComponentLoadingView] Prefab not found at Resources/{ResourcePrefabPath}.");
                return null;
            }

            view = Instantiate(prefab, container, false);
            view.name = "ComponentLoadingOverlay";
            _activeByContainer[container] = view;
        }

        if (view.transform.parent != container)
            view.transform.SetParent(container, false);

        var rt = view.transform as RectTransform;
        if (rt != null)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
        }

        view.transform.SetAsLastSibling();
        view.ShowInternal(label, compact, dimBackground);
        return view;
    }

    public static void Hide(Transform container)
    {
        if (container == null)
            return;

        if (_activeByContainer.TryGetValue(container, out var view) && view != null)
        {
            view.HideInternal();
        }
    }

    public static void HideImmediate(Transform container)
    {
        if (container == null)
            return;

        if (_activeByContainer.TryGetValue(container, out var view) && view != null)
        {
            view.HideImmediateInternal();
        }
    }

    /// <summary>True while any visible part of the screen is still waiting for its data.</summary>
    public static bool AnyShowingOutside(Transform container)
    {
        foreach (var pair in _activeByContainer)
            if (pair.Key != container && pair.Value != null && pair.Value._isShowing && pair.Value.isActiveAndEnabled) return true;
        return false;
    }

    private static ComponentLoadingView LoadPrefab()
    {
        if (_cachedPrefab == null)
            _cachedPrefab = Resources.Load<ComponentLoadingView>(ResourcePrefabPath);
        return _cachedPrefab;
    }

    // -------------------------------------------------------
    // Instance Lifecycle & Pixel-Art Animation
    // -------------------------------------------------------

    private void Awake()
    {
        if (_hourglassImage != null && !_capturedBasePos)
        {
            _hourglassBasePos = _hourglassImage.rectTransform.anchoredPosition;
            _capturedBasePos = true;
        }

        if (_labelText != null && _labelText.font == null && TMP_Settings.defaultFontAsset != null)
            _labelText.font = TMP_Settings.defaultFontAsset;
    }

    private void OnDestroy()
    {
        if (transform.parent != null &&
            _activeByContainer.TryGetValue(transform.parent, out var existing) &&
            existing == this)
        {
            _activeByContainer.Remove(transform.parent);
        }
    }

    private void ShowInternal(string label, bool compact, bool dimBackground)
    {
        _baseLabel = string.IsNullOrWhiteSpace(label) ? "Loading" : label.TrimEnd('.');
        _isShowing = true;
        _frameTimer = 0f;
        _frameIndex = 0;
        _dotTimer = 0f;
        _dotCount = 1;

        if (_scrimImage != null)
        {
            _scrimImage.color = dimBackground ? (Color)ScrimDimColor : (Color)ScrimTransparentColor;
            _scrimImage.raycastTarget = dimBackground;
        }

        if (_plaqueRect != null)
        {
            float baseScale = compact ? 0.82f : 1.0f;
            // Compensate if parent container has non-uniform localScale so the pixel-art plaque never stretches/squishes!
            Vector3 parentScale = transform.parent != null ? transform.parent.localScale : Vector3.one;
            float invX = Mathf.Abs(parentScale.x) > 0.01f ? 1f / Mathf.Abs(parentScale.x) : 1f;
            float invY = Mathf.Abs(parentScale.y) > 0.01f ? 1f / Mathf.Abs(parentScale.y) : 1f;
            float compX = Mathf.Clamp(baseScale * invX, 0.55f, 1.85f);
            float compY = Mathf.Clamp(baseScale * invY, 0.55f, 1.85f);
            _plaqueRect.localScale = new Vector3(compX, compY, 1f);
        }

        ApplyFrame(0);
        UpdateLabelDots();

        if (_canvasGroup != null)
        {
            _canvasGroup.blocksRaycasts = dimBackground;
            _canvasGroup.interactable = false;
            if (!gameObject.activeSelf)
                _canvasGroup.alpha = 0f;
        }

        gameObject.SetActive(true);
    }

    private void HideInternal()
    {
        _isShowing = false;
        if (_canvasGroup != null)
            _canvasGroup.blocksRaycasts = false;
        if (!gameObject.activeInHierarchy)
            gameObject.SetActive(false);
    }

    private void HideImmediateInternal()
    {
        _isShowing = false;
        if (_canvasGroup != null)
        {
            _canvasGroup.alpha = 0f;
            _canvasGroup.blocksRaycasts = false;
        }
        gameObject.SetActive(false);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        if (_canvasGroup != null)
        {
            float targetAlpha = _isShowing ? 1f : 0f;
            _canvasGroup.alpha = Mathf.MoveTowards(_canvasGroup.alpha, targetAlpha, dt * _fadeSpeed);
            if (!_isShowing && _canvasGroup.alpha <= 0.01f)
            {
                _canvasGroup.alpha = 0f;
                gameObject.SetActive(false);
                return;
            }
        }
        else if (!_isShowing)
        {
            gameObject.SetActive(false);
            return;
        }

        // Crisp 4-frame pixel-art Hourglass cycle
        if (_hourglassFrames != null && _hourglassFrames.Length > 0 && _hourglassImage != null)
        {
            _frameTimer += dt;
            if (_frameTimer >= _frameDuration)
            {
                _frameTimer -= _frameDuration;
                _frameIndex = (_frameIndex + 1) % _hourglassFrames.Length;
                ApplyFrame(_frameIndex);
            }

            if (_capturedBasePos)
            {
                float bob = Mathf.Round(Mathf.Sin(Time.unscaledTime * 3.2f) * 2f);
                _hourglassImage.rectTransform.anchoredPosition = _hourglassBasePos + new Vector2(0f, bob);
            }
        }

        // Animated trailing dots
        _dotTimer += dt;
        if (_dotTimer >= _dotInterval)
        {
            _dotTimer -= _dotInterval;
            _dotCount = (_dotCount % 3) + 1;
            UpdateLabelDots();
        }
    }

    private void ApplyFrame(int index)
    {
        if (_hourglassImage == null || _hourglassFrames == null || _hourglassFrames.Length == 0)
            return;

        int safeIdx = Mathf.Clamp(index, 0, _hourglassFrames.Length - 1);
        if (_hourglassFrames[safeIdx] != null)
            _hourglassImage.sprite = _hourglassFrames[safeIdx];
    }

    private void UpdateLabelDots()
    {
        if (_labelText == null)
            return;

        string dots = _dotCount switch
        {
            1 => ".",
            2 => "..",
            _ => "..."
        };
        _labelText.text = _baseLabel + dots;
    }
}
