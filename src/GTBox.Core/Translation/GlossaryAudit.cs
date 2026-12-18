using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

public enum GlossaryIssueKind
{
    /// <summary>原文有、译文空（不生效）。</summary>
    EmptyTarget,
    /// <summary>原文和译文一样（等于没翻）。</summary>
    SameAsSource,
    /// <summary>归一化后完全重复（同原文同译文）。</summary>
    DuplicateSame,
    /// <summary>同一原文配了不同译文。</summary>
    DuplicateConflict,
    /// <summary>太长：像把整句塞进术语。</summary>
    TooLong,
    /// <summary>含换行/制表符/不可打印字符。</summary>
    ControlChars,
    /// <summary>疑似模型解释性输出（"译文：…"、"意思是…"）。</summary>
    SuspiciousModelOutput,
    /// <summary>纯符号/数字，没有文字。</summary>
    NoLetters,
    /// <summary>太短（单个汉字 / 少于 3 个拉丁字母）。</summary>
    TooShort,
    /// <summary>从没命中过。</summary>
    Unused,
    /// <summary>被更长的术语包含，最长匹配下基本轮不到它。</summary>
    ShadowedByLonger
}

public sealed class GlossaryIssue
{
    public GlossaryEntry Entry { get; init; } = new();
    public GlossaryIssueKind Kind { get; init; }
    public string Message { get; init; } = "";
    /// <summary>Error = 会导致错误结果；Warn = 建议处理；Info = 仅供参考。</summary>
    public string Severity { get; init; } = "Warn";
}

/// <summary>
/// 术语表体检：只读，不改任何数据。把「乱」的形态逐条分类列出来，
/// 供界面汇总和导出 CSV 人工核对。
/// </summary>
public static class GlossaryAudit
{
    private const int MaxTermLength = 40;
    private static readonly Regex ModelOutput = new(
        @"^(译文|翻译|译名|意思是|即|表示)\s*[:：]|[:：]\s*$|→|->|应当译作|可以译为",
        RegexOptions.Compiled);

    /// <summary>归一化比较用：NFKC + 去首尾空白 + 小写。</summary>
    public static string Key(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var normalized = s.Normalize(NormalizationForm.FormKC).Trim();
        return normalized.ToLowerInvariant();
    }

    public static List<GlossaryIssue> Run(IEnumerable<GlossaryEntry> entries)
    {
        var list = entries.ToList();
        var issues = new List<GlossaryIssue>();

        // 1) 逐条检查
        foreach (var e in list)
        {
            var src = (e.Source ?? "").Trim();
            var tgt = (e.Target ?? "").Trim();
            var key = Key(src);

            if (string.IsNullOrWhiteSpace(src)) continue;

            if (string.IsNullOrWhiteSpace(tgt))
                issues.Add(Make(e, GlossaryIssueKind.EmptyTarget, "Error", "没有译文，翻译时不会生效"));

            if (!string.IsNullOrWhiteSpace(tgt) && Key(tgt) == key)
                issues.Add(Make(e, GlossaryIssueKind.SameAsSource, "Warn", "原文=译文，等于没翻译"));

            if (src.Length > MaxTermLength || tgt.Length > MaxTermLength ||
                (tgt.Length > 4 && tgt.Length > src.Length * 3))
                issues.Add(Make(e, GlossaryIssueKind.TooLong, "Warn",
                    $"太长（原文 {src.Length} 字 / 译文 {tgt.Length} 字），像整句"));

            if (src.Any(c => char.IsControl(c)) || tgt.Any(c => char.IsControl(c)))
                issues.Add(Make(e, GlossaryIssueKind.ControlChars, "Warn", "含换行/制表符/控制字符"));

            if (ModelOutput.IsMatch(tgt) || tgt.Contains("译文：") || tgt.Contains("译文:"))
                issues.Add(Make(e, GlossaryIssueKind.SuspiciousModelOutput, "Warn",
                    "译文像模型的解释性输出，不像术语"));

            if (!src.Any(c => char.IsLetter(c) || IsCjk(c)))
                issues.Add(Make(e, GlossaryIssueKind.NoLetters, "Warn", "原文没有文字（纯符号/数字）"));

            if (IsTooShort(src))
                issues.Add(Make(e, GlossaryIssueKind.TooShort, "Info",
                    "太短：单字/两字母的术语容易误伤别的词"));

            if (e.Hits <= 0 && e.Enabled)
                issues.Add(Make(e, GlossaryIssueKind.Unused, "Info", "还没命中过（可能没用到，也可能写错）"));
        }

        // 2) 组内查重：同归一化原文
        var groups = list
            .Where(e => !string.IsNullOrWhiteSpace(e.Source))
            .GroupBy(e => Key(e.Source))
            .Where(g => g.Count() > 1);

        foreach (var g in groups)
        {
            var targets = g.Select(e => (e.Target ?? "").Trim()).Distinct(StringComparer.Ordinal).ToList();
            if (targets.Count <= 1)
            {
                foreach (var dup in g.Skip(1))
                    issues.Add(Make(dup, GlossaryIssueKind.DuplicateSame, "Warn",
                        $"和「{g.First().Source}」重复（同原文同译文），可合并"));
            }
            else
            {
                foreach (var e in g)
                    issues.Add(Make(e, GlossaryIssueKind.DuplicateConflict, "Error",
                        $"同一原文有 {targets.Count} 种译文：{string.Join(" / ", targets.Take(4))}"));
            }
        }

        // 3) 被更长的术语包含（最长匹配下短的几乎轮不到）
        var keys = list.Where(e => !string.IsNullOrWhiteSpace(e.Source))
                       .Select(e => (entry: e, key: Key(e.Source)))
                       .Where(x => x.key.Length >= 2)
                       .ToList();
        foreach (var (entry, key) in keys)
        {
            var shadow = keys.Any(o => o.key.Length > key.Length && o.key.Contains(key, StringComparison.Ordinal));
            if (shadow)
                issues.Add(Make(entry, GlossaryIssueKind.ShadowedByLonger, "Info",
                    "被更长的术语包含：强制覆盖时会优先匹配长的那条"));
        }

        return issues;
    }

