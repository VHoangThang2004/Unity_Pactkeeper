using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;

public class ShopTabManager : MonoBehaviour
{
    // ── DTOs ─────────────────────────────────────────────────────────────────

    [System.Serializable]
    public class RewardDto
    {
        public string type;         // "Unit" | "Weapon" | "Trinket" | "Gems"
        public int    definitionId;
        public int    classId;      // Unit only
        public int    amount;
    }

    [System.Serializable]
    public class PlayerShopItemDto
    {
        public string   id;
        public RewardDto reward;
        public int      rewardTier;
        public int      price;
        // JsonUtility does not support int? — use -1 as sentinel for "unlimited"
        public int      purchaseLimit       = -1;
        public int      purchasedCount;
        public int      remainingPurchases  = -1;

        // Helpers — treat -1 as "no limit"
        public bool HasPurchaseLimit        => purchaseLimit >= 0;
        public bool HasRemainingPurchases   => remainingPurchases >= 0;
    }

    [System.Serializable]
    public class PlayerShopDto
    {
        public string   id;
        public string   name;
        public string   description;
        public int      displayOrder;
        public PlayerShopItemDto[] items;
        public string   resetPeriod;    // "Lifetime" | "Daily" | "Weekly"
        public string   startDate;
        public string   expiryDate;
        public string   dailyStartTime;
        public string   dailyEndTime;
    }

    [System.Serializable]
    public class ShopPurchaseResponseDto
    {
        public bool     success;
        public RewardDto reward;
        public int      quantity;
        public int      gemsSpent;
        public int      gemsRemaining;
        // JsonUtility does not support int? — use -1 as sentinel for "no limit"
        public int      remainingPurchases  = -1;
        public bool     isDuplicate;
        public int      compensationGems;

        public bool HasRemainingPurchases => remainingPurchases >= 0;
    }

    [System.Serializable]
    private class ShopArrayWrapper { public PlayerShopDto[] items; }

    [System.Serializable]
    private class PurchaseRequestDto
    {
        public string shopId;
        public string shopItemId;
        public int    quantity;
    }

    [System.Serializable]
    private class ApiErrorDto
    {
        public string message;
        public string error;
        public string title;
    }

    // ── Inspector ─────────────────────────────────────────────────────────────

    [Header("Config")]
    [SerializeField] private BackendConfig config;

    [Header("Registries")]
    [SerializeField] private WeaponDefinitionRegistry  weaponRegistry;
    [SerializeField] private TrinketDefinitionRegistry trinketRegistry;
    [SerializeField] private ClassDefinitionRegistry   classRegistry;
    [SerializeField] private UnitPrefabRegistry        unitPrefabRegistry;

    [Tooltip("Default / gem icon.")]
    [SerializeField] private Sprite gemDefaultSprite;

