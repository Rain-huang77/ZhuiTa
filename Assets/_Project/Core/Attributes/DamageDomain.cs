namespace FallTower.Core
{
    // 双伤害域（V2.0 §5.2）：物理伤害扣身体域（力+敏），精神伤害扣精神域（智+神）。
    // 死亡判定按域结算：同域两项同时归零才死（§4.1）。
    public enum DamageDomain
    {
        Body = 0, // 身体域：力量 + 敏捷
        Mind = 1, // 精神域：智慧 + 神志
    }
}
