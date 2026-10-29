using System;
using UnityEngine;
using FallTower.Core;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 玩家四属性宿主（表现层，DEVELOPMENT §1：规则判定全在 Core，本类只做接线与状态广播）。
    // 挂玩家预制体（同 HotbarHUD 模式），随玩家在任意场景出生自动携带；
    // 数值从 AttributeRulesAsset 注入（§2.6），资产由菜单「FallTower/生成属性与怪物数值表」生成并挂接。
    // 既有代码冻结（DEVELOPMENT §3）：不改 FirstPersonController——死亡只停用它的组件
    // （enabled=false 与跳跃/下蹲/热键栏判"菜单态"的既有约定一致，恢复输入即复活控制）。
    public class PlayerAttributesBody : MonoBehaviour
    {
        [SerializeField] private AttributeRulesAsset _rules;

        // 跨场景占位接力（同 PlayerInventory._carryOver 模式）：七层下行中属性与治疗账户必须
        // 随层延续，否则每层满血重置会让恢复上限失去意义；正式版由 Core 的 MatchState 快照承载（§2.4）。
        private struct CarryState
        {
            public bool HasState;
            public int[] Currents;
            public int RecoveryUsed;
            public int SpringsUsed;
            public int ShieldAccountUsed;
            public int[] ShieldCharges;
        }

        private static CarryState _carry;

        // —— 运行时登记（禁 Find 红线的合法替代通路，DEVELOPMENT §3）：
        // 最新生成的玩家属性宿主，怪物等观察者显式订阅；正式版 NGO 接入后由 IsLocalPlayer 判定取代。
        private static PlayerAttributesBody _latest;
        public static PlayerAttributesBody Latest => _latest;
        public static event Action<PlayerAttributesBody> Spawned;

        private PlayerAttributes _attributes;
        private FirstPersonController _fps;

        // Core 事件的转发口：HUD/音效等表现层订阅这里，不直接摸 Core（保持快照与网络层的单一数据源）
        public event Action<DamageResult> Damaged;
        public event Action<RecoveryResult> Recovered;
        public event Action Died;

        public PlayerAttributes Attributes => _attributes;
        public bool HasAttributes => _attributes != null;
        public bool IsDead => _attributes != null && _attributes.IsDead;

        private void Awake()
        {
            _fps = GetComponent<FirstPersonController>();

            if (_rules == null)
            {
                Debug.LogError("[Attributes] 缺少 AttributeRulesAsset——先运行菜单 FallTower/生成属性与怪物数值表（生成资产并自动挂接本组件引用）");
                enabled = false;
                return;
            }

            var rules = _rules.BuildRules();

            // 14 职业出身表覆盖（AttributeRulesAsset 头注释明定的正式路径；2026-10-09 经技术负责人授权
            // 解冻本处）：同物体 PlayerRoleBody（DefaultExecutionOrder 更早，选人已解析）把所选角色
            // 出身四维写进规则构建结果；未选人/未挂组件时保持默认出身，校验流程与默认出身共用同一套。
            var roleBody = GetComponent<PlayerRoleBody>();
            if (roleBody != null) roleBody.OverwriteProfile(rules);

            var problems = rules.Validate();
            if (problems.Count > 0)
            {
                Debug.LogError("[Attributes] 数值表违规，拒绝启动: " + string.Join("; ", problems.ToArray()));
                enabled = false;
                return;
            }

            _attributes = new PlayerAttributes(rules);
            if (_carry.HasState)
                _attributes.RestoreCrossSceneState(_carry.Currents, _carry.RecoveryUsed, _carry.SpringsUsed,
                    _carry.ShieldAccountUsed, _carry.ShieldCharges);

            _attributes.Damaged += r => Damaged?.Invoke(r);
            _attributes.Recovered += r => Recovered?.Invoke(r);
            _attributes.Died += HandleDied;

            _latest = this;
            Spawned?.Invoke(this);
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(_latest, this)) _latest = null;
            if (_attributes == null) return;
            _carry = new CarryState
            {
                HasState = true,
                Currents = _attributes.SnapshotCurrents(),
                RecoveryUsed = _attributes.Budget.Used,
                SpringsUsed = _attributes.EchoSpringsUsed,
                ShieldAccountUsed = _attributes.ShieldAccountUsed,
                ShieldCharges = _attributes.SnapshotShieldCharges(),
            };
        }

        // —— 行动入口（回合制 UI / 休整面板 / 交互物未来都走这里，避免各处直摸 Core）——

        public DamageResult ApplyDamage(DamageDomain domain, int amount)
        {
            return _attributes != null ? _attributes.ApplyDamage(domain, amount) : default;
        }

        public RecoveryResult Rest(AttributeKind target) => _attributes != null ? _attributes.Rest(target) : default;
        public RecoveryResult ApplySalve(AttributeKind[] targets) => _attributes != null ? _attributes.ApplySalve(targets) : default;
        public RecoveryResult DrinkEchoSpring() => _attributes != null ? _attributes.DrinkEchoSpring() : default;
        public void BeginNewLayer() => _attributes?.BeginNewLayer();

        // 死亡（§4.1 同域两项归零）：停用移动控制即"倒下"灰盒表现；
        // 单机判负结算（Job10 补，原型 outcome=allLoyalDead 同口径）：停表出判负画面（回主菜单）。
        // 塔魂观战、装备掉落（§附录 A"死了会怎样"）待正式流程接入。
        private void HandleDied()
        {
            if (_fps != null) _fps.enabled = false;
            Debug.Log("[Attributes] 玩家倒下：同域两项属性归零（正式版转塔魂观战流程）");
            SessionFlow.OnLocalPlayerDied(); // 判负结算（停表+判负画面+光标解锁）——死亡必须有出路
            Died?.Invoke();
        }
    }
}
