using UnityEngine;

namespace FallTower.Gameplay
{
    // 会话宿主：DontDestroyOnLoad，每帧驱动沙漏/休整计时（SessionFlow 的引擎侧手脚），
    // 并承载坠塔后的回场协程。对局结束（回 Boot/Lobby 的加载钩子）时自毁。
    public sealed class SessionHost : MonoBehaviour
    {
        private bool _collapseReturnStarted;

        private void Awake()
        {
            SessionHud.Create(transform); // 会话 HUD 随宿主跨场景存活（Job9 出正式版）
        }

        private void Update()
        {
            SessionFlow.Tick(Time.unscaledDeltaTime);
        }

        // 坠塔演出停留后回主菜单；EndMatch 由 Boot 场景加载钩子执行（不能在本协程内自毁）
        public void BeginCollapseReturn()
        {
            if (_collapseReturnStarted) return;
            _collapseReturnStarted = true;
            StartCoroutine(CollapseReturn());
        }

        private System.Collections.IEnumerator CollapseReturn()
        {
            yield return new WaitForSeconds(6f); // 坠塔演出停留（§1.6 简化版）
            Debug.Log("[Session] 坠塔回场：返回主菜单");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Boot");
        }

        public void EndHost()
        {
            Destroy(gameObject); // Unity 延迟到帧末执行，回调栈内调用安全
        }
    }
}
