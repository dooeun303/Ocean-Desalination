using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using GLTFast;

// 원격지원 도크의 "3D모델" 탭. "3D 모델 열기"를 누르면 지금 지원 중인 설비의 모델(.glb)을 서버에서 받아 띄운다.
// 어떤 파일을 띄울지는 씬의 설비마다 EquipmentMarker "원격지원 3D 모델" 칸에 적혀 있다. 새 파일은
// Tools > MR > 설비 3D 파일 만들기(EquipmentModelExporter)로 만들어 서버 uploads 폴더에 넣는다.
// 컨트롤러(XRGrabInteractable)로 잡고 돌릴 수 있게 한다. 잡고 있는 동안 회전값이 바뀔
// 때마다(각도 차이 0.1도 이상, 15Hz로 스로틀) VideoCallSignalingMR.SendModelRotation()으로
// 스트리밍되어 AR쪽 3D 모델 화면에 실시간 반영된다. 컨트롤러 레이로 특정 부위를
// 가리키면 부위 이름(콜라이더=GLB 노드 이름)과 좌표를 model_point로 함께 보내 AR에서도 같은
// 지점에 빨간 마커가 뜨게 한다.
// WorkGuidePanel.cs와 동일하게 [RuntimeInitializeOnLoadMethod]로 씬 수정 없이 자동 부팅한다.
public class ModelRotateTestPanel : MonoBehaviour
{
    public static ModelRotateTestPanel Instance;

    // 2026-08-24: MR 통합 도크(MrCallDockPanel) "3D모델" 탭에 넣기 위해 추가. 모델 자체는
    // XRGrabInteractable로 손으로 잡고 돌리는 3D 오브젝트라 평평한 UI 패널 안에 억지로 넣으면
    // 잡기 상호작용이 꼬일 수 있어서, 모델은 지금처럼 카메라 앞 공간에 그대로 띄우고 열기/닫기
    // 버튼만 도크 탭 안으로 옮긴다. WorkGuidePanel.SetEmbedParent와 이름은
    // 비슷하지만 대상이 다름(전체 패널이 아니라 버튼만).
    RectTransform controlsEmbedParent;
    bool controlsEmbedded;

    // 띄울 모델은 설비마다 다르다 - 씬에서 설비를 선택해 EquipmentMarker의 "원격지원 3D 모델" 칸에 적는다.
    const string UploadsPath = "/uploads/";
    const int PartModelFirstStep = 3; // 작업 가이드 4·5단계(StepIndex는 0부터)는 부품 모델
    const int PartModelLastStep = 4;
    const float TargetSize = 0.4f; // 도크 3D모델 칸(높이 0.63m)보다 앞에 떠서 더 크게 보이는 것까지 감안한 크기
    const float MaxDiagonal = 0.52f; // 옆으로도 두꺼운 설비(P-202 등)는 더 앞으로 나와 크게 보이므로 대각선 길이도 제한한다
    const float SendInterval = 1f / 15f; // 15Hz로 스트리밍 - 너무 자주 보내면 서버/소켓에 부담
    const float PointSendInterval = 1f / 15f;
    const float KeyboardRotateSpeed = 90f; // 에디터 테스트용 W/S/A/D 키보드 회전 속도(도/초)
    const float PointerToleranceRadius = 0.02f; // 베어링처럼 작은 부품 포인팅 보조 SphereCast 반지름
    const float PointerMaxDistance = 10f; // 보조 SphereCast 최대 사거리

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap() => MrMainScene.OnLoaded(Create);

    static void Create()
    {
        var go = new GameObject("ModelRotateTestPanel");
        go.AddComponent<ModelRotateTestPanel>();
    }

    GameObject toggleCanvasGo;
    Text toggleLabel;
    Image toggleBg;
    Button toggleButton;

    GameObject pointMarker;

    GameObject modelRoot;
    GltfImport currentGltf;
    XRGrabInteractable grabInteractable;
    bool modelActive;
    bool loadInFlight;
    float sendTimer;
    Quaternion lastSentRotation;
    string currentModelUrl; // 지금 떠 있는 모델이 어느 URL인지 - 작업가이드 단계에 맞춰 바꿀 때 비교용
    int loadToken; // AR쪽 ModelRotateTestDemo와 동일한 이유(Load 도중 또 Load가 불리면 먼저 것이
    // 나중에 끝나며 modelRoot를 덮어써 이전 모델이 안 지워지고 남는 버그 방지)로 순번표를 둔다.
    bool lastEmbedVisible = true; // 3D모델 탭이 지금 보이는지 - 바뀔 때만 AR에 model_view를 보내기 위한 비교용

