using UnityEngine;

namespace FallTower.UI
{
    // Boot 场景根管理器：场景里只允许放本 prefab 实例，UI 面板一律由根实例化（DEVELOPMENT §4 场景结构约束）。
    public class BootSceneRoot : MonoBehaviour
    {
        [SerializeField] private MainMenuPanel _mainMenuPanelPrefab;

        private void Awake()
        {
            Instantiate(_mainMenuPanelPrefab, transform);
        }
    }
}
