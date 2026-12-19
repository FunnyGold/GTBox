using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Audit;

public enum ResidueKind
{
    /// <summary>引擎能提取、但项目里没有（新增文本/片段/属性）。</summary>
    UnExtracted,
    /// <summary>项目里有、但还没译文。</summary>
    Untranslated,
    /// <summary>引擎自己解析失败，文字根本没进入提取。</summary>
    ParseFailed
}

public sealed record ResidueItem(ResidueKind Kind, string Text, string Location, string Note);

public sealed class ResidueReport
{
    public string GameId { get; set; } = "";
    public string Title { get; set; } = "";
    public string EngineId { get; set; } = "";
    public int ProjectSegments { get; set; }
    public int ProjectTranslated { get; set; }
    public int FreshExtracted { get; set; }
    public int FilesScanned { get; set; }
    public List<ResidueItem> Items { get; } = new();
    public List<string> Warnings { get; } = new();

    public int UnExtractedCount => Items.Count(i => i.Kind == ResidueKind.UnExtracted);
    public int UntranslatedCount => Items.Count(i => i.Kind == ResidueKind.Untranslated);
    public int ParseFailedCount => Items.Count(i => i.Kind == ResidueKind.ParseFailed);

    public string Summary()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"漏翻检查报告：{Title}（{EngineId}）");
        sb.AppendLine($"  项目：{ProjectSegments} 段，已译 {ProjectTranslated} 段；本次重新提取 {FreshExtracted} 段（{FilesScanned} 个文件）");
        sb.AppendLine($"  未提取 {UnExtractedCount} 条 / 未翻译 {UntranslatedCount} 条 / 解析失败 {ParseFailedCount} 条");
        foreach (var group in Items.GroupBy(i => i.Kind))
        {
            var label = group.Key switch
            {
                ResidueKind.UnExtracted => "未提取",
                ResidueKind.Untranslated => "未翻译",
                _ => "解析失败"
            };
            sb.AppendLine($"  [{label}]");
            foreach (var item in group.Take(8))
                sb.AppendLine($"    · {Truncate(item.Text, 70)}  {(item.Location.Length > 0 ? "(" + item.Location + ")" : "")} {item.Note}");
            if (group.Count() > 8) sb.AppendLine($"    … 还有 {group.Count() - 8} 条");
        }
        if (Warnings.Count > 0)
        {
            sb.AppendLine("  引擎警告：");
            foreach (var w in Warnings.Take(5)) sb.AppendLine("    ! " + Truncate(w, 100));
        }
        return sb.ToString().TrimEnd();
    }

    private static string Truncate(string s, int n)
    {
        s = s.Replace('\n', ' ').Replace('\r', ' ');
        return s.Length <= n ? s : s[..n] + "…";
    }
}

