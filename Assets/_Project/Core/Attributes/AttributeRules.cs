using System.Collections.Generic;

namespace FallTower.Core
{
    // 纯数据载体（DEVELOPMENT §2.6 数值不进代码）：全部锚点由 Data 层 ScriptableObject 注入，
    // Core 自身不携带任何默认数值；红线校验（§4.2 总点数恒 36、单项 ≤12）在这里统一执行。
    public sealed class AttributeRules
    {
        public int RestPointsPerLayer;       // 短休恢复点/次（V2.0(3) §12.1 = 1）
        public int RestUsesPerLayer;         // 短休恢复次数/层（§12.1 每人每层最多 2 次 = 2）
        public int SalvePointsPerUse;        // 药膏恢复点/个（§7.2 C01 = 2，可跨域）
        public int EchoSpringPoints;         // 回响泉恢复点/泉（§10.6 R2 = 2，只加神志）
        public int EchoSpringLimitPerMatch;  // 回响泉每局次数上限（R2 = 2）
        public int GlobalRecoveryCap;        // 全局治疗账户上限（§7.7.1 = 24：短休14+药膏6+回响泉4）
        public int ShieldCap;                // 护盾账户上限（§7.7.1 = 6：针剂1×2+蜡盾2×2；另账，不与治疗共用）
        public int TotalPoints;              // 出身总点数红线（§4.2 = 36）
        public int SingleAttrMax;            // 单项上限红线（§4.2 = 12）
        public int[] DefaultProfile;         // 灰盒默认出身四维（下标序 = AttributeKind；正式版由出身表覆盖）

        // 红线校验：返回违规清单，空列表 = 通过。出身表/数值表改动必须先过这里再进测试（DEVELOPMENT §6）。
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (RestPointsPerLayer <= 0) problems.Add("短休恢复点/次必须为正");
            if (RestUsesPerLayer <= 0) problems.Add("短休恢复次数/层必须为正");
            if (ShieldCap < 0) problems.Add("护盾账户上限不能为负");
            if (SalvePointsPerUse <= 0) problems.Add("药膏点/个必须为正");
            if (EchoSpringPoints <= 0) problems.Add("回响泉点数必须为正");
            if (EchoSpringLimitPerMatch < 0) problems.Add("回响泉每局次数不能为负");
            if (GlobalRecoveryCap <= 0) problems.Add("全局恢复上限必须为正");
            if (SingleAttrMax <= 0) problems.Add("单项上限必须为正");

            if (DefaultProfile == null || DefaultProfile.Length != 4)
            {
                problems.Add("默认出身必须是 4 项（力/敏/智/神）");
                return problems;
            }

            int sum = 0;
            for (int i = 0; i < DefaultProfile.Length; i++)
            {
                if (DefaultProfile[i] < 0) problems.Add("属性点不能为负（下标 " + i + "）");
                if (DefaultProfile[i] > SingleAttrMax)
                    problems.Add("单项 " + DefaultProfile[i] + " 超过上限 " + SingleAttrMax + "（红线 2）");
                sum += DefaultProfile[i];
            }
            if (sum != TotalPoints)
                problems.Add("出身总点数 " + sum + " ≠ " + TotalPoints + "（红线 1：总点数恒定）");
            return problems;
        }
    }
}
