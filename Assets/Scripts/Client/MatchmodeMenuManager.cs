using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Match mode selection popup — hiện khi player bấm BATTLE.
/// Hover nhích thẻ xuống. Bấm thẻ lần đầu chỉ chọn và hiện nút tương ứng.
/// Bấm lại thẻ đó, hoặc bấm nút Random / Ranked / Invite, mới vào trận.
/// </summary>
public class MatchmodeMenuManager : MonoBehaviour
{
    enum Mode { None, Random, Ranked, Invite }

    struct CardState
    {
        public RectTransform rect;
        public Graphic graphic;
        public Button button;
        public UnityAction clickAction;
        public float restY;
        public Vector4 basePadding;
    }

    sealed class CardHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action onEnter;
        public Action onExit;

        public void OnPointerEnter(PointerEventData eventData) => onEnter?.Invoke();
        public void OnPointerExit(PointerEventData eventData) => onExit?.Invoke();
    }

    [Header("Panels")]
    [SerializeField] private GameObject rootPanel;
    [SerializeField] private GameObject innerPanel;

    [Header("Mode Buttons")]
    [SerializeField] private Button randomButton;
    [SerializeField] private Button rankedButton;
    [SerializeField] private Button challengeButton;
    [SerializeField] private Button inviteButton;
    [SerializeField] private Button closeButton;

    [Header("Mode Cards")]
    [SerializeField] private RectTransform randomCard;
    [SerializeField] private RectTransform rankedCard;
    [SerializeField] private RectTransform inviteCard;
    [SerializeField] private Image randomGlowingFrame;
    [SerializeField] private Image rankedFrameImage;
    [SerializeField] private Sprite rankedSelectedFrame;
    [SerializeField] private Image inviteGlowingFrame;
    [SerializeField] private float hoverLift = 28f;

    [Header("References (để trống nếu tự tìm trong scene)")]
    [SerializeField] private MatchmakingManager matchmakingManager;
    [SerializeField] private FriendTabManager   friendTabManager;

    readonly CardState[] cards = new CardState[3];
    Mode selected;
    GameObject outsideClick;
    Sprite rankedNormalFrame;
    bool initialized;
    bool opening;

    void Awake()
    {
        InitializeIfNeeded();
        if (!opening)
            HidePanel();
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (Application.isPlaying || !gameObject.scene.IsValid())
            return;

        if (matchmakingManager == null)
            matchmakingManager = GetComponent<MatchmakingManager>();
        if (matchmakingManager == null)
            matchmakingManager = FindAnyObjectByType<MatchmakingManager>();

        if (friendTabManager == null)
            friendTabManager = GetComponent<FriendTabManager>();
        if (friendTabManager == null)
            friendTabManager = FindAnyObjectByType<FriendTabManager>();

        if (randomGlowingFrame == null && randomCard != null)
            randomGlowingFrame = FindChildImage(randomCard, "GlowingFrame");
        if (inviteGlowingFrame == null && inviteCard != null)
            inviteGlowingFrame = FindChildImage(inviteCard, "GlowingFrame");
    }
