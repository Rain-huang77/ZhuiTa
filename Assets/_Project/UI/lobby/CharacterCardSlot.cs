using UnityEngine;

namespace FallTower.UI
{
    // 桌面选人卡片槽：标记该场景物体代表第几个角色（prisoners.json 下标）。
    // TableCharacterPicker 用它把"点中的物体"映射回角色；正式模型做好后逐个替换占位块，
    // 本组件与角色下标原样保留即可继续点击选人。
    public class CharacterCardSlot : MonoBehaviour
    {
        public int CharacterIndex;
        public string DisplayName; // "职业·姓名"，排查与日志用
    }
}
