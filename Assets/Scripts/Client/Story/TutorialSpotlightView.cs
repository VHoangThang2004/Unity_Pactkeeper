using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Prefab-driven animated Tutorial Spotlight overlay (Assets/Resources/UI/Tutorial/TutorialSpotlight.prefab).
/// Renders a seamless 4-panel black-transparent spotlight mask around any UI element (skill, unit portrait,
/// button, panel) or world-space grid cell with a crisp pixel-art 4-corner gold reticle and guiding arrow.
/// All UI objects live in the Unity Prefab — zero procedural GameObject construction in script.
/// </summary>
public class TutorialSpotlightView : MonoBehaviour
{
    public const string ResourcePrefabPath = "UI/Tutorial/TutorialSpotlight";

    [Header("Prefab References")]
    [SerializeField] private Canvas rootCanvas;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private RectTransform spotlightRoot;
    [SerializeField] private RectTransform dimTop;
    [SerializeField] private RectTransform dimBottom;
    [SerializeField] private RectTransform dimLeft;
    [SerializeField] private RectTransform dimRight;
    [SerializeField] private RectTransform focusFrame;
    [SerializeField] private UnityEngine.UI.Image focusFrameImage;
    [SerializeField] private RectTransform pointerArrow;
    [SerializeField] private UnityEngine.UI.Image pointerArrowImage;

    [Header("Visual Tuning (Editable in Prefab Inspector)")]
    [SerializeField] private Color dimColor = new Color(0.031f, 0.024f, 0.039f, 0.66f); // #08060A @ 66%
    [SerializeField] private Vector2 defaultUiPadding = new Vector2(6f, 6f);
    [SerializeField] private Vector2 defaultCellPadding = new Vector2(4f, 4f);
    [SerializeField] private bool showPointerArrow = true;
    [SerializeField] private float morphSmoothTime = 0.11f;
    [SerializeField] private float fadeSpeed = 7.5f;
    [SerializeField] private float contractStartExtra = 26f;
    [SerializeField] private float contractDuration = 0.18f;
    [SerializeField] private float breathAmplitude = 3.0f;
    [SerializeField] private float breathFrequency = 3.2f;
    [SerializeField] private float arrowGap = 14f;
    [SerializeField] private float arrowBobAmplitude = 5.5f;
    [SerializeField] private float arrowBobFrequency = 4.6f;

    private UnityEngine.UI.Image[] _dimImages;
    private readonly System.Collections.Generic.List<RectTransform> _extraDimPanels = new();
    private readonly System.Collections.Generic.List<UnityEngine.UI.Image> _extraDimImages = new();
    private RectTransform _secondaryFocusFrame;
    private UnityEngine.UI.Image _secondaryFocusFrameImage;
    private RectTransform _secondaryPointerArrow;
    private readonly Vector3[] _worldCorners = new Vector3[4];

    private bool _isShowing;
    private bool _softDimOnly;
    private bool _hasCurrentHole;
    private bool _hasSecondaryHole;
    private float _softDimAlpha = 0.35f;

    private Vector2 _currentCenter;
    private Vector2 _currentSize;
    private Vector2 _targetCenter;
    private Vector2 _targetSize;
    private Vector2 _centerVel;
    private Vector2 _sizeVel;

    private Vector2 _currentCenterB;
    private Vector2 _currentSizeB;
    private Vector2 _targetCenterB;
    private Vector2 _targetSizeB;
    private Vector2 _centerVelB;
    private Vector2 _sizeVelB;

    private float _contractTimer;

    public bool IsShowing => _isShowing;
    private bool _showArrowForCurrentTarget = true;
    private bool _showArrowForSecondaryTarget = true;

    public bool IsVisible => _isShowing && gameObject.activeSelf;
    public bool HasSecondaryHole => _isShowing && _hasSecondaryHole && !_softDimOnly;

    public Rect CurrentHoleCanvasRect => new Rect(
        _currentCenter.x - _currentSize.x * 0.5f,
        _currentCenter.y - _currentSize.y * 0.5f,
        _currentSize.x,
        _currentSize.y);

    public Rect SecondaryHoleCanvasRect => new Rect(
        _currentCenterB.x - _currentSizeB.x * 0.5f,
        _currentCenterB.y - _currentSizeB.y * 0.5f,
        _currentSizeB.x,
        _currentSizeB.y);

