using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestRgssCheat(string root)
    {
        var g = Path.Combine(root, "RgssGame");
        Directory.CreateDirectory(Path.Combine(g, "Data"));
        var scripts = RgssScripts.Create((1, "Intro", "x = 1"), (2, "Main", "SceneManager.run"));
        var scriptsPath = Path.Combine(g, "Data", "Scripts.rvdata2");
        File.WriteAllBytes(scriptsPath, scripts);
        File.WriteAllText(Path.Combine(g, "Game.exe"), "x", Encoding.UTF8);
        var iniPath = Path.Combine(g, "Game.ini");
        File.WriteAllText(iniPath,
            "[Game]\r\nRTP=RPGVXAce\r\nLibrary=System\\RGSS301.dll\r\nScripts=Data\\Scripts.rvdata2\r\nTitle=RgssTest\r\n",
            Encoding.UTF8);
        var iniOrig = File.ReadAllBytes(iniPath);

        var game = new GameEntry
        {
            Id = "test-rgss-cheat", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "vxace", EngineName = "RPG Maker VX Ace", Title = "RgssTest"
        };

        // 容器读写
        var sections = RgssScripts.Parse(scripts);
        Check("RGSS 脚本：读取段", sections.Count == 2 && sections[1].Name == "Main", $"{sections.Count} 段");
        var inserted = RgssScripts.InsertBeforeMain(scripts, 3, "GTBoxCheats", "puts 1");
        var after = RgssScripts.ReadAll(inserted);
        Check("RGSS 脚本：插到 Main 之前", after.Count == 3 &&
              after[1].Name == "GTBoxCheats" && after[2].Name == "Main",
            string.Join(",", after.Select(s => s.Name)));
        Check("RGSS 脚本：源码可解压", Encoding.UTF8.GetString(after[1].Code) == "puts 1");

        // 安装 / 卸载
        var options = new CheatOptions { GodMode = true, Noclip = true, NoEncounter = true, SpeedMultiplier = 2 };
        var (ok, msg) = RgssCheats.Install(game, options);
        var outPath = RgssCheats.ScriptsOut(game);
        var ini = File.ReadAllText(iniPath);
        var outSections = File.Exists(outPath) ? RgssScripts.ReadAll(File.ReadAllBytes(outPath)) : new();
        Check("RGSS 作弊：安装", ok && RgssCheats.IsInstalled(game) &&
              ini.Contains("Scripts.gtbox.rvdata2", StringComparison.OrdinalIgnoreCase) &&
              outSections.Any(s => s.Name == "GTBoxCheats"), msg);
        Check("RGSS 作弊：脚本内容", outSections.Any(s =>
              s.Name == "GTBoxCheats" &&
              Encoding.UTF8.GetString(s.Code).Contains("Scene_GTBox") &&
              Encoding.UTF8.GetString(s.Code).Contains("Input.trigger?(:F8)") &&
              Encoding.UTF8.GetString(s.Code).Contains("Window_GTBoxList") &&
              Encoding.UTF8.GetString(s.Code).Contains(":switches") &&
              Encoding.UTF8.GetString(s.Code).Contains(":maps")), "面板/列表/开关/传送");
        var cheatSection = outSections.FirstOrDefault(s => s.Name == "GTBoxCheats");
        var cheatCode = cheatSection.Code is null ? "" : Encoding.UTF8.GetString(cheatSection.Code);
        Check("RGSS 作弊：VX Ace F8面板布局适配544x416（item_height 24/命令窗320/状态窗96/三行状态）",
            cheatCode.Contains("super(0, 0, 300, 12 * 24 + 32)") &&
            cheatCode.Contains("Window_Base.new(0, @cmd.height, 320, 96)") &&
            cheatCode.Contains("@status.contents.draw_text(0, 48, 300, 24, \"GTBox \" + GTBoxCheats::VERSION)"),
            "命令窗320 + 状态窗96 = 416");

        var (ok2, msg2) = RgssCheats.Uninstall(game);
        Check("RGSS 作弊：卸载还原", ok2 && !File.Exists(outPath) && !RgssCheats.IsInstalled(game) &&
              File.ReadAllText(iniPath).Contains("Scripts=Data\\Scripts.rvdata2"),
            msg2);

        // 回归：重复安装必须幂等，不能把 Scripts.gtbox.rvdata2 当原始脚本再追加一个 GTBoxCheats 段
        var (okIdemA, msgIdemA) = RgssCheats.Install(game, options);
        var bytesA = File.Exists(outPath) ? File.ReadAllBytes(outPath) : Array.Empty<byte>();
        var sectionsA = bytesA.Length > 0 ? RgssScripts.ReadAll(bytesA) : new();
        var (okIdemB, msgIdemB) = RgssCheats.Install(game, options);
        var bytesB = File.Exists(outPath) ? File.ReadAllBytes(outPath) : Array.Empty<byte>();
        var sectionsB = bytesB.Length > 0 ? RgssScripts.ReadAll(bytesB) : new();
        Check("RGSS 作弊：重复安装幂等（不追加第二个GTBoxCheats段/不改写脚本）",
            okIdemA && okIdemB && msgIdemB.Contains("已安装") && msgIdemB.Contains("未重复写入") &&
            sectionsA.Count(s => s.Name == "GTBoxCheats") == 1 &&
            sectionsB.Count(s => s.Name == "GTBoxCheats") == 1 &&
            sectionsA.Count == sectionsB.Count && bytesA.AsSpan().SequenceEqual(bytesB),
            $"{msgIdemA} / {msgIdemB}");

        // 标记缺失（例如数据目录被清/更换）时不能重复追加；应拒绝并仍可卸载恢复
        var markerDir = Path.Combine(AppPaths.DataDir, "cheats", game.Id);
        var markerGone = false;
        try
        {
            if (Directory.Exists(markerDir)) { Directory.Delete(markerDir, true); markerGone = true; }
        }
        catch { }
        var (okOrphan, msgOrphan) = RgssCheats.Install(game, options);
        var bytesOrphan = File.Exists(outPath) ? File.ReadAllBytes(outPath) : Array.Empty<byte>();
        var sectionsOrphan = bytesOrphan.Length > 0 ? RgssScripts.ReadAll(bytesOrphan) : new();
        var residualBefore = RgssCheats.HasResidual(game);
        var (okOrphanUn, msgOrphanUn) = RgssCheats.Uninstall(game);
        var iniAfterOrphan = File.ReadAllText(iniPath);
        Check("RGSS 作弊：标记缺失时拒绝重复安装（不追加脚本）且卸载逐字节恢复Game.ini",
            markerGone && !okOrphan && msgOrphan.Contains("标记缺失") &&
            sectionsOrphan.Count(s => s.Name == "GTBoxCheats") == 1 &&
            bytesOrphan.AsSpan().SequenceEqual(bytesA) && residualBefore &&
            okOrphanUn && File.ReadAllBytes(iniPath).AsSpan().SequenceEqual(iniOrig) &&
            !RgssCheats.HasResidual(game) &&
            iniAfterOrphan.Contains("Scripts=Data\\Scripts.rvdata2") &&
            !iniAfterOrphan.Contains("gtbox", StringComparison.OrdinalIgnoreCase) && !File.Exists(outPath),
            $"{msgOrphan} / {msgOrphanUn}");

        // 加密包（v3）：读写 + 安装 + 卸载
        var pack = new RgssArchive();
        pack.Entries.Add(new RgssArchiveEntry { Name = "Data\\Scripts.rvdata2", Data = scripts });
        pack.Entries.Add(new RgssArchiveEntry { Name = "Data\\Actors.rvdata2", Data = new byte[] { 1, 2, 3, 4, 5 } });
        var packBytes = pack.Build();
        var reread = RgssArchive.ReadBytes(packBytes);
        Check("RGSS 加密包：v3 读写", reread.Entries.Count == 2 &&
              reread.Find("Data\\Scripts.rvdata2")!.Data.AsSpan().SequenceEqual(scripts),
            $"{reread.Entries.Count} 个文件");

        File.WriteAllBytes(Path.Combine(g, "Game.rgss3a"), packBytes);
        var (ok3, msg3) = RgssCheats.Install(game, options);
        var packed = File.Exists(Path.Combine(g, "Game.rgss3a"))
            ? RgssArchive.Read(Path.Combine(g, "Game.rgss3a")) : null;
        Check("RGSS 加密包：安装", ok3 && RgssCheats.IsInstalled(game) &&
              packed is not null && packed.Find("Data\\Scripts.gtbox.rvdata2") is not null &&
              File.ReadAllText(iniPath).Contains("Scripts.gtbox.rvdata2"), msg3);
        Check("RGSS 加密包：原脚本不变", packed is not null &&
              packed.Find("Data\\Scripts.rvdata2")!.Data.AsSpan().SequenceEqual(scripts));

        var (ok4, msg4) = RgssCheats.Uninstall(game);
        Check("RGSS 加密包：卸载还原", ok4 &&
              File.ReadAllBytes(Path.Combine(g, "Game.rgss3a")).AsSpan().SequenceEqual(packBytes) &&
              File.ReadAllText(iniPath).Contains("Scripts=Data\\Scripts.rvdata2"), msg4);

        // 回归：重复「安装/更新」后卸载，ini 必须还原成标准脚本（旧版本会把改过的 ini 存成备份）
        var (okA, _) = RgssCheats.Install(game, options);
        var (okB, _) = RgssCheats.Install(game, options);
        var (okC, msgC) = RgssCheats.Uninstall(game);
        var iniAfter = File.ReadAllText(iniPath);
        Check("RGSS 作弊：重复安装后卸载仍能还原", okA && okB && okC &&
              iniAfter.Contains("Scripts=Data\\Scripts.rvdata2") &&
              !iniAfter.Contains("gtbox", StringComparison.OrdinalIgnoreCase),
            msgC);
        // XP：纯脚本文件（Ruby 1.8 的纯 String）
        var xp = Path.Combine(root, "XpGame");
        Directory.CreateDirectory(Path.Combine(xp, "Data"));
        var xpScripts = RgssScripts.Create(true, (1, "Intro", "x = 1"), (2, "Main", "$scene = Scene_Title.new"));
        File.WriteAllBytes(Path.Combine(xp, "Data", "Scripts.rxdata"), xpScripts);
        File.WriteAllText(Path.Combine(xp, "Game.ini"),
            "[Game]\r\nLibrary=RGSS104E.dll\r\nScripts=Data\\Scripts.rxdata\r\nTitle=XP\r\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(xp, "Game.exe"), "x");
        var xpGame = new GameEntry
        {
            Id = "test-rgss-xp", ExePath = Path.Combine(xp, "Game.exe"), RootDir = xp,
            EngineId = "xp", EngineName = "RPG Maker XP", Title = "XP"
        };
        var (okXp, msgXp) = RgssCheats.Install(xpGame, options);
        var xpOutPath = Path.Combine(xp, "Data", "Scripts.gtbox.rxdata");
        Check("RGSS XP：脚本安装", okXp && RgssCheats.IsInstalled(xpGame) && File.Exists(xpOutPath), msgXp);
        var xpOut = File.Exists(xpOutPath) ? RgssScripts.ReadAll(File.ReadAllBytes(xpOutPath)) : new();
        Check("RGSS XP：面板脚本", xpOut.Any(s => s.Name == "GTBoxCheats" &&
              Encoding.UTF8.GetString(s.Code).Contains("Scene_GTBox") &&
              Encoding.UTF8.GetString(s.Code).Contains("$scene = Scene_GTBox.new")));
        var (okXp2, _) = RgssCheats.Uninstall(xpGame);
        Check("RGSS XP：卸载还原", okXp2 && !File.Exists(xpOutPath) &&
              File.ReadAllText(Path.Combine(xp, "Game.ini")).Contains("Scripts=Data\\Scripts.rxdata"));

        // VX：v1/v2 加密包
        var vx = Path.Combine(root, "VxGame");
        Directory.CreateDirectory(Path.Combine(vx, "Data"));
        var vxScripts = RgssScripts.Create(true, (1, "Main", "$scene = Scene_Title.new"));
        File.WriteAllText(Path.Combine(vx, "Game.ini"),
            "[Game]\r\nLibrary=RGSS202E.dll\r\nScripts=Data\\Scripts.rvdata\r\nTitle=VX\r\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(vx, "Game.exe"), "x");
        var vxPack = new RgssArchive { Version = 1 };
        vxPack.Entries.Add(new RgssArchiveEntry { Name = "Data\\Scripts.rvdata", Data = vxScripts });
        var vxBytes = vxPack.Build();
        var vxRead = RgssArchive.ReadBytes(vxBytes);
        Check("RGSS v1 加密包：读写", vxRead.Entries.Count == 1 &&
              vxRead.Find("Data\\Scripts.rvdata")!.Data.AsSpan().SequenceEqual(vxScripts));
        File.WriteAllBytes(Path.Combine(vx, "Game.rgss2a"), vxBytes);
        var vxGame = new GameEntry
        {
            Id = "test-rgss-vx", ExePath = Path.Combine(vx, "Game.exe"), RootDir = vx,
            EngineId = "vx", EngineName = "RPG Maker VX", Title = "VX"
        };
        var (okVx, msgVx) = RgssCheats.Install(vxGame, options);
        var vxPacked = RgssArchive.Read(Path.Combine(vx, "Game.rgss2a"));
        Check("RGSS VX：加密包安装", okVx && RgssCheats.IsInstalled(vxGame) &&
              vxPacked.Find("Data\\Scripts.gtbox.rvdata") is not null &&
              vxPacked.Find("Data\\Scripts.rvdata")!.Data.AsSpan().SequenceEqual(vxScripts), msgVx);
        var (okVx2, _) = RgssCheats.Uninstall(vxGame);
        Check("RGSS VX：加密包卸载还原", okVx2 &&
              File.ReadAllBytes(Path.Combine(vx, "Game.rgss2a")).AsSpan().SequenceEqual(vxBytes));
    }
}
