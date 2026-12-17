using System;
using UnityEngine;
using UnityEngine.UI;

// 화상통화 도크의 화면(Passive View). 프리팹(Resources/MrUi/MrCallDockCanvas)을 띄워 이름으로 찾아 연결하고,
// 표시용 메서드와 버튼 이벤트만 내놓는다. 2026-10-27 리팩토링 4단계: 예전엔 UI를 여기서 코드로 만들었는데,
// 그 코드는 프리팹을 굽는 에디터 도구(DevTools/Editor/MrUiPrefabBuilder)로 옮겼다 - 모양은 프리팹에서 고친다.
// 언제 무엇을 보여줄지는 MrCallDockPanel(Presenter)이 정한다 - 여기에는 통화·서버·배치 로직이 없다.
// 위쪽에 화상통화 영상을 크게, 그 아래 작업가이드/파일공유·지시/3D모델/그리기 탭. 탭 내용은 다른 패널
// (WorkGuidePanel/ModelRotateTestPanel/LiveDrawOverlay)이 GuideContent/ModelContent/DrawContent 자리에 끼워 넣는다.
public class MrCallDockView
{
    public enum Tab { Guide, Share, Model, Draw }

    public const float PanelWidth = 900f;
    public const string PrefabName = "MrCallDockCanvas";
    // 탭 오브젝트 이름과 글자 - 프리팹을 구울 때와 연결할 때 같이 쓴다(순서 = Tab 순서).
    public static readonly (string name, string label)[] TabNames =
    {
        ("Tab_작업가이드", "작업가이드"), ("Tab_파일공유·지시", "파일공유·지시"), ("Tab_3D모델", "3D모델"), ("Tab_그리기", "그리기"),
    };

    public const string DefaultConnectingText = "연결 대기 중";

    public event Action CloseClicked;
    public event Action<Tab> TabClicked;
    public event Action FileShareClicked;
    public event Action InstructionClicked;

    public GameObject Root { get; private set; }
    public Transform Transform => Root.transform;
    public bool IsVisible => Root.activeSelf;

    // 원격(AR) 영상 뷰가 만들어지는 자리 - DockAgoraSession이 여기에 붙이고, 지시하기 캡처도 여기서 한다.
    public RectTransform VideoContainer { get; private set; }
    public RectTransform GuideContent { get; private set; }
    public RectTransform ModelContent { get; private set; }
    public RectTransform DrawContent { get; private set; }

    // 파일공유(DropZone)와 지시하기(InstructionDrawing) 전송 결과가 같이 쓰는 검은 토스트
    public GameObject ShareAlert { get; private set; }
    public TMPro.TMP_Text ShareAlertText { get; private set; }

    GameObject connectingSpinner;
    Text connectingText;
    Text callTimeText, headerTitleText, headerStatusText;

    Image guideUnderline, shareUnderline, modelUnderline, drawUnderline;
    Text guideTabLabel, shareTabLabel, modelTabLabel, drawTabLabel;
    GameObject guideContentGo, shareContentGo, modelContentGo, drawContentGo;

    public MrCallDockView()
    {
        Bind(LoadPrefab());
        SelectTab(Tab.Guide);
        Root.SetActive(false);
    }

    public void SetVisible(bool visible) => Root.SetActive(visible);

    public void SetHeader(string title, string status)
    {
        headerTitleText.text = title;
        headerStatusText.text = status;
    }

    public void SetCallTime(int seconds) => callTimeText.text = $"{seconds / 60:00}:{seconds % 60:00}";

    // 영상 영역의 "연결 대기 중" 문구 - 토큰 재시도/실패도 여기에 표시한다.
    public void SetConnectingText(string s) => connectingText.text = s;

    // 원격 영상이 들어오면 false(가림막 치움), 나가면 true
    public void SetWaitingForVideo(bool waiting) => connectingSpinner.SetActive(waiting);

    // 내가 먼저 나갈 땐 OnUserOffline이 안 와서 이전 영상 뷰가 남아있을 수 있다(재연결 시
    // MakeVideoView가 "이미 있다"고 착각해 예전 세션에 바인딩된 뷰를 재사용해버림 - 화면 안 뜸) -
    // JoinChannelVideoToken.OnDisable과 동일한 이유로 확실히 지운다.
    public void ClearRemoteVideo()
    {
        for (int i = VideoContainer.childCount - 1; i >= 0; i--)
            UnityEngine.Object.Destroy(VideoContainer.GetChild(i).gameObject);
    }

