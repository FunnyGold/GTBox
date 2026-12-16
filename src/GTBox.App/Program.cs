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

        // 界面自检：显示窗口 → 等布局完成 → 导出可视化树 → 退出
        if (args.Any(a => a.Equals("--uidump", StringComparison.OrdinalIgnoreCase)))
        {
            var sb = new StringBuilder();
            UiDump.AttachBindingTrace(sb);
            var win = new MainWindow { ShowActivated = true };
            win.Show();
            // P2-3：自动化 ui 检查可指定窗口宽高（Load 后再设，避免被恢复的 WindowWidth/Height 覆盖）。
            var widthArg = args.FirstOrDefault(a => a.StartsWith("--width=", StringComparison.OrdinalIgnoreCase));
            var heightArg = args.FirstOrDefault(a => a.StartsWith("--height=", StringComparison.OrdinalIgnoreCase));
            int testW = 0, testH = 0;
            if (widthArg != null) int.TryParse(widthArg["--width=".Length..], out testW);
            if (heightArg != null) int.TryParse(heightArg["--height=".Length..], out testH);
            if (testW > 0 || testH > 0)
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (testW > 0) win.Width = Math.Max(win.MinWidth, Math.Min(4000, testW));
                    if (testH > 0) win.Height = Math.Max(win.MinHeight, Math.Min(3000, testH));
                    win.UpdateLayout();
                }), DispatcherPriority.ApplicationIdle);
            // 设置页有子分区（翻译引擎/运行参数/…），自测时用 --section=N 直接切过去
            var sectionArg = args.FirstOrDefault(a => a.StartsWith("--section=", StringComparison.OrdinalIgnoreCase));
            if (sectionArg != null && int.TryParse(sectionArg["--section=".Length..], out var sectionNo))
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (win.DataContext is MainViewModel vm2) vm2.SettingsSectionIndex = sectionNo;
                }), DispatcherPriority.Background);

            // 工具箱是 TabControl：未选中的页签**不进可视树**，所以没法验证它里面的绑定。
            // 加 --tab=N 直接切过去，让目标页签被真实创建出来（否则 --uidump 只会显示当前页签）。
            var tabArg = args.FirstOrDefault(a => a.StartsWith("--tab=", StringComparison.OrdinalIgnoreCase));
            if (tabArg != null && int.TryParse(tabArg["--tab=".Length..], out var tabNo))
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var tabs = UiDump.FindTabControls(win);
                    if (tabs.Count == 0)
                    {
                        Console.WriteLine("⚠ 窗口里没有 TabControl，--tab 无效");
                        return;
                    }
                    var t = tabs[0];
                    if (tabNo < 0 || tabNo >= t.Items.Count)
                    {
                        Console.WriteLine($"⚠ --tab={tabNo} 不存在。可用页签：" +
                            string.Join("、", Enumerable.Range(0, t.Items.Count)
                                .Select(i => $"{i}={(t.Items[i] as System.Windows.Controls.TabItem)?.Header}")));
                        return;
                    }
                    t.SelectedIndex = tabNo;
                    // 页签内容只有在**可见**之后才会被创建；--page 的切换是 Background 优先级、
                    // 排在本回调之后，所以这里再排一次（ApplicationIdle 更晚）补设 + 强制布局。
                    win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            t.SelectedIndex = tabNo;
                            t.UpdateLayout();
                        }
                        catch (Exception ex) { Console.WriteLine("[tab] 补设失败：" + ex.Message); }
                    }), DispatcherPriority.ApplicationIdle);
                }), DispatcherPriority.Background);

            var depthArg = args.FirstOrDefault(a => a.StartsWith("--depth=", StringComparison.OrdinalIgnoreCase));
            if (depthArg != null && int.TryParse(depthArg["--depth=".Length..], out var depthNo))
                UiDump.DepthLimit = Math.Clamp(depthNo, 5, 200);

            var pageArg = args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase));
            if (pageArg != null && int.TryParse(pageArg[7..], out var pageNo))
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (win.DataContext is not MainViewModel vm) return;
                    var pages = vm.NavItems.Where(n => !n.IsGroup).Select(n => n.PageIndex).OrderBy(x => x).ToList();
                    if (!pages.Contains(pageNo))
                    {
                        // 越界时以前会静默导出"空壳"（只有窗口边框），看着像页面坏了；明确报出来
                        Console.WriteLine($"⚠ --page={pageNo} 不存在。可用页面：" +
                            string.Join("、", vm.NavItems.Where(n => !n.IsGroup).Select(n => $"{n.PageIndex}={n.Title}")));
                        return;
                    }
                    vm.PageIndex = pageNo;
                }), DispatcherPriority.Background);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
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
                Console.WriteLine(text);
                try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "uidump.log"), text, new UTF8Encoding(false)); } catch { }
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
                    finally { app.Shutdown(); }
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
        else if (args.Any(a => a.Equals("--old-frontend", StringComparison.OrdinalIgnoreCase)))
            app.Run(new MainWindow());
        else
            // 自 2026-12-17 起默认入口为从零新建的新前端；旧 MainWindow 仅保留作迁移/旧自动化参考，可用 --old-frontend 临时打开。
            app.Run(new GTBox.App.Views.ConstructivistShellWindow());
        return 0;
    }
}
