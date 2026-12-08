using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class MatchResultManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] private float retryInterval = 2f;
    [SerializeField] private int maxRetries = 10;

    [Header("UI")]
    public TMP_Text resultText;
    [SerializeField] private RectTransform resultContentPanel;
    [SerializeField] private Image winLoseImage;
    [SerializeField] private Sprite victoryBackground;
    [SerializeField] private Sprite defeatBackground;
    [SerializeField] private Sprite drawBackground;
    [SerializeField] private float slideDistance = 700f;
    [SerializeField] private float slideDuration = 0.45f;

    [Header("Ranked Score & Inspire UI")]
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text inspireText;
    [TextArea(2, 4)]
    [SerializeField] private string victoryInspireMessage =
        "Glory belongs to those who persevere. Keep your blade sharp and let your legend grow!";
    [TextArea(2, 4)]
    [SerializeField] private string defeatInspireMessage =
        "A fallen warrior is not a defeated one. Rise again, for your next battle awaits!";
    [TextArea(2, 4)]
    [SerializeField] private string drawInspireMessage =
        "An evenly matched clash of wills! Sharpen your tactics and claim victory in the next battle!";

    [Header("Music (phát 1 lần, không loop)")]
    [SerializeField] private AudioClip victoryMusic;
    [SerializeField] private AudioClip defeatMusic;
    [SerializeField] private AudioClip drawMusic;

    AudioSource musicSource;
    bool musicPlayed;

    // Readable by UI scripts after OnResultLoaded fires
    public bool ResultLoaded { get; private set; }
    public bool IsWinner { get; private set; }
    public bool IsDraw { get; private set; }
    public string WinnerId { get; private set; } = string.Empty;
    public int DurationSeconds { get; private set; }
    public int TotalInstants { get; private set; }
    public bool IsForfeit { get; private set; }
    public string ForfeitPlayerId { get; private set; } = string.Empty;
    public int RankedScoreDelta { get; private set; }
    public int ExpGained { get; private set; }

    void Awake()
    {
        ResolveTextsIfNeeded();
        if (scoreText != null)
            scoreText.gameObject.SetActive(false);
        if (inspireText != null)
        {
            inspireText.gameObject.SetActive(true);
            inspireText.text = string.Empty;
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (Application.isPlaying || !gameObject.scene.IsValid())
            return;
        ResolveTextsIfNeeded();
    }
#endif

    void ResolveTextsIfNeeded()
    {
        if (resultContentPanel == null)
            return;

        if (scoreText == null)
        {
            Transform found = resultContentPanel.Find("scoreText") ?? resultContentPanel.Find("ScoreText");
            if (found != null)
                scoreText = found.GetComponent<TMP_Text>();
        }

        if (inspireText == null)
        {
            Transform found = resultContentPanel.Find("InspireText") ?? resultContentPanel.Find("inspireText");
            if (found != null)
                inspireText = found.GetComponent<TMP_Text>();
        }
    }

    void Start()
    {
        StartCoroutine(PlayEntrance());
        StartCoroutine(FetchResultLoop());
    }

    IEnumerator PlayEntrance()
    {
        Vector2 panelRest = resultContentPanel != null ? resultContentPanel.anchoredPosition : Vector2.zero;
        Vector2 imageRest = winLoseImage != null ? winLoseImage.rectTransform.anchoredPosition : Vector2.zero;
        float elapsed = 0f;

        while (elapsed < slideDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float remain = 1f - Mathf.SmoothStep(0f, 1f, elapsed / slideDuration);
            if (resultContentPanel != null)
                resultContentPanel.anchoredPosition = panelRest + new Vector2(0f, -slideDistance * remain);
            if (winLoseImage != null)
            {
                float panelShift = resultContentPanel != null ? -slideDistance * remain : 0f;
                float imageShift = slideDistance * remain;
                winLoseImage.rectTransform.anchoredPosition = imageRest + new Vector2(0f, imageShift - panelShift);
            }
            yield return null;
        }

        if (resultContentPanel != null)
            resultContentPanel.anchoredPosition = panelRest;
        if (winLoseImage != null)
            winLoseImage.rectTransform.anchoredPosition = imageRest;
    }

    IEnumerator FetchResultLoop()
    {
        string matchId = PlayerSession.MatchId;

        if (string.IsNullOrEmpty(matchId))
        {
            Debug.LogWarning("[MatchResult] No matchId in session.");
            yield break;
        }

        for (int attempt = 0; attempt < maxRetries; attempt++)
        {
            yield return StartCoroutine(TryFetchResult(matchId));
            if (ResultLoaded) yield break;
            yield return new WaitForSeconds(retryInterval);
        }

        Debug.LogError("[MatchResult] Failed to fetch result after max retries.");
        if (resultText != null) resultText.text = Loc.Get(LocTables.MatchResult, LocKeys.MatchResult.LoadFailed);
    }

    IEnumerator TryFetchResult(string matchId)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/match/history/{matchId}");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.Log($"[MatchResult] Not ready yet ({request.responseCode}) — retrying...");
            yield break;
        }

        var data = JsonUtility.FromJson<MatchHistoryResponse>(request.downloadHandler.text);
        if (data == null || data.status != "completed" || data.result == null)
        {
            Debug.Log("[MatchResult] Result not yet available — retrying...");
            yield break;
        }

        WinnerId = data.result.winnerId;
        IsWinner = (data.result.winnerId == PlayerSession.PlayerId);
        DurationSeconds = data.result.durationSeconds;
        TotalInstants = data.result.totalInstants;
        IsForfeit = data.result.isForfeit;
        ForfeitPlayerId = data.result.forfeitPlayerId;
        ResultLoaded = true;

        Debug.Log($"[MatchResult] Loaded — " +
                  $"winnerId={WinnerId} | " +
                  $"myPlayerId={PlayerSession.PlayerId} | " +
                  $"isWinner={IsWinner} | " +
                  $"isForfeit={IsForfeit} | " +
                  $"forfeitPlayerId={ForfeitPlayerId} | " +
                  $"instants={TotalInstants}");

        if (string.IsNullOrEmpty(PlayerSession.PlayerId))
            Debug.LogError("[MatchResult] PlayerSession.PlayerId is EMPTY — IsWinner will be incorrect!");

        bool isDraw = string.IsNullOrEmpty(data.result.winnerId);
        IsDraw = isDraw;
        bool iForfeited = IsForfeit && (
            (!string.IsNullOrEmpty(ForfeitPlayerId) && ForfeitPlayerId == PlayerSession.PlayerId)
            || (string.IsNullOrEmpty(ForfeitPlayerId) && !IsWinner));
        bool showVictory = !isDraw && (IsForfeit ? !iForfeited : IsWinner);

        ApplyWinLoseImage(showVictory, isDraw);
        ApplyInspireText(showVictory, isDraw);
        PlayResultMusic(showVictory, isDraw);

        if (resultText != null)
        {
            if (isDraw)
            {
                resultText.text = Loc.Format(LocTables.MatchResult, LocKeys.MatchResult.DrawFormat, TotalInstants);
            }
            else if (IsForfeit)
            {
                resultText.text = iForfeited
                    ? $"Defeat\nYou forfeited ({TotalInstants} instants)"
                    : $"Victory\nOpponent forfeited ({TotalInstants} instants)";
            }
            else
            {
                resultText.text = Loc.Format(LocTables.MatchResult, LocKeys.MatchResult.InstantsFormat, TotalInstants);
            }
        }

        yield return StartCoroutine(ResolveAndShowRankedScore(data, showVictory, isDraw));

        OnResultLoaded();
    }

    void ApplyInspireText(bool showVictory, bool isDraw)
    {
        if (inspireText == null)
            return;

        inspireText.gameObject.SetActive(true);
        if (isDraw)
            inspireText.text = !string.IsNullOrWhiteSpace(drawInspireMessage) ? drawInspireMessage : defeatInspireMessage;
        else
            inspireText.text = showVictory ? victoryInspireMessage : defeatInspireMessage;
    }

    IEnumerator ResolveAndShowRankedScore(MatchHistoryResponse data, bool showVictory, bool isDraw)
    {
        string mode = !string.IsNullOrEmpty(data.mode) ? data.mode : PlayerSession.MatchMode;

        // Fallback nếu kết nối lại giữa trận với backend cũ chưa trả mode trong /history/{matchId}
        if (string.IsNullOrEmpty(mode))
        {
            using var historyListReq = UnityWebRequest.Get($"{config.backendUrl}/api/match/history");
            config.SetHeaders(historyListReq, PlayerSession.Token);
            yield return historyListReq.SendWebRequest();

            if (historyListReq.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<MatchSessionListWrapper>(
                    "{\"items\":" + historyListReq.downloadHandler.text + "}");
                if (wrapper?.items != null)
                {
                    for (int i = 0; i < wrapper.items.Length; i++)
                    {
                        if (wrapper.items[i].matchId == data.matchId)
                        {
                            mode = wrapper.items[i].mode;
                            break;
                        }
                    }
                }
            }
        }

        bool isRanked = string.Equals(mode, "ranked", StringComparison.OrdinalIgnoreCase);
        bool isRandom = string.Equals(mode, "pvp", StringComparison.OrdinalIgnoreCase);

        if (isRandom)
        {
            int expGain = 0;
            if (data.result != null && data.result.hasExpReward)
            {
                expGain = PlayerSession.PlayerId == data.player1Id
                    ? data.result.player1ExpGained
                    : data.result.player2ExpGained;
            }
            else if (!isDraw)
            {
                bool selfForfeited = IsForfeit && !string.IsNullOrEmpty(ForfeitPlayerId) && ForfeitPlayerId == PlayerSession.PlayerId;
                expGain = selfForfeited ? (TotalInstants < 3 ? 0 : 5) : (showVictory ? 40 : 15);
            }
            else
            {
                expGain = 25;
            }

            bool atMaxLevel = false;
            using (var profileReq = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile"))
            {
                config.SetHeaders(profileReq, PlayerSession.Token);
                yield return profileReq.SendWebRequest();

                if (profileReq.result == UnityWebRequest.Result.Success)
                {
                    var profile = JsonUtility.FromJson<PlayerProfileResponse>(profileReq.downloadHandler.text);
                    if (profile != null)
                    {
                        atMaxLevel = profile.isMaxLevel || (profile.maxLevel > 0 && profile.level >= profile.maxLevel);
                        if (atMaxLevel && (data.result == null || !data.result.hasExpReward))
                            expGain = 0;
                    }
                }
            }

            ExpGained = Mathf.Max(0, expGain);

            if (scoreText != null)
            {
                scoreText.gameObject.SetActive(true);
                scoreText.text = (atMaxLevel && ExpGained == 0)
                    ? "EXP : MAX"
                    : $"EXP : +{ExpGained}";
            }
            yield break;
        }

        ExpGained = 0;

        if (!isRanked)
        {
            if (scoreText != null)
                scoreText.gameObject.SetActive(false);
            yield break;
        }

        int delta = 0;
        bool resolved = false;

        // 1. Ưu tiên lấy trực tiếp rating delta từ Backend (MatchHistoryDto)
        if (data.result != null && data.result.hasRatingDelta)
        {
            delta = PlayerSession.PlayerId == data.player1Id
                ? data.result.player1RatingDelta
                : data.result.player2RatingDelta;
            resolved = true;
        }

        // 2. Đồng bộ lại rating hiện tại từ PlayerProfile (và tính delta nếu server chưa trả hasRatingDelta)
        using (var profileReq = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile"))
        {
            config.SetHeaders(profileReq, PlayerSession.Token);
            yield return profileReq.SendWebRequest();

            if (profileReq.result == UnityWebRequest.Result.Success)
            {
                var profile = JsonUtility.FromJson<PlayerProfileResponse>(profileReq.downloadHandler.text);
                if (profile != null)
                {
                    if (!resolved)
                    {
                        if (isDraw)
                        {
                            delta = 0;
                            resolved = true;
                        }
                        else if (PlayerSession.HasPreMatchRating)
                        {
                            delta = profile.rating - PlayerSession.PreMatchRating;
                            resolved = true;
                        }
                    }

                    PlayerSession.PreMatchRating = profile.rating;
                    PlayerSession.HasPreMatchRating = true;
                }
            }
        }

        // 3. Fallback cuối nếu reconnect trực tiếp vào trận mà chưa kịp lưu PreMatchRating
        if (!resolved && !isDraw)
        {
            delta = showVictory ? 16 : -13;
        }

        RankedScoreDelta = delta;

        if (scoreText != null)
        {
            scoreText.gameObject.SetActive(true);
            if (delta > 0)
                scoreText.text = $"Score : +{delta} points";
            else if (delta < 0)
                scoreText.text = $"Score : {delta} points";
            else
                scoreText.text = isDraw ? "Score : 0 points" : (showVictory ? "Score : +0 points" : "Score : -0 points");
        }
    }

    void PlayResultMusic(bool victory, bool isDraw)
    {
        if (musicPlayed)
            return;

        AudioClip clip = isDraw
            ? (drawMusic != null ? drawMusic : defeatMusic)
            : (victory ? victoryMusic : defeatMusic);
        if (clip == null)
            return;
        musicPlayed = true;

        // Fade out any active battle BGM so victory/defeat fanfare never overlaps with it
        if (AudioManager.Instance != null)
            AudioManager.Instance.StopBGM(0.25f);

        if (musicSource == null)
        {
            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.playOnAwake = false;
            musicSource.spatialBlend = 0f;
            AudioManager.RouteToMusic(musicSource);
        }
        musicSource.loop = false;
        musicSource.clip = clip;
        musicSource.Play();
    }

    void ApplyWinLoseImage(bool isWinner, bool isDraw)
    {
        if (winLoseImage == null) return;

        Sprite sprite = isDraw
            ? (drawBackground != null ? drawBackground : defeatBackground)
            : (isWinner ? victoryBackground : defeatBackground);
        if (sprite == null) return;

        winLoseImage.sprite = sprite;
        winLoseImage.color = Color.white;
        winLoseImage.preserveAspect = false;
        winLoseImage.type = Image.Type.Simple;
    }

    protected virtual void OnResultLoaded() { }

    public void OnReturnMainMenuClick()
    {
        SceneManager.LoadScene(sceneConfig.mainMenuScene);
    }

    // -------------------------------------------------------
    // Response types
    // -------------------------------------------------------

    [System.Serializable]
    private class MatchHistoryResponse
    {
        public string matchId;
        public string player1Id;
        public string player2Id;
        public string mode;
        public string status;
        public MatchResultResponse result;
        public string completedAt;
    }

    [System.Serializable]
    private class MatchResultResponse
    {
        public string winnerId;
        public int durationSeconds;
        public int totalInstants;
        public bool isForfeit;
        public string forfeitPlayerId;
        public int player1RatingDelta;
        public int player2RatingDelta;
        public bool hasRatingDelta;
        public int player1ExpGained;
        public int player2ExpGained;
        public bool hasExpReward;
    }

    [System.Serializable]
    private class MatchSessionItem
    {
        public string matchId;
        public string mode;
    }

    [System.Serializable]
    private class MatchSessionListWrapper
    {
        public MatchSessionItem[] items;
    }
}
