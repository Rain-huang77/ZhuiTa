using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using FallTower.Gameplay;

namespace FallTower.Data.EditorTools
{
    // 角色出身表落盘工具（Editor-only）：把策划案「十四职业总表」转录为 14 份 RoleDefinition 资产，
    // 同步 Resources/prisoners.json 的四维/职业/姓名（Lobby 档案显示与出身表共源；罪行/配色/配件
    // 只在本工具内原样往返，仍以 JSON 为家），并把 PlayerRoleBody（+ 出身表引用）幂等挂接到玩家预制体。
    // 手写资产不可行（团结引擎 .meta guid 为加密格式，同 GameDataAuthoring 注释），必须经编辑器 API 落盘。
    //
    // 重跑口径：本工具是总表转录源——重跑会把资产与 JSON 的四维/职业/姓名覆盖回总表锚点；
    // 策划在 Inspector 调过出身数值要保留的，勿重跑本菜单（数值的长期家在资产）。
    public static class RoleDataAuthoring
    {
        private const string ValuesDir = "Assets/_Project/Data/Values";
        private const string RolesDir = ValuesDir + "/Roles";
        private const string RulesAssetPath = ValuesDir + "/attribute_rules.asset";
        private const string PlayerPrefabPath = "Assets/_Project/Gameplay/PlayerFirstPerson.prefab";
        private const string PrisonersJsonPath = "Assets/_Project/UI/lobby/Resources/prisoners.json";

        // 红线锚点（§4.2，与 AttributeRules.Validate 同源）：出身总点数恒 36、单项 ≤ 12
        private const int TotalPoints = 36;
        private const int SingleAttrMax = 12;

        [MenuItem("FallTower/生成角色出身表")]
        public static void GenerateAll()
        {
            if (!AssetDatabase.IsValidFolder(RolesDir))
                AssetDatabase.CreateFolder(ValuesDir, "Roles");

            var rows = BuildTable();

            // 先整表校验再落盘：任何一行违规就中止（不产出半张表，避免资产与总表错位）
            foreach (var row in rows)
                if (!ValidateRow(row)) return;

            var assets = new List<RoleDefinition>();
            foreach (var row in rows) assets.Add(EnsureRoleAsset(row));

            int synced = SyncPrisonersJson(rows);
            WirePlayerPrefab(assets);
            AssetDatabase.SaveAssets();

            Debug.Log("[RoleAuthoring] 完成：出身表资产 " + assets.Count + " 份；prisoners.json 同步 "
                + synced + " 行（四维/职业/姓名）；PlayerRoleBody 已挂接玩家预制体。"
                + "重跑会以总表锚点覆盖——调过数值要保留就别重跑。");
        }

        // —— 行校验（生成期红线门；运行期还有 PlayerAttributes.Validate 二道把关）——
        private static bool ValidateRow(RoleRow row)
        {
            int[] v = { row.Str, row.Agi, row.Wit, row.Spi };
            int sum = v[0] + v[1] + v[2] + v[3];
            if (sum != TotalPoints)
            {
                Debug.LogError("[RoleAuthoring] " + row.Job + " 出身总点数 " + sum + " ≠ " + TotalPoints + "，中止生成");
                return false;
            }
            for (int i = 0; i < v.Length; i++)
                if (v[i] < 0 || v[i] > SingleAttrMax)
                {
                    Debug.LogError("[RoleAuthoring] " + row.Job + " 第 " + (i + 1) + " 项 " + v[i]
                        + " 超出 [0," + SingleAttrMax + "]，中止生成");
                    return false;
                }
            if (string.IsNullOrEmpty(row.Job) || string.IsNullOrEmpty(row.Name))
            {
                Debug.LogError("[RoleAuthoring] 第 " + row.Index + " 行职业/姓名为空，中止生成");
                return false;
            }
            return true;
        }

