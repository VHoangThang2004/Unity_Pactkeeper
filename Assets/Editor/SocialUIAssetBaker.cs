using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-click Unity Editor tool that permanently bakes the ZZZ-inspired dark-fantasy pixel UI
/// (sprites, anchors, RectTransforms, and cleaned prefab hierarchies) directly into:
///   - Assets/Scenes/3_MainMenu.unity   (FriendPanel + custom UI_Social_FriendFrame)
///   - Assets/Prefabs/UI/FriendItem.prefab
///   - Assets/Prefabs/UI/FriendRequest.prefab
///   - Assets/Prefabs/UI/FriendSearchRequest.prefab
///   - Assets/Scenes/14_Chat.unity      (preserving ornate wood/stone frames, CHAT ribbon & flags)
///   - Assets/Prefabs/UI/ChatListItem.prefab
///   - Assets/Prefabs/UI/ChatMessageItem.prefab
///
/// After running Tools -> Pactkeeper -> Apply Friend & Chat UI To Assets, every element is native
/// in Scene View / Prefab Mode and freely editable in the Inspector without runtime overrides.
/// </summary>
public static class SocialUIAssetBaker
{
    private const string MainMenuScenePath      = "Assets/Scenes/3_MainMenu.unity";
    private const string ChatScenePath          = "Assets/Scenes/14_Chat.unity";
    private const string FriendItemPrefabPath   = "Assets/Prefabs/UI/FriendItem.prefab";
    private const string FriendReqPrefabPath    = "Assets/Prefabs/UI/FriendRequest.prefab";
    private const string FriendSearchPrefabPath = "Assets/Prefabs/UI/FriendSearchRequest.prefab";
    private const string ChatListPrefabPath     = "Assets/Prefabs/UI/ChatListItem.prefab";
    private const string ChatMsgPrefabPath      = "Assets/Prefabs/UI/ChatMessageItem.prefab";

    private const string KitRoot = "Assets/Resources/UI/SocialKit/";

    private static readonly Color32 DimBackdropColor  = new Color32(0x0A, 0x07, 0x06, 0xBC);
    private static readonly Color32 ActiveTabInkColor = new Color32(0x26, 0x14, 0x08, 0xFF);
    private static readonly Color32 IdleTabCreamColor = new Color32(0xEB, 0xDC, 0xBF, 0xFF);
    private static readonly Color32 NameCreamColor    = new Color32(0xFF, 0xF6, 0xE2, 0xFF);
    private static readonly Color32 BioParchmentColor = new Color32(0xCA, 0xB7, 0x97, 0xFF);
    private static readonly Color32 GoldTextColor     = new Color32(0xFF, 0xE2, 0x8A, 0xFF);
    private static readonly Color32 MutedTextColor    = new Color32(0xC2, 0xB0, 0x94, 0xFF);
    private static readonly Color32 LevelPillBg       = new Color32(0x18, 0x11, 0x0C, 0xF2);
    private static readonly Color32 LevelPillBorder   = new Color32(0xE0, 0xB2, 0x4A, 0xFF);
    private static readonly Color32 OfflineMutedColor = new Color32(0x9A, 0x8D, 0x7E, 0xFF);
    private static readonly Color32 DividerLineColor  = new Color32(0xA8, 0x80, 0x3E, 0xB8);
    private static readonly Color32 InkBrownColor     = new Color32(0x24, 0x15, 0x0B, 0xFF);
    private static readonly Color32 TimeParchmentCol  = new Color32(0xB8, 0xA6, 0x8C, 0xE6);
    private static readonly Color32 SenderCreamColor  = new Color32(0xE8, 0xD4, 0xB0, 0xFF);
    private static readonly Color32 AvatarBorderGold  = new Color32(0xD8, 0xA8, 0x48, 0xFF);
    private static readonly Color32 AvatarBorderIron  = new Color32(0x88, 0x7E, 0x78, 0xFF);

    private sealed class KitSprites
    {
        public Sprite FriendFrame;
        public Sprite PanelWell;
        public Sprite NavActive;
        public Sprite NavIdle;
        public Sprite FriendCard;
        public Sprite ChatRowActive;
        public Sprite ChatRowIdle;
        public Sprite BtnGold;
        public Sprite BtnBronze;
        public Sprite BtnCrimson;
        public Sprite InputBox;
        public Sprite BubbleMe;
        public Sprite BubbleFriend;
        public Sprite IconSearch;
        public Sprite IconEnvelope;
        public Sprite StatusDot;
        public TMP_FontAsset Font;
    }

    [MenuItem("Tools/Pactkeeper/Apply Friend & Chat UI To Assets")]
    public static void BakeAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        string prevScenePath = SceneManager.GetActiveScene().path;

        try
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            CreateBackup();

            var kit = LoadKit();
            if (kit.FriendFrame == null || kit.PanelWell == null || kit.FriendCard == null)
            {
                EditorUtility.DisplayDialog(
                    "SocialUIAssetBaker",
                    "Missing SocialKit sprites under Assets/Resources/UI/SocialKit/. Wait for Unity to finish importing textures and try again.",
                    "OK");
                return;
            }

            BakeFriendPrefabs(kit);
            BakeChatPrefabs(kit);
            BakeMainMenuFriendScene(kit);
            BakeChatScene(kit);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (!string.IsNullOrEmpty(prevScenePath) && File.Exists(prevScenePath))
                EditorSceneManager.OpenScene(prevScenePath, OpenSceneMode.Single);

