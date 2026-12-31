using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GTBox.Core;

namespace GTBox.Core.Engines;

/// <summary>T5-C（Round146）：C# 会话控制面参数。实验 opt-in：调用方必须显式给出 injector/DLL 路径。</summary>
public sealed class GodotNativeRunOptions
{
    public string GameExe { get; init; } = "";
    public string InjectorPath { get; init; } = "";
    public string DllPath { get; init; } = "";
    public string? MapFile { get; init; }
    public string? StateDir { get; init; }
    public string GameArgs { get; init; } = "";
    public int ObserveMs { get; init; } = 8000;
    public int ReadyTimeoutMs { get; init; } = 20000;
    public int StopTimeoutMs { get; init; } = 20000;
}

/// <summary>C# 会话控制面结果（与实验 controller.py 的状态/安全卸载语义对齐，但只做最小闭环）。</summary>
public sealed class GodotNativeRunResult
{
    public bool Ok { get; init; }
    public int ExitCode { get; init; } = 1;
    public string Error { get; init; } = "";
    public string State { get; init; } = "not_started";
    public string Bucket { get; init; } = "";
    public int? Pid { get; init; }
    public bool HooksInstalled { get; init; }
    public string? SkippedReason { get; init; }
    public string? InjectorExitCode { get; init; }
    public bool TargetAlive { get; init; }
    public bool ReportReady { get; init; }
    public string StateDir { get; init; } = "";
    public string ReportJson { get; init; } = "";
}

/// <summary>
/// T5-C（Round146）最小 C# 会话控制面（实验 opt-in）：
/// 校验精确桶 → 启动自研 injector（--suspended-inject / Justan --early-inject）→ 读 receipt.jsonl 等 hooks_installed →
/// 观察 --observe-ms → 写 stop.control 请求安全卸载 → 等 injector 退出 → 读 injection.json 校验
/// module_unloaded/alive_after_unload/unload_worker_clean。不杀目标、不伪造 clean、不自动清理强杀残留。
/// 不嵌入二进制；只有显式 --run 且显式给出 injector/DLL 才可用。
/// </summary>
public static class GodotNativeSession
{
    private static readonly string[] SummaryKeys =
    {
        "target_pid", "module_base", "ring_produced_captured", "ring_consumed_captured",
        "ring_produced_applied", "ring_consumed_applied", "ring_dropped_full",
        "map_reload_attempts", "map_reload_success", "alive_after_observe",
        "unload_worker_clean", "module_unloaded", "alive_after_unload"
    };

