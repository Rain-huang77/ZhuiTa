using System;
using System.Reflection;
using FallTower.Gameplay;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 人物选择流程引导（初始化引导类，同 ExplorationCountdown 的 RuntimeInitializeOnLoadMethod 模式）：
    // ① Boot 场景加载后接管"开始对局"按钮——既有 MenuStartMatchLoader 冻结不改（DEVELOPMENT §3），
    //    在运行时移除其监听并改投 Lobby 场景；若反射移除失败，后注册监听里的同帧 LoadScene 会
    //    覆盖先前的"Game"加载，终点仍是 Lobby（双保险，任一路径都成立）。
    // ② 旧展台导演分支 2026-10-10 场景重做后停用：桌面选人改为场景里的 CharacterPicker 实例
    //    （编辑器菜单「FallTower/生成桌面选人卡片」写入，见 TableCharacterPicker/TableCardAuthoring），
    //    本类只保留 Boot 按钮跳转与主菜单音频搬移。
    public static class LobbyBootstrap
    {
        private const string BootSceneName = "Boot";
        private const string LobbySceneName = "Lobby";

        // 幂等标记：最近一次已接线的按钮。场景重载会生成新 Button 实例（旧引用变 fake-null）自然失效重接；
        // 同一按钮被 sceneLoaded 与 AfterSceneLoad 直调双路径重复命中时只接一次
        private static Button _wiredButton;

        // 2026-10-10 场景重做：入口恢复，但只保 Boot 按钮跳转；旧展台导演不再挂载（OnSceneLoaded 里分支停用）。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            // 常规路径：订阅后续所有场景加载事件（编辑器切场景/Play 直开任意场景）
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Debug.Log("[Lobby] 引导：已订阅 sceneLoaded");
        }

        // 兜底路径：RuntimeInitializeOnLoadMethod(AfterSceneLoad) 在首个场景加载完成后直调一次安装。
        // 不再单赌 sceneLoaded 事件的到达时机（2026-10-02 实测：仅靠 BeforeSceneLoad 订阅时
        // Boot 首场景的接管没生效，开始对局仍走旧链路直进 Game）——两条路径幂等互补。
        // 兜底路径：RuntimeInitializeOnLoadMethod(AfterSceneLoad) 在首个场景加载完成后直调一次安装。
        // 必须保留（2026-10-02 实测：仅靠 BeforeSceneLoad 订阅时首场景收不到 sceneLoaded，
        // Play 直开 Boot 的按钮接管会整个失效）；OnSceneLoaded 里仅剩 Boot 分支，Lobby 导演分支已停用。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallOnActiveScene()
        {
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            if (scene.name == BootSceneName) InstallBootRedirect(scene);
            // 2026-10-10 场景重做：Lobby 展台导演停用，桌面选人由场景内 CharacterPicker 实例接管
            // else if (scene.name == LobbySceneName) InstallLobby(scene);
        }

        private static void InstallLobby(Scene scene)
        {
            // sceneLoaded 与 AfterSceneLoad 直调可能双触发：查重防止挂两个 Director
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<LobbyDirector>(true) != null) return;

            var go = new GameObject("LobbyDirector");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LobbyDirector>();
            Debug.Log("[Lobby] 引导：Lobby 场景已挂载导演");
        }

        private static void InstallBootRedirect(Scene scene)
        {
            var loader = FindComponentInScene<MenuStartMatchLoader>(scene);
            if (loader == null)
            {
                Debug.LogWarning("[Lobby] 引导：Boot 场景没找到 MenuStartMatchLoader，开始对局保持旧链路");
                return;
            }

            var button = typeof(MenuStartMatchLoader)
                .GetField("_startMatchButton", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(loader) as Button;
            if (button == null)
            {
                Debug.LogWarning("[Lobby] 引导：拿不到开始对局按钮引用，保持旧链路");
                return;
            }
            if (button == _wiredButton) return; // 双路径同帧重复命中（Unity 重载 == 识别 fake-null）
            _wiredButton = button;

            // 压制冻结监听（运行时移除，不动既有文件——同 MenuSettingsSubMenu 压弹窗的既有模式）。
            // ① MenuStartMatchLoader：改投 Lobby 后其"加载 Game"职责由本类接管（含 LastDoorId 复位）；
            // ② MainMenuPanel：开始对局已真正接入人物选择，"开始对局开发中"Toast 属误导性冻结文案，一并压制。
            // 任一移除失败都不致命：后注册的同帧 LoadScene 覆盖先前的"Game"，终点仍是 Lobby。
            var loaderHandler = typeof(MenuStartMatchLoader)
                .GetMethod("OnStartMatchClicked", BindingFlags.NonPublic | BindingFlags.Instance);
            if (loaderHandler != null)
            {
                var frozenListener = Delegate.CreateDelegate(typeof(UnityAction), loader, loaderHandler) as UnityAction;
                if (frozenListener != null) button.onClick.RemoveListener(frozenListener);
            }
            var panel = FindComponentInScene<MainMenuPanel>(scene);
            var panelHandler = typeof(MainMenuPanel)
                .GetMethod("OnStartMatchClicked", BindingFlags.NonPublic | BindingFlags.Instance);
            if (panel != null && panelHandler != null)
            {
                var toastListener = Delegate.CreateDelegate(typeof(UnityAction), panel, panelHandler) as UnityAction;
                if (toastListener != null) button.onClick.RemoveListener(toastListener);
            }
            // sceneLoaded 晚于全部场景对象 Awake，本监听必然后注册 → 同帧后调用，兜底覆盖其 LoadScene
            button.onClick.AddListener(OnStartMatch);
            Debug.Log("[Lobby] 引导：已接管开始对局按钮（移除冻结监听"
                + (loaderHandler != null ? "+Toast 文案" : "失败，靠后注册 LoadScene 覆盖兜底")
                + "），点击后将进入人物选择");
        }

        private static void OnStartMatch()
        {
            Debug.Log("[Lobby] 开始对局 → 进入人物选择场景");
            // 复刻冻结 loader 的出生点复位：清掉上一局经门离开时留下的门 ID，否则开局会被
            // SceneFlow 摆到上次的门边出生点（SceneTransition setter 冻结不可改，反射复位）
            typeof(SceneTransition)
                .GetProperty("LastDoorId", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                ?.SetValue(null, string.Empty);

            // 人物选择插进"开始对局→进入 Game"之间；选完角色由 LobbyDirector 经同一 SceneTransition 通路进 Game
            CharacterSelection.Clear();
            PreserveMenuAudio();
            SceneManager.LoadScene(LobbySceneName);
        }

        // 保留的主菜单音效组件（BGMPlayer 上的 UISfx）：Lobby 端用它给按钮补挂点击音效、
        // 人物点击走同一 PlayClick；进对局时由 LobbyDirector 销毁本体（音乐不带入 Game）
        public static UISfx PreservedSfx { get; private set; }

        // 沿用主菜单 BGM 与点击音效（2026-10-03 需求）：BGMPlayer 是 Boot 场景本地对象，
        // 不保下来会随场景卸载静音；保下来后同一 AudioSource 循环不断点、UISfx 也随
        // sceneLoaded 继续扫描各场景按钮。既有文件冻结（DEVELOPMENT §3）——本方法只做
        // 运行时搬移，不改任何 UISfx/BGMPlayer 配置。
        private static void PreserveMenuAudio()
        {
            var sfx = FindComponentInScene<UISfx>(SceneManager.GetActiveScene());
            if (sfx == null)
            {
                Debug.LogWarning("[Lobby] 引导：Boot 场景没有 BGMPlayer/UISfx，人物选择将无菜单音乐与点击音效");
                return;
            }
            PreservedSfx = sfx;
            UnityEngine.Object.DontDestroyOnLoad(sfx.gameObject); // 全限定：本文件同时 using System，裸 Object 二义
            Debug.Log("[Lobby] 引导：已保留主菜单 BGMPlayer，BGM 与点击音效随场景进入人物选择");
        }

        // 场景根逐棵遍历查找（不用 GameObject.Find / FindObjectOfType 全局查找，DEVELOPMENT §3）
        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }
    }
}
