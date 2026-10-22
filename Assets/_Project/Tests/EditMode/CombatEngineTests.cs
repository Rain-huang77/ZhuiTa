using System.Collections.Generic;
using NUnit.Framework;
using FallTower.Core;

namespace FallTower.Tests
{
    // 回合制战斗引擎单元测试（§5.1 先手混排 / §5.2.2 轮末统一分配 / 急速清场 / 撤离 / 致死完成行动）。
    public class CombatEngineTests
    {
        private sealed class FixedRandom : ICombatRandom
        {
            public int Forced = 3;
            public int Roll(int sides)
            {
                if (Forced < 1) return 1;
                if (Forced > sides) return sides;
                return Forced;
            }
        }

        private static AttributeRules Rules(int str, int agi, int wit, int san)
        {
            return new AttributeRules
            {
                RestPointsPerLayer = 1,
                RestUsesPerLayer = 2,
                SalvePointsPerUse = 2,
                EchoSpringPoints = 2,
                EchoSpringLimitPerMatch = 2,
                GlobalRecoveryCap = 24,
                ShieldCap = 6,
                TotalPoints = 36,
                SingleAttrMax = 12,
                DefaultProfile = new[] { str, agi, wit, san },
            };
        }

        private static Combatant Player(string id, int str, int agi, int wit, int san,
            AttackSpeedTier tier = AttackSpeedTier.Standard, int teamOrder = 0)
        {
            return new Combatant
            {
                Id = id, DisplayName = id, IsPlayer = true, TeamOrder = teamOrder,
                Attributes = new PlayerAttributes(Rules(str, agi, wit, san)),
                SpeedTier = tier, WeaponPower = 1,
            };
        }

        private static Combatant Enemy(string id, int hp, int initiative, int index = 0,
            AttackSpeedTier tier = AttackSpeedTier.Standard)
        {
            return new Combatant
            {
                Id = id, DisplayName = id, IsPlayer = false, EnemyIndex = index,
                EnemyHp = hp, EnemyMaxHp = hp, InitiativeBase = initiative, SpeedTier = tier,
            };
        }

        private static List<string> OrderIds(CombatEngine engine)
        {
            var ids = new List<string>();
            foreach (var u in engine.CurrentOrder) ids.Add(u.Id);
            return ids;
        }

        // —— 先手混排（§5.1）——

        [Test]
        public void Order_RoundOne_FastestFirst_SlowLast_PlayerWinsTies()
        {
            var p1 = Player("P1", 8, 12, 8, 8, AttackSpeedTier.Fastest); // 最快档匕首
            var p2 = Player("P2", 8, 9, 10, 9, AttackSpeedTier.Standard, teamOrder: 1);
            var e1 = Enemy("E1", 6, 9, index: 1);
            var e2 = Enemy("E2", 6, 12, index: 2, tier: AttackSpeedTier.Slow); // 慢档垫底
            var engine = new CombatEngine(new List<Combatant> { p1, p2, e1, e2 }, new FixedRandom());
            engine.BeginCombat();

            Assert.AreEqual(new[] { "P1", "P2", "E1", "E2" }, OrderIds(engine).ToArray(),
                "最快必首；同值 9 玩家先于敌人；慢档必排最后（先手值 12 也压不住）");
        }

        [Test]
        public void Order_FastTier_WinsValueTies_AgainstStandard()
        {
            var p1 = Player("P1", 8, 9, 10, 9, AttackSpeedTier.Fast, teamOrder: 0);        // 徒手
            var p2 = Player("P2", 8, 9, 10, 9, AttackSpeedTier.Standard, teamOrder: 1);  // 铁剑
            var engine = new CombatEngine(new List<Combatant> { p1, p2 }, new FixedRandom());
            engine.BeginCombat();
            Assert.AreEqual(new[] { "P1", "P2" }, OrderIds(engine).ToArray(),
                "同值时快档先于标准行动（§5.1 攻速档定义）");
        }

