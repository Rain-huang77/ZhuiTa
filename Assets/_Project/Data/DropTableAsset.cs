using UnityEngine;
using FallTower.Inventory;

namespace FallTower.Data
{
    // 物品掉落表（§8.7 表 8-8 主题掉落）：怪物 → 道具 × 概率。
    // 回响币掉落带仍走 MonsterDefinition.CoinDropMin/Max（逐怪字段）；本表只收"主题物品掉落"，
    // 消费方为战斗结算（Job5 接入）。掉落随机会影响对局经济，正式版必须走主机权威单一随机源（§2.5）。
    [CreateAssetMenu(fileName = "drop_table", menuName = "FallTower/Drop Table")]
    public class DropTableAsset : ScriptableObject
    {
        [System.Serializable]
        public class DropRow
        {
            public MonsterDefinition monster;
            public ItemDefinition item;
            [Range(0, 100)] public int chancePercent;   // 掉落概率（%）
        }

        public DropRow[] itemDrops;
    }
}
