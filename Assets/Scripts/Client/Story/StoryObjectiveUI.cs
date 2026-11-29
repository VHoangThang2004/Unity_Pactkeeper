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
    private static readonly Color WarningCasualtyColor = new Color32(0xFF, 0x6B, 0x57, 0xFF);

    private ClientController _controller;
    private int _chapterId = -1;
    private int _sceneId = -1;
    private int _maxAllyDeathsAllowed = -1;
    private int _initialEnemyCount = -1;
    private int _initialAllyCount = -1;
    private bool _isExplicitlyHidden = false;

    public void Configure(ClientController controller, int chapterId, int sceneId, int maxAllyDeathsAllowed)
    {
        _controller = controller;
        _chapterId = chapterId;
        _sceneId = sceneId;
        _maxAllyDeathsAllowed = maxAllyDeathsAllowed;
        _initialEnemyCount = -1;
        _initialAllyCount = -1;
        _isExplicitlyHidden = false;

        if (headerText != null && string.IsNullOrEmpty(headerText.text))
            headerText.text = "STAGE OBJECTIVE";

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

        int currentEnemies = enemyTeam.unitIds.Count;
        int currentAllies = ownedTeam.unitIds.Count;

        if (_initialEnemyCount <= 0 && currentEnemies > 0)
            _initialEnemyCount = currentEnemies;
        else if (currentEnemies > _initialEnemyCount)
            _initialEnemyCount = currentEnemies;

        if (_initialAllyCount <= 0 && currentAllies > 0)
            _initialAllyCount = currentAllies;
        else if (currentAllies > _initialAllyCount)
            _initialAllyCount = currentAllies;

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
            if (_maxAllyDeathsAllowed > 0)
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
