using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 一次 XUnity 安装的计划（只描述要执行什么，不产生任何副作用）。
/// GUI 的确认框可用 <see cref="CommandLinePreview"/> 展示即将运行的命令。
/// </summary>
public sealed class XUnityInstallPlan
{
    /// <summary>要启动的宿主程序（GTBox.exe / gtbox-cli.exe / dotnet）；进程内回退时为空。</summary>
    public string Executable { get; init; } = "";
    /// <summary>true = 找不到可靠自身 exe，走进程内 <see cref="Cli.Run"/> 回退（无法中途取消）。</summary>
    public bool InProcess { get; init; }
    /// <summary>传给宿主的完整参数（含 --cli xunity --install ...；gtbox-cli 宿主不含 --cli）。</summary>
    public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();
    public string GameRoot { get; init; } = "";
    public int Port { get; init; }
    public bool IsIl2Cpp { get; init; }
    public string? Font { get; init; }
    public string? TmpFont { get; init; }
    public bool Il2CppAuto { get; init; }

    public string HostLabel => InProcess ? "GTBox（进程内回退）" : Path.GetFileName(Executable);

    /// <summary>可直接展示给用户的完整命令行（带引号转义）。</summary>
    public string CommandLinePreview => InProcess
        ? "GTBox.exe " + XUnityInstallRunner.QuoteCommandLine(Arguments)
        : XUnityInstallRunner.QuoteArgument(Executable) + " " + XUnityInstallRunner.QuoteCommandLine(Arguments);

    /// <summary>确认框里用的短命令（只显示 exe 文件名）。</summary>
    public string DisplayCommand => (InProcess ? "GTBox.exe" : HostLabel) + " " + XUnityInstallRunner.QuoteCommandLine(Arguments);
}

/// <summary>把子进程输出压成有界尾行的环形缓冲：最多 200 行、UTF-8 最多 8KB（8192 字节）。</summary>
public sealed class XUnityOutputTail
{
    public const int MaxLines = 200;
    public const int MaxBytes = 8 * 1024;

    private readonly object _sync = new();
    private readonly List<string> _lines = new();
    private long _bytes; // 每行 UTF-8 字节 + 1（保守计入换行符）
    private string _text = "";

    public void Clear()
    {
        lock (_sync) { _lines.Clear(); _bytes = 0; _text = ""; }
    }

    /// <summary>追加一行；超出上限时从最旧的行开始丢弃，单行超长则只保留尾部（前缀省略号）。</summary>
    public void Append(string? rawLine)
    {
        if (rawLine is null) return;
        var line = rawLine.TrimEnd('\r', '\n');
        lock (_sync)
        {
            var b = Encoding.UTF8.GetByteCount(line);
            if (b + 1 > MaxBytes)
            {
                line = TailByUtf8Bytes(line, MaxBytes - 1);
                b = Encoding.UTF8.GetByteCount(line);
            }
            while (_lines.Count > 0 && (_lines.Count >= MaxLines || _bytes + b + 1 > MaxBytes))
            {
                _bytes -= Encoding.UTF8.GetByteCount(_lines[0]) + 1;
                _lines.RemoveAt(0);
            }
            _lines.Add(line);
            _bytes += b + 1;
            _text = string.Join("\n", _lines);
        }
    }

    public void AppendRange(IEnumerable<string>? lines)
    {
        if (lines is null) return;
        foreach (var l in lines) Append(l);
    }

    public string Text { get { lock (_sync) return _text; } }
    public int LineCount { get { lock (_sync) return _lines.Count; } }
    public int ByteCount { get { lock (_sync) return Encoding.UTF8.GetByteCount(_text); } }

