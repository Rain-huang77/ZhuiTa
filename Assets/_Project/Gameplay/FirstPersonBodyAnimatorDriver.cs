using UnityEngine;

namespace FallTower.Gameplay
{
    // 正式角色模型（bluehood）的身体动画驱动：把 CharacterController 的移动/蹲/跳状态
    // 翻译成 BluehoodBodyController 的 Animator 参数（SpeedXZ/Crouch/Airborne）。
    // 既有脚本冻结（DEVELOPMENT §3）：不改 FirstPersonController/FirstPersonCrouch——
    // 只读 CC.velocity / isGrounded 与 FirstPersonCrouch.IsCrouching 公共属性，本类纯表现层，
    // 与 ProceduralPlayerBody 的"读 CC 速度驱动身体"同一模式。
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonBodyAnimatorDriver : MonoBehaviour
    {
        [SerializeField] private Animator _bodyAnimator;      // 身体模型上的 Animator（Inspector 接线；未接时自动向后代表现层找）
        [SerializeField] private float _airborneDelay = 0.08f; // 离地判定缓冲：走台阶边缘/贴地抖动不闪跳姿

        private CharacterController _controller;
        private FirstPersonController _fps;
        private FirstPersonCrouch _crouch;
        private float _airborneTimer;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _fps = GetComponent<FirstPersonController>();
            _crouch = GetComponent<FirstPersonCrouch>();
            if (_bodyAnimator == null) _bodyAnimator = GetComponentInChildren<Animator>();
        }

        private void Update()
        {
            if (_bodyAnimator == null) return; // 模型未接入/被移除时的异常防御

            // 背包/菜单态由"FPC 被停用"表达（同 FirstPersonSprint 约束）：
            // CC.velocity 停止 Move 后保留旧值，人已静止但速度读数不归零，须按输入态清零
            bool inputActive = _fps == null || _fps.enabled;
            Vector3 v = _controller != null ? _controller.velocity : Vector3.zero;
            float speed = inputActive ? new Vector3(v.x, 0f, v.z).magnitude : 0f;

            // 离地缓冲：isGrounded 反映"最近一次 Move"（FirstPersonJump 实测教训），
            // 台阶边缘单帧未接地不应立刻切跳姿
            if (inputActive && _controller != null && !_controller.isGrounded)
                _airborneTimer += Time.deltaTime;
            else
                _airborneTimer = 0f;

            _bodyAnimator.SetFloat("SpeedXZ", speed);
            _bodyAnimator.SetBool("Crouch", inputActive && _crouch != null && _crouch.IsCrouching);
            _bodyAnimator.SetBool("Airborne", _airborneTimer > _airborneDelay);
        }
    }
}
