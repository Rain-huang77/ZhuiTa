using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using FallTower.Core;
using FallTower.Data;
using FallTower.Inventory;

namespace FallTower.Gameplay
{
    // 休整面板（V2.0(3) §12）：短休整（奖励三选一/恢复1点/道具提示/完成）+ 平台休整（纪要碑/域内重分配/锻造/下行）。
    // 替换 SessionHud 的最小横幅；由 SessionFlow 阶段切换驱动显隐，超时自动确认（§12.1）。
    // 打开停用 FPC 释放鼠标（同 EventPanel 口径）；沙漏由 SessionFlow 停表（面板期不走秒）。
    public sealed class RestPanel : MonoBehaviour
    {
        private static RestPanel _instance;

        private Canvas _canvas;
        private GameObject _root;
        private TMP_Text _title;
        private TMP_Text _timer;
        private RectTransform _rewards;
        private RectTransform _actions;
        private TMP_Text _chronicle;
        private RectTransform _redist;
        private Button _forgeBtn;
        private Button _doneBtn;
        private FirstPersonController _fpc;

        private bool _restUsedThisRest; // 本次短休是否已恢复（每休整一次限 1 次×1 点，层额度走 Core）

        public static bool IsOpen => _instance != null && _instance._root != null && _instance._root.activeSelf;

        public static void Ensure()
        {
            if (_instance != null) return;
            var go = new GameObject("RestPanel");
            _instance = go.AddComponent<RestPanel>();
            UnityEngine.Object.DontDestroyOnLoad(go); // 随会话跨场景存活（同 SessionHost 口径）
        }

        // 会话收尾（SessionFlow.EndMatch 调用）：随会话存活 = 会话结束必须销毁，
        // 否则空面板壳（sortingOrder=95）跨局残留（2026-10-29 实测泄漏）
        public static void Shutdown()
        {
            if (_instance == null) return;
            UnityEngine.Object.Destroy(_instance.gameObject);
            _instance = null;
        }

        // 首场景装配：没有这一步面板永远不会被创建（显隐完全由 SessionFlow.PhaseChanged 驱动）
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            Ensure();
        }

