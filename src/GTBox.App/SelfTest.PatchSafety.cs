using System.IO;
using System.Text;
using System.Security.Cryptography;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>
/// 回写失败时的安全性：目标文件被占用（游戏正在跑、被杀毒锁住）时，
/// 必须①报错不静默成功 ②原文件一个字节都不变 ③不留 .gtbox-tmp 残渣；
/// 占用解除后再跑一次要能正常写回（原子写：先写临时文件再 Move 替换）。
/// </summary>
public static partial class SelfTest
{
    private static void TestPatchFailure(string root)
    {
        var dir = Path.Combine(root, "PatchFail");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        var data = Path.Combine(dir, "www", "data");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(dir, "Game.exe"), "MV");
        var sysPath = Path.Combine(data, "System.json");
        File.WriteAllText(sysPath, """
        {
          "gameTitle": "勇者の冒険",
          "currencyUnit": "ゴールド"
        }
        """, new UTF8Encoding(false));

        var game = new GameEntry
        {
            Id = "test-patch-fail", ExePath = Path.Combine(dir, "Game.exe"), RootDir = dir,
            EngineId = "mv", EngineName = "RPG Maker MV", Title = "PatchFail"
        };
        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = "PatchFail", EngineId = "mv",
            Segments = new List<Segment>
            {
                new() { File = "www/data/System.json", Locator = "gameTitle", Original = "勇者の冒険", Translated = "勇者的冒险", Kind = "system" },
            }
        };
        var adapter = EngineRegistry.Get("mv");
        var opts = new PatchOptions { CreateBackup = false };
        var before = SHA256.HashData(File.ReadAllBytes(sysPath));

        // ① 用 FileShare.None 占住文件，模拟"游戏正在运行/文件被锁"
        bool warned = false;
        using (var hold = new FileStream(sysPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var res = adapter.Apply(game, project, opts, null, CancellationToken.None);
            warned = res.Warnings.Any(w => w.Contains("回写失败")) && res.ValuesChanged == 0;
        }
        var after = SHA256.HashData(File.ReadAllBytes(sysPath));
        Check("回写失败：文件被占用时报错，不静默成功", warned, "");
        Check("回写失败：原文件一个字节都没变", before.SequenceEqual(after), "");
        Check("回写失败：不留 .gtbox-tmp 临时文件",
            !File.Exists(sysPath + ".gtbox-tmp") && Directory.GetFiles(data, "*.gtbox-tmp").Length == 0, "");

        // ② 占用解除后重跑，应正常写回
        var res2 = adapter.Apply(game, project, opts, null, CancellationToken.None);
        var text2 = File.ReadAllText(sysPath, new UTF8Encoding(false));
        Check("回写重试：占用解除后能正常写回", res2.ValuesChanged >= 1 && text2.Contains("勇者的冒险"), res2.Summary);
        Check("回写重试：写回后没有残留临时文件",
            Directory.GetFiles(data, "*.gtbox-tmp").Length == 0, "");
    }
}
