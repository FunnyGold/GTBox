using ZstdSharp;

namespace GTBox.Core.Engines;

/// <summary>
/// Godot 4.4+ 的 <c>.gdc</c> 脚本可以是 **zstd 压缩**的，不是加密：
/// <code>
/// 47 44 53 43 | 64 00 00 00 | &lt;解压后大小 u32&gt; | 28 b5 2f fd ...（zstd 帧）
/// G  D  S  C | version=100 |                       | zstd magic
/// </code>
/// 直接按"uint32 长度 + UTF-8"扫压缩后的字节是扫不到文案的 —— Going Flat 的首屏文字就是这样漏掉的
/// （见 docs/Godot与Unity注入翻译-可行性-2026-12-13.md §14）。
///
/// 这里只负责拆包/回包：
/// * 扫描时交出**解压后的明文**，字符串偏移就是明文里的偏移；
/// * 写回时明文改完再重新压缩，前 12 字节头原样保留（解压后大小不变，所以头不用动）。
/// </summary>
public static class GodotScriptBin
{
    /// <summary>GDSC + version(u32) + 解压后大小(u32)。</summary>
    public const int HeaderSize = 12;

    private static readonly byte[] GdsMagic = { (byte)'G', (byte)'D', (byte)'S', (byte)'C' };
    private static readonly byte[] ZstdMagic = { 0x28, 0xB5, 0x2F, 0xFD };

    /// <summary>看着像 GDScript 二进制（<c>GDSC</c> 开头）。</summary>
    public static bool IsGdScript(ReadOnlySpan<byte> raw) =>
        raw.Length >= HeaderSize &&
        raw[0] == GdsMagic[0] && raw[1] == GdsMagic[1] && raw[2] == GdsMagic[2] && raw[3] == GdsMagic[3];

    /// <summary>在前 64 字节里找 zstd 帧起点；找不到返回 -1。</summary>
    public static int FindFrame(ReadOnlySpan<byte> raw)
    {
        var end = Math.Min(raw.Length - ZstdMagic.Length, 64);
        for (var i = 0; i <= end; i++)
        {
            if (raw[i] == ZstdMagic[0] && raw[i + 1] == ZstdMagic[1] &&
                raw[i + 2] == ZstdMagic[2] && raw[i + 3] == ZstdMagic[3])
                return i;
        }
        return -1;
    }

    /// <summary>压缩脚本 → 明文。不是压缩脚本就返回 false（调用方按普通二进制处理）。</summary>
    public static bool TryUnwrap(byte[] raw, out byte[] plain, out byte[] header)
    {
        plain = raw;
        header = [];
        if (!IsGdScript(raw)) return false;
        var frame = FindFrame(raw);
        if (frame < 0) return false;          // GDSC 但没压缩：明文就是整个文件
        try
        {
            plain = new Decompressor().Unwrap(raw.AsSpan(frame)).ToArray();
            header = raw[..frame];
            return true;
        }
        catch
        {
            plain = raw;
            header = [];
            return false;
        }
    }

    /// <summary>明文 → 压缩脚本（头原样 + 重新压缩）。</summary>
    public static byte[] Wrap(byte[] header, byte[] plain)
    {
        var frame = new Compressor(3).Wrap(plain).ToArray();
        var result = new byte[header.Length + frame.Length];
        Array.Copy(header, 0, result, 0, header.Length);
        Array.Copy(frame, 0, result, header.Length, frame.Length);
        return result;
    }
}
