using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum BarType
{
    SkillPoint,
    AllyHP,
    EnemyHP
}

/// <summary>
/// Segmented tactical bar for unit HP & Skill Points.
/// For HP bars (AllyHP / EnemyHP), provides full combat juice:
///   1. Delayed Ghost / Afterimage trail bar that holds briefly then drains smoothly after taking damage.
///   2. Impact micro-shake + crisp white flash across the bar when hit.
///   3. Underdamped spring scale punch (swells out then rebounds like a spring).
///   4. Ballistic floating damage (-X) and heal (+X) numbers above the unit.
///   5. Dynamic Green -> Yellow -> Red health color gradient + urgent pulsing alarm at low HP.
///   6. Smooth rising heal fill + twinkling sparkle motes across the newly recovered HP region.
/// </summary>
public class UnitBar : MonoBehaviour
{
    [SerializeField] private GameObject barContainer;
    [SerializeField] private GameObject barFillPrefab;

    [Header("HP Combat Juice Settings")]
    [SerializeField] private float ghostHoldDuration = 0.26f;
    [SerializeField] private float ghostDrainSpeed = 4.2f;
    [SerializeField] private float healRiseSpeed = 6.5f;
    [SerializeField] private float hitFlashDuration = 0.16f;
    [SerializeField] private float hitShakeDuration = 0.24f;
    [SerializeField] private float hitShakeAmplitude = 0.042f;
    [SerializeField] private float springDuration = 0.36f;
    [SerializeField] private float lowHpThreshold = 0.35f;

    // ── Colors ────────────────────────────────────────────────────────────────
    private static readonly Color HealthyGreen   = new Color(0.18f, 0.92f, 0.36f, 1f);
    private static readonly Color MidYellow      = new Color(1.00f, 0.82f, 0.16f, 1f);
    private static readonly Color DangerRed      = new Color(0.98f, 0.18f, 0.18f, 1f);
    private static readonly Color AlarmDarkRed   = new Color(0.48f, 0.05f, 0.08f, 1f);
    private static readonly Color AlarmBrightRed = new Color(1.00f, 0.46f, 0.42f, 1f);
    private static readonly Color GhostTrailGold = new Color(1.00f, 0.84f, 0.38f, 0.96f);
    private static readonly Color GhostTrailEnd  = new Color(1.00f, 0.46f, 0.26f, 0.92f);
    private static readonly Color HealGlowMint   = new Color(0.68f, 1.00f, 0.84f, 1f);
    private static readonly Color EmptySlotTrack = new Color(0.13f, 0.13f, 0.17f, 0.90f);
    private static readonly Color AllyRimColor   = new Color(0.22f, 0.78f, 1.00f, 0.95f);
    private static readonly Color EnemyRimColor  = new Color(1.00f, 0.24f, 0.36f, 0.95f);

    private class BarSlot
    {
        public GameObject root;
        public Image trackImage;
        public Image ghostImage;
        public Image mainImage;
    }

    private class SparkleMote
    {
        public RectTransform rect;
        public Image image;
        public Vector2 startPos;
        public Vector2 velocity;
        public float lifetime;
        public float elapsed;
        public float peakScale;
        public float phaseOffset;
        public Color baseColor;
    }

    private readonly List<BarSlot> _slots = new List<BarSlot>();
    private readonly List<SparkleMote> _activeSparkles = new List<SparkleMote>();

    private BarType _barType;
    private RectTransform _barRect;
    private Image _teamRimImage;
    private Image _teamPipImage;
    private Image _flashOverlayImage;
    private RectTransform _sparkleLayer;
    private TMP_FontAsset _cachedFont;

    private Vector2 _baseAnchoredPos;
    private Vector3 _baseLocalScale = Vector3.one;
    private bool _baseTransformCaptured;

    private bool _hasInitialValue;
    private int _maxValue;
    private int _currentValue;

    // Continuous animated levels in [0 .. _maxValue]
    private float _displayLevel;
    private float _ghostLevel;
    private float _ghostHoldTimer;

