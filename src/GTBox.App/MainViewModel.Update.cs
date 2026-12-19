using System.IO;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Updates;

namespace GTBox.App;

/// <summary>检查更新 / 下载 / 静默升级。</summary>
public partial class MainViewModel
{
    public AsyncRelayCommand CheckUpdateCommand { get; private set; } = null!;

    /// <summary>立即更新：已发现新版且可用时，走与确认框「确定」相同的流程（安装版下载安装，绿色版打开下载页）。</summary>
    public AsyncRelayCommand InstallUpdateNowCommand { get; private set; } = null!;

    /// <summary>取消当前下载（只取消下载令牌，不改代次；结束后可重新检查更新）。</summary>
    public RelayCommand CancelUpdateDownloadCommand { get; private set; } = null!;

    /// <summary>最近一次检查/下载/安装的结论（显示在更新页）。</summary>
    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set { _updateStatusText = value; OnPropertyChanged(); }
    }
    private string _updateStatusText = "可手动检查更新";

    /// <summary>当前更新阶段：检查 / 下载 / 二次校验 / 启动安装程序 / 失败 / 取消等（显示在更新页）。</summary>
    public string UpdateStageText
    {
        get => _updateStageText;
        private set { _updateStageText = value; OnPropertyChanged(); }
    }
    private string _updateStageText = "阶段：空闲";

    /// <summary>是否已发现且可用的新版（决定「立即更新」按钮是否可用）。</summary>
    public bool UpdateAvailable => _availableUpdate is not null;
    private UpdateInfo? _availableUpdate;

    /// <summary>更新页可用性提示：当前有没有可用更新。</summary>
    public string UpdateAvailableText
    {
        get => _updateAvailableText;
        private set { _updateAvailableText = value; OnPropertyChanged(); }
    }
    private string _updateAvailableText = "暂无可用更新";

    /// <summary>安装包下载/校验进度（0–100），独立于全局 ProgressPercent，避免被其它任务覆盖。</summary>
    public double UpdateProgressPercent
    {
        get => _updateProgressPercent;
        private set
        {
            var v = Math.Clamp(value, 0, 100);
            if (Math.Abs(_updateProgressPercent - v) < 0.001) return;
            _updateProgressPercent = v;
            OnPropertyChanged();
        }
    }
    private double _updateProgressPercent;

    /// <summary>是否正在下载/校验安装包（可取消下载）。</summary>
    public bool UpdateDownloading
    {
        get => _updateDownloading;
        private set
        {
            if (_updateDownloading == value) return;
            _updateDownloading = value;
            OnPropertyChanged();
            RaiseUpdateCommands();
        }
    }
    private bool _updateDownloading;

    /// <summary>是否已进入启动安装程序阶段（此时不再允许取消下载）。</summary>
    public bool UpdateInstalling
    {
        get => _updateInstalling;
        private set
        {
            if (_updateInstalling == value) return;
            _updateInstalling = value;
            OnPropertyChanged();
            RaiseUpdateCommands();
        }
    }
    private bool _updateInstalling;

    /// <summary>上次自动升级结果（成功版本或失败原因），由 SetPendingReport 写入并显示在更新页。</summary>
    public string UpdateLastResultText
    {
        get => _updateLastResultText;
        private set
        {
            if (_updateLastResultText == value) return;
            _updateLastResultText = value;
            OnPropertyChanged();
        }
    }
    private string _updateLastResultText = "暂无自动升级记录";

    // 本次进程启动时从 restore-pending.flag 一次性捕获的恢复结果（marker 已消费；仅内存保留，供本次启动展示）。
    private string? _startupRestoreReport;
    private bool _startupRestoreCaptured;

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
            var next = value ?? "";
            if (Settings.UpdateFeedUrl != next)
            {
                // 换了更新源：作废旧代次的检查/下载，清掉旧源发现的新版，避免拿旧清单继续“立即更新”。
                CancelUpdateWork();
                SetAvailableUpdate(null);
                UpdateStatusText = "更新源已更改，请重新检查更新";
                UpdateStageText = "阶段：空闲";
            }
            Settings.UpdateFeedUrl = next;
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
        CheckUpdateCommand = new AsyncRelayCommand(() => CheckUpdateAsync(manual: true), CanCheckUpdate);
        InstallUpdateNowCommand = new AsyncRelayCommand(InstallAvailableUpdateAsync, CanInstallUpdateNow);
        CancelUpdateDownloadCommand = new RelayCommand(CancelUpdateDownload, () => UpdateDownloading);
    }

    private bool CanCheckUpdate() => !Busy && !UpdateBusy && !UpdateDownloading && !UpdateInstalling;
    private bool CanInstallUpdateNow() => UpdateAvailable && !Busy && !UpdateBusy && !UpdateDownloading && !UpdateInstalling;

    private const string InsecureFeedTitle = "不安全更新源";
    private const string InsecureFeedCancelText = "已取消：更新源不是 HTTPS";

    /// <summary>安装包地址不安全（非 HTTPS 且非回环）时统一的不可下载提示；状态、阶段、可用性提示共用同一句。</summary>
    internal const string InsecurePackageMessage = "安装包地址不是 HTTPS，无法下载";
    /// <summary>绿色版不可用原因：实际要打开的发布页不是 HTTPS/回环 HTTP（与安装包地址分开校验）。</summary>
    internal const string InsecureReleasePageMessage = "发布页地址不是 HTTPS，无法打开";

    /// <summary>手动检查遇到非回环 HTTP 清单源时的确认文案：明确只放开清单检查，安装包下载仍强制 HTTPS。</summary>
    internal const string InsecureFeedCheckNotice =
        "当前清单源使用不安全的 HTTP。仅允许继续检查清单；安装包下载仍强制 HTTPS（回环除外），若清单中的安装包地址不是 HTTPS 将被拒绝。建议改用 HTTPS。点「确定」仅继续检查，点「取消」放弃。";

    /// <summary>「立即更新」时清单源仍为 HTTP 的再次确认文案：仅对已通过 HTTPS/回环校验的安装包继续下载。</summary>
    internal const string InsecureFeedInstallNotice =
        "当前清单源使用不安全的 HTTP。安装包下载仍强制 HTTPS（回环除外），仅当清单中的安装包地址为 HTTPS（本地回环测试除外）时才允许继续。建议改用 HTTPS。点「确定」继续更新，点「取消」放弃。";

    /// <summary>HTTP 且非回环的更新源属于明文自定义源；HTTPS 与本地回环 HTTP（自测）不算。</summary>
    private static bool IsInsecureHttpFeed(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)) return false;
        return uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && !uri.IsLoopback;
    }

    /// <summary>
    /// 手动检查/立即更新前：不安全 HTTP 源必须由用户明确确认；取消则不发起任何后续动作。
    /// checking=true 用于手动检查（只放开清单检查，不放开安装包明文下载）；checking=false 用于已发现可用更新后的立即更新再次确认。
    /// </summary>
    private bool ConfirmInsecureFeed(string feed, string cancelStage, bool checking)
    {
        if (!IsInsecureHttpFeed(feed)) return true;
        var notice = checking ? InsecureFeedCheckNotice : InsecureFeedInstallNotice;
        if (Ui.Confirm(notice + "\n\n更新源：" + feed, InsecureFeedTitle))
            return true;
        UpdateStatusText = InsecureFeedCancelText;
        UpdateStageText = cancelStage;
        Log.Info("更新：用户已取消：更新源不是 HTTPS");
        return false;
    }

    /// <summary>
    /// 进入任何“检查/更新”动作前先看是否已有更新在进行：
    /// 1) 上次升级仍在窗口内（pending.json 在、当前版本低于目标、尚无结果标记）→ 不重新启动安装器；
    /// 2) 另一个 GTBox 进程正持有跨进程更新锁 → 提示 Wait。
    /// 自动检查静默跳过（不弹确认框）；手动检查/立即更新给出明确等待提示。
    /// </summary>
    private bool BlockUpdateStart(bool manual)
    {
        string? message = null;
        string stage;
        if (UpdateService.IsUpdateInProgress())
        {
            message = UpdateService.UpdateInProgressMessage;
            stage = "阶段：更新正在进行，等待完成";
        }
        else if (UpdateRunLock.IsBusy())
        {
            message = UpdateRunLock.BusyMessage;
            stage = "阶段：另一个更新正在进行";
        }
        else if (manual)
        {
            // 手动入口先短暂探测能否真正拿到锁（探测后立即释放，不跨网络检查/确认框持锁）：
            // 锁目录不可写时提前明确提示；自动检查不在此弹窗，仍可只读查询清单，真正下载前由 DownloadAndInstallAsync 阻断。
            using var probe = UpdateRunLock.TryAcquire(TimeSpan.Zero);
            if (probe is null)
            {
                message = UpdateRunLock.BusyMessage;
                stage = "阶段：另一个更新正在进行";
            }
            else if (probe.Degraded)
            {
                UpdateStatusText = "更新失败：" + UpdateRunLock.UnavailableMessage;
                UpdateStageText = "阶段：更新不可用（无法创建更新互斥锁）";
                Log.Warn("更新未开始：更新互斥锁不可用；锁路径=" + probe.LockPath +
                         (string.IsNullOrWhiteSpace(probe.LastError) ? "" : "；" + probe.LastError));
                Ui.Error(UpdateRunLock.UnavailableMessage);
                return true;
            }
            else
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        UpdateStatusText = message;
        UpdateStageText = stage;
        if (manual) Ui.Info(message);
        else Log.Info("更新：" + message + "（已跳过本次自动检查，不弹确认）");
        return true;
    }

    /// <summary>刷新更新相关命令的可用状态（Busy setter 通过 RefreshCommands 也会反射刷新）。</summary>
    private void RaiseUpdateCommands()
    {
        CheckUpdateCommand?.RaiseCanExecuteChanged();
        InstallUpdateNowCommand?.RaiseCanExecuteChanged();
        CancelUpdateDownloadCommand?.RaiseCanExecuteChanged();
    }

    /// <summary>
    /// 设置启动时取得的上次自动升级报告（由 MainViewModel 构造函数在 TakePendingReport() 之后调用）。
    /// 空报告（没有待确认的升级）不会清掉页面已显示的预览结果。
    /// </summary>
    public void SetPendingReport(UpdateService.PendingReport? report)
    {
        if (report is null) return;
        if (!string.IsNullOrWhiteSpace(report.Failure))
        {
            UpdateLastResultText = report.Failure.Trim();
        }
        else if (!string.IsNullOrWhiteSpace(report.Success))
        {
            var version = report.Success.Trim().TrimStart('v', 'V');
            UpdateLastResultText = $"上次自动升级成功：已升级到 v{version}";
        }
        else if (!string.IsNullOrWhiteSpace(_startupRestoreReport))
        {
            // 本次启动没有待报告的自动升级，但有本次恢复（marker 存在才捕获）：展示一次恢复结果；
            // marker 已在启动捕获时消费，下次重启不再显示旧恢复结果。
            UpdateLastResultText = _startupRestoreReport;
        }
        // Failure / Success 都为空：没有待确认的结果，保留当前显示（可能是 Peek 预览或默认文案）。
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
            RaiseUpdateCommands();
        }
    }
    public bool NotUpdateBusy => !_updateBusy;

    /// <summary>
    /// 更新是否可用（纯逻辑，installed 可注入以便自测覆盖安装版/绿色版两种语义）：
    /// 绿色版只打开 info.PageUrl 发布页（不下载 info.Url）：PageUrl 非空必须是 HTTPS 或回环 HTTP，为空则回落默认发布页
    /// https://github.com/FunnyGold/GTBox/releases/latest；发布页不合法返回“发布页地址不是 HTTPS，无法打开”，绝不打开危险页。
    /// 安装版仍要求安装包地址是 HTTPS 或回环 HTTP（否则“安装包地址不是 HTTPS，无法下载”），且 SHA-256 为有效 64 位十六进制、
    /// 大小不超过上限，与绿色版各自只看真正会用到的地址。
    /// </summary>
    internal static bool IsUsableUpdate(UpdateInfo? info, bool installed, out string reason)
    {
        reason = "";
        if (info is null) { reason = installed ? "更新清单缺少安装包地址" : "更新清单缺少发布页地址"; return false; }
        if (!installed)
        {
            // 绿色版：只校验实际会 ShellExecute 打开的发布页；清单里的安装包地址只给安装版用，不参与绿色版判断。
            var page = UpdateChecker.EffectiveReleasePageUrl(info.PageUrl);
            if (!UpdateChecker.IsAllowedReleasePageUri(page)) { reason = InsecureReleasePageMessage; return false; }
            return true;
        }
        if (string.IsNullOrWhiteSpace(info.Url)) { reason = "更新清单缺少安装包地址"; return false; }
        if (!UpdateChecker.IsAllowedDownloadUri(info.Url)) { reason = InsecurePackageMessage; return false; }
        var sha = (info.Sha256 ?? "").Trim();
        if (sha.Length != 64 || !sha.All(Uri.IsHexDigit)) { reason = "更新清单缺少有效的 SHA-256，无法自动更新"; return false; }
        if (info.Size <= 0) { reason = "更新清单缺少有效的安装包大小，无法自动更新"; return false; }
        if (info.Size > UpdateChecker.MaxDownloadBytes) { reason = "安装包超过安全大小上限，无法自动更新"; return false; }
        return true;
    }

    private static bool IsUsableUpdate(UpdateInfo? info, out string reason)
        => IsUsableUpdate(info, UpdateService.IsInstalled, out reason);

    private static bool IsUsableUpdate(UpdateInfo? info)
        => IsUsableUpdate(info, UpdateService.IsInstalled, out _);

    private void SetAvailableUpdate(UpdateInfo? info, bool deferred = false)
    {
        var unavailableReason = "";
        var usable = info is not null && IsUsableUpdate(info, out unavailableReason);
        if (!usable) info = null; // 清单信息不完整/不安全时不启用「立即更新」，但保留不可用原因供页面显示
        var changed = !ReferenceEquals(_availableUpdate, info);
        _availableUpdate = info;
        if (changed) OnPropertyChanged(nameof(UpdateAvailable));
        UpdateAvailableText = info is null
            ? (string.IsNullOrEmpty(unavailableReason) ? "暂无可用更新" : $"发现新版但不可下载：{unavailableReason}")
            : deferred
                ? $"有可用更新 · v{info.VersionText}（已跳过自动提示）"
                : $"有可用更新 · v{info.VersionText}";
        RaiseUpdateCommands();
    }

    /// <summary>发现新版但清单/安装包地址不可安全下载：清空可用更新（禁用「立即更新」）并在状态与阶段中给出同一原因。</summary>
    private void ShowUpdateUnavailable(UpdateInfo info, string reason)
    {
        SetAvailableUpdate(info);
        UpdateStatusText = $"发现新版 {info.VersionText}，但{reason}";
        UpdateStageText = $"阶段：无法下载（{reason}）";
    }

    /// <summary>启动后静默检查一次（3 秒后，不影响启动）。</summary>
    public void ScheduleAutoUpdateCheck()
    {
        // 构造函数随后会调用 TakePendingReport() 消费 pending 标记。这里先只读预览一次，
        // 让更新页在报告被消费前就能显示上次升级结果；SetPendingReport 之后会用正式结果覆盖。
        try { SetPendingReport(UpdateService.PeekPendingReport()); }
        catch { /* 只读预览失败不影响启动 */ }
        // 恢复结果同样只在启动时消费一次：没有 restore-pending.flag 就忽略长期残留的 restore-result.txt；
        // 有标记则读取并消费标记（保留 result 文件），结果留在本次进程内存里，SetPendingReport 负责展示。
        if (!_startupRestoreCaptured)
        {
            _startupRestoreCaptured = true;
            try { _startupRestoreReport = UpdateService.CaptureStartupRestoreReport(); }
            catch { _startupRestoreReport = null; }
        }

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
        if (Busy || UpdateBusy || UpdateDownloading || UpdateInstalling) return;
        // 上次升级还在进行 / 另一个 GTBox 进程正在更新：自动检查静默跳过，手动检查提示等待，均不再弹更新确认。
        if (BlockUpdateStart(manual)) return;
        var feed = UpdateService.FeedUrl(Settings);
        var allowInsecureHttp = false;
        if (IsInsecureHttpFeed(feed))
        {
            if (!manual)
            {
                // 自动检查绝不弹确认、绝不明文请求不安全 HTTP 源；只记录状态与日志，交给用户手动决定。
                UpdateStatusText = "自动检查已跳过：更新源不是 HTTPS，请手动检查并确认或改用 HTTPS";
                UpdateStageText = "阶段：自动检查已跳过（不安全更新源）";
                Log.Info("更新：" + UpdateStatusText);
                return;
            }
            if (!ConfirmInsecureFeed(feed, "阶段：已取消检查", checking: true)) return;
            allowInsecureHttp = true; // 仅本次用户已明确确认的清单检查放开；安装包下载仍强制 HTTPS/回环
        }
        var generation = ++_updateGeneration;
        try { _updateCheckCts?.Cancel(); _updateCheckCts?.Dispose(); } catch { }
        var cts = new CancellationTokenSource();
        _updateCheckCts = cts;
        UpdateBusy = true;
        using var updateCheckBusy = AcquireBusy("更新检查");
        // 自动检查也要让更新页看得到“正在检查”，不再只有手动检查才更新状态。
        UpdateStatusText = "正在检查…";
        UpdateStageText = "阶段：正在检查更新";
        try
        {
            var info = await Task.Run(
                () => UpdateChecker.CheckAsync(feed, cts.Token, allowInsecureHttp: allowInsecureHttp), cts.Token);
            if (generation != _updateGeneration || cts.IsCancellationRequested) return;
            Settings.UpdateLastCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            OnPropertyChanged(nameof(UpdateLastCheckText));
            SaveSettingsDebounced();

            if (info is null)
            {
                UpdateStatusText = "检查失败：清单格式不对或网络不通";
                UpdateStageText = "阶段：检查失败";
                if (manual) Ui.Error("检查更新失败。\n\n清单地址：" + feed +
                                      "\n\n如果是内网或代理环境，可以在设置里换一个清单地址。");
                return;
            }

            var current = UpdateService.CurrentVersion;
            if (!UpdateChecker.IsNewer(info.Version, current))
            {
                SetAvailableUpdate(null);
                UpdateStatusText = $"已是最新（{current.ToString(3)}）";
                UpdateStageText = "阶段：已是最新";
                if (manual) Ui.Info($"已经是最新版本 {current.ToString(3)}。");
                return;
            }

            // 新版存在但实际会用的地址不可用（安装版：安装包地址/SHA/大小；绿色版：发布页地址）：明确标记不可用并禁用「立即更新」，
            // 绝不进入承诺“下载并升级”的确认框，绿色版也绝不打开不安全的发布页；手动检查时额外提示用户改用 HTTPS 源或修正清单。
            if (!IsUsableUpdate(info, out var unusableReason))
            {
                ShowUpdateUnavailable(info, unusableReason);
                if (!UpdateService.IsInstalled)
                {
                    var page = UpdateChecker.EffectiveReleasePageUrl(info.PageUrl);
                    Log.Warn($"更新：{info.VersionText} 不可用：{unusableReason}；清单源={feed}；发布页地址={page}");
                    if (manual)
                        Ui.Info($"发现新版本 {info.VersionText}，但{unusableReason}。\n\n清单源：" + feed +
                                "\n发布页地址：" + page +
                                "\n\n绿色版只打开发布页，仅允许 HTTPS（本地回环测试除外）；请改用 HTTPS 更新源，或联系源维护者修正清单。");
                }
                else
                {
                    Log.Warn($"更新：{info.VersionText} 不可下载：{unusableReason}；清单源={feed}；安装包地址={info.Url}");
                    if (manual)
                        Ui.Info($"发现新版本 {info.VersionText}，但{unusableReason}。\n\n清单源：" + feed +
                                "\n安装包地址：" + info.Url +
                                "\n\n安装包下载只允许 HTTPS（本地回环测试除外）；请改用 HTTPS 更新源，或联系源维护者修正清单。");
                }
                return;
            }

            if (!manual && Settings.UpdateSkippedVersion == info.VersionText)
            {
                UpdateStatusText = $"已跳过 {info.VersionText}（自动检查不再提示）";
                UpdateStageText = "阶段：已跳过此版本";
                SetAvailableUpdate(info, deferred: true); // 用户仍可在更新页手动点「立即更新」
                Log.Info($"更新：{info.VersionText} 已被跳过，不再提示");
                return;
            }

            // 网络检查期间状态可能变化（另一个实例开始更新或已写好 pending）：再核对一次，避免弹出确认后又重复启动安装器。
            if (BlockUpdateStart(manual)) return;

            SetAvailableUpdate(info);
            UpdateStatusText = $"发现新版 {info.VersionText}";
            UpdateStageText = "阶段：等待确认";
            await PromptUpdateAsync(info);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (generation == _updateGeneration)
            {
                UpdateStatusText = "已取消检查更新";
                UpdateStageText = "阶段：已取消检查";
            }
        }
        catch (Exception ex)
        {
            if (generation == _updateGeneration)
            {
                UpdateStatusText = "检查失败：" + ex.Message;
                UpdateStageText = "阶段：检查失败";
            }
            Log.Warn("检查更新失败：" + ex.Message);
            if (manual) Ui.Error("检查更新失败：" + ex.Message);
        }
        finally
        {
            // 同一时刻只允许一个检查（开头有 UpdateBusy 守卫），所以无论代次如何都由本次负责复位，
            // 否则换更新源取消旧检查后 UpdateBusy 会永远为 true、检查按钮再也不能点。
            UpdateBusy = false;
            if (ReferenceEquals(_updateCheckCts, cts))
            {
                _updateCheckCts = null;
                cts.Dispose();
            }
        }
    }

    private async Task PromptUpdateAsync(UpdateInfo info)
    {
        // 防御性复核：不可安全下载的更新绝不显示“点确定下载并升级”的承诺。
        if (!IsUsableUpdate(info, out var unusableReason))
        {
            ShowUpdateUnavailable(info, unusableReason);
            Log.Warn(UpdateService.IsInstalled
                ? $"更新：拒绝进入更新确认：{info.VersionText}，{unusableReason}；安装包地址={info.Url}"
                : $"更新：拒绝进入更新确认：{info.VersionText}，{unusableReason}；发布页地址={UpdateChecker.EffectiveReleasePageUrl(info.PageUrl)}");
            return;
        }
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
            UpdateStageText = "阶段：已跳过此版本";
            SetAvailableUpdate(info, deferred: true); // 仍允许在更新页手动「立即更新」
            return;
        }

        if (!UpdateService.IsInstalled)
        {
            UpdateService.OpenReleasePage(info.PageUrl);
            UpdateStatusText = $"已打开发布页，请手动下载并安装 {info.VersionText}";
            UpdateStageText = "阶段：等待手动下载";
            return;
        }

        UpdateStatusText = $"准备下载 {info.VersionText}…";
        UpdateStageText = "阶段：准备下载";
        await DownloadAndInstallAsync(info);
    }

    /// <summary>「立即更新」按钮：复用确认框「确定」后的下载安装流程；点击时重新核对状态，不能重入。</summary>
    private async Task InstallAvailableUpdateAsync()
    {
        if (UpdateBusy || Busy || UpdateDownloading || UpdateInstalling) return;
        var info = _availableUpdate;
        if (info is null)
        {
            SetAvailableUpdate(null);
            return;
        }
        if (!IsUsableUpdate(info, out var unusableReason))
        {
            ShowUpdateUnavailable(info, unusableReason);
            return;
        }

        // 手动「立即更新」：升级窗口内或另一个进程持锁时明确提示等待，不打开下载页/不再次启动安装器。
        if (BlockUpdateStart(manual: true)) return;

        // 当前更新源仍是不安全 HTTP 时，手动立即更新前再次明确确认（避免检查后残留的可用更新绕过警告）。
        if (!ConfirmInsecureFeed(UpdateService.FeedUrl(Settings), "阶段：已取消更新", checking: false)) return;

        if (!UpdateService.IsInstalled)
        {
            UpdateService.OpenReleasePage(info.PageUrl);
            UpdateStatusText = $"已打开发布页，请手动下载并安装 {info.VersionText}";
            UpdateStageText = "阶段：等待手动下载";
            return;
        }

        UpdateStatusText = $"准备下载 {info.VersionText}…";
        UpdateStageText = "阶段：准备下载";
        await DownloadAndInstallAsync(info);
    }

    private void CancelUpdateDownload()
    {
        if (!UpdateDownloading) return;
        // 只取消下载令牌，不改代次；取消后的收尾由 DownloadAndInstallAsync 的取消分支统一完成。
        UpdateStatusText = "正在取消下载…";
        UpdateStageText = "阶段：正在取消下载…";
        try { _updateDownloadCts?.Cancel(); } catch { }
    }

    private async Task DownloadAndInstallAsync(UpdateInfo info)
    {
        if (UpdateDownloading || UpdateInstalling) return; // 与「立即更新」命令双重防重入
        // 下载入口兜底：即使绕过按钮/确认框，也不为不安全或信息不完整的安装包启动下载/写 attempt。
        if (!IsUsableUpdate(info, out var unusableReason))
        {
            ShowUpdateUnavailable(info, unusableReason);
            Log.Warn($"更新未开始：{info.VersionText} 不可下载：{unusableReason}；安装包地址={info.Url}");
            Ui.Error($"无法下载 {info.VersionText}：{unusableReason}。\n\n安装包下载只允许 HTTPS（本地回环测试除外）。");
            return;
        }
        using var updateDownloadBusy = AcquireBusy("更新下载安装");

        // 跨进程互斥：锁覆盖 下载/二次校验 → 写 attempt 的 Setup/脚本与 pending → 启动安装器。
        // 另一个 GTBox 进程正持锁时直接提示并放弃，绝不触碰同一个 Setup / 脚本 / pending。
        using var updateLock = UpdateRunLock.TryAcquire(TimeSpan.Zero);
        if (updateLock is null)
        {
            UpdateStatusText = "更新未开始：" + UpdateRunLock.BusyMessage;
            UpdateStageText = "阶段：另一个更新正在进行";
            Ui.Info(UpdateRunLock.BusyMessage);
            return;
        }
        // 锁目录不可写/不可用：绝不静默降级继续下载或写 attempt；在设置任何下载状态前明确阻断并返回。
        if (updateLock.Degraded)
        {
            Log.Warn("更新未开始：更新互斥锁不可用；锁路径=" + updateLock.LockPath +
                     (string.IsNullOrWhiteSpace(updateLock.LastError) ? "" : "；" + updateLock.LastError));
            UpdateStatusText = "更新失败：" + UpdateRunLock.UnavailableMessage;
            UpdateStageText = "阶段：更新不可用（无法创建更新互斥锁）";
            Ui.Error(UpdateRunLock.UnavailableMessage);
            return; // using 释放 Busy 租约；尚未创建 CTS/attempt，也未开始下载
        }
        // 拿到锁后再核对一次：可能在“检查更新/确认框”期间，另一个实例已经安排好安装并进入升级窗口。
        if (UpdateService.IsUpdateInProgress())
        {
            UpdateStatusText = UpdateService.UpdateInProgressMessage;
            UpdateStageText = "阶段：更新正在进行，等待完成";
            Ui.Info(UpdateService.UpdateInProgressMessage);
            return;
        }
        // 此刻已持有全局锁且确认不在升级窗口内；创建新 attempt 前清理超龄孤儿目录（默认 24 小时，清理失败只记日志）。
        UpdateService.CleanupOrphanAttempts();

        var generation = _updateGeneration;
        try { _updateDownloadCts?.Cancel(); _updateDownloadCts?.Dispose(); } catch { }
        var cts = new CancellationTokenSource();
        _updateDownloadCts = cts;
        // 每次更新独立 attempt 目录：Setup/cmd/vbs/result 都放里面，pending.json 仍固定在 updates 根目录。
        string? attemptDir = null;
        var scheduled = false; // 是否已成功把更新交给安装脚本（成功后 attempt 归脚本/下一次 TakePendingReport 清理）
        UpdateProgressPercent = 0;
        UpdateDownloading = true;
        UpdateInstalling = false;
        UpdateStageText = "阶段：正在下载 0%";
        UpdateStatusText = $"正在下载 {info.VersionText}…";
        BusyText = $"正在下载 {info.VersionText}…";
        var acceptingProgress = true; // 下载循环结束后丢弃迟到的进度回调，避免覆盖“正在校验/安装”状态
        try
        {
            attemptDir = UpdateService.CreateAttemptDirectory();
            var file = UpdateService.GetSetupPath(attemptDir, info.VersionText);
            var progress = new Progress<double>(p =>
            {
                if (!acceptingProgress || generation != _updateGeneration || cts.IsCancellationRequested) return;
                var percent = Math.Clamp(p * 100, 0, 100);
                UpdateProgressPercent = percent;
                ReportProgress(percent);
                var text = $"正在下载 {info.VersionText}… {percent:0}%";
                UpdateStageText = $"阶段：正在下载 {percent:0}%";
                UpdateStatusText = text;
                BusyText = text;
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
            acceptingProgress = false;
            if (generation != _updateGeneration || cts.IsCancellationRequested) return;
            if (!ok)
            {
                var reason = lastError?.Message ?? "SHA-256 或文件大小校验不通过（可能下载被代理改写或文件不完整）";
                UpdateStatusText = "更新失败：" + reason;
                UpdateStageText = "阶段：下载失败";
                Log.Warn($"更新失败（{info.VersionText}）：{reason}；URL={info.Url}");
                Ui.Error($"下载/校验 {info.VersionText} 失败：\n{reason}\n\n" +
                         "可以稍后重试；如果一直失败，用浏览器打开下面的地址手动下载安装包：\n" + info.Url);
                return;
            }

            // 下载完成先进入二次校验；校验通过前不提示“即将安装”，也不启动安装器。
            UpdateProgressPercent = 100;
            UpdateStatusText = $"已下载 {info.VersionText}，正在校验安装包…";
            UpdateStageText = "阶段：二次校验安装包";
            // 执行安装包前再次校验文件哈希，缩小“校验后到真正执行前”的本地替换窗口。
            var recheck = await UpdateChecker.ComputeSha256Async(file, cts.Token);
            if (generation != _updateGeneration || cts.IsCancellationRequested) return;
            if (!string.Equals(recheck, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                UpdateStatusText = "更新失败：安装包二次校验不一致";
                UpdateStageText = "阶段：校验失败，已阻止安装";
                Ui.Error("安装包在下载后发生了变化（SHA-256 不一致），已取消安装。请重新检查更新。");
                return;
            }

            UpdateInstalling = true;
            UpdateDownloading = false; // 已进入安装阶段：进度条收起、取消下载禁用
            UpdateStageText = $"阶段：正在启动安装程序（{info.VersionText}）";
            UpdateStatusText = "校验通过，正在启动安装程序…";
            Ui.Info("下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。");
            // 提示期间若更新源变更/窗口关闭导致取消，则不再启动安装包。
            if (generation != _updateGeneration || cts.IsCancellationRequested) return;
            UpdateService.RunInstaller(file, info.VersionText, attemptDir);
            scheduled = true; // 从这里起 Setup/脚本/结果标记归安装脚本使用，取消/失败清理不能删它
            UpdateStageText = "阶段：安装程序已启动，等待自动重启";
            UpdateStatusText = $"已启动 {info.VersionText} 的安装程序，安装完成后会自动打开新版本";
            System.Windows.Application.Current?.Shutdown();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (generation == _updateGeneration)
            {
                UpdateStatusText = "已取消下载更新";
                UpdateStageText = "阶段：已取消下载";
            }
        }
        catch (Exception ex)
        {
            Log.Warn("更新失败：" + ex.Message);
            if (generation == _updateGeneration)
            {
                UpdateStatusText = "更新失败：" + ex.Message;
                UpdateStageText = "阶段：更新失败";
                Ui.Error("更新失败：" + ex.Message);
            }
        }
        finally
        {
            acceptingProgress = false;
            // 未成功交给安装脚本（取消 / 下载失败 / 二次校验失败 / 写脚本或启动器失败）：只清本次自己的 attempt 目录；
            // 成功安排后保留 attempt，由新进程 TakePendingReport 报告成功/失败后再清理。
            if (!scheduled && attemptDir is not null) UpdateService.TryDeleteOwnAttempt(attemptDir);
            UpdateInstalling = false;
            UpdateDownloading = false;
            UpdateProgressPercent = 0;
            try
            {
                if (ReferenceEquals(_updateDownloadCts, cts))
                {
                    _updateDownloadCts = null;
                    cts.Dispose();
                }
            }
            catch { }
            RaiseUpdateCommands(); // 取消/失败后恢复「检查更新」「立即更新」可用
        }
    }
}
