using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Chapter 0 Scene 0 ("0.0 - Signing the First Pact").
/// Phase 1: Mandatory Name Input ("YOUR NAME?" + "CONFIRM") for newly logged-in Google users.
/// Phase 2: Immediately transitions into the 4-slide Visual Novel intro (the player & the Heavenly Eye)
///          before advancing to C0_S1.
/// </summary>
public class C0_S0 : MonoBehaviour
{
    [Header("Config")]
    [SerializeField] private BackendConfig config;
    [SerializeField] private SceneConfig sceneConfig;

    [Header("Phase 1 — Mandatory Name Input UI (Auto-resolved if left null)")]
    [SerializeField] private TMP_InputField nameInputField;
    [SerializeField] private Button confirmButton;
    [SerializeField] private TMP_Text feedbackText;

    [Header("Phase 2 — Optional Slide Sprites (Fallback: Resources/StorySlides/<slideId>)")]
    [SerializeField] private Sprite bg_c0_ambush;
    [SerializeField] private Sprite bg_c0_heavenly_eye;
    [SerializeField] private Sprite bg_c0_pactkeeper_awaken;
    [SerializeField] private Sprite bg_c0_reinhardt_briefing;

    private struct IntroSlide
    {
        public string SlideId;
        public string SheetResourcePath;
        public float FrameRate;
        public string Speaker;
        public string Text;
        public Color FallbackTint;
        public Sprite OverrideSprite;
    }

    private IntroSlide[] _slides;
    private int _currentSlideIndex = 0;
    private bool _waitingForClick = false;
    private bool _isTypingSlide = false;
    private Coroutine _slideTypeRoutine;
    private Coroutine _slideAnimRoutine;
    private Coroutine _slideFadeRoutine;
    private bool _isSubmitting = false;
    private bool _slidesStarted = false;
    private bool _isFinishing = false;

    private UnityEngine.UI.Image _backdropImage;
    private UnityEngine.UI.Image _backdropPreviousImage;
    private GameObject _stageGo;
    private TMP_Text _placeholderBadgeText;
    private TMP_Text _speakerText;
    private TMP_Text _dialogueText;
    private TMP_Text _stepCounterText;

    void OnDestroy()
    {
        if (nameInputField != null)
        {
            nameInputField.onValueChanged.RemoveListener(OnNameInputValueChanged);
            nameInputField.onSubmit.RemoveListener(OnNameInputSubmit);
        }

        if (_stageGo != null)
            Destroy(_stageGo);
    }

    void Start()
    {
        PlotSequencer.HasShownChapter0IntroSlides = false;

        // Preserve existing TutorialReplayUIController integration
        var replayController = FindAnyObjectByType<TutorialReplayUIController>();
        if (replayController == null)
        {
            var go = new GameObject("TutorialReplayUIController");
            replayController = go.AddComponent<TutorialReplayUIController>();
        }
        replayController.ConfigureDependencies(config, null);
        replayController.InitializeUI();

        // Phase 1: Resolve mandatory Name Input UI
        if (nameInputField == null)
            nameInputField = FindAnyObjectByType<TMP_InputField>();

        if (confirmButton == null && nameInputField != null && nameInputField.transform.parent != null)
            confirmButton = nameInputField.transform.parent.GetComponentInChildren<Button>();

        if (nameInputField != null)
        {
            nameInputField.onValueChanged.AddListener(OnNameInputValueChanged);
            nameInputField.onSubmit.AddListener(OnNameInputSubmit);
            UpdateConfirmButtonState(nameInputField.text);
            nameInputField.ActivateInputField();
        }

        _slides = new IntroSlide[]
        {
            new IntroSlide
            {
                SlideId = "bg_c0_ambush",
                SheetResourcePath = "StorySlides/sheet_c0_ambush",
                FrameRate = 8f,
                Speaker = "THE AMBUSH",
                Text = "An endless war between two factions has bled the realm dry. Caught in a merciless ambush, over half of your squad lies fallen - yet you refuse to retreat.",
                FallbackTint = new Color(0.14f, 0.07f, 0.08f, 1f),
                OverrideSprite = bg_c0_ambush
            },
            new IntroSlide
            {
                SlideId = "bg_c0_heavenly_eye",
                SheetResourcePath = "StorySlides/sheet_c0_heavenly_eye",
                FrameRate = 10f,
                Speaker = "THE HEAVENLY EYE",
                Text = "At the brink of death, the sky splits open. The Heavenly Eye gazes down, offering a forbidden contract: power to halt time at the edge of fate, in exchange for an oath to end this war.",
                FallbackTint = new Color(0.08f, 0.11f, 0.20f, 1f),
                OverrideSprite = bg_c0_heavenly_eye
            },
            new IntroSlide
            {
                SlideId = "bg_c0_pactkeeper_awaken",
                SheetResourcePath = "StorySlides/sheet_c0_pactkeeper_awaken",
                FrameRate = 8f,
                Speaker = "THE PACTKEEPER",
                Text = "\"I accept the Pact. If my blade cannot save them, my command will.\" Your consciousness rises above the battlefield, seeing every movement frozen in time.",
                FallbackTint = new Color(0.12f, 0.09f, 0.18f, 1f),
                OverrideSprite = bg_c0_pactkeeper_awaken
            },
            new IntroSlide
            {
                SlideId = "bg_c0_reinhardt_briefing",
                SheetResourcePath = "StorySlides/sheet_c0_reinhardt_briefing",
                FrameRate = 9f,
                Speaker = "COMMANDER REINHARDT",
                Text = "\"Commander! You are still standing. Before the enemy vanguard arrives, head to the training yard so we can test your command on the dummies first.\"",
                FallbackTint = new Color(0.10f, 0.14f, 0.12f, 1f),
                OverrideSprite = bg_c0_reinhardt_briefing
            }
        };
    }

