using System.IO.Compression;
using System.Text;

namespace GTBox.Core.Engines;

/// <summary>
/// Ren'Py 的 .rpa 归档（只读）。
/// 格式：首行 <c>RPA-3.0 &lt;索引偏移十六进制&gt; &lt;key 十六进制&gt;</c>，
/// 索引在偏移处，是 <b>zlib 压缩的 Python pickle</b>：{ "game/script.rpy": [(offset, length, prefix), ...] }。
/// 实际数据偏移要和 key 异或。这里只实现读取，绝不改原包。
/// </summary>
public sealed class RpaArchive
{
    public sealed class Entry
    {
        public string Name { get; init; } = "";
        public long Offset { get; init; }
        public int Length { get; init; }
        public byte[] Prefix { get; init; } = Array.Empty<byte>();

        /// <summary>索引里这个文件分成多段存的（我们只实现了单段读取）。</summary>
        public bool Split { get; init; }

        public string Extension => Path.GetExtension(Name).ToLowerInvariant();

        /// <summary>能不能安全解包：不能是绝对路径、不能跳出目标目录、不能是分片。</summary>
        public bool CanExtract =>
            !Split &&
            !Name.StartsWith('/') && !Name.StartsWith('\\') &&
            (Name.Length < 2 || Name[1] != ':') &&
            !Name.Split('/', '\\').Any(seg => seg == "..");
    }

    public string FilePath { get; }
    public string Version { get; }
    public List<Entry> Entries { get; } = new();

    private readonly long _key;

    private RpaArchive(string filePath, string version, long key)
    {
        FilePath = filePath;
        Version = version;
        _key = key;
    }

    /// <summary>读归档索引；不是 rpa 或索引损坏就抛异常（调用方自己兜）。</summary>
    public static RpaArchive Open(string path)
    {
        using var fs = File.OpenRead(path);
        var header = ReadLine(fs);
        // RPA-3.0 <offset> <key> / RPA-3.2 同格式；RPA-2.0 <offset>；RPA-1.0 <offset>
        var parts = header.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !parts[0].StartsWith("RPA-", StringComparison.Ordinal))
            throw new InvalidDataException("不是 Ren'Py .rpa 归档（首行不匹配）");

        var version = parts[0][4..];
        var offset = Convert.ToInt64(parts[1], 16);
        var key = parts.Length > 2 ? Convert.ToInt64(parts[2], 16) : 0L;

        var archive = new RpaArchive(path, version, key);
        if (offset <= 0 || offset >= fs.Length)
            throw new InvalidDataException("索引偏移不合法");

        fs.Seek(offset, SeekOrigin.Begin);
        using var z = new ZLibStream(fs, CompressionMode.Decompress, leaveOpen: true);
        using var ms = new MemoryStream();
        z.CopyTo(ms);
        ms.Position = 0;

        var index = new PickleReader(ms).ReadObject();
        if (index is not Dictionary<object, object> dict)
            throw new InvalidDataException("索引不是字典");

