using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;

// 메뉴 → 알림 리스트 (기능 정의서 AL_01·AL_02). 활성/전체 전환, 페이지, 항목을 누르면 알림 상세(MrAlarmDetailView).
public class GetAllAlarm : MonoBehaviour
{
    [Header("탭")]
    public bool activeOnly = true;

    [Header("활성/전체 전환 (비우면 이름으로 찾음: Image/title (1), Image/title (1)/필터)")]
    public TMP_Text filterStateText; // "활성 알림" / "전체 알림"
    public Button filterButton;      // 누르면 전환. 글자는 반대쪽 보기("전체 보기" / "활성만 보기")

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

    void Awake()
    {
        if (filterStateText == null) filterStateText = transform.Find("Image/title (1)")?.GetComponent<TMP_Text>();
        if (filterButton == null) filterButton = transform.Find("Image/title (1)/필터")?.GetComponent<Button>();
        if (filterButton != null) filterButton.onClick.AddListener(ToggleFilter);
    }

    // 패널에 붙인 스크립트니까, 패널이 켜지면 코루틴이 실행됨
    void OnEnable()
    {
        RefreshFilterLabels();
        StartCoroutine(FetchAlarms());
    }

    // 활성 알림만 ↔ 전체(처리된 알림 포함)
    public void ToggleFilter()
    {
        activeOnly = !activeOnly;
        RefreshFilterLabels();
        StartCoroutine(FetchAlarms());
    }

    void RefreshFilterLabels()
    {
        if (filterStateText != null) filterStateText.text = activeOnly ? "활성 알림" : "전체 알림";
        var label = filterButton != null ? filterButton.GetComponentInChildren<TMP_Text>() : null;
        if (label != null) label.text = activeOnly ? "전체 보기" : "활성만 보기";
    }

    // 상세에서 확인·처리하면 목록을 다시 읽는다
    void OnAlarmChanged() { if (isActiveAndEnabled) StartCoroutine(FetchAlarms()); }

    void Start() => MrAlarmDetailView.Changed += OnAlarmChanged;
    void OnDestroy() => MrAlarmDetailView.Changed -= OnAlarmChanged;

    // 새로고침 버튼 누를때도, 코루틴이 실행됨
    public void OnRefreshButton()
    {
        StartCoroutine(FetchAlarms());
    }

    // 서버에서 알람 목록 조회
    public IEnumerator FetchAlarms()
    {
        List<AlarmData> alarms = null;
        yield return AlarmApi.List(activeOnly, list => alarms = list,
            e => Debug.LogError("[GetAllAlarm] 요청 실패: " + e));
        if (alarms == null) yield break;

        _alarms = alarms;
        _currentPage = 0; // 현재 페이지 0으로 설정하고 페이지 렌더링하기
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
                itemUI.SetData(alarm); // alarmItemUI 스크립트의 SetData 함수에 alarm 현재 alarm 을 전달

            // 항목을 누르면 알림 상세 (AL_02). 항목 프리팹에 버튼이 없으면 배경 이미지로 만든다.
            var button = item.GetComponent<Button>();
            if (button == null)
            {
                button = item.AddComponent<Button>();
                button.targetGraphic = item.GetComponent<Image>();
            }
            string id = alarm.Id;
            button.onClick.AddListener(() => MrAlarmDetailView.Open(id));
        }

        // 버튼 활성화 여부
        int totalPages = Mathf.CeilToInt((float)_alarms.Count / ITEMS_PER_PAGE);
        prevButton.interactable = _currentPage > 0;
        nextButton.interactable = _currentPage < totalPages - 1;

        // 페이지 텍스트 (선택)
        if (pageText != null)
            pageText.text = _alarms.Count == 0 ? (activeOnly ? "활성 알람 없음" : "알람 없음") : $"{_currentPage + 1} / {totalPages}";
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