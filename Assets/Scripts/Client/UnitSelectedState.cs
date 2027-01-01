using UnityEngine;
using System.Collections.Generic;
using System.Collections;

public class UnitSelectedState : IInteractionState
{
    private readonly ClientMatchSession session;
    private readonly ClientScene scene;
    private readonly InteractionStateMachine sm;

    public UnitSelectedState(ClientMatchSession session, ClientScene scene, InteractionStateMachine sm)
    {
        this.session = session;
        this.scene = scene;
        this.sm = sm;
    }

    public void OnEnter(int? unitId = null, int? skillId = null)
    {
        session.selectedUnitId = unitId ?? -1;

        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        session.currentSkillId = -1;
        session.isTargetLocked = false;
        if (unit != null)
        {
            Vector3 worldPos = scene.movableTilemap.GetCellCenterWorld(unit.CurrentCell);
            scene.cameraController.CenterOn(worldPos);
        }
        ReloadTargetPattern();
        scene.visualController.RedrawRange();

        Debug.Log($"[State] → UnitSelected (unit {unitId} owned={session.IsMyUnit(session.selectedUnitId)})");

        if (unit != null && session.IsMyUnit(unit.Id) && session.IsMyTurn() && session.ownedReadyUnitIds.Contains(unit.Id) && (!TutorialContext.IsGuidedBattleTutorial || TutorialContext.AllowGuidedBoardInput))
            AutoSelectSkill(unit);
    }

    // Convenience: preselect the first usable skill in slot order Movement → Weapon → Class → Trinket.
    // Usable = affordable, under its use limits (same rules as server ServerMatchSession.CanUseSkill) and has a selectable target.
    void AutoSelectSkill(UnitData unit)
    {
        foreach (int skillId in new[] { unit.MovementSkillId, unit.WeaponSkillId, unit.ClassSkillId, unit.TrinketSkillId })
        {
            if (skillId <= 0) continue;
            SkillDefinition skill = scene.skillLibrary.Get(skillId);
            if (skill == null || skill.targetPattern == null) continue;
            if (unit.CurrentSkillPoint < skill.skillPointCost) continue;
            if (!UnderUseLimits(unit, skill)) continue;
            if (!HasSelectableTarget(unit, skillId)) continue;

            OnDecision(skillId, showUnavailableNotice: false);
            return;
        }
    }

    static bool UnderUseLimits(UnitData unit, SkillDefinition skill)
    {
        if (unit.SkillUsages == null) return true;
        foreach (var usage in unit.SkillUsages)
        {
            if (usage.SkillId != skill.skillId) continue;
            if (skill.useLimitPerInstant != -1 && usage.UsageThisInstant >= skill.useLimitPerInstant) return false;
            if (skill.useLimitTotal != -1 && usage.UsageTotal >= skill.useLimitTotal) return false;
            return true;
        }
        return true; // no usage record = never used
    }

    static bool HasSelectableTarget(UnitData unit, int skillId)
    {
        if (unit.SkillPatterns == null) return false;
        foreach (var p in unit.SkillPatterns)
        {
            if (p.SkillId != skillId || p.TargetCells == null) continue;
            foreach (var c in p.TargetCells)
                if (c.z == 1) return true;
            return false;
        }
        return false;
    }

    public void OnExit()
    {
        session.currentSkillId = -1;
        // StopDecisionSpam();
        session.ClearPatternData();
        scene.visualController.ClearRange();
    }

    public void OnTileClick(Vector3Int cell)
    {
        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        cell.z = 1; // z = 1 means selectable cell
        if (unit == null) { sm.GoToNone(); return; }

        bool hasActiveSkill = session.currentSkillId > 0;
        bool isOwnedSelected = session.IsMyUnit(session.selectedUnitId);

        // Click valid target cell first — takes priority over unit switching
        if (isOwnedSelected && hasActiveSkill && session.CurrentTargetableCells.Contains(cell))
        {
            var avail = SkillAvailabilityChecker.Evaluate(session, scene, unit, session.currentSkillId);
            if (!avail.CanUse)
            {
                ShowAvailabilityNotice(avail);
                return;
            }

            if (session.IsAimedByClick(cell) && !TutorialContext.IsGuidedBattleTutorial) // a guided tutorial asks for the button itself
            {
                if (session.ConfirmProgress >= 1f && scene.clientInteractionSystem.decisionSpamRoutine == null)
                    scene.clientInteractionSystem.HandleDecisionMoveOrSkill();
                return;
            }

            session.currentPreviewCell = cell;
            session.isTargetLocked = true;
            session.TargetClickedAt = Time.unscaledTime;
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Click);
            CalculateAoECells(cell);
            scene.visualController.UpdateVisualOnStateChange();
            return;
        }

