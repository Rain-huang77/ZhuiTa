using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.Gameplay
{
    // 占位场景流：静态门 ID 跨场景传递，供出生点选择"回到来时的门"。
    // 正式版由主机侧状态机 + MatchState 快照驱动（DEVELOPMENT §2.3/§2.4），届时替换本类。
    public static class SceneTransition
    {
        public static string LastDoorId { get; private set; }

        public static void LeaveThrough(string targetScene, string doorId)
        {
            // doorId 为空 = 出口门：保持上次记录，实现"从哪扇门进就回哪扇门"
            if (!string.IsNullOrEmpty(doorId)) LastDoorId = doorId;
            if (!string.IsNullOrEmpty(targetScene)) SceneManager.LoadScene(targetScene);
        }
    }
}
