using System.Globalization;
using System.Text;

namespace GTBox.Core.Saves;

public enum JsonKind { Object, Array, String, Number, Bool, Null }

/// <summary>JSON 文本里的一个节点，带原始字节区间，用于"只替换这个值"式修改。</summary>
public sealed class JsonNodeInfo
{
    public JsonKind Kind { get; init; }
    public string Path { get; init; } = "";
    public int Start { get; set; }
    public int End { get; set; }
    public string Raw { get; set; } = "";
    public string? StringValue { get; init; }
    public JsonNodeInfo? Parent { get; set; }
    public List<JsonNodeInfo> Children { get; } = new();
    public string? Key { get; init; }

    public bool IsScalar => Kind is JsonKind.Number or JsonKind.String or JsonKind.Bool or JsonKind.Null;

    public double? AsNumber()
        => Kind == JsonKind.Number && double.TryParse(Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
}

/// <summary>
/// 轻量 JSON 解析器：只为了定位，不为了建模。
/// 记录每个值的字符区间，修改时替换区间文本，其余字节（含空格、键顺序、转义写法）原样保留。
/// </summary>
public sealed class JsonTextDocument
{
    private readonly string _text;

    public JsonNodeInfo Root { get; }
    public List<JsonNodeInfo> All { get; } = new();

    private JsonTextDocument(string text, JsonNodeInfo root)
    {
        _text = text;
        Root = root;
    }

    public string Text => _text;

    public static JsonTextDocument Parse(string text)
    {
        var parser = new Parser(text);
        var root = parser.ParseValue("", null, null);
        var doc = new JsonTextDocument(text, root);
        doc.All.AddRange(parser.Nodes);
        return doc;
    }

    public IEnumerable<JsonNodeInfo> Scalars => All.Where(n => n.IsScalar);

    public JsonNodeInfo? Find(string path) => All.FirstOrDefault(n => n.Path == path);

    /// <summary>把一个标量节点替换成新的字面量（数字/布尔/字符串）。</summary>
    public string Replace(JsonNodeInfo node, string newLiteral)
    {
        if (node.Start < 0 || node.End < node.Start || node.End > _text.Length)
            throw new InvalidOperationException("节点区间无效");
        return _text[..node.Start] + newLiteral + _text[node.End..];
    }

    public static string NumberLiteral(double value)
        => value == Math.Floor(value) && Math.Abs(value) < 9e15
            ? ((long)value).ToString(CultureInfo.InvariantCulture)
            : value.ToString("R", CultureInfo.InvariantCulture);

    public static string StringLiteral(string value)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    private sealed class Parser
    {
        private readonly string _s;
        private int _pos;
        private readonly List<JsonNodeInfo> _all = new();
        public IReadOnlyList<JsonNodeInfo> Nodes => _all;

        public Parser(string s) => _s = s;

        private void Ws()
        {
            while (_pos < _s.Length && (_s[_pos] is ' ' or '\t' or '\r' or '\n')) _pos++;
        }

        private char Peek()
        {
            if (_pos >= _s.Length) throw new FormatException("JSON 意外结束");
            return _s[_pos];
        }

        public JsonNodeInfo ParseValue(string path, JsonNodeInfo? parent, string? key)
        {
            Ws();
            var c = Peek();
            JsonNodeInfo node;
            switch (c)
            {
                case '{': node = ParseObject(path, parent, key); break;
                case '[': node = ParseArray(path, parent, key); break;
                case '"':
                {
                    int start = _pos;
                    var value = ReadString();
                    node = new JsonNodeInfo
                    {
                        Kind = JsonKind.String, Path = path, Start = start, End = _pos,
                        Raw = _s[start.._pos], StringValue = value, Parent = parent, Key = key
                    };
                    break;
                }
                default:
                {
                    int start = _pos;
                    while (_pos < _s.Length && _s[_pos] is not (',' or '}' or ']' or ' ' or '\t' or '\r' or '\n')) _pos++;
                    var raw = _s[start.._pos];
                    var kind = raw switch
                    {
                        "true" or "false" => JsonKind.Bool,
                        "null" => JsonKind.Null,
                        _ => JsonKind.Number
                    };
                    if (kind == JsonKind.Number && !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                        throw new FormatException("无法识别 JSON 值：" + raw);
                    node = new JsonNodeInfo
                    {
                        Kind = kind, Path = path, Start = start, End = _pos, Raw = raw, Parent = parent, Key = key
                    };
                    break;
                }
            }
            _all.Add(node);
            return node;
        }

        private JsonNodeInfo ParseObject(string path, JsonNodeInfo? parent, string? key)
        {
            int start = _pos;
            _pos++; // {
            var node = new JsonNodeInfo { Kind = JsonKind.Object, Path = path, Start = start, Parent = parent, Key = key };
            Ws();
            if (Peek() == '}') { _pos++; node.End = _pos; return node; }
            while (true)
            {
                Ws();
                if (Peek() != '"') throw new FormatException("对象键必须是字符串");
                var memberKey = ReadString();
                Ws();
                if (Peek() != ':') throw new FormatException("缺少冒号");
                _pos++;
                var childPath = AppendKey(path, memberKey);
                var child = ParseValue(childPath, node, memberKey);
                node.Children.Add(child);
                Ws();
                if (Peek() == ',') { _pos++; continue; }
                if (Peek() == '}') { _pos++; break; }
                throw new FormatException("对象中缺少逗号或右花括号");
            }
            node.End = _pos;
            return node;
        }

        private JsonNodeInfo ParseArray(string path, JsonNodeInfo? parent, string? key)
        {
            int start = _pos;
            _pos++; // [
            var node = new JsonNodeInfo { Kind = JsonKind.Array, Path = path, Start = start, Parent = parent, Key = key };
            Ws();
            if (Peek() == ']') { _pos++; node.End = _pos; return node; }
            int i = 0;
            while (true)
            {
                var childPath = $"{path}[{i}]";
                var child = ParseValue(childPath, node, null);
                node.Children.Add(child);
                i++;
                Ws();
                if (Peek() == ',') { _pos++; continue; }
                if (Peek() == ']') { _pos++; break; }
                throw new FormatException("数组中缺少逗号或右方括号");
            }
            node.End = _pos;
            return node;
        }

        private string ReadString()
        {
            _pos++; // "
            var sb = new StringBuilder();
            while (true)
            {
                if (_pos >= _s.Length) throw new FormatException("字符串未结束");
                var c = _s[_pos++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                if (_pos >= _s.Length) throw new FormatException("转义未结束");
                var e = _s[_pos++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (_pos + 4 > _s.Length) throw new FormatException("\\u 转义不完整");
                        sb.Append((char)Convert.ToInt32(_s.Substring(_pos, 4), 16));
                        _pos += 4;
                        break;
                    default: throw new FormatException("未知转义 \\" + e);
                }
            }
            return sb.ToString();
        }

        private static string AppendKey(string path, string key)
        {
            bool simple = key.Length > 0 && (char.IsLetter(key[0]) || key[0] is '_' or '$' or '@' || key.All(char.IsDigit));
            foreach (var c in key)
                if (!(char.IsLetterOrDigit(c) || c is '_' or '$' or '@')) { simple = false; break; }
            if (simple) return path.Length == 0 ? key : path + "." + key;
            var escaped = key.Replace("\\", "\\\\").Replace("\"", "\\\"");
            return path + "[\"" + escaped + "\"]";
        }
    }
}
