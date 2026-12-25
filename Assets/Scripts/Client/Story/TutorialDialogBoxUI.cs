using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public enum DialogPosition
{
    Top,
    Center,
    Bottom,
    BottomAboveSkillBar,
    BottomEdge // over the skill bar, so the whole board stays visible
}

/// <summary>
/// Shared, Inspector-editable tutorial dialog box view used across Battle Tutorials
/// and Dialogue Tutorials (PlotSequencer).
/// Features Commander Reinhardt's animated pixel-art speaking portrait, typewriter
/// text streaming, and click-to-fast-forward without ever skipping guided actions.
/// Backing prefab: Assets/Resources/UI/TutorialDialogBox.prefab.
/// </summary>
public class TutorialDialogBoxUI : MonoBehaviour
{
    [Header("View References")]
    [SerializeField] private Canvas rootCanvas;
    [SerializeField] private RectTransform dialogPanel;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text bodyText;
    [SerializeField] private GameObject continueHint;
    [SerializeField] private Sprite confirmButtonSprite;

    [Header("Portrait & Speaking Animation")]
    [SerializeField] private GameObject portraitContainer;
    [SerializeField] private Image portraitImage;
    [SerializeField] private Sprite portraitIdleSprite;
    [SerializeField] private Sprite portraitBlinkSprite;
    [SerializeField] private Sprite[] portraitTalkSprites;
    [SerializeField] private float talkFrameRate = 9f;
    [SerializeField] private float blinkIntervalMin = 2.6f;
    [SerializeField] private float blinkIntervalMax = 4.8f;
    [SerializeField] private float blinkDuration = 0.14f;

    [Header("Typewriter Streaming")]
    [SerializeField] private bool enableTypewriter = true;
    [SerializeField] private float charactersPerSecond = 52f;
    [SerializeField] private string continueHintLabel = "Click to continue >>";
    [SerializeField] private string fastForwardHintLabel = "Click box to finish text >>";

    [Header("Anchored Positions (1920x1080 Canvas)")]
    [SerializeField] private Vector2 topPosition = new Vector2(-40f, 326f);
    [SerializeField] private Vector2 centerPosition = Vector2.zero;
    [SerializeField] private Vector2 bottomPosition = new Vector2(0f, -352f);
    [SerializeField] private Vector2 bottomAboveSkillBarPosition = new Vector2(0f, -172f);
    [SerializeField] private Vector2 bottomEdgePosition = new Vector2(0f, -414f);
    [SerializeField] private float positionGlideSpeed = 14f;

    [Header("Grow Pop-In Animation")]
    [SerializeField] private float startScale = 0.82f;
    [SerializeField] private float popDuration = 0.20f;
    [SerializeField] private float backOvershoot = 1.9f;

    private Coroutine _popRoutine;
    private Coroutine _typewriterRoutine;
    private Button _panelButton;
    private UnityAction _onAdvanceClick;
    private bool _panelClickWired;
    private Vector2 _targetAnchoredPosition;
    private bool _isGlidingPosition;

    private bool _layoutCaptured;
    private Vector2 _defaultPanelSize;
    private Vector2 _defaultTitleOffsetMin;
    private Vector2 _defaultTitleOffsetMax;
    private Vector2 _defaultBodyOffsetMin;
    private Vector2 _defaultBodyOffsetMax;
    private TextAlignmentOptions _defaultTitleAlignment = TextAlignmentOptions.Left;
    private TextAlignmentOptions _defaultBodyAlignment = TextAlignmentOptions.TopLeft;

    private RectTransform _confirmButtonRect;
    private Button _confirmButton;
    private GameObject _inputBlocker;
    private TMP_Text _continueHintText;
    private TutorialMouseIcon _continueMouse;

    private bool _pendingShowContinueHint;
    private bool _isConfirmModalMode;
    private float _nextBlinkTimer = 3.2f;
    private float _blinkRemaining;

    public RectTransform DialogPanel => dialogPanel;
    public GameObject DialogPanelObject => dialogPanel != null ? dialogPanel.gameObject : gameObject;
    public TMP_Text TitleText => titleText;
    public TMP_Text BodyText => bodyText;
    public Image PortraitImage => portraitImage;
    public Sprite PortraitIdleSprite => portraitIdleSprite;
    public Sprite[] PortraitTalkSprites => portraitTalkSprites;
    public DialogPosition CurrentPosition { get; private set; } = DialogPosition.Bottom;
    public bool IsVisible => gameObject.activeSelf && (dialogPanel == null || dialogPanel.gameObject.activeSelf);
    public bool IsTyping { get; private set; }

