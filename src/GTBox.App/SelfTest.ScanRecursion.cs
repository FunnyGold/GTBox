using System.Diagnostics;
using System.IO;
using GTBox.Core.Engines;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>同步收集扫描进度（不依赖 UI 同步上下文），并可在回调里触发取消。</summary>
    private sealed class ScanProgressCollector : IProgress<ScanProgress>
    {
        public List<ScanProgress> Items { get; } = new();
        public Action<ScanProgress>? OnReport { get; set; }
        public void Report(ScanProgress value)
        {
            Items.Add(value);
            OnReport?.Invoke(value);
        }
    }

    private static bool IsMonotonic(IReadOnlyList<ScanProgress> items)
    {
        for (int i = 1; i < items.Count; i++)
            if (items[i].Percent < items[i - 1].Percent - 0.0001 || items[i].DirectoriesScanned < items[i - 1].DirectoriesScanned)
                return false;
        return true;
    }

    private static void TestScanFolderRecursion()
    {
        var root = Path.Combine(Path.GetTempPath(), "gtbox-scan-rec-" + Guid.NewGuid().ToString("N"));
        var wide = Path.Combine(Path.GetTempPath(), "gtbox-scan-wide-" + Guid.NewGuid().ToString("N"));
        var cancelRoot = Path.Combine(Path.GetTempPath(), "gtbox-scan-cancel-" + Guid.NewGuid().ToString("N"));
        var chainRoot = Path.Combine(Path.GetTempPath(), "gtbox-scan-chain-" + Guid.NewGuid().ToString("N"));
        var twineRoot = Path.Combine(Path.GetTempPath(), "gtbox-scan-twine-" + Guid.NewGuid().ToString("N"));
        try
        {
            void MakeGame(string dir)
            {
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, "Game.exe"), Array.Empty<byte>());
                File.WriteAllText(Path.Combine(dir, "note.txt"), "text");
            }
            void MakeMvGame(string dir)
            {
                Directory.CreateDirectory(Path.Combine(dir, "www", "data"));
                File.WriteAllText(Path.Combine(dir, "www", "data", "System.json"), "{}");
                File.WriteAllBytes(Path.Combine(dir, "Game.exe"), Array.Empty<byte>());
            }
            var nested = Path.Combine(root, "层1", "层2", "层3", "层4", "深层MV游戏");
            var ignored = Path.Combine(root, "node_modules", "跳过游戏");
            MakeMvGame(nested);
            // 同一游戏目录再放一个候选 exe：FindCandidateExes 会返回两个，但扫描结果必须按 RootDir 只保留一条。
            File.WriteAllBytes(Path.Combine(nested, "Launcher.exe"), new byte[] { 1, 2 });
            MakeMvGame(ignored);
            var found = EngineDetector.ScanFolder(root);
            Check("递归扫描：默认 ScanFolder 能发现第5层子目录里的 MV 游戏",
                found.Any(e => e.EngineId == "mv" && string.Equals(e.RootDir, nested, StringComparison.OrdinalIgnoreCase)), "ok");
            Check("递归扫描：忽略 node_modules 里的伪游戏目录",
                !found.Any(e => string.Equals(e.RootDir, ignored, StringComparison.OrdinalIgnoreCase)), "ok");
            Check("递归扫描：显式 maxDepth=2 仍被尊重，不返回深层结果",
                !EngineDetector.ScanFolder(root, 2).Any(e => string.Equals(e.RootDir, nested, StringComparison.OrdinalIgnoreCase)), "ok");
            Check("递归扫描：同一目录多个候选 exe 只产出一条去重结果",
                found.Count(e => string.Equals(e.RootDir, nested, StringComparison.OrdinalIgnoreCase)) == 1,
                $"{found.Count} 条");
            Check("扫描结果字段：ScanFolder 每条结果的 ExePath 与 Title 都非空",
                found.Count > 0 && found.All(e => !string.IsNullOrWhiteSpace(e.ExePath) && !string.IsNullOrWhiteSpace(e.Title)),
                string.Join("；", found.Select(e => $"{e.EngineId}|{e.ExePath}|{e.Title}")));
            var mvDirect = EngineDetector.Detect(Path.Combine(nested, "Game.exe"));
            var mvScan = found.FirstOrDefault(e => string.Equals(e.RootDir, nested, StringComparison.OrdinalIgnoreCase));
            // 新语义：ScanFolder 的标题取“扫描根之下最外层的真实游戏文件夹”（这里一路穿过层4..层2，停在扫描根的下一层“层1”）；
            // 单独的 Detect(exe) 仍以 exe 所在目录名作标题（“深层MV游戏”），EngineId/ExePath/RootDir 三者保持一致。
            Check("扫描结果字段：深层 MV 的 EngineId/ExePath/RootDir 与 Detect(主程序) 一致，ScanFolder 标题取外层游戏文件夹",
                mvScan is not null && mvScan.EngineId == mvDirect.EngineId &&
                string.Equals(mvScan.ExePath, mvDirect.ExePath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(mvScan.RootDir, mvDirect.RootDir, StringComparison.OrdinalIgnoreCase) &&
                mvDirect.Title == "深层MV游戏" && mvScan.Title == "层1",
                mvScan is null ? "missing" : $"{mvScan.EngineId}|{mvScan.ExePath}|{mvScan.Title}|{mvScan.RootDir}|direct={mvDirect.Title}");
            var exes = EngineDetector.FindCandidateExes(nested);
            Check("递归扫描：FindCandidateExes 仍按评分把 Game.exe 排在前面且返回两个候选",
                exes.Count == 2 && Path.GetFileName(exes[0]).Equals("Game.exe", StringComparison.OrdinalIgnoreCase),
                string.Join("、", exes.Select(Path.GetFileName)));

            // Twine 单文件 HTML：ScanFolder 的 ExePath 应是该 HTML、Title 是目录名，与 Detect(html) 一致。
            Directory.CreateDirectory(twineRoot);
            var twineHtml = Path.Combine(twineRoot, "Story.html");
            File.WriteAllText(twineHtml, "<tw-storydata name=\"x\"></tw-storydata>");
            var twineScan = EngineDetector.ScanFolder(twineRoot);
            var twineDirect = EngineDetector.Detect(twineHtml);
            Check("扫描结果字段：Twine HTML 的 EngineId/ExePath/Title/RootDir 与 Detect(html) 一致",
                twineScan.Count == 1 && twineScan[0].EngineId == "twine" &&
                string.Equals(twineScan[0].ExePath, twineHtml, StringComparison.OrdinalIgnoreCase) &&
                twineScan[0].Title == twineDirect.Title &&
                string.Equals(twineScan[0].RootDir, twineDirect.RootDir, StringComparison.OrdinalIgnoreCase),
                twineScan.Count == 0 ? "no result" : $"{twineScan[0].EngineId}|{twineScan[0].ExePath}|{twineScan[0].Title}");

            // 新重载：maxDepth 语义与旧签名一致（根=0，深层游戏=5）。
            var limit4 = EngineDetector.ScanFolder(root, 4, null, CancellationToken.None);
            var limit5 = EngineDetector.ScanFolder(root, 5, null, CancellationToken.None);
            Check("新重载限深：maxDepth=4 不含第5层、maxDepth=5 含第5层",
                !limit4.Any(e => string.Equals(e.RootDir, nested, StringComparison.OrdinalIgnoreCase)) &&
                limit5.Any(e => string.Equals(e.RootDir, nested, StringComparison.OrdinalIgnoreCase)),
                $"depth4={limit4.Count} depth5={limit5.Count}");

            // 进度：首条立即上报、之后限流；结束前 <100，最后一条固定 100；数值与已扫描目录数单调。
            var progress = new ScanProgressCollector();
            var foundWithProgress = EngineDetector.ScanFolder(root, int.MaxValue, progress, CancellationToken.None);
            var items = progress.Items;
            Check("扫描进度：收到多条进度且最后一条为 100",
                items.Count >= 2 && Math.Abs(items[^1].Percent - 100) < 0.0001 && items[^1].PendingDirectories == 0,
                $"{items.Count} 条，最后 {items[^1].Percent:0.0}% / {items[^1].Message}");
            Check("扫描进度：除最终条外 Percent 均 <100、数值与目录数单调不降",
                items.Take(items.Count - 1).All(p => p.Percent < 100) && IsMonotonic(items), "ok");
            // 根+层1..层4+深层MV游戏=6，再加 MV 结构自带的 www 与 www/data 两个子目录，共 8 个目录。
            Check("扫描进度：最终计数与实际扫描目录数一致（根+5层+www/data=8），结果与无进度调用一致",
                items[^1].DirectoriesScanned == 8 && items[^1].GamesFound == 1 &&
                foundWithProgress.Count == found.Count, $"dirs={items[^1].DirectoriesScanned} games={items[^1].GamesFound}");
            Check("扫描进度：最终文案为扫描完成",
                items[^1].Message.Contains("扫描完成") && items[^1].CurrentDir == "", items[^1].Message);

            // 预取消：即使目录存在也必须立刻抛 OperationCanceledException，且不产生任何进度回调。
            using (var pre = new CancellationTokenSource())
            {
                pre.Cancel();
                var preProgress = new ScanProgressCollector();
                bool preThrew = false;
                try { EngineDetector.ScanFolder(root, int.MaxValue, preProgress, pre.Token); }
                catch (OperationCanceledException) { preThrew = true; }
                Check("取消：预取消令牌立即抛 OperationCanceledException、无进度产出",
                    preThrew && preProgress.Items.Count == 0, $"threw={preThrew} reports={preProgress.Items.Count}");
            }

            // 中途取消：回调里在已扫描目录 < 全部时取消；扫描必须抛 OCE，不能返回半截结果或补发 100。
            var cur = cancelRoot;
            for (int i = 0; i < 80; i++) { cur = Path.Combine(cur, "a"); MakeGame(cur); }
            using (var mid = new CancellationTokenSource())
            {
                var midProgress = new ScanProgressCollector
                {
                    OnReport = p => { if (p.DirectoriesScanned >= 1 && p.PendingDirectories > 0) mid.Cancel(); }
                };
                bool midThrew = false;
                List<DetectedEngine>? midResult = null;
                try { midResult = EngineDetector.ScanFolder(cancelRoot, int.MaxValue, midProgress, mid.Token); }
                catch (OperationCanceledException) { midThrew = true; }
                Check("取消：中途取消抛 OperationCanceledException 且不返回结果",
                    midThrew && midResult is null, $"threw={midThrew} result={(midResult is null ? "null" : midResult.Count.ToString())}");
                Check("取消：中途取消不补发 100，已扫描目录数小于总数",
                    midProgress.Items.Count > 0 && midProgress.Items.All(p => p.Percent < 100) &&
                    midProgress.Items[^1].DirectoriesScanned < 81,
                    $"{midProgress.Items.Count} 条，最后已扫描 {midProgress.Items[^1].DirectoriesScanned}");
            }

            // 大目录回归：160 层“每层都有候选 exe”的嵌套目录是旧实现 O(N²) 的最坏形态。
            // 修复后线性完成；这里用 6 秒宽松阈值防止自测在慢机上抖动，同时能识别旧实现的平方级退化。
            var chain = chainRoot;
            for (int i = 0; i < 160; i++) { chain = Path.Combine(chain, "a"); MakeGame(chain); }
            var chainProgress = new ScanProgressCollector();
            var sw = Stopwatch.StartNew();
            var chainFound = EngineDetector.ScanFolder(chainRoot, int.MaxValue, chainProgress, CancellationToken.None);
            sw.Stop();
            Check("大目录：160 层嵌套候选目录 6 秒内完成且扫描计数为 161",
                chainFound.Count == 0 && chainProgress.Items.Count >= 2 &&
                Math.Abs(chainProgress.Items[^1].Percent - 100) < 0.0001 &&
                chainProgress.Items[^1].DirectoriesScanned == 161 && IsMonotonic(chainProgress.Items) &&
                sw.ElapsedMilliseconds < 6000,
                $"{sw.ElapsedMilliseconds}ms，{chainProgress.Items.Count} 条进度，最后 {chainProgress.Items[^1].Message}");

            // 公共 DetectInDirectory 的 CountScannable 语义保持：统计仍覆盖子目录并按每个扩展名最多 20 个封顶。
            var genericOnly = Path.Combine(root, "generic-only-text");
            MakeGame(genericOnly);
            Directory.CreateDirectory(Path.Combine(genericOnly, "sub"));
            File.WriteAllText(Path.Combine(genericOnly, "a.json"), "{}");
            File.WriteAllText(Path.Combine(genericOnly, "sub", "b.json"), "{}");
            File.WriteAllText(Path.Combine(genericOnly, "c.csv"), "a,b");
            File.WriteAllText(Path.Combine(genericOnly, "d.txt"), "text");
            File.WriteAllText(Path.Combine(genericOnly, "e.ks"), "x");
            File.WriteAllText(Path.Combine(genericOnly, "sub", "f.ks"), "x");
            var genericDet = EngineDetector.DetectInDirectory(genericOnly, Path.Combine(genericOnly, "Game.exe"));
            // MakeGame 额外写了 note.txt，因此可扫描文本为 json2 + csv1 + txt2 + ks2 = 7。
            Check("CountScannable 兼容：未识别引擎仍按递归文本数给 generic/30 置信度",
                genericDet.EngineId == "generic" && genericDet.Confidence == 30 && genericDet.Reason.Contains("7 个可扫描文本文件"),
                $"{genericDet.EngineId}/{genericDet.Confidence} {genericDet.Reason}");

            // 主视图模型：扫描期间公开属性/取消命令状态、后台扫描不阻塞调用线程、取消复位、0 结果不加库。
            for (int i = 0; i < 300; i++) MakeGame(Path.Combine(wide, "g" + i.ToString("D3")));
            var vm = new MainViewModel(new NullUi());
            var gamesBefore = vm.Games.Count;
            Check("扫描 VM：初始非扫描态，CancelScanCommand 禁用",
                !vm.IsScanInProgress && !vm.CancelScanCommand.CanExecute(null) && vm.AddFolderCommand.CanExecute(null), "ok");
            var wideTask = vm.AddFolderByPathAsync(wide);
            Check("扫描 VM：扫描中 IsScanInProgress/Busy 立即为 true，取消可用、重复扫描被禁用",
                vm.IsScanInProgress && vm.Busy && vm.CancelScanCommand.CanExecute(null) && !vm.AddFolderCommand.CanExecute(null),
                $"scan={vm.IsScanInProgress} busy={vm.Busy}");
            try { wideTask.GetAwaiter().GetResult(); }
            catch (Exception ex) { Check("扫描 VM：300 目录扫描不抛异常", false, ex.GetType().Name + ": " + ex.Message); }
            Check("扫描 VM：完成后状态复位、Percent=100、文案完成、取消命令禁用、添加命令恢复",
                !vm.IsScanInProgress && !vm.Busy && !vm.CancelScanCommand.CanExecute(null) &&
                vm.AddFolderCommand.CanExecute(null) && Math.Abs(vm.ScanProgressPercent - 100) < 0.0001 &&
                vm.ScanProgressText.Contains("扫描完成") && vm.Games.Count == gamesBefore,
                $"pct={vm.ScanProgressPercent} text={vm.ScanProgressText}");

            var vm2 = new MainViewModel(new NullUi());
            var gamesBefore2 = vm2.Games.Count;
            var cancelTask = vm2.AddFolderByPathAsync(cancelRoot);
            vm2.CancelScanCommand.Execute(null);
            try { cancelTask.GetAwaiter().GetResult(); }
            catch (Exception ex) { Check("扫描 VM：取消不向调用方抛异常/不弹错", false, ex.GetType().Name + ": " + ex.Message); }
            Check("扫描 VM：取消后 StatusText=已取消扫描，状态与命令复位，不添加任何游戏",
                !vm2.IsScanInProgress && !vm2.Busy && !vm2.CancelScanCommand.CanExecute(null) &&
                vm2.AddFolderCommand.CanExecute(null) && vm2.StatusText == "已取消扫描" &&
                vm2.ScanProgressText == "已取消扫描" && vm2.ScanProgressPercent == 0 && vm2.Games.Count == gamesBefore2,
                $"status={vm2.StatusText} text={vm2.ScanProgressText} pct={vm2.ScanProgressPercent} games={vm2.Games.Count}");
            TestScanGenericCustomAndExeSelection();
        }
        catch (Exception ex)
        {
            Check("扫描递归/进度自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            try { if (Directory.Exists(wide)) Directory.Delete(wide, true); } catch { }
            try { if (Directory.Exists(cancelRoot)) Directory.Delete(cancelRoot, true); } catch { }
            try { if (Directory.Exists(chainRoot)) Directory.Delete(chainRoot, true); } catch { }
            try { if (Directory.Exists(twineRoot)) Directory.Delete(twineRoot, true); } catch { }
        }
    }

    /// <summary>
    /// 新语义：未识别/自定义引擎与明确暂不支持的引擎也要被扫描到（不再静默漏掉）；
    /// 标题穿过 build/版本等包装层取外层真实游戏文件夹；已收下的游戏内部的运行时/工具不当独立游戏；
    /// 候选主程序优先具体名 exe，不选 nw.exe/notification_helper 等宿主/配套程序。
    /// </summary>
    private static void TestScanGenericCustomAndExeSelection()
    {
        var genericRoot = Path.Combine(Path.GetTempPath(), "gtbox-scan-generic-" + Guid.NewGuid().ToString("N"));
        try
        {
            var customDir = Path.Combine(genericRoot, "未玩", "Custom Quest");
            Directory.CreateDirectory(customDir);
            File.WriteAllBytes(Path.Combine(customDir, "CustomQuest.exe"), new byte[64]);
            File.WriteAllText(Path.Combine(customDir, "dialogue.json"), "{}");
            // 已收下的自定义游戏内部的运行时/工具：不应成为新的顶级条目。
            Directory.CreateDirectory(Path.Combine(customDir, "MTool", "Tool"));
            File.WriteAllBytes(Path.Combine(customDir, "MTool", "Tool", "nw.exe"), new byte[1024]);
            File.WriteAllText(Path.Combine(customDir, "MTool", "Tool", "tool.json"), "{}");
            Directory.CreateDirectory(Path.Combine(customDir, "data"));
            File.WriteAllBytes(Path.Combine(customDir, "data", "bakinplayer.exe"), new byte[512]);
            File.WriteAllText(Path.Combine(customDir, "data", "a.json"), "{}");
            Directory.CreateDirectory(Path.Combine(customDir, "python312"));
            File.WriteAllBytes(Path.Combine(customDir, "python312", "python.exe"), new byte[512]);

            // 包装层 build：标题应取外层“Wrapped Game”，不是 build。
            var wrappedDir = Path.Combine(genericRoot, "未玩", "Wrapped Game", "build");
            Directory.CreateDirectory(wrappedDir);
            File.WriteAllBytes(Path.Combine(wrappedDir, "Wrapped Game.exe"), new byte[64]);
            File.WriteAllText(Path.Combine(wrappedDir, "notes.txt"), "x");

            // 支持引擎 + NW 宿主：具体名真实主程序比更大的 nw.exe 优先；notification_helper 被过滤。
            var abyssDir = Path.Combine(genericRoot, "未玩", "Abyss Test", "Abyss Test");
            Directory.CreateDirectory(Path.Combine(abyssDir, "data"));
            File.WriteAllBytes(Path.Combine(abyssDir, "nw.exe"), new byte[100000]);
            File.WriteAllBytes(Path.Combine(abyssDir, "深淵の侵蝕.exe"), new byte[64]);
            File.WriteAllBytes(Path.Combine(abyssDir, "notification_helper.exe"), new byte[9000]);
            File.WriteAllText(Path.Combine(abyssDir, "data", "System.json"), "{}");

            // 明确暂不支持的引擎（pygame）：仍应可见，且带具体引擎名。
            var pyDir = Path.Combine(genericRoot, "完结", "PyGame Custom");
            Directory.CreateDirectory(Path.Combine(pyDir, "pygame"));
            File.WriteAllBytes(Path.Combine(pyDir, "PyGameCustom.exe"), new byte[128]);
            File.WriteAllText(Path.Combine(pyDir, "pygame", "a.txt"), "x");
            File.WriteAllBytes(Path.Combine(pyDir, "python313.dll"), new byte[16]);

            // 空 exe 占位（与既有链/宽目录自测相同的桩）不能被当作 generic 游戏收下。
            var emptyDir = Path.Combine(genericRoot, "未玩", "Empty Placeholder");
            Directory.CreateDirectory(emptyDir);
            File.WriteAllBytes(Path.Combine(emptyDir, "Game.exe"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(emptyDir, "note.txt"), "text");

            var gf = EngineDetector.ScanFolder(genericRoot);
            var custom = gf.FirstOrDefault(e => string.Equals(e.RootDir, customDir, StringComparison.OrdinalIgnoreCase));
            Check("扫描新语义：未识别/自定义引擎游戏可见（不再静默丢弃）",
                custom is not null && custom.EngineId == "generic" && custom.EngineName.Contains("未识别"),
                custom is null ? "missing" : $"{custom.EngineId}|{custom.EngineName}|{custom.Reason}");
            var py = gf.FirstOrDefault(e => string.Equals(e.RootDir, pyDir, StringComparison.OrdinalIgnoreCase));
            Check("扫描新语义：明确暂不支持的引擎也可见且引擎名具体（pygame）",
                py is not null && py.EngineId == "generic" && py.EngineName.Contains("pygame"),
                py is null ? "missing" : $"{py.EngineId}|{py.EngineName}");
            var wrapped = gf.FirstOrDefault(e => string.Equals(e.RootDir, wrappedDir, StringComparison.OrdinalIgnoreCase));
            Check("扫描新语义：标题穿过 build 包装层取外层真实游戏文件夹名",
                wrapped is not null && wrapped.Title == "Wrapped Game",
                wrapped is null ? "missing" : $"Title={wrapped.Title}|RootDir={wrapped.RootDir}");
            var abyss = gf.FirstOrDefault(e => string.Equals(e.RootDir, abyssDir, StringComparison.OrdinalIgnoreCase));
            Check("扫描新语义：版本/同名嵌套目录的标题取外层游戏文件夹（不取内层目录名）",
                abyss is not null && abyss.Title == "Abyss Test", abyss is null ? "missing" : abyss.Title);
            Check("主程序选择：具体名真实主程序优先于更大的 nw.exe，notification_helper 被过滤",
                abyss is not null && Path.GetFileName(abyss.ExePath) == "深淵の侵蝕.exe",
                abyss is null ? "missing" : abyss.ExePath);
            Check("扫描新语义：游戏内部运行时/工具（MTool/nw.exe、bakinplayer.exe、python.exe）不被当作独立游戏",
                !gf.Any(e => e.ExePath.Contains("MTool", StringComparison.OrdinalIgnoreCase) ||
                             e.ExePath.Contains("bakinplayer", StringComparison.OrdinalIgnoreCase) ||
                             Path.GetFileName(e.ExePath).Equals("python.exe", StringComparison.OrdinalIgnoreCase)),
                string.Join("；", gf.Select(e => e.ExePath)));
            Check("扫描新语义：空 exe 占位不当作 generic 游戏；结果恰为 4 个真实游戏（无内部工具）",
                gf.Count == 4 && !gf.Any(e => string.Equals(e.RootDir, emptyDir, StringComparison.OrdinalIgnoreCase)),
                $"count={gf.Count}：" + string.Join("；", gf.Select(e => e.Title + "|" + e.EngineId)));
        }
        catch (Exception ex)
        {
            Check("扫描 generic/标题/主程序选择自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(genericRoot)) Directory.Delete(genericRoot, true); } catch { }
        }
    }
}
