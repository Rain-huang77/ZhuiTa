using System;

namespace FallTower.Core
{
    // 四属性状态机（V2.0 §4.1/§5.1/§12.2）：受伤分配、三条恢复通道、弱化与死亡判定。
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
        private bool _restUsedThisLayer;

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

        public bool CanRestThisLayer => !_restUsedThisLayer;
        public int EchoSpringsRemaining => _rules.EchoSpringLimitPerMatch - _springsUsed;
        public int EchoSpringsUsed => _springsUsed; // 供跨场景接力读取（PlayerAttributesBody）

        public int[] SnapshotCurrents()
        {
            var copy = new int[AttributeCount];
            for (int i = 0; i < AttributeCount; i++) copy[i] = _current[i];
            return copy;
        }

        // —— 受伤 ——

        public DamageResult ApplyDamage(DamageDomain domain, int amount, int[] allocation = null)
        {
            var result = new DamageResult
            {
                Domain = domain,
                Requested = amount,
                Deltas = new int[AttributeCount],
            };
            if (amount <= 0) return result;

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

        // 休息（§12.2）：1 点/层，域内二选一 = 由调用方指定四维之一；次数在动作时即占用（满血休息是玩家自己的浪费）
        public RecoveryResult Rest(AttributeKind target)
        {
            var result = NewResult(RecoverySource.Rest);
            if (RefuseIfDead(ref result)) return result;
            if (_restUsedThisLayer)
            {
                result.RefuseReason = "本层已休息（休息每层 1 次，§12.2）";
                Recovered?.Invoke(result);
                return result;
            }
            _restUsedThisLayer = true;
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

        // 层末进入下一层：休息次数随新层恢复（回响泉是每局额度，不重置）
        public void BeginNewLayer()
        {
            _restUsedThisLayer = false;
        }

        // 跨场景接力（PlayerAttributesBody 场景切换用）：属性现值、已用治疗账户、已用泉数一并带回
        public void RestoreCrossSceneState(int[] currents, int recoveryUsed, int springsUsed)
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
            _restUsedThisLayer = false; // 新场景=新层开始，休息次数可用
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
