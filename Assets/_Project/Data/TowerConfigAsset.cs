using System;
using UnityEngine;

namespace FallTower.Data
{
    // 塔层/段位结构表（§11.1 段位强度系数、§11.2 路径规则与单层走表、§8.6 遭遇组合、§8.7 精英首杀带）：
    // Job8 场景矩阵扩产与走表预算的唯一数据源。遭遇组合以 monsterId + 数量区间结构化存储，供扩产摆放器消费。
    [CreateAssetMenu(fileName = "tower_config", menuName = "FallTower/Tower Config")]
    public class TowerConfigAsset : ScriptableObject
    {
        [Serializable]
        public class EncounterEntry
        {
            public string monsterId;   // E01/H01/G02…（对位 Data/Values/Monsters 资产）
            public int min;            // 数量区间（4 人路径基线，实际按入路人数缩放 §8.6）
            public int max;
        }

        [Serializable]
        public class EncounterGroup
        {
            public string groupId;     // "一段·塔鼠群" 等展示名
            public EncounterEntry[] units;
        }

        [Serializable]
        public class SegmentRow
        {
            [Range(1, 3)] public int tier;               // 难度段位（1-2 层 / 3-4 层 / 5-7 层）
            public float strengthScale;                  // 强度系数（§11.1：1.0 / 1.3 / 1.6）
            public int exploreSeconds46;                 // 单层探索走表（§11.2 按 4-6 人）
            public int exploreSeconds79;                 // 7-9 人
            public int exploreSeconds1012;               // 10-12 人
            public int routes46;                         // 路径数（§11.2：max(2, ⌈人数/3⌉)，≤4）
            public int routes79;
            public int routes1012;
            public EncounterGroup[] standardEncounters;  // §8.6 标准组合
            public EncounterGroup[] eliteEncounters;     // §8.6 精英组合
            public string eliteFirstKillDrop;            // §8.7 精英首杀掉落带（文本锚，Job8 细化）
        }

        public SegmentRow[] segments;
    }
}
