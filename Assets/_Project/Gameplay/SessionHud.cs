using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine.SceneManagement;

namespace FallTower.Gameplay
{
    // 会话 HUD 正式版（Job9，§17.1 常驻项）：
    // - 沙漏条：顶部血锈红走表态；停表阶段转灰「塔在等你」；低于 5 分钟脉冲闪烁+心跳循环音；
    // - 塔层与段位：右侧 8 格塔身刻度（三段位 2/2/3），当前层烛光金高亮，段位跃升横幅「审理又近了一层」；
    // - 终局结算画面：坠塔（沙漏归零）/王座胜利共用——到达层、对局时长、纪要条目统计+「回到主菜单」；
    //   王座胜利由 ShowVictory 接入（Job8 王座厅接线），回 Boot 的超时兜底归 SessionHost。
    // 休整期 UI 全部归 RestPanel（Job7），本类只保留走表态。音频走 Resources（HUD 运行时构建无序列化载体）。
    public sealed class SessionHud : MonoBehaviour
    {
        private static readonly Color RustRed = new Color(0.54f, 0.18f, 0.17f);
        private static readonly Color BrightRed = new Color(0.78f, 0.22f, 0.20f);
        private static readonly Color Parchment = new Color(0.91f, 0.86f, 0.75f);
        private static readonly Color GrayStop = new Color(0.42f, 0.42f, 0.44f);
        private static readonly Color CandleGold = new Color(0.79f, 0.64f, 0.15f);
        private const float PulseBelowSeconds = 300f; // §17.1：低于 5 分钟脉冲闪烁 + 心跳音

        private static SessionHud _current;

        private RectTransform _barFill;
        private Image _barFillImage;
        private TMP_Text _timeText;
        private TMP_Text _stateText;

        private readonly Image[] _floorMarks = new Image[8];   // 塔身刻度（下标 0-7 = 第 1-8 格）
        private readonly TMP_Text[] _floorLabels = new TMP_Text[8];
        private TMP_Text _floorCaption;
        private int _lastFloor = -1;
        private int _lastTier;

        private CanvasGroup _tierBanner;
        private TMP_Text _tierBannerText;
        private float _bannerTimer;
        private float _bannerTotal;

        private GameObject _settle;
        private TMP_Text _settleTitle;
        private TMP_Text _settleSub;
        private TMP_Text _settleStats;
        private float _settleTimer;

        private AudioSource _heartbeat;
        private float _flashUntil;

        public static SessionHud Create(Transform parent)
        {
            var go = new GameObject("SessionHud");
            go.transform.SetParent(parent, false);
            return go.AddComponent<SessionHud>();
        }

        private void Awake()
        {
            _current = this;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 团结引擎默认 WorldSpace，必须显式改
            canvas.sortingOrder = 90;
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

            BuildSandglass();
            BuildTowerGauge();
            BuildTierBanner();
            BuildSettle();

            var clip = Resources.Load<AudioClip>("HUD/SFX_HeartBeatLoopPulse");
            if (clip != null)
            {
                _heartbeat = gameObject.AddComponent<AudioSource>();
                _heartbeat.clip = clip;
                _heartbeat.loop = true;
                _heartbeat.playOnAwake = false;
                _heartbeat.volume = 0.4f;
            }

            SessionFlow.PhaseChanged += OnPhaseChanged;
            SessionFlow.TimeAdded += OnTimeAdded;
            SessionFlow.Collapsed += OnCollapsed;
            SceneManager.sceneLoaded += OnSceneLoadedForFloorBanner;
            RefreshStatic();
            // 首个房间也播楼层横幅（sceneLoaded 订阅晚于首场景，Awake 直调补一次）
            OnSceneLoadedForFloorBanner(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(_current, this)) _current = null;
            SessionFlow.PhaseChanged -= OnPhaseChanged;
            SessionFlow.TimeAdded -= OnTimeAdded;
            SessionFlow.Collapsed -= OnCollapsed;
            SceneManager.sceneLoaded -= OnSceneLoadedForFloorBanner;
        }

