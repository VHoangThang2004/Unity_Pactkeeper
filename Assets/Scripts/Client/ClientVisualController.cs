using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

public class ClientVisualController : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;

    [Header("Camera")]
    public ClientCameraController cameraController;


    [Header("UI Elements")]
    [SerializeField] private TextMeshProUGUI instantStatusText;
    [SerializeField] private TextMeshProUGUI instantCounterText;

    [Tooltip("Left bar — normal time (blue/green). Shown when waitDur > 0.")]
    [SerializeField] private Image myTimerBar;
    [Tooltip("Left bar — overtime (red). Shown when waitDur == 0 and overtimeDur > 0.")]
    [SerializeField] private Image myOvertimeBar;

    [Tooltip("Right bar — normal time (blue/green). Shown when it's enemy turn + waitDur > 0.")]
    [SerializeField] private Image enemyTimerBar;
    [Tooltip("Right bar — overtime (red). Shown when it's enemy turn + overtime.")]
    [SerializeField] private Image enemyOvertimeBar;

    [SerializeField] public GameObject waitButtonLayer;
    [SerializeField] public GameObject cancelButtonLayer;
    [SerializeField] private CanvasGroup confirmButtonCanvasGroup;

    [SerializeField] private Animator leftCommandLogAnimator;

    [SerializeField] public GameObject ActionMenuUI;
    [SerializeField] public TextMeshProUGUI CurrentUnitInfo;
    [SerializeField] public TextMeshProUGUI CurrentUnitSpInfo;
    [SerializeField] public GameObject SpCooldown;

    [SerializeField] public InstantStatus myInstantStatus;
    [SerializeField] public InstantStatus enemyInstantStatus;


    [SerializeField] private CanvasGroup[] OwnedReadyUnitCanvasGroup;
    [SerializeField] private Image[] OwnedReadyUnitIcon;
    [SerializeField] private CanvasGroup[] EnemyReadyUnitCanvasGroup;
    [SerializeField] private Image[] EnemyReadyUnitIcon;

    public TextMeshProUGUI InstantCounterText => instantCounterText;
    public CanvasGroup ConfirmButtonCanvasGroup => confirmButtonCanvasGroup;
    public Animator LeftCommandLogAnimator => leftCommandLogAnimator;
    public CanvasGroup[] OwnedReadyUnitCanvasGroups => OwnedReadyUnitCanvasGroup;
    public CanvasGroup[] EnemyReadyUnitCanvasGroups => EnemyReadyUnitCanvasGroup;

    private void Start()
    {
        AttachActionButtonTooltips();
    }

    private void AttachActionButtonTooltips()
    {
        if (waitButtonLayer != null)
        {
            var waitBtn = waitButtonLayer.GetComponentInChildren<Button>(true);
            GameObject waitGo = waitBtn != null ? waitBtn.gameObject : waitButtonLayer;
            RectTransform waitAnchor = waitGo.transform as RectTransform;
            UIHoverTooltipTrigger.Attach(
                waitGo,
                () => CombatTooltipBuilder.BuildWaitButtonTooltip(session, waitBtn, waitAnchor),
                delay: 0.06f,
                anchor: waitAnchor);
        }

        if (confirmButtonCanvasGroup != null)
        {
            var confirmBtn = confirmButtonCanvasGroup.GetComponentInChildren<Button>(true);
            GameObject confirmGo = confirmBtn != null ? confirmBtn.gameObject : confirmButtonCanvasGroup.gameObject;
            RectTransform confirmAnchor = confirmGo.transform as RectTransform;
            UIHoverTooltipTrigger.Attach(
                confirmGo,
                () => CombatTooltipBuilder.BuildConfirmButtonTooltip(session, scene, confirmBtn, confirmAnchor),
                delay: 0.06f,
                anchor: confirmAnchor);
        }

        if (cancelButtonLayer != null)
        {
            var cancelBtn = cancelButtonLayer.GetComponentInChildren<Button>(true);
            GameObject cancelGo = cancelBtn != null ? cancelBtn.gameObject : cancelButtonLayer;
            RectTransform cancelAnchor = cancelGo.transform as RectTransform;
            UIHoverTooltipTrigger.Attach(
                cancelGo,
                () => CombatTooltipBuilder.BuildCancelButtonTooltip(cancelAnchor),
                delay: 0.06f,
                anchor: cancelAnchor);
        }
    }




    // -------------------------------------------------------
    // State Change — controls visibility of UI elements
    // -------------------------------------------------------

    public void UpdateReadyUnitBar()
    {
        if (session.InstantsLeftToFlow > 0) return; // the clock hasn't landed yet
        // foreach (TeamData team in session.teams)
        // {
        //     bool hasUnitReady = false;
        //     foreach (int unitId in team.unitIds)
        //     {
        //         ClientUnit unit = scene.GetSceneUnitById(unitId);
        //         if (unit != null)
        //         {
        //             hasUnitReady = session.isUnitReady(unitId) || hasUnitReady;
        //         }
        //     }
        //     // team.isInstantEnded = false;
        //     team.isInstantEnded = team.isInstantEnded || !hasUnitReady;
        // }

        FillReadyQueue(OwnedReadyUnitCanvasGroup, OwnedReadyUnitIcon, session.ownedReadyUnitIds);
        FillReadyQueue(EnemyReadyUnitCanvasGroup, EnemyReadyUnitIcon, session.enemyReadyUnitIds);

        if (OwnedReadyUnitCanvasGroup != null && OwnedReadyUnitCanvasGroup.Length > 0 &&
            OwnedReadyUnitCanvasGroup[0] != null && OwnedReadyUnitCanvasGroup[0].transform.parent is RectTransform ownedParent)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(ownedParent);
        }
        if (EnemyReadyUnitCanvasGroup != null && EnemyReadyUnitCanvasGroup.Length > 0 &&
            EnemyReadyUnitCanvasGroup[0] != null && EnemyReadyUnitCanvasGroup[0].transform.parent is RectTransform enemyParent)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(enemyParent);
        }
    }

    private readonly Dictionary<CanvasGroup, StepPlate> queuePlates = new();

    private void FillReadyQueue(CanvasGroup[] slots, Image[] icons, List<int> unitIds)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            bool used = i < unitIds.Count;
            slots[i].alpha = used ? 1 : 0;
            slots[i].interactable = used;
            slots[i].blocksRaycasts = used;
            if (!used) continue;

            ClientUnit unit = scene.GetSceneUnitById(unitIds[i]);
            icons[i].sprite = unit?.unitImg;

            // Steps owed, at the bottom of the portrait: a copy of the unit's step plate. Nothing owed = clean portrait
            int debt = session.GetUnitDataById(unitIds[i])?.NextStep ?? 0;
            if (!queuePlates.TryGetValue(slots[i], out StepPlate plate))
            {
                if (unit == null || unit.StepPlate == null) continue;
                plate = queuePlates[slots[i]] = Instantiate(unit.StepPlate, slots[i].transform, false);
                var rt = (RectTransform)plate.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 4f);
                rt.localScale = Vector3.one * 3f; // 3 screen pixels per art pixel
            }
            plate.gameObject.SetActive(debt > 0);
            plate.Show(step: 0, debt, canAct: true); // in the queue = ready
        }
    }

    public void UpdateVisualOnStateChange()
    {
        var state = scene?.clientInteractionSystem?.stateMachine?.currentState;
        ClearRange();
        RedrawRange();
        ShowInspectPanel(false);
        // scene.IsCenteringCell = false;
        scene.visualController.UpdateReadyUnitBar();

        if (state is UnitSelectedState)
        {
            ShowWaitButton(false);
            ShowCancelButton(true);
            ShowActionMenu(true);

            if (session.isTargetLocked)
            {
                Vector3Int x = session.CurrentTargetableCells.Find(cell => cell.x == session.currentPreviewCell.x && cell.y == session.currentPreviewCell.y);
                UnitData selectedUnit = session.GetUnitDataById(session.selectedUnitId);
                bool canCast = SkillAvailabilityChecker.Evaluate(session, scene, selectedUnit, session.currentSkillId).CanUse;
                ShowConfirmButton(x.z == 1 && session.isUnitReady(session.selectedUnitId) && canCast);
            }
            else
            {
                ShowConfirmButton(false);
            }
        }
        else if (state is NoneState)
        {
            ClearShadowBrute();
            ShowWaitButton(true);
            ShowCancelButton(false);
            ShowConfirmButton(false);
            ShowActionMenu(false);
            ActionMenuUI.SetActive(false);
        }
        else if (state is LockedInputState)
        {
            ClearShadowBrute();
            ShowWaitButton(false);
            ShowCancelButton(false);
            ShowConfirmButton(false);
            ShowActionMenu(false);
            ActionMenuUI.SetActive(false);
        }

        RefreshBottomSkillIndicator();
    }

    // -------------------------------------------------------
    // Range Display — dumb redraw from session data
    // -------------------------------------------------------

    public void RedrawRange()
    {
        bool isOwned = session.IsMyUnit(session.selectedUnitId);
        ClearRange();
        if (scene.rangeTilemap == null) return;

        var newTarget = new HashSet<Vector3Int>(session.CurrentTargetableCells);

        scene.rangeTilemap.ClearAllTiles();

        foreach (var cell in newTarget)
        {
            TileBase tile = (isOwned && cell.z == 1) ? scene.mapPrefab.rangeTileBase : scene.mapPrefab.enemyRangeTileBase;
            scene.rangeTilemap.SetTile(cell, tile);
            Debug.Log($"cell[{cell}] is set {(isOwned && cell.z == 1)}");
        }
    }
    public void ClearRange()
    {
        if (scene.rangeTilemap != null)
            scene.rangeTilemap.ClearAllTiles();
    }

    // -------------------------------------------------------
    // Hover Shadow
    // -------------------------------------------------------

    private List<GameObject> activeShadows = new List<GameObject>();

    public void HoverShadow()
    {
        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        if (unit == null || scene.movableTilemap == null) return;

        var sceneUnit = scene.GetSceneUnitById(session.selectedUnitId);
        if (sceneUnit == null || sceneUnit.hoverUnit == null) return;

        Vector3Int cell = session.isTargetLocked
            ? session.currentPreviewCell
            : session.currentCellMouseOn;

        cell.z = 1;

        // Debug.Log($"Current previewing cell: {cell}");

        if (!session.CurrentTargetableCells.Contains(cell))
        {
            ClearShadowBrute();
            return;
        }
        // Debug.Log($"Cell is in CurrentTagetable cells");

        GameObject shadow = sceneUnit.hoverUnit;
        shadow.SetActive(true);
        if (!activeShadows.Contains(shadow))
            activeShadows.Add(shadow);
        shadow.transform.position = scene.movableTilemap.GetCellCenterWorld(cell);
    }
    public void ClearShadowBrute()
    {
        foreach (var shadow in activeShadows)
            if (shadow != null) shadow.SetActive(false);
        activeShadows.Clear();
    }

    // -------------------------------------------------------
    //Center cell highlight
    // -------------------------------------------------------

    public void HighlightCell(Vector3Int cell)
    {
        scene.IsCenteringCell = true;
        scene.hoverHighlight.SetActive(true);
        scene.hoverHighlight.transform.position = scene.movableTilemap.GetCellCenterWorld(cell);
    }

    // Inspect panel — status effect variant (reuses the skill inspect fields)
    public void ShowEffectInspect(ClientActiveEffectBase effect, ActiveEffectView view, UnitData unit)
    {
        int remaining = view.RemainingAt(session.Timeline.currentInstant);

        scene.InspectPanel.SetActive(true);
        scene.SkillName.text = string.IsNullOrEmpty(effect.statusName) ? effect.name : effect.statusName;
        scene.EffectType.text = effect.isDebuff ? "Debuff" : "Buff";
        scene.SkillDescription.text = effect.GetDescription(unit, scene.effectRegistry);
        scene.SkillCost.text = view.IsPermanent ? "Permanent" : $"{remaining} instant{(remaining == 1 ? "" : "s")} left";
        scene.StepMultiplier.text = "";
        scene.SkillUsageText.text = "";
    }

    // Inspect panel
    public void ShowInspectPanel(bool isShown, SkillDefinition skill = null)
    {
        if (!isShown || skill == null)
        {
            scene.InspectPanel.SetActive(false);
            return;
        }

        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        if (unit == null) return;
        SkillUsageData[] usageCopy = unit.SkillUsages.Clone() as SkillUsageData[];

        int index = -1;
        for (int i = 0; i < usageCopy.Length; i++)
        {
            if (usageCopy[i].SkillId == skill.skillId)
            {
                index = i;
                break;
            }
        }

        scene.InspectPanel.SetActive(true);
        scene.SkillName.text = skill.skillName;
        scene.EffectType.text = skill.effectIds.Length > 0 ? scene.effectRegistry.Get(skill.effectIds[0]).InstantType.ToString() : "";
        scene.SkillDescription.text = skill.description + " => ";
        foreach (var effectId in skill.effectIds)
        {
            ClientActiveEffectBase effect = scene.effectRegistry.Get(effectId);
            scene.SkillDescription.text += " " + effect.GetDescription(session.GetUnitDataById(session.selectedUnitId), scene.effectRegistry);
        }
        scene.SkillCost.text = Loc.Format(LocTables.ClientMatch, LocKeys.ClientMatch.SpCostFormat, skill.skillPointCost);
        scene.StepMultiplier.text = Loc.Format(
            LocTables.ClientMatch,
            LocKeys.ClientMatch.StepCostFormat,
            skill.stepCostMultiplier * unit.CurrentStepBase,
            skill.stepCostMultiplier);

        string unlimited = Loc.Get(LocTables.ClientMatch, LocKeys.ClientMatch.Unlimited);
        string totalLimit = skill.useLimitTotal > 0 ? usageCopy[index].UsageTotal + "/" + skill.useLimitTotal.ToString() : unlimited;
        string instantLimit = skill.useLimitPerInstant < 0 ? unlimited : (index < 0 ? "0/" + skill.useLimitPerInstant : usageCopy[index].UsageThisInstant + "/" + skill.useLimitPerInstant);
        scene.SkillUsageText.text = Loc.Format(LocTables.ClientMatch, LocKeys.ClientMatch.SkillUsageFormat, instantLimit, totalLimit);
    }

    // -------------------------------------------------------
    // Button Visibility
    // -------------------------------------------------------

    public void ShowWaitButton(bool isShown)
    {
        waitButtonLayer.SetActive(session.IsMyTurn() && isShown && scene.clientInteractionSystem.decisionSpamRoutine == null);
    }

    public void ShowCancelButton(bool isShown)
    {
        cancelButtonLayer.SetActive(session.IsMyTurn() && isShown);
    }

    public Sprite noSkillIcon;
    [SerializeField] private GameObject skillIndicatorBottomPrefab;

    GameObject bottomSkillIndicator;

    public void ShowActionMenu(bool isShown)
    {
        if (isShown)
        {
            ActionMenuUI.SetActive(true);
            UnitData unit = session.GetUnitDataById(session.selectedUnitId);

            if (ActionMenuUI != null)
            {
                foreach (SkillSlotUI slot in ActionMenuUI.GetComponentsInChildren<SkillSlotUI>(true))
                    slot.RefreshIcon();
            }

            CurrentUnitInfo.text = "Name: " + scene.unitPrefabRegistry.GetName(unit.UId)
            + "\n HP: " + unit.CurrentHP.ToString() + " / " + unit.MaxHP.ToString()
            + "\n SP: " + SkillPointToPlus(unit.CurrentSkillPoint, unit.MaxSkillPoint)
            + "\n BaseStep: " + unit.CurrentStepBase.ToString() + " => NextStep: " + unit.NextStep.ToString();

            if (unit.CurrentSkillPoint == unit.MaxSkillPoint)
            {
                CurrentUnitSpInfo.text = "";
                SpCooldown.SetActive(false);
            }
            else
            {
                int regen = session.matchConfig.conseRegenCap - unit.ConsecutiveRegenInstants;
                Debug.Log($"regen: {regen} conseRegenCap: {session.matchConfig.conseRegenCap} ConsecutiveRegenInstants: {unit.ConsecutiveRegenInstants}");
                CurrentUnitSpInfo.text = regen.ToString();
                SpCooldown.SetActive(true);
            }
        }
        else
        {
            ActionMenuUI.SetActive(false);
            HideBottomSkillIndicator();
        }
    }

    void RefreshBottomSkillIndicator()
    {
        if (skillIndicatorBottomPrefab == null || ActionMenuUI == null || !ActionMenuUI.activeInHierarchy || session.currentSkillId <= 0)
        {
            HideBottomSkillIndicator();
            return;
        }

        SkillSlotUI match = null;
        foreach (SkillSlotUI slot in ActionMenuUI.GetComponentsInChildren<SkillSlotUI>(true))
        {
            if (slot.BoundSkillId == session.currentSkillId)
            {
                match = slot;
                break;
            }
        }

        if (match == null)
        {
            HideBottomSkillIndicator();
            return;
        }

        Transform skillRoot = match.transform.parent != null ? match.transform.parent : match.transform;
        RectTransform frame = FindFrame(skillRoot);

        if (bottomSkillIndicator == null)
            bottomSkillIndicator = Instantiate(skillIndicatorBottomPrefab, skillRoot);
        else if (bottomSkillIndicator.transform.parent != skillRoot)
            bottomSkillIndicator.transform.SetParent(skillRoot, false);

        var rect = bottomSkillIndicator.GetComponent<RectTransform>();
        if (rect != null && frame != null)
        {
            rect.anchorMin = frame.anchorMin;
            rect.anchorMax = frame.anchorMax;
            rect.pivot = frame.pivot;
            rect.anchoredPosition = frame.anchoredPosition;
            rect.localRotation = frame.localRotation;
            rect.localScale = frame.localScale;
            rect.sizeDelta = new Vector2(
                frame.sizeDelta.x * (1392f / 1062f),
                frame.sizeDelta.y * (1350f / 1066f));
        }

        var ring = bottomSkillIndicator.GetComponent<Image>();
        if (ring != null)
            ring.preserveAspect = false;

        Color ringColor = new Color(0f, 1f, 1f, 1f);
        foreach (var graphic in bottomSkillIndicator.GetComponentsInChildren<Graphic>(true))
        {
            graphic.color = ringColor;
            graphic.raycastTarget = false;
        }

        bottomSkillIndicator.transform.SetAsLastSibling();
        bottomSkillIndicator.SetActive(true);
    }

    static RectTransform FindFrame(Transform skillRoot)
    {
        for (int i = 0; i < skillRoot.childCount; i++)
        {
            Transform child = skillRoot.GetChild(i);
            if (child.name.StartsWith("Frame_for"))
                return child as RectTransform;
        }
        return null;
    }

    void HideBottomSkillIndicator()
    {
        if (bottomSkillIndicator != null)
            bottomSkillIndicator.SetActive(false);
    }

    public string SkillPointToPlus(int sp, int maxSp)
    {
        string result = "";
        for (int i = 0; i < maxSp; i++)
        {
            if (i < sp)
                result += "+";
            else
                result += "_";
        }
        return result;
    }

    public void ShowConfirmButton(bool isShown)
    {
        bool show = session.IsMyTurn() && isShown;
        confirmButtonCanvasGroup.alpha = show ? 1f : 0f;
        confirmButtonCanvasGroup.interactable = show;
        confirmButtonCanvasGroup.blocksRaycasts = show;
    }

    //-------------------------------------------------------
    //CommandLogs display
    //_______________________________________________________
    private string[] prevLogs = new string[0];
    private readonly Dictionary<int, string> _unitNameCache = new Dictionary<int, string>();

    private string ResolveUnitDisplayName(int uId)
    {
        if (session?.units != null)
        {
            for (int i = 0; i < session.units.Count; i++)
            {
                if (session.units[i].UId == uId)
                {
                    string liveName = scene?.unitPrefabRegistry != null
                        ? scene.unitPrefabRegistry.GetName(uId)
                        : null;
                    if (!string.IsNullOrEmpty(liveName))
                    {
                        _unitNameCache[uId] = liveName;
                        return liveName;
                    }
                }
            }
        }

        if (_unitNameCache.TryGetValue(uId, out string cachedName) && !string.IsNullOrEmpty(cachedName))
            return cachedName;

        string registryName = scene?.unitPrefabRegistry != null
            ? scene.unitPrefabRegistry.GetName(uId)
            : null;
        if (!string.IsNullOrEmpty(registryName))
        {
            _unitNameCache[uId] = registryName;
            return registryName;
        }

        return $"Unit {uId}";
    }

    private void ProcessAura(TimelineData timeline)
    {
        if (timeline.timelinelog == null || timeline.timelinelog.Length == 0)
        {
            Debug.LogWarning("[ProcessAura] timelinelog is null or empty.");
            return;
        }

        foreach (ClientUnit clientUnit in scene.spawnedUnits)
            if (clientUnit.UnitAura != null) clientUnit.UnitAura.SetActive(false);

        // This instant's queued attacks have already landed: the log still lists them, but nobody is waiting to strike
        if (session.DelayedResolvedInstant == timeline.currentInstant) return;
        session.DelayedResolvedInstant = -1;

        for (int i = timeline.timelinelog.Length - 1; i >= 0; i--)
        {
            string log = timeline.timelinelog[i];
            Debug.Log($"[ProcessAura] log[{i}]: {log}");

            if (log.Contains("paused"))
            {
                Debug.Log($"[ProcessAura] Hit paused at [{i}], stopping.");
                return;
            }

            if (!log.Contains("SID")) continue;

            int searchFrom = 0;
            int unitId = -1;
            int skillId = -1;

            while (searchFrom < log.Length)
            {
                int linkStart = log.IndexOf("\"ID ", searchFrom);
                if (linkStart < 0) break;

                int linkEnd = log.IndexOf('"', linkStart + 1);
                if (linkEnd < 0) break;

                string linkContent = log.Substring(linkStart + 1, linkEnd - linkStart - 1);
                Debug.Log($"[ProcessAura] linkContent: '{linkContent}'");

                if (linkContent.Contains("SID"))
                {
                    string[] parts = linkContent.Split(' ');
                    if (parts.Length >= 4 &&
                        int.TryParse(parts[1], out unitId) &&
                        int.TryParse(parts[3], out skillId))
                    {
                        Debug.Log($"[ProcessAura] Parsed unitId={unitId} skillId={skillId}");
                        break;
                    }
                    else
                        Debug.LogWarning($"[ProcessAura] Failed to parse from '{linkContent}' parts={parts.Length}");
                }

                searchFrom = linkEnd + 1;
            }

            if (unitId < 0 || skillId < 0)
            {
                Debug.LogWarning($"[ProcessAura] Could not parse unitId/skillId from log: {log}");
                continue;
            }

            var skill = scene.skillLibrary.Get(skillId);
            if (skill == null)
            {
                Debug.LogWarning($"[ProcessAura] Skill {skillId} not found.");
                continue;
            }

            bool hasNonInstant = false;
            foreach (var eId in skill.effectIds)
            {
                var effect = scene.effectRegistry.Get(eId);
                if (effect != null && effect.InstantType == InstantType.NonInstant)
                {
                    hasNonInstant = true;
                    break;
                }
            }

            Debug.Log($"[ProcessAura] skillId={skillId} hasNonInstant={hasNonInstant}");

            if (!hasNonInstant) continue;

            var clientUnit = scene.GetSceneUnitById(unitId);
            if (clientUnit == null)
            {
                Debug.LogWarning($"[ProcessAura] ClientUnit {unitId} not found in scene.");
                continue;
            }

            Debug.Log($"[ProcessAura] Activating aura for unit {unitId}.");
            clientUnit.UnitAura?.SetActive(true);
        }
    }

    public IEnumerator ApplyLogs(TimelineData timeline, int fromInstant = -1)
    {
        int myTeam = session.GetMyTeam();

        if (session?.units != null && scene?.unitPrefabRegistry != null)
        {
            foreach (var unit in session.units)
            {
                string name = scene.unitPrefabRegistry.GetName(unit.UId);
                if (!string.IsNullOrEmpty(name))
                    _unitNameCache[unit.UId] = name;
            }
        }

        for (int i = 0; i < scene.CommandLogs.Length; i++)
        {
            if (i < timeline.timelinelog.Length)
            {
                string log = timeline.timelinelog[i];
                if (myTeam != -1)
                {
                    log = log.Replace($"Team {myTeam} —", "[Your team]");
                    log = log.Replace($"Team {1 - myTeam} —", "[Enemy team]");
                }

                // Replace all "Unit {uId}" tokens using live units first, then _unitNameCache / registry
                // so defeated units removed from session.units never fall back to raw "Unit 3".
                log = System.Text.RegularExpressions.Regex.Replace(
                    log,
                    @"\bUnit (\d+)\b",
                    m => int.TryParse(m.Groups[1].Value, out int parsedUId)
                        ? ResolveUnitDisplayName(parsedUId)
                        : m.Value);

                scene.CommandLogs[i].text = log;
            }
            else
            {
                scene.CommandLogs[i].text = "";
            }
        }

        ProcessAura(timeline);
        bool logsChanged = prevLogs.Length != timeline.timelinelog.Length;
        if (!logsChanged)
        {
            for (int i = 0; i < Mathf.Min(prevLogs.Length, timeline.timelinelog.Length); i++)
            {
                if (!prevLogs[i].Equals(timeline.timelinelog[i]))
                {
                    logsChanged = true;
                }
            }
        }
        string lastLog = timeline.timelinelog.Length > 0 ? timeline.timelinelog[timeline.timelinelog.Length - 1] : "";
        Debug.Log($"[ClientVisualController] last log: {lastLog} Losgs changed: {logsChanged}");
        if (!logsChanged)
        {
            yield break; // no change in logs, skip rest of the sequence
        }

        prevLogs = timeline.timelinelog.Clone() as string[];

        Debug.Log($"Logs changed, checking for state changes...You ended? {session.GetOwnedTeamData().isInstantEnded} Enemy ended? {session.GetEnemyTeamData().isInstantEnded}");

        if (lastLog.Contains("paused"))
        {
            Debug.Log($"Timeline paused, playing eye sequence (time flowed {fromInstant} → {timeline.currentInstant})");
            string turnLabel = session.IsMyTurn()
                ? Loc.Get(LocTables.ClientMatch, LocKeys.ClientMatch.YourTurn)
                : Loc.Get(LocTables.ClientMatch, LocKeys.ClientMatch.EnemyTurn);
            yield return scene.eyesCanvasUI.PlayEyeSequence(!session.GetOwnedTeamData().isInstantEnded, !session.GetEnemyTeamData().isInstantEnded, session.IsMyTurn(),
                myInstantStatus, enemyInstantStatus, fromInstant, timeline.currentInstant, turnLabel, OnClockTick);
        }
        else
        {
            int commandedTeam = ExtractTeamFromLog(lastLog);
            if (session.GetTeamDataById(commandedTeam)?.isInstantEnded == true)
            {
                // Mid-instant: only the small top eye blinks — the full-screen eye is reserved for a new paused instant
                Debug.Log($"Instant ended for team {commandedTeam}, blinking small eye. My team: {session.GetMyTeam()}");
                if (commandedTeam == session.GetMyTeam())
                    yield return myInstantStatus.Blink(!session.GetOwnedTeamData().isInstantEnded);
                else
                    yield return enemyInstantStatus.Blink(!session.GetEnemyTeamData().isInstantEnded);
            }

        }
    }

    // The board keeps time with the big clock
    private void OnClockTick(int instantsLeft)
    {
        session.InstantsLeftToFlow = instantsLeft;
        foreach (ClientUnit unit in scene.spawnedUnits)
        {
            unit.UpdateStepUI();
            unit.UpdateBars();
        }
        if (instantsLeft == 0) UpdateReadyUnitBar();
    }

    public IEnumerator ShowCommandLog(bool isShow)
    {
        if (isShow)
            leftCommandLogAnimator.Play("ScrollDown", 0, 0f);
        else
            leftCommandLogAnimator.Play("ScrollUp", 0, 0f);
        if (isShow)
            yield return new WaitForSeconds(0.35f);
        foreach (var log in scene.CommandLogs)
        {
            log.gameObject?.SetActive(isShow);
        }
        scene.clientInteractionSystem.isScrolling = false;
    }

    private int ExtractTeamFromLog(string log)
    {
        if (log.StartsWith("Team 0"))
            return 0;
        if (log.StartsWith("Team 1"))
            return 1;
        return -1;
    }

    // -------------------------------------------------------
    // UI Loop — data only, dumb updates every tick
    // -------------------------------------------------------

    public void StartUILoop()
    {
        _unitNameCache.Clear();
        if (session?.units != null && scene?.unitPrefabRegistry != null)
        {
            foreach (var unit in session.units)
            {
                string name = scene.unitPrefabRegistry.GetName(unit.UId);
                if (!string.IsNullOrEmpty(name))
                    _unitNameCache[unit.UId] = name;
            }
        }
        StartCoroutine(UILoop());
    }

    private bool turnFlip = false;
    private int lastOvertimeTickSecond = -1;

    IEnumerator UILoop()
    {
        while (true)
        {
            if (instantCounterText != null)
                instantCounterText.text = $"{session.Timeline.currentInstant - session.InstantsLeftToFlow}/{session.Timeline.maxInstant}";

            // Status text
            if (instantStatusText != null)
            {
                if (!session.Timeline.isPaused)
                    instantStatusText.text = Loc.Get(LocTables.ClientMatch, LocKeys.ClientMatch.TimeFlowing);
                else if (session.LastResolve.HasResolve && session.SyncState != SyncStateValue.Idle)
                    instantStatusText.text = Loc.Get(LocTables.ClientMatch, LocKeys.ClientMatch.Resolving);
                else
                    instantStatusText.text = session.IsMyTurn()
                        ? Loc.Get(LocTables.ClientMatch, LocKeys.ClientMatch.YourTurn)
                        : Loc.Get(LocTables.ClientMatch, LocKeys.ClientMatch.EnemyTurn);
            }

            // Turn flip — update button visibility on turn change
            bool isMyTurn = session.IsMyTurn();

            // ── Timebars ──────────────────────────────────────────────────────
            // Chỉ hiện timebar của bên đang đến lượt, ẩn bên còn lại.
            // Mỗi bên có 2 bar: normalBar (xanh, khi waitDur > 0)
            //                   overtimeBar (đỏ, khi waitDur == 0)

            var timerBar        = isMyTurn ? myTimerBar        : enemyTimerBar;
            var overtimeBar     = isMyTurn ? myOvertimeBar     : enemyOvertimeBar;
            var otherTimerBar   = isMyTurn ? enemyTimerBar     : myTimerBar;
            var otherOvertimeBar= isMyTurn ? enemyOvertimeBar  : myOvertimeBar;

            bool isInOvertime = session.waitDur <= 0;

            // Bar của người đang đến lượt
            if (timerBar != null)
            {
                timerBar.enabled    = !isInOvertime;
                timerBar.fillAmount = !isInOvertime && session.maxWaitDur > 0
                    ? (float)session.waitDur / session.maxWaitDur
                    : 0f;
            }
            if (overtimeBar != null)
            {
                overtimeBar.enabled    = isInOvertime;
                overtimeBar.fillAmount = isInOvertime && session.maxOvertimeDur > 0
                    ? (float)session.overtimeDur / session.maxOvertimeDur
                    : 0f;
            }

            if (isMyTurn && isInOvertime && session.Timeline.isPaused && session.SyncState == SyncStateValue.Idle
                && session.overtimeDur > 0 && session.overtimeDur <= 5)
            {
                if (lastOvertimeTickSecond != session.overtimeDur)
                {
                    lastOvertimeTickSecond = session.overtimeDur;
                    if (AudioManager.Instance != null)
                        AudioManager.Instance.PlayCombat(CombatSfxType.OvertimeTick);
                }
            }
            else if (!isInOvertime || !isMyTurn)
            {
                lastOvertimeTickSecond = -1;
            }

            // Bar của người không đến lượt — ẩn cả 2
            if (otherTimerBar    != null) { otherTimerBar.enabled    = false; otherTimerBar.fillAmount    = 0f; }
            if (otherOvertimeBar != null) { otherOvertimeBar.enabled = false; otherOvertimeBar.fillAmount = 0f; }

            if (turnFlip != isMyTurn)
            {
                UpdateVisualOnStateChange();
                turnFlip = isMyTurn;
            }

            // Range + shadow — redraw every tick if unit selected
            if (scene?.clientInteractionSystem?.stateMachine?.currentState is UnitSelectedState)
            {
                // Update confirm button based on target lock
                // RedrawRange();
                if (session.isTargetLocked)
                {
                    Vector3Int x = session.CurrentTargetableCells.Find(cell => cell.x == session.currentPreviewCell.x && cell.y == session.currentPreviewCell.y);
                    ShowConfirmButton(x.z == 1 && session.isUnitReady(session.selectedUnitId));
                }
                else
                {
                    ShowConfirmButton(false);
                }

            }

            yield return new WaitForSeconds(0.1f);
        }
    }
}