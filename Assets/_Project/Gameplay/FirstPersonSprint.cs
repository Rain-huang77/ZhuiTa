using UnityEngine;

namespace FallTower.Gameplay
{
    // 第一人称疾跑（灰盒）：按住 LeftShift 在当前行进方向上追加位移提速（Minecraft 式疾跑）。
    // 既有代码冻结（DEVELOPMENT §3）：不改 FirstPersonController——基础速度仍由它结算，
    // 本类按 CharacterController 实际水平速度取行进方向（输入与 FPC 同轴无需重读），
    // 每帧追加 bonus*dt 位移；附带 FOV 增宽作为提速反馈（Minecraft 同款，0 可关）。
    // 蹲姿不疾跑（FirstPersonCrouch.IsCrouching）；背包/菜单态由"FPC 被停用"表达，同帧不响应。
    // [DefaultExecutionOrder(-90)]：晚于跳跃(-100)、早于 FPC(0)——isGrounded 判定链不受干扰。
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-90)]
    public class FirstPersonSprint : MonoBehaviour
    {
        [SerializeField] private float _bonusSpeed = 2f;     // 疾跑追加速度（基础5+2=7m/s，约1.4倍）
        [SerializeField] private float _sprintFovBoost = 8f;  // 疾跑时相机 FOV 增量（0=关闭反馈）
        [SerializeField] private float _fovBlendSpeed = 60f;  // FOV 过渡速度（度/秒，MoveTowards 限步防大帧跳变）

        private CharacterController _controller;
        private FirstPersonController _fps;
        private FirstPersonCrouch _crouch;
        private Camera _camera;
        private float _baseFov;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _fps = GetComponent<FirstPersonController>();
            _crouch = GetComponent<FirstPersonCrouch>();
            _camera = GetComponentInChildren<Camera>();
            if (_camera != null) _baseFov = _camera.fieldOfView;
        }

        private void Update()
        {
            if (_fps != null && !_fps.enabled)
            {
                BlendFov(false, Time.deltaTime); // 菜单态不疾跑，但 FOV 平滑回落
                return;
            }
            SprintStep(Input.GetKey(KeyCode.LeftShift), Time.deltaTime);
        }

        // 疾跑入口（按键路径与运行时验证共用同一通路）：在当前行进方向追加提速位移 + FOV 反馈
        public void SprintStep(bool sprintHeld, float dt)
        {
            bool crouching = _crouch != null && _crouch.IsCrouching;
            Vector3 v = _controller.velocity;
            v.y = 0f;
            float speed = v.magnitude;
            // 有实际位移才追加（原地不动时无疾跑可言）；速度近 0 时方向无意义
            bool sprinting = sprintHeld && !crouching && speed > 0.5f;
            if (sprinting && dt > 0f)
                _controller.Move(v / speed * (_bonusSpeed * dt));
            BlendFov(sprinting, dt);
        }

        private void BlendFov(bool sprinting, float dt)
        {
            if (_camera == null || _sprintFovBoost <= 0f) return;
            float target = sprinting ? _baseFov + _sprintFovBoost : _baseFov;
            _camera.fieldOfView = Mathf.MoveTowards(_camera.fieldOfView, target, _fovBlendSpeed * dt);
        }
    }
}