        private void Awake()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 95;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem_Rest");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            var rootRect = NewRect("Panel", transform);
            _root = rootRect.gameObject;
            // 全屏底：根 Panel 必须显式铺满（默认 RectTransform 近零宽，会把 Stretch 子元素挤成竖排单字）
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            var bg = _root.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.05f, 0.08f, 0.95f);

            // 顶部元素排在常驻倒计时（OnGUI「塌陷倒計時」占屏幕顶 y24~64，画在一切 uGUI 之上）
            // 之下：旧 title y18~70 与倒计时叠字（2026-10-29 遮挡实测），全链依次下移
            _title = NewText(rootRect, "Title", 38f, new Color(0.79f, 0.64f, 0.15f), TextAlignmentOptions.Center);
            _title.rectTransform.anchorMin = _title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _title.rectTransform.pivot = new Vector2(0.5f, 1f);
            _title.rectTransform.anchoredPosition = new Vector2(0f, -84f);
            _title.rectTransform.sizeDelta = new Vector2(1864f, 52f);

            _timer = NewText(rootRect, "Timer", 30f, ParchmentColor, TextAlignmentOptions.Center);
            _timer.rectTransform.anchorMin = _timer.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _timer.rectTransform.pivot = new Vector2(0.5f, 1f);
            _timer.rectTransform.anchoredPosition = new Vector2(0f, -148f);
            _timer.rectTransform.sizeDelta = new Vector2(1864f, 40f);

            _rewards = NewRect("Rewards", rootRect);
            _rewards.anchorMin = _rewards.anchorMax = new Vector2(0.5f, 1f);
            _rewards.pivot = new Vector2(0.5f, 1f);
            _rewards.anchoredPosition = new Vector2(0f, -200f);
            _rewards.sizeDelta = new Vector2(860f, 250f); // 3 行候选（60/122/184 起各 56 高）

            _actions = NewRect("Actions", rootRect);
            _actions.anchorMin = _actions.anchorMax = new Vector2(0.5f, 1f);
            _actions.pivot = new Vector2(0.5f, 1f);
            _actions.anchoredPosition = new Vector2(0f, -470f);
            _actions.sizeDelta = new Vector2(860f, 200f);

            _chronicle = NewText(rootRect, "Chronicle", 22f, new Color(0.62f, 0.58f, 0.52f), TextAlignmentOptions.Left);
            Stretch(_chronicle.rectTransform, 30f, 30f, 690f, 130f);
            _chronicle.overflowMode = TextOverflowModes.Ellipsis; // 纪要过多时截断（2026-10-29 用户报文字遮挡）

            _redist = NewRect("Redist", rootRect);
            _redist.anchorMin = _redist.anchorMax = new Vector2(0.5f, 1f);
            _redist.pivot = new Vector2(0.5f, 1f);
            _redist.anchoredPosition = new Vector2(0f, -200f); // 与 Rewards 互斥显示，同位摆放（旧 -240 与按钮区叠 70px）
            _redist.sizeDelta = new Vector2(860f, 220f);

            _doneBtn = NewButton(rootRect, "Done", "完成休整", new Vector2(260f, 60f),
                new Color(0.24f, 0.32f, 0.22f), OnDone);
            _doneBtn.GetComponent<RectTransform>().anchorMin = _doneBtn.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0f);
            _doneBtn.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            _doneBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 26f);

            _root.SetActive(false);

            // 会话阶段驱动显隐（SessionFlow 阶段切换 → 面板开启/关闭）
            SessionFlow.PhaseChanged += OnSessionPhase;
        }

        private void OnDestroy()
        {
            SessionFlow.PhaseChanged -= OnSessionPhase;
        }

        private void OnSessionPhase(SessionFlow.Phase phase)
        {
            if (!SessionFlow.Running) { Close(); return; }
            if (phase == SessionFlow.Phase.RoomRest) OnRestPhase(true, false);
            else if (phase == SessionFlow.Phase.PlatformRest) OnRestPhase(false, true);
            else Close();
        }

        // —— 会话钩子：SessionFlow 阶段切换驱动显隐 ——

        public static void OnRestPhase(bool isRoom, bool isPlatform)
        {
            if (!SessionFlow.Running) return;
            Ensure();
            if (isRoom) _instance.OpenRoom();
            else if (isPlatform) _instance.OpenPlatform();
            else _instance.Close();
        }

        private void OpenRoom()
        {
            _title.text = "短休整 · 塔在等你";
            _chronicle.gameObject.SetActive(false);
            _redist.gameObject.SetActive(false);
            if (_forgeBtn != null) _forgeBtn.gameObject.SetActive(false);
            _actions.anchoredPosition = new Vector2(0f, -390f);
            _actions.sizeDelta = new Vector2(860f, 200f);
            BuildRewardRows();
            BuildRoomActions();
            Freeze();
            _root.SetActive(true);
        }

        private void OpenPlatform()
        {
            _title.text = "层末平台休整 · 纪要与整备";
            _chronicle.gameObject.SetActive(true);
            BuildChronicle();
            _redist.gameObject.SetActive(true);
            BuildRedist();
            _rewards.gameObject.SetActive(false);
            // 奖励区隐藏后行动带上移到原奖励槽位（只放锻造一条）
            _actions.anchoredPosition = new Vector2(0f, -128f);
            _actions.sizeDelta = new Vector2(860f, 70f);
            Clear(_actions);
            BuildForgeButton();
            Freeze();
            _root.SetActive(true);
        }

        private void Close()
        {
            _root.SetActive(false);
            Unfreeze();
        }

        private void Freeze()
        {
            var body = PlayerAttributesBody.Latest;
            if (body == null) return;
            _fpc = body.GetComponent<FirstPersonController>();
            if (_fpc != null) _fpc.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Unfreeze()
        {
            // 停表阶段结束必回走表：玩家必须恢复可动（死亡除外——死亡锁定由 PlayerAttributesBody 维护）。
            // 不再用"打开时的 enabled 快照"恢复：短休面板可能在玩家已被事件面板冻结时接管
            // （EventPanel 结算完成 → BeginRoomRest → Freeze，此刻 FPC 本就是 false），快照会丢真值；
            // RoomsPerFloor>1 时短休直接回探索，会恢复出"永久冻结"（2026-10-21 验收实测卡死链）。
            var body = PlayerAttributesBody.Latest;
            bool dead = body != null && body.IsDead;
            if (_fpc != null && !dead) _fpc.enabled = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // —— 短休整：奖励三选一 ——

        private void BuildRewardRows()
        {
            Clear(_rewards);
            var label = NewText(_rewards, "RLabel", 26f, new Color(0.79f, 0.64f, 0.15f), TextAlignmentOptions.Center);
            Stretch(label.rectTransform, 20f, 20f, 4f, 202f); // 顶条 4..48（_rewards 250 高）
            label.text = "房间奖励 · 三选一";

            var rewards = SessionFlow.PendingRewards;
            for (int i = 0; i < rewards.Count; i++)
            {
                var item = rewards[i];
                if (item == null) continue;
                int index = i;
                var row = BuildRow(_rewards, "R" + i, 60f + 62f * i,
                    item.DisplayName + "（" + item.EffectText + "）", "", true);
                row.onClick.AddListener(() => OnRewardPicked(index));
            }
            if (rewards.Count == 0)
            {
                var none = NewText(_rewards, "None", 24f, GrayColor, TextAlignmentOptions.Center);
                Stretch(none.rectTransform, 20f, 20f, 50f, 100f);
                none.text = "本房间无奖励候选";
            }
        }

        private void OnRewardPicked(int index)
        {
            var picked = SessionFlow.TakePendingReward(index); // 纪要由数据层记录（SessionFlow.TakePendingReward）
            if (picked != null) SessionFlow.ClearPendingRewards();
            BuildRewardRows(); // 未选的消失（已清空→显示无候选）
        }

        // —— 短休整行动区 ——

        private void BuildRoomActions()
        {
            Clear(_actions);
            _restUsedThisRest = false;

            var attrBody = PlayerAttributesBody.Latest;
            bool canRest = attrBody != null && attrBody.HasAttributes && attrBody.Attributes.RestUsesRemainingThisLayer > 0;
            var restBtn = BuildRow(_actions, "ActRest", 0f,
                canRest ? "恢复 1 点（本层剩余 " + attrBody.Attributes.RestUsesRemainingThisLayer + " 次）" : "恢复次数已用完",
                "加到受损属性（默认均摊到受损域）", canRest);
            restBtn.onClick.AddListener(OnRestClicked);

            var tip = NewText(_actions, "Tip", 22f, GrayColor, TextAlignmentOptions.Left);
            Stretch(tip.rectTransform, 20f, 20f, 60f, 30f); // 60..170（_actions 200 高，两行提示）
            tip.text = "道具：按 Tab 打开背包使用（不占休整行动）\n净化：无异常状态可清除";
        }

        private void OnRestClicked()
        {
            if (_restUsedThisRest) return;
            var attrBody = PlayerAttributesBody.Latest;
            if (attrBody == null || !attrBody.HasAttributes) return;
            // 恢复 1 点到受损域的第一项（灰盒：找第一个受损属性）
            var kinds = new[] { AttributeKind.Strength, AttributeKind.Agility, AttributeKind.Wit, AttributeKind.Sanity };
            foreach (var k in kinds)
            {
                if (attrBody.Attributes.Get(k) < attrBody.Attributes.GetMax(k))
                {
                    var r = attrBody.Rest(k);
                    _restUsedThisRest = true;
                    BuildRoomActions(); // 刷新按钮状态
                    SessionFlow.LogChronicle("短休恢复：" + AttrName(k) + " +1");
                    return;
                }
            }
        }

        // —— 平台休整：纪要 + 重分配 + 锻造 ——

        private void BuildChronicle()
        {
            var sb = new System.Text.StringBuilder();
            int lastFloor = -1;
            var all = SessionFlow.Chronicle;
            int start = Mathf.Max(0, all.Count - 12); // 只显示最近 12 条（防文本溢出遮挡下方按钮）
            for (int i = start; i < all.Count; i++)
            {
                var e = all[i];
                if (e.Floor != lastFloor) { if (lastFloor != -1) sb.Append('\n'); sb.Append("— 第 ").Append(e.Floor).Append(" 层 —\n"); lastFloor = e.Floor; }
                sb.Append("· ").Append(e.Text).Append("（").Append(e.Timestamp).Append("）\n");
            }
            if (sb.Length == 0) sb.Append("（尚无记录）");
            _chronicle.text = sb.ToString();
        }

        private void BuildRedist()
        {
            Clear(_redist);
            var label = NewText(_redist, "DLabel", 26f, new Color(0.79f, 0.64f, 0.15f), TextAlignmentOptions.Center);
            Stretch(label.rectTransform, 20f, 20f, 4f, 180f); // 顶条 4..40（_redist 220 高）
            label.text = "域内重分配 · 守恒免费（损失在力敏/智神间重摆）";

            var attrBody = PlayerAttributesBody.Latest;
            if (attrBody == null || !attrBody.HasAttributes) return;
            var a = attrBody.Attributes;

            // 身体域：力↔敏 各 ±1 按钮（守恒由 Core.Redistribute 保证）
            int bodyPool = a.BodyPool;
            AddRedistRow(_redist, 0, "力量", AttributeKind.Strength, AttributeKind.Agility, a.Get(AttributeKind.Strength), a.Get(AttributeKind.Agility), bodyPool, DamageDomain.Body);
            // 精神域：智↔神
            int mindPool = a.MindPool;
            AddRedistRow(_redist, 1, "智慧", AttributeKind.Wit, AttributeKind.Sanity, a.Get(AttributeKind.Wit), a.Get(AttributeKind.Sanity), mindPool, DamageDomain.Mind);
        }

        private void AddRedistRow(RectTransform parent, int row, string domainName,
            AttributeKind first, AttributeKind second, int cur1, int cur2, int pool, DamageDomain domain)
        {
            // 行槽（_redist 220 高）：行0 标签 46..70 按钮 76..122；行1 标签 128..152 按钮 158..204
            float labelTop = 46f + 82f * row;
            float buttonTop = 76f + 82f * row;

            var dl = NewText(parent, "Dom" + row, 22f, ParchmentColor, TextAlignmentOptions.Center);
            dl.rectTransform.anchorMin = dl.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            dl.rectTransform.pivot = new Vector2(0.5f, 1f);
            dl.rectTransform.anchoredPosition = new Vector2(0f, -labelTop);
            dl.rectTransform.sizeDelta = new Vector2(820f, 24f);
            dl.text = domainName + "（池 " + pool + "）";

            string n1 = first == AttributeKind.Strength ? "力" : first == AttributeKind.Agility ? "敏" : first == AttributeKind.Wit ? "智" : "神";
            string n2 = second == AttributeKind.Strength ? "力" : second == AttributeKind.Agility ? "敏" : second == AttributeKind.Wit ? "智" : "神";

            // 两个按钮=域池一枚点数的两个流向；Shift 统一按 (first, second) 规范序喂给 Core.Redistribute
            var toSecond = NewButton(parent, "M" + row, n2 + " +1（" + n1 + " −1）", new Vector2(240f, 46f), ButtonColor,
                () => Shift(domain, first, second, -1));
            toSecond.GetComponent<RectTransform>().anchorMin = toSecond.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 1f);
            toSecond.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            toSecond.GetComponent<RectTransform>().anchoredPosition = new Vector2(-230f, -buttonTop);

            var toFirst = NewButton(parent, "P" + row, n1 + " +1（" + n2 + " −1）", new Vector2(240f, 46f), ButtonColor,
                () => Shift(domain, first, second, 1));
            toFirst.GetComponent<RectTransform>().anchorMin = toFirst.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 1f);
            toFirst.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            toFirst.GetComponent<RectTransform>().anchoredPosition = new Vector2(230f, -buttonTop);
        }

        // deltaFirst=+1 把 1 点从 second 挪到 first（-1 反向）。
        // Core.Redistribute(domain, first, second) 按"域规范顺序"赋值（体=力,敏 / 心智=智,神）——
        // 曾按 (from,to) 传参会把两项值互换写入（守恒校验恰好挡不住），必须先换算成规范序。
        private void Shift(DamageDomain domain, AttributeKind first, AttributeKind second, int deltaFirst)
        {
            var attrBody = PlayerAttributesBody.Latest;
            if (attrBody == null || !attrBody.HasAttributes) return;
            var a = attrBody.Attributes;
            int newFirst = a.Get(first) + deltaFirst;
            int newSecond = a.Get(second) - deltaFirst;
            if (newFirst < 0 || newSecond < 0) return;
            var r = a.Redistribute(domain, newFirst, newSecond);
            if (r.Success) BuildRedist();
        }

        private static string AttrName(AttributeKind kind)
        {
            switch (kind)
            {
                case AttributeKind.Strength: return "力量";
                case AttributeKind.Agility: return "敏捷";
                case AttributeKind.Wit: return "智慧";
                default: return "神志";
            }
        }

        // —— 锻造（平台休整；每层 1 次，武器 +1 上限 +2）——

        private void OnForge()
        {
            var slot = PlayerWeaponSlot.Latest;
            if (slot == null || slot.IsUnarmed || SessionFlow.ForgeUsedThisFloor) return;
            if (slot.SetEnhancement(slot.Enhancement + 1))
            {
                SessionFlow.ConsumeForge();
                SessionFlow.LogChronicle("锻造：" + slot.DisplayName + " 强化 +" + slot.Enhancement);
                if (_forgeBtn != null)
                {
                    _forgeBtn.interactable = !SessionFlow.ForgeUsedThisFloor;
                    _forgeBtn.GetComponentInChildren<TMP_Text>().text = "已锻造（+" + slot.Enhancement + "）";
                }
            }
        }

        private void OnDone()
        {
            SessionFlow.SkipRest(); // 提前确认（超时由 SessionFlow 自动触发同一路径）
        }

        private void Clear(RectTransform rect)
        {
            for (int i = rect.childCount - 1; i >= 0; i--) Destroy(rect.GetChild(i).gameObject);
        }

        private void BuildForgeButton()
        {
            var slot = PlayerWeaponSlot.Latest;
            bool can = slot != null && !slot.IsUnarmed && !SessionFlow.ForgeUsedThisFloor;
            _forgeBtn = NewButton(_actions, "Forge", can ? "锻造武器 +1" : "（无武器可锻造）",
                new Vector2(360f, 52f), new Color(0.30f, 0.26f, 0.15f), OnForge);
            _forgeBtn.GetComponent<RectTransform>().anchorMin = _forgeBtn.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 1f);
            _forgeBtn.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            _forgeBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -8f);
            _forgeBtn.interactable = can;
        }

        private void Update()
        {
            if (!SessionFlow.Running) return;
            bool rest = SessionFlow.Current == SessionFlow.Phase.RoomRest;
            bool platform = SessionFlow.Current == SessionFlow.Phase.PlatformRest;
            if (!rest && !platform) { if (_root.activeSelf) Close(); return; }
            _timer.text = SessionFlow.FormatTime(SessionFlow.RestRemaining);
            if (SessionFlow.RestRemaining <= 5f) _timer.color = RustRed; else _timer.color = ParchmentColor;
        }

        private static readonly Color ParchmentColor = new Color(0.91f, 0.86f, 0.75f);
        private static readonly Color GrayColor = new Color(0.62f, 0.58f, 0.52f);
        private static readonly Color RustRed = new Color(0.54f, 0.18f, 0.17f);
        private static readonly Color ButtonColor = new Color(0.20f, 0.17f, 0.24f);

        // —— 构建辅助（EventPanel 同款口径）——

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

        private static Button BuildRow(Transform parent, string name, float y, string line1, string line2, bool interactable)
        {
            var rect = NewRect(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -y); // y=距父容器顶部的行起点
            rect.sizeDelta = new Vector2(820f, 56f);
            var img = rect.gameObject.AddComponent<Image>();
            img.color = interactable ? new Color(0.20f, 0.17f, 0.24f) : new Color(0.13f, 0.12f, 0.14f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            button.interactable = interactable;
            var text = NewText(rect, "L1", 26f, ParchmentColor, TextAlignmentOptions.Left);
            text.text = line2 != "" ? line1 + "  <size=20><color=#9E9684>" + line2 + "</color></size>" : line1;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(20f, 0f);
            text.rectTransform.offsetMax = new Vector2(-20f, 0f);
            return button;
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
