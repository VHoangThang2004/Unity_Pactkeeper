using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// SRPG/Setup Turn Clock: in the open 5_ClientMatch scene, puts the TurnClock between the two ready bars, moves my side left
/// and the enemy's right to make room, wires ClientVisualController.turnClock, EyesCanvasUI.turnClock and the clock's two eyes,
/// and gives the pause overlay its blurred background (EyesPanel/BG_Blur with PauseBlur). Deletes what they replaced: the
/// hanging sign (instant counter + turn text), the overlay's old clock, counter and turn text, its vignette and hazes.
/// Safe to re-run: an existing clock is kept where it is, and nothing moves twice.
/// </summary>
public static class TurnClockSetup
{
    const float ArtPixel = 4f;           // canvas units per art pixel
    const float Size = 46 * ArtPixel;    // TurnClock is 46 art pixels
    const float CentreY = -66f;          // middle of ready bar + timer bar, from the panel's top

    [MenuItem("SRPG/Setup Turn Clock")]
    public static void Run()
    {
        var vc = Object.FindAnyObjectByType<ClientVisualController>(FindObjectsInactive.Include);
        if (vc == null || vc.myInstantStatus == null)
        {
            EditorUtility.DisplayDialog("Setup Turn Clock", "Open the 5_ClientMatch scene first (no ClientVisualController with its eyes wired).", "OK");
            return;
        }

        var so = new SerializedObject(vc);
        var clockProp = so.FindProperty("turnClock");
        if (clockProp.objectReferenceValue == null)
        {
            Transform panel = vc.myInstantStatus.transform.parent; // TopQueuePanel
            var go = new GameObject("TurnClock", typeof(RectTransform), typeof(RawImage), typeof(TurnClock));
            Undo.RegisterCreatedObjectUndo(go, "Setup Turn Clock");
            go.transform.SetParent(panel, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, CentreY);
            rt.sizeDelta = new Vector2(Size, Size);
            go.GetComponent<RawImage>().raycastTarget = false;

            // Open the gap: my side (Team…) goes left, the enemy's (Enemy…) right
            foreach (Transform child in panel)
            {
                float dx = child.name.StartsWith("Team") ? -Size / 2f : child.name.StartsWith("Enemy") ? Size / 2f : 0f;
                if (dx == 0f || child is not RectTransform crt) continue;
                Undo.RecordObject(crt, "Setup Turn Clock");
                crt.anchoredPosition += new Vector2(dx, 0f);
            }
            clockProp.objectReferenceValue = go.GetComponent<TurnClock>();
            so.ApplyModifiedProperties();
        }

        // TopQueuePanel's own see-through white strip was hidden under the bars; the gap would show it behind the clock.
        // Fully transparent instead of off, so it still catches clicks on the top row as before.
        var strip = vc.myInstantStatus.transform.parent.GetComponent<Image>();
        if (strip != null && strip.color.a > 0f)
        {
            Undo.RecordObject(strip, "Setup Turn Clock");
            var c = strip.color;
            c.a = 0f;
            strip.color = c;
        }

        // The eyes it twitches when the turn comes (back) to a team
        var clockSo = new SerializedObject(clockProp.objectReferenceValue);
        clockSo.FindProperty("myEye").objectReferenceValue = vc.myInstantStatus;
        clockSo.FindProperty("enemyEye").objectReferenceValue = vc.enemyInstantStatus;
        clockSo.ApplyModifiedProperties();

        // The pause overlay lifts it to the middle while time flows
        var overlay = Object.FindAnyObjectByType<EyesCanvasUI>(FindObjectsInactive.Include);
        if (overlay != null && overlay.turnClock != clockProp.objectReferenceValue)
        {
            Undo.RecordObject(overlay, "Setup Turn Clock");
            overlay.turnClock = (TurnClock)clockProp.objectReferenceValue;
        }

        // The pause overlay's background: a blurred copy of the board (PauseBlur), instead of solid black + an opaque green
        // vignette + hazes, which hid the whole board
        if (overlay != null && overlay.panelRoot != null)
        {
            Transform panel = overlay.panelRoot.transform;
            if (panel.Find("BG_Blur") == null)
            {
                var go = new GameObject("BG_Blur", typeof(RectTransform), typeof(RawImage), typeof(PauseBlur));
                Undo.RegisterCreatedObjectUndo(go, "Setup Turn Clock");
                go.transform.SetParent(panel, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                go.GetComponent<RawImage>().raycastTarget = false;
            }
            panel.Find("BG_Blur").SetSiblingIndex(0); // behind the eyes
            foreach (var old in new[] { "BG_Vignette", "BG_HazeLeft", "BG_HazeRight", "Clock", "FlowText", "TurnText" })
                Delete(panel.Find(old));

            // The hanging sign the clock replaced (EyesPanel and NormalComponents share MatchSessionCanvas)
            foreach (var old in new[] { "NormalComponents/InstantCounterBackground", "NormalComponents/InstantImg" })
                Delete(panel.parent.Find(old));
            var black = panel.GetComponent<Image>(); // see-through, but it still blocks clicks during the sequence
            if (black != null && black.color.a > 0f)
            {
                Undo.RecordObject(black, "Setup Turn Clock");
                var c = black.color;
                c.a = 0f;
                black.color = c;
            }
        }

        EditorSceneManager.MarkSceneDirty(vc.gameObject.scene);
        Debug.Log("[TurnClockSetup] Turn clock placed and wired. Save the scene.");
    }

    static void Delete(Transform t)
    {
        if (t == null) return;
        Debug.Log($"[TurnClockSetup] Deleted {t.name}");
        Undo.DestroyObjectImmediate(t.gameObject);
    }
}
