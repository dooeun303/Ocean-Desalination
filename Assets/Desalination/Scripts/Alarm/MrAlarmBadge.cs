using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// 메뉴 '알림 리스트' 버튼의 안 읽은 알림 수 배지 (기능 정의서 AL_01·AL_03).
// 씬: 메뉴/…/알림 리스트/Image (3)/미확인알림(빨간 점) 안의 Count(TMP). 0건이면 점을 숨긴다.
// 활성 알람 중 MR 알림이 안 읽힌 것(notification.is_read=false)을 센다. 새 알람이 오거나(WebSocket),
// 알림 상세에서 확인·처리하거나, RefreshSeconds마다 다시 센다. MR 씬이 열릴 때마다 스스로 붙는다.
public class MrAlarmBadge : MonoBehaviour
{
    const string ButtonName = "알림 리스트";
    const string DotPath = "Image (3)/미확인알림";
    const float RefreshSeconds = 15f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != ButtonName) continue;
                var dot = t.Find(DotPath);
                if (dot == null) continue;
                var badge = new GameObject("[MrAlarmBadge]").AddComponent<MrAlarmBadge>();
                badge.dot = dot.gameObject;
                badge.count = dot.GetComponentInChildren<TMPro.TMP_Text>(true);
                return;
            }
    }

    GameObject dot;
    TMPro.TMP_Text count;
    bool dirty = true;
    float nextRefresh;
    bool fetching;

    void OnEnable()
    {
        AlarmWebSocket.OnAlarmReceived += MarkDirty;
        MrAlarmDetailView.Changed += MarkDirty;
    }

    void OnDisable()
    {
        AlarmWebSocket.OnAlarmReceived -= MarkDirty;
        MrAlarmDetailView.Changed -= MarkDirty;
    }

    void MarkDirty(AlarmData _) => dirty = true;
    void MarkDirty() => dirty = true;

    void Update()
    {
        if (fetching || (!dirty && Time.unscaledTime < nextRefresh)) return;
        dirty = false;
        nextRefresh = Time.unscaledTime + RefreshSeconds;
        StartCoroutine(Refresh());
    }

    IEnumerator Refresh()
    {
        fetching = true;
        int unread = -1;
        yield return AlarmApi.List(true, list =>
        {
            unread = 0;
            foreach (var a in list) if (!a.is_read) unread++;
        }, e => Debug.LogWarning("[MrAlarmBadge] 알림 수 조회 실패: " + e));
        fetching = false;
        if (unread < 0 || dot == null) yield break; // 실패하면 이전 표시 유지

        dot.SetActive(unread > 0);
        if (count != null) count.text = unread > 9 ? "9+" : unread.ToString();
    }
}