    readonly List<Collider> pointColliders = new List<Collider>();
    float pointSendTimer;
    bool wasPointing;
    XRRayInteractor[] rayInteractors;

    // 도크 3D모델 탭 안의 자리. 오른쪽 버튼 칸(X=0.86)을 피해 왼쪽으로 밀고, 아래로 삐져나오지 않게 조금 올린다.
    static readonly Vector3 EmbedSlot = new Vector3(-150f, 30f, 0f);
    // 도크(UIOnTop)보다 나중에 그려지는 레이어 - 컨트롤러와 같이 쓴다(MrControllerOnTop 참고).
    const string OnTopLayerName = "ControllerOnTop";
    float modelRadius; // 모델 중심에서 가장 먼 곳까지(m) - 이만큼 도크 앞으로 빼면 어느 쪽으로 돌려도 판에 안 파묻힌다

    string channelName;
    EquipmentMarker equipment; // 지금 지원 중인 설비(설비를 못 찾은 통화면 null)

    void Awake()
    {
        Instance = this;
        BuildToggleUI();
        // 2026-08-24: "화상통화 시작 전부터 토글 버튼이 항상 떠 있음" 피드백 - 원래는 이 스크립트만
        // WorkGuidePanel과 달리 통화 상태를 구독하지 않아서 앱 시작부터 계속 떠
        // 있었다. 나머지 두 패널과 동일하게 OnCallAccepted/OnCallEnded에 맞춰 켜고 끈다.
        toggleCanvasGo.SetActive(false);
    }

    // 열기/닫기 버튼을 parent 안 오른쪽에 놓는다. 버튼은 260x80 고정 크기 그대로 둔다.
    // 2026-08-24: 모델 본체도 이 박스 안에 같이 들어오게 되면서(OpenModel 참고) 버튼을 중앙(0.5)
    // 대신 오른쪽(0.86)으로 밀어 왼쪽에 모델이 놓일 자리를 비워뒀다.
    public void SetControlsEmbedParent(RectTransform parent)
    {
        if (parent == null) return;
        controlsEmbedParent = parent;
        controlsEmbedded = true;

        PlaceEmbeddedControl(toggleCanvasGo.transform, parent, 0.5f);
    }

    static void PlaceEmbeddedControl(Transform canvasTransform, RectTransform parent, float verticalAnchor)
    {
        canvasTransform.SetParent(parent, false);
        var rt = (RectTransform)canvasTransform;
        rt.anchorMin = new Vector2(0.86f, verticalAnchor);
        rt.anchorMax = new Vector2(0.86f, verticalAnchor);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
    }

    void OnEnable()
    {
        VideoCallSignalingMR.OnCallAccepted += HandleCallAccepted;
        VideoCallSignalingMR.OnCallEnded += HandleCallEnded;
        VideoCallSignalingMR.OnCallRejected += HandleCallRejected;
    }

    void OnDisable()
    {
        VideoCallSignalingMR.OnCallAccepted -= HandleCallAccepted;
        VideoCallSignalingMR.OnCallEnded -= HandleCallEnded;
        VideoCallSignalingMR.OnCallRejected -= HandleCallRejected;
    }

    void HandleCallAccepted(string channel)
    {
        channelName = channel;
        equipment = MrArrivalState.SupportEquipment;
        if (modelActive) CloseModel(); // 이전 통화의 설비 모델이 남지 않게
        else ShowClosedState();
        toggleCanvasGo.SetActive(true);
    }

    void HandleCallEnded(string channel)
    {
        if (channel != channelName) return;
        toggleCanvasGo.SetActive(false);
        if (modelActive) CloseModel(); // 통화 끝나면 열려 있던 모델도 같이 정리
    }

    void HandleCallRejected(string channel)
    {
        toggleCanvasGo.SetActive(false);
    }

    void OnToggleClicked()
    {
        if (modelActive) CloseModel();
        else OpenModel(DesiredModelUrl());
    }

