using UnityEngine;

namespace FallTower.Gameplay
{
    // 会话宿主：DontDestroyOnLoad，每帧驱动沙漏/休整计时（SessionFlow 的引擎侧手脚）。
    // 承载会话级 HUD（SessionHud/PlayerHud，Job9 正式版）；对局结束（回 Boot/Lobby 的加载钩子）时自毁。
    // 坠塔/胜利的回场已归 SessionHud 结算画面（按钮+超时兜底）。
    public sealed class SessionHost : MonoBehaviour
    {
        private void Awake()
        {
            SessionHud.Create(transform);   // 会话 HUD（沙漏/塔层/结算）
            PlayerHud.Create(transform);    // 玩家 HUD（四维环/武器栏/队伍栏，随玩家数据源自动重绑）
        }

        private void Update()
        {
            SessionFlow.Tick(Time.unscaledDeltaTime);
        }

        public void EndHost()
        {
            Destroy(gameObject); // Unity 延迟到帧末执行，回调栈内调用安全
        }
    }
}
