/// <summary>
/// Static context set by a story scene before loading an additive subscene.
/// Allows additively-loaded scenes (e.g. 3_MainMenu, 5_ClientMatch) to
/// know how the current story/tutorial scene is operating.
/// </summary>
public static class TutorialContext
{
    // True while PlotSequencer actively restricts or guides UI/battle interaction.
    public static bool IsActive { get; set; } = false;

    // True once a Hybrid or Challenge stage releases control to free tactical play against AI.
    public static bool IsFreePlayBattle { get; set; } = false;

    // True once the dedicated server has reported the outcome of the story match.
    public static bool HasBattleEnded { get; set; } = false;

    // True while a scripted battle tutorial (PlotSequencer) owns player input (Default-Locked).
    public static bool IsGuidedBattleTutorial => IsActive && !IsFreePlayBattle;

    // True only when PlotSequencer explicitly allows direct board interaction for a step.
    public static bool AllowGuidedBoardInput { get; set; } = false;

    // The player may use the board freely: a normal battle, or an open step (puzzle) of a tutorial.
    public static bool IsBoardOpen => !IsGuidedBattleTutorial || AllowGuidedBoardInput;

    // Optional: set by the story scene before loading additive subscene
    // if the tutorial needs to show fake data instead of real backend data.
    public static bool UseFakeData { get; set; } = false;

    public static void ReleaseToFreePlay()
    {
        IsActive = false;
        IsFreePlayBattle = true;
        AllowGuidedBoardInput = false;
    }

    // Domain reload is off when entering Play mode (Enter Play Mode Options), so statics survive from the last run:
    // a tutorial stopped halfway would leave IsActive on, and screens like the gacha would act as in the tutorial
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => Reset();

    public static void Reset()
    {
        IsActive = false;
        IsFreePlayBattle = false;
        HasBattleEnded = false;
        AllowGuidedBoardInput = false;
        UseFakeData = false;
    }
}
