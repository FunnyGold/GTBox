using System.Diagnostics;
using System.IO;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 进程可见性诊断：宿主"检测已在运行的游戏"靠枚举进程，如果枚举被限制（沙箱/权限），
/// 接管就会失效。这个命令把实际情况打出来，便于排查"为什么没接管"。
/// </summary>
public static class ProcScanCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        var target = o.GetValueOrDefault("exe");
        var all = Process.GetProcesses();
        var readable = 0;
        var withWindow = 0;
        var matched = 0;
        foreach (var p in all)
        {
            try
            {
                string? path = null;
                try { path = p.MainModule?.FileName; if (path is not null) readable++; } catch { }
                if (p.MainWindowHandle != IntPtr.Zero) withWindow++;
                if (target is not null && path is not null &&
                    string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                {
                    matched++;
                    Console.WriteLine($"  命中 pid={p.Id} hwnd=0x{p.MainWindowHandle.ToInt64():X} 标题={p.MainWindowTitle}");
                }
            }
            catch { }
        }

        Console.WriteLine($"进程总数：{all.Length}（可读路径 {readable}，有主窗口 {withWindow}）");
        if (target is null)
        {
            Console.WriteLine("用法：procscan [--exe <游戏exe路径>]");
            Console.WriteLine("  不带 --exe 只看总数；带上就查这个 exe 有没有在跑（用来排查『为什么没接管』）。");
            return 0;
        }
        Console.WriteLine($"目标：{target} → 命中 {matched} 个");
        return matched > 0 ? 0 : 3;
    }
}
