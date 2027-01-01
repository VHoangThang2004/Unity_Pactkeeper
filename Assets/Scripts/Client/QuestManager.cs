using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The quest board (13_Quest): every quest is a note with its reward, its progress and one button. The signs on the left
/// are the sections: daily, weekly and achievements. Drawn in code on a 1920x1080 sheet; mockup in E:/ClaudeHelpers/Quests.
///   GET  /api/rewardrule/active          the quests
///   GET  /api/rewardprogress             the player's progress; the server starts old days and weeks over
///   POST /api/rewardprogress/{id}/claim  claim a finished quest
/// </summary>
public class QuestManager : MonoBehaviour
{
    // ── Data ──────────────────────────────────────────────────────────────────

    [Serializable] public class RewardConditionDto { public string field, op, value; }
    [Serializable] public class RewardDto { public string type; public int definitionId, classId, amount; } // type: Gems, Unit, Weapon, Trinket

    [Serializable]
    public class RewardRuleDto
    {
        public string id, title, description;
        public string actionType; // MatchResult, GachaPull, StoryProgress, Purchase, ShopPurchase
        public RewardConditionDto[] conditions;
        public int targetCount;
        public RewardDto reward;
        public string resetPeriod; // Lifetime, Daily, Weekly
        public int secondsUntilReset;
    }

    [Serializable] public class RewardProgressDto { public string id, ruleId; public int currentCount; public bool isCompleted, isReceived; }
    [Serializable] private class RuleList { public RewardRuleDto[] items; }
    [Serializable] private class ProgressList { public RewardProgressDto[] items; }

    public class Quest
    {
        public RewardRuleDto rule;
        public RewardProgressDto progress;
        public bool Claimed => progress != null && progress.isReceived;
        public bool Ready => progress != null && progress.isCompleted && !progress.isReceived;
    }

    public enum Section { Daily, Weekly, Achievements }

    // ── Look ──────────────────────────────────────────────────────────────────

