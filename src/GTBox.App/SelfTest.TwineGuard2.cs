using System.IO;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>v1.69.11：控件字符串守卫加强（$qa/$/计算键/共享常量）。</summary>
    private static void TestTwineGuardV2()
    {
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "selftest-twine-guard2");
            Directory.CreateDirectory(dir);
            var html = Path.Combine(dir, "g.html");
            File.WriteAllText(html, """
            <tw-storydata name="G2" format="SugarCube" format-version="2.37.3">
            <script role="script" id="twine-user-script" type="text/twine-javascript">
            function q(s, r) { return (r || document).querySelector(s); }
            function qa(s, r) { return Array.prototype.slice.call((r || document).querySelectorAll(s)); }
            var acts = qa('button, a, select, input', root);
            var byKey = map['Deep night'];
            var t = T.period(c);
            function period(h) { if (h < 4) return 'Deep night'; return 'Morning'; }
            var cls = 'scene-toggle';
            el.className = cls;
            el.addEventListener('click', fn);
            say('The road is long, traveler.');
            </script>
            <tw-passagedata pid="1" name="Start" tags="" position="0,0" size="0,0">Safe prose.</tw-passagedata>
            </tw-storydata>
            """, new System.Text.UTF8Encoding(false));

            var game = new GameEntry { Id = "selftest-twine-guard2", Title = "G2", EngineId = "twine", ExePath = html, RootDir = dir };
            var extract = new TwineAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
            var originals = extract.Segments.Select(s => s.Original).ToList();

            Check("Twine守卫2：$qa(...) 选择器不进提取",
                !originals.Any(o => o.Contains("button, a, select, input")),
                string.Join(" / ", originals));
            Check("Twine守卫2：共享常量（别处作为对象键）整条都不翻",
                !originals.Contains("Deep night"),
                string.Join(" / ", originals));
            Check("Twine守卫2：真正的文案仍然提取",
                originals.Contains("The road is long, traveler.") && originals.Contains("Safe prose."),
                string.Join(" / ", originals));

            // 写回：旧项目里存了这些译文也不能替换进去
            var project = new TranslationProject
            {
                GameId = game.Id, GameTitle = "G2", EngineId = "twine",
                Segments = new List<Segment>
                {
                    new() { Original = "button, a, select, input", Translated = "按钮，a，选择，输入" },
                    new() { Original = "Deep night", Translated = "深夜" },
                    new() { Original = "The road is long, traveler.", Translated = "路很长，旅人。" }
                }
            };
            var patch = new TwineAdapter().Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
            var after = File.ReadAllText(html);
            Check("Twine守卫2：写回跳过控件串，只替换真文案",
                after.Contains("qa('button, a, select, input'") &&
                after.Contains("'Deep night'") &&
                after.Contains("路很长，旅人。") &&
                patch.ValuesChanged == 1,
                $"替换 {patch.ValuesChanged} 处");

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("Twine守卫2：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
