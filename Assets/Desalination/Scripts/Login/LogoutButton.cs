using UnityEngine;
using UnityEngine.SceneManagement;

// 메뉴 → 일반 설정 → 로그아웃. 서버에 로그아웃을 기록하고 세션을 지운 뒤 로그인 씬으로 돌아간다.
// 버튼의 OnClick에 OnLogout을 연결한다.
public class LogoutButton : MonoBehaviour
{
    bool working;

    public void OnLogout()
    {
        if (working) return;
        if (MrCallDockPanel.IsInCall)
        {
            SupportCallRequestAlert.Instance?.ShowMessage("로그아웃", "통화 중에는 로그아웃할 수 없습니다", "통화를 종료한 뒤 다시 눌러주세요.");
            return;
        }

        working = true;
        // 에디터에서 로그인 씬을 거치지 않고 메인 씬을 바로 실행하면 AuthApi가 없다.
        var api = AuthApi.Instance != null ? AuthApi.Instance : new GameObject("AuthApi").AddComponent<AuthApi>();
        api.Logout(() => SceneManager.LoadScene(MrMainScene.LoginSceneName));
    }
}
