using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

// 2026-10-27 리팩토링 4단계: 실행 중에 코드로 만들던 MR UI를 프리팹으로 굽는 에디터 도구.
// 처음 모양은 예전 코드 그대로 만들고, 실행 중에만 만들 수 있던 것(둥근 모서리 텍스처, OS 글꼴)은 에셋으로 바꿔 저장한다.
//  - 둥근 모서리: MrIconFactory.RoundedRect(반지름) → Generated/RoundedRect_{반지름}.png (9-slice 테두리 포함)
//  - 글꼴: OS 동적 글꼴(Quest엔 맑은 고딕이 없어 실제로는 Arial + 시스템 한글 대체) → 프로젝트의 NotoSansKR-Regular
//    (2026-12-17: 예전엔 Unity 기본 LegacyRuntime 글꼴이었는데 한글 글리프가 없어 탭 이름이 두 줄로 깨졌다)
// 버튼 이벤트는 저장하지 않는다 - 런타임 View가 프리팹을 띄운 뒤 이름으로 찾아 건다.
// 프리팹은 Resources/MrUi 아래에 두고 런타임이 Resources.Load로 불러온다(씬 수정 없음).
// 한 번 구운 뒤로는 프리팹을 에디터에서 직접 고친다. 다시 구우면 손으로 고친 내용은 덮어써진다.
//   메뉴 Tools/MR/UI 프리팹 굽기/화상통화 도크, 또는
//   Unity.exe -batchmode -quit -projectPath "<MR 프로젝트>" -executeMethod MrUiPrefabBuilder.BakeDock
//   알림 상세: 메뉴 Tools/MR/UI 프리팹 굽기/알림 상세 (-executeMethod MrUiPrefabBuilder.BakeAlarmDetail)
public static class MrUiPrefabBuilder
{
    const string PrefabDir = "Assets/Desalination/Resources/MrUi";
    const string SpriteDir = "Assets/Desalination/UI/Generated";

    [MenuItem("Tools/MR/UI 프리팹 굽기/화상통화 도크")]
    public static void BakeDock()
    {
        var root = MrCallDockPrefabLayout.Build(UiFont());
        Save(root, MrCallDockView.PrefabName);
    }

    [MenuItem("Tools/MR/UI 프리팹 굽기/알림 상세")]
    public static void BakeAlarmDetail()
    {
        var root = MrAlarmDetailPrefabLayout.Build(UiFont());
        Save(root, MrAlarmDetailView.PrefabName);
    }

    // ── 공용 ──

    // 한글 글리프가 있는 프로젝트 글꼴. 파일이 없으면 기본 글꼴로(한글은 깨져 보이니 경고).
    const string KoreanFontPath = "Assets/Desalination/Fonts/NotoSansKR-Regular.ttf";

    static Font UiFont()
    {
        var font = AssetDatabase.LoadAssetAtPath<Font>(KoreanFontPath);
        if (font != null) return font;
        Debug.LogWarning($"[MrUiPrefabBuilder] {KoreanFontPath} 없음 - 기본 글꼴 사용(한글이 깨져 보일 수 있음)");
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    static void Save(GameObject root, string prefabName)
    {
        Directory.CreateDirectory(PrefabDir);
        Directory.CreateDirectory(SpriteDir);
        BakeRuntimeAssets(root);
        string path = $"{PrefabDir}/{prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path, out bool ok);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[MrUiPrefabBuilder] {(ok ? "저장" : "실패")}: {path}");
    }

    // 실행 중에 만든 스프라이트(에셋 경로 없음)를 반지름별 PNG 에셋으로, 글꼴 없는 Text엔 기본 글꼴을.
    static void BakeRuntimeAssets(GameObject root)
    {
        foreach (var img in root.GetComponentsInChildren<Image>(true))
        {
            if (img.sprite == null || AssetDatabase.Contains(img.sprite)) continue;
            img.sprite = RoundedRectAsset(Mathf.RoundToInt(img.sprite.border.x));
        }
        foreach (var t in root.GetComponentsInChildren<Text>(true))
            if (t.font == null || !AssetDatabase.Contains(t.font)) t.font = UiFont();
    }

