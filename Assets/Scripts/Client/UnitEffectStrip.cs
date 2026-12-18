using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Wooden tray of status icons (buffs/debuffs/passives) for the currently selected unit — own or enemy.
/// Lasting effects first, then a gold line, then the ones that run out.
/// Data comes from UnitData.ActiveEffects (server-built: id + expiry instant only).
/// Clicking an icon opens its rule card.
/// </summary>
public class UnitEffectStrip : MonoBehaviour
{
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;
    [SerializeField] private RectTransform tray;
    [SerializeField] private RectTransform divider;
    [SerializeField] private EffectIconUI iconPrefab;

    private readonly List<EffectIconUI> icons = new();
    private int shownUnitId = int.MinValue;
    private int shownInstant = int.MinValue;
    private ActiveEffectView[] shownEffects;
    private float nextRefresh;

    void Update()
    {
        // Dumb poll like ClientVisualController.UILoop — cheap, and catches snapshot + tick changes alike
        if (Time.time < nextRefresh || session.InstantsLeftToFlow > 0) return; // durations drop once the clock has landed
        nextRefresh = Time.time + 0.2f;

        UnitData unit = session.selectedUnitId == -1 ? null : session.GetUnitDataById(session.selectedUnitId);
        var effects = unit?.ActiveEffects;
        int instant = session.Timeline.currentInstant;

        if (unit?.Id == shownUnitId && instant == shownInstant && ReferenceEquals(effects, shownEffects)) return;
        shownUnitId = unit?.Id ?? int.MinValue;
        shownInstant = instant;
        shownEffects = effects;
        Rebuild(unit);
    }

    void Rebuild(UnitData unit)
    {
        int count = 0, lasting = 0;
        if (unit?.ActiveEffects != null)
        {
            foreach (var view in unit.ActiveEffects.OrderBy(v => v.IsPermanent ? 0 : 1))
            {
                if (!scene.effectRegistry.Exists(view.EffectId)) continue; // server-only effect with no client asset
                var effect = scene.effectRegistry.Get(view.EffectId);

                if (count == icons.Count) icons.Add(Instantiate(iconPrefab, tray));
                int slotIndex = count;
                var icon = icons[count++];
                icon.gameObject.SetActive(true);
                if (view.IsPermanent) lasting++;

                var v = view; // capture
                icon.Set(effect.statusIcon, v.RemainingAt(shownInstant), v.Stacks, () => scene.InspectCard.ShowEffect(v.EffectId));

                var targetGo = icon.Button != null ? icon.Button.gameObject : icon.gameObject;
                var tt = targetGo.GetComponent<TutorialTarget>();
                if (tt == null) tt = targetGo.AddComponent<TutorialTarget>();
                if (slotIndex == 0)
                    tt.Rebind($"StatusEffect_{v.EffectId}", $"StatusEffect{slotIndex + 1}", "StatusEffect");
                else
                    tt.Rebind($"StatusEffect_{v.EffectId}", $"StatusEffect{slotIndex + 1}");
            }
        }

        for (int i = count; i < icons.Count; i++)
        {
            var targetGo = icons[i].Button != null ? icons[i].Button.gameObject : icons[i].gameObject;
            var tt = targetGo.GetComponent<TutorialTarget>();
            if (tt != null) tt.ClearRegistration();
            icons[i].gameObject.SetActive(false);
        }
        divider.gameObject.SetActive(lasting > 0 && lasting < count);
        divider.SetSiblingIndex(lasting);
        tray.gameObject.SetActive(count > 0);
    }
}
