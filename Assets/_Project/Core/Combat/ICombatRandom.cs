namespace FallTower.Core
{
    // 战斗随机源：密封随机流由宿主注入（联机版只在主机侧掷骰后广播结果，§19；
    // 撤离追击检定等一切战斗随机都从这里走）。单元测试用固定实现保证确定性。
    public interface ICombatRandom
    {
        int Roll(int sides); // 返回 [1, sides]
    }
}
