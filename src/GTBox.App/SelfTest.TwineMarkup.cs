using System.IO;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>v1.69.12：拼接式 HTML 片段（&lt;button … data-k=" + key + "）不能被翻。</summary>
    private static void TestTwineMarkupGuard()
    {
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "selftest-twine-markup");
            Directory.CreateDirectory(dir);
            var html = Path.Combine(dir, "m.html");
            File.WriteAllText(html, """
            <tw-storydata name="M" format="SugarCube" format-version="2.37.3">
            <script role="script" id="twine-user-script" type="text/twine-javascript">
            var key = 'welcome';
            out += ' data-k="' + key + '"><b>' + esc(h[0]) + '.</b> ' + esc(h[1]) +
                   '<button type="button" class="mini hint-x" data-k="' + key + '">Got it</button></div>';
            var bubble = '<div class="tip"><button type="button">Got it</button></div>';
            say('A real sentence to translate.');
            </script>
            <tw-passagedata pid="1" name="Start" tags="" position="0,0" size="0,0">Safe prose.</tw-passagedata>
            </tw-storydata>
            """, new System.Text.UTF8Encoding(false));

            var game = new GameEntry { Id = "selftest-twine-markup", Title = "M", EngineId = "twine", ExePath = html, RootDir = dir };
            var extract = new TwineAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
            var originals = extract.Segments.Select(s => s.Original).ToList();

            Check("Twine 片段：文本节点进提取，但不含标记",
                !originals.Any(o => o.Contains("<") || o.Contains("data-k=")) &&
                originals.Contains("Got it") && originals.Contains("A real sentence to translate."),
                string.Join(" / ", originals));
            Check("Twine 片段：真文案仍然提取",
                originals.Contains("A real sentence to translate.") && originals.Contains("Safe prose."),
                string.Join(" / ", originals));

            var project = new TranslationProject
            {
                GameId = game.Id, GameTitle = "M", EngineId = "twine",
                Segments = new List<Segment>
                {
                    new() { Original = "Got it", Translated = "知道了" },
                    new() { Original = "<button type=\"button\" class=\"mini hint-x\" data-k=\"", Translated = "<按钮 class=\"迷你 提示-x\"" }
                }
            };
            var patch = new TwineAdapter().Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
            var after = File.ReadAllText(html);
            Check("Twine 片段：只替换文本，标记与属性不动",
                after.Contains("class=\"mini hint-x\"") && after.Contains("data-k=") &&
                after.Contains(">知道了</button>") && patch.ValuesChanged >= 1,
                $"替换 {patch.ValuesChanged} 处");

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("Twine标记守卫：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
