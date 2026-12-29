using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Single-line continuous marquee ticker for MainMenu's EventPanel (similar to ShopTabManager's ScrollingText,
/// but guaranteed to scroll continuously even for shorter single messages).
/// All reminder messages are editable directly in the Inspector.
/// </summary>
public class EventBannerTicker : MonoBehaviour
{
    [Header("Target Text")]
    [SerializeField] private TMP_Text targetText;

    [Header("Marquee Settings")]
    [SerializeField] private float scrollSpeed = 65f;
    [SerializeField] private float fontSize = 34f;
    [SerializeField] private string messageSeparator = "     ✦     ";

    [Header("1. Login 7 Days Messages")]
    [TextArea(1, 2)]
    [SerializeField] private string loginUnclaimedMessage =
        "You have unclaimed Gems waiting in the 7-Day Login Event - claim your daily tribute now!";
    [TextArea(1, 2)]
    [SerializeField] private string loginOngoingMessage =
        "7-Day Login Event is live! Log in daily to collect up to 1,600 free Gems!";

    [Header("2. X2 First Top-Up Message")]
    [SerializeField] private bool showX2TopUpMessage = false;
    [TextArea(1, 2)]
    [SerializeField] private string x2TopUpAvailableMessage =
        "X2 First Top-Up Bonus is active! Double your Gems on your first purchase - come check it out!";

    [Header("3. Ascension Rewards Messages")]
    [TextArea(1, 2)]
    [SerializeField] private string ascensionUnclaimedMessage =
        "Ascension milestone reached! Claim your level-up Gem rewards in the Event Hall!";
    [TextArea(1, 2)]
    [SerializeField] private string ascensionOngoingMessage =
        "Level up in Random Battles to unlock generous Ascension Gem rewards!";

    [Header("4. Visit Website Message")]
    [TextArea(1, 2)]
    [SerializeField] private string visitWebsiteMessage =
        "Visit our official Pactkeeper website to receive 1,000 bonus Gems!";

    [Header("All Events Completed Message")]
    [TextArea(1, 2)]
    [SerializeField] private string allCompletedMessage =
        "You completed all in-game events! Have fun and forge your legend in Pactkeeper!";

    private RectTransform _viewport;
    private string _currentTickerText = string.Empty;
    private bool _viewportReady;
    private bool _measured;
    private float _x;
    private float _textWidth;
    private float _viewWidth;
    private static Sprite _leftFadeSprite;
    private static Sprite _rightFadeSprite;

    void Awake()
    {
        if (targetText == null)
            targetText = GetComponentInChildren<TMP_Text>(true);

        if (targetText != null)
        {
            targetText.raycastTarget = false;
            PlayMessage("Checking ongoing events...");
        }
    }

    void Update()
    {
        if (!_measured || targetText == null)
            return;

        _x -= scrollSpeed * Time.unscaledDeltaTime;
        if (_x < -_textWidth)
            _x = _viewWidth;

        var pos = targetText.rectTransform.anchoredPosition;
        pos.x = _x;
        targetText.rectTransform.anchoredPosition = pos;
    }

    void LateUpdate()
    {
        if (!_measured && targetText != null && !string.IsNullOrEmpty(_currentTickerText))
            PrepareViewportAndMeasure();
    }

