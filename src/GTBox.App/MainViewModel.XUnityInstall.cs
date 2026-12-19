using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using GTBox.Core;
using GTBox.Core.CommandLine;
using GTBox.Core.Engines;

namespace GTBox.App;

/// <summary>Unity 目录解析结果（与 Core EngineDetector / XUnityInstallCommand 的目录判定保持一致）。</summary>
public sealed class XUnityInstallTargetInfo
{
    public bool Ok { get; init; }
    public string RootDir { get; init; } = "";
    public string EngineId { get; init; } = "";
    public string EngineName { get; init; } = "";
    public bool IsIl2Cpp { get; init; }
    /// <summary>不可安装时的用户可读原因。</summary>
    public string Reason { get; init; } = "";
}

/// <summary>
/// Unity / XUnity.AutoTranslator 一键安装的 GUI 后端（设置页按钮只负责绑定与确认框）。
///
/// 设计要点：
/// 1. 只出计划、不自动执行：<see cref="BuildXUnityInstallPlan"/> / <see cref="BuildXUnityInstallConfirmText"/> 为只读；
///    真正落盘只发生在用户确认后调用 <see cref="InstallXUnityCommand"/> 或 <see cref="InstallXUnityAsync"/>。
/// 2. 真实 CLI 子进程：默认用 <c>Environment.ProcessPath --cli xunity --install ...</c>（gtbox-cli.exe 宿主则省略 --cli），
///    重定向 stdout/stderr，避免 Console.SetOut 全局竞态；找不到自身 exe 才退回进程内 Cli.Run（不可取消）。
/// 3. 结果与日志：退出码 0 → 成功并提示重启；非 0 → 状态/错误摘要含输出尾部；取消 → 明确取消文案。
///    原始输出写入 <see cref="Log"/>，内存尾行最多 200 行 / UTF-8 8KB 供界面实时展示。
/// 4. 防重入：XUnityInstallBusy 或全局 Busy 时命令 CanExecute=false；取消按钮只在安装中可用。
///
/// 接入：主代理只需在 MainViewModel 构造函数里 <c>InitXUnity();</c> 之后加一行 <c>InitXUnityInstall();</c>。
/// </summary>
public partial class MainViewModel
{
    private CancellationTokenSource? _xunityInstallCts;
    private bool _xunityInstallBusy;
    private string _xunityInstallStatus = "尚未安装";
    private string _xunityInstallLogTail = "";
    private readonly XUnityOutputTail _xunityInstallTail = new();
    private bool _xunityInstallWired;

    public AsyncRelayCommand InstallXUnityCommand { get; private set; } = null!;
    public RelayCommand CancelXUnityInstallCommand { get; private set; } = null!;

