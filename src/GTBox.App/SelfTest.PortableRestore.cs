using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>便携还原包：本机备份 → 导出 zip → 模拟"换了台电脑"（新目录、没有备份）→ 复原。</summary>
    private static void TestPortableRestoreKit()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-portable");
        var gameId = "selftest-portable-kit";
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var gameDir = Path.Combine(root, "game");
            Directory.CreateDirectory(Path.Combine(gameDir, "data"));
            var fileA = Path.Combine(gameDir, "data", "Map001.json");
            var fileB = Path.Combine(gameDir, "data", "System.json");
            File.WriteAllText(fileA, """{"text":"魔王が現れた"}""", new System.Text.UTF8Encoding(false));
            File.WriteAllText(fileB, """{"title":"ゲーム"}""", new System.Text.UTF8Encoding(false));
            var originalA = File.ReadAllBytes(fileA);
            var originalB = File.ReadAllBytes(fileB);

            var game = new GameEntry
            {
                Id = gameId, Title = "便携测试", EngineId = "mv", EngineName = "RPG Maker MV",
                ExePath = Path.Combine(gameDir, "Game.exe"), RootDir = gameDir
            };

            // 1) 回写前备份
            var backup = new BackupService().Create(game, new[] { "data/Map001.json", "data/System.json" },
                "patch", "测试");
            Check("还原包：备份能建出来", backup.Files.Count == 2, $"备份 {backup.Files.Count} 个文件");

            // 2) 导出 zip
            var zip = Path.Combine(root, "还原包.zip");
            var exported = PortableRestoreKit.Export(game, backup, zip);
            Check("还原包：能导出 zip", exported == 2 && File.Exists(zip),
                $"{exported} 个文件，{new FileInfo(zip).Length} 字节");

            // Round106 must-fix：默认 game 模式新备份落游戏根 .gtbox\patch-backups，Export 必须同源解析读取成功
            var prevActive = GameStorage.ActiveGame;
            var prevCacheMode = GameStorage.CacheStorageMode; var prevTmMode = GameStorage.TmStorageMode; var prevBackupMode = GameStorage.BackupStorageMode;
            try
            {
                GameStorage.ApplySettings(new GTBox.Core.AppSettings { CacheStorageMode = prevCacheMode, TmStorageMode = prevTmMode, BackupStorageMode = GameStorage.ModeGame });
                GameStorage.SetActiveGame(gameId, gameDir);
                var newBackup = new BackupService().Create(game, new[] { "data/Map001.json", "data/System.json" }, "patch", "默认game新目录");
                var expectedDir = Path.Combine(gameDir, ".gtbox", "patch-backups", gameId, newBackup.Id);
                var zipNew = Path.Combine(root, "还原包game模式.zip");
                var exportedNew = PortableRestoreKit.Export(game, newBackup, zipNew);
                Check("还原包：默认game模式新备份落<root>\\.gtbox\\patch-backups→PortableRestoreKit.Export同源解析成功导出",
                    !string.IsNullOrWhiteSpace(newBackup.Id) && Directory.Exists(expectedDir) && exportedNew == 2 && File.Exists(zipNew) && new FileInfo(zipNew).Length > 100,
                    $"id={newBackup.Id} dir={expectedDir} exported={exportedNew}");
            }
            finally
            {
                GameStorage.ApplySettings(new GTBox.Core.AppSettings { CacheStorageMode = prevCacheMode, TmStorageMode = prevTmMode, BackupStorageMode = prevBackupMode });
                if (prevActive.GameId is not null && prevActive.RootDir is not null) GameStorage.SetActiveGame(prevActive.GameId, prevActive.RootDir);
                else GameStorage.ClearActiveGame();
            }

            // 3) 模拟换电脑：把游戏目录拷到新位置、改坏文件、删掉本机备份
            File.WriteAllText(fileA, """{"text":"【已经汉化过的版本】"}""", new System.Text.UTF8Encoding(false));
            var newDir = Path.Combine(root, "另一台电脑", "game");
            Directory.CreateDirectory(Path.Combine(newDir, "data"));
            File.Copy(fileA, Path.Combine(newDir, "data", "Map001.json"), true);
            File.Copy(fileB, Path.Combine(newDir, "data", "System.json"), true);
            var backupDir = Path.Combine(AppPaths.BackupsDir, gameId);
            if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true);

            // 4) 用 zip 复原到"另一台电脑"的游戏目录
            var newGame = new GameEntry
            {
                Id = gameId, Title = "便携测试", EngineId = "mv", EngineName = "RPG Maker MV",
                ExePath = Path.Combine(newDir, "Game.exe"), RootDir = newDir
            };
            var (count, info, _) = PortableRestoreKit.Import(zip, newGame);
            var restoredA = File.ReadAllBytes(Path.Combine(newDir, "data", "Map001.json"));
            var restoredB = File.ReadAllBytes(Path.Combine(newDir, "data", "System.json"));
            Check("还原包：在新目录能恢复全部原文件",
                count == 2 && restoredA.SequenceEqual(originalA) && restoredB.SequenceEqual(originalB),
                $"恢复 {count} 个文件，内容一致={restoredA.SequenceEqual(originalA)}");
            Check("还原包：里面带游戏名与时间", info.GameTitle == "便携测试" && info.CreatedAt > 0,
                $"{info.GameTitle} / {info.Files.Count} 个文件");

            // 5) 不是还原包的 zip 要明确报错
            var junk = Path.Combine(root, "junk.zip");
            File.WriteAllBytes(junk, Array.Empty<byte>());
            using (var z = System.IO.Compression.ZipFile.Open(junk, System.IO.Compression.ZipArchiveMode.Update))
                z.CreateEntry("readme.txt");
            var threw = false;
            try { PortableRestoreKit.Import(junk, newGame); } catch (InvalidDataException) { threw = true; }
            Check("还原包：拿错文件会明确报错", threw, "抛 InvalidDataException");

            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("还原包：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            try
            {
                var dir = Path.Combine(AppPaths.BackupsDir, gameId);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }
    }
}
