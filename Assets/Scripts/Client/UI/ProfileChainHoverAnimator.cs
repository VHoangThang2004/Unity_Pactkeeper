using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Articulated double-chain physics hover/click animator for 3_MainMenu's
/// ProfileAndEventContainer (iron nameplate) and hanging EventPanel (parchment banner).
///
/// Replaces static rigid button scaling with:
/// 1) Clean separated pixel-art header, parchment, and 5-link interlocking iron chains
///    loaded from Resources/UI/ProfileChain/.
/// 2) 6-node Verlet iron chain simulation per side (Left & Right) pinned between the
///    moving header hooks and the hanging parchment eyelets so links bend, whip, and pull taut.
/// 3) Coupled damped spring-pendulum physics so hovering/clicking the Profile bar sends
///    a realistic metallic chain wave down into the hanging parchment (and vice versa).
/// </summary>
public class ProfileChainHoverAnimator : MonoBehaviour
{
    private const string HeaderSpritePath = "UI/ProfileChain/UI_ProfileHeader_NoChain";
    private const string ParchmentSpritePath = "UI/ProfileChain/UI_EventParchment_NoChain";
    private const string ChainFrontSpritePath = "UI/ProfileChain/UI_ChainLink_Front";
    private const string ChainSideSpritePath = "UI/ProfileChain/UI_ChainLink_Side";

    // Normalized anchor coordinates inside UI_ProfileHeader_NoChain (457x180) and UI_EventParchment_NoChain (457x192)
    private const float LeftChainU = 51.5f / 457f;
    private const float RightChainU = 407.5f / 457f;
    private const float HeaderHookV = 1f - (109f / 180f);       // ~0.3944
    private const float ParchmentEyeletV = 1f - (21.5f / 192f); // ~0.8880

    private const int NodesPerChain = 6; // 6 nodes => 5 interlocking links (Side, Front, Side, Front, Side)
    private const int LinksPerChain = NodesPerChain - 1;

    private static readonly Color HoverHighlightTint = new Color(1.08f, 1.05f, 1.01f, 1f);
    private static readonly Color PressHighlightTint = new Color(0.92f, 0.89f, 0.85f, 1f);

    [Header("Targets")]
    [SerializeField] private RectTransform profileRect;
    [SerializeField] private RectTransform eventRect;

    [Header("Idle Tavern Breeze")]
    [SerializeField] private float idleSwayAmplitude = 1.6f;
    [SerializeField] private float idleTiltAmplitude = 0.45f;
    [SerializeField] private float idleBreezeFrequency = 0.55f;

    [Header("Pendulum & Spring Tuning")]
    [SerializeField] private float parchmentSpringX = 52f;
    [SerializeField] private float parchmentDampingX = 4.2f;
    [SerializeField] private float parchmentSpringY = 120f;
    [SerializeField] private float parchmentDampingY = 9.5f;
    [SerializeField] private float parchmentSpringTilt = 46f;
    [SerializeField] private float parchmentDampingTilt = 3.8f;

    [SerializeField] private float headerSpringY = 190f;
    [SerializeField] private float headerDampingY = 14f;
    [SerializeField] private float headerSpringTilt = 160f;
    [SerializeField] private float headerDampingTilt = 11f;

    [Header("Chain Link Physics")]
    [SerializeField] private float chainGravity = 1900f;
    [SerializeField] private float chainNodeDamping = 0.90f;
    [SerializeField] private int constraintIterations = 7;

    private UnityEngine.UI.Image _profileImage;
    private UnityEngine.UI.Image _eventImage;
    private RectTransform _chainContainer;

    private Vector2 _profileBasePos;
    private Vector3 _profileBaseScale;
    private Vector2 _eventBasePos;
    private Vector3 _eventBaseScale;

    // Header spring state
    private float _headerOffsetY;
    private float _headerVelY;
    private float _headerTilt;
    private float _headerTiltVel;
    private float _headerScaleFactor = 1f;

    // Parchment hanging pendulum state
    private float _eventOffsetX;
    private float _eventVelX;
    private float _eventOffsetY;
    private float _eventVelY;
    private float _eventTilt;
    private float _eventTiltVel;

    // Hover & press state
    private bool _profileHovered;
    private bool _profilePressed;
    private bool _eventHovered;
    private bool _eventPressed;
    private float _lastPointerX;
    private bool _hasLastPointerX;
    private float _breezeTime;

