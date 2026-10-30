using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using FallTower.Core;
using FallTower.Data;
using FallTower.Inventory;

namespace FallTower.Gameplay
{
    // 事件面板（V2.0(3) §17.1 事件抉择面板的单机版）：标题/描述/方案按钮（门槛状态+代价收益预览）
    // → 结算（EventResolver）→ 结果文本/候选池二次点选 → [离开]。
    // 打开停用 FPC 释放鼠标（同 WeaponChoiceUi 口径）；关闭时若已进入停表阶段，冻结权交由 RestPanel 接管。
    public sealed class EventPanel : MonoBehaviour
    {
        private static EventPanel _instance;

        private Canvas _canvas;
        private GameObject _panel;
        private TMP_Text _title;
        private TMP_Text _desc;
        private TMP_Text _coins;
        private RectTransform _rows;
        private TMP_Text _result;
        private GameObject _leaveBtn;
        private FirstPersonController _fpc;
        private bool _wasFpcEnabled;
        private Action _onLeave;
        private Action _onResolved;

        public static bool IsOpen => _instance != null && _instance._panel != null && _instance._panel.activeSelf;

        // —— 公共入口 ——

        // 完整事件（方案按钮 + 结算）
        public static void Show(EventDefinition def, Action onResolved, Action onLeave)
        {
            Ensure();
            _instance.Open(def, onResolved, onLeave);
        }

        // 纯信息面板（石碑侦读等）：正文 + [离开]
        public static void ShowInfo(string title, string kindLabel, string body, Action onLeave)
        {
            Ensure();
            _instance.OpenInfo(title, kindLabel, body, onLeave);
        }

        // 战斗事件：敌人构成展示 + [迎战]（拉起遭遇战；离开=不接战）
        public static void ShowCombat(EventDefinition def, CombatEncounter encounter, Action onEngaged)
        {
            Ensure();
            _instance.OpenCombat(def, encounter, onEngaged);
        }

        private void OpenCombat(EventDefinition def, CombatEncounter encounter, Action onEngaged)
        {
            _onLeave = null;
            _onResolved = null;
            FreezePlayer(true);
            _title.text = "【战斗】" + def.DisplayName;
            _desc.text = def.Description;
            _result.gameObject.SetActive(false);
            for (int i = _rows.childCount - 1; i >= 0; i--) Destroy(_rows.GetChild(i).gameObject);
            _coins.text = "回响币：" + (PlayerInventory.Latest != null ? PlayerInventory.Latest.Coins.ToString() : "0");

            var row = BuildRow(_rows, "Fight", 0f,
                "迎战：" + (string.IsNullOrEmpty(def.EncounterNote) ? "未知敌人" : def.EncounterNote),
                "冻结移动，进入回合制战斗（先手混排）", true);
            row.onClick.AddListener(() =>
            {
                ClosePanel(); // 先恢复再冻结：面板关闭与战斗冻结的顺序交接（一帧交接，可接受）
                if (encounter != null) encounter.StartCombat();
                onEngaged?.Invoke();
            });
            _panel.SetActive(true);
        }

        public static void Close()
        {
            if (_instance != null) _instance.ClosePanel();
        }

        private static void Ensure()
        {
            if (_instance != null) return;
            var go = new GameObject("EventPanel");
            _instance = go.AddComponent<EventPanel>();
            _instance.Build();
        }

        // —— 面板逻辑 ——

        private void Open(EventDefinition def, Action onResolved, Action onLeave)
        {
            _onLeave = onLeave;
            _onResolved = onResolved;
            FreezePlayer(true);
            _title.text = "【" + EventDefinition.KindName(def.Kind) + "】" + def.DisplayName;
            _desc.text = def.Description;
            _result.text = "";
            _result.gameObject.SetActive(false);
            _leaveBtn.SetActive(true);
            RebuildOptionRows(def, null);
            _panel.SetActive(true);
        }

        private void OpenInfo(string title, string kindLabel, string body, Action onLeave)
        {
            _onLeave = onLeave;
            _onResolved = null;
            FreezePlayer(true);
            _title.text = "【" + kindLabel + "】" + title;
            _desc.text = body;
            _result.gameObject.SetActive(false);
            _leaveBtn.SetActive(true);
            for (int i = _rows.childCount - 1; i >= 0; i--) Destroy(_rows.GetChild(i).gameObject);
            _panel.SetActive(true);
        }

