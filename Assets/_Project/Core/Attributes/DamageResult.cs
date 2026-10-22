namespace FallTower.Core
{
    // 一次伤害的结算回执：只报告事实，不做日志（Core 无引擎依赖，需要日志由上层注入——DEVELOPMENT §1）。
    // Deltas 按 AttributeKind 序存负值（受伤方向的点数变动），事件级触发、不进每帧路径，允许数组分配。
    public struct DamageResult
    {
        public DamageDomain Domain;
        public int Requested;   // 请求扣减的点数
        public int Shielded;   // 被护盾充能吸收的点数（§5.2.2 先于属性扣减结算，Absorbed 不含这部分）
        public int Absorbed;   // 实际扣减点数（守恒口径：默认分配下恒等于 min(Requested−Shielded, 域池剩余)）
        public int[] Deltas;   // 长度 4，受伤方向为负
        public bool Weakened;  // 本次是否有属性从 >0 跌到 0（弱化，§4.1）
        public bool Killed;    // 本次是否触发死亡（同域两项归零）
    }
}
