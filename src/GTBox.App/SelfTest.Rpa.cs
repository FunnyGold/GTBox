using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>从 bin 目录往上找到仓库根，再定位 fixtures。</summary>
    private static string FindFixture(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dir is not null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "fixtures", name);
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return Path.Combine(AppContext.BaseDirectory, "tests", "fixtures", name);
    }
    /// <summary>Ren'Py .rpa 读取：索引解析、条目读取、按扩展名过滤、解包不越界。</summary>
    private static void TestRpaArchive()
    {
        var rpa = Path.Combine(FindFixture("GameRpa"), "game", "archive.rpa");
        try
        {
            var archive = RpaArchive.Open(rpa);
            Check("rpa：读出索引", archive.Entries.Count == 3 && archive.Version.StartsWith("3"),
                $"版本 {archive.Version}，{archive.Entries.Count} 个条目");

            var scripts = archive.ByExtension(".rpy").ToList();
            Check("rpa：按扩展名过滤", scripts.Count == 2,
                string.Join("，", scripts.Select(s => s.Name)));

            var first = scripts.First(s => s.Name.EndsWith("script.rpy"));
            var text = Encoding.UTF8.GetString(archive.ReadEntry(first));
            Check("rpa：能读出条目内容（偏移要异或 key）",
                text.Contains("魔王が城に現れた"), text.Split('\n').FirstOrDefault() ?? "");

            var tmp = Path.Combine(AppPaths.DataDir, "selftest-rpa");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            var n = archive.ExtractTo(tmp, e => e.Extension == ".rpy");
            var dumped = File.Exists(Path.Combine(tmp, "game", "script.rpy"));
            var dumpedExtra = File.Exists(Path.Combine(tmp, "game", "extra.rpy"));
            var dumpedText = dumpedExtra ? File.ReadAllText(Path.Combine(tmp, "game", "extra.rpy")) : "";
            Check("rpa：解包到目录", n == 2 && dumped && dumpedExtra && dumpedText.Contains("追加の台詞"),
                $"解出 {n} 个文件，script.rpy={dumped}，extra.rpy={dumpedExtra}，含追加台词={dumpedText.Contains("追加の台詞")}");
            Directory.Delete(tmp, true);

            // 坏包要抛，而不是给出空结果
            var bad = Path.Combine(AppPaths.DataDir, "selftest-bad.rpa");
            File.WriteAllBytes(bad, Encoding.ASCII.GetBytes("not an rpa file"));
            var threw = false;
            try { RpaArchive.Open(bad); } catch (InvalidDataException) { threw = true; }
            Check("rpa：坏包会明确报错", threw, "抛 InvalidDataException");
            File.Delete(bad);
        }
        catch (Exception ex)
        {
            Check("rpa：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
