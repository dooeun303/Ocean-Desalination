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

    // 알람 코드 → 화면에 보일 이름. DB에 코드 이름 표가 없어서 여기 둔다 - ALM001~005는 서버 trigger_alarm.js의
    // 정의, REMOTE_INSPECTION_ISSUE는 원격 점검에서 올라오는 알람. 뜻이 정해지지 않은 코드는 "알람(코드)".
    // (예전엔 상세 화면에 REMOTE_INSPECTION_ISSUE 같은 코드가 그대로 보였다)
    public static string CodeLabel(string code)
    {
        switch (code)
        {
            case "ALM001": return "진동 이상";
            case "ALM002": return "온도 이상";
            case "ALM003": return "압력 초과";
            case "ALM004": return "유량 이상";
            case "ALM005": return "전류 이상";
            case "REMOTE_INSPECTION_ISSUE": return "원격 점검 이상";
            case null: case "": return "알람";
            default: return $"알람({code})";
        }
    }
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
