using System.Text.Json;
using GTBox.Core.Injection;

namespace GTBox.Core.CommandLine;

/// <summary>
/// G1 会话编排 CLI（Round97）：自动建立 token/命名管道会话，注入 bootstrap 并等待 HMAC 握手；
/// 失败/超时回滚（必要时终止目标），可选等待目标退出（自测目标通过 shutdown 事件优雅退出）。
/// 仅用于单机离线自有程序；不用于联机/竞技/反作弊/DRM 目标。
/// </summary>
public static class InjectG1Command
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
            if (eq > 0) { key = raw[..eq]; val = raw[(eq + 1)..]; }
            else
            {
                key = raw;
                val = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
            }
            if (key is not ("exe" or "args" or "working-dir" or "bootstrap-dll" or "timeout" or "wait-exit" or "bridge" or "bridge-args" or "json" or "help"))
            {
                Console.WriteLine("未知参数：--" + key); Usage(); return 2;
            }
            opts[key] = val;
        }
        if (opts.ContainsKey("help")) { Usage(); return 0; }
        if (!opts.TryGetValue("exe", out var exe) || string.IsNullOrWhiteSpace(exe))
        {
            Console.WriteLine("缺少 --exe 参数。"); Usage(); return 2;
        }
        var timeoutSec = 10;
        if (opts.TryGetValue("timeout", out var timeoutRaw))
        {
            if (!int.TryParse(timeoutRaw, out timeoutSec) || timeoutSec < 1 || timeoutSec > 120)
            {
                Console.WriteLine("--timeout 必须是 1..120 之间的整数秒。"); return 2;
            }
        }
        opts.TryGetValue("args", out var targetArgs);
        if (targetArgs == "true" && !args.Contains("--args")) targetArgs = null;
        opts.TryGetValue("working-dir", out var workDir);
        opts.TryGetValue("bootstrap-dll", out var bootstrap);
        var waitExit = opts.TryGetValue("wait-exit", out var waitRaw) && waitRaw.Equals("true", StringComparison.OrdinalIgnoreCase);
        var bridge = opts.TryGetValue("bridge", out var bridgeRaw) && bridgeRaw.Equals("true", StringComparison.OrdinalIgnoreCase);
        opts.TryGetValue("bridge-args", out var bridgeArgs);
        var json = opts.TryGetValue("json", out var jsonRaw) && jsonRaw.Equals("true", StringComparison.OrdinalIgnoreCase);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var result = G1Session.Launch(new G1SessionOptions
        {
            ExecutablePath = exe,
            Arguments = targetArgs,
            WorkingDirectory = workDir,
            BootstrapDllPath = bootstrap,
            InjectionTimeout = TimeSpan.FromSeconds(timeoutSec),
            HandshakeTimeout = TimeSpan.FromSeconds(timeoutSec),
            ExitTimeout = TimeSpan.FromSeconds(Math.Min(timeoutSec, 10)),
            WaitForTargetExit = waitExit,
            TerminateOnFailure = true,
            GracefulShutdownEvent = true,
            EnableBridgeCommand = bridge,
            BridgeCommandArgs = string.IsNullOrEmpty(bridgeArgs) ? "gtbox-g1" : bridgeArgs,
        });
        sw.Stop();

        if (json)
        {
            var payload = new
            {
                success = result.Success,
                stage = result.Stage,
                error = result.Error,
                processId = result.ProcessId,
                targetArch = result.TargetArch,
                sessionId = result.SessionId,
                bootstrapDllPath = result.BootstrapDllPath,
                moduleBase = result.ModuleBase,
                moduleBaseHex = "0x" + result.ModuleBase.ToString("X"),
                injectionThreadId = result.InjectionThreadId,
                entryGateUsed = result.EntryGateUsed,
                injectionElapsedMs = result.InjectionElapsedMs,
                handshake = result.Handshake is null ? null : new
                {
                    stage = result.Handshake.Stage,
                    ping = result.Handshake.PingOk,
                    capabilities = result.Handshake.CapabilitiesOk,
                    command = result.Handshake.CommandOk,
                    commandSkipped = result.Handshake.CommandSkipped,
                    commandPayload = result.Handshake.CommandPayload,
                    shutdown = result.Handshake.ShutdownOk,
                    capabilitiesBytes = result.Handshake.CapabilitiesBytes,
                    capabilitiesPayload = result.Handshake.CapabilitiesPayload,
                    stopEventSignaled = result.Handshake.StopEventSignaled,
                    nativeElapsedMs = result.Handshake.NativeElapsedMs,
                    error = result.Handshake.Error,
                    failedOperation = result.Handshake.FailedOperation,
                },
                audit = result.Audit.Select(a => new
                {
                    operation = a.Operation,
                    ok = a.Ok,
                    code = a.Code,
                    sequence = a.Sequence,
                    payloadChars = a.PayloadChars,
                }),
                shutdownRequested = result.ShutdownRequested,
                processIdentity = result.ProcessIdentity is null ? null : new
                {
                    pid = result.ProcessIdentity.ProcessId,
                    creationFileTimeUtc = result.ProcessIdentity.CreationFileTimeUtc,
                    imagePath = result.ProcessIdentity.ImagePath,
                    sessionId = result.ProcessIdentity.SessionId,
                },
                targetExited = result.TargetExited,
                targetExitCode = result.TargetExitCode,
                rolledBack = result.RolledBack,
                rollbackDetail = result.RollbackDetail,
                elapsedMs = sw.ElapsedMilliseconds,
            };
            Console.WriteLine(JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            var hs = result.Handshake;
            Console.WriteLine(
                $"success={result.Success} stage={result.Stage} error={result.Error} pid={result.ProcessId} arch={result.TargetArch} " +
                $"bootstrap={result.BootstrapDllPath} moduleBase=0x{result.ModuleBase:X} injectionThreadId={result.InjectionThreadId} " +
                $"entryGateUsed={result.EntryGateUsed} handshake={(hs?.Stage ?? "-")} ping={(hs?.PingOk ?? false)} " +
                $"capabilities={(hs?.CapabilitiesOk ?? false)} command={(hs?.CommandOk ?? false)} shutdown={(hs?.ShutdownOk ?? false)} " +
                $"stopEventSignaled={(hs?.StopEventSignaled ?? false)} auditOk={result.Audit.Count(a => a.Ok)} auditFailed={result.Audit.Count(a => !a.Ok)} " +
                $"shutdownRequested={result.ShutdownRequested} targetExited={result.TargetExited} targetExitCode={result.TargetExitCode?.ToString() ?? "-"} " +
                $"rolledBack={result.RolledBack} elapsedMs={sw.ElapsedMilliseconds}");
            foreach (var a in result.Audit)
                Console.WriteLine($"  audit seq={a.Sequence} op={a.Operation} ok={a.Ok} code={a.Code} payloadChars={a.PayloadChars}");
            if (result.ProcessIdentity is { } id)
                Console.WriteLine($"  identity pid={id.ProcessId} creationFileTimeUtc={id.CreationFileTimeUtc} imagePath={id.ImagePath} sessionId={id.SessionId}");
            if (result.Handshake is { } h && !string.IsNullOrEmpty(h.Error))
                Console.WriteLine($"  handshakeError={h.Stage}: {h.Error} (failedOperation={h.FailedOperation})");
            if (!string.IsNullOrEmpty(result.RollbackDetail))
                Console.WriteLine($"  rollbackDetail={result.RollbackDetail}");
        }
        return result.Success ? 0 : 1;
    }

    private static void Usage()
    {
        Console.WriteLine("用法：gtbox-cli inject-g1 --exe <目标.exe> [--args <参数>] [--working-dir <目录>] [--bootstrap-dll <bootstrap.dll>] [--timeout 1..120] [--wait-exit] [--bridge] [--bridge-args <参数>] [--json]");
        Console.WriteLine("  G1 会话编排：自动创建 token/命名管道会话→EarlyInjector 注入→等待 HMAC ping/capabilities/shutdown→失败/超时回滚。");
        Console.WriteLine("  --wait-exit：等待目标退出（自测目标由 shutdown 事件优雅退出；真实游戏通常不要加）。");
        Console.WriteLine("  --bridge：握手时追加真实桥命令 command(g1.echo)（seq3）→返回 echo:<args>，再 shutdown（seq4）；默认关闭保持旧 3 步。");
        Console.WriteLine("  --bootstrap-dll：可选，默认使用程序目录 g1\\{x64,x86}\\gtbox_g1_bootstrap.dll。");
        Console.WriteLine("  仅用于单机离线自有程序；不用于联机/竞技/反作弊/DRM 目标。");
    }
}
