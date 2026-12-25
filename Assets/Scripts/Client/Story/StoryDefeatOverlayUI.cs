using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Prefab-backed Defeat / Retry / Exit overlay for Story PvE battles.
/// Attach to the root Canvas of Assets/Prefabs/UI/StoryDefeatOverlay.prefab
/// so designers can swap background/card/button sprites directly in the Prefab.
/// </summary>
public class StoryDefeatOverlayUI : MonoBehaviour
{
    [Header("Text References")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text reasonText;
    [SerializeField] private TMP_Text clearConditionsText;
    [SerializeField] private TMP_Text statsText;

    [Header("Action Buttons")]
    [SerializeField] private Button retryButton;
    [SerializeField] private Button exitButton;

    [Header("Entrance")]
    [SerializeField] private RectTransform resultContentPanel;
    [SerializeField] private RectTransform winLoseImage;
    [SerializeField] private float slideDistance = 700f;
    [SerializeField] private float slideDuration = 0.45f;

    [Header("Audio (phát 1 lần khi mở, không loop)")]
    [SerializeField] private AudioClip defeatClip;

    Coroutine entrance;
    AudioSource audioSource;
    GameObject _timeUpBannerRoot;
    TMP_Text _timeUpBannerText;

    /// <summary>
    /// Returns true when a timed challenge ran out of Instants without losing any ally unit
    /// (e.g. C0_S2 > 20 Instants with 0 fallen), so the UI shows "TIME UP" instead of "DEFEAT".
    /// </summary>
    public static bool ShouldShowTimeUpBanner(int instantsUsed, int maxInstants, int unitsLost)
    {
        return maxInstants > 0 && instantsUsed > maxInstants && unitsLost <= 0;
    }

    private void OnDisable()
    {
        if (_timeUpBannerRoot != null)
            _timeUpBannerRoot.SetActive(false);
        if (winLoseImage != null)
            winLoseImage.gameObject.SetActive(true);
    }

    void PlayClip()
    {
        if (defeatClip == null)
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
        audioSource.clip = defeatClip;
        if (AudioManager.Instance != null)
            AudioManager.Instance.DuckBGM(0.18f, Mathf.Max(2.2f, defeatClip.length + 0.3f), 0.2f);
        audioSource.Play();
    }

    public void Show(
        string failReason,
        int instantsUsed,
        int unitsLost,
        UnityAction onRetry,
        UnityAction onExit,
        string clearConditionSummary = null,
        int maxInstants = 150,
        int maxAllyDeathsAllowed = -1,
        bool isTimeUp = false,
        string tip = null)
    {
        int effectiveMaxInstants = maxInstants > 0 ? maxInstants : 150;
        bool useTimeUp = isTimeUp || ShouldShowTimeUpBanner(instantsUsed, effectiveMaxInstants, unitsLost);

        gameObject.SetActive(true);
        ApplyHeaderBanner(useTimeUp);
        PlayClip();
        if (entrance != null)
            StopCoroutine(entrance);

        RectTransform headerRect = (useTimeUp && _timeUpBannerRoot != null)
            ? _timeUpBannerRoot.GetComponent<RectTransform>()
            : winLoseImage;
        entrance = StartCoroutine(ResultEntrance.Play(resultContentPanel, headerRect, slideDistance, slideDuration));

        if (titleText != null)
            titleText.text = useTimeUp ? "TIME UP" : "DEFEAT";

        if (reasonText != null)
        {
            if (useTimeUp)
            {
                reasonText.text = $"Time's up: Instant {effectiveMaxInstants + 1}. {(string.IsNullOrEmpty(tip) ? "Try a faster route!" : tip)}";
            }
            else
            {
                reasonText.text = string.IsNullOrEmpty(failReason)
                    ? "Your squad could not overcome the enemy."
                    : failReason;
            }
        }

        if (clearConditionsText != null)
        {
            if (string.IsNullOrEmpty(clearConditionSummary))
            {
                clearConditionSummary = maxAllyDeathsAllowed >= 0
                    ? $"Clear Condition: Defeat all enemies  •  Max Allies Fallen: {maxAllyDeathsAllowed}  •  Limit: {effectiveMaxInstants} Instants"
                    : $"Clear Condition: Defeat all enemies within {effectiveMaxInstants} Instants";
            }
            clearConditionsText.text = clearConditionSummary;
        }

        if (statsText != null)
        {
            bool instantExceeded = instantsUsed > effectiveMaxInstants;
            string instantPart = instantExceeded
                ? $"<color=#9E2222>Instants Elapsed: {instantsUsed} / {effectiveMaxInstants}</color>"
                : $"Instants Elapsed: {instantsUsed} / {effectiveMaxInstants}";

            string fallenPart;
            if (maxAllyDeathsAllowed >= 0)
            {
                bool fallenExceeded = unitsLost > maxAllyDeathsAllowed;
                fallenPart = fallenExceeded
                    ? $"<color=#9E2222>Allies Fallen: {unitsLost} / {maxAllyDeathsAllowed}</color>"
                    : $"Allies Fallen: {unitsLost} / {maxAllyDeathsAllowed}";
            }
            else
            {
                fallenPart = $"Allies Fallen: {unitsLost}";
            }

            statsText.enableAutoSizing = true;
            statsText.fontSizeMin = 15f;
            statsText.fontSizeMax = 24f;
            statsText.textWrappingMode = TextWrappingModes.NoWrap;
            statsText.overflowMode = TextOverflowModes.Overflow;
            statsText.color = new Color32(0x3B, 0x23, 0x14, 0xFF);
            statsText.text = $"{instantPart}  |  {fallenPart}";
        }

        if (retryButton != null)
        {
            retryButton.onClick.RemoveAllListeners();
            if (onRetry != null)
                retryButton.onClick.AddListener(onRetry);
        }

        if (exitButton != null)
        {
            exitButton.onClick.RemoveAllListeners();
            if (onExit != null)
                exitButton.onClick.AddListener(onExit);
        }
    }

    private void ApplyHeaderBanner(bool useTimeUp)
    {
        if (!useTimeUp)
        {
            if (_timeUpBannerRoot != null)
                _timeUpBannerRoot.SetActive(false);
            if (winLoseImage != null)
                winLoseImage.gameObject.SetActive(true);
            return;
        }

        if (winLoseImage != null)
            winLoseImage.gameObject.SetActive(false);

        EnsureTimeUpBannerCreated();
        if (_timeUpBannerRoot != null)
            _timeUpBannerRoot.SetActive(true);
        if (_timeUpBannerText != null)
            _timeUpBannerText.text = "TIME UP";
    }

    private void EnsureTimeUpBannerCreated()
    {
        if (_timeUpBannerRoot != null)
            return;

        Transform parent = winLoseImage != null && winLoseImage.parent != null
            ? winLoseImage.parent
            : (resultContentPanel != null ? resultContentPanel : transform);

        _timeUpBannerRoot = new GameObject("TimeUpBanner", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _timeUpBannerRoot.transform.SetParent(parent, false);

        var rt = _timeUpBannerRoot.GetComponent<RectTransform>();
        if (winLoseImage != null)
        {
            rt.anchorMin = winLoseImage.anchorMin;
            rt.anchorMax = winLoseImage.anchorMax;
            rt.pivot = winLoseImage.pivot;
            rt.anchoredPosition = winLoseImage.anchoredPosition;
            rt.sizeDelta = new Vector2(460f, 84f);
        }
        else
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 185f);
            rt.sizeDelta = new Vector2(460f, 84f);
        }
        rt.localScale = Vector3.one;

        var bg = _timeUpBannerRoot.GetComponent<Image>();
        bg.color = new Color32(0x3B, 0x26, 0x16, 0xF5);
        bg.raycastTarget = false;

        var outline = _timeUpBannerRoot.AddComponent<Outline>();
        outline.effectColor = new Color32(0xE0, 0x9F, 0x3E, 0xFF);
        outline.effectDistance = new Vector2(3f, -3f);

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(_timeUpBannerRoot.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(20f, 8f);
        textRt.offsetMax = new Vector2(-20f, -8f);

        var tmp = textGo.GetComponent<TextMeshProUGUI>();
        if (reasonText != null && reasonText.font != null)
            tmp.font = reasonText.font;
        tmp.text = "TIME UP";
        tmp.color = new Color32(0xFF, 0xDC, 0x8A, 0xFF);
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 24f;
        tmp.fontSizeMax = 44f;
        tmp.raycastTarget = false;

        _timeUpBannerText = tmp;
    }
}
