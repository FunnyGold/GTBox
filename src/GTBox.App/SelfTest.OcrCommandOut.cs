using System.Text.Json;
using GTBox.App.CommandLine;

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
        }
        catch (Exception ex) { Check("G2.5 OCR --out序列化自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
