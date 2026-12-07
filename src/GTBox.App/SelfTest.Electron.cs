using System.IO;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Electron / ASAR：索引解析、条目读取、只提取 game/**/*.json、跳过 i18n、只读。</summary>
    private static void TestElectronAsar()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-electron");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var resDir = Path.Combine(root, "resources");
            Directory.CreateDirectory(resDir);
            File.Copy(Path.Combine(FindFixture("GameAsar"), "resources", "app.asar"),
                Path.Combine(resDir, "app.asar"), true);

            var asarPath = Path.Combine(resDir, "app.asar");
            var archive = AsarArchive.Open(asarPath);
            Check("asar：读出索引", archive.Entries.Count == 5,
                $"{archive.Entries.Count} 个文件：" + string.Join("，", archive.Entries.Select(e => e.Name)));

            var testJson = archive.Entries.First(e => e.Name == "game/levels/test.json");
            var text = System.Text.Encoding.UTF8.GetString(archive.ReadEntry(testJson));
            Check("asar：能读出条目内容", text.Contains("The lamp is turned down low"),
                text.Split('\n').FirstOrDefault() ?? "");

            var extracted = Path.Combine(AppPaths.DataDir, "selftest-electron-out");
            if (Directory.Exists(extracted)) Directory.Delete(extracted, true);
            var n = archive.ExtractTo(extracted, e => e.Name.StartsWith("game/"));
            Check("asar：解包到目录", n == 3 && File.Exists(Path.Combine(extracted, "game", "levels", "test.json")),
                $"解出 {n} 个文件");
            Directory.Delete(extracted, true);

            // 引擎识别 + 提取
            var game = new GameEntry
            {
                Id = "selftest-electron", Title = "Asar", EngineId = "electron", EngineName = "Electron",
                ExePath = Path.Combine(root, "game.exe"), RootDir = root
            };
            var detected = EngineDetector.DetectInDirectory(root, game.ExePath);
            Check("asar：识别为 Electron", detected.EngineId == "electron",
                detected.EngineId + " / " + detected.Reason);

            var adapter = new ElectronAdapter();
            var result = adapter.Extract(game, new ExtractionOptions(), new Progress<string>(), default);
            var onlyGameJson = result.Segments.All(s => s.File.Contains("game/") && !s.File.Contains("i18n"));
            Check("asar：只提取 game/**/*.json（跳过 i18n 与 package.json）",
                result.FilesScanned == 2 && result.Segments.Count >= 5 && onlyGameJson,
                $"{result.FilesScanned} 个文件 → {result.Segments.Count} 条；样例：" +
                string.Join(" | ", result.Segments.Take(3).Select(s => s.Original)));
            Check("asar：只读（有明确提示、CanPatch=false）",
                !adapter.CanPatch && result.Warnings.Any(w => w.Contains("只读")),
                result.Warnings.LastOrDefault() ?? "(无)");

            var patch = adapter.Apply(game, new TranslationProject(), new PatchOptions(), null, default);
            Check("asar：应用不会改游戏文件", patch.FilesChanged == 0 && patch.Warnings.Any(w => w.Contains("没有改动")),
                patch.Warnings.FirstOrDefault() ?? "(无)");

            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("asar：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}
