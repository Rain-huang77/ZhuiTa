using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using FallTower.Core;
using FallTower.Data;
using FallTower.Gameplay;
using FallTower.Inventory;

namespace FallTower.Data.EditorTools
{
    // 武器/道具数值表落盘 + 玩家 prefab 接线（同 GameDataAuthoring 口径：数值的长期家在资产 Inspector，
    // 重跑以本表锚点覆盖；.meta guid 加密，资产必须经编辑器 API 落盘）。
    // 附带：Room 场景锤斧演示拾取块（换装/攻速档手感）；全场景背包断引用清理
    // （队友缺失 ItemDefinition 的遗留——改初始装备发放制后，场景序列化的演示物品作废剔除）。
    public static class WeaponItemAuthoring
    {
        private const string ValuesDir = "Assets/_Project/Data/Values";
        private const string WeaponDir = ValuesDir + "/Weapons";
        private const string ItemDir = ValuesDir + "/Items";
        private const string PlayerPrefabPath = "Assets/_Project/Gameplay/PlayerFirstPerson.prefab";
        private const string MaterialDir = "Assets/_Project/Art/Materials";

        [MenuItem("FallTower/生成武器与道具表")]
        public static void GenerateAll()
        {
            if (!AssetDatabase.IsValidFolder(ValuesDir)) AssetDatabase.CreateFolder("Assets/_Project/Data", "Values");
            if (!AssetDatabase.IsValidFolder(WeaponDir)) AssetDatabase.CreateFolder(ValuesDir, "Weapons");
            if (!AssetDatabase.IsValidFolder(ItemDir)) AssetDatabase.CreateFolder(ValuesDir, "Items");
            if (!AssetDatabase.IsValidFolder(MaterialDir)) AssetDatabase.CreateFolder("Assets/_Project/Art", "Materials");

            int weapons = 0, items = 0;
            foreach (var row in WeaponTable()) { EnsureWeaponAsset(row); weapons++; }
            foreach (var row in ItemTable()) { EnsureItemAsset(row); items++; }

            WirePlayerPrefab();
            EnsureDemoRoomBlock();
            AssetDatabase.SaveAssets();

            Debug.Log("[Authoring] 完成：武器 " + weapons + " 件、道具 " + items + " 件；"
                + "玩家 prefab 武器栏（徒手 W01 兜底）+ 初始装备发放器（4 职业 kit）已接线；Room 演示拾取块就位。");
        }

        // —— 表（V2.0(3) §6.2/§6.3 demo 8 武器：徒手/铁剑/短弓/多用匕首/锤斧/烛台连枷/撬墓撬棍/猎人短矛）——

        private class WeaponRow
        {
            public string Id, Ascii, Name, Trait, Desc;
            public WeaponDefinition.Grade Grade;
            public int Power, Sell;
            public AttackSpeedTier Tier;
        }

