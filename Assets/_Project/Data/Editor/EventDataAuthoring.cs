using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;
using FallTower.Core;
using FallTower.Data;
using FallTower.Gameplay;
using FallTower.Inventory;

namespace FallTower.Data.EditorTools
{
    // 事件数值表落盘 + demo 场景接线（同 WeaponItemAuthoring 口径：数值长期家在资产 Inspector，
    // 重跑以本表锚点覆盖；.meta guid 加密，资产/组件引用必须经编辑器 API 落盘）。
    //
    // 15 个 demo 事件（策划案 V2.0(3) §10/§20.1 每类 3 个，一段档为主；检定只走 8/11/18 三档）：
    //   战斗 B1 塔鼠群 / B4 石像卫哨 / B5 蜡像陈列室（demo 怪物三件套，迎战面板 + 场景遭遇战）
    //   解密 D1 星盘对位(智8) / D4 烛影谜墙(神11) / D9 捷径门(智8|力8)——失败烧 20s（§10.3 原则④）
    //   陷阱 T1 落石走廊(敏8) / T2 困缚锁链(力8) / T5 针刺陷阱(敏8)
    //   交易 E1 流浪商人(随机货架：武器/道具各抽3挑1) / E3 黑市盲盒 / E7 钟表匠(+30s, 每局限1)
    //   奖励 R1 军械库(武器3选1) / R2 回响泉(恢复3选1, 每局限2) / R5 回响钟(时间⭐)
    //
    // 单机 demo 改编（联机版由网络层恢复多人方案）：D4 双人复述→闭眼绕行；T2 双人各15s→单人拧锁30s；
    // T1「交出道具垫路」→绕行 30s（EventOption 暂无"失去道具"代价通道）；E3 史诗档由稀有 P04 顶替。
    //
    // 场景接线（Job8 场景矩阵扩产前的最小演示集）：
    //   Room=F1·B1（复用 CombatEncounter_Rat）；Floor2_Room=B4；Floor3_Room=B5；Floor4_Room=R1；
    //   Game/Floor2~4_Game 选路大厅中央加侦读石碑 RouteStone（§11.3，报本层房间事件）；
    //   EventGallery.scene=12 个非战斗事件陈列房（dev 验证场景；已进构建列表便于运行时验证，发布前手动关闭）。
    public static class EventDataAuthoring
    {
        private const string ValuesDir = "Assets/_Project/Data/Values";
        private const string EventDir = ValuesDir + "/Events";
        private const string WeaponDir = ValuesDir + "/Weapons";
        private const string ItemDir = ValuesDir + "/Items";
        private const string MaterialDir = "Assets/_Project/Art/Materials";
        private const string GalleryScenePath = "Assets/Scenes/EventGallery.scene";

        [MenuItem("FallTower/生成事件表与演示接线")]
        public static void GenerateAll()
        {
            if (!AssetDatabase.IsValidFolder(EventDir)) AssetDatabase.CreateFolder(ValuesDir, "Events");
            if (!AssetDatabase.IsValidFolder(MaterialDir)) AssetDatabase.CreateFolder("Assets/_Project/Art", "Materials");

            var loaded = new Dictionary<string, EventDefinition>();
            int count = 0;
            foreach (var row in EventTable())
            {
                EnsureEventAsset(row);
                loaded[row.Id] = AssetDatabase.LoadAssetAtPath<EventDefinition>(EventPath(row));
                count++;
            }
            // 立即落盘：EnsureEventAsset 的 SerializedObject 写入先在内存，中途多次 OpenScene 会让台座刷写
            // 读到资产磁盘旧值（新增字段无记录=false），把台座 _repeatable 错刷回 0（2026-10-21 实测）
            AssetDatabase.SaveAssets();

            WireDemoScenes(loaded);
            EnsureGalleryScene(loaded);
            AssetDatabase.SaveAssets();

            var open = EditorSceneManager.OpenScene("Assets/Scenes/Room.scene", OpenSceneMode.Single);
            Debug.Log("[EventAuthoring] 完成：事件资产 " + count + " 件（Data/Values/Events）；"
                + "战斗房 B1/B4/B5 与奖励房 R1 已接 RoomEvent；4 个选路大厅已立侦读石碑；"
                + "验证陈列房 " + GalleryScenePath + " 就绪（12 非战斗事件；已进构建列表便于运行时验证，发布前手动关闭）。");
        }

        // —— 事件资产 ——

