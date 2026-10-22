using UnityEngine;

namespace FallTower.Gameplay
{
    // 第一人称手模的本地可见性：手模挂在自己的相机下，只允许本人看到。
    // 远端玩家的实例必须隐藏手模——旁观者只应看到对方的完整人物模型，
    // 否则每台机器都会看到别的玩家脸前悬着一双手。
    public class FirstPersonArmsVisibility : MonoBehaviour
    {
        [SerializeField] private bool _isLocalPlayer = true; // 接入联机后由网络层按 IsLocalPlayer 写入

        private void Start()
        {
            var arms = transform.Find("CameraPivot/Main Camera/FPV_Arms");
            if (arms == null)
            {
                Debug.LogWarning($"[FirstPersonArmsVisibility] {name} 下未找到 FPV_Arms，跳过手模显隐");
                return;
            }
            arms.gameObject.SetActive(_isLocalPlayer);
            Debug.Log($"[FirstPersonArmsVisibility] {name}: 手模 {(_isLocalPlayer ? "保持显示(本机)" : "已隐藏(远端)")}");
        }
    }
}
