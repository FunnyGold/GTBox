using System.Diagnostics;
using System.IO;
using GTBox.Core;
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
            _server = new LocalTranslationServer(Settings.LocalServerPort, Settings, glossary, cache);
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
        }
        catch (Exception ex)
        {
            LocalServerStatus = "停止失败：" + ex.Message;
        }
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

        Busy = true; BusyText = "解包 Godot pck…";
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
        finally { Busy = false; BusyText = ""; }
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

        Busy = true; BusyText = "打包 Godot pck…";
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
        finally { Busy = false; BusyText = ""; }
    }
}
