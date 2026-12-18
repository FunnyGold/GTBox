using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>2026-12-07 审查：导出/导入与命中统计的边界情况。</summary>
    private static void TestAuditRound2()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            var project = new TranslationProject
            {
                GameId = "selftest-audit2", GameTitle = "Audit2", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            project.Segments.Add(new Segment
            {
                Id = "n1", File = "Map001.json", Locator = "1", Kind = "message",
                Original = "第一行\n第二行", Translated = ""          // 原文含换行
            });
            project.Segments.Add(new Segment
            {
                Id = "q1", File = "Map001.json", Locator = "2", Kind = "message",
                Original = "他说\"你好\"，然后走了", Translated = ""    // 含引号和逗号
            });
            project.Segments.Add(new Segment
            {
                Id = "c1", File = "", Locator = "3", Kind = "message",
                Original = "无归属文件的文本", Translated = ""          // File 为空
            });

            var dir = Path.Combine(AppPaths.DataDir, "selftest-audit2");
            Directory.CreateDirectory(dir);

            // ── A. CSV：原文含换行也要能往返 ──
            var csvPath = Path.Combine(dir, "a.csv");
            PortableText.ExportCsv(project, csvPath, new ExportOptions(), project.Segments);
            var text = File.ReadAllText(csvPath, Encoding.UTF8);
            // 在文件里把三行译文填上（用 id 开头定位，模拟人手工填）
            var filled = text
                .Replace("n1,\"第一行\n第二行\",", "n1,\"第一行\n第二行\",译文甲,")
                .Replace("q1,\"他说\"\"你好\"\"，然后走了\",", "q1,\"他说\"\"你好\"\"，然后走了\",译文乙,")
                .Replace("c1,无归属文件的文本,", "c1,无归属文件的文本,译文丙,");
            File.WriteAllText(csvPath, filled, new UTF8Encoding(false));
            var res = PortableText.Import(project, csvPath);
            Check("审查：CSV 原文含换行/引号能往返",
                res.Updated == 3 &&
                project.Segments[0].Translated == "译文甲" &&
                project.Segments[1].Translated == "译文乙" &&
                project.Segments[2].Translated == "译文丙",
                res.Summary);

            // ── B. 预览不应该把术语的命中次数刷上去 ──
            var g = new GlossaryStore();
            g.Entries.Clear();
            var hero = new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true };
            g.Entries.Add(hero);
            var before = hero.Hits;
            for (int i = 0; i < 5; i++) TextGuard.Preview("勇者が来た", g, null, true, true);
            Check("审查：预览不计入命中次数", hero.Hits == before,
                $"预览 5 次后命中 {hero.Hits}（之前 {before}）");

            // ── C. 分片导出：File 为空的段落不能丢 ──
            var splitDir = Path.Combine(dir, "split");
            var split = PortableText.ExportSplit(project, splitDir, new ExportOptions(), project.Segments);
            var files = Directory.GetFiles(splitDir, "*.csv").Select(Path.GetFileName).ToList();
            Check("审查：分片导出保留无文件归属的条目",
                split.Segments == 3 && files.Any(f => f!.StartsWith("未分类")),
                string.Join("、", files));

            // ── D. 导入：没有任何匹配时不能改坏数据 ──
            var beforeText = project.Segments[0].Translated;
            var junk = Path.Combine(dir, "junk.csv");
            File.WriteAllText(junk, "\uFEFFid,原文,译文\nzzz,不存在的原文,乱写\n", new UTF8Encoding(false));
            var res2 = PortableText.Import(project, junk);
            Check("审查：没有匹配的导入不改数据",
                res2.Updated == 0 && res2.Unmatched == 1 && project.Segments[0].Translated == beforeText,
                res2.Summary);

            // ── E. MV 的 \% 转义也要保护（以前只保护 %1，会把反斜杠吃掉） ──
            var percentSrc = "確率は100\\%です";
            var (pText, pMap) = ControlCodeGuard.Protect(percentSrc);
            var (pBack, pLost) = ControlCodeGuard.Restore(pText, pMap);
            Check("审查：\\% 转义受保护",
                pMap.Count == 1 && pBack == percentSrc && pLost.Count == 0,
                $"{pText} → {pBack}");

            // ── F. JSON 不带 id，所以导出时忽略控制码保护（避免静默对不上） ──
            var codeProject = new TranslationProject
            {
                GameId = "selftest-audit2-json", GameTitle = "J", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            codeProject.Segments.Add(new Segment
            {
                Id = "j1", File = "Map001.json", Locator = "1", Kind = "message",
                Original = "勇者が\\N[1]を守る", Translated = ""
            });
            var jsonPath = Path.Combine(dir, "code.json");
            PortableText.ExportJson(codeProject, jsonPath,
                new ExportOptions { ProtectControlCodes = true }, codeProject.Segments);
            var jsonText = File.ReadAllText(jsonPath, Encoding.UTF8);
            var node = System.Text.Json.Nodes.JsonNode.Parse(jsonText) as System.Text.Json.Nodes.JsonObject;
            var metaFlag = node?["GTBox_Meta_DO_NOT_REMOVE"]?["protectControlCodes"]?.GetValue<bool>() ?? true;
            node!["勇者が\\N[1]を守る"] = "英雄守护\\N[1]";
            File.WriteAllText(jsonPath, node.ToJsonString(), new UTF8Encoding(false));
            var resJson = PortableText.Import(codeProject, jsonPath);
            Check("审查：JSON 导出忽略控制码保护且能回填",
                jsonText.Contains("\\N[1]") && !jsonText.Contains("⟦G1⟧") && !metaFlag &&
                resJson.Updated == 1 && codeProject.Segments[0].Translated == "英雄守护\\N[1]",
                $"meta={metaFlag}｜{resJson.Summary}");

            // ── G. 关窗前把没落盘的术语编辑写下去 ──
            var g2 = new GlossaryStore();
            g2.Entries.Clear();
            var editEntry = new GlossaryEntry { Source = "守门人", Target = "门卫", Enabled = true };
            g2.Entries.Add(editEntry);
            g2.Save();

            var ui = new YesUi();
            var vm = new MainViewModel(ui);
            vm.ReloadGlossary();
            // 改的是 VM 自己那份条目（界面上编辑的就是它）
            var vmEntry = vm.Glossary.Entries.First(e => e.Source == "守门人");
            vmEntry.Target = "看守";
            vm.SaveGlossaryDebounced();           // 只是挂了个 800ms 定时器
            vm.FlushGlossary();                   // 相当于马上关窗
            var reloaded = new GlossaryStore();
            reloaded.Load();
            Check("审查：关窗前保存未落盘的术语编辑",
                reloaded.Entries.Any(e => e.Source == "守门人" && e.Target == "看守"),
                "读回：" + string.Join("/", reloaded.Entries.Select(e => e.Source + "=" + e.Target)));

            // ── H. 日志要能实时反映到界面（进度条下面那一行） ──
            var logVm = new MainViewModel(new YesUi());
            Log.Info("自测：日志行 自测标记");
            Check("审查：实时日志行", logVm.LastLogLine.Contains("自测：日志行") && logVm.LogLines.Count > 0,
                logVm.LastLogLine);

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("审查（第二轮）：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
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
