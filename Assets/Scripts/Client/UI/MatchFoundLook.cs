using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>What the match found screen shows. It is handed on from the menu's loading screen to the one of the battle.</summary>
public class MatchFound
{
    public class Side
    {
        public string name;
        public int unitId, level, rating;
        public Sprite badge; // only in ranked matches
    }

    public string mode;
    public Side me, opponent;
    public float shownFor; // seconds of the entrance already played
}

/// <summary>
/// The match found look of the loading screen: the chosen characters of both players, you always on the left.
/// Positions as in the approved preview (E:/ClaudeHelpers/MatchFound, layout A).
/// </summary>
public class MatchFoundLook : MonoBehaviour
{
    private const int StepHeight = 60, Steps = 18, SeamSteps = 15;
    private const float SlideSeconds = 0.6f, HalfWidth = 1060f;

    private static readonly Color Cream = new Color32(0xF3, 0xE6, 0xCC, 0xFF);
    private static readonly Color Gold = new Color32(0xFF, 0xD0, 0x50, 0xFF);
    private static readonly Color Dark = new Color32(0x1B, 0x0F, 0x0A, 0xFF);
    private static readonly Color Shade = new Color32(0x0A, 0x06, 0x08, 0xFF);
    private static readonly Color Blue = new Color32(0x4F, 0x9B, 0xEA, 0xFF);
    private static readonly Color Red = new Color32(0xE0, 0x52, 0x4A, 0xFF);

    // By unit id: which height of the picture stays in view, 0 = its top, 1 = its bottom
    private static readonly float[] Focus = { 0.14f, 0.17f, 0.22f, 0.14f, 0.14f, 0.06f, 0.14f, 0.08f };

    private MatchFound _match;
    private RectTransform _front, _back, _leftArt, _rightArt, _leftText, _rightText, _vs;
    private CanvasGroup _seam, _vsGroup, _ribbon;

    public static string ModeName(string mode) => mode switch
    {
        "ranked" => "Ranked match",
        "friendly" => "Friendly match",
        _ => "Casual match"
    };

    /// <param name="front">The 1920 x 1080 stage for everything that must stay inside the screen.</param>
    public void Build(MatchFound match, UnitPrefabRegistry units, RectTransform front)
    {
        _match = match;
        _front = front;
        _back = UIBuild.Rect("Pictures", transform, 0f, 0f, 1920f, 1080f);
        _back.SetAsFirstSibling();
        _back.anchorMin = _back.anchorMax = _back.pivot = new Vector2(0.5f, 0.5f);
        _back.anchoredPosition = Vector2.zero;

        _leftArt = Art(units, match.me.unitId, true);
        _rightArt = Art(units, match.opponent.unitId, false);
        for (int i = 0; i < 2; i++) // two on top of each other: dark enough for the names, still soft at the top
        {
            // EdgeFade goes from left to right; turned, it goes from the bottom up
            RectTransform shade = UIBuild.Rect("Shade", _back, 0f, 0f, 540f, 1920f);
            shade.pivot = new Vector2(0.5f, 0.5f);
            shade.anchoredPosition = new Vector2(960f, -810f);
            shade.localRotation = Quaternion.Euler(0f, 0f, 90f);
            var fade = shade.gameObject.AddComponent<LoadingScreen.EdgeFade>();
            fade.color = Shade;
            fade.raycastTarget = false;
        }
        RectTransform seam = UIBuild.Rect("Seam", _back, 0f, 0f, 1920f, 1080f);
        _seam = seam.gameObject.AddComponent<CanvasGroup>();
        AddStairs("Edge", seam, Dark, SeamSteps, row => Around(row, 14f));
        AddStairs("Gold", seam, Gold, SeamSteps, row => Around(row, 5f));

        _leftText = Names(match.me, "You", Blue, true);
        _rightText = Names(match.opponent, "Opponent", Red, false);

        RectTransform ribbon = UIBuild.Rect("Mode", front, 710f, 36f, 500f, 84f);
        UIBuild.Picture(ribbon, Resources.Load<Sprite>("UI/GachaRedesign/UI_Gacha_CategoryRibbon"));
        _ribbon = ribbon.gameObject.AddComponent<CanvasGroup>();
        UIBuild.Text("Name", ribbon, 40f, 0f, 420f, 80f, ModeName(match.mode), 38f, Cream, TextAlignmentOptions.Center);

        _vs = UIBuild.Rect("VS", front, 760f, 400f, 400f, 200f);
        _vs.pivot = new Vector2(0.5f, 0.5f);
        _vs.anchoredPosition = new Vector2(960f, -500f);
        _vsGroup = _vs.gameObject.AddComponent<CanvasGroup>();
        // The outline: the same word around it in the dark colour, longer below as its shadow
        for (int x = -7; x <= 7; x += 7)
            for (int y = -7; y <= 14; y += 7)
                if (x != 0 || y != 0) VsText(x, y, Dark);
        VsText(0f, 0f, Gold);

        Refresh();
    }

    private void VsText(float x, float y, Color color) =>
        UIBuild.Text("VS", _vs, x, y, 400f, 200f, "VS", 190f, color, TextAlignmentOptions.Center);

    // The line between both halves goes down to the left in steps, so its edge is made of whole blocks
    private static float EdgeOf(int row) => 1050f - row * 10f;

    // The line stops behind the VS, otherwise it shows between the two letters
    private static (float, float) Around(int row, float half) => row is >= 7 and <= 9 ? (0f, 0f) : (EdgeOf(row) - half, EdgeOf(row) + half);

