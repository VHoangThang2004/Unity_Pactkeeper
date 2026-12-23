/// <summary>
/// Stores the current player's session data after login.
/// Accessible from anywhere. Cleared on logout or disconnect.
/// </summary>
public static class PlayerSession
{
    public const string SessionReplacedMessage = "Your account is logged in somewhere else";
    public const string MaintenanceLogoutMessage = "Your account is logged out due to maintenance process";
    public static bool HasSessionReplacementNotice { get; private set; }

    public static string Token    { get; set; } = string.Empty;
    public static string Username { get; set; } = string.Empty;
    public static string PlayerId { get; set; } = string.Empty;
    public static string Role     { get; set; } = string.Empty;  // "Player" | "Admin"
    public static string MatchId  { get; set; } = string.Empty;
    public static string MatchMode { get; set; } = string.Empty;
    public static int    PreMatchRating { get; set; } = 0;
    public static bool   HasPreMatchRating { get; set; } = false;
    public static string ServerIp { get; set; } = string.Empty;
    public static int    ServerPort { get; set; } = 7777;

    public static bool IsLoggedIn => !string.IsNullOrEmpty(Token);
    public static bool IsAdmin    => Role.Equals("Admin", System.StringComparison.OrdinalIgnoreCase);
    public static string SelectedOwnedUnitId { get; set; } = string.Empty;

    // ── Story Mode & Replay Session Flags ────────────────────────────────────
    /// <summary>
    /// True ONLY when the player is playing a Chapter they have already completed
    /// (targetChapterId <= MaxCompletedChapterId). Controls visibility of "Skip Scene" & "Exit to Map".
    /// </summary>
    public static bool CanSkipOrExitStory { get; set; } = false;

    /// <summary>
    /// False whenever a player manually selects a Chapter/Scene from 10_StoryProgress.
    /// Forces BattleTutorialStarter to request a clean board reset from Instant 0.
    /// </summary>
    public static bool IsAutoResumed { get; set; } = false;

    /// <summary>
    /// True when the player is replaying an already-completed scene (not their active Current Progress).
    /// When true, completing the scene does NOT call CompleteCurrentScene or check AutoAdvance/AutoResume.
    /// </summary>
    public static bool IsStoryReplay { get; set; } = false;

    public static int SelectedStoryChapterId { get; set; } = 0;
    public static int SelectedStorySceneId   { get; set; } = 1;

    /// <summary>
    /// Post-Chapter 0 guided meta-tutorial state synced from PlayerProfile:
    /// "PendingChapter0" | "NeedGacha" | "NeedUnitConfig" | "Completed"
    /// </summary>
    public static string OnboardingStage { get; set; } = "Completed";
    public static bool IsMetaOnboardingActive =>
        OnboardingStage == "NeedGacha" || OnboardingStage == "NeedUnitConfig";

    public static void Clear()
    {
        HasSessionReplacementNotice = false;
        Token    = string.Empty;
        Username = string.Empty;
        PlayerId = string.Empty;
        Role     = string.Empty;
        MatchId  = string.Empty;
        MatchMode = string.Empty;
        PreMatchRating = 0;
        HasPreMatchRating = false;
        SelectedOwnedUnitId = string.Empty;
        CanSkipOrExitStory  = false;
        IsAutoResumed       = false;
        IsStoryReplay       = false;
        SelectedStoryChapterId = 0;
        SelectedStorySceneId   = 1;
        OnboardingStage        = "Completed";
    }

    public static void MarkSessionReplaced()
    {
        HasSessionReplacementNotice = true;
    }

    // The Login scene's notification UI can consume this once after a forced logout.
    public static string ConsumeSessionReplacementNotice()
    {
        if (!HasSessionReplacementNotice) return string.Empty;
        HasSessionReplacementNotice = false;
        return SessionReplacedMessage;
    }
}
