using System;
using UnityEngine;

namespace FallTower.Data
{
    // 事件类型权重表（§10.1 表 10-1）：Job8 场景扩产时按权重抽事件的唯一数据源。
    // 特殊事件（§10.7）不在权重抽取内——由各自触发条件（概率/层数）单独投放。
    [CreateAssetMenu(fileName = "event_weights", menuName = "FallTower/Event Weight Table")]
    public class EventWeightTableAsset : ScriptableObject
    {
        [Serializable]
        public class WeightRow
        {
            public EventDefinition.EventKind kind;
            public int weightPercent;      // 抽取权重（表 10-1：战斗25/解密20/陷阱20/交易20/奖励15）
        }

        public WeightRow[] weights;
    }
}
