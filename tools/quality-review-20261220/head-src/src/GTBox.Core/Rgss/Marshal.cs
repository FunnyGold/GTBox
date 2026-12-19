using System.Text;

namespace GTBox.Core.Rgss;

/// <summary>Ruby Marshal 流里的一处字符串（带字节位置，用于“原样拼接”式回写）。</summary>
public sealed class MarshalString
{
    public string Path { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Ivar { get; set; } = "";
    public int CommandCode { get; set; } = -1;
    /// <summary>长度前缀在文件中的起点与长度</summary>
    public int LengthPrefixStart { get; set; }
    public int LengthPrefixLength { get; set; }
    /// <summary>字符串负载（不含长度前缀）</summary>
    public int PayloadStart { get; set; }
    public int PayloadLength { get; set; }
    public byte[] Bytes { get; set; } = Array.Empty<byte>();
    public bool IvarWrapped { get; set; }
    public string? DeclaredEncoding { get; set; }
    public int Ordinal { get; set; }

    public string Decode(Encoding? enc = null)
    {
        enc ??= new UTF8Encoding(false);
        return enc.GetString(Bytes);
    }
}

/// <summary>Marshal 里的标量（整数/布尔/字符串），带字节区间，用于改存档。</summary>
public sealed class MarshalScalar
{
    public string Kind { get; set; } = "int";     // int / bool / string
    public string Path { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Ivar { get; set; } = "";
    public string? Key { get; set; }
    public int Start { get; set; }          // 含类型标记
    public int End { get; set; }
    public int PayloadStart { get; set; }   // int：长整数编码起点
    public int PayloadLength { get; set; }
    public long IntValue { get; set; }
    public bool BoolValue { get; set; }
    public string? StringValue { get; set; }
    public int Ordinal { get; set; }
}

public sealed class MarshalParseException : Exception
{
    public MarshalParseException(string message, int offset) : base($"{message}（偏移 0x{offset:X}）") { }
}

/// <summary>
/// Ruby Marshal 4.8 解析器。只做“定位”：把整棵树走完，收集每个字符串的字节范围与语义路径，
/// 不重建对象图 —— 回写时按字节拼接，其余字节（类名、ivar、链接、编码标记）全部原样保留。
/// </summary>
public sealed class MarshalDocument
{
    public byte[] Raw { get; }
    /// <summary>是否完整解析到文件末尾（false 表示尾部有未识别的数据，回写仍只动已解析的字符串）</summary>
    public bool Complete { get; private set; }
    public List<MarshalString> Strings { get; } = new();
    public List<MarshalScalar> Scalars { get; } = new();
    private readonly List<byte[]> _symbols = new();
    public IReadOnlyList<string> SymbolNames => _symbols.Select(b => Encoding.UTF8.GetString(b)).ToList();

    private MarshalDocument(byte[] raw) => Raw = raw;

    public static MarshalDocument Parse(byte[] raw)
    {
        var doc = new MarshalDocument(raw);
        var p = new Parser(raw, doc);
        try { p.Run(); }
        catch (MarshalParseException ex) { throw new MarshalParseException(ex.Message + "  ← 对象栈: " + p.FrameText + "  ← 最近节点: " + p.TraceText, 0); }
        return doc;
    }

    /// <summary>按“长度前缀 + 负载”替换字符串，其余字节完全不动。</summary>
    public byte[] Splice(IReadOnlyDictionary<int, byte[]> replacements)
    {
        if (replacements.Count == 0) return Raw;
        var ordered = Strings.Where(s => replacements.ContainsKey(s.Ordinal))
                             .OrderBy(s => s.PayloadStart).ToList();
        using var ms = new MemoryStream(Raw.Length + 1024);
        int cursor = 0;
        foreach (var s in ordered)
        {
            if (s.PayloadStart < cursor) continue;
            ms.Write(Raw, cursor, s.LengthPrefixStart - cursor);
            var payload = replacements[s.Ordinal];
            var len = MarshalWriter.WriteLong(payload.Length);
            ms.Write(len, 0, len.Length);
            ms.Write(payload, 0, payload.Length);
            cursor = s.PayloadStart + s.PayloadLength;
        }
        ms.Write(Raw, cursor, Raw.Length - cursor);
        return ms.ToArray();
    }

