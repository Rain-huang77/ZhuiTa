using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FallTower.UI.Editor
{
    // 人物选择场景摆件生成（可重复执行、幂等重建）：把展台、聚光灯、全景相机机位标记、导演组件、
    // 事件系统与整套 HUD 写入 Lobby.scene 并存盘——运行时优先驱动场景里的现成对象，全部可在
    // hierarchy/Inspector 里微调（2026-10-03 用户需求）；HUD 树另存 LobbyHud.prefab 并保持场景
    // 实例连接。运行时生成的 Texture2D/Material 无法随场景序列化，箭头三角与展台材质均落盘为
    // 持久资产后再引用。直开未生成的场景不崩：运行时全套构建逻辑仍作为兜底保留。
    internal static class LobbySceneAuthoring
    {
        private const string ScenePath = "Assets/Scenes/Lobby.scene";
        private const string RootName = "LobbyRoot";
        private const string HudPrefabPath = "Assets/_Project/UI/lobby/LobbyHud.prefab";
        private const string TrianglePngPath = "Assets/_Project/UI/lobby/Textures/ArrowTriangle.png";
        private const string StageMatPath = "Assets/_Project/UI/lobby/Materials/LobbyStage.mat";
        private const string PreviewMatPath = "Assets/_Project/UI/lobby/Materials/LobbyPreviewFigure.mat";
        private static readonly Color StageColor = new Color(0.14f, 0.15f, 0.18f);

        [MenuItem("FallTower/生成人物选择场景摆件")]
        private static void Generate()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                // 打开会丢弃当前场景未保存的改动——用户显式点的菜单，弹窗确认
                if (!EditorUtility.DisplayDialog("生成人物选择场景摆件",
                        "将打开 Lobby.scene 并生成/重建摆件（LobbyRoot/HUD/灯光等）。\n当前场景未保存的改动会丢失，继续？",
                        "继续", "取消"))
                    return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            try
            {
                BuildAll();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[Lobby] 摆件已生成并保存到 " + ScenePath + "，Hierarchy 里选中 LobbyRoot 即可微调");
            }
            catch (Exception e)
            {
                Debug.LogError("[Lobby] 摆件生成失败：" + e);
            }
        }

        private static void BuildAll()
        {
            // 幂等：旧 LobbyRoot 整树删除重建，避免多次生成叠加脏数据
            foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (string.Equals(root.name, RootName, StringComparison.Ordinal))
                    UnityEngine.Object.DestroyImmediate(root);

            var rootGo = new GameObject(RootName);

            // 展台（持久材质：运行时 new Material 无法序列化进场景）
            EnsureAssetFolder("Assets/_Project/UI/lobby/Materials");
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "Stage";
            UnityEngine.Object.DestroyImmediate(stage.GetComponent<Collider>());
            stage.transform.SetParent(rootGo.transform, false);
            stage.transform.localPosition = new Vector3(0f, -0.16f, 0.6f);
            stage.transform.localScale = new Vector3(16f, 0.3f, 6.5f);
            stage.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateStageMaterial();

            // 聚光灯（强度归零：运行时由导演按展示态/悬停驱动点亮）
            var lightGo = new GameObject("FocusLight");
            lightGo.transform.SetParent(rootGo.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.4f, -0.7f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.92f, 0.78f);
            light.range = 4.5f;
            light.intensity = 0f;

            // 全景相机机位标记：导演运行时读它的位置与朝向，Inspector 微调即时生效
            var camMarker = new GameObject("Camera_Overview");
            camMarker.transform.SetParent(rootGo.transform, false);
            camMarker.transform.localPosition = new Vector3(0f, 1.55f, -5.8f);
            camMarker.transform.localRotation = Quaternion.LookRotation(
                new Vector3(0f, 1.05f, 0f) - camMarker.transform.position, Vector3.up);

            // 导演组件（翻组/相机等全部关键参数序列化在 Inspector 上可调）；
            // 运行时 LobbyBootstrap 检测到场景已有导演则不再重复添加
            rootGo.AddComponent<LobbyDirector>();

            // 事件系统（uGUI 点击依赖）
            var esGo = new GameObject("LobbyEventSystem");
            esGo.transform.SetParent(rootGo.transform, false);
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();

            // HUD 整树：与运行时构建共用同一套 BuildVisuals，保证两路产出一致
            var hudCanvas = new GameObject("LobbyHudCanvas");
            hudCanvas.transform.SetParent(rootGo.transform, false);
            var canvas = hudCanvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 团结引擎默认 WorldSpace，必须显式改（项目记忆）
            var scaler = hudCanvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            hudCanvas.AddComponent<GraphicRaycaster>();
            var hud = hudCanvas.AddComponent<LobbyHud>();
            hud.BuildVisuals();
            SwapArrowSpritesToAsset(hudCanvas.transform);

            // HUD 存为预制体并保持场景实例连接（微调可改预制体本体或实例覆盖）
            EnsureAssetFolder("Assets/_Project/UI/lobby");
            PrefabUtility.SaveAsPrefabAssetAndConnect(hudCanvas, HudPrefabPath, InteractionMode.AutomatedAction);

            // 编辑态预览小人（合成占位，运行时导演删除）
            BuildPreviewFigures(rootGo.transform);

            Selection.activeGameObject = rootGo;
        }

        // 编辑态预览小人：按第一页四人站位摆一排灰色占位（真实角色运行时按 JSON 动态生成，
        // 编辑态天然不可见——这排占位让构图/站位/相机取景可以离线微调；运行时导演整组删除）
        private static void BuildPreviewFigures(Transform root)
        {
            var previewRoot = new GameObject("PreviewFigures");
            previewRoot.transform.SetParent(root, false);
            var previewMat = LoadOrCreatePreviewMaterial();

            for (int i = 0; i < 4; i++)
            {
                // 合成占位定义：无配件无配色（材质随后统一替换成持久预览材质）
                var def = new PrisonerDef { name = "Preview_" + i };
                var figure = PrisonerFigureBuilder.Build(def);
                figure.Root.transform.SetParent(previewRoot.transform, false);
                figure.Root.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                figure.Root.transform.localPosition = new Vector3((i - 1.5f) * 2.1f, 0f, 0f);

                // Build 内部按配色 new 的材质是运行时对象、无法随场景序列化：换成持久预览材质并销毁原件
                var orphans = new System.Collections.Generic.HashSet<Material>();
                foreach (var r in figure.Renderers)
                {
                    if (r.sharedMaterial != null) orphans.Add(r.sharedMaterial);
                    r.sharedMaterial = previewMat;
                }
                foreach (var orphan in orphans) UnityEngine.Object.DestroyImmediate(orphan);
            }
        }

        private static Material LoadOrCreatePreviewMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(PreviewMatPath);
            if (existing != null) return existing;
            var mat = PrisonerFigureBuilder.MakeMaterial(new Color(0.45f, 0.47f, 0.52f));
            if (mat == null) return null;
            AssetDatabase.CreateAsset(mat, PreviewMatPath);
            return AssetDatabase.LoadAssetAtPath<Material>(PreviewMatPath);
        }

        private static Material LoadOrCreateStageMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(StageMatPath);
            if (existing != null) return existing;
            var mat = PrisonerFigureBuilder.MakeMaterial(StageColor);
            if (mat == null) return null;
            AssetDatabase.CreateAsset(mat, StageMatPath);
            return AssetDatabase.LoadAssetAtPath<Material>(StageMatPath);
        }

        // 箭头贴图换为持久资产：运行时 Sprite.Create 的贴图无法随预制体序列化（引用会存丢）
        private static void SwapArrowSpritesToAsset(Transform canvasRoot)
        {
            EnsureAssetFolder("Assets/_Project/UI/lobby/Textures");
            var sprite = LoadOrCreateTriangleSprite();
            if (sprite == null)
            {
                Debug.LogWarning("[Lobby] 箭头贴图资产生成失败，箭头将无图（运行时兜底不受影响）");
                return;
            }
            SetArrowSprite(FindChild(canvasRoot, "LeftArrow"), sprite, flipX: true);
            SetArrowSprite(FindChild(canvasRoot, "RightArrow"), sprite, flipX: false);
        }

        private static void SetArrowSprite(Transform arrow, Sprite sprite, bool flipX)
        {
            if (arrow == null) return;
            var image = arrow.GetComponent<Image>();
            if (image == null) return;
            image.sprite = sprite;
            var scale = arrow.localScale;
            scale.x = flipX ? -Mathf.Abs(scale.x) : Mathf.Abs(scale.x); // 左箭头 = 右三角水平翻转
            arrow.localScale = scale;
        }

        // 右指三角 PNG 落盘并按 UI Sprite 导入；已存在则直接复用
        private static Sprite LoadOrCreateTriangleSprite()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(TrianglePngPath);
            if (existing != null) return existing;

            const int Size = 32;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color32[Size * Size];
            var clear = new Color32(0, 0, 0, 0);
            var solid = new Color32(255, 255, 255, 255);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // 与 LobbyHud.MakeTriangleSprite(pointLeft=false) 同一形状：右指三角
                    float half = Mathf.Abs(y - (Size - 1) * 0.5f);
                    bool inside = half <= (29f - x) * (11f / 28f) && x >= 2;
                    pixels[y * Size + x] = inside ? solid : clear;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            File.WriteAllBytes(TrianglePngPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(TrianglePngPath);

            var importer = (TextureImporter)AssetImporter.GetAtPath(TrianglePngPath);
            if (importer == null) return null;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(TrianglePngPath);
        }

        private static Transform FindChild(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (string.Equals(child.name, name, StringComparison.Ordinal)) return child;
                var found = FindChild(child, name);
                if (found != null) return found;
            }
            return null;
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
