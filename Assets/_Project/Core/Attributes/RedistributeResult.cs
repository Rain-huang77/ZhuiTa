namespace FallTower.Core
{
    // 平台休整域内重分配的结算回执（§12.4）：免费动作、不进治疗账户，只报告摆放是否成立。
    public struct RedistributeResult
    {
        public bool Success;
        public int[] Deltas;        // 长度 4，重分配方向（域内一项增一项减，有正有负）
        public string RefuseReason; // null=成功
    }
}
