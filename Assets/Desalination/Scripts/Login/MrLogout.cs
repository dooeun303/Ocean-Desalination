using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 메뉴 → 일반 설정 → 로그아웃 (기능 정의서 LG_02).
// 씬: 일반 설정의 '로그아웃' 버튼이 확인 창(알림영역/로그아웃확인)을 켜고, 그 창의 '예'를 여기서 연결한다.
// '예' → POST /api/auth/logout(login_hist.logout_dt 기록, 실패해도 로컬 세션은 지움) → 로그인 씬으로.
// MR 씬이 열릴 때마다 스스로 붙는다(MrMenuButton과 같은 방식).
public class MrLogout : MonoBehaviour
{
    const string RootName = "알림영역";
    const string ConfirmPath = "로그아웃확인";
    const string YesPath = "로그아웃확인/Image/buttons (1)/예";
    public const string LoginSceneName = "LoginScene";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // 알림영역은 씬 맨 위가 아니라 XR Origin 프리팹 안의 Main Camera 밑에 붙어 있다 - 씬 전체에서 이름으로 찾는다.
        Transform root = null;
        foreach (var go in scene.GetRootGameObjects())
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name == RootName && t.Find(YesPath) != null) { root = t; break; }
            if (root != null) break;
        }
        var yes = root != null ? root.Find(YesPath)?.GetComponent<Button>() : null;
        if (yes == null) return; // 로그아웃 확인 창이 없는 씬(로그인 씬 등)

        var self = new GameObject("[MrLogout]").AddComponent<MrLogout>();
        self.confirm = root.Find(ConfirmPath).gameObject;
        yes.onClick.AddListener(self.Logout);
    }

    GameObject confirm;
    bool busy;

    public void Logout()
    {
        if (busy) return;
        busy = true;
        if (confirm != null) confirm.SetActive(false);

        // 에디터에서 MR 씬을 바로 Play하면 로그인 씬의 AuthApi가 없다 - 로컬 세션만 지우고 넘어간다.
        if (AuthApi.Instance == null)
        {
            AuthSession.Clear();
            GoToLogin();
            return;
        }
        AuthApi.Instance.Logout(GoToLogin);
    }

    static void GoToLogin()
    {
        Debug.Log("[MrLogout] 로그아웃 → " + LoginSceneName);
        SceneManager.LoadScene(LoginSceneName);
    }
}
