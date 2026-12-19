using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Represents a single quest entry in the left-panel list of QuestManager.
///
/// Combines Quest Status (InProgress / Tracked / CompletedUnclaimed / Claimed)
/// with Selection state (Unselected / Selected) using dedicated pixel-art quest bar sprites
/// so status medallions (Checkmark, Exclamation, Tracking Star) NEVER disappear when selected,
/// and selected rows highlight clearly with a gold border + gold title text (#FFD966).
/// </summary>
public class QuestItem : MonoBehaviour
{
    [Header("UI Elements")]
    [SerializeField] private TMP_Text questNameText;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private UnityEngine.UI.Image backgroundImage;

    [Header("Background Sprites — Unselected (4 trạng thái)")]
    [SerializeField] private Sprite spriteNormal;             // Chưa hoàn thành
    [SerializeField] private Sprite spriteTracked;            // Đang theo dõi (Teal + Star medallion)
    [SerializeField] private Sprite spriteCompletedUnclaimed; // Hoàn thành, chưa nhận (Crimson + '!')
    [SerializeField] private Sprite spriteClaimed;            // Đã nhận thưởng (Green + Checkmark)

    [Header("Background Sprites — Selected (giữ nguyên icon trạng thái + viền vàng)")]
    [SerializeField] private Sprite spriteSelected;                   // Đang chọn (chưa xong)
    [SerializeField] private Sprite spriteTrackedSelected;            // Đang chọn + Tracking (Gold + Star)
    [SerializeField] private Sprite spriteCompletedUnclaimedSelected; // Đang chọn + Sẵn sàng nhận (Gold + '!')
    [SerializeField] private Sprite spriteClaimedSelected;            // Đang chọn + Đã nhận (Gold + Checkmark)

    // ── Text Highlight Palette ────────────────────────────────────────────────

    private static readonly Color32 SelectedTitleColor    = new Color32(0xFF, 0xD9, 0x66, 0xFF); // #FFD966 bright gold
    private static readonly Color32 SelectedProgressColor = new Color32(0xFF, 0xE8, 0x9E, 0xFF);

    private static readonly Color32 NormalTitleColor      = new Color32(0xF5, 0xEF, 0xE2, 0xFF);
    private static readonly Color32 NormalProgressColor   = new Color32(0xDD, 0xD3, 0xC2, 0xFF);

    private static readonly Color32 TrackedTitleColor     = new Color32(0xC2, 0xFF, 0xF2, 0xFF);
    private static readonly Color32 TrackedProgressColor  = new Color32(0x7C, 0xEA, 0xD4, 0xFF);

    private static readonly Color32 ReadyTitleColor       = new Color32(0xFF, 0xE6, 0xA3, 0xFF);
    private static readonly Color32 ReadyProgressColor    = new Color32(0xFF, 0xD1, 0x66, 0xFF);

    private static readonly Color32 ClaimedTitleColor     = new Color32(0xDC, 0xE8, 0xD0, 0xFF);
    private static readonly Color32 ClaimedProgressColor  = new Color32(0xB9, 0xD4, 0xA7, 0xFF);

    // Cached Resource fallbacks so sprites always resolve even if an older scene instance wasn't rewired
    private static Sprite _resReady;
    private static Sprite _resReadySelected;
    private static Sprite _resClaimedSelected;
    private static Sprite _resTracked;
    private static Sprite _resTrackedSelected;

    // ── Runtime ───────────────────────────────────────────────────────────────

    private QuestManager.QuestDisplayData _data;
    private QuestManager                  _manager;
    private bool                          _isSelected;
    private bool                          _isTracked;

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
            int target  = Mathf.Max(questData.rule.targetCount, 1);
            int current = Mathf.Min(questData.progress?.currentCount ?? 0, target);
            progressText.text = $"{current} / {target}";
        }

        _isSelected = false;
        bool completed = questData?.progress != null && questData.progress.isCompleted;
        _isTracked = !completed && QuestTrackPresenter.IsTracking(questData?.rule?.id);

        RefreshVisuals();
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
        RefreshVisuals();
    }

    public void SetTracked(bool isTracked)
    {
        bool completed = _data?.progress != null && _data.progress.isCompleted;
        _isTracked = !completed && isTracked;
        RefreshVisuals();
    }

    // ── Visual State Resolution (Status x Selection) ──────────────────────────

    private void RefreshVisuals()
    {
        bool isCompleted = _data?.progress != null && _data.progress.isCompleted;
        bool isClaimed   = isCompleted && _data.progress.isReceived;
        bool isReady     = isCompleted && !isClaimed;
        bool isTracked   = !isCompleted && _isTracked;

        if (backgroundImage != null)
        {
            Sprite targetSprite;

            if (isClaimed)
            {
                targetSprite = _isSelected
                    ? ResolveSprite(spriteClaimedSelected, ref _resClaimedSelected, "UI/Quest/QuestBar_Claimed_Selected", spriteClaimed)
                    : spriteClaimed;
            }
            else if (isReady)
            {
                targetSprite = _isSelected
                    ? ResolveSprite(spriteCompletedUnclaimedSelected, ref _resReadySelected, "UI/Quest/QuestBar_Ready_Selected", spriteSelected)
                    : ResolveSprite(spriteCompletedUnclaimed, ref _resReady, "UI/Quest/QuestBar_Ready", spriteNormal);
            }
            else if (isTracked)
            {
                targetSprite = _isSelected
                    ? ResolveSprite(spriteTrackedSelected, ref _resTrackedSelected, "UI/Quest/QuestBar_Tracked_Selected", spriteSelected)
                    : ResolveSprite(spriteTracked, ref _resTracked, "UI/Quest/QuestBar_Tracked", spriteNormal);
            }
            else
            {
                targetSprite = _isSelected ? spriteSelected : spriteNormal;
            }

            if (targetSprite != null)
                backgroundImage.sprite = targetSprite;
        }

        // Highlight text clearly in Gold when selected; otherwise use subtle status-coded ivory/teal/sage tones
        if (questNameText != null)
        {
            if (_isSelected)
                questNameText.color = SelectedTitleColor;
            else if (isClaimed)
                questNameText.color = ClaimedTitleColor;
            else if (isReady)
                questNameText.color = ReadyTitleColor;
            else if (isTracked)
                questNameText.color = TrackedTitleColor;
            else
                questNameText.color = NormalTitleColor;
        }

        if (progressText != null)
        {
            if (_isSelected)
                progressText.color = SelectedProgressColor;
            else if (isClaimed)
                progressText.color = ClaimedProgressColor;
            else if (isReady)
                progressText.color = ReadyProgressColor;
            else if (isTracked)
                progressText.color = TrackedProgressColor;
            else
                progressText.color = NormalProgressColor;
        }
    }

    private static Sprite ResolveSprite(Sprite serialized, ref Sprite cache, string resourcePath, Sprite fallback)
    {
        if (serialized != null)
            return serialized;
        if (cache == null)
            cache = Resources.Load<Sprite>(resourcePath);
        return cache != null ? cache : fallback;
    }
}