        private void ClosePanel()
        {
            _panel.SetActive(false);
            // 停表阶段已由 RestPanel 接管冻结（事件结算完成→MarkDone→BeginRoomRest 链）：
            // 不抢恢复 FPC、不重锁鼠标，否则玩家在短休面板期间可动且鼠标锁定、点不到面板按钮
            // （2026-10-21 验收实测；且 RestPanel 若以污染快照恢复，RoomsPerFloor>1 会卡死玩家）。
            bool restHolding = SessionFlow.Current == SessionFlow.Phase.RoomRest
                            || SessionFlow.Current == SessionFlow.Phase.PlatformRest;
            if (!restHolding) FreezePlayer(false);
            var leave = _onLeave;
            _onLeave = null;
            leave?.Invoke();
        }

        private void RebuildOptionRows(EventDefinition def, EventDefinition.RewardBundle pendingPool)
        {
            for (int i = _rows.childCount - 1; i >= 0; i--) Destroy(_rows.GetChild(i).gameObject);
            _result.gameObject.SetActive(false);
            _coins.text = "回响币：" + (PlayerInventory.Latest != null ? PlayerInventory.Latest.Coins.ToString() : "0");

            if (pendingPool != null) { BuildPoolRows(pendingPool); return; }

            var options = def.Options;
            for (int i = 0; i < options.Length; i++)
            {
                var option = options[i];
                if (option == null) continue;
                int index = i;
                bool affordable = option.costCoins <= 0 || (PlayerInventory.Latest != null && PlayerInventory.Latest.Coins >= option.costCoins);
                var row = BuildRow(_rows, "Opt" + i, 118f * i, OptionLine1(option), OptionLine2(option), affordable);
                row.onClick.AddListener(() => OnOptionClicked(def, option));
            }
        }

        private void BuildPoolRows(EventDefinition.RewardBundle pool)
        {
            if (pool.randomDraw)
            {
                // 盲盒（E3）：不亮候选名（§11.5 备案②），单按钮揭盖——GrantPick 按概率 roll，盒里是什么就是什么
                var draw = BuildRow(_rows, "Draw", 0f, "揭开盒盖……", "命运已经在盒里写好了", true);
                draw.onClick.AddListener(() => OnPoolPicked(pool, 0));
                return;
            }
            // ⚠ Unity 序列化会把 null 数组变成 Length=0 的空数组：判空必须带 Length>0（GrantPick 同口径），
            // 否则道具候选事件（weaponPool 为空）永远走进空武器分支、一行候选都不渲染
            if (pool.weaponPool != null && pool.weaponPool.Length > 0)
            {
                for (int i = 0; i < pool.weaponPool.Length; i++)
                {
                    var w = pool.weaponPool[i];
                    if (w == null) continue;
                    int index = i;
                    var row = BuildRow(_rows, "W" + i, 118f * i,
                        w.DisplayName + "（物伤 " + w.Power + " · " + WeaponDefinition.TierName(w.SpeedTier) + "）",
                        w.TraitText, true);
                    row.onClick.AddListener(() => OnPoolPicked(pool, index));
                }
            }
            else if (pool.pickPool != null && pool.pickPool.Length > 0)
            {
                for (int i = 0; i < pool.pickPool.Length; i++)
                {
                    var item = pool.pickPool[i];
                    if (item == null) continue;
                    int index = i;
                    var row = BuildRow(_rows, "I" + i, 118f * i,
                        item.DisplayName + "（" + item.EffectText + "）", item.Description, true);
                    row.onClick.AddListener(() => OnPoolPicked(pool, index));
                }
            }
        }

        private void OnOptionClicked(EventDefinition def, EventDefinition.EventOption option)
        {
            var outcome = EventResolver.EvaluateOption(option);
            ShowOutcome(def, outcome);
        }

        private void OnPoolPicked(EventDefinition.RewardBundle pool, int index)
        {
            var outcome = EventResolver.GrantPick(pool, index);
            _onResolved?.Invoke();
            _onResolved = null;
            ShowOutcome(null, outcome);
        }

        private void ShowOutcome(EventDefinition def, EventResolver.Outcome outcome)
        {
            for (int i = _rows.childCount - 1; i >= 0; i--) Destroy(_rows.GetChild(i).gameObject);
            var sb = new System.Text.StringBuilder();
            sb.Append(outcome.Failed ? "✗ " : "✓ ").Append(outcome.Text);
            if (outcome.CoinsDelta != 0) sb.Append(outcome.CoinsDelta > 0 ? "　（回响币 +" : "　（回响币 ").Append(outcome.CoinsDelta).Append("）");
            if (Mathf.Abs(outcome.SecondsDelta) >= 0.5f)
                sb.Append(outcome.SecondsDelta > 0 ? "　（沙漏 +" : "　（沙漏 ").Append(SessionFlow.FormatTime(Mathf.Abs(outcome.SecondsDelta))).Append("）");
            foreach (var item in outcome.Granted) sb.Append("　（获得 ").Append(item.DisplayName).Append("）");
            _result.text = sb.ToString();

            // 候选池二次点选（2026-10-21 补链：此前 Pending 从未被渲染，玩家付代价后无候选可选、离开即奖励静默丢失）
            var pending = outcome.PendingWeaponPick != null ? outcome.PendingWeaponPick : outcome.PendingPick;
            if (pending != null)
            {
                _result.gameObject.SetActive(false); // 最终结果在候选点选后再展示
                RebuildOptionRows(def, pending);
                return;
            }
            _result.gameObject.SetActive(true);
            if (def != null)
            {
                _onResolved?.Invoke(); // 事件完成（无候选池的方案在结算时完成）
                _onResolved = null;
            }
        }

