using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// For short waits: the moment you press, a small hourglass shows over the current screen. The new screen (or the answer of the server)
/// gets ready behind it, then the old picture melts away. Long waits (login, battles) use the full LoadingScreen instead.
/// Cover() starts it, LoadScene() or any other scene load ends it by itself, Drop() ends it when no scene is loaded.
/// </summary>
public class UISceneTransition : MonoBehaviour
{
    private const float ShortestShow = 0.5f; // an hourglass that only blinks up is worse than none
    private const float LongestWait = 8f, MeltSeconds = 0.25f, GiveUpSeconds = 30f;
    private const float Dimmed = 0.8f;

    private static UISceneTransition _instance;

    private CanvasGroup _group;
    private RawImage _picture;
    private Coroutine _run;
    private bool _covering, _shown, _loading, _loaded, _drop;

    /// <summary>True from the press until the new screen starts to appear.</summary>
    public static bool IsCovering => _instance != null && _instance._covering;

    /// <summary>
    /// True while changing between UI-only scenes (and during the destination UI scene's Start),
    /// allowing UI scenes to skip the full loading screen.
    /// </summary>
    public static bool LastLoadWasUIFade { get; private set; }

    public static void ResetUIFadeFlag() => LastLoadWasUIFade = false;

    /// <summary>Once the new scene is there, the hourglass stays until the scene has its content, but not forever.</summary>
    public static bool KeepWaiting(int framesSinceLoad, float secondsSinceLoad, bool stillLoading) =>
        framesSinceLoad < 2 || (stillLoading && secondsSinceLoad < LongestWait);

    public static void LoadScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return;

        if (Application.isBatchMode)
        {
            SceneManager.LoadScene(sceneName);
            return;
        }

        if (_instance != null && _instance._loading) return; // a second click
        Cover();
        _instance.StartCoroutine(_instance.Load(sceneName));
    }

    public static void Cover(string label = "Loading")
    {
        if (Application.isBatchMode) return; // batch mode has no end of frame

        if (_instance == null)
        {
            var go = new GameObject("UISceneTransition_Canvas");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<UISceneTransition>();
            _instance.Build();
        }

        if (_instance._covering)
        {
            _instance._drop = false;
            if (_instance._shown) _instance.ShowHourglass(label);
            return;
        }
        if (_instance._run != null) _instance.StopCoroutine(_instance._run); // still melting from the last one
        _instance._run = _instance.StartCoroutine(_instance.Run(label));
    }

    public static void Drop()
    {
        if (_instance != null && !_instance._loading) _instance._drop = true;
    }

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9998;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>(); // no clicks on either screen meanwhile
        _group = gameObject.AddComponent<CanvasGroup>();
        _picture = UIBuild.Fill("OldScreen", transform).gameObject.AddComponent<RawImage>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_covering && mode == LoadSceneMode.Single) _loaded = true;
    }

    private void ShowHourglass(string label)
    {
        var view = ComponentLoadingView.Show(transform, label, dimBackground: false);
        if (view != null && view.TryGetComponent(out CanvasGroup group)) group.alpha = 1f; // at once, no fade in
    }

    private IEnumerator Load(string sceneName)
    {
        _loading = true;
        while (!_shown) yield return null;
        yield return null; // the hourglass is on the screen before the load can freeze the game
        LastLoadWasUIFade = true;
        SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
    }

    private IEnumerator Run(string label)
    {
        _covering = true;
        _shown = _loaded = _drop = false;
        _group.blocksRaycasts = true;

        yield return new WaitForEndOfFrame(); // still the frame of the click
        if (_picture.texture != null) Destroy(_picture.texture);
        var shot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        shot.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0);
        shot.Apply();
        _picture.texture = shot;
        _picture.color = new Color(Dimmed, Dimmed, Dimmed);
        _group.alpha = 1f;
        ShowHourglass(label);
        _shown = true;

        float shownAt = Time.realtimeSinceStartup, waited = 0f;
        int frames = 0;
        while (true)
        {
            yield return null;
            float shownFor = Time.realtimeSinceStartup - shownAt;
            if (_loaded)
            {
                frames++;
                waited += Time.unscaledDeltaTime;
            }
            bool ready = _drop || (_loaded && !KeepWaiting(frames, waited, ComponentLoadingView.AnyShowingOutside(transform)));
            if ((ready && shownFor >= ShortestShow) || shownFor > GiveUpSeconds) break;
        }

        _covering = _loading = false;
        _group.blocksRaycasts = false;
        // Loading freezes the game for a moment; without the limit that one long frame would skip the whole animation
        for (float t = 0f; t < 1f; t += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f) / MeltSeconds)
        {
            _group.alpha = 1f - Mathf.SmoothStep(0f, 1f, t);
            yield return null;
        }

        _group.alpha = 0f;
        ComponentLoadingView.HideImmediate(transform);
        _picture.texture = null;
        Destroy(shot);
        _run = null;
    }
}
