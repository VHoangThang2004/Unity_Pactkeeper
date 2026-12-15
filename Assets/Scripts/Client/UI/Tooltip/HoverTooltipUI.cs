using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Unified client-side Hover Tooltip / Contextual Mini-HUD overlay.
/// Auto-bootstraps on a dedicated DontDestroyOnLoad Canvas (sortingOrder 500: above HUD/UnitConfig/Shop,
/// strictly below TutorialDialogBox 960-1005 and StoryWinOverlay 5000).
/// Zero raycast blocking, New Input System ONLY, screen-bounds clamped on 1920x1080.
/// </summary>
public class HoverTooltipUI : MonoBehaviour
{
    private const string DefaultPrefabResourcePath = "UI/HoverTooltip";
    private const float CursorOffsetX = 18f;
    private const float CursorOffsetY = 18f;

    private static readonly Color32 PanelFillColor   = new Color32(0x1A, 0x16, 0x14, 0xF0); // #1A1614 @ ~94%
    private static readonly Color32 BorderGoldColor  = new Color32(0xC8, 0xA2, 0x52, 0xFF); // #C8A252
    private static readonly Color32 OuterEdgeColor   = new Color32(0x0B, 0x09, 0x08, 0xE6);
    private static readonly Color32 InnerBevelColor  = new Color32(0x36, 0x2C, 0x20, 0xC0);
    private static readonly Color32 DividerColor     = new Color32(0xC8, 0xA2, 0x52, 0x55);
    private static readonly Color32 TitleColor       = new Color32(0xFA, 0xF0, 0xD7, 0xFF);
    private static readonly Color32 StatsColor       = new Color32(0xE8, 0xD2, 0x9C, 0xFF);
    private static readonly Color32 BodyColor        = new Color32(0xE4, 0xDE, 0xD3, 0xFF);
    private static readonly Color32 FooterColor      = new Color32(0x9E, 0x95, 0x89, 0xFF);
    private static readonly Color32 HighlightBgColor = new Color32(0x2A, 0x22, 0x18, 0xCC);

    private static HoverTooltipUI _instance;
    private static Sprite _panelBorderSprite;
    private static Sprite _badgePillSprite;

    [Header("Layout & Behavior")]
    [SerializeField] private int sortingOrder = 500;
    [SerializeField] private float minWidth = 260f;
    [SerializeField] private float maxWidth = 330f;
    [SerializeField] private float screenPadding = 16f;
    [SerializeField] private float anchorGap = 12f;
    [SerializeField] private float fadeInDuration = 0.08f;

    [Header("Prefab View Refs (Assets/Resources/UI/HoverTooltip.prefab)")]
    [SerializeField] private Canvas _canvas;
    [SerializeField] private RectTransform _panelRect;
    [SerializeField] private Image _panelBackgroundImage;
    [SerializeField] private LayoutElement _panelLayout;
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private TextMeshProUGUI _titleText;
    [SerializeField] private GameObject _badgeRoot;
    [SerializeField] private Image _badgeBg;
    [SerializeField] private TextMeshProUGUI _badgeText;
    [SerializeField] private GameObject _dividerObj;
    [SerializeField] private TextMeshProUGUI _statsText;
    [SerializeField] private TextMeshProUGUI _bodyText;
    [SerializeField] private GameObject _highlightRoot;
    [SerializeField] private Image _highlightBg;
    [SerializeField] private TextMeshProUGUI _highlightText;
    [SerializeField] private TextMeshProUGUI _footerText;

    private RectTransform _canvasRect;

    private object _currentOwner;
    private Func<TooltipData> _dataProvider;
    private TooltipData _activeData;
    private bool _hasRequest;
    private bool _isShowing;
    private float _delayRemaining;
    private float _fadeElapsed;
    private float _refreshTimer;

    public static HoverTooltipUI Instance
    {
        get
        {
            if (_instance == null && !Application.isBatchMode)
                CreateInstance();
            return _instance;
        }
    }

