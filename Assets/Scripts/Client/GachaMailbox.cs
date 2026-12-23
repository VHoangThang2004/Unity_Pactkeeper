using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The pull reveal: a mailbox opens, one envelope per item flies out into a grid, and each envelope opens on a click
/// (the item slips out of the pocket and the empty envelope falls away). Units come in black-gold envelopes.
/// "Open all" and "Confirm" share one spot, so clicking there over and over goes through everything.
/// Art: Resources/Gacha, layers drawn from the approved mockup (E:/ClaudeHelpers/Gacha), each in one shared frame.
/// </summary>
public class GachaMailbox : MonoBehaviour
{
    // Mailbox frame 400x420 and envelope frame 160x210 (as drawn), shown 1.2x bigger
    private const float Scale = 1.2f;
    private static readonly Vector2 BoxSize = new Vector2(400f, 420f) * Scale, EnvSize = new Vector2(160f, 210f) * Scale;
    private static readonly Rect ItemRect = new Rect(34.8f, 36f, 122.4f, 170.4f); // in the envelope frame, from its top left
    private const float FlapPivotY = 0.933f, SealPivotY = 0.557f, DoorPivotY = 0.529f; // hinge lines in the frames
    private static readonly Vector2 FlagPivot = new Vector2(0.69f, 0.648f), Mouth = new Vector2(-66f, 96f);
    private const float ClosedFlag = -80f;

    private static readonly Color Cream = new Color32(0xFF, 0xE9, 0xB0, 255), Gold = new Color32(0xEE, 0xC0, 0x44, 255),
        Wood = new Color32(0x3A, 0x26, 0x18, 255), WoodEdge = new Color32(0x7A, 0x54, 0x26, 255), Tile = new Color32(0x1D, 0x14, 0x10, 255),
        Duplicate = new Color32(0x9F, 0xD4, 0xFF, 255);

    /// <summary>The tutorial points at this (the old results panel's close button had it).</summary>
    public const string ConfirmTarget = "C0S4_CLOSE_RESULT";

    private class Envelope
    {
        public GachaPullResultItemDto result;
        public RectTransform root, body, item, flap, seal;
        public CanvasGroup glow;
        public bool opened;
        public string kind;      // which envelope art: plain or black-gold
        public bool fullScreen;  // a new unit: the big reveal
        public bool disguised;   // a new unit in a plain envelope, the surprise
    }

    private RectTransform root;
    private Func<RewardDto, Sprite> iconOf;
    private Func<RewardDto, string> nameOf;
    private Func<RewardDto, UnitLook> lookOf;
    private Sprite[] cardFrames; // the unit config card's front frame, back frame, shadow
    private InspectCard inspectPrefab; // the rule card that explains the passive
    private ClientEffectRegistry effects;
    private Func<GachaPullResultItemDto, TooltipData> tooltipOf; // the details of a revealed item, on hover
    private bool revealing, advance; // a full-screen reveal is on; it was clicked
    private readonly List<Envelope> envelopes = new();
    private int openedCount;
    private bool mailboxClicked, closed, failed, skip;
    private GachaPullResultItemDto[] results; // null while the server answers
    private Button openAll, confirm;

    /// <summary>True once the player has confirmed, or the pull failed.</summary>
    public bool Done { get; private set; }

    /// <summary>Opens the mailbox screen at once, before the server answers: no loading screen. Give it the results with Deliver, or Fail.</summary>
    /// <param name="skip">The player's "Skip Animation": no mailbox, the envelopes open by themselves.</param>
    public static GachaMailbox Open(RectTransform canvas, Func<RewardDto, Sprite> iconOf, Func<RewardDto, string> nameOf,
        Func<RewardDto, UnitLook> lookOf, Sprite[] cardFrames, InspectCard inspectPrefab, ClientEffectRegistry effects,
        Func<GachaPullResultItemDto, TooltipData> tooltipOf, bool skip)
    {
        var mailbox = UIBuild.Fill("GachaMailbox", canvas).gameObject.AddComponent<GachaMailbox>();
        (mailbox.iconOf, mailbox.nameOf, mailbox.lookOf, mailbox.cardFrames, mailbox.skip) = (iconOf, nameOf, lookOf, cardFrames, skip);
        (mailbox.inspectPrefab, mailbox.effects, mailbox.tooltipOf) = (inspectPrefab, effects, tooltipOf);
        Debug.Log($"[GachaMailbox] Opened: skip animation = {skip}, tutorial = {TutorialContext.IsActive}");
        mailbox.StartCoroutine(mailbox.Run());
        return mailbox;
    }

    public void Deliver(GachaPullResultItemDto[] pulled) => results = pulled ?? new GachaPullResultItemDto[0];

    /// <summary>The pull failed: the screen closes (the caller shows the error).</summary>
    public void Fail() => failed = true;

    private IEnumerator Run()
    {
        root = (RectTransform)transform;
        var canvas = gameObject.AddComponent<Canvas>();
        (canvas.overrideSorting, canvas.sortingOrder) = (true, 50); // above the gacha hall, below the tutorial
        gameObject.AddComponent<GraphicRaycaster>();
        var dim = gameObject.AddComponent<Image>();
        dim.color = new Color(0.03f, 0.02f, 0.03f, 0.88f); // also catches clicks meant for the hall behind

        if (skip)
        {
            while (results == null && !failed) yield return null;
            if (!failed) yield return Envelopes(null);
            Finish();
            yield break;
        }

        // The mailbox, closed
        RectTransform box = Place("Mailbox", root, new Vector2(0f, 20f), BoxSize);
        Layer(box, "Gacha_mb_post");
        Layer(box, "Gacha_mb_tunnel");
        RectTransform flag = Layer(box, "Gacha_mb_flag", FlagPivot);
        flag.localEulerAngles = new Vector3(0f, 0f, ClosedFlag);
        Layer(box, "Gacha_mb_inside");
        RectTransform doorOpen = Layer(box, "Gacha_mb_door_open", new Vector2(0.5f, DoorPivotY));
        doorOpen.localScale = new Vector3(1f, 0f, 1f);
        RectTransform door = Layer(box, "Gacha_mb_door", new Vector2(0.5f, DoorPivotY));
        Image hitArea = box.gameObject.AddComponent<Image>();
        hitArea.color = Color.clear;
        UIBuild.Button(hitArea, () => mailboxClicked = true);
        TextMeshProUGUI hint = Centered(UIBuild.Text("Hint", root, 0, 0, 600, 40, "", 26, Cream, TextAlignmentOptions.Center), new Vector2(0f, -250f));

        // While the server answers, the mail is on its way: the box rattles now and then, the flag twitches
        for (float time = 0f; results == null && !failed; time += Time.unscaledDeltaTime)
        {
            if (Mathf.Repeat(time, 1.1f) < Mathf.Repeat(time - Time.unscaledDeltaTime, 1.1f)) Clip("Gacha_Rattle", 0.7f, UnityEngine.Random.Range(0.9f, 1.1f)); // each shake
            float shake = Mathf.Repeat(time, 1.1f) < 0.25f ? Mathf.Sin(time * 60f) * 1.5f : 0f;
            box.localEulerAngles = new Vector3(0f, 0f, shake);
            flag.localEulerAngles = new Vector3(0f, 0f, ClosedFlag + Mathf.Sin(time * 7f) * 4f);
            mailboxClicked = false; // no opening before the mail is there
            yield return null;
        }
        box.localEulerAngles = Vector3.zero;
        flag.localEulerAngles = new Vector3(0f, 0f, ClosedFlag);
        if (failed)
        {
            Finish();
            yield break;
        }
        hint.text = "Click the mailbox";

        if (TutorialContext.IsActive) StartCoroutine(After(0.8f, () => mailboxClicked = true));
        while (!mailboxClicked) yield return null;
        hitArea.raycastTarget = false;
        Destroy(hint.gameObject);
        Clip("Gacha_Door");

        // The door falls forward, the flag goes up
        StartCoroutine(Tween(0.45f, t => flag.localEulerAngles = new Vector3(0f, 0f, Mathf.LerpUnclamped(ClosedFlag, 0f, t)), OutBack));
        yield return Tween(0.16f, t => door.localScale = new Vector3(1f, 1f - t, 1f), InCubic);
        door.gameObject.SetActive(false);
        yield return Tween(0.4f, t => doorOpen.localScale = new Vector3(1f, t, 1f), OutBack);

        yield return Envelopes(box);
        Finish();
    }

