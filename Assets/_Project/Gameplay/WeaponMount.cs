using UnityEngine;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 武器手持挂载点（V2.0(3) §6.1 单武器栏的表现层）：人形骨架右手骨下建锚，
    // PlayerWeaponSlot 换装即换手持视觉。挂玩家 prefab 根（菜单接线），身体在 BodyModel 子物体上找。
    //
    // 握持约定（武器侧握把挂载点 Grip）：
    // - 灰盒工厂与正式美术 prefab 都必须在武器根下放名为 Grip 的【直接子物体】：
    //   原点=掌心握点、+Y=柄轴指向武器头（刃/锤头的上游）、+Z=打击/刃朝向；
    // - 挂载时把 Grip 精确贴到手锚（握点重合、轴向对齐），武器根的局部变换由 Grip 反推——
    //   手因此真正落在斧柄/剑柄上，而不是武器"立"在旁边。
    // - 缺 Grip 的 prefab 回退"根对锚"旧口径。
    //
    // 手锚朝向：骨骼解析成功瞬间自动校准（_autoCalibrate）——锚 +Y=世界竖直（武器头朝上）、
    // +Z=玩家当时朝向（打击面朝前）；此后武器随姿势自然摆动。
    // 骨骼解析必须懒重试：Awake/Start 阶段 Avatar 未就绪时 GetBoneTransform 返回 null
    //（项目记忆 2026-10-13：运行时捕获骨骼须在首次 OnAnimatorIK 或之后——LateUpdate 轮询等价达成）。
    public class WeaponMount : MonoBehaviour
    {
        [Header("右手锚（Mixamo 手骨局部空间，+Y=手指方向、+Z=掌法线；握点=拳窝）")]
        [SerializeField] private Vector3 _anchorPosition = new Vector3(0f, 0.09f, 0.03f);
        [Tooltip("手动覆盖用；_autoCalibrate=true 时解析后自动校准（+Y 世界竖直、+Z 玩家朝前），本值仅作初值")]
        [SerializeField] private Vector3 _anchorRotation = Vector3.zero;
        [SerializeField] private bool _autoCalibrate = true;

        private PlayerWeaponSlot _slot;
        private Transform _anchor;
        private GameObject _visual;
        private bool _resolved;

        public Transform Anchor => _anchor;
        public GameObject CurrentVisual => _visual;
        public bool Resolved => _resolved;

        private void Start()
        {
            _slot = GetComponent<PlayerWeaponSlot>();
            if (_slot != null) _slot.OnChanged += HandleWeaponChanged;
            HandleWeaponChanged(); // 锚解析完成后 RefreshVisual 会再补一刀
        }

        private void OnDestroy()
        {
            if (_slot != null) _slot.OnChanged -= HandleWeaponChanged;
        }

        private void LateUpdate()
        {
            if (!_resolved) TryResolve();
        }

        private void TryResolve()
        {
            var animator = GetComponentInChildren<Animator>();
            if (animator == null) return;
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null) return;

            var anchorGo = new GameObject("WeaponMount_RightHand");
            _anchor = anchorGo.transform;
            _anchor.SetParent(hand, false);
            ApplyOffsets();
            if (_autoCalibrate)
            {
                var playerRoot = transform.root != null ? transform.root : hand.root;
                CalibrateGripAxes(playerRoot.forward);
            }
            _resolved = true;
            RefreshVisual();
        }

        private void ApplyOffsets()
        {
            if (_anchor == null) return;
            _anchor.localPosition = _anchorPosition;
            _anchor.localRotation = Quaternion.Euler(_anchorRotation);
        }

        private void HandleWeaponChanged()
        {
            if (_resolved) RefreshVisual();
        }

        private void RefreshVisual()
        {
            if (_visual != null) Destroy(_visual);
            _visual = null;

            var weapon = _slot != null ? _slot.Current : null;
            if (weapon == null || _anchor == null) return; // 徒手无实体

            GameObject visual = null;
            if (weapon.VisualPrefab != null) visual = Instantiate(weapon.VisualPrefab);
            else visual = WeaponVisualFactory.Build(weapon);
            if (visual == null) return;

            // 骨链 lossyScale != 1（实测手骨≈0.93）：逐轴反除，武器按"建模单位≈世界米"渲染
            Vector3 s = _anchor.parent != null ? _anchor.parent.lossyScale : Vector3.one;
            Vector3 comp = new Vector3(
                Mathf.Approximately(s.x, 0f) ? 1f : 1f / s.x,
                Mathf.Approximately(s.y, 0f) ? 1f : 1f / s.y,
                Mathf.Approximately(s.z, 0f) ? 1f : 1f / s.z);

            visual.transform.SetParent(_anchor, false);
            visual.transform.localScale = comp;

            // 握把对齐：Grip 原点贴掌心（位置重合）；Grip.rotation = 武器在锚基座内的"持法"旋转
            //（横持/竖持…按武器风格，不参与归一——归一会把所有持法抵消成清一色竖直）：
            //   位置：grip 世界位 = 锚位 → visual.localPosition = -(gripRot × gripPos×补偿)
            //   朝向：visual.localRotation = gripRot（武器柄轴 = 锚 +Y 经 gripRot 旋转后的方向）
            var grip = visual.transform.Find("Grip");
            if (grip != null)
            {
                visual.transform.localRotation = grip.localRotation;
                visual.transform.localPosition = -(grip.localRotation * Vector3.Scale(grip.localPosition, comp));
            }
            else
            {
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
            }
            _visual = visual;
        }

        // 校准口：锚世界轴 +Y=竖直向上（武器头朝上）、+Z=玩家前向（打击/刃面朝前）。
        // 以校准瞬间的姿势为基准，之后随姿势自然摆动；返回校准后的锚局部欧拉。
        public Vector3 CalibrateGripAxes(Vector3 forwardWorld)
        {
            if (_anchor == null) return _anchorRotation;
            var hand = _anchor.parent;
            if (hand == null) return _anchorRotation;
            Vector3 fwd = forwardWorld.sqrMagnitude > 1e-6f ? forwardWorld.normalized : hand.root.forward;
            fwd = new Vector3(fwd.x, 0f, fwd.z); // 抬平到水平面（防玩家低头姿势混入）
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            var desired = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            _anchor.localRotation = Quaternion.Inverse(hand.rotation) * desired;
            _anchorRotation = _anchor.localEulerAngles;
            return _anchorRotation;
        }

        // 运行时手工微调口（自动化验证/正式调参共用）：即时生效
        public void TuneAnchor(Vector3 positionOffset, Vector3 rotationEuler)
        {
            _anchorPosition = positionOffset;
            _anchorRotation = rotationEuler;
            ApplyOffsets();
        }
    }
}

