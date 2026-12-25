using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Live in-battle objective tracker for Story PvE battles (C1_S1..C4_S1).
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

        EnsurePrimaryTextWrap();
        if (headerText != null)
            headerText.text = string.IsNullOrEmpty(goalText) ? "STAGE OBJECTIVE" : "GOAL";

        RefreshDisplay();
    }

    private bool _enemiesFight; // then losing every unit is the other way to lose

    private void DrawPuzzle(ClientMatchSession session)
    {
        if (panelContainer != null && !panelContainer.gameObject.activeSelf)
        {
            panelContainer.gameObject.SetActive(true);
            if (isActiveAndEnabled) StartCoroutine(BlinkOnce());
        }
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
            if (panelContainer != null && panelContainer.gameObject.activeSelf)
                panelContainer.gameObject.SetActive(false);
            return;
        }

        var session = _controller != null ? _controller.session : null;
        bool isLoadingVisible = _controller != null &&
                                _controller.Scene != null &&
                                _controller.Scene.loadingScreen != null &&
                                _controller.Scene.loadingScreen.IsVisible;

        if (session == null || !_controller.IsMatchReady || isLoadingVisible)
        {
            if (panelContainer != null && panelContainer.gameObject.activeSelf)
                panelContainer.gameObject.SetActive(false);
            return;
        }

        var enemyTeam = session.GetEnemyTeamData();
        var ownedTeam = session.GetOwnedTeamData();
        if (enemyTeam == null || enemyTeam.unitIds == null || ownedTeam == null || ownedTeam.unitIds == null)
        {
            if (panelContainer != null && panelContainer.gameObject.activeSelf)
                panelContainer.gameObject.SetActive(false);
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
            return;
        }

        if (_initialEnemyCount <= 0)
            return;

        if (panelContainer != null && !panelContainer.gameObject.activeSelf)
            panelContainer.gameObject.SetActive(true);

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
    }
}
