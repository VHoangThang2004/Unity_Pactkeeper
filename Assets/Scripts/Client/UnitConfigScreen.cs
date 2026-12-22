using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 8_UnitConfigNew: one unit with its card, equipment, stats and a preview of its skills; the squad is made on 7_UnitList.
/// The UI is built in code on a 1920x1080 page. Everything is loaded once, so going to the next unit or equipping something shows at once; changes are saved in the background,
/// one after the other, and taken back with a notice if the backend refuses.
/// </summary>
public class UnitConfigScreen : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] private BackendConfig backendConfig;
    [SerializeField] private UnitPrefabRegistry unitRegistry;
    [SerializeField] private ClassDefinitionRegistry classRegistry;
    [SerializeField] private SkillLibrary skillLibrary;
    [SerializeField] private ClientEffectRegistry effectRegistry;
    [SerializeField] private WeaponDefinitionRegistry weaponRegistry;
    [SerializeField] private TrinketDefinitionRegistry trinketRegistry;

    [Header("Pictures")]
    [SerializeField] private Sprite cardFront;
    [SerializeField] private Sprite cardBack;
    [SerializeField] private Sprite cardShadow;

    [SerializeField] private InspectCard inspectCardPrefab; // the same rule card as in battle

    [Header("Scene")]
    [SerializeField] private RectTransform page; // 1920x1080, in the middle of the screen

    private static readonly Color Wood = Hex(0x241812), WoodEdge = Hex(0x7A5426), Socket = Hex(0x4A382C), DarkEdge = Hex(0x1D1410),
        Gold = Hex(0xEEC044), LightGold = Hex(0xFFE68C), Cream = Hex(0xFFE9B0), Soft = Hex(0xCDB68A), Dim = Hex(0x1A120E), DimEdge = Hex(0x4A3420),
        AimColor = Hex(0x8D7A62), HitColor = Hex(0xF0DFB8), Mine = Hex(0x4FB8FF), SpColor = Hex(0xFFE01A), HpColor = Hex(0x6FD66F),
        Better = Hex(0x7FE08A), Worse = Hex(0xFF7A7A);
    private const string GoldTag = "<color=#EEC044>", SoftTag = "<color=#CDB68A>", BetterTag = "<color=#7FE08A>", WorseTag = "<color=#FF7A7A>";

    private static readonly string[] SlotNames = { "MOVEMENT", "CLASS SKILL", "WEAPON", "TRINKET" };
    private static readonly string[] SlotQuestions = { "Choose a movement skill", "Choose a class skill", "Choose a weapon", "Choose a trinket" };

    private const float RuleCardRoom = 413f;

    private readonly UnitConfigModel data = new();
    private int uId = -1;
    private UnitSlot slot = UnitSlot.Weapon;
    private bool pointing;       // the mouse is on an option of the picker...
    private UnitOption pointed;  // ...this one (null = "Take off")
    private bool hitsView;       // the board shows the hit pattern alone

    private UnitFlipCard card;
    private InspectCard ruleCard;
    private TextMeshProUGUI boardTitle, boardHint, passiveText, itemText;
    private RectTransform board, stats, picker, skillBar, roster;
    private Image aimTag, hitsTag, battleSprite;
    private readonly Dictionary<Vector2Int, (Image edge, Image fill)> cells = new();
    private SpriteRenderer idleRenderer; // never drawn: it only plays the idle clip, battleSprite copies its frame
    private Animator idleAnimator;
    private int spriteScale = 3;

    private OwnedUnitDto Unit => data.Owned(uId);
    private UnitOption Equipped => data.Equipped(Unit, slot);
    private UnitOption Shown => pointing ? pointed : Equipped;

    // -------------------------------------------------------
    // Load
    // -------------------------------------------------------

    /// <summary>In battle prep and the tutorial this scene opens on top of another one, whose UI would cover a canvas drawn by a camera.</summary>
    private void Awake()
    {
        if (!IsOverlay && !TutorialContext.IsActive) return;
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; // the card turns without depth here
        canvas.worldCamera = null;
        canvas.sortingOrder = 30; // above battle prep (20), below the tutorial (1000)

        if (!IsOverlay) return; // the tutorial scene has no camera and event system of its own
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            if (root.GetComponent<Camera>() != null || root.GetComponent<EventSystem>() != null) root.SetActive(false);
    }

    private void OnDestroy() => IsOverlay = false; // battle prep sets it again each time

    private void Start()
    {
        unitRegistry.Init();
        classRegistry.Init();
        skillLibrary.Init();
        effectRegistry.Init();
        weaponRegistry.Init();
        trinketRegistry.Init();
        BuildPage();
        StartCoroutine(FirstLoad());
    }

    private IEnumerator FirstLoad()
    {
        loading = true;
        ComponentLoadingView.Show(page.parent, "Loading Units");
        bool loaded = false;
        yield return Load(ok => loaded = ok);
        ComponentLoadingView.Hide(page.parent);
        loading = false;
        if (!loaded)
        {
            itemText.text = $"Your units could not be loaded. {Link("retry", "Try again")}";
            yield break;
        }

        var start = Array.Find(data.Units, u => u.ownedUnitId == PlayerSession.SelectedOwnedUnitId);
        if (start == null && data.Units.Length > 0) start = data.Units[0];
        if (start == null) itemText.text = "You have no units yet.";
        else Select(start.unitDefinitionUId);
    }

    private IEnumerator Load(Action<bool> done)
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
            if (requests[i].result != UnityWebRequest.Result.Success) Debug.LogError($"[UnitConfigScreen] GET {paths[i]}: {requests[i].error}");
            requests[i].Dispose();
        }
        done(ok);
    }

    [Serializable] private class Items<T> { public T[] items; } // JsonUtility can't read a bare list
    private static T[] ParseList<T>(UnityWebRequest answer) =>
        JsonUtility.FromJson<Items<T>>("{\"items\":" + answer.downloadHandler.text + "}").items ?? new T[0];

    private UnityWebRequest Request(string method, string path, string body)
    {
        var request = new UnityWebRequest($"{backendConfig.backendUrl}/api/{path}", method) { downloadHandler = new DownloadHandlerBuffer(), timeout = 15 };
        if (body != null)
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.SetRequestHeader("Content-Type", "application/json");
        }
        backendConfig.SetHeaders(request, PlayerSession.Token);
        return request;
    }

    // -------------------------------------------------------
    // Change and save
    // -------------------------------------------------------

    [Serializable] private class SkillBody { public int skillId; }
    [Serializable] private class WeaponBody { public string ownedWeaponId; }
    [Serializable] private class TrinketBody { public string ownedTrinketId; }

    private struct Save { public string method, path, body, before; }
    private readonly Queue<Save> saves = new();
    private bool saving, leaving;
    private bool loading = true;

    public bool IsBusy => loading || saving;

    /// <summary>Set before the scene is loaded on top of a match, during battle prep.</summary>
    public static bool IsOverlay { get; set; }

    private void Equip(UnitOption option)
    {
        OwnedUnitDto unit = Unit;
        if (unit == null || option?.id == Equipped?.id) return;

        string before = data.Snapshot();
        data.Equip(unit, slot, option);
        string path = slot switch { UnitSlot.Movement => "movement-skill", UnitSlot.ClassSkill => "class-skill", UnitSlot.Weapon => "weapon", _ => "trinket" };
        string body = JsonUtility.ToJson(slot switch
        {
            UnitSlot.Weapon => new WeaponBody { ownedWeaponId = option?.id ?? "" },
            UnitSlot.Trinket => new TrinketBody { ownedTrinketId = option?.id ?? "" },
            _ => (object)new SkillBody { skillId = option?.skillId ?? -1 }
        });
        AddSave("PATCH", $"PlayerProfile/unit/{unit.ownedUnitId}/{path}", body, before);

        Sound(option == null ? UISfxType.Unequip : UISfxType.Equip);
        DrawUnit();
    }

    private void AddSave(string method, string path, string body, string before)
    {
        saves.Enqueue(new Save { method = method, path = path, body = body, before = before });
        if (!saving) StartCoroutine(SaveAll());
    }

    private IEnumerator SaveAll()
    {
        saving = true;
        while (saves.Count > 0)
        {
            Save save = saves.Peek();
            using UnityWebRequest request = Request(save.method, save.path, save.body);
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
            {
                saves.Dequeue();
                continue;
            }

            // Take back this change and those made on top of it, then ask the backend how things really are
            Debug.LogError($"[UnitConfigScreen] {save.method} {save.path}: {request.error} {request.downloadHandler.text}");
            saves.Clear();
            data.Restore(save.before);
            DrawUnit();
            CombatActionNoticeUI.Show("Not saved. Your last change was taken back");
            yield return Load(_ => { });
            DrawUnit();
        }
        saving = false;
    }

    private IEnumerator Leave()
    {
        if (leaving || TutorialContext.IsActive) yield break; // in the tutorial the story goes on by itself
        leaving = true;
        while (saving) yield return null; // leaving would cut off the last save
        if (IsOverlay) SceneManager.UnloadSceneAsync(gameObject.scene);
        else UISceneTransition.LoadScene(sceneConfig.unitListScene);
    }

    // -------------------------------------------------------
    // Tutorial (Plot_C0_S6)
    // -------------------------------------------------------

    private UnitSlot TutorialSlot => data.Options(Unit, UnitSlot.Weapon).Count >= 2 ? UnitSlot.Weapon : UnitSlot.Trinket;

    /// <summary>The unit can move and use its class skill, and the slot the tutorial is about is empty and not open yet.</summary>
    public IEnumerator PrepareTutorial()
    {
        while (IsBusy) yield return null;
        if (Unit == null) yield break;
        foreach (UnitSlot s in new[] { UnitSlot.ClassSkill, UnitSlot.Movement })
        {
            slot = s;
            if (Equipped == null) Equip(data.Options(Unit, s).FirstOrDefault());
        }
        slot = TutorialSlot;
        Equip(null);
        SelectSlot(UnitSlot.Movement);
        while (IsBusy) yield return null;
    }

    private static void MarkForTutorial(Component part, string id)
    {
        if (TutorialContext.IsActive) part.gameObject.AddComponent<TutorialTarget>().Configure(id);
    }

    // -------------------------------------------------------
    // Input
    // -------------------------------------------------------

    private void Select(int id)
    {
        uId = id;
        PlayerSession.SelectedOwnedUnitId = Unit.ownedUnitId;

        int[] classes = Unit.unlockedClassIds;
        string classNames = classes == null ? "" : string.Join(" · ", classes.Select(CombatTooltipBuilder.GetClassNameById));
        card.Show(unitRegistry.GetArt(id), classRegistry.GetCard(classes), classRegistry.GetSign(classes), unitRegistry.GetCharacterName(id), classNames);

        ClientUnit unit = Prefab(id);
        idleRenderer.sprite = null;
        idleAnimator.runtimeAnimatorController = unit != null && unit.UnitAnimator != null ? unit.UnitAnimator.runtimeAnimatorController : null;

        DrawUnit();
    }

    private void SelectSlot(UnitSlot newSlot)
    {
        slot = newSlot;
        DrawUnit();
    }

    private void Point(UnitOption option, bool on)
    {
        // Moving straight to the next option: its "enter" may come before this one's "exit"
        if (!on && (!pointing || pointed != option)) return;
        pointing = on;
        pointed = on ? option : null;
        DrawShown();
    }

    private void ShowBoard(bool hits)
    {
        hitsView = hits;
        DrawBoard();
    }

    private void ClickLink(string link)
    {
        if (link == "retry") StartCoroutine(FirstLoad());
        else
        {
            Sound(UISfxType.PageTurn);
            ruleCard.ShowEffect(int.Parse(link));
        }
    }

    private static void Sound(UISfxType type)
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(type);
    }

    // -------------------------------------------------------
    // Draw
    // -------------------------------------------------------

    private void DrawUnit()
    {
        pointing = false;
        pointed = null;
        DrawSkillBar();
        DrawPicker();
        DrawPassive();
        DrawShown();
        DrawRoster();
    }

    /// <summary>What depends on the option under the mouse.</summary>
    private void DrawShown()
    {
        DrawBoard();
        DrawStats();
        DrawItem();
        SkillDefinition skill = Skill(Shown);
        ruleCard.ShowSkill(Effect(skill) != null ? skill : null); // null closes the card
    }

    private void DrawSkillBar()
    {
        UIBuild.Clear(skillBar);
        for (int i = 0; i < 4; i++)
        {
            var s = (UnitSlot)i;
            UnitOption option = data.Equipped(Unit, s);
            Image box = UIBuild.Box(SlotNames[i], skillBar, i * 157, 0, 150, 192, Wood, s == slot ? Gold : WoodEdge, s == slot ? 4 : 2);
            UIBuild.Button(box, () => SelectSlot(s));
            if (s == TutorialSlot) MarkForTutorial(box, "UC_SLOT");
            UIBuild.Text("Kind", box.transform, 8, 8, 134, 20, SlotNames[i], 16, Soft, TextAlignmentOptions.Top);
            Image socket = UIBuild.Box("Socket", box.transform, 39, 34, 72, 72, Socket, DarkEdge);
            UIBuild.Picture(UIBuild.Fill("Icon", socket.transform, 4), Icon(option), true);
            UIBuild.Text("Name", box.transform, 8, 112, 134, 44, option == null ? "Empty" : Name(option), 19, option == null ? Soft : Cream, TextAlignmentOptions.Center);

            SkillDefinition skill = Skill(option);
            if (skill != null && skill.skillPointCost > 0)
                Blocks(box.transform, 75 - skill.skillPointCost * 7 + 2, 164, 10, 16, skill.skillPointCost, skill.skillPointCost, SpColor);
            else
                UIBuild.Text("Cost", box.transform, 8, 161, 134, 22, skill != null ? "0 SP" : option != null ? "No skill" : "", 16, Soft, TextAlignmentOptions.Center);
        }
    }

    private void DrawPicker()
    {
        UIBuild.Clear(picker);
        var options = data.Options(Unit, slot);
        UnitOption equipped = Equipped;
        UIBuild.Text("Question", picker, 12, 4, 150, 64, SlotQuestions[(int)slot], 19, Cream, TextAlignmentOptions.MidlineLeft);

        // A row that scrolls sideways once there are more than fit
        if (equipped != null) options.Insert(0, null); // "Take off"
        // The tutorial equips this one: not equipped yet, and if possible not taken from another unit
        UnitOption suggested = options.Where(o => o != null && o.id != equipped?.id).OrderBy(o => data.OtherOwner(Unit, o) != null).FirstOrDefault();
        RectTransform view = UIBuild.Rect("View", picker, 166, 4, 446, 64);
        view.gameObject.AddComponent<RectMask2D>();
        view.gameObject.AddComponent<Image>().color = Color.clear; // catches the wheel between the tiles
        RectTransform row = UIBuild.Rect("Row", view, 0, 0, options.Count * 68, 64);
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = row;
        scroll.viewport = view;
        scroll.vertical = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = -12f; // wheel down = one tile to the right

        for (int i = 0; i < options.Count; i++)
        {
            UnitOption option = options[i];
            bool on = option != null && option.id == equipped?.id;
            Image tile = UIBuild.Box(option == null ? "Take off" : Name(option), row, i * 68, 0, 64, 64, Socket, on ? Gold : DarkEdge, on ? 4 : 2);
            UIBuild.Button(tile, () => Equip(option));
            tile.gameObject.AddComponent<PointerOver>().changed = over => Point(option, over);
            if (option != null && option == suggested) MarkForTutorial(tile, "UC_OPT_AVAILABLE");
            if (option == null)
            {
                MarkForTutorial(tile, "UC_BTN_UNEQUIP");
                UIBuild.Text("Label", tile.transform, 4, 2, 56, 60, "Take off", 17, Cream, TextAlignmentOptions.Center);
                continue;
            }
            UIBuild.Picture(UIBuild.Fill("Icon", tile.transform, 5), Icon(option), true);

            OwnedUnitDto owner = data.OtherOwner(Unit, option);
            if (owner == null) continue;
            Image who = UIBuild.Box("NowOn", tile.transform, 34, 34, 28, 28, Wood, WoodEdge, 1); // the unit that has it now
            UIBuild.Picture(UIBuild.Fill("Unit", who.transform, 1), Portrait(owner.unitDefinitionUId), true);
        }
    }

    /// <summary>The cells the unit can aim at, and what gets hit from the one under the mouse; or the hit pattern alone.</summary>
    private void DrawBoard()
    {
        UIBuild.Clear(board);
        cells.Clear();
        SkillDefinition skill = Skill(Shown);
        Vector2Int[] aim = skill != null && skill.targetPattern != null ? skill.targetPattern.cells : new Vector2Int[0];
        ClientActiveEffectBase effect = Effect(skill);
        SkillPattern aoe = effect != null ? effect.aoePattern : null;

        // Big enough for every cell that can be hit, so pointing never changes the size
        int reach = 2;
        void Fit(Vector2Int c) => reach = Mathf.Max(reach, Mathf.Abs(c.x), Mathf.Abs(c.y));
        List<Vector2Int> alone = aim.Length > 0 ? Hits(aoe, Vector2Int.down, Vector2Int.zero) : new List<Vector2Int>(); // seen from the aimed cell
        if (hitsView) alone.ForEach(Fit);
        else
            foreach (Vector2Int c in aim)
            {
                Fit(c);
                Hits(aoe, Vector2Int.zero, c).ForEach(Fit);
            }
        int side = reach * 2 + 1, pitch = 400 / side;

        for (int y = reach; y >= -reach; y--)
            for (int x = -reach; x <= reach; x++)
            {
                var c = new Vector2Int(x, y);
                bool middle = c == Vector2Int.zero;
                Image edge = UIBuild.Box("Cell", board, (x + reach) * pitch, (reach - y) * pitch, pitch - 4, pitch - 4, Socket, DarkEdge, middle ? 4 : 2);
                cells[c] = (edge, edge.transform.GetChild(0).GetComponent<Image>());
                if (hitsView || Array.IndexOf(aim, c) < 0) continue;
                edge.raycastTarget = true;
                edge.gameObject.AddComponent<PointerOver>().changed = over => ColorCells(aim, over ? Hits(aoe, Vector2Int.zero, c) : null, over ? c : null);
            }
        ColorCells(aim, hitsView ? alone : null, null);

        // The hit pattern is about the aimed cell, so the unit is not on it
        battleSprite.gameObject.SetActive(!hitsView);
        spriteScale = pitch >= 72 ? 3 : 2; // whole numbers: sharp pixels
        float centre = (side * pitch - 4) / 2f;
        battleSprite.rectTransform.anchoredPosition = board.anchoredPosition + new Vector2(centre, -centre);

        boardTitle.text = skill == null ? "Preview board" : $"Preview board{SoftTag}  -  {Name(Shown)}{(NotEquippedYet ? ", not equipped yet" : "")}</color>";
        aimTag.color = hitsView ? WoodEdge : Gold;
        hitsTag.color = hitsView ? Gold : WoodEdge;
        boardHint.text = aim.Length == 0 ? "No skill to show" : hitsView ? "What gets hit, seen from the aimed cell" : "Point at a cell to see what gets hit from there";
    }

    private void ColorCells(Vector2Int[] aim, List<Vector2Int> hits, Vector2Int? aimedAt)
    {
        foreach (var (c, cell) in cells)
        {
            bool middle = c == Vector2Int.zero;
            cell.fill.color = hits != null && hits.Contains(c) ? HitColor
                : hitsView ? Socket
                : Array.IndexOf(aim, c) >= 0 ? AimColor
                : middle ? Color.Lerp(Socket, Mine, 0.5f) : Socket;
            // The middle is the aimed cell on the hit pattern, else the unit's own
            cell.edge.color = c == aimedAt || (middle && hitsView) ? Gold : middle ? Mine : DarkEdge;
        }
    }

    private static List<Vector2Int> Hits(SkillPattern aoe, Vector2Int from, Vector2Int aimedAt) =>
        PatternResolver.TranslateAoEPattern(aoe, (Vector3Int)from, (Vector3Int)aimedAt).ConvertAll(c => (Vector2Int)c);

    private bool NotEquippedYet => pointing && pointed?.id != Equipped?.id;

    private void DrawStats()
    {
        UIBuild.Clear(stats);
        UnitGradeStatsDto now = data.Stats(uId);
        UnitGradeStatsDto then = pointing ? data.Stats(uId, slot, pointed) : now;

        StatBlocks("HP", 16, now.maxHP, then.maxHP, HpColor, "How much damage the unit can take before it falls.");
        StatBlocks("SP", 326, now.maxSkillPoint, then.maxSkillPoint, SpColor, "Skill points. Skills cost SP; the unit gets SP back over time.");
        StatNumber("Speed", 16, now.speed, then.speed, "", "A faster unit waits fewer steps before it can act again.");
        StatNumber("Damage", 222, now.damageMultiplier, then.damageMultiplier, "%", "How hard this unit hits. 100% is normal.");
        StatNumber("Damage reduction", 428, now.damageReduction, then.damageReduction, "%", "How much is taken off every hit this unit gets.");
    }

    private void StatBlocks(string label, float x, int now, int then, Color color, string tip)
    {
        RectTransform area = StatArea(label, x, 18, 290, 56, tip);
        UIBuild.Text("Label", area, 0, 0, 44, 56, label, 24, Cream, TextAlignmentOptions.MidlineLeft);
        int most = Mathf.Max(now, then);
        float pitch = Mathf.Min(26f, 170f / Mathf.Max(1, most));
        Blocks(area, 48, 14, pitch - 4, 28, Mathf.Min(now, then), most, color, then > now ? Better : Worse);
        float after = 54 + most * pitch;
        UIBuild.Text("Number", area, after, 0, 290 - after, 56, Change(now, then, ""), 22, Cream, TextAlignmentOptions.MidlineLeft);
    }

    private void StatNumber(string label, float x, int now, int then, string unit, string tip)
    {
        RectTransform area = StatArea(label, x, 88, 186, 58, tip);
        UIBuild.Text("Label", area, 0, 0, 186, 22, label, 17, Soft);
        UIBuild.Text("Number", area, 0, 24, 186, 34, Change(now, then, unit), 26, Cream);
    }

    private RectTransform StatArea(string label, float x, float y, float width, float height, string tip)
    {
        RectTransform area = UIBuild.Rect(label, stats, x, y, width, height);
        area.gameObject.AddComponent<Image>().color = Color.clear; // catches the mouse
        UIHoverTooltipTrigger.Attach(area.gameObject, () => new TooltipData { Title = label, BodyText = tip, AnchorRect = stats }, 0.25f);
        return area;
    }

    private static string Change(int now, int then, string unit) => now == then
        ? $"{now}{unit}"
        : $"{now}{unit} > {(then > now ? BetterTag : WorseTag)}{then}{unit}</color>";

    /// <summary>A row of blocks; those after <paramref name="filled"/> are only an edge, in the color of the change.</summary>
    private static void Blocks(Transform parent, float x, float y, float width, float height, int filled, int total, Color color, Color changed = default)
    {
        for (int i = 0; i < total; i++)
            UIBuild.Box("Block", parent, x + i * (width + 4), y, width, height, i < filled ? color : Dim, i < filled ? DarkEdge : changed);
    }

    private void DrawPassive()
    {
        int id = data.Definition(uId)?.passiveSkillId ?? -1;
        ClientActiveEffectBase effect = Effect(skillLibrary.Exists(id) ? skillLibrary.Get(id) : null);
        passiveText.text = effect == null
            ? "Passive: none"
            : $"<size=24>Passive: {Link(effect.effectId.ToString(), string.IsNullOrEmpty(effect.statusName) ? effect.name : effect.statusName)}</size>\n{InspectCard.SummaryText(effect, ShownUnitData(), 0, effectRegistry)}";
    }

    /// <summary>The line above the rule card: which item it is, and what changes if it is equipped.</summary>
    private void DrawItem()
    {
        UnitOption option = Shown;
        string state = NotEquippedYet ? option == null ? "click to empty the slot" : "click to equip" : option == null ? "" : "equipped";
        string text = $"<size=26>{(option == null ? "Empty slot" : Name(option))}</size>  {SoftTag}{state}{(option != null && Skill(option) == null ? ", gives no skill" : "")}</color>";

        if (NotEquippedYet && slot >= UnitSlot.Weapon)
        {
            UnitGradeStatsDto a = data.Stats(uId), b = data.Stats(uId, slot, option);
            string changes = Difference("HP", b.maxHP - a.maxHP) + Difference("SP", b.maxSkillPoint - a.maxSkillPoint) + Difference("Speed", b.speed - a.speed)
                + Difference("Damage", b.damageMultiplier - a.damageMultiplier, "%") + Difference("Damage reduction", b.damageReduction - a.damageReduction, "%");
            text += "\n" + (changes == "" ? "Stats stay the same   " : changes);
            OwnedUnitDto owner = data.OtherOwner(Unit, option);
            if (owner != null) text += $"{GoldTag}Taken from {unitRegistry.GetCharacterName(owner.unitDefinitionUId)}</color>";
        }
        itemText.text = text;
    }

    private void DrawRoster()
    {
        UIBuild.Clear(roster);
        float pitch = data.Units.Length < 2 ? 0f : Mathf.Min(146f, (1840f - 136f) / (data.Units.Length - 1));
        for (int i = 0; i < data.Units.Length; i++)
        {
            int id = data.Units[i].unitDefinitionUId;
            Image tile = UIBuild.Box("Unit" + id, roster, i * pitch, 0, 136, 134, Wood, id == uId ? Gold : WoodEdge, id == uId ? 4 : 2);
            UIBuild.Button(tile, () =>
            {
                Sound(UISfxType.CardSlide);
                Select(id);
            });
            UIBuild.Picture(UIBuild.Rect("Portrait", tile.transform, 8, 8, 120, 90), Portrait(id), true);
            UIBuild.Text("Name", tile.transform, 6, 100, 124, 28, unitRegistry.GetCharacterName(id), 19, id == uId ? LightGold : Cream, TextAlignmentOptions.Center);
        }
    }

    private static string Difference(string stat, int by, string unit = "") =>
        by == 0 ? "" : $"{stat} {(by > 0 ? BetterTag + "+" : WorseTag)}{by}{unit}</color>   ";

    private UnitData ShownUnitData()
    {
        UnitGradeStatsDto s = pointing ? data.Stats(uId, slot, pointed) : data.Stats(uId);
        return new UnitData { MaxHP = s.maxHP, MaxSkillPoint = s.maxSkillPoint, Speed = s.speed, DamageMultiplier = s.damageMultiplier, DamageReduction = s.damageReduction };
    }

    private static string Link(string id, string label) => $"<link=\"{id}\"><color=#7FD0FF>{label}</color></link>";

    private void LateUpdate()
    {
        // The rule card is as tall as its text: a very long one shrinks to stay above the roster
        var cardRect = (RectTransform)ruleCard.transform;
        cardRect.localScale = Vector3.one * Mathf.Min(1f, RuleCardRoom / Mathf.Max(1f, cardRect.rect.height));

        Sprite frame = idleRenderer.sprite;
        battleSprite.enabled = frame != null;
        battleSprite.sprite = frame;
        if (frame != null) battleSprite.rectTransform.sizeDelta = frame.rect.size * spriteScale;
    }

    // -------------------------------------------------------
    // Lookups
    // -------------------------------------------------------

    private SkillDefinition Skill(UnitOption option) => option != null && skillLibrary.Exists(option.skillId) ? skillLibrary.Get(option.skillId) : null;

    private ClientActiveEffectBase Effect(SkillDefinition skill) => // active skills and passives have one effect
        skill != null && skill.effectIds != null && skill.effectIds.Length > 0 && effectRegistry.Exists(skill.effectIds[0]) ? effectRegistry.Get(skill.effectIds[0]) : null;

    private string Name(UnitOption option)
    {
        if (option.itemName != null) return option.itemName;
        SkillDefinition skill = Skill(option);
        return skill != null ? skill.skillName : $"Skill {option.skillId}";
    }

    private Sprite Icon(UnitOption option)
    {
        if (option == null) return null;
        if (option.slot == UnitSlot.Weapon) return weaponRegistry.GetIcon(option.definitionId);
        if (option.slot == UnitSlot.Trinket) return trinketRegistry.GetIcon(option.definitionId);
        SkillDefinition skill = Skill(option);
        return skill != null ? skill.icon : null;
    }

    private ClientUnit Prefab(int id)
    {
        GameObject prefab = unitRegistry.Get(id);
        return prefab != null ? prefab.GetComponent<ClientUnit>() : null;
    }

    private Sprite Portrait(int id)
    {
        ClientUnit unit = Prefab(id);
        return unit != null ? unit.unitImg : null;
    }

    private static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    // -------------------------------------------------------
    // Build (what never changes)
    // -------------------------------------------------------

    private void BuildPage()
    {
        Image back = UIBuild.Box("Back", page, 20, 20, 190, 56, Wood, WoodEdge);
        UIBuild.Button(back, () =>
        {
            Sound(UISfxType.Cancel);
            StartCoroutine(Leave());
        });
        MarkForTutorial(back, "MainMenuButton");
        UIBuild.Text("Label", back.transform, 8, 4, 174, 48, "< Back", 26, Cream, TextAlignmentOptions.Center);
        UIBuild.Text("Title", page, 234, 20, 500, 56, "Unit configuration", 36, Cream, TextAlignmentOptions.MidlineLeft);

        card = UnitFlipCard.Create(page, 50, 96, cardFront, cardBack, cardShadow);
        card.transform.localScale = Vector3.one * 1.03f;

        boardTitle = UIBuild.Text("BoardTitle", page, 610, 96, 620, 40, "", 24, Cream, TextAlignmentOptions.MidlineLeft);
        board = UIBuild.Rect("Board", page, 720, 146, 400, 400);
        MarkForTutorial(board, "UC_BOARD");
        RectTransform spriteRect = UIBuild.Rect("BattleSprite", page, 0, 0, 0, 0);
        spriteRect.pivot = new Vector2(0.5f, 0.5f);
        battleSprite = UIBuild.Picture(spriteRect, null);
        aimTag = BoardTag("Can aim", 610, AimColor, false);
        hitsTag = BoardTag("Hits", 760, HitColor, true);
        boardHint = UIBuild.Text("BoardHint", page, 912, 554, 318, 44, "", 17, Soft, TextAlignmentOptions.MidlineLeft);

        picker = UIBuild.Rect("Content", UIBuild.Box("Picker", page, 610, 614, 620, 72, Wood, LightGold).transform, 0, 0, 620, 72);
        skillBar = UIBuild.Rect("SkillBar", page, 610, 702, 621, 192);

        stats = UIBuild.Rect("Content", UIBuild.Box("Stats", page, 1260, 96, 630, 150, Wood, WoodEdge).transform, 0, 0, 630, 150);
        MarkForTutorial(stats, "StatPanel");
        passiveText = LinkedText("Passive", 258, 120, 20);
        itemText = LinkedText("Item", 390, 84, 20);

        ruleCard = Instantiate(inspectCardPrefab, page, false);
        ruleCard.UseOutsideMatch(effectRegistry, ShownUnitData);
        var cardRect = (RectTransform)ruleCard.transform;
        cardRect.anchorMin = cardRect.anchorMax = cardRect.pivot = new Vector2(0f, 1f);
        cardRect.anchoredPosition = new Vector2(1260f, -486f);
        cardRect.sizeDelta = new Vector2(630f, 0f); // its height follows the text
        ruleCard.Close();

        roster = UIBuild.Rect("Roster", page, 50, 924, 1840, 134);

        var idle = new GameObject("IdlePlayer", typeof(SpriteRenderer), typeof(Animator));
        idle.transform.SetParent(transform, false);
        idleRenderer = idle.GetComponent<SpriteRenderer>();
        idleRenderer.enabled = false;
        idleAnimator = idle.GetComponent<Animator>();
        idleAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // nothing visible to be culled by
        idleAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
    }

    private Image BoardTag(string label, float x, Color color, bool hits)
    {
        Image tag = UIBuild.Box(label, page, x, 556, 140, 40, Wood, WoodEdge, 3);
        UIBuild.Box("Color", tag.transform, 12, 11, 18, 18, color, DarkEdge, 1);
        UIBuild.Text("Label", tag.transform, 38, 4, 96, 32, label, 20, Cream, TextAlignmentOptions.MidlineLeft);
        UIBuild.Button(tag, () => ShowBoard(hits));
        return tag;
    }

    private TextMeshProUGUI LinkedText(string name, float y, float height, float size)
    {
        Image box = UIBuild.Box(name, page, 1260, y, 630, height, Wood, WoodEdge);
        TextMeshProUGUI text = UIBuild.Text("Text", box.transform, 16, 12, 598, height - 24, "", size, Cream);
        text.lineSpacing = -8f;
        text.raycastTarget = true;
        text.gameObject.AddComponent<TextLinks>().clicked = ClickLink;
        return text;
    }
}
