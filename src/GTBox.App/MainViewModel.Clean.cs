using System.Collections.ObjectModel;
using System.Windows.Input;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// 译文清洗（翻译中心/工具箱里的「译文清洗」页签）。
///
/// 为什么要有这个界面：清洗会**批量改译文**，而它原来只有 CLI。
/// 命令行用户能先 `--dry-run` 看一眼再 `--apply`；界面用户更该有这层保护，
/// 所以这里的流程固定是：**扫描（只读）→ 列出来 → 确认 → 应用（自动留备份）**。
/// </summary>
public partial class MainViewModel
{
    /// <summary>扫描出来的可清洗条目（列表直接绑这个）。</summary>
    public ObservableCollection<CleanCandidate> CleanCandidates { get; } = new();

    private CleanPlan? _cleanPlan;

    /// <summary>一句话结论，显示在按钮下面。</summary>
    public string CleanSummary { get; private set; } = "还没扫描。先点「扫描译文」，看清要改什么再应用。";

    /// <summary>有可清洗项时才允许点「应用」。</summary>
    public bool HasCleanPlan => _cleanPlan is { Count: > 0 };

    private RelayCommand? _cleanScan;
    private RelayCommand? _cleanApply;

    /// <summary>扫描（只读，不改任何东西）。</summary>
    public RelayCommand CleanScanCommand => _cleanScan ??= new RelayCommand(
        () => CleanScan(), () => Project is not null && !Busy);

    /// <summary>应用清洗（会先写一份项目备份）。</summary>
    public RelayCommand CleanApplyCommand => _cleanApply ??= new RelayCommand(
        () => CleanApply(), () => HasCleanPlan && !Busy);

    private void CleanScan()
    {
        var project = Project;
        if (project is null)
        {
            CleanSummary = "这个游戏还没有翻译项目（先提取 + 翻译）。";
            CleanCandidates.Clear();
            _cleanPlan = null;
            OnPropertyChanged(nameof(CleanSummary));
            OnPropertyChanged(nameof(HasCleanPlan));
            return;
        }

        _cleanPlan = CleanPlanner.Build(project);
        CleanCandidates.Clear();
        // 列表只放前 300 条（够判断了；下面是完整计数）
        foreach (var c in _cleanPlan.Changes.Take(300)) CleanCandidates.Add(c);

        CleanSummary = _cleanPlan.Count == 0
            ? $"扫了 {_cleanPlan.Total:N0} 条，没有发现需要清洗的格式问题。"
            : $"可清洗 {_cleanPlan.Count:N0} 条（共 {_cleanPlan.Total:N0} 条）"
              + (_cleanPlan.Count > 300 ? $"，列表只显示前 300 条" : "")
              + (_cleanPlan.Unbalanced > 0 ? $"；另有 {_cleanPlan.Unbalanced:N0} 条译文引号不配对，需要人工看" : "");

        OnPropertyChanged(nameof(CleanSummary));
        OnPropertyChanged(nameof(HasCleanPlan));
        StatusText = CleanSummary;
        RefreshCommands();
    }

    private void CleanApply()
    {
        var project = Project;
        if (project is null || _cleanPlan is null) return;

        var n = _cleanPlan.Count;
        if (n == 0) { CleanSummary = "没有可清洗的条目。"; OnPropertyChanged(nameof(CleanSummary)); return; }

        // 应用前让用户再看一眼"改前 → 改后"的样例（批量改译文必须有这一道）
        var sample = string.Join("\n", _cleanPlan.Changes.Take(6)
            .Select(c => $"· {c.Before}  →  {c.After}"));
        var more = n > 6 ? $"\n… 还有 {n - 6:N0} 条" : "";
        if (!Ui.Confirm($"要清洗 {n:N0} 条译文吗？\n\n{sample}{more}\n\n" +
                        "只会清理模型带入的多余格式（多余的引号外壳、思考开关标记、不完整的格式控制符或损坏的占位符）；\n" +
                        "写之前会自动备份项目；如需回滚，可在命令行执行 GTBox.exe --cli project --game <游戏目录或exe> --restore 最新。"))
            return;

        var applied = CleanPlanner.ApplyTo(project, _cleanPlan);
        _ = ProjectSaveQueue.Enqueue(project, "clean"); // 后台队列会先把旧版本备份进 data\projects\.backups
        _cleanPlan = null;
        CleanCandidates.Clear();
        ApplyFilter();                   // 让明细列表显示清洗后的内容
        CleanSummary = $"已清洗 {applied:N0} 条（已自动备份，可回滚）。";
        OnPropertyChanged(nameof(CleanSummary));
        OnPropertyChanged(nameof(HasCleanPlan));
        StatusText = CleanSummary;
        Ui.Info($"已清洗 {applied:N0} 条译文。\n\n项目已自动备份，如需回滚可在命令行执行：\nGTBox.exe --cli project --game <游戏目录或exe> --restore 最新");
        RefreshCommands();
    }
}
