using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Prefab-backed Victory overlay for Story PvE battles.
/// Attach to the root Canvas of Assets/Prefabs/UI/StoryWinOverlay.prefab
/// so designers can customize background/card/button sprites directly in the Prefab.
/// </summary>
public class StoryWinOverlayUI : MonoBehaviour
{
    [Header("Text References")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private TMP_Text clearConditionsText;
    [SerializeField] private TMP_Text statsText;

    [Header("Action Buttons")]
    [SerializeField] private Button continueButton;

    [Header("Entrance")]
    [SerializeField] private RectTransform resultContentPanel;
    [SerializeField] private RectTransform winLoseImage;
    [SerializeField] private float slideDistance = 700f;
    [SerializeField] private float slideDuration = 0.45f;

    [Header("Audio (phát 1 lần khi mở, không loop)")]
    [SerializeField] private AudioClip victoryClip;

    Coroutine entrance;
    AudioSource audioSource;
    RectTransform _textStackRect;

    void PlayClip()
    {
        if (victoryClip == null)
            return;
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            AudioManager.RouteToSfx(audioSource);
        }
        audioSource.loop = false;
        audioSource.Stop();
        audioSource.clip = victoryClip;
        if (AudioManager.Instance != null)
            AudioManager.Instance.DuckBGM(0.18f, Mathf.Max(2.2f, victoryClip.length + 0.3f), 0.2f);
        audioSource.Play();
    }

    public void Show(
        string subtitle,
        int instantsUsed,
        int unitsLost,
        UnityAction onContinue,
        string clearConditionSummary = null,
        int maxInstants = 150,
        int maxAllyDeathsAllowed = -1)
    {
        gameObject.SetActive(true);
        PlayClip();
        if (entrance != null)
            StopCoroutine(entrance);
        entrance = StartCoroutine(ResultEntrance.Play(resultContentPanel, winLoseImage, slideDistance, slideDuration));

        if (titleText != null && string.IsNullOrEmpty(titleText.text))
            titleText.text = "VICTORY";

        if (subtitleText != null)
        {
            subtitleText.text = string.IsNullOrEmpty(subtitle)
                ? "All enemies defeated! Stage cleared."
                : subtitle;
        }

        if (clearConditionsText != null)
        {
            if (string.IsNullOrEmpty(clearConditionSummary))
            {
                int limit = maxInstants > 0 ? maxInstants : 150;
                clearConditionSummary = maxAllyDeathsAllowed >= 0
                    ? $"Clear Condition: Defeat all enemies  •  Max Allies Fallen: <= {maxAllyDeathsAllowed}  •  Limit: {limit} Instants"
                    : $"Clear Condition: Defeat all enemies within {limit} Instants";
            }
            clearConditionsText.text = clearConditionSummary;
        }

        EnsureNonOverlappingTextLayout();

        if (statsText != null)
        {
            int effectiveMaxInstants = maxInstants > 0 ? maxInstants : 150;
            string instantPart = $"Instants Elapsed: {instantsUsed} / {effectiveMaxInstants}";
            string fallenPart = maxAllyDeathsAllowed >= 0
                ? $"Allies Fallen: {unitsLost} / {maxAllyDeathsAllowed}"
                : $"Allies Fallen: {unitsLost}";

            statsText.text = $"{instantPart}   |   {fallenPart}";
            statsText.color = new Color32(0x3B, 0x23, 0x14, 0xFF);
        }

        if (continueButton != null)
        {
            continueButton.onClick.RemoveAllListeners();
            if (onContinue != null)
                continueButton.onClick.AddListener(onContinue);
        }
    }

    /// <summary>
    /// Places subtitleText and clearConditionsText inside a centered VerticalLayoutGroup with
    /// ContentSizeFitter so multi-line Chapter 0 tutorial summaries and objectives never collide
    /// or overflow outside the parchment card at 1920x1080.
    /// </summary>
    private void EnsureNonOverlappingTextLayout()
    {
        if (subtitleText == null && clearConditionsText == null)
            return;

        Transform cardParent = resultContentPanel != null
            ? resultContentPanel
            : (subtitleText != null ? subtitleText.transform.parent : clearConditionsText.transform.parent);

        if (cardParent == null)
            return;

        if (_textStackRect == null)
        {
            var stackGo = new GameObject(
                "VictoryTextStack",
                typeof(RectTransform),
                typeof(VerticalLayoutGroup));
            stackGo.transform.SetParent(cardParent, false);
            _textStackRect = stackGo.GetComponent<RectTransform>();
            _textStackRect.anchorMin = new Vector2(0.5f, 0.5f);
            _textStackRect.anchorMax = new Vector2(0.5f, 0.5f);
            _textStackRect.pivot = new Vector2(0.5f, 0.5f);
            // Safely spans Y [-125 .. +145] inside VictoryCard: below VictoryIndicator (+184.7) and above Stats (-155.6)
            _textStackRect.anchoredPosition = new Vector2(-2f, 10f);
            _textStackRect.sizeDelta = new Vector2(640f, 270f);

            var vlg = stackGo.GetComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.spacing = 18f;
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            if (subtitleText != null)
            {
                subtitleText.rectTransform.SetParent(_textStackRect, false);
                subtitleText.rectTransform.SetSiblingIndex(0);
                ConfigureStackedText(subtitleText, minFontSize: 20f, maxFontSize: 28f, minHeight: 40f);
            }

            if (clearConditionsText != null)
            {
                clearConditionsText.rectTransform.SetParent(_textStackRect, false);
                clearConditionsText.rectTransform.SetSiblingIndex(1);
                ConfigureStackedText(clearConditionsText, minFontSize: 17f, maxFontSize: 22f, minHeight: 36f);
            }
        }

        if (subtitleText != null)
            subtitleText.ForceMeshUpdate();
        if (clearConditionsText != null)
            clearConditionsText.ForceMeshUpdate();

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_textStackRect);
    }

    private static void ConfigureStackedText(TMP_Text tmp, float minFontSize, float maxFontSize, float minHeight)
    {
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = minFontSize;
        tmp.fontSizeMax = maxFontSize;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.alignment = TextAlignmentOptions.Center;

        var fitter = tmp.GetComponent<ContentSizeFitter>();
        if (fitter == null)
            fitter = tmp.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var le = tmp.GetComponent<LayoutElement>();
        if (le == null)
            le = tmp.gameObject.AddComponent<LayoutElement>();
        le.minHeight = minHeight;
        le.flexibleWidth = 1f;
    }
}
