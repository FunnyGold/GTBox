using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestGenericJsonTolerance(string root)
    {
        var dir = Path.Combine(root, "GenericJsonTolerance");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        void W(string rel, string content)
        {
            var p = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, content, new UTF8Encoding(false));
        }
        // 数组元素与顶层对象都有尾逗号，注释里故意放了一句双引号正文（不得被提取）。
        W("dialogue/array.json", """
{
  // "Commented line must stay out of the project."
  "lines": [
    "First array line.",
    "Second array line.",
  ],
}
""");
        // 嵌套对象尾逗号；字符串内容含 ,} 与 //，不能被当成结构或注释。
        W("dialogue/object.json", """
{
  "quoted": {
    "literal": "Keep ,} and // exactly.",
    "nested": "Nested object text.",
  },
}
""");
        W("dialogue/strict.json", """
{
  "lines": [
    "Strict JSON stays supported.",
    "Another strict line."
  ]
}
""");
        W("dialogue/broken.json", """
{
  "lines": [
    "Missing closing brackets."
""");
        W("dialogue/code.json", """
using System;
public class NotDialogue { public string Line = "This code must not enter the project."; }
""");

        var game = new GameEntry { Id = "test-generic-json", RootDir = dir, ExePath = Path.Combine(dir, "Game.exe"), EngineId = "generic", EngineName = "通用文本", Title = "GenericJsonTolerance" };
        var res = new GenericAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        var files = res.Segments.Select(s => s.File).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var warn = string.Join(" | ", res.Warnings);
        Check("通用 JSON 容错：尾逗号/注释的数组与对象可提取，严格 JSON 不变，坏 JSON/代码仍告警跳过",
            files.SequenceEqual(new[] { "dialogue/array.json", "dialogue/object.json", "dialogue/strict.json" }) &&
            res.Segments.Count == 6 && res.FilesScanned == 3 &&
            warn.Contains("dialogue/broken.json：") && warn.Contains("dialogue/code.json：") &&
            !warn.Contains("dialogue/array.json：") && !warn.Contains("dialogue/object.json：") && !warn.Contains("dialogue/strict.json："),
            $"{res.Summary}｜文件={string.Join(",", files)}｜告警={warn}");
        Check("通用 JSON 容错：字符串里的 ,} 与 // 原样提取，注释文字不被当成正文",
            res.Segments.Any(s => s.File == "dialogue/object.json" && s.Locator == "quoted.literal" && s.Original == "Keep ,} and // exactly.") &&
            res.Segments.Any(s => s.File == "dialogue/object.json" && s.Locator == "quoted.nested" && s.Original == "Nested object text.") &&
            res.Segments.Any(s => s.File == "dialogue/array.json" && s.Locator == "lines[1]" && s.Original == "Second array line.") &&
            !res.Segments.Any(s => s.Original.Contains("Commented line")),
            string.Join(" | ", res.Segments.Select(s => $"{s.File}::{s.Locator}={s.Original}")));

        // Apply 走同一 ParseJson：尾逗号/注释被规范化为严格 JSON，译文写入且其他字符串保持等价。
        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = game.Title, EngineId = "generic",
            Segments = res.Segments.Select(s => new Segment { Id = s.Id, File = s.File, Locator = s.Locator, Original = s.Original, Kind = s.Kind }).ToList()
        };
        foreach (var seg in project.Segments)
        {
            if (seg.File == "dialogue/array.json" && seg.Locator == "lines[0]") seg.Translated = "第一条容错译文。";
            if (seg.File == "dialogue/object.json" && seg.Locator == "quoted.literal") seg.Translated = "保留 ,} 与 // 原样。";
            if (seg.File == "dialogue/strict.json" && seg.Locator == "lines[0]") seg.Translated = "严格 JSON 译文。";
        }
        var patch = new GenericAdapter().Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        var patchWarn = string.Join(" | ", patch.Warnings);
        (bool ok, string raw, JsonNode? root) ReadStrict(string rel)
        {
            var raw = File.ReadAllText(Path.Combine(dir, "dialogue", rel), new UTF8Encoding(false));
            try { return (true, raw, JsonNode.Parse(raw)); }
            catch { return (false, raw, null); }
        }
        static string? Str(JsonNode? node)
        {
            try { return node?.GetValue<string>(); } catch { return null; }
        }
        var a = ReadStrict("array.json");
        var o = ReadStrict("object.json");
        var s = ReadStrict("strict.json");
        var arrayOk = a.ok && a.root is JsonObject ao && ao["lines"] is JsonArray la && la.Count == 2 &&
                      Str(la[0]) == "第一条容错译文。" && Str(la[1]) == "Second array line." &&
                      !a.raw.Contains("Commented line") && !a.raw.Contains("//");
        var objectOk = o.ok && o.root is JsonObject oo && oo["quoted"] is JsonObject qo &&
                       Str(qo["literal"]) == "保留 ,} 与 // 原样。" && Str(qo["nested"]) == "Nested object text.";
        var strictOk = s.ok && s.root is JsonObject so && so["lines"] is JsonArray ls && ls.Count == 2 &&
                       Str(ls[0]) == "严格 JSON 译文。" && Str(ls[1]) == "Another strict line.";
        Check("通用 JSON 回写：Extract/Apply 同一容错，尾逗号/注释规范化为严格 JSON，译文写入且其余内容不变",
            patch.ValuesChanged == 3 && patch.FilesChanged == 3 && arrayOk && objectOk && strictOk && patchWarn.Length == 0,
            $"{patch.Summary}｜arrayOk={arrayOk} objectOk={objectOk} strictOk={strictOk}｜array={a.raw.Replace("\n", " ")}｜object={o.raw.Replace("\n", " ")}｜告警={patchWarn}");
    }
}