#endif

    void InitializeIfNeeded()
    {
        if (initialized)
            return;
        initialized = true;

        if (matchmakingManager == null)
            matchmakingManager = GetComponent<MatchmakingManager>();
        if (matchmakingManager == null)
            matchmakingManager = FindAnyObjectByType<MatchmakingManager>();

        if (friendTabManager == null)
            friendTabManager = GetComponent<FriendTabManager>();
        if (friendTabManager == null)
            friendTabManager = FindAnyObjectByType<FriendTabManager>();

        if (randomGlowingFrame == null && randomCard != null)
            randomGlowingFrame = FindChildImage(randomCard, "GlowingFrame");
        if (inviteGlowingFrame == null && inviteCard != null)
            inviteGlowingFrame = FindChildImage(inviteCard, "GlowingFrame");

        if (randomButton    != null) randomButton.onClick.AddListener(OnRandomClicked);
        if (rankedButton    != null) rankedButton.onClick.AddListener(OnRankedClicked);
        if (challengeButton != null) challengeButton.onClick.AddListener(OnChallengeClicked);
        if (inviteButton    != null) inviteButton.onClick.AddListener(OnInviteClicked);
        if (closeButton     != null) closeButton.onClick.AddListener(Close);

        rankedNormalFrame = rankedFrameImage != null ? rankedFrameImage.sprite : null;

        BindCard(0, randomCard, Mode.Random);
        BindCard(1, rankedCard, Mode.Ranked);
        BindCard(2, inviteCard, Mode.Invite);
        EnsureOutsideClick();
        ClearSelection();
    }

    void OnDestroy()
    {
        if (randomButton    != null) randomButton.onClick.RemoveListener(OnRandomClicked);
        if (rankedButton    != null) rankedButton.onClick.RemoveListener(OnRankedClicked);
        if (challengeButton != null) challengeButton.onClick.RemoveListener(OnChallengeClicked);
        if (inviteButton    != null) inviteButton.onClick.RemoveListener(OnInviteClicked);
        if (closeButton     != null) closeButton.onClick.RemoveListener(Close);

        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i].button != null && cards[i].clickAction != null)
                cards[i].button.onClick.RemoveListener(cards[i].clickAction);
        }
    }

    public void Open()
    {
        opening = true;
        if (rootPanel != null && !rootPanel.activeSelf)
            rootPanel.SetActive(true);
        InitializeIfNeeded();
        opening = false;

        ResetCardPositions();
        ClearSelection();
        this.OpenPanel(rootPanel);
        SetOutsideClick(true);
    }

    public void Close()
    {
        SetOutsideClick(false);
        ResetCardPositions();
        ClearSelection();
        this.ClosePanel(rootPanel);
    }

    void HidePanel()
    {
        SetOutsideClick(false);
        ResetCardPositions();
        this.HidePanelImmediate(rootPanel);
    }

    static Image FindChildImage(RectTransform parent, string childName)
    {
        Transform child = parent.Find(childName);
        if (child != null)
            return child.GetComponent<Image>();

        foreach (Image img in parent.GetComponentsInChildren<Image>(true))
        {
            if (img.gameObject != parent.gameObject && img.gameObject.name == childName)
                return img;
        }
        return null;
    }

    void BindCard(int index, RectTransform card, Mode mode)
    {
        if (card == null)
            return;

        Graphic cardGraphic = card.GetComponent<Graphic>();
        if (cardGraphic != null)
            cardGraphic.raycastTarget = true;

        foreach (Graphic graphic in card.GetComponentsInChildren<Graphic>(true))
        {
            if (graphic.gameObject != card.gameObject)
                graphic.raycastTarget = false;
        }

        EventTrigger legacyTrigger = card.GetComponent<EventTrigger>();
        if (legacyTrigger != null)
        {
            legacyTrigger.triggers.Clear();
            legacyTrigger.enabled = false;
        }

        Button cardButton = card.GetComponent<Button>();
        if (cardButton == null)
        {
            cardButton = card.gameObject.AddComponent<Button>();
            cardButton.transition = Selectable.Transition.None;
            cardButton.targetGraphic = cardGraphic;
        }

        UnityAction clickAction = () => OnCardClicked(mode);
        cardButton.onClick.AddListener(clickAction);

        cards[index] = new CardState
        {
            rect = card,
            graphic = cardGraphic,
            button = cardButton,
            clickAction = clickAction,
            restY = card.anchoredPosition.y,
            basePadding = cardGraphic != null ? cardGraphic.raycastPadding : Vector4.zero
        };

        CardHoverRelay hover = card.GetComponent<CardHoverRelay>();
        if (hover == null)
            hover = card.gameObject.AddComponent<CardHoverRelay>();

        hover.onEnter = () => SetCardHovered(index, true);
        hover.onExit  = () => SetCardHovered(index, false);
    }

    void SetCardHovered(int index, bool hovered)
    {
        CardState state = cards[index];
        if (state.rect == null)
            return;

        float offset = Mathf.Abs(hoverLift);
        Vector2 position = state.rect.anchoredPosition;
        position.y = hovered ? state.restY - offset : state.restY;
        state.rect.anchoredPosition = position;

        if (state.graphic != null)
        {
            state.graphic.raycastPadding = hovered
                ? new Vector4(state.basePadding.x, state.basePadding.y, state.basePadding.z, state.basePadding.w - offset)
                : state.basePadding;
        }
    }

    void ResetCardPositions()
    {
        for (int i = 0; i < cards.Length; i++)
            SetCardHovered(i, false);
    }

    void OnCardClicked(Mode mode)
    {
        if (selected == mode)
        {
            StartSelected();
            return;
        }

        selected = mode;
        ApplyFrames();
        ShowSelectedButton();
    }

    void StartSelected()
    {
        switch (selected)
        {
            case Mode.Random: OnRandomClicked(); break;
            case Mode.Ranked: OnRankedClicked(); break;
            case Mode.Invite: OnInviteClicked(); break;
        }
    }

    void ClearSelection()
    {
        selected = Mode.None;
        ApplyFrames();
        if (randomButton != null) randomButton.gameObject.SetActive(false);
        if (rankedButton != null) rankedButton.gameObject.SetActive(false);
        if (inviteButton != null) inviteButton.gameObject.SetActive(false);
    }

    void ShowSelectedButton()
    {
        if (randomButton != null) randomButton.gameObject.SetActive(selected == Mode.Random);
        if (rankedButton != null) rankedButton.gameObject.SetActive(selected == Mode.Ranked);
        if (inviteButton != null) inviteButton.gameObject.SetActive(selected == Mode.Invite);
    }

    void ApplyFrames()
    {
        SetGlowingFrame(randomGlowingFrame, selected == Mode.Random);
        SetSpriteFrame(rankedFrameImage, rankedNormalFrame, rankedSelectedFrame, selected == Mode.Ranked);
        SetGlowingFrame(inviteGlowingFrame, selected == Mode.Invite);
    }

    static void SetGlowingFrame(Image glowingFrame, bool isSelected)
    {
        if (glowingFrame == null)
            return;

        glowingFrame.raycastTarget = false;
        glowingFrame.enabled = isSelected;
        if (glowingFrame.gameObject.activeSelf != isSelected)
            glowingFrame.gameObject.SetActive(isSelected);
    }

    static void SetSpriteFrame(Image image, Sprite normal, Sprite selectedSprite, bool isSelected)
    {
        if (image == null)
            return;
        if (isSelected && selectedSprite != null)
            image.sprite = selectedSprite;
        else if (normal != null)
            image.sprite = normal;
    }

    void EnsureOutsideClick()
    {
        if (rootPanel != null)
        {
            // Các nền trong suốt của rootPanel / innerPanel không được chặn click,
            // nếu không lớp "bấm ra ngoài" phía sau sẽ không nhận được click.
            Graphic rootGraphic = rootPanel.GetComponent<Graphic>();
            if (rootGraphic != null)
                rootGraphic.raycastTarget = false;
        }
        if (innerPanel != null)
        {
            Graphic innerGraphic = innerPanel.GetComponent<Graphic>();
            if (innerGraphic != null)
                innerGraphic.raycastTarget = false;
        }

        if (outsideClick != null || rootPanel == null)
            return;

        Transform parent = rootPanel.transform.parent != null ? rootPanel.transform.parent : rootPanel.transform;
        outsideClick = new GameObject("MatchmodeOutsideClick", typeof(RectTransform));
        outsideClick.transform.SetParent(parent, false);

        RectTransform rect = outsideClick.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = outsideClick.AddComponent<Image>();
        Texture2D tex = Texture2D.whiteTexture;
        image.sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        image.color = new Color(0f, 0f, 0f, 0f);

        Button button = outsideClick.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(Close);

        CanvasGroup group = outsideClick.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
        PlaceOutsideClickBehindPanel();
    }

    // Luôn đặt lớp bấm-ra-ngoài NGAY SAU LƯNG rootPanel (không bao giờ đè lên trên).
    void PlaceOutsideClickBehindPanel()
    {
        if (outsideClick == null || rootPanel == null)
            return;

        int rootIndex = rootPanel.transform.GetSiblingIndex();
        int outIndex = outsideClick.transform.GetSiblingIndex();
        if (outIndex > rootIndex)
            outsideClick.transform.SetSiblingIndex(rootIndex);
        else if (outIndex < rootIndex - 1)
            outsideClick.transform.SetSiblingIndex(rootIndex - 1);
    }

    void SetOutsideClick(bool open)
    {
        if (outsideClick == null || rootPanel == null)
            return;

        PlaceOutsideClickBehindPanel();
        CanvasGroup group = outsideClick.GetComponent<CanvasGroup>();
        if (group == null)
            return;
        group.blocksRaycasts = open;
        group.interactable = open;
    }

    /// <summary>Same as pressing the button of that mode. A friendly match starts from the friend list.</summary>
    public void StartMode(string mode)
    {
        InitializeIfNeeded();
        if (mode == "ranked") OnRankedClicked();
        else if (mode == "pvp") OnRandomClicked();
        else OnInviteClicked();
    }

    void OnRandomClicked()
    {
        Close();
        if (matchmakingManager != null)
            matchmakingManager.OnClickFindMatch();
    }

    void OnRankedClicked()
    {
        Close();
        if (matchmakingManager != null)
            matchmakingManager.OnClickFindRankedMatch();
    }

    void OnChallengeClicked()
    {
        Close();
        if (friendTabManager != null)
            friendTabManager.Open();
    }

    void OnInviteClicked()
    {
        Close();
        if (friendTabManager != null)
            friendTabManager.Open();
    }
}