    // Impact & heal timers
    private float _flashTimer;
    private float _shakeTimer;
    private float _shakeIntensity = 1f;
    private float _springTimer = -1f;

    private float _healGlowTimer;
    private const float HealGlowDuration = 0.65f;
    private int _healStartValue;
    private int _healEndValue;

    private static Sprite _proceduralSparkleSprite;
    private static Sprite _proceduralWhiteSprite;

    public int CurrentValue => _currentValue;
    public bool HasInitialValue => _hasInitialValue;
    private bool IsHealthBar => _barType == BarType.AllyHP || _barType == BarType.EnemyHP;

    private void Awake()
    {
        CaptureBaseTransformIfNeeded();
    }

    private void CaptureBaseTransformIfNeeded()
    {
        if (_baseTransformCaptured)
            return;

        _barRect = (barContainer != null ? barContainer.transform : transform) as RectTransform;
        if (_barRect != null)
        {
            _baseAnchoredPos = _barRect.anchoredPosition;
            _baseLocalScale = _barRect.localScale;
            _baseTransformCaptured = true;
        }
    }

    public void Init(int maxValue, BarType type)
    {
        CaptureBaseTransformIfNeeded();

        _barType = type;
        _maxValue = Mathf.Max(1, maxValue);
        _hasInitialValue = false;
        _flashTimer = 0f;
        _shakeTimer = 0f;
        _springTimer = -1f;
        _ghostHoldTimer = 0f;
        _healGlowTimer = 0f;

        ResetTransformImmediate();
        if (IsHealthBar && barContainer != null)
        {
            var hlg = barContainer.GetComponent<HorizontalLayoutGroup>();
            if (hlg != null)
            {
                hlg.padding = new RectOffset(3, 3, 3, 3);
                hlg.spacing = 2.5f;
            }
        }
        RebuildSlots(_maxValue);

        if (IsHealthBar)
        {
            EnsureOverlayLayers();
            UpdateTeamRimVisual(0f);
        }
    }

    public void UpdateValue(int currentValue, int maxValue)
    {
        maxValue = Mathf.Max(1, maxValue);
        currentValue = Mathf.Clamp(currentValue, 0, maxValue);

        // First value binding right after Init(): snap cleanly with zero fake hit/heal FX
        if (!_hasInitialValue)
        {
            if (maxValue != _slots.Count)
            {
                _maxValue = maxValue;
                RebuildSlots(_maxValue);
            }

            _currentValue = currentValue;
            _displayLevel = currentValue;
            _ghostLevel = currentValue;
            _hasInitialValue = true;
            RefreshVisualsImmediate();
            return;
        }

        int previousValue = _currentValue;
        bool maxChanged = maxValue != _slots.Count;
        if (maxChanged)
        {
            _maxValue = maxValue;
            RebuildSlots(_maxValue);
            _displayLevel = Mathf.Clamp(_displayLevel, 0f, _maxValue);
            _ghostLevel = Mathf.Clamp(_ghostLevel, 0f, _maxValue);
        }

        if (currentValue == previousValue && !maxChanged)
            return;

        _currentValue = currentValue;

        if (!IsHealthBar)
        {
            _displayLevel = currentValue;
            _ghostLevel = currentValue;
            RefreshSkillPointSlots();
            return;
        }

        int delta = currentValue - previousValue;
        if (delta < 0)
        {
            TriggerDamageEffects(previousValue, currentValue, -delta);
        }
        else if (delta > 0)
        {
            TriggerHealEffects(previousValue, currentValue, delta);
        }
        else
        {
            RefreshHealthVisuals(0f);
        }
    }

    /// <summary>
    /// Spawns a detached lethal damage popup when the unit is eliminated from the board before CurrentHP=0 is polled.
    /// </summary>
    public void SpawnEliminationPopupIfNeeded(Vector3 unitWorldPos)
    {
        if (!IsHealthBar || !_hasInitialValue || _currentValue <= 0)
            return;

        int finalDamage = _currentValue;
        _currentValue = 0;
        SpawnFloatingNumber(finalDamage, isHeal: false, overrideWorldCenter: unitWorldPos);
    }

