using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace GTBox.App;

/// <summary>流程条上的一步：标签 + 状态（待办 / 当前 / 已完成）+ 点击后执行的命令。</summary>
public sealed class PipelineStep : INotifyPropertyChanged
{
    public const string Todo = "todo";
    public const string Now = "now";
    public const string Done = "done";

    private string _meta = "";
    private string _state = Todo;
    private string _label = "";
    private string? _toolTip;

    public event PropertyChangedEventHandler? PropertyChanged;

    public int Index { get; init; }
    public ICommand? Command { get; init; }
    public bool IsLast { get; init; }

    /// <summary>可动态改：同一格在 MV/MZ 显示「运行（注入）」，在原生引擎显示「运行（嵌入）」。</summary>
    public string Label
    {
        get => _label;
        set { if (_label == value) return; _label = value; OnPropertyChanged(); }
    }

    public string? ToolTip
    {
        get => _toolTip;
        set { if (_toolTip == value) return; _toolTip = value; OnPropertyChanged(); }
    }

    public string Meta
    {
        get => _meta;
        set { if (_meta == value) return; _meta = value; OnPropertyChanged(); }
    }

    public string State
    {
        get => _state;
        set
        {
            if (_state == value) return;
            _state = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DotText));
            OnPropertyChanged(nameof(DotBackground));
            OnPropertyChanged(nameof(DotBorder));
            OnPropertyChanged(nameof(DotForeground));
            OnPropertyChanged(nameof(LabelForeground));
            OnPropertyChanged(nameof(LabelWeight));
            OnPropertyChanged(nameof(MetaForeground));
            OnPropertyChanged(nameof(StepBackground));
            OnPropertyChanged(nameof(StepBorderBrush));
        }
    }

    public string DotText => State == Done ? "✓" : Index.ToString();

    private static Brush Res(string key, string fallback) =>
        Application.Current?.TryFindResource(key) as Brush
        ?? new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallback));

    public Brush DotBackground => State switch { Done => Res("PipeDoneDot", "#1E3330"), Now => Res("PipeNowDot", "#6C8CFF"), _ => Res("PipeTodoDot", "Transparent") };
    public Brush DotBorder => State switch { Done => Res("PipeDoneBorder", "#3F7A5C"), Now => Res("PipeNowDot", "#6C8CFF"), _ => Res("PipeTodoBorder", "#3A4252") };
    public Brush DotForeground => State switch { Done => Res("PipeDoneText", "#5BD08A"), Now => Res("PipeNowText", "#FFFFFF"), _ => Res("PipeTodoText", "#96A0B2") };
    public Brush LabelForeground => State == Now ? Res("PipeNowLabel", "#E9EDF5") : Res("PipeTodoText", "#96A0B2");
    public FontWeight LabelWeight => State == Now ? FontWeights.SemiBold : FontWeights.Normal;
    public Brush MetaForeground => State == Now ? Res("PipeNowMeta", "#6C8CFF") : Res("PipeTodoText", "#96A0B2");
    public Brush StepBackground => State == Now ? Res("PipeNowStep", "#242C44") : Res("PipeTodoDot", "Transparent");

    /// <summary>当前一步用强调色描边，让「下一步该点什么」一眼可见。</summary>
    public Brush StepBorderBrush => State == Now ? Res("Accent", "#6C8CFF") : Res("Border", "#262D3A");

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public partial class MainViewModel
{
    private bool _justApplied;

    public ObservableCollection<PipelineStep> PipelineSteps { get; } = new();

    /// <summary>翻译中心主按钮文案：还剩多少条没翻。</summary>
    public string TranslateButtonText =>
        Project is null || Project.Total == 0 ? "翻译" : $"翻译 {Project.PendingCount} 条";

    public string PendingCountText =>
        Project is null || Project.Total == 0 ? "" : $"{Project.PendingCount} 条";

    public string SelectedMapText => SelectedMap?.Display ?? "";

    public string MapBatchCountText => $"连翻 {MapBatchOptions[MapBatchCountIndex]} 张";

    /// <summary>刚回写完：流程条右侧露出「还原最近备份」。</summary>
    public bool JustApplied => _justApplied;

    private void BuildPipeline()
    {
        PipelineSteps.Clear();
        PipelineSteps.Add(new PipelineStep
        {
            Index = 1, Label = "提取", Command = ExtractCommand,
            ToolTip = "从游戏数据文件里提取全部文本（只读游戏目录，不改任何文件）"
        });
        PipelineSteps.Add(new PipelineStep
        {
            Index = 2, Label = "翻译", Command = TranslateCommand,
            ToolTip = "翻译还没译的条目"
        });
        // 默认路线是「注入运行」：翻完就能直接玩，不写游戏文件
        PipelineSteps.Add(new PipelineStep
        {
            Index = 3, Label = "运行（注入）", Command = RunInHostCommand,
            ToolTip = "在 GTBox 里运行并注入译文/修改器，游戏文件一个字节都不改（默认路线）"
        });
        // 回写降为备选：有些游戏注入跑不起来（原生引擎、依赖 nw.* API 的 MV、WebView2 不兼容），
        // 这些必须先把译文写进文件，再直接启动游戏 exe
        PipelineSteps.Add(new PipelineStep
        {
            Index = 4, Label = "回写（备选）", Command = ApplyCommand, IsLast = true,
            ToolTip = "只有当「运行（注入）」不适用时才用：把译文写进游戏文件（写前自动备份，可一键还原），之后直接启动游戏"
        });
        RefreshPipeline();
    }

    /// <summary>按项目状态刷新流程条：提取 → 翻译 → 运行（注入），回写是备选分支。</summary>
    public void RefreshPipeline()
    {
        if (PipelineSteps.Count < 4) return;

        var total = Project?.Total ?? 0;
        var pending = Project?.PendingCount ?? 0;
        var extracted = total > 0;
        var translated = extracted && pending == 0;
        // 又有没翻的条目了：之前那次回写的「已写入」就不作数了
        if (pending > 0) _justApplied = false;
        var applied = translated && _justApplied;

        // 第 3 步按引擎改名：能真正注入的（MV/MZ/Twine/Electron）显示「运行（注入）」；
        // 原生引擎（Ren'Py/Kirikiri/RGSS/WOLF/Tyrano）其实是"嵌窗口运行 + 启动前写回"，显示「运行（嵌入）」。
        var step3 = PipelineSteps[2];
        if (SelectedGame is null)
        {
            step3.Label = "运行";
            step3.ToolTip = "选中游戏后会显示对应的运行方式（注入 / 嵌入 / 不支持）";
        }
        else
        {
            var plan = GTBox.Core.Runtime.RuntimeHostPlanner.Plan(SelectedGame);
            var inject = plan.Mode is GTBox.Core.Runtime.RuntimeHostMode.StaticHttp
                or GTBox.Core.Runtime.RuntimeHostMode.WebFile
                or GTBox.Core.Runtime.RuntimeHostMode.CdPAttach;
            step3.Label = !plan.Supported ? "运行" : inject ? "运行（注入）" : "运行（嵌入）";
            step3.ToolTip = !plan.Supported
                ? plan.Reason + "——这类游戏只能「提取 → 翻译 → 回写（备选）」，再直接启动游戏"
                : inject
                    ? "在 GTBox 里运行并注入译文与修改器，游戏文件一个字节都不改（默认路线）"
                    : "把游戏窗口嵌进 GTBox 运行；原生引擎的译文仍靠「启动前写回」，点它时会先问要不要先应用译文";
        }

        Set(0, extracted ? PipelineStep.Done : PipelineStep.Now, extracted ? $"{total} 条" : "");
        Set(1, translated ? PipelineStep.Done : extracted ? PipelineStep.Now : PipelineStep.Todo,
            extracted ? $"{Project!.DoneCount} / {total}" : "");
        // 主路线：翻完就能运行（注入）
        Set(2, translated ? PipelineStep.Now : PipelineStep.Todo, translated ? "可玩" : "");
        // 备选路线：回写过就标「已写入」，否则保持待办（不催）
        Set(3, applied ? PipelineStep.Done : PipelineStep.Todo, applied ? "已写入" : "备用");

        OnPropertyChanged(nameof(TranslateButtonText));
        OnPropertyChanged(nameof(PendingCountText));
        OnPropertyChanged(nameof(SelectedMapText));
        OnPropertyChanged(nameof(MapBatchCountText));
        OnPropertyChanged(nameof(JustApplied));

        void Set(int index, string state, string meta)
        {
            PipelineSteps[index].State = state;
            PipelineSteps[index].Meta = meta;
        }
    }

    /// <summary>手改过译文：还没回写，流程条回到「回写」待办。</summary>
    public void MarkTranslationsEdited()
    {
        if (!_justApplied) return;
        _justApplied = false;
        RefreshPipeline();
    }
}
