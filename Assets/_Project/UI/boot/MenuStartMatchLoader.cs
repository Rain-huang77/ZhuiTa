using System.Reflection;
using FallTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 开始对局→进入 Game 场景：NGO 联机开局（W1-2 里程碑）前的本地占位链路。
    // 既有代码冻结（DEVELOPMENT §3）：MainMenuPanel.OnStartMatchClicked 的"开发中"Toast 与本监听同帧并存
    // （提示一闪即被场景切换接管，无害）；按 MenuCameraTour 同款"追加 onClick"模式接入，不改任何既有文件。
    public class MenuStartMatchLoader : MonoBehaviour
    {
        [SerializeField] private Button _startMatchButton;
        [SerializeField] private string _targetScene = "Game";

        private void Awake()
        {
            if (_startMatchButton == null) return;
            _startMatchButton.onClick.AddListener(OnStartMatchClicked);
        }

        private void OnStartMatchClicked()
        {
            // 新对局从默认出生点开始：清掉上一局经门离开时留下的门 ID（SceneTransition 私有 setter，
            // 冻结类不可改，反射复位；不清会导致菜单开局被 SceneFlow 摆到上次的门边出生点）
            typeof(SceneTransition)
                .GetProperty("LastDoorId", BindingFlags.Static | BindingFlags.NonPublic)
                ?.SetValue(null, string.Empty);
            // 与 SceneDoor 同一场景流通路：doorId 留空 → SceneFlow 落到默认出生点
            SceneTransition.LeaveThrough(_targetScene, "");
        }
    }
}
