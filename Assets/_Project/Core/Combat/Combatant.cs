using System;

namespace FallTower.Core
{
    // 战斗单位（引擎侧状态载体）：玩家挂 PlayerAttributes（生命=域池，承伤走轮末队列），
    // 敌人直接持 HP（受击即时扣减）。敌人特性技能（石壳减伤/链犬增益/祷言回血/躲债保命等）
    // 由宿主通过 OutgoingDamage/IncomingDamage 钩子或直接改 EnemyHp 接入——引擎只管顺序/队列/轮末。
    public sealed class Combatant
    {
        public string Id;
        public string DisplayName;
        public bool IsPlayer;

        // 排序锚点（§5.1 同值规则：玩家先于敌人；玩家间按队伍序，敌人间按图鉴编号序）
        public int TeamOrder;
        public int EnemyIndex;

        // —— 玩家侧 ——
        public PlayerAttributes Attributes; // 属性宿主（先手值=敏捷现值由引擎直读）
        public int WeaponPower;             // 武器基础威力（不含强化）
        public int Enhancement;             // 强化档（+1/次，单件上限 +2，§5.7）
        public int TraitDamageBonus;        // 词条加伤（宿主按武器特性/目标类别动态计算后填入）

        // —— 敌人侧 ——
        public int EnemyHp;
        public int EnemyMaxHp;
        public int InitiativeBase;          // 敌人=定义先手；玩家此字段闲置（走 Attributes 敏捷）

        // —— 通用 ——
        public AttackSpeedTier SpeedTier = AttackSpeedTier.Standard;
        public int InitiativeBonus;         // 词条/状态修正（迟缓走 Slowed，不入此处）
        public bool Slowed;                 // 迟缓诅咒：持续期间每轮排末尾（§5.1）
        public bool Defending;              // 防御姿态：本回合承伤 −1（可为 0）
        public bool Fled;                   // 已成功撤离
        public bool Stunned;                // 束缚（G01 织网等）：本轮无法行动，轮末解除（§8.4 织网束缚一回合）
        public bool ForceEvenSplit;         // 封蜡（G03）：本轮轮末分配被强制均摊、无法改配（§8.4）
        public System.Action<Combatant> OnDied; // 敌人死亡触发一次（崩解/散烬/融蜡/掉落等宿主行为；玩家死亡走轮末属性结算不触发）

        // 特性钩子（可空）：OutgoingDamage(目标, 伤害) → 修正后伤害；IncomingDamage(来源, 伤害) → 修正后伤害
        public Func<Combatant, int, int> OutgoingDamage;
        public Func<Combatant, int, int> IncomingDamage;

        public bool IsAlive
        {
            get { return IsPlayer ? Attributes != null && !Attributes.IsDead : EnemyHp > 0; }
        }
    }
}
