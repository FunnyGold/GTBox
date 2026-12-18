using System.IO.Compression;
using System.Text;
using GTBox.Core.Rgss;

namespace GTBox.Core.Saves;

public sealed class RgssScriptSection
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int Start { get; init; }
    public int End { get; init; }
    public int CompressedLength { get; init; }
}

/// <summary>
/// RGSS 的 Scripts 容器：Marshal 数组 [ [id, name, zlib(code)], ... ]。
/// 追加脚本用字节拼接，原脚本内容一个字节不动。
/// </summary>
public static class RgssScripts
{
    public static List<RgssScriptSection> Parse(byte[] raw)
    {
        var sections = new List<RgssScriptSection>();
        int pos = 0;

        if (raw.Length < 3 || raw[0] != 4 || raw[1] != 8) throw new InvalidDataException("不是 Marshal 4.8 数据");
        pos = 2;
        if (raw[pos] != (byte)'[') throw new InvalidDataException("根对象不是数组");
        pos++;
        var count = ReadLong(raw, ref pos);

        for (int i = 0; i < count; i++)
        {
            var start = pos;
            if (raw[pos] != (byte)'[') throw new InvalidDataException($"第 {i} 个脚本不是数组");
            pos++;
            ReadLong(raw, ref pos);               // 元素数组长度（3）
            if (raw[pos] != (byte)'i') throw new InvalidDataException($"第 {i} 个脚本的 id 不是整数");
            pos++;
            var id = (int)ReadLong(raw, ref pos);
            var name = ReadString(raw, ref pos);
            var codeStart = pos;
            var code = ReadStringBytes(raw, ref pos);
            sections.Add(new RgssScriptSection
            {
                Id = id,
                Name = name,
                Start = start,
                End = pos,
                CompressedLength = code.Length
            });
        }
        return sections;
    }

    /// <summary>读出每个脚本的 (id, 名称, 解压后的源码)。</summary>
    public static List<(int Id, string Name, byte[] Code)> ReadAll(byte[] raw)
    {
        var result = new List<(int, string, byte[])>();
        int pos = 2;
        pos++;
        var count = ReadLong(raw, ref pos);
        for (int i = 0; i < count; i++)
        {
            if (raw[pos] != (byte)'[') throw new InvalidDataException("脚本元素格式错误");
            pos++;
            ReadLong(raw, ref pos);
            if (raw[pos] != (byte)'i') throw new InvalidDataException("脚本 id 格式错误");
            pos++;
            var id = (int)ReadLong(raw, ref pos);
            var name = ReadString(raw, ref pos);
            var code = ReadStringBytes(raw, ref pos);
            result.Add((id, name, ZlibDecompress(code)));
        }
        return result;
    }

    /// <summary>在数组末尾追加一节，返回新文件字节；保持原字节不变。</summary>
    public static byte[] Append(byte[] raw, int id, string name, string rubyCode, bool legacy = false)
    {
        var sections = Parse(raw);
        return Insert(raw, sections.Count, id, name, rubyCode, legacy);
    }

    /// <summary>插到 Main 之前（没有 Main 就插到最后一节之前），保证会被执行。</summary>
    public static byte[] InsertBeforeMain(byte[] raw, int id, string name, string rubyCode, bool legacy = false)
    {
        var sections = Parse(raw);
        var index = sections.FindIndex(s => s.Name.Contains("Main", StringComparison.OrdinalIgnoreCase));
        if (index < 0) index = Math.Max(0, sections.Count - 1);
        return Insert(raw, index, id, name, rubyCode, legacy);
    }

    /// <summary>在 beforeIndex 处插入一节（0..Count），其余字节原样保留。</summary>
    public static byte[] Insert(byte[] raw, int beforeIndex, int id, string name, string rubyCode, bool legacy = false)
    {
        var sections = Parse(raw);
        int pos = 2;
        pos++;                                  // '['
        var countOffset = pos;
        var count = ReadLong(raw, ref pos);
        var bodyStart = pos;

        var element = BuildElement(id, name, rubyCode, legacy);
        var insertAt = Math.Clamp(beforeIndex, 0, sections.Count);
        var insertPos = insertAt == sections.Count ? raw.Length : sections[insertAt].Start;

        using var ms = new MemoryStream();
        ms.Write(raw, 0, countOffset);
        ms.Write(MarshalWriter.WriteLong(count + 1));
        ms.Write(raw, bodyStart, insertPos - bodyStart);
        ms.Write(element);
        ms.Write(raw, insertPos, raw.Length - insertPos);
        return ms.ToArray();
    }

    public static byte[] Create(params (int Id, string Name, string Code)[] sections)
        => Create(false, sections);