        // 楼层横幅（2026-10-28 用户要求：楼层提示不常驻，进房播 2s 后消失；段位跃升复用同横幅）
        private void OnSceneLoadedForFloorBanner(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            var name = scene.name;
            if (name == "Boot" || name == "Lobby") return; // 局外不播
            // 旧场景常驻楼层标签（TowerSceneUI 冻结不可改）：运行时隐藏——楼层提示统一走横幅
            var towerUi = FindObjectOfType<TowerSceneUI>();
            if (towerUi != null && towerUi.roomLabel != null) towerUi.roomLabel.gameObject.SetActive(false);
            if (!SessionFlow.Running) return;
            ShowBanner(FloorCaptionText(SessionFlow.Floor), 2f);
        }

        private void ShowBanner(string text, float seconds)
        {
            _tierBannerText.text = text;
            _bannerTimer = seconds;
            _bannerTotal = seconds;
        }

        private static string FloorCaptionText(int floor)
        {
            return floor >= SessionFlow.ThroneFloor ? "王座厅" : "第 " + floor + " 层 · " + TierName(SessionFlow.TierOf(floor));
        }

        // —— 构建 ——

        private void BuildSandglass()
        {
            var root = (RectTransform)transform;

            // 顶部三件套排在常驻倒计时（OnGUI「塌陷倒計時」占屏幕顶 y24~64，画在一切 uGUI 之上）
            // 之下：旧 y-26~-122 与倒计时叠字、时间/状态自咬 4px（2026-10-29 遮挡实测）
            var barBg = NewRect("BarBg", root);
            barBg.anchorMin = barBg.anchorMax = new Vector2(0.5f, 1f);
            barBg.pivot = new Vector2(0.5f, 1f);
            barBg.anchoredPosition = new Vector2(0f, -76f);
            barBg.sizeDelta = new Vector2(640f, 16f);
            var bg = barBg.gameObject.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.06f, 0.08f, 0.85f);

            _barFill = NewRect("BarFill", barBg);
            _barFill.anchorMin = new Vector2(0f, 0f);
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.pivot = new Vector2(0f, 0.5f);
            _barFill.anchoredPosition = Vector2.zero;
            _barFill.sizeDelta = new Vector2(640f, 0f);
            _barFillImage = _barFill.gameObject.AddComponent<Image>();
            _barFillImage.color = RustRed;

            _timeText = NewText(root, "Time", 30f, Parchment, TextAlignmentOptions.Center);
            _timeText.rectTransform.anchorMin = _timeText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _timeText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _timeText.rectTransform.anchoredPosition = new Vector2(0f, -98f);
            _timeText.rectTransform.sizeDelta = new Vector2(400f, 44f);

            _stateText = NewText(root, "State", 24f, GrayStop, TextAlignmentOptions.Center);
            _stateText.rectTransform.anchorMin = _stateText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _stateText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _stateText.rectTransform.anchoredPosition = new Vector2(0f, -148f);
            _stateText.rectTransform.sizeDelta = new Vector2(500f, 34f);
        }