    /// <summary>按任意字节区间替换（整数/布尔用），其余字节原样保留。</summary>
    public byte[] SpliceRaw(IReadOnlyList<(int Start, int End, byte[] Bytes)> edits)
    {
        if (edits.Count == 0) return Raw;
        using var ms = new MemoryStream(Raw.Length + 256);
        int cursor = 0;
        foreach (var e in edits.OrderBy(x => x.Start))
        {
            if (e.Start < cursor || e.End < e.Start || e.End > Raw.Length) continue;
            ms.Write(Raw, cursor, e.Start - cursor);
            ms.Write(e.Bytes, 0, e.Bytes.Length);
            cursor = e.End;
        }
        ms.Write(Raw, cursor, Raw.Length - cursor);
        return ms.ToArray();
    }
    private sealed class Parser
    {
        private readonly byte[] _d;
        private readonly MarshalDocument _doc;
        private int _pos;
        private int _depth;
        private readonly List<string> _trace = new();
        private readonly List<(int start, string cls, int count, int index)> _frames = new();

        public string FrameText => string.Join(" | ", _frames.Select(fr => $"{fr.cls}@0x{fr.start:X} {fr.index}/{fr.count}"));

        private void Trace(string what)
        {
            _trace.Add($"0x{_pos:X5} {what}");
            if (_trace.Count > 12) _trace.RemoveAt(0);
        }

        public string TraceText => string.Join(" | ", _trace.TakeLast(26));

        public Parser(byte[] data, MarshalDocument doc) { _d = data; _doc = doc; }

        public void Run()
        {
            if (_d.Length < 2 || _d[0] != 0x04) throw new MarshalParseException("不是 Ruby Marshal 数据（缺少 0x04 头）", 0);
            _pos = 0;
            // RGSS 的存档有时会把多个 Marshal 流首尾相接写在同一个文件里，
            // 所以这里按 "04 08 + 一个对象" 循环解析到文件末尾。
            while (_pos < _d.Length)
            {
                if (_d[_pos] != 0x04 || _pos + 1 >= _d.Length) { _doc.Complete = false; break; }
                var minor = _d[_pos + 1];
                if (minor < 0x08) { _doc.Complete = false; break; }
                _pos += 2;
                ParseValue("", "", "", -1);
            }
            if (_pos == _d.Length) _doc.Complete = true;
        }

        private byte B() { if (_pos >= _d.Length) throw new MarshalParseException("数据意外结束", _pos); return _d[_pos++]; }

        private long L()
        {
            int c = (sbyte)B();
            if (c == 0) return 0;
            if (c > 0)
            {
                if (c > 4 && c < 128) return c - 5;
                long x = 0;
                for (int i = 0; i < c; i++) x |= (long)B() << (8 * i);   // Ruby: little-endian
                return x;
            }
            if (c > -129 && c < -4) return c + 5;
            int n = -c;
            long v = 0;
            for (int i = 0; i < n; i++) v |= (long)B() << (8 * i);
            long signBit = 1L << (8 * n - 1);
            if ((v & signBit) != 0) v -= 1L << (8 * n);
            return v;
        }

        private byte[] RawBytes(int n)
        {
            if (n < 0 || _pos + n > _d.Length) throw new MarshalParseException($"长度越界：{n}", _pos);
            var b = new byte[n];
            Array.Copy(_d, _pos, b, 0, n);
            _pos += n;
            return b;
        }

