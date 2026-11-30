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

    // ── Setup ─────────────────────────────────────────────────────────────────

    public void Setup(QuestManager.QuestDisplayData questData, QuestManager questManager)
    {
        _data    = questData;
        _manager = questManager;

        if (questNameText != null)
            questNameText.text = questManager.GetQuestTitle(questData.rule);

        if (progressText != null)
        {
            int target  = Mathf.Max(questData.rule.targetCount, 1);
            int current = Mathf.Min(questData.progress?.currentCount ?? 0, target);
            progressText.text = $"{current} / {target}";
        }

        SetSelected(false);
    }

    // ── Click ─────────────────────────────────────────────────────────────────

    public void OnClick()
    {
        if (_data == null || _manager == null) return;
        _manager.OnQuestSelected(this, _data);
    }

    // ── Selection ─────────────────────────────────────────────────────────────

    public void SetSelected(bool isSelected)
    {
        _isSelected = isSelected;
        RefreshBackground();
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
