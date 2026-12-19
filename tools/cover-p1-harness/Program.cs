using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace CoverP1Harness;

/// <summary>只跑 P1.1/P1.2 封面自测与 45 条启动补全耗时的隔离小工具；不启动界面、不连接或写入真实游戏库。</summary>
internal static class Program
{
    private sealed class HarnessUi : IUiService
    {
        public string? PickFile(string filter, string title) => null;
        public string? PickFolder(string title) => null;
        public string? SaveFile(string filter, string defaultName, string title) => null;
        public bool Confirm(string message, string title = "确认") => false;
        public void Info(string message) { }
        public void Error(string message) { }
        public void OpenFolder(string path) { }
        public void OpenUrl(string url) { }
    }

    private static void WaitUi(Task task, int timeoutMs = 120000)
    {
        if (!task.IsCompleted)
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var frame = new DispatcherFrame();
            _ = task.ContinueWith(_ => dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => frame.Continue = false)), TaskScheduler.Default);
            _ = Task.Delay(timeoutMs).ContinueWith(_ => dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => frame.Continue = false)), TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            if (!task.IsCompleted) throw new TimeoutException("benchmark wait timeout");
        }
        task.GetAwaiter().GetResult();
    }

    private static byte[] MakePng(int w, int h)
    {
        var pixels = new byte[w * h * 4];
        for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = 160; pixels[i + 1] = 110; pixels[i + 2] = 90; pixels[i + 3] = 255; }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    /// <summary>在独立临时数据目录实测 45 条已有缺封面：无素材（全部失败写记忆）与有素材（全部生成并逐条保存）。</summary>
    private static void RunBench45(string[] args)
    {
        if (!args.Contains("--bench45")) return;
        var root = Path.Combine(Path.GetTempPath(), "gtbox-cover-bench45-" + Guid.NewGuid().ToString("N"));
        var originalData = AppPaths.DataDir;
        var previousContext = SynchronizationContext.Current;
        try
        {
            if (Application.Current is null)
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            foreach (var mode in new[] { "no-art", "asset" })
            {
                var data = Path.Combine(root, mode, "data");
                var games = Path.Combine(root, mode, "games");
                Directory.CreateDirectory(games);
                AppPaths.Initialize(data);
                var store = new LibraryStore();
                store.Load();
                var png = MakePng(320, 180);
                for (var i = 0; i < 45; i++)
                {
                    var dir = Path.Combine(games, "g" + i.ToString("D2"));
                    Directory.CreateDirectory(dir);
                    var exe = Path.Combine(dir, "Game.exe");
                    File.WriteAllText(exe, "plain text or dummy exe without embedded icon");
                    var engine = "generic";
                    if (mode == "asset")
                    {
                        engine = "mv";
                        Directory.CreateDirectory(Path.Combine(dir, "www", "data"));
                        Directory.CreateDirectory(Path.Combine(dir, "www", "img", "titles1"));
                        File.WriteAllText(Path.Combine(dir, "www", "data", "System.json"),
                            "{\"gameTitle\":\"Bench" + i + "\",\"title1Name\":\"Title\"}");
                        File.WriteAllBytes(Path.Combine(dir, "www", "img", "titles1", "Title.png"), png);
                    }
                    store.AddOrUpdate(new GameEntry
                    {
                        Id = LibraryStore.ComputeId(exe), ExePath = exe, RootDir = dir, EngineId = engine,
                        EngineName = engine == "mv" ? "RPG Maker MV" : "通用", Title = "Bench" + i,
                        AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
                    }, save: false);
                }
                store.Save();
                GC.Collect();
                var sw = Stopwatch.StartNew();
                var vm = new MainViewModel(new HarnessUi());
                var constructMs = sw.Elapsed.TotalMilliseconds;
                var tail = vm.AutoCoverBackfillTask;
                WaitUi(tail);
                sw.Stop();
                var withCover = vm.Games.Count(g => !string.IsNullOrWhiteSpace(g.CoverPath) && File.Exists(g.CoverPath));
                Console.WriteLine($"BENCH45 mode={mode} wallFromCtorToDone={sw.Elapsed.TotalMilliseconds:F1}ms ctorReturnedAt={constructMs:F1}ms covers={withCover}/45");
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("BENCH45 FAILED: " + ex);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
            try { AppPaths.Initialize(originalData); } catch { }
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var temp = Path.Combine(Path.GetTempPath(), "gtbox-cover-p1-harness-" + Guid.NewGuid().ToString("N"));
        AppPaths.Initialize(temp);
        try
        {
            var type = typeof(SelfTest);
            foreach (var name in new[] { "TestCoverAutoAndManual", "TestCoverStartupBackfill" })
            {
                var method = type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
                             ?? throw new MissingMethodException(name + " not found");
                method.Invoke(null, null);
            }
            var flags = BindingFlags.NonPublic | BindingFlags.Static;
            var report = (StringBuilder)(type.GetField("Report", flags)!.GetValue(null) ?? new StringBuilder());
            var pass = (int)type.GetField("_pass", flags)!.GetValue(null)!;
            var fail = (int)type.GetField("_fail", flags)!.GetValue(null)!;
            var text = report.ToString();
            Console.Write(text);
            Console.WriteLine($"P1.1 cover harness: PASS={pass}, FAIL={fail}");
            // 带 BOM，Windows PowerShell 5.1 等按 ANSI 猜编码的读取器也能正确显示中文。
            try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "cover-p1-result.log"), text, new UTF8Encoding(true)); } catch { }
            RunBench45(args);
            return fail == 0 && pass > 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 2;
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
        }
    }
}
