using System.IO.Compression;
using System.Text;

namespace GTBox.Core.Kirikiri;

public sealed class Xp3NewSegment
{
    public byte[] Packed { get; set; } = Array.Empty<byte>();
    public uint Flags { get; set; }
    public long UnpackedSize { get; set; }
}

public sealed class Xp3NewEntry
{
    public string Name { get; set; } = "";
    public List<Xp3NewSegment> Segments { get; set; } = new();
    public long UnpackedSize { get; set; }
    public uint Adler { get; set; }
    public uint InfoFlags { get; set; }

    public long PackedSize => Segments.Sum(s => (long)s.Packed.Length);

    /// <summary>保持原条目原样（用于未修改 / 无法解密而需要字节级保留的条目）。</summary>
    public static Xp3NewEntry FromRaw(Xp3Entry original, IReadOnlyList<byte[]> packedSegments)
        => new()
        {
            Name = original.Name,
            Segments = original.Segments.Select((s, i) => new Xp3NewSegment
            {
                Packed = i < packedSegments.Count ? packedSegments[i] : Array.Empty<byte>(),
                Flags = s.Flags,
                UnpackedSize = s.UnpackedSize
            }).ToList(),
            UnpackedSize = original.UnpackedSize,
            Adler = original.Adler,
            InfoFlags = original.Flags
        };

    public static Xp3NewEntry FromData(string name, byte[] data, bool compress)
    {
        var packed = compress ? ZlibCompress(data) : data;
        if (compress && packed.Length >= data.Length)
        {
            packed = data;
            compress = false;
        }
        return new Xp3NewEntry
        {
            Name = name,
            Segments = new List<Xp3NewSegment>
            {
                new() { Packed = packed, Flags = compress ? 1u : 0u, UnpackedSize = data.Length }
            },
            UnpackedSize = data.Length,
            Adler = Xp3Archive.Adler32(data)
        };
    }

    public static byte[] ZlibCompress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(data, 0, data.Length);
        return output.ToArray();
    }
}

/// <summary>按标准布局写出 XP3（chunk 长度 8 字节；索引未压缩）。</summary>
public static class Xp3Builder
{
    public static void Build(string path, IReadOnlyList<Xp3NewEntry> entries)
    {
        var ms = new MemoryStream();
        ms.Write(Xp3Archive.Magic, 0, Xp3Archive.Magic.Length);
        ms.Write(new byte[8], 0, 8); // 索引偏移占位

        var starts = new long[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            starts[i] = ms.Position;
            foreach (var seg in entries[i].Segments)
                ms.Write(seg.Packed, 0, seg.Packed.Length);
        }

        long indexOffset = ms.Position;
        ms.WriteByte(0); // 索引未压缩

        var index = new MemoryStream();
        for (int i = 0; i < entries.Count; i++)
            WriteChunk(index, "File", BuildFileBody(entries[i], starts[i]));

        var indexBytes = index.ToArray();
        ms.Write(BitConverter.GetBytes((long)indexBytes.Length), 0, 8);
        ms.Write(indexBytes, 0, indexBytes.Length);

        var data = ms.ToArray();
        BitConverter.GetBytes(indexOffset).CopyTo(data, 11);
        var tmp = path + ".gtbox-tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, path, true);
    }

    private static byte[] BuildFileBody(Xp3NewEntry e, long start)
    {
        var info = new MemoryStream();
        info.Write(BitConverter.GetBytes(e.InfoFlags), 0, 4);
        info.Write(BitConverter.GetBytes(e.UnpackedSize), 0, 8);
        info.Write(BitConverter.GetBytes(e.PackedSize), 0, 8);
        var nameBytes = Encoding.Unicode.GetBytes(e.Name);
        info.Write(BitConverter.GetBytes((ushort)(nameBytes.Length / 2)), 0, 2);
        info.Write(nameBytes, 0, nameBytes.Length);

        var segm = new MemoryStream();
        segm.Write(BitConverter.GetBytes(e.Segments.Count), 0, 4);
        long cursor = start;
        foreach (var seg in e.Segments)
        {
            segm.Write(BitConverter.GetBytes(seg.Flags), 0, 4);
            segm.Write(BitConverter.GetBytes(cursor), 0, 8);
            segm.Write(BitConverter.GetBytes((long)seg.Packed.Length), 0, 8);
            segm.Write(BitConverter.GetBytes(seg.UnpackedSize), 0, 8);
            cursor += seg.Packed.Length;
        }

        var body = new MemoryStream();
        WriteChunk(body, "info", info.ToArray());
        WriteChunk(body, "segm", segm.ToArray());
        WriteChunk(body, "adlr", BitConverter.GetBytes(e.Adler));
        return body.ToArray();
    }

    private static void WriteChunk(Stream s, string tag, byte[] body)
    {
        s.Write(Encoding.ASCII.GetBytes(tag), 0, 4);
        s.Write(BitConverter.GetBytes((long)body.Length), 0, 8);
        s.Write(body, 0, body.Length);
    }
}
