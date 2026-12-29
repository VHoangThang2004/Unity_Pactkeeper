using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Persistent cross-scene transition controller that reuses the project's existing
/// LoadingScreen.prefab (Assets/Resources/UI/LoadingScreen.prefab) under DontDestroyOnLoad.
/// Keeps the real LoadingScreen UI (artwork + animated LoadingIndicator) visible across
/// SceneManager.LoadScene() so "Display 1 No cameras rendering" and empty camera frames never flash.
/// </summary>
public class SceneTransitionOverlay : MonoBehaviour
{
    private const string LoadingPrefabResourcePath = "UI/LoadingScreen";

    private static SceneTransitionOverlay _instance;

    private LoadingScreen _loadingScreen;
    private Coroutine _autoHideRoutine;

    public static bool IsVisible =>
        _instance != null &&
        _instance._loadingScreen != null &&
        _instance._loadingScreen.IsVisible;

    private static SceneTransitionOverlay EnsureInstance()
    {
        if (_instance != null)
            return _instance;

        var go = new GameObject("SceneTransitionOverlay");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<SceneTransitionOverlay>();
        _instance.EnsureLoadingScreen();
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
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (_loadingScreen != null)
                Destroy(_loadingScreen.gameObject);
            _instance = null;
        }
    }

    private void EnsureLoadingScreen()
    {
        if (_loadingScreen != null)
            return;

        LoadingScreen template = Resources.Load<LoadingScreen>(LoadingPrefabResourcePath);
        if (template == null)
            template = FindAnyObjectByType<LoadingScreen>(FindObjectsInactive.Include);

        if (template == null)
        {
            Debug.LogWarning($"[SceneTransitionOverlay] LoadingScreen prefab not found at Resources/{LoadingPrefabResourcePath} or in active scene.");
            return;
        }

        _loadingScreen = Instantiate(template);
        _loadingScreen.name = "PersistentTransitionLoadingScreen";
        DontDestroyOnLoad(_loadingScreen.gameObject);

        var canvas = _loadingScreen.GetComponent<Canvas>();
        if (canvas != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 9999;
        }

        var scaler = _loadingScreen.GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        _loadingScreen.Hide();
    }

    public static void Show(string message = null, float progress = -1f)
    {
        UISceneTransition.Drop(); // the full screen takes over from the small hourglass
        UISceneTransition.ResetUIFadeFlag();
        var inst = EnsureInstance();
        inst.EnsureLoadingScreen();

        if (inst._autoHideRoutine != null)
        {
            inst.StopCoroutine(inst._autoHideRoutine);
            inst._autoHideRoutine = null;
        }

        if (inst._loadingScreen != null)
            inst._loadingScreen.Show(message, progress);
    }

    public static void Hide()
    {
        UISceneTransition.Drop();
        if (_instance == null)
            return;

        if (_instance._autoHideRoutine != null)
        {
            _instance.StopCoroutine(_instance._autoHideRoutine);
            _instance._autoHideRoutine = null;
        }

        if (_instance._loadingScreen != null)
            _instance._loadingScreen.Hide();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!IsVisible)
            return;

        // Additive overlay host scenes (C{x}_S{y}, except C0_S0) load another scene additively right after Start()
        // and explicitly hand off once their camera / scene-local LoadingScreen is ready.
        bool isOverlayHostScene =
            mode == LoadSceneMode.Single &&
            scene.name.StartsWith("C", System.StringComparison.OrdinalIgnoreCase) &&
            scene.name.Contains("_S") &&
            !scene.name.Equals("C0_S0", System.StringComparison.OrdinalIgnoreCase);

        if (_autoHideRoutine != null)
            StopCoroutine(_autoHideRoutine);

        _autoHideRoutine = StartCoroutine(AutoHideWhenRenderedRoutine(isOverlayHostScene));
    }

    private IEnumerator AutoHideWhenRenderedRoutine(bool isOverlayHostScene)
    {
        float maxWait = isOverlayHostScene ? 6f : 1.5f;
        float elapsed = 0f;

        while (elapsed < maxWait)
        {
            if (!IsVisible)
            {
                _autoHideRoutine = null;
                yield break;
            }

            bool hasActiveCamera = Camera.main != null && Camera.main.isActiveAndEnabled;
            if (!hasActiveCamera)
            {
                var cams = Object.FindObjectsByType<Camera>();
                for (int i = 0; i < cams.Length; i++)
                {
                    if (cams[i] != null && cams[i].isActiveAndEnabled)
                    {
                        hasActiveCamera = true;
                        break;
                    }
                }
            }

            bool hasSceneLoadingScreen = false;
            var loaders = Object.FindObjectsByType<LoadingScreen>();
            for (int i = 0; i < loaders.Length; i++)
            {
                if (loaders[i] != null && loaders[i] != _loadingScreen && loaders[i].IsVisible)
                {
                    hasSceneLoadingScreen = true;
                    break;
                }
            }

            if (hasActiveCamera && !ComponentLoadingView.AnyShowingOutside(null) && (!isOverlayHostScene || hasSceneLoadingScreen || elapsed > 0.5f))
            {
                yield return null;
                break;
            }

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (_loadingScreen != null)
            _loadingScreen.Hide();
        _autoHideRoutine = null;
    }
}
