using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestGlossaryFixes()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            // ── 1. 只填原文的条目不生效（否则译文里这个词会被删掉） ──
            var g = new GlossaryStore();
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "", Enabled = true });
            var active = g.ActiveFor(null);
            Check("术语表：缺译文的条目不生效", active.Count == 0, "生效 " + active.Count + " 条");

            var (protectedText, map) = g.Protect("勇者の剣");
            var restored = g.Restore(protectedText, map);
            Check("术语表：缺译文不会把原文词删掉", restored == "勇者の剣", restored);

            // ── 2. 长词优先 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });
            g.Entries.Add(new GlossaryEntry { Source = "勇者王", Target = "英雄王", Enabled = true });
            var (p2, m2) = g.Protect("勇者王が来た");
            var r2 = g.Restore(p2, m2);
            Check("术语表：长词优先", r2 == "英雄王が来た" && !r2.Contains("英雄王王"), r2);

            // ── 3. 本游戏覆盖全局 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "全局英雄", Enabled = true });
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "本作英雄", Enabled = true, GameId = "g1" });
            var (p3, m3) = g.Protect("勇者", "g1");
            Check("术语表：本游戏优先于全局", g.Restore(p3, m3, "g1") == "本作英雄", g.Restore(p3, m3, "g1"));

            // ── 4. 保存：原子写 + 留 .bak，内容可回读 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "A", Target = "甲", Enabled = true });
            g.Save();
            var first = File.ReadAllText(path, Encoding.UTF8);
            g.Entries.Add(new GlossaryEntry { Source = "B", Target = "乙", Enabled = true });
            g.Save();
            var hasBak = File.Exists(path + ".bak");
            var reloaded = new GlossaryStore();
            reloaded.Load();
            Check("术语表：保存原子化且留备份", hasBak && first.Contains("甲") && reloaded.Entries.Count >= 2,
                $"bak={hasBak} 回读 {reloaded.Entries.Count} 条");

            // ── 5. 坏档：不覆盖、留副本、不补种子 ──
            File.WriteAllText(path, "{ 这不是 JSON", new UTF8Encoding(false));
            var broken = new GlossaryStore();
            broken.Load();
            var corruptCopies = Directory.GetFiles(AppPaths.DataDir, "glossary.json.corrupt-*");
            var stillBroken = File.ReadAllText(path, Encoding.UTF8).Contains("这不是 JSON");
            Check("术语表：坏档不覆盖原文件", corruptCopies.Length > 0 && stillBroken && broken.Entries.Count == 0,
                $"副本 {corruptCopies.Length} 个，条目 {broken.Entries.Count}");
            foreach (var f in corruptCopies) { try { File.Delete(f); } catch { } }

            // ── 6. 界面：启动后列表就有数据 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "启动", Target = "启动", Enabled = true });
            g.Save();
            var vm = new MainViewModel(new NullUi());
            Check("术语表：启动即加载到界面", vm.GlossaryEntries.Count > 0,
                "列表 " + vm.GlossaryEntries.Count + " 条");
            Check("术语表：缺译文提示文案", vm.GlossaryIncompleteText == "" || vm.GlossaryIncompleteText.Contains("不会生效"),
                vm.GlossaryIncompleteText);
        }
        catch (Exception ex)
        {
            Check("术语表：修复自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try
            {
                if (backup is not null) File.WriteAllBytes(path, backup);
                else if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
            catch { }
        }
    }
}
