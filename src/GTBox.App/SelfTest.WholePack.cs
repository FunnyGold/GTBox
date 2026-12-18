using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestWholePack()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            // ── 1. 分块：整包 = 每份数据文件一个请求（批次上限放大到 400） ──
            var project = new TranslationProject
            {
                GameId = "selftest-wholepack", GameTitle = "Pack", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            for (int i = 0; i < 30; i++)
                project.Segments.Add(new Segment
                {
                    Id = "a" + i, File = "Map001.json", Locator = i.ToString(), Kind = "message",
                    Original = "セリフ " + i
                });
            project.Segments.Add(new Segment
            {
                Id = "b0", File = "Map002.json", Locator = "0", Kind = "message", Original = "別の台詞"
            });

            var wholePack = TranslationService.PreviewChunks(project.Segments.ToList(), 12, 2000, "file");
            var mapMode = TranslationService.PreviewChunks(project.Segments.ToList(), 12, 2000, "map");
            Check("整包：一份文件一个请求", wholePack.Count == 2 && wholePack[0].Count == 30,
                $"{wholePack.Count} 个请求 / 首个 {wholePack[0].Count} 条（地图模式是 {mapMode.Count} 个请求）");
            Check("整包：带「同一份数据文件」的上下文提示",
                wholePack[0].Hint is not null && wholePack[0].Hint!.Contains("同一份数据文件"),
                wholePack[0].Hint ?? "没有提示");

            // ── 2. 走完整整包翻译（echo，不联网） ──
            ProjectStore.Save(project);
            var ui = new YesUi();
            var vm = new MainViewModel(ui);
            vm.Settings.ProviderId = "echo";
            vm.Settings.UseGlossary = false;
            vm.Settings.CacheEnabled = false;
            vm.Settings.ContextScope = "event";
            // 整包翻译需要「选中的游戏」，选中后会从磁盘加载项目
            vm.SelectedGame = new GameEntry
            {
                Id = "selftest-wholepack", Title = "Pack", EngineId = "mv", EngineName = "RPG Maker MV",
                ExePath = Path.Combine(AppPaths.DataDir, "pack.exe"), RootDir = AppPaths.DataDir
            };
            for (int i = 0; i < 100 && vm.Project is null; i++) Thread.Sleep(50);

            vm.WholePackTranslateCommand.Execute(null);
            for (int i = 0; i < 200 && vm.Busy; i++) Thread.Sleep(100);
            Thread.Sleep(400);

            var target = vm.Project;
            var done = target?.Segments.Count(s => s.HasTranslation) ?? -1;
            Check("整包：翻译后全部落库", target is not null && done == target.Segments.Count,
                $"{done}/{target?.Segments.Count ?? 0} 条");
            // v1.45 起整包只在运行期间临时切到 file，跑完要还原用户原来的设置
            Check("整包：跑完还原上下文设置", vm.Settings.ContextScope == "event",
                vm.Settings.ContextScope);

            var projFile = ProjectStore.PathFor("selftest-wholepack");
            if (File.Exists(projFile)) { try { File.Delete(projFile); } catch { } }
        }
        catch (Exception ex)
        {
            Check("整包：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try
            {
                if (backup is not null) File.WriteAllBytes(path, backup);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
            catch { }
        }
    }
}
