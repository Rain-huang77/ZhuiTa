using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using FallTower.Core;

namespace FallTower.Gameplay
{
    // 战斗 UI（垂直切片，运行时构建，同 HotbarHUD/LobbyHud 模式）：
    // 先手行动条 / 行动菜单（攻击选目标、防御）/ 四维状态 / 战斗记录 / 轮末承伤分配 / 结算面板。
    // TMP 不设 font：走 TMP Settings 默认字体 + NotoSansSC 回退（中文可渲染，项目记忆已验证）。
    // 按钮配色只进 Button.colors，targetGraphic 保持白色（uGUI ColorTint 相乘陷阱）。
    public class CombatHud : MonoBehaviour
    {
        private static readonly Color Parchment = new Color(0.91f, 0.86f, 0.75f);
        private static readonly Color RustRed = new Color(0.54f, 0.18f, 0.17f);
        private static readonly Color PanelDark = new Color(0.07f, 0.06f, 0.09f, 0.94f);
        private static readonly Color ButtonNormal = new Color(0.20f, 0.17f, 0.24f);

        private Canvas _canvas;
        private TMP_Text _turnBar;
        private TMP_Text _status;
        private TMP_Text _log;
        private readonly List<string> _logLines = new List<string>();
        private RectTransform _actions;
        private RectTransform _targetRow;
        private RectTransform _roundEndPanel;
        private TMP_Text _roundEndTitle;
        private RectTransform _roundEndRows;
        private RectTransform _resultPanel;
        private TMP_Text _resultTitle;
        private TMP_Text _resultBody;

        private CombatEncounter _encounter;
        private readonly List<CombatEngine.PendingSummary> _pending = new List<CombatEngine.PendingSummary>();
        private readonly Dictionary<DamageDomain, int> _firstValues = new Dictionary<DamageDomain, int>();

        private void Awake()
        {
            Build();
            SetCanvasVisible(false);
        }

        public void Bind(CombatEncounter encounter)
        {
            _encounter = encounter;
            _logLines.Clear();
            SetCanvasVisible(true);
            HideActions();
            HidePanels();
            RefreshAll();
        }

        public void Close()
        {
            SetCanvasVisible(false);
        }

        // —— 数据刷新（由遭遇驱动器调用）——

        public void RefreshAll()
        {
            if (_encounter == null || _encounter.Engine == null) return;
            RefreshTurnBar();
            RefreshStatus();
            RefreshLog();
        }

        private void RefreshTurnBar()
        {
            var engine = _encounter.Engine;
            var sb = new StringBuilder();
            sb.Append("第 ").Append(engine.Round).Append(" 轮  先手顺序：");
            var order = engine.CurrentOrder;
            var actor = engine.CurrentActor;
            bool first = true;
            foreach (var u in order)
            {
                if (!first) sb.Append("  |  ");
                first = false;
                string hp = u.IsPlayer
                    ? ("身" + u.Attributes.BodyPool + "/精" + u.Attributes.MindPool)
                    : (u.EnemyHp + "/" + u.EnemyMaxHp);
                bool dead = !u.IsAlive;
                if (dead) sb.Append("<color=#777777>");
                if (u == actor) sb.Append("<color=#C9A227>[");
                sb.Append(u.DisplayName).Append(" ").Append(hp);
                if (u == actor) sb.Append("]</color>");
                if (dead) sb.Append(" 倒下</color>");
            }
            if (actor == null && engine.CurrentPhase == CombatEngine.Phase.RoundEnd)
                sb.Append("  <color=#C9A227>[轮末结算]</color>");
            _turnBar.text = sb.ToString();
        }

        private void RefreshStatus()
        {
            var attrs = _encounter.PlayerUnit.Attributes;
            var sb = new StringBuilder();
            sb.Append("力 ").Append(MarkZero(attrs.Get(AttributeKind.Strength), attrs.GetMax(AttributeKind.Strength))).Append('\n');
            sb.Append("敏 ").Append(MarkZero(attrs.Get(AttributeKind.Agility), attrs.GetMax(AttributeKind.Agility))).Append('\n');
            sb.Append("智 ").Append(MarkZero(attrs.Get(AttributeKind.Wit), attrs.GetMax(AttributeKind.Wit))).Append('\n');
            sb.Append("神 ").Append(MarkZero(attrs.Get(AttributeKind.Sanity), attrs.GetMax(AttributeKind.Sanity)));
            _status.text = sb.ToString();
        }

