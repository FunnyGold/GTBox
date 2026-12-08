using System.Windows.Input;

namespace GTBox.App;

public partial class MainViewModel
{
    private bool _justApplied;

    public string NextStepText { get; private set; } = "";

    public AsyncRelayCommand? NextStepCommand { get; private set; }

    public bool HasNextStep => NextStepCommand is not null;

    /// <summary>操作链：按项目当前状态给出「下一步」，让用户不用自己找按钮。</summary>
    public void RefreshNextStep(string? overrideText = null, AsyncRelayCommand? overrideCommand = null)
    {
        if (overrideText is not null)
        {
            NextStepText = overrideText;
            NextStepCommand = overrideCommand;
        }
        else if (_justApplied)
        {
            NextStepText = "还原最近备份";
            NextStepCommand = RestoreLatestCommand;
        }
        else if (Project is null || Project.Total == 0)
        {
            NextStepText = "① 提取文本";
            NextStepCommand = ExtractCommand;
        }
        else if (Project.PendingCount > 0)
        {
            NextStepText = $"② 去翻译（还剩 {Project.PendingCount} 条）";
            NextStepCommand = TranslateCommand;
        }
        else
        {
            NextStepText = "③ 回写游戏文件";
            NextStepCommand = ApplyCommand;
        }

        OnPropertyChanged(nameof(NextStepText));
        OnPropertyChanged(nameof(NextStepCommand));
        OnPropertyChanged(nameof(HasNextStep));
    }

    /// <summary>出错时把「下一步」换成打开日志。</summary>
    public void NextStepOnError()
    {
        NextStepText = "打开日志看看";
        NextStepCommand = new AsyncRelayCommand(() =>
        {
            Ui.OpenFolder(GTBox.Core.AppPaths.LogsDir);
            return Task.CompletedTask;
        });
        OnPropertyChanged(nameof(NextStepText));
        OnPropertyChanged(nameof(NextStepCommand));
        OnPropertyChanged(nameof(HasNextStep));
    }
}
