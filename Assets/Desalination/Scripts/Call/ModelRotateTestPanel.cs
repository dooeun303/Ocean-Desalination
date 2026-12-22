using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using GLTFast;

// 원격지원 도크 '3D모델' 탭 (기능 정의서 MTR_05·MTR_07, MR 인터랙션 기능목록 #6·#7).
// - 지원 중인 설비(EquipmentMarker.Current)의 '원격지원 3D 모델'(서버 uploads의 glb)을 도크 앞에 띄운다.
//   모델이 지정되지 않은 설비면 버튼에 '3D 모델 없음'이 나오고 눌리지 않는다.
// - 컨트롤러로 잡으면 제자리에서 회전만 한다(위치는 고정). 에디터에서는 W/S(위아래)·A/D(좌우)로 돌린다.
// - 회전은 model_rotate, 레이로 가리킨 지점은 model_point로 AR에 보낸다. 가리킨 곳에는 빨간 마커 하나만 뜬다.
// 2026-12-23: 분해도 보기·포인터 표시 전환(하이라이트)·작업가이드 단계별 베어링 모델 전환을 뺐다.
// [RuntimeInitializeOnLoadMethod]로 씬 수정 없이 자동 부팅한다(WorkGuidePanel과 같은 방식).
public class ModelRotateTestPanel : MonoBehaviour
{
    public static ModelRotateTestPanel Instance;

    // 도크(MrCallDockPanel) '3D모델' 탭 자리. 버튼은 이 안 오른쪽에, 모델은 이 자리의 앞(사용자 쪽)에 뜬다.
    RectTransform controlsEmbedParent;
    bool controlsEmbedded;

    const float TargetSize = 0.5f;
    const float FrontOffset = 0.12f;    // 도크 판에서 사용자 쪽으로 띄우는 거리(m)
    const float SendInterval = 1f / 15f; // 15Hz로 스트리밍 - 너무 자주 보내면 서버/소켓에 부담
    const float PointSendInterval = 1f / 15f;
    const float KeyboardRotateSpeed = 90f; // 에디터 테스트용 W/S/A/D 회전 속도(도/초)
    const float PointerToleranceRadius = 0.02f; // 작은 부품 포인팅 보조 SphereCast 반지름
    const float PointerMaxDistance = 10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        Create();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void Create()
    {
        var go = new GameObject("ModelRotateTestPanel");
        go.AddComponent<ModelRotateTestPanel>();
        DontDestroyOnLoad(go);
    }

