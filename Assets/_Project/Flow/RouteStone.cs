using UnityEngine;
using FallTower.Core;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // Flow 层启动时注入奖励发放回调（Gameplay→Inventory 成环不可直引，经此委托）
    internal static class RewardDelivererBootstrap
    {
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterSceneLoad)]
        internal static void Install()
        {
            FallTower.Gameplay.SessionFlow.RewardDeliverer = item => FallTower.Inventory.PlayerInventory.Latest?.AddItem(item, 1);
            // 战利品币通道（Job5）：正=发放、负=偷取（拾荒 TrySpendCoins；AddCoins 只收正数）
            FallTower.Gameplay.SessionFlow.CoinTransfer = delta =>
            {
                var inv = FallTower.Inventory.PlayerInventory.Latest;
                if (inv == null) return;
                if (delta >= 0) inv.AddCoins(delta);
                else inv.TrySpendCoins(-delta);
            };
        }
    }
}

namespace FallTower.Gameplay
{
    // 路径石碑（V2.0(3) §11.3 石碑侦读）：选路大厅交互，按侦读者智慧三档出报：
    //   智 ≥8 = 真实简报（各房间事件类型+预警）；4-7 = 模糊诗句（残缺信息）；≤3 = 必定误读（反向信息）。
    // 单机 demo：玩家自己侦读自己看（简报只在侦读者屏幕——多人版按人下发）。
    // 简报只写类型与预警，不剧透具体收益（§11.3 口径：谎有土壤、对账有纪要碑）。
    public class RouteStone : MonoBehaviour
    {
        [SerializeField] private EventDefinition[] _pathRooms; // 本层一条路径的房间事件（真实情报源）
        [SerializeField] private KeyCode _interactKey = KeyCode.E;

        private bool _playerInside;

        // 模糊档意象暗语（2026-10-21 用户拍板：不露类型名与首字，用文字暗示；"贴图遮挡"方案留给美术管线的碑文贴图资产）。
        // 每类型一句感官暗语——给线索不给答案，贴合 §11.3"模糊诗句=残缺信息"口径；误读档仍用类型名（谎言要有具体内容才像真的）。
        private static string VagueHint(EventDefinition.EventKind kind)
        {
            switch (kind)
            {
                case EventDefinition.EventKind.Combat: return "风里有铁锈与磨牙的低吼";
                case EventDefinition.EventKind.Puzzle: return "听得见齿轮与星轨咬合";
                case EventDefinition.EventKind.Trap: return "影子底下似有针脚";
                case EventDefinition.EventKind.Trade: return "有人在轻声数钱币";
                case EventDefinition.EventKind.Reward: return "飘来一股甜得发腻的香气";
                default: return "一种说不清的感觉";
            }
        }

        // 误读置换表（必定误读档）：类型间的固定置换——不透露真实分布
        private static EventDefinition.EventKind Misread(EventDefinition.EventKind kind)
        {
            switch (kind)
            {
                case EventDefinition.EventKind.Combat: return EventDefinition.EventKind.Trade;
                case EventDefinition.EventKind.Trade: return EventDefinition.EventKind.Combat;
                case EventDefinition.EventKind.Puzzle: return EventDefinition.EventKind.Trap;
                case EventDefinition.EventKind.Trap: return EventDefinition.EventKind.Reward;
                default: return EventDefinition.EventKind.Puzzle; // Reward→Puzzle
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if ((other as CharacterController) != null) _playerInside = true;
        }

        private void OnTriggerExit(Collider other)
        {
            if ((other as CharacterController) != null) _playerInside = false;
        }

        private void Update()
        {
            if (_playerInside && !EventPanel.IsOpen && Input.GetKeyDown(_interactKey)) Read();
        }

        public void Read()
        {
            if (_pathRooms == null || _pathRooms.Length == 0) return;
            var attrBody = PlayerAttributesBody.Latest;
            int wit = attrBody != null && attrBody.HasAttributes ? attrBody.Attributes.Get(AttributeKind.Wit) : 0;

            var sb = new System.Text.StringBuilder();
            if (wit >= CheckGates.Basic)
            {
                sb.Append("碑文清晰——本层路径简报：\n");
                for (int i = 0; i < _pathRooms.Length; i++)
                {
                    var room = _pathRooms[i];
                    if (room == null) continue;
                    sb.Append("房 ").Append(i + 1).Append("：").Append(EventDefinition.KindName(room.Kind));
                    if (room.Kind == EventDefinition.EventKind.Trap) sb.Append("（机关预警：留神脚下）");
                    if (room.Kind == EventDefinition.EventKind.Combat) sb.Append("（" + (string.IsNullOrEmpty(room.EncounterNote) ? "有敌影" : room.EncounterNote) + "）");
                    sb.Append('\n');
                }
                sb.Append("侦读（智 ").Append(wit).Append(" ≥ 8）：真实简报");
                // §11.3 对冲 2：作家出身侦读附带 1 行不可伪造的细节（拆谎工具；谎有土壤、对账有工具）
                var roleBody = PlayerRoleBody.Latest;
                if (roleBody != null && roleBody.HasRole && !string.IsNullOrEmpty(roleBody.Role.Job)
                    && roleBody.Role.Job.Contains("作家"))
                {
                    int traps = 0;
                    for (int i = 0; i < _pathRooms.Length; i++)
                        if (_pathRooms[i] != null && _pathRooms[i].Kind == EventDefinition.EventKind.Trap) traps++;
                    sb.Append("\n手稿印证（作家，不可伪造）：本路机关 ").Append(traps).Append(" 处");
                }
            }
            else if (wit >= GameConfigAsset.Active.routeStoneVagueMinWit) // 模糊诗句档下限（§11.3，数值走 game_config）
            {
                sb.Append("碑文残缺，只余断句——\n");
                for (int i = 0; i < _pathRooms.Length; i++)
                {
                    var room = _pathRooms[i];
                    if (room == null) continue;
                    sb.Append("房 ").Append(i + 1).Append("：").Append(VagueHint(room.Kind)).Append("（看不真切）\n");
                }
                sb.Append("侦读（智 ").Append(wit).Append("，4-7）：模糊诗句");
            }
            else
            {
                sb.Append("碑文扭曲，字迹倒错——\n");
                for (int i = 0; i < _pathRooms.Length; i++)
                {
                    var room = _pathRooms[i];
                    if (room == null) continue;
                    sb.Append("房 ").Append(i + 1).Append("：").Append(EventDefinition.KindName(Misread(room.Kind))).Append('\n');
                }
                sb.Append("侦读（智 ").Append(wit).Append(" ≤ 3）：必定误读——别信这块碑");
            }

            EventPanel.ShowInfo("路径石碑", "侦读", sb.ToString(), null);
        }
    }
}
