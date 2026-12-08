using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>
/// 运行时翻译词典：原文 → 译文（只收已翻译、且译文非空的条目）。
/// 匹配规则与注入脚本保持一致：NFKC 归一化 + 空白折叠；整条不中时按句子切分逐句匹配。
/// </summary>
public sealed class RuntimeDictionary
{
    private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal);

    public int Count => _map.Count;

    private static readonly Regex SentenceSplit = new(@"(?<=[.!?。！？])\s+", RegexOptions.Compiled);

    public static RuntimeDictionary FromSegments(IEnumerable<Segment> segments)
    {
        var d = new RuntimeDictionary();
        foreach (var s in segments)
        {
            if (string.IsNullOrWhiteSpace(s.Original) || string.IsNullOrWhiteSpace(s.Translated)) continue;
            if (string.Equals(s.Original.Trim(), s.Translated.Trim(), StringComparison.Ordinal)) continue;
            var key = Normalize(s.Original);
            if (key.Length == 0) continue;
            d._map.TryAdd(key, s.Translated);
        }
        return d;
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

    /// <summary>整条 → 逐句兜底；一句都没命中就原样返回。</summary>
    public string Translate(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        if (TryTranslate(text, out var whole)) return whole;

        var parts = SentenceSplit.Split(text);
        if (parts.Length <= 1) return text;
        var changed = false;
        for (var i = 0; i < parts.Length; i++)
        {
            if (TryTranslate(parts[i], out var hit)) { parts[i] = hit; changed = true; }
        }
        if (!changed) return text;
        // 中文句子拼接不要空格；英文/其它保留一个空格
        var sep = parts.Any(x => x.EndsWith('。') || x.EndsWith('！') || x.EndsWith('？')) ? "" : " ";
        return string.Join(sep, parts);
    }

    public string ToJson()
        => JsonSerializer.Serialize(_map, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
}