        private static string MarkZero(int current, int max)
        {
            return current + "/" + max + (current == 0 ? "（弱化）" : "");
        }

        private void RefreshLog()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _logLines.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append("· ").Append(_logLines[i]);
            }
            _log.text = sb.ToString();
        }

        public void Log(string line)
        {
            _logLines.Add(line);
            while (_logLines.Count > 12) _logLines.RemoveAt(0);
            if (_canvas != null && _canvas.gameObject.activeSelf) RefreshLog();
        }

        // —— 行动菜单 ——

        public void ShowActions()
        {
            _actions.gameObject.SetActive(true);
            _targetRow.gameObject.SetActive(false); // 攻击按下后才展开目标行
        }

        public void HideActions()
        {
            if (_actions != null) _actions.gameObject.SetActive(false);
            if (_targetRow != null) _targetRow.gameObject.SetActive(false);
        }

        private void RebuildTargetRow()
        {
            for (int i = _targetRow.childCount - 1; i >= 0; i--)
                Destroy(_targetRow.GetChild(i).gameObject);
            _targetRow.gameObject.SetActive(true);

            var units = _encounter.Units;
            var alive = new List<int>();
            for (int i = 0; i < units.Count; i++)
                if (!units[i].IsPlayer && units[i].IsAlive) alive.Add(i);

            float spacing = 300f;
            float startX = -spacing * (alive.Count - 1) * 0.5f;
            for (int i = 0; i < alive.Count; i++)
            {
                int unitIndex = alive[i];
                var unit = units[unitIndex];
                string label = unit.DisplayName + " " + unit.EnemyHp + "/" + unit.EnemyMaxHp;
                var btn = NewButton(_targetRow, "Target" + unitIndex, label, new Vector2(280f, 60f), ButtonNormal,
                    () => _encounter.PlayerAttackEnemy(unitIndex));
                btn.GetComponent<RectTransform>().anchoredPosition = new Vector2(startX + spacing * i, 0f);
            }
        }

        // —— 轮末承伤分配 ——

        public void ShowRoundEnd(List<CombatEngine.PendingSummary> summaries)
        {
            _pending.Clear();
            _pending.AddRange(summaries);
            _firstValues.Clear();
            for (int i = _roundEndRows.childCount - 1; i >= 0; i--)
                Destroy(_roundEndRows.GetChild(i).gameObject);

            for (int i = 0; i < summaries.Count; i++)
            {
                var s = summaries[i];
                int firstDefault = s.Amount - s.Amount / 2; // 与引擎默认均摊同口径
                _firstValues[s.Domain] = firstDefault;
                BuildRoundEndRow(i, s);
            }
            _roundEndTitle.text = "轮末承伤分配（第 " + _encounter.Engine.Round + " 轮）";
            _roundEndPanel.gameObject.SetActive(summaries.Count > 0);
            // 轮末面板（居中 860×620，顶 y230）与先手条（y186~296）相交 66px，标题压在先手条
            // 尾部下——分配期间先手信息已进面板，先手条整体让位隐藏（2026-10-29 实测遮挡）
            if (_turnBar != null && summaries.Count > 0) _turnBar.gameObject.SetActive(false);
            if (summaries.Count == 0)
            {
                // 本轮无剩余伤害：直接放行（罕见：全被防御/护盾吃掉）
                _encounter.FinishRoundEnd();
            }
        }

        private void BuildRoundEndRow(int index, CombatEngine.PendingSummary s)
        {
            var row = NewRect("Row" + index, _roundEndRows);
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, -122f * index);
            row.sizeDelta = new Vector2(760f, 110f);

            string domainName = s.Domain == DamageDomain.Body ? "身体域" : "精神域";
            string firstAttr = s.Domain == DamageDomain.Body ? "力量" : "智慧";
            string secondAttr = s.Domain == DamageDomain.Body ? "敏捷" : "神志";

            var label = NewText(row, "Label", 27f, Parchment, TextAlignmentOptions.Left);
            label.text = domainName + " 承伤 " + s.Amount + " 点" + (s.Shielded > 0 ? "（护盾吸收 " + s.Shielded + "）" : "");
            Stretch(label.rectTransform, 20f, 120f, 0f, 58f);

            // 控件排收进行内（行高 110，中心 ±55）：y=-30 时按钮占 [-54,-6]，不再溢出行底
            // 压进下一行的 Label 区（行距 122、旧 y=-80 时溢出 49px，两行承伤时文字互叠）
            var minus = NewButton(row, "Minus", "-", new Vector2(48f, 48f), ButtonNormal,
                () => AdjustFirst(s.Domain, -1));
            minus.GetComponent<RectTransform>().anchoredPosition = new Vector2(-70f, -30f);

            var valueText = NewText(row, "Value", 27f, Color.white, TextAlignmentOptions.Center);
            valueText.text = _firstValues[s.Domain].ToString();
            valueText.rectTransform.sizeDelta = new Vector2(64f, 48f);
            valueText.rectTransform.anchoredPosition = new Vector2(0f, -30f);
            _valueByDomain[s.Domain] = valueText;

            var plus = NewButton(row, "Plus", "+", new Vector2(48f, 48f), ButtonNormal,
                () => AdjustFirst(s.Domain, 1));
            plus.GetComponent<RectTransform>().anchoredPosition = new Vector2(70f, -30f);

            // 双属性读数左锚自 Plus 右侧起（旧居中锚 x∈[-30,270] 与数值框/加号按钮矩形相交，
            // "力量/敏捷：x/x" 左对齐文字直接压在按钮上——2026-10-29 用户截图实测）
            var second = NewText(row, "Second", 25f, Parchment, TextAlignmentOptions.Left);
            second.text = firstAttr + " / " + secondAttr + "：" + (_firstValues[s.Domain]) + " / " + (s.Amount - _firstValues[s.Domain]);
            var secondRect = second.rectTransform;
            secondRect.anchorMin = secondRect.anchorMax = secondRect.pivot = new Vector2(0f, 0.5f);
            secondRect.anchoredPosition = new Vector2(120f, -30f);
            secondRect.sizeDelta = new Vector2(360f, 48f);
            _secondAttrByDomain[s.Domain] = new object[] { second, s, firstAttr, secondAttr };
        }

        private readonly Dictionary<DamageDomain, TMP_Text> _valueByDomain = new Dictionary<DamageDomain, TMP_Text>();
        private readonly Dictionary<DamageDomain, object[]> _secondAttrByDomain = new Dictionary<DamageDomain, object[]>();

        private void AdjustFirst(DamageDomain domain, int delta)
        {
            // PendingSummary 是 struct：先用 -1 标记找不到，避免可空装箱
            int amount = -1;
            foreach (var p in _pending)
                if (p.Domain == domain) amount = p.Amount;
            if (amount < 0) return;
            int value = _firstValues[domain] + delta;
            if (value < 0) value = 0;
            if (value > amount) value = amount;
            _firstValues[domain] = value;
            if (_valueByDomain.ContainsKey(domain)) _valueByDomain[domain].text = value.ToString();
            if (_secondAttrByDomain.ContainsKey(domain))
            {
                var parts = (object[])_secondAttrByDomain[domain];
                var text = (TMP_Text)parts[0];
                var summary = (CombatEngine.PendingSummary)parts[1];
                text.text = (string)parts[2] + " / " + (string)parts[3] + "：" + value + " / " + (summary.Amount - value);
            }
        }

        public void HideRoundEnd()
        {
            if (_roundEndPanel != null) _roundEndPanel.gameObject.SetActive(false);
            // 先手条随轮末面板让位隐藏（ShowRoundEnd），面板收起即恢复
            if (_turnBar != null) _turnBar.gameObject.SetActive(true);
        }

        private void OnConfirmAllocation()
        {
            foreach (var s in _pending)
                _encounter.SubmitRoundEndAllocation(s.Domain, _firstValues[s.Domain], s.Amount - _firstValues[s.Domain]);
            _encounter.FinishRoundEnd();
        }

        // —— 结算面板 ——

        public void ShowResult(bool victory, int rounds, int taken, bool swift)
        {
            ShowResult(victory, rounds, taken, swift, false);
        }

        public void ShowResult(bool victory, int rounds, int taken, bool swift, bool escaped)
        {
            HideActions();
            _resultTitle.text = escaped ? "脱离战斗" : (victory ? "战斗胜利" : "你倒下了");
            _resultTitle.color = escaped ? Parchment : (victory ? new Color(0.79f, 0.64f, 0.15f) : RustRed);
            var sb = new StringBuilder();
            if (escaped) sb.Append("你抓住空隙离开了这间房——奖励与休整一并放弃。\n");
            sb.Append("历时 ").Append(rounds).Append(" 轮  累计承伤 ").Append(taken).Append(" 点\n");
            if (swift) sb.Append("急速清场！沙漏 +30 秒");
            _resultBody.text = sb.ToString();
            _resultPanel.GetComponentInChildren<Button>(true).gameObject.SetActive(victory || escaped);
            _resultPanel.gameObject.SetActive(true);
        }

        // —— 构建 ——

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 100;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem_Combat");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            var root = (RectTransform)transform;

            // 先手条：顶锚从属性环（PlayerHud 左上 400×300）右侧起——居中摆时长文本换行会
            // 盖进属性环与四维状态区（2026-10-29 遮挡实测：环 y24~324 与旧 turnBar y150~260 相交）
            _turnBar = NewText(root, "TurnBar", 30f, Parchment, TextAlignmentOptions.Left);
            _turnBar.rectTransform.anchorMin = _turnBar.rectTransform.anchorMax = new Vector2(0f, 1f);
            _turnBar.rectTransform.pivot = new Vector2(0f, 1f);
            _turnBar.rectTransform.anchoredPosition = new Vector2(460f, -186f);
            _turnBar.rectTransform.sizeDelta = new Vector2(1400f, 110f);

            // 四维状态放先手条正下方（x=460 起的左列）：左上角被属性环（y≤324）与队伍条（y328~528）
            // 占满，旧位 (24,-200) 与环叠 124px、(24,-340) 与队伍条叠——移到环右侧竖列（2026-10-29）
            _status = NewText(root, "Status", 27f, Parchment, TextAlignmentOptions.Left);
            _status.rectTransform.anchorMin = _status.rectTransform.anchorMax = new Vector2(0f, 1f);
            _status.rectTransform.pivot = new Vector2(0f, 1f);
            _status.rectTransform.anchoredPosition = new Vector2(460f, -310f);
            _status.rectTransform.sizeDelta = new Vector2(380f, 260f);

            // 战斗日志右缘收到塔身刻度尺（SessionHud 右缘 x≈1764）左侧，长行不再压楼层刻度字
            _log = NewText(root, "Log", 24f, Parchment, TextAlignmentOptions.Left);
            _log.overflowMode = TextOverflowModes.Ellipsis; // 战斗日志防溢出
            _log.rectTransform.anchorMin = _log.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            _log.rectTransform.pivot = new Vector2(1f, 0.5f);
            _log.rectTransform.anchoredPosition = new Vector2(-172f, 0f);
            _log.rectTransform.sizeDelta = new Vector2(540f, 620f);

            _actions = NewRect("Actions", root);
            _actions.anchorMin = _actions.anchorMax = new Vector2(0.5f, 0f);
            _actions.pivot = new Vector2(0.5f, 0f);
            _actions.anchoredPosition = new Vector2(0f, 70f);
            _actions.sizeDelta = new Vector2(560f, 70f);

            var attack = NewButton(_actions, "Attack", "攻击", new Vector2(240f, 64f), ButtonNormal, OnAttackClicked);
            attack.GetComponent<RectTransform>().anchoredPosition = new Vector2(-180f, 0f);
            var defend = NewButton(_actions, "Defend", "防御", new Vector2(160f, 64f), ButtonNormal,
                () => _encounter.PlayerDefend());
            defend.GetComponent<RectTransform>().anchoredPosition = new Vector2(20f, 0f);
            // 撤离（§5.1：耗 1 回合脱离，敌人敏捷检定追击；撤离=放弃该房奖励与短休）
            var flee = NewButton(_actions, "Flee", "撤离", new Vector2(160f, 64f),
                new Color(0.30f, 0.17f, 0.16f), () => _encounter.PlayerFlee());
            flee.GetComponent<RectTransform>().anchoredPosition = new Vector2(200f, 0f);

            _targetRow = NewRect("TargetRow", root);
            _targetRow.anchorMin = _targetRow.anchorMax = new Vector2(0.5f, 0f);
            _targetRow.pivot = new Vector2(0.5f, 0f);
            _targetRow.anchoredPosition = new Vector2(0f, 160f);
            _targetRow.sizeDelta = new Vector2(900f, 70f);

            _roundEndPanel = NewRect("RoundEndPanel", root);
            _roundEndPanel.anchorMin = _roundEndPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _roundEndPanel.pivot = new Vector2(0.5f, 0.5f);
            _roundEndPanel.sizeDelta = new Vector2(860f, 620f);
            var panelImage = _roundEndPanel.gameObject.AddComponent<Image>();
            panelImage.color = PanelDark;

            _roundEndTitle = NewText(_roundEndPanel, "Title", 34f, new Color(0.79f, 0.64f, 0.15f), TextAlignmentOptions.Center);
            _roundEndTitle.rectTransform.anchorMin = _roundEndTitle.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _roundEndTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            _roundEndTitle.rectTransform.anchoredPosition = new Vector2(0f, -24f);
            _roundEndTitle.rectTransform.sizeDelta = new Vector2(760f, 60f);

            _roundEndRows = NewRect("Rows", _roundEndPanel);
            _roundEndRows.anchorMin = _roundEndRows.anchorMax = new Vector2(0.5f, 1f);
            _roundEndRows.pivot = new Vector2(0.5f, 1f);
            _roundEndRows.anchoredPosition = new Vector2(0f, -100f);
            _roundEndRows.sizeDelta = new Vector2(780f, 380f);

            var confirm = NewButton(_roundEndPanel, "Confirm", "确认分配", new Vector2(260f, 64f),
                new Color(0.35f, 0.16f, 0.14f), OnConfirmAllocation);
            confirm.GetComponent<RectTransform>().anchorMin = confirm.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0f);
            confirm.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            confirm.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 30f);

            _resultPanel = NewRect("ResultPanel", root);
            _resultPanel.anchorMin = _resultPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _resultPanel.pivot = new Vector2(0.5f, 0.5f);
            _resultPanel.sizeDelta = new Vector2(680f, 420f);
            var resultImage = _resultPanel.gameObject.AddComponent<Image>();
            resultImage.color = PanelDark;

            _resultTitle = NewText(_resultPanel, "Title", 44f, Parchment, TextAlignmentOptions.Center);
            _resultTitle.rectTransform.anchorMin = _resultTitle.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _resultTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            _resultTitle.rectTransform.anchoredPosition = new Vector2(0f, -40f);
            _resultTitle.rectTransform.sizeDelta = new Vector2(600f, 80f);

            _resultBody = NewText(_resultPanel, "Body", 30f, Parchment, TextAlignmentOptions.Center);
            _resultBody.rectTransform.anchorMin = _resultBody.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _resultBody.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _resultBody.rectTransform.anchoredPosition = new Vector2(0f, 40f);
            _resultBody.rectTransform.sizeDelta = new Vector2(560f, 120f);

            var resume = NewButton(_resultPanel, "Resume", "继续探索", new Vector2(260f, 64f),
                new Color(0.24f, 0.32f, 0.22f), () => _encounter.ContinueAfterCombat());
            resume.GetComponent<RectTransform>().anchorMin = resume.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0f);
            resume.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            resume.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 36f);

            HideActions();
            HidePanels();
        }

        private void OnAttackClicked()
        {
            if (_targetRow.gameObject.activeSelf) _targetRow.gameObject.SetActive(false);
            else RebuildTargetRow();
        }

        private void HidePanels()
        {
            if (_roundEndPanel != null) _roundEndPanel.gameObject.SetActive(false);
            if (_resultPanel != null) _resultPanel.gameObject.SetActive(false);
        }

        private void SetCanvasVisible(bool visible)
        {
            gameObject.SetActive(true); // 组件宿主保持活动，控制的是 Canvas 挂载层
            if (_canvas != null) _canvas.enabled = visible;
            var raycaster = GetComponent<GraphicRaycaster>();
            if (raycaster != null) raycaster.enabled = visible;
            if (!visible)
            {
                HideActions();
                HidePanels();
            }
        }

        // —— 构建辅助（LobbyHud.NewRect 同款口径：new GameObject 必须显式 AddComponent<RectTransform>）——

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
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white; // targetGraphic 保持白，配色只进 Button.colors（相乘陷阱）

            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = Color.Lerp(normal, Color.white, 0.25f);
            colors.pressedColor = Color.Lerp(normal, Color.black, 0.35f);
            button.colors = colors;
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);

            var text = NewText(rect, "Label", 26f, Parchment, TextAlignmentOptions.Center);
            text.text = label;
            Stretch(text.rectTransform, 0f, 0f, 0f, 0f);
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
