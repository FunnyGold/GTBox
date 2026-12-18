using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// 存档备份/还原加固（存档不可再生）：
/// ① 备份记 SHA-256，还原前校验（同长度损坏也拒绝）
/// ② 逐文件原子写（中途失败不留半截存档）
/// ③ 目标文件被占用时报错，不乱写
/// ④ 提示里说明"备份里没有的旧存档不会被删"
/// ⑤ （1.85.27）每次备份写 backup.json 清单；复制/校验失败整体失败并清理；
///    新格式还原按清单预检全部条目（存在 + 大小 + SHA-256 + 路径合法）后才落盘，缺失/损坏/越界一律拒绝。
/// ⑥ 兼容 1.85.28 之前的无清单旧格式：直接存档文件布局仍可列出与保守恢复；
///    旧格式须通过路径/重解析点/非空预检，全部暂存并校验源/副本一致后才原子替换，源备份保持只读。
/// </summary>
public static partial class SelfTest
{
    private static void TestSaveBackup2()
    {
        var runId = "selftest-savebk2-" + Environment.ProcessId + "-" + DateTime.UtcNow.Ticks;
        var root = Path.Combine(AppPaths.DataDir, runId);
        try { Directory.Delete(root, true); } catch { }
        try { Directory.Delete(Path.Combine(AppPaths.SaveBackupsDir, runId), true); } catch { }
        var saveDir = Path.Combine(root, "www", "save");
        Directory.CreateDirectory(saveDir);
        var game = new GameEntry
        {
            Id = runId, Title = "SaveBk2", EngineId = "mv",
            RootDir = root, ExePath = Path.Combine(root, "Game.exe")
        };
        var svc = new BackupService();
        var f1 = Path.Combine(saveDir, "file1.rpgsave");
        var f2 = Path.Combine(saveDir, "file2.rpgsave");
        var extra = Path.Combine(saveDir, "global.rpgsave");
        var backupRoot = Path.Combine(AppPaths.SaveBackupsDir, game.Id);
        string Sha(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
        int BackupDirs() => Directory.Exists(backupRoot) ? Directory.GetDirectories(backupRoot).Length : 0;
        string Snap() => (File.Exists(f1) ? File.ReadAllText(f1) : "<无>") + "|" + (File.Exists(f2) ? File.ReadAllText(f2) : "<无>") + "|" + (File.Exists(extra) ? File.ReadAllText(extra) : "<无>");

        try
        {
            File.WriteAllText(f1, "SAVE-1-original", new UTF8Encoding(false));
            File.WriteAllText(f2, "SAVE-2-original", new UTF8Encoding(false));
            var info = svc.CreateSaveBackup(game, saveDir, "unit");
            Check("存档备份：清单里记了每个文件的 SHA-256",
                info is not null && info.Entries.Count == 2 &&
                info.Entries.All(e => e.Sha256.Length == 64), info?.Entries.Count.ToString() ?? "null");
            Check("存档备份：backup.json 已落盘且内容与返回信息一致",
                info is not null && File.Exists(Path.Combine(info.Path, "backup.json")) &&
                File.ReadAllText(Path.Combine(info.Path, "backup.json")).Contains("\"Entries\"") &&
                info.Entries.All(e => Sha(Path.Combine(info.Path, e.Path)) == e.Sha256),
                info is null ? "info=null" : "已写入 " + Path.Combine(info.Path, "backup.json"));

            // 重新从磁盘读取（等价于重启后再列）：名称、条目、大小都要保留，不能退化为空 Entries 的合成条目。
            var listed = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == info!.Path);
            Check("存档备份：列表从 backup.json 读回名称与完整条目",
                listed is not null && listed.Name == "unit" && listed.Entries.Count == 2 &&
                listed.SizeBytes == info!.SizeBytes && listed.Entries.All(e => e.Sha256.Length == 64),
                listed is null ? "列表里找不到" : $"{listed.Name} / {listed.Entries.Count} 条 / {listed.SizeText}");

            // 改存档 + 新增一个"备份之后才产生"的存档
            File.WriteAllText(f1, "SAVE-1-modified", new UTF8Encoding(false));
            File.WriteAllText(f2, "SAVE-2-modified", new UTF8Encoding(false));
            File.WriteAllText(extra, "SAVE-global-new", new UTF8Encoding(false));

            var (ok, msg) = svc.RestoreSaveBackup(game, info!, saveDir);
            Check("存档还原：两个存档回到原样",
                ok && File.ReadAllText(f1) == "SAVE-1-original" && File.ReadAllText(f2) == "SAVE-2-original", msg);
            Check("存档还原：恢复后文件哈希与清单期望一致",
                ok && info!.Entries.All(e => Sha(Path.Combine(saveDir, e.Path)) == e.Sha256),
                string.Join("; ", info!.Entries.Select(e => e.Path + "=" + Sha(Path.Combine(saveDir, e.Path))[..12])));
            Check("存档还原：备份之后产生的存档不会被删（只提示）",
                File.Exists(extra) && File.ReadAllText(extra) == "SAVE-global-new" && msg.Contains("不会被删除"), msg);
            Check("存档还原：提示里带新增/覆盖统计", msg.Contains("覆盖"), msg);

            // 备份内容被同长度篡改 → 必须拒绝，不能盖到存档上
            var backupFile = Path.Combine(info!.Path, "file1.rpgsave");
            File.WriteAllText(backupFile, "XXVE-1-original", new UTF8Encoding(false));   // 同长度不同内容
            File.WriteAllText(f1, "SAVE-1-user", new UTF8Encoding(false));
            var (ok2, msg2) = svc.RestoreSaveBackup(game, info, saveDir);
            Check("存档还原：备份内容校验失败时拒绝还原",
                !ok2 && File.ReadAllText(f1) == "SAVE-1-user" && msg2.Contains("SHA-256"), msg2);

            // ── 缺失条目：整体拒绝，其余文件也不能被部分覆盖 ──
            File.Delete(extra);
            var info2 = svc.CreateSaveBackup(game, saveDir, "完整-v2");
            var state2 = Snap();
            var listed2 = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == info2!.Path);
            Check("存档备份：第二份备份正常创建并列出",
                info2 is not null && info2.Entries.Count == 2 && listed2 is not null && listed2.Name == "完整-v2",
                info2 is null ? "null" : $"{info2.Entries.Count} 条");

            // 在 info2 还完整时复制一份改大清单里的文件大小（稍后验证"大小不符"必须拒绝）。
            var badSizeDir = Path.Combine(backupRoot, "bad-size");
            Directory.CreateDirectory(badSizeDir);
            foreach (var f in Directory.EnumerateFiles(info2!.Path))
                File.Copy(f, Path.Combine(badSizeDir, Path.GetFileName(f)), true);
            var badManifest = JsonSerializer.Deserialize<SaveBackupInfo>(
                File.ReadAllText(Path.Combine(badSizeDir, "backup.json")),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            badManifest.Entries[0].Size += 1;
            File.WriteAllText(Path.Combine(badSizeDir, "backup.json"), JsonSerializer.Serialize(badManifest), new UTF8Encoding(false));

            File.Delete(Path.Combine(info2!.Path, "file2.rpgsave"));
            var listedMissing = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == info2!.Path);
            Check("存档备份：新格式缺文件时在列表标注不完整，不走旧格式回退",
                listedMissing is not null && listedMissing.Name.Contains("不完整") && !listedMissing.Name.Contains("旧格式备份"),
                listedMissing?.Name ?? "列表里找不到");
            var (okMissing, msgMissing) = svc.RestoreSaveBackup(game, info2, saveDir);
            Check("存档还原：备份文件缺失时整体拒绝且不覆盖当前存档",
                !okMissing && Snap() == state2 && msgMissing.Contains("缺失"), msgMissing);
            Check("存档还原：缺失消息指出缺失的具体文件",
                msgMissing.Contains("file2.rpgsave"), msgMissing);

            // ── 清单大小与文件不符：拒绝 ──
            var badSizeInfo = new SaveBackupInfo { GameId = game.Id, Name = "bad-size", Path = badSizeDir, Entries = badManifest.Entries };
            var (okSizeReject, msgSizeReject) = svc.RestoreSaveBackup(game, badSizeInfo, saveDir);
            Check("存档还原：清单大小不符时拒绝还原且不覆盖",
                !okSizeReject && Snap() == state2 && msgSizeReject.Contains("大小不符"), msgSizeReject);

            // ── 单文件复制/读取失败：整体返回 null、清理半成品、不产生成功条目 ──
            var beforeCount = BackupDirs();
            SaveBackupInfo? failedInfo;
            using (var hold = new FileStream(f2, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                failedInfo = svc.CreateSaveBackup(game, saveDir, "锁文件失败");
            }
            var afterFailed = svc.ListSaveBackups(game.Id);
            Check("存档备份：单文件失败时返回 null、清理半成品且不列入备份列表",
                failedInfo is null && BackupDirs() == beforeCount && !afterFailed.Any(x => x.Name == "锁文件失败"),
                $"info={(failedInfo is null ? "null" : failedInfo.Name)} 备份目录数 {beforeCount}→{BackupDirs()}");

            // 有 backup.json 但 Entries 为空的空壳/旧清单：同样列出标注不完整并拒绝恢复。
            var emptyManifestDir = Path.Combine(backupRoot, "legacy-empty-manifest");
            Directory.CreateDirectory(emptyManifestDir);
            File.WriteAllText(Path.Combine(emptyManifestDir, "file1.rpgsave"), "EMPTY-1", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(emptyManifestDir, "backup.json"),
                "{\"GameId\":\"" + game.Id + "\",\"Name\":\"旧清单\",\"Entries\":[]}", new UTF8Encoding(false));
            var emptyManifest = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == emptyManifestDir);
            var stateEmpty = Snap();
            var (okEmpty, msgEmpty) = emptyManifest is null
                ? (false, "列表里没有空清单备份") : svc.RestoreSaveBackup(game, emptyManifest, saveDir);
            Check("存档还原：空 Entries 清单标注不完整并拒绝恢复",
                emptyManifest is not null && emptyManifest.Name.Contains("不完整") && !okEmpty && Snap() == stateEmpty,
                msgEmpty);

            // ── 清单路径越界：拒绝整个恢复，不能写到目标之外或部分覆盖 ──
            var badPathDir = Path.Combine(backupRoot, "bad-path");
            Directory.CreateDirectory(badPathDir);
            foreach (var f in Directory.EnumerateFiles(info.Path))
                File.Copy(f, Path.Combine(badPathDir, Path.GetFileName(f)), true);
            var badPathManifest = JsonSerializer.Deserialize<SaveBackupInfo>(
                File.ReadAllText(Path.Combine(badPathDir, "backup.json")),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            badPathManifest.Entries[0].Path = "../evil.txt";
            File.WriteAllText(Path.Combine(badPathDir, "backup.json"), JsonSerializer.Serialize(badPathManifest), new UTF8Encoding(false));
            var stateBadPath = Snap();
            var evil = Path.Combine(saveDir, "..", "evil.txt");
            try { if (File.Exists(evil)) File.Delete(evil); } catch { }
            var badPathInfo = new SaveBackupInfo { GameId = game.Id, Name = "bad-path", Path = badPathDir, Entries = badPathManifest.Entries };
            var (okTrav, msgTrav) = svc.RestoreSaveBackup(game, badPathInfo, saveDir);
            Check("存档还原：清单路径越界（../）拒绝且不写目标外文件",
                !okTrav && Snap() == stateBadPath && !File.Exists(evil) && msgTrav.Contains("越界"), msgTrav);
            // 绝对路径/带盘符条目同样拒绝
            badPathManifest.Entries[0].Path = Path.Combine(root, "abs-evil.txt");
            File.WriteAllText(Path.Combine(badPathDir, "backup.json"), JsonSerializer.Serialize(badPathManifest), new UTF8Encoding(false));
            var (okAbs, msgAbs) = svc.RestoreSaveBackup(game, badPathInfo, saveDir);
            Check("存档还原：清单绝对路径拒绝还原",
                !okAbs && Snap() == stateBadPath && !File.Exists(Path.Combine(root, "abs-evil.txt")), msgAbs);

            // 传入的 Entries 被篡改无效：恢复必须以磁盘 backup.json 为准（这里 info2 的磁盘清单仍缺 file2）。
            var forgedInfo = new SaveBackupInfo { GameId = game.Id, Name = "forged", Path = info2.Path, Entries = info.Entries };
            var (okForged, msgForged) = svc.RestoreSaveBackup(game, forgedInfo, saveDir);
            Check("存档还原：不信任调用方传入的 Entries（以磁盘清单为准，缺文件仍拒绝）",
                !okForged && Snap() == state2, msgForged);

            // 非本游戏存档备份根下的目录：拒绝
            var outsideDir = Path.Combine(root, "outside-save-backup");
            Directory.CreateDirectory(outsideDir);
            foreach (var f in Directory.EnumerateFiles(info.Path))
                File.Copy(f, Path.Combine(outsideDir, Path.GetFileName(f)), true);
            var outsideInfo = new SaveBackupInfo { GameId = game.Id, Name = "outside", Path = outsideDir, Entries = info.Entries };
            var (okOutside, msgOutside) = svc.RestoreSaveBackup(game, outsideInfo, saveDir);
            Check("存档还原：备份目录不在存档备份根下时拒绝",
                !okOutside && Snap() == state2, msgOutside);

            // ── 恢复前当前状态备份：A → 改成 B → 恢复前备份 B → 恢复 A → 仍可用 B 恢复回去 ──
            File.WriteAllText(f1, "STATE-A-1", new UTF8Encoding(false));
            File.WriteAllText(f2, "STATE-A-2", new UTF8Encoding(false));
            var infoA = svc.CreateSaveBackup(game, saveDir, "状态A");
            File.WriteAllText(f1, "STATE-B-1", new UTF8Encoding(false));
            File.WriteAllText(f2, "STATE-B-2", new UTF8Encoding(false));
            var infoB = svc.CreateSaveBackup(game, saveDir, "恢复前状态B");
            var (okRestoreA, msgRestoreA) = svc.RestoreSaveBackup(game, infoA!, saveDir);
            var listedB = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == infoB!.Path);
            Check("存档还原：恢复 A 后回到状态 A，且恢复前创建的 B 备份保留在列表中",
                infoA is not null && infoB is not null && okRestoreA &&
                File.ReadAllText(f1) == "STATE-A-1" && File.ReadAllText(f2) == "STATE-A-2" &&
                listedB is not null && listedB.Name == "恢复前状态B" && listedB.Entries.Count == 2,
                msgRestoreA);
            Check("存档还原：状态 A 的文件哈希与 A 清单一致",
                infoA!.Entries.All(e => Sha(Path.Combine(saveDir, e.Path)) == e.Sha256),
                string.Join("; ", infoA.Entries.Select(e => e.Path + "=" + Sha(Path.Combine(saveDir, e.Path))[..12])));
            var (okRestoreB, msgRestoreB) = svc.RestoreSaveBackup(game, listedB!, saveDir);
            Check("存档还原：可用恢复前状态备份 B 回到 B",
                okRestoreB && File.ReadAllText(f1) == "STATE-B-1" && File.ReadAllText(f2) == "STATE-B-2" &&
                infoB!.Entries.All(e => Sha(Path.Combine(saveDir, e.Path)) == e.Sha256), msgRestoreB);

            // ── 旧格式兼容（1.85.28 之前）：备份目录根直接存存档文件/子目录，没有 backup.json、没有原始 SHA ──
            var legacyDir = Path.Combine(backupRoot, "20200101-000000-legacy");
            Directory.CreateDirectory(Path.Combine(legacyDir, "nested", "deep"));
            File.WriteAllText(Path.Combine(legacyDir, "file1.rpgsave"), "LEGACY-1", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(legacyDir, "file2.rpgsave"), "LEGACY-2", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(legacyDir, "nested", "deep", "slot.dat"), "LEGACY-NESTED", new UTF8Encoding(false));
            var legacyBefore = Directory.EnumerateFiles(legacyDir, "*", SearchOption.AllDirectories)
                .ToDictionary(p => p, Sha, StringComparer.OrdinalIgnoreCase);
            File.WriteAllText(f1, "CURRENT-1-BEFORE-LEGACY", new UTF8Encoding(false));
            File.WriteAllText(f2, "CURRENT-2-BEFORE-LEGACY", new UTF8Encoding(false));
            File.WriteAllText(extra, "CURRENT-EXTRA-KEEP", new UTF8Encoding(false));
            var legacy = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == legacyDir);
            Check("存档兼容：无 backup.json 的旧格式备份被列为“旧格式备份”而非不完整",
                legacy is not null && legacy.Name.Contains("旧格式备份") && !legacy.Name.Contains("不完整") &&
                !File.Exists(Path.Combine(legacyDir, "backup.json")),
                legacy?.Name ?? "缺失");
            var (okLegacy, msgLegacy) = legacy is null ? (false, "列表里没有旧备份") : svc.RestoreSaveBackup(game, legacy, saveDir);
            Check("存档兼容：旧格式备份可恢复，根文件与子目录结果正确且当前额外存档保留",
                okLegacy && File.ReadAllText(f1) == "LEGACY-1" && File.ReadAllText(f2) == "LEGACY-2" &&
                File.ReadAllText(Path.Combine(saveDir, "nested", "deep", "slot.dat")) == "LEGACY-NESTED" &&
                File.ReadAllText(extra) == "CURRENT-EXTRA-KEEP" && msgLegacy.Contains("不会被删除"),
                msgLegacy);
            var legacyAfter = Directory.EnumerateFiles(legacyDir, "*", SearchOption.AllDirectories)
                .ToDictionary(p => p, Sha, StringComparer.OrdinalIgnoreCase);
            Check("存档兼容：旧格式还原后源备份文件完整保留、不生成清单，提示不含原始 SHA",
                legacyBefore.Count == legacyAfter.Count &&
                legacyBefore.All(kv => legacyAfter.TryGetValue(kv.Key, out var sha) && sha == kv.Value) &&
                !File.Exists(Path.Combine(legacyDir, "backup.json")) && msgLegacy.Contains("原始 SHA-256"),
                $"源文件 {legacyBefore.Count}→{legacyAfter.Count}；{msgLegacy}");
            var stateLegacyDone = Snap();

