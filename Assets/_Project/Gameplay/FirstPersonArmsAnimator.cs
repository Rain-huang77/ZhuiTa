using UnityEngine;

namespace FallTower.Gameplay
{
    // 第一人称手模的程序化摆动：手模是静态烘焙网格（引擎蒙皮渲染不可信，2026-10-13 改静态方案），
    // 走/跑/跳的"手部动画"用经典 FPS bob 实现——按真实移动速度驱动手模节点的位置/旋转偏移。
    // 速度采样沿用 FirstPersonBodyAnimatorDriver 的位置差分口径（CC.velocity 只反映最近一次 Move，
    // 疾跑是 FPC+Sprint 两次 Move 叠加，差分才是合成速度）。挂在 FPV_Arms 节点上：
    // 远端玩家的该节点被 FirstPersonArmsVisibility 停用，本组件随之休眠，天然只属于本机。
    [DefaultExecutionOrder(150)] // 晚于身体驱动(100)与 FPC/Sprint 的移动结算
    public class FirstPersonArmsAnimator : MonoBehaviour
    {
        [SerializeField] private float _walkAmpY = 0.011f;        // 走路每步竖直下压幅度(米)
        [SerializeField] private float _walkAmpX = 0.006f;       // 走路左右摆动幅度(米)
        [SerializeField] private float _walkRollDeg = 1.3f;      // 走路侧倾角(度)
        [SerializeField] private float _stepRatePerMeter = 2.0f; // 步相位推进(弧度/米)：3m/s≈1.9步/秒
        [SerializeField] private float _runSpeedThreshold = 3.6f; // 走/跑分档(走3 疾跑4.5)
        [SerializeField] private float _runBlendWidth = 0.9f;   // 跑步渐进带宽(3.6~4.5m/s)
        [SerializeField] private float _runScale = 1.9f;        // 疾跑幅度倍率
        [SerializeField] private float _runLeanDeg = 2.5f;      // 疾跑整体前倾(度)
        [SerializeField] private float _idleAmpY = 0.0016f;     // 静息呼吸幅度(米)
        [SerializeField] private float _idleFreq = 1.1f;        // 呼吸频率(次/秒)
        [SerializeField] private float _crouchScale = 0.6f;     // 蹲姿摆幅倍率
        [SerializeField] private float _airborneDropY = 0.03f;  // 滞空手下沉(米)
        [SerializeField] private float _airbornePitchDeg = 5f;   // 滞空手前倾(度)
        [SerializeField] private float _airborneDelay = 0.08f;   // 离地判定缓冲(同身体驱动)
        [SerializeField] private float _smoothRate = 12f;        // 状态切换阻尼(1/秒)
        [SerializeField] private float _speedSmoothRate = 8f;    // 测速平滑(1/秒):差分÷本帧dt对帧时长抖动极敏感,连续幅度系数必须滤噪
        [SerializeField] private float _swingDeg = 12f;           // 摆臂角度(度):以肘为轴的上下弧摆,左右反相
        [SerializeField] private Vector3 _elbowL = new Vector3(-0.125f, -0.28f, 0.21f); // 左肘枢轴(左臂网格节点局部)
        [SerializeField] private Vector3 _elbowR = new Vector3(0.125f, -0.27f, 0.21f);  // 右肘枢轴(右臂网格节点局部)

        private CharacterController _controller;
        private FirstPersonController _fps;
        private FirstPersonCrouch _crouch;
        private Vector3 _basePos;
        private Quaternion _baseRot;
        private Vector3 _lastPos;
        private bool _hasLastPos;
        private float _phase;
        private float _airborneTimer;
        private float _moveBlend;
        private float _runBlend;
        private float _airBlend;
        private float _crouchMul = 1f;
        private float _speedSmoothed;
        private Transform _leftArm;
        private Transform _rightArm;
        private Vector3 _leftBasePos;
        private Vector3 _rightBasePos;

        private void Awake()
        {
            _controller = GetComponentInParent<CharacterController>();
            _fps = GetComponentInParent<FirstPersonController>();
            _crouch = GetComponentInParent<FirstPersonCrouch>();
            _basePos = transform.localPosition;
            _baseRot = transform.localRotation;
            _leftArm = transform.Find("FPV_Arms_L");
            _rightArm = transform.Find("FPV_Arms_R");
            if (_leftArm != null) _leftBasePos = _leftArm.localPosition;
            if (_rightArm != null) _rightBasePos = _rightArm.localPosition;
        }

