using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class StoryStageNode : MonoBehaviour
{
    [SerializeField] private TMP_Text numberText;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private Image indicator;
    [SerializeField] private Sprite normalIndicator;
    [SerializeField] private Sprite finalIndicator;
    [SerializeField] private Button button;

    private Vector3 _baseScale = Vector3.one;
    private bool _scaleCached = false;

    public int ChapterId { get; private set; }
    public int SceneId { get; private set; }
    public string SceneName { get; private set; }

    public void Setup(int chapterId, int sceneId, string sceneName, bool isLastScene, bool clickable, Action<int, int> onClick)
    {
        ChapterId = chapterId;
        SceneId = sceneId;
        SceneName = sceneName ?? "";

        if (!_scaleCached)
        {
            _baseScale = transform.localScale;
            _scaleCached = true;
        }

        if (numberText != null)
            numberText.text = $"{chapterId}.{sceneId}";
        if (nameText != null)
            nameText.text = SceneName;

        if (indicator != null)
        {
            Sprite sprite = isLastScene ? finalIndicator : normalIndicator;
            if (sprite != null)
                indicator.sprite = sprite;
        }

        if (button == null)
            button = GetComponent<Button>();
        if (button == null)
            return;

        button.onClick.RemoveAllListeners();
        button.interactable = clickable;
        if (clickable)
            button.onClick.AddListener(() => onClick?.Invoke(chapterId, sceneId));

        SetSelected(false);
    }

    public void SetSelected(bool selected)
    {
        if (!_scaleCached)
        {
            _baseScale = transform.localScale;
            _scaleCached = true;
        }

        transform.localScale = selected ? _baseScale * 1.14f : _baseScale;
        if (nameText != null)
            nameText.color = selected ? new Color(1f, 0.90f, 0.35f, 1f) : Color.white;
    }
}
