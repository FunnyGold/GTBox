using System.IO;
using System.Linq;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>整包翻译：请求耗时统计 + 翻完自动询问回写（用 echo，不联网）。</summary>
    private static void TestWholePackApply(string root)
    {
        var glossaryBackup = File.Exists(AppPaths.GlossaryFile) ? ReadAllBytesRetry(AppPaths.GlossaryFile) : null;
        try
        {
            // 造一个真实可回写的 MV 游戏目录（复制夹具）
            var game = Path.Combine(root, "PackApplyGame");
            if (Directory.Exists(game)) Directory.Delete(game, true);
            // 上一次跑剩的项目/备份会让"没有待翻译条目"，先清干净（保证可重复）
            var staleProj = ProjectStore.PathFor("selftest-pack-apply");
            if (File.Exists(staleProj)) { try { File.Delete(staleProj); } catch { } }
            try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, "selftest-pack-apply"), true); } catch { }
            // 夹具可能就在程序目录（发布包里带着 tests），也可能在仓库根（从 bin 里跑）
            var fixture = new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "tests", "fixtures", "DemoMv"),
                    Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                        "tests", "fixtures", "DemoMv"))
                }
                .FirstOrDefault(Directory.Exists);
            if (fixture is not null) CopyDir(fixture, game);
            if (!Directory.Exists(Path.Combine(game, "www", "data")))
            {
                Check("整包：自动回写（跳过，没有夹具）", true, "未找到 DemoMv 夹具");
                return;
            }
            var before = File.ReadAllText(Path.Combine(game, "www", "data", "Actors.json"));

            var ui = new YesUi();
            var vm = new MainViewModel(ui);
            vm.Settings.ProviderId = "echo";
            vm.Settings.UseGlossary = false;
            vm.Settings.CacheEnabled = false;
            vm.Settings.ContextScope = "file";
            vm.SelectedGame = new GameEntry
            {
                Id = "selftest-pack-apply",
                Title = "PackApply", EngineId = "mv", EngineName = "RPG Maker MV",
                ExePath = Path.Combine(game, "Game.exe"), RootDir = game
            };
            // 等后台刷新（存档/地图）结束，否则命令的 CanExecute=false 会静默不执行
            for (int i = 0; i < 100 && (vm.Busy || !vm.WholePackTranslateCommand.CanExecute(null)); i++)
                Thread.Sleep(100);
            Check("整包：命令可执行", vm.WholePackTranslateCommand.CanExecute(null), "CanExecute=" + vm.WholePackTranslateCommand.CanExecute(null));
            vm.WholePackTranslateCommand.Execute(null);
            // 等整包命令本身结束（AsyncRelayCommand.IsRunning 在 Execute 内同步置位），
            // 不只等 Busy：低配/高负载机器上整包翻译+回写询问可能超过 40 秒，且 Busy 可能短暂为 false。
            for (int i = 0; i < 1800 && (vm.WholePackTranslateCommand.IsRunning || vm.Busy); i++) Thread.Sleep(100);
            Thread.Sleep(600);

            Check("整包：自动回写流程信息", true,
                "Project=" + (vm.Project?.Segments.Count.ToString() ?? "null") +
                " | " + string.Join(" ／ ", ui.Infos.Take(4)).Replace("\n", " "));

            var project = vm.Project;
            Check("整包：产生了请求耗时记录",
                vm.LastTimingSummary.Length > 0 && project is not null &&
                vm.LastTimingSummary.Contains("请求"),
                vm.LastTimingSummary.Split('\n').FirstOrDefault() ?? "(空)");

            var after = File.ReadAllText(Path.Combine(game, "www", "data", "Actors.json"));
            var backups = new GTBox.Core.Storage.BackupService().List("selftest-pack-apply");
            Check("整包：翻完询问回写并落盘",
                after != before && after.Contains("【译】") && backups.Count > 0,
                $"文件已变={after != before}，备份 {backups.Count} 个");

            foreach (var b in backups) { try { new GTBox.Core.Storage.BackupService().Restore(new GameEntry { Id = "selftest-pack-apply", RootDir = game }, b.Id); } catch { } }
            try { Directory.Delete(game, true); } catch { }
            try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, "selftest-pack-apply"), true); } catch { }
        }
        catch (Exception ex)
        {
            Check("整包：自动回写自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try
            {
                if (glossaryBackup is not null) WriteAllBytesRetry(AppPaths.GlossaryFile, glossaryBackup);
                if (File.Exists(AppPaths.GlossaryFile + ".bak")) File.Delete(AppPaths.GlossaryFile + ".bak");
            }
            catch { }
        }
    }

    private static void TestPatchPreview(string root)
    {
        var folder = Path.Combine(root, "DemoPatchPreview");
        CopyDir(FindFixture("DemoMv"), folder);
        var ui = new TrialUi();
        var vm = new MainViewModel(ui);
        vm.SelectedGame = new GameEntry { Id = Guid.NewGuid().ToString("N"), Title = "DemoMv",
            EngineId = "mv", RootDir = folder, ExePath = Path.Combine(folder, "Game.exe") };
        vm.Settings.ProviderId = "echo";
        vm.Settings.AutoScanGlossary = false;
        ui.Adopt = true;
        vm.TrialAsync().GetAwaiter().GetResult();
        var segments = vm.Project!.Segments.Where(s => s.HasTranslation).ToList();
        segments[0].Original += "（旧原文）";
        // Round106：外置 .gtbproj 工程在游戏根目录；写回/撤销会合法更新工程的 LastPatchBackupId/Revision，不属于游戏文件改动，比较时排除工程元数据。
        var before = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".gtbproj", StringComparison.OrdinalIgnoreCase)
                        && !f.Contains(Path.DirectorySeparatorChar + ".gtbox" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(f => f, File.ReadAllBytes);
        ui.Adopt = false;
        vm.ApplyCoreAsync(null, "DemoMv", true).GetAwaiter().GetResult();
        Check("DemoMv 预览与取消", ui.Comparison.Contains("Map001.json") && ui.Comparison.Contains("原文不匹配")
            && ui.Comparison.Contains("缺少译文") && before.All(f => File.ReadAllBytes(f.Key).SequenceEqual(f.Value))
            && vm.Backups.Count == 0);
        ui.Adopt = true;
        vm.ApplyCoreAsync(null, "DemoMv", true).GetAwaiter().GetResult();
        var changed = before.Keys.Where(f => !File.ReadAllBytes(f).SequenceEqual(before[f])).ToList();
        Check("DemoMv 本次备份与写回", changed.Count == 1 && changed[0].EndsWith("Map001.json") && vm.HasPatchBackup,
            vm.StatusText);
        var unrelated = new BackupService().Create(vm.SelectedGame!, new[] { "www/data/Actors.json" }, "manual");
        vm.RefreshBackupList();
        Check("DemoMv 撤销绑定本次备份", unrelated.Id != vm.Project.LastPatchBackupId && vm.HasPatchBackup);
        vm.UndoPatchAsync().GetAwaiter().GetResult();
        Check("DemoMv 撤销后逐文件比对", !vm.HasPatchBackup && before.All(f => File.ReadAllBytes(f.Key).SequenceEqual(f.Value)),
            $"{before.Count} 个文件");
    }

    private static void CopyDir(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        Directory.CreateDirectory(to);
        foreach (var dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(dir.Replace(from, to));
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, file.Replace(from, to), true);
    }
}
