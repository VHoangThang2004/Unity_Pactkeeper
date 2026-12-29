using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Dedicated pixel-art reward confirmation modal for Mailbox reward claims.
/// Uses bespoke pixel sprites under Assets/Resources/UI/MailboxReward/ and displays
/// a dimmed backdrop, claimed Gem amount, source mail title, and updated Gem balance.
/// </summary>
public class MailboxRewardModalUI : MonoBehaviour
{
    private const string FrameSpritePath = "UI/MailboxReward/UI_MailboxReward_Frame";
    private const string GemCrestSpritePath = "UI/MailboxReward/UI_MailboxReward_GemCrest";
    private const string ConfirmBtnSpritePath = "UI/MailboxReward/UI_MailboxReward_ConfirmBtn";

    private static readonly Color32 BackdropColor = new Color32(0x0A, 0x07, 0x06, 0xB4);   // #0A0706 @ ~70% alpha
    private static readonly Color32 HeaderGoldColor = new Color32(0xFF, 0xE1, 0x7D, 0xFF); // #FFE17D
    private static readonly Color32 AmountCyanColor = new Color32(0x7C, 0xF2, 0xFF, 0xFF); // #7CF2FF
    private static readonly Color32 MailTitleColor = new Color32(0xE8, 0xD8, 0xBC, 0xFF);  // #E8D8BC
    private static readonly Color32 BalanceGoldColor = new Color32(0xD2, 0xAE, 0x6D, 0xFF);// #D2AE6D
    private static readonly Color32 ButtonTextColor = new Color32(0xFF, 0xF6, 0xDA, 0xFF); // #FFF6DA
    private static readonly Color32 FallbackCardColor = new Color32(0x2B, 0x1E, 0x17, 0xFA);

    private static MailboxRewardModalUI _instance;

    [Header("Layout & Animation")]
    [SerializeField] private int sortingOrder = 600;
    [SerializeField] private float openDuration = 0.18f;
    [SerializeField] private float closeDuration = 0.12f;

    private Canvas _canvas;
    private CanvasGroup _rootGroup;
    private RectTransform _cardRect;
    private RectTransform _gemCrestRect;
    private UnityEngine.UI.Image _backdropImage;
    private UnityEngine.UI.Button _backdropButton;
    private UnityEngine.UI.Image _cardFrameImage;
    private UnityEngine.UI.Image _gemCrestImage;
    private UnityEngine.UI.Image _confirmBtnImage;
    private UnityEngine.UI.Button _confirmButton;

    private TextMeshProUGUI _headerText;
    private TextMeshProUGUI _amountText;
    private TextMeshProUGUI _mailTitleText;
    private TextMeshProUGUI _balanceText;
    private TextMeshProUGUI _confirmLabelText;

    private Sprite _frameSprite;
    private Sprite _gemCrestSprite;
    private Sprite _confirmBtnSprite;

    private enum ModalState { Hidden, Opening, Open, Closing }
    private ModalState _state = ModalState.Hidden;
    private float _stateTime;
    private float _pulseTime;

    public static MailboxRewardModalUI Instance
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
        var existing = FindAnyObjectByType<MailboxRewardModalUI>();
        if (existing != null)
        {
            _instance = existing;
            return;
        }

        var root = new GameObject("MailboxRewardModalUI_Canvas");
        DontDestroyOnLoad(root);
        _instance = root.AddComponent<MailboxRewardModalUI>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        LoadSprites();
        BuildModalUI();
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

    /// <summary>
    /// Shows the bespoke Mailbox reward confirmation popup with claimed Gem count,
    /// updated total balance, and source mail title.
    /// </summary>
    public static void Show(
        int claimedGems,
        int newGemsBalance,
        string mailTitle,
        string headerLabel = "MAIL REWARD CLAIMED")
    {
        if (Application.isBatchMode)
            return;

        Instance?.ShowInternal(claimedGems, newGemsBalance, mailTitle, headerLabel);
    }

    public static void Hide()
    {
        if (_instance != null)
            _instance.BeginClose(playSfx: false);
    }

    // -------------------------------------------------------
    // State & Animation
    // -------------------------------------------------------

