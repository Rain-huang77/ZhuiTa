using System;
using System.Collections.Generic;

namespace FallTower.Core
{
    // 四属性状态机（V2.0(3) §4.1/§5.1/§12.1/§12.4/§7.7.1）：受伤分配、恢复通道、护盾账户、域内重分配、弱化与死亡判定。
    // 纯 C# 规则引擎（DEVELOPMENT §1）：不继承 MonoBehaviour、不引用 UnityEngine，
    // 所有数值经 AttributeRules 注入，事件用 System.Action 对外广播。
    //
    // 分配口径（§5.1 受击分配 + 策划案"默认均摊"）：
    // - 显式分配按域内属性顺序 [第一项, 第二项] 指定（身体域=[力,敏]，精神域=[智,神]）；
    // - 默认均摊：奇数点落域内第一项；
    // - 守恒：单项钳 0 后的溢量自动流向域内另一项（受击者不会主动浪费），域池耗尽后剩余伤害落空；
    // - 扣减顺序先小额项再大额项，让溢量流向池更深的一项，保证默认均摊下 Absorbed == min(Requested, 域池剩余)。
    public sealed class PlayerAttributes
    {
        public const int AttributeCount = 4;

        private readonly AttributeRules _rules;
        private readonly int[] _max;
        private readonly int[] _current;
        private readonly RecoveryBudget _budget;
        private int _springsUsed;
        private int _restUsesThisLayer;
        private readonly List<int> _shieldCharges = new List<int>();
        private readonly RecoveryBudget _shieldBudget;

        public event Action<DamageResult> Damaged;
        public event Action<RecoveryResult> Recovered;
        public event Action Died;

        public PlayerAttributes(AttributeRules rules)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            var problems = rules.Validate();
            if (problems.Count > 0)
                throw new ArgumentException("规则数值违规: " + string.Join("; ", problems.ToArray()), nameof(rules));

            _rules = rules;
            _max = new int[AttributeCount];
            _current = new int[AttributeCount];
            for (int i = 0; i < AttributeCount; i++)
            {
                _max[i] = rules.DefaultProfile[i];
                _current[i] = rules.DefaultProfile[i];
            }
            _budget = new RecoveryBudget(rules.GlobalRecoveryCap);
            _shieldBudget = new RecoveryBudget(rules.ShieldCap);
        }

        // —— 查询 ——

        public int Get(AttributeKind kind) => _current[(int)kind];
        public int GetMax(AttributeKind kind) => _max[(int)kind];
        public RecoveryBudget Budget => _budget;

        public int BodyPool => _current[(int)AttributeKind.Strength] + _current[(int)AttributeKind.Agility];
        public int MindPool => _current[(int)AttributeKind.Wit] + _current[(int)AttributeKind.Sanity];

        // 弱化（§4.1）：单项归零即弱化（域内只要留 1 点就不死）
        public bool IsWeakened(AttributeKind kind) => _current[(int)kind] == 0;

        // 死亡判定（§4.1）：同一域两项同时归零
        public bool IsDead => BodyPool == 0 || MindPool == 0;

        public int RestUsesRemainingThisLayer => _rules.RestUsesPerLayer - _restUsesThisLayer;
        public int ShieldPool { get { int sum = 0; for (int i = 0; i < _shieldCharges.Count; i++) sum += _shieldCharges[i]; return sum; } }
        public int ShieldAccountUsed => _shieldBudget.Used;
        public int ShieldAccountRemaining => _shieldBudget.Remaining;
        public int EchoSpringsRemaining => _rules.EchoSpringLimitPerMatch - _springsUsed;
        public int EchoSpringsUsed => _springsUsed; // 供跨场景接力读取（PlayerAttributesBody）

        public int[] SnapshotCurrents()
        {
            var copy = new int[AttributeCount];
            for (int i = 0; i < AttributeCount; i++) copy[i] = _current[i];
            return copy;
        }

        // —— 受伤 ——

