using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Automatically attaches:
/// 1) Subtle Hover + non-conflicting fallback Click SFX to UI Buttons without UIButtonSound.
/// 2) Safe LayoutGroup/ScrollRect-friendly UIButtonVisualFeedback (localScale hover/press + silhouette brightness lift/sheen)
///    to all eligible UI Buttons (skipping overlays, TutorialDialogBoxUI, and ReplayBar).
/// </summary>
public class ClientUIAudioAutoBinder : MonoBehaviour
{
    private static ClientUIAudioAutoBinder instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Application.isBatchMode) return;
        if (instance != null) return;

        var go = new GameObject("ClientUIAudioAutoBinder");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ClientUIAudioAutoBinder>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        StartCoroutine(BindAfterSceneLoad());
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return;
        StartCoroutine(BindAfterSceneLoad());
    }

    private IEnumerator BindAfterSceneLoad()
    {
        // Pass 1: Wait 1 frame so scene Awake/Start register semantic listeners first;
        // fallback click listener then runs last and stays silent if a semantic SFX fired this frame.
        yield return null;
        BindAllSceneButtons();

        // Pass 2: Catch dynamically populated list rows (Quest/Shop/UnitList/Ranking/Inventory) after async UI build.
        yield return new WaitForSecondsRealtime(0.55f);
        BindAllSceneButtons();
    }

    public static void BindAllSceneButtons()
    {
        var buttons = FindObjectsByType<Button>(FindObjectsInactive.Include);
        for (int i = 0; i < buttons.Length; i++)
        {
            var btn = buttons[i];
            if (btn == null) continue;

            bool isTutorialDialog = btn.GetComponentInParent<TutorialDialogBoxUI>(true) != null;
            bool isReplayBar = btn.GetComponentInParent<StoryReplayBarUI>(true) != null
                            || btn.GetComponentInParent<TutorialReplayUIController>(true) != null;

            // Attach fallback audio hook if no manual UIButtonSound exists (skip TutorialDialogBox & ReplayBar)
            if (!isTutorialDialog && !isReplayBar
                && btn.GetComponent<UIButtonSound>() == null
                && btn.GetComponent<AutoUIButtonAudioHook>() == null)
            {
                var audioHook = btn.gameObject.AddComponent<AutoUIButtonAudioHook>();
                audioHook.Init(btn);
            }

            // Attach safe visual hover/press feedback to all eligible buttons (including ones with UIButtonSound)
            if (btn.GetComponent<UIButtonVisualFeedback>() == null && UIButtonVisualFeedback.IsEligible(btn))
            {
                var visualHook = btn.gameObject.AddComponent<UIButtonVisualFeedback>();
                visualHook.Init(btn);
            }
        }
    }
}

public class AutoUIButtonAudioHook : MonoBehaviour, IPointerEnterHandler
{
    private Button button;

    public void Init(Button target)
    {
        button = target;
        if (button != null)
            button.onClick.AddListener(OnClicked);
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(OnClicked);
    }

    private void OnClicked()
    {
        if (AudioManager.Instance == null) return;
        AudioManager.Instance.PlayFallbackUIClick();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (AudioManager.Instance == null) return;
        if (button != null && !button.IsInteractable()) return;
        AudioManager.Instance.PlayUI(UISfxType.Hover);
    }
}
