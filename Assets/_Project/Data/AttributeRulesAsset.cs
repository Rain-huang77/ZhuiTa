using UnityEngine;

namespace FallTower.Data
{
    using FallTower.Core;

    // 属性与恢复数值表（DEVELOPMENT §2.6 数值不进代码）：策划调平衡只改本资产，不动代码不重编译。
    // 字段默认值 = V2.0 §7.7.1/§12.2 的设计锚点（治疗账户 17 = 休息7+药膏6+回响泉4），
    // 资产本体由菜单「FallTower/生成属性与怪物数值表」落盘到 Data/Values/。
    [CreateAssetMenu(fileName = "attribute_rules", menuName = "FallTower/Attribute Rules")]
    public class AttributeRulesAsset : ScriptableObject
    {
        [SerializeField] private int _restPointsPerLayer = 1;       // §12.2 休息 1 点/层
        [SerializeField] private int _salvePointsPerUse = 2;         // §7.2 C01 药膏 2 点/个（可跨域）
        [SerializeField] private int _echoSpringPoints = 2;         // §10.6 R2 回响泉 +2 神志
        [SerializeField] private int _echoSpringLimitPerMatch = 2;  // R2 每局最多 2 泉
        [SerializeField] private int _globalRecoveryCap = 17;        // §7.7.1 治疗账户上限（护盾另账）
        [SerializeField] private int _totalPoints = 36;             // §4.2 红线：出身总点数恒 36
        [SerializeField] private int _singleAttrMax = 12;            // §4.2 红线：单项 ≤ 12

        [Header("灰盒默认出身（正式版由 14 职业出身表覆盖，总点数仍恒 36）")]
        [SerializeField] private int _defaultStrength = 9;
        [SerializeField] private int _defaultAgility = 9;
        [SerializeField] private int _defaultWit = 9;
        [SerializeField] private int _defaultSanity = 9;

        // 注入 Core：Gameplay 层在 Awake 里调用一次，规则引擎不持有引擎对象（DEVELOPMENT §1）
        public AttributeRules BuildRules()
        {
            return new AttributeRules
            {
                RestPointsPerLayer = _restPointsPerLayer,
                SalvePointsPerUse = _salvePointsPerUse,
                EchoSpringPoints = _echoSpringPoints,
                EchoSpringLimitPerMatch = _echoSpringLimitPerMatch,
                GlobalRecoveryCap = _globalRecoveryCap,
                TotalPoints = _totalPoints,
                SingleAttrMax = _singleAttrMax,
                DefaultProfile = new[] { _defaultStrength, _defaultAgility, _defaultWit, _defaultSanity },
            };
        }
    }
}
