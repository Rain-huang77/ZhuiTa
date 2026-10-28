using UnityEditor;
using UnityEngine;
using FallTower.Data;
using FallTower.Inventory;

namespace FallTower.Data.EditorTools
{
    // 游戏配置与数据表落盘（同 GameDataAuthoring 口径：数值长期家在资产 Inspector，重跑以本表锚点覆盖）：
    //   ① Values/Resources/game_config.asset —— 会话级数值（沙漏/休整/延时/急速清场/石碑档线/盲盒概率），
    //      放 Resources 子目录供 SessionFlow.Bootstrap 注入（§3 初始化引导例外，见 GameConfigAsset 头注）；
    //   ② Values/event_weights.asset —— 事件类型权重（§10.1 表 10-1）；
    //   ③ Values/tower_config.asset —— 段位系数/路径数/单层走表/遭遇组合（§11.1/§11.2/§8.6/§8.7）；
    //   ④ Values/Drops/drop_table.asset —— 主题物品掉落（§8.7 表 8-8；demo 道具池内可落地的两行）；
    //   ⑤ Values/Bosses/boss_b01_chaincolossus.asset —— 锁链巨像（§9.2 B01，MonsterDefinition.Category=Boss）。
    // 生命带对表（§8.1.1 精英 40-52 等）仍归「生成属性与怪物数值表」锚点，随 Job5 统一校正，此处不动。
    public static class GameConfigAuthoring
    {
        private const string ValuesDir = "Assets/_Project/Data/Values";
        private const string ConfigDir = ValuesDir + "/Resources";
        private const string DropDir = ValuesDir + "/Drops";
        private const string BossDir = ValuesDir + "/Bosses";

        [MenuItem("FallTower/生成游戏配置与数据表")]
        public static void GenerateAll()
        {
            EnsureFolder("Assets/_Project/Data", "Values");
            EnsureFolder(ValuesDir, "Resources");
            EnsureFolder(ValuesDir, "Drops");
            EnsureFolder(ValuesDir, "Bosses");

            BuildGameConfig();
            BuildEventWeights();
            BuildTowerConfig();
            BuildDropTable();
            BuildBossB01();
            AssetDatabase.SaveAssets();
            Debug.Log("[ConfigAuthoring] 完成：game_config（Resources 注入口）+ 事件权重表 + 塔层结构表 + 掉落表 + B01 锁链巨像。");
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        private static T Ensure<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        // —— ① 会话配置（默认值 = 2026-10-20 收编前的代码硬编码值） ——

        private static void BuildGameConfig()
        {
            var cfg = Ensure<GameConfigAsset>(ConfigDir + "/game_config.asset");
            var so = new SerializedObject(cfg);
            so.FindProperty("sandglassInitialSeconds").floatValue = 1080f;
            so.FindProperty("delayCapSeconds").floatValue = 180f;
            so.FindProperty("evacuationSeconds").floatValue = 30f;   // §14-3 撤离仪式读条
            so.FindProperty("roomRestSeconds").floatValue = 25f;
            so.FindProperty("platformRestSeconds").floatValue = 90f;
            so.FindProperty("roomsPerFloor").intValue = 3;       // Job8 扩产（2026-10-28）：每层 3 房
            so.FindProperty("floorsBeforeThrone").intValue = 3;   // §20.1 demo：3 下行层后进王座厅（正式版 7）
            so.FindProperty("forgeUsesPerFloor").intValue = 1;
            so.FindProperty("swiftClearBonusSeconds").floatValue = 30f;
            so.FindProperty("routeStoneVagueMinWit").intValue = 4;
            so.FindProperty("blindBoxCommonPercent").intValue = 60;
            so.FindProperty("blindBoxRarePercent").intValue = 20;
            so.FindProperty("blindBoxEpicPercent").intValue = 5;
            so.FindProperty("blindBoxEmptyPercent").intValue = 10;   // 文案口径：空盒恒 10%（5% 缺口兜底归普通，见 EventResolver）
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cfg);
        }

        // —— ② 事件权重（§10.1 表 10-1；特殊事件走自身触发条件不进抽取） ——

        private static void BuildEventWeights()
        {
            var table = Ensure<EventWeightTableAsset>(ValuesDir + "/event_weights.asset");
            var so = new SerializedObject(table);
            var rows = so.FindProperty("weights");
            rows.arraySize = 5;
            WriteWeight(rows, 0, EventDefinition.EventKind.Combat, 25);
            WriteWeight(rows, 1, EventDefinition.EventKind.Puzzle, 20);
            WriteWeight(rows, 2, EventDefinition.EventKind.Trap, 20);
            WriteWeight(rows, 3, EventDefinition.EventKind.Trade, 20);
            WriteWeight(rows, 4, EventDefinition.EventKind.Reward, 15);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(table);
        }