        private static List<WeaponRow> WeaponTable()
        {
            var t = new List<WeaponRow>
            {
                new WeaponRow { Id = "W01", Ascii = "fist", Name = "徒手", Grade = WeaponDefinition.Grade.Common, Power = 0, Tier = AttackSpeedTier.Fast, Sell = 0, Trait = "最终伤害至少为 1", Desc = "空手也是武器——拳头不会被塔收缴。" },
                new WeaponRow { Id = "W02", Ascii = "ironsword", Name = "铁剑", Grade = WeaponDefinition.Grade.Common, Power = 1, Tier = AttackSpeedTier.Standard, Sell = 2, Trait = "对被束缚目标伤害 +1", Desc = "制式配剑；剑柄上刻着一位守城老兵的名字。" },
                new WeaponRow { Id = "W03", Ascii = "shortbow", Name = "短弓", Grade = WeaponDefinition.Grade.Common, Power = 1, Tier = AttackSpeedTier.Standard, Sell = 2, Trait = "远程，翻滚射击", Desc = "短弓与半袋箭——塔里到处是可以借力的墙沿。" },
                new WeaponRow { Id = "W04", Ascii = "multiknife", Name = "多用匕首", Grade = WeaponDefinition.Grade.Common, Power = 0, Tier = AttackSpeedTier.Fastest, Sell = 2, Trait = "可开门撬锁", Desc = "既是刀也是钥匙——它开过的东西比它划过的多。" },
                new WeaponRow { Id = "W05", Ascii = "hammeraxe", Name = "锤斧", Grade = WeaponDefinition.Grade.Common, Power = 2, Tier = AttackSpeedTier.Slow, Sell = 2, Trait = "对石造物 +1", Desc = "沉重的开路家伙，抡起来很慢，落下去很实。" },
                new WeaponRow { Id = "W07", Ascii = "censerflail", Name = "烛台连枷", Grade = WeaponDefinition.Grade.Common, Power = 1, Tier = AttackSpeedTier.Standard, Sell = 2, Trait = "对蜡人 +1", Desc = "链尾蜡泪里封着一小片烧焦病历。" },
                new WeaponRow { Id = "W08", Ascii = "gravecrow", Name = "撬墓撬棍", Grade = WeaponDefinition.Grade.Common, Power = 1, Tier = AttackSpeedTier.Standard, Sell = 2, Trait = "可开门撬锁；对石造物 +1", Desc = "棍头沾着桥基灰浆，握柄却刻着墓园编号。" },
                new WeaponRow { Id = "W09", Ascii = "hunterspear", Name = "猎人短矛", Grade = WeaponDefinition.Grade.Common, Power = 1, Tier = AttackSpeedTier.Standard, Sell = 2, Trait = "先手顺位 +1", Desc = "矛身系着军队认路的红布，结法属于山林猎人。" },
            };
            return t;
        }

        private static void EnsureWeaponAsset(WeaponRow row)
        {
            var path = WeaponDir + "/weapon_" + row.Id.ToLower() + "_" + row.Ascii + ".asset";
            var def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<WeaponDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }
            var so = new SerializedObject(def);
            so.FindProperty("_weaponId").stringValue = row.Id;
            so.FindProperty("_displayName").stringValue = row.Name;
            so.FindProperty("_grade").enumValueIndex = (int)row.Grade;
            so.FindProperty("_description").stringValue = row.Desc;
            so.FindProperty("_power").intValue = row.Power;
            so.FindProperty("_speedTier").enumValueIndex = (int)row.Tier;
            so.FindProperty("_traitText").stringValue = row.Trait;
            so.FindProperty("_sellPrice").intValue = row.Sell;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
        }

        // —— 表（V2.0(3) §7.2/§7.3/§7.5 demo 12 道具：含 2 件诅咒反制品 C02/C17 之外的完整效果字段）——

        private class ItemRow
        {
            public string Id, Ascii, Name, EffectText, Desc;
            public ItemDefinition.Category Category;
            public ItemDefinition.Rarity Rarity;
            public ItemDefinition.EffectKind Effect;
            public int Value, Price, Limit, Stack;
        }

