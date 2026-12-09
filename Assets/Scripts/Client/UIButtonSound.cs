using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class UIButtonSound : MonoBehaviour, IPointerEnterHandler
{
    public AudioClip clickSfx;
    [SerializeField] private bool playHover = true;

    private Button cachedButton;

    void Awake()
    {
        cachedButton = GetComponent<Button>();
    }

    public void PlayClick()
    {
        if (AudioManager.Instance == null) return;
        if (AudioManager.Instance.HasSemanticUiSfxPlayedThisFrame) return;

        if (clickSfx != null)
            AudioManager.Instance.PlaySFX(clickSfx);
        else
            AudioManager.Instance.PlayFallbackUIClick();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!playHover || AudioManager.Instance == null) return;
        if (cachedButton != null && !cachedButton.IsInteractable()) return;
        AudioManager.Instance.PlayUI(UISfxType.Hover);
    }
}
