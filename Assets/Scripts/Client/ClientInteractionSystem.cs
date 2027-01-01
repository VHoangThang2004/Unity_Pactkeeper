using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ClientInteractionSystem : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;

    public InteractionStateMachine stateMachine;
    
    public Coroutine decisionSpamRoutine;
    // this state machine will affect most of the visible of UI elements to control the input & flow of UI for inputs. One of the main-most important state machine beside sync-machine

    // -------------------------------------------------------
    // Init (called by ClientMapLoader after map is loaded)
    // -------------------------------------------------------

    public void Init()
    {
        stateMachine = new InteractionStateMachine(session, scene);
        stateMachine.Init();
        scene.input.OnLeftClick += HandleClick;
        scene.input.OnRightClick += HandleRightClick;
        StartCoroutine(InteractionManagingLoop());
    }

    void HandleClick()
    {
        if (TutorialContext.IsGuidedBattleTutorial && !TutorialContext.AllowGuidedBoardInput)
            return;
        if (scene.movableTilemap == null) return;
        if (IsPointerOverUI()) return;
        HandleTileClick(session.currentCellMouseOn);
    }

    void HandleRightClick()
    {
        if (TutorialContext.IsGuidedBattleTutorial || decisionSpamRoutine != null || IsPointerOverUI()) return;
        if (stateMachine.currentState is UnitSelectedState) HandleCancel();
    }

    /// <summary>
    /// New Input System compatible UI hit-test.
    /// IsPointerOverGameObject() from Old Input System always returns false
    /// when using UnityEngine.InputSystem — so we raycast manually instead.
    /// </summary>
    private bool IsPointerOverUI()
    {
        var eventSystem = EventSystem.current;
        if (eventSystem == null) return false;

        var pointerData = new PointerEventData(eventSystem)
        {
            position = scene.input.MouseScreenPosition
        };

        var results = new List<RaycastResult>();
        eventSystem.RaycastAll(pointerData, results);
        return results.Count > 0;
    }

    private Coroutine unlockCoroutine = null;
    public void PromiseUnlock()
    {
        if (unlockCoroutine != null)
            StopCoroutine(unlockCoroutine);
        unlockCoroutine = StartCoroutine(UnlockOnSyncAndResolveCompleted());
    }
    IEnumerator UnlockOnSyncAndResolveCompleted()
    {
        while (true)
        {
            if (session.SyncState == SyncStateValue.Idle)
            {
                unlockCoroutine = null;
                if (!TutorialContext.IsGuidedBattleTutorial && stateMachine?.currentState is LockedInputState)
                    stateMachine.GoToNone();
                yield break;
            }
            yield return null;
        }
    }
    IEnumerator InteractionManagingLoop()
    {
        while (true)
        {
            HandleTileHover();
            if (session.SyncState != SyncStateValue.Idle)
                ForceLockedInputState();
            yield return null;
        }
    }

    // -------------------------------------------------------
    // Interaction
    // -------------------------------------------------------

    public void StopDecisionSpam()
    {
        Debug.Log($"[UnitSelected] Stopping decision spam routine for any reason");
        if (scene.clientInteractionSystem.decisionSpamRoutine != null)
        {
            session.StopCoroutine(scene.clientInteractionSystem.decisionSpamRoutine);
            scene.clientInteractionSystem.decisionSpamRoutine = null;
        }
    }

    public bool IsLocked => stateMachine.currentState is LockedInputState;
    private Vector3Int lastHoveredTileCell = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
    private TileHoverHighlighter tileHoverHighlighter;
    private readonly object _gridTooltipOwner = new object();
    private int _lastTooltipUnitId = -1;
    private int _lastTooltipSkillId = -1;

    private void HideGridUnitTooltip()
    {
        _lastTooltipUnitId = -1;
        _lastTooltipSkillId = -1;
        HoverTooltipUI.HideIfOwner(_gridTooltipOwner);
    }

    private TileHoverHighlighter GetOrAttachTileHighlighter()
    {
        if (scene == null || scene.hoverHighlight == null) return null;
        if (tileHoverHighlighter == null || tileHoverHighlighter.gameObject != scene.hoverHighlight)
        {
            tileHoverHighlighter = scene.hoverHighlight.GetComponent<TileHoverHighlighter>();
            if (tileHoverHighlighter == null)
                tileHoverHighlighter = scene.hoverHighlight.AddComponent<TileHoverHighlighter>();
            tileHoverHighlighter.EnsureConfigured();
        }
        return tileHoverHighlighter;
    }

    private TileHoverContext ResolveTileHoverContext(Vector3Int cell, out UnitData unitAtCell)
    {
        unitAtCell = session.GetUnitDataAt(cell);
        if (unitAtCell != null)
            return session.IsMyUnit(unitAtCell.Id) ? TileHoverContext.Ally : TileHoverContext.Enemy;

        if (session.CurrentTargetableCells != null)
        {
            for (int i = 0; i < session.CurrentTargetableCells.Count; i++)
            {
                var c = session.CurrentTargetableCells[i];
                if (c.x == cell.x && c.y == cell.y && c.z == 1)
                    return TileHoverContext.ValidTarget;
            }
        }

        return TileHoverContext.Neutral;
    }

    public void HandleTileHover()
    {
        if (scene.movableTilemap == null) return;

        if (TutorialContext.IsGuidedBattleTutorial && !TutorialContext.AllowGuidedBoardInput)
        {
            session.isOnCell = false;
            lastHoveredTileCell = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
            HideGridUnitTooltip();
            if (scene.hoverHighlight != null && scene.hoverHighlight.activeSelf)
                scene.hoverHighlight.SetActive(false);
            return;
        }

        Vector3 worldPos = scene.cam.ScreenToWorldPoint(scene.input.MouseScreenPosition);
        worldPos.z = 0;

        session.currentCellMouseOn = scene.movableTilemap.WorldToCell(worldPos);
        bool pointerOverUi = EventSystem.current != null && (EventSystem.current.IsPointerOverGameObject() || IsPointerOverUI());
        if (!pointerOverUi)
        {
            scene.IsCenteringCell = false;
        }

        if (scene.IsCenteringCell)
        {
            HideGridUnitTooltip();
            if (scene.hoverHighlight != null && !scene.hoverHighlight.activeSelf)
                scene.hoverHighlight.SetActive(true);
            return;
        }
        if (!scene.movableTilemap.HasTile(session.currentCellMouseOn) || pointerOverUi)
        {
            session.isOnCell = false;
            lastHoveredTileCell = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
            HideGridUnitTooltip();
            if (scene.hoverHighlight != null && scene.hoverHighlight.activeSelf)
                scene.hoverHighlight.SetActive(false);
            return;
        }

        session.isOnCell = true;
        Vector3 center = scene.movableTilemap.GetCellCenterWorld(session.currentCellMouseOn);

        bool wasHidden = scene.hoverHighlight != null && !scene.hoverHighlight.activeSelf;
        bool isNewCell = session.currentCellMouseOn != lastHoveredTileCell;

        TileHoverContext hoverContext = ResolveTileHoverContext(session.currentCellMouseOn, out UnitData hoveredUnit);

        if (isNewCell)
        {
            lastHoveredTileCell = session.currentCellMouseOn;
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Hover, 0.7f);

            // Safe ally hover bounce: animates child visual localPosition.y only, never root transform.position
            if (hoveredUnit != null && session.IsMyUnit(hoveredUnit.Id) && session.SyncState == SyncStateValue.Idle)
            {
                scene.GetSceneUnitById(hoveredUnit.Id)?.PlayHoverBounce();
            }
        }

        // Grid unit hover tooltip + live tactical combat forecast
        if (hoveredUnit != null && session.SyncState == SyncStateValue.Idle)
        {
            if (isNewCell || hoveredUnit.Id != _lastTooltipUnitId || session.currentSkillId != _lastTooltipSkillId)
            {
                _lastTooltipUnitId = hoveredUnit.Id;
                _lastTooltipSkillId = session.currentSkillId;
                int capturedUnitId = hoveredUnit.Id;
                HoverTooltipUI.Show(
                    _gridTooltipOwner,
                    () => CombatTooltipBuilder.BuildGridUnitTooltip(session, scene, session.GetUnitDataById(capturedUnitId)),
                    0.08f);
            }
        }
        else
        {
            HideGridUnitTooltip();
        }

        if (scene.hoverHighlight != null && !scene.hoverHighlight.activeSelf)
            scene.hoverHighlight.SetActive(true);

        if (scene.hoverHighlight != null)
        {
            var hl = GetOrAttachTileHighlighter();
            if (hl != null)
                hl.SetTarget(center + scene.offset, hoverContext, isNewCell, snapImmediately: wasHidden);
            else
                scene.hoverHighlight.transform.position = center + scene.offset;
        }

        stateMachine.OnTileHover(session.currentCellMouseOn);
    }

    public void ForceLockedInputState()
    {
        HideGridUnitTooltip();
        stateMachine.GoToLocked();
    }

    public void SelectWeaponSkill()
    {
        if (session.selectedUnitId == -1) return;
        UnitData data = session.GetUnitDataById(session.selectedUnitId);
        int skillId = data.WeaponSkillId;
        scene.clientInteractionSystem.HandleDecisionSelectSkill(skillId);
    }
    public void SelectOwnedReadyUnit(int index)
    {
        if (session.ownedReadyUnitIds == null) return;
        if (session.ownedReadyUnitIds.Count <= index) return;
        HandleDecisionSelectUnit(session.ownedReadyUnitIds[index]);
    }
    public void SelectEnemyReadyUnit(int index)
    {
        if (session.enemyReadyUnitIds == null) return;
        if (session.enemyReadyUnitIds.Count <= index) return;
        HandleDecisionSelectUnit(session.enemyReadyUnitIds[index]);
    }


    public void ForceNoneState()
    {
        if (unlockCoroutine != null)
        {
            StopCoroutine(unlockCoroutine);
            unlockCoroutine = null;
        }
        if (TutorialContext.IsGuidedBattleTutorial)
        {
            stateMachine?.GoToLocked();
            return;
        }
        stateMachine?.GoToNone();
    }

    public void ForceNoneStateForTutorial()
    {
        if (unlockCoroutine != null)
        {
            StopCoroutine(unlockCoroutine);
            unlockCoroutine = null;
        }
        stateMachine?.GoToNone();
    }
    public void HandleTileClick(Vector3Int cell)
    {
        stateMachine?.OnTileClick(cell);
    }

    public void HandleDecisionSelectUnit(int unitId)
    {
        stateMachine?.GoToUnitSelected(unitId);
        PlotDirector.Emit(new PlotEvent
        {
            EventId = PlotEventIds.UnitSelected,
            Instant = session != null ? session.Timeline.currentInstant : 0,
            UnitId = unitId
        });
    }
    public void HandleDecisionSelectSkill(int skillId)
    {
        stateMachine?.OnDecisionSelectSkill(skillId);
        PlotDirector.Emit(new PlotEvent
        {
            EventId = PlotEventIds.SkillSelected,
            Instant = session != null ? session.Timeline.currentInstant : 0,
            UnitId = session != null ? session.selectedUnitId : -1,
            SkillId = skillId
        });
        if (session != null && scene != null && session.selectedUnitId > 0)
        {
            var unit = session.GetUnitDataById(session.selectedUnitId);
            var avail = SkillAvailabilityChecker.Evaluate(session, scene, unit, skillId);
            if (!avail.CanUse && avail.Reason == SkillUnavailableReason.InstantLimitReached)
            {
                PlotDirector.Emit(new PlotEvent
                {
                    EventId = PlotEventIds.SkillLimitReached,
                    Instant = session.Timeline.currentInstant,
                    UnitId = unit.Id,
                    SkillId = skillId
                });
            }
        }
    }
    public void HandleDecisionInspectSkill(int skillId)
    {
        stateMachine?.OnDecisionInspectSkill(skillId);
    }
    //Important function, fire the decision to server
    public void HandleDecisionMoveOrSkill()
    {
        HideGridUnitTooltip();
        if (stateMachine.currentState is UnitSelectedState)
        {
            stateMachine?.OnDecision();
            return;
        }
        if (!TutorialContext.IsGuidedBattleTutorial)
            CombatActionNoticeUI.Show("Select a unit and target first", CombatNoticeTone.Warning);
    }
    public void HandleWait()
    {
        HideGridUnitTooltip();
        if (!session.IsMyTurn())
        {
            if (!TutorialContext.IsGuidedBattleTutorial)
                CombatActionNoticeUI.Show("Wait for your turn", CombatNoticeTone.Warning);
            return;
        }
        if (decisionSpamRoutine != null)
        {
            if (!TutorialContext.IsGuidedBattleTutorial)
                CombatActionNoticeUI.Show("Action already in progress", CombatNoticeTone.Warning, playSoftSfx: false);
            return;
        }
        int unusedReadyAllies = CountUnusedReadyAllies();
        stateMachine?.OnWait();
        PlotDirector.Emit(new PlotEvent
        {
            EventId = PlotEventIds.WaitPressed,
            Instant = session != null ? session.Timeline.currentInstant : 0,
            Value = unusedReadyAllies
        });
    }

    private int CountUnusedReadyAllies()
    {
        if (session == null || session.ownedReadyUnitIds == null)
            return 0;

        int unused = 0;
        for (int i = 0; i < session.ownedReadyUnitIds.Count; i++)
        {
            var u = session.GetUnitDataById(session.ownedReadyUnitIds[i]);
            if (u == null || u.IsGhost) continue;

            bool actedThisInstant = false;
            if (u.SkillUsages != null)
            {
                for (int s = 0; s < u.SkillUsages.Length; s++)
                {
                    if (u.SkillUsages[s].UsageThisInstant > 0)
                    {
                        actedThisInstant = true;
                        break;
                    }
                }
            }
            if (!actedThisInstant)
                unused++;
        }
        return unused;
    }
    public void HandleCancel()
    {
        HideGridUnitTooltip();
        stateMachine?.OnCancel();
    }
    void OnDisable()
    {
        HideGridUnitTooltip();
    }
    void OnDestroy()
    {
        HideGridUnitTooltip();
        if (scene != null && scene.input != null)
        {
            scene.input.OnLeftClick -= HandleClick;
            scene.input.OnRightClick -= HandleRightClick;
        }
    }

}