using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using FallTower.Gameplay;
using FallTower.Inventory;

namespace FallTower.Data.EditorTools
{
    // 数值表落盘工具（Editor-only）：把 V2.0 §8 敌人库与 §7.7.1/§12.2 恢复锚点从策划案转录为
    // ScriptableObject 资产与怪物预制体，并把玩家属性宿主挂上玩家预制体。
    //
    // 为什么走菜单生成而不是手写资产：团结引擎的 .meta guid 为加密格式（与序列化 YAML 里的
    // hex guid 不对应），手写 .meta/.asset 会造成引用断裂——所有资产必须经编辑器 API 落盘。
    //
    // 重跑口径：本工具是策划案表格的转录源——每次重跑都会把怪物数值表覆盖为文档锚点，
    // 策划在 Inspector 里调过的数值若要保留，勿重跑本菜单（数值的长期家在资产里，不在本文件）。
    public static class GameDataAuthoring
    {
        private const string ValuesDir = "Assets/_Project/Data/Values";
        private const string MonsterDir = ValuesDir + "/Monsters";
        private const string PrefabDir = "Assets/_Project/Data/Prefabs";
        private const string PlayerPrefabPath = "Assets/_Project/Gameplay/PlayerFirstPerson.prefab";

        [MenuItem("FallTower/生成属性与怪物数值表")]
        public static void GenerateAll()
        {
            if (!AssetDatabase.IsValidFolder(ValuesDir)) AssetDatabase.CreateFolder("Assets/_Project/Data", "Values");
            if (!AssetDatabase.IsValidFolder(MonsterDir)) AssetDatabase.CreateFolder(ValuesDir, "Monsters");
            if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/_Project/Data", "Prefabs");

            var rules = EnsureRulesAsset();
            var rows = BuildTable();

            int defs = 0, prefabs = 0;
            foreach (var row in rows)
            {
                var def = EnsureMonsterAsset(row);
                defs++;
                if (EnsureMonsterPrefab(row, def)) prefabs++;
            }

            WirePlayerPrefab(rules);
            AssetDatabase.SaveAssets();

            Debug.Log("[Authoring] 完成：怪物数值表 " + defs + " 份、怪物预制体 " + prefabs + " 个；"
                + "玩家属性宿主与掉落转发器已挂接 PlayerFirstPerson.prefab。"
                + "EditMode 测试入口：Window → General → Test Runner（DEVELOPMENT §6 门槛）");
        }

