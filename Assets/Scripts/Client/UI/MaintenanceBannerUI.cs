using System;
using System.Globalization;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Full-width, translucent top-edge marquee announcement strip (Genshin-style) that stays docked
/// across all logged-in scenes whenever an Admin schedules or starts server maintenance.
/// Non-blocking by default (only the small right-hand dismiss button accepts raycasts).
/// Driven automatically by LobbyHubClient SignalR events (OnMaintenanceScheduled,
/// OnMaintenanceNotice, OnMaintenanceDraining, OnServerLaunched) and initial REST sync.
/// </summary>
public class MaintenanceBannerUI : MonoBehaviour
{
    private const float ReferenceWidth = 1920f;
    private const float ReferenceHeight = 1080f;
    private const float StripHeight = 36f;
    private const float DismissButtonSize = 24f;
    private const float HorizontalPadding = 20f;
    private const float RightControlsReserve = 44f;
    private const float FadeDuration = 0.22f;
    private const float SlideOffset = 18f;

    // Warm parchment-ivory translucent strip (scheduled / reminder) with dark espresso high-contrast text
    private static readonly Color32 NormalBgColor     = new Color32(0xF5, 0xEC, 0xD8, 0xDC); // #F5ECD8 @ ~86%
    private static readonly Color32 NormalTrimColor   = new Color32(0xC8, 0x9F, 0x4E, 0xE0); // Antique gold trim
    private static readonly Color32 NormalTextColor   = new Color32(0x23, 0x17, 0x10, 0xFF); // Deep espresso (>11:1 contrast)

    // Urgent amber-gold strip (draining / < 15m remaining) with crimson-bronze trim
    private static readonly Color32 UrgentBgColor     = new Color32(0xFB, 0xE2, 0xB4, 0xEB); // #FBE2B4 @ ~92%
    private static readonly Color32 UrgentTrimColor   = new Color32(0xB8, 0x4A, 0x24, 0xF0); // Crimson-bronze trim
    private static readonly Color32 UrgentTextColor   = new Color32(0x3B, 0x12, 0x0A, 0xFF); // Deep mahogany

    private static readonly Color32 DismissNormalColor = new Color32(0x3A, 0x28, 0x1C, 0xB8);
    private static readonly Color32 DismissHoverColor  = new Color32(0x8C, 0x2F, 0x1B, 0xE6);

    private static readonly Regex VnTimePattern = new Regex(
        @"(\d{2}/\d{2}/\d{4}\s+\d{2}:\d{2})",
        RegexOptions.Compiled);

    private static MaintenanceBannerUI _instance;

    [Header("Overlay Settings")]
    [SerializeField] private int sortingOrder = 1500;
    [SerializeField] private float scrollSpeed = 95f;
    [SerializeField] private float loopGap = 180f;
    [Tooltip("If > 0, clicking X temporarily hides the banner and re-displays it after this many seconds while maintenance is still active.")]
    [SerializeField] private float reappearAfterDismissSeconds = 15f;

    private Canvas _canvas;
    private RectTransform _barRect;
    private CanvasGroup _canvasGroup;
    private UnityEngine.UI.Image _backgroundImage;
    private UnityEngine.UI.Image _topTrimImage;
    private UnityEngine.UI.Image _bottomTrimImage;
    private UnityEngine.UI.Image _dismissBgImage;
    private UnityEngine.UI.Button _dismissButton;
    private RectTransform _viewportRect;
    private TextMeshProUGUI _messageText;
    private TextMeshProUGUI _dismissLabel;

    private bool _isVisible;
    private bool _hasActiveMaintenance;
    private bool _isUrgent;
    private bool _isDraining;
    private bool _dismissedByUser;
    private string _dismissedKey;
    private float _reappearAtUnscaledTime = -1f;
    private float _fadeAlpha;

    private string _currentCycleId = string.Empty;
    private string _title = string.Empty;
    private string _rawMessage = string.Empty;
    private DateTime? _targetUtc;
    private float _nextCountdownRefresh;

    private float _marqueeX;
    private float _textWidth;
    private float _viewportWidth;
    private bool _marqueeNeedsReset = true;

