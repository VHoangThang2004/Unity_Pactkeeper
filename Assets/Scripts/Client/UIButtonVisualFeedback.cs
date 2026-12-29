using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Safe, LayoutGroup/ScrollRect-friendly visual hover & press feedback for UI Buttons.
/// - Animates ONLY localScale using Time.unscaledDeltaTime (never touches anchoredPosition).
/// - Uses a silhouette-accurate UI shader (Resources/Shaders/UIHoverSilhouette.shader) that brightens
///   only opaque sprite pixels (+20% brightness + subtle warm tint) and plays a 0.25s diagonal sheen sweep
///   strictly inside alpha > 0.1 — zero rectangular bounding-box overlays, full ScrollRect/Mask compatibility.
/// - Strictly respects Selectable.IsInteractable(), skips overlays/TutorialDialogBox/ReplayBar,
///   and restores original material & scale in OnDisable()/OnDestroy().
/// </summary>
public class UIButtonVisualFeedback : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerDownHandler,
    IPointerUpHandler
{
    private const float StandaloneHoverScale = 1.04f;
    private const float WideRowHoverScale = 1.015f;
    private const float PressScale = 0.95f;
    private const float AnimSharpness = 22f;
    private const float SheenDuration = 0.25f;
    private const float SheenStart = -0.20f;
    private const float SheenEnd = 1.25f;

    private static readonly int HoverBoostId = Shader.PropertyToID("_HoverBoost");
    private static readonly int SheenProgressId = Shader.PropertyToID("_SheenProgress");
    private static readonly int LocalRectId = Shader.PropertyToID("_LocalRect");

    private static Shader cachedHoverShader;
    private static bool shaderLookupAttempted;

    private Selectable selectable;
    private RectTransform rectTransform;
    private Image targetImage;
    private Material originalMaterial;
    private Material hoverMaterialInstance;
    private bool materialApplied;
    private bool canUseSilhouetteShader;

    private Vector3 baseScale = Vector3.one;
    private bool baseScaleCaptured;
    private float currentScaleFactor = 1f;
    private float currentHoverBoost;

    private bool isHovered;
    private bool isPressed;
    private bool isAnimating;

    private bool sheenActive;
    private float sheenElapsed;

    public static bool IsLeftMousePressed()
    {
        return Mouse.current != null && Mouse.current.leftButton.isPressed;
    }

    public static bool IsEligible(Button btn)
    {
        if (btn == null) return false;
        if (btn.GetComponentInParent<TutorialDialogBoxUI>(true) != null) return false;
        if (btn.GetComponentInParent<StoryReplayBarUI>(true) != null) return false;
        if (btn.GetComponentInParent<TutorialReplayUIController>(true) != null) return false;
        if (btn.GetComponent<ProfileChainHoverAnimator>() != null || btn.GetComponent<ProfileChainRelay>() != null) return false;

        var rt = btn.transform as RectTransform;
        if (rt != null)
        {
            Rect r = rt.rect;
            // Skip full-screen/backdrop click catchers or massive panels
            if (r.width > 900f || r.height > 420f)
                return false;
        }

        // Skip invisible/transparent hit-catcher overlays that have no visible target graphic
        if (btn.targetGraphic == null)
        {
            var img = btn.GetComponent<Image>();
            if (img == null || img.color.a < 0.05f)
                return false;
        }
        else if (btn.targetGraphic.color.a < 0.05f)
        {
            bool hasVisibleChild = false;
            var graphics = btn.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != btn.targetGraphic && graphics[i].color.a >= 0.1f)
                {
                    hasVisibleChild = true;
                    break;
                }
            }
            if (!hasVisibleChild)
                return false;
        }

        return true;
    }

    public void Init(Selectable target)
    {
        selectable = target != null ? target : GetComponent<Selectable>();
        rectTransform = transform as RectTransform;
        ResolveTargetImage();
        CaptureBaseScaleIfNeeded();
    }

    private void Awake()
    {
        if (selectable == null)
            selectable = GetComponent<Selectable>();
        if (rectTransform == null)
            rectTransform = transform as RectTransform;
        ResolveTargetImage();
        CaptureBaseScaleIfNeeded();
    }

    private void ResolveTargetImage()
    {
        if (targetImage != null) return;

        Image img = selectable != null ? selectable.targetGraphic as Image : null;
        if (img == null)
            img = GetComponent<Image>();

        targetImage = img;
        if (targetImage != null && targetImage.sprite != null)
        {
            // Only swap when the Image uses Unity's default UI material so existing custom materials are untouched.
            canUseSilhouetteShader = targetImage.material == targetImage.defaultMaterial;
            originalMaterial = targetImage.material == targetImage.defaultMaterial ? null : targetImage.material;
        }
    }

    private void CaptureBaseScaleIfNeeded()
    {
        if (baseScaleCaptured) return;
        Vector3 s = transform.localScale;
        if (Mathf.Abs(s.x) > 0.001f && Mathf.Abs(s.y) > 0.001f)
        {
            baseScale = s;
            baseScaleCaptured = true;
        }
    }

    private void OnEnable()
    {
        ResolveTargetImage();
        CaptureBaseScaleIfNeeded();
        ResetVisualImmediate();
    }

    private void OnDisable()
    {
        ResetVisualImmediate();
    }

    private void OnDestroy()
    {
        RestoreOriginalMaterial();
        if (hoverMaterialInstance != null)
        {
            Destroy(hoverMaterialInstance);
            hoverMaterialInstance = null;
        }
    }

    private bool CanReact()
    {
        return isActiveAndEnabled && selectable != null && selectable.IsInteractable();
    }

    private float ComputeHoverScale()
    {
        if (rectTransform != null)
        {
            Rect r = rectTransform.rect;
            bool isWideRow = r.width > 340f || (r.height > 1f && (r.width / r.height) >= 3.2f);
            if (isWideRow)
                return WideRowHoverScale;
        }
        return StandaloneHoverScale;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!CanReact()) return;
        CaptureBaseScaleIfNeeded();
        isHovered = true;
        sheenActive = true;
        sheenElapsed = 0f;
        EnsureHoverMaterialApplied();
        isAnimating = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        // Keep isPressed latched while LMB is still held so shrinking to 0.95x near a button's
        // outer edge cannot cause Exit -> unshrink -> Enter -> Hover SFX flutter loops.
        if (!IsLeftMousePressed())
            isPressed = false;
        isAnimating = true;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
        if (!CanReact()) return;
        CaptureBaseScaleIfNeeded();
        isPressed = true;
        EnsureHoverMaterialApplied();
        isAnimating = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPressed = false;
        isAnimating = true;
    }

    private void Update()
    {
        if (!isAnimating) return;

        if (!CanReact())
        {
            ResetVisualImmediate();
            return;
        }

        if (isPressed && !IsLeftMousePressed())
            isPressed = false;

        float targetScale = 1f;
        float targetBoost = 0f;

        if (isPressed)
        {
            targetScale = PressScale;
            targetBoost = 0.35f;
        }
        else if (isHovered)
        {
            targetScale = ComputeHoverScale();
            targetBoost = 1f;
        }

        float dt = Time.unscaledDeltaTime;
        float t = 1f - Mathf.Exp(-AnimSharpness * dt);

        currentScaleFactor = Mathf.Lerp(currentScaleFactor, targetScale, t);
        currentHoverBoost = Mathf.Lerp(currentHoverBoost, targetBoost, t);

        float sheenProgress = 1.5f;
        if (sheenActive)
        {
            sheenElapsed += dt;
            float u = Mathf.Clamp01(sheenElapsed / SheenDuration);
            sheenProgress = Mathf.Lerp(SheenStart, SheenEnd, u);
            if (u >= 1f)
                sheenActive = false;
        }

        bool scaleSettled = Mathf.Abs(currentScaleFactor - targetScale) < 0.001f;
        bool boostSettled = Mathf.Abs(currentHoverBoost - targetBoost) < 0.005f;

        if (scaleSettled) currentScaleFactor = targetScale;
        if (boostSettled) currentHoverBoost = targetBoost;

        ApplyVisualState(sheenProgress);

        if (scaleSettled && boostSettled && !sheenActive && !isHovered && !isPressed)
        {
            RestoreOriginalMaterial();
            isAnimating = false;
        }
    }

    private void ApplyVisualState(float sheenProgress)
    {
        if (baseScaleCaptured)
        {
            transform.localScale = new Vector3(
                baseScale.x * currentScaleFactor,
                baseScale.y * currentScaleFactor,
                baseScale.z);
        }

        if (materialApplied && hoverMaterialInstance != null && targetImage != null)
        {
            Rect r = targetImage.rectTransform.rect;
            Vector4 localRectVec = new Vector4(r.xMin, r.yMin, Mathf.Max(1f, r.width), Mathf.Max(1f, r.height));
            ApplyShaderParams(hoverMaterialInstance, currentHoverBoost, sheenProgress, localRectVec);

            // Also sync stencil-wrapped materialForRendering when button sits inside a Mask/ScrollRect Viewport
            Material renderMat = targetImage.materialForRendering;
            if (renderMat != null && renderMat != hoverMaterialInstance && renderMat.shader == hoverMaterialInstance.shader)
                ApplyShaderParams(renderMat, currentHoverBoost, sheenProgress, localRectVec);
        }
    }

    private static void ApplyShaderParams(Material mat, float boost, float sheenProgress, Vector4 localRect)
    {
        mat.SetFloat(HoverBoostId, boost);
        mat.SetFloat(SheenProgressId, sheenProgress);
        mat.SetVector(LocalRectId, localRect);
    }

    private void ResetVisualImmediate()
    {
        isHovered = false;
        isPressed = false;
        isAnimating = false;
        sheenActive = false;
        sheenElapsed = 0f;
        currentScaleFactor = 1f;
        currentHoverBoost = 0f;

        if (baseScaleCaptured)
            transform.localScale = baseScale;

        RestoreOriginalMaterial();
    }

    private void EnsureHoverMaterialApplied()
    {
        if (!canUseSilhouetteShader || targetImage == null || targetImage.sprite == null) return;
        if (materialApplied) return;

        Shader shader = GetHoverShader();
        if (shader == null) return;

        if (hoverMaterialInstance == null)
        {
            hoverMaterialInstance = new Material(shader)
            {
                name = $"UIHoverSilhouette_{gameObject.name}",
                hideFlags = HideFlags.DontSave
            };
        }

        Rect r = targetImage.rectTransform.rect;
        hoverMaterialInstance.SetFloat(HoverBoostId, currentHoverBoost);
        hoverMaterialInstance.SetFloat(SheenProgressId, sheenActive ? SheenStart : 1.5f);
        hoverMaterialInstance.SetVector(LocalRectId, new Vector4(r.xMin, r.yMin, Mathf.Max(1f, r.width), Mathf.Max(1f, r.height)));

        targetImage.material = hoverMaterialInstance;
        materialApplied = true;
    }

    private void RestoreOriginalMaterial()
    {
        if (!materialApplied) return;
        if (targetImage != null)
            targetImage.material = originalMaterial;
        materialApplied = false;
    }

    private static Shader GetHoverShader()
    {
        if (!shaderLookupAttempted)
        {
            shaderLookupAttempted = true;
            cachedHoverShader = Resources.Load<Shader>("Shaders/UIHoverSilhouette");
            if (cachedHoverShader == null)
                cachedHoverShader = Shader.Find("Pactkeeper/UI/HoverSilhouette");
        }
        return cachedHoverShader;
    }
}