    private static string TailByUtf8Bytes(string s, int limit)
    {
        if (limit <= 0) return "";
        if (Encoding.UTF8.GetByteCount(s) <= limit) return s;
        const string ellipsis = "…";
        var budget = limit - Encoding.UTF8.GetByteCount(ellipsis);
        if (budget <= 0) return "";
        var i = s.Length;
        var used = 0;
        while (i > 0)
        {
            var step = i >= 2 && char.IsLowSurrogate(s[i - 1]) && char.IsHighSurrogate(s[i - 2]) ? 2 : 1;
            var cb = Encoding.UTF8.GetByteCount(s.AsSpan(i - step, step));
            if (used + cb > budget) break;
            used += cb;
            i -= step;
        }
        return ellipsis + s[i..];
    }
}

/// <summary>一次安装执行的结果 + 可直接展示的状态/错误摘要。</summary>
public sealed class XUnityInstallResult
{
    public int ExitCode { get; init; } = -1;
    public bool Cancelled { get; init; }
    public string? StartupError { get; init; }
    public bool InProcess { get; init; }
    /// <summary>输出尾行（stdout+stderr，≤200 行 / ≤8KB）。</summary>
    public string Tail { get; init; } = "";
    /// <summary>一行式结论。</summary>
    public string Summary { get; init; } = "";
    /// <summary>失败/取消时的错误摘要（含输出尾部）；成功时为空。</summary>
    public string ErrorSummary { get; init; } = "";
    public string StatusText => string.IsNullOrEmpty(ErrorSummary) ? Summary : ErrorSummary;
    public bool Succeeded => !Cancelled && StartupError is null && ExitCode == 0;
}

/// <summary>
/// XUnity GUI 安装的执行内核：构建真实 CLI 参数、以独立子进程运行并重定向 stdout/stderr（避免 Console.SetOut 全局竞态）、
/// 合并有界输出尾行、支持取消（杀进程树）与结果摘要。仅依赖 Core，便于脱离 WPF 隔离测试。
/// </summary>
public static class XUnityInstallRunner
{
    public const string SelfExeEnvVar = "GTBOX_XUNITY_SELF_EXE";
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly SemaphoreSlim InProcessGate = new(1, 1);

    /// <summary>
    /// 构建传给 <c>XUnityCommand.Run</c> 的参数（"xunity" 之后的完整列表）。
    /// 关闭 IL2CPP 自动安装时显式传 <c>--no-il2cpp-auto</c>：即使子进程 CLI 自己的设置文件与 GUI 不一致，也以 GUI 当前设置为准。
    /// </summary>
    public static IReadOnlyList<string> BuildCliArguments(string gameRoot, int port, string? font, string? tmpFont, bool il2cppAuto, string verb = "--install")
    {
        if (string.IsNullOrWhiteSpace(gameRoot)) throw new ArgumentException("游戏目录不能为空。", nameof(gameRoot));
        var verbText = string.IsNullOrWhiteSpace(verb) ? "--install" : verb.Trim();
        var a = new List<string>
        {
            "xunity", verbText, "--game", gameRoot, "--port", port.ToString(CultureInfo.InvariantCulture)
        };
        if (!string.IsNullOrWhiteSpace(font)) { a.Add("--font"); a.Add(font.Trim()); }
        if (!string.IsNullOrWhiteSpace(tmpFont)) { a.Add("--tmp-font"); a.Add(tmpFont.Trim()); }
        a.Add(il2cppAuto ? "--il2cpp-auto" : "--no-il2cpp-auto");
        return a;
    }

