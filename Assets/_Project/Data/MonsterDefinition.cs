using System;
using UnityEngine;

namespace FallTower.Data
{
    // 敌人单位数值表（V2.0 §8 敌人库 E01-E13 / H01-H08 / G01-G04，G02 组合拆为领唱+歌者两个定义）。
    // 数值只进资产不进代码（DEVELOPMENT §2.6）；资产由菜单「FallTower/生成属性与怪物数值表」
    // 从策划案 §8.2-§8.4 表格落盘到 Data/Values/Monsters/，怪物预制体在 Data/Prefabs/。
    //
    // 实时灰盒口径：本作战斗是先手混排回合制（§5.1），回合制专属特性（先手位、检定弱化、
    // 区域网、召唤、走位）以 TraitNote 备注留档，待回合制战斗系统接入；实时原型先跑
    // 「感知→追击→攻击」骨架，可实时化的特性由 Traits + 数值位驱动（§8 各行注释对应）。
    [CreateAssetMenu(fileName = "Monster_", menuName = "FallTower/Monster Definition")]
    public class MonsterDefinition : ScriptableObject
    {
        public enum Category { Monster, HostileHuman, Elite, Boss } // §5.4：怪物/敌对人类/精英（中立不参战，不建表）；Boss=王座厅（§9.2，追加尾部保既有资产枚举序）
        public enum DamageType { Physical, Spiritual }       // 物理→扣玩家身体域，精神→扣精神域

        [Flags]
        public enum TraitFlags
        {
            None = 0,
            Swarm = 1 << 0,           // E01 成群：每只邻伴缩短攻击间隔（回合制原义：先手 +1）
            StoneShell = 1 << 1,      // E02 石壳：受物理伤害恒定减免（回合制原义：重击才破壳）
            WaxShell = 1 << 2,        // E03 蜡壳：首次物理伤害 −1
            DeathSplit = 1 << 3,     // E06 散烬：死亡分裂 N 只余烬（生 1，最多一次）
            DeathBurst = 1 << 4,     // E13 崩解：死亡爆炸，范围内物理 1（含敌方单位）
            PackBond = 1 << 5,       // E07 链合：邻域有同类时伤害 +
            Enrage = 1 << 6,         // H01 眼红：生命低于阈值时伤害 +
            AllyHeal = 1 << 7,       // H02 祷言：每 N 次攻击为邻域其他敌人回血
            AoePulse = 1 << 8,       // H05 咏叹：每 N 次攻击对范围内玩家补一发精神伤
            ArmorLayers = 1 << 9,    // E12 蜡甲：每受 N 次物理伤害获 1 层减伤（上限层数）
            LastStand = 1 << 10,     // H04 躲债：每场一次，致命伤保留 N 点生命
            AllyGuard = 1 << 11,      // H08 盾墙：邻域有其他敌人时受物理伤害 −
            SecondaryDamage = 1 << 12, // H01/H05：每 N 次攻击改用副伤害类型与数值（交替/周期）

            // —— 回合制专属（2026-10-21 Job5 追加；尾部追加保既有资产序）——
            ShadowBind = 1 << 13,     // E04 缠影：命中使目标下次战斗先手 −1（跨战斗状态，demo 备注留档暂不生效）
            WaxPool = 1 << 14,        // E05 蜡池：死亡时其他敌人先手 −1
            InkBlot = 1 << 15,        // E08 染墨：命中使目标下次智慧检定 −1（跨战斗状态，demo 备注留档暂不生效）
            UpsideDown = 1 << 16,     // E09 倒悬：攻击后上天花板，受近战（demo 口径=物理）伤害减半
            Resonance = 1 << 17,      // E10 共鸣：受物理伤时鸣叫，其他水母先手 +1
            BellToll = 1 << 18,       // E11 鸣钟：每 2 回合全体敌方单位先手 +1（仅剩它自己时无效）
            CourierCall = 1 << 19,    // H03 疾行：每 3 回合呼叫 1 只塔鼠入场
            WebSnare = 1 << 20,       // G01 织网：每 2 回合束缚一名玩家 1 回合
            ForceSplit = 1 << 21,     // G03 封蜡：命中使目标本轮轮末分配强制均摊
            ShadowDevour = 1 << 22,   // G04 吞影：命中使目标本次战斗后续轮次垫底（持续迟缓）
            Choir = 1 << 23,          // G02/G02B 合唱：领唱+2 歌者存活时每回合对随机玩家精 2
            StealCoin = 1 << 24,      // H06 拾荒：命中偷取 1 枚回响币（死亡不归还）
        }

        [Header("图鉴与分类（§8.2-§8.4）")]
        [SerializeField] private string _monsterId;          // E01 / H02 / G03…
        [SerializeField] private string _displayName;         // 塔鼠 / 叛逃修士 / 蜡封典狱长…
        [SerializeField, TextArea(2, 4)] private string _traitNote; // 特性技能原文 + 回合制未接入项备注
        [SerializeField] private Category _category;
        [SerializeField, Range(1, 3)] private int _tier;      // 段位：一/二/三段（§8.7 掉落与强度带）

        [Header("战斗数值（§8 生命带按轮数预算重标）")]
        [SerializeField] private int _maxHp;
        [SerializeField] private int _strength;              // 力（怪物类不用，仅敌对人类/精英数据位）
        [SerializeField] private int _spirit;                 // 精（精神防线：玩家精神流的打击对象，§8.3）
        [SerializeField] private DamageType _damageType;
        [SerializeField] private int _damageAmount;
        [SerializeField] private int _initiative;             // 先手值（回合制数据位，§5.1）