    public static bool IsVisible => _instance != null && _instance._isShowing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Application.isBatchMode) return;
        if (_instance == null)
            CreateInstance();
    }

    private static void CreateInstance()
    {
        var existing = FindAnyObjectByType<HoverTooltipUI>();
        if (existing != null)
        {
            _instance = existing;
            return;
        }

        HoverTooltipUI prefab = Resources.Load<HoverTooltipUI>(DefaultPrefabResourcePath);
        if (prefab != null)
        {
            var inst = Instantiate(prefab);
            inst.name = "HoverTooltipUI_Canvas";
            DontDestroyOnLoad(inst.gameObject);
            _instance = inst;
            return;
        }

        var root = new GameObject("HoverTooltipUI_Canvas");
        DontDestroyOnLoad(root);
        _instance = root.AddComponent<HoverTooltipUI>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        if (HasPrefabViewRefs())
            ConfigurePrefabOverlayUI();
        else
            BuildOverlayUI();
        SceneManager.sceneLoaded += OnSceneLoaded;
        HideImmediate();
    }

    private bool HasPrefabViewRefs()
    {
        return _panelRect != null &&
               _titleText != null &&
               _badgeRoot != null &&
               _badgeBg != null &&
               _badgeText != null &&
               _dividerObj != null &&
               _statsText != null &&
               _bodyText != null &&
               _highlightRoot != null &&
               _highlightBg != null &&
               _highlightText != null &&
               _footerText != null;
    }

    private void ConfigurePrefabOverlayUI()
    {
        if (_canvas == null)
            _canvas = GetComponent<Canvas>();
        if (_canvas != null)
        {
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = sortingOrder;
        }

        _canvasRect = gameObject.GetComponent<RectTransform>();

        if (_canvasGroup == null && _panelRect != null)
            _canvasGroup = _panelRect.GetComponent<CanvasGroup>() ?? _panelRect.gameObject.AddComponent<CanvasGroup>();
        if (_canvasGroup != null)
        {
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;
            _canvasGroup.ignoreParentGroups = true;
        }

        if (_panelLayout == null && _panelRect != null)
            _panelLayout = _panelRect.GetComponent<LayoutElement>() ?? _panelRect.gameObject.AddComponent<LayoutElement>();
        if (_panelLayout != null)
        {
            _panelLayout.minWidth = minWidth;
            _panelLayout.preferredWidth = minWidth;
        }

        if (_panelBackgroundImage == null && _panelRect != null)
            _panelBackgroundImage = _panelRect.GetComponent<Image>();
        if (_panelBackgroundImage != null && _panelBackgroundImage.sprite == null)
        {
            _panelBackgroundImage.sprite = GetOrCreatePanelBorderSprite();
            _panelBackgroundImage.type = Image.Type.Sliced;
        }

        if (_badgeBg != null && _badgeBg.sprite == null)
        {
            _badgeBg.sprite = GetOrCreateBadgePillSprite();
            _badgeBg.type = Image.Type.Sliced;
        }

        if (_highlightBg != null && _highlightBg.sprite == null)
        {
            _highlightBg.sprite = GetOrCreateBadgePillSprite();
            _highlightBg.type = Image.Type.Sliced;
        }

        EnsureFontAssigned();
        DisableAllRaycasts(gameObject);
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        HideImmediate();
    }

    // -------------------------------------------------------
    // Public Static API
    // -------------------------------------------------------

    public static void Show(object owner, TooltipData data, float delaySeconds = 0.08f)
    {
        if (Application.isBatchMode || owner == null || !data.HasContent) return;
        Instance?.ShowInternal(owner, () => data, delaySeconds, forceImmediateIfSameOwner: false);
    }

    public static void Show(object owner, Func<TooltipData> provider, float delaySeconds = 0.08f)
    {
        if (Application.isBatchMode || owner == null || provider == null) return;
        Instance?.ShowInternal(owner, provider, delaySeconds, forceImmediateIfSameOwner: false);
    }

    public static void RefreshIfOwner(object owner, Func<TooltipData> provider)
    {
        if (Application.isBatchMode || _instance == null || owner == null || provider == null) return;
        if (!ReferenceEquals(_instance._currentOwner, owner)) return;
        _instance._dataProvider = provider;
        if (_instance._isShowing)
            _instance.ApplyProviderDataAndPosition();
    }

    public static void Hide()
    {
        if (_instance != null)
            _instance.HideImmediate();
    }

    public static void HideIfOwner(object owner)
    {
        if (_instance == null || owner == null) return;
        if (ReferenceEquals(_instance._currentOwner, owner))
            _instance.HideImmediate();
    }

    // -------------------------------------------------------
    // Internal State & Lifecycle
    // -------------------------------------------------------

    private void ShowInternal(object owner, Func<TooltipData> provider, float delaySeconds, bool forceImmediateIfSameOwner)
    {
        bool sameOwner = ReferenceEquals(_currentOwner, owner);
        _currentOwner = owner;
        _dataProvider = provider;
        _hasRequest = true;
        _refreshTimer = 0f;

        if (sameOwner && _isShowing)
        {
            ApplyProviderDataAndPosition();
            return;
        }

        _isShowing = false;
        _fadeElapsed = 0f;
        _delayRemaining = forceImmediateIfSameOwner ? 0f : Mathf.Max(0f, delaySeconds);

        if (_delayRemaining <= 0.0001f)
            RevealNow();
        else
            SetPanelHiddenVisual();
    }

    private void HideImmediate()
    {
        _hasRequest = false;
        _isShowing = false;
        _currentOwner = null;
        _dataProvider = null;
        _delayRemaining = 0f;
        _fadeElapsed = 0f;
        SetPanelHiddenVisual();
    }

    private void SetPanelHiddenVisual()
    {
        if (_canvasGroup != null)
            _canvasGroup.alpha = 0f;
        if (_panelRect != null && _panelRect.gameObject.activeSelf)
            _panelRect.gameObject.SetActive(false);
    }

    private void RevealNow()
    {
        if (!IsOwnerStillAlive(_currentOwner) || _dataProvider == null)
        {
            HideImmediate();
            return;
        }

        if (!ApplyProviderDataAndPosition())
        {
            HideImmediate();
            return;
        }

        _isShowing = true;
        _fadeElapsed = 0f;
        if (_canvasGroup != null)
            _canvasGroup.alpha = 0f;
    }

    private void Update()
    {
        if (!_hasRequest)
            return;

        // Owner destroyed or disabled -> immediately kill orphan tooltip
        if (!IsOwnerStillAlive(_currentOwner))
        {
            HideImmediate();
            return;
        }

        // Dismiss immediately on scroll wheel or mouse button click (New Input System ONLY)
        if (ShouldDismissFromInput())
        {
            HideImmediate();
            return;
        }

        float dt = Time.unscaledDeltaTime;

        if (!_isShowing)
        {
            _delayRemaining -= dt;
            if (_delayRemaining <= 0f)
                RevealNow();
            return;
        }

        // Smooth fade-in
        if (_fadeElapsed < fadeInDuration && _canvasGroup != null)
        {
            _fadeElapsed += dt;
            _canvasGroup.alpha = fadeInDuration > 0.0001f ? Mathf.Clamp01(_fadeElapsed / fadeInDuration) : 1f;
        }

        // Periodically refresh dynamic content while visible (e.g. countdowns / SP updates)
        _refreshTimer += dt;
        if (_refreshTimer >= 0.25f)
        {
            _refreshTimer = 0f;
            if (!ApplyProviderDataAndPosition())
            {
                HideImmediate();
                return;
            }
        }
        else if (_activeData.AnchorRect == null)
        {
            PositionPanel(_activeData);
        }
    }

    private static bool IsOwnerStillAlive(object owner)
    {
        if (owner == null) return false;
        if (owner is UnityEngine.Object unityObj)
        {
            if (unityObj == null) return false;
            if (unityObj is Behaviour beh) return beh.isActiveAndEnabled;
            if (unityObj is Component comp) return comp.gameObject != null && comp.gameObject.activeInHierarchy;
            if (unityObj is GameObject go) return go.activeInHierarchy;
        }
        return true;
    }

    private static bool ShouldDismissFromInput()
    {
#if ENABLE_INPUT_SYSTEM
        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.scroll.ReadValue().sqrMagnitude > 0.01f)
                return true;
            if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
                return true;
        }