    private RectTransform Art(UnitPrefabRegistry units, int unitId, bool left)
    {
        Sprite art = null;
        if (units != null)
            foreach (var entry in units.Entries)
                if (entry.uId == unitId) art = entry.art;

        Stairs half = AddStairs(left ? "Left" : "Right", _back, art != null ? Color.white : Shade, Steps,
            row => left ? (0f, EdgeOf(row)) : (EdgeOf(row), 1920f));
        half.art = art;
        half.artLeft = left ? 0f : 1920f - HalfWidth;
        half.focus = unitId > 0 && unitId < Focus.Length ? Focus[unitId] : Focus[0];
        return half.rectTransform;
    }

    private static Stairs AddStairs(string name, Transform parent, Color color, int rows, Func<int, (float, float)> span)
    {
        var stairs = UIBuild.Rect(name, parent, 0f, 0f, 1920f, 1080f).gameObject.AddComponent<Stairs>();
        stairs.color = color;
        stairs.raycastTarget = false;
        stairs.rows = rows;
        stairs.span = span;
        return stairs;
    }

    private RectTransform Names(MatchFound.Side side, string who, Color color, bool left)
    {
        RectTransform group = UIBuild.Rect(who, _front, 0f, 0f, 1920f, 1080f);
        float margin = side.badge != null ? 230f : 56f;
        if (side.badge != null)
            UIBuild.Picture(UIBuild.Rect("Badge", group, left ? 56f : 1714f, 786f, 150f, 150f), side.badge, true);

        float x = left ? margin : 1920f - margin - 600f;
        var align = left ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
        UIBuild.Text("WhoShadow", group, x, 781f, 600f, 34f, who, 28f, Dark, align);
        UIBuild.Text("Who", group, x, 778f, 600f, 34f, who, 28f, color, align);
        OneLine(UIBuild.Text("NameShadow", group, x, 814f, 600f, 80f, side.name, 68f, Dark, align));
        OneLine(UIBuild.Text("Name", group, x, 810f, 600f, 80f, side.name, 68f, Color.white, align));
        string below = side.badge != null ? $"{RankingManager.RankNames[RankingManager.TierOf(side.rating)]} · {side.rating} points" : $"Level {side.level}";
        OneLine(UIBuild.Text("Below", group, x, 894f, 600f, 44f, below, 34f, Cream, align));
        return group;
    }

    private static void OneLine(TextMeshProUGUI text)
    {
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.richText = false; // names are typed by players
    }

    private void Update()
    {
        _match.shownFor += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f); // a slow first frame does not swallow the entrance
        Refresh();
    }

    private void Refresh()
    {
        // The pictures fill the whole screen, whatever its shape; names, bar and VS always stay inside it
        Vector2 screen = ((RectTransform)transform).rect.size;
        if (screen.x > 0f && screen.y > 0f)
        {
            _back.localScale = Vector3.one * Mathf.Max(screen.x / 1920f, screen.y / 1080f);
            _front.localScale = Vector3.one * Mathf.Min(screen.x / 1920f, screen.y / 1080f);
        }

        float t = _match.shownFor;
        Vector2 away = new Vector2((1f - EaseOut(t / SlideSeconds)) * HalfWidth, 0f);
        _leftArt.anchoredPosition = _leftText.anchoredPosition = -away;
        _rightArt.anchoredPosition = _rightText.anchoredPosition = away;
        _seam.alpha = t >= SlideSeconds ? 1f : 0f;
        _vsGroup.alpha = t >= SlideSeconds ? 1f : 0f;
        _vs.localScale = Vector3.one * (2.2f - 1.2f * EaseOut((t - SlideSeconds) / 0.26f));
        _ribbon.alpha = EaseOut((t - 0.85f) / 0.25f);
    }

    private static float EaseOut(float t) => 1f - Mathf.Pow(1f - Mathf.Clamp01(t), 3f);

    /// <summary>A shape made of 60 pixel high rows, each with its own left and right end, filled with a part of a picture or a colour.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    private class Stairs : MaskableGraphic
    {
        public Sprite art;
        public float artLeft, focus;
        public int rows;
        public Func<int, (float left, float right)> span;

        public override Texture mainTexture => art != null ? art.texture : s_WhiteTexture;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (span == null) return;

            Vector4 uv = art != null ? UnityEngine.Sprites.DataUtility.GetOuterUV(art) : Vector4.zero;
            Vector2 size = art != null ? art.rect.size : Vector2.one;
            size *= Mathf.Max(HalfWidth / size.x, 1080f / size.y); // covers its half
            float cutLeft = (size.x - HalfWidth) / 2f, cutTop = (size.y - 1080f) * focus;

            for (int row = 0; row < rows; row++)
            {
                var (left, right) = span(row);
                float top = row * StepHeight, bottom = top + StepHeight;
                int first = mesh.currentVertCount;
                Corner(left, bottom);
                Corner(left, top);
                Corner(right, top);
                Corner(right, bottom);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first + 2, first + 3, first);
            }

            void Corner(float x, float y) => mesh.AddVert(new Vector3(x, -y), color, new Vector2(
                Mathf.LerpUnclamped(uv.x, uv.z, (x - artLeft + cutLeft) / size.x),
                Mathf.LerpUnclamped(uv.w, uv.y, (y + cutTop) / size.y)));
        }
    }
}
