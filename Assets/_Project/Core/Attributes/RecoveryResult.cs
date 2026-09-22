namespace FallTower.Core
{
    // 一次恢复的结算回执。Success=false 时 RefuseReason 给出人话原因（次数用尽/账户耗尽/已倒下），
    // 供 UI 直接展示；满血导致的 0 恢复算 Success=true——那是玩家自己的浪费选择，不是规则拒绝。
    public struct RecoveryResult
    {
        public RecoverySource Source;
        public bool Success;
        public int Gained;           // 实际恢复点数（受属性上限与全局账户截断）
        public int[] Deltas;          // 长度 4，恢复方向为正
        public string RefuseReason;   // null=成功；失败/受限原因
    }
}
