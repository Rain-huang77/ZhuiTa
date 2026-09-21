using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 设置子菜单：点主菜单"设置"不再弹窗，改为与"开始游戏"一致的组内按钮列表
    //（音量调节已实现：点击后滑块自"音量调节"行右侧滑出——与文字组过渡同款动画，
    //  再次点击滑回；拖动实时调 AudioListener.volume 并 PlayerPrefs 持久化；
    //  返回主菜单时滑块随行滑回。画质设置/操作说明仍为桩）。
    // 纯表现层（DEVELOPMENT §1）。
    // 不修改 MainMenuPanel 既有代码（DEVELOPMENT §3 代码冻结）：
    // 本组件挂在常激活的主菜单根上（挂隐藏组上收不到 Awake/Start），
    // 设置按钮监听必须在 Start 注册——保证排在 MainMenuPanel.Awake 的 OnSettingsClicked 之后，
    // 才能在同一次点击调用链内把刚 Open 的弹窗压回隐藏态，渲染前完成、无闪烁。
    // 原音量滑条随弹窗停用，二级页待存档系统就绪后接入。
    public class MenuSettingsSubMenu : MonoBehaviour
    {
        [SerializeField] private Button _settingsButton;
        [SerializeField] private GameObject _settingsPanelRoot;
        [SerializeField] private CanvasGroup _group;
        [SerializeField] private CanvasGroup _mainMenuGroup;
        [SerializeField] private Button _volumeButton;
        [SerializeField] private Button _qualityButton;
        [SerializeField] private Button _controlsButton;
        [SerializeField] private Button _backButton;
        [SerializeField] private GameObject _volumeSliderRoot;
        [SerializeField] private Slider _volumeSlider;
        [SerializeField] private TMP_Text _toastText;
        [SerializeField] private GameObject _toastRoot;
        [SerializeField] private float _groupSlideDuration = 0.5f;
        [SerializeField] private float _groupSlideDistance = 300f;

        private const string VolumePrefKey = "MasterVolume";

        private Coroutine _toastRoutine;
        private Coroutine _groupTransition;
        private Coroutine _sliderRoutine;
        private Vector2 _sliderHomePos;
        private bool _volumeSliderShown;

        private void Awake()
        {
            _group.gameObject.SetActive(false);
            _volumeButton.onClick.AddListener(OnVolumeClicked);
            _qualityButton.onClick.AddListener(OnQualityClicked);
            _controlsButton.onClick.AddListener(OnControlsClicked);
            _backButton.onClick.AddListener(OnBackClicked);
            _volumeSliderRoot.SetActive(false);
            // 记录滑块停靠位（音量调节行右侧），初始停在再右偏移处，首次滑出才有位移
            _sliderHomePos = ((RectTransform)_volumeSliderRoot.transform).anchoredPosition;
            _volumeSliderRoot.GetComponent<CanvasGroup>().alpha = 0f;
            ((RectTransform)_volumeSliderRoot.transform).anchoredPosition = _sliderHomePos + new Vector2(_groupSlideDistance, 0f);
            _volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
            // 恢复上次保存的音量（赋值会触发 OnVolumeChanged，同步应用到 AudioListener）
            _volumeSlider.value = PlayerPrefs.GetFloat(VolumePrefKey, 1f);
        }

        private void Start()
        {
            _settingsButton.onClick.AddListener(OnSettingsClicked);
        }

        private void OnSettingsClicked()
        {
            // 撤销同一次点击里 MainMenuPanel.OnSettingsClicked 刚做的 Open()
            _settingsPanelRoot.SetActive(false);
            // 旧面板 OnEnable 会用它自己滑条的位置覆盖 AudioListener.volume（冻结代码不可改），
            // 这里以新滑块当前值压回，防止"再点设置音量被重置"
            AudioListener.volume = _volumeSlider.value;
            StartGroupTransition(_group, _mainMenuGroup);
        }

        private void OnBackClicked()
        {
            // 滑块若展开则先滑回（与组过渡并行），再过渡回主菜单
            if (_volumeSliderShown || _sliderRoutine != null)
                PlaySliderRoutine(show: false);
            StartGroupTransition(_mainMenuGroup, _group);
        }

        private void OnVolumeClicked()
        {
            // 点击"音量调节"：滑块自该行右侧滑出；再次点击滑回
            PlaySliderRoutine(!_volumeSliderShown);
        }

        private void OnVolumeChanged(float value)
        {
            // 全局音量（AudioListener.volume 覆盖 BGM 与后续所有 SFX）+ 本地持久化
            AudioListener.volume = value;
            PlayerPrefs.SetFloat(VolumePrefKey, value);
            // 立即写盘：编辑器停止 Play 不会自动落盘，否则重启后恢复的是注册表旧值
            PlayerPrefs.Save();
        }

        // 滑块滑出/滑回：从当前位置向目标位平移+渐变（与文字组过渡同款参数与缓动）
        private void PlaySliderRoutine(bool show)
        {
            if (_sliderRoutine != null)
                StopCoroutine(_sliderRoutine);
            _volumeSliderShown = show;
            _sliderRoutine = StartCoroutine(SliderRoutine(show));
        }

        // 与 GroupTransitionRoutine 同模式：smoothstep 缓动 + 钳制单帧推进量，卡顿/低帧率不跳帧
        private IEnumerator SliderRoutine(bool show)
        {
            var duration = Mathf.Max(0.05f, _groupSlideDuration);
            var cg = _volumeSliderRoot.GetComponent<CanvasGroup>();
            var rt = (RectTransform)_volumeSliderRoot.transform;
            var toPos = show ? _sliderHomePos : _sliderHomePos + new Vector2(_groupSlideDistance, 0f);
            var fromPos = rt.anchoredPosition;
            var fromA = cg.alpha;
            var toA = show ? 1f : 0f;

            _volumeSliderRoot.SetActive(true);
            cg.interactable = false;
            cg.blocksRaycasts = false;

            for (float t = 0f; t < 1f; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f) / duration)
            {
                var e = SmoothStep(t);
                rt.anchoredPosition = Vector2.Lerp(fromPos, toPos, e);
                cg.alpha = Mathf.Lerp(fromA, toA, e);
                yield return null;
            }

            rt.anchoredPosition = toPos;
            cg.alpha = toA;
            if (show)
            {
                cg.interactable = true;
                cg.blocksRaycasts = true;
            }
            else
            {
                _volumeSliderRoot.SetActive(false);
            }
            _sliderRoutine = null;
        }

        private void OnQualityClicked()
        {
            // TODO(AI): 画质设置二级页（URP 切换完成后接入）
            ShowToast("画质设置开发中，敬请期待");
        }

        private void OnControlsClicked()
        {
            // TODO(AI): 操作说明页（键位表就绪后接入）
            ShowToast("操作说明开发中，敬请期待");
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

        // 桩功能占位反馈：与 MainMenuPanel.ShowToast 同模式，Toast 物体共用同一个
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
