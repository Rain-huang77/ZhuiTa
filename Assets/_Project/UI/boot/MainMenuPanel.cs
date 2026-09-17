using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 主菜单：只做入口分发与界面表现，不含任何游戏规则判定（DEVELOPMENT §1 UI 约束）。
    public class MainMenuPanel : MonoBehaviour
    {
        [SerializeField] private Button _startGameButton;
        [SerializeField] private Button _playTogetherButton;
        [SerializeField] private Button _settingsButton;
        [SerializeField] private Button _exitGameButton;
        [SerializeField] private SettingsPanel _settingsPanelPrefab;
        [SerializeField] private TMP_Text _toastText;

        private SettingsPanel _settingsPanel;
        private Coroutine _toastRoutine;

        private void Awake()
        {
            _startGameButton.onClick.AddListener(OnStartGameClicked);
            _playTogetherButton.onClick.AddListener(OnPlayTogetherClicked);
            _settingsButton.onClick.AddListener(OnSettingsClicked);
            _exitGameButton.onClick.AddListener(OnExitGameClicked);
        }

        private void OnStartGameClicked()
        {
            // TODO(AI): Game 场景与对局流程就绪后接入场景加载
            Debug.Log("[MainMenu] 开始游戏：对局流程尚未接入");
            ShowToast("对局流程开发中，敬请期待");
        }

        private void OnPlayTogetherClicked()
        {
            // TODO(AI): NGO + UOS Sync-Relay 联机大厅就绪后接入（W1-2 里程碑）
            Debug.Log("[MainMenu] 一起玩：联机大厅尚未接入");
            ShowToast("联机大厅开发中，敬请期待");
        }

        private void OnSettingsClicked()
        {
            if (_settingsPanel == null)
                _settingsPanel = Instantiate(_settingsPanelPrefab, transform);
            _settingsPanel.Open();
        }

        private void OnExitGameClicked()
        {
            // 编辑器内等效于退出 Play Mode，构建后退出进程
            Application.Quit();
        }

        // 桩功能的占位反馈：保证任何有效点击都有可见响应，消除"点了没反应"的歧义
        private void ShowToast(string message)
        {
            if (_toastRoutine != null)
                StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(ToastRoutine(message));
        }

        private IEnumerator ToastRoutine(string message)
        {
            _toastText.text = message;
            _toastText.gameObject.SetActive(true);
            yield return new WaitForSeconds(2.5f);
            _toastText.gameObject.SetActive(false);
            _toastRoutine = null;
        }
    }
}