            // 旧格式 info.Path 带 ../ 指向备份根外（即使外部目录也是无清单旧布局）：拒绝且不写目标。
            var outsideLegacyDir = Path.Combine(root, "outside-legacy-backup");
            Directory.CreateDirectory(outsideLegacyDir);
            File.WriteAllText(Path.Combine(outsideLegacyDir, "file1.rpgsave"), "OUTSIDE-LEGACY", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outsideLegacyDir, "outside-only.dat"), "OUTSIDE-ONLY", new UTF8Encoding(false));
            var traversalLegacyInfo = new SaveBackupInfo
            {
                GameId = game.Id, Name = "traversal-legacy", Entries = new(),
                Path = Path.Combine(backupRoot, "..", "..", Path.GetFileName(root), "outside-legacy-backup")
            };
            var (okLegacyTrav, msgLegacyTrav) = svc.RestoreSaveBackup(game, traversalLegacyInfo, saveDir);
            Check("存档兼容：旧格式通过 ../ 指向备份根外时拒绝且不写目标",
                !okLegacyTrav && Snap() == stateLegacyDone && !File.Exists(Path.Combine(saveDir, "outside-only.dat")) &&
                msgLegacyTrav.Contains("不在该游戏"),
                msgLegacyTrav);

            // 真正的 backup.json 存在但损坏：必须留在新格式严格分支，不能回退旧格式，也不能动目标。
            var corruptDir = Path.Combine(backupRoot, "corrupt-new-manifest");
            Directory.CreateDirectory(corruptDir);
            File.WriteAllText(Path.Combine(corruptDir, "file1.rpgsave"), "CORRUPT-NEW", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(corruptDir, "backup.json"), "{ 这不是合法 JSON", new UTF8Encoding(false));
            var corruptListed = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == corruptDir);
            var (okCorrupt, msgCorrupt) = corruptListed is null
                ? (false, "列表里没有损坏清单备份") : svc.RestoreSaveBackup(game, corruptListed, saveDir);
            Check("存档兼容：backup.json 存在但损坏仍标不完整并拒绝，不回退旧格式",
                corruptListed is not null && corruptListed.Name.Contains("不完整") && !corruptListed.Name.Contains("旧格式备份") &&
                !okCorrupt && Snap() == stateLegacyDone && msgCorrupt.Contains("损坏"),
                $"{corruptListed?.Name ?? "未列出"} | {msgCorrupt}");

            // 无清单空目录（有文件才算旧备份；只有空子目录仍视为空）：拒绝且不改目标。
            var emptyLegacyDir = Path.Combine(backupRoot, "legacy-empty-dir");
            Directory.CreateDirectory(Path.Combine(emptyLegacyDir, "empty-sub"));
            var listedEmptyLegacy = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == emptyLegacyDir);
            var (okEmptyLegacy, msgEmptyLegacy) = listedEmptyLegacy is null
                ? (false, "列表里没有空旧备份") : svc.RestoreSaveBackup(game, listedEmptyLegacy, saveDir);
            Check("存档兼容：无清单空目录标不完整并拒绝恢复，目标不变",
                listedEmptyLegacy is not null && listedEmptyLegacy.Name.Contains("不完整") && !okEmptyLegacy &&
                Snap() == stateLegacyDone && msgEmptyLegacy.Contains("空目录"),
                $"{listedEmptyLegacy?.Name ?? "未列出"} | {msgEmptyLegacy}");

            // 旧格式目录里含联接点（重解析点）：不能沿链接读取/恢复，整份拒绝且外部文件不动。
            var reparseLegacyDir = Path.Combine(backupRoot, "legacy-reparse");
            Directory.CreateDirectory(reparseLegacyDir);
            File.WriteAllText(Path.Combine(reparseLegacyDir, "file1.rpgsave"), "REPARSE-LEGIT", new UTF8Encoding(false));
            var junctionTarget = Path.Combine(root, "junction-target");
            Directory.CreateDirectory(junctionTarget);
            File.WriteAllText(Path.Combine(junctionTarget, "escaped.dat"), "OUTSIDE-VIA-JUNCTION", new UTF8Encoding(false));
            var junctionPath = Path.Combine(reparseLegacyDir, "linked-outside");
            var junctionMade = false;
            string junctionDetail = "";
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe",
                    $"/d /c mklink /J \"{junctionPath}\" \"{junctionTarget}\"")
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                using var proc = System.Diagnostics.Process.Start(psi)!;
                var stdout = proc.StandardOutput.ReadToEnd();
                var stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                junctionMade = proc.ExitCode == 0 && Directory.Exists(junctionPath) &&
                    (File.GetAttributes(junctionPath) & FileAttributes.ReparsePoint) != 0;
                junctionDetail = $"exit={proc.ExitCode} {stdout} {stderr}".Trim();
            }
            catch (Exception ex) { junctionDetail = ex.GetType().Name + ": " + ex.Message; }
            try
            {
                var listedReparse = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == reparseLegacyDir);
                var (okReparseLegacy, msgReparseLegacy) = listedReparse is null
                    ? (false, "列表里没有含联接点旧备份") : svc.RestoreSaveBackup(game, listedReparse, saveDir);
                Check("存档兼容：旧格式含联接点/重解析点时标不完整并拒绝，目标与外部文件不变",
                    junctionMade && listedReparse is not null && listedReparse.Name.Contains("不完整") &&
                    !listedReparse.Name.Contains("（旧格式备份）") && !okReparseLegacy && Snap() == stateLegacyDone &&
                    !File.Exists(Path.Combine(saveDir, "escaped.dat")) &&
                    File.ReadAllText(Path.Combine(junctionTarget, "escaped.dat")) == "OUTSIDE-VIA-JUNCTION" &&
                    msgReparseLegacy.Contains("重解析点"),
                    $"联接点={junctionMade}（{junctionDetail}）| {listedReparse?.Name ?? "未列出"} | {msgReparseLegacy}");
            }
            finally
            {
                // 只删除联接点本身；即使删除失败也绝不对目标目录递归删除。
                try { if (junctionMade) Directory.Delete(junctionPath, false); } catch { }
            }

            // 旧格式一个文件读取失败：整份在预检/暂存阶段中止，当前存档（含另一个可读文件）都不能被部分覆盖。
            var lockedLegacyDir = Path.Combine(backupRoot, "legacy-read-failure");
            Directory.CreateDirectory(lockedLegacyDir);
            File.WriteAllText(Path.Combine(lockedLegacyDir, "file1.rpgsave"), "LOCK-LEG-1", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(lockedLegacyDir, "file2.rpgsave"), "LOCK-LEG-2", new UTF8Encoding(false));
            var listedLockedLegacy = svc.ListSaveBackups(game.Id).FirstOrDefault(x => x.Path == lockedLegacyDir);
            bool okLockedLegacy;
            string msgLockedLegacy;
            using (var hold = new FileStream(Path.Combine(lockedLegacyDir, "file2.rpgsave"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                (okLockedLegacy, msgLockedLegacy) = listedLockedLegacy is null
                    ? (false, "列表里没有读取失败旧备份") : svc.RestoreSaveBackup(game, listedLockedLegacy, saveDir);
            }
            Check("存档兼容：旧格式任一文件读取失败时整体中止、当前存档不变",
                !okLockedLegacy && Snap() == stateLegacyDone && msgLockedLegacy.Contains("读取") &&
                msgLockedLegacy.Contains("未改动任何目标文件"),
                msgLockedLegacy);
        }
        catch (Exception ex)
        {
            Check("存档备份：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
            try { Directory.Delete(Path.Combine(AppPaths.SaveBackupsDir, game.Id), true); } catch { }
        }
    }
}
