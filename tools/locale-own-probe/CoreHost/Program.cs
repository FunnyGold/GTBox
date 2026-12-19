using System.Text;
using System.Text.Json;
using GTBox.Core.Launching;

namespace GTBox.Tools.LocaleCoreHost;

/// <summary>
/// GTBox 自研日区启动的隔离测试宿主（不依赖 GTBox App、不构建 App）。
/// 用法：
///   LocaleCoreHost inspect &lt;exe&gt;
///   LocaleCoreHost run --hooks &lt;dir&gt; --receipt-dir &lt;dir&gt; --workdir &lt;dir&gt; [--timeout 15] [--json out.json] [--allow-partial] [--keep-on-failure] -- &lt;target.exe&gt; [args...]
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length >= 2 && args[0] == "inspect")
        {
            var a = OwnLocaleLauncher.DetectTargetArchitecture(Path.GetFullPath(args[1]), out var d);
            Console.WriteLine($"arch={a} detail={d}");
            return 0;
        }
        if (args.Length < 2 || args[0] != "run")
        {
            Console.Error.WriteLine("用法: LocaleCoreHost run --hooks <dir> --receipt-dir <dir> --workdir <dir> [--timeout 15] [--json out.json] -- <target.exe> [args...]");
            return 2;
        }

        string? hooks = null, receiptDir = null, workdir = null, jsonOut = null, logPath = null;
        double timeout = 15;
        bool allowPartial = false, keepOnFailure = false, sync = false;
        string? skipHooks = null;
        int i = 1;
        for (; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "--") { i++; break; }
            if (i + 1 >= args.Length) { Console.Error.WriteLine("参数缺少值: " + a); return 2; }
            switch (a)
            {
                case "--hooks": hooks = args[++i]; break;
                case "--receipt-dir": receiptDir = args[++i]; break;
                case "--workdir": workdir = args[++i]; break;
                case "--json": jsonOut = args[++i]; break;
                case "--log": logPath = args[++i]; break;
                case "--sync": sync = true; break;
                case "--skip": skipHooks = args[++i]; break;
                case "--timeout": timeout = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
                case "--allow-partial": allowPartial = true; break;
                case "--keep-on-failure": keepOnFailure = true; break;
                default: Console.Error.WriteLine("未知参数: " + a); return 2;
            }
        }
        if (i >= args.Length) { Console.Error.WriteLine("缺少目标 exe"); return 2; }
        var target = args[i];
        var targetArgs = args.Skip(i + 1).ToArray();

        string? argLine = targetArgs.Length == 0 ? null : string.Join(" ", targetArgs.Select(QuoteWinArg));
        var opts = new OwnLocaleLaunchOptions
        {
            ExecutablePath = target,
            Arguments = argLine,
            WorkingDirectory = workdir,
            HookDirectory = hooks,
            ReceiptDirectory = receiptDir,
            ReceiptTimeout = TimeSpan.FromSeconds(timeout),
            RequireAllHooks = !allowPartial,
            TerminateOnFailure = !keepOnFailure,
            EnvironmentOverrides = new Dictionary<string, string>
            {
                ["GTBOX_OWN_LOCALE_LOG"] = logPath ?? "",
                ["GTBOX_OWN_LOCALE_SYNC"] = sync ? "1" : "",
                ["GTBOX_OWN_LOCALE_SKIP"] = skipHooks ?? "",
            },
        };
        var r = OwnLocaleLauncher.Launch(opts);
        var json = JsonSerializer.Serialize(r, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        if (jsonOut is not null) File.WriteAllText(jsonOut, json, new UTF8Encoding(false));
        Console.WriteLine("=== RESULT ===");
        Console.WriteLine($"success={r.Success} stage={r.Stage} pid={r.ProcessId} arch={r.TargetArch} hookCount={r.Receipt?.HookCount}");
        if (r.Error is not null) Console.WriteLine("error=" + r.Error);
        if (r.Receipt is not null)
        {
            Console.WriteLine($"getAcp={r.Receipt.GetInt32("getAcp")} getOemCp={r.Receipt.GetInt32("getOemCp")} LCID=0x{r.Receipt.GetInt32("getUserDefaultLCID") ?? 0:x4} tzBias={r.Receipt.GetInt32("tzBias")}");
            Console.WriteLine("hookFailures=" + string.Join(" | ", r.Receipt.HookFailures));
        }
        return r.Success ? 0 : 1;
    }

    /// <summary>按 Windows 命令行规则为单个参数加引号（仅测试宿主使用）。</summary>
    private static string QuoteWinArg(string a)
    {
        if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
        var sb = new StringBuilder();
        sb.Append('"');
        int bs = 0;
        foreach (var c in a)
        {
            if (c == '\\') { bs++; continue; }
            if (c == '"') { sb.Append('\\', bs * 2 + 1); sb.Append('"'); bs = 0; continue; }
            sb.Append('\\', bs); bs = 0; sb.Append(c);
        }
        sb.Append('\\', bs * 2);
        sb.Append('"');
        return sb.ToString();
    }
}