    private void Awake()
    {
        if (rootCanvas == null)
            rootCanvas = GetComponent<Canvas>();
        if (canvasGroup == null && dialogPanel != null)
            canvasGroup = dialogPanel.GetComponent<CanvasGroup>();
        if (continueHint != null)
            _continueHintText = continueHint.GetComponent<TMP_Text>();

        CaptureDefaultLayout();
        EnsurePortraitSpritesLoaded();
        EnsurePanelButtonWired();
        ResetBlinkTimer();
    }

    private void CaptureDefaultLayout()
    {
        if (_layoutCaptured)
            return;
        _layoutCaptured = true;

        if (dialogPanel != null)
            _defaultPanelSize = dialogPanel.sizeDelta;

        if (titleText != null)
        {
            _defaultTitleOffsetMin = titleText.rectTransform.offsetMin;
            _defaultTitleOffsetMax = titleText.rectTransform.offsetMax;
            _defaultTitleAlignment = titleText.alignment;
        }

        if (bodyText != null)
        {
            _defaultBodyOffsetMin = bodyText.rectTransform.offsetMin;
            _defaultBodyOffsetMax = bodyText.rectTransform.offsetMax;
            _defaultBodyAlignment = bodyText.alignment;
        }
    }

    private void EnsurePortraitSpritesLoaded()
    {
        if (portraitIdleSprite == null)
            portraitIdleSprite = Resources.Load<Sprite>("UI/Tutorial/Reinhardt_Portrait_Idle");
        if (portraitBlinkSprite == null)
            portraitBlinkSprite = Resources.Load<Sprite>("UI/Tutorial/Reinhardt_Portrait_Blink");

        if (portraitTalkSprites == null || portraitTalkSprites.Length == 0)
        {
            var speakA = Resources.Load<Sprite>("UI/Tutorial/Reinhardt_Portrait_SpeakA");
            var speakB = Resources.Load<Sprite>("UI/Tutorial/Reinhardt_Portrait_SpeakB");
            if (speakA != null && speakB != null)
            {
                portraitTalkSprites = portraitIdleSprite != null
                    ? new[] { speakA, speakB, speakA, portraitIdleSprite }
                    : new[] { speakA, speakB };
            }
        }

        if (portraitImage != null && portraitImage.sprite == null && portraitIdleSprite != null)
            portraitImage.sprite = portraitIdleSprite;
    }

    private void EnsurePanelButtonWired()
    {
        if (_panelClickWired || dialogPanel == null)
            return;

        _panelButton = dialogPanel.GetComponent<Button>();
        if (_panelButton == null)
        {
            _panelButton = dialogPanel.gameObject.AddComponent<Button>();
            _panelButton.transition = Selectable.Transition.None;
        }

        _panelButton.onClick.RemoveAllListeners();
        _panelButton.onClick.AddListener(HandleDialogPanelClicked);
        _panelClickWired = true;
    }

    public void SetSortingOrder(int order)
    {
        if (rootCanvas == null)
            rootCanvas = GetComponent<Canvas>();
        if (rootCanvas == null)
            return;

        if (!rootCanvas.isRootCanvas)
            rootCanvas.overrideSorting = true;
        rootCanvas.sortingOrder = order;
    }

    /// <summary>
    /// Sets the advance callback for pure dialogue nodes (TextBox / CompleteAndExit).
    /// Passing null disables advancing on panel click while preserving click-to-fast-forward
    /// for typewriter text on guided tutorial steps (cells, skills, units, inspect).
    /// </summary>
    public void SetOnPanelClick(UnityAction onClick)
    {
        EnsurePanelButtonWired();
        _onAdvanceClick = onClick;
    }