    // 지금 설비와 작업 단계에 맞는 모델 주소. 모델이 없는 설비면 null.
    string DesiredModelUrl()
    {
        if (equipment == null || string.IsNullOrEmpty(equipment.modelFileName)) return null;
        var guide = WorkGuidePanel.Instance;
        bool partStep = guide != null && guide.StepIndex >= PartModelFirstStep && guide.StepIndex <= PartModelLastStep;
        bool usePart = partStep && !string.IsNullOrEmpty(equipment.partModelFileName);
        return ServerConfig.BaseUrl + UploadsPath + (usePart ? equipment.partModelFileName : equipment.modelFileName);
    }

    // 이미 모델이 떠 있는 상태에서 다른 주소로 다시 부르면(Update의 단계 체크) 기존 모델을 지우고 새로 불러온다.
    async void OpenModel(string loadUrl)
    {
        if (loadInFlight || loadUrl == null) return;
        int myToken = ++loadToken;
        loadInFlight = true;
        modelActive = true;
        toggleLabel.text = "닫기";
        toggleBg.color = MrUiTheme.Danger;
        toggleLabel.color = Color.white;

        var gltf = new GltfImport();
        bool loaded = await gltf.Load(loadUrl);
        if (myToken != loadToken) { gltf.Dispose(); return; } // 그 사이 더 최신 호출이 시작됨 - 조용히 포기
        if (!loaded)
        {
            Debug.LogWarning("[ModelRotateTestPanel] 모델 로드 실패: " + loadUrl);
            gltf.Dispose();
            loadInFlight = false;
            CloseModel();
            return;
        }

        // 이미 떠 있던 모델(단계가 바뀌어 다시 불린 경우)은 여기서 지운다 - 새 모델 인스턴스화
        // 직전에 지워야 화면에 잠깐이라도 두 모델이 겹쳐 보이는 일이 없다.
        DestroyCurrentModel();

        var root = new GameObject("MRRotateTestModel");
        // 2026-08-24: "AR처럼 모델도 박스 안에 있어야 한다" 피드백 - 도크 "3D모델" 탭에 임베드된
        // 경우엔 그 박스 안(controlsEmbedParent 기준 로컬좌표)에 두고, 임베드 안 된 경우(다른 씬)엔
        // 기존처럼 카메라 앞 1m에 띄운다(손을 뻗어 잡을 수 있는 거리).
        if (controlsEmbedParent != null)
        {
            root.transform.SetParent(controlsEmbedParent, false);
            root.transform.localPosition = EmbedSlot;
            root.transform.localRotation = Quaternion.identity;
        }
        else
        {
            var cam = Camera.main;
            if (cam != null)
            {
                root.transform.position = cam.transform.position + cam.transform.forward * 1.0f;
                root.transform.rotation = Quaternion.identity;
            }
        }

        bool instantiated = await gltf.InstantiateMainSceneAsync(root.transform);
        if (myToken != loadToken) { gltf.Dispose(); Destroy(root); return; } // 위와 동일한 이유로 포기
        if (!instantiated)
        {
            Debug.LogWarning("[ModelRotateTestPanel] 모델 인스턴스화 실패: " + loadUrl);
            gltf.Dispose();
            Destroy(root);
            loadInFlight = false;
            CloseModel();
            return;
        }

        modelRoot = root;
        currentGltf = gltf;
        currentModelUrl = loadUrl;
        NormalizeScale(modelRoot);
        // 2026-08-26: "3D모델 눌러도 안 보인다" 실기 확인 - NormalizeScale은 Renderer.bounds(월드
        // 공간)로 재는데, 이 시점엔 modelRoot가 이미 controlsEmbedParent 밑에 들어가 있어서
        // bounds 자체가 부모의 HudScale(0.0015)까지 이미 반영된 상태다. 즉 TargetSize/maxDim
        // 계산만으로 이미 부모 스케일이 자동으로 상쇄돼 정확히 TargetSize 크기가 나온다.
        // 그런데 예전엔 여기서 lossyScale로 한 번 더 나눠서 "이중 보정"을 했었다 - 그 결과 부모
        // 스케일의 역수(1/0.0015 ≈ 667배)만큼 모델이 실제보다 훨씬 커져서, 카메라가 모델 속에
        // 파묻혀 아무것도 안 보이는 상태였다(콜라이더는 존재해서 "레이 인터랙터 찾음" 로그는 정상
        // 출력됐음). AR쪽 NormalizeAndCenter도 이런 추가 보정이 없다 - 그냥 지운다.
        modelRadius = MeasureRadius(modelRoot);
        SetupGrabInteraction(modelRoot);
        if (controlsEmbedParent != null) DrawOverDock(modelRoot);
        KeepInDockSlot();
        loadInFlight = false;

        // "MR에서 3D 모델을 열면 AR에도 같은 모델이 떠야 한다" - 실제로 열렸을 때만 보낸다
        // (embed된 탭이 지금 화면에 보이는 상태일 때만 - 안 그러면 탭 전환 중 잠깐 열렸다 닫히는
        // 걸로 오인해서 AR에 안 보이는 채로 열렸다는 신호를 보낼 수 있음).
        lastEmbedVisible = controlsEmbedParent == null || controlsEmbedParent.gameObject.activeInHierarchy;
        if (lastEmbedVisible)
            VideoCallSignalingMR.Instance?.SendModelView(true, currentModelUrl); // 실제로 로드한 URL그대로
    }

