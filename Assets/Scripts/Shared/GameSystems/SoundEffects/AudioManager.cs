using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

public enum UISfxType
{
    Click,
    Hover,
    Confirm,
    Cancel,
    WaitTurn,
    Error,
    TabOpen,
    Equip,
    RewardClaim,
    MatchFound,
    ChatPing,
    CardFlip,
    CardSlide,
    Unequip,
    PageTurn
}

public enum CombatSfxType
{
    UnitKO,
    PassiveProc,
    OvertimeTick
}

public class AudioManager : MonoBehaviour
{
    // Tạo Singleton để có thể gọi từ bất kì script nào
    public static AudioManager Instance { get; private set; }

    [Header("Audio Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;

    [Header("Audio Mixer")]
    [SerializeField] private AudioMixer audioMixer;

    [Header("BGM Transitions")]
    [SerializeField] private float defaultBgmFadeDuration = 0.65f;

    [Header("Scene BGM Library")]
    [SerializeField] private AudioClip loginBgm;
    [SerializeField] private AudioClip mainMenuBgm;
    [SerializeField] private AudioClip storyAmbientBgm;
    [SerializeField] private AudioClip preBattlePrepBgm;
    [SerializeField] private AudioClip gachaBgm;
    [SerializeField] private AudioClip storyBattleBgm;
    [SerializeField] private AudioClip intenseBattleBgm;

    [Header("UI SFX Library")]
    [SerializeField] private AudioClip uiClickSfx;
    [SerializeField] private AudioClip uiHoverSfx;
    [SerializeField] private AudioClip uiConfirmSfx;
    [SerializeField] private AudioClip uiCancelSfx;
    [SerializeField] private AudioClip uiWaitTurnSfx;
    [SerializeField] private AudioClip uiErrorSfx;
    [SerializeField] private AudioClip uiTabOpenSfx;
    [SerializeField] private AudioClip uiEquipSfx;
    [SerializeField] private AudioClip uiTabSwitchFallback; // optional override if needed
    [SerializeField] private AudioClip uiRewardClaimSfx;
    [SerializeField] private AudioClip uiMatchFoundSfx;
    [SerializeField] private AudioClip uiChatPingSfx;
    [SerializeField] private AudioClip uiCardFlipSfx;
    [SerializeField] private AudioClip uiCardSlideSfx;
    [SerializeField] private AudioClip uiUnequipSfx;
    [SerializeField] private AudioClip uiPageTurnSfx;

    [Header("Combat SFX Library")]
    [SerializeField] private AudioClip combatUnitKoSfx;
    [SerializeField] private AudioClip combatPassiveProcSfx;
    [SerializeField] private AudioClip combatOvertimeTickSfx;

    private AudioMixerGroup musicGroup;
    private AudioMixerGroup sfxGroup;

    // Dual-deck BGM crossfade state
    private AudioSource musicSourceB;
    private AudioSource activeMusicDeck;
    private AudioSource inactiveMusicDeck;
    private AudioClip currentTargetBgm;
    private Coroutine bgmFadeRoutine;
    private float activeDeckBaseVolume = 1f;
    private float inactiveDeckBaseVolume = 0f;

    // BGM ducking state (for Gacha chest reveal / Victory & Defeat fanfare)
    private float duckMultiplier = 1f;
    private float duckTarget = 1f;
    private float duckFadeSpeed = 5f;
    private Coroutine duckHoldRoutine;

    // Dedicated SFX sources:
    // - hoverSfxSource: monophonic Hover channel (stops previous hover before changing pitch -> zero overlap/buzz)
    // - pitchedSfxSource: one-shot channel for pitch-varied SFX (never bends pitch mid-voice)
    private AudioSource hoverSfxSource;
    private AudioSource pitchedSfxSource;

    // Anti-spam timestamps
    private float lastHoverTime = -10f;
    private float lastClickTime = -10f;
    private float lastEquipTime = -10f;
    private float lastPassiveProcTime = -10f;
    private float lastUnitKoTime = -10f;
    private float lastOvertimeTickTime = -10f;
    private int lastSemanticUiSfxFrame = -1;

    private void Awake()
    {
        // Kiểm tra xem đã có AudioManager nào tồn tại chưa
        if (Instance == null)
        {
            Instance = this;
            // Giữ cho GameObject này không bị xóa khi đổi Scene
            DontDestroyOnLoad(gameObject);
            ResolveGroups();
            SetupSecondarySources();
            SceneManager.sceneLoaded += OnSceneLoaded;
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

        // Route initial active scene if started outside Bootstrap or already in a target scene
        if (!Application.isBatchMode)
            RouteBgmForScene(SceneManager.GetActiveScene().name);
    }

    private void Update()
    {
        if (Instance != this) return;

        if (!Mathf.Approximately(duckMultiplier, duckTarget))
        {
            duckMultiplier = Mathf.MoveTowards(duckMultiplier, duckTarget, duckFadeSpeed * Time.unscaledDeltaTime);
            ApplyDeckVolumes();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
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

    void SetupSecondarySources()
    {
        if (musicSource != null)
        {
            musicSource.loop = true;
            musicSource.spatialBlend = 0f;
            musicSource.priority = 0; // Highest priority so SFX voices can never evict BGM
            if (musicGroup != null) musicSource.outputAudioMixerGroup = musicGroup;
        }

        if (sfxSource != null)
            sfxSource.priority = 128;

        musicSourceB = gameObject.AddComponent<AudioSource>();
        musicSourceB.playOnAwake = false;
        musicSourceB.loop = true;
        musicSourceB.spatialBlend = 0f;
        musicSourceB.priority = 0; // Highest priority so SFX voices can never evict BGM
        musicSourceB.volume = 0f;
        if (musicGroup != null) musicSourceB.outputAudioMixerGroup = musicGroup;

        activeMusicDeck = musicSource;
        inactiveMusicDeck = musicSourceB;
        activeDeckBaseVolume = (activeMusicDeck != null && activeMusicDeck.isPlaying) ? 1f : 0f;
        inactiveDeckBaseVolume = 0f;
        if (activeMusicDeck != null && activeMusicDeck.isPlaying)
            currentTargetBgm = activeMusicDeck.clip;

        hoverSfxSource = gameObject.AddComponent<AudioSource>();
        hoverSfxSource.playOnAwake = false;
        hoverSfxSource.loop = false;
        hoverSfxSource.spatialBlend = 0f;
        hoverSfxSource.priority = 160;
        if (sfxGroup != null) hoverSfxSource.outputAudioMixerGroup = sfxGroup;

        pitchedSfxSource = gameObject.AddComponent<AudioSource>();
        pitchedSfxSource.playOnAwake = false;
        pitchedSfxSource.loop = false;
        pitchedSfxSource.spatialBlend = 0f;
        pitchedSfxSource.priority = 140;
        if (sfxGroup != null) pitchedSfxSource.outputAudioMixerGroup = sfxGroup;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return;

        // Never override BGM when an additive overlay (e.g. the unit config inside Formation Prep) opens.
        if (mode == LoadSceneMode.Additive) return;

        // Always restore BGM ducking when transitioning cleanly into a new scene.
        SetBgmDuck(false, 1f, 0.25f);
        RouteBgmForScene(scene.name);
    }

    public void RouteBgmForScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return;

        // Ignore bootstrap, dev tools, and headless server scenes.
        if (sceneName == "0_Bootstrap" || sceneName == "2_DevConnect" ||
            sceneName.IndexOf("Server", StringComparison.OrdinalIgnoreCase) >= 0)
            return;

        // Match Result plays its own Victory/Defeat/Draw fanfare — fade out battle BGM cleanly.
        if (sceneName == "6_MatchResult")
        {
            StopBGM(0.3f);
            return;
        }

        AudioClip target = ResolveSceneBgm(sceneName);
        if (target != null)
            CrossfadeBGM(target, defaultBgmFadeDuration);
    }

    private AudioClip ResolveSceneBgm(string sceneName)
    {
        switch (sceneName)
        {
            case "1_Login":
                return loginBgm;

            case "3_MainMenu":
            case "7_UnitList":
            case "8_UnitConfigNew":
            case "10_StoryProgress":
            case "11_Ranking":
            case "12_Inventory":
            case "13_Quest":
            case "14_Chat":
            case "15_Event":
                return mainMenuBgm;

            case "C0_S0":
            case "C0_S13":
            case "C0_S14":
            case "C0_S15":
                return storyAmbientBgm;

            case "4_Lobby":
            case "4_SingleStoryLobby":
                return preBattlePrepBgm;

            case "9_Gacha":
                return gachaBgm;

            case "C0_S1":
            case "C0_S2":
            case "C0_S3":
            case "C0_S4":
            case "C0_S5":
            case "C0_S6":
            case "C0_S7":
            case "C0_S8":
            case "C0_S9":
            case "C0_S10":
            case "C0_S11":
            case "C0_S12":
            case "C1_S1":
            case "C1_S2":
            case "C1_S3":
            case "C1_S4":
            case "C1_S5":
            case "C2_S1":
            case "C2_S2":
                return storyBattleBgm;

            case "5_ClientMatch":
            case "C3_S1":
            case "C3_S2":
            case "C4_S1":
                return intenseBattleBgm != null ? intenseBattleBgm : storyBattleBgm;

            default:
                return null;
        }
    }

    /// <summary>
    /// Called by FormationPrepManager while players arrange units before the match starts.
    /// </summary>
    public void PlayPreBattleBGM(float fadeDuration = 0.5f)
    {
        if (preBattlePrepBgm != null)
            CrossfadeBGM(preBattlePrepBgm, fadeDuration);
    }

    /// <summary>
    /// Called by ClientController once the match snapshot is ready and combat begins.
    /// Picks intenseBattleBgm for PvP / Ch.3-4 and storyBattleBgm for Story Ch.0-2.
    /// </summary>
    public void PlayBattleBGMForCurrentScene(AudioClip fallbackClip = null)
    {
        string sceneName = SceneManager.GetActiveScene().name;
        AudioClip mapped = ResolveSceneBgm(sceneName);
        AudioClip chosen = mapped != null ? mapped : (fallbackClip != null ? fallbackClip : storyBattleBgm);
        if (chosen != null)
            CrossfadeBGM(chosen, defaultBgmFadeDuration);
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

    // Hàm gọi nhạc nền BGM (loop) — tự động crossfade mượt, không phát lại từ đầu nếu trùng bài
    public void PlayBGM(AudioClip bgmClip)
    {
        if (bgmClip == null) return;
        CrossfadeBGM(bgmClip, defaultBgmFadeDuration);
    }

    public void CrossfadeBGM(AudioClip newClip, float fadeDuration = 0.65f)
    {
        if (newClip == null || activeMusicDeck == null) return;

        // Tránh tình trạng bài nhạc đang chạy (hoặc đang crossfade tới) bị phát lại từ đầu
        if (currentTargetBgm == newClip && activeMusicDeck.isPlaying) return;

        currentTargetBgm = newClip;

        if (bgmFadeRoutine != null)
            StopCoroutine(bgmFadeRoutine);

        if (fadeDuration <= 0.01f || !activeMusicDeck.isPlaying)
        {
            if (inactiveMusicDeck != null)
            {
                inactiveMusicDeck.Stop();
                inactiveMusicDeck.clip = null;
            }
            inactiveDeckBaseVolume = 0f;
            activeMusicDeck.loop = true;
            activeMusicDeck.clip = newClip;
            activeDeckBaseVolume = 1f;
            ApplyDeckVolumes();
            activeMusicDeck.Play();
            return;
        }

        bgmFadeRoutine = StartCoroutine(CrossfadeRoutine(newClip, fadeDuration));
    }

    public void StopBGM(float fadeDuration = 0.35f)
    {
        currentTargetBgm = null;

        if (bgmFadeRoutine != null)
        {
            StopCoroutine(bgmFadeRoutine);
            bgmFadeRoutine = null;
        }

        if (activeMusicDeck == null) return;

        if (fadeDuration <= 0.01f || (!activeMusicDeck.isPlaying && (inactiveMusicDeck == null || !inactiveMusicDeck.isPlaying)))
        {
            activeMusicDeck.Stop();
            if (inactiveMusicDeck != null) inactiveMusicDeck.Stop();
            activeDeckBaseVolume = 0f;
            inactiveDeckBaseVolume = 0f;
            ApplyDeckVolumes();
            return;
        }

        bgmFadeRoutine = StartCoroutine(FadeOutStopRoutine(fadeDuration));
    }

    private IEnumerator CrossfadeRoutine(AudioClip newClip, float duration)
    {
        // Swap decks so the old active deck fades out while the new deck fades in smoothly
        AudioSource outgoing = activeMusicDeck;
        AudioSource incoming = inactiveMusicDeck;

        float outgoingStart = activeDeckBaseVolume;
        activeMusicDeck = incoming;
        inactiveMusicDeck = outgoing;

        activeMusicDeck.Stop();
        activeMusicDeck.loop = true;
        activeMusicDeck.clip = newClip;
        activeDeckBaseVolume = 0f;
        inactiveDeckBaseVolume = outgoingStart;
        ApplyDeckVolumes();
        activeMusicDeck.Play();

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            activeDeckBaseVolume = t;
            inactiveDeckBaseVolume = Mathf.Lerp(outgoingStart, 0f, t);
            ApplyDeckVolumes();
            yield return null;
        }

        activeDeckBaseVolume = 1f;
        inactiveDeckBaseVolume = 0f;
        ApplyDeckVolumes();

        if (inactiveMusicDeck != null)
        {
            inactiveMusicDeck.Stop();
            inactiveMusicDeck.clip = null;
        }
        bgmFadeRoutine = null;
    }

    private IEnumerator FadeOutStopRoutine(float duration)
    {
        float startActive = activeDeckBaseVolume;
        float startInactive = inactiveDeckBaseVolume;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            activeDeckBaseVolume = Mathf.Lerp(startActive, 0f, t);
            inactiveDeckBaseVolume = Mathf.Lerp(startInactive, 0f, t);
            ApplyDeckVolumes();
            yield return null;
        }

        activeDeckBaseVolume = 0f;
        inactiveDeckBaseVolume = 0f;
        ApplyDeckVolumes();

        if (activeMusicDeck != null) activeMusicDeck.Stop();
        if (inactiveMusicDeck != null) inactiveMusicDeck.Stop();
        bgmFadeRoutine = null;
    }

    private void ApplyDeckVolumes()
    {
        if (activeMusicDeck != null)
            activeMusicDeck.volume = activeDeckBaseVolume * duckMultiplier;
        if (inactiveMusicDeck != null)
            inactiveMusicDeck.volume = inactiveDeckBaseVolume * duckMultiplier;
    }

    /// <summary>
    /// Temporarily lowers BGM volume (e.g. during Gacha chest opening or Story Victory fanfare).
    /// </summary>
    public void SetBgmDuck(bool ducked, float volumeScale = 0.25f, float fadeTime = 0.2f)
    {
        if (duckHoldRoutine != null)
        {
            StopCoroutine(duckHoldRoutine);
            duckHoldRoutine = null;
        }
        duckTarget = ducked ? Mathf.Clamp(volumeScale, 0.05f, 1f) : 1f;
        duckFadeSpeed = fadeTime > 0.01f ? Mathf.Abs(duckTarget - duckMultiplier) / fadeTime : 100f;
        if (duckFadeSpeed < 0.5f) duckFadeSpeed = 5f;
    }

    public void DuckBGM(float volumeScale = 0.25f, float holdSeconds = 2.0f, float fadeTime = 0.2f)
    {
        SetBgmDuck(true, volumeScale, fadeTime);
        duckHoldRoutine = StartCoroutine(DuckHoldRoutine(holdSeconds, fadeTime));
    }

    private IEnumerator DuckHoldRoutine(float holdSeconds, float fadeTime)
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0.05f, holdSeconds));
        duckHoldRoutine = null;
        SetBgmDuck(false, 1f, fadeTime);
    }

