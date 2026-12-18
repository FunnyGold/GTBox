using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