        private string OptionLine1(EventDefinition.EventOption option)
        {
            string gate = "";
            if (option.gateTier > 0)
            {
                var attrBody = PlayerAttributesBody.Latest;
                int current = attrBody != null && attrBody.HasAttributes ? attrBody.Attributes.Get(option.gateAttribute) : 0;
                var check = CheckGates.Evaluate(current, option.gateTier, option.gateModifier);
                string attrName = AttrName(option.gateAttribute);
                gate = check.Passed
                    ? "  <color=#7CC96B>" + attrName + "≥" + option.gateTier + "｜你的 " + current + " √</color>"
                    : "  <color=#C96B6B>" + attrName + "≥" + option.gateTier + "｜你的 " + current + " × 差" + check.Shortfall + "</color>";
            }
            return option.optionText + gate;
        }

        private string OptionLine2(EventDefinition.EventOption option)
        {
            var parts = new List<string>();
            if (option.costCoins > 0) parts.Add("花费 " + option.costCoins + " 币");
            if (option.costSeconds > 0) parts.Add("耗时 " + SessionFlow.FormatTime(option.costSeconds));
            if (option.costDamage > 0) parts.Add("承受 " + option.costDamage + " 点" + (option.costDamageIsMind ? "精神" : "身体") + "伤");
            if (option.failBurnSeconds > 0) parts.Add("失败烧 " + SessionFlow.FormatTime(option.failBurnSeconds));
            if (option.failDamage > 0) parts.Add("失败承受 " + option.failDamage + " 点" + (option.failDamageIsMind ? "精神" : "身体") + "伤");
            if (option.reward != null)
            {
                if (option.reward.coins > 0) parts.Add("得 " + option.reward.coins + " 币");
                if (option.reward.pickPool != null && option.reward.pickPool.Length > 0) parts.Add("候选 " + option.reward.pickPool.Length + " 选 1");
                if (option.reward.weaponPool != null && option.reward.weaponPool.Length > 0) parts.Add("武器候选 " + option.reward.weaponPool.Length + " 选 1");
            }
            return parts.Count > 0 ? string.Join("　", parts.ToArray()) : " ";
        }

        private static string AttrName(AttributeKind kind)
        {
            switch (kind)
            {
                case AttributeKind.Strength: return "力";
                case AttributeKind.Agility: return "敏";
                case AttributeKind.Wit: return "智";
                default: return "神";
            }
        }

        private Button BuildRow(Transform parent, string name, float y, string line1, string line2, bool interactable)
        {
            var rect = NewRect(name, parent);
            rect.sizeDelta = new Vector2(820f, 104f);
            // 方案行自容器顶向下堆叠（容器高 360：3 行 = 3×104 + 2×14 间距恰好放下）
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -y);
            var img = rect.gameObject.AddComponent<Image>();
            img.color = Color.white;

            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = interactable ? new Color(0.20f, 0.17f, 0.24f) : new Color(0.13f, 0.12f, 0.14f);
            colors.disabledColor = new Color(0.13f, 0.12f, 0.14f);
            colors.highlightedColor = Color.Lerp(new Color(0.20f, 0.17f, 0.24f), Color.white, 0.22f);
            colors.pressedColor = Color.Lerp(new Color(0.20f, 0.17f, 0.24f), Color.black, 0.3f);
            button.colors = colors;
            button.targetGraphic = img;
            button.interactable = interactable;

            var l1 = NewText(rect, "L1", 27f, ParchmentColor, TextAlignmentOptions.Left);
            l1.text = line1;
            l1.overflowMode = TextOverflowModes.Ellipsis; // 长方案+门槛文字防溢出
            l1.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            l1.rectTransform.anchorMax = new Vector2(1f, 1f);
            l1.rectTransform.offsetMin = new Vector2(20f, 0f);
            l1.rectTransform.offsetMax = new Vector2(-20f, -6f);

