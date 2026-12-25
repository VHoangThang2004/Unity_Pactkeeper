using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The story map (10_StoryProgress): chapters on the left, the chapter's battles on its picture, and one bar with how to
/// win and lose and the Play button. Drawn in code on a 1920x1080 sheet; mockup in Docs/StoryMapPreview.html.
/// Sprites and battle rules are filled in by SRPG/Build Story Map.
/// </summary>
public class StoryMapScreen : MonoBehaviour
{
    [Serializable] public class SceneDto { public int sceneId; public string type, description; }
    [Serializable] public class ChapterDto { public int chapterId; public string title; public SceneDto[] scenes; }
    [Serializable] public class ProgressDto { public int chapterId, sceneId; public bool isCompleted, isChapterCompleted; }
    [Serializable] private class ChapterList { public ChapterDto[] items; }
    [Serializable] private class ProgressList { public ProgressDto[] items; }

    /// <summary>How a battle is won and lost, copied from its encounter and plot.</summary>
    [Serializable] public struct BattleRule { public int chapterId, sceneId; public string goal; public int lastInstant, maxDeaths, pick; }

    public enum State { Locked, Next, Done }

    // Menu lessons that can be read again. The gacha one (13) is left out: a pull can't be repeated
    private static readonly (int sceneId, string name, string text, Vector2 at)[] Lessons =
    {
        (14, "Lineup", "Choose your units and where they stand.", new(1755, 290)),
        (15, "Equipment", "Give your units weapons and trinkets.", new(1755, 500)),
    };

    // Battles on the road of the chapter's picture. A chapter with more battles gets a winding path (NodeAt)
    private static readonly Vector2[][] Roads =
    {
        new Vector2[0],
        new Vector2[] { new(560, 790), new(800, 715), new(1020, 655), new(1240, 590), new(1470, 520) },
        new Vector2[] { new(1045, 795), new(890, 570) },
        new Vector2[] { new(1060, 775), new(1325, 585) },
        new Vector2[] { new(960, 740) },
    };

