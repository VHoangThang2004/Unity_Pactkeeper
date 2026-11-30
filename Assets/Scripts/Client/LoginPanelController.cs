using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Quản lý các UI element trong Login scene.
/// Attach vào GameObject LoginManager.
/// </summary>
public class LoginPanelController : MonoBehaviour
{
    [Header("Buttons")]
    [SerializeField] private Button topUpButton;
    [SerializeField] private Button landingPageButton;

    [Header("Top Up")]
    [Tooltip("URL trang top up đã deploy — chỉnh sửa trực tiếp trong Inspector.")]
    [SerializeField] private string topUpUrl = "https://your-topup-site.vercel.app";

    [Header("Landing Page")]
    [Tooltip("Link mở trên trình duyệt khi bấm LandingPageButton.")]
    [SerializeField] private string landingPageUrl = "https://www.google.com";

    [Header("Music")]
    [Tooltip("Nhạc nền màn Login (loop, đi qua AudioManager nên chịu ảnh hưởng của Setting âm lượng).")]
    [SerializeField] private AudioClip loginMusic;

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    void Start()
    {
        if (AudioManager.Instance != null && loginMusic != null)
            AudioManager.Instance.PlayBGM(loginMusic);
    }

    void Awake()
    {
        if (topUpButton != null)
            topUpButton.onClick.AddListener(OnTopUpClicked);
        if (landingPageButton != null)
            landingPageButton.onClick.AddListener(OnLandingPageClicked);
    }

    void OnDestroy()
    {
        if (topUpButton != null)
            topUpButton.onClick.RemoveListener(OnTopUpClicked);
        if (landingPageButton != null)
            landingPageButton.onClick.RemoveListener(OnLandingPageClicked);
    }

    // ── Handlers ──────────────────────────────────────────────────────────────

    void OnTopUpClicked()
    {
        if (string.IsNullOrWhiteSpace(topUpUrl))
        {
            Debug.LogWarning("[LoginPanelController] Top Up URL chưa được cấu hình.");
            return;
        }

        Application.OpenURL(topUpUrl);
    }

    void OnLandingPageClicked()
    {
        if (string.IsNullOrWhiteSpace(landingPageUrl))
        {
            Debug.LogWarning("[LoginPanelController] Landing page URL chưa được cấu hình.");
            return;
        }

        Application.OpenURL(landingPageUrl);
    }
}