        [Test]
        public void Order_SlowedAlwaysLast_WeaknessBeatsSpeedTier()
        {
            var p1 = Player("P1", 8, 12, 8, 8);
            p1.Slowed = true;
            var e1 = Enemy("E1", 6, 5, index: 1);
            var e2 = Enemy("E2", 6, 3, index: 2, tier: AttackSpeedTier.Slow);
            var engine = new CombatEngine(new List<Combatant> { p1, e1, e2 }, new FixedRandom());
            engine.BeginCombat();
            Assert.AreEqual(new[] { "E1", "E2", "P1" }, OrderIds(engine).ToArray(),
                "第一轮末位段依次为：攻速慢者 → 迟缓者（§5.1 弱化优先于攻速档）");

            engine.EndCurrentTurn(); // E1
            engine.EndCurrentTurn(); // E2
            engine.EndCurrentTurn(); // P1 → RoundEnd
            Assert.AreEqual(CombatEngine.Phase.RoundEnd, engine.CurrentPhase);
            engine.ResolveRoundEnd();
            Assert.AreEqual(2, engine.Round);
            Assert.AreEqual(new[] { "E1", "E2", "P1" }, OrderIds(engine).ToArray(),
                "第 2 轮攻速档失效，但迟缓者仍每轮垫底");
        }

        [Test]
        public void Order_LegendaryInitiativePlusOne_EveryRound()
        {
            var p1 = Player("P1", 8, 7, 11, 10, AttackSpeedTier.Legendary); // 7+1=8
            var e1 = Enemy("E1", 6, 8, index: 1);
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();
            Assert.AreEqual("P1", engine.CurrentActor.Id,
                "8 对 8 同值：玩家先于敌人（+20% 档的每轮 +1 已计入先手值）");

            var p2 = Player("P2", 8, 6, 12, 10, AttackSpeedTier.Legendary); // 6+1=7 < 8
            var engine2 = new CombatEngine(new List<Combatant> { p2, e1 }, new FixedRandom());
            engine2.BeginCombat();
            Assert.AreEqual("E1", engine2.CurrentActor.Id, "+1 后仍 7 < 8，敌人先行");
        }

        // —— 行动与防御（§5.1）——

        [Test]
        public void Defend_ReducesHitByOne_CanReachZero()
        {
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 6, 5);
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();

            Assert.AreEqual("P1", engine.CurrentActor.Id);
            engine.SubmitPlayerDefend();
            Assert.AreEqual("E1", engine.CurrentActor.Id);
            engine.EnqueueHit(e1, p1, DamageDomain.Body, 1); // 防御 −1 → 0
            engine.EndCurrentTurn();
            Assert.AreEqual(CombatEngine.Phase.RoundEnd, engine.CurrentPhase);

            var summary = engine.BuildRoundEndSummary();
            Assert.AreEqual(0, summary.Count, "1 点伤害被防御姿态压到 0，不入待结算");
            engine.ResolveRoundEnd();
            Assert.AreEqual(20, p1.Attributes.BodyPool, "零伤害不扣属性（力8+敏12=20）");

            // 第 2 轮防御已解除：3 点全额入队
            Assert.AreEqual("P1", engine.CurrentActor.Id, "第 2 轮先手重排");
            engine.SubmitPlayerItem();
            engine.EnqueueHit(e1, p1, DamageDomain.Body, 3);
            engine.EndCurrentTurn();
            var summary2 = engine.BuildRoundEndSummary();
            Assert.AreEqual(1, summary2.Count);
            Assert.AreEqual(3, summary2[0].Amount, "防御姿态轮末解除，第 2 轮全额承伤");
            engine.ResolveRoundEnd();
            Assert.AreEqual(17, p1.Attributes.BodyPool, "第 2 轮全额承伤 3 点（20→17）");
        }

        // —— 轮末统一结算（§5.2.2）——

