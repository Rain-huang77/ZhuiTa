using UnityEngine;

namespace FallTower.Gameplay
{
    // 第一人称姿势控制（挂在与 Animator 同物体上，即 BodyModel）。
    // 2026-10-13 终版方案(用户要求「站立=站立动作且零晃动」):
    // ① 站立时每帧把 Locomotion 状态钉回第0帧——动画器求值的永远是同一帧姿势=完全静止
    //    (呼吸/晃动的根治:之前所有「IK 骨骼覆盖」方案都残留 9~23mm 呼吸摆动,判决实验证实
    //     晃动 100% 来自动画求值本身——动画器关=0.0mm,开=22.5mm);
    // ② 站立姿势=Idle(自然站立)剪辑的第0帧,真人剪辑姿势无重映射问题;
    // ③ 头骨在 OnAnimatorIK 里世界系锁定到相机朝向(低头/抬头跟随视角,动画求值内改骨蒙皮才跟);
    // ④ 蹲/跳/走不冻结,状态机正常播放;Death 状态不冻结(死亡演出不被打断)。
    public class FirstPersonPoseLockIK : MonoBehaviour
    {
        public float PitchDegrees { get; set; } // 由相机桥每帧写入(已钳制的最终俯仰角)

        private Animator _animator;
        private Transform _root;
        private int _locomotionHash;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _root = transform.root;
            _locomotionHash = Animator.StringToHash("Locomotion");
        }

        private void Update()
        {
            if (_animator == null) return;
            // 站立判定:无速度、未蹲、未跳,且当前就在 Locomotion 状态(死亡/其他状态不冻结)
            if (_animator.GetFloat("SpeedXZ") > 0.1f) return;
            if (_animator.GetBool("Crouch") || _animator.GetBool("Airborne")) return;
            var st = _animator.GetCurrentAnimatorStateInfo(0);
            if (st.shortNameHash != _locomotionHash) return;
            _animator.Play("Locomotion", 0, 0f); // 每帧钉回第0帧=完全静止
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || _animator == null) return;
            var head = _animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null || head.parent == null) return;
            // 头骨世界系锁定到相机朝向:补偿父级链的任何摆动,头盔与相机相对几何恒定
            var worldTarget = _root.rotation * Quaternion.Euler(PitchDegrees, 0f, 0f);
            _animator.SetBoneLocalRotation(HumanBodyBones.Head, Quaternion.Inverse(head.parent.rotation) * worldTarget);
        }
    }
}
