using System;
using System.Globalization;
using Newtonsoft.Json;
using UnityEngine;

// 알람 한 건. 웹소켓으로 온 알람은 alarm_id, 목록·상세 조회(GET /api/alarms)는 id로 온다 - 쓸 때는 Id.

[System.Serializable]
public class AlarmData
{
    [JsonProperty("type")] public string type;
    [JsonProperty("alarm_id")] public string alarm_id;
    [JsonProperty("alarm_code")] public string alarm_code;
    [JsonProperty("severity")] public string severity;
    [JsonProperty("description")] public string description;
    [JsonProperty("triggered_at")] public string triggered_at;
    [JsonProperty("equipment")] public EquipmentData equipment;  // ← 이걸로 교체
    [JsonProperty("mr_space_id")] public string mr_space_id;
    [JsonProperty("id")] public string id;
    [JsonProperty("is_active")] public bool is_active;
    [JsonProperty("is_read")] public bool is_read;
    [JsonProperty("history")] public AlarmHistoryItem[] history;     // 상세 조회에만 온다
    [JsonProperty("occurrences")] public string[] occurrences;       // 같은 설비·같은 알람의 발생 시각(최근 것부터). 상세 조회에만 온다

    [JsonIgnore] public string Id => string.IsNullOrEmpty(id) ? alarm_id : id;
}

// 발생(triggered) → 확인(acknowledged) → 처리(resolved) 이력 한 줄
public class AlarmHistoryItem
{
    public string event_type;
    public string created_at;
    public string handled_by;
}

// 목록과 상세가 같이 쓰는 표시 규칙
public static class AlarmDisplay
{
    public static string Time(string iso, string format) =>
        DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time.ToLocalTime().ToString(format) : iso;

    public static string Severity(string severity) => severity switch
    {
        "critical" => "위험",
        "warning" => "경고",
        _ => "정보",
    };

    public static Color SeverityColor(string severity) => severity switch
    {
        "critical" => new Color(0.9f, 0.1f, 0.1f), // 빨강
        "warning" => new Color(1f, 0.5f, 0f),      // 주황
        _ => new Color(1f, 0.9f, 0f),              // 노랑
    };
}
