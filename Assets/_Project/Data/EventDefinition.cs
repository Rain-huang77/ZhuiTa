using System;
using UnityEngine;
using FallTower.Core;
using FallTower.Inventory;

namespace FallTower.Data
{
    // 事件定义（V2.0(3) §10 事件库）：类型/段位/2-3 个方案；检定只走 8/11/18 三档（§4.2 红线 4）。
    // 过档制 = 裸属性达标即成功（不掷骰）；面板展示门槛与玩家当前值，不足也可选→走失败分支（可恢复代价）。
    // 团队 15 秒表决为多人机制，单机 demo 由玩家直接决策（结构预留，联机时面板加表决条）。
    [CreateAssetMenu(fileName = "event_", menuName = "FallTower/Event Definition")]
    public class EventDefinition : ScriptableObject
    {
        public enum EventKind { Combat, Puzzle, Trap, Trade, Reward, Special }

        [Serializable]
        public class RewardBundle
        {
            public int coins;                       // 回响币
            public ItemDefinition[] items;          // 固定发放
            public ItemDefinition[] pickPool;       // 候选池（UI 列按钮 N 选 1）
            public WeaponDefinition[] weaponPool;   // 武器候选（军械库）
            public float bonusSeconds;              // 时间奖励（沙漏 +N 秒）
            public bool randomDraw;                 // 盲盒式随机抽 1（60/20/5/10 概率表归结算层）
        }

        [Serializable]
        public class EventOption
        {
            public string optionText;               // 按钮主文案
            public AttributeKind gateAttribute;     // 检定属性
            public int gateTier;                    // 0=无检定（直接结算）/ 8=基础 / 11=专家 / 18=极限
            public int gateModifier;                // 门槛修正（诅咒错乱 +2 等，demo 预留 0）
            public int costCoins;                   // 花费回响币
            public float costSeconds;               // 耗时（烧沙漏）
            public int costDamage;                  // 承伤
            public bool costDamageIsMind;           // true=精神伤（扣精神域）
            public RewardBundle reward;             // 成功/直接结算收益
            public int shufflePoolCount;            // 结算时从候选池随机抽 N 件上架（0=原样展示；E1 商人货架用）
            public string failText;                 // 检定失败的展示文本（空=无失败分支语义）
            public RewardBundle failPenalty;        // 检定失败仍结算的部分（如议价失败少拿的币）
            public float failBurnSeconds;           // 检定失败烧沙漏（解密 20s/次）
            public int failDamage;                  // 检定失败即时伤害（D1 星盘失败 −1 神志等）
            public bool failDamageIsMind;           // true=精神伤（扣精神域）
        }

        [Header("图鉴（§10 各表；简介兼罪忆载体）")]
        [SerializeField] private string _eventId;       // B1/D1/T1/E1/R1/S1…
        [SerializeField] private string _displayName;
        [SerializeField] private EventKind _kind;
        [SerializeField, Range(1, 3)] private int _tier = 1;
        [SerializeField, TextArea(2, 4)] private string _description;

        [Header("方案（2-3 个；§10.1 至少两种可执行方案）")]
        [SerializeField] private EventOption[] _options;

        [Header("战斗事件专用")]
        [SerializeField, TextArea(1, 2)] private string _encounterNote; // 敌人构成展示文本（"塔鼠×2"）

        [Header("抽取向（Job8 摆放时消费；demo 预摆不消费）")]
        [SerializeField] private bool _oncePerFloor = true;

        [Header("可重复交易（E1/E3；事件本性而非摆位属性——摆台时由菜单刷到 RoomEvent._repeatable）")]
        [SerializeField] private bool _repeatable;

        [Header("每局限次（0=不限；成功结算才计 1 次——文案口径：E7 每局 1 / R2 每局 2）")]
        [SerializeField] private int _maxUsesPerMatch;
        [SerializeField, TextArea(1, 2)] private string _exhaustedText; // 本局用尽后再交互的提示文案

        public string EventId => _eventId;
        public string DisplayName => _displayName;
        public EventKind Kind => _kind;
        public int Tier => _tier;
        public string Description => _description;
        public EventOption[] Options => _options;
        public string EncounterNote => _encounterNote;
        public bool OncePerFloor => _oncePerFloor;
        public bool Repeatable => _repeatable;
        public int MaxUsesPerMatch => _maxUsesPerMatch;
        public string ExhaustedText => _exhaustedText;

        public static string KindName(EventKind kind)
        {
            switch (kind)
            {
                case EventKind.Combat: return "战斗";
                case EventKind.Puzzle: return "解密";
                case EventKind.Trap: return "陷阱";
                case EventKind.Trade: return "交易";
                case EventKind.Reward: return "奖励";
                default: return "特殊";
            }
        }
    }
}
