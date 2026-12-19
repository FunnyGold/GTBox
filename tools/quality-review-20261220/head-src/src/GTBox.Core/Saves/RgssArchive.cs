using System.Text;

namespace GTBox.Core.Saves;

public sealed class RgssArchiveEntry
{
    public string Name { get; set; } = "";
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public uint DataKey { get; set; } = 0xDEADCAFE;
}

/// <summary>
/// RGSSAD 封包读写。v1/v2（XP、VX，Game.rgssad / Game.rgss2a）是逐字节 XOR；
/// v3（VX Ace，Game.rgss3a）用 32 位块 key。都只做格式转换，不执行内容。
/// </summary>
public sealed class RgssArchive
{
    public byte Version { get; init; } = 3;
    public uint BaseKey { get; init; }
    public List<RgssArchiveEntry> Entries { get; } = new();

    public const uint DefaultDataKey = 0xDEADCAFE;

    public static RgssArchive Read(string path) => ReadBytes(File.ReadAllBytes(path));

    public static RgssArchive ReadBytes(byte[] bytes)
    {
        if (bytes.Length < 8 || Encoding.ASCII.GetString(bytes, 0, 6) != "RGSSAD")
            throw new InvalidDataException("不是 RGSSAD 封包");
        var version = bytes[7];
        return version switch
        {
            1 or 2 => ReadV1(bytes, version),
            3 => ReadV3(bytes),
            _ => throw new NotSupportedException($"RGSSAD v{version} 暂不支持（支持 v1/v2/v3）")
        };
    }

    public byte[] Build()
    {
        if (Version == 3) return BuildV3();
        return BuildV1();
    }

    public RgssArchiveEntry? Find(string name)
    {
        var target = name.Replace('/', '\\');
        return Entries.FirstOrDefault(e => e.Name.Equals(target, StringComparison.OrdinalIgnoreCase));
    }

    // ── v1 / v2 ─────────────────────────────────────────────────────────
    private static RgssArchive ReadV1(byte[] b, byte version)
    {
        var archive = new RgssArchive { Version = version };
        uint key = 0xDEADCAFE;
        int pos = 8;

        while (pos + 4 <= b.Length)
        {
            var rawLen = ReadU32(b, pos); pos += 4;
            var nameLen = (int)(rawLen ^ key); key = unchecked(key * 7 + 3);
            if (nameLen <= 0 || nameLen > b.Length || pos + nameLen > b.Length) break;

            var nameBytes = new byte[nameLen];
            for (int i = 0; i < nameLen; i++)
            {
                nameBytes[i] = (byte)(b[pos + i] ^ (byte)(key & 0xFF));
                key = unchecked(key * 7 + 3);
            }
            pos += nameLen;

            if (pos + 4 > b.Length) break;
            var rawSize = ReadU32(b, pos); pos += 4;
            var size = (int)(rawSize ^ key); key = unchecked(key * 7 + 3);
            if (size < 0 || pos + size > b.Length) break;

            var dataKey = key;
            var data = new byte[size];
            for (int i = 0; i < size; i++)
            {
                data[i] = (byte)(b[pos + i] ^ (byte)(key & 0xFF));
                key = unchecked(key * 7 + 3);
            }
            pos += size;

            archive.Entries.Add(new RgssArchiveEntry
            {
                Name = Encoding.UTF8.GetString(nameBytes).Replace('/', '\\'),
                Data = data,
                DataKey = dataKey
            });
        }
        return archive;
    }

    private byte[] BuildV1()
    {
        var version = Version is 1 or 2 ? Version : (byte)1;
        uint key = 0xDEADCAFE;
        using var ms = new MemoryStream();
        ms.Write(Encoding.ASCII.GetBytes("RGSSAD"), 0, 6);
        ms.WriteByte(0);
        ms.WriteByte(version);

        foreach (var e in Entries)
        {
            var name = Encoding.UTF8.GetBytes(e.Name.Replace('/', '\\'));
            WriteU32(ms, (uint)name.Length ^ key); key = unchecked(key * 7 + 3);
            foreach (var c in name)
            {
                ms.WriteByte((byte)(c ^ (byte)(key & 0xFF)));
                key = unchecked(key * 7 + 3);
            }
            WriteU32(ms, (uint)e.Data.Length ^ key); key = unchecked(key * 7 + 3);
            foreach (var c in e.Data)
            {
                ms.WriteByte((byte)(c ^ (byte)(key & 0xFF)));
                key = unchecked(key * 7 + 3);
            }
        }
        return ms.ToArray();
    }