    public static MaintenanceBannerUI Instance
    {
        get
        {
            if (_instance == null)
            {
                var existing = FindAnyObjectByType<MaintenanceBannerUI>();
                if (existing != null)
                {
                    _instance = existing;
                }
                else
                {
                    var root = new GameObject("MaintenanceBannerUI_Canvas");
                    DontDestroyOnLoad(root);
                    _instance = root.AddComponent<MaintenanceBannerUI>();
                }
            }
            return _instance;
        }
    }

    public static bool HasInstance => _instance != null;

    public bool IsVisible => _isVisible;
    public bool IsUrgent => _isUrgent;
    public string CurrentCycleId => _currentCycleId;
    public string CurrentText => _messageText != null ? _messageText.text : string.Empty;
    public RectTransform BannerRect => _barRect;
    public TextMeshProUGUI MessageText => _messageText;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        BuildHierarchyIfNeeded();
        ApplyHiddenImmediate();
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (_dismissButton != null)
            _dismissButton.onClick.RemoveAllListeners();
        if (_instance == this)
            _instance = null;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "1_Login" && !PlayerSession.IsLoggedIn)
        {
            HideImmediate();
        }
    }

    /// <summary>Called when Backend broadcasts OnMaintenanceScheduled over SignalR.</summary>
    public void ShowScheduled(
        string cycleId,
        string title,
        string message,
        string scheduledStartUtcIso,
        string scheduledEndUtcIso = null,
        int maxDrainMinutes = 0)
    {
        DateTime? startUtc = TryParseUtc(scheduledStartUtcIso);
        bool urgent = startUtc.HasValue && (startUtc.Value - DateTime.UtcNow) <= TimeSpan.FromMinutes(15);

        Present(
            cycleId: cycleId,
            stageKey: $"scheduled:{cycleId}:{scheduledStartUtcIso}",
            title: string.IsNullOrWhiteSpace(title) ? "Scheduled Maintenance" : title.Trim(),
            message: SanitizeSingleLine(message),
            targetUtc: startUtc,
            isDraining: false,
            isUrgent: urgent,
            forceReopen: true);
    }

    /// <summary>Called when Backend broadcasts automated T-24h or T-15m OnMaintenanceNotice reminders.</summary>
    public void ShowNotice(
        string cycleId,
        string reminder,
        string title,
        string scheduledStartUtcIso)
    {
        DateTime? startUtc = TryParseUtc(scheduledStartUtcIso);
        bool is15m = string.Equals(reminder, "15m", StringComparison.OrdinalIgnoreCase)
            || (startUtc.HasValue && (startUtc.Value - DateTime.UtcNow) <= TimeSpan.FromMinutes(15));

        string fallbackMsg = is15m
            ? "Please finish your current match and plan your playtime accordingly."
            : "Please plan your playtime accordingly.";

        Present(
            cycleId: cycleId,
            stageKey: $"notice:{cycleId}:{reminder}",
            title: string.IsNullOrWhiteSpace(title) ? "Maintenance Reminder" : title.Trim(),
            message: fallbackMsg,
            targetUtc: startUtc,
            isDraining: false,
            isUrgent: is15m,
            forceReopen: true);
    }

    /// <summary>Called when Backend broadcasts OnMaintenanceDraining or system config reports MaintenanceMode=true.</summary>
    public void ShowDraining(
        string cycleId,
        string title,
        string message,
        string drainDeadlineUtcIso = null)
    {
        DateTime? deadlineUtc = TryParseUtc(drainDeadlineUtcIso);
        string cleanMsg = SanitizeSingleLine(message);
        if (string.IsNullOrEmpty(cleanMsg))
            cleanMsg = "New logins and matchmaking are paused while active matches finish.";

        Present(
            cycleId: cycleId,
            stageKey: $"draining:{cycleId}",
            title: string.IsNullOrWhiteSpace(title) ? "Server Maintenance Starting" : title.Trim(),
            message: cleanMsg,
            targetUtc: deadlineUtc,
            isDraining: true,
            isUrgent: true,
            forceReopen: true);
    }

    /// <summary>Fallback display from REST sync (e.g., GET /api/game-notification or GET /api/system/config).</summary>
    public void ShowRawNotice(string key, string title, string message, DateTime? targetUtc = null, bool urgent = false)
    {
        bool computedUrgent = urgent || (targetUtc.HasValue && (targetUtc.Value - DateTime.UtcNow) <= TimeSpan.FromMinutes(15));
        Present(
            cycleId: key ?? string.Empty,
            stageKey: $"raw:{key}",
            title: string.IsNullOrWhiteSpace(title) ? "Maintenance Notice" : title.Trim(),
            message: SanitizeSingleLine(message),
            targetUtc: targetUtc,
            isDraining: urgent,
            isUrgent: computedUrgent,
            forceReopen: false);
    }

    /// <summary>Smoothly hides the banner and cancels any pending reminder (e.g., on OnMaintenanceCancelled / OnServerLaunched).</summary>
    public void Hide()
    {
        _isVisible = false;
        _hasActiveMaintenance = false;
        _targetUtc = null;
        _currentCycleId = string.Empty;
        _dismissedByUser = false;
        _dismissedKey = null;
        _reappearAtUnscaledTime = -1f;
    }

    /// <summary>Immediately hides the banner with zero fade delay.</summary>
    public void HideImmediate()
    {
        Hide();
        ApplyHiddenImmediate();
    }

    /// <summary>Tries to parse a Vietnam local time stamp ("dd/MM/yyyy HH:mm") embedded in Backend's default notice text.</summary>
    public static bool TryExtractVnScheduledTimeUtc(string noticeText, out DateTime utcTime)
    {
        utcTime = default;
        if (string.IsNullOrWhiteSpace(noticeText)) return false;

        var match = VnTimePattern.Match(noticeText);
        if (!match.Success) return false;

        if (DateTime.TryParseExact(
                match.Groups[1].Value,
                "dd/MM/yyyy HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime vnLocal))
        {
            // Backend formats VN time at UTC+7
            utcTime = DateTime.SpecifyKind(vnLocal.AddHours(-7), DateTimeKind.Utc);
            return true;
        }
        return false;
    }

    private void Present(
        string cycleId,
        string stageKey,
        string title,
        string message,
        DateTime? targetUtc,
        bool isDraining,
        bool isUrgent,
        bool forceReopen)
    {
        BuildHierarchyIfNeeded();

        if (!forceReopen && _dismissedByUser && string.Equals(_dismissedKey, stageKey, StringComparison.Ordinal))
            return;

        if (_isVisible
            && string.Equals(_dismissedKey, stageKey, StringComparison.Ordinal)
            && string.Equals(_title, title ?? string.Empty, StringComparison.Ordinal)
            && string.Equals(_rawMessage, message ?? string.Empty, StringComparison.Ordinal)
            && _isUrgent == isUrgent
            && _isDraining == isDraining)
            return;

        _dismissedByUser = false;
        _dismissedKey = stageKey;
        _reappearAtUnscaledTime = -1f;
        _hasActiveMaintenance = true;
        _currentCycleId = cycleId ?? string.Empty;
        _title = title ?? string.Empty;
        _rawMessage = message ?? string.Empty;
        _targetUtc = targetUtc;
        _isDraining = isDraining;
        _isUrgent = isUrgent;
        _isVisible = true;

        ApplyVisualTone();
        RefreshBannerText(resetScroll: true);

        if (_barRect != null && !_barRect.gameObject.activeSelf)
            _barRect.gameObject.SetActive(true);
        if (_canvas != null && !_canvas.enabled)
            _canvas.enabled = true;

        _nextCountdownRefresh = Time.unscaledTime + 1f;
    }

    private void Update()
    {
        if (_canvas == null || _barRect == null || _canvasGroup == null)
            return;

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

        // Smooth fade + top slide animation
        float targetAlpha = _isVisible ? 1f : 0f;
        if (!Mathf.Approximately(_fadeAlpha, targetAlpha))
        {
            float step = dt / Mathf.Max(0.05f, FadeDuration);
            _fadeAlpha = Mathf.MoveTowards(_fadeAlpha, targetAlpha, step);
            _canvasGroup.alpha = _fadeAlpha;

            float slide = (1f - _fadeAlpha) * SlideOffset;
            _barRect.anchoredPosition = new Vector2(0f, slide);

            if (!_isVisible && _fadeAlpha <= 0.001f)
            {
                ApplyHiddenImmediate();
                return;
            }
        }

        if (!_isVisible)
        {
            if (_hasActiveMaintenance && _dismissedByUser && _reappearAtUnscaledTime > 0f && Time.unscaledTime >= _reappearAtUnscaledTime)
            {
                _dismissedByUser = false;
                _reappearAtUnscaledTime = -1f;
                _isVisible = true;
                RefreshBannerText(resetScroll: true);
                if (!_barRect.gameObject.activeSelf) _barRect.gameObject.SetActive(true);
                if (!_canvas.enabled) _canvas.enabled = true;
                _nextCountdownRefresh = Time.unscaledTime + 1f;
            }
            return;
        }

        // Refresh live countdown text once per second when targetUtc is known
        if (_targetUtc.HasValue && Time.unscaledTime >= _nextCountdownRefresh)
        {
            _nextCountdownRefresh = Time.unscaledTime + 1f;

            TimeSpan remaining = _targetUtc.Value - DateTime.UtcNow;
            bool shouldBeUrgent = _isDraining || remaining <= TimeSpan.FromMinutes(15);
            if (shouldBeUrgent != _isUrgent)
            {
                _isUrgent = shouldBeUrgent;
                ApplyVisualTone();
            }

            RefreshBannerText(resetScroll: false);
        }

        TickMarquee(dt);
    }

    private void TickMarquee(float dt)
    {
        if (_messageText == null || _viewportRect == null)
            return;

        float currentViewW = _viewportRect.rect.width;
        if (currentViewW <= 1f)
            currentViewW = ReferenceWidth - HorizontalPadding - RightControlsReserve;

        if (_marqueeNeedsReset || !Mathf.Approximately(currentViewW, _viewportWidth))
        {
            _viewportWidth = currentViewW;
            _messageText.ForceMeshUpdate();
            _textWidth = Mathf.Max(120f, _messageText.preferredWidth);

            var tr = _messageText.rectTransform;
            tr.sizeDelta = new Vector2(_textWidth + 32f, StripHeight);

            if (_marqueeNeedsReset)
            {
                // Start near the right-center so the beginning of the notice is immediately legible,
                // then glide continuously right-to-left across the top bar like an MMO/Genshin ticker.
                _marqueeX = Mathf.Min(_viewportWidth * 0.22f, Mathf.Max(12f, (_viewportWidth - _textWidth) * 0.5f));
                if (_textWidth > _viewportWidth * 0.85f)
                    _marqueeX = _viewportWidth * 0.16f;
                _marqueeNeedsReset = false;
            }
        }

        _marqueeX -= scrollSpeed * dt;
        if (_marqueeX < -(_textWidth + loopGap * 0.35f))
            _marqueeX = _viewportWidth + 40f;

        _messageText.rectTransform.anchoredPosition = new Vector2(_marqueeX, 0f);
    }

    private void RefreshBannerText(bool resetScroll)
    {
        if (_messageText == null) return;

        string formatted = BuildAnnouncementString(_title, _rawMessage, _targetUtc, _isDraining);
        if (_messageText.text != formatted)
        {
            _messageText.text = formatted;
            _messageText.ForceMeshUpdate();
            _textWidth = Mathf.Max(120f, _messageText.preferredWidth);
            _messageText.rectTransform.sizeDelta = new Vector2(_textWidth + 32f, StripHeight);
        }

        if (resetScroll)
            _marqueeNeedsReset = true;
    }

    public static string BuildAnnouncementString(string title, string message, DateTime? targetUtc, bool isDraining)
    {
        string cleanTitle = string.IsNullOrWhiteSpace(title)
            ? (isDraining ? "Server Maintenance Starting" : "Scheduled Server Maintenance")
            : title.Trim();
        string cleanMsg = SanitizeSingleLine(message);

        string countdownPart = string.Empty;
        if (targetUtc.HasValue)
        {
            TimeSpan remaining = targetUtc.Value - DateTime.UtcNow;
            string localClock = targetUtc.Value.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
            if (isDraining)
            {
                countdownPart = remaining.TotalSeconds > 5
                    ? $" — Active matches will wrap up within {FormatDuration(remaining)}."
                    : " — Server maintenance is beginning now.";
            }
            else
            {
                countdownPart = remaining.TotalSeconds > 5
                    ? $" — Pactkeeper servers will undergo maintenance in about {FormatDuration(remaining)} ({localClock})."
                    : " — Pactkeeper server maintenance is starting shortly.";
            }
        }

        if (!string.IsNullOrEmpty(cleanMsg))
        {
            // Avoid repeating the title verbatim if the custom message already begins with it
            bool startsWithTitle = cleanMsg.StartsWith(cleanTitle, StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(countdownPart))
                return startsWithTitle ? cleanMsg : $"{cleanTitle}: {cleanMsg}";
            return $"{cleanTitle}{countdownPart} {cleanMsg}";
        }

        return string.IsNullOrEmpty(countdownPart)
            ? $"{cleanTitle} — Please plan your playtime accordingly."
            : $"{cleanTitle}{countdownPart} Please plan your playtime accordingly.";
    }

    public static string FormatDuration(TimeSpan remaining)
    {
        if (remaining.TotalSeconds <= 0) return "0m";
        if (remaining.TotalHours >= 1.0)
        {
            int hours = (int)remaining.TotalHours;
            int mins = remaining.Minutes;
            return $"{hours}h {mins}m";
        }
        if (remaining.TotalMinutes >= 1.0)
        {
            int mins = remaining.Minutes;
            int secs = remaining.Seconds;
            return secs > 0 ? $"{mins}m {secs}s" : $"{mins}m";
        }
        return $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds))}s";
    }

    private void ApplyVisualTone()
    {
        if (_backgroundImage != null)
            _backgroundImage.color = _isUrgent ? UrgentBgColor : NormalBgColor;
        if (_topTrimImage != null)
            _topTrimImage.color = _isUrgent ? UrgentTrimColor : NormalTrimColor;
        if (_bottomTrimImage != null)
            _bottomTrimImage.color = _isUrgent ? UrgentTrimColor : NormalTrimColor;
        if (_messageText != null)
            _messageText.color = _isUrgent ? UrgentTextColor : NormalTextColor;
    }

    private void ApplyHiddenImmediate()
    {
        _fadeAlpha = 0f;
        if (_canvasGroup != null) _canvasGroup.alpha = 0f;
        if (_barRect != null)
        {
            _barRect.anchoredPosition = new Vector2(0f, SlideOffset);
            _barRect.gameObject.SetActive(false);
        }
        if (_canvas != null) _canvas.enabled = false;
    }

    private void OnDismissClicked()
    {
        _dismissedByUser = true;
        _isVisible = false;
        _reappearAtUnscaledTime = (_hasActiveMaintenance && reappearAfterDismissSeconds > 0f)
            ? Time.unscaledTime + reappearAfterDismissSeconds
            : -1f;
    }

    private void BuildHierarchyIfNeeded()
    {
        if (_canvas != null && _barRect != null && _messageText != null)
            return;

        _canvas = gameObject.GetComponent<Canvas>();
        if (_canvas == null) _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = sortingOrder;

        var scaler = gameObject.GetComponent<UnityEngine.UI.CanvasScaler>();
        if (scaler == null) scaler = gameObject.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
        scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        if (gameObject.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null)
            gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();

        // Top full-width banner bar
        var barGo = new GameObject("TopMaintenanceBar", typeof(RectTransform), typeof(CanvasGroup), typeof(UnityEngine.UI.Image));
        barGo.transform.SetParent(transform, false);
        _barRect = barGo.GetComponent<RectTransform>();
        _barRect.anchorMin = new Vector2(0f, 1f);
        _barRect.anchorMax = new Vector2(1f, 1f);
        _barRect.pivot = new Vector2(0.5f, 1f);
        _barRect.anchoredPosition = Vector2.zero;
        _barRect.sizeDelta = new Vector2(0f, StripHeight);

        _canvasGroup = barGo.GetComponent<CanvasGroup>();
        _canvasGroup.interactable = true;
        _canvasGroup.blocksRaycasts = true; // Only the small dismiss button has raycastTarget=true

        _backgroundImage = barGo.GetComponent<UnityEngine.UI.Image>();
        _backgroundImage.color = NormalBgColor;
        _backgroundImage.raycastTarget = false;

        // Subtle gold/bronze top and bottom ornamental hairlines (2px each)
        _topTrimImage = CreateTrimLine("TopTrim", _barRect, isTop: true);
        _bottomTrimImage = CreateTrimLine("BottomTrim", _barRect, isTop: false);

        // Masked marquee viewport
        var viewGo = new GameObject("MarqueeViewport", typeof(RectTransform), typeof(UnityEngine.UI.RectMask2D));
        viewGo.transform.SetParent(_barRect, false);
        _viewportRect = viewGo.GetComponent<RectTransform>();
        _viewportRect.anchorMin = Vector2.zero;
        _viewportRect.anchorMax = Vector2.one;
        _viewportRect.pivot = new Vector2(0.5f, 0.5f);
        _viewportRect.offsetMin = new Vector2(HorizontalPadding, 3f);
        _viewportRect.offsetMax = new Vector2(-RightControlsReserve, -3f);

        // Single-line scrolling TMP text
        var textGo = new GameObject("AnnouncementText", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(_viewportRect, false);
        var textRect = textGo.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0f, 0.5f);
        textRect.anchorMax = new Vector2(0f, 0.5f);
        textRect.pivot = new Vector2(0f, 0.5f);
        textRect.anchoredPosition = Vector2.zero;
        textRect.sizeDelta = new Vector2(ReferenceWidth, StripHeight);

        _messageText = textGo.GetComponent<TextMeshProUGUI>();
        _messageText.fontSize = 18f;
        _messageText.fontStyle = FontStyles.Bold;
        _messageText.color = NormalTextColor;
        _messageText.alignment = TextAlignmentOptions.MidlineLeft;
        _messageText.textWrappingMode = TextWrappingModes.NoWrap;
        _messageText.overflowMode = TextOverflowModes.Overflow;
        _messageText.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null)
            _messageText.font = TMP_Settings.defaultFontAsset;

        // Compact non-intrusive dismiss button on far right edge
        var btnGo = new GameObject("DismissButton", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        btnGo.transform.SetParent(_barRect, false);
        var btnRect = btnGo.GetComponent<RectTransform>();
        btnRect.anchorMin = new Vector2(1f, 0.5f);
        btnRect.anchorMax = new Vector2(1f, 0.5f);
        btnRect.pivot = new Vector2(1f, 0.5f);
        btnRect.anchoredPosition = new Vector2(-10f, 0f);
        btnRect.sizeDelta = new Vector2(DismissButtonSize, DismissButtonSize);

        _dismissBgImage = btnGo.GetComponent<UnityEngine.UI.Image>();
        _dismissBgImage.color = Color.white;
        _dismissBgImage.raycastTarget = true;

        _dismissButton = btnGo.GetComponent<UnityEngine.UI.Button>();
        _dismissButton.targetGraphic = _dismissBgImage;
        _dismissButton.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
        var colors = _dismissButton.colors;
        colors.normalColor = DismissNormalColor;
        colors.highlightedColor = DismissHoverColor;
        colors.pressedColor = new Color32(0x66, 0x1E, 0x12, 0xF0);
        colors.fadeDuration = 0.12f;
        _dismissButton.colors = colors;
        _dismissButton.onClick.AddListener(OnDismissClicked);

        var xGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        xGo.transform.SetParent(btnRect, false);
        var xRect = xGo.GetComponent<RectTransform>();
        xRect.anchorMin = Vector2.zero;
        xRect.anchorMax = Vector2.one;
        xRect.offsetMin = Vector2.zero;
        xRect.offsetMax = Vector2.zero;

        _dismissLabel = xGo.GetComponent<TextMeshProUGUI>();
        _dismissLabel.text = "X";
        _dismissLabel.fontSize = 14f;
        _dismissLabel.fontStyle = FontStyles.Bold;
        _dismissLabel.color = new Color32(0xFF, 0xF7, 0xE6, 0xFF);
        _dismissLabel.alignment = TextAlignmentOptions.Center;
        _dismissLabel.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null)
            _dismissLabel.font = TMP_Settings.defaultFontAsset;

        ApplyVisualTone();
    }

    private static UnityEngine.UI.Image CreateTrimLine(string name, RectTransform parent, bool isTop)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, isTop ? 1f : 0f);
        rt.anchorMax = new Vector2(1f, isTop ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, 1.5f);

        var img = go.GetComponent<UnityEngine.UI.Image>();
        img.color = NormalTrimColor;
        img.raycastTarget = false;
        return img;
    }

    private static DateTime? TryParseUtc(string iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return null;
        if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime dt))
            return dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime();
        return null;
    }

    private static string SanitizeSingleLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        string normalized = text.Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ").Trim();
        while (normalized.Contains("  "))
            normalized = normalized.Replace("  ", " ");
        return normalized;
    }
}
