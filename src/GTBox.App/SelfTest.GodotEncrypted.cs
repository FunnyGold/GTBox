using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>
/// 加密 pck（导出时用了 --encryption-key）必须**明确说出原因**，而不是笼统的"没找到可读的 pck"。
/// 真实样本：ZombieSurvivalGame（pck v4 / Godot 4.7.2 / flags=0x3，582 条目读不出）。
/// </summary>
public static partial class SelfTest
{
    private static void TestGodotEncryptedPack(string root)
    {
        var dir = Path.Combine(root, "GodotEncrypted");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);

        // 造一个"文件表加密"的 pck v3：flags=1（PACK_DIR_ENCRYPTED）
        var pckPath = Path.Combine(dir, "enc.pck");
        using (var fs = File.Create(pckPath))
        using (var w = new BinaryWriter(fs))
        {
            w.Write(Encoding.ASCII.GetBytes("GDPC"));
            w.Write(3u);                       // 格式版本
            w.Write(4u); w.Write(4u); w.Write(0u);   // Godot 4.4.0
            w.Write(1u);                       // flags = 1 → 目录加密
            w.Write(112ul);                    // file_base
            w.Write((ulong)fs.Length + 8);     // dir_offset（随便指个位置）
            for (int i = 0; i < 16; i++) w.Write(0u);   // reserved
            w.Write(0u);                       // file_count
            w.Write(new byte[64]);             // 假目录密文
        }

        var game = new GameEntry
        {
            Id = "test-godot-encrypted", RootDir = dir, ExePath = Path.Combine(dir, "game.exe"),
            EngineId = "godot", EngineName = "Godot", Title = "Encrypted"
        };
        var res = new GodotAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        var joined = string.Join(" | ", res.Warnings);
        Check("Godot 加密 pck：提示里说明「文件表加密」而不是笼统没找到",
            joined.Contains("加密", StringComparison.Ordinal) &&
            joined.Contains("密钥", StringComparison.Ordinal),
            joined.Length > 90 ? joined[..90] : joined);
        Check("Godot 加密 pck：不谎报提取到内容", res.Segments.Count == 0, $"片段 {res.Segments.Count}");
    }
}
