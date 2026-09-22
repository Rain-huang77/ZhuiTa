using UnityEngine;

namespace FallTower.Inventory
{
    // 怪物掉落 → 背包回响币的转发器（程序集依赖方向的必然产物：Inventory 引用 Gameplay，
    // 反过来会让 Gameplay 依赖 Inventory 成环——DEVELOPMENT §1 单向依赖铁律）。
    // 挂玩家预制体（同 HotbarHUD 模式，由菜单「FallTower/生成属性与怪物数值表」自动挂接）：
    // 订阅 MonsterBody.LootDropped，把掉落币转交最新登记的 PlayerInventory。
    // 既有代码冻结（DEVELOPMENT §3）：不改 PlayerInventory（其只有加币口，没有扣币口，
    // 拾骨者的"偷币"特性因此暂缓，见怪物数值表备注）。
    public class MonsterLootBinder : MonoBehaviour
    {
        private static MonsterLootBinder _active; // 多实例保护：只让最早激活的一个转发，防掉落重复入账

        private void OnEnable()
        {
            if (_active != null && _active != this) return;
            _active = this;
            FallTower.Gameplay.MonsterBody.LootDropped += ForwardToInventory;
        }

        private void OnDisable()
        {
            if (_active != this) return;
            FallTower.Gameplay.MonsterBody.LootDropped -= ForwardToInventory;
            _active = null;
        }

        private void ForwardToInventory(int coins)
        {
            var inventory = PlayerInventory.Latest;
            if (inventory == null)
            {
                Debug.LogWarning("[Loot] 场景中没有 PlayerInventory，" + coins + " 枚回响币掉落丢失");
                return;
            }
            inventory.AddCoins(coins);
        }
    }
}
