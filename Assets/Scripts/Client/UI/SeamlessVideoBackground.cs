using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Plays a pre-crossfaded, circularly seamless BT.709 background VideoClip on a UI RawImage
/// using native hardware looping (zero runtime seeking or pausing, preventing WMF decoder stalls).
/// Fades smoothly over the underlying static background sprite once the first video frame is ready.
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

    private RawImage _rawView;
    private VideoPlayer _videoPlayer;
    private RenderTexture _renderTexture;

    private bool _firstFrameReady;
    private float _fadeInElapsed;

    private void Start()
    {
        if (Application.isBatchMode || videoClip == null)
            return;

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
        _videoPlayer.skipOnDrop = true;
        _videoPlayer.playbackSpeed = 1f;
        _videoPlayer.audioOutputMode = muteVideoAudio ? VideoAudioOutputMode.None : VideoAudioOutputMode.Direct;

        _videoPlayer.sendFrameReadyEvents = true;
        _videoPlayer.frameReady += OnFirstFrameReady;
        _videoPlayer.prepareCompleted += OnPrepareCompleted;
        _videoPlayer.errorReceived += OnVideoError;
        _videoPlayer.Prepare();
    }

    private void OnPrepareCompleted(VideoPlayer source)
    {
        source.Play();
    }

    private void OnFirstFrameReady(VideoPlayer source, long frameIdx)
    {
        source.frameReady -= OnFirstFrameReady;
        source.sendFrameReadyEvents = false;
        _firstFrameReady = true;
        _fadeInElapsed = 0f;
    }

    private void OnVideoError(VideoPlayer source, string message)
    {
        Debug.LogWarning($"[SeamlessVideoBackground] Video error: {message}");
    }

    private void Update()
    {
        if (!_firstFrameReady || _rawView == null)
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
        if (_videoPlayer != null)
        {
            _videoPlayer.frameReady -= OnFirstFrameReady;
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
