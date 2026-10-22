using UnityEngine;

namespace FallTower.Gameplay
{
    // 做法 C：把头部对象放到第一人称相机看不见的图层。
    // 只对本地玩家生效 —— 远端玩家的头必须保持可见，否则联机时全场都是无头骑士。
    // 与做法 B 的区别：不缩放骨骼，因此阴影、镜子、其他视角看到的头都是完整的。
    public class FirstPersonHeadLayer : MonoBehaviour
    {
        [SerializeField] private string _hiddenLayerName = "LocalHead";
        [SerializeField] private string _visibleLayerName = "Default";
        [SerializeField] private Transform _headRoot;   // 头部 SkinnedMeshRenderer 所在节点
        [SerializeField] private bool _isLocalPlayer = true; // 接入联机后由网络层按 IsLocalPlayer 写入

        private void Start()
        {
            int hidden = LayerMask.NameToLayer(_hiddenLayerName);
            if (hidden < 0)
            {
                Debug.LogError($"[FirstPersonHeadLayer] 图层 {_hiddenLayerName} 不存在");
                return;
            }
            int visible = LayerMask.NameToLayer(_visibleLayerName);
            SetLayerRecursive(_headRoot != null ? _headRoot : transform,
                              IsLocalPlayer() ? hidden : visible);
        }

        private static void SetLayerRecursive(Transform t, int layer)
        {
            if (t == null) return;
            t.gameObject.layer = layer;
            foreach (Transform c in t) SetLayerRecursive(c, layer);
        }

        private bool IsLocalPlayer()
        {
            // 接入联机后由网络层写入 _isLocalPlayer（Mirror / Netcode for GameObjects / Photon）
            // 未接入联机时保持默认 true
            return _isLocalPlayer;
        }
    }
}
