namespace FallTower.Core
{
    // 检定门槛系统（V2.0(3) §4.2 红线 4）：全塔只允许 8 / 11 / 18 三档，不新增门槛值。
    // 过档 = 裸属性达标；诅咒错乱（门槛+2）、运动员爆发力（力量+2 计）、学生临摹（门槛−1~−3）
    // 等修正一律以 bonus/threshold 偏移进入 Evaluate，不得另立档位。
    public static class CheckGates
    {
        public const int Basic = 8;    // 基础档：侦读 / 开锁 / 落石走廊 / 星盘对位
        public const int Expert = 11;  // 专家档：烛影谜墙 / 断桥天平推理 / 低语碑文
        public const int Extreme = 18; // 极限档：断桥天平配重（力合计）等强制协作

        public static bool Passes(int attributeCurrent, int threshold, int bonus = 0)
        {
            return attributeCurrent + bonus >= threshold;
        }

        public static CheckResult Evaluate(int attributeCurrent, int threshold, int bonus = 0)
        {
            int effective = attributeCurrent + bonus;
            bool passed = effective >= threshold;
            return new CheckResult
            {
                Attribute = attributeCurrent,
                Threshold = threshold,
                Passed = passed,
                Shortfall = passed ? 0 : threshold - effective,
            };
        }
    }

    // 一次检定的回执（供事件面板展示"过档 / 差 X 点"）。
    public struct CheckResult
    {
        public bool Passed;
        public int Attribute;  // 参与检定的属性当前值
        public int Threshold; // 实际门槛（已含门槛侧修正）
        public int Shortfall; // 差几点过档（0=过档）
    }
}
