using TMPro;
using System;
using UnityEngine;

namespace FallTower.Gameplay
{
    /// <summary>
    /// 场景内 UI 汇总入口。把过渡、倒计时和已有背包/暂停 Canvas 拖到这里，
    /// 方便在 Hierarchy 中逐场景调试；不负责创建业务 UI。
    /// </summary>
    public sealed class TowerSceneUI : MonoBehaviour
    {
        [Header("Scene UI references")]
        public TowerTransitionUI transitionUI;
        public ExplorationCountdown countdown;
        public GameObject pauseUI;
        public GameObject inventoryUI;

        [Header("Room label")]
        public TMP_Text roomLabel;
        [TextArea] public string roomLabelText;

        private void Awake()
        {
            if (transitionUI == null) transitionUI = FindObjectOfType<TowerTransitionUI>();
            if (countdown == null) countdown = FindObjectOfType<ExplorationCountdown>();
            if (roomLabel != null && !string.IsNullOrEmpty(roomLabelText)) roomLabel.text = roomLabelText;
        }
    }
}
