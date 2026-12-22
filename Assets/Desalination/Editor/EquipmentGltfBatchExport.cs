using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GLTFast;
using GLTFast.Export;

// 설비 3D 모델(glb)을 MR 씬의 설비마다 한 번에 만든다 (EquipmentGltfExporter의 일괄 버전).
// 배치 모드:
//   Unity.exe -batchmode -nographics -projectPath <MR> -executeMethod EquipmentGltfBatchExport.Report  (목록만)
//   Unity.exe -batchmode -nographics -projectPath <MR> -executeMethod EquipmentGltfBatchExport.ExportMissing
// ExportMissing: '원격지원 3D 모델' 칸이 빈 설비만 Exports/equipment_<이름>.glb 로 만들고 칸을 채운 뒤 씬을 저장한다.
// 설비 오브젝트 아래의 정보 패널(Canvas) 같은 UI는 빼고 메시만 내보낸다.
// RO막·OARO는 그대로 내보내면 11MB·7MB라 기기에서 느리다 - 서버 uploads엔 삼각형을 줄인 파일을 넣었다:
//   npx gltfpack@1.3.0 -i equipment_ro.glb -o 줄인.glb -si 0.2 -noq -kn -km   (RO 189k→51k, OARO 104k→31k 삼각형)
static class EquipmentGltfBatchExport
{
    const string ScenePath = "Assets/Desalination/Scenes/MR.unity";
    const string OutDir = "Exports";

    public static void Report()
    {
        EditorSceneManager.OpenScene(ScenePath);
        var sb = new StringBuilder("[EquipmentGltfBatchExport] 설비 목록\n");
        foreach (var m in Markers())
        {
            var rs = MeshRenderers(m.gameObject);
            int tris = rs.Sum(r => Tris(r));
            sb.AppendLine($"{PathOf(m.transform)} | model={Field(m, "modelFileName")} | 메시 {rs.Count}개, 삼각형 {tris} | " +
                          $"캔버스 {m.GetComponentsInChildren<Canvas>(true).Length}개 | 크기 {Bounds(rs).size}");
        }
        Debug.Log(sb.ToString());
        EditorApplication.Exit(0);
    }

    public static async void ExportMissing()
    {
        int code = 0;
        try
        {
            EditorSceneManager.OpenScene(ScenePath);
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutDir));
            Directory.CreateDirectory(dir);
            bool changed = false;
            foreach (var m in Markers())
            {
                if (!string.IsNullOrWhiteSpace(Field(m, "modelFileName"))) continue;
                string file = FileNameFor(m);
                bool ok = await ExportMeshesOnly(m.gameObject, Path.Combine(dir, file));
                if (!ok) { Debug.LogError("[EquipmentGltfBatchExport] 실패: " + m.name); code = 1; continue; }
                var so = new SerializedObject(m);
                so.FindProperty("modelFileName").stringValue = file;
                so.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
                Debug.Log($"[EquipmentGltfBatchExport] {m.name} → {file} ({new FileInfo(Path.Combine(dir, file)).Length / 1024}KB)");
            }
            if (changed) EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }
        catch (System.Exception e) { Debug.LogException(e); code = 1; }
        EditorApplication.Exit(code);
    }

    // 설비 오브젝트를 복제해 메시가 아닌 자식(UI 캔버스·파티클 등)을 지운 뒤 내보낸다 - 원본 씬은 건드리지 않는다.
    static async Task<bool> ExportMeshesOnly(GameObject src, string path)
    {
        var copy = Object.Instantiate(src);
        copy.name = src.name;
        copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        try
        {
            foreach (var c in copy.GetComponentsInChildren<Canvas>(true)) if (c != null) Object.DestroyImmediate(c.gameObject);
            foreach (var p in copy.GetComponentsInChildren<ParticleSystem>(true)) if (p != null) Object.DestroyImmediate(p.gameObject);
            foreach (var l in copy.GetComponentsInChildren<LineRenderer>(true)) if (l != null) Object.DestroyImmediate(l);
            var export = new GameObjectExport(new ExportSettings { Format = GltfFormat.Binary });
            export.AddScene(new[] { copy }, copy.name);
            return await export.SaveToFileAndDispose(path);
        }
        finally { Object.DestroyImmediate(copy); }
    }

    static IEnumerable<MonoBehaviour> Markers() =>
        Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(mb => mb != null && mb.GetType().Name == "EquipmentMarker")
            .OrderBy(mb => mb.name);

    static List<MeshRenderer> MeshRenderers(GameObject go) =>
        go.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.GetComponentInParent<Canvas>(true) == null).ToList();

    static int Tris(MeshRenderer r)
    {
        var mf = r.GetComponent<MeshFilter>();
        return mf != null && mf.sharedMesh != null ? (int)(mf.sharedMesh.triangles.LongLength / 3) : 0;
    }

    static Bounds Bounds(List<MeshRenderer> rs)
    {
        if (rs.Count == 0) return new Bounds();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // EquipmentGltfExporter와 같은 규칙: 영문·숫자만 남겨 equipment_<이름>.glb, 영문이 없으면 설비 id 앞 8자리.
    static string FileNameFor(MonoBehaviour m)
    {
        string ascii = Regex.Replace(m.gameObject.name.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
        if (ascii.Length == 0)
        {
            string id = Field(m, "equipmentId");
            ascii = id != null && id.Length >= 8 ? id.Substring(0, 8) : "model";
        }
        return "equipment_" + ascii + ".glb";
    }

    static string Field(MonoBehaviour m, string name) => new SerializedObject(m).FindProperty(name)?.stringValue;

    static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;
}