        [Header("实时灰盒锚点（表现层参数，回合制接入前的追击/攻击节奏）")]
        [SerializeField] private float _moveSpeed = 2.2f;
        [SerializeField] private float _senseRadius = 7f;
        [SerializeField] private float _attackRange = 1.6f;
        [SerializeField] private float _attackCooldown = 1.2f;

        [Header("特性开关与数值位（未启用的项保持 0）")]
        [SerializeField] private TraitFlags _traits;
        [SerializeField] private float _traitRadius = 4f;                 // 邻域判定半径（链合/盾墙/祷言/成群共用）
        [SerializeField, Range(0, 100)] private int _swarmCooldownReductionPercent; // 成群：每只邻伴攻击间隔 −%
        [SerializeField] private int _flatPhysicalReduction;               // 石壳：受物理恒定减免（单次至少 1）
        [SerializeField] private int _firstHitPhysicalReduction;          // 蜡壳：首次物理 −N（可减到 0）
        [SerializeField] private bool _negateFirstSpiritualHit;           // H07 蜡面：首次精神伤害完全无效
        [SerializeField] private int _packBondBonusDamage;                // 链合：邻域同类时伤害 +
        [SerializeField, Range(1, 100)] private int _enrageHealthPercent; // 眼红阈值（%）
        [SerializeField] private int _enrageBonusDamage;                  // 眼红加伤
        [SerializeField] private int _deathBurstDamage;                   // 崩解：死亡爆炸伤害
        [SerializeField] private float _deathBurstRadius = 25f;           // 崩解：爆炸半径（设计为"全场"，灰盒用大半径锚定）
        [SerializeField] private int _deathSplitCount;                    // 散烬：死亡分裂数量（余烬生 1）
        [SerializeField] private int _allyHealEveryNAttacks;              // 祷言周期：每 N 次攻击
        [SerializeField] private int _allyHealAmount;                     // 祷言回血量
        [SerializeField] private int _aoeEveryNAttacks;                    // 咏叹周期：每 N 次攻击
        [SerializeField] private int _aoeDamage;                            // 咏叹精神伤害
        [SerializeField] private int _armorHitsPerLayer;                  // 蜡甲：每受 N 次物理获 1 层
        [SerializeField] private int _armorMaxLayers;                     // 蜡甲：减伤层数上限
        [SerializeField] private int _lastStandHp;                        // 躲债：致命伤保留 N 点（每场一次）
        [SerializeField] private int _allyGuardReduction;                // 盾墙：邻域有敌人时受物理 −
        [SerializeField] private int _secondaryEveryNAttacks;            // 副伤害周期：每 N 次攻击一发
        [SerializeField] private DamageType _secondaryDamageType = DamageType.Spiritual;
        [SerializeField] private int _secondaryDamageAmount;

        [Header("掉落（§8.7：回响币掉落带）")]
        [SerializeField] private int _coinDropMin;
        [SerializeField] private int _coinDropMax;

        [Header("BOSS 专用（§9.2，Category=Boss 时由战斗运行时消费）")]
        [SerializeField, Range(1, 100)] private int _phase2HpPercent = 50; // 阶段2触发生命线（%）
        [SerializeField, TextArea(2, 3)] private string _phase2Note;       // 阶段2技能文本（如「锁链领域：全队敏捷 −1」）
        [SerializeField] private int _targetRounds;                        // 目标轮数（平衡锚：BOSS 6-7 轮）

        public string MonsterId => _monsterId;
        public string DisplayName => _displayName;
        public string TraitNote => _traitNote;
        public Category Kind => _category;
        public int Tier => _tier;
        public int MaxHp => _maxHp;
        public int Strength => _strength;
        public int Spirit => _spirit;
        public DamageType DamageKind => _damageType;
        public int DamageAmount => _damageAmount;
        public int Initiative => _initiative;
        public float MoveSpeed => _moveSpeed;
        public float SenseRadius => _senseRadius;
        public float AttackRange => _attackRange;
        public float AttackCooldown => _attackCooldown;
        public TraitFlags Traits => _traits;
        public float TraitRadius => _traitRadius;
        public int SwarmCooldownReductionPercent => _swarmCooldownReductionPercent;
        public int FlatPhysicalReduction => _flatPhysicalReduction;
        public int FirstHitPhysicalReduction => _firstHitPhysicalReduction;
        public bool NegateFirstSpiritualHit => _negateFirstSpiritualHit;
        public int PackBondBonusDamage => _packBondBonusDamage;
        public int EnrageHealthPercent => _enrageHealthPercent;
        public int EnrageBonusDamage => _enrageBonusDamage;
        public int DeathBurstDamage => _deathBurstDamage;
        public float DeathBurstRadius => _deathBurstRadius;
        public int DeathSplitCount => _deathSplitCount;
        public int AllyHealEveryNAttacks => _allyHealEveryNAttacks;
        public int AllyHealAmount => _allyHealAmount;
        public int AoeEveryNAttacks => _aoeEveryNAttacks;
        public int AoeDamage => _aoeDamage;
        public int ArmorHitsPerLayer => _armorHitsPerLayer;
        public int ArmorMaxLayers => _armorMaxLayers;
        public int LastStandHp => _lastStandHp;
        public int AllyGuardReduction => _allyGuardReduction;
        public int SecondaryEveryNAttacks => _secondaryEveryNAttacks;
        public DamageType SecondaryDamageKind => _secondaryDamageType;
        public int SecondaryDamageAmount => _secondaryDamageAmount;
        public int CoinDropMin => _coinDropMin;
        public int CoinDropMax => _coinDropMax;
        public int Phase2HpPercent => _phase2HpPercent;
        public string Phase2Note => _phase2Note;
        public int TargetRounds => _targetRounds;
    }
}
