using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>MZ 说话人名（101 的 parameters[4]）与滚动文字（406）提取/回写；405 的速度数字不该被当文案。</summary>
    private static void TestMzSpeakerAndScroll()
    {
        var g = Path.Combine(AppContext.BaseDirectory, "selftest-work", "MzSpeakerGame");
        var data = Path.Combine(g, "data");
        try { Directory.Delete(g, true); } catch { }
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(Path.Combine(g, "js"));
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(g, "js", "rmmz_core.js"), "// rmmz_core");
        WriteJson(Path.Combine(data, "System.json"), @"{""gameTitle"":""MZ"",""terms"":{""basic"":[""レベル""]}}");
        WriteJson(Path.Combine(data, "Map001.json"), @"{
  ""displayName"": ""街"",
  ""events"": [ { ""id"": 1, ""name"": ""商人"", ""pages"": [ { ""list"": [
      { ""code"": 101, ""parameters"": [""Actor1"", 0, 0, 2, ""店主""] },
      { ""code"": 401, ""parameters"": [""いらっしゃいませ。""] },
      { ""code"": 101, ""parameters"": [""Actor2"", 0, 0, 2] },
      { ""code"": 405, ""parameters"": [2, false] },
      { ""code"": 406, ""parameters"": [""スクロール""] },
      { ""code"": 0, ""parameters"": [] } ] } ] } ]
}");

        try
        {
            var game = new GameEntry
            {
                Id = "test-mz-speaker", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
                EngineId = "mz", EngineName = "RPG Maker MZ", Title = "MZ Speaker"
            };
            var adapter = EngineRegistry.Get("mz");
            var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);

            bool hasSpeaker = result.Segments.Any(s => s.Locator.EndsWith(".parameters[4]") && s.Original == "店主");
            Check("MZ 提取：101 的说话人名（parameters[4]）被提取", hasSpeaker,
                $"片段数={result.Segments.Count} 说话人名={hasSpeaker}");

            bool hasScroll = result.Segments.Any(s => s.Locator.Contains(".parameters[0]") && s.Original == "スクロール");
            Check("MZ 提取：406 滚动文字行被提取", hasScroll, $"滚动文字={hasScroll}");

            bool noSpeed = !result.Segments.Any(s => s.Original == "2");
            Check("MZ 提取：405 的速度数字不会被当成文案", noSpeed,
                $"是否出现数字片段={!noSpeed}");

            bool mvStyle = !result.Segments.Any(s => s.Locator.EndsWith(".parameters[4]") && s.Original == "Actor2");
            Check("MZ 提取：只有 4 个参数的 101（MV 形态）不产生说话人名", mvStyle, $"MV 形态未误提取={mvStyle}");

            var project = new TranslationProject
            {
                GameId = game.Id, GameTitle = game.Title, EngineId = "mz", Segments = result.Segments
            };
            foreach (var s in project.Segments) s.Translated = "译:" + s.Original;
            var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);

            var text = File.ReadAllText(Path.Combine(data, "Map001.json"), Encoding.UTF8);
            Check("MZ 回写：说话人名与滚动文字都写进去了",
                text.Contains("译:店主") && text.Contains("译:スクロール") && text.Contains("译:いらっしゃいませ。"),
                patch.Summary);

            var root = System.Text.Json.Nodes.JsonNode.Parse(text);
            var list = root!["events"]![0]!["pages"]![0]!["list"]!.AsArray();
            var cmd405 = list.First(c => c!["code"]!.GetValue<int>() == 405);
            var p405 = cmd405!["parameters"]!.AsArray();
            Check("MZ 回写：405 的参数保持数字/布尔不变",
                p405.Count == 2
                && p405[0]!.GetValueKind() == System.Text.Json.JsonValueKind.Number
                && p405[0]!.GetValue<int>() == 2
                && p405[1]!.GetValueKind() == System.Text.Json.JsonValueKind.False,
                "parameters=" + string.Join(",", p405.Select(x => x!.ToJsonString())));
        }
        catch (Exception ex)
        {
            Check("MZ 说话人名/滚动文字：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(g, true); } catch { }
        }
    }
}