        // 塔身刻度（§17.1）：8 格竖排——层 1（塔顶·玩家起点）在上、第 8 格王座厅在下，符合下行直觉；
        // 段位 2/2/3（壹段=1-2 层 / 贰段=3-4 层 / 叁段=5-7+王座厅）
        private void BuildTowerGauge()
        {
            var root = (RectTransform)transform;
            var gauge = NewRect("TowerGauge", root);
            gauge.anchorMin = gauge.anchorMax = gauge.pivot = new Vector2(1f, 0.5f);
            gauge.anchoredPosition = new Vector2(-36f, 130f);
            gauge.sizeDelta = new Vector2(120f, 420f);

            const float markH = 30f, gap = 12f;
            for (int i = 0; i < 8; i++) // i=0 → 第 1 层（顶部）；i=7 → 王座厅（底部）
            {
                int floorNumber = i + 1;
                float y = -markH * 0.5f - i * (markH + gap); // 顶锚容器，从上往下摆
                var mark = NewRect("Floor" + floorNumber, gauge);
                mark.anchorMin = mark.anchorMax = mark.pivot = new Vector2(0.5f, 1f);
                mark.anchoredPosition = new Vector2(0f, y);
                mark.sizeDelta = new Vector2(88f, markH);
                _floorMarks[i] = mark.gameObject.AddComponent<Image>();
                _floorMarks[i].color = new Color(0.18f, 0.17f, 0.16f, 0.6f);
                _floorMarks[i].raycastTarget = false;

                var label = NewText(mark, "Label", 20f, Parchment, TextAlignmentOptions.Center);
                label.text = floorNumber < 8 ? ChineseNumeral(floorNumber) : "王";
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                label.rectTransform.anchoredPosition = Vector2.zero;
                label.rectTransform.sizeDelta = new Vector2(88f, markH);
                _floorLabels[i] = label;

                // 段位分隔：2|3 层与 4|5 层之间（壹段 1-2 / 贰段 3-4 / 叁段 5-王座）
                if (floorNumber == 2 || floorNumber == 4)
                {
                    var divider = NewRect("TierDivider" + floorNumber, gauge);
                    divider.anchorMin = divider.anchorMax = divider.pivot = new Vector2(0.5f, 1f);
                    divider.anchoredPosition = new Vector2(0f, y - markH * 0.5f - gap * 0.5f);
                    divider.sizeDelta = new Vector2(110f, 2f);
                    var line = divider.gameObject.AddComponent<Image>();
                    line.color = new Color(0.55f, 0.45f, 0.25f, 0.5f);
                    line.raycastTarget = false;
                }
            }

            _floorCaption = NewText(gauge, "Caption", 22f, CandleGold, TextAlignmentOptions.Center);
            _floorCaption.rectTransform.anchorMin = _floorCaption.rectTransform.anchorMax = _floorCaption.rectTransform.pivot = new Vector2(0.5f, 1f);
            _floorCaption.rectTransform.anchoredPosition = new Vector2(0f, -430f);
            _floorCaption.rectTransform.sizeDelta = new Vector2(200f, 30f);
            _floorCaption.gameObject.SetActive(false); // 楼层提示不常驻（2026-10-28 用户要求：进房横幅 2s 后消失）
        }

        private static string ChineseNumeral(int n)
        {
            switch (n)
            {
                case 1: return "一";
                case 2: return "二";
                case 3: return "三";
                case 4: return "四";
                case 5: return "五";
                case 6: return "六";
                default: return "七";
            }
        }

        private void BuildTierBanner()
        {
            var root = (RectTransform)transform;
            var banner = NewRect("TierBanner", root);
            banner.anchorMin = banner.anchorMax = banner.pivot = new Vector2(0.5f, 0.5f);
            banner.anchoredPosition = new Vector2(0f, 300f);
            banner.sizeDelta = new Vector2(760f, 96f);
            var bg = banner.gameObject.AddComponent<Image>();
            bg.color = new Color(0.04f, 0.03f, 0.04f, 0.55f);
            bg.raycastTarget = false;
            var label = NewText(banner, "Label", 54f, CandleGold, TextAlignmentOptions.Center);
            label.text = "审理又近了一层";
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchoredPosition = Vector2.zero;
            label.rectTransform.sizeDelta = new Vector2(760f, 96f);
            label.enableAutoSizing = true; // 长文本（楼层+段位播报合并）自动缩字号防溢出
            label.fontSizeMin = 28f;
            label.fontSizeMax = 54f;
            _tierBannerText = label;
            _tierBanner = banner.gameObject.AddComponent<CanvasGroup>();
            _tierBanner.alpha = 0f;
            _tierBanner.blocksRaycasts = false;
            _tierBanner.interactable = false;
        }

