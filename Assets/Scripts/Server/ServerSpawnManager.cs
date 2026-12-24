using UnityEngine;
using System.Collections.Generic;
public class ServerSpawnManager : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private ServerController controller;
    [SerializeField] private ServerMatchSession session;
    [SerializeField] private SpeedConfig speedConfig;
    public SpeedConfig SpeedConfig => speedConfig;

    private bool suppressSpawnRpcs = true;
    private int nextUnitId = 1;

    public bool spawnAll()
    {
        if (!SpawnTeam(0)) return false;
        if (!SpawnTeam(1)) return false;
        // UnitRecalculator.RecalculateAll(session);
        suppressSpawnRpcs = false;
        return true;
    }

    public bool SpawnAllForTutorialReset()
    {
        bool prevSuppress = suppressSpawnRpcs;
        suppressSpawnRpcs = true;
        bool ok = SpawnTeam(0) && SpawnTeam(1);
        suppressSpawnRpcs = prevSuppress;
        return ok;
    }


    public bool SpawnTeam(int teamId)
    {
        var loadout = session.GetTeamLoadoutDataByTeamId(teamId);
        if (loadout == null)
        {
            Debug.LogError($"[SpawnManager] No loadout for team {teamId}!");
            return false;
        }

        // Units placed during formation prep keep their chosen spawn index; the rest fill free indices in order
        session.PrepPlacements.TryGetValue(teamId, out var placement);
        var taken = placement != null ? new HashSet<int>(placement.Values) : new HashSet<int>();

        int spawnPointer = 0;
        foreach (var unitLoadout in loadout.Units)
        {
            if (placement == null || !placement.TryGetValue(unitLoadout.UId, out int spawnIndex))
            {
                while (taken.Contains(spawnPointer)) spawnPointer++;
                spawnIndex = spawnPointer++;
            }
            Vector2Int spawnPoint = session.MapAsset.GetSpawn(teamId, spawnIndex);
            SpawnUnit(teamId, unitLoadout, spawnPoint.x, spawnPoint.y);
        }

        // Spawn any server-only Tutorial Pause Ghosts configured on the StoryEncounterConfig
        if (teamId == 0)
        {
            var encounter = session.GetStoryEncounter();
            if (encounter?.ghostInitialSteps != null && encounter.ghostInitialSteps.Count > 0)
            {
                for (int i = 0; i < encounter.ghostInitialSteps.Count; i++)
                    SpawnGhostUnit(0, encounter.ghostInitialSteps[i]);
            }
        }

        return true;
    }

    /// <summary>
    /// Spawns an invisible server-only Ghost unit with a fixed starting step so the server's native
    /// UpdateReadyQueue() automatically pauses once when that Ghost reaches 0 Steps.
    /// Placed off-board at (-999, -999, 0); ClientSpawner and ReadyQueue filter out UnitData.GhostUId (-999).
    /// </summary>
    public UnitData SpawnGhostUnit(int teamNumber, int initialStep)
    {
        TeamData team = session.GetTeamDataByTeamId(teamNumber);
        if (team == null)
        {
            Debug.LogError($"[SpawnManager] SpawnGhostUnit: Team {teamNumber} not found!");
            return null;
        }

        var ghost = new UnitData
        {
            Id = nextUnitId++,
            UId = UnitData.GhostUId,
            CurrentCell = new Vector3Int(-999, -999, 0),
            CurrentHP = 1,
            MaxHP = 1,
            BaseMaxHP = 1,
            CurrentStep = Mathf.Max(0, initialStep),
            StepAlt = false,
            CurrentStepBase = 9999,
            Speed = 100,
            BaseSpeed = 100,
            MaxSkillPoint = 0,
            BaseMaxSkillPoint = 0,
            CurrentSkillPoint = 0,
            DamageMultiplier = 100,
            BaseDamageMultiplier = 100,
            DamageReduction = 0,
            BaseDamageReduction = 0,
            MovementSkillId = -1,
            WeaponSkillId = -1,
            ClassSkillId = -1,
            TrinketSkillId = -1,
            PassiveSkillId = -1,
        };

        team.unitIds.Add(ghost.Id);
        session.units.Add(ghost);
        Debug.Log($"[SpawnManager] Spawned Pause Ghost Id={ghost.Id} team={teamNumber} initialStep={ghost.CurrentStep}");
        return ghost;
    }

    public UnitData SpawnUnit(int teamNumber, PlayerUnitLoadout loadout, int worldX, int worldY)
    {
        TeamData team = session.GetTeamDataByTeamId(teamNumber);
        if (team == null)
        {
            Debug.LogError($"[SpawnManager] SpawnUnit: Team {teamNumber} not found!");
            return null;
        }

        if (!session.Map.IsWalkable(worldX, worldY))
        {
            Debug.LogError($"[SpawnManager] SpawnUnit: Cell ({worldX},{worldY}) is not walkable!");
            return null;
        }

        Vector2Int stepRange = speedConfig.GetStepRange(loadout.Speed);
        int startingStep = loadout.InitialStepOverride >= 0 ? loadout.InitialStepOverride : stepRange.x;
        int startingStepBase = startingStep > 100 ? startingStep : stepRange.y;
        int startingHP = loadout.CurrentHP > 0 ? Mathf.Min(loadout.CurrentHP, loadout.MaxHP) : loadout.MaxHP;
        int startingSP = Mathf.Clamp(loadout.CurrentSkillPoint, 0, loadout.MaxSkillPoint);

        var unit = new UnitData
        {
            Id = nextUnitId++,
            UId = loadout.UId,
            CurrentCell = new Vector3Int(worldX, worldY, 0),
            CurrentHP = startingHP,
            CurrentStep = startingStep,
            StepAlt = true,
            CurrentStepBase = startingStepBase,
            Speed = loadout.Speed,
            MaxHP = loadout.MaxHP,
            MaxSkillPoint = loadout.MaxSkillPoint,
            CurrentSkillPoint = startingSP,
            DamageMultiplier = loadout.DamageMultiplier,
            DamageReduction = loadout.DamageReduction,
            BaseSpeed = loadout.Speed,
            BaseMaxHP = loadout.MaxHP,
            BaseMaxSkillPoint = loadout.MaxSkillPoint,
            BaseDamageMultiplier = loadout.DamageMultiplier,
            BaseDamageReduction = loadout.DamageReduction,
            MovementSkillId = loadout.MovementSkillId,
            WeaponSkillId = loadout.WeaponSkillId,
            ClassSkillId = loadout.ClassSkillId,
            TrinketSkillId = loadout.TrinketSkillId,
            PassiveSkillId = loadout.PassiveSkillId,
        };

        team.unitIds.Add(unit.Id);
        session.units.Add(unit);
        session.ApplyUniquePassive(unit); // covers match start and mid-match tutorial spawns

        if (!suppressSpawnRpcs)
            controller.bridge.SpawnUnitClientRpc(unit);

        Debug.Log($"[SpawnManager] Spawned unit Id={unit.Id} uId={loadout.UId} team={teamNumber} speed={loadout.Speed} step={unit.CurrentStep} at ({worldX},{worldY})");
        return unit;
    }

    // -------------------------------------------------------
    // Skill Pattern Init + Recalculate
    // -------------------------------------------------------

}