    // AR쪽 ModelRotateTestDemo.NormalizeAndCenter와 반드시 동일해야 한다 - 여기서 중심을
    // 로컬 원점으로 옮기지 않으면, "모델 로컬좌표"의 기준점 자체가 MR/AR에서 어긋나서
    // model_point로 보낸 좌표가 양쪽에서 서로 다른 부위를 가리키게 된다(실기 확인:
    // MR에서 목을 가리켰는데 AR엔 머리 위에 찍히는 식으로 계속 어긋남).
    static void NormalizeScale(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;

        var bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);

        var localCenter = root.transform.InverseTransformPoint(bounds.center);
        foreach (Transform child in root.transform)
            child.localPosition -= localCenter;

        float maxDim = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        if (maxDim > 0.0001f)
            root.transform.localScale = Vector3.one * Mathf.Min(TargetSize / maxDim, MaxDiagonal / bounds.size.magnitude);
    }

    static float MeasureRadius(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0f;
        var bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        return bounds.extents.magnitude;
    }

    // 도크는 깊이 비교 없이 맨 위에 그려져서(MrUiOnTop) 모델을 그냥 두면 항상 도크 뒤에 보인다.
    // 모델을 도크 다음에 그리는 레이어로 옮기고, 앞에 있는 설비에도 안 가려지게 그 자리의 깊이를 먼저 지운다.
    static void DrawOverDock(GameObject root)
    {
        int layer = LayerMask.NameToLayer(OnTopLayerName);
        var shader = Resources.Load<Shader>("MrUi/ClearDepth");
        if (layer < 0 || shader == null) { Debug.LogError("[ModelRotateTestPanel] 레이어 또는 ClearDepth 셰이더가 없어 모델이 도크에 가려집니다."); return; }

        var clearDepth = new Material(shader);
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            mf.gameObject.layer = layer;
            if (mf.sharedMesh == null) continue;

            var go = new GameObject("ClearDepth") { layer = layer };
            go.transform.SetParent(mf.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var materials = new Material[mf.sharedMesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++) materials[i] = clearDepth;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
        }
    }

    // 모델을 도크 앞 제자리에 붙잡아 둔다. 잡고 있는 동안 XRGrabInteractable이 모델을 도크에서 떼어 놓으므로
    // 부모에 맡기지 않고 매 프레임 자리를 맞춘다. 회전은 건드리지 않는다.
    void KeepInDockSlot()
    {
        if (modelRoot == null || controlsEmbedParent == null) return;
        var t = modelRoot.transform;
        bool held = grabInteractable != null && grabInteractable.isSelected;
        if (!held && t.parent != controlsEmbedParent) t.SetParent(controlsEmbedParent, true);
        t.position = controlsEmbedParent.TransformPoint(EmbedSlot) - controlsEmbedParent.forward * modelRadius;
    }

    void LateUpdate() => KeepInDockSlot();

    // XR Interaction Toolkit으로 컨트롤러가 잡을 수 있게 만든다 - Rigidbody+Collider는
    // glTF 임포트에 안 딸려오므로 직접 붙인다. 잡으면 제자리에서 회전만 하고 위치는 움직이지 않는다.
    //
    // 콜라이더는 그랩/포인팅 공용으로 각 메시 그대로의 MeshCollider만 쓴다 - 처음엔 그랩을
    // 더 너그럽게 하려고 오리 전체를 감싸는 구(Sphere) 콜라이더를 따로 뒀었는데, 그러면 레이가
    // (보이지 않는) 구 표면에 먼저 맞아버려서 그 안쪽의 실제 메시 콜라이더까지 도달을 못 하고,
    // 구와 실제 표면이 거의 겹치는 부분(목 근처)에서만 어느 쪽에 맞을지 애매해 결과가 들쭉날쭉
    // 했다(실기 확인). 콜라이더를 하나로 통일하면 이 가림 문제 자체가 없어진다.
    void SetupGrabInteraction(GameObject root)
    {
        var rb = root.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = true; // XRGrabInteractable이 직접 포즈를 옮기므로 물리 시뮬레이션 불필요

        // XRBaseInteractable.Awake()가 colliders 리스트를 안 채워주면 GetComponentsInChildren로
        // 자동 수집하므로(트리거는 제외), AddComponent<XRGrabInteractable>() 전에 메시 콜라이더를
        // 먼저 붙여둬야 그랩이 이 콜라이더들을 인식한다.
        pointColliders.Clear();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            // 콜라이더는 자식으로 따로 둔다 - 모델을 그리는 레이어(DrawOverDock)는 컨트롤러 레이가 맞히지 않는다.
            // 이름은 부위 이름 그대로여야 한다(UpdatePointing이 콜라이더 이름으로 부위를 찾는다).
            var colliderGo = new GameObject(mf.gameObject.name);
            colliderGo.transform.SetParent(mf.transform, false);
            var mc = colliderGo.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false; // Kinematic Rigidbody라 non-convex도 허용됨 - 실제 표면 그대로 씀
            pointColliders.Add(mc);
        }

        grabInteractable = root.AddComponent<XRGrabInteractable>();
        grabInteractable.movementType = XRBaseInteractable.MovementType.Kinematic;
        grabInteractable.throwOnDetach = false;
        grabInteractable.trackPosition = false; // 제자리 회전만 - 위치는 KeepInDockSlot이 정한다
        grabInteractable.trackScale = false;
        // 잡는 순간의 각도에서 이어서 돌린다(끄면 잡자마자 컨트롤러 방향으로 휙 돌아간다)
        grabInteractable.useDynamicAttach = true;
        grabInteractable.matchAttachRotation = true;

