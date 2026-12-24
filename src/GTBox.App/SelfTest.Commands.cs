using System.IO;
using GTBox.Core;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    private class NullUi : IUiService
    {
        public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title, string? initialDirectory = null) => null;
    public string? SaveFile(string filter, string defaultName, string title, string? initialDirectory = null) => null;
        public virtual bool Confirm(string message, string title = "确认") => false;
        public void Info(string message) { }
        public void Error(string message) { }
        public void OpenFolder(string path) { }
        public void OpenUrl(string url) { }
    }

    private sealed class TrialUi : NullUi
    {
        public bool Adopt { get; set; }
        public string Comparison { get; private set; } = "";
        public override bool Confirm(string message, string title = "确认")
        {
            Comparison = message;
            return Adopt;
        }
    }

    private static void TestTrialDemo()
    {
        var ui = new TrialUi();
        var vm = new MainViewModel(ui);
        // Round106：外置工程后试翻会把新工程保存到所选游戏根目录；不得直接在 tests/fixtures/DemoMv 上跑（会生成.gtbproj污染后续自检），改用临时副本。
        var folder = Path.Combine(Path.GetTempPath(), "gtbox-trial-demo-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            CopyDir(FindFixture("DemoMv"), folder);
            vm.SelectedGame = new GameEntry { Id = Guid.NewGuid().ToString("N"), Title = "DemoMv",
                EngineId = "mv", RootDir = folder, ExePath = Path.Combine(folder, "Game.exe") };
            vm.Settings.ProviderId = "echo";
            vm.Settings.SourceLang = "ja";
            vm.Settings.TargetLang = "zh-CN";
            vm.Settings.AutoScanGlossary = false;
            vm.TrialAsync().GetAwaiter().GetResult();
            Check("DemoMv 试翻预览", ui.Comparison.Contains("旅の人") && vm.Project?.DoneCount == 0, ui.Comparison);
            ui.Adopt = true;
            vm.TrialAsync().GetAwaiter().GetResult();
            var adopted = vm.Project!.Segments.Where(s => s.HasTranslation).ToList();
            Check("DemoMv 采用同事件译文", adopted.Count is >= 2 and <= 5
                && adopted.All(s => s.File == adopted[0].File), vm.StatusText);
        }
        finally { try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { } }
    }

    private static void TestCommandRefresh()
    {
        try
        {
            var vm = new MainViewModel(new NullUi());
            var mv = new GameEntry
            {
                Id = "selftest-mv", Title = "MV", EngineId = "mv", EngineName = "RPG Maker MV",
                ExePath = Path.Combine(AppPaths.DataDir, "mv.exe"), RootDir = AppPaths.DataDir
            };
            var generic = new GameEntry
            {
                Id = "selftest-generic", Title = "TXT", EngineId = "generic", EngineName = "通用文本",
                ExePath = Path.Combine(AppPaths.DataDir, "txt.exe"), RootDir = AppPaths.DataDir
            };

            vm.SelectedGame = mv;
            Check("命令刷新：MV 游戏可安装作弊", vm.ApplyCheatCommand.CanExecute(null), "mv → enabled");
            int raised = 0;
            vm.ApplyCheatCommand.CanExecuteChanged += (_, _) => raised++;
            vm.SelectedGame = generic;
            Check("命令刷新：非 MV 游戏禁用作弊", !vm.ApplyCheatCommand.CanExecute(null), "generic → disabled");
            Check("命令刷新：切换游戏触发 CanExecuteChanged", raised > 0, "事件次数 " + raised);
            vm.SelectedGame = mv;
            Check("命令刷新：切回 MV 再启用", vm.ApplyCheatCommand.CanExecute(null), "mv again → enabled");
        }
        catch (Exception ex)
        {
            Check("命令刷新：自测可构造 VM", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