        private class EventRow
        {
            public string Id, Ascii, Name, Desc, EncounterNote;
            public EventDefinition.EventKind Kind;
            public int Tier;
            public bool Repeatable, OncePerFloor = true;
            public int MaxUses;              // 每局限次（0=不限；成功结算才计 1 次——文案口径：E7 每局 1 / R2 每局 2）
            public string ExhaustedText;     // 本局用尽后再交互的提示文案
            public EventDefinition.EventOption[] Options;
        }

        private static string EventPath(EventRow row)
        {
            return EventDir + "/event_" + row.Id.ToLower() + "_" + row.Ascii + ".asset";
        }

        private static EventDefinition.EventOption Opt(string text, AttributeKind gate, int tier,
            int coins = 0, float seconds = 0, int damage = 0, bool damageMind = false,
            RewardBundleEx reward = null, int shuffle = 0, string failText = null, float failBurn = 0,
            int failDamage = 0, bool failDamageMind = false)
        {
            var o = new EventDefinition.EventOption
            {
                optionText = text,
                gateAttribute = gate,
                gateTier = tier,
                costCoins = coins,
                costSeconds = seconds,
                costDamage = damage,
                costDamageIsMind = damageMind,
                shufflePoolCount = shuffle,
                failText = failText ?? "",
                failBurnSeconds = failBurn,
                failDamage = failDamage,
                failDamageIsMind = failDamageMind,
            };
            if (reward != null)
            {
                o.reward = new EventDefinition.RewardBundle
                {
                    coins = reward.Coins,
                    bonusSeconds = reward.BonusSeconds,
                    randomDraw = reward.RandomDraw,
                    items = LoadItems(reward.ItemIds),
                    pickPool = LoadItems(reward.PickPool),
                    weaponPool = LoadWeapons(reward.WeaponPool),
                };
            }
            return o;
        }

        private class RewardBundleEx
        {
            public int Coins;
            public float BonusSeconds;
            public bool RandomDraw;
            public string[] ItemIds;
            public string[] PickPool;
            public string[] WeaponPool;
        }

        private static ItemDefinition[] LoadItems(string[] ids)
        {
            if (ids == null) return null;
            var list = new List<ItemDefinition>();
            foreach (var id in ids)
            {
                // 文件名口径 = WeaponItemAuthoring.ItemTable（item_编号小写_ascii）；demo 道具池全表
                // （E1 杂货货架以全池 12 件随机抽 3 上架）
                var map = new Dictionary<string, string>
                {
                    { "C01", "salve" }, { "C02", "nightbell" }, { "C03", "whispermask" },
                    { "C04", "blackbox" }, { "C05", "puzzlehint" }, { "C06", "sandshard" },
                    { "C08", "loosebalm" }, { "C09", "painstop" }, { "C11", "clearcandle" },
                    { "C12", "waxseal" }, { "C17", "wakesalt" }, { "P04", "blankwax" },
                };
                var path = ItemDir + "/item_" + id.ToLower() + "_" + map[id] + ".asset";
                var def = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
                if (def == null) Debug.LogError("[EventAuthoring] 缺道具资产 " + path + "（先跑「FallTower/生成武器与道具表」）");
                list.Add(def);
            }
            return list.ToArray();
        }

        private static WeaponDefinition[] LoadWeapons(string[] ids)
        {
            if (ids == null) return null;
            // demo 武器货架全表（W01 徒手为兜底专供不上架；E1 军械货架以 7 件随机抽 3 上架）
            var map = new Dictionary<string, string>
            {
                { "W02", "ironsword" }, { "W03", "shortbow" }, { "W04", "multiknife" },
                { "W05", "hammeraxe" }, { "W07", "censerflail" }, { "W08", "gravecrow" }, { "W09", "hunterspear" },
            };
            var list = new List<WeaponDefinition>();
            foreach (var id in ids)
            {
                var path = WeaponDir + "/weapon_" + id.ToLower() + "_" + map[id] + ".asset";
                var def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
                if (def == null) Debug.LogError("[EventAuthoring] 缺武器资产 " + path);
                list.Add(def);
            }
            return list.ToArray();
        }

