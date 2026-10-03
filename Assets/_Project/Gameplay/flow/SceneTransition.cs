using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.Gameplay
{
    // 场景流：保留明确的进入门 ID；出口门留空时清除返回状态，
    // 让下一场景使用正面/默认出生点，而不是回到同一扇门。
    // 正式版由主机侧状态机 + MatchState 快照驱动（DEVELOPMENT §2.3/§2.4），届时替换本类。
    public static class SceneTransition
    {
        public static string LastDoorId { get; private set; }

        public static void LeaveThrough(string targetScene, string doorId)
        {
            // 空 doorId 表示从当前房间的前门离开，下一场景应使用默认/正面出生点。
            LastDoorId = string.IsNullOrEmpty(doorId) ? null : doorId;

            if (TowerTransitionUI.IsEscapeTarget(targetScene))
            {
                TowerTransitionUI.ShowEscape();
                return;
            }

            if (!string.IsNullOrEmpty(targetScene))
                TowerTransitionUI.LoadScene(targetScene);
        }
    }
}
