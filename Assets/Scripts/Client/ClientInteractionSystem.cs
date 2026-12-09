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

    public bool isScrolling = false;
    private Vector3Int lastHoveredTileCell = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
    private TileHoverHighlighter tileHoverHighlighter;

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

    public void OnScrollButtonClicked()
    {
        if (isScrolling) return;
        isScrolling = true;
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.TabOpen);
        StartCoroutine(scene.visualController.ShowCommandLog(!scene.CommandLogs[0].IsActive()));
    }

    public void HandleTileHover()
    {
        if (scene.movableTilemap == null) return;

        if (TutorialContext.IsGuidedBattleTutorial && !TutorialContext.AllowGuidedBoardInput)
        {
            session.isOnCell = false;
            lastHoveredTileCell = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
            if (scene.hoverHighlight != null && scene.hoverHighlight.activeSelf)
                scene.hoverHighlight.SetActive(false);
            return;
        }

        Vector3 worldPos = scene.cam.ScreenToWorldPoint(scene.input.MouseScreenPosition);
        worldPos.z = 0;

        session.currentCellMouseOn = scene.movableTilemap.WorldToCell(worldPos);
        if (!EventSystem.current.IsPointerOverGameObject())
        {
            scene.IsCenteringCell = false;
        }

        if (scene.IsCenteringCell)
        {
            if (scene.hoverHighlight != null && !scene.hoverHighlight.activeSelf)
                scene.hoverHighlight.SetActive(true);
            return;
        }
        if (!scene.movableTilemap.HasTile(session.currentCellMouseOn) || EventSystem.current.IsPointerOverGameObject())
        {
            session.isOnCell = false;
            lastHoveredTileCell = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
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
    }
    public void HandleDecisionSelectSkill(int skillId)
    {
        stateMachine?.OnDecisionSelectSkill(skillId);
    }
    public void HandleDecisionInspectSkill(int skillId)
    {
        stateMachine?.OnDecisionInspectSkill(skillId);
    }
    //Important function, fire the decision to server
    public void HandleDecisionMoveOrSkill()
    {
        if (stateMachine.currentState is UnitSelectedState)
        {
            stateMachine?.OnDecision();
            return;
        }
    }
    public void HandleWait()
    {
        stateMachine?.OnWait();
    }
    public void HandleCancel()
    {
        stateMachine?.OnCancel();
    }
    void OnDestroy()
    {
        scene.input.OnLeftClick -= HandleClick;
    }

}