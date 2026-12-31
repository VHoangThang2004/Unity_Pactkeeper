using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;

public class MatchmakingManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;

    [Header("UI")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private GameObject findMatchButton;
    [SerializeField] private GameObject cancelButton;
    [SerializeField] private MatchmakingTimerUI matchmakingTimer;
    [Tooltip("From Beginner to Union")]
    [SerializeField] private Sprite[] rankBadges;

    private bool isInQueue = false;
    private bool isJoiningQueue = false;
    private Coroutine pollingCoroutine;
    private bool isLoadingMatch;

    public void OnClickFindMatch(string mode = "pvp")
    {
        if (!PlayerSession.IsLoggedIn)
        {
            statusText.text = Loc.Get(LocTables.MainMenu, LocKeys.Matchmaking.NotLoggedIn);
            return;
        }
        if (isJoiningQueue || isInQueue)
            return;
        if (string.IsNullOrEmpty(mode))
            mode = "pvp";
        StartCoroutine(JoinQueue(mode));
    }

    public void OnClickFindRankedMatch()
    {
        OnClickFindMatch("ranked");
    }

    public void OnClickCancel()
    {
        StartCoroutine(LeaveQueue());
    }

    IEnumerator JoinQueue(string mode = "pvp")
    {
        isJoiningQueue = true;
        statusText.text = Loc.Get(LocTables.MainMenu, LocKeys.Matchmaking.JoiningQueue);

        string bodyJson = $"{{\"mode\":\"{mode}\"}}";
        byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(bodyJson);

        using var request = new UnityWebRequest($"{config.backendUrl}/api/match/queue/join", "POST");
        request.uploadHandler = new UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(request, PlayerSession.Token);

        yield return request.SendWebRequest();
        isJoiningQueue = false;

        if (request.responseCode == 409)
        {
            statusText.text = Loc.Get(LocTables.MainMenu, LocKeys.Matchmaking.AlreadyInMatch);
            yield break;
        }

        if (request.result != UnityWebRequest.Result.Success)
        {
            statusText.text = Loc.Get(LocTables.MainMenu, LocKeys.Matchmaking.FailedJoinQueue);
            Debug.LogError($"[Matchmaking] {request.error}");
            yield break;
        }

        isInQueue = true;
        PlayerSession.MatchMode = mode;
        findMatchButton.SetActive(false);
        cancelButton.SetActive(true);
        statusText.text = Loc.Get(LocTables.MainMenu, LocKeys.Matchmaking.FindingMatch);
        matchmakingTimer?.StartTimer();

        pollingCoroutine = StartCoroutine(PollQueueStatus());
    }

    IEnumerator LeaveQueue()
    {
        using var request = new UnityWebRequest($"{config.backendUrl}/api/match/queue/leave", "DELETE");
        request.downloadHandler = new DownloadHandlerBuffer();
        config.SetHeaders(request, PlayerSession.Token);

        yield return request.SendWebRequest();

        isInQueue = false;
        if (pollingCoroutine != null) StopCoroutine(pollingCoroutine);
        findMatchButton.SetActive(true);
        cancelButton.SetActive(false);
        statusText.text = Loc.Get(LocTables.MainMenu, LocKeys.Matchmaking.Cancelled);
        matchmakingTimer?.StopTimer();
    }

    IEnumerator PollQueueStatus()
    {
        while (isInQueue)
        {
            yield return new WaitForSeconds(3f);

            using var request = UnityWebRequest.Get($"{config.backendUrl}/api/match/queue/status");
            config.SetHeaders(request, PlayerSession.Token);
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[Matchmaking] Poll failed: {request.error}");
                continue;
            }

            var response = JsonUtility.FromJson<QueueStatusResponse>(request.downloadHandler.text);
            Debug.Log($"[Matchmaking] Queue status: {response.status}");

            if (response.status == "matched")
            {
                isInQueue = false;
                if (pollingCoroutine != null) StopCoroutine(pollingCoroutine);

                yield return StartCoroutine(FetchCurrentMatch(
                    match => StartCoroutine(ShowMatchLoadingScreenAndLoad(match)),
                    () => Debug.LogError("[Matchmaking] Matched but GET /match/current returned nothing.")
                ));
            }
        }
    }

    // -------------------------------------------------------
    // Public: fetch GET /api/match/current
    // Saves matchId/serverIp/serverPort to PlayerSession on success.
    // -------------------------------------------------------

    public IEnumerator FetchCurrentMatch(
        System.Action<CurrentMatchResponse> onFound,
        System.Action onNotFound = null)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/match/current");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.responseCode == 404 || request.result != UnityWebRequest.Result.Success)
        {
            PlayerSession.MatchId = string.Empty;
            PlayerSession.MatchMode = string.Empty;
            PlayerSession.ServerIp = string.Empty;
            PlayerSession.ServerPort = 7777;
            onNotFound?.Invoke();
            yield break;
        }

        var match = JsonUtility.FromJson<CurrentMatchResponse>(request.downloadHandler.text);
        PlayerSession.MatchId = match.matchId;
        PlayerSession.MatchMode = match.mode;
        PlayerSession.ServerIp = match.serverIp;
        PlayerSession.ServerPort = match.serverPort;
        Debug.Log($"[Matchmaking] Ongoing match found: {match.matchId} mode={match.mode}");
        onFound?.Invoke(match);
    }

    // -------------------------------------------------------
    // Public: show both players while the battle loads
    // -------------------------------------------------------

    public IEnumerator ShowMatchLoadingScreenAndLoad(CurrentMatchResponse match)
    {
        if (match == null || isLoadingMatch) // a friendly match can be announced twice: by the answer and by the hub
            yield break;
        isLoadingMatch = true;
        Debug.Log($"[Matchmaking] Match found: {match.player1Name} vs {match.player2Name}");
        isInQueue = false;
        if (pollingCoroutine != null) StopCoroutine(pollingCoroutine);

        findMatchButton.SetActive(false);
        cancelButton.SetActive(false);
        matchmakingTimer?.StopTimer();

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.MatchFound);

        LoadingScreen.SetMatch(MatchFor(match, PlayerSession.PlayerId, rankBadges));
        SceneTransitionOverlay.Show("Match found", 0.1f);
        yield return new WaitForSecondsRealtime(1.5f); // the entrance plays undisturbed, loading the scene would make it stutter

        SceneTransitionOverlay.Show("Connecting to the battle server", 0.35f);
        UnityEngine.SceneManagement.SceneManager.LoadScene(sceneConfig.clientMatch);
    }

    /// <summary>The match as this player sees it: "me" is always this player.</summary>
    public static MatchFound MatchFor(CurrentMatchResponse match, string myId, Sprite[] badges)
    {
        MatchFound.Side Side(string name, MatchPlayer player) => new()
        {
            name = name,
            unitId = player.shownUnitId,
            level = player.level,
            rating = player.rating,
            badge = match.mode == "ranked" ? badges[RankingManager.TierOf(player.rating)] : null
        };

        var first = Side(match.player1Name, match.player1);
        var second = Side(match.player2Name, match.player2);
        bool iAmSecond = match.player2.playerId == myId;
        return new MatchFound { mode = match.mode, me = iAmSecond ? second : first, opponent = iAmSecond ? first : second };
    }

    // -------------------------------------------------------
    // DTOs
    // -------------------------------------------------------

    [System.Serializable]
    private class QueueStatusResponse
    {
        public string status;
    }

    [System.Serializable]
    public class CurrentMatchResponse
    {
        public string matchId;
        public string serverIp;
        public int serverPort;
        public string mode;
        public string player1Name;
        public string player2Name;
        public MatchPlayer player1;
        public MatchPlayer player2;
    }

    [System.Serializable]
    public class MatchPlayer
    {
        public string playerId;
        public int level;
        public int rating;
        public int shownUnitId;
    }
}