using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.Gameplay
{
    public sealed class ExplorationCountdown : MonoBehaviour
    {
        private const float DefaultDurationSeconds = 300f;
        private const string ExplorationScene = "Room";
        private const string GameScene = "Game";
        private const string RoomSuffix = "_Room";
        private const string GameSuffix = "_Game";

        [Header("倒计时配置")]
        [SerializeField] private float _initialDurationSeconds = DefaultDurationSeconds;
        [SerializeField] private bool _startImmediately = true;
        [SerializeField] private Font _countdownFont;

        [Header("倒计时颜色阈值")]
        public float ColorChangeThresholdSeconds = 300f;
        public Color NormalColor = Color.white;
        public Color ThresholdColor = Color.red;
        [Min(0.01f)] public float CriticalBlinkFrequency = 2f;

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
                || string.Equals(sceneName, GameScene, StringComparison.OrdinalIgnoreCase)
                || sceneName.EndsWith(RoomSuffix, StringComparison.OrdinalIgnoreCase)
                || sceneName.EndsWith(GameSuffix, StringComparison.OrdinalIgnoreCase);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                _instance.ApplySceneSettings(this);
                Destroy(gameObject);
                return;
            }
            _instance = this;
            if (_countdownFont == null)
            {
                // Runtime-created scene instances need the same bundled font as the Boot instance.
                _countdownFont = Resources.Load<Font>("Fonts/ShinsyokuMincho-Regular");
            }
            DontDestroyOnLoad(gameObject);
            _remainingSeconds = Mathf.Max(0f, _initialDurationSeconds);
            _hasStarted = _startImmediately;
            _isPaused = !IsExplorationScene(SceneManager.GetActiveScene().name);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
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
            // 倒计时只在对局内探索场景显示：主菜单（Boot）和支线（SampleScene 系）不出现，开始游戏进入 Game/Room 后才出现
            if (!_hasStarted || !IsExplorationScene(SceneManager.GetActiveScene().name)) return;
            const string label = "塌陷倒計時";

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontSize = 24,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    font = _countdownFont
                };
            }
            else
            {
                _style.font = _countdownFont;
            }

            int totalSeconds = Mathf.CeilToInt(_remainingSeconds);
            bool isCritical = _remainingSeconds <= ColorChangeThresholdSeconds;
            if (isCritical)
            {
                float blink = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * CriticalBlinkFrequency * Mathf.PI * 2f);
                Color blinkColor = ThresholdColor;
                blinkColor.a *= Mathf.Lerp(0.35f, 1f, blink);
                _style.normal.textColor = blinkColor;
            }
            else
            {
                _style.normal.textColor = NormalColor;
            }
            string state = _isPaused ? " " : string.Empty;
            GUI.Label(new Rect(Screen.width * 0.5f - 320f, 24f, 640f, 40f),
                string.Format("{0} {1:00}:{2:00}{3}", label, totalSeconds / 60, totalSeconds % 60, state), _style);
        }

        private void ApplySceneSettings(ExplorationCountdown source)
        {
            if (source._countdownFont != null) _countdownFont = source._countdownFont;
            ColorChangeThresholdSeconds = Mathf.Max(0f, source.ColorChangeThresholdSeconds);
            NormalColor = source.NormalColor;
            ThresholdColor = source.ThresholdColor;
            CriticalBlinkFrequency = Mathf.Max(0.01f, source.CriticalBlinkFrequency);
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