#if UNITY_EDITOR
        // "회전이 이상하다" - trackRotation이 켜진 채로는 XRGrabInteractable이 매 프레임 인터랙터
        // 회전값으로 modelRoot.rotation을 절대값 덮어쓰기 하고 있어서, 아래 Update()의 W/S
        // 키보드 회전(Rotate 누적)이 그 다음 프레임에 바로 지워지며 서로 충돌했다(떨리거나
        // 눌러도 거의 안 도는 증상). 에디터(키보드 테스트) 빌드에서만 trackRotation을 꺼서
        // 회전을 키보드가 전적으로 담당하게 한다 - 실기기 빌드는 이 블록 자체가 없어서 실제
        // 컨트롤러를 손으로 돌리는 기존 동작(trackRotation)에는 전혀 영향 없다.
        // Quest Link로 헤드셋을 연결해 Play할 때는 실기기처럼 손목 회전을 쓴다.
        grabInteractable.trackRotation = UnityEngine.XR.XRSettings.isDeviceActive;
#endif

        // 컨트롤러 레이만 쓴다 - 시선(Gaze) 레이까지 넣으면 모델을 쳐다보기만 해도 마커가 찍힌다.
        rayInteractors = System.Array.FindAll(FindObjectsOfType<XRRayInteractor>(), r => !(r is XRGazeInteractor));

        Debug.Log($"[ModelRotateTestPanel][진단] 레이 인터랙터 {rayInteractors.Length}개 찾음, " +
            $"메시 콜라이더 {pointColliders.Count}개 생성");
    }

    // 화면에 보이는 실제 마커 크기 목표(TargetSize의 5%) - modelRoot 로컬(원본) 단위 고정값을
    // 썼더니, 컨트롤러처럼 원본이 작은 모델에서는 확대 배율(S=TargetSize/원본최대치수)이 펌프보다
    // 훨씬 커서 마커가 모델을 거의 뒤덮을 만큼 커져버렸다(실기 확인: "빨간 원이 너무 크게 나와" -
    // 컨트롤러로 모델을 바꾼 뒤에 나타남, AR쪽도 동일하게 고침). modelRoot.localScale로 나눠서
    // 항상 "실제 보이는 크기" 기준으로 계산하면 원본 모델이 뭐든 마커 크기가 일정하게 유지된다.
    const float MarkerWorldRadius = TargetSize * 0.05f;
    // localScale이 아니라 lossyScale(월드 기준 최종 배율)로 나눠야 한다 - modelRoot는 도크(부모)
    // 스케일까지 겹쳐 있어서 localScale만으로는 실제 월드 크기를 못 구한다. 예전엔 NormalizeScale의
    // "이중 보정" 버그 때문에 localScale이 우연히 아주 큰 값이라 이 나눗셈이 그럭저럭 비슷하게
    // 맞아떨어졌는데, 그 버그를 고치고 나니 이 마커만 실제로는 안 보일 만큼 작아졌다(실기 확인:
    // "빨간 포인터가 안 보여").
    float MarkerLocalRadius => MarkerWorldRadius / Mathf.Max(0.0001f, modelRoot.transform.lossyScale.x);

    // 가리킨 지점에 뜨는 빨간 구 마커 - modelRoot의 자식으로 붙여서
    // localPosition을 그대로 InverseTransformPoint 결과로 세팅하면 되고, 모델이 회전/이동해도
    // 같이 따라간다. 콜라이더를 없애야 마커 자신이 다음 포인팅 레이캐스트에 걸리지 않는다.
    GameObject CreatePointMarker()
    {
        var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "MRPointMarker";
        var col = marker.GetComponent<Collider>();
        if (col != null) Destroy(col);
        marker.transform.SetParent(modelRoot.transform, false);
        int layer = LayerMask.NameToLayer(OnTopLayerName);
        if (controlsEmbedParent != null && layer >= 0) marker.layer = layer; // 모델과 같이 도크 위에 그린다
        marker.transform.localScale = Vector3.one * MarkerLocalRadius;
        var rend = marker.GetComponent<Renderer>();
        rend.material = new Material(Shader.Find("Unlit/Color")) { color = MrUiTheme.Danger };
        marker.SetActive(false);
        return marker;
    }

    // 씬에 이미 있는 XR 레이 인터랙터(컨트롤러 UI 클릭용으로 쓰던 것)를 그대로 재사용해서,
    // 그 레이가 지금 모델의 어느 부위(콜라이더=GLB 노드 이름)에 맞고 있는지 확인한다 - 새 입력
    // 바인딩을 따로 만들 필요가 없다. 맞고 있으면 그 부위 이름+로컬좌표를 AR로 스트리밍하고,
    // 확인용으로 MR에도 같은 지점에 마커를 띄운다. 레이가 모델을 벗어나면 pointing=false를
    // 한 번만 보내 AR의 마커도 사라지게시킨다.
    void UpdatePointing()
    {
        if (pointColliders.Count == 0 || rayInteractors == null) return;

        bool pointing = false;
        Vector3 localPoint = Vector3.zero;
        Vector3 localNormal = Vector3.zero;
        string partName = null;
        foreach (var ray in rayInteractors)
        {
            if (ray == null) continue;

            bool hitFound = ray.TryGetCurrent3DRaycastHit(out var hit) && pointColliders.Contains(hit.collider);

            // 2026-08-26: "베어링은 포인터가 간헐적으로만 뜸" - 베어링처럼 작고 얇은 부품(볼/링)은
            // 씬 공용 XRRayInteractor의 얇은 직선 레이로는 살짝만 빗나가도 못 맞춘다. 그 인터랙터
            // 자체의 레이캐스트 설정(다른 잡기/UI 클릭에도 영향을 줌)은 안 건드리고, 이 모델의
            // 콜라이더(pointColliders)만 대상으로 두꺼운 SphereCast를 보조로 한 번 더 쏴서
            // 관용도를 넓힌다 - 원래 레이가 이미 맞혔으면 이 보조 캐스트는 안 돈다(성능 절약).
            if (!hitFound)
            {
                ray.GetLineOriginAndDirection(out var origin, out var direction);
                var hits = Physics.SphereCastAll(origin, PointerToleranceRadius, direction, PointerMaxDistance);
                float closestDist = float.MaxValue;
                foreach (var h in hits)
                {
                    if (!pointColliders.Contains(h.collider)) continue;
                    if (h.distance < closestDist) { closestDist = h.distance; hit = h; hitFound = true; }
                }
            }

            if (hitFound)
            {
                pointing = true;
                localPoint = modelRoot.transform.InverseTransformPoint(hit.point);
                // 위치와 달리 "방향"이라 InverseTransformDirection을 써야 한다(평행이동 영향을
                // 안 받아야 함) - AR쪽 포인터 마커를 표면 바깥으로 띄우는 데 그대로 씀.
                localNormal = modelRoot.transform.InverseTransformDirection(hit.normal).normalized;
                partName = hit.collider.gameObject.name;
                break;
            }
        }

        if (pointMarker == null) pointMarker = CreatePointMarker();
        pointMarker.SetActive(pointing);
        // 마커 중심을 히트 지점에 그대로 두면 부피의 절반이 표면 안쪽에 파묻혀 보인다 -
        // 표면 법선 방향으로 마커 반지름만큼 밀어내서 표면 위에 얹힌 것처럼 보이게 한다.
        if (pointing) pointMarker.transform.localPosition = localPoint + localNormal * MarkerLocalRadius;

        pointSendTimer += Time.deltaTime;
        bool intervalElapsed = pointSendTimer >= PointSendInterval;
        bool stoppedPointing = wasPointing && !pointing;

        if (pointing && intervalElapsed)
        {
            pointSendTimer = 0f;
            VideoCallSignalingMR.Instance?.SendModelPoint(true, partName, localPoint, localNormal);
        }
        else if (stoppedPointing)
        {
            VideoCallSignalingMR.Instance?.SendModelPoint(false, null, Vector3.zero, Vector3.zero);
        }

        wasPointing = pointing;
    }

    void Update()
    {
        // 토글 버튼을 카메라 시야 우측에 항상 붙여둔다(HUD) - WorkGuidePanel.cs와 동일 패턴.
        // Z(거리)/스케일을 MrUiTheme.HudDepth/HudScale로 통일 - 나머지는 X/Y만 다르게 해서 서로
        // 다른 "칸"에 떠 있는 것처럼 보이게 한다.
        // 2026-08-24: MrCallDockPanel "3D모델" 탭에 임베드됐으면(SetControlsEmbedParent 호출됨)
        // 이 버튼은 이미 그 탭의 자식으로 옮겨져 있으므로 카메라 추적을 안 한다 - 도크 자신이
        // 위치를 관리함(모델 본체는 임베드 대상이 아니라서 이 조건과 무관하게 계속 카메라 앞에 뜸).
        var cam = Camera.main;
        if (!controlsEmbedded && cam != null)
        {
            if (toggleCanvasGo.transform.parent != cam.transform)
                toggleCanvasGo.transform.SetParent(cam.transform, false);
            toggleCanvasGo.transform.localPosition = new Vector3(0.45f, 0.02f, MrUiTheme.HudDepth);
            toggleCanvasGo.transform.localRotation = Quaternion.identity;
            toggleCanvasGo.transform.localScale = Vector3.one * MrUiTheme.HudScale;
        }

        // "MR이 3D모델 탭을 벗어나면 AR에서도 없어져야 한다" - 3D모델 탭이 안 보이는 동안엔(다른
        // 탭 선택 등) modelContent가 SetActive(false)돼서 modelRoot도 같이 안 보이게 되는데, 그
        // 시점을 감지해서 AR에도 닫힘/다시 열림을 알려준다. MR 쪽 modelActive 자체(닫기 버튼)는
        // 안 건드리고, 화면에 보이는지 여부만 AR로 중계한다.
        if (modelActive && controlsEmbedParent != null)
        {
            bool nowVisible = controlsEmbedParent.gameObject.activeInHierarchy;
            if (nowVisible != lastEmbedVisible)
            {
                lastEmbedVisible = nowVisible;
                VideoCallSignalingMR.Instance?.SendModelView(nowVisible, nowVisible ? currentModelUrl : null);
            }
        }

        // 작업 가이드 단계가 바뀌면 설비 ↔ 부품 모델을 자동으로 바꾼다. 모델이 이미 열려 있을 때만.
        if (modelActive && !loadInFlight)
        {
            string desiredUrl = DesiredModelUrl();
            if (desiredUrl != null && currentModelUrl != desiredUrl) OpenModel(desiredUrl);
        }

        if (!modelActive || modelRoot == null || grabInteractable == null) return;

        UpdatePointing();

        if (!grabInteractable.isSelected) return;

#if UNITY_EDITOR
        // 에디터 시험용: XR Device Simulator로는 손목을 돌릴 수 없어서, 모델을 잡은 채 W/S로 위아래, A/D로 좌우로 돌린다.
        // 축은 도크 기준이라 도크가 어느 쪽을 보고 있어도 화면에서 같은 방향으로 돈다. 실기기 빌드에는 들어가지 않는다.
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            float pitch = 0f, yaw = 0f;
            if (keyboard.wKey.isPressed) pitch += 1f;
            if (keyboard.sKey.isPressed) pitch -= 1f;
            if (keyboard.aKey.isPressed) yaw += 1f;
            if (keyboard.dKey.isPressed) yaw -= 1f;
            float step = KeyboardRotateSpeed * Time.deltaTime;
            Vector3 right = controlsEmbedParent != null ? controlsEmbedParent.right : Vector3.right;
            Vector3 up = controlsEmbedParent != null ? controlsEmbedParent.up : Vector3.up;
            modelRoot.transform.Rotate(right, pitch * step, Space.World);
            modelRoot.transform.Rotate(up, yaw * step, Space.World);
        }
