using UnityEngine;
using FallTower.Core;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 所选角色的对局侧宿主（「角色脚本」运行时部分，2026-10-09 出身表接入）：
    // Lobby 选人（CharacterSelection）→ 本组件在 PlayerAttributesBody 构建属性前解析所选角色，
    // 由其 Awake 调用 OverwriteProfile 把出身四维写进规则构建结果（经授权的解冻最小接口）——
    // 之后 Core 的 PlayerAttributes 用同一套 Validate() 把关（总点数恒 36、单项 ≤ 12），构建流程
    // 与默认出身完全同路。未选人（直开场景调试）不覆盖，保持 AttributeRulesAsset 默认出身，
    // 与 SelectedPlayerCostume「未选人保留原模型」口径一致。
    //
    // TODO(技术负责人): 初始装备发放与技能效果待物品/战斗/侦读/锻造系统接入（原文见 RoleDefinition.Kit；
    // 如商人开局 +3 币走 PlayerInventory.AddCoins——发放需「新对局」边界信号，层间重生不可重复发）。
    [DefaultExecutionOrder(-100)] // 必须早于 PlayerAttributesBody（order 0）：出身要在其 Awake 构建属性前落位
    public class PlayerRoleBody : MonoBehaviour
    {
        // 14 份出身资产，顺序 = Resources/prisoners.json（Lobby 选人索引直接对位）；
        // 由菜单「FallTower/生成角色出身表」幂等挂接
        [SerializeField] private RoleDefinition[] _roles;

        private RoleDefinition _role;

        public RoleDefinition Role => _role;
        public bool HasRole => _role != null;

        // 运行时登记（禁 Find 红线的合法替代通路，同 PlayerAttributesBody.Latest 模式）：
        // GM 面板/HUD 等观察者显式取用；正式版 NGO 接入后由 IsLocalPlayer 判定取代
        private static PlayerRoleBody _latest;
        public static PlayerRoleBody Latest => _latest;
        public static event System.Action<PlayerRoleBody> Spawned;

        private void Awake()
        {
            _latest = this;
            Spawned?.Invoke(this);

            if (_roles == null || _roles.Length == 0)
            {
                Debug.LogWarning("[Role] 出身表未接线（_roles 为空）——先运行菜单 FallTower/生成角色出身表；本局保持默认出身");
                return;
            }
            if (!CharacterSelection.HasSelection) return; // 未选人：默认出身

            int index = CharacterSelection.SelectedIndex;
            if (index < 0 || index >= _roles.Length)
            {
                Debug.LogWarning("[Role] 选人索引 " + index + " 超出出身表（0~" + (_roles.Length - 1) + "），保持默认出身");
                return;
            }
            var role = _roles[index];
            if (role == null)
            {
                Debug.LogWarning("[Role] 出身表[" + index + "] 资产引用缺失，保持默认出身");
                return;
            }

            _role = role;
            var title = string.IsNullOrEmpty(role.Title) ? string.Empty : "「" + role.Title + "」";
            Debug.Log("[Role] 本局出身：" + role.Job + " " + role.DisplayName + title
                + " 四维 " + role.Strength + "/" + role.Agility + "/" + role.Wit + "/" + role.Sanity
                + "（" + role.Positioning + "）");
        }

        // PlayerAttributesBody.Awake 在 BuildRules() 后调用（本组件执行序更早，选人已解析）：
        // 只改 DefaultProfile 一处，红线校验（36/≤12）仍由 PlayerAttributes 构建前的 Validate() 把关
        public bool OverwriteProfile(AttributeRules rules)
        {
            if (rules == null || _role == null) return false;
            rules.DefaultProfile = _role.BuildProfile();
            return true;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(_latest, this)) _latest = null;
        }
    }
}
