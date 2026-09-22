namespace FallTower.Core
{
    // 全局治疗账户（V2.0 §7.7.1）：休息+药膏+回响泉共用一个上限，护盾另账不在此列。
    // 这个上限的存在理由是让内奸暗手保持不可逆（附录 C.6）——放开限购等于抹掉 46% 的威胁份额。
    // 记账口径：只记"实际恢复到属性上的点数"，满血尝试不烧账户（回响泉满神志时不该白扣预算）。
    public sealed class RecoveryBudget
    {
        private readonly int _cap;
        private int _used;

        public RecoveryBudget(int cap) { _cap = cap; }

        public int Cap => _cap;
        public int Used => _used;
        public int Remaining => _cap - _used;

        // 本次最多允许的恢复点数（先问后扣，避免"先回满再发现超账"的回滚路径）
        public int PeekAllowance(int requested) => requested < Remaining ? requested : Remaining;

        // 提交实际恢复量；调用方必须保证 points ≤ PeekAllowance 的返回值
        public void Consume(int points)
        {
            if (points <= 0) return;
            _used += points;
            if (_used > _cap) _used = _cap;
        }

        // 跨场景接力恢复（PlayerAttributesBody 场景切换时写入/读回）；越界值一律钳回 [0, cap]
        public void Restore(int used)
        {
            if (used < 0) used = 0;
            if (used > _cap) used = _cap;
            _used = used;
        }
    }
}
