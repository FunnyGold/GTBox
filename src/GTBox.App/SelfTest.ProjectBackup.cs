using System.IO;
using System.Text.Json;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// 项目自动备份（v1.84.59）：每次保存前留一份旧版本、轮转只留 5 份、能恢复到任意一份，
/// 且"恢复"本身也会先备份当前状态（恢复错了也能回去）。
/// </summary>
public static partial class SelfTest
{
    private static void TestProjectBackup()
    {
        var gameId = "selftest-backup-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            var dir = ProjectStore.BackupDirFor(gameId);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);

            TranslationProject Make(string first) => new()
            {
                GameId = gameId, GameTitle = "BackupGame", EngineId = "renpy",
                SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                AllowLegacyOverwrite = true,
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "x", Locator = "1", Original = "A", Translated = first, Kind = "message" }
                }
            };

            // 第一次保存：文件还不存在 → 没有备份（没什么可备份）
            ProjectStore.Save(Make("第一版"));
            Check("项目备份：首次保存不产生备份", ProjectStore.ListBackups(gameId).Count == 0,
                ProjectStore.ListBackups(gameId).Count + " 份");

            // 之后每次保存都留一份旧版
            ProjectStore.Save(Make("第二版"));
            var afterSecond = ProjectStore.ListBackups(gameId);
            Check("项目备份：再次保存会留下一份旧版本", afterSecond.Count == 1, afterSecond.Count + " 份");

            var bakText = File.ReadAllText(afterSecond[0].path);
            Check("项目备份：备份里是**旧**内容（第一版）",
                bakText.Contains("第一版") && !bakText.Contains("第二版"), "含第一版");

            // 轮转：连存 8 次，最多留 KeepBackups 份
            for (var i = 0; i < 8; i++) ProjectStore.Save(Make("第" + (i + 3) + "版"));
            var capped = ProjectStore.ListBackups(gameId);
            Check($"项目备份：轮转只保留 {ProjectStore.KeepBackups} 份",
                capped.Count == ProjectStore.KeepBackups, capped.Count + " 份");

            // 恢复到最新备份：内容应回退到"上一次保存前"
            var beforeRestore = ProjectStore.Load(gameId)!.Segments[0].Translated;
            var (ok, msg, restored) = ProjectStore.RestoreBackup(gameId);
            Check("项目备份：能恢复到最新备份", ok && restored is not null, msg);
            Check("项目备份：恢复后内容确实回退了",
                restored is not null && restored.Segments[0].Translated != beforeRestore,
                $"{beforeRestore} → {restored?.Segments[0].Translated}");

            // 恢复也会先备份现状：备份份数不减、且能再恢复回去
            var afterRestore = ProjectStore.ListBackups(gameId);
            Check("项目备份：恢复前也备份了现状（可回退）",
                afterRestore.Count >= 1 && afterRestore.Count <= ProjectStore.KeepBackups,
                afterRestore.Count + " 份");

            // 恢复不存在的名字 → 明确失败
            var (ok2, msg2, _) = ProjectStore.RestoreBackup(gameId, "不存在的备份.json");
            Check("项目备份：恢复到不存在的备份会明确报错", !ok2 && msg2.Contains("没找到"), msg2);

            // ---- 独立临时 gameId：同毫秒备份命名排序/恢复最新、轮转按数值序号 ----
            var sortId = "selftest-backsort-" + Guid.NewGuid().ToString("N")[..8];
            var rotateId = "selftest-backrot-" + Guid.NewGuid().ToString("N")[..8];
            try
            {
                static string RawProject(string id, string translated, long revision) => JsonSerializer.Serialize(new TranslationProject
                {
                    GameId = id, GameTitle = "BackupSortGame", EngineId = "renpy",
                    SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo", Revision = revision,
                    Segments = new List<Segment>
                    {
                        new() { Id = "1", File = "x", Locator = "1", Original = "A", Translated = translated, Kind = "message" }
                    }
                });

                // 1) 同毫秒（同 stamp）备份：stamp.json / -1 / -2 / -10 必须按数值序号排序，而不是字符串排序
                var sortDir = ProjectStore.BackupDirFor(sortId);
                Directory.CreateDirectory(sortDir);
                var stamp = "20260102-030405-006";
                var sameMtime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddMilliseconds(6);
                var sortNames = new[] { stamp + ".json", stamp + "-1.json", stamp + "-2.json", stamp + "-10.json" };
                var sortTexts = new[] { "排序-基础", "排序-1", "排序-2", "排序-10" };
                for (var i = 0; i < sortNames.Length; i++)
                {
                    var path = Path.Combine(sortDir, sortNames[i]);
                    File.WriteAllText(path, RawProject(sortId, sortTexts[i], i + 1));
                    File.SetLastWriteTimeUtc(path, sameMtime);
                }
                var listed = ProjectStore.ListBackups(sortId);
                var listedNames = listed.Select(x => Path.GetFileName(x.path)).ToList();
                var expectedOrder = new[] { stamp + "-10.json", stamp + "-2.json", stamp + "-1.json", stamp + ".json" };
                var sortOrderOk = listedNames.SequenceEqual(expectedOrder);
                var (sortRestoreOk, sortRestoreMsg, sortRestored) = ProjectStore.RestoreBackup(sortId);
                var sortReloaded = ProjectStore.Load(sortId);
                Check("项目备份排序：同毫秒 stamp/-1/-2/-10 按数值序号新→旧，恢复默认选 -10（最新）",
                    sortOrderOk && sortRestoreOk && sortRestored?.Segments[0].Translated == "排序-10"
                    && sortReloaded?.Segments[0].Translated == "排序-10",
                    $"order={string.Join(",", listedNames)} restore={sortRestoreOk}({sortRestoreMsg}) restored={sortRestored?.Segments[0].Translated} disk={sortReloaded?.Segments[0].Translated}");

                // 2) 轮转：固定旧 stamp 的 6 份 + 新备份后只留 5 份；按数值序号应删除 stamp.json 与 stamp-1.json，保留 -2/-10/-11/-12
                TranslationProject MakeRotate(string translated) => new()
                {
                    GameId = rotateId, GameTitle = "BackupRotateGame", EngineId = "renpy",
                    SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo", AllowLegacyOverwrite = true,
                    Segments = new List<Segment>
                    {
                        new() { Id = "1", File = "x", Locator = "1", Original = "A", Translated = translated, Kind = "message" }
                    }
                };
                ProjectStore.Save(MakeRotate("轮转-当前"));
                var rotateDir = ProjectStore.BackupDirFor(rotateId);
                Directory.CreateDirectory(rotateDir);
                var rotateStamp = "20000101-000000-000";
                var rotateOldNames = new[]
                {
                    rotateStamp + ".json", rotateStamp + "-1.json", rotateStamp + "-2.json",
                    rotateStamp + "-10.json", rotateStamp + "-11.json", rotateStamp + "-12.json"
                };
                for (var i = 0; i < rotateOldNames.Length; i++)
                {
                    var path = Path.Combine(rotateDir, rotateOldNames[i]);
                    File.WriteAllText(path, RawProject(rotateId, "轮转-旧" + i, i + 1));
                    File.SetLastWriteTimeUtc(path, sameMtime);
                }
                ProjectStore.Save(MakeRotate("轮转-下一次"));
                var rotateBackups = ProjectStore.ListBackups(rotateId);
                var rotateNames = rotateBackups.Select(x => Path.GetFileName(x.path)).ToList();
                var rotateKeptOk = rotateNames.Count == ProjectStore.KeepBackups
                    && !rotateNames.Contains(rotateStamp + ".json") && !rotateNames.Contains(rotateStamp + "-1.json")
                    && rotateNames.Contains(rotateStamp + "-2.json") && rotateNames.Contains(rotateStamp + "-10.json")
                    && rotateNames.Contains(rotateStamp + "-11.json") && rotateNames.Contains(rotateStamp + "-12.json");
                var newestPath = rotateBackups.Count > 0 ? rotateBackups[0].path : "";
                var newestText = newestPath.Length > 0 && File.Exists(newestPath) ? File.ReadAllText(newestPath) : "";
                Check("项目备份轮转：同毫秒数值序号下仅删最旧 stamp.json/-1，保留 -2/-10/-11/-12 且新备份为旧内容",
                    rotateKeptOk && !Path.GetFileName(newestPath).StartsWith(rotateStamp) && newestText.Contains("轮转-当前"),
                    $"count={rotateNames.Count} names={string.Join(",", rotateNames)} newest={Path.GetFileName(newestPath)}");
            }
            finally
            {
                foreach (var id in new[] { sortId, rotateId })
                {
                    try
                    {
                        ProjectStore.Delete(id);
                        var d = ProjectStore.BackupDirFor(id);
                        if (Directory.Exists(d)) Directory.Delete(d, true);
                        var conflicts = Path.Combine(GTBox.Core.AppPaths.ProjectsDir, ".conflicts", id);
                        if (Directory.Exists(conflicts)) Directory.Delete(conflicts, true);
                    }
                    catch { }
                }
            }

            // ---- 独立临时 gameId：RestoreBackup 精确名优先 / 唯一前缀正常 / 多候选明确失败且不改盘 ----
            var pickId = "selftest-restorepick-" + Guid.NewGuid().ToString("N")[..8];
            try
            {
                static string PickRaw(string id, string translated, long revision) => JsonSerializer.Serialize(new TranslationProject
                {
                    GameId = id, GameTitle = "RestorePickGame", EngineId = "renpy",
                    SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo", Revision = revision,
                    Segments = new List<Segment>
                    {
                        new() { Id = "1", File = "x", Locator = "1", Original = "A", Translated = translated, Kind = "message" }
                    }
                });
                var pickDir = ProjectStore.BackupDirFor(pickId);
                Directory.CreateDirectory(pickDir);
                var pNames = new[] { "20260304-050607-008.json", "20260304-050607-008-1.json", "20260304-050607-008-2.json", "20260305-060708-009.json" };
                var pTexts = new[] { "恢复-基础", "恢复-1", "恢复-2", "恢复-唯一前缀" };
                for (var i = 0; i < pNames.Length; i++)
                    File.WriteAllText(Path.Combine(pickDir, pNames[i]), PickRaw(pickId, pTexts[i], i + 1));
                var pickPath = ProjectStore.PathFor(pickId);
                File.WriteAllText(pickPath, PickRaw(pickId, "当前版本", 1));
                var pickBytes = File.ReadAllBytes(pickPath);
                var beforePickCount = ProjectStore.ListBackups(pickId).Count;

                var (shortOk, shortMsg, shortProj) = ProjectStore.RestoreBackup(pickId, "2026");
                var shortUnchanged = File.ReadAllBytes(pickPath).SequenceEqual(pickBytes) && ProjectStore.ListBackups(pickId).Count == beforePickCount;
                var (stampOk, stampMsg, stampProj) = ProjectStore.RestoreBackup(pickId, "20260304-050607-008");
                var stampUnchanged = File.ReadAllBytes(pickPath).SequenceEqual(pickBytes) && ProjectStore.ListBackups(pickId).Count == beforePickCount;
                Check("备份恢复歧义：短前缀/同 stamp 前缀命中多份必须明确报错、列出候选、不写盘不新增备份",
                    beforePickCount == 4 && !shortOk && shortProj is null && shortUnchanged && shortMsg.Contains("不唯一")
                    && !stampOk && stampProj is null && stampUnchanged && stampMsg.Contains("不唯一")
                    && shortMsg.Contains("20260304-050607-008-2.json") && stampMsg.Contains("20260304-050607-008-2.json"),
                    $"short={shortOk}:{shortMsg} stamp={stampOk}:{stampMsg}");

                var (exactOk, exactMsg, exactProj) = ProjectStore.RestoreBackup(pickId, "20260304-050607-008.json");
                var exactDisk = ProjectStore.Load(pickId)?.Segments[0].Translated;
                Check("备份恢复精确名：精确文件名优先于同前缀的更新备份（stamp.json 不被 stamp-1/-2 抢走）",
                    exactOk && exactProj?.Segments[0].Translated == "恢复-基础" && exactDisk == "恢复-基础",
                    $"ok={exactOk} msg={exactMsg} disk={exactDisk}");

                var (uniqueOk, uniqueMsg, uniqueProj) = ProjectStore.RestoreBackup(pickId, "20260305");
                var uniqueDisk = ProjectStore.Load(pickId)?.Segments[0].Translated;
                Check("备份恢复唯一前缀：仅命中一份前缀时正常恢复",
                    uniqueOk && uniqueProj?.Segments[0].Translated == "恢复-唯一前缀" && uniqueDisk == "恢复-唯一前缀",
                    $"ok={uniqueOk} msg={uniqueMsg} disk={uniqueDisk}");

                var beforeNull = ProjectStore.ListBackups(pickId);
                var expectedLatestPath = beforeNull.Count > 0 ? beforeNull[0].path : "";
                var expectedLatestText = expectedLatestPath.Length > 0 && File.Exists(expectedLatestPath) ? File.ReadAllText(expectedLatestPath) : "";
                var expectedLatestContent = expectedLatestText.Length > 0
                    ? JsonSerializer.Deserialize<TranslationProject>(expectedLatestText)?.Segments[0].Translated
                    : null;
                var (nullOk, nullMsg, nullProj) = ProjectStore.RestoreBackup(pickId, null);
                var nullDisk = ProjectStore.Load(pickId)?.Segments[0].Translated;
                Check("备份恢复 null：which=null 仍选最新一份备份（不受多候选前缀规则影响）",
                    nullOk && nullProj is not null && expectedLatestContent is not null
                    && nullDisk == expectedLatestContent && nullDisk == nullProj?.Segments[0].Translated,
                    $"ok={nullOk} msg={nullMsg} disk={nullDisk} expected={expectedLatestContent} latest={Path.GetFileName(expectedLatestPath)}");
            }
            finally
            {
                try
                {
                    ProjectStore.Delete(pickId);
                    var d = ProjectStore.BackupDirFor(pickId);
                    if (Directory.Exists(d)) Directory.Delete(d, true);
                    var conflicts = Path.Combine(GTBox.Core.AppPaths.ProjectsDir, ".conflicts", pickId);
                    if (Directory.Exists(conflicts)) Directory.Delete(conflicts, true);
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            Check("项目备份：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try
            {
                ProjectStore.Delete(gameId);
                var dir = ProjectStore.BackupDirFor(gameId);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }
    }
}
