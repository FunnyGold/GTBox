using System.Text;

namespace GTBox.Core.Fonts;

/// <summary>G7 缺字探针结果：按 Unicode 码点去重统计只读 cmap 覆盖；不代表实际渲染/布局/图集结果。</summary>
public sealed record FontCoverageReport(
    string FontPath,
    string FamilyHint,
    int TotalCodepoints,
    int PresentCount,
    int MissingCount,
    int UnknownCount,
    IReadOnlyList<int> MissingCodepoints,
    IReadOnlyList<int> UnknownCodepoints);

public static class FontCoverageProbe
{
    /// <summary>内置样本文本：常用/生僻汉字、标点、假名、符号、emoji 与占位符。</summary>
    public const string DefaultSample =
        "永国体中文测试，。！？：；（）【】「」～" +
        "𠮷𠀀𪚥㐀㐁龘靐齉爩鱻麤灪籲" +
        "あいうえおアイウエオ" +
        "→←↑↓★☆✓✔…—©®™" +
        "😀🎮" +
        "▯□";

    public static IReadOnlyList<int> UniqueCodepoints(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var seen = new HashSet<int>();
        var list = new List<int>();
        for (var i = 0; i < text.Length; i++)
        {
            int cp;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                cp = char.ConvertToUtf32(text[i], text[i + 1]);
                i++;
            }
            else if (char.IsSurrogate(text[i])) continue;
            else cp = text[i];
            if (cp < 0x20 || (cp >= 0x7F && cp <= 0x9F)) continue; // C0/C1 控制字符不作为缺字
            if (seen.Add(cp)) list.Add(cp);
        }
        return list;
    }

    public static FontCoverageReport? Probe(string fontPath, string text)
    {
        var font = TrueTypeFont.Load(fontPath);
        if (font is null) return null;
        var cps = UniqueCodepoints(text);
        var missing = new List<int>();
        var unknown = new List<int>();
        var present = 0;
        foreach (var cp in cps)
        {
            var has = font.HasGlyph(cp);
            if (has == true) present++;
            else if (has == false) missing.Add(cp);
            else unknown.Add(cp);
        }
        return new FontCoverageReport(fontPath, font.FamilyHint, cps.Count, present, missing.Count, unknown.Count, missing, unknown);
    }

    public static string Describe(FontCoverageReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"字体：{r.FontPath}");
        if (!string.IsNullOrWhiteSpace(r.FamilyHint)) sb.AppendLine($"字体族提示：{r.FamilyHint}");
        sb.AppendLine($"唯一码点：{r.TotalCodepoints}；有字形：{r.PresentCount}；缺失：{r.MissingCount}；无法判断：{r.UnknownCount}");
        static string Fmt(int cp)
        {
            var s = char.ConvertFromUtf32(cp);
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(s, 0).ToString();
            return $"U+{cp:X4}{(cp <= 0xFFFF ? " " + s : "")}（{cat}）";
        }
        if (r.MissingCount > 0) sb.AppendLine("缺失码点：" + string.Join(" ", r.MissingCodepoints.Select(Fmt)));
        if (r.UnknownCount > 0) sb.AppendLine("无法判断码点：" + string.Join(" ", r.UnknownCodepoints.Select(Fmt)));
        return sb.ToString();
    }
}

/// <summary>候选字体对被探针判缺码点的覆盖度（仅cmap只读；一个码点可能仍需多个字体组合覆盖）。</summary>
public sealed record FontFallbackCoverage(
    string FontPath,
    string FamilyHint,
    int CoveredCount,
    int MissingCount,
    IReadOnlyList<int> MissingCodepoints);

public static class FontFallbackFinder
{
    /// <summary>扫描给定候选字体（通常为Windows Fonts目录），优先返回覆盖缺失码点更多的字体；忽略不可读/无效者。</summary>
    public static IReadOnlyList<FontFallbackCoverage> FindFallbacks(
        IReadOnlyList<int> missingCodepoints,
        IEnumerable<string> candidateFontPaths,
        string? excludeFontPath = null)
    {
        if (missingCodepoints is null || missingCodepoints.Count == 0) return Array.Empty<FontFallbackCoverage>();
        var list = new List<FontFallbackCoverage>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in candidateFontPaths)
        {
            if (string.IsNullOrWhiteSpace(path) || !seen.Add(path)) continue;
            if (!string.IsNullOrWhiteSpace(excludeFontPath) && string.Equals(path, excludeFontPath, StringComparison.OrdinalIgnoreCase)) continue;
            TrueTypeFont? font;
            try { if (!File.Exists(path) || new FileInfo(path).Length > 80L * 1024 * 1024) continue; font = TrueTypeFont.Load(path); }
            catch { continue; }
            if (font is null) continue;
            var covered = 0;
            var remaining = new List<int>();
            foreach (var cp in missingCodepoints)
            {
                if (font.HasGlyph(cp) == true) covered++;
                else remaining.Add(cp);
            }
            if (covered > 0)
                list.Add(new FontFallbackCoverage(path, font.FamilyHint, covered, remaining.Count, remaining));
        }
        return list.OrderByDescending(x => x.CoveredCount).ThenBy(x => x.MissingCount).ThenBy(x => x.FamilyHint, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.FontPath, StringComparer.OrdinalIgnoreCase).ToList();
    }
}

/// <summary>G7诊断的稳定JSON投影：码点用 U+XXXX 字符串，便于CLI/脚本/报告消费。</summary>
public static class FontProbeJson
{
    public static string Serialize(FontCoverageReport report, IReadOnlyList<FontFallbackCoverage>? fallbacks = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        var coverage = new Dictionary<string, object?>
        {
            ["fontPath"] = report.FontPath,
            ["familyHint"] = report.FamilyHint,
            ["totalCodepoints"] = report.TotalCodepoints,
            ["presentCount"] = report.PresentCount,
            ["missingCount"] = report.MissingCount,
            ["unknownCount"] = report.UnknownCount,
            ["missingCodepoints"] = report.MissingCodepoints.Select(Hex).ToArray(),
            ["unknownCodepoints"] = report.UnknownCodepoints.Select(Hex).ToArray(),
        };
        if (fallbacks is not null)
            coverage["fallbackCandidates"] = fallbacks.Select(f => new Dictionary<string, object?>
            {
                ["fontPath"] = f.FontPath,
                ["familyHint"] = f.FamilyHint,
                ["coveredCount"] = f.CoveredCount,
                ["missingCount"] = f.MissingCount,
                ["missingCodepoints"] = f.MissingCodepoints.Select(Hex).ToArray(),
            }).ToArray();
        return System.Text.Json.JsonSerializer.Serialize(coverage, new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    private static string Hex(int cp) => "U+" + cp.ToString("X4");
}
