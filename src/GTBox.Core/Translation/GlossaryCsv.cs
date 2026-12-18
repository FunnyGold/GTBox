using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>术语表 CSV 导入/导出（列：原文,译文,区分大小写,启用,作用范围）。</summary>
public static class GlossaryCsv
{
    public const string Header = "原文,译文,区分大小写,启用,作用范围,分类,备注,锁定,来源,命中,最近命中";
    /// <summary>旧版导出文件的表头（5 列），仍要能导入。</summary>
    public const string LegacyHeader = "原文,译文,区分大小写,启用,作用范围";

    public static string Export(IEnumerable<GlossaryEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Header);
        foreach (var e in entries)
        {
            sb.Append(Quote(e.Source)).Append(',')
              .Append(Quote(e.Target)).Append(',')
              .Append(e.CaseSensitive ? "是" : "否").Append(',')
              .Append(e.Enabled ? "是" : "否").Append(',')
              .Append(Quote(string.IsNullOrEmpty(e.GameId) ? "全局" : e.GameId)).Append(',')
              .Append(Quote(e.Category ?? "")).Append(',')
              .Append(Quote(e.Note ?? "")).Append(',')
              .Append(e.Locked ? "是" : "否").Append(',')
              .Append(Quote(e.Origin ?? "")).Append(',')
              .Append(e.Hits).Append(',')
              .Append(e.LastHitAt > 0
                  ? DateTimeOffset.FromUnixTimeMilliseconds(e.LastHitAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm")
                  : "")
              .AppendLine();
        }
        return sb.ToString();
    }

    public static (List<GlossaryEntry> entries, List<string> errors) Import(string text)
    {
        var entries = new List<GlossaryEntry>();
        var errors = new List<string>();
        var rows = ParseRows(text);
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Count == 0 || string.IsNullOrWhiteSpace(string.Join("", row))) continue;
            if (i == 0 && row[0].Trim().Equals("原文", StringComparison.Ordinal)) continue;   // 新旧表头都跳过
            if (row.Count < 2) { errors.Add($"第 {i + 1} 行：列数不足（至少要原文/译文）"); continue; }

            var source = row[0].Trim();
            var target = row[1].Trim();
            if (source.Length == 0) { errors.Add($"第 {i + 1} 行：原文为空"); continue; }

            entries.Add(new GlossaryEntry
            {
                Source = source,
                Target = target,
                CaseSensitive = row.Count > 2 && IsTrue(row[2]),
                Enabled = row.Count <= 3 || IsTrue(row[3]),
                Category = row.Count > 5 ? row[5].Trim() : "",
                Note = row.Count > 6 ? row[6].Trim() : "",
                Locked = row.Count > 7 && IsTrue(row[7]),
                Origin = row.Count > 8 && row[8].Trim().Length > 0 ? row[8].Trim() : "导入",
                Hits = row.Count > 9 && int.TryParse(row[9].Trim(), out var h) ? h : 0,
                GameId = row.Count > 4 && !IsGlobal(row[4]) ? row[4].Trim() : ""
            });
        }
        return (entries, errors);
    }

    private static bool IsTrue(string s) => s.Trim() is "1" or "是" or "true" or "True" or "TRUE" or "y" or "Y";
    private static bool IsGlobal(string s) => s.Trim() is "" or "全局" or "global" or "Global" or "*";

    private static string Quote(string s)
    {
        if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    private static List<List<string>> ParseRows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;

        for (int i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else field.Append(ch);
                continue;
            }

            switch (ch)
            {
                case '"': quoted = true; break;
                case ',': row.Add(field.ToString()); field.Clear(); break;
                case '\r': break;
                case '\n':
                    row.Add(field.ToString()); field.Clear();
                    rows.Add(row); row = new List<string>();
                    break;
                default: field.Append(ch); break;
            }
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }
        return rows;
    }
}
