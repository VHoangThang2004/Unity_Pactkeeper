using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;
using System.Globalization;
using System.Text;
using TMPro;

/// <summary>
/// Manages the Top-Up panel in MainMenu.
/// Dynamically fetches available packs from GET /api/topuppack, binds them to the
/// existing packageButtons slots, and performs Direct Checkout via
/// POST /api/payment/create-order (using PlayerSession.Token in Authorization header —
/// NEVER placing JWT on the browser URL).
/// </summary>
public class TopUpManager : MonoBehaviour
{
    [Header("Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button closeButton;

    [Header("Currency Display")]
    [SerializeField] private TMP_Text gemBalanceText;

    [Header("Backend")]
    [SerializeField] private BackendConfig backendConfig;

    [Header("Config")]
    [SerializeField] private BackendConfig config;

    [Header("Web Portal")]
    [Tooltip("Base URL of the deployed Vercel top-up web app (no trailing slash needed).")]
    [SerializeField] private string topUpWebUrl = "https://pactkeeper-web.vercel.app";

    [Header("Package Buttons")]
    [Tooltip("Assign package buttons in order. Dynamically populated from GET /api/topuppack.")]
    [SerializeField] private Button[] packageButtons;
    [Tooltip("Optional X2 tag RectTransforms matching each packageButton slot (auto-discovered by child name 'Tagx2' if omitted).")]
    [SerializeField] private RectTransform[] packageX2Tags;
    [Tooltip("Enable X2 first top-up bonus tags on top-up packages.")]
    [SerializeField] private bool enableX2Tags = false;
    [Tooltip("Fallback package IDs used only if catalog fetch fails.")]
    [SerializeField] private string[] packageIds;

    [System.Serializable]
    class TopUpPackDto
    {
        public string id;
        public string name;
        public int priceVnd;
        public int gemsAmount;
        public bool isAvailable;
    }

    private const float OrderCooldownSeconds = 1.5f;
    private const string ResultDialogPrefabPath = "UI/TutorialDialogBox";

    // ── Lifecycle ────────────────────────────────────────────────────────────

    void Awake()
    {
        if (backendConfig == null)
            backendConfig = config;

        if (closeButton != null)
            closeButton.onClick.AddListener(Close);

        if (packageButtons != null)
        {
            for (int i = 0; i < packageButtons.Length; i++)
            {
                if (packageButtons[i] == null) continue;

                int idx = i;
                packageButtons[i].onClick.AddListener(() => OpenWebPortal(idx));
                if (packageButtons[i].GetComponent<TopUpPackageHover>() == null)
                    packageButtons[i].gameObject.AddComponent<TopUpPackageHover>();
            }
        }

        HideAllX2Tags();
        HidePanel();
    }

    void OnDestroy()
    {
        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);

        if (packageButtons != null)
        {
            for (int i = 0; i < packageButtons.Length; i++)
            {
                if (packageButtons[i] != null)
                    packageButtons[i].onClick.RemoveAllListeners();
            }
        }

        if (_resultDialog != null)
            Destroy(_resultDialog.gameObject);
    }

    private readonly List<TopUpPackDto> _boundPacks = new List<TopUpPackDto>();
    private readonly HashSet<string> _x2UsedPackIds = new HashSet<string>(StringComparer.Ordinal);
    private bool _x2EventActive = false;
    private bool _x2AllPacksUsed = false;
    private TMP_Text _mainMenuGemsText;

    public void Open()
    {
        RefreshGemBalanceFromMainMenu();
        this.OpenPanel(panel);

        if (_fetchPacksRoutine != null)
            StopCoroutine(_fetchPacksRoutine);
        _fetchPacksRoutine = StartCoroutine(FetchAndBindPacksRoutine());
    }

    public void Close()
    {
        this.ClosePanel(panel);
    }
    private TutorialDialogBoxUI _resultDialog;
    private bool _isFetchingPacks = false;
    private bool _isCreatingOrder = false;

    /// <summary>
    /// Initiates Direct Checkout for the clicked package slot via POST /api/payment/create-order
    /// and opens the returned PayOS checkoutUrl in the browser.
    /// </summary>
    public void OpenWebPortal(int packageIndex)
    {
        if (_isFetchingPacks || _isCreatingOrder || Time.unscaledTime < _nextOrderAllowedTime)
            return;

        string packId = ResolvePackId(packageIndex);
        if (string.IsNullOrEmpty(packId))
        {
            Debug.LogWarning($"[TopUpManager] No packId available for slot index {packageIndex}.");
            return;
        }

        if (backendConfig == null || !PlayerSession.IsLoggedIn)
        {
            Debug.LogWarning("[TopUpManager] Cannot create payment order: missing BackendConfig or login session.");
            return;
        }

        TopUpPackDto selectedPack = (packageIndex >= 0 && packageIndex < _boundPacks.Count)
            ? _boundPacks[packageIndex]
            : null;

        StartCoroutine(CreateOrderAndOpenCheckoutRoutine(packId, selectedPack));
    }
    private bool _pendingBalanceRefresh = false;
    private long _pendingOrderCode = 0;
    private string _pendingPackName = null;
    private int _pendingPackGems = 0;
    private int _gemsBeforeOrder = -1;
    private float _nextOrderAllowedTime = 0f;
    private Coroutine _fetchPacksRoutine;
    private Coroutine _refreshBalanceRoutine;

    // Triggered when the player returns from the external browser back to the Unity window.
    // Reconciles the pending order with the backend and refreshes the in-game gem balance.
    void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus || !_pendingBalanceRefresh)
            return;

