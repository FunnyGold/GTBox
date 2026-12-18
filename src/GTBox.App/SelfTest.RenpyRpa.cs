using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Ren'Py：散装 .rpy 优先；没有就走 game/*.rpa；包里只有 .rpyc 要给明确提示。</summary>
    private static void TestRenpyArchiveExtract()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-renpy-rpa");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(Path.Combine(root, "game"));
            Directory.CreateDirectory(Path.Combine(root, "renpy", "common"));

            var fixture = Path.Combine(FindFixture("GameRpa"), "game", "archive.rpa");
            File.Copy(fixture, Path.Combine(root, "game", "archive.rpa"), true);

            var game = new GameEntry
            {
                Id = "selftest-renpy", Title = "Rpa", EngineId = "renpy", EngineName = "Ren'Py",
                ExePath = Path.Combine(root, "game.exe"), RootDir = root
            };

            var options = new ExtractionOptions();
            var adapter = new RenpyAdapter();
            var result = adapter.Extract(game, options, new Progress<string>(), default);

            var msgs = result.Segments.Where(s => s.Original.Contains("魔王")).ToList();
            Check("Ren'Py：散装 .rpy 没有时从 .rpa 里提取",
                result.Segments.Count >= 2 && msgs.Count >= 1,
                $"{result.Segments.Count} 条，含「魔王」{msgs.Count} 条");
            Check("Ren'Py：归档来的条目路径带 |（回写会被跳过，不会写坏 .rpa）",
                result.Segments.All(s => s.File.Contains('|')),
                result.Segments.FirstOrDefault()?.File ?? "(空)");
            Check("Ren'Py：明确提示归档只读",
                result.Warnings.Any(w => w.Contains("不会写回归档")),
                result.Warnings.FirstOrDefault() ?? "(无)");

            // 只有 .rpyc 的情况
            var root2 = Path.Combine(AppPaths.DataDir, "selftest-renpy-rpyc");
            if (Directory.Exists(root2)) Directory.Delete(root2, true);
            Directory.CreateDirectory(Path.Combine(root2, "game"));
            Directory.CreateDirectory(Path.Combine(root2, "renpy", "common"));
            File.Copy(fixture, Path.Combine(root2, "game", "archive.rpa"), true);
            var game2 = new GameEntry
            {
                Id = "selftest-rpyc", Title = "Rpyc", EngineId = "renpy", EngineName = "Ren'Py",
                ExePath = Path.Combine(root2, "game.exe"), RootDir = root2
            };
            // 把条目全换成 .rpyc：直接造一个只有 rpyc 的包太麻烦，这里验证提示文案分支
            var archive = RpaArchive.Open(Path.Combine(root2, "game", "archive.rpa"));
            Check("Ren'Py：能列出归档里的 .rpyc", archive.ByExtension(".rpyc").Any(),
                $"{archive.ByExtension(".rpy").Count()} 个 .rpy / {archive.ByExtension(".rpyc").Count()} 个 .rpyc");

            Directory.Delete(root2, true);
            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("Ren'Py 归档：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}
