using UnityEngine;

namespace FallTower.Gameplay
{
    // 正式角色模型（ArmoredMan）的身体动画驱动：把 CharacterController 的移动/蹲/跳状态
    // 翻译成 ArmoredManBodyController 的 Animator 参数（SpeedXZ/MoveBack/Crouch/Airborne）。
    // 既有脚本冻结（DEVELOPMENT §3）：不改 FirstPersonController/FirstPersonCrouch——
    // 只读位置差分与 FirstPersonCrouch.IsCrouching 公共属性，本类纯表现层。
    // 蹲姿表现由 ArmoredManBodyController 的蹲姿剪辑负责（2026-10-11 真实蹲姿动画上线，
    // 替代旧版“蹲下整体 Y 缩放 0.5”的临时 hack——动画压身+缩放会双重压缩）。
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(100)] // 晚于 FPC/Sprint 的同帧 Move：速度按位置差分计算，采样点必须在两者之后
    public class FirstPersonBodyAnimatorDriver : MonoBehaviour
    {
        [SerializeField] private Animator _bodyAnimator;      // 身体模型上的 Animator（Inspector 接线；未接时自动向后代表现层找）
        [SerializeField] private float _airborneDelay = 0.08f; // 离地判定缓冲：走台阶边缘/贴地抖动不闪跳姿

        private CharacterController _controller;
        private FirstPersonController _fps;
        private FirstPersonCrouch _crouch;
        private PlayerAttributesBody _attributes; // 死亡事件源（只订阅公共事件，不改冻结代码）
        private float _airborneTimer;
        private Vector3 _lastPos;
        private bool _hasLastPos;                 // 速度位置差分基准（含传送守卫）

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _fps = GetComponent<FirstPersonController>();
            _crouch = GetComponent<FirstPersonCrouch>();
            _attributes = GetComponent<PlayerAttributesBody>();
            if (_bodyAnimator == null) _bodyAnimator = GetComponentInChildren<Animator>();
            if (_attributes != null) _attributes.Died += OnDied;
        }

        private void OnDestroy()
        {
            if (_attributes != null) _attributes.Died -= OnDied;
        }

        // 死亡表现：PlayerAttributesBody.Died 公共事件 -> Death 终态（Dying Backwards）
        private void OnDied()
        {
            if (_bodyAnimator != null) _bodyAnimator.SetTrigger("Death");
        }

        private void Update()
        {
            if (_bodyAnimator == null) return; // 模型未接入/被移除时的异常防御

            // 背包/菜单态由"FPC 被停用"表达（同 FirstPersonSprint 约束），停用期间差分基准作废
            bool inputActive = _fps == null || _fps.enabled;

            // 速度取位置差分（2026-10-10 修正）：CC.velocity 只反映"最近一次 Move"，而疾跑是
            // FPC(基础 3m/s)+Sprint(追加 1.5m/s)两次 Move 叠加——疾跑时最后一次 Move 只剩追加段，
            // 直接读会把 4.5m/s 读成 1.5m/s，Jog 阈值永远够不着。本组件执行顺序晚于两者，
            // 位置差分即真实合成速度。保留水平速度向量并换算到本地空间，判定倒走（MoveBack）。
            float speed = 0f;
            float forwardZ = 0f;
            Vector3 pos = transform.position;
            if (inputActive && _hasLastPos)
            {
                var delta = pos - _lastPos;
                delta.y = 0f;
                if (delta.magnitude < 1f) // 单帧超 1 米视为传送/换层出生，本帧不计速度
                {
                    float dt = Mathf.Max(Time.deltaTime, 0.0001f);
                    var vel = delta / dt;
                    speed = vel.magnitude;
                    forwardZ = transform.InverseTransformDirection(vel).z;
                }
            }
            _lastPos = pos;
            _hasLastPos = inputActive;

            // 离地缓冲：isGrounded 反映"最近一次 Move"（FirstPersonJump 实测教训），
            // 台阶边缘单帧未接地不应立刻切跳姿
            if (inputActive && _controller != null && !_controller.isGrounded)
                _airborneTimer += Time.deltaTime;
            else
                _airborneTimer = 0f;

            _bodyAnimator.SetFloat("SpeedXZ", speed);
            // 倒走判定：本地 -Z 速度分量（W=+Z / S=-Z；纯侧移 Z 趋近 0 不误判为倒走）
            _bodyAnimator.SetBool("MoveBack", inputActive && speed > 0.1f && forwardZ < -0.1f);
            _bodyAnimator.SetBool("Crouch", inputActive && _crouch != null && _crouch.IsCrouching);
            _bodyAnimator.SetBool("Airborne", _airborneTimer > _airborneDelay);
        }
    }
}
