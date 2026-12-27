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
            Console.WriteLine("用法：fontprobe --font <字体.ttf|.otf|.ttc|Godot字体.fontdata> [--text <文字> | --text-file <UTF8文件> | --sample] [--find-fallbacks] [--json]");
            Console.WriteLine("  --text 给出待检查文本；--text-file 读取 UTF-8 文本；都不给或 --sample 用内置常用/生僻/假名/符号/emoji 样本。");
            Console.WriteLine("  --find-fallbacks：扫描本机Windows Fonts，列出可能补齐缺失码点的候选字体（Top 12，可能需多个字体组合，只读cmap建议，不代表已接回退链）。");
            Console.WriteLine("  Godot .fontdata（RSCC 分块zstd / RSRC 内嵌资源）会自动只读解包并提取内嵌sfnt；不改原文件。");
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
        if (r is null) { Console.WriteLine("无法读取字体或不是支持的 sfnt/TTF/OTF/TTC/Godot .fontdata：" + fontPath); return 1; }
        var wantJson = o.ContainsKey("json");
        var wantFallbacks = o.ContainsKey("find-fallbacks") && r.MissingCodepoints.Count > 0;
        IReadOnlyList<FontFallbackCoverage>? ranked = null;
        if (wantFallbacks)
        {
            try
            {
                var fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                var candidates = Directory.EnumerateFiles(fontsDir)
                    .Where(p => p.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".otf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase));
                ranked = FontFallbackFinder.FindFallbacks(r.MissingCodepoints, candidates, fontPath).Take(12).ToList();
            }
            catch (Exception ex) { if (!wantJson) Console.WriteLine("扫描备用字体失败：" + ex.Message); }
        }
        if (wantJson)
        {
            Console.WriteLine(FontProbeJson.Serialize(r, ranked));
            return r.MissingCount == 0 && r.UnknownCount == 0 ? 0 : 2;
        }
        Console.Write(FontCoverageProbe.Describe(r));
        if (wantFallbacks)
        {
            if (ranked is null || ranked.Count == 0) Console.WriteLine("备用字体候选：未找到能覆盖任何缺失码点的本机字体（只读cmap扫描）。");
            else
            {
                Console.WriteLine($"备用字体候选（只读cmap，共{ranked.Count}个Top项；可能需组合）：");
                foreach (var f in ranked)
                    Console.WriteLine($"  {f.FamilyHint}（{Path.GetFileName(f.FontPath)}）：覆盖缺失 {f.CoveredCount}/{r.MissingCodepoints.Count}，仍缺 {f.MissingCount}");
            }
        }
        return r.MissingCount == 0 && r.UnknownCount == 0 ? 0 : 2;
    }
}