    private Color _profileCurrentColor = Color.white;
    private Color _eventCurrentColor = Color.white;

    private ChainSim _leftChain;
    private ChainSim _rightChain;
    private bool _initialized;

    private sealed class ChainSim
    {
        public Vector2[] Pos;
        public Vector2[] PrevPos;
        public float SegmentRestLength;
        public RectTransform[] LinkRects;
        public float[] LinkWobblePhase;
    }

    /// <summary>
    /// Finds ProfileAndEventContainer and EventPanel in 3_MainMenu and wires up
    /// the articulated chain hover animator safely without modifying unrelated hierarchy.
    /// </summary>
    public static ProfileChainHoverAnimator AttachToMainMenu()
    {
        if (Application.isBatchMode)
            return null;

        var existing = FindAnyObjectByType<ProfileChainHoverAnimator>();
        if (existing != null)
            return existing;

        GameObject profileObj = GameObject.Find("ProfileAndEventContainer");
        GameObject eventObj = GameObject.Find("EventPanel");
        if (profileObj == null || eventObj == null)
            return null;

        var animator = profileObj.GetComponent<ProfileChainHoverAnimator>();
        if (animator == null)
            animator = profileObj.AddComponent<ProfileChainHoverAnimator>();

        animator.Initialize(
            profileObj.GetComponent<RectTransform>(),
            eventObj.GetComponent<RectTransform>());
        return animator;
    }

    public void Initialize(RectTransform profileTarget, RectTransform eventTarget)
    {
        if (_initialized)
            return;

        profileRect = profileTarget != null ? profileTarget : GetComponent<RectTransform>();
        eventRect = eventTarget;
        if (profileRect == null || eventRect == null)
            return;

        _profileImage = profileRect.GetComponent<UnityEngine.UI.Image>();
        _eventImage = eventRect.GetComponent<UnityEngine.UI.Image>();
        if (_profileImage == null || _eventImage == null)
            return;

        // Load modular pixel-art sprites; if missing, abort gracefully without breaking existing UI.
        Sprite headerSprite = Resources.Load<Sprite>(HeaderSpritePath);
        Sprite parchmentSprite = Resources.Load<Sprite>(ParchmentSpritePath);
        Sprite frontLinkSprite = Resources.Load<Sprite>(ChainFrontSpritePath);
        Sprite sideLinkSprite = Resources.Load<Sprite>(ChainSideSpritePath);

        if (headerSprite == null || parchmentSprite == null || frontLinkSprite == null || sideLinkSprite == null)
        {
            Debug.LogWarning("[ProfileChainHoverAnimator] Missing chain sprites in Resources/UI/ProfileChain/. Keeping static sprites.");
            return;
        }

        // Remove any generic rigid scale feedback so the chains never split apart
        StripRigidButtonFeedback(profileRect.gameObject);
        StripRigidButtonFeedback(eventRect.gameObject);

        // Swap to clean chain-free sprites (identical pixel rect & aspect so children stay aligned)
        _profileImage.sprite = headerSprite;
        _profileImage.raycastTarget = true; // Allow hovering anywhere across the entire metal nameplate
        _eventImage.sprite = parchmentSprite;
        _eventImage.raycastTarget = true;

        _profileBasePos = profileRect.anchoredPosition;
        _profileBaseScale = profileRect.localScale;
        _eventBasePos = eventRect.anchoredPosition;
        _eventBaseScale = eventRect.localScale;

        // Wire pointer relays on both Profile plaque and Hanging Parchment
        var profileRelay = profileRect.gameObject.GetComponent<ProfileChainRelay>();
        if (profileRelay == null)
            profileRelay = profileRect.gameObject.AddComponent<ProfileChainRelay>();
        profileRelay.Bind(this, isProfileHeader: true);

        var eventRelay = eventRect.gameObject.GetComponent<ProfileChainRelay>();
        if (eventRelay == null)
            eventRelay = eventRect.gameObject.AddComponent<ProfileChainRelay>();
        eventRelay.Bind(this, isProfileHeader: false);

        // Build non-raycasted chain overlay directly inside the shared parent Canvas
        BuildChainVisuals(frontLinkSprite, sideLinkSprite);
        ResetChainsToRest();

        _initialized = true;
    }

