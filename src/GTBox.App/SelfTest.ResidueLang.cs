using System.IO;
using GTBox.Core;
using GTBox.Core.Audit;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>
/// 残翻扫描的两件事：
/// ① 语言门槛：Twine 的标签属性 / JS 拼的 HTML 片段，只要是任何有字母的语言（假名/西里尔…）就要报。
/// ② 已应用过译文的项目：原文已经是中文的条目不算「未翻译」（否则会报出上万条噪音）。
/// </summary>
public static partial class SelfTest
{
    private static void TestResidueLangCoverage(string root)
    {
        var dir = Path.Combine(root, "ResidueLang");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);

        var html = Path.Combine(dir, "game.html");
        File.WriteAllText(html, """
        <!DOCTYPE html><html><head><title>ResidueLang</title></head><body>
        <tw-storydata name="ResidueLang" startnode="1" creator="Twine" creator-version="2.10.0" format="SugarCube" format-version="2.37.3" ifid="X" options="" tags="" zoom="1" hidden>
        <script role="script" id="twine-user-script" type="text/twine-javascript">
        var frag = '<div>Привет мир</div>';
        </script>
        <tw-passagedata pid="1" name="Start" tags="" position="100,100" size="100,100">&lt;h2&gt;Start&lt;/h2&gt;
        &lt;span title=&quot;そうですね&quot;&gt;ok&lt;/span&gt;
        </tw-passagedata>
        </tw-storydata></body></html>
        """, new System.Text.UTF8Encoding(false));

        var game = new GameEntry
        {
            Id = "residue-lang", RootDir = dir, ExePath = html,
            EngineId = "twine", EngineName = "Twine", Title = "ResidueLang"
        };

        ResidueReport report;
        try { report = ResidueScanner.Scan(game, null); }
        catch (Exception ex) { Check("残翻扫描：语言覆盖（能跑起来）", false, ex.Message); return; }

        var texts = report.Items.Select(i => i.Text).ToList();
        Check("残翻扫描：纯假名的标签属性要报「未提取」",
            texts.Any(t => t.Contains("そうですね")),
            string.Join(" | ", texts.Take(6)));
        Check("残翻扫描：西里尔文的 JS 片段要报「未提取」",
            texts.Any(t => t.Contains("Привет")),
            string.Join(" | ", texts.Take(6)));

        // ② 项目里"原文已是中文"的条目不算未翻译
        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = "ResidueLang", EngineId = "twine",
            Segments = new List<Segment>
            {
                new() { File = "x", Locator = "a", Original = "谁活下来了？", Kind = "text" },
                new() { File = "x", Locator = "b", Original = "没人能说清楚它从哪里开始。", Kind = "text" },
                new() { File = "x", Locator = "c", Original = "Where did it begin?", Kind = "text" },
            }
        };
        ResidueReport withProject;
        try { withProject = ResidueScanner.Scan(game, project); }
        catch (Exception ex) { Check("残翻扫描：带项目（能跑起来）", false, ex.Message); return; }

        Check("残翻扫描：原文已是中文的条目不算「未翻译」",
            withProject.UntranslatedCount == 1,
            $"未翻译 {withProject.UntranslatedCount} 条（应为 1，只有英文那条）");
        Check("残翻扫描：会提示有多少条原文已是中文",
            withProject.Warnings.Any(w => w.Contains("已是中文")),
            string.Join(" | ", withProject.Warnings.Take(3)));
    }
}
