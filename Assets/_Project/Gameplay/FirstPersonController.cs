using UnityEngine;

namespace FallTower.Gameplay
{
    // 第一人称占位控制器：旧 Input Manager + CharacterController（DEVELOPMENT §0 输入选型）。
    // 灰盒验证用；正式角色控制（翻滚/攻击/交互）就绪后整体替换此类。
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [SerializeField] private float _moveSpeed = 5f;
        [SerializeField] private float _gravity = -20f;
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private float _lookSensitivity = 2f;
        [SerializeField] private float _pitchClamp = 88f;
        [SerializeField] private bool _lockCursorOnStart = true;

        private CharacterController _controller;
        private float _yaw;
        private float _pitch;
        private float _verticalVelocity;

        public Transform CameraPivot => _cameraPivot;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _yaw = transform.eulerAngles.y;
        }

        private void Start()
        {
            LockCursor(true);
        }

        private void Update()
        {
            // Esc 释放鼠标便于编辑器调试，左键重新锁定
            if (Input.GetKeyDown(KeyCode.Escape)) LockCursor(false);
            if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) LockCursor(true);

            ApplyMovement(
                new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")),
                new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")),
                Time.deltaTime);
        }

        // 移动+视角的纯逻辑入口：Update 输入与运行时验证共用同一通路，避免测试旁路真实代码
        public void ApplyMovement(Vector2 moveInput, Vector2 lookInput, float deltaTime)
        {
            _yaw += lookInput.x * _lookSensitivity;
            _pitch = Mathf.Clamp(_pitch - lookInput.y * _lookSensitivity, -_pitchClamp, _pitchClamp);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (_cameraPivot != null) _cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);

            Vector3 move = transform.right * moveInput.x + transform.forward * moveInput.y;
            if (move.sqrMagnitude > 1f) move.Normalize();

            if (_controller.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            _verticalVelocity += _gravity * deltaTime;

            Vector3 velocity = move * _moveSpeed;
            velocity.y = _verticalVelocity;
            _controller.Move(velocity * deltaTime);
        }

        private void LockCursor(bool locked)
        {
            if (!_lockCursorOnStart) return;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (_lockCursorOnStart) LockCursor(hasFocus);
        }
    }
}