    private void Awake()
    {
        if (rootCanvas == null)
            rootCanvas = GetComponent<Canvas>();
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();

        CacheDimImages();
        ApplyDimColor(dimColor);
        HideImmediate();
    }

    private void CacheDimImages()
    {
        _dimImages = new[]
        {
            dimTop != null ? dimTop.GetComponent<UnityEngine.UI.Image>() : null,
            dimBottom != null ? dimBottom.GetComponent<UnityEngine.UI.Image>() : null,
            dimLeft != null ? dimLeft.GetComponent<UnityEngine.UI.Image>() : null,
            dimRight != null ? dimRight.GetComponent<UnityEngine.UI.Image>() : null,
        };
    }

    public void SetSortingOrder(int order)
    {
        if (rootCanvas == null)
            rootCanvas = GetComponent<Canvas>();
        if (rootCanvas == null)
            return;

        if (!rootCanvas.isRootCanvas)
            rootCanvas.overrideSorting = true;
        rootCanvas.sortingOrder = order;
    }

    /// <summary>
    /// Focuses the spotlight tightly around a UI TutorialTarget using its exact screen-space corners.
    /// </summary>
    public bool FocusTarget(TutorialTarget target, Camera fallbackCamera = null, Vector2? customPadding = null, bool instant = false, bool showArrow = true)
    {
        if (target == null || target.RectTransform == null)
            return false;

        if (!TryComputeTargetScreenRect(target.RectTransform, fallbackCamera, out Vector2 centerScreen, out Vector2 sizeScreen))
            return false;

        Vector2 pad = customPadding ?? defaultUiPadding;
        FocusScreenRect(centerScreen, sizeScreen, pad, instant, showArrow);
        return true;
    }

    /// <summary>
    /// Focuses the spotlight tightly around any arbitrary UI RectTransform.
    /// </summary>
    public bool FocusRectTransform(RectTransform targetRect, Camera fallbackCamera = null, Vector2? customPadding = null, bool instant = false, bool showArrow = true)
    {
        if (targetRect == null)
            return false;

        if (!TryComputeTargetScreenRect(targetRect, fallbackCamera, out Vector2 centerScreen, out Vector2 sizeScreen))
            return false;

        Vector2 pad = customPadding ?? defaultUiPadding;
        FocusScreenRect(centerScreen, sizeScreen, pad, instant, showArrow);
        return true;
    }

    /// <summary>
    /// Projects both corners of a 1x1 world-space grid cell (cell.x, cell.y) -> (cell.x+1, cell.y+1)
    /// so the spotlight hugs the exact cell footprint at ANY camera zoom level.
    /// </summary>
    public bool FocusWorldCell(Vector2Int cell, Camera cam, bool instant = false, bool showArrow = true)
    {
        if (cam == null)
            cam = Camera.main;
        if (cam == null)
            return false;

        Vector3 bl = cam.WorldToScreenPoint(new Vector3(cell.x, cell.y, 0f));
        Vector3 tr = cam.WorldToScreenPoint(new Vector3(cell.x + 1f, cell.y + 1f, 0f));

        Vector2 minS = Vector2.Min(new Vector2(bl.x, bl.y), new Vector2(tr.x, tr.y));
        Vector2 maxS = Vector2.Max(new Vector2(bl.x, bl.y), new Vector2(tr.x, tr.y));

        Vector2 centerScreen = (minS + maxS) * 0.5f;
        Vector2 sizeScreen = new Vector2(
            Mathf.Max(24f, maxS.x - minS.x),
            Mathf.Max(24f, maxS.y - minS.y));

        FocusScreenRect(centerScreen, sizeScreen, defaultCellPadding, instant, showArrow);
        return true;
    }

    /// <summary>
    /// Projects a world-space cell rect to screen pixels (reusable by PlotSequencer for exact click-proxy sizing).
    /// </summary>
    public static bool TryComputeWorldCellScreenRect(Vector2Int cell, Camera cam, out Vector2 centerScreen, out Vector2 sizeScreen)
    {
        if (cam == null)
            cam = Camera.main;
        if (cam == null)
        {
            centerScreen = Vector2.zero;
            sizeScreen = new Vector2(120f, 120f);
            return false;
        }

        Vector3 bl = cam.WorldToScreenPoint(new Vector3(cell.x, cell.y, 0f));
        Vector3 tr = cam.WorldToScreenPoint(new Vector3(cell.x + 1f, cell.y + 1f, 0f));

        Vector2 minS = Vector2.Min(new Vector2(bl.x, bl.y), new Vector2(tr.x, tr.y));
        Vector2 maxS = Vector2.Max(new Vector2(bl.x, bl.y), new Vector2(tr.x, tr.y));

        centerScreen = (minS + maxS) * 0.5f;
        sizeScreen = new Vector2(
            Mathf.Max(24f, maxS.x - minS.x),
            Mathf.Max(24f, maxS.y - minS.y));
        return true;
    }

