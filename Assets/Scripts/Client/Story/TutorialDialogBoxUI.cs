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
    BottomAboveSkillBar
}

/// <summary>
/// Shared, Inspector-editable tutorial dialog box view used across Battle Tutorials,
/// Dialogue Tutorials (PlotSequencer), and Meta Onboarding (MetaTutorialDirector).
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

    [Header("Anchored Positions (1920x1080 Canvas)")]
    [SerializeField] private Vector2 topPosition = new Vector2(-70f, 328f);
    [SerializeField] private Vector2 centerPosition = Vector2.zero;
    [SerializeField] private Vector2 bottomPosition = new Vector2(40f, -355f);
    [SerializeField] private Vector2 bottomAboveSkillBarPosition = new Vector2(40f, -175f);
    [SerializeField] private float positionGlideSpeed = 14f;

    [Header("Grow Pop-In Animation")]
    [SerializeField] private float startScale = 0.75f;
    [SerializeField] private float popDuration = 0.22f;
    [SerializeField] private float backOvershoot = 2.2f;

    private Coroutine _popRoutine;
    private Button _panelButton;
    private Vector2 _targetAnchoredPosition;
    private bool _isGlidingPosition;
    private Vector2 _defaultPanelSize;
    private Vector2 _defaultBodySize;
    private RectTransform _confirmButtonRect;
    private Button _confirmButton;
    private GameObject _inputBlocker;

    public RectTransform DialogPanel => dialogPanel;
    public GameObject DialogPanelObject => dialogPanel != null ? dialogPanel.gameObject : gameObject;
    public TMP_Text TitleText => titleText;
    public TMP_Text BodyText => bodyText;
    public DialogPosition CurrentPosition { get; private set; } = DialogPosition.Bottom;
    public bool IsVisible => gameObject.activeSelf && (dialogPanel == null || dialogPanel.gameObject.activeSelf);

    private void Awake()
    {
        if (rootCanvas == null)
            rootCanvas = GetComponent<Canvas>();
        if (canvasGroup == null && dialogPanel != null)
            canvasGroup = dialogPanel.GetComponent<CanvasGroup>();
        if (dialogPanel != null)
            _panelButton = dialogPanel.GetComponent<Button>();
        if (dialogPanel != null)
            _defaultPanelSize = dialogPanel.sizeDelta;
        if (bodyText != null)
            _defaultBodySize = bodyText.rectTransform.sizeDelta;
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

    public void SetOnPanelClick(UnityAction onClick)
    {
        if (dialogPanel == null)
            return;

        if (_panelButton == null)
        {
            _panelButton = dialogPanel.GetComponent<Button>();
            if (_panelButton == null)
            {
                _panelButton = dialogPanel.gameObject.AddComponent<Button>();
                _panelButton.transition = Selectable.Transition.None;
            }
        }

        _panelButton.onClick.RemoveAllListeners();
        if (onClick != null)
        {
            _panelButton.onClick.AddListener(() =>
            {
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlayUI(UISfxType.ChatPing, 0.7f);
                onClick.Invoke();
            });
        }
    }

    private void Update()
    {
        if (!_isGlidingPosition || dialogPanel == null)
            return;

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        float t = 1f - Mathf.Exp(-Mathf.Max(1f, positionGlideSpeed) * dt);
        dialogPanel.anchoredPosition = Vector2.Lerp(dialogPanel.anchoredPosition, _targetAnchoredPosition, t);
        if ((dialogPanel.anchoredPosition - _targetAnchoredPosition).sqrMagnitude <= 0.25f)
        {
            dialogPanel.anchoredPosition = _targetAnchoredPosition;
            _isGlidingPosition = false;
        }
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
        bool needsConfirm = onConfirm != null;
        if (needsConfirm)
        {
            EnsureConfirmButton();
            EnsureInputBlocker();
            if (dialogPanel != null)
                dialogPanel.sizeDelta = new Vector2(_defaultPanelSize.x, Mathf.Max(_defaultPanelSize.y, 360f));
            if (bodyText != null)
                bodyText.rectTransform.sizeDelta = new Vector2(_defaultBodySize.x, Mathf.Min(_defaultBodySize.y, -280f));

            _confirmButton.onClick.RemoveAllListeners();
            _confirmButton.onClick.AddListener(onConfirm);
            _confirmButton.gameObject.SetActive(true);
            _inputBlocker.SetActive(true);
        }
        else
        {
            RestoreDefaultLayout();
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
            titleText.text = string.IsNullOrEmpty(title) ? "Tutorial" : title;

        if (bodyText != null)
            bodyText.text = body ?? string.Empty;

        if (continueHint != null)
            continueHint.SetActive(showContinueHint);

        SetPosition(position, immediate: !wasVisible);

        if (_popRoutine != null)
        {
            StopCoroutine(_popRoutine);
            _popRoutine = null;
        }

        _popRoutine = StartCoroutine(PlayPopInRoutine());
    }

    public void ShowOrUpdatePosition(string title, string body, DialogPosition position, bool showContinueHint = false)
    {
        string normalizedTitle = string.IsNullOrEmpty(title) ? "Tutorial" : title;
        string normalizedBody = body ?? string.Empty;

        if (IsVisible &&
            (titleText == null || titleText.text == normalizedTitle) &&
            (bodyText == null || bodyText.text == normalizedBody))
        {
            if (continueHint != null && continueHint.activeSelf != showContinueHint)
                continueHint.SetActive(showContinueHint);
            SetPosition(position, immediate: false);
            return;
        }

        Show(normalizedTitle, normalizedBody, position, showContinueHint);
    }

    public void Hide()
    {
        _isGlidingPosition = false;
        if (_popRoutine != null)
        {
            StopCoroutine(_popRoutine);
            _popRoutine = null;
        }

        if (canvasGroup != null)
            canvasGroup.alpha = 0f;

        if (dialogPanel != null)
            dialogPanel.localScale = Vector3.one;

        RestoreDefaultLayout();
        if (_confirmButton != null)
            _confirmButton.gameObject.SetActive(false);
        if (_inputBlocker != null)
            _inputBlocker.SetActive(false);

        if (gameObject.activeSelf)
            gameObject.SetActive(false);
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
        if (dialogPanel != null)
            dialogPanel.sizeDelta = _defaultPanelSize;
        if (bodyText != null)
            bodyText.rectTransform.sizeDelta = _defaultBodySize;
    }

    private Vector2 ResolveAnchoredPosition(DialogPosition position)
    {
        return position switch
        {
            DialogPosition.Top => topPosition,
            DialogPosition.Center => centerPosition,
            DialogPosition.BottomAboveSkillBar => bottomAboveSkillBarPosition,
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

            // EaseOutBack with ~1.04 peak overshoot when scaling from 0.75 -> 1.0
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
