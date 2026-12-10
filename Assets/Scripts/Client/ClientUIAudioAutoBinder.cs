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

            // Skip full-screen backdrop click-catchers (e.g. BackGround Button in 8_UnitConfig),
            // invisible hit-catchers, TutorialDialogBox, and ReplayBar for BOTH audio and visual hooks.
            if (!UIButtonVisualFeedback.IsEligible(btn))
                continue;

            // Attach fallback audio hook if no manual UIButtonSound exists.
            // Disable Hover SFX on OptionItem / ScrollRect list rows so scrolling or sweeping
            // across dense item lists never spams hover audio or interferes with BGM.
            if (btn.GetComponent<UIButtonSound>() == null
                && btn.GetComponent<AutoUIButtonAudioHook>() == null)
            {
                bool allowHoverSfx = ShouldPlayHoverSfx(btn);
                var audioHook = btn.gameObject.AddComponent<AutoUIButtonAudioHook>();
                audioHook.Init(btn, allowHoverSfx);
            }

            // Attach safe visual hover/press feedback to all eligible buttons (including ones with UIButtonSound)
            if (btn.GetComponent<UIButtonVisualFeedback>() == null)
            {
                var visualHook = btn.gameObject.AddComponent<UIButtonVisualFeedback>();
                visualHook.Init(btn);
            }
        }
    }

    public static bool ShouldPlayHoverSfx(Button btn)
    {
        if (btn == null) return false;
        // Mute Hover SFX on UnitConfig equipment/skill option rows and any ScrollRect list items
        if (btn.GetComponentInParent<OptionItem>(true) != null) return false;
        if (btn.GetComponentInParent<ScrollRect>(true) != null) return false;
        return true;
    }
}

public class AutoUIButtonAudioHook : MonoBehaviour, IPointerEnterHandler
{
    private Button button;
    private bool allowHoverSfx = true;
    private float lastSelfHoverTime = -10f;

    public void Init(Button target, bool allowHover = true)
    {
        button = target;
        allowHoverSfx = allowHover;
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
        if (!allowHoverSfx) return;
        if (AudioManager.Instance == null) return;
        if (button != null && !button.IsInteractable()) return;
        // Skip hover SFX while dragging a ScrollRect or holding mouse button down
        if (eventData != null && eventData.dragging) return;
        if (UIButtonVisualFeedback.IsLeftMousePressed()) return;
        if (Time.unscaledTime - lastSelfHoverTime < 0.18f) return;

        lastSelfHoverTime = Time.unscaledTime;
        AudioManager.Instance.PlayUI(UISfxType.Hover);
    }
}
