using System;
using kcp2k;
using Mirror;
using UnityEngine;

namespace FallTower.Net
{
    // LAN 联机 NetworkManager 子类（2026-10-30 M0 接入验证）：
    // 只做连接生命周期日志 + 状态广播，不含玩法逻辑。
    // 后续里程碑在此类上扩展：M1 挂玩家 prefab、M3 服务器驱动换场景，不另起炉灶。
    public class LanNetworkManager : NetworkManager
    {
        // 状态广播：HUD 订阅显示；晚于事件创建的 HUD 读 LastStatus 补齐
        public static event Action<string> StatusChanged;
        public static string LastStatus { get; private set; } = "未联机";

        private static void Report(string message)
        {
            LastStatus = message;
            Debug.Log("[LAN] " + message);
            StatusChanged?.Invoke(message);
        }

        public override void OnStartServer()
        {
            string port = transport is KcpTransport kcp ? kcp.Port.ToString() : transport.name;
            Report($"开房成功，监听 :{port} ｜ 本机局域网 IP：{LanNetUtility.GetLocalIPv4()}（报给对方输入加入）");
        }

        public override void OnStartClient() => Report($"正在加入 {networkAddress} …");

        public override void OnServerConnect(NetworkConnectionToClient conn) =>
            Report($"玩家接入：{conn.address}（当前 {NetworkServer.connections.Count} 个对端）");

        public override void OnServerDisconnect(NetworkConnectionToClient conn)
        {
            base.OnServerDisconnect(conn);
            Report($"玩家离开：{conn.address}（剩余 {NetworkServer.connections.Count} 个对端）");
        }

        public override void OnServerReady(NetworkConnectionToClient conn)
        {
            base.OnServerReady(conn);
            Report($"玩家就绪：{conn.address}");
        }

        // 保留默认实现（autoCreatePlayer=false 时只 Ready 不生成玩家）
        public override void OnClientConnect()
        {
            base.OnClientConnect();
            Report("已连上主机，正在进入第一层…");
        }

        // M1.5：玩家在 F1 出生标记点落位。默认 Instantiate 用 prefab 原点，会悬空坠落。
        // 需在 AddPlayerForConnection 前摆好位姿，让出生快照直接带正确坐标（客户端权威 NT 不会再被原点覆盖）。
        public override void OnServerAddPlayer(NetworkConnectionToClient conn)
        {
            var spawn = GameObject.Find("Spawn_Default"); // Game 场景首次进入出生标记
            Vector3 pos = spawn != null ? spawn.transform.position : new Vector3(0f, 1.6f, 0f);
            Quaternion rot = spawn != null ? spawn.transform.rotation : Quaternion.identity;
            var player = Instantiate(playerPrefab, pos, rot);
            NetworkServer.AddPlayerForConnection(conn, player);
        }

        public override void OnClientDisconnect() => Report("与主机断开");

        public override void OnStopHost() => Report("房间已关闭");
        public override void OnStopServer() { }
        public override void OnStopClient() { }

        public override void OnServerError(NetworkConnectionToClient conn, TransportError error, string reason) =>
            Report($"服务器错误：{error} {reason}");
        public override void OnClientError(TransportError error, string reason) =>
            Report($"客户端错误：{error} {reason}");
    }

    // 本机局域网 IPv4 探测：UDP Connect 不发包，只让系统按真实路由选出口地址（局域网排障用）
    public static class LanNetUtility
    {
        public static string GetLocalIPv4()
        {
            try
            {
                using (var socket = new System.Net.Sockets.Socket(
                    System.Net.Sockets.AddressFamily.InterNetwork,
                    System.Net.Sockets.SocketType.Dgram,
                    System.Net.Sockets.ProtocolType.Udp))
                {
                    socket.Connect("223.5.5.5", 53); // 阿里公共 DNS：仅选路，无数据外发
                    if (socket.LocalEndPoint is System.Net.IPEndPoint ep)
                        return ep.Address.ToString();
                }
            }
            catch { /* 无网卡/离线环境降级 */ }
            return "127.0.0.1";
        }
    }
}
