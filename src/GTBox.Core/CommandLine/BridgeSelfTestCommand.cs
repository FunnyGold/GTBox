using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Core.CommandLine;

/// <summary>
/// G1 合成桥自测（不注入任何游戏、不加载原生DLL）：
/// - bridge-child：由父进程以随机会话键启动，本进程只承载 BridgePipeServer，打印随机管道名，shutdown 后退出；
/// - bridge-selftest：父进程用 OwnedChildProcess(Job) 启动自身 bridge-child，捕获身份，经本机命名管道
///   发 signed ping/capabilities/shutdown 并验证响应 HMAC；不是产品原生桥，只是 G1 合成夹具。
/// </summary>
public static class BridgeSelfTestCommand
{
    internal const string SessionEnv = "GTBOX_BRIDGE_CHILD_SESSION";
    internal const string KeyEnv = "GTBOX_BRIDGE_CHILD_KEY";

    public static int RunChild()
    {
        var sid = Environment.GetEnvironmentVariable(SessionEnv) ?? "";
        var keyHex = Environment.GetEnvironmentVariable(KeyEnv) ?? "";
        // 子进程不应在普通 CLI 帮助外暴露密钥；只在合成夹具使用。
        if (sid.Length < 1 || keyHex.Length != BridgeAbi.TokenKeyBytes * 2) { Console.Error.WriteLine("bridge-child: 缺少/非法会话环境变量"); return 2; }
        byte[] key;
        try { key = Convert.FromHexString(keyHex); } catch { Console.Error.WriteLine("bridge-child: 密钥hex非法"); return 2; }
        BridgeSessionToken token;
        try { token = BridgeSessionToken.FromKey(sid, key); }
        finally { CryptographicOperations.ZeroMemory(key); }
        return RunChildAsync(token).GetAwaiter().GetResult();
    }

    private static async Task<int> RunChildAsync(BridgeSessionToken token)
    {
        await using var server = new BridgePipeServer(token);
        server.Start();
        Console.WriteLine(server.PipeName);
        await Console.Out.FlushAsync();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!server.Gate.ShutdownRequested && DateTime.UtcNow < deadline)
            await Task.Delay(50);
        // 给 HandleConnectionAsync 最后响应写回留一点时间。
        if (server.Gate.ShutdownRequested) await Task.Delay(120);
        return server.Gate.ShutdownRequested ? 0 : 3;
    }

    public static async Task<int> Run(string[] args)
    {
        var results = new List<(string Name, bool Ok, string Detail)>();
        BridgeSessionToken token = BridgeSessionToken.Create();
        var key = token.CopyKey();
        OwnedChildProcess? child = null; BridgePipeClient? client = null;
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Environment.ProcessPath 为空");
            var isCliApphost = Path.GetFileNameWithoutExtension(exe).Equals("gtbox-cli", StringComparison.OrdinalIgnoreCase);
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = isCliApphost ? "bridge-child" : "--cli bridge-child",
                WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            psi.Environment[SessionEnv] = token.SessionId;
            psi.Environment[KeyEnv] = Convert.ToHexString(key);
            CryptographicOperations.ZeroMemory(key);
            var started = OwnedChildProcess.TryStart(psi, out child, out var err);
            results.Add(("合成子进程启动并绑定OwnedJob/身份捕获", started && child is not null && child.Job.IsProcessInJob(child.Process) && child.StillOwned(out _), err));
            if (!started || child is null) return Report(results);
            var childPid = child.Id;
            var lineTask = child.Process.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(lineTask, Task.Delay(5000)) != lineTask)
            {
                results.Add(("子进程打印随机管道名（5s内）", false, "read timeout"));
                return Report(results);
            }
            var pipeName = (await lineTask) ?? "";
            results.Add(("子进程管道名符合 GTBox.Bridge.<session>.<随机>", pipeName.StartsWith("GTBox.Bridge." + token.SessionId + ".") && pipeName.Length > 60, pipeName));
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            client = new BridgePipeClient(pipeName, token, 4000);
            await client.ConnectAsync();
            var ping = BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.Ping, "", now, 1);
            var r1 = await client.SendAsync(ping);
            results.Add(("跨进程命名管道 ping → pong 且响应HMAC通过", r1.Ok && r1.Code == BridgeErrorCodes.Ok && r1.Payload == "pong", r1.Code));
            var caps = BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.Capabilities, "", now, 2);
            var r2 = await client.SendAsync(caps);
            results.Add(("跨进程 capabilities 仅三项白名单且无eval", r2.Ok && r2.Payload.Contains("\"operations\":[\"ping\",\"capabilities\",\"shutdown\"]") && !r2.Payload.Contains("eval"), r2.Payload));
            results.Add(("跨进程子进程身份仍与启动时 OwnedProcessIdentity 匹配", child.StillOwned(out var diag), diag));
            var sd = BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.Shutdown, "", now, 3);
            var r3 = await client.SendAsync(sd);
            results.Add(("跨进程 shutdown 响应签名通过", r3.Ok && r3.Payload == "shutdown", r3.Code));
            await client.DisposeAsync(); client = null;
            var exited = child.Process.WaitForExit(4000);
            results.Add(("shutdown 后合成子进程自行退出且退出码0", exited && child.Process.ExitCode == 0, $"exited={exited} code={(exited ? child.Process.ExitCode : -1)}"));
            await Task.Delay(150);
            results.Add(("子进程退出后 OwnedProcessIdentity 不再匹配", !child.StillOwned(out var d2), d2));
            var childDisposed = true;
            try { child.Dispose(); child = null; } catch { childDisposed = false; }
            results.Add(("OwnedChildProcess Dispose幂等不抛", childDisposed, $"pid={childPid}"));
        }
        catch (Exception ex)
        {
            results.Add(("合成桥自测异常", false, ex.GetType().Name + ": " + ex.Message));
        }
        finally
        {
            try { if (client is not null) await client.DisposeAsync(); } catch { }
            try { child?.Dispose(); } catch { }
            try { CryptographicOperations.ZeroMemory(key); } catch { }
        }
        return Report(results);
    }

    private static int Report(List<(string Name, bool Ok, string Detail)> results)
    {
        foreach (var r in results)
            Console.WriteLine((r.Ok ? "[PASS] " : "[FAIL] ") + r.Name + (string.IsNullOrWhiteSpace(r.Detail) ? "" : " — " + r.Detail));
        var failed = results.Count(r => !r.Ok);
        Console.WriteLine($"合成桥自测：{results.Count - failed}/{results.Count} 通过");
        return failed == 0 && results.Count > 0 ? 0 : 1;
    }
}
