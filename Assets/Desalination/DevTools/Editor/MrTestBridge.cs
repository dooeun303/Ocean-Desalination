using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

// 실기기 테스트 보조 (에디터 전용 - 빌드에 안 들어감).
// MR을 에디터 Play로 돌리면서 VR 패널을 손으로 누르지 않고도, 바깥(스크립트/Claude)에서 같은 버튼 동작을
// 실행하게 해준다. Play 중에 프로젝트의 Temp/mr_test_cmd.txt 에 명령 한 줄을 쓰면 0.5초 안에 읽어서 실행하고
// 파일을 지운다. 결과는 Console([MrTestBridge])과 Temp/mr_test_result.txt 에 남는다.
//
// 명령:
//   accept_latest      - 가장 최근 대기(ringing) 지원요청을 수락 (원격지원 목록의 "수락" 버튼과 같은 경로)
//   accept <id>        - 지정한 지원요청 수락
//   reject_latest      - 가장 최근 대기 지원요청 거절
//   close              - 화상통화 도크의 닫기(✕) 버튼 (MR이 통화 종료)
//   status             - 통화 중 여부/현재 통화 id
//   login [user_id]    - 로그인 씬에서 QR 로그인 (카메라 없이, 기본 tech01)
//   logout             - 로그아웃 (메뉴 버튼과 같은 경로)
//   scene              - 지금 씬 이름
//   buttons [글자]     - 켜진 버튼 경로 목록 ([n]은 씬에 연결된 onClick 개수)
//   click <경로 끝>    - 켜진 버튼 누르기
//   texts [경로 일부]  - 켜진 글자 내용
//
// 실제 버튼과 같은 private 메서드(SupportCallList.OnAcceptClicked 등)를 리플렉션으로 부른다 - 그래서 버튼을
// 눌렀을 때와 같은 코드 경로를 탄다(통화 중 수락 차단, 텔레포트, 도크 표시 등 포함).
[InitializeOnLoad]
public static class MrTestBridge
{
    // 커맨드라인에서 에디터를 열자마자 MR 씬으로 Play에 들어간다 - 사람이 Play를 누르지 않아도 브리지 명령을 쓸 수 있게.
    //   Unity.exe -projectPath "<MR 프로젝트>" -executeMethod MrTestBridge.PlayMr2
    public static void PlayMr2()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Desalination/Scenes/MR.unity");
        EditorApplication.isPlaying = true;
    }

    // 로그인 씬부터 Play - 실제 앱과 같은 순서(로그인 → MR)로 확인할 때.
    //   Unity.exe -projectPath "<MR 프로젝트>" -executeMethod MrTestBridge.PlayLogin
    public static void PlayLogin()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Desalination/Scenes/LoginScene.unity");
        EditorApplication.isPlaying = true;
    }

    static readonly string CmdPath = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "mr_test_cmd.txt");
    static readonly string ResultPath = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "mr_test_result.txt");
    static double _nextPoll;

    static MrTestBridge()
    {
        EditorApplication.update += Poll;
    }

    static void Poll()
    {
        if (!Application.isPlaying || EditorApplication.timeSinceStartup < _nextPoll) return;
        _nextPoll = EditorApplication.timeSinceStartup + 0.5;
        if (!File.Exists(CmdPath)) return;

        string cmd;
        try { cmd = File.ReadAllText(CmdPath).Trim(); File.Delete(CmdPath); }
        catch (IOException) { return; } // 쓰는 중 - 다음 폴링에

        try { Report(cmd, Run(cmd)); }
        catch (Exception e) { Report(cmd, "실패: " + e.Message); Debug.LogException(e); }
    }

    static string Run(string cmd)
    {
        var parts = cmd.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
        string verb = parts.Length > 0 ? parts[0] : "";
        string arg = parts.Length > 1 ? parts[1].Trim() : null;

        switch (verb)
        {
            case "accept_latest": return InvokeOnList("OnAcceptClicked", FindRinging(null));
            case "accept": return InvokeOnList("OnAcceptClicked", FindRinging(arg));
            case "reject_latest": return InvokeOnList("OnRejectClicked", FindRinging(null));
            case "close":
            {
                var dock = UnityEngine.Object.FindFirstObjectByType<MrCallDockPanel>(FindObjectsInactive.Include);
                if (dock == null) return "MrCallDockPanel 없음";
                Call(dock, "OnCloseClicked");
                return "도크 닫기 실행";
            }
            case "alarm": // 고장예지 데모 알람(AlarmUI.TriggerDemoAlarm - 씬 버튼과 같은 경로)
            {
                var ui = UnityEngine.Object.FindFirstObjectByType<AlarmUI>(FindObjectsInactive.Include);
                if (ui == null) return "AlarmUI 없음";
                ui.TriggerDemoAlarm();
                return "데모 알람 실행";
            }
            case "alert_primary": // 공용 알림의 오른쪽 버튼(예: 설비로 이동)
            case "alert_close":
            {
                var alert = SupportCallRequestAlert.Instance;
                if (alert == null) return "SupportCallRequestAlert 없음";
                Call(alert, verb == "alert_primary" ? "OnPrimaryClicked" : "CloseSticky");
                return verb + " 실행";
            }
            case "markers": // 씬의 설비 마커 목록(이름 · equipmentId · 텔레포트 포인트)
            {
                var ms = UnityEngine.Object.FindObjectsByType<EquipmentMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                return string.Join(" || ", ms.Select(m => $"{m.name} id={m.equipmentId} tp={(m.teleportPoint != null ? m.teleportPoint.position.ToString("F2") : "없음")}"));
            }
            case "arrive": // 원격지원 수락과 같은 도착 경로(텔레포트+정보 패널+도크 배치)를 설비 id로 실행. 통화 채널은 가짜
            {
                var list = UnityEngine.Object.FindFirstObjectByType<SupportCallList>(FindObjectsInactive.Include);
                if (list == null) return "SupportCallList 없음";
                if (!list.gameObject.activeInHierarchy)
                    for (var t = list.transform; t != null; t = t.parent) t.gameObject.SetActive(true);
                var data = new SupportCallData { equipment_id = arg, channel_name = "arrival_test", equipment_name = arg };
                var m = typeof(SupportCallList).GetMethod("TeleportThenShowDock", BindingFlags.Instance | BindingFlags.NonPublic);
                list.StartCoroutine((System.Collections.IEnumerator)m.Invoke(list, new object[] { data }));
                return "도착 실행: " + arg;
            }
            case "select": // 설비를 컨트롤러로 처음 선택했을 때와 같은 이벤트(First Select Entered) 실행 - 인자: 마커 이름
            {
                var marker = UnityEngine.Object.FindObjectsByType<EquipmentMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(m => m.name == arg);
                var it = marker != null ? marker.GetComponent<UnityEngine.XR.Interaction.Toolkit.XRSimpleInteractable>() : null;
                if (it == null) return "선택 가능한 설비 아님: " + arg;
                it.firstSelectEntered.Invoke(new UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs());
                return "선택 이벤트 실행: " + arg;
            }
            case "dock": // 도크 버튼 누르기 - 인자: file_share | instruction | tab:Guide|Share|Model|Draw
            {
                var dock = UnityEngine.Object.FindFirstObjectByType<MrCallDockPanel>(FindObjectsInactive.Include);
                if (dock == null) return "MrCallDockPanel 없음";
                if (arg == "file_share") { Call(dock, "OnOpenFileShareClicked"); return "파일공유 열기"; }
                if (arg == "instruction") { Call(dock, "OnOpenInstructionDrawingClicked"); return "지시하기 열기"; }
                if (arg != null && arg.StartsWith("tab:"))
                {
                    var view = (MrCallDockView)typeof(MrCallDockPanel).GetField("view", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dock);
                    view.SelectTab((MrCallDockView.Tab)Enum.Parse(typeof(MrCallDockView.Tab), arg.Substring(4)));
                    return "탭: " + arg.Substring(4);
                }
                return "알 수 없는 dock 인자: " + arg;
            }
            case "result_close": // 통화 종료 때 뜨는 "원격지원 결과" 패널 닫기
            {
                var panel = UnityEngine.Object.FindFirstObjectByType<RemoteSupportResultPanel>(FindObjectsInactive.Include);
                if (panel == null) return "RemoteSupportResultPanel 없음";
                panel.OnClose();
                return "결과 패널 닫기";
            }
            case "shot": // Game 뷰 스크린샷 → Temp/mr_shot.png
                ScreenCapture.CaptureScreenshot(Path.Combine(Directory.GetCurrentDirectory(), "Temp", "mr_shot.png"));
                return "스크린샷 저장 요청";
            case "login": // 로그인 씬의 QR 로그인을 카메라 없이 실행 (QR에 찍힌 값을 그대로 보낸 것과 같은 경로) - 인자: user_id
            {
                var gate = UnityEngine.Object.FindFirstObjectByType<QrLoginGate>();
                if (gate == null) return "QrLoginGate 없음 (로그인 씬이 아님)";
                Call(gate, "TryLogin", arg ?? "tech01");
                return "QR 로그인 요청: " + (arg ?? "tech01");
            }
            case "logout": // 메뉴의 로그아웃 버튼과 같은 경로
            {
                var lo = UnityEngine.Object.FindFirstObjectByType<MrLogout>(FindObjectsInactive.Include);
                if (lo == null) return "MrLogout 없음";
                lo.Logout();
                return "로그아웃 실행";
            }
            case "scene":
                return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            case "buttons": // 지금 화면에 켜져 있는 버튼 목록 (인자가 있으면 이름/경로에 그 글자가 들어간 것만)
            {
                var bs = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
                    .Where(b => b.isActiveAndEnabled && (arg == null || PathOf(b.transform).Contains(arg)))
                    .Select(b => $"{PathOf(b.transform)} [{b.onClick.GetPersistentEventCount()}]{(b.interactable ? "" : " (비활성)")}");
                return string.Join(" || ", bs);
            }
            case "click": // 켜져 있는 버튼을 경로 끝부분(또는 이름)으로 찾아 누름 - 버튼 클릭과 같은 onClick 실행
            {
                // 같은 이름이 여러 개면 끝에 #번호(화면 위→아래 순서, 0부터)를 붙인다. 예: click 알람한개(Clone)#0
                string key = arg ?? "\u0000";
                int pick = -1, hash = key.LastIndexOf('#');
                if (hash > 0 && int.TryParse(key.Substring(hash + 1), out pick)) key = key.Substring(0, hash);
                var b = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
                    .Where(x => x.isActiveAndEnabled && PathOf(x.transform).EndsWith(key))
                    .OrderByDescending(x => x.transform.position.y).ToList();
                if (b.Count == 0) return "켜진 버튼 없음: " + arg;
                if (pick < 0 && b.Count > 1) return "여러 개(#번호 필요): " + b.Count + "개";
                var target = b[Mathf.Clamp(pick < 0 ? 0 : pick, 0, b.Count - 1)];
                target.onClick.Invoke();
                return "클릭: " + PathOf(target.transform);
            }
            case "texts": // 켜져 있는 글자(TMP/Text) 중 인자 경로 아래 것들
            {
                var ts = UnityEngine.Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)
                    .Where(t => t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text) && (arg == null || PathOf(t.transform).Contains(arg)))
                    .Select(t => t.text.Replace("\n", " / "));
                return string.Join(" | ", ts);
            }
            case "model": // 도크 3D 모델(MRSupportModel)의 위치·크기·재질 - 화면에 안 보일 때 원인 찾기용
            {
                var m = GameObject.Find("MRSupportModel");
                if (m == null) return "MRSupportModel 없음";
                var cam = Camera.main;
                var rs = m.GetComponentsInChildren<Renderer>();
                var b = rs.Length > 0 ? rs[0].bounds : new Bounds(m.transform.position, Vector3.zero);
                foreach (var r in rs) b.Encapsulate(r.bounds);
                string mats = string.Join(", ", rs.SelectMany(r => r.sharedMaterials).Where(x => x != null).Take(4)
                    .Select(x => $"{x.shader.name} color={(x.HasProperty("_BaseColor") ? x.GetColor("_BaseColor") : x.HasProperty("_Color") ? x.color : Color.clear)} queue={x.renderQueue}"));
                return $"parent={(m.transform.parent != null ? m.transform.parent.name : "-")} 카메라거리={(cam != null ? Vector3.Distance(cam.transform.position, b.center) : -1):F2}m " +
                       $"크기={b.size} 렌더러={rs.Length} 켜짐={m.activeInHierarchy} layer={LayerMask.LayerToName(m.layer)} 재질: {mats}";
            }
            case "rotate": // 도크 3D 모델 돌리기 - 인자: up|down|left|right [도, 기본 45]. 에디터 W/S/A/D와 같은 축·방향
            {
                var m = GameObject.Find("MRSupportModel");
                if (m == null) return "MRSupportModel 없음";
                var rp = (arg ?? "").Split(' ');
                float deg = rp.Length > 1 && float.TryParse(rp[1], out var d) ? d : 45f;
                switch (rp[0])
                {
                    case "up": m.transform.Rotate(Vector3.right, deg, Space.World); break;     // W
                    case "down": m.transform.Rotate(Vector3.right, -deg, Space.World); break;  // S
                    case "right": m.transform.Rotate(Vector3.up, -deg, Space.World); break;    // D
                    case "left": m.transform.Rotate(Vector3.up, deg, Space.World); break;      // A
                    default: return "인자: up|down|left|right [도]";
                }
                return "MR 모델 회전 → " + m.transform.rotation.eulerAngles;
            }
            case "status":
                return $"IsInCall={MrCallDockPanel.IsInCall} CurrentSupportCallId={VideoCallSignalingMR.CurrentSupportCallId ?? "-"}";
            default:
                return "알 수 없는 명령";
        }
    }

    // 서버에서 대기(ringing) 요청을 조회해 최신 것(또는 id 일치) 하나를 고른다.
    static SupportCallData FindRinging(string id)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        string json = http.GetStringAsync(ServerConfig.BaseUrl + "/api/support-calls?status=ringing").Result;
        var list = JsonConvert.DeserializeObject<ApiResponse<List<SupportCallData>>>(json)?.data;
        if (list == null || list.Count == 0) throw new Exception("대기 중인 지원요청이 없음");
        var pick = id == null ? list.First() : list.FirstOrDefault(d => d.id == id);
        if (pick == null) throw new Exception("해당 id의 대기 요청 없음: " + id);
        return pick;
    }

    static string InvokeOnList(string method, SupportCallData data)
    {
        var list = UnityEngine.Object.FindFirstObjectByType<SupportCallList>(FindObjectsInactive.Include);
        if (list == null) return "SupportCallList 없음";
        // 수락/거절은 이 컴포넌트에서 코루틴을 돌려서, 목록 패널이 꺼져 있으면 켠다(= 메뉴에서 원격지원 목록을 연 것과 같음).
        if (!list.gameObject.activeInHierarchy)
        {
            for (var t = list.transform; t != null; t = t.parent) t.gameObject.SetActive(true);
        }
        Call(list, method, data);
        return $"{method} 실행: {data.id} ({data.equipment_name ?? "설비 미지정"})";
    }

    static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

    static void Call(object target, string method, params object[] args)
    {
        var m = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (m == null) throw new Exception(target.GetType().Name + "." + method + " 없음");
        m.Invoke(target, args);
    }

    static void Report(string cmd, string result)
    {
        string line = $"{DateTime.Now:HH:mm:ss} {cmd} → {result}";
        Debug.Log("[MrTestBridge] " + line);
        try { File.AppendAllText(ResultPath, line + Environment.NewLine); } catch (IOException) { }
    }
}
