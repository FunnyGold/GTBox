using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>P0 数据安全修复的回归：blob 校验、清单损坏保护、还原成功判定。</summary>
    private static void TestBackupSafety()
    {
        // 同 BackupDedupe：唯一 id + 开局清两处目录，避免被中断的上次自测留下残留影响计数
        var runId = "selftest-backup-safety-" + Environment.ProcessId + "-" + DateTime.UtcNow.Ticks;
        var root = Path.Combine(AppPaths.DataDir, runId);
        try { Directory.Delete(root, true); } catch { }
        try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, runId), true); } catch { }
        var gameDir = Path.Combine(root, "game");
        Directory.CreateDirectory(gameDir);
        var game = new GameEntry
        {
            Id = runId, Title = "BS", EngineId = "generic",
            RootDir = gameDir, ExePath = Path.Combine(gameDir, "a.txt")
        };
        var file = Path.Combine(gameDir, "a.txt");
        var svc = new BackupService { KeepCount = 0 };
        var blobsDir = Path.Combine(AppPaths.BackupsDir, game.Id, "blobs");
        int Blobs() => Directory.Exists(blobsDir) ? Directory.GetFiles(blobsDir).Length : 0;

        try
        {
            File.WriteAllText(file, "hello", new UTF8Encoding(false));
            var m1 = svc.Create(game, new[] { "a.txt" });
            var (ok1, msg1) = svc.Restore(game, m1.Id);
            Check("备份安全：正常还原仍然成功",
                ok1 && File.ReadAllText(file) == "hello", msg1);

            // blob 缺失 → 必须判失败（修复前 restored==0 && failed==0 会返回 true）
            var blob1 = Path.Combine(blobsDir, m1.Entries[0].Sha256.ToLowerInvariant());
            File.Delete(blob1);
            var (ok2, msg2) = svc.Restore(game, m1.Id);
            Check("备份安全：blob 缺失时还原必须判失败", !ok2, $"ok={ok2} | {msg2}");

            // blob 被截断 → 重新备份时必须重写，不能"存在就跳过"
            File.WriteAllText(file, "hello v2", new UTF8Encoding(false));
            var m2 = svc.Create(game, new[] { "a.txt" });
            var blob2 = Path.Combine(blobsDir, m2.Entries[0].Sha256.ToLowerInvariant());
            File.WriteAllText(blob2, "x", new UTF8Encoding(false));
            var m3 = svc.Create(game, new[] { "a.txt" });
            var len = new FileInfo(blob2).Length;
            Check("备份安全：blob 长度与清单不符时重新写入",
                len == m2.Entries[0].Size && m3.Id != m2.Id,
                $"blob 长度={len} 期望={m2.Entries[0].Size} 新备份={m3.Id}");

            // 清单损坏 → GcBlobs 不能删 blob（修复前会把坏清单引用的 blob 删光）
            var before = Blobs();
            File.WriteAllText(Path.Combine(AppPaths.BackupsDir, game.Id, m1.Id, "manifest.json"),
                "{ 这不是合法 JSON", new UTF8Encoding(false));
            svc.GcBlobs(game.Id);
            Check("备份安全：清单损坏时不回收 blob", Blobs() == before, $"回收前={before} 回收后={Blobs()}");
        }
        catch (Exception ex)
        {
            Check("备份安全：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
            try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, game.Id), true); } catch { }
        }
    }
}