    private void TriggerDamageEffects(int previousValue, int newValue, int damageAmount)
    {
        // 1. Ghost bar freezes at the higher pre-hit level, then drains after hold
        _ghostLevel = Mathf.Max(_ghostLevel, Mathf.Max(_displayLevel, previousValue));
        _ghostHoldTimer = ghostHoldDuration;

        // Main fill drops immediately so the bright ghost bar stands out behind the lost chunk
        _displayLevel = newValue;
        _healGlowTimer = 0f;

        // 2. White flash + micro-shake + elastic spring punch
        _flashTimer = hitFlashDuration;
        _shakeTimer = hitShakeDuration;
        _shakeIntensity = Mathf.Clamp(0.85f + (damageAmount - 1) * 0.25f, 0.85f, 1.65f);
        _springTimer = 0f;

        // 3. Ballistic floating damage number
        SpawnFloatingNumber(damageAmount, isHeal: false);

        RefreshHealthVisuals(0f);
    }

    private void TriggerHealEffects(int previousValue, int newValue, int healAmount)
    {
        // Start rising smoothly from current displayed HP up to newValue
        _displayLevel = Mathf.Min(_displayLevel, previousValue);
        _ghostLevel = newValue;
        _ghostHoldTimer = 0f;

        _healStartValue = previousValue;
        _healEndValue = newValue;
        _healGlowTimer = HealGlowDuration;

        // Subtle gentle swell + floating +Heal number + twinkling sparkles over the healed region
        SpawnFloatingNumber(healAmount, isHeal: true);
        SpawnHealSparkles(previousValue, newValue);

        RefreshHealthVisuals(0f);
    }

    private void Update()
    {
        if (!_hasInitialValue || !IsHealthBar)
            return;

        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        // 1. Delayed Ghost Bar hold -> smooth drain
        if (_ghostLevel > _currentValue)
        {
            if (_ghostHoldTimer > 0f)
            {
                _ghostHoldTimer -= dt;
            }
            else
            {
                // Scale drain speed softly with maxHP so big and small HP pools drain in ~0.35s
                float speed = Mathf.Max(ghostDrainSpeed, (_ghostLevel - _currentValue) * 4.5f + 1.4f);
                _ghostLevel = Mathf.MoveTowards(_ghostLevel, _currentValue, speed * dt);
            }
        }
        else
        {
            _ghostLevel = _currentValue;
        }

        // 2. Smooth rising Heal fill
        if (_displayLevel < _currentValue)
        {
            float rise = Mathf.Max(healRiseSpeed, (_currentValue - _displayLevel) * 5.2f + 1.8f);
            _displayLevel = Mathf.MoveTowards(_displayLevel, _currentValue, rise * dt);
        }
        else if (_displayLevel > _currentValue)
        {
            _displayLevel = _currentValue;
        }

        // 3. White hit flash decay
        if (_flashTimer > 0f)
            _flashTimer = Mathf.Max(0f, _flashTimer - dt);

        // 4. Heal glow decay
        if (_healGlowTimer > 0f)
            _healGlowTimer = Mathf.Max(0f, _healGlowTimer - dt);

        // 5. Micro-shake around _baseAnchoredPos
        UpdateShake(dt);

        // 6. Elastic spring scale punch around _baseLocalScale
        UpdateSpringScale(dt);

        // 7. Sparkle motes over healed region
        UpdateSparkles(dt);

        // 8. Segment fills, health color gradient, flash & critical low-HP alarm blink
        RefreshHealthVisuals(dt);
    }

