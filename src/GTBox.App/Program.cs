using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Runtime;

namespace GTBox.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        EncodingHelper.Register();
        try { AppPaths.Initialize(); }
        catch (Exception ex)
        {
            if (System.Windows.Application.Current is null)
                    MessageBox.Show("初始化数据目录失败：" + ex.Message, "GTBox", MessageBoxButton.OK, MessageBoxImage.Error);
                else ThemedDialog.Error(null, "初始化数据目录失败：" + ex.Message);
            return 1;
        }

        if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
            return SelfTest.Run(args);

        if (args.Length > 1 && args[0].Equals("--cli", StringComparison.OrdinalIgnoreCase))
        {
            // Round140 GUI 真机发现：GTBox.exe --cli 的 stdout 默认是系统 ANSI/OEM 代码页（中文为 GBK），
            // 而 GUI 的 XUnity 安装/一键准备 runner 按 UTF-8 读取子进程输出，导致日志尾部中文乱码。
            // 与 gtbox-cli.exe 保持一致：--cli 模式统一 UTF-8 输出（无 BOM）。
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            if (!string.IsNullOrEmpty(AppPaths.InitializeWarning))
                Console.Error.WriteLine("[警告] " + AppPaths.InitializeWarning);
            // OCR 兜底通道要用 WinRT + 截图，实现在 App 项目里，所以在这里先分发
            if (args.Length > 1 && args[1].Equals("ocr", StringComparison.OrdinalIgnoreCase))
                return CommandLine.OcrCommand.Run(args);
            return Cli.Run(args);
        }

        if (args.Any(a => a.Equals("--version", StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine("GTBox " + UpdateService.CurrentVersion.ToString(3));
            return 0;
        }

        var app = new App();
        app.InitializeComponent();
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Error("未处理异常：" + e.Exception);
            if (System.Windows.Application.Current is null)
                    MessageBox.Show("发生未处理的错误：\n" + e.Exception.Message, "GTBox");
                else ThemedDialog.Error(null, "发生未处理的错误：\n" + e.Exception.Message + "\n\n详情已写入日志：" + AppPaths.LogsDir);
            e.Handled = true;
        };

        // P2-3：真实命令面板窗口自动化（打开 → 输入过滤 → 回车执行页面跳转 → 退出）
        if (args.Any(a => a.Equals("--palette-test", StringComparison.OrdinalIgnoreCase)))
        {
            var win = new GTBox.App.Views.ConstructivistShellWindow { ShowActivated = true };
            win.Show();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    var vm = (MainViewModel)win.DataContext;
                    var palette = new CommandPalette(vm) { Owner = win };
                    palette.Show();
                    var result = palette.RunAutomationCheck();
                    var text = (result.ok ? "PASS " : "FAIL ") + result.detail;
                    Console.WriteLine(text);
                    try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "palette-test.log"), text, new UTF8Encoding(false)); } catch { }
                    if (!palette.IsVisible) { } else palette.Close();
                }
                catch (Exception ex)
                {
                    var text = "FAIL " + ex.Message;
                    Console.WriteLine(text);
                    try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "palette-test.log"), text, new UTF8Encoding(false)); } catch { }
                }
                win.Close();
                app.Shutdown();
            };
            timer.Start();
            app.Run(win);
            return 0;
        }

        // 新前端界面自检：导出 ConstructivistShellWindow 可视化树与绑定错误（GTBOX_NEWFRONT_PAGE/GLOSSARY_TAB/SETTINGS_SECTION 可指定初始状态）
        if (args.Any(a => a.Equals("--uidump-new", StringComparison.OrdinalIgnoreCase)))
        {
            var sb = new StringBuilder();
            UiDump.AttachBindingTrace(sb);
            var win = new GTBox.App.Views.ConstructivistShellWindow();
            win.Show();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    sb.AppendLine("窗口：" + win.Title + "  " + win.ActualWidth + "x" + win.ActualHeight);
                    sb.AppendLine("页面：" + (win.DataContext as MainViewModel)?.PageIndex);
                    sb.AppendLine(new string('=', 60));
                    sb.Append(UiDump.Dump(win));
                }
                catch (Exception ex) { sb.AppendLine("导出失败：" + ex); }
                var text = sb.ToString();
                try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "uidump-new.log"), text, new UTF8Encoding(false)); } catch { }
                Console.WriteLine("uidump-new written; page=" + (win.DataContext as MainViewModel)?.PageIndex);
                app.Shutdown();
            };
            timer.Start();
            app.Run(win);
            return 0;
        }

        // 界面自检（兼容旧 ui-regression 参数）：旧 MainWindow 已退场；--uidump/--page/--width/--height 现在导出从零新 Shell 的可视化树。
        if (args.Any(a => a.Equals("--uidump", StringComparison.OrdinalIgnoreCase)))
        {
            var sb = new StringBuilder();
            UiDump.AttachBindingTrace(sb);
            var pageArg = args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase));
            if (pageArg != null && int.TryParse(pageArg[7..], out var pageNo))
                Environment.SetEnvironmentVariable("GTBOX_NEWFRONT_PAGE", Math.Clamp(pageNo, 0, 4).ToString());
            var widthArg = args.FirstOrDefault(a => a.StartsWith("--width=", StringComparison.OrdinalIgnoreCase));
            var heightArg = args.FirstOrDefault(a => a.StartsWith("--height=", StringComparison.OrdinalIgnoreCase));
            int testW = 0, testH = 0;
            if (widthArg != null) int.TryParse(widthArg["--width=".Length..], out testW);
            if (heightArg != null) int.TryParse(heightArg["--height=".Length..], out testH);
            var win = new GTBox.App.Views.ConstructivistShellWindow { ShowActivated = true };
            win.Show();
            if (testW > 0 || testH > 0)
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (testW > 0) win.Width = Math.Max(win.MinWidth, Math.Min(4000, testW));
                    if (testH > 0) win.Height = Math.Max(win.MinHeight, Math.Min(3000, testH));
                    win.UpdateLayout();
                }), DispatcherPriority.ApplicationIdle);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    sb.AppendLine("窗口：" + win.Title + "  " + win.ActualWidth + "x" + win.ActualHeight);
                    sb.AppendLine(new string('=', 60));
                    sb.Append(UiDump.Dump(win));
                }
                catch (Exception ex) { sb.AppendLine("导出失败：" + ex); }
                var text = sb.ToString();
                try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "uidump.log"), text, new UTF8Encoding(false)); } catch { }
                Console.WriteLine("uidump(new shell) written; page=" + (win.DataContext as MainViewModel)?.PageIndex);
                app.Shutdown();
            };
            timer.Start();
            app.Run(win);
            return 0;
        }

        // 运行时宿主自测：--hosttest=<gameId>（需要 GTBOX_DATA_DIR 里有对应游戏与项目），
        // 窗口加载完注入翻译后，按 GTBOX_HOSTTEST_SHOT 截图并自动退出。
        var hostArg = args.FirstOrDefault(a => a.StartsWith("--hosttest=", StringComparison.OrdinalIgnoreCase));
        if (hostArg != null)
        {
            var shot = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
            try
            {
                var gameId = hostArg["--hosttest=".Length..];
                var libPath = Path.Combine(AppPaths.DataDir, "library.json");
                var games = File.Exists(libPath)
                    ? System.Text.Json.JsonSerializer.Deserialize<List<GTBox.Core.Models.GameEntry>>(
                        File.ReadAllText(libPath),
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    : null;
                var game = games?.FirstOrDefault(g => g.Id == gameId);
                if (game is null) { Console.WriteLine("找不到游戏：" + gameId); return 3; }
                var plan = GTBox.Core.Runtime.RuntimeHostPlanner.Plan(game);
                var project = GTBox.Core.Storage.ProjectStore.Load(gameId);
                var host = new RuntimeHostWindow(game, project, plan);
                app.Run(host);
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText((shot ?? "hosttest") + ".err", ex.ToString()); } catch { }
                Console.WriteLine("宿主自测失败：" + ex.Message);
                return 4;
            }
        }

        // Electron 附加自测：--electronhosttest=<gameId>（GTBOX_HOSTTEST_SHOT 截图后退出）
        var ehostArg = args.FirstOrDefault(a => a.StartsWith("--electronhosttest=", StringComparison.OrdinalIgnoreCase));
        if (ehostArg != null)
        {
            var shot = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
            try
            {
                var gameId = ehostArg["--electronhosttest=".Length..];
                var libPath = Path.Combine(AppPaths.DataDir, "library.json");
                var games = File.Exists(libPath)
                    ? System.Text.Json.JsonSerializer.Deserialize<List<GTBox.Core.Models.GameEntry>>(
                        File.ReadAllText(libPath),
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    : null;
                var game = games?.FirstOrDefault(g => g.Id == gameId);
                if (game is null) { Console.WriteLine("找不到游戏：" + gameId); return 3; }
                var project = GTBox.Core.Storage.ProjectStore.Load(gameId);
                var dict = GTBox.Core.Runtime.RuntimeDictionary.FromSegments(project?.Segments ?? new List<GTBox.Core.Models.Segment>());
                var port = GTBox.Core.Runtime.ElectronRuntimeSession.FreePort();
                var session = GTBox.Core.Runtime.ElectronRuntimeSession
                    .StartAsync(game, port, TimeSpan.FromSeconds(90)).GetAwaiter().GetResult();
                session.InjectAsync(dict).GetAwaiter().GetResult();
                System.Threading.Thread.Sleep(1500);
                var stats = session.StatsAsync().GetAwaiter().GetResult();

                // 输入回归：点第一个可点元素，看 DOM 文本是否有可观测变化
                var clickInfo = "未点击";
                try
                {
                    var before = (session.Cdp.EvaluateStringAsync(
                        "(document.body.innerText||'').replace(/\\s+/g,' ').slice(0,80)").GetAwaiter().GetResult() ?? "").Trim();
                    var rectJson = session.Cdp.EvaluateStringAsync(
                        "(() => { const el=document.querySelector('button, a, [role=button]'); if(!el) return ''; const r=el.getBoundingClientRect(); return JSON.stringify({x:r.left+r.width/2,y:r.top+r.height/2,t:(el.innerText||'').trim().slice(0,20)}); })()")
                        .GetAwaiter().GetResult() ?? "";
                    if (string.IsNullOrWhiteSpace(rectJson))
                    {
                        clickInfo = "没找到可点元素";
                    }
                    else
                    {
                        var rj = System.Text.Json.Nodes.JsonNode.Parse(rectJson)!.AsObject();
                        var x = rj["x"]!.GetValue<double>();
                        var y = rj["y"]!.GetValue<double>();
                        var label = rj["t"]?.GetValue<string>() ?? "";
                        foreach (var type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
                        {
                            var p = new System.Text.Json.Nodes.JsonObject
                            {
                                ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = "left", ["clickCount"] = 1
                            };
                            session.Cdp.SendAsync("Input.dispatchMouseEvent", p).GetAwaiter().GetResult();
                        }
                        System.Threading.Thread.Sleep(1500);
                        var after = (session.Cdp.EvaluateStringAsync(
                            "(document.body.innerText||'').replace(/\\s+/g,' ').slice(0,80)").GetAwaiter().GetResult() ?? "").Trim();
                        clickInfo = (after != before ? "有变化" : "无变化") + $"（点「{label}」）before=«{before}» after=«{after}」";
                    }
                }
                catch (Exception ex) { clickInfo = "点击失败：" + ex.Message; }

                if (!string.IsNullOrWhiteSpace(shot))
                {
                    session.ScreenshotAsync(shot).GetAwaiter().GetResult();
                    File.WriteAllText(shot + ".log", "OK\n" + session.PageUrl + "\n交互：" + clickInfo + "\n" + stats, new UTF8Encoding(false));
                }
                Console.WriteLine("electron hosttest ok: " + session.PageUrl + " | " + clickInfo + " | " + stats);
                session.StopAsync(killGame: true).GetAwaiter().GetResult();
                session.DisposeAsync().AsTask().GetAwaiter().GetResult();
                return 0;
            }
            catch (Exception ex)
            {
                try { if (!string.IsNullOrWhiteSpace(shot)) File.WriteAllText(shot + ".log", "FAIL " + ex); } catch { }
                Console.WriteLine("electron hosttest failed: " + ex.Message);
                return 4;
            }
        }

        // T3-A 自测：--cdphosttest=<gameId>（走产品 ElectronHostController 的 MV/MZ 原 exe CDP 注入 + 悬浮层“修改”页快速修改器；
        // 外部用 UIA 真实点击悬浮层按钮；关闭悬浮层或 GTBOX_HOSTTEST_TIMEOUT_SEC 超时后退出）
        var cdpHostArg = args.FirstOrDefault(a => a.StartsWith("--cdphosttest=", StringComparison.OrdinalIgnoreCase));
        if (cdpHostArg != null)
        {
            var gameId = cdpHostArg["--cdphosttest=".Length..];
            var libPath = Path.Combine(AppPaths.DataDir, "library.json");
            var games = File.Exists(libPath)
                ? System.Text.Json.JsonSerializer.Deserialize<List<GTBox.Core.Models.GameEntry>>(
                    File.ReadAllText(libPath),
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                : null;
            var game = games?.FirstOrDefault(g => g.Id == gameId);
            if (game is null) { Console.WriteLine("找不到游戏：" + gameId); return 3; }
            var project = GTBox.Core.Storage.ProjectStore.Load(gameId);
            var timeoutSec = 240;
            if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_TIMEOUT_SEC"), out var tsec) && tsec > 0) timeoutSec = tsec;
            var ctl = new ElectronHostController(game, project);
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            ctl.Start();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) =>
            {
                if (ctl.IsClosed || sw.Elapsed.TotalSeconds > timeoutSec)
                {
                    timer.Stop();
                    Console.WriteLine("cdphosttest exit: closed=" + ctl.IsClosed + " elapsed=" + sw.Elapsed.TotalSeconds.ToString("0.0"));
                    app.Shutdown();
                }
            };
            timer.Start();
            app.Run();
            return 0;
        }

        // T3-C 原型自测：--cdpembedhosttest=<gameId>（MZ CDP 注入 + 原 exe 窗口嵌入统一宿主 CdpEmbedHostWindow；
        // 关闭宿主窗口即结束本次启动的游戏进程）
        var cdpEmbedArg = args.FirstOrDefault(a => a.StartsWith("--cdpembedhosttest=", StringComparison.OrdinalIgnoreCase));
        if (cdpEmbedArg != null)
        {
            var gameId = cdpEmbedArg["--cdpembedhosttest=".Length..];
            var libPath = Path.Combine(AppPaths.DataDir, "library.json");
            var games = File.Exists(libPath)
                ? System.Text.Json.JsonSerializer.Deserialize<List<GTBox.Core.Models.GameEntry>>(
                    File.ReadAllText(libPath),
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                : null;
            var game = games?.FirstOrDefault(g => g.Id == gameId);
            if (game is null) { Console.WriteLine("找不到游戏：" + gameId); return 3; }
            var project = GTBox.Core.Storage.ProjectStore.Load(gameId);
            var win = new CdpEmbedHostWindow(game, project);
            app.Run(win);
            return 0;
        }

        // 原生嵌入自测：--embedhosttest=<gameId>（GTBOX_HOSTTEST_SHOT 截图后退出）
        var embedArg = args.FirstOrDefault(a => a.StartsWith("--embedhosttest=", StringComparison.OrdinalIgnoreCase));
        if (embedArg != null)
        {
            var shot0 = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
            void Mark(string s) { try { if (!string.IsNullOrWhiteSpace(shot0)) File.AppendAllText(shot0 + ".trace", s + Environment.NewLine); } catch { } }
            try
            {
                Mark("branch start");
                var gameId = embedArg["--embedhosttest=".Length..];
                var libPath = Path.Combine(AppPaths.DataDir, "library.json");
                var games = File.Exists(libPath)
                    ? System.Text.Json.JsonSerializer.Deserialize<List<GTBox.Core.Models.GameEntry>>(
                        File.ReadAllText(libPath),
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    : null;
                var game = games?.FirstOrDefault(g => g.Id == gameId);
                if (game is null) { Console.WriteLine("找不到游戏：" + gameId); return 3; }
                Mark("creating window");
                var host = new NativeHostWindow(game, null, null, autoTest: true);
                Mark("window created, running");
                app.Run(host);
                Mark("app.Run returned");
                return 0;
            }
            catch (Exception ex)
            {
                Mark("FAIL " + ex);
                Console.WriteLine("原生嵌入自测失败：" + ex.Message);
                return 4;
            }
        }

        // 运行时宿主自测（独立窗口）：--inlinetest=<gameId>（GTBOX_HOSTTEST_SHOT 截图后退出）
        var inlineArg = args.FirstOrDefault(a => a.StartsWith("--inlinetest=", StringComparison.OrdinalIgnoreCase));
        if (inlineArg != null)
        {
            var shot = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
            try
            {
                var gameId = inlineArg["--inlinetest=".Length..];
                var libPath = Path.Combine(AppPaths.DataDir, "library.json");
                var games = File.Exists(libPath)
                    ? System.Text.Json.JsonSerializer.Deserialize<List<GTBox.Core.Models.GameEntry>>(
                        File.ReadAllText(libPath),
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    : null;
                var game = games?.FirstOrDefault(g => g.Id == gameId);
                if (game is null) { Console.WriteLine("找不到游戏：" + gameId); return 3; }
                var project = GTBox.Core.Storage.ProjectStore.Load(gameId);
                var plan = GTBox.Core.Runtime.RuntimeHostPlanner.Plan(game);
                var win = new RuntimeHostWindow(game, project, plan);
                app.Dispatcher.InvokeAsync(async () =>
                {
                    // 无 GTBOX_HOSTTEST_SHOT 时不自动等待/退出：--inlinetest 可作为人工真机验收窗口保持打开。
                    if (string.IsNullOrWhiteSpace(shot)) return;
                    try
                    {
                        await Task.Delay(7000);
                        if (!string.IsNullOrWhiteSpace(shot))
                        {
                            GTBox.App.ScreenCapture.SaveWindow(
                                new System.Windows.Interop.WindowInteropHelper(win).Handle, shot);
                            // 窗口自己的自测钩子（RuntimeHostWindow.AutoTestAsync）会写一份带统计的 .log；
                            // 这里只在它没写出来时才补一份最简的，绝不覆盖——否则注入结果（bitmapPatched/hits）就丢了。
                            var richLog = shot + ".log";
                            for (int i = 0; i < 60 && !File.Exists(richLog); i++) await Task.Delay(1000);
                            if (!File.Exists(richLog))
                                File.WriteAllText(richLog, "OK(no window log)\ngame=" + game.DisplayTitle, new UTF8Encoding(false));
                        }
                    }
                    catch (Exception ex)
                    {
                        try { if (!string.IsNullOrWhiteSpace(shot)) File.WriteAllText(shot + ".log", "FAIL " + ex); } catch { }
                    }
                    finally { if (!string.IsNullOrWhiteSpace(shot)) app.Shutdown(); }
                });
                app.Run(win);
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("独立窗口自测失败：" + ex.Message);
                return 4;
            }
        }

    if (args.Any(a => a.Equals("--new-overlay-runtime-preview", StringComparison.OrdinalIgnoreCase)))
    {
        // 新运行时覆盖层冒烟预览：真实新窗口+新面板，使用演示回调，不启动游戏宿主。
        var actions = new List<HostOverlayAction>
        {
            new() { Label = "启动游戏", Category = "run", Visual = "primary", Toast = "已请求启动游戏（预览）" },
            new() { Label = "重新注入", Category = "run", Toast = "已请求重新注入（预览）" },
            new() { Label = "停止宿主", Category = "run", Visual = "danger", Confirm = "停止当前游戏宿主？（预览）" },
            new() { Label = "复制诊断", Category = "state", Toast = "诊断已复制（预览）" },
            new() { Label = "完整修改器", Category = "cheat", Enabled = false, DisabledReason = "预览：完整修改器待接入 04H" }
        };
        var win = new ConstructivistHostOverlayWindow(new ConstructivistOverlayPreviewAnchor(),
            "preview", "星露谷物语 · 新覆盖层预览", "运行时宿主 · MV · 内嵌",
            () => actions,
            () => "游戏进程运行中 · 注入就绪",
            () => "玩家：生命 100/100 · 等级 12\n地图：农场（12, 3）\n注入：成功 12:34:56\n最后错误：无",
            () => "[12:34:56] 宿主已连接\n[12:34:57] 文本翻译注入成功\n[12:34:58] 玩家进入农场",
            () => "GTBox 诊断摘要：MV / 内嵌 / 注入成功",
            () => "等级/经验 可调\n移速 ×2 可切换\n战斗失败：关闭",
            () => new RuntimeMapSnapshot
            {
                Ok = true, Name = "农场", MapId = 1, Width = 6, Height = 4, PlayerX = 2, PlayerY = 1, PlayerDirection = 6,
                Cells = new string('1', 24),
                Events = new List<RuntimeMapEvent>
                {
                    new() { Id = 1, Name = "村长", X = 4, Y = 2, CanTrigger = true, Trigger = 0 },
                    new() { Id = 2, Name = "宝箱", X = 1, Y = 3, CanTrigger = false, Trigger = 1 }
                }
            },
            async (x, y) => { await Task.Delay(80); return (true, $"已传送到 ({x},{y})（预览）"); },
            async action => { await Task.Delay(60); return (true, $"已执行 {action}（预览）"); },
            async () => { await Task.Yield(); return new RuntimeModifierState { Ok = true, HasActor = true, ActorName = "亚历克斯", Level = 12, Exp = 3456, MaxLevel = 99, GameSpeed = 2, InBattle = false, ModifiedCount = 3 }; });
        app.Run(win);
    }
    else if (args.Any(a => a.Equals("--new-overlay-live-map-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayLiveMapPreviewWindow());
        else if (args.Any(a => a.Equals("--new-overlay-mini-map-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayMiniMapPreviewWindow());
        else if (args.Any(a => a.Equals("--new-overlay-cheat-common-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayCheatCommonPreviewWindow());
        else if (args.Any(a => a.Equals("--new-overlay-map-events-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayMapEventsPreviewWindow());
        else if (args.Any(a => a.Equals("--new-overlay-help-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayHelpPreviewWindow());
        else if (args.Any(a => a.Equals("--new-overlay-run-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayRunPreviewWindow());
        else if (args.Any(a => a.Equals("--new-overlay-modifier-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayModifierPreviewWindow());
        else if (args.Any(a => a.Equals("--new-overlay-edge-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayEdgePreviewWindow());
        else if (args.Any(a => a.Equals("--new-overlay-preview", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistOverlayPreviewWindow());
        else if (args.Any(a => a.Equals("--new-frontend", StringComparison.OrdinalIgnoreCase)))
            app.Run(new GTBox.App.Views.ConstructivistShellWindow());
        else
            // 自 2026-12-17 起唯一主入口为从零新建的新前端；旧 MainWindow 已删除。
            app.Run(new GTBox.App.Views.ConstructivistShellWindow());
        return 0;
    }
}