        private void BuildSettle()
        {
            var root = (RectTransform)transform;
            _settle = NewRect("Settle", root).gameObject;
            var rect = (RectTransform)_settle.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var bg = _settle.AddComponent<Image>();
            bg.color = new Color(0.04f, 0.02f, 0.03f, 0.96f);

            _settleTitle = NewText(rect, "Title", 88f, RustRed, TextAlignmentOptions.Center);
            _settleTitle.rectTransform.anchorMin = _settleTitle.rectTransform.anchorMax = _settleTitle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _settleTitle.rectTransform.anchoredPosition = new Vector2(0f, 180f);
            _settleTitle.rectTransform.sizeDelta = new Vector2(1100f, 150f);

            _settleSub = NewText(rect, "Sub", 28f, Parchment, TextAlignmentOptions.Center);
            _settleSub.rectTransform.anchorMin = _settleSub.rectTransform.anchorMax = _settleSub.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _settleSub.rectTransform.anchoredPosition = new Vector2(0f, 78f);
            _settleSub.rectTransform.sizeDelta = new Vector2(1200f, 70f);

            _settleStats = NewText(rect, "Stats", 26f, Parchment, TextAlignmentOptions.Center);
            _settleStats.rectTransform.anchorMin = _settleStats.rectTransform.anchorMax = _settleStats.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _settleStats.rectTransform.anchoredPosition = new Vector2(0f, -30f);
            _settleStats.rectTransform.sizeDelta = new Vector2(900f, 150f);

            var btn = NewButton(rect, "BackButton", "回到主菜单", new Vector2(320f, 64f),
                new Color(0.24f, 0.16f, 0.12f), () => SceneManager.LoadScene("Boot"));
            ((RectTransform)btn.transform).anchorMin = ((RectTransform)btn.transform).anchorMax =
                ((RectTransform)btn.transform).pivot = new Vector2(0.5f, 0.5f);
            ((RectTransform)btn.transform).anchoredPosition = new Vector2(0f, -150f);

            _settle.SetActive(false);
        }

        // —— 结算（§17.1 结算画面；坠塔由 Collapsed 事件驱动，胜利由王座厅接线 Job8） ——

        private void ShowSettle(string title, string subtitle)
        {
            _settleTitle.text = title;
            _settleSub.text = subtitle;
            _settleStats.text = "下行至第 " + SessionFlow.Floor + " 层 · 对局时长 "
                + SessionFlow.FormatTime(SessionFlow.ElapsedSeconds) + " · 纪要 "
                + SessionFlow.Chronicle.Count + " 条";
            _settle.SetActive(true);
            _settleTimer = 30f; // 超时兜底：挂机不点按钮也回到主菜单
        }

        private void OnCollapsed()
        {
            RefreshStatic();
            ShowSettle("坠　塔", "沙漏流尽，塔身自上而下合拢——全队被压回塔心（内奸胜，本局判负）");
        }

        // 王座厅胜利结算（Job8 接线）：BOSS 击杀+撤离仪式完成后由流程层调用
        public static void ShowVictory(string title, string subtitle)
        {
            if (_current != null) _current.ShowSettle(title, subtitle);
        }

        // 单机玩家死亡判负结算（Job10 补）：同域两项归零后由流程层调用
        public static void ShowDefeat(string title, string subtitle)
        {
            if (_current != null) _current.ShowSettle(title, subtitle);
        }

        // —— 每帧 ——

