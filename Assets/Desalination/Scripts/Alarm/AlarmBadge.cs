using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;

// 메뉴의 '알림 리스트' 버튼에 붙는 배지. 아직 확인하지 않은 활성 알람 수를 보여 주고, 없으면 숨긴다.
// 메뉴를 열 때, 새 알람이 왔을 때, 상세에서 확인·처리했을 때 다시 센다.
public class AlarmBadge : MonoBehaviour
{
    [SerializeField] GameObject badge;
    [SerializeField] TMP_Text countText;

    void OnEnable()
    {
        AlarmWebSocket.OnAlarmReceived += HandleAlarmReceived;
        AlarmDetailPanel.OnAlarmHandled += Refresh;
        Refresh();
    }

    void OnDisable()
    {
        AlarmWebSocket.OnAlarmReceived -= HandleAlarmReceived;
        AlarmDetailPanel.OnAlarmHandled -= Refresh;
    }

    void HandleAlarmReceived(AlarmData alarm) => Refresh();

    void Refresh() => StartCoroutine(CountUnread());

    IEnumerator CountUnread()
    {
        yield return AlarmApi.List(true, alarms =>
        {
            int unread = alarms.Count(a => !a.is_read);
            badge.SetActive(unread > 0);
            countText.text = unread > 99 ? "99+" : unread.ToString();
        }, error => Debug.LogWarning("[AlarmBadge] 알림 수 조회 실패: " + error));
    }
}
