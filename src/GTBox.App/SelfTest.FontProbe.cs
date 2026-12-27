using System.IO;
using GTBox.Core.Fonts;

namespace GTBox.App;

/// <summary>G7字体缺字探针：Unicode码点去重/增补平面/缺失码点/只读cmap；依赖本机已装Noto字体（发布环境已确认存在）。</summary>
public static partial class SelfTest
{
    private static void TestFontProbe()
    {
        try
        {
            var cps = FontCoverageProbe.UniqueCodepoints("😀😀A\uD800");
            Check("G7缺字探针：代理对按一个码点去重、孤立代理忽略", cps.Count == 2 && cps[0] == 0x1F600 && cps[1] == 'A', string.Join(",", cps.Select(x => x.ToString("X"))));
            var fontPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "NotoSansCJK-Regular.otf");
            if (!File.Exists(fontPath)) { Check("G7缺字探针：本机Noto字体存在（用于cmap断言）", false, fontPath); return; }
            var ok = FontCoverageProbe.Probe(fontPath, "汉字ABC→");
            Check("G7缺字探针：Noto常用汉字/ASCII/箭头全部有字形", ok is not null && ok.TotalCodepoints == 6 && ok.MissingCount == 0 && ok.UnknownCount == 0 && ok.PresentCount == 6,
                ok is null ? "null" : $"total={ok.TotalCodepoints} p={ok.PresentCount} m={ok.MissingCount} u={ok.UnknownCount}");
            var missing = FontCoverageProbe.Probe(fontPath, "A" + char.ConvertFromUtf32(0x10FFFF));
            Check("G7缺字探针：摘要报告缺失码点U+10FFFF并保留A", missing is not null && missing.TotalCodepoints == 2 && missing.PresentCount == 1 && missing.MissingCount == 1 && missing.MissingCodepoints.SequenceEqual(new[] { 0x10FFFF }),
                missing is null ? "null" : $"missing={string.Join(",", missing.MissingCodepoints.Select(x => x.ToString("X")))}");
            var extB = FontCoverageProbe.Probe(fontPath, "𠮷");
            Check("G7缺字探针：增补平面汉字可由cmap format12判定（不误报unknown）", extB is not null && extB.TotalCodepoints == 1 && extB.UnknownCount == 0,
                extB is null ? "null" : $"present={extB.PresentCount} missing={extB.MissingCount} unknown={extB.UnknownCount}");
            Check("G7缺字探针：不存在字体/非法路径返回null不崩", FontCoverageProbe.Probe(Path.Combine(Path.GetTempPath(), "gtbox-no-font-" + Guid.NewGuid().ToString("N") + ".ttf"), "中") is null);
            var sample = FontCoverageProbe.Probe(fontPath, FontCoverageProbe.DefaultSample);
            Check("G7缺字探针：内置样本可统计常用/生僻/假名/符号/emoji覆盖", sample is not null && sample.TotalCodepoints > 40,
                sample is null ? "null" : $"total={sample.TotalCodepoints} present={sample.PresentCount} missing={sample.MissingCount} unknown={sample.UnknownCount}");
        }
        catch (Exception ex) { Check("G7缺字探针自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
