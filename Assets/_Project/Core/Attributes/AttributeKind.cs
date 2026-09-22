namespace FallTower.Core
{
    // 四属性（V2.0 §4.1）：力/敏=身体域（吃物理伤），智/神=精神域（吃精神伤）。
    // 数值序即 AttributeRules.DefaultProfile 的下标序，域归属由 PlayerAttributes 内的映射表维护。
    public enum AttributeKind
    {
        Strength = 0, // 力量：近战伤害、破门、挣脱
        Agility = 1,  // 敏捷：移速、翻滚、先手
        Wit = 2,      // 智慧：解谜、侦读、议价
        Sanity = 3,   // 神志：抵御精神伤害、直视异象
    }
}
