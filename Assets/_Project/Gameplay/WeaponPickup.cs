using UnityEngine;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 世界武器拾取块（V2.0(3) §6.1）：品质色方块，玩家入触发区按 E 拾取；
    // 徒手时直接装备；已持武器时弹「替换（旧武器掉落原地）/放弃」二选（WeaponChoiceUi）；
    // 战斗锁定期间不可换装。旧武器掉落=公开掉落物，谁拾到归谁（SpawnDrop 生成同款拾取块）。
    // 挂在拾取块根的触发子物体上（同 ItemPickup/SceneDoor 的 CharacterController 触发判定口径）。
    public class WeaponPickup : MonoBehaviour
    {
        [SerializeField] private WeaponDefinition _weapon;

        private PlayerWeaponSlot _slot;
        private bool _playerInside;

        public WeaponDefinition Weapon => _weapon;

        // 运行时掉落物接线（编辑期摆放由 authoring 走 SerializedObject，不走这里）
        public void Configure(WeaponDefinition weapon)
        {
            _weapon = weapon;
            if (Application.isPlaying) RefreshVisual();
        }

        private void Start()
        {
            if (Application.isPlaying) RefreshVisual();
        }

        private void RefreshVisual()
        {
            var root = transform.parent != null ? transform.parent : transform;
            var renderer = root.GetComponentInChildren<Renderer>();
            if (renderer != null && _weapon != null)
                renderer.material.color = _weapon.GradeColor(); // 运行时实例材质，品质色（§5.6）
        }

        private void OnTriggerEnter(Collider other)
        {
            var slot = (other as CharacterController) != null
                ? other.GetComponentInParent<PlayerWeaponSlot>()
                : null;
            if (slot != null)
            {
                _slot = slot;
                _playerInside = true;
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if ((other as CharacterController) != null && _slot != null)
            {
                _slot = null;
                _playerInside = false;
                WeaponChoiceUi.CloseIfOpenFor(this); // 走开=放弃二选
            }
        }

        private void Update()
        {
            if (_playerInside && Input.GetKeyDown(KeyCode.E)) Interact();
        }

        // 拾取入口：按键路径与运行时验证共用同一通路
        public bool Interact()
        {
            if (_weapon == null)
            {
                Debug.LogWarning("[Weapon] 拾取块 " + gameObject.name + " 未配置武器（WeaponDefinition 引用丢失），按 E 无效");
                return false;
            }
            if (_slot == null) return false;
            if (PlayerWeaponSlot.CombatLock)
            {
                Debug.Log("[Weapon] 战斗中不能更换武器（§6.1）");
                return false;
            }
            if (_slot.IsUnarmed)
            {
                _slot.Equip(_weapon);
                Debug.Log("[Weapon] 装备 " + _weapon.DisplayName + "（物伤 " + _weapon.Power + "·" + WeaponDefinition.TierName(_weapon.SpeedTier) + "）");
                ConsumeBlock();
                return true;
            }
            WeaponChoiceUi.Show(this, _slot, _weapon);
            return true; // 已持武器：打开二选面板，未结算
        }

        // 二选面板回调：替换——旧武器原地掉落为公开掉落物
        public void ApplyReplace()
        {
            if (_slot == null || _weapon == null) return;
            var old = _slot.Equip(_weapon);
            Debug.Log("[Weapon] 装备 " + _weapon.DisplayName + "（物伤 " + _weapon.Power + "·" + WeaponDefinition.TierName(_weapon.SpeedTier) + "）");
            if (old != null)
            {
                var dropPos = transform.position + new Vector3(0.6f, 0f, 0f);
                var drop = SpawnDrop(old, dropPos);
                Debug.Log("[Weapon] 旧武器 " + old.DisplayName + " 掉落原地（公开掉落物，" + (drop != null ? "已生成" : "生成失败") + "）");
            }
            ConsumeBlock();
        }

        // 二选面板回调：放弃——新武器留在原地
        public void ApplyAbandon()
        {
            Debug.Log("[Weapon] 放弃拾取 " + (_weapon != null ? _weapon.DisplayName : "?"));
        }

        // 生成公开掉落物（换装/丢弃共用）：根方块 + 触发子物体 + 本组件
        public static WeaponPickup SpawnDrop(WeaponDefinition weapon, Vector3 position)
        {
            if (weapon == null) return null;
            var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            root.name = "WeaponDrop_" + weapon.WeaponId;
            root.transform.position = position + new Vector3(0f, 0.35f, 0f);
            root.transform.localScale = new Vector3(0.35f, 0.35f, 0.35f);
            Object.Destroy(root.GetComponent<Collider>()); // 判定走触发子物体（同 ItemPickup 口径）

            var triggerGo = new GameObject("Trigger");
            triggerGo.transform.SetParent(root.transform, false);
            var box = triggerGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(6.3f, 6.3f, 6.3f); // 父级方块 0.35 缩放：6.3×0.35≈2.2m 世界判定范围

            var pickup = triggerGo.AddComponent<WeaponPickup>();
            pickup.Configure(weapon);
            return pickup;
        }

        private void ConsumeBlock()
        {
            var block = transform.parent != null ? transform.parent.gameObject : gameObject;
            block.SetActive(false);
        }
    }
}
