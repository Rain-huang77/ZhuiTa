using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 主菜单运镜：背景是 3D 监狱房间，点菜单按钮把摄像机平滑推到对应机位
    // （开始游戏→牢门、图鉴→书桌、设置→蜡烛烛台、退出游戏→床；成就不运镜，_achievementsView 留空），
    // 返回/关闭面板时回全景（View_Overview）。
    // 纯表现层，不含游戏逻辑（DEVELOPMENT §1）；以追加 onClick 监听接入，
    // 不修改 MainMenuPanel 既有代码（DEVELOPMENT §3 代码冻结）。
    // 机位是空物体标记（BootSceneRoot 的 MenuCameraRig 下：View_Overview/View_Door/View_Desk/
    // View_Candle/View_Bed），挪标记即可重新校准；2026-09-19 机位由作者手摆、Codely 逐个记录入标记。
    public class MenuCameraTour : MonoBehaviour
    {
        [SerializeField] private Camera _menuCamera;
        [SerializeField] private Transform _overviewView;
        [SerializeField] private Transform _startGameView;
        [SerializeField] private Transform _codexView;
        [SerializeField] private Transform _achievementsView;
        [SerializeField] private Transform _settingsView;
        [SerializeField] private Transform _exitView;
        [SerializeField] private Button _startGameButton;
        [SerializeField] private Button _codexButton;
        [SerializeField] private Button _achievementsButton;
        [SerializeField] private Button _settingsButton;
        [SerializeField] private Button _exitButton;
        [SerializeField] private Button _playBackButton;
        [SerializeField] private Button _settingsCloseButton;
        [SerializeField] private Button _exitNoButton;
        [SerializeField] private float _moveDuration = 1.2f;

        private Coroutine _moveRoutine;

        private void Awake()
        {
            _startGameButton.onClick.AddListener(() => MoveTo(_startGameView));
            _codexButton.onClick.AddListener(() => MoveTo(_codexView));
            _achievementsButton.onClick.AddListener(() => MoveTo(_achievementsView));
            _settingsButton.onClick.AddListener(() => MoveTo(_settingsView));
            _exitButton.onClick.AddListener(() => MoveTo(_exitView));
            _playBackButton.onClick.AddListener(() => MoveTo(_overviewView));
            _settingsCloseButton.onClick.AddListener(() => MoveTo(_overviewView));
            _exitNoButton.onClick.AddListener(() => MoveTo(_overviewView));
        }

        private void Start()
        {
            // 进菜单先对准全景机位：prefab 里相机的摆放不参与表现，以机位标记为准
            SnapTo(_overviewView);
        }

        private void MoveTo(Transform view)
        {
            if (view == null)
                return;
            if (_moveRoutine != null)
                StopCoroutine(_moveRoutine);
            _moveRoutine = StartCoroutine(MoveRoutine(view));
        }

        private void SnapTo(Transform view)
        {
            _menuCamera.transform.SetPositionAndRotation(view.position, view.rotation);
        }

        // 运镜：smoothstep 缓动位移 + 球面插值朝向；每帧钳制单帧推进量，
        // 编辑器卡顿/低帧率时不会把整段运镜一帧跳完（与组过渡动画同一约束）
        private IEnumerator MoveRoutine(Transform view)
        {
            var duration = Mathf.Max(0.05f, _moveDuration);
            var fromPos = _menuCamera.transform.position;
            var fromRot = _menuCamera.transform.rotation;
            var toPos = view.position;
            var toRot = view.rotation;

            for (float t = 0f; t < 1f; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f) / duration)
            {
                var e = SmoothStep(t);
                _menuCamera.transform.SetPositionAndRotation(
                    Vector3.Lerp(fromPos, toPos, e),
                    Quaternion.Slerp(fromRot, toRot, e));
                yield return null;
            }

            SnapTo(view);
            _moveRoutine = null;
        }

        private static float SmoothStep(float t) => t * t * (3f - 2f * t);
    }
}
