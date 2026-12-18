using System.IO;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// 备份还原的两项增强：
/// ① 还原前校验内容 SHA-256（原来只校验长度，同长度损坏会被盖到游戏文件上）。
/// ② 只还原指定文件（界面/命令行的"单文件还原"）。
/// </summary>
public static partial class SelfTest
{
    private static void TestBackupRestore2()
    {
        var runId = "selftest-backup2-" + Environment.ProcessId + "-" + DateTime.UtcNow.Ticks;
        var root = Path.Combine(AppPaths.DataDir, runId);
        try { Directory.Delete(root, true); } catch { }
        try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, runId), true); } catch { }
        var gameDir = Path.Combine(root, "game");
        Directory.CreateDirectory(gameDir);

        var game = new GameEntry
        {
            Id = runId, Title = "BR2", EngineId = "generic",
            RootDir = gameDir, ExePath = Path.Combine(gameDir, "a.json")
        };
        var svc = new BackupService { KeepCount = 0 };
        var fa = Path.Combine(gameDir, "a.json");
        var fb = Path.Combine(gameDir, "b.json");

        try
        {
            File.WriteAllText(fa, "AAAA-original", new UTF8Encoding(false));
            File.WriteAllText(fb, "BBBB-original", new UTF8Encoding(false));
            var m = svc.Create(game, new[] { "a.json", "b.json" });

            // ① 同长度、内容被改的 blob → 必须拒绝还原，且不能盖掉游戏文件
            var blobA = Path.Combine(AppPaths.BackupsDir, game.Id, "blobs", m.Entries.First(e => e.Path == "a.json").Sha256);
            File.WriteAllText(blobA, "XXXX-original", new UTF8Encoding(false));   // 长度相同，内容不同
            File.WriteAllText(fa, "AAAA-translated", new UTF8Encoding(false));
            var (okBad, msgBad) = svc.Restore(game, m.Id);
            Check("备份还原：内容校验失败时拒绝还原（不把人造损坏盖到游戏上）",
                !okBad && File.ReadAllText(fa) == "AAAA-translated" && msgBad.Contains("SHA-256"),
                msgBad);

            // 让 blob 恢复正确，再测单文件还原
            File.WriteAllText(blobA, "AAAA-original", new UTF8Encoding(false));
            File.WriteAllText(fa, "AAAA-translated", new UTF8Encoding(false));
            File.WriteAllText(fb, "BBBB-translated", new UTF8Encoding(false));
            var (okOne, msgOne) = svc.Restore(game, m.Id, new[] { "a.json" });
            Check("备份还原：只还原指定文件（a 回原文，b 保持不动）",
                okOne && File.ReadAllText(fa) == "AAAA-original" && File.ReadAllText(fb) == "BBBB-translated",
                msgOne);

            // ③ 整份还原仍然可用
            var (okAll, msgAll) = svc.Restore(game, m.Id);
            Check("备份还原：整份还原仍正常",
                okAll && File.ReadAllText(fa) == "AAAA-original" && File.ReadAllText(fb) == "BBBB-original",
                msgAll);
        }
        catch (Exception ex)
        {
            Check("备份还原：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
            try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, game.Id), true); } catch { }
        }
    }
}
