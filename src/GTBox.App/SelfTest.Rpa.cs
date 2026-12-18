using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Ren'Py .rpa 读取：索引、条目内容、解包、坏包，以及分片/穿越路径的安全行为。</summary>
    private static void TestRpaArchive()
    {
        var rpa = Path.Combine(FindFixture("GameRpa"), "game", "archive.rpa");
        try
        {
            var archive = RpaArchive.Open(rpa);
            Check("rpa：读出索引", archive.Entries.Count == 8 && archive.Version.StartsWith("3"),
                $"版本 {archive.Version}，{archive.Entries.Count} 个条目");

            var scripts = archive.ByExtension(".rpy").ToList();
            Check("rpa：按扩展名过滤", scripts.Count == 3,
                string.Join("，", scripts.Select(s => s.Name)));

            var first = scripts.First(s => s.Name.EndsWith("script.rpy"));
            var text = Encoding.UTF8.GetString(archive.ReadEntry(first));
            Check("rpa：能读出条目内容（偏移要异或 key）",
                text.Contains("魔王が城に現れた"), text.Split('\n').FirstOrDefault() ?? "");

            var tmp = Path.Combine(AppPaths.DataDir, "selftest-rpa");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            var skipped = new List<string>();
            var n = archive.ExtractTo(tmp, e => e.Extension == ".rpy", skipped.Add);
            var dumped = File.Exists(Path.Combine(tmp, "game", "script.rpy"));
            var dumpedExtra = File.Exists(Path.Combine(tmp, "game", "extra.rpy"));
            var dumpedText = dumpedExtra ? File.ReadAllText(Path.Combine(tmp, "game", "extra.rpy")) : "";
            Check("rpa：解包到目录", n == 2 && dumped && dumpedExtra && dumpedText.Contains("追加の台詞"),
                $"解出 {n} 个文件，跳过 {skipped.Count} 个");

            // 分片条目：不能悄悄写出半截文件
            var split = archive.Entries.First(e => e.Name.EndsWith("split.rpy"));
            Check("rpa：分片条目标记为不可解包", split.Split && !split.CanExtract, $"Split={split.Split} CanExtract={split.CanExtract}");
            var threw = false;
            try { archive.ReadEntry(split); } catch (NotSupportedException) { threw = true; }
            Check("rpa：读分片条目会明确报错（不返回残片）", threw, "抛 NotSupportedException");

            // 穿越 / 绝对路径：既不写出去，也要能在跳过列表里看到
            var evil = archive.Entries.Where(e => e.Name.Contains("evil")).ToList();
            Check("rpa：穿越/绝对路径条目标记为不可解包",
                evil.Count == 4 && evil.All(e => !e.CanExtract),
                string.Join("，", evil.Select(e => e.Name)));

            var tmpAll = Path.Combine(AppPaths.DataDir, "selftest-rpa-all");
            if (Directory.Exists(tmpAll)) Directory.Delete(tmpAll, true);
            var skippedAll = new List<string>();
            archive.ExtractTo(tmpAll, null, skippedAll.Add);
            var escaped = Directory.Exists(tmpAll)
                ? Directory.GetFiles(tmpAll, "*evil*", SearchOption.AllDirectories).Length
                : 0;
            Check("rpa：解包会跳过这些条目（不写到目录外）",
                skippedAll.Count(s => s.Contains("evil")) == 4 && escaped == 0,
                "跳过：" + string.Join("，", skippedAll.Distinct()));
            Directory.Delete(tmpAll, true);
            Directory.Delete(tmp, true);

            // 坏包要抛，而不是给出空结果
            var bad = Path.Combine(AppPaths.DataDir, "selftest-bad.rpa");
            File.WriteAllBytes(bad, Encoding.ASCII.GetBytes("not an rpa file"));
            var badThrew = false;
            try { RpaArchive.Open(bad); } catch (InvalidDataException) { badThrew = true; }
            Check("rpa：坏包会明确报错", badThrew, "抛 InvalidDataException");
            File.Delete(bad);
        }
        catch (Exception ex)
        {
            Check("rpa：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
