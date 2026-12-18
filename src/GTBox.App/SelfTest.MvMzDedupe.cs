using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>MV/MZ 重复句合并 + 回写按原文展开（同一句只翻一次，但所有出现位置都要写）。</summary>
public static partial class SelfTest
{
    private static void TestMvMzDedupe(string root)
    {
        var dir = Path.Combine(root, "MzDedupe");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        var data = Path.Combine(dir, "data");
        Directory.CreateDirectory(data);

        File.WriteAllText(Path.Combine(data, "System.json"),
            "{\"gameTitle\":\"Dedupe\",\"terms\":{\"commands\":[\"New Game\"]}}");
        // 同一句出现在两个事件里
        File.WriteAllText(Path.Combine(data, "Map001.json"), """
        {
          "events": [
            { "id": 1, "pages": [ { "list": [ { "code": 401, "indent": 0, "parameters": ["Hello there friend"] } ] } ] },
            { "id": 2, "pages": [ { "list": [ { "code": 401, "indent": 0, "parameters": ["Hello there friend"] } ] } ] }
          ]
        }
        """);

        var game = new GameEntry
        {
            Id = "test-mz-dedupe", RootDir = dir, ExePath = Path.Combine(dir, "Game.exe"),
            EngineId = "mz", EngineName = "RPG Maker MZ", Title = "Dedupe"
        };
        var adapter = new MvMzAdapter("mz");
        var res = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);

        var hits = res.Segments.Where(s => s.Original == "Hello there friend").ToList();
        Check("MZ 去重：同一句只保留一条", hits.Count == 1,
            $"命中 {hits.Count} 条，总片段 {res.Segments.Count}，locator={hits.FirstOrDefault()?.Locator}，all=[{string.Join(" ; ", res.Segments.Select(s => s.Locator + "=" + s.Original))}]");
        Check("MZ 去重：给出合并提示",
            res.Warnings.Any(w => w.Contains("合并", StringComparison.Ordinal)),
            string.Join(" | ", res.Warnings).Length > 100 ? string.Join(" | ", res.Warnings)[..100] : string.Join(" | ", res.Warnings));

        if (hits.Count == 0) return;

        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = "Dedupe", EngineId = "mz",
            SourceLang = "en", TargetLang = "zh-CN", Segments = res.Segments
        };
        hits[0].Translated = @"\C[6]你好，朋友";

        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        var text = File.ReadAllText(Path.Combine(data, "Map001.json"));
        Check("MZ 去重：回写把译文展开到所有出现位置",
            patch.ValuesChanged >= 2 && System.Text.RegularExpressions.Regex.Matches(text, System.Text.RegularExpressions.Regex.Escape(@"\C[6]你好，朋友")).Count == 2,
            $"改了 {patch.ValuesChanged} 处，文件里出现 {System.Text.RegularExpressions.Regex.Matches(text, System.Text.RegularExpressions.Regex.Escape(@"\C[6]你好，朋友")).Count} 次；警告：{string.Join(" | ", patch.Warnings)}");
    }
}
