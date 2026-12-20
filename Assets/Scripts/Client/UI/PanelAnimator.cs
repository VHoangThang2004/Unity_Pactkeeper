using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Reusable panel open/close animator.
/// Attach this component directly to a panel GameObject.
///
/// SETUP: Add this component → Unity auto-adds CanvasGroup via [RequireComponent].
/// Panel does NOT need to be active at edit time.
/// Visibility is controlled via CanvasGroup (alpha/blocksRaycasts) so
/// the GameObject stays active and coroutines always work.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]  // Unity auto-adds CanvasGroup, solves MissingComponentException
public class PanelAnimator : MonoBehaviour
{
    // ── Types ─────────────────────────────────────────────────────────────────

    public enum AnimationType { Fade, Rise, Pan }
    public enum PanDirection  { Left, Right, Up, Down }

    // ── Inspector ─────────────────────────────────────────────────────────────

    [Header("Animation")]
    [SerializeField] public AnimationType openAnimation  = AnimationType.Rise;
    [SerializeField] public AnimationType closeAnimation = AnimationType.Fade;
    [SerializeField] private PanDirection panDirection   = PanDirection.Down;

    [Header("Timing")]
    [SerializeField] private float openDuration  = 0.25f;
    [SerializeField] private float closeDuration = 0.18f;

    [Header("Rise / Pan offset (pixels)")]
    [SerializeField] private float slideDistance = 40f;

    [Header("Modal Backdrop")]
    [Tooltip("Automatically renders a unified full-screen dark translucent scrim behind top-level Canvas modals, fading smoothly in lockstep with the panel.")]
    [SerializeField] private bool autoModalBackdrop = true;

    private static readonly Color32 UnifiedBackdropColor = new Color32(0x08, 0x06, 0x0A, 0xBF); // 75% dark translucent scrim

    // ── Runtime ───────────────────────────────────────────────────────────────

    private CanvasGroup   _cg;
    private RectTransform _rect;
    private Coroutine     _current;
    private Vector2       _restPosition;
    private bool          _restCaptured;
    private GameObject    _modalBackdrop;
    private CanvasGroup   _backdropCg;
    private Image         _backdropImage;
    private bool          _hasOutsideClickSibling;

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    void Awake()
    {
        _rect = GetComponent<RectTransform>();
        _cg   = GetComponent<CanvasGroup>();
        CaptureRest();
        SnapHidden();
    }

    void OnDisable()
    {
        if (_modalBackdrop != null)
            SetBackdropState(0f, false);
    }

    void OnDestroy()
    {
        if (_modalBackdrop != null)
        {
            Destroy(_modalBackdrop);
            _modalBackdrop = null;
            _backdropCg = null;
            _backdropImage = null;
        }
    }

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>Show panel with open animation.</summary>
    public void Open(Action onComplete = null)
    {
        // Ensure GO is active — needed only the very first call
        // after scene load when panel starts inactive in the Editor.
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        // Re-fetch in case Awake hasn't run yet on this GO
        // (possible if Open() is called from another script's Awake)
        if (_cg == null)
        {
            _rect = GetComponent<RectTransform>();
            _cg   = GetComponent<CanvasGroup>();
        }
        CaptureRest();
        EnsureModalBackdrop();

        StopCurrent();
        SnapHidden();
        if (_modalBackdrop != null)
            SetBackdropState(0f, true);

        _current = StartCoroutine(AnimateIn(openAnimation, openDuration, () =>
        {
            _cg.interactable   = true;
            _cg.blocksRaycasts = true;
            if (_modalBackdrop != null)
                SetBackdropState(1f, true);
            onComplete?.Invoke();
        }));
    }

    /// <summary>
    /// Hide panel with close animation.
    /// GO stays active — alpha + blocksRaycasts handle visibility.
    /// </summary>
    public void Close(MonoBehaviour owner = null, Action onComplete = null)
    {
        // Re-fetch in case Awake hasn't run yet
        if (_cg == null)
        {
            _rect = GetComponent<RectTransform>();
            _cg   = GetComponent<CanvasGroup>();
        }
        CaptureRest();

        if (_cg == null)
        {
            // Absolute fallback: no CanvasGroup at all
            gameObject.SetActive(false);
            onComplete?.Invoke();
            return;
        }

        StopCurrent();
        _cg.interactable   = false;
        _cg.blocksRaycasts = false;

        _current = StartCoroutine(AnimateOut(closeAnimation, closeDuration, () =>
        {
            SnapHidden();
            _current = null;
            onComplete?.Invoke();
        }));
    }

    /// <summary>Instant hide — safe to call from any Awake().</summary>
    public void HideImmediate()
    {
        if (_cg == null)
        {
            _rect = GetComponent<RectTransform>();
            _cg   = GetComponent<CanvasGroup>();
        }
        CaptureRest();

        StopCurrent();
        SnapHidden();
        // Never SetActive(false) — keep GO active for coroutines
    }

    public bool IsVisible => _cg != null && _cg.alpha > 0f;

    // ── Helpers ───────────────────────────────────────────────────────────────

    void SnapHidden()
    {
        if (_cg == null) return;
        _cg.alpha          = 0f;
        _cg.interactable   = false;
        _cg.blocksRaycasts = false;
        if (_rect != null) _rect.anchoredPosition = _restPosition;
        if (_modalBackdrop != null)
            SetBackdropState(0f, false);
    }