        // —— 属性规则资产：CreateAssetMenu 默认值即 V2.0(3) 锚点（账户24/短休2次×1点/护盾6/药膏2/泉2×2/总36/单项12 + 均衡档 9/9/9/9），
        //    这里只负责落盘一份；数值的唯一长期家在资产 Inspector，不在代码。
        private static AttributeRulesAsset EnsureRulesAsset()
        {
            const string path = ValuesDir + "/attribute_rules.asset";
            var asset = AssetDatabase.LoadAssetAtPath<AttributeRulesAsset>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<AttributeRulesAsset>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        // —— 玩家预制体挂接：PlayerAttributesBody（+ 数值表引用）与 MonsterLootBinder（掉落入背包）。
        //    幂等：组件已存在只补引用；改的是共享预制体资产本体（DEVELOPMENT §5.2 已在交付说明中报备）。
        private static void WirePlayerPrefab(AttributeRulesAsset rules)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var attributes = root.GetComponent<PlayerAttributesBody>();
                if (attributes == null) attributes = root.AddComponent<PlayerAttributesBody>();

                var so = new SerializedObject(attributes);
                so.FindProperty("_rules").objectReferenceValue = rules;
                so.ApplyModifiedPropertiesWithoutUndo();

                if (root.GetComponent<MonsterLootBinder>() == null) root.AddComponent<MonsterLootBinder>();

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // —— 数值资产：存在即覆盖字段（转录口径见类注释），不存在即创建。
        private static MonsterDefinition EnsureMonsterAsset(MonsterRow row)
        {
            var path = MonsterDir + "/monster_" + row.Id.ToLower() + "_" + row.AsciiName.ToLower() + ".asset";
            var def = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<MonsterDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }

            var so = new SerializedObject(def);
            so.FindProperty("_monsterId").stringValue = row.Id;
            so.FindProperty("_displayName").stringValue = row.DisplayName;
            so.FindProperty("_traitNote").stringValue = row.Note;
            so.FindProperty("_category").enumValueIndex = (int)row.Category;
            so.FindProperty("_tier").intValue = row.Tier;
            so.FindProperty("_maxHp").intValue = row.Hp;
            so.FindProperty("_strength").intValue = row.Strength;
            so.FindProperty("_spirit").intValue = row.Spirit;
            so.FindProperty("_damageType").enumValueIndex = (int)row.DmgType;
            so.FindProperty("_damageAmount").intValue = row.Dmg;
            so.FindProperty("_initiative").intValue = row.Initiative;
            so.FindProperty("_moveSpeed").floatValue = row.Speed;
            so.FindProperty("_senseRadius").floatValue = row.Sense;
            so.FindProperty("_attackRange").floatValue = row.Range;
            so.FindProperty("_attackCooldown").floatValue = row.Cooldown;
            so.FindProperty("_traits").enumValueFlag = (int)row.Traits;
            so.FindProperty("_traitRadius").floatValue = row.TraitRadius;
            so.FindProperty("_swarmCooldownReductionPercent").intValue = row.SwarmCdRedPct;
            so.FindProperty("_flatPhysicalReduction").intValue = row.FlatPhysRed;
            so.FindProperty("_firstHitPhysicalReduction").intValue = row.FirstHitPhysRed;
            so.FindProperty("_negateFirstSpiritualHit").boolValue = row.NegateFirstSpirit;
            so.FindProperty("_packBondBonusDamage").intValue = row.PackBondBonus;
            so.FindProperty("_enrageHealthPercent").intValue = row.EnragePct;
            so.FindProperty("_enrageBonusDamage").intValue = row.EnrageBonus;
            so.FindProperty("_deathBurstDamage").intValue = row.DeathBurstDmg;
            so.FindProperty("_deathBurstRadius").floatValue = row.DeathBurstRadius;
            so.FindProperty("_deathSplitCount").intValue = row.DeathSplitCount;
            so.FindProperty("_allyHealEveryNAttacks").intValue = row.AllyHealEvery;
            so.FindProperty("_allyHealAmount").intValue = row.AllyHealAmount;
            so.FindProperty("_aoeEveryNAttacks").intValue = row.AoeEvery;
            so.FindProperty("_aoeDamage").intValue = row.AoeDamage;
            so.FindProperty("_armorHitsPerLayer").intValue = row.ArmorHitsPer;
            so.FindProperty("_armorMaxLayers").intValue = row.ArmorMaxLayers;
            so.FindProperty("_lastStandHp").intValue = row.LastStandHp;
            so.FindProperty("_allyGuardReduction").intValue = row.AllyGuardRed;
            so.FindProperty("_secondaryEveryNAttacks").intValue = row.SecEvery;
            so.FindProperty("_secondaryDamageType").enumValueIndex = (int)row.SecType;
            so.FindProperty("_secondaryDamageAmount").intValue = row.SecDmg;
            so.FindProperty("_coinDropMin").intValue = row.CoinMin;
            so.FindProperty("_coinDropMax").intValue = row.CoinMax;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
            return def;
        }

