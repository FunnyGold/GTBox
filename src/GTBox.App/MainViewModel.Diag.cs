using System.Net.Http;
using GTBox.Core;
using GTBox.Core.Diagnostics;

namespace GTBox.App;

/// <summary>诊断本机引擎：看 LM Studio 加载了几个模型、上下文多大、模型能不能用来翻译。</summary>
public partial class MainViewModel
{
    public AsyncRelayCommand DiagnoseEngineCommand { get; private set; } = null!;

    public string DiagText
    {
        get => _diagText;
        private set { _diagText = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasDiag)); }
    }
    private string _diagText = "";
    public bool HasDiag => !string.IsNullOrWhiteSpace(_diagText);

    private void InitDiagnostics()
    {
        DiagnoseEngineCommand = new AsyncRelayCommand(() => DiagnoseEngineAsync(silent: false), () => !Busy);
    }

    private async Task DiagnoseEngineAsync(bool silent)
    {
        var ps = Settings.GetProvider(Settings.ProviderId);
        if (string.IsNullOrWhiteSpace(ps.BaseUrl))
        {
            if (!silent) Ui.Info("先在设置里填 BaseUrl（比如 http://127.0.0.1:1234/v1）。");
            return;
        }

        Busy = true;
        BusyText = "正在诊断本机引擎…";
        try
        {
            var report = await EngineDiagnostics.DiagnoseAsync(ps.BaseUrl, ps.Model,
                Math.Min(Settings.TimeoutSeconds, 30), default, Settings.ProviderId);
            DiagText = report.Text;
            StatusText = "引擎诊断：" + report.Summary;
            Log.Info("引擎诊断：" + report.Summary);
            foreach (var line in report.Lines.Where(l => l.Level is DiagLevel.Warn or DiagLevel.Problem))
                Log.Warn("  " + line.Text.Replace("\n", " "));
            if (!silent) Ui.Info(report.Text + "\n\n—— " + report.Summary);
        }
        catch (Exception ex)
        {
            DiagText = "诊断失败：" + ex.Message;
            if (!silent) Ui.Error("诊断失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
            BusyText = "";
        }
    }
}