        private static List<EventRow> EventTable()
        {
            var t = new List<EventRow>
            {
                // —— 战斗 ×3（demo 怪物三件套；方案按钮由 EventPanel.ShowCombat 的「迎战」承担）——
                new EventRow { Id="B1", Ascii="towerrat", Name="塔鼠群", Kind=EventDefinition.EventKind.Combat, Tier=1,
                    Desc="碎砖堆窸窣作响——塔鼠从瓦砾间围拢过来，绯红的眼睛映着烛光。斩杀七只以上可再抖落 2 枚回响币。",
                    EncounterNote="塔鼠群（demo 场景摆 1 只）" },
                new EventRow { Id="B4", Ascii="statueguard", Name="石像卫哨", Kind=EventDefinition.EventKind.Combat, Tier=1,
                    Desc="走廊两侧的石像在你经过时睁开了眼。石壳之躯免疫控制，沉重、缓慢、不知疲倦——锤斧对石造物 +1。",
                    EncounterNote="石像卫（免疫控制；锤斧 +1）" },
                new EventRow { Id="B5", Ascii="waxman", Name="蜡像陈列室", Kind=EventDefinition.EventKind.Combat, Tier=1,
                    Desc="陈列架上的蜡人齐刷刷转过蜡白的脸。击倒它们，架子后的宝箱才会露出来。",
                    EncounterNote="蜡人（击倒喷蜡 −1 敏捷；全灭后宝箱开）" },

                // —— 解密 ×3（失败烧 20s/次，§10.3 原则④）——
                new EventRow { Id="D1", Ascii="astrolabe", Name="星盘对位", Kind=EventDefinition.EventKind.Puzzle, Tier=1,
                    Desc="青铜星盘卡在门心，环上刻着残缺的星图。对位正确，门后的暗格才会开。", Options=new[]{
                        Opt("以智慧推演星轨", AttributeKind.Wit, 8, reward:new RewardBundleEx{ Coins=2 },
                            failText:"星轨错乱，铜环猛地咬住你的手指——", failBurn:20, failDamage:1, failDamageMind:true),
                        Opt("花 2 币向残卷买答案", AttributeKind.Wit, 0, coins:2, reward:new RewardBundleEx{ Coins=2 }),
                        Opt("逐格试错（烧 45 秒）", AttributeKind.Wit, 0, seconds:45, reward:new RewardBundleEx{ Coins=2 }),
                    } },
                new EventRow { Id="D4", Ascii="candleshadow", Name="烛影谜墙", Kind=EventDefinition.EventKind.Puzzle, Tier=1,
                    Desc="墙上烛影摇曳，拼出不该存在的图景。据说凝视它的人能取得场景碎片——也可能被反噬。", Options=new[]{
                        Opt("凝视烛影，直视异象", AttributeKind.Sanity, 11, reward:new RewardBundleEx{ Coins=2 },
                            failText:"烛影陡然反转，你的影子迟了一拍才跟上——", failBurn:20, failDamage:1, failDamageMind:true),
                        Opt("闭眼贴墙绕行（烧 30 秒）", AttributeKind.Sanity, 0, seconds:30),
                    } },
                new EventRow { Id="D9", Ascii="shortcutdoor", Name="捷径门", Kind=EventDefinition.EventKind.Puzzle, Tier=1,
                    Desc="一扇矮门斜插在墙角，门后风声很急——是能省下大段路的捷径。", Options=new[]{
                        Opt("撬研锁簧", AttributeKind.Wit, 8, reward:new RewardBundleEx{ BonusSeconds=60 },
                            failText:"锁簧崩断，回声在门后炸开——惊动了守卫", failBurn:20),
                        Opt("抡肩撞门", AttributeKind.Strength, 8, reward:new RewardBundleEx{ BonusSeconds=60 },
                            failText:"门纹丝不动，巨响引来了守卫", failBurn:20),
                        Opt("花 3 币向守门人买钥匙", AttributeKind.Wit, 0, coins:3, reward:new RewardBundleEx{ BonusSeconds=60 }),
                    } },

                // —— 陷阱 ×3 ——
                new EventRow { Id="T1", Ascii="rockfall", Name="落石走廊", Kind=EventDefinition.EventKind.Trap, Tier=1,
                    Desc="天花板在头顶呻吟，碎石顺着裂纹簌簌落下。这条走廊随时会整个塌下来。", Options=new[]{
                        Opt("看准落石间隙疾行穿过", AttributeKind.Agility, 8),
                        Opt("用脊背撑住悬石，硬扛过去", AttributeKind.Strength, 8, damage:2),
                        Opt("沿侧壁攀附绕行（烧 30 秒）", AttributeKind.Agility, 0, seconds:30),
                    } },
                new EventRow { Id="T2", Ascii="shackle", Name="困缚锁链", Kind=EventDefinition.EventKind.Trap, Tier=1,
                    Desc="一把锈锁卡在必经之路上，锁着的铁链另一头没入墙里。绕是绕不开的。", Options=new[]{
                        Opt("掰开锈锁", AttributeKind.Strength, 8),
                        Opt("耐心拧锁芯（烧 30 秒）", AttributeKind.Strength, 0, seconds:30),
                    } },
                new EventRow { Id="T5", Ascii="needle", Name="针刺陷阱", Kind=EventDefinition.EventKind.Trap, Tier=1,
                    Desc="地砖下藏着淬毒的针阵，踩错的板子会弹出一排细针。", Options=new[]{
                        Opt("随针阵节奏逐板跃过", AttributeKind.Agility, 8),
                        Opt("砸毁机关（烧 20 秒）", AttributeKind.Strength, 8, seconds:20),
                        Opt("以体试阵，硬闯过去", AttributeKind.Agility, 0, damage:1),
                    } },

                // —— 交易 ×3（E1/E3 可重复）——
                // E1 流浪商人（§10.6 "随机出售武器与道具"）：两货架每次结算随机抽 3 件上架、挑 1 件带走；
                // 武器架 4 币（W02-W09 七件不含徒手）/杂货架 3 币（全道具池 12 件，含守夜铃·清醒盐等"来路不明"的反制品）
                new EventRow { Id="E1", Ascii="peddler", Name="流浪商人", Kind=EventDefinition.EventKind.Trade, Tier=1,
                    Desc="灰袍商人守着一辆吱呀作响的推车，车板上摆着来路不明的货——武器与杂货，成色随他心情。他管每个顾客都叫「新来的」。",
                    Repeatable=true, Options=new[]{
                        Opt("付 4 币逛军械货架（随机 3 件挑 1）", AttributeKind.Strength, 0, coins:4,
                            reward:new RewardBundleEx{ WeaponPool=new[]{"W02","W03","W04","W05","W07","W08","W09"} }, shuffle:3),
                        Opt("付 3 币逛杂货货架（随机 3 件挑 1）", AttributeKind.Strength, 0, coins:3,
                            reward:new RewardBundleEx{ PickPool=new[]{"C01","C02","C03","C04","C05","C06","C08","C09","C11","C12","C17","P04"} }, shuffle:3),
                    } },
                new EventRow { Id="E3", Ascii="blackbox", Name="黑市盲盒", Kind=EventDefinition.EventKind.Trade, Tier=1,
                    Desc="一个钉着蜡封的木盒，摇起来哗啦作响。60% 普通货、20% 稀有货、5% 压箱底的宝贝——以及 10% 什么都没有。", Repeatable=true, Options=new[]{
                        Opt("花 4 币开一个盲盒", AttributeKind.Strength, 0, coins:4,
                            reward:new RewardBundleEx{ RandomDraw=true, PickPool=new[]{"C01","C11","P04"} }),
                    } },
                new EventRow { Id="E7", Ascii="clockmaker", Name="钟表匠", Kind=EventDefinition.EventKind.Trade, Tier=2,
                    Desc="老人盘腿坐在一堆齿轮中间，怀里抱着一座和沙漏联动的怀表。「时间嘛，」他说，「可以缝补，但价格不菲。」每局只肯做一单。",
                    MaxUses=1, ExhaustedText="老人把怀表揣回怀里，摇头道：「这一局，塔不会再为你多停留了。」", Options=new[]{
                        Opt("付 3 币校准沙漏（+30 秒）", AttributeKind.Strength, 0, coins:3, reward:new RewardBundleEx{ BonusSeconds=30 }),
                    } },

                // —— 奖励 ×3 ——
                new EventRow { Id="R1", Ascii="armory", Name="军械库", Kind=EventDefinition.EventKind.Reward, Tier=1,
                    Desc="铁架上插着三件还堪用的武器，油布下的钢口仍泛着光。守塔人似乎忘了这里。", Options=new[]{
                        Opt("检视军械架（3 选 1）", AttributeKind.Strength, 0, reward:new RewardBundleEx{ WeaponPool=new[]{"W07","W08","W09"} }),
                        Opt("放弃武器，改取 3 币", AttributeKind.Strength, 0, reward:new RewardBundleEx{ Coins=3 }),
                    } },
                new EventRow { Id="R2", Ascii="echospring", Name="回响泉", Kind=EventDefinition.EventKind.Reward, Tier=1,
                    Desc="石缝里渗出一汪发着微光的泉水，喝一口能听见塔的心跳。每局最多两泉。",
                    MaxUses=2, ExhaustedText="泉眼的微光暗了下去——这一局，它流尽了。", Options=new[]{
                        Opt("掬一捧泉水（3 选 1）", AttributeKind.Strength, 0, reward:new RewardBundleEx{ PickPool=new[]{"C01","C09","C06"} }),
                        Opt("放弃候选，换 3 币", AttributeKind.Strength, 0, reward:new RewardBundleEx{ Coins=3 }),
                    } },
                new EventRow { Id="R5", Ascii="echobell", Name="回响钟", Kind=EventDefinition.EventKind.Reward, Tier=1,
                    Desc="一尊青铜小钟悬在石架上，钟身刻满谁也读不懂的铭文。敲响它，塔会听见——时间与危险一起回来。", OncePerFloor=false, Options=new[]{
                        Opt("花 20 秒敲钟（+90 秒，惊动该层敌人）", AttributeKind.Strength, 0, seconds:20, reward:new RewardBundleEx{ BonusSeconds=90 }),
                        Opt("花 45 秒静音拆钟（+45 秒）", AttributeKind.Strength, 0, seconds:45, reward:new RewardBundleEx{ BonusSeconds=45 }),
                    } },
            };
            return t;
        }