            var l2 = NewText(rect, "L2", 21f, new Color(0.62f, 0.58f, 0.52f), TextAlignmentOptions.Left);
            l2.text = line2;
            l2.overflowMode = TextOverflowModes.Ellipsis; // 长代价文字防溢出
            l2.rectTransform.anchorMin = new Vector2(0f, 0f);
            l2.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            l2.rectTransform.offsetMin = new Vector2(20f, 6f);
            l2.rectTransform.offsetMax = new Vector2(-20f, 0f);
            return button;
        }

        private void FreezePlayer(bool freeze)
        {
            var body = PlayerAttributesBody.Latest;
            if (body == null) return;
            if (freeze)
            {
                _fpc = body.GetComponent<FirstPersonController>();
                _wasFpcEnabled = _fpc != null && _fpc.enabled;
                if (_fpc != null) _fpc.enabled = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                // 恢复前的死亡保护：死亡玩家的移动锁定由 PlayerAttributesBody 维护，面板关闭不解除
                var bodyF = PlayerAttributesBody.Latest;
                bool dead = bodyF != null && bodyF.IsDead;
                if (_fpc != null && !dead) _fpc.enabled = _wasFpcEnabled;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 105;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem_Event");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            var root = (RectTransform)transform;
            _panel = NewRect("Panel", root).gameObject;
            var rect = (RectTransform)_panel.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(920f, 700f);
            var bg = _panel.AddComponent<Image>();
            bg.color = new Color(0.07f, 0.06f, 0.09f, 0.96f);

            // 布局：标题/币数/描述钉顶部条，方案行区 -200 起 360 高，结果条钉底部（离开按钮上方）
            _title = NewText(rect, "Title", 36f, new Color(0.79f, 0.64f, 0.15f), TextAlignmentOptions.Left);
            _title.rectTransform.anchorMin = _title.rectTransform.anchorMax = new Vector2(0f, 1f);
            _title.rectTransform.pivot = new Vector2(0f, 1f);
            _title.rectTransform.anchoredPosition = new Vector2(28f, -14f);
            // 标题框右界收到币数区（右侧 320 宽）左缘之外：旧 864 宽时长标题文字直接写进"回响币：N"里
            _title.rectTransform.sizeDelta = new Vector2(520f, 44f);

            _coins = NewText(rect, "Coins", 24f, ParchmentColor, TextAlignmentOptions.Right);
            _coins.rectTransform.anchorMin = _coins.rectTransform.anchorMax = new Vector2(1f, 1f);
            _coins.rectTransform.pivot = new Vector2(1f, 1f);
            _coins.rectTransform.anchoredPosition = new Vector2(-28f, -18f);
            _coins.rectTransform.sizeDelta = new Vector2(320f, 32f);

            _desc = NewText(rect, "Desc", 25f, ParchmentColor, TextAlignmentOptions.TopLeft);
            _desc.rectTransform.anchorMin = _desc.rectTransform.anchorMax = new Vector2(0f, 1f);
            _desc.rectTransform.pivot = new Vector2(0f, 1f);
            _desc.rectTransform.anchoredPosition = new Vector2(28f, -66f);
            _desc.rectTransform.sizeDelta = new Vector2(864f, 126f);

            _rows = NewRect("Rows", rect);
            _rows.anchorMin = _rows.anchorMax = new Vector2(0.5f, 1f);
            _rows.pivot = new Vector2(0.5f, 1f);
            _rows.anchoredPosition = new Vector2(0f, -200f);
            _rows.sizeDelta = new Vector2(860f, 360f);

            _result = NewText(rect, "Result", 27f, new Color(0.7f, 0.9f, 0.7f), TextAlignmentOptions.TopLeft);
            _result.rectTransform.anchorMin = _result.rectTransform.anchorMax = new Vector2(0f, 0f);
            _result.rectTransform.pivot = new Vector2(0f, 0f);
            _result.rectTransform.anchoredPosition = new Vector2(28f, 150f);
            _result.rectTransform.sizeDelta = new Vector2(864f, 100f);

            var leave = NewButton(rect, "Leave", "离开", new Vector2(200f, 58f),
                new Color(0.30f, 0.17f, 0.16f), ClosePanel);
            leave.GetComponent<RectTransform>().anchorMin = leave.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 0f);
            leave.GetComponent<RectTransform>().pivot = new Vector2(1f, 0f);
            leave.GetComponent<RectTransform>().anchoredPosition = new Vector2(-26f, 22f);
            _leaveBtn = leave.gameObject;

            _panel.SetActive(false);
        }

        private static readonly Color ParchmentColor = new Color(0.91f, 0.86f, 0.75f);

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
            var text = NewText(rect, "Label", 26f, ParchmentColor, TextAlignmentOptions.Center);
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
