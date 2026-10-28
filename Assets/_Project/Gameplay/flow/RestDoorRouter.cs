using UnityEngine;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // RestHub 休整厅双门路由（Job8，2026-10-28）：单一 Rest 场景服务所有层，门目标按会话当前层动态决定。
    // 下行门：第 1..N-1 层 → Floor{N+1}_Game；第 floorsBeforeThrone 层（demo=3）→ 王座厅（§20.1）。
    // 回廊门：回本层选路大厅（第 1 层 = Game 无前缀）。
    // SceneZoneEntry.TargetScene 是公开属性，直接赋值；Update 逐帧校准规避场景加载时序问题。
    public class RestDoorRouter : MonoBehaviour
    {
        [SerializeField] private bool _isReturnDoor; // true=回本层大厅（Door_GameReturn）；false=下行（Door_Down）

        private SceneZoneEntry _zone;
        private string _applied;

        private void Awake()
        {
            _zone = GetComponent<SceneZoneEntry>();
        }

        private void Update()
        {
            if (_zone == null) return;
            int floor = SessionFlow.Floor;
            string target;
            if (_isReturnDoor) target = floor <= 1 ? "Game" : "Floor" + floor + "_Game";
            else target = floor >= GameConfigAsset.Active.floorsBeforeThrone
                ? SessionFlow.ThroneSceneName
                : "Floor" + (floor + 1) + "_Game";
            if (target == _applied) return;
            _applied = target;
            _zone.TargetScene = target;
        }
    }
}
