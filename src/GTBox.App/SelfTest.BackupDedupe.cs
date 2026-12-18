using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>v1.70.0：回写备份内容寻址去重 + 删除 + 还原 + 旧格式兼容。</summary>
    private static void TestBackupDedupe()
    {
        // 每次用唯一 id：上一次自测若被中断（进程被杀/安装覆盖），残留备份会让本用例的
        // "份数/blob 数"计数断言失败 —— 装机后首跑曾因此挂掉 3~5 条。唯一 id + 开局清目录 = 免疫。
        var runId = "selftest-backup-dedupe-" + Environment.ProcessId + "-" + DateTime.UtcNow.Ticks;
        var root = Path.Combine(AppPaths.DataDir, runId);
        try { Directory.Delete(root, true); } catch { }
        try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, runId), true); } catch { }
        var gameDir = Path.Combine(root, "game");
        Directory.CreateDirectory(gameDir);
        var game = new GameEntry
        {
            Id = runId, Title = "BD", EngineId = "generic",
            RootDir = gameDir, ExePath = Path.Combine(gameDir, "a.txt")
        };
        var file = Path.Combine(gameDir, "a.txt");
        var svc = new BackupService { KeepCount = 0 };   // 测试里关掉自动清理
        var blobsDir = Path.Combine(AppPaths.BackupsDir, game.Id, "blobs");
        int Blobs() => Directory.Exists(blobsDir) ? Directory.GetFiles(blobsDir).Length : 0;

        try
        {
            File.WriteAllText(file, "hello", new UTF8Encoding(false));
            var m1 = svc.Create(game, new[] { "a.txt" });
            var m2 = svc.Create(game, new[] { "a.txt" });

            Check("备份去重：内容没变就复用同一份（不新建目录）",
                m1.Id == m2.Id && m2.Deduplicated && svc.List(game.Id).Count == 1,
                $"m1={m1.Id} m2={m2.Id} 复用={m2.Deduplicated} 份数={svc.List(game.Id).Count}");
            Check("备份去重：blob 只存一份", Blobs() == 1, $"blob 数={Blobs()}");

            File.WriteAllText(file, "hello v2", new UTF8Encoding(false));
            var m3 = svc.Create(game, new[] { "a.txt" });
            Check("备份：内容变了会新建一份、旧 blob 保留",
                m3.Id != m1.Id && svc.List(game.Id).Count == 2 && Blobs() == 2,
                $"份数={svc.List(game.Id).Count} blob={Blobs()}");

            var (ok1, msg1) = svc.Restore(game, m1.Id);
            Check("备份去重：去重后的备份仍能正确还原",
                ok1 && File.ReadAllText(file) == "hello", msg1 + " | 内容=" + File.ReadAllText(file));

            var usage = svc.Usage(game.Id);
            Check("备份统计：份数与去重大小正确",
                usage.Count == 2 && usage.UniqueBytes == 5 + 8,
                usage.Summary);

            var deleted = svc.DeleteBackup(game.Id, m1.Id);
            Check("备份删除：未被引用的 blob 被回收，其它份仍可用",
                deleted && svc.List(game.Id).Count == 1 && Blobs() == 1,
                $"删除={deleted} 份数={svc.List(game.Id).Count} blob={Blobs()}");
            var (ok2, msg2) = svc.Restore(game, m3.Id);
            Check("备份删除：剩下的备份还原正常",
                ok2 && File.ReadAllText(file) == "hello v2", msg2);

            // 旧格式兼容：手工造一个 files/ + manifest.json
            var legacyId = "20200101-000000-001";
            var legacyDir = Path.Combine(AppPaths.BackupsDir, game.Id, legacyId);
            Directory.CreateDirectory(Path.Combine(legacyDir, "files"));
            File.WriteAllText(Path.Combine(legacyDir, "files", "a.txt"), "legacy", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(legacyDir, "manifest.json"),
                JsonSerializer.Serialize(new BackupManifest
                {
                    Id = legacyId, GameId = game.Id, GameTitle = "BD", Kind = "patch",
                    CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() - 100000,
                    Files = new List<string> { "a.txt" }
                }), new UTF8Encoding(false));
            var legacy = svc.List(game.Id).FirstOrDefault(x => x.Id == legacyId);
            var (ok3, msg3) = svc.Restore(game, legacyId);
            Check("备份兼容：旧格式（files/ 目录）能列出并还原",
                legacy is not null && ok3 && File.ReadAllText(file) == "legacy",
                (legacy is null ? "列不出" : "已列出") + " | " + msg3);

            var cleared = svc.DeleteAll(game.Id);
            Check("备份清空：整目录删除", cleared && !Directory.Exists(Path.Combine(AppPaths.BackupsDir, game.Id)),
                "cleared=" + cleared);
        }
        catch (Exception ex)
        {
            Check("备份去重：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
            try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, game.Id), true); } catch { }
        }
    }
}