    /// <summary>
    /// Focuses the spotlight around a screen-space center & size (in pixels) with tight canvas-unit padding.
    /// </summary>
    public void FocusScreenRect(Vector2 centerScreen, Vector2 sizeScreen, Vector2 paddingCanvasUnits, bool instant = false, bool showArrow = true)
    {
        if (spotlightRoot == null)
            return;

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        Camera uiCam = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? rootCanvas.worldCamera
            : null;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(spotlightRoot, centerScreen, uiCam, out Vector2 localCenter))
            return;

        // Convert from centered local coords (pivot 0.5, 0.5) to bottom-left coords [0..W, 0..H]
        Rect rootRect = spotlightRoot.rect;
        Vector2 blCenter = localCenter + new Vector2(rootRect.width * 0.5f, rootRect.height * 0.5f);

        float scaleX = spotlightRoot.lossyScale.x > 0.0001f ? spotlightRoot.lossyScale.x : 1f;
        float scaleY = spotlightRoot.lossyScale.y > 0.0001f ? spotlightRoot.lossyScale.y : 1f;
        Vector2 canvasSize = new Vector2(
            Mathf.Max(20f, sizeScreen.x / scaleX) + paddingCanvasUnits.x * 2f,
            Mathf.Max(20f, sizeScreen.y / scaleY) + paddingCanvasUnits.y * 2f);

        // Clamp safely inside canvas bounds so cutout never overflows screen edges
        canvasSize.x = Mathf.Min(canvasSize.x, rootRect.width - 8f);
        canvasSize.y = Mathf.Min(canvasSize.y, rootRect.height - 8f);

        bool wasInactive = !_isShowing || !_hasCurrentHole || _softDimOnly;
        bool jumpedFar = _hasCurrentHole && (Vector2.Distance(_targetCenter, blCenter) > 48f || Vector2.Distance(_targetSize, canvasSize) > 48f);

        _targetCenter = blCenter;
        _targetSize = canvasSize;
        _hasSecondaryHole = false;
        _isShowing = true;
        _softDimOnly = false;
        _showArrowForCurrentTarget = showArrow;
        _showArrowForSecondaryTarget = false;

        CollapseExtraDimPanels();
        ApplyDimColor(dimColor);
        SetFrameAndArrowVisible(true);

        if (wasInactive || instant)
        {
            _currentCenter = _targetCenter;
            _currentSize = _targetSize;
            _centerVel = Vector2.zero;
            _sizeVel = Vector2.zero;
            _hasCurrentHole = true;
            _contractTimer = instant ? 0f : contractDuration;
        }
        else if (jumpedFar)
        {
            // Trigger crisp subtle lock-in snap when jumping to a brand new tutorial step
            _contractTimer = contractDuration * 0.7f;
        }