        private static void EnsureEventAsset(EventRow row)
        {
            var path = EventPath(row);
            var def = AssetDatabase.LoadAssetAtPath<EventDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<EventDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }
            var so = new SerializedObject(def);
            so.FindProperty("_eventId").stringValue = row.Id;
            so.FindProperty("_displayName").stringValue = row.Name;
            so.FindProperty("_kind").enumValueIndex = (int)row.Kind;
            so.FindProperty("_tier").intValue = row.Tier;
            so.FindProperty("_description").stringValue = row.Desc;
            so.FindProperty("_encounterNote").stringValue = row.EncounterNote ?? "";
            so.FindProperty("_oncePerFloor").boolValue = row.OncePerFloor;
            so.FindProperty("_repeatable").boolValue = row.Repeatable;
            so.FindProperty("_maxUsesPerMatch").intValue = row.MaxUses;
            so.FindProperty("_exhaustedText").stringValue = row.ExhaustedText ?? "";

            var options = so.FindProperty("_options");
            int n = row.Options != null ? row.Options.Length : 0;
            options.arraySize = n;
            for (int i = 0; i < n; i++)
            {
                var src = row.Options[i];
                var dst = options.GetArrayElementAtIndex(i);
                dst.FindPropertyRelative("optionText").stringValue = src.optionText;
                dst.FindPropertyRelative("gateAttribute").enumValueIndex = (int)src.gateAttribute;
                dst.FindPropertyRelative("gateTier").intValue = src.gateTier;
                dst.FindPropertyRelative("gateModifier").intValue = src.gateModifier;
                dst.FindPropertyRelative("costCoins").intValue = src.costCoins;
                dst.FindPropertyRelative("costSeconds").floatValue = src.costSeconds;
                dst.FindPropertyRelative("costDamage").intValue = src.costDamage;
                dst.FindPropertyRelative("costDamageIsMind").boolValue = src.costDamageIsMind;
                dst.FindPropertyRelative("shufflePoolCount").intValue = src.shufflePoolCount;
                dst.FindPropertyRelative("failText").stringValue = src.failText ?? "";
                dst.FindPropertyRelative("failBurnSeconds").floatValue = src.failBurnSeconds;
                dst.FindPropertyRelative("failDamage").intValue = src.failDamage;
                dst.FindPropertyRelative("failDamageIsMind").boolValue = src.failDamageIsMind;

                var reward = dst.FindPropertyRelative("reward");
                if (src.reward != null)
                {
                    reward.FindPropertyRelative("coins").intValue = src.reward.coins;
                    reward.FindPropertyRelative("bonusSeconds").floatValue = src.reward.bonusSeconds;
                    reward.FindPropertyRelative("randomDraw").boolValue = src.reward.randomDraw;
                    WriteRefs(reward.FindPropertyRelative("items"), src.reward.items);
                    WriteRefs(reward.FindPropertyRelative("pickPool"), src.reward.pickPool);
                    WriteRefs(reward.FindPropertyRelative("weaponPool"), src.reward.weaponPool);
                }
                else
                {
                    reward.FindPropertyRelative("coins").intValue = 0;
                    reward.FindPropertyRelative("bonusSeconds").floatValue = 0f;
                    reward.FindPropertyRelative("randomDraw").boolValue = false;
                    WriteRefs(reward.FindPropertyRelative("items"), null);
                    WriteRefs(reward.FindPropertyRelative("pickPool"), null);
                    WriteRefs(reward.FindPropertyRelative("weaponPool"), null);
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
        }

        private static void WriteRefs(SerializedProperty arrayProp, UnityEngine.Object[] values)
        {
            int n = values != null ? values.Length : 0;
            arrayProp.arraySize = n;
            for (int i = 0; i < n; i++)
                arrayProp.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        // —— 场景接线（幂等）——

        private static void WireDemoScenes(Dictionary<string, EventDefinition> ev)
        {
            // F1：塔鼠群（复用既有 CombatEncounter_Rat；RoomEvent 触发区摆在房门口，先 E 后自动遭遇兜底）
            EditorSceneManager.OpenScene("Assets/Scenes/Room.scene", OpenSceneMode.Single);
            var ratEncounter = GameObject.Find("CombatEncounter_Rat");
            if (ratEncounter != null)
            {
                // 垂直切片手摆的遭遇战不经过 EnsureCombatEncounter：此处幂等补刷主题掉落表（Job5 §8.7）
                var encSo = new SerializedObject(ratEncounter.GetComponent<CombatEncounter>());
                encSo.FindProperty("_dropTable").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<DropTableAsset>("Assets/_Project/Data/Values/Drops/drop_table.asset");
                encSo.ApplyModifiedPropertiesWithoutUndo();
            }
            EnsureRoomEventTrigger("RoomEvent_TowerRat", new Vector3(0f, 1.5f, -3.8f), new Vector3(7f, 3f, 2.5f),
                ev["B1"], ratEncounter != null ? ratEncounter.GetComponent<CombatEncounter>() : null);
            SaveOpen("Room");

            // F2：石像卫哨（占位敌体 + 遭遇战 + 事件触发）
            EditorSceneManager.OpenScene("Assets/Scenes/Floor2_Room.scene", OpenSceneMode.Single);
            var statue = EnsureEnemyPlaceholder("StatueGuard_A", new Vector3(0.9f, 0f, 1.8f), new Vector3(1.1f, 1.9f, 0.7f), "MatDemoStatueGuard", new Color(0.52f, 0.52f, 0.50f));
            var statueEnc = EnsureCombatEncounter("CombatEncounter_Statue", new Vector3(0f, 0f, 2.2f), statue, "monster_e02_statueguard");
            EnsureRoomEventTrigger("RoomEvent_StatueGuard", new Vector3(0f, 1.5f, -3.8f), new Vector3(7f, 3f, 2.5f), ev["B4"], statueEnc);
            SaveOpen("Floor2_Room");

            // F3：蜡像陈列室
            EditorSceneManager.OpenScene("Assets/Scenes/Floor3_Room.scene", OpenSceneMode.Single);
            var wax = EnsureEnemyPlaceholder("WaxMan_A", new Vector3(0.9f, 0f, 1.8f), new Vector3(0.9f, 1.5f, 0.6f), "MatDemoWaxMan", new Color(0.86f, 0.82f, 0.70f));
            var waxEnc = EnsureCombatEncounter("CombatEncounter_Wax", new Vector3(0f, 0f, 2.2f), wax, "monster_e03_waxman");
            EnsureRoomEventTrigger("RoomEvent_WaxMan", new Vector3(0f, 1.5f, -3.8f), new Vector3(7f, 3f, 2.5f), ev["B5"], waxEnc);
            SaveOpen("Floor3_Room");

            // F4：军械库（非战斗事件 + 立柱台座视觉锚）
            EditorSceneManager.OpenScene("Assets/Scenes/Floor4_Room.scene", OpenSceneMode.Single);
            EnsureEventPedestal("EventPedestal_Armory", new Vector3(0f, 0.5f, 2.0f), ev["R1"]);
            SaveOpen("Floor4_Room");

            // 选路大厅石碑：Game/Floor2~4_Game 中央立侦读石碑，报本层房间事件（§11.3）
            WireRouteStone("Assets/Scenes/Game.scene", ev["B1"]);
            WireRouteStone("Assets/Scenes/Floor2_Game.scene", ev["B4"]);
            WireRouteStone("Assets/Scenes/Floor3_Game.scene", ev["B5"]);
            WireRouteStone("Assets/Scenes/Floor4_Game.scene", ev["R1"]);
        }

        private static void SaveOpen(string label)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(sc);
            EditorSceneManager.SaveScene(sc);
            Debug.Log("[EventAuthoring] " + label + " 接线完成并保存");
        }

        private static void WireRouteStone(string scenePath, EventDefinition floorEvent)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

            var stone = GameObject.Find("Stone_Reader");
            if (stone == null)
            {
                stone = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stone.name = "Stone_Reader";
                Object.DestroyImmediate(stone.GetComponent<Collider>());
                stone.transform.position = new Vector3(0f, 0.9f, 0f);
                stone.transform.localScale = new Vector3(0.7f, 1.8f, 0.5f);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/MatDemoRouteStone.mat");
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Standard"));
                    mat.color = new Color(0.40f, 0.38f, 0.36f);
                    AssetDatabase.CreateAsset(mat, MaterialDir + "/MatDemoRouteStone.mat");
                }
                stone.GetComponent<Renderer>().sharedMaterial = mat;

                var trigger = new GameObject("ReaderTrigger");
                trigger.transform.SetParent(stone.transform, false);
                var box = trigger.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(4.4f, 3f, 4f); // 世界 3×2.2m 判定圈
            }

