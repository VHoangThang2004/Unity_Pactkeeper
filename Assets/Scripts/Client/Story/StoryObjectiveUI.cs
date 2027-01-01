using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// The goal of a story battle. Announced large once when the battle starts, then only the enemies' faces under the
/// settings button, crossed out when they fall (a tile to reach: its text), plus the Instants left if they are limited.
/// Pointing at them opens the box with the full rules. A guided tutorial keeps that box open: it is what it explains.
/// Attach to the root Canvas of Assets/Prefabs/UI/StoryObjectivePanel.prefab.
/// </summary>
public class StoryObjectiveUI : MonoBehaviour
{
    [Header("Layout & Text References")]
    [SerializeField] private RectTransform panelContainer;
    [SerializeField] private TMP_Text headerText;
    [SerializeField] private TMP_Text primaryObjectiveText;
    [SerializeField] private TMP_Text casualtyObjectiveText;

    public RectTransform Panel => panelContainer;

    private static readonly Color NormalPrimaryColor = new Color32(0xF3, 0xE5, 0xC8, 0xFF);
    private static readonly Color CompletedPrimaryColor = new Color32(0x7E, 0xE0, 0x81, 0xFF);
    private static readonly Color NormalCasualtyColor = new Color32(0xE2, 0xCE, 0xA8, 0xFF);
    private static readonly Color AmberWarningColor = new Color32(0xFF, 0xC8, 0x57, 0xFF);
    private static readonly Color WarningCasualtyColor = new Color32(0xFF, 0x6B, 0x57, 0xFF);

    private ClientController _controller;
    private int _maxAllyDeathsAllowed = -1;
    private int _initialEnemyCount = -1;
    private int _initialAllyCount = -1;
    private bool _isExplicitlyHidden = false;
    private string _goalText;
    private bool _tutorialObjectiveCompleted = false;

    private void EnsurePrimaryTextWrap()
    {
        if (primaryObjectiveText == null) return;
        primaryObjectiveText.textWrappingMode = TextWrappingModes.Normal;
        primaryObjectiveText.enableAutoSizing = true;
        primaryObjectiveText.fontSizeMin = 13f;
        primaryObjectiveText.fontSizeMax = 18f;
    }

    /// <param name="goalText">Chapter 0 puzzles: "Win: goalText" and a clear "Lose" line. Empty = normal battle.</param>
    public void Configure(ClientController controller, int maxAllyDeathsAllowed, string goalText = null, bool enemiesFight = false)
    {
        _controller = controller;
        _maxAllyDeathsAllowed = maxAllyDeathsAllowed;
        _initialEnemyCount = -1;
        _initialAllyCount = -1;
        _isExplicitlyHidden = false;
        _goalText = goalText;
        _enemiesFight = enemiesFight;
        _tutorialObjectiveCompleted = false;
        _enemies.Clear();
        _instantsLeft = -1;
        _smallShows = null;

        EnsurePrimaryTextWrap();
        if (headerText != null)
            headerText.text = string.IsNullOrEmpty(goalText) ? "STAGE OBJECTIVE" : "GOAL";

        RefreshDisplay();
    }

    private bool _enemiesFight; // then losing every unit is the other way to lose

    private void DrawPuzzle(ClientMatchSession session)
    {
        if (primaryObjectiveText != null)
        {
            primaryObjectiveText.text = $"Win: {_goalText}";
            primaryObjectiveText.color = _tutorialObjectiveCompleted ? CompletedPrimaryColor : NormalPrimaryColor;
        }
        if (casualtyObjectiveText == null) return;

        casualtyObjectiveText.gameObject.SetActive(true);
        int max = session.Timeline.maxInstant;
        // Instants the player can still use, this one included
        int left = Mathf.Max(0, max + 1 - Mathf.Max(0, session.Timeline.currentInstant - session.InstantsLeftToFlow));
        casualtyObjectiveText.text = _enemiesFight ? $"Lose: all your units fall, or Instant {max + 1} begins" : $"Lose: Instant {max + 1} begins ({(left == 1 ? "last Instant!" : $"{left} Instants left")})";
        _instantsLeft = max < 150 ? left : -1;
        casualtyObjectiveText.color = left <= 1 ? WarningCasualtyColor : NormalCasualtyColor;
    }