        // Click another unit — switch selection
        UnitData unitAtCell = session.GetUnitDataAt(cell);
        if (unitAtCell != null && unitAtCell.Id != session.selectedUnitId)
        {
            sm.GoToUnitSelected(unitAtCell.Id);
            return;
        }

        // Click cell.z = 0 (non-selectable inside pattern) — stay in UnitSelectedState and notify why
        cell.z = 0;
        if (hasActiveSkill && session.CurrentTargetableCells.Contains(cell))
        {
            if (!TutorialContext.IsGuidedBattleTutorial || TutorialContext.AllowGuidedBoardInput)
            {
                if (!isOwnedSelected)
                    CombatActionNoticeUI.Show("Enemy unit - inspect only", CombatNoticeTone.Warning);
                else if (!session.IsMyTurn())
                    CombatActionNoticeUI.Show("Wait for your turn", CombatNoticeTone.Warning);
                else
                {
                    var avail = SkillAvailabilityChecker.Evaluate(session, scene, unit, session.currentSkillId);
                    if (!avail.CanUse && avail.Reason != SkillUnavailableReason.NoValidTarget)
                        ShowAvailabilityNotice(avail);
                    else
                        CombatActionNoticeUI.Show("Invalid target", CombatNoticeTone.Error);
                }
            }
            return;
        }

