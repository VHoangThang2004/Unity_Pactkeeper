using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Huy hiệu phân loại độ tuổi 12+ có thể kéo thả tự do khi đang chạy game.
/// - Trạng thái mở rộng: banner đầy đủ (icon 12+ + dòng cảnh báo thời gian chơi).
/// - Ấn vào (không kéo) để thu nhỏ về icon tròn 12+; ấn lần nữa để mở lại.
/// - Vị trí và trạng thái thu nhỏ được nhớ trong suốt phiên chơi khi chuyển scene.
/// Gắn lên Image con nằm trong Canvas của prefab AgeRatingCanvas.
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
    [SerializeField] private float badgeHeight = 96f;
    [Tooltip("Vị trí mặc định lần đầu tiên (tính từ góc trên-trái màn hình).")]
    [SerializeField] private Vector2 defaultOffsetFromTopLeft = new Vector2(24f, -24f);
    [SerializeField] private bool startExpanded = true;
    [Tooltip("Cho phép ấn vào icon tròn để mở lại banner.")]
    [SerializeField] private bool allowReExpand = true;

    [Header("Feel")]
    [SerializeField] private float morphDuration = 0.18f;
    [SerializeField] private float dragScale = 1.06f;
    [SerializeField, Range(0f, 1f)] private float dragAlpha = 0.85f;

    // Trạng thái chia sẻ giữa các scene trong cùng một phiên chơi
    private static bool s_hasSessionState;
    private static bool s_sessionExpanded;
    private static Vector2 s_sessionTopLeft; // góc trên-trái của huy hiệu, tính trong không gian parent

    private RectTransform _rect;
    private RectTransform _parentRect;
    private Canvas _canvas;
    private Image _image;
    private CanvasGroup _group;

    private bool _expanded;
    private bool _dragging;
    private bool _draggedThisPress;

    private Vector2 _sizeFrom, _sizeTo;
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

        // Neo theo góc trên-trái, pivot ở giữa cạnh trái -> icon tròn nằm đúng chỗ của vòng tròn trong banner khi thu nhỏ
        _rect.anchorMin = _rect.anchorMax = new Vector2(0f, 1f);
        _rect.pivot = new Vector2(0f, 0.5f);

        _expanded = s_hasSessionState ? s_sessionExpanded : startExpanded;
    }

    private void Start()
    {
        ApplySprite();
        Vector2 size = TargetSize(_expanded);
        _rect.sizeDelta = size;
        _sizeFrom = _sizeTo = size;

        Vector2 topLeft = s_hasSessionState ? s_sessionTopLeft : defaultOffsetFromTopLeft;
        SetTopLeft(topLeft);
        ClampInsideParent();
        SaveSession();
    }

    private void Update()
    {
        if (_morphT < 1f)
        {
            _morphT = morphDuration <= 0.001f ? 1f : Mathf.Min(1f, _morphT + Time.unscaledDeltaTime / morphDuration);
            float e = 1f - Mathf.Pow(1f - _morphT, 3f); // ease-out cubic
            _rect.sizeDelta = Vector2.LerpUnclamped(_sizeFrom, _sizeTo, e);
            ClampInsideParent();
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
        _rect.localScale = Vector3.one * dragScale;
        _group.alpha = dragAlpha;
        _rect.SetAsLastSibling();
    }

    public void OnDrag(PointerEventData eventData)
    {
        float scale = _canvas != null ? _canvas.scaleFactor : 1f;
        if (scale <= 0f) scale = 1f;
        _rect.anchoredPosition += eventData.delta / scale;
        ClampInsideParent();
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        _dragging = false;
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
        _expanded = expanded;
        ApplySprite();
        _sizeFrom = _rect.sizeDelta;
        _sizeTo = TargetSize(_expanded);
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

    // Góc trên-trái của huy hiệu theo toạ độ anchoredPosition (anchor = top-left của parent)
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
        if (_group != null) _group.alpha = 1f;
        if (s_hasSessionState) SaveSession();
    }
}
