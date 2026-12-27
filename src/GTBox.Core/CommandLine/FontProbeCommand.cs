using System.IO;
using System.Text;
using GTBox.Core.Fonts;

namespace GTBox.Core.CommandLine;

/// <summary>G7 字体缺字诊断 CLI：只读字体 cmap + 文本，报告缺失/无法判断的 Unicode 码点。</summary>
public static class FontProbeCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        if (!o.TryGetValue("font", out var fontPath) || string.IsNullOrWhiteSpace(fontPath) || !File.Exists(fontPath))
        {
            Console.WriteLine("用法：fontprobe --font <字体.ttf|.otf|.ttc> [--text <文字> | --text-file <UTF8文件> | --sample]");
            Console.WriteLine("  --text 给出待检查文本；--text-file 读取 UTF-8 文本；都不给或 --sample 用内置常用/生僻/假名/符号/emoji 样本。");
            Console.WriteLine("  只读 cmap 覆盖（TTF/OTF/TTC首face，cmap format4/12/6）；不判断实际渲染、字体许可、图集或排版裁切。退出码：0全有字形；2有缺失/无法判断；1参数/字体读取失败。");
            return 1;
        }
        string text;
        try
        {
            if (o.TryGetValue("text-file", out var tf) && !string.IsNullOrWhiteSpace(tf)) text = File.ReadAllText(tf, Encoding.UTF8);
            else if (o.TryGetValue("text", out var tx) && !string.IsNullOrWhiteSpace(tx) && tx != "true") text = tx;
            else text = FontCoverageProbe.DefaultSample;
        }
        catch (Exception ex) { Console.WriteLine("读取待检查文本失败：" + ex.Message); return 1; }
        var r = FontCoverageProbe.Probe(fontPath, text);
        if (r is null) { Console.WriteLine("无法读取字体或不是支持的 sfnt/TTF/OTF/TTC：" + fontPath); return 1; }
        Console.Write(FontCoverageProbe.Describe(r));
        return r.MissingCount == 0 && r.UnknownCount == 0 ? 0 : 2;
    }
}
