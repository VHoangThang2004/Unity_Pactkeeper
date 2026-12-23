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

    private static readonly Color NormalPrimaryColor = new Color32(0xF3, 0xE5, 0xC8, 0xFF);
    private static readonly Color CompletedPrimaryColor = new Color32(0x7E, 0xE0, 0x81, 0xFF);
    private static readonly Color NormalCasualtyColor = new Color32(0xE2, 0xCE, 0xA8, 0xFF);
    private static readonly Color AmberWarningColor = new Color32(0xFF, 0xC8, 0x57, 0xFF);
    private static readonly Color WarningCasualtyColor = new Color32(0xFF, 0x6B, 0x57, 0xFF);

    private ClientController _controller;
    private int _chapterId = -1;
    private int _sceneId = -1;
    private int _maxAllyDeathsAllowed = -1;
    private int _initialEnemyCount = -1;
    private int _initialAllyCount = -1;
    private bool _isExplicitlyHidden = false;
    private bool _isTutorialObjectiveMode = false;
    private string _tutorialHeader = "DRILL GOAL";
    private string _tutorialObjectiveText = string.Empty;
    private bool _tutorialObjectiveCompleted = false;
    private string _lastAppliedPrimaryText = null;

    private void EnsurePrimaryTextWrap()
    {
        if (primaryObjectiveText == null) return;
        primaryObjectiveText.textWrappingMode = TextWrappingModes.Normal;
        primaryObjectiveText.enableAutoSizing = true;
        primaryObjectiveText.fontSizeMin = 13f;
        primaryObjectiveText.fontSizeMax = 18f;
    }

    public void Configure(ClientController controller, int chapterId, int sceneId, int maxAllyDeathsAllowed)
    {
        _controller = controller;
        _chapterId = chapterId;
        _sceneId = sceneId;
        _maxAllyDeathsAllowed = maxAllyDeathsAllowed;
        _initialEnemyCount = -1;
        _initialAllyCount = -1;
        _isExplicitlyHidden = false;
        _isTutorialObjectiveMode = false;
        _tutorialObjectiveCompleted = false;
        _lastAppliedPrimaryText = null;

        EnsurePrimaryTextWrap();
        if (headerText != null)
            headerText.text = "STAGE OBJECTIVE";

        RefreshDisplay();
    }

    public void ConfigureTutorial(ClientController controller, int chapterId, int sceneId, string header, string objectiveText)
    {
        _controller = controller;
        _chapterId = chapterId;
        _sceneId = sceneId;
        _maxAllyDeathsAllowed = -1;
        _initialEnemyCount = -1;
        _initialAllyCount = -1;
        _isExplicitlyHidden = false;
        _isTutorialObjectiveMode = true;
        _tutorialHeader = string.IsNullOrEmpty(header) ? "DRILL GOAL" : header;
        _tutorialObjectiveText = objectiveText ?? string.Empty;
        _tutorialObjectiveCompleted = false;
        _lastAppliedPrimaryText = null;

        EnsurePrimaryTextWrap();
        if (headerText != null)
            headerText.text = _tutorialHeader;

        RefreshDisplay();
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

        if (_isTutorialObjectiveMode)
        {
            if (panelContainer != null && !panelContainer.gameObject.activeSelf)
                panelContainer.gameObject.SetActive(true);

            if (headerText != null)
                headerText.text = _tutorialHeader;

            bool completed = _tutorialObjectiveCompleted || (_sceneId == 3 && _initialEnemyCount > 0 && currentEnemies == 0);
            if (primaryObjectiveText != null)
            {
                if (_lastAppliedPrimaryText != _tutorialObjectiveText)
                {
                    _lastAppliedPrimaryText = _tutorialObjectiveText;
                    primaryObjectiveText.text = _tutorialObjectiveText;
                    if (panelContainer != null)
                        LayoutRebuilder.ForceRebuildLayoutImmediate(panelContainer);
                }
                primaryObjectiveText.color = completed ? CompletedPrimaryColor : NormalPrimaryColor;
            }

            if (casualtyObjectiveText != null && casualtyObjectiveText.gameObject.activeSelf)
                casualtyObjectiveText.gameObject.SetActive(false);

            return;
        }

        if (_initialEnemyCount <= 0)
            return;

        if (panelContainer != null && !panelContainer.gameObject.activeSelf)
            panelContainer.gameObject.SetActive(true);

        int defeatedEnemies = Mathf.Clamp(_initialEnemyCount - currentEnemies, 0, _initialEnemyCount);
        bool isDummyDrill = _chapterId == 0 && (_sceneId == 1 || _sceneId == 2);
        string primaryLabel = isDummyDrill
            ? (_initialEnemyCount == 1 ? "Defeat Training Dummy" : "Defeat all Straw Dummies")
            : "Defeat all enemies";
        if (primaryObjectiveText != null)
        {
            primaryObjectiveText.text = $"{primaryLabel} ({defeatedEnemies} / {_initialEnemyCount})";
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