    // Hàm gọi tiếng động SFX
    public void PlaySFX(AudioClip sfxClip)
    {
        if (sfxClip == null || sfxSource == null) return;

        // Dùng PlayOneShot để nhiều tiếng có thể đè lên nhau mà không bị ngắt
        sfxSource.PlayOneShot(sfxClip);
    }

    public void PlaySFX(AudioClip sfxClip, float volumeScale, float pitch = 1f)
    {
        if (sfxClip == null) return;

        // Never mutate AudioSource.pitch while another PlayOneShot voice is still active on it,
        // otherwise Unity bends every active voice mid-playback and creates digital buzz/jitter.
        if (Mathf.Approximately(pitch, 1f) || pitchedSfxSource == null || pitchedSfxSource.isPlaying)
        {
            if (sfxSource != null)
                sfxSource.PlayOneShot(sfxClip, Mathf.Clamp01(volumeScale));
            return;
        }

        pitchedSfxSource.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
        pitchedSfxSource.PlayOneShot(sfxClip, Mathf.Clamp01(volumeScale));
    }

    public void PlayUI(UISfxType type, float volumeScale = 1f)
    {
        if (Application.isBatchMode) return;

        float now = Time.unscaledTime;
        AudioClip clip = null;
        float pitch = 1f;
        float defaultScale = 1f;

        switch (type)
        {
            case UISfxType.Click:
                if (now - lastClickTime < 0.06f) return;
                lastClickTime = now;
                clip = uiClickSfx;
                defaultScale = 0.72f;
                break;

            case UISfxType.Hover:
                if (now - lastHoverTime < 0.085f) return;
                if (uiHoverSfx == null) return;
                lastHoverTime = now;
                float hoverVol = Mathf.Clamp01(volumeScale * 0.28f);
                float hoverPitch = UnityEngine.Random.Range(0.97f, 1.03f);
                if (hoverSfxSource != null)
                {
                    // Monophonic hover playback: stop any residual voice BEFORE updating pitch -> zero buzz/stacking.
                    hoverSfxSource.Stop();
                    hoverSfxSource.clip = uiHoverSfx;
                    hoverSfxSource.pitch = hoverPitch;
                    hoverSfxSource.volume = hoverVol;
                    hoverSfxSource.Play();
                }
                else if (sfxSource != null)
                {
                    sfxSource.PlayOneShot(uiHoverSfx, hoverVol);
                }
                return;

            case UISfxType.Confirm:
                clip = uiConfirmSfx;
                break;

            case UISfxType.Cancel:
                clip = uiCancelSfx;
                break;

            case UISfxType.WaitTurn:
                clip = uiWaitTurnSfx;
                break;

            case UISfxType.Error:
                clip = uiErrorSfx;
                break;

            case UISfxType.TabOpen:
                clip = uiTabOpenSfx != null ? uiTabOpenSfx : uiTabSwitchFallback;
                defaultScale = 0.80f;
                break;

            case UISfxType.Equip:
                if (now - lastEquipTime < 0.08f) return;
                lastEquipTime = now;
                clip = uiEquipSfx;
                defaultScale = 0.85f;
                break;

            case UISfxType.RewardClaim:
                clip = uiRewardClaimSfx;
                break;

            case UISfxType.MatchFound:
                clip = uiMatchFoundSfx;
                break;

            case UISfxType.ChatPing:
                clip = uiChatPingSfx;
                defaultScale = 0.8f;
                break;

            case UISfxType.CardFlip:
                clip = uiCardFlipSfx;
                break;

            case UISfxType.CardSlide:
                clip = uiCardSlideSfx;
                break;

            case UISfxType.Unequip:
                clip = uiUnequipSfx;
                break;

            case UISfxType.PageTurn:
                clip = uiPageTurnSfx;
                break;
        }

        if (clip != null)
        {
            if (type != UISfxType.Click && type != UISfxType.Hover)
                lastSemanticUiSfxFrame = Time.frameCount;
            PlaySFX(clip, Mathf.Clamp01(volumeScale * defaultScale), pitch);
        }
    }

