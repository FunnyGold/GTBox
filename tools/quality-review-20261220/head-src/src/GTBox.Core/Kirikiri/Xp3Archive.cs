using System.IO.Compression;
using System.Text;

namespace GTBox.Core.Kirikiri;

public sealed class Xp3Segment
{
    public uint Flags { get; set; }
    public long Offset { get; set; }
    public long PackedSize { get; set; }
    public long UnpackedSize { get; set; }
    public bool IsCompressed => (Flags & 1) != 0;
}

public sealed class Xp3Entry
{
    public string Name { get; set; } = "";
    public uint Flags { get; set; }
    public long UnpackedSize { get; set; }
    public long PackedSize { get; set; }
    public uint Adler { get; set; }
    public List<Xp3Segment> Segments { get; set; } = new();

    public bool Encrypted => (Flags & 0x80000000u) != 0;
    public string Extension => Path.GetExtension(Name).ToLowerInvariant();
}

/// <summary>
/// KiriKiri / TVP 的 .xp3 归档读取器。
/// 兼容两种 chunk 长度写法（4 字节旧版 / 8 字节新版）、zlib 压缩索引与链式索引。
/// </summary>
public sealed class Xp3Archive
{
    public static readonly byte[] Magic = { (byte)'X', (byte)'P', (byte)'3', 0x0D, 0x0A, 0x20, 0x0A, 0x1A, 0x8B, 0x67, 0x01 };

    private readonly byte[] _data;

    public string Path { get; }
    public List<Xp3Entry> Entries { get; } = new();
    public bool WideChunks { get; private set; } = true;
    public List<string> Warnings { get; } = new();

    private Xp3Archive(string path, byte[] data)
    {
        Path = path;
        _data = data;
    }

    public static Xp3Archive Open(string path)
    {
        var data = File.ReadAllBytes(path);
        var arc = new Xp3Archive(path, data);
        arc.Parse();
        return arc;
    }

    private void Parse()
    {
        if (_data.Length < 19 || !_data.AsSpan(0, 11).SequenceEqual(Magic))
            throw new InvalidDataException("不是 XP3 归档（magic 不匹配）");

        long indexOffset = BitConverter.ToInt64(_data, 11);
        int guard = 0;
        while (indexOffset > 0 && indexOffset < _data.Length && guard++ < 64)
        {
            int p = (int)indexOffset;
            var flag = _data[p++];
            byte[] indexData;
            if ((flag & 7) == 1)
            {
                long packed = BitConverter.ToInt64(_data, p); p += 8;
                long unpacked = BitConverter.ToInt64(_data, p); p += 8;
                indexData = Inflate(_data.AsSpan(p, (int)Math.Min(packed, _data.Length - p)).ToArray(), (int)unpacked);
                p += (int)packed;
            }
            else
            {
                long size = BitConverter.ToInt64(_data, p); p += 8;
                indexData = _data.AsSpan(p, (int)Math.Min(size, _data.Length - p)).ToArray();
                p += (int)size;
            }

            if (!TryParseIndex(indexData, true)) TryParseIndex(indexData, false);

            if ((flag & 0x80) == 0) break;
            indexOffset = p;   // 链式索引：下一段紧跟在本段数据之后
        }

        if (Entries.Count == 0) throw new InvalidDataException("XP3 索引为空或无法解析");
    }

    /// <summary>按指定 chunk 长度宽度解析索引，成功返回 true。</summary>
    private bool TryParseIndex(byte[] index, bool wide)
    {
        var parsed = new List<Xp3Entry>();
        int pos = 0;
        while (pos + (wide ? 12 : 8) <= index.Length)
        {
            var tag = Encoding.ASCII.GetString(index, pos, 4);
            pos += 4;
            long size = wide ? BitConverter.ToInt64(index, pos) : BitConverter.ToUInt32(index, pos);
            pos += wide ? 8 : 4;
            if (size < 0 || size > index.Length - pos) return false;
            var body = index.AsSpan(pos, (int)size).ToArray();
            pos += (int)size;
            if (tag == "File")
            {
                var entry = ParseFileEntry(body, wide);
                if (entry is null) return false;
                parsed.Add(entry);
            }
            // eliF（加密索引映射）等其它 chunk 直接跳过
        }
        if (parsed.Count == 0) return false;
        Entries.Clear();
        Entries.AddRange(parsed);
        WideChunks = wide;
        return true;
    }