    private const float NoteWidth = 330f, NoteHeight = 385f, LeftEdge = 262f, FirstRow = 26f, ColumnStep = 366f, RowStep = 400f, ViewTop = 236f;
    private const int Columns = 4;
    private static readonly float[] Tilts = { 1.2f, -0.8f, 0.6f, -1.3f, -0.9f, 1f, -0.7f };
    private static readonly Color32 Ink = new(0x2B, 0x1C, 0x12, 255), Soft = new(0x6A, 0x4C, 0x33, 255), Gold = new(0xFF, 0xD0, 0x50, 255), Cream = new(0xF3, 0xE6, 0xCC, 255),
        Red = new(0xA3, 0x21, 0x1A, 255), PinOn = new(0xD9, 0x30, 0x2A, 255), Faded = new(0x9A, 0x92, 0x88, 255), BarBack = new(0x3A, 0x28, 0x1C, 255), BarFill = new(0xD9, 0x91, 0x2B, 255), BarDone = new(0x4F, 0x8A, 0x4A, 255);

    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] private WeaponDefinitionRegistry weaponRegistry;
    [SerializeField] private TrinketDefinitionRegistry trinketRegistry;
    [SerializeField] private UnitPrefabRegistry unitPrefabRegistry;
    [SerializeField] private Sprite gemDefaultSprite;

    private class Note { public RectTransform rect, reward; public Vector2 target; public Image glow; public Button button; public GameObject bar; public string id; }

    private readonly List<Quest> quests = new();
    private readonly List<Note> notes = new();
    private RectTransform canvas, sheet, signs, content;
    private TextMeshProUGUI gemText, countdown;
    private Section open;
    private float loadedAt;
    private bool busy; // loading or claiming

    // ── Start ─────────────────────────────────────────────────────────────────

    private void Start()
    {
        if (!PlayerSession.IsLoggedIn) { SceneManager.LoadScene(sceneConfig.mainMenuScene); return; }
        BuildBoard();
        StartCoroutine(Load(true));
    }

    private void Update()
    {
        if (sheet == null) return;
        sheet.localScale = Vector3.one * Mathf.Min(canvas.rect.width / 1920f, canvas.rect.height / 1080f); // other screen shapes: whole sheet stays visible

        foreach (Note note in notes)
        {
            note.rect.anchoredPosition = Vector2.Lerp(note.rect.anchoredPosition, note.target, 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime));
            if (note.glow != null) note.glow.color = new Color(1f, 0.79f, 0.29f, 0.65f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f));
        }

        if (countdown == null) return;
        int left = SecondsLeft();
        countdown.text = $"New quests in {TimeLeft(left)}";
        if (left <= 0 && !busy) StartCoroutine(Load(false));
    }

    private IEnumerator Load(bool chooseSection)
    {
        busy = true;
        ComponentLoadingView.Show(sheet, "Loading Quests");
        weaponRegistry?.Init();
        trinketRegistry?.Init();
        unitPrefabRegistry?.Init();

        string rules = null, progress = null, profile = null;
        int waiting = 3;
        StartCoroutine(Get("rewardrule/active", text => { rules = text; waiting--; }));
        StartCoroutine(Get("rewardprogress", text => { progress = text; waiting--; }));
        StartCoroutine(Get("PlayerProfile", text => { profile = text; waiting--; }));
        yield return new WaitUntil(() => waiting == 0);
        ComponentLoadingView.Hide(sheet);
        busy = false;

        if (profile != null) SetGems(JsonUtility.FromJson<PlayerProfileResponse>(profile)?.gems ?? 0);
        // Without the progress every quest would look not started, so that counts as "could not load" too
        if (rules == null || progress == null) { ShowProblem(); yield break; }

        Show(JsonUtility.FromJson<RuleList>("{\"items\":" + rules + "}").items, JsonUtility.FromJson<ProgressList>("{\"items\":" + progress + "}").items, chooseSection);
    }

    private IEnumerator Get(string path, Action<string> done)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/{path}");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();
        bool ok = request.result == UnityWebRequest.Result.Success;
        if (!ok) Debug.LogError($"[Quest] Failed to load {path}: {request.error}");
        done(ok ? request.downloadHandler.text : null);
    }

    public void Show(RewardRuleDto[] rules, RewardProgressDto[] progress, bool chooseSection)
    {
        loadedAt = Time.realtimeSinceStartup;
        quests.Clear();
        foreach (RewardRuleDto rule in rules ?? new RewardRuleDto[0])
            quests.Add(new Quest { rule = rule, progress = progress?.FirstOrDefault(p => p.ruleId == rule.id) });

        // The tracker on the main menu leads to its quest; otherwise the board opens where a reward waits
        string wanted = QuestTrackPresenter.ConsumePendingFocusRuleId();
        if (chooseSection)
        {
            Quest first = quests.FirstOrDefault(q => q.rule.id == wanted) ?? quests.Where(q => q.Ready).OrderBy(q => SectionOf(q.rule)).FirstOrDefault();
            open = first != null ? SectionOf(first.rule) : quests.Any(q => SectionOf(q.rule) == Section.Daily) ? Section.Daily : Section.Achievements;
        }
        Draw(false);
    }

    // ── Rules ─────────────────────────────────────────────────────────────────

    public static Section SectionOf(RewardRuleDto rule) =>
        rule.resetPeriod == "Daily" ? Section.Daily : rule.resetPeriod == "Weekly" ? Section.Weekly : Section.Achievements;

    /// <summary>The notes of one section: ready ones first, claimed ones last. Of the story only the next chapter, so the board stays small.</summary>
    public static List<Quest> OnBoard(IEnumerable<Quest> all, Section section)
    {
        List<Quest> found = all.Where(q => SectionOf(q.rule) == section).OrderBy(q => q.Claimed ? 2 : q.Ready ? 0 : 1).ToList();
        List<Quest> chapters = found.Where(q => q.rule.actionType == "StoryProgress").OrderBy(ChapterOf).ToList();
        Quest next = chapters.FirstOrDefault(q => !q.Claimed) ?? chapters.LastOrDefault();
        return found.Where(q => q.rule.actionType != "StoryProgress" || q == next).ToList();
    }

    private static int ChapterOf(Quest quest) =>
        int.TryParse(quest.rule.conditions?.FirstOrDefault(c => c.field == "chapterId")?.value, out int chapter) ? chapter : 0;

    public static string TimeLeft(int seconds)
    {
        int minutes = Mathf.Max(1, Mathf.CeilToInt(seconds / 60f)), hours = minutes / 60;
        return hours >= 24 ? $"{hours / 24}d {hours % 24}h" : hours > 0 ? $"{hours}h {minutes % 60}m" : $"{minutes}m";
    }

    private int SecondsLeft()
    {
        Quest any = quests.FirstOrDefault(q => SectionOf(q.rule) == open);
        return any == null ? 1 : any.rule.secondsUntilReset - (int)(Time.realtimeSinceStartup - loadedAt);
    }

    // ── Drawing ───────────────────────────────────────────────────────────────

    private static Sprite Art(string name) => Resources.Load<Sprite>("UI/Quest/Quest" + name);

    private void BuildBoard()
    {
        canvas = (RectTransform)GetComponentInParent<Canvas>().rootCanvas.transform;
        sheet = UIBuild.Rect("QuestBoard", transform, 0f, 0f, 1920f, 1080f);
        sheet.anchorMin = sheet.anchorMax = sheet.pivot = new Vector2(0.5f, 0.5f);
        sheet.anchoredPosition = Vector2.zero;
        UIBuild.Picture(UIBuild.Fill("Board", sheet), Art("Board"));

        UIBuild.Text("TitleShadow", sheet, 680f, 147f, 460f, 70f, "Quests", 50f, Color.black, TextAlignmentOptions.Center);
        UIBuild.Text("Title", sheet, 680f, 143f, 460f, 70f, "Quests", 50f, Gold, TextAlignmentOptions.Center);
        RectTransform back = UIBuild.Rect("Back", sheet, 0f, 0f, 72f, 72f);
        UIBuild.Button(UIBuild.BackButton(back), Close);

        // Same place and look as the counter of RewardMoment, which covers it while the gems fly
        RectTransform counter = UIBuild.Rect("Gems", sheet, 1580f, 28f, 300f, 68f);
        Sliced(UIBuild.Picture(counter, PactkeeperUISpriteKit.OrnatePanelDarkOak), 3f);
        UIBuild.Picture(UIBuild.Rect("Gem", counter, 12f, 8f, 52f, 52f), Resources.Load<Sprite>("UI/Reward/Gems1"), true);
        gemText = UIBuild.Text("Balance", counter, 70f, 12f, 206f, 44f, "", 32f, Cream, TextAlignmentOptions.MidlineRight);

        // The notes can be scrolled when there are more than two rows
        RectTransform view = UIBuild.Rect("View", sheet, 0f, ViewTop, 1920f, 1080f - ViewTop);
        view.gameObject.AddComponent<RectMask2D>();
        view.gameObject.AddComponent<Image>().color = Color.clear; // catches the mouse wheel
        content = UIBuild.Rect("Notes", view, 0f, 0f, 1920f, 0f);
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        signs = UIBuild.Rect("Signs", sheet, 0f, 0f, 0f, 0f);
    }

    private static void Sliced(Image image, float finer)
    {
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = finer;
    }

    private void SetGems(int gems) => gemText.text = gems.ToString("N0", CultureInfo.InvariantCulture);

    private void ShowProblem()
    {
        UIBuild.Clear(content);
        notes.Clear();
        countdown = null;
        content.sizeDelta = new Vector2(1920f, 500f);
        UIBuild.Text("Problem", content, 460f, 170f, 1000f, 60f, "Could not load the quests.", 34f, Cream, TextAlignmentOptions.Center);
        TextButton(content, 850f, 250f, 220f, 66f, "Try again", true, () => { if (!busy) StartCoroutine(Load(true)); });
    }

    private void Draw(bool slide)
    {
        UIBuild.Clear(signs);
        foreach (Section section in Enum.GetValues(typeof(Section))) DrawSign(section);

        Dictionary<string, Vector2> before = notes.ToDictionary(n => n.id, n => n.rect.anchoredPosition);
        UIBuild.Clear(content);
        notes.Clear();
        countdown = null;

        List<Quest> shown = OnBoard(quests, open);
        for (int i = 0; i < shown.Count; i++)
        {
            Note note = DrawNote(shown[i], i);
            if (slide && before.TryGetValue(note.id, out Vector2 from)) note.rect.anchoredPosition = from;
        }

        float bottom = FirstRow + (shown.Count + Columns - 1) / Columns * RowStep;
        if (shown.Count == 0) UIBuild.Text("Empty", content, 460f, 200f, 1000f, 60f, "No quests here right now.", 34f, Cream, TextAlignmentOptions.Center);
        else if (open != Section.Achievements)
        {
            countdown = UIBuild.Text("Countdown", content, LeftEdge + 8f, bottom + 14f, 1300f, 44f, "", 32f, Gold);
            UIBuild.Text("Unclaimed", content, LeftEdge + 8f, bottom + 58f, 1300f, 36f, "Rewards you forget to claim wait in your mailbox for 7 days.", 24f, Cream);
            bottom += 110f;
        }
        content.sizeDelta = new Vector2(1920f, bottom);
        if (!slide) content.anchoredPosition = Vector2.zero;
    }

    private void DrawSign(Section section)
    {
        bool on = section == open;
        List<Quest> all = quests.Where(q => SectionOf(q.rule) == section).ToList();
        RectTransform rect = UIBuild.Rect(section.ToString(), signs, 12f, 300f + (int)section * 122f, on ? 240f : 222f, 104f);
        Image wood = UIBuild.Picture(rect, on ? PactkeeperUISpriteKit.OrnateBtnGold : PactkeeperUISpriteKit.OrnateBtnWood);
        Sliced(wood, 1f);
        UIBuild.Text("Name", rect, 22f, 16f, 186f, 40f, section.ToString(), 29f, on ? Ink : Cream, TextAlignmentOptions.MidlineLeft);
        UIBuild.Text("Done", rect, 22f, 54f, 186f, 32f, $"{all.Count(q => q.Claimed)} / {all.Count} done", 21f, on ? Ink : new Color32(0xC0, 0xAD, 0x90, 255), TextAlignmentOptions.MidlineLeft);

        int ready = all.Count(q => q.Ready);
        if (ready > 0)
        {
            RectTransform dot = UIBuild.Rect("Ready", rect, rect.sizeDelta.x - 26f, -12f, 40f, 40f);
            UIBuild.Picture(dot, Art("Count"));
            UIBuild.Text("Number", dot, 0f, 0f, 40f, 40f, ready.ToString(), 24f, Color.white, TextAlignmentOptions.Center);
        }
        UIBuild.Button(wood, () =>
        {
            if (busy || open == section) return;
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.TabOpen);
            open = section;
            Draw(false);
        });
    }

    private Note DrawNote(Quest quest, int index)
    {
        RewardRuleDto rule = quest.rule;
        Color paper = quest.Claimed ? Faded : Color.white;
        RectTransform rect = UIBuild.Rect("Note", content, 0f, 0f, NoteWidth, NoteHeight);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.localRotation = Quaternion.Euler(0f, 0f, Tilts[index % Tilts.Length]);
        var note = new Note { rect = rect, id = rule.id, target = new Vector2(LeftEdge + index % Columns * ColumnStep + NoteWidth / 2f, -(FirstRow + index / Columns * RowStep + NoteHeight / 2f)) };
        rect.anchoredPosition = note.target;
        notes.Add(note);

        Sprite art = Art(index % 2 == 0 ? "NoteA" : "NoteB");
        UIBuild.Picture(UIBuild.Rect("Shadow", rect, 5f, 9f, NoteWidth, NoteHeight), art).color = new Color(0f, 0f, 0f, 0.5f);
        if (quest.Ready) note.glow = UIBuild.Picture(UIBuild.Fill("Glow", rect, -9f), art);
        UIBuild.Picture(UIBuild.Fill("Paper", rect), art).color = paper;

        UIBuild.Text("Title", rect, 34f, 38f, 262f, 38f, TitleOf(rule), 27f, Ink, TextAlignmentOptions.Center);
        UIBuild.Text("Text", rect, 30f, 76f, 270f, 54f, rule.description, 21f, quest.Claimed ? Ink : Soft, TextAlignmentOptions.Top);
        note.reward = DrawReward(rect, rule.reward, paper);

        if (quest.Claimed) { Stamp(rect); return note; }

        int target = Mathf.Max(1, rule.targetCount), count = Mathf.Clamp(quest.progress?.currentCount ?? 0, 0, target);
        RectTransform bar = UIBuild.Box("Progress", rect, 40f, 262f, 250f, 24f, BarBack, Ink, 3f).rectTransform;
        note.bar = bar.gameObject;
        UIBuild.Box("Bar", bar, 3f, 3f, 244f * count / target, 18f, quest.Ready ? BarDone : BarFill, quest.Ready ? BarDone : BarFill, 0f);
        UIBuild.Text("Count", bar, 0f, -4f, 250f, 32f, $"{count} / {target}", 20f, Color.white, TextAlignmentOptions.Center);

        note.button = TextButton(rect, 75f, 300f, 180f, 60f, quest.Ready ? "Claim" : "Go", quest.Ready, () =>
        {
            if (busy) return;
            if (quest.Ready) StartCoroutine(Claim(quest, note));
            else QuestTrackPresenter.Go(rule.actionType, sceneConfig, null);
        });
        if (!quest.Ready) DrawPin(rect, rule);
        return note;
    }

    private RectTransform DrawReward(RectTransform note, RewardDto reward, Color tint)
    {
        if (IsGems(reward))
        {
            RectTransform gem = UIBuild.Rect("Gem", note, 78f, 154f, 62f, 58f);
            UIBuild.Picture(gem, gemDefaultSprite, true).color = tint;
            UIBuild.Text("Amount", note, 152f, 150f, 150f, 66f, (reward?.amount ?? 0).ToString("N0", CultureInfo.InvariantCulture), 44f, Ink, TextAlignmentOptions.MidlineLeft);
            return gem;
        }
        RectTransform icon = UIBuild.Rect("Icon", note, 121f, 132f, 88f, 88f);
        UIBuild.Picture(icon, RewardIcon(reward), true).color = tint;
        UIBuild.Text("Item", note, 34f, 222f, 262f, 32f, (reward.type == "Unit" ? "New unit: " : "") + RewardName(reward), 22f, Ink, TextAlignmentOptions.Center);
        return icon;
    }

    /// <summary>The pin shows this quest on the main menu.</summary>
    private void DrawPin(RectTransform note, RewardRuleDto rule)
    {
        bool on = QuestTrackPresenter.IsTracking(rule.id);
        RectTransform area = UIBuild.Rect("Pin", note, 270f, 10f, 48f, 48f);
        var hit = area.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        Image pin = UIBuild.Picture(UIBuild.Rect("Picture", area, 10f, 10f, 28f, 28f), Art("Pin"));
        Color normal = on ? PinOn : new Color32(0x6A, 0x4C, 0x33, 0x90);
        pin.color = normal;

        RectTransform tip = UIBuild.Rect("Tip", area, -230f, -34f, 300f, 40f);
        UIBuild.Box("Box", tip, 0f, 0f, 300f, 40f, new Color32(0x24, 0x16, 0x12, 255), Soft);
        UIBuild.Text("Text", tip, 8f, 4f, 284f, 32f, on ? "Shown on the main menu" : "Show on the main menu", 21f, Cream, TextAlignmentOptions.Center);
        tip.gameObject.SetActive(false);
        area.gameObject.AddComponent<PointerOver>().changed = over =>
        {
            pin.color = over && !on ? (Color)Soft : normal;
            tip.gameObject.SetActive(over);
            if (over) note.SetAsLastSibling(); // the hint lies over the neighbour
        };
        UIBuild.Button(hit, () =>
        {
            if (busy) return;
            if (on) QuestTrackPresenter.Forget();
            else QuestTrackPresenter.Remember(rule.id, rule.actionType, string.IsNullOrWhiteSpace(rule.description) ? TitleOf(rule) : rule.description);
            Draw(true);
        });
    }

    private static RectTransform Stamp(RectTransform note)
    {
        RectTransform stamp = UIBuild.Rect("Stamp", note, 55f, 268f, 220f, 76f);
        stamp.pivot = new Vector2(0.5f, 0.5f);
        stamp.anchoredPosition = new Vector2(165f, -306f);
        stamp.localRotation = Quaternion.Euler(0f, 0f, 9f);
        UIBuild.Picture(stamp, Art("Stamp")).color = Red;
        UIBuild.Text("Text", stamp, 10f, 8f, 200f, 60f, "Claimed", 46f, Red, TextAlignmentOptions.Center);
        return stamp;
    }

    private static Button TextButton(Transform parent, float x, float y, float width, float height, string text, bool gold, Action onClick)
    {
        RectTransform rect = UIBuild.Rect(text, parent, x, y, width, height);
        Image image = UIBuild.Picture(rect, gold ? PactkeeperUISpriteKit.OrnateBtnGold : PactkeeperUISpriteKit.OrnateBtnWood);
        Sliced(image, 1f);
        UIBuild.Text("Text", rect, 16f, 4f, width - 32f, height - 8f, text, 27f, gold ? Ink : Cream, TextAlignmentOptions.Center);
        return UIBuild.Button(image, onClick);
    }

    // ── Claim ─────────────────────────────────────────────────────────────────

    private IEnumerator Claim(Quest quest, Note note)
    {
        busy = true;
        note.button.gameObject.SetActive(false);

        using var request = new UnityWebRequest($"{config.backendUrl}/api/rewardprogress/{quest.progress.id}/claim", "POST");
        request.uploadHandler = new UploadHandlerRaw(new byte[0]);
        request.downloadHandler = new DownloadHandlerBuffer();
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Quest] Claim failed: {request.error} {request.downloadHandler.text}");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Error);
            CombatActionNoticeUI.Show("Could not claim the reward. The board was refreshed.", CombatNoticeTone.Error, playSoftSfx: false);
            yield return Load(false); // the day may be over, or it was claimed elsewhere
            yield break;
        }

        quest.progress.isReceived = true;
        if (QuestTrackPresenter.IsTracking(quest.rule.id)) QuestTrackPresenter.Forget();

        RewardDto reward = quest.rule.reward;
        int gems = IsGems(reward) ? reward?.amount ?? 0 : 0, balance = -1;
        if (gems > 0)
        {
            using var profile = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile");
            config.SetHeaders(profile, PlayerSession.Token);
            profile.timeout = 3; // without the balance only the text shows
            yield return profile.SendWebRequest();
            if (profile.result == UnityWebRequest.Result.Success)
                balance = JsonUtility.FromJson<PlayerProfileResponse>(profile.downloadHandler.text)?.gems ?? -1;
        }
        RewardMoment.Quick(note.reward, gems > 0 ? $"+{gems} Gems" : reward.amount > 1 ? $"{RewardName(reward)} x{reward.amount}" : $"+1 {RewardName(reward)}", RewardIcon(reward), gems, balance);
        yield return new WaitForSecondsRealtime(1.2f);
        if (balance >= 0) SetGems(balance);

        note.bar.SetActive(false);
        RectTransform stamp = Stamp(note.rect);
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.18f)
        {
            stamp.localScale = Vector3.one * Mathf.Lerp(2.2f, 1f, t * t);
            yield return null;
        }
        stamp.localScale = Vector3.one;
        yield return new WaitForSecondsRealtime(0.65f);
        busy = false;
        Draw(true);
    }

    private void Close()
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Cancel);
        UISceneTransition.LoadScene(sceneConfig.mainMenuScene);
    }

    // ── Rewards ───────────────────────────────────────────────────────────────

    private static bool IsGems(RewardDto reward) => reward == null || string.IsNullOrEmpty(reward.type) || reward.type == "Gems";

    /// <summary>"Chapter 1 Clear: The Iron Wall" is too long for a note and the text below says the rest.</summary>
    public static string TitleOf(RewardRuleDto rule)
    {
        string title = string.IsNullOrWhiteSpace(rule.title) ? "Quest" : rule.title;
        int colon = rule.actionType == "StoryProgress" ? title.IndexOf(": ", StringComparison.Ordinal) : -1;
        return colon >= 0 ? title.Substring(colon + 2) : title;
    }

    private Sprite RewardIcon(RewardDto reward)
    {
        Sprite icon = IsGems(reward) ? null : reward.type switch
        {
            "Unit" => UnitPicture(reward.definitionId),
            "Weapon" => weaponRegistry != null ? weaponRegistry.GetIcon(reward.definitionId) : null,
            "Trinket" => trinketRegistry != null ? trinketRegistry.GetIcon(reward.definitionId) : null,
            _ => null
        };
        return icon != null ? icon : gemDefaultSprite;
    }

    private Sprite UnitPicture(int id)
    {
        GameObject prefab = unitPrefabRegistry != null ? unitPrefabRegistry.Get(id) : null;
        return prefab != null && prefab.TryGetComponent(out ClientUnit unit) ? unit.unitImg : null;
    }

    private string RewardName(RewardDto reward) => IsGems(reward) ? "Gems" : reward.type switch
    {
        "Weapon" => weaponRegistry?.GetDefinition(reward.definitionId)?.name ?? "Weapon",
        "Trinket" => trinketRegistry?.GetDefinition(reward.definitionId)?.name ?? "Trinket",
        "Unit" => unitPrefabRegistry?.GetName(reward.definitionId) ?? "Unit",
        _ => reward.type
    };
}
