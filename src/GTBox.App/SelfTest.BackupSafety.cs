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

            // M1：同长度但内容不同的损坏 blob，再次创建同内容时必须检测到并重写，不能复用/沿用损坏文件。
            File.WriteAllText(blob2, "HELLO V2", new UTF8Encoding(false)); // 与 "hello v2" 同为 8 字节
            var m4 = svc.Create(game, new[] { "a.txt" });
            var repaired = File.ReadAllText(blob2) == "hello v2";
            var (ok4, msg4) = svc.Restore(game, m4.Id);
            Check("备份安全：同长度损坏 blob 不被去重复用，重写后备份可还原",
                repaired && ok4 && m4.Id != m3.Id && File.ReadAllText(file) == "hello v2",
                $"重写={repaired} 新备份={m4.Id} ok={ok4} | {msg4}");

            // M1 写入路径：新清单签名与已有备份不同，但条目命中了同长度损坏的已有 blob → 写 blob 前也要验 SHA 并重写。
            var shared = Path.Combine(gameDir, "b.txt");
            File.WriteAllText(shared, "hello v2", new UTF8Encoding(false));
            var m5 = svc.Create(game, new[] { "b.txt" });
            File.WriteAllText(blob2, "HELLO V2", new UTF8Encoding(false)); // 再次同长度损坏共享 blob（sha 即 blob2）
            File.WriteAllText(shared, "changed-b", new UTF8Encoding(false));
            var m6 = svc.Create(game, new[] { "a.txt", "b.txt" });
            var (ok6, msg6) = svc.Restore(game, m6.Id);
            Check("备份安全：新清单复用同长度损坏 blob 前会校验并重写",
                ok6 && m5.Entries[0].Sha256 == m6.Entries.First(e => e.Path == "a.txt").Sha256 &&
                File.ReadAllText(blob2) == "hello v2" &&
                File.ReadAllText(file) == "hello v2" && File.ReadAllText(shared) == "changed-b",
                $"m5={m5.Id} m6={m6.Id} ok={ok6} | {msg6}");

            // 清单损坏 → GcBlobs 不能删 blob（修复前会把坏清单引用的 blob 删光）
            var before = Blobs();
            File.WriteAllText(Path.Combine(AppPaths.BackupsDir, game.Id, m1.Id, "manifest.json"),
                "{ 这不是合法 JSON", new UTF8Encoding(false));
            svc.GcBlobs(game.Id);
            Check("备份安全：清单损坏时不回收 blob", Blobs() == before, $"回收前={before} 回收后={Blobs()}");

            // L3：清单 Id 为空/与所在目录不一致 → 不进入列表（UI 拿不到空 Id；Gc 也因 parseFailed 保守跳过）。
            var rogueName = "rogue-" + Guid.NewGuid().ToString("N")[..8];
            var rogueDir = Path.Combine(AppPaths.BackupsDir, game.Id, rogueName);
            Directory.CreateDirectory(rogueDir);
            File.WriteAllText(Path.Combine(rogueDir, "manifest.json"),
                System.Text.Json.JsonSerializer.Serialize(new BackupManifest
                {
                    Id = "", GameId = game.Id, GameTitle = "BS", Kind = "manual",
                    CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
                    Files = new List<string> { "a.txt" },
                    Entries = new List<BackupFileEntry> { new() { Path = "a.txt", Sha256 = m2.Entries[0].Sha256, Size = m2.Entries[0].Size } }
                }), new UTF8Encoding(false));
            var listedIds = svc.List(game.Id).Select(x => x.Id).ToList();
            var blobCountBeforeRogueGc = Blobs();
            svc.GcBlobs(game.Id);
            Check("备份安全：清单 Id 与目录不一致的条目被列表忽略（不会露出空 Id）",
                !listedIds.Contains(rogueName) && !listedIds.Contains("") &&
                Directory.Exists(rogueDir) && Blobs() == blobCountBeforeRogueGc,
                $"列表 Id=[{string.Join(",", listedIds)}] rogue 仍在={Directory.Exists(rogueDir)}");

            // L3：非法 backupId → DeleteBackup / Restore 一律拒绝，目录树不变。
            // 注意 Delete 的非法值只选「即使回归也不会波及其它游戏备份」的：""/"."/"a\\b"/不存在的父级路径；
            // ".." 等对删除而言会指向备份根，只在只读的 Restore 上测试（若回归也只会因找不到清单返回 false）。
            var backupsGameRoot = Path.Combine(AppPaths.BackupsDir, game.Id);
            string Tree() => string.Join("|", Directory.GetFileSystemEntries(backupsGameRoot, "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(backupsGameRoot, p) + (File.Exists(p) ? ":" + new FileInfo(p).Length : "/"))
                .OrderBy(x => x, StringComparer.Ordinal));
            var treeBefore = Tree();
            var deleteInvalid = new[]
            {
                "", " ", ".", "a\\b", "a/b", "../selftest-missing-" + runId,
                Path.Combine(root, "abs-missing-" + runId),
                // L4：blobs（含大小写变体）是保留的 blob 存储目录，不能通过 backupId 删除/还原。
                "blobs", "Blobs", "BLOBS"
            };
            var restoreInvalid = new[]
            {
                "", " ", ".", "..", "../x", "..\\x", "a/b", "a\\b", "x..y",
                Path.Combine(root, "abs-missing-" + runId),
                "blobs", "Blobs", "BLOBS"
            };
            var acceptedDelete = deleteInvalid.Where(id => svc.DeleteBackup(game.Id, id)).ToList();
            var acceptedRestore = restoreInvalid.Where(id => svc.Restore(game, id).ok).ToList();
            Check("备份安全：非法 backupId 的删除/还原全部拒绝且目录树不变",
                acceptedDelete.Count == 0 && acceptedRestore.Count == 0 && Tree() == treeBefore,
                $"delete 接受=[{string.Join(",", acceptedDelete)}] restore 接受=[{string.Join(",", acceptedRestore)}] 树不变={Tree() == treeBefore}");
            var reservedDeleteAccepted = new[] { "blobs", "Blobs", "BLOBS" }.Where(id => svc.DeleteBackup(game.Id, id)).ToList();
            var reservedRestoreAccepted = new[] { "blobs", "Blobs", "BLOBS" }.Where(id => svc.Restore(game, id).ok).ToList();
            Check("备份安全：保留名 blobs（及大小写变体）不能删除/还原，blob 目录与备份树完整",
                reservedDeleteAccepted.Count == 0 && reservedRestoreAccepted.Count == 0 &&
                Directory.Exists(blobsDir) && Blobs() > 0 && Tree() == treeBefore,
                $"delete 接受=[{string.Join(",", reservedDeleteAccepted)}] restore 接受=[{string.Join(",", reservedRestoreAccepted)}] " +
                $"blob 目录={Directory.Exists(blobsDir)} blob 数={Blobs()} 树不变={Tree() == treeBefore}");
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

        // High1 并发回归：并行 Create + GcBlobs/Prune/DeleteBackup 清理循环，每个返回成功的备份都必须可还原。
        TestBackupConcurrency();
    }

    private static void TestBackupConcurrency()
    {
        var runId = "selftest-backup-conc-" + Environment.ProcessId + "-" + DateTime.UtcNow.Ticks;
        var root = Path.Combine(AppPaths.DataDir, runId);
        try { Directory.Delete(root, true); } catch { }
        try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, runId), true); } catch { }
        var gameDir = Path.Combine(root, "game");
        Directory.CreateDirectory(gameDir);
        var game = new GameEntry
        {
            Id = runId, Title = "BC", EngineId = "generic",
            RootDir = gameDir, ExePath = Path.Combine(gameDir, "w0.txt")
        };
        var svc = new BackupService { KeepCount = 0 };
        try
        {
            // 预置一份会被清理线程并发删除的旧备份（DeleteBackup 内部也会 GcBlobs）
            File.WriteAllText(Path.Combine(gameDir, "old.txt"), "old-baseline", new UTF8Encoding(false));
            var oldId = svc.Create(game, new[] { "old.txt" }, "manual", "并发旧备份").Id;

            const int writers = 3, iterations = 20;
            var successes = new System.Collections.Concurrent.ConcurrentBag<(string id, string rel, string content)>();
            var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
            var writerTasks = Enumerable.Range(0, writers).Select(w => Task.Run(() =>
            {
                var rel = "w" + w + ".txt";
                var path = Path.Combine(gameDir, rel);
                for (int i = 0; i < iterations; i++)
                {
                    var content = $"writer-{w}-iter-{i}-{Guid.NewGuid():N}";
                    try
                    {
                        File.WriteAllText(path, content, new UTF8Encoding(false));
                        var m = svc.Create(game, new[] { rel }, "manual", "并发");
                        successes.Add((m.Id, rel, content));
                    }
                    catch (Exception ex) { errors.Add("writer-" + w + "#" + i + "：" + ex.Message); }
                    Thread.Sleep(1); // 给清理循环留出穿插窗口
                }
            })).ToArray();

            var cleanup = Task.Run(() =>
            {
                int laps = 0;
                while (!writerTasks.All(t => t.IsCompleted) && laps < 20000)
                {
                    try
                    {
                        svc.GcBlobs(game.Id);            // 原竞态：把尚未挂清单的新 blob 当孤儿删
                        svc.Prune(game.Id, 10_000);      // keep 足够大，不合法删新清单，只触发内部 GcBlobs
                        svc.DeleteBackup(game.Id, oldId); // 删旧清单并回收其 blob，不能误删并发创建的新 blob
                    }
                    catch (Exception ex) { errors.Add("cleanup：" + ex.Message); }
                    laps++;
                    Thread.Sleep(1);
                }
            });

            Task.WaitAll(writerTasks.Concat(new[] { cleanup }).ToArray());
            Check("备份并发：并行创建 + 清理循环全部无异常完成",
                errors.IsEmpty && successes.Count == writers * iterations,
                $"成功创建 {successes.Count}/{writers * iterations}，异常 {errors.Count} 条" + (errors.IsEmpty ? "" : "：" + errors.First()));

            // 显式再删一次旧备份（可能已被清理线程删掉），确保其 blob 回收不会伤到新备份。
            svc.DeleteBackup(game.Id, oldId);
            var successIds = successes.Select(s => s.id).ToHashSet(StringComparer.Ordinal);
            var listed = svc.List(game.Id);
            Check("备份并发：清理循环后清单只保留创建成功的备份（旧备份已删除、锁文件不混入）",
                listed.Count == successIds.Count && listed.All(x => successIds.Contains(x.Id) && x.Entries.Count == 1),
                $"清单 {listed.Count} 份，成功创建 {successIds.Count} 份");

            int bad = 0;
            var badMsg = new List<string>();
            foreach (var s in successes)
            {
                try
                {
                    var target = Path.Combine(gameDir, s.rel);
                    File.WriteAllText(target, "clobbered", new UTF8Encoding(false));
                    var (ok, msg) = svc.Restore(game, s.id, new[] { s.rel });
                    if (!ok || File.ReadAllText(target) != s.content)
                    {
                        bad++;
                        if (badMsg.Count < 3) badMsg.Add($"{s.id}/{s.rel}: ok={ok} {msg}");
                    }
                }
                catch (Exception ex) { bad++; if (badMsg.Count < 3) badMsg.Add(ex.Message); }
            }
            Check("备份并发：每个返回成功的备份随后都能还原且内容与当时一致",
                bad == 0 && successes.Count > 0,
                bad == 0 ? $"逐个还原验证通过 {successes.Count} 份" : $"失败 {bad} 份：" + string.Join("；", badMsg));
            Check("备份并发：跨进程锁文件位于备份根且不进入备份列表",
                File.Exists(Path.Combine(AppPaths.BackupsDir, ".backup.lock")) &&
                svc.List(game.Id).All(x => x.Id != ".backup.lock"),
                "锁文件=" + File.Exists(Path.Combine(AppPaths.BackupsDir, ".backup.lock")));
        }
        catch (Exception ex)
        {
            Check("备份并发：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
            try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, runId), true); } catch { }
        }
    }
}