    static Sprite RoundedRectAsset(int radius)
    {
        string path = $"{SpriteDir}/RoundedRect_{radius}.png";
        if (!File.Exists(path))
        {
            var src = MrIconFactory.RoundedRect(radius);
            File.WriteAllBytes(path, src.texture.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = new Vector4(radius, radius, radius, radius);
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.alphaIsTransparency = true;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            Debug.Log("[MrUiPrefabBuilder] 둥근 모서리 스프라이트: " + path);
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}

// 화상통화 도크의 처음 모양 - 예전 MrCallDockView.Build 코드를 그대로 옮겼다(이벤트 연결만 뺌).
// 이름(경로)은 MrCallDockView가 찾는 이름과 맞아야 한다.
static class MrCallDockPrefabLayout
{
    const float PanelWidth = MrCallDockView.PanelWidth;
    const float VideoHeight = 520f;
    const float HeaderHeight = 100f;
    const float TabBarHeight = 76f;
    const float ContentHeight = 420f;

    public static GameObject Build(Font font)
    {
        float totalHeight = HeaderHeight + VideoHeight + TabBarHeight + ContentHeight;

        var root = new GameObject(MrCallDockView.PrefabName);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        root.GetComponent<RectTransform>().sizeDelta = new Vector2(PanelWidth, totalHeight);
        root.AddComponent<GraphicRaycaster>();
        root.AddComponent<TrackedDeviceGraphicRaycaster>();

        // 메뉴 패널과 같은 잡기 레시피: Kinematic Rigidbody + 캔버스 크기 BoxCollider + XRGrabInteractable
        var dockCollider = root.AddComponent<BoxCollider>();
        dockCollider.isTrigger = false;
        dockCollider.size = new Vector3(PanelWidth, totalHeight, 40f);
        var dockRb = root.AddComponent<Rigidbody>();
        dockRb.useGravity = false;
        dockRb.isKinematic = true;
        var dockGrab = root.AddComponent<XRGrabInteractable>();
        dockGrab.movementType = XRBaseInteractable.MovementType.Kinematic;
        dockGrab.throwOnDetach = false;

        var bg = root.AddComponent<Image>();
        bg.color = MrUiTheme.Panel;
        MrUiTheme.Round(bg, 24);

        BuildHeader(root.transform, font);
        var video = BuildVideoArea(root.transform, font);
        BuildDropZoneAndAlert(video);
        BuildTabs(root.transform, font);
        return root;
    }

    static void BuildHeader(Transform root, Font font)
    {
        var header = NewRect("Header", root);
        header.anchorMin = new Vector2(0f, 1f); header.anchorMax = new Vector2(1f, 1f);
        header.pivot = new Vector2(0.5f, 1f);
        header.sizeDelta = new Vector2(0f, HeaderHeight);
        header.anchoredPosition = Vector2.zero;

        var title = NewText("Title", header, font, 36, MrUiTheme.Ink, TextAnchor.UpperLeft);
        title.text = "작업 준비 중...";
        // 글씨가 칸보다 커도 그리게 하고, 오른쪽 닫기 버튼(56px)과 겹치지 않게 비켜 둔다.
        title.verticalOverflow = VerticalWrapMode.Overflow;
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        title.rectTransform.anchorMin = new Vector2(0f, 0.5f); title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.offsetMin = new Vector2(30f, 0f); title.rectTransform.offsetMax = new Vector2(-90f, -8f);

        var status = NewText("Status", header, font, 26, MrUiTheme.Warn, TextAnchor.LowerLeft);
        status.text = "";
        status.verticalOverflow = VerticalWrapMode.Overflow;
        status.rectTransform.anchorMin = new Vector2(0f, 0f); status.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        status.rectTransform.offsetMin = new Vector2(30f, 6f); status.rectTransform.offsetMax = new Vector2(-30f, 0f);

        var closeBg = NewRect("CloseButton", header).gameObject.AddComponent<Image>();
        closeBg.color = MrUiTheme.Danger;
        MrUiTheme.Round(closeBg, 12);
        var closeRect = closeBg.rectTransform;
        closeRect.anchorMin = new Vector2(1f, 1f); closeRect.anchorMax = new Vector2(1f, 1f);
        closeRect.pivot = new Vector2(1f, 1f);
        closeRect.sizeDelta = new Vector2(56f, 56f);
        closeRect.anchoredPosition = new Vector2(-16f, -12f);
        closeBg.gameObject.AddComponent<Button>().targetGraphic = closeBg;
        var closeLabel = NewText("Label", closeRect, font, 30, Color.white, TextAnchor.MiddleCenter);
        closeLabel.text = "✕";
        closeLabel.raycastTarget = false;
        Stretch(closeLabel.rectTransform);
    }

    static Transform BuildVideoArea(Transform root, Font font)
    {
        var video = NewRect("VideoArea", root);
        video.anchorMin = new Vector2(0f, 1f); video.anchorMax = new Vector2(1f, 1f);
        video.pivot = new Vector2(0.5f, 1f);
        video.sizeDelta = new Vector2(0f, VideoHeight);
        video.anchoredPosition = new Vector2(0f, -HeaderHeight);
        video.gameObject.AddComponent<Image>().color = new Color(0.08f, 0.09f, 0.1f);

        var timeBg = NewRect("CallTimeBadge", video).gameObject.AddComponent<Image>();
        timeBg.color = new Color(0f, 0f, 0f, 0.5f);
        MrUiTheme.Round(timeBg, 8);
        var timeRect = timeBg.rectTransform;
        timeRect.anchorMin = new Vector2(1f, 1f); timeRect.anchorMax = new Vector2(1f, 1f);
        timeRect.pivot = new Vector2(1f, 1f);
        timeRect.sizeDelta = new Vector2(110f, 40f);
        timeRect.anchoredPosition = new Vector2(-16f, -16f);
        var timeText = NewText("Text", timeRect, font, 26, MrUiTheme.Danger, TextAnchor.MiddleCenter);
        timeText.text = "00:00";
        Stretch(timeText.rectTransform);

        // DockAgoraSession이 이 밑에 원격(AR) 영상 뷰를 만든다.
        Stretch(NewRect("VideoContainer", video));

        var spinner = NewRect("ConnectingSpinner", video);
        Stretch(spinner);
        spinner.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        var connecting = NewText("Text", spinner, font, 31, MrUiTheme.InkDim, TextAnchor.MiddleCenter);
        connecting.text = MrCallDockView.DefaultConnectingText;
        Stretch(connecting.rectTransform);
        return video;
    }

    // 정보공유 아이콘을 영상 위로 끌어 놓으면 AR로 전송(DropZone). 영상 배경에 바로 붙이면 DropZone이
    // 색을 투명으로 덮어써서, 맨 위(마지막 형제)에 투명 오버레이를 따로 둔다.
    static void BuildDropZoneAndAlert(Transform video)
    {
        var overlay = NewRect("DropZoneOverlay", video);
        Stretch(overlay);
        var overlayImg = overlay.gameObject.AddComponent<Image>();
        var dropZone = overlay.gameObject.AddComponent<DropZone>();
        dropZone.dropZoneImage = overlayImg;

        var alertBg = NewRect("ShareAlert", video).gameObject.AddComponent<Image>();
        alertBg.color = new Color(0f, 0f, 0f, 0.75f);
        MrUiTheme.Round(alertBg, 10);
        var alertRect = alertBg.rectTransform;
        alertRect.anchorMin = new Vector2(0.5f, 0f); alertRect.anchorMax = new Vector2(0.5f, 0f);
        alertRect.pivot = new Vector2(0.5f, 0f);
        alertRect.sizeDelta = new Vector2(460f, 64f);
        alertRect.anchoredPosition = new Vector2(0f, 16f);
        alertBg.gameObject.SetActive(false);

        // TextMeshProUGUI는 글꼴을 비워 두면 TMP_Settings.defaultFontAsset을 쓴다.
        var alertText = NewRect("Text", alertRect).gameObject.AddComponent<TMPro.TextMeshProUGUI>();
        alertText.fontSize = 26; alertText.color = Color.white;
        alertText.alignment = TMPro.TextAlignmentOptions.Center;
        Stretch(alertText.rectTransform);

        dropZone.alertPanel = alertBg.gameObject;
        dropZone.alertText = alertText;
    }

    static void BuildTabs(Transform root, Font font)
    {
        var tabBar = NewRect("TabBar", root);
        tabBar.anchorMin = new Vector2(0f, 1f); tabBar.anchorMax = new Vector2(1f, 1f);
        tabBar.pivot = new Vector2(0.5f, 1f);
        tabBar.sizeDelta = new Vector2(0f, TabBarHeight);
        tabBar.anchoredPosition = new Vector2(0f, -(HeaderHeight + VideoHeight));
        var layout = tabBar.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = true;
        // 2026-12-17: Control이 꺼져 있으면 탭 크기가 기본값 100으로 남아(간격만 벌어짐) 글자가 줄바꿈되거나
        // 탭 밖으로 삐져나왔다. 켜야 탭들이 패널 폭을 똑같이 나눠 가진다.
        layout.childControlWidth = true; layout.childControlHeight = true;

        foreach (var (name, label) in MrCallDockView.TabNames)
            CreateTab(tabBar, name, label, font);

        var content = NewRect("ContentArea", root);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = new Vector2(0f, ContentHeight);
        content.anchoredPosition = new Vector2(0f, -(HeaderHeight + VideoHeight + TabBarHeight));

        // 작업가이드·3D모델 탭은 빈 자리 - 각 패널이 Start에서 자기 UI를 여기로 옮겨 붙인다.
        CreateEmptyTab(content, "GuideContent");
        CreateShareTab(content, font);
        CreateEmptyTab(content, "ModelContent");
    }

    static void CreateEmptyTab(Transform parent, string name)
    {
        var rect = NewRect(name, parent);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(10f, 10f); rect.offsetMax = new Vector2(-10f, -10f);
        rect.gameObject.SetActive(false);
    }

    // "파일공유·지시" 탭 - 씬의 정보공유_상세와 지시하기를 여는 버튼 두 개
    static void CreateShareTab(Transform parent, Font font)
    {
        var rect = NewRect("ShareContent", parent);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(30f, 20f); rect.offsetMax = new Vector2(-30f, -20f);

        var hint = NewText("Hint", rect, font, 26, MrUiTheme.InkDim, TextAnchor.UpperCenter);
        hint.text = "파일공유: 자료 아이콘을 화상통화 화면에 드래그하면 AR에 전송됩니다.\n지시하기: 현재 화면을 캡처해서 화살표·스티커로 짚어 AR에 전송합니다.";
        hint.horizontalOverflow = HorizontalWrapMode.Wrap;
        hint.rectTransform.anchorMin = new Vector2(0f, 0.5f); hint.rectTransform.anchorMax = new Vector2(1f, 1f);
        hint.rectTransform.offsetMin = Vector2.zero; hint.rectTransform.offsetMax = Vector2.zero;

        CreateActionButton(rect, font, "FileShareBtn", "파일공유 열기", new Vector2(0f, 104f));
        CreateActionButton(rect, font, "OpenInstructionBtn", "지시하기 열기", new Vector2(0f, 10f));
        rect.gameObject.SetActive(false);
    }

    static void CreateActionButton(Transform parent, Font font, string name, string label, Vector2 pos)
    {
        var img = NewRect(name, parent).gameObject.AddComponent<Image>();
        img.color = MrUiTheme.AccentSoft;
        MrUiTheme.Round(img, 16);
        img.gameObject.AddComponent<Button>().targetGraphic = img;
        var rect = img.rectTransform;
        rect.anchorMin = new Vector2(0.5f, 0f); rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.sizeDelta = new Vector2(320f, 84f);
        rect.anchoredPosition = pos;
        var text = NewText("Label", rect, font, 31, MrUiTheme.Ink, TextAnchor.MiddleCenter);
        text.text = label;
        text.raycastTarget = false;
        Stretch(text.rectTransform);
    }

    static void CreateTab(Transform parent, string name, string label, Font font)
    {
        var img = NewRect(name, parent).gameObject.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0f); // 클릭 영역용 - 배경은 투명
        img.gameObject.AddComponent<Button>().targetGraphic = img;

        var text = NewText("Label", img.rectTransform, font, 31, MrUiTheme.InkDim, TextAnchor.MiddleCenter);
        text.text = label;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow; // 탭 이름은 줄바꿈 없이 한 줄로
        text.rectTransform.anchorMin = new Vector2(0f, 0.2f); text.rectTransform.anchorMax = new Vector2(1f, 1f);
        text.rectTransform.offsetMin = Vector2.zero; text.rectTransform.offsetMax = Vector2.zero;

        var underline = NewRect("Underline", img.rectTransform).gameObject.AddComponent<Image>();
        underline.color = MrUiTheme.Accent;
        underline.rectTransform.anchorMin = new Vector2(0.15f, 0f); underline.rectTransform.anchorMax = new Vector2(0.85f, 0f);
        underline.rectTransform.sizeDelta = new Vector2(0f, 3f);
        underline.rectTransform.anchoredPosition = new Vector2(0f, 8f);
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.AddComponent<RectTransform>();
    }

    static Text NewText(string name, Transform parent, Font font, int size, Color color, TextAnchor anchor)
    {
        var t = NewRect(name, parent).gameObject.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.color = color; t.alignment = anchor;
        return t;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }
}

// 알림 상세의 처음 모양 (기능 정의서 AL_02·AL_03). 이름(경로)은 MrAlarmDetailView가 찾는 이름과 맞아야 한다.
// 위에서부터 헤더(제목·닫기) / 심각도 배지 + 설비명 / 코드·발생 시각·상태 / 설명 / 처리 이력 / 상태 줄 / 확인·처리 완료 버튼.
static class MrAlarmDetailPrefabLayout
{
    const float Width = 760f;
    const float Height = 720f;
    const float Pad = 36f;

    public static GameObject Build(Font font)
    {
        var root = new GameObject(MrAlarmDetailView.PrefabName);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        root.GetComponent<RectTransform>().sizeDelta = new Vector2(Width, Height);
        root.AddComponent<GraphicRaycaster>();
        root.AddComponent<TrackedDeviceGraphicRaycaster>();

        // 도크와 같은 잡기 레시피 - 손으로 옮길 수 있게
        var col = root.AddComponent<BoxCollider>();
        col.size = new Vector3(Width, Height, 40f);
        var rb = root.AddComponent<Rigidbody>();
        rb.useGravity = false; rb.isKinematic = true;
        var grab = root.AddComponent<XRGrabInteractable>();
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;

        var bg = root.AddComponent<Image>();
        bg.color = MrUiTheme.Panel;
        MrUiTheme.Round(bg, 24);

        // 헤더
        var header = Rect("Header", root.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 96f));
        var title = Label("Title", header, font, 36, MrUiTheme.Ink, TextAnchor.MiddleLeft, "알림 상세");
        title.fontStyle = FontStyle.Bold;
        title.rectTransform.anchorMin = Vector2.zero; title.rectTransform.anchorMax = Vector2.one;
        title.rectTransform.offsetMin = new Vector2(Pad, 0f); title.rectTransform.offsetMax = new Vector2(-100f, 0f);
        var close = Rect("CloseButton", header, Vector2.one, Vector2.one, Vector2.one, new Vector2(-16f, -16f), new Vector2(64f, 64f));
        var closeBg = close.gameObject.AddComponent<Image>();
        closeBg.color = MrUiTheme.Danger; MrUiTheme.Round(closeBg, 12);
        close.gameObject.AddComponent<Button>().targetGraphic = closeBg;
        Stretch(Label("Label", close, font, 32, Color.white, TextAnchor.MiddleCenter, "✕").rectTransform);

        // 심각도 배지 + 설비명
        float y = -110f;
        var sev = Rect("Severity", root.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Pad, y), new Vector2(110f, 52f));
        var sevBg = sev.gameObject.AddComponent<Image>();
        sevBg.color = MrUiTheme.Danger; MrUiTheme.Round(sevBg, 12);
        Stretch(Label("Label", sev, font, 28, Color.white, TextAnchor.MiddleCenter, "위험").rectTransform);
        var eq = Label("Equipment", root.transform, font, 34, MrUiTheme.Ink, TextAnchor.MiddleLeft, "설비명");
        eq.fontStyle = FontStyle.Bold;
        Place(eq.rectTransform, new Vector2(Pad + 130f, y), new Vector2(Width - Pad * 2 - 130f, 52f));

        y -= 70f;
        Place(Label("Meta", root.transform, font, 24, MrUiTheme.InkDim, TextAnchor.MiddleLeft, "코드 · 발생 시각 · 상태").rectTransform,
            new Vector2(Pad, y), new Vector2(Width - Pad * 2, 36f));

        y -= 52f;
        var desc = Label("Description", root.transform, font, 28, MrUiTheme.Ink, TextAnchor.UpperLeft, "알람 설명");
        desc.horizontalOverflow = HorizontalWrapMode.Wrap; desc.verticalOverflow = VerticalWrapMode.Truncate;
        Place(desc.rectTransform, new Vector2(Pad, y), new Vector2(Width - Pad * 2, 130f));

        y -= 146f;
        var hist = Label("History", root.transform, font, 22, MrUiTheme.InkDim, TextAnchor.UpperLeft, "처리 이력");
        hist.horizontalOverflow = HorizontalWrapMode.Wrap; hist.verticalOverflow = VerticalWrapMode.Truncate;
        hist.lineSpacing = 1.2f;
        Place(hist.rectTransform, new Vector2(Pad, y), new Vector2(Width - Pad * 2, 160f));

        // 아래: 상태 줄 + 버튼 두 개
        var status = Label("Status", root.transform, font, 24, MrUiTheme.Warn, TextAnchor.MiddleCenter, "");
        var srt = status.rectTransform;
        srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0f); srt.pivot = new Vector2(0.5f, 0f);
        srt.anchoredPosition = new Vector2(0f, 128f); srt.sizeDelta = new Vector2(Width - Pad * 2, 36f);