    public void ApplyEventsOverviewJson(string json)
    {
        if (string.IsNullOrEmpty(json))
            return;

        var overview = JsonUtility.FromJson<TickerOverviewDto>(json);
        if (overview?.events == null || overview.events.Length == 0)
            return;

        var activeMessages = new List<string>(4);

        // Priority 1: Login 7 Days
        var loginEv = FindEvent(overview.events, "login_7_days");
        if (IsEventActionable(loginEv))
        {
            bool hasUnclaimed = HasUnclaimedLogin(loginEv);
            string msg = hasUnclaimed ? loginUnclaimedMessage : loginOngoingMessage;
            if (!string.IsNullOrWhiteSpace(msg))
                activeMessages.Add(msg.Trim());
        }

        // Priority 2: X2 First Top Up
        if (showX2TopUpMessage)
        {
            var x2Ev = FindEvent(overview.events, "x2_first_topup");
            if (IsEventActionable(x2Ev))
            {
                if (!string.IsNullOrWhiteSpace(x2TopUpAvailableMessage))
                    activeMessages.Add(x2TopUpAvailableMessage.Trim());
            }
        }

        // Priority 3: Ascension Rewards
        var ascEv = FindEvent(overview.events, "ascension_rewards");
        if (IsEventActionable(ascEv))
        {
            bool hasUnclaimed = HasUnclaimedAscension(ascEv);
            string msg = hasUnclaimed ? ascensionUnclaimedMessage : ascensionOngoingMessage;
            if (!string.IsNullOrWhiteSpace(msg))
                activeMessages.Add(msg.Trim());
        }

        // Priority 4: Visit Official Website
        var visitEv = FindEvent(overview.events, "visit_website");
        if (IsEventActionable(visitEv))
        {
            if (!string.IsNullOrWhiteSpace(visitWebsiteMessage))
                activeMessages.Add(visitWebsiteMessage.Trim());
        }

        string combined = activeMessages.Count > 0
            ? string.Join(string.IsNullOrEmpty(messageSeparator) ? "   •   " : messageSeparator, activeMessages)
            : (string.IsNullOrWhiteSpace(allCompletedMessage)
                ? "You completed all in-game events! Have fun with Pactkeeper!"
                : allCompletedMessage.Trim());

        PlayMessage(combined);
    }