    private System.Collections.IEnumerator BlinkOnce()
    {
        const float duration = 0.5f;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            panelContainer.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(Mathf.PI * t / duration));
            yield return null;
        }
        panelContainer.localScale = Vector3.one;
    }

    public void MarkTutorialCompleted()
    {
        _tutorialObjectiveCompleted = true;
        RefreshDisplay();
    }

    public void Show()
    {
        _isExplicitlyHidden = false;
        gameObject.SetActive(true);
        RefreshDisplay();
    }

    public void Hide()
    {
        _isExplicitlyHidden = true;
        if (panelContainer != null)
            panelContainer.gameObject.SetActive(false);
        gameObject.SetActive(false);
    }

    private void Update()
    {
        if (_isExplicitlyHidden)
            return;

        RefreshDisplay();
    }

    public void RefreshDisplay()
    {
        if (_isExplicitlyHidden || TutorialContext.HasBattleEnded)
        {
            SetShown(null);
            return;
        }

        var session = _controller != null ? _controller.session : null;
        bool isLoadingVisible = _controller != null &&
                                _controller.Scene != null &&
                                _controller.Scene.loadingScreen != null &&
                                _controller.Scene.loadingScreen.IsVisible;

        if (session == null || !_controller.IsMatchReady || isLoadingVisible)
        {
            SetShown(null);
            return;
        }

        var enemyTeam = session.GetEnemyTeamData();
        var ownedTeam = session.GetOwnedTeamData();
        if (enemyTeam == null || enemyTeam.unitIds == null || ownedTeam == null || ownedTeam.unitIds == null)
        {
            SetShown(null);
            return;
        }

        int currentEnemies = session.CountRealUnits(enemyTeam);
        int currentAllies = session.CountRealUnits(ownedTeam);

        if (_initialEnemyCount <= 0 && currentEnemies > 0)
            _initialEnemyCount = currentEnemies;
        else if (currentEnemies > _initialEnemyCount)
            _initialEnemyCount = currentEnemies;

        if (_initialAllyCount <= 0 && currentAllies > 0)
            _initialAllyCount = currentAllies;
        else if (currentAllies > _initialAllyCount)
            _initialAllyCount = currentAllies;

        if (!string.IsNullOrEmpty(_goalText))
        {
            DrawPuzzle(session);
            SetShown(session);
            return;
        }

        if (_initialEnemyCount <= 0)
            return;

        int defeatedEnemies = Mathf.Clamp(_initialEnemyCount - currentEnemies, 0, _initialEnemyCount);
        if (primaryObjectiveText != null)
        {
            primaryObjectiveText.text = $"Defeat all enemies ({defeatedEnemies} / {_initialEnemyCount})";
            primaryObjectiveText.color = (defeatedEnemies >= _initialEnemyCount)
                ? CompletedPrimaryColor
                : NormalPrimaryColor;
        }

        if (casualtyObjectiveText != null)
        {
            bool hasTightInstantLimit = session.Timeline.maxInstant > 0 && session.Timeline.maxInstant < 150;
            if (hasTightInstantLimit)
            {
                if (!casualtyObjectiveText.gameObject.activeSelf)
                    casualtyObjectiveText.gameObject.SetActive(true);

                int curInst = Mathf.Max(0, session.Timeline.currentInstant - session.InstantsLeftToFlow);
                int maxInst = session.Timeline.maxInstant;
                int left = Mathf.Max(0, maxInst - curInst);
                _instantsLeft = left;
                casualtyObjectiveText.text = $"Instants: {curInst} / {maxInst}";
                casualtyObjectiveText.color = left <= 3
                    ? WarningCasualtyColor
                    : (left <= 6 ? AmberWarningColor : NormalCasualtyColor);
            }
            else if (_maxAllyDeathsAllowed > 0)
            {
                if (!casualtyObjectiveText.gameObject.activeSelf)
                    casualtyObjectiveText.gameObject.SetActive(true);

                int alliesFallen = _initialAllyCount > 0
                    ? Mathf.Max(0, _initialAllyCount - currentAllies)
                    : 0;

                casualtyObjectiveText.text = $"Allies Fallen: {alliesFallen} / {_maxAllyDeathsAllowed}";
                casualtyObjectiveText.color = (alliesFallen >= _maxAllyDeathsAllowed)
                    ? WarningCasualtyColor
                    : NormalCasualtyColor;
            }
            else
            {
                if (casualtyObjectiveText.gameObject.activeSelf)
                    casualtyObjectiveText.gameObject.SetActive(false);
            }
        }
        SetShown(session);
    }

    // -------------------------------------------------------
    // Small faces and the announcement
    // -------------------------------------------------------

    private const float Face = 54f, Gap = 8f, Pad = 10f;
    private static readonly Color BoxColor = new Color32(0x24, 0x16, 0x12, 0xEB), EdgeColor = new Color32(0x7A, 0x5A, 0x3A, 0xFF);

    private readonly System.Collections.Generic.SortedDictionary<int, int> _enemies = new(); // unit id -> UId, the fallen ones too
    private int _instantsLeft = -1; // -1 = no tight limit
    private RectTransform _small;
    private string _smallShows;

    // null = nothing to show now
    private void SetShown(ClientMatchSession session)
    {
        bool guided = TutorialContext.IsGuidedBattleTutorial;
        bool small = session != null && !guided;
        if (small) DrawSmall(session);
        if (_small != null) _small.gameObject.SetActive(small);

        bool full = session != null && (guided || Hovered());
        if (panelContainer != null && panelContainer.gameObject.activeSelf != full)
        {
            panelContainer.gameObject.SetActive(full);
            panelContainer.localScale = Vector3.one;
            if (full && guided && isActiveAndEnabled) StartCoroutine(BlinkOnce());
        }
    }

    private bool Hovered()
    {
        var mouse = UnityEngine.InputSystem.Mouse.current;
        return mouse != null && _small != null && _small.gameObject.activeSelf
            && RectTransformUtility.RectangleContainsScreenPoint(_small, mouse.position.ReadValue(), null);
    }

    private void DrawSmall(ClientMatchSession session)
    {
        if (_enemies.Count == 0) // a player who comes back also sees who fell before
            foreach (MatchEvent e in session.Timeline.events ?? System.Array.Empty<MatchEvent>())
                foreach (MatchEvent.Hit hit in e.Hits ?? System.Array.Empty<MatchEvent.Hit>())
                    if (hit.Died && hit.Team != session.GetMyTeam()) _enemies[hit.UnitId] = hit.UId;
        foreach (UnitData unit in session.units)
            if (!unit.IsGhost && !session.IsMyUnit(unit.Id)) _enemies[unit.Id] = unit.UId;

        string limit = _instantsLeft < 0 ? "" : _instantsLeft == 1 ? "Last Instant!" : $"{_instantsLeft} Instants left";
        string line = _enemies.Count > 0 ? limit : limit == "" ? _goalText : $"{_goalText}\n{limit}";
        string shows = line;
        foreach (int id in _enemies.Keys) shows += session.GetUnitDataById(id) is { CurrentHP: > 0 } ? "+" : "x";
        if (shows == _smallShows) return;
        _smallShows = shows;

        if (_small != null) Destroy(_small.gameObject);
        _small = Box("SmallGoal", transform, EdgeColor);
        _small.anchorMin = _small.anchorMax = _small.pivot = Vector2.one;
        _small.anchoredPosition = new Vector2(-16f, -104f);
        Fill(Box("Back", _small, BoxColor), 2f);

        float width = _enemies.Count * (Face + Gap) - Gap, y = Pad;
        if (_enemies.Count > 0)
        {
            int i = _enemies.Count;
            foreach (var enemy in _enemies)
                DrawFace(_controller.Scene.unitPrefabRegistry.Get(enemy.Value), session.GetUnitDataById(enemy.Key) is not { CurrentHP: > 0 }, Pad + --i * (Face + Gap));
            y += Face + (line == "" ? 0f : 4f);
        }
        if (!string.IsNullOrEmpty(line))
        {
            TextMeshProUGUI text = Label(_small, line, 20f, _instantsLeft is 0 or 1 ? WarningCasualtyColor : NormalPrimaryColor);
            Vector2 size = text.GetPreferredValues(line);
            width = Mathf.Max(width, size.x);
            Place(text.rectTransform, Pad, y, size.x + 2f, size.y);
            text.alignment = TextAlignmentOptions.TopRight;
            y += size.y;
        }
        _small.sizeDelta = new Vector2(width + 2f * Pad, y + Pad);
    }

    private void DrawFace(GameObject prefab, bool fallen, float x)
    {
        RectTransform frame = Box("Enemy", _small, fallen ? new Color32(0x3A, 0x30, 0x30, 255) : new Color32(0x6D, 0x24, 0x22, 255));
        Place(frame, x, Pad, Face, Face);
        frame.gameObject.AddComponent<RectMask2D>();
        Sprite portrait = prefab != null ? prefab.GetComponent<ClientUnit>()?.unitImg : null;
        if (portrait != null)
        {
            RectTransform face = Box("Face", frame, fallen ? new Color(0.55f, 0.55f, 0.55f) : Color.white);
            var image = face.GetComponent<Image>();
            image.sprite = portrait;
            image.preserveAspect = true;
            Fill(face, -12f); // the pictures have wide empty edges
        }
        if (!fallen) return;
        foreach (float angle in new[] { 45f, -45f })
        {
            RectTransform bar = Box("Cross", frame, WarningCasualtyColor);
            bar.sizeDelta = new Vector2(Face * 1.3f, 6f);
            bar.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
    }

    /// <summary>The goal in large letters over the board, once at the start. The tutorial and the first turn wait for it.</summary>
    public System.Collections.IEnumerator Announce()
    {
        // Not behind the loading screen, and not while it fades out
        yield return new WaitWhile(() => _controller != null && _controller.Scene != null && _controller.Scene.loadingScreen != null && _controller.Scene.loadingScreen.IsVisible);
        yield return new WaitForSecondsRealtime(0.5f);

        string goal = string.IsNullOrEmpty(_goalText) ? "Defeat all enemies" : _goalText;
        RectTransform band = Box("GoalBand", transform, EdgeColor);
        band.anchorMin = new Vector2(0f, 0.5f);
        band.anchorMax = new Vector2(1f, 0.5f);
        band.anchoredPosition = new Vector2(0f, 60f);
        band.sizeDelta = new Vector2(0f, 200f);
        RectTransform back = Box("Back", band, new Color32(0x16, 0x0D, 0x0B, 0xFF));
        Fill(back, 4f);
        back.offsetMin = new Vector2(0f, 4f);
        back.offsetMax = new Vector2(0f, -4f);
        TextMeshProUGUI small = Label(band, "GOAL", 28f, AmberWarningColor), large = Label(band, goal, 64f, NormalPrimaryColor);
        Fill(small.rectTransform, 0f);
        Fill(large.rectTransform, 0f);
        small.margin = new Vector4(0f, 0f, 0f, 108f);
        large.margin = new Vector4(0f, 34f, 0f, 0f);
        small.alignment = large.alignment = TextAlignmentOptions.Center;

        const float duration = 2.4f, open = 0.2f;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            band.localScale = new Vector3(1f, Mathf.SmoothStep(0f, 1f, Mathf.Min(t, duration - t) / open), 1f);
            yield return null;
        }
        Destroy(band.gameObject);
    }

    // Nothing here catches the mouse: the board below stays usable
    private static RectTransform Box(string name, Transform parent, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        image.raycastTarget = false;
        return image.rectTransform;
    }

    private TextMeshProUGUI Label(Transform parent, string content, float size, Color color)
    {
        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        if (headerText != null) text.font = headerText.font;
        text.text = content;
        text.fontSize = size;
        text.color = color;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }

    // From the parent's top right corner
    private static void Place(RectTransform rect, float right, float top, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-right, -top);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static void Fill(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * inset;
        rect.offsetMax = Vector2.one * -inset;
    }
}
