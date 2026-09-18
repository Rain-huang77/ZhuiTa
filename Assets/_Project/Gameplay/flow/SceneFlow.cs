using UnityEngine;

namespace FallTower.Gameplay
{
    // 场景引导：场景加载后按 SceneTransition 记录的门 ID 在对应出生点实例化玩家。
    // 玩家不常驻场景（随场景销毁），保证从任意场景直接进 Play 也能正常出生。
    public class SceneFlow : MonoBehaviour
    {
        [System.Serializable]
        private class DoorSpawn
        {
            public string doorId;
            public Transform spawn;
        }

        [SerializeField] private GameObject _playerPrefab;
        [SerializeField] private Transform _defaultSpawn;
        [SerializeField] private DoorSpawn[] _doorSpawns;

        private void Start()
        {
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

            // TODO(AI): 场景资产完善后移除防御性返回，改为报错暴露配置缺失
            if (_playerPrefab == null || target == null) return;

            var player = Instantiate(_playerPrefab, target.position, target.rotation);
            player.name = "Player";
        }
    }
}
