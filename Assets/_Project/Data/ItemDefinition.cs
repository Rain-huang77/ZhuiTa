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

        // 效果类型（V2.0(3) §7 道具库）：主数值走 EffectValue，实际结算归各系统——
        // 恢复/护盾走 Core.PlayerAttributes（Job3 已接通），延时走沙漏（Job4），检定加成走事件（Job6），
        // 验看/净化/防护走内奸系统（阶段2）。新增道具先对齐枚举再落数值，不新增效果通道。
        public enum EffectKind
        {
            None = 0,
            HealCrossDomain = 1, // C01 药膏：恢复 N 点可跨域（Core.ApplySalve）
            WardDarkHand = 2,    // C02 守夜铃：下一次被暗手指向时免伤害与破坏
            SpiritRider = 3,     // C03 低语面具：普攻附带媒介威力 N 的精神伤害（对怪物无效）
            RandomBox = 4,       // C04 黑市盲盒：随机道具（60/20/5/10 概率归商店层）
            PuzzleHint = 5,      // C05 解谜提示：长谜题提示余额 +1
            TimeBonus = 6,       // C06 沙漏碎片：沙漏 +N 秒
            UnbindRescue = 7,    // C08 松缚膏：解除自身或相邻队友困缚
            AddShield = 8,       // C09 止痛针剂：下一次受击吸收 N 点（Core.AddShield）
            CleanseSpirit = 9,   // C11 清心蜡烛：清除 1 精神弱化+1 诅咒，下一房神志检定 +1
            SealFromBreak = 10,  // C12 火漆封印：一件武器/道具本局免疫「破坏」
            CleanseCurse = 11,   // C17 清醒盐：清除 1 个内奸诅咒
            FirstBreakSave = 12, // P04 空蜡封：一件道具首次被破坏时不受损
        }

        [SerializeField] private string _itemId;
        [SerializeField] private string _displayName;
        [SerializeField] private Category _category;
        [SerializeField] private Rarity _rarity;
        [SerializeField, TextArea(2, 3)] private string _description;
        [SerializeField] private string _effectText;
        [SerializeField] private int _maxStack = 1;

        [Header("效果与经济（V2.0(3) §7；按 EffectKind 消费，见枚举注释）")]
        [SerializeField] private EffectKind _effect;
        [SerializeField] private int _effectValue;    // 主数值：恢复/吸收点数、延时秒数、媒介威力…
        [SerializeField] private int _price;          // 售价（回响币，§7.2/§7.3 价格带）
        [SerializeField] private int _purchaseLimit;  // 每局限购（0=不限；多人档随人数上调归商店层）

        public string ItemId => _itemId;
        public string DisplayName => _displayName;
        public Category Kind => _category;
        public Rarity Quality => _rarity;
        public string Description => _description;
        public string EffectText => _effectText;
        public int MaxStack => Mathf.Max(1, _maxStack);
        public EffectKind Effect => _effect;
        public int EffectValue => _effectValue;
        public int Price => _price;
        public int PurchaseLimit => _purchaseLimit;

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