    public void PlayMessage(string message)
    {
        if (targetText == null)
            return;

        _currentTickerText = (message ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        _measured = false;
        PrepareViewportAndMeasure();
    }

    private void PrepareViewportAndMeasure()
    {
        if (targetText == null)
            return;

        targetText.color = new Color32(0x2B, 0x1B, 0x12, 0xFF); // dark ink on parchment
        targetText.enableAutoSizing = false;
        if (fontSize > 0f)
            targetText.fontSize = fontSize;
        targetText.textWrappingMode = TextWrappingModes.NoWrap;
        targetText.overflowMode = TextOverflowModes.Overflow;
        targetText.raycastTarget = false;
        targetText.text = _currentTickerText;

        if (!_viewportReady)
        {
            var source = targetText.rectTransform;
            var viewportObj = new GameObject("EventTickerViewport", typeof(RectTransform));
            viewportObj.transform.SetParent(source.parent, false);
            viewportObj.transform.SetSiblingIndex(source.GetSiblingIndex());

            _viewport = viewportObj.GetComponent<RectTransform>();
            _viewport.anchorMin = source.anchorMin;
            _viewport.anchorMax = source.anchorMax;
            _viewport.pivot = source.pivot;
            _viewport.anchoredPosition = source.anchoredPosition;
            _viewport.sizeDelta = source.sizeDelta;
            _viewport.localScale = Vector3.one;

            var mask = viewportObj.AddComponent<RectMask2D>();
            mask.softness = new Vector2Int(40, 0);
            source.SetParent(_viewport, false);
            AddEdgeFadeOverlays(_viewport);
            _viewportReady = true;
        }

        Canvas.ForceUpdateCanvases();
        _viewWidth = _viewport.rect.width;
        if (_viewWidth <= 1f)
            _viewWidth = _viewport.sizeDelta.x;

        if (_viewWidth <= 1f)
            return;

        targetText.ForceMeshUpdate();
        _textWidth = Mathf.Max(10f, targetText.preferredWidth);
        float height = _viewport.rect.height > 1f ? _viewport.rect.height : targetText.rectTransform.sizeDelta.y;

        var rect = targetText.rectTransform;
        targetText.alignment = TextAlignmentOptions.MidlineLeft;
        rect.anchorMin = new Vector2(0f, 0.5f);
        rect.anchorMax = new Vector2(0f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = new Vector2(_textWidth + 32f, height);

        _x = _viewWidth * 0.25f;
        rect.anchoredPosition = new Vector2(_x, 0f);
        _measured = true;
    }

    private static void AddEdgeFadeOverlays(RectTransform viewport)
    {
        if (viewport == null)
            return;

        EnsureFadeSprites();
        const float edgeWidth = 44f;
        var tint = new Color32(0x1C, 0x13, 0x0C, 0x99); // subtle warm dark wood edge feather

        CreateEdgeFadeChild(viewport, "LeftEdgeFade", _leftFadeSprite, true, edgeWidth, tint);
        CreateEdgeFadeChild(viewport, "RightEdgeFade", _rightFadeSprite, false, edgeWidth, tint);
    }

    private static void CreateEdgeFadeChild(
        RectTransform parent, string name, Sprite sprite, bool isLeft, float width, Color tint)
    {
        if (parent.Find(name) != null)
            return;

        var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        obj.transform.SetAsLastSibling();

        var rt = obj.GetComponent<RectTransform>();
        if (isLeft)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot     = new Vector2(0f, 0.5f);
        }
        else
        {
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot     = new Vector2(1f, 0.5f);
        }
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(width, 0f);

        var img = obj.GetComponent<Image>();
        img.sprite = sprite;
        img.color = tint;
        img.raycastTarget = false;
    }

    private static void EnsureFadeSprites()
    {
        if (_leftFadeSprite != null && _rightFadeSprite != null)
            return;

        _leftFadeSprite  = BuildHorizontalFadeSprite(leftToRightFadeOut: true);
        _rightFadeSprite = BuildHorizontalFadeSprite(leftToRightFadeOut: false);
    }

    private static Sprite BuildHorizontalFadeSprite(bool leftToRightFadeOut)
    {
        const int w = 32;
        var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var pixels = new Color32[w];
        for (int x = 0; x < w; x++)
        {
            float t = (float)x / (w - 1);
            float alpha = leftToRightFadeOut ? (1f - t) : t;
            alpha = alpha * alpha; // smooth ease curve
            pixels[x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(0.5f, 0.5f), 32f);
    }

    private static bool IsEventActionable(TickerEventItemDto ev)
    {
        if (ev == null) return false;
        if (!ev.isEnabled || ev.isTimeExpired || ev.isCompleted) return false;
        return true;
    }

    private static bool HasUnclaimedLogin(TickerEventItemDto ev)
    {
        if (ev?.loginDays == null) return false;
        for (int i = 0; i < ev.loginDays.Length; i++)
        {
            var s = ev.loginDays[i];
            if (s != null && s.isUnlocked && !s.isClaimed)
                return true;
        }
        return false;
    }

    private static bool HasUnclaimedAscension(TickerEventItemDto ev)
    {
        if (ev?.ascensionItems == null) return false;
        for (int i = 0; i < ev.ascensionItems.Length; i++)
        {
            var s = ev.ascensionItems[i];
            if (s != null && s.isUnlocked && !s.isClaimed)
                return true;
        }
        return false;
    }

    private static TickerEventItemDto FindEvent(TickerEventItemDto[] list, string key)
    {
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] != null && string.Equals(list[i].eventKey, key, StringComparison.OrdinalIgnoreCase))
                return list[i];
        }
        return null;
    }

    [Serializable]
    private class TickerSlotDto
    {
        public bool isUnlocked;
        public bool isClaimed;
    }

    [Serializable]
    private class TickerEventItemDto
    {
        public string eventKey;
        public bool isEnabled;
        public bool isTimeExpired;
        public bool isCompleted;
        public TickerSlotDto[] loginDays;
        public TickerSlotDto[] ascensionItems;
    }

    [Serializable]
    private class TickerOverviewDto
    {
        public TickerEventItemDto[] events;
    }
}
