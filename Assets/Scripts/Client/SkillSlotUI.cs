using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public class SkillSlotUI : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private ClientMatchSession session;
    [SerializeField] private ClientScene scene;

    [Header("Slot Config")]
    [SerializeField] private SkillSlotType slotType;

    [Header("UI")]
    [SerializeField] private Image icon;
    [SerializeField] private Image ring;
    [SerializeField] private Sprite readyRing; // gold = can be used now
    [SerializeField] private Sprite steelRing; // passive, or can't be used now

    [Header("Why it can't be used (no badge on the passive slot)")]
    [SerializeField] private RectTransform badge;
    [SerializeField] private Image symbol;
    [SerializeField] private Sprite lockSymbol;
    [SerializeField] private Sprite noTargetSymbol;
    [SerializeField] private RectTransform spBar; // one block per SP the skill costs
    [SerializeField] private Image spOwned;
    [SerializeField] private Image spMissing;

    public enum SkillSlotType { Weapon, Class, Trinket, UniquePassive, Movement }

    private static readonly Color MissingYellow = new Color32(0xC7, 0x9A, 0x00, 255);
    private static readonly Color MissingRed = new Color32(0xFF, 0x46, 0x3C, 255);
    private static readonly Dictionary<Sprite, Sprite> fadedIcons = new();

    private Selectable _selectable;

    public int BoundSkillId => GetSkillId();
    public SkillSlotType SlotType => slotType;

    private void Awake()
    {
        EnsureHoverTooltip();
    }

    private void OnEnable()
    {
        EnsureHoverTooltip();
    }

    private void EnsureHoverTooltip()
    {
        if (_selectable == null)
            _selectable = GetComponent<Selectable>() ?? GetComponentInParent<Selectable>();

        RectTransform anchor = transform as RectTransform;
        UIHoverTooltipTrigger.Attach(
            gameObject,
            () => CombatTooltipBuilder.BuildSkillSlotTooltip(session, scene, slotType, GetSkillId(), _selectable, anchor),
            delay: 0.06f,
            anchor: anchor);
    }

    int GetSkillId()
    {
        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        if (unit == null) return -1;
        return slotType switch
        {
            SkillSlotType.Weapon => unit.WeaponSkillId,
            SkillSlotType.Class => unit.ClassSkillId,
            SkillSlotType.Trinket => unit.TrinketSkillId,
            SkillSlotType.UniquePassive => unit.PassiveSkillId,
            SkillSlotType.Movement => unit.MovementSkillId,
            _ => -1
        };
    }

    public void OnSelect()
    {
        int skillId = GetSkillId();
        if (skillId <= 0)
        {
            if (!TutorialContext.IsGuidedBattleTutorial)
                CombatActionNoticeUI.Show("No skill equipped", CombatNoticeTone.Warning);
            return;
        }

        // Passive skills cannot be selected as active targeting actions; inspect them instead
        // so the unit's active move/attack targeting range is preserved without warning spam.
        if (slotType == SkillSlotType.UniquePassive)
        {
            OnInspect();
            return;
        }

        scene.clientInteractionSystem.HandleDecisionSelectSkill(skillId);
    }

    public void OnInspect()
    {
        int skillId = GetSkillId();
        if (skillId <= 0)
        {
            if (!TutorialContext.IsGuidedBattleTutorial)
                CombatActionNoticeUI.Show("No skill equipped", CombatNoticeTone.Warning);
            return;
        }
        SkillDefinition skill = scene.skillLibrary.Get(skillId);
        if (skill == null) return;
        Debug.Log($"[Inspect] {skill.skillName} — {skill.skillPointCost} SP, x{skill.stepCostMultiplier} step");

        scene.clientInteractionSystem.HandleDecisionInspectSkill(skillId);
    }

    private void Update()
    {
        // Missing SP blinks red, once per second
        if (spMissing != null && spMissing.isActiveAndEnabled)
            spMissing.color = Color.Lerp(MissingYellow, MissingRed, 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * 2f * Mathf.PI));
    }

    public void RefreshIcon()
    {
        EnsureHoverTooltip();
        UnitData unit = session.GetUnitDataById(session.selectedUnitId);
        int skillId = GetSkillId();
        SkillDefinition skill = skillId > 0 ? scene.skillLibrary.Get(skillId) : null;
        var availability = SkillAvailabilityChecker.Evaluate(session, scene, unit, skillId, slotType);

        Sprite art = skill != null ? skill.icon : scene.visualController.noSkillIcon;
        icon.sprite = availability.CanUse ? art : Faded(art);
        ring.sprite = availability.CanUse && availability.Reason != SkillUnavailableReason.PassiveOnly ? readyRing : steelRing;
        if (badge != null) ShowBadge(availability.Reason, unit, skill);
    }

    // Only for a reason that belongs to this skill. When the whole unit can't act, the steel rings say enough
    private void ShowBadge(SkillUnavailableReason reason, UnitData unit, SkillDefinition skill)
    {
        bool needsSp = reason == SkillUnavailableReason.NotEnoughSP;
        symbol.sprite = reason switch
        {
            SkillUnavailableReason.InstantLimitReached or SkillUnavailableReason.TotalLimitReached => lockSymbol,
            SkillUnavailableReason.NoValidTarget => noTargetSymbol,
            _ => null
        };
        symbol.gameObject.SetActive(symbol.sprite != null);
        spBar.gameObject.SetActive(needsSp);
        badge.gameObject.SetActive(needsSp || symbol.sprite != null);

        // 1 unit = 1 art pixel; a block is 4 wide, plus the bar's closing edge
        RectTransform content = symbol.rectTransform;
        if (needsSp)
        {
            int cost = skill.skillPointCost, owned = unit.CurrentSkillPoint;
            content = spBar;
            SetWidth(spBar, cost * 4 + 1);
            SetWidth(spOwned.rectTransform, owned * 4);
            SetWidth(spMissing.rectTransform, (cost - owned) * 4);
        }
        else if (symbol.sprite != null)
            symbol.SetNativeSize();
        SetWidth(badge, content.sizeDelta.x + 6);
    }

    private static void SetWidth(RectTransform rect, float width) => rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);

    // The icon with 60% less colour and a little lighter, so it stays readable.
    // Copied through the graphics card, because icon textures can't be read directly
    private static Sprite Faded(Sprite art)
    {
        if (art == null) return null;
        if (fadedIcons.TryGetValue(art, out Sprite faded) && faded != null) return faded;

        var rt = RenderTexture.GetTemporary(art.texture.width, art.texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(art.texture, rt);
        var before = RenderTexture.active;
        RenderTexture.active = rt;
        var copy = new Texture2D((int)art.rect.width, (int)art.rect.height, TextureFormat.RGBA32, false) { filterMode = art.texture.filterMode };
        copy.ReadPixels(art.rect, 0, 0, false);
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(rt);

        var pixels = copy.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 p = pixels[i];
            float grey = 0.3f * p.r + 0.59f * p.g + 0.11f * p.b;
            byte Soft(byte c) => (byte)Mathf.Lerp(Mathf.Lerp(c, grey, 0.6f), 150f, 0.3f);
            pixels[i] = new Color32(Soft(p.r), Soft(p.g), Soft(p.b), p.a);
        }
        copy.SetPixels32(pixels);
        copy.Apply();
        return fadedIcons[art] = Sprite.Create(copy, new Rect(0, 0, copy.width, copy.height), new Vector2(0.5f, 0.5f), art.pixelsPerUnit);
    }
}
