using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Scene manager for 11_Ranking.
/// Fetches all player profiles to build leaderboard, sorted by gems (temporary score).
/// When backend implements rating system, replace gems with rating field.
///
/// Rank tiers based on Pactkeeper lore (7 bậc):
///   0: Beginner — score 0-999
///   1: Master — score 1000-1999
///   2: Captain — score 2000-2999
///   3: Pactkeeper — score 3000-3999
///   4: Warlord — score 4000-4999
///   5: Grand Commander — score 5000-5999
///   6: Union — score 6000+
///
/// API calls:
///   GET /api/PlayerProfile — current player data
///   GET /api/players/all — all players (for leaderboard) — BACKEND TODO
/// </summary>
public class RankingManager : MonoBehaviour
{
    // ── Data classes ──────────────────────────────────────────────────────────

    public class LeaderboardEntryData
    {
        public int    position;         // 1, 2, 3, ...
        public string playerId;
        public string username;
        public int    level;
        public int    score;            // Rating/MMR
        public int    rankWins;
        public int    rankLosses;
        public int    rankTier;         // 0-6 (maps to rank badges), -1 = Unranked
        public string rankName;         // "Beginner", "Master", etc.
        public Sprite rankBadgeSprite;  // Assigned from rankBadgeSprites array
        public bool   isCurrentPlayer;  // Highlight in UI
    }

    public class RankTierDisplayData
    {
        public int    tier;             // 0-6, -1 = Unranked
        public string rankName;         // English name
        public int    minScore;         // Score required to reach this tier
        public Sprite badgeSprite;
    }

    // ── Rank tier names (English for UI display) ─────────────────────────────

    public static readonly string[] RankNames = new string[]
    {
        "Beginner",                 // 0
        "Master",                   // 1
        "Captain",                  // 2
        "Pactkeeper",               // 3
        "Warlord",                  // 4
        "Grand Commander",          // 5
        "Union"                     // 6
    };

    // ── Rank tier score thresholds (100 LP per tier) ─────────────────────────

    public static readonly int[] RankMinScores = new int[]
    {
        0,      // 0 - Beginner
        100,    // 1 - Master
        200,    // 2 - Captain
        300,    // 3 - Pactkeeper
        400,    // 4 - Warlord
        500,    // 5 - Grand Commander
        600     // 6 - Union
    };

    // ── Inspector ─────────────────────────────────────────────────────────────

    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig   sceneConfig;

    [Header("Left Panel — Leaderboard List")]
    [SerializeField] private Transform  leaderboardContainer;   // VerticalLayoutGroup Content
    [SerializeField] private GameObject entryCardPrefab;
    [SerializeField] private ScrollRect leaderboardScrollRect;
    [SerializeField] private GameObject loadingIndicator;
    [SerializeField] private GameObject emptyState;             // "No leaderboard data"

    [Header("Right Panel — Player Detail")]
    [SerializeField] private GameObject     playerDetailPanel;
    [SerializeField] private Image          detailRankBadgeImage;   // Large rank badge display (clickable)
    [SerializeField] private TMP_Text       detailRankNameText;     // "Pactkeeper", "Beginner", etc.
    [SerializeField] private TMP_Text       detailScoreText;        // Score display in frame
    [SerializeField] private TMP_Text       detailPositionText;     // "#1 / #15 / #234"
    [SerializeField] private TMP_Text       detailWinrateText;
    [SerializeField] private TMP_Text       detailMatchCountText;

    [Header("Rank Badge Sprites (7 tiers + Unranked)")]
    [Tooltip("Index 0 = Beginner, 1 = Master, ..., 6 = Union")]
    [SerializeField] private Sprite[] rankBadgeSprites;
    
    [Tooltip("Sprite for Unranked players (no rating yet)")]
    [SerializeField] private Sprite unrankedBadgeSprite;

    [Header("Buttons")]
    [SerializeField] private Button backButton;
    [SerializeField] private Button viewHistoryButton;      // "Xem lại lịch sử đấu" (not implemented yet)

    [Header("Rank Tier Info Popup")]
    [SerializeField] private GameObject rankTierPopupPanel;
    [SerializeField] private Transform  rankTierCardContainer;  // HorizontalLayoutGroup Content
    [SerializeField] private GameObject rankTierCardPrefab;
    [SerializeField] private Button     rankTierPopupCloseButton;

    [Header("Match History Popup")]
    [SerializeField] private MatchHistoryPopupController matchHistoryPopup;

