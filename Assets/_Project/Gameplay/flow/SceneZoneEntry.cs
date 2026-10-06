using UnityEngine;

namespace FallTower.Gameplay
{
    // 区域传送门（灰盒）：玩家（CharacterController）进入触发区后按 E 切换场景。
    // 既有代码冻结（DEVELOPMENT §3）：不改 SceneDoor；两个入口统一使用 E 键交互。
    // 正式版客户端只发"请求进入路径"意图、由主机验证后切换（DEVELOPMENT §2.1），本类届时替换。
    public class SceneZoneEntry : MonoBehaviour
    {
        [SerializeField] private string _targetScene = "Room";
        [SerializeField] private string _doorId = "";
        [SerializeField] private KeyCode _interactKey = KeyCode.E;
        [Tooltip("同一门上同时存在 SceneDoor 时，仅允许从门外侧进入。")]
        [SerializeField] private bool _onlyFromNegativeLocalZ = true;

        public string TargetScene { get => _targetScene; set => _targetScene = value; }

        private bool _playerInside;
        private bool _entered; // 防止场景加载延迟期间重复触发

        private void OnTriggerEnter(Collider other)
        {
            if (other is CharacterController && IsAllowedSide(other)) _playerInside = true;
        }

        private void OnTriggerExit(Collider other)
        {
            if (other is CharacterController)
            {
                _playerInside = false;
                _entered = false;
            }
        }

        private void Update()
        {
            if (_entered || !_playerInside || !Input.GetKeyDown(_interactKey)) return;
            _entered = true;
            Enter();
        }

        // 进入入口：触发路径与运行时验证共用同一通路，避免测试旁路真实代码
        public void Enter()
        {
            SceneTransition.LeaveThrough(_targetScene, _doorId);
        }

        private bool IsAllowedSide(Collider other)
        {
            if (!_onlyFromNegativeLocalZ) return true;
            return transform.InverseTransformPoint(other.bounds.center).z <= 0f;
        }
    }
}