        foreach (var (k, v) in dict)
        {
            if (k is not string name) continue;
            var chunks = v switch
            {
                List<object> list => list,
                Tuple<object> one => new List<object> { one.Item1 },
                _ => null
            };
            if (chunks is null || chunks.Count == 0) continue;

            // 每个条目可能分片；这里把分片拼成"首段偏移 + 总长 + 前缀"，够读文本用
            var first = chunks[0] as Tuple<object, object, object>;
            if (first is null) continue;
            var start = Convert.ToInt64(first.Item1);
            var length = Convert.ToInt32(first.Item2);
            // RPA-3.x 里偏移和长度都异或了 key（Ren'Py archive.py 的做法），2.0/1.0 不用
            if (archive.Version.StartsWith("3"))
            {
                start ^= archive._key;
                length ^= (int)archive._key;
            }
            var prefix = first.Item3 switch
            {
                byte[] b => b,
                string s => Encoding.Latin1.GetBytes(s),
                _ => Array.Empty<byte>()
            };
            archive.Entries.Add(new Entry
            {
                Name = name, Offset = start, Length = length, Prefix = prefix,
                Split = chunks.Count > 1      // 分片条目只读首段会得到截断内容 → 禁止解包
            });
        }
        return archive;
    }

    public IEnumerable<Entry> ByExtension(params string[] exts)
        => Entries.Where(e => exts.Contains(e.Extension));

    /// <summary>把一个条目读成字节。分片条目会抛异常（见 <see cref="Entry.Split"/>）。</summary>
    public byte[] ReadEntry(Entry entry)
    {
        if (entry.Split)
            throw new NotSupportedException($"「{entry.Name}」在归档里分了多段存储，当前只支持单段读取");
        using var fs = File.OpenRead(FilePath);
        fs.Seek(entry.Offset, SeekOrigin.Begin);
        var buf = new byte[entry.Length];
        var read = 0;
        while (read < buf.Length)
        {
            var n = fs.Read(buf, read, buf.Length - read);
            if (n <= 0) break;
            read += n;
        }
        if (entry.Prefix.Length == 0) return read == buf.Length ? buf : buf[..read];
        var all = new byte[entry.Prefix.Length + read];
        entry.Prefix.CopyTo(all, 0);
        Array.Copy(buf, 0, all, entry.Prefix.Length, read);
        return all;
    }

    /// <summary>
    /// 解包到目录。只写普通相对路径文件：分片条目、绝对路径、含 <c>..</c> 的条目一律跳过并计入
    /// <paramref name="skipped"/>，保证不会写到目标目录之外、也不会写出截断内容。
    /// </summary>
    public int ExtractTo(string directory, Func<Entry, bool>? filter = null, Action<string>? skipped = null)
    {
        var n = 0;
        foreach (var e in Entries)
        {
            if (filter is not null && !filter(e)) continue;
            if (!e.CanExtract)
            {
                skipped?.Invoke(e.Name);
                continue;
            }
            var safe = e.Name.Replace('\\', '/');
            var dest = Path.Combine(directory, safe);
            // 再兜一层：拼出来的绝对路径必须仍在目标目录里
            var rootFull = Path.GetFullPath(directory);
            if (!Path.GetFullPath(dest).StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            {
                skipped?.Invoke(e.Name);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, ReadEntry(e));
            n++;
        }
        return n;
    }

    private static string ReadLine(Stream fs)
    {
        var sb = new StringBuilder();
        while (true)
        {
            var b = fs.ReadByte();
            if (b < 0 || b == (byte)'\n') break;
            if (b != (byte)'\r') sb.Append((char)b);
            if (sb.Length > 256) break;
        }
        return sb.ToString();
    }

    /// <summary>
    /// 极简 Python pickle 读取器：只支持 rpa 索引用到的那些 opcode。
    /// 不执行任何代码，只按栈操作还原 dict/list/tuple/int/bytes/str。
    /// </summary>
    private sealed class PickleReader
    {
        private readonly Stream _s;
        private readonly Stack<object> _stack = new();
        private readonly List<int> _marks = new();
        private readonly Dictionary<long, object> _memo = new();
        private long _memoCounter;

        public PickleReader(Stream s) => _s = s;

        public object? ReadObject()
        {
            while (true)
            {
                var op = _s.ReadByte();
                if (op < 0) return _stack.Count > 0 ? _stack.Pop() : null;
                switch (op)
                {
                    case 0x80: _s.ReadByte(); break;                     // PROTO
                    case (int)'}': _stack.Push(new Dictionary<object, object>()); break;  // EMPTY_DICT
                    case (int)']': _stack.Push(new List<object>()); break;                // EMPTY_LIST
                    case (int)')': _stack.Push(new List<object>()); break;                // EMPTY_TUPLE（借用 list）
                    case (int)'(': _marks.Add(_stack.Count); break;                       // MARK
                    case (int)'.': return _stack.Count > 0 ? _stack.Pop() : null;         // STOP
                    case (int)'s':                                          // SETITEM
                        {
                            var val = Pop();
                            var key = Pop();
                            if (Peek() is Dictionary<object, object> d) d[key!] = val!;
                            break;
                        }
                    case (int)'u':                                          // SETITEMS
                        {
                            var start = _marks.Count > 0 ? _marks[^1] : 0;
                            var items = PopTo(start);
                            if (_stack.Count > 0 && _stack.Peek() is Dictionary<object, object> d2)
                                for (int i = 0; i + 1 < items.Count; i += 2) d2[items[i]] = items[i + 1];
                            if (_marks.Count > 0) _marks.RemoveAt(_marks.Count - 1);
                            break;
                        }
                    case (int)'e':                                          // APPENDS
                        {
                            var start = _marks.Count > 0 ? _marks[^1] : 0;
                            var items = PopTo(start);
                            if (_stack.Count > 0 && _stack.Peek() is List<object> l) l.AddRange(items);
                            if (_marks.Count > 0) _marks.RemoveAt(_marks.Count - 1);
                            break;
                        }
                    case (int)'a':                                          // APPEND（往 list 追加一个）
                        {
                            var item = Pop();
                            if (Peek() is List<object> target) target.Add(item!);
                            break;
                        }
                    case (int)'l':                                          // LIST：把 MARK 后的元素收成 list
                        {
                            var elems = PopTo(_marks.Count > 0 ? _marks[^1] : 0);
                            if (_marks.Count > 0) _marks.RemoveAt(_marks.Count - 1);
                            _stack.Push(elems);
                            break;
                        }
                    case (int)'d':                                          // DICT
                        {
                            var elems = PopTo(_marks.Count > 0 ? _marks[^1] : 0);
                            if (_marks.Count > 0) _marks.RemoveAt(_marks.Count - 1);
                            var d = new Dictionary<object, object>();
                            for (int i = 0; i + 1 < elems.Count; i += 2) d[elems[i]] = elems[i + 1];
                            _stack.Push(d);
                            break;
                        }                    case (int)'t': _stack.Push(MakeTuple(PopTo(_marks.Count > 0 ? _marks[^1] : 0))); if (_marks.Count > 0) _marks.RemoveAt(_marks.Count - 1); break;  // TUPLE
                    case 0x85: _stack.Push(MakeTuple(PopTo(_stack.Count - 1))); break;   // TUPLE1
                    case 0x86: _stack.Push(MakeTuple(PopTo(_stack.Count - 2))); break;   // TUPLE2
                    case 0x87: _stack.Push(MakeTuple(PopTo(_stack.Count - 3))); break;   // TUPLE3
                    case (int)'K': _stack.Push((long)_s.ReadByte()); break;  // BININT1
                    case (int)'M': _stack.Push((long)ReadUInt16()); break;   // BININT2
                    case (int)'J': _stack.Push((long)ReadInt32()); break;    // BININT
                    case 0x8a: _stack.Push(ReadLong(ReadByte())); break;      // LONG1
                    case (int)'X': _stack.Push(ReadUnicode()); break;         // BINUNICODE
                    case 0x8c: _stack.Push(ReadUnicode(ReadByte())); break;   // SHORT_BINUNICODE
                    case (int)'T': _stack.Push(ReadString(ReadInt32())); break;       // BINSTRING
                    case (int)'U': _stack.Push(ReadString(ReadByte())); break;        // SHORT_BINSTRING
                    case (int)'C': _stack.Push(ReadBytes(ReadByte())); break;          // SHORT_BINBYTES（1 字节长度）
                    case (int)'B': _stack.Push(ReadBytes(ReadInt32())); break;        // BINBYTES
                    case 0x8e: _stack.Push(ReadBytes(ReadByte())); break;             // SHORT_BINBYTES
                    case (int)'q': { var idx = ReadByte(); _memo[idx] = Peek()!; _memoCounter = Math.Max(_memoCounter, idx + 1); break; }  // BINPUT
                    case (int)'r': { var idx = ReadInt32(); _memo[idx] = Peek()!; _memoCounter = Math.Max(_memoCounter, idx + 1); break; } // LONG_BINPUT
                    case (int)'h': _stack.Push(_memo.GetValueOrDefault(ReadByte(), null!)); break;   // BINGET
                    case (int)'j': _stack.Push(_memo.GetValueOrDefault(ReadInt32(), null!)); break;  // LONG_BINGET
                    case (int)'N': _stack.Push(null!); break;                // NONE
                    case 0x88: _stack.Push(true); break;                     // NEWTRUE
                    case 0x89: _stack.Push(false); break;                    // NEWFALSE
                    case (int)'2': _stack.Push(_stack.Count > 0 ? _stack.Peek()! : null!); break;  // DUP
                    case (int)'0': Pop(); break;                             // POP
                    case 0x95: ReadLong(8); break;                           // FRAME（协议 4，长度前缀，忽略）
                    case 0x94:                                              // MEMOIZE（协议 4）
                        _memo[_memoCounter++] = Peek()!;
                        break;
                    case 0x8d: _stack.Push(ReadUnicode(Checked(ReadLong(8)))); break;   // BINUNICODE8
                    case 0x8f: _stack.Push(ReadBytes(Checked(ReadLong(8)))); break;     // BINBYTES8
                    case 0x8b: _stack.Push(ReadLong(Checked(ReadInt32()))); break;      // LONG4
                    case 0x90:                                              // ADDITEMS
                        {
                            var items = PopTo(_marks.Count > 0 ? _marks[^1] : 0);
                            if (_marks.Count > 0) _marks.RemoveAt(_marks.Count - 1);
                            if (Peek() is List<object> l2) l2.AddRange(items);
                            break;
                        }
                    case (int)'c':                                          // GLOBAL（文本协议）
                        _stack.Push(new PyGlobal(ReadLine(), ReadLine()));
                        break;
                    case 0x93:                                              // STACK_GLOBAL（协议 4）
                        {
                            var gname = Pop() as string ?? "";
                            var gmod = Pop() as string ?? "";
                            _stack.Push(new PyGlobal(gmod, gname));
                            break;
                        }
                    case (int)'R':                                          // REDUCE：调用 _codecs.encode
                        {
                            var argsObj = Pop();
                            var callable = Pop() as PyGlobal;
                            var args = argsObj switch
                            {
                                Tuple<object, object, object> tp => new List<object> { tp.Item1, tp.Item2, tp.Item3 },
                                List<object> ls => ls,
                                null => new List<object>(),
                                _ => new List<object> { argsObj! }
                            };
                            _stack.Push(Reduce(callable, args));
                            break;
                        }
                    default:
                        throw new InvalidDataException($"不支持的 pickle opcode 0x{op:x2}");
                }
            }
        }

        private sealed record PyGlobal(string Module, string Name);

        /// <summary>只认 _codecs.encode(x, 'latin1') 这一种调用（pickle 存 bytes 时用的）。</summary>
        private static object Reduce(PyGlobal? fn, List<object> args)
        {
            var x = args.Count > 0 ? args[0] : null;
            if (fn is { Name: "encode" })
            {
                if (x is byte[] b) return b;
                if (x is string s) return System.Text.Encoding.Latin1.GetBytes(s);
            }
            return x ?? Array.Empty<byte>();
        }

        private string ReadLine()
        {
            var sb = new StringBuilder();
            while (true)
            {
                var b = _s.ReadByte();
                if (b < 0 || b == (byte)'\n') break;
                sb.Append((char)b);
            }
            return sb.ToString();
        }

        private object? Peek() => _stack.Count > 0 ? _stack.Peek() : null;
        private object? Pop() => _stack.Count > 0 ? _stack.Pop() : null;

        private List<object> PopTo(int depth)
        {
            var items = new List<object>();
            while (_stack.Count > depth) items.Insert(0, _stack.Pop()!);
            return items;
        }

        private static int Checked(long v) => v > int.MaxValue ? throw new InvalidDataException("长度过大") : (int)v;

        private static Tuple<object, object, object> MakeTuple(List<object> items)
            => new(
                items.Count > 0 ? items[0] : 0L,
                items.Count > 1 ? items[1] : 0L,
                items.Count > 2 ? items[2] : Array.Empty<byte>());

        private int ReadByte()
        {
            var b = _s.ReadByte();
            if (b < 0) throw new EndOfStreamException();
            return b;
        }

        private int ReadUInt16() => ReadByte() | (ReadByte() << 8);
        private int ReadInt32() => ReadByte() | (ReadByte() << 8) | (ReadByte() << 16) | (ReadByte() << 24);

        private long ReadLong(int n)
        {
            long v = 0;
            for (int i = 0; i < n; i++) v |= (long)ReadByte() << (8 * i);
            return v;
        }

        private string ReadString(int n) => Encoding.Latin1.GetString(ReadBytes(n));
        private string ReadUnicode(int n) => Encoding.UTF8.GetString(ReadBytes(n));
        private string ReadUnicode() => ReadUnicode(ReadInt32());

        private byte[] ReadBytes(int n)
        {
            var buf = new byte[n];
            var read = 0;
            while (read < n)
            {
                var got = _s.Read(buf, read, n - read);
                if (got <= 0) throw new EndOfStreamException();
                read += got;
            }
            return buf;
        }
    }
}
