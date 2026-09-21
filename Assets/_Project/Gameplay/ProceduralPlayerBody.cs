using UnityEngine;

namespace FallTower.Gameplay
{
    // 程序化占位小人（灰盒）：美术角色模型交付前的临时第一人称身体。
    // 全部用图元在运行时拼装、零模型资源；正式模型接入时移除本组件即可，视觉子树随之消失、无残留资产。
    // 既有脚本冻结（DEVELOPMENT §3）：不改 FirstPersonController——移动/转向由它驱动，本类只负责身体表现与行走摆动。
    [RequireComponent(typeof(CharacterController))]
    public class ProceduralPlayerBody : MonoBehaviour
    {
        [SerializeField] private float _swingDegrees = 28f;         // 迈步/摆臂幅度（度）
        [SerializeField] private float _swingRadiansPerMeter = 2f;  // 步频：每前进 1 米相位前进的弧度

        private const float CrouchVisualScale = 0.5f;   // 蹲姿整体缩放：头顶压到 0.65，低于蹲姿相机(0.85)防内壁穿模
        private const float FootLocalY = -0.085f;       // 腿底 local y（=FPC 静止悬高 skinWidth 的贴地补偿）

        private CharacterController _controller;
        private Transform _visualRoot;
        private Transform _legL, _legR, _armL, _armR;
        private float _phase;
        private float _amplitude; // 0静止→1行走，平滑过渡避免起停瞬间四肢跳变
        private bool _crouchTarget;
        private float _crouchBlend = 1f; // 1=站 0.5=蹲，与相机同步过渡

        // 部件全部压在相机枢轴（y=1.55，near=0.1）以下：低头能看见全身，平视永不穿模。
        // 小人总高约 1.4，略矮于 1.8 的碰撞壳，属灰盒可接受偏差（占位期只求"有个人形"）。
        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            BuildVisuals();
        }

        private void Update()
        {
            if (_legL == null || _armL == null) return; // 视觉树未构建时的异常防御

            Vector3 v = _controller != null ? _controller.velocity : Vector3.zero;
            float speed = new Vector3(v.x, 0f, v.z).magnitude;
            _phase += speed * _swingRadiansPerMeter * Time.deltaTime;
            _amplitude = Mathf.MoveTowards(_amplitude, speed > 0.1f ? 1f : 0f, 6f * Time.deltaTime);

            // 腿与手臂反相摆动；Quaternion.Euler 以"度"为单位，swing 保持度数不再二次换算（曾因多乘 Deg2Rad 缩水 57 倍）
            float swing = _swingDegrees * _amplitude * Mathf.Sin(_phase);
            _legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
            _legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            _armL.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, 0f);
            _armR.localRotation = Quaternion.Euler(swing * 0.8f, 0f, 0f);

