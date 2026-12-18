using System.IO;
using GTBox.Core;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>术语表两个作用域：本游戏 / 通用，新增与列表都要跟着 tab 走。</summary>
    private static void TestGlossaryTabs()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            var vm = new MainViewModel(new YesUi());
            vm.Glossary.Entries.Clear();
            vm.GlossaryEntries.Clear();
            vm.SelectedGame = new GameEntry
            {
                Id = "selftest-tabs", Title = "Tabs", EngineId = "mv", EngineName = "RPG Maker MV",
                ExePath = Path.Combine(AppPaths.DataDir, "tabs.exe"), RootDir = AppPaths.DataDir
            };
            Thread.Sleep(100);

            vm.Glossary.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true, GameId = "selftest-tabs" });
            vm.Glossary.Entries.Add(new GlossaryEntry { Source = "魔王", Target = "魔王大人", Enabled = true, GameId = "" });
            vm.GlossaryEntries.Add(vm.Glossary.Entries[0]);
            vm.GlossaryEntries.Add(vm.Glossary.Entries[1]);

            vm.IsGameTab = true;
            vm.ApplyGlossaryFilterNow();
            var gameView = vm.FilteredGlossary.Select(e => e.Source).ToList();

            vm.IsGlobalTab = true;
            vm.ApplyGlossaryFilterNow();
            var globalView = vm.FilteredGlossary.Select(e => e.Source).ToList();

            Check("术语表：两个作用域各自只显示自己的条目",
                gameView.Count == 1 && gameView[0] == "勇者" && globalView.Count == 1 && globalView[0] == "魔王",
                $"本游戏=[{string.Join(",", gameView)}] 通用=[{string.Join(",", globalView)}]");

            Check("术语表：tab 上有条数", vm.GameTabText.Contains("（1）") && vm.GlobalTabText.Contains("（1）"),
                $"{vm.GameTabText} / {vm.GlobalTabText}");

            // 在"本游戏"页新增 → 归属当前游戏
            vm.IsGameTab = true;
            vm.AddGlossaryCommand.Execute(null);
            var addedInGame = vm.Glossary.Entries.Last();
            // 在"通用"页新增 → 全局
            vm.IsGlobalTab = true;
            vm.AddGlossaryCommand.Execute(null);
            var addedInGlobal = vm.Glossary.Entries.Last();

            Check("术语表：在哪个页新增就存成哪个作用域",
                addedInGame.GameId == "selftest-tabs" && addedInGlobal.GameId == "",
                $"本游戏页→'{addedInGame.GameId}'，通用页→'{addedInGlobal.GameId}'");
        }
        catch (Exception ex)
        {
            Check("术语表：作用域自测不崩", false, ex.GetType().Name + ": " + ex.Message);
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
