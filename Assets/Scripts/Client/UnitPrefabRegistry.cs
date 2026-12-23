using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "UnitPrefabRegistry", menuName = "SRPG/Unit Prefab Registry")]
public class UnitPrefabRegistry : ScriptableObject
{
    [System.Serializable]
    public struct Entry
    {
        public int uId;
        public string unitName;      // the character's name, shown everywhere (Vess, Osric...)
        public GameObject prefab;
        public Sprite art;           // big character picture (3:5) on the Units screen; empty = the class card is shown
        public bool isNonPlayable;   // true for NPC-only targets (e.g. Training Dummy uId=99) — excluded from UnitList/Gacha
    }

    [SerializeField] private Entry[] entries;

    private Dictionary<int, Entry> _lookup;

    public IReadOnlyList<Entry> Entries => entries;

    public bool IsNonPlayable(int uId) =>
        _lookup != null && _lookup.TryGetValue(uId, out var entry) && entry.isNonPlayable;

    public List<Entry> GetPlayableEntries()
    {
        var result = new List<Entry>();
        if (entries == null) return result;
        for (int i = 0; i < entries.Length; i++)
        {
            if (!entries[i].isNonPlayable)
                result.Add(entries[i]);
        }
        return result;
    }

    public void Init()
    {
        _lookup = new Dictionary<int, Entry>();

        foreach (var e in entries)
        {
            if (e.prefab == null)
            {
                Debug.LogWarning($"[UnitPrefabRegistry] uId {e.uId} has null prefab!");
                continue;
            }

            if (_lookup.ContainsKey(e.uId))
            {
                Debug.LogWarning($"[UnitPrefabRegistry] Duplicate uId {e.uId}!");
                continue;
            }

            _lookup[e.uId] = e;
        }

        Debug.Log($"[UnitPrefabRegistry] Loaded {_lookup.Count} prefab entries.");
    }

    public GameObject Get(int uId)
    {
        if (_lookup == null)
        {
            Debug.LogError("[UnitPrefabRegistry] Not initialized! Call Init() first.");
            return null;
        }

        if (!_lookup.TryGetValue(uId, out var entry))
        {
            Debug.LogError($"[UnitPrefabRegistry] No prefab found for uId {uId}");
            return null;
        }

        return entry.prefab;
    }

    public string GetName(int uId)
    {
        if (_lookup != null && _lookup.TryGetValue(uId, out var entry))
        {
            if (string.IsNullOrEmpty(entry.unitName))
                return $"Unit {uId}";
            return NormalizeUnitDisplayName(entry.unitName);
        }
        return $"Unit {uId}";
    }

    public Sprite GetArt(int uId) =>
        _lookup != null && _lookup.TryGetValue(uId, out var entry) ? entry.art : null;

    public static string NormalizeUnitDisplayName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return raw ?? string.Empty;

        string trimmed = raw.Trim();
        if (string.Equals(trimmed, "Assasin", System.StringComparison.OrdinalIgnoreCase))
            return trimmed == trimmed.ToUpperInvariant() ? "ASSASSIN" : "Assassin";

        return trimmed;
    }
}
