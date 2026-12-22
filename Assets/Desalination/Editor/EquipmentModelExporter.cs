using System.IO;
using System.Threading.Tasks;
using GLTFast.Export;
using UnityEditor;
using UnityEngine;

// 씬의 설비를 원격지원용 3D 파일(.glb)로 뽑는다. glTFast는 실행 중에 FBX를 못 읽어서 GLB로 바꿔 서버에 올려 둔다.
//
// 쓰는 법
//  1. Hierarchy에서 설비 오브젝트를 선택한다(여러 개 가능).
//  2. Tools > MR > 설비 3D 파일 만들기 → 프로젝트 폴더의 ExportedModels에 "오브젝트이름.glb"가 생긴다.
//  3. 파일 이름을 영문으로 바꿔 서버의 uploads 폴더에 넣는다.
//  4. 설비의 EquipmentMarker "원격지원 3D 모델" 칸에 그 파일 이름을 적는다.
public static class EquipmentModelExporter
{
    const string OutputFolder = "ExportedModels";

    [MenuItem("Tools/MR/설비 3D 파일 만들기 (선택한 오브젝트)")]
    static async void ExportSelected()
    {
        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogError("[EquipmentModelExporter] Hierarchy에서 설비 오브젝트를 먼저 선택하세요.");
            return;
        }

        Directory.CreateDirectory(OutputFolder);
        foreach (var equipment in Selection.gameObjects)
        {
            string path = Path.GetFullPath(Path.Combine(OutputFolder, equipment.name + ".glb"));
            bool success = await Export(equipment, path);
            if (success) Debug.Log($"[EquipmentModelExporter] 완료: {path} ({new FileInfo(path).Length / 1024}KB)");
            else Debug.LogError($"[EquipmentModelExporter] 실패: {equipment.name}");
        }
    }

    // 보이는 메시만 임시 복사본에 모아 내보낸다 - 정보 패널(Canvas)과 바닥의 이동 지점 표시는 빠진다.
    public static async Task<bool> Export(GameObject equipment, string path)
    {
        var copy = new GameObject(equipment.name);
        try
        {
            foreach (var renderer in equipment.GetComponentsInChildren<MeshRenderer>())
            {
                if (!IsEquipmentMesh(renderer)) continue;

                var part = new GameObject(renderer.name);
                part.transform.SetPositionAndRotation(renderer.transform.position, renderer.transform.rotation);
                part.transform.localScale = renderer.transform.lossyScale;
                part.transform.SetParent(copy.transform, true);
                part.AddComponent<MeshFilter>().sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
            if (copy.transform.childCount == 0) return false;

            // Format을 정하지 않으면 확장자가 .glb여도 텍스트(Json)로 저장돼 실행 중에 읽지 못한다.
            var export = new GameObjectExport(new ExportSettings { Format = GltfFormat.Binary });
            export.AddScene(new[] { copy }, equipment.name);
            return await export.SaveToFileAndDispose(path);
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    static bool IsEquipmentMesh(MeshRenderer renderer)
    {
        var filter = renderer.GetComponent<MeshFilter>();
        return renderer.enabled && filter != null && filter.sharedMesh != null
            && renderer.GetComponentInParent<Canvas>() == null
            && !IsTeleportPoint(renderer.transform);
    }

    // 설비 앞 바닥의 이동 지점 표시("OO 공정공간이동 포인트")
    static bool IsTeleportPoint(Transform t)
    {
        for (; t != null; t = t.parent)
            if (t.name.Contains("공정공간이동 포인트")) return true;
        return false;
    }
}
