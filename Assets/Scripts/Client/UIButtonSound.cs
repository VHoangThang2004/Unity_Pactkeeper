using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class UIButtonSound : MonoBehaviour, IPointerEnterHandler
{
    public AudioClip clickSfx;
    [SerializeField] private bool playHover = true;

    private Button cachedButton;
    private bool isScrollComponent;
    private float lastSelfHoverTime = -10f;
    private float lastSelfClickTime = -10f;

    void Awake()
    {
        cachedButton = GetComponent<Button>();
        // Never emit click/hover sounds if attached directly to a ScrollRect or Scrollbar
        isScrollComponent = GetComponent<ScrollRect>() != null || GetComponent<Scrollbar>() != null;
    }

    public void PlayClick()
    {
        if (isScrollComponent) return;
        if (AudioManager.Instance == null) return;
        if (AudioManager.Instance.HasSemanticUiSfxPlayedThisFrame) return;
        if (Time.unscaledTime - lastSelfClickTime < 0.06f) return;
        lastSelfClickTime = Time.unscaledTime;

        if (clickSfx != null)
            AudioManager.Instance.PlaySFX(clickSfx, 0.72f, 1f);
        else
            AudioManager.Instance.PlayFallbackUIClick();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (isScrollComponent) return;
        if (!playHover || AudioManager.Instance == null) return;
        if (cachedButton != null)
        {
            if (!cachedButton.IsInteractable()) return;
            if (!UIButtonVisualFeedback.IsEligible(cachedButton)) return;
            if (!ClientUIAudioAutoBinder.ShouldPlayHoverSfx(cachedButton)) return;
        }
        if (eventData != null && eventData.dragging) return;
        if (UIButtonVisualFeedback.IsLeftMousePressed()) return;
        if (Time.unscaledTime - lastSelfHoverTime < 0.18f) return;

        lastSelfHoverTime = Time.unscaledTime;
        AudioManager.Instance.PlayUI(UISfxType.Hover);
    }
}
