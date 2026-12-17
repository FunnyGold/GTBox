using System.IO;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Updates;

namespace GTBox.App;

/// <summary>检查更新 / 下载 / 静默升级。</summary>
public partial class MainViewModel
{
    public AsyncRelayCommand CheckUpdateCommand { get; private set; } = null!;

    /// <summary>最近一次检查的结论（显示在设置页）。</summary>
    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set { _updateStatusText = value; OnPropertyChanged(); }
    }
    private string _updateStatusText = "可手动检查更新";

    public string CurrentVersionText => UpdateService.VersionText;

    public bool UpdateAutoCheck
    {
        get => Settings.UpdateAutoCheck;
        set
        {
            if (Settings.UpdateAutoCheck == value) return;
            Settings.UpdateAutoCheck = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public string UpdateFeedUrl
    {
        get => Settings.UpdateFeedUrl;
        set
        {
            if (Settings.UpdateFeedUrl != (value ?? "")) CancelUpdateWork();
            Settings.UpdateFeedUrl = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(EffectiveFeedUrl));
            SaveSettingsDebounced();
        }
    }

    public string EffectiveFeedUrl => UpdateService.FeedUrl(Settings);

    public string UpdateLastCheckText =>
        string.IsNullOrWhiteSpace(Settings.UpdateLastCheck) ? "还没检查过" : "上次检查：" + Settings.UpdateLastCheck;

    private void InitUpdateCommands()
    {
        CheckUpdateCommand = new AsyncRelayCommand(() => CheckUpdateAsync(manual: true),
            () => !Busy && !UpdateBusy);
    }

    private bool _updateBusy;
    private int _updateGeneration;
    private CancellationTokenSource? _updateCheckCts;
    private CancellationTokenSource? _updateDownloadCts;

    public void CancelUpdateWork()
    {
        _updateGeneration++;
        try { _updateCheckCts?.Cancel(); } catch { }
        try { _updateDownloadCts?.Cancel(); } catch { }
    }
    public bool UpdateBusy
    {
        get => _updateBusy;
        private set
        {
            if (_updateBusy == value) return;
            _updateBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NotUpdateBusy));
            CheckUpdateCommand?.RaiseCanExecuteChanged();
        }
    }
    public bool NotUpdateBusy => !_updateBusy;

    /// <summary>启动后静默检查一次（3 秒后，不影响启动）。</summary>
    public void ScheduleAutoUpdateCheck()
    {
        if (!Settings.UpdateAutoCheck) return;
        var app = System.Windows.Application.Current;
        if (app is null) return;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += async (_, _) =>
        {
            if (!Settings.UpdateAutoCheck) { timer.Stop(); return; }
            if (Busy || UpdateBusy) return; // 忙时保留计时器稍后重试，不再永久丢弃本次启动检查
            timer.Stop();
            await CheckUpdateAsync(manual: false);
        };
        timer.Start();
    }

    private async Task CheckUpdateAsync(bool manual)
    {
        if (UpdateBusy) return;
        var generation = ++_updateGeneration;
        try { _updateCheckCts?.Cancel(); _updateCheckCts?.Dispose(); } catch { }
        var cts = new CancellationTokenSource();
        _updateCheckCts = cts;
        UpdateBusy = true;
        if (manual) UpdateStatusText = "正在检查…";
        try
        {
            var feed = UpdateService.FeedUrl(Settings);
            var info = await Task.Run(() => UpdateChecker.CheckAsync(feed, cts.Token), cts.Token);
            if (generation != _updateGeneration || cts.IsCancellationRequested) return;
            Settings.UpdateLastCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            OnPropertyChanged(nameof(UpdateLastCheckText));
            SaveSettingsDebounced();

            if (info is null)
            {
                UpdateStatusText = "检查失败：清单格式不对或网络不通";
                if (manual) Ui.Error("检查更新失败。\n\n清单地址：" + feed +
                                      "\n\n如果是内网或代理环境，可以在设置里换一个清单地址。");
                return;
            }

            var current = UpdateService.CurrentVersion;
            if (!UpdateChecker.IsNewer(info.Version, current))
            {
                UpdateStatusText = $"已是最新（{current.ToString(3)}）";
                if (manual) Ui.Info($"已经是最新版本 {current.ToString(3)}。");
                return;
            }

            if (!manual && Settings.UpdateSkippedVersion == info.VersionText)
            {
                UpdateStatusText = $"已跳过 {info.VersionText}（自动检查不再提示）";
                Log.Info($"更新：{info.VersionText} 已被跳过，不再提示");
                return;
            }
            UpdateStatusText = $"发现新版 {info.VersionText}";
            await PromptUpdateAsync(info);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (generation == _updateGeneration) UpdateStatusText = "已取消检查更新";
        }
        catch (Exception ex)
        {
            UpdateStatusText = "检查失败：" + ex.Message;
            Log.Warn("检查更新失败：" + ex.Message);
            if (manual) Ui.Error("检查更新失败：" + ex.Message);
        }
        finally
        {
            if (generation == _updateGeneration) UpdateBusy = false;
        }
    }

    private async Task PromptUpdateAsync(UpdateInfo info)
    {
        var sizeText = info.SizeMb > 0 ? $"（约 {info.SizeMb:0.0} MB）" : "";
        var notes = string.IsNullOrWhiteSpace(info.Notes) ? "" : "\n\n" + info.Notes.Trim();
        var mode = UpdateService.IsInstalled
            ? "点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。"
            : "当前是绿色版（免安装）：点「确定」打开下载页。\n" +
              "⚠️ 替换文件夹时【不要删 data 目录】——翻译项目、术语表、备份、API 配置全在里面。\n" +
              "   也可以直接下 Setup.exe 安装：GTBox 启动时会自动从旧目录导入 data（不覆盖已有文件）。\n点「取消」将跳过此版本。";
        if (!Ui.Confirm($"发现新版本 {info.VersionText}{sizeText}{notes}\n\n{mode}\n\n现在更新吗？"))
        {
            Settings.UpdateSkippedVersion = info.VersionText;
            SaveSettingsDebounced();
            UpdateStatusText = $"已跳过 {info.VersionText}";
            return;
        }

        if (!UpdateService.IsInstalled)
        {
            UpdateService.OpenReleasePage(info.PageUrl);
            return;
        }

        await DownloadAndInstallAsync(info);
    }

    private async Task DownloadAndInstallAsync(UpdateInfo info)
    {
        var generation = _updateGeneration;
        try { _updateDownloadCts?.Cancel(); _updateDownloadCts?.Dispose(); } catch { }
        var cts = new CancellationTokenSource();
        _updateDownloadCts = cts;
        var dir = UpdateService.DownloadDirectory;
        var file = Path.Combine(dir, $"GTBox-{info.VersionText}-Setup.exe");
        Busy = true;
        BusyText = $"正在下载 {info.VersionText}…";
        try
        {
            var progress = new Progress<double>(p =>
            {
                ProgressPercent = p * 100;
                BusyText = $"正在下载 {info.VersionText}… {p * 100:0}%";
            });

            // 下载失败重试一次（GitHub 下载在国内经常断一下）
            bool ok = false;
            Exception? lastError = null;
            for (int attempt = 1; attempt <= 2 && !ok; attempt++)
            {
                lastError = null;
                try
                {
                    ok = await Task.Run(() => UpdateChecker.DownloadAsync(info, file, progress, cts.Token), cts.Token);
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    lastError = ex;
                    Log.Warn($"下载 {info.VersionText} 第 {attempt} 次失败：{ex.Message}");
                    if (attempt == 1) await Task.Delay(1500, cts.Token);
                }
            }
            if (!ok)
            {
                var reason = lastError?.Message ?? "SHA-256 或文件大小校验不通过（可能下载被代理改写或文件不完整）";
                UpdateStatusText = "更新失败：" + reason;
                Log.Warn($"更新失败（{info.VersionText}）：{reason}；URL={info.Url}");
                Ui.Error($"下载/校验 {info.VersionText} 失败：\n{reason}\n\n" +
                         "可以稍后重试；如果一直失败，用浏览器打开下面的地址手动下载安装包：\n" + info.Url);
                return;
            }

            UpdateStatusText = $"已下载 {info.VersionText}，准备安装";
            Ui.Info("下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。");
            // 执行安装包前再次校验文件哈希，缩小“校验后到真正执行前”的本地替换窗口。
            var recheck = await UpdateChecker.ComputeSha256Async(file, cts.Token);
            if (generation != _updateGeneration || cts.IsCancellationRequested) return;
            if (!string.Equals(recheck, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                UpdateStatusText = "更新失败：安装包二次校验不一致";
                Ui.Error("安装包在下载后发生了变化（SHA-256 不一致），已取消安装。请重新检查更新。");
                return;
            }
            UpdateService.RunInstaller(file, info.VersionText);
            System.Windows.Application.Current?.Shutdown();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            UpdateStatusText = "已取消下载更新";
        }
        catch (Exception ex)
        {
            UpdateStatusText = "更新失败：" + ex.Message;
            Ui.Error("更新失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
            BusyText = "";
            ProgressPercent = 0;
        }
    }
}