    // One envelope per item flies out of the mouth into the grid (with Skip: they pop up in place and open by themselves).
    // Then one spot for "Open all", and "Confirm" once all are open
    private IEnumerator Envelopes(RectTransform box)
    {
        Vector2 mouth = box != null ? box.anchoredPosition + Mouth : Vector2.zero;
        var shown = new HashSet<int>(); // unit + class already in this pull: a repeat opens in place
        for (int i = 0; i < results.Length; i++)
        {
            Envelope env = MakeEnvelope(results[i], IsUnit(results[i]) && shown.Add(results[i].reward.definitionId * 1000 + results[i].reward.classId));
            envelopes.Add(env);
            int col = i % 5, row = i / 5, rows = (results.Length + 4) / 5;
            int inRow = Mathf.Min(5, results.Length - row * 5);
            var to = new Vector2((col - (inRow - 1) / 2f) * 200f, rows == 1 ? 0f : row == 0 ? 140f : -150f);
            StartCoroutine(box != null ? FlyOut(env, mouth, to) : PopIn(env, to));
            Clip("Gacha_Fly", 0.8f, UnityEngine.Random.Range(0.9f, 1.15f)); // each envelope a little different
            yield return new WaitForSecondsRealtime(box != null ? 0.11f : 0.04f);
        }
        if (box != null)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            var boxGroup = box.gameObject.AddComponent<CanvasGroup>();
            yield return Tween(0.5f, t => { boxGroup.alpha = 1f - t; box.anchoredPosition = new Vector2(0f, 20f - 120f * t); box.localScale = Vector3.one * (1f - 0.15f * t); });
            box.gameObject.SetActive(false);
        }

