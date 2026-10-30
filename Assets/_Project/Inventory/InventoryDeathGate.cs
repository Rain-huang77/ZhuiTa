using System.Reflection;
using FallTower.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.Inventory
{
    // 死亡门闩（2026-10-29 UI 优化 P0-4 / bug 盘查 #1）：玩家死亡后封死背包。
    // 两条漏洞路径：①死亡态按 B/Tab 仍能开背包（两处开关输入都没有死亡守卫）；
    // ②InventoryPanel.Close() 会无条件重新启用 FPC——死亡（=FPC.enabled=false）后
    // 开关一次背包即可"复活"，且 FirstPersonAttack 只查 _fps.enabled，死人继续能打。
    // InventoryPanel 是冻结代码（DEVELOPMENT §3），本类以兄弟组件旁路：
    // 死亡 → 停用面板与 B 键开关组件（Tab 在面板 Update 里，组件停用即死）→ 强制收窗
    // （反射直写 _isOpen/_window，绝不走 Close()，防止它把死人扶起来）；存活 → 恢复组件。
    // 自安装（同 LobbyBootstrap 双路径模式）：场景加载后找到背包面板即挂载本组件。
    public class InventoryDeathGate : MonoBehaviour
    {
        private InventoryPanel _panel;
        private InventoryBKeyToggle _bKeyToggle;
        private bool _gated;

        private static readonly FieldInfo IsOpenField = typeof(InventoryPanel)
            .GetField("_isOpen", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo WindowField = typeof(InventoryPanel)
            .GetField("_window", BindingFlags.NonPublic | BindingFlags.Instance);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // 兜底路径：直调一次活动场景（Boot 首场景的 sceneLoaded 订阅时机实测不可单赌，项目记忆）
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallOnActiveScene()
        {
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                var panel = root.GetComponentInChildren<InventoryPanel>(true);
                if (panel == null) continue;
                if (panel.GetComponent<InventoryDeathGate>() != null) continue; // 幂等
                panel.gameObject.AddComponent<InventoryDeathGate>();
            }
        }

        private void Awake()
        {
            _panel = GetComponent<InventoryPanel>();
            _bKeyToggle = GetComponent<InventoryBKeyToggle>();
        }

        private void Update()
        {
            // 轮询而非订阅死亡事件：跨场景预置/生成的玩家顺序不定，Latest 在复活态场景也会
            // 携带死亡状态（恢复跨场景数值时 Died 事件不会重发），轮询一条 bool 开销可忽略
            var body = PlayerAttributesBody.Latest;
            bool dead = body != null && body.IsDead;
            if (dead == _gated) return;
            _gated = dead;
            ApplyGate(dead);
        }

        private void ApplyGate(bool dead)
        {
            if (_panel != null) _panel.enabled = !dead;
            if (_bKeyToggle != null) _bKeyToggle.enabled = !dead;
            if (!dead) return;

            // 死亡瞬间背包开着：强制收窗（不走 Close()——它会 re-enable FPC 扶起死人）。
            // 不动光标：死亡后光标归判负流程所有（SessionFlow.OnLocalPlayerDied 解锁供
            // 判负画面点击），此处锁回会把判负画面锁成不可点、30s 超时回 Boot 后仍锁定
            //（2026-10-30 用户实测"死亡回主菜单鼠标不能显示"根因）
            if (IsOpenField == null || WindowField == null || _panel == null) return;
            if (IsOpenField.GetValue(_panel) is bool isOpen && isOpen)
            {
                IsOpenField.SetValue(_panel, false);
                if (WindowField.GetValue(_panel) is GameObject window && window != null)
                    window.SetActive(false);
            }
        }
    }
}
