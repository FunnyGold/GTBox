using System.Windows.Input;
using GTBox.Core;

namespace GTBox.App;

/// <summary>导航项：分组标题（PageIndex=-1）或页面入口。</summary>
public sealed class NavItem
{
    public string Title { get; init; } = "";
    public int PageIndex { get; init; }
    public bool IsGroup { get; init; }
}

public partial class MainViewModel
{
    /// <summary>左栏导航（分三组；分组项不可选）。</summary>
    public List<NavItem> NavItems { get; } = new()
    {
        new() { Title = "游戏", IsGroup = true, PageIndex = -1 },
        new() { Title = "游戏库", PageIndex = 0 },
        new() { Title = "翻译", IsGroup = true, PageIndex = -1 },
        new() { Title = "翻译中心", PageIndex = 1 },
        new() { Title = "术语表", PageIndex = 2 },
        new() { Title = "工具", IsGroup = true, PageIndex = -1 },
        new() { Title = "工具箱", PageIndex = 3 },
        new() { Title = "设置", PageIndex = 4 },
        new() { Title = "更新与关于", PageIndex = 5 },
    };

    /// <summary>设置页左侧子导航：0 翻译引擎 / 1 运行参数 / 2 数据与备份 / 3 外观与字体 / 4 本地服务。</summary>
    public int SettingsSectionIndex
    {
        get => _settingsSectionIndex;
        set { if (_settingsSectionIndex == value) return; _settingsSectionIndex = value; OnPropertyChanged(); }
    }
    private int _settingsSectionIndex;

    /// <summary>数据目录的实际路径（设置 · 数据与备份里显示）。</summary>
    public string DataDirText => AppPaths.DataDir;

    public double ProjectProgressPercent =>
        IsProjectLoading || Project is null || Project.Total == 0 ? 0 : Math.Round(Project.DoneCount * 100.0 / Project.Total, 1);

    public string ProjectProgressText =>
        IsProjectLoading ? "正在读取项目…" : Project is null || Project.Total == 0 ? "还没有提取文本" : $"已译 {Project.DoneCount} / {Project.Total}（{ProjectProgressPercent:0.#}%）";

    /// <summary>运行页进度变化时刷新两个绑定。</summary>
    public void RefreshProjectProgress()
    {
        OnPropertyChanged(nameof(ProjectProgressPercent));
        OnPropertyChanged(nameof(ProjectProgressText));
    }

    // ───────── 命令面板（Ctrl+K） ─────────

    public sealed class PaletteItem
    {
        public string Title { get; init; } = "";
        public string Hint { get; init; } = "";
        public Action Invoke { get; init; } = () => { };
    }

    public List<PaletteItem> BuildPaletteItems()
    {
        var items = new List<PaletteItem>();
        void Page(string title, int index) => items.Add(new PaletteItem
        {
            Title = "跳到 " + title,
            Hint = "页面",
            Invoke = () => PageIndex = index
        });
        Page("游戏库", 0); Page("翻译中心", 1); Page("术语表", 2);
        Page("工具箱", 3); Page("设置", 4); Page("更新与关于", 5);

        void Cmd(string title, string hint, ICommand? cmd, Func<bool>? ok = null) => items.Add(new PaletteItem
        {
            Title = title,
            Hint = hint,
            Invoke = () =>
            {
                if (ok is not null && !ok()) return;
                if (cmd?.CanExecute(null) == true) cmd.Execute(null);
            }
        });
        Cmd("添加游戏", "动作", AddGameCommand);
        Cmd("扫描文件夹", "动作", AddFolderCommand);
        Cmd("提取文本", "动作", ExtractCommand, () => SelectedGame is not null);
        Cmd("开始翻译", "动作", TranslateCommand, () => Project is not null);
        Cmd("回写游戏文件", "动作", ApplyCommand, () => Project is not null);
        Cmd("还原最近备份", "动作", RestoreLatestCommand, () => SelectedGame is not null);
        Cmd("漏翻检查", "动作", AuditResidueCommand, () => SelectedGame is not null);
        Cmd("在 GTBox 里运行", "动作", RunInHostCommand, () => SelectedGame is not null);
        items.Add(new PaletteItem
        {
            Title = "打开日志目录",
            Hint = "工具",
            Invoke = () => Ui.OpenFolder(GTBox.Core.AppPaths.LogsDir)
        });
        return items;
    }
}
