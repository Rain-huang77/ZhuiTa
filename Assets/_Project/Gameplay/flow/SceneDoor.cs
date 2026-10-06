using UnityEngine;

namespace FallTower.Gameplay
{
    // 占位场景门：玩家（CharacterController）进入触发区后按 E 切换场景。
    // 正式版客户端只发"请求进入路径"意图，由主机验证后切换（DEVELOPMENT §2.1）。
    public class SceneDoor : MonoBehaviour
    {
        [SerializeField] private string _targetScene = "Game";
        [SerializeField] private string _doorId = "";
        [SerializeField] private KeyCode _interactKey = KeyCode.E;
        [Tooltip("同一门上同时存在 SceneZoneEntry 时，仅允许从门内侧离开。")]
        [SerializeField] private bool _onlyFromPositiveLocalZ = true;

        private bool _playerInside;

        private void OnTriggerEnter(Collider other)
        {
            if (other is CharacterController && IsAllowedSide(other)) _playerInside = true;
        }

        private void OnTriggerExit(Collider other)
        {
            if (other is CharacterController) _playerInside = false;
        }

        private void Update()
        {
            if (_playerInside && Input.GetKeyDown(_interactKey)) Interact();
        }

        // 交互入口：按键路径与运行时验证共用同一通路，避免测试旁路真实代码
        public void Interact()
        {
            SceneTransition.LeaveThrough(_targetScene, _doorId);
        }

        private bool IsAllowedSide(Collider other)
        {
            if (!_onlyFromPositiveLocalZ) return true;
            return transform.InverseTransformPoint(other.bounds.center).z >= 0f;
        }
    }
}
