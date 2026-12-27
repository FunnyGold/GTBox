using System.Text.Json;
using GTBox.App.CommandLine;
using GTBox.App.Ocr;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>G2.5 OCR --out：序列化保持中文/字段结构，UTF-8无BOM写盘由实际CLI验证。</summary>
public static partial class SelfTest
{
    private static void TestOcrCommandOut()
    {
        try
        {
            var json = OcrCommand.SerializeOcrJson("截图", new[] { ("新游戏", (string?)"New Game"), ("未匹配", (string?)null) }, 1);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement; var lines = root.GetProperty("lines").EnumerateArray().ToArray();
            Check("G2.5 OCR --out：JSON字段title/lines/total/matched完整且中文不转义",
                root.GetProperty("title").GetString() == "截图" && root.GetProperty("total").GetInt32() == 2 && root.GetProperty("matched").GetInt32() == 1 &&
                lines[0].GetProperty("text").GetString() == "新游戏" && lines[0].GetProperty("translated").GetString() == "New Game" &&
                lines[1].ValueKind == JsonValueKind.Object && json.Contains("新游戏"),
                $"len={json.Length}");
            var project = new TranslationProject { GameId = "ocr-test", SourceLang = "zh-CN", TargetLang = "en",
                Segments = new List<Segment> { new() { Id = "1", File = "x.rpy", Locator = "1", Original = "说了这么多，你是否已年满18岁，并希望继续？", Translated = "EN matched", Kind = "message" } } };
            var ocrLines = new List<OcrLineText> { new("说 了 这 么 多 ， 你 是 否 已 年 满 18 岁 ， 并 希 望 继 续 ？", 0, 0, 10, 10), new("未 知 句", 0, 0, 10, 10) };
            var (pairs, hit) = OcrCommand.MatchProjectLines(ocrLines, project);
            Check("G2.5 OCR匹配：带空格中文OCR行(含数字18)能命中项目原文译文，未知句保留null",
                hit == 1 && pairs.Count == 2 && pairs[0].dst == "EN matched" && pairs[1].dst is null,
                $"hit={hit} first={pairs[0].src} dst={pairs[0].dst ?? "null"}");
        }
        catch (Exception ex) { Check("G2.5 OCR --out序列化自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