        // Click own unit or anywhere outside the pattern — deselect, nothing to warn about
        sm.GoToNone();
    }

    public void OnTileHover(Vector3Int cell)
    {
        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        if (unit == null) return;
        // Debug.Log($"On hovering {cell} on unit {session.selectedUnitId}");

        if (session.CurrentTargetableCells.Contains(cell))
            CalculateAoECells(cell);
    }

    //important function, fire the decision to server

    public void OnDecision()
    {
        int unitId = session.selectedUnitId;
        int skillId = session.currentSkillId;
        if (unitId == -1 || skillId == -1)
        {
            Debug.LogWarning($"[UnitSelected] OnDecision called with invalid unitId={unitId} or skillId={skillId}");
            if (!TutorialContext.IsGuidedBattleTutorial || TutorialContext.AllowGuidedBoardInput)
                CombatActionNoticeUI.Show("Select a skill first", CombatNoticeTone.Warning);
            return;
        }

        UnitData unit = session.GetUnitDataById(unitId);
        var avail = SkillAvailabilityChecker.Evaluate(session, scene, unit, skillId);
        if (!avail.CanUse)
        {
            Debug.LogWarning($"[UnitSelected] Blocked OnDecision for unavailable skillId={skillId}: {avail.Reason}");
            ShowAvailabilityNotice(avail);
            return;
        }

        if (!session.isTargetLocked)
        {
            Debug.LogWarning($"[UnitSelected] OnDecision called without locked target.");
            if (!TutorialContext.IsGuidedBattleTutorial || TutorialContext.AllowGuidedBoardInput)
                CombatActionNoticeUI.Show("Select a valid target first", CombatNoticeTone.Warning);
            return;
        }

        scene.clientInteractionSystem.StopDecisionSpam(); // guard against double-start
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Confirm);

        scene.clientInteractionSystem.decisionSpamRoutine = session.StartCoroutine(SpamDecision(
            unitId,
            session.currentPreviewCell,
            DecisionType.ActivateAction,
            skillId,
            session.CurrentToken));
    }

    private IEnumerator SpamDecision(int unitId, Vector3Int cell, DecisionType type, int skillId, int token)
    {
        Debug.Log($"[UnitSelected] Spamming decision to server: unitId={unitId}, cell={cell}, type={type}, skillId={skillId}, token={token}");
        const float timeout = 2.5f;
        const float interval = 1f; // server latches early decisions; this is only a slow fallback (TCP/WebSocket)

        float elapsed = 0f;

        while (elapsed < timeout)
        {
            scene.controller.bridge.SendDecisionServerRpc(unitId, cell, type, skillId, token);
            yield return new WaitForSeconds(interval);

            elapsed += interval <= 0f ? Time.deltaTime : interval;
        }

        // Timed out with no snapshot — decide what you want here,
        // e.g. sm.GoToNone(), an error toast, etc.
        scene.clientInteractionSystem.decisionSpamRoutine = null;
        Debug.LogWarning($"[UnitSelected] Decision spam timed out after {timeout} seconds. No snapshot received from server.");
    }

    public void OnDecision(int skillId) => OnDecision(skillId, showUnavailableNotice: true);

    public void OnDecision(int skillId, bool showUnavailableNotice)
    {
        if (skillId <= 0) return;

        SkillDefinition skill = scene.skillLibrary.Get(skillId);
        if (skill != null && skill.targetPattern == null)
        {
            // Passive or non-targetable skill: show inspect panel instead of clearing active target patterns.
            scene.InspectCard.ShowSkill(skill);
            return;
        }

        session.currentSkillId = skillId;
        session.SetChosenSkill(session.selectedUnitId, skillId);
        session.isTargetLocked = false;
        session.currentPreviewCell = default;
        ReloadTargetPattern();
        Debug.Log($"[UnitSelected] OnDecision — switched to skillId={skillId}, targetable={session.CurrentTargetableCells.Count}");
        scene.visualController.UpdateVisualOnStateChange();

        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        var avail = SkillAvailabilityChecker.Evaluate(session, scene, unit, skillId);
        if (!avail.CanUse)
        {
            // Preview-only mode: range stays visible so player can inspect reachable tiles,
            // but never auto-lock a target or enable Confirm.
            if (showUnavailableNotice)
                ShowAvailabilityNotice(avail);
            return;
        }

        // Exactly one selectable (z == 1) cell → auto-lock it. Must click THAT cell, not list[0]:
        // list[0] may be a z == 0 cell, and OnTileClick would then treat it as clicking the unit on it.
        var selectable = session.CurrentTargetableCells.FindAll(c => c.z == 1);
        if (selectable.Count == 1 && session.IsMyUnit(session.selectedUnitId))
        {
            OnTileClick(selectable[0]);
            session.TargetClickedAt = -1f; // not the player's click: giving the order still takes two
        }
    }

    private static void ShowAvailabilityNotice(SkillAvailabilityResult avail)
    {
        if ((TutorialContext.IsGuidedBattleTutorial && !TutorialContext.AllowGuidedBoardInput) || string.IsNullOrEmpty(avail.UserMessage))
            return;

        CombatNoticeTone tone =
            (avail.Reason == SkillUnavailableReason.EnemyUnit ||
             avail.Reason == SkillUnavailableReason.NotYourTurn ||
             avail.Reason == SkillUnavailableReason.UnitNotReady)
                ? CombatNoticeTone.Warning
                : CombatNoticeTone.Error;

        CombatActionNoticeUI.Show(avail.UserMessage, tone);
    }

    public void OnInspectSkill(int skillId)
    {
        SkillDefinition skill = scene.skillLibrary.Get(skillId);
        // Only active skills with a target pattern can be switched to for range preview.
        // Passive skills (e.g. Steady Aim 5004) do not have target patterns and must NOT
        // overwrite session.currentSkillId or clear the unit's active movement/skill targeting.
        if (skill != null && skill.targetPattern != null)
        {
            OnDecision(skillId, showUnavailableNotice: false);
        }
        scene.InspectCard.ShowSkill(skill);
    }


    public void Cancel()
    {
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Cancel);
        sm.GoToNone();
    }

    // -------------------------------------------------------
    // Pattern
    // -------------------------------------------------------

    public void ReloadTargetPattern()
    {
        session.CurrentTargetableCells.Clear();
        if (!session.isTargetLocked)
            session.CurrentAoECells.Clear();

        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        if (unit == null) { Debug.LogWarning("[UnitSelected] unit null"); return; }
        if (unit.SkillPatterns == null) { Debug.LogWarning("[UnitSelected] SkillPatterns null"); return; }

        if (session.currentSkillId <= 0) return;

        foreach (var o in unit.SkillPatterns)
        {
            if (o.SkillId != session.currentSkillId) continue;
            if (o.TargetCells != null)
                foreach (var cell in o.TargetCells)
                    session.CurrentTargetableCells.Add(cell);
            return;
        }

        SkillDefinition currentDef = scene.skillLibrary.Get(session.currentSkillId);
        if (currentDef != null && currentDef.targetPattern == null)
            return; // Passive skill — intentionally has no target pattern

        Debug.LogWarning($"[UnitSelected] No pattern found for skillId={session.currentSkillId}");
    }
    void CalculateAoECells(Vector3Int targetCell)
    {
        session.CurrentAoECells.Clear();

        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        if (unit?.SkillPatterns == null) return;

        foreach (var o in unit.SkillPatterns)
        {
            if (o.SkillId != session.currentSkillId) continue;
            if (o.AoePattern == null) return;

            var tempPattern = ScriptableObject.CreateInstance<SkillPattern>();
            tempPattern.cells = o.AoePattern;

            session.CurrentAoECells.AddRange(
                ClientPatternResolver.GetAoECells(
                    tempPattern,
                    unit.CurrentCell,
                    targetCell,
                    session));
            return;
        }
    }
}