    [Header("Root Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button     closeButton;

    const int MaxShopButtons = 4;

    [Header("Shop Tag")]
    [SerializeField] private Image  shopTag;
    [SerializeField] private Sprite standardTagSprite;
    [SerializeField] private Sprite limitedTagSprite;

    [Header("Left — Shop List")]
    [SerializeField] private Transform  shopListContainer;
    [SerializeField] private GameObject shopButtonPrefab;

    [Header("Center — Item Grid")]
    [SerializeField] private Transform  itemGridContainer;
    [SerializeField] private GameObject shopItemPrefab;
    [SerializeField] private GameObject itemEmptyState;

    [Header("Pagination — Item Grid")]
    [SerializeField] private int      itemsPerPage   = 8;
    [SerializeField] private Button   itemPrevButton;
    [SerializeField] private Button   itemNextButton;
    [SerializeField] private TMP_Text itemPageLabel;

    [Header("Bottom Bar")]
    [SerializeField] private TMP_Text   gemBalanceText;
    [SerializeField] private TMP_Text   mainMenuGemsText;
    [SerializeField] private TMP_Text   resetPeriodText;
    [SerializeField] private TMP_Text   shopDescriptionText;

    [Header("Confirm Popup")]
    [SerializeField] private GameObject confirmPopup;
    [SerializeField] private TMP_Text   confirmMessageText;  // "Buy Sharp Dagger for 160 💎?"
    [SerializeField] private Button     confirmYesButton;
    [SerializeField] private Button     confirmNoButton;

    [Header("Result Popup")]
    [SerializeField] private GameObject resultPopup;
    [SerializeField] private TMP_Text   resultMessageText;
    [SerializeField] private Button     resultOkButton;

    // ── Runtime ───────────────────────────────────────────────────────────────

    private readonly ScrollingText descriptionScroll = new ScrollingText();
    private GameObject outsideClick;
    private List<PlayerShopDto> allShops       = new();
    private readonly List<ShopListButton> shopButtons = new();
    private PlayerShopDto       selectedShop;
    private PlayerShopItemDto   selectedItem;
    private ShopItemEntry       selectedEntry;
    private int                 localGems      = 0;
    private int                 currentItemPage = 0;
    private GameObject          shopNoticeBanner;
    private TextMeshProUGUI     shopNoticeText;
    private CanvasGroup         shopNoticeGroup;
    private Coroutine           shopNoticeRoutine;

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    void Awake()
    {
        if (closeButton     != null) closeButton.onClick.AddListener(Close);
        if (confirmYesButton != null) confirmYesButton.onClick.AddListener(OnConfirmYes);
        if (confirmNoButton  != null) confirmNoButton.onClick.AddListener(OnConfirmNo);
        if (resultOkButton   != null) resultOkButton.onClick.AddListener(OnResultOk);
        if (itemPrevButton   != null) itemPrevButton.onClick.AddListener(ItemPrevPage);
        if (itemNextButton   != null) itemNextButton.onClick.AddListener(ItemNextPage);

        EnsureOutsideClick();
        StyleModalPopup(confirmPopup, confirmMessageText, "Confirm Purchase", confirmYesButton, confirmNoButton);
        StyleModalPopup(resultPopup, resultMessageText, "Purchase Result", resultOkButton, null);
        HidePanel();
        HidePopups();
    }

    void Update()
    {
        descriptionScroll.Tick();
    }

    void LateUpdate()
    {
        descriptionScroll.LateTick();
    }

    void OnDestroy()
    {
        if (closeButton     != null) closeButton.onClick.RemoveListener(Close);
        if (confirmYesButton != null) confirmYesButton.onClick.RemoveAllListeners();
        if (confirmNoButton  != null) confirmNoButton.onClick.RemoveAllListeners();
        if (resultOkButton   != null) resultOkButton.onClick.RemoveAllListeners();
        if (itemPrevButton   != null) itemPrevButton.onClick.RemoveListener(ItemPrevPage);
        if (itemNextButton   != null) itemNextButton.onClick.RemoveListener(ItemNextPage);
    }

    // ── Public API ────────────────────────────────────────────────────────────

    public void Configure(BackendConfig backendCfg, TMP_Text menuGemsText = null)
    {
        if (backendCfg != null)
            config = backendCfg;
        if (menuGemsText != null)
            mainMenuGemsText = menuGemsText;
    }

    public void Open()
    {
        weaponRegistry?.Init();
        trinketRegistry?.Init();
        classRegistry?.Init();
        unitPrefabRegistry?.Init();

        HidePopups();
        selectedShop  = null;
        selectedItem  = null;
        selectedEntry = null;

        SetOutsideClick(true);
        this.OpenPanel(panel);
        StartCoroutine(LoadShopsCoroutine());
    }

    public void Close()
    {
        SetOutsideClick(false);
        this.ClosePanel(panel);
        HidePopups();
        ClearShopList();
        ClearItemGrid();
    }

    // ── Called by ShopItemEntry ───────────────────────────────────────────────

    public void RequestPurchase(ShopItemEntry entry, PlayerShopItemDto item)
    {
        if (item == null || selectedShop == null)
            return;

        bool soldOut = item.HasPurchaseLimit && item.HasRemainingPurchases && item.remainingPurchases <= 0;
        if (soldOut)
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayUI(UISfxType.Error, 0.85f);
            NotifySoldOut(item);
            return;
        }

        selectedEntry = entry;
        selectedItem  = item;
        OnClickBuy();
    }

    public void NotifySoldOut(PlayerShopItemDto item)
    {
        string label = item != null ? FormatPurchaseLabel(item.reward) : "This item";
        ShowShopToast($"{label} is sold out (purchase limit reached).");
    }

    private void ShowShopToast(string message)
    {
        if (panel == null) return;

        if (shopNoticeBanner == null)
        {
            shopNoticeBanner = new GameObject("ShopNoticeToast", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(CanvasGroup));
            shopNoticeBanner.transform.SetParent(panel.transform, false);

            var rt = shopNoticeBanner.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot     = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 118f);
            rt.sizeDelta = new Vector2(620f, 52f);

            var bg = shopNoticeBanner.GetComponent<Image>();
            bg.color = new Color32(0x3D, 0x16, 0x16, 0xF5);
            bg.raycastTarget = false;

            var brd = shopNoticeBanner.GetComponent<Outline>();
            brd.effectColor = new Color32(0xE8, 0xB8, 0x58, 0xFF);
            brd.effectDistance = new Vector2(2f, -2f);

            shopNoticeGroup = shopNoticeBanner.GetComponent<CanvasGroup>();
            shopNoticeGroup.blocksRaycasts = false;
            shopNoticeGroup.interactable = false;

            var txtObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtObj.transform.SetParent(shopNoticeBanner.transform, false);
            var trt = txtObj.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(18f, 4f);
            trt.offsetMax = new Vector2(-18f, -4f);

            shopNoticeText = txtObj.GetComponent<TextMeshProUGUI>();
            shopNoticeText.font = TMP_Settings.defaultFontAsset;
            shopNoticeText.fontSize = 21f;
            shopNoticeText.fontStyle = FontStyles.Bold;
            shopNoticeText.color = new Color32(0xFF, 0xEE, 0xCC, 0xFF);
            shopNoticeText.alignment = TextAlignmentOptions.Center;
            shopNoticeText.raycastTarget = false;
        }

        shopNoticeText.text = message;
        shopNoticeBanner.transform.SetAsLastSibling();
        shopNoticeBanner.SetActive(true);

        if (shopNoticeRoutine != null)
            StopCoroutine(shopNoticeRoutine);
        shopNoticeRoutine = StartCoroutine(ShopToastFadeRoutine());
    }

