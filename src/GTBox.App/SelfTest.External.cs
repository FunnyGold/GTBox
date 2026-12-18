using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestExternal(string root)
    {
        var dir = Path.Combine(root, "external");
        Directory.CreateDirectory(dir);

        // ── CSV：有表头，原文/译文列自动识别 ──
        var csv = "id,source,translation\r\n1,こんにちは,你好\r\n2,\"a, b\",\r\n3,さようなら,\r\n";
        var csvPath = Path.Combine(dir, "a.csv");
        File.WriteAllText(csvPath, csv, new UTF8Encoding(false));
        var doc = ExternalDocument.Load(csvPath);
        Check("外部文件：CSV 识别", doc.Format == ExternalFormat.Csv && doc.Count == 3 &&
              doc.SourceHeader == "source" && doc.TargetHeader == "translation",
            $"{doc.Format} {doc.Count} 条 列={doc.SourceHeader}/{doc.TargetHeader}");
        Check("外部文件：CSV 引号内逗号", doc.Entries[1].Source == "a, b", doc.Entries[1].Source);

        doc.Entries[1].Target = "甲，乙";
        doc.Entries[2].Target = "再见";
        var built = doc.BuildText();
        var rel = ExternalDocument.LoadText(built, ExternalFormat.Csv);
        Check("外部文件：CSV 回写往返", rel.Count == 3 &&
              rel.Entries[1].Target == "甲，乙" && rel.Entries[2].Target == "再见" &&
              rel.Entries[0].Target == "你好",
            "往返一致");
        Check("外部文件：CSV 未改动行保留", rel.Entries[1].Source == "a, b" && rel.Entries[2].Source == "さようなら");

        // ── CSV：无译文列 → 自动新增 ──
        var csv2 = "key,text\r\nk1,おはよう\r\nk2,こんばんは\r\n";
        var doc2 = ExternalDocument.LoadText(csv2, ExternalFormat.Csv);
        doc2.Entries[0].Target = "早上好";
        var built2 = doc2.BuildText();
        var rel2 = ExternalDocument.LoadText(built2, ExternalFormat.Csv);
        Check("外部文件：CSV 自动加译文列", rel2.TargetHeader == "译文" &&
              rel2.Entries[0].Target == "早上好" && rel2.Entries[1].Source == "こんばんは",
            built2.Split('\n')[0].Trim());

        // ── TSV ──
        var tsv = "key\ttext\nk1\tテスト\n";
        var docTsv = ExternalDocument.LoadText(tsv, ExternalFormat.Tsv);
        docTsv.Entries[0].Target = "测试";
        var tsvOut = docTsv.BuildText();
        Check("外部文件：TSV", tsvOut.Contains("k1\tテスト\t测试"), tsvOut.Trim().Replace("\t", "→"));

        // ── JSON 扁平对象 ──
        var json = "{\n  \"a\": \"こんにちは\",\n  \"b\": 42,\n  \"c\": {\"d\": \"さようなら\"}\n}";
        var docJ = ExternalDocument.LoadText(json, ExternalFormat.Json);
        Check("外部文件：JSON 递归取字符串值", docJ.Count == 2, docJ.Count + " 条");
        docJ.Entries[0].Target = "你好";
        var jsonOut = docJ.BuildText();
        Check("外部文件：JSON 回写保留数字与嵌套", jsonOut.Contains("\"b\": 42") &&
              jsonOut.Contains("\"d\": \"さようなら\"") && jsonOut.Contains("你好"),
            jsonOut.Replace("\n", " ").Replace("  ", ""));

        docJ.Entries[1].Target = "再见";
        var jsonOut2 = docJ.BuildText();
        Check("外部文件：JSON 嵌套字段回写", jsonOut2.Contains("\"d\": \"再见\""),
            "嵌套 /c/d 已替换");

        // ── JSON 对象数组（Unity 常见） ──
        var arr = "[{\"id\":\"n1\",\"text\":\"おはよう\"},{\"id\":\"n2\",\"text\":\"こんばんは\"}]";
        var docA = ExternalDocument.LoadText(arr, ExternalFormat.Json);
        Check("外部文件：JSON 对象数组", docA.Count == 2 && docA.Entries[0].Key == "n1",
            docA.Count + " 条 key=" + docA.Entries[0].Key);
        docA.Entries[0].Target = "早上好";
        var arrOut = docA.BuildText();
        Check("外部文件：JSON 数组回写", arrOut.Contains("早上好") && arrOut.Contains("\"id\": \"n2\""),
            arrOut.Replace("\n", " "));

        // ── JSON Lines ──
        var jl = "{\"text\":\"いち\"}\n{\"text\":\"に\"}\n";
        var docJl = ExternalDocument.LoadText(jl, ExternalFormat.JsonLines);
        docJl.Entries[0].Target = "一";
        var jlOut = docJl.BuildText();
        Check("外部文件：JSON Lines", docJl.Count == 2 && jlOut.Contains("一") && jlOut.Contains("に"),
            jlOut.Replace("\n", " | "));

        // ── PO（Godot / Ren'Py） ──
        var po = "# comment\nmsgid \"\"\nmsgstr \"\"\n\nmsgid \"こんにちは\"\nmsgstr \"\"\n\nmsgid \"さようなら\"\nmsgstr \"再见\"\n";
        var docPo = ExternalDocument.LoadText(po, ExternalFormat.Po);
        Check("外部文件：PO 解析", docPo.Count == 2 && docPo.Entries[0].Source == "こんにちは",
            docPo.Count + " 条");
        docPo.Entries[0].Target = "你好";
        var poOut = docPo.BuildText();
        Check("外部文件：PO 回写", poOut.Contains("msgstr \"你好\"") && poOut.Contains("msgstr \"再见\"") &&
              poOut.Contains("# comment"),
            "保留注释与已有译文");

        // ── 纯文本 ──
        var txt = "こんにちは\n\nさようなら\n";
        var docT = ExternalDocument.LoadText(txt, ExternalFormat.Text);
        Check("外部文件：纯文本跳过空行", docT.Count == 2, docT.Count + " 条");
        docT.Entries[0].Target = "你好";
        var txtOut = docT.BuildText();
        Check("外部文件：纯文本回写保持行号", txtOut.Split('\n')[0] == "你好" && txtOut.Split('\n')[2] == "さようなら",
            "行序一致");

        // ── 编码：Shift-JIS 文件读得出来 ──
        EncodingHelper.Register();
        var sjisPath = Path.Combine(dir, "sjis.txt");
        File.WriteAllBytes(sjisPath, Encoding.GetEncoding(932).GetBytes("こんにちは\r\nさようなら\r\n"));
        var sjisDoc = ExternalDocument.Load(sjisPath);
        Check("外部文件：Shift-JIS 自动识别", sjisDoc.Count == 2 && sjisDoc.Entries[0].Source == "こんにちは",
            sjisDoc.Entries[0].Source);

        // ── 不支持/空文件不崩 ──
        var emptyDoc = ExternalDocument.LoadText("", ExternalFormat.Csv);
        Check("外部文件：空文件不崩", emptyDoc.Count == 0);

        try { Directory.Delete(dir, true); } catch { }
    }
}