        private void Update()
        {
            if (!SessionFlow.Running) return;

            bool walking = SessionFlow.ClockWalking;
            float ratio = SessionFlow.InitialSeconds + SessionFlow.DelayCapSeconds > 0f
                ? Mathf.Clamp01(SessionFlow.Remaining / (SessionFlow.InitialSeconds + SessionFlow.DelayCapSeconds))
                : 0f;
            _barFill.sizeDelta = new Vector2(640f * ratio, 0f);

            bool urgent = walking && SessionFlow.Remaining > 0f && SessionFlow.Remaining < PulseBelowSeconds;
            if (urgent)
            {
                // 脉冲闪烁：血锈红↔亮红正弦呼吸（§17.1 低时脉冲）
                float pulse = (Mathf.Sin(Time.unscaledTime * 5f) + 1f) * 0.5f;
                _barFillImage.color = Color.Lerp(RustRed, BrightRed, pulse);
                _timeText.color = Color.Lerp(Parchment, BrightRed, pulse * 0.6f);
            }
            else
            {
                _barFillImage.color = walking ? RustRed : GrayStop;
                _timeText.color = walking ? Parchment : GrayStop;
            }

            if (_heartbeat != null)
            {
                if (urgent && !_heartbeat.isPlaying) _heartbeat.Play();
                if (!urgent && _heartbeat.isPlaying) _heartbeat.Stop();
            }

            _timeText.text = SessionFlow.FormatTime(SessionFlow.Remaining);

            if (Time.unscaledTime < _flashUntil)
                _stateText.text = _flashText;
            else
                _stateText.text = walking ? "" : "塔在等你";

            PollFloor();

            if (_settle.activeSelf && _settleTimer > 0f)
            {
                _settleTimer -= Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                if (_settleTimer <= 0f)
                {
                    Debug.Log("[Session] 结算超时未确认，自动返回主菜单");
                    SceneManager.LoadScene("Boot");
                }
            }

            if (_bannerTimer > 0f)
            {
                _bannerTimer -= Mathf.Min(Time.unscaledDeltaTime, 0.05f); // 钳单帧推进（低帧率 UI 补间红线）
                float total = _bannerTotal > 0f ? _bannerTotal : 3f;
                const float fade = 0.4f;
                float alpha;
                if (_bannerTimer > total - fade) alpha = (total - _bannerTimer) / fade;
                else if (_bannerTimer < fade) alpha = _bannerTimer / fade;
                else alpha = 1f;
                _tierBanner.alpha = Mathf.Clamp01(alpha);
            }
            else if (_tierBanner.alpha > 0f)
            {
                _tierBanner.alpha = 0f;
            }
        }

        private void PollFloor()
        {
            int floor = SessionFlow.Floor;
            if (floor == _lastFloor) return;
            int tier = SessionFlow.TierOf(floor);
            if (_lastFloor >= 0 && tier > _lastTier)
            {
                ShowBanner(FloorCaptionText(floor) + "｜审理又近了一层", 3f); // §17.1 段位跃升播报（并入楼层横幅）
                Debug.Log("[Session] 段位跃升：进入" + TierName(tier) + "（审理又近了一层）");
            }
            _lastFloor = floor;
            _lastTier = tier;
            RefreshTowerGauge();
        }

        private static string TierName(int tier)
        {
            switch (tier)
            {
                case 1: return "壹段";
                case 2: return "贰段";
                default: return "叁段";
            }
        }

        private void RefreshTowerGauge()
        {
            int floor = SessionFlow.Floor;
            for (int i = 0; i < 8; i++)
            {
                int floorNumber = i + 1;
                bool isCurrent = floorNumber == floor;
                bool isPast = floorNumber < floor;
                if (isCurrent)
                {
                    _floorMarks[i].color = CandleGold;
                    _floorLabels[i].color = new Color(0.1f, 0.08f, 0.05f);
                }
                else
                {
                    _floorMarks[i].color = isPast
                        ? new Color(0.42f, 0.35f, 0.2f, 0.75f)
                        : new Color(0.18f, 0.17f, 0.16f, 0.6f);
                    _floorLabels[i].color = isPast
                        ? new Color(0.62f, 0.54f, 0.38f)
                        : new Color(0.38f, 0.37f, 0.36f);
                }
            }
            _floorCaption.text = floor >= 8 ? "王座厅"
                : "第 " + floor + " 层 · " + TierName(SessionFlow.TierOf(floor));
        }

        private string _flashText = "";

        private void OnPhaseChanged(SessionFlow.Phase phase)
        {
            // 结算画面退场：EndMatch（回 Boot）把相位归 Idle 时收掉面板——否则全屏结算悬浮层
            // 会一直盖在主菜单上（Job9 当年只验到结算画面本身，从未验证 Boot 侧的退场）。
            if (phase != SessionFlow.Phase.Settle && _settle.activeSelf) _settle.SetActive(false);
            RefreshStatic();
        }

        private void RefreshStatic()
        {
            // 结算画面由事件显式驱动（坠塔/胜利），这里不再翻转显隐
        }

        private void OnTimeAdded()
        {
            _flashUntil = Time.unscaledTime + 1.6f;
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
    }
}
