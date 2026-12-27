using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>G7 Ren'Py ExtB备用字体：复制SimSun-ExtB、FontGroup增补区段/异常fail-open、Remove清理。</summary>
public static partial class SelfTest
{
    private static void TestRenpyExtbFallback()
    {
        var root = Path.Combine(Path.GetTempPath(), "gtbox-renpy-extb-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var dir = Path.Combine(root, "game"); Directory.CreateDirectory(dir);
            var srcPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "simsunb.ttf");
            if (!File.Exists(srcPath)) { Check("Ren'Py ExtB备用：本机SimSun-ExtB存在（测试环境）", false, srcPath); return; }
            var name = RenpyTranslationOverlay.EnsureExtbFont(dir);
            var dst = Path.Combine(dir, RenpyTranslationOverlay.ExtbFontName);
            Check("Ren'Py ExtB备用：EnsureExtbFont复制SimSun-ExtB到game/gtbox_extb_font.ttf", name == RenpyTranslationOverlay.ExtbFontName && File.Exists(dst) && new FileInfo(dst).Length == new FileInfo(srcPath).Length, $"name={name} size={(File.Exists(dst) ? new FileInfo(dst).Length : 0)}");
            File.WriteAllText(Path.Combine(root, "game.exe"), "test");
            var game = new GameEntry { Id = "renpy-extb-test", RootDir = root, ExePath = Path.Combine(root, "game.exe"), EngineId = "renpy", EngineName = "Ren'Py", Title = "t" };
            var project = new TranslationProject { GameId = game.Id, GameTitle = "t", EngineId = "renpy", SourceLang = "en", TargetLang = "zh-CN",
                Segments = new List<Segment> { new() { Id = "u", File = "rpyc|x.rpa|screens.rpy", Locator = "ui", Original = "Start", Translated = "开始", Kind = "ui" } } };
            var content = RenpyTranslationOverlay.PlanForProject(game, project).Content;
            Check("Ren'Py ExtB备用：覆盖层对U+20000–U+2A6DF使用ExtB字体并带异常fail-open",
                content.Contains("_gtbox_fg.add(_gtbox_extb, 0x20000, 0x2A6DF)") && content.Contains("_gtbox_has_extb") && content.Contains("_gtbox_fg.add(_gtbox_cjk, 0x2E80, 0x9FFF)") && content.Contains("except Exception:"),
                $"len={content.Length}");
            File.WriteAllText(Path.Combine(dir, RenpyTranslationOverlay.FileName), content);
            var rm = RenpyTranslationOverlay.Remove(game);
            Check("Ren'Py ExtB备用：Remove同时删除覆盖层与gtbox_extb_font.ttf", rm.ok && !File.Exists(dst) && !File.Exists(Path.Combine(dir, RenpyTranslationOverlay.FileName)), rm.message);
        }
        catch (Exception ex) { Check("Ren'Py ExtB备用字体自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
    }
}
