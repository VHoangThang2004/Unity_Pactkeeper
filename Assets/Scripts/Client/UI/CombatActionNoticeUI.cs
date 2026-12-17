using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum CombatNoticeTone
{
    Warning, // Soft warm amber-cream (e.g., "Wait for your turn", "Enemy unit - inspect only")
    Error    // Soft coral-red (e.g., "Invalid target", "Not enough SP")
}

/// <summary>
/// Subtle, non-blocking combat feedback banner ("dòng thông báo nhỏ mờ mờ") docked cleanly
/// above the bottom Skill Bar so players immediately understand why a skill or target click
/// cannot execute, without blocking raycasts or stacking spam.
/// Prefab: Assets/Resources/UI/CombatActionNotice.prefab (auto-falls back to procedural UI if missing).
/// </summary>
public class CombatActionNoticeUI : MonoBehaviour
{
    private const string DefaultPrefabResourcePath = "UI/CombatActionNotice";
    private const float SameMessageSfxCooldown = 0.25f;

    private static readonly Color32 WarningTextColor = new Color32(0xFF, 0xD6, 0xA5, 0xFF); // #FFD6A5 warm amber-cream
    private static readonly Color32 ErrorTextColor   = new Color32(0xFF, 0x8F, 0x8F, 0xFF); // #FF8F8F soft coral-red
    private static readonly Color32 PillBgColor      = new Color32(0x14, 0x11, 0x0F, 0xB8); // #14110F @ ~72% alpha

    private static CombatActionNoticeUI _instance;
    private static Sprite _pillSprite;

    [Header("Layout & Timing")]
    [SerializeField] private int sortingOrder = 480;
    [SerializeField] private Vector2 baseAnchoredPosition = new Vector2(0f, -235f);
    [SerializeField] private float riseOffset = 8f;
    [SerializeField] private float fadeInDuration = 0.12f;
    [SerializeField] private float holdDuration = 1.35f;
    [SerializeField] private float fadeOutDuration = 0.35f;

    [Header("Prefab View Refs (Assets/Resources/UI/CombatActionNotice.prefab)")]
    [SerializeField] private Canvas _canvas;
    [SerializeField] private RectTransform _bannerRect;
    [SerializeField] private Image _backgroundImage;
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private TextMeshProUGUI _messageText;

    private bool _isPlaying;
    private float _elapsed;
    private string _lastMessage;
    private float _lastSfxTime = -10f;

    public static CombatActionNoticeUI Instance
    {
        get
        {
            if (_instance == null && !Application.isBatchMode)
                CreateInstance();
            return _instance;
        }
    }

    private static void CreateInstance()
    {
        var existing = FindAnyObjectByType<CombatActionNoticeUI>();
        if (existing != null)
        {
            _instance = existing;
            return;
        }

        CombatActionNoticeUI prefab = Resources.Load<CombatActionNoticeUI>(DefaultPrefabResourcePath);
        if (prefab != null)
        {
            var inst = Instantiate(prefab);
            inst.name = "CombatActionNoticeUI_Canvas";
            DontDestroyOnLoad(inst.gameObject);
            _instance = inst;
            return;
        }

        var root = new GameObject("CombatActionNoticeUI_Canvas");
        DontDestroyOnLoad(root);
        _instance = root.AddComponent<CombatActionNoticeUI>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        if (_bannerRect != null && _messageText != null)
            ConfigurePrefabUI();
        else
            BuildFallbackUI();

        SceneManager.sceneLoaded += OnSceneLoaded;
        HideImmediate();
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

    public static void Show(string message, CombatNoticeTone tone = CombatNoticeTone.Error, bool playSoftSfx = true)
    {
        if (Application.isBatchMode || string.IsNullOrWhiteSpace(message))
            return;

        Instance?.ShowInternal(message.Trim(), tone, playSoftSfx);
    }

    public static void Hide()
    {
        if (_instance != null)
            _instance.HideImmediate();
    }

    // -------------------------------------------------------
    // Display & Animation
    // -------------------------------------------------------

    private void ShowInternal(string message, CombatNoticeTone tone, bool playSoftSfx)
    {
        EnsureFontAssigned();

        if (_bannerRect != null && !_bannerRect.gameObject.activeSelf)
            _bannerRect.gameObject.SetActive(true);

        if (_messageText != null)
        {
            _messageText.text = message;
            _messageText.color = tone == CombatNoticeTone.Error ? ErrorTextColor : WarningTextColor;
        }

        if (_bannerRect != null)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_bannerRect);
            _bannerRect.anchoredPosition = baseAnchoredPosition - new Vector2(0f, riseOffset);
            _bannerRect.localScale = Vector3.one * 1.04f;
        }

        bool isDuplicateRapid = string.Equals(_lastMessage, message, System.StringComparison.Ordinal) &&
                                (Time.unscaledTime - _lastSfxTime) < SameMessageSfxCooldown;

        if (playSoftSfx && !isDuplicateRapid && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUI(UISfxType.Error, tone == CombatNoticeTone.Error ? 0.42f : 0.28f);
            _lastSfxTime = Time.unscaledTime;
        }

        _lastMessage = message;
        _elapsed = 0f;
        _isPlaying = true;

