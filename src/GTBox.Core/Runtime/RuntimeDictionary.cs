using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>M1 运行时动态模板规则：Original/Translated 均使用 ⟦n⟧ 占位符，编号一一对应。</summary>
public sealed class RuntimeTemplateRule
{
    public string Original { get; init; } = "";
    public string Translated { get; init; } = "";
    public string Id { get; init; } = "";
    public int PlaceholderCount { get; init; }
}

/// <summary>
/// 运行时翻译词典：原文 → 译文（只收已翻译、且译文非空的条目）。
/// 匹配顺序：整条 → 按句拆分逐句 → 中文短词包含替换（页面把一句话拆成多个节点时有用）。
/// 归一化规则与注入脚本一致：NFKC + 空白折叠。
/// </summary>
public sealed class RuntimeDictionary
{
    private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal);

    /// <summary>原始写法（未归一化）→ 译文，用于中文包含替换（保留全角标点，NFKC 会把「，」变成「,」）。</summary>
    private readonly Dictionary<string, string> _rawMap = new(StringComparer.Ordinal);

    /// <summary>中文键按首字分组，用于"包含替换"（键里不能有空白，长度 ≥2）。</summary>
    private readonly Dictionary<char, List<string>> _cjkByFirstChar = new();
    private readonly List<RuntimeTemplateRule> _templates = new();
    private static readonly Regex TemplateMarkerRx = new(@"⟦(\d+)⟧", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex AnyTemplateBracketRx = new(@"[⟦⟧]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private const int MaxTemplatePlaceholders = 8;
    private const int MaxTemplateLength = 1200;

    public int Count => _map.Count;

    /// <summary>归一化键表（只读）；注入时按块传给页面，避免超大脚本。</summary>
    public IReadOnlyDictionary<string, string> Entries => _map;

    /// <summary>原始键表（只读）。</summary>
    public IReadOnlyDictionary<string, string> RawEntries => _rawMap;
    public IReadOnlyList<RuntimeTemplateRule> TemplateRules => _templates;
    /// <summary>占位符校验失败/超限而被跳过的 runtime-template 数（诊断用，不抛异常）。</summary>
    public int RejectedTemplates { get; private set; }

    public static RuntimeDictionary FromSegments(IEnumerable<Segment> segments)
    {
        var d = new RuntimeDictionary();
        foreach (var s in segments)
        {
            if (string.Equals(s.Kind, "runtime-template", StringComparison.OrdinalIgnoreCase))
            {
                if (!d.TryAddTemplate(s)) d.RejectedTemplates++;
                continue; // 模板绝不进入 literal 整句词典/rawMap
            }
            if (string.IsNullOrWhiteSpace(s.Original) || string.IsNullOrWhiteSpace(s.Translated)) continue;
            if (string.Equals(s.Original.Trim(), s.Translated.Trim(), StringComparison.Ordinal)) continue;
            var key = Normalize(s.Original);
            if (key.Length == 0) continue;
            d._map.TryAdd(key, s.Translated);
            d._rawMap.TryAdd(s.Original.Trim(), s.Translated);
        }
        d.BuildCjkIndex();
        return d;
    }

    private bool TryAddTemplate(Segment s)
    {
        if (string.IsNullOrWhiteSpace(s.Original) || string.IsNullOrWhiteSpace(s.Translated)) return false;
        var original = Normalize(s.Original);
        var translated = Normalize(s.Translated);
        if (original.Length == 0 || translated.Length == 0
            || original.Length > MaxTemplateLength || translated.Length > MaxTemplateLength) return false;
        if (string.Equals(original, translated, StringComparison.Ordinal)) return false;
        // 任何未配对的 ⟦/⟧ 都拒绝，避免回填后在页面残留占位标记。
        if (TemplateMarkerRx.Replace(original, "").IndexOfAny(new[] { '⟦', '⟧' }) >= 0) return false;
        if (TemplateMarkerRx.Replace(translated, "").IndexOfAny(new[] { '⟦', '⟧' }) >= 0) return false;
        var oms = TemplateMarkerRx.Matches(original);
        var tms = TemplateMarkerRx.Matches(translated);
        if (oms.Count is < 1 or > MaxTemplatePlaceholders || tms.Count != oms.Count) return false;
        var oset = new HashSet<int>();
        foreach (Match m in oms)
        {
            if (!int.TryParse(m.Groups[1].Value, out int idx) || idx < 0 || idx >= MaxTemplatePlaceholders || !oset.Add(idx)) return false;
        }
        // Original 编号必须连续 0..n-1（不要求出现顺序，但不得重复/跳号）。
        for (int k = 0; k < oset.Count; k++) if (!oset.Contains(k)) return false;
        var tset = new HashSet<int>();
        foreach (Match m in tms)
        {
            if (!int.TryParse(m.Groups[1].Value, out int idx) || !oset.Contains(idx) || !tset.Add(idx)) return false; // 缺失/重复/多余均拒绝
        }
        if (tset.Count != oset.Count) return false;
        string id = (s.File ?? "") + "|" + (s.Locator ?? "");
        // 同模板多译文：保留首条，避免不确定选择（与普通词典 first-wins 一致，首条须已通过安全校验）。
        if (_templates.Any(t => string.Equals(t.Original, original, StringComparison.Ordinal))) return false;
        _templates.Add(new RuntimeTemplateRule
        {
            Original = original,
            Translated = translated,
            Id = id,
            PlaceholderCount = oms.Count
        });
        return true;
    }

    private static bool HasCjk(char c) => c is >= '\u3400' and <= '\u9FFF';

    private static bool HasAnyCjk(string s)
    {
        foreach (var c in s) if (HasCjk(c)) return true;
        return false;
    }

    private void BuildCjkIndex()
    {
        foreach (var kv in _rawMap)
        {
            var key = kv.Key;
            if (key.Length < 2 || key.Length > 120) continue;
            if (!HasAnyCjk(key)) continue;
            var hasSpace = false;
            foreach (var c in key) if (char.IsWhiteSpace(c)) { hasSpace = true; break; }
            if (hasSpace) continue;
            if (!_cjkByFirstChar.TryGetValue(key[0], out var list)) _cjkByFirstChar[key[0]] = list = new List<string>();
            list.Add(key);
        }
        foreach (var list in _cjkByFirstChar.Values) list.Sort((a, b) => b.Length.CompareTo(a.Length));
    }

    /// <summary>NFKC + 空白折叠 + trim（注入脚本里的 norm 与之一致）。</summary>
    public static string Normalize(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var t = s.Normalize(NormalizationForm.FormKC);
        var sb = new StringBuilder(t.Length);
        var space = false;
        foreach (var c in t)
        {
            if (char.IsWhiteSpace(c))
            {
                if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
            }
            else { sb.Append(c); space = false; }
        }
        return sb.ToString().Trim();
    }

    public bool TryTranslate(string? text, out string translated)
    {
        translated = "";
        var key = Normalize(text);
        return key.Length > 0 && _map.TryGetValue(key, out translated!);
    }

    /// <summary>整条 → 逐句 → 中文包含替换；全都没中返回原文。</summary>
    public string Translate(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        if (TryTranslate(text, out var whole)) return whole;

        if (TryBySentences(text, out var bySentence)) return bySentence;
        if (TryCjkSubstring(text, out var bySub)) return bySub;
        return text;
    }

    /// <summary>句子切分：中英文标点都切，保留原分隔符（空格/换行），未命中的句子保持原样。</summary>
    public static List<(string Text, string Sep)> SplitSentences(string s)
    {
        var list = new List<(string, string)>();
        var start = 0;
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c is '.' or '!' or '?' or '。' or '！' or '？')
            {
                var end = i + 1;
                while (end < s.Length && (s[end] == ' ' || s[end] == '\t')) end++;
                list.Add((s[start..(i + 1)], s[(i + 1)..end]));
                start = end;
                i = end;
                continue;
            }
            if (c is '\r' or '\n')
            {
                var end = i + 1;
                if (c == '\r' && end < s.Length && s[end] == '\n') end++;
                list.Add((s[start..i], s[i..end]));
                start = end;
                i = end;
                continue;
            }
            i++;
        }
        if (start < s.Length) list.Add((s[start..], ""));
        return list;
    }

    private static bool IsCjkEnd(string s)
        => s.Length > 0 && (s[^1] is '。' or '！' or '？' or '，' or '、' or '；' or '：' or '）' or '」' or '』');

    private bool TryBySentences(string text, out string result)
    {
        var parts = SplitSentences(text);
        if (parts.Count <= 1) { result = text; return false; }
        var changed = false;
        var sb = new StringBuilder(text.Length);
        foreach (var (part, sep) in parts)
        {
            if (TryTranslate(part, out var hit))
            {
                sb.Append(hit); changed = true;
                // 中文标点结尾时丢掉后面的空格，避免「第一句。 第二句。」
                sb.Append(IsCjkEnd(hit) ? sep.TrimStart() : sep);
            }
            else sb.Append(part + sep);
        }
        result = sb.ToString();
        return changed;
    }

    /// <summary>中文短词包含替换：只对含中文的文本、且键无空白时启用（避免英文单词误伤）。</summary>
    private bool TryCjkSubstring(string text, out string result)
    {
        result = text;
        if (_cjkByFirstChar.Count == 0 || !HasAnyCjk(text)) return false;

        var sb = new StringBuilder(text.Length + 16);
        var changed = false;
        var i = 0;
        while (i < text.Length)
        {
            if (_cjkByFirstChar.TryGetValue(text[i], out var keys))
            {
                string? matchedKey = null;
                foreach (var key in keys)
                {
                    if (i + key.Length > text.Length) continue;
                    if (string.CompareOrdinal(text, i, key, 0, key.Length) == 0) { matchedKey = key; break; }
                }
                if (matchedKey is not null)
                {
                    sb.Append(_rawMap[matchedKey]);
                    i += matchedKey.Length;
                    changed = true;
                    continue;
                }
            }
            sb.Append(text[i]);
            i++;
        }
        if (!changed) return false;
        result = sb.ToString();
        return true;
    }

    /// <summary>原始键（未归一化）→ 译文；注入脚本用它做中文包含替换。</summary>
    public string ToJsonRaw()
        => JsonSerializer.Serialize(_rawMap, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

    public string ToJson()
        => JsonSerializer.Serialize(_map, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

    /// <summary>模板规则 JSON array: [{original,translated}]；与普通词典分开传，旧调用方默认空数组。</summary>
    public string ToJsonTemplates()
        => JsonSerializer.Serialize(_templates.Select(t => new { original = t.Original, translated = t.Translated }).ToList(), new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
}
