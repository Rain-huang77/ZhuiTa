using UnityEngine;

namespace FallTower.Data
{
    using FallTower.Core;

    // 属性与恢复数值表（DEVELOPMENT §2.6 数值不进代码）：策划调平衡只改本资产，不动代码不重编译。
    // 字段默认值 = V2.0(3) §7.7.1/§12.1 的设计锚点（治疗账户 24 = 短休14+药膏6+回响泉4；护盾另账 ≤6），
    // 资产本体由菜单「FallTower/生成属性与怪物数值表」落盘到 Data/Values/。
    [CreateAssetMenu(fileName = "attribute_rules", menuName = "FallTower/Attribute Rules")]
    public class AttributeRulesAsset : ScriptableObject
    {
        [SerializeField] private int _restPointsPerLayer = 1;       // §12.1 短休恢复 1 点/次
        [SerializeField] private int _restUsesPerLayer = 2;          // §12.1 每人每层最多 2 次（基础恢复 14 点/局）
        [SerializeField] private int _salvePointsPerUse = 2;         // §7.2 C01 药膏 2 点/个（可跨域）
        [SerializeField] private int _echoSpringPoints = 2;         // §10.6 R2 回响泉 +2 神志
        [SerializeField] private int _echoSpringLimitPerMatch = 2;  // R2 每局最多 2 泉
        [SerializeField] private int _globalRecoveryCap = 24;        // §7.7.1 治疗账户上限（短休14+药膏6+回响泉4）
        [SerializeField] private int _shieldCap = 6;                  // §7.7.1 护盾账户上限（针剂1×2+蜡盾2×2，另账）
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
                RestUsesPerLayer = _restUsesPerLayer,
                SalvePointsPerUse = _salvePointsPerUse,
                EchoSpringPoints = _echoSpringPoints,
                EchoSpringLimitPerMatch = _echoSpringLimitPerMatch,
                GlobalRecoveryCap = _globalRecoveryCap,
                ShieldCap = _shieldCap,
                TotalPoints = _totalPoints,
                SingleAttrMax = _singleAttrMax,
                DefaultProfile = new[] { _defaultStrength, _defaultAgility, _defaultWit, _defaultSanity },
            };
        }
    }
}