        if (!PlayerSession.IsLoggedIn || backendConfig == null)
        {
            _pendingBalanceRefresh = false;
            return;
        }

        if (_refreshBalanceRoutine != null)
            StopCoroutine(_refreshBalanceRoutine);
        _refreshBalanceRoutine = StartCoroutine(ReconcilePendingOrderAndNotifyRoutine());
    }

    // ── Public API (called from MainMenuManager or UI buttons) ───────────────

    /// <summary>
    /// Injects BackendConfig and MainMenu Gem display text from MainMenuManager
    /// so 3_MainMenu.unity requires no manual Inspector edits.
    /// </summary>
    public void Configure(BackendConfig config, TMP_Text mainMenuGemsText = null)
    {
        if (config != null)
            backendConfig = config;
        if (mainMenuGemsText != null)
            _mainMenuGemsText = mainMenuGemsText;
    }

    /// <summary>
    /// Opens the public top-up web portal without any JWT or package query params.
    /// Called by the "TopUp Web URL" button.
    /// </summary>
    public void OpenWebPortalDefault()
    {
        string baseUrl = GetTrimmedWebBaseUrl();
        if (string.IsNullOrEmpty(baseUrl))
        {
            Debug.LogWarning("[TopUpManager] Top-up URL is not configured.");
            return;
        }

        _pendingOrderCode = 0;
        _pendingPackName = null;
        _pendingPackGems = 0;
        _gemsBeforeOrder = ReadCurrentGemsFromUI();
        _pendingBalanceRefresh = true;
        OpenUrl($"{baseUrl}/profile/topup");
    }

    private void HidePanel()
    {
        this.HidePanelImmediate(panel);
    }

    // ── Dynamic Pack Binding (GET /api/topuppack) ────────────────────────────

    private IEnumerator FetchAndBindPacksRoutine()
    {
        _isFetchingPacks = true;
        SetPackageButtonsInteractable(false);
        HideAllX2Tags();

        if (backendConfig == null)
        {
            Debug.LogWarning("[TopUpManager] BackendConfig is null; using fallback packageIds if configured.");
            _isFetchingPacks = false;
            ApplyFallbackInteractivity();
            _fetchPacksRoutine = null;
            yield break;
        }

        string endpoint = $"{backendConfig.backendUrl.TrimEnd('/')}/api/topuppack";
        using var req = UnityWebRequest.Get(endpoint);
        if (PlayerSession.IsLoggedIn)
            backendConfig.SetHeaders(req, PlayerSession.Token);
        else
            req.SetRequestHeader("Accept", "application/json");

        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogWarning($"[TopUpManager] Failed to fetch top-up packs: {req.error}");
            _isFetchingPacks = false;
            ApplyFallbackInteractivity();
            _fetchPacksRoutine = null;
            yield break;
        }

        string rawJson = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
        TopUpPackListWrapper wrapper = null;
        if (!string.IsNullOrWhiteSpace(rawJson))
        {
            try
            {
                wrapper = JsonUtility.FromJson<TopUpPackListWrapper>($"{{\"items\":{rawJson}}}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TopUpManager] Failed to parse /api/topuppack JSON: {ex.Message}");
            }
        }

        _boundPacks.Clear();
        if (wrapper?.items != null)
        {
            for (int i = 0; i < wrapper.items.Length; i++)
            {
                var p = wrapper.items[i];
                if (p != null && p.isAvailable && !string.IsNullOrEmpty(p.id))
                    _boundPacks.Add(p);
            }
        }

        _boundPacks.Sort((a, b) => a.priceVnd.CompareTo(b.priceVnd));

        if (enableX2Tags)
            yield return StartCoroutine(FetchX2BonusStatusRoutine());
        BindPacksToSlots();

        _isFetchingPacks = false;
        SetPackageButtonsInteractable(!_isCreatingOrder);
        _fetchPacksRoutine = null;
    }

    private void BindPacksToSlots()
    {
        if (packageButtons == null || packageButtons.Length == 0)
            return;

        for (int i = 0; i < packageButtons.Length; i++)
        {
            Button btn = packageButtons[i];
            if (btn == null) continue;

            if (i < _boundPacks.Count)
            {
                TopUpPackDto pack = _boundPacks[i];
                btn.gameObject.SetActive(true);
                BindButtonTexts(btn, pack);
                bool showX2 = IsPackEligibleForX2(pack);
                SetSlotX2TagVisible(i, btn, showX2);
            }
            else
            {
                SetSlotX2TagVisible(i, btn, false);
                btn.gameObject.SetActive(false);
            }
        }
    }

    private bool IsPackEligibleForX2(TopUpPackDto pack)
    {
        if (!enableX2Tags)
            return false;
        if (pack == null || pack.gemsAmount <= 0 || string.IsNullOrEmpty(pack.id))
            return false;
        if (!_x2EventActive || _x2AllPacksUsed)
            return false;
        return !_x2UsedPackIds.Contains(pack.id.Trim());
    }

    private void HideAllX2Tags()
    {
        if (packageButtons == null) return;
        for (int i = 0; i < packageButtons.Length; i++)
            SetSlotX2TagVisible(i, packageButtons[i], false);
    }

    private void SetSlotX2TagVisible(int slotIndex, Button btn, bool visible)
    {
        GameObject tagObj = ResolveSlotX2TagObject(slotIndex, btn);
        if (tagObj != null)
            tagObj.SetActive(visible);
    }

    private GameObject ResolveSlotX2TagObject(int slotIndex, Button btn)
    {
        if (packageX2Tags != null && slotIndex >= 0 && slotIndex < packageX2Tags.Length && packageX2Tags[slotIndex] != null)
            return packageX2Tags[slotIndex].gameObject;

        if (btn == null) return null;

        Transform root = btn.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child != null && child.name.StartsWith("Tagx2", StringComparison.OrdinalIgnoreCase))
                return child.gameObject;
        }
        return null;
    }

    private IEnumerator FetchX2BonusStatusRoutine()
    {
        _x2EventActive = false;
        _x2AllPacksUsed = false;
        _x2UsedPackIds.Clear();

        if (backendConfig == null || !PlayerSession.IsLoggedIn)
            yield break;

        string eventsUrl = $"{backendConfig.backendUrl.TrimEnd('/')}/api/events";
        using var evReq = UnityWebRequest.Get(eventsUrl);
        backendConfig.SetHeaders(evReq, PlayerSession.Token);
        yield return evReq.SendWebRequest();

        if (evReq.result != UnityWebRequest.Result.Success || evReq.downloadHandler == null)
            yield break;

        string json = evReq.downloadHandler.text;
        if (string.IsNullOrWhiteSpace(json))
            yield break;

        try
        {
            var overview = JsonUtility.FromJson<TopUpEventsOverviewDto>(json);
            if (overview?.events != null)
            {
                for (int i = 0; i < overview.events.Length; i++)
                {
                    var ev = overview.events[i];
                    if (ev == null || !string.Equals(ev.eventKey, "x2_first_topup", StringComparison.OrdinalIgnoreCase))
                        continue;

                    _x2EventActive = ev.isEnabled && !ev.isTimeExpired && ev.isVisible;
                    _x2AllPacksUsed = ev.x2FirstTopUpUsed;
                    if (ev.x2UsedPackIds != null)
                    {
                        for (int k = 0; k < ev.x2UsedPackIds.Length; k++)
                        {
                            string id = ev.x2UsedPackIds[k];
                            if (!string.IsNullOrWhiteSpace(id))
                                _x2UsedPackIds.Add(id.Trim());
                        }
                    }
                    break;
                }
            }

            // Keep MainMenu EventPanel ticker in sync if present
            var ticker = FindAnyObjectByType<EventBannerTicker>();
            if (ticker != null)
                ticker.ApplyEventsOverviewJson(json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[TopUpManager] Failed to parse /api/events for X2 tag state: {ex.Message}");
        }
    }

    private static void BindButtonTexts(Button btn, TopUpPackDto pack)
    {
        Transform amountTf = btn.transform.Find("Amount");
        Transform priceTf = btn.transform.Find("Price");

        TMP_Text amountText = amountTf != null ? amountTf.GetComponent<TMP_Text>() : null;
        TMP_Text priceText = priceTf != null ? priceTf.GetComponent<TMP_Text>() : null;

        if (amountText == null || priceText == null)
        {
            TMP_Text[] allTexts = btn.GetComponentsInChildren<TMP_Text>(true);
            if (amountText == null && allTexts.Length > 0)
                amountText = allTexts[0];
            if (priceText == null && allTexts.Length > 1)
                priceText = allTexts[1];
        }

        if (amountText != null)
            amountText.text = pack.gemsAmount.ToString();

        if (priceText != null)
            priceText.text = $"{pack.priceVnd}VND";
    }

    // ── Direct Checkout (POST /api/payment/create-order) ─────────────────────

    // Step 1 (Unity Direct Checkout): sends POST /api/payment/create-order with source=ingame return/cancel URLs,
    // records pending order state for focus-return reconciliation, and opens the PayOS checkoutUrl in the OS browser.
    private IEnumerator CreateOrderAndOpenCheckoutRoutine(string packId, TopUpPackDto selectedPack)
    {
        _isCreatingOrder = true;
        SetPackageButtonsInteractable(false);

        string baseUrl = GetTrimmedWebBaseUrl();
        string resolvedBase = string.IsNullOrEmpty(baseUrl)
            ? "https://pactkeeper-web.vercel.app"
            : baseUrl;
        string returnUrl = $"{resolvedBase}/payment/success?source=ingame";
        string cancelUrl = $"{resolvedBase}/payment/cancel?source=ingame";

        var payload = new CreateOrderRequestDto
        {
            packId = packId,
            returnUrl = returnUrl,
            cancelUrl = cancelUrl,
        };

        string json = JsonUtility.ToJson(payload);
        byte[] bodyRaw = Encoding.UTF8.GetBytes(json);

        string endpoint = $"{backendConfig.backendUrl.TrimEnd('/')}/api/payment/create-order";
        using var req = new UnityWebRequest(endpoint, "POST");
        req.uploadHandler = new UploadHandlerRaw(bodyRaw);
        req.downloadHandler = new DownloadHandlerBuffer();
        backendConfig.SetHeaders(req, PlayerSession.Token);
        req.SetRequestHeader("Content-Type", "application/json");

        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            string errDetail = req.downloadHandler != null ? req.downloadHandler.text : req.error;
            Debug.LogWarning($"[TopUpManager] create-order failed for pack '{packId}': {req.error} ({errDetail})");
            _isCreatingOrder = false;
            SetPackageButtonsInteractable(!_isFetchingPacks);
            yield break;
        }

        CreateOrderResponseDto resp = null;
        try
        {
            resp = JsonUtility.FromJson<CreateOrderResponseDto>(req.downloadHandler.text);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[TopUpManager] Failed to parse create-order response: {ex.Message}");
        }

        if (resp != null && !string.IsNullOrWhiteSpace(resp.checkoutUrl))
        {
            _pendingOrderCode = resp.orderCode;
            _pendingPackName = selectedPack != null && !string.IsNullOrEmpty(selectedPack.name)
                ? selectedPack.name
                : "Top-Up Pack";
            _pendingPackGems = selectedPack != null ? selectedPack.gemsAmount : 0;
            _gemsBeforeOrder = ReadCurrentGemsFromUI();
            _pendingBalanceRefresh = true;
            _nextOrderAllowedTime = Time.unscaledTime + OrderCooldownSeconds;
            OpenUrl(resp.checkoutUrl);

            // Keep buttons briefly disabled during cooldown to prevent accidental double-click duplicate orders
            yield return new WaitForSecondsRealtime(OrderCooldownSeconds);
        }
        else
        {
            Debug.LogWarning("[TopUpManager] create-order response did not include a valid checkoutUrl.");
        }

        _isCreatingOrder = false;
        SetPackageButtonsInteractable(!_isFetchingPacks);
    }

    // ── Payment Reconciliation, Gem Sync & Result UI Notification ────────────

    // Step 2 (Unity Return Reconciliation):
    // 1. Calls POST /api/payment/sync/{orderCode} to force PayOS status check if webhook hasn't arrived.
    // 2. Fetches GET /api/PlayerProfile to update the Main Menu / Top-Up gem UI.
    // 3. Refreshes X2 tags and shows the final Paid / Cancelled / Pending result dialog.
    private IEnumerator ReconcilePendingOrderAndNotifyRoutine()
    {
        string orderStatus = null;
        long orderCode = _pendingOrderCode;
        string packName = _pendingPackName;
        int packGems = _pendingPackGems;
        int gemsBefore = _gemsBeforeOrder;

        // 1. If we created a direct order from Unity, actively reconcile its PayOS status first
        if (orderCode > 0)
        {
            string syncEndpoint = $"{backendConfig.backendUrl.TrimEnd('/')}/api/payment/sync/{orderCode}";
            using var syncReq = new UnityWebRequest(syncEndpoint, "POST");
            syncReq.uploadHandler = new UploadHandlerRaw(Array.Empty<byte>());
            syncReq.downloadHandler = new DownloadHandlerBuffer();
            backendConfig.SetHeaders(syncReq, PlayerSession.Token);
            yield return syncReq.SendWebRequest();

            if (syncReq.result == UnityWebRequest.Result.Success && syncReq.downloadHandler != null)
            {
                try
                {
                    var syncResp = JsonUtility.FromJson<PaymentSyncResponseDto>(syncReq.downloadHandler.text);
                    orderStatus = syncResp?.status?.ToUpperInvariant();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[TopUpManager] Failed to parse payment sync response: {ex.Message}");
                }
            }
        }

        // 2. Always fetch fresh PlayerProfile to update Gem display on Main Menu & Top-Up Panel
        int updatedGems = -1;
        string profileEndpoint = $"{backendConfig.backendUrl.TrimEnd('/')}/api/PlayerProfile";
        using var profileReq = UnityWebRequest.Get(profileEndpoint);
        backendConfig.SetHeaders(profileReq, PlayerSession.Token);
        yield return profileReq.SendWebRequest();

        if (profileReq.result == UnityWebRequest.Result.Success && profileReq.downloadHandler != null)
        {
            try
            {
                var profile = JsonUtility.FromJson<PlayerProfileBalanceDto>(profileReq.downloadHandler.text);
                if (profile != null)
                {
                    updatedGems = profile.gems;
                    ApplyGemBalanceToUI(profile.gems);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TopUpManager] Failed to parse PlayerProfile during gem refresh: {ex.Message}");
            }
        }

        int gemDelta = (updatedGems >= 0 && gemsBefore >= 0) ? (updatedGems - gemsBefore) : 0;

        // 3. Present clear UI notification based on verified payment status
        if (orderStatus == "PAID" || (orderCode == 0 && gemDelta > 0))
        {
            int creditedGems = gemDelta > 0 ? gemDelta : packGems;
            ClearPendingOrderTracking();

            // Refresh X2 tag visibility immediately after confirmed purchase
            if (enableX2Tags)
                yield return StartCoroutine(FetchX2BonusStatusRoutine());
            BindPacksToSlots();

            string packLabel = !string.IsNullOrEmpty(packName) ? $" ({packName})" : string.Empty;
            string receivedLine = creditedGems > 0
                ? $"Payment confirmed{packLabel}! You received +{FormatGemsAmount(creditedGems)} Gems."
                : $"Payment confirmed{packLabel}! Rewards have been credited to your account.";
            string balanceLine = updatedGems >= 0
                ? $"\nCurrent Balance: {FormatGemsAmount(updatedGems)} Gems."
                : string.Empty;

            ShowPaymentResultNotification("Top-Up Successful!", receivedLine + balanceLine);
        }
        else if (orderStatus == "CANCELLED" || orderStatus == "EXPIRED")
        {
            ClearPendingOrderTracking();
            string packLabel = !string.IsNullOrEmpty(packName) ? $" for {packName}" : string.Empty;
            ShowPaymentResultNotification(
                "Payment Cancelled",
                $"Your transaction{packLabel} was cancelled or expired. No Gems were credited.");
        }
        else if (orderCode > 0 && orderStatus == "PENDING")
        {
            // Keep _pendingBalanceRefresh = true so returning again after finishing payment still triggers sync + success popup
            string packLabel = !string.IsNullOrEmpty(packName) ? $" for {packName}" : string.Empty;
            string expectedGems = packGems > 0 ? $" (+{FormatGemsAmount(packGems)} Gems)" : string.Empty;
            ShowPaymentResultNotification(
                "Payment Pending",
                $"Your order{packLabel}{expectedGems} is still awaiting PayOS confirmation. Complete payment in your browser and return to the game.");
        }
        else
        {
            // Generic portal visit without purchase, or transient network failure
            ClearPendingOrderTracking();
        }

        _refreshBalanceRoutine = null;
    }

    private void ClearPendingOrderTracking()
    {
        _pendingBalanceRefresh = false;
        _pendingOrderCode = 0;
        _pendingPackName = null;
        _pendingPackGems = 0;
        _gemsBeforeOrder = -1;
    }

    private void ShowPaymentResultNotification(string title, string message)
    {
        if (_resultDialog == null)
        {
            var prefab = Resources.Load<TutorialDialogBoxUI>(ResultDialogPrefabPath);
            if (prefab != null)
            {
                _resultDialog = Instantiate(prefab);
                _resultDialog.name = "TopUpPaymentResultDialog";
                _resultDialog.SetSortingOrder(980);
            }
        }

        if (_resultDialog != null)
        {
            _resultDialog.SetOnPanelClick(() => _resultDialog.Hide());
            _resultDialog.Show(title, message, DialogPosition.Center, showContinueHint: true);
        }
        else
        {
            Debug.Log($"[TopUpManager] {title}: {message}");
        }
    }

    private int ReadCurrentGemsFromUI()
    {
        TMP_Text source = ResolveMainMenuGemsText() ?? gemBalanceText;
        if (source == null || string.IsNullOrWhiteSpace(source.text))
            return -1;

        string digitsOnly = source.text.Replace(",", string.Empty).Replace(".", string.Empty).Trim();
        return int.TryParse(digitsOnly, out int parsed) ? parsed : -1;
    }

    private void ApplyGemBalanceToUI(int gems)
    {
        string formatted = gems.ToString();

        if (gemBalanceText != null)
            gemBalanceText.text = formatted;

        TMP_Text mainMenuText = ResolveMainMenuGemsText();
        if (mainMenuText != null)
            mainMenuText.text = formatted;
    }

    private void RefreshGemBalanceFromMainMenu()
    {
        if (gemBalanceText == null) return;

        TMP_Text mainMenuText = ResolveMainMenuGemsText();
        if (mainMenuText != null)
        {
            gemBalanceText.text = mainMenuText.text;
            return;
        }

        gemBalanceText.text = "—";
    }

    private TMP_Text ResolveMainMenuGemsText()
    {
        if (_mainMenuGemsText != null)
            return _mainMenuGemsText;

        var gemObj = GameObject.Find("Gem");
        if (gemObj != null)
            _mainMenuGemsText = gemObj.GetComponentInChildren<TMP_Text>();

        return _mainMenuGemsText;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private string ResolvePackId(int packageIndex)
    {
        if (packageIndex >= 0 && packageIndex < _boundPacks.Count && !string.IsNullOrEmpty(_boundPacks[packageIndex].id))
            return _boundPacks[packageIndex].id;

        if (packageIds != null && packageIndex >= 0 && packageIndex < packageIds.Length && !string.IsNullOrEmpty(packageIds[packageIndex]))
            return packageIds[packageIndex];

        return null;
    }

    private void ApplyFallbackInteractivity()
    {
        if (packageButtons == null) return;

        for (int i = 0; i < packageButtons.Length; i++)
        {
            if (packageButtons[i] == null) continue;
            bool hasId = !string.IsNullOrEmpty(ResolvePackId(i));
            packageButtons[i].interactable = hasId && !_isCreatingOrder;
        }
    }

    private void SetPackageButtonsInteractable(bool interactable)
    {
        if (packageButtons == null) return;

        for (int i = 0; i < packageButtons.Length; i++)
        {
            if (packageButtons[i] == null) continue;
            if (!interactable)
            {
                packageButtons[i].interactable = false;
            }
            else
            {
                bool hasId = !string.IsNullOrEmpty(ResolvePackId(i));
                packageButtons[i].interactable = hasId && packageButtons[i].gameObject.activeSelf;
            }
        }
    }

    private string GetTrimmedWebBaseUrl()
    {
        if (string.IsNullOrWhiteSpace(topUpWebUrl))
            return string.Empty;

        string trimmed = topUpWebUrl.Trim();
        int queryIdx = trimmed.IndexOf('?');
        if (queryIdx >= 0)
            trimmed = trimmed.Substring(0, queryIdx);

        trimmed = trimmed.TrimEnd('/');
        const string topUpPage = "/profile/topup";
        if (trimmed.EndsWith(topUpPage, StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed.Substring(0, trimmed.Length - topUpPage.Length);

        return trimmed.TrimEnd('/');
    }

    private static string FormatGemsAmount(int gems)
    {
        return gems.ToString("#,0", CultureInfo.InvariantCulture);
    }

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;

        Debug.Log("[TopUpManager] Opening browser URL.");
        Application.OpenURL(url);
    }

    // ── DTOs ─────────────────────────────────────────────────────────────────

    [Serializable]
    private class TopUpPackListWrapper
    {
        public TopUpPackDto[] items = null;
    }

    [Serializable]
    private class CreateOrderRequestDto
    {
        public string packId = null;
        public string returnUrl = null;
        public string cancelUrl = null;
    }

    [Serializable]
    private class CreateOrderResponseDto
    {
        public long orderCode = 0;
        public string checkoutUrl = null;
        public string status = null;
    }

    [Serializable]
    private class PlayerProfileBalanceDto
    {
        public int gems = 0;
    }

    [Serializable]
    private class PaymentSyncResponseDto
    {
        public string status = null;
        public string message = null;
    }

    [Serializable]
    private class TopUpEventItemDto
    {
        public string eventKey = null;
        public bool isEnabled = false;
        public bool isTimeExpired = false;
        public bool isVisible = false;
        public bool x2FirstTopUpUsed = false;
        public string[] x2UsedPackIds = null;
    }

    [Serializable]
    private class TopUpEventsOverviewDto
    {
        public TopUpEventItemDto[] events = null;
    }
}

public class TopUpPackageHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    const float Lift = 16f;
    const float Speed = 14f;

    RectTransform rect;
    Vector2 basePos;
    bool captured;
    bool hovered;

    void Awake()
    {
        rect = transform as RectTransform;
        CaptureBase();
    }

    void OnEnable()
    {
        hovered = false;
        if (rect != null && captured)
            rect.anchoredPosition = basePos;
    }

    void OnDisable()
    {
        hovered = false;
        if (rect != null && captured)
            rect.anchoredPosition = basePos;
    }

    void Update()
    {
        if (rect == null)
            return;
        if (!captured)
            CaptureBase();

        Vector2 target = hovered ? basePos + new Vector2(0f, Lift) : basePos;
        rect.anchoredPosition = Vector2.Lerp(rect.anchoredPosition, target, Mathf.Clamp01(Time.unscaledDeltaTime * Speed));
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovered = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovered = false;
    }

    void CaptureBase()
    {
        if (rect == null)
            return;
        basePos = rect.anchoredPosition;
        captured = true;
    }
}
