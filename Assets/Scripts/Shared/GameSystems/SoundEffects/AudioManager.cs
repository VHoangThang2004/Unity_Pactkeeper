using UnityEngine;
using UnityEngine.Audio;

public class AudioManager : MonoBehaviour
{
    // Tạo Singleton để có thể gọi từ bất kì script nào
    public static AudioManager Instance { get; private set; }

    [Header("Audio Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;

    [Header("Audio Mixer")]
    [SerializeField] private AudioMixer audioMixer;

    private AudioMixerGroup musicGroup;
    private AudioMixerGroup sfxGroup;

    private void Awake()
    {
        // Kiểm tra xem đã có AudioManager nào tồn tại chưa
        if (Instance == null)
        {
            Instance = this;
            // Giữ cho GameObject này không bị xóa khi đổi Scene
            DontDestroyOnLoad(gameObject);
            ResolveGroups();
        }
        else
        {
            // Nếu chuyển scene mà bị duplicate thì xóa cái mới
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        if (Instance != this) return;
        ApplySavedSettings();
    }

    void ResolveGroups()
    {
        if (musicSource != null) musicGroup = musicSource.outputAudioMixerGroup;
        if (sfxSource != null) sfxGroup = sfxSource.outputAudioMixerGroup;

        if (audioMixer == null) return;
        if (musicGroup == null)
        {
            var found = audioMixer.FindMatchingGroups("Music");
            if (found.Length > 0) musicGroup = found[0];
        }
        if (sfxGroup == null)
        {
            var found = audioMixer.FindMatchingGroups("SFX");
            if (found.Length > 0) sfxGroup = found[0];
        }
    }

    // Đọc cài đặt đã lưu (PlayerPrefs) và áp lên mixer ngay khi game khởi động,
    // không cần mở tab Setting.
    public void ApplySavedSettings()
    {
        float master = PlayerPrefs.GetFloat("MasterVolume", 1f);
        float music = PlayerPrefs.GetFloat("MusicVolume", 1f);
        float sfx = PlayerPrefs.GetFloat("SfxVolume", 1f);
        bool muted = PlayerPrefs.GetInt("MuteAll", 0) == 1;

        SetVolume("MasterVolume", muted ? 0.0001f : master);
        SetVolume("MusicVolume", music);
        SetVolume("SfxVolume", sfx);
    }

    // Đưa AudioSource tạo lúc runtime vào mixer để slider Setting điều khiển được.
    public static void RouteToMusic(AudioSource source)
    {
        if (source != null && Instance != null && Instance.musicGroup != null)
            source.outputAudioMixerGroup = Instance.musicGroup;
    }

    public static void RouteToSfx(AudioSource source)
    {
        if (source != null && Instance != null && Instance.sfxGroup != null)
            source.outputAudioMixerGroup = Instance.sfxGroup;
    }

    // Hàm gọi nhạc nền BGM (loop)
    public void PlayBGM(AudioClip bgmClip)
    {
        if (bgmClip == null) return;

        // Tránh tình trạng bài nhạc đang chạy bị phát lại từ đầu
        if (musicSource.clip == bgmClip && musicSource.isPlaying) return;

        musicSource.loop = true;
        musicSource.clip = bgmClip;
        musicSource.Play();
    }

    // Hàm gọi tiếng động SFX
    public void PlaySFX(AudioClip sfxClip)
    {
        if (sfxClip == null) return;

        // Dùng PlayOneShot để nhiều tiếng có thể đè lên nhau mà không bị ngắt
        sfxSource.PlayOneShot(sfxClip);
    }

    // Hàm chuyển đổi giá trị Slider (0.0001 -> 1) sang Decibel (-80dB -> 0dB)
    public void SetVolume(string parameterName, float sliderValue)
    {
        if (audioMixer == null) return;

        // Tránh lỗi Log10(0) bằng cách giới hạn giá trị tối thiểu
        float clampedValue = Mathf.Clamp(sliderValue, 0.0001f, 1f);
        float dbValue = Mathf.Log10(clampedValue) * 20f;

        // Param SFX trong mixer đang bị đặt tên "SfxVolume " (có dấu cách cuối) → thử cả hai tên.
        if (!audioMixer.SetFloat(parameterName, dbValue) && parameterName == "SfxVolume")
            audioMixer.SetFloat("SfxVolume ", dbValue);
    }
}
