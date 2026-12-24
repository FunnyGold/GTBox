using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

public sealed record ElectronPageTarget(string TargetId, string Url, string WsUrl);
public sealed record ElectronAttachCandidate(int Pid, int Port, string Title, DateTime? StartedAt, string CommandLine)
{
    public ElectronPageTarget? Page { get; init; }
}

public sealed class ElectronDiscoveryResult
{
    public int SameExeCount { get; set; }
    public int UnsafeAddressCount { get; set; }
    public int InvalidPortZeroCount { get; set; }
    public List<ElectronAttachCandidate> Candidates { get; } = new();
}

public enum ElectronAttachUnavailable { None, UnsafeAddress, InvalidPort, NoPort, NoProcess }

public sealed record ElectronRowsDiagnostics(int SameExeCount, int UnsafeAddressCount, int InvalidPortZeroCount, int CandidateCount);

/// <summary>
/// Round53：显式附加已运行 Electron 的纯解析/校验 + 一次隐藏 CIM 只读发现（不扫描端口、不启动、不杀）。
/// </summary>
public static class ElectronAttachDiscovery
{
    public const int DefaultDebugPort = 9222;
    private const string Switch = "--remote-debugging-port";

    /// <summary>解析命令行中的 --remote-debugging-port=NNNN 或 --remote-debugging-port NNNN；只 1..65535，=0 不支持；多次出现以最后一次为准。</summary>
    public static int? ParseRemoteDebuggingPort(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return null;
        var tokens = Tokenize(commandLine);
        int? result = null;
        var seen = false;
        for (var i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i].Trim();
            if (t.Equals(Switch, StringComparison.OrdinalIgnoreCase))
            {
                seen = true;
                if (i + 1 < tokens.Count && !tokens[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    result = TryPort(tokens[i + 1]);
                    i++;
                }
                else result = null;
            }
            else if (t.StartsWith(Switch + "=", StringComparison.OrdinalIgnoreCase))
            {
                seen = true;
                result = TryPort(t[(Switch.Length + 1)..]);
            }
        }
        return seen ? result : null;
    }

