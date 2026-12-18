using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>BISHOP / BLUE GALE 的 FilePackVer3.0 归档识别（鬼父2 的 GameData\data*.pack）。</summary>
public static partial class SelfTest
{
    private static void TestFilePackProbe(string root)
    {
        // 造一个尾巴符合 FilePackVer3.0 的假文件：u32 magic + 版本串(16) + u32 条目数 + u64 索引偏移
        var dir = Path.Combine(root, "FilePackGame");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        var data = Path.Combine(dir, "GameData");
        Directory.CreateDirectory(data);

        static byte[] Tail(string marker, uint entries, ulong offset)
        {
            using var ms = new MemoryStream();
            ms.Write(BitConverter.GetBytes(0x77D08E53u));
            var ver = new byte[16];
            Encoding.ASCII.GetBytes(marker).CopyTo(ver, 0);
            ms.Write(ver);
            ms.Write(BitConverter.GetBytes(entries));
            ms.Write(BitConverter.GetBytes(offset));
            return ms.ToArray();
        }

        var pack = Tail("FilePackVer3.0", 1258, 37_003_622);
        var key = Tail("KeyFile ver1.0", 2, 1_569_453);
        // 文件本体：前面塞 2MB 的 0，尾巴才是标识（解析只看尾部）
        static void WriteWithTail(string path, byte[] tail, int filler)
        {
            using var fs = File.Create(path);
            fs.SetLength(filler);
            fs.Seek(0, SeekOrigin.End);
            fs.Write(tail);
        }
        WriteWithTail(Path.Combine(data, "data0.pack"), pack, 2 << 20);
        WriteWithTail(Path.Combine(data, "data4.pack"), key, 1 << 20);

        var info = FilePackProbe.Probe(Path.Combine(data, "data0.pack"));
        Check("FilePack：识别出 FilePackVer3.0 与条目数",
            info is { Kind: "FilePack", Entries: 1258 } && info.Version.Contains("FilePackVer3.0"),
            info?.ToString() ?? "(未识别)");
        var keyInfo = FilePackProbe.Probe(Path.Combine(data, "data4.pack"));
        Check("FilePack：识别出 KeyFile 密钥文件", keyInfo is { Kind: "KeyFile" }, keyInfo?.ToString() ?? "(未识别)");

        // 真实密钥文件的 KeyFile 标识在**文件头**、尾部只有 FilePackVer 块 —— 必须仍判为 KeyFile
        var realKey = Path.Combine(root, "RealKey.pack");
        using (var fs = File.Create(realKey))
        {
            var head = new byte[16];
            Encoding.ASCII.GetBytes("KeyFile ver1.0").CopyTo(head, 0);
            fs.Write(head);
            fs.SetLength(4096);
            fs.Seek(0, SeekOrigin.End);
            fs.Write(Tail("FilePackVer1.0", 2, 1_569_453));
        }
        var realKeyInfo = FilePackProbe.Probe(realKey);
        Check("FilePack：头部带 KeyFile、尾部只有 FilePackVer 时仍判为 KeyFile",
            realKeyInfo is { Kind: "KeyFile" }, realKeyInfo?.ToString() ?? "(未识别)");

        var desc = FilePackProbe.DescribeDirectory(data);
        Check("FilePack：目录级描述包含条目数与「哈希/加密」说明",
            desc is not null && desc.Contains("FilePack") && desc.Contains("哈希") && desc.Contains("KeyFile"),
            desc?.Length > 130 ? desc[..130] : desc ?? "(无)");

        // 挂到通用适配器的警告上
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "Hello there friend");
        var game = new GameEntry
        {
            Id = "test-filepack", RootDir = dir, ExePath = Path.Combine(dir, "game.exe"),
            EngineId = "generic", EngineName = "通用文本", Title = "FilePack"
        };
        var res = new GenericAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        var joined = string.Join(" | ", res.Warnings);
        Check("FilePack：提取警告里带出格式说明",
            joined.Contains("FilePack") && joined.Contains("哈希"), joined.Length > 120 ? joined[..120] : joined);
    }
}