    private void ShowInternal(int claimedGems, int newGemsBalance, string mailTitle, string headerLabel)
    {
        EnsureFontAssigned();
        RefreshSpritesIfNeeded();

        _headerText.text = string.IsNullOrWhiteSpace(headerLabel)
            ? "MAIL REWARD CLAIMED"
            : headerLabel.Trim().ToUpperInvariant();

        string formattedGems = Mathf.Max(0, claimedGems).ToString("N0", CultureInfo.InvariantCulture);
        _amountText.text = $"+{formattedGems} GEMS";

        string cleanTitle = string.IsNullOrWhiteSpace(mailTitle) ? "Mailbox Reward" : mailTitle.Trim();
        _mailTitleText.text = cleanTitle;

        if (newGemsBalance >= 0)
        {
            string formattedBalance = newGemsBalance.ToString("N0", CultureInfo.InvariantCulture);
            _balanceText.text = $"Total Gems: {formattedBalance}";
            _balanceText.gameObject.SetActive(true);
        }
        else
        {
            _balanceText.text = string.Empty;
            _balanceText.gameObject.SetActive(false);
        }

        _canvas.enabled = true;
        _rootGroup.alpha = 0f;
        _rootGroup.interactable = true;
        _rootGroup.blocksRaycasts = true;
        _cardRect.localScale = Vector3.one * 0.86f;
        _gemCrestRect.localScale = Vector3.one;

        _state = ModalState.Opening;
        _stateTime = 0f;
        _pulseTime = 0f;
    }

    private void BeginClose(bool playSfx)
    {
        if (_state == ModalState.Hidden || _state == ModalState.Closing)
            return;

        if (playSfx && AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Confirm);

        _rootGroup.interactable = false;
        _state = ModalState.Closing;
        _stateTime = 0f;
    }

    private void HideImmediate()
    {
        _state = ModalState.Hidden;
        _stateTime = 0f;
        if (_rootGroup != null)
        {
            _rootGroup.alpha = 0f;
            _rootGroup.interactable = false;
            _rootGroup.blocksRaycasts = false;
        }
        if (_canvas != null)
            _canvas.enabled = false;
    }

    private void Update()
    {
        if (_state == ModalState.Hidden)
            return;

        float dt = Time.unscaledDeltaTime;

        if (_state == ModalState.Opening)
        {
            _stateTime += dt;
            float t = Mathf.Clamp01(_stateTime / Mathf.Max(0.01f, openDuration));
            // Smooth ease-out with subtle crisp pop
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            float scale = Mathf.Lerp(0.86f, 1f, eased);
            _cardRect.localScale = Vector3.one * scale;
            _rootGroup.alpha = eased;

            if (t >= 1f)
            {
                _cardRect.localScale = Vector3.one;
                _rootGroup.alpha = 1f;
                _state = ModalState.Open;
            }
        }
        else if (_state == ModalState.Open)
        {
            _pulseTime += dt;
            float pulse = 1f + Mathf.Sin(_pulseTime * 3.0f) * 0.03f;
            _gemCrestRect.localScale = Vector3.one * pulse;

            if (WasDismissKeyPressed())
                BeginClose(playSfx: true);
        }
        else if (_state == ModalState.Closing)
        {
            _stateTime += dt;
            float t = Mathf.Clamp01(_stateTime / Mathf.Max(0.01f, closeDuration));
            float eased = 1f - t;
            _cardRect.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, eased);
            _rootGroup.alpha = eased;

            if (t >= 1f)
                HideImmediate();
        }
    }

    private static bool WasDismissKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            return kb.escapeKey.wasPressedThisFrame
                || kb.enterKey.wasPressedThisFrame
                || kb.numpadEnterKey.wasPressedThisFrame
                || kb.spaceKey.wasPressedThisFrame;
        }
