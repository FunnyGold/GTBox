using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>G7 Ren'Py emoji/符号备用字体：Segoe Emoji+Symbol复制、FontGroup独立fail-open区段、Remove清理。</summary>
public static partial class SelfTest
{
    private static void TestRenpyEmojiFallback()
    {
        var root = Path.Combine(Path.GetTempPath(), "gtbox-renpy-emoji-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var dir = Path.Combine(root, "game"); Directory.CreateDirectory(dir);
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var srcEmoji = Path.Combine(fonts, "seguiemj.ttf"); var srcSym = Path.Combine(fonts, "seguisym.ttf");
            if (!File.Exists(srcEmoji) || !File.Exists(srcSym)) { Check("Ren'Py Emoji备用：本机Segoe UI Emoji/Symbol存在", false, $"{File.Exists(srcEmoji)}/{File.Exists(srcSym)}"); return; }
            var got = RenpyTranslationOverlay.EnsureEmojiFonts(dir);
            var ed = Path.Combine(dir, RenpyTranslationOverlay.EmojiFontName); var sd = Path.Combine(dir, RenpyTranslationOverlay.SymbolFontName);
            Check("Ren'Py Emoji备用：复制Segoe Emoji/Symbol到game受管文件", got.emoji == RenpyTranslationOverlay.EmojiFontName && got.symbol == RenpyTranslationOverlay.SymbolFontName && File.Exists(ed) && File.Exists(sd),
                $"{got.emoji}/{got.symbol} sizes={(File.Exists(ed) ? new FileInfo(ed).Length : 0)}/{(File.Exists(sd) ? new FileInfo(sd).Length : 0)}");
            File.WriteAllText(Path.Combine(root, "game.exe"), "test");
            var game = new GameEntry { Id = "renpy-emoji-test", RootDir = root, ExePath = Path.Combine(root, "game.exe"), EngineId = "renpy", EngineName = "Ren'Py", Title = "t" };
            var project = new TranslationProject { GameId = game.Id, GameTitle = "t", EngineId = "renpy", SourceLang = "en", TargetLang = "zh-CN",
                Segments = new List<Segment> { new() { Id = "u", File = "rpyc|x.rpa|screens.rpy", Locator = "ui", Original = "Start", Translated = "开始", Kind = "ui" } } };
            var content = RenpyTranslationOverlay.PlanForProject(game, project).Content;
            Check("Ren'Py Emoji备用：FontGroup含独立try/fail-open的emoji与符号区段且保留原CJK/ExtB块",
                content.Contains("_gtbox_fg.add(_gtbox_emoji, 0x1F000, 0x1FAFF)") && content.Contains("_gtbox_fg.add(_gtbox_symbol, 0x2600, 0x27BF)") &&
                content.Contains("_gtbox_has_emoji") && content.Contains("_gtbox_has_symbol") && content.Contains("_gtbox_fg.add(_gtbox_extb, 0x20000, 0x2A6DF)") && content.Contains("_gtbox_fg.add(_gtbox_cjk, 0x2E80, 0x9FFF)"),
                $"len={content.Length}");
            File.WriteAllText(Path.Combine(dir, RenpyTranslationOverlay.FileName), content);
            var rm = RenpyTranslationOverlay.Remove(game);
            Check("Ren'Py Emoji备用：Remove同时删除emoji/符号/ExtB/主字体受管文件", rm.ok && !File.Exists(ed) && !File.Exists(sd) && !File.Exists(Path.Combine(dir, RenpyTranslationOverlay.ExtbFontName)) && !File.Exists(Path.Combine(dir, RenpyTranslationOverlay.CjkFontName)), rm.message);
        }
        catch (Exception ex) { Check("Ren'Py Emoji备用字体自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
    }
}
