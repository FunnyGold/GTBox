using System.IO;
using System.Text;

namespace GTBox.Core.Engines;

/// <summary>
/// Unity 的 AssetBundle（UnityFS）只读解析 + LZ4 块解压。
///
/// 头（全部大端）：
/// <code>
/// char[8]  "UnityFS\0"
/// u32      version（6/7/8）
/// cstring  unityVersion（如 "5.x.x"）
/// cstring  unityRevision（version ≥ 7，如 "6000.0.71f1"）
/// i64      size（整个文件）
/// u32      compressedBlocksInfoSize
/// u32      uncompressedBlocksInfoSize
/// u32      flags   （低 6 位=压缩类型 0无/1LZMA/2LZ4/3LZ4HC；0x200=块信息在文件末尾）
/// </code>
/// 块信息（可能被压缩）：16 字节 hash + u32 blockCount + 每块 {u32 原始大小, u32 压缩后大小, u16 flags}。
/// 数据块用同样的压缩类型逐个压缩。
/// </summary>
public sealed class UnityBundle
{
    public sealed class Block
    {
        public long UncompressedSize { get; init; }
        public long CompressedSize { get; init; }
        public ushort Flags { get; init; }
        public long DataOffset { get; set; }
    }

    public string FilePath { get; }
    public uint Version { get; }
    public string UnityVersion { get; } = "";
    public string UnityRevision { get; } = "";
    public uint Flags { get; }
    public int CompressionType => (int)(Flags & 0x3F);
    public List<Block> Blocks { get; } = new();

    public long TotalUncompressed => Blocks.Sum(b => b.UncompressedSize);

    private UnityBundle(string path, uint version, string unityVersion, string revision, uint flags)
    {
        FilePath = path;
        Version = version;
        UnityVersion = unityVersion;
        UnityRevision = revision;
        Flags = flags;
    }

    public const int CompressionNone = 0, CompressionLzma = 1, CompressionLz4 = 2, CompressionLz4Hc = 3;

    /// <summary>读头 + 块表。不是 UnityFS 就抛异常。</summary>
    public static UnityBundle Open(string path)
    {
        using var fs = File.OpenRead(path);
        using var br = new BinaryReader(fs);

        var magic = br.ReadBytes(8);
        if (magic.Length < 8 || Encoding.ASCII.GetString(magic, 0, 7) != "UnityFS")
            throw new InvalidDataException("不是 UnityFS 资源包");

        var version = ReadU32Be(br);
        var unityVersion = ReadCString(br);
        var revision = version >= 7 ? ReadCString(br) : "";
        var size = ReadI64Be(br);
        var compressedInfoSize = ReadU32Be(br);
        var uncompressedInfoSize = ReadU32Be(br);
        var flags = ReadU32Be(br);

        if (version < 6 || version > 8)
            throw new NotSupportedException($"不支持的 UnityFS 版本 {version}（支持 6/7/8）");
        if (compressedInfoSize == 0 || compressedInfoSize > fs.Length)
            throw new InvalidDataException("块信息大小不合法");

        var bundle = new UnityBundle(path, version, unityVersion, revision, flags);

        // 块信息紧跟头之后；flags & 0x200 表示起点要对齐到 16 字节
        if ((flags & 0x200) != 0)
        {
            var aligned = (fs.Position + 15) / 16 * 16;
            if (aligned > fs.Length) throw new InvalidDataException("对齐位置越界");
            fs.Seek(aligned, SeekOrigin.Begin);
        }
        var infoRaw = br.ReadBytes((int)compressedInfoSize);
        if (infoRaw.Length < compressedInfoSize) throw new EndOfStreamException("块信息被截断");

        var info = Decompress(infoRaw, (int)uncompressedInfoSize, bundle.CompressionType);
        using var ms = new MemoryStream(info);
        using var ibr = new BinaryReader(ms);
        ibr.ReadBytes(16);                       // hash
        var blockCount = (int)ReadU32Be(ibr);
        if (blockCount < 0 || blockCount > 200_000)
            throw new InvalidDataException("块数异常：" + blockCount);

        for (int i = 0; i < blockCount; i++)
        {
            bundle.Blocks.Add(new Block
            {
                UncompressedSize = ReadU32Be(ibr),
                CompressedSize = ReadU32Be(ibr),
                Flags = ReadU16Be(ibr)
            });
        }

        // 数据块紧跟块信息
        long dataPos = fs.Position;
        foreach (var b in bundle.Blocks)
        {
            b.DataOffset = dataPos;
            dataPos += b.CompressedSize;
        }
        return bundle;
    }

