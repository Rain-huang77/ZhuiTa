using NUnit.Framework;
using FallTower.Core;

namespace FallTower.Tests
{
    // Core 属性与恢复规则单元测试（DEVELOPMENT §6 门槛：受伤分配守恒、恢复上限、次数限制、死亡判定）。
    // 数值锚点取 V2.0：总点数 36、单项 12、休息 1/层、药膏 2/个、回响泉 2/局各 +2 神志、治疗账户上限 17。
    public class PlayerAttributesTests
    {
        private static AttributeRules MakeRules()
        {
            return new AttributeRules
            {
                RestPointsPerLayer = 1,
                SalvePointsPerUse = 2,
                EchoSpringPoints = 2,
                EchoSpringLimitPerMatch = 2,
                GlobalRecoveryCap = 17,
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
        public void Rest_OncePerLayer_DomainChoice()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 3); // 力 7 敏 8
            var r1 = a.Rest(AttributeKind.Strength);
            Assert.IsTrue(r1.Success);
            Assert.AreEqual(1, r1.Gained);
            Assert.AreEqual(8, a.Get(AttributeKind.Strength));

            var r2 = a.Rest(AttributeKind.Agility);
            Assert.IsFalse(r2.Success, "同层第二次休息必须被拒（§12.2 每层 1 次）");
            Assert.AreEqual(0, r2.Gained);

            a.BeginNewLayer();
            var r3 = a.Rest(AttributeKind.Agility);
            Assert.IsTrue(r3.Success, "新层休息次数恢复");
            Assert.AreEqual(9, a.Get(AttributeKind.Agility));
        }

        [Test]
        public void Rest_CapsAtInitialMax()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 1);
            var r = a.Rest(AttributeKind.Strength);
            Assert.AreEqual(1, r.Gained); // 8→9
            a.BeginNewLayer();
            var r2 = a.Rest(AttributeKind.Strength);
            Assert.AreEqual(0, r2.Gained, "单项不得超出身初始上限（重分配亦守此界，§12.2）");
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

        // —— 全局治疗账户（§7.7.1：休息 7 + 药膏 6 + 回响泉 4 = 17）——

        [Test]
        public void Recovery_GlobalCapSeventeen_BlocksOverflow()
        {
            var a = Fresh();
            a.ApplyDamage(DamageDomain.Body, 12); // 力 3 敏 3
            a.ApplyDamage(DamageDomain.Mind, 12); // 智 3 神 3

            var restTargets = new[]
            {
                AttributeKind.Strength, AttributeKind.Agility, AttributeKind.Wit, AttributeKind.Sanity,
                AttributeKind.Strength, AttributeKind.Agility, AttributeKind.Wit,
            };
            int rested = 0;
            foreach (var target in restTargets)
            {
                var r = a.Rest(target);
                Assert.IsTrue(r.Success);
                rested += r.Gained;
                a.BeginNewLayer();
            }
            Assert.AreEqual(7, rested, "7 层休息=7 点");

            Assert.AreEqual(2, a.DrinkEchoSpring().Gained);
            Assert.AreEqual(2, a.DrinkEchoSpring().Gained, "2 泉=4 点");

            for (int i = 0; i < 3; i++)
            {
                var r = a.ApplySalve(new[] { AttributeKind.Strength, AttributeKind.Wit });
                Assert.AreEqual(2, r.Gained, "第 " + (i + 1) + " 个药膏应全额恢复（账户尚有余量）");
            }

            Assert.AreEqual(17, a.Budget.Used, "治疗账户正好用满 17 点");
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
        public void CrossSceneRestore_CarriesCurrentsBudgetAndSprings()
        {
            var source = Fresh();
            source.ApplyDamage(DamageDomain.Body, 12);
            source.ApplyDamage(DamageDomain.Mind, 12);
            source.Rest(AttributeKind.Strength); // 用掉 1 点账户
            source.DrinkEchoSpring(); source.DrinkEchoSpring(); // 用掉 2 泉
            var currents = source.SnapshotCurrents();
            int budgetUsed = source.Budget.Used;
            int springsUsed = source.EchoSpringsUsed;

            var target = Fresh();
            target.RestoreCrossSceneState(currents, budgetUsed, springsUsed);

            for (int i = 0; i < 4; i++)
                Assert.AreEqual(currents[i], target.SnapshotCurrents()[i], "属性现值必须随层接力（下标 " + i + "）");
            Assert.AreEqual(budgetUsed, target.Budget.Used);
            Assert.AreEqual(0, target.EchoSpringsRemaining, "泉数按局接力，不随层重置");
            var r = target.DrinkEchoSpring();
            Assert.IsFalse(r.Success, "接力后第三泉仍应被拒");
        }

        [Test]
        public void CrossSceneRestore_ClampsHostileInput()
        {
            var a = Fresh();
            a.RestoreCrossSceneState(new[] { 99, -5, 9, 9 }, 9999, -7);
            Assert.AreEqual(a.GetMax(AttributeKind.Strength), a.Get(AttributeKind.Strength), "越界钳回上限");
            Assert.AreEqual(0, a.Get(AttributeKind.Agility), "负值钳 0");
            CollectionAssert.AreEqual(new[] { 9, 0, 9, 9 }, a.SnapshotCurrents());
            Assert.AreEqual(a.Budget.Cap, a.Budget.Used, "账户越界钳回上限");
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
