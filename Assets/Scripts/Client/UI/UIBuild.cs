using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Small helpers to build UI in code. Positions are from the parent's top left corner, y down, like in the mockups.</summary>
public static class UIBuild
{
    public static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(width, height);
        return rt;
    }

    /// <summary>A rect that fills its parent and turns around its middle.</summary>
    public static RectTransform Fill(string name, Transform parent, float inset = 0f)
    {
        RectTransform rt = Rect(name, parent, 0f, 0f, 0f, 0f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.one * inset;
        rt.offsetMax = Vector2.one * -inset;
        return rt;
    }

    public static Image Picture(RectTransform rect, Sprite sprite, bool keepShape = false)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.enabled = sprite != null;
        image.preserveAspect = keepShape;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>A flat box with an edge. The returned image is the edge.</summary>
    public static Image Box(string name, Transform parent, float x, float y, float width, float height, Color fill, Color edge, float edgeWidth = 2f)
    {
        var box = Rect(name, parent, x, y, width, height).gameObject.AddComponent<Image>();
        box.color = edge;
        box.raycastTarget = false;
        var inside = Fill("Fill", box.transform, edgeWidth).gameObject.AddComponent<Image>();
        inside.color = fill;
        inside.raycastTarget = false;
        return box;
    }

    public static TextMeshProUGUI Text(string name, Transform parent, float x, float y, float width, float height, string content, float size,
        Color color, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, float minSize = 12f)
    {
        var text = Rect(name, parent, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        text.color = color;
        text.alignment = align;
        text.enableAutoSizing = true; // shrinks instead of being cut off
        text.fontSizeMin = minSize;
        text.fontSizeMax = size;
        text.raycastTarget = false;
        text.text = content;
        return text;
    }

    /// <summary>The one back button of the game: top left corner of a full screen, with the name of the screen beside it.</summary>
    public static Image BackButton(RectTransform rect, string screenName = null)
    {
        rect.localScale = Vector3.one;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(24f, -16f);
        rect.sizeDelta = new Vector2(72f, 72f);

        if (!rect.TryGetComponent(out Image image)) image = rect.gameObject.AddComponent<Image>();
        image.sprite = PactkeeperUISpriteKit.ArrowLeft;
        image.type = Image.Type.Simple;
        image.color = Color.white;

        if (rect.TryGetComponent(out Button button))
        {
            button.transition = Selectable.Transition.ColorTint;
            button.targetGraphic = image;
        }
        if (screenName != null)
            Text("ScreenName", rect, 88f, 8f, 500f, 56f, screenName, 40f, new Color32(0xFF, 0xF3, 0xD6, 0xFF), TextAlignmentOptions.MidlineLeft);
        return image;
    }

    public static Button Button(Graphic target, Action onClick)
    {
        target.raycastTarget = true;
        var button = target.gameObject.AddComponent<Button>();
        button.targetGraphic = target;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => onClick());
        // The auto binder only finds buttons that exist when the scene opens. Last, so the click sound stays silent if onClick played its own
        button.gameObject.AddComponent<AutoUIButtonAudioHook>().Init(button, ClientUIAudioAutoBinder.ShouldPlayHoverSfx(button));
        return button;
    }

    /// <summary>A copy of the picture with other colours. Made through the graphics card, because UI textures can't be read directly.</summary>
    public static Sprite Repaint(Sprite art, Func<Color32, Color32> change)
    {
        var rt = RenderTexture.GetTemporary(art.texture.width, art.texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(art.texture, rt);
        var before = RenderTexture.active;
        RenderTexture.active = rt;
        var copy = new Texture2D((int)art.rect.width, (int)art.rect.height, TextureFormat.RGBA32, false) { filterMode = art.texture.filterMode };
        copy.ReadPixels(art.rect, 0, 0, false);
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(rt);

        var pixels = copy.GetPixels32();
        for (int i = 0; i < pixels.Length; i++) pixels[i] = change(pixels[i]);
        copy.SetPixels32(pixels);
        copy.Apply();
        return Sprite.Create(copy, new Rect(0, 0, copy.width, copy.height), new Vector2(0.5f, 0.5f), art.pixelsPerUnit);
    }

    public static void Clear(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            GameObject child = parent.GetChild(i).gameObject;
            child.SetActive(false); // Destroy waits until the end of the frame
            UnityEngine.Object.Destroy(child);
        }
    }
}

/// <summary>Tells when the mouse is over this object, without taking clicks or scrolling away from it.</summary>
public class PointerOver : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public Action<bool> changed;

    public void OnPointerEnter(PointerEventData eventData) => changed(true);
    public void OnPointerExit(PointerEventData eventData) => changed(false);
}

/// <summary>Clicks on the &lt;link="…"&gt; parts of the text on the same object.</summary>
public class TextLinks : MonoBehaviour, IPointerClickHandler
{
    public Action<string> clicked;

    public void OnPointerClick(PointerEventData eventData)
    {
        var text = GetComponent<TextMeshProUGUI>();
        int i = TMP_TextUtilities.FindIntersectingLink(text, eventData.position, eventData.pressEventCamera);
        if (i >= 0) clicked(text.textInfo.linkInfo[i].GetLinkID());
    }
}
