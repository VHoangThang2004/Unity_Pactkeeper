using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// The pause overlay's background: the main camera's picture (map, units, effects; not the HUD) rendered again at a quarter
/// size, blurred and shown most on the sides, so the middle of the board stays readable. Darker sides, a faint team haze.
/// Values picked by the user in the pause_overlay mockup (2026-12-19). Lives on EyesPanel/BG_Blur (SRPG/Setup Turn Clock);
/// runs only while the panel is shown, and the panel's CanvasGroup fades it.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class PauseBlur : MonoBehaviour
{
    [Tooltip("Blur on the sides, in pixels of the quarter-size copy")]
    [SerializeField] private float sideBlur = 2f;
    [Range(0f, 1f)] [SerializeField] private float midBlur = 0.15f;
    [Tooltip("Size of the clear middle: 1 = half the screen's width")]
    [SerializeField] private float clear = 0.54f;
    [Range(0f, 1f)] [SerializeField] private float sideDark = 0.5f, midDark = 0.12f;
    [Range(0f, 0.5f)] [SerializeField] private float haze = 0.1f;

    const int Downscale = 4;

    RawImage image;
    RenderTexture copy;
    Material material;

    void OnEnable()
    {
        image = GetComponent<RawImage>();
        if (material == null) material = new Material(Resources.Load<Shader>("Shaders/PauseBlur")) { hideFlags = HideFlags.DontSave };
        image.material = material;
        image.raycastTarget = false;
    }

    void LateUpdate()
    {
        int w = Mathf.Max(1, Screen.width / Downscale), h = Mathf.Max(1, Screen.height / Downscale);
        if (copy == null || copy.width != w || copy.height != h)
        {
            Release();
            copy = new RenderTexture(w, h, 24) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "PauseBlurCopy" };
            image.texture = copy;
        }

        Camera cam = Camera.main;
        var request = new RenderPipeline.StandardRequest { destination = copy };
        bool hasCopy = cam != null && RenderPipeline.SupportsRenderRequest(cam, request);
        if (hasCopy) RenderPipeline.SubmitRenderRequest(cam, request);

        material.SetFloat("_HasCopy", hasCopy ? 1f : 0f); // without a copy: only the darkness and haze
        material.SetFloat("_Sigma", sideBlur);
        material.SetFloat("_MidBlur", midBlur);
        material.SetFloat("_Clear", clear);
        material.SetFloat("_SideDark", sideDark);
        material.SetFloat("_MidDark", midDark);
        material.SetFloat("_Haze", haze);
        material.SetFloat("_Aspect", (float)Screen.height / Screen.width);
    }

    void Release()
    {
        if (copy == null) return;
        copy.Release();
        Destroy(copy);
        copy = null;
    }

    void OnDisable() => Release();

    void OnDestroy() { if (material != null) Destroy(material); }
}
