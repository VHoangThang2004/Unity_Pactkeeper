using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The big card on the Units screen: the character's picture, and its class card on the back. A click turns it around.
/// The turn has real depth because the screen's canvas is drawn by a perspective camera.
/// </summary>
public class UnitFlipCard : MonoBehaviour
{
    public const float Width = 468f, Height = 780f;
    private const float FlipTime = 0.7f;
    private const float Lift = 0.04f; // how much bigger it gets halfway

    private static readonly Color NameColor = new Color32(0xF2, 0xEC, 0xE0, 255), SmallColor = new Color32(0xC9, 0xBF, 0xAE, 255);

    private RectTransform _turn;
    private GameObject _front, _back;
    private Image _art, _classCard, _frontSign, _backSign;
    private TextMeshProUGUI _name, _frontClass, _backClass;
    private Canvas _canvas;
    private bool _showsBack;
    private Coroutine _flip;

    public static UnitFlipCard Create(Transform parent, float x, float y, Sprite frontFrame, Sprite backFrame, Sprite shadow)
    {
        var card = UIBuild.Rect("UnitFlipCard", parent, x, y, Width, Height).gameObject.AddComponent<UnitFlipCard>();
        card.Build(frontFrame, backFrame, shadow);
        return card;
    }

    /// <summary>Shows a unit, front side up. Without a character picture the class card is the front, and the card does not turn.</summary>
    public void Show(Sprite art, Sprite classCard, Sprite classSign, string characterName, string classNames)
    {
        _flip = null;
        StopAllCoroutines();
        _showsBack = false;
        Pose(0f);

        SetPicture(_art, art != null ? art : classCard);
        SetPicture(_classCard, classCard);
        SetPicture(_frontSign, classSign);
        SetPicture(_backSign, classSign);
        _name.text = characterName;
        _frontClass.text = classNames;
        _backClass.text = classNames;
        GetComponent<Button>().interactable = art != null && classCard != null;
    }

    private static void SetPicture(Image image, Sprite sprite)
    {
        image.sprite = sprite;
        image.enabled = sprite != null;
    }

    private void OnDisable()
    {
        // Disabling stops the turn: never stay half turned
        _flip = null;
        if (_turn != null) Pose(_showsBack ? 180f : 0f);
    }

    private void Flip()
    {
        if (_flip != null) return;
        _flip = StartCoroutine(Turn());
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUI(UISfxType.CardFlip);
    }

    private IEnumerator Turn()
    {
        yield return TurnOver(FlipTime, Lift);
        _flip = null;
    }

    /// <summary>Turns the card to its other side. The gacha reveal turns it slower and lifts it more.</summary>
    public IEnumerator TurnOver(float seconds, float lift)
    {
        float from = _showsBack ? 180f : 0f;
        _showsBack = !_showsBack;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
        {
            Pose(from + 180f * Mathf.SmoothStep(0f, 1f, t), 1f + lift * Mathf.Sin(t * Mathf.PI));
            yield return null;
        }
        Pose(from + 180f);
    }

    /// <summary>Lays the card back side (class card) up, not clickable: the gacha reveal turns it itself.</summary>
    public void ShowBack()
    {
        _showsBack = true;
        Pose(180f);
        GetComponent<Image>().raycastTarget = false;
    }

    private void Pose(float angle, float scale = 1f)
    {
        _turn.localRotation = Quaternion.Euler(0f, angle, 0f);
        _turn.localScale = Vector3.one * scale;
        // The card stands left of the camera, so the side we see does not change at exactly 90 degrees
        Camera cam = _canvas != null ? _canvas.worldCamera : null;
        Vector3 view = cam != null ? _turn.position - cam.transform.position : Vector3.forward;
        bool back = Vector3.Dot(_turn.forward, view) < 0f;
        _front.SetActive(!back);
        _back.SetActive(back);
    }

    // -------------------------------------------------------
    // Build
    // -------------------------------------------------------

    private void Build(Sprite frontFrame, Sprite backFrame, Sprite shadow)
    {
        _canvas = GetComponentInParent<Canvas>().rootCanvas;
        var clickArea = gameObject.AddComponent<Image>();
        clickArea.color = Color.clear; // does not turn, so the whole card stays clickable
        UIBuild.Button(clickArea, Flip).transition = Selectable.Transition.None;

        _turn = UIBuild.Fill("Turn", transform);
        UIBuild.Picture(UIBuild.Rect("Shadow", _turn, -50f, -46f, 568f, 900f), shadow);

        _front = UIBuild.Fill("Front", _turn).gameObject;
        _art = UIBuild.Picture(UIBuild.Fill("Art", _front.transform, 3f), null);
        UIBuild.Picture(UIBuild.Fill("Frame", _front.transform), frontFrame);
        _frontSign = UIBuild.Picture(UIBuild.Rect("Sign", _front.transform, 21f, 21f, 34f, 34f), null);
        _name = UIBuild.Text("Name", _front.transform, 24f, 700f, 420f, 38f, "", 32f, NameColor, TextAlignmentOptions.BottomLeft);
        _frontClass = SmallText("Class", _front.transform, 24f, 738f, 420f, TextAlignmentOptions.TopLeft);

        _back = UIBuild.Fill("Back", _turn).gameObject;
        _back.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        _classCard = UIBuild.Picture(UIBuild.Fill("ClassCard", _back.transform, 3f), null);
        UIBuild.Picture(UIBuild.Fill("Frame", _back.transform), backFrame);
        _backSign = UIBuild.Picture(UIBuild.Rect("Sign", _back.transform, 217f, 664f, 34f, 34f), null);
        foreach (float x in new[] { 28f, 394f })
            UIBuild.Rect("Line", _back.transform, x, 719f, 46f, 1f).gameObject.AddComponent<Image>().color = new Color32(0x8A, 0x7A, 0x5A, 255);
        _backClass = UIBuild.Text("ClassName", _back.transform, 84f, 700f, 300f, 38f, "", 30f, NameColor, TextAlignmentOptions.Center);
        _backClass.fontStyle = FontStyles.UpperCase;
        _backClass.characterSpacing = 12f;
        _backClass.textWrappingMode = TextWrappingModes.NoWrap;
        SmallText("Label", _back.transform, 84f, 738f, 300f, TextAlignmentOptions.Top).text = "Class";
    }

    private static TextMeshProUGUI SmallText(string name, Transform parent, float x, float y, float width, TextAlignmentOptions align)
    {
        var text = UIBuild.Text(name, parent, x, y, width, 22f, "", 17f, SmallColor, align);
        text.fontStyle = FontStyles.UpperCase;
        text.characterSpacing = 8f;
        return text;
    }
}
