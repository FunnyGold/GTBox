using System.Buffers.Binary;
using System.IO;
using System.Text;
using GTBox.Core.Fonts;
using ZstdSharp;

namespace GTBox.App;

/// <summary>G7 Godot .fontdata：构造最小 sfnt + 多块 RSCC，验证解包、内嵌字体提取与 cmap 探测。</summary>
public static partial class SelfTest
{
    private static void TestFontProbeGodotData()
    {
        string? tempPath = null;
        try
        {
            var sfnt = BuildMinimalSfntForGodotFontTest();
            const int blockSize = 64;
            var frames = new List<byte[]>();
            var frameSizes = new List<uint>();
            for (var pos = 0; pos < sfnt.Length; pos += blockSize)
            {
                var chunk = sfnt.AsSpan(pos, Math.Min(blockSize, sfnt.Length - pos)).ToArray();
                var frame = new Compressor(3).Wrap(chunk).ToArray();
                frames.Add(frame);
                frameSizes.Add((uint)frame.Length);
            }
            using var ms = new MemoryStream();
            ms.Write(Encoding.ASCII.GetBytes("RSCC"));
            WriteU32Le(ms, 2);
            WriteU32Le(ms, blockSize);
            WriteU32Le(ms, (uint)sfnt.Length);
            foreach (var size in frameSizes) WriteU32Le(ms, size);
            foreach (var frame in frames) ms.Write(frame);
            var raw = ms.ToArray();

            var unwrapped = GodotFontData.TryUnwrapFontData(raw, out var extracted, out var kind);
            tempPath = Path.Combine(Path.GetTempPath(), "gtbox-fontdata-" + Guid.NewGuid().ToString("N") + ".fontdata");
            File.WriteAllBytes(tempPath, raw);
            var font = TrueTypeFont.Load(tempPath);
            var hasCjk = font?.HasGlyph(0x4E2D) == true;   // 中
            var hasExtB = font?.HasGlyph(0x20BB7) == true; // 𠮷
            var noEmoji = font?.HasGlyph(0x1F600) == false; // 😀 不在最小 cmap
            Check("G7 Godot .fontdata：RSCC分块解压+内嵌sfnt提取+cmap探测（中/𠮷有、😀缺）",
                unwrapped && kind == "RSCC" && extracted.Length == sfnt.Length && frames.Count > 1 && hasCjk && hasExtB && noEmoji,
                $"kind={kind} blocks={frames.Count} extracted={extracted.Length}/{sfnt.Length} cjk={hasCjk} extb={hasExtB} noEmoji={noEmoji}");
        }
        catch (Exception ex) { Check("G7 Godot .fontdata自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally
        {
            try { if (tempPath is not null && File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    private static byte[] BuildMinimalSfntForGodotFontTest()
    {
        // 最小 sfnt：3 张表（cmap/head/name），cmap format12 含 中(U+4E2D)、𠮷(U+20BB7)，不含 😀。
        var cmap = new byte[52];
        WriteU16Be(cmap, 0, 0);      // version
        WriteU16Be(cmap, 2, 1);      // numTables
        WriteU16Be(cmap, 4, 3);      // platform Windows
        WriteU16Be(cmap, 6, 10);     // encoding full Unicode
        WriteU32Be(cmap, 8, 12);     // subtable offset
        const int sub = 12;
        WriteU16Be(cmap, sub, 12);       // format 12
        WriteU16Be(cmap, sub + 2, 0);    // reserved
        WriteU32Be(cmap, sub + 4, 40);   // length
        WriteU32Be(cmap, sub + 8, 0);    // language
        WriteU32Be(cmap, sub + 12, 2);   // nGroups
        WriteU32Be(cmap, sub + 16, 0x4E2D); WriteU32Be(cmap, sub + 20, 0x4E2D); WriteU32Be(cmap, sub + 24, 1);
        WriteU32Be(cmap, sub + 28, 0x20BB7); WriteU32Be(cmap, sub + 32, 0x20BB7); WriteU32Be(cmap, sub + 36, 2);
        var head = new byte[54];
        var name = new byte[6];
        const int cmapOff = 60, headOff = 112, nameOff = 166, total = 172;
        var sfnt = new byte[total];
        WriteU32Be(sfnt, 0, 0x00010000);
        WriteU16Be(sfnt, 4, 3);          // numTables
        WriteU16Be(sfnt, 6, 0x0020);     // searchRange
        WriteU16Be(sfnt, 8, 1);          // entrySelector
        WriteU16Be(sfnt, 10, 0x0010);    // rangeShift
        WriteAscii(sfnt, 12, "cmap"); WriteU32Be(sfnt, 20, cmapOff); WriteU32Be(sfnt, 24, (uint)cmap.Length);
        WriteAscii(sfnt, 28, "head"); WriteU32Be(sfnt, 36, headOff); WriteU32Be(sfnt, 40, (uint)head.Length);
        WriteAscii(sfnt, 44, "name"); WriteU32Be(sfnt, 52, nameOff); WriteU32Be(sfnt, 56, (uint)name.Length);
        Array.Copy(cmap, 0, sfnt, cmapOff, cmap.Length);
        Array.Copy(head, 0, sfnt, headOff, head.Length);
        Array.Copy(name, 0, sfnt, nameOff, name.Length);
        return sfnt;
    }

    private static void WriteAscii(byte[] buf, int offset, string text)
    {
        for (var i = 0; i < text.Length; i++) buf[offset + i] = (byte)text[i];
    }
    private static void WriteU16Be(byte[] buf, int offset, int value) => BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(offset, 2), (ushort)value);
    private static void WriteU32Be(byte[] buf, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(offset, 4), value);
    private static void WriteU32Le(Stream stream, uint value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, value);
        stream.Write(b);
    }
}
