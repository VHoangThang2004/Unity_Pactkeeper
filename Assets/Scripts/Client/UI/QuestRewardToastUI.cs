using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Non-blocking dark-fantasy reward claim toast banner for 13_Quest.
/// Displays the claimed reward icon (plus optional Unit class frame), "+500 Gems" / item text,
/// and quest title, then fades out smoothly without interrupting multi-quest claiming.
/// Prefab: Assets/Resources/UI/QuestRewardToast.prefab (auto-falls back to procedural UI if missing).
/// </summary>
public class QuestRewardToastUI : MonoBehaviour
{
    private const string DefaultPrefabResourcePath = "UI/QuestRewardToast";

    private static readonly Color32 HeaderGoldColor = new Color32(0xFF, 0xD9, 0x66, 0xFF); // #FFD966
    private static readonly Color32 RewardTextColor = new Color32(0xFA, 0xF3, 0xE3, 0xFF); // #FAF3E3
    private static readonly Color32 QuestSubColor   = new Color32(0xBA, 0xB0, 0xA0, 0xFF); // #BAB0A0

    private static QuestRewardToastUI _instance;

    [Header("Layout & Timing")]
    [SerializeField] private int sortingOrder = 520;
    [SerializeField] private Vector2 baseAnchoredPosition = new Vector2(0f, 345f);
    [SerializeField] private float slideInOffset = 18f;
    [SerializeField] private float fadeInDuration = 0.15f;
    [SerializeField] private float holdDuration = 2.1f;
    [SerializeField] private float fadeOutDuration = 0.35f;

    [Header("Prefab View Refs (Assets/Resources/UI/QuestRewardToast.prefab)")]
    [SerializeField] private Canvas _canvas;
    [SerializeField] private RectTransform _cardRect;
    [SerializeField] private Image _backgroundImage;
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private Image _rewardIconImage;
    [SerializeField] private Image _rewardFrameImage;
    [SerializeField] private TextMeshProUGUI _headerText;
    [SerializeField] private TextMeshProUGUI _rewardText;
    [SerializeField] private TextMeshProUGUI _questTitleText;

    private bool _isPlaying;
    private float _elapsed;

    public static QuestRewardToastUI Instance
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
        var existing = FindAnyObjectByType<QuestRewardToastUI>();
        if (existing != null)
        {
            _instance = existing;
            return;
        }

        QuestRewardToastUI prefab = Resources.Load<QuestRewardToastUI>(DefaultPrefabResourcePath);
        if (prefab != null)
        {
            var inst = Instantiate(prefab);
            inst.name = "QuestRewardToastUI_Canvas";
            DontDestroyOnLoad(inst.gameObject);
            _instance = inst;
            return;
        }

        var root = new GameObject("QuestRewardToastUI_Canvas");
        DontDestroyOnLoad(root);
        _instance = root.AddComponent<QuestRewardToastUI>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        if (_cardRect != null && _rewardText != null)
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

    public static void Show(
        string rewardDisplayText,
        string questTitle,
        Sprite rewardIcon,
        Sprite rewardFrame = null,
        string headerLabel = "REWARD CLAIMED!")
    {
        if (Application.isBatchMode || string.IsNullOrWhiteSpace(rewardDisplayText))
            return;

        Instance?.ShowInternal(rewardDisplayText.Trim(), questTitle, rewardIcon, rewardFrame, headerLabel);
    }

    public static void Hide()
    {
        if (_instance != null)
            _instance.HideImmediate();
    }

    // -------------------------------------------------------
    // Display & Animation
    // -------------------------------------------------------