        var buttons = Rect("Buttons", root.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 32f), new Vector2(-Pad * 2, 84f));
        var hl = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 24f; hl.childControlWidth = hl.childControlHeight = true; hl.childForceExpandWidth = hl.childForceExpandHeight = true;
        ActionButton(buttons, font, "AckButton", "확인", MrUiTheme.AccentSoft, MrUiTheme.Ink);
        ActionButton(buttons, font, "ResolveButton", "처리 완료", MrUiTheme.Accent, Color.white);
        return root;
    }

    static void ActionButton(Transform parent, Font font, string name, string label, Color bgColor, Color textColor)
    {
        var rt = new GameObject(name).AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = bgColor; MrUiTheme.Round(img, 16);
        rt.gameObject.AddComponent<Button>().targetGraphic = img;
        Stretch(Label("Label", rt, font, 30, textColor, TextAnchor.MiddleCenter, label).rectTransform);
    }

    static RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var rt = new GameObject(name).AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        return rt;
    }

    // 왼쪽 위 기준 자리
    static void Place(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
    }

    static Text Label(string name, Transform parent, Font font, int size, Color color, TextAnchor anchor, string text)
    {
        var rt = new GameObject(name).AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.color = color; t.alignment = anchor; t.text = text;
        t.raycastTarget = false;
        return t;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }
}
