using System;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FallTower.Net
{
    // M0 局域网验证 HUD（2026-10-30）：临时入口，M2 大厅联机时换正式菜单接线，届时整体移除。
    // 位置：LanNetRoot（DontDestroyOnLoad）子物体，跨场景常驻；默认只在 Boot 场景显示，F9 手动显隐。
    // 色板内联自本副本现役局内 UI（InGamePauseMenu/CombatHud 同源配色，本副本无共享主题类）。
    // 样式约定：Image(targetGraphic) 恒白 + Button.colors 状态色防二次相乘；
    // TMP 不设 font（默认字体 + NotoSansSC 兜底即可渲染中文）；
    // Canvas 创建后显式 renderMode=ScreenSpaceOverlay（默认 WorldSpace 曾致全黑）。
    public class LanMenuHud : MonoBehaviour
    {
        // —— 局内 UI 同源配色（InGamePauseMenu 同值）——
        private static readonly Color PanelBg = new Color(0.07f, 0.06f, 0.09f, 0.97f);
        private static readonly Color Gold = new Color(0.79f, 0.64f, 0.15f);
        private static readonly Color Parchment = new Color(0.91f, 0.86f, 0.75f);   // 主文字
        private static readonly Color DimText = new Color(0.62f, 0.58f, 0.52f);     // 次文字
        private static readonly Color Frame = new Color(0.15f, 0.14f, 0.18f, 0.92f); // 输入框底
        private static readonly Color ButtonNormal = new Color(0.20f, 0.17f, 0.24f);
        private static readonly Color ButtonHover = new Color(0.29f, 0.25f, 0.34f);
        private static readonly Color ButtonPressed = new Color(0.13f, 0.11f, 0.15f);
        private static readonly Color ButtonDisabled = new Color(0.30f, 0.30f, 0.36f, 0.6f);

        private Canvas _canvas;
        private TMP_Text _status;
        private TMP_InputField _ip;
        private Button _hostButton;
        private Button _joinButton;
        private Button _leaveButton;

        private const string BootSceneName = "Boot";
        private int _visibilityOverride;    // 0=跟随场景规则 1=强制显示 -1=强制隐藏
        private float _nextRefresh;

        private void Awake()
        {
            BuildCanvas();
            if (FindObjectOfType<EventSystem>() == null)
                new GameObject("LanNetEventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            LanNetworkManager.StatusChanged += OnStatusChanged;
        }

        private void OnDestroy()
        {
            LanNetworkManager.StatusChanged -= OnStatusChanged;
        }

        private void OnStatusChanged(string message)
        {
            if (_status != null) _status.text = message;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9))
                _visibilityOverride = _canvas.enabled ? -1 : 1;

            bool byRule = SceneManager.GetActiveScene().name == BootSceneName;
            bool show = _visibilityOverride == 1 || (_visibilityOverride == 0 && byRule);
            if (_canvas.enabled != show) _canvas.enabled = show;

            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.25f;
                RefreshStatus();
            }
        }

        private void RefreshStatus()
        {
            bool hostActive = NetworkServer.active;
            bool clientActive = NetworkClient.active;

            _hostButton.interactable = !hostActive && !clientActive;
            _joinButton.interactable = !hostActive && !clientActive;
            _leaveButton.interactable = hostActive || clientActive;

            if (_status != null)
            {
                // 主机模式 connections 含自己的本地连接(id 0)，显示远端数要扣除
                int remote = NetworkServer.connections.Count - (NetworkServer.localConnection != null ? 1 : 0);
                string peers = hostActive ? remote.ToString() : "—";
                string role = hostActive && clientActive ? "主机" : hostActive ? "服务器" : clientActive ? "客户端" : "未联机";
                _status.text = $"[{role}] {LanNetworkManager.LastStatus}\n远端玩家数：{peers}";
            }
        }

        private void OnHostClicked()
        {
            var manager = NetworkManager.singleton;
            LanNetBootstrap.ApplyPlayerConfig(manager); // 玩家配置延迟加载（避开进场景序列化窗口期）
            try { manager.StartHost(); }
            catch (Exception e)
            {
                _status.text = "开房失败：" + e.Message + "（端口被占用？）";
                Debug.LogException(e);
            }
        }

        private void OnJoinClicked()
        {
            string ip = string.IsNullOrWhiteSpace(_ip.text) ? "127.0.0.1" : _ip.text.Trim();
            var manager = NetworkManager.singleton;
            manager.networkAddress = ip;
            LanNetBootstrap.ApplyPlayerConfig(manager); // 客户端也靠 autoCreatePlayer 决定是否发 AddPlayer
            try { manager.StartClient(); }
            catch (Exception e)
            {
                _status.text = "加入失败：" + e.Message;
                Debug.LogException(e);
            }
        }

        private void OnLeaveClicked()
        {
            if (NetworkServer.active) NetworkManager.singleton.StopHost();
            else if (NetworkClient.active) NetworkManager.singleton.StopClient();
        }

        // —— 运行时 UI 构建 —— //

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("LanMenuHudCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 3000;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = CreateRect("Panel", canvasGo.transform);
            panel.anchorMin = new Vector2(1f, 0f);
            panel.anchorMax = new Vector2(1f, 0f);
            panel.pivot = new Vector2(1f, 0f);
            panel.anchoredPosition = new Vector2(-16f, 16f);
            panel.sizeDelta = new Vector2(380f, 270f);
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = PanelBg;
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.padding = new RectOffset(14, 14, 12, 12);
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;

            var title = CreateText(panel, "Title", "局域网联机（M0 验证 · F9 显隐）", 22, Gold);
            SetRowHeight(title.gameObject, 30f);

            _status = CreateText(panel, "Status", LanNetworkManager.LastStatus, 16, Parchment);
            SetRowHeight(_status.gameObject, 56f);

            _hostButton = CreateButton(panel, "创建房间（主机）", OnHostClicked);
            SetRowHeight(_hostButton.gameObject, 42f);

            var joinRow = CreateRect("JoinRow", panel);
            var row = joinRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 8f;
            row.childForceExpandHeight = true;
            row.childControlHeight = true;
            SetRowHeight(joinRow.gameObject, 42f);

            _ip = CreateInputField(joinRow, "IpInput");
            var inputLe = _ip.gameObject.AddComponent<LayoutElement>();
            inputLe.flexibleWidth = 1f;

            _joinButton = CreateButton(joinRow, "加入", OnJoinClicked);
            var joinLe = _joinButton.gameObject.AddComponent<LayoutElement>();
            joinLe.preferredWidth = 86f;

            _leaveButton = CreateButton(panel, "断开连接", OnLeaveClicked);
            SetRowHeight(_leaveButton.gameObject, 36f);

            var hint = CreateText(panel, "Hint",
                "主机开房后把状态栏里的本机 IP 报给对方；\n输入对方 IP 点「加入」。需同一局域网，防火墙弹窗请允许。",
                14, DimText);
            SetRowHeight(hint.gameObject, 44f);
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static TMP_Text CreateText(Transform parent, string name, string content, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Left;
            return text;
        }

        private static void SetRowHeight(GameObject go, float height)
        {
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
        }

        private static Button CreateButton(Transform parent, string label, UnityAction onClick)
        {
            var go = new GameObject("Button_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = Color.white; // targetGraphic 恒白，状态色全走 Button.colors

            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = ButtonNormal;
            colors.highlightedColor = ButtonHover;
            colors.pressedColor = ButtonPressed;
            colors.selectedColor = ButtonNormal;
            colors.disabledColor = ButtonDisabled;
            button.colors = colors;
            button.onClick.AddListener(onClick);

            var text = CreateText(go.transform, "Label", label, 19, Parchment);
            text.alignment = TextAlignmentOptions.Center;
            var rect = (RectTransform)text.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return button;
        }

        private static TMP_InputField CreateInputField(RectTransform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = Frame;
            var field = go.GetComponent<TMP_InputField>();

            var area = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(go.transform, false);
            var areaRect = (RectTransform)area.transform;
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(10f, 4f);
            areaRect.offsetMax = new Vector2(-10f, -4f);

            var text = CreateText(area.transform, "Text", "", 18, Parchment);
            Stretch(text.transform as RectTransform);

            var placeholder = CreateText(area.transform, "Placeholder", "输入主机 IP", 18, DimText);
            Stretch(placeholder.transform as RectTransform);

            field.textComponent = (TextMeshProUGUI)text;
            field.placeholder = (Graphic)placeholder;
            field.textViewport = areaRect;
            field.text = "127.0.0.1";
            return field;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
