using GTBox.App.CommandLine;

namespace GTBox.App;

/// <summary>G2.5 OCR CLI：验证中文OCR字间空格归一化后词典/点击匹配生效，同时保留英文词间空格。</summary>
public static partial class SelfTest
{
    private static void TestOcrCommandMatch()
    {
        try
        {
            Check("G2.5 OCR CLI：中文OCR“说 了 这 么 多”归一化后可匹配“说了这么多，18岁”",
                OcrCommand.LineContains("说 了 这 么 多 ， 18 岁", "说了这么多，18岁") &&
                OcrCommand.NormalizeForMatch("说 了 这 么 多 ， 18 岁") == "说了这么多，18岁",
                OcrCommand.NormalizeForMatch("说 了 这 么 多 ， 18 岁"));
            Check("G2.5 OCR CLI：英文I AGREE大小写/空白匹配正常且保留词间空格",
                OcrCommand.LineContains("I AGREE", "i agree") &&
                OcrCommand.NormalizeForMatch("I AGREE") == "I AGREE" &&
                OcrCommand.LineContains("Press any key", "any") && !OcrCommand.LineContains("Press any key", "anykey"),
                OcrCommand.NormalizeForMatch("I AGREE"));
            Check("G2.5 OCR CLI：空期望不命中/空行不throw", !OcrCommand.LineContains("文字", "") && !OcrCommand.LineContains(null, "文字") && OcrCommand.NormalizeForMatch(null) == "");
        }
        catch (Exception ex) { Check("G2.5 OCR CLI匹配自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