        [Test]
        public void RoundEnd_AggregatesPerDomain_AndAppliesAllocation()
        {
            var p1 = Player("P1", 9, 9, 9, 9);
            var e1 = Enemy("E1", 6, 5, index: 1);
            var e2 = Enemy("E2", 6, 4, index: 2);
            var engine = new CombatEngine(new List<Combatant> { p1, e1, e2 }, new FixedRandom());
            engine.BeginCombat(); // 序：P1(9), E1(5), E2(4)

            engine.SubmitPlayerItem(); // P1 行动
            engine.EnqueueHit(e1, p1, DamageDomain.Body, 2);
            engine.EndCurrentTurn();
            engine.EnqueueHit(e2, p1, DamageDomain.Body, 2);
            engine.EndCurrentTurn();

            var summary = engine.BuildRoundEndSummary();
            Assert.AreEqual(1, summary.Count);
            Assert.AreEqual(4, summary[0].Amount, "两笔 2 点物理伤汇总为 4（§5.2.2 轮末统一分配）");

            engine.SubmitAllocation("P1", DamageDomain.Body, 4, 0); // 全压力量
            Assert.IsTrue(engine.AllocationSubmitted("P1", DamageDomain.Body));
            engine.ResolveRoundEnd();

            Assert.AreEqual(5, p1.Attributes.Get(AttributeKind.Strength), "显式分配：4 点全扣力量（9→5）");
            Assert.AreEqual(9, p1.Attributes.Get(AttributeKind.Agility));
        }

        [Test]
        public void RoundEnd_DefaultAllocation_WhenPlayerDoesNotSubmit()
        {
            var p1 = Player("P1", 9, 9, 9, 9);
            var e1 = Enemy("E1", 6, 5);
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();
            engine.SubmitPlayerItem();
            engine.EnqueueHit(e1, p1, DamageDomain.Mind, 3);
            engine.EndCurrentTurn();
            engine.BuildRoundEndSummary();
            engine.ResolveRoundEnd(); // 未提交分配 → 默认均摊（奇数点落域内第一项）

            Assert.AreEqual(7, p1.Attributes.Get(AttributeKind.Wit), "默认均摊：3=智2+神1（奇数落域内第一项）");
            Assert.AreEqual(8, p1.Attributes.Get(AttributeKind.Sanity));
        }

        [Test]
        public void RoundEnd_ShieldConsumedPerHit_InHitOrder()
        {
            var p1 = Player("P1", 9, 9, 9, 9);
            p1.Attributes.AddShield(1);
            p1.Attributes.AddShield(1); // 两支止痛针剂
            var e1 = Enemy("E1", 6, 5);
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();

            engine.SubmitPlayerItem();
            engine.EnqueueHit(e1, p1, DamageDomain.Body, 3);
            engine.EnqueueHit(e1, p1, DamageDomain.Mind, 2);
            engine.EndCurrentTurn();

            var summary = engine.BuildRoundEndSummary();
            Assert.AreEqual(2, p1.Attributes.ShieldAccountUsed, "两笔充能各吸收 1（按命中顺序耗充能）");
            Assert.AreEqual(0, p1.Attributes.ShieldPool);
            int body = 0, mind = 0;
            foreach (var s in summary)
            {
                if (s.Domain == DamageDomain.Body) body = s.Amount;
                else mind = s.Amount;
            }
            Assert.AreEqual(2, body, "第一笔 3 吸 1 余 2");
            Assert.AreEqual(1, mind, "第二笔 2 吸 1 余 1");

            engine.ResolveRoundEnd();
            Assert.AreEqual(16, p1.Attributes.BodyPool);
            Assert.AreEqual(17, p1.Attributes.MindPool);
        }