            var route = stone.GetComponent<RouteStone>();
            if (route == null) route = stone.AddComponent<RouteStone>();
            var so = new SerializedObject(route);
            var rooms = so.FindProperty("_pathRooms");
            rooms.arraySize = 1;
            rooms.GetArrayElementAtIndex(0).objectReferenceValue = floorEvent;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(sc);
            EditorSceneManager.SaveScene(sc);
            Debug.Log("[EventAuthoring] " + scenePath + " 侦读石碑就位（简报=" + floorEvent.EventId + "）");
        }

        private static CombatEncounter EnsureCombatEncounter(string name, Vector3 pos, Transform enemy, string monsterAssetName)
        {
            var go = GameObject.Find(name);
            if (go == null)
            {
                go = new GameObject(name);
                go.transform.position = pos;
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(7f, 2.5f, 5.2f);
                go.AddComponent<CombatEncounter>();
            }
            var def = AssetDatabase.LoadAssetAtPath<MonsterDefinition>("Assets/_Project/Data/Values/Monsters/" + monsterAssetName + ".asset");
            var enc = go.GetComponent<CombatEncounter>();
            var so = new SerializedObject(enc);
            var defs = so.FindProperty("_enemyDefinitions");
            defs.arraySize = 1;
            defs.GetArrayElementAtIndex(0).objectReferenceValue = def;
            var enemies = so.FindProperty("_enemies");
            enemies.arraySize = 1;
            enemies.GetArrayElementAtIndex(0).objectReferenceValue = enemy;
            // 主题掉落表（Job5 §8.7 表 8-8：E03 蜡人 20% 清心蜡烛 / H02 叛逃修士 50% 低语面具）
            so.FindProperty("_dropTable").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<DropTableAsset>("Assets/_Project/Data/Values/Drops/drop_table.asset");
            so.ApplyModifiedPropertiesWithoutUndo();
            return enc;
        }