    /// <summary>逐块解压（返回每块的原始字节），省内存。</summary>
    public IEnumerable<byte[]> ReadChunks(CancellationToken ct = default)
    {
        using var fs = File.OpenRead(FilePath);
        using var br = new BinaryReader(fs);
        foreach (var b in Blocks)
        {
            ct.ThrowIfCancellationRequested();
            fs.Seek(b.DataOffset, SeekOrigin.Begin);
            var raw = br.ReadBytes((int)b.CompressedSize);
            if (raw.Length < b.CompressedSize) yield break;
            byte[] data;
            try { data = Decompress(raw, (int)b.UncompressedSize, CompressionType); }
            catch { continue; }                 // 单块坏了跳过，不影响其它块
            yield return data;
        }
    }

    /// <summary>把整包解压到内存（大包慎用）。</summary>
    public byte[] ReadAll(CancellationToken ct = default)
    {
        var ms = new MemoryStream((int)Math.Min(TotalUncompressed, int.MaxValue));
        foreach (var chunk in ReadChunks(ct)) ms.Write(chunk, 0, chunk.Length);
        return ms.ToArray();
    }

    public static byte[] Decompress(byte[] input, int expectedSize, int compressionType)
    {
        switch (compressionType)
        {
            case CompressionNone:
                return input;
            case CompressionLz4:
            case CompressionLz4Hc:
                var outBuf = new byte[expectedSize];
                var n = Lz4Block.Decode(input, 0, input.Length, outBuf, 0, outBuf.Length);
                return n == expectedSize ? outBuf : outBuf[..n];
            case CompressionLzma:
                throw new NotSupportedException("这个 Unity 包用 LZMA 压缩，GTBox 暂不支持（LZ4 可以）");
            default:
                throw new NotSupportedException("未知压缩类型 " + compressionType);
        }
    }

    private static uint ReadU32Be(BinaryReader br)
    {
        var b = br.ReadBytes(4);
        if (b.Length < 4) throw new EndOfStreamException();
        return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
    }

    private static ushort ReadU16Be(BinaryReader br)
    {
        var b = br.ReadBytes(2);
        if (b.Length < 2) throw new EndOfStreamException();
        return (ushort)(b[0] << 8 | b[1]);
    }

    private static long ReadI64Be(BinaryReader br)
    {
        var b = br.ReadBytes(8);
        if (b.Length < 8) throw new EndOfStreamException();
        long v = 0;
        for (int i = 0; i < 8; i++) v = (v << 8) | b[i];
        return v;
    }

    private static string ReadCString(BinaryReader br)
    {
        var sb = new StringBuilder();
        while (true)
        {
            var b = br.ReadByte();
            if (b == 0) break;
            sb.Append((char)b);
            if (sb.Length > 256) break;
        }
        return sb.ToString();
    }
}

/// <summary>LZ4 块解压（Unity 用的是帧内块，没有帧头）。</summary>
public static class Lz4Block
{
    public static int Decode(byte[] src, int srcOffset, int srcLength, byte[] dst, int dstOffset, int dstLength)
    {
        int s = srcOffset, d = dstOffset;
        int sEnd = srcOffset + srcLength;
        int dEnd = dstOffset + dstLength;

        while (s < sEnd)
        {
            var token = src[s++];
            // 字面量长度
            int literalLen = token >> 4;
            if (literalLen == 15)
            {
                int add;
                do
                {
                    if (s >= sEnd) return d - dstOffset;
                    add = src[s++];
                    literalLen += add;
                } while (add == 255);
            }
            // 拷贝字面量
            if (literalLen > 0)
            {
                if (s + literalLen > sEnd || d + literalLen > dEnd) return d - dstOffset;
                Buffer.BlockCopy(src, s, dst, d, literalLen);
                s += literalLen;
                d += literalLen;
            }
            if (s >= sEnd) break;

            // 回溯偏移
            if (s + 2 > sEnd) return d - dstOffset;
            int offset = src[s] | (src[s + 1] << 8);
            s += 2;
            if (offset == 0) return d - dstOffset;

            int matchLen = token & 0x0F;
            if (matchLen == 15)
            {
                int add;
                do
                {
                    if (s >= sEnd) return d - dstOffset;
                    add = src[s++];
                    matchLen += add;
                } while (add == 255);
            }
            matchLen += 4;

            int matchSrc = d - offset;
            if (matchSrc < dstOffset) return d - dstOffset;
            if (d + matchLen > dEnd) matchLen = dEnd - d;
            // 可能重叠，逐字节拷
            for (int i = 0; i < matchLen; i++) dst[d + i] = dst[matchSrc + i];
            d += matchLen;
        }
        return d - dstOffset;
    }
}