    bool ShouldUseModalBackdrop()
    {
        if (!autoModalBackdrop || transform.parent == null)
            return false;

        // Only top-level modal panels sitting directly under a dedicated modal Canvas
        if (transform.parent.GetComponent<Canvas>() == null)
            return false;

        if (gameObject.name.StartsWith("DetailPanel_", StringComparison.OrdinalIgnoreCase))
            return false;

        // Skip if this panel already contains its own full-screen dark scrim child (e.g. MatchPanel)
        for (int i = 0; i < transform.childCount; i++)
        {
            var child = transform.GetChild(i);
            if (child == null || !child.gameObject.activeSelf) continue;
            var img = child.GetComponent<Image>();
            var crt = child as RectTransform;
            if (img != null && img.sprite == null && crt != null &&
                img.color.r < 0.15f && img.color.g < 0.15f && img.color.b < 0.15f && img.color.a > 0.35f &&
                (crt.rect.width > 1200f || crt.sizeDelta.x > 1200f) &&
                (crt.rect.height > 700f || crt.sizeDelta.y > 700f))
            {
                return false;
            }
        }
        return true;
    }

    void EnsureModalBackdrop()
    {
        if (!ShouldUseModalBackdrop())
            return;

        Transform parent = transform.parent;
        _hasOutsideClickSibling = false;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform sib = parent.GetChild(i);
            if (sib != null && sib != transform && sib.name.IndexOf("OutsideClick", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _hasOutsideClickSibling = true;
                break;
            }
        }

        if (_modalBackdrop == null)
        {
            string scrimName = $"{gameObject.name}_ModalBackdrop";
            Transform existing = parent.Find(scrimName);
            if (existing != null)
            {
                _modalBackdrop = existing.gameObject;
                _backdropImage = _modalBackdrop.GetComponent<Image>();
                _backdropCg    = _modalBackdrop.GetComponent<CanvasGroup>();
            }
            else
            {
                _modalBackdrop = new GameObject(scrimName, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
                _modalBackdrop.transform.SetParent(parent, false);

                var rt = _modalBackdrop.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.localScale = Vector3.one;

                _backdropImage = _modalBackdrop.GetComponent<Image>();
                _backdropImage.color = UnifiedBackdropColor;

                _backdropCg = _modalBackdrop.GetComponent<CanvasGroup>();
                _backdropCg.interactable = false;
            }
        }

        if (_backdropImage != null)
            _backdropImage.raycastTarget = !_hasOutsideClickSibling;

        // Always keep strictly behind both any OutsideClick catcher and the modal itself
        _modalBackdrop.transform.SetAsFirstSibling();
    }

    void SetBackdropState(float alpha, bool visible)
    {
        if (_modalBackdrop == null) return;
        if (_modalBackdrop.activeSelf != visible)
            _modalBackdrop.SetActive(visible);
        if (_backdropCg != null)
        {
            _backdropCg.alpha = alpha;
            _backdropCg.blocksRaycasts = visible && !_hasOutsideClickSibling;
        }
        if (visible)
            _modalBackdrop.transform.SetAsFirstSibling();
    }

    void CaptureRest()
    {
        if (_restCaptured || _rect == null) return;
        _restPosition = _rect.anchoredPosition;
        _restCaptured = true;
    }

    void StopCurrent()
    {
        if (_current == null) return;
        StopCoroutine(_current);
        _current = null;
    }

    // ── Coroutines ────────────────────────────────────────────────────────────

    IEnumerator AnimateIn(AnimationType type, float duration, Action onComplete)
    {
        Vector2 startPos = _restPosition + StartOffset(type);
        float elapsed = 0f;

        _cg.alpha = 0f;
        if (_rect != null) _rect.anchoredPosition = startPos;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            _cg.alpha = t;
            if (_modalBackdrop != null)
                SetBackdropState(t, true);
            if (_rect != null && type != AnimationType.Fade)
                _rect.anchoredPosition = Vector2.LerpUnclamped(startPos, _restPosition, t);
            yield return null;
        }

        _cg.alpha = 1f;
        if (_modalBackdrop != null)
            SetBackdropState(1f, true);
        if (_rect != null) _rect.anchoredPosition = _restPosition;
        onComplete?.Invoke();
    }

    IEnumerator AnimateOut(AnimationType type, float duration, Action onComplete)
    {
        Vector2 endPos = _restPosition + EndOffset(type);
        Vector2 from = _rect != null ? _rect.anchoredPosition : _restPosition;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            _cg.alpha = 1f - t;
            if (_modalBackdrop != null)
                SetBackdropState(1f - t, true);
            if (_rect != null && type != AnimationType.Fade)
                _rect.anchoredPosition = Vector2.LerpUnclamped(from, endPos, t);
            yield return null;
        }

        SnapHidden();
        onComplete?.Invoke();
    }

    // ── Offset helpers ────────────────────────────────────────────────────────

    Vector2 StartOffset(AnimationType type)
    {
        switch (type)
        {
            case AnimationType.Rise: return new Vector2(0f, -slideDistance);
            case AnimationType.Pan:  return PanOffset(-slideDistance);
            default:                 return Vector2.zero;
        }
    }

    Vector2 EndOffset(AnimationType type)
    {
        switch (type)
        {
            case AnimationType.Rise: return new Vector2(0f, -slideDistance);
            case AnimationType.Pan:  return PanOffset(slideDistance);
            default:                 return Vector2.zero;
        }
    }

    Vector2 PanOffset(float distance)
    {
        switch (panDirection)
        {
            case PanDirection.Left:  return new Vector2(-distance, 0f);
            case PanDirection.Right: return new Vector2( distance, 0f);
            case PanDirection.Up:    return new Vector2(0f,  distance);
            default:                 return new Vector2(0f, -distance);
        }
    }
}