        private static Transform EnsureEnemyPlaceholder(string name, Vector3 pos, Vector3 scale, string matName, Color color)
        {
            var go = GameObject.Find(name);
            if (go == null)
            {
                go = new GameObject(name);
                go.transform.position = pos;
                go.AddComponent<CharacterController>();
                var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                visual.name = "PlaceholderVisual";
                Object.DestroyImmediate(visual.GetComponent<Collider>());
                visual.transform.SetParent(go.transform, false);
                visual.transform.localPosition = new Vector3(0f, scale.y * 0.5f, 0f);
                visual.transform.localScale = scale;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/" + matName + ".mat");
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Standard"));
                    mat.color = color;
                    AssetDatabase.CreateAsset(mat, MaterialDir + "/" + matName + ".mat");
                }
                visual.GetComponent<Renderer>().sharedMaterial = mat;
            }
            return go.transform;
        }

        // 房间事件触发区（入口处按 E 开面板；战斗事件同时保留深处的自动遭遇兜底）
        // _repeatable 从事件资产刷写（E1/E3 可重复交易是事件本性；2026-10-21 修复：此前硬编码 false，可重复交易在台座上被锁一次）
        private static void EnsureRoomEventTrigger(string name, Vector3 pos, Vector3 size, EventDefinition def, CombatEncounter encounter)
        {
            var go = GameObject.Find(name);
            if (go == null)
            {
                go = new GameObject(name);
                go.transform.position = pos;
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = size;
                go.AddComponent<RoomEvent>();
            }
            var so = new SerializedObject(go.GetComponent<RoomEvent>());
            so.FindProperty("_event").objectReferenceValue = def;
            so.FindProperty("_combatEncounter").objectReferenceValue = encounter;
            so.FindProperty("_repeatable").boolValue = def != null && def.Repeatable;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 非战斗事件台座：视觉方块 + E 触发区（触发区略大罩住台座前空间）
        // _repeatable 从事件资产刷写（2026-10-21 修复：此前创建时硬编码 false，E1/E3 可重复交易被台座锁一次）
        private static void EnsureEventPedestal(string name, Vector3 pos, EventDefinition def)
        {
            var go = GameObject.Find(name);
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.position = pos;
                go.transform.localScale = new Vector3(0.8f, 1.0f, 0.8f);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/MatDemoRouteStone.mat");
                if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;

                var trigger = new GameObject(name + "_Trigger");
                trigger.transform.SetParent(go.transform, false);
                var box = trigger.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(4f, 2.4f, 4f); // 台座 0.8 缩放：局部 4 ≈ 世界 3.2m 判定圈

                trigger.AddComponent<RoomEvent>();
            }
            // 幂等刷写：已有台座也要同步事件引用与可重复性（重跑菜单时资产口径变化即生效）
            var roomEvent = go.GetComponentInChildren<RoomEvent>(true);
            if (roomEvent != null)
            {
                var so = new SerializedObject(roomEvent);
                so.FindProperty("_event").objectReferenceValue = def;
                so.FindProperty("_repeatable").boolValue = def != null && def.Repeatable;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // —— 验证陈列房（dev 场景；已进构建列表便于运行时验证，发布前手动关闭）：12 个非战斗事件台座一排 ——
        // 战斗 3 件已在 Room/Floor2~3_Room 接线，陈列房只收非战斗事件，避免重复遭遇战。

        private static void EnsureGalleryScene(Dictionary<string, EventDefinition> ev)
        {
            var sc = EditorSceneManager.GetSceneByName("EventGallery");
            if (!sc.IsValid()) sc = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            else sc = EditorSceneManager.OpenScene(GalleryScenePath, OpenSceneMode.Single);

            if (GameObject.Find("Gallery_Floor") == null)
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "Gallery_Floor";
                floor.transform.position = new Vector3(0f, -0.25f, 0f);
                floor.transform.localScale = new Vector3(34f, 0.5f, 12f);

                var light = new GameObject("Gallery_Light");
                light.AddComponent<Light>();
                light.GetComponent<Light>().type = LightType.Directional;
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

                var spawn = new GameObject("Spawn_Default");
                spawn.transform.position = new Vector3(0f, 0.1f, -4f);
            }

            // 场景流程宿主：进场景生成玩家并构建属性（事件面板门槛状态要读属性）；幂等补挂+接线
            var flowGo = GameObject.Find("SceneFlow");
            if (flowGo == null) flowGo = new GameObject("SceneFlow");
            if (flowGo.GetComponent<SceneFlow>() == null) flowGo.AddComponent<SceneFlow>();
            var flowSo = new SerializedObject(flowGo.GetComponent<SceneFlow>());
            flowSo.FindProperty("_playerPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Gameplay/PlayerFirstPerson.prefab");
            flowSo.FindProperty("_defaultSpawn").objectReferenceValue = GameObject.Find("Spawn_Default").transform;
            flowSo.ApplyModifiedPropertiesWithoutUndo();

            string[] ids = { "D1", "D4", "D9", "T1", "T2", "T5", "E1", "E3", "E7", "R1", "R2", "R5" };
            for (int i = 0; i < ids.Length; i++)
            {
                float x = (i % 6 - 2.5f) * 4.6f;
                float z = i < 6 ? -6f : 6f;
                // ⚠ ev[id] 经 WireDemoScenes 的 8 次 OpenScene(Single) 后是 Unity 假 null（资产实例已销毁，
                //   序列化引用走 guid 不受影响、但读实例字段如 Repeatable 全废）：此处必须重新 Load 拿活实例
                var def = ev[ids[i]] != null ? ev[ids[i]] : ReloadEvent(ids[i]);
                EnsureEventPedestal("Pedestal_" + ids[i], new Vector3(x, 0.5f, z), def);
            }

            EditorSceneManager.MarkSceneDirty(sc);
            EditorSceneManager.SaveScene(sc, GalleryScenePath);
        }

        // 假 null 兜底重载：按事件 ID 从锚点表重查路径并重新 Load（活实例）
        private static EventDefinition ReloadEvent(string id)
        {
            foreach (var row in EventTable())
                if (row.Id == id)
                    return AssetDatabase.LoadAssetAtPath<EventDefinition>(EventPath(row));
            return null;
        }
    }
}
