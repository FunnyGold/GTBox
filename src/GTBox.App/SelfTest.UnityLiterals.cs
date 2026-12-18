using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>Unity 的 IL2CPP 字符串字面量提取（默认关闭，命令行 --literals 打开）自测。</summary>
public static partial class SelfTest
{
    /// <summary>造一个最小的 global-metadata.dat：头 + stringLiteral 表 + 字面量数据区。</summary>
    private static void WriteFakeMetadata(string path, params string[] literals)
    {
        const int litOffset = 256;
        var blobs = new List<byte[]>();
        foreach (var l in literals) blobs.Add(Encoding.UTF8.GetBytes(l + "\0"));
        int blobSize = blobs.Sum(b => b.Length);
        int dataOffset = litOffset + literals.Length * 8;

        var buf = new byte[dataOffset + blobSize];
        BitConverter.GetBytes(0xFAB11BAFu).CopyTo(buf, 0);
        BitConverter.GetBytes(31).CopyTo(buf, 4);                   // version
        BitConverter.GetBytes(litOffset).CopyTo(buf, 8);
        BitConverter.GetBytes(literals.Length).CopyTo(buf, 12);
        BitConverter.GetBytes(dataOffset).CopyTo(buf, 16);
        BitConverter.GetBytes(blobSize).CopyTo(buf, 20);

        int cursor = 0;
        for (int i = 0; i < literals.Length; i++)
        {
            var blob = blobs[i];
            BitConverter.GetBytes(blob.Length).CopyTo(buf, litOffset + i * 8);      // 含结尾 NUL
            BitConverter.GetBytes(cursor).CopyTo(buf, litOffset + i * 8 + 4);
            blob.CopyTo(buf, dataOffset + cursor);
            cursor += blob.Length;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, buf);
    }

    private static void TestUnityLiterals(string root)
    {
        var g = Path.Combine(root, "UnityLiteralGame");
        Directory.CreateDirectory(g);
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        WriteFakeMetadata(Path.Combine(g, "Game_Data", "il2cpp_data", "Metadata", "global-metadata.dat"),
            "Start New Game", "Would you like to load your save?", "famil");

        var game = new GameEntry
        {
            Id = "test-unity-lit", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "unity", EngineName = "Unity", Title = "Test Unity Literals"
        };
        var adapter = EngineRegistry.Get("unity");

        var off = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("Unity 字面量默认不扫（避免灌入引擎噪音）",
            off.Segments.All(s => s.Kind != "runtime"), $"默认提取 {off.Segments.Count} 条");

        var on = adapter.Extract(game, new ExtractionOptions { IncludeUnityLiterals = true }, null, CancellationToken.None);
        var lits = on.Segments.Where(s => s.Kind == "runtime").ToList();
        Check("Unity 字面量可开启（--literals）", lits.Count >= 2, $"收下 {lits.Count} 条");
        Check("Unity 字面量能读出完整句子",
            lits.Any(s => s.Original == "Start New Game") &&
            lits.Any(s => s.Original.StartsWith("Would you like")),
            string.Join(" / ", lits.Select(s => s.Original).Take(5)));
        Check("Unity 字面量过滤掉单词碎片", lits.All(s => s.Original != "famil"),
            string.Join(" / ", lits.Select(s => s.Original)));
    }
}
