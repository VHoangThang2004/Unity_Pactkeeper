using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Chạy animation frame-by-frame (loop) cho 1 Image UI.
/// Gắn vào các nút menu của scene Quest (Match / Gacha / Story / Purchase).
/// Dùng unscaledTime nên vẫn chạy khi Time.timeScale = 0.
/// </summary>
[DisallowMultipleComponent]
public class QuestButtonFrameAnimator : MonoBehaviour
{
    [SerializeField] private Image targetImage;
    [SerializeField] private Sprite[] frames;
    [SerializeField, Min(1f)] private float framesPerSecond = 24f;

    float startTime;

    void Awake()
    {
        if (targetImage == null)
            targetImage = GetComponent<Image>();
    }

    void OnEnable()
    {
        startTime = Time.unscaledTime;
        Apply();
    }

    void Update()
    {
        Apply();
    }

    void Apply()
    {
        if (targetImage == null || frames == null || frames.Length == 0)
            return;

        int index = (int)((Time.unscaledTime - startTime) * framesPerSecond) % frames.Length;
        Sprite sprite = frames[index];
        if (sprite != null && targetImage.sprite != sprite)
            targetImage.sprite = sprite;
    }
}