/// <summary>残翻扫描：把「引擎现在能提取的文本」和「项目里已有的原文」对账，并补扫引擎暂不提取的片段/属性。</summary>
public static class ResidueScanner
{
    private static readonly Regex AttrPattern = new(
        @"\b(title|aria-label|placeholder|alt)\s*=\s*""([^""]{2,200})""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FragmentText = new(@">([^<>]{2,200})<", RegexOptions.Compiled);
    private static readonly Regex FragmentAttr = new(
        @"\b(title|aria-label|placeholder|alt)\s*=\s*""([^""]{2,200})""",
        RegexOptions.Compiled);

    public static ResidueReport Scan(GameEntry game, TranslationProject? project,
        IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var report = new ResidueReport { GameId = game.Id, Title = game.DisplayTitle, EngineId = game.EngineId };
        var adapter = EngineRegistry.Get(game.EngineId);

        // 1) 引擎重新提取一遍（不写盘），拿"现在能提取的集合"
        var freshOrigs = new HashSet<string>(StringComparer.Ordinal);
        var freshRows = new List<(string Original, string Locator)>();
        if (adapter.CanExtract)
        {
            progress?.Report("重新提取以对账…");
            var fresh = adapter.Extract(game, new ExtractionOptions(), progress, ct);
            report.FreshExtracted = fresh.Segments.Count;
            report.FilesScanned = fresh.FilesScanned;
            foreach (var s in fresh.Segments)
            {
                var key = Norm(s.Original);
                if (key.Length > 0) { freshOrigs.Add(key); freshRows.Add((s.Original, s.Locator)); }
            }
            foreach (var w in fresh.Warnings)
            {
                report.Warnings.Add(w);
                if (w.Contains("失败") || w.Contains("未处理") || w.Contains("未读取") || w.Contains("跳过"))
                    report.Items.Add(new ResidueItem(ResidueKind.ParseFailed, w, "", "引擎解析警告"));
            }
        }
        else
        {
            report.Warnings.Add("该引擎不支持提取，无法对账未提取项。");
        }

        // 2) 项目侧：统计 + 未翻译
        var projectOrigs = new HashSet<string>(StringComparer.Ordinal);
        if (project is not null)
        {
            report.ProjectSegments = project.Segments.Count;
            report.ProjectTranslated = project.Segments.Count(s => s.HasTranslation);
            int alreadyChinese = 0;
            foreach (var s in project.Segments)
            {
                var key = Norm(s.Original);
                if (key.Length > 0) projectOrigs.Add(key);
                if (s.HasTranslation || s.Excluded) continue;
                // 原文本身已经是中文（多半是"已应用过译文"后重新提取的项目），不该算「未翻译」：
                // 它不需要再翻，报出来只会制造几万条噪音（实测已汉化的 Twine 游戏报 11910 条）。
                if (IsLikelyChinese(s.Original)) { alreadyChinese++; continue; }
                report.Items.Add(new ResidueItem(ResidueKind.Untranslated, s.Original,
                    s.Locator, "项目里有、还没译文"));
            }
            if (alreadyChinese > 0)
                report.Warnings.Add($"项目里有 {alreadyChinese} 段原文已是中文（多半已应用过译文），不计入「未翻译」。");
        }

        // 3) 引擎现在能提取、项目里没有 → 未提取
        foreach (var (original, locator) in freshRows)
        {
            var key = Norm(original);
            if (key.Length == 0 || projectOrigs.Contains(key)) continue;
            // 已经应用过译文的游戏：文件里现在多是中文，这些不是"未提取"
            if (IsLikelyChinese(original)) continue;
            report.Items.Add(new ResidueItem(ResidueKind.UnExtracted, original, locator, "引擎能提取、项目里没有"));
        }

        // 4) Twine：引擎暂不提取的 HTML 片段文本 / 标签属性
        if (game.EngineId.Equals("twine", StringComparison.OrdinalIgnoreCase))
            ScanTwineExtras(game, report, projectOrigs, freshOrigs, progress);

        return report;
    }

    private static void ScanTwineExtras(GameEntry game, ResidueReport report,
        HashSet<string> project, HashSet<string> fresh, IProgress<string>? progress)
    {
        var file = FindTwineFile(game);
        if (file is null) return;
        progress?.Report("检查 Twine 片段/属性文案…");
        TwineDocument? doc;
        try { doc = TwineDocument.Parse(File.ReadAllText(file)); }
        catch (Exception ex) { report.Warnings.Add("Twine 解析失败：" + ex.Message); return; }
        if (doc is null) return;

        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(string text, string location, string note)
        {
            var t = text.Trim();
            var key = Norm(t);
            if (key.Length < 2 || t.Contains('<') && t.Contains('>')) return;
            if (!HasLetters(t)) return;
            if (IsLikelyChinese(t)) return;   // 已经是中文（应用过译文）的不算残翻
            if (project.Contains(key) || fresh.Contains(key)) return;
            if (!seen.Add(key)) return;
            report.Items.Add(new ResidueItem(ResidueKind.UnExtracted, t, location, note));
        }

        foreach (var p in doc.Passages)
        {
            if (p.IsScriptPassage || p.IsStylesheetPassage) continue;
            var body = TwineDocument.DecodeBody(p.RawBody);
            foreach (Match m in AttrPattern.Matches(body)) Add(m.Groups[2].Value, p.Name, "标签属性");
        }

        foreach (var s in doc.Scripts)
        {
            if (s.IsBinaryPayload) continue;
            foreach (Match lit in Regex.Matches(s.Content, @"'((?:\\.|[^'\\\n]){0,600})'"))
            {
                var v = SafeUnescape(lit.Groups[1].Value.Replace("\\'", "'"));
                if (!v.Contains('<') || !v.Contains('>')) continue;
                foreach (Match m in FragmentText.Matches(v)) Add(m.Groups[1].Value, "JS 片段", "JS 拼接 HTML 的文本");
                foreach (Match m in FragmentAttr.Matches(v)) Add(m.Groups[2].Value, "JS 片段", "JS 拼接 HTML 的属性");
            }
        }
    }

    /// <summary>JS 字面量里常有 \u{1FAB5} 这类转义，.NET 的 Regex.Unescape 不认，失败就原样用。</summary>
    private static string SafeUnescape(string s)
    {
        try { return Regex.Unescape(s); }
        catch { return s; }
    }

    private static string? FindTwineFile(GameEntry game)
    {
        if (File.Exists(game.ExePath) && game.ExePath.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            return game.ExePath;
        if (!Directory.Exists(game.RootDir)) return null;
        return Directory.EnumerateFiles(game.RootDir, "*.html", SearchOption.TopDirectoryOnly)
            .OrderByDescending(f => new FileInfo(f).Length)
            .FirstOrDefault();
    }

    public static string Norm(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var t = s.Normalize(NormalizationForm.FormKC).Trim();
        return Regex.Replace(t, @"\s+", " ");
    }

      /// <summary>有没有"实词"：任何语种的 2 个以上字母（假名/西里尔/泰文都算）。</summary>
      private static bool HasLetters(string s) => Regex.IsMatch(s, @"[\p{L}]{2,}");

      /// <summary>
      /// 是否"已经是中文"（= 这个位置应用过译文，不算残翻）。
      /// 不能写成"含任意汉字"：那样日文汉字、以及 "Hello 世界" 这种混排都会被误判成已翻。
      /// </summary>
      private static bool IsLikelyChinese(string s)
          => GTBox.Core.Translation.LangDetect.Detect(s) == GTBox.Core.Translation.LangKind.Chinese;
}
