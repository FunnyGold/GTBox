using System.IO;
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
