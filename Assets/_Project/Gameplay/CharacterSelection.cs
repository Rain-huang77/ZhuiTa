namespace FallTower.Gameplay
{
    // 人物选择结果：Lobby 界面写入，对局侧（未来 NGO MatchState / PlayerAttributesBody 初始化）读取。
    // 只承载"选了谁"这一事实，不携带任何规则判定；放在 Gameplay 层使依赖方向 UI→Gameplay 成立
    // （DEVELOPMENT §1），对局代码无需反向引用 UI。
    public static class CharacterSelection
    {
        public static int SelectedIndex { get; private set; } = -1;
        public static string SelectedName { get; private set; }
        public static string SelectedJob { get; private set; }

        public static bool HasSelection => SelectedIndex >= 0;

        public static void Select(int index, string job, string name)
        {
            SelectedIndex = index;
            SelectedJob = job ?? string.Empty;
            SelectedName = name ?? string.Empty;
        }

        // 新对局从菜单重新开局时清掉旧选择，防止上一局角色泄漏进下一局。
        public static void Clear()
        {
            SelectedIndex = -1;
            SelectedJob = string.Empty;
            SelectedName = string.Empty;
        }
    }
}
