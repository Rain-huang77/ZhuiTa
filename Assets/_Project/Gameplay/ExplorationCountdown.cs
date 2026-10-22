using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FallTower.Gameplay
{
    public sealed class ExplorationCountdown : MonoBehaviour
    {
        private const float DefaultDurationSeconds = 300f;
        private const string ExplorationScene = "Room";
        private const string RoomSuffix = "_Room";

        [Header("倒计时配置")]
        [SerializeField] private float _initialDurationSeconds = DefaultDurationSeconds;
        [SerializeField] private bool _startImmediately = true;
        [SerializeField] private Font _countdownFont;

        [Header("TMP 显示（可在 Hierarchy 中绑定）")]
        public TMP_Text CountdownText;
        public TMP_FontAsset CountdownTMPFont;
        [Tooltip("暂停场景（Boot/大厅）是否显示倒计时；取消勾选可隐藏，不影响暂停状态。")]
        public bool ShowWhenPaused = true;
        [Tooltip("Boot 主菜单是否显示倒计时；默认关闭。")]
        public bool ShowInBoot = false;
        [Tooltip("人物选择大厅（Lobby）是否显示倒计时；默认关闭。")]
        public bool ShowInLobby = false;

        [Header("倒计时颜色阈值")]
        public float ColorChangeThresholdSeconds = 30f;
        public Color NormalColor = Color.white;
        public Color ThresholdColor = Color.red;
        [Min(0.01f)] public float CriticalBlinkFrequency = 2f;
        [Min(1f)] public float CountdownFontSize = 28f;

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
            if (IsExplorationScene(scene.name)) _instance.ResumeCountdown();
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
                _instance.ApplySceneSettings(this);
                // Scene instances only provide Inspector configuration. The persistent
                // instance is the sole timer/drawing owner.
                // 只销毁组件本身：宿主 SceneUIRoot 还挂着房间标签与下一层 Door_NextLevel，
                // 整物销毁会把它们一并删掉；顺带把本场景 CountdownLabel 接给常驻实例，
                // 运行时 TMP 显示路径才有文本引用（EnsureSceneWidgets 仅在编辑期绑定）。
                var label = transform.Find("CountdownCanvas/CountdownLabel");
                if (label != null) _instance.CountdownText = label.GetComponent<TMP_Text>();
                enabled = false;
                Destroy(this);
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
            // 【Job4】会话沙漏接管：SessionFlow.Running 时旧场景级倒计时整体休眠
            //（不画、不走秒、不触发 Expired）——沙漏系统是唯一时钟源，避免双表并行。
            if (SessionFlow.Running)
            {
                if (CountdownText != null) CountdownText.gameObject.SetActive(false);
                return;
            }
            if (!_hasStarted || (!ShowInCurrentScene() && CountdownText == null)) return;
            if (!_isPaused && _remainingSeconds > 0f)
            {
                _remainingSeconds = Mathf.Max(0f, _remainingSeconds - Time.unscaledDeltaTime);
                Changed?.Invoke(_remainingSeconds);
                if (_remainingSeconds <= 0f) Expired?.Invoke();
            }
            RefreshTMPText();
        }

        private void OnGUI()
        {
            if (SessionFlow.Running) return; // 【Job4】会话沙漏接管期间旧倒计时不再绘制
            if (CountdownText != null || HasSceneCountdownText()) return;
            if (!_hasStarted || !ShowInCurrentScene()) return;
            const string label = "塌陷倒計時";

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontSize = Mathf.RoundToInt(CountdownFontSize),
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

        private static bool HasSceneCountdownText()
        {
            var scene = SceneManager.GetActiveScene();
            foreach (var text in Resources.FindObjectsOfTypeAll<TMP_Text>())
            {
                if (text != null && text.gameObject.scene == scene &&
                    text.gameObject.name == "CountdownLabel") return true;
            }
            return false;
        }

        private void RefreshTMPText()
        {
            if (CountdownText == null) return;
            if (CountdownTMPFont != null) CountdownText.font = CountdownTMPFont;
            int totalSeconds = Mathf.CeilToInt(_remainingSeconds);
            CountdownText.text = string.Format("塌陷倒計時 {0:00}:{1:00}", totalSeconds / 60, totalSeconds % 60);
            CountdownText.fontSize = CountdownFontSize;
            bool isCritical = _remainingSeconds <= ColorChangeThresholdSeconds;
            Color color = isCritical ? ThresholdColor : NormalColor;
            if (isCritical)
            {
                float blink = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * CriticalBlinkFrequency * Mathf.PI * 2f);
                color.a *= Mathf.Lerp(0.35f, 1f, blink);
            }
            CountdownText.color = color;
            CountdownText.gameObject.SetActive(_hasStarted && ShowInCurrentScene());
        }

        private bool ShowInCurrentScene()
        {
            string sceneName = SceneManager.GetActiveScene().name;
            if (string.Equals(sceneName, "Boot", StringComparison.OrdinalIgnoreCase)) return ShowInBoot;
            if (string.Equals(sceneName, "Lobby", StringComparison.OrdinalIgnoreCase)) return ShowInLobby;
            return !IsPaused || ShowWhenPaused;
        }

        private void ApplySceneSettings(ExplorationCountdown source)
        {
            if (source._countdownFont != null) _countdownFont = source._countdownFont;
            if (source.CountdownTMPFont != null) CountdownTMPFont = source.CountdownTMPFont;
            if (source.CountdownText != null) CountdownText = source.CountdownText;
            ShowWhenPaused = source.ShowWhenPaused;
            ShowInBoot = source.ShowInBoot;
            ShowInLobby = source.ShowInLobby;
            ColorChangeThresholdSeconds = Mathf.Max(0f, source.ColorChangeThresholdSeconds);
            NormalColor = source.NormalColor;
            ThresholdColor = source.ThresholdColor;
            CriticalBlinkFrequency = Mathf.Max(0.01f, source.CriticalBlinkFrequency);
            CountdownFontSize = Mathf.Max(1f, source.CountdownFontSize);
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