        [Test]
        public void LethalQueue_PlayerStillCompletesScheduledActionThisRound()
        {
            var p1 = Player("P1", 8, 12, 8, 8, teamOrder: 0); // 先手 12
            var p2 = Player("P2", 8, 6, 10, 12, teamOrder: 1); // 后手 6
            var e1 = Enemy("E1", 6, 9, index: 1);
            var engine = new CombatEngine(new List<Combatant> { p1, p2, e1 }, new FixedRandom());
            engine.BeginCombat(); // 序：P1(12), E1(9), P2(6)

            int damage = engine.SubmitPlayerAttack(e1);
            Assert.Greater(damage, 0);
            Assert.AreEqual("E1", engine.CurrentActor.Id);

            engine.EnqueueHit(e1, p1, DamageDomain.Body, 99); // E1 对 P1 灌致命伤（入队不即时）
            engine.EndCurrentTurn();

            Assert.AreEqual("P2", engine.CurrentActor.Id, "P1 的死只在轮末结算，本轮已排行动照常轮到");
            int damage2 = engine.SubmitPlayerAttack(e1); // P2 仍能行动
            Assert.Greater(damage2, 0);

            Assert.AreEqual(CombatEngine.Phase.RoundEnd, engine.CurrentPhase);
            engine.BuildRoundEndSummary();
            engine.ResolveRoundEnd();

            Assert.IsFalse(p1.IsAlive, "轮末结算后 P1 死亡（同域归零）");
            Assert.IsTrue(p2.IsAlive);
            Assert.IsFalse(engine.IsOver, "仍有存活的 P2 与敌人 E1，战斗继续");
            Assert.AreEqual(2, engine.Round);
        }

        [Test]
        public void PlayerVsPlayer_DamageGoesToQueue_NotHp()
        {
            var p1 = Player("P1", 8, 12, 8, 8);
            var p2 = Player("P2", 8, 6, 10, 12, teamOrder: 1);
            var e1 = Enemy("E1", 6, 1);
            var engine = new CombatEngine(new List<Combatant> { p1, p2, e1 }, new FixedRandom());
            engine.BeginCombat(); // P1(12) → P2(6) → E1(1)

            int queued = engine.SubmitPlayerAttack(p2); // 亮牌场景：玩家对玩家
            Assert.AreEqual(2, queued);
            Assert.AreEqual(14, p2.Attributes.BodyPool, "对玩家的伤害入队，轮末才扣（力8+敏6=14）");
            Assert.AreEqual("P2", engine.CurrentActor.Id);
            engine.SubmitPlayerItem();
            engine.EnqueueHit(e1, p1, DamageDomain.Body, 2);
            engine.EndCurrentTurn();
            Assert.AreEqual(CombatEngine.Phase.RoundEnd, engine.CurrentPhase);
            engine.BuildRoundEndSummary();
            engine.ResolveRoundEnd();
            Assert.AreEqual(12, p2.Attributes.BodyPool, "轮末统一扣除（14→12）");
            Assert.AreEqual(18, p1.Attributes.BodyPool);
        }

