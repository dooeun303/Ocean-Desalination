using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 알림 목록의 한 줄(알람한개 프리팹). 누르면 상세가 열린다.
public class AlarmItemUI : MonoBehaviour
{
    [Header("텍스트")]
    public TMP_Text dateText;
    public TMP_Text contentText;

    [Header("심각도 색상 바")]
    public Image severityBar;

    [Header("누르면 상세 열기")]
    public Button button;

    [Header("아직 확인하지 않은 알림에만 켜지는 점")]
    public GameObject unreadMark;

    public void SetData(AlarmData alarm, Action<AlarmData> onClick)
    {
        dateText.text = AlarmDisplay.Time(alarm.triggered_at, "yyyy년 M월 d일 HH:mm:ss") + (alarm.is_active ? "" : " · 처리됨");
        contentText.text = $"{alarm.equipment?.name} - {alarm.description}";
        severityBar.color = AlarmDisplay.SeverityColor(alarm.severity);
        unreadMark.SetActive(!alarm.is_read);
        button.onClick.AddListener(() => onClick(alarm));
    }
}