#endif
        return false;
    }

    private static bool TryGetPointerScreenPosition(out Vector2 screenPos)
    {
#if ENABLE_INPUT_SYSTEM
        var mouse = Mouse.current;
        if (mouse != null)
        {
            screenPos = mouse.position.ReadValue();
            return true;
        }
#endif
        screenPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        return false;
    }

    // -------------------------------------------------------
    // Content & Clamped Positioning
    // -------------------------------------------------------

    private bool ApplyProviderDataAndPosition()
    {
        if (_dataProvider == null || _panelRect == null)
            return false;

        TooltipData data;
        try
        {
            data = _dataProvider.Invoke();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[HoverTooltipUI] Provider error: {ex.Message}");
            return false;
        }

        if (!data.HasContent)
            return false;

        _activeData = data;
        EnsureFontAssigned();

        if (!_panelRect.gameObject.activeSelf)
            _panelRect.gameObject.SetActive(true);

        // Title
        bool hasTitle = !string.IsNullOrWhiteSpace(data.Title);
        _titleText.gameObject.SetActive(hasTitle);
        _titleText.text = hasTitle ? data.Title : string.Empty;

        // Badge
        bool hasBadge = !string.IsNullOrWhiteSpace(data.BadgeText);
        _badgeRoot.SetActive(hasBadge);
        if (hasBadge)
        {
            Color badgeCol = data.BadgeColor.a > 0.01f ? data.BadgeColor : TooltipData.NeutralBadgeColor;
            _badgeText.text = data.BadgeText.ToUpperInvariant();
            _badgeText.color = badgeCol;
            _badgeBg.color = new Color(badgeCol.r * 0.22f, badgeCol.g * 0.22f, badgeCol.b * 0.22f, 0.92f);
        }

        // Stats line
        bool hasStats = !string.IsNullOrWhiteSpace(data.StatsLine);
        _statsText.gameObject.SetActive(hasStats);
        _statsText.text = hasStats ? data.StatsLine : string.Empty;

        // Body
        bool hasBody = !string.IsNullOrWhiteSpace(data.BodyText);
        _bodyText.gameObject.SetActive(hasBody);
        _bodyText.text = hasBody ? data.BodyText : string.Empty;

        // Highlight callout
        bool hasHighlight = !string.IsNullOrWhiteSpace(data.HighlightLine);
        _highlightRoot.SetActive(hasHighlight);
        if (hasHighlight)
        {
            Color hiCol = data.HighlightColor.a > 0.01f ? data.HighlightColor : TooltipData.ForecastGoldColor;
            _highlightText.text = data.HighlightLine;
            _highlightText.color = hiCol;
            _highlightBg.color = new Color(
                Mathf.Lerp(0.14f, hiCol.r, 0.16f),
                Mathf.Lerp(0.11f, hiCol.g, 0.14f),
                Mathf.Lerp(0.09f, hiCol.b, 0.14f),
                0.88f);
        }

        // Footer hint
        bool hasFooter = !string.IsNullOrWhiteSpace(data.FooterHint);
        _footerText.gameObject.SetActive(hasFooter);
        _footerText.text = hasFooter ? data.FooterHint : string.Empty;

        // Divider only if header AND at least one lower block exist
        bool hasHeader = hasTitle || hasBadge;
        bool hasLower = hasStats || hasBody || hasHighlight || hasFooter;
        _dividerObj.SetActive(hasHeader && hasLower);

        // Compute ideal width clamped strictly between MinWidth (260) and MaxWidth (330)
        float desiredWidth = ComputeClampedWidth(data);
        _panelLayout.preferredWidth = desiredWidth;
        _panelRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, desiredWidth);

        // Force layout rebuild BEFORE calculating clamped coordinates
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_panelRect);

        PositionPanel(data);
        return true;
    }

    private float ComputeClampedWidth(TooltipData data)
    {
        float longest = minWidth;

        // Rough width estimate from richest line lengths so short cards stay crisp ~270px and detailed cards use maxWidth
        int titleLen = (data.Title?.Length ?? 0) + (data.BadgeText?.Length ?? 0) + 4;
        if (titleLen > 24) longest = Mathf.Max(longest, Mathf.Lerp(minWidth, maxWidth, 0.55f));
        if (titleLen > 30) longest = maxWidth;

        int statsLen = StripRichTextLength(data.StatsLine);
        if (statsLen > 28) longest = Mathf.Max(longest, Mathf.Lerp(minWidth, maxWidth, 0.68f));
        if (statsLen > 34) longest = maxWidth;

        int bodyLen = StripRichTextLength(data.BodyText);
        if (bodyLen > 70) longest = Mathf.Max(longest, Mathf.Lerp(minWidth, maxWidth, 0.78f));
        if (bodyLen > 105) longest = maxWidth;

        int hiLen = StripRichTextLength(data.HighlightLine);
        if (hiLen > 30) longest = maxWidth;

        return Mathf.Clamp(longest, minWidth, maxWidth);
    }

    private static int StripRichTextLength(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int len = 0;
        bool inTag = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '<') { inTag = true; continue; }
            if (c == '>') { inTag = false; continue; }
            if (!inTag) len++;
        }
        return len;
    }

    private void PositionPanel(TooltipData data)
    {
        if (_canvasRect == null || _panelRect == null)
            return;

        Vector2 canvasSize = _canvasRect.rect.size;
        Vector2 halfCanvas = canvasSize * 0.5f;
        Vector2 panelSize = _panelRect.rect.size;

        // Panel pivot is (0.5, 0.5) so bounds are symmetric around anchoredPosition
        float halfW = panelSize.x * 0.5f;
        float halfH = panelSize.y * 0.5f;
        float minX = -halfCanvas.x + screenPadding + halfW;
        float maxX =  halfCanvas.x - screenPadding - halfW;
        float minY = -halfCanvas.y + screenPadding + halfH;
        float maxY =  halfCanvas.y - screenPadding - halfH;

        Vector2 targetPos;

        if (data.AnchorRect != null && data.AnchorRect.gameObject.activeInHierarchy)
        {
            GetRectCanvasBounds(data.AnchorRect, out Vector2 anchorMin, out Vector2 anchorMax);
            float centerX = (anchorMin.x + anchorMax.x) * 0.5f;

            float aboveY = anchorMax.y + anchorGap + halfH;
            float belowY = anchorMin.y - anchorGap - halfH;

            bool fitsAbove = aboveY <= maxY;
            bool fitsBelow = belowY >= minY;

            float chosenY;
            if (data.PreferDockBelow)
                chosenY = fitsBelow ? belowY : (fitsAbove ? aboveY : belowY);
            else
                chosenY = fitsAbove ? aboveY : (fitsBelow ? belowY : aboveY);

            targetPos = new Vector2(centerX, chosenY);
        }
        else
        {
            TryGetPointerScreenPosition(out Vector2 screenPos);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPos, null, out Vector2 localCursor);

            float rightX = localCursor.x + CursorOffsetX + halfW;
            float leftX  = localCursor.x - CursorOffsetX - halfW;
            float chosenX = (rightX <= maxX) ? rightX : leftX;

            float belowY = localCursor.y - CursorOffsetY - halfH;
            float aboveY = localCursor.y + CursorOffsetY + halfH;
            float chosenY = (belowY >= minY) ? belowY : aboveY;

            targetPos = new Vector2(chosenX, chosenY);
        }

        // Strict screen-bounds clamping with 16px safety margin
        targetPos.x = (minX <= maxX) ? Mathf.Clamp(targetPos.x, minX, maxX) : 0f;
        targetPos.y = (minY <= maxY) ? Mathf.Clamp(targetPos.y, minY, maxY) : 0f;

        _panelRect.anchoredPosition = new Vector2(Mathf.Round(targetPos.x), Mathf.Round(targetPos.y));
    }

    private void GetRectCanvasBounds(RectTransform target, out Vector2 minLocal, out Vector2 maxLocal)
    {
        Vector3[] worldCorners = new Vector3[4];
        target.GetWorldCorners(worldCorners);

        Canvas sourceCanvas = target.GetComponentInParent<Canvas>();
        Camera sourceCam = (sourceCanvas != null && sourceCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? sourceCanvas.worldCamera
            : null;

        minLocal = new Vector2(float.MaxValue, float.MaxValue);
        maxLocal = new Vector2(float.MinValue, float.MinValue);

        for (int i = 0; i < 4; i++)
        {
            Vector2 screenPt = RectTransformUtility.WorldToScreenPoint(sourceCam, worldCorners[i]);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPt, null, out Vector2 localPt);
            if (localPt.x < minLocal.x) minLocal.x = localPt.x;
            if (localPt.y < minLocal.y) minLocal.y = localPt.y;
            if (localPt.x > maxLocal.x) maxLocal.x = localPt.x;
            if (localPt.y > maxLocal.y) maxLocal.y = localPt.y;
        }
    }

    // -------------------------------------------------------
    // Procedural Pixel-Art Overlay Construction (Zero Raycast)
    // -------------------------------------------------------

    private void BuildOverlayUI()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = sortingOrder;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Intentionally NO GraphicRaycaster on this overlay Canvas!
        _canvasRect = gameObject.GetComponent<RectTransform>();

        // Root Tooltip Panel
        var panelObj = new GameObject("TooltipPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
        panelObj.transform.SetParent(transform, false);

        _panelRect = panelObj.GetComponent<RectTransform>();
        _panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        _panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        _panelRect.pivot = new Vector2(0.5f, 0.5f);

        _canvasGroup = panelObj.GetComponent<CanvasGroup>();
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.interactable = false;
        _canvasGroup.ignoreParentGroups = true;

        var panelImg = panelObj.GetComponent<Image>();
        panelImg.sprite = GetOrCreatePanelBorderSprite();
        panelImg.type = Image.Type.Sliced;
        panelImg.color = Color.white;
        panelImg.raycastTarget = false;

        var vlg = panelObj.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(13, 13, 10, 10);
        vlg.spacing = 5f;
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = panelObj.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        _panelLayout = panelObj.GetComponent<LayoutElement>();
        _panelLayout.minWidth = minWidth;
        _panelLayout.preferredWidth = minWidth;

        // Header Row (Title + Badge Pill)
        var headerObj = new GameObject("HeaderRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        headerObj.transform.SetParent(panelObj.transform, false);
        var hlg = headerObj.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        _titleText = CreateText("TitleText", headerObj.transform, 17f, TitleColor, FontStyles.Bold);
        var titleLe = _titleText.gameObject.AddComponent<LayoutElement>();
        titleLe.flexibleWidth = 1f;

        _badgeRoot = new GameObject("BadgePill", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        _badgeRoot.transform.SetParent(headerObj.transform, false);
        _badgeBg = _badgeRoot.GetComponent<Image>();
        _badgeBg.sprite = GetOrCreateBadgePillSprite();
        _badgeBg.type = Image.Type.Sliced;
        _badgeBg.raycastTarget = false;
        var badgeHlg = _badgeRoot.GetComponent<HorizontalLayoutGroup>();
        badgeHlg.padding = new RectOffset(6, 6, 2, 2);
        badgeHlg.childAlignment = TextAnchor.MiddleCenter;
        badgeHlg.childControlWidth = true;
        badgeHlg.childControlHeight = true;
        badgeHlg.childForceExpandWidth = false;
        badgeHlg.childForceExpandHeight = false;
        var badgeLe = _badgeRoot.GetComponent<LayoutElement>();
        badgeLe.flexibleWidth = 0f;

        _badgeText = CreateText("BadgeText", _badgeRoot.transform, 11f, TooltipData.InstantBadgeColor, FontStyles.Bold);
        _badgeText.textWrappingMode = TextWrappingModes.NoWrap;
        _badgeText.alignment = TextAlignmentOptions.Center;

        // Divider
        _dividerObj = new GameObject("Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        _dividerObj.transform.SetParent(panelObj.transform, false);
        var divImg = _dividerObj.GetComponent<Image>();
        divImg.color = DividerColor;
        divImg.raycastTarget = false;
        var divLe = _dividerObj.GetComponent<LayoutElement>();
        divLe.minHeight = 1f;
        divLe.preferredHeight = 1f;

        // Stats Line
        _statsText = CreateText("StatsLine", panelObj.transform, 13.5f, StatsColor, FontStyles.Normal);

        // Body Text
        _bodyText = CreateText("BodyText", panelObj.transform, 13.5f, BodyColor, FontStyles.Normal);
        _bodyText.lineSpacing = 3f;

        // Highlight Callout Box (Forecast / Lock Reason)
        _highlightRoot = new GameObject("HighlightBox", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
        _highlightRoot.transform.SetParent(panelObj.transform, false);
        _highlightBg = _highlightRoot.GetComponent<Image>();
        _highlightBg.sprite = GetOrCreateBadgePillSprite();
        _highlightBg.type = Image.Type.Sliced;
        _highlightBg.color = HighlightBgColor;
        _highlightBg.raycastTarget = false;
        var hiHlg = _highlightRoot.GetComponent<HorizontalLayoutGroup>();
        hiHlg.padding = new RectOffset(8, 8, 5, 5);
        hiHlg.childControlWidth = true;
        hiHlg.childControlHeight = true;
        hiHlg.childForceExpandWidth = true;
        hiHlg.childForceExpandHeight = false;

        _highlightText = CreateText("HighlightText", _highlightRoot.transform, 13.5f, TooltipData.ForecastGoldColor, FontStyles.Bold);

        // Footer Hint
        _footerText = CreateText("FooterHint", panelObj.transform, 11.5f, FooterColor, FontStyles.Italic);

        EnsureFontAssigned();
        DisableAllRaycasts(panelObj);
    }

    private static TextMeshProUGUI CreateText(string objName, Transform parent, float fontSize, Color color, FontStyles style)
    {
        var go = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.fontStyle = style;
        tmp.richText = true;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget = false;
        return tmp;
    }

    private void EnsureFontAssigned()
    {
        if (_titleText == null || _titleText.font != null)
            return;

        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            var anyTmp = FindAnyObjectByType<TMP_Text>();
            if (anyTmp != null)
                font = anyTmp.font;
        }
        if (font == null)
            return;

        _titleText.font = font;
        _badgeText.font = font;
        _statsText.font = font;
        _bodyText.font = font;
        _highlightText.font = font;
        _footerText.font = font;
    }

    private static void DisableAllRaycasts(GameObject root)
    {
        var graphics = root.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
            graphics[i].raycastTarget = false;
    }

    private static Sprite GetOrCreatePanelBorderSprite()
    {
        if (_panelBorderSprite != null) return _panelBorderSprite;

        const int size = 16;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "TooltipPanelBorder9Slice"
        };

        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int distEdge = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                Color32 c;
                if (distEdge == 0)
                    c = OuterEdgeColor;       // 1px dark outer pixel outline
                else if (distEdge == 1 || distEdge == 2)
                    c = BorderGoldColor;      // crisp 2px gold-bronze border (#C8A252)
                else if (distEdge == 3)
                    c = InnerBevelColor;      // 1px warm inner bevel
                else
                    c = PanelFillColor;       // #1A1614 @ ~94% alpha

                // Trim 1px outer corners for authentic pixel-art chamfer
                bool isCorner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                if (isCorner) c = new Color32(0, 0, 0, 0);

                pixels[y * size + x] = c;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);

        _panelBorderSprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(5, 5, 5, 5));

        return _panelBorderSprite;
    }

    private static Sprite GetOrCreateBadgePillSprite()
    {
        if (_badgePillSprite != null) return _badgePillSprite;

        const int size = 8;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "TooltipBadgePill9Slice"
        };

        var pixels = new Color32[size * size];
        var white = new Color32(255, 255, 255, 255);
        var edge  = new Color32(255, 255, 255, 190);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool isCorner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                if (isCorner)
                    pixels[y * size + x] = new Color32(0, 0, 0, 0);
                else if (x == 0 || x == size - 1 || y == 0 || y == size - 1)
                    pixels[y * size + x] = edge;
                else
                    pixels[y * size + x] = white;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);

        _badgePillSprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(2, 2, 2, 2));

        return _badgePillSprite;
    }
}