    private void Start()
    {
        if (!_initialized && profileRect != null && eventRect != null)
            Initialize(profileRect, eventRect);
    }

    private void OnDisable()
    {
        if (!_initialized)
            return;

        _profileHovered = false;
        _profilePressed = false;
        _eventHovered = false;
        _eventPressed = false;
        _hasLastPointerX = false;

        if (profileRect != null)
        {
            profileRect.anchoredPosition = _profileBasePos;
            profileRect.localRotation = Quaternion.identity;
            profileRect.localScale = _profileBaseScale;
        }
        if (eventRect != null)
        {
            eventRect.anchoredPosition = _eventBasePos;
            eventRect.localRotation = Quaternion.identity;
            eventRect.localScale = _eventBaseScale;
        }
        if (_profileImage != null) _profileImage.color = Color.white;
        if (_eventImage != null) _eventImage.color = Color.white;
    }

    private static void StripRigidButtonFeedback(GameObject go)
    {
        var feedback = go.GetComponent<UIButtonVisualFeedback>();
        if (feedback != null)
            Destroy(feedback);
    }

    // -------------------------------------------------------
    // Pointer Event Responses (Profile Plaque & Hanging Parchment)
    // -------------------------------------------------------

    internal void HandlePointerEnter(bool isProfileHeader, PointerEventData eventData)
    {
        if (!_initialized)
            return;

        float side = ComputeEntryDirection(isProfileHeader ? profileRect : eventRect, eventData);
        _lastPointerX = eventData != null ? eventData.position.x : 0f;
        _hasLastPointerX = eventData != null;

        if (isProfileHeader)
        {
            _profileHovered = true;

            // 1. Crisp metallic nudge on the top iron nameplate
            _headerVelY += 38f;
            _headerTiltVel += side * 14f;

            // 2. Send a visible physical chain ripple down both left and right iron chains
            ApplyChainWhipImpulse(_leftChain, side * 115f, -35f);
            ApplyChainWhipImpulse(_rightChain, side * 105f, -45f);

            // 3. Coupled pendulum swing & slight drop-bounce on the hanging parchment below
            _eventVelX += side * 88f;
            _eventTiltVel += side * 26f;
            _eventVelY -= 42f;
        }
        else
        {
            _eventHovered = true;

            // Direct pendulum nudge on the hanging parchment; chains flex & slacken organically
            _eventVelX += side * 95f;
            _eventTiltVel += side * 30f;
            _eventVelY += 46f;

            // Chain reacts from bottom-up with a lighter upward tug to the header bar
            ApplyChainWhipImpulse(_leftChain, side * 95f, 25f);
            ApplyChainWhipImpulse(_rightChain, side * 95f, 25f);
            _headerVelY += 14f;
            _headerTiltVel += side * 5f;
        }
    }

    internal void HandlePointerMove(bool isProfileHeader, PointerEventData eventData)
    {
        if (!_initialized || eventData == null)
            return;

        if (!_hasLastPointerX)
        {
            _lastPointerX = eventData.position.x;
            _hasLastPointerX = true;
            return;
        }

        float dx = eventData.position.x - _lastPointerX;
        _lastPointerX = eventData.position.x;

        if (Mathf.Abs(dx) < 1.5f)
            return;

        float clampedImpulse = Mathf.Clamp(dx * 0.42f, -14f, 14f);
        if (isProfileHeader)
        {
            _headerTiltVel += clampedImpulse * 0.25f;
            _eventVelX += clampedImpulse * 1.15f;
            _eventTiltVel += clampedImpulse * 0.35f;
            ApplyChainWhipImpulse(_leftChain, clampedImpulse * 1.8f, 0f);
            ApplyChainWhipImpulse(_rightChain, clampedImpulse * 1.8f, 0f);
        }
        else
        {
            _eventVelX += clampedImpulse * 1.4f;
            _eventTiltVel += clampedImpulse * 0.42f;
            ApplyChainWhipImpulse(_leftChain, clampedImpulse * 1.5f, 0f);
            ApplyChainWhipImpulse(_rightChain, clampedImpulse * 1.5f, 0f);
        }
    }

