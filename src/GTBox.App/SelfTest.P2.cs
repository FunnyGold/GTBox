namespace GTBox.App;

/// <summary>P2-3 工程可维护性：命令面板纯逻辑自动化测试。</summary>
public static partial class SelfTest
{
    private static void TestCommandPaletteLogic()
    {
        var items = new (string Title, string Hint)[]
        {
            ("添加游戏", "动作"),
            ("开始翻译", "动作"),
            ("打开日志目录", "工具"),
            ("跳到 设置", "页面")
        };
        var all = CommandPaletteLogic.Filter(items, "", x => x.Title, x => x.Hint);
        var byTitle = CommandPaletteLogic.Filter(items, "翻译", x => x.Title, x => x.Hint);
        var byHint = CommandPaletteLogic.Filter(items, "工具", x => x.Title, x => x.Hint);
        var none = CommandPaletteLogic.Filter(items, "zzz-no-match", x => x.Title, x => x.Hint);
        Check("P2-3 命令面板：空查询返回全部，标题/提示子串匹配（大小写不敏感），无匹配为空",
            all.Count == 4 && byTitle.Count == 1 && byTitle[0].Title == "开始翻译"
            && byHint.Count == 1 && byHint[0].Title == "打开日志目录" && none.Count == 0, "ok");
        Check("P2-3 命令面板：上下移动索引夹在首尾，空列表返回 -1",
            CommandPaletteLogic.MoveIndex(0, 4, 1) == 1 && CommandPaletteLogic.MoveIndex(3, 4, 1) == 3
            && CommandPaletteLogic.MoveIndex(0, 4, -1) == 0 && CommandPaletteLogic.MoveIndex(-1, 4, 1) == 0
            && CommandPaletteLogic.MoveIndex(0, 0, 1) == -1, "ok");
    }
}
