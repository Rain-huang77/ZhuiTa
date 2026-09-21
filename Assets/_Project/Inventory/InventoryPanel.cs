using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FallTower.Inventory
{
    // 背包面板（灰盒 UI）：Tab 开关；网格按品质色渲染；点击选中显示详情，使用/丢弃。
    // 本类只渲染 PlayerInventory 数据（DEVELOPMENT §1 UI 不含游戏逻辑）。
    // 绑定来源二选一：Inspector 手动接线（优先）；或 _autoBindLatestPlayer 自动跟随最新生成的玩家。
    // 联机前瞻：正式版 NGO 接入后，自动绑定改为只认 IsLocalPlayer 的那一个（DEVELOPMENT §2.1）。
    // 开背包时停用第一人称输入并释放鼠标，关闭时恢复锁定。
    public class InventoryPanel : MonoBehaviour
    {
        [SerializeField] private PlayerInventory _inventory;
        [SerializeField] private FallTower.Gameplay.FirstPersonController _playerController;
        [Tooltip("未手动接线时，自动绑定最新生成的玩家背包；手动接线永远优先")]
        [SerializeField] private bool _autoBindLatestPlayer = true;
        [SerializeField] private GameObject _window;
        [SerializeField] private Transform _gridRoot;
        [SerializeField] private TMP_Text _coinsText;
        [SerializeField] private TMP_Text _nameText;
        [SerializeField] private TMP_Text _descText;
        [SerializeField] private TMP_Text _effectText;
        [SerializeField] private Button _useButton;
        [SerializeField] private Button _dropButton;

        private static readonly Color FrameNormal = new Color(0.15f, 0.15f, 0.17f, 0.92f);
        private static readonly Color FrameSelected = new Color(0.95f, 0.78f, 0.25f, 0.95f);

        private Image[] _frames;
        private Image[] _icons;
        private TMP_Text[] _counts;
        private int _selected = -1;
        private bool _isOpen;

        private void Awake()
        {
            // 收集格子引用（prefab 固定结构：Slot=Image+Button / Icon / Count，按序无字符串路径）
            int n = _gridRoot.childCount;
            _frames = new Image[n];
            _icons = new Image[n];
            _counts = new TMP_Text[n];
            for (int i = 0; i < n; i++)
            {
                var slot = _gridRoot.GetChild(i);
                _frames[i] = slot.GetComponent<Image>();
                _icons[i] = slot.GetChild(0).GetComponent<Image>();
                _counts[i] = slot.GetChild(1).GetComponent<TMP_Text>();
                int index = i;
                var btn = slot.GetComponent<Button>();
                if (btn == null) btn = slot.gameObject.AddComponent<Button>();
                btn.onClick.AddListener(() => Select(index));
            }
            _useButton.onClick.AddListener(UseSelected);
            _dropButton.onClick.AddListener(DropSelected);
        }

        private void Start()
        {
            _isOpen = false;
            _window.SetActive(false);
            if (_autoBindLatestPlayer && _inventory == null)
            {
                // 场景加载阶段生成的玩家早于本 Start：直接认领最新登记
                if (PlayerInventory.Latest != null) Bind(PlayerInventory.Latest);
                // 本 Start 之后才生成的玩家：经事件补绑（绑定成功即退订，见 TryAutoBind）
                PlayerInventory.Spawned += TryAutoBind;
            }
            if (_inventory != null) _inventory.OnChanged += Refresh;
            Refresh();
        }

        private void TryAutoBind(PlayerInventory spawned)
        {
            PlayerInventory.Spawned -= TryAutoBind;
            if (_autoBindLatestPlayer && _inventory == null) Bind(spawned);
        }

        private void OnDestroy()
        {
            PlayerInventory.Spawned -= TryAutoBind;
            if (_inventory != null) _inventory.OnChanged -= Refresh;
        }

        // 运行时把面板绑到指定玩家的背包：重订数据事件、同步第一人称控制器引用、重置选中。
        // 多客户端正式版调用点：NetworkSpawn 后对 IsLocalPlayer 玩家调用本方法。
        public void Bind(PlayerInventory inventory)
        {
            PlayerInventory.Spawned -= TryAutoBind;
            if (_inventory == inventory) return;
            if (_inventory != null) _inventory.OnChanged -= Refresh;
            _inventory = inventory;
            _selected = -1;
            if (_inventory != null)
            {
                _inventory.OnChanged += Refresh;
                var controller = _inventory.GetComponent<FallTower.Gameplay.FirstPersonController>();
                if (controller != null) _playerController = controller;
            }
            if (_isOpen) Refresh();
        }

        // 按键入口：Tab 开关背包（真实按键管线；程序化 Toggle() 仅为测试/绑定接口的并行入口）
        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Tab)) Toggle();
        }

        public void Toggle()
        {
            if (_isOpen) Close();
            else Open();
        }

        public void Open()
        {
            _isOpen = true;
            _window.SetActive(true);
            // 开背包 = 进入菜单态：停第一人称输入（含其鼠标锁定逻辑），释放光标操作 UI
            if (_playerController != null) _playerController.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Refresh();
        }

        public void Close()
        {
            _isOpen = false;
            _window.SetActive(false);
            if (_playerController != null) _playerController.enabled = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void Select(int index)
        {
            _selected = index;
            Refresh();
        }

        public void UseSelected()
        {
            if (_inventory == null || _selected < 0 || _selected >= _inventory.Count) return;
            _inventory.UseItemAt(_selected);
            if (_selected >= _inventory.Count) _selected = -1;
            Refresh();
        }

        public void DropSelected()
        {
            if (_inventory == null || _selected < 0 || _selected >= _inventory.Count) return;
            _inventory.DropItemAt(_selected);
            if (_selected >= _inventory.Count) _selected = -1;
            Refresh();
        }

        private void Refresh()
        {
            if (_inventory == null) return;
            var stacks = _inventory.Stacks;
            for (int i = 0; i < _frames.Length; i++)
            {
                bool has = i < stacks.Count;
                _icons[i].gameObject.SetActive(has);
                _counts[i].gameObject.SetActive(has && stacks[i].count > 1);
                if (has)
                {
                    _icons[i].color = ItemDefinition.RarityColor(stacks[i].item.Quality);
                    _counts[i].text = stacks[i].count.ToString();
                }
                _frames[i].color = (has && i == _selected) ? FrameSelected : FrameNormal;
            }
            _coinsText.text = "回响币：" + _inventory.Coins;

            bool valid = _selected >= 0 && _selected < stacks.Count;
            _useButton.interactable = valid && stacks[_selected].item.Kind == ItemDefinition.Category.Consumable;
            _dropButton.interactable = valid;
            if (valid)
            {
                var def = stacks[_selected].item;
                _nameText.text = def.DisplayName;
                _nameText.color = ItemDefinition.RarityColor(def.Quality);
                _descText.text = def.Description;
                _effectText.text = def.EffectText;
            }
            else
            {
                _nameText.text = "（未选中）";
                _nameText.color = new Color(0.6f, 0.6f, 0.6f);
                _descText.text = "点击格子查看物品";
                _effectText.text = string.Empty;
            }
        }
    }
}
