using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class QuestTrackPresenter : MonoBehaviour
{
    public const string RuleIdKey = "TrackedQuestRuleId";
    public const string ActionTypeKey = "TrackedQuestActionType";
    public const string TextKey = "TrackedQuestText";

    public static string PendingMenu;
    public static string PendingFocusRuleId;

    public static string ConsumePendingFocusRuleId()
    {
        string id = PendingFocusRuleId;
        PendingFocusRuleId = null;
        return id;
    }

    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;
    [SerializeField] private GameObject panel;
    [SerializeField] private TMP_Text bodyText;
    [SerializeField] private Image indicatorImage;
    [SerializeField] private Image typeImage;
    [SerializeField] private Button goButton;

    [Tooltip("0 = chưa làm, 1 = đang làm, 2 = đã hoàn thành")]
    [SerializeField] private Sprite[] indicatorSprites;

    [Tooltip("0 = Match, 1 = Gacha, 2 = Story, 3 = Purchase")]
    [SerializeField] private Sprite[] typeSprites;

    [System.Serializable] private class RuleDto
    {
        public string id;
        public string title;
        public string description;
        public string actionType;
        public int targetCount;
    }

    [System.Serializable] private class ProgressDto
    {
        public string ruleId;
        public int currentCount;
        public bool isCompleted;
        public bool isReceived;
    }

    [System.Serializable] private class RuleWrapper { public RuleDto[] items; }
    [System.Serializable] private class ProgressWrapper { public ProgressDto[] items; }

    private string _trackedRuleId;
    private bool _isReadyToClaim;

    void Awake()
    {
        if (goButton != null)
            goButton.onClick.AddListener(OnGoClicked);

        if (panel != null)
            panel.SetActive(false);
    }

    void Start()
    {
        ShowFromSaved();
        if (PlayerSession.IsLoggedIn)
            StartCoroutine(RefreshFromServer());
    }

    void OnDestroy()
    {
        if (goButton != null)
            goButton.onClick.RemoveListener(OnGoClicked);
    }

    public void ApplyPendingNavigation(MainMenuManager menu)
    {
        string pending = PendingMenu;
        PendingMenu = null;
        if (menu == null || string.IsNullOrEmpty(pending))
            return;

        if (pending == "Shop")
            menu.OpenShopTab();
        else if (pending == "TopUp")
            menu.OpenTopUpTab();
        else if (pending == "Match")
            menu.OpenMatchmodeMenu();
    }

    public static void Remember(string ruleId, string actionType, string body)
    {
        PlayerPrefs.SetString(RuleIdKey, ruleId ?? string.Empty);
        PlayerPrefs.SetString(ActionTypeKey, actionType ?? string.Empty);
        PlayerPrefs.SetString(TextKey, body ?? string.Empty);
        PlayerPrefs.Save();
    }

    public static void Forget()
    {
        PlayerPrefs.DeleteKey(RuleIdKey);
        PlayerPrefs.DeleteKey(ActionTypeKey);
        PlayerPrefs.DeleteKey(TextKey);
        PlayerPrefs.Save();
    }

    public static bool IsTracking(string ruleId)
    {
        return !string.IsNullOrEmpty(ruleId)
            && PlayerPrefs.GetString(RuleIdKey, string.Empty) == ruleId;
    }

    public static void Go(string actionType, SceneConfig scenes, MainMenuManager menu)
    {
        if (scenes == null || string.IsNullOrEmpty(actionType))
            return;

        switch (actionType)
        {
            case "StoryProgress":
                UISceneTransition.LoadScene(scenes.storyProgressScene);
                break;
            case "GachaPull":
                UISceneTransition.LoadScene(scenes.gachaScene);
                break;
            case "MatchResult":
                OpenOnMenu("Match", scenes, menu);
                break;
            case "Purchase":
                OpenOnMenu("TopUp", scenes, menu);
                break;
            case "ShopPurchase":
                OpenOnMenu("Shop", scenes, menu);
                break;
        }
    }

    static void OpenOnMenu(string pending, SceneConfig scenes, MainMenuManager menu)
    {
        if (menu != null)
        {
            if (pending == "Shop") menu.OpenShopTab();
            else if (pending == "TopUp") menu.OpenTopUpTab();
            else menu.OpenMatchmodeMenu();
            return;
        }

        PendingMenu = pending;
        UISceneTransition.LoadScene(scenes.mainMenuScene);
    }

    void OnGoClicked()
    {
        if (_isReadyToClaim && sceneConfig != null && !string.IsNullOrEmpty(sceneConfig.questScene))
        {
            PendingFocusRuleId = !string.IsNullOrEmpty(_trackedRuleId)
                ? _trackedRuleId
                : PlayerPrefs.GetString(RuleIdKey, string.Empty);
            UISceneTransition.LoadScene(sceneConfig.questScene);
            return;
        }

        var menu = GetComponent<MainMenuManager>();
        Go(PlayerPrefs.GetString(ActionTypeKey, string.Empty), sceneConfig, menu);
    }

    void ShowFromSaved()
    {
        string ruleId = PlayerPrefs.GetString(RuleIdKey, string.Empty);
        _trackedRuleId = ruleId;
        _isReadyToClaim = false;

        if (string.IsNullOrEmpty(ruleId))
        {
            if (panel != null)
                panel.SetActive(false);
            return;
        }

        if (panel != null)
            panel.SetActive(true);

        if (bodyText != null)
            bodyText.text = PlayerPrefs.GetString(TextKey, string.Empty);

        ApplySprite(typeImage, TypeSprite(PlayerPrefs.GetString(ActionTypeKey, string.Empty)));
    }

    IEnumerator RefreshFromServer()
    {
        string ruleId = PlayerPrefs.GetString(RuleIdKey, string.Empty);
        if (string.IsNullOrEmpty(ruleId) || config == null)
            yield break;

        RuleDto rule = null;
        using (var req = UnityWebRequest.Get($"{config.backendUrl}/api/rewardrule/active"))
        {
            config.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<RuleWrapper>("{\"items\":" + req.downloadHandler.text + "}");
                if (wrapper != null && wrapper.items != null)
                {
                    foreach (var item in wrapper.items)
                    {
                        if (item != null && item.id == ruleId)
                        {
                            rule = item;
                            break;
                        }
                    }
                }
            }
        }

        if (rule == null)
        {
            ShowFromSaved();
            yield break;
        }

        PlayerPrefs.SetString(ActionTypeKey, rule.actionType ?? string.Empty);
        string body = !string.IsNullOrWhiteSpace(rule.description) ? rule.description : rule.title;
        PlayerPrefs.SetString(TextKey, body ?? string.Empty);
        PlayerPrefs.Save();

        ProgressDto progress = null;
        using (var req = UnityWebRequest.Get($"{config.backendUrl}/api/rewardprogress"))
        {
            config.SetHeaders(req, PlayerSession.Token);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var wrapper = JsonUtility.FromJson<ProgressWrapper>("{\"items\":" + req.downloadHandler.text + "}");
                if (wrapper != null && wrapper.items != null)
                {
                    foreach (var item in wrapper.items)
                    {
                        if (item != null && item.ruleId == ruleId)
                        {
                            progress = item;
                            break;
                        }
                    }
                }
            }
        }

        _trackedRuleId = ruleId;

        if (progress != null && progress.isReceived)
        {
            Forget();
            _trackedRuleId = null;
            _isReadyToClaim = false;
            if (panel != null)
                panel.SetActive(false);
            yield break;
        }

        _isReadyToClaim = progress != null && progress.isCompleted && !progress.isReceived;

        if (bodyText != null)
        {
            string baseBody = body ?? string.Empty;
            if (_isReadyToClaim)
            {
                bodyText.text = $"{baseBody} <color=#5CE67A>(Ready to Claim!)</color>";
            }
            else if (rule.targetCount > 0)
            {
                int current = Mathf.Min(progress?.currentCount ?? 0, rule.targetCount);
                bodyText.text = $"{baseBody} ({current}/{rule.targetCount})";
            }
            else
            {
                bodyText.text = baseBody;
            }
        }

        ApplySprite(typeImage, TypeSprite(rule.actionType));
        ApplySprite(indicatorImage, IndicatorSprite(progress));

        if (panel != null)
            panel.SetActive(true);
    }

    Sprite TypeSprite(string actionType)
    {
        if (typeSprites == null)
            return null;

        int index = actionType switch
        {
            "MatchResult" => 0,
            "GachaPull" => 1,
            "StoryProgress" => 2,
            "Purchase" => 3,
            "ShopPurchase" => 3,
            _ => -1
        };

        if (index < 0 || index >= typeSprites.Length)
            return null;

        return typeSprites[index];
    }

    Sprite IndicatorSprite(ProgressDto progress)
    {
        if (indicatorSprites == null)
            return null;

        int index = 0;
        if (progress != null && progress.isCompleted)
            index = 2;
        else if (progress != null && progress.currentCount > 0)
            index = 1;

        if (index >= indicatorSprites.Length)
            return null;

        return indicatorSprites[index];
    }

    static void ApplySprite(Image image, Sprite sprite)
    {
        if (image == null || sprite == null)
            return;

        image.sprite = sprite;
        image.enabled = true;
    }
}
