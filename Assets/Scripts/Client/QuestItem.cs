using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Represents a single quest entry in the left-panel list of QuestManager.
///
/// Background image có 4 trạng thái (gán sprite qua Inspector):
///   Normal          — quest thường, chưa chọn
///   Selected        — quest đang được chọn
///   CompletedUnclaimed — đã hoàn thành, chưa nhận thưởng
///   Claimed         — đã nhận thưởng
/// </summary>
public class QuestItem : MonoBehaviour
{
    [Header("UI Elements")]
    [SerializeField] private TMP_Text questNameText;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private Image    backgroundImage;  // đổi sprite theo trạng thái

    [Header("Background Sprites (4 trạng thái)")]
    [SerializeField] private Sprite spriteNormal;           // quest thường
    [SerializeField] private Sprite spriteSelected;         // đang được chọn
    [SerializeField] private Sprite spriteCompletedUnclaimed; // xong chưa nhận
    [SerializeField] private Sprite spriteClaimed;          // đã nhận thưởng

    // ── Runtime ───────────────────────────────────────────────────────────────

    private QuestManager.QuestDisplayData _data;
    private QuestManager                  _manager;
    private bool                          _isSelected;
    private bool                          _isTracked;
    private GameObject                    _trackingBadgeRoot;
    private Vector2                       _progressOrigAnchoredPos;
    private bool                          _progressOrigPosSaved;

    private static readonly Color32 TrackingBgColor     = new Color32(0x0F, 0x24, 0x22, 0xEB); // #0F2422 @ 92%
    private static readonly Color32 TrackingBorderColor = new Color32(0x4E, 0xE2, 0xC0, 0xCC); // #4EE2C0 @ 80%
    private static readonly Color32 TrackingTextColor   = new Color32(0x4E, 0xE2, 0xC0, 0xFF); // #4EE2C0

    public string RuleId => _data?.rule?.id;
    public QuestManager.QuestDisplayData Data => _data;

    // ── Setup ─────────────────────────────────────────────────────────────────

    public void Setup(QuestManager.QuestDisplayData questData, QuestManager questManager)
    {
        _data    = questData;
        _manager = questManager;

        if (questNameText != null)
            questNameText.text = questManager.GetQuestTitle(questData.rule);

        if (progressText != null)
        {
            var pRect = progressText.rectTransform;
            if (!_progressOrigPosSaved && pRect != null)
            {
                _progressOrigAnchoredPos = pRect.anchoredPosition;
                _progressOrigPosSaved = true;
            }

            int target  = Mathf.Max(questData.rule.targetCount, 1);
            int current = Mathf.Min(questData.progress?.currentCount ?? 0, target);
            progressText.text = $"{current} / {target}";
        }

        SetSelected(false);

        bool completed = questData?.progress != null && questData.progress.isCompleted;
        bool tracked   = !completed && QuestTrackPresenter.IsTracking(questData?.rule?.id);
        SetTracked(tracked);
    }

    // ── Click ─────────────────────────────────────────────────────────────────

    public void OnClick()
    {
        if (_data == null || _manager == null) return;
        _manager.OnQuestSelected(this, _data);
    }

    // ── Selection & Tracking ──────────────────────────────────────────────────

    public void SetSelected(bool isSelected)
    {
        _isSelected = isSelected;
        RefreshBackground();
    }

    public void SetTracked(bool isTracked)
    {
        _isTracked = isTracked;

        if (_isTracked)
            EnsureTrackingBadge();

        if (_trackingBadgeRoot != null && _trackingBadgeRoot.activeSelf != _isTracked)
            _trackingBadgeRoot.SetActive(_isTracked);

        if (progressText != null && _progressOrigPosSaved)
        {
            var pRect = progressText.rectTransform;
            pRect.anchoredPosition = _isTracked
                ? new Vector2(_progressOrigAnchoredPos.x, _progressOrigAnchoredPos.y - 11f)
                : _progressOrigAnchoredPos;
        }
    }

    private void EnsureTrackingBadge()
    {
        if (_trackingBadgeRoot != null)
            return;

        var badgeObj = new GameObject("TrackingBadge", typeof(RectTransform), typeof(Image), typeof(Outline));
        badgeObj.transform.SetParent(transform, false);

        var rect = badgeObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(1f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot     = new Vector2(1f, 0.5f);
        rect.anchoredPosition = new Vector2(-18f, 15f);
        rect.sizeDelta = new Vector2(84f, 20f);

        var bg = badgeObj.GetComponent<Image>();
        bg.color = TrackingBgColor;
        bg.raycastTarget = false;

        var border = badgeObj.GetComponent<Outline>();
        border.effectColor = TrackingBorderColor;
        border.effectDistance = new Vector2(1f, -1f);

        var labelObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObj.transform.SetParent(badgeObj.transform, false);

        var labelRect = labelObj.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(4f, 0f);
        labelRect.offsetMax = new Vector2(-4f, 0f);

        var tmp = labelObj.GetComponent<TextMeshProUGUI>();
        tmp.text = "TRACKING";
        tmp.fontSize = 11.5f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = TrackingTextColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;

        if (progressText != null && progressText.font != null)
            tmp.font = progressText.font;
        else if (questNameText != null && questNameText.font != null)
            tmp.font = questNameText.font;
        else if (TMP_Settings.defaultFontAsset != null)
            tmp.font = TMP_Settings.defaultFontAsset;

        _trackingBadgeRoot = badgeObj;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    void RefreshBackground()
    {
        if (backgroundImage == null) return;

        Sprite s;

        if (_isSelected)
        {
            s = spriteSelected;
        }
        else if (_data?.progress == null || !_data.progress.isCompleted)
        {
            s = spriteNormal;
        }
        else if (_data.progress.isReceived)
        {
            s = spriteClaimed;
        }
        else
        {
            s = spriteCompletedUnclaimed;
        }

        backgroundImage.sprite = s;
    }
}
