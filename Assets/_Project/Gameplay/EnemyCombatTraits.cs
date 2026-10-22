using System;
using System.Collections.Generic;
using FallTower.Core;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 敌人特性运行时（Job5，V2.0(3) §8.2-§8.4/§9.2）：把 MonsterDefinition 的特性数据接线到回合制战斗。
    // 三块职责：
    //   ① Bind——开战挂 Incoming/Outgoing 钩子（石壳/蜡壳/蜡甲/盾墙/倒悬减伤、链合/眼红加伤）与 OnDied 死亡触发（崩解/散烬/融蜡/蜡池/躲债）；
    //   ② DriveEnemyTurn——敌人回合行为（周期技能：副伤/咏叹/祷言/鸣钟/织网/合唱/召唤；命中附加：拾荒/吞影/封蜡/倒悬上天）；
    //   ③ BOSS 行为（B01 锁链巨像：阶段 2 锁链领域/每 N 攻横扫/抓投）。
    // 周期口径统一"每 N 回合"（策划案 §8 表格原文）；BOSS 横扫按攻击计数（_secondaryEveryNAttacts 数据位）。
    // 简化备案：E04 缠影/E08 染墨（跨战斗状态）留档不生效；E05 蜡池原"持续 1 回合"简化为持续到战斗结束；
    // 玩家攻击全按物理（demo 无精神攻击武器，H07 面蜡留档）；召唤体不带成群等衍生特性。
    internal sealed class EnemyCombatTraits
    {
        private readonly CombatEngine _engine;
        private readonly Combatant _player;
        private readonly Action<string> _log;
        // 召唤回调：宿主建单位+占位视觉并登记进战斗（display/hp/dmg/init）；返回 null=不可召唤
        private readonly Func<string, int, int, int, Combatant> _spawn;

        private class State
        {
            public int AttackCount;          // BOSS 横扫计数
            public bool FirstPhysTaken;      // 蜡壳首次已用
            public int PhysHitsTaken;        // 蜡甲层数计数
            public bool HungUpside;          // 倒悬已上天
            public bool Phase2;              // BOSS 阶段 2 已触发
            public bool LastStandUsed;       // 躲债每场一次
        }

        private readonly Dictionary<Combatant, State> _states = new Dictionary<Combatant, State>();
        private readonly Dictionary<Combatant, MonsterDefinition> _defs;

        public EnemyCombatTraits(CombatEngine engine, Combatant player,
            Dictionary<Combatant, MonsterDefinition> defs, Action<string> log,
            Func<string, int, int, int, Combatant> spawn)
        {
            _engine = engine;
            _player = player;
            _defs = defs;
            _log = log ?? (_ => { });
            _spawn = spawn;
        }

        private State StateOf(Combatant unit)
        {
            if (!_states.TryGetValue(unit, out var s)) _states[unit] = s = new State();
            return s;
        }

        // —— ① 开战绑定（CombatEncounter 建敌单位后逐个调用）——

        public void Bind(Combatant unit, MonsterDefinition def)
        {
            if (unit == null || def == null) return;
            var s = StateOf(unit);
            var traits = def.Traits;

            // 受击侧被动（玩家攻击全物理：石壳/蜡壳/蜡甲/盾墙/倒悬）
            if ((traits & MonsterDefinition.TraitFlags.StoneShell) != 0 ||
                (traits & MonsterDefinition.TraitFlags.WaxShell) != 0 ||
                (traits & MonsterDefinition.TraitFlags.ArmorLayers) != 0 ||
                (traits & MonsterDefinition.TraitFlags.AllyGuard) != 0 ||
                (traits & MonsterDefinition.TraitFlags.UpsideDown) != 0)
            {
                unit.IncomingDamage = (source, amount) =>
                {
                    int v = amount;
                    if ((traits & MonsterDefinition.TraitFlags.StoneShell) != 0)
                        v = Math.Max(1, v - def.FlatPhysicalReduction);          // 石壳：恒减 X 至少 1
                    if ((traits & MonsterDefinition.TraitFlags.WaxShell) != 0 && !s.FirstPhysTaken)
                    {
                        v -= def.FirstHitPhysicalReduction;                        // 蜡壳：首次物理 −N（可到 0）
                        s.FirstPhysTaken = true;
                        if (v < 0) v = 0;
                    }
                    if ((traits & MonsterDefinition.TraitFlags.ArmorLayers) != 0)
                    {
                        s.PhysHitsTaken++;                                        // 蜡甲：每受 N 次物理 +1 层（≤上限）
                        int layers = Math.Min(def.ArmorMaxLayers, s.PhysHitsTaken / def.ArmorHitsPerLayer);
                        v -= layers;
                        if (v < 0) v = 0;
                    }
                    if ((traits & MonsterDefinition.TraitFlags.AllyGuard) != 0 && OtherAliveEnemies(unit) > 0)
                        v = Math.Max(0, v - def.AllyGuardReduction);               // 盾墙：有同伴时 −N
                    if ((traits & MonsterDefinition.TraitFlags.UpsideDown) != 0 && s.HungUpside)
                        v = v / 2;                                                 // 倒悬上天后受近战（=物理）减半
                    return v;
                };
            }

            // 输出侧被动（链合/眼红）
            if ((traits & MonsterDefinition.TraitFlags.PackBond) != 0 ||
                (traits & MonsterDefinition.TraitFlags.Enrage) != 0)
            {
                unit.OutgoingDamage = (target, amount) =>
                {
                    int v = amount;
                    if ((traits & MonsterDefinition.TraitFlags.PackBond) != 0 && OtherAliveSameKind(unit, def) > 0)
                        v += def.PackBondBonusDamage;                              // 链合：场上有同类时 +N
                    if ((traits & MonsterDefinition.TraitFlags.Enrage) != 0 &&
                        unit.EnemyMaxHp > 0 && unit.EnemyHp * 100 < unit.EnemyMaxHp * def.EnrageHealthPercent)
                        v += def.EnrageBonusDamage;                                // 眼红：生命低于阈值 +N
                    return v;
                };
            }

            // 死亡触发（崩解/散烬/融蜡/蜡池/躲债）
            unit.OnDied = dead => OnEnemyDied(dead, def);
        }

        // —— ② 敌人回合行为（CombatEncounter.DriveEnemyTurn 委托至此）——

        // 返回 true=已处理为特殊回合（攻击/治疗等均已在此完成，宿主不再执行默认攻击）
        public bool DriveEnemyTurn(Combatant enemy, MonsterDefinition def)
        {
            if (enemy == null || def == null) return false;
            var s = StateOf(enemy);
            var traits = def.Traits;
            int round = _engine.Round;

            // —— BOSS 专属（B01 锁链巨像 §9.2）——
            if (def.Kind == MonsterDefinition.Category.Boss)
            {
                if (!s.Phase2 && def.Phase2HpPercent > 0 &&
                    enemy.EnemyHp * 100 <= enemy.EnemyMaxHp * def.Phase2HpPercent)
                {
                    s.Phase2 = true;
                    _player.InitiativeBonus -= 1;                                  // 锁链领域：全队敏捷 −1（先手压制，持续到战斗结束）
                    _engine.EnqueueHit(enemy, _player, DamageDomain.Body, 1);      // 锁链缠身的实伤（走轮末可分配，压力给敏捷）
                    _log(def.DisplayName + " 进入阶段 2「" + def.Phase2Note + "」：锁链缠身（敏捷 −1）");
                }
                s.AttackCount++;
                if (def.SecondaryEveryNAttacks > 0 && s.AttackCount % def.SecondaryEveryNAttacks == 0)
                {
                    int sweep = def.SecondaryDamageAmount + (s.Phase2 ? 1 : 0);    // 横扫基础物 3，阶段 2 上探 4
                    _engine.EnqueueHit(enemy, _player, DamageDomain.Body, sweep);
                    _log(def.DisplayName + " 挥出锁链横扫（全场物理 " + sweep + "）");
                    return true;
                }
                // 普通攻击=抓投（点名物 4，走 def.DamageAmount）
            }

            // —— 周期技能（每 N 回合，§8 表格口径）——

            // 祷言（H02）：每 N 回合为其他存活敌人回复 2 点生命（治疗回合，替代攻击）
            if ((traits & MonsterDefinition.TraitFlags.AllyHeal) != 0 && def.AllyHealEveryNAttacks > 0 &&
                round % def.AllyHealEveryNAttacks == 0)
            {
                bool healed = false;
                foreach (var other in _engine.Units)
                {
                    if (other.IsPlayer || !other.IsAlive || other == enemy) continue;
                    if (other.EnemyHp < other.EnemyMaxHp)
                    {
                        other.EnemyHp = Math.Min(other.EnemyMaxHp, other.EnemyHp + def.AllyHealAmount);
                        healed = true;
                    }
                }
                _log(enemy.DisplayName + " 低声祷言（同伴回复 " + def.AllyHealAmount + " 点生命）" + (healed ? "" : "，但无人受伤"));
                return true;
            }

            // 咏叹（H05）：每 N 回合对全队补一发精神伤（附加，不替代攻击）
            if ((traits & MonsterDefinition.TraitFlags.AoePulse) != 0 && def.AoeEveryNAttacks > 0 &&
                round % def.AoeEveryNAttacks == 0)
            {
                _engine.EnqueueHit(enemy, _player, DamageDomain.Mind, def.AoeDamage);
                _log(enemy.DisplayName + " 发出咏叹（全场精神 " + def.AoeDamage + "）");
            }

            // 鸣钟（E11）：每 2 回合全体敌方单位先手 +1（仅剩它自己时无效）
            if ((traits & MonsterDefinition.TraitFlags.BellToll) != 0 && round % 2 == 0 && OtherAliveEnemies(enemy) > 0)
            {
                _player.InitiativeBonus += 1;
                _log(enemy.DisplayName + " 鸣钟（钟声扭曲了你的时间感：先手 +1）");
            }

            // 织网（G01）：每 2 回合束缚一名玩家 1 回合
            if ((traits & MonsterDefinition.TraitFlags.WebSnare) != 0 && round % 2 == 0)
            {
                _player.Stunned = true;
                _log(enemy.DisplayName + " 织出锁链网（你被束缚，跳过下次行动）");
                return true;
            }

            // 疾行召唤（H03）：每 3 回合呼叫 1 只塔鼠入场（塔鼠数值 §8.2：生 5 物 2 先手 5）
            if ((traits & MonsterDefinition.TraitFlags.CourierCall) != 0 && round % 3 == 0 && _spawn != null)
            {
                var rat = _spawn("塔鼠·援军", 5, 2, 5);
                _log(enemy.DisplayName + " 吹哨呼救（1 只塔鼠入场）" + (rat != null ? "" : "——但通道里没有回应"));
            }

            // 合唱（G02 组合）：领唱存活且歌者 ≥2 时，每回合对随机玩家精 2（附加）
            if ((traits & MonsterDefinition.TraitFlags.Choir) != 0 && def.MonsterId == "G02" && CountAliveSingers() >= 2)
            {
                _engine.EnqueueHit(enemy, _player, DamageDomain.Mind, 2);
                _log("无声唱诗班合唱（精神 2，三张嘴终于唱到了同一句）");
            }

            // —— 本回合攻击本体 ——
            bool useSecondary = (traits & MonsterDefinition.TraitFlags.SecondaryDamage) != 0 &&
                def.SecondaryEveryNAttacks > 0 && round % def.SecondaryEveryNAttacks == 0;
            int amount = useSecondary ? def.SecondaryDamageAmount : def.DamageAmount;
            var domain = (useSecondary ? def.SecondaryDamageKind : def.DamageKind) == MonsterDefinition.DamageType.Spiritual
                ? DamageDomain.Mind : DamageDomain.Body;
            _engine.EnqueueHit(enemy, _player, domain, amount);
            _log(enemy.DisplayName + " 扑向你（" + (domain == DamageDomain.Body ? "物理" : "精神") + " " + amount + "）");

            // —— 命中附加（攻击落地后）——
            if ((traits & MonsterDefinition.TraitFlags.StealCoin) != 0)
            {
                SessionFlow.CoinTransfer?.Invoke(-1);                              // 拾荒：偷 1 币（死亡不归还 §8.3）
                _log(enemy.DisplayName + " 顺手摸走了 1 枚回响币");
            }
            if ((traits & MonsterDefinition.TraitFlags.ShadowDevour) != 0)
            {
                _player.Slowed = true;                                             // 吞影：本次战斗后续轮次垫底
                _log(enemy.DisplayName + " 吞下你的影子（后续轮次你将垫底行动）");
            }
            if ((traits & MonsterDefinition.TraitFlags.ForceSplit) != 0)
            {
                _player.ForceEvenSplit = true;                                     // 封蜡：本轮轮末分配强制均摊
                _log(enemy.DisplayName + " 封住你的腕（本轮承伤分配被强制均摊）");
            }
            if ((traits & MonsterDefinition.TraitFlags.UpsideDown) != 0 && !s.HungUpside)
            {
                s.HungUpside = true;                                               // 倒悬：攻击后上天花板（受物理减半）
                _log(enemy.DisplayName + " 倒挂上天花板（近战难以企及）");
            }
            return false; // 默认攻击已完成，宿主无需再打
        }

        // —— ③ 死亡触发（引擎 OnDied 调用）——

        private void OnEnemyDied(Combatant dead, MonsterDefinition def)
        {
            if (dead == null || def == null || dead.IsAlive) return;
            var s = StateOf(dead);
            var traits = def.Traits;

            // 躲债（H04）：每场一次，致命伤保留 N 点生命（复活在 CheckCombatOver 之前发生，战斗判定不误终）
            if ((traits & MonsterDefinition.TraitFlags.LastStand) != 0 && !s.LastStandUsed)
            {
                s.LastStandUsed = true;
                dead.EnemyHp = Math.Max(1, def.LastStandHp);
                _log(dead.DisplayName + " 掏出一页债据抵住刀锋（保留 " + dead.EnemyHp + " 点生命）");
                return; // 复活成功，不触发后续死亡效果
            }

            // 崩解（E13）：死亡爆炸，全场物理 1（含敌方单位——可连环引爆）
            if ((traits & MonsterDefinition.TraitFlags.DeathBurst) != 0 && def.DeathBurstDamage > 0)
            {
                _log(dead.DisplayName + " 崩解（全场物理 " + def.DeathBurstDamage + "）");
                _engine.EnqueueHit(dead, _player, DamageDomain.Body, def.DeathBurstDamage);
                foreach (var other in _engine.Units)
                {
                    if (other.IsPlayer || !other.IsAlive || other == dead) continue;
                    other.EnemyHp -= def.DeathBurstDamage;
                    if (other.EnemyHp <= 0)
                    {
                        other.EnemyHp = 0;
                        if (other.OnDied != null) other.OnDied(other);            // 连环引爆（递归）
                    }
                }
            }

            // 散烬（E06）：死亡分裂 N 只余烬（生 1 物 1 先手 4，分裂体不再分裂）
            if ((traits & MonsterDefinition.TraitFlags.DeathSplit) != 0 && def.DeathSplitCount > 0 && _spawn != null)
            {
                for (int i = 0; i < def.DeathSplitCount; i++)
                {
                    var ember = _spawn("余烬", 1, 1, 4);
                    if (ember != null) _log(dead.DisplayName + " 散作余烬（1 只余烬入场）");
                }
            }

            // 融蜡（E03 蜡壳副效果）/ 蜡池（E05）：其他存活敌人先手 −1
            if ((traits & MonsterDefinition.TraitFlags.WaxShell) != 0 ||
                (traits & MonsterDefinition.TraitFlags.WaxPool) != 0)
            {
                foreach (var other in _engine.Units)
                {
                    if (other.IsPlayer || !other.IsAlive || other == dead) continue;
                    other.InitiativeBonus -= 1;
                }
                _log(dead.DisplayName + " 融成一滩蜡（其他敌人先手 −1）");
            }
        }

        // —— 内部 ——

        private int OtherAliveEnemies(Combatant unit)
        {
            int count = 0;
            foreach (var u in _engine.Units)
                if (!u.IsPlayer && u != unit && u.IsAlive && !u.Fled) count++;
            return count;
        }

        private int OtherAliveSameKind(Combatant unit, MonsterDefinition def)
        {
            int count = 0;
            foreach (var u in _engine.Units)
            {
                if (u.IsPlayer || u == unit || !u.IsAlive || u.Fled) continue;
                if (_defs != null && _defs.TryGetValue(u, out var d) && d != null && d.MonsterId == def.MonsterId) count++;
            }
            return count;
        }

        private int CountAliveSingers()
        {
            int count = 0;
            foreach (var u in _engine.Units)
            {
                if (u.IsPlayer || !u.IsAlive || u.Fled) continue;
                if (_defs != null && _defs.TryGetValue(u, out var d) && d != null && d.MonsterId == "G02B") count++;
            }
            return count;
        }
    }
}
