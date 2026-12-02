using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Quản lý MatchHistoryPopup trong scene 11_Ranking.
/// Hiển thị danh sách lịch sử đấu của người chơi đang được chọn trên bảng xếp hạng.
/// </summary>
public class MatchHistoryPopupController : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;

    [Header("Popup UI")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private Button closeButton;
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private Transform contentContainer;
    [SerializeField] private GameObject historyItemPrefab;
    [SerializeField] private TMP_Text statusLabel;

    Coroutine fetchRoutine;
    bool bound;

    void Awake()
    {
        BindIfNeeded();
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (Application.isPlaying || !gameObject.scene.IsValid())
            return;
        ResolveReferences();
    }
#endif

    void BindIfNeeded()
    {
        if (bound)
            return;
        bound = true;

        ResolveReferences();
        if (closeButton != null)
            closeButton.onClick.AddListener(Close);
    }

    void OnDestroy()
    {
        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);
    }

    void ResolveReferences()
    {
        if (popupRoot == null)
            popupRoot = gameObject;

        if (titleText == null)
        {
            Transform t = popupRoot.transform.Find("Title");
            if (t != null)
                titleText = t.GetComponent<TMP_Text>();
        }

        if (closeButton == null)
        {
            Transform c = popupRoot.transform.Find("closeButton") ?? popupRoot.transform.Find("CloseButton");
            if (c != null)
                closeButton = c.GetComponent<Button>();
        }

        if (scrollRect == null)
            scrollRect = popupRoot.GetComponentInChildren<ScrollRect>(true);

        if (contentContainer == null && scrollRect != null)
            contentContainer = scrollRect.content;
    }

    public void Open(string playerId, string username, BackendConfig fallbackConfig, Func<string, string> resolveUsername = null)
    {
        if (config == null)
            config = fallbackConfig;

        if (popupRoot == null)
            popupRoot = gameObject;

        popupRoot.SetActive(true);
        BindIfNeeded();

        if (titleText != null)
        {
            titleText.text = string.IsNullOrWhiteSpace(username)
                ? "History"
                : $"{username} - History";
        }

        if (fetchRoutine != null)
            StopCoroutine(fetchRoutine);
        fetchRoutine = StartCoroutine(LoadHistoryRoutine(playerId, resolveUsername));
    }

    public void Close()
    {
        if (fetchRoutine != null)
        {
            StopCoroutine(fetchRoutine);
            fetchRoutine = null;
        }

        if (popupRoot != null)
            popupRoot.SetActive(false);
        else
            gameObject.SetActive(false);
    }

    IEnumerator LoadHistoryRoutine(string playerId, Func<string, string> resolveUsername)
    {
        ClearItems();

        if (string.IsNullOrWhiteSpace(playerId) || config == null)
        {
            ShowStatus("No match history.");
            yield break;
        }

        ShowStatus("Loading...");

        string url = $"{config.backendUrl}/api/match/history/player/{UnityWebRequest.EscapeURL(playerId)}?limit=50";
        using var req = UnityWebRequest.Get(url);
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            var wrapper = JsonUtility.FromJson<PlayerMatchHistoryListWrapper>(
                "{\"items\":" + req.downloadHandler.text + "}");
            RenderEntries(wrapper?.items);
            yield break;
        }

        // Fallback tương thích server cũ chưa redeploy endpoint /history/player/{playerId}
        if (req.responseCode == 404 && playerId == PlayerSession.PlayerId)
        {
            yield return StartCoroutine(LoadOwnHistoryLegacyFallback(playerId, resolveUsername));
            yield break;
        }

        Debug.LogWarning($"[MatchHistoryPopup] Failed to load history for {playerId}: {req.responseCode} {req.error}");
        ShowStatus("No match history available.");
    }

    IEnumerator LoadOwnHistoryLegacyFallback(string playerId, Func<string, string> resolveUsername)
    {
        using var listReq = UnityWebRequest.Get($"{config.backendUrl}/api/match/history");
        config.SetHeaders(listReq, PlayerSession.Token);
        yield return listReq.SendWebRequest();

        if (listReq.result != UnityWebRequest.Result.Success)
        {
            ShowStatus("No match history available.");
            yield break;
        }

        var sessions = JsonUtility.FromJson<LegacySessionListWrapper>(
            "{\"items\":" + listReq.downloadHandler.text + "}");
        if (sessions?.items == null || sessions.items.Length == 0)
        {
            ShowStatus("No match history yet.");
            yield break;
        }

        var entries = new List<PlayerMatchHistoryDto>();
        int start = Mathf.Max(0, sessions.items.Length - 50);
        for (int i = sessions.items.Length - 1; i >= start; i--)
        {
            var s = sessions.items[i];
            if (s == null || s.status != "completed" || !string.Equals(s.mode, "ranked", StringComparison.OrdinalIgnoreCase))
                continue;

            using var detailReq = UnityWebRequest.Get($"{config.backendUrl}/api/match/history/{s.matchId}");
            config.SetHeaders(detailReq, PlayerSession.Token);
            yield return detailReq.SendWebRequest();

            if (detailReq.result != UnityWebRequest.Result.Success)
                continue;

            var detail = JsonUtility.FromJson<LegacyMatchDetailDto>(detailReq.downloadHandler.text);
            if (detail?.result == null)
                continue;

            bool isP1 = detail.player1Id == playerId;
            string oppId = isP1 ? detail.player2Id : detail.player1Id;
            string oppName = resolveUsername != null ? resolveUsername(oppId) : null;
            if (string.IsNullOrWhiteSpace(oppName))
                oppName = oppId;

            bool isDraw = string.IsNullOrEmpty(detail.result.winnerId);
            bool isForfeit = detail.result.isForfeit;
            string forfeitId = detail.result.forfeitPlayerId;
            bool playerForfeited = isForfeit && !string.IsNullOrEmpty(forfeitId) && forfeitId == playerId;
            bool isWinner = !isDraw && (isForfeit && !string.IsNullOrEmpty(forfeitId)
                ? !playerForfeited
                : detail.result.winnerId == playerId);

            bool isRanked = string.Equals(s.mode, "ranked", StringComparison.OrdinalIgnoreCase);
            int delta = 0;
            if (detail.result.hasRatingDelta)
                delta = isP1 ? detail.result.player1RatingDelta : detail.result.player2RatingDelta;
            else if (isRanked && !isDraw)
                delta = isWinner ? 16 : -13;

            entries.Add(new PlayerMatchHistoryDto
            {
                matchId = s.matchId,
                mode = s.mode,
                opponentId = oppId,
                opponentName = oppName,
                isWinner = isWinner,
                isDraw = isDraw,
                isForfeit = isForfeit,
                scoreDelta = delta,
                hasScoreDelta = detail.result.hasRatingDelta || isRanked
            });
        }

        RenderEntries(entries.ToArray());
    }

    void RenderEntries(PlayerMatchHistoryDto[] items)
    {
        ClearItems();

        var rankedItems = new List<PlayerMatchHistoryDto>();
        if (items != null)
        {
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] != null && string.Equals(items[i].mode, "ranked", StringComparison.OrdinalIgnoreCase))
                    rankedItems.Add(items[i]);
            }
        }

        if (rankedItems.Count == 0)
        {
            ShowStatus("No ranked match history yet.");
            return;
        }

        HideStatus();

        if (historyItemPrefab == null || contentContainer == null)
        {
            Debug.LogWarning("[MatchHistoryPopup] Missing historyItemPrefab or contentContainer.");
            return;
        }

        for (int i = 0; i < rankedItems.Count; i++)
        {
            var dto = rankedItems[i];
            GameObject rowObj = Instantiate(historyItemPrefab, contentContainer);
            MatchHistoryItem row = rowObj.GetComponent<MatchHistoryItem>();
            if (row != null)
            {
                row.Setup(new MatchHistoryItem.EntryViewData
                {
                    opponentName = dto.opponentName,
                    isWinner = dto.isWinner,
                    isDraw = dto.isDraw,
                    scoreDelta = dto.scoreDelta,
                    hasScoreDelta = dto.hasScoreDelta
                });
            }
        }

        if (scrollRect != null)
            scrollRect.verticalNormalizedPosition = 1f;
    }

    void ClearItems()
    {
        if (contentContainer == null)
            return;

        for (int i = contentContainer.childCount - 1; i >= 0; i--)
            Destroy(contentContainer.GetChild(i).gameObject);
    }

    void EnsureStatusLabel()
    {
        if (statusLabel != null || popupRoot == null)
            return;

        Transform parent = scrollRect != null ? scrollRect.transform : popupRoot.transform;
        var go = new GameObject("EmptyStatusText", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(20f, 20f);
        rect.offsetMax = new Vector2(-20f, -20f);

        statusLabel = go.AddComponent<TextMeshProUGUI>();
        if (titleText != null && titleText.font != null)
            statusLabel.font = titleText.font;
        statusLabel.fontSize = 28f;
        statusLabel.alignment = TextAlignmentOptions.Center;
        statusLabel.color = new Color(0.25f, 0.16f, 0.1f, 0.9f);
        statusLabel.raycastTarget = false;
    }

    void ShowStatus(string message)
    {
        EnsureStatusLabel();
        if (statusLabel == null)
            return;
        statusLabel.gameObject.SetActive(true);
        statusLabel.text = message;
    }

    void HideStatus()
    {
        if (statusLabel != null)
            statusLabel.gameObject.SetActive(false);
    }

    [Serializable]
    private class PlayerMatchHistoryDto
    {
        public string matchId;
        public string mode;
        public string opponentId;
        public string opponentName;
        public bool isWinner;
        public bool isDraw;
        public bool isForfeit;
        public int scoreDelta;
        public bool hasScoreDelta;
        public string completedAt;
    }

    [Serializable]
    private class PlayerMatchHistoryListWrapper
    {
        public PlayerMatchHistoryDto[] items;
    }

    [Serializable]
    private class LegacySessionItem
    {
        public string matchId;
        public string status;
        public string mode;
    }

    [Serializable]
    private class LegacySessionListWrapper
    {
        public LegacySessionItem[] items;
    }

    [Serializable]
    private class LegacyResultDto
    {
        public string winnerId;
        public bool isForfeit;
        public string forfeitPlayerId;
        public int player1RatingDelta;
        public int player2RatingDelta;
        public bool hasRatingDelta;
    }

    [Serializable]
    private class LegacyMatchDetailDto
    {
        public string matchId;
        public string player1Id;
        public string player2Id;
        public LegacyResultDto result;
    }
}
