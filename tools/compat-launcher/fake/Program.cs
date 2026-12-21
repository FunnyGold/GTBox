using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FakeLauncher;

/// <summary>
/// NativeEmbedSession 的隔离假游戏：可配置为启动器壳（root 退出、同 exe / 子目录 exe 子进程出窗）、
/// 普通引擎（root 自己出窗）、僵尸候选（子进程不出窗）以及快速退出无子进程（单实例重试）。
/// 仅用于 tools/compat-launcher 自动化测试，不参与 GTBox 产品逻辑。
/// </summary>
internal static class Program
{
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static string? Arg(string[] args, string prefix)
        => args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?.Substring(prefix.Length);

    private static void Log(string role)
    {
        try
        {
            var path = Environment.GetEnvironmentVariable("FAKE_LOG");
            if (string.IsNullOrWhiteSpace(path)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} role={role} pid={Environment.ProcessId} args={Environment.CommandLine}{Environment.NewLine}");
        }
        catch { }
    }

    private static Process StartChild(string exe, string extra)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            Arguments = "--child " + extra,
            UseShellExecute = false
        };
        var p = Process.Start(psi)!;
        Log($"root-spawned-child target={exe} childPid={p.Id}");
        return p;
    }

    private static Process StartSpawner(string exe, string extra)
    {
        // 与普通子进程不同：spawner 先以独立角色启动（不带 --child），稍后才拉起真正带窗的子进程。
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            Arguments = extra,
            UseShellExecute = false
        };
        var p = Process.Start(psi)!;
        Log($"root-spawned-spawner target={exe} spawnerPid={p.Id}");
        return p;
    }

    private static void RunWindow(string title)
    {
        var form = new Form
        {
            Text = title,
            Width = 760,
            Height = 560,
            StartPosition = FormStartPosition.CenterScreen,
            BackColor = System.Drawing.Color.FromArgb(30, 42, 66),
            ForeColor = System.Drawing.Color.White
        };
        form.Controls.Add(new Label
        {
            Text = "FAKE GAME WINDOW\n" + title,
            Dock = DockStyle.Fill,
            TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
            Font = new System.Drawing.Font("Segoe UI", 18F)
        });
        Application.Run(form);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        var self = Environment.ProcessPath!;
        var isChild = args.Any(a => a.Equals("--child", StringComparison.OrdinalIgnoreCase));
        if (isChild)
        {
            var role = Arg(args, "--title=") ?? "Fake Launcher Child Window";
            var noWindow = args.Any(a => a.Equals("--no-window", StringComparison.OrdinalIgnoreCase));
            var autoCloseMs = int.TryParse(Arg(args, "--auto-close-ms="), out var ac) ? ac : 0;
            Log("child:" + role + (noWindow ? ":no-window" : ":window"));
            if (int.TryParse(Arg(args, "--delay-ms="), out var delay) && delay > 0) Thread.Sleep(delay);
            if (noWindow)
            {
                // 模拟 HeroPartyMustFall 的真实子进程：活着但没有可见窗口；最多挂 120 秒以免测试异常遗留。
                Thread.Sleep(120000);
                return 0;
            }
            if (autoCloseMs > 0)
            {
                var t = new System.Windows.Forms.Timer { Interval = autoCloseMs };
                // 在 Application.Run 前启动计时器需消息泵；改用 Task 延迟后向启动后的窗体发送关闭。
                _ = Task.Run(async () =>
                {
                    await Task.Delay(autoCloseMs);
                    foreach (var f in Application.OpenForms.Cast<Form>().ToArray())
                    {
                        try { f.BeginInvoke(new Action(f.Close)); } catch { }
                    }
                });
            }
            RunWindow(role);
            return 0;
        }

        if (args.Any(a => a.Equals("--spawner", StringComparison.OrdinalIgnoreCase)))
        {
            // 模拟更晚才真正启动游戏的 shell：先以无窗口同根进程存活一段时间，再拉起子进程并自己退出。
            Log("spawner");
            if (int.TryParse(Arg(args, "--delay-ms="), out var spawnerDelay) && spawnerDelay > 0) Thread.Sleep(spawnerDelay);
            var spawnerExtra = "--title=\"" + (Arg(args, "--title=") ?? "Fake Delayed Child Window") + "\"";
            if (Arg(args, "--auto-close-ms=") is { } sAc) spawnerExtra += " --auto-close-ms=" + sAc;
            StartChild(self, spawnerExtra);
            return 0;
        }

        var mode = Arg(args, "--mode=") ?? "self-window";
        Log("root:" + mode);
        switch (mode)
        {
            case "exit0":
                return 0;
            case "exit1":
                return 7;
            case "self-window":
            {
                if (args.Any(a => a.Equals("--spawn-helper", StringComparison.OrdinalIgnoreCase)))
                    StartChild(self, "--no-window --title=Fake Self Helper");
                RunWindow(Arg(args, "--title=") ?? "Fake Engine Main Window");
                return 0;
            }
            case "handoff":
            {
                var extra = "--title=\"" + (Arg(args, "--child-title=") ?? "Fake Launcher Child Game") + "\"";
                if (Arg(args, "--delay-ms=") is { } d) extra += " --delay-ms=" + d;
                if (Arg(args, "--auto-close-ms=") is { } ac) extra += " --auto-close-ms=" + ac;
                if (args.Any(a => a.Equals("--child-no-window", StringComparison.OrdinalIgnoreCase))) extra += " --no-window";
                var target = self;
                var subdir = Arg(args, "--child-subdir=");
                if (!string.IsNullOrWhiteSpace(subdir))
                {
                    var dir = Path.Combine(Path.GetDirectoryName(self)!, subdir);
                    Directory.CreateDirectory(dir);
                    target = Path.Combine(dir, "FakeLauncher.exe");
                    if (!File.Exists(target))
                    {
                        // apphost 运行还需要同名的 dll / runtimeconfig / deps，整目录输出一起复制到子目录。
                        foreach (var f in Directory.GetFiles(Path.GetDirectoryName(self)!))
                        {
                            try { File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), true); } catch { }
                        }
                    }
                }
                if (Arg(args, "--spawn-outside=") is { } outside)
                {
                    target = outside;
                }
                StartChild(target, extra);
                return 0;
            }
            case "handoff-delayed":
            {
                // 模拟 root 退出后过一会儿才出现游戏进程（与 triage 中 launcher 0.69s exit、子进程随后出窗一致）。
                var delayMs = Arg(args, "--spawner-delay-ms=") ?? "1500";
                var title = Arg(args, "--child-title=") ?? "Fake Delayed Child Game";
                var extra = "--spawner --delay-ms=" + delayMs + " --title=\"" + title + "\"";
                if (Arg(args, "--auto-close-ms=") is { } dac) extra += " --auto-close-ms=" + dac;
                StartSpawner(self, extra);
                return 0;
            }
            default:
                return 2;
        }
    }
}
