using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// The rule card reads stacks and duration from the client's effect assets, the battle from the server's.
/// Complains when a status says something else on the card than in battle. Runs on every build, or from the menu.
/// </summary>
public class EffectCardCheck : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) => Check();

    [MenuItem("SRPG/Check Effect Cards")]
    public static void Check()
    {
        var cards = Load<ClientActiveEffectBase>().ToLookup(e => e.effectId);
        int wrong = 0;
        foreach (var rule in Load<ServerPassiveEffectBase>())
        {
            int duration = rule.isPermanent ? 0 : rule.durationInstants;
            foreach (var card in cards[rule.effectId])
            {
                if (card.maxStacks == rule.maxStacks && card.durationInstants == duration && !string.IsNullOrEmpty(card.summary)) continue;
                wrong++;
                Debug.LogError($"[EffectCardCheck] {card.name}: the card says {card.maxStacks} stacks, {card.durationInstants} instants; the server says {rule.maxStacks} stacks, {duration} instants (0 = no limit). Summary empty: {string.IsNullOrEmpty(card.summary)}", card);
            }
        }
        Debug.Log($"[EffectCardCheck] {wrong} effect card(s) to fix.");
    }

    private static T[] Load<T>() where T : Object =>
        AssetDatabase.FindAssets($"t:{typeof(T).Name}").Select(g => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
}
