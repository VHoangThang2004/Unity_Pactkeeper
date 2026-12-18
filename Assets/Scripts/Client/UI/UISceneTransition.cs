using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Lightweight 0.15s black fade transition (Time.unscaledDeltaTime) for switching between
/// UI-only scenes (MainMenu, UnitList, UnitConfig, Ranking, Gacha, Inventory, Quest, Chat, Event),
/// reserving the full-screen Tavern Loading Screen strictly for entering/exiting Battle scenes.
/// </summary>
public class UISceneTransition : MonoBehaviour
{
    private const float DefaultFadeDuration = 0.15f;

    private static UISceneTransition _instance;

    private Canvas _canvas;
    private CanvasGroup _canvasGroup;
    private Image _fadeImage;
    private bool _isTransitioning;

    public static bool IsTransitioning => _instance != null && _instance._isTransitioning;

    /// <summary>
    /// True while transitioning between UI-only scenes (and during the destination UI scene's Start),
    /// allowing UI scenes to skip the full-screen Tavern Loading Screen.
    /// </summary>
    public static bool LastLoadWasUIFade { get; private set; }

    public static void ResetUIFadeFlag()
    {
        LastLoadWasUIFade = false;
    }

    public static void LoadScene(string sceneName, float fadeDuration = DefaultFadeDuration)
    {
        if (string.IsNullOrEmpty(sceneName))
            return;

        if (Application.isBatchMode)
        {
            SceneManager.LoadScene(sceneName);
            return;
        }

        var inst = EnsureInstance();
        if (inst._isTransitioning)
            return;

        inst.StartCoroutine(inst.TransitionRoutine(sceneName, Mathf.Max(0.05f, fadeDuration)));
    }

    private static UISceneTransition EnsureInstance()
    {
        if (_instance != null)
            return _instance;

        var go = new GameObject("UISceneTransition_Canvas");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<UISceneTransition>();
        _instance.BuildOverlay();
        return _instance;
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        BuildOverlay();
    }

    private void OnDestroy()
    {
        if (_instance == this)
            _instance = null;
    }

    private void BuildOverlay()
    {
        if (_canvas != null)
            return;

        _canvas = gameObject.GetOrAddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.overrideSorting = true;
        _canvas.sortingOrder = 9998;

        var scaler = gameObject.GetOrAddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var imgObj = new GameObject("FadeOverlay", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        imgObj.transform.SetParent(transform, false);

        var rt = imgObj.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        _fadeImage = imgObj.GetComponent<Image>();
        _fadeImage.color = Color.black;
        _fadeImage.raycastTarget = true;

        _canvasGroup = imgObj.GetComponent<CanvasGroup>();
        _canvasGroup.alpha = 0f;
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.interactable = false;
    }

    private IEnumerator TransitionRoutine(string sceneName, float duration)
    {
        _isTransitioning = true;
        LastLoadWasUIFade = true;

        BuildOverlay();
        _canvasGroup.blocksRaycasts = true;

        // 1. Fade to black (0.15s unscaled)
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            _canvasGroup.alpha = Mathf.Clamp01(elapsed / duration);
            yield return null;
        }
        _canvasGroup.alpha = 1f;

        // 2. Load target UI scene asynchronously
        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        if (op != null)
        {
            while (!op.isDone)
                yield return null;
        }
        else
        {
            SceneManager.LoadScene(sceneName);
        }

        // Allow 1 frame for new scene camera & UI layout initialization
        yield return null;

        // 3. Fade back from black (0.15s unscaled)
        elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            _canvasGroup.alpha = 1f - Mathf.Clamp01(elapsed / duration);
            yield return null;
        }

        _canvasGroup.alpha = 0f;
        _canvasGroup.blocksRaycasts = false;
        _isTransitioning = false;
    }
}