            Debug.Log("[SocialUIAssetBaker] Successfully baked Friend & Chat UI directly into scenes and prefabs! Backup saved in Temp/restore/SocialUIBake_Auto/.");
            EditorUtility.DisplayDialog(
                "Social UI Baked To Assets",
                "Done! Baked into:\n- 3_MainMenu.unity (FriendPanel + new UI_Social_FriendFrame)\n- FriendItem / FriendRequest / FriendSearchRequest prefabs\n- 14_Chat.unity (preserving ornate frames & banners)\n- ChatListItem / ChatMessageItem prefabs\n\nYou can now view and tweak everything directly in Scene View and Prefab Mode.",
                "OK");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SocialUIAssetBaker] Failed: {ex}");
            EditorUtility.DisplayDialog("SocialUIAssetBaker Error", ex.Message, "OK");
        }
    }

    // -------------------------------------------------------------------------
    // Backup & Sprite Loading
    // -------------------------------------------------------------------------

    private static void CreateBackup()
    {
        string dir = Path.Combine("Temp", "restore", "SocialUIBake_Auto");
        Directory.CreateDirectory(dir);
        string[] paths =
        {
            MainMenuScenePath, ChatScenePath,
            FriendItemPrefabPath, FriendReqPrefabPath, FriendSearchPrefabPath,
            ChatListPrefabPath, ChatMsgPrefabPath
        };
        foreach (string p in paths)
        {
            if (File.Exists(p))
                File.Copy(p, Path.Combine(dir, Path.GetFileName(p)), overwrite: true);
        }
    }

    private static KitSprites LoadKit()
    {
        return new KitSprites
        {
            FriendFrame   = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_FriendFrame.png"),
            PanelWell     = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_PanelWell.png"),
            NavActive     = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_NavTab_Active.png"),
            NavIdle       = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_NavTab_Idle.png"),
            FriendCard    = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_FriendCard.png"),
            ChatRowActive = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_ChatRow_Active.png"),
            ChatRowIdle   = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_ChatRow_Idle.png"),
            BtnGold       = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_Btn_Gold.png"),
            BtnBronze     = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_Btn_Bronze.png"),
            BtnCrimson    = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_Btn_Crimson.png"),
            InputBox      = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_InputBox.png"),
            BubbleMe      = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_Bubble_Me.png"),
            BubbleFriend  = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_Bubble_Friend.png"),
            IconSearch    = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_Icon_Search.png"),
            IconEnvelope  = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_Icon_Envelope.png"),
            StatusDot     = AssetDatabase.LoadAssetAtPath<Sprite>(KitRoot + "UI_Social_StatusDot.png"),
            Font          = TMP_Settings.defaultFontAsset
        };
    }

    // -------------------------------------------------------------------------
    // 1. Bake 3_MainMenu.unity (FriendPanel)
    // -------------------------------------------------------------------------

    private static void BakeMainMenuFriendScene(KitSprites kit)
    {
        Scene scene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
        var mgr = UnityEngine.Object.FindAnyObjectByType<FriendTabManager>(FindObjectsInactive.Include);
        if (mgr == null)
            throw new InvalidOperationException("FriendTabManager not found in 3_MainMenu.unity.");

        var so = new SerializedObject(mgr);
        var panel             = so.FindProperty("panel").objectReferenceValue as GameObject;
        var closeButton       = so.FindProperty("closeButton").objectReferenceValue as UnityEngine.UI.Button;
        var onlineCountText   = so.FindProperty("onlineCountText").objectReferenceValue as TMP_Text;
        var friendsTabButton  = so.FindProperty("friendsTabButton").objectReferenceValue as UnityEngine.UI.Button;
        var requestsTabButton = so.FindProperty("requestsTabButton").objectReferenceValue as UnityEngine.UI.Button;
        var searchTabButton   = so.FindProperty("searchTabButton").objectReferenceValue as UnityEngine.UI.Button;
        var requestsBadge     = so.FindProperty("requestsBadge").objectReferenceValue as GameObject;
        var friendsView       = so.FindProperty("friendsView").objectReferenceValue as GameObject;
        var requestsView      = so.FindProperty("requestsView").objectReferenceValue as GameObject;
        var searchView        = so.FindProperty("searchView").objectReferenceValue as GameObject;
        var searchInput       = so.FindProperty("searchInput").objectReferenceValue as TMP_InputField;
        var emptyFriendText   = so.FindProperty("emptyStateText").objectReferenceValue as TMP_Text;
        var emptyRequestsText = so.FindProperty("emptyRequestsText").objectReferenceValue as TMP_Text;
        var emptySearchText   = so.FindProperty("emptySearchText").objectReferenceValue as TMP_Text;
        var confirmPanel      = so.FindProperty("confirmPanel").objectReferenceValue as GameObject;

        if (panel == null)
            throw new InvalidOperationException("FriendTabManager.panel is null.");

        Transform root = panel.transform;

        // 1A. Replace FriendPanel outer frame with clean bespoke UI_Social_FriendFrame
        var panelImg = panel.GetComponent<UnityEngine.UI.Image>();
        if (panelImg != null && kit.FriendFrame != null)
        {
            panelImg.sprite = kit.FriendFrame;
            panelImg.type = UnityEngine.UI.Image.Type.Simple;
            panelImg.color = Color.white;
            panelImg.preserveAspect = false;
        }

        // 1B. Full-screen dim backdrop behind FriendPanel
        Transform parent = root.parent;
        if (parent != null)
        {
            GameObject dim = FindOrCreate(parent, "FriendDimBackdrop");
            dim.transform.SetSiblingIndex(root.GetSiblingIndex());
            var drt = EnsureComponent<RectTransform>(dim);
            drt.anchorMin = Vector2.zero;
            drt.anchorMax = Vector2.one;
            drt.offsetMin = Vector2.zero;
            drt.offsetMax = Vector2.zero;
            drt.localScale = Vector3.one;
            var dImg = EnsureComponent<UnityEngine.UI.Image>(dim);
            dImg.sprite = null;
            dImg.color = DimBackdropColor;
            dImg.raycastTarget = true;
            var dBtn = EnsureComponent<UnityEngine.UI.Button>(dim);
            dBtn.transition = UnityEngine.UI.Selectable.Transition.None;
            dim.SetActive(panel.activeSelf);
        }

        // Exact pixel bounds measured directly from UI_Social_FriendFrame (572x320 scaled onto 1714x957):
        //   Top riveted rail : 0..54px
        //   Clean header band: 54..161px  -> exact vertical center = -108px
        //   Gold trim divider: 167px
        //   Dark interior    : top=190px, left=64px, right=64px, bottom=62px
        const float outerPadX    = 64f;
        const float outerBottom  = 62f;
        const float topBarHeight = 190f;
        const float headerMidY   = -108f;
        const float navWidth     = 296f;
        const float colGap       = 18f;
        float rightColLeft = outerPadX + navWidth + colGap; // 378px

        // 1C. Header titles aligned on ONE crisp horizontal centerline (y = -108) inside the clean stone header band
        GameObject titleObj = FindOrCreate(root, "SocialHubTitle");
        var titleRt = EnsureComponent<RectTransform>(titleObj);
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(0f, 1f);
        titleRt.pivot = new Vector2(0f, 0.5f);
        titleRt.anchoredPosition = new Vector2(outerPadX + 12f, headerMidY);
        titleRt.sizeDelta = new Vector2(navWidth, 48f);
        titleRt.localScale = Vector3.one;
        var titleTmp = EnsureComponent<TextMeshProUGUI>(titleObj);
        if (kit.Font != null) titleTmp.font = kit.Font;
        titleTmp.text = "SOCIAL";
        titleTmp.fontSize = 32f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.color = GoldTextColor;
        titleTmp.alignment = TextAlignmentOptions.MidlineLeft;
        titleTmp.raycastTarget = false;

        GameObject secObj = FindOrCreate(root, "SectionHeaderTitle");
        var secRt = EnsureComponent<RectTransform>(secObj);
        secRt.anchorMin = new Vector2(0f, 1f);
        secRt.anchorMax = new Vector2(0f, 1f);
        secRt.pivot = new Vector2(0f, 0.5f);
        secRt.anchoredPosition = new Vector2(rightColLeft + 6f, headerMidY);
        secRt.sizeDelta = new Vector2(480f, 44f);
        secRt.localScale = Vector3.one;
        var secTmp = EnsureComponent<TextMeshProUGUI>(secObj);
        if (kit.Font != null) secTmp.font = kit.Font;
        secTmp.text = "MY FRIENDS";
        secTmp.fontSize = 26f;
        secTmp.fontStyle = FontStyles.Bold;
        secTmp.color = NameCreamColor;
        secTmp.alignment = TextAlignmentOptions.MidlineLeft;
        secTmp.raycastTarget = false;

        if (onlineCountText != null)
        {
            var ocRt = onlineCountText.rectTransform;
            ocRt.anchorMin = new Vector2(1f, 1f);
            ocRt.anchorMax = new Vector2(1f, 1f);
            ocRt.pivot = new Vector2(1f, 0.5f);
            ocRt.anchoredPosition = new Vector2(-162f, headerMidY);
            ocRt.sizeDelta = new Vector2(300f, 44f);
            ocRt.localScale = Vector3.one;
            if (kit.Font != null) onlineCountText.font = kit.Font;
            onlineCountText.fontSize = 22f;
            onlineCountText.fontStyle = FontStyles.Bold;
            onlineCountText.color = GoldTextColor;
            onlineCountText.alignment = TextAlignmentOptions.MidlineRight;
            onlineCountText.raycastTarget = false;
        }

        if (closeButton != null && closeButton.transform is RectTransform cRt)
        {
            cRt.anchorMin = new Vector2(1f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = new Vector2(-78f, headerMidY);
            cRt.sizeDelta = new Vector2(62f, 62f);
            cRt.localScale = Vector3.one;
        }

        // 1D. Left Vertical Navigation Rail (NO watermark!)
        GameObject railObj = FindOrCreate(root, "FriendLeftNavRail");
        railObj.transform.SetSiblingIndex(0);
        var railRt = EnsureComponent<RectTransform>(railObj);
        railRt.anchorMin = new Vector2(0f, 0f);
        railRt.anchorMax = new Vector2(0f, 1f);
        railRt.pivot = new Vector2(0f, 0.5f);
        railRt.offsetMin = new Vector2(outerPadX, outerBottom);
        railRt.offsetMax = new Vector2(outerPadX + navWidth, -topBarHeight);
        railRt.localScale = Vector3.one;
        ApplySlicedImage(EnsureComponent<UnityEngine.UI.Image>(railObj), kit.PanelWell, raycast: false);

        // Clean any old watermark child if present
        Transform oldWm = railObj.transform.Find("SocialWatermark");
        if (oldWm != null) UnityEngine.Object.DestroyImmediate(oldWm.gameObject);

        BakeNavTab(friendsTabButton,  railObj.transform, 0, "My Friends",   true,  kit);
        BakeNavTab(requestsTabButton, railObj.transform, 1, "Requests",     false, kit);
        BakeNavTab(searchTabButton,   railObj.transform, 2, "Add / Search", false, kit);

        if (requestsBadge != null && requestsTabButton != null)
        {
            requestsBadge.transform.SetParent(requestsTabButton.transform, false);
            requestsBadge.transform.SetAsLastSibling();
            if (requestsBadge.transform is RectTransform brt)
            {
                brt.anchorMin = new Vector2(1f, 1f);
                brt.anchorMax = new Vector2(1f, 1f);
                brt.pivot = new Vector2(0.5f, 0.5f);
                brt.anchoredPosition = new Vector2(-12f, -10f);
                brt.sizeDelta = new Vector2(28f, 28f);
                brt.localScale = Vector3.one;
            }
        }

        // 1E. Right Main Content Chamber
        GameObject wellObj = FindOrCreate(root, "FriendRightChamberWell");
        wellObj.transform.SetSiblingIndex(1);
        var wellRt = EnsureComponent<RectTransform>(wellObj);
        wellRt.anchorMin = Vector2.zero;
        wellRt.anchorMax = Vector2.one;
        wellRt.pivot = new Vector2(0.5f, 0.5f);
        wellRt.offsetMin = new Vector2(rightColLeft, outerBottom);
        wellRt.offsetMax = new Vector2(-outerPadX, -topBarHeight);
        wellRt.localScale = Vector3.one;
        ApplySlicedImage(EnsureComponent<UnityEngine.UI.Image>(wellObj), kit.PanelWell, raycast: false);

        BakeScrollView(friendsView,  rightColLeft + 14f, outerPadX + 14f, topBarHeight + 14f, outerBottom + 14f);
        BakeScrollView(requestsView, rightColLeft + 14f, outerPadX + 14f, topBarHeight + 14f, outerBottom + 14f);
        BakeScrollView(searchView,   rightColLeft + 14f, outerPadX + 14f, topBarHeight + 88f, outerBottom + 14f);

        // 1F. Search Input Bar pinned across top of Right Chamber
        if (searchInput != null)
        {
            var siRt = searchInput.GetComponent<RectTransform>();
            siRt.anchorMin = new Vector2(0f, 1f);
            siRt.anchorMax = new Vector2(1f, 1f);
            siRt.pivot = new Vector2(0.5f, 1f);
            siRt.offsetMin = new Vector2(rightColLeft + 18f, -(topBarHeight + 74f));
            siRt.offsetMax = new Vector2(-(outerPadX + 18f), -(topBarHeight + 16f));
            siRt.localScale = Vector3.one;

            ApplySlicedImage(searchInput.GetComponent<UnityEngine.UI.Image>(), kit.InputBox, raycast: true);

            GameObject icObj = FindOrCreate(searchInput.transform, "SearchPixelIcon");
            var icRt = EnsureComponent<RectTransform>(icObj);
            icRt.anchorMin = new Vector2(0f, 0.5f);
            icRt.anchorMax = new Vector2(0f, 0.5f);
            icRt.pivot = new Vector2(0f, 0.5f);
            icRt.anchoredPosition = new Vector2(16f, 0f);
            icRt.sizeDelta = new Vector2(30f, 30f);
            icRt.localScale = Vector3.one;
            var icImg = EnsureComponent<UnityEngine.UI.Image>(icObj);
            icImg.sprite = kit.IconSearch;
            icImg.preserveAspect = true;
            icImg.color = Color.white;
            icImg.raycastTarget = false;

            var textArea = searchInput.transform.Find("Text Area") as RectTransform;
            if (textArea != null)
            {
                textArea.anchorMin = Vector2.zero;
                textArea.anchorMax = Vector2.one;
                textArea.offsetMin = new Vector2(56f, 6f);
                textArea.offsetMax = new Vector2(-20f, -6f);
            }

            if (searchInput.textComponent != null)
            {
                if (kit.Font != null) searchInput.textComponent.font = kit.Font;
                searchInput.textComponent.fontSize = 21f;
                searchInput.textComponent.color = NameCreamColor;
                searchInput.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
            }
            if (searchInput.placeholder is TMP_Text ph)
            {
                if (kit.Font != null) ph.font = kit.Font;
                ph.text = "Search players by username or ID...";
                ph.fontSize = 20f;
                ph.fontStyle = FontStyles.Italic;
                ph.color = new Color32(0xAA, 0x98, 0x7E, 0xD8);
                ph.alignment = TextAlignmentOptions.MidlineLeft;
            }
        }

        // 1G. Empty states
        BakeEmptyState(emptyFriendText,   kit.IconEnvelope, "No Friends Yet", kit.Font);
        BakeEmptyState(emptyRequestsText, kit.IconEnvelope, "No Pending Requests", kit.Font);
        BakeEmptyState(emptySearchText,   kit.IconSearch,   "Type a username or ID to search", kit.Font);

        if (closeButton != null && closeButton.transform.parent != null && closeButton.transform.parent != root)
            closeButton.transform.parent.SetAsLastSibling();
        if (confirmPanel != null)
            confirmPanel.transform.SetAsLastSibling();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void BakeNavTab(UnityEngine.UI.Button btn, Transform rail, int index, string labelText, bool active, KitSprites kit)
    {
        if (btn == null) return;
        btn.transform.SetParent(rail, false);
        var rt = btn.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -(22f + index * 84f));
        rt.sizeDelta = new Vector2(256f, 68f);
        rt.localScale = Vector3.one;

        btn.spriteState = default;
        btn.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
        var cb = UnityEngine.UI.ColorBlock.defaultColorBlock;
        cb.normalColor      = Color.white;
        cb.highlightedColor = new Color(1.06f, 1.04f, 1f, 1f);
        cb.pressedColor     = new Color(0.90f, 0.86f, 0.82f, 1f);
        cb.selectedColor    = Color.white;
        btn.colors = cb;

        ApplySlicedImage(btn.GetComponent<UnityEngine.UI.Image>(), active ? kit.NavActive : kit.NavIdle, raycast: true);

        var label = btn.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            if (kit.Font != null) label.font = kit.Font;
            label.text = labelText;
            label.fontSize = 22f;
            label.fontStyle = FontStyles.Bold;
            label.color = active ? ActiveTabInkColor : IdleTabCreamColor;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
        }
    }

    private static void BakeScrollView(GameObject viewObj, float left, float right, float top, float bottom)
    {
        if (viewObj == null) return;
        var rt = viewObj.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
        rt.localScale = Vector3.one;

        var bg = viewObj.GetComponent<UnityEngine.UI.Image>();
        if (bg != null) { bg.sprite = null; bg.color = Color.clear; }
        var oldOutline = viewObj.GetComponent<UnityEngine.UI.Outline>();
        if (oldOutline != null) oldOutline.enabled = false;

        var scroll = viewObj.GetComponent<UnityEngine.UI.ScrollRect>();
        if (scroll != null)
        {
            if (scroll.viewport != null)
            {
                scroll.viewport.anchorMin = Vector2.zero;
                scroll.viewport.anchorMax = Vector2.one;
                scroll.viewport.offsetMin = new Vector2(4f, 4f);
                scroll.viewport.offsetMax = new Vector2(-24f, -4f);
            }
            if (scroll.content != null)
            {
                var vlg = scroll.content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.padding = new RectOffset(6, 6, 6, 10);
                    vlg.spacing = 12f;
                    vlg.childControlWidth = true;
                    vlg.childControlHeight = true;
                    vlg.childForceExpandWidth = true;
                    vlg.childForceExpandHeight = false;
                }
            }
        }
    }

    private static void BakeEmptyState(TMP_Text emptyText, Sprite iconSprite, string defaultCaption, TMP_FontAsset font)
    {
        if (emptyText == null) return;
        var rt = emptyText.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, -18f);
        rt.sizeDelta = new Vector2(680f, 54f);
        rt.localScale = Vector3.one;

        if (font != null) emptyText.font = font;
        if (string.IsNullOrWhiteSpace(emptyText.text)) emptyText.text = defaultCaption;
        emptyText.fontSize = 23f;
        emptyText.fontStyle = FontStyles.Bold;
        emptyText.color = BioParchmentColor;
        emptyText.alignment = TextAlignmentOptions.Center;
        emptyText.raycastTarget = false;

        if (iconSprite != null)
        {
            GameObject icObj = FindOrCreate(emptyText.transform, "EmptyPixelIcon");
            var icRt = EnsureComponent<RectTransform>(icObj);
            icRt.anchorMin = new Vector2(0.5f, 1f);
            icRt.anchorMax = new Vector2(0.5f, 1f);
            icRt.pivot = new Vector2(0.5f, 0f);
            icRt.anchoredPosition = new Vector2(0f, 14f);
            icRt.sizeDelta = new Vector2(48f, 48f);
            icRt.localScale = Vector3.one;
            var icImg = EnsureComponent<UnityEngine.UI.Image>(icObj);
            icImg.sprite = iconSprite;
            icImg.color = new Color(1f, 1f, 1f, 0.85f);
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;
        }
    }

    // -------------------------------------------------------------------------
    // 2. Bake Friend Prefabs (FriendItem, FriendRequest, FriendSearchRequest)
    // -------------------------------------------------------------------------

    private static void BakeFriendPrefabs(KitSprites kit)
    {
        BakeFriendCardPrefab(FriendItemPrefabPath,   FriendSocialPolishUI.CardKind.Friend,  kit);
        BakeFriendCardPrefab(FriendReqPrefabPath,    FriendSocialPolishUI.CardKind.Request, kit);
        BakeFriendCardPrefab(FriendSearchPrefabPath, FriendSocialPolishUI.CardKind.Search,  kit);
    }

    private static void BakeFriendCardPrefab(string prefabPath, FriendSocialPolishUI.CardKind kind, KitSprites kit)
    {
        if (!File.Exists(prefabPath)) return;

        GameObject rootObj = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            Transform root = rootObj.transform;

            var le = EnsureComponent<UnityEngine.UI.LayoutElement>(rootObj);
            le.minHeight = 104f;
            le.preferredHeight = 104f;
            le.flexibleHeight = 0f;

            if (root is RectTransform rootRt)
                rootRt.sizeDelta = new Vector2(rootRt.sizeDelta.x > 100f ? rootRt.sizeDelta.x : 1180f, 104f);

            ApplySlicedImage(rootObj.GetComponent<UnityEngine.UI.Image>(), kit.FriendCard, raycast: false);

            var hlg = rootObj.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            if (hlg != null) hlg.enabled = false;

            // Left: Avatar + corner AvatarLevelPill
            var avatarImg = FindChild<UnityEngine.UI.Image>(root, "Avatar");
            if (avatarImg != null)
            {
                RectTransform host = avatarImg.transform.parent != root && avatarImg.transform.parent is RectTransform pRt
                    ? pRt
                    : avatarImg.rectTransform;
                host.anchorMin = new Vector2(0f, 0.5f);
                host.anchorMax = new Vector2(0f, 0.5f);
                host.pivot = new Vector2(0f, 0.5f);
                host.anchoredPosition = new Vector2(20f, 0f);
                host.sizeDelta = new Vector2(74f, 74f);
                host.localScale = Vector3.one;
                avatarImg.preserveAspect = true;
            }

            // Permanently deactivate legacy LevelBackground (lives under NameText in FriendItem.prefab)
            var oldLvBg = FindChild<UnityEngine.UI.Image>(root, "LevelBackground");
            if (oldLvBg != null) oldLvBg.gameObject.SetActive(false);

            var levelTxt = FindChild<TMP_Text>(root, "LevelText");
            if (levelTxt != null)
            {
                GameObject pillObj = FindOrCreate(root, "AvatarLevelPill");
                pillObj.transform.SetAsLastSibling();
                var pillRt = EnsureComponent<RectTransform>(pillObj);
                pillRt.anchorMin = new Vector2(0f, 1f);
                pillRt.anchorMax = new Vector2(0f, 1f);
                pillRt.pivot = new Vector2(0f, 1f);
                pillRt.anchoredPosition = new Vector2(14f, -10f);
                pillRt.sizeDelta = new Vector2(54f, 22f);
                pillRt.localScale = Vector3.one;
                var pillBg = EnsureComponent<UnityEngine.UI.Image>(pillObj);
                pillBg.sprite = null;
                pillBg.color = LevelPillBg;
                pillBg.raycastTarget = false;
                var pillOut = EnsureComponent<UnityEngine.UI.Outline>(pillObj);
                pillOut.effectColor = LevelPillBorder;
                pillOut.effectDistance = new Vector2(1.5f, -1.5f);

                levelTxt.transform.SetParent(pillObj.transform, false);
                var lrt = levelTxt.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = new Vector2(2f, 0f);
                lrt.offsetMax = new Vector2(-2f, 0f);
                lrt.localScale = Vector3.one;
                if (kit.Font != null) levelTxt.font = kit.Font;
                levelTxt.fontSize = 13.5f;
                levelTxt.fontStyle = FontStyles.Bold;
                levelTxt.color = GoldTextColor;
                levelTxt.alignment = TextAlignmentOptions.Center;
                levelTxt.textWrappingMode = TextWrappingModes.NoWrap;
                levelTxt.raycastTarget = false;
            }

            // Center-Left: NameText + SignatureText
            var nameTxt = FindChild<TMP_Text>(root, "NameText");
            if (nameTxt != null)
            {
                var nrt = nameTxt.rectTransform;
                nrt.anchorMin = new Vector2(0f, 0.5f);
                nrt.anchorMax = new Vector2(0f, 0.5f);
                nrt.pivot = new Vector2(0f, 0.5f);
                nrt.anchoredPosition = new Vector2(112f, 18f);
                nrt.sizeDelta = new Vector2(520f, 36f);
                nrt.localScale = Vector3.one;
                if (kit.Font != null) nameTxt.font = kit.Font;
                nameTxt.fontSize = 25f;
                nameTxt.fontStyle = FontStyles.Bold;
                nameTxt.color = NameCreamColor;
                nameTxt.alignment = TextAlignmentOptions.MidlineLeft;
                nameTxt.textWrappingMode = TextWrappingModes.NoWrap;
                nameTxt.overflowMode = TextOverflowModes.Ellipsis;
                nameTxt.raycastTarget = false;
            }

            var sigTxt = FindChild<TMP_Text>(root, "SignatureText");
            if (sigTxt != null)
            {
                var srt = sigTxt.rectTransform;
                srt.anchorMin = new Vector2(0f, 0.5f);
                srt.anchorMax = new Vector2(0f, 0.5f);
                srt.pivot = new Vector2(0f, 0.5f);
                srt.anchoredPosition = new Vector2(112f, -18f);
                srt.sizeDelta = new Vector2(540f, 28f);
                srt.localScale = Vector3.one;
                if (kit.Font != null) sigTxt.font = kit.Font;
                sigTxt.fontSize = 17f;
                sigTxt.fontStyle = FontStyles.Italic;
                sigTxt.color = BioParchmentColor;
                sigTxt.alignment = TextAlignmentOptions.MidlineLeft;
                sigTxt.textWrappingMode = TextWrappingModes.NoWrap;
                sigTxt.overflowMode = TextOverflowModes.Ellipsis;
                sigTxt.raycastTarget = false;
            }

            // Right-Top: StatusDot + StatusText
            var statusTxt = FindChild<TMP_Text>(root, "StatusText");
            if (statusTxt != null)
            {
                var stRt = statusTxt.rectTransform;
                stRt.anchorMin = new Vector2(1f, 1f);
                stRt.anchorMax = new Vector2(1f, 1f);
                stRt.pivot = new Vector2(1f, 1f);
                stRt.anchoredPosition = new Vector2(-24f, -14f);
                stRt.sizeDelta = new Vector2(150f, 24f);
                stRt.localScale = Vector3.one;
                if (kit.Font != null) statusTxt.font = kit.Font;
                statusTxt.fontSize = 16f;
                statusTxt.fontStyle = FontStyles.Bold;
                statusTxt.color = OfflineMutedColor;
                statusTxt.alignment = TextAlignmentOptions.MidlineRight;
                statusTxt.textWrappingMode = TextWrappingModes.NoWrap;
                statusTxt.raycastTarget = false;
            }

            var statusDot = FindChild<UnityEngine.UI.Image>(root, "StatusDot");
            if (statusDot != null)
            {
                var dotRt = statusDot.rectTransform;
                dotRt.anchorMin = new Vector2(1f, 1f);
                dotRt.anchorMax = new Vector2(1f, 1f);
                dotRt.pivot = new Vector2(1f, 0.5f);
                dotRt.anchoredPosition = new Vector2(-114f, -26f);
                dotRt.sizeDelta = new Vector2(12f, 12f);
                dotRt.localScale = Vector3.one;
                if (kit.StatusDot != null) statusDot.sprite = kit.StatusDot;
                statusDot.color = OfflineMutedColor;
                statusDot.raycastTarget = false;
            }

            // Right-Bottom: Unified Pixel Action Buttons (baked permanently, SpriteSwap wiped cleanly!)
            if (kind == FriendSocialPolishUI.CardKind.Friend)
            {
                BakeCardButton(FindChild<UnityEngine.UI.Button>(root, "RemoveButton"),    kit.BtnCrimson, "X",       new Vector2(-22f, 16f),  new Vector2(42f, 38f),  18f, kit.Font);
                BakeCardButton(FindChild<UnityEngine.UI.Button>(root, "CHatButton"),      kit.BtnGold,    "Message", new Vector2(-74f, 16f),  new Vector2(128f, 38f), 17f, kit.Font);
                BakeCardButton(FindChild<UnityEngine.UI.Button>(root, "ChallengeButton"), kit.BtnBronze,  "Invite",  new Vector2(-212f, 16f), new Vector2(114f, 38f), 17f, kit.Font);
            }
            else if (kind == FriendSocialPolishUI.CardKind.Request)
            {
                BakeCardButton(FindChild<UnityEngine.UI.Button>(root, "DeclineButton"), kit.BtnCrimson, "Decline", new Vector2(-22f, 16f),  new Vector2(118f, 40f), 17f, kit.Font);
                BakeCardButton(FindChild<UnityEngine.UI.Button>(root, "AcceptButton"),  kit.BtnGold,    "Accept",  new Vector2(-150f, 16f), new Vector2(126f, 40f), 17f, kit.Font);
            }
            else if (kind == FriendSocialPolishUI.CardKind.Search)
            {
                var actionBtn = FindChild<UnityEngine.UI.Button>(root, "ActionButton");
                BakeCardButton(actionBtn, kit.BtnGold, "Add Friend", new Vector2(-22f, 16f), new Vector2(150f, 40f), 17f, kit.Font);

                var friended = root.Find("Friended");
                if (friended is RectTransform frt)
                {
                    frt.anchorMin = new Vector2(1f, 0f);
                    frt.anchorMax = new Vector2(1f, 0f);
                    frt.pivot = new Vector2(1f, 0f);
                    frt.anchoredPosition = new Vector2(-24f, 20f);
                    frt.sizeDelta = new Vector2(130f, 34f);
                }
            }

            PrefabUtility.SaveAsPrefabAsset(rootObj, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(rootObj);
        }
    }

    private static void BakeCardButton(
        UnityEngine.UI.Button btn, Sprite sprite, string labelText, Vector2 anchoredPos, Vector2 size, float fontSize, TMP_FontAsset font)
    {
        if (btn == null) return;

        var rt = btn.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;

        btn.spriteState = default;
        btn.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
        var cb = UnityEngine.UI.ColorBlock.defaultColorBlock;
        cb.normalColor      = Color.white;
        cb.highlightedColor = new Color(1.08f, 1.05f, 1.00f, 1f);
        cb.pressedColor     = new Color(0.86f, 0.82f, 0.78f, 1f);
        cb.selectedColor    = Color.white;
        cb.disabledColor    = new Color(0.62f, 0.58f, 0.54f, 0.72f);
        cb.colorMultiplier  = 1f;
        cb.fadeDuration     = 0.08f;
        btn.colors = cb;

        var img = btn.GetComponent<UnityEngine.UI.Image>();
        if (img != null)
        {
            img.overrideSprite = null;
            ApplySlicedImage(img, sprite, raycast: true);
        }

        TMP_Text label = null;
        for (int i = 0; i < btn.transform.childCount; i++)
        {
            Transform child = btn.transform.GetChild(i);
            var tmp = child.GetComponent<TMP_Text>();
            if (tmp != null && label == null)
            {
                label = tmp;
                child.gameObject.SetActive(true);
            }
            else
            {
                child.gameObject.SetActive(false);
            }
        }

        if (label == null)
        {
            var lblObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblObj.transform.SetParent(btn.transform, false);
            label = lblObj.GetComponent<TextMeshProUGUI>();
        }

        var lrt = label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(6f, 2f);
        lrt.offsetMax = new Vector2(-6f, -2f);
        lrt.localScale = Vector3.one;

        if (font != null) label.font = font;
        label.text = labelText;
        label.fontSize = fontSize;
        label.fontStyle = FontStyles.Bold;
        label.color = NameCreamColor;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
    }

    // -------------------------------------------------------------------------
    // 3. Bake Chat Prefabs (ChatListItem, ChatMessageItem)
    // -------------------------------------------------------------------------

    private static void BakeChatPrefabs(KitSprites kit)
    {
        // 3A. ChatListItem.prefab
        if (File.Exists(ChatListPrefabPath))
        {
            GameObject rootObj = PrefabUtility.LoadPrefabContents(ChatListPrefabPath);
            try
            {
                var le = EnsureComponent<UnityEngine.UI.LayoutElement>(rootObj);
                le.minHeight = 94f;
                le.preferredHeight = 94f;
                le.flexibleHeight = 0f;

                if (rootObj.transform is RectTransform rrt)
                    rrt.sizeDelta = new Vector2(rrt.sizeDelta.x > 100f ? rrt.sizeDelta.x : 560f, 94f);

                ApplySlicedImage(rootObj.GetComponent<UnityEngine.UI.Image>(), kit.ChatRowIdle, raycast: true);

                var selBg = rootObj.transform.Find("SelectedBackground");
                if (selBg != null) selBg.gameObject.SetActive(false);

                var avImg = FindChild<UnityEngine.UI.Image>(rootObj.transform, "AvatarImage");
                if (avImg != null)
                {
                    var aRt = avImg.rectTransform;
                    aRt.anchorMin = new Vector2(0f, 0.5f);
                    aRt.anchorMax = new Vector2(0f, 0.5f);
                    aRt.pivot = new Vector2(0f, 0.5f);
                    aRt.anchoredPosition = new Vector2(18f, 0f);
                    aRt.sizeDelta = new Vector2(62f, 62f);
                    aRt.localScale = Vector3.one;
                    avImg.preserveAspect = true;
                    avImg.raycastTarget = false;
                }

                var nameTxt = FindChild<TMP_Text>(rootObj.transform, "ChatUserName");
                if (nameTxt != null)
                {
                    var nRt = nameTxt.rectTransform;
                    nRt.anchorMin = new Vector2(0f, 0.5f);
                    nRt.anchorMax = new Vector2(1f, 1f);
                    nRt.pivot = new Vector2(0f, 0.5f);
                    nRt.offsetMin = new Vector2(96f, 2f);
                    nRt.offsetMax = new Vector2(-18f, -10f);
                    nRt.localScale = Vector3.one;
                    if (kit.Font != null) nameTxt.font = kit.Font;
                    nameTxt.fontSize = 22f;
                    nameTxt.fontStyle = FontStyles.Bold;
                    nameTxt.color = NameCreamColor;
                    nameTxt.alignment = TextAlignmentOptions.MidlineLeft;
                    nameTxt.textWrappingMode = TextWrappingModes.NoWrap;
                    nameTxt.overflowMode = TextOverflowModes.Ellipsis;
                    nameTxt.raycastTarget = false;
                }

                var msgTxt = FindChild<TMP_Text>(rootObj.transform, "CurentChatMessage");
                if (msgTxt != null)
                {
                    var mRt = msgTxt.rectTransform;
                    mRt.anchorMin = new Vector2(0f, 0f);
                    mRt.anchorMax = new Vector2(1f, 0.5f);
                    mRt.pivot = new Vector2(0f, 0.5f);
                    mRt.offsetMin = new Vector2(96f, 10f);
                    mRt.offsetMax = new Vector2(-18f, -2f);
                    mRt.localScale = Vector3.one;
                    if (kit.Font != null) msgTxt.font = kit.Font;
                    msgTxt.fontSize = 16.5f;
                    msgTxt.color = BioParchmentColor;
                    msgTxt.alignment = TextAlignmentOptions.MidlineLeft;
                    msgTxt.textWrappingMode = TextWrappingModes.NoWrap;
                    msgTxt.overflowMode = TextOverflowModes.Ellipsis;
                    msgTxt.raycastTarget = false;
                }

                PrefabUtility.SaveAsPrefabAsset(rootObj, ChatListPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(rootObj);
            }
        }

        // 3B. ChatMessageItem.prefab — strip legacy LayoutGroups/ContentSizeFitters & 180-deg flip permanently!
        if (File.Exists(ChatMsgPrefabPath))
        {
            GameObject rootObj = PrefabUtility.LoadPrefabContents(ChatMsgPrefabPath);
            try
            {
                var item = rootObj.GetComponent<ChatMessageItem>();
                var so = new SerializedObject(item);
                var playerBubble         = so.FindProperty("playerBubble").objectReferenceValue as GameObject;
                var playerMessageText    = so.FindProperty("playerMessageText").objectReferenceValue as TMP_Text;
                var playerTimeText       = so.FindProperty("playerTimeText").objectReferenceValue as TMP_Text;
                var friendBubble         = so.FindProperty("friendBubble").objectReferenceValue as GameObject;
                var friendSenderNameText = so.FindProperty("friendSenderNameText").objectReferenceValue as TMP_Text;
                var friendMessageText    = so.FindProperty("friendMessageText").objectReferenceValue as TMP_Text;
                var friendTimeText       = so.FindProperty("friendTimeText").objectReferenceValue as TMP_Text;

                CleanBubblePrefabBranch(playerBubble, playerMessageText, kit.BubbleMe,     isRight: true,  kit.Font);
                CleanBubblePrefabBranch(friendBubble, friendMessageText, kit.BubbleFriend, isRight: false, kit.Font);

                if (playerTimeText != null)
                {
                    if (kit.Font != null) playerTimeText.font = kit.Font;
                    playerTimeText.fontSize = 13.5f;
                    playerTimeText.color = TimeParchmentCol;
                    playerTimeText.alignment = TextAlignmentOptions.MidlineRight;
                    playerTimeText.raycastTarget = false;
                }
                if (friendTimeText != null)
                {
                    if (kit.Font != null) friendTimeText.font = kit.Font;
                    friendTimeText.fontSize = 13.5f;
                    friendTimeText.color = TimeParchmentCol;
                    friendTimeText.alignment = TextAlignmentOptions.MidlineLeft;
                    friendTimeText.raycastTarget = false;
                }
                if (friendSenderNameText != null)
                {
                    var srt = friendSenderNameText.rectTransform;
                    srt.anchorMin = new Vector2(0f, 1f);
                    srt.anchorMax = new Vector2(0f, 1f);
                    srt.pivot = new Vector2(0f, 1f);
                    srt.anchoredPosition = new Vector2(68f, -2f);
                    srt.sizeDelta = new Vector2(360f, 22f);
                    srt.localRotation = Quaternion.identity;
                    srt.localScale = Vector3.one;
                    if (kit.Font != null) friendSenderNameText.font = kit.Font;
                    friendSenderNameText.fontSize = 15f;
                    friendSenderNameText.fontStyle = FontStyles.Bold;
                    friendSenderNameText.color = SenderCreamColor;
                    friendSenderNameText.alignment = TextAlignmentOptions.MidlineLeft;
                    friendSenderNameText.raycastTarget = false;
                }

                PrefabUtility.SaveAsPrefabAsset(rootObj, ChatMsgPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(rootObj);
            }
        }
    }

    private static void CleanBubblePrefabBranch(GameObject bubbleRoot, TMP_Text msgText, Sprite bubbleSprite, bool isRight, TMP_FontAsset font)
    {
        if (bubbleRoot == null) return;

        // Permanently destroy legacy VerticalLayoutGroup / ContentSizeFitter / LayoutElement on children
        foreach (var csf in bubbleRoot.GetComponentsInChildren<UnityEngine.UI.ContentSizeFitter>(true))
            UnityEngine.Object.DestroyImmediate(csf, true);
        foreach (var lg in bubbleRoot.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true))
            UnityEngine.Object.DestroyImmediate(lg, true);
        foreach (var le in bubbleRoot.GetComponentsInChildren<UnityEngine.UI.LayoutElement>(true))
            UnityEngine.Object.DestroyImmediate(le, true);

        var rootImg = bubbleRoot.GetComponent<UnityEngine.UI.Image>();
        if (rootImg != null) rootImg.enabled = false;

        if (bubbleRoot.transform is RectTransform brt)
        {
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            brt.localRotation = Quaternion.identity;
            brt.localScale = Vector3.one;
        }

        if (msgText != null)
        {
            // Reset legacy 180-degree Y-axis flip permanently in the prefab!
            msgText.rectTransform.localRotation = Quaternion.identity;
            msgText.rectTransform.localScale = Vector3.one;
            if (font != null) msgText.font = font;
            msgText.fontSize = 20f;
            msgText.color = InkBrownColor;
            msgText.alignment = TextAlignmentOptions.MidlineLeft;
            msgText.margin = Vector4.zero;
            msgText.raycastTarget = false;

            if (msgText.transform.parent is RectTransform bgRt)
            {
                bgRt.localRotation = Quaternion.identity;
                bgRt.localScale = Vector3.one;
                bgRt.anchorMin = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                bgRt.anchorMax = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                bgRt.pivot     = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                bgRt.anchoredPosition = isRight ? new Vector2(-68f, -4f) : new Vector2(68f, -26f);
                bgRt.sizeDelta = new Vector2(240f, 52f);
                ApplySlicedImage(bgRt.GetComponent<UnityEngine.UI.Image>(), bubbleSprite, raycast: false);
            }
        }

        // Bake dual-side framed avatar directly inside the prefab
        string frameName = isRight ? "MyAvatarFrame" : "FriendAvatarFrame";
        GameObject frame = FindOrCreate(bubbleRoot.transform, frameName);
        var frt = EnsureComponent<RectTransform>(frame);
        frt.anchorMin = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        frt.anchorMax = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        frt.pivot     = isRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        frt.anchoredPosition = isRight ? new Vector2(-8f, -4f) : new Vector2(8f, -20f);
        frt.sizeDelta = new Vector2(48f, 48f);
        frt.localRotation = Quaternion.identity;
        frt.localScale = Vector3.one;

        var fbg = EnsureComponent<UnityEngine.UI.Image>(frame);
        fbg.sprite = null;
        fbg.color = new Color32(0x1A, 0x12, 0x0D, 0xFA);
        fbg.raycastTarget = false;

        var fout = EnsureComponent<UnityEngine.UI.Outline>(frame);
        fout.effectColor = isRight ? AvatarBorderGold : AvatarBorderIron;
        fout.effectDistance = new Vector2(1.5f, -1.5f);

        GameObject iconObj = FindOrCreate(frame.transform, "AvatarIcon");
        var irt = EnsureComponent<RectTransform>(iconObj);
        irt.anchorMin = Vector2.zero;
        irt.anchorMax = Vector2.one;
        irt.offsetMin = new Vector2(3f, 3f);
        irt.offsetMax = new Vector2(-3f, -3f);
        irt.localScale = Vector3.one;
        var aImg = EnsureComponent<UnityEngine.UI.Image>(iconObj);
        aImg.preserveAspect = true;
        aImg.raycastTarget = false;
        aImg.enabled = false;
    }

    // -------------------------------------------------------------------------
    // 4. Bake 14_Chat.unity (Preserving Ornate Wood/Stone Frames & Banners!)
    // -------------------------------------------------------------------------

    private static void BakeChatScene(KitSprites kit)
    {
        Scene scene = EditorSceneManager.OpenScene(ChatScenePath, OpenSceneMode.Single);
        var mgr = UnityEngine.Object.FindAnyObjectByType<ChatManager>(FindObjectsInactive.Include);
        if (mgr == null)
            throw new InvalidOperationException("ChatManager not found in 14_Chat.unity.");

        var so = new SerializedObject(mgr);
        var backButton        = so.FindProperty("backButton").objectReferenceValue as UnityEngine.UI.Button;
        var inputField        = so.FindProperty("inputField").objectReferenceValue as TMP_InputField;
        var messageScrollRect = so.FindProperty("messageScrollRect").objectReferenceValue as UnityEngine.UI.ScrollRect;

        Transform chatPanel = GameObject.Find("chatPanel")?.transform;
        if (chatPanel == null && messageScrollRect != null && messageScrollRect.transform.parent != null)
            chatPanel = messageScrollRect.transform.parent.parent;

        if (backButton != null && backButton.transform is RectTransform backRt)
        {
            backRt.anchorMin = new Vector2(0f, 1f);
            backRt.anchorMax = new Vector2(0f, 1f);
            backRt.pivot = new Vector2(0f, 1f);
            backRt.anchoredPosition = new Vector2(18f, -18f);
            backRt.sizeDelta = new Vector2(64f, 64f);
            backRt.localScale = Vector3.one;
        }

        // LeftPanel: PRESERVE original ornate frame completely untouched!
        Transform leftTf = chatPanel?.Find("LeftPanel");
        if (leftTf != null)
        {
            Transform leftScrollTf = leftTf.Find("Scroll View");
            GameObject wmObj = FindOrCreate(leftTf, "FriendsWatermark");
            wmObj.transform.SetSiblingIndex(0);
            var wmRt = EnsureComponent<RectTransform>(wmObj);
            wmRt.anchorMin = new Vector2(0.5f, 0f);
            wmRt.anchorMax = new Vector2(0.5f, 0f);
            wmRt.pivot = new Vector2(0.5f, 0f);
            wmRt.anchoredPosition = new Vector2(0f, 88f);
            wmRt.sizeDelta = new Vector2(460f, 70f);
            wmRt.localScale = Vector3.one;
            var wmTmp = EnsureComponent<TextMeshProUGUI>(wmObj);
            if (kit.Font != null) wmTmp.font = kit.Font;
            wmTmp.text = "FRIENDS";
            wmTmp.fontSize = 48f;
            wmTmp.fontStyle = FontStyles.Bold;
            wmTmp.color = new Color32(0xC8, 0xB2, 0x8A, 0x22);
            wmTmp.alignment = TextAlignmentOptions.Center;
            wmTmp.raycastTarget = false;

            if (leftScrollTf != null)
            {
                var lsImg = leftScrollTf.GetComponent<UnityEngine.UI.Image>();
                if (lsImg != null) lsImg.color = Color.clear;
                var sr = leftScrollTf.GetComponent<UnityEngine.UI.ScrollRect>();
                if (sr != null && sr.content != null)
                {
                    var vlg = sr.content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
                    if (vlg != null)
                    {
                        vlg.padding = new RectOffset(8, 8, 8, 10);
                        vlg.spacing = 10f;
                        vlg.childControlWidth = true;
                        vlg.childControlHeight = true;
                        vlg.childForceExpandWidth = true;
                        vlg.childForceExpandHeight = false;
                    }
                }
            }
        }

        // RightPanel: PRESERVE original ornate wood/stone frame, red CHAT ribbon & sword/shield flags!
        Transform rightTf = chatPanel?.Find("RightPanel");
        if (rightTf != null && messageScrollRect != null && messageScrollRect.transform is RectTransform msRt)
        {
            float origX = msRt.anchoredPosition.x;
            float origW = msRt.sizeDelta.x > 100f ? msRt.sizeDelta.x : 943f;

            // ActiveFriendHeader cleanly below red CHAT ribbon, divider stopping before right hanging shield pennant
            GameObject header = FindOrCreate(rightTf, "ActiveFriendHeader");
            var hrt = EnsureComponent<RectTransform>(header);
            hrt.anchorMin = new Vector2(0.5f, 0.5f);
            hrt.anchorMax = new Vector2(0.5f, 0.5f);
            hrt.pivot = new Vector2(0.5f, 0.5f);
            hrt.anchoredPosition = new Vector2(origX, 384f);
            hrt.sizeDelta = new Vector2(origW - 16f, 64f);
            hrt.localScale = Vector3.one;

            GameObject avFrame = FindOrCreate(header.transform, "HeaderAvatarFrame");
            var afRt = EnsureComponent<RectTransform>(avFrame);
            afRt.anchorMin = new Vector2(0f, 0.5f);
            afRt.anchorMax = new Vector2(0f, 0.5f);
            afRt.pivot = new Vector2(0f, 0.5f);
            afRt.anchoredPosition = new Vector2(8f, 2f);
            afRt.sizeDelta = new Vector2(48f, 48f);
            afRt.localScale = Vector3.one;
            var afBg = EnsureComponent<UnityEngine.UI.Image>(avFrame);
            afBg.sprite = null;
            afBg.color = new Color32(0x18, 0x11, 0x0C, 0xFA);
            afBg.raycastTarget = false;
            var afOut = EnsureComponent<UnityEngine.UI.Outline>(avFrame);
            afOut.effectColor = new Color32(0xC8, 0x9C, 0x46, 0xFF);
            afOut.effectDistance = new Vector2(1.5f, -1.5f);

            GameObject avObj = FindOrCreate(avFrame.transform, "HeaderAvatar");
            var avRt = EnsureComponent<RectTransform>(avObj);
            avRt.anchorMin = Vector2.zero;
            avRt.anchorMax = Vector2.one;
            avRt.offsetMin = new Vector2(3f, 3f);
            avRt.offsetMax = new Vector2(-3f, -3f);
            avRt.localScale = Vector3.one;
            var hAvImg = EnsureComponent<UnityEngine.UI.Image>(avObj);
            hAvImg.preserveAspect = true;
            hAvImg.raycastTarget = false;
            hAvImg.enabled = false;

            GameObject nameObj = FindOrCreate(header.transform, "HeaderFriendName");
            var nRt = EnsureComponent<RectTransform>(nameObj);
            nRt.anchorMin = new Vector2(0f, 0.5f);
            nRt.anchorMax = new Vector2(1f, 0.5f);
            nRt.pivot = new Vector2(0f, 0.5f);
            nRt.offsetMin = new Vector2(70f, 0f);
            nRt.offsetMax = new Vector2(-180f, 28f);
            nRt.localScale = Vector3.one;
            var nTmp = EnsureComponent<TextMeshProUGUI>(nameObj);
            if (kit.Font != null) nTmp.font = kit.Font;
            nTmp.text = "Select a Friend";
            nTmp.fontSize = 23f;
            nTmp.fontStyle = FontStyles.Bold;
            nTmp.color = NameCreamColor;
            nTmp.alignment = TextAlignmentOptions.MidlineLeft;
            nTmp.textWrappingMode = TextWrappingModes.NoWrap;
            nTmp.raycastTarget = false;

            GameObject dotObj = FindOrCreate(header.transform, "HeaderStatusDot");
            var dRt = EnsureComponent<RectTransform>(dotObj);
            dRt.anchorMin = new Vector2(0f, 0.5f);
            dRt.anchorMax = new Vector2(0f, 0.5f);
            dRt.pivot = new Vector2(0f, 0.5f);
            dRt.anchoredPosition = new Vector2(72f, -14f);
            dRt.sizeDelta = new Vector2(11f, 11f);
            dRt.localScale = Vector3.one;
            var dImg = EnsureComponent<UnityEngine.UI.Image>(dotObj);
            if (kit.StatusDot != null) dImg.sprite = kit.StatusDot;
            dImg.color = OfflineMutedColor;
            dImg.raycastTarget = false;

            GameObject stObj = FindOrCreate(header.transform, "HeaderStatusText");
            var stRt = EnsureComponent<RectTransform>(stObj);
            stRt.anchorMin = new Vector2(0f, 0.5f);
            stRt.anchorMax = new Vector2(0f, 0.5f);
            stRt.pivot = new Vector2(0f, 0.5f);
            stRt.anchoredPosition = new Vector2(89f, -14f);
            stRt.sizeDelta = new Vector2(200f, 22f);
            stRt.localScale = Vector3.one;
            var stTmp = EnsureComponent<TextMeshProUGUI>(stObj);
            if (kit.Font != null) stTmp.font = kit.Font;
            stTmp.text = string.Empty;
            stTmp.fontSize = 15f;
            stTmp.fontStyle = FontStyles.Bold;
            stTmp.color = OfflineMutedColor;
            stTmp.alignment = TextAlignmentOptions.MidlineLeft;
            stTmp.raycastTarget = false;

            GameObject lineObj = FindOrCreate(header.transform, "HeaderDivider");
            var lRt = EnsureComponent<RectTransform>(lineObj);
            lRt.anchorMin = new Vector2(0f, 0f);
            lRt.anchorMax = new Vector2(1f, 0f);
            lRt.pivot = new Vector2(0.5f, 0f);
            lRt.offsetMin = new Vector2(4f, 0f);
            lRt.offsetMax = new Vector2(-64f, 2f);
            lRt.localScale = Vector3.one;
            var lImg = EnsureComponent<UnityEngine.UI.Image>(lineObj);
            lImg.sprite = null;
            lImg.color = DividerLineColor;
            lImg.raycastTarget = false;

            // Message ScrollRect safely padded below header & away from right shield pennant
            msRt.anchorMin = new Vector2(0.5f, 0.5f);
            msRt.anchorMax = new Vector2(0.5f, 0.5f);
            msRt.pivot = new Vector2(0.5f, 0.5f);
            msRt.anchoredPosition = new Vector2(origX, 16f);
            msRt.sizeDelta = new Vector2(origW, 662f);
            msRt.localScale = Vector3.one;

            var msImg = messageScrollRect.GetComponent<UnityEngine.UI.Image>();
            if (msImg != null) msImg.color = Color.clear;

            if (messageScrollRect.viewport != null)
            {
                messageScrollRect.viewport.anchorMin = Vector2.zero;
                messageScrollRect.viewport.anchorMax = Vector2.one;
                messageScrollRect.viewport.offsetMin = new Vector2(4f, 0f);
                messageScrollRect.viewport.offsetMax = new Vector2(-46f, 0f);
            }
            if (messageScrollRect.content != null)
            {
                var vlg = messageScrollRect.content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.padding = new RectOffset(10, 14, 12, 16);
                    vlg.spacing = 12f;
                    vlg.childControlWidth = true;
                    vlg.childControlHeight = true;
                    vlg.childForceExpandWidth = true;
                    vlg.childForceExpandHeight = false;
                }
            }
        }

        if (inputField != null)
        {
            if (inputField.textComponent != null)
            {
                if (kit.Font != null) inputField.textComponent.font = kit.Font;
                inputField.textComponent.fontSize = 22f;
                inputField.textComponent.color = NameCreamColor;
                inputField.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
            }
            if (inputField.placeholder is TMP_Text ph)
            {
                if (kit.Font != null) ph.font = kit.Font;
                ph.text = "Type a message...";
                ph.fontSize = 20f;
                ph.fontStyle = FontStyles.Italic;
                ph.color = MutedTextColor;
                ph.alignment = TextAlignmentOptions.MidlineLeft;
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static GameObject FindOrCreate(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        if (existing != null) return existing.gameObject;
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static T EnsureComponent<T>(GameObject go) where T : Component
    {
        var comp = go.GetComponent<T>();
        return comp != null ? comp : go.AddComponent<T>();
    }

    private static void ApplySlicedImage(UnityEngine.UI.Image img, Sprite sprite, bool raycast)
    {
        if (img == null) return;
        if (sprite != null)
        {
            img.sprite = sprite;
            img.type = UnityEngine.UI.Image.Type.Sliced;
        }
        img.color = Color.white;
        img.raycastTarget = raycast;
    }

    private static T FindChild<T>(Transform root, string exactName) where T : Component
    {
        Transform direct = root.Find(exactName);
        if (direct != null && direct.TryGetComponent(out T d)) return d;
        foreach (var c in root.GetComponentsInChildren<T>(true))
            if (string.Equals(c.gameObject.name, exactName, StringComparison.OrdinalIgnoreCase))
                return c;
        return null;
    }
}
