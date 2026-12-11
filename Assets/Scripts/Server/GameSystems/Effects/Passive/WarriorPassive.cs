// Server/GameSystems/Effects/Passive/WarriorPassive.cs
using UnityEngine;

/// <summary>
/// Warrior unique passive (permanent): each use of the Warrior's own movement skill grants 1 Momentum
/// (MarkerStatus, duration 4, Max Stacks 3). At Max Stacks all Momentum converts into 1 Charging Strike
/// (DamageMultiplierBuff ×2 per stack, duration 4, Max Stacks 3, all stacks consumed by the next attack that lands).
/// Gaining Momentum also resets Charging Strike's duration, so chained moves keep the charge alive.
/// Forced moves (push/pull/guard swap) are not commands, so they don't count.
/// The move resolves immediately, so a conversion on this move already boosts this instant's attack (NonInstant, lands at end of instant).
/// </summary>
[CreateAssetMenu(fileName = "WarriorPassive", menuName = "SRPG/Effects/Server/Passive/WarriorPassive")]
public class WarriorPassive : ServerPassiveEffectBase
{
    public override EffectType EffectType => EffectType.Passive;

    [Header("Warrior")]
    [Tooltip("MarkerStatus — duration 4, Max Stacks 3")]
    public int momentumEffectId = 20010;
    [Tooltip("DamageMultiplierBuff — duration 4, Max Stacks 3, 200%, Stacks Lost On Trigger -1")]
    public int chargingStrikeEffectId = 20022;

    public override void OnCommand(ServerMatchSession session, UnitData owner, ActiveEffectInstance inst, in CommandContext cmd)
    {
        if (cmd.Slot != SkillSlot.Movement) return;

        var momentum = Grant(session, owner, momentumEffectId);

        var charge = session.GetUnitActiveEffects(owner.Id).Find(e => e.effect.effectId == chargingStrikeEffectId);
        if (charge != null) charge.remainingInstants = charge.effect.durationInstants;

        if (momentum == null || momentum.stacks < momentum.effect.maxStacks) return;
        session.RemoveEffect(owner.Id, momentum);
        Grant(session, owner, chargingStrikeEffectId);
    }

    static ActiveEffectInstance Grant(ServerMatchSession session, UnitData owner, int effectId)
    {
        if (session.effectRegistry.Get(effectId) is ServerPassiveEffectBase e) return session.AddEffect(owner.Id, e);
        Debug.LogWarning($"[WarriorPassive] Effect {effectId} is not a passive effect — not granted.");
        return null;
    }

    public override ResolveResult Apply(ServerMatchSession session, int sourceUnitId, Vector3Int target)
        => new ResolveResult { EffectId = -1 }; // passive — never directly applied
}
