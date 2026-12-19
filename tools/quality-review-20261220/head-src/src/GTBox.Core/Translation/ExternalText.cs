using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core.Engines;

namespace GTBox.Core.Translation;

public enum ExternalFormat
{
    Csv,
    Tsv,
    Json,
    JsonLines,
    Po,
    Text
}

public sealed class ExternalEntry
{
    public int Index { get; init; }
    /// <summary>ID / 键 / 行号，用于人工核对。</summary>
    public string Key { get; init; } = "";
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public string Locator { get; init; } = "";
    /// <summary>原文里带占位符或换行等，翻译后需要校验。</summary>
    public bool HasPlaceholder { get; init; }
}

public sealed class ExternalOptions
{
    /// <summary>原文所在列（0 基）。null=自动识别。</summary>
    public int? SourceColumn { get; set; }
    /// <summary>译文所在列（0 基）。null=自动识别，找不到就新增一列。</summary>
    public int? TargetColumn { get; set; }
    /// <summary>JSON 数组里哪个字段是原文。</summary>
    public string? TextField { get; set; }
    /// <summary>短于这个长度的条目跳过。</summary>
    public int MinLength { get; set; } = 1;
    /// <summary>CSV 分隔符（null=按扩展名推断）。</summary>
    public char? Delimiter { get; set; }
}

/// <summary>
/// 外部工具（UABEA / godotpcktool / SRPG-ToolBox / lcf2xml 等）导出的文本文件：
/// 读取可翻译条目 → 翻译 → 按原结构回写。不依赖游戏，也不碰二进制格式。
/// </summary>
public sealed class ExternalDocument
{
    public ExternalFormat Format { get; init; }
    public string Path { get; init; } = "";
    public List<ExternalEntry> Entries { get; } = new();
    public List<string> Headers { get; } = new();
    public string? SourceHeader { get; private set; }
    public string? TargetHeader { get; private set; }
    public string Notes { get; private set; } = "";

    private Encoding _encoding = new UTF8Encoding(false);
    private bool _bom;
    private char _delimiter = ',';
    private bool _hasHeader;
    private int _sourceColumn;
    private int _targetColumn = -1;
    private readonly List<List<string>> _rows = new();
    private JsonNode? _json;
    private readonly List<string> _lines = new();
    private readonly List<(int LineNo, string MsgId)> _poMap = new();

    public int Count => Entries.Count;

    public static readonly string[] SupportedExtensions =
        { ".csv", ".tsv", ".txt", ".json", ".jsonl", ".ndjson", ".po", ".pot" };