        public DamageResult ApplyDamage(DamageDomain domain, int amount, int[] allocation = null, bool consumeShield = true)
        {
            var result = new DamageResult
            {
                Domain = domain,
                Requested = amount,
                Deltas = new int[AttributeCount],
            };
            if (amount <= 0) return result;

            // 护盾先行（§5.2.2）：先结算护盾与本轮一次性减伤，再入属性扣减；
            // 战斗轮末聚合分配时护盾已由引擎逐笔结清，走 consumeShield:false 防止二次扣充能
            if (consumeShield)
            {
                result.Shielded = ConsumeShield(amount);
                amount -= result.Shielded;
                if (amount <= 0)
                {
                    Damaged?.Invoke(result);
                    return result;
                }
            }

            bool wasDead = IsDead;
            DomainIndices(domain, out int canonicalA, out int canonicalB);

            int allocA, allocB;
            bool explicitAllocation = allocation != null && allocation.Length >= 2;
            if (explicitAllocation)
            {
                allocA = Math.Max(0, allocation[0]);
                allocB = Math.Max(0, allocation[1]);
                // 客户端/调用方只能表达分配意图，不能凭分配数组凭空增加伤害。
                // 超出请求量的部分按域内顺序截断，保证 Absorbed <= Requested。
                if (allocA > amount) allocA = amount;
                int remaining = amount - allocA;
                if (allocB > remaining) allocB = remaining;
            }
            else
            {
                allocA = amount - amount / 2; // 默认均摊：奇数点落域内第一项
                allocB = amount / 2;
            }

            // 扣减顺序与分配语义解耦：先扣当前值较小的一项，钳 0 溢量流向池较深的一项
            int first = canonicalA, second = canonicalB;
            int firstAlloc = allocA, secondAlloc = allocB;
            if (_current[canonicalA] > _current[canonicalB])
            {
                first = canonicalB; second = canonicalA;
                firstAlloc = allocB; secondAlloc = allocA;
            }

            int absorbedFirst = ApplyToAttribute(first, firstAlloc, result.Deltas);
            int spill = firstAlloc - absorbedFirst;
            int absorbedSecond = ApplyToAttribute(second, secondAlloc + spill, result.Deltas);
            result.Absorbed = absorbedFirst + absorbedSecond;

            for (int i = 0; i < AttributeCount; i++)
                if (result.Deltas[i] < 0 && _current[i] == 0 && _max[i] > 0)
                    result.Weakened = true;
            result.Killed = !wasDead && IsDead;

            Damaged?.Invoke(result);
            if (result.Killed) Died?.Invoke();
            return result;
        }

        // —— 恢复（三条通道共用全局账户，§7.7.1）——

        // 短休恢复（§12.1）：1 点/次、每人每层最多 2 次，域内二选一 = 由调用方指定四维之一；
        // "只能加到本房实际受损的域内"由休整流程层把关（Core 不掌握房间上下文）；
        // 次数在动作时即占用（满血恢复是玩家自己的浪费），资格不结转下层。
        public RecoveryResult Rest(AttributeKind target)
        {
            var result = NewResult(RecoverySource.Rest);
            if (RefuseIfDead(ref result)) return result;
            if (_restUsesThisLayer >= _rules.RestUsesPerLayer)
            {
                result.RefuseReason = "本层短休恢复次数已用完（每层最多 " + _rules.RestUsesPerLayer + " 次，§12.1）";
                Recovered?.Invoke(result);
                return result;
            }
            _restUsesThisLayer++;
            result.Gained = RecoverPoints((int)target, _rules.RestPointsPerLayer, result.Deltas);
            result.Success = true;
            Finish(ref result);
            return result;
        }

        // 药膏（§7.2 C01）：2 点可跨域任意拆分——目标序列轮转逐点分配（[力,神]=各 1 点；[力]=2 点全上）
        public RecoveryResult ApplySalve(AttributeKind[] targets)
        {
            var result = NewResult(RecoverySource.Salve);
            if (RefuseIfDead(ref result)) return result;
            if (targets == null || targets.Length == 0)
            {
                result.RefuseReason = "未指定恢复目标";
                Recovered?.Invoke(result);
                return result;
            }
            for (int point = 0; point < _rules.SalvePointsPerUse; point++)
            {
                int index = (int)targets[point % targets.Length];
                result.Gained += RecoverPoints(index, 1, result.Deltas);
            }
            result.Success = true;
            Finish(ref result);
            return result;
        }