#endif

        sendTimer += Time.deltaTime;
        if (sendTimer < SendInterval) return;
        sendTimer = 0f;

        var rot = modelRoot.transform.rotation;
        if (Quaternion.Angle(rot, lastSentRotation) > 0.1f)
        {
            VideoCallSignalingMR.Instance?.SendModelRotation(rot);
            lastSentRotation = rot;
        }
    }

    // 모델 지오메트리/상호작용 상태만 정리한다(modelActive나 버튼 라벨은 안 건드림) - 단계가
    // 바뀌어 설비↔부품으로 다시 불러올 때(OpenModel)도 재사용하기 위해 CloseModel에서 분리했다.
    void DestroyCurrentModel()
    {
        currentGltf?.Dispose();
        currentGltf = null;
        currentModelUrl = null;
        if (modelRoot != null) Destroy(modelRoot);
        modelRoot = null;
        grabInteractable = null;
        pointColliders.Clear(); // modelRoot의 자식이라 이미 같이 파괴됨 - 참조만 정리
        pointMarker = null; // modelRoot의 자식이라 이미 같이 파괴됨 - 참조만 정리
        wasPointing = false;
    }

    // 모델이 닫혀 있을 때의 버튼. 모델 파일이 없는 설비면 누를 수 없게 하고 없다고 알려준다.
    void ShowClosedState()
    {
        bool hasModel = DesiredModelUrl() != null;
        toggleLabel.text = hasModel ? "3D 모델 열기" : "3D 모델 없음";
        toggleBg.color = MrUiTheme.AccentSoft;
        toggleLabel.color = MrUiTheme.Ink;
        toggleButton.interactable = hasModel;
    }

    void CloseModel()
    {
        modelActive = false;
        loadToken++; // 받는 중에 닫으면 그 모델은 뜨지 않게 버린다
        loadInFlight = false;
        ShowClosedState();
        DestroyCurrentModel();
        VideoCallSignalingMR.Instance?.SendModelView(false);
    }

    void OnDestroy()
    {
        currentGltf?.Dispose();
    }

    void BuildToggleUI()
    {
        var font = MrUiTheme.CreateFont();

        toggleCanvasGo = new GameObject("ModelRotateTestToggleCanvas");
        var canvas = toggleCanvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var canvasRect = toggleCanvasGo.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(260, 80);
        toggleCanvasGo.AddComponent<GraphicRaycaster>();
        toggleCanvasGo.AddComponent<TrackedDeviceGraphicRaycaster>();

        var btnGo = new GameObject("ToggleButton");
        btnGo.transform.SetParent(toggleCanvasGo.transform, false);
        toggleBg = btnGo.AddComponent<Image>();
        toggleBg.color = MrUiTheme.AccentSoft;
        MrUiTheme.Round(toggleBg, 16);
        var btnRect = btnGo.GetComponent<RectTransform>();
        btnRect.anchorMin = Vector2.zero; btnRect.anchorMax = Vector2.one; btnRect.offsetMin = Vector2.zero; btnRect.offsetMax = Vector2.zero;
        toggleButton = btnGo.AddComponent<Button>();
        toggleButton.targetGraphic = toggleBg;
        toggleButton.onClick.AddListener(OnToggleClicked);

        var labelGo = new GameObject("Label");
        labelGo.transform.SetParent(btnGo.transform, false);
        toggleLabel = labelGo.AddComponent<Text>();
        toggleLabel.font = font;
        toggleLabel.text = "3D 모델 열기";
        toggleLabel.fontSize = 22;
        toggleLabel.alignment = TextAnchor.MiddleCenter;
        toggleLabel.color = MrUiTheme.Ink;
        toggleLabel.raycastTarget = false;
        var labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one; labelRect.offsetMin = Vector2.zero; labelRect.offsetMax = Vector2.zero;
    }
}
