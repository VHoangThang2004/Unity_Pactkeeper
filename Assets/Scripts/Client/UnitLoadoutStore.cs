using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// The player's units with their options and equipment, loaded once. Equipping changes them at once and saves in the background,
/// one change after the other; a change the backend refuses is taken back with a notice. Used by the unit config screen and battle prep.
/// </summary>
public class UnitLoadoutStore
{
    public readonly UnitConfigModel data = new();

    /// <summary>After every change: one made here, a refused one taken back, and the backend's real state loaded again.</summary>
    public event Action Changed;

    public bool Saving { get; private set; }

    private readonly MonoBehaviour host; // runs the coroutines
    private readonly BackendConfig backend;
    private readonly Queue<Save> saves = new();

    private struct Save { public string path, body, before; }
    [Serializable] private class Items<T> { public T[] items; } // JsonUtility can't read a bare list
    [Serializable] private class SkillBody { public int skillId; }
    [Serializable] private class WeaponBody { public string ownedWeaponId; }
    [Serializable] private class TrinketBody { public string ownedTrinketId; }

    public UnitLoadoutStore(MonoBehaviour host, BackendConfig backend)
    {
        this.host = host;
        this.backend = backend;
    }

    /// <summary>One unit lent by a story battle: read only, nothing goes to the backend.</summary>
    public static UnitLoadoutStore Lent(UnitData u, string id)
    {
        var store = new UnitLoadoutStore(null, null) { ReadOnly = true };
        int classId = u.UId; // the first class of every unit has the unit's own number
        store.data.unitDefinitions = new[] { new UnitDefinitionDto { uId = u.UId, passiveSkillId = u.PassiveSkillId, statsByGrade = new[] { new UnitDefinitionStatsDto { maxHP = u.MaxHP, maxSkillPoint = u.MaxSkillPoint, speed = u.Speed, damageMultiplier = u.DamageMultiplier, damageReduction = u.DamageReduction } } } };
        store.data.classDefinitions = new[] { new ClassDefinitionDto { classId = classId, movementSkillId = u.MovementSkillId, classSkillId = u.ClassSkillId } };
        store.data.weaponDefinitions = new[] { new WeaponDefinitionDto { classId = classId, skillId = u.WeaponSkillId } };
        store.data.ownedWeapons = new[] { new OwnedWeaponDto { ownedWeaponId = "lent" } };
        store.data.SetUnits(new[] { new OwnedUnitDto { ownedUnitId = id, unitDefinitionUId = u.UId, unlockedClassIds = new[] { classId },
            equippedMovementSkillId = u.MovementSkillId, equippedClassSkillId = u.ClassSkillId, equippedOwnedWeaponId = "lent", equippedOwnedTrinketId = "" } });
        return store;
    }

    public bool ReadOnly { get; private set; }

    public IEnumerator Load(Action<bool> done)
    {
        string[] paths = { "PlayerProfile", "UnitDefinition", "ClassDefinition", "WeaponDefinition", "TrinketDefinition" };
        UnityWebRequest[] requests = Array.ConvertAll(paths, path => Request("GET", path, null));
        foreach (var r in requests) r.SendWebRequest();
        foreach (var r in requests)
            while (!r.isDone) yield return null;

        bool ok = Array.TrueForAll(requests, r => r.result == UnityWebRequest.Result.Success);
        if (ok && saves.Count == 0) // a change made meanwhile is newer than these answers
        {
            data.unitDefinitions = ParseList<UnitDefinitionDto>(requests[1]);
            data.classDefinitions = ParseList<ClassDefinitionDto>(requests[2]);
            data.weaponDefinitions = ParseList<WeaponDefinitionDto>(requests[3]);
            data.trinketDefinitions = ParseList<TrinketDefinitionDto>(requests[4]);
            data.SetProfile(JsonUtility.FromJson<PlayerProfileResponse>(requests[0].downloadHandler.text));
        }
        for (int i = 0; i < requests.Length; i++)
        {
            if (requests[i].result != UnityWebRequest.Result.Success) Debug.LogError($"[UnitLoadoutStore] GET {paths[i]}: {requests[i].error}");
            requests[i].Dispose();
        }
        done(ok);
    }

    /// <param name="option">Null = empty the slot.</param>
    public void Equip(OwnedUnitDto unit, UnitSlot slot, UnitOption option)
    {
        string before = data.Snapshot();
        data.Equip(unit, slot, option);
        string path = slot switch { UnitSlot.Movement => "movement-skill", UnitSlot.ClassSkill => "class-skill", UnitSlot.Weapon => "weapon", _ => "trinket" };
        string body = JsonUtility.ToJson(slot switch
        {
            UnitSlot.Weapon => new WeaponBody { ownedWeaponId = option?.id ?? "" },
            UnitSlot.Trinket => new TrinketBody { ownedTrinketId = option?.id ?? "" },
            _ => (object)new SkillBody { skillId = option?.skillId ?? -1 }
        });
        saves.Enqueue(new Save { path = $"PlayerProfile/unit/{unit.ownedUnitId}/{path}", body = body, before = before });
        Changed?.Invoke();
        if (!Saving) host.StartCoroutine(SaveAll());
    }

    private IEnumerator SaveAll()
    {
        Saving = true;
        while (saves.Count > 0)
        {
            Save save = saves.Peek();
            using UnityWebRequest request = Request("PATCH", save.path, save.body);
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
            {
                saves.Dequeue();
                continue;
            }

            // Take back this change and those made on top of it, then ask the backend how things really are
            Debug.LogError($"[UnitLoadoutStore] PATCH {save.path}: {request.error} {request.downloadHandler.text}");
            saves.Clear();
            data.Restore(save.before);
            Changed?.Invoke();
            CombatActionNoticeUI.Show("Not saved. Your last change was taken back");
            yield return Load(_ => { });
            Changed?.Invoke();
        }
        Saving = false;
    }

    private static T[] ParseList<T>(UnityWebRequest answer) =>
        JsonUtility.FromJson<Items<T>>("{\"items\":" + answer.downloadHandler.text + "}").items ?? new T[0];

    private UnityWebRequest Request(string method, string path, string body)
    {
        var request = new UnityWebRequest($"{backend.backendUrl}/api/{path}", method) { downloadHandler = new DownloadHandlerBuffer(), timeout = 15 };
        if (body != null)
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.SetRequestHeader("Content-Type", "application/json");
        }
        backend.SetHeaders(request, PlayerSession.Token);
        return request;
    }
}
