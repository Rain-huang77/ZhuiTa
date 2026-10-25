using Unity.Netcode;
using UnityEngine;

namespace FallTower.NetcodeSpike
{
    /// <summary>
    /// 联机选型 spike 专用：验证 NGO ILPP 代码生成与 RPC 消息管线。
    /// 通过判据：未 Spawn 前调 ServerRpc 应被生成的守卫拦截（计数不动并报错），
    /// Spawn 后 3 次 Ping 应得 ServerHits=3 / ClientHits=3。
    /// </summary>
    public class NetSpikeRpc : NetworkBehaviour
    {
        public int ServerHits;
        public int ClientHits;
        public int NvReadBack = -1;

        public NetworkVariable<int> TickCounter = new NetworkVariable<int>();

        [ServerRpc(RequireOwnership = false)]
        public void PingServerRpc()
        {
            ServerHits++;
            PongClientRpc();
        }

        [ClientRpc]
        private void PongClientRpc()
        {
            ClientHits++;
        }

        public void WriteNv(int v)
        {
            TickCounter.Value = v;
            NvReadBack = TickCounter.Value;
        }
    }
}
