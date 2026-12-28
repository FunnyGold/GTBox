using System.Text.Json;
using GTBox.Core.Injection;

namespace GTBox.Core.CommandLine;

/// <summary>
/// G1 通用早期注入 CLI：用自研 EarlyInjector（挂起→入口闸门→远程 LoadLibraryW→放行）注入任意 payload DLL。
/// 仅用于用户授权的单机离线自有程序；不用于联机/竞技/反作弊/DRM 目标。
/// </summary>
public static class EarlyInjectCommand
{
    public static int Run(string[] args)
    {
        var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a is "-h" or "--help") { Usage(); return 0; }
            if (!a.StartsWith("--")) { Console.WriteLine("无法识别的参数：" + a); Usage(); return 2; }
            var raw = a[2..];
            string key, val;
            var eq = raw.IndexOf('=');
            if (eq > 0)
            {
                key = raw[..eq];
                val = raw[(eq + 1)..];
            }
            else
            {
                key = raw;
                val = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
            }
            if (key is not ("exe" or "payload-dll" or "args" or "working-dir" or "timeout" or "json" or "help"))
            {
                Console.WriteLine("未知参数：--" + key);
                Usage();
                return 2;
            }
            opts[key] = val;
        }
        if (opts.ContainsKey("help")) { Usage(); return 0; }
        if (!opts.TryGetValue("exe", out var exe) || string.IsNullOrWhiteSpace(exe) ||
            !opts.TryGetValue("payload-dll", out var payload) || string.IsNullOrWhiteSpace(payload))
        {
            Console.WriteLine("缺少必填参数 --exe 或 --payload-dll。");
            Usage();
            return 2;
        }
        var timeout = 10.0;
        if (opts.TryGetValue("timeout", out var ts) && (!double.TryParse(ts, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out timeout) || timeout < 1 || timeout > 120))
        {
            Console.WriteLine("--timeout 需为 1–120 秒。");
            return 2;
        }

        var result = EarlyInjector.Launch(new EarlyInjectorOptions
        {
            ExecutablePath = exe,
            PayloadDllPath = payload,
            Arguments = opts.TryGetValue("args", out var aargs) ? aargs : null,
            WorkingDirectory = opts.TryGetValue("working-dir", out var wd) ? wd : null,
            InjectionTimeout = TimeSpan.FromSeconds(timeout),
            TerminateOnFailure = true,
            InheritEnvironment = true
        });

        if (opts.ContainsKey("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                success = result.Success,
                stage = result.Stage,
                error = result.Error,
                processId = result.ProcessId,
                targetArch = result.TargetArch,
                payloadDllPath = result.PayloadDllPath,
                moduleBase = result.ModuleBase,
                moduleBaseHex = "0x" + result.ModuleBase.ToString("X"),
                injectionThreadId = result.InjectionThreadId,
                entryGateUsed = result.EntryGateUsed,
                receiptSkipped = result.ReceiptSkipped,
                elapsedMs = result.ElapsedMs
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        else if (result.Success)
        {
            Console.WriteLine($"G1 早期注入成功：PID={result.ProcessId} 架构={result.TargetArch} moduleBase=0x{result.ModuleBase:X} 注入线程={result.InjectionThreadId} 入口闸门={result.EntryGateUsed} 用时={result.ElapsedMs}ms");
            Console.WriteLine("  payload=" + result.PayloadDllPath);
        }
        else
        {
            Console.WriteLine($"G1 早期注入失败：stage={result.Stage} error={result.Error}");
        }
        return result.Success ? 0 : 1;
    }

    private static void Usage()
    {
        Console.WriteLine("用法：gtbox-cli inject-early --exe <目标.exe> --payload-dll <payload.dll> [--args <参数>] [--working-dir <目录>] [--timeout 1..120] [--json]");
        Console.WriteLine("  使用 GTBox 自研 EarlyInjector：CREATE_SUSPENDED→入口闸门→远程 LoadLibraryW→放行入口；只用于单机离线自有程序。");
        Console.WriteLine("  注意：当前为通用 payload 早期注入，尚不含命名管道/HMAC 握手、capabilities/ping/shutdown/detach。");
    }
}