    private static GlossaryIssue Make(GlossaryEntry e, GlossaryIssueKind kind, string severity, string message)
        => new() { Entry = e, Kind = kind, Severity = severity, Message = message };

    private static bool IsCjk(char c) =>
        (c >= '\u4e00' && c <= '\u9fff') || (c >= '\u3040' && c <= '\u30ff') || (c >= '\uac00' && c <= '\ud7af');

    private static bool IsTooShort(string src)
    {
        if (src.Length == 0) return false;
        if (src.Length == 1 && IsCjk(src[0])) return true;
        var latin = src.All(c => c < 128);
        return latin && src.Count(char.IsLetter) is > 0 and < 3;
    }

    /// <summary>按问题类型汇总（界面用）。</summary>
    public static string Summarize(IEnumerable<GlossaryIssue> issues)
    {
        var list = issues.ToList();
        if (list.Count == 0) return "体检通过：没有发现问题。";
        var sb = new StringBuilder();
        sb.AppendLine($"共发现 {list.Count} 个问题：");
        foreach (var g in list.GroupBy(i => i.Kind).OrderByDescending(g => g.Count()))
        {
            var name = g.Key switch
            {
                GlossaryIssueKind.EmptyTarget => "没有译文",
                GlossaryIssueKind.SameAsSource => "原文=译文",
                GlossaryIssueKind.DuplicateSame => "完全重复",
                GlossaryIssueKind.DuplicateConflict => "同原文多译文（冲突）",
                GlossaryIssueKind.TooLong => "太长",
                GlossaryIssueKind.ControlChars => "含换行/控制符",
                GlossaryIssueKind.SuspiciousModelOutput => "疑似模型输出",
                GlossaryIssueKind.NoLetters => "纯符号/数字",
                GlossaryIssueKind.TooShort => "太短",
                GlossaryIssueKind.Unused => "没命中过",
                GlossaryIssueKind.ShadowedByLonger => "被长术语覆盖",
                _ => g.Key.ToString()
            };
            sb.AppendLine($"  · {name}：{g.Count()} 条");
        }
        return sb.ToString();
    }

    /// <summary>体检报告 CSV（可直接用 Excel 打开筛选）。</summary>
    public static string ReportCsv(IEnumerable<GlossaryIssue> issues)
    {
        var sb = new StringBuilder();
        sb.AppendLine("原文,译文,问题,严重度,说明,作用范围,启用,锁定,命中");
        foreach (var i in issues)
        {
            sb.Append(Csv(i.Entry.Source)).Append(',')
              .Append(Csv(i.Entry.Target)).Append(',')
              .Append(Csv(KindName(i.Kind))).Append(',')
              .Append(Csv(i.Severity)).Append(',')
              .Append(Csv(i.Message)).Append(',')
              .Append(Csv(string.IsNullOrEmpty(i.Entry.GameId) ? "全局" : "本游戏")).Append(',')
              .Append(i.Entry.Enabled ? "是" : "否").Append(',')
              .Append(i.Entry.Locked ? "是" : "否").Append(',')
              .Append(i.Entry.Hits)
              .AppendLine();
        }
        return sb.ToString();
    }

    public static string KindName(GlossaryIssueKind kind) => kind switch
    {
        GlossaryIssueKind.EmptyTarget => "没有译文",
        GlossaryIssueKind.SameAsSource => "原文=译文",
        GlossaryIssueKind.DuplicateSame => "完全重复",
        GlossaryIssueKind.DuplicateConflict => "同原文多译文",
        GlossaryIssueKind.TooLong => "太长",
        GlossaryIssueKind.ControlChars => "含换行/控制符",
        GlossaryIssueKind.SuspiciousModelOutput => "疑似模型输出",
        GlossaryIssueKind.NoLetters => "纯符号/数字",
        GlossaryIssueKind.TooShort => "太短",
        GlossaryIssueKind.Unused => "没命中过",
        GlossaryIssueKind.ShadowedByLonger => "被长术语覆盖",
        _ => kind.ToString()
    };

    private static string Csv(string? s)
    {
        var v = (s ?? "").Replace("\r", " ").Replace("\n", " ");
        return v.Contains(',') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
