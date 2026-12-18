using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>通用适配器：游戏主要内容在打包文件里时必须明确提示（鬼父2 的 GameData\data*.pack）。</summary>
public static partial class SelfTest
{
    private static void TestPackedDataWarning(string root)
    {
        var dir = Path.Combine(root, "PackedGame");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(Path.Combine(dir, "GameData"));
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "Hello there friend\nSecond line");
        // 造一个 >1MB 的 .pack（内容无所谓，只看大小与扩展名）
        var pack = Path.Combine(dir, "GameData", "data0.pack");
        using (var fs = File.Create(pack)) fs.SetLength(2L * 1024 * 1024);

        var game = new GameEntry
        {
            Id = "test-packed", RootDir = dir, ExePath = Path.Combine(dir, "game.exe"),
            EngineId = "generic", EngineName = "通用文本", Title = "Packed"
        };
        var res = new GenericAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        var joined = string.Join(" | ", res.Warnings);
        Check("打包文件：提取后给出「主要内容在打包文件里」警告",
            joined.Contains("打包文件") && joined.Contains("data0.pack"), joined.Length > 120 ? joined[..120] : joined);
        Check("打包文件：警告里带总大小 M",
            System.Text.RegularExpressions.Regex.IsMatch(joined, @"合计\s*\d+\s*MB"), "");

        // 没有打包文件时不该出现这条警告
        var dir2 = Path.Combine(root, "PlainGame");
        if (Directory.Exists(dir2)) Directory.Delete(dir2, true);
        Directory.CreateDirectory(dir2);
        File.WriteAllText(Path.Combine(dir2, "notes.txt"), "Hello there friend");
        var game2 = new GameEntry
        {
            Id = "test-plain", RootDir = dir2, ExePath = Path.Combine(dir2, "game.exe"),
            EngineId = "generic", EngineName = "通用文本", Title = "Plain"
        };
        var res2 = new GenericAdapter().Extract(game2, new ExtractionOptions(), null, CancellationToken.None);
        Check("打包文件：没有打包文件的游戏不误报",
            !string.Join(" | ", res2.Warnings).Contains("主要内容在打包文件里"), "");
    }
}