        ApplyGeometryImmediate();
    }

    /// <summary>
    /// Focuses TWO undimmed spotlight cutouts simultaneously (e.g. Unit1 portrait in the Blue Ready Queue
    /// AND the unit's world-space board cell) so players clearly see both ways to select/act.
    /// </summary>
    public bool FocusTargetAndWorldCell(TutorialTarget primaryTarget, Vector2Int secondaryCell, Camera fallbackCamera = null, bool instant = false, bool showArrows = true)
    {
        if (primaryTarget == null || primaryTarget.RectTransform == null)
            return FocusWorldCell(secondaryCell, fallbackCamera, instant, showArrows);

        Camera cam = fallbackCamera != null ? fallbackCamera : Camera.main;
        if (!TryComputeTargetScreenRect(primaryTarget.RectTransform, cam, out Vector2 centerA, out Vector2 sizeA))
            return FocusWorldCell(secondaryCell, cam, instant, showArrows);

        if (!TryComputeWorldCellScreenRect(secondaryCell, cam, out Vector2 centerB, out Vector2 sizeB))
        {
            FocusScreenRect(centerA, sizeA, defaultUiPadding, instant, showArrows);
            return true;
        }

        FocusDualScreenRects(centerA, sizeA, defaultUiPadding, centerB, sizeB, defaultCellPadding, instant, showArrows, showArrows);
        return true;
    }

    /// <summary>
    /// Focuses TWO world-space grid cells simultaneously (e.g. two tactical L-jump setup tiles).
    /// </summary>
    public bool FocusDualWorldCells(Vector2Int cellA, Vector2Int cellB, Camera cam, bool instant = false, bool showArrows = true)
    {
        if (cellA == cellB)
            return FocusWorldCell(cellA, cam, instant, showArrows);

        if (!TryComputeWorldCellScreenRect(cellA, cam, out Vector2 centerA, out Vector2 sizeA))
            return false;
        if (!TryComputeWorldCellScreenRect(cellB, cam, out Vector2 centerB, out Vector2 sizeB))
        {
            FocusScreenRect(centerA, sizeA, defaultCellPadding, instant, showArrows);
            return true;
        }

        FocusDualScreenRects(centerA, sizeA, defaultCellPadding, centerB, sizeB, defaultCellPadding, instant, showArrows, showArrows);
        return true;
    }

    /// <summary>
    /// Focuses TWO UI TutorialTargets simultaneously.
    /// </summary>
    public bool FocusDualTargets(TutorialTarget targetA, TutorialTarget targetB, Camera fallbackCamera = null, bool instant = false, bool showArrows = true)
    {
        if (targetA == null || targetA.RectTransform == null)
            return FocusTarget(targetB, fallbackCamera, null, instant, showArrows);
        if (targetB == null || targetB.RectTransform == null || targetA == targetB)
            return FocusTarget(targetA, fallbackCamera, null, instant, showArrows);

        if (!TryComputeTargetScreenRect(targetA.RectTransform, fallbackCamera, out Vector2 centerA, out Vector2 sizeA))
            return FocusTarget(targetB, fallbackCamera, null, instant, showArrows);
        if (!TryComputeTargetScreenRect(targetB.RectTransform, fallbackCamera, out Vector2 centerB, out Vector2 sizeB))
        {
            FocusScreenRect(centerA, sizeA, defaultUiPadding, instant, showArrows);
            return true;
        }

        FocusDualScreenRects(centerA, sizeA, defaultUiPadding, centerB, sizeB, defaultUiPadding, instant, showArrows, showArrows);
        return true;
    }

    public void FocusDualScreenRects(
        Vector2 centerScreenA, Vector2 sizeScreenA, Vector2 paddingA,
        Vector2 centerScreenB, Vector2 sizeScreenB, Vector2 paddingB,
        bool instant = false, bool showArrowA = true, bool showArrowB = true)
    {
        if (spotlightRoot == null)
            return;

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (!TryScreenRectToCanvasHole(centerScreenA, sizeScreenA, paddingA, out Vector2 blCenterA, out Vector2 canvasSizeA))
            return;
        if (!TryScreenRectToCanvasHole(centerScreenB, sizeScreenB, paddingB, out Vector2 blCenterB, out Vector2 canvasSizeB))
        {
            FocusScreenRect(centerScreenA, sizeScreenA, paddingA, instant, showArrowA);
            return;
        }

        EnsureSecondaryReticleCloned();

        bool wasInactive = !_isShowing || !_hasCurrentHole || _softDimOnly;
        bool wasSingle = !_hasSecondaryHole;

        _targetCenter = blCenterA;
        _targetSize = canvasSizeA;
        _targetCenterB = blCenterB;
        _targetSizeB = canvasSizeB;
        _isShowing = true;
        _softDimOnly = false;
        _hasSecondaryHole = true;
        _showArrowForCurrentTarget = showArrowA;
        _showArrowForSecondaryTarget = showArrowB;

        ApplyDimColor(dimColor);
        SetFrameAndArrowVisible(true);

        if (wasInactive || instant)
        {
            _currentCenter = _targetCenter;
            _currentSize = _targetSize;
            _centerVel = Vector2.zero;
            _sizeVel = Vector2.zero;
            _hasCurrentHole = true;
            _contractTimer = instant ? 0f : contractDuration;
        }

        if (wasInactive || wasSingle || instant)
        {
            _currentCenterB = _targetCenterB;
            _currentSizeB = _targetSizeB;
            _centerVelB = Vector2.zero;
            _sizeVelB = Vector2.zero;
        }

        ApplyGeometryImmediate();
    }

    private bool TryScreenRectToCanvasHole(Vector2 centerScreen, Vector2 sizeScreen, Vector2 paddingCanvasUnits, out Vector2 blCenter, out Vector2 canvasSize)
    {
        blCenter = Vector2.zero;
        canvasSize = Vector2.zero;
        if (spotlightRoot == null)
            return false;

        Camera uiCam = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? rootCanvas.worldCamera
            : null;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(spotlightRoot, centerScreen, uiCam, out Vector2 localCenter))
            return false;

        Rect rootRect = spotlightRoot.rect;
        blCenter = localCenter + new Vector2(rootRect.width * 0.5f, rootRect.height * 0.5f);

        float scaleX = spotlightRoot.lossyScale.x > 0.0001f ? spotlightRoot.lossyScale.x : 1f;
        float scaleY = spotlightRoot.lossyScale.y > 0.0001f ? spotlightRoot.lossyScale.y : 1f;
        canvasSize = new Vector2(
            Mathf.Max(20f, sizeScreen.x / scaleX) + paddingCanvasUnits.x * 2f,
            Mathf.Max(20f, sizeScreen.y / scaleY) + paddingCanvasUnits.y * 2f);

        canvasSize.x = Mathf.Min(canvasSize.x, rootRect.width - 8f);
        canvasSize.y = Mathf.Min(canvasSize.y, rootRect.height - 8f);
        return true;
    }

    private void EnsureSecondaryReticleCloned()
    {
        if (spotlightRoot == null)
            return;

        if (_secondaryFocusFrame == null && focusFrame != null)
        {
            _secondaryFocusFrame = Instantiate(focusFrame, spotlightRoot);
            _secondaryFocusFrame.name = "FocusFrame_Secondary";
            _secondaryFocusFrameImage = _secondaryFocusFrame.GetComponent<UnityEngine.UI.Image>();
            foreach (var g in _secondaryFocusFrame.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                g.raycastTarget = false;
        }

        if (_secondaryPointerArrow == null && pointerArrow != null)
        {
            _secondaryPointerArrow = Instantiate(pointerArrow, spotlightRoot);
            _secondaryPointerArrow.name = "PointerArrow_Secondary";
            foreach (var g in _secondaryPointerArrow.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                g.raycastTarget = false;
        }
    }

    private RectTransform GetDimPanelAt(int index)
    {
        if (index == 0) return dimTop;
        if (index == 1) return dimBottom;
        if (index == 2) return dimLeft;
        if (index == 3) return dimRight;

        int extraIdx = index - 4;
        while (_extraDimPanels.Count <= extraIdx)
        {
            if (dimTop == null || spotlightRoot == null)
                return null;
            RectTransform clone = Instantiate(dimTop, spotlightRoot);
            clone.name = $"DimStrip_Extra_{_extraDimPanels.Count}";
            clone.SetAsFirstSibling(); // always behind focusFrame & pointerArrow
            var img = clone.GetComponent<UnityEngine.UI.Image>();
            if (img != null)
            {
                img.raycastTarget = false;
                img.color = dimColor;
            }
            _extraDimPanels.Add(clone);
            _extraDimImages.Add(img);
        }

        return _extraDimPanels[extraIdx];
    }

    private void CollapseExtraDimPanels(int fromExtraIndex = 0)
    {
        for (int i = fromExtraIndex; i < _extraDimPanels.Count; i++)
        {
            if (_extraDimPanels[i] != null)
                SetPanelRect(_extraDimPanels[i], 0f, 0f, 0f, 0f);
        }
    }

    /// <summary>
    /// Shows only a gentle full-screen translucent dim (no hole, no frame, no arrow) for pure dialogue nodes.
    /// </summary>
    public void SetSoftDimOnly(float alpha = 0.34f)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        _isShowing = true;
        _softDimOnly = true;
        _softDimAlpha = Mathf.Clamp01(alpha);
        _hasCurrentHole = false;
        _hasSecondaryHole = false;

        CollapseExtraDimPanels();
        Color c = dimColor;
        c.a = _softDimAlpha;
        ApplyDimColor(c);
        SetFrameAndArrowVisible(false);
        ApplySoftDimGeometry();
    }

    public void Hide()
    {
        _isShowing = false;
        _softDimOnly = false;
        _hasSecondaryHole = false;
        if (!gameObject.activeInHierarchy)
        {
            _hasCurrentHole = false;
            gameObject.SetActive(false);
        }
    }

    public void HideImmediate()
    {
        _isShowing = false;
        _hasCurrentHole = false;
        _hasSecondaryHole = false;
        _softDimOnly = false;
        if (canvasGroup != null)
            canvasGroup.alpha = 0f;
        CollapseExtraDimPanels();
        SetFrameAndArrowVisible(false);
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        if (canvasGroup != null)
        {
            float targetAlpha = _isShowing ? 1f : 0f;
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, dt * fadeSpeed);
            if (!_isShowing && canvasGroup.alpha <= 0.01f)
            {
                canvasGroup.alpha = 0f;
                _hasCurrentHole = false;
                gameObject.SetActive(false);
                return;
            }
        }
        else if (!_isShowing)
        {
            _hasCurrentHole = false;
            gameObject.SetActive(false);
            return;
        }

        if (_softDimOnly)
        {
            ApplySoftDimGeometry();
            return;
        }

        if (!_hasCurrentHole || spotlightRoot == null)
            return;

        // Smooth morph between tutorial targets
        float smooth = Mathf.Max(0.02f, morphSmoothTime);
        _currentCenter = Vector2.SmoothDamp(_currentCenter, _targetCenter, ref _centerVel, smooth, Mathf.Infinity, dt);
        _currentSize = Vector2.SmoothDamp(_currentSize, _targetSize, ref _sizeVel, smooth, Mathf.Infinity, dt);
        if (_hasSecondaryHole)
        {
            _currentCenterB = Vector2.SmoothDamp(_currentCenterB, _targetCenterB, ref _centerVelB, smooth, Mathf.Infinity, dt);
            _currentSizeB = Vector2.SmoothDamp(_currentSizeB, _targetSizeB, ref _sizeVelB, smooth, Mathf.Infinity, dt);
        }

        if (_contractTimer > 0f)
            _contractTimer = Mathf.Max(0f, _contractTimer - dt);

        ApplyGeometryImmediate();
    }

    private void ApplySoftDimGeometry()
    {
        if (spotlightRoot == null)
            return;

        Rect r = spotlightRoot.rect;
        SetPanelRect(dimTop, 0f, 0f, r.width, r.height);
        SetPanelRect(dimBottom, 0f, 0f, 0f, 0f);
        SetPanelRect(dimLeft, 0f, 0f, 0f, 0f);
        SetPanelRect(dimRight, 0f, 0f, 0f, 0f);
    }

    private void ApplyGeometryImmediate()
    {
        if (spotlightRoot == null)
            return;

        Rect rootRect = spotlightRoot.rect;
        float W = rootRect.width;
        float H = rootRect.height;
        if (W <= 1f || H <= 1f)
            return;

        // Initial tactical lock-in contraction (+contractStartExtra -> 0 with EaseOutCubic)
        float contractExtra = 0f;
        if (_contractTimer > 0f && contractDuration > 0.001f)
        {
            float u = _contractTimer / contractDuration; // 1 -> 0
            contractExtra = contractStartExtra * (u * u * u);
        }

        float halfW = (_currentSize.x * 0.5f) + contractExtra;
        float halfH = (_currentSize.y * 0.5f) + contractExtra;

        float xMin = Mathf.Clamp(_currentCenter.x - halfW, 0f, W);
        float xMax = Mathf.Clamp(_currentCenter.x + halfW, 0f, W);
        float yMin = Mathf.Clamp(_currentCenter.y - halfH, 0f, H);
        float yMax = Mathf.Clamp(_currentCenter.y + halfH, 0f, H);

        float breath = Mathf.Sin(Time.unscaledTime * breathFrequency) * breathAmplitude;

        if (!_hasSecondaryHole)
        {
            // Seamless 4-panel partition (zero overlap seams, zero 1px gaps!)
            SetPanelRect(dimTop,    0f,   yMax, W,                    Mathf.Max(0f, H - yMax));
            SetPanelRect(dimBottom, 0f,   0f,   W,                    Mathf.Max(0f, yMin));
            SetPanelRect(dimLeft,   0f,   yMin, Mathf.Max(0f, xMin),  Mathf.Max(0f, yMax - yMin));
            SetPanelRect(dimRight,  xMax, yMin, Mathf.Max(0f, W - xMax), Mathf.Max(0f, yMax - yMin));
            CollapseExtraDimPanels();

            PositionReticleAndArrow(focusFrame, focusFrameImage, pointerArrow, xMin, xMax, yMin, yMax, W, H, breath);
        }
        else
        {
            float halfWB = (_currentSizeB.x * 0.5f) + contractExtra;
            float halfHB = (_currentSizeB.y * 0.5f) + contractExtra;
            float bxMin = Mathf.Clamp(_currentCenterB.x - halfWB, 0f, W);
            float bxMax = Mathf.Clamp(_currentCenterB.x + halfWB, 0f, W);
            float byMin = Mathf.Clamp(_currentCenterB.y - halfHB, 0f, H);
            float byMax = Mathf.Clamp(_currentCenterB.y + halfHB, 0f, H);

            // Exact Y-band decomposition for 2 non-blocking cutouts (zero double-darkening seams!)
            float[] ys = new float[] { 0f, yMin, yMax, byMin, byMax, H };
            System.Array.Sort(ys);

            int panelIdx = 0;
            for (int b = 0; b < ys.Length - 1; b++)
            {
                float yLo = ys[b];
                float yHi = ys[b + 1];
                float bandH = yHi - yLo;
                if (bandH <= 0.05f) continue;

                float yMid = (yLo + yHi) * 0.5f;
                bool hasA = (yMid > yMin && yMid < yMax) && (xMax - xMin > 0.05f);
                bool hasB = (yMid > byMin && yMid < byMax) && (bxMax - bxMin > 0.05f);

                if (!hasA && !hasB)
                {
                    SetPanelRect(GetDimPanelAt(panelIdx++), 0f, yLo, W, bandH);
                }
                else if (hasA && !hasB)
                {
                    if (xMin > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), 0f, yLo, xMin, bandH);
                    if (W - xMax > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), xMax, yLo, W - xMax, bandH);
                }
                else if (!hasA && hasB)
                {
                    if (bxMin > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), 0f, yLo, bxMin, bandH);
                    if (W - bxMax > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), bxMax, yLo, W - bxMax, bandH);
                }
                else
                {
                    // Both cutouts span this Y-band: sort left-to-right and merge if overlapping horizontally
                    float firstL = xMin <= bxMin ? xMin : bxMin;
                    float firstR = xMin <= bxMin ? xMax : bxMax;
                    float secondL = xMin <= bxMin ? bxMin : xMin;
                    float secondR = xMin <= bxMin ? bxMax : xMax;

                    if (secondL <= firstR + 0.05f)
                    {
                        float mergedR = Mathf.Max(firstR, secondR);
                        if (firstL > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), 0f, yLo, firstL, bandH);
                        if (W - mergedR > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), mergedR, yLo, W - mergedR, bandH);
                    }
                    else
                    {
                        if (firstL > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), 0f, yLo, firstL, bandH);
                        if (secondL - firstR > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), firstR, yLo, secondL - firstR, bandH);
                        if (W - secondR > 0.05f) SetPanelRect(GetDimPanelAt(panelIdx++), secondR, yLo, W - secondR, bandH);
                    }
                }
            }

            // Zero out any unused built-in or extra panels
            for (int p = panelIdx; p < 4; p++)
                SetPanelRect(GetDimPanelAt(p), 0f, 0f, 0f, 0f);
            CollapseExtraDimPanels(Mathf.Max(0, panelIdx - 4));

            PositionReticleAndArrow(focusFrame, focusFrameImage, pointerArrow, xMin, xMax, yMin, yMax, W, H, breath);
            PositionReticleAndArrow(_secondaryFocusFrame, _secondaryFocusFrameImage, _secondaryPointerArrow, bxMin, bxMax, byMin, byMax, W, H, breath);
        }
    }

    private void PositionReticleAndArrow(
        RectTransform frame,
        UnityEngine.UI.Image frameImg,
        RectTransform arrow,
        float xMin, float xMax, float yMin, float yMax,
        float W, float H, float breath)
    {
        float holeW = Mathf.Max(16f, xMax - xMin);
        float holeH = Mathf.Max(16f, yMax - yMin);
        float holeCX = (xMin + xMax) * 0.5f;
        float holeCY = (yMin + yMax) * 0.5f;

        if (frame != null)
        {
            frame.anchoredPosition = new Vector2(holeCX, holeCY);
            frame.sizeDelta = new Vector2(holeW + breath * 2f + 6f, holeH + breath * 2f + 6f);
        }

        if (frameImg != null)
        {
            float pulseAlpha = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * breathFrequency);
            frameImg.color = new Color(1f, 1f, 1f, pulseAlpha);
        }

        if (arrow != null && arrow.gameObject.activeSelf)
        {
            float bob = Mathf.Sin(Time.unscaledTime * arrowBobFrequency) * arrowBobAmplitude;
            float arrowHalf = Mathf.Max(arrow.sizeDelta.x, arrow.sizeDelta.y) * 0.5f;
            float offsetDist = arrowGap + arrowHalf + Mathf.Max(0f, breath);

            float spaceAbove = H - yMax;
            float spaceBelow = yMin;
            float spaceRight = W - xMax;
            float spaceLeft  = xMin;

            if (spaceAbove >= 76f)
            {
                arrow.anchoredPosition = new Vector2(holeCX, yMax + offsetDist + bob);
                arrow.localEulerAngles = Vector3.zero;
            }
            else if (spaceBelow >= 76f)
            {
                arrow.anchoredPosition = new Vector2(holeCX, yMin - offsetDist - bob);
                arrow.localEulerAngles = new Vector3(0f, 0f, 180f);
            }
            else if (spaceRight >= spaceLeft)
            {
                arrow.anchoredPosition = new Vector2(xMax + offsetDist + bob, holeCY);
                arrow.localEulerAngles = new Vector3(0f, 0f, -90f);
            }
            else
            {
                arrow.anchoredPosition = new Vector2(xMin - offsetDist - bob, holeCY);
                arrow.localEulerAngles = new Vector3(0f, 0f, 90f);
            }
        }
    }

    private void SetFrameAndArrowVisible(bool visible)
    {
        if (focusFrame != null && focusFrame.gameObject.activeSelf != visible)
            focusFrame.gameObject.SetActive(visible);

        bool arrowVisible = visible && showPointerArrow && _showArrowForCurrentTarget;
        if (pointerArrow != null && pointerArrow.gameObject.activeSelf != arrowVisible)
            pointerArrow.gameObject.SetActive(arrowVisible);

        bool secVisible = visible && _hasSecondaryHole;
        if (_secondaryFocusFrame != null && _secondaryFocusFrame.gameObject.activeSelf != secVisible)
            _secondaryFocusFrame.gameObject.SetActive(secVisible);

        bool secArrowVisible = secVisible && showPointerArrow && _showArrowForSecondaryTarget;
        if (_secondaryPointerArrow != null && _secondaryPointerArrow.gameObject.activeSelf != secArrowVisible)
            _secondaryPointerArrow.gameObject.SetActive(secArrowVisible);
    }

    private void ApplyDimColor(Color color)
    {
        if (_dimImages == null)
            CacheDimImages();
        if (_dimImages != null)
        {
            for (int i = 0; i < _dimImages.Length; i++)
            {
                if (_dimImages[i] != null)
                    _dimImages[i].color = color;
            }
        }
        for (int i = 0; i < _extraDimImages.Count; i++)
        {
            if (_extraDimImages[i] != null)
                _extraDimImages[i].color = color;
        }
    }

    private static void SetPanelRect(RectTransform rt, float x, float y, float width, float height)
    {
        if (rt == null)
            return;
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, height);
    }

    private bool TryComputeTargetScreenRect(RectTransform targetRect, Camera fallbackCamera, out Vector2 centerScreen, out Vector2 sizeScreen)
    {
        targetRect.GetWorldCorners(_worldCorners);

        Canvas targetCanvas = targetRect.GetComponentInParent<Canvas>();
        Camera targetCam = (targetCanvas != null && targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? (targetCanvas.worldCamera != null ? targetCanvas.worldCamera : (fallbackCamera != null ? fallbackCamera : Camera.main))
            : null;

        Vector2 minS = RectTransformUtility.WorldToScreenPoint(targetCam, _worldCorners[0]);
        Vector2 maxS = minS;
        for (int i = 1; i < 4; i++)
        {
            Vector2 sp = RectTransformUtility.WorldToScreenPoint(targetCam, _worldCorners[i]);
            minS = Vector2.Min(minS, sp);
            maxS = Vector2.Max(maxS, sp);
        }

        centerScreen = (minS + maxS) * 0.5f;
        sizeScreen = new Vector2(Mathf.Abs(maxS.x - minS.x), Mathf.Abs(maxS.y - minS.y));
        return sizeScreen.x > 0.5f && sizeScreen.y > 0.5f;
    }
}