    private static readonly Color32 Gold = new(0xFF, 0xD8, 0x70, 255), Edge = new(0xE2, 0xB8, 0x5C, 255), Wood = new(0x3A, 0x26, 0x18, 255),
        Ink = new(0x1A, 0x10, 0x0C, 255), Cream = new(0xFF, 0xF6, 0xD6, 255), Faint = new(0xA7, 0x9B, 0x88, 255), Danger = new(0xFF, 0xB1, 0xA0, 255), Blue = new(0x58, 0xB8, 0xFF, 255);

    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] private GameObject loadingIndicator, emptyState;
    [SerializeField] private RectTransform canvas;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Sprite[] backgrounds, covers; // by chapter
    [SerializeField] private Sprite nodeDone, nodeOpen, lockIcon, bookIcon, arrowIcon, glow, fade;
    [SerializeField] private BattleRule[] rules;

    private ChapterDto[] chapters;
    private ProgressDto progress;
    private int shownChapter, selected; // indexes into chapters and its scenes
    private RectTransform sheet, nextArrow;
    private float nextArrowY;
    private string problem;
    private bool starting;
    private Sprite nodeLocked, bookLocked;
    private readonly Dictionary<Sprite, Sprite> greyCovers = new();

    private void Start()
    {
        if (!PlayerSession.IsLoggedIn) { SceneManager.LoadScene(sceneConfig.mainMenuScene); return; }
        emptyState.SetActive(false);
        StartCoroutine(Load());
    }

    private IEnumerator Load()
    {
        loadingIndicator.SetActive(true);
        string chapterJson = null, progressJson = null;
        int open = 2;
        StartCoroutine(Get("chapterconfig", json => { chapterJson = json; open--; }));
        StartCoroutine(Get("story/progress/all", json => { progressJson = json; open--; }));
        yield return new WaitUntil(() => open == 0);
        loadingIndicator.SetActive(false);

        ChapterDto[] found = chapterJson == null ? null : JsonUtility.FromJson<ChapterList>(chapterJson).items;
        // Without the progress every battle would look locked, so that counts as "could not load" too
        if (found == null || found.Length == 0 || progressJson == null) { emptyState.SetActive(true); yield break; }
        Show(found, JsonUtility.FromJson<ProgressList>(progressJson).items);
    }

    private IEnumerator Get(string path, Action<string> onDone)
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/{path}");
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();
        bool ok = request.result == UnityWebRequest.Result.Success;
        if (!ok) Debug.LogError($"[StoryMap] Failed to load {path}: {request.error}");
        onDone(ok ? "{\"items\":" + request.downloadHandler.text + "}" : null);
    }

    public void Show(ChapterDto[] all, ProgressDto[] saved)
    {
        chapters = all.OrderBy(c => c.chapterId).ToArray();
        foreach (ChapterDto c in chapters)
            c.scenes = (c.scenes ?? new SceneDto[0]).Where(s => IsBattle(s) || LessonOf(c, s) >= 0).OrderBy(s => s.sceneId).ToArray();
        progress = (saved ?? new ProgressDto[0]).OrderByDescending(p => p.chapterId).ThenByDescending(p => p.sceneId).FirstOrDefault() ?? new ProgressDto();
        nodeLocked = UIBuild.Repaint(nodeOpen, Grey);
        bookLocked = UIBuild.Repaint(bookIcon, Grey);

        sheet = UIBuild.Rect("StoryMap", canvas, 0f, 0f, 1920f, 1080f);
        sheet.anchorMin = sheet.anchorMax = sheet.pivot = new Vector2(0.5f, 0.5f);
        sheet.anchoredPosition = Vector2.zero;
        loadingIndicator.transform.SetAsLastSibling();
        OpenChapter(Mathf.Max(0, Array.FindIndex(chapters, c => c.chapterId == progress.chapterId)));
    }

    private void Update()
    {
        if (sheet == null) return;
        sheet.localScale = Vector3.one * Mathf.Min(canvas.rect.width / 1920f, canvas.rect.height / 1080f); // other screen shapes: whole sheet stays visible
        if (nextArrow != null)
            nextArrow.anchoredPosition = new Vector2(nextArrow.anchoredPosition.x, -nextArrowY - 9f * Mathf.PingPong(Time.unscaledTime / 0.6f, 1f));
    }

    // -------------------------------------------------------
    // Rules
    // -------------------------------------------------------

    private static bool IsBattle(SceneDto s) => string.Equals(s.type, "Battle", StringComparison.OrdinalIgnoreCase);
    private static int LessonOf(ChapterDto c, SceneDto s) => c.chapterId != 0 || IsBattle(s) ? -1 : Array.FindIndex(Lessons, l => l.sceneId == s.sceneId);
    private static Color32 Grey(Color32 p)
    {
        byte g = (byte)((0.3f * p.r + 0.59f * p.g + 0.11f * p.b) * 0.6f);
        return new Color32(g, g, g, p.a);
    }

    /// <param name="scenes">the chapter's scenes on the map, by id</param>
    public static State StateOf(ProgressDto p, int chapterId, SceneDto[] scenes, int index)
    {
        if (chapterId < p.chapterId || (chapterId == p.chapterId && p.isChapterCompleted)) return State.Done;
        if (chapterId > p.chapterId) return State.Locked;
        int id = scenes[index].sceneId;
        if (id < p.sceneId || (id == p.sceneId && p.isCompleted)) return State.Done;
        // Same limit as the backend (PrepareSelectedSceneAsync): the current scene, or the one after it once it is won
        int firstBattle = scenes.First(IsBattle).sceneId;
        return id <= Mathf.Max(firstBattle, p.isCompleted ? p.sceneId + 1 : p.sceneId) ? State.Next : State.Locked;
    }

    private State StateAt(int chapter, int index) => StateOf(progress, chapters[chapter].chapterId, chapters[chapter].scenes, index);

    private string NameOf(ChapterDto c, SceneDto s)
    {
        int lesson = LessonOf(c, s);
        return lesson >= 0 ? Lessons[lesson].name : Regex.Replace(s.description ?? "", @"^\s*\d+\.\d+\s*-\s*", "");
    }

    public static string LoseText(BattleRule r)
    {
        string time = $"Instant {r.lastInstant + 1} begins";
        if (r.chapterId == 0) return $"Lose: {time}"; // dummies don't hit back
        string deaths = r.maxDeaths < 0 ? "all your units fall" : r.maxDeaths == 0 ? "one of your units falls" : $"{r.maxDeaths + 1} of your units fall";
        return $"Lose: {deaths}, or {time}";
    }

    private static Vector2 NodeAt(int chapterId, int index, int battles)
    {
        if (chapterId < Roads.Length && battles <= Roads[chapterId].Length) return Roads[chapterId][index];
        int row = index / 4, column = row % 2 == 0 ? index % 4 : 3 - index % 4, rows = (battles + 3) / 4;
        return new Vector2(420f + 350f * column, 776f - row * (rows > 3 ? 462f / (rows - 1) : 231f));
    }

    // -------------------------------------------------------
    // Drawing
    // -------------------------------------------------------

    private void OpenChapter(int index)
    {
        shownChapter = index;
        int count = chapters[index].scenes.Length;
        int next = Enumerable.Range(0, count).Where(i => StateAt(index, i) == State.Next).DefaultIfEmpty(0).First();
        selected = next;
        problem = null;
        Draw();
    }

    private void Draw()
    {
        ChapterDto chapter = chapters[shownChapter];
        SceneDto[] scenes = chapter.scenes;
        int battles = scenes.Count(IsBattle);
        UIBuild.Clear(sheet);
        nextArrow = null;

        Sprite back = chapter.chapterId < backgrounds.Length ? backgrounds[chapter.chapterId] : null;
        UIBuild.Picture(UIBuild.Fill("Picture", sheet), back);
        Flat("Shade", 0f, 0f, 1920f, 1080f, new Color32(0x0D, 0x08, 0x10, 0x38));
        Flat("ShadeLeft", 0f, 0f, 460f, 1080f, new Color32(0x0D, 0x08, 0x10, 0xB0)).sprite = fade;
        Image top = Flat("ShadeTop", 1920f, 0f, 190f, 1920f, new Color32(0x0D, 0x08, 0x10, 0xC0)); // the same soft edge, turned
        top.sprite = fade;
        top.rectTransform.localEulerAngles = new Vector3(0f, 0f, -90f);

        Image exit = UIBuild.Box("Back", sheet, 28f, 24f, 60f, 60f, Wood, Edge, 4f);
        Image left = UIBuild.Picture(UIBuild.Rect("Arrow", exit.transform, 28f, -30f, 34f, 18f), arrowIcon);
        left.color = Cream;
        left.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        left.rectTransform.anchoredPosition = new Vector2(28f, -30f);
        left.rectTransform.localEulerAngles = new Vector3(0f, 0f, -90f);
        UIBuild.Button(exit, () => SceneManager.LoadScene(sceneConfig.mainMenuScene));

        string title = Regex.Replace(chapter.title ?? "", @"^\s*Chapter\s+\d+\s*[-:]\s*", "");
        Text(sheet, 300f, 16f, 1500f, 56f, title == "" ? $"Chapter {chapter.chapterId}" : $"Chapter {chapter.chapterId}: {title}", 46f, Gold);
        int won = Won(shownChapter);
        Text(sheet, 302f, 72f, 900f, 34f, battles == 0 ? "Coming soon" : won == battles ? "All battles won" : $"{won} of {battles} battles won", 26f, Cream);

        for (int i = 0; i < chapters.Length; i++) DrawChapter(i);
        if (scenes.Length == 0) return;

        for (int i = 1; i < scenes.Length; i++)
            if (IsBattle(scenes[i]) || IsBattle(scenes[i - 1])) DrawPath(At(i - 1), At(i), StateAt(shownChapter, i - 1) == State.Done);
        for (int i = 0; i < scenes.Length; i++)
            if (i != selected) DrawNode(i, At(i));
        DrawNode(selected, At(selected)); // last, so its glow and name are on top
        DrawBar();

        Vector2 At(int i)
        {
            int lesson = LessonOf(chapter, scenes[i]);
            return lesson >= 0 ? Lessons[lesson].at : NodeAt(chapter.chapterId, i, battles);
        }
    }

    private int Won(int chapter) => Enumerable.Range(0, chapters[chapter].scenes.Length).Count(i => IsBattle(chapters[chapter].scenes[i]) && StateAt(chapter, i) == State.Done);

    private void DrawChapter(int index)
    {
        ChapterDto c = chapters[index];
        bool locked = c.chapterId > progress.chapterId, open = index == shownChapter;
        float step = Mathf.Min(190f, 950f / chapters.Length), height = step - 18f;
        Image box = UIBuild.Box($"Chapter{c.chapterId}", sheet, 36f, 112f + index * step, 200f, height, Ink, open ? Gold : new Color32(0x6B, 0x4A, 0x2C, 255), 4f);

        RectTransform window = UIBuild.Fill("Window", box.transform, 4f);
        window.gameObject.AddComponent<RectMask2D>();
        Sprite cover = c.chapterId < covers.Length ? covers[c.chapterId] : null;
        if (cover != null)
        {
            if (locked && !greyCovers.TryGetValue(cover, out Sprite grey)) greyCovers[cover] = UIBuild.Repaint(cover, Grey);
            float h = 192f * cover.rect.height / cover.rect.width;
            UIBuild.Picture(UIBuild.Rect("Cover", window, 0f, -(h - height) * 0.35f, 192f, h), locked ? greyCovers[cover] : cover);
        }
        Image strip = Flat("Name", 4f, height - 40f, 192f, 36f, new Color32(0x22, 0x14, 0x1A, 0xE8), box.transform);
        Text(strip.transform, 8f, 0f, 120f, 36f, $"Chapter {c.chapterId}", 19f, locked ? Faint : Cream, TextAlignmentOptions.Left);
        if (locked) UIBuild.Picture(UIBuild.Rect("Lock", strip.transform, 166f, 7f, 18f, 22f), lockIcon);
        else Text(strip.transform, 110f, 0f, 75f, 36f, $"{Won(index)}/{c.scenes.Count(IsBattle)}", 19f, Gold, TextAlignmentOptions.Right);

        if (open)
        {
            Image pointer = UIBuild.Picture(UIBuild.Rect("Pointer", sheet, 0f, 0f, 36f, 20f), arrowIcon);
            pointer.color = Gold;
            pointer.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            pointer.rectTransform.anchoredPosition = new Vector2(248f, -(112f + index * step + height / 2f));
            pointer.rectTransform.localEulerAngles = new Vector3(0f, 0f, 90f);
        }
        UIBuild.Button(box, () => OpenChapter(index));
    }

    private void DrawPath(Vector2 from, Vector2 to, bool walked)
    {
        Vector2 way = to - from;
        for (float d = 72f; d < way.magnitude - 60f; d += 40f)
        {
            Vector2 at = from + way.normalized * d;
            Image dash = UIBuild.Box("Dash", sheet, at.x, at.y, 22f, 17f, walked ? Gold : Faint, Ink, 4f);
            dash.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            dash.rectTransform.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
        }
    }

    private void DrawNode(int index, Vector2 at)
    {
        ChapterDto chapter = chapters[shownChapter];
        SceneDto scene = chapter.scenes[index];
        State state = StateAt(shownChapter, index);
        bool battle = IsBattle(scene), chosen = index == selected;
        Vector2 size = battle ? new Vector2(104f, 120f) : new Vector2(92f, 84f);

        RectTransform node = UIBuild.Rect($"Scene{scene.sceneId}", sheet, at.x, at.y, size.x, size.y);
        node.pivot = new Vector2(0.5f, 0.5f);
        node.localScale = Vector3.one * (chosen ? 1.16f : 1f);
        if (chosen && state != State.Locked)
            UIBuild.Picture(UIBuild.Rect("Glow", node, -42f, -42f, size.x + 84f, size.y + 84f), glow).color = new Color32(0xFF, 0xE0, 0x7A, 0x90);

        bool done = state == State.Done;
        Sprite art = battle ? (done ? nodeDone : state == State.Next ? nodeOpen : nodeLocked) : (state == State.Locked ? bookLocked : bookIcon);
        Image picture = UIBuild.Picture(UIBuild.Rect("Art", node, 0f, 0f, size.x, size.y), art);
        UIBuild.Button(picture, () => Choose(index));
        if (battle && done) Text(node, 22f, 90f, 60f, 28f, $"{chapter.chapterId}.{scene.sceneId}", 23f, Cream, TextAlignmentOptions.Center);
        else if (battle) Text(node, 0f, 0f, size.x, size.y - 4f, scene.sceneId.ToString(), 52f, state == State.Next ? new Color32(0xFF, 0xE9, 0xA8, 255) : Faint, TextAlignmentOptions.Center);

        string name = NameOf(chapter, scene);
        Image plate = Flat("Name", size.x / 2f, size.y + 6f, 100f, 38f, chosen ? Gold : new Color32(0x1A, 0x10, 0x0C, 0xE6), node);
        plate.rectTransform.pivot = new Vector2(0.5f, 1f);
        TextMeshProUGUI label = Text(plate.transform, 0f, 0f, 400f, 38f, name, 24f, chosen ? Ink : state == State.Locked ? Faint : Cream, TextAlignmentOptions.Center);
        float width = Mathf.Ceil(label.GetPreferredValues(name).x) + 22f;
        plate.rectTransform.sizeDelta = label.rectTransform.sizeDelta = new Vector2(width, 38f);

        if (state == State.Next)
        {
            Image arrow = UIBuild.Picture(UIBuild.Rect("NextArrow", node, size.x / 2f, 0f, 39f, 21f), arrowIcon);
            arrow.color = Blue;
            arrow.rectTransform.pivot = new Vector2(0.5f, 1f);
            nextArrow = arrow.rectTransform;
            nextArrowY = -40f;
        }
    }

    private void DrawBar()
    {
        ChapterDto chapter = chapters[shownChapter];
        SceneDto scene = chapter.scenes[selected];
        State state = StateAt(shownChapter, selected);
        int lesson = LessonOf(chapter, scene);
        string name = NameOf(chapter, scene), win, lose = "";
        if (lesson >= 0) win = Lessons[lesson].text;
        else
        {
            BattleRule rule = Array.Find(rules, r => r.chapterId == chapter.chapterId && r.sceneId == scene.sceneId);
            win = rule.goal == null ? "" : $"Win: {rule.goal}" + (rule.pick > 0 ? $". You place {rule.pick} units first" : "");
            lose = rule.goal == null ? "" : LoseText(rule);
        }
        if (state == State.Locked) (win, lose) = (LockedText(), "");
        if (problem != null) (win, lose) = ("", problem);

        Image bar = UIBuild.Box("Bar", sheet, 274f, 916f, 1612f, 138f, Wood, Edge, 4f);
        bar.gameObject.AddComponent<TutorialTarget>().Configure("StoryBar"); // C0_S15 explains them the first time
        Text(bar.transform, 28f, 10f, 1200f, 48f, lesson >= 0 ? $"Lesson: {name}" : $"{chapter.chapterId}.{scene.sceneId}  {name}", 38f, Gold);
        Text(bar.transform, 28f, 60f, 1200f, 34f, win, 27f, Cream);
        Text(bar.transform, 28f, 94f, 1200f, 34f, lose, 27f, Danger);

        bool locked = state == State.Locked;
        Image play = UIBuild.Box("Play", bar.transform, 1284f, 19f, 300f, 100f, locked ? new Color32(0x5A, 0x55, 0x4E, 255) : new Color32(0xE6, 0xAD, 0x3B, 255),
            locked ? new Color32(0x77, 0x71, 0x68, 255) : new Color32(0xFF, 0xE0, 0x8A, 255), 5f);
        string label = starting ? "LOADING..." : locked ? "LOCKED" : state == State.Done ? (lesson >= 0 ? "READ AGAIN" : "PLAY AGAIN") : "PLAY";
        Text(play.transform, 10f, 0f, 280f, 100f, label, label == "PLAY" ? 42f : 34f, new Color32(0x2A, 0x1A, 0x10, 255), TextAlignmentOptions.Center);
        if (!locked) UIBuild.Button(play, Play);
        play.gameObject.AddComponent<TutorialTarget>().Configure("StoryPlay");
    }

    // The battle to win before the selected one
    private string LockedText()
    {
        int c = shownChapter, i = selected - 1;
        while (i >= 0 && !IsBattle(chapters[c].scenes[i])) i--;
        if (i < 0 && c > 0) i = Array.FindLastIndex(chapters[--c].scenes, IsBattle);
        if (i < 0) return "Locked.";
        SceneDto s = chapters[c].scenes[i];
        return StateAt(c, i) == State.Done ? "Locked. Continue the story to get here." : $"Locked. First win {chapters[c].chapterId}.{s.sceneId} {NameOf(chapters[c], s)}.";
    }

    private Image Flat(string name, float x, float y, float width, float height, Color color, Transform parent = null)
    {
        Image image = UIBuild.Rect(name, parent != null ? parent : sheet, x, y, width, height).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private TextMeshProUGUI Text(Transform parent, float x, float y, float width, float height, string content, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
    {
        TextMeshProUGUI text = UIBuild.Text("Text", parent, x, y, width, height, content, size, color, align);
        text.font = font;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        return text;
    }

    // -------------------------------------------------------
    // Playing
    // -------------------------------------------------------

    private void Choose(int index)
    {
        if (starting) return;
        if (index == selected && StateAt(shownChapter, index) != State.Locked) { Play(); return; } // a second click starts it
        selected = index;
        problem = null;
        Draw();
    }

    private void Play()
    {
        if (!starting) StartCoroutine(StartScene(chapters[shownChapter].chapterId, chapters[shownChapter].scenes[selected].sceneId, StateAt(shownChapter, selected) == State.Done));
    }

    private IEnumerator StartScene(int chapterId, int sceneId, bool replay)
    {
        starting = true;
        problem = null;
        Draw();
        PlayerSession.IsStoryReplay = replay; // a replay never touches the saved progress
        PlayerSession.IsAutoResumed = false;

        bool ok = false;
        yield return StoryClient.StartSelectedStoryMatch(config, chapterId, sceneId, false, _ => ok = true); // also sets the match and CanSkipOrExitStory
        if (!ok)
        {
            starting = false;
            PlayerSession.IsStoryReplay = false;
            problem = "Couldn't start it. Please try again in a moment.";
            Draw();
            yield break;
        }

        var network = Unity.Netcode.NetworkManager.Singleton;
        if (network != null && network.IsListening)
        {
            network.Shutdown();
            yield return new WaitUntil(() => network == null || !network.IsListening);
        }
        string scene = $"C{chapterId}_S{sceneId}";
        SceneManager.LoadScene(Application.CanStreamedLevelBeLoaded(scene) ? scene : sceneConfig.clientMatch);
    }
}
