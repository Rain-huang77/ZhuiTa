using UnityEngine;

namespace FallTower.Gameplay
{
    // 区域传送门（灰盒）：玩家（CharacterController）触碰触发区即切换场景，无需按键。
    // 既有代码冻结（DEVELOPMENT §3）：不改 SceneDoor（其 E 键交互保留作备用通路）；
    // 正式版客户端只发"请求进入路径"意图、由主机验证后切换（DEVELOPMENT §2.1），本类届时替换。
    public class SceneZoneEntry : MonoBehaviour
    {
        [SerializeField] private string _targetScene = "Room";
        [SerializeField] private string _doorId = "";

        private bool _entered; // 防止场景加载延迟期间重复触发

        private void OnTriggerEnter(Collider other)
        {
            if (_entered || !(other is CharacterController)) return;
            _entered = true;
            Enter();
        }

        private void OnTriggerExit(Collider other)
        {
            // 加载失败（配置错误等）时允许玩家离开再进重试
            if (other is CharacterController) _entered = false;
        }

        // 进入入口：触发路径与运行时验证共用同一通路，避免测试旁路真实代码
        public void Enter()
        {
            SceneTransition.LeaveThrough(_targetScene, _doorId);
        }
    }
}
