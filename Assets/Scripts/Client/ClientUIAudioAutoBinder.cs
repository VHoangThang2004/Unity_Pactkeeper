using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Automatically attaches subtle Hover + non-conflicting fallback Click SFX to UI Buttons
/// across all client scenes (including scenes without manual UIButtonSound components),
/// without ever double-playing over existing UIButtonSound or semantic SFX (Confirm/Cancel/Wait/Tab/Equip/Claim).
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
        StartCoroutine(BindAfterFrame());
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
        StartCoroutine(BindAfterFrame());
    }

    private IEnumerator BindAfterFrame()
    {
        // Wait 1 frame so scene Awake/Start register semantic listeners first;
        // fallback click listener then runs last and stays silent if a semantic SFX fired this frame.
        yield return null;
        BindAllSceneButtons();
    }

    public static void BindAllSceneButtons()
    {
        var buttons = FindObjectsByType<Button>(FindObjectsInactive.Include);
        for (int i = 0; i < buttons.Length; i++)
        {
            var btn = buttons[i];
            if (btn == null) continue;
            if (btn.GetComponent<UIButtonSound>() != null) continue;
            if (btn.GetComponent<AutoUIButtonAudioHook>() != null) continue;
            if (btn.GetComponentInParent<TutorialDialogBoxUI>(true) != null) continue;

            var hook = btn.gameObject.AddComponent<AutoUIButtonAudioHook>();
            hook.Init(btn);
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
        if (button != null && !button.interactable) return;
        AudioManager.Instance.PlayUI(UISfxType.Hover);
    }
}