    /// <summary>在 PATH 无关的前提下定位可再次启动的 GTBox 宿主；找不到返回 null（调用方走进程内回退）。</summary>
    public static (string Exe, IReadOnlyList<string> Prefix)? ResolveSelfHost(string? hostExeOverride = null)
    {
        var forced = string.IsNullOrWhiteSpace(hostExeOverride) ? Environment.GetEnvironmentVariable(SelfExeEnvVar) : hostExeOverride;
        if (!string.IsNullOrWhiteSpace(forced))
        {
            try
            {
                var full = Path.GetFullPath(forced!);
                if (File.Exists(full) && HostFor(full) is { } forcedHost) return forcedHost;
            }
            catch { }
        }

        var proc = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(proc))
        {
            try
            {
                var full = Path.GetFullPath(proc!);
                var name = Path.GetFileNameWithoutExtension(full);
                if (name.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                {
                    var entry = Assembly.GetEntryAssembly()?.Location;
                    if (!string.IsNullOrEmpty(entry) && File.Exists(entry) && HostFor(entry!) is { } dotnetHost)
                        return (full, dotnetHost.Prefix);
                }
                else if (HostFor(full) is { } selfHost)
                {
                    return selfHost;
                }
            }
            catch { }
        }

        // 宿主进程名不可识别（自测宿主/脚本等）或单文件开发场景：只在程序目录找同产品名 exe，不猜测其它 exe。
        var dirs = new List<string>();
        try { dirs.Add(AppContext.BaseDirectory); } catch { }
        try { dirs.Add(AppPaths.AppDir); } catch { }
        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var name in new[] { "gtbox-cli.exe", "GTBox.exe" })
            {
                try
                {
                    var candidate = Path.Combine(dir, name);
                    if (File.Exists(candidate) && HostFor(candidate) is { } found) return found;
                }
                catch { }
            }
        }
        return null;
    }

    private static (string Exe, IReadOnlyList<string> Prefix)? HostFor(string exePath)
    {
        var fileName = Path.GetFileName(exePath);
        if (string.IsNullOrEmpty(fileName)) return null;
        var product = fileName.Split('.')[0];
        if (product.Equals("gtbox-cli", StringComparison.OrdinalIgnoreCase))
            return (exePath, Array.Empty<string>());
        if (product.Equals("gtbox", StringComparison.OrdinalIgnoreCase))
            return (exePath, new[] { "--cli" });
        return null;
    }

    /// <summary>构建一次安装计划：优先自身 GTBox.exe --cli ...，其次同目录 gtbox-cli.exe；都不可用时计划为进程内回退。</summary>
    public static XUnityInstallPlan BuildPlan(string gameRoot, int port, string? font, string? tmpFont, bool il2cppAuto,
        bool isIl2Cpp = false, string? hostExeOverride = null, string verb = "--install")
    {
        var cli = BuildCliArguments(gameRoot, port, font, tmpFont, il2cppAuto, verb);
        var host = ResolveSelfHost(hostExeOverride);
        if (host is null)
        {
            return new XUnityInstallPlan
            {
                Executable = "", InProcess = true,
                Arguments = new[] { "--cli" }.Concat(cli).ToArray(),
                GameRoot = gameRoot, Port = port, IsIl2Cpp = isIl2Cpp,
                Font = font, TmpFont = tmpFont, Il2CppAuto = il2cppAuto
            };
        }
        var args = new List<string>(host.Value.Prefix);
        args.AddRange(cli);
        return new XUnityInstallPlan
        {
            Executable = host.Value.Exe, InProcess = false, Arguments = args,
            GameRoot = gameRoot, Port = port, IsIl2Cpp = isIl2Cpp,
            Font = font, TmpFont = tmpFont, Il2CppAuto = il2cppAuto
        };
    }

    public static string QuoteArgument(string? s)
    {
        s ??= "";
        if (s.Length == 0) return "\"\"";
        return s.Any(c => char.IsWhiteSpace(c) || c == '"') ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;
    }

    public static string QuoteCommandLine(IEnumerable<string> args) => string.Join(" ", args.Select(QuoteArgument));

    /// <summary>执行安装计划。不抛异常：启动失败、非零退出、取消都折算成 <see cref="XUnityInstallResult"/>。</summary>
    public static async Task<XUnityInstallResult> RunAsync(XUnityInstallPlan plan, Action<string>? onLine = null,
        CancellationToken cancellationToken = default)
    {
        if (plan.InProcess) return await RunInProcessAsync(plan, onLine, cancellationToken).ConfigureAwait(false);
        return await RunProcessAsync(plan, onLine, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<XUnityInstallResult> RunProcessAsync(XUnityInstallPlan plan, Action<string>? onLine, CancellationToken ct)
    {
        var tail = new XUnityOutputTail();
        var gate = new object();
        void Emit(string line)
        {
            lock (gate) tail.Append(line);
            try { onLine?.Invoke(line); } catch { /* UI 回调失败不影响安装 */ }
        }

        if (ct.IsCancellationRequested) return BuildResult(-1, cancelled: true, tail: tail.Text, inProcess: false);
        if (string.IsNullOrWhiteSpace(plan.Executable) || !File.Exists(plan.Executable))
            return BuildResult(-1, startupError: "找不到安装宿主程序：" + plan.Executable, tail: tail.Text, inProcess: false);

        var psi = new ProcessStartInfo
        {
            FileName = plan.Executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
            WorkingDirectory = Directory.Exists(plan.GameRoot) ? plan.GameRoot : Environment.CurrentDirectory
        };
        foreach (var arg in plan.Arguments) psi.ArgumentList.Add(arg);

        using var proc = new Process { StartInfo = psi };
        try
        {
            if (!proc.Start())
                return BuildResult(-1, startupError: "安装进程未能启动：" + plan.Executable, tail: tail.Text, inProcess: false);
        }
        catch (Exception ex)
        {
            return BuildResult(-1, startupError: ex.GetType().Name + "：" + ex.Message, tail: tail.Text, inProcess: false);
        }

        var readOut = Task.Run(async () =>
        {
            try { while (await proc.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line) Emit(line); }
            catch { /* 进程被取消时管道关闭 */ }
        });
        var readErr = Task.Run(async () =>
        {
            try { while (await proc.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line) Emit(line); }
            catch { }
        });

        using var registration = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
        });

        try { await proc.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) { return BuildResult(-1, startupError: ex.GetType().Name + "：" + ex.Message, tail: tail.Text, inProcess: false); }
        await Task.WhenAll(readOut, readErr).ConfigureAwait(false);

        var cancelled = ct.IsCancellationRequested;
        var exitCode = cancelled ? -1 : SafeExitCode(proc);
        var finalTail = tail.Text;
        return BuildResult(exitCode, cancelled: cancelled, tail: finalTail, inProcess: false);
    }

    private static int SafeExitCode(Process proc)
    {
        try { return proc.ExitCode; } catch { return -1; }
    }

    /// <summary>
    /// 进程内回退：仅在找不到自身 exe 时使用。被安装的 CLI 代码直接读写 Console.Out/Error，只能临时重定向；
    /// 用静态闸门保证本进程同一时刻最多一个进程内安装。无法中途取消（取消请求会被忽略，直到本次调用返回）。
    /// </summary>
    private static async Task<XUnityInstallResult> RunInProcessAsync(XUnityInstallPlan plan, Action<string>? onLine, CancellationToken ct)
    {
        var tail = new XUnityOutputTail();
        var gate = new object();
        void Emit(string line)
        {
            lock (gate) tail.Append(line);
            try { onLine?.Invoke(line); } catch { }
        }
        if (ct.IsCancellationRequested) return BuildResult(-1, cancelled: true, tail: "", inProcess: true);
        var acquired = false;
        try
        {
            await InProcessGate.WaitAsync(ct).ConfigureAwait(false);
            acquired = true;
        }
        catch (OperationCanceledException)
        {
            return BuildResult(-1, cancelled: true, tail: "", inProcess: true);
        }
        try
        {
            return await Task.Run(() =>
            {
                var args = plan.Arguments.Count > 0 ? plan.Arguments.ToArray() : new[] { "--cli", "xunity", "--install" };
                var oldOut = Console.Out;
                var oldErr = Console.Error;
                var writer = new LineTapWriter(Emit);
                try
                {
                    Console.SetOut(writer);
                    Console.SetError(writer);
                    int exit;
                    try { exit = Cli.Run(args); }
                    catch (Exception ex) { writer.FlushRemainder(); return BuildResult(-1, startupError: "进程内安装异常：" + ex.GetType().Name + "：" + ex.Message, tail: tail.Text, inProcess: true); }
                    writer.FlushRemainder();
                    return BuildResult(exit, cancelled: false, tail: tail.Text, inProcess: true);
                }
                finally
                {
                    try { Console.SetOut(oldOut); } catch { }
                    try { Console.SetError(oldErr); } catch { }
                }
            }).ConfigureAwait(false);
        }
        finally
        {
            if (acquired) InProcessGate.Release();
        }
    }

    public static XUnityInstallResult FromException(Exception ex)
        => BuildResult(-1, startupError: ex.GetType().Name + "：" + ex.Message, tail: "", inProcess: false);

    public static string DescribeExitCode(int exitCode) => exitCode switch
    {
        0 => "安装完成：BepInEx + XUnity.AutoTranslator 已就绪，请重启游戏（或从 GTBox 启动游戏）使配置生效。",
        3 => "安装未执行（退出码 3）：该游戏是 IL2CPP 构建，需先在设置中开启「允许自动安装 IL2CPP 修改器」再重试。",
        2 => "安装未完成（退出码 2）：部分文件复制或下载失败，请查看下方日志后重试。",
        1 => "安装失败（退出码 1）：参数、游戏目录或可执行文件无效。",
        _ => $"安装失败（退出码 {exitCode}）。"
    };

    public static XUnityInstallResult BuildResult(int exitCode, bool cancelled = false, string? startupError = null, string? tail = null, bool inProcess = false)
    {
        tail ??= "";
        if (!string.IsNullOrEmpty(startupError))
        {
            var headline = "无法启动安装进程：" + startupError;
            return new XUnityInstallResult
            {
                ExitCode = -1, Cancelled = false, StartupError = startupError, InProcess = inProcess, Tail = tail,
                Summary = headline, ErrorSummary = headline + (tail.Length > 0 ? "\n输出尾部：\n" + tail : "")
            };
        }
        if (cancelled)
        {
            const string headline = "已取消安装。游戏目录可能已写入部分文件，可重新安装补全。";
            return new XUnityInstallResult
            {
                ExitCode = -1, Cancelled = true, InProcess = inProcess, Tail = tail,
                Summary = headline, ErrorSummary = headline + (tail.Length > 0 ? "\n输出尾部：\n" + tail : "")
            };
        }
        var summary = DescribeExitCode(exitCode);
        return new XUnityInstallResult
        {
            ExitCode = exitCode, InProcess = inProcess, Tail = tail, Summary = summary,
            ErrorSummary = exitCode == 0 ? "" : summary + (tail.Length > 0 ? "\n输出尾部：\n" + tail : "")
        };
    }

    /// <summary>把 Console 写入按行转发到回调 + 尾行的轻量 TextWriter。</summary>
    private sealed class LineTapWriter : TextWriter
    {
        private readonly StringBuilder _buffer = new();
        private readonly Action<string> _emit;
        public LineTapWriter(Action<string> emit) => _emit = emit;
        public override Encoding Encoding => Utf8NoBom;
        public override void Write(char value)
        {
            if (value == '\n') FlushLine();
            else if (value != '\r') _buffer.Append(value);
        }
        public override void Write(string? value)
        {
            if (string.IsNullOrEmpty(value)) return;
            foreach (var ch in value) Write(ch);
        }
        public override void Write(char[] buffer, int index, int count)
        {
            for (var i = 0; i < count; i++) Write(buffer[index + i]);
        }
        private void FlushLine()
        {
            var line = _buffer.ToString();
            _buffer.Clear();
            _emit(line);
        }
        public void FlushRemainder()
        {
            if (_buffer.Length > 0) FlushLine();
        }
    }
}
