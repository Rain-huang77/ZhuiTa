using UnityEngine;

namespace FallTower.Gameplay
{
    // 第一人称空格跳跃（灰盒）：既有代码冻结（DEVELOPMENT §3），不改 FirstPersonController，
    // 以兄弟组件追加"全飞行段垂直通道"——FPC 每帧照常按其内部重力（-20、触地钳 -2）结算并 Move，
    // 本类在同帧追加一段反向位移，使"通道 + FPC 自重"的合成速度等于设计的跳跃抛物线。
    // 关键教训（2026-09-22 实测）：FPC 的内部速度在上升段持续下坠（顶点时已累计到 -8.93m/s），
    // 若通道只在上升段供能、顶点切断，玩家会瞬间继承这个速度垂直砸落（下落 0.32s，远快于设计）——
    // 通道必须持续到落地，下降段速度按 冲量+削减量×时间 递增，净下落重力才真正降为 20-削减值。
    // [DefaultExecutionOrder(-100)] 必须先于 FPC 的 Update：isGrounded 反映"最近一次 Move"，
    // 若本类位移排在 FPC 之后，落地帧 FPC 的触地结果会被本类的上冲 Move 覆盖，落地检测永假（悬空卡死）。
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-100)]
    public class FirstPersonJump : MonoBehaviour
    {
        [SerializeField] private float _jumpHeight = 1.2f;              // 目标净跳高（米），按手感在 Inspector 调
        [SerializeField] private float _descentGravityReduction = 10f;  // 下落重力削减：净下落重力=20-该值，越大下落越飘（0=不缓冲）

        private CharacterController _controller;
        private FirstPersonController _fps;
        private bool _airborne;          // 本次离地由跳跃触发（决定通道的加速段）
        private bool _liftedOff;         // 通道已供能（区分"待起飞"与"飞行后落地"：Jump() 可在帧间被外部调用，
                                         // 若只用 isGrounded 判落地，起跳当帧会被站立残留的接地标志误杀）
        private float _ungroundedTime;    // 离地累计时长：镜像 FPC 内部速度的积分变量
        private float _jumpSpeed;        // 上升段通道速度（恒定冲量）
        private float _channelDuration;  // 上升段时长 = 顶点时刻

        // 与 FirstPersonController._gravity / 触地钳制一致的镜像常量（冻结类不可读，调 FPC 重力需同步此处）
        private const float Gravity = 20f;
        private const float GroundedClamp = 2f;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _fps = GetComponent<FirstPersonController>();
        }

        private void Update()
        {
            // 背包/菜单态由"FPC 被停用"表达（InventoryPanel.Open/Close 控制）：不推进任何跳跃状态，
            // FPC 自身也停摆，双方时间冻结，恢复后抛物线无缝续上
            if (_fps != null && !_fps.enabled) return;

            // 落地判定：isGrounded 反映上一帧 FPC 重力 Move 的结果。
            // 只有"通道供能过的飞行"（_liftedOff）才在此落地收尾——起跳可发生在 Update 外部
            //（公共入口 Jump() 供运行时验证调用），起身首帧 isGrounded 仍是站立的旧值，不能误杀
            bool groundedNow = _controller.isGrounded;
            if (groundedNow && _liftedOff)
            {
                _airborne = false;
                _liftedOff = false;
                _ungroundedTime = 0f;
            }
            if (groundedNow && !_airborne) _ungroundedTime = 0f; // 站稳维护：离地积分器归零

            if (!_airborne && groundedNow && Input.GetKeyDown(KeyCode.Space))
                Jump();

            if (groundedNow && !_airborne) return; // 真站稳且未起跳：无事可做

            // 空中（含起跳当帧）：推进离地时间并按相位供能
            _ungroundedTime += Time.deltaTime;
            _liftedOff = true;

            // FPC 内部速度镜像：触地钳 -2 后按 -20/s 累积（其 Move 被阻挡也照常累积，估计恒成立）
            float vvEst = -GroundedClamp - Gravity * _ungroundedTime;
            float channelSpeed;
            if (_airborne)
            {
                // 跳跃：上升段恒定冲量；顶点后按削减量抬升通道速度，合成净下落重力 = 20-削减值
                channelSpeed = _ungroundedTime < _channelDuration
                    ? _jumpSpeed
                    : _jumpSpeed + _descentGravityReduction * (_ungroundedTime - _channelDuration);
            }
            else
            {
                // 走下台阶/边缘跌落/出生落点：保留 FPC 触地下压（-2）作为初速、只抵消超出部分的重力，
                // 净下落 = -2-(20-削减)t。不额外贴 +2 反向抵消——否则净位移≈0，CC 永远触不到地面（悬空卡死）
                channelSpeed = _descentGravityReduction * _ungroundedTime;
            }
            _controller.Move(Vector3.up * (channelSpeed * Time.deltaTime));
        }

        // 跳跃入口：按键路径与运行时验证共用同一通路，避免测试旁路真实代码（与 FPC.ApplyMovement 同一约定）
        public void Jump()
        {
            if (_airborne || _fps == null || !_fps.enabled || !_controller.isGrounded) return;
            _jumpSpeed = Mathf.Sqrt(2f * Gravity * _jumpHeight) + GroundedClamp; // +2 抵消 FPC 触地钳的 -2m/s
            _channelDuration = (_jumpSpeed - GroundedClamp) / Gravity;          // 净速度归零时刻 = 顶点
            _ungroundedTime = 0f;
            _airborne = true;
        }
    }
}