        private static List<ItemRow> ItemTable()
        {
            var t = new List<ItemRow>
            {
                new ItemRow { Id = "C01", Ascii = "salve", Name = "药膏", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.HealCrossDomain, Value = 2, Price = 2, Limit = 3, Stack = 3, EffectText = "恢复 2 点属性（可跨域）", Desc = "装在粗陶罐里的药膏，味道很冲。" },
                new ItemRow { Id = "C02", Ascii = "nightbell", Name = "守夜铃", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.WardDarkHand, Value = 1, Price = 4, Limit = 2, Stack = 1, EffectText = "下一次被暗手指向时，免受伤害与破坏", Desc = "铃声很小，但黑暗会退让一次。" },
                new ItemRow { Id = "C03", Ascii = "whispermask", Name = "低语面具", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.SpiritRider, Value = 1, Price = 6, Limit = 0, Stack = 1, EffectText = "普攻附带 1 点媒介威力的精神伤害（对怪物无效）", Desc = "内侧乳名会随呼吸低声重复。" },
                new ItemRow { Id = "C04", Ascii = "blackbox", Name = "黑市盲盒", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.RandomBox, Value = 1, Price = 4, Limit = 0, Stack = 1, EffectText = "随机稀有档及以下道具，小概率空盒", Desc = "他管所有玩家叫新来的——没人知道他来了多久。" },
                new ItemRow { Id = "C05", Ascii = "puzzlehint", Name = "解谜提示", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.PuzzleHint, Value = 1, Price = 2, Limit = 0, Stack = 3, EffectText = "长谜题提示余额 +1（消耗 1 次）", Desc = "塔志的一角，抄写得很潦草。" },
                new ItemRow { Id = "C06", Ascii = "sandshard", Name = "沙漏碎片", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.TimeBonus, Value = 45, Price = 5, Limit = 3, Stack = 3, EffectText = "沙漏 +45 秒", Desc = "指缝里漏下的时间，居然还能捡回来。" },
                new ItemRow { Id = "C08", Ascii = "loosebalm", Name = "松缚膏", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.UnbindRescue, Value = 1, Price = 3, Limit = 0, Stack = 2, EffectText = "立即解除自身或相邻一名队友的困缚", Desc = "闻起来像松节油和自由。" },
                new ItemRow { Id = "C09", Ascii = "painstop", Name = "止痛针剂", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.AddShield, Value = 1, Price = 3, Limit = 2, Stack = 2, EffectText = "下一次受到的伤害吸收 1 点", Desc = "疼痛只是被推迟了。" },
                new ItemRow { Id = "C11", Ascii = "clearcandle", Name = "清心蜡烛", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Rare, Effect = ItemDefinition.EffectKind.CleanseSpirit, Value = 1, Price = 5, Limit = 0, Stack = 2, EffectText = "清除 1 个精神弱化与 1 个诅咒；下一房神志检定 +1", Desc = "点燃它，低语就得先敲敲门。" },
                new ItemRow { Id = "C12", Ascii = "waxseal", Name = "火漆封印", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Rare, Effect = ItemDefinition.EffectKind.SealFromBreak, Value = 1, Price = 5, Limit = 2, Stack = 2, EffectText = "贴在武器/道具上：本局免疫「破坏」", Desc = "火漆上压着无名者的指痕——塔也讲究契约。" },
                new ItemRow { Id = "C17", Ascii = "wakesalt", Name = "清醒盐", Category = ItemDefinition.Category.Consumable, Rarity = ItemDefinition.Rarity.Common, Effect = ItemDefinition.EffectKind.CleanseCurse, Value = 1, Price = 3, Limit = 4, Stack = 4, EffectText = "清除自身 1 个内奸诅咒", Desc = "盐粒落在舌尖时，你想起门是从外面锁上的。" },
                new ItemRow { Id = "P04", Ascii = "blankwax", Name = "空蜡封", Category = ItemDefinition.Category.Passive, Rarity = ItemDefinition.Rarity.Rare, Effect = ItemDefinition.EffectKind.FirstBreakSave, Value = 1, Price = 6, Limit = 0, Stack = 1, EffectText = "你的一件道具首次被「破坏」时不受损", Desc = "一枚没用过的火漆，替你挡了一次无声的灾。" },
            };
            return t;
        }

