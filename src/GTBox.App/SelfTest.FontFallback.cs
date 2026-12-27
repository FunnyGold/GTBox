using System.IO;
using GTBox.Core.Fonts;

namespace GTBox.App;

/// <summary>G7备用字体推荐：只读cmap，验证Emoji/Segoe符号与SimSun-ExtB可补Noto缺失的不同码点。</summary>
public static partial class SelfTest
{
    private static void TestFontFallbackFinder()
    {
        try
        {
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var emoji = Path.Combine(fonts, "seguiemj.ttf");
            var extB = Path.Combine(fonts, "simsunb.ttf");
            if (!File.Exists(emoji) || !File.Exists(extB)) { Check("G7备用字体：本机Segoe UI Emoji/SimSun-ExtB存在", false, $"{File.Exists(emoji)}/{File.Exists(extB)}"); return; }
            var noMissing = FontFallbackFinder.FindFallbacks(Array.Empty<int>(), new[] { emoji, extB });
            Check("G7备用字体：无缺失码点返回空列表", noMissing.Count == 0, $"count={noMissing.Count}");
            var emojiRank = FontFallbackFinder.FindFallbacks(new[] { 0x1F600, 0x1F3AE }, new[] { extB, emoji }, null);
            Check("G7备用字体：Segoe UI Emoji可覆盖😀🎮两个emoji", emojiRank.Count > 0 && emojiRank[0].FamilyHint == "Segoe UI Emoji" && emojiRank[0].CoveredCount == 2,
                emojiRank.Count == 0 ? "none" : $"{emojiRank[0].FamilyHint} {emojiRank[0].CoveredCount}/{2}");
            var extRank = FontFallbackFinder.FindFallbacks(new[] { 0x20000, 0x2A6A5 }, new[] { emoji, extB }, null);
            Check("G7备用字体：SimSun-ExtB可覆盖U+20000/U+2A6A5", extRank.Count > 0 && extRank[0].FamilyHint == "SimSun-ExtB" && extRank[0].CoveredCount == 2,
                extRank.Count == 0 ? "none" : $"{extRank[0].FamilyHint} {extRank[0].CoveredCount}/{2}");
            var invalid = Path.Combine(Path.GetTempPath(), "gtbox-no-font-" + Guid.NewGuid().ToString("N") + ".ttf");
            var ignored = FontFallbackFinder.FindFallbacks(new[] { 0x1F600 }, new[] { invalid }, null);
            Check("G7备用字体：无效候选忽略不崩", ignored.Count == 0, $"count={ignored.Count}");
        }
        catch (Exception ex) { Check("G7备用字体自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
