using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Huy hiệu phân loại độ tuổi 12+ có thể kéo thả tự do khi đang chạy game.
/// - Mặc định khi mới vào game hiện banner đầy đủ (expandedSprite).
/// - Ấn vào (không kéo) để thu nhỏ về icon tròn 12+ (collapsedSprite); ấn lần nữa để mở lại.
/// - Vị trí kéo thả và trạng thái thu nhỏ được lưu trong suốt phiên chơi khi chuyển scene.
/// </summary>
[RequireComponent(typeof(RectTransform), typeof(Image))]
public class AgeRatingBadge : MonoBehaviour,
    IPointerDownHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [Header("Sprites")]
    [Tooltip("Banner đầy đủ hiển thị khi mới vào game.")]
    [SerializeField] private Sprite expandedSprite;
    [Tooltip("Icon tròn hiển thị sau khi người chơi thu nhỏ.")]
    [SerializeField] private Sprite collapsedSprite;

    [Header("Layout")]
    [Tooltip("Chiều cao huy hiệu (đơn vị Canvas, tham chiếu 1920x1080). Chiều rộng tự tính theo tỉ lệ sprite.")]
    [SerializeField] private float badgeHeight = 88f;
    [Tooltip("Starts in the middle of the top edge, this far below it.")]
    [SerializeField] private float defaultTopMargin = 24f;
    [SerializeField] private bool startExpanded = true;
    [Tooltip("Cho phép ấn vào icon tròn để mở lại banner.")]
    [SerializeField] private bool allowReExpand = true;

    [Header("Feel")]
    [SerializeField] private float morphDuration = 0.16f;
    [SerializeField] private float dragScale = 1.06f;
    [SerializeField, Range(0f, 1f)] private float dragAlpha = 0.85f;

    // Trạng thái chia sẻ giữa các scene trong cùng một phiên chơi
    private static bool s_hasSessionState;
    private static bool s_sessionExpanded;
    private static Vector2 s_sessionTopLeft;

    private RectTransform _rect;
    private RectTransform _parentRect;
    private Canvas _canvas;
    private Image _image;
    private CanvasGroup _group;

    private bool _expanded;
    private bool _dragging;
    private bool _draggedThisPress;
    private bool _hasDragOffset;
    private Vector2 _dragPointerOffset;

    private Vector3 _scaleFrom = Vector3.one;
    private Vector3 _scaleTo = Vector3.one;
    private float _morphT = 1f;

    private void Awake()
    {
        _rect = (RectTransform)transform;
        _parentRect = _rect.parent as RectTransform;
        _canvas = GetComponentInParent<Canvas>();
        _image = GetComponent<Image>();
        _image.preserveAspect = true;
        _image.raycastTarget = true;

        _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();

        // Neo theo góc trên-trái, pivot tại mép trái giữa chiều cao để khi thu nhỏ
        // icon tròn nằm khít ngay vị trí vòng tròn 12+ trên banner mà không bị nhảy tâm.
        _rect.anchorMin = _rect.anchorMax = new Vector2(0f, 1f);
        _rect.pivot = new Vector2(0f, 0.5f);

        _expanded = s_hasSessionState ? s_sessionExpanded : startExpanded;
    }

    private void Start()
    {
        ApplySprite();
        _rect.sizeDelta = TargetSize(_expanded);
        _rect.localScale = Vector3.one;

        Vector2 topLeft = s_hasSessionState ? s_sessionTopLeft : new Vector2((_parentRect.rect.width - _rect.sizeDelta.x) / 2f, -defaultTopMargin);
        SetTopLeft(topLeft);
        ClampInsideParent();
        SaveSession();
    }

    private void Update()
    {
        if (_morphT < 1f)
        {
            _morphT = morphDuration <= 0.001f ? 1f : Mathf.Min(1f, _morphT + Time.unscaledDeltaTime / morphDuration);
            float ease = 1f - Mathf.Pow(1f - _morphT, 3f);
            _rect.localScale = Vector3.LerpUnclamped(_scaleFrom, _scaleTo, ease);
        }
    }

    // ---------------- Pointer / Drag ----------------

    public void OnPointerDown(PointerEventData eventData)
    {
        _draggedThisPress = false;
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        _dragging = true;
        _draggedThisPress = true;
        _morphT = 1f;

        if (_parentRect != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _parentRect, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
        {
            _dragPointerOffset = _rect.anchoredPosition - localPoint;
            _hasDragOffset = true;
        }
        else
        {
            _hasDragOffset = false;
        }

        _rect.localScale = Vector3.one * dragScale;
        _group.alpha = dragAlpha;
        _rect.SetAsLastSibling();
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (_hasDragOffset && _parentRect != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _parentRect, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
        {
            _rect.anchoredPosition = localPoint + _dragPointerOffset;
        }
        else
        {
            float scale = _canvas != null ? _canvas.scaleFactor : 1f;
            if (scale <= 0f) scale = 1f;
            _rect.anchoredPosition += eventData.delta / scale;
        }

        ClampInsideParent();
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        _dragging = false;
        _hasDragOffset = false;
        _rect.localScale = Vector3.one;
        _group.alpha = 1f;
        ClampInsideParent();
        SaveSession();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_draggedThisPress || _dragging) return;
        if (!_expanded && !allowReExpand) return;
        SetExpanded(!_expanded);
    }

    // ---------------- Public API ----------------

    public void SetExpanded(bool expanded)
    {
        if (_expanded == expanded) return;

        Vector2 topLeft = GetTopLeft();
        _expanded = expanded;
        ApplySprite();
        _rect.sizeDelta = TargetSize(_expanded);
        SetTopLeft(topLeft);
        ClampInsideParent();

        _scaleFrom = _expanded ? new Vector3(0.35f, 1f, 1f) : new Vector3(1.12f, 1.12f, 1f);
        _scaleTo = Vector3.one;
        _rect.localScale = _scaleFrom;
        _morphT = 0f;

        SaveSession();
    }

    // ---------------- Helpers ----------------

    private void ApplySprite()
    {
        Sprite s = _expanded ? expandedSprite : collapsedSprite;
        if (s == null) s = expandedSprite != null ? expandedSprite : collapsedSprite;
        _image.sprite = s;
    }

    private Vector2 TargetSize(bool expanded)
    {
        Sprite s = expanded ? expandedSprite : collapsedSprite;
        if (s == null) return new Vector2(badgeHeight, badgeHeight);
        float aspect = s.rect.height > 0f ? s.rect.width / s.rect.height : 1f;
        return new Vector2(badgeHeight * aspect, badgeHeight);
    }

    private Vector2 GetTopLeft()
    {
        return new Vector2(_rect.anchoredPosition.x, _rect.anchoredPosition.y + _rect.sizeDelta.y * 0.5f);
    }

    private void SetTopLeft(Vector2 topLeft)
    {
        _rect.anchoredPosition = new Vector2(topLeft.x, topLeft.y - _rect.sizeDelta.y * 0.5f);
    }

    private void ClampInsideParent()
    {
        if (_parentRect == null) return;
        Rect pr = _parentRect.rect;
        if (pr.width <= 0f || pr.height <= 0f) return;

        Vector2 size = _rect.sizeDelta;
        Vector2 p = _rect.anchoredPosition;

        float maxX = Mathf.Max(0f, pr.width - size.x);
        p.x = Mathf.Clamp(p.x, 0f, maxX);

        float halfH = size.y * 0.5f;
        float minY = -pr.height + halfH;
        float maxY = -halfH;
        p.y = minY > maxY ? maxY : Mathf.Clamp(p.y, minY, maxY);

        _rect.anchoredPosition = p;
    }

    private void SaveSession()
    {
        s_hasSessionState = true;
        s_sessionExpanded = _expanded;
        s_sessionTopLeft = GetTopLeft();
    }

    private void OnDisable()
    {
        if (_rect == null) return;
        _rect.localScale = Vector3.one;
        _morphT = 1f;
        if (_group != null) _group.alpha = 1f;
        if (s_hasSessionState) SaveSession();
    }
}
