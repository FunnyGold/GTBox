using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

public sealed class DuplicateGroup
{
    public string Key { get; init; } = "";
    public List<Segment> Members { get; } = new();
    public int Count => Members.Count;
    public string Sample => Members.Count > 0 ? Members[0].Original : "";
    public string Translation => Members.FirstOrDefault(m => m.HasTranslation)?.Translated ?? "";
    public bool HasTranslation => Members.Any(m => m.HasTranslation);
    public int FilledCount => Members.Count(m => m.HasTranslation);
    /// <summary>组内出现过的文件，用来提示"场景/回想重复"。</summary>
    public string Files => string.Join("、", Members.Select(m => Path.GetFileName(m.File))
        .Where(f => !string.IsNullOrEmpty(f)).Distinct().Take(3));
}

/// <summary>
/// 重复原文扫描：同一句原文在场景/回想/多语言版本里重复出现时，
/// 找到一组，把其中已有译文套给组里还没翻的条目。
/// </summary>
public static class DuplicateScan
{
    /// <summary>归一化：去首尾空白、把连续空白压成一个、忽略全半角空格差异。</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        var lastSpace = false;
        foreach (var ch in text.Trim())
        {
            var c = ch == '\u3000' ? ' ' : ch;
            if (c is ' ' or '\t' or '\r' or '\n')
            {
                if (lastSpace) continue;
                sb.Append(' ');
                lastSpace = true;
            }
            else
            {
                sb.Append(c);
                lastSpace = false;
            }
        }
        return sb.ToString();
    }

    /// <summary>找出所有重复（归一化后相同）的原文分组，按重复次数降序。</summary>
    public static List<DuplicateGroup> Find(IEnumerable<Segment> segments, int minCount = 2, bool onlyUntranslated = false)
    {
        var map = new Dictionary<string, DuplicateGroup>(StringComparer.Ordinal);
        foreach (var s in segments)
        {
            if (s.Excluded) continue;
            if (onlyUntranslated && s.HasTranslation) continue;
            var key = Normalize(s.Original);
            if (key.Length == 0) continue;
            if (!map.TryGetValue(key, out var group))
            {
                group = new DuplicateGroup { Key = key };
                map[key] = group;
            }
            group.Members.Add(s);
        }
        return map.Values
            .Where(g => g.Count >= minCount)
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>把每组里已有的译文补到该组还没译文的条目上。返回补齐条数。</summary>
    public static (int filled, int groups, int stillEmpty) FillFromExisting(
        IEnumerable<Segment> segments, int minCount = 2, bool overwrite = false)
    {
        var groups = Find(segments, minCount);
        int filled = 0, touchedGroups = 0, stillEmpty = 0;

        foreach (var group in groups)
        {
            var source = group.Members.FirstOrDefault(m => m.HasTranslation);
            if (source is null) { stillEmpty++; continue; }

            var changed = false;
            foreach (var m in group.Members)
            {
                if (ReferenceEquals(m, source)) continue;
                if (!overwrite && m.HasTranslation) continue;
                if (m.Translated == source.Translated) continue;
                m.Translated = source.Translated;
                m.Failed = false;
                m.Error = "";
                filled++;
                changed = true;
            }
            if (changed) touchedGroups++;
        }
        return (filled, touchedGroups, stillEmpty);
    }

    /// <summary>仅统计：重复条目总数、可补齐的条数。</summary>
    public static (int groups, int extraCopies, int fillable) Summary(IEnumerable<Segment> segments, int minCount = 2)
    {
        var groups = Find(segments, minCount);
        var extra = groups.Sum(g => g.Count - 1);
        var fillable = groups.Where(g => g.HasTranslation)
            .Sum(g => g.Members.Count(m => !m.HasTranslation));
        return (groups.Count, extra, fillable);
    }
}