    private void UpdateShake(float dt)
    {
        if (_barRect == null)
            return;

        if (_shakeTimer > 0f)
        {
            _shakeTimer = Mathf.Max(0f, _shakeTimer - dt);
            float norm = _shakeTimer / Mathf.Max(0.001f, hitShakeDuration);
            float damper = norm * norm;
            float amp = hitShakeAmplitude * _shakeIntensity * damper;

            // High-frequency crisp combat vibration
            float phase = (hitShakeDuration - _shakeTimer) * 78f;
            float ox = Mathf.Sin(phase) * amp;
            float oy = Mathf.Cos(phase * 1.37f) * (amp * 0.55f);
            _barRect.anchoredPosition = _baseAnchoredPos + new Vector2(ox, oy);
        }
        else if (_barRect.anchoredPosition != _baseAnchoredPos)
        {
            _barRect.anchoredPosition = _baseAnchoredPos;
        }
    }

    private void UpdateSpringScale(float dt)
    {
        if (_barRect == null || _springTimer < 0f)
            return;

        _springTimer += dt;
        if (_springTimer >= springDuration)
        {
            _springTimer = -1f;
            _barRect.localScale = _baseLocalScale;
            return;
        }

        float t = _springTimer / Mathf.Max(0.001f, springDuration);
        // Underdamped spring: instant outward swell -> snappy compress -> rebound -> rest
        float envelope = Mathf.Exp(-6.2f * t);
        float wave = Mathf.Cos(t * Mathf.PI * 3.2f);
        float punchX = 1f + 0.20f * envelope * wave * _shakeIntensity;
        float punchY = 1f + 0.38f * envelope * wave * _shakeIntensity;

        _barRect.localScale = new Vector3(
            _baseLocalScale.x * punchX,
            _baseLocalScale.y * punchY,
            _baseLocalScale.z);
    }

    private void RefreshVisualsImmediate()
    {
        if (!IsHealthBar)
        {
            RefreshSkillPointSlots();
            return;
        }

        RefreshHealthVisuals(0f);
    }

    private void RefreshSkillPointSlots()
    {
        for (int i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (slot.trackImage != null) slot.trackImage.enabled = false;
            if (slot.ghostImage != null) slot.ghostImage.enabled = false;
            if (slot.mainImage != null)
            {
                slot.mainImage.enabled = i < _currentValue;
                slot.mainImage.fillAmount = 1f;
                slot.mainImage.color = Color.yellow;
            }
        }
    }

    private void RefreshHealthVisuals(float dt)
    {
        if (_slots.Count == 0)
            return;

        float ratio = _maxValue > 0 ? Mathf.Clamp01(_displayLevel / _maxValue) : 0f;
        Color healthColor = EvaluateHealthGradient(ratio);

        // Low-HP alarm check (<= 35% OR down to last 1 HP on multi-HP unit)
        bool isLowHp = _currentValue > 0 && (ratio <= lowHpThreshold || (_maxValue > 1 && _currentValue <= 1));
        float alarmWave = 0f;
        if (isLowHp)
        {
            float pulseSpeed = ratio <= 0.20f ? 15f : 10.5f;
            alarmWave = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
            healthColor = Color.Lerp(AlarmDarkRed, AlarmBrightRed, alarmWave);
        }

        float flashStrength = hitFlashDuration > 0f ? Mathf.Clamp01(_flashTimer / hitFlashDuration) : 0f;
        // Sharp front-loaded flash curve
        flashStrength = flashStrength * flashStrength;

        float healGlowStrength = HealGlowDuration > 0f ? Mathf.Clamp01(_healGlowTimer / HealGlowDuration) : 0f;

        float ghostHoldRatio = ghostHoldDuration > 0f ? Mathf.Clamp01(_ghostHoldTimer / ghostHoldDuration) : 0f;
        Color ghostBaseColor = Color.Lerp(GhostTrailEnd, GhostTrailGold, 0.35f + 0.65f * ghostHoldRatio);
        Color ghostFinalColor = flashStrength > 0f
            ? Color.Lerp(ghostBaseColor, Color.white, flashStrength * 0.9f)
            : ghostBaseColor;

        for (int i = 0; i < _slots.Count; i++)
        {
            BarSlot slot = _slots[i];

            if (slot.trackImage != null)
            {
                slot.trackImage.enabled = true;
                slot.trackImage.color = EmptySlotTrack;
            }

            float mainFill = Mathf.Clamp01(_displayLevel - i);
            float ghostFill = Mathf.Clamp01(_ghostLevel - i);

            if (slot.ghostImage != null)
            {
                bool showGhost = ghostFill > 0.001f && ghostFill > mainFill + 0.001f;
                slot.ghostImage.enabled = showGhost;
                if (showGhost)
                {
                    slot.ghostImage.fillAmount = ghostFill;
                    slot.ghostImage.color = ghostFinalColor;
                }
            }

            if (slot.mainImage != null)
            {
                bool showMain = mainFill > 0.001f;
                slot.mainImage.enabled = showMain;
                if (showMain)
                {
                    slot.mainImage.fillAmount = mainFill;

                    Color segColor = healthColor;
                    if (healGlowStrength > 0f && i >= _healStartValue && i < _healEndValue)
                    {
                        segColor = Color.Lerp(segColor, HealGlowMint, healGlowStrength * 0.85f);
                    }

                    if (flashStrength > 0f)
                    {
                        segColor = Color.Lerp(segColor, Color.white, flashStrength);
                    }

                    slot.mainImage.color = segColor;
                }
            }
        }

        if (_flashOverlayImage != null)
        {
            bool showFlashOverlay = flashStrength > 0.01f;
            _flashOverlayImage.enabled = showFlashOverlay;
            if (showFlashOverlay)
                _flashOverlayImage.color = new Color(1f, 1f, 1f, flashStrength * 0.58f);
        }

        UpdateTeamRimVisual(isLowHp ? alarmWave : 0f, isLowHp);
    }

