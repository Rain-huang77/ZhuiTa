using UnityEngine;

namespace FallTower.Data
{
    // 14 职业出身表（策划案「十四职业总表」）：出身四维与定位/装备只进资产不进代码（DEVELOPMENT §2.6）。
    // 资产由菜单「FallTower/生成角色出身表」按总表锚点落盘到 Data/Values/Roles/——团结引擎 .meta guid
    // 为加密格式，手写 .asset 会引用断裂，必须经编辑器 API（同 GameDataAuthoring 口径）。
    // 数值的长期家在本资产 Inspector；重跑菜单会以总表锚点覆盖，调过数值要保留勿重跑。
    // 菜单同时把四维/职业/姓名同步回 Resources/prisoners.json，保证 Lobby 档案显示与出身表共源
    // （罪行/配色/配件仍以 JSON 为家——本资产不复制这些字段，避免双家漂移）。
    [CreateAssetMenu(fileName = "role_", menuName = "FallTower/Role Definition")]
    public class RoleDefinition : ScriptableObject
    {
        [Header("身份（与 Resources/prisoners.json 同序：1-14）")]
        [SerializeField] private int _index;                 // 出身表行号 1-14 = Lobby 选人索引 + 1
        [SerializeField] private string _job;                // 作家 / 工匠 / 猎人…
        [SerializeField] private string _displayName;       // 温砚秋 / 陆钏…
        [SerializeField] private string _title;              // 笔 / 砧 / 灰隼…（可空：学生、侦探无称号）

        [Header("定位与初始装备（技能原文随装备留档，待各系统接入后逐个点亮）")]
        [SerializeField, TextArea(2, 3)] private string _positioning; // 情报 / 侦读 / 书面公示…
        [SerializeField, TextArea(2, 3)] private string _kit;        // 手稿本（侦读 +1 行细节）…

        [Header("出身四维（红线：总点数恒 36、单项 ≤ 12，校验在 AttributeRules.Validate）")]
        [SerializeField] private int _strength;   // 力
        [SerializeField] private int _agility;   // 敏
        [SerializeField] private int _wit;        // 智
        [SerializeField] private int _sanity;     // 神

        public int Index => _index;
        public string Job => _job;
        public string DisplayName => _displayName;
        public string Title => _title;
        public string Positioning => _positioning;
        public string Kit => _kit;
        public int Strength => _strength;
        public int Agility => _agility;
        public int Wit => _wit;
        public int Sanity => _sanity;

        // 下标序 = AttributeKind（力/敏/智/神），直接可作为 AttributeRules.DefaultProfile
        public int[] BuildProfile()
        {
            return new[] { _strength, _agility, _wit, _sanity };
        }
    }
}
