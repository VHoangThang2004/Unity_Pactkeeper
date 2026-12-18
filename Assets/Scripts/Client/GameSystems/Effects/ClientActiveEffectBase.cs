// Client/GameSystems/Effects/ClientEffectBase.cs
using System.Collections;

public enum RuleKind { Gain, Full, Timer, UsedUp, When, Then, Target, Timing }

[System.Serializable]
public struct RuleLine
{
    public RuleKind kind;
    [UnityEngine.TextArea(1, 3)] public string text;
}

public abstract class ClientActiveEffectBase : EffectBase
{
    // Shown in the unit's status strip / inspect panel when this effect is active on a unit (buffs, debuffs, passives)
    [UnityEngine.Header("Status Display")]
    public UnityEngine.Sprite statusIcon;
    public string statusName;
    public bool isDebuff;

    // Effects this one grants or applies (e.g. Tanker passive → Iron Body, ApplyBuff → its buffs).
    // Client-only mirror of the server link, used to describe the full chain once (ClientEffectRegistry.Describe).
    [UnityEngine.Tooltip("Effects this effect grants/applies — their descriptions are shown after this one")]
    public int[] relatedEffectIds = new int[0];

    [UnityEngine.Header("Rule Card (InspectCard)")]
    [UnityEngine.Tooltip("What it does, in one sentence. A second line is shown smaller. {power} = 2 per stack, {damage}, {baseValue}")]
    [UnityEngine.TextArea] public string summary;
    public RuleLine[] rules = new RuleLine[0];
    [UnityEngine.Tooltip("Same as on the server asset. SRPG/Check Effect Cards compares them")]
    public int maxStacks = 1;
    [UnityEngine.Tooltip("Same as on the server asset. 0 = no time limit")]
    public int durationInstants;

    // Replays the visual for this effect on the client
    // Called once per ResolveResult in order
    // If resolveDuration == 0f — skip animation, apply partial immediately
    public abstract string GetDescription(UnitData unit,ClientEffectRegistry effectRegistry);
    public abstract IEnumerator Replay(
        ResolveResult result,
        ClientScene scene,
        ClientMatchSession session);

    /// Rings of light on a unit casting a buff, repeated for as long as the cast lasts
    protected IEnumerator PlayCastRings(ClientScene scene, ClientUnit unit)
    {
        if (scene.vfx == null) yield break;
        float end = UnityEngine.Time.time + UnitAnimationSpeed.Duration(resolveDuration) * 0.9f; // no new ring at the very end
        while (unit != null && UnityEngine.Time.time < end)
            yield return scene.vfx.Play("SpellSourceVFX", unit.transform.position, scale: unit.transform.lossyScale.y);
    }
}