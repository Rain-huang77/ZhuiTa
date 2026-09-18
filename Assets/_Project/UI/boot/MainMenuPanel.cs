using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 主菜单：只做入口分发与界面表现，不含任何游戏规则判定（DEVELOPMENT §1 UI 约束）。
    // 布局与视觉还原自 falltower-ui 参考稿：牢房背景 + 左侧文字菜单栏。
    public class MainMenuPanel : MonoBehaviour
    {
        [SerializeField] private Button _startGameButton;
        [SerializeField] private Button _codexButton;
        [SerializeField] private Button _achievementsButton;
        [SerializeField] private Button _settingsButton;
        [SerializeField] private Button _exitButton;
        [SerializeField] private CanvasGroup _mainMenuGroup;
        [SerializeField] private CanvasGroup _playSubMenuGroup;
        [SerializeField] private float _groupSlideDuration = 0.5f;
        [SerializeField] private float _groupSlideDistance = 300f;
        [SerializeField] private Button _createRoomButton;
        [SerializeField] private Button _joinRoomButton;
        [SerializeField] private Button _playBackButton;
        [SerializeField] private SettingsPanel _settingsPanel;
        [SerializeField] private TMP_Text _toastText;
        [SerializeField] private GameObject _toastRoot;
        [SerializeField] private GameObject _exitModal;
        [SerializeField] private Button _exitYesButton;
        [SerializeField] private Button _exitNoButton;
        [SerializeField] private CanvasGroup _createRoomGroup;
        [SerializeField] private TMP_InputField _createRoomCodeInput;
        [SerializeField] private TMP_InputField _createRoomNameInput;
        [SerializeField] private TMP_InputField _createRoomPasswordInput;
        [SerializeField] private Button _createRoomBackButton;
        [SerializeField] private Button _startMatchButton;
        [SerializeField] private CanvasGroup _joinRoomGroup;
        [SerializeField] private TMP_InputField _joinRoomCodeInput;
        [SerializeField] private TMP_InputField _joinRoomNameInput;
        [SerializeField] private Button _joinRoomBackButton;
        [SerializeField] private Button _joinConfirmButton;

        private Coroutine _toastRoutine;
        private Coroutine _groupTransition;

        private void Awake()
        {
            _startGameButton.onClick.AddListener(OnStartGameClicked);
            _codexButton.onClick.AddListener(OnCodexClicked);
            _achievementsButton.onClick.AddListener(OnAchievementsClicked);
            _settingsButton.onClick.AddListener(OnSettingsClicked);
            _exitButton.onClick.AddListener(OnExitClicked);
            _createRoomButton.onClick.AddListener(OnCreateRoomClicked);
            _joinRoomButton.onClick.AddListener(OnJoinRoomClicked);
            _playBackButton.onClick.AddListener(OnPlayBackClicked);
            _playSubMenuGroup.gameObject.SetActive(false);
            _exitYesButton.onClick.AddListener(OnExitConfirmed);
            _exitNoButton.onClick.AddListener(OnExitCancelled);
            _exitModal.SetActive(false);
            _createRoomBackButton.onClick.AddListener(OnCreateRoomBackClicked);
            _startMatchButton.onClick.AddListener(OnStartMatchClicked);
            _joinRoomBackButton.onClick.AddListener(OnJoinRoomBackClicked);
            _joinConfirmButton.onClick.AddListener(OnJoinConfirmClicked);
            _createRoomGroup.gameObject.SetActive(false);
            _joinRoomGroup.gameObject.SetActive(false);
        }

        private void OnStartGameClicked()
        {
            // 房间选择：同场景组淡出/淡入切换，不加载新场景；对局流程待 NGO（W1-2）接入
            StartGroupTransition(_playSubMenuGroup, _mainMenuGroup);
        }

        private void OnCreateRoomClicked()
        {
            // 建房前预填一个随机房间码（可改可分享）；真实建房与广播待 NGO（W1-2）接入
            _createRoomCodeInput.text = GenerateRoomCode();
            StartGroupTransition(_createRoomGroup, _playSubMenuGroup);
        }

        private void OnJoinRoomClicked()
        {
            StartGroupTransition(_joinRoomGroup, _playSubMenuGroup);
        }

        private void OnCreateRoomBackClicked()
        {
            StartGroupTransition(_playSubMenuGroup, _createRoomGroup);
        }

        private void OnJoinRoomBackClicked()
        {
            StartGroupTransition(_playSubMenuGroup, _joinRoomGroup);
        }

        private void OnStartMatchClicked()
        {
            // TODO(AI): NGO 主机开局（W1-2 联机里程碑接入）
            Debug.Log("[MainMenu] 开始对局：联机对局尚未接入");
            ShowToast("开始对局开发中，敬请期待");
        }

        private void OnJoinConfirmClicked()
        {
            if (string.IsNullOrWhiteSpace(_joinRoomCodeInput.text))
            {
                ShowToast("请输入房间码");
                return;
            }
            // TODO(AI): NGO 客户端连接目标房间（W1-2 联机里程碑接入）
            Debug.Log("[MainMenu] 加入房间：联机功能尚未接入");
            ShowToast("加入房间开发中，敬请期待");
        }

        // 6 位房间码：剔除易混淆字符（0/O、1/I），仅用于本地展示，正式分配由服务器决定
        private static string GenerateRoomCode()
        {
            const string chars = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
            var code = new char[6];
            for (var i = 0; i < code.Length; i++)
                code[i] = chars[Random.Range(0, chars.Length)];
            return new string(code);
        }

        private void OnPlayBackClicked()
        {
            StartGroupTransition(_mainMenuGroup, _playSubMenuGroup);
        }

        // 组切换过渡：旧组平滑淡出后隐藏，新组平滑淡入；过渡期间两组均不可交互
        private void StartGroupTransition(CanvasGroup showGroup, CanvasGroup hideGroup)
        {
            if (_groupTransition != null)
                StopCoroutine(_groupTransition);
            _groupTransition = StartCoroutine(GroupTransitionRoutine(showGroup, hideGroup));
        }

        // 组切换过渡：旧组向左滑出的同时渐隐消失，新组自右侧滑入并渐显（同步交叉、无硬切）；
        // smoothstep 缓动 + 钳制单帧推进量，编辑器卡顿/低帧率时不会把整段动画一帧跳完
        private IEnumerator GroupTransitionRoutine(CanvasGroup showGroup, CanvasGroup hideGroup)
        {
            var duration = Mathf.Max(0.05f, _groupSlideDuration);
            var step = Mathf.Min(Time.unscaledDeltaTime, 0.05f) / duration;
            var hideRect = (RectTransform)hideGroup.transform;
            var showRect = (RectTransform)showGroup.transform;
            var drift = new Vector2(_groupSlideDistance, 0f);

            hideGroup.interactable = false;
            hideGroup.blocksRaycasts = false;
            showGroup.gameObject.SetActive(true);
            showGroup.interactable = false;
            showGroup.blocksRaycasts = false;

            for (float t = 0f; t < 1f; t += step)
            {
                var e = SmoothStep(t);
                hideRect.anchoredPosition = Vector2.Lerp(Vector2.zero, -drift, e);
                hideGroup.alpha = 1f - e;
                showRect.anchoredPosition = Vector2.Lerp(drift, Vector2.zero, e);
                showGroup.alpha = e;
                yield return null;
            }

            hideRect.anchoredPosition = Vector2.zero;
            hideGroup.alpha = 0f;
            hideGroup.gameObject.SetActive(false);
            showRect.anchoredPosition = Vector2.zero;
            showGroup.alpha = 1f;
            showGroup.interactable = true;
            showGroup.blocksRaycasts = true;
            _groupTransition = null;
        }

        private static float SmoothStep(float t) => t * t * (3f - 2f * t);

        private void OnCodexClicked()
        {
            // TODO(AI): 图鉴二级页（人物/武器/道具/敌人）——数据表就绪后接入
            Debug.Log("[MainMenu] 图鉴：尚未接入");
            ShowToast("图鉴开发中，敬请期待");
        }

        private void OnAchievementsClicked()
        {
            // TODO(AI): 成就二级页（平常/罕见/奇观/震古烁今）——成就系统就绪后接入
            Debug.Log("[MainMenu] 成就：尚未接入");
            ShowToast("成就系统开发中，敬请期待");
        }

        private void OnSettingsClicked()
        {
            _settingsPanel.Open();
        }

        private void OnExitClicked()
        {
            _exitModal.SetActive(true);
        }

        private void OnExitConfirmed()
        {
            // 编辑器内等效于退出 Play Mode，构建后退出进程
            Application.Quit();
        }

        private void OnExitCancelled()
        {
            _exitModal.SetActive(false);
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
            _toastRoot.SetActive(true);
            yield return new WaitForSeconds(2.5f);
            _toastRoot.SetActive(false);
            _toastRoutine = null;
        }
    }
}