        // —— 数值资产：存在即覆盖字段（转录口径见类注释），不存在即创建 ——
        private static RoleDefinition EnsureRoleAsset(RoleRow row)
        {
            var path = RolesDir + "/role_" + row.Index.ToString("00") + "_" + row.Ascii + ".asset";
            var def = AssetDatabase.LoadAssetAtPath<RoleDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<RoleDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }

            var so = new SerializedObject(def);
            so.FindProperty("_index").intValue = row.Index;
            so.FindProperty("_job").stringValue = row.Job;
            so.FindProperty("_displayName").stringValue = row.Name;
            so.FindProperty("_title").stringValue = row.Title;
            so.FindProperty("_positioning").stringValue = row.Positioning;
            so.FindProperty("_kit").stringValue = row.Kit;
            so.FindProperty("_strength").intValue = row.Str;
            so.FindProperty("_agility").intValue = row.Agi;
            so.FindProperty("_wit").intValue = row.Wit;
            so.FindProperty("_sanity").intValue = row.Spi;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
            return def;
        }

        // —— prisoners.json 同步（读改写往返，罪行/配色/配件原样保留）：行序 = 出身表序 ——
        private static int SyncPrisonersJson(List<RoleRow> rows)
        {
            if (!File.Exists(PrisonersJsonPath))
            {
                Debug.LogError("[RoleAuthoring] 找不到 " + PrisonersJsonPath + "——JSON 缺失时不同步（Lobby 侧数据独立存在）");
                return 0;
            }

            var table = JsonUtility.FromJson<JsonTable>(File.ReadAllText(PrisonersJsonPath));
            if (table == null || table.prisoners == null || table.prisoners.Length != rows.Count)
            {
                Debug.LogError("[RoleAuthoring] prisoners.json 行数与出身表（" + rows.Count + "）不一致，跳过同步——请先对齐 JSON");
                return 0;
            }

            int synced = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var p = table.prisoners[i];
                var row = rows[i];
                p.job = row.Job;
                p.name = row.Name;
                p.power = row.Str;
                p.agility = row.Agi;
                p.intellect = row.Wit;
                p.spirit = row.Spi;
                synced++;
            }

