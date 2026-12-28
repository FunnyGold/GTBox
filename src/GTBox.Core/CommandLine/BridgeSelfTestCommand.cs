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
    internal const string AuditEnv = "GTBOX_BRIDGE_AUDIT_PATH";
    internal const string RulesEnv = "GTBOX_BRIDGE_CHILD_RULES";

    private static BridgeCommandRules SyntheticRules() => BridgeCommandRules.Create(new[]
    {
        new BridgeCommandRule { Name = "get_status", Enabled = true, MaxArgsChars = 64, Description = "synthetic status" },
    });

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
        var auditPath = Environment.GetEnvironmentVariable(AuditEnv);
        Action<BridgeAuditRecord>? auditSink = string.IsNullOrWhiteSpace(auditPath)
            ? null
            : record => BridgeAuditLog.TryAppend(auditPath, record);
        BridgeCommandRules rules;
        var rulesPath = Environment.GetEnvironmentVariable(RulesEnv);
        if (!string.IsNullOrWhiteSpace(rulesPath))
        {
            if (!BridgeCommandRules.TryLoadFile(rulesPath, out var loadedRules, out var rulesError) || loadedRules is null)
            {
                Console.Error.WriteLine("bridge-child: 规则文件无效：" + rulesError);
                return 4;
            }
            rules = loadedRules;
        }
        else
        {
            rules = SyntheticRules();
        }
        var gate = new BridgeSessionGate(token,
            captureTextHandler: _ => BridgeOperationResult.Success(BridgeTextProtocol.EncodeCaptureResponse(new BridgeTextCaptureResponse
            {
                Events = new[]
                {
                    new BridgeTextEvent
                    {
                        ObjectId = "label:/root/Title", Text = "合成文本 title", Kind = "label", Generation = 1, Sequence = 7,
                    },
                },
                Truncated = false,
            })),
            applyTextHandler: req => BridgeOperationResult.Success("{\"applied\":true,\"generation\":" + req.Generation + "}"),
            commandHandler: req => req.Name == "get_status"
                ? BridgeOperationResult.Success("{\"status\":\"ok\",\"generation\":1}")
                : BridgeOperationResult.Failure(BridgeErrorCodes.Forbidden),
            commandRules: rules,
            auditSink: auditSink);
        await using var server = new BridgePipeServer(token, gate);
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
            var auditPath = Path.Combine(AppPaths.DataDir, "logs", "bridge-selftest-audit-" + token.SessionId + ".jsonl");
            try { if (File.Exists(auditPath)) File.Delete(auditPath); } catch { }
            psi.Environment[AuditEnv] = auditPath;
            var rulesPath = Path.Combine(AppPaths.DataDir, "logs", "bridge-selftest-rules-" + token.SessionId + ".json");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(rulesPath)!);
                if (File.Exists(rulesPath)) File.Delete(rulesPath);
                File.WriteAllText(rulesPath, BridgeCommandRules.ToJson(SyntheticRules()), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                results.Add(("写入合成规则文件失败", false, ex.GetType().Name + ": " + ex.Message));
                return Report(results);
            }
            psi.Environment[RulesEnv] = rulesPath;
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
            results.Add(("跨进程 capabilities 仅六项白名单且无eval", r2.Ok && r2.Payload.Contains("\"operations\":[\"ping\",\"capabilities\",\"shutdown\",\"capture_text\",\"apply_text\",\"command\"]") && !r2.Payload.Contains("eval"), r2.Payload));
            results.Add(("跨进程子进程身份仍与启动时 OwnedProcessIdentity 匹配", child.StillOwned(out var diag), diag));
            var rCapture = await client.SendAsync(BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.CaptureText, "{\"max_events\":4}", now, 3));
            var captureParsed = BridgeTextProtocol.TryParseCaptureResponse(rCapture.Payload, out var captureResp, out var captureCode);
            results.Add(("跨进程 capture_text 返回签名的合成文本事件", rCapture.Ok && captureParsed && captureResp!.Events.Length == 1 &&
                captureResp.Events[0].ObjectId == "label:/root/Title" && captureResp.Events[0].Text == "合成文本 title" && captureResp.Events[0].Kind == "label",
                rCapture.Code + "/" + captureCode));
            var applyPayload = BridgeTextProtocol.EncodeApplyRequest(new BridgeTextApplyRequest { ObjectId = "label:/root/Title", Text = "译文", Generation = 1 });
            var rApply = await client.SendAsync(BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.ApplyText, applyPayload, now, 4));
            results.Add(("跨进程 apply_text 返回 applied=true", rApply.Ok && rApply.Payload.Contains("\"applied\":true") && rApply.Payload.Contains("\"generation\":1"), rApply.Payload));
            var rApplyBad = await client.SendAsync(BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.ApplyText, "{\"object_id\":\"\",\"text\":\"x\"}", now, 5));
            results.Add(("跨进程 apply_text 空 object_id 被 malformed_payload 拒绝", !rApplyBad.Ok && rApplyBad.Code == BridgeErrorCodes.MalformedPayload, rApplyBad.Code));
            var cmdPayload = BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "get_status" });
            var rCmd = await client.SendAsync(BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.Command, cmdPayload, now, 6));
            results.Add(("跨进程 command 规则文件加载 get_status 成功", rCmd.Ok && rCmd.Payload.Contains("\"status\":\"ok\""), rCmd.Payload));
            var badCmdPayload = BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "set_time_scale" });
            var rCmdBad = await client.SendAsync(BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.Command, badCmdPayload, now, 7));
            results.Add(("跨进程 command 规则外 set_time_scale 被 forbidden 拒绝", !rCmdBad.Ok && rCmdBad.Code == BridgeErrorCodes.Forbidden, rCmdBad.Code));
            var rCmdMalformed = await client.SendAsync(BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.Command, "{\"name\":\"Bad Name\"}", now, 8));
            results.Add(("跨进程 command 非法 name 被 malformed_payload 拒绝", !rCmdMalformed.Ok && rCmdMalformed.Code == BridgeErrorCodes.MalformedPayload, rCmdMalformed.Code));
            var sd = BridgeRequestAuth.Sign(token, token.SessionId, BridgeNonce.Create(), BridgeOperations.Shutdown, "", now, 9);
            var r3 = await client.SendAsync(sd);
            results.Add(("跨进程 shutdown 响应签名通过", r3.Ok && r3.Payload == "shutdown", r3.Code));
            await client.DisposeAsync(); client = null;
            var exited = child.Process.WaitForExit(4000);
            results.Add(("shutdown 后合成子进程自行退出且退出码0", exited && child.Process.ExitCode == 0, $"exited={exited} code={(exited ? child.Process.ExitCode : -1)}"));
            await Task.Delay(150);
            results.Add(("子进程退出后 OwnedProcessIdentity 不再匹配", !child.StillOwned(out var d2), d2));
            var auditRows = BridgeAuditLog.ReadAll(auditPath);
            var auditOps = auditRows.Select(r => r.Operation).ToList();
            var auditCodes = auditRows.Select(r => r.Code).ToList();
            var auditText = File.Exists(auditPath) ? File.ReadAllText(auditPath, Encoding.UTF8) : "";
            var auditOk = auditRows.Count == 9 &&
                          new[] { "ping", "capabilities", "capture_text", "apply_text", "command", "shutdown" }.All(auditOps.Contains) &&
                          auditCodes.Contains(BridgeErrorCodes.MalformedPayload) && auditCodes.Contains(BridgeErrorCodes.Forbidden) &&
                          auditRows.Any(r => r.PayloadChars > 0) &&
                          !auditText.Contains("合成文本") && !auditText.Contains("译文") && !auditText.Contains("set_time_scale") &&
                          !auditText.Contains(token.SessionId);
            results.Add(("跨进程审计JSONL：9次操作记录、含forbidden/malformed_payload、无payload文本/密钥", auditOk,
                $"count={auditRows.Count} ops={string.Join(',', auditOps)}"));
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
