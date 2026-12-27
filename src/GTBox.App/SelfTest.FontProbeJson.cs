using System.IO;
using System.Text.Json;
using GTBox.Core.Fonts;

namespace GTBox.App;

/// <summary>G7 fontprobe JSON投影：验证缺失码点Hex与fallback结构稳定可解析。</summary>
public static partial class SelfTest
{
    private static void TestFontProbeJson()
    {
        try
        {
            var fontPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "NotoSansCJK-Regular.otf");
            if (!File.Exists(fontPath)) { Check("G7 fontprobe JSON：本机Noto存在", false, fontPath); return; }
            var report = FontCoverageProbe.Probe(fontPath, "A" + char.ConvertFromUtf32(0x10FFFF));
            var emoji = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf");
            var json = FontProbeJson.Serialize(report!, Array.Empty<FontFallbackCoverage>());
            using var doc = JsonDocument.Parse(json);
            var rootEl = doc.RootElement;
            var missing = rootEl.GetProperty("missingCodepoints").EnumerateArray().Select(x => x.GetString()).ToArray();
            var candidates = rootEl.GetProperty("fallbackCandidates").EnumerateArray().ToArray();
            Check("G7 fontprobe JSON：缺失码点U+10FFFF结构/family/计数正确",
                rootEl.GetProperty("familyHint").GetString() == "Noto Sans CJK Regular" && rootEl.GetProperty("totalCodepoints").GetInt32() == 2 &&
                missing.Length == 1 && missing[0] == "U+10FFFF" && rootEl.GetProperty("presentCount").GetInt32() == 1,
                $"missing={string.Join(",", missing)} total={rootEl.GetProperty("totalCodepoints").GetInt32()}");
            var emojiReport = FontCoverageProbe.Probe(fontPath, "😀🎮");
            var fb = FontFallbackFinder.FindFallbacks(emojiReport!.MissingCodepoints, new[] { emoji }, fontPath);
            using var emojiDoc = JsonDocument.Parse(FontProbeJson.Serialize(emojiReport, fb));
            var emojiCandidates = emojiDoc.RootElement.GetProperty("fallbackCandidates").EnumerateArray().ToArray();
            Check("G7 fontprobe JSON：fallbackCandidates可解析且Segoe UI Emoji覆盖😀🎮为2",
                emojiCandidates.Length == 1 && emojiCandidates[0].GetProperty("familyHint").GetString() == "Segoe UI Emoji" && emojiCandidates[0].GetProperty("coveredCount").GetInt32() == 2,
                $"candidates={emojiCandidates.Length}");
        }
        catch (Exception ex) { Check("G7 fontprobe JSON自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