    [Header("Loading Screen")]
    [SerializeField] private LoadingScreen loadingScreen;

    // ── Runtime ───────────────────────────────────────────────────────────────

    private List<LeaderboardEntryData> leaderboardEntries = new();
    private PlayerProfileResponse currentPlayerProfile;
    private LeaderboardResponse leaderboardResponse;
    private LeaderboardEntryData selectedEntry;
    private RankingPolishUI _polishUI;
    private RectTransform _currentPlayerRowRect;

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    void Awake()
    {
        if (backButton              != null) backButton.onClick.AddListener(OnBackClick);
        if (viewHistoryButton       != null) viewHistoryButton.onClick.AddListener(OnViewHistoryClick);
        if (rankTierPopupCloseButton != null) rankTierPopupCloseButton.onClick.AddListener(CloseRankTierPopup);

        // Make detail rank badge clickable
        if (detailRankBadgeImage != null)
        {
            var button = detailRankBadgeImage.gameObject.AddComponent<Button>();
            button.onClick.AddListener(ShowRankTierPopup);
        }

        if (playerDetailPanel != null) playerDetailPanel.SetActive(false);
        if (rankTierPopupPanel != null) rankTierPopupPanel.SetActive(false);
        if (matchHistoryPopup == null)
            matchHistoryPopup = FindAnyObjectByType<MatchHistoryPopupController>(FindObjectsInactive.Include);
        if (matchHistoryPopup != null) matchHistoryPopup.Close();
        if (loadingIndicator  != null) loadingIndicator.SetActive(false);
        if (emptyState        != null) emptyState.SetActive(false);

        ResolveLoadingScreen();
        if (loadingScreen != null)
            loadingScreen.Hide();

        // Phase 4: Sticky My Rank footer (reusing native entryCardPrefab), Rank Progress Bar, Rank Tier popup polish
        _polishUI = gameObject.GetOrAddComponent<RankingPolishUI>();
        _polishUI.Initialize(
            leaderboardScrollRect,
            playerDetailPanel,
            detailScoreText,
            rankTierPopupPanel,
            rankTierCardContainer,
            entryCardPrefab,
            this);
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (Application.isPlaying || !gameObject.scene.IsValid())
            return;
        ResolveLoadingScreen();
    }
#endif

