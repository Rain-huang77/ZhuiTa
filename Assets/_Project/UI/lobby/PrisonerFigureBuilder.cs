using UnityEngine;

namespace FallTower.UI
{
    // 程序化囚徒小人（灰盒占位）：美术角色模型交付前，人物选择界面用图元拼装可辨识的人形，
    // 同 ProceduralPlayerBody 模式——运行时构建、零模型资源，正式模型接入后整体删除本类即可。
    // 配色与配件类型来自 prisoners.json（DEVELOPMENT §2.6），不在代码里写死任何角色数值。
    public static class PrisonerFigureBuilder
    {
        public const float Height = 1.75f;

        private static readonly Color SkinColor = new Color(0.92f, 0.78f, 0.66f);
        private static readonly Color PantsColor = new Color(0.16f, 0.17f, 0.20f);
        private static readonly Color EyeColor = new Color(0.07f, 0.07f, 0.09f);
        private static readonly Color DefaultBodyColor = new Color(0.30f, 0.36f, 0.52f);
        private static readonly Color DefaultAccentColor = new Color(0.79f, 0.71f, 0.35f);

        public struct PrisonerFigure
        {
            public GameObject Root;
            public Transform Visual;   // 视觉子树（待机摇摆只动它，根旋转保留给朝向）
            public Renderer[] Renderers; // 全部部件渲染器：翻组渐显/渐隐按部件换透明克隆材质
        }

        public static PrisonerFigure Build(PrisonerDef def)
        {
            var root = new GameObject("Prisoner_" + def.name);
            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(root.transform, false);
            var visual = visualGo.transform;

            var body = CharacterCatalog.ParseColor(def.bodyColor, DefaultBodyColor);
            var accent = CharacterCatalog.ParseColor(def.accentColor, DefaultAccentColor);
            var skin = MakeMaterial(SkinColor);
            var clothes = MakeMaterial(body);
            var pants = MakeMaterial(PantsColor);
            var eyes = MakeMaterial(EyeColor);
            var accentMat = MakeMaterial(accent);

            // 身体比例与 ProceduralPlayerBody 同源、整体放大供展台陈列（总高约 1.75m）
            MakeLimb(visual, "LegL", new Vector3(-0.12f, 0.68f, 0f), new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.38f, 0.20f), pants);
            MakeLimb(visual, "LegR", new Vector3(0.12f, 0.68f, 0f), new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.38f, 0.20f), pants);
            MakeLimb(visual, "ArmL", new Vector3(-0.36f, 1.26f, 0f), new Vector3(0f, -0.30f, 0f), new Vector3(0.15f, 0.30f, 0.15f), skin);
            MakeLimb(visual, "ArmR", new Vector3(0.36f, 1.26f, 0f), new Vector3(0f, -0.30f, 0f), new Vector3(0.15f, 0.30f, 0.15f), skin);