    private Xp3Entry? ParseFileEntry(byte[] body, bool wide)
    {
        var entry = new Xp3Entry();
        int pos = 0;
        while (pos + (wide ? 12 : 8) <= body.Length)
        {
            var tag = Encoding.ASCII.GetString(body, pos, 4);
            pos += 4;
            long size = wide ? BitConverter.ToInt64(body, pos) : BitConverter.ToUInt32(body, pos);
            pos += wide ? 8 : 4;
            if (size < 0 || size > body.Length - pos) return null;
            var chunk = body.AsSpan(pos, (int)size).ToArray();
            pos += (int)size;

            switch (tag)
            {
                case "info":
                {
                    if (chunk.Length < 22) return null;
                    int q = 0;
                    entry.Flags = BitConverter.ToUInt32(chunk, q); q += 4;
                    entry.UnpackedSize = BitConverter.ToInt64(chunk, q); q += 8;
                    entry.PackedSize = BitConverter.ToInt64(chunk, q); q += 8;
                    int nameLen = BitConverter.ToUInt16(chunk, q); q += 2;
                    if (q + nameLen * 2 > chunk.Length) nameLen = (chunk.Length - q) / 2;
                    entry.Name = Encoding.Unicode.GetString(chunk, q, nameLen * 2);
                    break;
                }
                case "segm":
                {
                    if (chunk.Length < 4) return null;
                    int count = BitConverter.ToInt32(chunk, 0);
                    int q = 4;
                    for (int i = 0; i < count; i++)
                    {
                        if (q + 28 > chunk.Length) break;
                        var seg = new Xp3Segment
                        {
                            Flags = BitConverter.ToUInt32(chunk, q),
                            Offset = BitConverter.ToInt64(chunk, q + 4),
                            PackedSize = BitConverter.ToInt64(chunk, q + 12),
                            UnpackedSize = BitConverter.ToInt64(chunk, q + 20)
                        };
                        entry.Segments.Add(seg);
                        q += 28;
                    }
                    break;
                }
                case "adlr":
                    if (chunk.Length >= 4) entry.Adler = BitConverter.ToUInt32(chunk, 0);
                    break;
            }
        }
        return entry.Name.Length == 0 ? null : entry;
    }

    /// <summary>读出（解压后的）内容。加密条目会抛 NotSupportedException。</summary>
    public byte[] Read(Xp3Entry entry)
    {
        if (entry.Encrypted) throw new NotSupportedException("条目已加密（需要该游戏的 XP3 解密方案）");
        using var ms = new MemoryStream((int)Math.Max(0, entry.UnpackedSize));
        foreach (var seg in entry.Segments)
        {
            if (seg.Offset < 0 || seg.Offset + seg.PackedSize > _data.Length)
                throw new InvalidDataException("分段越界");
            var packed = _data.AsSpan((int)seg.Offset, (int)seg.PackedSize).ToArray();
            if (seg.IsCompressed)
            {
                var raw = Inflate(packed, (int)seg.UnpackedSize);
                ms.Write(raw, 0, raw.Length);
            }
            else ms.Write(packed, 0, packed.Length);
        }
        return ms.ToArray();
    }

    public byte[] ReadPacked(Xp3Entry entry)
    {
        using var ms = new MemoryStream();
        foreach (var seg in entry.Segments)
        {
            if (seg.Offset < 0 || seg.Offset + seg.PackedSize > _data.Length) break;
            ms.Write(_data, (int)seg.Offset, (int)seg.PackedSize);
        }
        return ms.ToArray();
    }

    /// <summary>按分段返回原始（可能压缩/加密）字节，用于重打包时字节级保留。</summary>
    public List<byte[]> ReadPackedSegments(Xp3Entry entry)
    {
        var list = new List<byte[]>();
        foreach (var seg in entry.Segments)
        {
            if (seg.Offset < 0 || seg.Offset + seg.PackedSize > _data.Length) { list.Add(Array.Empty<byte>()); continue; }
            list.Add(_data.AsSpan((int)seg.Offset, (int)seg.PackedSize).ToArray());
        }
        return list;
    }

    public static byte[] Inflate(byte[] zlib, int expected)
    {
        using var input = new MemoryStream(zlib);
        using var z = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream(Math.Max(1024, expected));
        z.CopyTo(output);
        return output.ToArray();
    }

    public static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint a = 1, b = 0;
        foreach (var x in data)
        {
            a = (a + x) % 65521;
            b = (b + a) % 65521;
        }
        return (b << 16) | a;
    }
}
