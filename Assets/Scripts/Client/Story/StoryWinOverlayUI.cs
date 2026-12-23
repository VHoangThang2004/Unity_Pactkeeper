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
    GameObject _drillBannerRoot;
    TMP_Text _drillBannerText;
    bool _isTrainingDrill;

    private void OnDisable()
    {
        // Safety reset: never leave training-drill banner state leaking into C1-C4 or PvP
        ResetBannerToDefaultVictory();
    }

    private void ResetBannerToDefaultVictory()
    {
        _isTrainingDrill = false;
        if (_drillBannerRoot != null)
            _drillBannerRoot.SetActive(false);
        if (winLoseImage != null)
            winLoseImage.gameObject.SetActive(true);
        if (titleText != null)
            titleText.text = "VICTORY";
    }

    void PlayClip()
    {
        if (_isTrainingDrill)
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.RewardClaim);
            return;
        }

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
        int maxAllyDeathsAllowed = -1,
        string customTitle = null,
        bool isTrainingDrill = false)
    {
        _isTrainingDrill = isTrainingDrill;
        gameObject.SetActive(true);
        ApplyHeaderBanner(customTitle, isTrainingDrill);
        PlayClip();
        if (entrance != null)
            StopCoroutine(entrance);

        RectTransform headerRect = (isTrainingDrill && _drillBannerRoot != null)
            ? _drillBannerRoot.GetComponent<RectTransform>()
            : winLoseImage;
        entrance = StartCoroutine(ResultEntrance.Play(resultContentPanel, headerRect, slideDistance, slideDuration));

        if (titleText != null)
            titleText.text = !string.IsNullOrEmpty(customTitle) ? customTitle : (isTrainingDrill ? "DRILL COMPLETE" : "VICTORY");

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
                    ? $"Clear Condition: Defeat all enemies  •  Max Allies Fallen: {maxAllyDeathsAllowed}  •  Limit: {limit} Instants"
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

            statsText.enableAutoSizing = true;
            statsText.fontSizeMin = 15f;
            statsText.fontSizeMax = 24f;
            statsText.textWrappingMode = TextWrappingModes.NoWrap;
            statsText.overflowMode = TextOverflowModes.Overflow;
            statsText.text = $"{instantPart}  |  {fallenPart}";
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

    private void ApplyHeaderBanner(string customTitle, bool isTrainingDrill)
    {
        if (!isTrainingDrill)
        {
            if (_drillBannerRoot != null)
                _drillBannerRoot.SetActive(false);
            if (winLoseImage != null)
                winLoseImage.gameObject.SetActive(true);
            return;
        }

        if (winLoseImage != null)
            winLoseImage.gameObject.SetActive(false);

        EnsureDrillBannerCreated();
        if (_drillBannerRoot != null)
            _drillBannerRoot.SetActive(true);
        if (_drillBannerText != null)
            _drillBannerText.text = string.IsNullOrEmpty(customTitle) ? "DRILL COMPLETE" : customTitle;
    }

    private void EnsureDrillBannerCreated()
    {
        if (_drillBannerRoot != null)
            return;

        Transform parent = winLoseImage != null && winLoseImage.parent != null
            ? winLoseImage.parent
            : (resultContentPanel != null ? resultContentPanel : transform);

        _drillBannerRoot = new GameObject("DrillCompleteBanner", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _drillBannerRoot.transform.SetParent(parent, false);

        var rt = _drillBannerRoot.GetComponent<RectTransform>();
        if (winLoseImage != null)
        {
            rt.anchorMin = winLoseImage.anchorMin;
            rt.anchorMax = winLoseImage.anchorMax;
            rt.pivot = winLoseImage.pivot;
            rt.anchoredPosition = winLoseImage.anchoredPosition;
            rt.sizeDelta = new Vector2(540f, 84f);
        }
        else
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 185f);
            rt.sizeDelta = new Vector2(540f, 84f);
        }
        rt.localScale = Vector3.one;

        var bg = _drillBannerRoot.GetComponent<Image>();
        bg.color = new Color32(0x2A, 0x1D, 0x14, 0xEB);
        bg.raycastTarget = false;

        var outline = _drillBannerRoot.AddComponent<Outline>();
        outline.effectColor = new Color32(0xD8, 0xA8, 0x4E, 0xFF);
        outline.effectDistance = new Vector2(3f, -3f);

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(_drillBannerRoot.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(20f, 8f);
        textRt.offsetMax = new Vector2(-20f, -8f);

        var tmp = textGo.GetComponent<TextMeshProUGUI>();
        if (subtitleText != null && subtitleText.font != null)
            tmp.font = subtitleText.font;
        tmp.text = "DRILL COMPLETE";
        tmp.color = new Color32(0xF8, 0xDF, 0x9C, 0xFF);
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 24f;
        tmp.fontSizeMax = 42f;
        tmp.raycastTarget = false;

        _drillBannerText = tmp;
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
