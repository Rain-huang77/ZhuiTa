using System;
using UnityEngine;
using FallTower.Core;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 单武器栏（V2.0(3) §6.1）：每人仅 1 把武器，拾取时替换（旧武器掉落为公开掉落物）或放弃；
    // 武器不进道具背包；战斗中锁定换装（CombatLock 由遭遇战维护）。
    // 徒手走 _unarmed（W01）兜底；强化档跟随武器，换装清零（掉落物暂不保留强化，正式版随武器序列化）。
    // 跨场景/跨层接力：与 PlayerAttributesBody._carry 同款静态缓存；对局边界由 StartingKitGranter 复位。
    public class PlayerWeaponSlot : MonoBehaviour
    {
        [SerializeField] private WeaponDefinition _unarmed; // 徒手 W01（菜单接线）

        private static PlayerWeaponSlot _latest;
        public static PlayerWeaponSlot Latest => _latest;
        public static event Action<PlayerWeaponSlot> Spawned;

        // 战斗锁（单机 demo 全局一口；联机后改 per-player 状态位随网络层下发）
        private static bool _combatLock;
        public static bool CombatLock { get => _combatLock; set => _combatLock = value; }

        // 跨场景接力
        private struct CarryState
        {
            public bool HasWeapon;
            public WeaponDefinition Weapon;
            public int Enhancement;
        }
        private static CarryState _carry;

        private WeaponDefinition _weapon; // null=徒手
        private int _enhancement;         // 锻造强化档（0-2，Job7 消费）

        public WeaponDefinition Current => _weapon;
        public bool IsUnarmed => _weapon == null;
        public int Enhancement => _enhancement;
        public event Action OnChanged;

        private WeaponDefinition Active
        {
            get { return _weapon != null ? _weapon : _unarmed; }
        }

        // 战斗数值口：无武器时回落徒手档（CombatEncounter 由此构建玩家 Combatant）
        public int WeaponPower
        {
            get { var w = Active; return w != null ? w.Power : 0; }
        }

        public AttackSpeedTier SpeedTier
        {
            get { var w = Active; return w != null ? w.SpeedTier : AttackSpeedTier.Fast; }
        }

        public string DisplayName
        {
            get { var w = Active; return w != null ? w.DisplayName : "徒手"; }
        }

        private void Awake()
        {
            _latest = this;
            if (_carry.HasWeapon && _carry.Weapon != null)
            {
                _weapon = _carry.Weapon;
                _enhancement = _carry.Enhancement;
            }
            Spawned?.Invoke(this);
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(_latest, this)) _latest = null;
            _carry = new CarryState
            {
                HasWeapon = _weapon != null,
                Weapon = _weapon,
                Enhancement = _enhancement,
            };
        }

        // 对局边界复位（回主菜单/选人场景）：武器与强化不跨局（新对局由初始装备重新发放）
        public static void ResetCarry()
        {
            _carry = default;
        }

        // 装备替换：返回被换下的旧武器（拾取层生成掉落物；徒手无实体返回 null）；
        // 战斗锁定期间拒绝（§6.1 战斗中不能更换武器）。
        public WeaponDefinition Equip(WeaponDefinition newWeapon)
        {
            if (_combatLock)
            {
                Debug.Log("[Weapon] 战斗中不能更换武器（§6.1）");
                return null;
            }
            if (newWeapon == null) return null;
            var old = _weapon;
            _weapon = newWeapon;
            _enhancement = 0; // 强化跟旧武器走，掉落物暂不保留（demo 口径）
            OnChanged?.Invoke();
            return old;
        }

        // 主动丢弃当前武器（换回徒手）：返回被丢下的武器，调用方负责生成世界掉落物
        public WeaponDefinition Unequip()
        {
            if (_combatLock || _weapon == null) return null;
            var old = _weapon;
            _weapon = null;
            _enhancement = 0;
            OnChanged?.Invoke();
            return old;
        }

        // 锻造强化（Job7 平台休整调用）：单件上限 +2（§5.7）
        public bool SetEnhancement(int value)
        {
            if (_weapon == null || _combatLock) return false;
            int clamped = Mathf.Clamp(value, 0, 2);
            if (clamped == _enhancement) return false;
            _enhancement = clamped;
            OnChanged?.Invoke();
            return true;
        }
    }
}
