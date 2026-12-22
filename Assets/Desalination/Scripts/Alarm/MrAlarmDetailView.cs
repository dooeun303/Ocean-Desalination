using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// 알림 상세 (기능 정의서 AL_02·AL_03). 알림 리스트에서 항목을 누르면 눈앞에 뜬다.
//  - 심각도·설비·코드·발생 시각·상태·설명·처리 이력(alarm_log)
//  - '확인': MR 알림 읽음 + acknowledged 기록 / '처리 완료': 알람 비활성 + resolved 기록
// 모양은 프리팹 Resources/MrUi/MrAlarmDetailCanvas (Tools/MR/UI 프리팹 굽기/알림 상세 로 처음 생성, 이후 프리팹에서 수정).
// 여기는 이름으로 찾아 값만 채운다. 씬과 무관하게 처음 열 때 만들어 계속 쓴다.
public class MrAlarmDetailView : MonoBehaviour
{
    public const string PrefabName = "MrAlarmDetailCanvas";
    const float Distance = 1.3f; // 카메라 앞 거리(m)

    // 확인·처리 완료로 알람이 바뀌면 - 목록과 배지가 다시 읽는다.
    public static event Action Changed;

    static MrAlarmDetailView instance;

    Text severityText, equipmentText, metaText, descriptionText, historyText, statusText;
    Image severityBadge;
    Button ackButton, resolveButton;
    string alarmId;
    AlarmData alarm;
    bool busy;

    public static void Open(string id)
    {
        if (string.IsNullOrEmpty(id) || id == "demo") return;
        if (instance == null)
        {
            var prefab = Resources.Load<GameObject>("MrUi/" + PrefabName);
            if (prefab == null) { Debug.LogError($"[MrAlarmDetailView] 프리팹 없음: Resources/MrUi/{PrefabName} - Tools/MR/UI 프리팹 굽기/알림 상세"); return; }
            var go = Instantiate(prefab);
            go.name = PrefabName;
            instance = go.AddComponent<MrAlarmDetailView>();
            instance.Bind();
        }
        instance.Show(id);
    }

    void Bind()
    {
        var t = transform;
        severityBadge = Find<Image>(t, "Severity");
        severityText = Find<Text>(t, "Severity/Label");
        equipmentText = Find<Text>(t, "Equipment");
        metaText = Find<Text>(t, "Meta");
        descriptionText = Find<Text>(t, "Description");
        historyText = Find<Text>(t, "History");
        statusText = Find<Text>(t, "Status");
        ackButton = Find<Button>(t, "Buttons/AckButton");
        resolveButton = Find<Button>(t, "Buttons/ResolveButton");
        Find<Button>(t, "Header/CloseButton").onClick.AddListener(() => gameObject.SetActive(false));
        ackButton.onClick.AddListener(() => Act(AlarmApi.Acknowledge, "확인했습니다"));
        resolveButton.onClick.AddListener(() => Act(AlarmApi.Resolve, "처리 완료했습니다"));
    }

    void Show(string id)
    {
        alarmId = id;
        alarm = null;
        gameObject.SetActive(true);
        PlaceInFront();
        Render();
        statusText.text = "불러오는 중...";
        StartCoroutine(Load());
    }

    void PlaceInFront()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        fwd.Normalize();
        transform.SetPositionAndRotation(cam.transform.position + fwd * Distance, Quaternion.LookRotation(fwd, Vector3.up));
        transform.localScale = Vector3.one * MrUiTheme.HudScale;
    }

    IEnumerator Load()
    {
        string id = alarmId;
        AlarmData loaded = null;
        string error = null;
        yield return AlarmApi.Detail(id, a => loaded = a, e => error = e);
        if (id != alarmId) yield break; // 그 사이 다른 알림을 열었음
        alarm = loaded;
        Render();
        statusText.text = loaded == null ? "불러오기 실패: " + error : "";
    }

    void Render()
    {
        var a = alarm;
        severityText.text = a == null ? "-" : AlarmData.SeverityLabel(a.severity);
        severityBadge.color = a == null ? MrUiTheme.InkDim
            : a.severity == "critical" ? MrUiTheme.Danger : a.severity == "warning" ? MrUiTheme.Warn : MrUiTheme.Accent;
        equipmentText.text = a?.equipment?.name ?? "";
        metaText.text = a == null ? "" : $"{AlarmData.CodeLabel(a.alarm_code)} · {FormatTime(a.triggered_at)} · {(a.is_active ? "활성" : "처리됨")}";
        // 설명이 빈 알람(원격 점검 이상 등)은 종류 이름이라도 보이게
        descriptionText.text = a == null ? "" : string.IsNullOrWhiteSpace(a.description) ? AlarmData.CodeLabel(a.alarm_code) : a.description;
        historyText.text = a == null ? "" : History(a);

        bool active = a != null && a.is_active;
        ackButton.interactable = active && !busy;
        resolveButton.interactable = active && !busy;
    }

    static string History(AlarmData a)
    {
        if (a.logs == null || a.logs.Count == 0) return "처리 이력 없음";
        var sb = new StringBuilder("처리 이력\n");
        foreach (var l in a.logs)
        {
            string what = l.event_type == "acknowledged" ? "확인" : l.event_type == "resolved" ? "처리 완료" : "발생";
            sb.Append($"· {FormatTime(l.created_at)}  {what}");
            if (!string.IsNullOrEmpty(l.handled_by_name)) sb.Append($"  {l.handled_by_name}");
            if (!string.IsNullOrEmpty(l.note)) sb.Append($"  - {l.note}");
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd();
    }

    static string FormatTime(string iso) =>
        DateTime.TryParse(iso, out var t) ? t.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : iso ?? "";

    void Act(Func<string, Action, Action<string>, IEnumerator> call, string doneText)
    {
        if (busy || alarm == null) return;
        StartCoroutine(ActCo(call, doneText));
    }

    IEnumerator ActCo(Func<string, Action, Action<string>, IEnumerator> call, string doneText)
    {
        busy = true;
        Render();
        statusText.text = "저장 중...";
        bool ok = false;
        string error = null;
        yield return call(alarmId, () => ok = true, e => error = e);
        busy = false;
        if (!ok) { statusText.text = "실패: " + error; Render(); yield break; }

        Changed?.Invoke();
        yield return Load(); // 이력·상태를 다시 읽어 보여준다
        statusText.text = doneText;
    }

    static T Find<T>(Transform root, string path) where T : Component
    {
        var c = root.Find(path)?.GetComponent<T>();
        if (c == null) throw new InvalidOperationException($"[MrAlarmDetailView] 프리팹에 {path} ({typeof(T).Name}) 없음");
        return c;
    }
}
