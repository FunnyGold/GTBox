using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// 原生比例启动（v1.84.68）：以前按面板比例启动（面板接近方形 → 16:9 游戏被压扁）。
/// 现在按游戏设计比例启动，并在面板里等比居中。
/// </summary>
public static partial class SelfTest
{
    private static void TestDesignAspect(string root)
    {
        try
        {
            // ① 16:9 放进近方形面板：宽度占满、高度按比例（不再拉满整块面板）
            var (w, h) = EmbedDisplay.FitAspect(16.0 / 9, 802, 749);
            Check("原生比例：16:9 放进 802×749 面板 → 802×451",
                w == 802 && h == 451, $"{w}×{h}");

            // ② 面板很宽时高度占满、宽度按比例
            var (w2, h2) = EmbedDisplay.FitAspect(4.0 / 3, 1920, 700);
            Check("原生比例：4:3 放进 1920×700 → 933×700",
                h2 == 700 && Math.Abs(w2 - 933) <= 1, $"{w2}×{h2}");

            // ③ 比例名解析
            Check("原生比例：名字解析 16:9 / 4:3 / 16:10 / 21:9",
                Math.Abs(EmbedDisplay.AspectByName("16:9") - 16.0 / 9) < 0.001 &&
                Math.Abs(EmbedDisplay.AspectByName("4:3") - 4.0 / 3) < 0.001 &&
                Math.Abs(EmbedDisplay.AspectByName("16:10") - 1.6) < 0.001 &&
                Math.Abs(EmbedDisplay.AspectByName("21:9") - 21.0 / 9) < 0.001,
                "ok");
            Check("原生比例：未知名字返回 0（调用方回落 16:9）",
                EmbedDisplay.AspectByName("瞎写") == 0 && EmbedDisplay.AspectByName(null) == 0, "0");

            // ④ MV/MZ：从 package.json 读窗口尺寸
            var dir = Path.Combine(root, "MvAspect");
            Directory.CreateDirectory(Path.Combine(dir, "www"));
            File.WriteAllText(Path.Combine(dir, "www", "package.json"),
                """{"name":"x","window":{"width":816,"height":624}}""");
            var mvGame = new GameEntry
            {
                Id = "mv-aspect", Title = "MV", EngineId = "mv", EngineName = "MV",
                RootDir = dir, ExePath = Path.Combine(dir, "Game.exe")
            };
            var aspect = EmbedDisplay.DetectDesignAspect("mv", mvGame.RootDir, mvGame.ExePath);
            Check("原生比例：MV 从 package.json 读到 816×624",
                Math.Abs(aspect - 816.0 / 624) < 0.01, aspect.ToString("0.000"));

            // ⑤ 读不到就是 0（不瞎猜）
            var noPkg = Path.Combine(root, "NoPkg");
            Directory.CreateDirectory(noPkg);
            Check("原生比例：没有 package.json 时返回 0",
                EmbedDisplay.DetectDesignAspect("mv", noPkg, Path.Combine(noPkg, "Game.exe")) == 0, "0");
            Check("原生比例：其它引擎默认返回 0",
                EmbedDisplay.DetectDesignAspect("renpy", noPkg, Path.Combine(noPkg, "g.exe")) == 0, "0");

            try { Directory.Delete(dir, true); } catch { }
            try { Directory.Delete(noPkg, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("原生比例：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
