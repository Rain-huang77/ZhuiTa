using UnityEngine;

namespace FallTower.Inventory
{
    // 物品定义（策划案 V2.0 §5.6/§7.1）：品质四档 白/蓝/紫/金；分类 C 消耗品/A 主动/P 被动随身/L 传说/W 武器。
    // 数值只进资产不进代码（DEVELOPMENT §2.6）；正式版由技术负责人迁入 Data 层数值表。
    [CreateAssetMenu(fileName = "Item_", menuName = "FallTower/Item Definition")]
    public class ItemDefinition : ScriptableObject
    {
        public enum Category { Consumable, Active, Passive, Legendary, Weapon }
        public enum Rarity { Common, Rare, Epic, Legendary }

        [SerializeField] private string _itemId;
        [SerializeField] private string _displayName;
        [SerializeField] private Category _category;
        [SerializeField] private Rarity _rarity;
        [SerializeField, TextArea(2, 3)] private string _description;
        [SerializeField] private string _effectText;
        [SerializeField] private int _maxStack = 1;

        public string ItemId => _itemId;
        public string DisplayName => _displayName;
        public Category Kind => _category;
        public Rarity Quality => _rarity;
        public string Description => _description;
        public string EffectText => _effectText;
        public int MaxStack => Mathf.Max(1, _maxStack);

        // 品质色（§5.6：白/蓝/紫/金），UI 与世界拾取块共用
        public static Color RarityColor(Rarity r)
        {
            switch (r)
            {
                case Rarity.Rare: return new Color(0.20f, 0.50f, 0.90f);
                case Rarity.Epic: return new Color(0.60f, 0.30f, 0.90f);
                case Rarity.Legendary: return new Color(0.95f, 0.78f, 0.25f);
                default: return new Color(0.85f, 0.85f, 0.85f);
            }
        }
    }
}
