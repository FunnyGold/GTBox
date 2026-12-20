using System.Net.Http;
using GTBox.Core;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// H4：翻译引擎回退链的最小 VM 接线（配置属性 + 连通性自检命令 + 文本结果）。
/// 设计为设置页可直接绑定，不依赖 XAML/Shell 改动；命令属性懒初始化，不需要修改 MainViewModel.cs 构造函数。
/// </summary>
public sealed partial class MainViewModel
{
    private AsyncRelayCommand? _checkProviderChainCommand;
    private string _providerHealthText = "尚未检查主引擎与备用引擎的连通性。";

    /// <summary>H4：按当前配置检查主引擎 + 回退链（每项一次极小探测请求，计入 usage/预算，不显示密钥）。</summary>
    public AsyncRelayCommand CheckProviderChainCommand =>
        _checkProviderChainCommand ??= new AsyncRelayCommand(CheckProviderChainAsync, () => !Busy);

    /// <summary>H4：最近一次连通性自检的逐项结果文本（ok/耗时/错误摘要/跳过原因）。</summary>
    public string ProviderHealthText
    {
        get => _providerHealthText;
        private set
        {
            if (_providerHealthText == value) return;
            _providerHealthText = value;
            OnPropertyChanged();
        }
    }

    /// <summary>H4：是否允许回退到可能产生额外费用的引擎（OpenAI 兼容 / DeepL / 配置了单价的引擎）。默认关。</summary>
    public bool FallbackAllowPaidProviders
    {
        get => Settings.FallbackAllowPaidProviders;
        set
        {
            if (Settings.FallbackAllowPaidProviders == value) return;
            Settings.FallbackAllowPaidProviders = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FallbackChainSummaryText));
            SaveSettingsDebounced();
        }
    }

    /// <summary>
    /// H4：回退顺序（逗号/空格/分号分隔的引擎 Id，例如 "echo, mymemory"；顺序即尝试顺序）。
    /// 设置页可直接绑定 TextBox；也便于脚本/自测写入。未知/停用/缺 Key/未授权付费的项不会生效，并显示在 FallbackChainSummaryText。
    /// </summary>
    public string FallbackProviderIdsText
    {
        get => string.Join(", ", Settings.FallbackProviderIds ?? new List<string>());
        set
        {
            var ids = (value ?? "")
                .Split(new[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => x.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var old = Settings.FallbackProviderIds ?? new List<string>();
            if (old.SequenceEqual(ids, StringComparer.OrdinalIgnoreCase)) return;
            Settings.FallbackProviderIds = ids;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FallbackChainSummaryText));
            SaveSettingsDebounced();
        }
    }

    /// <summary>H4：给设置页看的一行当前回退计划（主引擎 → 备用链；含被跳过的配置及原因；不含密钥）。</summary>
    public string FallbackChainSummaryText => ProviderFallback.DescribePlan(ProviderFallback.BuildPlan(Settings));

    /// <summary>H4：从磁盘重载设置后刷新相关属性（供主代理在设置重新加载/恢复默认后调用）。</summary>
    public void NotifyFallbackSettingsChanged()
    {
        OnPropertyChanged(nameof(FallbackAllowPaidProviders));
        OnPropertyChanged(nameof(FallbackProviderIdsText));
        OnPropertyChanged(nameof(FallbackChainSummaryText));
    }

    /// <summary>H4：按当前配置检查主引擎 + 备用链连通性（只写 ProviderHealthText/StatusText，不弹窗）。</summary>
    public async Task CheckProviderChainAsync()
    {
        if (Busy) return;
        using var busy = AcquireBusy("检查引擎连通性");
        BusyText = "正在检查主引擎与备用链连通性…";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(10, Settings.TimeoutSeconds)) };
            var results = await ProviderHealthChecker.CheckChainAsync(Settings, http, _cts?.Token ?? CancellationToken.None,
                _ =>
                {
                    // F-06：探针 usage 已由 Core 入账并原子落盘；这里只刷新界面统计（取消/中途异常时也会触发）。
                    try { RefreshStats(); }
                    catch (Exception ex) { Log.Warn("连通性自检 usage 刷新统计失败：" + ex.Message); }
                });
            ProviderHealthText = string.Join("\n", results.Select(r => r.DisplayText));
            var okCount = results.Count(r => r.Ok);
            var checkedCount = results.Count(r => !r.Skipped);
            var skippedCount = results.Count(r => r.Skipped);
            StatusText = $"引擎连通性：可用 {okCount}/{checkedCount}" + (skippedCount > 0 ? $"，跳过 {skippedCount} 项" : "");
            // 探测是真实小请求：已拿到的 usage 已由 ProviderHealthChecker 记入 Settings，这里负责落盘与刷新。
            if (results.Any(r => r.TotalTokens > 0))
            {
                try { SaveSettingsDebounced(); RefreshStats(); }
                catch (Exception ex) { Log.Warn("连通性自检 usage 入账后刷新失败：" + ex.Message); }
            }
            Log.Info("连通性自检完成：" + string.Join(" | ", results.Select(r => r.DisplayText)));
        }
        catch (OperationCanceledException)
        {
            StatusText = "引擎连通性检查已取消";
        }
        catch (Exception ex)
        {
            ProviderHealthText = "检查失败：" + ex.Message;
            StatusText = "引擎连通性检查失败";
            Log.Warn("引擎连通性检查失败：" + ex.Message);
        }
    }
}
