using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// 씬에 배치하지 않고 코드로 붙는 화면(알림, 작업 가이드, B버튼 메뉴 등)을 메인 씬이 열릴 때마다 만든다.
// 앱은 로그인 씬 → 메인 씬 순서로 열리고, 로그아웃하면 로그인 씬으로 돌아갔다가 메인 씬이 새로 열린다.
// 만든 오브젝트는 메인 씬에 속하므로 씬이 닫힐 때 함께 사라진다(DontDestroyOnLoad를 쓰지 않는다).
//
// 사용법: [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] 메서드에서 OnLoaded를 부른다.
public static class MrMainScene
{
    public const string LoginSceneName = "LoginScene";

    public static void OnLoaded(Action create)
    {
        SceneManager.sceneLoaded += (scene, mode) =>
        {
            // 에디터에서 이 씬을 열어 둔 채 Play하면 mode가 Single이 아닌 값(4)으로 온다. 그래서 Additive만 뺀다.
            if (mode != LoadSceneMode.Additive && scene.name != LoginSceneName) create();
        };
    }
}
