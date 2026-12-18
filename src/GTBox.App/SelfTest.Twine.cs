using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Twine / SugarCube：词法、解析、提取、写回。</summary>
    private static void TestTwine()
    {
        try
        {
            // 1) JS 词法：正则里的引号不能把后面的字符串带偏
            const string js = "var a = 'hello there'; var re = /['\"]/g; var b = \"second one\"; var t = `tpl ${ x } tail`;";
            var lits = JsLiterals.Scan(js);
            var values = lits.Select(l => l.Value).ToList();
            Check("Twine：JS 词法能跨过正则/模板串",
                values.Contains("hello there") && values.Contains("second one") && values.Count == 2,
                string.Join(" | ", values));

            // 2) 转义往返
            var escaped = TwineDocument.EscapeJs("引号\"和'斜杠\\换行\n", '"');
            var back = JsLiterals.Scan("\"" + escaped + "\"");
            Check("Twine：JS 字符串转义往返",
                back.Count == 1 && back[0].Value == "引号\"和'斜杠\\换行\n", escaped);

            // 3) 解析 + 提取 + 写回（合成一个 SugarCube 文件）
            var fixture = """
            <!DOCTYPE html><html><head><title>Fixture</title></head><body>
            <tw-storydata name="Fixture" startnode="1" creator="Twine" creator-version="2.10.0" format="SugarCube" format-version="2.37.3" ifid="X" options="" tags="" zoom="1" hidden>
            <style role="stylesheet" id="twine-user-stylesheet" type="text/twine-css">.a{color:red}</style>
            <script role="script" id="twine-user-script" type="text/twine-javascript">
            // 注释里的 '单引号' 不能算字符串
            var greeting = "Welcome to the wastes, traveler.";
            var re = /['"]/g;
            var after = 'This line comes after a regex.';
            </script>
            <tw-passagedata pid="1" name="Start" tags="" position="100,100" size="100,100">&lt;h2&gt;The Depot&lt;/h2&gt;
            &lt;&lt;if $alive&gt;&gt;You made it through the night.&lt;&lt;/if&gt;&gt;
            &lt;a href="#"&gt;Go north&lt;/a&gt;</tw-passagedata>
            <tw-passagedata pid="2" name="Code" tags="script" position="100,200" size="100,100">console.log('not prose at all');</tw-passagedata>
            </tw-storydata></body></html>
            """;
            var dir = Path.Combine(AppPaths.DataDir, "selftest-twine");
            Directory.CreateDirectory(dir);
            var html = Path.Combine(dir, "fixture.html");
            File.WriteAllText(html, fixture, new System.Text.UTF8Encoding(false));

            var game = new GameEntry
            {
                Id = "selftest-twine", Title = "Fixture", EngineId = "twine",
                ExePath = html, RootDir = dir
            };

            var extract = new TwineAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
            var originals = extract.Segments.Select(s => s.Original).ToList();
            Check("Twine：提取 passage 文案与脚本字符串",
                originals.Contains("Welcome to the wastes, traveler.") &&
                originals.Contains("This line comes after a regex.") &&
                originals.Contains("You made it through the night.") &&
                originals.Contains("Go north") &&
                !originals.Any(o => o.Contains("not prose at all")),
                $"{extract.Segments.Count} 条：" + string.Join(" / ", originals.Take(6)));

            // 安全：正文里带内联 <script> 的段落，写回时必须跳过而不是重新编码（否则语义会变）
            var risky = """
            <tw-storydata name="Risky" format="SugarCube" format-version="2.37.3">
            <tw-passagedata pid="1" name="Safe" tags="" position="0,0" size="0,0">This is safe prose to translate.</tw-passagedata>
            <tw-passagedata pid="2" name="Inline" tags="" position="0,0" size="0,0">A line of prose
            &lt;script&gt;alert(1)&lt;/script&gt;
            more prose here</tw-passagedata>
            </tw-storydata>
            """;
            var riskyPath = Path.Combine(dir, "risky.html");
            File.WriteAllText(riskyPath, risky, new System.Text.UTF8Encoding(false));
            var riskyGame = new GameEntry { Id = "selftest-twine-risky", Title = "Risky", EngineId = "twine", ExePath = riskyPath, RootDir = dir };
            var riskyProject = new TranslationProject
            {
                GameId = riskyGame.Id, GameTitle = "Risky", EngineId = "twine",
                Segments = new List<Segment>
                {
                    new() { Original = "This is safe prose to translate.", Translated = "这是安全的译文。" },
                    new() { Original = "A line of prose", Translated = "一行正文" }
                }
            };
            var riskyPatch = new TwineAdapter().Apply(riskyGame, riskyProject, new PatchOptions { CreateBackup = true }, null, CancellationToken.None);
            var riskyAfter = File.ReadAllText(riskyPath);
            Check("Twine：正文含内联 <script> 的段落会跳过并提醒",
                riskyAfter.Contains("这是安全的译文。") &&
                riskyAfter.Contains("A line of prose") &&          // 有内联 script 的段落保持原样
                riskyPatch.Warnings.Any(w => w.Contains("内联 <script>")),
                string.Join(" | ", riskyPatch.Warnings.Take(2)));

            // 写回
            var project = new TranslationProject
            {
                GameId = game.Id, GameTitle = game.Title, EngineId = "twine",
                Segments = extract.Segments.Select(s => new Segment
                {
                    Original = s.Original,
                    Translated = "【译】" + s.Original
                }).ToList()
            };
            var patch = new TwineAdapter().Apply(game, project, new PatchOptions { CreateBackup = true }, null, CancellationToken.None);
            var after = File.ReadAllText(html);
            var doc2 = TwineDocument.Parse(after);
            Check("Twine：写回后结构完好、译文落盘",
                patch.ValuesChanged > 0 &&
                doc2 is not null && doc2.Passages.Count == 2 &&
                after.Contains("【译】Welcome to the wastes, traveler.") &&
                after.Contains("【译】You made it through the night.") &&
                after.Contains("console.log('not prose at all');") &&      // script 标签的 passage 不动
                after.Contains("var re = /['\"]/g;"),                       // 正则原样保留
                $"{patch.ValuesChanged} 处 / {patch.Summary}");

            Check("Twine：检测能认出单文件 HTML", EngineDetector.Detect(html).EngineId == "twine",
                EngineDetector.Detect(html).Reason);

            // 8) 控件字符串守卫：选择器/class/事件/对象键/枚举比较不能被当文案
            var guarded = """
            <tw-storydata name="Guard" format="SugarCube" format-version="2.37.3">
            <script role="script" id="twine-user-script" type="text/twine-javascript">
            var sel = document.querySelectorAll('button, a, select, input');
            el.className = 'ash-btn r-go';
            el.addEventListener('click', fn);
            var map = { 'Deep night': 'night', 'Blood moon': 'night' };
            if (mode === 'Start') { say('Welcome to the wastes, traveler.'); }
            var html = '<div class="panel">x</div>';
            </script>
            <tw-passagedata pid="1" name="Start" tags="" position="0,0" size="0,0">Safe prose here.</tw-passagedata>
            </tw-storydata>
            """;
            var guardPath = Path.Combine(dir, "guard.html");
            File.WriteAllText(guardPath, guarded, new System.Text.UTF8Encoding(false));
            var guardGame = new GameEntry { Id = "selftest-twine-guard", Title = "Guard", EngineId = "twine", ExePath = guardPath, RootDir = dir };
            var guardExtract = new TwineAdapter().Extract(guardGame, new ExtractionOptions(), null, CancellationToken.None);
            var guardOriginals = guardExtract.Segments.Select(s => s.Original).ToList();
            Check("Twine：控件字符串（选择器/class/事件/键名/枚举）不进提取",
                guardOriginals.Contains("Welcome to the wastes, traveler.") &&
                !guardOriginals.Any(o => o.Contains("button, a") || o.Contains("ash-btn") ||
                                         o == "click" || o == "Deep night" || o == "Start" || o.Contains("<div")),
                $"{guardExtract.Segments.Count} 条：{string.Join(" / ", guardOriginals)}");
            Check("Twine：提取摘要会说明跳过了代码字符串", guardExtract.Summary.Contains("跳过"), guardExtract.Summary);

            // 9) 写回也要守：旧项目里存了选择器译文也不能替换进文件
            var legacyProject = new TranslationProject
            {
                GameId = guardGame.Id, GameTitle = "Guard", EngineId = "twine",
                Segments = new List<Segment>
                {
                    new() { Original = "button, a, select, input", Translated = "按钮，a，选择，输入" },
                    new() { Original = "Welcome to the wastes, traveler.", Translated = "欢迎来到废土，旅人。" }
                }
            };
            var guardPatch = new TwineAdapter().Apply(guardGame, legacyProject, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
            var guardAfter = File.ReadAllText(guardPath);
            Check("Twine：写回时跳过控件字符串（旧项目也安全）",
                guardAfter.Contains("document.querySelectorAll('button, a, select, input')") &&
                guardAfter.Contains("欢迎来到废土，旅人。") && guardPatch.ValuesChanged == 1,
                $"替换 {guardPatch.ValuesChanged} 处");

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("Twine：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