            // 蹲姿视觉：整体 Y 缩放 + 下沉补偿保持脚底贴地（缩放同时压缩了头部与肢体 local 偏移）
            float targetScale = _crouchTarget ? CrouchVisualScale : 1f;
            if (!Mathf.Approximately(_crouchBlend, targetScale))
            {
                _crouchBlend = Mathf.MoveTowards(_crouchBlend, targetScale, 6f * Time.deltaTime);
                _visualRoot.localScale = new Vector3(1f, _crouchBlend, 1f);
                _visualRoot.localPosition = new Vector3(0f, (_crouchBlend - 1f) * FootLocalY, 0f);
            }
        }

        // 由 FirstPersonCrouch 调用：蹲姿目标态（视觉过渡在本类 Update 内与摆动同帧推进）
        public void SetVisualCrouch(bool crouch)
        {
            _crouchTarget = crouch;
        }

        private void BuildVisuals()
        {
            if (_visualRoot != null) return; // 防重复构建

            _visualRoot = new GameObject("PlaceholderBody").transform;
            _visualRoot.SetParent(transform, false);

            var skin = MakeMaterial(new Color(0.94f, 0.76f, 0.64f));
            var clothes = MakeMaterial(new Color(0.30f, 0.36f, 0.52f)); // 延续旧胶囊 Body 的藏青色调
            var pants = MakeMaterial(new Color(0.20f, 0.21f, 0.26f));
            var eyes = MakeMaterial(new Color(0.08f, 0.08f, 0.10f));

            // 腿下探至 local y≈-0.085：FPC 重力静止时根悬 skinWidth=0.08，脚底恰好贴地（实测 2026-09-21）；
            // 腿顶(0.535)与躯干底(0.54)平齐不留缝
            _legL = MakeLimb("LegL", new Vector3(-0.10f, 0.54f, 0f), new Vector3(0f, -0.315f, 0f), new Vector3(0.16f, 0.31f, 0.16f), pants);
            _legR = MakeLimb("LegR", new Vector3(0.10f, 0.54f, 0f), new Vector3(0f, -0.315f, 0f), new Vector3(0.16f, 0.31f, 0.16f), pants);
            _armL = MakeLimb("ArmL", new Vector3(-0.28f, 1.00f, 0f), new Vector3(0f, -0.24f, 0f), new Vector3(0.12f, 0.24f, 0.12f), skin);
            _armR = MakeLimb("ArmR", new Vector3(0.28f, 1.00f, 0f), new Vector3(0f, -0.24f, 0f), new Vector3(0.12f, 0.24f, 0.12f), skin);

            MakePart(_visualRoot, PrimitiveType.Cube, "Torso", new Vector3(0f, 0.79f, 0f), new Vector3(0.44f, 0.50f, 0.26f), clothes);
            MakePart(_visualRoot, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.18f, 0f), Vector3.one * 0.42f, skin);
            MakePart(_visualRoot, PrimitiveType.Cube, "EyeL", new Vector3(-0.07f, 1.21f, 0.19f), new Vector3(0.05f, 0.08f, 0.04f), eyes);
            MakePart(_visualRoot, PrimitiveType.Cube, "EyeR", new Vector3(0.07f, 1.21f, 0.19f), new Vector3(0.05f, 0.08f, 0.04f), eyes);
        }

        // 肢体 = 空枢轴 + 偏移胶囊：摆动绕髋/肩转，而不是绕肢体中点（后者迈步会像画圆钟摆）
        private Transform MakeLimb(string name, Vector3 pivotPos, Vector3 meshOffset, Vector3 meshScale, Material mat)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(_visualRoot, false);
            pivot.localPosition = pivotPos;
            MakePart(pivot, PrimitiveType.Capsule, name + "Mesh", meshOffset, meshScale, mat);
            return pivot;
        }

        private void MakePart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            // 图元自带碰撞体会干扰 CharacterController 与拾取触发判定——占位身体纯表现，一律移除
            var partCollider = go.GetComponent<Collider>();
            if (partCollider != null) Destroy(partCollider);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; // 有影子才有"人站在场景里"的空间反馈
            if (mat != null) renderer.sharedMaterial = mat;
        }

        // 运行时生成有色材质（占位专属、无资产文件，删组件即清理）：
        // 当前管线为 Built-in（材质库即 Legacy Diffuse）；DEVELOPMENT §0 的 URP 切换完成后自动落到 URP Lit，
        // 两种管线下都不落 Built-in 资产文件、无需改代码。
        private static Material MakeMaterial(Color color)
        {
            string[] shaderNames = { "Legacy Shaders/Diffuse", "Universal Render Pipeline/Lit", "Standard" };
            foreach (var shaderName in shaderNames)
            {
                var shader = Shader.Find(shaderName);
                if (shader == null) continue;
                var material = new Material(shader);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color); // URP Lit 用 _BaseColor
                else material.SetColor("_Color", color);
                return material;
            }
            return null; // 着色器都找不到时保留图元默认材质：只缺颜色，不中断运行
        }
    }
}
