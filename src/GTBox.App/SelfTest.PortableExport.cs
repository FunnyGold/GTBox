using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestPortableExport()
    {
        try
        {
            var project = new TranslationProject
            {
                GameId = "selftest-export", GameTitle = "Export", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            project.Segments.Add(new Segment
            {
                Id = "e1", File = "Map001.json", Locator = "第 1 行", Kind = "message",
                Original = "こんにちは", Translated = "你好"
            });
            project.Segments.Add(new Segment
            {
                Id = "e2", File = "Map001.json", Locator = "第 2 行", Kind = "message",
                Original = "Hello there", Translated = ""
            });
            project.Segments.Add(new Segment
            {
                Id = "e3", File = "Map002.json", Locator = "第 3 行", Kind = "message",
                Original = "勇者が\\N[1]を守る", Translated = ""
            });
            project.Segments.Add(new Segment
            {
                Id = "e4", File = "Map002.json", Locator = "第 4 行", Kind = "message",
                Original = "Hello there", Translated = ""      // 和 e2 同原文，验证去重/多段回填
            });

            var dir = Path.Combine(AppPaths.DataDir, "selftest-export");
            Directory.CreateDirectory(dir);

            // ── 1. CSV：带 id 表头 + 按语言筛选 ──
            var enOnly = project.Segments.Where(s => LangDetect.Detect(s.Original) == LangKind.English).ToList();
            var csvPath = Path.Combine(dir, "en.csv");
            var n = PortableText.ExportCsv(project, csvPath,
                new ExportOptions { GameId = project.GameId }, enOnly);
            var csv = File.ReadAllText(csvPath, Encoding.UTF8);
            Check("导出：只导英语（CSV）", n == 2 && csv.Contains("id,原文,译文"), $"{n} 条 / 表头 {(csv.StartsWith("\uFEFFid,") ? "带BOM" : "无BOM")}");

            // ── 2. 填两行译文后按 id 回填（同原文的两条都要更新） ──
            var lines = csv.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder();
            sb.AppendLine(lines[0].TrimStart('\uFEFF'));
            sb.AppendLine("e2,Hello there,你好啊,,,");
            sb.AppendLine("e4,Hello there,你好啊,,,");
            File.WriteAllText(csvPath, sb.ToString(), new UTF8Encoding(false));
            var res = PortableText.Import(project, csvPath);
            Check("导入：按 id 回填同原文的多条",
                res.Updated == 2 && project.Segments.First(s => s.Id == "e2").Translated == "你好啊" &&
                project.Segments.First(s => s.Id == "e4").Translated == "你好啊",
                res.Summary);

            // ── 3. 老格式 CSV（原文,译文,...）仍然能导 ──
            var legacy = Path.Combine(dir, "legacy.csv");
            File.WriteAllText(legacy, "\uFEFF" + "原文,译文\r\nこんにちは,你好呀\r\n", new UTF8Encoding(false));
            var res2 = PortableText.Import(project, legacy);
            Check("导入：兼容老格式 CSV（按原文）",
                res2.Updated == 1 && project.Segments.First(s => s.Id == "e1").Translated == "你好呀",
                res2.Summary);

            // ── 4. JSONL：带 id，逐行回填 ──
            var jsonlPath = Path.Combine(dir, "all.jsonl");
            var n3 = PortableText.ExportJsonLines(project, jsonlPath, new ExportOptions { GameId = project.GameId });
            var jsonlLines = File.ReadAllLines(jsonlPath, Encoding.UTF8);
            var patched = new List<string>();
            foreach (var line in jsonlLines)
            {
                if (line.Contains("\"e3\"")) patched.Add(line.Replace("\"dst\":\"\"", "\"dst\":\"英雄守着⟦G1⟧\""));
                else patched.Add(line);
            }
            File.WriteAllText(jsonlPath, string.Join("\n", patched) + "\n", new UTF8Encoding(false));
            var res3 = PortableText.Import(project, jsonlPath);
            var e3 = project.Segments.First(s => s.Id == "e3");
            Check("导出/导入：JSONL 带 id 且还原控制码",
                n3 == 4 && res3.Updated >= 1 && e3.Translated.Contains("\\N[1]") && e3.Translated.Contains("英雄守着"),
                $"{res3.Summary}｜{e3.Translated}");

            // ── 5. 导出时保护控制码：原文变成占位符，导入时用段落原文重建映射还原 ──
            var guardedPath = Path.Combine(dir, "guarded.csv");
            PortableText.ExportCsv(project, guardedPath,
                new ExportOptions { ProtectControlCodes = true, GameId = project.GameId },
                project.Segments.Where(s => s.Id == "e3").ToList());
            var guarded = File.ReadAllText(guardedPath, Encoding.UTF8);
            var rows = guarded.Replace("\r\n", "\n").Split('\n');
            var newCsv = rows[0] + "\ne3,勇者が⟦G1⟧を守る,英雄守护⟦G1⟧,,,\n";
            File.WriteAllText(guardedPath, newCsv, new UTF8Encoding(false));
            var res4 = PortableText.Import(project, guardedPath);
            Check("导出/导入：控制码保护往返",
                guarded.Contains("⟦G1⟧") && e3.Translated == "英雄守护\\N[1]" && res4.RestoredCodes > 0,
                $"导出含占位符｜导入后 {e3.Translated}｜还原 {res4.RestoredCodes} 处");

            // ── 6. 术语表随包导出 ──
            var withGloss = Path.Combine(dir, "withgloss.json");
            PortableText.ExportJson(project, withGloss, new ExportOptions
            {
                WithGlossary = true,
                GameId = project.GameId,
                Glossary = new List<GlossaryEntry>
                {
                    new() { Source = "勇者", Target = "英雄", Enabled = true }
                }
            }, project.Segments.Take(1).ToList());
            var sidecar = Path.Combine(dir, "withgloss.glossary.tsv");
            Check("导出：术语表随包", File.Exists(sidecar) &&
                  File.ReadAllText(sidecar, Encoding.UTF8).Contains("英雄"), sidecar);

            // ── 7. 只有未翻译 ──
            var onlyPending = project.Segments.Where(s => !s.HasTranslation).ToList();
            var pendingPath = Path.Combine(dir, "pending.jsonl");
            var n5 = PortableText.ExportJsonLines(project, pendingPath, null, onlyPending);
            Check("导出：只导未翻译", n5 == onlyPending.Count && n5 <= 3, $"{n5} 条");
            // 导入时译文里出现"越界占位符"（该段原文没有 G9 这个码）：不阻断导入，但要计入 StrayTokens
            var strayCsv = Path.Combine(dir, "stray.csv");
            File.WriteAllText(strayCsv,
                "id,原文,译文,文件,定位,类型\n" +
                "a|b,\\\\N[1]说话,【残留】⟦G9⟧测试,fileA,0,message\n",
                new UTF8Encoding(true));
            var strayProject = new TranslationProject
            {
                GameId = "stray", GameTitle = "stray", EngineId = "generic",
                Segments = new List<Segment>
                {
                    new() { Id = "a|b", File = "fileA", Locator = "0", Original = "\\\\N[1]说话", Kind = "message" },
                }
            };
            var strayRes = PortableText.Import(strayProject, strayCsv);
            Check("导入：越界占位符要计入残留提示（不阻断导入）",
                strayRes.StrayTokens == 1 && strayRes.Updated == 1 &&
                strayProject.Segments[0].Translated!.Contains("⟦G9⟧"),
                strayRes.Summary);

            // ── 8. 分片导出：每个数据文件一份 CSV + _index.csv ──
            var splitProject = new TranslationProject
            {
                GameId = "selftest-split", GameTitle = "Split", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            void Add(string id, string file, string original) =>
                splitProject.Segments.Add(new Segment
                {
                    Id = id, File = file, Locator = "x", Kind = "message", Original = original
                });
            Add("s1", "www/data/Map001.json", "こんにちは");
            Add("s2", "www/data/Map002.json", "さようなら");
            Add("s3", "www/data/Map002.json", "ありがとう");
            Add("s4", "其它/Map002.json", "おはよう");     // 同名文件、不同目录 → 不能撞名

            var splitDir = Path.Combine(dir, "split");
            var split = PortableText.ExportSplit(splitProject, splitDir,
                new ExportOptions { GameId = splitProject.GameId },
                splitProject.Segments);
            var csvFiles = Directory.GetFiles(splitDir, "*.csv")
                .Where(f => !Path.GetFileName(f).StartsWith("_index")).ToList();
            Check("分片导出：每份数据文件一个 CSV", split.Files == 3 && csvFiles.Count == 3 &&
                  File.Exists(Path.Combine(splitDir, "_index.csv")),
                $"{split.Files} 个文件 / 磁盘上 {csvFiles.Count} 个 CSV");

            var map2 = csvFiles.First(f => Path.GetFileName(f) == "www_data_Map002.csv");
            var map2Rows = File.ReadAllText(map2, Encoding.UTF8).Replace("\r\n", "\n").Split('\n');
            Check("分片导出：同名文件不撞名且内容正确",
                File.Exists(Path.Combine(splitDir, "其它_Map002.csv")) &&
                map2Rows.Count(l => l.StartsWith("s2,") || l.StartsWith("s3,")) == 2,
                Path.GetFileName(map2) + " / " + string.Join("、", csvFiles.Select(Path.GetFileName)));

            // 分片文件能单独回填，不影响别的分片
            File.WriteAllText(map2, map2Rows[0] + "\ns2,さようなら,再见,,,\ns3,ありがとう,谢谢,,,\n",
                new UTF8Encoding(false));
            var resSplit = PortableText.Import(splitProject, map2);
            Check("分片导入：只影响本分片",
                resSplit.Updated == 2 &&
                splitProject.Segments.First(s => s.Id == "s2").Translated == "再见" &&
                splitProject.Segments.First(s => s.Id == "s3").Translated == "谢谢" &&
                splitProject.Segments.First(s => s.Id == "s1").Translated == "",
                resSplit.Summary);

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("导出交换文件：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
