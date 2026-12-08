using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public enum DialogPosition
{
    Top,
    Center,
    Bottom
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

    [Header("Anchored Positions (1920x1080 Canvas)")]
    [SerializeField] private Vector2 topPosition = new Vector2(-60f, 295f);
    [SerializeField] private Vector2 centerPosition = Vector2.zero;
    [SerializeField] private Vector2 bottomPosition = new Vector2(40f, -315f);

    [Header("Grow Pop-In Animation")]
    [SerializeField] private float startScale = 0.75f;
    [SerializeField] private float popDuration = 0.22f;
    [SerializeField] private float backOvershoot = 2.2f;

    private Coroutine _popRoutine;
    private Button _panelButton;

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

    public void SetPosition(DialogPosition position)
    {
        CurrentPosition = position;
        if (dialogPanel != null)
            dialogPanel.anchoredPosition = ResolveAnchoredPosition(position);
    }

    public void Show(string title, string body, DialogPosition position, bool showContinueHint = false)
    {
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

        SetPosition(position);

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
            SetPosition(position);
            return;
        }

        Show(normalizedTitle, normalizedBody, position, showContinueHint);
    }

    public void Hide()
    {
        if (_popRoutine != null)
        {
            StopCoroutine(_popRoutine);
            _popRoutine = null;
        }

        if (canvasGroup != null)
            canvasGroup.alpha = 0f;

        if (dialogPanel != null)
            dialogPanel.localScale = Vector3.one;

        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    private Vector2 ResolveAnchoredPosition(DialogPosition position)
    {
        return position switch
        {
            DialogPosition.Top => topPosition,
            DialogPosition.Center => centerPosition,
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
