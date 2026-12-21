using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace LauncherEmbedTests;

/// <summary>
/// NativeEmbedSession 启动器接管/清理的进程级回归（不启动 GTBox 界面）：
/// 用 fake/FakeLauncher 的隔离临时目录覆盖同 exe 子进程、子目录 exe、延迟出现进程、无窗僵尸、单次重试、
/// 既有同根进程与 AdoptedExisting 不误杀、取消清理。真实 GUI/游戏验证由 run-real.ps1 负责。
/// </summary>
internal static class Program
{
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hWnd);

    private static int _pass, _fail;
    private static readonly List<string> Output = new();
    private static readonly object Gate = new();
    private static readonly StringBuilder GtLog = new();
    private static string _root = "";
    private static string _evidence = "";
    private static string _fakeExe = "";
    private static string _currentLog = "";

    private static void Line(string s)
    {
        lock (Gate) { Output.Add(s); Console.WriteLine(s); }
    }

    private static void Check(bool ok, string name, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Line((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " :: " + detail : ""));
    }

    private static void StartTest(string name)
    {
        Line("");
        Line("=== " + name + " ===");
        lock (Gate) GtLog.Clear();
    }

    private static void FinishTest(string name)
    {
        Directory.CreateDirectory(Path.Combine(_evidence, "unit"));
        try { if (File.Exists(_currentLog)) File.Copy(_currentLog, Path.Combine(_evidence, "unit", name + ".fake.log"), true); } catch { }
        try { lock (Gate) File.WriteAllText(Path.Combine(_evidence, "unit", name + ".gtbox.log"), GtLog.ToString(), new UTF8Encoding(false)); } catch { }
    }

    private static string NewGame(string name, out string exe)
    {
        var dir = Path.Combine(_root, "games", name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(Path.GetDirectoryName(_fakeExe)!))
            File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), true);
        exe = Path.Combine(dir, "FakeLauncher.exe");
        var log = Path.Combine(_root, "runner-logs", name + ".fake.log");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        if (File.Exists(log)) File.Delete(log);
        Environment.SetEnvironmentVariable("FAKE_LOG", log);
        _currentLog = log;
        return dir;
    }

    private static GameEntry Entry(string name, string dir, string exe) => new()
    {
        Id = "fake-" + name, ExePath = exe, RootDir = dir, EngineId = "generic", EngineName = "Fake", Title = name
    };

    private static List<string> ReadLog(string path)
        => File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();

    private static List<(int pid, string line)> RoleLines(List<string> lines, string rolePrefix)
    {
        var result = new List<(int, string)>();
        foreach (var l in lines)
        {
            var idx = l.IndexOf(" role=", StringComparison.Ordinal);
            if (idx < 0) continue;
            var rest = l[(idx + 6)..];
            if (!rest.StartsWith(rolePrefix, StringComparison.Ordinal)) continue;
            var pidTag = rest.IndexOf(" pid=", StringComparison.Ordinal);
            if (pidTag < 0) continue;
            var num = rest[(pidTag + 5)..];
            var sp = num.IndexOf(' ');
            if (sp >= 0) num = num[..sp];
            if (int.TryParse(num, out var pid)) result.Add((pid, l));
        }
        return result;
    }

    private static List<(int pid, string path)> GameProcsUnder(string dir)
    {
        var prefix = Path.GetFullPath(dir).TrimEnd('\\') + '\\';
        var list = new List<(int, string)>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                var path = p.MainModule?.FileName;
                if (path is not null && Path.GetFullPath(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    list.Add((p.Id, path));
            }
            catch { }
            finally { try { p.Dispose(); } catch { } }
        }
        return list;
    }

    private static async Task<bool> WaitNoGameProcs(string dir, int ms, int[]? exclude = null)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            var list = GameProcsUnder(dir);
            if (exclude is not null) list = list.Where(x => !exclude.Contains(x.pid)).ToList();
            if (list.Count == 0) return true;
            await Task.Delay(150);
        }
        return false;
    }

    private static async Task<bool> WaitUntil(Func<bool> cond, int ms, int stepMs = 100)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            if (cond()) return true;
            await Task.Delay(stepMs);
        }
        return cond();
    }

    private static string ProcsText(string dir)
        => string.Join(", ", GameProcsUnder(dir).Select(x => x.pid + ":" + Path.GetFileName(x.path)));

    private static async Task TestLauncherSameExe()
    {
        const string test = "launcher-same-exe-embed-close";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        using var host = new StaHost("Harness Host");
        NativeEmbedSession? s = null;
        try
        {
            var sw = Stopwatch.StartNew();
            s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(20), default,
                "--mode=handoff --delay-ms=800 --child-title=\"Fake Launcher Child Game\"");
            sw.Stop();
            Check(s.TookOverLauncherChild, "同 exe 启动器：接管新出现的子进程", $"elapsed={sw.ElapsedMilliseconds}ms");
            Check(!s.RetriedLaunch, "同 exe 启动器：未走单实例重试");
            Check(s.LauncherPid > 0 && s.LauncherPid != s.Process.Id, "LauncherPid 记录 root，session.Process 是子进程", $"root={s.LauncherPid} target={s.Process.Id}");
            Check(s.GameHwnd != IntPtr.Zero && IsWindowVisible(s.GameHwnd), "取得子进程真实可见 HWND", $"hwnd=0x{s.GameHwnd.ToInt64():X}");
            GetWindowThreadProcessId(s.GameHwnd, out var winPid);
            Check(winPid == (uint)s.Process.Id, "HWND 属于被接管的子进程", $"hwndPid={winPid} sessionPid={s.Process.Id}");
            Check(!s.AdoptedExisting, "不是 AdoptedExisting");
            var lines = ReadLog(_currentLog);
            var roots = RoleLines(lines, "root:");
            var children = RoleLines(lines, "child:");
            Check(roots.Count == 1, "root 只启动一次（不重复启动两轮）", $"rootInvocations={roots.Count}");
            Check(children.Count == 1 && children[0].pid == s.Process.Id, "恰好一个子进程且 PID 一致", $"children={children.Count} childPid={(children.Count > 0 ? children[0].pid : -1)}");
            var (ok, msg) = s.Embed(host.Handle);
            Check(ok && s.IsEmbedded && GetParent(s.GameHwnd) == host.Handle, "子进程窗口可正常嵌入宿主（SetParent）", msg);
            var exited = new ManualResetEventSlim(false);
            s.Process.EnableRaisingEvents = true;
            s.Process.Exited += (_, _) => { try { exited.Set(); } catch { } };
            if (s.Process.HasExited) exited.Set();
            await Task.Delay(700);
            PostMessage(s.GameHwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);
            var gotExit = exited.Wait(6000);
            Check(gotExit, "关闭游戏窗口 → 被接管子进程 Exited（宿主 WatchGameProcess 可自动关宿主）", $"hasExited={s.Process.HasExited}");
            s.Stop(true);
            s.Dispose();
            s = null;
            var gone = await WaitNoGameProcs(dir, 5000);
            Check(gone, "关游戏/清理后 root+child 均无残留", "left=" + ProcsText(dir));
        }
        catch (Exception ex)
        {
            Check(false, "同 exe 启动器测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { s?.Dispose(); } catch { }
            host.Close();
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestLauncherSubdir()
    {
        const string test = "launcher-subdir-child-stop-tree";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        NativeEmbedSession? s = null;
        try
        {
            var sw = Stopwatch.StartNew();
            s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(20), default,
                "--mode=handoff --child-subdir=lib\\win --delay-ms=600 --child-title=\"Fake Subdir Child\"");
            sw.Stop();
            Check(s.TookOverLauncherChild, "子目录 exe 启动器：接管后代子进程", $"elapsed={sw.ElapsedMilliseconds}ms");
            Check(s.Process.Id != s.LauncherPid, "session.Process 指向 lib\\win 子进程", $"root={s.LauncherPid} target={s.Process.Id}");
            string? childPath = null;
            try { childPath = s.Process.MainModule?.FileName; } catch { }
            Check(childPath is not null && childPath.Contains(Path.Combine("lib", "win"), StringComparison.OrdinalIgnoreCase),
                "接管的真实路径位于同根子目录", childPath ?? "?");
            Check(s.GameHwnd != IntPtr.Zero && IsWindowVisible(s.GameHwnd), "取得子进程可见 HWND");
            var roots = RoleLines(ReadLog(_currentLog), "root:");
            Check(roots.Count == 1 && !s.RetriedLaunch, "root 只启动一次且无重试", $"rootInvocations={roots.Count}");
            var swStop = Stopwatch.StartNew();
            s.Stop(true);
            swStop.Stop();
            var stopMs = swStop.ElapsedMilliseconds;
            s.Dispose();
            s = null;
            var gone = await WaitNoGameProcs(dir, 5000);
            Check(gone, "Stop(killGame=true) 结束已接管子进程与同根进程树，无残留", $"stopElapsed={stopMs}ms left={ProcsText(dir)}");
        }
        catch (Exception ex)
        {
            Check(false, "子目录子进程测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { s?.Dispose(); } catch { }
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestDelayedChild()
    {
        const string test = "launcher-child-appears-after-root-exit";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        NativeEmbedSession? s = null;
        try
        {
            var sw = Stopwatch.StartNew();
            s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(20), default,
                "--mode=handoff-delayed --spawner-delay-ms=1700 --child-title=\"Fake Late Child\"");
            sw.Stop();
            var lines = ReadLog(_currentLog);
            Check(s.TookOverLauncherChild && !s.RetriedLaunch, "root 退出约 1.7s 后才出现的子进程被宽限捕获", $"elapsed={sw.ElapsedMilliseconds}ms");
            Check(RoleLines(lines, "root:").Count == 1 && RoleLines(lines, "spawner").Count == 1 && RoleLines(lines, "child:").Count == 1,
                "中间 shell + 真正子进程各只出现一次", $"root={RoleLines(lines, "root:").Count} spawner={RoleLines(lines, "spawner").Count} child={RoleLines(lines, "child:").Count}");
            Check(s.LauncherPid > 0 && s.Process.Id != s.LauncherPid && s.GameHwnd != IntPtr.Zero && IsWindowVisible(s.GameHwnd),
                "session.Process/HWND 指向后出现的子进程", $"root={s.LauncherPid} target={s.Process.Id} hwnd=0x{s.GameHwnd.ToInt64():X}");
            s.Stop(true);
            s.Dispose();
            s = null;
            Check(await WaitNoGameProcs(dir, 5000), "Stop 清理 root/spawner/child 本次进程", "left=" + ProcsText(dir));
        }
        catch (Exception ex)
        {
            Check(false, "延迟出现子进程测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { s?.Dispose(); } catch { }
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestSelfWindow()
    {
        const string test = "normal-engine-root-keeps-own-window";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        NativeEmbedSession? s = null;
        try
        {
            s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(15), default,
                "--mode=self-window --spawn-helper --title=\"Fake Engine Main Window\"");
            var lines = ReadLog(_currentLog);
            var roots = RoleLines(lines, "root:");
            Check(!s.TookOverLauncherChild && s.LauncherPid == 0 && !s.RetriedLaunch, "普通引擎 root 自己出窗：不误接管子进程");
            Check(roots.Count == 1 && s.Process.Id == roots[0].pid, "session.Process 仍是原 root", $"pid={s.Process.Id}");
            Check(s.GameHwnd != IntPtr.Zero && IsWindowVisible(s.GameHwnd), "取得 root 真实窗口");
            s.Stop(true);
            s.Dispose();
            s = null;
            Check(await WaitNoGameProcs(dir, 5000), "Stop 结束 root 并清掉其辅助子进程，无残留", "left=" + ProcsText(dir));
        }
        catch (Exception ex)
        {
            Check(false, "普通引擎自出窗测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { s?.Dispose(); } catch { }
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestNoWindowChildTimeout()
    {
        const string test = "alive-child-without-window-times-out-and-cleans";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        try
        {
            var sw = Stopwatch.StartNew();
            Exception? caught = null;
            try
            {
                using var s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(6), default,
                    "--mode=handoff --child-no-window");
            }
            catch (Exception ex) { caught = ex; }
            sw.Stop();
            Check(caught is TimeoutException && caught.Message.Contains("启动器子进程已运行"), "存活但不出窗的子进程：等超时并报明确错误", caught?.GetType().Name + " / " + caught?.Message);
            Check(sw.ElapsedMilliseconds >= 5000 && sw.ElapsedMilliseconds < 9500, "存活候选一旦发现就等窗口到 deadline（不再提前重试）", $"elapsed={sw.ElapsedMilliseconds}ms");
            var lines = ReadLog(_currentLog);
            var roots = RoleLines(lines, "root:");
            var children = RoleLines(lines, "child:");
            Check(roots.Count == 1 && children.Count == 1, "超时失败前没有重试/重复子进程", $"root={roots.Count} child={children.Count}");
            Check(await WaitNoGameProcs(dir, 5000), "失败清理掉无窗口子进程，不留孤儿", "left=" + ProcsText(dir));
        }
        catch (Exception ex)
        {
            Check(false, "无窗子进程超时测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestExitZeroRetry()
    {
        const string test = "exit0-no-child-single-retry";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        try
        {
            var sw = Stopwatch.StartNew();
            Exception? caught = null;
            try
            {
                using var s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(25), default, "--mode=exit0");
            }
            catch (Exception ex) { caught = ex; }
            sw.Stop();
            var lines = ReadLog(_currentLog);
            var roots = RoleLines(lines, "root:");
            Check(caught is InvalidOperationException && caught.Message.Contains("exit=0") && caught.Message.Contains("宽限内未发现"), "确认无候选后才报 exit=0 失败", caught?.GetType().Name + " / " + caught?.Message);
            Check(roots.Count == 2, "唯一一次重试：root 恰好启动两次", $"rootInvocations={roots.Count} elapsed={sw.ElapsedMilliseconds}ms");
            Check(await WaitNoGameProcs(dir, 3000), "重试/失败后无残留", "left=" + ProcsText(dir));
        }
        catch (Exception ex)
        {
            Check(false, "exit0 重试测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestExitOneNoRetry()
    {
        const string test = "exit7-no-child-no-retry";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        try
        {
            var sw = Stopwatch.StartNew();
            Exception? caught = null;
            try
            {
                using var s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(3), default, "--mode=exit1");
            }
            catch (Exception ex) { caught = ex; }
            sw.Stop();
            var roots = RoleLines(ReadLog(_currentLog), "root:");
            Check(caught is InvalidOperationException && caught.Message.Contains("exit=7"), "非 0 退出且无候选：报真实退出码", caught?.GetType().Name + " / " + caught?.Message);
            Check(roots.Count == 1, "非 0 快速退出不重试（保持原语义）", $"rootInvocations={roots.Count} elapsed={sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            Check(false, "exit7 测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestBystanderUntouched()
    {
        const string test = "preexisting-same-root-bystander-untouched";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        var bystanderDir = Path.Combine(dir, "bystander");
        Directory.CreateDirectory(bystanderDir);
        foreach (var f in Directory.GetFiles(Path.GetDirectoryName(_fakeExe)!))
            File.Copy(f, Path.Combine(bystanderDir, Path.GetFileName(f)), true);
        Process? bystander = null;
        NativeEmbedSession? s = null;
        try
        {
            var bPsi = new ProcessStartInfo
            {
                FileName = Path.Combine(bystanderDir, "FakeLauncher.exe"),
                WorkingDirectory = bystanderDir,
                Arguments = "--child --no-window --title=\"Bystander Same Root\"",
                UseShellExecute = false
            };
            bystander = Process.Start(bPsi)!;
            await Task.Delay(700);
            var bLines = ReadLog(_currentLog);
            Check(RoleLines(bLines, "child:").Any(x => x.pid == bystander.Id), "预置同根既有进程已启动", $"bystanderPid={bystander.Id}");
            s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(20), default,
                "--mode=handoff --delay-ms=500 --child-title=\"Fake Child With Bystander\"");
            Check(s.TookOverLauncherChild && s.Process.Id != bystander.Id, "新启动的子进程被接管，既有同根 PID 不在候选中", $"target={s.Process.Id} bystander={bystander.Id}");
            s.Stop(true);
            s.Dispose();
            s = null;
            await Task.Delay(300);
            Check(!bystander.HasExited, "Stop 清理本次进程后，启动前已有的同根进程仍存活（不误杀）");
            var left = GameProcsUnder(dir).Select(x => x.pid).ToList();
            Check(left.Count == 1 && left[0] == bystander.Id, "仅既有 bystander 留下，本次 root/child 已清空", "left=" + ProcsText(dir));
        }
        catch (Exception ex)
        {
            Check(false, "既有同根进程不误杀测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { s?.Dispose(); } catch { }
            try { if (bystander is not null && !bystander.HasExited) { bystander.Kill(true); bystander.WaitForExit(3000); } } catch { }
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestAdoptedExistingUntouched()
    {
        const string test = "adopted-existing-never-killed";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        Process? existing = null;
        NativeEmbedSession? s = null;
        try
        {
            existing = Process.Start(new ProcessStartInfo
            {
                FileName = exe, WorkingDirectory = dir, Arguments = "--mode=self-window --title=\"Already Running Game\"", UseShellExecute = false
            })!;
            var visible = await WaitUntil(() => { try { existing.Refresh(); return existing.MainWindowHandle != IntPtr.Zero; } catch { return false; } }, 8000);
            Check(visible, "既有游戏已自行出窗", $"pid={existing.Id}");
            s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(10));
            Check(s.AdoptedExisting && s.Process.Id == existing.Id && !s.TookOverLauncherChild, "StartAsync 走 AdoptedExisting 接管既有实例", $"pid={s.Process.Id}");
            var rootsBefore = RoleLines(ReadLog(_currentLog), "root:").Count;
            s.Stop(true);
            s.Dispose();
            s = null;
            await Task.Delay(500);
            Check(!existing.HasExited, "AdoptedExisting 即使 Stop(true)/Dispose 也绝不被结束");
            Check(RoleLines(ReadLog(_currentLog), "root:").Count == rootsBefore, "接管既有实例不会额外启动 root");
        }
        catch (Exception ex)
        {
            Check(false, "AdoptedExisting 不误杀测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { s?.Dispose(); } catch { }
            try { if (existing is not null && !existing.HasExited) { existing.Kill(true); existing.WaitForExit(3000); } } catch { }
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    private static async Task TestCancelCleanup()
    {
        const string test = "cancel-while-waiting-child-window-cleans";
        StartTest(test);
        var dir = NewGame(test, out var exe);
        var game = Entry(test, dir, exe);
        try
        {
            using var cts = new CancellationTokenSource(900);
            Exception? caught = null;
            try
            {
                using var s = await NativeEmbedSession.StartAsync(game, TimeSpan.FromSeconds(15), cts.Token,
                    "--mode=handoff --delay-ms=5000 --child-title=\"Fake Slow Child\"");
            }
            catch (Exception ex) { caught = ex; }
            Check(caught is OperationCanceledException, "等待子进程出窗期间取消 → OperationCanceledException", caught?.GetType().Name);
            Check(await WaitNoGameProcs(dir, 5000), "取消后本次 root/子进程均被清理", "left=" + ProcsText(dir));
            var lines = ReadLog(_currentLog);
            Check(RoleLines(lines, "root:").Count == 1 && RoleLines(lines, "child:").Count == 1, "取消前未发生重试", $"root={RoleLines(lines, "root:").Count} child={RoleLines(lines, "child:").Count}");
        }
        catch (Exception ex)
        {
            Check(false, "取消清理测试无异常", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            foreach (var p in GameProcsUnder(dir)) { try { Process.GetProcessById(p.pid).Kill(true); } catch { } }
            FinishTest(test);
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        var fakeArg = args.FirstOrDefault(a => a.StartsWith("--fake=", StringComparison.OrdinalIgnoreCase));
        _fakeExe = fakeArg?["--fake=".Length..] ?? @"E:\Downloads\DeepSeek\GTBox\tools\compat-launcher\fake\bin\Release\net10.0-windows\FakeLauncher.exe";
        var rootArg = args.FirstOrDefault(a => a.StartsWith("--root=", StringComparison.OrdinalIgnoreCase));
        _root = rootArg?["--root=".Length..] ?? Path.Combine(Path.GetTempPath(), "gtbox-launcher-embed-unit");
        var evArg = args.FirstOrDefault(a => a.StartsWith("--evidence=", StringComparison.OrdinalIgnoreCase));
        _evidence = evArg?["--evidence=".Length..] ?? Path.Combine(_root, "evidence");
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_evidence);
        if (!File.Exists(_fakeExe)) { Console.Error.WriteLine("找不到 FakeLauncher.exe：" + _fakeExe); return 2; }
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", Path.Combine(_root, "gtbox-data"));
        AppPaths.Initialize();
        Log.Message += line => { lock (Gate) GtLog.AppendLine(line); };

        var onlyArg = args.FirstOrDefault(a => a.StartsWith("--only=", StringComparison.OrdinalIgnoreCase));
        var only = onlyArg?["--only=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
        bool Run(string n) => only.Length == 0 || only.Any(x => n.StartsWith(x, StringComparison.OrdinalIgnoreCase));
        var tests = new (string name, Func<Task> fn)[]
        {
            ("launcher-same-exe", TestLauncherSameExe),
            ("launcher-subdir", TestLauncherSubdir),
            ("launcher-delayed", TestDelayedChild),
            ("self-window", TestSelfWindow),
            ("no-window-timeout", TestNoWindowChildTimeout),
            ("exit0-retry", TestExitZeroRetry),
            ("exit7-no-retry", TestExitOneNoRetry),
            ("bystander", TestBystanderUntouched),
            ("adopted-existing", TestAdoptedExistingUntouched),
            ("cancel", TestCancelCleanup),
        };
        var swAll = Stopwatch.StartNew();
        foreach (var (name, fn) in tests)
        {
            if (!Run(name)) continue;
            try { fn().GetAwaiter().GetResult(); }
            catch (Exception ex) { Check(false, name + " 测试运行异常", ex.ToString()); }
        }
        swAll.Stop();
        Line("");
        Line($"结果：通过 {_pass} / {_pass + _fail}，失败 {_fail}，耗时 {swAll.Elapsed.TotalSeconds:0.0}s");
        Directory.CreateDirectory(_evidence);
        File.WriteAllText(Path.Combine(_evidence, "unit-summary.txt"), string.Join(Environment.NewLine, Output) + Environment.NewLine, new UTF8Encoding(false));
        return _fail == 0 ? 0 : 1;
    }

    /// <summary>在专用 STA 线程上养一个真实 WinForms 宿主窗口，供 session.Embed 的 SetParent 测试使用。</summary>
    private sealed class StaHost : IDisposable
    {
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _ready = new(false);
        private Form? _form;
        public IntPtr Handle { get; private set; }
        public StaHost(string title)
        {
            _thread = new Thread(() =>
            {
                try
                {
                    _form = new Form { Text = title, Width = 1000, Height = 700, StartPosition = FormStartPosition.CenterScreen };
                    _form.Shown += (_, _) => { Handle = _form.Handle; _ready.Set(); };
                    Application.Run(_form);
                }
                catch { try { _ready.Set(); } catch { } }
            }) { IsBackground = true, Name = "StaHost" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            _ready.Wait(5000);
        }
        public void Close()
        {
            try { if (_form is { IsDisposed: false }) _form.BeginInvoke(new Action(() => _form.Close())); } catch { }
            try { _thread.Join(3000); } catch { }
        }
        public void Dispose() => Close();
    }
}
