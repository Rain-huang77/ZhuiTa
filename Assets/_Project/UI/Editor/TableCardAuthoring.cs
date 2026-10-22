using System;
using System.IO;
using FallTower.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FallTower.UI.Editor
{
    // 桌面选人摆件生成（可重复执行、幂等重建）：在 Lobby.scene 桌面上生成选人卡片并保存。
    // 2026-10-10 场景重做版首批：3 张卡 = 占位长方块 ×2（作家/猎人）+ 工匠实体模型归位居中；
    // 后续正式模型做好后逐个替换占位块（CharacterCardSlot 与角色下标不动），再加一行索引即可扩充。
    internal static class TableCardAuthoring
    {
        private const string ScenePath = "Assets/Scenes/Lobby.scene";
        private const string CardPrefix = "CharacterCard_";
        private const string PickerRootName = "CharacterPicker";
        private const string ModelName = "Prisoner_Preview_1_GongjiangLuMao";
        private const int RealModelIndex = 1; // prisoners.json：1=工匠 陆钏（实体模型）

        // 布局：桌面前区一排三张（绕开左后方的 Book），桌面高 0.452、卡片中心 0.458
        private const float CardY = 0.458f;
        private const float RowZ = -0.69f;
        private const float LeftX = -2.27f;
        private const float CenterX = -2.06f;
        private const float RightX = -1.85f;
        private static readonly Vector3 CardSize = new Vector3(0.15f, 0.012f, 0.19f);
        private const string MaterialsDir = "Assets/_Project/UI/lobby/Materials/Cards";

        [MenuItem("FallTower/生成桌面选人卡片")]
        private static void Generate()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorUtility.DisplayDialog("生成桌面选人卡片",
                        "将打开 Lobby.scene 并生成/重建选人卡片。\n当前场景未保存的改动会丢失，继续？",
                        "继续", "取消"))
                    return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            try
            {
                BuildAll();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[选人卡片] 已生成并保存：占位卡×2 + 工匠实体归位 + 选人组件");
            }
            catch (Exception e)
            {
                Debug.LogError("[选人卡片] 生成失败：" + e);
            }
        }

        private static void BuildAll()
        {
            if (!CharacterCatalog.TryLoad())
            {
                Debug.LogError("[选人卡片] 角色目录数据缺失（Resources/prisoners.json）");
                return;
            }
            var prisoners = CharacterCatalog.Prisoners;
            if (prisoners.Length <= RealModelIndex)
            {
                Debug.LogError("[选人卡片] 角色目录不足");
                return;
            }

            // 幂等清理：旧占位卡与选人组件根（实体模型保留，只重新接线）
            var doomed = new System.Collections.Generic.List<GameObject>();
            foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name.StartsWith(CardPrefix, StringComparison.Ordinal) || root.name == PickerRootName)
                    doomed.Add(root);
            }
            foreach (var go in doomed) UnityEngine.Object.DestroyImmediate(go);

            // 实体模型（工匠）归位居中：加槽位与点击碰撞体，y 不动只挪 x/z，旋转缩放保持用户手调值
            GameObject model = null;
            foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (root.name == ModelName) { model = root; break; }
            if (model == null)
            {
                Debug.LogWarning("[选人卡片] 没找到实体模型 " + ModelName + "（先把它摆进场景再跑菜单）");
            }
            else
            {
                WireRealModel(model, prisoners[RealModelIndex]);
            }

            // 占位长方块：作家（左）、猎人（右）
            CreatePlaceholderCard(0, LeftX, prisoners[0]);
            CreatePlaceholderCard(2, RightX, prisoners[2]);

            // 选人组件根（HUD 与文字标签运行时自建，场景里只落本组件）
            var picker = new GameObject(PickerRootName);
            picker.AddComponent<TableCharacterPicker>();
        }

        private static void WireRealModel(GameObject model, PrisonerDef def)
        {
            var slot = model.GetComponent<CharacterCardSlot>();
            if (slot == null) slot = model.AddComponent<CharacterCardSlot>();
            slot.CharacterIndex = RealModelIndex;
            slot.DisplayName = def.job + "·" + def.name;

            if (model.GetComponent<Collider>() == null)
            {
                var box = model.AddComponent<BoxCollider>();
                var r = model.GetComponentInChildren<Renderer>();
                var b = r.bounds; // 世界包围盒换算回本地（蒙皮/缩放无关）
                var s = model.transform.lossyScale;
                box.center = model.transform.InverseTransformPoint(b.center);
                box.size = new Vector3(b.size.x / s.x, b.size.y / s.y, b.size.z / s.z);
            }

            var p = model.transform.position;
            p.x = CenterX;
            p.z = RowZ;
            model.transform.position = p;
        }

        private static void CreatePlaceholderCard(int index, float x, PrisonerDef def)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); // 自带 BoxCollider，直接可点
            go.name = $"{CardPrefix}{index}_{def.job}_{def.name}";
            go.transform.position = new Vector3(x, CardY, RowZ);
            go.transform.localScale = CardSize;
            go.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateCardMaterial(index, def.accentColor);

            var slot = go.AddComponent<CharacterCardSlot>();
            slot.CharacterIndex = index;
            slot.DisplayName = def.job + "·" + def.name;
        }

        // 持久材质资产（运行时 new Material 无法随场景序列化——同 LobbyStage.mat 模式）
        private static Material LoadOrCreateCardMaterial(int index, string accentHex)
        {
            var path = $"{MaterialsDir}/Card_{index:00}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            EnsureAssetFolder(MaterialsDir);
            var mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
            mat.SetColor("_Color", CharacterCatalog.ParseColor(accentHex, Color.gray));
            mat.SetColor("_EmissionColor", CharacterCatalog.ParseColor(accentHex, Color.gray) * 0.25f);
            mat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        private static void EnsureAssetFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            var parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            var leaf = Path.GetFileName(folderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureAssetFolder(parent);
            AssetDatabase.CreateFolder(string.IsNullOrEmpty(parent) ? "Assets" : parent, leaf);
        }
    }
}
