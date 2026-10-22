using System.Collections.Generic;
using UnityEngine;
using FallTower.Core;
using FallTower.Data;
using FallTower.Inventory;

namespace FallTower.Gameplay
{
    // 事件结算器（V2.0(3) §10.1 决策规则的规则侧）：检定/代价/收益的纯结算，面板只展示与二次选择。
    // 口径：过档制（裸属性达标）；币费方案一律无检定直接成功；检定失败走失败分支（可恢复代价+烧沙漏）；
    // 陷阱/事件伤害即时结算，不进战斗轮（§5.2.2）。
    public static class EventResolver
    {
        public sealed class Outcome
        {
            public bool Failed;                 // 检定失败分支
            public string Text;                 // 结果展示文本
            public int CoinsDelta;              // 面板展示用（正=得）
            public List<ItemDefinition> Granted;
            public float SecondsDelta;          // 负=烧沙漏
            public EventDefinition.RewardBundle PendingPick;      // 道具候选 N 选 1（含盲盒已抽好的单件也走它）
            public EventDefinition.RewardBundle PendingWeaponPick; // 武器候选 N 选 1
        }

        // 结算一个方案：检定→代价→即时收益；候选池只标记 Pending 由面板二次 GrantPick
        public static Outcome EvaluateOption(EventDefinition.EventOption option)
        {
            var outcome = new Outcome { Granted = new List<ItemDefinition>() };
            if (option == null) { outcome.Text = "（无效方案）"; outcome.Failed = true; return outcome; }

            // 币费先行（demo 口径：带币费的方案均为无检定直接成功）
            if (option.costCoins > 0)
            {
                var inv = PlayerInventory.Latest;
                if (inv == null || !inv.TrySpendCoins(option.costCoins))
                {
                    outcome.Text = "回响币不足（需要 " + option.costCoins + " 币）";
                    outcome.Failed = true;
                    return outcome;
                }
                outcome.CoinsDelta -= option.costCoins;
            }

            // 检定（过档制）
            if (option.gateTier > 0)
            {
                var attrBody = PlayerAttributesBody.Latest;
                int current = attrBody != null && attrBody.HasAttributes
                    ? attrBody.Attributes.Get(option.gateAttribute) : 0;
                var check = CheckGates.Evaluate(current, option.gateTier, option.gateModifier);
                if (!check.Passed)
                {
                    outcome.Failed = true;
                    outcome.Text = string.IsNullOrEmpty(option.failText)
                        ? "检定未过（差 " + check.Shortfall + " 点）"
                        : option.failText;
                    if (option.failPenalty != null && option.failPenalty.coins > 0)
                    {
                        PlayerInventory.Latest?.AddCoins(option.failPenalty.coins);
                        outcome.CoinsDelta += option.failPenalty.coins;
                    }
                    if (option.failBurnSeconds > 0)
                    {
                        SessionFlow.BurnTime(option.failBurnSeconds, "事件检定失败");
                        outcome.SecondsDelta -= option.failBurnSeconds;
                    }
                    if (option.failDamage > 0)
                    {
                        var attrBodyF = PlayerAttributesBody.Latest;
                        if (attrBodyF != null && attrBodyF.HasAttributes)
                            attrBodyF.ApplyDamage(option.failDamageIsMind ? DamageDomain.Mind : DamageDomain.Body, option.failDamage);
                    }
                    return outcome;
                }
            }

            // 直接代价（无检定方案的耗时/承伤）
            if (option.costSeconds > 0)
            {
                SessionFlow.BurnTime(option.costSeconds, "事件耗时");
                outcome.SecondsDelta -= option.costSeconds;
            }
            if (option.costDamage > 0)
            {
                var attrBody2 = PlayerAttributesBody.Latest;
                if (attrBody2 != null && attrBody2.HasAttributes)
                    attrBody2.ApplyDamage(option.costDamageIsMind ? DamageDomain.Mind : DamageDomain.Body, option.costDamage);
            }

            // 收益
            if (option.reward != null) ApplyBundleStatic(option.reward, outcome, option);
            if (string.IsNullOrEmpty(outcome.Text)) outcome.Text = "完成";
            return outcome;
        }

