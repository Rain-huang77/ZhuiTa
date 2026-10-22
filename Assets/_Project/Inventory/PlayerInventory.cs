using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FallTower.Inventory
{
    // 玩家背包数据（灰盒占位）：容量、堆叠合并、回响币；使用/丢弃的结算以日志占位。
    // 正式版结算必须走 Core 规则引擎（DEVELOPMENT §1/§2.6），本类届时只保留数据容器职责。
    public class PlayerInventory : MonoBehaviour
    {
        [Serializable]
        public class ItemStack
        {
            public ItemDefinition item;
            public int count;
        }

        // 跨场景占位接力：Player 本体不常驻场景（每场景预置一份实例），
        // 背包内容与回响币在场景切换时由静态缓存带过；正式版由 Core 的 MatchState 快照承载（DEVELOPMENT §2.4）。
        private static readonly List<ItemStack> _carryOver = new List<ItemStack>();
        private static int _carryCoins;

        // 对局边界复位（回主菜单/选人场景时由 StartingKitGranter 调用）：清空跨局接力，
        // 上一局的背包不再泄进新对局（属性接力为既有灰盒行为，本条不动它）
        public static void ResetCarryOver()
        {
            _carryOver.Clear();
            _carryCoins = 0;
        }

        // —— 运行时登记（联机前瞻）：最新生成的玩家背包，供面板等观察者显式订阅。
        // 这是 DEVELOPMENT §3 禁 Find 红线的合法替代通路（显式注册，不靠场景搜索）；
        // 正式版 NGO 接入后由 NetworkBehaviour + IsLocalPlayer 判定取代（DEVELOPMENT §2.1）。
        private static PlayerInventory _latest;
        public static PlayerInventory Latest => _latest;
        public static event Action<PlayerInventory> Spawned;

        [SerializeField] private int _capacity = 20;
        [SerializeField] private int _coins;
        [SerializeField] private List<ItemStack> _stacks = new List<ItemStack>();

        public event Action OnChanged;

        public int Capacity => _capacity;
        public int Coins => _coins;
        public IReadOnlyList<ItemStack> Stacks => _stacks;
        public int Count => _stacks.Count;

        private void Awake()
        {
            // 有接力数据 = 从另一场景过来：接管为当局背包（忽略本场景序列化的初始演示物品）
            if (_carryOver.Count > 0)
            {
                _stacks = _carryOver
                    .Select(s => new ItemStack { item = s.item, count = s.count })
                    .ToList();
                    _coins = _carryCoins;
                }

                // 数据自愈：场景序列化的演示数据或接力缓存可能残留指向已删除资产的堆（引用丢失 → item 为 null），
                // 这种堆会击穿 Use/Drop/Refresh 里所有对 item 的解引用，必须在观察者接入（Spawned）前剔除。
                int broken = _stacks.RemoveAll(s => s == null || s.item == null);
                if (broken > 0)
                    Debug.LogWarning($"[Inventory] 剔除 {broken} 条物品引用已丢失的无效堆（ItemDefinition 资产被删除，来源：场景数据或接力缓存）");

                _latest = this;
                Spawned?.Invoke(this);
        }

        private void OnDestroy()
        {
            // 场景卸载时把背包带走；停止 Play 时的写入无意义但无害（域重载会清空静态）
            if (ReferenceEquals(_latest, this)) _latest = null;
            _carryOver.Clear();
            foreach (var s in _stacks) _carryOver.Add(s);
            _carryCoins = _coins;
        }

        // 加入物品：先并入已有堆，再开新格；背包满时返回 false（V2.0 §7.1：背包不限，容量仅为灰盒护栏）
        public bool AddItem(ItemDefinition def, int amount = 1)
        {
            if (def == null || amount <= 0) return false;
            for (int i = 0; i < _stacks.Count; i++)
            {
                if (_stacks[i].item == def && _stacks[i].count < def.MaxStack)
                {
                    int take = Mathf.Min(amount, def.MaxStack - _stacks[i].count);
                    _stacks[i].count += take;
                    amount -= take;
                    if (amount <= 0)
                    {
                        OnChanged?.Invoke();
                        return true;
                    }
                }
            }
            while (amount > 0)
            {
                if (_stacks.Count >= _capacity)
                {
                    OnChanged?.Invoke();
                    return false;
                }
                int take = Mathf.Min(amount, def.MaxStack);
                _stacks.Add(new ItemStack { item = def, count = take });
                amount -= take;
            }
            OnChanged?.Invoke();
            return true;
        }

        // 使用：消耗品按张消耗；武器/主动/被动的效果系统未接入，只提示（占位）
        public bool UseItemAt(int index)
        {
            if (index < 0 || index >= _stacks.Count) return false;
            var stack = _stacks[index];
            if (stack.item.Kind == ItemDefinition.Category.Consumable)
            {
                stack.count--;
                var name = stack.item.DisplayName;
                var effect = stack.item.EffectText;
                if (stack.count <= 0) _stacks.RemoveAt(index);
                Debug.Log($"[Inventory] 使用 {name}：{effect}");
                OnChanged?.Invoke();
                return true;
            }
            Debug.Log($"[Inventory] {stack.item.DisplayName}（{stack.item.Kind}）的效果系统未接入，暂不可使用");
            return false;
        }

        public bool DropItemAt(int index)
        {
            if (index < 0 || index >= _stacks.Count) return false;
            Debug.Log($"[Inventory] 丢弃 {(_stacks[index].item).DisplayName} ×{_stacks[index].count}（占位：未生成世界掉落物）");
            _stacks.RemoveAt(index);
            OnChanged?.Invoke();
            return true;
        }

        public void AddCoins(int amount)
        {
            if (amount <= 0) return;
            _coins += amount;
            OnChanged?.Invoke();
        }

        // 消费回响币（交易/奖励事件）：余额不足返回 false 不扣（UI 据此置灰按钮）
        public bool TrySpendCoins(int amount)
        {
            if (amount <= 0) return true;
            if (_coins < amount) return false;
            _coins -= amount;
            OnChanged?.Invoke();
            return true;
        }
    }
}