        private static void EnsureItemAsset(ItemRow row)
        {
            var path = ItemDir + "/item_" + row.Id.ToLower() + "_" + row.Ascii + ".asset";
            var def = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<ItemDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }
            var so = new SerializedObject(def);
            so.FindProperty("_itemId").stringValue = row.Id;
            so.FindProperty("_displayName").stringValue = row.Name;
            so.FindProperty("_category").enumValueIndex = (int)row.Category;
            so.FindProperty("_rarity").enumValueIndex = (int)row.Rarity;
            so.FindProperty("_description").stringValue = row.Desc;
            so.FindProperty("_effectText").stringValue = row.EffectText;
            so.FindProperty("_maxStack").intValue = row.Stack;
            so.FindProperty("_effect").enumValueIndex = (int)row.Effect;
            so.FindProperty("_effectValue").intValue = row.Value;
            so.FindProperty("_price").intValue = row.Price;
            so.FindProperty("_purchaseLimit").intValue = row.Limit;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
        }

        private static WeaponDefinition LoadWeapon(string id)
        {
            foreach (var row in WeaponTable())
            {
                if (row.Id != id) continue;
                return AssetDatabase.LoadAssetAtPath<WeaponDefinition>(WeaponDir + "/weapon_" + row.Id.ToLower() + "_" + row.Ascii + ".asset");
            }
            return null;
        }

        private static ItemDefinition LoadItem(string id)
        {
            foreach (var row in ItemTable())
            {
                if (row.Id != id) continue;
                return AssetDatabase.LoadAssetAtPath<ItemDefinition>(ItemDir + "/item_" + row.Id.ToLower() + "_" + row.Ascii + ".asset");
            }
            return null;
        }

        // —— 玩家 prefab 接线：PlayerWeaponSlot（徒手兜底）+ StartingKitGranter（demo 4 职业 kit）——

        private static void WirePlayerPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                // 背包组件上 prefab（历史缺口：只在 SampleScene 预置玩家上有实例级覆盖，
                // SceneFlow 生成的玩家一直没背包——热键栏空格渲染、MonsterLootBinder 掉落丢失的根因）
                if (root.GetComponent<PlayerInventory>() == null) root.AddComponent<PlayerInventory>();

                var slot = root.GetComponent<PlayerWeaponSlot>();
                if (slot == null) slot = root.AddComponent<PlayerWeaponSlot>();
                var so = new SerializedObject(slot);
                so.FindProperty("_unarmed").objectReferenceValue = LoadWeapon("W01");
                so.ApplyModifiedPropertiesWithoutUndo();

                var granter = root.GetComponent<StartingKitGranter>();
                if (granter == null) granter = root.AddComponent<StartingKitGranter>();
                var gso = new SerializedObject(granter);
                var kits = gso.FindProperty("_kits");
                kits.arraySize = 4;
                WriteKit(kits.GetArrayElementAtIndex(0), 0, null, new[] { "C05" });  // 作家：手稿本暂以解谜提示代位
                WriteKit(kits.GetArrayElementAtIndex(1), 2, "W03", null);              // 猎人：短弓
                WriteKit(kits.GetArrayElementAtIndex(2), 5, null, new[] { "C01" });    // 护士：药膏x1
                WriteKit(kits.GetArrayElementAtIndex(3), 13, "W02", null);             // 士兵：铁剑
                gso.ApplyModifiedPropertiesWithoutUndo();

                // 右手武器挂载点：锚参数强制写回（自动校准口径——解析后按"世界竖直+朝前"自校，
                // 旧的手工烘焙旋转值作废，防旧实例序列化残留压新默认）
                var mount = root.GetComponent<WeaponMount>();
                if (mount == null) mount = root.AddComponent<WeaponMount>();
                var mso = new SerializedObject(mount);
                // 锚位不在此覆写：_anchorPosition 由"拳窝几何自校准"脚本写进 prefab（2026-10-19），
                // 菜单强制写回会冲掉计算值；这里只保证校准开关在位
                mso.FindProperty("_anchorRotation").vector3Value = Vector3.zero;
                mso.FindProperty("_autoCalibrate").boolValue = true;
                mso.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void WriteKit(SerializedProperty kitProp, int roleIndex, string weaponId, string[] itemIds)
        {
            kitProp.FindPropertyRelative("roleIndex").intValue = roleIndex;
            kitProp.FindPropertyRelative("weapon").objectReferenceValue = weaponId != null ? LoadWeapon(weaponId) : null;
            var items = kitProp.FindPropertyRelative("items");
            items.arraySize = itemIds != null ? itemIds.Length : 0;
            if (itemIds != null)
                for (int i = 0; i < itemIds.Length; i++)
                    items.GetArrayElementAtIndex(i).objectReferenceValue = LoadItem(itemIds[i]);
        }

        // —— Room 场景演示拾取块（锤斧 W05：换装二选 + 慢档垫底手感）——

        private static void EnsureDemoRoomBlock()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Room.scene", OpenSceneMode.Single);
            Transform roomWorld = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Room_World") roomWorld = go.transform;

            var hammer = LoadWeapon("W05");
            if (hammer == null) { Debug.LogError("[Authoring] 找不到 W05 锤斧资产，跳过演示块"); return; }

            var existing = GameObject.Find("WeaponBlock_Hammer");
            if (existing != null)
            {
                var pickup = existing.GetComponentInChildren<WeaponPickup>(true);
                if (pickup != null)
                {
                    var pso = new SerializedObject(pickup);
                    pso.FindProperty("_weapon").objectReferenceValue = hammer;
                    pso.ApplyModifiedPropertiesWithoutUndo();
                }
                // 触发子物体挂在 0.35 缩放方块下：局部 6.3≈世界 2.2m 判定范围（每次重跑顺手校正）
                var triggerBox = existing.GetComponentInChildren<BoxCollider>(true);
                if (triggerBox != null) triggerBox.size = new Vector3(6.3f, 6.3f, 6.3f);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                return;
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/MatWeaponBlockCommon.mat");
            if (mat == null)
            {
                mat = new Material(Shader.Find("Standard"));
                mat.color = new Color(0.85f, 0.85f, 0.85f);
                AssetDatabase.CreateAsset(mat, MaterialDir + "/MatWeaponBlockCommon.mat");
            }

            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = "WeaponBlock_Hammer";
            Object.DestroyImmediate(block.GetComponent<Collider>());
            block.transform.SetParent(roomWorld, false);
            block.transform.localPosition = new Vector3(-1.8f, 0.35f, -1.0f);
            block.transform.localScale = new Vector3(0.35f, 0.35f, 0.35f);
            block.GetComponent<Renderer>().sharedMaterial = mat;

            var triggerGo = new GameObject("Trigger");
            triggerGo.transform.SetParent(block.transform, false);
            var box = triggerGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(6.3f, 6.3f, 6.3f); // 方块 0.35 缩放：局部 6.3≈世界 2.2m 判定范围
            var blockPickup = triggerGo.AddComponent<WeaponPickup>();
            var bso = new SerializedObject(blockPickup);
            bso.FindProperty("_weapon").objectReferenceValue = hammer;
            bso.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Authoring] Room 演示拾取块：锤斧 W05 摆在 (-1.8, 0.35, -1.0)，按 E 拾取可体验换装二选与慢档垫底");
        }

        // —— 场景背包断引用清理（队友缺失 ItemDefinition 遗留；发放制落地后场景演示物作废）——

        [MenuItem("FallTower/清理场景背包断引用")]
        public static void CleanBrokenInventoryRefs()
        {
            int touchedScenes = 0, removedStacks = 0, scanned = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                bool dirty = false;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var inv in root.GetComponentsInChildren<PlayerInventory>(true))
                    {
                        scanned++;
                        var so = new SerializedObject(inv);
                        var stacks = so.FindProperty("_stacks");
                        if (stacks == null || !stacks.isArray || stacks.arraySize == 0) continue;
                        for (int i = stacks.arraySize - 1; i >= 0; i--)
                        {
                            var itemProp = stacks.GetArrayElementAtIndex(i).FindPropertyRelative("item");
                            if (itemProp != null && itemProp.objectReferenceValue == null)
                            {
                                stacks.DeleteArrayElementAtIndex(i);
                                removedStacks++;
                            }
                        }
                        if (so.ApplyModifiedPropertiesWithoutUndo()) dirty = true;
                    }
                }
                if (dirty)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    touchedScenes++;
                }
            }
            Debug.Log("[Authoring] 断引用清理完成：扫描背包宿主 " + scanned + " 个、剔除断引用堆 "
                + removedStacks + " 条、保存场景 " + touchedScenes + " 个（公开掉落物若引用丢失属同一来源，发放制已取代场景序列化演示物）");
        }
    }
}
