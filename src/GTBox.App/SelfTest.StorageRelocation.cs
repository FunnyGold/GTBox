using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>R106 Phase2B：存储位置（游戏目录/旧 AppData/关闭）路径、隔离、回退与迁移。</summary>
    private static void TestStorageRelocation()
    {
        var stamp = "selftest-storage-" + Environment.ProcessId + "-" + DateTime.UtcNow.Ticks;
        var baseDir = Path.Combine(Path.GetTempPath(), stamp);
        var rootA = Path.Combine(baseDir, "gameA");
        var rootB = Path.Combine(baseDir, "gameB");
        var rootOff = Path.Combine(baseDir, "gameOff");
        var rootMigrate = Path.Combine(baseDir, "gameMigrate");
        var rootEmpty = Path.Combine(baseDir, "gameEmpty");
        var rootReadOnly = Path.Combine(baseDir, "gameReadOnly");
        var idA = stamp + "-A";
        var idB = stamp + "-B";
        var idOff = stamp + "-OFF";
        var idReadOnly = stamp + "-RO";
        var idMigrate = stamp + "-MIG";
        var utf8 = new UTF8Encoding(false);

        var original = SettingsStore.Load();
        var prevCacheMode = original.CacheStorageMode;
        var prevTmMode = original.TmStorageMode;
        var prevBackupMode = original.BackupStorageMode;
        var prevActive = GameStorage.ActiveGame;
        var legacyCacheFile = AppPaths.CacheFile;
        var legacyTmFile = Path.Combine(AppPaths.DataDir, TranslationMemoryStore.FileName);
        var oldCacheBytes = File.Exists(legacyCacheFile) ? File.ReadAllBytes(legacyCacheFile) : null;
        var oldTmBytes = File.Exists(legacyTmFile) ? File.ReadAllBytes(legacyTmFile) : null;

        try
        {
            foreach (var d in new[] { rootA, rootB, rootOff, rootMigrate, rootEmpty, rootReadOnly }) Directory.CreateDirectory(d);

            // 旧 settings 缺字段：默认随游戏
            var legacySettings = JsonSerializer.Deserialize<AppSettings>("{\"Version\":1}")!;
            Check("存储位置：旧 settings 缺省为 game",
                legacySettings.CacheStorageMode == GameStorage.ModeGame &&
                legacySettings.TmStorageMode == GameStorage.ModeGame &&
                legacySettings.BackupStorageMode == GameStorage.ModeGame &&
                GameStorage.NormalizeMode("OFF") == GameStorage.ModeOff &&
                GameStorage.NormalizeMode("bogus") == GameStorage.ModeGame, "");

            // 默认 game 布局
            original.CacheStorageMode = GameStorage.ModeGame;
            original.TmStorageMode = GameStorage.ModeGame;
            original.BackupStorageMode = GameStorage.ModeGame;
            SettingsStore.Save(original);
            GameStorage.SetActiveGame(idA, rootA);
            var cacheAFile = Path.Combine(rootA, ".gtbox", "cache", "translation-cache.json");
            var tmAFile = Path.Combine(rootA, ".gtbox", "tm", "translation-memory.json");
            var patchRootA = Path.Combine(rootA, ".gtbox", "patch-backups");
            Check("存储位置：game 路径落在 <root>\\.gtbox",
                GameStorage.ResolveCacheFile() == cacheAFile &&
                GameStorage.ResolveMemoryFile() == tmAFile &&
                GameStorage.ResolveGameBackupsDir(idA) == Path.Combine(patchRootA, idA) &&
                new TranslationCache().FilePath == cacheAFile &&
                TranslationMemoryStore.Shared.FilePath == tmAFile, cacheAFile);

            var cacheA = new TranslationCache();
            cacheA.Load();
            cacheA.Set("storage-key-a", "译文A");
            cacheA.Save(force: true);
            Check("存储位置：缓存 Save 写入游戏目录",
                File.Exists(cacheAFile) && File.ReadAllText(cacheAFile, Encoding.UTF8).Contains("storage-key-a", StringComparison.Ordinal),
                cacheAFile);

            var tmStore = TranslationMemoryStore.Shared;
            var entryA = new TranslationMemoryEntry
            {
                Original = "storage-orig-a", Translated = "存储译文A", SourceLang = "ja", TargetLang = "zh-CN",
                GameId = idA, GameTitle = "A", Engine = "generic", CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
            var mergeA = tmStore.Merge(new[] { entryA });
            var hitA1 = tmStore.TryLookup(idA, "ja", "zh-CN", "storage-orig-a", out _);
            var hitsAfterA = tmStore.HitCount;
            Check("存储位置：TM Merge 立即写当前游戏路径并可查",
                mergeA.Added == 1 && hitA1 && File.Exists(tmAFile) && tmStore.Count == 1, tmAFile);

            // 切到 B：同实例缓存/TM 不串写 A
            GameStorage.SetActiveGame(idB, rootB);
            var cacheBFile = Path.Combine(rootB, ".gtbox", "cache", "translation-cache.json");
            var tmBFile = Path.Combine(rootB, ".gtbox", "tm", "translation-memory.json");
            var aVisibleInB = cacheA.TryGet("storage-key-a", out _);
            cacheA.Set("storage-key-b", "译文B");
            cacheA.Save(force: true);
            var tmNoLeak = !tmStore.TryLookup(idA, "ja", "zh-CN", "storage-orig-a", out _);
            Check("存储位置：切换游戏后缓存路径隔离",
                !aVisibleInB && File.Exists(cacheBFile) &&
                !File.ReadAllText(cacheAFile, Encoding.UTF8).Contains("storage-key-b", StringComparison.Ordinal) &&
                File.Exists(tmAFile) && !File.Exists(tmBFile) && tmNoLeak, cacheBFile);

            // 切回 A：按路径重新载入 A 的缓存/TM，命中累计保留
            GameStorage.SetActiveGame(idA, rootA);
            var cacheA2 = new TranslationCache();
            cacheA2.Load();
            var hitCacheA = cacheA2.TryGet("storage-key-a", out var valueA) && valueA == "译文A" &&
                            !cacheA2.TryGet("storage-key-b", out _);
            var hitTmAgain = tmStore.TryLookup(idA, "ja", "zh-CN", "storage-orig-a", out _);
            Check("存储位置：切回游戏重载原库且不串写",
                hitCacheA && hitTmAgain && tmStore.HitCount == hitsAfterA + 1, $"hitCount={tmStore.HitCount}");

            // 回写备份落游戏目录 + 锁位置一致
            var gameA = new GameEntry
            {
                Id = idA, Title = "存储测试A", EngineId = "generic", RootDir = rootA,
                ExePath = Path.Combine(rootA, "a.txt")
            };
            File.WriteAllText(gameA.ExePath, "v1", utf8);
            var svc = new BackupService { KeepCount = 0 };
            var bm1 = svc.Create(gameA, new[] { "a.txt" }, "manual", "storage selftest");
            var backupManifest = Path.Combine(patchRootA, idA, bm1.Id, "manifest.json");
            Check("存储位置：备份落 <root>\\.gtbox\\patch-backups 且锁同根",
                bm1.Id.Length > 0 && File.Exists(backupManifest) &&
                File.Exists(Path.Combine(patchRootA, ".backup.lock")) &&
                svc.List(idA).Any(m => m.Id == bm1.Id), backupManifest);

            // appdata 旧路径
            original.CacheStorageMode = GameStorage.ModeAppData;
            original.TmStorageMode = GameStorage.ModeAppData;
            original.BackupStorageMode = GameStorage.ModeAppData;
            SettingsStore.Save(original);
            Check("存储位置：appdata 沿用旧路径",
                GameStorage.ResolveCacheFile() == AppPaths.CacheFile &&
                GameStorage.ResolveMemoryFile() == Path.Combine(AppPaths.DataDir, TranslationMemoryStore.FileName) &&
                GameStorage.ResolveGameBackupsDir("fake-appdata-game") == Path.Combine(AppPaths.BackupsDir, "fake-appdata-game") &&
                new TranslationCache().FilePath == AppPaths.CacheFile, AppPaths.CacheFile);

            // off：不落盘、不崩、无新杂目录
            original.CacheStorageMode = GameStorage.ModeOff;
            original.TmStorageMode = GameStorage.ModeOff;
            original.BackupStorageMode = GameStorage.ModeOff;
            SettingsStore.Save(original);
            GameStorage.SetActiveGame(idOff, rootOff);
            var cacheOff = new TranslationCache();
            cacheOff.Load();
            cacheOff.Set("off-key", "仅内存");
            cacheOff.Save(force: true);
            var offMemoryHit = cacheOff.TryGet("off-key", out var offValue) && offValue == "仅内存";
            cacheOff.Clear();
            var offCleared = !cacheOff.TryGet("off-key", out _);
            var tmOff = TranslationMemoryStore.Shared;
            var tmOffMerge = tmOff.Merge(new[] { entryA });
            tmOff.Enabled = true;
            var tmOffClosed = !tmOff.Enabled && tmOff.Count == 0 && !tmOff.TryLookup(idA, "ja", "zh-CN", "storage-orig-a", out _);
            tmOff.Clear();
            var offGame = new GameEntry
            {
                Id = idOff, Title = "存储关闭测试", EngineId = "generic", RootDir = rootOff,
                ExePath = Path.Combine(rootOff, "off.txt")
            };
            File.WriteAllText(offGame.ExePath, "off", utf8);
            var svcOff = new BackupService { KeepCount = 0 };
            var bmOff = svcOff.Create(offGame, new[] { "off.txt" }, "manual", "off");
            var offBackupSafe = bmOff.Id.Length == 0 && svcOff.List(idOff).Count == 0 &&
                                !svcOff.Restore(offGame, "none", null).ok && bmOff.GameId == idOff;
            Check("存储位置：off 不读写磁盘且安全返回",
                GameStorage.ResolveCacheFile() is null && GameStorage.ResolveMemoryFile() is null &&
                GameStorage.ResolveGameBackupsDir(idOff) is null && offMemoryHit && offCleared &&
                tmOffMerge.TotalChanged == 0 && tmOffClosed && offBackupSafe &&
                !Directory.Exists(Path.Combine(rootOff, ".gtbox")),
                $"offMemoryHit={offMemoryHit} offCleared={offCleared} backupSafe={offBackupSafe}");

            // 无活动游戏 / 根不可写 → 回退旧 AppData，不崩
            original.CacheStorageMode = GameStorage.ModeGame;
            original.TmStorageMode = GameStorage.ModeGame;
            original.BackupStorageMode = GameStorage.ModeGame;
            SettingsStore.Save(original);
            GameStorage.SetActiveGame(null, null);
            var noActiveOk = GameStorage.ResolveCacheFile() == AppPaths.CacheFile &&
                             GameStorage.ResolveMemoryFile() == Path.Combine(AppPaths.DataDir, TranslationMemoryStore.FileName) &&
                             GameStorage.ResolveGameBackupsDir("fake-noactive-game") == Path.Combine(AppPaths.BackupsDir, "fake-noactive-game");
            // 用同名普通文件占住 .gtbox 目录，确定性模拟游戏根不可写
            File.WriteAllText(Path.Combine(rootReadOnly, ".gtbox"), "blocker", utf8);
            GameStorage.SetActiveGame(idReadOnly, rootReadOnly);
            var readOnlyOk = false;
            try
            {
                readOnlyOk = GameStorage.ResolveCacheFile() == AppPaths.CacheFile &&
                             GameStorage.ResolveMemoryFile() == Path.Combine(AppPaths.DataDir, TranslationMemoryStore.FileName) &&
                             GameStorage.ResolveGameBackupsDir(idReadOnly) == Path.Combine(AppPaths.BackupsDir, idReadOnly);
                new TranslationCache().Load();
                _ = TranslationMemoryStore.Shared.Count;
                readOnlyOk &= new BackupService { KeepCount = 0 }.List(idReadOnly).Count == 0;
            }
            catch (Exception ex) { readOnlyOk = false; Log.Warn("存储位置自测：只读回退抛异常：" + ex.Message); }
            Check("存储位置：无活动游戏/根不可写回退旧目录不崩", noActiveOk && readOnlyOk, $"noActive={noActiveOk} readOnly={readOnlyOk}");

            // 显式迁移：只在显式调用时复制；旧文件保留、目标已存在不覆盖
            var legacyKey = TranslationCache.Key("echo", "ja", "zh-CN", "", "storage-migrate");
            var legacyCacheJson = JsonSerializer.Serialize(new Dictionary<string, string> { [legacyKey] = "迁移缓存译文" });
            File.WriteAllText(legacyCacheFile, legacyCacheJson, utf8);
            var ownEntry = new TranslationMemoryEntry
            {
                Original = "mig-orig-own", Translated = "迁移本游戏", SourceLang = "ja", TargetLang = "zh-CN",
                GameId = idMigrate, CreatedAt = 100
            };
            var globalEntry = new TranslationMemoryEntry
            {
                Original = "mig-orig-global", Translated = "迁移全局", SourceLang = "ja", TargetLang = "zh-CN",
                GameId = "", CreatedAt = 101
            };
            var otherEntry = new TranslationMemoryEntry
            {
                Original = "mig-orig-other", Translated = "别的游戏", SourceLang = "ja", TargetLang = "zh-CN",
                GameId = "someone-else", CreatedAt = 102
            };
            var legacyTmJson = JsonSerializer.Serialize(new
            {
                Version = TranslationMemoryStore.StoreVersion, Enabled = true, UpdatedAt = 103L,
                Entries = new[] { ownEntry, globalEntry, otherEntry }
            });
            File.WriteAllText(legacyTmFile, legacyTmJson, utf8);
            var mig = GameStorage.MigrateLegacyStorageForGame(idMigrate, rootMigrate);
            var migCache = Path.Combine(rootMigrate, ".gtbox", "cache", "translation-cache.json");
            var migTm = Path.Combine(rootMigrate, ".gtbox", "tm", "translation-memory.json");
            var migTmText = File.Exists(migTm) ? File.ReadAllText(migTm, Encoding.UTF8) : "";
            using (var migDoc = File.Exists(migTm) ? JsonDocument.Parse(migTmText) : null)
            {
                var count = migDoc?.RootElement.GetProperty("Entries").GetArrayLength() ?? -1;
                var okCopy = mig.Ok && mig.CacheFilesCopied == 1 && mig.TmEntriesCopied == 2 && mig.TmEntriesSkipped == 1 &&
                             File.Exists(migCache) && File.ReadAllText(migCache, Encoding.UTF8) == legacyCacheJson &&
                             File.Exists(legacyCacheFile) && File.ReadAllText(legacyCacheFile, Encoding.UTF8) == legacyCacheJson &&
                             File.Exists(legacyTmFile) && File.ReadAllText(legacyTmFile, Encoding.UTF8) == legacyTmJson &&
                             count == 2 && migTmText.Contains("mig-orig-own", StringComparison.Ordinal) &&
                             migTmText.Contains("mig-orig-global", StringComparison.Ordinal) &&
                             !migTmText.Contains("mig-orig-other", StringComparison.Ordinal);
                Check("存储位置：迁移复制缓存/TM(本游戏+全局)且不删旧文件", okCopy,
                    $"ok={mig.Ok} cache={mig.CacheFilesCopied} tm={mig.TmEntriesCopied} skip={mig.TmEntriesSkipped} entries={count} {mig.Error}");
            }
            var migAgain = GameStorage.MigrateLegacyStorageForGame(idMigrate, rootMigrate);
            Check("存储位置：迁移目标已存在不覆盖不合并",
                migAgain.Ok && migAgain.CacheFilesCopied == 0 && migAgain.TmEntriesCopied == 0 &&
                File.ReadAllText(migCache, Encoding.UTF8) == legacyCacheJson,
                $"cacheCopied={migAgain.CacheFilesCopied} tmCopied={migAgain.TmEntriesCopied} err={migAgain.Error}");

            // 无旧数据时不创建 .gtbox
            File.Delete(legacyCacheFile);
            File.Delete(legacyTmFile);
            var migEmpty = GameStorage.MigrateLegacyStorageForGame("empty-migrate", rootEmpty);
            Check("存储位置：无旧数据迁移不创建文件",
                migEmpty.Ok && migEmpty.CacheFilesCopied == 0 && migEmpty.TmEntriesCopied == 0 &&
                !Directory.Exists(Path.Combine(rootEmpty, ".gtbox")), string.Join(";", migEmpty.Messages));
        }
        catch (Exception ex)
        {
            _fail++;
            Report.AppendLine("[异常] 存储位置自测：" + ex);
        }
        finally
        {
            try
            {
                original.CacheStorageMode = prevCacheMode;
                original.TmStorageMode = prevTmMode;
                original.BackupStorageMode = prevBackupMode;
                SettingsStore.Save(original);
            }
            catch (Exception ex) { Log.Warn("存储位置自测：恢复设置失败：" + ex.Message); }
            try
            {
                if (prevActive.GameId is not null && prevActive.RootDir is not null)
                    GameStorage.SetActiveGame(prevActive.GameId, prevActive.RootDir);
                else GameStorage.ClearActiveGame();
            }
            catch { }
            try
            {
                if (oldCacheBytes is not null) File.WriteAllBytes(legacyCacheFile, oldCacheBytes);
                else if (File.Exists(legacyCacheFile)) File.Delete(legacyCacheFile);
                if (oldTmBytes is not null) File.WriteAllBytes(legacyTmFile, oldTmBytes);
                else if (File.Exists(legacyTmFile)) File.Delete(legacyTmFile);
            }
            catch (Exception ex) { Log.Warn("存储位置自测：恢复旧缓存/TM失败：" + ex.Message); }
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, true); } catch { }
        }
    }
}
