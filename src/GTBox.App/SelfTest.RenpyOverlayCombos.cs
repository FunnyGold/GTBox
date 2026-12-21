using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Ren'Py 覆盖层组合：FontGroup/_gtbox_wrap_font 不依赖 say 存在，ui-only/runtime-only 也完整且只生成一次。</summary>
    private static void TestRenpyOverlayCombos()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-renpy-overlay-combos");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(Path.Combine(root, "game"));
            File.WriteAllText(Path.Combine(root, "game.exe"), "MZ");
            var game = new GameEntry { Id = "selftest-renpy-combos", ExePath = Path.Combine(root, "game.exe"), RootDir = root, EngineId = "renpy", EngineName = "Ren'Py", Title = "RenpyCombos" };
            Segment Msg() => new() { Id = "msg", File = "game/script.rpy", Locator = "1", Original = "Hello", Translated = "你好", Kind = "message" };
            Segment Ui() => new() { Id = "ui", File = "rpyc|archive.rpa|screens.rpy", Locator = "ui", Original = "Start", Translated = "开始", Kind = "ui" };
            Segment Rt() => new() { Id = "rt", File = "scripts.rpa|screens.rpy", Locator = "10", Original = "Chapter 1", Translated = "第一章", Kind = "runtime" };
            var combos = new (string name, List<Segment> segs, bool say, bool ui, bool rt, bool any)[]
            {
                ("say-only", new() { Msg() }, true, false, false, true),
                ("ui-only", new() { Ui() }, false, true, false, true),
                ("runtime-only", new() { Rt() }, false, false, true, true),
                ("ui+runtime", new() { Ui(), Rt() }, false, true, true, true),
                ("say+runtime", new() { Msg(), Rt() }, true, false, true, true),
                ("say+ui+runtime", new() { Msg(), Ui(), Rt() }, true, true, true, true),
                ("empty", new(), false, false, false, false),
            };
            var allContent = new StringBuilder();
            foreach (var c in combos)
            {
                var project = new TranslationProject { GameId = game.Id, GameTitle = "Combos", EngineId = "renpy", Segments = c.segs };
                var plan = RenpyTranslationOverlay.PlanForProject(game, project);
                if (!c.any)
                {
                    Check("Ren'Py overlay 组合：empty 无内容无字体定义", !plan.NeedsWrite && plan.TotalEntries == 0 && plan.Content.Length == 0, $"entries={plan.TotalEntries}");
                    continue;
                }
                allContent.AppendLine(plan.Content);
                int fontDefs = plan.Content.Split("def _gtbox_wrap_font").Length - 1;
                bool fontOk = fontDefs == 1 && plan.Content.Contains("_gtbox_string_types = (str, unicode)") && plan.Content.Contains("FontGroup()") &&
                              plan.Content.Contains("gtbox_cjk_font.ttf") && plan.Content.Contains("_gtbox_st.font = _gtbox_wrap_font(_gtbox_of)");
                bool branchOk = plan.SayEntries == (c.say ? 1 : 0) && plan.StringEntries == (c.ui ? 1 : 0) && plan.RuntimeEntries == (c.rt ? 1 : 0) &&
                                plan.Content.Contains("config.say_menu_text_filter = _gtbox_say_filter") == c.say &&
                                plan.Content.Contains("translate None strings:") == c.ui &&
                                plan.Content.Contains("_gtbox_rt_translations = {") == c.rt;
                bool orderOk = !c.rt || plan.Content.IndexOf("def _gtbox_wrap_font", StringComparison.Ordinal) < plan.Content.IndexOf("_gtbox_rt_translations = {", StringComparison.Ordinal);
                Check($"Ren'Py overlay 组合：{c.name} 有 CJK FontGroup/_gtbox_wrap_font 且分支按需", fontOk && branchOk && orderOk,
                    $"say={plan.SayEntries} strings={plan.StringEntries} runtime={plan.RuntimeEntries} fontDefs={fontDefs} fontOk={fontOk} branchOk={branchOk} orderOk={orderOk}");
            }
            var text = allContent.ToString();
            Check("Ren'Py overlay 组合：isinstance 兼容 Ren'Py7/Python2 unicode（无 str-only 判断）",
                !Regex.IsMatch(text, @"isinstance\([^,]+,\s*str\)") && Regex.Matches(text, @"isinstance\((?:text|prompt|_gtbox_of), _gtbox_string_types\)").Count >= 4 &&
                text.Contains("except NameError:") && text.Contains("_gtbox_string_types = (str,)"),
                $"strOnly={Regex.Matches(text, @"isinstance\([^,]+,\s*str\)").Count}");
        }
        catch (Exception ex)
        {
            Check("Ren'Py overlay 组合：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}
