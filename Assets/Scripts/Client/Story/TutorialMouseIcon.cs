using UnityEngine;
using UnityEngine.UI;

/// <summary>A small mouse picture with the button to press in gold. It glows twice, rests, and starts again.</summary>
public class TutorialMouseIcon : MonoBehaviour
{
    public enum Press { None, Left, Right }

    private const float Pulse = 0.45f, Rest = 0.9f; // seconds; two pulses, then the rest

    private Image _button, _glow;

    public static TutorialMouseIcon Create(RectTransform parent, float scale)
    {
        Image body = NewImage("MouseIcon", parent, "UI/Tutorial/UI_Tutorial_Mouse", scale);
        var icon = body.gameObject.AddComponent<TutorialMouseIcon>();
        icon._button = NewImage("Button", body.rectTransform, "UI/Tutorial/UI_Tutorial_MouseButton", scale); // same picture size, only the button drawn
        icon._glow = NewImage("Glow", body.rectTransform, "UI/Tutorial/UI_Tutorial_MouseGlow", scale); // drawn only around the mouse
        return icon;
    }

    private static Image NewImage(string name, RectTransform parent, string sprite, float scale)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.sprite = Resources.Load<Sprite>(sprite);
        image.raycastTarget = false;
        image.rectTransform.sizeDelta = image.sprite.rect.size * scale;
        return image;
    }

    public void Show(Press press)
    {
        gameObject.SetActive(press != Press.None);
        _button.rectTransform.localScale = new Vector3(press == Press.Right ? -1f : 1f, 1f, 1f); // drawn for the left button
    }

    private void Update()
    {
        float t = Time.unscaledTime % (2f * Pulse + Rest);
        float glow = t < 2f * Pulse ? Mathf.Sin(t % Pulse / Pulse * Mathf.PI) : 0f;
        _glow.color = new Color(1f, 1f, 1f, glow);
        _button.color = Color.Lerp(new Color(1f, 0.85f, 0.6f), Color.white, glow); // stays gold while resting, so left or right is always readable
    }
}
