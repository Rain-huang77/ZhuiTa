using UnityEngine;
using FallTower.Core;

namespace FallTower.Gameplay
{
    // 对局随机单一入口（DEVELOPMENT §2.5 红线：一切影响对局结算的随机都从这里走）。
    // 单机默认实现=引擎随机；联机阶段 2 由主机权威实现替换 Current（客户端只收结果，§19）。
    // 表现层随机（视觉散布/菜单验证码/烛火噪声）不经此类。
    // 便利方法对齐既有消费点语义：
    // - Roll(sides)              [1, sides]（ICombatRandom 原口径，战斗骰）
    // - Range(min, max)          闭区间 [min, max]（原 Random.Range(min, max+1) 掉落带）
    // - Percent()                [0, 100) 浮点，0.01 粒度（原 Random.value*100 盲盒档位）
    // - Index(count)             [0, count)（原 Random.Range(0, n) 抽取/洗牌）
    public static class GameRandom
    {
        private sealed class EngineRandom : ICombatRandom
        {
            public int Roll(int sides)
            {
                return UnityEngine.Random.Range(1, sides + 1);
            }
        }

        private static ICombatRandom _current = new EngineRandom();

        // 联机期主机注入密封随机流（跨场景不重置；替换实现需保证线程内确定性掷骰）
        public static ICombatRandom Current
        {
            get { return _current; }
            set { if (value != null) _current = value; }
        }

        public static int Roll(int sides)
        {
            return sides <= 0 ? 0 : _current.Roll(sides);
        }

        public static int Range(int minInclusive, int maxInclusive)
        {
            if (maxInclusive < minInclusive) return minInclusive;
            return minInclusive + _current.Roll(maxInclusive - minInclusive + 1) - 1;
        }

        public static float Percent()
        {
            // Roll(10000) ∈ [1,10000] → {0, 0.01, …, 99.99}，覆盖原连续 roll 的全部档位边界
            return (_current.Roll(10000) - 1) * 0.01f;
        }

        public static int Index(int count)
        {
            return count <= 0 ? 0 : _current.Roll(count) - 1;
        }
    }
}
