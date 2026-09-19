using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 退出子菜单：点主菜单"退出游戏"不再弹确认弹窗，改为与"开始游戏/设置"一致的组内按钮列表
    // （确认退出→退出程序；返回→回主菜单）。纯表现层（DEVELOPMENT §1）。
    // 不修改 MainMenuPanel 既有代码（DEVELOPMENT §3 代码冻结）：
    // 本组件挂在常激活的主菜单根上（挂隐藏组上收不到 Awake/Start），
    // 退出按钮监听必须在 Start 注册——保证排在 MainMenuPanel.Awake 的 OnExitClicked
    // （SetActive(true) 弹窗）之后，才能在同一次点击调用链内把弹窗压回隐藏态，渲染前完成、无闪烁
    //（与 MenuSettingsSubMenu 压掉 SettingsPanel 的模式完全一致）。
    public class MenuExitSubMenu : MonoBehaviour
    {
        [SerializeField] private Button _exitButton;
        [SerializeField] private GameObject _exitModalRoot;
        [SerializeField] private CanvasGroup _group;
        [SerializeField] private CanvasGroup _mainMenuGroup;
        [SerializeField] private Button _confirmQuitButton;
        [SerializeField] private Button _backButton;
        [SerializeField] private float _groupSlideDuration = 0.5f;
        [SerializeField] private float _groupSlideDistance = 300f;

        private Coroutine _groupTransition;

        private void Awake()
        {
            _group.gameObject.SetActive(false);
            _confirmQuitButton.onClick.AddListener(OnConfirmQuitClicked);
            _backButton.onClick.AddListener(OnBackClicked);
        }

        private void Start()
        {
            _exitButton.onClick.AddListener(OnExitClicked);
        }

        private void OnExitClicked()
        {
            // 撤销同一次点击里 MainMenuPanel.OnExitClicked 刚做的 SetActive(true)
            _exitModalRoot.SetActive(false);
            StartGroupTransition(_group, _mainMenuGroup);
        }

        private void OnBackClicked()
        {
            StartGroupTransition(_mainMenuGroup, _group);
        }

        private void OnConfirmQuitClicked()
        {
            // 编辑器内等效于退出 Play Mode，构建后退出进程（与 MainMenuPanel.OnExitConfirmed 同语义）
            Application.Quit();
        }

        // 组切换过渡：MainMenuPanel.GroupTransitionRoutine 是 private 无法复用，
        // 按其同一模式实现（smoothstep 缓动 + 钳制单帧推进量，卡顿/低帧率不跳帧）
        private void StartGroupTransition(CanvasGroup showGroup, CanvasGroup hideGroup)
        {
            if (_groupTransition != null)
                StopCoroutine(_groupTransition);
            _groupTransition = StartCoroutine(GroupTransitionRoutine(showGroup, hideGroup));
        }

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
    }
}
