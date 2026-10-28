using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.UI
{
    // 角色卡池：进入 Lobby 时从囚犯目录随机抽 3 名，把对应人物立绘"印刷"到桌上的木牌匾上，
    // 并把各槽位 CharacterIndex 指向抽到的角色——TableCharacterPicker 的点击/特写/出身属性链路不变。
    // 立绘为单面贴片（只有朝上牌面有，背面/侧面无）：手工 quad 网格——引擎内置 Quad 原型
    // 在此 Tuanjie 构建中不渲染（2026-10-12 实测 CreatePrimitive(Quad) 全部不上屏，手工网格正常）。
    // 贴片与牌面平行（轴向与牌匾本地轴对齐→零变形），纵横比在世界空间精确拟合后回除各轴缩放；
    // 透明 Fade 混合透出木纹、不投影；姿态轴判定与特写展示同一套（特写里人物始终正立）。
    // 本地原型：单玩家一次抽签；未来 NGO 联机时按玩家各自抽签（种子走 NetworkVariable，待接线）。
    [DefaultExecutionOrder(-200)] // Awake 阶段先于 TableCharacterPicker.Start 读槽位下标
    public class CharacterCardPool : MonoBehaviour
    {
        [SerializeField] private Texture2D[] _portraits; // 按囚犯下标排列的人物立绘（编辑器接线）
        [SerializeField, Range(0f, 0.4f)] private float _faceMargin = 0.12f; // 画面四边留出的木框比例
        [SerializeField, Range(0f, 0.5f)] private float _surfaceLift = 0.2f; // 离牌面浮起（占半厚比例），防 Z-fight

        // Demo 出身池（§20.1 表 20-1）：Demo 限 4 职业——作家/猎人/护士/士兵（覆盖情报/陷阱/续航/战斗），
        // 下标以 Resources/prisoners.json 为准；StartingKitGranter 的初始装备表同样按这 4 下标接线。
        // 职业身份属内容口径不走数值表；正式版放开时删掉 Awake 里的此过滤即回全 14 表。
        private static readonly int[] DemoPrisonerIndices = { 0, 2, 5, 13 };

        private void Awake()
        {
            if (_portraits == null || _portraits.Length == 0)
            {
                Debug.LogWarning("[卡池] 未配置人物立绘数组（_portraits 为空），跳过抽签");
                return;
            }
            if (!CharacterCatalog.TryLoad())
            {
                Debug.LogWarning("[卡池] 角色目录缺失（Resources/prisoners.json），跳过抽签");
                return;
            }

            var slots = new List<CharacterCardSlot>();
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                slots.AddRange(root.GetComponentsInChildren<CharacterCardSlot>(true));
            if (slots.Count == 0)
            {
                Debug.LogWarning("[卡池] 场景里没有 CharacterCardSlot 牌匾槽位，跳过抽签");
                return;
            }
            slots.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x)); // 左→右稳定排序

            int total = Mathf.Min(_portraits.Length, CharacterCatalog.Prisoners.Length);
            // Demo 出身池过滤（§20.1）：3 张牌只从 4 个 demo 职业里抽；
            // 兜底：demo 池异常（下标越界等）时退回全表，保证选人永远可用
            var bag = new List<int>();
            foreach (int i in DemoPrisonerIndices)
                if (i < total) bag.Add(i);
            if (bag.Count < slots.Count)
                for (int i = 0; i < total; i++)
                    if (!bag.Contains(i)) bag.Add(i);

            // Fisher-Yates 部分洗牌：前 drawCount 个即抽中（互不重复）
            int drawCount = Mathf.Min(slots.Count, total);
            for (int i = 0; i < drawCount; i++)
            {
                int j = Random.Range(i, bag.Count);
                (bag[i], bag[j]) = (bag[j], bag[i]);
                int prisoner = bag[i];
                slots[i].CharacterIndex = prisoner;
                PaintPortrait(slots[i], _portraits[prisoner]);
                var def = CharacterCatalog.Prisoners[prisoner];
                Debug.Log($"[卡池] 牌匾{i + 1} 抽到：{def.job}·{def.name}");
            }
        }

        // 单面 quad 网格（正面 +Z）：引擎内置 Quad 原型在此构建不渲染，必须手工建
        private static Mesh _quadMesh;
        private static Mesh QuadMesh()
        {
            if (_quadMesh != null) return _quadMesh;
            var m = new Mesh
            {
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
                },
                uv = new[]
                {
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                },
                triangles = new[] { 0, 1, 2, 2, 1, 3 }, // 单面（从 +Z 看顺时针，正面朝 +Z）
            };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return _quadMesh = m;
        }

        // 把立绘印到牌匾牌面上：单面贴片子物体（无碰撞体，不挡选人射线；不投影，防整块矩形阴影）
        private void PaintPortrait(CharacterCardSlot slot, Texture2D portrait)
        {
            if (portrait == null) return;
            var root = slot.transform;
            var r = root.GetComponentInChildren<Renderer>();
            if (r == null) return;
            var lb = r.localBounds;

            // —— 轴判定：与 TableCharacterPicker.ComputeCloseupPose 完全同一套（保证特写里画面正立） ——
            var e = lb.extents;
            Vector3 normalLocal, upLocal;
            if (e.z <= e.y && e.z <= e.x) { normalLocal = Vector3.forward; upLocal = Vector3.up; }
            else if (e.y <= e.x && e.y <= e.z) { normalLocal = Vector3.up; upLocal = Vector3.forward; }
            else { normalLocal = Vector3.right; upLocal = Vector3.up; }
            // 牌面法线取世界上方那侧（牌匾平躺、画面朝上）
            if (root.TransformDirection(normalLocal).y < 0f) normalLocal = -normalLocal;
            var sideLocal = Vector3.Cross(upLocal, normalLocal); // 面内横轴（单位轴）

            // —— 世界空间拟合纵横比（牌匾根缩放非均匀，本地直配会变形） ——
            Vector3 worldSize = Vector3.Scale(lb.size, root.localScale); // 各本地轴缩放后的长度
            float faceUpWorld = Mathf.Abs(Vector3.Dot(worldSize, upLocal));
            float faceSideWorld = Mathf.Abs(Vector3.Dot(worldSize, sideLocal));
            float availSide = faceSideWorld * (1f - 2f * _faceMargin);
            float availUp = faceUpWorld * (1f - 2f * _faceMargin);
            float imgAspect = (float)portrait.width / portrait.height;
            float drawW, drawH; // 世界尺寸（图片完整不裁切、不变形）
            if (imgAspect >= availSide / availUp) { drawW = availSide; drawH = availSide / imgAspect; }
            else { drawH = availUp; drawW = availUp * imgAspect; }

            var go = new GameObject("Portrait");
            go.transform.SetParent(root, false);
            // 位置：牌面中心 + 沿法线浮起（半厚 × (1+lift)，本地单位）
            go.transform.localPosition = lb.center
                + normalLocal * (Mathf.Abs(Vector3.Dot(lb.extents, normalLocal)) * (1f + _surfaceLift));
            // 姿态：贴片 +Z → 牌面法线，+Y → 画面"上"（轴向与牌匾本地轴对齐，无剪切/无变形）
            go.transform.localRotation = Quaternion.LookRotation(normalLocal, upLocal);
            // 尺寸：世界拟合值回除各轴缩放比，得贴片本地 scale
            float upScale = Mathf.Abs(Vector3.Dot(root.localScale, upLocal));
            float sideScale = Mathf.Abs(Vector3.Dot(root.localScale, sideLocal));
            go.transform.localScale = new Vector3(drawW / sideScale, drawH / upScale, 1f);

            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.material = CreatePortraitMaterial(portrait);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // 透明贴片不投影，防矩形阴影
        }

        // Standard Cutout 镂空配方（Built-in 管线，项目记忆）：alpha<阈值直接裁掉、无混合——
        // Fade 直通 alpha 在部分立绘（AI 抠图残留半透明暗底）上会把整块贴片区压暗（2026-10-12 A/B 实测），
        // Cutout 从机理上杜绝；硬边"印刷"观感更贴合需求。叠 0.45 自发光保证昏暗场景可读。
        private static Material CreatePortraitMaterial(Texture2D tex)
        {
            var mat = new Material(Shader.Find("Standard"));
            mat.mainTexture = tex;
            mat.SetFloat("_Mode", 1f);
            mat.SetOverrideTag("RenderType", "AlphaTest");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            mat.SetInt("_ZWrite", 1);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            const float emissive = 0.45f;
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", tex);
            mat.SetColor("_EmissionColor", new Color(emissive, emissive, emissive, 1f));
            return mat;
        }
    }
}
