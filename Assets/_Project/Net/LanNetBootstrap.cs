using kcp2k;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.Net
{
    // LAN 联机自安装引导（2026-10-30 M0）：沿用项目「双路径自安装」模式——
    // ① BeforeSceneLoad 订阅 sceneLoaded 管后续切场景；
    // ② AfterSceneLoad 直调兜住首场景（单靠订阅时 Boot 首场景接管不执行的实测教训）。
    // 幂等：NetworkManager.singleton 已存在即跳过（场景里手摆的 NetworkManager 优先）。
    public static class LanNetBootstrap
    {
        private const int Port = 7777;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Wire()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallFirstScene() => Install();

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Install();

        private static void Install()
        {
            if (NetworkManager.singleton != null) return;

            var root = new GameObject("LanNetRoot");
            UnityEngine.Object.DontDestroyOnLoad(root); // 全限定：本副本实测裸调报 CS0103（SessionFlow 同款写法）

            var kcp = root.AddComponent<KcpTransport>();
            kcp.Port = Port;

            var manager = root.AddComponent<LanNetworkManager>();
            manager.transport = kcp;
            manager.networkAddress = "127.0.0.1";
            manager.offlineScene = "Boot";
            manager.onlineScene = "Game";      // M1.5：联机即全员进第一层（Game 场景），在 Spawn_Default 落位
            manager.autoCreatePlayer = false;  // 玩家配置延迟到点按钮再加载（见 ApplyPlayerConfig 注释）

            root.AddComponent<LanMenuHud>();
        }

        // M1：玩家配置延迟到点「创建房间/加入」时加载。进场景窗口期 Resources.Load 会在编辑器
        // 反序列化整个玩家 prefab 并触发组件 OnValidate，撞团结 serialization 期禁 API 守卫
        //（实测报 "get_time is not allowed to be called during serialization"）；Play 中按钮点击
        // 时加载，所有 Mirror OnValidate 都因 isPlaying 早退，完全避开编辑器上下文。
        internal static void ApplyPlayerConfig(NetworkManager manager)
        {
            var config = Resources.Load<LanNetConfig>("LanNetConfig");
            if (config != null && config.playerPrefab != null)
            {
                manager.playerPrefab = config.playerPrefab;
                manager.autoCreatePlayer = true;
            }
            else
            {
                manager.autoCreatePlayer = false;
                Debug.Log("[LAN] 未找到 LanNetConfig，按 M0 纯通路模式运行（不生成玩家）。先跑一次菜单「FallTower/接入联机玩家」。");
            }
        }
    }
}
