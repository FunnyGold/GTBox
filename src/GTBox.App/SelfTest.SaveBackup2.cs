using System.IO;
using System.Security.Cryptography;
using System.Text;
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

        try
        {
            File.WriteAllText(f1, "SAVE-1-original", new UTF8Encoding(false));
            File.WriteAllText(f2, "SAVE-2-original", new UTF8Encoding(false));
            var info = svc.CreateSaveBackup(game, saveDir, "unit");
            Check("存档备份：清单里记了每个文件的 SHA-256",
                info is not null && info.Entries.Count == 2 &&
                info.Entries.All(e => e.Sha256.Length == 64), info?.Entries.Count.ToString() ?? "null");

            // 改存档 + 新增一个"备份之后才产生"的存档
            File.WriteAllText(f1, "SAVE-1-modified", new UTF8Encoding(false));
            File.WriteAllText(f2, "SAVE-2-modified", new UTF8Encoding(false));
            File.WriteAllText(extra, "SAVE-global-new", new UTF8Encoding(false));

            var (ok, msg) = svc.RestoreSaveBackup(game, info!, saveDir);
            Check("存档还原：两个存档回到原样",
                ok && File.ReadAllText(f1) == "SAVE-1-original" && File.ReadAllText(f2) == "SAVE-2-original", msg);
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