    internal void HandlePointerExit(bool isProfileHeader, PointerEventData eventData)
    {
        if (!_initialized)
            return;

        _hasLastPointerX = false;

        if (isProfileHeader)
        {
            _profileHovered = false;
            _profilePressed = false;
            // Gentle settling recoil on exit
            _headerVelY -= 16f;
            _eventVelY += 16f;
            ApplyChainWhipImpulse(_leftChain, -24f, 10f);
            ApplyChainWhipImpulse(_rightChain, 24f, 10f);
        }
        else
        {
            _eventHovered = false;
            _eventPressed = false;
            _eventVelY -= 22f;
        }
    }

    internal void HandlePointerDown(bool isProfileHeader, PointerEventData eventData)
    {
        if (!_initialized)
            return;

        if (isProfileHeader)
        {
            _profilePressed = true;
            // Weighty downward metallic clink/tug
            _headerVelY -= 72f;
            _eventVelY -= 85f;
            _eventTiltVel += 12f;
            ApplyChainWhipImpulse(_leftChain, -42f, -50f);
            ApplyChainWhipImpulse(_rightChain, 42f, -50f);
        }
        else
        {
            _eventPressed = true;
            _eventVelY -= 92f;
            _headerVelY -= 24f;
            ApplyChainWhipImpulse(_leftChain, -35f, -55f);
            ApplyChainWhipImpulse(_rightChain, 35f, -55f);
        }
    }

    internal void HandlePointerUp(bool isProfileHeader, PointerEventData eventData)
    {
        if (!_initialized)
            return;

        if (isProfileHeader)
        {
            _profilePressed = false;
            _headerVelY += 45f;
            _eventVelY += 42f;
        }
        else
        {
            _eventPressed = false;
            _eventVelY += 54f;
        }
    }

    private float ComputeEntryDirection(RectTransform target, PointerEventData eventData)
    {
        if (target == null || eventData == null)
            return 1f;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            target, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
        {
            // Entering from left pushes sign rightward (+1); from right pushes leftward (-1)
            return localPt.x <= 0f ? 1f : -1f;
        }
        return 1f;
    }

    // -------------------------------------------------------
    // Per-Frame Spring-Pendulum & Verlet Chain Update
    // -------------------------------------------------------

    private void LateUpdate()
    {
        if (!_initialized || profileRect == null || eventRect == null || _chainContainer == null)
            return;

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.033f);
        if (dt <= 0.0001f)
            return;

        _breezeTime += dt;

        // Subtle idle tavern air draft so the hanging sign always breathes gently
        float breezeX = Mathf.Sin(_breezeTime * idleBreezeFrequency * Mathf.PI * 2f) * idleSwayAmplitude;
        float breezeTilt = Mathf.Cos(_breezeTime * idleBreezeFrequency * Mathf.PI * 2f - 0.35f) * idleTiltAmplitude;

        // 1. Update top Profile iron nameplate spring
        float targetHeaderY = _profilePressed ? -3.5f : (_profileHovered ? 2.5f : 0f);
        StepSpring(ref _headerOffsetY, ref _headerVelY, targetHeaderY, headerSpringY, headerDampingY, dt);
        StepSpring(ref _headerTilt, ref _headerTiltVel, 0f, headerSpringTilt, headerDampingTilt, dt);

        _headerOffsetY = Mathf.Clamp(_headerOffsetY, -6f, 6f);
        _headerTilt = Mathf.Clamp(_headerTilt, -2.2f, 2.2f);

        float targetHeaderScale = _profilePressed ? 0.988f : (_profileHovered ? 1.016f : 1f);
        _headerScaleFactor = Mathf.Lerp(_headerScaleFactor, targetHeaderScale, 1f - Mathf.Exp(-18f * dt));

        profileRect.anchoredPosition = _profileBasePos + new Vector2(0f, _headerOffsetY);
        profileRect.localRotation = Quaternion.Euler(0f, 0f, _headerTilt);
        profileRect.localScale = _profileBaseScale * _headerScaleFactor;

        // 2. Update hanging EventPanel parchment pendulum spring
        float targetEventY = _eventPressed ? -4.5f : (_eventHovered ? 3.5f : _headerOffsetY * 0.45f);
        StepSpring(ref _eventOffsetX, ref _eventVelX, breezeX, parchmentSpringX, parchmentDampingX, dt);
        StepSpring(ref _eventOffsetY, ref _eventVelY, targetEventY, parchmentSpringY, parchmentDampingY, dt);
        StepSpring(ref _eventTilt, ref _eventTiltVel, breezeTilt, parchmentSpringTilt, parchmentDampingTilt, dt);

