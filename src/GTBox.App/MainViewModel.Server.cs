using System.Diagnostics;
using System.IO;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Translation;
using GTBox.Core.Server;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>设置页：本机翻译服务 + 外部文件页的 Godot pck 工具。</summary>
public partial class MainViewModel
{
    private LocalTranslationServer? _server;

    public int LocalServerPort
    {
        get => Settings.LocalServerPort;
        set
        {
            Settings.LocalServerPort = Math.Clamp(value, 1024, 65535);
            OnPropertyChanged();
            OnPropertyChanged(nameof(LocalServerUrl));
            SaveSettingsDebounced();
        }
    }

    public string LocalServerUrl => $"http://127.0.0.1:{Settings.LocalServerPort}";

    private bool _serverRunning;
    public bool LocalServerRunning
    {
        get => _serverRunning;
        private set
        {
            _serverRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LocalServerButtonText));
            OnPropertyChanged(nameof(LocalServerEndpointHint));
            RefreshServerCommands();
        }
    }

    public string LocalServerButtonText => _serverRunning ? "停止服务" : "启动服务";

    public string LocalServerEndpointHint =>
        $"/translate?text={{0}}   ·   /v1/chat/completions   ·   /health";

    private string _serverStatus = "未启动";
    public string LocalServerStatus
    {
        get => _serverStatus;
        private set { _serverStatus = value; OnPropertyChanged(); }
    }

    public RelayCommand ToggleServerCommand { get; private set; } = null!;
    public RelayCommand OpenServerLogCommand { get; private set; } = null!;

    private void RefreshServerCommands()
    {
        ToggleServerCommand?.RaiseCanExecuteChanged();
    }

    private void InitServerCommands()
    {
        ToggleServerCommand = new RelayCommand(ToggleServer, () => !Busy);
        OpenServerLogCommand = new RelayCommand(() => Ui.OpenFolder(AppPaths.LogsDir));
    }

    public void ToggleServer()
    {
        if (_serverRunning) StopServer();
        else StartServer();
    }

    public void StartServer()
    {
        try
        {
            var glossary = new GlossaryStore();
            glossary.Load();
            var cache = new TranslationCache();
            cache.Load();
            // P1-B：本机服务与界面共用同一个 Settings 实例；服务后台线程累计 usage 后通过回调切回 UI 线程去抖落盘。
            _server = new LocalTranslationServer(Settings.LocalServerPort, Settings, glossary, cache, OnServerUsageChanged);
            var (ok, message) = _server.Start();
            if (!ok)
            {
                _server.Dispose();
                _server = null;
                LocalServerStatus = message;
                Ui.Error(message);
                return;
            }
            LocalServerRunning = true;
            LocalServerStatus = $"运行中 · {LocalServerUrl} · {TranslationProviders.NameOf(Settings.ProviderId)}";
            StatusText = "本机翻译服务已启动：" + LocalServerUrl;
            // H2：本机服务启停影响实时补译宿主会话；通知已打开的内嵌宿主重新安装/释放 H2 桥。
            SyncRealtimeFallbackHostsAfterServerChange();
        }
        catch (Exception ex)
        {
            LocalServerStatus = "启动失败：" + ex.Message;
            Ui.Error("启动失败：" + ex.Message);
        }
    }

    public void StopServer()
    {
        try
        {
            _server?.Stop();
            _server?.Dispose();
            _server = null;
            LocalServerRunning = false;
            LocalServerStatus = "已停止";
            StatusText = "本机翻译服务已停止";
            SyncRealtimeFallbackHostsAfterServerChange();
        }
        catch (Exception ex)
        {
            LocalServerStatus = "停止失败：" + ex.Message;
        }
    }

    /// <summary>P1-B：本机翻译服务的 usage 回调（可能来自后台线程）；只做去抖落盘与统计刷新，失败只记日志。</summary>
    private void OnServerUsageChanged(AppSettings settings)
    {
        try
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is null) { TrySaveSettings("保存本机翻译服务 usage", showDialog: false); return; }
            dispatcher.BeginInvoke(new Action(() =>
            {
                try { SaveSettingsDebounced(); RefreshStats(); }
                catch (Exception ex) { Log.Warn("刷新本机翻译服务 usage 失败：" + ex.Message); }
            }));
        }
        catch (Exception ex) { Log.Warn("本机翻译服务 usage 回调失败：" + ex.Message); }
    }

    // ───────────── Godot pck（在「外部文件」页）─────────────

    private string _pckStatus = "";
    public string PckStatus
    {
        get => _pckStatus;
        private set { _pckStatus = value; OnPropertyChanged(); }
    }

    public AsyncRelayCommand UnpackPckCommand { get; private set; } = null!;
    public AsyncRelayCommand PackPckCommand { get; private set; } = null!;

    private void InitPckCommands()
    {
        UnpackPckCommand = new AsyncRelayCommand(UnpackPckAsync, () => !Busy);
        PackPckCommand = new AsyncRelayCommand(PackPckAsync, () => !Busy);
        BuildGodotOverlayCommand = new AsyncRelayCommand(BuildGodotOverlayAsync, () => !Busy);
        AssessGameCommand = new AsyncRelayCommand(AssessGameAsync, () => !Busy && SelectedGame != null);
        LaunchGodotOverlayCommand = new AsyncRelayCommand(LaunchGodotOverlayAsync, () => !Busy);
        RemoveGodotOverlayCommand = new AsyncRelayCommand(RemoveGodotOverlayAsync, () => !Busy);
    }

    // ───────────── Godot 覆盖包（注入式翻译：不改游戏文件，删掉即卸载）─────────────

    private string _godotGodotOverlayStatus = "";
    public string GodotOverlayStatus
    {
        get => _godotGodotOverlayStatus;
        private set { _godotGodotOverlayStatus = value; OnPropertyChanged(); }
    }

    public AsyncRelayCommand BuildGodotOverlayCommand { get; private set; } = null!;
    public AsyncRelayCommand AssessGameCommand { get; private set; } = null!;
    public AsyncRelayCommand LaunchGodotOverlayCommand { get; private set; } = null!;
    public AsyncRelayCommand RemoveGodotOverlayCommand { get; private set; } = null!;

    /// <summary>让用户挑一个 Godot 游戏的主程序，返回 GameEntry（引擎不对就报错返回 null）。</summary>
    private GameEntry? PickGodotGame()
    {
        var file = Ui.PickFile("游戏主程序|*.exe|所有文件|*.*", "选择 Godot 游戏的主程序（游戏目录里那个 .exe）");
        if (string.IsNullOrEmpty(file)) return null;
        var det = EngineDetector.Detect(file);
        if (!string.Equals(det.EngineId, "godot", StringComparison.OrdinalIgnoreCase))
        {
            Ui.Error($"这个游戏是 {det.EngineName}（{det.EngineId}），覆盖包只适用于 Godot。");
            return null;
        }
        return new GameEntry
        {
            Id = LibraryStore.ComputeId(file),
            ExePath = det.ExePath,
            RootDir = det.RootDir,
            EngineId = "godot",
            EngineName = det.EngineName,
            Title = det.Title
        };
    }

    /// <summary>体检当前游戏：引擎/打包/能力/实测提取条数，只读，不建项目。</summary>
    private async Task AssessGameAsync()
    {
        var game = SelectedGame;
        if (game is null) return;
        using var assessBusy = AcquireBusy("游戏体检");
        BusyText = "正在体检…";
        try
        {
            var report = await Task.Run(() => GTBox.Core.CommandLine.AssessCommand.Probe(game.ExePath, 180));
            var caps = report.Capabilities;
            var lines = new List<string>
            {
                $"引擎：{report.EngineName}（{report.EngineId}，置信度 {report.Confidence}）",
                $"打包：{report.Packaging}",
                $"能力：{(caps.Count == 0 ? "只读/未支持" : string.Join(" · ", caps))}"
            };
            if (report.Cheats.Count > 0) lines.Add("作弊方式：" + string.Join("、", report.Cheats));
            lines.Add(report.Error is null
                ? $"实测提取：{report.Segments:N0} 条 / {report.Files:N0} 个文件（{report.Seconds:F1} 秒）"
                : $"实测提取：失败（{report.Error}）");
            foreach (var n in report.Notes) lines.Add("备注：" + n);
            Ui.Info($"【{report.Title}】\n\n" + string.Join("\n", lines));
            StatusText = report.Error is null
                ? $"体检完成：{report.Title} → {report.Segments:N0} 条（{string.Join("、", caps)}）"
                : $"体检完成（有问题）：{report.Error}";
        }
        catch (Exception ex)
        {
            Ui.Error("体检失败：" + ex.Message);
            StatusText = "体检失败：" + ex.Message;
        }
    }

    private async Task BuildGodotOverlayAsync()
    {
        var game = PickGodotGame();
        if (game is null) return;

        if (!GodotOverlay.SupportsPathOverrides(game))
        {
            Ui.Error("这个游戏的导出构建关闭了“路径覆盖”（导出时禁用了外部资源加载），" +
                "Godot 会拒绝覆盖包启动参数，所以覆盖包用不了。\n\n" +
                "这类游戏请走常规流程：提取 → 翻译 → 回写。");
            return;
        }

        await ProjectSaveQueue.FlushAsync(game.Id);
        var project = await Task.Run(() => ProjectStore.Load(game.Id));
        if (project is null || project.DoneCount == 0)
        {
            Ui.Error("这个游戏还没有译文。先在翻译页提取并翻译，再来生成覆盖包。");
            return;
        }

        var estimate = GodotOverlay.EstimateSize(game) ?? 0;
        var mb = estimate / 1048576.0;
        if (!Ui.Confirm($"覆盖包 = 原游戏数据的完整副本（约 {mb:0} MB），生成后放在游戏目录下，原文件不动。\n\n" +
                        $"项目 {project.Total} 条，已翻译 {project.DoneCount} 条。\n继续生成？"))
            return;

        using var buildOverlayBusy = AcquireBusy("生成 Godot 覆盖包");
        BusyText = "生成 Godot 覆盖包…";
        try
        {
            var progress = new Progress<string>(m => { BusyText = "生成覆盖包：" + m; GodotOverlayStatus = m; });
            var (ok, msg) = await Task.Run(() => GodotOverlay.Build(game, project, progress));
            GodotOverlayStatus = msg;
            StatusText = msg;
            if (ok) Ui.Info(msg); else Ui.Error(msg);
        }
        catch (Exception ex)
        {
            GodotOverlayStatus = "生成失败：" + ex.Message;
            Ui.Error("生成覆盖包失败：" + ex.Message);
        }
    }

    private async Task LaunchGodotOverlayAsync()
    {
        var game = PickGodotGame();
        if (game is null) return;
        var (ok, msg) = await Task.Run(() => GodotOverlay.Launch(game));
        GodotOverlayStatus = msg;
        StatusText = msg;
        if (!ok) Ui.Error(msg);
    }

    private async Task RemoveGodotOverlayAsync()
    {
        var game = PickGodotGame();
        if (game is null) return;
        var (ok, msg) = await Task.Run(() => GodotOverlay.Remove(game));
        GodotOverlayStatus = msg;
        StatusText = msg;
        if (ok) Ui.Info(msg); else Ui.Error(msg);
    }

    private async Task UnpackPckAsync()
    {
        var file = Ui.PickFile("Godot 包|*.pck|所有文件|*.*", "选择 Godot 的 .pck 文件");
        if (string.IsNullOrEmpty(file)) return;
        var dir = Path.Combine(Path.GetDirectoryName(file)!,
            Path.GetFileNameWithoutExtension(file) + "_unpacked");
        if (Directory.Exists(dir))
        {
            if (!Ui.Confirm($"目录已存在，是否覆盖？\n{dir}")) return;
            try { Directory.Delete(dir, true); } catch { }
        }

        using var unpackPckBusy = AcquireBusy("解包 Godot pck");
        BusyText = "解包 Godot pck…";
        try
        {
            var (count, godot, ver) = await Task.Run(() =>
            {
                var pck = GodotPck.Read(file);
                var n = pck.ExtractTo(dir);
                return (n, pck.GodotVersion, pck.FormatVersion);
            });
            PckStatus = $"已解包 {count} 个文件（pck v{ver} · Godot {godot}）→ {dir}";
            StatusText = PckStatus;
            Ui.Info($"解包完成：{count} 个文件\n\n{pck_status_detail(dir)}");
        }
        catch (Exception ex)
        {
            PckStatus = "解包失败：" + ex.Message;
            Ui.Error("解包失败：" + ex.Message);
        }
    }

    private static string pck_status_detail(string dir)
    {
        var po = Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.po", SearchOption.AllDirectories).Count()
            : 0;
        var csv = Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.csv", SearchOption.AllDirectories).Count()
            : 0;
        return $"目录里还有 {po} 个 .po、{csv} 个 .csv，可以用「外部文件」页翻译后再打包。";
    }

    private async Task PackPckAsync()
    {
        var dir = Ui.PickFolder("选择解包出来的目录（或含待打包文件的目录）");
        if (string.IsNullOrEmpty(dir)) return;
        var outPath = Ui.SaveFile("Godot 包|*.pck", Path.GetFileName(dir.TrimEnd('\\', '/')) + ".pck", "保存为 pck");
        if (string.IsNullOrEmpty(outPath)) return;

        using var packPckBusy = AcquireBusy("打包 Godot pck");
        BusyText = "打包 Godot pck…";
        try
        {
            var (count, size) = await Task.Run(() =>
            {
                var pck = GodotPck.FromDirectory(dir);
                var bytes = pck.Build();
                File.WriteAllBytes(outPath, bytes);
                // 回读校验
                var check = GodotPck.Read(outPath);
                if (check.Entries.Count != pck.Entries.Count)
                    throw new InvalidDataException($"回读校验失败：{check.Entries.Count} != {pck.Entries.Count}");
                return (pck.Entries.Count, bytes.Length);
            });
            PckStatus = $"已打包 {count} 个文件（{size:N0} 字节）→ {outPath}";
            StatusText = PckStatus;
            Ui.Info($"打包完成：{count} 个文件，{size:N0} 字节\n\n{outPath}");
        }
        catch (Exception ex)
        {
            PckStatus = "打包失败：" + ex.Message;
            Ui.Error("打包失败：" + ex.Message);
        }
    }
}
