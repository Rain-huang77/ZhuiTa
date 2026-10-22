using System.Reflection;
using UnityEngine;

namespace FallTower.Gameplay
{
    // 第一人称「挂头」相机桥（2026-10-13 用户方案）：身体模型第一人称全程可见,
    // 相机枢轴每帧钉在头骨眼位——低头/抬头时相机随头绕头部弧线运动(真人眼睛长在头上)。
    // 头部朝向由人形 IK 的 LookAt 跟随视角:动画求值内完成,蒙皮才会跟——
    // 本引擎运行时直接转骨对蒙皮无效(2026-10-12 实测),IK 是唯一兼容通路。
    // 俯仰钳制在安全范围,防止低头过深看到自己头/脖/胸的模型内部(近裁剪面切内壁穿帮)。
    // FPC(冻结)继续管输入与相机旋转:本类只做位置钉靠、非对称俯仰钳制、头部 IK。
    [DefaultExecutionOrder(160)] // 晚于 FPC(0)与身体驱动(100)的结算
    public class FirstPersonHeadCameraRig : MonoBehaviour
    {
        [SerializeField] private bool _isLocalPlayer = true; // 接入联机后由网络层写入;远端实例停用
        [SerializeField] private Transform _headBone;     // mixamorig:Head(留空自动按路径找)
        [SerializeField] private Vector3 _eyeOffset = new Vector3(0f, 0.07f, 0.06f); // 头骨局部眼位
        [SerializeField] private float _pitchMin = -30f;   // 低头安全下限(度):再低会看到模型内部
        [SerializeField] private float _pitchMax = 45f;   // 抬头上限(度)

        private FirstPersonController _fps;
        private Transform _cameraPivot;
        private FirstPersonPoseLockIK _headIK;
        private FieldInfo _pitchField;
        private Vector3 _smoothedEye;

        private void Awake()
        {
            _fps = GetComponent<FirstPersonController>();
            if (_fps != null)
            {
                _cameraPivot = _fps.CameraPivot;
                _pitchField = typeof(FirstPersonController).GetField("_pitch", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            if (_headBone == null)
            {
                var body = transform.Find("BodyModel");
                if (body != null)
                    _headBone = body.Find("mixamorig:Hips/mixamorig:Spine/mixamorig:Spine1/mixamorig:Spine2/mixamorig:Neck/mixamorig:Head");
            }
            if (_headIK == null)
            {
                var body = transform.Find("BodyModel");
                if (body != null) _headIK = body.GetComponent<FirstPersonPoseLockIK>();
            }
        }

        private void LateUpdate()
        {
            if (!_isLocalPlayer) return;
            if (_headBone == null || _cameraPivot == null) return;

            // 1) 相机枢轴刚体钉到头骨眼位:相机与头部几何的相对距离恒定(2026-10-13 用户方案——
            //    平滑追随会滞后于走路颠簸,相对距离逐帧变化,头盔内壁扫过近裁剪面即穿模)
            var eyeWorld = _headBone.TransformPoint(_eyeOffset);
            _smoothedEye = eyeWorld;
            _cameraPivot.position = _smoothedEye;

            // 2) 非对称俯仰钳制:FPC 自身钳 ±_pitchClamp(prefab 设 45),此处把下限压到 _pitchMin;
            //    反射写回 FPC 内部俯仰,避免越界持续积累造成"回移死区"
            float pitch = NormalizePitch(_cameraPivot.localEulerAngles.x);
            float clamped = Mathf.Clamp(pitch, _pitchMin, _pitchMax);
            if (Mathf.Abs(pitch - clamped) > 0.01f)
            {
                if (_pitchField != null) _pitchField.SetValue(_fps, clamped);
                _cameraPivot.localRotation = Quaternion.Euler(clamped, 0f, 0f);
            }

            // 3) 头部朝向=视角:把已钳制的俯仰角交给 OnAnimatorIK 组件(动画求值窗口内叠加到 Head 骨,
            //    蒙皮跟随;SetLookAt 被 Avatar 肌肉范围钳死,弃用)
            if (_headIK != null)
                _headIK.PitchDegrees = clamped;
        }

        private static float NormalizePitch(float eulerX)
        {
            var p = eulerX % 360f;
            if (p > 180f) p -= 360f;
            if (p < -180f) p += 360f;
            return p;
        }
    }
}
