using System;
using System.Reflection;
using FallTower.Gameplay;
using FallTower.Inventory;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 局内暂停弹窗（2026-10-29 自旧工作副本迁入，适配 ZhuiTa 会话体系）：此前对局内没有可呼出/
    // 可关闭的弹窗、ESC 无绑定、回不了主菜单。ESC 开关：全屏压暗（点暗处继续）+ 居中面板
    //（继续游戏/返回主菜单/退出游戏）。
    // 暂停 = 停 FPC + 停背包输入 + 光标自由 + timeScale=0（怪物 AI/会话计时/回合制驱动全冻结）；
    // 恢复时若玩家已死亡，控制权归还 InventoryDeathGate，绝不"扶起"死人。
    // 返回主菜单 = 清角色选择 + 清背包/属性跨场景静态接力 + 切 Boot 场景——会话 UI（楼层横幅/
    // 休整面板）由 SessionFlow 的场景钩子 EndMatch 自动收尾（2026-10-29 已补销毁）。
    // 配色与 CombatHud/SessionHud 同源（塔石深底+烛金+羊皮纸字），布局遵守 Docs/局内UI布局基准.md。
    public class InGamePauseMenu : MonoBehaviour
    {
        private const string BootSceneName = "Boot";
        private const string LobbySceneName = "Lobby";

        private GameObject _root;
        private bool _open;

        // —— 与局内 UI 同源配色（CombatHud.PanelDark / SessionHud.CandleGold / Parchment）——
        private static readonly Color PanelBg = new Color(0.07f, 0.06f, 0.09f, 0.97f);
        private static readonly Color Gold = new Color(0.79f, 0.64f, 0.15f, 0.55f); // 描边（带透明）
        private static readonly Color GoldSolid = new Color(0.79f, 0.64f, 0.15f);
        private static readonly Color Parchment = new Color(0.91f, 0.86f, 0.75f);
        private static readonly Color DimText = new Color(0.62f, 0.58f, 0.52f);
        private static readonly Color Dim = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color ButtonNormal = new Color(0.20f, 0.17f, 0.24f);

        private static readonly FieldInfo IsOpenField = typeof(InventoryPanel)
            .GetField("_isOpen", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo WindowField = typeof(InventoryPanel)
            .GetField("_window", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo CarryOverField = typeof(PlayerInventory)
            .GetField("_carryOver", BindingFlags.NonPublic | BindingFlags.Static);
        private static readonly FieldInfo CarryCoinsField = typeof(PlayerInventory)
            .GetField("_carryCoins", BindingFlags.NonPublic | BindingFlags.Static);
        private static readonly FieldInfo AttrCarryField = typeof(PlayerAttributesBody)
            .GetField("_carry", BindingFlags.NonPublic | BindingFlags.Static);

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
            if (string.Equals(scene.name, BootSceneName, StringComparison.OrdinalIgnoreCase)) return;
            if (string.Equals(scene.name, LobbySceneName, StringComparison.OrdinalIgnoreCase)) return;

            // 先全场景查重再创建（双路径安装可能同帧双触发；逐根早退会造出双实例）
            foreach (var rootObject in scene.GetRootGameObjects())
                if (rootObject.GetComponentInChildren<InGamePauseMenu>(true) != null) return;

            var go = new GameObject("InGamePauseMenu");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<InGamePauseMenu>();
        }

        private void Awake()
        {
            BuildVisuals();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) Toggle();
        }

        public void Toggle()
        {
            if (_open) Close();
            else Open();
        }

        private void Open()
        {
            if (_open) return;
            _open = true;

            ForceCloseInventoryWindow();
            foreach (var fps in GetSceneComponents<FirstPersonController>()) fps.enabled = false;
            foreach (var panel in GetSceneComponents<InventoryPanel>()) panel.enabled = false;
            foreach (var bKey in GetSceneComponents<InventoryBKeyToggle>()) bKey.enabled = false;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 0f;
            if (_root != null) _root.SetActive(true);
        }

        private void Close()
        {
            if (!_open) return;
            _open = false;
            Time.timeScale = 1f;
            if (_root != null) _root.SetActive(false);

            // 死亡态的控制权归 InventoryDeathGate：FPC/背包保持停用，恢复只对活人生效；
            // 光标同样归判负流程所有（OnLocalPlayerDied 解锁供判负画面点击）——死亡态关暂停
            // 不得锁回，否则判负画面点不了、30s 超时回 Boot 后光标仍锁死（2026-10-30 用户实测）
            var body = PlayerAttributesBody.Latest;
            if (body != null && body.IsDead) return;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            foreach (var fps in GetSceneComponents<FirstPersonController>()) fps.enabled = true;
            foreach (var panel in GetSceneComponents<InventoryPanel>()) panel.enabled = true;
            foreach (var bKey in GetSceneComponents<InventoryBKeyToggle>()) bKey.enabled = true;
        }

        // 返回主菜单：先还原时间流再换场景；数据接力在切换前清空（玩家 OnDestroy 会随场景卸载
        // 把当前背包/属性写回静态缓存，必须此刻清才会生效）——会话 UI 的清理由回 Boot 后
        // SessionFlow 场景钩子 EndMatch 自动完成，此处不重复处理
        private void BackToMenu()
        {
            Time.timeScale = 1f;
            _open = false;
            CharacterSelection.Clear();
            ClearCarryStatics();
            SceneTransition.LeaveThrough(BootSceneName, string.Empty);
        }

        private static void ClearCarryStatics()
        {
            int stacks = 0;
            if (CarryOverField != null && CarryOverField.GetValue(null) is System.Collections.IList list)
            {
                stacks = list.Count;
                list.Clear();
            }
            if (CarryCoinsField != null) CarryCoinsField.SetValue(null, 0);
            if (AttrCarryField != null)
                AttrCarryField.SetValue(null, Activator.CreateInstance(AttrCarryField.FieldType));
            Debug.Log("[Pause] 返回主菜单：跨场景接力已清空（背包 " + stacks + " 堆 + 属性状态），新对局从零开始");
        }

        private void QuitGame()
        {
            // 运行时程序集不引用 UnityEditor：反射停 Play（编辑器内命中）；构建版退进程
            var editorApp = Type.GetType("UnityEditor.EditorApplication, UnityEditor");
            var playing = editorApp != null ? editorApp.GetProperty("isPlaying") : null;
            if (playing != null) playing.SetValue(null, false);
            else Application.Quit();
        }

        private static void ForceCloseInventoryWindow()
        {
            foreach (var panel in GetSceneComponents<InventoryPanel>())
            {
                if (IsOpenField == null || WindowField == null) return;
                if (IsOpenField.GetValue(panel) is bool isOpen && isOpen)
                {
                    IsOpenField.SetValue(panel, false);
                    if (WindowField.GetValue(panel) is GameObject window && window != null)
                        window.SetActive(false);
                }
            }
        }

        private static System.Collections.Generic.List<T> GetSceneComponents<T>() where T : Component
        {
            var result = new System.Collections.Generic.List<T>();
            foreach (var rootObject in SceneManager.GetActiveScene().GetRootGameObjects())
                result.AddRange(rootObject.GetComponentsInChildren<T>(true));
            return result;
        }

        // —— 运行时构建（居中模态区 480×420，画布序 200 压过背包 100/休整 95）——

        private void BuildVisuals()
        {
            var canvasGo = new GameObject("PauseCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            _root = canvasGo;

            // 全屏压暗：点击即继续
            var dim = NewRect("Dim", canvasGo.transform, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var dimImage = dim.gameObject.AddComponent<Image>();
            dimImage.color = Dim;
            dimImage.raycastTarget = true;
            var dimButton = dim.gameObject.AddComponent<Button>();
            dimButton.transition = Selectable.Transition.None;
            dimButton.onClick.AddListener(Close);

            // 面板：烛金描边 + 塔石深底
            var panel = NewRect("Panel", canvasGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(480f, 420f), Vector2.zero);
            var border = panel.gameObject.AddComponent<Image>();
            border.color = Gold;
            border.raycastTarget = false;
            var inner = NewRect("Bg", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(472f, 412f), Vector2.zero);
            var bg = inner.gameObject.AddComponent<Image>();
            bg.color = PanelBg;
            bg.raycastTarget = false;

            var title = NewText("Title", panel, new Vector2(0f, 158f), new Vector2(400f, 52f), 40, GoldSolid);
            title.text = "暂 停";
            var hint = NewText("Hint", panel, new Vector2(0f, 116f), new Vector2(400f, 28f), 20, DimText);
            hint.text = "时间已冻结 · ESC 或点击暗处继续";

            BuildButton(panel, "继续游戏", new Vector2(0f, 32f), Close);
            BuildButton(panel, "返回主菜单", new Vector2(0f, -48f), BackToMenu);
            BuildButton(panel, "退出游戏", new Vector2(0f, -128f), QuitGame);

            _root.SetActive(false);
        }

        private static void BuildButton(RectTransform parent, string label, Vector2 pos, UnityEngine.Events.UnityAction onClick)
        {
            var rect = NewRect(label + "Button", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(320f, 56f), pos);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white; // 状态色走 Button.colors，targetGraphic 恒白（相乘陷阱）
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = ButtonNormal;
            colors.highlightedColor = Color.Lerp(ButtonNormal, Color.white, 0.25f);
            colors.pressedColor = Color.Lerp(ButtonNormal, Color.black, 0.35f);
            button.colors = colors;
            button.onClick.AddListener(onClick);

            var text = NewText("Label", rect, Vector2.zero, new Vector2(300f, 40f), 28, Parchment);
            text.text = label;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var esGo = new GameObject("PauseEventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 size, Vector2 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = pos;
            return rect;
        }

        private static TMPro.TextMeshProUGUI NewText(string name, Transform parent, Vector2 pos, Vector2 size,
            float fontSize, Color color)
        {
            var rect = NewRect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), size, pos);
            var text = rect.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }
    }
}