    /// <summary>安装进行中（命令禁用、取消可用、全局 Busy 租约持有）。</summary>
    public bool XUnityInstallBusy
    {
        get => _xunityInstallBusy;
        private set
        {
            if (_xunityInstallBusy == value) return;
            _xunityInstallBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanInstallXUnity));
            OnPropertyChanged(nameof(XUnityInstallBlockReason));
            OnPropertyChanged(nameof(XUnityInstallPreviewText));
            InstallXUnityCommand?.RaiseCanExecuteChanged();
            CancelXUnityInstallCommand?.RaiseCanExecuteChanged();
        }
    }

    /// <summary>最近一次安装的状态：成功（含重启提示）/ 失败摘要（含输出尾部）/ 已取消。</summary>
    public string XUnityInstallStatus
    {
        get => _xunityInstallStatus;
        private set
        {
            if (_xunityInstallStatus == value) return;
            _xunityInstallStatus = value;
            OnPropertyChanged();
        }
    }

    /// <summary>本次安装累计输出的尾行（≤200 行、UTF-8 ≤8KB），随安装实时更新。</summary>
    public string XUnityInstallLogTail
    {
        get => _xunityInstallLogTail;
        private set
        {
            if (_xunityInstallLogTail == value) return;
            _xunityInstallLogTail = value;
            OnPropertyChanged();
        }
    }

    /// <summary>当前选中游戏是否可安装（不含“正在安装/其它忙碌”）。</summary>
    public bool CanInstallXUnity => !XUnityInstallBusy && !Busy && ResolveXUnityInstallTarget().Ok;

    /// <summary>按钮禁用原因（可安装时为空串），用于 Tooltip / 空态提示。</summary>
    public string XUnityInstallBlockReason
    {
        get
        {
            if (XUnityInstallBusy) return "正在安装 XUnity…";
            var target = ResolveXUnityInstallTarget();
            return target.Ok ? "" : target.Reason;
        }
    }

    /// <summary>确认框里展示的命令预览（只读计算，不启动进程、不写盘）。</summary>
    public string XUnityInstallPreviewText
    {
        get
        {
            var plan = BuildXUnityInstallPlan();
            return plan is null ? "" : plan.DisplayCommand;
        }
    }

    /// <summary>由构造函数调用：建立命令并监听选中游戏/相关设置变化以刷新可用性与预览。</summary>
    private void InitXUnityInstall()
    {
        InstallXUnityCommand = new AsyncRelayCommand(() => InstallXUnityAsync(),
            () => !XUnityInstallBusy && !Busy && ResolveXUnityInstallTarget().Ok);
        CancelXUnityInstallCommand = new RelayCommand(CancelXUnityInstall, () => XUnityInstallBusy);
        if (!_xunityInstallWired)
        {
            _xunityInstallWired = true;
            PropertyChanged += OnXUnityInstallPropertyChanged;
        }
    }

    private void OnXUnityInstallPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SelectedGame):
            case nameof(Project):
                if (!XUnityInstallBusy)
                {
                    _xunityInstallTail.Clear();
                    XUnityInstallLogTail = "";
                    XUnityInstallStatus = "尚未安装";
                }
                OnPropertyChanged(nameof(CanInstallXUnity));
                OnPropertyChanged(nameof(XUnityInstallBlockReason));
                OnPropertyChanged(nameof(XUnityInstallPreviewText));
                InstallXUnityCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(AllowIl2CppAutoInstall):
            case nameof(UnityCjkFontPath):
            case nameof(UnityTmpFontPath):
            case nameof(LocalServerPort):
                OnPropertyChanged(nameof(XUnityInstallPreviewText));
                break;
        }
    }

    /// <summary>
    /// 解析当前选中游戏的 Unity 根目录（只读）：镜像 XUnityInstallCommand 的目录识别（顶层候选 exe → EngineDetector.Detect(exes[0]).RootDir）。
    /// 仅当游戏条目/项目/实际目录任一识别为 Unity 且目录内有候选 exe 时返回 Ok。
    /// </summary>
    public XUnityInstallTargetInfo ResolveXUnityInstallTarget()
    {
        var game = SelectedGame;
        if (game is null) return Fail("请先选择一个游戏（仅 Unity 游戏支持 XUnity 安装）。");
        var raw = (game.RootDir ?? "").Trim();
        if (raw.Length == 0 || !Directory.Exists(raw)) return Fail("游戏目录不存在：" + raw);

        string root;
        try { root = Path.GetFullPath(raw); }
        catch (Exception ex) { return Fail("游戏目录无效：" + ex.Message); }

        var effectiveRoot = root;
        string detectedId, detectedName;
        try
        {
            var exes = EngineDetector.FindCandidateExes(effectiveRoot);
            if (exes.Count == 0) return Fail("游戏目录里没有找到可执行文件，无法安装：" + root);
            var det = EngineDetector.Detect(exes[0]);
            detectedId = det.EngineId ?? "";
            detectedName = string.IsNullOrWhiteSpace(det.EngineName) ? detectedId : det.EngineName;
            if (!string.IsNullOrWhiteSpace(det.RootDir)) effectiveRoot = det.RootDir;
        }
        catch (Exception ex)
        {
            return Fail("检测 Unity 目录失败：" + ex.Message);
        }

        var gameSaysUnity = string.Equals(game.EngineId, "unity", StringComparison.OrdinalIgnoreCase);
        var projectSaysUnity = string.Equals(_project?.EngineId, "unity", StringComparison.OrdinalIgnoreCase);
        var detectedUnity = string.Equals(detectedId, "unity", StringComparison.OrdinalIgnoreCase);
        if (!gameSaysUnity && !projectSaysUnity && !detectedUnity)
        {
            var name = !string.IsNullOrWhiteSpace(game.EngineName) ? game.EngineName : detectedName;
            var id = !string.IsNullOrWhiteSpace(game.EngineId) ? game.EngineId : detectedId;
            return Fail($"仅支持 Unity 游戏：当前识别为 {name}（{id}），XUnity 安装不适用于该引擎。");
        }

        var il2cpp = false;
        try { il2cpp = File.Exists(Path.Combine(effectiveRoot, "GameAssembly.dll")); } catch { }
        return new XUnityInstallTargetInfo
        {
            Ok = true, RootDir = effectiveRoot, EngineId = "unity", EngineName = "Unity", IsIl2Cpp = il2cpp
        };
    }

    /// <summary>构建安装计划（只读、不启动进程、不写盘）。当前选中游戏不可安装时返回 null。</summary>
    public XUnityInstallPlan? BuildXUnityInstallPlan(string? hostExeOverride = null)
    {
        var target = ResolveXUnityInstallTarget();
        if (!target.Ok) return null;
        var port = LocalServerPort;
        if (port <= 0 || port > 65535) port = 8731;
        var font = string.IsNullOrWhiteSpace(UnityCjkFontPath) ? null : UnityCjkFontPath.Trim();
        var tmpFont = string.IsNullOrWhiteSpace(UnityTmpFontPath) ? null : UnityTmpFontPath.Trim();
        return XUnityInstallRunner.BuildPlan(target.RootDir, port, font, tmpFont, AllowIl2CppAutoInstall,
            target.IsIl2Cpp, hostExeOverride);
    }

    /// <summary>
    /// 确认框文案（只读）：列出目标游戏、目录、将写入的内容、IL2CPP 开关状态、实际命令。
    /// 主代理可直接：<c>if (Ui.Confirm(vm.BuildXUnityInstallConfirmText(), "确认安装 XUnity")) await vm.InstallXUnityAsync();</c>
    /// </summary>
    public string BuildXUnityInstallConfirmText(string? hostExeOverride = null)
    {
        var target = ResolveXUnityInstallTarget();
        var plan = BuildXUnityInstallPlan(hostExeOverride);
        if (plan is null) return string.IsNullOrWhiteSpace(target.Reason) ? "当前无法安装 XUnity。" : target.Reason;
        var title = SelectedGame?.DisplayTitle ?? Path.GetFileName(target.RootDir);
        var lines = new List<string>
        {
            $"目标游戏：{title}",
            $"游戏目录：{target.RootDir}",
            $"构建类型：{(target.IsIl2Cpp ? "IL2CPP" : "Mono（或未检测到 GameAssembly.dll）")}",
            "",
            "此操作会修改游戏目录：写入/更新 BepInEx、winhttp.dll（或 version.dll）、XUnity.AutoTranslator 相关文件，",
            "并新建或改写 BepInEx\\config\\AutoTranslatorConfig.ini（Endpoint 指向本机 xunity-serve 后端）。",
            "首次安装且没有本地缓存时会从官方 Release 下载第三方组件；卸载需手动删除写入的文件。",
            "",
            "将执行命令：",
            plan.DisplayCommand
        };
        if (target.IsIl2Cpp && !AllowIl2CppAutoInstall)
        {
            lines.Add("");
            lines.Add("注意：这是 IL2CPP 构建，且「允许自动安装 IL2CPP 修改器」当前关闭；安装命令会被拒绝（退出码 3），不会写入游戏文件。");
        }
        lines.Add("");
        lines.Add("确认继续安装吗？");
        return string.Join("\n", lines);
    }

    /// <summary>取消正在进行的安装（终止子进程树；游戏目录可能留下部分文件）。</summary>
    private void CancelXUnityInstall()
    {
        if (!XUnityInstallBusy) return;
        var cts = _xunityInstallCts;
        if (cts is null) return;
        try
        {
            if (!cts.IsCancellationRequested)
            {
                XUnityInstallStatus = "正在取消 XUnity 安装…";
                cts.Cancel();
            }
        }
        catch (ObjectDisposedException) { /* 安装刚好收尾 */ }
    }

    /// <summary>
    /// 执行安装（GUI 确认之后调用；命令 <see cref="InstallXUnityCommand"/> 也转到此方法）。
    /// 不进消息框：结果通过 <see cref="XUnityInstallStatus"/> / <see cref="XUnityInstallLogTail"/> / <see cref="StatusText"/> 与返回值暴露。
    /// 返回 null 表示被防重入挡下或当前不可安装。
    /// </summary>
    public async Task<XUnityInstallResult?> InstallXUnityAsync(string? hostExeOverride = null)
    {
        if (XUnityInstallBusy) return null;
        var target = ResolveXUnityInstallTarget();
        var plan = BuildXUnityInstallPlan(hostExeOverride);
        if (plan is null)
        {
            XUnityInstallStatus = string.IsNullOrWhiteSpace(target.Reason) ? "当前无法安装 XUnity。" : target.Reason;
            return null;
        }

        using var busyLease = AcquireBusy("安装 XUnity");
        var cts = new CancellationTokenSource();
        _xunityInstallCts = cts;
        _xunityInstallTail.Clear();
        XUnityInstallLogTail = "";
        XUnityInstallBusy = true;
        BusyText = "正在安装 XUnity（BepInEx + XUnity.AutoTranslator）…";
        XUnityInstallStatus = "正在安装 XUnity…";

        var title = SelectedGame?.DisplayTitle ?? Path.GetFileName(target.RootDir);
        Log.Info($"XUnity 安装开始：{title} → {target.RootDir}（{plan.HostLabel}，{(target.IsIl2Cpp ? "IL2CPP" : "Mono/未定")}）");
        Log.Info("XUnity 安装命令：" + plan.CommandLinePreview);
        AppendXUnityInstallLine("[gtbox] 开始安装 XUnity：" + title);
        AppendXUnityInstallLine("[gtbox] " + plan.DisplayCommand);

        Action<string> onLine = line => PostXUnityInstallLine(line);
        XUnityInstallResult result;
        try
        {
            result = await XUnityInstallRunner.RunAsync(plan, onLine, cts.Token).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Log.Error("XUnity 安装异常：" + ex);
            result = XUnityInstallRunner.FromException(ex);
        }
        finally
        {
            if (ReferenceEquals(_xunityInstallCts, cts)) _xunityInstallCts = null;
            try { cts.Dispose(); } catch { }
        }

        // 后台读线程可能还有排队到 UI 线程的尾行更新：以共享尾行缓冲为准再同步一次。
        SyncXUnityInstallTail();
        if (result.Succeeded)
        {
            Log.Info($"XUnity 安装完成：{result.Summary}（游戏：{title}，退出码 0）");
            StatusText = "XUnity 安装完成，请重启游戏";
        }
        else if (result.Cancelled)
        {
            Log.Warn($"XUnity 安装已取消（游戏：{title}）。");
            StatusText = "XUnity 安装已取消";
        }
        else
        {
            Log.Warn($"XUnity 安装未成功（游戏：{title}，退出码 {result.ExitCode}）：{result.Summary}" +
                     (result.StartupError is null ? "" : " · " + result.StartupError));
            if (result.Tail.Length > 0) Log.Info("XUnity 安装输出尾部：" + result.Tail);
            StatusText = result.ExitCode >= 0 ? $"XUnity 安装失败（退出码 {result.ExitCode}）" : "XUnity 安装失败";
        }
        XUnityInstallStatus = result.StatusText;
        XUnityInstallBusy = false;
        return result;
    }

    private void PostXUnityInstallLine(string line)
    {
        var dispatcher = _uiDispatcher ?? System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            try { dispatcher.BeginInvoke(new Action(() => AppendXUnityInstallLine(line))); return; }
            catch { /* 窗口关闭中：仍落到共享尾行缓冲 */ }
        }
        AppendXUnityInstallLine(line);
    }

    private void AppendXUnityInstallLine(string line)
    {
        _xunityInstallTail.Append(line);
        XUnityInstallLogTail = _xunityInstallTail.Text;
    }

    private void SyncXUnityInstallTail()
    {
        var text = _xunityInstallTail.Text;
        if (!string.Equals(XUnityInstallLogTail, text, StringComparison.Ordinal)) XUnityInstallLogTail = text;
    }

    private static XUnityInstallTargetInfo Fail(string reason) => new() { Ok = false, Reason = reason };
}
