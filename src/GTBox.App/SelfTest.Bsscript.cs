using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>BISHOP BSScript（bsx.dat）的识别、提取与定长回写自测。</summary>
public static partial class SelfTest
{
    private static Encoding Gbk() => Encoding.GetEncoding(936);

    /// <summary>造一个 bsx.dat：16 字节头 + NUL 结尾的 GBK 字符串。</summary>
    private static void WriteBsx(string path, bool inverted, params string[] lines)
    {
        var ms = new MemoryStream();
        var magic = new byte[16];
        Encoding.ASCII.GetBytes("BSScript Rev.6").CopyTo(magic, 0);
        ms.Write(magic);
        // 中间垫一段"像二进制"的数据（不含 NUL，避免被当成字符串）
        for (int i = 0; i < 32; i++) ms.WriteByte((byte)(0x81 + (i % 0x20)));
        ms.WriteByte(0);
        foreach (var line in lines)
        {
            var bytes = Gbk().GetBytes(line);
            ms.Write(bytes);
            ms.WriteByte(0);
        }
        ms.WriteByte(0);
        var data = ms.ToArray();
        if (inverted) for (int i = 0; i < data.Length; i++) data[i] = (byte)~data[i];
        File.WriteAllBytes(path, data);
    }

    private static string ReadBsxAt(string path, bool inverted, int offset)
    {
        var data = File.ReadAllBytes(path);
        if (inverted) for (int i = 0; i < data.Length; i++) data[i] = (byte)~data[i];
        int end = offset;
        while (end < data.Length && data[end] != 0) end++;
        return Gbk().GetString(data, offset, end - offset);
    }

    private static void TestBsscript(string root)
    {
        var g = Path.Combine(root, "BishopGame");
        Directory.CreateDirectory(g);
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");

        var lines = new[] { "男子学生１", "不知为何，今天比平时睡得更难受。", "原来是在这种地方啊……" };
        var bsx = Path.Combine(g, "bsx.dat");
        WriteBsx(bsx, false, lines);

        var det = EngineDetector.DetectInDirectory(g);
        Check("BSScript 引擎识别", det.EngineId == "bsscript", det.Reason);

        var game = new GameEntry
        {
            Id = "test-bsscript", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "bsscript", EngineName = "BISHOP（BSScript）", Title = "Test BSScript"
        };
        var adapter = EngineRegistry.Get("bsscript");
        var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("BSScript 提取 GBK 文本", result.Segments.Count >= 3, result.Summary);
        Check("BSScript 提到全部三行", lines.All(l => result.Segments.Any(s => s.Original == l)),
            string.Join(" / ", result.Segments.Select(s => s.Original).Take(5)));

        var originalSize = new FileInfo(bsx).Length;
        var before = File.ReadAllBytes(bsx);

        // 造三组译文：等长 / 更短 / 更长（更长必须被跳过）
        var segs = result.Segments.ToList();
        var byOrig = lines.ToDictionary(l => l, l => segs.First(s => s.Original == l));
        byOrig["男子学生１"].Translated = "男子学生１";              // 等长（内容不变，但走一遍写入路径）
        byOrig["不知为何，今天比平时睡得更难受。"].Translated = "不知为何，今天睡得更难受。";  // 更短
        byOrig["原来是在这种地方啊……"].Translated = "原来是在这种地方啊……！！";               // 更长

        var offsets = segs.ToDictionary(s => s.Original, s => int.Parse(s.Locator, System.Globalization.NumberStyles.HexNumber));
        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = "Test BSScript", EngineId = "bsscript",
            SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo", Segments = segs
        };
        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = false, ClearReadOnly = true },
            null, CancellationToken.None);

        Check("BSScript 回写成功（等长+更短）", patch.ValuesChanged >= 1 && patch.FilesChanged == 1, patch.Summary);
        Check("BSScript 更长译文被跳过并提示",
            patch.Warnings.Any(w => w.Contains("比原文长")), patch.Warnings.FirstOrDefault(w => w.Contains("比原文长")) ?? "(无警告)");
        Check("BSScript 文件大小不变（定长槽未被撑开）", new FileInfo(bsx).Length == originalSize,
            $"{originalSize} -> {new FileInfo(bsx).Length}");

        Check("BSScript 更短译文写入正确",
            ReadBsxAt(bsx, false, offsets[lines[1]]) == "不知为何，今天睡得更难受。",
            ReadBsxAt(bsx, false, offsets[lines[1]]));
        Check("BSScript 更长译文保持原文",
            ReadBsxAt(bsx, false, offsets[lines[2]]) == "原来是在这种地方啊……",
            ReadBsxAt(bsx, false, offsets[lines[2]]));

        // 头部必须完好（没被写坏）
        var after = File.ReadAllBytes(bsx);
        var magic = new byte[16];
        Encoding.ASCII.GetBytes("BSScript Rev.6").CopyTo(magic, 0);
        Check("BSScript 头部完好", after.AsSpan(0, 16).SequenceEqual(magic));

        // 「整份取反」的变体也要能读
        var g2 = Path.Combine(root, "BishopInverted");
        Directory.CreateDirectory(g2);
        File.WriteAllText(Path.Combine(g2, "Game.exe"), "MZ");
        WriteBsx(Path.Combine(g2, "bsx.dat"), true, "「唔、唔唔……」");
        var game2 = new GameEntry
        {
            Id = "test-bsscript-inv", ExePath = Path.Combine(g2, "Game.exe"), RootDir = g2,
            EngineId = "bsscript", EngineName = "BISHOP（BSScript）", Title = "Test BSScript Inverted"
        };
        var res2 = adapter.Extract(game2, new ExtractionOptions(), null, CancellationToken.None);
        Check("BSScript 能读整份取反的变体", res2.Segments.Any(s => s.Original.Contains("唔")),
            res2.Segments.FirstOrDefault()?.Original ?? "(未提取)");
    }
}
