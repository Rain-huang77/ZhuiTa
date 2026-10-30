using UnityEngine;

namespace FallTower.Net
{
    // 联机运行时配置（M1，2026-10-30）：由 Editor 菜单「FallTower/接入联机玩家」写入 Resources，
    // 运行时 LanNetBootstrap 读取。走资产桥是因为 NetworkManager 是运行时自建的，
    // 代码里无法直接序列化引用项目 prefab（团结 meta guid 加密，更不能手写 YAML）。
    public class LanNetConfig : ScriptableObject
    {
        public GameObject playerPrefab;
    }
}
