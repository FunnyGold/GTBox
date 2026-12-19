using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Covers;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void DoEvents()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void TestCovers(string root)
    {
        try
        {
            // ── 1. MV：System.json 的 title1Name 应被优先采用 ──
            var mv = Path.Combine(root, "CoverMv");
            Directory.CreateDirectory(Path.Combine(mv, "www", "data"));
            Directory.CreateDirectory(Path.Combine(mv, "www", "img", "titles1"));
            File.WriteAllText(Path.Combine(mv, "www", "data", "System.json"),
                "{\"gameTitle\":\"T\",\"title1Name\":\"MyTitle\"}");
            var png = MakePng(320, 180);
            File.WriteAllBytes(Path.Combine(mv, "www", "img", "titles1", "MyTitle.png"), png);
            File.WriteAllBytes(Path.Combine(mv, "www", "img", "titles1", "Other.png"), MakePng(64, 64));
            File.WriteAllText(Path.Combine(mv, "Game.exe"), "x");

            var mvGame = new GameEntry
            {
                Id = "cover-mv", ExePath = Path.Combine(mv, "Game.exe"), RootDir = mv,
                EngineId = "mv", EngineName = "RPG Maker MV", Title = "CoverMv"
            };
            var assets = CoverAssets.Find(mvGame);
            Check("封面：MV 找到标题画面",
                assets.Count > 0 && assets[0].Source == "标题画面" &&
                assets[0].Path.EndsWith("MyTitle.png", StringComparison.OrdinalIgnoreCase),
                assets.Count == 0 ? "没找到" : assets[0].Path);

            var read = CoverAssets.ReadFirst(mvGame);
            Check("封面：能读出图片字节", read is not null && read.Value.bytes.Length == png.Length,
                read is null ? "读不出" : read.Value.source + " " + read.Value.bytes.Length + " 字节");

            var saved = CoverService.FromAssets(mvGame);
            Check("封面：素材存成 jpg", saved is not null && File.Exists(saved.Value.path) &&
                  new FileInfo(saved.Value.path).Length > 512,
                saved is null ? "保存失败" : Path.GetFileName(saved.Value.path));

            // 宽度超过 960 要缩
            var wide = CoverService.Save("cover-wide", MakeBitmap(2000, 300));
            var decoded = wide is not null ? LoadBitmap(wide) : null;
            Check("封面：超宽自动缩到 960", decoded is not null && decoded.PixelWidth == 960,
                decoded is null ? "读取失败" : decoded.PixelWidth + "x" + decoded.PixelHeight);

            // ── 2. Godot：从 pck 里取 icon.png ──
            var gd = Path.Combine(root, "CoverGodot");
            Directory.CreateDirectory(gd);
            File.WriteAllText(Path.Combine(gd, "Game.exe"), "x");
            var pck = new GodotPck { FormatVersion = 3, GodotMajor = 4, GodotMinor = 6, GodotPatch = 0, PackFlags = 2 };
            var iconBytes = MakePng(128, 128);
            pck.Set("icon.png", iconBytes);
            var pckPath = Path.Combine(gd, "game.pck");
            File.WriteAllBytes(pckPath, pck.Build());

            var gdGame = new GameEntry
            {
                Id = "cover-godot", ExePath = Path.Combine(gd, "Game.exe"), RootDir = gd,
                EngineId = "godot", EngineName = "Godot", Title = "CoverGodot"
            };
            var gdAssets = CoverAssets.Find(gdGame);
            var pckHit = gdAssets.FirstOrDefault(a => a.Kind == CoverAssetKind.PckEntry);
            var pckBytes = pckHit?.ReadBytes();
            Check("封面：Godot 从 pck 取图标",
                pckHit is not null && pckBytes is not null && pckBytes.Length == iconBytes.Length,
                pckHit is null ? "没找到条目" : pckHit.EntryName + " " + (pckBytes?.Length ?? 0) + " 字节");

            // ── 3. exe 图标兜底 ──
            // GTBox.exe 自己带图标，顺便验证图标真的嵌进去了
            var selfExe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "";
            var iconGame = new GameEntry
            {
                Id = "cover-icon", ExePath = selfExe, RootDir = Path.GetDirectoryName(selfExe) ?? root,
                EngineId = "generic", EngineName = "通用", Title = "Self"
            };
            var icon = CoverService.FromExeIcon(iconGame);
            Check("封面：exe 图标可用", icon is not null && File.Exists(icon.Value.path),
                icon is null ? "没取到图标" : Path.GetFileName(icon.Value.path));

            // ── 4. 窗口截图：自己开一个窗口抓自己 ──
            var win = new Window
            {
                Title = "GTBoxCoverTest",
                Width = 420, Height = 300,
                Left = 240, Top = 180,
                WindowStyle = WindowStyle.None,
                Background = new SolidColorBrush(Color.FromRgb(40, 120, 200)),
                Content = new System.Windows.Controls.TextBlock
                {
                    Text = "封面截图测试", FontSize = 30, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                ShowInTaskbar = true
            };
            win.Show();
            DoEvents();
            Thread.Sleep(400);
            DoEvents();

            var hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            var found = WindowCapture.FindGameWindow(Environment.ProcessId);
            Check("截图：能找到自己的窗口", found == hwnd || found != IntPtr.Zero,
                "hwnd=" + hwnd.ToInt64().ToString("X"));

            WindowCapture.TryBringToForeground(hwnd);
            DoEvents();
            Thread.Sleep(200);

            var frame = WindowCapture.Capture(hwnd);
            Check("截图：抓到非黑画面", frame is not null && !frame.LooksBlank && frame.Width > 100,
                frame is null ? "没抓到" : frame.ToString());

            var (stable, log) = WindowCapture.WaitForStableFrame(hwnd, new CaptureReadiness
            {
                MinWait = TimeSpan.FromSeconds(1),
                MaxWait = TimeSpan.FromSeconds(8),
                Interval = TimeSpan.FromMilliseconds(300),
                StableFrames = 2
            });
            Check("截图：画面稳定后取帧", stable is not null && !stable.LooksBlank, log.Trim());

            var shotPath = stable is not null ? CoverService.SaveFrame("cover-shot", stable) : null;
            Check("截图：存成封面文件", shotPath is not null && File.Exists(shotPath),
                shotPath is null ? "保存失败" : Path.GetFileName(shotPath));

            win.Close();
            DoEvents();

            // ── 5. 黑图要判定为未就绪 ──
            var black = new CapturedFrame
            {
                Width = 100, Height = 50, Bgra = new byte[100 * 50 * 4], Luma = 0, EdgeEnergy = 0
            };
            Check("截图：纯黑判为空白", black.LooksBlank, black.ToString());

            try { Directory.Delete(mv, true); } catch { }
            try { Directory.Delete(gd, true); } catch { }
            CoverService.RemoveOld("cover-mv");
            CoverService.RemoveOld("cover-wide");
            CoverService.RemoveOld("cover-icon");
            CoverService.RemoveOld("cover-shot");

            // P1.1：自动封面（添加/扫描）+ 手动选图 + 失败回滚/旧图清理，整套用独立数据目录验证。
            TestCoverAutoAndManual();
            // P1.2：已有缺封面条目的启动/刷新后台补全、记忆防重试、清除意愿、开关与手动补全按钮。
            TestCoverStartupBackfill();
        }
        catch (Exception ex)
        {
            Check("封面：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>带 Dispatcher 消息泵等待异步任务：让 DispatchTimer/InvokeAsync/await 的 UI 续体都能执行，超时则报错而不永久挂住。</summary>
    private static void WaitWithDispatcher(Task task, int timeoutMs = 30000)
    {
        if (!task.IsCompleted)
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var frame = new DispatcherFrame();
            // 必须回到 Dispatcher 线程改 Continue：从线程池直接赋值不会唤醒可能在等待的 DispatcherFrame。
            _ = task.ContinueWith(_ => dispatcher.BeginInvoke(DispatcherPriority.Send,
                new Action(() => frame.Continue = false)), TaskScheduler.Default);
            _ = Task.Delay(timeoutMs).ContinueWith(_ => dispatcher.BeginInvoke(DispatcherPriority.Send,
                new Action(() => frame.Continue = false)), TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            if (!task.IsCompleted)
                throw new TimeoutException($"等待界面/后台异步任务超时（{timeoutMs}ms）");
        }
        task.GetAwaiter().GetResult();
    }

    private static T WaitWithDispatcher<T>(Task<T> task, int timeoutMs = 30000)
    {
        if (!task.IsCompleted)
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var frame = new DispatcherFrame();
            _ = task.ContinueWith(_ => dispatcher.BeginInvoke(DispatcherPriority.Send,
                new Action(() => frame.Continue = false)), TaskScheduler.Default);
            _ = Task.Delay(timeoutMs).ContinueWith(_ => dispatcher.BeginInvoke(DispatcherPriority.Send,
                new Action(() => frame.Continue = false)), TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            if (!task.IsCompleted)
                throw new TimeoutException($"等待界面/后台异步任务超时（{timeoutMs}ms）");
        }
        return task.GetAwaiter().GetResult();
    }

    private static void TestCoverAutoAndManual()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "gtbox-cover-p11-" + Guid.NewGuid().ToString("N"));
        var dataDir = Path.Combine(tempRoot, "data");
        var gamesRoot = Path.Combine(tempRoot, "games");
        var originalDataDir = GTBox.Core.AppPaths.DataDir;
        var run = Guid.NewGuid().ToString("N")[..8];
        var previousContext = SynchronizationContext.Current;
        try
        {
            Directory.CreateDirectory(gamesRoot);
            // 仅本次测试切到系统临时目录；结束无条件恢复，不写真实游戏库/封面。
            GTBox.Core.AppPaths.Initialize(dataDir);
            // 无界面自测也要模拟真实 WPF 调度：MVVM 的集合/属性更新经 Dispatcher 排队；
            // 主线程用 DispatcherFrame 泵消息等待，等价于界面线程 await，而不是阻塞 UI 线程。
            if (System.Windows.Application.Current is null)
                _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var vm = new MainViewModel(new NullUi());
            var covered = new List<string>();
            vm.CoverChanged += g => { lock (covered) covered.Add(g.Id); };
            bool Fired(string id) { lock (covered) return covered.Contains(id); }
            void ClearFired() { lock (covered) covered.Clear(); }
            string Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
            string CoverFiles() => string.Join("|", Directory.GetFiles(CoverService.Dir).Select(Path.GetFileName)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
            string MakeTitleGame(string name, int w, int h)
            {
                var dir = Path.Combine(gamesRoot, name);
                Directory.CreateDirectory(Path.Combine(dir, "www", "data"));
                Directory.CreateDirectory(Path.Combine(dir, "www", "img", "titles1"));
                var jsonTitle = name.Replace('\\', '_').Replace('/', '_');
                File.WriteAllText(Path.Combine(dir, "www", "data", "System.json"),
                    "{\"gameTitle\":\"" + jsonTitle + "\",\"title1Name\":\"Title\"}");
                File.WriteAllBytes(Path.Combine(dir, "www", "img", "titles1", "Title.png"), MakePng(w, h));
                File.WriteAllText(Path.Combine(dir, "Game.exe"), "not a real pe");
                return Path.Combine(dir, "Game.exe");
            }

            // 1) 添加新游戏：一次保存即带素材封面（jpg；exe 图标兜底才是 png）。
            var exeA = MakeTitleGame("AutoAsset", 320, 180);
            var idA = LibraryStore.ComputeId(exeA);
            try { WaitWithDispatcher(vm.AddGameByPathAsync(exeA)); }
            catch (Exception ex) { Check("封面P11：添加新游戏不抛异常", false, ex.GetType().Name + ": " + ex.Message); }
            var entryA = vm.Games.FirstOrDefault(g => g.Id == idA);
            var autoCoverA = entryA?.CoverPath ?? "";
            Check("封面P11：添加新游戏自动使用素材封面并一次入库",
                entryA is not null && autoCoverA.Length > 0 && File.Exists(autoCoverA) &&
                autoCoverA.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) &&
                autoCoverA.StartsWith(CoverService.Dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
                autoCoverA.Length == 0 ? "无封面" : Path.GetFileName(autoCoverA));
            var diskAfterAdd = new LibraryStore();
            diskAfterAdd.Load();
            Check("封面P11：自动封面已写入 library.json（非仅内存）",
                diskAfterAdd.Get(idA)?.CoverPath == autoCoverA && autoCoverA.Length > 0,
                diskAfterAdd.Get(idA)?.CoverPath ?? "磁盘无记录");

            // 2) 已有封面记录（即便游戏素材可用）再次添加也绝不重新生成、覆盖或删除旧图。
            var exeB = MakeTitleGame("ExistingCover", 300, 200);
            var idB = LibraryStore.ComputeId(exeB);
            var sentinelB = CoverService.Save("cover-p11-sentinel-b-" + run, MakeBitmap(111, 77), ".png");
            var seededB = vm.Library.AddOrUpdate(new GameEntry
            {
                Id = idB, ExePath = exeB, RootDir = Path.GetDirectoryName(exeB)!, EngineId = "mv",
                EngineName = "RPG Maker MV", Title = "旧标题", CoverPath = sentinelB ?? "",
                AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
            });
            var hashB = sentinelB is not null ? Hash(sentinelB) : "";
            try { WaitWithDispatcher(vm.AddGameByPathAsync(exeB)); }
            catch (Exception ex) { Check("封面P11：重复添加已有封面游戏不抛异常", false, ex.GetType().Name + ": " + ex.Message); }
            var entryB = vm.Games.FirstOrDefault(g => g.Id == idB);
            Check("封面P11：已有封面不被自动生成覆盖或删除",
                entryB is not null && sentinelB is not null && entryB.CoverPath == sentinelB &&
                File.Exists(sentinelB) && Hash(sentinelB) == hashB &&
                Directory.GetFiles(CoverService.Dir, idB + "-*").Length == 0,
                entryB?.CoverPath ?? "未加入");

            // 3) 无素材/无图标的普通 exe：安静无封面，但游戏仍成功入库。
            var exeC = Path.Combine(gamesRoot, "NoArt", "Game.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(exeC)!);
            File.WriteAllText(exeC, "plain text without icon");
            var idC = LibraryStore.ComputeId(exeC);
            try { WaitWithDispatcher(vm.AddGameByPathAsync(exeC)); }
            catch (Exception ex) { Check("封面P11：无素材游戏添加不抛异常", false, ex.GetType().Name + ": " + ex.Message); }
            var entryC = vm.Games.FirstOrDefault(g => g.Id == idC);
            Check("封面P11：无素材/图标时添加成功并保持无封面",
                entryC is not null && entryC.CoverPath == "" && vm.Library.Get(idC) is not null,
                entryC is null ? "未入库" : "CoverPath=" + entryC.CoverPath);

            // 4) 手动合法图片：后台读取/缩放保存，成功后切换路径、删除旧图、写库并触发 CoverChanged。
            if (entryA is not null)
            {
                var manualPng = Path.Combine(tempRoot, "manual-valid.png");
                File.WriteAllBytes(manualPng, MakePng(1600, 900));
                ClearFired();
                var good = WaitWithDispatcher(vm.ApplyCoverFromFileAsync(entryA, manualPng));
                var newA = entryA.CoverPath;
                var decodedNew = newA.Length > 0 && File.Exists(newA) ? LoadBitmap(newA) : null;
                Check("封面P11：手动合法图片成功并更新记录/缩到960宽",
                    good.ok && good.error == "" && newA.Length > 0 && newA != autoCoverA &&
                    File.Exists(newA) && decodedNew is not null && decodedNew.PixelWidth == 960 &&
                    Fired(idA) && vm.Library.Get(idA)?.CoverPath == newA,
                    $"ok={good.ok} err={good.error} width={decodedNew?.PixelWidth} path={Path.GetFileName(newA)}");
                Check("封面P11：手动覆盖成功后旧封面文件被清理",
                    autoCoverA.Length > 0 && !File.Exists(autoCoverA) && newA != autoCoverA,
                    "old=" + Path.GetFileName(autoCoverA));
                var diskAfterManual = new LibraryStore();
                diskAfterManual.Load();
                Check("封面P11：手动封面记录已落盘",
                    diskAfterManual.Get(idA)?.CoverPath == newA, diskAfterManual.Get(idA)?.CoverPath ?? "无");

                // 5) 坏图片：明确 false/error，不改 CoverPath、不删旧图、不新增文件。
                var badPng = Path.Combine(tempRoot, "bad.png");
                File.WriteAllBytes(badPng, System.Text.Encoding.UTF8.GetBytes("this is not an image"));
                var beforeBadPath = entryA.CoverPath;
                var beforeBadHash = Hash(beforeBadPath);
                var filesBeforeBad = CoverFiles();
                ClearFired();
                var bad = WaitWithDispatcher(vm.ApplyCoverFromFileAsync(entryA, badPng));
                Check("封面P11：坏图片失败不抛异常、明确报错且不改记录/旧图",
                    !bad.ok && bad.error.Length > 0 && entryA.CoverPath == beforeBadPath &&
                    File.Exists(beforeBadPath) && Hash(beforeBadPath) == beforeBadHash &&
                    CoverFiles() == filesBeforeBad && !Fired(idA),
                    $"ok={bad.ok} err={bad.error}");
                var missingFile = WaitWithDispatcher(vm.ApplyCoverFromFileAsync(entryA, Path.Combine(tempRoot, "missing.png")));
                Check("封面P11：不存在图片明确失败且不改记录",
                    !missingFile.ok && missingFile.error.Length > 0 && entryA.CoverPath == beforeBadPath &&
                    File.Exists(beforeBadPath), missingFile.error);

                // 6) 图片已生成但游戏库保存失败：回滚 CoverPath，旧图仍可用，新生成文件被清理。
                var failCandidate = Path.Combine(tempRoot, "manual-library-fail.png");
                File.WriteAllBytes(failCandidate, MakePng(1200, 600));
                var oldGood = entryA.CoverPath;
                var oldGoodHash = Hash(oldGood);
                var filesBeforeSaveFail = CoverFiles();
                var libPath = GTBox.Core.AppPaths.LibraryFile;
                var libBackup = libPath + ".p11-bak";
                (bool ok, string error) failedSave = (true, "");
                File.Move(libPath, libBackup);
                try
                {
                    Directory.CreateDirectory(libPath); // 用目录占住 library.json，制造真实的库保存 I/O 失败
                    failedSave = WaitWithDispatcher(vm.ApplyCoverFromFileAsync(entryA, failCandidate));
                }
                catch (Exception ex)
                {
                    Check("封面P11：游戏库保存失败时手动 API 不抛未捕获异常", false, ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    try { if (Directory.Exists(libPath)) Directory.Delete(libPath); } catch { }
                    try { if (File.Exists(libBackup)) File.Move(libBackup, libPath); } catch { }
                }
                Check("封面P11：库保存失败返回明确错误并回滚，旧记录仍指向存在且内容不变的旧图",
                    !failedSave.ok && failedSave.error.Length > 0 && entryA.CoverPath == oldGood &&
                    File.Exists(oldGood) && Hash(oldGood) == oldGoodHash && CoverFiles() == filesBeforeSaveFail,
                    $"ok={failedSave.ok} err={failedSave.error}");
                var diskAfterFailedSave = new LibraryStore();
                diskAfterFailedSave.Load();
                Check("封面P11：库保存失败后磁盘记录仍为旧封面且旧文件存在",
                    diskAfterFailedSave.Get(idA)?.CoverPath == oldGood && File.Exists(oldGood),
                    diskAfterFailedSave.Get(idA)?.CoverPath ?? "无");
            }
            else Check("封面P11：手动作业前置条目缺失", false, "entryA 未入库");

            // 7) 扫描批量：新游戏与“已有但无封面”的条目在合并保存后由后台补图；已有封面不被覆盖。
            var scanRoot = Path.Combine(gamesRoot, "ScanBatch");
            var scanExe1 = MakeTitleGame(Path.Combine("ScanBatch", "NewOne"), 360, 220);
            var scanExe2 = MakeTitleGame(Path.Combine("ScanBatch", "sub", "NewTwo"), 360, 220);
            var scanExeExisting = MakeTitleGame(Path.Combine("ScanBatch", "ExistingCover"), 360, 220);
            var idS1 = LibraryStore.ComputeId(scanExe1);
            var idS2 = LibraryStore.ComputeId(scanExe2);
            var idSE = LibraryStore.ComputeId(scanExeExisting);
            var sentinelSE = CoverService.Save("cover-p11-sentinel-se-" + run, MakeBitmap(123, 81), ".png");
            vm.Library.AddOrUpdate(new GameEntry
            {
                Id = idSE, ExePath = scanExeExisting, RootDir = Path.GetDirectoryName(scanExeExisting)!,
                EngineId = "mv", EngineName = "RPG Maker MV", Title = "扫描前旧封面",
                CoverPath = sentinelSE ?? "", AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
            });
            var hashSE = sentinelSE is not null ? Hash(sentinelSE) : "";
            ClearFired();
            try
            {
                WaitWithDispatcher(vm.AddFolderByPathAsync(scanRoot));
                // AddFolder 返回时不等待封面补全；测试等待后台任务结束再断言，真实界面不需要等待。
                WaitWithDispatcher(vm.AutoCoverBackfillTask);
            }
            catch (Exception ex) { Check("封面P11：扫描及后台补图不抛异常", false, ex.GetType().Name + ": " + ex.Message); }
            var s1 = vm.Games.FirstOrDefault(g => g.Id == idS1);
            var s2 = vm.Games.FirstOrDefault(g => g.Id == idS2);
            var se = vm.Games.FirstOrDefault(g => g.Id == idSE);
            Check("封面P11：扫描新游戏在合并保存后自动补到素材封面",
                s1 is not null && s2 is not null && s1.CoverPath.Length > 0 && s2.CoverPath.Length > 0 &&
                File.Exists(s1.CoverPath) && File.Exists(s2.CoverPath) &&
                s1.CoverPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) &&
                s2.CoverPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) &&
                Fired(idS1) && Fired(idS2),
                $"s1={Path.GetFileName(s1?.CoverPath ?? "")} s2={Path.GetFileName(s2?.CoverPath ?? "")}");
            Check("封面P11：扫描不改已有封面，后台补图不影响扫描完成与取消复位",
                se is not null && sentinelSE is not null && se.CoverPath == sentinelSE &&
                File.Exists(sentinelSE) && Hash(sentinelSE) == hashSE &&
                Directory.GetFiles(CoverService.Dir, idSE + "-*").Length == 0 &&
                !vm.IsScanInProgress && !vm.Busy && vm.ScanProgressText.Contains("扫描完成"),
                $"existing={se?.CoverPath ?? "无"} scanText={vm.ScanProgressText}");
            var diskAfterScan = new LibraryStore();
            diskAfterScan.Load();
            Check("封面P11：扫描自动补的封面记录均已落盘",
                diskAfterScan.Get(idS1)?.CoverPath == s1?.CoverPath && diskAfterScan.Get(idS1)?.CoverPath is { Length: > 0 } &&
                diskAfterScan.Get(idS2)?.CoverPath == s2?.CoverPath && diskAfterScan.Get(idS2)?.CoverPath is { Length: > 0 },
                diskAfterScan.Get(idS1)?.CoverPath ?? "无");
        }
        catch (Exception ex)
        {
            Check("封面P11：自动/手动封面自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
            try { GTBox.Core.AppPaths.Initialize(originalDataDir); } catch { }
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
    }

    private static void TestCoverStartupBackfill()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "gtbox-cover-p12-" + Guid.NewGuid().ToString("N"));
        var dataDir = Path.Combine(tempRoot, "data");
        var gamesRoot = Path.Combine(tempRoot, "games");
        var originalDataDir = GTBox.Core.AppPaths.DataDir;
        var previousContext = SynchronizationContext.Current;
        var run = Guid.NewGuid().ToString("N")[..8];
        try
        {
            Directory.CreateDirectory(gamesRoot);
            GTBox.Core.AppPaths.Initialize(dataDir);
            if (System.Windows.Application.Current is null)
                _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

            string Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
            string MakeTitleGame(string name, int w, int h)
            {
                var dir = Path.Combine(gamesRoot, name);
                Directory.CreateDirectory(Path.Combine(dir, "www", "data"));
                Directory.CreateDirectory(Path.Combine(dir, "www", "img", "titles1"));
                var jsonTitle = name.Replace('\\', '_').Replace('/', '_');
                File.WriteAllText(Path.Combine(dir, "www", "data", "System.json"),
                    "{\"gameTitle\":\"" + jsonTitle + "\",\"title1Name\":\"Title\"}");
                File.WriteAllBytes(Path.Combine(dir, "www", "img", "titles1", "Title.png"), MakePng(w, h));
                File.WriteAllText(Path.Combine(dir, "Game.exe"), "not a real pe");
                return Path.Combine(dir, "Game.exe");
            }
            string MakePlainGame(string name)
            {
                var dir = Path.Combine(gamesRoot, name);
                Directory.CreateDirectory(dir);
                var exe = Path.Combine(dir, "Game.exe");
                File.WriteAllText(exe, "plain text without icon");
                return exe;
            }
            GameEntry Seed(string id, string exe, string title, string cover = "")
            {
                var store = new LibraryStore();
                store.Load();
                return store.AddOrUpdate(new GameEntry
                {
                    Id = id, ExePath = exe, RootDir = Path.GetDirectoryName(exe)!, EngineId = "mv",
                    EngineName = "RPG Maker MV", Title = title, CoverPath = cover,
                    AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
                });
            }
            bool Fired(List<string> events, string id) { lock (events) return events.Contains(id); }

            // ── 已有库（模拟上一次启动留下）：缺封面有素材/无素材/幽灵条目 + 已有封面的条目 ──
            var exe1 = MakeTitleGame("AssetOne", 330, 190);
            var exe2 = MakeTitleGame("KeepCover", 310, 180);
            var exe3 = MakePlainGame("NoArtOne");
            var ghostRoot = Path.Combine(tempRoot, "ghost-does-not-exist");
            var ghostExe = Path.Combine(ghostRoot, "Ghost.exe");
            var id1 = LibraryStore.ComputeId(exe1);
            var id2 = LibraryStore.ComputeId(exe2);
            var id3 = LibraryStore.ComputeId(exe3);
            var idGhost = LibraryStore.ComputeId(ghostExe);
            var sentinel = CoverService.Save("cover-p12-sentinel-" + run, MakeBitmap(117, 73), ".png");
            var hashSentinel = sentinel is not null ? Hash(sentinel) : "";
            Seed(id1, exe1, "已有缺封面-有素材");
            Seed(id2, exe2, "已有封面", sentinel ?? "");
            Seed(id3, exe3, "已有缺封面-无素材");
            Seed(idGhost, ghostExe, "幽灵条目");
            var settings = SettingsStore.Load();
            settings.AutoCoverOnLaunch = true;
            SettingsStore.Save(settings);
            var statePath = Path.Combine(dataDir, "cover-backfill-state.json");

            // 1) 模拟应用启动加载库：默认开启时在后台自动补全已有缺封面；不阻塞构造，不启动游戏/截图。
            var vm1 = new MainViewModel(new NullUi());
            var events1 = new List<string>();
            vm1.CoverChanged += g => { lock (events1) events1.Add(g.Id); };
            WaitWithDispatcher(vm1.AutoCoverBackfillTask);
            var g1 = vm1.Library.Get(id1);
            var g2 = vm1.Library.Get(id2);
            var g3 = vm1.Library.Get(id3);
            var gGhost = vm1.Library.Get(idGhost);
            Check("封面P12：启动后后台自动为已有缺封面条目补到素材封面",
                g1 is not null && g1.CoverPath.Length > 0 && g1.CoverPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(g1.CoverPath) && Fired(events1, id1),
                g1?.CoverPath ?? "无记录");
            var diskAfterStartup = new LibraryStore();
            diskAfterStartup.Load();
            Check("封面P12：启动补全的封面已落盘，且已有封面条目/旧图原样保留",
                diskAfterStartup.Get(id1)?.CoverPath == g1?.CoverPath && g1?.CoverPath is { Length: > 0 } &&
                g2 is not null && sentinel is not null && g2.CoverPath == sentinel &&
                File.Exists(sentinel) && Hash(sentinel) == hashSentinel && !Fired(events1, id2),
                g2?.CoverPath ?? "无记录");
            Check("封面P12：无素材条目安静保持无封面，幽灵条目/缺失目录不参与、不生成文件",
                g3 is not null && g3.CoverPath == "" && gGhost is not null && gGhost.CoverPath == "" &&
                Directory.GetFiles(CoverService.Dir, id3 + "-*").Length == 0 &&
                Directory.GetFiles(CoverService.Dir, idGhost + "-*").Length == 0,
                $"noArt={g3?.CoverPath ?? "无记录"} ghost={gGhost?.CoverPath ?? "无记录"}");
            var stateAfterFirst = File.Exists(statePath) ? File.ReadAllText(statePath) : "";
            Check("封面P12：启动尝试记忆落盘（失败/无素材记 failed，成功项不保留，幽灵不记）",
                stateAfterFirst.Length > 0 && stateAfterFirst.Contains(id3) && stateAfterFirst.Contains("failed") &&
                !stateAfterFirst.Contains(id1) && !stateAfterFirst.Contains(idGhost),
                stateAfterFirst.Length > 300 ? stateAfterFirst[..300] : stateAfterFirst);

            // 2) 再次启动（新 VM 重新读库/读状态）：上次没找到素材的条目不重复读素材；已有封面不动。
            var vm2 = new MainViewModel(new NullUi());
            var events2 = new List<string>();
            vm2.CoverChanged += g => { lock (events2) events2.Add(g.Id); };
            Check("封面P12：再次启动对已失败/已有封面条目不排队、不无休止重试",
                ReferenceEquals(vm2.AutoCoverBackfillTask, Task.CompletedTask) &&
                vm2.Library.Get(id3)?.CoverPath == "" && !Fired(events2, id3) && !Fired(events2, id1),
                "tail=" + (vm2.AutoCoverBackfillTask.Status));

            // ── 设置关闭：新出现的已有缺封面条目不自动补（必须显式打开或手动补全） ──
            var exe4 = MakeTitleGame("DisabledAsset", 350, 210);
            var id4 = LibraryStore.ComputeId(exe4);
            Seed(id4, exe4, "设置关闭时已有缺封面");
            var disabledSettings = SettingsStore.Load();
            disabledSettings.AutoCoverOnLaunch = false;
            SettingsStore.Save(disabledSettings);
            var vm3 = new MainViewModel(new NullUi());
            var events3 = new List<string>();
            vm3.CoverChanged += g => { lock (events3) events3.Add(g.Id); };
            WaitWithDispatcher(Task.Delay(120));
            Check("封面P12：关闭 AutoCoverOnLaunch 后启动不排队、不自动补全已有缺封面",
                !vm3.AutoCoverOnLaunch && ReferenceEquals(vm3.AutoCoverBackfillTask, Task.CompletedTask) &&
                vm3.Library.Get(id4)?.CoverPath == "" && Directory.GetFiles(CoverService.Dir, id4 + "-*").Length == 0 &&
                !Fired(events3, id4),
                "task=" + vm3.AutoCoverBackfillTask.Status);

            // 3) 扫描补图与设置解耦：关闭“启动自动补全”时，扫描新游戏仍沿用 P1.1 自动补素材封面机制。
            var scanDir = Path.Combine(gamesRoot, "BatchDisabled");
            var scanExe = MakeTitleGame(Path.Combine("BatchDisabled", "NewScan"), 340, 200);
            var id5 = LibraryStore.ComputeId(scanExe);
            WaitWithDispatcher(vm3.AddFolderByPathAsync(scanDir));
            WaitWithDispatcher(vm3.AutoCoverBackfillTask);
            var g5 = vm3.Games.FirstOrDefault(g => g.Id == id5);
            Check("封面P12：关闭启动自动补全时扫描新条目仍兼容自动补素材封面",
                g5 is not null && g5.CoverPath.Length > 0 && File.Exists(g5.CoverPath) &&
                Fired(events3, id5) && vm3.Library.Get(id4)?.CoverPath == "",
                g5?.CoverPath ?? "扫描后无记录");

            // 4) 用户把设置重新打开：立即为当前仍缺封面的已有条目（id4）安排后台补全，不用重启。
            vm3.AutoCoverOnLaunch = true;
            SettingsStore.Save(vm3.Settings);
            WaitWithDispatcher(vm3.AutoCoverBackfillTask);
            var g4 = vm3.Library.Get(id4);
            Check("封面P12：关闭→开启设置后立即后台补全仍缺封面的已有条目",
                g4 is not null && g4.CoverPath.Length > 0 && File.Exists(g4.CoverPath) && Fired(events3, id4),
                g4?.CoverPath ?? "仍无封面");

            // 5) 用户清除封面：清除记录成功落盘后记 cleared；随后刷新与下次启动都不得擅自重补。
            var target1 = vm3.Library.Get(id1)!;
            vm3.SelectedGame = target1;
            var clearedOldPath = target1.CoverPath;
            vm3.ClearCoverCommand.Execute(null);
            var stateAfterClear = File.Exists(statePath) ? File.ReadAllText(statePath) : "";
            Check("封面P12：清除封面后记录清空/旧图删除并持久记为 cleared",
                target1.CoverPath == "" && clearedOldPath.Length > 0 && !File.Exists(clearedOldPath) &&
                stateAfterClear.Contains(id1) && stateAfterClear.Contains("cleared"),
                "cleared=" + target1.CoverPath + " oldExists=" + File.Exists(clearedOldPath));
            var tailBeforeRefresh = vm3.AutoCoverBackfillTask;
            vm3.Refresh();
            var tailAfterRefresh = vm3.AutoCoverBackfillTask;
            Check("封面P12：清除后手动 Refresh 不立即重补（不新增后台任务、CoverPath 仍空）",
                ReferenceEquals(tailBeforeRefresh, tailAfterRefresh) &&
                vm3.Library.Get(id1)?.CoverPath == "" && !File.Exists(clearedOldPath),
                "tailSame=" + ReferenceEquals(tailBeforeRefresh, tailAfterRefresh));
            var vm4 = new MainViewModel(new NullUi());
            var events4 = new List<string>();
            vm4.CoverChanged += g => { lock (events4) events4.Add(g.Id); };
            Check("封面P12：清除后的下次启动不违背用户意愿重补（已失败条目同样跳过）",
                ReferenceEquals(vm4.AutoCoverBackfillTask, Task.CompletedTask) &&
                vm4.Library.Get(id1)?.CoverPath == "" && vm4.Library.Get(id3)?.CoverPath == "" &&
                !File.Exists(clearedOldPath) && !Fired(events4, id1),
                "task=" + vm4.AutoCoverBackfillTask.Status);

            // 6) 用户明确点“补全缺失封面”/按钮：强制重试所有仍缺封面有效条目（包括 failed/cleared），旧图清理正确且不覆盖已有封面。
            var summary = WaitWithDispatcher(vm4.BackfillAllMissingCoversAsync());
            var forced1 = vm4.Library.Get(id1);
            var stateAfterForce = File.Exists(statePath) ? File.ReadAllText(statePath) : "";
            var diskAfterForce = new LibraryStore();
            diskAfterForce.Load();
            Check("封面P12：公开补全接口强制重试 cleared+failed，返回准确计数并落盘新封面",
                summary.Total == 2 && summary.Succeeded == 1 && summary.NotFound == 1 &&
                summary.Failed == 0 && summary.Skipped == 0 &&
                forced1 is not null && forced1.CoverPath.Length > 0 && File.Exists(forced1.CoverPath) &&
                forced1.CoverPath != clearedOldPath && !File.Exists(clearedOldPath) &&
                Fired(events4, id1) && diskAfterForce.Get(id1)?.CoverPath == forced1.CoverPath &&
                vm4.Library.Get(id3)?.CoverPath == "" &&
                stateAfterForce.Contains(id3) && !stateAfterForce.Contains(id1),
                $"total={summary.Total} ok={summary.Succeeded} nf={summary.NotFound} skip={summary.Skipped} fail={summary.Failed}");
            Check("封面P12：启动/清除/强制重试全程不覆盖已有封面旧图",
                sentinel is not null && vm4.Library.Get(id2)?.CoverPath == sentinel &&
                File.Exists(sentinel) && Hash(sentinel) == hashSentinel &&
                Directory.GetFiles(CoverService.Dir, id2 + "-*").Length == 0,
                sentinel ?? "无");
        }
        catch (Exception ex)
        {
            Check("封面P12：启动后台补全自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
            try { GTBox.Core.AppPaths.Initialize(originalDataDir); } catch { }
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
    }

    private static BitmapSource MakeBitmap(int w, int h)
    {
        var pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var i = (y * w + x) * 4;
            pixels[i] = (byte)(x * 255 / Math.Max(1, w));
            pixels[i + 1] = (byte)(y * 255 / Math.Max(1, h));
            pixels[i + 2] = 180;
            pixels[i + 3] = 255;
        }
        return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
    }

    private static byte[] MakePng(int w, int h)
    {
        var bmp = MakeBitmap(w, h);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static BitmapSource? LoadBitmap(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}
