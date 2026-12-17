using System.IO;
using GTBox.Core.Engines;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestScanFolderRecursion()
    {
        var root = Path.Combine(Path.GetTempPath(), "gtbox-scan-rec-" + Guid.NewGuid().ToString("N"));
        try
        {
            void MakeGame(string dir)
            {
                Directory.CreateDirectory(Path.Combine(dir, "www", "data"));
                File.WriteAllText(Path.Combine(dir, "www", "data", "System.json"), "{}");
                File.WriteAllBytes(Path.Combine(dir, "Game.exe"), Array.Empty<byte>());
            }
            var nested = Path.Combine(root, "层1", "层2", "层3", "层4", "深层MV游戏");
            var ignored = Path.Combine(root, "node_modules", "跳过游戏");
            MakeGame(nested);
            MakeGame(ignored);
            var found = EngineDetector.ScanFolder(root);
            Check("递归扫描：默认 ScanFolder 能发现第5层子目录里的 MV 游戏",
                found.Any(e => e.EngineId == "mv" && string.Equals(e.RootDir, nested, StringComparison.OrdinalIgnoreCase)), "ok");
            Check("递归扫描：忽略 node_modules 里的伪游戏目录",
                !found.Any(e => string.Equals(e.RootDir, ignored, StringComparison.OrdinalIgnoreCase)), "ok");
            Check("递归扫描：显式 maxDepth=2 仍被尊重，不返回深层结果",
                !EngineDetector.ScanFolder(root, 2).Any(e => string.Equals(e.RootDir, nested, StringComparison.OrdinalIgnoreCase)), "ok");
        }
        finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
    }
}
