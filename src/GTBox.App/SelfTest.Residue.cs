using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Audit;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>残翻扫描：合成一个 Twine 文件，确认能扫出 JS 片段标题、标签属性与未翻译段。</summary>
    private static void TestResidueScanner(string root)
    {
        var dir = Path.Combine(root, "residue-twine");
        Directory.CreateDirectory(dir);
        var html = Path.Combine(dir, "demo.html");
        File.WriteAllText(html,
            "<tw-storydata name=\"residue\" ifid=\"x\" format=\"SugarCube\" format-version=\"2.0\">" +
            "<tw-passagedata pid=\"1\" name=\"Start\" tags=\"\">Hello there, " +
            "<span title=\"Dog tags are the only money left\">friend</span>.</tw-passagedata>" +
            "<script type=\"twine-javascript\" role=\"script\">K.push('<title>Bathroom</title>');</script>" +
            "</tw-storydata>", new UTF8Encoding(false));

        var game = new GameEntry
        {
            Id = "residue-twine", Title = "Residue", EngineId = "twine", EngineName = "Twine",
            ExePath = html, RootDir = dir
        };
        var project = new TranslationProject
        {
            GameId = game.Id,
            Segments = new List<Segment>
            {
                new() { Original = "Hello there, ", Translated = "你好，" },
                new() { Original = "friend", Translated = "" }
            }
        };

        var report = ResidueScanner.Scan(game, project);
        Check("残翻：扫出 JS 片段里的标题（Bathroom）",
            report.Items.Any(i => i.Text.Contains("Bathroom")), $"共 {report.UnExtractedCount} 条未提取");
        Check("残翻：扫出标签属性文案（Dog tags）",
            report.Items.Any(i => i.Text.Contains("Dog tags")), "");
        Check("残翻：项目里未翻译的段被列出",
            report.UntranslatedCount >= 1, $"未翻译 {report.UntranslatedCount} 条");
        Check("残翻：报告能生成摘要",
            report.Summary().Contains("漏翻检查报告"), report.Summary().Split('\n')[0]);
    }

    /// <summary>Twine 片段/属性：提取 → 回写，标签与选择器不能被改坏。</summary>
    private static void TestTwineMarkup(string root)
    {
        var dir = Path.Combine(root, "twine-markup");
        Directory.CreateDirectory(dir);
        var html = Path.Combine(dir, "demo.html");
        var body = System.Net.WebUtility.HtmlEncode(
            "<span title=\"Dog tags are the only money left\">Hello friend</span>");
        File.WriteAllText(html,
            "<tw-storydata name=\"m\" ifid=\"x\" format=\"SugarCube\" format-version=\"2.0\">" +
            "<tw-passagedata pid=\"1\" name=\"Start\" tags=\"\">" + body + "</tw-passagedata>" +
            "<script type=\"twine-javascript\" role=\"script\">K.push('<title>Bathroom</title>');</script>" +
            "</tw-storydata>", new UTF8Encoding(false));

        var game = new GameEntry
        {
            Id = "twine-markup", Title = "Markup", EngineId = "twine", EngineName = "Twine",
            ExePath = html, RootDir = dir
        };
        var adapter = GTBox.Core.Engines.EngineRegistry.Get("twine");
        var ex = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("Twine 提取：属性文案进项目",
            ex.Segments.Any(s => s.Original.Contains("Dog tags")), $"共 {ex.Segments.Count} 条");
        Check("Twine 提取：片段文本进项目",
            ex.Segments.Any(s => s.Original.Contains("Bathroom")), "");

        var project = new TranslationProject { GameId = game.Id, Segments = ex.Segments };
        foreach (var s in project.Segments)
        {
            if (s.Original.Contains("Dog tags")) s.Translated = "狗牌是仅剩的钱";
            else if (s.Original.Contains("Bathroom")) s.Translated = "浴室";
            else if (s.Original.Contains("Hello friend")) s.Translated = "你好，朋友";
        }
        adapter.Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        var after = File.ReadAllText(html);
        Check("Twine 回写：属性值被替换", after.Contains("狗牌是仅剩的钱"), "");
        Check("Twine 回写：片段标题被替换", after.Contains("<title>浴室</title>"), "");
        Check("Twine 回写：标签结构完好",
            after.Contains("&lt;span") && after.Contains("K.push('") && after.Contains("</title>"), "");
    }

    /// <summary>RGSS Marshal：float 是 'f' + 长度 + ASCII，不是 \0 结尾（v1.78 修）。</summary>
    private static void TestMarshalFloat()
    {
        // 04 08  [ 06  f 08 "1.5"   → 数组 [1.5]
        var raw = new byte[] { 0x04, 0x08, (byte)'[', 0x06, (byte)'f', 0x08, (byte)'1', (byte)'.', (byte)'5' };
        var ok = false;
        string detail = "";
        try
        {
            var doc = GTBox.Core.Rgss.MarshalDocument.Parse(raw);
            ok = doc is not null;
            detail = "解析成功";
        }
        catch (Exception ex) { detail = ex.Message; }
        Check("RGSS Marshal：float 按长度解析（不再扫 \0）", ok, detail);
    }
}