    /// <summary>Round229/232：启动前完整校验 map 文件；缺失、不可读、空表、非法 UTF-8、控制字符（含 NUL/TAB/孤立 CR）、
    /// 缺分隔/嵌套 =>、空 from/to、# mapping key、重复 key、超 64 条、from>127B/to>255B 均返回问题描述。
    /// native 侧空表会启动目标、NUL 会被 c_str() 截断成另一条映射，因此必须在创建 state/启动 injector 前 fail-closed。</summary>
    public static string? StartupMapFileProblem(string path)
    {
        if (!File.Exists(path)) return "map file not found";
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length > 256 * 1024) return "map file too large";
            var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            var text = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n') continue;
                    return "map file contains control character";
                }
                if (c != '\n' && (c < 0x20 || c == 0x7f)) return "map file contains control character";
            }
            var normalized = text.Replace("\r\n", "\n");
            var lines = normalized.Split('\n');
            var exactWhitespace = lines.Length > 0 && (lines[0] == "# gtbox-map-exact=1" || lines[0] == "# gtbox-map-exact=2");
            var escapeWhitespace = lines.Length > 0 && lines[0] == "# gtbox-map-exact=2";
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var mappings = 0;
            foreach (var raw in lines)
            {
                var line = exactWhitespace ? raw : raw.Trim(' ');
                if (line.Length == 0) continue;
                if (line[0] == '#')
                {
                    if (line.Contains("=>", StringComparison.Ordinal)) return "map key starts with #";
                    continue;
                }
                var at = line.IndexOf("=>", StringComparison.Ordinal);
                if (at < 0) return "map line missing =>";
                if (line.IndexOf("=>", at + 2, StringComparison.Ordinal) >= 0) return "map line contains nested =>";
                var from = exactWhitespace ? line.Substring(0, at) : line.Substring(0, at).Trim(' ');
                var to = exactWhitespace ? line.Substring(at + 2) : line.Substring(at + 2).Trim(' ');
                if (escapeWhitespace)
                {
                    if (!TryUnescapeMapField(from, out var decodedFrom) || !TryUnescapeMapField(to, out var decodedTo))
                        return "map line has invalid escape";
                    from = decodedFrom;
                    to = decodedTo;
                }
                if (from.Length == 0 || to.Length == 0) return "map line has empty from or to";
                if (from[0] == '#') return "map key starts with #";
                if (Encoding.UTF8.GetByteCount(from) > 127) return "map from too long";
                if (Encoding.UTF8.GetByteCount(to) > 255) return "map to too long";
                if (mappings >= 64) return "map has more than 64 entries";
                if (!seen.Add(from)) return "duplicate map key";
                mappings++;
            }
            return mappings == 0 ? "map file is empty or has no mappings" : null;
        }
        catch (Exception ex)
        {
            return "map file unreadable: " + ex.Message;
        }
    }

    private static bool TryUnescapeMapField(string s, out string value)
    {
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c != '\\') { sb.Append(c); continue; }
            if (++i >= s.Length) { value = ""; return false; }
            var e = s[i];
            if (e == '\\') sb.Append('\\');
            else if (e == 'n') sb.Append('\n');
            else if (e == 'r') sb.Append('\r');
            else { value = ""; return false; }
        }
        value = sb.ToString();
        return true;
    }

    public static GodotNativeRunResult Run(GodotNativeRunOptions o, Action<string>? log = null, Action<int>? onReady = null)
    {
        void L(string s) { try { log?.Invoke(s); } catch { } }
        var check = GodotNativeBuckets.Check(o.GameExe);
        if (!check.Matches)
        {
            var code = check.KnownBucket ? 2 : 3;
            var msg = string.IsNullOrEmpty(check.Error) ? (check.KnownBucket ? "已知桶但头部/入口字节不匹配" : "未知版本桶（fail-closed）") : check.Error;
            L("桶校验失败：" + msg + "；不会注入/加载 DLL。");
            return new GodotNativeRunResult { ExitCode = code, Error = msg, State = "failed", Bucket = check.KnownBucket ? check.BucketId : "unknown" };
        }
        if (!File.Exists(o.InjectorPath) || !File.Exists(o.DllPath))
        {
            L("缺少实验 injector/DLL（需要显式 --injector 与 --dll；本命令不嵌入/不自动下载二进制）。");
            return new GodotNativeRunResult { ExitCode = 2, Error = "injector or dll missing", State = "failed", Bucket = check.BucketId };
        }
        if (!string.IsNullOrWhiteSpace(o.MapFile))
        {
            var mapProblem = StartupMapFileProblem(o.MapFile);
            if (mapProblem is not null)
            {
                L("映射文件不可用：" + mapProblem + "：" + o.MapFile);
                return new GodotNativeRunResult { ExitCode = 2, Error = mapProblem, State = "failed", Bucket = check.BucketId };
            }
        }
        string stateDir;
        try
        {
            if (!string.IsNullOrWhiteSpace(o.StateDir)) stateDir = Path.GetFullPath(o.StateDir);
            else stateDir = Path.Combine(AppPaths.DataDir, "tmp", "godotnative-" + Guid.NewGuid().ToString("N")[..8]);
            if (Directory.Exists(stateDir) && Directory.EnumerateFileSystemEntries(stateDir).Any())
            {
                L("state_dir 必须为空或不存在（不复用旧会话目录）：" + stateDir);
                return new GodotNativeRunResult { ExitCode = 2, Error = "state_dir not fresh", State = "failed", Bucket = check.BucketId };
            }
            Directory.CreateDirectory(stateDir);
        }
        catch (Exception ex)
        {
            L("创建 state_dir 失败：" + ex.Message);
            return new GodotNativeRunResult { ExitCode = 2, Error = ex.Message, State = "failed", Bucket = check.BucketId };
        }
        var receipt = Path.Combine(stateDir, "receipt.jsonl");
        var capture = Path.Combine(stateDir, "capture.jsonl");
        var report = Path.Combine(stateDir, "injection.json");
        var control = Path.Combine(stateDir, "stop.control");
        var outLog = Path.Combine(stateDir, "injector.out.log");
        var errLog = Path.Combine(stateDir, "injector.err.log");
        foreach (var f in new[] { receipt, capture, report, control })
        {
            if (File.Exists(f))
            {
                L("state_dir 已含 " + Path.GetFileName(f) + "；请用新的空目录");
                return new GodotNativeRunResult { ExitCode = 2, Error = "state_dir already contains session files", State = "failed", Bucket = check.BucketId, StateDir = stateDir };
            }
        }
        var bucket = GodotNativeBuckets.All.First(b => b.Id == check.BucketId);
        var psi = new ProcessStartInfo
        {
            FileName = o.InjectorPath, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(o.GameExe)) ?? Environment.CurrentDirectory,
            StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
        };
        void Add(string a) => psi.ArgumentList.Add(a);
        Add("--exe"); Add(o.GameExe);
        Add("--dll"); Add(o.DllPath);
        Add("--receipt"); Add(receipt);
        Add("--capture"); Add(capture);
        Add("--report"); Add(report);
        Add("--observe-ms"); Add(Math.Max(1, o.ObserveMs).ToString());
        Add(bucket.NeedsEarlyInject ? "--early-inject" : "--suspended-inject");
        Add("--graceful-unload");
        Add("--control-file"); Add(control);
        if (!string.IsNullOrWhiteSpace(o.MapFile)) { Add("--map-file"); Add(o.MapFile); }
        if (!string.IsNullOrWhiteSpace(o.GameArgs)) { Add("--args"); Add(o.GameArgs); }

        Process? proc = null;
        StreamWriter? wOut = null, wErr = null;
        try
        {
            wOut = new StreamWriter(outLog, false, new UTF8Encoding(false)) { AutoFlush = true };
            wErr = new StreamWriter(errLog, false, new UTF8Encoding(false)) { AutoFlush = true };
            proc = new Process { StartInfo = psi };
            proc.OutputDataReceived += (_, e) => { if (e.Data is not null) { try { wOut.WriteLine(e.Data); } catch { } } };
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) { try { wErr.WriteLine(e.Data); } catch { } } };
            if (!proc.Start()) return Fail(stateDir, check.BucketId, "injector 启动失败（Process.Start=false）", 2, L);
            proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
            try { proc.StandardInput.Close(); } catch { }
            L($"已启动 injector pid={proc.Id}（{bucket.Id}，{(bucket.NeedsEarlyInject ? "early-inject" : "suspended-inject")}）；state_dir={stateDir}");
            var sw = Stopwatch.StartNew();
            string? readyBucket = null; string? skipped = null; int? pid = null;
            while (sw.ElapsedMilliseconds < Math.Max(1000, o.ReadyTimeoutMs))
            {
                foreach (var ev in ReadJsonl(receipt))
                {
                    var name = GetString(ev, "event");
                    if (name == "hooks_installed")
                    {
                        readyBucket = GetString(ev, "bucket"); pid = GetInt(ev, "pid") ?? pid;
                        if (string.Equals(readyBucket, check.BucketId, StringComparison.Ordinal)) break;
                    }
                    else if (name == "hooks_skipped") { skipped = GetString(ev, "reason") ?? "skipped"; }
                }
                if (readyBucket == check.BucketId) break;
                if (skipped is not null) break;
                if (proc.HasExited) break;
                Thread.Sleep(50);
            }
            if (readyBucket != check.BucketId)
            {
                var err = skipped is not null ? "hooks_skipped: " + skipped
                    : proc.HasExited ? $"injector 在就绪前退出（rc={SafeExit(proc)}）：{Tail(errLog)}"
                    : $"bridge 在 {o.ReadyTimeoutMs}ms 内未就绪：{Tail(errLog)}";
                SignalStop(control, proc);
                return Fail(stateDir, check.BucketId, err, 1, L, pid, proc);
            }
            var health = Health(receipt, report, proc, check.BucketId, stateDir, pid);
            L($"state={health.State} bucket={health.Bucket} pid={health.Pid} hooks_installed={health.HooksInstalled} target_alive={health.TargetAlive} report_ready={health.ReportReady}");
            onReady?.Invoke(proc.Id);
            Thread.Sleep(Math.Max(0, o.ObserveMs));
            // 请求安全卸载（stop.control），绝不在观察结束前杀 injector/目标。
            if (!proc.HasExited)
            {
                try { File.WriteAllText(control, "stop\n", new UTF8Encoding(false)); } catch (Exception ex) { L("写 stop.control 失败：" + ex.Message); }
                if (!proc.WaitForExit(Math.Max(1000, o.StopTimeoutMs)))
                {
                    return Fail(stateDir, check.BucketId, $"安全卸载超时（{o.StopTimeoutMs}ms）；injector pid={proc.Id} 仍在运行，未杀目标/未伪造 clean", 1, L, pid, proc);
                }
            }
            var exitCode = SafeExit(proc);
            L($"injector 已退出 rc={exitCode}");
            var reportJson = File.Exists(report) ? ReadTextShared(report) : "";
            if (string.IsNullOrWhiteSpace(reportJson))
                return Fail(stateDir, check.BucketId, $"injector 退出（rc={exitCode}）但没有 report：{Tail(errLog)}", 1, L, pid, proc);
            var okReport = ReportHealthy(reportJson);
            if (exitCode != "0" || !okReport)
                return Fail(stateDir, check.BucketId, $"injector 报告失败或不安全卸载（rc={exitCode}）：{Tail(errLog)}", 1, L, pid, proc, reportJson);
            L("卸载校验：module_unloaded=True alive_after_unload=True unload_worker_clean=True");
            return new GodotNativeRunResult
            {
                Ok = true, ExitCode = 0, State = "stopped_clean", Bucket = check.BucketId, Pid = pid,
                HooksInstalled = true, InjectorExitCode = exitCode.ToString(), TargetAlive = true,
                ReportReady = true, StateDir = stateDir, ReportJson = reportJson
            };
        }
        catch (Exception ex)
        {
            return Fail(stateDir, check.BucketId, ex.GetType().Name + ": " + ex.Message, 1, L, null, proc);
        }
        finally
        {
            try { wOut?.Dispose(); } catch { }
            try { wErr?.Dispose(); } catch { }
            try { proc?.Dispose(); } catch { }
        }
    }

    /// <summary>从 report JSON 取摘要字段（供 CLI 打印/后续结构化）；找不到返回 null。</summary>
    public static string? ReportField(string reportJson, string key)
    {
        try
        {
            using var doc = JsonDocument.Parse(reportJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!doc.RootElement.TryGetProperty(key, out var v)) return null;
            return v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null => null,
                _ => v.GetRawText()
            };
        }
        catch { return null; }
    }

    public static IReadOnlyList<string> ReportSummaryKeys => SummaryKeys;

    private static bool ReportHealthy(string reportJson)
    {
        return ReportField(reportJson, "module_unloaded") == "true"
               && ReportField(reportJson, "alive_after_unload") == "true"
               && ReportField(reportJson, "unload_worker_clean") == "true";
    }

    private static GodotNativeRunResult Health(string receipt, string report, Process proc, string bucket, string stateDir, int? pid)
    {
        string? installedBucket = null; string? skipped = null;
        var events = ReadJsonl(receipt);
        for (var i = events.Count - 1; i >= 0; i--)
        {
            var name = GetString(events[i], "event");
            if (installedBucket is null && name == "hooks_installed") { installedBucket = GetString(events[i], "bucket"); pid ??= GetInt(events[i], "pid"); }
            if (skipped is null && name == "hooks_skipped") skipped = GetString(events[i], "reason") ?? "skipped";
        }
        var reportReady = File.Exists(report);
        string state;
        if (proc.HasExited) state = "stopped";
        else if (installedBucket is not null) state = "running";
        else if (skipped is not null) state = "degraded";
        else state = "starting";
        return new GodotNativeRunResult
        {
            Ok = true, ExitCode = 0, State = state, Bucket = installedBucket ?? bucket, Pid = pid,
            HooksInstalled = installedBucket is not null, SkippedReason = skipped, TargetAlive = !proc.HasExited,
            ReportReady = reportReady, StateDir = stateDir
        };
    }

    private static void SignalStop(string control, Process proc)
    {
        try { if (!proc.HasExited) File.WriteAllText(control, "stop\n", new UTF8Encoding(false)); } catch { }
        try { if (!proc.HasExited) proc.WaitForExit(5000); } catch { }
    }

    private static GodotNativeRunResult Fail(string stateDir, string bucket, string error, int code, Action<string> log, int? pid = null, Process? proc = null, string reportJson = "")
    {
        log("失败：" + error);
        return new GodotNativeRunResult
        {
            Ok = false, ExitCode = code, Error = error, State = "failed", Bucket = bucket, Pid = pid,
            TargetAlive = proc is not null && !SafeHasExited(proc), StateDir = stateDir, ReportJson = reportJson
        };
    }

    private static bool SafeHasExited(Process p) { try { return p.HasExited; } catch { return true; } }
    private static string? SafeExit(Process p) { try { return p.HasExited ? p.ExitCode.ToString() : null; } catch { return null; } }

    private static List<JsonElement> ReadJsonl(string path)
    {
        var rows = new List<JsonElement>();
        if (!File.Exists(path)) return rows;
        string text;
        try { text = ReadTextShared(path); } catch { return rows; }
        foreach (var line in text.Split('\n'))
        {
            var t = line.Trim();
            if (t.Length == 0) continue;
            try
            {
                using var doc = JsonDocument.Parse(t);
                if (doc.RootElement.ValueKind == JsonValueKind.Object) rows.Add(doc.RootElement.Clone());
            }
            catch { /* 撕裂的最后一行忽略，下一轮再读 */ }
        }
        return rows;
    }

    private static string ReadTextShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    private static string Tail(string path)
    {
        try
        {
            var t = ReadTextShared(path);
            return t.Length <= 500 ? t.Trim() : t[^500..].Trim();
        }
        catch { return ""; }
    }

    private static string? GetString(JsonElement e, string key)
    {
        try { return e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null; } catch { return null; }
    }

    private static int? GetInt(JsonElement e, string key)
    {
        try { return e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null; } catch { return null; }
    }
}
