using FallTower.Net;
using Mirror;
using UnityEditor;
using UnityEngine;

namespace FallTower.Net.Editor
{
    // M1 联机玩家接入工具（2026-10-30）：给 PlayerFirstPerson.prefab 幂等挂联机组件并生成运行时配置。
    // prefab 手写 YAML 是禁区（团结 meta guid 加密），组件增删一律走 PrefabUtility.LoadPrefabContents。
    // 重跑安全：全部「不存在才 AddComponent」，已有组件仅刷新方向参数。
    public static class LanPlayerSetup
    {
        private const string PrefabPath = "Assets/_Project/Gameplay/PlayerFirstPerson.prefab";
        private const string ConfigDir = "Assets/_Project/Net/Resources";
        private const string ConfigPath = ConfigDir + "/LanNetConfig.asset";

        [MenuItem("FallTower/接入联机玩家（M1）")]
        public static void Setup()
        {
            SetupPrefab();
            SetupConfig();
            Debug.Log("[LAN] 联机玩家接入完成：NetworkIdentity/NetworkTransformUnreliable/NetworkPlayerDriver + BodyModel.NetworkAnimator（ClientToServer），配置已写入 " + ConfigPath);
        }

        private static void SetupPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                // 客户端权威移动：位置由本地玩家上报，服务器转发给其他端。
                // 注意 v96 的 syncDirection 在每个 NetworkBehaviour 上，NetworkIdentity 已无此字段。
                var identity = root.GetComponent<NetworkIdentity>();
                if (identity == null) identity = root.AddComponent<NetworkIdentity>();

                var transformSync = root.GetComponent<NetworkTransformUnreliable>();
                if (transformSync == null) transformSync = root.AddComponent<NetworkTransformUnreliable>();
                transformSync.syncDirection = SyncDirection.ClientToServer;
                transformSync.syncInterval = 0.05f; // LAN 20Hz，比默认 0.1 顺滑

                var driver = root.GetComponent<NetworkPlayerDriver>();
                if (driver == null) driver = root.AddComponent<NetworkPlayerDriver>();
                driver.syncDirection = SyncDirection.ClientToServer;

                var body = root.transform.Find("BodyModel");
                if (body != null)
                {
                    var animator = body.GetComponent<Animator>();
                    if (animator != null && body.GetComponent<NetworkAnimator>() == null)
                    {
                        var netAnimator = body.AddComponent<NetworkAnimator>();
                        netAnimator.animator = animator;
                        netAnimator.syncDirection = SyncDirection.ClientToServer;
                    }
                }
                else
                {
                    Debug.LogWarning("[LAN] prefab 里没找到 BodyModel 子物体，跳过 NetworkAnimator（动画不同步，仅位置同步）");
                }

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetupConfig()
        {
            if (!AssetDatabase.IsValidFolder(ConfigDir))
                AssetDatabase.CreateFolder("Assets/_Project/Net", "Resources");

            var config = AssetDatabase.LoadAssetAtPath<LanNetConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<LanNetConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            config.playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
        }
    }
}