        // Couple horizontal pendulum swing with slight arc lift (real pendulum rises subtly at extremes!)
        _eventOffsetX = Mathf.Clamp(_eventOffsetX, -15f, 15f);
        _eventOffsetY = Mathf.Clamp(_eventOffsetY, -9f, 9f);
        _eventTilt = Mathf.Clamp(_eventTilt, -4.2f, 4.2f);
        float pendulumArcLift = (_eventOffsetX * _eventOffsetX) * 0.015f;

        eventRect.anchoredPosition = _eventBasePos + new Vector2(_eventOffsetX, _eventOffsetY + pendulumArcLift);
        eventRect.localRotation = Quaternion.Euler(0f, 0f, _eventTilt);
        eventRect.localScale = _eventBaseScale;

        // 3. Smooth metallic / parchment highlight tint
        Color targetProfileColor = _profilePressed ? PressHighlightTint : (_profileHovered ? HoverHighlightTint : Color.white);
        Color targetEventColor = _eventPressed ? PressHighlightTint : (_eventHovered ? HoverHighlightTint : Color.white);
        float colorLerp = 1f - Mathf.Exp(-18f * dt);
        _profileCurrentColor = Color.Lerp(_profileCurrentColor, targetProfileColor, colorLerp);
        _eventCurrentColor = Color.Lerp(_eventCurrentColor, targetEventColor, colorLerp);
        if (_profileImage != null) _profileImage.color = _profileCurrentColor;
        if (_eventImage != null) _eventImage.color = _eventCurrentColor;

        // 4. Solve both 6-node Verlet iron chains between exact live hook & eyelet coordinates
        Vector2 leftTop = GetAnchorInChainSpace(profileRect, LeftChainU, HeaderHookV);
        Vector2 leftBot = GetAnchorInChainSpace(eventRect, LeftChainU, ParchmentEyeletV);
        Vector2 rightTop = GetAnchorInChainSpace(profileRect, RightChainU, HeaderHookV);
        Vector2 rightBot = GetAnchorInChainSpace(eventRect, RightChainU, ParchmentEyeletV);

        StepChainSim(_leftChain, leftTop, leftBot, dt);
        StepChainSim(_rightChain, rightTop, rightBot, dt);

