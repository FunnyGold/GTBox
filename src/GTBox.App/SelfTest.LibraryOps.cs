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

            // ── 新语义：add 时失效旧条目唯一匹配→原地重连（保留 Id，不产生重复）；再次 add 幂等 ──
            var seedsOld = Path.Combine(root, "seeds-old-path");
            var seedsNew = Path.Combine(root, "[VN] Renamed Seeds");
            var seedsDet = Make(seedsNew, "[VN] Renamed Seeds");
            var lib2 = new List<GameEntry>
            {
                new()
                {
                    Id = "old-seeds-id-keep", Title = "Renamed Seeds", EngineId = "mv", EngineName = "RPG Maker MV",
                    RootDir = seedsOld, ExePath = Path.Combine(seedsOld, "Game.exe")
                }
            };
            var rep = new AddFoundReport();
            var addedAdopt = LibraryOps.AddFound(lib2, new[] { seedsDet }, rep);
            Check("库维护：直接 add 时唯一匹配的失效旧条目原地重连（保留原 Id/标题，不新增重复）",
                addedAdopt == 0 && rep.Added == 0 && rep.Relinked == 1 && lib2.Count == 1 &&
                lib2[0].Id == "old-seeds-id-keep" && lib2[0].Title == "Renamed Seeds" &&
                string.Equals(LibraryOps.NormalizePath(lib2[0].RootDir), LibraryOps.NormalizePath(seedsNew), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(LibraryOps.NormalizePath(lib2[0].ExePath), LibraryOps.NormalizePath(seedsDet.ExePath), StringComparison.OrdinalIgnoreCase) &&
                !LibraryOps.IsBroken(lib2[0]),
                $"added={addedAdopt} rep.Added={rep.Added} rep.Relinked={rep.Relinked} count={lib2.Count} id={lib2[0].Id}");
            var repAgain = new AddFoundReport();
            var addedAgain = LibraryOps.AddFound(lib2, new[] { seedsDet }, repAgain);
            Check("库维护：重连后再次 add 完全幂等（新增0/重连0/不重复），带尾斜杠的 RootDir 也视为同一目录",
                addedAgain == 0 && repAgain.Added == 0 && repAgain.Relinked == 0 && lib2.Count == 1 &&
                LibraryOps.NormalizePath(lib2[0].RootDir + "\\") == LibraryOps.NormalizePath(seedsNew),
                $"added={addedAgain} relinked={repAgain.Relinked} count={lib2.Count}");

            // 相对路径/尾斜杠归一化：NormalizePath 统一 GetFullPath 并去尾分隔符。
            var fullRoot = Path.Combine(root, "AddPlace");
            var rel = Path.GetRelativePath(Environment.CurrentDirectory, fullRoot + "\\");
            Check("库维护：路径归一化统一 GetFullPath 与去尾斜杠",
                string.Equals(LibraryOps.NormalizePath(rel), LibraryOps.NormalizePath(fullRoot), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(LibraryOps.NormalizePath(fullRoot + "\\\\"), LibraryOps.NormalizePath(fullRoot), StringComparison.OrdinalIgnoreCase),
                $"{LibraryOps.NormalizePath(rel)}｜{LibraryOps.NormalizePath(fullRoot)}");

            // ── 新语义：Relink 保守多级匹配（标题→目录/具体exe名→旧RootDir关系），歧义/短名跳过，不误配 ──
            string Touch(string dir, string exeName, int size = 8)
            {
                Directory.CreateDirectory(dir);
                var exe = Path.Combine(dir, exeName);
                File.WriteAllBytes(exe, new byte[size]);
                return exe;
            }
            DetectedEngine NewDet(string title, string rootDir, string exeName, string engine)
                => new()
                {
                    EngineId = engine, EngineName = engine, Confidence = 98, Title = title,
                    RootDir = rootDir, ExePath = Touch(rootDir, exeName)
                };

            // 1) 目录名+exe名匹配：标题完全改了、父目录也搬了，但旧目录叶子名 Abyssal 出现在新标题里且 exe 同名同引擎。
            var abOld = Path.Combine(root, "OldPlace", "Abyssal");
            var abNew = NewDet("Abyssal Erosion v2", Path.Combine(root, "NewPlace", "NewFolderName"), "deep.exe", "engA");
            // 2) 唯一具体 exe 名匹配：标题/目录全改，只有具体名 exe 唯一。
            var unOld = Path.Combine(root, "OldPlace", "Random");
            var unNew = NewDet("Whatever Name", Path.Combine(root, "NewPlace", "Somewhere"), "uniquetool.exe", "engB");
            // 3) 旧 RootDir 路径关系：exe 在原目录内改名，标题也改了。
            var relRootNew = Path.Combine(root, "NewPlace", "MovedWrapper");
            var relOldRoot = relRootNew;
            var relNew = NewDet("Other title", relRootNew, "Other.exe", "engC");
            // 4) 歧义：两条同引擎候选都叫 [X] Game / Game.exe，旧条目 Title=Game → 必须跳过不误配。
            var amb1 = NewDet("[X] Game", Path.Combine(root, "Ambig1", "Game"), "Game.exe", "engD");
            var amb2 = NewDet("[X] Game", Path.Combine(root, "Ambig2", "Game"), "Game.exe", "engD");

            var relGames = new List<GameEntry>
            {
                new() { Id = "rel-ab", Title = "Old alpha title", EngineId = "engA", EngineName = "engA", RootDir = abOld, ExePath = Path.Combine(abOld, "deep.exe") },
                new() { Id = "rel-unique", Title = "totally unrelated", EngineId = "engB", EngineName = "engB", RootDir = unOld, ExePath = Path.Combine(unOld, "uniquetool.exe") },
                new() { Id = "rel-rootdir", Title = "Nothing XYZ", EngineId = "engX", EngineName = "engX", RootDir = relOldRoot, ExePath = Path.Combine(relOldRoot, "OldMain.exe") },
                new() { Id = "rel-ambig-game", Title = "Game", EngineId = "engD", EngineName = "engD", RootDir = Path.Combine(root, "OldPlace", "Game"), ExePath = Path.Combine(root, "OldPlace", "Game", "Game.exe") },
                new() { Id = "rel-short", Title = "A", EngineId = "engA", EngineName = "engA", RootDir = "", ExePath = "" },
                new() { Id = "rel-keep-valid", Title = "Already Good", EngineId = "engA", EngineName = "engA", RootDir = Path.Combine(root, "AlreadyGood"), ExePath = Touch(Path.Combine(root, "AlreadyGood"), "Good.exe") }
            };
            var relPool = new[] { abNew, unNew, relNew, amb1, amb2 };
            var dryCount = LibraryOps.Relink(relGames, relPool, null, dryRun: true);
            Check("库维护：Relink 预览不改内存且统计正确（重连3，歧义/短名/已有效不动）",
                dryCount == 3 && relGames[0].ExePath == Path.Combine(abOld, "deep.exe") &&
                LibraryOps.IsBroken(relGames[3]) && relGames[4].Id == "rel-short",
                $"dryCount={dryCount}");
            var relCount = LibraryOps.Relink(relGames, relPool, null, dryRun: false);
            Check("库维护：Relink 多级保守匹配成功并保留原 Id/标题（目录+exe名 / 唯一具体exe名 / 旧RootDir关系）",
                relCount == 3 && relGames[0].Id == "rel-ab" && relGames[0].Title == "Old alpha title" && !LibraryOps.IsBroken(relGames[0]) &&
                string.Equals(LibraryOps.NormalizePath(relGames[0].RootDir), LibraryOps.NormalizePath(abNew.RootDir), StringComparison.OrdinalIgnoreCase) &&
                relGames[1].Id == "rel-unique" && relGames[1].Title == "totally unrelated" &&
                string.Equals(LibraryOps.NormalizePath(relGames[1].ExePath), LibraryOps.NormalizePath(unNew.ExePath), StringComparison.OrdinalIgnoreCase) &&
                relGames[2].Id == "rel-rootdir" && !LibraryOps.IsBroken(relGames[2]) &&
                string.Equals(LibraryOps.NormalizePath(relGames[2].ExePath), LibraryOps.NormalizePath(relNew.ExePath), StringComparison.OrdinalIgnoreCase),
                $"relCount={relCount}：" + string.Join(" | ", relGames.Select(g => $"{g.Id}:{!LibraryOps.IsBroken(g)}:{g.RootDir}")));
            Check("库维护：Relink 歧义（2个同引擎 Game 候选）与短名条目跳过且原路径不变，不误配",
                relGames[3].Id == "rel-ambig-game" && LibraryOps.IsBroken(relGames[3]) &&
                string.Equals(relGames[3].ExePath, Path.Combine(root, "OldPlace", "Game", "Game.exe"), StringComparison.OrdinalIgnoreCase) &&
                relGames[4].Id == "rel-short" && LibraryOps.IsBroken(relGames[4]),
                $"ambigBroken={LibraryOps.IsBroken(relGames[3])} shortBroken={LibraryOps.IsBroken(relGames[4])}");
            Check("库维护：有效旧条目不被 Relink 改动（Id/标题/路径原样）",
                relGames[5].Id == "rel-keep-valid" && relGames[5].Title == "Already Good" &&
                string.Equals(LibraryOps.NormalizePath(relGames[5].RootDir), LibraryOps.NormalizePath(Path.Combine(root, "AlreadyGood")), StringComparison.OrdinalIgnoreCase),
                relGames[5].RootDir);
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