            MakePart(visual, PrimitiveType.Cube, "Torso", new Vector3(0f, 1.00f, 0f), new Vector3(0.56f, 0.60f, 0.32f), clothes);
            MakePart(visual, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.50f, 0f), Vector3.one * 0.50f, skin);
            MakePart(visual, PrimitiveType.Cube, "EyeL", new Vector3(-0.09f, 1.53f, 0.22f), new Vector3(0.07f, 0.11f, 0.05f), eyes);
            MakePart(visual, PrimitiveType.Cube, "EyeR", new Vector3(0.09f, 1.53f, 0.22f), new Vector3(0.07f, 0.11f, 0.05f), eyes);

            // 胸前编号牌：每个角色的主题色在身体上都有落点（配件之外的通用视觉锚）
            if (!string.Equals(def.accessory, "cross", System.StringComparison.Ordinal))
                MakePart(visual, PrimitiveType.Cube, "ChestTag", new Vector3(0f, 1.12f, 0.17f), new Vector3(0.16f, 0.22f, 0.02f), accentMat);

            BuildAccessory(visual, def.accessory, accentMat);

            // 根节点唯一碰撞体：悬停射线只命中它，命中→根→角色索引，肢体图元的碰撞体全部移除
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, Height * 0.5f, 0f);
            collider.size = new Vector3(0.95f, Height, 0.95f);

            var renderers = visual.GetComponentsInChildren<MeshRenderer>();
            return new PrisonerFigure { Root = root, Visual = visual, Renderers = renderers };
        }

        // 翻组渐显/渐隐用：按部件原色生成透明克隆（透明 Diffuse 不含阴影通道——过渡 0.5s 内影子缺席属灰盒可接受；
        // 未来管线切 URP 时该变体不可用则返回 null，调用方自动退化为纯滑移不渐隐）
        public static Material MakeTransparentMaterial(Color color)
        {
            var shader = Shader.Find("Legacy Shaders/Transparent/Diffuse");
            if (shader == null) return null;
            var material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            else material.SetColor("_Color", color);
            return material;
        }

        // 读取材质颜色（管线无关：URP Lit 用 _BaseColor，Built-in 用 _Color）
        public static Color GetMaterialColor(Material material)
        {
            if (material == null) return Color.white;
            return material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : material.color;
        }

        private static void BuildAccessory(Transform visual, string accessory, Material accentMat)
        {
            if (string.IsNullOrEmpty(accessory)) return;
            var gray = MakeMaterial(new Color(0.62f, 0.64f, 0.68f));

            switch (accessory)
            {
                case "book": // 作家：右手边的书
                    MakePart(visual, PrimitiveType.Cube, "Book", new Vector3(0.30f, 1.05f, 0.30f), new Vector3(0.22f, 0.30f, 0.07f), accentMat, new Vector3(0f, 20f, 0f));
                    break;
                case "hammer": // 工匠：右手锤（柄+头）
                    MakePart(visual, PrimitiveType.Cube, "HammerHandle", new Vector3(0.30f, 1.02f, 0.26f), new Vector3(0.05f, 0.34f, 0.05f), gray);
                    MakePart(visual, PrimitiveType.Cube, "HammerHead", new Vector3(0.30f, 1.18f, 0.26f), new Vector3(0.18f, 0.14f, 0.14f), accentMat);
                    break;
                case "bow": // 猎人：背上的箭筒（无弯弓图元，以箭筒示意远程手）
                    MakePart(visual, PrimitiveType.Cylinder, "Quiver", new Vector3(-0.18f, 1.10f, -0.30f), new Vector3(0.13f, 0.42f, 0.13f), accentMat, new Vector3(12f, 0f, 8f));
                    break;
                case "tophat": // 商人：高顶礼帽
                    MakePart(visual, PrimitiveType.Cylinder, "HatBrim", new Vector3(0f, 1.66f, 0f), new Vector3(0.44f, 0.05f, 0.44f), accentMat);
                    MakePart(visual, PrimitiveType.Cylinder, "HatTop", new Vector3(0f, 1.80f, 0f), new Vector3(0.30f, 0.24f, 0.30f), accentMat);
                    break;
                case "backpack": // 学生：双肩书包
                    MakePart(visual, PrimitiveType.Cube, "Backpack", new Vector3(0f, 1.05f, -0.26f), new Vector3(0.40f, 0.45f, 0.18f), accentMat);
                    break;
                case "nursecap": // 护士：白色小方帽
                    MakePart(visual, PrimitiveType.Cube, "NurseCap", new Vector3(0f, 1.80f, 0.08f), new Vector3(0.30f, 0.12f, 0.26f), MakeMaterial(new Color(0.92f, 0.92f, 0.95f)));
                    break;
                case "vial": // 药剂师：右手药瓶
                    MakePart(visual, PrimitiveType.Cylinder, "Vial", new Vector3(0.32f, 1.02f, 0.22f), new Vector3(0.10f, 0.22f, 0.10f), accentMat);
                    break;
                case "pack": // 探险家：大背囊+卷起的铺盖
                    MakePart(visual, PrimitiveType.Cube, "Pack", new Vector3(0f, 1.00f, -0.28f), new Vector3(0.46f, 0.52f, 0.20f), accentMat);
                    MakePart(visual, PrimitiveType.Cylinder, "Bedroll", new Vector3(0f, 1.32f, -0.28f), new Vector3(0.42f, 0.16f, 0.16f), MakeMaterial(new Color(0.55f, 0.47f, 0.35f)), new Vector3(0f, 0f, 90f));
                    break;
                case "ball": // 运动员：手中的球
                    MakePart(visual, PrimitiveType.Sphere, "Ball", new Vector3(0.34f, 0.95f, 0.25f), Vector3.one * 0.24f, accentMat);
                    break;
                case "hood": // 神秘学家：罩头斗篷（深罩后移不遮脸）
                    MakePart(visual, PrimitiveType.Sphere, "Hood", new Vector3(0f, 1.55f, -0.10f), new Vector3(0.54f, 0.52f, 0.50f), accentMat);
                    MakePart(visual, PrimitiveType.Cube, "Cape", new Vector3(0f, 0.98f, -0.20f), new Vector3(0.62f, 0.55f, 0.10f), accentMat);
                    break;
                case "cross": // 神职人员：胸前十字
                    MakePart(visual, PrimitiveType.Cube, "CrossV", new Vector3(0f, 1.10f, 0.18f), new Vector3(0.07f, 0.26f, 0.04f), accentMat);
                    MakePart(visual, PrimitiveType.Cube, "CrossH", new Vector3(0f, 1.14f, 0.18f), new Vector3(0.18f, 0.07f, 0.04f), accentMat);
                    break;
                case "fedora": // 侦探：宽檐软呢帽
                    MakePart(visual, PrimitiveType.Cylinder, "FedoraBrim", new Vector3(0f, 1.68f, 0f), new Vector3(0.48f, 0.04f, 0.48f), accentMat);
                    MakePart(visual, PrimitiveType.Cylinder, "FedoraTop", new Vector3(0f, 1.76f, 0f), new Vector3(0.28f, 0.16f, 0.28f), accentMat);
                    break;
                case "mask": // 小偷：横在眼前的面罩
                    MakePart(visual, PrimitiveType.Cube, "Mask", new Vector3(0f, 1.52f, 0.23f), new Vector3(0.34f, 0.12f, 0.05f), accentMat);
                    break;
                case "helmet": // 士兵：压低的钢盔
                    MakePart(visual, PrimitiveType.Sphere, "Helmet", new Vector3(0f, 1.62f, -0.02f), new Vector3(0.52f, 0.42f, 0.52f), accentMat);
                    break;
            }
        }

        // 肢体 = 空枢轴 + 偏移胶囊：待机摇摆绕髋/肩转，而不是绕肢体中点画钟摆
        private static void MakeLimb(Transform parent, string name, Vector3 pivotPos, Vector3 meshOffset, Vector3 meshScale, Material mat)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = pivotPos;
            MakePart(pivot, PrimitiveType.Capsule, name + "Mesh", meshOffset, meshScale, mat);
        }

        private static void MakePart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 localScale, Material mat, Vector3 eulerAngles = default)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            // 图元自带碰撞体会让悬停射线打到肢体碎片——一律移除，只保留根节点总碰撞体。
            // 运行时用 Destroy；编辑模式（生成菜单构建预览小人）必须 DestroyImmediate，
            // 编辑器里 Destroy 会抛 "Destroying an object in edit mode" 使整条构建链中断
            var partCollider = go.GetComponent<Collider>();
            if (partCollider != null)
            {
                if (Application.isPlaying) Object.Destroy(partCollider);
                else Object.DestroyImmediate(partCollider);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = eulerAngles;
            go.transform.localScale = localScale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (mat != null) renderer.sharedMaterial = mat;
        }

        // 运行时生成有色材质（占位专属、无资产文件）：管线自适应（Built-in Legacy Diffuse / URP Lit / Standard），
        // 与 ProceduralPlayerBody 同款，URP 切换完成后无需改这里。展台/选中环等场景件也复用本入口。
        public static Material MakeMaterial(Color color)
        {
            string[] shaderNames = { "Legacy Shaders/Diffuse", "Universal Render Pipeline/Lit", "Standard" };
            foreach (var shaderName in shaderNames)
            {
                var shader = Shader.Find(shaderName);
                if (shader == null) continue;
                var material = new Material(shader);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                else material.SetColor("_Color", color);
                return material;
            }
            return null;
        }
    }
}
