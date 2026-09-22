using UnityEngine;

namespace FallTower.Gameplay
{
    // 第一人称下蹲（灰盒）：按住 LeftCtrl 蹲、松开站起；站起前检查头顶空间，低矮处不放站（防钻缝卡死）。
    // 既有代码冻结（DEVELOPMENT §3）：蹲姿只缩 CharacterController + 平滑降相机枢轴，
    // 移动速度仍由 FPC 决定（冻结类不可调，正式角色控制器接入时一并处理蹲行减速）。
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonCrouch : MonoBehaviour
    {
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private float _crouchHeight = 1.0f;    // 蹲姿碰撞高度
        [SerializeField] private float _crouchCameraY = 0.85f;  // 蹲姿相机枢轴高度
        [SerializeField] private float _cameraBlendSpeed = 6f;  // 起/蹲相机过渡速度（米/秒）

        private CharacterController _controller;
        private FirstPersonController _fps;
        private ProceduralPlayerBody _body; // 占位身体同步蹲姿（否则蹲姿相机钻进躯干网格）
        private Collider[] _selfColliders;
        private readonly Collider[] _overlapBuffer = new Collider[8];
        private float _standHeight;
        private float _standCenterY;
        private float _standCameraY;
        private bool _crouching;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _fps = GetComponent<FirstPersonController>();
            _body = GetComponent<ProceduralPlayerBody>();
            _selfColliders = GetComponentsInChildren<Collider>(true);
            _standHeight = _controller.height;
            _standCenterY = _controller.center.y;
            if (_cameraPivot != null) _standCameraY = _cameraPivot.localPosition.y;
        }

        private void Update()
        {
            // 背包/菜单态由"FPC 被停用"表达，此时不处理下蹲（与跳跃同一约束）
            if (_fps != null && !_fps.enabled) return;

            bool wants = Input.GetKey(KeyCode.LeftControl);
            if (wants != _crouching)
            {
                if (wants) SetCrouch(true);
                else if (CanStandUp()) SetCrouch(false);
            }

            if (_cameraPivot == null) return;
            // 相机高度平滑过渡；MoveTowards 每帧限步长，编辑器卡顿时不会一帧跳完
            float targetY = _crouching ? _crouchCameraY : _standCameraY;
            Vector3 lp = _cameraPivot.localPosition;
            if (!Mathf.Approximately(lp.y, targetY))
            {
                lp.y = Mathf.MoveTowards(lp.y, targetY, _cameraBlendSpeed * Time.deltaTime);
                _cameraPivot.localPosition = lp;
            }
        }

        public bool IsCrouching => _crouching;

        // 下蹲入口（按键路径与运行时验证共用同一通路）：蹲/站都保持"胶囊底缘贴当前脚底"（center.y=height/2）
        public void SetCrouch(bool crouch)
        {
            if (_crouching == crouch) return;
            _crouching = crouch;
            float h = crouch ? _crouchHeight : _standHeight;
            _controller.height = h;
            _controller.center = new Vector3(0f, h * 0.5f, 0f);
            if (_body != null) _body.SetVisualCrouch(crouch);
        }

        // 头顶空间：以站立胶囊做重叠检测，命中自身以外的实体碰撞体则不许站（触发器忽略，拾取区不挡起身）
        private bool CanStandUp()
        {
            Vector3 root = transform.position;
            float radius = _controller.radius;
            Vector3 p1 = root + new Vector3(0f, _standCenterY - _standHeight * 0.5f + radius, 0f);
            Vector3 p2 = root + new Vector3(0f, _standCenterY + _standHeight * 0.5f - radius, 0f);
            int n = Physics.OverlapCapsuleNonAlloc(p1, p2, radius, _overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = _overlapBuffer[i];
                if (c == null || c == _controller) continue;
                bool self = false;
                for (int j = 0; j < _selfColliders.Length; j++)
                    if (_selfColliders[j] == c) { self = true; break; }
                if (!self) return false;
            }
            return true;
        }
    }
}
