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
            Check("Ren'Py overlay 组合：FontGroup 追加常见标点/符号安全范围；ExtB仅走可选备用字体安全区段",
                text.Contains("_gtbox_cjk_extra = (") && text.Contains("(0x00B7, 0x00B7)") && text.Contains("(0x00D7, 0x00D7)") &&
                text.Contains("(0x00F7, 0x00F7)") && text.Contains("(0x2018, 0x2019)") && text.Contains("(0x201C, 0x201D)") &&
                text.Contains("(0x2025, 0x2026)") && text.Contains("_gtbox_fg.add(_gtbox_cjk, _gtbox_a, _gtbox_b)") &&
                !text.Contains("0x1F600") && text.Contains("_gtbox_extb") && text.Contains("_gtbox_fg.add(_gtbox_extb, 0x20000, 0x2A6DF)"),
                $"len={text.Length}");
            Check("Ren'Py overlay 组合：样式白名单保留原 14 项并追加 button/label/notify/prompt/history 等",
                text.Contains("\"default\", \"say_dialogue\", \"say_label\", \"say_thought\", \"namebox\", \"namebox_label\", \"input\", \"input_prompt\", \"button_text\", \"choice_button_text\", \"choice_label\", \"nvl_dialogue\", \"notify_text\", \"menu_text\"", StringComparison.Ordinal) &&
                new[] { "text", "button", "label", "label_text", "notify", "prompt", "prompt_text", "history", "history_text", "quick_menu", "tooltip", "menu_item", "nvl_button" }
                    .All(n => text.Contains($"\"{n}\",", StringComparison.Ordinal)),
                "");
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
