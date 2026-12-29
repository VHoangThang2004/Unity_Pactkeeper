using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class ClientCameraController : MonoBehaviour
{
    [Header("Move")]
    public float moveSpeed = 10f;
    public float fastMultiplier = 2f;

    [Header("Zoom (Orthographic)")]
    public float zoomSpeed = 5f;
    public float minZoom = 5f;
    public float maxZoom = 8f;

    [Header("Glide")]
    [Tooltip("Seconds for an eased camera move (focus on an event / return after resolve). 0 = teleport.")]
    public float glideTime = 0.35f;

    [Header("Bounds")]
    [SerializeField] private BoxCollider2D boundsCollider;

    [Header("Camera")]
    [SerializeField] public Camera cam;

    [Header("Board framing")]
    [Tooltip("Share of the screen height covered by the top bars / the bottom skill panel, and of the width kept free at the left / covered by the goal box and buttons at the right.")]
    [SerializeField] private float topCover = 0.17f, bottomCover = 0.24f, leftCover = 0.02f, rightCover = 0.17f;
    private Bounds? board;

    /// The playable tiles. Automatic moves keep them clear of the bars when they fit on screen.
    public void SetBoard(Bounds tiles) => board = tiles;

    // Active glide (eased, fixed duration so it always settles cleanly)
    private bool gliding;
    private float glideT;
    private Vector3 glideFromPos, glideToPos;
    private float glideFromSize, glideToSize;

    public bool IsGliding => gliding;

    // Screen shake: an offset layered on top of glide + clamp, removed again before the next frame's logic
    private float shakeTimeLeft, shakeDuration, shakeMagnitude;
    private Vector3 shakeOffset;

    /// Decaying random jolt. Overlapping calls keep the stronger one.
    public void Shake(float duration, float magnitude)
    {
        if (magnitude < shakeMagnitude * (shakeTimeLeft / Mathf.Max(0.0001f, shakeDuration))) return;
        shakeDuration = shakeTimeLeft = Mathf.Max(0.01f, duration);
        shakeMagnitude = magnitude;
    }

    void Start()
    {
        if (cam == null)
            cam = Camera.main;

        cam.orthographic = true;
        CenterOn(new Vector3(0f, 0f, -10f), instant: true);
        Zoom(minZoom);
        // cam.orthographicSize = 6f;
    }
    void Update()
    {
        transform.position -= shakeOffset; // work on the un-shaken position
        shakeOffset = Vector3.zero;

        if (gliding)
        {
            glideT += Time.deltaTime / glideTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(glideT));
            transform.position = Vector3.Lerp(glideFromPos, glideToPos, k);
            cam.orthographicSize = Mathf.Lerp(glideFromSize, glideToSize, k);
            if (glideT >= 1f) gliding = false;
        }
        ClampPosition();

        if (shakeTimeLeft > 0f)
        {
            shakeTimeLeft -= Time.deltaTime;
            float strength = shakeMagnitude * Mathf.Clamp01(shakeTimeLeft / shakeDuration); // linear decay
            shakeOffset = (Vector3)(Random.insideUnitCircle * strength);
            transform.position += shakeOffset;
        }
    }
    public void Move(Vector2 input, bool isFast)
    {
        if (input == Vector2.zero) return;
        gliding = false; // player input always wins over an automatic glide

        float speed = moveSpeed;

        if (isFast)
            speed *= fastMultiplier;

        Vector3 dir = new Vector3(input.x, input.y, 0f);

        transform.position += dir * speed * Time.deltaTime;
    }

    public void Zoom(float zoomInput)
    {
        if (Mathf.Abs(zoomInput) < 0.01f) return;
        gliding = false;

        cam.orthographicSize -= zoomInput * zoomSpeed * 0.01f;
        cam.orthographicSize = Mathf.Clamp(cam.orthographicSize, minZoom, maxZoom);
    }

    void OnDrawGizmos()
    {
        if (boundsCollider == null) return;

        // Draw map bounds
        Gizmos.color = Color.green;
        Bounds bounds = boundsCollider.bounds;
        Gizmos.DrawWireCube(bounds.center, bounds.size);

        // Draw camera view
        if (cam != null)
        {
            Gizmos.color = Color.yellow;

            float camHeight = cam.orthographicSize * 2f;
            float camWidth = camHeight * cam.aspect;

            Vector3 camSize = new Vector3(camWidth, camHeight, 0f);
            Gizmos.DrawWireCube(cam.transform.position, camSize);
        }
    }

    // Non-blocking: starts an eased move (player-driven callers like unit select / command log).
    public void CenterOn(Vector3 worldPos, bool instant = false)
    {
        StartGlide(cam != null ? KeepBoardClear(worldPos) : worldPos, cam != null ? cam.orthographicSize : 0f, instant);
    }

    // Blocking: effect visuals yield on this so their animation starts only once the camera has arrived.
    public IEnumerator GlideTo(Vector3 worldPos)
    {
        CenterOn(worldPos);
        while (gliding) yield return null;
    }

    public (Vector3 pos, float size) GetView() => (transform.position - shakeOffset, cam.orthographicSize);

    // Calm return to a saved view (position + zoom), e.g. after a resolve replay.
    public IEnumerator ReturnTo((Vector3 pos, float size) view)
    {
        StartGlide(view.pos, view.size, false);
        while (gliding) yield return null;
    }

    void StartGlide(Vector3 worldPos, float size, bool instant)
    {
        if (cam == null) // before Start(): nothing to ease yet
        {
            transform.position = new Vector3(worldPos.x, worldPos.y, transform.position.z);
            return;
        }

        // Clamp the destination up front so the glide never stalls against the bounds while its timer runs
        Vector3 target = ClampPoint(new Vector3(worldPos.x, worldPos.y, transform.position.z), size);

        bool alreadyThere = (target - transform.position).sqrMagnitude < 0.0001f && Mathf.Abs(size - cam.orthographicSize) < 0.001f;
        if (instant || glideTime <= 0f || alreadyThere)
        {
            gliding = false;
            transform.position = target;
            cam.orthographicSize = size;
            return;
        }

        glideFromPos = transform.position;
        glideToPos = target;
        glideFromSize = cam.orthographicSize;
        glideToSize = size;
        glideT = 0f;
        gliding = true;
    }

    Vector3 KeepBoardClear(Vector3 pos)
    {
        if (board == null) return pos;
        Bounds b = board.Value;
        float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
        pos.x = KeepClear(pos.x, b.min.x, b.max.x, halfW, leftCover, rightCover);
        pos.y = KeepClear(pos.y, b.min.y, b.max.y, halfH, bottomCover, topCover);
        return pos;
    }

    // Camera centre on one axis so that min..max stays between the covered edges; unchanged if it can't fit
    static float KeepClear(float centre, float min, float max, float half, float coverLow, float coverHigh)
    {
        float lowest = max - half + coverHigh * 2f * half;
        float highest = min + half - coverLow * 2f * half;
        return lowest <= highest ? Mathf.Clamp(centre, lowest, highest) : centre;
    }

    void ClampPosition()
    {
        if (cam == null) return;
        transform.position = ClampPoint(transform.position, cam.orthographicSize);
    }

    Vector3 ClampPoint(Vector3 pos, float orthoSize)
    {
        if (boundsCollider == null || cam == null) return pos;

        Bounds bounds = boundsCollider.bounds;
        float camHeight = orthoSize;
        float camWidth = cam.aspect * camHeight;

        pos.x = Mathf.Clamp(pos.x, bounds.min.x + camWidth, bounds.max.x - camWidth);
        pos.y = Mathf.Clamp(pos.y, bounds.min.y + camHeight, bounds.max.y - camHeight);
        return pos;
    }
}
