using UnityEngine;

namespace FallTower.Inventory
{
    // 世界可拾取物占位：品质色方块，玩家入触发区按 E 拾取进背包；美术就绪后替换外观即可。
    // 挂在拾取块的触发子物体上（与 SceneDoor 相同的 CharacterController 触发判定）。
    public class ItemPickup : MonoBehaviour
    {
        [SerializeField] private ItemDefinition _item;
        [SerializeField] private int _count = 1;

        private PlayerInventory _inventory;
        private bool _playerInside;

        private void OnTriggerEnter(Collider other)
        {
            var inv = (other as CharacterController) != null
                ? other.GetComponentInParent<PlayerInventory>()
                : null;
            if (inv != null)
            {
                _inventory = inv;
                _playerInside = true;
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if ((other as CharacterController) != null && _inventory != null)
            {
                _inventory = null;
                _playerInside = false;
            }
        }

        private void Update()
        {
            if (_playerInside && Input.GetKeyDown(KeyCode.E)) Interact();
        }

        // 拾取入口：按键路径与运行时验证共用同一通路，避免测试旁路真实代码
        public bool Interact()
        {
            // 未配置物品是配置错误而非正常失败，静默返回会让「按 E 无反应」无从排查
            if (_item == null)
            {
                Debug.LogWarning($"[Inventory] 拾取块 {gameObject.name} 未配置物品（ItemDefinition 引用丢失），按 E 无效");
                return false;
            }
            if (_inventory == null) return false;
            if (!_inventory.AddItem(_item, _count))
            {
                Debug.Log("[Inventory] 背包已满，拾取失败");
                return false;
            }
            Debug.Log($"[Inventory] 拾取 {_item.DisplayName} ×{_count}");
            // 隐藏整个拾取块（触发器是方块根的子物体，只藏触发器外观会残留）
            var block = transform.parent != null ? transform.parent.gameObject : gameObject;
            block.SetActive(false);
            return true;
        }
    }
}