    private static Color EvaluateHealthGradient(float ratio)
    {
        if (ratio >= 0.55f)
        {
            float t = Mathf.InverseLerp(0.55f, 1.0f, ratio);
            return Color.Lerp(MidYellow, HealthyGreen, t);
        }

        float lowT = Mathf.InverseLerp(0.22f, 0.55f, ratio);
        return Color.Lerp(DangerRed, MidYellow, lowT);
    }

    private void UpdateTeamRimVisual(float alarmWave, bool isLowHp = false)
    {
        Color baseTeamColor = _barType == BarType.AllyHP ? AllyRimColor : EnemyRimColor;

        if (_teamPipImage != null)
            _teamPipImage.color = baseTeamColor;

        if (_teamRimImage != null)
        {
            if (isLowHp)
            {
                Color alarmRim = Color.Lerp(new Color(0.55f, 0.08f, 0.10f, 0.9f), new Color(1f, 0.30f, 0.25f, 1f), alarmWave);
                _teamRimImage.color = alarmRim;
            }
            else
            {
                _teamRimImage.color = new Color(baseTeamColor.r, baseTeamColor.g, baseTeamColor.b, 0.55f);
            }
        }
    }

    // ── Heal Sparkles ─────────────────────────────────────────────────────────

    private void SpawnHealSparkles(int oldVal, int newVal)
    {
        EnsureOverlayLayers();
        if (_sparkleLayer == null || _maxValue <= 0)
            return;

        float barWidth = _barRect != null && _barRect.rect.width > 1f ? _barRect.rect.width : 100f;
        float barHeight = _barRect != null && _barRect.rect.height > 1f ? _barRect.rect.height : 15f;
        float innerWidth = Mathf.Max(20f, barWidth - 10f);
        float leftEdge = -innerWidth * 0.5f;

        float startRatio = Mathf.Clamp01((float)oldVal / _maxValue);
        float endRatio = Mathf.Clamp01((float)newVal / _maxValue);
        float minX = leftEdge + innerWidth * startRatio;
        float maxX = leftEdge + innerWidth * Mathf.Max(startRatio + 0.08f, endRatio);

        Sprite sparkleSpr = GetOrCreateSparkleSprite();
        int count = Mathf.Clamp(6 + (newVal - oldVal) * 4, 8, 16);

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("HealSparkle", typeof(RectTransform));
            go.transform.SetParent(_sparkleLayer, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(9.5f, 9.5f);

            float sx = Random.Range(minX, maxX);
            float sy = Random.Range(-barHeight * 0.35f, barHeight * 0.35f);
            rt.anchoredPosition = new Vector2(sx, sy);
            rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 45f));
            rt.localScale = Vector3.zero;

