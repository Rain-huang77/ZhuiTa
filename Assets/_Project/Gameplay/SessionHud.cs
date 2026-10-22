using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

namespace FallTower.Gameplay
{
    // 会话 HUD（Job4 最小功能版；Job9 出正式版沙漏条/结局画面）：
    // 顶部血锈红沙漏条 + 剩余时间；停表阶段转灰显示「塔在等你」；坠塔全屏遮罩。
    // 休整横幅已由 RestPanel（Job7）接管——休整期 UI 全部归休整面板，本类只保留走表态。
    public sealed class SessionHud : MonoBehaviour
    {
        private static readonly Color RustRed = new Color(0.54f, 0.18f, 0.17f);
        private static readonly Color Parchment = new Color(0.91f, 0.86f, 0.75f);
        private static readonly Color GrayStop = new Color(0.42f, 0.42f, 0.44f);

        private Canvas _canvas;
        private RectTransform _barBg;
        private RectTransform _barFill;
        private TMP_Text _timeText;
        private TMP_Text _stateText;
        private GameObject _collapse;
        private float _flashUntil;

        public static SessionHud Create(Transform parent)
        {
            var go = new GameObject("SessionHud");
            go.transform.SetParent(parent, false);
            return go.AddComponent<SessionHud>();
        }

        private void Awake()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 90;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem_Session");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }
            Build();
            SessionFlow.PhaseChanged += OnPhaseChanged;
            SessionFlow.TimeAdded += OnTimeAdded;
            SessionFlow.Collapsed += OnCollapsed;
            RefreshStatic();
        }

        private void OnDestroy()
        {
            SessionFlow.PhaseChanged -= OnPhaseChanged;
            SessionFlow.TimeAdded -= OnTimeAdded;
            SessionFlow.Collapsed -= OnCollapsed;
        }

        private void Build()
        {
            var root = (RectTransform)transform;

            _barBg = NewRect("BarBg", root);
            _barBg.anchorMin = _barBg.anchorMax = new Vector2(0.5f, 1f);
            _barBg.pivot = new Vector2(0.5f, 1f);
            _barBg.anchoredPosition = new Vector2(0f, -26f);
            _barBg.sizeDelta = new Vector2(640f, 16f);
            var bg = _barBg.gameObject.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.06f, 0.08f, 0.85f);

            _barFill = NewRect("BarFill", _barBg);
            _barFill.anchorMin = new Vector2(0f, 0f);
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.pivot = new Vector2(0f, 0.5f);
            _barFill.anchoredPosition = Vector2.zero;
            _barFill.sizeDelta = new Vector2(640f, 0f);
            var fill = _barFill.gameObject.AddComponent<Image>();
            fill.color = RustRed;

            _timeText = NewText(root, "Time", 30f, Parchment, TextAlignmentOptions.Center);
            _timeText.rectTransform.anchorMin = _timeText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _timeText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _timeText.rectTransform.anchoredPosition = new Vector2(0f, -48f);
            _timeText.rectTransform.sizeDelta = new Vector2(400f, 44f);

            _stateText = NewText(root, "State", 24f, GrayStop, TextAlignmentOptions.Center);
            _stateText.rectTransform.anchorMin = _stateText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _stateText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _stateText.rectTransform.anchoredPosition = new Vector2(0f, -88f);
            _stateText.rectTransform.sizeDelta = new Vector2(500f, 34f);

            _collapse = NewRect("Collapse", root).gameObject;
            var colRect = (RectTransform)_collapse.transform;
            colRect.anchorMin = Vector2.zero;
            colRect.anchorMax = Vector2.one;
            colRect.offsetMin = Vector2.zero;
            colRect.offsetMax = Vector2.zero;
            var colBg = _collapse.AddComponent<Image>();
            colBg.color = new Color(0.04f, 0.02f, 0.03f, 0.96f);
            var title = NewText(colRect, "Title", 92f, RustRed, TextAlignmentOptions.Center);
            title.text = "坠　塔";
            title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            title.rectTransform.anchoredPosition = new Vector2(0f, 60f);
            title.rectTransform.sizeDelta = new Vector2(900f, 160f);
            var sub = NewText(colRect, "Sub", 30f, Parchment, TextAlignmentOptions.Center);
            sub.text = "沙漏流尽，塔身自上而下合拢——全队被压回塔心（内奸胜，本局判负）";
            sub.rectTransform.anchorMin = sub.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            sub.rectTransform.anchoredPosition = new Vector2(0f, -60f);
            sub.rectTransform.sizeDelta = new Vector2(1100f, 90f);
            _collapse.SetActive(false);
        }

        private void Update()
        {
            if (!SessionFlow.Running) return;
            bool walking = SessionFlow.ClockWalking;
            float ratio = SessionFlow.InitialSeconds + SessionFlow.DelayCapSeconds > 0f
                ? Mathf.Clamp01(SessionFlow.Remaining / (SessionFlow.InitialSeconds + SessionFlow.DelayCapSeconds))
                : 0f;
            _barFill.sizeDelta = new Vector2(640f * ratio, 0f);
            var fillImg = _barFill.GetComponent<Image>();
            fillImg.color = walking ? RustRed : GrayStop;

            _timeText.text = SessionFlow.FormatTime(SessionFlow.Remaining);
            _timeText.color = walking ? Parchment : GrayStop;

            // 延时到账闪烁
            if (Time.unscaledTime < _flashUntil)
                _stateText.text = _flashText;
            else
                _stateText.text = walking ? "" : "塔在等你";
        }

        private string _flashText = "";

        private void OnPhaseChanged(SessionFlow.Phase phase)
        {
            RefreshStatic();
        }

        private void RefreshStatic()
        {
            if (_collapse != null) _collapse.SetActive(SessionFlow.CollapsedFlag);
        }

        private void OnTimeAdded()
        {
            _flashUntil = Time.unscaledTime + 1.6f;
        }

        private void OnCollapsed()
        {
            RefreshStatic();
        }

        // —— 构建辅助（CombatHud 同款口径）——

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static TMP_Text NewText(Transform parent, string name, float fontSize, Color color, TextAlignmentOptions align)
        {
            var rect = NewRect(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
            return text;
        }

        private static Button NewButton(Transform parent, string name, string label, Vector2 size, Color normal,
            UnityEngine.Events.UnityAction onClick)
        {
            var rect = NewRect(name, parent);
            rect.sizeDelta = size;
            var img = rect.gameObject.AddComponent<Image>();
            img.color = Color.white;

            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = Color.Lerp(normal, Color.white, 0.25f);
            colors.pressedColor = Color.Lerp(normal, Color.black, 0.35f);
            button.colors = colors;
            button.targetGraphic = img;
            button.onClick.AddListener(onClick);

            var text = NewText(rect, "Label", 26f, Parchment, TextAlignmentOptions.Center);
            text.text = label;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = Vector2.zero;
            text.rectTransform.offsetMax = Vector2.zero;
            return button;
        }

        private static void Stretch(RectTransform rect, float left, float right, float top, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }
    }
}
