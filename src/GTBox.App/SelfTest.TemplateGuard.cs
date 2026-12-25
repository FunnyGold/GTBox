using System.IO;
using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;
using GTBox.Core.Runtime;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>R115：runtime-template 占位符安全全路径守卫（guard/保存/导入边界）。</summary>
    private static void TestTemplateGuardPaths()
    {
        var good = "Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧";
        var valid = "饲料 ⟦0⟧ 背包 ⟦1⟧/10⟦2⟧";
        Check("R115占位符：合法⟦n⟧模板通过", TemplatePlaceholderGuard.IsValid(good, valid));
        Check("R115占位符：编号集合相同但乱序仍合法", TemplatePlaceholderGuard.IsValid(good, "饲料 ⟦2⟧ 背包 ⟦0⟧/10⟦1⟧"));
        Check("R115占位符：缺失编号拒绝", !TemplatePlaceholderGuard.IsValid(good, "饲料 ⟦0⟧ 背包 ⟦1⟧/10"));
        Check("R115占位符：重复编号拒绝", !TemplatePlaceholderGuard.IsValid(good, "饲料 ⟦0⟧ 背包 ⟦0⟧/10⟦1⟧"));
        Check("R115占位符：多余编号拒绝", !TemplatePlaceholderGuard.IsValid(good, "饲料 ⟦0⟧ 背包 ⟦1⟧/10⟦2⟧⟦3⟧"));
        Check("R115占位符：残留bracket拒绝", !TemplatePlaceholderGuard.IsValid("XY ⟦0⟧", "XY ⟦0⟧ ⟦"));
        Check("R115占位符：普通段无⟦⟧不受影响", TemplatePlaceholderGuard.IsAcceptableSegment("runtime", "Start Game", "开始游戏"));
        Check("R115占位符：模板空译文待译允许", TemplatePlaceholderGuard.IsAcceptableSegment("runtime-template", good, ""));
        Check("R115占位符：模板非法非空拒绝", !TemplatePlaceholderGuard.IsAcceptableSegment("runtime-template", good, "坏⟦0⟧"));

        var baseDir = Path.Combine(Path.GetTempPath(), "selftest-tmpl-" + Environment.ProcessId + "-" + DateTime.UtcNow.Ticks);
        Directory.CreateDirectory(baseDir);
        try
        {
            var project = new TranslationProject
            {
                GameId = "selftest-tmpl-" + Guid.NewGuid().ToString("N"),
                GameTitle = "TemplateGuardSelftest",
                SourceLang = "en",
                TargetLang = "zh-CN",
                Segments = new List<Segment>
                {
                    new() { Id = "t1", File = "a.js", Locator = "1", Original = good, Translated = "", Kind = "runtime-template" },
                    new() { Id = "n1", File = "a.js", Locator = "2", Original = "Start Game", Translated = "开始游戏", Kind = "runtime" }
                }
            };
            var outDir = Path.Combine(baseDir, "out");
            Directory.CreateDirectory(outDir);
            var badPath = Path.Combine(outDir, "bad.gtbproj");
            var okPath = Path.Combine(outDir, "ok.gtbproj");
            project.Segments[0].Translated = "坏⟦0⟧ ⟦1⟧";
            var savedBad = ProjectStore.SaveCopyToPath(project, badPath, out var badError);
            Check("R115保存：非法runtime-template拒绝写盘并明确报错", !savedBad && !File.Exists(badPath) && badError.Contains("动态模板", StringComparison.Ordinal));
            project.Segments[0].Translated = valid;
            var savedOk = ProjectStore.SaveCopyToPath(project, okPath, out var okError);
            Check("R115保存：合法模板+普通段可正常写盘", savedOk && File.Exists(okPath) && string.IsNullOrEmpty(okError),
                okError + " " + (File.Exists(okPath) ? "exists" : "missing"));
            var ordinaryOnly = new TranslationProject
            {
                GameId = "selftest-tmpl-ordinary-" + Guid.NewGuid().ToString("N"),
                GameTitle = "Ordinary", SourceLang = "en", TargetLang = "zh-CN",
                Segments = new List<Segment> { new() { Id = "n1", File = "a.js", Locator = "1", Original = "No markers here", Translated = "普通译文没有标记", Kind = "runtime" } }
            };
            var ordinaryPath = Path.Combine(outDir, "ordinary.gtbproj");
            Check("R115保存：普通条目无⟦⟧不误报", ProjectStore.SaveCopyToPath(ordinaryOnly, ordinaryPath, out _) && File.Exists(ordinaryPath));

            // 导入边界：非法译文拒绝写入该段（保留旧值、标Failed并汇总 Rejected）；合法译文再导入成功。
            var badJson = Path.Combine(baseDir, "bad.json");
            var goodJson = Path.Combine(baseDir, "good.json");
            File.WriteAllText(badJson, "{\"Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧\":\"饲料 ⟦0⟧ 背包 ⟦0⟧/10⟦1⟧\"}", new UTF8Encoding(false));
            File.WriteAllText(goodJson, "{\"Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧\":\"饲料 ⟦0⟧ 背包 ⟦1⟧/10⟦2⟧\"}", new UTF8Encoding(false));
            var importProject = new TranslationProject
            {
                GameId = project.GameId, SourceLang = "en", TargetLang = "zh-CN",
                Segments = new List<Segment> { new() { Id = "t1", File = "a.js", Locator = "1", Original = good, Translated = "", Kind = "runtime-template" } }
            };
            var badRes = PortableText.Import(importProject, badJson, "json");
            var seg = importProject.Segments[0];
            Check("R115导入：CSV/JSON类非法模板占位拒绝写入、旧值不变、标Failed", badRes.Rejected == 1 && badRes.Updated == 0
                && string.IsNullOrEmpty(seg.Translated) && seg.Failed && seg.Error.Contains("动态模板", StringComparison.Ordinal),
                $"rej={badRes.Rejected} upd={badRes.Updated} trans={seg.Translated} failed={seg.Failed}");
            var goodRes = PortableText.Import(importProject, goodJson, "json");
            Check("R115导入：合法模板占位可正常导入", goodRes.Rejected == 0 && goodRes.Updated == 1
                && seg.Translated == valid && !seg.Failed, $"rej={goodRes.Rejected} upd={goodRes.Updated} trans={seg.Translated}");
            var ordinaryImport = new TranslationProject
            {
                GameId = project.GameId, SourceLang = "en", TargetLang = "zh-CN",
                Segments = new List<Segment> { new() { Id = "n1", File = "a.js", Locator = "2", Original = "Start Game", Translated = "", Kind = "runtime" } }
            };
            var normalJson = Path.Combine(baseDir, "normal.json");
            File.WriteAllText(normalJson, "{\"Start Game\":\"开始游戏\"}", new UTF8Encoding(false));
            var normalRes = PortableText.Import(ordinaryImport, normalJson, "json");
            Check("R115导入：普通条目无⟦⟧照常导入", normalRes.Rejected == 0 && normalRes.Updated == 1
                && ordinaryImport.Segments[0].Translated == "开始游戏");

            // 字典防线：非法模板不进普通词典、不崩；合法模板保留；空译文待译不算非法。
            var rd = RuntimeDictionary.FromSegments(new[]
            {
                new Segment { Id = "t1", File = "a.js", Locator = "1", Original = good, Translated = "饲料 ⟦0⟧ 背包 ⟦0⟧/10⟦1⟧", Kind = "runtime-template" },
                new Segment { Id = "n1", File = "a.js", Locator = "2", Original = "Start Game", Translated = "开始游戏", Kind = "runtime" }
            });
            Check("R115字典：非法模板跳过、RejectedTemplates=1、不进普通词典", rd.RejectedTemplates == 1 && rd.TemplateRules.Count == 0
                && rd.Count == 1 && rd.Entries.ContainsKey("Start Game"));
        }
        finally
        {
            try { Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }
}
