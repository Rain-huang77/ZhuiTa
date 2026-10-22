using NUnit.Framework;
using FallTower.Core;

namespace FallTower.Tests
{
    // Core 属性与恢复规则单元测试（DEVELOPMENT §6 门槛：受伤分配守恒、恢复上限、次数限制、死亡判定）。
    // 数值锚点取 V2.0(3)：总点数 36、单项 12、短休恢复 2 次/层×1 点、药膏 2/个、回响泉 2/局各 +2 神志、
    // 治疗账户上限 24（短休14+药膏6+回响泉4）、护盾账户 ≤6、重分配守恒免费、检定只取 8/11/18 三档。
    public class PlayerAttributesTests
    {
        private static AttributeRules MakeRules()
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
                DefaultProfile = new[] { 9, 9, 9, 9 }, // 灰盒均衡档（正式版由出身表覆盖）
            };
        }

        private static PlayerAttributes Fresh() => new PlayerAttributes(MakeRules());

        private static int Lost(DamageResult r) => -(r.Deltas[0] + r.Deltas[1] + r.Deltas[2] + r.Deltas[3]);

        // —— 受伤分配 ——

        [Test]
        public void Damage_DefaultAllocation_ConservesAmount()
        {
            var a = Fresh();
            var r = a.ApplyDamage(DamageDomain.Body, 5);
            Assert.AreEqual(5, r.Absorbed, "默认均摊必须全额吸收（池有余量时）");
            Assert.AreEqual(5, Lost(r), "扣减总量守恒");
            Assert.AreEqual(6, a.Get(AttributeKind.Strength), "奇数点落域内第一项（5=力3+敏2）");
            Assert.AreEqual(7, a.Get(AttributeKind.Agility));
        }

        [Test]
        public void Damage_MindDomain_HitsWitAndSanity()
        {
            var a = Fresh();
            var r = a.ApplyDamage(DamageDomain.Mind, 3);
            Assert.AreEqual(3, r.Absorbed);
            Assert.AreEqual(7, a.Get(AttributeKind.Wit));
            Assert.AreEqual(8, a.Get(AttributeKind.Sanity));
            Assert.AreEqual(9, a.Get(AttributeKind.Strength), "精神伤不得越域扣身体");
        }

        [Test]
        public void Damage_Overkill_ClampsAtDomainPoolAndKills()
        {
            var a = Fresh();
            var r = a.ApplyDamage(DamageDomain.Body, 99);
            Assert.AreEqual(18, r.Absorbed, "吸收上限=域池剩余（9+9）");
            Assert.IsTrue(r.Killed);
            Assert.IsTrue(a.IsDead);
            Assert.AreEqual(9, a.Get(AttributeKind.Wit), "身体域击穿不影响精神域");
        }

        [Test]
        public void Damage_ExplicitAllocation_SpillsOnClamp()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 8, new[] { 8, 0 }); // 力 9→1
            Assert.AreEqual(1, a.Get(AttributeKind.Strength));

            var r = a.ApplyDamage(DamageDomain.Body, 4, new[] { 4, 0 }); // 力只剩 1：溢量流向敏捷
            Assert.AreEqual(4, r.Absorbed, "钳 0 溢量必须流向域内另一项（不浪费）");
            Assert.AreEqual(0, a.Get(AttributeKind.Strength));
            Assert.AreEqual(6, a.Get(AttributeKind.Agility));
            Assert.IsTrue(r.Weakened, "力从 1 跌到 0 应报弱化");
            Assert.IsFalse(r.Killed, "域内留敏 6 不死（§4.1 域内只要留 1 点就不死）");
        }

        [Test]
        public void Damage_ZeroOrNegative_IsNoOp()
        {
            var a = Fresh();
            var r = a.ApplyDamage(DamageDomain.Body, 0);
            Assert.AreEqual(0, r.Absorbed);
            Assert.AreEqual(18, a.BodyPool);
        }

        [Test]
        public void Damage_DiedEventFiresOnce()
        {
            var a = Fresh();
            int diedCount = 0;
            a.Died += () => diedCount++;
            a.ApplyDamage(DamageDomain.Body, 99);
            a.ApplyDamage(DamageDomain.Body, 99); // 尸体上再打不重复触发
            Assert.AreEqual(1, diedCount);
        }

        // —— 恢复通道 ——

        [Test]
        public void Rest_TwicePerLayer_ThenRefused_UntilNewLayer()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 3); // 力 7 敏 8
            var r1 = a.Rest(AttributeKind.Strength);
            Assert.IsTrue(r1.Success);
            Assert.AreEqual(1, r1.Gained);
            Assert.AreEqual(8, a.Get(AttributeKind.Strength));

            var r2 = a.Rest(AttributeKind.Agility);
            Assert.IsTrue(r2.Success, "同层第二次短休恢复成立（§12.1 每层最多 2 次）");
            Assert.AreEqual(1, r2.Gained);
            Assert.AreEqual(9, a.Get(AttributeKind.Agility));

            var r3 = a.Rest(AttributeKind.Agility);
            Assert.IsFalse(r3.Success, "同层第三次必须被拒");
            Assert.AreEqual(0, r3.Gained);

            a.BeginNewLayer();
            a.ApplyDamage(DamageDomain.Body, 2);
            var r4 = a.Rest(AttributeKind.Agility);
            Assert.IsTrue(r4.Success, "新层恢复资格恢复且不结转（§12.2）");
            Assert.AreEqual(1, r4.Gained);
        }

        [Test]
        public void Rest_CapsAtInitialMax()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 1);
            var r = a.Rest(AttributeKind.Strength);
            Assert.AreEqual(1, r.Gained); // 8→9 满血
            var r2 = a.Rest(AttributeKind.Strength);
            Assert.IsTrue(r2.Success, "满血恢复算玩家自己的浪费，不算规则拒绝");
            Assert.AreEqual(0, r2.Gained);
            Assert.AreEqual(0, a.RestUsesRemainingThisLayer, "浪费那次仍占次数");
            Assert.AreEqual(1, a.Budget.Used, "第一次恢复的 1 点入账；满血浪费的那次不烧账户");

            a.BeginNewLayer();
            var r3 = a.Rest(AttributeKind.Strength);
            Assert.AreEqual(0, r3.Gained, "单项不得超出身初始上限（重分配亦守此界，§12.4）");
        }

        [Test]
        public void Salve_CrossDomain_SplitsByTargets()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 4); // 力 7 敏 7
            a.ApplyDamage(DamageDomain.Mind, 2); // 智 8 神 8
            var r = a.ApplySalve(new[] { AttributeKind.Strength, AttributeKind.Sanity });
            Assert.AreEqual(2, r.Gained, "药膏 2 点可跨域（§7.2 C01）");
            Assert.AreEqual(8, a.Get(AttributeKind.Strength));
            Assert.AreEqual(9, a.Get(AttributeKind.Sanity));
            Assert.AreEqual(2, a.Budget.Used, "药膏计入全局治疗账户");
        }

        [Test]
        public void Salve_SingleTarget_TakesBothPoints()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Mind, 4); // 智 7 神 7
            var r = a.ApplySalve(new[] { AttributeKind.Wit });
            Assert.AreEqual(2, r.Gained);
            Assert.AreEqual(9, a.Get(AttributeKind.Wit));
        }

        [Test]
        public void EchoSpring_TwoPerMatch_ThenRefused()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Mind, 4); // 智 7 神 7
            Assert.IsTrue(a.DrinkEchoSpring().Success);
            Assert.AreEqual(9, a.Get(AttributeKind.Sanity), "回响泉只加神志（R2）");
            a.ApplyDamage(DamageDomain.Mind, 2);
            Assert.IsTrue(a.DrinkEchoSpring().Success);
            var r3 = a.DrinkEchoSpring();
            Assert.IsFalse(r3.Success, "第三泉必须被拒（每局最多 2 处）");
            Assert.AreEqual(0, r3.Gained);
        }

        // —— 全局治疗账户（§7.7.1：短休 14 + 药膏 6 + 回响泉 4 = 24）——

        [Test]
        public void Recovery_GlobalCapTwentyFour_BlocksOverflow()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 17); // 力 0 敏 1（域内留 1 点不死）
            a.ApplyDamage(DamageDomain.Mind, 17); // 智 0 神 1

            var targets = new[]
            {
                AttributeKind.Strength, AttributeKind.Agility, AttributeKind.Wit, AttributeKind.Sanity,
            };
            int rested = 0;
            for (int layer = 0; layer < 7; layer++)
            {
                for (int use = 0; use < 2; use++)
                {
                    var r = a.Rest(targets[(layer * 2 + use) % 4]);
                    Assert.IsTrue(r.Success, "第 " + (layer + 1) + " 层第 " + (use + 1) + " 次短休恢复应成立");
                    rested += r.Gained;
                }
                a.BeginNewLayer();
            }
            Assert.AreEqual(14, rested, "7 层短休恢复=14 点（§12.1 每层 2 次）");

            Assert.AreEqual(2, a.DrinkEchoSpring().Gained);
            Assert.AreEqual(2, a.DrinkEchoSpring().Gained, "2 泉=4 点");

            for (int i = 0; i < 3; i++)
            {
                var r = a.ApplySalve(new[] { AttributeKind.Strength, AttributeKind.Wit });
                Assert.AreEqual(2, r.Gained, "第 " + (i + 1) + " 个药膏应全额恢复（账户尚有余量）");
            }

            Assert.AreEqual(24, a.Budget.Used, "治疗账户正好用满 24 点（短休14+药膏6+回响泉4）");
            Assert.AreEqual(0, a.Budget.Remaining);

            var over = a.ApplySalve(new[] { AttributeKind.Strength, AttributeKind.Wit });
            Assert.IsFalse(over.Success, "账户耗尽后药膏必须被拒（限购是让暗手不可逆的护栏，附录 C.6）");
            Assert.AreEqual(0, over.Gained);
        }

        [Test]
        public void Recovery_FullTarget_WastesAttempt_WithSuccess()
        {
            var a = Fresh(); // 满血
            var r = a.Rest(AttributeKind.Strength);
            Assert.IsTrue(r.Success, "满血休息算玩家自己的浪费，不算规则拒绝");
            Assert.AreEqual(0, r.Gained);
            Assert.AreEqual(0, a.Budget.Used, "未落到属性上的点数不烧账户");
        }

        [Test]
        public void Recovery_DeadPlayer_CannotRecover()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 99);
            Assert.IsTrue(a.IsDead);
            Assert.IsFalse(a.Rest(AttributeKind.Strength).Success, "死亡即出局，无复活路径（§附录 A）");
            Assert.IsFalse(a.ApplySalve(new[] { AttributeKind.Wit }).Success);
            Assert.IsFalse(a.DrinkEchoSpring().Success);
        }

        // —— 护盾账户（§7.7.1 护盾另账，与治疗分账）——

        [Test]
        public void Shield_AbsorbsNextHit_ThenChargeConsumed()
        {
            var a = Fresh();
            Assert.IsTrue(a.AddShield(1));
            var r = a.ApplyDamage(DamageDomain.Body, 3);
            Assert.AreEqual(1, r.Shielded, "止痛针剂式充能吸收 1 点");
            Assert.AreEqual(2, r.Absorbed, "其余 2 点入属性扣减");
            Assert.AreEqual(16, a.BodyPool);

            var r2 = a.ApplyDamage(DamageDomain.Body, 3);
            Assert.AreEqual(0, r2.Shielded, "充能只作用一次，命中即耗");
            Assert.AreEqual(3, r2.Absorbed);
            Assert.AreEqual(1, a.ShieldAccountUsed);
        }

        [Test]
        public void Shield_Account_CapsAtSix_ThenInert()
        {
            var a = Fresh();
            for (int i = 0; i < 4; i++) Assert.IsTrue(a.AddShield(2), "蜡盾式充能可先叠放");

            for (int hit = 0; hit < 3; hit++)
            {
                var r = a.ApplyDamage(DamageDomain.Mind, 3);
                Assert.AreEqual(2, r.Shielded, "第 " + (hit + 1) + " 次受击应吸收 2");
                Assert.AreEqual(1, r.Absorbed);
            }
            Assert.AreEqual(6, a.ShieldAccountUsed, "护盾账户上限 6（针剂1×2+蜡盾2×2）");

            var dry = a.ApplyDamage(DamageDomain.Mind, 3);
            Assert.AreEqual(0, dry.Shielded, "账户耗尽后剩余充能不再生效");
            Assert.AreEqual(3, dry.Absorbed);
            Assert.IsFalse(a.AddShield(1), "账户干涸后授予被拒");
        }

        [Test]
        public void Shield_DeadPlayer_CannotGrantShield()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 99);
            Assert.IsFalse(a.AddShield(2), "死亡即出局");
        }

        // —— 平台休整·域内重分配（§12.4：免费、守恒、不超上限）——

        [Test]
        public void Redistribute_RebalancesWithinDomain_Conserved()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 5); // 力 6 敏 7（池 13）
            var r = a.Redistribute(DamageDomain.Body, 8, 5);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(8, a.Get(AttributeKind.Strength));
            Assert.AreEqual(5, a.Get(AttributeKind.Agility));
            Assert.AreEqual(13, a.BodyPool, "域池合计守恒");
            Assert.AreEqual(18, a.MindPool, "重分配不得跨域");
        }

        [Test]
        public void Redistribute_RefusesRuleBreaks()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 5); // 力 6 敏 7（池 13）

            var sum = a.Redistribute(DamageDomain.Body, 9, 5);
            Assert.IsFalse(sum.Success, "合计 14 ≠ 13 必须拒绝（不产生点数）");

            var over = a.Redistribute(DamageDomain.Body, 10, 3);
            Assert.IsFalse(over.Success, "单项 10 > 出身上限 9 必须拒绝");

            var neg = a.Redistribute(DamageDomain.Body, -1, 14);
            Assert.IsFalse(neg.Success, "负值必须拒绝");

            Assert.AreEqual(6, a.Get(AttributeKind.Strength), "失败的分配不得改动现值");
            Assert.AreEqual(7, a.Get(AttributeKind.Agility));
        }

        [Test]
        public void Redistribute_IsFreeAction_NoRecoveryBudgetUse()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 5);
            a.Redistribute(DamageDomain.Body, 7, 6);
            Assert.AreEqual(0, a.Budget.Used, "重分配是免费动作，不进治疗账户（§12.4）");
        }

        // —— 伤害公式（§5.2.1 修正表 / §5.2.3 精神软上限）——

        [Test]
        public void DamageMath_AttributeModifierBands()
        {
            Assert.AreEqual(-1, DamageMath.AttributeModifier(0));
            Assert.AreEqual(-1, DamageMath.AttributeModifier(3));
            Assert.AreEqual(0, DamageMath.AttributeModifier(4));
            Assert.AreEqual(0, DamageMath.AttributeModifier(7));
            Assert.AreEqual(1, DamageMath.AttributeModifier(8));
            Assert.AreEqual(1, DamageMath.AttributeModifier(10));
            Assert.AreEqual(2, DamageMath.AttributeModifier(11));
            Assert.AreEqual(2, DamageMath.AttributeModifier(12));
        }

        [Test]
        public void DamageMath_PhysicalFormula_AtLeastOne()
        {
            Assert.AreEqual(3, DamageMath.Physical(1, 12), "铁剑（威力1）+ 力 12 修正 +2 = 3");
            Assert.AreEqual(1, DamageMath.Physical(0, 7), "徒手（0）+ 力 7 修正 0 → 至少 1（W01 红线）");
            Assert.AreEqual(1, DamageMath.Physical(0, 2), "力残值 2 修正 -1 → 钳 1");
            Assert.AreEqual(3, DamageMath.Physical(0, 9, 2), "多用匕首（0）+ 力 9 修正 +1 + 强化 +2 = 3");
            Assert.AreEqual(6, DamageMath.Physical(4, 11), "传说断骨枷刃（4）+ 力 11 修正 +2 = 6（§6.6 终局输出原料）");
            Assert.AreEqual(8, DamageMath.Physical(4, 11, 0, 2), "再加词条 +2 = 8（§6.6 传说档单人上限）");
        }

        [Test]
        public void DamageMath_SpiritFormula_SoftCapFour()
        {
            Assert.AreEqual(2, DamageMath.Spirit(1, 9), "低语面具（媒介1）+ 神 9 修正 +1 = 2");
            Assert.AreEqual(4, DamageMath.Spirit(2, 11), "蜡人裂缝镜（媒介2）+ 神 11 修正 +2 → 软上限 4 截断");
            Assert.AreEqual(1, DamageMath.Spirit(-1, 12), "神秘学家残缺面具（媒介-1）+ 神 12 修正 +2 = 1（§5.5 特例）");
            Assert.AreEqual(0, DamageMath.Spirit(1, 2), "神残值 2 修正 -1 → 下限 0");
        }

        // —— 检定门槛（§4.2 红线 4：只允许 8/11/18 三档）——

        [Test]
        public void CheckGates_OnlyThreeTiers()
        {
            Assert.AreEqual(8, CheckGates.Basic);
            Assert.AreEqual(11, CheckGates.Expert);
            Assert.AreEqual(18, CheckGates.Extreme);
        }

        [Test]
        public void CheckGates_Evaluate_PassFailShortfall()
        {
            var pass = CheckGates.Evaluate(9, CheckGates.Basic);
            Assert.IsTrue(pass.Passed, "智 9 过基础档 8");
            Assert.AreEqual(0, pass.Shortfall);

            var fail = CheckGates.Evaluate(7, CheckGates.Basic);
            Assert.IsFalse(fail.Passed, "智 7 过不了基础档 8（模糊诗句档）");
            Assert.AreEqual(1, fail.Shortfall);

            var cursed = CheckGates.Evaluate(9, CheckGates.Expert + 2);
            Assert.IsFalse(cursed.Passed, "诅咒错乱把专家档门槛 +2：智 9 过不了 13");

            var buffed = CheckGates.Evaluate(10, CheckGates.Expert, 2);
            Assert.IsTrue(buffed.Passed, "运动员爆发力：力 10 按 +2 计当 12 用过专家档 11");
        }

        // —— 红线与接力 ——

        [Test]
        public void Rules_TotalPointsMustMatchProfile()
        {
            var rules = MakeRules();
            rules.DefaultProfile = new[] { 9, 9, 9, 8 }; // 35 ≠ 36
            var problems = rules.Validate();
            Assert.IsNotEmpty(problems, "总点数偏离必须报红线（§4.2 红线 1）");
        }

        [Test]
        public void Rules_SingleAttrExceedsCap()
        {
            var rules = MakeRules();
            rules.DefaultProfile = new[] { 13, 8, 8, 7 }; // 单项 13 > 12
            Assert.IsNotEmpty(rules.Validate());
        }

        [Test]
        public void Rules_RejectsInvalidRestAndShield()
        {
            var rules = MakeRules();
            rules.RestUsesPerLayer = 0;
            Assert.IsNotEmpty(rules.Validate(), "短休恢复次数/层必须为正");

            rules = MakeRules();
            rules.ShieldCap = -1;
            Assert.IsNotEmpty(rules.Validate(), "护盾账户上限不能为负");
        }

        [Test]
        public void Rules_Valid_PassesValidation()
        {
            Assert.IsEmpty(MakeRules().Validate());
        }

        [Test]
        public void Constructor_RejectsInvalidRules()
        {
            var rules = MakeRules();
            rules.DefaultProfile = new[] { 1, 1, 1, 1 }; // 4 ≠ 36
            Assert.Throws<System.ArgumentException>(() => { new PlayerAttributes(rules); });
        }

        [Test]
        public void CrossSceneRestore_CarriesCurrentsBudgetSpringsAndShield()
        {
            var source = Fresh();
            source.ApplyDamage(DamageDomain.Body, 12);
            source.ApplyDamage(DamageDomain.Mind, 12);
            source.Rest(AttributeKind.Strength); // 用掉 1 点账户
            source.DrinkEchoSpring(); source.DrinkEchoSpring(); // 用掉 2 泉
            source.AddShield(2); source.AddShield(2);
            source.ApplyDamage(DamageDomain.Mind, 3); // 吸收 2 → 护盾账户 2，剩 1 笔充能
            var currents = source.SnapshotCurrents();
            int budgetUsed = source.Budget.Used;
            int springsUsed = source.EchoSpringsUsed;
            int shieldUsed = source.ShieldAccountUsed;
            var charges = source.SnapshotShieldCharges();

            var target = Fresh();
            target.RestoreCrossSceneState(currents, budgetUsed, springsUsed, shieldUsed, charges);

            for (int i = 0; i < 4; i++)
                Assert.AreEqual(currents[i], target.SnapshotCurrents()[i], "属性现值必须随层接力（下标 " + i + "）");
            Assert.AreEqual(budgetUsed, target.Budget.Used);
            Assert.AreEqual(0, target.EchoSpringsRemaining, "泉数按局接力，不随层重置");
            Assert.IsFalse(target.DrinkEchoSpring().Success, "接力后第三泉仍应被拒");
            Assert.AreEqual(shieldUsed, target.ShieldAccountUsed, "护盾账户随层接力");
            Assert.AreEqual(2, target.ShieldPool, "未耗充能随层接力");
        }

        [Test]
        public void CrossSceneRestore_ClampsHostileInput()
        {
            var a = Fresh();
            a.RestoreCrossSceneState(new[] { 99, -5, 9, 9 }, 9999, -7, 9999, new[] { -1, 5 });
            Assert.AreEqual(a.GetMax(AttributeKind.Strength), a.Get(AttributeKind.Strength), "越界钳回上限");
            Assert.AreEqual(0, a.Get(AttributeKind.Agility), "负值钳 0");
            CollectionAssert.AreEqual(new[] { 9, 0, 9, 9 }, a.SnapshotCurrents());
            Assert.AreEqual(a.Budget.Cap, a.Budget.Used, "账户越界钳回上限");
            Assert.AreEqual(6, a.ShieldAccountUsed, "护盾账户越界钳回上限 6");
            Assert.AreEqual(5, a.ShieldPool, "负值充能被丢弃、正值保留");
        }

        // —— 守恒抽查（多组数值回归，防后续改动破坏默认均摊的守恒不变量）——

        [Test]
        public void Damage_DefaultAllocation_ConservationAcrossAmounts()
        {
            int[] amounts = { 1, 2, 3, 4, 5, 6, 7, 10, 15, 17, 18, 19, 25 };
            foreach (int amount in amounts)
            {
                var a = Fresh();
                int pool = a.BodyPool;
                var r = a.ApplyDamage(DamageDomain.Body, amount);
                int expected = amount < pool ? amount : pool;
                Assert.AreEqual(expected, r.Absorbed, "amount=" + amount + " 的守恒被破坏");
                Assert.AreEqual(pool - r.Absorbed, a.BodyPool, "amount=" + amount + " 的域池扣减不守恒");
            }
        }
    }
}