    private void ShowInternal(
        string rewardDisplayText,
        string questTitle,
        Sprite rewardIcon,
        Sprite rewardFrame,
        string headerLabel)
    {
        EnsureFontAssigned();

        if (_cardRect != null && !_cardRect.gameObject.activeSelf)
            _cardRect.gameObject.SetActive(true);

        if (_headerText != null)
        {
            _headerText.text = string.IsNullOrWhiteSpace(headerLabel) ? "REWARD CLAIMED!" : headerLabel;
            _headerText.color = HeaderGoldColor;
        }

        if (_rewardText != null)
        {
            _rewardText.text = rewardDisplayText;
            _rewardText.color = RewardTextColor;
        }

        if (_questTitleText != null)
        {
            bool hasSub = !string.IsNullOrWhiteSpace(questTitle);
            _questTitleText.gameObject.SetActive(hasSub);
            _questTitleText.text = hasSub ? questTitle.Trim() : string.Empty;
            _questTitleText.color = QuestSubColor;
        }

        if (_rewardIconImage != null)
        {
            _rewardIconImage.sprite = rewardIcon;
            _rewardIconImage.enabled = rewardIcon != null;
            _rewardIconImage.preserveAspect = true;
        }

        if (_rewardFrameImage != null)
        {
            bool showFrame = rewardFrame != null;
            _rewardFrameImage.sprite = rewardFrame;
            _rewardFrameImage.gameObject.SetActive(showFrame);
        }

        if (_cardRect != null)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_cardRect);
            _cardRect.anchoredPosition = baseAnchoredPosition + new Vector2(0f, slideInOffset);
            _cardRect.localScale = Vector3.one * 1.06f;
        }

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
        if (_cardRect != null && _cardRect.gameObject.activeSelf)
            _cardRect.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!_isPlaying)
            return;

        _elapsed += Time.unscaledDeltaTime;
        float total = fadeInDuration + holdDuration + fadeOutDuration;
        if (_elapsed >= total)
        {
            HideImmediate();
            return;
        }

        if (_elapsed < fadeInDuration)
        {
            float t = fadeInDuration > 0.0001f ? Mathf.Clamp01(_elapsed / fadeInDuration) : 1f;
            float ease = 1f - (1f - t) * (1f - t);
            if (_canvasGroup != null)
                _canvasGroup.alpha = ease;
            if (_cardRect != null)
            {
                _cardRect.anchoredPosition = Vector2.Lerp(
                    baseAnchoredPosition + new Vector2(0f, slideInOffset),
                    baseAnchoredPosition,
                    ease);
                _cardRect.localScale = Vector3.one * Mathf.Lerp(1.06f, 1.0f, ease);
            }
        }
        else if (_elapsed < fadeInDuration + holdDuration)
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = 1f;
            if (_cardRect != null)
            {
                _cardRect.anchoredPosition = baseAnchoredPosition;
                _cardRect.localScale = Vector3.one;
            }
        }
        else
        {
            float outElapsed = _elapsed - (fadeInDuration + holdDuration);
            float t = fadeOutDuration > 0.0001f ? Mathf.Clamp01(outElapsed / fadeOutDuration) : 1f;
            if (_canvasGroup != null)
                _canvasGroup.alpha = 1f - t;
            if (_cardRect != null)
                _cardRect.anchoredPosition = baseAnchoredPosition + new Vector2(0f, t * 10f);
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

        if (_canvasGroup == null && _cardRect != null)
            _canvasGroup = _cardRect.GetComponent<CanvasGroup>() ?? _cardRect.gameObject.AddComponent<CanvasGroup>();
        if (_canvasGroup != null)
        {
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;
            _canvasGroup.ignoreParentGroups = true;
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

        var cardObj = new GameObject("ToastCard", typeof(RectTransform), typeof(CanvasGroup), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        cardObj.transform.SetParent(transform, false);
        _cardRect = cardObj.GetComponent<RectTransform>();
        _cardRect.anchorMin = new Vector2(0.5f, 0.5f);
        _cardRect.anchorMax = new Vector2(0.5f, 0.5f);
        _cardRect.pivot = new Vector2(0.5f, 0.5f);
        _cardRect.anchoredPosition = baseAnchoredPosition;

        _canvasGroup = cardObj.GetComponent<CanvasGroup>();
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.interactable = false;
        _canvasGroup.ignoreParentGroups = true;

        var hlg = cardObj.GetComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(22, 24, 14, 14);
        hlg.spacing = 14f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        var csf = cardObj.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Background stretched child (ignoreLayout = true)
        var bgObj = new GameObject("Background", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        bgObj.transform.SetParent(cardObj.transform, false);
        var bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        _backgroundImage = bgObj.GetComponent<Image>();
        _backgroundImage.color = new Color32(0x1A, 0x16, 0x14, 0xEE);
        _backgroundImage.raycastTarget = false;
        bgObj.GetComponent<LayoutElement>().ignoreLayout = true;

        // Icon slot
        var iconRoot = new GameObject("IconSlot", typeof(RectTransform), typeof(LayoutElement));
        iconRoot.transform.SetParent(cardObj.transform, false);
        var iconLe = iconRoot.GetComponent<LayoutElement>();
        iconLe.minWidth = 52f;
        iconLe.preferredWidth = 52f;
        iconLe.minHeight = 52f;
        iconLe.preferredHeight = 52f;

        var iconObj = new GameObject("RewardIcon", typeof(RectTransform), typeof(Image));
        iconObj.transform.SetParent(iconRoot.transform, false);
        var iconRect = iconObj.GetComponent<RectTransform>();
        iconRect.anchorMin = Vector2.zero;
        iconRect.anchorMax = Vector2.one;
        iconRect.offsetMin = Vector2.zero;
        iconRect.offsetMax = Vector2.zero;
        _rewardIconImage = iconObj.GetComponent<Image>();
        _rewardIconImage.preserveAspect = true;
        _rewardIconImage.raycastTarget = false;

        var frameObj = new GameObject("RewardFrame", typeof(RectTransform), typeof(Image));
        frameObj.transform.SetParent(iconRoot.transform, false);
        var frameRect = frameObj.GetComponent<RectTransform>();
        frameRect.anchorMin = Vector2.zero;
        frameRect.anchorMax = Vector2.one;
        frameRect.offsetMin = Vector2.zero;
        frameRect.offsetMax = Vector2.zero;
        _rewardFrameImage = frameObj.GetComponent<Image>();
        _rewardFrameImage.preserveAspect = true;
        _rewardFrameImage.raycastTarget = false;
        frameObj.SetActive(false);

        // Text column
        var textCol = new GameObject("TextColumn", typeof(RectTransform), typeof(VerticalLayoutGroup));
        textCol.transform.SetParent(cardObj.transform, false);
        var vlg = textCol.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 2f;
        vlg.childAlignment = TextAnchor.MiddleLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = false;
        vlg.childForceExpandHeight = false;

        _headerText = CreateText("HeaderText", textCol.transform, 13f, HeaderGoldColor, FontStyles.Bold);
        _rewardText = CreateText("RewardText", textCol.transform, 20f, RewardTextColor, FontStyles.Bold);
        _questTitleText = CreateText("QuestTitleText", textCol.transform, 12.5f, QuestSubColor, FontStyles.Italic);

        EnsureFontAssigned();
        DisableAllRaycasts(gameObject);
    }

    private static TextMeshProUGUI CreateText(string name, Transform parent, float size, Color color, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.fontSize = size;
        tmp.color = color;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    private void EnsureFontAssigned()
    {
        if (_rewardText == null || _rewardText.font != null)
            return;

        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            var anyTmp = FindAnyObjectByType<TMP_Text>();
            if (anyTmp != null) font = anyTmp.font;
        }
        if (font == null) return;

        if (_headerText != null) _headerText.font = font;
        if (_rewardText != null) _rewardText.font = font;
        if (_questTitleText != null) _questTitleText.font = font;
    }

    private static void DisableAllRaycasts(GameObject root)
    {
        var graphics = root.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
            graphics[i].raycastTarget = false;
    }
}
