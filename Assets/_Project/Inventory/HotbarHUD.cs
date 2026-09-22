using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FallTower.Inventory
{
    // 热键栏 HUD（灰盒）：复刻 Minecraft 交互——数字键 1-9 选格、滚轮循环切换（上=左格）、
    // 选中白框高亮、切换时物品名在栏上方短暂弹出后渐隐。
    // 既有代码冻结（DEVELOPMENT §3）：不改 PlayerInventory/InventoryPanel；本类只读背包数据做表现，
    // 选择态是纯 HUD 状态，不含任何使用/丢弃逻辑（结算仍归背包/面板）。
    // 挂在玩家预制体上（同 ProceduralPlayerBody 模式）：UI 运行时构建，随玩家在任意场景出生自动携带；
    // 数据绑定优先取玩家自己的 PlayerInventory（SampleScene 实例上有实例加挂组件），
    // 没有则空栏展示（Game/Room 层暂无物品）。
    public class HotbarHUD : MonoBehaviour
    {
        [SerializeField] private TMP_FontAsset _font;   // 中文物品名/数字字体（项目 NotoSansSC）
        [SerializeField] private int _slotCount = 9;
        [SerializeField] private float _slotSize = 56f;
        [SerializeField] private float _gap = 6f;
        [SerializeField] private float _namePopupSeconds = 2f; // 物品名驻留时长（渐隐前）

        private static readonly KeyCode[] DigitKeys =
        {
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5,
            KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9,
        };

        private static readonly Color SlotColor = new Color(0.15f, 0.15f, 0.17f, 0.92f); // 与背包面板 FrameNormal 同色
        private static readonly Color HighlightColor = new Color(0.95f, 0.95f, 0.95f, 0.95f);
        private static readonly Color EmptyIconColor = new Color(0.25f, 0.25f, 0.28f, 0.6f);

        private readonly List<Image> _frames = new List<Image>();
        private readonly List<Image> _highlights = new List<Image>();
        private readonly List<Image> _icons = new List<Image>();
        private readonly List<TMP_Text> _counts = new List<TMP_Text>();
        private TextMeshProUGUI _nameText;
        private CanvasGroup _nameGroup;

        private PlayerInventory _inventory;
        private FallTower.Gameplay.FirstPersonController _fps;
        private int _selected;
        private float _popupTimer;

        private void Awake()
        {
            _fps = GetComponent<FallTower.Gameplay.FirstPersonController>();
            BuildVisuals();
        }

        private void Start()
        {
            // 绑定顺序：玩家自己的背包优先（同物体实例加挂组件）；没有则跟随最新登记（与 InventoryPanel 同一模式）
            PlayerInventory.Spawned += TryBindLatest;
            Bind(GetComponent<PlayerInventory>() != null ? GetComponent<PlayerInventory>() : PlayerInventory.Latest);
        }

        private void OnDestroy()
        {
            PlayerInventory.Spawned -= TryBindLatest;
            if (_inventory != null) _inventory.OnChanged -= Refresh;
        }

        private void TryBindLatest(PlayerInventory spawned)
        {
            PlayerInventory.Spawned -= TryBindLatest;
            if (_inventory == null && GetComponent<PlayerInventory>() == null) Bind(spawned);
        }

        private void Bind(PlayerInventory inventory)
        {
            if (_inventory == inventory) return;
            if (_inventory != null) _inventory.OnChanged -= Refresh;
            _inventory = inventory;
            if (_inventory != null) _inventory.OnChanged += Refresh;
            Refresh();
        }

        private void Update()
        {
            // 背包/菜单态由"FPC 被停用"表达（与跳跃/下蹲同一约定），此期间不响应热键
            if (_fps == null || _fps.enabled)
            {
                for (int i = 0; i < DigitKeys.Length && i < _slotCount; i++)
                    if (Input.GetKeyDown(DigitKeys[i])) { SelectSlot(i); goto wheel; }

                // Minecraft：滚轮上=选左一格，下=选右一格，首尾循环
                float wheel = Input.mouseScrollDelta.y;
                if (wheel > 0f) Cycle(-1);
                else if (wheel < 0f) Cycle(1);
            }

            wheel:
            // 物品名渐隐
            if (_popupTimer > 0f)
            {
                _popupTimer -= Time.unscaledDeltaTime;
                float fade = Mathf.Clamp01(_popupTimer / 0.5f); // 最后 0.5s 淡出
                if (_nameGroup != null) _nameGroup.alpha = _popupTimer <= 0f ? 0f : fade;
            }
        }

        // 选格入口（按键/滚轮路径与运行时验证共用同一通路）
        public void SelectSlot(int index)
        {
            int clamped = Mathf.Clamp(index, 0, _slotCount - 1);
            if (clamped == _selected && _nameGroup != null && _nameGroup.alpha > 0f) return;
            _selected = clamped;
            for (int i = 0; i < _highlights.Count; i++)
                if (_highlights[i] != null) _highlights[i].enabled = i == _selected;
            ShowSelectedName();
        }

        // 滚轮循环：delta=+1 右移 / -1 左移，越界回绕（Minecraft 行为）
        public void Cycle(int delta)
        {
            int next = (_selected + delta + _slotCount) % _slotCount;
            SelectSlot(next);
        }

        public int SelectedIndex => _selected;

        // 栏上方短暂显示选中物品名；空格/坏引用不弹名（不触碰 item 属性，避开已知 NRE）
        private void ShowSelectedName()
        {
            if (_nameText == null) return;
            var stacks = _inventory != null ? _inventory.Stacks : null;
            var def = stacks != null && _selected < stacks.Count ? stacks[_selected].item : null;
            if (def == null)
            {
                _nameGroup.alpha = 0f;
                _popupTimer = 0f;
                return;
            }
            _nameText.text = def.DisplayName;
            _nameGroup.alpha = 1f;
            _popupTimer = _namePopupSeconds;
        }

        private void Refresh()
        {
            var stacks = _inventory != null ? _inventory.Stacks : null;
            for (int i = 0; i < _slotCount; i++)
            {
                var def = stacks != null && i < stacks.Count ? stacks[i].item : null;
                int count = stacks != null && i < stacks.Count ? stacks[i].count : 0;
                // item 为空引用（资产缺失）按空格渲染，绝不解引用——面板的同款数据缺资产时会 NRE，此处免疫
                bool has = def != null;
                if (_icons[i] != null)
                {
                    _icons[i].gameObject.SetActive(has);
                    if (has) _icons[i].color = ItemDefinition.RarityColor(def.Quality);
                }
                if (_counts[i] != null)
                {
                    _counts[i].gameObject.SetActive(has && count > 1);
                    if (has && count > 1) _counts[i].text = count.ToString();
                }
            }
        }

        // —— 运行时构建 UI（灰盒同 ProceduralPlayerBody 模式；1920×1080 缩放与背包面板一致）——
        private void BuildVisuals()
        {
            var canvasGo = new GameObject("HotbarCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 团结引擎默认 WorldSpace，必须显式改（项目记忆）
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            float barW = _slotCount * _slotSize + (_slotCount - 1) * _gap;
            var bar = NewRect("Bar", canvasGo.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(barW, _slotSize), new Vector2(0f, 16f));

            for (int i = 0; i < _slotCount; i++)
            {
                float x = -barW * 0.5f + _slotSize * 0.5f + i * (_slotSize + _gap);
                var slot = NewRect("Slot" + i, bar, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f), new Vector2(_slotSize, _slotSize), new Vector2(x, 0f));

                _frames.Add(NewImage(slot, "Frame", SlotColor));

                // 选中白框：略大于格子、贴外圈（Minecraft 的高亮描边）
                var hl = NewImage(slot, "Highlight", HighlightColor);
                hl.rectTransform.sizeDelta = new Vector2(_slotSize + 6f, _slotSize + 6f);
                hl.raycastTarget = false;
                hl.enabled = i == 0;
                _highlights.Add(hl);

                var icon = NewImage(slot, "Icon", EmptyIconColor);
                icon.rectTransform.sizeDelta = new Vector2(_slotSize - 18f, _slotSize - 18f);
                icon.rectTransform.anchoredPosition = new Vector2(0f, 4f);
                icon.gameObject.SetActive(false);
                _icons.Add(icon);

                var countGo = new GameObject("Count");
                countGo.transform.SetParent(slot, false);
                var countRect = countGo.AddComponent<RectTransform>();
                countRect.anchorMin = new Vector2(1f, 0f);
                countRect.anchorMax = new Vector2(1f, 0f);
                countRect.pivot = new Vector2(1f, 0f);
                countRect.sizeDelta = new Vector2(_slotSize - 8f, 22f);
                var count = countGo.AddComponent<TextMeshProUGUI>();
                count.font = _font;
                count.fontSize = 20;
                count.alignment = TextAlignmentOptions.BottomRight;
                count.color = Color.white;
                count.raycastTarget = false;
                count.gameObject.SetActive(false);
                _counts.Add(count);
            }

            // 物品名弹出（栏正上方）
            var nameGo = new GameObject("SelectedName");
            nameGo.transform.SetParent(bar.parent, false);
            var nameRect = nameGo.AddComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(0.5f, 0f);
            nameRect.anchorMax = new Vector2(0.5f, 0f);
            nameRect.pivot = new Vector2(0.5f, 0f);
            nameRect.anchoredPosition = new Vector2(0f, 16f + _slotSize + 26f);
            nameRect.sizeDelta = new Vector2(600f, 34f);
            _nameText = nameGo.AddComponent<TextMeshProUGUI>();
            _nameText.font = _font;
            _nameText.fontSize = 30;
            _nameText.alignment = TextAlignmentOptions.Center;
            _nameText.color = Color.white;
            _nameText.raycastTarget = false;
            _nameGroup = nameGo.AddComponent<CanvasGroup>();
            _nameGroup.alpha = 0f;
            _nameGroup.blocksRaycasts = false;
            _nameGroup.interactable = false;

            Refresh();
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size, Vector2 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = pos;
            return rect;
        }

        private static Image NewImage(RectTransform parent, string name, Color color)
        {
            var img = new GameObject(name).AddComponent<Image>();
            img.transform.SetParent(parent, false);
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            img.rectTransform.sizeDelta = parent.sizeDelta;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }
    }
}
