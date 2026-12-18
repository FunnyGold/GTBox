using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>
    /// 进度可见性：每个请求"出发"就要上报一次（哪怕这个请求要跑一分钟，界面也不会像卡死），
    /// 并且进度单调不减、最后等于总数。
    /// </summary>
    private static void TestProgressGranularity()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            var project = new TranslationProject
            {
                GameId = "selftest-progress", GameTitle = "Progress", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echoslow"
            };
            // 全部塞进一个文件 → 整包作用域下只有 1 个请求
            for (int i = 0; i < 24; i++)
                project.Segments.Add(new Segment
                {
                    Id = "p" + i, File = "Map001.json", Locator = i.ToString(), Kind = "message",
                    Original = "セリフ " + i
                });

            var settings = new AppSettings
            {
                ProviderId = "echoslow", SourceLang = "ja", TargetLang = "zh-CN",
                ContextScope = "file", Concurrency = 1, CacheEnabled = false, UseGlossary = false,
                ProtectControlCodes = false
            };
            var service = new TranslationService();
            var reports = new List<(int Done, string Message)>();

            var progress = new Progress<TranslationProgress>(p =>
            {
                lock (reports) reports.Add((p.Done, p.Message ?? ""));
            });

            var translated = service.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(),
                    _ => true, progress, default)
                .GetAwaiter().GetResult();
            Thread.Sleep(400);

            List<(int Done, string Message)> snapshot;
            lock (reports) snapshot = reports.ToList();

            var chunkCount = TranslationService.PreviewChunks(project.Segments.ToList(), 20, 6000, "file").Count;
            var starts = snapshot.Count(x => x.Message.StartsWith("请求 ") && x.Message.Contains("出发"));
            var doneValues = snapshot.Select(x => x.Done).ToList();

            Check("进度：每个请求出发都上报",
                chunkCount == 1 && starts >= 1 && translated == project.Segments.Count &&
                doneValues.Count > 0 && doneValues[^1] == project.Segments.Count,
                $"请求 {chunkCount} 个，上报 {snapshot.Count} 次（出发 {starts} 次），最后 Done={doneValues[^1]}");

            Check("进度：单调不减", IsNonDecreasing(doneValues),
                string.Join(",", doneValues.Take(12)));

            Check("进度：请求序号出现在消息里",
                snapshot.Any(x => x.Message.Contains("/1")),
                snapshot.FirstOrDefault(x => x.Message.Contains("请求 ")).Message ?? "(没有)");
        }
        catch (Exception ex)
        {
            Check("进度：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try
            {
                if (backup is not null) File.WriteAllBytes(path, backup);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
            catch { }
        }
    }

    private static bool IsNonDecreasing(List<int> values)
    {
        for (int i = 1; i < values.Count; i++)
            if (values[i] < values[i - 1]) return false;
        return true;
    }
}
