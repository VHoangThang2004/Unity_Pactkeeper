using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PatternInfo : MonoBehaviour
{
    private static readonly Color32 EmptyCellFillColor   = new Color32(0x2B, 0x27, 0x24, 0xFF); // #2B2724
    private static readonly Color32 EmptyCellBorderColor = new Color32(0x46, 0x3E, 0x38, 0xFF); // #463E38
    private static readonly Color32 SelfGoldColor        = new Color32(0xD4, 0xAF, 0x37, 0xFF); // #D4AF37
    private static readonly Color32 RangeBlueColor       = new Color32(0x3B, 0x82, 0xF6, 0xFF); // #3B82F6
    private static readonly Color32 AoeEmberColor        = new Color32(0xE0, 0x5A, 0x3A, 0xFF); // #E05A3A
    private static readonly Color32 LegendInkColor       = new Color32(0x2B, 0x1B, 0x12, 0xFF); // #2B1B12

    private static Sprite _borderedCellSprite;

    [SerializeField] public Transform cellListContainer;
    [SerializeField] public GameObject singleCellPrefab;
    [SerializeField] public GameObject centerCellPrefab;

    private readonly List<Image> cells = new List<Image>();
    private GameObject _legendRoot;

    public void Init(List<Vector2Int> patternCells, bool isTargetPattern)
    {
        cells.Clear();
        if (cellListContainer == null)
            return;

        for (int i = cellListContainer.childCount - 1; i >= 0; i--)
            Destroy(cellListContainer.GetChild(i).gameObject);

        Color32 activeColor = isTargetPattern ? RangeBlueColor : AoeEmberColor;
        Sprite pixelEmpty = PactkeeperUISpriteKit.GridCellEmpty;
        Sprite pixelSelf  = PactkeeperUISpriteKit.GridCellSelf;
        Sprite pixelActive = isTargetPattern ? PactkeeperUISpriteKit.GridCellRange : PactkeeperUISpriteKit.GridCellAoE;
        bool usePixelCells = pixelEmpty != null && pixelSelf != null && pixelActive != null;
        Sprite fallbackSprite = usePixelCells ? null : GetOrCreateBorderedCellSprite();

        const int size = 7;
        const int center = size / 2; // 3

        var patternSet = new HashSet<Vector2Int>();
        if (patternCells != null)
        {
            for (int i = 0; i < patternCells.Count; i++)
                patternSet.Add(new Vector2Int(patternCells[i].x, patternCells[i].y));
        }

        for (int row = size - 1; row >= 0; row--)
        {
            for (int col = 0; col < size; col++)
            {
                bool isCenter = col == center && row == center;
                var go = Instantiate(isCenter ? centerCellPrefab : singleCellPrefab, cellListContainer);
                var img = go.GetComponent<Image>();
                if (img != null)
                {
                    img.raycastTarget = false;
                    cells.Add(img);

                    int offsetX = col - center;
                    int offsetY = row - center;
                    bool inPattern = patternSet.Contains(new Vector2Int(offsetX, offsetY));

                    if (usePixelCells)
                    {
                        img.type = Image.Type.Simple;
                        img.color = Color.white;
                        if (isCenter)
                        {
                            img.sprite = pixelSelf;
                            var mark = go.transform.Find("TargetMark")?.GetComponent<Image>();
                            if (mark != null)
                            {
                                mark.raycastTarget = false;
                                mark.color = inPattern ? activeColor : new Color32(0x1B, 0x14, 0x0E, 0x00);
                            }
                        }
                        else
                        {
                            img.sprite = inPattern ? pixelActive : pixelEmpty;
                        }
                    }
                    else
                    {
                        img.sprite = fallbackSprite;
                        img.type = Image.Type.Sliced;
                        if (isCenter)
                        {
                            img.color = SelfGoldColor;
                            var mark = go.transform.Find("TargetMark")?.GetComponent<Image>();
                            if (mark != null)
                            {
                                mark.raycastTarget = false;
                                mark.color = inPattern ? activeColor : new Color32(0x1B, 0x14, 0x0E, 0xD8);
                            }
                        }
                        else
                        {
                            img.color = inPattern ? activeColor : EmptyCellFillColor;
                        }
                    }
                }
            }
        }

        EnsureLegend();
    }

    private void EnsureLegend()
    {
        if (_legendRoot != null)
            return;

        // Place compact 1-line legend directly below the pattern grid
        Transform legendParent = transform;
        _legendRoot = new GameObject("PatternLegend", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        _legendRoot.transform.SetParent(legendParent, false);

        var rt = _legendRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot     = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -20f);
        rt.sizeDelta = new Vector2(0f, 24f);

        var hlg = _legendRoot.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 14f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        CreateLegendChip(_legendRoot.transform, SelfGoldColor,  "Self");
        CreateLegendChip(_legendRoot.transform, RangeBlueColor, "Range");
        CreateLegendChip(_legendRoot.transform, AoeEmberColor,  "AoE");
    }

    private static void CreateLegendChip(Transform parent, Color32 swatchColor, string labelText)
    {
        var chip = new GameObject($"Legend_{labelText}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        chip.transform.SetParent(parent, false);

        var chlg = chip.GetComponent<HorizontalLayoutGroup>();
        chlg.spacing = 5f;
        chlg.childAlignment = TextAnchor.MiddleLeft;
        chlg.childControlWidth = false;
        chlg.childControlHeight = false;

        var csf = chip.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var swatch = new GameObject("Swatch", typeof(RectTransform), typeof(Image), typeof(Outline));
        swatch.transform.SetParent(chip.transform, false);
        var srt = swatch.GetComponent<RectTransform>();
        srt.sizeDelta = new Vector2(14f, 14f);
        var sImg = swatch.GetComponent<Image>();
        Sprite swatchSpr = labelText == "Self" ? PactkeeperUISpriteKit.GridCellSelf
            : labelText == "Range" ? PactkeeperUISpriteKit.GridCellRange
            : PactkeeperUISpriteKit.GridCellAoE;
        if (swatchSpr != null)
        {
            sImg.sprite = swatchSpr;
            sImg.color = Color.white;
            swatch.GetComponent<Outline>().enabled = false;
        }
        else
        {
            sImg.color = swatchColor;
            var sOut = swatch.GetComponent<Outline>();
            sOut.effectColor = EmptyCellBorderColor;
            sOut.effectDistance = new Vector2(1f, -1f);
        }
        sImg.raycastTarget = false;

        var lbl = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lbl.transform.SetParent(chip.transform, false);
        var lrt = lbl.GetComponent<RectTransform>();
        lrt.sizeDelta = new Vector2(46f, 20f);
        var tmp = lbl.GetComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = labelText;
        tmp.fontSize = 14.5f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = LegendInkColor;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
    }

    private static Sprite GetOrCreateBorderedCellSprite()
    {
        if (_borderedCellSprite != null)
            return _borderedCellSprite;

        const int s = 16;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        // White interior tinted by Image.color; subtle darker edge for #463E38-style grid definition
        var inner = new Color32(255, 255, 255, 255);
        var edge  = new Color32(180, 170, 162, 255);
        var pixels = new Color32[s * s];

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                bool onBorder = x == 0 || x == s - 1 || y == 0 || y == s - 1;
                pixels[y * s + x] = onBorder ? edge : inner;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        _borderedCellSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 16f, 0, SpriteMeshType.FullRect, new Vector4(2, 2, 2, 2));
        return _borderedCellSprite;
    }
}