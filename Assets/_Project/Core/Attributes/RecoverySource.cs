namespace FallTower.Core
{
    // 恢复来源（V2.0 §12.2 / §7.2 C01 / §10.6 R2）：三条通道共享同一个全局治疗账户（§7.7.1），
    // 分账的意义是让内奸暗手保持不可逆——恢复上限锁死（DEVELOPMENT §6 测试项）。
    public enum RecoverySource
    {
        Rest = 0,      // 休息：1 点/层，域内二选一
        Salve = 1,     // 药膏：2 点/个，可跨域
        EchoSpring = 2, // 回响泉：+2 神志，每局最多 2 泉
    }
}