        if (_canvasGroup != null)
            _canvasGroup.alpha = 0f;
    }

    private void HideImmediate()
    {
        _isPlaying = false;
        _elapsed = 0f;
        if (_canvasGroup != null)
            _canvasGroup.alpha = 0f;
        if (_bannerRect != null && _bannerRect.gameObject.activeSelf)
            _bannerRect.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!_isPlaying)
            return;

        _elapsed += Time.unscaledDeltaTime;
        float totalDur = fadeInDuration + holdDuration + fadeOutDuration;

        if (_elapsed >= totalDur)
        {
            HideImmediate();
            return;
        }

        if (_elapsed < fadeInDuration)
        {
            float t = fadeInDuration > 0.0001f ? Mathf.Clamp01(_elapsed / fadeInDuration) : 1f;
            float ease = 1f - (1f - t) * (1f - t);
            if (_canvasGroup != null)
                _canvasGroup.alpha = ease * 0.92f;
            if (_bannerRect != null)
            {
                _bannerRect.anchoredPosition = Vector2.Lerp(
                    baseAnchoredPosition - new Vector2(0f, riseOffset),
                    baseAnchoredPosition,
                    ease);
                _bannerRect.localScale = Vector3.one * Mathf.Lerp(1.04f, 1.0f, ease);
            }
        }
        else if (_elapsed < fadeInDuration + holdDuration)
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = 0.92f;
            if (_bannerRect != null)
            {
                _bannerRect.anchoredPosition = baseAnchoredPosition;
                _bannerRect.localScale = Vector3.one;
            }
        }
        else
        {
            float fadeOutElapsed = _elapsed - (fadeInDuration + holdDuration);
            float t = fadeOutDuration > 0.0001f ? Mathf.Clamp01(fadeOutElapsed / fadeOutDuration) : 1f;
            if (_canvasGroup != null)
                _canvasGroup.alpha = (1f - t) * 0.92f;
            if (_bannerRect != null)
            {
                _bannerRect.anchoredPosition = baseAnchoredPosition + new Vector2(0f, t * 4f);
            }
        }
    }

    // -------------------------------------------------------
    // Prefab & Fallback Setup (Zero Raycast Blocking)
    // -------------------------------------------------------

    private void ConfigurePrefabUI()
    {
        if (_canvas == null)
            _canvas = GetComponent<Canvas>();
        if (_canvas != null)
        {
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = sortingOrder;
        }

        if (_canvasGroup == null && _bannerRect != null)
            _canvasGroup = _bannerRect.GetComponent<CanvasGroup>() ?? _bannerRect.gameObject.AddComponent<CanvasGroup>();
        if (_canvasGroup != null)
        {
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;
            _canvasGroup.ignoreParentGroups = true;
        }

        if (_backgroundImage == null && _bannerRect != null)
            _backgroundImage = _bannerRect.GetComponent<Image>();
        if (_backgroundImage != null && _backgroundImage.sprite == null)
        {
            _backgroundImage.sprite = GetOrCreatePillSprite();
            _backgroundImage.type = Image.Type.Sliced;
        }

        EnsureFontAssigned();
        DisableAllRaycasts(gameObject);
    }

    private void BuildFallbackUI()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = sortingOrder;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        var bannerObj = new GameObject("NoticeBanner", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        bannerObj.transform.SetParent(transform, false);

        _bannerRect = bannerObj.GetComponent<RectTransform>();
        _bannerRect.anchorMin = new Vector2(0.5f, 0.5f);
        _bannerRect.anchorMax = new Vector2(0.5f, 0.5f);
        _bannerRect.pivot = new Vector2(0.5f, 0.5f);
        _bannerRect.anchoredPosition = baseAnchoredPosition;

        _canvasGroup = bannerObj.GetComponent<CanvasGroup>();
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.interactable = false;
        _canvasGroup.ignoreParentGroups = true;

        _backgroundImage = bannerObj.GetComponent<Image>();
        _backgroundImage.sprite = GetOrCreatePillSprite();
        _backgroundImage.type = Image.Type.Sliced;
        _backgroundImage.color = PillBgColor;
        _backgroundImage.raycastTarget = false;

        var hlg = bannerObj.GetComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(16, 16, 6, 6);
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        var csf = bannerObj.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var txtObj = new GameObject("MessageText", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(bannerObj.transform, false);
        _messageText = txtObj.GetComponent<TextMeshProUGUI>();
        _messageText.fontSize = 16f;
        _messageText.fontStyle = FontStyles.Bold;
        _messageText.color = ErrorTextColor;
        _messageText.alignment = TextAlignmentOptions.Center;
        _messageText.textWrappingMode = TextWrappingModes.NoWrap;
        _messageText.raycastTarget = false;

        EnsureFontAssigned();
        DisableAllRaycasts(gameObject);
    }

    private void EnsureFontAssigned()
    {
        if (_messageText == null || _messageText.font != null)
            return;

        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            var anyTmp = FindAnyObjectByType<TMP_Text>();
            if (anyTmp != null) font = anyTmp.font;
        }
        if (font != null)
            _messageText.font = font;
    }

    private static void DisableAllRaycasts(GameObject root)
    {
        var graphics = root.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
            graphics[i].raycastTarget = false;
    }

    private static Sprite GetOrCreatePillSprite()
    {
        if (_pillSprite != null) return _pillSprite;

        const int size = 10;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "CombatNoticePill9Slice"
        };

        var pixels = new Color32[size * size];
        var fill   = new Color32(255, 255, 255, 255);
        var border = new Color32(200, 162, 82, 140);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool corner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                if (corner)
                    pixels[y * size + x] = new Color32(0, 0, 0, 0);
                else if (x == 0 || x == size - 1 || y == 0 || y == size - 1)
                    pixels[y * size + x] = border;
                else
                    pixels[y * size + x] = fill;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);

        _pillSprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(3, 3, 3, 3));

        return _pillSprite;
    }
}
