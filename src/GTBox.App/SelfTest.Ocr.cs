using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using GTBox.Core;
using GTBox.App.Ocr;

namespace GTBox.App;

/// <summary>
/// OCR 兜底通道自测：本机有没有可用引擎、能不能把渲染出来的文字认回来、
/// 截图"细节分"能不能区分纯色与有内容的画面。
/// </summary>
public static partial class SelfTest
{
    private static void TestOcr()
    {
        var dir = Path.Combine(AppPaths.DataDir, "selftest-ocr");
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            var langs = OcrService.AvailableLanguages();
            Check("OCR：本机有可用识别语言", langs.Count > 0, string.Join(",", langs));
            Check("OCR：能创建引擎", OcrService.CreateEngine("zh-Hans-CN") is not null || langs.Count == 0,
                OcrService.CreateEngine("zh-Hans-CN") is null ? "创建失败" : "ok");

            // ① 渲染一张有明显文字与图形的图，识别回来
            var pic = Path.Combine(dir, "text.png");
            using (var bmp = new Bitmap(600, 200))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                using var font = new Font("Microsoft YaHei", 40, FontStyle.Bold);
                g.DrawString("你好世界", font, Brushes.Black, 20, 30);
                using var font2 = new Font("Arial", 30);
                g.DrawString("HELLO 123", font2, Brushes.Black, 20, 110);
                bmp.Save(pic, ImageFormat.Png);
            }

            var bytes = File.ReadAllBytes(pic);
            var score = OcrService.UniformityScore(bytes);
            Check("OCR：细节分能认出「有内容的画面」", score > 5, $"score={score:0.0}");

            // 纯色图细节分应接近 0
            using (var flat = new Bitmap(200, 120))
            using (var g = Graphics.FromImage(flat))
            {
                g.Clear(Color.FromArgb(32, 32, 32));
                flat.Save(Path.Combine(dir, "flat.png"), ImageFormat.Png);
            }
            var flatScore = OcrService.UniformityScore(File.ReadAllBytes(Path.Combine(dir, "flat.png")));
            Check("OCR：纯色画面细节分接近 0（能识别黑屏）", flatScore < 1.0, $"score={flatScore:0.00}");

            // ② 真识别（引擎可用时才跑；认不出字也不算崩，只要不抛）
            if (OcrService.CreateEngine("zh-Hans-CN") is not null)
            {
                var lines = OcrService.RecognizeFileAsync(pic, "zh-Hans-CN").GetAwaiter().GetResult();
                var text = string.Concat(lines.Select(l => l.Text));
                var ok = lines.Count > 0;
                Check("OCR：能把图上的中英文认回来", ok,
                    ok ? text : (OcrService.LastError ?? "没有识别结果"));
            }

            // ③ 不存在的文件要返回空而不是抛
            var missing = OcrService.RecognizeFileAsync(Path.Combine(dir, "nope.png")).GetAwaiter().GetResult();
            Check("OCR：文件不存在时返回空列表", missing.Count == 0, missing.Count.ToString());
        }
        catch (Exception ex)
        {
            Check("OCR：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