        // 回响泉（§10.6 R2）：+2 神志，每局最多 2 泉；满神志饮用同样消耗次数（选择即代价）
        public RecoveryResult DrinkEchoSpring()
        {
            var result = NewResult(RecoverySource.EchoSpring);
            if (RefuseIfDead(ref result)) return result;
            if (_springsUsed >= _rules.EchoSpringLimitPerMatch)
            {
                result.RefuseReason = "回响泉每局最多 " + _rules.EchoSpringLimitPerMatch + " 处（§10.6 R2）";
                Recovered?.Invoke(result);
                return result;
            }
            _springsUsed++;
            result.Gained = RecoverPoints((int)AttributeKind.Sanity, _rules.EchoSpringPoints, result.Deltas);
            result.Success = true;
            Finish(ref result);
            return result;
        }

        // —— 护盾（§7.7.1 护盾账户，与治疗账户分账防"堆叠无敌"）——

        // 道具授予"下一次受击吸收 X"型充能；账户按实际吸收记账（上限 rules.ShieldCap），
        // 账户耗尽后再授予的护盾无效——购买限购之外的第二道闸（附录 C.6 分账推导）。
        public bool AddShield(int points)
        {
            if (points <= 0 || IsDead || _shieldBudget.Remaining <= 0) return false;
            _shieldCharges.Add(points);
            return true;
        }

        // 护盾结算（§5.2.2 先结算护盾与本轮一次性减伤，再汇总扣属性）：消耗队首充能并返回实际吸收点数。
        // 每笔充能只作用于下一次受击——命中即耗，无论是否吸满（"下一次受到的伤害 −X"语义）。
        public int ConsumeShield(int incomingAmount)
        {
            if (incomingAmount <= 0 || _shieldCharges.Count == 0) return 0;
            int charge = _shieldCharges[0];
            _shieldCharges.RemoveAt(0);
            int absorb = charge < incomingAmount ? charge : incomingAmount;
            int allowance = _shieldBudget.PeekAllowance(absorb);
            if (allowance < 0) allowance = 0;
            _shieldBudget.Consume(allowance);
            return allowance;
        }

        public int[] SnapshotShieldCharges()
        {
            return _shieldCharges.ToArray();
        }

        // —— 平台休整·域内重分配（§12.4 免费动作，不进治疗账户）——
        // 把当前域池在域内两项间重新摆放：合计守恒、单项不超出身初始上限；不能跨域凭空转移生命。
        public RedistributeResult Redistribute(DamageDomain domain, int firstValue, int secondValue)
        {
            DomainIndices(domain, out int indexA, out int indexB);
            var result = new RedistributeResult { Deltas = new int[AttributeCount] };
            if (IsDead) { result.RefuseReason = "已倒下（死亡即出局，无复活路径）"; return result; }
            if (firstValue < 0 || secondValue < 0) { result.RefuseReason = "重分配值不能为负"; return result; }
            if (firstValue > _max[indexA] || secondValue > _max[indexB])
            { result.RefuseReason = "单项不得超出身初始上限（§12.4）"; return result; }
            if (firstValue + secondValue != _current[indexA] + _current[indexB])
            { result.RefuseReason = "域池合计必须守恒（重分配只改损失落在哪项，不产生点数）"; return result; }
            result.Deltas[indexA] = firstValue - _current[indexA];
            result.Deltas[indexB] = secondValue - _current[indexB];
            _current[indexA] = firstValue;
            _current[indexB] = secondValue;
            result.Success = true;
            return result;
        }

