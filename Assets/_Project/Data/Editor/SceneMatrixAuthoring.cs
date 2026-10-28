using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using FallTower.Data;
using FallTower.Gameplay;

namespace FallTower.Data.EditorTools
{
    // Job8 场景矩阵扩产（2026-10-28 用户四项拍板：单链 / 事件定表 / 王座厅灰盒先通链路 / Rodin 怪物模型）。
    // demo 口径（策划案 §20.1）：3 下行层 × 每层 3 房 + 简化王座厅；链路 = 大厅 →Room1→Room2→Room3→RestHub→ 下一层/王座厅。
    //
    // ① 新房：Room2/Room3、Floor2_Room2/3、Floor3_Room2/3（克隆本层战斗房壳，剥战斗件，摆非战斗台座）；
    //    事件定表：F1=B1塔鼠群(现有)/D1星盘/E1商人；F2=B4石像卫(现有)/T1落石/R1军械库；F3=B5蜡人(现有)/D4烛影/R2回响泉。
    // ② 门链：三层 Room1 东门改指本层 Room2；Room2 东门指 Room3；Room3 东门指 Rest；西门一律回退一步。
    //    旧 Door_NextLevel 重复触发器（怪房替换遗留，父子两代同指一门）按「保留 |x| 最大者」清理；
    //    F4~7_Room 同样去重；F7_Room 东门 ESCAPE 悬空目标改 Floor7_Game（安全回环）。
    // ③ 大厅修复：Game/Floor3~7_Game 的 Door_A/Door_B 与 Stone_Reader 被 10-27 换模误删——按 Floor2_Game 模板
    //    （参数运行时读取，不硬编码）重建；demo 三层石碑 _pathRooms 刷定表三事件（F4~7 不建石碑：demo 不可达）。
    // ④ Rest.scene 双门挂 RestDoorRouter：下行门按层动态指 Floor{N+1}_Game / ThroneHall；回廊门回本层大厅。
    // ⑤ ThroneHall.scene 灰盒竞技场（复用 RouteHall 工程材质）+ B01 锁链巨像遭遇战（_victoryEndsMatch 战胜即结算）。
    // ⑥ 怪物模型：Assets/_Project/Art/Monsters/ 下 Rodin FBX → wrapper prefab（import-recipe 口径后处理），
    //    换掉战斗房占位/旧模型并重接遭遇战引用；FBX 未入库时占位继续服役（幂等跳过）。
    // ⑦ 新场景进构建列表（幂等）。所有场景操作经 Editor API 落盘（.meta guid 加密，不可手写 YAML）。
    public static class SceneMatrixAuthoring
    {
        private const string ScenesDir = "Assets/Scenes";
        private const string MonstersDir = "Assets/_Project/Art/Monsters";
        private const string RouteHallMats = "Assets/_Project/Art/Rooms/RouteHall/Materials";
        private const string MaterialDir = "Assets/_Project/Art/Materials";
        private const string EventDir = "Assets/_Project/Data/Values/Events";
        private const string BossAsset = "Assets/_Project/Data/Values/Bosses/boss_b01_chaincolossus.asset";
        private const string DropTable = "Assets/_Project/Data/Values/Drops/drop_table.asset";
        private const string PlayerPrefab = "Assets/_Project/Gameplay/PlayerFirstPerson.prefab";

        // —— 三下行层定表（事件 ID；资产文件名映射见 EventAsset）——
        private class FloorPlan
        {
            public string Hall, Room1, Room2, Room3;
            public string[] StoneEvents;          // 石碑 _pathRooms
            public string Room2Event, Room3Event; // 新房事件 ID
        }

        private static readonly FloorPlan[] Plans =
        {
            new FloorPlan { Hall="Game",        Room1="Room",         Room2="Room2",         Room3="Room3",
                StoneEvents=new[]{"B1","D1","E1"}, Room2Event="D1", Room3Event="E1" },
            new FloorPlan { Hall="Floor2_Game", Room1="Floor2_Room",  Room2="Floor2_Room2", Room3="Floor2_Room3",
                StoneEvents=new[]{"B4","T1","R1"}, Room2Event="T1", Room3Event="R1" },
            new FloorPlan { Hall="Floor3_Game", Room1="Floor3_Room",  Room2="Floor3_Room2", Room3="Floor3_Room3",
                StoneEvents=new[]{"B5","D4","R2"}, Room2Event="D4", Room3Event="R2" },
        };

        private static readonly Dictionary<string, string> EventAsset = new Dictionary<string, string>
        {
            { "B1", "event_b1_towerrat" },     { "B4", "event_b4_statueguard" }, { "B5", "event_b5_waxman" },
            { "D1", "event_d1_astrolabe" },    { "D4", "event_d4_candleshadow" },
            { "T1", "event_t1_rockfall" },
            { "E1", "event_e1_peddler" },
            { "R1", "event_r1_armory" },       { "R2", "event_r2_echospring" },
        };

        // —— 怪物模型规格（Rodin FBX → wrapper prefab；高度=设计身高米）——
        private class MonsterSpec { public string PrefabName; public float Height; }
        private static readonly MonsterSpec[] Monsters =
        {
            new MonsterSpec { PrefabName = "M01_TowerRat",      Height = 0.55f },
            new MonsterSpec { PrefabName = "M02_StatueGuard",   Height = 2.2f },
            new MonsterSpec { PrefabName = "M03_WaxMan",        Height = 1.8f },
            new MonsterSpec { PrefabName = "M05_ChainColossus", Height = 4.5f },
        };