    void ResolveLoadingScreen()
    {
        if (loadingScreen != null)
            return;

        var loaders = FindObjectsByType<LoadingScreen>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < loaders.Length; i++)
        {
            if (loaders[i] != null && loaders[i].gameObject.scene == gameObject.scene)
            {
                loadingScreen = loaders[i];
                return;
            }
        }
    }

    void OnDestroy()
    {
        if (backButton              != null) backButton.onClick.RemoveListener(OnBackClick);
        if (viewHistoryButton       != null) viewHistoryButton.onClick.RemoveListener(OnViewHistoryClick);
        if (rankTierPopupCloseButton != null) rankTierPopupCloseButton.onClick.RemoveListener(CloseRankTierPopup);
    }

    void Start()
    {
        if (!PlayerSession.IsLoggedIn)
        {
            SceneManager.LoadScene(sceneConfig.mainMenuScene);
            return;
        }
        StartCoroutine(LoadDataCoroutine());
    }

    // ── Data loading ──────────────────────────────────────────────────────────

    private Transform GetLeaderboardLoadingHost()
    {
        if (leaderboardScrollRect != null)
            return leaderboardScrollRect.transform;
        return leaderboardContainer != null ? leaderboardContainer.parent : null;
    }

    private Transform GetRankDetailLoadingHost()
    {
        if (playerDetailPanel == null)
            return null;
        return playerDetailPanel.transform.parent != null && playerDetailPanel.transform.parent.GetComponent<Canvas>() == null
            ? playerDetailPanel.transform.parent
            : playerDetailPanel.transform;
    }

    private void SetRankingLoadingState(bool loading)
    {
        Transform listHost = GetLeaderboardLoadingHost();
        Transform detailHost = GetRankDetailLoadingHost();

        if (loading)
        {
            if (loadingIndicator != null) loadingIndicator.SetActive(false);
            ComponentLoadingView.Show(listHost, "Loading Leaderboard");
            if (playerDetailPanel != null && !playerDetailPanel.activeSelf)
                playerDetailPanel.SetActive(true);
            if (detailHost != null && detailHost.gameObject.activeInHierarchy)
                ComponentLoadingView.Show(detailHost, "Loading Rank");
        }
        else
        {
            ComponentLoadingView.Hide(listHost);
            ComponentLoadingView.Hide(detailHost);
        }
    }

    IEnumerator LoadDataCoroutine()
    {
        SetRankingLoadingState(true);

        // Fetch current player profile
        yield return FetchPlayerProfile();

        if (currentPlayerProfile == null)
        {
            Debug.LogError("[RankingManager] Failed to load player profile");
            SetRankingLoadingState(false);
            if (loadingIndicator != null) loadingIndicator.SetActive(false);
            if (emptyState       != null) emptyState.SetActive(true);
            if (loadingScreen    != null) loadingScreen.Hide();
            yield break;
        }

        // Fetch leaderboard from backend (snapshot on entering scene)
        yield return FetchLeaderboard();

        // Build leaderboard from response
        BuildLeaderboardFromResponse();

        if (loadingIndicator != null) loadingIndicator.SetActive(false);

        if (leaderboardEntries.Count == 0)
        {
            SetRankingLoadingState(false);
            if (emptyState    != null) emptyState.SetActive(true);
            if (loadingScreen != null) loadingScreen.Hide();
            yield break;
        }

        RenderLeaderboard();

        // Auto-select current player entry in right panel & bind Sticky "My Rank" footer
        var currentEntry = leaderboardEntries.Find(e => e.isCurrentPlayer);
        if (currentEntry == null && leaderboardResponse?.currentPlayer != null)
        {
            var cp = leaderboardResponse.currentPlayer;
            currentEntry = new LeaderboardEntryData
            {
                position        = cp.position,
                playerId        = cp.playerId,
                username        = cp.username,
                level           = cp.level,
                score           = cp.rating,
                rankWins        = cp.rankWins,
                rankLosses      = cp.rankLosses,
                rankTier        = cp.rankTier,
                rankName        = GetRankTierName(cp.rankTier),
                rankBadgeSprite = GetRankBadgeSprite(cp.rankTier),
                isCurrentPlayer = true
            };
        }

        if (currentEntry != null)
        {
            var pinnedEntry = currentEntry;
            _polishUI?.UpdateStickyMyRank(pinnedEntry, () => OnEntryCardClicked(pinnedEntry), _currentPlayerRowRect);
            ShowPlayerDetail(pinnedEntry);
        }
        else if (leaderboardEntries.Count > 0)
        {
            ShowPlayerDetail(leaderboardEntries[0]);
        }

        SetRankingLoadingState(false);
        if (loadingScreen != null)
            loadingScreen.Hide();
    }

    IEnumerator FetchPlayerProfile()
    {
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[RankingManager] Failed to load player profile: {req.error}");
            currentPlayerProfile = null;
            yield break;
        }

        currentPlayerProfile = JsonUtility.FromJson<PlayerProfileResponse>(req.downloadHandler.text);
    }

    IEnumerator FetchLeaderboard()
    {
        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/ranking/leaderboard?limit=100");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogWarning($"[RankingManager] Failed to load leaderboard: {req.error}");
            leaderboardResponse = null;
            yield break;
        }

        string json = req.downloadHandler.text;
        leaderboardResponse = JsonUtility.FromJson<LeaderboardResponse>(json);
    }

    // ── Build leaderboard from response ───────────────────────────────────────

    void BuildLeaderboardFromResponse()
    {
        leaderboardEntries.Clear();

        if (leaderboardResponse?.items == null || leaderboardResponse.items.Length == 0)
        {
            // Fallback: show current player as single entry
            if (currentPlayerProfile != null)
            {
                int tier = TierOf(currentPlayerProfile.rating);
                leaderboardEntries.Add(new LeaderboardEntryData
                {
                    position        = 1,
                    playerId        = currentPlayerProfile.playerId,
                    username        = currentPlayerProfile.username,
                    level           = currentPlayerProfile.level,
                    score           = currentPlayerProfile.rating,
                    rankWins        = currentPlayerProfile.rankWins,
                    rankLosses      = currentPlayerProfile.rankLosses,
                    rankTier        = tier,
                    rankName        = GetRankTierName(tier),
                    rankBadgeSprite = GetRankBadgeSprite(tier),
                    isCurrentPlayer = true
                });
            }
            return;
        }

        foreach (var item in leaderboardResponse.items)
        {
            int tier = item.rankTier;
            var entry = new LeaderboardEntryData
            {
                position        = item.position,
                playerId        = item.playerId,
                username        = item.username,
                level           = item.level,
                score           = item.rating,
                rankWins        = item.rankWins,
                rankLosses      = item.rankLosses,
                rankTier        = tier,
                rankName        = !string.IsNullOrEmpty(item.rankName) ? item.rankName : GetRankTierName(tier),
                rankBadgeSprite = GetRankBadgeSprite(tier),
                isCurrentPlayer = item.isCurrentPlayer || (currentPlayerProfile != null && item.playerId == currentPlayerProfile.playerId)
            };

            leaderboardEntries.Add(entry);
        }
    }

    // ── Rank tier calculation ─────────────────────────────────────────────────

    public static int TierOf(int score)
    {
        if (score >= 600) return 6; // Union
        if (score >= 500) return 5; // Grand Commander
        if (score >= 400) return 4; // Warlord
        if (score >= 300) return 3; // Pactkeeper
        if (score >= 200) return 2; // Captain
        if (score >= 100) return 1; // Master
        return 0;                   // Beginner
    }

    /// <summary>A rating change as two points (0 to 1) on the bar of the rank it ended in.</summary>
    public static (float from, float to) BarOf(int before, int after)
    {
        int tier = TierOf(after), low = RankMinScores[tier];
        float width = tier + 1 < RankMinScores.Length ? RankMinScores[tier + 1] - low : 100f;
        return (Mathf.Clamp01((before - low) / width), Mathf.Clamp01((after - low) / width));
    }

    Sprite GetRankBadgeSprite(int tier)
    {
        if (tier == -1) // Unranked
            return unrankedBadgeSprite;
            
        if (rankBadgeSprites == null || tier < 0 || tier >= rankBadgeSprites.Length)
            return unrankedBadgeSprite;
            
        return rankBadgeSprites[tier];
    }

    string GetRankTierName(int tier)
    {
        if (tier == -1)
            return "Unranked";
            
        if (tier < 0 || tier >= RankNames.Length)
            return "Unknown";
            
        return RankNames[tier];
    }

    int CurrentDetailRankTier()
    {
        if (selectedEntry != null)
            return selectedEntry.rankTier;
        if (currentPlayerProfile != null)
            return currentPlayerProfile.rankTier;
        return -1;
    }

    // ── Render leaderboard ────────────────────────────────────────────────────

    void RenderLeaderboard()
    {
        // Clear old entries
        _currentPlayerRowRect = null;
        foreach (Transform child in leaderboardContainer)
            Destroy(child.gameObject);

        foreach (var entry in leaderboardEntries)
        {
            var obj  = Instantiate(entryCardPrefab, leaderboardContainer);
            var card = obj.GetComponent<LeaderboardEntryCard>();
            card?.Setup(entry, this);

            // Track player's real list row so RankingPolishUI hides sticky bar when visible (no duplicate!)
            if (entry.isCurrentPlayer)
            {
                _currentPlayerRowRect = obj.GetComponent<RectTransform>();
                var outline = obj.GetComponent<Outline>();
                if (outline != null)
                {
                    outline.enabled = true;
                    outline.effectColor = new Color32(0xE8, 0xC1, 0x5A, 0xFF);
                }
            }
        }

        // Scroll to current player position
        if (leaderboardScrollRect != null)
        {
            var currentEntry = leaderboardEntries.Find(e => e.isCurrentPlayer);
            if (currentEntry != null)
            {
                // Scroll to position (approximate)
                float normalizedPosition = 1f - ((float)currentEntry.position / leaderboardEntries.Count);
                leaderboardScrollRect.verticalNormalizedPosition = Mathf.Clamp01(normalizedPosition);
            }
        }
    }

    // ── Called by LeaderboardEntryCard on click ──────────────────────────────

    public void OnEntryCardClicked(LeaderboardEntryData entryData)
    {
        ShowPlayerDetail(entryData);
    }

    // ── Show player detail in right panel ────────────────────────────────────

    void ShowPlayerDetail(LeaderboardEntryData entry)
    {
        selectedEntry = entry;

        if (playerDetailPanel != null)
            playerDetailPanel.SetActive(true);

        // Rank badge (large display) — clickable to show tier info
        if (detailRankBadgeImage != null && entry.rankBadgeSprite != null)
            detailRankBadgeImage.sprite = entry.rankBadgeSprite;

        // Rank name
        if (detailRankNameText != null)
            detailRankNameText.text = entry.rankName;

        // Score (trong frame)
        if (detailScoreText != null)
            detailScoreText.text = entry.score.ToString();

        // Position
        if (detailPositionText != null)
            detailPositionText.text = $"#{entry.position}";

        int totalMatches = entry.rankWins + entry.rankLosses;
        int winratePct = totalMatches > 0
            ? Mathf.RoundToInt((float)entry.rankWins / totalMatches * 100f)
            : 0;
        if (detailMatchCountText != null)
            detailMatchCountText.text = totalMatches.ToString();
        if (detailWinrateText != null)
            detailWinrateText.text = $"{winratePct}%";

        // Update Rank Progress Bar toward next tier
        if (_polishUI != null)
        {
            int maxTierIndex = RankNames.Length - 1;
            int tier = entry.rankTier;
            if (tier >= maxTierIndex)
            {
                _polishUI.UpdateRankProgress(
                    entry.score, tier,
                    RankMinScores[maxTierIndex], RankMinScores[maxTierIndex],
                    RankNames[maxTierIndex], GetRankBadgeSprite(maxTierIndex),
                    isMaxTier: true);
            }
            else if (tier < 0)
            {
                _polishUI.UpdateRankProgress(
                    entry.score, -1,
                    0, RankMinScores[1],
                    RankNames[1], GetRankBadgeSprite(1),
                    isMaxTier: false);
            }
            else
            {
                int nextTier = tier + 1;
                _polishUI.UpdateRankProgress(
                    entry.score, tier,
                    RankMinScores[tier], RankMinScores[nextTier],
                    RankNames[nextTier], GetRankBadgeSprite(nextTier),
                    isMaxTier: false);
            }
        }
    }

    // ── Button callbacks ──────────────────────────────────────────────────────

    void OnBackClick()
    {
        UISceneTransition.LoadScene(sceneConfig.mainMenuScene);
    }

    void OnViewHistoryClick()
    {
        if (matchHistoryPopup == null)
            matchHistoryPopup = FindAnyObjectByType<MatchHistoryPopupController>(FindObjectsInactive.Include);

        if (matchHistoryPopup == null)
        {
            Debug.LogWarning("[RankingManager] MatchHistoryPopupController not found in scene.");
            return;
        }

        string targetPlayerId = selectedEntry != null ? selectedEntry.playerId : PlayerSession.PlayerId;
        matchHistoryPopup.Open(targetPlayerId, config, ResolveUsernameByPlayerId);
    }

    string ResolveUsernameByPlayerId(string playerId)
    {
        if (string.IsNullOrEmpty(playerId))
            return string.Empty;
        var found = leaderboardEntries.Find(e => e.playerId == playerId);
        if (found != null && !string.IsNullOrWhiteSpace(found.username))
            return found.username;
        if (playerId == PlayerSession.PlayerId && !string.IsNullOrWhiteSpace(PlayerSession.Username))
            return PlayerSession.Username;
        return playerId;
    }

    // ── Rank Tier Info Popup ──────────────────────────────────────────────────

    void ShowRankTierPopup()
    {
        if (rankTierPopupPanel == null) return;

        _polishUI?.EnsureRankTierPopupPolished();
        rankTierPopupPanel.SetActive(true);
        RenderRankTierCards();
    }

    void CloseRankTierPopup()
    {
        if (rankTierPopupPanel != null)
            rankTierPopupPanel.SetActive(false);
    }

    void RenderRankTierCards()
    {
        if (rankTierCardContainer == null || rankTierCardPrefab == null) return;

        // Clear old cards
        foreach (Transform child in rankTierCardContainer)
            Destroy(child.gameObject);

        // Create card for Unranked
        CreateRankTierCard(new RankTierDisplayData
        {
            tier            = -1,
            rankName        = "Unranked",
            minScore        = 0,
            badgeSprite     = unrankedBadgeSprite
        });

        // Create cards for each rank tier (0-6)
        for (int i = 0; i < RankNames.Length; i++)
        {
            CreateRankTierCard(new RankTierDisplayData
            {
                tier            = i,
                rankName        = RankNames[i],
                minScore        = RankMinScores[i],
                badgeSprite     = GetRankBadgeSprite(i)
            });
        }
    }

    void CreateRankTierCard(RankTierDisplayData data)
    {
        var obj  = Instantiate(rankTierCardPrefab, rankTierCardContainer);
        var card = obj.GetComponent<RankTierCard>();
        
        if (card != null)
        {
            // Pass story completion status to card
            card.Setup(data, CurrentDetailRankTier());
        }
    }
}