            File.WriteAllText(PrisonersJsonPath, JsonUtility.ToJson(table, true));
            AssetDatabase.ImportAsset(PrisonersJsonPath);
            return synced;
        }

        // —— 玩家预制体挂接：PlayerRoleBody（+ 出身表引用 + 属性宿主兜底），幂等只补缺 ——
        private static void WirePlayerPrefab(List<RoleDefinition> assets)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var roleBody = root.GetComponent<PlayerRoleBody>();
                if (roleBody == null) roleBody = root.AddComponent<PlayerRoleBody>();

                var so = new SerializedObject(roleBody);
                var rolesProp = so.FindProperty("_roles");
                rolesProp.arraySize = assets.Count;
                for (int i = 0; i < assets.Count; i++)
                    rolesProp.GetArrayElementAtIndex(i).objectReferenceValue = assets[i];
                so.ApplyModifiedPropertiesWithoutUndo();

                // 属性宿主兜底：正常链路由「生成属性与怪物数值表」挂接；缺失时此处补齐（含数值表引用），
                // 让「先跑了哪个菜单」不成为出身后能生效的前置条件
                var attributes = root.GetComponent<PlayerAttributesBody>();
                if (attributes == null)
                {
                    attributes = root.AddComponent<PlayerAttributesBody>();
                    var rulesAsset = AssetDatabase.LoadAssetAtPath<AttributeRulesAsset>(RulesAssetPath);
                    if (rulesAsset == null)
                        Debug.LogError("[RoleAuthoring] 玩家预制体缺属性宿主且找不到 attribute_rules——先运行菜单 FallTower/生成属性与怪物数值表");
                    else
                    {
                        var attrSo = new SerializedObject(attributes);
                        attrSo.FindProperty("_rules").objectReferenceValue = rulesAsset;
                        attrSo.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // —— 策划案「十四职业总表」转录（数值口径：身体域池=力+敏、精神域池=智+神）——

        private class RoleRow
        {
            public int Index;
            public string Ascii, Job, Name, Title, Positioning, Kit;
            public int Str, Agi, Wit, Spi;
        }

        private static RoleRow R(int index, string ascii, string job, string name, string title,
            string positioning, string kit, int str, int agi, int wit, int spi)
        {
            return new RoleRow
            {
                Index = index, Ascii = ascii, Job = job, Name = name, Title = title,
                Positioning = positioning, Kit = kit,
                Str = str, Agi = agi, Wit = wit, Spi = spi,
            };
        }

        private static List<RoleRow> BuildTable()
        {
            var t = new List<RoleRow>
            {
                R(1, "writer", "作家", "温砚秋", "笔", "情报 / 侦读 / 书面公示", "手稿本（侦读 +1 行细节）", 6, 8, 12, 10),
                R(2, "smith", "工匠", "陆钏", "砧", "锻造 / 修复 / 破门", "工具组（锻造耗时减半）+ 多用匕首", 10, 8, 10, 8),
                R(3, "hunter", "猎人", "岑隼", "灰隼", "陷阱路 / 远程 / 探路", "短弓（物伤 2）+ 索钩", 9, 12, 7, 8),
                R(4, "merchant", "商人", "潘伯衡", "秤", "经济 / 议价 / 反假货", "秤与账簿（开局 +3 币）", 7, 8, 12, 9),
                R(5, "student", "学生", "顾小满", "", "成长型解谜 / 万金油", "笔记与削笔刀（多用匕首）", 8, 10, 10, 8),
                R(6, "nurse", "护士", "白苏", "白手", "解弱化 / 续航 / 保人", "急救包 + 药膏 ×1", 7, 9, 9, 11),
                R(7, "alchemist", "药剂师", "闻九", "九味", "调合 / 精神防线 / 开锁", "药箱（局内调合药剂）", 5, 8, 12, 11),
                R(8, "explorer", "探险家", "傅长风", "罗盘", "救援 / 移动 / 抢先手", "多用匕首＋索钩", 9, 11, 8, 8),
                R(9, "athlete", "运动员", "秦驰", "铅锤", "身体特化 / 破门 / 撤离", "缠手绷带（徒手物伤 2）", 12, 11, 7, 6),
                R(10, "occultist", "神秘学家", "邵无咎", "灰袍", "精神伤害（早期唯一）", "低语面具（残缺）", 6, 7, 11, 12),
                R(11, "cleric", "神职人员", "安凛", "持灯者", "精神防线 / 团队护盾", "护符（首次精神伤 -1）", 7, 8, 9, 12),
                R(12, "detective", "侦探", "霍延", "", "取证 / 公开信息汇总", "卷宗与放大镜 + 多用匕首", 7, 9, 11, 9),
                R(13, "thief", "小偷", "阿七", "猫", "开锁 / 敏捷先手 / 抗破坏", "多用匕首 + 暗袋", 8, 12, 9, 7),
                R(14, "soldier", "士兵", "韩铮", "铁钉", "战斗路主力 / 重击破盾", "铁剑（物伤 2，可重击）", 12, 9, 7, 8),
            };
            return t;
        }

        // prisoners.json 的编辑器侧镜像（字段名必须与 UI 层 PrisonerDef 完全一致，JsonUtility 按名匹配）。
        // Data.Editor 不为此引用 UI 程序集——两个纯字符串类不值得拉一条依赖边，往返读写局限在本文件内。
        [Serializable]
        private class JsonPrisoner
        {
            public string job;
            public string name;
            public string crime;
            public string accessory;
            public string bodyColor;
            public string accentColor;
            public int power;
            public int agility;
            public int intellect;
            public int spirit;
            // 人物设定案 V0.1 档案字段（与 UI 层 PrisonerDef 同名镜像；读改写往返保这两组文案不丢）
            public string age;
            public string personality;
            public string reason;
            public string hook;
        }

        [Serializable]
        private class JsonTable
        {
            public JsonPrisoner[] prisoners;
        }
    }
}
