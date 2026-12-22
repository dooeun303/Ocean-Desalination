using System;
using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 알림 상세. 목록에서 알람을 누르면 목록 위에 열리고 설비·심각도·설명·발생 이력을 보여 준다.
//   확인: 이 알림을 읽음으로 바꾸고 이력에 남긴다(알람은 활성 그대로)
//   처리: 알람을 비활성으로 바꾸고 이력에 남긴다(활성 목록에서 빠진다)
// 화면은 씬의 컨텐츠영역/알림리스트/알림상세에 있다. 여기서는 값만 채운다.
public class AlarmDetailPanel : MonoBehaviour
{
    const int MaxOccurrences = 3;

    [Header("내용")]
    [SerializeField] TMP_Text equipmentText;
    [SerializeField] TMP_Text severityText;
    [SerializeField] Image severityBar;
    [SerializeField] TMP_Text descriptionText;
    [SerializeField] TMP_Text historyText;
    [SerializeField] TMP_Text messageText; // 저장 실패 안내

    [Header("버튼")]
    [SerializeField] Button acknowledgeButton;
    [SerializeField] Button resolveButton;

    // 확인·처리가 서버에 저장된 뒤 - 목록과 메뉴 배지가 다시 읽는다.
    public static event Action OnAlarmHandled;

    string alarmId;

    public void Open(AlarmData alarm)
    {
        alarmId = alarm.Id;
        gameObject.SetActive(true);
        Show(alarm);
        StartCoroutine(Load());
    }

    // 목록으로 버튼
    public void Close() => gameObject.SetActive(false);

    // 확인 버튼
    public void OnAcknowledge() => StartCoroutine(Save(AlarmApi.Acknowledge));

    // 처리 버튼
    public void OnResolve() => StartCoroutine(Save(AlarmApi.Resolve));

    IEnumerator Load()
    {
        yield return AlarmApi.Get(alarmId, Show, error => messageText.text = "상세 조회 실패: " + error);
    }

    IEnumerator Save(Func<string, Action, Action<string>, IEnumerator> request)
    {
        acknowledgeButton.interactable = resolveButton.interactable = false;
        string error = null;
        yield return request(alarmId, null, e => error = e);

        if (error == null) OnAlarmHandled?.Invoke();
        yield return Load(); // 버튼 상태와 이력을 서버 값으로 맞춘다
        if (error != null) messageText.text = "저장 실패: " + error;
    }

    void Show(AlarmData alarm)
    {
        equipmentText.text = alarm.equipment?.name;
        severityText.text = $"심각도: {AlarmDisplay.Severity(alarm.severity)}{(alarm.is_active ? "" : " · 처리됨")}";
        severityBar.color = AlarmDisplay.SeverityColor(alarm.severity);
        descriptionText.text = alarm.description;
        historyText.text = History(alarm);
        messageText.text = "";

        // 상세가 도착하기 전(history 없음)에는 누를 수 없다.
        bool loaded = alarm.history != null;
        acknowledgeButton.interactable = loaded && alarm.is_active && !alarm.is_read;
        resolveButton.interactable = loaded && alarm.is_active;
    }

    static string History(AlarmData alarm)
    {
        if (alarm.history == null) return "";

        string text = string.Join("\n", alarm.history.Select(h =>
            $"{EventName(h.event_type)}  {AlarmDisplay.Time(h.created_at, "yyyy-MM-dd HH:mm")}  {h.handled_by}"));

        if (alarm.occurrences != null && alarm.occurrences.Length > 1)
            text += $"\n같은 알람 {alarm.occurrences.Length}회 (최근 " + string.Join(", ",
                alarm.occurrences.Take(MaxOccurrences).Select(t => AlarmDisplay.Time(t, "M/d HH:mm"))) + ")";
        return text;
    }

    static string EventName(string eventType) => eventType switch
    {
        "acknowledged" => "확인",
        "resolved" => "처리",
        _ => "발생",
    };
}