        [Test]
        public void TraitHooks_ModifyDamageOnBothSides()
        {
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 12, 5);
            e1.IncomingDamage = (source, amount) => amount - 2 < 1 ? 1 : amount - 2; // 石壳：物理恒 −2 至少 1
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();
            int damage = engine.SubmitPlayerAttack(e1);
            Assert.AreEqual(1, damage, "3 点伤害被石壳压到至少 1");
            Assert.AreEqual(11, e1.EnemyHp);
        }

        // —— 撤离与终局（§5.1 / 急速清场）——

        [Test]
        public void Flee_Success_WhenAllPursuersFailCheck()
        {
            var p1 = Player("P1", 8, 9, 10, 9);
            var e1 = Enemy("E1", 6, 5);
            var random = new FixedRandom { Forced = 3 }; // 双方都掷 3 → 平分算敌检定失败
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, random);
            engine.BeginCombat();

            var outcome = engine.SubmitPlayerFlee();
            Assert.IsTrue(outcome.Escaped, "9+3=12 vs 5+3=8：追击失败，脱离成功");
            Assert.IsTrue(engine.IsOver);
            Assert.AreEqual("P1", engine.EscapedPlayerId);
            Assert.IsTrue(p1.Fled);
        }

        [Test]
        public void Flee_Failure_KeepsCombatAlive()
        {
            var p1 = Player("P1", 8, 9, 10, 9);
            var e1 = Enemy("E1", 6, 12); // 敏捷压制：E1 先行
            var random = new FixedRandom { Forced = 3 }; // 12+3=15 > 9+3=12 → 追击成功
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, random);
            engine.BeginCombat();

            Assert.AreEqual("E1", engine.CurrentActor.Id, "敌人敏捷压制先行");
            engine.EnqueueHit(e1, p1, DamageDomain.Body, 2);
            engine.EndCurrentTurn();

            var outcome = engine.SubmitPlayerFlee();
            Assert.IsFalse(outcome.Escaped);
            Assert.AreEqual("E1", outcome.BlockerId);
            Assert.IsFalse(engine.IsOver, "撤离失败耗 1 回合，战斗继续");
            Assert.IsFalse(p1.Fled);
            Assert.AreEqual(CombatEngine.Phase.RoundEnd, engine.CurrentPhase, "P1 是本轮末位，撤离失败后直接进轮末结算");

            engine.BuildRoundEndSummary();
            engine.ResolveRoundEnd();
            Assert.AreEqual(2, engine.Round);
            Assert.AreEqual("E1", engine.CurrentActor.Id, "第 2 轮敌人仍先行，战斗继续");
        }

        [Test]
        public void SwiftClear_Flag_OnlyWhenBattleEndsWithinTwoRounds()
        {
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 2, 5);
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();
            engine.SubmitPlayerAttack(e1); // 力 8 修正 +1 + 武器 1 = 2 ≥ 2 → 一击致死
            Assert.IsTrue(engine.IsOver);
            Assert.IsTrue(engine.SwiftClear, "2 轮内结束 → 急速清场（§5.1，运行时兑 +30 秒）");

            var p2 = Player("P2", 8, 12, 8, 8);
            var e2 = Enemy("E2", 12, 5);
            var engine2 = new CombatEngine(new List<Combatant> { p2, e2 }, new FixedRandom());
            engine2.BeginCombat();
            int guard = 0;
            while (!engine2.IsOver && guard++ < 12)
            {
                engine2.SubmitPlayerAttack(e2); // 每轮 2 点，6 轮打死 12 血敌人
                if (engine2.IsOver) break;
                engine2.EnqueueHit(e2, p2, DamageDomain.Body, 1);
                engine2.EndCurrentTurn(); // E2 行动完 → RoundEnd
                engine2.BuildRoundEndSummary();
                engine2.ResolveRoundEnd();
            }
            Assert.IsTrue(engine2.IsOver, "守卫循环内必须打完（" + guard + " 轮）");
            Assert.GreaterOrEqual(engine2.Round, 3, "12 血对 2 点输出需要 6 轮");
            Assert.IsFalse(engine2.SwiftClear, "超过 2 轮结束不触发急速清场");
        }

        [Test]
        public void EnemyDeath_MidRound_RemovedFromTurnOrder()
        {
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 2, 9, index: 1);
            var e2 = Enemy("E2", 6, 5, index: 2);
            var engine = new CombatEngine(new List<Combatant> { p1, e1, e2 }, new FixedRandom());
            engine.BeginCombat(); // 序：P1(12), E1(9), E2(5)

            engine.SubmitPlayerAttack(e1); // 力 8 修正 +1 + 武器 1 = 2 ≥ 2 → 一击致死
            Assert.AreEqual("E2", engine.CurrentActor.Id, "轮到 E1 的位次时已死亡，自动跳过");
        }

        // —— Job5 引擎扩展（2026-10-21）——

        [Test]
        public void AddUnit_Summon_JoinsNextRoundOrder()
        {
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 20, 9, index: 1);
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat(); // 序：P1(12), E1(9)

            var rat = Enemy("S1", 5, 4, index: 100);
            engine.AddUnit(rat); // 召唤入场：不占当前轮位次

            engine.SubmitPlayerAttack(e1); // P1 行动 → 轮到 E1
            engine.EndCurrentTurn();       // E1 收尾 → 进轮末
            engine.BuildRoundEndSummary();
            engine.ResolveRoundEnd();      // 进第 2 轮重排（从 Units 取，召唤体纳入）

            bool inOrder = false;
            foreach (var u in engine.CurrentOrder) if (u == rat) { inOrder = true; break; }
            Assert.IsTrue(inOrder, "召唤体自下一轮起参与先手排序");
            Assert.AreEqual(2, engine.Round);
        }

        [Test]
        public void OnDied_FiresOnce_OnEnemyHpReachingZero()
        {
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 2, 9, index: 1);
            int diedCount = 0;
            Combatant diedArg = null;
            e1.OnDied = dead => { diedCount++; diedArg = dead; };
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();

            engine.SubmitPlayerAttack(e1);
            Assert.AreEqual(1, diedCount, "死亡触发恰好一次");
            Assert.AreSame(e1, diedArg, "回调收到死亡单位本体");
        }

        [Test]
        public void OnDied_ReviveInCallback_CombatNotFinished()
        {
            // 躲债（H04）：OnDied 回调内复活（hp 置回 1）——引擎的终局判定在回调之后，不误终
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 2, 9, index: 1);
            e1.OnDied = dead => { dead.EnemyHp = 1; };
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();

            engine.SubmitPlayerAttack(e1);
            Assert.IsFalse(engine.IsOver, "回调内复活后战斗不应结束");
            Assert.IsTrue(e1.IsAlive);
        }

        [Test]
        public void Stunned_SkipConsumesImmediately_EitherTurnOrder()
        {
            // 玩家被束缚：行动位轮到时跳过一次即解除（与敌先后手无关——织网语义）
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 20, 9, index: 1);
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();

            p1.Stunned = true;
            Assert.AreEqual("E1", engine.CurrentActor.Id, "P1 被束缚跳过，直接轮到 E1");
            Assert.IsFalse(p1.Stunned, "束缚在被跳过瞬间消耗（一回合语义）");
        }

        [Test]
        public void ForceEvenSplit_OverridesSubmittedAllocation()
        {
            // 封蜡（G03）：玩家提交了偏向分配也被忽略、强制均摊
            var p1 = Player("P1", 9, 9, 9, 9);
            var e1 = Enemy("E1", 20, 5, index: 1); // 先手低于玩家
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat(); // 序：P1(9 先手), E1(5)

            engine.SubmitPlayerAttack(e1);          // P1 行动 → 轮到 E1（不设防御姿态，免减伤干扰）
            engine.EnqueueHit(e1, p1, DamageDomain.Body, 5); // E1 攻击入队
            engine.EndCurrentTurn();              // E1 收尾 → 进轮末
            engine.BuildRoundEndSummary();
            engine.SubmitAllocation(p1.Id, DamageDomain.Body, 5, 0); // 偏向分配（全压力量）
            p1.ForceEvenSplit = true; // 封蜡：提交的分配被作废
            engine.ResolveRoundEnd();

            // 均摊 5 → 力/敏各承受 3/2（守恒分配）；偏向 5/0 被忽略
            Assert.LessOrEqual(System.Math.Abs(
                p1.Attributes.Get(AttributeKind.Strength) - p1.Attributes.Get(AttributeKind.Agility)), 1,
                "封蜡强制均摊：域内两项差值不超过 1（5 点拆 3/2）");
            Assert.AreEqual(9 + 9 - 5, p1.Attributes.Get(AttributeKind.Strength) + p1.Attributes.Get(AttributeKind.Agility),
                "总扣血 = 5（护盾 0）");
        }

        [Test]
        public void EnqueueHit_AppliesSourceOutgoingHook()
        {
            // 链合/眼红口径：敌→玩家伤害过来源 OutgoingDamage 钩子加成
            var p1 = Player("P1", 8, 12, 8, 8);
            var e1 = Enemy("E1", 20, 9, index: 1);
            e1.OutgoingDamage = (target, amount) => amount + 2; // 链合 +2 模拟
            var engine = new CombatEngine(new List<Combatant> { p1, e1 }, new FixedRandom());
            engine.BeginCombat();

            engine.EnqueueHit(e1, p1, DamageDomain.Body, 3);
            var s = engine.BuildRoundEndSummary();
            Assert.AreEqual(5, s[0].Amount, "EnqueueHit 过来源输出钩子：3+2=5");
        }
    }
}