    public static ExternalFormat DetectFormat(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".csv" => ExternalFormat.Csv,
            ".tsv" => ExternalFormat.Tsv,
            ".json" => ExternalFormat.Json,
            ".jsonl" or ".ndjson" => ExternalFormat.JsonLines,
            ".po" or ".pot" => ExternalFormat.Po,
            _ => ExternalFormat.Text
        };
    }

    public static ExternalDocument Load(string path, ExternalOptions? options = null)
    {
        EncodingHelper.Register();
        var opt = options ?? new ExternalOptions();
        var (text, enc) = EncodingHelper.ReadText(path);
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

        var format = DetectFormat(path);
        var doc = new ExternalDocument { Format = format, Path = path, _encoding = enc, _bom = bom };
        doc.Parse(text, opt);
        return doc;
    }

    /// <summary>从字符串解析（自测用）。</summary>
    public static ExternalDocument LoadText(string text, ExternalFormat format, ExternalOptions? options = null,
        string path = "memory.txt")
    {
        var doc = new ExternalDocument { Format = format, Path = path };
        doc.Parse(text, options ?? new ExternalOptions());
        return doc;
    }

    private void Parse(string text, ExternalOptions opt)
    {
        switch (Format)
        {
            case ExternalFormat.Csv:
            case ExternalFormat.Tsv:
                ParseDelimited(text, opt);
                break;
            case ExternalFormat.Json:
                ParseJson(text, opt);
                break;
            case ExternalFormat.JsonLines:
                ParseJsonLines(text, opt);
                break;
            case ExternalFormat.Po:
                ParsePo(text, opt);
                break;
            default:
                ParsePlainText(text, opt);
                break;
        }
    }

    // ───────────────────────── CSV / TSV ─────────────────────────

    private void ParseDelimited(string text, ExternalOptions opt)
    {
        _delimiter = opt.Delimiter ?? (Format == ExternalFormat.Tsv ? '\t' : ',');
        var records = SplitRecords(text, _delimiter);
        if (records.Count == 0) { Notes = "文件是空的"; return; }

        var first = records[0];
        _hasHeader = LooksLikeHeader(first.First);
        Headers.Clear();
        if (_hasHeader) Headers.AddRange(first.First);

        var dataRecords = _hasHeader ? records.Skip(1).ToList() : records;

        _sourceColumn = opt.SourceColumn ?? (_hasHeader ? IndexOfAny(Headers, SourceNames) : 0);
        if (_sourceColumn < 0) _sourceColumn = 0;
        var target = opt.TargetColumn ?? (_hasHeader ? IndexOfAny(Headers, TargetNames) : -1);
        _targetColumn = target;

        if (_hasHeader && _targetColumn < 0)
        {
            Headers.Add("译文");
            _targetColumn = Headers.Count - 1;
            Notes = "原文件没有译文列，回写时会新增一列「译文」";
        }
        else if (!_hasHeader && _targetColumn < 0)
        {
            _targetColumn = _sourceColumn + 1;
        }

        SourceHeader = _hasHeader && _sourceColumn < Headers.Count ? Headers[_sourceColumn] : "第" + (_sourceColumn + 1) + "列";
        TargetHeader = _hasHeader && _targetColumn >= 0 && _targetColumn < Headers.Count ? Headers[_targetColumn] : "第" + (_targetColumn + 1) + "列";

        var index = 0;
        foreach (var rec in dataRecords)
        {
            var cells = rec.First;
            _rows.Add(cells);
            if (_sourceColumn >= cells.Count) continue;
            var src = cells[_sourceColumn];
            if (string.IsNullOrWhiteSpace(src) || src.Trim().Length < opt.MinLength) continue;

            var key = _hasHeader ? (IndexOfAny(Headers, KeyNames) is var ki and >= 0 && ki < cells.Count
                ? cells[ki] : (index + 1).ToString(CultureInfo.InvariantCulture)) : (index + 1).ToString(CultureInfo.InvariantCulture);

            var tgt = _targetColumn >= 0 && _targetColumn < cells.Count ? cells[_targetColumn] : "";
            Entries.Add(new ExternalEntry
            {
                Index = Entries.Count,
                Key = key,
                Source = src,
                Target = tgt,
                Locator = "第 " + rec.Second + " 行",
                HasPlaceholder = HasPlaceholder(src)
            });
            index++;
        }
    }

    private static readonly string[] SourceNames =
        { "text", "source", "original", "src", "message", "ja", "jp", "原文", "原始", "テキスト", "content", "body", "value", "name" };

    private static readonly string[] TargetNames =
        { "translation", "translated", "target", "dst", "zh", "zh-cn", "cn", "chinese", "译文", "翻译", "翻訳", "text_zh" };

    private static readonly string[] KeyNames =
        { "id", "key", "no", "index", "uid", "guid", "path", "编号", "序号" };

    private static bool LooksLikeHeader(List<string> first)
    {
        foreach (var c in first)
        {
            var t = c.Trim().ToLowerInvariant();
            if (t.Length == 0 || t.Length > 24) continue;
            if (SourceNames.Contains(t) || TargetNames.Contains(t) || KeyNames.Contains(t)) return true;
        }
        return false;
    }

    private static int IndexOfAny(List<string> list, string[] names)
    {
        for (int i = 0; i < list.Count; i++)
        {
            var t = list[i].Trim().ToLowerInvariant().Trim('"', '\'');
            if (names.Contains(t)) return i;
        }
        return -1;
    }

    // ───────────────────────── JSON ─────────────────────────

    private void ParseJson(string text, ExternalOptions opt)
    {
        try
        {
            _json = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
        }
        catch (Exception ex)
        {
            Notes = "JSON 解析失败：" + ex.Message;
            return;
        }

        var field = opt.TextField;
        switch (_json)
        {
            case JsonObject obj:
                WalkJson(obj, "", opt, obj);
                Notes = "JSON 对象：递归翻译所有字符串值（译文为空则保持原文）";
                break;

            case JsonArray arr:
                if (arr.Count == 0) { Notes = "空数组"; return; }
                if (arr[0] is JsonValue)
                {
                    for (int i = 0; i < arr.Count; i++)
                    {
                        if (arr[i] is JsonValue v && v.TryGetValue<string>(out var s))
                            AddJsonEntry("/" + i, (i + 1).ToString(CultureInfo.InvariantCulture), s, "", opt);
                    }
                    Notes = "字符串数组";
                }
                else
                {
                    var textField = field ?? GuessTextField(arr);
                    if (textField is null) { Notes = "数组元素是对象，但找不到文本字段（试 --field text）"; return; }
                    for (int i = 0; i < arr.Count; i++)
                    {
                        if (arr[i] is not JsonObject o) continue;
                        if (o[textField] is not JsonValue v || !v.TryGetValue<string>(out var s)) continue;
                        var keyField = KeyNames.FirstOrDefault(k => o[k] is JsonValue);
                        var key = keyField is not null && o[keyField] is JsonValue kv2 && kv2.TryGetValue<string>(out var ks)
                            ? ks : (i + 1).ToString(CultureInfo.InvariantCulture);
                        AddJsonEntry("/" + i + "/" + textField, key, s, "", opt);
                    }
                    Notes = "对象数组：翻译字段 " + textField;
                }
                break;

            default:
                Notes = "JSON 根节点既不是对象也不是数组";
                break;
        }
    }

    /// <summary>递归遍历 JSON 对象，把字符串叶子收成条目。</summary>
    private void WalkJson(JsonNode? node, string pointer, ExternalOptions opt, JsonNode root)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var kv in o.ToList())
                {
                    var childPtr = pointer + "/" + kv.Key;
                    if (kv.Value is JsonValue v && v.TryGetValue<string>(out var s))
                        AddJsonEntry(childPtr, kv.Key, s, "", opt);
                    else if (kv.Value is JsonObject or JsonArray)
                        WalkJson(kv.Value, childPtr, opt, root);
                }
                break;
            case JsonArray a:
                for (int i = 0; i < a.Count; i++)
                {
                    var childPtr = pointer + "/" + i;
                    if (a[i] is JsonValue av && av.TryGetValue<string>(out var s))
                        AddJsonEntry(childPtr, (i + 1).ToString(CultureInfo.InvariantCulture), s, "", opt);
                    else if (a[i] is JsonObject or JsonArray)
                        WalkJson(a[i], childPtr, opt, root);
                }
                break;
        }
    }

    private void AddJsonEntry(string pointer, string key, string source, string target, ExternalOptions opt)
    {
        if (string.IsNullOrWhiteSpace(source) || source.Trim().Length < opt.MinLength) return;
        Entries.Add(new ExternalEntry
        {
            Index = Entries.Count,
            Key = key,
            Source = source,
            Target = target,
            Locator = pointer,
            HasPlaceholder = HasPlaceholder(source)
        });
    }

    private static string? GuessTextField(JsonArray arr)
    {
        foreach (var name in new[] { "text", "source", "original", "message", "content", "value", "ja", "原文" })
        {
            foreach (var n in arr)
                if (n is JsonObject o && o[name] is JsonValue) return name;
        }
        // 退而求其次：第一个字符串字段
        foreach (var n in arr)
        {
            if (n is not JsonObject o) continue;
            foreach (var kv in o)
                if (kv.Value is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0) return kv.Key;
        }
        return null;
    }

    // ───────────────────────── JSON Lines ─────────────────────────

    private void ParseJsonLines(string text, ExternalOptions opt)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var field = opt.TextField;
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            _lines.Add(line);
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonNode? node;
            try { node = JsonNode.Parse(line); } catch { continue; }
            switch (node)
            {
                case JsonValue v when v.TryGetValue<string>(out var s):
                    if (!string.IsNullOrWhiteSpace(s) && s.Trim().Length >= opt.MinLength)
                        Entries.Add(new ExternalEntry
                        {
                            Index = Entries.Count, Key = (i + 1).ToString(CultureInfo.InvariantCulture),
                            Source = s, Locator = "第 " + (i + 1) + " 行", HasPlaceholder = HasPlaceholder(s)
                        });
                    break;
                case JsonObject o:
                    var f = field ?? new[] { "text", "source", "message", "content", "original" }.FirstOrDefault(k => o[k] is JsonValue);
                    if (f is null || o[f] is not JsonValue fv || !fv.TryGetValue<string>(out var fs)) break;
                    if (string.IsNullOrWhiteSpace(fs) || fs.Trim().Length < opt.MinLength) break;
                    Entries.Add(new ExternalEntry
                    {
                        Index = Entries.Count, Key = (i + 1).ToString(CultureInfo.InvariantCulture),
                        Source = fs, Locator = "第 " + (i + 1) + " 行/" + f, HasPlaceholder = HasPlaceholder(fs)
                    });
                    break;
            }
        }
        Notes = "JSON Lines：每行一条";
    }

    // ───────────────────────── PO（gettext） ─────────────────────────

    private void ParsePo(string text, ExternalOptions opt)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        string? msgid = null;
        var multiline = false;
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            _lines.Add(line);
            var t = line.TrimStart();
            if (t.StartsWith("msgid ", StringComparison.Ordinal))
            {
                msgid = UnquotePo(t[6..]);
                multiline = false;
            }
            else if (msgid is not null && t.StartsWith('"'))
            {
                // msgid 后面直接跟 "..." 说明是拼接的多行 msgid，这种整条跳过（不然会写错行）
                multiline = true;
            }
            else if (t.StartsWith("msgstr ", StringComparison.Ordinal) && msgid is not null)
            {
                var curr = UnquotePo(t[7..]);
                if (!multiline && !string.IsNullOrWhiteSpace(msgid))
                {
                    Entries.Add(new ExternalEntry
                    {
                        Index = Entries.Count,
                        Key = msgid.Length > 40 ? msgid[..40] + "…" : msgid,
                        Source = msgid,
                        Target = curr,
                        Locator = "第 " + (i + 1) + " 行",
                        HasPlaceholder = HasPlaceholder(msgid)
                    });
                    _poMap.Add((i, msgid));
                }
                msgid = null;
                multiline = false;
            }
        }
        Notes = "gettext PO：只处理单行 msgid/msgstr（多行拼接的条目会跳过）";
    }

    private static string UnquotePo(string s)
    {
        var t = s.Trim();
        if (t.StartsWith('"') && t.EndsWith('"') && t.Length >= 2) t = t[1..^1];
        return t.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");
    }

    private static string QuotePo(string s)
        => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";

    // ───────────────────────── 纯文本 ─────────────────────────

    private void ParsePlainText(string text, ExternalOptions opt)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            _lines.Add(line);
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.Trim().Length < opt.MinLength) continue;
            Entries.Add(new ExternalEntry
            {
                Index = Entries.Count,
                Key = (i + 1).ToString(CultureInfo.InvariantCulture),
                Source = line,
                Locator = "第 " + (i + 1) + " 行",
                HasPlaceholder = HasPlaceholder(line)
            });
        }
        Notes = "纯文本：一行一条";
    }

    // ───────────────────────── 回写 ─────────────────────────

    public string BuildText()
    {
        return Format switch
        {
            ExternalFormat.Csv or ExternalFormat.Tsv => BuildDelimited(),
            ExternalFormat.Json => BuildJson(),
            ExternalFormat.JsonLines => BuildJsonLines(),
            ExternalFormat.Po => BuildPo(),
            _ => BuildPlainText()
        };
    }

    private string BuildDelimited()
    {
        var sb = new StringBuilder();
        if (_hasHeader) sb.AppendLine(JoinRow(Headers));
        var entryByRow = new Dictionary<int, ExternalEntry>();
        foreach (var e in Entries) entryByRow[e.Index] = e;

        int entryIndex = 0;
        foreach (var cells in _rows)
        {
            if (_sourceColumn < cells.Count && !string.IsNullOrWhiteSpace(cells[_sourceColumn]))
            {
                if (entryByRow.TryGetValue(entryIndex, out var e))
                {
                    if (!string.IsNullOrEmpty(e.Target))
                    {
                        while (cells.Count <= _targetColumn) cells.Add("");
                        if (_targetColumn >= 0) cells[_targetColumn] = e.Target;
                    }
                    entryIndex++;
                }
            }
            sb.AppendLine(JoinRow(cells));
        }
        return sb.ToString();
    }

    private string JoinRow(List<string> cells) => string.Join(_delimiter, cells.Select(Escape));

    private string Escape(string s)
    {
        if (s.Contains('"') || s.Contains(_delimiter) || s.Contains('\n') || s.Contains('\r'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }

    private string BuildJson()
    {
        if (_json is null) return "";
        foreach (var e in Entries)
        {
            if (string.IsNullOrEmpty(e.Target)) continue;
            var parts = e.Locator.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            SetJsonValue(_json, parts, e.Target);
        }
        return _json.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    private static void SetJsonValue(JsonNode root, string[] parts, string value)
    {
        JsonNode? cur = root;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (cur is JsonObject o) cur = o[parts[i]];
            else if (cur is JsonArray a && int.TryParse(parts[i], out var idx) && idx < a.Count) cur = a[idx];
            else return;
        }
        if (cur is null) return;
        var last = parts[^1];
        if (cur is JsonObject oo) oo[last] = JsonValue.Create(value);
        else if (cur is JsonArray aa && int.TryParse(last, out var li) && li < aa.Count) aa[li] = JsonValue.Create(value);
    }

    private string BuildJsonLines()
    {
        var result = new List<string>(_lines);
        var byLine = Entries.ToDictionary(e => ParseLineNo(e.Locator), e => e);
        for (int i = 0; i < result.Count; i++)
        {
            if (!byLine.TryGetValue(i + 1, out var e)) continue;
            if (string.IsNullOrEmpty(e.Target)) continue;
            JsonNode? node;
            try { node = JsonNode.Parse(result[i]); } catch { continue; }
            if (node is JsonValue)
            {
                result[i] = JsonValue.Create(e.Target)!.ToJsonString(new JsonSerializerOptions
                { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            }
            else if (node is JsonObject o)
            {
                var f = o.FirstOrDefault(kv => kv.Value is JsonValue jv && jv.TryGetValue<string>(out var sv) && sv == e.Source).Key;
                if (f is null) f = new[] { "text", "source", "message", "content", "original" }.FirstOrDefault(k => o[k] is JsonValue);
                if (f is null) continue;
                o[f] = e.Target;
                result[i] = o.ToJsonString(new JsonSerializerOptions
                { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            }
        }
        return string.Join("\n", result);
    }

    private static int ParseLineNo(string locator)
    {
        var digits = new string(locator.Where(char.IsDigit).TakeWhile(_ => true).ToArray());
        return int.TryParse(digits, out var n) ? n : 0;
    }

    private string BuildPo()
    {
        var result = new List<string>(_lines);
        foreach (var e in Entries)
        {
            if (string.IsNullOrEmpty(e.Target)) continue;
            var lineNo = ParseLineNo(e.Locator);          // locator 记的就是 msgstr 所在行（1 基）
            var idx = lineNo - 1;
            if (idx < 0 || idx >= result.Count) continue;
            var line = result[idx];
            if (!line.TrimStart().StartsWith("msgstr ", StringComparison.Ordinal)) continue;
            var indent = line[..(line.Length - line.TrimStart().Length)];
            result[idx] = indent + "msgstr " + QuotePo(e.Target);
        }
        return string.Join("\n", result);
    }

    private string BuildPlainText()
    {
        var result = new List<string>(_lines);
        var byLine = Entries.ToDictionary(e => ParseLineNo(e.Locator), e => e);
        for (int i = 0; i < result.Count; i++)
            if (byLine.TryGetValue(i + 1, out var e) && !string.IsNullOrEmpty(e.Target)) result[i] = e.Target;
        return string.Join("\n", result);
    }

    /// <summary>保存时如果原编码写不下（比如 Shift-JIS 写中文），会退回 UTF-8 并在这里说明。</summary>
    public string EncodingNote { get; private set; } = "";

    /// <summary>按原文件编码生成字节；写不下时退回 UTF-8。</summary>
    public byte[] BuildBytes()
    {
        var text = BuildText();
        EncodingNote = "";
        try
        {
            var strict = (Encoding)_encoding.Clone();
            strict.EncoderFallback = EncoderFallback.ExceptionFallback;
            var body = strict.GetBytes(text);
            var preamble = _bom ? new UTF8Encoding(true).GetPreamble() : Array.Empty<byte>();
            if (_bom && _encoding is not UTF8Encoding)
            {
                // 原文件是 UTF-16 之类带 BOM 的编码，交给 encoding 自己处理
                var enc2 = _bom ? new UnicodeEncoding(false, true) : strict;
                return enc2.GetPreamble().Concat(enc2.GetBytes(text)).ToArray();
            }
            return preamble.Concat(body).ToArray();
        }
        catch (EncoderFallbackException)
        {
            EncodingNote = $"原编码（{_encoding.WebName}）无法表示译文，已改用 UTF-8 保存";
            return new UTF8Encoding(false).GetBytes(text);
        }
    }

    public void Save(string path, bool backup = true)
    {
        var sameFile = path.Equals(Path, StringComparison.OrdinalIgnoreCase);
        if (backup && sameFile && File.Exists(path))
        {
            var bak = path + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(path, bak, true);
        }

        File.WriteAllBytes(path, BuildBytes());
    }

    // ───────────────────────── 工具 ─────────────────────────

    private static bool HasPlaceholder(string s)
        => s.Contains('\\') || s.Contains('%') || s.Contains('{') || s.Contains('[') || s.Contains('⟦');

    private static List<(List<string> First, int Second)> SplitRecords(string text, char delimiter)
    {
        var records = new List<(List<string>, int)>();
        var cells = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        int lineNo = 1;
        int recordStartLine = 1;
        bool any = false;

        for (int i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQuotes = false;
                }
                else
                {
                    if (c == '\n') lineNo++;
                    sb.Append(c);
                }
            }
            else if (c == '"') { inQuotes = true; any = true; }
            else if (c == delimiter) { cells.Add(sb.ToString()); sb.Clear(); any = true; }
            else if (c == '\r') { }
            else if (c == '\n')
            {
                cells.Add(sb.ToString());
                sb.Clear();
                if (any || cells.Count > 1 || cells[0].Length > 0)
                {
                    records.Add((new List<string>(cells), recordStartLine));
                    cells.Clear();
                    any = false;
                }
                lineNo++;
                recordStartLine = lineNo;
            }
            else { sb.Append(c); any = true; }
        }
        cells.Add(sb.ToString());
        if (any || cells.Count > 1 || cells[0].Length > 0)
            records.Add((cells, recordStartLine));
        return records;
    }
}
