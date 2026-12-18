using System.IO;
using GTBox.Core;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>术语表使用手感：新增术语要清搜索、默认启用、能被界面接管去编辑。</summary>
    private static void TestGlossaryUx()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            var vm = new MainViewModel(new YesUi());
            vm.Glossary.Entries.Clear();
            vm.GlossaryEntries.Clear();
            vm.GlossarySearch = "根本匹配不到的词";       // 模拟"正在搜索"
            var fired = 0;
            vm.GlossaryEntryAdded += _ => fired++;
            var before = vm.FilteredGlossary.Count;

            vm.AddGlossaryCommand.Execute(null);
            Thread.Sleep(150);

            var added = vm.Glossary.Entries.LastOrDefault();
            Check("术语表：新增术语会清掉搜索（不然新行被过滤掉，看着像没反应）",
                string.IsNullOrEmpty(vm.GlossarySearch) && vm.FilteredGlossary.Any(e => ReferenceEquals(e, added)),
                $"搜索=\"{vm.GlossarySearch}\"，列表 {before} → {vm.FilteredGlossary.Count}");
            Check("术语表：新增行默认启用（只有原文没译文时不会生效）",
                added is { Enabled: true } && added.Source == "" && added.Target == "",
                $"Enabled={added?.Enabled}");
            Check("术语表：新增后通知界面去滚动+编辑", fired == 1, $"事件触发 {fired} 次");
            Check("术语表：只有原文没译文时不参与替换",
                !vm.Glossary.ActiveFor(null).Any(e => ReferenceEquals(e, added)),
                "ActiveFor 里没有这条空条目");

            // 主动停用 / 启用的命令仍在
            var entries = vm.Glossary.Entries;
            Check("术语表：清单不为空", entries.Count >= 1, entries.Count + " 条");
        }
        catch (Exception ex)
        {
            Check("术语表：UX 自测不崩", false, ex.GetType().Name + ": " + ex.Message);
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
