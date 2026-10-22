using UnityEngine;
using FallTower.Core;

namespace FallTower.Data
{
    // 武器数值表（V2.0(3) §6）：每名玩家单武器栏（PlayerWeaponSlot），武器不进道具背包；
    // 数值只进资产不进代码（DEVELOPMENT §2.6），资产由菜单「FallTower/生成武器与道具表」落盘到 Data/Values/Weapons/。
    // 攻速档直接复用 Core 枚举（回合制先手段位由它决定，§5.1）；
    // 特性词条（对束缚+1/对石造物+1/先手顺位+1 等）暂以 TraitText 留档，逐个点亮归战斗系统（Job5+）。
    [CreateAssetMenu(fileName = "weapon_", menuName = "FallTower/Weapon Definition")]
    public class WeaponDefinition : ScriptableObject
    {
        public enum Grade { Common, Rare, Epic, Legendary } // 等级：普通/稀有/史诗/传说（§5.6 白/蓝/紫/金）

        [Header("图鉴（§6 各表；简介兼作图鉴文案与罪忆载体 §2.3）")]
        [SerializeField] private string _weaponId;      // W01-W22
        [SerializeField] private string _displayName;   // 徒手 / 铁剑 / 短弓…
        [SerializeField] private Grade _grade;
        [SerializeField, TextArea(2, 3)] private string _description;

        [Header("战斗数值（§6.1 阶梯：徒手0 / 普通0-2 / 稀有1-2 / 史诗2-3 / 传说4）")]
        [SerializeField] private int _power;                    // 物伤威力
        [SerializeField] private AttackSpeedTier _speedTier;  // 最快/快/标准/慢/传说(+20%=每轮先手+1)
        [SerializeField, TextArea(2, 3)] private string _traitText; // 特性与数值原文
        [SerializeField] private int _sellPrice;               // 当铺收购价（§10.5 E2：普通2/稀有5）

        [Header("外观（正式武器美术到位后接 prefab，WeaponMount 优先直载；空=灰盒图元拼装）")]
        [SerializeField] private GameObject _visualPrefab;

        public string WeaponId => _weaponId;
        public string DisplayName => _displayName;
        public Grade Quality => _grade;
        public string Description => _description;
        public int Power => _power;
        public AttackSpeedTier SpeedTier => _speedTier;
        public string TraitText => _traitText;
        public int SellPrice => _sellPrice;
        public GameObject VisualPrefab => _visualPrefab;

        // 品质色（§5.6 白/蓝/紫/金），拾取块与 UI 共用
        public Color GradeColor()
        {
            switch (_grade)
            {
                case Grade.Rare: return new Color(0.20f, 0.50f, 0.90f);
                case Grade.Epic: return new Color(0.60f, 0.30f, 0.90f);
                case Grade.Legendary: return new Color(0.95f, 0.78f, 0.25f);
                default: return new Color(0.85f, 0.85f, 0.85f);
            }
        }

        public static string TierName(AttackSpeedTier tier)
        {
            switch (tier)
            {
                case AttackSpeedTier.Fastest: return "最快";
                case AttackSpeedTier.Fast: return "快";
                case AttackSpeedTier.Standard: return "标准";
                case AttackSpeedTier.Slow: return "慢";
                default: return "传说"; // 攻速 +20%：先手每轮 +1
            }
        }
    }
}