#endif
        return false;
    }

    // -------------------------------------------------------
    // Sprite Loading & UI Construction (uGUI + TMP)
    // -------------------------------------------------------

    private void LoadSprites()
    {
        _frameSprite = Resources.Load<Sprite>(FrameSpritePath);
        _gemCrestSprite = Resources.Load<Sprite>(GemCrestSpritePath);
        _confirmBtnSprite = Resources.Load<Sprite>(ConfirmBtnSpritePath);
    }

    private void RefreshSpritesIfNeeded()
    {
        if (_frameSprite == null) _frameSprite = Resources.Load<Sprite>(FrameSpritePath);
        if (_gemCrestSprite == null) _gemCrestSprite = Resources.Load<Sprite>(GemCrestSpritePath);
        if (_confirmBtnSprite == null) _confirmBtnSprite = Resources.Load<Sprite>(ConfirmBtnSpritePath);

        if (_cardFrameImage != null && _frameSprite != null)
        {
            _cardFrameImage.sprite = _frameSprite;
            _cardFrameImage.color = Color.white;
        }
        if (_gemCrestImage != null && _gemCrestSprite != null)
        {
            _gemCrestImage.sprite = _gemCrestSprite;
            _gemCrestImage.color = Color.white;
            _gemCrestImage.gameObject.SetActive(true);
        }
        if (_confirmBtnImage != null && _confirmBtnSprite != null)
        {
            _confirmBtnImage.sprite = _confirmBtnSprite;
            _confirmBtnImage.color = Color.white;
        }
    }

    private void BuildModalUI()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = sortingOrder;

        var scaler = gameObject.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
        _rootGroup = gameObject.AddComponent<CanvasGroup>();

        // 1. Full-screen dimmed transparent backdrop (catches clicks & blocks underlying mailbox UI)
        var backdropObj = new GameObject("DimBackdrop", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        backdropObj.transform.SetParent(transform, false);
        var backdropRect = backdropObj.GetComponent<RectTransform>();
        backdropRect.anchorMin = Vector2.zero;
        backdropRect.anchorMax = Vector2.one;
        backdropRect.offsetMin = Vector2.zero;
        backdropRect.offsetMax = Vector2.zero;

        _backdropImage = backdropObj.GetComponent<UnityEngine.UI.Image>();
        _backdropImage.color = BackdropColor;
        _backdropImage.raycastTarget = true;

        _backdropButton = backdropObj.GetComponent<UnityEngine.UI.Button>();
        _backdropButton.transition = UnityEngine.UI.Selectable.Transition.None;
        _backdropButton.onClick.AddListener(() => BeginClose(playSfx: true));

        // 2. Centered bespoke pixel-art modal card (660 x 451 matches 480:328 exact aspect ratio)
        var cardObj = new GameObject("RewardModalCard", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        cardObj.transform.SetParent(transform, false);
        _cardRect = cardObj.GetComponent<RectTransform>();
        _cardRect.anchorMin = new Vector2(0.5f, 0.5f);
        _cardRect.anchorMax = new Vector2(0.5f, 0.5f);
        _cardRect.pivot = new Vector2(0.5f, 0.5f);
        _cardRect.anchoredPosition = Vector2.zero;
        _cardRect.sizeDelta = new Vector2(660f, 451f);

        _cardFrameImage = cardObj.GetComponent<UnityEngine.UI.Image>();
        _cardFrameImage.sprite = _frameSprite;
        _cardFrameImage.type = UnityEngine.UI.Image.Type.Simple;
        _cardFrameImage.preserveAspect = true;
        _cardFrameImage.color = _frameSprite != null ? Color.white : FallbackCardColor;
        // True so clicking inside the card does not accidentally pass through to DimBackdrop
        _cardFrameImage.raycastTarget = true;

        // 3. Header title positioned cleanly above the frame's filigree divider
        _headerText = CreateCenteredText(
            "HeaderText",
            cardObj.transform,
            anchoredPos: new Vector2(0f, 124f),
            size: new Vector2(520f, 36f),
            fontSize: 22f,
            color: HeaderGoldColor,
            style: FontStyles.Bold);

        // 4. Bespoke pixel-art Gem Medallion crest
        var crestObj = new GameObject("GemCrestIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        crestObj.transform.SetParent(cardObj.transform, false);
        _gemCrestRect = crestObj.GetComponent<RectTransform>();
        _gemCrestRect.anchorMin = new Vector2(0.5f, 0.5f);
        _gemCrestRect.anchorMax = new Vector2(0.5f, 0.5f);
        _gemCrestRect.pivot = new Vector2(0.5f, 0.5f);
        _gemCrestRect.anchoredPosition = new Vector2(0f, 32f);
        _gemCrestRect.sizeDelta = new Vector2(104f, 104f);

        _gemCrestImage = crestObj.GetComponent<UnityEngine.UI.Image>();
        _gemCrestImage.sprite = _gemCrestSprite;
        _gemCrestImage.preserveAspect = true;
        _gemCrestImage.raycastTarget = false;
        _gemCrestImage.color = Color.white;
        crestObj.SetActive(_gemCrestSprite != null);

        // 5. Big crisp reward amount ("+150 GEMS")
        _amountText = CreateCenteredText(
            "RewardAmountText",
            cardObj.transform,
            anchoredPos: new Vector2(0f, -42f),
            size: new Vector2(520f, 44f),
            fontSize: 34f,
            color: AmountCyanColor,
            style: FontStyles.Bold);

        // 6. Mail title source line (with ellipsis overflow)
        _mailTitleText = CreateCenteredText(
            "MailTitleText",
            cardObj.transform,
            anchoredPos: new Vector2(0f, -76f),
            size: new Vector2(510f, 26f),
            fontSize: 17f,
            color: MailTitleColor,
            style: FontStyles.Normal);
        _mailTitleText.overflowMode = TextOverflowModes.Ellipsis;

        // 7. Updated total balance readout
        _balanceText = CreateCenteredText(
            "TotalBalanceText",
            cardObj.transform,
            anchoredPos: new Vector2(0f, -101f),
            size: new Vector2(500f, 24f),
            fontSize: 16f,
            color: BalanceGoldColor,
            style: FontStyles.Normal);

        // 8. Bespoke forged-gold pixel confirm button ("OK")
        var btnObj = new GameObject("ConfirmButton", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        btnObj.transform.SetParent(cardObj.transform, false);
        var btnRect = btnObj.GetComponent<RectTransform>();
        btnRect.anchorMin = new Vector2(0.5f, 0.5f);
        btnRect.anchorMax = new Vector2(0.5f, 0.5f);
        btnRect.pivot = new Vector2(0.5f, 0.5f);
        btnRect.anchoredPosition = new Vector2(0f, -142f);
        btnRect.sizeDelta = new Vector2(186f, 58f);

        _confirmBtnImage = btnObj.GetComponent<UnityEngine.UI.Image>();
        _confirmBtnImage.sprite = _confirmBtnSprite;
        _confirmBtnImage.type = UnityEngine.UI.Image.Type.Simple;
        _confirmBtnImage.preserveAspect = true;
        _confirmBtnImage.color = Color.white;
        _confirmBtnImage.raycastTarget = true;

        _confirmButton = btnObj.GetComponent<UnityEngine.UI.Button>();
        _confirmButton.targetGraphic = _confirmBtnImage;
        var colors = UnityEngine.UI.ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.12f, 1.08f, 0.96f, 1f);
        colors.pressedColor = new Color(0.84f, 0.78f, 0.70f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = 0.08f;
        _confirmButton.colors = colors;
        _confirmButton.onClick.AddListener(() => BeginClose(playSfx: true));

        _confirmLabelText = CreateCenteredText(
            "ConfirmLabel",
            btnObj.transform,
            anchoredPos: new Vector2(0f, 1f),
            size: new Vector2(160f, 40f),
            fontSize: 21f,
            color: ButtonTextColor,
            style: FontStyles.Bold);
        _confirmLabelText.text = "OK";

        EnsureFontAssigned();
    }

    private static TextMeshProUGUI CreateCenteredText(
        string name,
        Transform parent,
        Vector2 anchoredPos,
        Vector2 size,
        float fontSize,
        Color color,
        FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);

        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    private void EnsureFontAssigned()
    {
        if (_amountText != null && _amountText.font != null)
            return;

        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            var anyTmp = FindAnyObjectByType<TMP_Text>();
            if (anyTmp != null)
                font = anyTmp.font;
        }
        if (font == null)
            return;

        if (_headerText != null) _headerText.font = font;
        if (_amountText != null) _amountText.font = font;
        if (_mailTitleText != null) _mailTitleText.font = font;
        if (_balanceText != null) _balanceText.font = font;
        if (_confirmLabelText != null) _confirmLabelText.font = font;
    }
}
