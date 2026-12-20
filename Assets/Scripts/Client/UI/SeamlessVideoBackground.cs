using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Plays a pre-crossfaded, circularly seamless background VideoClip on a UI RawImage
/// using native looping without audio-clock stalls or frame-drop jumps.
/// Defers GPU RenderTexture creation + Prepare() past the initial scene-load spike frames,
/// keeps the underlying static background sprite visible with zero black flash, and fades
/// the video in smoothly only once playback has stabilized across several decoded frames.
/// </summary>
[DisallowMultipleComponent]
public class SeamlessVideoBackground : MonoBehaviour
{
    [Header("Video Asset")]
    [SerializeField] private VideoClip videoClip;
    [SerializeField] private bool muteVideoAudio = true;

    [Header("Reveal & Render Target")]
    [SerializeField] private float initialFadeInDuration = 0.25f;
    [SerializeField] private Vector2Int fallbackResolution = new Vector2Int(1280, 720);

    [Header("Startup Hitch Prevention")]
    [Tooltip("Frames to wait after Start() before creating the RenderTexture and calling Prepare(), avoiding scene-load spikes.")]
    [SerializeField] private int startupDelayFrames = 3;
    [Tooltip("Consecutive decoded frames required before starting the smooth fade-in over the static background sprite.")]
    [SerializeField] private int stableFramesBeforeFade = 4;

    private RawImage _rawView;
    private VideoPlayer _videoPlayer;
    private RenderTexture _renderTexture;
    private Coroutine _startupRoutine;

    private bool _videoReadyToFade;
    private int _decodedFrameCount;
    private float _fadeInElapsed;

    private void Start()
    {
        if (Application.isBatchMode || videoClip == null)
            return;

        // Keep static background sprite underneath visible while we skip initial load spike frames
        _startupRoutine = StartCoroutine(DeferredInitializeRoutine());
    }

    private IEnumerator DeferredInitializeRoutine()
    {
        int waitFrames = Mathf.Max(1, startupDelayFrames);
        for (int i = 0; i < waitFrames; i++)
            yield return null;

        _startupRoutine = null;
        if (videoClip == null)
            yield break;

        int width = videoClip.width > 0 ? (int)videoClip.width : fallbackResolution.x;
        int height = videoClip.height > 0 ? (int)videoClip.height : fallbackResolution.y;

        _renderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
        {
            name = "__LoginSeamlessVideo_RT",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false
        };
        _renderTexture.Create();

        var viewGo = new GameObject("__SeamlessVideoView", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(VideoPlayer));
        viewGo.layer = gameObject.layer;
        viewGo.transform.SetParent(transform, false);

        var rect = viewGo.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;

        _rawView = viewGo.GetComponent<RawImage>();
        _rawView.texture = _renderTexture;
        _rawView.color = new Color(1f, 1f, 1f, 0f);
        _rawView.raycastTarget = false;

        _videoPlayer = viewGo.GetComponent<VideoPlayer>();
        _videoPlayer.playOnAwake = false;
        _videoPlayer.source = VideoSource.VideoClip;
        _videoPlayer.clip = videoClip;
        _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        _videoPlayer.targetTexture = _renderTexture;
        _videoPlayer.aspectRatio = VideoAspectRatio.Stretch;
        _videoPlayer.isLooping = true;
        _videoPlayer.waitForFirstFrame = true;
        _videoPlayer.skipOnDrop = false;
        _videoPlayer.playbackSpeed = 1f;
        _videoPlayer.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        // Disable audio track synchronization completely to prevent audio-clock stalls on loop wrap
        _videoPlayer.audioOutputMode = VideoAudioOutputMode.None;

        _decodedFrameCount = 0;
        _videoReadyToFade = false;
        _fadeInElapsed = 0f;

        _videoPlayer.sendFrameReadyEvents = true;
        _videoPlayer.frameReady += OnVideoFrameReady;
        _videoPlayer.prepareCompleted += OnPrepareCompleted;
        _videoPlayer.errorReceived += OnVideoError;
        _videoPlayer.Prepare();
    }

    private void OnPrepareCompleted(VideoPlayer source)
    {
        if (source != null)
            source.Play();
    }

    private void OnVideoFrameReady(VideoPlayer source, long frameIdx)
    {
        _decodedFrameCount++;
        int requiredFrames = Mathf.Max(1, stableFramesBeforeFade);
        if (_decodedFrameCount < requiredFrames)
            return;

        // Playback has stabilized -> detach per-frame event for zero runtime overhead and reveal smoothly
        source.frameReady -= OnVideoFrameReady;
        source.sendFrameReadyEvents = false;
        _videoReadyToFade = true;
        _fadeInElapsed = 0f;
    }

    private void OnVideoError(VideoPlayer source, string message)
    {
        Debug.LogWarning($"[SeamlessVideoBackground] Video error: {message}");
    }

    private void Update()
    {
        if (!_videoReadyToFade || _rawView == null)
            return;

        if (_fadeInElapsed < initialFadeInDuration)
        {
            _fadeInElapsed += Time.unscaledDeltaTime;
            float alpha = initialFadeInDuration <= 0.01f
                ? 1f
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_fadeInElapsed / initialFadeInDuration));
            _rawView.color = new Color(1f, 1f, 1f, alpha);
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && _videoPlayer != null && _videoPlayer.isPrepared && !_videoPlayer.isPlaying)
        {
            _videoPlayer.Play();
        }
    }

    private void OnDestroy()
    {
        if (_startupRoutine != null)
        {
            StopCoroutine(_startupRoutine);
            _startupRoutine = null;
        }

        if (_videoPlayer != null)
        {
            _videoPlayer.frameReady -= OnVideoFrameReady;
            _videoPlayer.prepareCompleted -= OnPrepareCompleted;
            _videoPlayer.errorReceived -= OnVideoError;
            _videoPlayer.sendFrameReadyEvents = false;
            _videoPlayer.Stop();
            _videoPlayer.targetTexture = null;
        }

        if (_rawView != null)
            _rawView.texture = null;

        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
            _renderTexture = null;
        }
    }
}
