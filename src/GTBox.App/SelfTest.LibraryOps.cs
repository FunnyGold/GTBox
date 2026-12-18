using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// 游戏库维护自测：批量加入去重、失效重连（保留原 Id）、标题归一化。
/// 只操作内存里的 List，不碰真实 library.json。
/// </summary>
public static partial class SelfTest
{
    private static void TestLibraryOps()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-libops");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);

            // 造两个"游戏"：A 已入册但路径失效；B 是移动后的新位置
            DetectedEngine Make(string dir, string title)
            {
                var data = Path.Combine(dir, "www", "data");
                Directory.CreateDirectory(data);
                var exe = Path.Combine(dir, "Game.exe");
                File.WriteAllBytes(exe, [0x4D, 0x5A, 0x90, 0x00]);
                File.WriteAllText(Path.Combine(data, "System.json"), """{"gameTitle":"X"}""", new UTF8Encoding(false));
                return new DetectedEngine
                {
                    EngineId = "mv", EngineName = "RPG Maker MV",
                    ExePath = exe, RootDir = dir, Title = title, Confidence = 98
                };
            }

            var oldDir = Path.Combine(root, "OldPlace");
            var newDir = Path.Combine(root, "NewPlace");
            var det = Make(newDir, "Demo Quest");
            Directory.CreateDirectory(oldDir);   // 旧路径只剩空壳（模拟搬家）

            var games = new List<GameEntry>
            {
                new()
                {
                    Id = "old-id-keep-me", Title = "[RPG.官中] Demo Quest",
                    EngineId = "mv", EngineName = "RPG Maker MV",
                    RootDir = oldDir, ExePath = Path.Combine(oldDir, "Game.exe")
                }
            };

            Check("库维护：失效检测认得出旧路径",
                LibraryOps.IsBroken(games[0]) && !LibraryOps.IsBroken(new GameEntry { ExePath = det.ExePath }),
                LibraryOps.IsBroken(games[0]) ? "旧路径失效" : "判断错了");

            // 重连：按标题（去掉 [..] 前缀）匹配到新位置，Id 不变
            var pool = new List<DetectedEngine> { det };
            var n = LibraryOps.Relink(games, pool, null, dryRun: false);
            Check("库维护：按标题把失效条目重连到新路径",
                n == 1 && games[0].RootDir == newDir && games[0].ExePath == det.ExePath,
                $"{n} 个，RootDir={games[0].RootDir}");
            Check("库维护：重连保留原 Id（翻译项目/备份不丢）",
                games[0].Id == "old-id-keep-me", games[0].Id);
            Check("库维护：重连后不再算失效", !LibraryOps.IsBroken(games[0]), "");

            // 批量加入：换一个全新目录，第一次加进去、第二次被去重跳过
            var addDir = Path.Combine(root, "AddPlace");
            var det2 = Make(addDir, "Another Game");
            var pool2 = new List<DetectedEngine> { det2 };
            var added1 = LibraryOps.AddFound(games, pool2);
            var added2 = LibraryOps.AddFound(games, pool2);
            Check("库维护：批量加入按目录去重", added1 == 1 && added2 == 0, $"{added1}/{added2}");

            // 标题归一化
            Check("库维护：标题归一化去掉 [..] 前缀与空白",
                LibraryOps.NormalizeTitle("[RPG.官中] Demo  Quest") == LibraryOps.NormalizeTitle("DemoQuest"),
                LibraryOps.NormalizeTitle("[RPG.官中] Demo  Quest"));
        }
        catch (Exception ex)
        {
            Check("库维护：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