        openAll = CornerButton("Open all", OpenAll);
        confirm = CornerButton("Confirm", () => closed = true);
        confirm.gameObject.SetActive(false);
        if (TutorialContext.IsActive) confirm.gameObject.AddComponent<TutorialTarget>().Configure(ConfirmTarget);
        if (TutorialContext.IsActive || skip) StartCoroutine(After(skip ? 0.25f : 0.6f, OpenAll));
        while (!closed) yield return null;
        Sound(UISfxType.Confirm);
    }

    private void Finish()
    {
        Done = true;
        Destroy(gameObject);
    }

    // -------------------------------------------------------
    // Envelopes
    // -------------------------------------------------------

    private Envelope MakeEnvelope(GachaPullResultItemDto result, bool firstInPull)
    {
        bool unit = IsUnit(result), fresh = unit && firstInPull; // owned units too; only a repeat within this pull opens in place
        bool disguised = fresh && !TutorialContext.IsActive && UnityEngine.Random.value < 0.25f;
        bool glowing = unit && !disguised;
        string kind = glowing ? "Gacha_env3_" : "Gacha_env_";
        var env = new Envelope { result = result, root = Place("Envelope", root, Vector2.zero, EnvSize), kind = kind, fullScreen = fresh, disguised = disguised };
        if (glowing)
        {
            env.glow = Layer(env.root, "Gacha_env3_glow").gameObject.AddComponent<CanvasGroup>();
            env.glow.alpha = 0f;
        }
        env.body = UIBuild.Fill("Body", env.root);
        Layer(env.body, kind + "back");
        env.item = MakeItem(env.body, result); // between the inside and the pocket: it slips out of the pocket
        Layer(env.body, kind + "pocket");
        env.flap = Layer(env.body, kind + "flap", new Vector2(0.5f, FlapPivotY));
        env.seal = Layer(env.body, kind + "seal", new Vector2(0.5f, SealPivotY));

        Image hit = env.root.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        UIBuild.Button(hit, () => Open(env));
        return env;
    }

    private RectTransform MakeItem(Transform parent, GachaPullResultItemDto result)
    {
        RewardDto reward = result.reward;
        bool unit = IsUnit(result);
        Image tile = UIBuild.Box("Item", parent, ItemRect.x, ItemRect.y, ItemRect.width, ItemRect.height, Tile, unit ? Gold : WoodEdge, 2f);
        var rect = tile.rectTransform;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition += new Vector2(ItemRect.width / 2f, -ItemRect.height / 2f);
        UIBuild.Picture(UIBuild.Rect("Icon", rect, 8, 10, ItemRect.width - 16, 96), reward != null ? iconOf(reward) : null, true);
        UIBuild.Text("Name", rect, 4, 110, ItemRect.width - 8, 28, reward != null ? nameOf(reward) : "", 20, Cream, TextAlignmentOptions.Center);
        string note = result.isDuplicate ? $"owned · +{result.compensationGems} gems" : reward?.type ?? "";
        UIBuild.Text("Kind", rect, 4, 138, ItemRect.width - 8, 24, note, 15, result.isDuplicate ? Duplicate : new Color(1f, 0.91f, 0.69f, 0.6f), TextAlignmentOptions.Center, 10f);
        return rect;
    }

    private IEnumerator FlyOut(Envelope env, Vector2 from, Vector2 to)
    {
        var group = env.root.gameObject.AddComponent<CanvasGroup>();
        float tilt = UnityEngine.Random.Range(-8f, 8f);
        yield return Tween(0.7f, t =>
        {
            env.root.anchoredPosition = Vector2.LerpUnclamped(from, to, t) + Vector2.up * (Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * 80f); // a little arc
            env.root.localScale = Vector3.one * Mathf.LerpUnclamped(0.2f, 1f, t);
            env.root.localEulerAngles = new Vector3(0f, 0f, tilt * Mathf.Clamp01(t));
            group.alpha = Mathf.Clamp01(t * 3f);
        }, OutBack);
        if (env.glow != null && !env.opened) StartCoroutine(Glow(env));
    }

    private IEnumerator PopIn(Envelope env, Vector2 at)
    {
        env.root.anchoredPosition = at;
        yield return Tween(0.25f, t => env.root.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, t), OutBack);
        if (env.glow != null && !env.opened) StartCoroutine(Glow(env));
    }

    private IEnumerator Glow(Envelope env)
    {
        for (float time = 0f; env.glow != null && !env.opened; time += Time.unscaledDeltaTime)
        {
            env.glow.alpha = 0.45f + 0.55f * (0.5f - 0.5f * Mathf.Cos(time * Mathf.PI * 2f / 1.6f));
            yield return null;
        }
    }

    private void Open(Envelope env)
    {
        if (env.opened) return;
        env.opened = true;
        StartCoroutine(OpenSequence(env));
    }

    // The seal breaks and the flap folds back, the item rises out of the pocket and comes straight back down in front, the envelope burns away
    private IEnumerator OpenSequence(Envelope env)
    {
        if (env.fullScreen)
        {
            if (env.glow != null) env.glow.alpha = 0f;
            while (revealing) yield return null; // one big reveal at a time ("Open all")
            revealing = true;
            yield return UnitReveal(env);
            revealing = false;
        }
        Clip("Gacha_Seal", 1f, UnityEngine.Random.Range(0.95f, 1.08f));
        if (env.glow != null) StartCoroutine(Tween(0.3f, t => env.glow.alpha *= 1f - t));
        env.root.localEulerAngles = Vector3.zero;
        var sealGroup = env.seal.gameObject.AddComponent<CanvasGroup>();
        StartCoroutine(Tween(0.3f, t => { env.seal.localScale = Vector3.one * (1f + 0.6f * t); env.seal.localEulerAngles = new Vector3(0f, 0f, -25f * t); sealGroup.alpha = 1f - t; }));
        int behindItem = env.item.GetSiblingIndex(); // just above the inside of the envelope
        yield return Tween(0.38f, t =>
        {
            env.flap.localScale = new Vector3(1f, 1f - 2f * t, 1f);
            if (t >= 0.5f && env.flap.GetSiblingIndex() > behindItem) env.flap.SetSiblingIndex(behindItem); // folded back: now behind the item
        }, InOutCubic);

        Vector2 home = env.item.anchoredPosition;
        float rise = ItemRect.height * 0.34f;
        yield return Tween(0.38f, t => env.item.anchoredPosition = home + Vector2.up * (rise * t), OutCubic);

        env.item.SetParent(env.root, true); // now in front of the envelope
        env.item.SetAsLastSibling();
        StartCoroutine(FallAway(env));
        yield return Tween(0.52f, t =>
        {
            env.item.anchoredPosition = home + Vector2.up * (rise * (1f - t));
            env.item.localScale = Vector3.one * Mathf.Lerp(1f, 1.08f, t);
        }, InOutCubic);

        Image tile = env.item.GetComponent<Image>();
        if (tooltipOf != null && tile != null)
        {
            tile.raycastTarget = true;
            GachaPullResultItemDto result = env.result;
            UIHoverTooltipTrigger.Attach(tile.gameObject, () => tooltipOf(result), 0.25f);
        }

        if (++openedCount == envelopes.Count)
        {
            openAll.gameObject.SetActive(false);
            confirm.gameObject.SetActive(true);
        }
    }

    // -------------------------------------------------------
    // A new unit, full screen
    // -------------------------------------------------------

    /// <summary>What the reveal shows for a unit.</summary>
    public struct UnitLook
    {
        public Sprite card, art, sign; // class card (back), character art (front; null = the class card), class sign
        public string classes;
        public ClientUnit prefab;      // for the battle sprite that forms after the flip
        public UnitData stats;         // grade 1 numbers
        public ClientActiveEffectBase passive;
        public Sprite oldCard, oldSign, mixedCard; // a second class: the unit's card before, and both classes together
        public string oldClasses, mixedClasses;    // (oldCard null = no merge)
    }

    private const float CardScale = 0.72f; // the flip card (UnitFlipCard.Width x Height) in the middle of the screen

    // The big envelope comes forward and opens, the class card slips out and waits for a click.
    // The click charges it up, it turns over slowly to the character in a gold flash, then the unit forms out of sparks beside it.
    // With Skip: straight to the waiting card
    private IEnumerator UnitReveal(Envelope env)
    {
        RewardDto reward = env.result.reward;
        UnitLook look = lookOf != null ? lookOf(reward) : default;
        if (look.card == null) look.card = iconOf(reward);
        if (AudioManager.Instance != null) AudioManager.Instance.SetBgmDuck(true, 0.3f, 0.4f);

        RectTransform reveal = UIBuild.Fill("UnitReveal", root);
        var dim = reveal.gameObject.AddComponent<Image>();
        dim.color = new Color(0.02f, 0.01f, 0.02f, 0.94f);
        UIBuild.Button(dim, () => advance = true);
        var revealGroup = reveal.gameObject.AddComponent<CanvasGroup>();
        yield return Tween(0.25f, t => revealGroup.alpha = t);
        RectTransform stage = UIBuild.Fill("Stage", reveal); // everything that shakes
        Vector2 screen = reveal.rect.size;

        const float big = 2.2f;
        Vector2 envSize = EnvSize * big;
        float startScale = ItemRect.width * big / UnitFlipCard.Width;
        Vector2 cardSize = new Vector2(UnitFlipCard.Width, UnitFlipCard.Height) * CardScale;
        Vector2 middle = new Vector2(screen.x / 2f - cardSize.x / 2f, -(screen.y / 2f - 20f - cardSize.y / 2f)); // the card's top left
        UnitFlipCard card;
        if (skip)
        {
            card = MakeCard(stage, look, nameOf(reward), middle.x, -middle.y);
            yield return Tween(0.3f, t => card.transform.localScale = Vector3.one * CardScale * Mathf.LerpUnclamped(0.6f, 1f, t), OutBack);
        }
        else
        {
            // The same envelope, big. The card waits inside, behind the pocket; the holder hides only what is below the envelope
            RectTransform bigEnv = Place("BigEnvelope", stage, new Vector2(0f, -80f), envSize);
            var glow = Layer(bigEnv, "Gacha_env3_glow").gameObject.AddComponent<CanvasGroup>();
            glow.alpha = env.disguised ? 0f : 1f;
            Layer(bigEnv, env.kind + "back");
            RectTransform holder = UIBuild.Rect("Holder", bigEnv, 0, -2000f, envSize.x, 2000f + envSize.y * 0.867f);
            holder.gameObject.AddComponent<RectMask2D>();
            card = MakeCard(holder, look, nameOf(reward), ItemRect.x * big, 2000f + ItemRect.y * big);
            card.transform.localScale = Vector3.one * startScale;
            Layer(bigEnv, env.kind + "pocket");
            RectTransform flap = Layer(bigEnv, env.kind + "flap", new Vector2(0.5f, FlapPivotY));
            RectTransform seal = Layer(bigEnv, env.kind + "seal", new Vector2(0.5f, SealPivotY));
            if (!env.disguised) Clip("Gacha_Glow");
            yield return Tween(0.45f, t => bigEnv.localScale = Vector3.one * Mathf.LerpUnclamped(0.45f, 1f, t), OutBack);
            yield return new WaitForSecondsRealtime(0.3f);

            // A plain envelope that was a unit after all: it shakes and catches fire gold before it opens
            if (env.disguised)
            {
                Clip("Gacha_Glow");
                yield return Tween(0.6f, t => { glow.alpha = t; bigEnv.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 40f) * 2.5f * (1f - t)); });
            }

            Clip("Gacha_Seal", 1f, 0.85f); // the big seal: a bit deeper
            var sealGroup = seal.gameObject.AddComponent<CanvasGroup>();
            StartCoroutine(Tween(0.35f, t => { seal.localScale = Vector3.one * (1f + 0.6f * t); seal.localEulerAngles = new Vector3(0f, 0f, -25f * t); sealGroup.alpha = 1f - t; }));
            int behindCard = holder.GetSiblingIndex();
            yield return Tween(0.45f, t =>
            {
                flap.localScale = new Vector3(1f, 1f - 2f * t, 1f);
                if (t >= 0.5f && flap.GetSiblingIndex() > behindCard) flap.SetSiblingIndex(behindCard); // folded back: behind the card
            }, InOutCubic);

            // The card slides up out of the pocket, then comes forward to the middle while the envelope falls away
            Sound(UISfxType.CardSlide);
            var cardRect = (RectTransform)card.transform;
            Vector2 inside = cardRect.anchoredPosition;
            float rise = ItemRect.y * big + UnitFlipCard.Height * startScale * 0.75f;
            yield return Tween(0.7f, t => cardRect.anchoredPosition = inside + Vector2.up * (rise * t), InOutCubic);
            cardRect.SetParent(stage, true);
            var envGroup = bigEnv.gameObject.AddComponent<CanvasGroup>();
            Vector2 from = cardRect.anchoredPosition, envHome = bigEnv.anchoredPosition;
            yield return Tween(0.6f, t =>
            {
                cardRect.anchoredPosition = Vector2.LerpUnclamped(from, middle, t);
                cardRect.localScale = Vector3.one * Mathf.LerpUnclamped(startScale, CardScale, t);
                bigEnv.anchoredPosition = envHome + Vector2.down * (160f * t);
                bigEnv.localEulerAngles = new Vector3(0f, 0f, -6f * t);
                envGroup.alpha = 1f - t;
            }, InOutCubic);
            Destroy(bigEnv.gameObject);
        }
        if (look.oldCard != null) yield return Merge(stage, card, look, nameOf(reward));
        var cardT = (RectTransform)card.transform;
        Vector2 centre = new Vector2(0f, 20f); // the card's middle, from the screen's middle

        // It waits: a gold glow breathes around it until the click
        Image halo = UIBuild.Picture(UIBuild.Fill("Halo", cardT, -110f), Edge());
        (halo.enabled, halo.color, halo.type, halo.pixelsPerUnitMultiplier) = (true, Gold, Image.Type.Sliced, 32f / 110f); // fades out over the 110 around the card
        halo.transform.SetAsFirstSibling(); // behind the card
        TextMeshProUGUI prompt = Centered(UIBuild.Text("Prompt", reveal, 0, 0, 600, 44, "Click to reveal", 30, Cream, TextAlignmentOptions.Center), new Vector2(0f, -400f));
        advance = false;
        for (float time = 0f; !advance && !(TutorialContext.IsActive && time > 1.4f); time += Time.unscaledDeltaTime)
        {
            float pulse = 0.5f - 0.5f * Mathf.Cos(time * Mathf.PI * 2f / 1.4f);
            halo.color = new Color(Gold.r, Gold.g, Gold.b, 0.2f + 0.35f * pulse);
            prompt.alpha = 0.5f + 0.5f * pulse;
            yield return null;
        }
        Destroy(prompt.gameObject);

        // Charge: it trembles harder and harder, the glow swells, light rays open up behind, the room goes darker
        Clip("Gacha_Charge");
        RectTransform rays = Place("Rays", stage, centre, Vector2.one * 1300f);
        Image rayImage = UIBuild.Picture(rays, Rays());
        rays.SetSiblingIndex(cardT.GetSiblingIndex());
        StartCoroutine(Spin(rays, 14f));
        Vector2 cardHome = cardT.anchoredPosition;
        Color dimFrom = dim.color;
        yield return Tween(1.05f, t =>
        {
            float shake = 9f * t * t;
            cardT.anchoredPosition = cardHome + new Vector2(UnityEngine.Random.Range(-shake, shake), UnityEngine.Random.Range(-shake, shake));
            cardT.localScale = Vector3.one * CardScale * (1f + 0.06f * t);
            halo.color = new Color(Gold.r, Gold.g, Gold.b, Mathf.Lerp(0.4f, 1f, t));
            rayImage.color = new Color(Gold.r, Gold.g, Gold.b, 0.55f * t);
            dim.color = new Color(dimFrom.r, dimFrom.g, dimFrom.b, Mathf.Lerp(dimFrom.a, 0.985f, t));
        });
        cardT.anchoredPosition = cardHome;

        // The turn, slow and high. The moment the face shows: a gold flash, a burst of sparks, the room shakes
        StartCoroutine(card.TurnOver(1.3f, 0.16f));
        StartCoroutine(Tween(1.3f, t => cardT.localScale = Vector3.one * CardScale * Mathf.Lerp(1.06f, 1f, t), InOutCubic));
        yield return new WaitForSecondsRealtime(0.62f);
        Clip("Gacha_Reveal");
        Flash(reveal, 0.55f);
        StartCoroutine(Shake(stage, 0.35f, 14f));
        Burst(stage, centre, 70, 1300f);
        StartCoroutine(Tween(0.9f, t =>
        {
            rays.localScale = Vector3.one * Mathf.Lerp(1.35f, 1f, t);
            rayImage.color = new Color(Gold.r, Gold.g, Gold.b, Mathf.Lerp(1f, 0.4f, t));
            halo.color = new Color(Gold.r, Gold.g, Gold.b, Mathf.Lerp(1f, 0.35f, t));
        }, OutCubic));
        yield return new WaitForSecondsRealtime(0.8f);

        // Left the card, in the middle the stage where the unit forms out of sparks, right its stats and passive
        Vector2 unitSpot = new Vector2(0f, -60f);
        Vector2 at = cardT.anchoredPosition;
        Color raysFrom = rayImage.color;
        yield return Tween(0.6f, t =>
        {
            cardT.anchoredPosition = at + Vector2.left * (560f * t);
            rayImage.color = new Color(raysFrom.r, raysFrom.g, raysFrom.b, raysFrom.a * (1f - t));
        }, InOutCubic);
        Destroy(rays.gameObject);
        if (look.prefab != null && look.prefab.UnitAnimator != null) yield return FormUnit(stage, look.prefab, unitSpot);

        string noteText = env.result.isDuplicate ? $"already owned · +{env.result.compensationGems} gems" : "joins your roster";
        Vector2 textAt = new Vector2(0f, -300f);
        TextMeshProUGUI title = Centered(UIBuild.Text("Name", stage, 0, 0, 600, 60, nameOf(reward), 46, Gold, TextAlignmentOptions.Center), textAt);
        TextMeshProUGUI note = Centered(UIBuild.Text("Note", stage, 0, 0, 600, 34, noteText, 24, Cream, TextAlignmentOptions.Center), textAt + Vector2.down * 46f);
        StartCoroutine(Tween(0.35f, t => { title.alpha = Mathf.Clamp01(t * 2f); title.transform.localScale = Vector3.one * Mathf.LerpUnclamped(1.4f, 1f, t); note.alpha = t * 0.75f; }, OutBack));
        yield return new WaitForSecondsRealtime(0.2f);
        yield return InfoPanel(stage, look, screen);
        card.GetComponent<Image>().raycastTarget = true; // now it turns on a click, like on the unit config screen (and that click does not close the reveal)

        advance = false;
        for (float time = 0f; !advance && !(TutorialContext.IsActive && time > 2f); time += Time.unscaledDeltaTime) yield return null;
        yield return Tween(0.3f, t => revealGroup.alpha = 1f - t);
        Destroy(reveal.gameObject);
        if (AudioManager.Instance != null) AudioManager.Instance.SetBgmDuck(false, 1f, 0.6f);
    }

    // -------------------------------------------------------
    // The unit's stats and passive (like the unit config screen)
    // -------------------------------------------------------

    private static readonly Color PanelWood = new Color32(0x24, 0x18, 0x12, 255), Soft2 = new Color32(0xCD, 0xB6, 0x8A, 255), Dim = new Color32(0x1A, 0x12, 0x0E, 255),
        DarkEdge = new Color32(0x1D, 0x14, 0x10, 255), HpColor = new Color32(0x6F, 0xD6, 0x6F, 255), SpColor = new Color32(0xFF, 0xE0, 0x1A, 255);
    private const float PanelWidth = 560f;

    private IEnumerator InfoPanel(RectTransform stage, UnitLook look, Vector2 screen)
    {
        float left = screen.x / 2f + 320f, top = screen.y / 2f - 330f;
        RectTransform panel = UIBuild.Rect("Info", stage, left, top, PanelWidth, 700f);
        var group = panel.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        UnitData s = look.stats ?? new UnitData();

        // The boxes catch clicks, so reading them does not close the reveal
        RectTransform stats = UIBuild.Box("Stats", panel, 0, 0, PanelWidth, 150, PanelWood, WoodEdge).rectTransform;
        stats.GetComponent<Image>().raycastTarget = true;
        StatBlocks(stats, "HP", 16, s.MaxHP, HpColor, "How much damage the unit can take before it falls.");
        StatBlocks(stats, "SP", 290, s.MaxSkillPoint, SpColor, "Skill points. Skills cost SP; the unit gets SP back over time.");
        StatNumber(stats, "Speed", 16, s.Speed, "", "A faster unit waits fewer steps before it can act again.");
        StatNumber(stats, "Damage", 200, s.DamageMultiplier, "%", "How hard this unit hits. 100% is normal.");
        StatNumber(stats, "Damage reduction", 384, s.DamageReduction, "%", "How much is taken off every hit this unit gets.");

        // The passive: its name opens the rule card under it
        Image passiveBox = UIBuild.Box("Passive", panel, 0, 166, PanelWidth, 150, PanelWood, WoodEdge);
        passiveBox.raycastTarget = true;
        TextMeshProUGUI passive = UIBuild.Text("Text", passiveBox.transform, 16, 12, PanelWidth - 32, 126, "", 20, Cream);
        passive.lineSpacing = -8f;
        InspectCard rules = null;
        if (look.passive != null && inspectPrefab != null)
        {
            rules = Instantiate(inspectPrefab, panel, false);
            rules.UseOutsideMatch(effects, () => s);
            var rulesRect = (RectTransform)rules.transform;
            rulesRect.anchorMin = rulesRect.anchorMax = rulesRect.pivot = new Vector2(0f, 1f);
            rulesRect.anchoredPosition = new Vector2(0f, -332f);
            rulesRect.sizeDelta = new Vector2(PanelWidth, 0f); // its height follows the text
            rules.Close();
        }
        if (look.passive == null) passive.text = "Passive: none";
        else
        {
            ClientActiveEffectBase effect = look.passive;
            string label = string.IsNullOrEmpty(effect.statusName) ? effect.name : effect.statusName;
            passive.text = $"<size=24>Passive: <link=\"{effect.effectId}\"><color=#7FD0FF>{label}</color></link></size>\n{InspectCard.SummaryText(effect, s, 0, effects)}";
            passive.raycastTarget = true;
            passive.gameObject.AddComponent<TextLinks>().clicked = link =>
            {
                if (rules == null) return;
                Sound(UISfxType.PageTurn);
                rules.ShowEffect(int.Parse(link));
            };
        }

        Sound(UISfxType.PageTurn);
        yield return Tween(0.45f, t => { group.alpha = t; panel.anchoredPosition = new Vector2(left + 60f * (1f - t), -top); }, OutCubic);
    }

    private static void StatBlocks(RectTransform stats, string label, float x, int value, Color color, string tip)
    {
        RectTransform area = StatArea(stats, label, x, 18, 260, 56, tip);
        UIBuild.Text("Label", area, 0, 0, 44, 56, label, 24, Cream, TextAlignmentOptions.MidlineLeft);
        float pitch = Mathf.Min(26f, 150f / Mathf.Max(1, value));
        for (int i = 0; i < value; i++) UIBuild.Box("Block", area, 48 + i * pitch, 14, pitch - 4, 28, color, DarkEdge);
        float after = 54 + value * pitch;
        UIBuild.Text("Number", area, after, 0, 260 - after, 56, value.ToString(), 22, Cream, TextAlignmentOptions.MidlineLeft);
    }

    private static void StatNumber(RectTransform stats, string label, float x, int value, string unit, string tip)
    {
        RectTransform area = StatArea(stats, label, x, 88, 170, 58, tip);
        UIBuild.Text("Label", area, 0, 0, 170, 22, label, 17, Soft2);
        UIBuild.Text("Number", area, 0, 24, 170, 34, value + unit, 26, Cream);
    }

    private static RectTransform StatArea(RectTransform stats, string label, float x, float y, float width, float height, string tip)
    {
        RectTransform area = UIBuild.Rect(label, stats, x, y, width, height);
        area.gameObject.AddComponent<Image>().color = Color.clear; // catches the mouse
        UIHoverTooltipTrigger.Attach(area.gameObject, () => new TooltipData { Title = label, BodyText = tip, AnchorRect = stats }, 0.25f);
        return area;
    }

    // A second class for a unit already owned: the new class card steps aside, the old one drops in from above,
    // they slam together in a flash and become the mixed card
    private IEnumerator Merge(RectTransform stage, UnitFlipCard card, UnitLook look, string name)
    {
        var cardT = (RectTransform)card.transform;
        Vector2 home = cardT.anchoredPosition;
        const float apart = 230f;
        TextMeshProUGUI banner = Centered(UIBuild.Text("SecondClass", stage, 0, 0, 900, 56, "The classes unite", 40, Gold, TextAlignmentOptions.Center), new Vector2(0f, 420f));
        banner.alpha = 0f;
        Sound(UISfxType.CardSlide);
        yield return Tween(0.4f, t => { cardT.anchoredPosition = home + Vector2.right * (apart * t); banner.alpha = t; }, InOutCubic);

        UnitFlipCard old = UnitFlipCard.Create(stage, home.x - apart, -home.y, cardFrames?[0], cardFrames?[1], cardFrames?[2]);
        old.Show(look.art, look.oldCard, look.oldSign, name, look.oldClasses);
        old.ShowBack();
        old.transform.localScale = Vector3.one * CardScale;
        var oldT = (RectTransform)old.transform;
        Vector2 landing = home + Vector2.left * apart, high = landing + Vector2.up * stage.rect.height;
        yield return Tween(0.45f, t => oldT.anchoredPosition = Vector2.LerpUnclamped(high, landing, t), InCubic);
        Sound(UISfxType.Equip);
        StartCoroutine(Shake(stage, 0.2f, 8f));
        yield return Tween(0.2f, t => oldT.anchoredPosition = landing + Vector2.up * (18f * Mathf.Sin(t * Mathf.PI)));
        yield return new WaitForSecondsRealtime(0.5f);

        // Together: they rush into each other
        Vector2 right = cardT.anchoredPosition;
        yield return Tween(0.35f, t =>
        {
            oldT.anchoredPosition = Vector2.LerpUnclamped(landing, home, t);
            cardT.anchoredPosition = Vector2.LerpUnclamped(right, home, t);
        }, InCubic);
        Destroy(old.gameObject);
        card.Show(look.art, look.mixedCard != null ? look.mixedCard : look.card, null, name, look.mixedClasses);
        card.ShowBack();
        Clip("Gacha_Form");
        Flash(stage, 0.45f, 0.7f);
        StartCoroutine(Shake(stage, 0.3f, 12f));
        Vector2 middle = new Vector2(cardT.anchoredPosition.x + UnitFlipCard.Width * CardScale / 2f - stage.rect.width / 2f,
            cardT.anchoredPosition.y - UnitFlipCard.Height * CardScale / 2f + stage.rect.height / 2f);
        Burst(stage, middle, 50, 1000f);
        yield return Tween(0.4f, t => cardT.localScale = Vector3.one * CardScale * Mathf.LerpUnclamped(1.15f, 1f, t), OutBack);
        yield return new WaitForSecondsRealtime(0.5f);
        yield return Tween(0.3f, t => banner.alpha = 1f - t);
        Destroy(banner.gameObject);
    }

    private UnitFlipCard MakeCard(Transform parent, UnitLook look, string name, float x, float y)
    {
        UnitFlipCard card = UnitFlipCard.Create(parent, x, y, cardFrames?[0], cardFrames?[1], cardFrames?[2]);
        card.Show(look.art, look.card, look.sign, name, look.classes);
        card.ShowBack();
        card.transform.localScale = Vector3.one * CardScale;
        return card;
    }

    // Sparks fly in from all around and gather into the unit; it appears in a flash, a shine runs over it, a glow stays under it
    private IEnumerator FormUnit(RectTransform stage, ClientUnit prefab, Vector2 spot)
    {
        const float pixel = 7f;
        Clip("Gacha_Form");
        // A light from above: a cone from the top of the screen down to the feet, and a pool of light on the ground
        float feet = spot.y - 150f, top = stage.rect.height / 2f;
        Image beam = UIBuild.Picture(Place("Beam", stage, new Vector2(spot.x, (top + feet) / 2f), new Vector2(560f, top - feet)), Beam());
        Image pool = UIBuild.Picture(Place("Pool", stage, new Vector2(spot.x, feet), new Vector2(420f, 90f)), Soft());
        beam.color = pool.color = new Color(1f, 0.92f, 0.7f, 0f);
        // Its feet on the pool of light: placed from the unit's feet line, the way the battle info panel stands units on its ground
        SpriteRenderer source = prefab.UnitAnimator.GetComponent<SpriteRenderer>();
        Vector3 place = source.transform.localPosition, scale = source.transform.localScale;
        float feetLine = ClientUnit.FeetY / prefab.transform.localScale.y, perUnit = (source.sprite != null ? source.sprite.pixelsPerUnit : 100f) * pixel;
        Vector2 ground = new Vector2(spot.x, feet);
        Vector2 bodyAt = ground + new Vector2(place.x / scale.x, (place.y - feetLine) / scale.y) * perUnit; // the sprite's middle
        for (int i = 0; i < 46; i++)
        {
            float angle = UnityEngine.Random.value * Mathf.PI * 2f, distance = UnityEngine.Random.Range(260f, 520f);
            StartCoroutine(Gather(stage, spot + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance, bodyAt + UnityEngine.Random.insideUnitCircle * 60f, UnityEngine.Random.Range(0f, 0.45f)));
        }
        StartCoroutine(Tween(1f, t => { beam.color = new Color(1f, 0.92f, 0.7f, 0.55f * t); pool.color = new Color(1f, 0.9f, 0.6f, 0.6f * t); }));
        yield return new WaitForSecondsRealtime(1f);

        // The battle sprite, playing its idle like the unit config screen does: a hidden animator, its frame copied into the picture
        RectTransform body = Place("Unit", stage, bodyAt, Vector2.one);
        Image picture = UIBuild.Picture(body, null);
        var mask = body.gameObject.AddComponent<Mask>(); // the shine is clipped to the unit's shape
        mask.showMaskGraphic = true;
        var idle = new GameObject("IdlePlayer", typeof(SpriteRenderer), typeof(Animator));
        idle.transform.SetParent(body, false);
        idle.GetComponent<SpriteRenderer>().enabled = false;
        var animator = idle.GetComponent<Animator>();
        (animator.cullingMode, animator.updateMode, animator.runtimeAnimatorController) = (AnimatorCullingMode.AlwaysAnimate, AnimatorUpdateMode.UnscaledTime, prefab.UnitAnimator.runtimeAnimatorController);
        StartCoroutine(CopyFrames(idle.GetComponent<SpriteRenderer>(), picture, prefab.UnitAnimator.GetComponent<SpriteRenderer>().sprite, pixel));

        Flash(stage, 0.35f, 0.5f);
        var bodyGroup = body.gameObject.AddComponent<CanvasGroup>();
        Burst(stage, bodyAt, 24, 600f);
        yield return Tween(0.4f, t => { bodyGroup.alpha = t; body.localScale = Vector3.one * Mathf.LerpUnclamped(1.4f, 1f, t); }, OutBack);

        // The shine: a band of light runs down the unit from head to feet, twice
        RectTransform bar = UIBuild.Rect("Shine", body, 0, 0, 600f, 60f);
        (bar.anchorMin, bar.anchorMax, bar.pivot) = (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        bar.localEulerAngles = new Vector3(0f, 0f, -8f);
        Image barImage = UIBuild.Picture(bar, Soft());
        barImage.color = new Color(1f, 0.97f, 0.85f, 0.85f);
        StartCoroutine(Motes(stage, spot.x, top, feet));
        for (int pass = 0; pass < 2; pass++)
            yield return Tween(0.55f, t => bar.anchoredPosition = new Vector2(0f, Mathf.Lerp(260f, -260f, t)), InOutCubic);
        barImage.enabled = false;
    }

    private static IEnumerator CopyFrames(SpriteRenderer source, Image picture, Sprite first, float pixel)
    {
        while (picture != null)
        {
            Sprite frame = source.sprite != null ? source.sprite : first;
            if (frame != null && picture.sprite != frame)
            {
                picture.sprite = frame;
                picture.enabled = true;
                picture.rectTransform.sizeDelta = frame.rect.size * pixel;
                picture.rectTransform.pivot = frame.pivot / frame.rect.size; // the feet stay on the spot
            }
            yield return null;
        }
    }

    // -------------------------------------------------------
    // Light and sparks
    // -------------------------------------------------------

    private void Flash(RectTransform parent, float seconds, float strength = 0.85f)
    {
        Image flash = UIBuild.Picture(UIBuild.Fill("Flash", parent), null);
        (flash.enabled, flash.color) = (true, new Color(1f, 0.93f, 0.75f, strength));
        StartCoroutine(Tween(seconds, t => flash.color = new Color(1f, 0.93f, 0.75f, strength * (1f - t)), OutCubic));
        Destroy(flash.gameObject, seconds + 0.05f);
    }

    private void Burst(RectTransform parent, Vector2 from, int count, float speed)
    {
        for (int i = 0; i < count; i++)
            StartCoroutine(Spark(parent, from, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(speed * 0.25f, speed)));
    }

    private static IEnumerator Spark(RectTransform parent, Vector2 from, Vector2 velocity)
    {
        float size = UnityEngine.Random.Range(8f, 22f), life = UnityEngine.Random.Range(0.7f, 1.5f);
        RectTransform spark = Place("Spark", parent, from, Vector2.one * size);
        Image image = UIBuild.Picture(spark, Soft());
        Color color = UnityEngine.Random.value < 0.6f ? Gold : Cream;
        for (float time = 0f; time < life; time += Time.unscaledDeltaTime)
        {
            velocity = velocity * Mathf.Pow(0.15f, Time.unscaledDeltaTime) + Vector2.down * (500f * Time.unscaledDeltaTime);
            spark.anchoredPosition += velocity * Time.unscaledDeltaTime;
            image.color = new Color(color.r, color.g, color.b, 1f - time / life);
            yield return null;
        }
        Destroy(spark.gameObject);
    }

    private static IEnumerator Gather(RectTransform parent, Vector2 from, Vector2 to, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        RectTransform spark = Place("Spark", parent, from, Vector2.one * UnityEngine.Random.Range(8f, 18f));
        Image image = UIBuild.Picture(spark, Soft());
        image.color = UnityEngine.Random.value < 0.5f ? Gold : Cream;
        Vector2 bend = Vector2.Perpendicular(to - from) * UnityEngine.Random.Range(-0.4f, 0.4f);
        float seconds = 1f - delay;
        yield return Tween(seconds, t => spark.anchoredPosition = Vector2.Lerp(from, to, t) + bend * Mathf.Sin(t * Mathf.PI), InCubic);
        Destroy(spark.gameObject);
    }

    // Specks of dust drifting down through the light while the reveal is open
    private IEnumerator Motes(RectTransform parent, float x, float top, float feet)
    {
        while (parent != null)
        {
            float y = UnityEngine.Random.Range(feet + 80f, top - 60f), width = Mathf.Lerp(230f, 120f, (y - feet) / (top - feet)); // the cone narrows upward
            StartCoroutine(Mote(parent, new Vector2(x + UnityEngine.Random.Range(-width, width) * 0.8f, y)));
            yield return new WaitForSecondsRealtime(0.09f);
        }
    }

    private static IEnumerator Mote(RectTransform parent, Vector2 from)
    {
        RectTransform mote = Place("Mote", parent, from, Vector2.one * UnityEngine.Random.Range(5f, 11f));
        Image image = UIBuild.Picture(mote, Soft());
        float life = UnityEngine.Random.Range(1.4f, 2.4f), drift = UnityEngine.Random.Range(-12f, 12f);
        for (float time = 0f; time < life && mote != null; time += Time.unscaledDeltaTime)
        {
            mote.anchoredPosition = from + new Vector2(drift * time + Mathf.Sin(time * 2f) * 6f, -35f * time);
            image.color = new Color(1f, 0.95f, 0.8f, 0.8f * Mathf.Sin(time / life * Mathf.PI));
            yield return null;
        }
        if (mote != null) Destroy(mote.gameObject);
    }

    private static IEnumerator Spin(RectTransform target, float degreesPerSecond)
    {
        while (target != null)
        {
            target.localEulerAngles += new Vector3(0f, 0f, degreesPerSecond * Time.unscaledDeltaTime);
            yield return null;
        }
    }

    private static IEnumerator Shake(RectTransform target, float seconds, float strength)
    {
        for (float time = 0f; time < seconds && target != null; time += Time.unscaledDeltaTime)
        {
            float s = strength * (1f - time / seconds);
            target.anchoredPosition = new Vector2(UnityEngine.Random.Range(-s, s), UnityEngine.Random.Range(-s, s));
            yield return null;
        }
        if (target != null) target.anchoredPosition = Vector2.zero;
    }

    private static Sprite soft, rays, edge, beam;

    // A cone of light, bright at the top and wider and fainter at the bottom
    private static Sprite Beam()
    {
        if (beam != null) return beam;
        const int w = 64, h = 256;
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float down = 1f - y / (h - 1f); // 0 at the top
            float half = Mathf.Lerp(0.18f, 0.5f, down), side = Mathf.Abs(x / (w - 1f) - 0.5f) / half;
            float a = Mathf.Clamp01(1f - side * side) * Mathf.Lerp(0.9f, 0.35f, down) * Mathf.Clamp01(y / (h * 0.06f)); // soft at the very bottom
            texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        texture.Apply();
        return beam = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
    }

    // A box whose edge fades out over 32 pixels, for sliced glows around a card
    private static Sprite Edge()
    {
        if (edge != null) return edge;
        const int n = 80, fade = 32;
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = Mathf.Max(0f, fade - Mathf.Min(x, n - 1 - x)), dy = Mathf.Max(0f, fade - Mathf.Min(y, n - 1 - y));
            float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / fade);
            texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
        }
        texture.Apply();
        return edge = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * fade);
    }

    // A round soft light, white: tinted by the image colour
    private static Sprite Soft()
    {
        if (soft != null) return soft;
        const int n = 64;
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Vector2.Distance(new Vector2(x, y), Vector2.one * (n - 1) / 2f) / (n / 2f);
            float a = Mathf.Clamp01(1f - d);
            texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
        }
        texture.Apply();
        return soft = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
    }

    // Light rays from the middle, fading out to the edge
    private static Sprite Rays()
    {
        if (rays != null) return rays;
        const int n = 256;
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            Vector2 p = new Vector2(x, y) - Vector2.one * (n - 1) / 2f;
            float d = p.magnitude / (n / 2f), angle = Mathf.Atan2(p.y, p.x);
            float ray = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle * 8f)), 6f) * 0.8f + Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle * 13f + 1f)), 10f) * 0.4f;
            float a = Mathf.Clamp01(ray * Mathf.Clamp01(1f - d) * Mathf.Clamp01(d * 4f) + Mathf.Clamp01(1f - d * 2.2f) * 0.35f);
            texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        texture.Apply();
        return rays = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
    }

    private static void Clip(string name, float volume = 1f, float pitch = 1f)
    {
        var clip = Resources.Load<AudioClip>("Gacha/" + name);
        if (clip != null && AudioManager.Instance != null) AudioManager.Instance.PlaySFX(clip, volume, pitch);
    }

    // The empty envelope drops, tips over and fades
    private IEnumerator FallAway(Envelope env)
    {
        var group = env.body.gameObject.AddComponent<CanvasGroup>();
        Vector2 start = env.body.anchoredPosition;
        yield return Tween(0.6f, t =>
        {
            env.body.anchoredPosition = start + Vector2.down * (72f * t);
            env.body.localEulerAngles = new Vector3(0f, 0f, -8f * t);
            group.alpha = 1f - t;
        }, InCubic);
        Destroy(env.body.gameObject);
    }

    private void OpenAll()
    {
        float delay = 0f;
        foreach (Envelope env in envelopes)
        {
            if (env.opened) continue;
            Envelope e = env;
            StartCoroutine(After(delay, () => Open(e)));
            delay += 0.12f;
        }
    }

    // -------------------------------------------------------
    // "Skip" (the toggle in the gacha hall)
    // -------------------------------------------------------

    private const string SkipKey = "GachaSkipAnimation"; // the same saved choice as before the mailbox

    /// <summary>The player's choice: no mailbox, the envelopes open by themselves.</summary>
    public static bool SkipWanted => PlayerPrefs.GetInt(SkipKey, 0) == 1;

    /// <summary>Connects the hall's Skip toggle (in the scene): it shows the saved choice and saves every change.</summary>
    public static void BindSkip(Toggle toggle)
    {
        if (toggle == null) return;
        toggle.SetIsOnWithoutNotify(SkipWanted);
        toggle.onValueChanged.AddListener(on =>
        {
            PlayerPrefs.SetInt(SkipKey, on ? 1 : 0);
            PlayerPrefs.Save();
        });
    }

    // -------------------------------------------------------
    // Helpers
    // -------------------------------------------------------

    private static bool IsUnit(GachaPullResultItemDto result) =>
        string.Equals(result?.reward?.type, "Unit", StringComparison.OrdinalIgnoreCase);

    private Button CornerButton(string label, Action onClick)
    {
        Image box = UIBuild.Box(label, root, 0, 0, 220, 70, Wood, WoodEdge, 3f);
        var rect = box.rectTransform;
        (rect.anchorMin, rect.anchorMax, rect.pivot) = (new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f));
        rect.anchoredPosition = new Vector2(-170f, 90f);
        UIBuild.Text("Label", rect, 0, 0, 220, 70, label, 28, Cream, TextAlignmentOptions.Center);
        return UIBuild.Button(box, onClick);
    }

    /// <summary>A rect centred on its parent, moved by <paramref name="position"/> (y up).</summary>
    private static RectTransform Place(string name, Transform parent, Vector2 position, Vector2 size)
    {
        RectTransform rect = UIBuild.Rect(name, parent, 0, 0, size.x, size.y);
        (rect.anchorMin, rect.anchorMax, rect.pivot) = (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        rect.anchoredPosition = position;
        return rect;
    }

    private static T Centered<T>(T part, Vector2 position) where T : Component
    {
        var rect = (RectTransform)part.transform;
        (rect.anchorMin, rect.anchorMax, rect.pivot) = (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        rect.anchoredPosition = position;
        return part;
    }

    /// <summary>One picture of a layered drawing: fills its frame, turns around <paramref name="pivot"/>.</summary>
    private static RectTransform Layer(Transform frame, string sprite, Vector2? pivot = null)
    {
        RectTransform rect = UIBuild.Fill(sprite, frame);
        if (pivot is { } p)
        {
            rect.pivot = p;
            rect.anchoredPosition = Vector2.zero; // a filling rect keeps its place when the pivot moves
        }
        Image image = UIBuild.Picture(rect, Resources.Load<Sprite>("Gacha/" + sprite));
        if (image.sprite == null) Debug.LogError($"[GachaMailbox] Missing sprite Resources/Gacha/{sprite}");
        return rect;
    }

    private static void Sound(UISfxType type)
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(type);
    }

    private static IEnumerator After(float seconds, Action action)
    {
        yield return new WaitForSecondsRealtime(seconds);
        action();
    }

    private static IEnumerator Tween(float seconds, Action<float> step, Func<float, float> ease = null)
    {
        for (float time = 0f; time < seconds; time += Time.unscaledDeltaTime)
        {
            float t = time / seconds;
            step(ease != null ? ease(t) : t);
            yield return null;
        }
        step(1f);
    }

    private static float OutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
    private static float InCubic(float t) => t * t * t;
    private static float InOutCubic(float t) => t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
    private static float OutBack(float t) { const float c = 1.4f; return 1f + (c + 1f) * Mathf.Pow(t - 1f, 3f) + c * Mathf.Pow(t - 1f, 2f); }
}
