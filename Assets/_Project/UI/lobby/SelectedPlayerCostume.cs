using FallTower.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.UI
{
    // 人物选择的游戏侧延续（2026-10-03 需求：玩家以所选角色的模型进入对局）：
    // 玩家出生时把身体换成所选角色的占位小人——复用 Lobby 展台的 PrisonerFigureBuilder，
    // 配色/职业配件来自 prisoners.json（灰盒；正式角色模型交付后由正式换装系统接管，删本类即可）。
    // 未选择角色（直开 Game 场景调试）不替换，保留原 bluehood 模型。
    // 自装身体承担：①行进摆动（旧 ProceduralPlayerBody 同款：相位按水平速度推进、四肢绕髋/肩反相摆）；
    // ②蹲姿压缩（轮询 FirstPersonCrouch.IsCrouching 公开状态，不注入冻结类的 _body 私有通道）；
    // ③第一人称防穿模（整体 0.8 缩放：头顶≈1.32，低于相机枢轴 1.55；蹲下再压半、相机 0.85 仍在头顶之上）。
    public class SelectedPlayerCostume : MonoBehaviour
    {
        private const float VisualScale = 0.8f;      // 1.75m 展台比例 → 1.4m：头顶低于第一人称相机
        private const float SwingDegrees = 28f;      // 迈步/摆臂幅度（度）——与旧占位身体一致
        private const float SwingRadiansPerMeter = 2f; // 步频：每前进 1 米相位推进的弧度
        private const float CrouchScaleY = 0.5f;     // 蹲姿整体 Y 压缩（旧占位身体同值）
        private const float FootLocalY = -0.08f;     // 小人脚底相对视觉根的 y（贴地补偿基准）

        private CharacterController _controller;
        private FirstPersonCrouch _crouch;
        private Transform _visual;
        private Transform _legL, _legR, _armL, _armR;
        private float _phase;
        private float _amplitude;      // 0静止→1行走，起停平滑避免四肢跳变
        private float _crouchBlend = 1f; // 1=站 CrouchScaleY=蹲，与蹲姿相机同速过渡

        // BeforeSceneLoad 早于任何场景对象的 Awake：预置玩家（SampleScene 系）与 SceneFlow
        // 运行时实例化（Game/Room）的 PlayerAttributesBody.Awake 都晚于本订阅，全覆盖
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            PlayerAttributesBody.Spawned -= OnPlayerSpawned;
            PlayerAttributesBody.Spawned += OnPlayerSpawned;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // 兜底通道：数值资产缺失会让 PlayerAttributesBody 提前禁用、Spawned 不发——
        // 预置玩家的场景（SampleScene 系）在场景加载时直接找玩家换装（FindPlayer 全场景仅此一处职责）
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                var fps = root.GetComponentInChildren<FirstPersonController>(true);
                if (fps != null) ApplyTo(fps.gameObject);
            }
        }

        private static void OnPlayerSpawned(PlayerAttributesBody body)
        {
            ApplyTo(body.gameObject);
        }

        public static void ApplyTo(GameObject player)
        {
            if (player == null) return;
            if (player.GetComponent<SelectedPlayerCostume>() != null) return; // 已换装（双通道幂等）
            if (!CharacterSelection.HasSelection) return;                      // 未选人：保留原模型
            var prisoners = CharacterCatalog.Prisoners;
            int index = CharacterSelection.SelectedIndex;
            if (prisoners == null || index < 0 || index >= prisoners.Length) return;

            var costume = player.AddComponent<SelectedPlayerCostume>();
            costume.Build(prisoners[index]);
        }

        private void Build(PrisonerDef def)
        {
            _controller = GetComponent<CharacterController>();
            _crouch = GetComponent<FirstPersonCrouch>();

            // 换上所选角色的占位小人：根壳碰撞体是 Lobby 悬停射线专用，游戏内一律移除；
            // Visual 移挂玩家后根壳已空，一并销毁防泄漏
            var figure = PrisonerFigureBuilder.Build(def);
            Destroy(figure.Root.GetComponent<Collider>());
            _visual = figure.Visual;
            _visual.SetParent(transform, false);
            _visual.localPosition = Vector3.zero;
            _visual.localScale = Vector3.one * VisualScale; // 小人默认面朝 +Z，与 FPC 一致，无需转向
            Destroy(figure.Root);

            _legL = FindChild(_visual, "LegL");
            _legR = FindChild(_visual, "LegR");
            _armL = FindChild(_visual, "ArmL");
            _armR = FindChild(_visual, "ArmR");

            // 旧模型（bluehood 正式占位）整体下线：SkinnedMesh/Animator/驱动随 BodyModel 一起停
            var old = FindChild(transform, "BodyModel");
            if (old != null) old.gameObject.SetActive(false);
            else Debug.LogWarning("[Lobby] 玩家身上没找到 BodyModel，旧模型可能与换装小人重叠显示");

            Debug.Log("[Lobby] 玩家已换装为所选角色：" + def.job + " " + def.name);
        }

        private void Update()
        {
            if (_visual == null) return;
            float dt = Time.deltaTime;

            // 行进摆动：相位按水平速度推进，四肢绕髋/肩枢轴反相摆（Unity Euler 度数，不再二次换算）
            Vector3 v = _controller != null ? _controller.velocity : Vector3.zero;
            float speed = new Vector3(v.x, 0f, v.z).magnitude;
            _phase += speed * SwingRadiansPerMeter * dt;
            _amplitude = Mathf.MoveTowards(_amplitude, speed > 0.1f ? 1f : 0f, 6f * dt);
            float swing = SwingDegrees * _amplitude * Mathf.Sin(_phase);
            if (_legL != null) _legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (_legR != null) _legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (_armL != null) _armL.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, 0f);
            if (_armR != null) _armR.localRotation = Quaternion.Euler(swing * 0.8f, 0f, 0f);

            // 蹲姿压缩：整体 Y 缩放 + 位置补偿保持脚底贴地；与蹲姿相机（6/s）同速过渡
            bool wantsCrouch = _crouch != null && _crouch.IsCrouching;
            float targetBlend = wantsCrouch ? CrouchScaleY : 1f;
            if (!Mathf.Approximately(_crouchBlend, targetBlend))
            {
                _crouchBlend = Mathf.MoveTowards(_crouchBlend, targetBlend, 6f * dt);
                _visual.localScale = new Vector3(VisualScale, VisualScale * _crouchBlend, VisualScale);
                _visual.localPosition = new Vector3(0f, VisualScale * (_crouchBlend - 1f) * FootLocalY, 0f);
            }
        }

        // 逐层显式遍历比对名字，不用 GameObject.Find 全局字符串查找（DEVELOPMENT §3）
        private static Transform FindChild(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (string.Equals(child.name, name, System.StringComparison.Ordinal)) return child;
                var found = FindChild(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
