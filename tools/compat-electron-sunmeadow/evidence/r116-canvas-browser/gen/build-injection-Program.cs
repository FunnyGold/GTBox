// R116 浏览器验证用的小词典生成器（数据只用于本审计的真实 Canvas2D 验证页面）。
// 这里提供的 Segment 只复刻本审计用到的真实 GTBox.Core.Models.Segment 公开字段；
// RuntimeDictionary.FromSegments / ToJson* 与 RuntimeInjection.BuildScript 均为仓库 HEAD 的真实源码。
namespace GTBox.Core.Models
{
    public sealed class Segment
    {
        public string File { get; set; } = "";
        public string Locator { get; set; } = "";
        public string Original { get; set; } = "";
        public string Translated { get; set; } = "";
        public string Kind { get; set; } = "other";
    }
}

namespace R116Gen
{
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.Json;
    using GTBox.Core.Models;
    using GTBox.Core.Runtime;

    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 1) { Console.Error.WriteLine("usage: R116Gen <outDir>"); return 2; }
            Console.OutputEncoding = new UTF8Encoding(false);
            var outDir = args[0];
            Directory.CreateDirectory(outDir);

            Segment Literal(string id, string original, string translated) => new()
            {
                File = "browser/test.html", Locator = "dict:" + id, Original = original, Translated = translated, Kind = "runtime"
            };
            Segment Template(string id, string original, string translated) => new()
            {
                File = "browser/test.html", Locator = "tpl:" + id, Original = original, Translated = translated, Kind = "runtime-template"
            };

            var segs = new List<Segment>
            {
                Literal("options", "Options", "选项"),
                Literal("start", "Start Game", "开始游戏"),
                Literal("ethan", "Ethan", "伊森"),
                Literal("turnip", "turnip", "萝卜"),
                Literal("rain", "(The rain waters them today.)", "(今天下雨，会替它们浇水。)"),
                // 主模板与任务给定一致：⟦2⟧ 在英文中捕获结尾空串（真实游戏模板的常见可选尾部形态）。
                Template("planted", "Planted ⟦0⟧ ⟦1⟧. Water them every day!⟦2⟧", "种下了 ⟦0⟧ 个⟦1⟧。记得每天浇水！⟦2⟧"),
                // 用于验证捕获值 Ethan 经完整词典回填为“伊森”，而不是仅做字面整句匹配。
                Template("meet", "Meet ⟦0⟧ by the river.", "在河边见⟦0⟧。"),
            };

            var dict = RuntimeDictionary.FromSegments(segs);
            var script = RuntimeInjection.BuildScript(dict, enginePatch: false);
            var templatesJson = dict.ToJsonTemplates();
            File.WriteAllText(Path.Combine(outDir, "injection.js"), script, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "dictionary.normalized.json"), dict.ToJson(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "dictionary.raw.json"), dict.ToJsonRaw(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "templates.json"), templatesJson, new UTF8Encoding(false));

            static string Sha256(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
            var srcInjection = @"H:\File\DeepSeek\GTBox\src\GTBox.Core\Runtime\RuntimeInjection.cs";
            var srcDict = @"H:\File\DeepSeek\GTBox\src\GTBox.Core\Runtime\RuntimeDictionary.cs";
            var summary = new StringBuilder();
            summary.AppendLine("R116 BuildScript generator summary");
            summary.AppendLine("generatedAtUtc=" + DateTime.UtcNow.ToString("O"));
            summary.AppendLine("runtimeInjectionSha256=" + Sha256(srcInjection));
            summary.AppendLine("runtimeDictionarySha256=" + Sha256(srcDict));
            summary.AppendLine("literalCount=" + dict.Count);
            summary.AppendLine("rawEntryCount=" + dict.RawEntries.Count);
            summary.AppendLine("templateRuleCount=" + dict.TemplateRules.Count);
            summary.AppendLine("rejectedTemplates=" + dict.RejectedTemplates);
            summary.AppendLine("templatesJson=" + templatesJson);
            summary.AppendLine("scriptChars=" + script.Length);
            summary.AppendLine("scriptBytesUtf8=" + Encoding.UTF8.GetByteCount(script));
            summary.AppendLine("scriptSha256=" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(script))).ToLowerInvariant());
            summary.AppendLine("headHasCanvasHook=" + script.Contains("canvasHookInstalled = true").ToString().ToLowerInvariant());
            summary.AppendLine("headHasCanvasFill=" + script.Contains("stats.canvasFillHits++").ToString().ToLowerInvariant());
            summary.AppendLine("headHasCanvasMeasure=" + script.Contains("stats.canvasMeasureHits++").ToString().ToLowerInvariant());
            summary.AppendLine("headHasRawTemplates=" + script.Contains("rawTemplates = [{\"original\"").ToString().ToLowerInvariant());
            summary.AppendLine("headHasEnginePatchGuard=" + script.Contains("if (!enginePatch)").ToString().ToLowerInvariant());
            summary.AppendLine("headEnginePatchLiteral=" + script.Contains("const enginePatch = false;").ToString().ToLowerInvariant());
            Console.WriteLine(summary.ToString());
            return dict.Count == 5 && dict.RawEntries.Count == 5 && dict.TemplateRules.Count == 2 && dict.RejectedTemplates == 0 ? 0 : 1;
        }
    }
}
