using System.Collections;
using UnityEngine;

/// <summary>
/// Hot Blooded status (20019). Replays the server-emitted heal result: the heal ribbons on the owner.
/// Overheal (result.Value > 0) shows by itself: the HP bar gains a segment.
/// </summary>
[CreateAssetMenu(fileName = "HotBloodedBuffVisual", menuName = "SRPG/Effects/Client/HotBloodedBuff")]
public class HotBloodedBuffVisual : StatusEffectVisual
{
    public override IEnumerator Replay(ResolveResult result, ClientScene scene, ClientMatchSession session)
    {
        ClientUnit unit = scene.GetSceneUnitById(result.SourceUnitId);
        if (unit == null) yield break;

        session.StartCoroutine(HealRibbons.Play(unit.transform.position, scene.GetAllSceneUnits()));
        yield return new WaitForSeconds(UnitAnimationSpeed.Duration(HealRibbons.Lead));

        session.LandImpact(result);
        unit.Flash(HealRibbons.Glow, 0.5f);
        yield return new WaitForSeconds(UnitAnimationSpeed.Duration(HealRibbons.MainPart));
    }
}
