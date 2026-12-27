using System.Buffers.Binary;
using ZstdSharp;

namespace GTBox.Core.Fonts;

/// <summary>
/// Godot 导出字体 <c>.fontdata</c> 只读拆包（G7）：导出后通常是 <c>RSCC</c>（分块 zstd 压缩的二进制资源），
/// 解压后的资源里是内嵌 sfnt（TTF/OTF）字节；也兼容未压缩的 <c>RSRC</c> 资源。
/// 仅用于缺字 cmap 探测，不写回游戏资源。
/// RSCC 布局（小端）："RSCC" | version=2 | blockSize | totalSize | blockSize 表（u32×块数）| 各 zstd 帧。
/// </summary>
public static class GodotFontData
{
    public const int MaxUncompressedBytes = 256 * 1024 * 1024;
    private const int RsccHeaderSize = 16;

    /// <summary>若 raw 是 Godot .fontdata（RSCC/RSRC），尝试取出内嵌 sfnt；否则返回 false（调用方按原字节处理）。</summary>
    public static bool TryUnwrapFontData(byte[] raw, out byte[] sfnt, out string kind)
    {
        sfnt = raw;
        kind = "";
        if (raw is null || raw.Length < RsccHeaderSize) return false;
        if (raw[0] == (byte)'R' && raw[1] == (byte)'S' && raw[2] == (byte)'C' && raw[3] == (byte)'C')
        {
            if (!TryDecompressRscc(raw, out var resource)) return false;
            if (!TryExtractSfnt(resource, out var extracted)) return false;
            sfnt = extracted;
            kind = "RSCC";
            return true;
        }
        if (raw[0] == (byte)'R' && raw[1] == (byte)'S' && raw[2] == (byte)'R' && raw[3] == (byte)'C')
        {
            if (!TryExtractSfnt(raw, out var extracted)) return false;
            sfnt = extracted;
            kind = "RSRC";
            return true;
        }
        return false;
    }

    /// <summary>解压 RSCC v2 分块 zstd 资源。失败返回 false（不抛到调用方）。</summary>
    public static bool TryDecompressRscc(byte[] raw, out byte[] resource)
    {
        resource = Array.Empty<byte>();
        try
        {
            if (raw is null || raw.Length < RsccHeaderSize) return false;
            if (raw[0] != (byte)'R' || raw[1] != (byte)'S' || raw[2] != (byte)'C' || raw[3] != (byte)'C') return false;
            var version = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(4, 4));
            var blockSize = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(8, 4));
            var totalSize = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(12, 4));
            if (version != 2 || blockSize == 0 || blockSize > 1024 * 1024) return false;
            if (totalSize == 0 || totalSize > MaxUncompressedBytes) return false;
            var blockCount = ((ulong)totalSize + blockSize - 1) / blockSize;
            if (blockCount == 0 || blockCount > 262144) return false;
            var tableEnd = RsccHeaderSize + blockCount * 4;
            if (tableEnd > (ulong)raw.Length) return false;

            var output = new byte[(int)totalSize];
            var dataPos = (int)tableEnd;
            var written = 0L;
            var decompressor = new Decompressor();
            for (ulong i = 0; i < blockCount; i++)
            {
                var csize = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(RsccHeaderSize + (int)i * 4, 4));
                if (csize == 0 || csize > (uint)(raw.Length - dataPos)) return false;
                var expected = (int)Math.Min((ulong)blockSize, (ulong)totalSize - (ulong)written);
                var plain = decompressor.Unwrap(raw.AsSpan(dataPos, (int)csize));
                if (plain.Length != expected) return false;
                plain.CopyTo(output.AsSpan((int)written));
                written += plain.Length;
                dataPos += (int)csize;
            }
            if (written != totalSize) return false;
            resource = output;
            return true;
        }
        catch
        {
            resource = Array.Empty<byte>();
            return false;
        }
    }

    /// <summary>从资源字节里找合法 sfnt 目录（校验版本/表标签/范围/含 cmap），返回截到字体末尾的 sfnt 字节。</summary>
    public static bool TryExtractSfnt(byte[] data, out byte[] sfnt)
    {
        sfnt = Array.Empty<byte>();
        if (data is null || data.Length < 12) return false;
        for (var off = 0; off + 12 <= data.Length; off++)
        {
            var version = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(off, 4));
            if (version != 0x00010000 && version != 0x4F54544F && version != 0x74727565) continue;
            var numTables = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(off + 4, 2));
            if (numTables < 3 || numTables > 512) continue;
            long dirEnd = off + 12L + 16L * numTables;
            if (dirEnd > data.Length) continue;
            var hasCmap = false;
            long maxEnd = off;
            var valid = true;
            for (var i = 0; i < numTables; i++)
            {
                var rec = off + 12 + i * 16;
                for (var b = 0; b < 4; b++)
                    if (data[rec + b] < 0x20 || data[rec + b] > 0x7E) { valid = false; break; }
                if (!valid) break;
                var tag = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec, 4));
                var tableOff = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec + 8, 4));
                var tableLen = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec + 12, 4));
                if (tableOff > (ulong)(data.Length - off) || tableLen > (ulong)(data.Length - off) - tableOff) { valid = false; break; }
                long tableEnd = off + tableOff + tableLen;
                if (tableEnd > maxEnd) maxEnd = tableEnd;
                if (tag == 0x636D6170) hasCmap = true; // 'cmap'
            }
            if (!valid || !hasCmap || maxEnd - off < 64) continue;
            sfnt = data.AsSpan(off, (int)(maxEnd - off)).ToArray();
            return true;
        }
        return false;
    }
}
