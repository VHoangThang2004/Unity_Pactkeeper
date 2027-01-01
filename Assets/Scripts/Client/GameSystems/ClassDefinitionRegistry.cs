using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ClassDefinitionRegistry", menuName = "SRPG/Class Definition Registry")]
public class ClassDefinitionRegistry : ScriptableObject
{
    [System.Serializable]
    public struct Entry
    {
        public int classId;
        public Sprite fullFrameIcon;
        public Sprite haflFrameIcon;
        public Sprite card; // class card, the back of the unit card
        public Sprite sign; // small round class sign on the unit card; empty = none
        [Tooltip("What the class decides. Passives belong to the unit, not to the class.")]
        public SkillDefinition move, attack, classSkill;
    }

    [System.Serializable]
    public struct MixedCard
    {
        public int classA;
        public int classB;
        public Sprite card;
    }

    [SerializeField] private Entry[] entries;
    [Tooltip("Cards for a unit with both classes unlocked. The order of A and B does not matter.")]
    [SerializeField] private MixedCard[] mixedCards = new MixedCard[0];
    private Dictionary<int, Sprite> _lookupFullFrames;
    private Dictionary<int, Sprite> _lookupHalfFrames;

    public void Init()
    {
        _lookupFullFrames = new Dictionary<int, Sprite>();
        _lookupHalfFrames = new Dictionary<int, Sprite>();

        foreach (var e in entries)
        {
            if (_lookupFullFrames.ContainsKey(e.classId) || _lookupHalfFrames.ContainsKey(e.classId))
            {
                Debug.LogWarning($"[TrinketDefinitionRegistry] Duplicate trinketId {e.classId}!");
                continue;
            }
            _lookupFullFrames[e.classId] = e.fullFrameIcon;
            _lookupHalfFrames[e.classId] = e.haflFrameIcon;
        }
    }

    /// <summary>
    /// The class card for what a unit has unlocked: the mixed card once both of its classes are unlocked (in any order),
    /// otherwise the card of the first class that has one. Null = no card.
    /// </summary>
    public Sprite GetCard(int[] unlockedClassIds)
    {
        if (unlockedClassIds == null) return null;

        foreach (var m in mixedCards)
            if (m.card != null && System.Array.IndexOf(unlockedClassIds, m.classA) >= 0 && System.Array.IndexOf(unlockedClassIds, m.classB) >= 0)
                return m.card;

        foreach (int id in unlockedClassIds)
            foreach (var e in entries)
                if (e.classId == id && e.card != null)
                    return e.card;

        return null;
    }

    /// <summary>The class sign, only for a unit with one unlocked class.</summary>
    public Sprite GetSign(int[] unlockedClassIds) =>
        unlockedClassIds != null && unlockedClassIds.Length == 1 ? System.Array.Find(entries, e => e.classId == unlockedClassIds[0]).sign : null;

    public Entry Get(int classId) => System.Array.Find(entries, e => e.classId == classId);

    public Sprite GetFullFrame(int classId)
    {
        if (_lookupFullFrames == null) { Debug.LogError("[TrinketDefinitionRegistry] Not initialized!"); return null; }
        _lookupFullFrames.TryGetValue(classId, out var sprite);
        return sprite;
    }
    public Sprite GetHalfFrame(int classId)
    {
        if (_lookupHalfFrames == null) { Debug.LogError("[TrinketDefinitionRegistry] Not initialized!"); return null; }
        _lookupHalfFrames.TryGetValue(classId, out var sprite);
        return sprite;
    }
}