    private IEnumerator ShopToastFadeRoutine()
    {
        shopNoticeGroup.alpha = 1f;
        float wait = 0f;
        while (wait < 1.9f)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }
        float fade = 0f;
        while (fade < 0.35f)
        {
            fade += Time.unscaledDeltaTime;
            shopNoticeGroup.alpha = 1f - Mathf.Clamp01(fade / 0.35f);
            yield return null;
        }
        shopNoticeGroup.alpha = 0f;
        if (shopNoticeBanner != null)
            shopNoticeBanner.SetActive(false);
        shopNoticeRoutine = null;
    }

    // ── Data loading ──────────────────────────────────────────────────────────

    IEnumerator LoadShopsCoroutine()
    {
        ClearShopList();
        ClearItemGrid();
        allShops.Clear();

        Transform gridHost = itemGridContainer != null && itemGridContainer.parent != null
            ? itemGridContainer.parent
            : (panel != null ? panel.transform : null);
        if (itemEmptyState != null) itemEmptyState.SetActive(false);
        // Single unified loading overlay inside the shop board (avoid overlapping a second loader on shopListContainer.parent)
        ComponentLoadingView.Show(gridHost, "Loading Shop");

        RefreshGemBalance();
        yield return StartCoroutine(FetchAuthoritativeGemBalance());

        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/shop/active");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[Shop] Failed to load shops: {req.error}");
            ComponentLoadingView.Hide(gridHost);
            if (itemEmptyState != null) itemEmptyState.SetActive(true);
            yield break;
        }

        var wrapper = JsonUtility.FromJson<ShopArrayWrapper>(
            "{\"items\":" + req.downloadHandler.text + "}");

        if (wrapper.items != null)
            allShops.AddRange(wrapper.items);

        allShops.Sort((a, b) => a.displayOrder.CompareTo(b.displayOrder));
        if (allShops.Count > MaxShopButtons)
            allShops.RemoveRange(MaxShopButtons, allShops.Count - MaxShopButtons);

        RenderShopList();

        // Auto-select first shop
        if (allShops.Count > 0)
            SelectShop(allShops[0], 0);

        ComponentLoadingView.Hide(gridHost);
    }

    // ── Shop List (Left Panel) ────────────────────────────────────────────────

    void RenderShopList()
    {
        ClearShopList();
        if (allShops.Count == 0 || shopButtonPrefab == null || shopListContainer == null)
            return;

        int count = Mathf.Min(MaxShopButtons, allShops.Count);
        for (int i = 0; i < count; i++)
        {
            int idx = i;
            var shop = allShops[i];
            var btnObj = Instantiate(shopButtonPrefab, shopListContainer);
            btnObj.SetActive(true);
            var view = btnObj.GetComponent<ShopListButton>();
            if (view == null)
                view = btnObj.AddComponent<ShopListButton>();
            view.Setup(shop, idx, () => SelectShop(allShops[idx], idx));
            shopButtons.Add(view);
        }
    }

    void SelectShop(PlayerShopDto shop, int index)
    {
        selectedShop = shop;
        selectedItem  = null;
        selectedEntry = null;

        for (int i = 0; i < shopButtons.Count; i++)
        {
            if (shopButtons[i] != null)
                shopButtons[i].SetSelected(i == index);
        }

        ApplyShopTag(shop);

        if (resetPeriodText != null)
        {
            resetPeriodText.text = string.IsNullOrEmpty(shop.resetPeriod) ? string.Empty : shop.resetPeriod;
            resetPeriodText.color = new Color32(0x2B, 0x1B, 0x12, 0xFF);
            resetPeriodText.fontStyle = FontStyles.Bold;
        }

        if (shopDescriptionText != null)
        {
            shopDescriptionText.color = new Color32(0x2B, 0x1B, 0x12, 0xFF);
            shopDescriptionText.fontStyle = FontStyles.Bold;
        }
        descriptionScroll.Play(shopDescriptionText, shop.description ?? string.Empty, 40f);

        currentItemPage = 0;
        RenderItemGrid(shop);
    }

    void ApplyShopTag(PlayerShopDto shop)
    {
        if (shopTag == null)
            return;

        bool limited = IsLimitedShop(shop);
        Sprite sprite = limited ? limitedTagSprite : standardTagSprite;
        if (sprite != null)
            shopTag.sprite = sprite;
        shopTag.enabled = sprite != null;
    }

    static bool IsLimitedShop(PlayerShopDto shop)
    {
        if (shop == null || string.IsNullOrEmpty(shop.resetPeriod))
            return false;
        return string.Equals(shop.resetPeriod, "Lifetime", System.StringComparison.OrdinalIgnoreCase);
    }

    // ── Item Grid (Center Panel) ──────────────────────────────────────────────

    void RenderItemGrid(PlayerShopDto shop)
    {
        ClearItemGrid();

        if (shop.items == null || shop.items.Length == 0)
        {
            if (itemEmptyState != null) itemEmptyState.SetActive(true);
            UpdateItemPageLabel(0, 0);
            return;
        }

        if (itemEmptyState != null) itemEmptyState.SetActive(false);

        int total      = shop.items.Length;
        int totalPages = Mathf.CeilToInt((float)total / itemsPerPage);
        currentItemPage = Mathf.Clamp(currentItemPage, 0, Mathf.Max(0, totalPages - 1));

        int startIndex = currentItemPage * itemsPerPage;
        int endIndex   = Mathf.Min(startIndex + itemsPerPage, total);

        for (int i = startIndex; i < endIndex; i++)
        {
            var obj   = Instantiate(shopItemPrefab, itemGridContainer);
            var entry = obj.GetComponent<ShopItemEntry>();
            entry?.Setup(shop.items[i], this);
        }

        UpdateItemPageLabel(currentItemPage + 1, totalPages);
    }

    void ItemPrevPage()
    {
        if (selectedShop == null || currentItemPage <= 0) return;
        currentItemPage--;
        selectedItem  = null;
        selectedEntry = null;
        RenderItemGrid(selectedShop);
    }

    void ItemNextPage()
    {
        if (selectedShop == null) return;
        int totalPages = Mathf.CeilToInt((float)selectedShop.items.Length / itemsPerPage);
        if (currentItemPage >= totalPages - 1) return;
        currentItemPage++;
        selectedItem  = null;
        selectedEntry = null;
        RenderItemGrid(selectedShop);
    }

    void UpdateItemPageLabel(int current, int total)
    {
        if (itemPageLabel  != null)
            itemPageLabel.text = total > 0 ? $"{current}/{total}" : string.Empty;
        if (itemPrevButton != null)
            itemPrevButton.interactable = current > 1;
        if (itemNextButton != null)
            itemNextButton.interactable = current < total;
    }

    // ── Buy Flow ──────────────────────────────────────────────────────────────

    /// <summary>Called by BuyButton OnClick() in Inspector.</summary>
    public void OnClickBuy()
    {
        if (selectedItem == null || selectedShop == null) return;

        string purchaseLabel = FormatPurchaseLabel(selectedItem.reward);
        if (confirmMessageText != null)
            confirmMessageText.text =
                $"Buy {purchaseLabel}\nfor {selectedItem.price} Gems?";

        if (confirmPopup != null)
        {
            confirmPopup.transform.SetAsLastSibling();
            confirmPopup.SetActive(true);
        }
    }

    void OnConfirmYes()
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Confirm);
        if (confirmPopup != null) confirmPopup.SetActive(false);
        if (selectedItem == null || selectedShop == null) return;
        StartCoroutine(PurchaseCoroutine(selectedShop.id, selectedItem));
    }

    void OnConfirmNo()
    {
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Cancel);
        if (confirmPopup != null) confirmPopup.SetActive(false);
    }

    IEnumerator PurchaseCoroutine(string shopId, PlayerShopItemDto item)
    {
        var requestBody = new PurchaseRequestDto
        {
            shopId     = shopId,
            shopItemId = item.id,
            quantity   = 1
        };

        string json = JsonUtility.ToJson(requestBody);
        using var req = new UnityWebRequest($"{config.backendUrl}/api/shop/purchase", "POST");
        req.uploadHandler   = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        config.SetHeaders(req, PlayerSession.Token);

        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            string rawBody = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            Debug.LogError($"[Shop] Purchase failed ({req.responseCode}): {req.error} | Body: {rawBody}");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Error);
            string friendlyReason = ExtractFriendlyErrorMessage(req, rawBody);
            ShowResult($"Purchase failed.\n{friendlyReason}");
            yield break;
        }

        var response = JsonUtility.FromJson<ShopPurchaseResponseDto>(req.downloadHandler.text);

        if (response == null || !response.success)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.Error);
            ShowResult("Purchase failed.\nUnable to complete purchase. Please try again.");
            yield break;
        }

        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.RewardClaim);

        // ── Update local & MainMenu gem state ──────────────────────────────
        ApplyGemBalance(response.gemsRemaining);

        // Update remaining on the item
        item.remainingPurchases = response.remainingPurchases;
        item.purchasedCount++;

        if (selectedEntry != null)
            selectedEntry.RefreshLimit(response.remainingPurchases);

        // ── Build result message (ASCII-safe — avoids missing glyph box in RobotoSlab SDF) ──
        string itemName = GetRewardName(response.reward);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"<color=#6EE7A8><b>Purchased:</b></color> {itemName}");
        sb.AppendLine($"Gems spent: <color=#FFD966>{response.gemsSpent}</color>");
        sb.AppendLine($"Gems remaining: <color=#74C0FC>{response.gemsRemaining}</color>");

        if (response.isDuplicate && response.compensationGems > 0)
            sb.AppendLine($"<color=#B8D4F5>(Duplicate - received +{response.compensationGems} gem refund)</color>");

        if (response.HasRemainingPurchases)
            sb.AppendLine($"Purchases remaining: {response.remainingPurchases}");

        ShowResult(sb.ToString().TrimEnd());
    }

    // ── Result popup ──────────────────────────────────────────────────────────

    void ShowResult(string message)
    {
        if (resultMessageText != null) resultMessageText.text = message;
        if (resultPopup       != null)
        {
            resultPopup.transform.SetAsLastSibling();
            resultPopup.SetActive(true);
        }
    }

    private static string ExtractFriendlyErrorMessage(UnityWebRequest req, string rawBody)
    {
        if (!string.IsNullOrWhiteSpace(rawBody))
        {
            string trimmed = rawBody.Trim();
            if (trimmed.StartsWith("{"))
            {
                try
                {
                    var err = JsonUtility.FromJson<ApiErrorDto>(trimmed);
                    if (err != null)
                    {
                        if (!string.IsNullOrWhiteSpace(err.message)) return err.message.Trim();
                        if (!string.IsNullOrWhiteSpace(err.error))   return err.error.Trim();
                        if (!string.IsNullOrWhiteSpace(err.title))   return err.title.Trim();
                    }
                }
                catch { }
            }
            else if (!trimmed.StartsWith("<") && trimmed.Length <= 180)
            {
                return trimmed.Trim('"');
            }
        }

        if (req.result == UnityWebRequest.Result.ConnectionError)
            return "Unable to connect to the server. Please check your connection.";
        if (req.responseCode == 401 || req.responseCode == 403)
            return "Session expired. Please sign in again.";

        return "Unable to complete purchase. Please try again.";
    }

    void OnResultOk()
    {
        if (resultPopup != null) resultPopup.SetActive(false);
    }

    // ── Public helpers used by ShopItemEntry ──────────────────────────────────

    public Sprite GemIconSprite => gemDefaultSprite;

    public TooltipData BuildItemTooltip(PlayerShopItemDto item)
    {
        return EquipmentTooltipBuilder.BuildShopItemTooltip(
            this, item, localGems, weaponRegistry, trinketRegistry, unitPrefabRegistry);
    }

    public string FormatPurchaseLabel(RewardDto reward)
    {
        if (reward == null) return "this item";
        if (string.IsNullOrEmpty(reward.type) || reward.type == "Gems")
            return $"Gems x{reward.amount}";

        string name = GetRewardName(reward);
        return reward.amount > 1 ? $"{name} x{reward.amount}" : name;
    }

    public string GetRewardShortSubtitle(RewardDto reward)
    {
        if (reward == null) return string.Empty;

        switch (reward.type)
        {
            case "Weapon":
            {
                var wDef = weaponRegistry?.GetDefinition(reward.definitionId);
                string statSummary = FormatShortStatSummary(wDef?.statModifiers);
                if (!string.IsNullOrEmpty(statSummary)) return statSummary;
                string cls = wDef != null ? CombatTooltipBuilder.GetClassNameById(wDef.classId) : null;
                return !string.IsNullOrEmpty(cls) ? $"{cls} Weapon" : "Combat Weapon";
            }
            case "Trinket":
            {
                var tDef = trinketRegistry?.GetDefinition(reward.definitionId);
                string statSummary = FormatShortStatSummary(tDef?.statModifiers);
                if (!string.IsNullOrEmpty(statSummary)) return statSummary;
                return "Tactical Trinket";
            }
            case "Unit":
            {
                string cls = CombatTooltipBuilder.GetClassNameById(reward.classId);
                return !string.IsNullOrEmpty(cls) ? $"{cls} Unit" : "Playable Unit";
            }
            default:
                return "Currency Bundle";
        }
    }

    private static string FormatShortStatSummary(EquipmentStatModifiersDto mods)
    {
        if (mods == null) return string.Empty;
        var parts = new List<string>(2);
        if (mods.maxHP != 0)            parts.Add($"{(mods.maxHP > 0 ? "+" : "")}{mods.maxHP} HP");
        if (mods.speed != 0)            parts.Add($"{(mods.speed > 0 ? "+" : "")}{mods.speed} SPD");
        if (mods.maxSkillPoint != 0)    parts.Add($"{(mods.maxSkillPoint > 0 ? "+" : "")}{mods.maxSkillPoint} SP");
        if (mods.damageMultiplier != 0) parts.Add($"{(mods.damageMultiplier > 0 ? "+" : "")}{mods.damageMultiplier}% DMG");
        if (mods.damageReduction != 0)  parts.Add($"{(mods.damageReduction > 0 ? "+" : "")}{mods.damageReduction}% DEF");
        if (parts.Count == 0) return string.Empty;
        return parts.Count <= 2 ? string.Join(" | ", parts) : $"{parts[0]} | {parts[1]}";
    }

    private void StyleModalPopup(GameObject popup, TMP_Text messageText, string title, Button primaryBtn, Button secondaryBtn)
    {
        if (popup == null) return;

        bool isResultModal = secondaryBtn == null;
        var popupRt = popup.GetComponent<RectTransform>();
        if (popupRt != null)
        {
            // ConfirmPopup / ResultPopup in 3_MainMenu used stretched anchors (0,0)-(1,1) with negative sizeDelta;
            // switch explicitly to centered anchors before setting explicit pixel size so the modal never overflows fullscreen!
            popupRt.anchorMin = new Vector2(0.5f, 0.5f);
            popupRt.anchorMax = new Vector2(0.5f, 0.5f);
            popupRt.pivot     = new Vector2(0.5f, 0.5f);
            popupRt.localScale = Vector3.one;
            popupRt.anchoredPosition = Vector2.zero;
            popupRt.sizeDelta = new Vector2(isResultModal ? 640f : 560f, isResultModal ? 390f : 310f);
        }

        // Apply bespoke 9-sliced Dark Fantasy Medieval Oak & Brass frame sprite
        var popupImg = popup.GetComponent<Image>();
        if (popupImg != null)
            PactkeeperUISpriteKit.ApplyModalFrame(popupImg, 2.2f);

        // Add subtle dark modal scrim behind the centered popup dialog
        Transform existingScrim = popup.transform.Find("ModalScrim");
        if (existingScrim == null)
        {
            var scrim = new GameObject("ModalScrim", typeof(RectTransform), typeof(Image));
            scrim.transform.SetParent(popup.transform, false);
            scrim.transform.SetAsFirstSibling();
            var scrimRt = scrim.GetComponent<RectTransform>();
            scrimRt.anchorMin = new Vector2(0.5f, 0.5f);
            scrimRt.anchorMax = new Vector2(0.5f, 0.5f);
            scrimRt.pivot     = new Vector2(0.5f, 0.5f);
            scrimRt.anchoredPosition = Vector2.zero;
            scrimRt.sizeDelta = new Vector2(2600f, 1600f);
            var scrimImg = scrim.GetComponent<Image>();
            scrimImg.color = new Color32(0x0B, 0x08, 0x06, 0xB8);
            scrimImg.raycastTarget = true;
        }

        // Add clean medieval title inside top safe margin (below ornate oak top rail)
        if (popup.transform.Find("ModalTitleText") == null)
        {
            var titleObj = new GameObject("ModalTitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleObj.transform.SetParent(popup.transform, false);
            var titleRt = titleObj.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot     = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -34f);
            titleRt.sizeDelta = new Vector2(-84f, 40f);

            var titleTmp = titleObj.GetComponent<TextMeshProUGUI>();
            titleTmp.text = title;
            titleTmp.fontSize = 27f;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.alignment = TextAlignmentOptions.Center;
            titleTmp.color = new Color32(0xFF, 0xD9, 0x66, 0xFF);
            titleTmp.raycastTarget = false;
            titleTmp.font = TMP_Settings.defaultFontAsset != null
                ? TMP_Settings.defaultFontAsset
                : (messageText != null ? messageText.font : null);
        }

        // Lock message strictly in middle safe zone so it NEVER collides with Title or OK/Yes/No buttons
        if (messageText != null)
        {
            if (TMP_Settings.defaultFontAsset != null)
                messageText.font = TMP_Settings.defaultFontAsset;
            messageText.color = new Color32(0xFA, 0xF3, 0xE3, 0xFF);
            messageText.alignment = TextAlignmentOptions.Center;
            messageText.textWrappingMode = TextWrappingModes.Normal;
            messageText.overflowMode = TextOverflowModes.Overflow;
            messageText.enableAutoSizing = true;
            messageText.fontSizeMin = 17f;
            messageText.fontSizeMax = isResultModal ? 22f : 26f;

            var msgRt = messageText.rectTransform;
            msgRt.anchorMin = Vector2.zero;
            msgRt.anchorMax = Vector2.one;
            msgRt.pivot     = new Vector2(0.5f, 0.5f);
            msgRt.offsetMin = new Vector2(58f, 112f);  // generous bottom clearance above buttons
            msgRt.offsetMax = new Vector2(-58f, -86f); // generous top clearance below title
        }

        // Pin action buttons cleanly along the bottom safe rail inside the modal frame
        if (primaryBtn != null)
        {
            var brt = primaryBtn.GetComponent<RectTransform>();
            if (brt != null)
            {
                brt.anchorMin = new Vector2(0.5f, 0f);
                brt.anchorMax = new Vector2(0.5f, 0f);
                brt.pivot     = new Vector2(0.5f, 0f);
                brt.localScale = Vector3.one;
                brt.anchoredPosition = new Vector2(secondaryBtn != null ? -105f : 0f, 38f);
                brt.sizeDelta = new Vector2(170f, 52f);
            }
        }
        if (secondaryBtn != null)
        {
            var srt = secondaryBtn.GetComponent<RectTransform>();
            if (srt != null)
            {
                srt.anchorMin = new Vector2(0.5f, 0f);
                srt.anchorMax = new Vector2(0.5f, 0f);
                srt.pivot     = new Vector2(0.5f, 0f);
                srt.localScale = Vector3.one;
                srt.anchoredPosition = new Vector2(105f, 38f);
                srt.sizeDelta = new Vector2(170f, 52f);
            }
        }

        StyleModalButtonText(primaryBtn, new Color32(0xFA, 0xF3, 0xE3, 0xFF));
        StyleModalButtonText(secondaryBtn, new Color32(0xFA, 0xF3, 0xE3, 0xFF));
    }

    private static void StyleModalButtonText(Button btn, Color color)
    {
        if (btn == null) return;
        var tmp = btn.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
        {
            tmp.color = color;
            tmp.fontStyle = FontStyles.Bold;
        }
    }

    public string GetRewardName(RewardDto reward)
    {
        if (reward == null) return string.Empty;
        switch (reward.type)
        {
            case "Weapon":
                var wDef = weaponRegistry?.GetDefinition(reward.definitionId);
                if (wDef != null && !string.IsNullOrEmpty(wDef.name)) return wDef.name;
                return "Weapon";
            case "Trinket":
                var tDef = trinketRegistry?.GetDefinition(reward.definitionId);
                if (tDef != null && !string.IsNullOrEmpty(tDef.name)) return tDef.name;
                return "Trinket";
            case "Unit":
                string uName = unitPrefabRegistry?.GetName(reward.definitionId);
                if (!string.IsNullOrEmpty(uName)) return uName;
                return "Unit";
            default:
                return $"Gems x{reward.amount}";
        }
    }

    public void ApplyRewardVisuals(RewardDto reward, Image iconImg, Image frameImg)
    {
        if (frameImg != null) frameImg.gameObject.SetActive(false);

        if (reward == null)
        {
            if (iconImg != null) iconImg.sprite = gemDefaultSprite;
            return;
        }

        switch (reward.type)
        {
            case "Weapon":
                if (iconImg != null)
                    iconImg.sprite = weaponRegistry?.GetIcon(reward.definitionId) ?? gemDefaultSprite;
                break;

            case "Trinket":
                if (iconImg != null)
                    iconImg.sprite = trinketRegistry?.GetIcon(reward.definitionId) ?? gemDefaultSprite;
                break;

            case "Unit":
                Sprite bodySprite = null;
                if (unitPrefabRegistry != null)
                {
                    var prefab = unitPrefabRegistry.Get(reward.definitionId);
                    bodySprite = prefab?.GetComponent<ClientUnit>()?.unitImg;
                }
                if (iconImg != null)
                    iconImg.sprite = bodySprite != null ? bodySprite : gemDefaultSprite;

                if (frameImg != null && classRegistry != null)
                {
                    var frameSprite = classRegistry.GetFullFrame(reward.classId)
                                   ?? classRegistry.GetHalfFrame(reward.classId);
                    if (frameSprite != null)
                    {
                        frameImg.sprite = frameSprite;
                        frameImg.gameObject.SetActive(true);
                    }
                }
                break;

            default: // Gems
                if (iconImg != null) iconImg.sprite = gemDefaultSprite;
                break;
        }
    }

    // ── Bottom bar helpers ────────────────────────────────────────────────────

    TMP_Text ResolveMainMenuGemsText()
    {
        if (mainMenuGemsText != null)
            return mainMenuGemsText;

        var gemObj = GameObject.Find("Gem");
        if (gemObj != null)
            mainMenuGemsText = gemObj.GetComponentInChildren<TMP_Text>();

        return mainMenuGemsText;
    }

    void ApplyGemBalance(int gems)
    {
        localGems = Mathf.Max(0, gems);
        string formatted = localGems.ToString();

        if (gemBalanceText != null)
            gemBalanceText.text = formatted;

        var menuTmp = ResolveMainMenuGemsText();
        if (menuTmp != null)
            menuTmp.text = formatted;
    }

    void RefreshGemBalance()
    {
        var menuTmp = ResolveMainMenuGemsText();
        if (menuTmp != null && int.TryParse(
            System.Text.RegularExpressions.Regex.Replace(menuTmp.text, "[^0-9]", ""),
            out int parsed))
        {
            localGems = parsed;
        }

        if (gemBalanceText != null)
            gemBalanceText.text = localGems.ToString();
    }

    IEnumerator FetchAuthoritativeGemBalance()
    {
        if (config == null || string.IsNullOrEmpty(PlayerSession.Token))
            yield break;

        using var req = UnityWebRequest.Get($"{config.backendUrl}/api/PlayerProfile");
        config.SetHeaders(req, PlayerSession.Token);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
            yield break;

        var profile = JsonUtility.FromJson<ShopProfileBalanceDto>(req.downloadHandler.text);
        if (profile != null)
            ApplyGemBalance(profile.gems);
    }

    [System.Serializable]
    private class ShopProfileBalanceDto
    {
        public int gems;
    }

    // ── UI helpers ────────────────────────────────────────────────────────────

    void HidePanel()        { this.HidePanelImmediate(panel); }

    void EnsureOutsideClick()
    {
        if (outsideClick != null || panel == null || panel.transform.parent == null)
            return;

        outsideClick = new GameObject("ShopOutsideClick", typeof(RectTransform));
        outsideClick.transform.SetParent(panel.transform.parent, false);

        RectTransform rect = outsideClick.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = outsideClick.AddComponent<Image>();
        // Transparent click-to-close catcher; PanelAnimator renders the unified smooth-fading dark scrim behind ShopPanel
        image.color = new Color(0f, 0f, 0f, 0f);

        Button button = outsideClick.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(Close);

        CanvasGroup group = outsideClick.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        outsideClick.transform.SetSiblingIndex(panel.transform.GetSiblingIndex());
        outsideClick.SetActive(false);
    }

    void SetOutsideClick(bool open)
    {
        if (outsideClick == null || panel == null)
            return;

        outsideClick.SetActive(open);
        if (open)
        {
            // Place translucent dark scrim right behind the Shop modal, covering the Main Menu cleanly
            outsideClick.transform.SetAsLastSibling();
            panel.transform.SetAsLastSibling();
        }

        CanvasGroup group = outsideClick.GetComponent<CanvasGroup>();
        if (group == null)
            return;
        group.alpha = open ? 1f : 0f;
        group.blocksRaycasts = open;
        group.interactable = open;
    }
    void HidePopups()
    {
        if (confirmPopup != null) confirmPopup.SetActive(false);
        if (resultPopup  != null) resultPopup.SetActive(false);
    }
    void ClearShopList()
    {
        shopButtons.Clear();
        if (shopListContainer == null)
            return;
        for (int i = shopListContainer.childCount - 1; i >= 0; i--)
            Destroy(shopListContainer.GetChild(i).gameObject);
    }

    void ClearItemGrid()
    {
        if (itemGridContainer == null)
            return;
        for (int i = itemGridContainer.childCount - 1; i >= 0; i--)
            Destroy(itemGridContainer.GetChild(i).gameObject);
    }
}