        private void ParseValue(string path, string cls, string ivar, int code, string? hashKey = null)
        {
            if (++_depth > 200) throw new MarshalParseException("嵌套过深", _pos);
            var tag = (char)B();
            Trace($"0x{_pos - 1:X4} {(char.IsControl(tag) ? ((int)tag).ToString("X2") : tag.ToString())} {cls} {path.Split('.').LastOrDefault()}");
            switch (tag)
            {
                case '0':
                    break;
                case 'T':
                case 'F':
                    _doc.Scalars.Add(new MarshalScalar
                    {
                        Kind = "bool", Path = path, ClassName = cls, Ivar = ivar, Key = hashKey,
                        Start = _pos - 1, End = _pos, BoolValue = tag == 'T', Ordinal = _doc.Scalars.Count
                    });
                    break;
                case 'i':
                {
                    int tagStart = _pos - 1;
                    int payloadStart = _pos;
                    var value = L();
                    _doc.Scalars.Add(new MarshalScalar
                    {
                        Kind = "int", Path = path, ClassName = cls, Ivar = ivar, Key = hashKey,
                        Start = tagStart, End = _pos, PayloadStart = payloadStart,
                        PayloadLength = _pos - payloadStart, IntValue = value, Ordinal = _doc.Scalars.Count
                    });
                    break;
                }
                case 'l':
                    ParseBignum();
                    break;
                case 'f':
                {
                    // Ruby 的 float 是 'f' + 长度 + ASCII 数字（不是 \0 结尾）
                    int flen = (int)L();
                    if (flen < 0 || _pos + flen > _d.Length)
                        throw new MarshalParseException("浮点长度异常", _pos);
                    _pos += flen;
                    break;
                }
                case ':':
                    ParseSymbol();
                    break;
                case ';':
                    L();
                    break;
                case '@':
                    L();
                    break;
                case '"':
                    ParseString(path, cls, ivar, code, false, null);
                    break;
                case 'I':
                    ParseIvarWrapped(path, cls, ivar, code);
                    break;
                case '[':
                    ParseArray(path, cls, ivar, code);
                    break;
                case '{':
                    ParseHash(path, cls, ivar, code, false);
                    break;
                case '}':
                    ParseHash(path, cls, ivar, code, true);
                    break;
                case 'o':
                    ParseObject(path, cls, ivar, code);
                    break;
                case 'S':
                    ParseStruct(path, cls, ivar, code);
                    break;
                case 'u':
                    ReadSymbolRef();
                    ParseString(path, cls, ivar, code, false, "binary");
                    break;
                case 'U':
                case 'd':
                case 'C':
                    ReadSymbolRef();
                    ParseValue(path, cls, ivar, code);
                    break;
                case 'e':
                    ReadSymbolRef();
                    ParseValue(path, cls, ivar, code);
                    break;
                case 'c': case 'm': case 'M':
                    ReadSymbolRef(true);
                    break;
                case '/':
                    ParseString(path, cls, ivar, code, false, "regexp");
                    B();
                    break;
                default:
                    throw new MarshalParseException($"未知的 Marshal 标记 '{(char)tag}' (0x{(byte)tag:X2})", _pos - 1);
            }
            _depth--;
        }

        private void ParseBignum()
        {
            B(); // sign
            long words = L();
            if (words < 0 || words > 1024) throw new MarshalParseException("Bignum 长度异常", _pos);
            _pos += (int)(words * 2);
        }

        private void ParseSymbol()
        {
            var len = (int)L();
            var bytes = RawBytes(len);
            _doc._symbols.Add(bytes);
        }

        private string SymbolName(int index) =>
            index >= 0 && index < _doc._symbols.Count ? Encoding.UTF8.GetString(_doc._symbols[index]) : "";
        /// <summary>
        /// ivar / 类名在 Marshal 里是 symbol：首次出现用 :name，之后可能出现 ;index 符号链接。
        /// RGSS3 的类名（c / m / M）会写成“裸符号”（长度 + 字节，没有冒号标记），allowRaw 兼容这种写法。
        /// </summary>
        private string ReadSymbolRef(bool allowRaw = false)
        {
            var tag = (char)Peek();
            if (tag == ':')
            {
                B();
                var len = (int)L();
                var bytes = RawBytes(len);
                _doc._symbols.Add(bytes);
                return Encoding.UTF8.GetString(bytes);
            }
            if (tag == ';')
            {
                B();
                var idx = (int)L();
                return SymbolName(idx);
            }
            if (allowRaw)
            {
                var len = (int)L();
                var bytes = RawBytes(len);
                _doc._symbols.Add(bytes);
                return Encoding.UTF8.GetString(bytes);
            }
            throw new MarshalParseException($"期望 symbol，实际 '{(char)tag}'", _pos);
        }