            var img = go.AddComponent<Image>();
            img.raycastTarget = false;
            img.sprite = sparkleSpr;

            bool warmGoldTint = (i % 3) == 0;
            Color c = warmGoldTint
                ? new Color(1f, 0.98f, 0.72f, 1f)
                : new Color(0.58f, 1f, 0.82f, 1f);
            img.color = c;

            _activeSparkles.Add(new SparkleMote
            {
                rect = rt,
                image = img,
                startPos = new Vector2(sx, sy),
                velocity = new Vector2(Random.Range(-6f, 6f), Random.Range(14f, 28f)),
                lifetime = Random.Range(0.42f, 0.72f),
                elapsed = -Random.Range(0f, 0.14f), // staggered twinkle onset
                peakScale = Random.Range(0.75f, 1.35f),
                phaseOffset = Random.Range(0f, Mathf.PI * 2f),
                baseColor = c
            });
        }
    }

    private void UpdateSparkles(float dt)
    {
        for (int i = _activeSparkles.Count - 1; i >= 0; i--)
        {
            SparkleMote m = _activeSparkles[i];
            if (m.rect == null)
            {
                _activeSparkles.RemoveAt(i);
                continue;
            }

            m.elapsed += dt;
            if (m.elapsed < 0f)
                continue;

            if (m.elapsed >= m.lifetime)
            {
                Destroy(m.rect.gameObject);
                _activeSparkles.RemoveAt(i);
                continue;
            }

            float t = Mathf.Clamp01(m.elapsed / m.lifetime);
            m.rect.anchoredPosition = m.startPos + m.velocity * m.elapsed;
            m.rect.Rotate(0f, 0f, 95f * dt);

            // Twinkle envelope: pop in -> shimmer -> fade out
            float envelope = Mathf.Sin(t * Mathf.PI);
            float twinkle = 0.75f + 0.25f * Mathf.Sin(m.elapsed * 26f + m.phaseOffset);
            float sc = m.peakScale * envelope * twinkle;
            m.rect.localScale = new Vector3(sc, sc, 1f);

            if (m.image != null)
            {
                Color c = m.baseColor;
                c.a = Mathf.Clamp01(envelope * 1.25f);
                m.image.color = c;
            }
        }
    }

    // ── Floating Combat Text Helper ───────────────────────────────────────────

    private void SpawnFloatingNumber(int amount, bool isHeal, Vector3? overrideWorldCenter = null)
    {
        if (amount <= 0)
            return;

        if (_cachedFont == null)
        {
            var parentCanvas = GetComponentInParent<Canvas>();
            if (parentCanvas != null)
            {
                var anyText = parentCanvas.GetComponentInChildren<TMP_Text>(true);
                if (anyText != null)
                    _cachedFont = anyText.font;
            }
        }

        Vector3 spawnPos;
        if (overrideWorldCenter.HasValue)
        {
            spawnPos = overrideWorldCenter.Value + new Vector3(0f, 0.42f, 0f);
        }
        else
        {
            ClientUnit ownerUnit = GetComponentInParent<ClientUnit>();
            spawnPos = ownerUnit != null
                ? ownerUnit.transform.position + new Vector3(0f, 0.42f, 0f)
                : transform.position + new Vector3(0f, 0.75f, 0f);
        }

        FloatingCombatText.Spawn(spawnPos, amount, isHeal, gameObject.scene, _cachedFont);
    }

    // ── Hierarchy Construction ────────────────────────────────────────────────

    private void RebuildSlots(int slotCount)
    {
        ClearSlots();
        if (barContainer == null || barFillPrefab == null)
            return;

        for (int i = 0; i < slotCount; i++)
        {
            if (!IsHealthBar)
            {
                // Keep SP bar lightweight and identical to original layout
                GameObject spFill = Instantiate(barFillPrefab, barContainer.transform);
                Image spImg = spFill.GetComponent<Image>();
                if (spImg != null)
                {
                    spImg.color = Color.yellow;
                    spImg.enabled = true;
                }
                _slots.Add(new BarSlot { root = spFill, mainImage = spImg });
                continue;
            }

            var slotGo = new GameObject($"HpSlot_{i}", typeof(RectTransform));
            slotGo.layer = barContainer.layer;
            slotGo.transform.SetParent(barContainer.transform, false);

            Image trackImg = CreateLayerFromTemplate("Track", slotGo.transform);
            if (trackImg != null)
            {
                trackImg.type = Image.Type.Simple;
                trackImg.color = EmptySlotTrack;
                trackImg.enabled = true;
            }

            Image ghostImg = CreateLayerFromTemplate("GhostFill", slotGo.transform);
            if (ghostImg != null)
            {
                ConfigureHorizontalFill(ghostImg);
                ghostImg.color = GhostTrailGold;
                ghostImg.enabled = false;
            }

            Image mainImg = CreateLayerFromTemplate("MainFill", slotGo.transform);
            if (mainImg != null)
            {
                ConfigureHorizontalFill(mainImg);
                mainImg.color = HealthyGreen;
                mainImg.enabled = true;
            }

            _slots.Add(new BarSlot
            {
                root = slotGo,
                trackImage = trackImg,
                ghostImage = ghostImg,
                mainImage = mainImg
            });
        }

        // Keep team rim behind all slots and flash/sparkles on top of all slots
        if (_teamRimImage != null)
            _teamRimImage.transform.SetAsFirstSibling();
        if (_flashOverlayImage != null)
            _flashOverlayImage.transform.SetAsLastSibling();
        if (_sparkleLayer != null)
            _sparkleLayer.SetAsLastSibling();
    }

    private Image CreateLayerFromTemplate(string layerName, Transform parent)
    {
        GameObject clone = Instantiate(barFillPrefab, parent, false);
        clone.name = layerName;

        var rt = clone.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
        }

        var img = clone.GetComponent<Image>();
        if (img != null)
            img.raycastTarget = false;
        return img;
    }

    private static void ConfigureHorizontalFill(Image img)
    {
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Horizontal;
        img.fillOrigin = (int)Image.OriginHorizontal.Left;
        img.fillAmount = 1f;
    }

    private void EnsureOverlayLayers()
    {
        if (_barRect == null)
            return;

        Sprite whiteSpr = GetOrCreateWhiteSprite();

        // 1. Subtle outer team border + left team pip so Ally vs Enemy stays clear even at 100% green HP
        if (_teamRimImage == null)
        {
            var rimGo = CreateIgnoredOverlay("TeamRim", _barRect, new Vector2(-1.6f, -1.6f), new Vector2(1.6f, 1.6f));
            rimGo.transform.SetAsFirstSibling();
            _teamRimImage = rimGo.AddComponent<Image>();
            _teamRimImage.sprite = whiteSpr;
            _teamRimImage.raycastTarget = false;

            // Inner dark mask so TeamRim appears purely as a crisp 1.6px outer border
            var maskBg = CreateIgnoredOverlay("InnerFrameBg", rimGo.transform as RectTransform, new Vector2(1.6f, 1.6f), new Vector2(-1.6f, -1.6f));
            var innerImg = maskBg.AddComponent<Image>();
            innerImg.sprite = whiteSpr;
            innerImg.color = new Color(0.04f, 0.04f, 0.06f, 1f);
            innerImg.raycastTarget = false;

            // Crisp team diamond/pip on the left edge of the HP bar
            var pipGo = new GameObject("TeamPip", typeof(RectTransform));
            pipGo.layer = _barRect.gameObject.layer;
            pipGo.transform.SetParent(rimGo.transform, false);
            var pipRt = pipGo.GetComponent<RectTransform>();
            pipRt.anchorMin = new Vector2(0f, 0.5f);
            pipRt.anchorMax = new Vector2(0f, 0.5f);
            pipRt.sizeDelta = new Vector2(6.5f, 6.5f);
            pipRt.anchoredPosition = new Vector2(-4.2f, 0f);
            pipRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _teamPipImage = pipGo.AddComponent<Image>();
            _teamPipImage.sprite = whiteSpr;
            _teamPipImage.raycastTarget = false;
        }

        // 2. Full-bar white impact flash overlay
        if (_flashOverlayImage == null)
        {
            var flashGo = CreateIgnoredOverlay("HitFlashOverlay", _barRect, Vector2.zero, Vector2.zero);
            _flashOverlayImage = flashGo.AddComponent<Image>();
            _flashOverlayImage.sprite = whiteSpr;
            _flashOverlayImage.raycastTarget = false;
            _flashOverlayImage.enabled = false;
        }

        // 3. Sparkle container for heal motes
        if (_sparkleLayer == null)
        {
            var spGo = CreateIgnoredOverlay("HealSparkleLayer", _barRect, Vector2.zero, Vector2.zero);
            _sparkleLayer = spGo.GetComponent<RectTransform>();
        }

        _flashOverlayImage.transform.SetAsLastSibling();
        _sparkleLayer.SetAsLastSibling();
    }

    private static GameObject CreateIgnoredOverlay(string name, RectTransform parent, Vector2 offsetMin, Vector2 offsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        rt.localScale = Vector3.one;

        var le = go.AddComponent<LayoutElement>();
        le.ignoreLayout = true;
        return go;
    }

    private void ResetTransformImmediate()
    {
        if (_barRect == null || !_baseTransformCaptured)
            return;

        _barRect.anchoredPosition = _baseAnchoredPos;
        _barRect.localScale = _baseLocalScale;
    }

    private void ClearSlots()
    {
        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i]?.root != null)
                Destroy(_slots[i].root);
        }
        _slots.Clear();
    }

    private void OnDisable()
    {
        ResetTransformImmediate();
        for (int i = _activeSparkles.Count - 1; i >= 0; i--)
        {
            if (_activeSparkles[i]?.rect != null)
                Destroy(_activeSparkles[i].rect.gameObject);
        }
        _activeSparkles.Clear();
    }

    // ── Procedural Sprites (zero external asset dependency) ───────────────────

    private static Sprite GetOrCreateWhiteSprite()
    {
        if (_proceduralWhiteSprite != null)
            return _proceduralWhiteSprite;

        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
        {
            name = "UnitBarWhiteTex",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        var pixels = new Color32[16];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(pixels);
        tex.Apply(false, true);

        _proceduralWhiteSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 16f);
        return _proceduralWhiteSprite;
    }

    private static Sprite GetOrCreateSparkleSprite()
    {
        if (_proceduralSparkleSprite != null)
            return _proceduralSparkleSprite;

        const int size = 17;
        const float center = (size - 1) * 0.5f;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "UnitBarSparkleTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var colors = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs(x - center) / center;
                float dy = Mathf.Abs(y - center) / center;

                // Crisp 4-point star glint + soft glowing core
                float starAxis = Mathf.Max(
                    Mathf.Clamp01(1f - dx * 1.1f) * Mathf.Pow(Mathf.Clamp01(1f - dy), 3.4f),
                    Mathf.Clamp01(1f - dy * 1.1f) * Mathf.Pow(Mathf.Clamp01(1f - dx), 3.4f));
                float core = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 1.65f);
                float alpha = Mathf.Clamp01(starAxis + core * 0.85f);

                colors[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(colors);
        tex.Apply(false, true);

        _proceduralSparkleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
        return _proceduralSparkleSprite;
    }
}
