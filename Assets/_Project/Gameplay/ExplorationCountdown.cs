using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.Gameplay
{
    // 塔顶至塔底共用的探索倒计时。大厅仍显示但暂停；Room/Floor*_Room 才继续流逝。
    // 根物体运行时保留在 Hierarchy 第一层，方便 Play Mode 直接查看与修改 Inspector 数值。
    public sealed class ExplorationCountdown : MonoBehaviour
    {
        private const float DefaultDurationSeconds = 300f;
        private const string ExplorationScene = "Room";
        private const string RoomSuffix = "_Room";

        [Header("倒计时配置")]
        [SerializeField] private float _initialDurationSeconds = DefaultDurationSeconds;
        [SerializeField] private bool _startImmediately = true;

        private float _remainingSeconds;
        private bool _isPaused;
        private bool _hasStarted;
        private GUIStyle _style;
        private static ExplorationCountdown _instance;

        public static event Action<float> Changed;
        public static event Action Expired;
        public static ExplorationCountdown Instance => _instance;
        public float InitialDurationSeconds { get => _initialDurationSeconds; set => _initialDurationSeconds = Mathf.Max(0f, value); }
        public float RemainingSeconds => _remainingSeconds;
        public bool IsPaused => _isPaused;
        public bool HasExpired => _hasStarted && _remainingSeconds <= 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureInstance();
            _instance._isPaused = !IsExplorationScene(scene.name);
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;
            var root = new GameObject("ExplorationCountdown");
            _instance = root.AddComponent<ExplorationCountdown>();
            DontDestroyOnLoad(root);
        }

        private static bool IsExplorationScene(string sceneName)
        {
            return string.Equals(sceneName, ExplorationScene, StringComparison.OrdinalIgnoreCase)
                || sceneName.EndsWith(RoomSuffix, StringComparison.OrdinalIgnoreCase);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            _remainingSeconds = Mathf.Max(0f, _initialDurationSeconds);
            _hasStarted = _startImmediately;
            _isPaused = !IsExplorationScene(SceneManager.GetActiveScene().name);
        }

        private void Update()
        {
            if (!_hasStarted || _isPaused || _remainingSeconds <= 0f) return;
            _remainingSeconds = Mathf.Max(0f, _remainingSeconds - Time.unscaledDeltaTime);
            Changed?.Invoke(_remainingSeconds);
            if (_remainingSeconds <= 0f) Expired?.Invoke();
        }

        private void OnGUI()
        {
            if (!_hasStarted) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontSize = 24,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Clip
                };
            }
            int totalSeconds = Mathf.CeilToInt(_remainingSeconds);
            _style.normal.textColor = _remainingSeconds <= 30f ? new Color(1f, 0.35f, 0.25f) : Color.white;
            string state = _isPaused ? "（暂停）" : string.Empty;
            GUI.Label(new Rect(Screen.width * 0.5f - 320f, 24f, 640f, 40f),
                string.Format("探索剩余 {0:00}:{1:00}{2}", totalSeconds / 60, totalSeconds % 60, state), _style);
        }

        public void StartCountdown(float initialDurationSeconds = -1f)
        {
            if (initialDurationSeconds >= 0f) InitialDurationSeconds = initialDurationSeconds;
            _remainingSeconds = _initialDurationSeconds;
            _hasStarted = true;
            Changed?.Invoke(_remainingSeconds);
        }

        public void PauseCountdown() => _isPaused = true;
        public void ResumeCountdown() => _isPaused = false;

        public void AddSeconds(float seconds)
        {
            _remainingSeconds = Mathf.Max(0f, _remainingSeconds + seconds);
            Changed?.Invoke(_remainingSeconds);
        }
    }
}