        private void Update()
        {
            // 速度=位置差分(口径同 FirstPersonBodyAnimatorDriver;单帧>1m 视为传送不计)
            float speed = 0f;
            bool inputActive = _fps == null || _fps.enabled;
            Vector3 pos = _controller != null ? _controller.transform.position : transform.position;
            if (inputActive && _hasLastPos)
            {
                var delta = pos - _lastPos;
                delta.y = 0f;
                if (delta.magnitude < 1f)
                    speed = delta.magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            }
            _lastPos = pos;
            _hasLastPos = inputActive;

            // 滞空缓冲:isGrounded 是"最近一次 Move"旧值(FirstPersonJump 实测教训)
            if (inputActive && _controller != null && !_controller.isGrounded)
                _airborneTimer += Time.deltaTime;
            else
                _airborneTimer = 0f;
            bool airborne = _airborneTimer > _airborneDelay;

            // 本机帧率波动大、单帧可超 300ms——钳制推进量防大帧跳变
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // 测速平滑:差分÷本帧dt对帧时长抖动极敏感(高帧率下瞬时测速可±30%),
            // 而幅度系数是连续量,噪声会直接进画面(2026-10-13 实测:未平滑时走路幅度虚高15%)
            _speedSmoothed = Mathf.Lerp(_speedSmoothed, speed, 1f - Mathf.Exp(-_speedSmoothRate * dt));

            // 只平滑"强度/状态混合",不平滑摆动本身:摆动若过低通,频率越高衰减越狠
            float k = 1f - Mathf.Exp(-_smoothRate * dt);
            float moveBlendT = _speedSmoothed > 0.1f && !airborne ? 1f : 0f;
            float runBlendT = Mathf.Clamp01((_speedSmoothed - _runSpeedThreshold) / Mathf.Max(_runBlendWidth, 0.01f));
            _moveBlend = Mathf.Lerp(_moveBlend, moveBlendT, k);
            _runBlend = Mathf.Lerp(_runBlend, runBlendT, k);
            _airBlend = Mathf.Lerp(_airBlend, airborne ? 1f : 0f, k);
            float crouchT = _crouch != null && _crouch.IsCrouching ? _crouchScale : 1f;
            _crouchMul = Mathf.Lerp(_crouchMul, crouchT, k);

            // 摆动按全幅直算:步相位随路程推进,停步即停摆、变速平滑,与画面脚步天然同步
            _phase += _speedSmoothed * _stepRatePerMeter * dt;
            float sway = Mathf.Sin(_phase);                 // 横摆:两步一个来回
            float dip = -Mathf.Abs(Mathf.Sin(_phase));      // 下压:每步一次,双频于横摆
            float scale = Mathf.Lerp(1f, _runScale, _runBlend) * _crouchMul;
            var movePos = new Vector3(sway * _walkAmpX * scale, dip * _walkAmpY * scale, 0f);
            var moveRot = Quaternion.Euler(-_runBlend * _runLeanDeg, 0f, sway * _walkRollDeg * scale);

            float t = Time.time * _idleFreq;
            var idlePos = new Vector3(0f, Mathf.Sin(t) * _idleAmpY, 0f);
            var idleRot = Quaternion.Euler(Mathf.Sin(t) * 0.6f, 0f, 0f);

            var finalPos = Vector3.Lerp(idlePos, movePos, _moveBlend) + new Vector3(0f, -_airborneDropY * _airBlend, 0f);
            var finalRot = Quaternion.Slerp(idleRot, moveRot, _moveBlend) * Quaternion.Euler(_airbornePitchDeg * _airBlend, 0f, 0f);
            transform.localPosition = _basePos + finalPos;
            transform.localRotation = _baseRot * finalRot;

            // 摆臂=以肘为轴心的上下弧摆(2026-10-13 用户修正:非整体前后平移):
            // 前摆的手沿小臂弧线上抬,后摆下落,左右反相、与步频同源——像真人走路时小臂绕肘交替摆动。
            if (_leftArm != null && _rightArm != null)
            {
                float swingAmp = _moveBlend * scale;
                SwingAround(_leftArm, _leftBasePos, _elbowL, _swingDeg * sway * swingAmp);
                SwingAround(_rightArm, _rightBasePos, _elbowR, -_swingDeg * sway * swingAmp);
            }
        }

        // 绕节点局部枢轴旋转网格:localPosition 做平移补偿使枢轴点世界位置保持不动
        private static void SwingAround(Transform arm, Vector3 basePos, Vector3 pivotLocal, float deg)
        {
            if (Mathf.Approximately(deg, 0f))
            {
                arm.localPosition = basePos;
                arm.localRotation = Quaternion.identity;
                return;
            }
            var rot = Quaternion.AngleAxis(deg, Vector3.right); // 绕相机右轴:手在垂直面内上下弧摆
            arm.localRotation = rot;
            arm.localPosition = basePos + pivotLocal - rot * pivotLocal;
        }
    }
}
