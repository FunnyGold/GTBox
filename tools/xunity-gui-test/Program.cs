// XUnity GUI 安装后端隔离离线回归 harness。
// 仅使用仓库外临时目录（%TEMP%\gtbox-xunity-gui-test-*）里的假 Unity 游戏 / 假 BepInEx / 本地 stub / mock CLI；
// 真实 CLI 只走"已装跳过"与 --from 本地复制分支，不触发任何外网下载，不触碰真实游戏/样本。
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.CommandLine;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace XUnityGuiTest;

internal sealed class UiService : IUiService
{
    public readonly List<string> Confirms = new();
    public readonly List<string> Infos = new();
    public readonly List<string> Errors = new();
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") { lock (Confirms) Confirms.Add($"[{title}] {message}"); return true; }
    public void Info(string message) { lock (Infos) Infos.Add(message); }
    public void Error(string message) { lock (Errors) Errors.Add(message); }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}

internal static class Program
{
    private static string _work = "";
    private static string _data = "";
    private static string _cliExe = "";
    private static string _mockCli = "";
    private static string _argvLog = "";
    private static string? _resultsPath;
    private static int _pass, _fail;
    private static readonly object OutGate = new();
    private static readonly UTF8Encoding Utf8 = new(false);

    [STAThread]
    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = Utf8; } catch { }
        var procName = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "");
        if (procName.Equals("gtbox-cli", StringComparison.OrdinalIgnoreCase)) return MockCliMain(args);
        if (args.Length >= 1 && args[0] == "--fake-host") return FakeHostMain(args.Skip(1).ToArray());

        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var exit = 99;
        dispatcher.InvokeAsync(async () =>
        {
            try { exit = await RunMainAsync(args); }
            catch (Exception ex) { Out("[FATAL] " + ex); exit = 99; }
            finally { dispatcher.InvokeShutdown(); }
        });
        Dispatcher.Run();
        return exit;
    }

    // ───────────────────────── 子进程角色：mock gtbox-cli.exe ─────────────────────────
    private static int MockCliMain(string[] args)
    {
        try
        {
            Console.OutputEncoding = Utf8;
            var log = Environment.GetEnvironmentVariable("GTBOX_XUNITY_MOCK_ARGV_LOG");
            if (!string.IsNullOrWhiteSpace(log)) File.WriteAllLines(log!, args, Utf8);
            var mode = Environment.GetEnvironmentVariable("GTBOX_XUNITY_MOCK_MODE") ?? "ok";
            var exit = int.TryParse(Environment.GetEnvironmentVariable("GTBOX_XUNITY_MOCK_EXIT"), out var e) ? e : 0;
            Console.WriteLine("[mock-cli] mode=" + mode);
            Console.WriteLine("[mock-cli] args=" + string.Join(" | ", args));
            Console.Out.Flush();
            if (mode == "sleep")
            {
                Console.WriteLine("[mock-cli] started");
                Console.Out.Flush();
                Thread.Sleep(60000);
                return 0;
            }
            if (mode == "flood")
            {
                for (var i = 1; i <= 600; i++) Console.WriteLine($"[mock-cli] line-{i:D4} " + new string('汉', 120));
                Console.WriteLine("[mock-cli] line-0600-end");
                return 0;
            }
            if (mode == "fail")
            {
                Console.WriteLine("[mock-cli] step 1 ok");
                Console.Error.WriteLine("[mock-cli] ERR-SENTINEL-尾部");
                return exit == 0 ? 2 : exit;
            }
            if (mode == "il2cpp")
            {
                Console.WriteLine("[mock-cli] 构建：IL2CPP");
                Console.WriteLine("[mock-cli] IL2CPP 自动安装开关关闭，拒绝写入");
                Console.Error.WriteLine("[mock-cli] 请开启「允许自动安装 IL2CPP 修改器」");
                return exit == 0 ? 3 : exit;
            }
            Console.WriteLine("[mock-cli] 安装完成");
            return exit;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[mock-cli] 异常：" + ex.Message);
            return 90;
        }
    }

    // ───────────────────────── 子进程角色：fake-host（给 Runner 做管道/取消靶子） ─────────────────────────
    private static int FakeHostMain(string[] args)
    {
        Console.OutputEncoding = Utf8;
        var mode = args.Length > 0 ? args[0] : "ok";
        if (mode == "ok")
        {
            Console.WriteLine("fake-host stdout line 1");
            Console.WriteLine("第二行：中文输出");
            Console.Error.WriteLine("fake-host stderr line");
            return 0;
        }
        if (mode == "fail")
        {
            var code = args.Length > 1 && int.TryParse(args[1], out var c) ? c : 2;
            Console.WriteLine("about-to-fail 1");
            Console.WriteLine("FAIL-SENTINEL-尾部标记");
            Console.Error.WriteLine("stderr-detail-π");
            return code;
        }
        if (mode == "flood")
        {
            for (var i = 0; i < 600; i++) Console.WriteLine($"[fake-host] flood-line-{i:D4} " + new string('汉', 100));
            Console.WriteLine("[fake-host] LAST-LINE-MARKER");
            return 0;
        }
        if (mode == "sleeper-child")
        {
            Thread.Sleep(60000);
            return 0;
        }
        if (mode == "tree")
        {
            var self = Environment.ProcessPath!;
            var psi = new ProcessStartInfo(self) { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("--fake-host");
            psi.ArgumentList.Add("sleeper-child");
            var child = Process.Start(psi)!;
            Console.WriteLine("[fake-host] child=" + child.Id);
            Console.Out.Flush();
            Thread.Sleep(60000);
            return 0;
        }
        Console.Error.WriteLine("unknown fake-host mode: " + mode);
        return 64;
    }

    // ───────────────────────── 基础工具 ─────────────────────────
    private static void Out(string s)
    {
        lock (OutGate)
        {
            Console.WriteLine(s);
            if (!string.IsNullOrEmpty(_resultsPath))
            {
                try { File.AppendAllText(_resultsPath!, s + "\n", Utf8); } catch { }
            }
        }
    }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Out((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " | " + detail : ""));
    }

    private static async Task WaitUntil(Func<bool> cond, int timeoutMs, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待超时：" + what + $" ({timeoutMs}ms)");
            await Task.Delay(20);
        }
    }

    private static async Task<bool> WaitAsync(Task task, int timeoutMs)
    {
        var done = await Task.WhenAny(task, Task.Delay(timeoutMs));
        return done == task;
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string SnapshotTree(string dir)
    {
        var sb = new StringBuilder();
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            var rel = Path.GetRelativePath(dir, f).Replace('\\', '/');
            var bytes = File.ReadAllBytes(f);
            sb.Append(rel).Append('|').Append(bytes.Length).Append('|').Append(Sha256(bytes)).Append('\n');
        }
        return sb.ToString();
    }

    private static string CreateUnityGame(string name, bool il2cpp, bool preinstalled, bool bare = false)
    {
        var dir = Path.Combine(_work, "games", name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Game.exe"), "fake-exe-not-runnable");
        File.WriteAllText(Path.Combine(dir, "UnityPlayer.dll"), "fake-unity-player");
        Directory.CreateDirectory(Path.Combine(dir, name + "_Data", "Managed"));
        File.WriteAllText(Path.Combine(dir, name + "_Data", "globalgamemanagers"), "fake");
        if (il2cpp) File.WriteAllText(Path.Combine(dir, "GameAssembly.dll"), "fake-il2cpp");
        if (bare) return dir;
        Directory.CreateDirectory(Path.Combine(dir, "MonoBleedingEdge"));
        if (preinstalled)
        {
            File.WriteAllText(Path.Combine(dir, "winhttp.dll"), "fake-doorstop");
            File.WriteAllText(Path.Combine(dir, "doorstop_config.ini"), "fake-doorstop-config");
            var pl = Path.Combine(dir, "BepInEx", "plugins", "XUnity.AutoTranslator");
            Directory.CreateDirectory(pl);
            File.WriteAllText(Path.Combine(pl, "XUnity.AutoTranslator.dll"), "fake-xunity-plugin");
            Directory.CreateDirectory(Path.Combine(dir, "BepInEx", "core"));
            File.WriteAllText(Path.Combine(dir, "BepInEx", "core", "BepInEx.dll"), "fake-bepinex-core");
        }
        return dir;
    }

    private static void SetEnv(string key, string? value)
    {
        if (value is null) Environment.SetEnvironmentVariable(key, null);
        else Environment.SetEnvironmentVariable(key, value);
    }

    private static void UseMockCli(string mode, int exit = 0)
    {
        SetEnv(XUnityInstallRunner.SelfExeEnvVar, _mockCli);
        SetEnv("GTBOX_XUNITY_MOCK_MODE", mode);
        SetEnv("GTBOX_XUNITY_MOCK_EXIT", exit.ToString());
    }

    private static void UseRealCli() => SetEnv(XUnityInstallRunner.SelfExeEnvVar, _cliExe);

    // ───────────────────────── 主流程 ─────────────────────────
    private static async Task<int> RunMainAsync(string[] args)
    {
        var keep = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--results" && i + 1 < args.Length) _resultsPath = args[++i];
            else if (args[i] == "--keep") keep = true;
        }
        if (!string.IsNullOrEmpty(_resultsPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_resultsPath)!);
            File.WriteAllText(_resultsPath!, "", Utf8);
        }

        _work = Path.Combine(Path.GetTempPath(), "gtbox-xunity-gui-test-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_work);
        _data = Path.Combine(_work, "data");
        Directory.CreateDirectory(_data);
        _argvLog = Path.Combine(_work, "mock-argv.txt");
        SetEnv("GTBOX_DATA_DIR", _data);
        AppPaths.Initialize();
        SetEnv("GTBOX_XUNITY_MOCK_ARGV_LOG", _argvLog);
        UseMockCli("ok");

        // 构建 mock gtbox-cli.exe：复制 harness 输出目录，再把 harness 的 apphost 复制成 gtbox-cli.exe（embedded dll 名不变，仍能启动）。
        var mockDir = Path.Combine(_work, "mockcli");
        Directory.CreateDirectory(mockDir);
        foreach (var f in Directory.GetFiles(AppContext.BaseDirectory))
            File.Copy(f, Path.Combine(mockDir, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(AppContext.BaseDirectory))
        {
            if (Path.GetFileName(d).Equals("data", StringComparison.OrdinalIgnoreCase)) continue;
            var target = Path.Combine(mockDir, Path.GetFileName(d));
            foreach (var f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
            {
                var tf = Path.Combine(target, Path.GetRelativePath(d, f));
                Directory.CreateDirectory(Path.GetDirectoryName(tf)!);
                File.Copy(f, tf, true);
            }
        }
        _mockCli = Path.Combine(mockDir, "gtbox-cli.exe");
        File.Copy(Environment.ProcessPath!, _mockCli, true);

        _cliExe = Environment.GetEnvironmentVariable("GTBOX_CLI_EXE") ?? "";
        if (!File.Exists(_cliExe))
        {
            var guess = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "src", "GTBox.Cli", "bin", "Debug", "net10.0", "gtbox-cli.exe"));
            if (File.Exists(guess)) _cliExe = guess;
        }

        Out("== XUnity GUI 安装后端隔离离线回归  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ==");
        Out($"Work=%TEMP%\\{Path.GetFileName(_work)}（仓库外临时目录）; DataDir={AppPaths.DataDir}");
        Out($"MockCli={_mockCli}; RealCli={(_cliExe.Length > 0 ? _cliExe : "(未找到，跳过真实 CLI 用例)")}; RealCliExists={File.Exists(_cliExe)}");

        var monoPre = CreateUnityGame("MonoPre", false, true);
        var il2Pre = CreateUnityGame("Il2Pre", true, true);
        var monoBare = CreateUnityGame("MonoBare", false, false, bare: true);
        var mvDir = Path.Combine(_work, "games", "MvFake");
        Directory.CreateDirectory(mvDir);
        File.WriteAllText(Path.Combine(mvDir, "Game.exe"), "fake-mv-exe");
        var stubDir = Path.Combine(_work, "stub-bepinex");
        Directory.CreateDirectory(Path.Combine(stubDir, "BepInEx", "plugins", "XUnity.AutoTranslator"));
        File.WriteAllText(Path.Combine(stubDir, "winhttp.dll"), "stub-doorstop");
        File.WriteAllText(Path.Combine(stubDir, "doorstop_config.ini"), "stub-doorstop-config");
        File.WriteAllText(Path.Combine(stubDir, ".doorstop_version"), "5.4.23.2");
        File.WriteAllText(Path.Combine(stubDir, "BepInEx", "plugins", "XUnity.AutoTranslator", "XUnity.AutoTranslator.dll"), "stub-xunity-plugin");

        TestCliArguments(monoPre);
        TestOutputTail();
        TestHostResolution(monoPre);
        await TestRunnerProcessAsync();

        if (File.Exists(_cliExe))
        {
            await TestRealCliAsync(monoPre, il2Pre, monoBare, stubDir);
            await TestVmAsync(monoPre, il2Pre, mvDir);
        }
        else
        {
            Check("真实 gtbox-cli.exe 可用（未被跳过）", false, "未找到 GTBOX_CLI_EXE；请通过 run.ps1 运行");
        }

        Out("");
        Out($"汇总：通过 {_pass} / {_pass + _fail}，失败 {_fail}");
        if (!keep)
        {
            SetEnv("GTBOX_XUNITY_SELF_EXE", null);
            SetEnv("GTBOX_XUNITY_MOCK_MODE", null);
            SetEnv("GTBOX_XUNITY_MOCK_EXIT", null);
            SetEnv("GTBOX_XUNITY_MOCK_ARGV_LOG", null);
            try { Directory.Delete(_work, true); } catch { Out("[WARN] 临时目录清理失败（可手动删除）：" + _work); }
        }
        else Out("保留临时目录：" + _work);
        return _fail == 0 ? 0 : 1;
    }

    // ───────────────────────── 1. Core 纯逻辑：参数 ─────────────────────────
    private static void TestCliArguments(string monoPre)
    {
        Out("\n=== 1. Core：BuildCliArguments / 预览引号 ===");
        var full = XUnityInstallRunner.BuildCliArguments(@"C:\Fake Game\Unity", 9123, "Microsoft YaHei", @"C:\Fake\Font Bundle.bundle", true);
        var expectedFull = new[] { "xunity", "--install", "--game", @"C:\Fake Game\Unity", "--port", "9123", "--font", "Microsoft YaHei", "--tmp-font", @"C:\Fake\Font Bundle.bundle", "--il2cpp-auto" };
        Check("参数构建：完整选项与顺序", full.SequenceEqual(expectedFull), string.Join(" | ", full));

        var minimal = XUnityInstallRunner.BuildCliArguments(@"C:\Game", 8731, null, "", false);
        Check("参数构建：无字体且关闭 IL2CPP 自动 → 显式 --no-il2cpp-auto",
            minimal.SequenceEqual(new[] { "xunity", "--install", "--game", @"C:\Game", "--port", "8731", "--no-il2cpp-auto" }), string.Join(" | ", minimal));
        Check("参数构建：不包含 --force / --from（不自动重装）", !minimal.Contains("--force") && !minimal.Contains("--from") && !full.Contains("--force"));

        var preview = XUnityInstallRunner.QuoteCommandLine(full);
        Check("预览引号：含空格路径/字体被正确引起来",
            preview.Contains("--game \"C:\\Fake Game\\Unity\"") && preview.Contains("--font \"Microsoft YaHei\"") && preview.Contains("--tmp-font \"C:\\Fake\\Font Bundle.bundle\"") && preview.Contains("--il2cpp-auto"),
            preview);
        Check("预览引号：普通参数不加多余引号", preview.StartsWith("xunity --install --game ", StringComparison.Ordinal) && preview.Contains(" --port 9123 "), preview);

        var planMock = XUnityInstallRunner.BuildPlan(monoPre, 9123, "Microsoft YaHei", null, false, false, _mockCli);
        Check("BuildPlan(gtbox-cli 宿主)：不带 --cli 前缀",
            !planMock.InProcess && planMock.Executable == _mockCli && planMock.Arguments.SequenceEqual(new[] { "xunity", "--install", "--game", monoPre, "--port", "9123", "--font", "Microsoft YaHei", "--no-il2cpp-auto" }),
            planMock.CommandLinePreview);
        Check("BuildPlan：DisplayCommand 以宿主 exe 文件名开头且含 --install",
            planMock.DisplayCommand.StartsWith("gtbox-cli.exe xunity --install --game ", StringComparison.Ordinal), planMock.DisplayCommand);
    }

    // ───────────────────────── 2. Core 纯逻辑：输出尾行 ─────────────────────────
    private static void TestOutputTail()
    {
        Out("\n=== 2. Core：XUnityOutputTail 环形上限（≤200 行 / UTF-8 ≤8192 字节） ===");
        var tail = new XUnityOutputTail();
        for (var i = 1; i <= 500; i++) tail.Append("line-" + i);
        var lines = tail.Text.Split('\n');
        Check("尾行：500 行只保留最后 200 行", tail.LineCount == 200 && lines.Length == 200 && lines[0] == "line-301" && lines[^1] == "line-500",
            $"count={tail.LineCount} bytes={tail.ByteCount} first={lines[0]} last={lines[^1]}");
        Check("尾行：行数受限时字节数同步受限", tail.ByteCount <= XUnityOutputTail.MaxBytes, $"bytes={tail.ByteCount}");

        tail.Clear();
        var huge = "HEAD-" + new string('汉', 30000) + "-TAIL-END";
        tail.Append(huge + "\r\n");
        var text = tail.Text;
        Check("尾行：单行 90KB 被截成 ≤8KB 且保留结尾", tail.LineCount == 1 && tail.ByteCount <= XUnityOutputTail.MaxBytes && text.StartsWith("…", StringComparison.Ordinal) && text.EndsWith("-TAIL-END", StringComparison.Ordinal) && !text.Contains("HEAD-"),
            $"bytes={tail.ByteCount} chars={text.Length} tail20={text[^20..]}");

        tail.Clear();
        for (var i = 0; i < 100; i++) tail.Append($"[{i:D3}] " + new string('龙', 180)); // 每行约 540B+ → 总超 8KB
        var t2 = tail.Text;
        var l2 = t2.Split('\n');
        Check("尾行：100 条长行按字节淘汰最旧行", tail.LineCount <= 200 && tail.ByteCount <= XUnityOutputTail.MaxBytes && l2.Length == tail.LineCount && l2[^1].StartsWith("[099]", StringComparison.Ordinal) && !t2.Contains("[000]"),
            $"count={tail.LineCount} bytes={tail.ByteCount} first={l2[0][..Math.Min(8, l2[0].Length)]}");

        tail.Clear();
        tail.Append("");
        tail.Append("after-blank");
        Check("尾行：空行/TrimEnd 行为正常", tail.LineCount == 2 && tail.Text == "\nafter-blank", tail.Text.Replace("\n", "\\n"));
    }

    // ───────────────────────── 3. Core：宿主解析 / 进程内回退计划 ─────────────────────────
    private static void TestHostResolution(string monoPre)
    {
        Out("\n=== 3. Core：自身宿主解析（真实 exe 优先、找不到才进程内回退） ===");
        SetEnv(XUnityInstallRunner.SelfExeEnvVar, null);
        var none = XUnityInstallRunner.ResolveSelfHost();
        Check("harness 进程名不可识别且无同目录 GTBox exe → 返回 null", none is null, none?.Exe ?? "null");
        var plan = XUnityInstallRunner.BuildPlan(monoPre, 8971, null, null, false);
        Check("无宿主 → 进程内回退计划（--cli xunity --install ...）",
            plan.InProcess && plan.Executable == "" && plan.Arguments.Take(3).SequenceEqual(new[] { "--cli", "xunity", "--install" }) && plan.CommandLinePreview.StartsWith("GTBox.exe --cli xunity --install ", StringComparison.Ordinal),
            plan.CommandLinePreview);

        SetEnv(XUnityInstallRunner.SelfExeEnvVar, _mockCli);
        var viaCli = XUnityInstallRunner.BuildPlan(monoPre, 9123, null, null, false);
        Check("环境覆盖指向 gtbox-cli.exe → 子进程计划不带 --cli", !viaCli.InProcess && viaCli.Executable == _mockCli && viaCli.Arguments[0] == "xunity" && !viaCli.Arguments.Contains("--cli"), viaCli.CommandLinePreview);

        var dummyGui = Path.Combine(_work, "GTBox.exe");
        File.WriteAllText(dummyGui, "fake");
        var viaGui = XUnityInstallRunner.BuildPlan(monoPre, 9123, null, null, false, hostExeOverride: dummyGui);
        Check("覆盖指向 GTBox.exe → 子进程计划带 --cli 前缀", !viaGui.InProcess && viaGui.Arguments.Take(3).SequenceEqual(new[] { "--cli", "xunity", "--install" }), viaGui.CommandLinePreview);
        SetEnv(XUnityInstallRunner.SelfExeEnvVar, _mockCli);
    }

    // ───────────────────────── 4. Core：Runner 子进程执行/输出/取消 ─────────────────────────
    private static XUnityInstallPlan FakePlan(params string[] a) => new()
    {
        Executable = Environment.ProcessPath!, Arguments = new[] { "--fake-host" }.Concat(a).ToArray(), GameRoot = _work, InProcess = false
    };

    private static async Task TestRunnerProcessAsync()
    {
        Out("\n=== 4. Core：XUnityInstallRunner 子进程管道 / 退出码 / 取消 / 进程内回退 ===");
        var seen = new ConcurrentQueue<string>();
        var ok = await XUnityInstallRunner.RunAsync(FakePlan("ok"), l => seen.Enqueue(l));
        Check("子进程：stdout+stderr 都捕获、中文正常、退出码 0 → 成功",
            ok.Succeeded && ok.ExitCode == 0 && !ok.Cancelled && !ok.InProcess && ok.Tail.Contains("fake-host stdout line 1") && ok.Tail.Contains("第二行：中文输出") && ok.Tail.Contains("fake-host stderr line"),
            $"exit={ok.ExitCode} lines={seen.Count} bytes={Encoding.UTF8.GetByteCount(ok.Tail)}");
        Check("结果：成功时状态提示重启且无错误摘要", ok.Summary.Contains("安装完成") && ok.Summary.Contains("重启") && ok.ErrorSummary == "" && ok.StatusText == ok.Summary && ok.Tail.Split('\n').Length == 3, ok.Summary);
        Check("回调 onLine 实时收到全部行", seen.Any(x => x.Contains("stdout line 1")) && seen.Any(x => x.Contains("stderr line")) && seen.Count == 3, $"seen={seen.Count}");

        var fail = await XUnityInstallRunner.RunAsync(FakePlan("fail", "7"));
        Check("非 0：退出码 7 原样返回、失败状态含摘要与输出尾部",
            !fail.Succeeded && fail.ExitCode == 7 && fail.ErrorSummary.Contains("退出码 7") && fail.ErrorSummary.Contains("输出尾部") && fail.ErrorSummary.Contains("FAIL-SENTINEL-尾部标记") && fail.ErrorSummary.Contains("stderr-detail-π") && fail.StatusText == fail.ErrorSummary && !fail.Summary.Contains("FAIL-SENTINEL"),
            $"exit={fail.ExitCode} status={fail.StatusText.Replace("\n", " / ")}");

        var r3 = XUnityInstallRunner.BuildResult(3, tail: "IL2CPP 构建需要 BepInEx 6（Unity.IL2CPP）");
        Check("退出码 3：IL2CPP 可读提示（含退出码/开关名/尾部）",
            !r3.Succeeded && r3.ErrorSummary.Contains("退出码 3") && r3.ErrorSummary.Contains("IL2CPP") && r3.ErrorSummary.Contains("允许自动安装 IL2CPP 修改器") && r3.ErrorSummary.Contains("BepInEx 6"), r3.StatusText.Replace("\n", " / "));
        var r2 = XUnityInstallRunner.BuildResult(2, tail: "安装没完全成功");
        Check("退出码 2：部分失败摘要含输出尾部", r2.ErrorSummary.Contains("退出码 2") && r2.ErrorSummary.Contains("没完全成功"));

        var flood = await XUnityInstallRunner.RunAsync(FakePlan("flood"));
        var floodLines = flood.Tail.Split('\n');
        Check("刷屏输出：成功摘要不受影响，尾行 ≤200 行且 ≤8192 字节、保留最后一行",
            flood.Succeeded && flood.Tail.EndsWith("[fake-host] LAST-LINE-MARKER", StringComparison.Ordinal) && floodLines.Length <= 200 && Encoding.UTF8.GetByteCount(flood.Tail) <= 8192 && !flood.Tail.Contains("flood-line-0000") && flood.Tail.Contains("flood-line-0599"),
            $"lines={floodLines.Length} bytes={Encoding.UTF8.GetByteCount(flood.Tail)}");

        // 取消：子进程 + 它的子进程都要被终止
        using var cts = new CancellationTokenSource();
        var childPid = 0;
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelTask = XUnityInstallRunner.RunAsync(FakePlan("tree"), line =>
        {
            if (line.StartsWith("[fake-host] child=", StringComparison.Ordinal)) { int.TryParse(line["[fake-host] child=".Length..], out childPid); started.TrySetResult(true); }
        }, cts.Token);
        var startedInTime = await WaitAsync(started.Task, 10000);
        var sw = Stopwatch.StartNew();
        cts.Cancel();
        var cancelDone = await WaitAsync(cancelTask, 8000);
        sw.Stop();
        var cancelled = cancelDone ? cancelTask.Result : null;
        Check("取消：杀进程树后快速返回，结果标记 Cancelled 且非成功",
            startedInTime && cancelDone && sw.ElapsedMilliseconds < 5000 && cancelled is { Cancelled: true, Succeeded: false } && cancelled.ErrorSummary.Contains("已取消安装") && cancelled.StatusText.Contains("游戏目录可能已写入部分文件"),
            $"started={startedInTime} done={cancelDone} ms={sw.ElapsedMilliseconds} status={(cancelled is null ? "(未返回)" : cancelled.Summary)}");
        if (!cancelDone) { try { cancelTask.Wait(100); } catch { } }
        var childDead = false;
        for (var i = 0; i < 40 && childPid > 0; i++)
        {
            try { using var p = Process.GetProcessById(childPid); if (p.HasExited) { childDead = true; break; } }
            catch (ArgumentException) { childDead = true; break; }
            await Task.Delay(50);
        }
        if (!childDead && childPid > 0) { try { Process.GetProcessById(childPid).Kill(true); } catch { } }
        Check("取消：子进程树里的孙进程也被终止（无残留 sleeper）", startedInTime && childPid > 0 && childDead, $"childPid={childPid} dead={childDead}");

        var missing = await XUnityInstallRunner.RunAsync(new XUnityInstallPlan { Executable = Path.Combine(_work, "no-such-host.exe"), Arguments = new[] { "x" }, GameRoot = _work });
        Check("宿主缺失：不抛异常，返回启动失败结果", !missing.Succeeded && missing.StartupError is not null && missing.ErrorSummary.Contains("无法启动安装进程") && missing.ExitCode == -1, missing.StatusText);

        // 进程内回退：无 --game 的 xunity --install 只打印用法并返回 1，不写任何文件
        var oldOut = Console.Out;
        var inProcLines = new ConcurrentQueue<string>();
        var inProc = await XUnityInstallRunner.RunAsync(new XUnityInstallPlan { InProcess = true, Arguments = new[] { "--cli", "xunity", "--install" }, GameRoot = _work }, l => inProcLines.Enqueue(l));
        Check("进程内回退：Cli.Run 输出被捕获（用法/退出码 1），Console.Out 已恢复",
            inProc.InProcess && !inProc.Succeeded && inProc.ExitCode == 1 && inProc.Tail.Contains("用法") && inProc.ErrorSummary.Contains("退出码 1") && ReferenceEquals(oldOut, Console.Out) && inProcLines.Count > 0,
            $"exit={inProc.ExitCode} lines={inProcLines.Count}");
    }

    // ───────────────────────── 5. 真实 gtbox-cli.exe 离线端到端 ─────────────────────────
    private static XUnityInstallPlan RealCliPlan(params string[] cliArgs) => new()
    {
        Executable = _cliExe, Arguments = cliArgs, GameRoot = _work, InProcess = false
    };

    private static async Task TestRealCliAsync(string monoPre, string il2Pre, string monoBare, string stubDir)
    {
        Out("\n=== 5. 真实 gtbox-cli.exe 离线端到端（临时假游戏目录；已装跳过 / --from 本地复制；无外网下载） ===");
        var cfgMono = Path.Combine(monoPre, "BepInEx", "config", "AutoTranslatorConfig.ini");
        var planMono = XUnityInstallRunner.BuildPlan(monoPre, 9123, "Microsoft YaHei", null, false, false, _cliExe);
        var rMono = await XUnityInstallRunner.RunAsync(planMono);
        Check("真实 CLI（Mono，已预装假 BepInEx/XUnity → 跳过下载）：退出码 0、成功提示重启",
            rMono.Succeeded && rMono.ExitCode == 0 && rMono.Summary.Contains("安装完成") && rMono.Summary.Contains("重启") && rMono.Tail.Contains("构建：Mono") && !rMono.Tail.Contains("下载中"),
            $"exit={rMono.ExitCode} tailEnd={rMono.Tail.Replace("\n", " / ")[^Math.Min(160, rMono.Tail.Replace("\n", " / ").Length)..]}");
        var cfgText = File.Exists(cfgMono) ? File.ReadAllText(cfgMono) : "";
        Check("真实 CLI 写入 AutoTranslatorConfig.ini：指向 GUI 端口 + GoogleTranslateCompat + zh + OverrideFont",
            cfgText.Contains("Endpoint=GoogleTranslateCompat") && cfgText.Contains("Language=zh") && cfgText.Contains("ServiceUrl=http://127.0.0.1:9123/") && cfgText.Contains("OverrideFont=Microsoft YaHei") && cfgText.Contains("FallbackFont=Microsoft YaHei"),
            $"exists={File.Exists(cfgMono)} len={cfgText.Length}");
        Check("真实 CLI：安装计划确实经 --port/--font 传入参数（argv 见日志）", planMono.Arguments.Contains("--port") && planMono.Arguments.Contains("9123") && planMono.Arguments.Contains("--font") && planMono.Arguments.Contains("Microsoft YaHei"), planMono.CommandLinePreview);

        // IL2CPP 未开自动安装：命令本身拒绝并给出可读日志，不写配置
        var cfgIl2 = Path.Combine(il2Pre, "BepInEx", "config", "AutoTranslatorConfig.ini");
        var planIl2 = XUnityInstallRunner.BuildPlan(il2Pre, 9123, null, null, false, true, _cliExe);
        var rIl2 = await XUnityInstallRunner.RunAsync(planIl2);
        Check("真实 CLI（IL2CPP 且 GUI 设置关闭 → --no-il2cpp-auto）：退出码 3、摘要含 IL2CPP 可读提示、输出尾部完整",
            !rIl2.Succeeded && rIl2.ExitCode == 3 && rIl2.ErrorSummary.Contains("退出码 3") && rIl2.ErrorSummary.Contains("IL2CPP") && rIl2.ErrorSummary.Contains("输出尾部") && rIl2.Tail.Contains("IL2CPP 自动安装") && rIl2.Tail.Contains("BepInEx 6"),
            $"exit={rIl2.ExitCode} status={rIl2.Summary}");
        Check("真实 CLI：IL2CPP 被拒绝时未写入配置文件（未修改游戏目录）", !File.Exists(cfgIl2), cfgIl2);

        // --from 本地 stub 离线安装（不联网）：真实 CLI 复制 BepInEx/XUnity 到假游戏
        var fromArgs = new[] { "xunity", "--install", "--game", monoBare, "--from", stubDir, "--force", "--port", "9123", "--font", "Microsoft YaHei", "--no-il2cpp-auto" };
        var rFrom = await XUnityInstallRunner.RunAsync(RealCliPlan(fromArgs));
        var cfgBare = Path.Combine(monoBare, "BepInEx", "config", "AutoTranslatorConfig.ini");
        var winhttp = Path.Combine(monoBare, "winhttp.dll");
        var plugin = Path.Combine(monoBare, "BepInEx", "plugins", "XUnity.AutoTranslator", "XUnity.AutoTranslator.dll");
        Check("真实 CLI（--from 本地 stub --force，全离线）：退出码 0、文件复制进假游戏、写配置",
            rFrom.Succeeded && rFrom.ExitCode == 0 && File.Exists(winhttp) && File.ReadAllText(winhttp) == "stub-doorstop" && File.Exists(plugin) && File.ReadAllText(plugin) == "stub-xunity-plugin" && File.Exists(cfgBare) && File.ReadAllText(cfgBare).Contains("ServiceUrl=http://127.0.0.1:9123/") && rFrom.Tail.Contains("从本地复制") && rFrom.Tail.Contains("安装完成") && !rFrom.Tail.Contains("下载中"),
            $"exit={rFrom.ExitCode} winhttp={File.Exists(winhttp)} plugin={File.Exists(plugin)} cfg={File.Exists(cfgBare)}");
        Check("真实 CLI 离线安装：仅写临时假游戏目录（路径在 %TEMP% 下）", Path.GetFullPath(monoBare).StartsWith(Path.GetFullPath(_work), StringComparison.OrdinalIgnoreCase), monoBare);
    }

    // ───────────────────────── 6. ViewModel 集成（真实 MainViewModel + WPF Dispatcher） ─────────────────────────
    private static async Task TestVmAsync(string monoPre, string il2Pre, string mvDir)
    {
        Out("\n=== 6. MainViewModel：命令 CanExecute / 预览只读 / 子进程安装 / 防重入 / 取消 / 错误 / 日志 ===");
        var settings = AppSettings.CreateDefault();
        settings.LocalServerPort = 9123;
        settings.AllowIl2CppAutoInstall = false;
        settings.UnityCjkFontPath = "Microsoft YaHei";
        settings.UnityTmpFontPath = "";
        settings.UpdateAutoCheck = false;
        settings.UpdateFeedUrl = "";
        SettingsStore.Save(settings);

        var monoGame = new GameEntry { Id = "unity-mono", ExePath = Path.Combine(monoPre, "Game.exe"), RootDir = monoPre, EngineId = "unity", EngineName = "Unity", Title = "Fake Unity Mono", AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() };
        var il2Game = new GameEntry { Id = "unity-il2", ExePath = Path.Combine(il2Pre, "Game.exe"), RootDir = il2Pre, EngineId = "unity", EngineName = "Unity", Title = "Fake Unity IL2CPP", AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() };
        var mvGame = new GameEntry { Id = "fake-mv", ExePath = Path.Combine(mvDir, "Game.exe"), RootDir = mvDir, EngineId = "mv", EngineName = "RPG Maker MV", Title = "Fake MV", AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() };
        File.WriteAllText(AppPaths.LibraryFile, JsonSerializer.Serialize(new List<GameEntry> { monoGame, il2Game, mvGame }, new JsonSerializerOptions { WriteIndented = true }));

        var ui = new UiService();
        var vm = new MainViewModel(ui);
        // 主代理稍后在 MainViewModel 构造函数中加一行 InitXUnityInstall()；harness 用反射模拟这行调用，保持源文件零改动。
        var init = typeof(MainViewModel).GetMethod("InitXUnityInstall", BindingFlags.Instance | BindingFlags.NonPublic)
                   ?? throw new MissingMethodException("MainViewModel.InitXUnityInstall 未找到");
        init.Invoke(vm, null);
        Check("VM：InitXUnityInstall 建立 InstallXUnityCommand/CancelXUnityInstallCommand", vm.InstallXUnityCommand is not null && vm.CancelXUnityInstallCommand is not null);

        UseMockCli("ok");
        Check("VM 未选游戏：安装命令禁用 + 可读原因 + 取消禁用",
            !vm.InstallXUnityCommand.CanExecute(null) && !vm.CanInstallXUnity && vm.XUnityInstallBlockReason.Contains("选择") && !vm.CancelXUnityInstallCommand.CanExecute(null),
            vm.XUnityInstallBlockReason);

        vm.SelectedGame = mvGame;
        await Task.Delay(60);
        Check("VM 选中非 Unity 游戏（MV）：安装命令禁用，原因指引仅支持 Unity",
            !vm.InstallXUnityCommand.CanExecute(null) && vm.XUnityInstallBlockReason.Contains("仅支持 Unity") && vm.XUnityInstallBlockReason.Contains("RPG Maker MV"),
            vm.XUnityInstallBlockReason);

        // 预览/确认文案必须只读：先拍快照
        var monoSnap0 = SnapshotTree(monoPre);
        var il2Snap0 = SnapshotTree(il2Pre);
        UseMockCli("ok");
        SetEnv(XUnityInstallRunner.SelfExeEnvVar, _mockCli);
        vm.SelectedGame = monoGame;
        await Task.Delay(80);
        Check("VM 选中 Unity（Mono）：安装命令可用、取消禁用、未在安装",
            vm.InstallXUnityCommand.CanExecute(null) && vm.CanInstallXUnity && !vm.XUnityInstallBusy && !vm.CancelXUnityInstallCommand.CanExecute(null) && !vm.Busy,
            vm.XUnityInstallStatus);
        var target = vm.ResolveXUnityInstallTarget();
        Check("Unity 根目录解析：与 EngineDetector/XUnityInstallCommand 一致（RootDir=假游戏目录，非 IL2CPP）",
            target.Ok && string.Equals(target.RootDir, Path.GetFullPath(monoPre), StringComparison.OrdinalIgnoreCase) && !target.IsIl2Cpp && target.Reason == "", target.RootDir);

        vm.LocalServerPort = 9123;
        vm.AllowIl2CppAutoInstall = false;
        vm.UnityCjkFontPath = "Microsoft YaHei";
        var planMock = vm.BuildXUnityInstallPlan(_mockCli);
        var expectedMockArgs = new[] { "xunity", "--install", "--game", Path.GetFullPath(monoPre), "--port", "9123", "--font", "Microsoft YaHei", "--no-il2cpp-auto" };
        Check("VM 计划：调用真实 CLI xunity --install --game <root> --port <LocalServerPort> --font ... --no-il2cpp-auto",
            planMock is not null && !planMock.InProcess && planMock.Executable == _mockCli && planMock.Arguments.SequenceEqual(expectedMockArgs),
            planMock is null ? "null" : planMock.CommandLinePreview);
        Check("VM 预览属性与 BuildXUnityInstallPlan 一致、不含 --force/--from/--il2cpp-auto",
            vm.XUnityInstallPreviewText == planMock!.DisplayCommand && !planMock.InProcess && !vm.XUnityInstallPreviewText.Contains("--cli") && !vm.XUnityInstallPreviewText.Contains("--force") && !vm.XUnityInstallPreviewText.Contains("--il2cpp-auto"),
            vm.XUnityInstallPreviewText);
        var confirmMono = vm.BuildXUnityInstallConfirmText(_mockCli);
        Check("确认文案：包含目标游戏/目录/会修改游戏目录/配置文件/实际命令", confirmMono.Contains("Fake Unity Mono") && confirmMono.Contains(Path.GetFullPath(monoPre)) && confirmMono.Contains("会修改游戏目录") && confirmMono.Contains("AutoTranslatorConfig.ini") && confirmMono.Contains("将执行命令：") && confirmMono.Contains("--no-il2cpp-auto") && !confirmMono.Contains("会被拒绝"),
            confirmMono.Split('\n')[0]);
        Check("安全确认：构建计划/预览/确认文案均不写盘（假游戏目录哈希不变）",
            SnapshotTree(monoPre) == monoSnap0 && SnapshotTree(il2Pre) == il2Snap0 && (!File.Exists(_argvLog) || new FileInfo(_argvLog).Length == 0),
            $"monoUnchanged={SnapshotTree(monoPre) == monoSnap0} il2Unchanged={SnapshotTree(il2Pre) == il2Snap0}");

        // 选中 IL2CPP 游戏：设置关闭时仍展示警告；打开后参数切换为 --il2cpp-auto
        vm.SelectedGame = il2Game;
        await Task.Delay(80);
        var il2Target = vm.ResolveXUnityInstallTarget();
        Check("VM 选中 Unity（IL2CPP）：IsIl2Cpp=true、可生成计划（是否拒绝由命令本身决定）",
            il2Target.Ok && il2Target.IsIl2Cpp && vm.InstallXUnityCommand.CanExecute(null), $"il2={il2Target.IsIl2Cpp}");
        var planIl2Off = vm.BuildXUnityInstallPlan(_mockCli);
        var confirmIl2Off = vm.BuildXUnityInstallConfirmText(_mockCli);
        Check("IL2CPP 设置关闭：计划带 --no-il2cpp-auto，确认文案明确提示会被拒绝（退出码 3）",
            planIl2Off is not null && planIl2Off.Arguments[^1] == "--no-il2cpp-auto" && !planIl2Off.Arguments.Contains("--il2cpp-auto") && confirmIl2Off.Contains("IL2CPP") && confirmIl2Off.Contains("会被拒绝（退出码 3）"),
            confirmIl2Off.Split('\n').LastOrDefault(l => l.Contains("IL2CPP")) ?? "");
        vm.AllowIl2CppAutoInstall = true;
        var planIl2On = vm.BuildXUnityInstallPlan(_mockCli);
        var confirmIl2On = vm.BuildXUnityInstallConfirmText(_mockCli);
        Check("IL2CPP 设置打开：计划切换为 --il2cpp-auto，确认文案不再提示拒绝",
            planIl2On is not null && planIl2On.Il2CppAuto && planIl2On.Arguments[^1] == "--il2cpp-auto" && !planIl2On.Arguments.Contains("--no-il2cpp-auto") && !confirmIl2On.Contains("会被拒绝"),
            planIl2On?.Arguments[^1] ?? "null");
        vm.AllowIl2CppAutoInstall = false;

        // 真实 gtbox-cli.exe：通过 InstallXUnityCommand.Execute 走完整命令路径（异步），验证 Busy/防重入/状态/日志
        UseRealCli();
        vm.SelectedGame = monoGame;
        await Task.Delay(80);
        vm.LocalServerPort = 9123;
        vm.AllowIl2CppAutoInstall = false;
        var logFileBefore = Directory.Exists(AppPaths.LogsDir) ? Directory.GetFiles(AppPaths.LogsDir, "gtbox-*.log").ToDictionary(f => f, f => new FileInfo(f).Length) : new Dictionary<string, long>();
        var realCfg = Path.Combine(monoPre, "BepInEx", "config", "AutoTranslatorConfig.ini");
        if (File.Exists(realCfg)) File.Delete(realCfg); // 清掉上一节 CLI 直跑的配置，让 VM 这次真实写入并断言
        vm.InstallXUnityCommand.Execute(null);
        Check("VM 安装中：XUnityInstallBusy=true、安装命令禁用、取消命令可用、全局 Busy 租约持有",
            vm.XUnityInstallBusy && !vm.InstallXUnityCommand.CanExecute(null) && vm.CancelXUnityInstallCommand.CanExecute(null) && vm.Busy && vm.BusyOwners.Contains("安装 XUnity"),
            $"busy={vm.XUnityInstallBusy} canInstall={vm.InstallXUnityCommand.CanExecute(null)} canCancel={vm.CancelXUnityInstallCommand.CanExecute(null)}");
        var reentry = await vm.InstallXUnityAsync();
        Check("VM 防重入：Busy 中再次调用 InstallXUnityAsync 直接返回 null（不启动第二个安装）", reentry is null && vm.XUnityInstallBusy, reentry is null ? "null" : "非null");
        await WaitUntil(() => !vm.XUnityInstallBusy && !vm.Busy && !vm.InstallXUnityCommand.IsRunning, 20000, "真实 CLI 安装收尾");
        Check("VM 真实 CLI 安装成功：状态显示成功并提示重启，全局状态同步",
            vm.XUnityInstallStatus.Contains("安装完成") && vm.XUnityInstallStatus.Contains("重启") && vm.StatusText.Contains("XUnity 安装完成") && !vm.XUnityInstallStatus.Contains("输出尾部"),
            vm.XUnityInstallStatus);
        Check("VM 成功：真实 CLI 写入假游戏 AutoTranslatorConfig.ini（端口 9123 / 字体），日志尾行含完成输出",
            File.Exists(realCfg) && File.ReadAllText(realCfg).Contains("ServiceUrl=http://127.0.0.1:9123/") && vm.XUnityInstallLogTail.Contains("安装完成") && vm.XUnityInstallLogTail.Contains("[gtbox] 开始安装 XUnity：Fake Unity Mono"),
            $"cfg={File.Exists(realCfg)} tailLines={vm.XUnityInstallLogTail.Split('\n').Length} bytes={Encoding.UTF8.GetByteCount(vm.XUnityInstallLogTail)}");
        Check("VM 收尾：Busy/取消禁用、安装重新可用、取消命令禁用、Ui 未被后端擅自弹窗",
            !vm.XUnityInstallBusy && !vm.Busy && vm.InstallXUnityCommand.CanExecute(null) && !vm.CancelXUnityInstallCommand.CanExecute(null) && vm.InstallXUnityCommand.CanExecute(null) && ui.Confirms.Count == 0 && ui.Infos.Count == 0 && ui.Errors.Count == 0,
            $"busy={vm.XUnityInstallBusy} canInstall={vm.InstallXUnityCommand.CanExecute(null)} confirms={ui.Confirms.Count}");
        var logText = Directory.Exists(AppPaths.LogsDir) ? string.Join("\n", Directory.GetFiles(AppPaths.LogsDir, "gtbox-*.log").Select(File.ReadAllText)) : "";
        Check("日志：Log.Info 记录安装开始/命令/完成（写入数据目录 logs）",
            logText.Contains("XUnity 安装开始：Fake Unity Mono") && logText.Contains("XUnity 安装命令：") && logText.Contains("XUnity 安装完成") && (logText.Contains(" --cli xunity --install ") || logText.Contains(" xunity --install ")),
            $"logChars={logText.Length}; " + (logText.Contains("XUnity 安装开始：Fake Unity Mono") ? "start=1 " : "start=0 ") + (logText.Contains("XUnity 安装命令：") ? "cmd=1 " : "cmd=0 ") + (logText.Contains("XUnity 安装完成") ? "done=1 " : "done=0 ") + (logText.Contains(" xunity --install ") ? "arg=1" : "arg=0") + " :: " + logText.Replace("\r", "").Replace("\n", " / "));

        // mock CLI：flood 输出 → VM 尾行与参数透传
        UseMockCli("flood");
        if (File.Exists(_argvLog)) File.Delete(_argvLog);
        var rFlood = await vm.InstallXUnityAsync();
        var argv = File.Exists(_argvLog) ? File.ReadAllLines(_argvLog, Utf8) : Array.Empty<string>();
        var vmLines = vm.XUnityInstallLogTail.Split('\n');
        Check("VM 透传参数给子进程（mock gtbox-cli 记录的 argv 与计划一致）",
            argv.SequenceEqual(expectedMockArgs), string.Join(" | ", argv));
        Check("VM 刷屏安装：成功且内存尾行仍 ≤200 行 / ≤8192 字节，最后一行保留",
            rFlood is { Succeeded: true } && rFlood.Tail.EndsWith("[mock-cli] line-0600-end", StringComparison.Ordinal) && vmLines.Length <= 200 && Encoding.UTF8.GetByteCount(vm.XUnityInstallLogTail) <= 8192 && vm.XUnityInstallLogTail.Contains("line-0600-end") && vm.XUnityInstallStatus.Contains("安装完成"),
            $"vac={Encoding.UTF8.GetByteCount(vm.XUnityInstallLogTail)} vmLines={vmLines.Length} vmBytes={Encoding.UTF8.GetByteCount(vm.XUnityInstallLogTail)} childLines={rFlood?.Tail.Split('\n').Length} ok={rFlood?.Succeeded} end={rFlood?.Tail.EndsWith("[mock-cli] line-0600-end", StringComparison.Ordinal)} vmStart={(vm.XUnityInstallLogTail.Length > 30 ? vm.XUnityInstallLogTail[..30].Replace("\n", "\\n") : vm.XUnityInstallLogTail)} vmContainsEnd={vm.XUnityInstallLogTail.Contains("line-0600-end")} childBytes={Encoding.UTF8.GetByteCount(rFlood?.Tail ?? "")}");

        // mock CLI：失败退出码 2 → 状态含错误摘要 + 输出尾部
        UseMockCli("fail", 2);
        var rFail = await vm.InstallXUnityAsync();
        Check("VM 非 0 退出（2）：状态为错误摘要（退出码 2 + 输出尾部 ERR-SENTINEL），Busy 释放、命令恢复可用",
            rFail is { Succeeded: false, ExitCode: 2 } && vm.XUnityInstallStatus.Contains("退出码 2") && vm.XUnityInstallStatus.Contains("输出尾部") && vm.XUnityInstallStatus.Contains("ERR-SENTINEL-尾部") && vm.XUnityInstallLogTail.Contains("ERR-SENTINEL-尾部") && vm.StatusText.Contains("失败") && !vm.XUnityInstallBusy && !vm.Busy && vm.InstallXUnityCommand.CanExecute(null) && !vm.CancelXUnityInstallCommand.CanExecute(null),
            $"exit={rFail?.ExitCode} status={vm.XUnityInstallStatus.Replace("\n", " / ")}");

        // mock CLI：IL2CPP 拒绝（退出码 3）经 VM 展示
        vm.SelectedGame = il2Game;
        await Task.Delay(80);
        UseMockCli("il2cpp", 3);
        var rIl2 = await vm.InstallXUnityAsync();
        Check("VM IL2CPP 关闭时安装被拒绝（退出码 3）：状态含可读 IL2CPP 提示与输出尾部，游戏目录未被写入",
            rIl2 is { Succeeded: false, ExitCode: 3 } && vm.XUnityInstallStatus.Contains("退出码 3") && vm.XUnityInstallStatus.Contains("IL2CPP") && vm.XUnityInstallStatus.Contains("输出尾部") && vm.XUnityInstallStatus.Contains("允许自动安装 IL2CPP 修改器") && !File.Exists(Path.Combine(il2Pre, "BepInEx", "config", "AutoTranslatorConfig.ini")),
            vm.XUnityInstallStatus.Split('\n')[0]);
        var il2Argv = File.Exists(_argvLog) ? File.ReadAllLines(_argvLog, Utf8) : Array.Empty<string>();
        Check("VM IL2CPP：子进程实收 --no-il2cpp-auto（即使外部 CLI 设置不同也以 GUI 为准）", il2Argv.Length > 0 && il2Argv[^1] == "--no-il2cpp-auto" && !il2Argv.Contains("--il2cpp-auto"), il2Argv.Length > 0 ? il2Argv[^1] : "(无)");

        // mock CLI：sleep → 经 VM 取消命令取消
        vm.SelectedGame = monoGame;
        await Task.Delay(80);
        UseMockCli("sleep");
        var runTask = vm.InstallXUnityAsync();
        await WaitUntil(() => vm.XUnityInstallBusy && vm.XUnityInstallLogTail.Contains("[mock-cli] started"), 8000, "mock 缓慢安装已启动");
        Check("VM 取消前：安装中、取消可用、安装命令禁用、状态为正在安装",
            vm.XUnityInstallBusy && vm.CancelXUnityInstallCommand.CanExecute(null) && !vm.InstallXUnityCommand.CanExecute(null) && vm.XUnityInstallStatus == "正在安装 XUnity…" && vm.XUnityInstallLogTail.Contains("[mock-cli] args=xunity | --install | --game"),
            vm.XUnityInstallStatus);
        var swCancel = Stopwatch.StartNew();
        vm.CancelXUnityInstallCommand.Execute(null);
        Check("VM 取消命令：立即进入正在取消状态", vm.XUnityInstallStatus == "正在取消 XUnity 安装…" || vm.XUnityInstallStatus.Contains("已取消"), vm.XUnityInstallStatus);
        var runDone = await WaitAsync(runTask, 8000);
        swCancel.Stop();
        var rCancel = runDone ? await runTask : null;
        Check("VM 取消：快速结束（<5s）、返回 Cancelled、状态为已取消、Busy 释放、取消命令禁用、安装恢复可用",
            runDone && swCancel.ElapsedMilliseconds < 5000 && rCancel is { Cancelled: true, Succeeded: false } && vm.XUnityInstallStatus.Contains("已取消安装") && vm.XUnityInstallStatus.Contains("游戏目录可能已写入部分文件") && vm.StatusText.Contains("已取消") && !vm.XUnityInstallBusy && !vm.Busy && !vm.CancelXUnityInstallCommand.CanExecute(null) && vm.InstallXUnityCommand.CanExecute(null) && vm.XUnityInstallLogTail.Contains("[mock-cli] started"),
            $"done={runDone} ms={swCancel.ElapsedMilliseconds} status={(runDone ? vm.XUnityInstallStatus.Replace("\n", " / ") : "(未返回)")}");
        if (!runDone) { try { await runTask.WaitAsync(TimeSpan.FromSeconds(1)); } catch { } }

        // 切换游戏时清空上轮状态/日志（不在安装中）
        vm.SelectedGame = il2Game;
        await Task.Delay(80);
        Check("VM 切换游戏：清空上次状态与日志尾行，恢复“尚未安装”", vm.XUnityInstallStatus == "尚未安装" && vm.XUnityInstallLogTail == "" && vm.InstallXUnityCommand.CanExecute(null) && vm.BuildXUnityInstallPlan(_mockCli)!.Arguments[^1] == "--no-il2cpp-auto", vm.XUnityInstallStatus);

        // 真实 CLI + IL2CPP 开关打开：预装假 BepInEx/XUnity 时跳过下载，仅补配置成功
        UseRealCli();
        vm.AllowIl2CppAutoInstall = true;
        var rIl2Real = await vm.InstallXUnityAsync();
        var cfgIl2Real = Path.Combine(il2Pre, "BepInEx", "config", "AutoTranslatorConfig.ini");
        Check("VM 允许 IL2CPP 自动安装 + 真实 CLI（假游戏已预装 → 无下载）：退出码 0 并写入配置",
            rIl2Real is { Succeeded: true, ExitCode: 0 } && File.Exists(cfgIl2Real) && vm.XUnityInstallStatus.Contains("安装完成") && !vm.XUnityInstallStatus.Contains("输出尾部"),
            $"exit={rIl2Real?.ExitCode} cfg={File.Exists(cfgIl2Real)} status={vm.XUnityInstallStatus}");
        vm.AllowIl2CppAutoInstall = false;
        UseMockCli("ok");
        SetEnv(XUnityInstallRunner.SelfExeEnvVar, _mockCli);
    }
}
