using System.Collections.Generic;
using Newtonsoft.Json;

// 알람 한 건 - GET /api/alarms(목록), GET /api/alarms/:id(상세), WebSocket new_alarm 공용.
// 목록·상세는 id, WebSocket 알림은 alarm_id 로 온다 - 둘 중 있는 것을 Id로 쓴다.
[System.Serializable]
public class AlarmData
{
    [JsonProperty("type")] public string type;
    [JsonProperty("id")] public string id;
    [JsonProperty("alarm_id")] public string alarm_id;
    [JsonProperty("alarm_code")] public string alarm_code;
    [JsonProperty("severity")] public string severity;
    [JsonProperty("description")] public string description;
    [JsonProperty("is_active")] public bool is_active = true;
    [JsonProperty("is_read")] public bool is_read;   // ?platform=MR 로 조회했을 때만 온다
    [JsonProperty("triggered_at")] public string triggered_at;
    [JsonProperty("equipment")] public EquipmentData equipment;
    [JsonProperty("mr_space_id")] public string mr_space_id;
    [JsonProperty("logs")] public List<AlarmLog> logs;   // 상세에서만

    [JsonIgnore] public string Id => !string.IsNullOrEmpty(id) ? id : alarm_id;

    public static string SeverityLabel(string severity) =>
        severity == "critical" ? "위험" : severity == "warning" ? "경고" : "정보";
}

// alarm_log 한 줄 - event_type: triggered / acknowledged / resolved
[System.Serializable]
public class AlarmLog
{
    [JsonProperty("event_type")] public string event_type;
    [JsonProperty("handled_by_name")] public string handled_by_name;
    [JsonProperty("note")] public string note;
    [JsonProperty("created_at")] public string created_at;
}
