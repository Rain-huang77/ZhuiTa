using System.Collections;
using Mirror;
using FallTower.Gameplay;
using FallTower.Inventory;
using UnityEngine;

namespace FallTower.Net
{
    // 玩家联机驱动（M1，2026-10-30）：按 isLocalPlayer 分流。
    // 远端实例关闭本地专属组件（第一人称控制/相机/音频监听/热键栏），只留 BodyModel 渲染 +
    // NetworkTransform 同步；输入冻结沿用项目既有契约（FPC.enabled=false，Jump/Crouch/Sprint 自带守卫）。
    // 已知 M1 局限：远端动画由 NetworkAnimator 复制本地动画参数；双方出生点重合需走位分开；
    // 背包/数值的静态注册仍是单机假设（M2/M4 处理）。
    public class NetworkPlayerDriver : NetworkBehaviour
    {
        public override void OnStartClient()
        {
            if (isLocalPlayer)
            {
                StartCoroutine(CleanupGhostPlayers());
                var cam = GetComponentInChildren<Camera>(true);
                if (cam != null) cam.depth = 10f;
            }
            else
            {
                DisableLocalOnly();
            }
        }

        // SceneFlow 的单机逻辑在进 Game 场景时仍会本地 Instantiate 一份玩家（ prefab 现已带
        // NetworkIdentity，但它 netId=0 未入网）——出现双相机/双输入。联机会话里把这种幽灵
        // 清掉，只留网络生成的玩家。趁幽灵 Start 未跑就销毁，避免其背包组件写跨局静态。
        private IEnumerator CleanupGhostPlayers()
        {
            for (int i = 0; i < 12; i++)
            {
                foreach (var fpc in FindObjectsOfType<FirstPersonController>())
                {
                    var id = fpc.GetComponent<NetworkIdentity>();
                    if (id == null || id.netId == 0)
                        Destroy(fpc.gameObject);
                }
                yield return new WaitForSeconds(0.25f);
            }
        }

        private void DisableLocalOnly()
        {
            foreach (var fpc in GetComponentsInChildren<FirstPersonController>(true)) fpc.enabled = false;
            foreach (var cam in GetComponentsInChildren<Camera>(true)) cam.enabled = false;
            foreach (var listener in GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var hud in GetComponentsInChildren<HotbarHUD>(true)) hud.enabled = false;
            Debug.Log($"[LAN] 远端玩家已就位 netId={netId}：输入/相机/热键栏已关闭，仅同步表现");
        }
    }
}
