using System.IO;
using GTBox.Core;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    private sealed class NullUi : IUiService
    {
        public string? PickFile(string filter, string title) => null;
        public string? PickFolder(string title) => null;
        public string? SaveFile(string filter, string defaultName, string title) => null;
        public bool Confirm(string message, string title = "确认") => false;
        public void Info(string message) { }
        public void Error(string message) { }
        public void OpenFolder(string path) { }
        public void OpenUrl(string url) { }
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