        // —— 怪物预制体：根物体 = CharacterController + MonsterBody（数值引用）+ 占位胶囊（编辑期可见，
        //    运行时由 MonsterBody.TintVisual 按类别染色）。重建式覆盖保存，预制体无手摆内容、重建无损。
        private static bool EnsureMonsterPrefab(MonsterRow row, MonsterDefinition def)
        {
            var path = PrefabDir + "/Monster_" + row.Id + "_" + row.AsciiName + ".prefab";
            var temp = new GameObject("Monster_" + row.Id + "_" + row.AsciiName);
            try
            {
                var body = temp.AddComponent<MonsterBody>(); // RequireComponent 自动补 CharacterController
                var cc = temp.GetComponent<CharacterController>();
                CapsuleAnchors(row.Category, out float height, out float radius);
                cc.height = height;
                cc.radius = radius;
                cc.center = new Vector3(0f, height * 0.5f, 0f);

                var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.name = "PlaceholderVisual";
                Object.DestroyImmediate(visual.GetComponent<Collider>()); // 图元碰撞体会干扰 CC（同 ProceduralPlayerBody 口径）
                visual.transform.SetParent(temp.transform, false);
                // 胶囊原图元高 2 半径 0.5：按类别缩放到锚点尺寸，底部贴地
                visual.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
                visual.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);

                var so = new SerializedObject(body);
                so.FindProperty("_definition").objectReferenceValue = def;
                so.FindProperty("_visual").objectReferenceValue = visual.GetComponent<Renderer>();
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(temp, path);
                return true;
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        // 类别体格锚点：怪物矮宽、敌对人类近似玩家（1.7）、精英大一圈（视觉即难度，§18.1）
        private static void CapsuleAnchors(MonsterDefinition.Category category, out float height, out float radius)
        {
            if (category == MonsterDefinition.Category.Elite) { height = 2.2f; radius = 0.5f; }
            else if (category == MonsterDefinition.Category.HostileHuman) { height = 1.7f; radius = 0.35f; }
            else { height = 1.2f; radius = 0.35f; }
        }

        // —— V2.0 §8.2-§8.4 敌人库转录（26 定义：E×13 + H×8 + G×5，G02 组合拆为领唱+歌者）——

        private class MonsterRow
        {
            public string Id, AsciiName, DisplayName, Note;
            public MonsterDefinition.Category Category;
            public int Tier = 1, Hp, Strength, Spirit, Dmg, Initiative;
            public MonsterDefinition.DamageType DmgType = MonsterDefinition.DamageType.Physical;
            public float Speed = 2.2f, Sense = 7f, Range = 1.5f, Cooldown = 1.2f;
            public int CoinMin = 1, CoinMax = 2;
            public MonsterDefinition.TraitFlags Traits;
            public float TraitRadius = 4f, DeathBurstRadius = 25f;
            public int SwarmCdRedPct, FlatPhysRed, FirstHitPhysRed, PackBondBonus, EnragePct, EnrageBonus,
                DeathBurstDmg, DeathSplitCount, AllyHealEvery, AllyHealAmount, AoeEvery, AoeDamage,
                ArmorHitsPer, ArmorMaxLayers, LastStandHp, AllyGuardRed, SecEvery, SecDmg;
            public MonsterDefinition.DamageType SecType = MonsterDefinition.DamageType.Spiritual;
            public bool NegateFirstSpirit;
        }

        // 段位锚点（§8.2 表 + §8.7 掉落带）：一段慢而穷、三段快而肥；人类比怪快（直立追逐），精英迟缓但感知远
        private static MonsterRow Row(string id, string ascii, string cn, MonsterDefinition.Category cat, int tier,
            int hp, int dmg, int init, string note)
        {
            var r = new MonsterRow
            {
                Id = id, AsciiName = ascii, DisplayName = cn, Category = cat, Tier = tier,
                Hp = hp, Dmg = dmg, Initiative = init, Note = note,
            };
            switch (tier)
            {
                case 1: r.Speed = 2.2f; r.Sense = 7f; r.Range = 1.5f; r.Cooldown = 1.2f; r.CoinMin = 1; r.CoinMax = 2; break;
                case 2: r.Speed = 2.4f; r.Sense = 8f; r.Range = 1.6f; r.Cooldown = 1.1f; r.CoinMin = 2; r.CoinMax = 3; break;
                default: r.Speed = 2.6f; r.Sense = 9f; r.Range = 1.7f; r.Cooldown = 1.0f; r.CoinMin = 2; r.CoinMax = 3; break;
            }
            if (cat == MonsterDefinition.Category.HostileHuman) { r.Speed = 2.8f; r.Sense = 9f; r.Range = 1.7f; r.Cooldown = 1.2f; }
            if (cat == MonsterDefinition.Category.Elite) { r.Speed = 2.2f; r.Sense = 11f; r.Range = 1.9f; r.Cooldown = 1.5f; r.CoinMin = 3; r.CoinMax = 5; }
            return r;
        }

        private static List<MonsterRow> BuildTable()
        {
            var t = new List<MonsterRow>();
            MonsterRow r;

            // —— 普通怪物 E01-E13（§8.2）——
            r = Row("E01", "TowerRat", "塔鼠", MonsterDefinition.Category.Monster, 1, 5, 2, 5,
                "成群：每多 1 只同排塔鼠，全体塔鼠先手 +1（实时锚点：邻伴每只攻击间隔 −10%）。塔里唯一自然繁殖的东西，连塔都懒得管。");
            r.Traits = MonsterDefinition.TraitFlags.Swarm; r.TraitRadius = 6f; r.SwarmCdRedPct = 10; t.Add(r);

            r = Row("E02", "StatueGuard", "石像卫", MonsterDefinition.Category.Monster, 1, 6, 2, 3,
                "石壳：免疫击退与束缚；重击命中才能破壳（实时锚点：受物理伤害恒 −2、单次至少 1；重击待武器系统接入）。回廊的栏杆雕得太像人，某天夜里就站了起来。");
            r.Traits = MonsterDefinition.TraitFlags.StoneShell; r.FlatPhysRed = 2; t.Add(r);

            r = Row("E03", "WaxMan", "蜡人", MonsterDefinition.Category.Monster, 1, 6, 2, 4,
                "蜡壳：首次受到的物理伤害 −1；死亡融蜡，该格敌人先手 −1（融蜡为回合制区域效果，待战斗系统）。它们保持着一个祈祷的姿势，永远。");
            r.Traits = MonsterDefinition.TraitFlags.WaxShell; r.FirstHitPhysRed = 1; r.Speed = 1.8f; r.Sense = 6f; r.Cooldown = 1.3f; t.Add(r);

            r = Row("E04", "ShadowTendril", "影触", MonsterDefinition.Category.Monster, 1, 5, 2, 6,
                "缠影：命中使目标下次翻滚/闪避无效（回合制状态，待战斗系统接入）。从你自己的影子里伸出来的手，最了解你的动作。");
            r.Traits = MonsterDefinition.TraitFlags.ShadowBind; r.Speed = 2.6f; r.Sense = 8f; r.Cooldown = 1.1f; t.Add(r);

            r = Row("E05", "CandleSnail", "烛泪蜗", MonsterDefinition.Category.Monster, 1, 6, 2, 3,
                "蜡池：死亡时原地留蜡，踩上的敌人先手 −1、持续 1 回合（回合制区域效果，待战斗系统）。吃烛泪长大的东西，壳是凝固的火。");
            r.Traits = MonsterDefinition.TraitFlags.WaxPool; r.Speed = 1.2f; r.Sense = 5f; r.Cooldown = 1.5f; t.Add(r);

            r = Row("E06", "AshServant", "灰烬仆", MonsterDefinition.Category.Monster, 1, 5, 2, 4,
                "散烬：死亡时分裂出 1 只余烬（生 1，最多分裂一次——分裂体自身不再分裂）。被塔烧掉的告示学会了走路。");
            r.Traits = MonsterDefinition.TraitFlags.DeathSplit; r.DeathSplitCount = 1; t.Add(r);

            r = Row("E07", "ChainHound", "链犬", MonsterDefinition.Category.Monster, 1, 6, 2, 5,
                "链合：相邻有另一只链犬时物伤 +1。两条链子拴着的狗——拆开比杀死更难。");
            r.Traits = MonsterDefinition.TraitFlags.PackBond; r.PackBondBonus = 1; r.TraitRadius = 4f; r.Speed = 2.8f; r.Sense = 8f; t.Add(r);

            r = Row("E08", "InkScribe", "墨渍书妖", MonsterDefinition.Category.Monster, 2, 8, 2, 5,
                "染墨：命中使目标下次智慧检定 −1（战斗结束消失；检定弱化待解谜检定系统接入）。写错的字从纸上爬下来，专找聪明的下手。");
            r.Traits = MonsterDefinition.TraitFlags.InkBlot; t.Add(r);

            r = Row("E09", "UpsideScribe", "倒悬抄写员", MonsterDefinition.Category.Monster, 2, 9, 2, 5,
                "倒悬：攻击后自动移到天花板，近战无法反击、需远程（实时灰盒按地面单位处理，走位待回合制）。抄书抄到倒挂在头顶。");
            r.Traits = MonsterDefinition.TraitFlags.UpsideDown; r.Speed = 2.0f; t.Add(r);

            r = Row("E10", "EchoJelly", "回声水母", MonsterDefinition.Category.Monster, 2, 8, 2, 6,
                "共鸣：受物理伤时鸣叫，5 米内其他水母先手 +1；免疫束缚（回合制先手位）。水殿的回声太浓，浓得凝成了形状。");
            r.Traits = MonsterDefinition.TraitFlags.Resonance; r.Speed = 1.6f; r.Cooldown = 1.3f; t.Add(r);

            r = Row("E11", "BellAcolyte", "沉钟侍者", MonsterDefinition.Category.Monster, 3, 11, 3, 4,
                "鸣钟：每 2 回合全体敌方单位先手 +1，仅剩它自己时无效（回合制先手位，待战斗系统）。它敲的不是钟，是敌人的序曲。");
            r.Traits = MonsterDefinition.TraitFlags.BellToll; t.Add(r);

            r = Row("E12", "WaxArmorSoldier", "蜡甲兵", MonsterDefinition.Category.Monster, 3, 12, 3, 4,
                "蜡甲：每受 2 次物理伤害获得 1 层（下次物理伤害 −1，层数最高 2；实时口径单次至少 1）。工坊给蜡人发的制服——越打越厚。");
            r.Traits = MonsterDefinition.TraitFlags.ArmorLayers; r.ArmorHitsPer = 2; r.ArmorMaxLayers = 2; t.Add(r);

            r = Row("E13", "BoneGolem", "熔骨傀儡", MonsterDefinition.Category.Monster, 3, 13, 3, 3,
                "崩解：死亡时爆炸，全场物理 1（含敌方单位；灰盒用 25 米半径锚定全场）。工坊的废料堆成的兵，倒了也不让人安生。");
            r.Traits = MonsterDefinition.TraitFlags.DeathBurst; r.DeathBurstDmg = 1; r.DeathBurstRadius = 25f; t.Add(r);

            // —— 敌对人类 H01-H08（§8.3）——
            r = Row("H01", "Fallen", "堕落者", MonsterDefinition.Category.HostileHuman, 1, 10, 2, 5,
                "眼红：生命低于 50% 时物伤 +1；每 3 回合一次精 1（实时锚点：每第 3 次攻击改掷精神 1）。他们也听过归途之门的传说，只是先疯了一步。");
            r.Strength = 3; r.Spirit = 4; r.Traits = MonsterDefinition.TraitFlags.Enrage | MonsterDefinition.TraitFlags.SecondaryDamage;
            r.EnragePct = 50; r.EnrageBonus = 1; r.SecEvery = 3; r.SecDmg = 1; t.Add(r);

            r = Row("H02", "ApostateMonk", "叛逃修士", MonsterDefinition.Category.Elite, 2, 40, 2, 4,
                "祷言：每 3 回合为其他敌人回复 2 点生命（实时锚点：每第 3 次攻击为 8 米内同伴回血 2）。50% 掉落低语面具（掉落表待接入）。他背叛的不是信仰，是信仰没能救下的人。");
            r.Strength = 2; r.Spirit = 8; r.DmgType = MonsterDefinition.DamageType.Spiritual; r.Dmg = 2;
            r.Traits = MonsterDefinition.TraitFlags.AllyHeal; r.AllyHealEvery = 3; r.AllyHealAmount = 2; r.TraitRadius = 8f; t.Add(r);

            r = Row("H03", "LostCourier", "迷途信使", MonsterDefinition.Category.HostileHuman, 1, 5, 2, 7,
                "疾行：先手 +2（实时锚点：移速上调至 3.6）；每 3 回合呼叫 1 只塔鼠入场（召唤待接入）。信还没送到，收信人已经换了好几个。");
            r.Strength = 2; r.Spirit = 3; r.Traits = MonsterDefinition.TraitFlags.CourierCall; r.Speed = 3.6f; r.Sense = 10f; r.Cooldown = 1.1f; t.Add(r);

            r = Row("H04", "DebtClerk", "逃债书吏", MonsterDefinition.Category.HostileHuman, 2, 9, 2, 5,
                "躲债：每场战斗一次，受到致命伤时保留 1 点生命。他把债主的名单藏进了塔里，塔很高兴。");
            r.Strength = 2; r.Spirit = 3; r.Traits = MonsterDefinition.TraitFlags.LastStand; r.LastStandHp = 1; r.Speed = 2.6f; t.Add(r);

            r = Row("H05", "MadNun", "疯语修女", MonsterDefinition.Category.HostileHuman, 2, 10, 2, 5,
                "物 2 / 精 1 交替（实时锚点：每第 2 次攻击改掷精神 1）；咏叹：每 3 回合对全队造成 1 点精神伤害（实时锚点：每第 3 次攻击附一发范围精神 1）。她祷词的最后一个词，永远是你的名字。");
            r.Strength = 1; r.Spirit = 5; r.Traits = MonsterDefinition.TraitFlags.SecondaryDamage | MonsterDefinition.TraitFlags.AoePulse;
            r.SecEvery = 2; r.SecDmg = 1; r.AoeEvery = 3; r.AoeDamage = 1; r.TraitRadius = 12f; r.Speed = 2.4f; r.Cooldown = 1.3f; t.Add(r);

            r = Row("H06", "BonePicker", "拾骨者", MonsterDefinition.Category.HostileHuman, 3, 14, 3, 5,
                "拾荒：命中时偷取 1 枚回响币，死亡后不归还（§8.3 口径；CoinTransfer 通道由战斗宿主接入）。工坊的碎骨堆里有半数是他翻过的口袋。");
            r.Strength = 3; r.Spirit = 2; r.Traits = MonsterDefinition.TraitFlags.StealCoin; r.Speed = 2.8f; r.Cooldown = 1.1f; t.Add(r);

            r = Row("H07", "FaceWaxer", "面蜡师", MonsterDefinition.Category.HostileHuman, 3, 15, 2, 4,
                "蜡面：第一次受到的精神伤害无效（吸收后蜡面碎裂）；30% 掉落蜡人裂缝镜（掉落表待接入）。他给死人翻模，也给自己翻了一张。");
            r.Strength = 2; r.Spirit = 6; r.DmgType = MonsterDefinition.DamageType.Spiritual; r.NegateFirstSpirit = true; r.Speed = 2.2f; r.Cooldown = 1.4f; t.Add(r);

            r = Row("H08", "BrokenChainGuard", "断链卫兵", MonsterDefinition.Category.HostileHuman, 3, 15, 3, 5,
                "盾墙：相邻有其他敌人时受到的物理伤害 −1（实时口径单次至少 1）。王座厅的卫兵断了链，但没断习惯。");
            r.Strength = 3; r.Spirit = 3; r.Traits = MonsterDefinition.TraitFlags.AllyGuard; r.AllyGuardRed = 1; r.TraitRadius = 4f; r.Speed = 2.4f; t.Add(r);

            // —— 精英 G01-G04（§8.4；G02 组合拆为领唱 + 歌者两个定义）——
            r = Row("G01", "ChainWeaver", "锁链织者", MonsterDefinition.Category.Elite, 2, 40, 3, 5,
                "织网：每 2 回合在场边织出 1 张锁链网，网区玩家先手 −1、全场最多 2 张（回合制区域效果，待战斗系统）。他织的不是网，是塔的神经。");
            r.Strength = 3; r.Spirit = 2; r.Traits = MonsterDefinition.TraitFlags.WebSnare; t.Add(r);

            r = Row("G02", "ChoirLeader", "无声唱诗班·领唱", MonsterDefinition.Category.Elite, 2, 18, 1, 5,
                "合唱（组合精英）：三名成员存活时每回合对随机 1 人造成精神 2，领唱死亡则合唱中断（回合制协同；灰盒按独立单位处理，配 1 名领唱 + 2 名歌者）。领唱死后，其余两位就只是两个哑巴。");
            r.Strength = 2; r.Spirit = 6; r.DmgType = MonsterDefinition.DamageType.Spiritual; r.Traits = MonsterDefinition.TraitFlags.Choir; t.Add(r);

            r = Row("G02B", "ChoirSinger", "无声唱诗班·歌者", MonsterDefinition.Category.HostileHuman, 2, 11, 1, 5,
                "合唱成员（每队配 2 名）：与领唱同场触发合唱精神 2（回合制协同，待战斗系统）。");
            r.Strength = 1; r.Spirit = 6; r.DmgType = MonsterDefinition.DamageType.Spiritual; r.Traits = MonsterDefinition.TraitFlags.Choir; r.Speed = 2.0f; t.Add(r);

            r = Row("G03", "WaxWarden", "蜡封典狱长", MonsterDefinition.Category.Elite, 3, 52, 4, 4,
                "封蜡：命中使目标下次受击分配被强制均摊、无法改配（回合制受击分配锁定，待战斗系统）。他给每个犯人都上了双保险：铁链，和蜡。");
            r.Strength = 3; r.Spirit = 4; r.Traits = MonsterDefinition.TraitFlags.ForceSplit; t.Add(r);

            r = Row("G04", "ShadowMaw", "影口", MonsterDefinition.Category.Elite, 3, 48, 2, 6,
                "吞影：命中使目标翻滚/闪避失效 1 回合（回合制状态，待战斗系统）。它吃掉的影子挂在肋骨上，像风干的衣服。");
            r.Strength = 2; r.Spirit = 5; r.DmgType = MonsterDefinition.DamageType.Spiritual; r.Traits = MonsterDefinition.TraitFlags.ShadowDevour; r.Speed = 2.6f; r.Sense = 12f; r.Cooldown = 1.4f; t.Add(r);

            return t;
        }
    }
}