    private static int? TryPort(string? raw)
    {
        var s = (raw ?? "").Trim().Trim('"', '\'');
        if (s.Length == 0) return null;
        if (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var p)) return null;
        return p is >= 1 and <= 65535 ? p : null;
    }

    private static List<string> Tokenize(string commandLine)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;
        foreach (var ch in commandLine)
        {
            if (ch == '"') { inQuotes = !inQuotes; continue; }
            if (char.IsWhiteSpace(ch) && !inQuotes)
            {
                if (sb.Length > 0) { list.Add(sb.ToString()); sb.Clear(); }
            }
            else sb.Append(ch);
        }
        if (sb.Length > 0) list.Add(sb.ToString());
        return list;
    }

    /// <summary>Chromium 子进程（renderer/gpu/utility 等）带 --type=，不是可附加的 Electron 主进程。</summary>
    public static bool IsChromiumChildProcess(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        var tokens = Tokenize(commandLine);
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Equals("--type", StringComparison.OrdinalIgnoreCase) && i + 1 < tokens.Count) return true;
            if (tokens[i].StartsWith("--type=", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>--remote-debugging-address 显式指定非 loopback（如 0.0.0.0）时拒绝候选，不连接远程调试地址。</summary>
    public static bool HasUnsafeDebugAddress(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        var tokens = Tokenize(commandLine);
        for (var i = 0; i < tokens.Count; i++)
        {
            string? value = null;
            var t = tokens[i];
            if (t.StartsWith("--remote-debugging-address=", StringComparison.OrdinalIgnoreCase))
                value = t[("--remote-debugging-address=".Length)..];
            else if (t.Equals("--remote-debugging-address", StringComparison.OrdinalIgnoreCase) && i + 1 < tokens.Count)
                value = tokens[i + 1];
            if (value is not null)
            {
                value = value.Trim().Trim('"', '\'');
                if (value.Length > 0 && !IsLoopbackHost(value)) return true;
            }
        }
        return false;
    }

    /// <summary>命令行是否含 --remote-debugging-port（含=0/非法/无值），用于把不可附加原因与“完全无端口”区分。</summary>
    public static bool HasRemoteDebuggingPortSwitch(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        foreach (var raw in Tokenize(commandLine))
        {
            var t = raw.Trim();
            if (t.Equals(Switch, StringComparison.OrdinalIgnoreCase) || t.StartsWith(Switch + "=", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>纯统计同 exe 主进程的诊断计数（unsafe地址 / 无效或0端口 / 普通无端口），与发现过滤口径保持一致。</summary>
    public static ElectronRowsDiagnostics AnalyzeRows(string gameExePath, IEnumerable<(int Pid, string? ExePath, string? CommandLine)> processes)
    {
        int same = 0, unsafeCount = 0, invalidPort = 0, candidates = 0;
        string target;
        try { target = Path.GetFullPath(gameExePath); } catch { return new ElectronRowsDiagnostics(0, 0, 0, 0); }
        foreach (var row in processes)
        {
            if (row.Pid <= 0 || string.IsNullOrWhiteSpace(row.ExePath)) continue;
            string full;
            try { full = Path.GetFullPath(row.ExePath); } catch { continue; }
            if (!string.Equals(full, target, StringComparison.OrdinalIgnoreCase)) continue;
            if (IsChromiumChildProcess(row.CommandLine)) continue;
            same++;
            if (HasUnsafeDebugAddress(row.CommandLine)) { unsafeCount++; continue; }
            var port = ParseRemoteDebuggingPort(row.CommandLine);
            if (port is null)
            {
                if (HasRemoteDebuggingPortSwitch(row.CommandLine)) invalidPort++;
                continue;
            }
            candidates++;
        }
        return new ElectronRowsDiagnostics(same, unsafeCount, invalidPort, candidates);
    }

    /// <summary>纯选择不可附加原因：unsafe地址 &gt; 0/无效端口 &gt; 同exe无端口 &gt; 未检测到（有可连接候选则 None）。</summary>
    public static ElectronAttachUnavailable DiagnoseUnavailable(int candidateCount, int sameExeCount, int unsafeAddressCount, int invalidPortZeroCount)
    {
        if (candidateCount > 0) return ElectronAttachUnavailable.None;
        if (unsafeAddressCount > 0) return ElectronAttachUnavailable.UnsafeAddress;
        if (invalidPortZeroCount > 0) return ElectronAttachUnavailable.InvalidPort;
        if (sameExeCount > 0) return ElectronAttachUnavailable.NoPort;
        return ElectronAttachUnavailable.NoProcess;
    }

    /// <summary>纯筛选：同 exe 全路径、非 Chromium 子进程、命令行显式带有效 --remote-debugging-port。</summary>
    public static List<(int Pid, int Port, string CommandLine)> FilterSameExeWithPort(string gameExePath,
        IEnumerable<(int Pid, string? ExePath, string? CommandLine)> processes)
    {
        var result = new List<(int, int, string)>();
        string target;
        try { target = Path.GetFullPath(gameExePath); } catch { return result; }
        foreach (var row in processes)
        {
            if (row.Pid <= 0 || string.IsNullOrWhiteSpace(row.ExePath)) continue;
            string full;
            try { full = Path.GetFullPath(row.ExePath); } catch { continue; }
            if (!string.Equals(full, target, StringComparison.OrdinalIgnoreCase)) continue;
            if (IsChromiumChildProcess(row.CommandLine)) continue;
            if (HasUnsafeDebugAddress(row.CommandLine)) continue;
            var port = ParseRemoteDebuggingPort(row.CommandLine);
            if (port is null) continue;
            result.Add((row.Pid, port.Value, row.CommandLine ?? ""));
        }
        return result;
    }

    public static bool IsLoopbackHost(string? host)
        => string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
           || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
           || string.Equals(host, "::1", StringComparison.OrdinalIgnoreCase);

    /// <summary>目标校验：ws 必须 ws://loopback:{port}/...；page 必须是游戏目录下 file 或 loopback http(s)，排除 devtools/about 等。</summary>
    public static bool IsValidAttachTarget(string gameRoot, int port, string? pageUrl, string? wsUrl, out string reason)
    {
        reason = "";
        if (port < 1 || port > 65535) { reason = "调试端口无效"; return false; }
        if (!Uri.TryCreate(wsUrl, UriKind.Absolute, out var ws) || ws.Scheme != "ws")
        { reason = "调试 WebSocket 无效或非 ws://"; return false; }
        if (!IsLoopbackHost(ws.Host) || ws.Port != port)
        { reason = "调试 WebSocket 必须为本地 loopback 且端口一致"; return false; }
        if (string.IsNullOrWhiteSpace(pageUrl) || !Uri.TryCreate(pageUrl, UriKind.Absolute, out var page))
        { reason = "目标页面 URL 无效"; return false; }
        if (page.Scheme.Equals("file", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(gameRoot)) { reason = "游戏目录为空，无法校验 file 页面"; return false; }
            string full, root;
            try
            {
                full = Path.GetFullPath(page.LocalPath);
                root = Path.GetFullPath(gameRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            }
            catch { reason = "目标页面路径无法解析"; return false; }
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            { reason = "目标 file 页面不属于该游戏目录"; return false; }
            return true;
        }
        // Electron 应用可注册自定义打包协议（如 Sunmeadow Ranch 的 app://game/game.html）：页面由该本地 Electron 进程 app.asar 提供；
        // ws 已强制 loopback:port，因此接受 app:// 作为 Electron 内部应用页，不接受任意远程/未知协议。
        if (page.Scheme.Equals("app", StringComparison.OrdinalIgnoreCase))
            return true;
        if (page.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) || page.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            if (!IsLoopbackHost(page.Host)) { reason = "目标页面不是本地 loopback"; return false; }
            return true;
        }
        reason = "目标页面协议不受支持（需游戏 file 页面或本地 http）";
        return false;
    }

    /// <summary>确认前只读探测页面（GET /json/list，短超时 1.2s，不建 CDP、不注入），只返回通过 IsValidAttachTarget 的页面。</summary>
    public static async Task<List<ElectronPageTarget>> ProbePagesAsync(int port, string gameRoot, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var list = new List<ElectronPageTarget>();
        if (port < 1 || port > 65535) return list;
        try
        {
            using var http = new HttpClient { Timeout = timeout ?? TimeSpan.FromMilliseconds(1200) };
            var json = await http.GetStringAsync($"http://127.0.0.1:{port}/json/list", ct);
            if (JsonNode.Parse(json) is not JsonArray arr) return list;
            foreach (var t in arr)
            {
                if (t?["type"]?.GetValue<string>() != "page") continue;
                var id = t["id"]?.GetValue<string>() ?? "";
                var url = t["url"]?.GetValue<string>() ?? "";
                var ws = t["webSocketDebuggerUrl"]?.GetValue<string>() ?? "";
                if (string.IsNullOrWhiteSpace(ws)) continue;
                if (!IsValidAttachTarget(gameRoot, port, url, ws, out _)) continue;
                if (list.Any(p => p.TargetId == id && p.WsUrl == ws)) continue;
                list.Add(new ElectronPageTarget(id, url, ws));
            }
        }
        catch { }
        return list;
    }

    /// <summary>一次隐藏 CIM 只读发现同 exe 运行中 Electron（4s 超时；失败安全返回空；不执行目标内容，不探测额外端口）。</summary>
    public static async Task<ElectronDiscoveryResult> DiscoverAsync(GameEntry game)
    {
        var result = new ElectronDiscoveryResult();
        try
        {
            if (string.IsNullOrWhiteSpace(game.ExePath)) return result;
            var exe = Path.GetFullPath(game.ExePath);
            var script = "$ErrorActionPreference='Stop'; $t=$env:GTBOX_ATTACH_EXE; " +
                         "$r=@(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object { $_.ExecutablePath -and ($_.ExecutablePath -ieq $t) } | " +
                         "ForEach-Object { [pscustomobject]@{ pid=[int]$_.ProcessId; cmd=[string]$_.CommandLine; created=if($_.CreationDate){ $_.CreationDate.ToUniversalTime().ToString('o') } else { '' } } }); " +
                         "ConvertTo-Json -InputObject @($r) -Compress -Depth 3";
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"",
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.EnvironmentVariables["GTBOX_ATTACH_EXE"] = exe;
            using var p = Process.Start(psi);
            if (p is null) return result;
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            var exited = await Task.Run(() => p.WaitForExit(4000));
            if (!exited) { try { p.Kill(true); } catch { } return result; }
            var stdout = await outTask;
            await errTask;
            if (string.IsNullOrWhiteSpace(stdout)) return result;
            var text = stdout.Trim();
            var start = text.IndexOf('[');
            if (start < 0) return result;
            if (JsonNode.Parse(text[start..]) is not JsonArray arr) return result;
            var rows = new List<(int Pid, string? ExePath, string? CommandLine, string? Created)>();
            foreach (var row in arr)
            {
                if (row is null) continue;
                int pid = 0; try { pid = row["pid"]?.GetValue<int>() ?? 0; } catch { }
                var cmd = row["cmd"]?.GetValue<string>() ?? "";
                var created = row["created"]?.GetValue<string>() ?? "";
                if (pid > 0) rows.Add((pid, exe, cmd, created));
            }
            var byPid = rows.ToDictionary(r => r.Pid, r => r);
            var diag = AnalyzeRows(exe, rows.Select(r => (r.Pid, (string?)r.ExePath, r.CommandLine)));
            result.SameExeCount = diag.SameExeCount;
            result.UnsafeAddressCount = diag.UnsafeAddressCount;
            result.InvalidPortZeroCount = diag.InvalidPortZeroCount;
            foreach (var r in rows)
            {
                if (IsChromiumChildProcess(r.CommandLine)) continue;
                if (HasUnsafeDebugAddress(r.CommandLine)) continue;
                var port = ParseRemoteDebuggingPort(r.CommandLine);
                if (port is null) continue;
                var title = "";
                DateTime? started = null;
                if (DateTime.TryParse(r.Created, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt)) started = dt.ToLocalTime();
                try
                {
                    var proc = Process.GetProcessById(r.Pid);
                    try { proc.Refresh(); title = proc.MainWindowTitle ?? ""; } catch { }
                    if (!proc.HasExited && string.IsNullOrWhiteSpace(title)) title = "(等待主窗口/标题)";
                }
                catch { title = "(无法读取窗口标题)"; }
                result.Candidates.Add(new ElectronAttachCandidate(r.Pid, port.Value, title, started, r.CommandLine));
            }
            result.Candidates.Sort((a, b) => a.Pid.CompareTo(b.Pid));
            for (var i = 0; i < result.Candidates.Count; i++)
            {
                var pages = await ProbePagesAsync(result.Candidates[i].Port, game.RootDir ?? "");
                result.Candidates[i] = result.Candidates[i] with { Page = pages.FirstOrDefault() };
            }
        }
        catch { /* 发现失败安全返回空，不改动任何进程 */ }
        return result;
    }
}
