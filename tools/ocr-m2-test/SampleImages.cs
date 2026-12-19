using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace OcrM2Harness;

/// <summary>
/// 合成样本：仅用于隔离 harness，不是游戏实拍。若设置 OCR_M2_SAMPLES 指向已有 spike 样本目录则只读复用；
/// 否则在 harness 的 work/samples 下用 System.Drawing 重新渲染（与 ocr-spike render 相同的文本/字体/布局）。
/// </summary>
internal static class SampleImages
{
    public static readonly string[] Required =
    {
        "ja_dialog_white.png", "ja_dialog_dark.png", "ja_small.png", "ja_vertical.png",
        "en_dialog.png", "zh_dialog.png", "mixed_ja_en.png",
    };

    public static string EnsureSamples(string workSamplesDir, string? existingDir)
    {
        Directory.CreateDirectory(workSamplesDir);
        if (!string.IsNullOrWhiteSpace(existingDir) && Directory.Exists(existingDir)
            && Required.All(n => File.Exists(Path.Combine(existingDir, n))))
            return Path.GetFullPath(existingDir);
        RenderAll(workSamplesDir);
        return Path.GetFullPath(workSamplesDir);
    }

    private static void Draw(string path, int w, int h, Color bg, Action<Graphics> draw)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(bg);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            draw(g);
        }
        bmp.Save(path, ImageFormat.Png);
    }

    private static void RenderAll(string outDir)
    {
        foreach (var n in Required)
        {
            var p = Path.Combine(outDir, n);
            if (File.Exists(p)) File.Delete(p);
        }
        using var ink = new SolidBrush(Color.FromArgb(20, 22, 26));
        using var white = new SolidBrush(Color.FromArgb(246, 246, 242));

        Draw(Path.Combine(outDir, "ja_dialog_white.png"), 780, 300, Color.White, g =>
        {
            using var f = new Font("Yu Gothic", 40, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("勇者よ、目を覚ませ。", f, ink, 24, 18);
            g.DrawString("ここは始まりの村だ。", f, ink, 24, 84);
            g.DrawString("宿屋で休んでいくかい？", f, ink, 24, 150);
            g.DrawString("薬草を三つ持っている。", f, ink, 24, 216);
        });
        Draw(Path.Combine(outDir, "ja_dialog_dark.png"), 780, 240, Color.FromArgb(27, 32, 44), g =>
        {
            using var f = new Font("Meiryo UI", 40, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("おはようございます、勇者さま。", f, white, 24, 24);
            g.DrawString("今日も冒険に出かけましょう。", f, white, 24, 96);
            g.DrawString("HP 120  MP 45  Gold 300", f, white, 24, 168);
        });
        Draw(Path.Combine(outDir, "ja_small.png"), 780, 150, Color.White, g =>
        {
            using var f = new Font("Yu Gothic", 20, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("小さい文字は読めるでしょうか。", f, ink, 24, 22);
            g.DrawString("宿屋で休んでいくかい？", f, ink, 24, 70);
        });
        Draw(Path.Combine(outDir, "ja_vertical.png"), 380, 400, Color.White, g =>
        {
            using var f = new Font("Yu Gothic", 36, FontStyle.Regular, GraphicsUnit.Pixel);
            var col1 = "勇者よ目を覚ませ";
            for (int i = 0; i < col1.Length; i++) g.DrawString(col1[i].ToString(), f, ink, 300, 8 + i * 43);
            var col2 = "ここは始まりの村だ";
            for (int i = 0; i < col2.Length; i++) g.DrawString(col2[i].ToString(), f, ink, 236, 8 + i * 43);
        });
        Draw(Path.Combine(outDir, "en_dialog.png"), 780, 240, Color.White, g =>
        {
            using var f1 = new Font("Arial", 34, FontStyle.Regular, GraphicsUnit.Pixel);
            using var f2 = new Font("Arial", 30, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("The quick brown fox jumps over the lazy dog.", f1, ink, 24, 20);
            g.DrawString("Press any key to continue.", f1, ink, 24, 90);
            g.DrawString("HP 120 / MP 45 / Gold 300", f2, ink, 24, 160);
        });
        Draw(Path.Combine(outDir, "zh_dialog.png"), 780, 220, Color.White, g =>
        {
            using var f = new Font("Microsoft YaHei UI", 40, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("勇者，你终于醒了。", f, ink, 24, 24);
            g.DrawString("这里是起始之村，先休息一下吧。", f, ink, 24, 104);
        });
        Draw(Path.Combine(outDir, "mixed_ja_en.png"), 780, 280, Color.White, g =>
        {
            using var f1 = new Font("Yu Gothic", 38, FontStyle.Regular, GraphicsUnit.Pixel);
            using var f2 = new Font("Arial", 34, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("勇者よ、目を覚ませ。", f1, ink, 24, 18);
            g.DrawString("Welcome to the village.", f2, ink, 24, 88);
            g.DrawString("薬草を三つ持っている。", f1, ink, 24, 154);
            g.DrawString("Press any key to continue.", f2, ink, 24, 216);
        });
    }

    /// <summary>生成纯白 PNG（合法图片但无文字），用于空图/未识别到文字断言。</summary>
    public static byte[] RenderBlank(int w = 640, int h = 200)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) g.Clear(Color.White);
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }
}