    // 버튼·모델은 MR 씬의 도크 안에 들어가 있어서 씬이 바뀌면(로그아웃 → 로그인 → MR) 같이 지워진다.
    // 그때는 패널을 새로 만든다 - sceneLoaded는 도크의 Start(끼워 넣기)보다 먼저 온다.
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Instance == null || Instance.toggleCanvasGo != null) return;
        Instance.gameObject.SetActive(false); // 이번 프레임 Update·이벤트부터 멈춤
        Destroy(Instance.gameObject);
        Create();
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
    string currentModelUrl;
    int loadToken; // Load 도중 또 Load가 불리면 먼저 것이 나중에 끝나며 modelRoot를 덮어쓰는 것을 막는 순번표
    bool lastEmbedVisible = true; // 3D모델 탭이 지금 보이는지 - 바뀔 때만 AR에 model_view를 보내기 위한 비교용
    EquipmentMarker shownFor;     // 버튼 글자를 마지막으로 맞춘 설비

    readonly List<Collider> pointColliders = new List<Collider>();
    float pointSendTimer;
    bool wasPointing;
    XRRayInteractor[] rayInteractors;

    string channelName;

    void Awake()
    {
        Instance = this;
        BuildToggleUI();
        toggleCanvasGo.SetActive(false); // 통화가 연결됐을 때만 보인다
    }

    // 버튼을 parent 안 오른쪽에 둔다(왼쪽은 모델 자리).
    public void SetControlsEmbedParent(RectTransform parent)
    {
        if (parent == null) return;
        controlsEmbedParent = parent;
        controlsEmbedded = true;

        var rt = (RectTransform)toggleCanvasGo.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.86f, 0.5f);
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
        toggleCanvasGo.SetActive(true);
        RefreshToggle(true);
    }

    void HandleCallEnded(string channel)
    {
        if (channel != channelName) return;
        toggleCanvasGo.SetActive(false);
        if (modelActive) CloseModel();
    }

    void HandleCallRejected(string channel) => toggleCanvasGo.SetActive(false);

    void OnToggleClicked()
    {
        if (modelActive) { CloseModel(); return; }
        string url = EquipmentMarker.Current?.ModelUrl;
        if (url != null) OpenModel(url);
    }

    // 버튼 글자: 모델이 열려 있으면 '3D 모델 닫기', 아니면 지원 중인 설비에 모델이 있는지에 따라.
    void RefreshToggle(bool force = false)
    {
        var marker = EquipmentMarker.Current;
        if (!force && marker == shownFor) return;
        shownFor = marker;
        bool hasModel = marker != null && marker.ModelUrl != null;
        if (modelActive)
        {
            toggleLabel.text = "3D 모델 닫기";
            toggleBg.color = MrUiTheme.Danger;
            toggleButton.interactable = true;
        }
        else
        {
            toggleLabel.text = hasModel ? "3D 모델 보기" : "3D 모델 없음";
            toggleBg.color = hasModel ? MrUiTheme.AccentSoft : MrUiTheme.InkDim;
            toggleButton.interactable = hasModel;
        }
    }

    async void OpenModel(string url)
    {
        if (loadInFlight) return;
        int myToken = ++loadToken;
        loadInFlight = true;
        modelActive = true;
        RefreshToggle(true);

        var gltf = new GltfImport();
        bool loaded = await gltf.Load(url);
        if (myToken != loadToken) { gltf.Dispose(); return; } // 그 사이 더 최신 호출이 시작됨
        if (!loaded)
        {
            Debug.LogWarning("[ModelRotateTestPanel] 모델 로드 실패: " + url);
            gltf.Dispose();
            loadInFlight = false;
            CloseModel();
            return;
        }

        DestroyCurrentModel();
        modelRoot = new GameObject("MRSupportModel");
        PlaceModelRoot();

        bool instantiated = await gltf.InstantiateMainSceneAsync(modelRoot.transform);
        if (myToken != loadToken) { gltf.Dispose(); Destroy(modelRoot); modelRoot = null; return; }
        if (!instantiated)
        {
            Debug.LogWarning("[ModelRotateTestPanel] 모델 인스턴스화 실패: " + url);
            gltf.Dispose();
            Destroy(modelRoot);
            modelRoot = null;
            loadInFlight = false;
            CloseModel();
            return;
        }

        currentGltf = gltf;
        currentModelUrl = url;
        // AR쪽 ModelRotateTestDemo.NormalizeAndCenter와 같아야 model_point 좌표가 양쪽에서 같은 곳을 가리킨다.
        NormalizeScale(modelRoot);
        SetupGrabInteraction(modelRoot);
        loadInFlight = false;

        // MR에서 3D 모델을 열면 AR에도 같은 모델이 뜬다 - 3D모델 탭이 지금 보일 때만 보낸다.
        lastEmbedVisible = controlsEmbedParent == null || controlsEmbedParent.gameObject.activeInHierarchy;
        if (lastEmbedVisible)
            VideoCallSignalingMR.Instance?.SendModelView(true, currentModelUrl);
    }

    // 도크 '3D모델' 탭 왼쪽(버튼 칸을 피한 자리)에서 사용자 쪽으로 FrontOffset만큼 앞. 도크가 움직이면 같이 따라간다.
    // 도크에 안 붙어 있으면(다른 씬) 카메라 앞 1m.
    void PlaceModelRoot()
    {
        if (controlsEmbedParent != null)
        {
            modelRoot.transform.SetParent(controlsEmbedParent, false);
            float z = FrontOffset / Mathf.Max(0.0001f, controlsEmbedParent.lossyScale.z);
            modelRoot.transform.localPosition = new Vector3(-150f, 0f, -z); // 월드 캔버스는 -Z 쪽이 사용자
            modelRoot.transform.localRotation = Quaternion.identity;
            return;
        }
        var cam = Camera.main;
        if (cam != null)
            modelRoot.transform.SetPositionAndRotation(cam.transform.position + cam.transform.forward * 1.0f, Quaternion.identity);
    }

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
            root.transform.localScale = Vector3.one * (TargetSize / maxDim);
    }

    // 컨트롤러로 잡을 수 있게 한다. 위치는 따라가지 않고(trackPosition=false) 회전만 - 제자리 회전.
    // 콜라이더는 그랩/포인팅 공용으로 각 메시 그대로의 MeshCollider만 쓴다(감싸는 구 콜라이더를 두면
    // 레이가 그 표면에 먼저 맞아 실제 부위를 못 가리켰다).
    void SetupGrabInteraction(GameObject root)
    {
        var rb = root.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = true;

        pointColliders.Clear();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            // 콜라이더는 같은 이름의 자식에 원래 레이어로 둔다 - 메시는 아래 DrawOverDock에서 ControllerOnTop으로
            // 옮기는데, 그 레이어는 컨트롤러 레이의 raycastMask에 없어서 콜라이더까지 옮기면 잡을 수 없다.
            // 이름이 같아야 AR에 보내는 부위 이름(hit.collider.gameObject.name)이 그대로다.
            var colGo = new GameObject(mf.gameObject.name);
            colGo.layer = mf.gameObject.layer;
            colGo.transform.SetParent(mf.transform, false);
            var mc = colGo.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false;
            pointColliders.Add(mc);
        }
        DrawOverDock(root);

        grabInteractable = root.AddComponent<XRGrabInteractable>();
        grabInteractable.movementType = XRBaseInteractable.MovementType.Kinematic;
        grabInteractable.throwOnDetach = false;
        grabInteractable.trackPosition = false; // MTR_07: 이동 없이 회전만
