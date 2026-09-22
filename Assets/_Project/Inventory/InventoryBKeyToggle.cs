using UnityEngine;

namespace FallTower.Inventory
{
    // 背包 B 键开关（灰盒）：InventoryPanel 自带 Tab 开关（冻结代码，保留），
    // 本类按 DEVELOPMENT §3 追加 B 键走同一 Toggle 通路；挂在背包面板所在物体上。
    public class InventoryBKeyToggle : MonoBehaviour
    {
        [SerializeField] private InventoryPanel _panel;

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.B)) ToggleInventory();
        }

        // 按键路径与运行时验证共用同一通路，避免测试旁路真实代码
        public void ToggleInventory()
        {
            if (_panel != null) _panel.Toggle();
        }
    }
}
