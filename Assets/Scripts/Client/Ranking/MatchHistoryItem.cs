using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Hiển thị 1 dòng lịch sử trận đấu trong MatchHistoryPopup.
/// Đổi cả ảnh nền chính của dòng (panelImage) lẫn icon thắng/thua (indicatorImage),
/// kèm tên đối thủ (opponentNameText) và điểm biến động (scoreText).
/// </summary>
public class MatchHistoryItem : MonoBehaviour
{
    public struct EntryViewData
    {
        public string opponentName;
        public bool isWinner;
        public bool isDraw;
        public int scoreDelta;
        public bool hasScoreDelta;
    }

    [Header("UI Elements")]
    [SerializeField] private Image panelImage;
    [SerializeField] private Image indicatorImage;
    [SerializeField] private TMP_Text opponentNameText;
    [SerializeField] private TMP_Text scoreText;

    [Header("Panel Background Sprites (Win / Lose / Draw)")]
    [SerializeField] private Sprite winPanelSprite;
    [SerializeField] private Color winPanelColor = Color.white;
    [SerializeField] private Sprite losePanelSprite;
    [SerializeField] private Color losePanelColor = new Color32(0xC0, 0xC0, 0xC0, 0xFF);
    [SerializeField] private Sprite drawPanelSprite;
    [SerializeField] private Color drawPanelColor = new Color32(0xD6, 0xD8, 0xE4, 0xFF);

    [Header("Indicator Sprites (Win / Lose / Draw)")]
    [SerializeField] private Sprite winIndicatorSprite;
    [SerializeField] private Sprite loseIndicatorSprite;
    [SerializeField] private Sprite drawIndicatorSprite;

    void Awake()
    {
        ResolveIfNeeded();
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (Application.isPlaying)
            return;
        ResolveIfNeeded();
    }
#endif

    void ResolveIfNeeded()
    {
        if (panelImage == null)
            panelImage = GetComponent<Image>();

        if (indicatorImage == null)
        {
            Transform ind = transform.Find("ImageIndicator");
            if (ind != null)
                indicatorImage = ind.GetComponent<Image>();
        }

        if (opponentNameText == null)
        {
            Transform opp = transform.Find("OpponentName") ?? transform.Find("opponentName");
            if (opp != null)
                opponentNameText = opp.GetComponent<TMP_Text>();
        }

        if (scoreText == null)
        {
            Transform sc = transform.Find("ScoreText") ?? transform.Find("score") ?? transform.Find("Score");
            if (sc != null)
                scoreText = sc.GetComponent<TMP_Text>();
        }
    }

    public void Setup(EntryViewData data)
    {
        ResolveIfNeeded();

        bool isDraw = data.isDraw;
        bool isWin  = data.isWinner && !isDraw;

        if (panelImage != null)
        {
            Sprite bg = isDraw
                ? (drawPanelSprite != null ? drawPanelSprite : losePanelSprite)
                : (isWin ? winPanelSprite : losePanelSprite);
            if (bg != null)
                panelImage.sprite = bg;

            panelImage.color = isDraw
                ? drawPanelColor
                : (isWin ? winPanelColor : losePanelColor);
        }

        if (indicatorImage != null)
        {
            Sprite icon = isDraw
                ? (drawIndicatorSprite != null ? drawIndicatorSprite : loseIndicatorSprite)
                : (isWin ? winIndicatorSprite : loseIndicatorSprite);
            if (icon != null)
                indicatorImage.sprite = icon;
        }

        if (opponentNameText != null)
        {
            opponentNameText.text = string.IsNullOrWhiteSpace(data.opponentName)
                ? "Unknown"
                : data.opponentName;
        }

        if (scoreText != null)
        {
            if (!data.hasScoreDelta)
            {
                scoreText.text = "0";
            }
            else if (data.scoreDelta > 0)
            {
                scoreText.text = $"+{data.scoreDelta}";
            }
            else if (data.scoreDelta < 0)
            {
                scoreText.text = data.scoreDelta.ToString();
            }
            else
            {
                scoreText.text = data.isDraw ? "0" : (isWin ? "+0" : "-0");
            }
        }
    }
}