    /// <summary>
    /// True if a semantic UI SFX (Confirm/Cancel/WaitTurn/TabOpen/Equip/RewardClaim/Error/ChatPing)
    /// has already played during the current frame.
    /// </summary>
    public bool HasSemanticUiSfxPlayedThisFrame => lastSemanticUiSfxFrame == Time.frameCount;

    /// <summary>
    /// Fallback generic click used by auto-bound buttons: skips cleanly if a semantic UI SFX
    /// (Confirm / Cancel / WaitTurn / TabOpen / Equip / RewardClaim / Error / ChatPing) already fired this frame.
    /// </summary>
    public void PlayFallbackUIClick()
    {
        if (HasSemanticUiSfxPlayedThisFrame) return;
        PlayUI(UISfxType.Click);
    }

    public void PlayCombat(CombatSfxType type, float volumeScale = 1f)
    {
        if (Application.isBatchMode) return;

        float now = Time.unscaledTime;
        AudioClip clip = null;

        switch (type)
        {
            case CombatSfxType.UnitKO:
                if (now - lastUnitKoTime < 0.15f) return;
                lastUnitKoTime = now;
                clip = combatUnitKoSfx;
                break;

            case CombatSfxType.PassiveProc:
                if (now - lastPassiveProcTime < 0.25f) return;
                lastPassiveProcTime = now;
                clip = combatPassiveProcSfx;
                break;

            case CombatSfxType.OvertimeTick:
                if (now - lastOvertimeTickTime < 0.8f) return;
                lastOvertimeTickTime = now;
                clip = combatOvertimeTickSfx;
                break;
        }

        if (clip != null)
            PlaySFX(clip, Mathf.Clamp01(volumeScale), 1f);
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
