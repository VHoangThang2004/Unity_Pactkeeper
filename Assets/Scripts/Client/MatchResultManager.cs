using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// The screen after a match against another player: result, best unit, both teams, who fell when, and what it earned.
/// Positions as in the preview (E:/ClaudeHelpers/BattleResult, layout B), on a 1920 x 1080 stage in the middle of the screen.
/// </summary>
public class MatchResultManager : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] private float retryInterval = 2f;
    [SerializeField] private int maxRetries = 10;

    [Header("Art")]
    [SerializeField] private RectTransform canvasRoot;
    [SerializeField] private Image background;
    [SerializeField] private UnitPrefabRegistry units;
    [SerializeField] private Sprite victoryBackground;
    [SerializeField] private Sprite defeatBackground;
    [SerializeField] private Sprite drawBackground;
    [SerializeField] private Sprite[] rankBadges;
    [SerializeField] private Sprite gem;

    [Header("Music (phát 1 lần, không loop)")]
    [SerializeField] private AudioClip victoryMusic;
    [SerializeField] private AudioClip defeatMusic;
    [SerializeField] private AudioClip drawMusic;

    private static readonly Color Mine = new Color32(0x5B, 0x9B, 0xE0, 0xFF);
    private static readonly Color Foe = new Color32(0xDC, 0x55, 0x48, 0xFF);
    private static readonly Color Gold = new Color32(0xFF, 0xD3, 0x5C, 0xFF);
    private static readonly Color OldGold = new Color32(0xB0, 0x89, 0x3C, 0xFF);
    private static readonly Color Ink = new Color32(0xF3, 0xE6, 0xCC, 0xFF);
    private static readonly Color DarkInk = new Color32(0x3A, 0x22, 0x12, 0xFF);
    private static readonly Color Dim = new Color32(0xC0, 0xAD, 0x90, 0xFF);
    private static readonly Color Fallen = new Color32(0xA2, 0x91, 0x7B, 0xFF);
    private static readonly Color Panel = new Color32(0x1D, 0x15, 0x19, 0xFF);
    private static readonly Color Line = new Color32(0x6B, 0x4A, 0x35, 0xFF);
    private static readonly Color BestRow = new Color32(0x4A, 0x38, 0x24, 0xFF);

    private const float SlideSeconds = 0.35f, FillSeconds = 0.6f;

    private readonly List<(CanvasGroup group, Vector2 from, float after)> _parts = new();
    private RectTransform _stage;
    private AudioSource _music;
    private bool _skip;
    private Action<float> _fillReward;

    private void Start()
    {
        units.Init();
        _stage = UIBuild.Rect("Stage", canvasRoot, 0f, 0f, 1920f, 1080f);
        _stage.anchorMin = _stage.anchorMax = _stage.pivot = new Vector2(0.5f, 0.5f);
        _stage.anchoredPosition = Vector2.zero;
        StartCoroutine(Load());
    }

    // -------------------------------------------------------
    // Loading
    // -------------------------------------------------------

    private IEnumerator Load()
    {
        UIBuild.Clear(_stage);
        ComponentLoadingView.Show(canvasRoot);

        MatchResult match = null;
        string matchId = PlayerSession.MatchId;
        // The game server reports right after the battle, so the first answers can be "not yet"
        for (int attempt = 0; attempt < maxRetries && match == null && !string.IsNullOrEmpty(matchId); attempt++)
        {
            if (attempt > 0) yield return new WaitForSecondsRealtime(retryInterval);
            yield return Get<MatchResult>($"match/history/{matchId}", answer => match = answer.IsReady ? answer : null);
        }

        PlayerProfileResponse profile = null;
        if (match != null) yield return Get<PlayerProfileResponse>("PlayerProfile", answer => profile = answer);
        ComponentLoadingView.Hide(canvasRoot);

        if (match == null) ShowFailure();
        else Show(match, profile);
    }

    private IEnumerator Get<T>(string path, Action<T> done) where T : class
    {
        using var request = UnityWebRequest.Get($"{config.backendUrl}/api/{path}");
        config.SetHeaders(request, PlayerSession.Token);
        request.timeout = 10;
        yield return request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.Log($"[MatchResult] {path}: {request.responseCode} {request.error}");
            yield break;
        }
        T answer = JsonUtility.FromJson<T>(request.downloadHandler.text);
        if (answer != null) done(answer);
    }

    private void ShowFailure()
    {
        Debug.LogError("[MatchResult] The result did not arrive.");
        Transform box = UIBuild.Box("Failure", _stage, 610f, 400f, 700f, 130f, Panel, Line, 3f).transform;
        UIBuild.Text("Text", box, 30f, 20f, 640f, 90f, "The result could not be loaded.\nYour rewards are safe on the server.", 30f, Ink, TextAlignmentOptions.Center);
        BigButton("Try again", 550f, 560f, true, () => StartCoroutine(Load()));
        BigButton("Main menu", 966f, 560f, false, GoToMainMenu);
    }

    // -------------------------------------------------------
    // Building
    // -------------------------------------------------------

    private void Show(MatchResult match, PlayerProfileResponse profile)
    {
        string me = PlayerSession.PlayerId;
        bool won = match.Won(me), draw = match.IsDraw;
        Debug.Log($"[MatchResult] match={match.matchId} mode={match.mode} won={won} draw={draw} forfeit={match.result.isForfeit}");
        background.color = won ? Color.white : draw ? new Color(0.8f, 0.8f, 0.8f) : new Color(0.55f, 0.52f, 0.6f);
        PlayMusic(draw ? drawMusic : won ? victoryMusic : defeatMusic);

        // A press anywhere shows everything at once
        var press = UIBuild.Fill("Press", _stage).gameObject;
        press.AddComponent<Image>().color = Color.clear;
        var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
        down.callback.AddListener(_ => _skip = true);
        press.AddComponent<EventTrigger>().triggers.Add(down);

        List<MatchResult.Unit> team = MatchResult.Ranked(match.TeamOf(me, false));
        List<MatchResult.Unit> enemies = MatchResult.Ranked(match.TeamOf(me, true));
        MatchResult.Unit best = team.FirstOrDefault();

        Sprite art = draw ? drawBackground : won ? victoryBackground : defeatBackground;
        UIBuild.Picture(Part("Banner", 821f, 0f, 700f, 700f * art.rect.height / art.rect.width, 0.1f, new Vector2(0f, 320f)), art);

        RectTransform why = Part("Why", 721f, 290f, 900f, 50f, 0.65f);
        var reason = UIBuild.Text("Text", why, 0f, 0f, 900f, 50f,
            $"{match.Reason(me)}   <color=#C0AD90>{match.result.totalInstants} instants   {match.result.durationSeconds / 60}:{match.result.durationSeconds % 60:00}</color>",
            32f, Ink, TextAlignmentOptions.Center);
        float wide = Mathf.Min(900f, reason.GetPreferredValues().x + 50f);
        Image strip = UIBuild.Rect("Strip", why, 450f - wide / 2f, 0f, wide, 50f).gameObject.AddComponent<Image>();
        strip.color = new Color(Panel.r, Panel.g, Panel.b, 0.85f);
        strip.raycastTarget = false;
        strip.transform.SetAsFirstSibling();

        if (best != null)
        {
            BuildCard(Part("Card", 92f, 92f, 404f, 696f, 0.35f), best);
            RectTransform table = Part("Teams", 514f, 372f, 1314f, 416f, 0.45f);
            UIBuild.Box("Box", table, 0f, 0f, 1314f, 416f, Panel, Line, 3f);
            BuildTeam(table, 23f, "You", match.TeamOf(me, false), team, Mine, best);
            BuildTeam(table, 672f, match.EnemyName(me), match.TeamOf(me, true), enemies, Foe, null);
            BuildTimeline(Part("Timeline", 514f, 806f, 892f, 206f, 0.45f), match.Kills(me), match.result.totalInstants);
        }
        BuildReward(Part("Reward", 92f, 806f, 404f, 206f, 0.5f), match, me, profile, won);

        // Not part of the entrance: nobody has to wait for it to leave
        BigButton("Play again", 1424f, 806f, true, () => PlayAgain(match.mode));
        BigButton("Main menu", 1424f, 915f, false, GoToMainMenu);
        StartCoroutine(PlayEntrance());
    }

    private RectTransform Part(string name, float x, float y, float width, float height, float after, Vector2? from = null)
    {
        RectTransform rect = UIBuild.Rect(name, _stage, x, y, width, height);
        var group = rect.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.alpha = 0f;
        _parts.Add((group, from ?? new Vector2(0f, -24f), after));
        return rect;
    }

    private void BigButton(string label, float x, float y, bool gold, Action onClick)
    {
        Image image = UIBuild.Rect(label, _stage, x, y, 404f, 97f).gameObject.AddComponent<Image>();
        if (gold) PactkeeperUISpriteKit.ApplyGoldButton(image);
        else PactkeeperUISpriteKit.ApplyWoodButton(image);
        UIBuild.Text("Label", image.transform, 30f, 14f, 344f, 66f, label, 34f, gold ? DarkInk : Ink, TextAlignmentOptions.Center);
        UIBuild.Button(image, onClick);
    }

    private void BuildCard(RectTransform card, MatchResult.Unit best)
    {
        UIBuild.Box("Edge", card, 0f, 0f, 404f, 696f, Panel, Gold, 5f);
        RectTransform window = UIBuild.Rect("Window", card, 5f, 5f, 394f, 686f);
        window.gameObject.AddComponent<RectMask2D>();
        Sprite art = units.GetArt(best.uId);
        if (art != null)
        {
            float width = 686f * art.rect.width / art.rect.height;
            UIBuild.Picture(UIBuild.Rect("Art", window, (394f - width) / 2f, 0f, width, 686f), art);
        }

        // EdgeFade goes from left to right; turned, it goes from the bottom up
        RectTransform shade = UIBuild.Rect("Shade", window, 0f, 0f, 260f, 394f);
        shade.pivot = new Vector2(0.5f, 0.5f);
        shade.anchoredPosition = new Vector2(197f, -(686f - 130f));
        shade.localRotation = Quaternion.Euler(0f, 0f, 90f);
        shade.gameObject.AddComponent<LoadingScreen.EdgeFade>().color = Panel;

        UIBuild.Text("Label", window, 22f, 548f, 350f, 34f, "Best unit", 28f, Gold);
        UIBuild.Text("Name", window, 22f, 576f, 350f, 66f, units.GetName(best.uId), 56f, Ink, TextAlignmentOptions.MidlineLeft);
        string did = $"{best.damageDealt} damage";
        if (best.kills > 0) did += $", {best.kills} {(best.kills == 1 ? "kill" : "kills")}";
        else if (best.healingDone > 0) did += $", {best.healingDone} healed";
        UIBuild.Text("Did", window, 22f, 638f, 350f, 36f, did, 28f, Ink);
    }

    private void BuildTeam(Transform box, float x, string owner, MatchResult.Team team, List<MatchResult.Unit> rows, Color color, MatchResult.Unit best)
    {
        RectTransform table = UIBuild.Rect(owner, box, x, 14f, 619f, 390f);
        var title = UIBuild.Text("Owner", table, 6f, 0f, 296f, 46f, "", 32f, Ink, TextAlignmentOptions.MidlineLeft);
        title.textWrappingMode = TextWrappingModes.NoWrap;
        title.richText = false; // a player's name is only text
        // Names can be 50 letters long; the full one was on the versus screen
        if (owner.Length > 16) owner = owner.Substring(0, 14) + "...";
        title.text = $"{owner}: {team.unitsAlive} / {team.totalUnits} left";
        string[] heads = { "Dealt", "Taken", "Healed", "Kills" };
        float[] right = { 374f, 459f, 549f, 613f };
        for (int c = 0; c < heads.Length; c++)
            UIBuild.Text(heads[c], table, right[c] - 90f, 0f, 90f, 46f, heads[c], 23f, Dim, TextAlignmentOptions.MidlineRight);
        UIBuild.Rect("Line", table, 0f, 48f, 619f, 4f).gameObject.AddComponent<Image>().color = color;

        for (int i = 0; i < rows.Count; i++)
        {
            MatchResult.Unit unit = rows[i];
            RectTransform row = UIBuild.Rect("Row", table, 0f, 52f + i * 67f, 619f, 67f);
            if (unit == best) UIBuild.Fill("Best", row).gameObject.AddComponent<Image>().color = BestRow;
            else UIBuild.Rect("Line", row, 0f, 65f, 619f, 2f).gameObject.AddComponent<Image>().color = new Color(Line.r, Line.g, Line.b, 0.5f);

            UnitPicture(units, row, unit.uId, 28f, 33f, 1.6f, unit.alive);
            Color ink = unit.alive ? Ink : Fallen;
            string fell = unit.alive ? "" : unit.diedAtInstant >= 0 ? $" <size=23>fell at {unit.diedAtInstant}</size>" : " <size=23>fell</size>";
            UIBuild.Text("Name", row, 70f, 0f, 250f, 65f, units.GetName(unit.uId) + fell, 32f, ink, TextAlignmentOptions.MidlineLeft);
            int[] numbers = { unit.damageDealt, unit.damageTaken, unit.healingDone, unit.kills };
            for (int c = 0; c < numbers.Length; c++)
                UIBuild.Text(heads[c], row, right[c] - 60f, 0f, 60f, 65f, numbers[c].ToString(), 34f, ink, TextAlignmentOptions.MidlineRight);
        }
    }

    private void BuildTimeline(RectTransform box, List<MatchResult.Kill> kills, int end)
    {
        UIBuild.Box("Box", box, 0f, 0f, 892f, 206f, Panel, Line, 3f);
        UIBuild.Text("Mine", box, 16f, 8f, 160f, 30f, "Your kills", 23f, Dim);
        UIBuild.Text("Enemy", box, 16f, 166f, 160f, 30f, "Enemy kills", 23f, Dim);
        UIBuild.Rect("Axis", box, 150f, 102f, 726f, 4f).gameObject.AddComponent<Image>().color = Line;
        if (kills.Count == 0)
            UIBuild.Text("None", box, 200f, 40f, 492f, 40f, "No unit fell", 28f, Ink, TextAlignmentOptions.Center);

        const float first = 190f, width = 650f;
        float gap = Mathf.Min(92f, width / Mathf.Max(1, kills.Count - 1));
        float[] x = MatchResult.Spread(kills.Select(k => k.Instant).ToArray(), end, width, gap);
        for (int i = 0; i < kills.Count; i++)
        {
            MatchResult.Kill kill = kills[i];
            RectTransform at = UIBuild.Rect("Kill", box, first + x[i] - 45f, 0f, 90f, 206f);
            UnitPicture(units, at, kill.Victim, 45f, kill.Mine ? 40f : 146f, 1.6f, false, grey: false);
            string by = kill.Killer >= 0 ? "by " + units.GetName(kill.Killer) : "";
            UIBuild.Text("By", at, 47f - gap / 2f, kill.Mine ? 62f : 172f, gap - 4f, 28f, by, 22f, Dim, TextAlignmentOptions.Center);
            Transform tag = UIBuild.Box("Instant", at, 21f, 89f, 48f, 32f, Panel, kill.Mine ? Mine : Foe, 3f).transform;
            UIBuild.Text("Number", tag, 2f, 0f, 44f, 32f, kill.Instant.ToString(), 26f, Ink, TextAlignmentOptions.Center);
        }
    }

    private void BuildReward(RectTransform box, MatchResult match, string me, PlayerProfileResponse profile, bool won)
    {
        UIBuild.Box("Box", box, 0f, 0f, 404f, 206f, Panel, Line, 3f);
        if (match.mode != "ranked" && match.mode != "pvp")
        {
            UIBuild.Text("Friendly", box, 24f, 56f, 356f, 46f, "Friendly match", 34f, Ink);
            UIBuild.Text("Nothing", box, 24f, 104f, 356f, 36f, "No rating or EXP at stake", 25f, Dim);
            return;
        }

        bool ranked = match.mode == "ranked";
        int gain = ranked ? match.RatingDelta(me) : match.Exp(me);
        float left = ranked ? 158f : 24f, width = 380f - left;
        string big = (gain > 0 ? "+" : gain < 0 ? "-" : "") + Mathf.Abs(gain) + (ranked ? "" : " EXP");
        int gems = match.Gems(me);
        UIBuild.Text("Gain", box, left, 18f, gems > 0 ? width - 104f : width, 66f, big, 56f,
            gain > 0 ? Gold : gain < 0 ? Foe : Dim, TextAlignmentOptions.MidlineLeft);
        if (gems > 0)
        {
            UIBuild.Picture(UIBuild.Rect("Gem", box, 284f, 34f, 36f, 36f), gem, keepShape: true);
            UIBuild.Text("Gems", box, 324f, 32f, 62f, 40f, "+" + gems, 30f, Ink, TextAlignmentOptions.MidlineLeft);
        }

        if (profile == null) return; // the gain is known anyway, only the bar is missing
        float from, to;
        string now, next;
        if (ranked)
        {
            int tier = RankingManager.TierOf(profile.rating), before = profile.rating - gain;
            if (tier < rankBadges.Length) UIBuild.Picture(UIBuild.Rect("Badge", box, 20f, 34f, 120f, 138f), rankBadges[tier], keepShape: true);
            (from, to) = RankingManager.BarOf(before, profile.rating);
            string rank = RankingManager.RankNames[tier];
            now = tier > RankingManager.TierOf(before) ? "New rank: " + rank : $"{rank}, {profile.rating}";
            next = tier + 1 < RankingManager.RankNames.Length
                ? $"{RankingManager.RankMinScores[tier + 1] - profile.rating} to {RankingManager.RankNames[tier + 1]}" : "Highest rank";
        }
        else
        {
            bool max = profile.isMaxLevel || profile.maxExperience <= 0;
            to = max ? 1f : Mathf.Clamp01((float)profile.experience / profile.maxExperience);
            from = max ? 1f : Mathf.Clamp01((float)(profile.experience - gain) / profile.maxExperience);
            now = (!max && gain > profile.experience ? "New level: " : "Level ") + profile.level;
            next = max ? "Highest level" : $"{profile.experience} / {profile.maxExperience} EXP";
        }

        RectTransform rail = UIBuild.Rect("Rail", box, left, 96f, width, 16f);
        rail.gameObject.AddComponent<Image>().color = new Color32(0x0C, 0x08, 0x0A, 0xFF);
        Bar(rail, "Kept", 0f, Mathf.Min(from, to), gain < 0 ? Gold : OldGold);
        RectTransform change = Bar(rail, "Change", from, from, gain < 0 ? Foe : Gold);
        _fillReward = t =>
        {
            float end = Mathf.Lerp(from, to, t);
            change.anchorMin = new Vector2(Mathf.Min(from, end), 0f);
            change.anchorMax = new Vector2(Mathf.Max(from, end), 1f);
        };
        UIBuild.Text("Now", box, left, 118f, width, 34f, now, 26f, Ink, TextAlignmentOptions.MidlineLeft);
        UIBuild.Text("Next", box, left, 150f, width, 32f, next, 24f, Dim, TextAlignmentOptions.MidlineLeft);
    }

    private static RectTransform Bar(Transform rail, string name, float from, float to, Color color)
    {
        RectTransform bar = UIBuild.Fill(name, rail);
        bar.anchorMin = new Vector2(from, 0f);
        bar.anchorMax = new Vector2(to, 1f);
        bar.gameObject.AddComponent<Image>().color = color;
        return bar;
    }

    /// <summary>The unit as it looks in battle, centred on x, y. Standing units breathe, fallen ones are grey and still.</summary>
    internal static void UnitPicture(UnitPrefabRegistry units, Transform parent, int uId, float x, float y, float scale, bool moving, bool grey = true)
    {
        GameObject prefab = units.Get(uId);
        ClientUnit unit = prefab != null ? prefab.GetComponent<ClientUnit>() : null;
        if (unit == null || unit.UnitAnimator == null || !unit.UnitAnimator.TryGetComponent(out SpriteRenderer body) || body.sprite == null) return;

        Sprite sprite = body.sprite;
        Vector2 size = sprite.rect.size * scale;
        if (!moving && grey)
            sprite = UIBuild.Repaint(sprite, c =>
            {
                byte shade = (byte)((c.r * 3 + c.g * 6 + c.b) / 10 * 0.45f);
                return new Color32(shade, shade, shade, c.a);
            });
        Image image = UIBuild.Picture(UIBuild.Rect("Unit", parent, x - size.x / 2f, y - size.y / 2f, size.x, size.y), sprite);
        if (moving) image.gameObject.AddComponent<IdlePicture>().Play(image, unit.UnitAnimator.runtimeAnimatorController, scale);
    }

    /// <summary>Plays a unit's idle animation in a UI picture: a hidden sprite plays it, the picture copies its frame.</summary>
    private class IdlePicture : MonoBehaviour
    {
        private Image _image;
        private SpriteRenderer _source;

        private float _scale;

        public void Play(Image image, RuntimeAnimatorController idle, float scale)
        {
            _scale = scale;
            _image = image;
            var player = new GameObject("IdlePlayer", typeof(SpriteRenderer), typeof(Animator));
            player.transform.SetParent(transform, false);
            _source = player.GetComponent<SpriteRenderer>();
            _source.enabled = false;
            var animator = player.GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // nothing visible to be culled by
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            animator.runtimeAnimatorController = idle;
        }

        private void LateUpdate()
        {
            Sprite frame = _source.sprite;
            if (frame == null || frame == _image.sprite) return;
            _image.sprite = frame;
            // Frames can be cut differently than the unit's resting picture: keep the scale and the middle
            RectTransform rect = _image.rectTransform;
            Vector2 size = frame.rect.size * _scale;
            rect.anchoredPosition += new Vector2(rect.sizeDelta.x - size.x, size.y - rect.sizeDelta.y) / 2f;
            rect.sizeDelta = size;
        }
    }

    // -------------------------------------------------------
    // Entrance
    // -------------------------------------------------------

    private IEnumerator PlayEntrance()
    {
        while (UISceneTransition.IsCovering) yield return null; // not behind the hourglass

        var rest = _parts.Select(p => ((RectTransform)p.group.transform).anchoredPosition).ToArray();
        float now = 0f, last = 0f;
        _skip = false;
        for (bool moving = true; moving;)
        {
            now = _skip ? float.MaxValue : now + Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            moving = false;
            float start = 0f;
            for (int i = 0; i < _parts.Count; i++)
            {
                start += _parts[i].after;
                float t = Mathf.Clamp01((now - start) / SlideSeconds);
                float ease = 1f - (1f - t) * (1f - t) * (1f - t);
                _parts[i].group.alpha = Mathf.Clamp01(t * 2f);
                ((RectTransform)_parts[i].group.transform).anchoredPosition = rest[i] + _parts[i].from * (1f - ease);
                moving |= t < 1f;
            }
            last = start + SlideSeconds;
            float fill = Mathf.Clamp01((now - last) / FillSeconds);
            _fillReward?.Invoke(Mathf.SmoothStep(0f, 1f, fill));
            moving |= _fillReward != null && fill < 1f;
            yield return null;
        }
    }

    private void PlayMusic(AudioClip clip)
    {
        if (clip == null || _music != null) return;
        if (AudioManager.Instance != null) AudioManager.Instance.StopBGM(0.25f); // not over the battle music
        _music = gameObject.AddComponent<AudioSource>();
        _music.spatialBlend = 0f;
        AudioManager.RouteToMusic(_music);
        _music.clip = clip;
        _music.Play();
    }

    // -------------------------------------------------------
    // Leaving
    // -------------------------------------------------------

    private void PlayAgain(string mode)
    {
        MainMenuManager.PlayAgainMode = mode;
        GoToMainMenu();
    }

    private void GoToMainMenu() => UISceneTransition.LoadScene(sceneConfig.mainMenuScene);
}
