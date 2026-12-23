using UnityEngine;

public enum PlotNodeType
{
    TextBox,            // Show dialogue panel, player clicks Next to continue
    GuidedClick,        // Highlight a real UI button, player MUST click it to advance
    GuidedRightClick,   // Highlight a real UI button, player MUST right-click it to advance
    GuidedCellClick,    // Highlight a world-space grid cell, player MUST click it to advance
    AutoAdvance,        // No input - auto-moves to next node after a delay
    CompleteAndExit,    // Final node - marks story progress complete and presents Victory/Next
    GuidedLeftClick,    // Special case of GuidedClick involving ExtendedButton
    InspectCellClick,   // Highlight a world-space grid cell, fires HandleTileClick and advances immediately
    GuidedDrag,         // Highlight a draggable UI target, player starts dragging to advance
    GuidedDrop,         // Highlight a drop destination UI target, player drops dragged item to advance
    ReleaseToFreePlay,  // End guided tutorial blocking and hand control to free tactical combat
    GuidedWaitAdvance,  // Highlight TurnClock / UI target, player clicks -> sends real Server Wait -> flows to next Ghost or Real Paused Instant
    WaitForEvent,       // Unlock real tactical control (with optional non-blocking soft spotlight) until waitEventId fires
}

[System.Serializable]
public class PlotNode
{
    [Header("Type")]
    public PlotNodeType type;

    [Header("TextBox / GuidedClick / WaitForEvent")]
    [TextArea(2, 6)]
    public string text;

    [Tooltip("When true on TextBox, shows dialogue as a non-blocking tip banner without pausing or blocking player input.")]
    public bool isNonBlockingTip = false;

    [Header("Target Spotlight (UI or World Target)")]
    public string tutorialTargetId;       // Matches TutorialTarget.targetId (e.g. TurnClock, OwnedReadyBar, PlayerUnit0_StepPlate)
    [Tooltip("Optional second UI TutorialTarget to spotlight simultaneously alongside tutorialTargetId or targetCell.")]
    public string secondaryTutorialTargetId;

    [Header("World Cell Spotlight")]
    public Vector2Int targetCell;         // World-space grid cell (x, y)
    [Tooltip("When true, spotlights secondaryTargetCell simultaneously (e.g. Unit1 in Ready Queue + unit's board cell, or 2 tactical move tiles).")]
    public bool hasSecondaryTargetCell = false;
    public Vector2Int secondaryTargetCell;

    [Header("Event-Driven Control")]
    [Tooltip("Used by WaitForEvent: PlotEventIds value to wait for while the player acts freely (e.g. MoveUsed, WaitPressed, UnitKilled).")]
    public string waitEventId;

    [Tooltip("When true on WaitForEvent/TextBox, displays a soft non-blocking spotlight hint without trapping clicks.")]
    public bool softHighlightOnly = false;

    [Header("AdvanceDelay")]
    public float delay = 0.5f;

    [Header("Timeout")]
    [Tooltip("Seconds to wait for target to register before falling back.")]
    public float targetWaitTimeout = 10f;

    [Header("Visual Novel Slide (Optional)")]
    [Tooltip("Placeholder ID for opening cutscene illustrations (e.g. bg_c0_ambush, bg_c0_heavenly_eye).")]
    public string slideId;

    [Tooltip("Optional full-screen illustration Sprite displayed during this TextBox step.")]
    public Sprite slideSprite;
}
