using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>
/// 文本过滤 / 语言判定的覆盖面：GTBox 声称支持 ja/zh/en/ru/ko/th/ar，
/// 那么这些语言的正文都必须被 ShouldTranslate 认作"该翻译"；
/// 纯符号/纯数字/URL/路径必须被排除。
/// </summary>
public static partial class SelfTest
{
    private static void TestTextFilterCoverage()
    {
        var opt = new ExtractionOptions { SkipNonLinguistic = true };
        bool T(string s) => TextFilter.ShouldTranslate(s, opt);

        Check("文本过滤：中文正文要提取", T("你好，世界。这是一句话。"), "");
        Check("文本过滤：日文正文要提取", T("こんにちは、元気ですか？"), "");
        Check("文本过滤：英文正文要提取", T("Hello there, how are you?"), "");
        Check("文本过滤：韩文正文要提取", T("안녕하세요 반갑습니다"), "");
        Check("文本过滤：俄文正文要提取（原实现只认 CJK/拉丁，会丢）", T("Привет, как дела?"), "ru");
        Check("文本过滤：泰文正文要提取", T("สวัสดีครับ วันนี้อากาศดี"), "th");
        Check("文本过滤：阿拉伯文正文要提取", T("مرحبا بالعالم كيف حالك"), "ar");

        Check("文本过滤：纯符号不要", !T("———……♪♪"), "");
        Check("文本过滤：纯数字不要", !T("12345"), "");
        Check("文本过滤：URL 不要", !T("https://example.com/a"), "");
        Check("文本过滤：空串不要", !T("   "), "");
        Check("文本过滤：单个字母不要", !T("A"), "");

        Check("语言判定：俄语判为 Russian",
            LangDetectCode("Привет, как дела?") == "ru", LangDetectCode("Привет, как дела?"));
        Check("语言判定：泰语判为 Thai",
            LangDetectCode("สวัสดีครับ") == "th", LangDetectCode("สวัสดีครับ"));
        Check("语言判定：阿拉伯语判为 Arabic",
            LangDetectCode("مرحبا بالعالم") == "ar", LangDetectCode("مرحبا بالعالم"));
        Check("自动识别：整组俄文样本应猜成 ru",
            TextFilter.GuessLanguage(new[] { "Привет, как дела?", "Как тебя зовут?", "Я не знаю." }) == "ru",
            TextFilter.GuessLanguage(new[] { "Привет, как дела?", "Как тебя зовут?", "Я не знаю." }));
        Check("自动识别：整组泰文样本应猜成 th",
            TextFilter.GuessLanguage(new[] { "สวัสดีครับ", "วันนี้อากาศดี", "ขอบคุณ" }) == "th",
            TextFilter.GuessLanguage(new[] { "สวัสดีครับ", "วันนี้อากาศดี", "ขอบคุณ" }));
    }

    private static string LangDetectCode(string s)
        => GTBox.Core.Translation.LangDetect.CodeOf(GTBox.Core.Translation.LangDetect.Detect(s));
}