        ApplyChainVisuals(_leftChain);
        ApplyChainVisuals(_rightChain);
    }

    private static void StepSpring(
        ref float value, ref float velocity, float target, float stiffness, float damping, float dt)
    {
        float force = (target - value) * stiffness - velocity * damping;
        velocity += force * dt;
        value += velocity * dt;
    }

    private void ApplyChainWhipImpulse(ChainSim chain, float impulseX, float impulseY)
    {
        if (chain == null)
            return;

        // Staggered bell-curve impulse along interior nodes (strongest in middle links 1..4)
        for (int i = 1; i < NodesPerChain - 1; i++)
        {
            float t = (float)i / (NodesPerChain - 1);
            float weight = Mathf.Sin(t * Mathf.PI); // 0 at ends, 1 at center
            // Add slight alternating metallic clink jitter per link
            float linkJitter = (i % 2 == 0 ? 1.12f : 0.88f);
            Vector2 delta = new Vector2(impulseX * weight * linkJitter, impulseY * weight) * 0.016f;
            chain.PrevPos[i] -= delta;
        }
    }

    private void StepChainSim(ChainSim chain, Vector2 topAnchor, Vector2 bottomAnchor, float dt)
    {
        if (chain == null)
            return;

        chain.Pos[0] = topAnchor;
        chain.PrevPos[0] = topAnchor;
        chain.Pos[NodesPerChain - 1] = bottomAnchor;
        chain.PrevPos[NodesPerChain - 1] = bottomAnchor;

        float dtSq = dt * dt;
        Vector2 gravityStep = new Vector2(0f, -chainGravity * dtSq);

        // Verlet integration on free interior nodes
        for (int i = 1; i < NodesPerChain - 1; i++)
        {
            Vector2 vel = (chain.Pos[i] - chain.PrevPos[i]) * chainNodeDamping;
            chain.PrevPos[i] = chain.Pos[i];
            chain.Pos[i] += vel + gravityStep;
        }

        // Distance constraint relaxation keeping chains naturally taut or gently curved when slack
        float totalSpan = Vector2.Distance(topAnchor, bottomAnchor);
        // Allow just a tiny bit of extra chain slack (1.015x rest length) when endpoints move closer
        float segLen = Mathf.Max(chain.SegmentRestLength, totalSpan / LinksPerChain);

        for (int iter = 0; iter < constraintIterations; iter++)
        {
            chain.Pos[0] = topAnchor;
            chain.Pos[NodesPerChain - 1] = bottomAnchor;

            for (int i = 0; i < LinksPerChain; i++)
            {
                Vector2 a = chain.Pos[i];
                Vector2 b = chain.Pos[i + 1];
                Vector2 diff = b - a;
                float dist = diff.magnitude;
                if (dist < 0.001f)
                    continue;

                float error = (dist - segLen) / dist;
                bool aPinned = (i == 0);
                bool bPinned = (i + 1 == NodesPerChain - 1);

                if (aPinned && !bPinned)
                {
                    chain.Pos[i + 1] -= diff * error;
                }
                else if (!aPinned && bPinned)
                {
                    chain.Pos[i] += diff * error;
                }
                else if (!aPinned && !bPinned)
                {
                    Vector2 corr = diff * (error * 0.5f);
                    chain.Pos[i] += corr;
                    chain.Pos[i + 1] -= corr;
                }
            }
        }
    }

    private void ApplyChainVisuals(ChainSim chain)
    {
        if (chain == null)
            return;

        for (int i = 0; i < LinksPerChain; i++)
        {
            RectTransform link = chain.LinkRects[i];
            if (link == null)
                continue;

            Vector2 a = chain.Pos[i];
            Vector2 b = chain.Pos[i + 1];
            Vector2 mid = (a + b) * 0.5f;
            Vector2 dir = b - a; // Points downward along the chain

            // Angle relative to straight-down (0, -1)
            float angleDeg = Mathf.Atan2(dir.x, -dir.y) * Mathf.Rad2Deg;
            link.anchoredPosition = mid;
            link.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
        }
    }

    // -------------------------------------------------------
    // Chain Visual Hierarchy Setup
    // -------------------------------------------------------

    private void BuildChainVisuals(Sprite frontSprite, Sprite sideSprite)
    {
        Transform sharedParent = profileRect.parent;
        var containerObj = new GameObject("ProfileChainOverlay", typeof(RectTransform));
        containerObj.transform.SetParent(sharedParent, false);

        // Stack physically from back to front without disturbing any later Canvas overlays:
        // EventPanel (back) -> ProfileChainOverlay (middle: Link 4 hooks cleanly into parchment grommets)
        // -> ProfileAndEventContainer (front: iron bracket cleanly overlaps Link 0 top collar).
        int baseIdx = Mathf.Min(profileRect.GetSiblingIndex(), eventRect.GetSiblingIndex());
        eventRect.SetSiblingIndex(baseIdx);
        containerObj.transform.SetSiblingIndex(baseIdx + 1);
        profileRect.SetSiblingIndex(baseIdx + 2);

        _chainContainer = containerObj.GetComponent<RectTransform>();
        _chainContainer.anchorMin = Vector2.zero;
        _chainContainer.anchorMax = Vector2.one;
        _chainContainer.pivot = new Vector2(0.5f, 0.5f);
        _chainContainer.offsetMin = Vector2.zero;
        _chainContainer.offsetMax = Vector2.zero;
        _chainContainer.localScale = Vector3.one;

        // Compute pixel-accurate UI link sizes proportional to ProfileAndEventContainer's display scale
        float scaleX = profileRect.rect.width > 1f ? profileRect.rect.width / 457f : 1.605f;
        float scaleY = profileRect.rect.height > 1f ? profileRect.rect.height / 180f : 1.172f;
        Vector2 frontSize = new Vector2(34f * scaleX * 0.94f, 34f * scaleY * 1.02f);
        Vector2 sideSize = new Vector2(20f * scaleX * 0.94f, 32f * scaleY * 1.04f);

        _leftChain = CreateSingleChain("LeftChain", frontSprite, sideSprite, frontSize, sideSize);
        _rightChain = CreateSingleChain("RightChain", frontSprite, sideSprite, frontSize, sideSize);
    }

    private ChainSim CreateSingleChain(
        string prefix, Sprite frontSprite, Sprite sideSprite, Vector2 frontSize, Vector2 sideSize)
    {
        var sim = new ChainSim
        {
            Pos = new Vector2[NodesPerChain],
            PrevPos = new Vector2[NodesPerChain],
            LinkRects = new RectTransform[LinksPerChain],
            LinkWobblePhase = new float[LinksPerChain]
        };

        // Pass 1: Create Front links (indices 1, 3) first so they sit behind the interlocking Side links
        for (int i = 0; i < LinksPerChain; i++)
        {
            if (i % 2 == 1)
                sim.LinkRects[i] = CreateLinkImage($"{prefix}_Link_{i}_Front", frontSprite, frontSize);
        }
        // Pass 2: Create Side links (indices 0, 2, 4) on top for crisp interlocking depth
        for (int i = 0; i < LinksPerChain; i++)
        {
            if (i % 2 == 0)
                sim.LinkRects[i] = CreateLinkImage($"{prefix}_Link_{i}_Side", sideSprite, sideSize);
        }

        return sim;
    }

    private RectTransform CreateLinkImage(string goName, Sprite sprite, Vector2 size)
    {
        var go = new GameObject(goName, typeof(RectTransform), typeof(UnityEngine.UI.Image));
        go.transform.SetParent(_chainContainer, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;

        var img = go.GetComponent<UnityEngine.UI.Image>();
        img.sprite = sprite;
        img.preserveAspect = false;
        img.raycastTarget = false;
        img.color = Color.white;
        return rt;
    }

    private void ResetChainsToRest()
    {
        Canvas.ForceUpdateCanvases();
        InitChainNodes(_leftChain,
            GetAnchorInChainSpace(profileRect, LeftChainU, HeaderHookV),
            GetAnchorInChainSpace(eventRect, LeftChainU, ParchmentEyeletV));
        InitChainNodes(_rightChain,
            GetAnchorInChainSpace(profileRect, RightChainU, HeaderHookV),
            GetAnchorInChainSpace(eventRect, RightChainU, ParchmentEyeletV));

        ApplyChainVisuals(_leftChain);
        ApplyChainVisuals(_rightChain);
    }

    private static void InitChainNodes(ChainSim chain, Vector2 top, Vector2 bot)
    {
        float restDist = Vector2.Distance(top, bot);
        chain.SegmentRestLength = Mathf.Max(4f, (restDist / LinksPerChain) * 1.015f);
        for (int i = 0; i < NodesPerChain; i++)
        {
            float t = (float)i / (NodesPerChain - 1);
            Vector2 p = Vector2.Lerp(top, bot, t);
            chain.Pos[i] = p;
            chain.PrevPos[i] = p;
        }
    }

    private Vector2 GetAnchorInChainSpace(RectTransform source, float normU, float normV)
    {
        Rect r = source.rect;
        Vector3 localPt = new Vector3(
            r.xMin + r.width * normU,
            r.yMin + r.height * normV,
            0f);
        Vector3 worldPt = source.TransformPoint(localPt);
        Vector3 chainLocal = _chainContainer.InverseTransformPoint(worldPt);
        return new Vector2(chainLocal.x, chainLocal.y);
    }
}

/// <summary>
/// Lightweight pointer event relay attached to ProfileAndEventContainer and EventPanel
/// so hovering, moving across, or clicking either piece drives the coupled iron chains.
/// </summary>
public sealed class ProfileChainRelay : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerMoveHandler,
    IPointerDownHandler,
    IPointerUpHandler
{
    private ProfileChainHoverAnimator _owner;
    private bool _isProfileHeader;

    public void Bind(ProfileChainHoverAnimator owner, bool isProfileHeader)
    {
        _owner = owner;
        _isProfileHeader = isProfileHeader;
    }

    public void OnPointerEnter(PointerEventData eventData)
        => _owner?.HandlePointerEnter(_isProfileHeader, eventData);

    public void OnPointerMove(PointerEventData eventData)
        => _owner?.HandlePointerMove(_isProfileHeader, eventData);

    public void OnPointerExit(PointerEventData eventData)
        => _owner?.HandlePointerExit(_isProfileHeader, eventData);

    public void OnPointerDown(PointerEventData eventData)
        => _owner?.HandlePointerDown(_isProfileHeader, eventData);

    public void OnPointerUp(PointerEventData eventData)
        => _owner?.HandlePointerUp(_isProfileHeader, eventData);
}