    public void SelectTab(Tab tab)
    {
        guideContentGo.SetActive(tab == Tab.Guide);
        shareContentGo.SetActive(tab == Tab.Share);
        modelContentGo.SetActive(tab == Tab.Model);
        drawContentGo.SetActive(tab == Tab.Draw);

        guideUnderline.gameObject.SetActive(tab == Tab.Guide);
        shareUnderline.gameObject.SetActive(tab == Tab.Share);
        modelUnderline.gameObject.SetActive(tab == Tab.Model);
        drawUnderline.gameObject.SetActive(tab == Tab.Draw);

        guideTabLabel.color = tab == Tab.Guide ? MrUiTheme.Accent : MrUiTheme.InkDim;
        shareTabLabel.color = tab == Tab.Share ? MrUiTheme.Accent : MrUiTheme.InkDim;
        modelTabLabel.color = tab == Tab.Model ? MrUiTheme.Accent : MrUiTheme.InkDim;
        drawTabLabel.color = tab == Tab.Draw ? MrUiTheme.Accent : MrUiTheme.InkDim;
    }

    // ───────────────────────────── 프리팹 연결 ─────────────────────────────

    static GameObject LoadPrefab()
    {
        var prefab = Resources.Load<GameObject>("MrUi/" + PrefabName);
        if (prefab == null)
            throw new InvalidOperationException($"[MrCallDockView] 프리팹 없음: Resources/MrUi/{PrefabName} - Tools/MR/UI 프리팹 굽기로 만든다");
        var go = UnityEngine.Object.Instantiate(prefab);
        go.name = PrefabName;
        return go;
    }

    void Bind(GameObject root)
    {
        Root = root;
        var t = root.transform;

        headerTitleText = Find<Text>(t, "Header/Title");
        headerStatusText = Find<Text>(t, "Header/Status");
        Find<Button>(t, "Header/CloseButton").onClick.AddListener(() => CloseClicked?.Invoke());

        callTimeText = Find<Text>(t, "VideoArea/CallTimeBadge/Text");
        VideoContainer = Find<RectTransform>(t, "VideoArea/VideoContainer");
        connectingSpinner = Find<Transform>(t, "VideoArea/ConnectingSpinner").gameObject;
        connectingText = Find<Text>(t, "VideoArea/ConnectingSpinner/Text");
        ShareAlert = Find<Transform>(t, "VideoArea/ShareAlert").gameObject;
        ShareAlertText = Find<TMPro.TMP_Text>(t, "VideoArea/ShareAlert/Text");

        var tabs = new Text[TabNames.Length];
        var underlines = new Image[TabNames.Length];
        for (int i = 0; i < TabNames.Length; i++)
        {
            var tab = (Tab)i;
            var tabT = Find<Transform>(t, "TabBar/" + TabNames[i].name);
            tabT.GetComponent<Button>().onClick.AddListener(() => TabClicked?.Invoke(tab));
            tabs[i] = Find<Text>(tabT, "Label");
            underlines[i] = Find<Image>(tabT, "Underline");
        }
        (guideTabLabel, shareTabLabel, modelTabLabel, drawTabLabel) = (tabs[0], tabs[1], tabs[2], tabs[3]);
        (guideUnderline, shareUnderline, modelUnderline, drawUnderline) = (underlines[0], underlines[1], underlines[2], underlines[3]);

        GuideContent = Find<RectTransform>(t, "ContentArea/GuideContent");
        ModelContent = Find<RectTransform>(t, "ContentArea/ModelContent");
        DrawContent = Find<RectTransform>(t, "ContentArea/DrawContent");
        guideContentGo = GuideContent.gameObject;
        modelContentGo = ModelContent.gameObject;
        drawContentGo = DrawContent.gameObject;
        shareContentGo = Find<Transform>(t, "ContentArea/ShareContent").gameObject;
        Find<Button>(t, "ContentArea/ShareContent/FileShareBtn").onClick.AddListener(() => FileShareClicked?.Invoke());
        Find<Button>(t, "ContentArea/ShareContent/OpenInstructionBtn").onClick.AddListener(() => InstructionClicked?.Invoke());
    }

    // 프리팹을 고치다 이름이 바뀌면 어디가 빠졌는지 바로 알 수 있게 경로를 남긴다.
    static T Find<T>(Transform root, string path) where T : Component
    {
        var child = root.Find(path);
        var c = child != null ? child.GetComponent<T>() : null;
        if (c == null) throw new InvalidOperationException($"[MrCallDockView] 프리팹에 {path} ({typeof(T).Name}) 없음");
        return c;
    }
}