        private void ParseString(string path, string cls, string ivar, int code, bool wrapped, string? declared)
        {
            int prefixStart = _pos;
            var len = (int)L();
            int prefixLen = _pos - prefixStart;
            int payloadStart = _pos;
            var bytes = RawBytes(len);
            _doc.Strings.Add(new MarshalString
            {
                Path = path,
                ClassName = cls,
                Ivar = ivar,
                CommandCode = code,
                LengthPrefixStart = prefixStart,
                LengthPrefixLength = prefixLen,
                PayloadStart = payloadStart,
                PayloadLength = len,
                Bytes = bytes,
                IvarWrapped = wrapped,
                DeclaredEncoding = declared,
                Ordinal = _doc.Strings.Count
            });
        }

        private void ParseIvarWrapped(string path, string cls, string ivar, int code)
        {
            // 'I' 后面跟一个值（通常是 String），再跟 ivar 表
            var tag = (char)Peek();
            if (tag == '"')
            {
                B();
                ParseString(path, cls, ivar, code, true, null);
                int count = (int)L();
                for (int i = 0; i < count; i++)
                {
                    var name = ReadSymbolRef();
                    var valueTag = (char)Peek();
                    if (valueTag == 'T' || valueTag == 'F')
                    {
                        B();
                        if (name == "E" && valueTag == 'T')
                            _doc.Strings[^1].DeclaredEncoding = "UTF-8";
                    }
                    else if (valueTag == ':')
                    {
                        B();
                        var encLen = (int)L();
                        var encName = Encoding.UTF8.GetString(RawBytes(encLen));
                        _doc.Strings[^1].DeclaredEncoding = encName;
                    }
                    else
                    {
                        ParseValue(path + "." + name, cls, name, code);
                    }
                }
            }
            else
            {
                ParseValue(path, cls, ivar, code);
                int count = (int)L();
                for (int i = 0; i < count; i++)
                {
                    var name = ReadSymbolRef();
                    ParseValue(path + "." + name, cls, name, code);
                }
            }
        }

        private byte Peek()
        {
            if (_pos >= _d.Length) throw new MarshalParseException("数据意外结束", _pos);
            return _d[_pos];
        }

        private void ParseArray(string path, string cls, string ivar, int code)
        {
            int n = (int)L();
            if (n < 0 || n > 5_000_000) throw new MarshalParseException($"数组长度异常：{n}", _pos);
            for (int i = 0; i < n; i++)
            {
                var childPath = string.IsNullOrEmpty(path) ? $"[{i}]" : $"{path}[{i}]";
                ParseValue(childPath, cls, ivar, code);
            }
        }

        private void ParseHash(string path, string cls, string ivar, int code, bool withDefault)
        {
            int n = (int)L();
            for (int i = 0; i < n; i++)
            {
                var (keyText, keySegment) = ReadHashKey(path, cls, ivar, code, i);
                var valuePath = string.IsNullOrEmpty(keySegment) ? $"{path}{{v{i}}}" : path + keySegment;
                ParseValue(valuePath, cls, ivar, code, keyText);
            }
            if (withDefault) ParseValue(path + "{default}", cls, ivar, code);
        }