        private static void WriteWeight(SerializedProperty rows, int i, EventDefinition.EventKind kind, int pct)
        {
            var row = rows.GetArrayElementAtIndex(i);
            row.FindPropertyRelative("kind").enumValueIndex = (int)kind;
            row.FindPropertyRelative("weightPercent").intValue = pct;
        }

        // —— ③ 塔层结构（§11.1 系数 / §11.2 路径与走表 / §8.6 遭遇 / §8.7 首杀带） ——

        private static void BuildTowerConfig()
        {
            var table = Ensure<TowerConfigAsset>(ValuesDir + "/tower_config.asset");
            var so = new SerializedObject(table);
            var segments = so.FindProperty("segments");
            segments.arraySize = 3;
            WriteSegment(segments, 0, 1, 1.0f);
            WriteSegment(segments, 1, 2, 1.3f);
            WriteSegment(segments, 2, 3, 1.6f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(table);
        }

        private static void WriteSegment(SerializedProperty segments, int i, int tier, float scale)
        {
            var seg = segments.GetArrayElementAtIndex(i);
            seg.FindPropertyRelative("tier").intValue = tier;
            seg.FindPropertyRelative("strengthScale").floatValue = scale;
            seg.FindPropertyRelative("exploreSeconds46").intValue = 210;
            seg.FindPropertyRelative("exploreSeconds79").intValue = 225;
            seg.FindPropertyRelative("exploreSeconds1012").intValue = 240;
            seg.FindPropertyRelative("routes46").intValue = 2;
            seg.FindPropertyRelative("routes79").intValue = 3;
            seg.FindPropertyRelative("routes1012").intValue = 4;

            var standard = seg.FindPropertyRelative("standardEncounters");
            var elite = seg.FindPropertyRelative("eliteEncounters");
            if (tier == 1)
            {
                WriteGroups(standard, new[]
                {
                    new[] { new[] { "e01", "3", "5" } },
                    new[] { new[] { "e06", "2", "2" }, new[] { "e07", "1", "1" } },
                    new[] { new[] { "h01", "1", "1" }, new[] { "e01", "2", "2" } },
                    new[] { new[] { "h03", "1", "1" }, new[] { "e06", "2", "2" } },
                });
                WriteGroups(elite, new[]
                {
                    new[] { new[] { "h02", "1", "1" } },
                    new[] { new[] { "g01", "1", "1" }, new[] { "e01", "2", "2" } },
                });
                seg.FindPropertyRelative("eliteFirstKillDrop").stringValue = "精英首杀 +5 币；50% 概率生成稀有道具 3 选 1";
            }
            else if (tier == 2)
            {
                WriteGroups(standard, new[]
                {
                    new[] { new[] { "e08", "2", "2" }, new[] { "e09", "1", "1" } },
                    new[] { new[] { "e07", "2", "2" } },
                    new[] { new[] { "e04", "2", "2" } },
                    new[] { new[] { "h04", "1", "1" }, new[] { "h05", "1", "1" } },
                });
                WriteGroups(elite, new[]
                {
                    new[] { new[] { "g02", "1", "1" }, new[] { "g02b", "1", "2" } },
                    new[] { new[] { "g04", "1", "1" }, new[] { "e10", "2", "2" } },
                });
                seg.FindPropertyRelative("eliteFirstKillDrop").stringValue = "精英首杀 +5 币；稀有道具 1 件";
            }
            else
            {
                WriteGroups(standard, new[]
                {
                    new[] { new[] { "e12", "2", "2" }, new[] { "e11", "1", "1" } },
                    new[] { new[] { "e13", "2", "2" } },
                    new[] { new[] { "h06", "1", "1" }, new[] { "h08", "1", "1" } },
                    new[] { new[] { "h07", "1", "1" }, new[] { "e12", "1", "1" } },
                });
                WriteGroups(elite, new[]
                {
                    new[] { new[] { "g03", "1", "1" }, new[] { "e12", "1", "1" } },
                    new[] { new[] { "g04", "1", "1" }, new[] { "e13", "1", "1" } },
                });
                seg.FindPropertyRelative("eliteFirstKillDrop").stringValue = "精英首杀 +5 币；20% 概率生成史诗道具 3 选 1";
            }
        }

        private static void WriteGroups(SerializedProperty arrayProp, string[][][] groups)
        {
            arrayProp.arraySize = groups.Length;
            for (int g = 0; g < groups.Length; g++)
            {
                var group = arrayProp.GetArrayElementAtIndex(g);
                group.FindPropertyRelative("groupId").stringValue = "组合 " + (g + 1);
                var units = group.FindPropertyRelative("units");
                units.arraySize = groups[g].Length;
                for (int u = 0; u < groups[g].Length; u++)
                {
                    var unit = units.GetArrayElementAtIndex(u);
                    unit.FindPropertyRelative("monsterId").stringValue = groups[g][u][0];
                    unit.FindPropertyRelative("min").intValue = int.Parse(groups[g][u][1]);
                    unit.FindPropertyRelative("max").intValue = int.Parse(groups[g][u][2]);
                }
            }
        }

        // —— ④ 主题掉落（§8.7 表 8-8；demo 道具池内可落地的两行，缺道具的行待道具入库后补） ——

        private static void BuildDropTable()
        {
            var table = Ensure<DropTableAsset>(DropDir + "/drop_table.asset");
            var waxman = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(ValuesDir + "/Monsters/monster_e03_waxman.asset");
            var monk = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(ValuesDir + "/Monsters/monster_h02_apostatemonk.asset");
            var candle = AssetDatabase.LoadAssetAtPath<ItemDefinition>(ValuesDir + "/Items/item_c11_clearcandle.asset");
            var mask = AssetDatabase.LoadAssetAtPath<ItemDefinition>(ValuesDir + "/Items/item_c03_whispermask.asset");

            var so = new SerializedObject(table);
            var rows = so.FindProperty("itemDrops");
            rows.arraySize = 2;
            WriteDrop(rows, 0, waxman, candle, 20);   // E03 蜡人 20% 清心蜡烛
            WriteDrop(rows, 1, monk, mask, 50);       // H02 叛逃修士 50% 低语面具
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(table);
        }

        private static void WriteDrop(SerializedProperty rows, int i, MonsterDefinition monster, ItemDefinition item, int pct)
        {
            var row = rows.GetArrayElementAtIndex(i);
            row.FindPropertyRelative("monster").objectReferenceValue = monster;
            row.FindPropertyRelative("item").objectReferenceValue = item;
            row.FindPropertyRelative("chancePercent").intValue = pct;
        }

        // —— ⑤ B01 锁链巨像（§9.2：95 血 / 7 轮 / 横扫全场物3-4 / 抓投点名物4 / 阶段2 锁链领域） ——

        private static void BuildBossB01()
        {
            var path = BossDir + "/boss_b01_chaincolossus.asset";
            var boss = Ensure<MonsterDefinition>(path);
            var so = new SerializedObject(boss);
            so.FindProperty("_monsterId").stringValue = "B01";
            so.FindProperty("_displayName").stringValue = "锁链巨像";
            so.FindProperty("_traitNote").stringValue =
                "锁链横扫（全场物 3-4，阶段 2 上限）；抓投（点名物 4）。"
                + "阶段 2「锁链领域」：全队敏捷 −1。"
                + "应对要点：高敏捷队先手压制；分配多保敏捷。"
                + "（回合制技能实现归 Job5 战斗运行时；先手值为占位锚点。）";
            so.FindProperty("_category").enumValueIndex = (int)MonsterDefinition.Category.Boss;
            so.FindProperty("_tier").intValue = 3;
            so.FindProperty("_maxHp").intValue = 95;
            so.FindProperty("_damageType").enumValueIndex = (int)MonsterDefinition.DamageType.Physical;
            so.FindProperty("_damageAmount").intValue = 4;                        // 抓投（点名物 4）
            so.FindProperty("_initiative").intValue = 6;
            so.FindProperty("_secondaryEveryNAttacks").intValue = 2;              // 锁链横扫周期
            so.FindProperty("_secondaryDamageType").enumValueIndex = (int)MonsterDefinition.DamageType.Physical;
            so.FindProperty("_secondaryDamageAmount").intValue = 3;               // 横扫基础物 3（阶段 2 上探 4）
            so.FindProperty("_phase2HpPercent").intValue = 50;
            so.FindProperty("_phase2Note").stringValue = "锁链领域：全队敏捷 −1（阶段 2 一经触发持续到战斗结束）";
            so.FindProperty("_targetRounds").intValue = 7;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(boss);
        }
    }
}
