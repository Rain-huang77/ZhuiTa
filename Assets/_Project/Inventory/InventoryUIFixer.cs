using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.Inventory
{
    // 背包面板布局修正器（2026-10-29 局内 UI 优化）：UI_Inventory.prefab 为队友冻结资产
    //（预制体 YAML 不可手写、InventoryPanel.cs 冻结），本组件在运行时按节点名幂等修正三处实测遮挡：
    // ① DescText（高 40px≈1.5 行）与 EffectText（高 36px≈1 行）矩形首尾相叠——描述一换行字形压进
    //    效果区，再长顶到使用/丢弃按钮排 → 两框加高并拉开 8px 间距；
    // ② CoinsText 与 Title 同高（y=350）且矩形交叠（币数到 4 位字形即撞标题）→ 改锚窗口右上角、
    //    文字右对齐，与标题字形永久错开；
    // ③ NameText 随之上移让出描述区空间。
    // 数值来源：预制体实测布局数学（Window 660×800；Grid 底缘 -128；按钮排顶缘 -307）。
    // 自安装（同 InventoryDeathGate 双路径模式）：场景加载后找到背包面板即挂载。
    public class InventoryUIFixer : MonoBehaviour
    {
        private void Start()
        {
            Fix("NameText", new Vector2(0f, -168f), new Vector2(560f, 36f));
            Fix("DescText", new Vector2(0f, -218f), new Vector2(560f, 60f));
            Fix("EffectText", new Vector2(0f, -280f), new Vector2(560f, 48f));

            var coins = FindByName("CoinsText");
            if (coins != null)
            {
                var rect = coins as RectTransform;
                if (rect != null)
                {
                    rect.anchorMin = new Vector2(1f, 1f);
                    rect.anchorMax = new Vector2(1f, 1f);
                    rect.pivot = new Vector2(1f, 1f);
                    rect.sizeDelta = new Vector2(300f, 40f);
                    rect.anchoredPosition = new Vector2(-24f, -24f);
                }
                var tmp = coins.GetComponent<TMPro.TMP_Text>();
                if (tmp != null) tmp.alignment = TMPro.TextAlignmentOptions.Right;
            }
            else Debug.LogWarning("[InvFix] 没找到 CoinsText，右上角回响币迁移跳过");
        }

        // 按 name 修正位置/尺寸
        private void Fix(string name, Vector2 pos, Vector2 size)
        {
            var node = FindByName(name);
            if (node == null)
            {
                Debug.LogWarning("[InvFix] 没找到 " + name + "，该处布局修正跳过");
                return;
            }
            var rect = node as RectTransform;
            if (rect == null) return;
            rect.sizeDelta = size;
            rect.anchoredPosition = pos;
        }

        // 逐层显式遍历比对名字（DEVELOPMENT §3 禁 Find 红线）
        private Transform FindByName(string name)
        {
            return FindChild(transform, name);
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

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
                if (panel.GetComponent<InventoryUIFixer>() != null) continue; // 幂等
                panel.gameObject.AddComponent<InventoryUIFixer>();
            }
        }
    }
}
