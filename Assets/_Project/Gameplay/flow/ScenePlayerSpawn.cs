using UnityEngine;

namespace FallTower.Gameplay
{
    // 场景引导（预置版）：把已在 Hierarchy 中的 Player 按门 ID 摆到对应出生点。
    // 承接原 SceneFlow 的出生点职责（用户要求 Player 预置在 Hierarchy 而非运行时生成）；
    // Game/Room 场景仍走 SceneFlow 生成流，两条流互不影响。
    public class ScenePlayerSpawn : MonoBehaviour
    {
        [System.Serializable]
        private class DoorSpawn
        {
            public string doorId;
            public Transform spawn;
        }

        [SerializeField] private Transform _player;
        [SerializeField] private Transform _defaultSpawn;
        [SerializeField] private DoorSpawn[] _doorSpawns;

        private void Start()
        {
            // TODO(AI): 场景资产完善后移除防御性返回，改为报错暴露配置缺失
            if (_player == null || _defaultSpawn == null) return;

            Transform target = _defaultSpawn;
            string last = SceneTransition.LastDoorId;
            if (!string.IsNullOrEmpty(last) && _doorSpawns != null)
            {
                foreach (var entry in _doorSpawns)
                {
                    if (entry != null && entry.doorId == last)
                    {
                        target = entry.spawn;
                        break;
                    }
                }
            }
            _player.SetPositionAndRotation(target.position, target.rotation);
            // CharacterController 不承认未同步的 transform 改动（项目记忆：传送后必须 SyncTransforms）
            Physics.SyncTransforms();
        }
    }
}
