using UnityEngine;

/// <summary>
/// The "attack queued" aura: an outline that copies the unit body's current animation frame, so it always moves with it.
/// Lives on a child of the body sprite (position, facing and hops come for free), one sorting order behind it.
/// Colour = this SpriteRenderer's colour. Thickness = the UnitAuraOutline material.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class UnitAuraOutline : MonoBehaviour
{
    [Tooltip("Pulses per second. 0 = steady glow")]
    [SerializeField] private float pulseSpeed = 0.8f;
    [Tooltip("Brightness at the dimmest point of the pulse")]
    [Range(0f, 1f)]
    [SerializeField] private float pulseMin = 0.5f;

    private SpriteRenderer self, body;
    private float fullAlpha;

    void Awake()
    {
        self = GetComponent<SpriteRenderer>();
        body = transform.parent != null ? transform.parent.GetComponent<SpriteRenderer>() : null;
        fullAlpha = self.color.a;
    }

    void OnEnable() => LateUpdate(); // never show a stale frame when switched on

    // After the Animator has picked this frame's sprite
    void LateUpdate()
    {
        if (body == null) return;
        self.sprite = body.sprite;

        float wave = 0.5f + 0.5f * Mathf.Cos(Time.time * pulseSpeed * 2f * Mathf.PI);
        Color c = self.color;
        c.a = fullAlpha * Mathf.Lerp(pulseMin, 1f, wave);
        self.color = c;
    }
}