    /// <summary>
    /// Public entry point for clicking the dialog panel (or triggering fast-forward/advance).
    /// If text is currently streaming, ONLY finishes the typewriter text and NEVER invokes
    /// the advance callback.
    /// </summary>
    public void HandleDialogPanelClicked()
    {
        if (TryFastForwardTypewriter())
            return;

        if (_onAdvanceClick != null)
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.ChatPing, 0.7f);
            _onAdvanceClick.Invoke();
        }
    }

    /// <summary>
    /// If typewriter text is currently streaming, immediately reveals the full line
    /// and returns true. Returns false if text was already completely revealed.
    /// Safe to call from fullscreen nextButton clicks before advancing a dialogue node.
    /// </summary>
    public bool TryFastForwardTypewriter()
    {
        if (!IsTyping)
            return false;

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.ChatPing, 0.45f);
        CompleteTypewriter();
        return true;
    }

    /// <summary>
    /// Immediately finishes the active typewriter animation and settles Reinhardt's portrait to Idle.
    /// </summary>
    public void CompleteTypewriter()
    {
        if (_typewriterRoutine != null)
        {
            StopCoroutine(_typewriterRoutine);
            _typewriterRoutine = null;
        }

        IsTyping = false;

        if (bodyText != null)
        {
            bodyText.ForceMeshUpdate(true, true);
            bodyText.maxVisibleCharacters = int.MaxValue;
        }

        ApplyIdlePortrait();
        RefreshContinueHintVisual();
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        if (_isGlidingPosition && dialogPanel != null)
        {
            float t = 1f - Mathf.Exp(-Mathf.Max(1f, positionGlideSpeed) * dt);
            dialogPanel.anchoredPosition = Vector2.Lerp(dialogPanel.anchoredPosition, _targetAnchoredPosition, t);
            if ((dialogPanel.anchoredPosition - _targetAnchoredPosition).sqrMagnitude <= 0.25f)
            {
                dialogPanel.anchoredPosition = _targetAnchoredPosition;
                _isGlidingPosition = false;
            }
        }

        UpdateIdleBlink(dt);
    }

    private void UpdateIdleBlink(float dt)
    {
        if (!IsVisible || IsTyping || _isConfirmModalMode ||
            portraitImage == null || portraitIdleSprite == null || portraitBlinkSprite == null ||
            (portraitContainer != null && !portraitContainer.activeSelf))
        {
            return;
        }

        if (_blinkRemaining > 0f)
        {
            _blinkRemaining -= dt;
            if (_blinkRemaining <= 0f)
            {
                portraitImage.sprite = portraitIdleSprite;
                ResetBlinkTimer();
            }
            return;
        }

        _nextBlinkTimer -= dt;
        if (_nextBlinkTimer <= 0f)
        {
            portraitImage.sprite = portraitBlinkSprite;
            _blinkRemaining = Mathf.Max(0.06f, blinkDuration);
        }
    }

    private void ResetBlinkTimer()
    {
        _blinkRemaining = 0f;
        float minVal = Mathf.Max(1.0f, blinkIntervalMin);
        float maxVal = Mathf.Max(minVal + 0.5f, blinkIntervalMax);
        _nextBlinkTimer = Random.Range(minVal, maxVal);
    }

    private void ApplyIdlePortrait()
    {
        if (portraitImage != null && portraitIdleSprite != null)
            portraitImage.sprite = portraitIdleSprite;
        ResetBlinkTimer();
    }

    public void SetPosition(DialogPosition position)
    {
        SetPosition(position, immediate: !IsVisible);
    }

    public void SetPosition(DialogPosition position, bool immediate)
    {
        CurrentPosition = position;
        _targetAnchoredPosition = ResolveAnchoredPosition(position);

        if (dialogPanel == null)
            return;

        if (immediate || (dialogPanel.anchoredPosition - _targetAnchoredPosition).sqrMagnitude <= 1f)
        {
            dialogPanel.anchoredPosition = _targetAnchoredPosition;
            _isGlidingPosition = false;
        }
        else
        {
            _isGlidingPosition = true;
        }
    }

    public void Show(string title, string body, DialogPosition position, bool showContinueHint = false)
    {
        ShowInternal(title, body, position, showContinueHint, null);
    }

    public void ShowWithConfirm(string title, string body, DialogPosition position, UnityAction onConfirm)
    {
        if (onConfirm == null)
            onConfirm = delegate { };
        ShowInternal(title, body, position, false, onConfirm);
    }

    public void ShowSessionReplacement(string title, string body, UnityAction onConfirm)
    {
        ShowWithConfirm(title, body, DialogPosition.Center, onConfirm);

        if (_confirmButtonRect != null)
        {
            _confirmButtonRect.anchoredPosition = new Vector2(0f, 83f);
            _confirmButtonRect.sizeDelta = new Vector2(300f, 80f);
        }
    }

    private void ShowInternal(string title, string body, DialogPosition position, bool showContinueHint, UnityAction onConfirm)
    {
        CaptureDefaultLayout();
        EnsurePortraitSpritesLoaded();
        EnsurePanelButtonWired();

        bool needsConfirm = onConfirm != null;
        _isConfirmModalMode = needsConfirm;
        _pendingShowContinueHint = showContinueHint && !needsConfirm;

        if (needsConfirm)
        {
            EnsureConfirmButton();
            EnsureInputBlocker();
            if (portraitContainer != null)
                portraitContainer.SetActive(false);

            if (dialogPanel != null)
                dialogPanel.sizeDelta = new Vector2(_defaultPanelSize.x, Mathf.Max(_defaultPanelSize.y, 360f));
            if (titleText != null)
            {
                titleText.rectTransform.offsetMin = new Vector2(64f, _defaultTitleOffsetMin.y);
                titleText.rectTransform.offsetMax = new Vector2(-64f, _defaultTitleOffsetMax.y);
                titleText.alignment = TextAlignmentOptions.Center;
            }
            if (bodyText != null)
            {
                bodyText.rectTransform.offsetMin = new Vector2(64f, 132f);
                bodyText.rectTransform.offsetMax = new Vector2(-64f, -68f);
                bodyText.alignment = TextAlignmentOptions.Center;
            }

            _confirmButton.onClick.RemoveAllListeners();
            _confirmButton.onClick.AddListener(onConfirm);
            _confirmButton.gameObject.SetActive(true);
            _inputBlocker.SetActive(true);
        }
        else
        {
            RestoreDefaultLayout();
            if (portraitContainer != null)
                portraitContainer.SetActive(true);
            if (_confirmButton != null)
                _confirmButton.gameObject.SetActive(false);
            if (_inputBlocker != null)
                _inputBlocker.SetActive(false);
        }

        bool wasVisible = IsVisible;
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
        if (dialogPanel != null && !dialogPanel.gameObject.activeSelf)
            dialogPanel.gameObject.SetActive(true);

        if (titleText != null)
            titleText.text = string.IsNullOrEmpty(title) ? "Commander Reinhardt" : title;

        string cleanBody = body ?? string.Empty;
        if (bodyText != null)
            bodyText.text = cleanBody;

        SetPosition(position, immediate: !wasVisible);

        if (_popRoutine != null)
        {
            StopCoroutine(_popRoutine);
            _popRoutine = null;
        }
        _popRoutine = StartCoroutine(PlayPopInRoutine());

        if (_typewriterRoutine != null)
        {
            StopCoroutine(_typewriterRoutine);
            _typewriterRoutine = null;
        }

        if (enableTypewriter && !needsConfirm && !string.IsNullOrEmpty(cleanBody) && bodyText != null)
        {
            IsTyping = true;
            bodyText.ForceMeshUpdate(true, true);
            int totalChars = bodyText.textInfo != null ? bodyText.textInfo.characterCount : cleanBody.Length;
            if (totalChars <= 0)
            {
                CompleteTypewriter();
            }
            else
            {
                bodyText.maxVisibleCharacters = 0;
                RefreshContinueHintVisual();
                _typewriterRoutine = StartCoroutine(PlayTypewriterRoutine(totalChars));
            }
        }
        else
        {
            CompleteTypewriter();
        }
    }

    public void ShowOrUpdatePosition(string title, string body, DialogPosition position, bool showContinueHint = false)
    {
        string normalizedTitle = string.IsNullOrEmpty(title) ? "Commander Reinhardt" : title;
        string normalizedBody = body ?? string.Empty;

        if (IsVisible &&
            (titleText == null || titleText.text == normalizedTitle) &&
            (bodyText == null || bodyText.text == normalizedBody))
        {
            _pendingShowContinueHint = showContinueHint && !_isConfirmModalMode;
            RefreshContinueHintVisual();
            SetPosition(position, immediate: false);
            return;
        }

        Show(normalizedTitle, normalizedBody, position, showContinueHint);
    }

    public void Hide()
    {
        _isGlidingPosition = false;
        _isConfirmModalMode = false;
        _pendingShowContinueHint = false;
        IsTyping = false;

        if (_popRoutine != null)
        {
            StopCoroutine(_popRoutine);
            _popRoutine = null;
        }
        if (_typewriterRoutine != null)
        {
            StopCoroutine(_typewriterRoutine);
            _typewriterRoutine = null;
        }

        if (bodyText != null)
            bodyText.maxVisibleCharacters = int.MaxValue;

        ApplyIdlePortrait();

        if (canvasGroup != null)
            canvasGroup.alpha = 0f;

        if (dialogPanel != null)
            dialogPanel.localScale = Vector3.one;

        RestoreDefaultLayout();
        if (_confirmButton != null)
            _confirmButton.gameObject.SetActive(false);
        if (_inputBlocker != null)
            _inputBlocker.SetActive(false);
        if (continueHint != null)
            continueHint.SetActive(false);

        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    private void RefreshContinueHintVisual()
    {
        if (continueHint == null)
            return;

        if (_continueHintText == null)
            _continueHintText = continueHint.GetComponent<TMP_Text>();

        if (_isConfirmModalMode)
        {
            continueHint.SetActive(false);
            return;
        }

        if (_continueMouse != null)
            _continueMouse.Show(TutorialMouseIcon.Press.None);

        if (IsTyping)
        {
            continueHint.SetActive(true);
            if (_continueHintText != null)
            {
                _continueHintText.text = fastForwardHintLabel;
                _continueHintText.color = new Color(0.86f, 0.76f, 0.52f, 0.72f);
            }
            return;
        }

        continueHint.SetActive(_pendingShowContinueHint);
        if (_pendingShowContinueHint && _continueHintText != null)
        {
            _continueHintText.text = continueHintLabel;
            _continueHintText.color = new Color(0.95f, 0.81f, 0.44f, 0.96f);

            // Left of the words, which are right-aligned
            var hintRect = _continueHintText.rectTransform;
            if (_continueMouse == null)
                _continueMouse = TutorialMouseIcon.Create(hintRect, 2f);
            var mouseRect = (RectTransform)_continueMouse.transform;
            mouseRect.anchorMin = mouseRect.anchorMax = new Vector2(1f, 0.5f);
            mouseRect.pivot = new Vector2(1f, 0.5f);
            mouseRect.anchoredPosition = new Vector2(-_continueHintText.preferredWidth - 10f, 4f);
            _continueMouse.Show(TutorialMouseIcon.Press.Left);
        }
    }

    private IEnumerator PlayTypewriterRoutine(int initialTotalChars)
    {
        float cps = Mathf.Max(10f, charactersPerSecond);
        float frameInterval = 1f / Mathf.Max(2f, talkFrameRate);
        float charAccumulator = 0f;
        float talkTimer = 0f;
        int talkFrameIdx = 0;
        int revealed = 0;

        if (portraitImage != null && portraitTalkSprites != null && portraitTalkSprites.Length > 0)
            portraitImage.sprite = portraitTalkSprites[0];

        int totalChars = initialTotalChars;
        while (revealed < totalChars)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // Animate Commander Reinhardt's speaking sprite sheet smoothly while text streams
            if (portraitImage != null && portraitTalkSprites != null && portraitTalkSprites.Length > 0)
            {
                talkTimer += dt;
                if (talkTimer >= frameInterval)
                {
                    talkTimer -= frameInterval;
                    talkFrameIdx = (talkFrameIdx + 1) % portraitTalkSprites.Length;
                    if (portraitTalkSprites[talkFrameIdx] != null)
                        portraitImage.sprite = portraitTalkSprites[talkFrameIdx];
                }
            }

            charAccumulator += dt * cps;
            int step = Mathf.FloorToInt(charAccumulator);
            if (step > 0)
            {
                charAccumulator -= step;
                revealed = Mathf.Min(totalChars, revealed + step);
                if (bodyText != null)
                {
                    bodyText.maxVisibleCharacters = revealed;
                    if (bodyText.textInfo != null && bodyText.textInfo.characterCount > totalChars)
                        totalChars = bodyText.textInfo.characterCount;

                    // Subtle natural pause on sentence punctuation
                    if (revealed > 0 && revealed < totalChars &&
                        bodyText.textInfo != null && revealed - 1 < bodyText.textInfo.characterInfo.Length)
                    {
                        char lastCh = bodyText.textInfo.characterInfo[revealed - 1].character;
                        if (lastCh == '.' || lastCh == '!' || lastCh == '?')
                            charAccumulator -= 2.4f;
                        else if (lastCh == ',' || lastCh == ':')
                            charAccumulator -= 1.0f;
                    }
                }
            }

            yield return null;
        }

        _typewriterRoutine = null;
        CompleteTypewriter();
    }

    private void EnsureConfirmButton()
    {
        if (_confirmButton != null || dialogPanel == null)
            return;

        var buttonObject = new GameObject("ConfirmButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(dialogPanel, false);
        _confirmButtonRect = buttonObject.GetComponent<RectTransform>();
        _confirmButtonRect.anchorMin = new Vector2(0.5f, 0f);
        _confirmButtonRect.anchorMax = new Vector2(0.5f, 0f);
        _confirmButtonRect.pivot = new Vector2(0.5f, 0.5f);
        _confirmButtonRect.anchoredPosition = new Vector2(0f, 60f);
        _confirmButtonRect.sizeDelta = new Vector2(300f, 116f);

        var image = buttonObject.GetComponent<Image>();
        image.sprite = confirmButtonSprite;
        image.preserveAspect = true;
        image.raycastTarget = true;

        _confirmButton = buttonObject.GetComponent<Button>();
        _confirmButton.targetGraphic = image;
        _confirmButton.transition = Selectable.Transition.ColorTint;
        _confirmButton.navigation = new Navigation { mode = Navigation.Mode.None };
        buttonObject.SetActive(false);
    }

    private void EnsureInputBlocker()
    {
        if (_inputBlocker != null)
            return;

        _inputBlocker = new GameObject("ModalInputBlocker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _inputBlocker.transform.SetParent(transform, false);
        var rect = _inputBlocker.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        var image = _inputBlocker.GetComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0f);
        image.raycastTarget = true;
        _inputBlocker.transform.SetAsFirstSibling();
        _inputBlocker.SetActive(false);
    }

    private void RestoreDefaultLayout()
    {
        if (!_layoutCaptured)
            return;

        if (dialogPanel != null)
            dialogPanel.sizeDelta = _defaultPanelSize;
        if (titleText != null)
        {
            titleText.rectTransform.offsetMin = _defaultTitleOffsetMin;
            titleText.rectTransform.offsetMax = _defaultTitleOffsetMax;
            titleText.alignment = _defaultTitleAlignment;
        }
        if (bodyText != null)
        {
            bodyText.rectTransform.offsetMin = _defaultBodyOffsetMin;
            bodyText.rectTransform.offsetMax = _defaultBodyOffsetMax;
            bodyText.alignment = _defaultBodyAlignment;
        }
    }

    private Vector2 ResolveAnchoredPosition(DialogPosition position)
    {
        return position switch
        {
            DialogPosition.Top => topPosition,
            DialogPosition.Center => centerPosition,
            DialogPosition.BottomAboveSkillBar => bottomAboveSkillBarPosition,
            DialogPosition.BottomEdge => bottomEdgePosition,
            _ => bottomPosition,
        };
    }

    private IEnumerator PlayPopInRoutine()
    {
        if (dialogPanel != null)
        {
            dialogPanel.pivot = new Vector2(0.5f, 0.5f);
            dialogPanel.localScale = new Vector3(startScale, startScale, 1f);
        }

        if (canvasGroup != null)
            canvasGroup.alpha = 0f;

        float duration = Mathf.Max(0.01f, popDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            float c1 = backOvershoot;
            float c3 = c1 + 1f;
            float u = t - 1f;
            float eased = 1f + c3 * u * u * u + c1 * u * u;

            float scale = Mathf.LerpUnclamped(startScale, 1f, eased);
            if (dialogPanel != null)
                dialogPanel.localScale = new Vector3(scale, scale, 1f);

            if (canvasGroup != null)
                canvasGroup.alpha = t;

            yield return null;
        }

        if (dialogPanel != null)
            dialogPanel.localScale = Vector3.one;
        if (canvasGroup != null)
            canvasGroup.alpha = 1f;

        _popRoutine = null;
    }
}