#if UNITY_EDITOR
        // 에디터에서는 W/S/A/D가 회전을 맡는다 - trackRotation이 켜져 있으면 매 프레임 컨트롤러 회전으로 덮어써 충돌한다.
        grabInteractable.trackRotation = false;
#endif

        rayInteractors = FindObjectsOfType<XRRayInteractor>();
        Debug.Log($"[ModelRotateTestPanel] 레이 인터랙터 {rayInteractors.Length}개, 메시 콜라이더 {pointColliders.Count}개");
    }

    // 화면에 보이는 마커 크기를 모델 크기와 무관하게 일정하게(TargetSize의 5%) - lossyScale로 나눈다.
    const float MarkerWorldRadius = TargetSize * 0.05f;
    float MarkerLocalRadius => MarkerWorldRadius / Mathf.Max(0.0001f, modelRoot.transform.lossyScale.x);

    // 도크는 UIOnTop 레이어라 깊이 비교 없이 맨 마지막에 그려져서, 앞에 있는 모델까지 흰 배경으로 덮어
    // 흐릿하게만 보였다. 모델의 메시를 ControllerOnTop(도크 다음에 보통 깊이 비교로 다시 그리는 레이어,
    // MrRenderSetup.SetupControllerOnTop)으로 옮겨 도크 위에 보이게 한다. 레이어가 없으면 그대로 둔다.
    static void DrawOverDock(GameObject root)
    {
        int layer = LayerMask.NameToLayer("ControllerOnTop");
        if (layer < 0) return;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = layer;
    }

    // 가리킨 지점의 빨간 구 - modelRoot 자식이라 모델과 같이 돈다. 콜라이더를 없애 레이에 걸리지 않게 한다.
    GameObject CreatePointMarker()
    {
        var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "MRPointMarker";
        var col = marker.GetComponent<Collider>();
        if (col != null) Destroy(col);
        marker.transform.SetParent(modelRoot.transform, false);
        marker.transform.localScale = Vector3.one * MarkerLocalRadius;
        marker.GetComponent<Renderer>().material = new Material(Shader.Find("Unlit/Color")) { color = MrUiTheme.Danger };
        DrawOverDock(marker);
        marker.SetActive(false);
        return marker;
    }

    // 씬의 XR 레이 인터랙터가 모델의 어느 지점을 가리키는지 보고 빨간 마커를 띄우고 AR로 보낸다.
    // 레이가 모델을 벗어나면 pointing=false를 한 번만 보내 AR 마커도 지운다.
    void UpdatePointing()
    {
        if (pointColliders.Count == 0 || rayInteractors == null) return;

        bool pointing = false;
        Vector3 localPoint = Vector3.zero, localNormal = Vector3.zero;
        string partName = null;
        foreach (var ray in rayInteractors)
        {
            if (ray == null) continue;
            bool hitFound = ray.TryGetCurrent3DRaycastHit(out var hit) && pointColliders.Contains(hit.collider);

            // 작은 부품은 얇은 레이로 맞추기 어려워 이 모델 콜라이더만 대상으로 두꺼운 SphereCast를 한 번 더.
            if (!hitFound)
            {
                ray.GetLineOriginAndDirection(out var origin, out var direction);
                float closest = float.MaxValue;
                foreach (var h in Physics.SphereCastAll(origin, PointerToleranceRadius, direction, PointerMaxDistance))
                {
                    if (!pointColliders.Contains(h.collider)) continue;
                    if (h.distance < closest) { closest = h.distance; hit = h; hitFound = true; }
                }
            }

            if (hitFound)
            {
                pointing = true;
                localPoint = modelRoot.transform.InverseTransformPoint(hit.point);
                localNormal = modelRoot.transform.InverseTransformDirection(hit.normal).normalized;
                partName = hit.collider.gameObject.name;
                break;
            }
        }

        if (pointMarker == null) pointMarker = CreatePointMarker();
        pointMarker.SetActive(pointing);
        // 표면 법선 방향으로 반지름만큼 띄워 표면 위에 얹힌 것처럼 보이게
        if (pointing) pointMarker.transform.localPosition = localPoint + localNormal * MarkerLocalRadius;

        pointSendTimer += Time.deltaTime;
        if (pointing && pointSendTimer >= PointSendInterval)
        {
            pointSendTimer = 0f;
            VideoCallSignalingMR.Instance?.SendModelPoint(true, partName, localPoint, localNormal);
        }
        else if (wasPointing && !pointing)
        {
            VideoCallSignalingMR.Instance?.SendModelPoint(false, null, Vector3.zero, Vector3.zero);
        }
        wasPointing = pointing;
    }

    void Update()
    {
        // 도크에 안 붙어 있으면(다른 씬) 버튼을 카메라 오른쪽에 HUD로 붙여 둔다.
        var cam = Camera.main;
        if (!controlsEmbedded && cam != null)
        {
            if (toggleCanvasGo.transform.parent != cam.transform)
                toggleCanvasGo.transform.SetParent(cam.transform, false);
            toggleCanvasGo.transform.localPosition = new Vector3(0.45f, 0.02f, MrUiTheme.HudDepth);
            toggleCanvasGo.transform.localRotation = Quaternion.identity;
            toggleCanvasGo.transform.localScale = Vector3.one * MrUiTheme.HudScale;
        }

        if (toggleCanvasGo.activeInHierarchy) RefreshToggle();

        // MR이 3D모델 탭을 벗어나면(다른 탭) AR에서도 모델을 닫고, 돌아오면 다시 연다.
        if (modelActive && controlsEmbedParent != null)
        {
            bool nowVisible = controlsEmbedParent.gameObject.activeInHierarchy;
            if (nowVisible != lastEmbedVisible)
            {
                lastEmbedVisible = nowVisible;
                VideoCallSignalingMR.Instance?.SendModelView(nowVisible, nowVisible ? currentModelUrl : null);
            }
        }

        if (!modelActive || modelRoot == null || grabInteractable == null) return;

        UpdatePointing();

#if UNITY_EDITOR
        // 에디터 테스트: W/S = 위아래로 기울이기(X축), A/D = 좌우로 돌리기(Y축). 잡지 않아도 돈다.
        var keyboard = Keyboard.current; // 프로젝트가 Input System 전용이라 레거시 Input은 예외를 던진다
        if (keyboard != null)
        {
            float pitch = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            float yaw = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            float step = KeyboardRotateSpeed * Time.deltaTime;
            if (pitch != 0f) modelRoot.transform.Rotate(Vector3.right, pitch * step, Space.World);
            if (yaw != 0f) modelRoot.transform.Rotate(Vector3.up, -yaw * step, Space.World);
        }
#else
        if (!grabInteractable.isSelected) return;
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

    // 모델 지오메트리/상호작용 상태만 정리한다(modelActive·버튼 글자는 CloseModel이).
    void DestroyCurrentModel()
    {
        currentGltf?.Dispose();
        currentGltf = null;
        currentModelUrl = null;
        if (modelRoot != null) Destroy(modelRoot);
        modelRoot = null;
        grabInteractable = null;
        pointColliders.Clear();
        pointMarker = null; // modelRoot의 자식이라 이미 같이 파괴됨
        wasPointing = false;
    }

    void CloseModel()
    {
        modelActive = false;
        DestroyCurrentModel();
        RefreshToggle(true);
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
        toggleCanvasGo.GetComponent<RectTransform>().sizeDelta = new Vector2(260, 80);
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
        toggleLabel.text = "3D 모델 보기";
        toggleLabel.fontSize = 22;
        toggleLabel.alignment = TextAnchor.MiddleCenter;
        toggleLabel.color = MrUiTheme.Ink;
        toggleLabel.raycastTarget = false;
        var labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one; labelRect.offsetMin = Vector2.zero; labelRect.offsetMax = Vector2.zero;
    }
}
