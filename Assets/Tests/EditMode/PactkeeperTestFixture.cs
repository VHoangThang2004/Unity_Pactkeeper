using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Shared EditMode fixture factory that wires real Pactkeeper ScriptableObject registries
/// (SkillLibrary, ServerEffectRegistry, ClientEffectRegistry, MapRegistry, StoryEncounterRegistry)
/// into isolated in-memory ServerMatchSession / ClientMatchSession instances without any Backend API dependency.
/// </summary>
public static class PactkeeperTestFixture
{
    public const string MapRegistryPath            = "Assets/Data/Shared/Maps/MapRegistry.asset";
    public const string SkillLibraryPath           = "Assets/Data/Shared/Skills/SkillLibrary.asset";
    public const string ServerEffectRegistryPath   = "Assets/Data/Server/Effects/ServerEffectRegistry.asset";
    public const string ClientEffectRegistryPath   = "Assets/Data/Client/Effects/ClientEffectRegistry.asset";
    public const string StoryEncounterRegistryPath = "Assets/Data/Server/Story/StoryEncounterRegistry.asset";
    public const string SpeedConfigPath            = "Assets/Data/Server/SpeedConfig_PVP_Patch1.asset";
    public const string UnitPrefabRegistryPath     = "Assets/Data/Client/Units/UnitPrefabRegistry.asset";
    public const string WeaponRegistryPath         = "Assets/Data/Client/WeaponDefinitionRegistry.asset";
    public const string TrinketRegistryPath        = "Assets/Data/Client/TrinketDefinitionRegistry.asset";

    public static T LoadAsset<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

    public static GridMapAsset CreateWalkableMapAsset(int width = 9, int height = 7, int originX = -4, int originY = -3)
    {
        var asset = ScriptableObject.CreateInstance<GridMapAsset>();
        asset.width = width;
        asset.height = height;
        asset.originX = originX;
        asset.originY = originY;
        asset.walkable = new bool[width * height];
        for (int i = 0; i < asset.walkable.Length; i++)
            asset.walkable[i] = true;
        return asset;
    }

    public static ServerMatchSession CreateHeadlessServerSession(
        out GameObject hostGo,
        out GridMapAsset mapAsset,
        List<UnitData> units,
        List<int> team0UnitIds,
        List<int> team1UnitIds)
    {
        hostGo = new GameObject("TestServerSession");
        var session = hostGo.AddComponent<ServerMatchSession>();
        session.skillLibrary = LoadAsset<SkillLibrary>(SkillLibraryPath);
        session.skillLibrary.Init();
        session.effectRegistry = LoadAsset<ServerEffectRegistry>(ServerEffectRegistryPath);
        session.effectRegistry.Init();

        mapAsset = CreateWalkableMapAsset();
        var grid = new GridMap();
        grid.Init(mapAsset);

        // Wire private Map property & teams list cleanly for isolated server-logic testing
        var mapProp = typeof(ServerMatchSession).GetProperty("Map", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        mapProp?.SetValue(session, grid);

        var teamsField = typeof(ServerMatchSession).GetField("teams", BindingFlags.Instance | BindingFlags.NonPublic);
        teamsField?.SetValue(session, new List<TeamData>
        {
            new TeamData { teamId = 0, clientId = 0, unitIds = new List<int>(team0UnitIds) },
            new TeamData { teamId = 1, clientId = 1, unitIds = new List<int>(team1UnitIds) }
        });

        session.units = units;
        session.CurrentInstant = 1;
        return session;
    }

    public static UnitData CreateUnit(
        int id,
        int uId,
        Vector3Int cell,
        int hp = 4,
        int speed = 120,
        int sp = 3,
        int moveSkillId = 1001,
        int weaponSkillId = 2001,
        int classSkillId = 3001,
        int trinketSkillId = -1,
        int passiveSkillId = -1)
    {
        var usages = new List<SkillUsageData>();
        foreach (int sid in new[] { moveSkillId, weaponSkillId, classSkillId, trinketSkillId })
            if (sid > 0) usages.Add(new SkillUsageData { SkillId = sid, UsageThisInstant = 0, UsageTotal = 0 });

        return new UnitData
        {
            Id = id,
            UId = uId,
            CurrentCell = cell,
            BaseMaxHP = hp,
            MaxHP = hp,
            CurrentHP = hp,
            BaseSpeed = speed,
            Speed = speed,
            BaseMaxSkillPoint = sp,
            MaxSkillPoint = sp,
            CurrentSkillPoint = sp,
            BaseDamageMultiplier = 100,
            DamageMultiplier = 100,
            BaseDamageReduction = 0,
            DamageReduction = 0,
            CurrentStep = 0,
            CurrentStepBase = 9,
            MovementSkillId = moveSkillId,
            WeaponSkillId = weaponSkillId,
            ClassSkillId = classSkillId,
            TrinketSkillId = trinketSkillId,
            PassiveSkillId = passiveSkillId,
            SkillUsages = usages.ToArray(),
            SkillPatterns = new CurrentPatterns[0],
            ActiveEffects = new ActiveEffectView[0],
        };
    }

    public static void DrainPendingTriggers(ServerMatchSession session)
    {
        int guard = 0;
        while (session.PendingTriggers.Count > 0 && guard++ < 20)
        {
            var batch = new List<System.Func<ResolveResult>>(session.PendingTriggers);
            session.PendingTriggers.Clear();
            foreach (var fn in batch)
                fn?.Invoke();
        }
    }
}