    // ── v3 ──────────────────────────────────────────────────────────────
    private static RgssArchive ReadV3(byte[] bytes)
    {
        var baseKey = ReadU32(bytes, 8);
        var key = unchecked(baseKey * 9 + 3);
        var archive = new RgssArchive { Version = 3, BaseKey = baseKey };

        int pos = 12;
        while (pos + 16 <= bytes.Length)
        {
            var offset = ReadU32(bytes, pos) ^ key; pos += 4;
            if (offset == 0) break;
            var size = ReadU32(bytes, pos) ^ key; pos += 4;
            var dataKey = ReadU32(bytes, pos) ^ key; pos += 4;
            var nameLen = (int)(ReadU32(bytes, pos) ^ key); pos += 4;
            if (nameLen < 0 || pos + nameLen > bytes.Length) throw new InvalidDataException("索引损坏");
            var nameBytes = new byte[nameLen];
            for (int i = 0; i < nameLen; i++)
                nameBytes[i] = (byte)(bytes[pos + i] ^ ((key >> ((i % 4) * 8)) & 0xFF));
            pos += nameLen;

            if (offset > bytes.Length || offset + size > bytes.Length) throw new InvalidDataException("数据越界");
            var data = new byte[size];
            Array.Copy(bytes, offset, data, 0, size);
            archive.Entries.Add(new RgssArchiveEntry
            {
                Name = Encoding.UTF8.GetString(nameBytes).Replace('/', '\\'),
                Data = CryptV3(data, dataKey),
                DataKey = dataKey
            });
        }
        return archive;
    }

    private byte[] BuildV3()
    {
        var baseKey = BaseKey == 0 ? DefaultDataKey : BaseKey;
        var key = unchecked(baseKey * 9 + 3);
        var entries = Entries.Select(e => new RgssArchiveEntry
        {
            Name = e.Name.Replace('/', '\\'),
            Data = e.Data,
            DataKey = DefaultDataKey
        }).ToList();

        var names = entries.Select(e => Encoding.UTF8.GetBytes(e.Name)).ToList();
        long indexSize = 12 + entries.Sum(e => 16L + Encoding.UTF8.GetByteCount(e.Name)) + 4;
        var offsets = new long[entries.Count];
        long at = indexSize;
        for (int i = 0; i < entries.Count; i++)
        {
            offsets[i] = at;
            at += entries[i].Data.Length;
        }

        using var ms = new MemoryStream();
        ms.Write(Encoding.ASCII.GetBytes("RGSSAD"), 0, 6);
        ms.WriteByte(0);
        ms.WriteByte(3);
        WriteU32(ms, baseKey);

        for (int i = 0; i < entries.Count; i++)
        {
            WriteU32(ms, (uint)offsets[i] ^ key);
            WriteU32(ms, (uint)entries[i].Data.Length ^ key);
            WriteU32(ms, entries[i].DataKey ^ key);
            WriteU32(ms, (uint)names[i].Length ^ key);
            for (int j = 0; j < names[i].Length; j++)
                ms.WriteByte((byte)(names[i][j] ^ ((key >> ((j % 4) * 8)) & 0xFF)));
        }
        WriteU32(ms, 0u ^ key);

        foreach (var e in entries)
            ms.Write(CryptV3(e.Data, e.DataKey));

        return ms.ToArray();
    }

    public static byte[] CryptV3(byte[] data, uint key)
    {
        var result = (byte[])data.Clone();
        int i = 0;
        for (; i + 4 <= result.Length; i += 4)
        {
            var old = key;
            key = unchecked(key * 7 + 3);
            var v = ReadU32(result, i) ^ old;
            result[i] = (byte)v;
            result[i + 1] = (byte)(v >> 8);
            result[i + 2] = (byte)(v >> 16);
            result[i + 3] = (byte)(v >> 24);
        }
        for (; i < result.Length; i++)
            result[i] ^= (byte)((key >> ((i % 4) * 8)) & 0xFF);
        return result;
    }

    private static uint ReadU32(byte[] b, int offset)
        => (uint)(b[offset] | (b[offset + 1] << 8) | (b[offset + 2] << 16) | (b[offset + 3] << 24));

    private static void WriteU32(Stream s, uint v)
    {
        s.WriteByte((byte)v);
        s.WriteByte((byte)(v >> 8));
        s.WriteByte((byte)(v >> 16));
        s.WriteByte((byte)(v >> 24));
    }
}