    private void OnNameInputValueChanged(string currentValue)
    {
        if (feedbackText != null)
            feedbackText.gameObject.SetActive(false);

        UpdateConfirmButtonState(currentValue);
    }

    private void OnNameInputSubmit(string _)
    {
        if (_isSubmitting || _slidesStarted)
            return;

        CompleteAndContinue();
    }

    private void UpdateConfirmButtonState(string rawText)
    {
        if (confirmButton != null && !_isSubmitting)
            confirmButton.interactable = !string.IsNullOrWhiteSpace(rawText);
    }

    /// <summary>
    /// Bound to the CONFIRM button in C0_S0.unity.
    /// Phase 1: Validates and saves the mandatory player name, then starts Phase 2 (4-slide intro).
    /// Phase 2: If called again during slides, skips to C0_S1.
    /// </summary>
    public void CompleteAndContinue()
    {
        if (_slidesStarted)
        {
            FinishSceneAndAdvance();
            return;
        }

        if (_isSubmitting) return;

        if (nameInputField == null)
            nameInputField = FindAnyObjectByType<TMP_InputField>();

        string enteredName = nameInputField != null ? nameInputField.text.Trim() : string.Empty;
        if (string.IsNullOrEmpty(enteredName))
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Error);
            ShowFeedback("Please enter your name before continuing.");
            if (nameInputField != null && nameInputField.placeholder is TMP_Text placeholderTmp)
            {
                placeholderTmp.text = "Name is required!";
                placeholderTmp.color = new Color(1f, 0.45f, 0.45f, 0.9f);
            }
            return;
        }

        StartCoroutine(SubmitNameAndPlaySlidesRoutine(enteredName));
    }

    private IEnumerator SubmitNameAndPlaySlidesRoutine(string enteredName)
    {
        _isSubmitting = true;
        if (confirmButton != null)
            confirmButton.interactable = false;

        // Persist the chosen username to the backend if changed
        if (config != null && !string.IsNullOrEmpty(PlayerSession.Token) && enteredName != PlayerSession.Username)
        {
            string payload = JsonUtility.ToJson(new ChangeUsernamePayload { newUsername = enteredName });
            byte[] bodyRaw = Encoding.UTF8.GetBytes(payload);

            using var req = new UnityWebRequest($"{config.backendUrl}/api/auth/username", "PATCH");
            req.uploadHandler = new UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new DownloadHandlerBuffer();
            config.SetHeaders(req, PlayerSession.Token);
            req.SetRequestHeader("Content-Type", "application/json");

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                string serverMsg = req.downloadHandler != null && !string.IsNullOrWhiteSpace(req.downloadHandler.text)
                    ? req.downloadHandler.text.Trim('"')
                    : "Could not save name. Please try another name.";
                Debug.LogWarning($"[C0_S0] Failed to update username: {serverMsg}");
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlayUI(UISfxType.Error);
                ShowFeedback(serverMsg);
                _isSubmitting = false;
                UpdateConfirmButtonState(enteredName);
                yield break;
            }
        }

        PlayerSession.Username = enteredName;
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.Confirm);

        // Transition immediately from Phase 1 (Name Input) to Phase 2 (4-Slide Visual Novel Intro)
        _slidesStarted = true;
        BuildVisualNovelStage();
        yield return StartCoroutine(PlayIntroSlidesRoutine());
    }

    private IEnumerator PlayIntroSlidesRoutine()
    {
        for (_currentSlideIndex = 0; _currentSlideIndex < _slides.Length; _currentSlideIndex++)
        {
            RenderSlide(_slides[_currentSlideIndex], _currentSlideIndex, _slides.Length);
            _waitingForClick = true;

            while (_waitingForClick && !_isFinishing)
                yield return null;

            if (_isFinishing)
                yield break;
        }

        FinishSceneAndAdvance();
    }

    private void RenderSlide(IntroSlide slide, int index, int total)
    {
        if (_slideAnimRoutine != null)
        {
            StopCoroutine(_slideAnimRoutine);
            _slideAnimRoutine = null;
        }
        if (_slideFadeRoutine != null)
        {
            StopCoroutine(_slideFadeRoutine);
            _slideFadeRoutine = null;
        }

        // Load multi-frame animated sprite sheet first (Resources/StorySlides/sheet_c0_*),
        // falling back cleanly to the serialized OverrideSprite or static Resources sprite.
        Sprite[] frames = LoadSortedSpriteSheetFrames(slide.SheetResourcePath);
        Sprite firstFrame = (frames != null && frames.Length > 0)
            ? frames[0]
            : slide.OverrideSprite;

        if (firstFrame == null && !string.IsNullOrEmpty(slide.SlideId))
            firstFrame = Resources.Load<Sprite>($"StorySlides/{slide.SlideId}");

        if (_backdropImage != null)
        {
            // Snapshot outgoing frame onto _backdropPreviousImage for a smooth cinematic crossfade
            bool canCrossfade = _backdropPreviousImage != null && _backdropImage.sprite != null && index > 0;
            if (canCrossfade)
            {
                _backdropPreviousImage.sprite = _backdropImage.sprite;
                _backdropPreviousImage.color = Color.white;
                _backdropPreviousImage.rectTransform.localScale = _backdropImage.rectTransform.localScale;
                _backdropPreviousImage.gameObject.SetActive(true);
            }
            else if (_backdropPreviousImage != null)
            {
                _backdropPreviousImage.gameObject.SetActive(false);
            }

            _backdropImage.sprite = firstFrame;
            _backdropImage.rectTransform.localScale = Vector3.one;

            Color targetCol = firstFrame != null ? Color.white : slide.FallbackTint;
            if (canCrossfade)
            {
                _backdropImage.color = new Color(targetCol.r, targetCol.g, targetCol.b, 0f);
                _slideFadeRoutine = StartCoroutine(CrossfadeSlideRoutine(targetCol, 0.35f));
            }
            else
            {
                _backdropImage.color = targetCol;
            }

            if (frames != null && frames.Length > 1)
            {
                float fps = slide.FrameRate > 0f ? slide.FrameRate : 8f;
                _slideAnimRoutine = StartCoroutine(PlaySpriteSheetLoopRoutine(frames, fps));
            }
            else if (firstFrame != null)
            {
                _slideAnimRoutine = StartCoroutine(PlaySubtleZoomRoutine());
            }
        }

        if (_placeholderBadgeText != null)
        {
            _placeholderBadgeText.gameObject.SetActive(firstFrame == null);
            if (firstFrame == null)
                _placeholderBadgeText.text = $"[ Story Illustration: {slide.SlideId} ]";
        }

        if (_speakerText != null)
            _speakerText.text = slide.Speaker;

        if (_dialogueText != null)
        {
            _dialogueText.text = slide.Text;
            if (_slideTypeRoutine != null)
                StopCoroutine(_slideTypeRoutine);
            _slideTypeRoutine = StartCoroutine(PlaySlideTypewriterRoutine(slide.Text, index, total));
        }
        else if (_stepCounterText != null)
        {
            _stepCounterText.text = $"Click to continue ({index + 1}/{total}) >>";
        }
    }

    private static Sprite[] LoadSortedSpriteSheetFrames(string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath))
            return null;

        Sprite[] raw = Resources.LoadAll<Sprite>(resourcePath);
        if (raw == null || raw.Length == 0)
            return null;

        System.Array.Sort(raw, (a, b) => ExtractTrailingFrameIndex(a != null ? a.name : string.Empty)
            .CompareTo(ExtractTrailingFrameIndex(b != null ? b.name : string.Empty)));
        return raw;
    }

    private static int ExtractTrailingFrameIndex(string spriteName)
    {
        if (string.IsNullOrEmpty(spriteName)) return 0;
        int sep = spriteName.LastIndexOf('_');
        if (sep >= 0 && sep + 1 < spriteName.Length && int.TryParse(spriteName.Substring(sep + 1), out int idx))
            return idx;
        return 0;
    }

    private IEnumerator CrossfadeSlideRoutine(Color targetCol, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float t = Mathf.Clamp01(elapsed / duration);
            float smooth = t * t * (3f - 2f * t);
            if (_backdropImage != null)
                _backdropImage.color = new Color(targetCol.r, targetCol.g, targetCol.b, smooth);
            if (_backdropPreviousImage != null)
                _backdropPreviousImage.color = new Color(1f, 1f, 1f, 1f - smooth);
            yield return null;
        }

        if (_backdropImage != null)
            _backdropImage.color = targetCol;
        if (_backdropPreviousImage != null)
            _backdropPreviousImage.gameObject.SetActive(false);
        _slideFadeRoutine = null;
    }

    private IEnumerator PlaySpriteSheetLoopRoutine(Sprite[] frames, float fps)
    {
        float frameInterval = 1f / Mathf.Max(1f, fps);
        float timer = 0f;
        int frameIdx = 0;

        // Keep exact 1.0 integer scale so 320x180 Point-filtered pixel art never shimmers ("mixels")!
        if (_backdropImage != null)
            _backdropImage.rectTransform.localScale = Vector3.one;

        while (true)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            timer += dt;

            if (timer >= frameInterval)
            {
                timer -= frameInterval;
                frameIdx = (frameIdx + 1) % frames.Length;
                if (_backdropImage != null && frames[frameIdx] != null)
                    _backdropImage.sprite = frames[frameIdx];
            }

            yield return null;
        }
    }

    private IEnumerator PlaySubtleZoomRoutine()
    {
        if (_backdropImage != null)
            _backdropImage.rectTransform.localScale = Vector3.one;
        yield break;
    }

    private IEnumerator PlaySlideTypewriterRoutine(string fullText, int index, int total)
    {
        _isTypingSlide = true;
        _dialogueText.ForceMeshUpdate(true, true);
        int totalChars = _dialogueText.textInfo != null ? _dialogueText.textInfo.characterCount : fullText.Length;
        if (totalChars <= 0)
        {
            CompleteSlideTypewriter(index, total);
            yield break;
        }

        _dialogueText.maxVisibleCharacters = 0;
        if (_stepCounterText != null)
            _stepCounterText.text = $"Click to finish text ({index + 1}/{total}) >>";

        float acc = 0f;
        int revealed = 0;
        const float cps = 54f;
        while (revealed < totalChars)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            acc += dt * cps;
            int step = Mathf.FloorToInt(acc);
            if (step > 0)
            {
                acc -= step;
                revealed = Mathf.Min(totalChars, revealed + step);
                _dialogueText.maxVisibleCharacters = revealed;
            }
            yield return null;
        }

        CompleteSlideTypewriter(index, total);
    }

    private void CompleteSlideTypewriter(int index, int total)
    {
        if (_slideTypeRoutine != null)
        {
            StopCoroutine(_slideTypeRoutine);
            _slideTypeRoutine = null;
        }
        _isTypingSlide = false;
        if (_dialogueText != null)
            _dialogueText.maxVisibleCharacters = int.MaxValue;
        if (_stepCounterText != null)
            _stepCounterText.text = $"Click to continue ({index + 1}/{total}) >>";
    }

    private void OnSlideClickAdvance()
    {
        if (_isTypingSlide)
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.ChatPing, 0.45f);
            CompleteSlideTypewriter(_currentSlideIndex, _slides != null ? _slides.Length : 1);
            return;
        }

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayUI(UISfxType.ChatPing, 0.7f);
        _waitingForClick = false;
    }

    private void FinishSceneAndAdvance()
    {
        if (_isFinishing) return;
        _isFinishing = true;
        _waitingForClick = false;

        // Mark that C0_S0 has already displayed the 4 intro slides so C0_S1 goes straight to gameplay
        PlotSequencer.HasShownChapter0IntroSlides = true;
        SceneTransitionOverlay.Show("Loading...");

        StartCoroutine(StoryClient.CompleteAndAdvance(
            config, this,
            next =>
            {
                if (_stageGo != null)
                    Destroy(_stageGo);
                StoryClient.RouteToStoryScene(next, config, this);
            },
            () =>
            {
                Debug.LogWarning("[C0_S0] Story advance failed.");
                SceneTransitionOverlay.Hide();
                _isFinishing = false;
            },
            chapterId: 0,
            sceneId: 0
        ));
    }

    private Canvas ResolveSceneCanvas()
    {
        if (nameInputField != null)
        {
            var inputCanvas = nameInputField.GetComponentInParent<Canvas>();
            if (inputCanvas != null && inputCanvas.gameObject.scene == gameObject.scene)
                return inputCanvas;
        }

        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            if (root.GetComponent<StoryReplayBarUI>() != null)
                continue;
            var c = root.GetComponentInChildren<Canvas>(true);
            if (c != null)
                return c;
        }

        return FindAnyObjectByType<Canvas>();
    }

    private void BuildVisualNovelStage()
    {
        Canvas canvas = ResolveSceneCanvas();
        if (canvas == null) return;

        TMP_FontAsset sharedFont = nameInputField != null && nameInputField.textComponent != null
            ? nameInputField.textComponent.font
            : null;
        if (sharedFont == null)
        {
            var existingTmp = canvas.GetComponentInChildren<TMP_Text>(true);
            if (existingTmp != null)
                sharedFont = existingTmp.font;
        }

        // Hide the Name Input "Panel" once confirmed
        for (int i = 0; i < canvas.transform.childCount; i++)
        {
            Transform child = canvas.transform.GetChild(i);
            if (child.name == "Panel")
                child.gameObject.SetActive(false);
        }

        // Root full-screen stage (dark letterbox backing + RectMask2D clip for smooth cinematic zoom)
        if (_stageGo != null)
            Destroy(_stageGo);
        var stageGo = new GameObject("C0_S0_VisualNovelStage", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.RectMask2D));
        _stageGo = stageGo;
        stageGo.transform.SetParent(canvas.transform, false);
        var stageRt = stageGo.GetComponent<RectTransform>();
        stageRt.anchorMin = Vector2.zero;
        stageRt.anchorMax = Vector2.one;
        stageRt.offsetMin = Vector2.zero;
        stageRt.offsetMax = Vector2.zero;

        var stageBg = stageGo.GetComponent<UnityEngine.UI.Image>();
        stageBg.color = new Color(0.06f, 0.05f, 0.08f, 1f);

        // Outgoing crossfade layer
        var prevGo = new GameObject("BackdropPrevious", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        prevGo.transform.SetParent(stageGo.transform, false);
        var prevRt = prevGo.GetComponent<RectTransform>();
        prevRt.anchorMin = Vector2.zero;
        prevRt.anchorMax = Vector2.one;
        prevRt.offsetMin = Vector2.zero;
        prevRt.offsetMax = Vector2.zero;
        _backdropPreviousImage = prevGo.GetComponent<UnityEngine.UI.Image>();
        _backdropPreviousImage.preserveAspect = false;
        _backdropPreviousImage.raycastTarget = false;
        prevGo.SetActive(false);

        // Active animated sprite-sheet backdrop layer
        var curGo = new GameObject("BackdropCurrent", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        curGo.transform.SetParent(stageGo.transform, false);
        var curRt = curGo.GetComponent<RectTransform>();
        curRt.anchorMin = Vector2.zero;
        curRt.anchorMax = Vector2.one;
        curRt.offsetMin = Vector2.zero;
        curRt.offsetMax = Vector2.zero;
        _backdropImage = curGo.GetComponent<UnityEngine.UI.Image>();
        _backdropImage.color = new Color(0.1f, 0.08f, 0.14f, 1f);
        _backdropImage.preserveAspect = false;
        _backdropImage.raycastTarget = false;

        // Subtle placeholder badge when artwork asset isn't imported yet
        var badgeGo = new GameObject("ArtPlaceholderBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        badgeGo.transform.SetParent(stageGo.transform, false);
        var badgeRt = badgeGo.GetComponent<RectTransform>();
        badgeRt.anchorMin = new Vector2(0.5f, 0.62f);
        badgeRt.anchorMax = new Vector2(0.5f, 0.62f);
        badgeRt.sizeDelta = new Vector2(900f, 80f);
        _placeholderBadgeText = badgeGo.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) _placeholderBadgeText.font = sharedFont;
        _placeholderBadgeText.fontSize = 26f;
        _placeholderBadgeText.alignment = TextAlignmentOptions.Center;
        _placeholderBadgeText.color = new Color(0.85f, 0.78f, 0.60f, 0.45f);
        _placeholderBadgeText.raycastTarget = false;

        // Bottom Dialogue Panel — bespoke 16-bit dark-fantasy forged-iron & gold sprite frame + floating Speaker Plaque
        Sprite dialogueBoxSprite   = Resources.Load<Sprite>("StorySlides/UI_Story_DialogueBox");
        Sprite speakerPlaqueSprite = Resources.Load<Sprite>("StorySlides/UI_Story_SpeakerPlaque");

        var boxGo = new GameObject("DialogueBox", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        boxGo.transform.SetParent(stageGo.transform, false);
        var boxRt = boxGo.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.06f, 0.035f);
        boxRt.anchorMax = new Vector2(0.94f, 0.295f);
        boxRt.offsetMin = Vector2.zero;
        boxRt.offsetMax = Vector2.zero;

        var boxImg = boxGo.GetComponent<UnityEngine.UI.Image>();
        if (dialogueBoxSprite != null)
        {
            boxImg.sprite = dialogueBoxSprite;
            boxImg.type = UnityEngine.UI.Image.Type.Sliced;
            boxImg.pixelsPerUnitMultiplier = 0.55f;
            boxImg.color = Color.white;
        }
        else
        {
            boxImg.color = new Color(0.08f, 0.06f, 0.05f, 0.92f);
        }

        // Speaker Nameplate Plaque resting cleanly on the top-left rim of the Dialogue Box
        var plaqueGo = new GameObject("SpeakerPlaque", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        plaqueGo.transform.SetParent(boxGo.transform, false);
        var plaqueRt = plaqueGo.GetComponent<RectTransform>();
        plaqueRt.anchorMin = new Vector2(0f, 1f);
        plaqueRt.anchorMax = new Vector2(0f, 1f);
        plaqueRt.pivot = new Vector2(0f, 0.5f);
        plaqueRt.anchoredPosition = new Vector2(52f, 2f);
        plaqueRt.sizeDelta = new Vector2(468f, 64f);
        var plaqueImg = plaqueGo.GetComponent<UnityEngine.UI.Image>();
        if (speakerPlaqueSprite != null)
        {
            plaqueImg.sprite = speakerPlaqueSprite;
            plaqueImg.type = UnityEngine.UI.Image.Type.Sliced;
            plaqueImg.pixelsPerUnitMultiplier = 0.72f;
            plaqueImg.color = Color.white;
        }
        else
        {
            plaqueImg.color = new Color(0.22f, 0.09f, 0.09f, 0.96f);
        }
        plaqueImg.raycastTarget = false;

        // Speaker Header centered cleanly inside the ornate Speaker Plaque
        var speakerGo = new GameObject("SpeakerText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        speakerGo.transform.SetParent(plaqueGo.transform, false);
        var speakerRt = speakerGo.GetComponent<RectTransform>();
        speakerRt.anchorMin = Vector2.zero;
        speakerRt.anchorMax = Vector2.one;
        speakerRt.offsetMin = new Vector2(44f, 6f);
        speakerRt.offsetMax = new Vector2(-44f, -6f);

        _speakerText = speakerGo.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) _speakerText.font = sharedFont;
        _speakerText.fontSize = 24f;
        _speakerText.fontStyle = FontStyles.Bold;
        _speakerText.alignment = TextAlignmentOptions.Center;
        _speakerText.color = new Color32(0xFF, 0xE2, 0x86, 0xFF);
        _speakerText.textWrappingMode = TextWrappingModes.NoWrap;
        _speakerText.raycastTarget = false;
        var spShadow = speakerGo.AddComponent<UnityEngine.UI.Shadow>();
        spShadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        spShadow.effectDistance = new Vector2(1.5f, -1.5f);

        // Body Dialogue Text padded cleanly inside the forged iron & gold frame
        var bodyGo = new GameObject("DialogueText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        bodyGo.transform.SetParent(boxGo.transform, false);
        var bodyRt = bodyGo.GetComponent<RectTransform>();
        bodyRt.anchorMin = Vector2.zero;
        bodyRt.anchorMax = Vector2.one;
        bodyRt.offsetMin = new Vector2(62f, 52f);
        bodyRt.offsetMax = new Vector2(-62f, -48f);

        _dialogueText = bodyGo.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) _dialogueText.font = sharedFont;
        _dialogueText.fontSize = 27f;
        _dialogueText.alignment = TextAlignmentOptions.TopLeft;
        _dialogueText.color = new Color32(0xF6, 0xEC, 0xD8, 0xFF);
        _dialogueText.textWrappingMode = TextWrappingModes.Normal;
        _dialogueText.raycastTarget = false;
        var bodyShadow = bodyGo.AddComponent<UnityEngine.UI.Shadow>();
        bodyShadow.effectColor = new Color(0f, 0f, 0f, 0.72f);
        bodyShadow.effectDistance = new Vector2(1.2f, -1.2f);

        // Step prompt (bottom-right inside the ornate frame)
        var stepGo = new GameObject("StepPromptText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        stepGo.transform.SetParent(boxGo.transform, false);
        var stepRt = stepGo.GetComponent<RectTransform>();
        stepRt.anchorMin = new Vector2(0.55f, 0f);
        stepRt.anchorMax = new Vector2(1f, 0f);
        stepRt.pivot = new Vector2(1f, 0f);
        stepRt.offsetMin = new Vector2(0f, 28f);
        stepRt.offsetMax = new Vector2(-60f, 60f);

        _stepCounterText = stepGo.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) _stepCounterText.font = sharedFont;
        _stepCounterText.fontSize = 20f;
        _stepCounterText.fontStyle = FontStyles.Bold;
        _stepCounterText.alignment = TextAlignmentOptions.BottomRight;
        _stepCounterText.color = new Color32(0xE8, 0xC6, 0x76, 0xEB);
        _stepCounterText.raycastTarget = false;

        // Full-screen Click-to-Advance invisible button
        var clickGo = new GameObject("ClickToAdvanceButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        clickGo.transform.SetParent(stageGo.transform, false);
        var clickRt = clickGo.GetComponent<RectTransform>();
        clickRt.anchorMin = Vector2.zero;
        clickRt.anchorMax = Vector2.one;
        clickRt.offsetMin = Vector2.zero;
        clickRt.offsetMax = Vector2.zero;

        var clickImg = clickGo.GetComponent<Image>();
        clickImg.color = new Color(0f, 0f, 0f, 0f);
        var clickBtn = clickGo.GetComponent<Button>();
        clickBtn.onClick.AddListener(OnSlideClickAdvance);

        // Top-right Skip Intro button (available only in Phase 2 after name has been saved).
        // Reuses the existing ReplayBarPrefab -> SkipSceneButton visual template as an independent object
        // so the Replay bar/controller remains 100% untouched.
        Button skipBtn = CloneExistingSkipButtonVisual(stageGo.transform, "Skip Intro", new Vector2(-36f, -32f), new Vector2(180f, 48f));
        if (skipBtn == null)
        {
            var skipGo = new GameObject("SkipIntroButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            skipGo.transform.SetParent(stageGo.transform, false);
            var skipRt = skipGo.GetComponent<RectTransform>();
            skipRt.anchorMin = new Vector2(1f, 1f);
            skipRt.anchorMax = new Vector2(1f, 1f);
            skipRt.pivot = new Vector2(1f, 1f);
            skipRt.anchoredPosition = new Vector2(-36f, -32f);
            skipRt.sizeDelta = new Vector2(180f, 48f);

            var skipImg = skipGo.GetComponent<Image>();
            skipImg.color = new Color(0.10f, 0.09f, 0.15f, 0.94f);
            var skipOutline = skipGo.AddComponent<Outline>();
            skipOutline.effectColor = new Color(0.83f, 0.69f, 0.22f, 0.90f);
            skipOutline.effectDistance = new Vector2(2f, -2f);
            skipBtn = skipGo.GetComponent<Button>();

            var skipTextGo = new GameObject("SkipLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            skipTextGo.transform.SetParent(skipGo.transform, false);
            var skipTextRt = skipTextGo.GetComponent<RectTransform>();
            skipTextRt.anchorMin = Vector2.zero;
            skipTextRt.anchorMax = Vector2.one;
            skipTextRt.offsetMin = Vector2.zero;
            skipTextRt.offsetMax = Vector2.zero;

            var skipTmp = skipTextGo.GetComponent<TextMeshProUGUI>();
            if (sharedFont != null) skipTmp.font = sharedFont;
            skipTmp.text = "Skip Intro";
            skipTmp.fontSize = 22f;
            skipTmp.alignment = TextAlignmentOptions.Center;
            skipTmp.color = Color.white;
            skipTmp.raycastTarget = false;
        }

        skipBtn.onClick.RemoveAllListeners();
        skipBtn.onClick.AddListener(() =>
        {
            skipBtn.interactable = false;
            FinishSceneAndAdvance();
        });
    }

    private Button CloneExistingSkipButtonVisual(Transform parent, string labelText, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        var replayController = FindAnyObjectByType<TutorialReplayUIController>();
        if (replayController == null)
            return null;

        var prefabField = typeof(TutorialReplayUIController).GetField(
            "replayBarPrefab",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var sourcePrefab = prefabField?.GetValue(replayController) as StoryReplayBarUI;
        if (sourcePrefab == null)
            return null;

        Transform skipTemplate = sourcePrefab.transform.Find("ReplayBarContainer/SkipSceneButton");
        if (skipTemplate == null)
            return null;

        GameObject clonedGo = Instantiate(skipTemplate.gameObject, parent, false);
        clonedGo.name = "SkipIntroButton";
        clonedGo.SetActive(true);

        var layoutEl = clonedGo.GetComponent<LayoutElement>();
        if (layoutEl != null)
            Destroy(layoutEl);

        var rt = clonedGo.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = sizeDelta;
        }

        var tmp = clonedGo.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
        {
            tmp.text = labelText;
            tmp.raycastTarget = false;
        }

        var clonedBtn = clonedGo.GetComponent<Button>();
        if (clonedBtn != null)
            clonedBtn.interactable = true;

        return clonedBtn;
    }

    private void ShowFeedback(string message)
    {
        if (feedbackText == null && nameInputField != null && nameInputField.transform.parent != null)
        {
            var go = new GameObject("ValidationFeedbackText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(nameInputField.transform.parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -90f);
            rt.sizeDelta = new Vector2(900f, 50f);

            feedbackText = go.GetComponent<TextMeshProUGUI>();
            if (nameInputField.textComponent != null)
                feedbackText.font = nameInputField.textComponent.font;
            feedbackText.fontSize = 28f;
            feedbackText.alignment = TextAlignmentOptions.Center;
            feedbackText.color = new Color(1f, 0.4f, 0.4f, 1f);
            feedbackText.raycastTarget = false;
        }

        if (feedbackText != null)
        {
            feedbackText.text = message;
            feedbackText.gameObject.SetActive(true);
        }
    }

    [System.Serializable]
    private class ChangeUsernamePayload
    {
        public string newUsername;
    }
}