        // 层末进入下一层：短休恢复资格随新层恢复、不结转（§12.2；回响泉是每局额度，不重置）
        public void BeginNewLayer()
        {
            _restUsesThisLayer = 0;
        }

        // 跨场景接力（PlayerAttributesBody 场景切换用）：属性现值、已用治疗账户、已用泉数、护盾账户与充能一并带回
        public void RestoreCrossSceneState(int[] currents, int recoveryUsed, int springsUsed, int shieldAccountUsed, int[] shieldCharges)
        {
            if (currents == null || currents.Length != AttributeCount) return;
            for (int i = 0; i < AttributeCount; i++)
            {
                int v = currents[i];
                if (v < 0) v = 0;
                if (v > _max[i]) v = _max[i];
                _current[i] = v;
            }
            _budget.Restore(recoveryUsed < 0 ? 0 : recoveryUsed);
            _springsUsed = springsUsed < 0 ? 0 : springsUsed;
            if (_springsUsed > _rules.EchoSpringLimitPerMatch)
                _springsUsed = _rules.EchoSpringLimitPerMatch;
            _shieldBudget.Restore(shieldAccountUsed < 0 ? 0 : shieldAccountUsed);
            _shieldCharges.Clear();
            if (shieldCharges != null)
                for (int i = 0; i < shieldCharges.Length; i++)
                    if (shieldCharges[i] > 0) _shieldCharges.Add(shieldCharges[i]);
            _restUsesThisLayer = 0; // 新场景=新层开始，短休恢复资格可用
        }

        // —— 内部 ——

        private static void DomainIndices(DamageDomain domain, out int first, out int second)
        {
            if (domain == DamageDomain.Body) { first = (int)AttributeKind.Strength; second = (int)AttributeKind.Agility; }
            else { first = (int)AttributeKind.Wit; second = (int)AttributeKind.Sanity; }
        }

        private int ApplyToAttribute(int index, int requested, int[] deltas)
        {
            int take = requested < _current[index] ? requested : _current[index];
            if (take > 0)
            {
                _current[index] -= take;
                deltas[index] -= take;
            }
            return take;
        }

        // 恢复点落账：先过全局账户（Peek），再受单项上限（room）截断，只记实际落上的量
        private int RecoverPoints(int index, int points, int[] deltas)
        {
            if (index < 0 || index >= AttributeCount || points <= 0) return 0;
            int allowance = _budget.PeekAllowance(points);
            if (allowance < 0) allowance = 0; // 坏数据防御：账户透支时按 0 处理，绝不让"负恢复"入账
            int room = _max[index] - _current[index];
            int gained = allowance < room ? allowance : room;
            if (gained > 0)
            {
                _current[index] += gained;
                deltas[index] += gained;
                _budget.Consume(gained);
            }
            return gained;
        }

        private RecoveryResult NewResult(RecoverySource source)
        {
            return new RecoveryResult { Source = source, Deltas = new int[AttributeCount], RefuseReason = null };
        }

        // RecoveryResult 是 struct——以下两个出口方法必须按 ref 接收，
        // 否则写进副本的 Success/RefuseReason 会被静默丢弃（测试曾抓到"账户耗尽仍报成功"）
        private bool RefuseIfDead(ref RecoveryResult result)
        {
            if (!IsDead) return false;
            result.RefuseReason = "已倒下（死亡即出局，无复活路径）";
            Recovered?.Invoke(result);
            return true;
        }

        // 0 恢复的两种成因必须分开：账户耗尽是规则拒绝（Success=false），满血是玩家浪费（Success 保持 true）
        private void Finish(ref RecoveryResult result)
        {
            if (result.Gained > 0)
            {
                Recovered?.Invoke(result);
                return;
            }
            if (_budget.Remaining <= 0)
            {
                result.Success = false;
                result.RefuseReason = "全局恢复账户已耗尽（上限 " + _rules.GlobalRecoveryCap + " 点，§7.7.1）";
            }
            else
            {
                result.RefuseReason = "目标属性已满，无可恢复余量";
            }
            Recovered?.Invoke(result);
        }
    }
}