        // —— 大厅门/石碑模板（Floor2_Game 运行时读取）——
        private class DoorTemplate
        {
            public string Name;
            public Vector3 Pos, Scale; public Quaternion Rot;
            public Vector3 ColliderSize, ColliderCenter;
            public string DoorId; public int InteractKey; public bool ZoneNegZ, HasSceneDoor;
        }
        private class StoneTemplate { public Vector3 Pos; public Vector3 TriggerSize; }

        [MenuItem("FallTower/生成场景矩阵扩产")]
        public static void GenerateAll()
        {
            AssetDatabase.Refresh(); // 导入 Monsters/ 下 Rodin FBX（本菜单前由 unity_editor refresh 编译过脚本，此处无域重载）

            EnsureFolders();
            foreach (var m in Monsters) EnsureMonsterPrefab(m);

            // ① 克隆新房（只补缺失；已有场景走后续幂等刷写）
            EnsureCloneScene("Room", "Room2");
            EnsureCloneScene("Room", "Room3");
            EnsureCloneScene("Floor2_Room", "Floor2_Room2");
            EnsureCloneScene("Floor2_Room", "Floor2_Room3");
            EnsureCloneScene("Floor3_Room", "Floor3_Room2");
            EnsureCloneScene("Floor3_Room", "Floor3_Room3");
            EnsureEmptySceneFile("ThroneHall");

            // ② 三层房间链 + 大厅
            var template = CaptureHallTemplate();
            foreach (var plan in Plans)
            {
                WireRoom1(plan);
                WireSideRoom(plan.Room2, plan.Room2Event, plan.Room3, plan.Room1);
                WireSideRoom(plan.Room3, plan.Room3Event, "Rest", plan.Room2);
                WireHall(plan, template);
            }

            // ③ F4~7 遗留清理（旧门去重 + ESCAPE 修复 + 大厅门重建，不建石碑）
            foreach (var room in new[] { "Floor4_Room", "Floor5_Room", "Floor6_Room", "Floor7_Room" })
            {
                OpenScene(room);
                DedupeNextLevelDoors();
                EnsureDoorSentinel();
                FixEscapeTargets();
                SaveOpen(room);
            }
            foreach (var hall in new[] { "Floor4_Game", "Floor5_Game", "Floor6_Game", "Floor7_Game" })
                RestoreHallDoors(hall, template, withStone: false);

            // ④ RestHub 双门路由
            WireRestDoors();

            // ⑤ 王座厅
            EnsureThroneHall();

            // ⑥ 构建列表
            EnsureBuildList();

            AssetDatabase.SaveAssets();
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (sc.isDirty) EditorSceneManager.SaveScene(sc);
            Debug.Log("[SceneMatrix] 完成：6 新房（定表 B1/D1/E1·B4/T1/R1·B5/D4/R2）+ 三层门链 Room1→Room2→Room3→Rest + "
                + "Game/Floor3~7 大厅门与 demo 三层石碑重建 + Rest 双门路由 + ThroneHall 灰盒（B01 战胜即结算）+ 构建列表。");
        }