    public static byte[] Create(bool legacy, params (int Id, string Name, string Code)[] sections)
    {
        using var ms = new MemoryStream();
        ms.WriteByte(4);
        ms.WriteByte(8);
        ms.WriteByte((byte)'[');
        ms.Write(MarshalWriter.WriteLong(sections.Length));
        foreach (var s in sections) ms.Write(BuildElement(s.Id, s.Name, s.Code, legacy));
        return ms.ToArray();
    }

    private static byte[] BuildElement(int id, string name, string rubyCode, bool legacy)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var compressed = ZlibCompress(Encoding.UTF8.GetBytes(rubyCode));

        using var ms = new MemoryStream();
        ms.WriteByte((byte)'[');
        ms.Write(MarshalWriter.WriteLong(3));
        ms.WriteByte((byte)'i');
        ms.Write(MarshalWriter.WriteLong(id));
        if (legacy)
        {
            // Ruby 1.8（XP/VX）没有编码 ivar，只能写纯 String
            WritePlainString(ms, nameBytes);
            WritePlainString(ms, compressed);
        }
        else
        {
            WriteUtf8String(ms, nameBytes);
            WriteUtf8String(ms, compressed);
        }
        return ms.ToArray();
    }

    private static void WritePlainString(MemoryStream ms, byte[] data)
    {
        ms.WriteByte((byte)'"');
        ms.Write(MarshalWriter.WriteLong(data.Length));
        ms.Write(data);
    }

    private static void WriteUtf8String(MemoryStream ms, byte[] data)
    {
        // I"..." + 编码 ivar E=true（RGSS 1.9 常见写法）
        ms.WriteByte((byte)'I');
        ms.WriteByte((byte)'"');
        ms.Write(MarshalWriter.WriteLong(data.Length));
        ms.Write(data);
        ms.Write(MarshalWriter.WriteLong(1));
        ms.Write(MarshalWriter.Symbol("E"));
        ms.WriteByte((byte)'T');
    }

    private static byte[] ZlibCompress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(data, 0, data.Length);
        return output.ToArray();
    }

    public static byte[] ZlibDecompress(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var z = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        z.CopyTo(output);
        return output.ToArray();
    }

    private static long ReadLong(byte[] raw, ref int pos)
    {
        int c = (sbyte)raw[pos++];
        if (c == 0) return 0;
        if (c > 0)
        {
            if (c > 4 && c < 128) return c - 5;
            long x = 0;
            for (int i = 0; i < c; i++) x |= (long)raw[pos++] << (8 * i);
            return x;
        }
        if (c > -129 && c < -4) return c + 5;
        int n = -c;
        long v = 0;
        for (int i = 0; i < n; i++) v |= (long)raw[pos++] << (8 * i);
        long signBit = 1L << (8 * n - 1);
        if ((v & signBit) != 0) v -= 1L << (8 * n);
        return v;
    }

    private static string ReadString(byte[] raw, ref int pos)
        => Encoding.UTF8.GetString(ReadStringBytes(raw, ref pos));

    private static byte[] ReadStringBytes(byte[] raw, ref int pos)
    {
        bool instance = false;
        if (raw[pos] == (byte)'I') { instance = true; pos++; }
        if (raw[pos] != (byte)'"') throw new InvalidDataException("期望字符串，实际 0x" + raw[pos].ToString("X2") + "（偏移 " + pos + "）");
        pos++;
        var len = (int)ReadLong(raw, ref pos);
        var bytes = new byte[len];
        Array.Copy(raw, pos, bytes, 0, len);
        pos += len;
        if (instance)
        {
            // 读掉编码等实例变量（I"..." 形式），只用于跳过
            var n = (int)ReadLong(raw, ref pos);
            for (int i = 0; i < n; i++)
            {
                SkipValue(raw, ref pos);   // symbol
                SkipValue(raw, ref pos);   // value
            }
        }
        return bytes;
    }

    private static void SkipValue(byte[] raw, ref int pos)
    {
        var tag = raw[pos];
        switch (tag)
        {
            case (byte)':':
                pos++;
                var len = (int)ReadLong(raw, ref pos);
                pos += len;
                break;
            case (byte)'T':
            case (byte)'F':
                pos++;
                break;
            case (byte)'i':
                pos++;
                ReadLong(raw, ref pos);
                break;
            case (byte)';':   // 符号链接（ivar 里常见）
            case (byte)'@':   // 对象链接
                pos++;
                ReadLong(raw, ref pos);
                break;
            case (byte)'0':   // nil
                pos++;
                break;
            case (byte)'f':   // Float（用字符串存十进制）
                pos++;
                ReadStringBytes(raw, ref pos);
                break;
            default:
                // 不认识的类型，按字符串处理一次
                ReadStringBytes(raw, ref pos);
                break;
        }
    }
}
