using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Unity：UnityFS 头解析、块解压（无压缩 + LZ4）、字符串扫描。</summary>
    private static void TestUnityBundle()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-unity");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);

            // 1) LZ4 块解码：纯字面量 "hello world"（token 0xB0 = 11 字节字面量，无匹配）
            var literal = Encoding.ASCII.GetBytes("hello world");
            var lz4 = new byte[] { 0xB0 }.Concat(literal).ToArray();
            var dst = new byte[64];
            var n = Lz4Block.Decode(lz4, 0, lz4.Length, dst, 0, dst.Length);
            Check("Unity：LZ4 块解码（纯字面量）",
                Encoding.ASCII.GetString(dst, 0, n) == "hello world", $"{n} 字节");

            // 2) 造一个不压缩的 UnityFS 包（compType=0）：两个块，含长度前缀字符串
            var block1 = BuildBlock("The rain falls on the old station.");
            var block2 = BuildBlock("UnityEngine.Rendering");
            var bundlePath = Path.Combine(root, "test.unity3d");
            WriteFakeBundle(bundlePath, new[] { block1, block2 });

            var bundle = UnityBundle.Open(bundlePath);
            Check("Unity：UnityFS 头与块表",
                bundle.Blocks.Count == 2 && bundle.CompressionType == 0 && bundle.UnityRevision == "6000.0.71f1",
                $"{bundle.Blocks.Count} 块，压缩={bundle.CompressionType}，Unity {bundle.UnityRevision}");

            var chunks = bundle.ReadChunks().ToList();
            Check("Unity：块能解出来", chunks.Count == 2 && chunks[0].Length == block1.Length,
                string.Join("/", chunks.Select(c => c.Length)));

            // 3) 适配器提取：剧情要收，引擎类名要丢
            var game = new GameEntry
            {
                Id = "selftest-unity", Title = "Unity", EngineId = "unity", EngineName = "Unity",
                ExePath = Path.Combine(root, "Game.exe"), RootDir = root
            };
            var adapter = new UnityAdapter();
            var result = adapter.Extract(game, new ExtractionOptions(), new Progress<string>(), default);
            var texts = result.Segments.Select(s => s.Original).ToList();
            Check("Unity：提取到剧情句、丢掉引擎类名",
                texts.Any(t => t.Contains("rain falls on the old station")) &&
                !texts.Any(t => t.Contains("UnityEngine")),
                string.Join(" | ", texts.Take(3)));

            // 识别需要一个 Unity 的 dll 标记（真实游戏都有 UnityPlayer.dll）
            File.WriteAllBytes(Path.Combine(root, "UnityPlayer.dll"), new byte[16]);
            var detected = EngineDetector.DetectInDirectory(root, game.ExePath);
            Check("Unity：识别为 unity", detected.EngineId == "unity", detected.EngineId);

            var patch = adapter.Apply(game, new TranslationProject(), new PatchOptions(), null, default);
            Check("Unity：只读（应用不改游戏文件）",
                !adapter.CanPatch && patch.FilesChanged == 0 && patch.Warnings.Any(w => w.Contains("没有改动")),
                patch.Warnings.FirstOrDefault() ?? "(无)");

            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("Unity：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }

    /// <summary>块内容：一串 "u32 长度 + UTF-8"（Unity 的字符串序列化）。</summary>
    private static byte[] BuildBlock(params string[] strings)
    {
        using var ms = new MemoryStream();
        foreach (var s in strings)
        {
            var bytes = Encoding.UTF8.GetBytes(s);
            ms.Write(BitConverter.GetBytes((uint)bytes.Length));
            ms.Write(bytes);
        }
        return ms.ToArray();
    }

    /// <summary>写一个最小可用的 UnityFS v8 包（compType=0 不压缩，块信息在头之后，对齐 16）。</summary>
    private static void WriteFakeBundle(string path, byte[][] blocks)
    {
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);

        // 头
        w.Write(Encoding.ASCII.GetBytes("UnityFS\0"));
        WriteU32Be(w, 8);                               // version
        w.Write(Encoding.ASCII.GetBytes("5.x.x\0"));    // unityVersion
        w.Write(Encoding.ASCII.GetBytes("6000.0.71f1\0")); // unityRevision（v>=7）
        long sizePos = fs.Position;
        WriteI64Be(w, 0);                               // size 占位
        long infoSizePos = fs.Position;
        WriteU32Be(w, 0);                               // compressedBlocksInfoSize 占位
        long infoUncompPos = fs.Position;
        WriteU32Be(w, 0);                               // uncompressedBlocksInfoSize 占位
        WriteU32Be(w, 0x200);                           // flags：无压缩 + 对齐 16

        // 对齐 16
        while (fs.Position % 16 != 0) w.Write((byte)0);

        // 块信息：16 字节 hash + u32 count + 每块 (u32 原始, u32 压缩, u16 flags)
        using var info = new MemoryStream();
        using (var iw = new BinaryWriter(info, Encoding.UTF8, leaveOpen: true))
        {
            iw.Write(new byte[16]);
            WriteU32Be(iw, (uint)blocks.Length);
            foreach (var b in blocks)
            {
                WriteU32Be(iw, (uint)b.Length);
                WriteU32Be(iw, (uint)b.Length);
                iw.Write((ushort)0);
            }
        }
        var infoBytes = info.ToArray();
        w.Write(infoBytes);

        // 数据块
        foreach (var b in blocks) w.Write(b);

        var end = fs.Position;
        fs.Seek(sizePos, SeekOrigin.Begin);
        WriteI64Be(w, end);
        fs.Seek(infoSizePos, SeekOrigin.Begin);
        WriteU32Be(w, (uint)infoBytes.Length);
        fs.Seek(infoUncompPos, SeekOrigin.Begin);
        WriteU32Be(w, (uint)infoBytes.Length);
    }

    private static void WriteU32Be(BinaryWriter w, uint v)
    {
        w.Write((byte)(v >> 24)); w.Write((byte)(v >> 16));
        w.Write((byte)(v >> 8)); w.Write((byte)v);
    }

    private static void WriteI64Be(BinaryWriter w, long v)
    {
        for (int i = 7; i >= 0; i--) w.Write((byte)(v >> (8 * i)));
    }
}