        /// <summary>读 hash 的键：常见是 symbol / 整数 / 字符串；其它类型退化为位置编号。</summary>
        private (string keyText, string pathSegment) ReadHashKey(string path, string cls, string ivar, int code, int index)
        {
            var tag = (char)Peek();
            switch (tag)
            {
                case ':':
                {
                    B(); // 消费冒号
                    var name = ReadSymbolName();
                    return (name, "[" + name + "]");
                }
                case 'i':
                {
                    B();
                    var v = L();
                    return (v.ToString(), "[" + v + "]");
                }
                case '"':
                {
                    B();
                    var len = (int)L();
                    var bytes = RawBytes(len);
                    var s = Encoding.UTF8.GetString(bytes);
                    var seg = s.All(c => char.IsLetterOrDigit(c) || c is '_' or '@' or '$')
                        ? "[" + s + "]"
                        : "[\"" + s.Replace("\"", "\\\"") + "\"]";
                    return (s, seg);
                }
                default:
                {
                    ParseValue($"{path}{{k{index}}}", cls, ivar, code);
                    return ("", null!);
                }
            }
        }

        private string ReadSymbolName()
        {
            var len = (int)L();
            var bytes = RawBytes(len);
            _doc._symbols.Add(bytes);
            return Encoding.UTF8.GetString(bytes);
        }

        private void ParseObject(string path, string parentCls, string parentIvar, int parentCode)
        {
            int objStart = _pos - 1;
            var cls = ReadSymbolRef();
            int n = (int)L();
            _frames.Add((objStart, cls, n, 0));
            int code = -1;
            for (int i = 0; i < n; i++)
            {
                var name = ReadSymbolRef();
                var childPath = string.IsNullOrEmpty(path) ? name : path + "." + name;
                if (cls == "RPG::EventCommand" && name == "@code" && Peek() == (byte)'i')
                {
                    B();
                    code = (int)L();
                    continue;
                }
                ParseValue(childPath, cls, name, code);
                if (_frames.Count > 0) { var fr = _frames[^1]; _frames[^1] = (fr.start, fr.cls, fr.count, fr.index + 1); }
            }
            _frames.RemoveAt(_frames.Count - 1);
        }

        private void ParseStruct(string path, string parentCls, string parentIvar, int parentCode)
        {
            var cls = ReadSymbolRef();
            int n = (int)L();
            for (int i = 0; i < n; i++)
            {
                var name = ReadSymbolRef();
                var childPath = string.IsNullOrEmpty(path) ? name : path + "." + name;
                ParseValue(childPath, cls, name, parentCode);
            }
        }
    }
}

public static class MarshalWriter
{
    /// <summary>Ruby 的 long 编码（符号位 + 变长整数）。</summary>
    public static byte[] WriteLong(long x)
    {
        if (x == 0) return new byte[] { 0 };
        if (x > 0 && x < 123) return new byte[] { (byte)(x + 5) };
        if (x < 0 && x > -124) return new byte[] { (byte)((x - 5) & 0xff) };
        bool negative = x < 0;
        var buf = new byte[8];
        int len = 0;
        for (int i = 0; i < 8; i++)
        {
            buf[i] = (byte)(x & 0xff);
            x >>= 8;
            if (x == 0) { len = i + 1; break; }
            if (x == -1) { len = i + 1; break; }
        }
        var outBytes = new byte[len + 1];
        outBytes[0] = negative ? (byte)(256 - len) : (byte)len;
        for (int i = 0; i < len; i++) outBytes[i + 1] = buf[i];    // Ruby: little-endian
        return outBytes;
    }

    public static byte[] Symbol(string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name);
        var len = WriteLong(bytes.Length);
        var result = new byte[1 + len.Length + bytes.Length];
        result[0] = (byte)':';
        len.CopyTo(result, 1);
        bytes.CopyTo(result, 1 + len.Length);
        return result;
    }

    public static byte[] Utf8String(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var len = WriteLong(bytes.Length);
        using var ms = new MemoryStream();
        ms.WriteByte((byte)'I');
        ms.WriteByte((byte)'"');
        ms.Write(len);
        ms.Write(bytes);
        ms.Write(WriteLong(1));
        ms.Write(Symbol("E"));
        ms.WriteByte((byte)'T');
        return ms.ToArray();
    }
}
