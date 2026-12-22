using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using GLTFast;
using GLTFast.Export;

// 설비별 원격지원 3D 모델(glb) 만들기 (기능 정의서 MTR_05·MTR_07).
// Hierarchy에서 설비 오브젝트(EquipmentMarker가 붙은 pump1, NF막 등)를 고르고
//   Tools > MR > 설비 3D 파일 만들기 (선택한 오브젝트)
// 를 누르면 프로젝트 폴더의 Exports/ 에 영문 이름(equipment_<이름>.glb)으로 저장하고,
// 그 설비의 EquipmentMarker '원격지원 3D 모델' 칸에 파일 이름을 적는다(씬 저장은 직접).
// 만든 파일은 서버 uploads 폴더에 넣는다. RO·OARO처럼 큰 모델은 삼각형 수를 줄인 뒤 만든다.
//
// 이름으로 찾지 않고 선택한 오브젝트만 내보낸다 - 같은 이름의 가이드 UI 오브젝트를 잘못 잡은 적이 있다
// (예전 PumpGltfExporter의 교훈).
// 이 폴더(Desalination.Editor 어셈블리)는 glTFast Export는 보이지만 게임 스크립트 타입은 못 본다 -
// EquipmentMarker는 SerializedObject로 칸 이름(modelFileName, equipmentId)만 읽고 쓴다.
static class EquipmentGltfExporter
{
    const string OutDir = "Exports";

    [MenuItem("Tools/MR/설비 3D 파일 만들기 (선택한 오브젝트)")]
    static async void ExportSelected()
    {
        var go = Selection.activeGameObject;
        if (go == null)
        {
            EditorUtility.DisplayDialog("설비 3D 파일 만들기", "Hierarchy에서 설비 오브젝트를 먼저 선택하세요.", "확인");
            return;
        }

        var marker = FindMarker(go);
        string fileName = FileNameFor(go, marker);
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutDir));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, fileName);

        // Format 기본값이 Json이라 명시하지 않으면 .glb 확장자여도 JSON + 외부 .bin 으로 나간다.
        var export = new GameObjectExport(new ExportSettings { Format = GltfFormat.Binary });
        export.AddScene(new[] { go }, go.name);
        bool ok = await export.SaveToFileAndDispose(path);
        if (!ok)
        {
            Debug.LogError("[EquipmentGltfExporter] 만들기 실패: " + go.name);
            return;
        }

        long kb = new FileInfo(path).Length / 1024;
        if (marker != null && Field(marker, "modelFileName") != fileName)
        {
            var so = new SerializedObject(marker);
            so.FindProperty("modelFileName").stringValue = fileName;
            so.ApplyModifiedProperties(); // Undo·씬 변경 표시 포함
        }
        Debug.Log($"[EquipmentGltfExporter] {go.name} → {path} ({kb}KB)" +
                  (marker != null ? $" / {marker.name}의 원격지원 3D 모델 = {fileName} (씬을 저장하세요)" : " / EquipmentMarker 없음 - 칸은 직접 채우세요"));
        EditorUtility.RevealInFinder(path);
    }

    [MenuItem("Tools/MR/설비 3D 파일 만들기 (선택한 오브젝트)", true)]
    static bool ExportSelectedValidate() => Selection.activeGameObject != null;

    // 이미 칸에 이름이 있으면 그대로, 없으면 오브젝트 이름의 영문·숫자만 남겨 equipment_<이름>.glb
    // (NF막 → equipment_nf.glb). 영문이 하나도 없으면 설비 id 앞 8자리.
    static string FileNameFor(GameObject go, MonoBehaviour marker)
    {
        string current = Field(marker, "modelFileName");
        if (!string.IsNullOrWhiteSpace(current)) return current.Trim();
        string ascii = Regex.Replace(go.name.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
        if (ascii.Length == 0)
        {
            string id = Field(marker, "equipmentId");
            ascii = id != null && id.Length >= 8 ? id.Substring(0, 8) : "model";
        }
        return "equipment_" + ascii + ".glb";
    }

    static MonoBehaviour FindMarker(GameObject go)
    {
        foreach (var mb in go.GetComponentsInParent<MonoBehaviour>(true))
            if (mb != null && mb.GetType().Name == "EquipmentMarker") return mb;
        return null;
    }

    static string Field(MonoBehaviour marker, string name) =>
        marker == null ? null : new SerializedObject(marker).FindProperty(name)?.stringValue;
}
