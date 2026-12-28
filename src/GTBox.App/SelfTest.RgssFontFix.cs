using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

/// <summary>G7 RGSS 字体修复自测：合成 VX Ace 脚本容器；安装/只读状态/卸载/原脚本不变/加密包拒绝。</summary>
public static partial class SelfTest
{
    private static void TestRgssFontFix()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gtbox-rgssfont-" + Guid.NewGuid().ToString("N"));
        try
        {
            var g = Path.Combine(dir, "RgssGame");
            Directory.CreateDirectory(Path.Combine(g, "Data"));
            var scripts = RgssScripts.Create((1, "Intro", "x = 1"), (2, "Main", "SceneManager.run"));
            var scriptsPath = Path.Combine(g, "Data", "Scripts.rvdata2");
            File.WriteAllBytes(scriptsPath, scripts);
            File.WriteAllText(Path.Combine(g, "Game.exe"), "x", Encoding.UTF8);
            var iniPath = Path.Combine(g, "Game.ini");
            File.WriteAllText(iniPath, "[Game]\r\nRTP=RPGVXAce\r\nLibrary=System\\RGSS301.dll\r\nScripts=Data\\Scripts.rvdata2\r\nTitle=RgssFontFixTest\r\n", new UTF8Encoding(false));
            var iniOrig = File.ReadAllBytes(iniPath);
            var game = new GameEntry
            {
                Id = "test-rgssfont", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
                EngineId = "vxace", EngineName = "RPG Maker VX Ace", Title = "RgssFontFixTest"
            };
            var ruby = RgssFontFix.BuildRubyScript("C:/tmp/gtbox-rgss.log");
            Check("G7 RGSS字体修复：Ruby脚本保留默认字体、追加CJK/Emoji fallback并可写诊断日志",
                ruby.Contains("Font.default_name") && ruby.Contains("Microsoft YaHei") && ruby.Contains("Segoe UI Emoji") &&
                ruby.Contains("_gtbox_orig + _gtbox_fb") && ruby.Contains("rescue Exception") &&
                ruby.Contains("File.open(\"C:/tmp/gtbox-rgss.log\", \"a\")") && ruby.Contains("font_default_name="), $"{ruby.Length} 字符");

            var (ok, msg) = RgssFontFix.Install(game);
            var outPath = RgssFontFix.ScriptsOut(game);
            var outSections = File.Exists(outPath) ? RgssScripts.ReadAll(File.ReadAllBytes(outPath)) : new();
            var ini = File.ReadAllText(iniPath, Encoding.UTF8);
            var origSame = File.ReadAllBytes(scriptsPath).AsSpan().SequenceEqual(scripts);
            Check("G7 RGSS字体修复：安装生成Scripts.gtboxfont并在Main前插入GTBoxFontFix；原脚本未改",
                ok && RgssFontFix.IsInstalled(game) && ini.Contains("Scripts=Data\\Scripts.gtboxfont.rvdata2") &&
                outSections.Count == 3 && outSections[1].Name == "GTBoxFontFix" && outSections[2].Name == "Main" && origSame, msg);
            var st = RgssFontFix.Status(game);
            Check("G7 RGSS字体修复：只读状态识别已安装/Scripts段数",
                st.installed && st.sections == 3 && st.scriptsValue.Contains("Scripts.gtboxfont.rvdata2"), st.message);

            var (ok2, msg2) = RgssFontFix.Uninstall(game);
            Check("G7 RGSS字体修复：卸载还原Game.ini/删除输出/标记并保留原脚本",
                ok2 && !RgssFontFix.IsInstalled(game) && !File.Exists(outPath) &&
                File.ReadAllBytes(iniPath).AsSpan().SequenceEqual(iniOrig) &&
                File.ReadAllBytes(scriptsPath).AsSpan().SequenceEqual(scripts), msg2);

            var cheatOptions = new CheatOptions { GodMode = true };
            var cheatBuilt = RgssCheats.BuildRubyScript(cheatOptions, game);
            var (cheatOk, cheatMsg) = RgssCheats.Install(game, cheatOptions);
            var cheatOutPath = RgssCheats.ScriptsOut(game);
            var cheatSections = File.Exists(cheatOutPath) ? RgssScripts.ReadAll(File.ReadAllBytes(cheatOutPath)) : new();
            var cheatHasFont = cheatSections.Any(s =>
            {
                var code = Encoding.UTF8.GetString(s.Code);
                return code.Contains("Font.default_name") && code.Contains("_gtbox_fb") && code.Contains("Microsoft YaHei");
            });
            var (fbOk, fbMsg) = RgssFontFix.Install(game);
            var stCheat = RgssFontFix.Status(game);
            var (cheatUnOk, cheatUnMsg) = RgssCheats.Uninstall(game);
            Check("G7/G3 RGSS作弊脚本内置Font.default_name fallback；RgssFontFix识别无需单独安装",
                cheatBuilt.Contains("Font.default_name") && cheatBuilt.Contains("_gtbox_fb") && cheatBuilt.Contains("Microsoft YaHei") && cheatOk && cheatHasFont &&
                fbOk && fbMsg.Contains("已内置") && !RgssFontFix.IsInstalled(game) && stCheat.message.Contains("已内置") && cheatUnOk &&
                File.ReadAllText(iniPath, Encoding.UTF8).Contains("Scripts=Data\\Scripts.rvdata2"), $"{cheatMsg} / {fbMsg}");
            var cheatLogPath = RgssFontFix.DiagnosticLogPath(game).Replace('\\', '/');
            Check("G7/G3 RGSS作弊脚本内置字体fallback附带诊断日志路径",
                cheatBuilt.Contains("File.open(\"" + cheatLogPath + "\"") && cheatBuilt.Contains("font_default_name=") &&
                cheatBuilt.Contains("GTBoxCheats"), cheatLogPath);

            var (fontOk3, _) = RgssFontFix.Install(game);
            var (cheatBlockOk, cheatBlockMsg) = RgssCheats.Install(game, cheatOptions);
            var (fontUn3, _) = RgssFontFix.Uninstall(game);
            Check("G7/G3 独立RGSS字体修复已安装时作弊脚本安装被拒绝并提示先卸载",
                fontOk3 && !cheatBlockOk && cheatBlockMsg.Contains("字体修复已安装") && fontUn3 &&
                File.ReadAllText(iniPath, Encoding.UTF8).Contains("Scripts=Data\\Scripts.rvdata2"), cheatBlockMsg);

            var ag = Path.Combine(dir, "RgssArchive");
            Directory.CreateDirectory(Path.Combine(ag, "Data"));
            File.WriteAllText(Path.Combine(ag, "Game.exe"), "x", Encoding.UTF8);
            var agIni = Path.Combine(ag, "Game.ini");
            File.WriteAllText(agIni, "[Game]\r\nScripts=Data\\Scripts.rvdata2\r\n", Encoding.UTF8);
            var agIniOrig = File.ReadAllBytes(agIni);
            var pack = new RgssArchive();
            pack.Entries.Add(new RgssArchiveEntry { Name = "Data\\Scripts.rvdata2", Data = scripts });
            pack.Entries.Add(new RgssArchiveEntry { Name = "Data\\Actors.rvdata2", Data = new byte[] { 1, 2, 3 } });
            var archivePath = Path.Combine(ag, "Game.rgss3a");
            File.WriteAllBytes(archivePath, pack.Build());
            var archiveOrig = File.ReadAllBytes(archivePath);
            var agame = new GameEntry
            {
                Id = "test-rgssfont-archive", ExePath = Path.Combine(ag, "Game.exe"), RootDir = ag,
                EngineId = "vxace", EngineName = "RPG Maker VX Ace", Title = "RgssFontFixArchive"
            };
            var (ok3, msg3) = RgssFontFix.Install(agame);
            var afterArchive = RgssArchive.Read(archivePath);
            var outEntry = afterArchive.Find("Data\\Scripts.gtboxfont.rvdata2");
            var origEntry = afterArchive.Find("Data\\Scripts.rvdata2");
            var archOutSections = outEntry is not null ? RgssScripts.ReadAll(outEntry.Data) : new();
            var stA = RgssFontFix.Status(agame);
            Check("G7 RGSS字体修复：加密包新增Scripts.gtboxfont条目/原条目字节不变/Game.ini指向新条目",
                ok3 && RgssFontFix.IsInstalled(agame) && File.ReadAllText(agIni, Encoding.UTF8).Contains("Scripts=Data\\Scripts.gtboxfont.rvdata2") &&
                outEntry is not null && origEntry is not null && origEntry.Data.AsSpan().SequenceEqual(scripts) &&
                archOutSections.Count == 3 && archOutSections[1].Name == "GTBoxFontFix" && stA.installed && stA.archive && stA.sections == 3, msg3);
            var archBackup = Path.Combine(AppPaths.DataDir, "fonts", "rgss", agame.Id, "Game.rgss3a.bak");
            var backupSaved = File.Exists(archBackup) && File.ReadAllBytes(archBackup).AsSpan().SequenceEqual(archiveOrig);
            var (ok4, msg4) = RgssFontFix.Uninstall(agame);
            var afterUn = RgssArchive.Read(archivePath);
            Check("G7 RGSS字体修复：加密包卸载移除新增条目/还原Game.ini/原条目不变",
                ok4 && !RgssFontFix.IsInstalled(agame) && afterUn.Find("Data\\Scripts.gtboxfont.rvdata2") is null &&
                afterUn.Find("Data\\Scripts.rvdata2")!.Data.AsSpan().SequenceEqual(scripts) &&
                File.ReadAllBytes(agIni).AsSpan().SequenceEqual(agIniOrig), msg4);
            Check("G7 RGSS字体修复：加密包卸载从备份逐字节还原（容器字节一致）",
                ok4 && backupSaved && !File.Exists(archBackup) && msg4.Contains("加密包已从备份还原") &&
                File.ReadAllBytes(archivePath).AsSpan().SequenceEqual(archiveOrig), msg4);
        }
        catch (Exception ex) { Check("G7 RGSS字体修复自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
