using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestFont(string root)
    {
        var arial = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "arial.ttf");
        var simhei = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "simhei.ttf");
        if (!File.Exists(simhei))
        {
            // 没有中文 TTF 就换一个：微软雅黑是 ttc（本读取器只取第一个 face，也能用）
            simhei = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "msyh.ttc");
        }

        // 构造一个 MV 游戏
        var g = Path.Combine(root, "FontMv");
        var www = Path.Combine(g, "www");
        Directory.CreateDirectory(Path.Combine(www, "data"));
        Directory.CreateDirectory(Path.Combine(www, "js", "plugins"));
        Directory.CreateDirectory(Path.Combine(www, "fonts"));
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(www, "data", "System.json"), "{\"gameTitle\":\"FontTest\"}");
        File.WriteAllText(Path.Combine(www, "js", "plugins.js"), "var $plugins = [" + Environment.NewLine + "];");
        File.WriteAllText(Path.Combine(www, "fonts", "gamefont.css"),
            "@font-face{font-family:GameFont;src:url(\"mplus-1m-regular.woff\");}", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(www, "fonts", "mplus-1m-regular.woff"), "woff");

        var game = new GameEntry
        {
            Id = "test-font-mv", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "mv", EngineName = "RPG Maker MV", Title = "FontTest"
        };

        // 1) 只有 woff → 无法判断
        var covWoff = MvMzFontFix.Check(game);
        Check("字体覆盖：woff 无法判断", covWoff.Unknown, covWoff.Summary);

        // 2) 放一个没有中文的 TTF → 报缺字
        if (File.Exists(arial))
        {
            File.Copy(arial, Path.Combine(www, "fonts", "arial.ttf"), true);
            var covArial = MvMzFontFix.Check(game);
            Check("字体覆盖：Arial 缺中文", !covArial.Unknown && covArial.Missing.Count > 0,
                $"缺 {covArial.Missing.Count} 字：{new string(covArial.Missing.Take(6).ToArray())}");
        }
        else
        {
            Check("字体覆盖：Arial 缺中文（跳过，系统无 arial.ttf）", true);
        }

        // 3) 换中文字体 → 不缺字
        var cjkFont = simhei;
        if (File.Exists(cjkFont))
        {
            File.Copy(cjkFont, Path.Combine(www, "fonts", "cjk" + Path.GetExtension(cjkFont)), true);
            foreach (var f in Directory.EnumerateFiles(Path.Combine(www, "fonts"), "arial.ttf")) File.Delete(f);
            var covCjk = MvMzFontFix.Check(game);
            var checkedTtf = covCjk.Fonts.Any(f => f.Kind is "ttf" or "otf");
            Check("字体覆盖：中文字体不缺字", checkedTtf && covCjk.Missing.Count == 0,
                covCjk.Summary);
        }
        else
        {
            Check("字体覆盖：中文字体不缺字（跳过，系统无中文字体）", true);
        }

        // 4) 安装字体修复（字体 + 字号）
        var installed = MvMzFontFix.Install(game, new FontFixOptions
        {
            FontFilePath = File.Exists(cjkFont) ? cjkFont : arial,
            FontSize = 30
        });
        var plugin = MvMzFontFix.PluginPath(game);
        var index = MvMzFontFix.PluginsIndexPath(game);
        var copied = Directory.EnumerateFiles(Path.Combine(www, "fonts"), "gtbox-font.*").FirstOrDefault();
        Check("字体修复：安装", installed.ok && File.Exists(plugin) && copied != null &&
              File.ReadAllText(index).Contains("GTBoxFontFix"),
            installed.message);

        if (File.Exists(plugin))
        {
            var js = File.ReadAllText(plugin);
            Check("字体修复：插件内容正确",
                js.Contains("standardFontFace") && js.Contains("standardFontSize") && js.Contains("return 30;"),
                js.Length + " 字节");
        }
        else Check("字体修复：插件内容正确", false, "插件不存在");

        Check("字体修复：字体已复制并改名", copied != null && Path.GetFileName(copied).StartsWith("gtbox-font."),
            copied ?? "");

        // 5) 卸载 → 全清
        var removed = MvMzFontFix.Uninstall(game);
        var restoredIndex = File.ReadAllText(index);
        Check("字体修复：卸载", removed.ok && !File.Exists(plugin) &&
              !Directory.EnumerateFiles(Path.Combine(www, "fonts"), "gtbox-font.*").Any() &&
              !restoredIndex.Contains("GTBoxFontFix"),
            removed.message);

        // 6) MZ 结构（fonts 在根目录、js 在根目录）
        var mz = Path.Combine(root, "FontMz");
        Directory.CreateDirectory(Path.Combine(mz, "fonts"));
        Directory.CreateDirectory(Path.Combine(mz, "js", "plugins"));
        File.WriteAllText(Path.Combine(mz, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(mz, "js", "plugins.js"), "var $plugins = [" + Environment.NewLine + "];");
        var mzGame = new GameEntry
        {
            Id = "test-font-mz", ExePath = Path.Combine(mz, "Game.exe"), RootDir = mz,
            EngineId = "mz", EngineName = "RPG Maker MZ", Title = "FontMz"
        };
        var mzInstall = MvMzFontFix.Install(mzGame, new FontFixOptions
        {
            FontFilePath = File.Exists(cjkFont) ? cjkFont : arial,
            Scale = 1.15
        });
        Check("字体修复：MZ 安装", mzInstall.ok &&
              File.Exists(Path.Combine(mz, "js", "plugins", "GTBoxFontFix.js")) &&
              Directory.EnumerateFiles(Path.Combine(mz, "fonts"), "gtbox-font.*").Any(),
            mzInstall.message);
        var mzPlugin = File.ReadAllText(Path.Combine(mz, "js", "plugins", "GTBoxFontFix.js"));
        Check("字体修复：缩放写法", mzPlugin.Contains("* 1.15"), "1.15");
        MvMzFontFix.Uninstall(mzGame);
    }
}