        // 候选池点选（N 选 1）：道具池/武器池/盲盒
        public static Outcome GrantPick(EventDefinition.RewardBundle bundle, int poolIndex)
        {
            var outcome = new Outcome { Granted = new List<ItemDefinition>() };
            if (bundle == null) { outcome.Text = "（无候选）"; return outcome; }

            if (bundle.weaponPool != null && bundle.weaponPool.Length > 0)
            {
                var weapon = poolIndex >= 0 && poolIndex < bundle.weaponPool.Length ? bundle.weaponPool[poolIndex] : null;
                if (weapon != null)
                {
                    var slot = PlayerWeaponSlot.Latest;
                    if (slot != null)
                    {
                        var old = slot.Equip(weapon);
                        if (old != null)
                        {
                            var dropPos = PlayerAttributesBody.Latest != null
                                ? PlayerAttributesBody.Latest.transform.position + bodyForwardOffset()
                                : Vector3.zero;
                            WeaponPickup.SpawnDrop(old, dropPos);
                            outcome.Text = "装备 " + weapon.DisplayName + "（旧武器 " + old.DisplayName + " 掉落原地）";
                        }
                        else outcome.Text = "装备 " + weapon.DisplayName;
                    }
                }
                return outcome;
            }

            ItemDefinition picked = null;
            if (bundle.randomDraw && bundle.pickPool != null && bundle.pickPool.Length >= 3)
            {
                // 黑市盲盒概率表（§10.5 E3）——以文案为权威口径：60 普通货 / 20 稀有货 / 5 史诗 / 10 空盒
                // 四档与文案精确一致（合计 95%）；文案未覆盖的 5% 缺口兜底归普通档、绝不进空盒——
                // "10% 什么都没有"必须成立，宁可让普通货实际略厚（2026-10-21 用户拍板）。
                var cfg = GameConfigAsset.Active;
                float common = cfg.blindBoxCommonPercent;                      // 60
                float throughRare = common + cfg.blindBoxRarePercent;          // 80
                float throughEpic = throughRare + cfg.blindBoxEpicPercent;     // 85
                float throughEmpty = throughEpic + cfg.blindBoxEmptyPercent;   // 95：空盒=文案 10% 精确
                float roll = Random.value * 100f;
                if (roll < common) picked = bundle.pickPool[0];
                else if (roll < throughRare) picked = bundle.pickPool[1];
                else if (roll < throughEpic) picked = bundle.pickPool[2];
                else if (roll >= throughEmpty) picked = bundle.pickPool[0];   // 5% 缺口兜底归普通货
                outcome.Text = picked != null ? "开盒得：" + picked.DisplayName : "空盒……什么都没有";
            }
            else if (bundle.pickPool != null && bundle.pickPool.Length > 0)
            {
                picked = poolIndex >= 0 && poolIndex < bundle.pickPool.Length ? bundle.pickPool[poolIndex] : null;
                outcome.Text = picked != null ? "取得：" + picked.DisplayName : "（未取得）";
            }

            if (picked != null)
            {
                PlayerInventory.Latest?.AddItem(picked, 1);
                outcome.Granted.Add(picked);
            }
            return outcome;
        }

        private static void ApplyBundleStatic(EventDefinition.RewardBundle bundle, Outcome outcome,
            EventDefinition.EventOption option)
        {
            if (bundle.coins != 0)
            {
                PlayerInventory.Latest?.AddCoins(bundle.coins);
                outcome.CoinsDelta += bundle.coins;
            }
            if (bundle.items != null)
                foreach (var item in bundle.items)
                    if (item != null)
                    {
                        PlayerInventory.Latest?.AddItem(item, 1);
                        outcome.Granted.Add(item);
                    }
            if (bundle.bonusSeconds > 0)
            {
                SessionFlow.AddTime(bundle.bonusSeconds, "事件时间奖励");
                outcome.SecondsDelta += bundle.bonusSeconds;
            }
            // 商人货架抽样（E1 §10.6）：结算瞬间从候选池随机抽 N 件"上架"——候选 UI 与发放都走抽后的池
            if (option != null && option.shufflePoolCount > 0) bundle = ShuffleBundle(bundle, option.shufflePoolCount);
            if (bundle.pickPool != null && bundle.pickPool.Length > 0) outcome.PendingPick = bundle;
            if (bundle.weaponPool != null && bundle.weaponPool.Length > 0) outcome.PendingWeaponPick = bundle;
        }

        // Fisher-Yates 抽前 keep 件成新池（原池不动）；TODO：与 E3 盲盒同用 UnityEngine.Random，
        // 违反 §2.5 单一随机源红线，随联机/存档任务一并迁主机权威随机源
        private static EventDefinition.RewardBundle ShuffleBundle(EventDefinition.RewardBundle src, int keep)
        {
            var copy = new EventDefinition.RewardBundle
            {
                coins = src.coins, items = src.items, bonusSeconds = src.bonusSeconds, randomDraw = src.randomDraw,
                pickPool = src.pickPool, weaponPool = src.weaponPool,
            };
            if (copy.pickPool != null && copy.pickPool.Length > keep)
            {
                var pool = (ItemDefinition[])copy.pickPool.Clone();
                for (int i = pool.Length - 1; i > 0; i--) { int j = Random.Range(0, i + 1); var t = pool[i]; pool[i] = pool[j]; pool[j] = t; }
                var cut = new ItemDefinition[keep];
                System.Array.Copy(pool, cut, keep);
                copy.pickPool = cut;
                copy.weaponPool = null;
            }
            else if (copy.weaponPool != null && copy.weaponPool.Length > keep)
            {
                var pool = (WeaponDefinition[])copy.weaponPool.Clone();
                for (int i = pool.Length - 1; i > 0; i--) { int j = Random.Range(0, i + 1); var t = pool[i]; pool[i] = pool[j]; pool[j] = t; }
                var cut = new WeaponDefinition[keep];
                System.Array.Copy(pool, cut, keep);
                copy.weaponPool = cut;
                copy.pickPool = null;
            }
            return copy;
        }

        private static Vector3 bodyForwardOffset()
        {
            var body = PlayerAttributesBody.Latest;
            return body != null ? body.transform.forward * 0.6f : Vector3.zero;
        }
    }
}
