using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestProjectSaveQueue()
    {
        var gameId = "selftest-queue-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            TranslationProject Make(string translated) => new()
            {
                GameId = gameId, GameTitle = "QueueGame", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo",
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "x", Locator = "1", Original = "A", Translated = translated, Kind = "message" }
                }
            };

            // 1) 语义不变（只有 UpdatedAt 变化）连续 Save 不产生新备份、不更新时间戳
            var p = Make("V1");
            ProjectStore.Save(p);
            var stamp1 = p.UpdatedAt;
            var backup1 = ProjectStore.ListBackups(gameId).Count;
            System.Threading.Thread.Sleep(5);
            ProjectStore.Save(p);
            Check("保存去重：内容未变重复 Save 不更新 UpdatedAt/不写无意义备份",
                p.UpdatedAt == stamp1 && ProjectStore.ListBackups(gameId).Count == backup1, $"stamp={stamp1}/{p.UpdatedAt}");

            // 2) 连续快照入队只保留最新，最终磁盘为最新译文
            var gate = ProjectSaveQueue.Enqueue(Make("V2"), "test").GetAwaiter().GetResult();
            var t2 = ProjectSaveQueue.Enqueue(Make("V3"), "test");
            var t3 = ProjectSaveQueue.Enqueue(Make("V4"), "test");
            var flush = ProjectSaveQueue.FlushAsync(gameId).GetAwaiter().GetResult();
            var loaded = ProjectStore.Load(gameId);
            Check("后台保存队列：快照入队/合并/Flush 后磁盘为最新内容",
                gate && flush && t2.GetAwaiter().GetResult() && t3.GetAwaiter().GetResult()
                && loaded?.Segments[0].Translated == "V4", loaded?.Segments[0].Translated ?? "null");

            // 3) 队列再次收到语义相同的快照：跳过备份与写入
            var backupsAfterV4 = ProjectStore.ListBackups(gameId).Count;
            var fileTicks = File.GetLastWriteTimeUtc(ProjectStore.PathFor(gameId)).Ticks;
            var noop = ProjectSaveQueue.Enqueue(Make("V4"), "test-noop").GetAwaiter().GetResult();
            ProjectSaveQueue.FlushAsync(gameId).GetAwaiter().GetResult();
            Check("后台保存队列：语义未变快照跳过备份/写盘",
                noop && ProjectStore.ListBackups(gameId).Count == backupsAfterV4
                && File.GetLastWriteTimeUtc(ProjectStore.PathFor(gameId)).Ticks == fileTicks, "skip");

            // 4) 非法 GameId（external: 等）不落盘、立即失败，不抛异常
            var bad = Make("X"); bad.GameId = "external:临时项目";
            var badOk = ProjectSaveQueue.Enqueue(bad, "test-bad").GetAwaiter().GetResult();
            Check("后台保存队列：非法 GameId 不入队不落盘且返回失败", !badOk, "reject");
        }
        catch (Exception ex)
        {
            Check("后台保存队列：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try
            {
                ProjectSaveQueue.FlushAllAsync().GetAwaiter().GetResult();
                ProjectStore.Delete(gameId);
                var dir = ProjectStore.BackupDirFor(gameId);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }
    }
}