        // ————— 基础 —————

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder(MonstersDir))
                AssetDatabase.CreateFolder("Assets/_Project/Art", "Monsters");
            if (!AssetDatabase.IsValidFolder(MaterialDir))
                AssetDatabase.CreateFolder("Assets/_Project/Art", "Materials");
        }

        private static void OpenScene(string name)
        {
            EditorSceneManager.OpenScene(ScenesDir + "/" + name + ".scene", OpenSceneMode.Single);
        }

        private static void SaveOpen(string label)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(sc);
            EditorSceneManager.SaveScene(sc);
            Debug.Log("[SceneMatrix] " + label + " 接线完成并保存");
        }

        private static GameObject FindRoot(string name)
        {
            foreach (var t in Object.FindObjectsOfType<Transform>(true))
                if (t.name == name && t.parent == null) return t.gameObject;
            return null;
        }

        private static List<GameObject> FindAll(string name)
        {
            var list = new List<GameObject>();
            foreach (var t in Object.FindObjectsOfType<Transform>(true))
                if (t.name == name) list.Add(t.gameObject);
            return list;
        }

        private static EventDefinition LoadEvent(string id)
        {
            return AssetDatabase.LoadAssetAtPath<EventDefinition>(EventDir + "/" + EventAsset[id] + ".asset");
        }

        // ————— ⑥ 怪物模型：FBX → wrapper prefab —————

        // import-recipe 口径（贴图提取/法线类型/材质重映射/白材质兜底）+ wrapper 归一：
        // 根=原点在脚底 scale 1；Model 子节点（FBX 实例）承载网格。
        // 姿态：Rodin FBX 原始内容头朝 +Z 仰躺——统一 -90°X 扶正（生产导入工具同口径）。
        private static void EnsureMonsterPrefab(MonsterSpec spec)
        {
            var prefabPath = MonstersDir + "/" + spec.PrefabName + ".prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null) return;
            var fbxPath = MonstersDir + "/" + spec.PrefabName + ".fbx";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath) == null)
            {
                Debug.LogWarning("[SceneMatrix] 缺 FBX（占位继续服役）：" + fbxPath);
                return;
            }

            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null) return;
            string extractDir = MonstersDir + "/" + spec.PrefabName + ".fbm";
            string absExtract = Application.dataPath + "/" + extractDir.Substring("Assets/".Length);
            Directory.CreateDirectory(absExtract);
            importer.ExtractTextures(extractDir);
            foreach (var f in Directory.GetFiles(absExtract))
                AssetDatabase.ImportAsset(extractDir + "/" + Path.GetFileName(f), ImportAssetOptions.ForceUpdate);
            foreach (var f in Directory.GetFiles(absExtract))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") continue;
                string fileName = Path.GetFileName(f);
                string nameNoExt = Path.GetFileNameWithoutExtension(fileName);
                bool isNormal = fileName.StartsWith("Normal", System.StringComparison.OrdinalIgnoreCase)
                             || nameNoExt.EndsWith("_normal", System.StringComparison.OrdinalIgnoreCase);
                if (!isNormal) continue;
                var ti = AssetImporter.GetAtPath(extractDir + "/" + fileName) as TextureImporter;
                if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.SaveAndReimport();
                }
            }
            importer.isReadable = true;
            importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnTextureName, ModelImporterMaterialSearch.Local);
            importer.SaveAndReimport();

            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null) { Debug.LogError("[SceneMatrix] FBX 重载失败：" + fbxPath); return; }

            var fallbackMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/MatMonster_Fallback.mat");
            if (fallbackMat == null)
            {
                fallbackMat = new Material(Shader.Find("Standard")) { color = Color.white };
                AssetDatabase.CreateAsset(fallbackMat, MaterialDir + "/MatMonster_Fallback.mat");
            }

            var wrapper = new GameObject(spec.PrefabName);
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, wrapper.transform);
                model.name = "Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;

                // Rodin 躺姿惯例统一 -90°X 扶正（2026-10-28 实测教训：+90° 方向会头朝下；
                // "高度<35%最长边"启发式对四足/斜姿模型失灵——塔鼠头部贴地尾巴上翘仍被判站立。
                // 躺姿是生成惯例不是几何特征，按惯例统一转，勿用几何启发式猜）
                model.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                Bounds b = MeasureContentBounds(model);
                if (b.size.y > 0.01f)
                {
                    float s = spec.Height / b.size.y;
                    model.transform.localScale = Vector3.one * s;
                    b = MeasureContentBounds(model);
                    model.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z); // 脚底归零、水平居中
                }

                int fixedMats = 0;
                foreach (var rend in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (rend.sharedMaterials == null) continue;
                    var mats = rend.sharedMaterials; bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null || m.shader == null || m.shader.name == "Hidden/InternalErrorShader")
                        { mats[i] = fallbackMat; changed = true; fixedMats++; }
                    }
                    if (changed) rend.sharedMaterials = mats;
                }

                PrefabUtility.SaveAsPrefabAsset(wrapper, prefabPath);
                Debug.Log("[SceneMatrix] 建立 prefab：" + prefabPath + "（设计身高 " + spec.Height + "m，躺倒修正/白材质兜底 "
                    + (fixedMats > 0 ? fixedMats + " 处" : "无需") + "）");
            }
            finally { Object.DestroyImmediate(wrapper); }
        }

        private static Bounds MeasureContentBounds(GameObject root)
        {
            var b = new Bounds();
            bool has = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        // ————— ① 克隆 —————

        private static void EnsureCloneScene(string source, string target)
        {
            var dst = ScenesDir + "/" + target + ".scene";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(dst) != null) return;
            OpenScene(source);
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.SaveScene(sc, dst);
            Debug.Log("[SceneMatrix] 克隆 " + source + " → " + target + ".scene");
        }

        private static void EnsureEmptySceneFile(string name)
        {
            var dst = ScenesDir + "/" + name + ".scene";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(dst) != null) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), dst);
            Debug.Log("[SceneMatrix] 新建空场景 " + name + ".scene");
        }

        // ————— ② 房间链 —————

        private static void WireRoom1(FloorPlan plan)
        {
            OpenScene(plan.Room1);
            DedupeNextLevelDoors();
            EnsureDoorSentinel();
            SetDoorTarget("Door_NextLevel", plan.Room2);
            // 怪物模型换装（按各房实际占位三选一生效；prefab 未入库则跳过，占位继续服役）
            SwapEnemyModelInOpenScene("TowerRat_A", "M01_TowerRat", 0.55f, "CombatEncounter_Rat");
            SwapEnemyModelInOpenScene("StatueGuard_A", "M02_StatueGuard", 2.2f, "CombatEncounter_Statue");
            SwapEnemyModelInOpenScene("WaxMan_A", "M03_WaxMan", 1.8f, "CombatEncounter_Wax");
            SaveOpen(plan.Room1);
        }

        private static void WireSideRoom(string room, string eventId, string eastTarget, string westTarget)
        {
            OpenScene(room);
            DedupeNextLevelDoors();
            StripCombatContent();
            SetDoorTarget("Door_NextLevel", eastTarget);
            SetDoorTarget("Door_HallReturn", westTarget);
            EnsureEventPedestal("EventPedestal_" + eventId, new Vector3(0f, 1.02f, 2.0f), LoadEvent(eventId));
            SaveOpen(room);
        }

        // 克隆房剥战斗件：遭遇战/事件触发/敌体/演示拾取（Room1 的这些内容不进链上新房）
        private static void StripCombatContent()
        {
            string[] kill = { "CombatEncounter_Rat", "CombatEncounter_Statue", "CombatEncounter_Wax",
                "RoomEvent_TowerRat", "RoomEvent_StatueGuard", "RoomEvent_WaxMan",
                "TowerRat_A", "StatueGuard_A", "WaxMan_A", "WeaponBlock_Hammer" };
            foreach (var name in kill)
                foreach (var go in FindAll(name))
                {
                    Debug.Log("[SceneMatrix] 剥离 " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + "/" + name);
                    Object.DestroyImmediate(go);
                }
        }

        // 旧 Door_NextLevel 去重：怪房替换后新旧两代门同指一处（新门根级在东墙 |x| 大处）。
        // 保留 |x| 最大者（=现行门），其余销毁并留日志。
        // 只认带门组件（SceneZoneEntry/SceneDoor）的对象——SceneUIRoot 下的幽灵门哨兵空壳（无组件）不算重复门。
        private static void DedupeNextLevelDoors()
        {
            var all = FindAll("Door_NextLevel")
                .Where(g => g.GetComponent<SceneZoneEntry>() != null || g.GetComponent<SceneDoor>() != null)
                .ToList();
            if (all.Count <= 1) return;
            var keep = all.OrderByDescending(g => Mathf.Abs(g.transform.position.x)).First();
            foreach (var go in all)
            {
                if (go == keep) continue;
                Debug.Log("[SceneMatrix] 清理旧 Door_NextLevel（" + go.transform.position + "，父级="
                    + (go.transform.parent != null ? go.transform.parent.name : "根") + "）");
                Object.DestroyImmediate(go);
            }
        }

        // ————— TowerSceneUI 幽灵门哨兵（冻结代码 EnsureRoomDoors 的无害化，2026-10-28 Job8）—————
        // TowerSceneUI（[ExecuteAlways] 冻结）在 Room/_Room 系场景每次加载（OnEnable/Awake/OnValidate）都会在
        // SceneUIRoot 子级找 Door_NextLevel：找不到就自建一个指向 NextFloorScene 的运行时幽灵门——玩家按 E 即
        // 跳去下一层绕过房间链（Room→Floor2_Game 直接跳过 Room2/Room3+RestHub）；F7 幽灵门更指向不存在的 ESCAPE。
        // 旧子门被去重删除后此行为被激活（历史上旧子门在场时它只幂等改写目标，无人察觉）。
        // 哨兵=同名空物体（无 SceneZoneEntry/无碰撞）：installer 进 else 分支、GetComponent 返 null、什么都不做——
        // 冻结代码零改动达成无害化。
        private static void EnsureDoorSentinel()
        {
            foreach (var ui in Object.FindObjectsOfType<TowerSceneUI>(true))
            {
                if (ui.transform.Find("Door_NextLevel") != null) continue;
                var sentinel = new GameObject("Door_NextLevel");
                sentinel.transform.SetParent(ui.transform, false);
                sentinel.transform.localPosition = new Vector3(0f, 0f, 6f); // 旧门原位；无组件不触发不碰撞
                Debug.Log("[SceneMatrix] 幽灵门哨兵就位（" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
                    + "/SceneUIRoot/Door_NextLevel 空壳，TowerSceneUI.EnsureRoomDoors 无害化）");
            }
        }

        private static void FixEscapeTargets()
        {
            var comps = Object.FindObjectsOfType<SceneZoneEntry>(true).Cast<MonoBehaviour>()
                .Concat(Object.FindObjectsOfType<SceneDoor>(true).Cast<MonoBehaviour>());
            foreach (var comp in comps)
            {
                var so = new SerializedObject(comp);
                if (so.FindProperty("_targetScene").stringValue == "ESCAPE")
                {
                    so.FindProperty("_targetScene").stringValue = "Floor7_Game"; // demo 不达 F7 下行；安全回环
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Debug.Log("[SceneMatrix] F7 东门 ESCAPE 悬空目标 → Floor7_Game");
                }
            }
        }

        // 门目标改写（同名门上的 SceneZoneEntry + SceneDoor 一并刷）
        private static void SetDoorTarget(string doorName, string target)
        {
            foreach (var go in FindAll(doorName))
            {
                foreach (var comp in go.GetComponents<MonoBehaviour>())
                {
                    var so = new SerializedObject(comp);
                    var p = so.FindProperty("_targetScene");
                    if (p == null || p.stringValue == target) continue;
                    p.stringValue = target;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Debug.Log("[SceneMatrix] " + doorName + " → " + target + "（" + comp.GetType().Name + "）");
                }
            }
        }

        // ————— 非战斗事件台座（EventDataAuthoring.EnsureEventPedestal 同款口径；y=1.02 适配怪房地板顶 0.52）—————

        private static void EnsureEventPedestal(string name, Vector3 pos, EventDefinition def)
        {
            var go = FindRoot(name);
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
            var roomEvent = go.GetComponentInChildren<RoomEvent>(true);
            if (roomEvent != null && def != null)
            {
                var so = new SerializedObject(roomEvent);
                so.FindProperty("_event").objectReferenceValue = def;
                so.FindProperty("_repeatable").boolValue = def.Repeatable;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // ————— ③ 大厅 —————

        private static DoorTemplate[] CaptureHallTemplate()
        {
            OpenScene("Floor2_Game");
            var doors = new List<DoorTemplate>();
            foreach (var doorName in new[] { "Door_A", "Door_B" })
            {
                // 从 SceneZoneEntry 反查（门可能是根 GO 也可能挂在子物体上，两种都认）
                SceneZoneEntry zone = null;
                foreach (var z in Object.FindObjectsOfType<SceneZoneEntry>(true))
                    if (z.name == doorName || (z.transform.parent != null && z.transform.parent.name == doorName)) { zone = z; break; }
                if (zone == null)
                {
                    Debug.LogError("[SceneMatrix] 模板缺失：" + doorName + "（Floor2_Game 应完好——先检查换模残留）");
                    continue;
                }
                var t = new DoorTemplate
                {
                    Name = doorName,
                    Pos = zone.transform.position, Rot = zone.transform.rotation, Scale = zone.transform.localScale,
                };
                var col = zone.GetComponent<BoxCollider>() ?? zone.GetComponentInChildren<BoxCollider>();
                if (col != null) { t.ColliderSize = col.size; t.ColliderCenter = col.center; }
                var so = new SerializedObject(zone);
                t.DoorId = so.FindProperty("_doorId").stringValue;
                t.InteractKey = so.FindProperty("_interactKey").intValue;
                t.ZoneNegZ = so.FindProperty("_onlyFromNegativeLocalZ").boolValue;
                t.HasSceneDoor = zone.GetComponent<SceneDoor>() != null;
                doors.Add(t);
            }
            return doors.ToArray();
        }

        private static void WireHall(FloorPlan plan, DoorTemplate[] template)
        {
            OpenScene(plan.Hall);
            RestoreHallDoors(plan.Hall, template, withStone: true);
            // 石碑三事件（demo 定表；Floor2_Game 自身也走此刷写）
            var stone = FindRoot("Stone_Reader");
            if (stone != null)
            {
                var so = new SerializedObject(stone.GetComponent<RouteStone>());
                var rooms = so.FindProperty("_pathRooms");
                rooms.arraySize = plan.StoneEvents.Length;
                for (int i = 0; i < plan.StoneEvents.Length; i++)
                    rooms.GetArrayElementAtIndex(i).objectReferenceValue = LoadEvent(plan.StoneEvents[i]);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            SaveOpen(plan.Hall);
        }

        // 大厅门/石碑重建（幂等：缺失才建；已有不动，石碑数组由 WireHall 刷）
        private static void RestoreHallDoors(string hall, DoorTemplate[] template, bool withStone)
        {
            OpenScene(hall);
            string roomTarget = hall == "Game" ? "Room" : hall.Replace("_Game", "_Room");
            foreach (var t in template)
            {
                if (FindAll(t.Name).Count > 0) continue;
                var go = new GameObject(t.Name);
                go.transform.position = t.Pos; go.transform.rotation = t.Rot; go.transform.localScale = t.Scale;
                var col = go.AddComponent<BoxCollider>();
                col.isTrigger = true; col.size = t.ColliderSize; col.center = t.ColliderCenter;
                var zone = go.AddComponent<SceneZoneEntry>();
                var so = new SerializedObject(zone);
                so.FindProperty("_targetScene").stringValue = roomTarget;
                so.FindProperty("_doorId").stringValue = t.DoorId;
                so.FindProperty("_interactKey").intValue = t.InteractKey;
                so.FindProperty("_onlyFromNegativeLocalZ").boolValue = t.ZoneNegZ;
                so.ApplyModifiedPropertiesWithoutUndo();
                if (t.HasSceneDoor)
                {
                    var door = go.AddComponent<SceneDoor>();
                    var dso = new SerializedObject(door);
                    dso.FindProperty("_targetScene").stringValue = roomTarget;
                    dso.FindProperty("_doorId").stringValue = t.DoorId;
                    dso.FindProperty("_interactKey").intValue = t.InteractKey;
                    dso.ApplyModifiedPropertiesWithoutUndo();
                }
                Debug.Log("[SceneMatrix] " + hall + " 重建 " + t.Name + " → " + roomTarget);
            }
            if (withStone && FindRoot("Stone_Reader") == null)
            {
                // 逻辑件（无视觉网格）：RouteHall 模型自带中央碑视觉，此处只挂 RouteStone + 触发区
                var stone = new GameObject("Stone_Reader");
                stone.transform.position = new Vector3(0f, 0.9f, 0f);
                stone.AddComponent<RouteStone>();
                var trigger = new GameObject("ReaderTrigger");
                trigger.transform.SetParent(stone.transform, false);
                var box = trigger.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(4.4f, 3f, 4f);
                Debug.Log("[SceneMatrix] " + hall + " 重建 Stone_Reader（逻辑件）");
            }
            SaveOpen(hall);
        }

        // ————— ④ Rest 双门 —————

        private static void WireRestDoors()
        {
            OpenScene("Rest");
            GameObject downDoor = null, returnDoor = null;
            foreach (var zone in Object.FindObjectsOfType<SceneZoneEntry>(true))
            {
                var so = new SerializedObject(zone);
                var target = so.FindProperty("_targetScene").stringValue;
                if (target == "Floor2_Game" && downDoor == null) downDoor = zone.gameObject;
                if (target == "Game" && returnDoor == null) returnDoor = zone.gameObject;
            }
            if (downDoor == null) Debug.LogError("[SceneMatrix] Rest.scene 找不到下行门（_targetScene=Floor2_Game）——人工核查");
            else if (downDoor.GetComponent<RestDoorRouter>() == null) downDoor.AddComponent<RestDoorRouter>();
            if (returnDoor == null) Debug.LogWarning("[SceneMatrix] Rest.scene 找不到回廊门（_targetScene=Game）——人工核查");
            else if (returnDoor.GetComponent<RestDoorRouter>() == null)
            {
                var router = returnDoor.AddComponent<RestDoorRouter>();
                var so = new SerializedObject(router);
                so.FindProperty("_isReturnDoor").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            SaveOpen("Rest");
        }

        // ————— ⑤ 王座厅 —————

        private static void EnsureThroneHall()
        {
            OpenScene("ThroneHall");
            var matWall = AssetDatabase.LoadAssetAtPath<Material>(RouteHallMats + "/MatRH_Wall.mat");
            var matFloor = AssetDatabase.LoadAssetAtPath<Material>(RouteHallMats + "/MatRH_Floor.mat");
            var matColumn = AssetDatabase.LoadAssetAtPath<Material>(RouteHallMats + "/MatRH_Column.mat");
            var matRust = AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/MatThrone_Rust.mat");
            if (matRust == null)
            {
                matRust = new Material(Shader.Find("Standard")) { color = new Color(0.35f, 0.12f, 0.11f) };
                AssetDatabase.CreateAsset(matRust, MaterialDir + "/MatThrone_Rust.mat");
            }

            // 地面盘（半径 12，顶面 y=0）+ 环形墙（16 段，半径 11.6，高 5）+ 8 巨柱（半径 7.5）
            EnsurePrimitive("Throne_Floor", PrimitiveType.Cylinder, new Vector3(0f, -0.3f, 0f), new Vector3(24f, 0.3f, 24f), matFloor);
            if (FindRoot("Throne_WallRing_00") == null)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI * 2f / 16f;
                    var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    seg.name = "Throne_WallRing_" + i.ToString("00");
                    seg.transform.position = new Vector3(Mathf.Sin(a) * 11.6f, 2.5f, Mathf.Cos(a) * 11.6f);
                    seg.transform.rotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                    seg.transform.localScale = new Vector3(0.8f, 5f, 4.7f);
                    seg.GetComponent<Renderer>().sharedMaterial = matWall;
                }
            }
            for (int i = 0; i < 8; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 8f;
                EnsurePrimitive("Throne_Column_" + i.ToString("00"), PrimitiveType.Cylinder,
                    new Vector3(Mathf.Sin(a) * 7.5f, 2.5f, Mathf.Cos(a) * 7.5f), new Vector3(1.2f, 2.5f, 1.2f), matColumn);
            }
            // 中央王座台（两级）+ 王座（血锈红点缀，§2 风格锚）
            EnsurePrimitive("Throne_Dais_1", PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f), new Vector3(9f, 0.4f, 9f), matFloor);
            EnsurePrimitive("Throne_Dais_2", PrimitiveType.Cylinder, new Vector3(0f, 0.6f, 0f), new Vector3(6f, 0.4f, 6f), matFloor);
            EnsurePrimitive("Throne_Seat", PrimitiveType.Cube, new Vector3(0f, 1.4f, 0.2f), new Vector3(2.2f, 1.6f, 1.2f), matRust);
            EnsurePrimitive("Throne_Back", PrimitiveType.Cube, new Vector3(0f, 2.4f, 0.75f), new Vector3(2.2f, 2.8f, 0.4f), matRust);

            // 灯光：Realtime 月光（§11.7c 口径）+ 8 烛光金火盆（柱圈半径 6.4，无烘焙进厅即用）
            var moonGo = FindRoot("Directional Light");
            if (moonGo == null) moonGo = new GameObject("Directional Light");
            if (moonGo.GetComponent<Light>() == null)
            {
                var l = moonGo.AddComponent<Light>();
                l.type = LightType.Directional;
                l.color = new Color(0.55f, 0.65f, 1f); l.intensity = 0.3f;
                l.shadows = LightShadows.Soft;
                l.lightmapBakeType = LightmapBakeType.Realtime;
                moonGo.transform.rotation = Quaternion.Euler(40f, 210f, 0f);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                var pos = new Vector3(Mathf.Sin(a) * 6.4f, 0f, Mathf.Cos(a) * 6.4f);
                var bowl = EnsurePrimitive("Brazier_" + i.ToString("00"), PrimitiveType.Cube,
                    pos + new Vector3(0f, 0.8f, 0f), new Vector3(0.7f, 0.6f, 0.7f), matRust);
                var lightGo = FindRoot("Brazier_Light_" + i.ToString("00"));
                if (lightGo == null)
                {
                    lightGo = new GameObject("Brazier_Light_" + i.ToString("00"));
                    lightGo.transform.position = pos + new Vector3(0f, 1.3f, 0f);
                    var pl = lightGo.AddComponent<Light>();
                    pl.type = LightType.Point;
                    pl.color = new Color(0.9f, 0.55f, 0.25f); pl.intensity = 1.3f; pl.range = 10f;
                    pl.lightmapBakeType = LightmapBakeType.Realtime;
                }
            }
            // 王座暖光 + 背景微冷光（2026-10-28 视觉验收：无此二灯王座区死黑、背景无纵深）
            if (FindRoot("Light_ThroneGlow") == null)
            {
                var glow = new GameObject("Light_ThroneGlow");
                glow.transform.position = new Vector3(0f, 4.2f, 1.2f);
                var pl = glow.AddComponent<Light>();
                pl.type = LightType.Point;
                pl.color = new Color(0.9f, 0.55f, 0.25f); pl.intensity = 1.6f; pl.range = 14f;
                pl.lightmapBakeType = LightmapBakeType.Realtime;
            }
            if (FindRoot("Light_BackRim") == null)
            {
                var rim = new GameObject("Light_BackRim");
                rim.transform.position = new Vector3(0f, 6.5f, -3f);
                var pl = rim.AddComponent<Light>();
                pl.type = LightType.Point;
                pl.color = new Color(0.4f, 0.5f, 0.7f); pl.intensity = 0.6f; pl.range = 22f;
                pl.lightmapBakeType = LightmapBakeType.Realtime;
            }
            // 夜晚环境（§11.7c 同款 Trilight，fog 关）
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.020f, 0.024f, 0.038f);
            RenderSettings.ambientEquatorColor = new Color(0.014f, 0.015f, 0.022f);
            RenderSettings.ambientGroundColor = new Color(0.008f, 0.009f, 0.012f);
            RenderSettings.fog = false;

            // SceneFlow + 出生点（南侧朝王座）
            var spawn = FindRoot("Spawn_Default");
            if (spawn == null) { spawn = new GameObject("Spawn_Default"); spawn.transform.SetPositionAndRotation(new Vector3(0f, 0.1f, -9.5f), Quaternion.identity); }
            var flowGo = FindRoot("SceneFlow") ?? new GameObject("SceneFlow");
            if (flowGo.GetComponent<SceneFlow>() == null) flowGo.AddComponent<SceneFlow>();
            var fso = new SerializedObject(flowGo.GetComponent<SceneFlow>());
            fso.FindProperty("_playerPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            fso.FindProperty("_defaultSpawn").objectReferenceValue = spawn.transform;
            fso.ApplyModifiedPropertiesWithoutUndo();

            // B01 锁链巨像（模型 prefab 已入库→真身；未入库→占位方块兜底）
            var bossPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MonstersDir + "/M05_ChainColossus.prefab");
            var boss = FindRoot("Boss_ChainColossus");
            bool needsRebuild = boss == null
                || (boss.transform.Find("Model") == null && bossPrefab != null); // 旧占位（无 Model 子节点）遇真身到位即换
            if (needsRebuild)
            {
                if (boss != null) Object.DestroyImmediate(boss);
                if (bossPrefab != null)
                {
                    boss = (GameObject)PrefabUtility.InstantiatePrefab(bossPrefab);
                    boss.name = "Boss_ChainColossus";
                    // 王座右前方二级台上（背板 x∈[-1.1,1.1] 挡不住 x=2.6 的视线；正后方站位下半身被背板遮死）
                    boss.transform.position = new Vector3(2.6f, 1.0f, 1.8f);
                    boss.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // 兜底朝南；下方 LookAt 出生点精调
                }
                else
                {
                    boss = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    boss.name = "Boss_ChainColossus";
                    Object.DestroyImmediate(boss.GetComponent<Collider>());
                    boss.transform.position = new Vector3(2.6f, 3.25f, 1.8f);
                    boss.transform.localScale = new Vector3(2.5f, 4.5f, 1.8f);
                    boss.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                    boss.GetComponent<Renderer>().sharedMaterial = matRust; // 占位材质不入库（换真身即弃）
                }
                if (spawn != null)
                {
                    var look = spawn.transform.position - boss.transform.position;
                    look.y = 0f;
                    if (look.sqrMagnitude > 0.01f) boss.transform.rotation = Quaternion.LookRotation(look);
                }
                Debug.Log("[SceneMatrix] 王座厅 B01 落位（" + (bossPrefab != null ? "M05 模型" : "占位兜底") + "）");
            }
            if (bossPrefab != null && PrefabUtility.GetCorrespondingObjectFromSource(boss) == bossPrefab)
                NormalizeHeight(boss, 4.5f, 0f); // 站地面盘（幂等：prefab 已按身高烘好）
            EnsureBodyCollider(boss);

            // B01 遭遇战：进厅触发区 → 回合制；_victoryEndsMatch=战胜即结算（Job8）
            var enc = FindRoot("CombatEncounter_Throne");
            if (enc == null)
            {
                enc = new GameObject("CombatEncounter_Throne");
                enc.transform.position = new Vector3(0f, 0f, 3f);
                var box = enc.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(12f, 4f, 6f);
                enc.AddComponent<CombatEncounter>();
            }
            var eso = new SerializedObject(enc.GetComponent<CombatEncounter>());
            var defs = eso.FindProperty("_enemyDefinitions");
            defs.arraySize = 1;
            defs.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(BossAsset);
            var enemies = eso.FindProperty("_enemies");
            enemies.arraySize = 1;
            enemies.GetArrayElementAtIndex(0).objectReferenceValue = boss.transform;
            eso.FindProperty("_dropTable").objectReferenceValue = AssetDatabase.LoadAssetAtPath<DropTableAsset>(DropTable);
            eso.FindProperty("_victoryEndsMatch").boolValue = true;
            eso.ApplyModifiedPropertiesWithoutUndo();

            SaveOpen("ThroneHall");
        }

        private static GameObject EnsurePrimitive(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = FindRoot(name);
            if (go == null)
            {
                go = GameObject.CreatePrimitive(type);
                go.name = name;
                go.transform.position = pos;
                go.transform.localScale = scale;
            }
            if (mat != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
            return go;
        }

        // ————— ⑥ 怪物换装（对当前打开的场景操作；调用方负责保存）—————

        private static void SwapEnemyModelInOpenScene(string bodyName, string prefabName, float targetHeight, string encounterName)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MonstersDir + "/" + prefabName + ".prefab");
            if (prefab == null) { Debug.Log("[SceneMatrix] 跳过 " + bodyName + "：模型 prefab 未入库（占位继续服役）"); return; }
            var go = FindRoot(bodyName);
            if (go == null) { Debug.Log("[SceneMatrix] 跳过 " + bodyName + "：本场景无此占位"); return; }
            if (PrefabUtility.GetCorrespondingObjectFromSource(go) == prefab)
            {
                NormalizeHeight(go, targetHeight, float.NaN); // 幂等复跑：只校准与重接
                EnsureBodyCollider(go);
                RewireEncounter(encounterName, go.transform);
                return;
            }
            var oldSource = PrefabUtility.GetCorrespondingObjectFromSource(go);
            var pos = go.transform.position;
            var rot = go.transform.rotation;
            Object.DestroyImmediate(go);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = bodyName;
            inst.transform.position = pos;
            // 朝向出生点（-90°X 扶正后模型头在本地 +Z；旧占位旋转是给方块看的，换真身后以玩家来向为准）
            var spawnGo = FindRoot("Spawn_Default");
            var look = spawnGo != null ? spawnGo.transform.position - pos : Vector3.back;
            look.y = 0f;
            inst.transform.rotation = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : rot;
            NormalizeHeight(inst, targetHeight, float.NaN); // 保持原占位底面（prefab 已按设计身高烘好，幂等）
            EnsureBodyCollider(inst);
            RewireEncounter(encounterName, inst.transform);
            Debug.Log("[SceneMatrix] 换装 " + bodyName + " → " + prefabName + "（替换前="
                + (oldSource != null ? oldSource.name : "非预制体") + "）");
        }

        private static void RewireEncounter(string encounterName, Transform body)
        {
            var encGo = FindRoot(encounterName);
            var enc = encGo != null ? encGo.GetComponent<CombatEncounter>() : null;
            if (enc == null) return;
            var so = new SerializedObject(enc);
            var arr = so.FindProperty("_enemies");
            arr.arraySize = 1;
            arr.GetArrayElementAtIndex(0).objectReferenceValue = body;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 按包围盒归一到目标身高；targetBaseY=NaN 保持当前底面，否则底面钉到指定高度
        private static void NormalizeHeight(GameObject go, float targetHeight, float targetBaseY)
        {
            var b = MeasureContentBounds(go);
            if (b.size.y < 0.01f) return;
            float baseY = float.IsNaN(targetBaseY) ? b.min.y : targetBaseY;
            float s = targetHeight / b.size.y;
            go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(s, s, s));
            b = MeasureContentBounds(go);
            go.transform.position += Vector3.up * (baseY - b.min.y);
        }

        // 敌体实体化（无碰撞的占位会被人穿过去；BOSS 尤其需要挡路）
        private static void EnsureBodyCollider(GameObject go)
        {
            if (go.GetComponent<Collider>() != null || go.GetComponentsInChildren<Collider>().Length > 0) return;
            var b = MeasureContentBounds(go);
            if (b.size.magnitude < 0.01f) return;
            var t = go.transform;
            var box = go.AddComponent<BoxCollider>();
            box.center = t.InverseTransformPoint(b.center);
            var ls = t.lossyScale;
            box.size = new Vector3(
                b.size.x / Mathf.Max(Mathf.Abs(ls.x), 0.0001f),
                b.size.y / Mathf.Max(Mathf.Abs(ls.y), 0.0001f),
                b.size.z / Mathf.Max(Mathf.Abs(ls.z), 0.0001f));
        }

        // ————— ⑦ 构建列表 —————

        private static void EnsureBuildList()
        {
            var wanted = new[] { "Room2", "Room3", "Floor2_Room2", "Floor2_Room3", "Floor3_Room2", "Floor3_Room3", "ThroneHall" };
            var current = EditorBuildSettings.scenes.ToList();
            int added = 0;
            foreach (var name in wanted)
            {
                var path = ScenesDir + "/" + name + ".scene";
                if (current.Any(s => s.path == path)) continue;
                current.Add(new EditorBuildSettingsScene(path, true));
                added++;
            }
            if (added > 0)
            {
                EditorBuildSettings.scenes = current.ToArray();
                Debug.Log("[SceneMatrix] 构建列表 +" + added + " 个场景");
            }
        }
    }
}
