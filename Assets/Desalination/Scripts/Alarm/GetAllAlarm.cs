using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;

public class GetAllAlarm : MonoBehaviour
{
    [Header("활성 알람만 볼지(끄면 전체)")]
    public bool activeOnly = true;
    public TMP_Text filterText;        // 지금 보고 있는 범위
    public TMP_Text filterButtonText;  // 누르면 바뀔 범위

    [Header("알림 상세")]
    public AlarmDetailPanel detailPanel;

    [Header("아이템 프리팹 & 부모 오브젝트")]
    public GameObject alarmItemPrefab;  // 알람리스트(1) 프리팹
    public Transform itemContainer;     // 아이템들이 들어갈 부모 오브젝트

    [Header("페이지 버튼")]
    public Button prevButton;
    public Button nextButton;

    [Header("페이지 표시 텍스트 (선택)")]
    public TMP_Text pageText;

    
    private List<AlarmData> _alarms = new List<AlarmData>(); // DB에 있는 알람 리스트
    private int _currentPage = 0; // 현재 페이지
    private const int ITEMS_PER_PAGE = 4; // 페이지당 항목수 4

    // 패널에 붙인 스크립트니까, 패널이 켜지면 코루틴이 실행됨
    void OnEnable()
    {
        AlarmDetailPanel.OnAlarmHandled += HandleAlarmHandled;
        detailPanel.Close();
        StartCoroutine(FetchAlarms());
    }

    void OnDisable() => AlarmDetailPanel.OnAlarmHandled -= HandleAlarmHandled;

    // 상세에서 확인·처리하면 보던 쪽을 유지한 채 목록만 다시 읽는다.
    void HandleAlarmHandled() => StartCoroutine(FetchAlarms(keepPage: true));

    // 활성/전체 전환 버튼
    public void OnToggleFilter()
    {
        activeOnly = !activeOnly;
        StartCoroutine(FetchAlarms());
    }

    // 새로고침 버튼 누를때도, 코루틴이 실행됨
    public void OnRefreshButton()
    {
        StartCoroutine(FetchAlarms());
    }

    // 서버에서 알람 목록 조회
    public IEnumerator FetchAlarms(bool keepPage = false)
    {
        filterText.text = activeOnly ? "활성 알람" : "전체 알람";
        filterButtonText.text = activeOnly ? "전체 보기" : "활성만 보기";

        List<AlarmData> alarms = null;
        yield return AlarmApi.List(activeOnly, list => alarms = list,
            e => Debug.LogError("[GetAllAlarm] 요청 실패: " + e));
        if (alarms == null) yield break;

        _alarms = alarms;
        int lastPage = Mathf.Max(0, Mathf.CeilToInt((float)_alarms.Count / ITEMS_PER_PAGE) - 1);
        _currentPage = keepPage ? Mathf.Min(_currentPage, lastPage) : 0;
        RenderPage();
    }


    // 현재 페이지 렌더링
    void RenderPage()
    {
        // 기존 아이템 모두 제거
        foreach (Transform child in itemContainer)
            Destroy(child.gameObject);

        // 현재 페이지에 해당하는 알람 슬라이스
        int startIndex = _currentPage * ITEMS_PER_PAGE;
        int endIndex = Mathf.Min(startIndex + ITEMS_PER_PAGE, _alarms.Count);


        for (int i = startIndex; i < endIndex; i++)
        {
            AlarmData alarm = _alarms[i];

            // itemContainer 안에 alarmItemPrefab을 생성
            GameObject item = Instantiate(alarmItemPrefab, itemContainer);

            // alarmItemPrefab에 alarmItemUI 스크립트를 찾음
            AlarmItemUI itemUI = item.GetComponent<AlarmItemUI>();

            if (itemUI != null)
                itemUI.SetData(alarm, detailPanel.Open); // 누르면 상세를 연다
        }

        // 버튼 활성화 여부
        int totalPages = Mathf.CeilToInt((float)_alarms.Count / ITEMS_PER_PAGE);
        prevButton.interactable = _currentPage > 0;
        nextButton.interactable = _currentPage < totalPages - 1;

        // 페이지 텍스트 (선택)
        if (pageText != null)
            pageText.text = _alarms.Count == 0 ? "알람 없음" : $"{_currentPage + 1} / {totalPages}";
    }
    

    // < 버튼(이전)
    public void OnPrevPage()
    {
        // 현재 페이지가 0보다 크면
        if (_currentPage > 0)
        {
            // 현 페이지 -1
            _currentPage--;
            RenderPage();
        }
    }

    // > 버튼(다음)
    public void OnNextPage()
    {
        // 총 알람수 /4 = 모든 페이지수
        int totalPages = Mathf.CeilToInt((float)_alarms.Count / ITEMS_PER_PAGE);
        if (_currentPage < totalPages - 1) // 현재 페이지가 모든 페이지-1 보다 작으면
        {
            // 현 페이지 +1
            _currentPage++;
            RenderPage();
        }
    }
}

// 서버 응답 전체를 담는 클래스
[System.Serializable]
public class AlarmListResponse
{
    public bool success;
    public List<AlarmData> data;
}