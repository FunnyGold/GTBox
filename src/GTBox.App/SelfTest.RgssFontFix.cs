using System.IO;
using System.Text;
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
            File.WriteAllText(iniPath, "[Game]\r\nRTP=RPGVXAce\r\nLibrary=System\\RGSS301.dll\r\nScripts=Data\\Scripts.rvdata2\r\nTitle=RgssFontFixTest\r\n", Encoding.UTF8);
            var game = new GameEntry
            {
                Id = "test-rgssfont", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
                EngineId = "vxace", EngineName = "RPG Maker VX Ace", Title = "RgssFontFixTest"
            };
            var ruby = RgssFontFix.BuildRubyScript();
            Check("G7 RGSS字体修复：Ruby脚本保留默认字体并追加CJK/Emoji fallback",
                ruby.Contains("Font.default_name") && ruby.Contains("Microsoft YaHei") && ruby.Contains("Segoe UI Emoji") &&
                ruby.Contains("_gtbox_orig + _gtbox_fb") && ruby.Contains("rescue Exception"), $"{ruby.Length} 字符");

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
                File.ReadAllText(iniPath, Encoding.UTF8).Contains("Scripts=Data\\Scripts.rvdata2") &&
                File.ReadAllBytes(scriptsPath).AsSpan().SequenceEqual(scripts), msg2);

            var ag = Path.Combine(dir, "RgssArchive");
            Directory.CreateDirectory(Path.Combine(ag, "Data"));
            File.WriteAllText(Path.Combine(ag, "Game.exe"), "x", Encoding.UTF8);
            File.WriteAllText(Path.Combine(ag, "Game.ini"), "[Game]\r\nScripts=Data\\Scripts.rvdata2\r\n", Encoding.UTF8);
            File.WriteAllText(Path.Combine(ag, "Game.rgss3a"), "not-a-real-pack", Encoding.UTF8);
            var agame = new GameEntry
            {
                Id = "test-rgssfont-archive", ExePath = Path.Combine(ag, "Game.exe"), RootDir = ag,
                EngineId = "vxace", EngineName = "RPG Maker VX Ace", Title = "RgssFontFixArchive"
            };
            var (ok3, msg3) = RgssFontFix.Install(agame);
            Check("G7 RGSS字体修复：加密脚本包明确拒绝且不改Game.ini/不生成输出",
                !ok3 && msg3.Contains("加密") && File.ReadAllText(Path.Combine(ag, "Game.ini"), Encoding.UTF8).Contains("Scripts=Data\\Scripts.rvdata2") &&
                !File.Exists(RgssFontFix.ScriptsOut(agame)), msg3);
        }
        catch (Exception ex) { Check("G7 RGSS字体修复自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
